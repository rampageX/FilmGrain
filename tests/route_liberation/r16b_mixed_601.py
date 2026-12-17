"""R16b: real source-domain LUT/Plate/Expand, using the accepted R16a fixtures."""
import argparse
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
from r13_hdr_expand import strict_open, yes_no
from r15_expand import geometry, sdr601_tags, probe, packets, write
from r16_lut_601 import CASES, CUBE, fixture_command

ROUTES=("r16b-601-plate","r16b-601-lut-expand","r16b-601-plate-expand")
PLAN=((ROUTES[0],0),(ROUTES[1],1),(ROUTES[2],0),(ROUTES[2],1))
RETAINED=("91d5e307d8fe8200df95407a2535c0cdc351636786df9df28adb4850a7f4ad04",
          "11f6aa5a752badf49b1b01b36fdb251c4ff2dffe461cb15f8d71d3743e2fa59b")

def validate(before,after,sp,dp,route,name):
    a,b=sm.video(before),sm.video(after)
    expand=route in ROUTES[1:]
    plate=route in (ROUTES[0],ROUTES[2])
    expected_size=geometry(a,True) if expand else (a["width"],a["height"])
    expected_sar=1 if expand else sm.known_sar(a) or 1
    if (b["width"],b["height"])!=expected_size or sm.known_sar(b)!=expected_sar:
        raise ValueError("geometry/SAR differs: expected "+str(expected_size)+"/"+str(expected_sar))
    if b.get("codec_name")!="hevc" or b.get("pix_fmt") not in ("yuv420p10le","p010le"):
        raise ValueError("HEVC Main10 required")
    if b.get("field_order")!="progressive" or int(b.get("nb_read_frames",0))!=int(a["nb_read_frames"]):
        raise ValueError("frame count or field order differs")
    if any(b.get(k)!=v for k,v in sdr601_tags(a).items()):
        raise ValueError("BT.601 output signal differs")
    if [s.get("codec_name") for s in before["streams"] if s["codec_type"]=="audio"]!=[s.get("codec_name") for s in after["streams"] if s["codec_type"]=="audio"]:
        raise ValueError("audio codec differs")
    stem=Path(name).stem
    if ("_EXPNAT" in stem)!=expand or "_LUT_" not in stem or ("_G_" not in stem if expand else not stem.endswith("_G")) or ("_STR80" in stem)!=plate or ("_FG_" in stem)!=plate or "_CC_" in stem or "_SUB_" in stem:
        raise ValueError("output name differs")
    for info,ps in ((before,sp),(after,dp)):
        video=next(t for t in sm.packet_timeline(info,ps) if t[0]=="video")
        if len(video[1])!=int(sm.video(info)["nb_read_frames"]) or any(y<=x for x,y in zip(video[1],video[1][1:])):
            raise ValueError("video packet count/PTS differs")
    return dict(sm.verify_packets(before,after,sp,dp),geometry="PASS",signal="PASS",frames="PASS",codec="PASS")

def self_test():
    wrapper=(rb.HERE/"Run_R16bAdapter.ps1").read_text(encoding="utf-8-sig")
    m=re.search(r"\[ValidateSet\(([^)]*)\)\]\[string\]\$ExpectRoute",wrapper)
    assert m and tuple(re.findall(r"'([^']+)'",m.group(1)))==ROUTES
    for route,index in PLAN:
        _,h,matrix,trc,levels,pix,sar,_=CASES[index]
        a=dict(codec_type="video",index=0,width=720,height=h,nb_read_frames="2",time_base="1/25",
               sample_aspect_ratio=sar.replace("/",":"),pix_fmt=pix,color_space=matrix,color_primaries=matrix,color_transfer=trc,color_range=levels)
        expand=route in ROUTES[1:]
        plate=route in (ROUTES[0],ROUTES[2])
        w,hh=geometry(a,True) if expand else (720,h)
        b=dict(a,width=w,height=hh,sample_aspect_ratio="1:1" if expand else a["sample_aspect_ratio"],pix_fmt="yuv420p10le",codec_name="hevc",field_order="progressive")
        ps=[dict(stream_index=0,pts=i,dts=i) for i in range(2)]
        stem="input_HEVC"+("_FG_PLATE_STR80" if plate else "")+"_LUT_warm_75_G"+("_FILMCLASSIC35D_EXPNAT" if expand else "")
        name=stem+".mkv"
        assert validate({"streams":[a]},{"streams":[b]},ps,ps,route,name)["signal"]=="PASS"
        for bad,badname in ((dict(b,color_space="bt709"),name),(dict(b,width=w+2),name),(b,name.replace("_G","_C")),(b,name.replace("_STR80","_STR50") if plate else name.replace("_LUT_","_FG_PLATE_STR80_LUT_")),(b,name.replace("_EXPNAT","") if expand else stem+"_EXPNAT.mkv")):
            try:validate({"streams":[a]},{"streams":[bad]},ps,ps,route,badname)
            except ValueError:pass
            else:raise AssertionError("R16b invalid output accepted "+route)
    print("PASS R16b final validator and route dispatch contracts")

def get_fixture(index,out,assets,ffmpeg,ffprobe,cancel):
    case=CASES[index];cid,h,matrix,trc,levels,pix,sar,audio=case
    source=None
    for old in sorted(out.glob("Results_RL_R16a_*/fixtures/"+cid+".mkv")):
        if old.is_file() and rb.sha256(old)==RETAINED[index]:
            source=old.resolve(strict=True);break
    reused=source is not None
    if source is None:
        source=assets/(cid+".mkv")
        if rb.run_process(fixture_command(ffmpeg,source,case),assets,assets/(cid+".log"),90,cancel)["status"]!="PASS":
            raise ValueError("fixture creation failed")
    before=probe(source,ffprobe);v=sm.video(before)
    if any(v.get(k)!=x for k,x in {"width":720,"height":h,"nb_read_frames":"100","color_space":matrix,"color_primaries":matrix,"color_transfer":trc,"color_range":levels,"pix_fmt":pix,"sample_aspect_ratio":sar.replace("/",":")}.items()):
        raise ValueError("fixture metadata differs")
    return source,before,{"source":str(source),"sha256":rb.sha256(source),"reused":reused}

# Exact prior result from the accepted M7Q4 PAL PC case; never silently
# rerun it or substitute a different production executable.
RESUME_SHA="eee70b3e035ab97899ec50b62b909a181cecf65274548b72884e139fba814f99"
RESUME_CASE=ROUTES[1]+"-"+CASES[1][0]

def read_prior_acceptance(archive,commit,hashes):
    if rb.sha256(archive)!=RESUME_SHA:
        raise ValueError("prior acceptance archive SHA256 differs")
    with zipfile.ZipFile(archive) as z:
        if z.testzip() is not None:raise ValueError("prior acceptance CRC differs")
        old=json.loads(z.read("summary.json"))
        if old["commit"]!=commit or old["hashes"]!=hashes:
            raise ValueError("prior EXE/tool/Plate/LUT fingerprints differ; do not repeat accepted case")
        row=next(r for r in old["cases"] if r["case_id"]==RESUME_CASE)
        if any(row.get(k)!="PASS" for k in ("status","automatic","visual")) or row["fixture"]["sha256"]!=RETAINED[1]:
            raise ValueError("prior acceptance is not valid")
        def data(name):return json.loads(z.read(RESUME_CASE+"/"+name+".json"))
        evidence=validate(data("source_probe"),data("output_probe"),data("source_packets"),data("output_packets"),ROUTES[1],row["output"].replace("\\","/").rsplit("/",1)[-1])
        if evidence!=row["media"]:raise ValueError("prior media evidence differs")
        log=z.read(RESUME_CASE+"/runtime.log").decode("utf-8",errors="replace")
        if "[RL R16b] actual prepared graph PASS: "+ROUTES[1] not in log:raise ValueError("prior real graph evidence missing")
        return row,log

def retain_prior(archive,commit,hashes,root):
    row,log=read_prior_acceptance(archive,commit,hashes)
    for path,digest in ((row["output"],row["output_sha256"]),(row["fixture"]["source"],row["fixture"]["sha256"])):
        if not Path(path).is_file() or rb.sha256(Path(path))!=digest:
            raise ValueError("prior accepted output or source missing/changed: "+path)
    with zipfile.ZipFile(archive) as z:
        for filename in ("runtime.log","source_probe.json","output_probe.json","source_packets.json","output_packets.json"):
            dest=root/RESUME_CASE/filename;dest.parent.mkdir(parents=True,exist_ok=True)
            dest.write_bytes(z.read(RESUME_CASE+"/"+filename))
    row=dict(row,reused_acceptance=True,prior_archive_sha256=RESUME_SHA)
    return row

def main():
    p=argparse.ArgumentParser()
    p.add_argument("--self-test",action="store_true")
    p.add_argument("--candidate",type=Path)
    p.add_argument("--ffmpeg",type=Path)
    p.add_argument("--proof",type=Path)
    p.add_argument("--out",type=Path)
    p.add_argument("--plate",type=Path)
    p.add_argument("--resume",type=Path)
    a=p.parse_args()
    if a.self_test:self_test();return 0
    if any(getattr(a,k) is None for k in ("candidate","ffmpeg","proof","out","plate")):p.error("missing runtime paths")
    out=a.out.resolve()
    root=out/("Results_RL_R16b_"+uuid.uuid4().hex[:12]);root.mkdir(parents=True)
    summary={"schema":1,"status":"FAIL","visual":"NOT_RUN","cases":[]}
    cancel=threading.Event()
    try:
        exe=a.candidate.resolve(strict=True);ffmpeg=a.ffmpeg.resolve(strict=True);ffprobe=ffmpeg.with_name("ffprobe.exe").resolve(strict=True)
        plate=a.plate.resolve(strict=True)
        proof=dict(line.split("=",1) for line in a.proof.read_text(encoding="ascii").splitlines() if "=" in line)
        if not re.fullmatch(r"[0-9a-f]{40}",proof.get("GitCommit","")) or rb.sha256(exe)!=proof.get("ExecutableSHA256","").lower():raise ValueError("candidate/CI proof mismatch")
        summary.update(commit=proof["GitCommit"],hashes={k:rb.sha256(v) for k,v in {"exe":exe,"ffmpeg":ffmpeg,"ffprobe":ffprobe,"plate":plate}.items()},plate=str(plate))
        shutil.copy2(a.proof,root/"CI_PROOF.txt")
        assets=root/"fixtures";assets.mkdir()
        lut=assets/"warm.cube";lut.write_text(CUBE,encoding="ascii");summary["hashes"]["lut"]=rb.sha256(lut)
        fixtures={};fixture_errors={};results={}
        retained=None
        if a.resume is not None:
            retained=retain_prior(a.resume.resolve(strict=True),summary["commit"],summary["hashes"],root)
            summary["resume_archive_sha256"]=RESUME_SHA
            summary["resume_adapter_sha256"]=rb.sha256(rb.HERE/"RouteRuntimeAdapter.cs")
        for route,index in PLAN:
            cid=route+"-"+CASES[index][0]
            if retained is not None and cid==RESUME_CASE:
                print("RETAINED PASS (no encode or playback):",cid,flush=True)
                summary["cases"].append(retained);results[(route,index)]="PASS";continue
            row={"case_id":cid,"route":route,"status":"NOT_RUN","visual":"NOT_RUN"}
            summary["cases"].append(row)
            if route==ROUTES[2] and (results.get((ROUTES[0],0))!="PASS" or results.get((ROUTES[1],1))!="PASS" or index==1 and results.get((ROUTES[2],0))!="PASS"):
                row["reason"]="dependent representative not accepted";continue
            if index in fixture_errors:row["reason"]=fixture_errors[index];continue
            case=root/cid;case.mkdir()
            try:
                row["status"]="FAIL"
                if index not in fixtures:
                    try:fixtures[index]=get_fixture(index,out,assets,ffmpeg,ffprobe,cancel)
                    except Exception as exc:fixture_errors[index]=repr(exc);raise
                source,before,fixture=fixtures[index]
                row["fixture"]=fixture
                write(case/"source_probe.json",before)
                sp=packets(source,ffprobe);write(case/"source_packets.json",sp)
                isolated=case/"isolated & ( ) ^ % !";isolated.mkdir()
                src=isolated/("input"+source.suffix);shutil.copy2(source,src)
                if rb.sha256(src)!=fixture["sha256"]:raise ValueError("isolated source differs")
                argv=[rb.powershell_path(),"-NoProfile","-STA","-ExecutionPolicy","Bypass","-File",rb.HERE/"Run_R16bAdapter.ps1","-Exe",exe,"-Root",isolated,"-InputFile",src,"-Ffmpeg",ffmpeg,"-ExpectRoute",route,"-Lut",lut]
                if route!=ROUTES[1]:argv+=["-Plate",plate]
                print("Running:",cid,flush=True)
                row["process"]=rb.run_process(argv,root,case/"runtime.log",850,cancel)
                outputs=list((isolated/"output").glob("*.mkv"))
                output=outputs[0] if len(outputs)==1 else None
                if output is not None:
                    row.update(output=str(output),output_sha256=rb.sha256(output))
                    after=probe(output,ffprobe);dp=packets(output,ffprobe)
                    write(case/"output_probe.json",after);write(case/"output_packets.json",dp)
                log=(case/"runtime.log").read_text(encoding="utf-8",errors="replace")
                if "R12_CAPABILITY_NOT_RUN:" in log:row.update(status="NOT_RUN",reason="real GPU capability absent");continue
                if row["process"]["status"]!="PASS" or output is None or "[RL R16b] actual prepared graph PASS: "+route not in log:
                    raise ValueError("production route failed; inspect runtime.log")
                row["media"]=validate(before,after,sp,dp,route,output.name)
                for k in ("dup","drop"):
                    n=max([int(x) for x in re.findall(r"(?:%s_frames=|\b%s=)\s*(\d+)"%(k,k),log)],default=None)
                    row[k+"_frames"]=n
                    if n not in (None,0):raise ValueError("nonzero "+k)
                row["automatic"]="PASS"
                row["visual"]=review_output(cid+" (check colors, levels, geometry, grain and motion)",output,opener=strict_open if os.name=="nt" else None,confirm=yes_no)
                row["status"]="PASS" if row["visual"]=="PASS" else "FAIL"
            except KeyboardInterrupt:cancel.set();row["reason"]="cancelled";break
            except Exception as exc:row["reason"]=repr(exc)
            finally:results[(route,index)]=row["status"]
        states=[r["status"] for r in summary["cases"]]
        summary["status"]="PASS" if len(states)==len(PLAN) and all(s=="PASS" for s in states) else "PARTIAL" if "PASS" in states else "FAIL"
    except (Exception,KeyboardInterrupt) as exc:summary["reason"]=repr(exc);cancel.set()
    finally:
        summary["visual"]=visual_status(summary["cases"]);write(root/"summary.json",summary)
        archive=root.with_suffix(".zip")
        with zipfile.ZipFile(archive,"w",zipfile.ZIP_DEFLATED) as z:
            for f in root.rglob("*"):
                if f.is_file() and f.suffix in (".json",".log",".txt"):z.write(f,f.relative_to(root))
        print(json.dumps(summary,ensure_ascii=False,indent=2));print("Return:",archive)
    return 0 if summary["status"]=="PASS" else 1

if __name__=="__main__":sys.exit(main())
