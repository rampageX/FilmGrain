"""Audit all actual linker inputs using LLD's private reproduction tar."""
import argparse
import json
from pathlib import Path
import re
import tarfile

p = argparse.ArgumentParser()
p.add_argument("--map", type=Path, required=True)
p.add_argument("--repro", type=Path, required=True)
p.add_argument("--report", type=Path, required=True)
p.add_argument("--msys-root", type=Path, required=True)
a = p.parse_args()
# COFF map lines can name bare object files only (observed with Clang 23).
# --reproduce records complete input paths independently of map format/LTO.
# Do not extract or redistribute any binary contents of this tar.
with tarfile.open(a.repro, "r:*") as z:
    members = sorted(m.name.replace("\\", "/") for m in z if m.isfile())
archives = [n for n in members if n.lower().endswith((".a", ".lib"))]
if not archives:
    raise RuntimeError("No actual archive inputs in LLD reproduction tar")
(a.report/"link-input-files.txt").write_text("\n".join(members)+"\n", encoding="utf-8")
local = a.msys_root / "var/lib/pacman/local"
ownership = {}
for db in local.iterdir():
    desc, listing = db/"desc", db/"files"
    if not desc.is_file() or not listing.is_file():
        continue
    fields = {}
    for block in desc.read_text(encoding="utf-8").split("\n\n"):
        parts = block.strip().splitlines()
        if len(parts) >= 2:
            fields[parts[0]] = parts[1]
    name, version = fields.get("%NAME%"), fields.get("%VERSION%")
    base = fields.get("%BASE%", name)
    if not name or not version:
        continue
    for f in listing.read_text(encoding="utf-8").splitlines():
        if f.lower().endswith((".a", ".lib")):
            ownership[f.lower()] = {"name": name, "version": version, "base": base}
custom = {"libavcodec.a": "FFmpeg", "libavformat.a": "FFmpeg",
          "libavutil.a": "FFmpeg", "libdavs2.a": "davs2",
          "libuavs3d.a": "uavs3d", "libxevd.a": "xevd"}
rows = []
for item in archives:
    n = item.lower()
    row = {"archive": item}
    match = re.search(r"(?:^|/)(clang64/.*)$", n)
    if match and match.group(1) in ownership:
        row["package"] = ownership[match.group(1)]
    elif match and Path(n).name in custom:
        row["source_lock"] = custom[Path(n).name]
    elif "/subprojects/libp2p/" in n or "/subprojects/libp2p" in n:
        row["source_lock"] = "libp2p"
    else:
        row["classification"] = "unresolved: inspect input location and archive origin"
    rows.append(row)
(a.report/"linked-archives.json").write_text(json.dumps(rows, indent=2)+"\n", encoding="utf-8")
print("Linker archive inputs:", len(rows))
for row in rows:
    print(json.dumps(row, sort_keys=True))
print("Package-owned:", sum("package" in row for row in rows))
print("Fixed source:", sum("source_lock" in row for row in rows))
print("Unresolved:", sum("classification" in row for row in rows))
# Explicitly do not claim that input enumeration closes corresponding source.
