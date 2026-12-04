"""Concentrated AV1 Plate liberation acceptance using the shipping preparation/execution core."""
import argparse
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
import runtime_smoke as sm
from runtime_batch import review_output
from r13_hdr_expand import strict_open, yes_no
from r15_expand import probe, packets, write, pc_fixture_cmd
from r12_mixed_601 import canvas
from r04_digital_batch import clip
from r18_accept_T8K4 import grain_headers

HERE=Path(__file__).resolve().parent
HOME=Path(r"E:\EnCoder\FilmGrain_Studio")
BENCH=Path(r"H:\Tester & ( ) ^ % ! -=\Benchmark")
if not BENCH.is_dir(): BENCH=Path(r"H:\Tester\Benchmark")
FIELDS=("tt","tb","bt","bb")
MISSING=(None,"","unknown","unspecified")
PREFIX="r18-av1-plate-lib-"
# Representative first; gate only combinations of the same underlying route.
GROUPS=(
    (("pq","pq-bars-preview"),),
    (("pq","pq-svp-preview"),),
    (("pq","pq-bars"),("pq","pq-crop-lut"),("pq","pq-crop-resize-lut-sub")),
    (("sdr","sdr-crop-resize-lut-cpu-bilateral-cc-sub"),("sdr","sdr-crop-lut-grade-expand")),
    (("pq","pq-svp"),("pq","pq-svp-lut-expand")),
    (("pq","pq-echo"),("hlg","hlg-echo-lut-expand")),
    (("pq","pq-fruc"),("sdr","sdr-fruc-lut-overlay")),
    (("sdr","sdr-nvai"),("pq","pq-nvai-lut"),("pq","pq-convert-nvai-lut-expand")),
    (("sdr","sdr-nvfruc"),),
    (("pqpc","pq-pc-overlay"),("hlgpc","hlg-pc-expand-lut")),
    (("pq","pq-convert-lut-expand"),("hlg","hlg-convert-overlay")),
    (("field","sdr-bob-cuda"),),
    (("field","sdr-bob-vulkan"),),
    (("field","sdr-bob-w3fdif"),),
    (("sdr4k","sdr-crop-lut-overlay"),),
)
TEMPORAL=("-svp","-echo","-fruc","-nvai","-nvfruc","-bob-")
def need(ok,msg):
    if not ok: raise ValueError(msg)
def header(fp,path):
    p=subprocess.run([str(fp),"-v","error","-show_format","-show_streams","-of","json",str(path)],capture_output=True,check=True,timeout=30,shell=False)
    return json.loads(p.stdout)
def suitable(info,kind):
    v=sm.video(info);trc=v.get("color_transfer");field=v.get("field_order") in FIELDS
    if kind=="field": return field and trc not in ("smpte2084","arib-std-b67")
    if field:return False
    if kind.startswith(("pq","hlg")):
        return trc==("smpte2084" if kind.startswith("pq") else "arib-std-b67") and v.get("color_space")=="bt2020nc" and v.get("color_primaries")=="bt2020" and v.get("color_range") in (("pc",) if kind.endswith("pc") else ("tv","pc"))
    return trc not in ("smpte2084","arib-std-b67") and (kind!="sdr4k" or v["width"]>=3840) and all(v.get(k) in MISSING+("bt709",) for k in ("color_primaries","color_space","color_transfer"))
def pick(fp,kind,explicit=None,ask=True):
    cache=Path(os.environ.get("LOCALAPPDATA",str(HERE)))/"FilmGrainStudio"/"AV1_PlateLib_paths.json"
    try: values=json.loads(cache.read_text(encoding="utf-8"))
    except Exception: values={}
    known={"sdr":"1080p SDR 25 20s H264.mp4","pq":"1080p HDR 59.94 30s HEVC.mkv","hlg":"1080p HLG 50 30s HEVC.mp4","sdr4k":"2160p SDR-Untagged 23.98 110s VP9.mkv"}
    paths=([explicit] if explicit else [])+([Path(values[kind])] if kind in values else [])+([BENCH/known[kind]] if kind in known else [])
    if BENCH.is_dir():paths+=sorted((p for p in BENCH.iterdir() if p.is_file() and p.suffix.lower() in (".mkv",".mp4",".mov",".ts",".m2ts",".avi",".webm",".vob")),key=lambda p:p.stat().st_size)
    def valid(p):
        try:return p.is_file() and suitable(header(fp,p),kind)
        except Exception:return False
    def save(p):
        values[kind]=str(p.resolve())
        try:cache.parent.mkdir(parents=True,exist_ok=True);write(cache,values)
        except OSError:pass
        return p.resolve()
    for p in dict.fromkeys(paths):
        if valid(p):return save(p)
    if not ask or os.name!="nt":return None
    cmd="Add-Type -AssemblyName System.Windows.Forms; [Console]::OutputEncoding=New-Object System.Text.UTF8Encoding($false); $d=New-Object System.Windows.Forms.OpenFileDialog; $d.Title='AV1 Plate: select "+kind+" source'; $d.InitialDirectory=$env:FGS_PLATE_INITIAL; $d.Filter='Video|*.mkv;*.mp4;*.mov;*.ts;*.m2ts;*.avi;*.webm;*.vob|All|*.*'; if($d.ShowDialog() -eq 'OK'){[Console]::WriteLine($d.FileName)}"
    p=subprocess.run([str(rb.powershell_path()),"-NoProfile","-STA","-Command",cmd],capture_output=True,timeout=600,env=dict(os.environ,FGS_PLATE_INITIAL=str(BENCH)),shell=False)
    name=p.stdout.decode("utf-8-sig",errors="replace").strip()
    return save(Path(name)) if name and valid(Path(name)) else None
def source(kind,a,root,ff,fp,sources):
    if kind in sources:return sources[kind]
    original=pick(fp,kind,getattr(a,kind,None),ask=not kind.endswith("pc"))
    if original is None and kind.endswith("pc"):
        ref,before,_,origin=source(kind[:-2],a,root,ff,fp,sources)
        if sm.video(before).get("color_range")=="pc":return ref,before,packets(ref,fp),origin
        target=root/(kind+"_converted.mkv")
        with target.with_suffix(".log").open("wb") as log:
            subprocess.run(pc_fixture_cmd(ref,target,ff,before,"hdr"),stdout=log,stderr=subprocess.STDOUT,timeout=300,check=True,shell=False)
        after=probe(target,fp);need(suitable(after,kind),"PC fixture has wrong signal")
        sources[kind]=(target,after,packets(target,fp),origin);return sources[kind]
    if original is None:raise FileNotFoundError("No appropriate "+kind+" source")
    p=original
    if float(header(fp,p)["format"]["duration"])>10:
        p=root/(kind+"_short.mkv");clip(original,p,ff)
    before=probe(p,fp);need(suitable(before,kind),"Short source signal differs")
    need(0<float(before["format"]["duration"])<=60,"Source duration exceeds test budget")
    sources[kind]=(p,before,packets(p,fp),original);return sources[kind]
def expected_geometry(v,route):
    w,h=v["width"],v["height"]
    if "-resize" in route:
        ratio=Fraction(w,h)*(sm.known_sar(v) or 1)
        even=lambda x:max(2,2*math.floor(x/2+Fraction(1,2)))
        if ratio>=Fraction(1280,720):w,h=1280,min(720,even(Fraction(1280)/ratio))
        else:w,h=min(1280,even(720*ratio)),720
    if "-crop" in route:w,h=(w-16)//2*2,(h-24)//2*2
    return canvas(w,h) if "-expand" in route else (w,h)
def verify_plate_temporal(route,before,after,sp,dp):
    v,o=sm.video(before),sm.video(after)
    a,b=sm.packet_timeline(before,sp),sm.packet_timeline(after,dp)
    av=[t for t in a if t[0]=="video"];bv=[t for t in b if t[0]=="video"]
    aa=[t for t in a if t[0]=="audio"];ba=[t for t in b if t[0]=="audio"]
    need(len(av)==len(bv)==1 and len(aa)==len(ba),"Temporal track topology changed")
    x,y=av[0],bv[0];n,m=int(v["nb_read_frames"]),int(o["nb_read_frames"])
    need(len(x[1])==n and len(y[1])==m and n>0 and m>1,"Decoded/packet frame counts differ")
    target=2*Fraction(v["avg_frame_rate"]);need(target>0,"Invalid target cadence")
    step=1/target;tol=max(Fraction(2,1000),x[3]+y[3])
    src0,dst0=x[1][0],y[1][0]
    need(all(q>p for p,q in zip(y[1],y[1][1:])),"Duplicate/nonincreasing output PTS")
    err=max(abs(p-dst0-i*step) for i,p in enumerate(y[1]))
    need(err<=tol,"Actual target PTS cadence differs: "+str(float(err)))
    if "-bob-" in route:
        need(m==2*n,"Bob frame count differs")
        need(abs((y[1][-1]-dst0)-(x[1][-1]-src0)-step)<=tol,"Bob endpoint differs")
    elif "-fruc" in route:
        # FRUC samples the finite input frame interval. At most one extra output
        # frame beyond 2N is valid only if the actual video EOF supports it.
        def extent(report,rows):
            st=sm.video(report);p=max((p for p in rows if p["stream_index"]==st["index"]),key=lambda p:int(p["pts"]))
            need(int(p.get("duration",0))>0,"Video EOF packet duration missing")
            base=Fraction(st["time_base"])
            return (int(p["pts"])+int(p["duration"]))*base
        end_a,end_b=extent(before,sp)-src0,extent(after,dp)-dst0
        need(m in (2*n-1,2*n,2*n+1) and abs(end_b-end_a)<=step+tol,"FRUC finite video EOF differs: "+str((n,m,float(end_b-end_a))))
    else:
        need(m in (2*n-1,2*n),"Interpolation frame count differs: "+str((n,m)))
        need(abs((y[1][-1]-dst0)-(x[1][-1]-src0))<=2*step+tol,"Interpolation video endpoint differs")
    for u,w in zip(aa,ba):
        need(len(u[1])==len(w[1]) and None not in u[2] and u[2]==w[2],"Copied audio count/payload changed")
        need(all(abs((p-src0)-(q-dst0))<=max(tol,u[3]+w[3]) for p,q in zip(u[1],w[1])),"Copied audio PTS changed")
    return {"packet_timeline":"PASS","audio_packet_hash":"PASS" if aa else "NOT_APPLICABLE",
            "requested_fps":str(target),"reported_fps":o.get("avg_frame_rate"),
            "measured_fps":float((m-1)/(y[1][-1]-dst0)),"max_cadence_pts_error_seconds":float(err),
            "video_last_pts_delta_seconds":float((y[1][-1]-dst0)-(x[1][-1]-src0))}
def validate(route,before,after,sp,dp,log,name,recovered_preview=False):
    v,o=sm.video(before),sm.video(after)
    need(o.get("codec_name")=="av1" and o.get("pix_fmt") in ("yuv420p10le","p010le"),"AV1 Main10 required")
    need(expected_geometry(v,route)==(o["width"],o["height"]),"Geometry differs: expected "+str(expected_geometry(v,route)))
    want={k:v.get(k) if v.get(k) not in MISSING else "bt709" for k in ("color_space","color_primaries","color_transfer")}
    want["color_range"]=sm.sdr_grade_range(v) if v.get("color_transfer") not in ("smpte2084","arib-std-b67") else v["color_range"]
    if "-convert" in route:want=dict(color_range="tv",color_space="bt709",color_primaries="bt709",color_transfer="bt709")
    need(all(o.get(k)==x for k,x in want.items()),"Output signal differs: "+str(want))
    n,m=int(v["nb_read_frames"]),int(o["nb_read_frames"])
    if any(x in route for x in TEMPORAL):
        ev=verify_plate_temporal(route,before,after,sp,dp);
        if "-echo" in route:
            rows=re.findall(r"ECHO_STATS=(\{[^\r\n]+\})",log)
            need(len(rows)==1,"EchoFG statistics missing");stats=json.loads(rows[0])
            need(stats["input_frames"]==n and stats["output_frames"]==m and stats["generated_frames"]>0,"EchoFG actual frame evidence differs")
    else:
        need(n==m,"Frame count changed");ev=sm.verify_packets(before,after,sp,dp)
    stem=Path(name).stem
    need("_AV1_" in stem and "_FG_" in stem and "_STR80" in stem and "_GS_" not in stem,"Plate output name differs")
    need(("_EXPNAT" in stem)==("-expand" in route),"Expand output name differs")
    if route.endswith("-preview"):
        marker="[RL PlateLib] actual preview execution PASS: "+PREFIX+route in log
        recovered=(recovered_preview and "Post-run validation passed" in log and "Output already exists:" in log and name in log and "[Process] encoder_exit=0 producer_exit=0" in log)
        need((marker or recovered) and "[Preview] actual_clip_seconds=" in log and "keyframe" in log.lower(),"Actual preview clipping/execution evidence missing")
    else:need("[RL PlateLib] actual prepared graph PASS: "+PREFIX+route in log,"Actual prepared graph marker missing")
    commands=sm.actual_encoder_commands(log,"av1_nvenc")
    need(len(commands)==1 and "blend_vulkan=all_mode=overlay:all_opacity=0.80" in commands[0],"Actual AV1 Plate execution command missing")
    if "-bars" in route:need("drawbox=" in commands[0] and commands[0].index("drawbox=")>commands[0].index("blend_vulkan="),"Actual bars layer missing")
    for key,marker in (("-svp","vspipe.exe"),("-echo","EchoProducer.exe"),("-fruc","fruc_vulkan"),("-nvai","--vpp-nvvfx-framegen"),("-nvfruc","--vpp-fruc"),("-bob-cuda","bwdif_cuda"),("-bob-vulkan","bwdif_vulkan"),("-bob-w3fdif","w3fdif")):
        if key in route:need(marker.lower() in log.lower(),"Requested producer/filter absent: "+marker)
    ev.update(geometry="PASS",signal="PASS",source_frames=n,output_frames=m)
    return ev
def pixel_pair(pair,ff,fp,expected):
    videos=[v for v in probe(pair,fp)["streams"] if v["codec_type"]=="video"]
    need(len(videos)==2 and all((v["width"],v["height"])==expected and int(v["nb_read_frames"])==4 for v in videos),"A/B geometry or frame count differs")
    hashes=[]
    for i in range(2):
        p=subprocess.run([str(ff),"-hide_banner","-v","error","-xerror","-nostdin","-i",str(pair),"-map","0:v:"+str(i),"-c:v","rawvideo","-threads:v","1","-pix_fmt","yuv420p10le","-f","hash","-hash","sha256","-"],capture_output=True,check=True,timeout=60,shell=False)
        hashes.append(p.stdout.decode("ascii").strip())
    need(all(re.fullmatch(r"SHA256=[0-9a-fA-F]{64}",h) for h in hashes) and hashes[0]!=hashes[1],"Plate clean/full decoded pixels are identical or invalid")
    return dict(clean=hashes[0],full=hashes[1],frames=4,status="PASS")
def temporal_self_test():
    # Real regression shape: 481 frames at 19001/317, 961 doubled
    # frames, Matroska reports 120/1 but packet PTS are 119.880.
    rate=Fraction(19001,317);step=1/(2*rate);tb=Fraction(1,100000)
    def report(n,avg):return {"streams":[{"index":0,"codec_type":"video","nb_read_frames":str(n),"avg_frame_rate":avg,"time_base":str(tb)}]}
    def rows(n,dt,origin=0):return [{"stream_index":0,"pts":origin+round(i*dt/tb),"duration":round(dt/tb),"data_hash":"x"} for i in range(n)]
    b,a=report(481,str(rate)),report(961,"120/1");sp,dp=rows(481,1/rate,1700),rows(961,step)
    need(verify_plate_temporal("pq-svp",b,a,sp,dp)["packet_timeline"]=="PASS","Rational PTS oracle")
    need(verify_plate_temporal("pq-fruc",b,report(963,"120/1"),sp,rows(963,step))["packet_timeline"]=="PASS","One bounded FRUC EOF rounding frame")
    for route,after,pack in (("pq-svp",a,rows(961,Fraction(1,120))),("pq-svp",a,dp[:-1]+[dp[-2]]),("pq-fruc",report(964,"120/1"),rows(964,step))):
        try:verify_plate_temporal(route,b,after,sp,pack)
        except ValueError:pass
        else:raise AssertionError("Bad temporal clock/EOF accepted")
def self_test():
    temporal_self_test()
    routes=[r for group in GROUPS for _,r in group]
    need(len(routes)==len(set(routes))==25,"Matrix coverage/unique case identifiers")
    need(expected_geometry({"width":1920,"height":1080,"sample_aspect_ratio":"1:1"},"sdr-crop-resize-lut")== (1264,696),"Resize/crop oracle")
    need(expected_geometry({"width":1920,"height":1080},"pq-bars")== (1920,1080),"Bars canvas")
    print("PASS PlateLib matrix and geometry self-test")
def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--self-test",action="store_true")
    p.add_argument("--candidate",type=Path,default=HERE/"FilmGrain_Studio.exe")
    p.add_argument("--proof",type=Path,default=HERE/"CI_PROOF.txt")
    p.add_argument("--ffmpeg",type=Path,default=Path(r"E:\EnCoder\FFMpeg\git\bin\ffmpeg.exe"))
    p.add_argument("--plate",type=Path,default=Path(r"D:\Film_Grain\1080p\Kodak_Vision3_250D_1920x1080_24fps.mov"))
    p.add_argument("--lut",type=Path,default=HERE/"R28_Reference_LUT.cube")
    p.add_argument("--home",type=Path,default=HOME)
    p.add_argument("--nvenc",type=Path,default=Path(r"E:\EnCoder\FFMpeg\NVEncC"))
    p.add_argument("--out",type=Path,default=HERE)
    p.add_argument("--adapter",type=Path,default=HERE/"RouteRuntimeAdapter.cs")
    p.add_argument("--wrapper",type=Path,default=HERE/"Run_PlateLib_Q4M8.ps1")
    p.add_argument("--resume",type=Path)
    p.add_argument("--resume-summary-hash")
    for kind in ("sdr","pq","hlg","pqpc","hlgpc","field","sdr4k"):p.add_argument("--"+kind,type=Path)
    a=p.parse_args()
    if a.self_test:self_test();return 0
    root=a.out.resolve()/("Results_AV1_PlateLib_"+uuid.uuid4().hex[:12]);root.mkdir(parents=True)
    summary={"schema":1,"status":"FAIL","cases":[]};cancel=threading.Event()
    try:
        exe=a.candidate.resolve(strict=True);ff=a.ffmpeg.resolve(strict=True);fp=ff.with_name("ffprobe.exe").resolve(strict=True)
        plate=a.plate.resolve(strict=True);lut=a.lut.resolve(strict=True)
        proof=dict(line.split("=",1) for line in a.proof.read_text(encoding="utf-8-sig").splitlines() if "=" in line)
        need(rb.sha256(exe)==proof.get("ExecutableSHA256","").lower(),"EXE SHA256 mismatch")
        need(rb.sha256(a.adapter)==proof.get("AdapterSHA256","").lower(),"Adapter SHA256 mismatch")
        if proof.get("WrapperSHA256"):need(rb.sha256(a.wrapper)==proof["WrapperSHA256"].lower(),"Wrapper SHA256 mismatch")
        need(rb.sha256(Path(__file__))==proof.get("RunnerSHA256","").lower(),"Matrix runner SHA256 mismatch")
        summary["commit"]=proof["GitCommit"];shutil.copy2(a.proof,root/"CI_PROOF.txt")
        summary["hashes"]={k:rb.sha256(v) for k,v in (("exe",exe),("ffmpeg",ff),("ffprobe",fp),("plate",plate),("lut",lut))}
        sources={};previous={};oldroot=None
        if a.resume:
            oldroot=a.resume.resolve(strict=True);oldsum=oldroot/"summary.json"
            need(a.resume_summary_hash and rb.sha256(oldsum)==a.resume_summary_hash.lower(),"Prior Results summary hash mismatch")
            old=json.loads(oldsum.read_text(encoding="utf-8"))
            need(old["commit"]=="b18f1f999c8a9c5d801a11c0ab801531519a8c7c" and old["hashes"]["exe"]=="d989bf76cc86b08a93f624593c41672491a81e46bce3d5d79ac76408da2e93e5","Prior accepted source/EXE identity mismatch")
            need(all(old["hashes"][k]==summary["hashes"][k] for k in ("ffmpeg","ffprobe","plate","lut")),"Previous tool/assets changed; do not reuse mixed evidence")
            previous={x["route"]:x for x in old["cases"]}
            need(len(previous)==25 and set(previous)=={PREFIX+r for g in GROUPS for _,r in g},"Prior matrix identity mismatch")
            shutil.copy2(oldsum,root/"prior_summary.json");shutil.copy2(oldroot/"CI_PROOF.txt",root/"prior_CI_PROOF.txt")
            summary["prior_commit"]=old["commit"];summary["prior_summary_sha256"]=a.resume_summary_hash
            # Reuse the exact previously staged short source when still present.
            for item in old["cases"]:
                kind=item["source_kind"]
                if kind in sources or not item.get("source_sha256"):continue
                oldcase=oldroot/item["route"][len(PREFIX):]
                for candidate in oldcase.glob("isolated */input.*"):
                    if candidate.is_file() and rb.sha256(candidate)==item["source_sha256"]:
                        info=probe(candidate,fp)
                        if suitable(info,kind):sources[kind]=(candidate,info,packets(candidate,fp),Path(item["source"]));break
        # Stock border assets may have lazy caches. Work only on a copy.
        border_copy=root/"border_assets"
        try:shutil.copytree(a.home/"Utils"/"_FilmBorders",border_copy)
        except OSError as exc:summary["border_asset_error"]=repr(exc)
        for group in GROUPS:
            gate=True
            for kind,route in group:
                row={"route":PREFIX+route,"source_kind":kind,"status":"NOT_RUN","visual":"NOT_RUN"};summary["cases"].append(row)
                oldrow=previous.get(PREFIX+route)
                case=root/route
                if oldrow and oldrow["status"]=="PASS" and oldrow.get("automatic")=="PASS":
                    # The only production delta is the request-level LUT preview cwd;
                    # it does not change direct encoder stage arguments or output pixels.
                    row.update(oldrow);row["evidence_commit"]=summary["prior_commit"];row["reused"]="PRIOR_PASS"
                    case.mkdir()
                    for evidence in (oldroot/route).iterdir():
                        if evidence.is_file() and evidence.suffix in (".json",".log",".txt"):shutil.copy2(evidence,case/evidence.name)
                    print("Reuse prior accepted:",route,flush=True);continue
                if cancel.is_set() or not gate:row["reason"]="Group representative failed or cancelled";continue
                case.mkdir()
                try:
                    if oldrow and (oldrow.get("process",{}).get("status")=="PASS" or route.endswith("-preview")):
                        oldcase=oldroot/route
                        oldlog=oldcase/"runtime.log"
                        log=oldlog.read_text(encoding="utf-8",errors="replace")
                        candidates=list(oldcase.glob("isolated */output/*.mkv"))
                        if len(candidates)==1:
                            output=candidates[0];isolated=output.parent.parent
                            source_files=list(isolated.glob("preview_source.*" if route.endswith("-preview") else "input.*"))
                            if len(source_files)==1 and (not oldrow.get("output_sha256") or rb.sha256(output)==oldrow["output_sha256"]) and (route.endswith("-preview") or rb.sha256(source_files[0])==oldrow["source_sha256"]):
                                for evidence in oldcase.iterdir():
                                    if evidence.is_file() and evidence.suffix in (".json",".log",".txt"):shutil.copy2(evidence,case/evidence.name)
                                row.update(oldrow);row["status"]="FAIL";row.pop("reason",None);row["output"]=str(output);row["output_sha256"]=rb.sha256(output)
                                row["evidence_commit"]=summary["prior_commit"];row["reused"]="EXISTING_OUTPUT_RECHECK"
                                before=probe(source_files[0],fp);sp=packets(source_files[0],fp);after=probe(output,fp);dp=packets(output,fp)
                                write(case/("actual_clip_probe.json" if route.endswith("-preview") else "source_probe.json"),before)
                                write(case/("actual_clip_packets.json" if route.endswith("-preview") else "source_packets.json"),sp)
                                write(case/"output_probe.json",after);write(case/"output_packets.json",dp)
                                row["media"]=validate(route,before,after,sp,dp,log,output.name,recovered_preview=route.endswith("-preview"))
                                row["grain_headers"]=grain_headers(output,ff,case,False);row["automatic"]="PASS"
                                print("Review existing output (no encode):",route,flush=True)
                                row["visual"]=review_output(route+" (existing output, grain, colour, motion and sync)",output,opener=strict_open if os.name=="nt" else None,confirm=yes_no)
                                row["status"]="PASS" if row["visual"]=="PASS" else "FAIL"
                                if route==group[0][1] and row["status"]!="PASS":gate=False
                                continue
                        print("Existing output or source unavailable; rerun only",route,flush=True)
                    row["evidence_commit"]=summary["commit"]
                    ref,before,sp,origin=source(kind,a,root,ff,fp,sources)
                    row["source"]=str(origin);row["source_sha256"]=rb.sha256(ref)
                    write(case/"source_probe.json",before);write(case/"source_packets.json",sp)
                    isolated=case/"isolated & ( ) ^ % ! 中文";isolated.mkdir();inp=isolated/("input"+ref.suffix)
                    shutil.copy2(ref,inp);need(rb.sha256(inp)==row["source_sha256"],"Isolated input hash mismatch")
                    argv=[rb.powershell_path(),"-NoProfile","-STA","-ExecutionPolicy","Bypass","-File",a.wrapper.resolve(strict=True),"-AdapterSource",a.adapter.resolve(strict=True),"-Exe",exe,"-Root",isolated,"-InputFile",inp,"-Ffmpeg",ff,"-Plate",plate,"-ExpectRoute",PREFIX+route]
                    if "-lut" in route:argv+=["-Lut",lut]
                    if "-svp" in route:argv+=["-SvpRoot",(a.home/"_OpenSVPFlow").resolve(strict=True)]
                    if "-echo" in route:argv+=["-EchoRoot",(a.home/"_EchoFG").resolve(strict=True)]
                    if "-overlay" in route or "-expand" in route:argv+=["-BorderRoot",border_copy.resolve(strict=True)]
                    if "-nvai" in route or "-nvfruc" in route:argv+=["-NvencRoot",a.nvenc.resolve(strict=True)]
                    row["status"]="FAIL";print("Running",route,flush=True)
                    row["process"]=rb.run_process(argv,root,case/"runtime.log",850,cancel)
                    log=(case/"runtime.log").read_text(encoding="utf-8",errors="replace")
                    if "PLATE_CAPABILITY_NOT_RUN:" in log:row["status"]="NOT_RUN";raise ValueError("Hardware/tool capability unavailable")
                    outputs=list((isolated/"output").glob("*.mkv"))
                    if len(outputs)==1:row["output"]=str(outputs[0]);row["output_sha256"]=rb.sha256(outputs[0])
                    need(row["process"]["status"]=="PASS" and len(outputs)==1,"Production execution failed or output missing")
                    output=outputs[0]
                    after=probe(output,fp);dp=packets(output,fp)
                    write(case/"output_probe.json",after);write(case/"output_packets.json",dp)
                    if route.endswith("-preview"):
                        clips=list(isolated.glob("preview_source.*"));need(len(clips)==1,"Actual clipped source evidence missing")
                        before=probe(clips[0],fp);sp=packets(clips[0],fp)
                        write(case/"actual_clip_probe.json",before);write(case/"actual_clip_packets.json",sp)
                    row["media"]=validate(route,before,after,sp,dp,log,output.name)
                    if route in ("pq-crop-lut","sdr-crop-resize-lut-cpu-bilateral-cc-sub"):
                        row["pixel_ab"]=pixel_pair(isolated/"plate_pair.mkv",ff,fp,expected_geometry(sm.video(before),route))
                    row["grain_headers"]=grain_headers(output,ff,case,False)
                    row["automatic"]="PASS"
                    # Inspect the first successful representative of each group and
                    # every visually distinct crop/border/grade/subtitle case.
                    if route==group[0][1] or any(x in route for x in ("-sub","-expand","-overlay","-grade","-bilateral")):
                        row["visual"]=review_output(route+" (grain, image, colour, motion and sync)",output,opener=strict_open if os.name=="nt" else None,confirm=yes_no)
                    row["status"]="FAIL" if row["visual"]=="FAIL" else "PASS"
                except KeyboardInterrupt:cancel.set();row["reason"]="Cancelled"
                except Exception as e:row["reason"]=repr(e)
                if route==group[0][1] and row["status"]!="PASS":gate=False
        states=[r["status"] for r in summary["cases"]]
        summary["status"]="PASS" if states and all(x=="PASS" for x in states) else "FAIL" if "FAIL" in states else "PARTIAL"
    except KeyboardInterrupt:summary["reason"]="Cancelled"
    except Exception as e:summary["reason"]=repr(e)
    finally:
        write(root/"summary.json",summary);archive=root.with_suffix(".zip")
        with zipfile.ZipFile(archive,"w",zipfile.ZIP_DEFLATED) as z:
            for folder in [root]+[root/r for g in GROUPS for _,r in g]:
                if folder.is_dir():
                    for file in folder.iterdir():
                        if file.is_file() and file.suffix in (".json",".log",".txt"):z.write(file,file.relative_to(root))
        print(json.dumps(summary,ensure_ascii=False,indent=2));print("Return:",archive)
    return 0 if summary["status"]=="PASS" else 1
if __name__=="__main__":sys.exit(main())
