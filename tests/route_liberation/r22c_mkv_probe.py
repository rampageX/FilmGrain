"""R22c upstream MKV transport preflight; not a production-route acceptance."""
import argparse
import hashlib
import json
import re
import subprocess
from fractions import Fraction
from pathlib import Path


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def run(args, root):
    args = [str(x) for x in args]
    p = subprocess.run(args, cwd=root, capture_output=True, timeout=90, shell=False)
    with (root / "commands.log").open("ab") as log:
        log.write((repr(args) + "\nexit=" + str(p.returncode) + "\n").encode("utf-8"))
        log.write(p.stderr + b"\n")
    if p.returncode:
        raise RuntimeError("command failed: " + repr(args) + "\n" + p.stderr.decode("utf-8", "replace")[-3000:])
    return p.stdout


def probe(ffprobe, path, root):
    raw = run([ffprobe, "-v", "error", "-show_streams", "-show_format", "-show_packets",
               "-show_chapters", "-show_data_hash", "sha256", "-of", "json", path], root)
    (root / (path.stem + ".probe.json")).write_bytes(raw)
    return json.loads(raw)


def packets(data, index, payload=False):
    stream = next(s for s in data["streams"] if s["index"] == index)
    tb = Fraction(stream["time_base"])
    def time(p, key):
        return str(int(p[key]) * tb) if p.get(key) not in (None, "N/A") else None
    return [(time(p, "pts"), time(p, "dts"), time(p, "duration"), p.get("data_hash") if payload else None)
            for p in data["packets"] if p["stream_index"] == index]


def decoded(ffmpeg, path, root):
    out = run([ffmpeg, "-v", "error", "-c:v", "libdav1d", "-filmgrain", "0", "-i", path,
               "-map", "0:v:0", "-an", "-sn", "-fps_mode", "passthrough", "-f", "framemd5", "-"], root)
    (root / (path.stem + ".framemd5")).write_bytes(out)
    return [line.rsplit(",", 1)[-1].strip() for line in out.decode().splitlines() if line and not line.startswith("#")]


def require(condition, reason):
    if not condition:
        raise ValueError(reason)


def check(ffmpeg, ffprobe, grav, source, source_probe, source_frames, output, root):
    d = probe(ffprobe, output, root)
    before, after = source_probe["streams"], d["streams"]
    require([(s["codec_type"], s.get("codec_name")) for s in before] ==
            [(s["codec_type"], s.get("codec_name")) for s in after], "stream mapping changed")
    for i, (a, b) in enumerate(zip(before, after)):
        keys = ("width", "height", "pix_fmt", "sample_aspect_ratio", "color_range", "color_space",
                "color_primaries", "color_transfer") if a["codec_type"] == "video" else ("channels", "sample_rate")
        require(all(a.get(k) == b.get(k) for k in keys), "stream signal changed: " + str(i))
        require(packets(source_probe, a["index"], i != 0) == packets(d, b["index"], i != 0),
                "packet PTS/DTS/duration or non-video payload changed: " + str(i))
    require(decoded(ffmpeg, output, root) == source_frames, "grain-disabled decoded frame hashes changed")
    require(source_probe["format"].get("tags", {}).get("title") == d["format"].get("tags", {}).get("title"),
            "title changed")
    table = output.with_suffix(".tbl")
    run([grav, "inspect", output, "-o", table, "-y"], root)
    require(re.search(r"(?m)^E\s+\d+\s+\d+\s+1\s+", table.read_text(encoding="utf-8")), "no enabled grain event")
    return {"status": "PASS", "frames": len(source_frames), "sha256": sha(output),
            "video_packets": sum(len(packets(d, s["index"])) for s in after if s["codec_type"] == "video"),
            "audio_packets": sum(len(packets(d, s["index"])) for s in after if s["codec_type"] == "audio"),
            "subtitle_packets": sum(len(packets(d, s["index"])) for s in after if s["codec_type"] == "subtitle"),
            "table_sha256": sha(table)}


def make_fixture(ffmpeg, ffprobe, root, vfr, audio="flac"):
    root.mkdir(parents=True)
    sub = root / "sub.srt"
    sub.write_text("1\n00:00:00,250 --> 00:00:01,400\nR22c test\n", encoding="utf-8")
    source = root / "input.mkv"
    args = [ffmpeg, "-v", "error", "-y", "-f", "lavfi", "-i",
            "testsrc2=size=160x96:rate=24000/1001:duration=2",
            "-f", "lavfi", "-i", "sine=frequency=997:sample_rate=48000:duration=2",
            "-i", sub, "-map", "0:v", "-map", "1:a", "-map", "2:s"]
    if vfr:
        args += ["-vf", r"select=not(eq(mod(n\,7)\,3))"]
    args += ["-fps_mode", "vfr", "-c:v", "libaom-av1", "-cpu-used", "8", "-crf", "35",
             "-b:v", "0", "-threads", "2", "-row-mt", "1", "-pix_fmt", "yuv420p",
             "-color_range", "tv", "-colorspace", "bt709", "-color_primaries", "bt709",
             "-color_trc", "bt709", "-c:a", audio, "-c:s", "srt", "-metadata", "title=R22c", "-avoid_negative_ts", "disabled", source]
    run(args, root)
    d = probe(ffprobe, source, root)
    frames = decoded(ffmpeg, source, root)
    require(len(frames) > 30, "fixture frame count too small")
    pts = [Fraction(p[0]) for p in packets(d, 0)]
    gaps = [b - a for a, b in zip(pts, pts[1:])]
    require((max(gaps) > Fraction(1, 16)) == vfr, "fixture cadence mismatch")
    require(pts[0] == 0, "fixture video origin differs")
    return source, d, frames


def case(ffmpeg, ffprobe, grav, root, vfr):
    source, d, frames = make_fixture(ffmpeg, ffprobe, root, vfr)
    row = {"source_sha256": sha(source), "source_frames": len(frames), "modes": {}}
    for name, model in (("preset", ["--preset", "Classic35"]), ("iso", ["--iso", "400", "--chroma"])):
        candidate = root / (name + "_grain.mkv")
        output = root / (name + "_output.mkv")
        # Exact current fast-route stream mapping, with MKV instead of MP4 input.
        run([grav, "apply", source, "-o", candidate, *model, "--replace", "-y"], root)
        run([ffmpeg, "-v", "error", "-y", "-i", candidate, "-i", source,
             "-map", "0:v:0", "-map", "1:a?", "-map", "1:s?", "-map", "1:t?", "-map", "1:d?",
             "-map_metadata", "1", "-map_chapters", "1", "-c:v", "copy", "-c", "copy", output], root)
        row["modes"][name] = check(ffmpeg, ffprobe, grav, source, d, frames, output, root)
    row["status"] = "PASS"
    return row


def main():
    p = argparse.ArgumentParser()
    for name in ("ffmpeg", "ffprobe", "grav", "output"):
        p.add_argument("--" + name, type=Path, required=True)
    a = p.parse_args()
    root = a.output.resolve()
    root.mkdir(parents=True, exist_ok=True)
    summary = {"schema": 1, "scope": "upstream MKV transport diagnostic only", "status": "FAIL", "cases": {}}
    try:
        summary["ffmpeg"] = run([a.ffmpeg.resolve(), "-version"], root).decode("utf-8", "replace").splitlines()[0]
        summary["grav1synth"] = run([a.grav.resolve(), "--version"], root).decode("utf-8", "replace").strip()
        summary["grav_sha256"] = sha(a.grav.resolve())
        for name, vfr in (("fractional-cfr", False), ("vfr", True)):
            summary["cases"][name] = case(a.ffmpeg.resolve(), a.ffprobe.resolve(), a.grav.resolve(),
                                          root / ("Tester & ( ) ^ % ! -= " + name + " \u4e2d\u6587"), vfr)
        summary["status"] = "PASS"
    except Exception as exc:
        summary["error"] = repr(exc)
    finally:
        text = json.dumps(summary, ensure_ascii=True, indent=2)
        (root / "summary.json").write_text(text, encoding="utf-8")
        print(text)
    return 0 if summary["status"] == "PASS" else 1


if __name__ == "__main__":
    raise SystemExit(main())
