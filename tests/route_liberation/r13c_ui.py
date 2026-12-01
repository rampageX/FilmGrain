"""Run the real R13c preview in an isolated FGS root, with no encoding."""
import os
from pathlib import Path
import shutil
import route_benchmark as rb


def run(exe, source, ffmpeg, lut, root, cancel, driver_hash=None):
    row = {"route": "r13c-advanced-preview-ui", "status": "NOT_RUN", "visual": "NOT_RUN"}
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
        row.update(source=str(source), source_sha256=rb.sha256(source))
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
        driver = exe.parent / "R13cPreviewAudit.exe"
        if not driver.is_file():
            raise FileNotFoundError(driver)
        if not driver_hash or rb.sha256(driver) != driver_hash.lower():
            raise ValueError("R13c UI driver/CI proof mismatch")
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
        print("Running R13c advanced preview UI only", flush=True)
        row["process"] = rb.run_process([app / driver.name, production, source, ffmpeg, grav, helper, lut, report], app, case / "ui_process.log", 840, cancel)
        contents = report.read_text(encoding="utf-8", errors="replace").splitlines() if report.is_file() else []
        row["visual"] = "PASS" if "Visual=PASS" in contents else "FAIL" if "Visual=FAIL" in contents else "NOT_RUN"
        row["status"] = "PASS" if row["process"]["status"] == "PASS" and "UI=PASS" in contents and row["visual"] == "PASS" else "FAIL"
    except Exception as exc:
        row.update(status="FAIL", reason=repr(exc))
    return row
