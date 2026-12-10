"""Collect signed exact-version MSYS2 source packages for the accepted R21 rebuild.

This is source material collection, not a new binary build or license approval.
The caller verifies detached signatures with the official MSYS2 keyring.
"""
import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import tarfile
import urllib.parse
import urllib.request

BASE = "https://repo.msys2.org/mingw/sources/"
p = argparse.ArgumentParser()
p.add_argument("--audit", type=Path, required=True)
p.add_argument("--output", type=Path, required=True)
a = p.parse_args()
a.output.mkdir(parents=True, exist_ok=True)
rows = json.loads((a.audit / "linked-archives.json").read_text(encoding="utf-8"))
if len(rows) != 49 or any("classification" in r for r in rows):
    raise RuntimeError("Expected accepted 49-input audit, zero unresolved")
packages = sorted({(r["package"]["base"], r["package"]["version"])
                   for r in rows if "package" in r})
if len(packages) != 16:
    raise RuntimeError("Unexpected MSYS2 package-base count: " + str(packages))

def digest(p):
    with p.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()

def download(name):
    if not re.fullmatch(r"[A-Za-z0-9_.+-]+", name):
        raise ValueError(name)
    url = BASE + urllib.parse.quote(name, safe=".-_")
    path = a.output / name
    print("GET", url, flush=True)
    with urllib.request.urlopen(url, timeout=180) as response, path.open("xb") as out:
        if urllib.parse.urlsplit(response.url).hostname != "repo.msys2.org":
            raise RuntimeError("Unexpected source server redirect")
        shutil.copyfileobj(response, out)
    return path

records = []
for base, version in packages:
    name = base + "-" + version + ".src.tar.zst"
    source = download(name)
    signature = download(name + ".sig")
    files, recipes = [], []
    # Python 3.14 supports streaming Zstandard tar archives.
    with tarfile.open(source, "r|zst") as z:
        for member in z:
            if not member.isfile():
                continue
            files.append({"path": member.name, "size": member.size})
            if Path(member.name).name == "PKGBUILD":
                if member.size > 1024*1024:
                    raise RuntimeError("Oversized recipe")
                recipes.append(z.extractfile(member).read().decode("utf-8"))
    if not recipes or len(files) < 2:
        raise RuntimeError("Missing recipe or source files: " + name)
    record = {"base": base, "version": version, "url": BASE + urllib.parse.quote(name),
              "source": name, "sha256": digest(source),
              "signature_sha256": digest(signature), "entries": files,
              "recipes": recipes}
    records.append(record)
    print("COLLECTED", base, version, "entries", len(files), flush=True)
(a.output / "msys-source-inventory.json").write_text(
    json.dumps(records, ensure_ascii=False, indent=2)+"\n", encoding="utf-8")
print("PASS exact-version source archive collection; signature verification follows")
