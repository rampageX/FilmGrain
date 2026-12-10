"""Record linked archives and MSYS package ownership; no guessed source match."""
import argparse
import json
from pathlib import Path
import re
import subprocess

p = argparse.ArgumentParser()
p.add_argument("--map", type=Path, required=True)
p.add_argument("--report", type=Path, required=True)
p.add_argument("--msys-root", type=Path, required=True)
a = p.parse_args()
text = a.map.read_text(encoding="utf-8", errors="replace")
# LLD maps list archive(member) entries. Retain full unparsed map too.
archives = sorted(set(re.findall(r"([^\s()]+?\.a)\(", text)))
if not archives:
    raise RuntimeError("No linked static archives found in map")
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
        if f.endswith(".a"):
            ownership[f.lower()] = {"name": name, "version": version, "base": base}
rows = []
for item in archives:
    n = item.replace("\\", "/").lower()
    row = {"archive": item}
    if "/clang64/" in n:
        rel = "clang64/"+n.split("/clang64/", 1)[1]
        if rel in ownership:
            row["package"] = ownership[rel]
        else:
            row["classification"] = "unowned: verify custom build or compiler runtime"
    else:
        row["classification"] = "not in clang64: verify source tree or compiler runtime"
    rows.append(row)
(a.report/"linked-archives.json").write_text(json.dumps(rows, indent=2)+"\n", encoding="utf-8")
print("Linked archives:", len(rows))
print("Package-owned:", sum("package" in row for row in rows))
print("Unresolved:", sum("package" not in row for row in rows))
