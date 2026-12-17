"""Validate 10-bit HDR NVEncC AI with Grain Plate and S4 borders."""
import argparse
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import threading
import uuid
import zipfile

import route_benchmark as rb
import runtime_smoke as smoke
from r13_hdr_expand import check_clock, picture_pts
from r15_expand import geometry, write
from r19_hdr_svp_plate import (TRANSFER, check_name as check_svp_name, run_case,
                               validate as validate_hdr_expand)
from runtime_batch import visual_status

CASES = (("PQ", "sdr-ai-overlay"), ("HLG", "sdr-ai-overlay"))


def check_name(name, source_rate):
    match = re.search(r"_NVAI([0-9]+(?:_[0-9]{1,3})?)_SDR_Spline_FILMCLASSIC35D\.mkv$", name)
    if not match or "_FG_" in name:
        raise ValueError("SDR AI Overlay output name differs")
    check_svp_name(f"input_HEVC_SVP{match.group(1)}G_FG_TEST_STR80_FILMCLASSIC35D_EXPNAT.mkv", source_rate)


def validate(kind, before, after, source_packets, output_packets, name, log):
    src, out = smoke.video(before), smoke.video(after)
    if src.get("color_transfer") != TRANSFER[kind]:
        raise ValueError("Wrong HDR source transfer")
    if any(out.get(k)!=v for k,v in dict(color_range="tv", color_space="bt709", color_primaries="bt709",
                                        color_transfer="bt709", codec_name="hevc", pix_fmt="yuv420p10le").items()):
        raise ValueError("Output must be BT.709 TV HEVC Main10")
    if (out["width"], out["height"]) != (src["width"], src["height"]):
        raise ValueError("Overlay dimensions changed")
    check_name(name, src["avg_frame_rate"])
    encoded = next(t for t in smoke.packet_timeline(after, output_packets) if t[0] == "video")
    evidence = check_clock(encoded[1], picture_pts(log), encoded[3])
    if len(encoded[1]) != int(out["nb_read_frames"]) or not smoke.r04_rate_matches(src,out):
        raise ValueError("Decoded frame count or doubled cadence differs")
    evidence.update(smoke.verify_r03_packets(before, after, source_packets, output_packets, None))
    return dict(evidence, signal="PASS", geometry="PASS", naming="PASS")


def ai_expand_name(name):
    if not re.search(r"_NVAI[0-9]+(?:_[0-9]{1,3})?_FG_", name):
        raise ValueError("HDR AI Expand output name differs")
    return re.sub(r"_NVAI([0-9]+(?:_[0-9]{1,3})?)_FG_", r"_SVP\1G_FG_", name, count=1)


def validate_ai_expand(kind, before, after, source_packets, output_packets, name, log):
    return validate_hdr_expand(kind, before, after, source_packets, output_packets, ai_expand_name(name), log)


def sdr_lut_overlay_reference_name(name, gpu=False):
    mode = "G" if gpu else "C"
    match = re.search(r"_NVAI([0-9]+(?:_[0-9]{1,3})?)_LUT_.+_75_" + mode + r"_SDR_Spline\.mkv$", name)
    if not match or "_FG_" in name or "_FILM" in name:
        raise ValueError("SDR AI " + ("GPU" if gpu else "CPU") + " LUT output name differs")
    return f"input_HEVC_NVAI{match.group(1)}_SDR_Spline_FILMCLASSIC35D.mkv"


def validate_sdr_ai_lut(kind, before, after, source_packets, output_packets, name, log):
    reference = sdr_lut_overlay_reference_name(name)
    return validate(kind, before, after, source_packets, output_packets, reference, log)


def validate_sdr_ai_gpu_lut(kind, before, after, source_packets, output_packets, name, log):
    reference = sdr_lut_overlay_reference_name(name, gpu=True)
    return validate(kind, before, after, source_packets, output_packets, reference, log)


def validate_sdr_ai_gpu_plate(kind, before, after, source_packets, output_packets, name, log):
    match = re.search(r"_NVAI([0-9]+(?:_[0-9]{1,3})?)_FG_.+_STR80_LUT_.+_75_G_SDR_Spline\.mkv$", name)
    if not match or "_FILM" in name:
        raise ValueError("R26 GPU LUT Plate naming differs")
    reference = f"input_HEVC_NVAI{match.group(1)}_SDR_Spline_FILMCLASSIC35D.mkv"
    return validate(kind, before, after, source_packets, output_packets, reference, log)


def validate_sdr_ai_gpu_expand(kind, before, after, source_packets, output_packets, name, log):
    src, out = smoke.video(before), smoke.video(after)
    match = re.search(r"_NVAI([0-9]+(?:_[0-9]{1,3})?)_FG_.+_STR80_LUT_.+_75_G_SDR_Spline_FILMCLASSIC35D_EXPNAT\.mkv$", name)
    if not match:
        raise ValueError("R27 GPU LUT Plate Expand naming differs")
    check_name(f"input_HEVC_NVAI{match.group(1)}_SDR_Spline_FILMCLASSIC35D.mkv", src["avg_frame_rate"])
    if src.get("color_transfer") != TRANSFER[kind] or any(out.get(k)!=v for k,v in dict(color_range="tv", color_space="bt709", color_primaries="bt709", color_transfer="bt709", codec_name="hevc", pix_fmt="yuv420p10le").items()):
        raise ValueError("R27 output must be BT.709 TV HEVC Main10")
    if (out["width"], out["height"]) != geometry(src, False) or (smoke.known_sar(out) or 1) != (smoke.known_sar(src) or 1):
        raise ValueError("R27 Expand geometry or SAR differs")
    encoded = next(t for t in smoke.packet_timeline(after, output_packets) if t[0] == "video")
    evidence = check_clock(encoded[1], picture_pts(log), encoded[3])
    if len(encoded[1]) != int(out["nb_read_frames"]) or not smoke.r04_rate_matches(src,out):
        raise ValueError("Decoded frame count or doubled cadence differs")
    evidence.update(smoke.verify_r03_packets(before, after, source_packets, output_packets, None))
    return dict(evidence, signal="PASS", geometry="PASS", naming="PASS")


def select_hlg(package):
    selected = subprocess.run([rb.powershell_path(), "-NoProfile", "-STA", "-ExecutionPolicy",
                               "Bypass", "-File", str(package / "Start_RL_R23_K6Q8.ps1"), "-SelectHlg"],
                              capture_output=True, check=True)
    return Path(selected.stdout.decode("utf-8-sig").splitlines()[-1])


def tool_version(path, flag):
    result = subprocess.run([str(path), flag], capture_output=True, check=True, timeout=30)
    return (result.stdout + result.stderr).decode("utf-8", errors="replace").strip()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--self-test", action="store_true")
    parser.add_argument("--hlg-expand", action="store_true")
    parser.add_argument("--sdr-ai-lut", action="store_true")
    parser.add_argument("--sdr-ai-gpu-lut", action="store_true")
    parser.add_argument("--sdr-ai-gpu-plate", action="store_true")
    parser.add_argument("--sdr-ai-gpu-expand", action="store_true")
    options = parser.parse_args()
    if options.self_test:
        check_name("input_HEVC_NVAI47_952_SDR_Spline_FILMCLASSIC35D.mkv", "24000/1001")
        check_name("input_HEVC_NVAI100_SDR_Spline_FILMCLASSIC35D.mkv", "50/1")
        good = "input_HEVC_NVAI100_FG_TEST_STR80_FILMCLASSIC35D_EXPNAT.mkv"
        check_svp_name(ai_expand_name(good), "50/1")
        for bad in (good.replace("NVAI100", "SVP100G"), good.replace("NVAI100", "NVAI50"),
                    good.replace("_EXPNAT", ""), good.replace("_FG_", "_SDR_Spline_FG_")):
            try:
                check_svp_name(ai_expand_name(bad), "50/1")
            except ValueError:
                continue
            raise AssertionError("Wrong HDR AI Expand output name accepted: " + bad)
        check_name(sdr_lut_overlay_reference_name("input_HEVC_NVAI48_LUT_K8P5_75_C_SDR_Spline.mkv"), "24/1")
        good_gpu = "input_HEVC_NVAI48_LUT_Q7M4_75_G_SDR_Spline.mkv"
        check_name(sdr_lut_overlay_reference_name(good_gpu, gpu=True), "24/1")
        for bad in (good_gpu.replace("_75_G_", "_75_C_"), good_gpu.replace("_75_G_", "_100_G_"),
                    good_gpu.replace("_LUT_", "_FG_TEST_LUT_"), good_gpu.replace(".mkv", "_FILMCLASSIC35D.mkv")):
            try:
                sdr_lut_overlay_reference_name(bad, gpu=True)
            except ValueError:
                continue
            raise AssertionError("Wrong GPU LUT output name accepted: " + bad)
        return 0

    cases = (("HLG", "hdr-ai-expand"),) if options.hlg_expand else CASES
    if options.sdr_ai_lut or options.sdr_ai_gpu_lut:
        cases = (("PQ", "sdr-ai-gpu-lut" if options.sdr_ai_gpu_lut else "sdr-ai-cpu-lut"),)
    if options.sdr_ai_gpu_plate or options.sdr_ai_gpu_expand:
        cases = (("PQ", "sdr-ai-gpu-lut-plate-expand" if options.sdr_ai_gpu_expand else "sdr-ai-gpu-lut-plate"),)
    package = Path(os.environ["FGS_R23_PACKAGE"]).resolve()
    folder = package / "RouteBenchmarkResults" / (("Results_RL_R27_" if options.sdr_ai_gpu_expand else "Results_RL_R26_" if options.sdr_ai_gpu_plate else "Results_RL_R23_") + uuid.uuid4().hex[:12])
    folder.mkdir(parents=True)
    rows = [{"kind": kind, "border": border, "status": "NOT_RUN", "visual": "NOT_RUN"}
            for kind, border in cases]
    summary = {"schema": 1, "status": "FAIL", "visual": "NOT_RUN", "cases": rows}
    cancel = threading.Event()
    try:
        exe_name = "FilmGrain_Studio_RL_R23_C4N7.exe" if options.hlg_expand else "FilmGrain_Studio_RL_R23_T7M9.exe"
        if options.sdr_ai_lut or options.sdr_ai_gpu_lut:
            exe_name = "FilmGrain_Studio_RL_R25_Q7M4.exe" if options.sdr_ai_gpu_lut else "FilmGrain_Studio_RL_R24_K8P5.exe"
        if options.sdr_ai_gpu_plate:
            exe_name = "FilmGrain_Studio_RL_R26_B8N6.exe"
        if options.sdr_ai_gpu_expand:
            exe_name = "FilmGrain_Studio_RL_R27_J6P3.exe"
        exe = (package / exe_name).resolve(strict=True)
        proof_path = package / "RL_R23_CI_PROOF.txt"
        proof = dict(line.split("=", 1) for line in proof_path.read_text(encoding="ascii").splitlines() if "=" in line)
        ffmpeg, nvenc = (Path(os.environ["FGS_R23_" + key]).resolve(strict=True)
                                   for key in ("FFMPEG", "NVENC"))
        ffprobe = ffmpeg.with_name("ffprobe.exe")
        summary["tools"] = {key: {"path": str(path), "sha256": rb.sha256(path), "version": tool_version(path, flag)}
                            for key, path, flag in (("nvenc", nvenc, "--version"), ("ffmpeg", ffmpeg, "-version"),
                                                    ("ffprobe", ffprobe, "-version"))}
        if not re.search(r"\b9\.42\b", summary["tools"]["nvenc"]["version"]):
            raise ValueError("This comparison uses NVEncC 9.42")
        if rb.sha256(exe) != proof["ExecutableSHA256"].lower():
            raise ValueError("Candidate EXE SHA256 mismatch")
        summary["commit"] = proof["GitCommit"]
        shutil.copy2(proof_path, folder / "CI_PROOF.txt")
        os.environ["FGS_RL_R12_NVENC_DIR"] = str(nvenc.parent)
        plate = None
        if options.hlg_expand or options.sdr_ai_gpu_plate or options.sdr_ai_gpu_expand:
            plate = Path(os.environ["FGS_R23_PLATE"]).resolve(strict=True)
            summary["plate"] = {"path": str(plate), "sha256": rb.sha256(plate)}
        for row in rows:
            kind, border = row["kind"], row["border"]
            if not options.hlg_expand and kind == "HLG" and rows[0]["status"] != "PASS":
                row["reason"] = "PQ representative case did not pass"
                continue
            route = "r23-hdr-ai-expand" if options.hlg_expand else "r23-hdr-sdr-ai-overlay"
            if options.sdr_ai_lut or options.sdr_ai_gpu_lut:
                route = "r25-hdr-sdr-ai-gpu-lut" if options.sdr_ai_gpu_lut else "r24-hdr-sdr-ai-cpu-lut"
            if options.sdr_ai_gpu_plate:
                route = "r26-hdr-sdr-ai-gpu-lut-plate"
            if options.sdr_ai_gpu_expand:
                route = "r27-hdr-sdr-ai-gpu-lut-plate-expand"
            case = folder / f"{kind}-{border}"
            case.mkdir()
            row["status"] = "FAIL"
            try:
                if options.hlg_expand:
                    source = Path(os.environ["FGS_R23_HLG"]).resolve(strict=True)
                    validator = validate_ai_expand
                    label = "HLG HDR Expand (color, border, grain, motion and audio sync)"
                else:
                    source = (Path(os.environ["FGS_R23_PQ"]).resolve(strict=True)
                              if kind == "PQ" else select_hlg(package))
                    validator = validate
                    label = kind + " to SDR (color, border, motion and audio sync)"
                lut = None
                if options.sdr_ai_lut or options.sdr_ai_gpu_lut or options.sdr_ai_gpu_plate or options.sdr_ai_gpu_expand:
                    lut = case / ("J6P3.cube" if options.sdr_ai_gpu_expand else "B8N6.cube" if options.sdr_ai_gpu_plate else "Q7M4.cube" if options.sdr_ai_gpu_lut else "K8P5.cube")
                    lut.write_text("LUT_3D_SIZE 2\n0 0 0\n0.9 0 0\n0 1 0\n0.9 1 0\n0 0 1\n0.9 0 1\n0 1 1\n0.9 1 1\n", encoding="ascii")
                    validator = validate_sdr_ai_gpu_lut if options.sdr_ai_gpu_lut else validate_sdr_ai_lut
                    label = "PQ to SDR + AI + " + ("GPU" if options.sdr_ai_gpu_lut else "CPU") + " LUT (color, motion and audio sync)"
                if options.sdr_ai_gpu_plate:
                    validator = validate_sdr_ai_gpu_plate
                    label = "PQ to SDR + AI + GPU LUT + Grain Plate (color, grain, motion and audio sync)"
                if options.sdr_ai_gpu_expand:
                    validator = validate_sdr_ai_gpu_expand
                    label = "PQ to SDR + AI + GPU LUT + Grain Plate + Expand (color, grain, border, motion and audio sync)"
                run_case(kind, source, exe, ffmpeg, plate, None, case, cancel, row,
                         route=route, preflight=f"[RL R23] preflight PASS: {route}", validator=validator,
                         lut=lut, review_label=label)
            except Exception as exc:
                row["reason"] = str(exc)
        summary["visual"] = visual_status(rows)
        if all(row["status"] == "PASS" for row in rows):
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
            for directory in (folder, *(folder / f"{k}-{b}" for k, b in cases)):
                if directory.is_dir():
                    for item in sorted(directory.iterdir()):
                        if item.is_file() and item.suffix in (".json", ".log", ".txt", ".cube"):
                            result.write(item, item.relative_to(folder))
        print(json.dumps(summary, ensure_ascii=False, indent=2))
        print("Return:", archive)
    return 0 if summary["status"] == "PASS" else 1


if __name__ == "__main__":
    raise SystemExit(main())
