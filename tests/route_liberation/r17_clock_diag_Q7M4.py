"""R17d: raw-only diagnostics of the two failed R17c clocks; no encode or visual retest."""
import argparse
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
from r11b_border_accept import raw_pts
from runtime_smoke import video

ROUTES=("r17-classic-cpu","r17-bob-plate")
PRIOR_SHA="7ce8e3ece6f329907634a8721cb712e93a63cfce14a582ff8d406fe993e4f624"
COMMIT="233c170170e12f2a94bb831c5c30539bc2e8caf4"

def write(path,obj):
    path.write_text(json.dumps(obj,indent=2,ensure_ascii=False),encoding="utf-8")

def compare(got,want,tol):
    if not got or not want:raise ValueError("empty timeline")
    a=[p-got[0] for p in got];b=[p-want[0] for p in want]
    errs=[abs(x-y) for x,y in zip(a,b)]
    return {"frames":len(a),"expected_frames":len(b),"first_pts":str(got[0]),"last_pts":str(got[-1]),
            "last_8_relative_pts":[str(x) for x in a[-8:]],"expected_last_8_relative_pts":[str(x) for x in b[-8:]],
            "duplicate_pts":sum(x==y for x,y in zip(a,a[1:])),
            "backward_pts":sum(x>y for x,y in zip(a,a[1:])),
            "max_overlap_pts_error_seconds":str(max(errs,default=0)),
            "exact_within_container_tolerance":len(a)==len(b) and all(y>x for x,y in zip(a,a[1:])) and max(errs,default=0)<=tol}

def frame_times(ffprobe,source,case):
    args=[str(ffprobe),"-v","error","-select_streams","v:0","-show_frames","-show_streams","-show_entries",
          "frame=best_effort_timestamp,pts,duration,interlaced_frame,top_field_first:stream=time_base,avg_frame_rate","-of","json",str(source)]
    p=subprocess.run(args,capture_output=True,check=True,timeout=120)
    if p.stderr.strip():raise ValueError("decoded source errors: "+p.stderr.decode("utf-8",errors="replace"))
    data=json.loads(p.stdout);write(case/"decoded_source.json",data)
    base=Fraction(data["streams"][0]["time_base"]);frames=data["frames"]
    pts=[int(x["best_effort_timestamp"])*base for x in frames]
    if not pts or any(b<=a for a,b in zip(pts,pts[1:])):raise ValueError("decoded source PTS missing/nonincreasing")
    return pts,base,frames,Fraction(data["streams"][0]["avg_frame_rate"])

def bob_reference(pts,base,frames,rate):
    # BWDIF doubles the actual decoded picture clock, including non-CFR gaps.
    # At EOF the final field uses the most recent input interval (bwdif extrapolates).
    if len(pts)<2:raise ValueError("Bob source has fewer than two decoded frames")
    tail=pts[-1]-pts[-2]
    result=[]
    for i,p in enumerate(pts):
        delta=pts[i+1]-p if i+1<len(pts) else tail
        result.extend((p,p+delta/2))
    return result

def trace(case,name,want,tol):
    status=case/(name+".status.txt");log=case/(name+".log")
    result={"process":status.read_text(encoding="utf-8",errors="replace") if status.is_file() else "MISSING"}
    try:result.update(compare(raw_pts(log.read_text(encoding="utf-8",errors="replace")),want,tol))
    except Exception as exc:result["parse_error"]=repr(exc)
    return result

def self_test():
    a=[Fraction(x,1000) for x in (0,40,80,160)]
    assert compare(a,a,Fraction(2,1000))["exact_within_container_tolerance"]
    assert not compare([*a[:-1],Fraction(120,1000),a[-1]],a,Fraction(2,1000))["exact_within_container_tolerance"]
    assert compare([*a[:-1],a[-2]],a,Fraction(2,1000))["duplicate_pts"]==1
    q=bob_reference(a,Fraction(1,1000),[],Fraction(25))
    assert len(q)==8 and q[-2:]==[Fraction(160,1000),Fraction(200,1000)]
    print("PASS R17d decoded clock and gap/duplicate negative examples")

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for k in ("candidate","ffmpeg","prior","out"):p.add_argument("--"+k,type=Path)
    p.add_argument("--self-test",action="store_true");a=p.parse_args()
    if a.self_test:self_test();return 0
    if any(getattr(a,k) is None for k in ("candidate","ffmpeg","prior","out")):p.error("runtime paths required")
    root=a.out.resolve()/("Results_RL_R17d_"+uuid.uuid4().hex[:12]);root.mkdir(parents=True)
    summary={"schema":1,"status":"FAIL","production":"UNCHANGED","visual":"NOT_RUN","cases":[]};cancel=threading.Event()
    try:
        prior=a.prior.resolve(strict=True);manifest=prior/"summary.json"
        if rb.sha256(manifest)!=PRIOR_SHA:raise ValueError("prior summary SHA256 mismatch")
        old=json.loads(manifest.read_text(encoding="utf-8-sig"))
        if old["commit"]!=COMMIT:raise ValueError("prior commit mismatch")
        rows={x["route"]:x for x in old["cases"]}
        if any(rows[x]["status"]!="PASS" or rows[x]["visual"]!="PASS" for x in ("r17-svp-plate","r17-s4-hwd")):raise ValueError("accepted route evidence missing")
        exe=a.candidate.resolve(strict=True);ffmpeg=a.ffmpeg.resolve(strict=True);ffprobe=ffmpeg.with_name("ffprobe.exe").resolve(strict=True)
        for k,path in (("exe",exe),("ffmpeg",ffmpeg),("ffprobe",ffprobe)):
            if rb.sha256(path)!=old["hashes"][k]:raise ValueError(k+" hash differs from prior run")
        lut=prior/"controlled.cube"
        if rb.sha256(lut)!=old["hashes"]["lut"]:raise ValueError("prior LUT hash differs")
        log=(prior/ROUTES[1]/"runtime.log").read_text(encoding="utf-8",errors="replace")
        original=next(line for line in log.splitlines() if "[RL R17] original command:" in line)
        inputs=re.findall(r'"-i"\s+"([^"]+)"',original)
        if len(inputs)!=3:raise ValueError("prior Bob input binding differs")
        plate=Path(inputs[1])
        if rb.sha256(plate)!=old["hashes"]["plate"]:raise ValueError("prior Plate hash differs")
        summary.update(commit=COMMIT,prior_summary_sha256=PRIOR_SHA,hashes=old["hashes"])
        shutil.copy2(manifest,root/"prior_summary.json")
        for route in ROUTES:
            row={"route":route,"status":"FAIL"};summary["cases"].append(row)
            case=root/route;case.mkdir()
            try:
                prev=rows[route]
                # Prefer retained exact source, not the original full-length input; never reclip.
                source=Path(prev["source"])
                if not source.is_file():source=prior/source.name
                if rb.sha256(source)!=prev["source_sha256"]:raise ValueError("retained source hash differs")
                row["source"]=str(source);row["source_sha256"]=prev["source_sha256"]
                pts,base,frames,rate=frame_times(ffprobe,source,case)
                if route==ROUTES[1]:
                    want=bob_reference(pts,base,frames,rate)
                else:want=pts
                tol=max(Fraction(2,1000),2*base)
                row["source_decoded_frames"]=len(pts);row["expected_frames"]=len(want)
                row["source_tail_pts"]=[str(x) for x in pts[-8:]]
                isolated=case/"isolated & ( ) ^ % !";isolated.mkdir()
                inp=isolated/("input"+source.suffix);shutil.copy2(source,inp)
                argv=[rb.powershell_path(),"-NoProfile","-STA","-ExecutionPolicy","Bypass","-File",rb.HERE/"Run_R17d_Q7M4.ps1",
                      "-Exe",exe,"-Root",isolated,"-InputFile",inp,"-Ffmpeg",ffmpeg,"-ExpectRoute",route]
                argv+=["-Plate",plate] if route==ROUTES[1] else ["-Lut",lut]
                print("Running raw-only:",route,flush=True)
                row["process"]=rb.run_process(argv,root,case/"runtime.log",650,cancel)
                sentinel=isolated/"r17d_complete.txt"
                if not sentinel.is_file() or "PRODUCTION NOT_RUN" not in sentinel.read_text(encoding="utf-8-sig"):raise ValueError("raw-only sentinel missing")
                if any((isolated/"output").glob("*.mkv")):raise ValueError("unexpected production encode")
                names=("raw_plate","raw_original","raw_candidate") if route==ROUTES[1] else ("raw_original","raw_candidate")
                row["traces"]={n:trace(isolated,n,want,tol) for n in names}
                row["status"]="PASS" if all(x.get("process")=="PASS" and "parse_error" not in x for x in row["traces"].values()) else "FAIL"
                row["candidate_clock"]="PASS" if row["traces"]["raw_candidate"].get("exact_within_container_tolerance") else "FAIL"
            except KeyboardInterrupt:cancel.set();row["reason"]="cancelled"
            except Exception as exc:row["reason"]=repr(exc)
        summary["status"]="PASS" if all(x["status"]=="PASS" for x in summary["cases"]) else "FAIL"
    except KeyboardInterrupt:summary["reason"]="cancelled"
    except Exception as exc:summary["reason"]=repr(exc)
    finally:
        write(root/"summary.json",summary);archive=root.with_suffix(".zip")
        with zipfile.ZipFile(archive,"w",zipfile.ZIP_DEFLATED) as z:
            for folder in (root,*[root/r for r in ROUTES],*[root/r/"isolated & ( ) ^ % !" for r in ROUTES]):
                if folder.is_dir():
                    for file in folder.iterdir():
                        if file.is_file() and file.suffix in (".json",".log",".txt"):z.write(file,file.relative_to(root))
        print(json.dumps(summary,ensure_ascii=False,indent=2));print("Return:",archive)
    return 0 if summary["status"]=="PASS" else 1

if __name__=="__main__":sys.exit(main())
