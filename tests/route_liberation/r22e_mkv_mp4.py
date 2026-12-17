"""R22e MKV -> MP4: actual FGS Copy and source-direct remux oracle, no GPU."""
import argparse
import json
import re
from fractions import Fraction
from pathlib import Path
from r22c_mkv_probe import decoded, make_fixture, packets, probe, require, run, sha
from r22c_mkv_production import production
from r22d_mkv_hdr import fixture, chapter_signature, tags

# One tick at the source Matroska time base plus rounding to the MP4 time base.
TOL = Fraction(11, 10000)


def relative_pts(rows):
    start = Fraction(rows[0][0])
    return [Fraction(row[0]) - start for row in rows]


def check_pts(a, b, reason):
    require(len(a) == len(b) and bool(a), reason + " packet count changed")
    error = max(abs(x - y) for x, y in zip(a, b))
    require(error <= TOL, reason + " PTS changed: " + str(float(error)))
    return float(error)


def verify_mp4(ffmpeg, ffprobe, grav, source, before, frames, output, root):
    # Independent source-direct reference: no grav1synth stage, no IVF, same
    # documented MP4 audio mapping. This isolates timing/stream mapping from grain.
    d = probe(ffprobe, output, root)
    ref = root / "reference.mp4"
    src_audio = [s for s in before["streams"] if s["codec_type"] == "audio"]
    args = [ffmpeg, "-v", "error", "-y", "-i", source, "-i", source,
            "-map", "0:v:0", "-map", "1:a?", "-map_metadata", "1", "-map_chapters", "1", "-c:v", "copy"]
    for i, s in enumerate(src_audio):
        copy = s["codec_name"] in ("aac", "mp3", "ac3", "eac3")
        args += ["-c:a:" + str(i), "copy" if copy else "aac"]
        if not copy:
            args += ["-b:a:" + str(i), "256k"]
    run(args + [ref], root)
    reference = probe(ffprobe, ref, root)
    av = [s for s in d["streams"] if s["codec_type"] in ("video", "audio")]
    rav = [s for s in reference["streams"] if s["codec_type"] in ("video", "audio")]
    require([(s["codec_type"], s["codec_name"]) for s in av] ==
            [(s["codec_type"], s["codec_name"]) for s in rav], "MP4 stream mapping differs")
    require(not any(s["codec_type"] in ("subtitle", "attachment") for s in d["streams"]), "MP4 unexpected auxiliary stream")
    require(len(av) == 1 + len(src_audio), "audio stream count differs")
    v, rv, sv = av[0], rav[0], before["streams"][0]
    keys = ("width", "height", "pix_fmt", "sample_aspect_ratio", "color_range", "color_space",
            "color_primaries", "color_transfer")
    require(all(v.get(k) == sv.get(k) for k in keys), "video signal changed")
    sp, dp, rp = packets(before, sv["index"]), packets(d, v["index"]), packets(reference, rv["index"])
    err = check_pts(relative_pts(sp), relative_pts(dp), "source-relative video")
    require(dp == rp, "MP4 video packet timing differs from source-direct remux")
    require(abs(Fraction(v["duration"]) - Fraction(rv["duration"])) <= TOL, "video duration differs")
    require(decoded(ffmpeg, output, root) == frames, "grain-disabled decoded frame hashes changed")
    audio_count = 0
    for i, (s, x, y) in enumerate(zip(src_audio, av[1:], rav[1:])):
        xp, yp = packets(d, x["index"], True), packets(reference, y["index"], True)
        require(xp == yp, "audio timing/payload differs from source-direct remux: " + str(i))
        require(x["codec_name"] == y["codec_name"] and x["channels"] == s["channels"], "audio format differs")
        require(tags(x).get("language") == tags(y).get("language"), "audio language changed")
        if s["codec_name"] == x["codec_name"]:
            sap = packets(before, s["index"], True)
            require([p[3] for p in sap] == [p[3] for p in xp], "copied audio payload changed")
            check_pts([Fraction(p[0]) - Fraction(sp[0][0]) for p in sap],
                      [Fraction(p[0]) - Fraction(dp[0][0]) for p in xp], "audio/video offset")
        audio_count += len(xp)
    require(chapter_signature(d) == chapter_signature(reference), "MP4 chapters differ from source-direct remux")
    require(tags(d["format"]).get("title") == tags(reference["format"]).get("title"), "container title changed")
    table = output.with_suffix(".tbl")
    run([grav, "inspect", output, "-o", table, "-y"], root)
    require(re.search(r"(?m)^E\s+\d+\s+\d+\s+1\s+", table.read_text(encoding="utf-8")), "no enabled grain event")
    return {"status": "PASS", "frames": len(frames), "video_packets": len(dp), "audio_packets": audio_count,
            "audio_streams": len(src_audio), "chapters": len(d["chapters"]), "max_relative_pts_error_ms": err * 1000,
            "sha256": sha(output), "table_sha256": sha(table), "audio_and_video_timing_reference": "PASS"}


def main():
    p = argparse.ArgumentParser()
    for name in ("ffmpeg", "ffprobe", "grav", "exe", "output"):
        p.add_argument("--" + name, type=Path, required=True)
    a = p.parse_args()
    for key in vars(a):
        setattr(a, key, getattr(a, key).resolve())
    a.output.mkdir(parents=True, exist_ok=True)
    summary = {"schema": 1, "scope": "FGS MKV to MP4 Copy fast route", "status": "FAIL",
               "exe_sha256": sha(a.exe), "grav_sha256": sha(a.grav), "cases": {}}
    try:
        root = a.output / "Tester & ( ) ^ % ! -= \u4e2d\u6587"
        for name, mode, audio, vfr in (("cfr-aac-preset", "PRESET", "COPY", False),
                                      ("vfr-aac-iso", "ISO", "COPY", True),
                                      ("pq-tv-flac-iso", "ISO", "SMART", False),
                                      ("opus-preset", "PRESET", "SMART", False)):
            try:
                src_dir = root / (name + "-source")
                if name.startswith("pq"):
                    source, _ = fixture(a, src_dir, "smpte2084", "tv")
                else:
                    source, _, _ = make_fixture(a.ffmpeg, a.ffprobe, src_dir, vfr, "libopus" if name.startswith("opus") else "aac")
                _, row = production(a, root / name, source, mode, container="MP4", audio=audio, verifier=verify_mp4)
                row.update(audio_mode=audio, source_sha256=sha(source))
                summary["cases"][name] = row
            except Exception as exc:
                summary["cases"][name] = {"status": "FAIL", "error": repr(exc)}
        if len(summary["cases"]) == 4 and all(r["status"] == "PASS" for r in summary["cases"].values()):
            summary["status"] = "PASS"
    finally:
        text = json.dumps(summary, indent=2, ensure_ascii=True)
        (a.output / "summary.json").write_text(text, encoding="utf-8")
        print(text)
    return 0 if summary["status"] == "PASS" else 1


if __name__ == "__main__":
    raise SystemExit(main())
