"""R13f repaired HDR-to-SDR Plate dynamic Expand; sequential TV/PC raw and actual encode gates."""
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
from runtime_smoke import probe, video, packets, packet_timeline, verify, verify_packets
from r10_plate_eof import make_clip
from r11b_border_accept import trace, inspect_pts
from r13_hdr_expand import validate_source, fixture, yes_no, strict_open
HERE=Path(__file__).resolve().parent
ROUTES=("r13-hlg-plate-sdr","r13-hlg-plate-pc-sdr")

def write(path,obj):
    path.write_text(json.dumps(obj,indent=2,ensure_ascii=False),encoding="utf-8")

def self_test():
    wrapper=(HERE/"Run_R13fAdapter.ps1").read_text(encoding="utf-8-sig")
    assert "[ValidateSet("+",".join("'"+x+"'" for x in ROUTES)+")]" in wrapper and "$Ffmpeg,$Plate,'',$ExpectRoute" in wrapper
    p=[Fraction(0),Fraction(1,50),Fraction(2,50)]
    assert inspect_pts(p,p)["exact_relative_pts"] and not inspect_pts(p+[p[-1]],p)["exact_relative_pts"]
    print("PASS R13f route binding and strict uncapped PTS oracle (no GPU)")

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for k in ("candidate","hlg","plate","ffmpeg","out","proof"):p.add_argument("--"+k,type=Path)
    p.add_argument("--self-test",action="store_true")
    a=p.parse_args()
    if a.self_test:self_test();return 0
    if any(getattr(a,k) is None for k in ("candidate","hlg","plate","ffmpeg","out","proof")):p.error("missing runtime paths")
    exe,source,plate,ffmpeg=(getattr(a,k).resolve(strict=True) for k in ("candidate","hlg","plate","ffmpeg"))
    ffprobe=ffmpeg.with_name("ffprobe.exe").resolve(strict=True)
    proof=dict(line.split("=",1) for line in a.proof.read_text(encoding="ascii").splitlines() if "=" in line)
    if not re.fullmatch(r"[0-9a-f]{40}",proof.get("GitCommit","")) or rb.sha256(exe)!=proof.get("ExecutableSHA256","").lower():raise ValueError("candidate/CI proof mismatch")
    root=a.out.resolve()/("Results_RL_R13f_"+uuid.uuid4().hex[:12]);root.mkdir(parents=True,exist_ok=False)
    summary={"schema":1,"commit":proof["GitCommit"],"status":"FAIL","visual":"NOT_RUN","cases":[]}
    cancel=threading.Event()
    try:
        summary["hashes"]={k:rb.sha256(v) for k,v in {"exe":exe,"ffmpeg":ffmpeg,"ffprobe":ffprobe,"source":source,"plate":plate}.items()}
        src=make_clip(source,root/"hlg.mkv",ffmpeg,ffprobe)
        before=probe(src,ffprobe);validate_source(before,"tv")
        pp=json.loads(subprocess.run([str(ffprobe),"-v","error","-select_streams","v:0","-show_entries","stream=width,height","-of","json",str(plate)],capture_output=True,check=True,timeout=30).stdout)["streams"][0]
        if (pp["width"],pp["height"])!=(1920,1080):raise ValueError("Plate dimensions")
        tv=src
        summary["hashes"]["short_source"]=rb.sha256(tv)
        for route in ROUTES:
            row={"route":route,"status":"FAIL","visual":"NOT_RUN"}
            summary["cases"].append(row)
            if len(summary["cases"])>1 and summary["cases"][0]["status"]!="PASS":
                row.update(status="NOT_RUN",reason="first dynamic Plate route failed");continue
            try:
                src=fixture(tv,root/"hlg_pc.mkv",ffmpeg,ffprobe) if "-pc-" in route else tv
                before=probe(src,ffprobe);validate_source(before,"pc" if "-pc-" in route else "tv")
                sp=packets(src,ffprobe);want=next(t[1] for t in packet_timeline(before,sp) if t[0]=="video")
                if len(want)!=int(video(before)["nb_read_frames"]) or any(y<=x for x,y in zip(want,want[1:])):raise ValueError("source PTS differs")
                row["fixture_sha256"]=rb.sha256(src)
                case=root/route;case.mkdir();write(case/"source_probe.json",before);write(case/"source_packets.json",sp)
                isolated=case/"isolated & ( ) ^ % !";isolated.mkdir();inp=isolated/src.name;shutil.copy2(src,inp)
                argv=[rb.powershell_path(),"-NoProfile","-STA","-ExecutionPolicy","Bypass","-File",HERE/"Run_R13fAdapter.ps1","-Exe",exe,"-Root",isolated,"-InputFile",inp,"-Ffmpeg",ffmpeg,"-Plate",plate,"-ExpectRoute",route]
                print("Running:",route,flush=True);row["process"]=rb.run_process(argv,root,case/"runtime.log",850,cancel)
                files=list((isolated/"output").glob("*.mkv"))
                output=files[0] if len(files)==1 else None
                if output is not None:row.update(output=str(output),output_sha256=rb.sha256(output))
                row["raw_plate"]=trace(isolated,"raw_plate",want);row["raw_border"]=trace(isolated,"raw_border",want)
                if row["process"]["status"]!="PASS" or output is None:raise ValueError("actual production execution failed")
                log=(case/"runtime.log").read_text(encoding="utf-8",errors="replace")
                if "[RL R13d] actual prepared graph PASS:" not in log:raise ValueError("actual graph marker absent")
                after=probe(output,ffprobe);dp=packets(output,ffprobe);write(case/"output_probe.json",after);write(case/"output_packets.json",dp)
                expected=copy.deepcopy(before);video(expected).update(width=2196,height=1460,sample_aspect_ratio="1:1")
                row["media"]=verify(expected,after,hdr_to_sdr=True);row["media"].update(verify_packets(before,after,sp,dp))
                if video(after).get("field_order")!="progressive":raise ValueError("output not progressive")
                for k in ("dup","drop"):
                    row[k+"_frames"]=max([int(x) for x in re.findall(r"(?:%s_frames=|\b%s=)\s*(\d+)"%(k,k),log)],default=None)
                automatic=row["raw_plate"]["status"]=="PASS" and row["raw_border"]["status"]=="PASS" and row["dup_frames"]==row["drop_frames"]==0
                row["automatic"]="PASS" if automatic else "FAIL"
                if automatic:row["visual"]=review_output(route,output,opener=strict_open if os.name=="nt" else None,confirm=yes_no)
                row["status"]="PASS" if automatic and row["visual"]=="PASS" else "FAIL"
            except KeyboardInterrupt:
                cancel.set();row["reason"]="cancelled";break
            except Exception as exc:row["reason"]=repr(exc)
        summary["status"]="PASS" if len(summary["cases"])==len(ROUTES) and all(r["status"]=="PASS" for r in summary["cases"]) else "FAIL"
    except KeyboardInterrupt:cancel.set();summary["reason"]="cancelled"
    except Exception as exc:summary["reason"]=repr(exc)
    finally:
        summary["visual"]=visual_status(summary["cases"]);write(root/"summary.json",summary)
        archive=root.with_suffix(".zip")
        with zipfile.ZipFile(archive,"w",zipfile.ZIP_DEFLATED) as z:
            for f in root.glob("*"):
                if f.is_file() and f.suffix in {".json",".log",".txt"}:z.write(f,f.name)
            for route in ROUTES:
                for d in (root/route,root/route/"isolated & ( ) ^ % !"):
                    for f in d.glob("*"):
                        if f.is_file() and f.suffix in {".json",".log",".txt"}:z.write(f,f.relative_to(root))
        print(json.dumps(summary,ensure_ascii=False,indent=2));print("Return:",archive)
    return 0 if summary["status"]=="PASS" else 1
if __name__=="__main__":sys.exit(main())
