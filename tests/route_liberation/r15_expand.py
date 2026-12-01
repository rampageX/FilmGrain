"""R15a: real production graph and independent packet/visual acceptance."""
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
from runtime_smoke import probe, video, known_sar, packets, packet_timeline, verify_packets, sdr_grade_defaults
from r13_hdr_expand import strict_open, yes_no, write_lut
from r12_mixed_601 import canvas

HERE=Path(__file__).resolve().parent
ROUTES=("r15-hdr-mixed-preserve","r15-hdr-digital-preserve","r15-sdr-digital","r15-hdr-digital-sdr")
SDR={"color_range":"tv","color_space":"bt709","color_primaries":"bt709","color_transfer":"bt709"}

def write(path,obj):
    path.write_text(json.dumps(obj,indent=2,ensure_ascii=False),encoding="utf-8")

def signal(info,kind):
    v=video(info)
    if kind=="hdr":
        if v.get("color_transfer") not in ("smpte2084","arib-std-b67") or any(v.get(k)!=x for k,x in {"color_space":"bt2020nc","color_primaries":"bt2020","color_range":"tv"}.items()):
            raise ValueError("HDR Preserve group requires BT.2020 TV PQ or HLG")
    else:
        return sdr_grade_defaults(v)
    return ""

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

def validate(before,after,sp,dp,route,name):
    a,b=video(before),video(after)
    if (b["width"],b["height"])!=geometry(a,route==ROUTES[0]):
        raise ValueError("output geometry differs: expected "+str(geometry(a,route==ROUTES[0])))
    sar=1 if route==ROUTES[0] else known_sar(a) or 1
    if known_sar(b)!=sar:raise ValueError("output SAR differs")
    if b.get("codec_name")!="hevc" or b.get("pix_fmt") not in ("yuv420p10le","p010le"):
        raise ValueError("HEVC Main10 output required")
    if a.get("nb_read_frames")!=b.get("nb_read_frames") or not a.get("nb_read_frames"):
        raise ValueError("frame count differs")
    tags={k:a.get(k) for k in SDR} if route.endswith("-preserve") else SDR
    if any(b.get(k)!=x for k,x in tags.items()):raise ValueError("output signal differs: "+str(tags))
    if b.get("field_order")!="progressive":raise ValueError("output not progressive")
    for info,ps in ((before,sp),(after,dp)):
        t=next(t for t in packet_timeline(info,ps) if t[0]=="video")
        if len(t[1])!=int(video(info)["nb_read_frames"]) or any(y<=x for x,y in zip(t[1],t[1][1:])):
            raise ValueError("video packet count or monotonic PTS differs")
    if [s.get("codec_name") for s in before["streams"] if s["codec_type"]=="audio"]!=[s.get("codec_name") for s in after["streams"] if s["codec_type"]=="audio"]:
        raise ValueError("audio codec differs")
    if "_EXPNAT" not in name or ("_FG_DG55" in name)!=(route!=ROUTES[0]):
        raise ValueError("output name differs")
    return dict(verify_packets(before,after,sp,dp),geometry="PASS",signal="PASS",frames="PASS",codec="PASS")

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
    print("PASS R15 independent signal/geometry self-test")

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for k in ("candidate","ffmpeg","out","proof","hdr","sdr","check-asset"):
        p.add_argument("--"+k,type=Path)
    p.add_argument("--signal",choices=("hdr","sdr"))
    p.add_argument("--self-test",action="store_true")
    a=p.parse_args()
    if a.self_test:self_test();return 0
    if a.check_asset:
        try:
            ffprobe=a.ffmpeg.with_name("ffprobe.exe" if os.name=="nt" else "ffprobe")
            data=json.loads(subprocess.run([str(ffprobe),"-v","error","-show_streams","-show_format","-of","json",str(a.check_asset)],capture_output=True,check=True,timeout=30).stdout)
            print("[Signal]",signal(data,a.signal));return 0
        except Exception as exc:print("[Asset]",exc);return 1
    if any(getattr(a,k) is None for k in ("candidate","ffmpeg","out","proof")):p.error("missing runtime paths")
    exe,ffmpeg=(getattr(a,k).resolve(strict=True) for k in ("candidate","ffmpeg"))
    ffprobe=ffmpeg.with_name("ffprobe.exe").resolve(strict=True)
    proof=dict(line.split("=",1) for line in a.proof.read_text(encoding="ascii").splitlines() if "=" in line)
    if not re.fullmatch(r"[0-9a-f]{40}",proof.get("GitCommit","")) or rb.sha256(exe)!=proof.get("ExecutableSHA256","").lower():raise ValueError("candidate/CI proof mismatch")
    root=a.out.resolve()/("Results_RL_R15a_"+uuid.uuid4().hex[:12]);root.mkdir(parents=True,exist_ok=False)
    summary={"schema":1,"commit":proof["GitCommit"],"status":"FAIL","visual":"NOT_RUN","cases":[]}
    cancel=threading.Event()
    try:
        summary["hashes"]={k:rb.sha256(v) for k,v in {"exe":exe,"ffmpeg":ffmpeg,"ffprobe":ffprobe}.items()}
        lut=root/"r15_controlled.cube";write_lut(lut)
        summary["hashes"]["lut"]=rb.sha256(lut)
        for route,source in zip(ROUTES,(a.hdr,a.hdr,a.sdr,a.hdr)):
            row={"route":route,"status":"FAIL","visual":"NOT_RUN"};summary["cases"].append(row)
            if source is None:row.update(status="NOT_RUN",reason="source not available");continue
            if route==ROUTES[3] and a.sdr is not None and summary["cases"][-2]["status"]!="PASS":
                row.update(status="NOT_RUN",reason="dependent G05d representative did not pass");continue
            case=root/route;case.mkdir()
            output=None;src=None
            try:
                source=source.resolve(strict=True)
                row["source"]=str(source);row["source_sha256"]=rb.sha256(source)
                isolated=case/"isolated & ( ) ^ % !";isolated.mkdir()
                src=isolated/("input"+source.suffix);shutil.copy2(source,src)
                argv=[rb.powershell_path(),"-NoProfile","-STA","-ExecutionPolicy","Bypass","-File",HERE/"Run_R15Adapter.ps1","-Exe",exe,"-Root",isolated,"-InputFile",src,"-Ffmpeg",ffmpeg,"-ExpectRoute",route]
                if route==ROUTES[0]:argv+=["-Lut",lut]
                print("Running:",route,flush=True)
                row["process"]=rb.run_process(argv,root,case/"runtime.log",850,cancel)
                outputs=list((isolated/"output").glob("*.mkv"))
                if len(outputs)==1:
                    output=outputs[0];row.update(output=str(output),output_sha256=rb.sha256(output))
                log=(case/"runtime.log").read_text(encoding="utf-8",errors="replace")
                before=probe(src,ffprobe);sp=packets(src,ffprobe)
                write(case/"source_probe.json",before);write(case/"source_packets.json",sp)
                if output is not None:
                    after=probe(output,ffprobe);dp=packets(output,ffprobe)
                    write(case/"output_probe.json",after);write(case/"output_packets.json",dp)
                if "R12_CAPABILITY_NOT_RUN:" in log:row.update(status="NOT_RUN",reason="real GPU capability absent");continue
                if row["process"]["status"]!="PASS" or output is None:raise ValueError("actual production execution failed or target not admitted; inspect runtime.log")
                if "[RL R15] actual prepared graph PASS: "+route not in log:raise ValueError("actual graph marker absent")
                row["media"]=validate(before,after,sp,dp,route,output.name)
                for k in ("dup","drop"):
                    n=max([int(x) for x in re.findall(r"(?:%s_frames=|\b%s=)\s*(\d+)"%(k,k),log)],default=None)
                    row[k+"_frames"]=n
                    if n not in (None,0):raise ValueError("nonzero "+k+" count")
                row["automatic"]="PASS"
                row["visual"]=review_output(route,output,opener=strict_open if os.name=="nt" else None,confirm=yes_no)
                row["status"]="PASS" if row["visual"]=="PASS" else "FAIL"
            except KeyboardInterrupt:cancel.set();row["reason"]="cancelled";break
            except Exception as exc:
                row["reason"]=repr(exc)
                if src is not None and src.exists() and not (case/"source_probe.json").exists():
                    try:write(case/"source_probe.json",probe(src,ffprobe))
                    except Exception as e:row["source_probe_error"]=repr(e)
        states=[r["status"] for r in summary["cases"]]
        summary["status"]="PASS" if len(states)==4 and all(s=="PASS" for s in states) else "PARTIAL" if "PASS" in states else "FAIL"
    except KeyboardInterrupt:cancel.set();summary["reason"]="cancelled"
    except Exception as exc:summary["reason"]=repr(exc)
    finally:
        summary["visual"]=visual_status(summary["cases"]);write(root/"summary.json",summary)
        archive=root.with_suffix(".zip")
        with zipfile.ZipFile(archive,"w",zipfile.ZIP_DEFLATED) as z:
            for f in root.rglob("*"):
                if f.is_file() and f.suffix in (".json",".log",".txt"):z.write(f,f.relative_to(root))
        print(json.dumps(summary,ensure_ascii=False,indent=2));print("Return:",archive)
    return 0 if summary["status"]=="PASS" else 1
if __name__=="__main__":sys.exit(main())
