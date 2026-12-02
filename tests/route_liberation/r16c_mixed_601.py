"""R16c: real source-domain LUT/Plate/Expand, using the accepted R16a fixtures."""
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

ROUTES=("r16c-601-digital","r16c-601-digital-expand","r16c-601-lut-sub","r16c-601-plate-sub","r16c-601-digital-sub","r16c-601-lut-sub-expand","r16c-601-plate-sub-expand","r16c-601-digital-sub-expand")
PLAN=tuple((ROUTES[i],j) for i,j in ((0,0),(1,1),(2,1),(3,0),(4,1),(5,0),(6,1),(7,0),(7,1)))
RETAINED=("91d5e307d8fe8200df95407a2535c0cdc351636786df9df28adb4850a7f4ad04",
          "11f6aa5a752badf49b1b01b36fdb251c4ff2dffe461cb15f8d71d3743e2fa59b")

def validate(before,after,sp,dp,route,name):
    a,b=sm.video(before),sm.video(after)
    expand=route.endswith("-expand")
    plate="-plate" in route
    digital="-digital" in route
    subtitle="-sub" in route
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
    if ("_EXPNAT" in stem)!=expand or "_LUT_" not in stem or ("_G_" not in stem if expand or subtitle else not stem.endswith("_G")) or ("_STR80" in stem)!=plate or ("_FG_" in stem)!=(plate or digital) or ("_FG_DG55" in stem)!=digital or "_CC_" in stem or (stem.endswith("_SUB") or "_SUB_" in stem)!=subtitle:
        raise ValueError("output name differs")
    for info,ps in ((before,sp),(after,dp)):
        video=next(t for t in sm.packet_timeline(info,ps) if t[0]=="video")
        if len(video[1])!=int(sm.video(info)["nb_read_frames"]) or any(y<=x for x,y in zip(video[1],video[1][1:])):
            raise ValueError("video packet count/PTS differs")
    return dict(sm.verify_packets(before,after,sp,dp),geometry="PASS",signal="PASS",frames="PASS",codec="PASS")

def self_test():
    wrapper=(rb.HERE/"Run_R16cAdapter.ps1").read_text(encoding="utf-8-sig")
    m=re.search(r"\[ValidateSet\(([^)]*)\)\]\[string\]\$ExpectRoute",wrapper)
    assert m and tuple(re.findall(r"'([^']+)'",m.group(1)))==ROUTES
    for route,index in PLAN:
        _,h,matrix,trc,levels,pix,sar,_=CASES[index]
        a=dict(codec_type="video",index=0,width=720,height=h,nb_read_frames="2",time_base="1/25",
               sample_aspect_ratio=sar.replace("/",":"),pix_fmt=pix,color_space=matrix,color_primaries=matrix,color_transfer=trc,color_range=levels)
        expand=route.endswith("-expand")
        plate="-plate" in route
        digital="-digital" in route
        subtitle="-sub" in route
        w,hh=geometry(a,True) if expand else (720,h)
        b=dict(a,width=w,height=hh,sample_aspect_ratio="1:1" if expand else a["sample_aspect_ratio"],pix_fmt="yuv420p10le",codec_name="hevc",field_order="progressive")
        ps=[dict(stream_index=0,pts=i,dts=i) for i in range(2)]
        stem="input_HEVC"+("_FG_PLATE_STR80" if plate else "_FG_DG55" if digital else "")+"_LUT_warm_75_G"+("_SUB" if subtitle else "")+("_FILMCLASSIC35D_EXPNAT" if expand else "")
        name=stem+".mkv"
        assert validate({"streams":[a]},{"streams":[b]},ps,ps,route,name)["signal"]=="PASS"
        if subtitle:
            for fake in (name.replace("_SUB","_SUBTITLE"),name.replace("_SUB","")):
                try:validate({"streams":[a]},{"streams":[b]},ps,ps,route,fake)
                except ValueError:pass
                else:raise AssertionError("invalid subtitle token accepted "+route)
        else:
            try:validate({"streams":[a]},{"streams":[b]},ps,ps,route,stem+"_SUB.mkv")
            except ValueError:pass
            else:raise AssertionError("unexpected subtitle accepted "+route)
        for bad,badname in ((dict(b,color_space="bt709"),name),(dict(b,width=w+2),name),(b,name.replace("_G","_C")),(b,name.replace("_STR80","_STR50") if plate else name.replace("_LUT_","_FG_PLATE_STR80_LUT_")),(b,name.replace("_EXPNAT","") if expand else stem+"_EXPNAT.mkv")):
            try:validate({"streams":[a]},{"streams":[bad]},ps,ps,route,badname)
            except ValueError:pass
            else:raise AssertionError("R16c invalid output accepted "+route)
    print("PASS R16c final validator and route dispatch contracts")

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

# Bind retained L3 evidence to the actual original T9K6 candidate.
RESUME_SHA="a65ee9084f7fbb797ab9cb8e9eab105dab13088300e99d3f2cd8fb43053b6035"
ACCEPTED_IDS=tuple(ROUTES[i]+"-"+CASES[j][0] for i,j in ((0,0),(1,1),(5,0),(6,1),(7,0),(7,1)))
EVIDENCE=("runtime.log","source_probe.json","output_probe.json","source_packets.json","output_packets.json")

def read_prior_acceptance(archive,commit,hashes):
    if rb.sha256(archive)!=RESUME_SHA:raise ValueError("prior result SHA256 differs")
    with zipfile.ZipFile(archive) as z:
        if z.testzip() is not None:raise ValueError("prior ZIP CRC differs")
        old=json.loads(z.read("summary.json"))
        if old["commit"]!=commit or old["hashes"]!=hashes:raise ValueError("prior EXE/tool/asset fingerprints differ")
        rows={r["case_id"]:r for r in old["cases"] if r.get("status")=="PASS"}
        if set(rows)!=set(ACCEPTED_IDS):raise ValueError("prior accepted case set differs")
        identities=set()
        for cid,row in rows.items():
            if any(row.get(k)!="PASS" for k in ("status","automatic","visual")):raise ValueError("prior acceptance incomplete")
            index=0 if cid.endswith(CASES[0][0]) else 1
            if row["fixture"]["sha256"]!=RETAINED[index]:raise ValueError("prior fixture fingerprint differs")
            def data(name):return json.loads(z.read(cid+"/"+name+".json"))
            name=row["output"].replace("\\\\","/").rsplit("/",1)[-1]
            evidence=validate(data("source_probe"),data("output_probe"),data("source_packets"),data("output_packets"),row["route"],name)
            if evidence!=row["media"]:raise ValueError("prior media evidence differs")
            log=z.read(cid+"/runtime.log").decode("utf-8",errors="replace")
            if "[RL R16b] actual prepared graph PASS: "+row["route"] not in log:raise ValueError("prior graph evidence missing")
            identity=re.search(r"^GPU=(.+?) DRIVER=(\S+)",log,re.M)
            if not identity:raise ValueError("prior GPU identity missing")
            identities.add(identity.groups())
        if len(identities)!=1:raise ValueError("prior GPU identities differ")
        return rows,identities.pop()

def retain_prior(archive,commit,hashes,root):
    rows,identity=read_prior_acceptance(archive,commit,hashes)
    import subprocess
    proc=subprocess.run(["nvidia-smi.exe","--query-gpu=name,driver_version","--format=csv,noheader"],capture_output=True,text=True,check=True,timeout=15)
    current={tuple(x.strip() for x in line.split(",",1)) for line in proc.stdout.splitlines() if "," in line}
    if identity not in current:raise ValueError("prior GPU/driver fingerprint differs")
    with zipfile.ZipFile(archive) as z:
        for cid,row in rows.items():
            for name,digest in ((row["output"],row["output_sha256"]),(row["fixture"]["source"],row["fixture"]["sha256"])):
                if not Path(name).is_file() or rb.sha256(Path(name))!=digest:raise ValueError("prior accepted output/source missing or changed: "+name)
            for filename in EVIDENCE:
                dest=root/cid/filename;dest.parent.mkdir(parents=True,exist_ok=True)
                dest.write_bytes(z.read(cid+"/"+filename))
            row.update(reused_acceptance=True,prior_archive_sha256=RESUME_SHA)
    return rows

def main():
    p=argparse.ArgumentParser()
    p.add_argument("--self-test",action="store_true")
    p.add_argument("--candidate",type=Path)
    p.add_argument("--ffmpeg",type=Path)
    p.add_argument("--proof",type=Path)
    p.add_argument("--out",type=Path)
    p.add_argument("--plate",type=Path)
    p.add_argument("--ui-driver",type=Path,required=False)
    p.add_argument("--resume",type=Path)
    p.add_argument("--ui-proof",type=Path)
    a=p.parse_args()
    if a.self_test:self_test();return 0
    if any(getattr(a,k) is None for k in ("candidate","ffmpeg","proof","out","plate")):p.error("missing runtime paths")
    out=a.out.resolve()
    root=out/("Results_RL_R16c_"+uuid.uuid4().hex[:12]);root.mkdir(parents=True)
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
        retained=retain_prior(a.resume.resolve(strict=True),summary["commit"],summary["hashes"],root) if a.resume is not None else {}
        if retained:
            summary["resume_archive_sha256"]=RESUME_SHA
            summary["resume_adapter_sha256"]=rb.sha256(rb.HERE/"RouteRuntimeAdapter.cs")
        for route,index in PLAN:
            cid=route+"-"+CASES[index][0]
            if cid in retained:
                print("RETAINED PASS (no encoding or playback):",cid,flush=True)
                summary["cases"].append(retained[cid]);results[(route,index)]="PASS";continue
            row={"case_id":cid,"route":route,"status":"NOT_RUN","visual":"NOT_RUN"}
            summary["cases"].append(row)
            if "-digital-sub" in route and results.get((ROUTES[1],1) if route.endswith("-expand") else (ROUTES[0],0))!="PASS":
                row["reason"]="dependent Digital Grain baseline not accepted";continue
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
                argv=[rb.powershell_path(),"-NoProfile","-STA","-ExecutionPolicy","Bypass","-File",rb.HERE/"Run_R16cAdapter.ps1","-Exe",exe,"-Root",isolated,"-InputFile",src,"-Ffmpeg",ffmpeg,"-ExpectRoute",route,"-Lut",lut]
                if "-plate" in route:argv+=["-Plate",plate]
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
                row["visual"]=review_output(cid+" (check colors, levels, geometry, grain, motion and both subtitle cues if enabled)",output,opener=strict_open if os.name=="nt" else None,confirm=yes_no)
                row["status"]="PASS" if row["visual"]=="PASS" else "FAIL"
            except KeyboardInterrupt:cancel.set();row["reason"]="cancelled";break
            except Exception as exc:row["reason"]=repr(exc)
            finally:results[(route,index)]=row["status"]
        # Independent UI group: actual production WinForms four-strength renderer.
        ui={"case_id":"BT601-LUT-UI","route":"lut-ui","status":"NOT_RUN","visual":"NOT_RUN"}
        summary["cases"].append(ui)
        if a.ui_driver is not None and not cancel.is_set():
            try:
                driver=a.ui_driver.resolve(strict=True)
                ui_proof=proof
                if a.ui_proof is not None:
                    ui_proof=dict(line.split("=",1) for line in a.ui_proof.read_text(encoding="ascii").splitlines() if "=" in line)
                    if ui_proof.get("OriginalGitCommit")!=summary["commit"] or ui_proof.get("OriginalExecutableSHA256","").lower()!=summary["hashes"]["exe"]:
                        raise ValueError("UI resume proof is not bound to the accepted candidate")
                    shutil.copy2(a.ui_proof,root/"UI_RESUME_PROOF.txt")
                if rb.sha256(driver)!=ui_proof.get("R16cUiDriverSHA256","").lower():raise ValueError("UI driver SHA256 mismatch")
                ui["driver_sha256"]=rb.sha256(driver)
                if 1 not in fixtures:fixtures[1]=get_fixture(1,out,assets,ffmpeg,ffprobe,cancel)
                source=fixtures[1][0]
                case=root/"BT601-LUT-UI";case.mkdir()
                homes=[exe.parent,Path(r"E:\EnCoder\FilmGrain_Studio")]
                home=next((h for h in homes if (h/"FilmGrain_Config.default.ini").is_file() and (h/"Lang").is_dir()),None)
                if home is None:raise ValueError("Existing FGS runtime Lang/default INI not found")
                grav=Path(r"E:\EnCoder\FFMpeg\grav1synth\grav1synth.exe")
                ini=home/"FilmGrain_Config.ini"
                if ini.is_file():
                    for line in ini.read_text(encoding="utf-8-sig",errors="replace").splitlines():
                        if line.partition("=")[0].strip().upper()=="GRAV1SYNTH":
                            candidate=Path(line.partition("=")[2].strip().strip('"'))
                            if candidate.is_file():grav=candidate
                if not grav.is_file():raise ValueError("Existing grav1synth startup dependency not found")
                app=case/"Isolated FGS & ( ) ^ % !";app.mkdir()
                production=app/"FilmGrain_Studio.exe";shutil.copy2(exe,production);shutil.copy2(driver,app/driver.name)
                shutil.copy2(home/"FilmGrain_Config.default.ini",app);shutil.copytree(home/"Lang",app/"Lang")
                ui["process"]=rb.run_process([app/driver.name,production,source,ffmpeg,grav,lut,case/"ui.log"],app,case/"process.log",840,cancel)
                log=(case/"ui.log").read_text(encoding="utf-8",errors="replace")
                if ui["process"]["status"]!="PASS" or "PASS R16c actual GPU Normalized four-strength UI" not in log:raise ValueError("UI did not pass")
                ui.update(status="PASS",visual="PASS")
            except Exception as exc:ui.update(status="FAIL",reason=repr(exc))
        states=[r["status"] for r in summary["cases"]]
        summary["status"]="PASS" if len(states)==len(PLAN)+1 and all(s=="PASS" for s in states) else "PARTIAL" if "PASS" in states else "FAIL"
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
