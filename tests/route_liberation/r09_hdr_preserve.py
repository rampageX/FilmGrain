"""R09 production HDR Preserve: two independent, gated case groups."""
import argparse
import json
from pathlib import Path
import subprocess
import sys
import uuid
from r04_digital_batch import clip
from r05_av1_hdr_grade import valid_lut
from runtime_batch import validate_plan
from runtime_smoke import probe, short_sample, video, known_sar
from fractions import Fraction

def make_cases(source,plate,lut):
    common={"source":str(source),"label":"candidate"}
    return [
        dict(common,id="R09_HEVC_HDR_FUSED",group="grain",expect_route="r09-hevc-hdr-grain"),
        dict(common,id="R09_AV1_HDR_FUSED",group="grain",expect_route="r09-av1-hdr-grain"),
        dict(common,id="R09_HDR_PLATE_DIRECT",group="plate",expect_route="r09-hevc-hdr-plate",plate=str(plate)),
        dict(common,id="R09_HDR_PLATE_RESIZE_LUT",group="plate",expect_route="r09-hevc-hdr-plate-resize-lut",plate=str(plate),lut=str(lut)),
    ]

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for key in ("candidate","hlg","plate","lut","ffmpeg","out"):
        p.add_argument("--"+key,type=Path)
    p.add_argument("--plan-only",action="store_true")
    p.add_argument("--check-lut",type=Path)
    a=p.parse_args()
    if a.check_lut is not None:
        try:return 0 if valid_lut(a.check_lut) else 1
        except (OSError,ValueError):return 1
    if a.plan_only:
        cases=validate_plan({"schema":1,"cases":make_cases("HLG.mkv","Plate.mov","LUT.cube")})
        print(json.dumps({"status":"NOT_RUN","cases":cases},indent=2))
        return 0
    if any(getattr(a,k) is None for k in ("candidate","hlg","plate","lut","ffmpeg","out")):
        p.error("all runtime paths required")
    candidate,source,plate,lut,ffmpeg=(getattr(a,k).resolve(strict=True) for k in ("candidate","hlg","plate","lut","ffmpeg"))
    ffprobe=ffmpeg.with_name("ffprobe.exe")
    if not valid_lut(lut):raise ValueError("invalid 3D LUT")
    pp=json.loads(subprocess.run([str(ffprobe),"-v","error","-select_streams","v:0","-show_entries","stream=width,height","-of","json",str(plate)],capture_output=True,check=True,timeout=30).stdout)["streams"][0]
    if (pp["width"],pp["height"])!=(1920,1080):raise ValueError("Plate dimensions")
    out=a.out.resolve()
    root=out/("R09_inputs_"+uuid.uuid4().hex[:12])
    root.mkdir(parents=True,exist_ok=False)
    header=json.loads(subprocess.run([str(ffprobe),"-v","error","-show_format","-of","json",str(source)],capture_output=True,check=True,timeout=30).stdout)
    if float(header["format"]["duration"])>12:
        target=root/"hlg.mkv"
        clip(source,target,ffmpeg)
        source=target
    report=probe(source,ffprobe)
    v=video(report)
    if not short_sample(report,True) or (v["width"],v["height"])!=(1920,1080) or v.get("pix_fmt") not in {"yuv420p10le","p010le"} or v.get("color_transfer")!="arib-std-b67" or v.get("color_range")!="tv" or v.get("color_primaries")!="bt2020" or v.get("color_space")!="bt2020nc" or Fraction(v["avg_frame_rate"])!=50 or known_sar(v)!=1:
        raise ValueError("R09 requires short 1080p50 10-bit HLG BT.2020 TV SAR1:1")
    manifest=root/"manifest.json"
    manifest.write_text(json.dumps({"schema":1,"cases":make_cases(source,plate,lut)},indent=2),encoding="utf-8")
    import os
    env=dict(os.environ)
    env.pop("FGS_RL_R07_HWD_PRODUCTION",None)
    env.pop("FGS_RL_R07_HWD_DIAGNOSTIC",None)
    return subprocess.call([sys.executable,str(Path(__file__).with_name("runtime_batch.py")),"--manifest",str(manifest),"--candidate",str(candidate),"--ffmpeg",str(ffmpeg),"--out",str(out),"--visual-gate","--run"],env=env,shell=False)

if __name__=="__main__":
    sys.exit(main())
