"""P05: inspect the Windows runtime; no binary distribution approval."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import struct
import subprocess
import sys
import tempfile


def sha(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def pe_imports(path):
    """Read PE32/PE32+ import and delay-import DLL names."""
    b = path.read_bytes()
    u16 = lambda p: struct.unpack_from("<H", b, p)[0]
    u32 = lambda p: struct.unpack_from("<I", b, p)[0]
    if b[:2] != b"MZ":
        raise ValueError("Not PE: " + str(path))
    pe = u32(0x3C)
    if b[pe:pe+4] != b"PE\0\0":
        raise ValueError("Invalid PE signature")
    count, optsize = u16(pe+6), u16(pe+20)
    opt = pe+24
    magic = u16(opt)
    if magic == 0x20B:
        directory, numdir = opt+112, u32(opt+108)
        imagebase = struct.unpack_from("<Q", b, opt+24)[0]
    elif magic == 0x10B:
        directory, numdir = opt+96, u32(opt+92)
        imagebase = u32(opt+28)
    else:
        raise ValueError("Unsupported optional header")
    sections = opt+optsize

    def offset(rva):
        for n in range(count):
            p = sections+40*n
            virtual, addr, rawsize, raw = struct.unpack_from("<IIII", b, p+8)
            if addr <= rva < addr+max(virtual, rawsize):
                delta = rva-addr
                if delta >= rawsize or raw+delta >= len(b):
                    raise ValueError("RVA not backed by file")
                return raw+delta
        if rva < u32(opt+60) and rva < len(b):
            return rva
        raise ValueError("Unknown RVA")

    def name(rva):
        start = offset(rva)
        end = b.find(b"\0", start, min(len(b), start+1024))
        if end < 0:
            raise ValueError("Unterminated DLL name")
        return b[start:end].decode("ascii").lower()

    imports = {}
    for kind, index, stride in (("normal", 1, 20), ("delay", 13, 32)):
        names = []
        if index < numdir:
            rva, size = struct.unpack_from("<II", b, directory+index*8)
            if rva and size:
                p = offset(rva)
                for n in range(min(size//stride+1, 4096)):
                    fields = struct.unpack_from("<"+"I"*(stride//4), b, p+n*stride)
                    if not any(fields):
                        break
                    nrva = fields[3] if index == 1 else fields[1]
                    if index == 13 and not fields[0] & 1:
                        nrva -= imagebase
                    names.append(name(nrva))
                else:
                    raise ValueError("Import table not terminated")
        imports[kind] = sorted(set(names))
    return {"machine": hex(u16(pe+4)), **imports}


def audit(runtime, report, require_local_crt=False):
    if sys.platform != "win32":
        raise RuntimeError("Windows audit required")
    runtime = runtime.resolve()
    manifest = json.loads((runtime/"runtime.json").read_text(encoding="utf-8"))
    for rel, expected in manifest["files"].items():
        if sha(runtime/rel) != expected:
            raise RuntimeError("Runtime manifest mismatch: "+rel)
    files = sorted(p for p in runtime.rglob("*") if p.is_file())
    pefiles = [p for p in files if p.suffix.lower() in (".dll", ".exe", ".pyd")]
    local = {p.name.lower() for p in pefiles}
    plugins = Path(__file__).resolve().parents[2]/"_OpenSVPFlow"/"Plugins"
    inventory = {}
    for p in pefiles+sorted(plugins.glob("svpflow*_vs.dll")):
        key = p.relative_to(runtime).as_posix() if p.is_relative_to(runtime) else "SVP-Plugins/"+p.name
        imports = pe_imports(p)
        if imports["machine"] != "0x8664":
            raise RuntimeError("Unexpected PE machine: "+key)
        inventory[key] = {"sha256": sha(p), **imports}
    allimports = {n for row in inventory.values() for kind in ("normal", "delay") for n in row[kind]}
    external = sorted(allimports-local)
    crt_prefixes = ("msvcp", "vcruntime", "concrt", "vcomp", "msvcr")
    crt = [n for n in external if n.startswith(crt_prefixes)]
    system = Path(os.environ["SystemRoot"])/"System32"
    locations = {n: ("system32-present" if (system/n).is_file() else
                     "api-set" if n.startswith(("api-ms-win-", "ext-ms-win-")) else
                     "not-in-system32") for n in external}
    with tempfile.TemporaryDirectory(prefix="FGS-SVP-Audit-") as tmp:
        work = Path(tmp)
        media = work/"sample.y4m"
        media.write_bytes(b"YUV4MPEG2 W64 H64 F24:1 Ip A1:1 C420jpeg\n"+
                          (b"FRAME\n"+bytes([64])*4096+bytes([128])*2048)*8)
        script = work/"audit.vpy"
        script.write_text(
            "import ctypes, json, os, vapoursynth as vs\n"
            "from ctypes import wintypes as w\n"
            "clip=vs.core.bs.VideoSource(source=source,cachemode=1)\n"
            "clip.get_frame(0)\n"
            "for n in ('svpflow1_vs.dll','svpflow2_vs.dll'): vs.core.std.LoadPlugin(os.path.join(plugin_dir,n))\n"
            "k=ctypes.WinDLL('kernel32',use_last_error=True)\n"
            "p=ctypes.WinDLL('psapi',use_last_error=True)\n"
            "k.GetCurrentProcess.restype=w.HANDLE\n"
            "p.EnumProcessModules.argtypes=[w.HANDLE,ctypes.POINTER(w.HMODULE),w.DWORD,ctypes.POINTER(w.DWORD)]\n"
            "p.EnumProcessModules.restype=w.BOOL\n"
            "k.GetModuleFileNameW.argtypes=[w.HMODULE,w.LPWSTR,w.DWORD]\n"
            "k.GetModuleFileNameW.restype=w.DWORD\n"
            "modules=(w.HMODULE*2048)(); needed=w.DWORD()\n"
            "assert p.EnumProcessModules(k.GetCurrentProcess(),modules,ctypes.sizeof(modules),ctypes.byref(needed))\n"
            "assert needed.value<=ctypes.sizeof(modules)\n"
            "out=[]\n"
            "for i in range(needed.value//ctypes.sizeof(w.HMODULE)):\n"
            "    buf=ctypes.create_unicode_buffer(32768)\n"
            "    if k.GetModuleFileNameW(modules[i],buf,len(buf)): out.append(buf.value)\n"
            "with open(report,'w',encoding='utf-8') as f: json.dump(sorted(out),f,indent=2)\n"
            "clip.set_output()\n", encoding="utf-8")
        modulefile = work/"modules.json"
        env = {k: v for k, v in os.environ.items() if not k.upper().startswith(
            ("PYTHON", "VAPOURSYNTH", "VSSCRIPT", "VIRTUAL_ENV", "PIP_"))}
        env.update(PATH=str(system)+os.pathsep+str(system.parent), APPDATA=str(work),
                   LOCALAPPDATA=str(work), PYTHONUTF8="1", PYTHONIOENCODING="utf-8")
        subprocess.run([str(runtime/manifest["vspipe"]), "--arg", "source="+str(media),
                        "--arg", "plugin_dir="+str(plugins), "--arg", "report="+str(modulefile),
                        "--start", "0", "--end", "0", str(script), "--"],
                       cwd=work, env=env, check=True, timeout=120)
        loaded = json.loads(modulefile.read_text(encoding="utf-8"))
    if require_local_crt:
        expected = {"msvcp140.dll", "vcruntime140.dll", "vcruntime140_1.dll"}
        if not manifest.get("crt") or expected.intersection(crt):
            raise RuntimeError("App-local CRT file inventory incomplete")
        native = (runtime / manifest["vspipe"]).parent
        for name in expected:
            paths = [Path(p).resolve() for p in loaded if Path(p).name.lower() == name]
            if not paths or any(p.parent != native for p in paths):
                raise RuntimeError("CRT not loaded from native VSPipe directory: "+name+" "+str(paths))
        print("PASS all three Microsoft VC runtime DLLs loaded from VSPipe app directory")
    licenses = [{"path": p.relative_to(runtime).as_posix(), "sha256": sha(p)}
                for p in files if any(t in p.name.lower() for t in
                                       ("license", "copying", "notice", "copyright"))]
    if not licenses:
        raise RuntimeError("No third-party license inventory")
    result = {"schema": 1, "commit": os.environ.get("GITHUB_SHA", "local"),
              "status": "AUDIT_ONLY_NOT_DISTRIBUTION_APPROVAL",
              "runtime_bytes": sum(p.stat().st_size for p in files),
              "pe": inventory, "imports_outside_runtime": locations,
              "external_crt_imports": crt, "loaded_modules": loaded,
              "crt": manifest.get("crt"), "local_crt_required": require_local_crt,
              "licenses": licenses,
              "source_gate": "BLOCKED: corresponding upstream source closure not yet established"}
    report.write_text(json.dumps(result, indent=2, ensure_ascii=False)+"\n", encoding="utf-8")
    print("Runtime bytes:", result["runtime_bytes"])
    print("External CRT imports:", crt)
    print("External DLL inventory:", json.dumps(locations, sort_keys=True))
    print("Loaded CRT modules:", [p for p in loaded if Path(p).name.lower().startswith(crt_prefixes)])
    print("License files:", [p["path"] for p in licenses])
    print("PASS native dependency and license inventory; distribution gate remains BLOCKED")


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="backslashreplace")
    parser = argparse.ArgumentParser()
    parser.add_argument("--runtime", type=Path, required=True)
    parser.add_argument("--report", type=Path, required=True)
    parser.add_argument("--require-local-crt", action="store_true")
    args = parser.parse_args()
    audit(args.runtime, args.report, args.require_local_crt)
