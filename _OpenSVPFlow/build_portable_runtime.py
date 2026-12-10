"""Build the Windows x64 private runtime, without installing pip in it."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import urllib.request
import zipfile

PYTHON_VERSION = "3.14.10"
PYTHON_SHA256 = "90905e64a840557d8c1bc4f5b74db3d7ee85e3ffb217611cac1c7813acea4159"
HERE = Path(__file__).resolve().parent


def sha256(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def build(output):
    if sys.platform != "win32" or sys.version_info[:2] != (3, 14) or sys.maxsize <= 2**32:
        raise RuntimeError("Build requires Windows x64 and CPython 3.14")
    output = output.resolve()
    if output.exists():
        raise FileExistsError(output)
    output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix=".svp-build-", dir=output.parent) as tmp:
        work = Path(tmp)
        runtime = work / "Runtime"
        runtime.mkdir()
        archive = work / ("python-" + PYTHON_VERSION + "-embed-amd64.zip")
        url = "https://www.python.org/ftp/python/" + PYTHON_VERSION + "/" + archive.name
        with urllib.request.urlopen(url, timeout=120) as response, archive.open("wb") as target:
            shutil.copyfileobj(response, target)
        if sha256(archive) != PYTHON_SHA256:
            raise RuntimeError("Embedded Python SHA256 mismatch")
        with zipfile.ZipFile(archive) as z:
            z.extractall(runtime)
        site = runtime / "Lib" / "site-packages"
        site.mkdir(parents=True)
        # Keep embedded Python isolated. No system/user site-packages or pip.
        (runtime / "python314._pth").write_text(
            "python314.zip\n.\nLib\\site-packages\n", encoding="ascii", newline="\n"
        )
        wheel_dir = work / "wheels"
        wheel_dir.mkdir()
        lock = HERE / "portable_requirements.txt"
        pip = [sys.executable, "-I", "-m", "pip", "--isolated", "--disable-pip-version-check"]
        subprocess.run(pip + [
            "download", "--index-url", "https://pypi.org/simple", "--only-binary=:all:",
            "--no-deps", "--require-hashes", "-r", str(lock), "-d", str(wheel_dir)
        ], check=True)
        subprocess.run(pip + [
            "install", "--no-index", "--find-links", str(wheel_dir), "--only-binary=:all:",
            "--no-deps", "--require-hashes", "--no-compile", "--target", str(site), "-r", str(lock)
        ], check=True)
        # pip-generated console launchers embed the build interpreter path.
        # Use the upstream native vspipe executable instead.
        for directory in (site / "bin", site / "Scripts", runtime / "Scripts"):
            if directory.is_dir():
                shutil.rmtree(directory)
        pipe = site / "vapoursynth" / "vspipe.exe"
        for path in (runtime / "python.exe", runtime / "python3.dll", pipe,
                     pipe.with_name("vsscript.dll")):
            if not path.is_file():
                raise FileNotFoundError(path)
        manifest = {
            "schema": 1,
            "python": PYTHON_VERSION,
            "vapoursynth": "82",
            "bestsource": "21.0",
            "vspipe": pipe.relative_to(runtime).as_posix(),
            "inputs": {archive.name: PYTHON_SHA256, **{
                p.name: sha256(p) for p in sorted(wheel_dir.glob("*.whl"))
            }},
            "files": {p.relative_to(runtime).as_posix(): sha256(p)
                      for p in sorted(runtime.rglob("*")) if p.is_file()},
        }
        (runtime / "runtime.json").write_text(
            json.dumps(manifest, indent=2, sort_keys=True) + "\n",
            encoding="utf-8", newline="\n"
        )
        runtime.rename(output)
        print("Runtime built:", output, flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--output", type=Path, required=True)
    build(parser.parse_args().output)
