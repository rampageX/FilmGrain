# SPDX-License-Identifier: MIT
# E6 acceptance: single-file producer, explicit cadence, no shell, timeline and HLG.
from pathlib import Path
from fractions import Fraction
import hashlib,json,subprocess,sys,uuid,zipfile,traceback,re,os,shutil,time
import DropInTest_C9T2 as e5
ROOT=Path(__file__).resolve().parent
FF=e5.FF
FP=FF.with_name("ffprobe.exe")
MEDIA=e5.MEDIA
EXE=ROOT/"EchoProducer.exe"

def need(ok,msg):
    if not ok:raise RuntimeError(msg)
def run(args,log,inp=None,out=None):
    e5.run(args,log,inp,out)
def txt(p):return p.read_text(encoding="utf-8",errors="replace")
def probe(p):
    q=subprocess.run([str(FP),"-v","error","-show_streams","-show_format","-of","json",str(p)],capture_output=True,check=True,timeout=60)
    return json.loads(q.stdout)
def stream(p,kind):
    return next(s for s in probe(p)["streams"] if s["codec_type"]==kind)
def stats(log):
    s=txt(log);m=re.findall(r"ECHO_STATS=(\{[^\r\n]+\})",s)
    need(len(m)==1 and "decoder_exit=0 interpolation_exit=0" in s,"Incomplete producer statistics")
    return json.loads(m[0])
def ffpre():return [FF,"-hide_banner","-nostdin","-v","error","-xerror","-y"]
def decode(src,rate,policy,pix,range):
    r=str(rate);vf=f"settb=expr={rate.denominator}/{rate.numerator},setpts=N" if policy=="indexed" else f"setpts=PTS-STARTPTS,fps=fps={r}:round=near:eof_action=pass"
    return ffpre()+["-i",src,"-map","0:v:0","-an","-sn","-dn","-vf",vf,"-r",r,"-fps_mode","cfr","-pix_fmt",pix,"-color_range",range,"-strict","-1","-f","yuv4mpegpipe","-"]
def args(src,rate,target,sig,range,depth,policy):
    return [EXE,FF,src,rate.numerator,rate.denominator,target.numerator,target.denominator,sig,range,depth,policy,10,2]
def make_fixture(folder,vfr):
    raw=folder/"input.y4m";src=folder/"源 视频 & ( ) ^ % ! -=.mkv"
    e5.create_synthetic(raw,8,False,Fraction(24),False)
    # 12 frames, 24 fps, with 4 additional ticks after frame 6 for VFR.
    # Video starts 250 ms after audio; preserve the source timeline in MKV.
    vf="settb=expr=1/24,setpts=N+6"+("+4*gte(N\\,6)" if vfr else "")
    run(ffpre()+["-f","yuv4mpegpipe","-i",raw,"-f","lavfi","-i","sine=frequency=440:sample_rate=48000:duration=1",
                "-map","0:v:0","-map","1:a:0","-vf",vf,"-fps_mode:v","passthrough","-enc_time_base:v","1/24",
                "-c:v","ffv1","-level",3,"-c:a","pcm_s16le","-color_range","tv","-colorspace","bt709",
                "-color_primaries","bt709","-color_trc","bt709",src],folder/"fixture.log")
    raw.unlink();return src
def timeline(src,out,folder,target):
    v=stream(src,"video");a=stream(src,"audio")
    common=min(float(v["start_time"]),float(a["start_time"]))
    vd=float(v["start_time"])-common
    need(abs(vd-.25)<.003,"Fixture source offset not 250ms")
    mux=folder/"timeline.mkv"
    # Emulate the shared FGS consumer boundary: restore source video delay once;
    # independently align original audio to common origin, preserve its samples.
    run(ffpre()+["-copyts","-itsoffset",f"{vd:.9f}","-f","yuv4mpegpipe","-i",out,
                 "-itsoffset",f"{-common:.9f}","-i",src,"-map","0:v:0","-map","1:a:0",
                 "-c:v","ffv1","-level",3,"-c:a","copy","-fps_mode:v","passthrough",
                 "-enc_time_base:v",f"{target.denominator}/{target.numerator}",mux],folder/"mux.log")
    vo=stream(mux,"video");ao=stream(mux,"audio");actual=float(vo["start_time"])-float(ao["start_time"])
    need(abs(actual-vd)<=float(1/target)+.002,"Restored A/V start offset exceeds one target tick")
    pcm=[]
    for i,p in enumerate((src,mux)):
        dest=folder/f"audio_{i}.pcm"
        run(ffpre()+["-i",p,"-map","0:a:0","-f","s16le","-c:a","pcm_s16le",dest],folder/f"pcm_{i}.log")
        pcm.append(e5.digest(dest));dest.unlink()
    need(pcm[0]==pcm[1],"Audio PCM changed")
    # Check every presentation timestamp and last-frame end, not only start offset.
    q=subprocess.run([str(FP),"-v","error","-select_streams","v:0","-show_frames","-show_entries","frame=best_effort_timestamp_time,duration_time","-of","json",str(mux)],capture_output=True,check=True,timeout=60)
    pts=[float(x["best_effort_timestamp_time"]) for x in json.loads(q.stdout)["frames"]]
    count=sum(1 for _ in e5.iter_frames(out));need(len(pts)==count,"Mux output count changed")
    err=max(abs((p-pts[0])-float(Fraction(i,1)/target)) for i,p in enumerate(pts))
    need(err<=.002,"Non-CFR muxed timestamps")
    mux.unlink()
    return {"source_video_delay_s":vd,"output_video_delay_s":actual,"output_pts_max_error_s":err,"audio_pcm_exact":True,"output_frames":count,"clock_scope":"standalone consumer emulation, not FGS integration"}
def test_fixture(folder,vfr):
    src=make_fixture(folder,vfr)
    rate,target=Fraction(24),Fraction(60);policy="vfr" if vfr else "indexed"
    ref=folder/"reference.y4m";out=folder/"output.y4m"
    run(decode(src,rate,policy,"yuv420p","tv"),folder/"reference.log",out=ref)
    n=sum(1 for _ in e5.iter_frames(ref))
    # With eof_action=pass the last partial input tick may be rounded up.
    # The independently decoded reference fixes the exact GPU contract.
    need(n in ((16,17) if vfr else (12,)),f"Unexpected normalized frame count {n}")
    run(args(src,rate,target,"SDR","TV","P8",policy),folder/"producer.log",out=out)
    c=e5.analyze(ref,out,target,False,n)
    native=stats(folder/"producer.log")
    need(native["input_frames"]==n and native["output_frames"]==c["output_frames"],"Producer stats mismatch")
    t=timeline(src,out,folder,target)
    ref.unlink();out.unlink();src.unlink()
    return {"native":native,"contract":c,"timeline":t}
def test_failure(folder):
    # Existing but invalid video: fail promptly, not a successful empty stream.
    src=folder/"bad & ( ) ^ % ! 中文.mkv";src.write_bytes(b"not a video")
    q=subprocess.run(list(map(str,args(src,Fraction(24),Fraction(60),"SDR","TV","P8","indexed"))),capture_output=True,timeout=30)
    (folder/"failure.log").write_bytes(q.stderr)
    need(q.returncode!=0 and not q.stdout,"Failure reported as successful stream")
    src.unlink()
    return {"exit_code":q.returncode,"output_bytes":len(q.stdout)}
def real_hlg(folder):
    src=MEDIA/"1080p HLG 50 30s HEVC.mp4"
    if not src.is_file():return {"status":"NOT_RUN","reason":"Real HLG source missing"}
    s=stream(src,"video")
    need(s.get("pix_fmt")=="yuv420p10le" and s.get("color_transfer")=="arib-std-b67" and s.get("color_space")=="bt2020nc" and s.get("color_primaries")=="bt2020" and s.get("color_range")=="tv" and s.get("chroma_location")=="left","HLG source not eligible")
    need(Fraction(s["avg_frame_rate"])==50,"HLG source rate changed")
    # 4 seconds of real source, 50fps truth, decimate to 25 then interpolate back.
    truth=folder/"Truth_HLG.mkv";low=folder/"input_25.mkv"
    tags=["-color_range","tv","-colorspace","bt2020nc","-color_trc","arib-std-b67","-color_primaries","bt2020","-chroma_sample_location","left"]
    bsf=["-bsf:v","hevc_metadata=video_full_range_flag=0:colour_primaries=9:transfer_characteristics=18:matrix_coefficients=9"]
    codec=["-c:v","hevc_nvenc","-preset","p4","-rc","constqp","-qp","20","-pix_fmt","p010le",*tags,*bsf]
    run(ffpre()+["-i",src,"-map","0:v:0","-frames:v",200,"-an",*codec,truth],folder/"truth.log")
    run(ffpre()+["-i",src,"-map","0:v:0","-vf","select='not(mod(n,2))',settb=expr=1/25,setpts=N","-frames:v",100,"-r","25","-fps_mode","cfr","-an","-pix_fmt","yuv420p10le","-c:v","ffv1","-level","3",*tags,low],folder/"low.log")
    out=folder/"output.y4m";ref=folder/"reference.y4m"
    run(decode(low,Fraction(25),"indexed","yuv420p10le","tv"),folder/"ref.log",out=ref)
    n=sum(1 for _ in e5.iter_frames(ref));need(n==100,"HLG source frame count")
    run(args(low,Fraction(25),Fraction(50),"HLG","TV","P10","indexed"),folder/"producer.log",out=out)
    c=e5.analyze(ref,out,Fraction(50),False,n);native=stats(folder/"producer.log")
    final=folder/"EchoFG_HLG.mkv"
    run(ffpre()+["-f","yuv4mpegpipe","-i",out,"-an",*codec,final],folder/"encode.log")
    m=stream(final,"video")
    need(m.get("color_transfer")=="arib-std-b67" and m.get("color_range")=="tv" and m.get("color_space")=="bt2020nc" and m.get("color_primaries")=="bt2020" and m.get("pix_fmt")=="yuv420p10le","HLG encoding tags changed")
    ref.unlink();out.unlink();low.unlink()
    return {"status":"PASS","native":native,"contract":c,"source":str(src),"output_stream":m,"visual":"NOT_RUN","visual_files":[str(truth),str(final)]}
def selftest():
    assert str(Fraction(24000,1001)*Fraction(5,2))=="60000/1001"
    a=args(Path("中文 & ( ) ^ % !.mkv"),Fraction(24000,1001),Fraction(60000,1001),"PQ","TV","P10","indexed")
    assert len(a)==13 and a[3:7]==[24000,1001,60000,1001]
    assert "passthrough" not in decode(Path("x"),Fraction(24),"indexed","yuv420p","tv")
    print("E6 verifier contract PASS")
def main():
    if sys.argv[1:]==["--self-test"]:selftest();return 0
    root=ROOT/("Results_EchoFG_E6_"+uuid.uuid4().hex[:8]);root.mkdir()
    summary={"status":"FAIL","cases":[],"scope":"E6 producer boundary, CPU decode; no FGS integration"}
    try:
        for proofname,key,exe in (("PRODUCER_CI_PROOF.txt","producer_sha256",EXE),("DROPIN_CI_PROOF.txt","dropin_sha256",ROOT/"EchoDropIn.exe")):
            proof=txt(ROOT/proofname)
            need(e5.digest(exe)==dict(line.split("=",1) for line in proof.splitlines() if "=" in line)[key].lower(),"CI proof mismatch")
            summary[proofname]=proof
        need(FF.is_file() and FP.is_file(),"FFmpeg tools missing")
        need(shutil.disk_usage(root).free>=4*1024**3,"Need 4 GiB scratch")
        cases=[("indexed_CFR",lambda d:test_fixture(d,False)),("normalized_VFR",lambda d:test_fixture(d,True)),("decoder_failure",test_failure),("real_HLG",real_hlg)]
        for name,fn in cases:
            d=root/name;d.mkdir();c={"case":name,"status":"FAIL"};summary["cases"].append(c)
            print("Testing",name,flush=True)
            try:
                c.update(status="PASS",**{}) 
                c.update(fn(d))
            except Exception as exc:c.update(status="FAIL",error=str(exc),traceback=traceback.format_exc())
            print(c["status"],flush=True)
            if len(summary["cases"])==1 and c["status"]=="FAIL":break
        summary["status"]="PASS" if len(summary["cases"])==4 and all(c["status"]=="PASS" for c in summary["cases"]) else "PARTIAL" if len(summary["cases"])==4 and all(c["status"] in ("PASS","NOT_RUN") for c in summary["cases"]) else "FAIL"
    except Exception as exc:summary.update(error=str(exc),traceback=traceback.format_exc())
    finally:
        (root/"summary.json").write_text(json.dumps(summary,ensure_ascii=False,indent=2),encoding="utf-8")
        archive=root.with_suffix(".zip")
        with zipfile.ZipFile(archive,"w",zipfile.ZIP_DEFLATED) as z:
            for p in root.rglob("*"):
                if p.is_file() and p.suffix in (".json",".log",".txt"):z.write(p,p.relative_to(root))
        print("STATUS="+summary["status"]+"\nRESULTS="+str(archive),flush=True)
    return 0 if summary["status"] in ("PASS","PARTIAL") else 1
if __name__=="__main__":sys.exit(main())
