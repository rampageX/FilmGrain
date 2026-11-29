#!/usr/bin/env python3
"""RL-R00a: contract-only runner. Runtime GPU adapters are intentionally not registered."""
import argparse
import concurrent.futures as futures
import hashlib
import json
import os
from pathlib import Path
import re
import signal
import subprocess
import sys
import threading
import time
import uuid
import zipfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
MANIFEST = HERE / "cases.json"
BUILD_TOOLS = ROOT / "dotnet" / "BuildTools"
SCRIPTS = {
    "G02c": "Test_G02c_FrucPlate.ps1",
    "G04c": "Test_G04c_GpuLut.ps1",
    "G05d": "Test_G05d_DigitalGrain.ps1",
    "G06c": "Test_G06c_HdrGpuDirect.ps1",
}
STATUSES = {"PASS", "FAIL", "BLOCKED", "DEFERRED", "NOT_RUN"}


def sha256(path):
    h = hashlib.sha256()
    with Path(path).open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(block)
    return h.hexdigest()


def load_manifest(path=MANIFEST):
    data = json.loads(Path(path).read_text(encoding="utf-8"))
    if data.get("schema") != 1:
        raise ValueError("unsupported manifest schema")
    seen = set()
    for c in data["cases"]:
        cid = c["case_id"]
        if not re.fullmatch(r"[A-Za-z0-9_-]+", cid) or cid in seen:
            raise ValueError("invalid/duplicate case ID: " + cid)
        seen.add(cid)
        if c["kind"] != "contract" or c["gpu"] is not False:
            raise ValueError("R00a supports only non-GPU production contracts")
        if c["script"] != SCRIPTS.get(cid) or c["expected"] != "PASS " + cid:
            raise ValueError("unregistered contract: " + cid)
        if not 1 <= c["timeout_seconds"] <= 300 or c["prerequisites"]:
            raise ValueError("unsupported timeout/prerequisites")
    if not seen:
        raise ValueError("empty manifest")
    return data


class ThermalGate:
    """Pure scheduling policy; not connected to hardware in R00a."""
    def __init__(self, pause=80, resume=70, abort=85, consecutive=3, wait=300):
        if not 0 <= resume < pause < abort <= 100 or consecutive < 1 or wait <= 0:
            raise ValueError("invalid thermal thresholds")
        self.pause, self.resume, self.abort = pause, resume, abort
        self.consecutive, self.wait = consecutive, wait
        self.paused_at = None
        self.hot = 0
        self.unknown = 0

    def sample(self, temp, now, running=False):
        if temp is None or not 0 <= temp <= 125:
            self.hot = 0
            self.unknown += 1
            # No automatic dispatch without telemetry.
            return "CANCEL" if running and self.unknown >= self.consecutive else ("CONTINUE" if running else "BLOCKED")
        self.unknown = 0
        self.hot = self.hot + 1 if temp >= self.abort else 0
        if running:
            return "CANCEL" if self.hot >= self.consecutive else "CONTINUE"
        if self.paused_at is not None:
            if now - self.paused_at >= self.wait:
                return "BLOCKED"
            if temp <= self.resume:
                self.paused_at = None
            else:
                return "WAIT"
        if temp >= self.pause:
            self.paused_at = now
            return "WAIT"
        return "RUN"


def stop_tree(process):
    if process.poll() is not None:
        return
    if os.name == "nt":
        killer = Path(os.environ["SystemRoot"]) / "System32" / "taskkill.exe"
        try:
            subprocess.run([str(killer), "/PID", str(process.pid), "/T", "/F"],
                           stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=8)
        except (OSError, subprocess.TimeoutExpired):
            pass
    else:
        try:
            os.killpg(process.pid, signal.SIGKILL)
        except ProcessLookupError:
            pass
    try:
        if process.poll() is None:
            process.kill()
        process.wait(timeout=8)
    except (OSError, subprocess.TimeoutExpired):
        raise RuntimeError("child termination could not be confirmed")


def run_process(argv, cwd, log, timeout, cancel):
    start = time.monotonic()
    if cancel.is_set():
        return {"status": "NOT_RUN", "reason": "cancelled before dispatch", "seconds": 0}
    kwargs = {"creationflags": subprocess.CREATE_NEW_PROCESS_GROUP} if os.name == "nt" else {"start_new_session": True}
    with Path(log).open("wb") as stream:
        p = subprocess.Popen([str(x) for x in argv], cwd=str(cwd), stdin=subprocess.DEVNULL,
                             stdout=stream, stderr=subprocess.STDOUT, shell=False, **kwargs)
        try:
            while p.poll() is None:
                if cancel.is_set() or time.monotonic() - start >= timeout:
                    why = "cancelled" if cancel.is_set() else "timeout"
                    stop_tree(p)
                    return {"status": "FAIL", "reason": why, "exit_code": p.returncode,
                            "seconds": time.monotonic() - start}
                time.sleep(0.1)
            return {"status": "PASS" if p.returncode == 0 else "FAIL",
                    "exit_code": p.returncode, "seconds": time.monotonic() - start}
        finally:
            if p.poll() is None:
                stop_tree(p)


def powershell_path():
    if os.name != "nt":
        raise RuntimeError("Windows PowerShell is required for production contracts")
    p = Path(os.environ["SystemRoot"]) / "System32/WindowsPowerShell/v1.0/powershell.exe"
    if not p.is_file():
        raise FileNotFoundError(p)
    return p


def select_cases(data, case_ids, package, retry):
    cases = data["cases"]
    if package:
        cases = [c for c in cases if c["work_package"] == package]
    if case_ids:
        if not set(case_ids) <= {c["case_id"] for c in cases}:
            raise ValueError("unknown case or work-package mismatch")
        cases = [c for c in cases if c["case_id"] in case_ids]
    if retry:
        previous = json.loads(Path(retry).read_text(encoding="utf-8"))
        ids = {r["case_id"] for r in previous["results"] if r["status"] in {"FAIL", "BLOCKED", "NOT_RUN"}}
        cases = [c for c in cases if c["case_id"] in ids]
    if not cases:
        raise ValueError("no matching cases")
    return cases


def execute_case(c, exe, ps, folder, cancel):
    cid = c["case_id"]
    log = folder / (cid + ".log")
    script = BUILD_TOOLS / c["script"]
    row = {"case_id": cid, "evidence": "L1", "gpu": "NOT_RUN", "visual": "NOT_RUN",
           "log": log.name, "status": "FAIL"}
    try:
        row["script_sha256"] = sha256(script)
        row.update(run_process([ps, "-NoLogo", "-NoProfile", "-NonInteractive",
                                "-ExecutionPolicy", "Bypass", "-File", script, "-Exe", exe],
                               ROOT, log, c["timeout_seconds"], cancel))
        if row["status"] == "PASS":
            content = log.read_bytes()
            # Existing tests report an explicit PASS marker. Exit zero alone is insufficient.
            if c["expected"].encode("ascii") not in content and c["expected"].encode("utf-16le") not in content:
                row.update(status="FAIL", reason="contract PASS marker absent")
    except Exception as exc:
        row.update(status="FAIL", reason=repr(exc))
    return row


def package(folder, summary):
    target = folder / "summary.json"
    target.write_text(json.dumps(summary, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    out = folder.with_suffix(".zip")
    with zipfile.ZipFile(out, "w", compression=zipfile.ZIP_DEFLATED) as z:
        for p in sorted(folder.iterdir()):
            if p.is_file() and not p.is_symlink():
                z.write(p, arcname=p.name)
    return out


def run_cases(cases, exe, out, jobs, label):
    folder = out / ("Results_RL_R00a_" + uuid.uuid4().hex[:12])
    folder.mkdir(parents=True, exist_ok=False)
    cancel = threading.Event()
    summary = {"schema": 1, "label": label, "level": "L1",
               "gpu": "NOT_RUN", "visual": "NOT_RUN", "cache": "disabled",
               "results": [], "exe": str(exe), "error": None}
    rows = summary["results"]
    try:
        summary.update(exe_sha256=sha256(exe), manifest_sha256=sha256(MANIFEST),
                       runner_sha256=sha256(__file__))
        ps = powershell_path()
        summary["powershell_sha256"] = sha256(ps)
        with futures.ThreadPoolExecutor(max_workers=jobs) as pool:
            for offset in range(0, len(cases), jobs):
                batch = cases[offset:offset+jobs]
                if cancel.is_set():
                    break
                pending = [pool.submit(execute_case, c, exe, ps, folder, cancel) for c in batch]
                try:
                    for f in pending:
                        rows.append(f.result())
                except KeyboardInterrupt:
                    cancel.set()
                    for f in pending:
                        row = f.result()
                        if not any(r["case_id"] == row["case_id"] for r in rows):
                            rows.append(row)
                    summary["error"] = "cancelled by user"
                    break
                # Already dispatched lightweight contracts may finish. Never start another batch.
                if any(r["status"] != "PASS" for r in rows):
                    break
    except (Exception, KeyboardInterrupt) as exc:
        cancel.set()
        summary["error"] = repr(exc)
    finally:
        for c in cases:
            if not any(r["case_id"] == c["case_id"] for r in rows):
                rows.append({"case_id": c["case_id"], "status": "NOT_RUN",
                             "evidence": "L1", "gpu": "NOT_RUN", "visual": "NOT_RUN",
                             "reason": summary["error"] or "stopped after failed batch"})
        summary["status"] = "PASS" if not summary["error"] and all(r["status"] == "PASS" for r in rows) else "FAIL"
        archive = package(folder, summary)
        print("Results:", archive, flush=True)
    return summary["status"] == "PASS"


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--plan-only", action="store_true")
    ap.add_argument("--exe", type=Path, default=ROOT / "FilmGrain_Studio.exe")
    ap.add_argument("--label", choices=["baseline", "candidate"], default="candidate")
    ap.add_argument("--case", action="append")
    ap.add_argument("--work-package")
    ap.add_argument("--retry-results", type=Path)
    ap.add_argument("--jobs", type=int, default=1)
    ap.add_argument("--out", type=Path, default=Path.cwd() / "RouteBenchmarkResults")
    a = ap.parse_args()
    if not 1 <= a.jobs <= min(4, os.cpu_count() or 1):
        ap.error("jobs must be between 1 and min(4, CPU count)")
    data = load_manifest()
    cases = select_cases(data, a.case, a.work_package, a.retry_results)
    if a.plan_only:
        print(json.dumps({"level": "plan-only", "gpu": "NOT_RUN",
                          "cases": [{**c, "status": "NOT_RUN"} for c in cases],
                          "runtime": "BLOCKED: real-media adapter and telemetry pending"},
                         ensure_ascii=True, indent=2))
        return 0
    return 0 if run_cases(cases, a.exe.resolve(), a.out.resolve(), a.jobs, a.label) else 1


if __name__ == "__main__":
    sys.exit(main())
