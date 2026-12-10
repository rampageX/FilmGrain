"""Re-hash an experimental replacement and run actual decoder/CPU SVP tests."""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import sys

p = argparse.ArgumentParser()
p.add_argument("--runtime", type=Path, required=True)
p.add_argument("--report", type=Path, required=True)
a = p.parse_args()
manifest = a.runtime / "runtime.json"
m = json.loads(manifest.read_text(encoding="utf-8"))
m["files"] = {}
for f in sorted(a.runtime.rglob("*")):
    if f.is_file() and f != manifest:
        with f.open("rb") as stream:
            m["files"][f.relative_to(a.runtime).as_posix()] = hashlib.file_digest(stream, "sha256").hexdigest()
m["experimental_bestsource_rebuild"] = True
manifest.write_text(json.dumps(m, indent=2)+"\n", encoding="utf-8")
subprocess.run([sys.executable, str(Path(__file__).with_name("verify_runtime.py")),
                "--runtime", str(a.runtime)], check=True, timeout=180)
a.report.write_text(json.dumps({"status": "PASS", "scope": "BestSource decode, SDR/HDR CPU, relocation; not GPU or publication"}, indent=2)+"\n", encoding="utf-8")
