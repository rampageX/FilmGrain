"""R22g native WebM input: actual production fast path, no GPU."""
import argparse
import json
from fractions import Fraction
from pathlib import Path
from r22c_mkv_probe import probe, packets, require, run, sha
from r22c_mkv_production import production
from r22e_mkv_mp4 import verify_mp4


def fixture(a, root, vfr, audio):
    root.mkdir(parents=True)
    source = root / "input.webm"
    args = [a.ffmpeg, "-v", "error", "-y", "-f", "lavfi", "-i",
            "testsrc2=size=160x96:rate=24000/1001:duration=2"]
    if audio:
        args += ["-f", "lavfi", "-i", "sine=frequency=997:sample_rate=48000:duration=2"]
    args += ["-map", "0:v"]
    if audio:
        args += ["-map", "1:a", "-c:a", "libopus"]
    if vfr:
        args += ["-vf", r"select=not(eq(mod(n\,7)\,3))"]
    args += ["-fps_mode", "vfr", "-c:v", "libaom-av1", "-cpu-used", "8", "-crf", "35",
             "-b:v", "0", "-threads", "2", "-row-mt", "1", "-pix_fmt", "yuv420p"]
    if audio:
        args += ["-color_range", "tv", "-colorspace", "bt709", "-color_primaries", "bt709", "-color_trc", "bt709"]
    args += ["-metadata", "title=R22g WebM", "-avoid_negative_ts", "disabled", source]
    run(args, root)
    d = probe(a.ffprobe, source, root)
    require("webm" in d["format"]["format_name"], "not Matroska/WebM")
    v = d["streams"][0]
    require(v["codec_name"] == "av1" and v.get("start_pts") == 0, "fixture video codec/origin differs")
    require(len(d["streams"]) == (2 if audio else 1), "fixture stream count differs")
    rows = packets(d, 0)
    pts = [Fraction(p[0]) for p in rows]
    require((max(b-a for a,b in zip(pts, pts[1:])) > Fraction(1,16)) == vfr, "fixture cadence differs")
    require(len(rows) == (41 if vfr else 48), "fixture frame count differs")
    return source


def main():
    p = argparse.ArgumentParser()
    for name in ("ffmpeg", "ffprobe", "grav", "exe", "output"):
        p.add_argument("--" + name, type=Path, required=True)
    a = p.parse_args()
    for key in vars(a):
        setattr(a, key, getattr(a, key).resolve())
    a.output.mkdir(parents=True, exist_ok=True)
    summary = {"schema": 1, "scope": "FGS native WebM fast Copy", "status": "FAIL",
               "exe_sha256": sha(a.exe), "grav_sha256": sha(a.grav), "cases": {}}
    try:
        root = a.output / "Tester & ( ) ^ % ! -= \u4e2d\u6587"
        opus = fixture(a, root / "webm-vfr-opus", True, True)
        silent = fixture(a, root / "webm-untagged-silent", False, False)
        _, row = production(a, root / "vfr-opus-iso-mkv", opus, "ISO")
        row["source_sha256"] = sha(opus)
        summary["cases"]["vfr-opus-iso-mkv"] = row
        _, row = production(a, root / "vfr-opus-preset-mp4", opus, "PRESET",
                            container="MP4", audio="SMART", verifier=verify_mp4)
        row["source_sha256"] = sha(opus)
        summary["cases"]["vfr-opus-preset-mp4"] = row
        _, row = production(a, root / "untagged-silent-preset-mkv", silent, "PRESET")
        row["source_sha256"] = sha(silent)
        summary["cases"]["untagged-silent-preset-mkv"] = row
        summary["status"] = "PASS"
    except Exception as exc:
        summary["error"] = repr(exc)
    finally:
        text = json.dumps(summary, indent=2, ensure_ascii=True)
        (a.output / "summary.json").write_text(text, encoding="utf-8")
        print(text)
    return 0 if summary["status"] == "PASS" else 1


if __name__ == "__main__":
    raise SystemExit(main())
