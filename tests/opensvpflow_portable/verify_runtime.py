"""Exercise native VSPipe, BestSource and CPU SVP after moving the runtime."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

REPO = Path(__file__).resolve().parents[2]


def verify(runtime, svp_root=None):
    svp_root = svp_root or REPO / "_OpenSVPFlow"
    manifest = json.loads((runtime / "runtime.json").read_text(encoding="utf-8"))
    for rel, expected in manifest["files"].items():
        with (runtime / rel).open("rb") as stream:
            if hashlib.file_digest(stream, "sha256").hexdigest() != expected:
                raise RuntimeError("Runtime manifest mismatch: " + rel)
    with tempfile.TemporaryDirectory(prefix="FGS-SVP-P02-") as tmp:
        root = Path(tmp)
        # Never execute a generated command line via cmd.exe. These are real
        # Windows filename characters, not escaped placeholders.
        relocated = root / ("FGS " + chr(0x9897) + chr(0x7c92) + " & ( ) ^ % ! -=") / "Runtime"
        relocated.parent.mkdir()
        shutil.move(str(runtime), str(relocated))
        if runtime.exists():
            raise RuntimeError("Original runtime still exists")
        profile = root / "private-profile"
        profile.mkdir()
        env = {k: v for k, v in os.environ.items()
               if not k.upper().startswith(("PYTHON", "VAPOURSYNTH", "VSSCRIPT", "VIRTUAL_ENV", "PIP_"))}
        windows = Path(os.environ["SystemRoot"])
        env.update(PATH=str(windows / "System32") + os.pathsep + str(windows),
                   APPDATA=str(profile), LOCALAPPDATA=str(profile),
                   PYTHONUTF8="1", PYTHONIOENCODING="utf-8")

        def run(exe, *args):
            print("RUN", str(exe), *map(str, args), flush=True)
            subprocess.run([str(exe), *map(str, args)], env=env, cwd=root,
                           timeout=120, check=True)

        python = relocated / "python.exe"
        pipe = relocated / manifest["vspipe"]
        run(python, "-c", "import sys, importlib.metadata as m, vapoursynth as v;"
            "assert sys.version.split()[0]=='3.14.10';"
            "assert m.version('vapoursynth')=='82';"
            "assert m.version('vapoursynth-bestsource')=='21.0';"
            "assert hasattr(v.core.bs,'VideoSource'); print(v.core)")
        run(pipe, "--version")
        # Actual BestSource decode and SVP interpolation, not just import.
        media = relocated.parent / ("source " + chr(0x753b) + " & %.y4m")
        media.write_bytes(b"YUV4MPEG2 W64 H64 F24:1 Ip A1:1 C420jpeg\n" +
                          (b"FRAME\n" + bytes([64])*4096 + bytes([128])*2048)*8)
        script = root / "bestsource.vpy"
        script.write_text("import vapoursynth as vs\n"
                          "clip = vs.core.bs.VideoSource(source=source, cachemode=1)\n"
                          "assert clip.width == 64 and clip.height == 64\n"
                          "clip.set_output()\n", encoding="utf-8")
        run(pipe, "--arg", "source=" + str(media), "--start", "0", "--end", "1", script, "--")
        check = svp_root / "Check_OpenSVPFlow.vpy"
        plugins = svp_root / "Plugins"
        for hdr in ("0", "1"):
            run(pipe, "--arg", "plugin_dir=" + str(plugins), "--arg", "gpu=0",
                "--arg", "algo=13", "--arg", "hdr10_probe=" + hdr,
                "--start", "0", "--end", "1", check, "--")
        if (profile / "vapoursynth" / "vapoursynth.toml").exists():
            raise RuntimeError("Unexpected absolute-path VapourSynth configuration")
        print("PASS: moved runtime, private Python, native VSPipe, BestSource decode, SDR and HDR CPU probes")
        print("NOT RUN: GPU/OpenCL, clean Windows without MSVC runtime, FGS production integration")


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="backslashreplace")
    sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")
    parser = argparse.ArgumentParser()
    parser.add_argument("--runtime", type=Path, required=True)
    parser.add_argument("--svp-root", type=Path)
    args = parser.parse_args()
    verify(args.runtime.resolve(), args.svp_root.resolve() if args.svp_root else None)
