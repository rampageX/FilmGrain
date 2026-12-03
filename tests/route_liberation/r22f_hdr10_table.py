"""R22f HDR10 metadata OBU and static table MKV -> MP4, real FGS Copy."""
import argparse
import json
from fractions import Fraction
from pathlib import Path
from r22c_mkv_probe import probe, require, run, sha
from r22c_mkv_production import production, static_table
from r22e_mkv_mp4 import verify_mp4

MASTER = "Mastering display metadata"
LIGHT = "Content light level metadata"
FIELDS = ("red_x", "red_y", "green_x", "green_y", "blue_x", "blue_y",
          "white_point_x", "white_point_y", "min_luminance", "max_luminance")


def metadata_frames(ffprobe, path, root):
    data = run([ffprobe, "-v", "error", "-select_streams", "v:0", "-show_frames", "-of", "json", path], root)
    (root / (path.name + ".hdrframes.json")).write_bytes(data)
    out = []
    for frame in json.loads(data)["frames"]:
        sides = {s["side_data_type"]: s for s in frame.get("side_data_list", [])}
        require(MASTER in sides and LIGHT in sides, "missing frame HDR10 metadata")
        master, light = sides[MASTER], sides[LIGHT]
        out.append((tuple(str(Fraction(master[k])) for k in FIELDS),
                    int(light["max_content"]), int(light["max_average"])))
    require(bool(out), "no decoded HDR10 frames")
    return out


def metadata_both(a, path, root):
    # Strip the container from a diagnostic copy to prove the metadata really
    # exists in AV1 OBUs, rather than only being reported from the muxer.
    ivf = root / (path.name + ".metadata-only.ivf")
    run([a.ffmpeg, "-v", "error", "-y", "-i", path, "-map", "0:v:0", "-c:v", "copy", "-f", "ivf", ivf], root)
    native = metadata_frames(a.ffprobe, path, root)
    bitstream = metadata_frames(a.ffprobe, ivf, root)
    require(native == bitstream, "container and AV1 metadata OBU disagree")
    return bitstream


def fixture(a, root):
    root.mkdir(parents=True)
    raw, src = root / "raw.mkv", root / "source.mkv"
    hdr = ["-color_range", "tv", "-colorspace", "bt2020nc", "-color_primaries", "bt2020", "-color_trc", "smpte2084"]
    run([a.ffmpeg, "-v", "error", "-y", "-f", "lavfi", "-i", "testsrc2=size=160x96:rate=24:duration=2",
         "-f", "lavfi", "-i", "sine=frequency=997:sample_rate=48000:duration=2",
         "-map", "0:v", "-map", "1:a", "-pix_fmt", "yuv420p10le", "-c:v", "libsvtav1",
         "-preset", "11", "-crf", "35", "-svtav1-params",
         "lp=2:mastering-display=G(0.170,0.797)B(0.131,0.046)R(0.708,0.292)WP(0.3127,0.3290)L(1000,0.005):content-light=1000,400",
         *hdr, "-c:a", "aac", "-b:a", "128k", "-avoid_negative_ts", "disabled", raw], root)
    run([a.ffmpeg, "-v", "error", "-y", "-i", raw, "-map", "0", "-c", "copy",
         "-bsf:v", "av1_metadata=color_primaries=9:transfer_characteristics=16:matrix_coefficients=9:color_range=0",
         *hdr, "-avoid_negative_ts", "disabled", src], root)
    raw.unlink()
    v = probe(a.ffprobe, src, root)["streams"][0]
    require(tuple(v.get(k) for k in ("pix_fmt", "color_primaries", "color_transfer", "color_space", "color_range")) ==
            ("yuv420p10le", "bt2020", "smpte2084", "bt2020nc", "tv"), "HDR10 fixture signal differs")
    require(v.get("start_pts") == 0, "HDR10 fixture video origin differs")
    sig = metadata_both(a, src, root)
    require(len(sig) == 48 and all(s[1:] == (1000, 400) and Fraction(s[0][-1]) == 1000 for s in sig),
            "HDR10 fixture static values differ")
    return src, sig


def main():
    p = argparse.ArgumentParser()
    for name in ("ffmpeg", "ffprobe", "grav", "exe", "output"):
        p.add_argument("--" + name, type=Path, required=True)
    a = p.parse_args()
    for key in vars(a):
        setattr(a, key, getattr(a, key).resolve())
    a.output.mkdir(parents=True, exist_ok=True)
    summary = {"schema": 1, "scope": "FGS HDR10 metadata and static table cross-container", "status": "FAIL",
               "exe_sha256": sha(a.exe), "grav_sha256": sha(a.grav), "cases": {}}
    try:
        root = a.output / "Tester & ( ) ^ % ! -= \u4e2d\u6587"
        source, expected = fixture(a, root / "fixture")
        # Start with one genuinely grain-free HDR10 source, then use the
        # actual first output as the input to the replacement test.
        output, row = production(a, root / "hdr10-preset", source, "PRESET")
        require(metadata_both(a, output, root / "hdr10-preset") == expected, "HDR10 MKV metadata changed")
        row.update(hdr10_metadata="PASS", metadata_frames=len(expected), source_sha256=sha(source))
        summary["cases"]["hdr10-mkv-preset"] = row
        table = static_table(output.with_suffix(".tbl"), root / "static.tbl")
        out2, row2 = production(a, root / "hdr10-table-mp4", output, "TABLE", "70", "REPLACED", table,
                                container="MP4", audio="COPY", verifier=verify_mp4)
        require(metadata_both(a, out2, root / "hdr10-table-mp4") == expected, "HDR10 MP4 metadata changed")
        require(row2["table_sha256"] != row["table_sha256"], "replacement grain table unchanged")
        row2.update(hdr10_metadata="PASS", metadata_frames=len(expected), source_sha256=sha(output))
        summary["cases"]["hdr10-mp4-table-replace70"] = row2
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
