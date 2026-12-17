"""Run the real R27 preview in an isolated FGS root, with no encoding."""
import json
import os
import threading
import uuid
import zipfile
from pathlib import Path
import shutil
import route_benchmark as rb


def run(exe, source, ffmpeg, lut, root, cancel, driver_hash, plate, nvenc):
    row = {"route": "r27-advanced-preview-ui", "status": "NOT_RUN", "visual": "NOT_RUN"}
    case = root / row["route"]
    case.mkdir()
    try:
        if source is None or cancel.is_set():
            row["reason"] = "HDR source unavailable or cancelled"
            return row
        if os.name != "nt":
            row["reason"] = "Windows UI required"
            return row
        source = source.resolve(strict=True)
        row.update(source=str(source), source_sha256=rb.sha256(source), plate=str(plate), plate_sha256=rb.sha256(plate), lut_sha256=rb.sha256(lut), nvenc_sha256=rb.sha256(nvenc), ffmpeg_sha256=rb.sha256(ffmpeg))
        homes = [exe.parent, Path(r"E:\EnCoder\FilmGrain_Studio")]
        home = next((p for p in homes if (p / "FilmGrain_Config.default.ini").is_file() and (p / "Lang").is_dir() and (p / "GpuAdvancedPreview/fgs_gpu_preview.exe").is_file()), None)
        if home is None:
            row["reason"] = "Installed FGS runtime (Lang, default INI, GPU preview) unavailable"
            return row
        helper = home / "GpuAdvancedPreview/fgs_gpu_preview.exe"
        grav = Path(r"E:\EnCoder\FFMpeg\grav1synth\grav1synth.exe")
        ini = home / "FilmGrain_Config.ini"
        if ini.is_file():
            for line in ini.read_text(encoding="utf-8-sig", errors="replace").splitlines():
                if line.partition("=")[0].strip().upper() == "GRAV1SYNTH":
                    configured = Path(line.partition("=")[2].strip().strip('"'))
                    if configured.is_file():
                        grav = configured
        if not grav.is_file():
            row["reason"] = "Existing MainForm startup dependency grav1synth unavailable; no installation attempted"
            return row
        driver = exe.parent / "R27PreviewAudit_T5H8.exe"
        if not driver.is_file():
            raise FileNotFoundError(driver)
        if not driver_hash or rb.sha256(driver) != driver_hash.lower():
            raise ValueError("R27 UI driver/CI proof mismatch")
        app = case / "Isolated FGS & ( ) ^ % !"
        app.mkdir()
        production = app / "FilmGrain_Studio.exe"
        shutil.copy2(exe, production)
        shutil.copy2(driver, app / driver.name)
        shutil.copy2(home / "FilmGrain_Config.default.ini", app)
        shutil.copytree(home / "Lang", app / "Lang")
        row.update(exe_sha256=rb.sha256(production), driver_sha256=rb.sha256(driver), renderer_sha256=rb.sha256(helper), renderer=str(helper))
        if row["exe_sha256"] != rb.sha256(exe):
            raise ValueError("isolated candidate hash differs")
        report = case / "preview_report.txt"
        print("Running R27 advanced preview UI only", flush=True)
        row["process"] = rb.run_process([app / driver.name, production, source, ffmpeg, grav, helper, lut, report, plate, nvenc], app, case / "ui_process.log", 840, cancel)
        contents = report.read_text(encoding="utf-8", errors="replace").splitlines() if report.is_file() else []
        row["visual"] = "PASS" if "Visual=PASS" in contents else "FAIL" if "Visual=FAIL" in contents else "NOT_RUN"
        row["status"] = "PASS" if row["process"]["status"] == "PASS" and "UI=PASS" in contents and row["visual"] == "PASS" else "FAIL"
    except Exception as exc:
        row.update(status="FAIL", reason=repr(exc))
    return row

def main():
    package = Path(os.environ["FGS_R23_PACKAGE"]).resolve()
    root = package / "RouteBenchmarkResults" / ("Results_RL_R27_UI_" + uuid.uuid4().hex[:12])
    root.mkdir(parents=True)
    summary = {"schema": 1, "status": "FAIL", "visual": "NOT_RUN"}
    try:
        exe = package / "FilmGrain_Studio_RL_R27_J6P3.exe"
        proof_path = package / "RL_R27_UI_T5H8_CI_PROOF.txt"
        shutil.copy2(proof_path, root / "CI_PROOF.txt")
        proof = dict(line.split("=", 1) for line in proof_path.read_text(encoding="utf-8-sig").splitlines() if "=" in line)
        if rb.sha256(exe) != proof["AcceptedExecutableSHA256"].lower():
            raise ValueError("J6P3 candidate SHA256 mismatch")
        lut = root / "T5H8.cube"
        lut.write_text("LUT_3D_SIZE 2\n0 0 0\n0.9 0 0\n0 1 0\n0.9 1 0\n0 0 1\n0.9 0 1\n0 1 1\n0.9 1 1\n", encoding="ascii")
        row = run(exe, Path(os.environ["FGS_R23_PQ"]).resolve(strict=True), Path(os.environ["FGS_R23_FFMPEG"]).resolve(strict=True), lut, root, threading.Event(), proof["UiDriverSHA256"], Path(os.environ["FGS_R23_PLATE"]).resolve(strict=True), Path(os.environ["FGS_R23_NVENC"]).resolve(strict=True))
        summary.update(status=row["status"], visual=row["visual"], cases=[row], commit=proof["AcceptedGitCommit"], driver_commit=proof["GitCommit"])
    except Exception as exc:
        summary["reason"] = repr(exc)
    finally:
        (root / "summary.json").write_text(json.dumps(summary, ensure_ascii=False, indent=2), encoding="utf-8")
        archive = root.with_suffix(".zip")
        with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED) as z:
            for p in root.rglob("*"):
                if p.is_file() and p.suffix in (".json", ".log", ".txt", ".cube") and "Isolated FGS & ( ) ^ % !" not in p.parts:
                    z.write(p, p.relative_to(root))
        print("RESULTS=" + str(archive), flush=True)
        print("STATUS=" + summary["status"], flush=True)
    return 0 if summary["status"] == "PASS" else 1

if __name__ == "__main__":
    raise SystemExit(main())
