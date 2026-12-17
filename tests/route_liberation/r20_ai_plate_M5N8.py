"""Validate the production HDR OpenSVPFlow, Grain Plate and GPU Expand route."""
import argparse
from decimal import Decimal, ROUND_HALF_UP
from fractions import Fraction
import json
import os
from pathlib import Path
import shutil
import subprocess
import threading
import uuid
import zipfile

import route_benchmark as rb
import runtime_smoke as smoke
from r13_hdr_expand import check_clock, picture_pts, strict_open, yes_no
from r15_expand import geometry, packets, probe, write
from runtime_batch import review_output, visual_status

ROUTE = "r20-ai-plate"
SIGNAL = {"color_range": "tv", "color_space": "bt709", "color_primaries": "bt709"}
TRANSFER = {"SDR": "bt709"}


def check_name(name, source_rate, static=False):
    target = 2 * Fraction(source_rate)
    fps = (Decimal(target.numerator) / Decimal(target.denominator)).quantize(Decimal("0.001"), rounding=ROUND_HALF_UP)
    label = format(fps, "f").rstrip("0").rstrip(".").replace(".", "_")
    stem = Path(name).stem
    if (f"_NVAI{label}_FG_" not in stem or not stem.endswith("_STR80_FILMCLASSIC35" + ("S" if static else "D") + "_EXPNAT")
            or "_SDR_" in stem or Path(name).suffix != ".mkv"):
        raise ValueError("AI Grain Plate Expand output name differs")


def validate(kind, before, after, source_packets, output_packets, name, log):
    src, out = smoke.video(before), smoke.video(after)
    if any(out.get(key) != value for key, value in
           dict(SIGNAL, color_transfer=TRANSFER[kind]).items()):
        raise ValueError("Output HDR signal changed")
    if out.get("codec_name") != "hevc" or out.get("pix_fmt") != "yuv420p10le":
        raise ValueError("Output must be HEVC 10-bit 4:2:0")
    if (out["width"], out["height"]) != geometry(src, False):
        raise ValueError("Expand dimensions differ from the source geometry")
    if (smoke.known_sar(out) or 1) != (smoke.known_sar(src) or 1):
        raise ValueError("Sample aspect ratio changed")
    check_name(name, src["avg_frame_rate"], os.environ.get("FGS_R20_STATIC") == "1")
    encoded = next(t for t in smoke.packet_timeline(after, output_packets) if t[0] == "video")
    processed = picture_pts(log)
    evidence = check_clock(encoded[1], processed, encoded[3])
    if (len(encoded[1]) != int(out["nb_read_frames"]) or
            not smoke.r04_rate_matches(src, out)):
        raise ValueError("Decoded frame count or doubled cadence differs")
    evidence.update(smoke.verify_r03_packets(before, after, source_packets, output_packets, None))
    return dict(evidence, signal="PASS", geometry="PASS", naming="PASS")


def run_case(kind, source, exe, ffmpeg, plate, svp, folder, cancel, row):
    ffprobe = ffmpeg.with_name("ffprobe.exe")
    # Keep the original container and timestamps while encoding into an isolated workspace.
    if not source.is_file():
        raise FileNotFoundError(source)
    source_hash = rb.sha256(source)
    row.update(source=str(source), source_sha256=source_hash)
    before, source_packets = probe(source, ffprobe), packets(source, ffprobe)
    if os.environ.get("FGS_R20_STATIC") == "1":
        missing = (None, "", "unknown", "unspecified")
        if not any(smoke.video(before).get(key) in missing for key in ("color_space", "color_primaries", "color_transfer")):
            raise ValueError("Expected SDR source with at least one missing color tag")
    write(folder / "source_probe.json", before)
    write(folder / "source_packets.json", source_packets)
    workspace = folder / "isolated & ( ) ^ % !"
    workspace.mkdir()
    test_input = workspace / ("input" + source.suffix)
    shutil.copy2(source, test_input)
    if rb.sha256(test_input) != source_hash:
        raise ValueError("Isolated input hash differs")
    args = [rb.powershell_path(), "-NoProfile", "-STA", "-ExecutionPolicy", "Bypass",
            "-File", rb.HERE / "Run_R17Adapter.ps1", "-Exe", exe, "-Root", workspace,
            "-InputFile", test_input, "-Ffmpeg", ffmpeg, "-Plate", plate,
            "-ExpectRoute", ROUTE]
    print(f"Running {kind}: NVEncC AI 2x, Grain Plate, GPU Expand Canvas", flush=True)
    log_path = folder / "runtime.log"
    row["process"] = rb.run_process(args, folder, log_path, 800, cancel)
    log = log_path.read_text(encoding="utf-8", errors="replace")
    outputs = list((workspace / "output").glob("*.mkv"))
    if len(outputs) == 1:
        output = outputs[0]
        row.update(output=str(output), output_sha256=rb.sha256(output))
        after, output_packets = probe(output, ffprobe), packets(output, ffprobe)
        write(folder / "output_probe.json", after)
        write(folder / "output_packets.json", output_packets)
    if (row["process"]["status"] != "PASS" or len(outputs) != 1 or
            "[RL R20] preflight PASS:" not in log or
            f"[RL R17] actual prepared graph PASS: {ROUTE}" not in log):
        raise ValueError("Required production route did not complete. See runtime.log.")
    row["media"] = validate(kind, before, after, source_packets, output_packets, output.name, log)
    row["automatic"] = "PASS"
    row["visual"] = review_output(kind + " (picture, border, grain, motion and sync)", output,
                                  opener=strict_open if os.name == "nt" else None, confirm=yes_no)
    row["status"] = "PASS" if row["visual"] == "PASS" else "FAIL"


def self_test():
    good = "input_HEVC_NVAI47_952_FG_TEST_STR80_FILMCLASSIC35D_EXPNAT.mkv"
    check_name(good, "24000/1001")
    check_name(good.replace("35D", "35S"), "24000/1001", static=True)
    check_name(good.replace("47_952", "60"), "30/1")
    for bad in (good.replace("NVAI", "SVP"), good.replace("47_952", "60"),
                good.replace("_FG_", "_SDR_Hable_FG_"),
                good.replace("_EXPNAT", ""), good.replace(".mkv", ".mp4")):
        try:
            check_name(bad, "24000/1001")
        except ValueError:
            continue
        raise AssertionError("Wrong output name accepted: " + bad)
    wrapper = (rb.HERE / "Run_R17Adapter.ps1").read_text(encoding="utf-8-sig")
    import re
    dispatch = re.search(r"if\(\$ExpectRoute -in @\(([^)]*)\)\)\s*\{\s*\$target=\(Resolve-Path -LiteralPath \$SvpRoot\)", wrapper)
    if not dispatch or tuple(re.findall(r"'([^']+)'", dispatch.group(1))) != ("r17-svp-plate", "r19-hdr-svp-plate"):
        raise AssertionError("OpenSVPFlow junction dispatch includes an unsupported route")
    print("PASS AI Expand output naming and SVP junction dispatch checks")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--self-test", action="store_true")
    if parser.parse_args().self_test:
        self_test()
        return 0
    package = Path(os.environ["FGS_R20_PACKAGE"]).resolve()
    folder = package / "RouteBenchmarkResults" / ("Results_RL_R20_" + uuid.uuid4().hex[:12])
    folder.mkdir(parents=True)
    summary = {"case_mode": "untagged-static" if os.environ.get("FGS_R20_STATIC") == "1" else "tagged-dynamic", "schema": 1, "status": "FAIL", "visual": "NOT_RUN", "cases": [
        {"kind": kind, "status": "NOT_RUN", "visual": "NOT_RUN"} for kind in TRANSFER]}
    cancel = threading.Event()
    try:
        exe = (package / "FilmGrain_Studio_RL_R20_M5N8.exe").resolve(strict=True)
        proof_path = package / "RL_R20_CI_PROOF.txt"
        proof = dict(line.split("=", 1) for line in proof_path.read_text(encoding="ascii").splitlines() if "=" in line)
        ffmpeg, plate, nvenc = (Path(os.environ[key]).resolve(strict=True) for key in
                              ("FGS_R20_FFMPEG", "FGS_R20_PLATE", "FGS_R20_NVENC"))
        os.environ["FGS_RL_R12_NVENC_DIR"] = str(nvenc.parent)
        summary["hashes"] = {key: rb.sha256(path) for key, path in (
            ("exe", exe), ("ffmpeg", ffmpeg), ("ffprobe", ffmpeg.with_name("ffprobe.exe")),
            ("plate", plate), ("nvenc", nvenc),
            ("adapter", rb.HERE / "RouteRuntimeAdapter.cs"))}
        if summary["hashes"]["exe"] != proof["ExecutableSHA256"].lower():
            raise ValueError("Candidate EXE SHA256 mismatch")
        summary["commit"] = proof["GitCommit"]
        shutil.copy2(proof_path, folder / "CI_PROOF.txt")
        for row in summary["cases"]:
            kind = row["kind"]
            source = Path(os.environ["FGS_R20_SDR"])
            case = folder / kind
            case.mkdir()
            row["status"] = "FAIL"
            try:
                run_case(kind, source, exe, ffmpeg, plate, None, case, cancel, row)
            except Exception as exc:
                row["reason"] = str(exc)
        summary["visual"] = visual_status(summary["cases"])
        if all(row["status"] == "PASS" for row in summary["cases"]):
            summary["status"] = "PASS"
    except KeyboardInterrupt:
        cancel.set()
        summary["reason"] = "cancelled"
    except Exception as exc:
        summary["reason"] = str(exc)
    finally:
        write(folder / "summary.json", summary)
        archive = folder.with_suffix(".zip")
        with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED) as result:
            for directory in (folder, folder / "SDR"):
                if directory.is_dir():
                    for item in sorted(directory.iterdir()):
                        if item.is_file():
                            result.write(item, item.relative_to(folder))
        print(json.dumps(summary, ensure_ascii=False, indent=2))
        print("Return:", archive)
    return 0 if summary["status"] == "PASS" else 1


if __name__ == "__main__":
    raise SystemExit(main())
