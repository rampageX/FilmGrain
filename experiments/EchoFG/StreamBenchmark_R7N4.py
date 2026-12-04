# SPDX-License-Identifier: MIT
"""E3: exact real cut reproduction, planar passthrough and streamed NVENC A/B."""
import argparse
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import time
import traceback
import uuid
import zipfile
from fractions import Fraction
from pathlib import Path

ROOT=Path(__file__).resolve().parent
FGS=Path(r"E:\EnCoder\FilmGrain_Studio")
FFMPEG=Path(r"E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe")
MEDIA=Path(r"H:\Tester & ( ) ^ % ! -=\Benchmark")
KNOWN="1080p SDR 50 RateUnknown 28s H264.ts"
TIMEOUT=480

def digest(p):
    h=hashlib.sha256()
    with p.open("rb") as f:
        for b in iter(lambda:f.read(1024*1024),b""):
            h.update(b)
    return h.hexdigest()

def save(p,x):
    p.write_text(json.dumps(x,ensure_ascii=False,indent=2),encoding="utf-8")

def txt(p):
    return p.read_text(encoding="utf-8",errors="replace")

def ratio(x):
    return str(x.numerator)+"/"+str(x.denominator)

def require(x,msg):
    if not x:
        raise RuntimeError(msg)

def process(args,log):
    args=list(map(str,args))
    with log.open("w",encoding="utf-8") as f:
        f.write(json.dumps(args,ensure_ascii=False)+"\n");f.flush()
        r=subprocess.run(args,stdout=f,stderr=subprocess.STDOUT,timeout=TIMEOUT)
    require(r.returncode==0,f"{log.name}: exit {r.returncode}")

def pipeline(stages,folder,label,dest=None,envs=None):
    """No shell; close parent pipe handles; terminate whole pipeline on failure."""
    stages=[list(map(str,s)) for s in stages]
    save(folder/(label+"_argv.json"),stages)
    procs=[]; handles=[]; start=time.perf_counter()
    try:
        for i,args in enumerate(stages):
            log=(folder/(label+f"_{i}.log")).open("wb");handles.append(log)
            if i==len(stages)-1:
                output=dest.open("wb") if dest else subprocess.DEVNULL
                if dest: handles.append(output)
            else:
                output=subprocess.PIPE
            previous=procs[-1].stdout if procs else None
            child=subprocess.Popen(args,stdin=previous if previous is not None else subprocess.DEVNULL,
                stdout=output,stderr=log,env=(envs or {}).get(i))
            if previous is not None: previous.close()
            procs.append(child)
        for child in reversed(procs):
            child.wait(timeout=max(1,TIMEOUT-(time.perf_counter()-start)))
        require(all(c.returncode==0 for c in procs),f"{label}: exit codes {[c.returncode for c in procs]}")
        return time.perf_counter()-start
    finally:
        for c in procs:
            if c.poll() is None: c.kill()
        for c in procs:
            try: c.wait(timeout=10)
            except subprocess.TimeoutExpired: pass
        for h in handles: h.close()

def probe(fp,p,count=False):
    args=[fp,"-v","error","-select_streams","v:0"]
    if count: args+=["-count_frames"]
    args+=["-show_streams","-of","json",p]
    r=subprocess.run(list(map(str,args)),capture_output=True,check=True,timeout=90)
    return json.loads(r.stdout)["streams"][0]

def rate(s):
    f=Fraction(s["avg_frame_rate"])
    require(0<f<=120,"Invalid FPS")
    return f

def signal(s):
    if s.get("color_range") not in (None,"unknown","tv","unspecified"):
        return None
    if s.get("chroma_location") not in (None,"unknown","unspecified","left"):
        return None
    if s.get("pix_fmt")=="yuv420p10le" and (s.get("color_transfer"),s.get("color_space"),s.get("color_primaries"))==("smpte2084","bt2020nc","bt2020"):
        return "PQ"
    if s.get("pix_fmt")=="yuv420p" and all(s.get(k) in (None,"unknown","unspecified","bt709") for k in ("color_transfer","color_space","color_primaries")):
        return "SDR"
    return None

def geometry(s):
    w,h=s["width"],s["height"]
    require(64<=w<=3840 and 32<=h<=2160 and w%4==0 and h%2==0,"E3 geometry unsupported")
    return w,h

def tags(sig):
    return ["-color_range","tv","-colorspace","bt2020nc" if sig=="PQ" else "bt709",
            "-color_trc","smpte2084" if sig=="PQ" else "bt709",
            "-color_primaries","bt2020" if sig=="PQ" else "bt709","-chroma_sample_location","left"]

def pix(sig):
    return "yuv420p10le" if sig=="PQ" else "yuv420p"

def prefix(ff):
    return [ff,"-hide_banner","-nostdin","-v","warning","-n"]

def raw_args(w,h,f,sig):
    return ["-f","rawvideo","-pixel_format",pix(sig),"-video_size",f"{w}x{h}","-framerate",ratio(f),"-i","-"]

def raw_decode(ff,low,sig):
    return prefix(ff)+["-i",low,"-map","0:v:0","-an","-sn","-dn","-pix_fmt",pix(sig),"-fps_mode","passthrough","-f","rawvideo","-"]

def size(w,h,sig):
    return w*h*3//2*(2 if sig=="PQ" else 1)

def frames(p,stride):
    n,r=divmod(p.stat().st_size,stride)
    require(not r,f"Partial raw frame: {p.name}")
    return n

def stream_args(w,h,sig,cut):
    return [ROOT/"EchoStream.exe",w,h,1,2,sig,10 if sig=="PQ" else 8,cut,2]

def svp_args(root,low,f,sig):
    args=[root/".venv"/"Scripts"/"vspipe.exe","--progress","-c","y4m"]
    params={"input":low,"plugin_dir":root/"Plugins","target_num":(f*2).numerator,
            "target_den":(f*2).denominator,"algo":13,"analyse_profile":"ENCODEGUI",
            "scene_mode":0,"mask_area":100,"speed":"FGS","tuning":"FGS","block_size":"auto",
            "exact":1,"lean":0}
    if sig=="PQ": params.update(hdr10=1,hdr_backend="GPU16")
    for k,v in params.items(): args+=["--arg",f"{k}={v}"]
    return args+[root/"FilmGrain_OpenSVPFlow.vpy","-"]

def stats(log,n):
    matches=re.findall(r"ECHO_STATS=(\{[^\r\n]+\})",txt(log))
    require(len(matches)==1,"Missing stream statistics")
    s=json.loads(matches[0])
    require(s["input_frames"]==n and s["output_frames"]==2*n-1 and s["original_frames"]==n and
            s["generated_frames"]+s["guarded_frames"]==n-1,"Native timeline contract")
    return s

def check_original(src,out,w,h,sig,n,truth_stride=1):
    stride=size(w,h,sig)
    require(frames(out,stride)==2*n-1,"Output count mismatch")
    with src.open("rb") as a,out.open("rb") as b:
        for i in range(n):
            a.seek(i*truth_stride*stride);b.seek(i*2*stride)
            require(a.read(stride)==b.read(stride),f"Original YUV changed at {i}")
    return True

def score(ff,truth,out,w,h,f,sig,folder,label,n):
    # Cut truth has one extra tail frame. Score only n-1 odd frame indices.
    log=folder/(label+"_metrics.log")
    args=[ff,"-hide_banner","-nostdin","-v","info"]
    for path in (truth,out):
        args+=raw_args(w,h,f*2,sig)[:-1]+[path]
    sel=f"select='mod(n,2)*lt(n,{2*n-1})',setpts=N/({float(f)}*TB)"
    results={}
    for metric in ("psnr","ssim"):
        target=folder/(label+"_"+metric+".log")
        statfile=folder/(label+"_"+metric+"_frames.txt")
        graph=f"[0:v]{sel}[a];[1:v]{sel}[b];[a][b]{metric}=shortest=1:stats_file={statfile.name}"
        # Use cwd to keep FFmpeg filter graph free of Windows paths/metacharacters.
        cmd=list(map(str,args+["-filter_complex",graph,"-an","-f","null","-"]))
        with target.open("w",encoding="utf-8") as logf:
            logf.write(json.dumps(cmd,ensure_ascii=False)+"\n");logf.flush()
            proc=subprocess.run(cmd,cwd=folder,stdout=logf,stderr=subprocess.STDOUT,timeout=TIMEOUT)
        require(proc.returncode==0,metric+" failed")
        lines=txt(statfile).splitlines()
        require(len(lines)==n-1,metric+" scored frame count mismatch")
        m=re.findall(r"average:([0-9.]+|inf)" if metric=="psnr" else r"All:([0-9.]+)",txt(target))
        require(m,metric+" aggregate missing")
        results[metric]=m[-1]
    results["scored_frames"]=n-1
    # Specifically record the previous outlier (interpolated output frame 33).
    line=txt(folder/(label+"_psnr_frames.txt")).splitlines()[16]
    m=re.search(r"psnr_avg:([0-9.]+|inf)",line)
    if m: results["cut_frame_33_psnr"]=m.group(1)
    return results

def make_low(ff,source,low,n,f,sig,folder,decimate=False):
    # Explicit lossless low-rate shared clip. Preparation excluded from timing.
    fil=("select='not(mod(n,2))'," if decimate else "")+f"setpts=N/({ratio(f)}*TB)"
    process(prefix(ff)+["-i",source,"-map","0:v:0","-vf",fil,"-frames:v",n,"-r",ratio(f),
            "-an","-sn","-dn","-pix_fmt",pix(sig),"-c:v","ffv1","-level",3,*tags(sig),low],folder/"prepare.log")

def nvenc(ff,input_args,sig,f,out=None):
    args=prefix(ff)+input_args+["-an","-sn","-dn","-c:v","hevc_nvenc","-preset","p4","-rc","constqp","-qp","24",
         "-pix_fmt","p010le" if sig=="PQ" else "yuv420p","-fps_mode","passthrough",*tags(sig),
         "-progress","pipe:2","-nostats"]
    return args+([out] if out else ["-f","null","-"])

def encoded_count(log,n):
    values=re.findall(r"(?m)^frame=\s*(\d+)\s*$",txt(log))
    require(values and int(values[-1])==2*n-1,"NVENC output count mismatch")
    return int(values[-1])

def speed_pair(ff,svp,env,low,w,h,f,sig,n,folder,keep_pq=False):
    echo_cmd=[raw_decode(ff,low,sig),stream_args(w,h,sig,10),
              nvenc(ff,raw_args(w,h,f*2,sig),sig,f*2,folder/"EchoFG_PQ_HEVC.mkv" if keep_pq else None)]
    svp_cmd=[svp_args(svp,low,f,sig),
             nvenc(ff,["-f","yuv4mpegpipe","-i","-"],sig,f*2,folder/"OpenSVPFlow_PQ_HEVC.mkv" if keep_pq else None)]
    # Each measured run includes process and GPU initialization; no raw intermediate.
    e=pipeline(echo_cmd,folder,"echo_encode")
    native=stats(folder/"echo_encode_1.log",n)
    s=pipeline(svp_cmd,folder,"svp_encode",envs={0:env})
    return {"echo_seconds":e,"svp_seconds":s,"echo_fps":encoded_count(folder/"echo_encode_2.log",n)/e,
            "svp_fps":encoded_count(folder/"svp_encode_1.log",n)/s,"ratio":s/e,"echo_native":native,
            "scope":"decode + interpolation + HEVC NVENC; no raw intermediate; includes startup and host transfer"}

def find_sources(fp,media):
    out={}
    for p in sorted(media.iterdir()):
        if not p.is_file() or p.suffix.lower() not in (".mp4",".mkv",".ts",".m2ts",".webm",".mov"): continue
        try:
            s=probe(fp,p);sig=signal(s)
            w,h=geometry(s);f=rate(s)
            if s.get("field_order","unknown") not in ("progressive","unknown"):continue
            if sig=="PQ" and "PQ" not in out: out["PQ"]=(p,s)
            if sig=="SDR" and w==3840 and h==2160 and "4K" not in out: out["4K"]=(p,s)
            if len(out)==2:break
        except (OSError,ValueError,KeyError,IndexError,RuntimeError,subprocess.SubprocessError):continue
    return out

def main():
    ap=argparse.ArgumentParser()
    ap.add_argument("--fgs",type=Path,default=FGS)
    ap.add_argument("--ffmpeg",type=Path,default=FFMPEG)
    ap.add_argument("--benchmark",type=Path,default=MEDIA)
    ap.add_argument("--self-test",action="store_true")
    a=ap.parse_args()
    if a.self_test:
        assert size(1920,1080,"SDR")==3110400 and size(1920,1080,"PQ")==6220800
        assert ratio(Fraction(24000,1001)*2)=="48000/1001"
        assert signal({"pix_fmt":"yuv420p"})=="SDR"
        assert signal({"pix_fmt":"yuv420p10le","color_transfer":"arib-std-b67"}) is None
        print("E3 script contracts PASS")
        return 0
    out=ROOT/("Results_EchoFG_E3_"+uuid.uuid4().hex[:8]);out.mkdir()
    result={"schema":1,"status":"FAIL","cases":[],"scope":"E3 experimental stream, not production"}
    try:
        ff=a.ffmpeg;fp=ff.with_name("ffprobe.exe");svp=a.fgs/"_OpenSVPFlow"
        paths={"ffmpeg":ff,"ffprobe":fp,"stream":ROOT/"EchoStream.exe","vspipe":svp/".venv"/"Scripts"/"vspipe.exe",
               "vpy":svp/"FilmGrain_OpenSVPFlow.vpy","svp1":svp/"Plugins"/"svpflow1_vs.dll","svp2":svp/"Plugins"/"svpflow2_vs.dll"}
        result["tools"]={k:{"path":str(p),"sha256":digest(p)} for k,p in paths.items()}
        proof=txt(ROOT/"STREAM_CI_PROOF.txt");result["ci_proof"]=proof
        require(dict(line.split("=",1) for line in proof.splitlines() if "=" in line)["stream_sha256"].lower()==result["tools"]["stream"]["sha256"],"CI proof mismatch")
        env=os.environ.copy()
        private=svp/"_UserConfig";require(private.is_dir(),"FGS private VapourSynth profile missing")
        env["APPDATA"]=str(private)
        require(a.benchmark.is_dir(),"Benchmark folder missing")
        require(shutil.disk_usage(out).free>=8*1024**3,"Need 8 GiB temporary workspace")
        # Same real truth clip as E1, exact 50 -> 25 -> 50 sequence, no synthetic PQ.
        source=a.benchmark/KNOWN
        case={"name":"real_cut_1080p","status":"FAIL"};result["cases"].append(case)
        folder=out/"real_cut_1080p";folder.mkdir()
        print("Real SDR cut A/B: source 50 fps, test 25 -> 50",flush=True)
        try:
            s=probe(fp,source);case["source"]=str(source);case["source_sha256"]=digest(source)
            w,h=geometry(s);require((w,h)==(1920,1080) and rate(s)==50 and signal(s)=="SDR","Original E1 truth source mismatch")
            f=Fraction(25);n=50;sig="SDR";low=folder/"low.mkv";truth=folder/"truth.yuv"
            process(prefix(ff)+["-i",source,"-map","0:v:0","-frames:v",100,"-an","-pix_fmt",pix(sig),"-f","rawvideo",truth],folder/"truth.log")
            require(frames(truth,size(w,h,sig))==100,"Truth count mismatch")
            make_low(ff,source,low,n,f,sig,folder,True)
            for label,cut in (("echo_off",0),("echo_on",10)):
                raw=folder/(label+".yuv")
                elapsed=pipeline([raw_decode(ff,low,sig),stream_args(w,h,sig,cut)],folder,label,raw)
                native=stats(folder/(label+"_1.log"),n)
                case[label]={"stats":native,"raw_stream_seconds":elapsed,
                             "original_yuv_exact":check_original(truth,raw,w,h,sig,n,2),
                             "metrics":score(ff,truth,raw,w,h,f,sig,folder,label,n)}
                raw.unlink()
            raw=folder/"svp.yuv"
            elapsed=pipeline([svp_args(svp,low,f,sig),prefix(ff)+["-f","yuv4mpegpipe","-i","-","-pix_fmt",pix(sig),"-f","rawvideo","-"]],folder,"svp",raw,{0:env})
            case["svp"]={"raw_stream_seconds":elapsed,"original_yuv_exact":check_original(truth,raw,w,h,sig,n,2),
                         "metrics":score(ff,truth,raw,w,h,f,sig,folder,"svp",n)}
            raw.unlink();truth.unlink()
            case["stream_encode"]=speed_pair(ff,svp,env,low,w,h,f,sig,n,folder)
            low.unlink()
            case["status"]="PASS"
        except Exception as e:
            case["error"]=str(e);case["traceback"]=traceback.format_exc()
        save(out/"summary.json",result)
        # Independent real 4K and PQ tests after the stream core succeeds.
        if case["status"]=="PASS":
            found=find_sources(fp,a.benchmark)
            for name in ("4K","PQ"):
                c={"name":name+"_stream","status":"NOT_RUN"};result["cases"].append(c)
                if name not in found:
                    c["reason"]="No matching existing real source (limited-range left-sited P8 SDR 4K or P10 PQ)"
                    continue
                source,s=found[name];folder=out/(name+"_stream");folder.mkdir()
                c.update(status="FAIL",source=str(source),source_stream=s)
                print("Real",name,"streamed NVENC A/B",flush=True)
                try:
                    w,h=geometry(s);f=rate(s);sig=signal(s)
                    n=min(120,max(24,int(f*5)))
                    low=folder/"low.mkv";make_low(ff,source,low,n,f,sig,folder)
                    low_stream=probe(fp,low,True)
                    require(int(low_stream.get("nb_read_frames",0))==n,"Prepared clip shorter than requested")
                    c["size"]=[w,h];c["fps"]=ratio(f);c["frames"]=n
                    if name=="PQ":
                        # Exact original high-bit-depth YUV contract; no synthetic truth.
                        inp=folder/"input.yuv";raw=folder/"echo.yuv"
                        pipeline([raw_decode(ff,low,sig)],folder,"input",inp)
                        pipeline([raw_decode(ff,low,sig),stream_args(w,h,sig,10)],folder,"echo_p10",raw)
                        c["original_yuv_exact"]=check_original(inp,raw,w,h,sig,n)
                        c["native"]=stats(folder/"echo_p10_1.log",n)
                        inp.unlink();raw.unlink()
                    c["stream_encode"]=speed_pair(ff,svp,env,low,w,h,f,sig,n,folder,keep_pq=name=="PQ")
                    if name=="PQ":
                        for label in ("EchoFG","OpenSVPFlow"):
                            m=probe(fp,folder/(label+"_PQ_HEVC.mkv"))
                            require(signal(m)=="PQ",label+" encoded PQ tags / 10-bit mismatch")
                            c[label+"_output_stream"]=m
                    low.unlink();c["status"]="PASS"
                except Exception as e:
                    c["error"]=str(e);c["traceback"]=traceback.format_exc()
                save(out/"summary.json",result)
        result["status"]=("PASS" if all(c["status"]=="PASS" for c in result["cases"]) else "PARTIAL" if all(c["status"] in ("PASS","NOT_RUN") for c in result["cases"]) else "FAIL") if result["cases"] else "FAIL"
    except Exception as e:
        result["error"]=str(e);result["traceback"]=traceback.format_exc()
    finally:
        save(out/"summary.json",result)
        archive=out.with_suffix(".zip")
        with zipfile.ZipFile(archive,"w",zipfile.ZIP_DEFLATED) as z:
            for p in out.rglob("*"):
                if p.is_file() and p.suffix.lower() in (".json",".log",".txt"):
                    z.write(p,p.relative_to(out))
        print("\nSTATUS="+result["status"]+"\nRESULTS="+str(archive),flush=True)
    return 0 if result["status"] in ("PASS","PARTIAL") else 1

if __name__=="__main__":
    sys.exit(main())
