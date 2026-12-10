"""Build R82 on Windows from fixed, archived source inputs.

Rebuild, not a claim of byte identity with the official upstream wheel.
No binary output is uploaded by this audit.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import zipfile

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
p = argparse.ArgumentParser()
p.add_argument("--report", type=Path, required=True)
p.add_argument("--wheel-output", type=Path, help="Optional local-only wheel staging directory")
a = p.parse_args()
report = a.report.resolve()
report.mkdir(parents=True, exist_ok=False)
sources = report / "sources"
sources.mkdir()
lock = HERE / "vapoursynth_sources.lock"

def run(*args, cwd=None, env=None):
    print("RUN", *map(str, args), flush=True)
    subprocess.run(list(map(str, args)), cwd=cwd, env=env, check=True)

def capture(*args, cwd=None):
    return subprocess.check_output(list(map(str, args)), cwd=cwd, text=True).strip()

def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()

with tempfile.TemporaryDirectory(prefix="FGS-VS82-") as d:
    work = Path(d)
    for line in lock.read_text(encoding="utf-8").splitlines():
        if not line.strip() or line.startswith("#"):
            continue
        name, url, sha = line.split()
        dest = work / name
        run("git", "init", "-q", dest)
        run("git", "-C", dest, "remote", "add", "origin", url)
        run("git", "-C", dest, "fetch", "--depth=1", "origin", sha)
        run("git", "-C", dest, "checkout", "--detach", "FETCH_HEAD")
        if capture("git", "-C", dest, "rev-parse", "HEAD") != sha:
            raise RuntimeError("Source revision mismatch: " + name)
        run("git", "-C", dest, "archive", "--format=tar.gz", "--prefix="+name+"/",
            "-o", sources / (name+"-"+sha+".tar.gz"), "HEAD")
    vs = work / "vapoursynth"
    # Verify gitlinks, then populate the exact nested subprojects without HEAD fetches.
    pairs = [(work/"zimg", "graphengine", work/"graphengine"),
             (work/"zimg", "test/extra/googletest", work/"zimg-googletest"),
             (work/"graphengine", "test/googletest", work/"graphengine-googletest")]
    for parent, rel, child in pairs:
        actual = capture("git", "-C", parent, "ls-tree", "HEAD", rel).split()
        if actual[:2] != ["160000", "commit"] or actual[2] != capture("git", "-C", child, "rev-parse", "HEAD"):
            raise RuntimeError("Submodule mismatch: " + rel)
    for parent, rel, child in reversed(pairs):
        shutil.copytree(child, parent/rel, dirs_exist_ok=True, ignore=shutil.ignore_patterns(".git"))
    for name in ("libp2p", "zimg", "glslang", "vulkan-headers"):
        dest = vs / "subprojects" / name
        shutil.copytree(work/name, dest, ignore=shutil.ignore_patterns(".git"))
        shutil.copytree(vs/"subprojects"/"packagefiles"/name, dest, dirs_exist_ok=True)
    shutil.copyfile(lock, report / lock.name)
    shutil.copyfile(__file__, report / Path(__file__).name)
    (report/"python-build-packages.txt").write_text(capture(sys.executable, "-m", "pip", "freeze")+"\n", encoding="utf-8")
    env = dict(os.environ)
    for key in ("VULKAN_SDK", "PKG_CONFIG_PATH", "PKG_CONFIG_LIBDIR"):
        env.pop(key, None)
    llvm = Path(env["FGS_LLVM_BIN"])
    compiler = llvm / "clang-cl.exe"
    version = capture(compiler, "--version")
    if "clang version 23.1.7" not in version:
        raise RuntimeError("Unexpected compiler version: " + version)
    (report/"clang-version.txt").write_text(version+"\n", encoding="utf-8")
    env["PATH"] = str(llvm) + os.pathsep + env["PATH"]
    # Force the checked compiler, even if Meson activates a different VS PATH.
    clang = '"' + compiler.as_posix() + '"'
    env.update(CC=clang, CXX=clang, AR='"' + (llvm/"llvm-lib.exe").as_posix() + '"')
    # Same upstream Windows compiler family and release/debug Meson setup.
    run(sys.executable, "-m", "build", "--wheel", "--no-isolation",
        "--outdir", work/"wheel",
        "-Csetup-args=--debug", "-Csetup-args=--vsenv",
        "-Csetup-args=--wrap-mode=nodownload",
        "-Csetup-args=--force-fallback-for=libp2p,zimg",
        cwd=vs, env=env)
    wheels = list((work/"wheel").glob("*.whl"))
    if len(wheels) != 1:
        raise RuntimeError("Expected one rebuilt wheel")
    wheel = wheels[0]
    print("REBUILT", wheel.name, digest(wheel), flush=True)
    # Exercise the rebuilt VS with the same official BestSource and private Python.
    # This is an experimental test payload, not a distributable Runtime.
    runtime = work/"Runtime"
    run(sys.executable, REPO/"_OpenSVPFlow"/"build_portable_runtime.py", "--output", runtime)
    site = runtime/"Lib"/"site-packages"
    native = site/"vapoursynth"
    bs = list((native/"plugins").glob("*bestsource*.dll"))
    if len(bs) != 1:
        raise RuntimeError("Expected one original BestSource DLL")
    bs_name = bs[0].name
    shutil.copyfile(bs[0], work/bs_name)
    shutil.rmtree(native)
    for old in site.glob("vapoursynth-*.dist-info"):
        shutil.rmtree(old)
    with zipfile.ZipFile(wheel) as z:
        for member in z.infolist():
            if member.is_dir():
                continue
            parts = member.filename.split("/")
            if any(not part or part in (".", "..") or "\\" in part or ":" in part for part in parts):
                raise RuntimeError("Unsafe wheel entry: " + member.filename)
            if parts[0].endswith(".data"):
                if parts[1] == "scripts":
                    continue
                if len(parts) < 3 or parts[1] not in ("purelib", "platlib"):
                    raise RuntimeError("Unexpected wheel scheme")
                parts = parts[2:]
            target = site.joinpath(*parts)
            target.parent.mkdir(parents=True, exist_ok=True)
            with z.open(member) as src, target.open("xb") as dst:
                shutil.copyfileobj(src, dst)
    (native/"plugins").mkdir(exist_ok=True)
    shutil.copyfile(work/bs_name, native/"plugins"/bs_name)
    manifest = runtime/"runtime.json"
    data = json.loads(manifest.read_text(encoding="utf-8"))
    data["experimental_vapoursynth_rebuild"] = {"wheel": wheel.name, "sha256": digest(wheel)}
    data["files"] = {f.relative_to(runtime).as_posix(): digest(f)
                     for f in sorted(runtime.rglob("*")) if f.is_file() and f != manifest}
    manifest.write_text(json.dumps(data, indent=2)+"\n", encoding="utf-8")
    (report/"rebuilt-wheel.json").write_text(json.dumps({
        "wheel": wheel.name, "sha256": digest(wheel),
        "sources": {f.name: digest(f) for f in sorted(sources.glob("*.tar.gz"))},
        "status": "experimental rebuild"
    }, indent=2)+"\n", encoding="utf-8")
    run(sys.executable, HERE/"verify_runtime.py", "--runtime", runtime)
    if a.wheel_output:
        dest = a.wheel_output.resolve()
        dest.mkdir(parents=True, exist_ok=True)
        target = dest / wheel.name
        if target.exists():
            raise FileExistsError(target)
        shutil.copyfile(wheel, target)
        if digest(target) != digest(wheel):
            raise RuntimeError("Staged wheel hash mismatch")
    print("PASS fixed-source R82 build, relocation and actual CPU decode/interpolation; no publication approval")
