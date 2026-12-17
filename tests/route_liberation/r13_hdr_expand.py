"""R13b HDR Preserve PC and HDR to SDR Expand acceptance."""
import argparse
import copy
from fractions import Fraction
import json
import os
from pathlib import Path
import re
import shutil
import sys
import subprocess
import threading
import uuid
import zipfile
import route_benchmark as rb
from runtime_batch import review_output, visual_status
from runtime_smoke import probe, video, known_sar, packets, packet_timeline, verify, verify_r03_packets, r04_rate_matches, verify_packets
from r10_plate_eof import derive, make_clip
from r11b_border_accept import raw_pts

HERE=Path(__file__).resolve().parent
ROUTES=("r13-hlg-pc-preserve","r13-hlg-tv-sdr")
MIXED=("r13-hlg-mixed-sdr",)

def write_lut(path):
    rows=['TITLE "R13c controlled color LUT"',"LUT_3D_SIZE 2"]
    for b in (0,1):
        for g in (0,1):
            for r in (0,1):
                rows.append("%.6f %.6f %.6f"%(0.04+0.92*r,0.02+0.94*g,0.03+0.90*b))
    path.write_text("\n".join(rows)+"\n",encoding="ascii")

def fixture_cmd(source,target,ffmpeg):
    vf="zscale=matrixin=2020_ncl:matrix=2020_ncl:primariesin=2020:primaries=2020:transferin=arib-std-b67:transfer=arib-std-b67:rangein=limited:range=full:dither=none,format=yuv420p10le,setsar=1"
    return [str(ffmpeg),"-hide_banner","-nostdin","-n","-copyts","-i",str(source),"-map","0:v:0","-map","0:a?","-vf",vf,
            "-c:v","ffv1","-level","3","-pix_fmt","yuv420p10le","-fps_mode:v","passthrough",
            "-color_range","pc","-colorspace","bt2020nc","-color_primaries","bt2020","-color_trc","arib-std-b67","-c:a","copy",str(target)]

def validate_source(info,range_code):
    v=video(info)
    tags={"color_range":range_code,"color_space":"bt2020nc","color_primaries":"bt2020","color_transfer":"arib-std-b67"}
    if not 0<float(info["format"]["duration"])<=12 or (v["width"],v["height"])!=(1920,1080) or known_sar(v) not in (None,1) or v.get("pix_fmt") not in {"yuv420p10le","p010le"} or Fraction(v["avg_frame_rate"])!=50 or v.get("field_order") not in {"progressive","unknown",None} or any(v.get(k)!=x for k,x in tags.items()):
        raise ValueError("expected short 1080p50 progressive HLG BT.2020 "+range_code+" square-pixel fixture")

def fixture(source,target,ffmpeg,ffprobe):
    with target.with_suffix(".log").open("wb") as log:
        subprocess.run(fixture_cmd(source,target,ffmpeg),stdout=log,stderr=subprocess.STDOUT,check=True,timeout=240,shell=False)
    before,after=probe(source,ffprobe),probe(target,ffprobe)
    validate_source(after,"pc")
    verify_packets(before,after,packets(source,ffprobe),packets(target,ffprobe))
    return target

def strict_open(path):
    try:os.startfile(path)
    except OSError as exc:raise RuntimeError("Player launch failed: "+str(exc)) from exc

def write(path,obj):
    path.write_text(json.dumps(obj,indent=2,ensure_ascii=False),encoding="utf-8")

def picture_pts(log):
    lines=[x for x in log.splitlines() if "showinfo@r12in" in x and ("config in time_base:" in x or re.search(r"\bn:\s*\d+\s+pts:",x))]
    return raw_pts("\n".join(lines))

def check_clock(got,want,base):
    if len(got)!=len(want) or not got or any(b<=a for a,b in zip(got,got[1:])) or any(b<=a for a,b in zip(want,want[1:])):
        raise ValueError("processed/encoded frame count or increasing PTS differs")
    error=max(abs((x-got[0])-(y-want[0])) for x,y in zip(got,want))
    if error>max(Fraction(2,1000),base+Fraction(1,1000000)):
        raise ValueError("encoded picture PTS differs: "+str(error))
    return {"picture_frames":len(want),"encoded_frames":len(got),"max_relative_pts_error":str(error)}

def yes_no(prompt):
    if os.name!="nt":
        return input(prompt)
    import ctypes
    # The established review_output opens each actual file first.
    # Default No; a closed dialog or unconfirmed output cannot become PASS.
    result=ctypes.windll.user32.MessageBoxW(0,prompt+"\n\nYes = picture, color and motion correct. No = fail.","FGS R13b visual check",0x00000004|0x00000100|0x00010000)
    return "y" if result==6 else "n"

def self_test():
    log="[showinfo@r12in @ 0x1] config in time_base: 1/50, frame_rate: 50/1\n"
    log+="\n".join("[showinfo@r12in @ 0x1] n: %d pts: %d pts_time:0"%(i,p) for i,p in enumerate((8,9,10)))
    want=picture_pts(log)
    assert want==[Fraction(8,50),Fraction(9,50),Fraction(10,50)]
    assert check_clock([Fraction(0),Fraction(1,50),Fraction(2,50)],want,Fraction(1,1000))["encoded_frames"]==3
    for bad in ([want[0],want[1],want[1]],want[:-1],[want[0],want[1],want[2]+Fraction(1,50)]):
        try:check_clock(bad,want,Fraction(1,1000))
        except ValueError:pass
        else:raise AssertionError("bad processed clock accepted")
    wrapper=(HERE/"Run_R13Adapter.ps1").read_text(encoding="utf-8-sig")
    match=re.search(r"\[ValidateSet\(([^)]*)\)\]\[string\]\$ExpectRoute",wrapper)
    assert match and tuple(re.findall(r"'([^']+)'",match.group(1)))==ROUTES+MIXED
    cmd=fixture_cmd("in","out","ffmpeg")
    assert "rangein=limited:range=full" in cmd[cmd.index("-vf")+1] and cmd[cmd.index("-color_range")+1]=="pc" and cmd[cmd.index("-c:a")+1]=="copy"
    print("PASS R13b actual range conversion plan and route binding (no GPU)")

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for k in ("candidate","hlg","ffmpeg","out","proof"):
        p.add_argument("--"+k,type=Path)
    p.add_argument("--self-test",action="store_true")
    p.add_argument("--mixed-only",action="store_true")
    a=p.parse_args()
    if a.self_test:self_test();return 0
    if any(getattr(a,k) is None for k in ("candidate","hlg","ffmpeg","out","proof")):p.error("missing runtime paths")
    exe,source,ffmpeg=(getattr(a,k).resolve(strict=True) for k in ("candidate","hlg","ffmpeg"))
    ffprobe=ffmpeg.with_name("ffprobe.exe").resolve(strict=True)
    proof=dict(line.split("=",1) for line in a.proof.read_text(encoding="ascii").splitlines() if "=" in line)
    if not re.fullmatch(r"[0-9a-f]{40}",proof.get("GitCommit","")) or rb.sha256(exe)!=proof.get("ExecutableSHA256","").lower():
        raise ValueError("candidate/CI proof mismatch")
    routes=MIXED if a.mixed_only else ROUTES
    root=a.out.resolve()/(("Results_RL_R13c_" if a.mixed_only else "Results_RL_R13b_")+uuid.uuid4().hex[:12]);root.mkdir(parents=True,exist_ok=False)
    summary={"schema":1,"commit":proof["GitCommit"],"status":"FAIL","visual":"NOT_RUN","cases":[]}
    cancel=threading.Event()
    try:
        summary["hashes"]={k:rb.sha256(v) for k,v in {"exe":exe,"ffmpeg":ffmpeg,"ffprobe":ffprobe,"source":source}.items()}
        source=make_clip(source,root/"hlg.mkv",ffmpeg,ffprobe)
        validate_source(probe(source,ffprobe),"tv")
        summary["hashes"]["short_source"]=rb.sha256(source)
        lut=root/"mixed.cube"
        if a.mixed_only:
            write_lut(lut);summary["hashes"]["lut"]=rb.sha256(lut)
        for route in routes:
            preserve=route.endswith("-preserve")
            mixed=route in MIXED
            row={"route":route,"status":"FAIL","visual":"NOT_RUN"}
            summary["cases"].append(row)
            case=root/route;case.mkdir()
            try:
                src=fixture(source,root/"hlg_pc.mkv",ffmpeg,ffprobe) if preserve else source
                row["fixture_sha256"]=rb.sha256(src)
                before=probe(src,ffprobe);sp=packets(src,ffprobe)
                write(case/"source_probe.json",before);write(case/"source_packets.json",sp)
                isolated=case/"isolated & ( ) ^ % !";isolated.mkdir()
                inp=isolated/src.name;shutil.copy2(src,inp)
                argv=[rb.powershell_path(),"-NoProfile","-STA","-ExecutionPolicy","Bypass","-File",HERE/"Run_R13Adapter.ps1","-Exe",exe,"-Root",isolated,"-InputFile",inp,"-Ffmpeg",ffmpeg,"-ExpectRoute",route]
                if mixed:argv+=["-Lut",lut]
                print("Running:",route,flush=True)
                row["process"]=rb.run_process(argv,root,case/"runtime.log",850,cancel)
                log=(case/"runtime.log").read_text(encoding="utf-8",errors="replace")
                if "R12_CAPABILITY_NOT_RUN:" in log:
                    row.update(status="NOT_RUN",reason="explicit production hardware or tool capability unavailable")
                    continue
                files=list((isolated/"output").glob("*.mkv"))
                if len(files)==1:
                    output=files[0];row["output"]=str(output);row["output_sha256"]=rb.sha256(output)
                else:output=None
                if row["process"]["status"]!="PASS" or output is None:raise ValueError("production execution failed; inspect runtime.log")
                if "[RL R12] actual prepared graph PASS: "+route not in log:raise ValueError("actual prepared production graph marker missing")
                after=probe(output,ffprobe);dp=packets(output,ffprobe)
                write(case/"output_probe.json",after);write(case/"output_packets.json",dp)
                got=next(t for t in packet_timeline(after,dp) if t[0]=="video")
                want=picture_pts(log)
                row["clock"]=check_clock(got[1],want,got[3])
                n=int(video(before)["nb_read_frames"])
                if len(want)!=n or Fraction(video(before)["avg_frame_rate"])!=Fraction(video(after)["avg_frame_rate"]):
                    raise ValueError("HDR Expand cadence differs")
                expected=copy.deepcopy(before)
                ev=video(expected);ev.update(width=1444 if mixed else 2196,height=944 if mixed else 1460,sample_aspect_ratio="1:1")
                row["media"]=verify(expected,after,hdr_to_sdr=not preserve)
                row["media"].update(verify_packets(before,after,sp,dp))
                if video(after).get("field_order")!="progressive":raise ValueError("output is not progressive")
                for k in ("dup","drop"):
                    values=[int(x) for x in re.findall(r"(?:%s_frames=|\b%s=)\s*(\d+)"%(k,k),log)]
                    row[k+"_frames"]=max(values,default=None)
                    if row[k+"_frames"]!=0:raise ValueError("missing/nonzero "+k+" count")
                row["automatic"]="PASS"
                row["visual"]=review_output(route,output,opener=strict_open if os.name=="nt" else None,confirm=yes_no)
                row["status"]="PASS" if row["visual"]=="PASS" else "FAIL"
            except KeyboardInterrupt:
                cancel.set();row["reason"]="cancelled";break
            except Exception as exc:row["reason"]=repr(exc)
        summary["visual"]=visual_status(summary["cases"])
        states=[r["status"] for r in summary["cases"]]
        summary["status"]="PASS" if states and all(x=="PASS" for x in states) else "PARTIAL" if states and "FAIL" not in states and "PASS" in states else "FAIL"
    except KeyboardInterrupt:summary["reason"]="cancelled"
    except Exception as exc:summary["reason"]=repr(exc)
    finally:
        write(root/"summary.json",summary)
        archive=root.with_suffix(".zip")
        with zipfile.ZipFile(archive,"w",zipfile.ZIP_DEFLATED) as z:
            # Do not traverse SVP junctions, real dependencies or media.
            for f in root.glob("*"):
                if f.is_file() and f.suffix in {".json",".log",".txt"}:z.write(f,f.name)
            for route in routes:
                case=root/route
                if case.is_dir():
                    for f in case.glob("*"):
                        if f.is_file() and f.suffix in {".json",".log",".txt"}:z.write(f,f.relative_to(root))
        print(json.dumps(summary,ensure_ascii=False,indent=2));print("Return:",archive)
    return 0 if summary["status"] in {"PASS","PARTIAL"} else 1

if __name__=="__main__":sys.exit(main())
