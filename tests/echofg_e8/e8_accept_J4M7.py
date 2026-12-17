# SPDX-License-Identifier: MIT
"""E8 real FGS production selection, hardware decode and upstream tone mapping."""
from pathlib import Path
from fractions import Fraction
import os,sys,subprocess,shutil,json,re,uuid,threading,zipfile,traceback
HERE=Path(__file__).resolve().parent
if not (HERE/"route_benchmark.py").is_file():sys.path.insert(0,str(HERE.parent/"route_liberation"))
import route_benchmark as rb
import runtime_smoke as sm
from r15_expand import probe,packets,write
from r13_hdr_expand import check_clock,strict_open,yes_no
from runtime_batch import review_output
from r04_digital_batch import clip
FF=Path(r"E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe")
FGS=Path(r"E:\EnCoder\FilmGrain_Studio")
MEDIA=Path(r"H:\Tester & ( ) ^ % ! -=\Benchmark")
CASES=(("HWD_SDR","hwd","1080p SDR 50 RateUnknown 28s H264.ts","bt709"),
       ("HWD_HLG","hwd","1080p HLG 50 30s HEVC.mp4","arib-std-b67"),
       ("HLG_to_SDR","upstream","1080p HLG 50 30s HEVC.mp4","bt709"))
def need(ok,msg):
    if not ok:raise ValueError(msg)
def read(p):return p.read_text(encoding="utf-8-sig",errors="replace")
def evidence(log,variant):
    need("[E8] prepared production graph PASS" in log and "PASS E8 actual production execution" in log,"Production graph/execution marker missing")
    name="EchoProducer" if variant=="hwd" else "EchoDropIn"
    need(re.search(r"starting pipe: .*"+name+r"\.exe -> ",log,re.I),"Actual producer missing")
    need("encoder_exit=0 producer_exit=0" in log,"Pipe exit evidence missing")
    rows=re.findall(r"ECHO_STATS=(\{[^\r\n]+\})",log)
    need(len(rows)==1,"Native interpolation statistics missing")
    out={"native":json.loads(rows[0])}
    if variant=="hwd":
        m=re.search(r"decode_requested=(cuda|d3d11va) surface=(nv12|p010le)",log)
        need(m and "decoder_exit=0 interpolation_exit=0" in log,"Explicit HWD request or exit missing")
        fmt="cuda" if m[1]=="cuda" else "d3d11"
        need(re.search(r"Format "+fmt+r" chosen by get_format",log,re.I),"Actual hardware format selection missing")
        out.update(backend=m[1],surface=m[2])
    else:
        need("[R08b] HDR to SDR Y4M -> EchoFG -> AV1" in log,"Upstream Y4M route not executed")
    return out
def hashes(ff,inp,backend,surface,pix,folder):
    result={}
    for mode in ("cpu","hwd"):
        hw=[] if mode=="cpu" else ["-hwaccel",backend,"-hwaccel_output_format","cuda" if backend=="cuda" else "d3d11"]
        vf=("" if mode=="cpu" else "hwdownload,format="+surface+",")+"format="+pix
        path=folder/(mode+"_frames.txt")
        args=[ff,"-hide_banner","-nostdin","-v","debug","-xerror",*hw,"-i",inp,"-map","0:v:0","-an","-sn","-dn","-vf",vf,"-fps_mode","passthrough","-c:v","rawvideo","-threads:v","1","-f","framemd5",path]
        with (folder/(mode+"_decode.log")).open("wb") as f:
            subprocess.run([str(x) for x in args],stdout=f,stderr=subprocess.STDOUT,check=True,timeout=180)
        result[mode]=[s.rsplit(",",1)[-1].strip() for s in read(path).splitlines() if s and not s.startswith("#")]
    need(result["cpu"] and result["cpu"]==result["hwd"],"CPU/HWD decoded frame payload differs")
    return {"frames":len(result["cpu"]),"exact_match":True}
def validate(kind,variant,tr,before,after,sp,dp,log):
    s,o=sm.video(before),sm.video(after)
    ev=evidence(log,variant);n=ev["native"]
    need((s["width"],s["height"])==(o["width"],o["height"]),"Geometry changed")
    need(o.get("codec_name")==("hevc" if variant=="hwd" else "av1") and o.get("pix_fmt")=="yuv420p10le","Output codec/Main10 differs")
    tags={"color_range":"tv","color_space":"bt709" if tr=="bt709" else "bt2020nc","color_primaries":"bt709" if tr=="bt709" else "bt2020","color_transfer":tr}
    actual={k:o.get(k) for k in tags}
    if kind=="HWD_SDR":
        # Missing SDR metadata follows the existing FGS BT.709/TV default;
        # record it separately rather than claiming explicit bitstream tags.
        need(all(actual[k]==v or actual[k] in (None,"","unknown","unspecified") for k,v in tags.items()),"SDR signal conflict: "+repr(actual))
    else:need(actual==tags,"Output signal differs: "+repr(actual))
    ev["output_tags"]=actual
    if variant=="hwd":need(ev["surface"]==("nv12" if kind=="HWD_SDR" else "p010le"),"Unexpected decoded hardware surface")
    track=next(t for t in sm.packet_timeline(after,dp) if t[0]=="video")
    need(n["input_frames"]==int(s["nb_read_frames"]),"Source decode frame count differs")
    need(n["output_frames"]==2*n["input_frames"]-1==len(track[1])==int(o["nb_read_frames"]),"Interpolated frame count differs")
    need(n["generated_frames"]>0,"No generated frames")
    target=2*Fraction(s["avg_frame_rate"])
    ev["clock"]=check_clock(track[1],[Fraction(i)/target for i in range(len(track[1]))],track[3])
    ev["packets"]=sm.verify_r03_packets(before,after,sp,dp,None)
    return ev
def main():
    if sys.argv[1:]==["--self-test"]:
        s="[E8] prepared production graph PASS\nPASS E8 actual production execution\nstarting pipe: C:\\EchoProducer.exe -> ffmpeg.exe\nencoder_exit=0 producer_exit=0\ndecode_requested=cuda surface=nv12\nFormat cuda chosen by get_format\ndecoder_exit=0 interpolation_exit=0\nECHO_STATS={\"input_frames\":10}"
        assert evidence(s,"hwd")["backend"]=="cuda"
        try:evidence(s.replace("Format cuda chosen by get_format","Format yuv420p chosen by get_format"),"hwd")
        except ValueError:pass
        else:raise AssertionError("Software fallback accepted")
        print("PASS E8 result parser (GPU NOT_RUN)");return 0
    root=HERE/("Results_EchoFG_E8_"+uuid.uuid4().hex[:8]);root.mkdir()
    summary={"status":"FAIL","cases":[],"scope":"actual E8 internal producer selection, no test-only producer replacement"}
    cancel=threading.Event()
    try:
        exe=HERE/"FilmGrain_Studio_E8_J4M7.exe"
        manifest=json.loads(read(HERE/"E8_MANIFEST.json"))
        for name,expected in manifest["files"].items():need(rb.sha256(HERE/name)==expected,"File hash mismatch: "+name)
        summary["manifest"]=manifest
        ff=FF.resolve(strict=True);fp=ff.with_name("ffprobe.exe")
        svp=(FGS/"_OpenSVPFlow").resolve(strict=True)
        need(shutil.disk_usage(root).free>=4*1024**3,"Need 4 GiB scratch")
        media=MEDIA if MEDIA.is_dir() else Path(r"H:\Tester\Benchmark")
        summary["hashes"]={"ffmpeg":rb.sha256(ff),"ffprobe":rb.sha256(fp)}
        for kind,variant,name,tr in CASES:
            folder=root/kind;folder.mkdir()
            row={"case":kind,"variant":variant,"status":"FAIL","visual":"NOT_RUN"};summary["cases"].append(row)
            try:
                if kind=="HWD_HLG" and summary["cases"][0]["status"]!="PASS":row.update(status="NOT_RUN",reason="HWD SDR gate failed");continue
                source=media/name
                if not source.is_file():row.update(status="NOT_RUN",reason="Known source unavailable");continue
                print("Running",kind,flush=True)
                row.update(source=str(source),source_sha256=rb.sha256(source))
                workspace=folder/"isolated & ( ) ^ % ! \u4e2d\u6587"
                workspace.mkdir()
                shutil.copytree(HERE/"_EchoFG",workspace/"_EchoFG")
                inp=workspace/"input.mkv";clip(source,inp,ff)
                before=probe(inp,fp);sp=packets(inp,fp)
                write(folder/"source_probe.json",before);write(folder/"source_packets.json",sp)
                row["fixture_sha256"]=rb.sha256(inp)
                args=[rb.powershell_path(),"-NoProfile","-STA","-ExecutionPolicy","Bypass","-File",HERE/"Run_E8Runtime.ps1",
                      "-Exe",exe,"-Root",workspace,"-InputFile",inp,"-Ffmpeg",ff,"-SvpRoot",svp,"-Variant",variant]
                log_path=folder/"runtime.log"
                row["process"]=rb.run_process(args,folder,log_path,1000,cancel)
                log=read(log_path)
                outputs=list((workspace/"output").glob("*.mkv"))
                if len(outputs)==1:
                    output=outputs[0];row.update(output=str(output),output_sha256=rb.sha256(output))
                    after=probe(output,fp);dp=packets(output,fp)
                    write(folder/"output_probe.json",after);write(folder/"output_packets.json",dp)
                need(row["process"]["status"]=="PASS" and len(outputs)==1,"Production execution failed; inspect runtime.log")
                row["evidence"]=validate(kind,variant,tr,before,after,sp,dp,log)
                if variant=="hwd":
                    ev=row["evidence"];pix="yuv420p" if kind=="HWD_SDR" else "yuv420p10le"
                    ev["decoded_frame_hashes"]=hashes(ff,inp,ev["backend"],ev["surface"],pix,folder)
                row["automatic"]="PASS"
                row["visual"]=review_output(kind,output,opener=strict_open if os.name=="nt" else None,confirm=yes_no)
                row["status"]="PASS" if row["visual"]=="PASS" else "FAIL"
            except KeyboardInterrupt:
                cancel.set();row["reason"]="cancelled";break
            except Exception as e:row.update(error=repr(e),traceback=traceback.format_exc())
            finally:write(root/"summary.json",summary)
        states=[c["status"] for c in summary["cases"]]
        summary["status"]="PASS" if len(states)==len(CASES) and all(s=="PASS" for s in states) else "PARTIAL" if "PASS" in states and "FAIL" not in states else "FAIL"
    except Exception as e:summary.update(error=repr(e),traceback=traceback.format_exc())
    finally:
        write(root/"summary.json",summary)
        archive=root.with_suffix(".zip")
        with zipfile.ZipFile(archive,"w",zipfile.ZIP_DEFLATED) as z:
            for p in [root/"summary.json"]+[p for c in summary["cases"] for p in (root/c["case"]).glob("*") if p.is_file() and p.suffix in (".log",".json",".txt")]:
                z.write(p,p.relative_to(root))
        print("STATUS="+summary["status"]+"\nRESULTS="+str(archive),flush=True)
    return 0 if summary["status"]=="PASS" else 1
if __name__=="__main__":sys.exit(main())
