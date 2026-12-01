"""R14c grouped production GPU acceptance. No repeated R13f or R12 encodes."""
import argparse
import copy
from fractions import Fraction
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
from runtime_smoke import probe, video, known_sar, packets, packet_timeline, verify, verify_packets, verify_r03_packets, r04_rate_matches, sdr_grade_defaults
from r10_plate_eof import make_clip
from r11b_border_accept import trace, inspect_pts
from r13_hdr_expand import validate_source, yes_no, strict_open, picture_pts, check_clock, write_lut
from r12_mixed_601 import canvas
HERE=Path(__file__).resolve().parent
ROUTES=("r14-pal-bob","r14-hlg-plate-cpu","r14-gpu-expand")

def write(path,obj):
    path.write_text(json.dumps(obj,indent=2,ensure_ascii=False),encoding="utf-8")

DVD_TAGS={"color_range":"tv","color_space":"bt470bg","color_primaries":"bt470m","color_transfer":"bt470m"}

def validate_pal(info,short=True):
    v=video(info)
    # Exercise the explicit BT.470M signal and actual interlaced picture, not a PAL raster or rate.
    if v.get("field_order") not in {"tt","tb","bt","bb"} or Fraction(v["avg_frame_rate"])<=0:
        raise ValueError("BT.601 Bob requires an interlaced source with valid frame rate")
    for key,expected in DVD_TAGS.items():
        value=v.get(key)
        if key=="color_range" and value in MISSING and not v.get("pix_fmt","").startswith("yuvj"):
            continue
        if value!=expected:raise ValueError("BT.601 Bob signal mismatch: "+key+"="+str(value))
    if short:
        duration=float(info["format"]["duration"])
        if not math.isfinite(duration) or not 0<duration<=12:raise ValueError("short clip duration")
    return {"color_range":"tv"} if v.get("color_range") in MISSING else {}

SDR_TAGS={"color_range":"tv","color_space":"bt709","color_primaries":"bt709","color_transfer":"bt709"}
MISSING=(None,"","unknown","unspecified")

def validate_sdr(info,short=True):
    v=video(info)
    # Fixed 1080 geometry is required by the existing R14 graph oracle, not a production gate.
    sar=known_sar(v)
    if sar is None:
        dar=v.get("display_aspect_ratio")
        if dar in (None,"","N/A","0:1","unknown","unspecified","16:9"):
            sar=Fraction(1)
    if (v["width"],v["height"])!=(1920,1080) or sar!=1 or v.get("pix_fmt") not in {"yuv420p","yuv420p10le","nv12","p010le"} or v.get("field_order") not in {"progressive","unknown","",None,"unspecified"}:
        raise ValueError("expected 1080p progressive 8/10-bit 4:2:0 SDR with square display pixels")
    if Fraction(v["avg_frame_rate"])<=0:
        raise ValueError("invalid source frame rate")
    if short:
        duration=float(info["format"]["duration"])
        if not math.isfinite(duration) or not 0<duration<=12:raise ValueError("short clip duration")
    # Reuse the existing effective BT.709 TV policy. Explicit conflicting tags are NOT relabeled.
    sdr_grade_defaults(v)
    return {key:expected for key,expected in SDR_TAGS.items() if v.get(key) in MISSING}

def check_sdr_asset(path,ffmpeg,validator=validate_sdr):
    ffprobe=ffmpeg.with_name("ffprobe.exe" if os.name=="nt" else "ffprobe")
    p=subprocess.run([str(ffprobe),"-v","error","-show_streams","-show_format","-of","json",str(path)],capture_output=True,check=True,timeout=30,shell=False)
    defaults=validator(json.loads(p.stdout),short=False)
    if defaults:print("[Signal defaults] "+json.dumps(defaults,ensure_ascii=False))
    return defaults

def dvd_clip_command(source,target,ffmpeg,audio):
    cmd=[str(ffmpeg),"-hide_banner","-nostdin","-n","-noaccurate_seek","-ss","0","-i",str(source),"-t","8","-map","0:v:0","-map","0:a?","-c","copy"]
    # MKV cannot carry DVD-packed LPCM. Unpack only that audio track, losslessly.
    for i,s in enumerate(audio):
        if s.get("codec_name")=="pcm_dvd":
            cmd += ["-c:a:"+str(i),"pcm_s16le" if s.get("sample_fmt")=="s16" else "pcm_s32le"]
    return cmd+["-avoid_negative_ts","make_zero",str(target)]

def dvd_clip(source,target,ffmpeg,ffprobe):
    header=json.loads(subprocess.run([str(ffprobe),"-v","error","-show_streams","-show_format","-of","json",str(source)],capture_output=True,check=True,timeout=30).stdout)
    audio=[s for s in header["streams"] if s["codec_type"]=="audio"]
    cmd=dvd_clip_command(source,target,ffmpeg,audio)
    with target.with_suffix(".log").open("wb") as log:
        subprocess.run(cmd,stdout=log,stderr=subprocess.STDOUT,check=True,timeout=60,shell=False)
    return target

def self_test():
    args=dvd_clip_command("source.vob","short.mkv","ffmpeg",[{"codec_name":"ac3"},{"codec_name":"pcm_dvd","sample_fmt":"s16"},{"codec_name":"pcm_dvd","sample_fmt":"s32"}])
    assert args[args.index("-c")+1]=="copy" and "-c:a:0" not in args and args[args.index("-c:a:1")+1]=="pcm_s16le" and args[args.index("-c:a:2")+1]=="pcm_s32le"
    assert not any(x.startswith("-c:a") for x in dvd_clip_command("source.vob","short.mkv","ffmpeg",[]))

    wrapper=(HERE/"Run_R14Adapter.ps1").read_text(encoding="utf-8-sig")
    assert "[ValidateSet("+",".join("'"+x+"'" for x in ROUTES)+")]" in wrapper
    assert "$Ffmpeg,$Plate,$Lut,$ExpectRoute" in wrapper
    assert canvas(720,576)==(824,720) and canvas(1264,696)==(1444,944) and canvas(1920,1080)==(2196,1460)
    p=[Fraction(0),Fraction(1,50),Fraction(2,50)]
    assert inspect_pts(p,p)["exact_relative_pts"] and not inspect_pts(p+[p[-1]],p)["exact_relative_pts"]
    sample={"streams":[{"codec_type":"video","width":1920,"height":1080,"pix_fmt":"yuv420p","display_aspect_ratio":"16:9","field_order":"progressive","avg_frame_rate":"25/1","color_range":"tv","color_primaries":"bt709","color_transfer":"bt709"}],"format":{"duration":"30"}}
    assert validate_sdr(sample,short=False)=={"color_space":"bt709"}
    sample["format"]["duration"]="8"
    assert validate_sdr(sample)=={"color_space":"bt709"}
    for value in (None,"","unknown","unspecified"):
        v=video(sample)
        for k in SDR_TAGS:v[k]=value
        v["field_order"]=value
        v["pix_fmt"]="yuv420p10le";v["avg_frame_rate"]="30000/1001"
        assert validate_sdr(sample)==SDR_TAGS
    for key,bad in (("color_space","bt470bg"),("color_primaries","bt2020"),("color_transfer","arib-std-b67"),("color_range","pc")):
        badsample=copy.deepcopy(sample);video(badsample)[key]=bad
        try:validate_sdr(badsample)
        except ValueError:pass
        else:raise AssertionError("explicit conflicting tag accepted: "+key)
    for height,rate,field,sar in ((480,"30000/1001","bb","8:9"),(576,"25/1","tt","16:15")):
        dvd={"streams":[dict(DVD_TAGS,codec_type="video",width=720,height=height,pix_fmt="yuv420p",field_order=field,avg_frame_rate=rate,sample_aspect_ratio=sar)],"format":{"duration":"30.063"}}
        del video(dvd)["color_range"]
        assert validate_pal(dvd,short=False)=={"color_range":"tv"}
        dvd["format"]["duration"]="8.1"
        assert validate_pal(dvd)=={"color_range":"tv"}
        video(dvd)["color_range"]="tv"
        assert validate_pal(dvd)=={}
        for key,bad in (("field_order","progressive"),("color_space","bt709"),("color_range","pc")):
            wrong=copy.deepcopy(dvd);video(wrong)[key]=bad
            try:validate_pal(wrong)
            except ValueError:pass
            else:raise AssertionError("DVD conflicting tag accepted: "+key)
    print("PASS R14 grouped plan, geometry, adapter binding, strict PTS and SDR/NTSC/PAL signal defaults (no GPU)")

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for k in ("candidate","pal","sdr","hlg","plate","ffmpeg","out","proof"):
        p.add_argument("--"+k,type=Path)
    p.add_argument("--dvd-only",action="store_true")
    p.add_argument("--self-test",action="store_true")
    p.add_argument("--check-sdr-asset",type=Path)
    p.add_argument("--check-dvd-asset",type=Path)
    a=p.parse_args()
    if a.self_test:self_test();return 0
    if a.check_sdr_asset or a.check_dvd_asset:
        if a.ffmpeg is None:p.error("--ffmpeg required")
        try:check_sdr_asset(a.check_dvd_asset or a.check_sdr_asset,a.ffmpeg,validate_pal if a.check_dvd_asset else validate_sdr);return 0
        except Exception as exc:print("[Asset selection] "+str(exc));return 1
    if any(getattr(a,k) is None for k in ("candidate","ffmpeg","out","proof")):p.error("missing runtime paths")
    exe,ffmpeg=(getattr(a,k).resolve(strict=True) for k in ("candidate","ffmpeg"))
    ffprobe=ffmpeg.with_name("ffprobe.exe").resolve(strict=True)
    proof=dict(line.split("=",1) for line in a.proof.read_text(encoding="ascii").splitlines() if "=" in line)
    if not re.fullmatch(r"[0-9a-f]{40}",proof.get("GitCommit","")) or rb.sha256(exe)!=proof.get("ExecutableSHA256","").lower():
        raise ValueError("candidate/CI proof mismatch")
    root=a.out.resolve()/("Results_RL_R14c_"+uuid.uuid4().hex[:12]);root.mkdir(parents=True,exist_ok=False)
    summary={"schema":1,"commit":proof["GitCommit"],"status":"FAIL","visual":"NOT_RUN","cases":[]}
    cancel=threading.Event()
    try:
        summary["hashes"]={k:rb.sha256(v) for k,v in {"exe":exe,"ffmpeg":ffmpeg,"ffprobe":ffprobe}.items()}
        lut=root/"r14_controlled.cube";write_lut(lut);summary["hashes"]["lut"]=rb.sha256(lut)
        selected=list(zip(ROUTES,(a.pal,a.hlg,a.sdr)))[:1] if a.dvd_only else list(zip(ROUTES,(a.pal,a.hlg,a.sdr)))
        for route,source in selected:
            row={"route":route,"status":"FAIL","visual":"NOT_RUN"};summary["cases"].append(row)
            is_pal=route==ROUTES[0];is_plate=route==ROUTES[1]
            if source is None or (is_plate and a.plate is None):
                row.update(status="NOT_RUN",reason="required source or Plate unavailable");continue
            case=root/route;case.mkdir()
            try:
                source=source.resolve(strict=True)
                row["source_sha256"]=rb.sha256(source)
                src=dvd_clip(source,case/"short.mkv",ffmpeg,ffprobe) if is_pal else make_clip(source,case/"short.mkv",ffmpeg,ffprobe)
                before=probe(src,ffprobe);v=video(before)
                if is_pal:
                    row["dvd_defaults"]=validate_pal(before)
                    if row["dvd_defaults"]:print("[DVD defaults] "+json.dumps(row["dvd_defaults"]),flush=True)
                elif is_plate:validate_source(before,"tv")
                else:
                    row["sdr_defaults"]=validate_sdr(before)
                    if row["sdr_defaults"]:print("[SDR defaults] "+json.dumps(row["sdr_defaults"],ensure_ascii=False),flush=True)
                sp=packets(src,ffprobe);want=next(t[1] for t in packet_timeline(before,sp) if t[0]=="video")
                if len(want)!=int(v["nb_read_frames"]) or any(y<=x for x,y in zip(want,want[1:])):raise ValueError("source PTS differs")
                row["fixture_sha256"]=rb.sha256(src)
                write(case/"source_probe.json",before);write(case/"source_packets.json",sp)
                isolated=case/"isolated & ( ) ^ % !";isolated.mkdir()
                inp=isolated/src.name;shutil.copy2(src,inp)
                argv=[rb.powershell_path(),"-NoProfile","-STA","-ExecutionPolicy","Bypass","-File",HERE/"Run_R14Adapter.ps1","-Exe",exe,"-Root",isolated,"-InputFile",inp,"-Ffmpeg",ffmpeg,"-ExpectRoute",route]
                if is_plate:
                    plate=a.plate.resolve(strict=True)
                    pp=json.loads(subprocess.run([str(ffprobe),"-v","error","-select_streams","v:0","-show_entries","stream=width,height","-of","json",str(plate)],capture_output=True,check=True,timeout=30).stdout)["streams"][0]
                    if (pp["width"],pp["height"])!=(1920,1080):raise ValueError("Plate dimensions")
                    row["plate_sha256"]=rb.sha256(plate);argv+=["-Plate",plate]
                if not is_pal:argv+=["-Lut",lut]
                print("Running:",route,flush=True);row["process"]=rb.run_process(argv,root,case/"runtime.log",850,cancel)
                outputs=list((isolated/"output").glob("*.mkv"))
                output=outputs[0] if len(outputs)==1 else None
                if output is not None:row.update(output=str(output),output_sha256=rb.sha256(output))
                log=(case/"runtime.log").read_text(encoding="utf-8",errors="replace")
                if "R12_CAPABILITY_NOT_RUN:" in log:
                    row.update(status="NOT_RUN",reason="real GPU capability unavailable");continue
                if is_plate:
                    row["raw_plate"]=trace(isolated,"raw_plate",want);row["raw_border"]=trace(isolated,"raw_border",want)
                if row["process"]["status"]!="PASS" or output is None:raise ValueError("actual production execution failed")
                marker=("[RL R13d]" if is_plate else "[RL R12]")+" actual prepared graph PASS: "+route
                if marker not in log:raise ValueError("actual graph marker absent")
                after=probe(output,ffprobe);dp=packets(output,ffprobe);write(case/"output_probe.json",after);write(case/"output_packets.json",dp)
                expected=copy.deepcopy(before);ev=video(expected)
                ev["width"],ev["height"]=canvas(v["width"],v["height"]) if is_pal or is_plate else canvas(1264,696)
                if is_pal:ev.update(DVD_TAGS)
                else:ev["sample_aspect_ratio"]="1:1"
                if not is_pal and not is_plate:ev.update(SDR_TAGS) # output tags must match effective input even when original tags were absent
                got=next(t for t in packet_timeline(after,dp) if t[0]=="video")
                if is_pal:
                    picture=picture_pts(log);row["clock"]=check_clock(got[1],picture,got[3])
                    if len(picture)!=2*len(want) or not r04_rate_matches(v,video(after)):raise ValueError("Bob cadence differs")
                    ev["nb_read_frames"]=str(len(picture))
                else:
                    row["clock"]=inspect_pts(got[1],want)
                    if not row["clock"]["exact_relative_pts"]:raise ValueError("source/encoded relative PTS differ")
                    if Fraction(video(after)["avg_frame_rate"])!=Fraction(v["avg_frame_rate"]):raise ValueError("cadence differs")
                row["media"]=verify(expected,after,hdr_to_sdr=is_plate)
                row["media"].update(verify_r03_packets(before,after,sp,dp,"r10-hevc-plate-field") if is_pal else verify_packets(before,after,sp,dp))
                if video(after).get("field_order")!="progressive":raise ValueError("output not progressive")
                for k in ("dup","drop"):
                    row[k+"_frames"]=max([int(x) for x in re.findall(r"(?:%s_frames=|\b%s=)\s*(\d+)"%(k,k),log)],default=None)
                    if row[k+"_frames"]!=0:raise ValueError("missing/nonzero "+k+" count")
                if is_plate and (row["raw_plate"]["status"]!="PASS" or row["raw_border"]["status"]!="PASS"):raise ValueError("raw Plate/border timeline differs")
                row["automatic"]="PASS"
                row["visual"]=review_output(route,output,opener=strict_open if os.name=="nt" else None,confirm=yes_no)
                row["status"]="PASS" if row["visual"]=="PASS" else "FAIL"
            except KeyboardInterrupt:cancel.set();row["reason"]="cancelled";break
            except Exception as exc:row["reason"]=repr(exc)
        states=[r["status"] for r in summary["cases"]]
        summary["status"]="PASS" if len(states)==len(selected) and all(s=="PASS" for s in states) else "PARTIAL" if "PASS" in states else "FAIL"
    except KeyboardInterrupt:cancel.set();summary["reason"]="cancelled"
    except Exception as exc:summary["reason"]=repr(exc)
    finally:
        summary["visual"]=visual_status(summary["cases"]);write(root/"summary.json",summary)
        archive=root.with_suffix(".zip")
        with zipfile.ZipFile(archive,"w",zipfile.ZIP_DEFLATED) as z:
            for f in root.rglob("*"):
                if f.is_file() and f.suffix in {".json",".log",".txt"}:z.write(f,f.relative_to(root))
        print(json.dumps(summary,ensure_ascii=False,indent=2));print("Return:",archive)
    return 0 if summary["status"]=="PASS" else 1
if __name__=="__main__":sys.exit(main())
