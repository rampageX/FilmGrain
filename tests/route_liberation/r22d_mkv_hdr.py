"""R22d: HDR signal and MKV auxiliary stream preservation, using real FGS Copy."""
import argparse
import hashlib
import json
from fractions import Fraction
from pathlib import Path
from r22c_mkv_probe import probe, require, run, sha
from r22c_mkv_production import production


def fixture(a, root, transfer, signal):
    root.mkdir(parents=True)
    subtitle = root / "sub.srt"
    subtitle.write_text("1\n00:00:00,250 --> 00:00:01,400\nR22d subtitle\n", encoding="utf-8")
    meta = root / "chapters.txt"
    meta.write_text(";FFMETADATA1\ntitle=R22d\ncomment=R22d container preservation\n"
                    "[CHAPTER]\nTIMEBASE=1/1000\nSTART=0\nEND=800\ntitle=First\n"
                    "[CHAPTER]\nTIMEBASE=1/1000\nSTART=800\nEND=2000\ntitle=Second\n", encoding="utf-8")
    attachment = root / "attachment.bin"
    attachment.write_bytes(b"R22d binary attachment\x00\x01\xff")
    raw = root / "raw.mkv"
    source = root / "source.mkv"
    tags = ["-color_range", signal, "-colorspace", "bt2020nc", "-color_primaries", "bt2020", "-color_trc", transfer]
    run([a.ffmpeg, "-v", "error", "-y", "-f", "lavfi", "-i", "testsrc2=size=160x96:rate=24000/1001:duration=2",
         "-f", "lavfi", "-i", "sine=frequency=997:sample_rate=48000:duration=2",
         "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:duration=2",
         "-i", subtitle, "-f", "ffmetadata", "-i", meta, "-map", "0:v", "-map", "1:a", "-map", "2:a", "-map", "3:s",
         "-map_metadata", "4", "-map_chapters", "4", "-c:v", "libaom-av1", "-cpu-used", "8", "-crf", "35", "-b:v", "0",
         "-threads", "2", "-row-mt", "1", "-pix_fmt", "yuv420p10le", *tags, "-c:a", "flac", "-c:s", "srt",
         "-metadata:s:a:0", "language=eng", "-metadata:s:a:1", "language=jpn", "-disposition:a:0", "default",
         "-disposition:a:1", "0", "-metadata:s:s:0", "language=eng", "-disposition:s:0", "forced",
         "-attach", attachment, "-metadata:s:t:0", "mimetype=application/octet-stream", "-metadata:s:t:0", "filename=attachment.bin",
         "-avoid_negative_ts", "disabled", raw], root)
    # Enforce actual AV1 sequence-header CICP, not just Matroska-level metadata.
    bsf = "av1_metadata=color_primaries=9:transfer_characteristics=%d:matrix_coefficients=9:color_range=%d" % (
        16 if transfer == "smpte2084" else 18, int(signal == "pc"))
    run([a.ffmpeg, "-v", "error", "-y", "-i", raw, "-map", "0", "-c", "copy", "-map_metadata", "0", "-map_chapters", "0",
         "-bsf:v", bsf, *tags, "-avoid_negative_ts", "disabled", source], root)
    d = probe(a.ffprobe, source, root)
    v = d["streams"][0]
    require(tuple(v.get(k) for k in ("pix_fmt", "color_primaries", "color_space", "color_transfer", "color_range")) ==
            ("yuv420p10le", "bt2020", "bt2020nc", transfer, signal), "fixture HDR signal differs")
    require(v.get("start_pts") == 0, "fixture video start is nonzero")
    require([s["codec_type"] for s in d["streams"]] == ["video", "audio", "audio", "subtitle", "attachment"], "fixture stream layout differs")
    require(len(d["chapters"]) == 2, "fixture chapters missing")
    expected_hash = hashlib.sha256(attachment.read_bytes()).hexdigest()
    require(d["streams"][-1].get("extradata_hash", "").lower() == "sha256:" + expected_hash, "fixture attachment payload differs")
    raw.unlink()
    return source, d


def tags(d):
    return {k.lower(): v for k, v in d.get("tags", {}).items()}


def chapter_signature(d):
    return [(str(Fraction(c["time_base"]) * int(c["start"])), str(Fraction(c["time_base"]) * int(c["end"])),
             tags(c).get("title")) for c in d["chapters"]]


def metadata(before, after):
    require(chapter_signature(before) == chapter_signature(after), "chapter timing/title changed")
    require(len(before["streams"]) == len(after["streams"]), "stream count changed")
    for x, y in zip(before["streams"], after["streams"]):
        require(x["codec_type"] == y["codec_type"], "stream type changed")
        require(x.get("disposition") == y.get("disposition"), "stream disposition changed: " + str(x["index"]))
        for key in ("language", "title", "filename", "mimetype"):
            require(tags(x).get(key) == tags(y).get(key), "stream tag changed: " + key)
        if x["codec_type"] == "attachment":
            require(bool(x.get("extradata_hash")) and x["extradata_hash"] == y.get("extradata_hash"), "attachment payload changed")
    for key in ("title", "comment"):
        require(tags(before["format"]).get(key) == tags(after["format"]).get(key), "container tag changed: " + key)
    return {"chapters": len(after["chapters"]), "attachments": sum(s["codec_type"] == "attachment" for s in after["streams"]),
            "audio_streams": sum(s["codec_type"] == "audio" for s in after["streams"]),
            "subtitle_streams": sum(s["codec_type"] == "subtitle" for s in after["streams"])}


def main():
    p = argparse.ArgumentParser()
    for name in ("ffmpeg", "ffprobe", "grav", "exe", "output"):
        p.add_argument("--" + name, type=Path, required=True)
    a = p.parse_args()
    for key in vars(a):
        setattr(a, key, getattr(a, key).resolve())
    a.output.mkdir(parents=True, exist_ok=True)
    summary = {"schema": 1, "scope": "FGS MKV Copy HDR CICP and auxiliary streams", "status": "FAIL",
               "exe_sha256": sha(a.exe), "grav_sha256": sha(a.grav), "cases": {}}
    try:
        root = a.output / "Tester & ( ) ^ % ! -= \u4e2d\u6587"
        for name, transfer, signal, mode in (("pq-tv-iso", "smpte2084", "tv", "ISO"),
                                              ("hlg-pc-iso", "arib-std-b67", "pc", "ISO"),
                                              ("hlg-pc-preset", "arib-std-b67", "pc", "PRESET")):
            try:
                source_dir = root / (transfer + "-" + signal)
                source = source_dir / "source.mkv"
                if source.is_file():
                    before = probe(a.ffprobe, source, source_dir)
                else:
                    source, before = fixture(a, source_dir, transfer, signal)
                output, result = production(a, root / name, source, mode)
                after = probe(a.ffprobe, output, root / name)
                result.update(metadata(before, after), transfer=transfer, signal=signal, source_sha256=sha(source))
                summary["cases"][name] = result
            except Exception as exc:
                summary["cases"][name] = {"status": "FAIL", "error": repr(exc)}
        if all(row["status"] == "PASS" for row in summary["cases"].values()) and len(summary["cases"]) == 3:
            summary["status"] = "PASS"
    finally:
        text = json.dumps(summary, indent=2, ensure_ascii=True)
        (a.output / "summary.json").write_text(text, encoding="utf-8")
        print(text)
    return 0 if summary["status"] == "PASS" else 1


if __name__ == "__main__":
    raise SystemExit(main())
