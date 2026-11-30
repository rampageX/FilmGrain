"""R11b actual fixed production border clocks; strict raw/media and per-output visual gate."""
import argparse
import copy
from fractions import Fraction
import json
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
from r04_digital_batch import clip
from runtime_smoke import probe, video, short_sample, known_sar, packets, packet_timeline, verify, verify_packets

HERE=Path(__file__).resolve().parent
ROUTES=("r11-hlg-overlay-plate","r11-hlg-expand-plate","r11-hlg-overlay-cpu")

def write(path,obj):
    path.write_text(json.dumps(obj,indent=2,ensure_ascii=False),encoding="utf-8")

def raw_pts(log):
    bases=re.findall(r"config in time_base:\s*(\d+/\d+)",log)
    if not bases or len(set(bases))!=1:raise ValueError("missing/changing showinfo time base")
    rows=re.findall(r"\bn:\s*(\d+)\s+pts:\s*(-?\d+)\s+pts_time:",log)
    if not rows or any(int(n)!=i for i,(n,_) in enumerate(rows)):raise ValueError("missing/nonconsecutive showinfo frames")
    base=Fraction(bases[0])
    return [int(p)*base for _,p in rows]

def inspect_pts(got,want):
    a=[p-got[0] for p in got];b=[p-want[0] for p in want]
    prefix=len(a)>=len(b) and a[:len(b)]==b
    tail=a[len(b):]
    return {"frames":len(a),"expected_frames":len(b),"first_pts":str(got[0]),"last_pts":str(got[-1]),
            "prefix_exact":prefix,"exact_relative_pts":a==b,
            "duplicate_pts":sum(x==y for x,y in zip(a,a[1:])),
            "backward_pts":sum(x>y for x,y in zip(a,a[1:])),
            "extra_tail_pts":[str(x) for x in tail[:32]],
            "extra_tail_count":len(tail),"repeat_last_tail":bool(tail) and prefix and all(x==b[-1] for x in tail)}

def self_test():
    log="config in time_base: 1/50, frame_rate: 50/1\n"+"".join("n: %d pts: %d pts_time:0\n"%(i,p) for i,p in enumerate([0,1,2,2,2]))
    want=[Fraction(0),Fraction(1,50),Fraction(2,50)]
    r=inspect_pts(raw_pts(log),want)
    assert r["prefix_exact"] and r["repeat_last_tail"] and r["duplicate_pts"]==2 and not r["exact_relative_pts"]
    assert inspect_pts(want,want)["exact_relative_pts"]
    assert not inspect_pts([want[0],want[2],want[1]],want)["exact_relative_pts"]
    assert len(ROUTES)==len(set(ROUTES))
    wrapper=(HERE/"Run_R11Adapter.ps1").read_text(encoding="utf-8-sig")
    match=re.search(r"\[ValidateSet\(([^)]*)\)\]\[string\]\$ExpectRoute",wrapper)
    assert match and set(re.findall(r"'([^']+)'",match.group(1)))==set(ROUTES)|{"r11-hlg-overlay-control"}
    print("PASS R11 raw PTS oracle and independent route plan (no GPU)")

def trace(root,name,want):
    status=root/(name+".status.txt")
    log=root/(name+".log")
    if not log.is_file():return {"status":"NOT_RUN"}
    result={"process":status.read_text(encoding="utf-8",errors="replace") if status.is_file() else "INCOMPLETE"}
    try:result.update(inspect_pts(raw_pts(log.read_text(encoding="utf-8",errors="replace")),want))
    except Exception as exc:result["parse_error"]=repr(exc)
    result["status"]="PASS" if result["process"]=="PASS" and result.get("exact_relative_pts") else "FAIL"
    return result

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for k in ("candidate","hlg","plate","ffmpeg","out","proof"):p.add_argument("--"+k,type=Path)
    p.add_argument("--self-test",action="store_true")
    a=p.parse_args()
    if a.self_test:self_test();return 0
    if any(getattr(a,k) is None for k in ("candidate","hlg","plate","ffmpeg","out","proof")):p.error("all runtime paths required")
    exe,source,plate,ffmpeg=(getattr(a,k).resolve(strict=True) for k in ("candidate","hlg","plate","ffmpeg"))
    proof=dict(line.split("=",1) for line in a.proof.read_text(encoding="ascii").splitlines() if "=" in line)
    expected=proof.get("ExecutableSHA256","").lower()
    if not re.fullmatch(r"[0-9a-f]{40}",proof.get("GitCommit","")) or not re.fullmatch(r"[0-9a-f]{64}",expected) or rb.sha256(exe)!=expected:
        raise ValueError("R11b CI proof or executable SHA256 mismatch")
    ffprobe=ffmpeg.with_name("ffprobe.exe").resolve(strict=True)
    root=a.out.resolve()/("Results_RL_R11b_"+uuid.uuid4().hex[:12]);root.mkdir(parents=True,exist_ok=False)
    summary={"schema":1,"production":"CANDIDATE","commit":proof["GitCommit"],"visual":"NOT_RUN","status":"FAIL","cases":[]}
    cancel=threading.Event()
    try:
        summary["hashes"]={k:rb.sha256(v) for k,v in {"exe":exe,"ffmpeg":ffmpeg,"ffprobe":ffprobe,"plate":plate,"original_source":source}.items()}
        summary["paths"]={k:str(v) for k,v in {"exe":exe,"ffmpeg":ffmpeg,"ffprobe":ffprobe,"plate":plate,"original_source":source}.items()}
        head=json.loads(subprocess.run([str(ffprobe),"-v","error","-show_format","-of","json",str(source)],capture_output=True,check=True,timeout=30).stdout)
        if float(head["format"]["duration"])>10:
            target=root/"fixture.mkv";clip(source,target,ffmpeg);source=target
        before=probe(source,ffprobe);v=video(before)
        if not short_sample(before,True) or (v["width"],v["height"])!=(1920,1080) or known_sar(v)!=1 or v.get("pix_fmt") not in {"yuv420p10le","p010le"} or Fraction(v["avg_frame_rate"])!=50 or any(v.get(k)!=x for k,x in {"color_range":"tv","color_space":"bt2020nc","color_primaries":"bt2020","color_transfer":"arib-std-b67"}.items()):
            raise ValueError("expected short 1080p50 HLG BT.2020 TV SAR1:1 fixture")
        pp=json.loads(subprocess.run([str(ffprobe),"-v","error","-select_streams","v:0","-show_entries","stream=width,height","-of","json",str(plate)],capture_output=True,check=True,timeout=30).stdout)["streams"][0]
        if (pp["width"],pp["height"])!=(1920,1080):raise ValueError("Plate dimensions")
        src_packets=packets(source,ffprobe)
        want=next(t[1] for t in packet_timeline(before,src_packets) if t[0]=="video")
        if len(want)!=int(v["nb_read_frames"]) or any(y<=x for x,y in zip(want,want[1:])):raise ValueError("fixture must have one strictly increasing PTS per frame")
        summary["hashes"]["fixture"]=rb.sha256(source)
        write(root/"source_probe.json",before);write(root/"source_packets.json",src_packets)
        for route in ROUTES:
            print("Running:",route,flush=True)
            case=root/route;case.mkdir()
            isolated=case/"isolated & ( ) ^ % !";isolated.mkdir()
            inp=isolated/source.name;shutil.copy2(source,inp)
            row={"route":route,"status":"FAIL","visual":"NOT_RUN"}
            summary["cases"].append(row)
            try:
                argv=[rb.powershell_path(),"-NoProfile","-STA","-ExecutionPolicy","Bypass","-File",HERE/"Run_R11Adapter.ps1","-Exe",exe,"-Root",isolated,"-InputFile",inp,"-Ffmpeg",ffmpeg,"-ExpectRoute",route]
                if route!="r11-hlg-overlay-control":argv+=["-Plate",plate]
                # Only the isolated test subprocess receives the existing S4 disable switch.
                # Restore it before the next group. No saved user/production config changes.
                keys=("FGS_S4_GPU_BORDER","FGS_S4_GPU_FFMPEG","FGS_RL_R07_HWD_PRODUCTION","FGS_RL_R07_HWD_DIAGNOSTIC")
                saved={k:os.environ.get(k) for k in keys}
                try:
                    for k in keys:os.environ.pop(k,None)
                    os.environ["FGS_S4_GPU_BORDER"]="0" if route.endswith("-cpu") else "1"
                    row["process"]=rb.run_process(argv,root,case/"runtime.log",850,cancel)
                finally:
                    for k,x in saved.items():
                        if x is None:os.environ.pop(k,None)
                        else:os.environ[k]=x
                files=list((isolated/"output").glob("*.mkv"))
                if len(files)==1:
                    output=files[0]
                    row["output"]=str(output);row["output_sha256"]=rb.sha256(output)
                else:output=None
                row["raw_plate"]=trace(isolated,"raw_plate",want)
                row["raw_border"]=trace(isolated,"raw_border",want)
                if row["process"]["status"]!="PASS":
                    row["reason"]="production execution or capability check failed"
                    continue
                if output is None:raise ValueError("no unique production output")
                after=probe(output,ffprobe);dst_packets=packets(output,ffprobe)
                write(case/"output_probe.json",after);write(case/"output_packets.json",dst_packets)
                # Built-in Classic aperture 1680x748, natural 138/190 pixel rails
                # at 1920x1080. Only expected geometry differs; preserve source media/time oracle.
                expected=copy.deepcopy(before)
                if "-expand-" in route:
                    video(expected)["width"]=2196;video(expected)["height"]=1460
                row["media"]=verify(expected,after)
                row["media"].update(verify_packets(before,after,src_packets,dst_packets))
                log=(case/"runtime.log").read_text(encoding="utf-8",errors="replace")
                row["dup_frames"]=max([int(x) for x in re.findall(r"(?:dup_frames=|\bdup=)\s*(\d+)",log)],default=None)
                row["drop_frames"]=max([int(x) for x in re.findall(r"(?:drop_frames=|\bdrop=)\s*(\d+)",log)],default=None)
                automatic=row["raw_border"]["status"]=="PASS" and row["raw_plate"]["status"]=="PASS" and row["dup_frames"]==0 and row["drop_frames"]==0
                row["automatic"]="PASS" if automatic else "FAIL"
                if automatic:row["visual"]=review_output(route,output)
                row["status"]="PASS" if automatic and row["visual"]=="PASS" else "FAIL"
            except KeyboardInterrupt:
                cancel.set();row["reason"]="cancelled";break
            except Exception as exc:row["reason"]=repr(exc)
        summary["visual"]=visual_status(summary["cases"])
        summary["status"]="PASS" if len(summary["cases"])==len(ROUTES) and all(r["status"]=="PASS" for r in summary["cases"]) else "FAIL"
    except KeyboardInterrupt:summary["reason"]="cancelled"
    except Exception as exc:summary["reason"]=repr(exc)
    finally:
        write(root/"summary.json",summary)
        archive=root.with_suffix(".zip")
        with zipfile.ZipFile(archive,"w",zipfile.ZIP_DEFLATED) as z:
            for f in root.rglob("*"):
                if f.is_file() and (f.suffix in {".log",".json",".txt"} and "Utils" not in f.parts):
                    z.write(f,f.relative_to(root))
        print(json.dumps(summary,ensure_ascii=False,indent=2));print("Return:",archive)
    return 0 if summary["status"]=="PASS" else 1

if __name__=="__main__":sys.exit(main())
