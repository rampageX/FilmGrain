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
from r15_expand import write
from r19_hdr_svp_plate import TRANSFER, check_name as check_svp_name, run_case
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


def select_hlg(package):
    selected = subprocess.run([rb.powershell_path(), "-NoProfile", "-STA", "-ExecutionPolicy",
                               "Bypass", "-File", str(package / "Start_RL_R23_T7M9.ps1"), "-SelectHlg"],
                              capture_output=True, check=True)
    return Path(selected.stdout.decode("utf-8-sig").splitlines()[-1])


def tool_version(path, flag):
    result = subprocess.run([str(path), flag], capture_output=True, check=True, timeout=30)
    return (result.stdout + result.stderr).decode("utf-8", errors="replace").strip()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--self-test", action="store_true")
    if parser.parse_args().self_test:
        check_name("input_HEVC_NVAI47_952_SDR_Spline_FILMCLASSIC35D.mkv", "24000/1001")
        check_name("input_HEVC_NVAI100_SDR_Spline_FILMCLASSIC35D.mkv", "50/1")
        return 0

    package = Path(os.environ["FGS_R23_PACKAGE"]).resolve()
    folder = package / "RouteBenchmarkResults" / ("Results_RL_R23_" + uuid.uuid4().hex[:12])
    folder.mkdir(parents=True)
    rows = [{"kind": kind, "border": border, "status": "NOT_RUN", "visual": "NOT_RUN"}
            for kind, border in CASES]
    summary = {"schema": 1, "status": "FAIL", "visual": "NOT_RUN", "cases": rows}
    cancel = threading.Event()
    try:
        exe = (package / "FilmGrain_Studio_RL_R23_T7M9.exe").resolve(strict=True)
        proof_path = package / "RL_R23_CI_PROOF.txt"
        proof = dict(line.split("=", 1) for line in proof_path.read_text(encoding="ascii").splitlines() if "=" in line)
        ffmpeg, nvenc, pq = (Path(os.environ["FGS_R23_" + key]).resolve(strict=True)
                                   for key in ("FFMPEG", "NVENC", "PQ"))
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
        for row in rows:
            kind, border = row["kind"], row["border"]
            if kind == "HLG" and rows[0]["status"] != "PASS":
                row["reason"] = "PQ representative case did not pass"
                continue
            route = "r23-hdr-sdr-ai-overlay"
            case = folder / f"{kind}-{border}"
            case.mkdir()
            row["status"] = "FAIL"
            try:
                source = pq if kind == "PQ" else select_hlg(package)
                run_case(kind, source, exe, ffmpeg, None, None, case, cancel, row,
                         route=route, preflight=f"[RL R23] preflight PASS: {route}", validator=validate,
                         review_label=kind + " to SDR (color, border, motion and audio sync)")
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
            for directory in (folder, *(folder / f"{k}-{b}" for k, b in CASES)):
                if directory.is_dir():
                    for item in sorted(directory.iterdir()):
                        if item.is_file() and item.suffix in (".json", ".log", ".txt", ".cube"):
                            result.write(item, item.relative_to(folder))
        print(json.dumps(summary, ensure_ascii=False, indent=2))
        print("Return:", archive)
    return 0 if summary["status"] == "PASS" else 1


if __name__ == "__main__":
    raise SystemExit(main())
