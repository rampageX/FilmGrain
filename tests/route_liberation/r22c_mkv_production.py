"""R22c production execution and independent MKV media checks, no GPU."""
import argparse
import json
import re
import shutil
from pathlib import Path
from r22c_mkv_probe import check, decoded, make_fixture, probe, require, run, sha


def production(a, root, source, mode, strength="100", action="ADDED", table=None,
               container="MKV", audio="COPY", verifier=check):
    root.mkdir(parents=True)
    local = root / source.name
    shutil.copy2(source, local)
    before = probe(a.ffprobe, local, root)
    frames = decoded(a.ffmpeg, local, root)
    args = ["powershell.exe", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File",
            Path(__file__).resolve().with_name("Run_RuntimeAdapter.ps1"), "-Exe", a.exe,
            "-Root", root, "-InputFile", local, "-Ffmpeg", a.ffmpeg, "-Grav", a.grav,
            "-Av1Copy", "-Av1CopyMode", mode, "-Av1CopyStrength", strength, "-Av1CopyAction", action,
            "-Av1CopyContainer", container, "-Av1CopyAudio", audio]
    if table:
        args += ["-Av1CopyTable", table]
    log = run(args, root).decode("utf-8", "replace")
    (root / "runtime.log").write_text(log, encoding="utf-8")
    require("PASS R22c production no-reencode execution" in log, "production execution marker missing")
    commands = [line[len("[Process] args="):] for line in log.splitlines() if line.startswith("[Process] args=")]
    require(any(('"apply" "' + str(local) + '"') in cmd for cmd in commands), "source was not applied directly")
    ivf = [cmd for cmd in commands if ".ivf" in cmd.lower()]
    if mode == "ISO":
        require(len(ivf) == 1 and '"-frames:v" "4"' in ivf[0], "ISO full IVF extraction or context fallback")
    else:
        require(not ivf, "unexpected IVF stage")
    require(not any(re.search(r'(?i)\b(?:hevc_nvenc|av1_nvenc|libaom-av1|libsvtav1|libx264)\b', cmd) for cmd in commands),
            "unexpected video encoder")
    outputs = list((root / "output").glob("*." + container.lower()))
    require(len(outputs) == 1, "expected exactly one production output")
    output = outputs[0]
    result = verifier(a.ffmpeg, a.ffprobe, a.grav, local, before, frames, output, root)
    require(sha(local) == sha(source), "source changed")
    result.update(mode=mode, strength=strength, action=action, output=str(output.relative_to(a.output)),
                  actual_commands=len(commands), ivf_probe_only=(mode == "ISO"))
    return output, result


def static_table(from_table, destination):
    text = from_table.read_text(encoding="utf-8")
    first = re.split(r"(?m)(?=^E )", text)[1]
    lines = first.splitlines()
    fields = lines[0].split()
    require(len(fields) >= 6 and fields[1] == "0" and fields[3] == "1" and fields[5] == "1", "unexpected source event")
    fields[2] = "100000000"
    lines[0] = " ".join(fields)
    destination.write_text("filmgrn1\n" + "\n".join(lines) + "\n", encoding="utf-8")
    return destination


def main():
    p = argparse.ArgumentParser()
    for name in ("ffmpeg", "ffprobe", "grav", "exe", "output"):
        p.add_argument("--" + name, type=Path, required=True)
    a = p.parse_args()
    for key in vars(a):
        setattr(a, key, getattr(a, key).resolve())
    a.output.mkdir(parents=True, exist_ok=True)
    summary = {"schema": 1, "scope": "real FGS production execution without GPU", "status": "FAIL",
               "exe_sha256": sha(a.exe), "grav_sha256": sha(a.grav), "cases": {}}
    try:
        summary["ffmpeg"] = run([a.ffmpeg, "-version"], a.output).decode("utf-8", "replace").splitlines()[0]
        summary["grav1synth"] = run([a.grav, "--version"], a.output).decode("utf-8", "replace").strip()
        root = a.output / "Tester & ( ) ^ % ! -= \u4e2d\u6587"
        cfr, _, _ = make_fixture(a.ffmpeg, a.ffprobe, root / "cfr-source", False)
        vfr, _, _ = make_fixture(a.ffmpeg, a.ffprobe, root / "vfr-source", True)
        for name, source, mode in (("cfr-preset", cfr, "PRESET"), ("cfr-iso", cfr, "ISO"),
                                  ("vfr-preset", vfr, "PRESET"), ("vfr-iso", vfr, "ISO")):
            out, row = production(a, root / name, source, mode)
            summary["cases"][name] = row
            if name == "vfr-preset":
                grain_source = out
        table = static_table(grain_source.with_suffix(".tbl"), root / "static.tbl")
        _, row = production(a, root / "vfr-table-replace70", grain_source, "TABLE", "70", "REPLACED", table)
        require(row["table_sha256"] != summary["cases"]["vfr-preset"]["table_sha256"], "replacement table unchanged")
        summary["cases"]["vfr-table-replace70"] = row
        # A real zero-origin video with negative Opus priming packets tests remux synchronization.
        opus, _, _ = make_fixture(a.ffmpeg, a.ffprobe, root / "opus-source", False, "libopus")
        _, row = production(a, root / "opus-preset", opus, "PRESET")
        summary["cases"]["opus-preset"] = row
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
