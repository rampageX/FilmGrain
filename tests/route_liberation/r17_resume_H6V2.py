"""R17e: resume only Classic and Bob; Bob requires exact raw center and clock before encoding."""
import argparse
from fractions import Fraction
import hashlib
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
import runtime_smoke as sm
from runtime_batch import review_output, visual_status
from r13_hdr_expand import strict_open, yes_no, picture_pts, check_clock
from r15_expand import probe, packets, geometry, write
from r17_accept import validate as classic_validate, check_name, SDR
from r17_clock_diag_Q7M4 import frame_times, bob_reference, PRIOR_SHA, COMMIT

ROUTES=("r17-classic-cpu","r17-bob-plate")
DIAG_SHA="d26c387b08f8782253d5fbcaf7e64cfd5476602742d59c3e5982fb4587056652"
DIAG_SUMMARY_SHA="db1001e38dfe037403f50b5a59d4b83546a4dd6c91b51583b8a687d0d4ca819f"
REF_NAME="r17-bob-plate/isolated & ( ) ^ % !/raw_plate.log"
REF_SHA="976813d6d54c9f97dced7f6bf3e6bc70f46ef6360c63ff8b6b1e503189a3dcd6"

def digest(data):return hashlib.sha256(data).hexdigest()

def prior_trace(path,target):
    if path.is_file():
        if rb.sha256(path)!=DIAG_SHA:raise ValueError("R17d ZIP hash mismatch")
        with zipfile.ZipFile(path) as z:
            data=z.read("summary.json");raw=z.read(REF_NAME)
    else:
        data=(path/"summary.json").read_bytes();raw=(path/REF_NAME).read_bytes()
    if digest(data)!=DIAG_SUMMARY_SHA or digest(raw)!=REF_SHA:raise ValueError("R17d result/Plate trace fingerprint differs")
    d=json.loads(data)
    if d["commit"]!=COMMIT or d["prior_summary_sha256"]!=PRIOR_SHA:raise ValueError("R17d baseline differs")
    target.write_bytes(raw)
    return d

def audio_clock(a,b,origin_a,origin_b,tolerance):
    aa=[x for x in a if x[0]=="audio"];ba=[x for x in b if x[0]=="audio"]
    if len(aa)!=len(ba):raise ValueError("audio track count differs")
    worst=Fraction(0)
    for x,y in zip(aa,ba):
        if len(x[1])!=len(y[1]) or None in x[2] or x[2]!=y[2]:raise ValueError("audio packet hash/count differs")
        err=max((abs((p-origin_a)-(q-origin_b)) for p,q in zip(x[1],y[1])),default=Fraction(0))
        if err>max(tolerance,x[3]+y[3]):raise ValueError("audio PTS differs")
        worst=max(worst,err)
    return {"audio_packet_hash":"PASS" if aa else "NOT_APPLICABLE","max_audio_relative_pts_error_seconds":float(worst)}

def validate_bob(before,after,sp,dp,output,log,pts,base,frames,rate):
    a,b=sm.video(before),sm.video(after)
    if b.get("codec_name")!="hevc" or b.get("pix_fmt") not in ("p010le","yuv420p10le"):raise ValueError("HEVC Main10 required")
    if any(b.get(k)!=v for k,v in SDR.items()) or b.get("field_order")!="progressive":raise ValueError("SDR TV BT.709 progressive output required")
    if (b["width"],b["height"])!=geometry(a,False) or sm.known_sar(b)!=(sm.known_sar(a) or 1):raise ValueError("geometry/SAR differs")
    check_name(ROUTES[1],output.name)
    av,bv=sm.packet_timeline(before,sp),sm.packet_timeline(after,dp)
    x=next(t for t in av if t[0]=="video");y=next(t for t in bv if t[0]=="video")
    if len(pts)!=int(a["nb_read_frames"]) or len(y[1])!=int(b["nb_read_frames"]):raise ValueError("decoded frame count differs")
    raw=picture_pts(log);want=bob_reference(pts,base,frames,rate)
    # Source packets can include a discarded preroll picture. Decoded frames,
    # not packet count, define the field clock. Do not weaken the output oracle.
    processed=check_clock(raw,want,base)
    encoded=check_clock(y[1],raw,y[3])
    if len(raw)!=2*len(pts):raise ValueError("Bob decoded 2x count differs")
    if "[RL R17e] raw center and source clock PASS: "+str(len(want))+" frames" not in log:raise ValueError("raw gate absent")
    evidence=audio_clock(av,bv,pts[0],y[1][0],max(Fraction(2,1000),base+y[3]))
    evidence.update(encoded,source_packets=len(x[1]),source_decoded_frames=len(pts),processed_clock=processed,raw_center="PASS",packet_timeline="PASS",geometry="PASS",signal="PASS",frames="PASS",codec="PASS")
    return evidence

def self_test():
    # Packet preroll differs from decoded origin; audio must use decoded picture clock.
    a=[("audio",[Fraction(6,1000),Fraction(16,1000)],["A","B"],Fraction(1,1000))]
    b=[("audio",[Fraction(0),Fraction(10,1000)],["A","B"],Fraction(1,1000))]
    assert audio_clock(a,b,Fraction(67,1000),Fraction(61,1000),Fraction(2,1000))["audio_packet_hash"]=="PASS"
    try:audio_clock(a,b,Fraction(33,1000),Fraction(61,1000),Fraction(2,1000))
    except ValueError:pass
    else:raise AssertionError("discarded preroll used as audio origin")
    q=[Fraction(0),Fraction(17,1000),Fraction(50,1000)]
    assert check_clock(q,q,Fraction(1,1000))["encoded_frames"]==3
    for bad in (q[:-1],[q[0],q[1],q[1]]):
        try:check_clock(bad,q,Fraction(1,1000))
        except ValueError:pass
        else:raise AssertionError("missing or duplicate PTS accepted")
    print("PASS R17e decoded clock and audio origin contracts (GPU NOT_RUN)")

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for k in ("candidate","ffmpeg","prior","diag","proof","out"):p.add_argument("--"+k,type=Path)
    p.add_argument("--self-test",action="store_true");a=p.parse_args()
    if a.self_test:self_test();return 0
    if any(getattr(a,k) is None for k in ("candidate","ffmpeg","prior","diag","proof","out")):p.error("runtime paths required")
    root=a.out.resolve()/("Results_RL_R17e_"+uuid.uuid4().hex[:12]);root.mkdir(parents=True)
    summary={"schema":1,"status":"FAIL","visual":"NOT_RUN","cases":[]};cancel=threading.Event()
    try:
        prior=a.prior.resolve(strict=True);manifest=prior/"summary.json"
        if rb.sha256(manifest)!=PRIOR_SHA:raise ValueError("prior summary SHA256 mismatch")
        old=json.loads(manifest.read_text(encoding="utf-8-sig"))
        if old["commit"]!=COMMIT:raise ValueError("prior commit mismatch")
        rows={x["route"]:x for x in old["cases"]}
        retained=[rows[k] for k in ("r17-svp-plate","r17-s4-hwd")]
        if any(r["status"]!="PASS" or r["visual"]!="PASS" for r in retained):raise ValueError("accepted route evidence missing")
        summary["retained"]=[dict(route=r["route"],status="PASS",visual="PASS",output_sha256=r["output_sha256"],source_commit=COMMIT) for r in retained]
        reference=root/"prior_plate_raw.log"
        diag=prior_trace(a.diag.resolve(strict=True),reference)
        if diag["hashes"]!=old["hashes"]:raise ValueError("prior diagnostic hashes differ")
        exe=a.candidate.resolve(strict=True);ffmpeg=a.ffmpeg.resolve(strict=True);ffprobe=ffmpeg.with_name("ffprobe.exe").resolve(strict=True)
        proof=dict(line.split("=",1) for line in a.proof.read_text(encoding="ascii").splitlines() if "=" in line)
        if rb.sha256(exe)!=proof.get("ExecutableSHA256","").lower():raise ValueError("new EXE SHA256 mismatch")
        for k,path in (("ffmpeg",ffmpeg),("ffprobe",ffprobe)):
            if rb.sha256(path)!=old["hashes"][k]:raise ValueError(k+" hash differs")
        lut=prior/"controlled.cube"
        if rb.sha256(lut)!=old["hashes"]["lut"]:raise ValueError("prior LUT hash differs")
        original=next(line for line in (prior/ROUTES[1]/"runtime.log").read_text(encoding="utf-8",errors="replace").splitlines() if "[RL R17] original command:" in line)
        inputs=re.findall(r'"-i"\s+"([^"]+)"',original)
        if len(inputs)!=3:raise ValueError("prior Bob input binding differs")
        plate=Path(inputs[1])
        if rb.sha256(plate)!=old["hashes"]["plate"]:raise ValueError("prior Plate hash differs")
        summary.update(commit=proof["GitCommit"],prior_summary_sha256=PRIOR_SHA,diag_summary_sha256=DIAG_SUMMARY_SHA,hashes={**old["hashes"],"exe":rb.sha256(exe),"adapter":rb.sha256(rb.HERE/"RouteRuntimeAdapter_R17e_H6V2.cs"),"prior_plate_raw":REF_SHA})
        shutil.copy2(a.proof,root/"CI_PROOF.txt");shutil.copy2(manifest,root/"prior_summary.json")
        for route in ROUTES:
            row={"route":route,"status":"NOT_RUN","visual":"NOT_RUN"};summary["cases"].append(row)
            if cancel.is_set():row["reason"]="cancelled";continue
            case=root/route;case.mkdir();row["status"]="FAIL"
            try:
                prev=rows[route];source=Path(prev["source"])
                if not source.is_file():source=prior/source.name
                if rb.sha256(source)!=prev["source_sha256"]:raise ValueError("retained source hash differs")
                row["source"]=str(source);row["source_sha256"]=rb.sha256(source)
                before=probe(source,ffprobe);sp=packets(source,ffprobe)
                write(case/"source_probe.json",before);write(case/"source_packets.json",sp)
                pts,base,frames,rate=frame_times(ffprobe,source,case)
                isolated=case/"isolated & ( ) ^ % !";isolated.mkdir()
                inp=isolated/("input"+source.suffix);shutil.copy2(source,inp)
                if rb.sha256(inp)!=row["source_sha256"]:raise ValueError("isolated source hash differs")
                argv=[rb.powershell_path(),"-NoProfile","-STA","-ExecutionPolicy","Bypass","-File",rb.HERE/"Run_R17e_H6V2.ps1","-Exe",exe,"-Root",isolated,"-InputFile",inp,"-Ffmpeg",ffmpeg,"-ExpectRoute",route]
                argv+=["-Plate",plate] if route==ROUTES[1] else ["-Lut",lut]
                print("Running:",route,flush=True)
                os.environ["FGS_RL_R17E_REFERENCE"]=str(reference)
                try:row["process"]=rb.run_process(argv,root,case/"runtime.log",850,cancel)
                finally:os.environ.pop("FGS_RL_R17E_REFERENCE",None)
                log=(case/"runtime.log").read_text(encoding="utf-8",errors="replace")
                outputs=list((isolated/"output").glob("*.mkv"))
                if len(outputs)==1:
                    output=outputs[0];row["output"]=str(output);row["output_sha256"]=rb.sha256(output)
                    after=probe(output,ffprobe);dp=packets(output,ffprobe)
                    write(case/"output_probe.json",after);write(case/"output_packets.json",dp)
                if "R12_CAPABILITY_NOT_RUN:" in log:
                    row.update(status="NOT_RUN",reason="real interop capability absent");continue
                if row["process"]["status"]!="PASS" or len(outputs)!=1 or "[RL R17] actual prepared graph PASS: "+route not in log:
                    raise ValueError("production or raw gate failed; see logs")
                row["media"]=validate_bob(before,after,sp,dp,output,log,pts,base,frames,rate) if route==ROUTES[1] else classic_validate(route,before,after,sp,dp,output.name,log)
                for k in ("dup","drop"):
                    n=max([int(x) for x in re.findall(r"(?:%s_frames=|\b%s=)\s*(\d+)"%(k,k),log)],default=None)
                    row[k+"_frames"]=n
                    if n not in (None,0):raise ValueError("nonzero "+k)
                row["automatic"]="PASS"
                row["visual"]=review_output(route+" (check color, border, motion, grain and sync)",output,opener=strict_open if os.name=="nt" else None,confirm=yes_no)
                row["status"]="PASS" if row["visual"]=="PASS" else "FAIL"
            except KeyboardInterrupt:cancel.set();row["reason"]="cancelled"
            except Exception as exc:row["reason"]=repr(exc)
        summary["visual"]=visual_status(summary["cases"])
        states=[r["status"] for r in summary["cases"]]
        summary["status"]="PASS" if states and all(x=="PASS" for x in states) else "PARTIAL" if "PASS" in states else "FAIL"
    except KeyboardInterrupt:summary["reason"]="cancelled"
    except Exception as exc:summary["reason"]=repr(exc)
    finally:
        write(root/"summary.json",summary);archive=root.with_suffix(".zip")
        with zipfile.ZipFile(archive,"w",zipfile.ZIP_DEFLATED) as z:
            for folder in (root,*[root/r for r in ROUTES],*[root/r/"isolated & ( ) ^ % !" for r in ROUTES]):
                if folder.is_dir():
                    for file in folder.iterdir():
                        if file.is_file() and file.suffix in (".json",".log",".txt",".cube"):z.write(file,file.relative_to(root))
        print(json.dumps(summary,ensure_ascii=False,indent=2));print("Return:",archive)
    return 0 if summary["status"]=="PASS" else 1

if __name__=="__main__":sys.exit(main())
