"""R14c grouped production GPU acceptance. No repeated R13f or R12 encodes."""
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
from runtime_smoke import probe, video, known_sar, packets, packet_timeline, verify, verify_packets, verify_r03_packets, r04_rate_matches
from r10_plate_eof import make_clip
from r11b_border_accept import trace, inspect_pts
from r13_hdr_expand import validate_source, yes_no, strict_open, picture_pts, check_clock, write_lut
from r12_mixed_601 import canvas
HERE=Path(__file__).resolve().parent
ROUTES=("r14-pal-bob","r14-hlg-plate-cpu","r14-gpu-expand")

def write(path,obj):
    path.write_text(json.dumps(obj,indent=2,ensure_ascii=False),encoding="utf-8")

def validate_pal(info):
    v=video(info)
    tags={"color_range":"tv","color_space":"bt470bg","color_primaries":"bt470m","color_transfer":"bt470m"}
    if not 0<float(info["format"]["duration"])<=12 or v["width"] not in (704,720) or v["height"]!=576 or Fraction(v["avg_frame_rate"])!=25 or v.get("field_order") not in {"tt","tb","bt","bb"} or any(v.get(k)!=x for k,x in tags.items()):
        raise ValueError("PAL source is not actual 576i25 BT.470BG/BT.470M TV")

def validate_sdr(info):
    v=video(info)
    tags={"color_range":"tv","color_space":"bt709","color_primaries":"bt709","color_transfer":"bt709"}
    if not 0<float(info["format"]["duration"])<=12 or (v["width"],v["height"])!=(1920,1080) or known_sar(v)!=1 or v.get("pix_fmt")!="yuv420p" or Fraction(v["avg_frame_rate"])!=25 or v.get("field_order") not in {"progressive","unknown",None} or any(v.get(k)!=x for k,x in tags.items()):
        raise ValueError("expected short 1080p25 8-bit BT.709 TV source")

def self_test():
    wrapper=(HERE/"Run_R14Adapter.ps1").read_text(encoding="utf-8-sig")
    assert "[ValidateSet("+",".join("'"+x+"'" for x in ROUTES)+")]" in wrapper
    assert "$Ffmpeg,$Plate,$Lut,$ExpectRoute" in wrapper
    assert canvas(720,576)==(824,720) and canvas(1264,696)==(1444,944) and canvas(1920,1080)==(2196,1460)
    p=[Fraction(0),Fraction(1,50),Fraction(2,50)]
    assert inspect_pts(p,p)["exact_relative_pts"] and not inspect_pts(p+[p[-1]],p)["exact_relative_pts"]
    print("PASS R14 grouped plan, geometry, adapter binding and strict PTS oracle (no GPU)")

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for k in ("candidate","pal","sdr","hlg","plate","ffmpeg","out","proof"):
        p.add_argument("--"+k,type=Path)
    p.add_argument("--self-test",action="store_true")
    a=p.parse_args()
    if a.self_test:self_test();return 0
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
        for route,source in zip(ROUTES,(a.pal,a.hlg,a.sdr)):
            row={"route":route,"status":"FAIL","visual":"NOT_RUN"};summary["cases"].append(row)
            is_pal=route==ROUTES[0];is_plate=route==ROUTES[1]
            if source is None or (is_plate and a.plate is None):
                row.update(status="NOT_RUN",reason="required source or Plate unavailable");continue
            case=root/route;case.mkdir()
            try:
                source=source.resolve(strict=True)
                row["source_sha256"]=rb.sha256(source)
                src=make_clip(source,case/"short.mkv",ffmpeg,ffprobe)
                before=probe(src,ffprobe);v=video(before)
                if is_pal:validate_pal(before)
                elif is_plate:validate_source(before,"tv")
                else:validate_sdr(before)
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
                if not is_pal:ev["sample_aspect_ratio"]="1:1"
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
        summary["status"]="PASS" if len(states)==len(ROUTES) and all(s=="PASS" for s in states) else "PARTIAL" if "PASS" in states else "FAIL"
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
