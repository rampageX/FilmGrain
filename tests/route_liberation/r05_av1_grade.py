"""AV1 SDR LUT/grade plus Digital Grain: two representative cases, same source and LUT."""
import argparse
import json
from pathlib import Path
import subprocess
import sys
import uuid
import route_benchmark as rb
from r04_digital_batch import clip
from runtime_batch import validate_plan

HERE=Path(__file__).resolve().parent
def main():
    p=argparse.ArgumentParser(description=__doc__)
    for key in ("candidate","sdr","lut","ffmpeg","out"):
        p.add_argument("--"+key,type=Path,required=True)
    a=p.parse_args()
    source=a.sdr.resolve(strict=True)
    lut=a.lut.resolve(strict=True)
    root=a.out.resolve()/("R05_grade_inputs_"+uuid.uuid4().hex[:12])
    root.mkdir(parents=True,exist_ok=False)
    if rb.sha256(source)!="164efb6996d64a1ada2144a2e864ca90d341148b9243d2224b2e54ba0d8e2076":
        dest=root/"sdr.mkv"
        clip(source,dest,a.ffmpeg.resolve(strict=True))
        source=dest
    manifest=root/"manifest.json"
    cases=validate_plan({"schema":1,"cases":[{"id":"A11_AV1_GPU_GRADE_FRUC","label":"candidate","source":str(source),"lut":str(lut),"expect_route":"r04-av1-grade-gpu-fruc"},{"id":"A11_AV1_CPU_GRADE","label":"candidate","source":str(source),"lut":str(lut),"expect_route":"r04-av1-grade-cpu"}]})
    manifest.write_text(json.dumps({"schema":1,"cases":cases},indent=2),encoding="utf-8")
    return subprocess.call([sys.executable,str(HERE/"runtime_batch.py"),"--manifest",str(manifest),"--candidate",str(a.candidate.resolve()),"--ffmpeg",str(a.ffmpeg.resolve()),"--out",str(a.out.resolve()),"--visual-gate","--run"],shell=False)
if __name__=="__main__":
    sys.exit(main())
