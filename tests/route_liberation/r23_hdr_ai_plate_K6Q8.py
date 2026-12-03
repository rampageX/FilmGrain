"""Validate 10-bit HDR NVEncC AI with Grain Plate and S4 borders."""
import argparse
from functools import partial
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
from statistics import median
import threading
import uuid
import zipfile

import route_benchmark as rb
import runtime_smoke as smoke
from r13_hdr_expand import check_clock, picture_pts
from r15_expand import geometry, write
from r19_hdr_svp_plate import SIGNAL, TRANSFER, check_name as check_svp_name, run_case
from runtime_batch import visual_status
from r21_pc_levels import run_checked

CASES = (("HLG", "overlay-grade"),)


def check_name(name, source_rate, border, base_lut=None):
    if border == "overlay-grade":
        grade = r"_CC_[0-9a-f]{8}_C" if base_lut is None else re.escape(f"_LUT_{base_lut}_75") + r"_CC_[0-9a-f]{12}_C"
        name, count = re.subn(grade + r"(?=_FILMCLASSIC35D)", "", name)
        if count != 1:
            raise ValueError("Composed Color Grade name missing")
    stem = Path(name).stem
    suffix = "_STR80_FILMCLASSIC35D" + ("_EXPNAT" if border == "expand" else "")
    if not stem.endswith(suffix) or not re.search(r"_NVAI[0-9]+(?:_[0-9]{1,3})?_FG_", stem):
        raise ValueError("HDR AI Grain Plate border name differs")
    # Reuse the existing HDR 2x name contract after translating the engine and mode tokens.
    translated = re.sub(r"_NVAI([0-9]+(?:_[0-9]{1,3})?)_FG_", r"_SVP\1G_FG_", name, count=1)
    if border in ("overlay", "overlay-grade"):
        translated = str(Path(translated).with_suffix("")) + "_EXPNAT.mkv" if Path(name).suffix == ".mkv" else translated
    check_svp_name(translated, source_rate)


def validate(kind, before, after, source_packets, output_packets, name, log, *, border, base_lut=None):
    src, out = smoke.video(before), smoke.video(after)
    if any(out.get(key) != value for key, value in dict(SIGNAL, color_transfer=TRANSFER[kind]).items()):
        raise ValueError("Output HDR signal changed")
    if out.get("codec_name") != "hevc" or out.get("pix_fmt") != "yuv420p10le":
        raise ValueError("Output must be HEVC 10-bit 4:2:0")
    expected = geometry(src, False) if border == "expand" else (src["width"], src["height"])
    if (out["width"], out["height"]) != expected:
        raise ValueError("Output geometry differs")
    if border == "expand" and (smoke.known_sar(out) or 1) != (smoke.known_sar(src) or 1):
        raise ValueError("Expand sample aspect ratio changed")
    check_name(name, src["avg_frame_rate"], border, base_lut)
    encoded = next(t for t in smoke.packet_timeline(after, output_packets) if t[0] == "video")
    evidence = check_clock(encoded[1], picture_pts(log), encoded[3])
    if len(encoded[1]) != int(out["nb_read_frames"]) or not smoke.r04_rate_matches(src, out):
        raise ValueError("Decoded frame count or doubled cadence differs")
    evidence.update(smoke.verify_r03_packets(before, after, source_packets, output_packets, None))
    return dict(evidence, signal="PASS", geometry="PASS", naming="PASS")


def select_hlg(package):
    selected = subprocess.run([rb.powershell_path(), "-NoProfile", "-STA", "-ExecutionPolicy",
                               "Bypass", "-File", str(package / "Start_RL_R23_N6K4.ps1"), "-SelectHlg"],
                              capture_output=True, check=True)
    return Path(selected.stdout.decode("utf-8-sig").splitlines()[-1])


def tool_version(path, flag):
    result = subprocess.run([str(path), flag], capture_output=True, check=True, timeout=30)
    return (result.stdout + result.stderr).decode("utf-8", errors="replace").strip()


def check_sdr_ai_boundary(ffmpeg, nvenc, case):
    # Reproduce the unqualified 10-bit TV BT.709 input to the 8-bit AI producer.
    # This fixture isolates code values from tonemap, grain, and compositor effects.
    case.mkdir()
    log_path = case / "boundary.log"
    source = case / "bt709_10bit.mkv"
    filtered = case / "ai_8bit.nut"
    raw = case / "samples.yuv"
    tags = ["-color_range", "tv", "-color_primaries", "bt709",
            "-color_trc", "bt709", "-colorspace", "bt709"]
    prefix = [ffmpeg, "-hide_banner", "-loglevel", "error", "-y"]
    run_checked(prefix + ["-f", "lavfi", "-i", "nullsrc=s=640x360:r=24",
                "-vf", "format=yuv420p10le,geq=lum='64+124*floor(X/80)':cb=512:cr=512",
                "-frames:v", "24", "-c:v", "hevc_nvenc", "-profile:v", "main10",
                "-pix_fmt", "p010le", "-preset", "p4", "-tune", "lossless"] + tags + [source], log_path, case)
    run_checked([nvenc, "--avsw", "-i", source, "--avsync", "vfr",
                 "--vpp-nvvfx-framegen", "mode=medium,multiplier=2,autoshotchange=true",
                 "-c", "raw", "--output-depth", "8", "--output-csp", "yuv420",
                 "--colormatrix", "auto", "--colorprim", "auto", "--transfer", "auto",
                 "--output-format", "nut", "-o", filtered], log_path, case)
    packet_json = run_checked([ffmpeg.with_name("ffprobe.exe"), "-v", "error", "-select_streams", "v:0",
                               "-show_entries", "packet=pts_time", "-of", "json", filtered], log_path, case)
    pts = [float(packet["pts_time"]) for packet in json.loads(packet_json)["packets"]]
    if len(pts) not in (47, 48) or any(abs((b-a)-1/48) > 0.002 for a,b in zip(pts,pts[1:])):
        raise ValueError("SDR boundary probe did not preserve 2x cadence")
    run_checked(prefix + ["-i", filtered, "-vf", "select=between(n\\,4\\,9)", "-frames:v", "6",
                          "-fps_mode", "passthrough", "-pix_fmt", "yuv420p", "-f", "rawvideo", raw], log_path, case)
    data = raw.read_bytes()
    frame_size = 640 * 360 * 3 // 2
    if len(data) != 6 * frame_size:
        raise ValueError("SDR boundary probe did not produce six decoded frames")
    expected = [16 + 31 * i for i in range(8)]
    patches = [[median(data[start+160*640+i*80+28:start+160*640+i*80+52])
                for i in range(8)] for start in range(0, len(data), frame_size)]
    error = max(abs(patch - reference) for frame in patches for patch, reference in zip(frame, expected))
    parity = max(abs(a-b) for x, y in zip(patches[::2], patches[1::2]) for a, b in zip(x, y))
    result = {"scope": "10-bit TV BT.709 producer boundary only", "expected": expected,
              "patches": patches, "frame_count": len(pts), "max_code_error": error, "max_adjacent_code_delta": parity,
              "status": "PASS" if error <= 2 and parity <= 1 else "FAIL"}
    write(case / "metrics.json", result)
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--self-test", action="store_true")
    if parser.parse_args().self_test:
        for border in ("overlay", "expand", "overlay-grade"):
            ext = "_EXPNAT" if border == "expand" else ""
            name = f"input_HEVC_NVAI47_952_FG_TEST_STR80_FILMCLASSIC35D{ext}.mkv"
            if border == "overlay-grade":
                name = name.replace("_FILMCLASSIC", "_CC_1234abcd_C_FILMCLASSIC")
            check_name(name, "24000/1001", border)
            for bad in (name.replace("NVAI", "SVP"), name.replace("47_952", "60"),
                        name.replace("_FG_", "_SDR_Hable_FG_"), name.replace(".mkv", ".mp4"),
                        name.replace("_CC_1234abcd_C", "") if border == "overlay-grade" else name.replace("STR80", "STR81")):
                try:
                    check_name(bad, "24000/1001", border)
                except ValueError:
                    continue
                raise AssertionError("Wrong output name accepted: " + bad)
        check_name("input_HEVC_NVAI100_FG_TEST_STR80_LUT_R23_HLG_75_CC_123456abcdef_C_FILMCLASSIC35D.mkv",
                   "50/1", "overlay-grade", "R23_HLG")
        return 0

    package = Path(os.environ["FGS_R23_PACKAGE"]).resolve()
    folder = package / "RouteBenchmarkResults" / ("Results_RL_R23_" + uuid.uuid4().hex[:12])
    folder.mkdir(parents=True)
    rows = [{"kind": kind, "border": border, "status": "NOT_RUN", "visual": "NOT_RUN"}
            for kind, border in CASES]
    summary = {"schema": 1, "status": "FAIL", "visual": "NOT_RUN", "cases": rows}
    cancel = threading.Event()
    try:
        exe = (package / "FilmGrain_Studio_RL_R23_N6K4.exe").resolve(strict=True)
        proof_path = package / "RL_R23_CI_PROOF.txt"
        proof = dict(line.split("=", 1) for line in proof_path.read_text(encoding="ascii").splitlines() if "=" in line)
        ffmpeg, plate, nvenc = (Path(os.environ["FGS_R23_" + key]).resolve(strict=True)
                                   for key in ("FFMPEG", "PLATE", "NVENC"))
        ffprobe = ffmpeg.with_name("ffprobe.exe")
        summary["tools"] = {key: {"path": str(path), "sha256": rb.sha256(path), "version": tool_version(path, flag)}
                            for key, path, flag in (("nvenc", nvenc, "--version"), ("ffmpeg", ffmpeg, "-version"),
                                                    ("ffprobe", ffprobe, "-version"))}
        if not re.search(r"\b9\.42\b", summary["tools"]["nvenc"]["version"]):
            raise ValueError("This comparison uses NVEncC 9.42")
        if rb.sha256(exe) != proof["ExecutableSHA256"].lower():
            raise ValueError("Candidate EXE SHA256 mismatch")
        summary["commit"] = proof["GitCommit"]
        summary["plate_sha256"] = rb.sha256(plate)
        shutil.copy2(proof_path, folder / "CI_PROOF.txt")
        os.environ["FGS_RL_R12_NVENC_DIR"] = str(nvenc.parent)
        for row in rows:
            kind, border = row["kind"], row["border"]
            route = f"r23-hdr-ai-{border}"
            case = folder / f"{kind}-{border}"
            case.mkdir()
            row["status"] = "FAIL"
            try:
                source = select_hlg(package)
                lut = case / "R23_HLG.cube"
                # A small non-identity color transform in the source code domain.
                lut.write_text("LUT_3D_SIZE 2\n0 0 0\n0.96 0 0\n0 0.98 0\n0.96 0.98 0\n"
                               "0 0 1\n0.96 0 1\n0 0.98 1\n0.96 0.98 1\n", encoding="ascii")
                row["base_lut_sha256"] = rb.sha256(lut)
                run_case(kind, source, exe, ffmpeg, plate, None, case, cancel, row,
                         route=route, preflight=f"[RL R23] preflight PASS: {route}",
                         validator=partial(validate, border=border, base_lut=lut.stem), lut=lut)
            except Exception as exc:
                row["reason"] = str(exc)
        summary["visual"] = visual_status(rows)
        diagnostic = folder / "SDR-AI-boundary"
        try:
            summary["sdr_ai_boundary"] = check_sdr_ai_boundary(ffmpeg, nvenc, diagnostic)
        except Exception as exc:
            summary["sdr_ai_boundary"] = {"status": "FAIL", "reason": str(exc)}
        if all(row["status"] == "PASS" for row in rows) and summary["sdr_ai_boundary"]["status"] == "PASS":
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
            for directory in (folder, folder / "SDR-AI-boundary", *(folder / f"{k}-{b}" for k, b in CASES)):
                if directory.is_dir():
                    for item in sorted(directory.iterdir()):
                        if item.is_file() and item.suffix in (".json", ".log", ".txt", ".cube"):
                            result.write(item, item.relative_to(folder))
        print(json.dumps(summary, ensure_ascii=False, indent=2))
        print("Return:", archive)
    return 0 if summary["status"] == "PASS" else 1


if __name__ == "__main__":
    raise SystemExit(main())
