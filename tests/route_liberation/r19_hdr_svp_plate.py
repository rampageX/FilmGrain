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

ROUTE = "r19-hdr-svp-plate"
SIGNAL = {"color_range": "tv", "color_space": "bt2020nc", "color_primaries": "bt2020"}
TRANSFER = {"PQ": "smpte2084", "HLG": "arib-std-b67"}


def check_name(name, source_rate):
    target = 2 * Fraction(source_rate)
    fps = (Decimal(target.numerator) / Decimal(target.denominator)).quantize(Decimal("0.001"), rounding=ROUND_HALF_UP)
    label = format(fps, "f").rstrip("0").rstrip(".").replace(".", "_")
    stem = Path(name).stem
    if (f"_SVP{label}G_FG_" not in stem or not stem.endswith("_STR80_FILMCLASSIC35D_EXPNAT")
            or "_SDR_" in stem or Path(name).suffix != ".mkv"):
        raise ValueError("HDR SVP Grain Plate Expand output name differs")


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
    check_name(name, src["avg_frame_rate"])
    encoded = next(t for t in smoke.packet_timeline(after, output_packets) if t[0] == "video")
    processed = picture_pts(log)
    evidence = check_clock(encoded[1], processed, encoded[3])
    if (len(encoded[1]) != int(out["nb_read_frames"]) or
            not smoke.r04_rate_matches(src, out)):
        raise ValueError("Decoded frame count or doubled cadence differs")
    evidence.update(smoke.verify_r03_packets(before, after, source_packets, output_packets, None))
    return dict(evidence, signal="PASS", geometry="PASS", naming="PASS")


def run_case(kind, source, exe, ffmpeg, plate, svp, folder, cancel, row, *,
             route=ROUTE, preflight="[RL R19] preflight PASS:", validator=validate, lut=None, review_label=None):
    ffprobe = ffmpeg.with_name("ffprobe.exe")
    # Keep the original container and timestamps while encoding into an isolated workspace.
    if not source.is_file():
        raise FileNotFoundError(source)
    source_hash = rb.sha256(source)
    row.update(source=str(source), source_sha256=source_hash)
    before, source_packets = probe(source, ffprobe), packets(source, ffprobe)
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
            "-InputFile", test_input, "-Ffmpeg", ffmpeg,
            "-ExpectRoute", route]
    if plate is not None:
        args.extend(("-Plate", plate))
    if lut is not None:
        args.extend(("-Lut", lut))
    if svp is not None:
        args.extend(("-SvpRoot", svp))
    print(f"Running {kind}: {route}", flush=True)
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
            preflight not in log or
            f"[RL R17] actual prepared graph PASS: {route}" not in log):
        raise ValueError("Required production route did not complete. See runtime.log.")
    row["media"] = validator(kind, before, after, source_packets, output_packets, output.name, log)
    row["automatic"] = "PASS"
    row["visual"] = review_output(review_label or kind + " HDR (picture, border, grain, motion and sync)", output,
                                  opener=strict_open if os.name == "nt" else None, confirm=yes_no)
    row["status"] = "PASS" if row["visual"] == "PASS" else "FAIL"


def self_test():
    good = "input_HEVC_SVP47_952G_FG_TEST_STR80_FILMCLASSIC35D_EXPNAT.mkv"
    check_name(good, "24000/1001")
    check_name(good.replace("47_952G", "60G"), "30/1")
    for bad in (good.replace("47_952G", "47_952"), good.replace("47_952G", "60G"),
                good.replace("_FG_", "_SDR_Hable_FG_"),
                good.replace("_EXPNAT", ""), good.replace(".mkv", ".mp4")):
        try:
            check_name(bad, "24000/1001")
        except ValueError:
            continue
        raise AssertionError("Wrong output name accepted: " + bad)
    print("PASS HDR SVP Expand output naming checks")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--self-test", action="store_true")
    if parser.parse_args().self_test:
        self_test()
        return 0
    package = Path(os.environ["FGS_R19_PACKAGE"]).resolve()
    folder = package / "RouteBenchmarkResults" / ("Results_RL_R19_" + uuid.uuid4().hex[:12])
    folder.mkdir(parents=True)
    summary = {"schema": 1, "status": "FAIL", "visual": "NOT_RUN", "cases": [
        {"kind": kind, "status": "NOT_RUN", "visual": "NOT_RUN"} for kind in TRANSFER]}
    cancel = threading.Event()
    try:
        exe = (package / "FilmGrain_Studio_RL_R19_M7Q4.exe").resolve(strict=True)
        proof_path = package / "RL_R19_CI_PROOF.txt"
        proof = dict(line.split("=", 1) for line in proof_path.read_text(encoding="ascii").splitlines() if "=" in line)
        ffmpeg, plate, svp = (Path(os.environ[key]).resolve(strict=True) for key in
                              ("FGS_R19_FFMPEG", "FGS_R19_PLATE", "FGS_R19_SVP"))
        summary["hashes"] = {key: rb.sha256(path) for key, path in (
            ("exe", exe), ("ffmpeg", ffmpeg), ("ffprobe", ffmpeg.with_name("ffprobe.exe")),
            ("plate", plate), ("svp_script", svp / "FilmGrain_OpenSVPFlow.vpy"),
            ("vspipe", svp / ".venv" / "Scripts" / "vspipe.exe"),
            ("svpflow1", svp / "Plugins" / "svpflow1_vs.dll"),
            ("svpflow2", svp / "Plugins" / "svpflow2_vs.dll"),
            ("adapter", rb.HERE / "RouteRuntimeAdapter.cs"))}
        if summary["hashes"]["exe"] != proof["ExecutableSHA256"].lower():
            raise ValueError("Candidate EXE SHA256 mismatch")
        summary["commit"] = proof["GitCommit"]
        shutil.copy2(proof_path, folder / "CI_PROOF.txt")
        for row in summary["cases"]:
            kind = row["kind"]
            if kind == "HLG":
                if summary["cases"][0]["status"] != "PASS":
                    row["reason"] = "PQ representative case did not pass"
                    break
                launcher = package / "Start_RL_R19_M7Q4.ps1"
                selected = subprocess.run([rb.powershell_path(), "-NoProfile", "-STA", "-ExecutionPolicy",
                                           "Bypass", "-File", str(launcher), "-SelectHlg"],
                                          capture_output=True, check=False)
                if selected.returncode != 0 or not selected.stdout.strip():
                    row["reason"] = "HLG source selection did not complete"
                    (folder / "hlg_selection.log").write_bytes(selected.stdout + selected.stderr)
                    break
                # PowerShell encodes the selected Unicode path as UTF-8 for the child process.
                source = Path(selected.stdout.decode("utf-8-sig").splitlines()[-1])
            else:
                source = Path(os.environ["FGS_R19_PQ"])
            case = folder / kind
            case.mkdir()
            row["status"] = "FAIL"
            try:
                run_case(kind, source, exe, ffmpeg, plate, svp, case, cancel, row)
            except Exception as exc:
                row["reason"] = str(exc)
        summary["visual"] = visual_status(summary["cases"])
        if all(row["status"] == "PASS" for row in summary["cases"]):
            summary["status"] = "PASS"
        elif summary["cases"][0]["status"] == "PASS" and summary["cases"][1]["status"] == "NOT_RUN":
            summary["status"] = "PARTIAL"
    except KeyboardInterrupt:
        cancel.set()
        summary["reason"] = "cancelled"
    except Exception as exc:
        summary["reason"] = str(exc)
    finally:
        write(folder / "summary.json", summary)
        archive = folder.with_suffix(".zip")
        with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED) as result:
            for directory in (folder, folder / "PQ", folder / "HLG"):
                if directory.is_dir():
                    for item in sorted(directory.iterdir()):
                        if item.is_file():
                            result.write(item, item.relative_to(folder))
        print(json.dumps(summary, ensure_ascii=False, indent=2))
        print("Return:", archive)
    return 0 if summary["status"] == "PASS" else 1


if __name__ == "__main__":
    raise SystemExit(main())
