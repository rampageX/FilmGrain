"""R12b no-grain temporal Expand: one real source, processed-picture clock, visual gates."""
import argparse
import copy
from fractions import Fraction
import json
import os
from pathlib import Path
import re
import shutil
import sys
import threading
import uuid
import zipfile
import route_benchmark as rb
from runtime_batch import review_output, visual_status
from runtime_smoke import probe, video, known_sar, packets, packet_timeline, verify, verify_r03_packets, r04_rate_matches
from r10_plate_eof import derive, make_clip
from r11b_border_accept import raw_pts

HERE=Path(__file__).resolve().parent
ROUTES=("r12-bob-cuda","r12-bob-vulkan","r12-bob-w3fdif","r12-svp","r12-ai")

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
    result=ctypes.windll.user32.MessageBoxW(0,prompt+"\n\nYes = picture, color and motion correct. No = fail.","FGS R12b visual check",0x00000004|0x00000100|0x00010000)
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
    wrapper=(HERE/"Run_R12Adapter.ps1").read_text(encoding="utf-8-sig")
    match=re.search(r"\[ValidateSet\(([^)]*)\)\]\[string\]\$ExpectRoute",wrapper)
    assert match and tuple(re.findall(r"'([^']+)'",match.group(1)))==ROUTES
    print("PASS R12 actual processed-picture PTS oracle and route plan (no GPU)")

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for k in ("candidate","sdr","ffmpeg","out","proof","svp-root","nvenc-directory"):
        p.add_argument("--"+k,type=Path)
    p.add_argument("--only-ai",action="store_true")
    p.add_argument("--self-test",action="store_true")
    a=p.parse_args()
    if a.self_test:self_test();return 0
    if any(getattr(a,k) is None for k in ("candidate","sdr","ffmpeg","out","proof")):p.error("missing runtime paths")
    exe,source,ffmpeg=(getattr(a,k).resolve(strict=True) for k in ("candidate","sdr","ffmpeg"))
    ffprobe=ffmpeg.with_name("ffprobe.exe").resolve(strict=True)
    proof=dict(line.split("=",1) for line in a.proof.read_text(encoding="ascii").splitlines() if "=" in line)
    if not re.fullmatch(r"[0-9a-f]{40}",proof.get("GitCommit","")) or rb.sha256(exe)!=proof.get("ExecutableSHA256","").lower():
        raise ValueError("candidate/CI proof mismatch")
    root=a.out.resolve()/("Results_RL_R12b_"+uuid.uuid4().hex[:12]);root.mkdir(parents=True,exist_ok=False)
    summary={"schema":1,"commit":proof["GitCommit"],"status":"FAIL","visual":"NOT_RUN","cases":[]}
    cancel=threading.Event()
    try:
        summary["hashes"]={k:rb.sha256(v) for k,v in {"exe":exe,"ffmpeg":ffmpeg,"ffprobe":ffprobe,"source":source}.items()}
        if a.svp_root:
            summary["svp_root"]=str(a.svp_root.resolve())
            for key,path in (("vspipe",a.svp_root/".venv/Scripts/vspipe.exe"),("svp_script",a.svp_root/"FilmGrain_OpenSVPFlow.vpy"),("svpflow1",a.svp_root/"Plugins/svpflow1_vs.dll"),("svpflow2",a.svp_root/"Plugins/svpflow2_vs.dll")):
                summary["hashes"][key]=rb.sha256(path)
        if a.nvenc_directory and (a.nvenc_directory/"NVEncC64.exe").is_file():
            summary["hashes"]["nvenc"]=rb.sha256(a.nvenc_directory/"NVEncC64.exe")
        source=make_clip(source,root/"sdr.mkv",ffmpeg,ffprobe)
        info=probe(source,ffprobe);v=video(info)
        if not 0<float(info["format"]["duration"])<=12 or (v["width"],v["height"])!=(1920,1080) or known_sar(v)!=1 or v.get("pix_fmt")!="yuv420p" or Fraction(v["avg_frame_rate"])!=25 or v.get("field_order") not in {"progressive","unknown",None} or any(v.get(k)!=x for k,x in {"color_range":"tv","color_space":"bt709","color_primaries":"bt709","color_transfer":"bt709"}.items()):
            raise ValueError("expected short 1080p25 8-bit BT.709 TV SAR1:1 source")
        field=None
        if not a.only_ai:
            try:field=derive(source,root/"field.mkv",ffmpeg,ffprobe,True)
            except Exception as exc:summary["field_fixture_error"]=repr(exc)
        field_failed=False
        for route in (("r12-ai",) if a.only_ai else ROUTES):
            is_field=route.startswith("r12-bob-")
            row={"route":route,"status":"FAIL","visual":"NOT_RUN"}
            summary["cases"].append(row)
            if is_field and (field_failed or field is None):
                row.update(status="NOT_RUN",reason="field fixture unavailable or earlier Bob gate did not pass");continue
            if route=="r12-svp" and not a.svp_root:
                row.update(status="NOT_RUN",reason="OpenSVPFlow not located");continue
            case=root/route;case.mkdir()
            try:
                src=field if is_field else source
                before=probe(src,ffprobe);sp=packets(src,ffprobe)
                write(case/"source_probe.json",before);write(case/"source_packets.json",sp)
                isolated=case/"isolated & ( ) ^ % !";isolated.mkdir()
                inp=isolated/src.name;shutil.copy2(src,inp)
                argv=[rb.powershell_path(),"-NoProfile","-STA","-ExecutionPolicy","Bypass","-File",HERE/"Run_R12Adapter.ps1","-Exe",exe,"-Root",isolated,"-InputFile",inp,"-Ffmpeg",ffmpeg,"-ExpectRoute",route]
                if route=="r12-svp":argv+=["-SvpRoot",a.svp_root.resolve()]
                if route=="r12-ai" and a.nvenc_directory:argv+=["-NvencDirectory",a.nvenc_directory.resolve()]
                print("Running:",route,flush=True)
                row["process"]=rb.run_process(argv,root,case/"runtime.log",850,cancel)
                log=(case/"runtime.log").read_text(encoding="utf-8",errors="replace")
                if "R12_CAPABILITY_NOT_RUN:" in log:
                    row.update(status="NOT_RUN",reason="explicit production hardware or tool capability unavailable")
                    if is_field:field_failed=True
                    continue
                if row["process"]["status"]!="PASS":raise ValueError("production execution failed; inspect runtime.log")
                if "[RL R12] actual prepared graph PASS: "+route not in log:raise ValueError("actual prepared production graph marker missing")
                files=list((isolated/"output").glob("*.mkv"))
                if len(files)!=1:raise ValueError("unique output missing")
                output=files[0];row["output"]=str(output);row["output_sha256"]=rb.sha256(output)
                after=probe(output,ffprobe);dp=packets(output,ffprobe)
                write(case/"output_probe.json",after);write(case/"output_packets.json",dp)
                got=next(t for t in packet_timeline(after,dp) if t[0]=="video")
                want=picture_pts(log)
                row["clock"]=check_clock(got[1],want,got[3])
                n=int(video(before)["nb_read_frames"])
                if (len(want)!=2*n if is_field else abs(len(want)-2*n)>2) or not r04_rate_matches(video(before),video(after)):
                    raise ValueError("actual Bob/producer cadence differs from 2x contract")
                expected=copy.deepcopy(before)
                ev=video(expected);ev["width"]=2196;ev["height"]=1460;ev["nb_read_frames"]=str(len(want))
                row["media"]=verify(expected,after)
                row["media"].update(verify_r03_packets(before,after,sp,dp,"r10-hevc-plate-field" if is_field else None))
                if video(after).get("field_order")!="progressive":raise ValueError("output is not progressive")
                for k in ("dup","drop"):
                    values=[int(x) for x in re.findall(r"(?:%s_frames=|\b%s=)\s*(\d+)"%(k,k),log)]
                    row[k+"_frames"]=max(values,default=None)
                    if row[k+"_frames"]!=0:raise ValueError("missing/nonzero "+k+" count")
                row["automatic"]="PASS"
                row["visual"]=review_output(route,output,confirm=yes_no)
                row["status"]="PASS" if row["visual"]=="PASS" else "FAIL"
            except KeyboardInterrupt:
                cancel.set();row["reason"]="cancelled";break
            except Exception as exc:row["reason"]=repr(exc)
            if is_field and row["status"]!="PASS":field_failed=True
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
            for route in ROUTES:
                case=root/route
                if case.is_dir():
                    for f in case.glob("*"):
                        if f.is_file() and f.suffix in {".json",".log",".txt"}:z.write(f,f.relative_to(root))
        print(json.dumps(summary,ensure_ascii=False,indent=2));print("Return:",archive)
    return 0 if summary["status"] in {"PASS","PARTIAL"} else 1

if __name__=="__main__":sys.exit(main())
