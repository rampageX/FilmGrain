"""Resume only unfinished R04 cases after checking immutable previous evidence."""
import argparse
import json
from pathlib import Path
import subprocess
import sys
import uuid
import zipfile
import route_benchmark as rb
from runtime_batch import validate_plan

HERE=Path(__file__).resolve().parent
PREVIOUS_SHA="d2d7a6f0078d6de480a378e63e70ad107ed4f43fb42fd73de5c45b25a670e45a"
MANIFEST_SHA="65a073dd862a1e0725af885ad93983b85d5d34a4ca218e288a62485c2a99eba6"
EXE_SHA="91977697363f1826f249f63d0ab2799934473faf8f28cae121b18c4fb073ad2a"
FFMPEG_SHA="2dcfa6d24b5076ab9f92b22655d241d76d549fdbe0e3ae7805cf5af9b5d29331"
FFPROBE_SHA="23a37632acda6290da7dcec91e24f447cd99fb61622b9f04a60eafee99260de3"

def remaining(cases, previous):
    ids=["A10_HDR_GPU_GRADE_FRUC","A10_H264_FRUC","A11_CPU_GRADE","A10_AV1"]
    rows=previous["results"]
    if [r["id"] for r in cases]!=ids or [r["id"] for r in rows]!=ids or [r["status"] for r in rows]!=["PASS","FAIL","NOT_RUN","NOT_RUN"]:
        raise ValueError("Unexpected prior R04 case set")
    good=rows[0]
    if good.get("visual")!="PASS" or good["summary"].get("gpu")!="PASS" or good["summary"].get("exe_sha256")!=EXE_SHA or good["summary"].get("actual_route")!="R04_DIGITAL_HEVC_FRUC_HDR_GPU_GRADE_DIRECT":
        raise ValueError("Prior HDR acceptance not established")
    return cases[1:]

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for key in ("candidate","manifest","previous","ffmpeg","out"):
        p.add_argument("--"+key,type=Path,required=True)
    a=p.parse_args()
    for path,digest in ((a.previous,PREVIOUS_SHA),(a.manifest,MANIFEST_SHA),(a.candidate,EXE_SHA),(a.ffmpeg,FFMPEG_SHA),(a.ffmpeg.with_name("ffprobe.exe"),FFPROBE_SHA)):
        if rb.sha256(path)!=digest:
            raise ValueError("Prior evidence/tool SHA256 mismatch: "+str(path))
    with zipfile.ZipFile(a.previous) as z:
        previous=json.loads(z.read("summary.json"))
    cases=validate_plan(json.loads(a.manifest.read_text(encoding="utf-8-sig")))
    if previous.get("manifest_sha256")!=MANIFEST_SHA:
        raise ValueError("Prior manifest fingerprint mismatch")
    pending=remaining(cases,previous)
    if any(rb.sha256(Path(row["source"]))!="164efb6996d64a1ada2144a2e864ca90d341148b9243d2224b2e54ba0d8e2076" for row in pending):
        raise ValueError("Prior SDR clip SHA256 mismatch")
    if rb.sha256(Path(pending[1]["lut"]))!="4ca71fc3a3bbe7e5fa86a917596feb4fd1f7aa552be676ab52e8aca89e40b1ff":
        raise ValueError("Prior LUT SHA256 mismatch")
    root=a.out.resolve()/("R04_resume_"+uuid.uuid4().hex[:12])
    root.mkdir(parents=True,exist_ok=False)
    manifest=root/"manifest.json"
    manifest.write_text(json.dumps({"schema":1,"cases":pending},indent=2),encoding="utf-8")
    print("HDR route already accepted; no repeat. Running three remaining cases.",flush=True)
    return subprocess.call([sys.executable,str(HERE/"runtime_batch.py"),"--manifest",str(manifest),"--candidate",str(a.candidate.resolve()),"--ffmpeg",str(a.ffmpeg.resolve()),"--out",str(a.out.resolve()),"--run"],shell=False)

if __name__=="__main__":
    sys.exit(main())
