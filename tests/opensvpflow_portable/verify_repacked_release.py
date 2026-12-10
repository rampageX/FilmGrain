"""Verify the repack preserves every original runtime and source byte."""
import argparse
import hashlib
import json
from pathlib import Path
from zipfile import ZipFile
p = argparse.ArgumentParser()
for arg in ("original", "stable", "old-combined", "combined", "source"):
    p.add_argument("--" + arg, type=Path, required=True)
a = p.parse_args()
bulk = "_OpenSVPFlow/CorrespondingSource/"
notices = "_OpenSVPFlow/SourceNotices/"
def inventory(z):
    result = {}
    for entry in z.infolist():
        name = entry.filename.replace("\\", "/")
        if name.endswith("/"):
            continue
        if name in result:
            raise RuntimeError("Duplicate ZIP member: " + name)
        with z.open(entry) as stream:
            result[name] = hashlib.file_digest(stream, "sha256").hexdigest()
    return result
with ZipFile(a.original) as z:
    old = inventory(z)
with ZipFile(a.stable) as z:
    new = inventory(z)
    notice = z.read(notices + "SOURCE_DOWNLOAD.txt").decode("utf-8")
    record = json.loads(z.read(notices + "correspondence.json"))
with ZipFile(a.source) as z:
    src = inventory(z)
if {k:v for k,v in old.items() if not k.startswith(bulk)} != {k:v for k,v in new.items() if not k.startswith(notices)}:
    raise RuntimeError("Runtime payload changed or leaked bulk source")
if not any(k.startswith(bulk) for k in old):
    raise RuntimeError("Original source missing")
if src != {k.removeprefix("_OpenSVPFlow/"):v for k,v in old.items() if k.startswith(bulk)}:
    raise RuntimeError("Separate source not identical")
if new[notices + "correspondence.json"] != old[bulk + "correspondence.json"]:
    raise RuntimeError("Correspondence notice mismatch")
for rel in record["files"]:
    if rel.startswith(("VapourSynth-R82/licenses/", "BestSource-R21/licenses/")) and new.get(notices + rel) != old[bulk + rel]:
        raise RuntimeError("Missing or changed license: " + rel)
with a.source.open("rb") as f:
    digest = hashlib.file_digest(f, "sha256").hexdigest()
if digest not in notice or a.source.name not in notice:
    raise RuntimeError("Source download notice mismatch")
with ZipFile(a.old_combined) as z:
    oc = inventory(z)
with ZipFile(a.combined) as z:
    nc = inventory(z)
if set(oc) != set(nc) or len(nc) != 2:
    raise RuntimeError("Unexpected combined layout")
for name in nc:
    if name.endswith("_Source.zip"):
        if nc[name] != oc[name]:
            raise RuntimeError("FGS own source changed")
    elif name.endswith("_Stable.zip"):
        with a.stable.open("rb") as f:
            if nc[name] != hashlib.file_digest(f, "sha256").hexdigest():
                raise RuntimeError("Combined contains wrong Stable")
    else:
        raise RuntimeError("Unexpected combined entry")
print("PASS: all original runtime, FGS source, third-party source and license bytes preserved")
