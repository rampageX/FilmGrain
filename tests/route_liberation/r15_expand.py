"""R15a: real production graph and independent packet/visual acceptance."""
import argparse
import copy
from fractions import Fraction
from functools import lru_cache
import json
import math
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import threading
import uuid
import zipfile
import route_benchmark as rb
from runtime_batch import review_output, visual_status
from runtime_smoke import video, known_sar, packet_timeline, verify_packets, sdr_grade_defaults, sdr_grade_range
from r13_hdr_expand import strict_open, yes_no, write_lut, picture_pts, check_clock
from r14_mixed_expand import dvd_clip, reuse_dvd_fixture, DVD_TAGS
from r12_mixed_601 import canvas

HERE=Path(__file__).resolve().parent
ROUTES=("r15-hdr-mixed-preserve","r15-hdr-digital-preserve","r15-sdr-digital","r15-hdr-digital-sdr")
PC_ROUTES=("r15-hdr-pc-mixed-preserve","r15-hdr-pc-digital-preserve","r15-sdr-pc-digital")
PLATE_ROUTES=("r15c-sdr-plate-gpu","r15c-hdr-plate-preserve","r15c-hdr-plate-sdr")
SDR_MIXED=("r15d-pc-lut","r15d-pc-plate","r15d-601-geometry")
SUB_ROUTES=("r15e-sdr-sub","r15e-hdr-sub-preserve","r15e-hdr-sub-sdr")
DIGITAL_MIXED=("r15f-sdr-digital-lut","r15f-hdr-digital-sdr","r15f-hdr-pc-digital-preserve")
GPU_DIGITAL=("r15g-sdr-tv-digital-gpu","r15g-hdr-digital-sdr","r15g-sdr-pc-digital-gpu")
HDR_LUT_PLATE=("r15h-hdr-lut-gpu","r15h-hdr-plate-gpu","r15h-hdr-pc-plate-preserve")
SOURCE_LUT=("r15i-pc-grade-cpu","r15i-pc-grade-plate-gpu","r15i-601-lut-cpu")
GRADE_GRAIN=("r15j-pc-grade-plate-cpu","r15j-pc-grade-digital-gpu","r15j-tv-grade-digital-cpu")
GRADE_DIGITAL=("r15k-pc-grade-digital-cpu","r15k-hdr-grade-digital-cpu","r15k-hdr-grade-digital-gpu")
GRADE_HDR=("r15l-hdr-grade-lut-gpu","r15l-hdr-grade-plate-gpu")
GRADE_HDR_SUB=("r15m-hdr-grade-gpu-sub",)
SDR_SUB=("r15n-sdr-lut-sub","r15n-sdr-plate-sub","r15n-sdr-digital-sub")
MIXED=(ROUTES[0],PC_ROUTES[0])+PLATE_ROUTES+SDR_MIXED+SUB_ROUTES+HDR_LUT_PLATE+SOURCE_LUT+GRADE_GRAIN[:1]+GRADE_HDR+GRADE_HDR_SUB+SDR_SUB[:2]
PLATE_CASES=PLATE_ROUTES+(SDR_MIXED[1],)+HDR_LUT_PLATE[1:]+(SOURCE_LUT[1],GRADE_GRAIN[0],GRADE_HDR[1],SDR_SUB[1])
SDR={"color_range":"tv","color_space":"bt709","color_primaries":"bt709","color_transfer":"bt709"}

def write(path,obj):
    path.write_text(json.dumps(obj,indent=2,ensure_ascii=False),encoding="utf-8")

def sdr601_tags(v):
    missing=(None,"","unknown","unspecified")
    matrix=v.get("color_space")
    if matrix not in ("smpte170m","bt470bg"):
        raise ValueError("explicit BT.601 matrix required")
    tags=dict(color_space=matrix,color_range=sdr_grade_range(v))
    for key in ("color_transfer","color_primaries"):
        tag=v.get(key)
        if tag in missing:tag="bt709"
        if tag not in ("bt709","smpte170m","bt470bg","bt470m"):
            raise ValueError("unsupported 601 signal: "+key+"="+str(tag))
        tags[key]=tag
    return tags

def verify_bob(before,after,sp,dp,log):
    a,b=packet_timeline(before,sp),packet_timeline(after,dp)
    x=next(t for t in a if t[0]=="video");y=next(t for t in b if t[0]=="video")
    raw=picture_pts(log)
    clock=check_clock(y[1],raw,y[3])
    if len(raw)!=2*len(x[1]):raise ValueError("Bob frame count differs")
    tol=max(Fraction(2,1000),x[3]+y[3])
    # Every original frame is retained at the first field time. The second
    # field must lie between consecutive input timestamps, not a fixed CFR.
    if any(abs((p-x[1][0])-(q-raw[0]))>tol for p,q in zip(x[1],raw[::2])):
        raise ValueError("Bob input/first-field PTS differs")
    aa=[t for t in a if t[0]=="audio"];ba=[t for t in b if t[0]=="audio"]
    if len(aa)!=len(ba):raise ValueError("audio track count differs")
    worst=Fraction(0)
    for u,v in zip(aa,ba):
        if len(u[1])!=len(v[1]) or None in u[2] or u[2]!=v[2]:
            raise ValueError("audio packets differ")
        err=max(abs((p-x[1][0])-(q-y[1][0])) for p,q in zip(u[1],v[1]))
        if err>max(tol,u[3]+v[3]):raise ValueError("Bob relative audio PTS differs")
        worst=max(worst,err)
    return dict(clock,packet_timeline="PASS",audio_packet_hash="PASS" if aa else "NOT_APPLICABLE",max_audio_relative_pts_error_seconds=float(worst))

def signal(info,kind,allow_pc=False,require_pc=False):
    v=video(info)
    if kind=="601":return sdr601_tags(v)
    if kind=="plate":
        return "" # Actual dimensions/scaling are resolved by production; no fixed sample gate.
    if kind=="hdr":
        ranges=("tv","pc") if allow_pc else ("tv",)
        if v.get("color_transfer") not in ("smpte2084","arib-std-b67") or any(v.get(k)!=x for k,x in {"color_space":"bt2020nc","color_primaries":"bt2020"}.items()) or v.get("color_range") not in ranges:
            raise ValueError("HDR Preserve group requires BT.2020 PQ or HLG and the requested range")
        if require_pc and v.get("color_range")!="pc":raise ValueError("PC fixture not present")
    else:
        if require_pc and sdr_grade_range(v)!="pc":raise ValueError("PC fixture not present")
        return sdr_grade_defaults(v,allow_pc=allow_pc)
    return ""

def pc_fixture_cmd(source,target,ffmpeg,info,kind):
    signal(info,kind,allow_pc=True)
    v=video(info)
    if (v.get("color_range") if kind=="hdr" else sdr_grade_range(v))!="tv":
        raise ValueError("range conversion requires TV input")
    trc=v["color_transfer"] if kind=="hdr" else "bt709"
    matrix="2020_ncl" if kind=="hdr" else "709"
    prim="2020" if kind=="hdr" else "709"
    vf="zscale=matrixin="+matrix+":matrix="+matrix+":primariesin="+prim+":primaries="+prim+":transferin="+trc+":transfer="+trc+":rangein=limited:range=full:dither=none,format=yuv420p10le"
    # Retain field semantics when explicitly signalled; the production route will
    # decide actual support. Do not deinterlace or force square pixels / CFR.
    if v.get("field_order") in ("tt","bt"):vf+=",setfield=tff"
    elif v.get("field_order") in ("bb","tb"):vf+=",setfield=bff"
    return [str(ffmpeg),"-hide_banner","-nostdin","-n","-copyts","-i",str(source),"-map","0:v:0","-map","0:a?","-vf",vf,
            "-c:v","ffv1","-level","3","-pix_fmt","yuv420p10le","-fps_mode:v","passthrough",
            "-color_range","pc","-colorspace","bt2020nc" if kind=="hdr" else "bt709","-color_primaries","bt2020" if kind=="hdr" else "bt709","-color_trc",trc,"-c:a","copy",str(target)]

# Media scans are test-only. Keep one decoded scan per unchanged file, with
# explicit decoder threading and a bounded but non-duration-gating timeout.
MEDIA_TIMEOUT=900

def media_key(path,ffprobe):
    path=Path(path).resolve(strict=True)
    stat=path.stat()
    return str(path),stat.st_size,stat.st_mtime_ns,str(Path(ffprobe).resolve(strict=True))

def probe_json(argv):
    p=subprocess.run(argv,capture_output=True,check=True,timeout=MEDIA_TIMEOUT,shell=False)
    if p.stderr.strip():
        raise ValueError("media scan reported errors: "+p.stderr.decode("utf-8",errors="replace"))
    return json.loads(p.stdout)

@lru_cache(maxsize=12)
def scan_cached(path,size,mtime,ffprobe):
    print("[Media] decoded scan:",path,flush=True)
    data=probe_json([ffprobe,"-v","error","-threads","0","-count_frames","-show_frames",
                     "-show_streams","-show_format","-show_entries",
                     "frame=media_type,stream_index,interlaced_frame,top_field_first",
                     "-of","json",path])
    frames=data.pop("frames",[])
    v=video(data)
    fields=[(int(x.get("interlaced_frame",0)),int(x.get("top_field_first",0)) if int(x.get("interlaced_frame",0)) else 0)
            for x in frames if x.get("stream_index")==v["index"] and x.get("media_type")=="video"]
    if len(fields)!=int(v["nb_read_frames"]):raise ValueError("decoded frame/field evidence differs")
    return data,fields

def probe(path,ffprobe):
    return scan_cached(*media_key(path,ffprobe))[0]

def frame_fields(path,ffprobe):
    return scan_cached(*media_key(path,ffprobe))[1]

@lru_cache(maxsize=12)
def packets_cached(path,size,mtime,ffprobe):
    return probe_json([ffprobe,"-v","error","-show_packets","-show_data_hash","sha256",
                       "-show_entries","packet=stream_index,pts,dts,duration,data_hash",
                       "-of","json",path])["packets"]

def packets(path,ffprobe):
    return packets_cached(*media_key(path,ffprobe))

def decoded_sha256(path,ffmpeg,vf=""):
    argv=[str(ffmpeg),"-hide_banner","-v","error","-xerror","-nostdin","-threads","0",
          "-i",str(path),"-map","0:v:0","-an","-sn","-dn"]
    if vf:argv+=["-vf",vf]
    argv+=["-c:v","rawvideo","-threads:v","1","-pix_fmt","yuv420p10le",
           "-fps_mode:v","passthrough","-f","hash","-hash","sha256","-"]
    p=subprocess.run(argv,capture_output=True,check=True,timeout=MEDIA_TIMEOUT,shell=False)
    if p.stderr.strip():raise ValueError("decoded pixel verification reported errors: "+p.stderr.decode("utf-8",errors="replace"))
    match=re.fullmatch(r"SHA256=([0-9a-fA-F]{64})",p.stdout.decode("ascii").strip())
    if not match:raise ValueError("missing decoded SHA256")
    return match.group(1).lower()

def resume_hdr_source(prior,proof,exe_hash):
    data=json.loads((prior/"summary.json").read_text(encoding="utf-8-sig"))
    if data.get("commit")!=proof["GitCommit"] or data.get("hashes",{}).get("exe")!=exe_hash:
        raise ValueError("prior run does not match retained production EXE")
    rows={x["route"]:x for x in data["cases"]}
    if rows.get(PC_ROUTES[2],{}).get("status")!="PASS" or rows[PC_ROUTES[2]].get("visual")!="PASS":
        raise ValueError("prior SDR acceptance not present; this is an HDR-only continuation")
    if any(rows.get(route,{}).get("status")=="PASS" for route in PC_ROUTES[:2]):
        raise ValueError("already accepted HDR case; do not repeat it with this continuation")
    row=rows[PC_ROUTES[0]]
    source=Path(row["original_source"]).resolve(strict=True)
    if rb.sha256(source)!=row["original_sha256"]:raise ValueError("original HDR source changed since prior attempt")
    return source,data

def retained_fixture(prior,source,kind,ffmpeg,before):
    if prior is None:return None
    target=prior/("pc-"+kind+".mkv")
    command=prior/("pc-"+kind+"-evidence")/"command.json"
    if not target.is_file() or not command.is_file():return None
    old=json.loads(command.read_text(encoding="utf-8-sig"))
    expected=pc_fixture_cmd(source,target,ffmpeg,before,kind)
    # The original tool path may change; all actual conversion arguments must match.
    if old[1:]!=expected[1:]:return None
    if target.stat().st_size==0:return None
    return target

def prepare_pc(source,kind,root,ffmpeg,ffprobe,prior=None):
    before=probe(source,ffprobe);v=video(before)
    signal(before,kind,allow_pc=True)
    range_code=v.get("color_range") if kind=="hdr" else sdr_grade_range(v)
    if range_code=="pc":
        return source,{"mode":"existing-pc","original":str(source),"sha256":rb.sha256(source)}
    target=root/("pc-"+kind+".mkv")
    evidence=root/("pc-"+kind+"-evidence");evidence.mkdir(exist_ok=True)
    write(evidence/"source_probe.json",before)
    sp=packets(source,ffprobe);write(evidence/"source_packets.json",sp)
    retained=retained_fixture(prior,source,kind,ffmpeg,before)
    if retained is not None:
        target=retained
        print("[Resume] verify retained PC fixture without encoding:",target,flush=True)
    argv=pc_fixture_cmd(source,target,ffmpeg,before,kind)
    write(evidence/"command.json",argv)
    if retained is None:
        with (evidence/"conversion.log").open("wb") as log:
            subprocess.run(argv,stdout=log,stderr=subprocess.STDOUT,check=True,timeout=MEDIA_TIMEOUT,shell=False)
    after=probe(target,ffprobe);dp=packets(target,ffprobe);w=video(after)
    write(evidence/"fixture_probe.json",after);write(evidence/"fixture_packets.json",dp)
    signal(after,kind,allow_pc=True,require_pc=True)
    if (v["width"],v["height"],known_sar(v) or 1,v.get("nb_read_frames"))!=(w["width"],w["height"],known_sar(w) or 1,w.get("nb_read_frames")):
        raise ValueError("PC fixture geometry, SAR or frames changed")
    if kind=="hdr" and v["color_transfer"]!=w["color_transfer"]:raise ValueError("PC fixture transfer changed")
    fields=frame_fields(source,ffprobe);after_fields=frame_fields(target,ffprobe)
    if fields!=after_fields:raise ValueError("PC fixture decoded field flags changed")
    result=verify_packets(before,after,sp,dp)
    info=dict(result,mode="TV-to-PC-zscale-lossless",original=str(source),original_sha256=rb.sha256(source),fixture=str(target),sha256=rb.sha256(target),fields="PASS")
    if retained is not None:
        # The previous run timed out before recording a fixture hash. Verify the
        # actual converted pixels, not merely the tags or prior success log.
        expected_pixels=decoded_sha256(source,ffmpeg,argv[argv.index("-vf")+1])
        actual_pixels=decoded_sha256(target,ffmpeg)
        if expected_pixels!=actual_pixels:raise ValueError("retained PC fixture decoded pixels differ")
        info.update(mode="retained-PC-fixture-verified",decoded_sha256=actual_pixels,pixel_equivalence="PASS",prior=str(prior))
    write(root/("pc-"+kind+"-verified.json"),info)
    return target,info

def geometry(v,mixed):
    w,h=v["width"],v["height"]
    if mixed:
        ratio=Fraction(w,h)*(known_sar(v) or 1)
        even=lambda x:max(2,2*math.floor(x/2+Fraction(1,2)))
        if ratio>=Fraction(1280,720):
            w,h=1280,min(720,even(Fraction(1280)/ratio))
        else:
            w,h=min(1280,even(720*ratio)),720
        w,h=w-16,h-24
    return canvas(w,h)

def validate(before,after,sp,dp,route,name,log=""):
    a,b=video(before),video(after)
    mixed=route in MIXED+ DIGITAL_MIXED+GPU_DIGITAL+GRADE_GRAIN[1:]+GRADE_DIGITAL+SDR_SUB
    if (b["width"],b["height"])!=geometry(a,mixed):
        raise ValueError("output geometry differs: expected "+str(geometry(a,mixed)))
    sar=1 if mixed else known_sar(a) or 1
    if known_sar(b)!=sar:raise ValueError("output SAR differs")
    if b.get("codec_name")!="hevc" or b.get("pix_fmt") not in ("yuv420p10le","p010le"):
        raise ValueError("HEVC Main10 output required")
    bob=route in (SDR_MIXED[2],SOURCE_LUT[2]) and "bwdif_cuda=" in next((line for line in log.splitlines() if "[RL R15d] actual command:" in line or "[RL R15i] actual command:" in line),"")
    expected_frames=int(a.get("nb_read_frames") or 0)*(2 if bob else 1)
    if not expected_frames or int(b.get("nb_read_frames") or 0)!=expected_frames:
        raise ValueError("frame count differs")
    tags=sdr601_tags(a) if route in (SDR_MIXED[2],SOURCE_LUT[2]) else {k:a.get(k) for k in SDR} if route.endswith("-preserve") else dict(SDR,color_range="pc" if route in PC_ROUTES+SDR_MIXED[:2]+SOURCE_LUT[:2]+GRADE_GRAIN[:2]+GRADE_DIGITAL[:1]+(GPU_DIGITAL[2],) else "tv")
    if any(b.get(k)!=x for k,x in tags.items()):raise ValueError("output signal differs: "+str(tags))
    if b.get("field_order")!="progressive":raise ValueError("output not progressive")
    for info,ps in ((before,sp),(after,dp)):
        t=next(t for t in packet_timeline(info,ps) if t[0]=="video")
        if len(t[1])!=int(video(info)["nb_read_frames"]) or any(y<=x for x,y in zip(t[1],t[1][1:])):
            raise ValueError("video packet count or monotonic PTS differs")
    if [s.get("codec_name") for s in before["streams"] if s["codec_type"]=="audio"]!=[s.get("codec_name") for s in after["streams"] if s["codec_type"]=="audio"]:
        raise ValueError("audio codec differs")
    if "_EXPNAT" not in name or ("_FG_DG55" in name)!=(route not in MIXED):
        raise ValueError("output name differs")
    if ("_SUB_" in name)!=(route in SUB_ROUTES+GRADE_HDR_SUB+SDR_SUB):raise ValueError("subtitle name differs")
    if route in DIGITAL_MIXED and ("_LUT_" not in name or "_C_" not in name):raise ValueError("Digital Grain CPU LUT name differs")
    if route in GPU_DIGITAL and ("_LUT_" not in name or "_G_" not in name):raise ValueError("Digital Grain GPU LUT name differs")
    if route in PLATE_CASES and ("_STR80" not in name or "_FG_" not in name or
            (route in (PLATE_ROUTES[0],SDR_MIXED[1],HDR_LUT_PLATE[1]) and "_G_" not in name) or
            (route==PLATE_ROUTES[2] and "_C_" not in name)):
        raise ValueError("Plate/LUT name differs")
    if route in HDR_LUT_PLATE[:2] and ("_G_" not in name or "_LUT_" not in name):raise ValueError("HDR normalized LUT name differs")
    if route in SDR_MIXED[:2] and ("_G_" not in name or ("_STR80" in name)!=(route==SDR_MIXED[1])):raise ValueError("PC LUT/Plate name differs")
    if route==SDR_MIXED[2] and ("_LUT_" in name or "_FG_" in name):raise ValueError("601 geometry name differs")
    if route in SOURCE_LUT and ("_LUT_" not in name or ("_G_" if route==SOURCE_LUT[1] else "_C_") not in name or ("_CC_" in name)!=(route!=SOURCE_LUT[2]) or ("_STR80" in name)!=(route==SOURCE_LUT[1])):raise ValueError("source-domain LUT/Color Grade name differs")
    if route in GRADE_GRAIN and ("_LUT_" not in name or "_CC_" not in name or ("_G_" if route==GRADE_GRAIN[1] else "_C_") not in name or ("_STR80" in name)!=(route==GRADE_GRAIN[0])):raise ValueError("composed grade grain name differs")
    if route in GRADE_DIGITAL and ("_LUT_" not in name or "_CC_" not in name or "_FG_DG55" not in name or ("_G_" if route.endswith("-gpu") else "_C_") not in name):raise ValueError("composed grade digital name differs")
    if route in GRADE_HDR and ("_LUT_" not in name or "_CC_" not in name or "_G_" not in name or ("_STR80" in name)!=(route==GRADE_HDR[1])):raise ValueError("HDR composed normalized LUT name differs")
    if route in GRADE_HDR_SUB and ("_LUT_" not in name or "_CC_" not in name or "_G_" not in name or "_SUB_" not in name or "_EXPNAT" not in name or "_FG_" in name):raise ValueError("HDR composed GPU LUT/subtitle Expand name differs")
    if route in SDR_SUB and ("_LUT_" not in name or "_G_" not in name or ("_FG_" in name)!=(route!=SDR_SUB[0]) or ("_STR80" in name)!=(route==SDR_SUB[1])):
        raise ValueError("SDR GPU LUT/Grain/subtitle name differs")
    result=verify_bob(before,after,sp,dp,log) if bob else verify_packets(before,after,sp,dp)
    return dict(result,geometry="PASS",signal="PASS",frames="PASS",codec="PASS")

def self_test():
    v={"codec_type":"video","width":1920,"height":1080,"color_transfer":"arib-std-b67","color_primaries":"bt2020","color_space":"bt2020nc","color_range":"tv"}
    assert signal({"streams":[v]},"hdr")==""
    assert geometry(v,True)==canvas(1264,696)
    assert geometry(dict(v,width=720,height=480,sample_aspect_ratio="8:9"),True)==canvas(944,696)
    assert signal({"streams":[{"codec_type":"video","width":768,"height":432}]},"sdr").startswith("setparams=")
    for x in ("pc","jpeg"):
        try:signal({"streams":[dict(v,color_range=x)]},"hdr")
        except ValueError:pass
        else:raise AssertionError("incorrect HDR range admitted")
    assert signal({"streams":[dict(v,color_range="pc")]},"hdr",allow_pc=True,require_pc=True)==""
    s={"codec_type":"video","width":720,"height":480,"color_range":"pc","pix_fmt":"yuv420p","sample_aspect_ratio":"8:9"}
    assert signal({"streams":[s]},"sdr",allow_pc=True,require_pc=True).startswith("setparams=")
    for kind,source in (("hdr",v),("hdr",dict(v,color_transfer="smpte2084")),("sdr",dict(s,color_range="tv"))):
        cmd=pc_fixture_cmd("input","output","ffmpeg",{"streams":[source]},kind)
        vf=cmd[cmd.index("-vf")+1]
        assert "rangein=limited:range=full" in vf and "setsar" not in vf and cmd[cmd.index("-color_range")+1]=="pc"
        assert cmd[cmd.index("-c:a")+1]=="copy" and cmd[cmd.index("-fps_mode:v")+1]=="passthrough"
    wrapper=(HERE/"Run_R15bAdapter.ps1").read_text(encoding="utf-8-sig")
    m=re.search(r"\[ValidateSet\(([^)]*)\)\]\[string\]\$ExpectRoute",wrapper)
    assert m and tuple(re.findall(r"'([^']+)'",m.group(1)))==PC_ROUTES
    wrapper=(HERE/"Run_R15cAdapter.ps1").read_text(encoding="utf-8-sig")
    m=re.search(r"\[ValidateSet\(([^)]*)\)\]\[string\]\$ExpectRoute",wrapper)
    assert m and tuple(re.findall(r"'([^']+)'",m.group(1)))==PLATE_ROUTES
    assert signal({"streams":[{"codec_type":"video","width":642,"height":358}]},"plate")==""
    wrapper=(HERE/"Run_R15dAdapter.ps1").read_text(encoding="utf-8-sig")
    m=re.search(r"\[ValidateSet\(([^)]*)\)\]\[string\]\$ExpectRoute",wrapper)
    assert m and tuple(re.findall(r"'([^']+)'",m.group(1)))==SDR_MIXED
    for matrix in ("smpte170m","bt470bg"):
        for range_code in ("pc","tv",None):
            v601=dict(v,color_space=matrix,color_primaries="bt470m",color_transfer="bt470m",color_range=range_code)
            assert signal({"streams":[v601]},"601")["color_range"]==(range_code or "tv")
    try:signal({"streams":[dict(v,color_space="bt709")]},"601")
    except ValueError:pass
    else:raise AssertionError("BT.709 admitted as explicit 601")
    wrapper=(HERE/"Run_R15eAdapter.ps1").read_text(encoding="utf-8-sig")
    m=re.search(r"\[ValidateSet\(([^)]*)\)\]\[string\]\$ExpectRoute",wrapper)
    assert m and tuple(re.findall(r"'([^']+)'",m.group(1)))==SUB_ROUTES
    wrapper=(HERE/"Run_R15fAdapter.ps1").read_text(encoding="utf-8-sig")
    m=re.search(r"\[ValidateSet\(([^)]*)\)\]\[string\]\$ExpectRoute",wrapper)
    assert m and tuple(re.findall(r"'([^']+)'",m.group(1)))==DIGITAL_MIXED
    assert all(x not in MIXED for x in DIGITAL_MIXED+GPU_DIGITAL)
    wrapper=(HERE/"Run_R15gAdapter.ps1").read_text(encoding="utf-8-sig")
    m=re.search(r"\[ValidateSet\(([^)]*)\)\]\[string\]\$ExpectRoute",wrapper)
    assert m and set(re.findall(r"'([^']+)'",m.group(1)))==set(GPU_DIGITAL)
    wrapper=(HERE/"Run_R15hAdapter.ps1").read_text(encoding="utf-8-sig")
    m=re.search(r"\[ValidateSet\(([^)]*)\)\]\[string\]\$ExpectRoute",wrapper)
    assert m and tuple(re.findall(r"'([^']+)'",m.group(1)))==HDR_LUT_PLATE
    wrapper=(HERE/"Run_R15iAdapter.ps1").read_text(encoding="utf-8-sig")
    m=re.search(r"\[ValidateSet\(([^)]*)\)\]\[string\]\$ExpectRoute",wrapper)
    assert m and tuple(re.findall(r"'([^']+)'",m.group(1)))==SOURCE_LUT
    wrapper=(HERE/"Run_R15jAdapter.ps1").read_text(encoding="utf-8-sig")
    m=re.search(r"\[ValidateSet\(([^)]*)\)\]\[string\]\$ExpectRoute",wrapper)
    assert m and tuple(re.findall(r"'([^']+)'",m.group(1)))==GRADE_GRAIN
    wrapper=(HERE/"Run_R15kAdapter.ps1").read_text(encoding="utf-8-sig")
    m=re.search(r"\[ValidateSet\(([^)]*)\)\]\[string\]\$ExpectRoute",wrapper)
    assert m and tuple(re.findall(r"'([^']+)'",m.group(1)))==GRADE_DIGITAL
    wrapper=(HERE/"Run_R15lAdapter.ps1").read_text(encoding="utf-8-sig")
    m=re.search(r"\[ValidateSet\(([^)]*)\)\]\[string\]\$ExpectRoute",wrapper)
    assert m and tuple(re.findall(r"'([^']+)'",m.group(1)))==GRADE_HDR
    wrapper=(HERE/"Run_R15mAdapter.ps1").read_text(encoding="utf-8-sig")
    m=re.search(r"\[ValidateSet\(([^)]*)\)\]\[string\]\$ExpectRoute",wrapper)
    assert m and tuple(re.findall(r"'([^']+)'",m.group(1)))==GRADE_HDR_SUB
    # Exercise the actual final validator, including common predicates which
    # previously rejected an otherwise successful R15m output.
    route=GRADE_HDR_SUB[0]
    src=dict(v,index=0,nb_read_frames="2",time_base="1/50",sample_aspect_ratio="1:1")
    dst=dict(src,**SDR);dst.update(width=1444,height=944,codec_name="hevc",pix_fmt="yuv420p10le",field_order="progressive")
    ps=[dict(stream_index=0,pts=i,dts=i) for i in range(2)]
    name="input_HEVC_LUT_test_CC_grade_G_SDR_Hable_SUB_FILMCLASSIC35D_EXPNAT.mkv"
    assert validate({"streams":[src]},{"streams":[dst]},ps,ps,route,name)["geometry"]=="PASS"
    for bad,badname in ((dict(dst,width=2196,height=1460),name),(dst,name.replace("_SUB_","_")),(dst,name.replace("_G_","_C_")),(dst,name.replace("_SUB_","_FG_DG55_SUB_"))):
        try:validate({"streams":[src]},{"streams":[bad]},ps,ps,route,badname)
        except ValueError:pass
        else:raise AssertionError("invalid R15m geometry/name accepted")
    wrapper=(HERE/"Run_R15nAdapter.ps1").read_text(encoding="utf-8-sig")
    m=re.search(r"\[ValidateSet\(([^)]*)\)\]\[string\]\$ExpectRoute",wrapper)
    assert m and tuple(re.findall(r"'([^']+)'",m.group(1)))==SDR_SUB
    # Full final validation for ALL new cases, not isolated name predicates.
    src=dict(src,**SDR);src["pix_fmt"]="yuv420p"
    for route,grain in zip(SDR_SUB,("","_FG_PLATE_STR80","_FG_DG55")):
        name="input_HEVC"+grain+"_LUT_test_G_SUB_FILMCLASSIC35D_EXPNAT.mkv"
        assert validate({"streams":[src]},{"streams":[dst]},ps,ps,route,name)["geometry"]=="PASS"
        bad_grain=name.replace(grain,"") if grain else name.replace("_SUB_","_FG_DG55_SUB_")
        for bad,badname in ((dict(dst,width=2196,height=1460),name),(dict(dst,color_range="pc"),name),(dst,name.replace("_SUB_","_")),(dst,name.replace("_G_","_C_")),(dst,bad_grain)):
            try:validate({"streams":[src]},{"streams":[bad]},ps,ps,route,badname)
            except ValueError:pass
            else:raise AssertionError("invalid R15n geometry/signal/name accepted: "+route)
    from tempfile import TemporaryDirectory
    from unittest.mock import patch
    with TemporaryDirectory() as tmp:
        root=Path(tmp);source=root/"source.mkv";source.write_bytes(b"source")
        target=root/"pc-hdr.mkv";target.write_bytes(b"completed fixture")
        ff=Path(sys.executable)
        evidence=root/"pc-hdr-evidence";evidence.mkdir()
        before={"streams":[v]}
        write(evidence/"command.json",pc_fixture_cmd(source,target,ff,before,"hdr"))
        rows=[{"route":PC_ROUTES[0],"status":"FAIL","original_source":str(source),"original_sha256":rb.sha256(source)},
              {"route":PC_ROUTES[1],"status":"NOT_RUN"},
              {"route":PC_ROUTES[2],"status":"PASS","visual":"PASS","output_sha256":"0"*64}]
        write(root/"summary.json",{"commit":"test","hashes":{"exe":"proof"},"cases":rows})
        assert resume_hdr_source(root,{"GitCommit":"test"},"proof")[0]==source.resolve()
        assert retained_fixture(root,source,"hdr",ff,before)==target
        assert len(PC_ROUTES[:2])==2 and PC_ROUTES[2] not in PC_ROUTES[:2]
        report={"streams":[dict(v,index=0,nb_read_frames="1")],"format":{},"frames":[{"media_type":"video","stream_index":0,"interlaced_frame":0}]}
        scan_cached.cache_clear()
        with patch(__name__+".probe_json",return_value=report) as mocked:
            assert probe(source,ff)["streams"][0]["nb_read_frames"]=="1"
            assert frame_fields(source,ff)==[(0,0)]
            assert mocked.call_count==1
            argv=mocked.call_args.args[0]
            assert argv[argv.index("-threads")+1]=="0" and MEDIA_TIMEOUT>60
        scan_cached.cache_clear()
        source.write_bytes(b"changed")
        try:resume_hdr_source(root,{"GitCommit":"test"},"proof")
        except ValueError:pass
        else:raise AssertionError("changed source accepted")
    print("PASS R15 independent signal/geometry, retained fixture and shared media scan self-test")

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for k in ("candidate","ffmpeg","out","proof","hdr","hdr-pc","sdr","sdr-pc","plate","source601","check-asset"):
        p.add_argument("--"+k,type=Path)
    p.add_argument("--signal",choices=("hdr","sdr","plate","601"))
    p.add_argument("--self-test",action="store_true")
    p.add_argument("--pc-batch",action="store_true")
    p.add_argument("--plate-batch",action="store_true")
    p.add_argument("--grade-hdr-sub-batch",action="store_true")
    p.add_argument("--sdr-sub-batch",action="store_true")
    p.add_argument("--r13c-ui",action="store_true")
    p.add_argument("--grade-hdr-batch",action="store_true")
    p.add_argument("--grade-digital-batch",action="store_true")
    p.add_argument("--grade-grain-batch",action="store_true")
    p.add_argument("--source-lut-batch",action="store_true")
    p.add_argument("--r15d-batch",action="store_true")
    p.add_argument("--subtitle-batch",action="store_true")
    p.add_argument("--digital-mixed-batch",action="store_true")
    p.add_argument("--gpu-digital-batch",action="store_true")
    p.add_argument("--hdr-lut-plate-batch",action="store_true")
    p.add_argument("--resume-hdr",type=Path,help="Resume only the two pending PC HDR cases")
    p.add_argument("--require-pc",action="store_true")
    a=p.parse_args()
    if a.self_test:self_test();return 0
    if a.r13c_ui and not a.grade_hdr_sub_batch:p.error("--r13c-ui requires --grade-hdr-sub-batch")
    if sum((a.pc_batch,a.plate_batch,a.r15d_batch,a.subtitle_batch,a.digital_mixed_batch,a.gpu_digital_batch,a.hdr_lut_plate_batch,a.source_lut_batch,a.grade_grain_batch,a.grade_digital_batch,a.grade_hdr_batch,a.grade_hdr_sub_batch,a.sdr_sub_batch))>1:p.error("select one batch")
    if a.resume_hdr and (not a.pc_batch or a.hdr or a.sdr):p.error("--resume-hdr requires --pc-batch without new asset selections")
    if a.check_asset:
        try:
            ffprobe=a.ffmpeg.with_name("ffprobe.exe" if os.name=="nt" else "ffprobe")
            data=json.loads(subprocess.run([str(ffprobe),"-v","error","-show_streams","-show_format","-of","json",str(a.check_asset)],capture_output=True,check=True,timeout=30).stdout)
            print("[Signal]",signal(data,a.signal,allow_pc=a.grade_hdr_batch or a.grade_hdr_sub_batch or a.pc_batch or a.r15d_batch or a.source_lut_batch or ((a.digital_mixed_batch or a.gpu_digital_batch or a.hdr_lut_plate_batch or a.grade_grain_batch or a.grade_digital_batch) and a.require_pc),require_pc=a.require_pc));return 0
        except Exception as exc:print("[Asset]",exc);return 1
    if any(getattr(a,k) is None for k in ("candidate","ffmpeg","out","proof")):p.error("missing runtime paths")
    exe,ffmpeg=(getattr(a,k).resolve(strict=True) for k in ("candidate","ffmpeg"))
    ffprobe=ffmpeg.with_name("ffprobe.exe").resolve(strict=True)
    proof=dict(line.split("=",1) for line in a.proof.read_text(encoding="ascii").splitlines() if "=" in line)
    if not re.fullmatch(r"[0-9a-f]{40}",proof.get("GitCommit","")) or rb.sha256(exe)!=proof.get("ExecutableSHA256","").lower():raise ValueError("candidate/CI proof mismatch")
    root=a.out.resolve()/(("Results_RL_R15n_" if a.sdr_sub_batch else "Results_RL_R15m_" if a.grade_hdr_sub_batch else "Results_RL_R15l_" if a.grade_hdr_batch else "Results_RL_R15k_" if a.grade_digital_batch else "Results_RL_R15j_" if a.grade_grain_batch else "Results_RL_R15i_" if a.source_lut_batch else "Results_RL_R15h_" if a.hdr_lut_plate_batch else "Results_RL_R15g_" if a.gpu_digital_batch else "Results_RL_R15f_" if a.digital_mixed_batch else "Results_RL_R15e_" if a.subtitle_batch else "Results_RL_R15d_" if a.r15d_batch else "Results_RL_R15c_" if a.plate_batch else "Results_RL_R15b_" if a.pc_batch else "Results_RL_R15a_")+uuid.uuid4().hex[:12]);root.mkdir(parents=True,exist_ok=False)
    summary={"schema":1,"commit":proof["GitCommit"],"status":"FAIL","visual":"NOT_RUN","cases":[]}
    cancel=threading.Event()
    try:
        summary["hashes"]={k:rb.sha256(v) for k,v in {"exe":exe,"ffmpeg":ffmpeg,"ffprobe":ffprobe}.items()}
        lut=root/"r15_controlled.cube";write_lut(lut)
        prior=None
        if a.resume_hdr:
            prior=a.resume_hdr.resolve(strict=True)
            a.hdr,previous=resume_hdr_source(prior,proof,summary["hashes"]["exe"])
            summary["resumed_from"]=str(prior)
            summary["prior_accepted"]=[{"route":PC_ROUTES[2],"status":"PASS","visual":"PASS","output_sha256":next(x["output_sha256"] for x in previous["cases"] if x["route"]==PC_ROUTES[2])}]
        routes=SDR_SUB if a.sdr_sub_batch else GRADE_HDR_SUB if a.grade_hdr_sub_batch else GRADE_HDR if a.grade_hdr_batch else GRADE_DIGITAL if a.grade_digital_batch else GRADE_GRAIN if a.grade_grain_batch else SOURCE_LUT if a.source_lut_batch else HDR_LUT_PLATE if a.hdr_lut_plate_batch else GPU_DIGITAL if a.gpu_digital_batch else DIGITAL_MIXED if a.digital_mixed_batch else SUB_ROUTES if a.subtitle_batch else SDR_MIXED if a.r15d_batch else PLATE_ROUTES if a.plate_batch else PC_ROUTES[:2] if prior is not None else PC_ROUTES if a.pc_batch else ROUTES
        pc_prepared={};pc_failed={}
        inputs=(a.sdr,)*len(SDR_SUB) if a.sdr_sub_batch else (a.hdr,) if a.grade_hdr_sub_batch else (a.hdr,a.hdr) if a.grade_hdr_batch else (a.sdr_pc or a.sdr,a.hdr,a.hdr) if a.grade_digital_batch else (a.sdr_pc or a.sdr,a.sdr_pc or a.sdr,a.sdr) if a.grade_grain_batch else (a.sdr,a.sdr,a.source601) if a.source_lut_batch else (a.hdr,a.hdr,a.hdr_pc or a.hdr) if a.hdr_lut_plate_batch else (a.sdr,a.hdr,a.sdr_pc or a.sdr) if a.gpu_digital_batch else (a.sdr,a.hdr,a.hdr_pc or a.hdr) if a.digital_mixed_batch else (a.sdr,a.hdr,a.hdr) if a.subtitle_batch else (a.sdr,a.sdr,a.source601) if a.r15d_batch else (a.sdr,a.hdr,a.hdr) if a.plate_batch else (a.hdr,a.hdr,a.sdr) if a.pc_batch else (a.hdr,a.hdr,a.sdr,a.hdr)
        plate=a.plate.resolve(strict=True) if (a.plate_batch or a.r15d_batch or a.hdr_lut_plate_batch or a.source_lut_batch or a.grade_grain_batch or a.grade_hdr_batch or a.sdr_sub_batch) and a.plate else None
        if plate:summary["plate"]={"path":str(plate),"sha256":rb.sha256(plate)}
        summary["hashes"]["lut"]=rb.sha256(lut)
        for route,source in zip(routes,inputs):
            row={"route":route,"status":"FAIL","visual":"NOT_RUN"};summary["cases"].append(row)
            if source is None:row.update(status="NOT_RUN",reason="source not available");continue
            if route in PLATE_CASES and plate is None:row.update(status="NOT_RUN",reason="Plate not available");continue
            if route in (HDR_LUT_PLATE[1],GRADE_HDR[1]) and summary["cases"][0]["status"]!="PASS":
                row.update(status="NOT_RUN",reason="dependent normalized HDR->SDR LUT representative did not pass");continue
            if route==GPU_DIGITAL[1] and a.sdr is not None and summary["cases"][0]["status"]!="PASS":
                row.update(status="NOT_RUN",reason="dependent G05d GPU LUT representative did not pass");continue
            if route==DIGITAL_MIXED[1] and a.sdr is not None and summary["cases"][0]["status"]!="PASS":
                row.update(status="NOT_RUN",reason="dependent G05d CPU LUT representative did not pass");continue
            if route==SDR_MIXED[1] and summary["cases"][0]["status"]!="PASS":
                row.update(status="NOT_RUN",reason="dependent PC LUT representative did not pass");continue
            if route==ROUTES[3] and a.sdr is not None and summary["cases"][-2]["status"]!="PASS":
                row.update(status="NOT_RUN",reason="dependent G05d representative did not pass");continue
            case=root/route;case.mkdir()
            output=None;src=None
            try:
                source=source.resolve(strict=True)
                row["original_source"]=str(source);row["original_sha256"]=rb.sha256(source)
                if a.pc_batch or route in SDR_MIXED[:2]+SOURCE_LUT[:2]+GRADE_GRAIN[:2]+GRADE_DIGITAL[:1] or route in (DIGITAL_MIXED[2],GPU_DIGITAL[2],HDR_LUT_PLATE[2]):
                    kind="hdr" if route.endswith("-preserve") else "sdr"
                    if kind in pc_failed:row.update(status="NOT_RUN",reason=pc_failed[kind]);continue
                    if kind not in pc_prepared:
                        try:pc_prepared[kind]=prepare_pc(source,kind,root,ffmpeg,ffprobe,prior=prior)
                        except Exception as exc:pc_failed[kind]="PC fixture preparation: "+repr(exc);raise
                    source,row["fixture"]=pc_prepared[kind]
                if route in (SDR_MIXED[2],SOURCE_LUT[2]) and source.suffix.lower()==".vob":
                    cached=reuse_dvd_fixture(a.out.resolve(),row["original_sha256"],summary["hashes"])
                    if cached is not None:
                        source=cached;row["fixture_reuse"]={"path":str(source),"sha256":rb.sha256(source)}
                    else:
                        # Only prepare the already supported DVD special case; all other
                        # assets go to production unchanged, without sample-format gates.
                        header=probe(source,ffprobe);v=video(header)
                        if sdr601_tags(v)==DVD_TAGS and v.get("field_order") in ("tt","tb","bt","bb"):
                            source=dvd_clip(source,case/"dvd-remux.mkv",ffmpeg,ffprobe)
                row["source"]=str(source);row["source_sha256"]=rb.sha256(source)
                isolated=case/"isolated & ( ) ^ % !";isolated.mkdir()
                src=isolated/("input"+source.suffix);shutil.copy2(source,src)
                row["isolated_sha256"]=rb.sha256(src)
                if row["isolated_sha256"]!=row["source_sha256"]:raise ValueError("isolated input copy differs")
                argv=[rb.powershell_path(),"-NoProfile","-STA","-ExecutionPolicy","Bypass","-File",HERE/("Run_R15nAdapter.ps1" if a.sdr_sub_batch else "Run_R15mAdapter.ps1" if a.grade_hdr_sub_batch else "Run_R15lAdapter.ps1" if a.grade_hdr_batch else "Run_R15kAdapter.ps1" if a.grade_digital_batch else "Run_R15jAdapter.ps1" if a.grade_grain_batch else "Run_R15iAdapter.ps1" if a.source_lut_batch else "Run_R15hAdapter.ps1" if a.hdr_lut_plate_batch else "Run_R15gAdapter.ps1" if a.gpu_digital_batch else "Run_R15fAdapter.ps1" if a.digital_mixed_batch else "Run_R15eAdapter.ps1" if a.subtitle_batch else "Run_R15dAdapter.ps1" if a.r15d_batch else "Run_R15cAdapter.ps1" if a.plate_batch else "Run_R15bAdapter.ps1" if a.pc_batch else "Run_R15Adapter.ps1"),"-Exe",exe,"-Root",isolated,"-InputFile",src,"-Ffmpeg",ffmpeg,"-ExpectRoute",route]
                if route in MIXED+ DIGITAL_MIXED+GPU_DIGITAL+GRADE_GRAIN[1:]+GRADE_DIGITAL+GRADE_HDR_SUB+SDR_SUB and route!=SDR_MIXED[2]:argv+=["-Lut",lut]
                if route in PLATE_CASES:argv+=["-Plate",plate]
                print("Running:",route,flush=True)
                row["process"]=rb.run_process(argv,root,case/"runtime.log",850,cancel)
                outputs=list((isolated/"output").glob("*.mkv"))
                if len(outputs)==1:
                    output=outputs[0];row.update(output=str(output),output_sha256=rb.sha256(output))
                log=(case/"runtime.log").read_text(encoding="utf-8",errors="replace")
                before=probe(source,ffprobe);sp=packets(source,ffprobe)
                write(case/"source_probe.json",before);write(case/"source_packets.json",sp)
                if output is not None:
                    after=probe(output,ffprobe);dp=packets(output,ffprobe)
                    write(case/"output_probe.json",after);write(case/"output_packets.json",dp)
                if "R12_CAPABILITY_NOT_RUN:" in log:row.update(status="NOT_RUN",reason="real GPU capability absent");continue
                if row["process"]["status"]!="PASS" or output is None:raise ValueError("actual production execution failed or target not admitted; inspect runtime.log")
                marker="[RL R15n] " if route in SDR_SUB else "[RL R15m] " if route in GRADE_HDR_SUB else "[RL R15l] " if route in GRADE_HDR else "[RL R15k] " if route in GRADE_DIGITAL else "[RL R15j] " if route in GRADE_GRAIN else "[RL R15i] " if route in SOURCE_LUT else "[RL R15h] " if route in HDR_LUT_PLATE else "[RL R15g] " if route in GPU_DIGITAL else "[RL R15f] " if route in DIGITAL_MIXED else "[RL R15e] " if route in SUB_ROUTES else "[RL R15d] " if route in SDR_MIXED else "[RL R15c] " if route in PLATE_ROUTES else "[RL R15] "
                if marker+"actual prepared graph PASS: "+route not in log:raise ValueError("actual graph marker absent")
                row["media"]=validate(before,after,sp,dp,route,output.name,log)
                for k in ("dup","drop"):
                    n=max([int(x) for x in re.findall(r"(?:%s_frames=|\b%s=)\s*(\d+)"%(k,k),log)],default=None)
                    row[k+"_frames"]=n
                    if n not in (None,0):raise ValueError("nonzero "+k+" count")
                row["automatic"]="PASS"
                visual_name=route+" (check both subtitle cues, effect and expanded picture)" if route in SDR_SUB else route+" (check both FGS R15m subtitle cues remain correctly timed and inside the expanded picture)" if route in GRADE_HDR_SUB else route+" (check the first two FGS R15e subtitle cues remain inside the picture)" if route in SUB_ROUTES else route
                row["visual"]=review_output(visual_name,output,opener=strict_open if os.name=="nt" else None,confirm=yes_no)
                row["status"]="PASS" if row["visual"]=="PASS" else "FAIL"
            except KeyboardInterrupt:cancel.set();row["reason"]="cancelled";break
            except Exception as exc:
                row["reason"]=repr(exc)
                if src is not None and src.exists() and not (case/"source_probe.json").exists():
                    try:write(case/"source_probe.json",probe(src,ffprobe))
                    except Exception as e:row["source_probe_error"]=repr(e)
        if a.r13c_ui:
            import r13c_ui
            summary["cases"].append(r13c_ui.run(exe,a.hdr,ffmpeg,lut,root,cancel,proof.get("R13cUiDriverSHA256")))
        states=[r["status"] for r in summary["cases"]]
        summary["status"]="PASS" if len(states)==len(routes)+int(a.r13c_ui) and all(s=="PASS" for s in states) else "PARTIAL" if "PASS" in states else "FAIL"
    except KeyboardInterrupt:cancel.set();summary["reason"]="cancelled"
    except Exception as exc:summary["reason"]=repr(exc)
    finally:
        summary["visual"]=visual_status(summary["cases"]);write(root/"summary.json",summary)
        archive=root.with_suffix(".zip")
        with zipfile.ZipFile(archive,"w",zipfile.ZIP_DEFLATED) as z:
            for f in root.rglob("*"):
                if f.is_file() and f.suffix in (".json",".log",".txt",".srt"):z.write(f,f.relative_to(root))
        print(json.dumps(summary,ensure_ascii=False,indent=2));print("Return:",archive)
    return 0 if summary["status"]=="PASS" else 1
if __name__=="__main__":sys.exit(main())
