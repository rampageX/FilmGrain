"""Build the Windows x64 private runtime, without installing pip in it."""
import argparse
import ctypes
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import urllib.request
import urllib.parse
import zipfile

PYTHON_VERSION = "3.14.10"
PYTHON_SHA256 = "90905e64a840557d8c1bc4f5b74db3d7ee85e3ffb217611cac1c7813acea4159"
HERE = Path(__file__).resolve().parent


def sha256(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


CRT_FILES = ("msvcp140.dll", "vcruntime140.dll", "vcruntime140_1.dll")


def file_version(path):
    from ctypes import wintypes
    version = ctypes.WinDLL("version", use_last_error=True)
    version.GetFileVersionInfoSizeW.argtypes = [wintypes.LPCWSTR, ctypes.POINTER(wintypes.DWORD)]
    version.GetFileVersionInfoSizeW.restype = wintypes.DWORD
    version.GetFileVersionInfoW.argtypes = [wintypes.LPCWSTR, wintypes.DWORD, wintypes.DWORD, ctypes.c_void_p]
    version.GetFileVersionInfoW.restype = wintypes.BOOL
    version.VerQueryValueW.argtypes = [ctypes.c_void_p, wintypes.LPCWSTR, ctypes.POINTER(ctypes.c_void_p), ctypes.POINTER(wintypes.UINT)]
    version.VerQueryValueW.restype = wintypes.BOOL
    handle = wintypes.DWORD()
    size = version.GetFileVersionInfoSizeW(str(path), ctypes.byref(handle))
    if not size:
        raise ctypes.WinError(ctypes.get_last_error())
    buf = ctypes.create_string_buffer(size)
    if not version.GetFileVersionInfoW(str(path), 0, size, buf):
        raise ctypes.WinError(ctypes.get_last_error())
    ptr, length = ctypes.c_void_p(), wintypes.UINT()
    if not version.VerQueryValueW(buf, "\\", ctypes.byref(ptr), ctypes.byref(length)) or length.value < 52:
        raise RuntimeError("Invalid fixed file version: " + str(path))
    fields = ctypes.cast(ptr, ctypes.POINTER(ctypes.c_uint32))
    if fields[0] != 0xFEEF04BD:
        raise RuntimeError("Invalid version signature: " + str(path))
    hi, lo = fields[2], fields[3]
    return hi >> 16, hi & 65535, lo >> 16, lo & 65535


def stage_crt(runtime, native, source):
    # Experimental CI stage. No public redistribution approval is implied.
    source = source.resolve()
    if source.name not in ("Microsoft.VC143.CRT", "Microsoft.VC145.CRT") or source.parent.name.lower() != "x64":
        raise RuntimeError("Expected Visual Studio x64 Microsoft.VC143/145.CRT REDIST directory")
    versions = {}
    for name in CRT_FILES:
        src = source / name
        if not src.is_file():
            raise FileNotFoundError(src)
        ver = file_version(src)
        old = runtime / name
        if old.is_file() and ver < file_version(old):
            raise RuntimeError(f"REDIST would downgrade embedded Python CRT: {name} {ver} < {file_version(old)}")
        versions[name] = {"version": ".".join(map(str, ver)), "sha256": sha256(src)}
    for name in CRT_FILES:
        for dest in (runtime, native):
            shutil.copyfile(source / name, dest / name)
    print("App-local CRT:", json.dumps(versions, sort_keys=True), flush=True)
    return {"directory": source.name, "redist_version": source.parent.parent.name, "files": versions}


def install_fixed_wheels(site, wheel_dir, rebuilt_wheels=None):
    # Both locked wheels are ordinary wheel-root installs. Do not execute
    # wheel scripts, pip, or any installation hook on the user's computer.
    lock = HERE / "portable_requirements.txt"
    for line in lock.read_text(encoding="utf-8").splitlines():
        if not line.strip() or line.startswith("#"):
            continue
        requirement, digest = line.split(" --hash=sha256:")
        name, version = requirement.split("==")
        expected_name = {
            "vapoursynth": "vapoursynth-82-cp312-abi3-win_amd64.whl",
            "vapoursynth-bestsource": "vapoursynth_bestsource-21.0-py3-none-win_amd64.whl",
        }[name]
        if rebuilt_wheels is not None:
            prefix = {"vapoursynth": "vapoursynth-82-", "vapoursynth-bestsource": "vapoursynth_bestsource-21.0-"}[name]
            candidates = [p for p in rebuilt_wheels.glob("*.whl") if p.name.startswith(prefix) and p.name.endswith("-win_amd64.whl")]
            if len(candidates) != 1:
                raise RuntimeError("Expected one locally rebuilt wheel: " + name)
            wheel = wheel_dir / candidates[0].name
            shutil.copyfile(candidates[0], wheel)
            if sha256(wheel) != sha256(candidates[0]):
                raise RuntimeError("Rebuilt wheel copy mismatch: " + name)
        else:
            with urllib.request.urlopen(f"https://pypi.org/pypi/{name}/{version}/json", timeout=120) as response:
                metadata = json.load(response)
            choices = [f for f in metadata["urls"] if f["filename"] == expected_name and f["digests"]["sha256"] == digest]
            if len(choices) != 1:
                raise RuntimeError("Pinned wheel not found: " + expected_name)
            url = choices[0]["url"]
            if urllib.parse.urlsplit(url).hostname != "files.pythonhosted.org" or not url.startswith("https://"):
                raise RuntimeError("Unexpected wheel download host")
            wheel = wheel_dir / expected_name
            print("Downloading", expected_name, flush=True)
            with urllib.request.urlopen(url, timeout=120) as response, wheel.open("wb") as target:
                shutil.copyfileobj(response, target)
            if sha256(wheel) != digest:
                raise RuntimeError("Pinned wheel hash mismatch: " + expected_name)
        with zipfile.ZipFile(wheel) as z:
            for member in z.infolist():
                if member.is_dir():
                    continue
                parts = member.filename.split("/")
                if any(not x or x in (".", "..") or ":" in x or "\\" in x for x in parts):
                    raise RuntimeError("Unsafe wheel member: " + member.filename)
                if parts[0].endswith(".data"):
                    if len(parts) < 3 or parts[1] not in ("purelib", "platlib", "scripts"):
                        raise RuntimeError("Unsupported wheel install scheme: " + member.filename)
                    if parts[1] == "scripts":
                        continue
                    parts = parts[2:]
                dest = site.joinpath(*parts)
                dest.parent.mkdir(parents=True, exist_ok=True)
                if dest.exists():
                    raise RuntimeError("Overlapping wheel file: " + member.filename)
                with z.open(member) as src, dest.open("xb") as dst:
                    shutil.copyfileobj(src, dst)


def build(output, crt_dir=None, python_archive=None, rebuilt_wheels=None):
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
        if python_archive:
            shutil.copyfile(python_archive, archive)
        else:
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
        install_fixed_wheels(site, wheel_dir, rebuilt_wheels)
        pipe = site / "vapoursynth" / "vspipe.exe"
        for path in (runtime / "python.exe", runtime / "python3.dll", pipe,
                     pipe.with_name("vsscript.dll")):
            if not path.is_file():
                raise FileNotFoundError(path)
        crt = stage_crt(runtime, pipe.parent, crt_dir) if crt_dir else None
        manifest = {
            "schema": 1,
            "python": PYTHON_VERSION,
            "vapoursynth": "82",
            "bestsource": "21.0",
            "vspipe": pipe.relative_to(runtime).as_posix(),
            "crt": crt,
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
    parser.add_argument("--crt-dir", type=Path)
    parser.add_argument("--python-archive", type=Path)
    parser.add_argument("--rebuilt-wheels", type=Path, help="Local verified reconstruction inputs; no download fallback")
    args = parser.parse_args()
    build(args.output, args.crt_dir, args.python_archive, args.rebuilt_wheels)
