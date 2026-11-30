"""R10 directed production Plate EOF acceptance. Reuse existing runtime runner."""
import argparse
import json
import os
from pathlib import Path
import subprocess
import sys
import uuid
from fractions import Fraction
from r04_digital_batch import clip
from r05_av1_hdr_grade import valid_lut
from runtime_batch import validate_plan
from runtime_smoke import probe, short_sample, video, known_sar, packets, packet_timeline

def cases(sdr,hlg,vfr,field,plate,lut):
    common={"label":"candidate","plate":str(plate)}
    def item(name,source,route,group,**extra):
        return dict(common,id=name,source=str(source),expect_route="r10-"+route,group=group,**extra)
    return [
        item("R10_SDR_PLATE",sdr,"hevc-plate","ordinary"),
        item("R10_SDR_LUT_PLATE",sdr,"hevc-plate-lut","ordinary",lut=str(lut)),
        item("R10_H264_PLATE",sdr,"h264-plate","h264"),
        item("R10_X264_PLATE",sdr,"x264-plate","x264"),
        item("R10_HDR_FALLBACK",hlg,"hevc-plate-hdr","hdr"),
        item("R10_FRUC_DIRECT",sdr,"hevc-plate-fruc","fruc"),
        item("R10_FRUC_DOWNLOAD",sdr,"h264-plate-fruc","fruc"),
        item("R10_BWDIF_CUDA",field,"hevc-plate-field","field"),
        item("R10_VFR_OFFSET",vfr,"hevc-plate-vfr","vfr"),
    ]

def make_clip(source,target,ffmpeg,ffprobe):
    header=json.loads(subprocess.run([str(ffprobe),"-v","error","-show_format","-of","json",str(source)],capture_output=True,check=True,timeout=30).stdout)
    if float(header["format"]["duration"])>10:
        clip(source,target,ffmpeg)
        return target
    return source

def derive(sdr,target,ffmpeg,ffprobe,field):
    vf="fps=50,tinterlace=mode=interleave_top" if field else "select='not(eq(mod(n,7),3))'"
    cmd=[str(ffmpeg),"-hide_banner","-nostdin","-n","-copyts"]
    if field:
        cmd+=["-i",str(sdr),"-map","0:v:0","-map","0:a?","-vf",vf]
    else:
        # Offset only the video; keep the copied audio's actual clock as the common origin.
        # An absolute container offset would change reported Matroska duration without
        # changing playable length and confound the existing strict duration oracle.
        cmd+=["-itsoffset","0.32","-i",str(sdr),"-i",str(sdr),"-map","0:v:0","-map","1:a","-vf",vf]
    if field:
        cmd+=["-c:v","mpeg2video","-flags","+ilme+ildct","-top","1","-q:v","2"]
    else:
        cmd+=["-c:v","libx264","-preset","ultrafast","-crf","18","-enc_time_base:v","demux"]
    cmd+=["-pix_fmt","yuv420p","-fps_mode:v","passthrough","-color_range","tv","-colorspace","bt709","-color_trc","bt709","-color_primaries","bt709","-c:a","copy",str(target)]
    with target.with_suffix(".log").open("wb") as log:
        subprocess.run(cmd,stdout=log,stderr=subprocess.STDOUT,check=True,timeout=120,shell=False)
    result=probe(target,ffprobe);v=video(result)
    if field:
        if v.get("field_order") not in {"tt","tb","bt","bb"} or Fraction(v["avg_frame_rate"])!=25:
            raise ValueError("generated field fixture does not have 25fps interlaced signal")
    else:
        tracks=packet_timeline(result,packets(target,ffprobe))
        track=next(t for t in tracks if t[0]=="video")
        audio=[t for t in tracks if t[0]=="audio"]
        pts=track[1];deltas=[y-x for x,y in zip(pts,pts[1:])]
        if not deltas or len(set(deltas))<2 or min(deltas)<=0 or max(deltas)<Fraction(3,2)*min(deltas) or pts[0]<=0 or not audio or pts[0]-min(t[1][0] for t in audio)<Fraction(1,5):
            raise ValueError("generated VFR fixture lacks increasing variable PTS/nonzero video delay")
    return target

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for k in ("candidate","sdr","hlg","plate","lut","ffmpeg","out"):p.add_argument("--"+k,type=Path)
    p.add_argument("--plan-only",action="store_true")
    p.add_argument("--check-lut",type=Path)
    a=p.parse_args()
    if a.check_lut is not None:
        try:return 0 if valid_lut(a.check_lut) else 1
        except (OSError,ValueError):return 1
    if a.plan_only:
        print(json.dumps({"status":"NOT_RUN","cases":validate_plan({"schema":1,"cases":cases("SDR.mkv","HLG.mkv","VFR.mkv","FIELD.mkv","Plate.mov","LUT.cube")})},indent=2))
        return 0
    if any(getattr(a,k) is None for k in ("candidate","sdr","hlg","plate","lut","ffmpeg","out")):p.error("all runtime paths required")
    exe,sdr,hlg,plate,lut,ffmpeg=(getattr(a,k).resolve(strict=True) for k in ("candidate","sdr","hlg","plate","lut","ffmpeg"))
    ffprobe=ffmpeg.with_name("ffprobe.exe")
    if not valid_lut(lut):raise ValueError("invalid 3D LUT")
    pp=json.loads(subprocess.run([str(ffprobe),"-v","error","-select_streams","v:0","-show_entries","stream=width,height","-of","json",str(plate)],capture_output=True,check=True,timeout=30).stdout)["streams"][0]
    if (pp["width"],pp["height"])!=(1920,1080):raise ValueError("Plate dimensions")
    out=a.out.resolve();root=out/("R10_inputs_"+uuid.uuid4().hex[:12]);root.mkdir(parents=True,exist_ok=False)
    sdr=make_clip(sdr,root/"sdr.mkv",ffmpeg,ffprobe);hlg=make_clip(hlg,root/"hlg.mkv",ffmpeg,ffprobe)
    for source,hdr in ((sdr,False),(hlg,True)):
        info=probe(source,ffprobe);v=video(info)
        if not short_sample(info,hdr) or (v["width"],v["height"])!=(1920,1080) or known_sar(v)!=1 or v.get("color_range")!="tv" or v.get("color_space")!=("bt2020nc" if hdr else "bt709") or v.get("color_primaries")!=("bt2020" if hdr else "bt709") or v.get("color_transfer")!=("arib-std-b67" if hdr else "bt709"):
            raise ValueError("R10 source signal differs: "+str(source))
    # Independent fixture groups: a failed derivation is recorded and does not prevent other real cases.
    extras={}
    for name,field in (("vfr",False),("field",True)):
        target=root/(name+".mkv")
        try:extras[name]=derive(sdr,target,ffmpeg,ffprobe,field)
        except Exception as exc:
            (root/(name+".error.txt")).write_text(repr(exc),encoding="utf-8")
            extras[name]=root/(name+".fixture_failed.mkv")
    manifest=root/"manifest.json"
    manifest.write_text(json.dumps({"schema":1,"cases":cases(sdr,hlg,extras["vfr"],extras["field"],plate,lut)},indent=2),encoding="utf-8")
    env=dict(os.environ);env.pop("FGS_RL_R07_HWD_PRODUCTION",None);env.pop("FGS_RL_R07_HWD_DIAGNOSTIC",None)
    return subprocess.call([sys.executable,str(Path(__file__).with_name("runtime_batch.py")),"--manifest",str(manifest),"--candidate",str(exe),"--ffmpeg",str(ffmpeg),"--out",str(out),"--visual-gate","--run"],env=env,shell=False)

if __name__=="__main__":sys.exit(main())
