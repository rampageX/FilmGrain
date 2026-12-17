"""One gated R04 acceptance batch. Two short source clips, four directed production routes."""
import argparse
import json
from pathlib import Path
import subprocess
import sys
import uuid

import route_benchmark as rb
from runtime_batch import validate_plan

HERE=Path(__file__).resolve().parent

def make_cases(sdr, hlg, lut):
    common={"label":"candidate","source":str(sdr)}
    return [
        {"id":"A10_HDR_GPU_GRADE_FRUC","label":"candidate","source":str(hlg),"lut":str(lut),"expect_route":"r04-hdr-grade-fruc"},
        dict(common,id="A10_H264_FRUC",expect_route="r04-h264-fruc"),
        dict(common,id="A11_CPU_GRADE",lut=str(lut),expect_route="r04-hevc-grade"),
        dict(common,id="A10_AV1",expect_route="r04-av1"),
    ]

def clip(source, dest, ffmpeg):
    cmd=[str(ffmpeg),"-hide_banner","-nostdin","-n","-noaccurate_seek","-ss","0","-i",str(source),"-t","8","-map","0:v:0","-map","0:a?","-c","copy","-avoid_negative_ts","make_zero",str(dest)]
    with dest.with_suffix(".log").open("wb") as log:
        subprocess.run(cmd,stdout=log,stderr=subprocess.STDOUT,check=True,timeout=60,shell=False)

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for key in ("candidate","sdr","hlg","lut","ffmpeg","out"):
        p.add_argument("--"+key,type=Path)
    p.add_argument("--run",action="store_true")
    a=p.parse_args()
    if not a.run:
        cases=validate_plan({"schema":1,"cases":make_cases("SDR.mkv","HLG.mkv","LUT.cube")})
        print(json.dumps({"status":"NOT_RUN","cases":cases},indent=2))
        return 0
    if any(getattr(a,k) is None for k in ("candidate","sdr","hlg","lut","ffmpeg","out")):
        p.error("all paths are required for --run")
    candidate, sdr, hlg, lut, ffmpeg=[getattr(a,k).resolve(strict=True) for k in ("candidate","sdr","hlg","lut","ffmpeg")]
    if sdr==hlg:
        raise ValueError("SDR and HDR assets must be distinct")
    root=a.out.resolve()/("R04_inputs_"+uuid.uuid4().hex[:12])
    root.mkdir(parents=True,exist_ok=False)
    sdr_clip,hlg_clip=root/"sdr.mkv",root/"hlg.mkv"
    clip(sdr,sdr_clip,ffmpeg)
    clip(hlg,hlg_clip,ffmpeg)
    manifest=root/"manifest.json"
    cases=validate_plan({"schema":1,"cases":make_cases(sdr_clip,hlg_clip,lut)})
    manifest.write_text(json.dumps({"schema":1,"cases":cases},indent=2),encoding="utf-8")
    print("Shared clips:",sdr_clip,hlg_clip,flush=True)
    return subprocess.call([sys.executable,str(HERE/"runtime_batch.py"),"--manifest",str(manifest),"--candidate",str(candidate),"--ffmpeg",str(ffmpeg),"--out",str(a.out.resolve()),"--visual-gate","--run"],shell=False)

if __name__=="__main__":
    sys.exit(main())
