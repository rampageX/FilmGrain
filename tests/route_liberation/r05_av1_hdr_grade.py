"""Two new AV1 HDR-to-SDR + composed LUT + Digital Grain routes."""
import argparse
import json
import math
from pathlib import Path
import subprocess
import sys
import uuid
from r04_digital_batch import clip
from runtime_batch import validate_plan

HERE=Path(__file__).resolve().parent

def make_cases(source,lut,resize=False,crop=False,standalone_crop=False,bars_sub=False):
    common={"label":"candidate","source":str(source),"lut":str(lut)}
    if bars_sub:
        return [dict(common,id="A11_AV1_HDR_BARS_SUB_GPU_GRADE_FRUC",expect_route="r04-av1-hdr-grade-bars-sub-gpu-fruc")]
    if standalone_crop:
        return [dict(common,id="A11_AV1_HDR_STANDALONE_CROP_GPU_GRADE_FRUC",expect_route="r04-av1-hdr-grade-standalone-crop-gpu-fruc")]
    if crop:
        return [dict(common,id="A11_AV1_HDR_RESIZE_CROP_GPU_GRADE_FRUC",expect_route="r04-av1-hdr-resize-grade-crop-gpu-fruc")]
    if resize:
        return [
            dict(common,id="A11_AV1_HDR_RESIZE_GPU_GRADE_FRUC",expect_route="r04-av1-hdr-resize-grade-gpu-fruc"),
            dict(common,id="A11_AV1_HDR_RESIZE_CPU_GRADE",expect_route="r04-av1-hdr-resize-grade-cpu"),
        ]
    return [
        dict(common,id="A11_AV1_HDR_GPU_GRADE_FRUC",expect_route="r04-av1-hdr-grade-gpu-fruc"),
        dict(common,id="A11_AV1_HDR_CPU_GRADE",expect_route="r04-av1-hdr-grade-cpu"),
    ]

def valid_lut(path):
    size=None
    count=0
    with path.open(encoding="utf-8-sig") as source:
        for line in source:
            parts=line.split("#",1)[0].split()
            if not parts:
                continue
            key=parts[0].upper()
            if key=="LUT_3D_SIZE":
                if size is not None or len(parts)!=2:
                    return False
                size=int(parts[1])
            elif key in {"TITLE","DOMAIN_MIN","DOMAIN_MAX","LUT_3D_INPUT_RANGE"}:
                continue
            elif len(parts)==3 and all(math.isfinite(float(value)) for value in parts):
                count+=1
            else:
                return False
    return size is not None and size>=2 and count==size**3

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for key in ("candidate","hlg","lut","ffmpeg","out"):
        p.add_argument("--"+key,type=Path)
    p.add_argument("--plan-only",action="store_true")
    p.add_argument("--resize",action="store_true")
    p.add_argument("--crop",action="store_true")
    p.add_argument("--standalone-crop",action="store_true")
    p.add_argument("--bars-sub",action="store_true")
    p.add_argument("--check-lut",type=Path)
    a=p.parse_args()
    if a.check_lut is not None:
        try:
            return 0 if valid_lut(a.check_lut) else 1
        except (OSError,ValueError):
            return 1
    if a.plan_only:
        cases=validate_plan({"schema":1,"cases":make_cases("HLG.mkv","LUT.cube",a.resize,a.crop,a.standalone_crop,a.bars_sub)})
        print(json.dumps({"status":"NOT_RUN","cases":cases},indent=2))
        return 0
    if any(getattr(a,k) is None for k in ("candidate","hlg","lut","ffmpeg","out")):
        p.error("all runtime paths are required")
    source=a.hlg.resolve(strict=True)
    lut=a.lut.resolve(strict=True)
    ffmpeg=a.ffmpeg.resolve(strict=True)
    if not valid_lut(lut):
        raise ValueError("Expected a valid 3D CUBE LUT")
    root=a.out.resolve()/("R05_hdr_grade_inputs_"+uuid.uuid4().hex[:12])
    root.mkdir(parents=True,exist_ok=False)
    report=subprocess.run([str(ffmpeg.with_name("ffprobe.exe")),"-v","error","-show_entries","format=duration","-of","default=nw=1:nk=1",str(source)],capture_output=True,check=True,timeout=30,shell=False)
    duration=float(report.stdout.strip())
    if not math.isfinite(duration) or duration<=0:
        raise ValueError("Invalid source duration")
    if duration>12:
        dest=root/"hlg.mkv"
        clip(source,dest,ffmpeg)
        source=dest
    manifest=root/"manifest.json"
    cases=validate_plan({"schema":1,"cases":make_cases(source,lut,a.resize,a.crop,a.standalone_crop,a.bars_sub)})
    manifest.write_text(json.dumps({"schema":1,"cases":cases},indent=2),encoding="utf-8")
    return subprocess.call([sys.executable,str(HERE/"runtime_batch.py"),"--manifest",str(manifest),"--candidate",str(a.candidate.resolve(strict=True)),"--ffmpeg",str(ffmpeg),"--out",str(a.out.resolve()),"--visual-gate","--run"],shell=False)

if __name__=="__main__":
    sys.exit(main())
