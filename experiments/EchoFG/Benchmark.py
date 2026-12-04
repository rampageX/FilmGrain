# SPDX-License-Identifier: MIT
"""Isolated EchoFG / existing FGS OpenSVPFlow A/B benchmark. No production changes."""
import argparse
import hashlib
import json
import math
import os
from pathlib import Path
import shutil
import subprocess
import sys
import time
import traceback
import uuid
import zipfile

ROOT = Path(__file__).resolve().parent
FGS = Path(r"E:\EnCoder\FilmGrain_Studio")
FFMPEG = Path(r"E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe")
BENCHMARK = Path(r"H:\Tester & ( ) ^ % ! -=\Benchmark")
TIMEOUT = 600

def write_json(path, data):
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")

def sha(path):
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1024*1024), b""):
            h.update(chunk)
    return h.hexdigest()

def choose(exe, alternative=None):
    if exe.is_file():
        return exe
    if alternative:
        found = shutil.which(alternative)
        if found:
            return Path(found).resolve()
    raise FileNotFoundError(str(exe))

def run(args, log, *, stdout=None):
    args = [str(x) for x in args]
    print("Running:", log.stem, flush=True)
    begin = time.perf_counter()
    with log.open("w", encoding="utf-8") as f:
        f.write(json.dumps(args, ensure_ascii=False) + "\n")
        f.flush()
        if stdout:
            with stdout.open("wb") as output:
                p = subprocess.run(args, stdout=output, stderr=f, timeout=TIMEOUT)
        else:
            p = subprocess.run(args, stdout=f, stderr=subprocess.STDOUT, timeout=TIMEOUT)
    seconds = time.perf_counter() - begin
    if p.returncode:
        raise RuntimeError(f"{log.name}: exit={p.returncode}")
    return seconds

def frames(path, w, h, depth):
    size = w*h*3//2*(2 if depth == 10 else 1)
    n, remainder = divmod(path.stat().st_size, size)
    if remainder:
        raise RuntimeError(f"Truncated raw video: {path.name}")
    return n

def schedule(n, src, dst):
    return [j for j in range((n*dst+src-1)//src)
            if j*src % dst and j*src < (n-1)*dst]

def metrics(ff, result, truth, w, h, depth, src, dst, count, path, tag, original=False):
    # Only true intermediate timestamps. Tail holds are excluded.
    fmt = "yuv420p10le" if depth == 10 else "yuv420p"
    expr = (f"eq(mod(n*{src},{dst}),0)*lt(n*{src},{count*dst})" if original else
            f"gt(mod(n*{src},{dst}),0)*lt(n*{src},{(count-1)*dst})")
    filters = (
        f"[0:v]select='{expr}',setpts=N/TB/{dst}[a];"
        f"[1:v]select='{expr}',setpts=N/TB/{dst}[b];"
        "[a][b]psnr=shortest=1"
    )
    args = [ff,"-hide_banner","-nostdin","-loglevel","info"]
    for input_path in (result,truth):
        args += ["-f","rawvideo","-pixel_format",fmt,"-video_size",f"{w}x{h}","-framerate",dst,"-i",input_path]
    psnr_log = path/f"{tag}_psnr.log"
    run(args+["-filter_complex",filters,"-an","-f","null","-"],psnr_log)
    ssim_log = path/f"{tag}_ssim.log"
    run(args+["-filter_complex",filters.replace("psnr=shortest=1","ssim=shortest=1"),"-an","-f","null","-"],ssim_log)
    import re
    p = re.findall(r"average:([0-9.]+|inf)",psnr_log.read_text(encoding="utf-8", errors="replace"))
    s = re.findall(r"All:([0-9.]+)",ssim_log.read_text(encoding="utf-8", errors="replace"))
    if not p or not s:
        raise RuntimeError("Missing PSNR/SSIM result")
    return {"psnr_db":p[-1],"ssim":float(s[-1]),"scored_frames":(sum(j*src%dst==0 for j in range((count*dst+src-1)//src)) if original else len(schedule(count,src,dst)))}

def raw_to_media(ff, raw, path, fmt, w, h, fps, sig, log):
    # Lossless inspection file; no NVENC quality loss can contaminate A/B.
    tags = ["-color_range","tv","-colorspace","bt2020nc" if sig=="PQ" else "bt709",
            "-color_trc","smpte2084" if sig=="PQ" else "bt709",
            "-color_primaries","bt2020" if sig=="PQ" else "bt709"]
    run([ff,"-hide_banner","-nostdin","-v","warning","-n","-f","rawvideo","-pixel_format",fmt,
         "-video_size",f"{w}x{h}","-framerate",fps,"-i",raw,"-an","-c:v","ffv1","-level",3,
         *tags,path],log)

def run_case(ff, vs, vpy, plugins, work, info, *, width, height, src, dst, sig, duration, source=None, flow_scale=0):
    work.mkdir()
    w,h = width,height
    depth = 10 if sig=="PQ" else 8
    fmt = "yuv420p10le" if depth==10 else "yuv420p"
    truth_fps = math.lcm(src,dst)
    source_frames = duration*src
    truth_frames = duration*dst
    if len(schedule(source_frames,src,dst))==0:
        raise RuntimeError("No intermediate frames")
    info.update({"width":w,"height":h,"signal":sig,"source_fps":src,"target_fps":dst,
                 "source_frames":source_frames,"truth_frames":truth_frames,
                 "input":str(source) if source else "synthetic testsrc2", "flow_scale_requested":flow_scale})
    prefix = [ff,"-hide_banner","-nostdin","-v","warning","-n"]
    tags = ["-color_range","tv","-colorspace","bt2020nc" if sig=="PQ" else "bt709",
            "-color_trc","smpte2084" if sig=="PQ" else "bt709",
            "-color_primaries","bt2020" if sig=="PQ" else "bt709"]
    master = work/"master.mkv"
    if source is None:
        filt = "format=yuv420p"
        if sig == "PQ":
            filt = ("zscale=matrixin=709:transferin=709:primariesin=709:rangein=limited:"
                    "matrix=2020_ncl:transfer=smpte2084:primaries=2020:range=limited:npl=203,format=yuv420p10le")
        run(prefix+["-f","lavfi","-i",f"testsrc2=size={w}x{h}:rate={truth_fps}:duration={duration}",
                    "-vf",filt,"-frames:v",duration*truth_fps,"-an","-c:v","ffv1","-level",3,*tags,master],work/"master.log")
    else:
        # Source preflight requires native truth FPS, dimensions and matching tagged signal.
        # No retiming or interpolation. Only lossless extraction, limited to duration.
        run(prefix+["-i",source,"-map","0:v:0","-frames:v",duration*truth_fps,"-an","-pix_fmt",fmt,
                    "-c:v","ffv1","-level",3,*tags,master],work/"master.log")
    low = work/"input.mkv"
    truth = work/"truth.yuv"
    raw_in = work/"input.rgba"
    raw_out = work/"echo.rgba"
    echo_yuv = work/"echo.yuv"
    low_yuv = work/"input.yuv"
    svp_y4m = work/"svp.y4m"
    svp_yuv = work/"svp.yuv"
    sample = lambda rate: f"select='not(mod(n,{truth_fps//rate}))',setpts=N/({rate}*TB)"
    run(prefix+["-i",master,"-vf",sample(src),"-r",src,"-frames:v",source_frames,
                "-an","-c:v","ffv1","-level",3,*tags,low],work/"decimate.log")
    run(prefix+["-i",master,"-vf",sample(dst),"-r",dst,"-frames:v",truth_frames,
                "-an","-pix_fmt",fmt,"-f","rawvideo",truth],work/"truth.log")
    run(prefix+["-i",low,"-an","-pix_fmt",fmt,"-f","rawvideo",low_yuv],work/"input_yuv.log")
    if frames(truth,w,h,depth)!=truth_frames or frames(low_yuv,w,h,depth)!=source_frames:
        raise RuntimeError("Truth or low-rate source frame count mismatch")
    # Keep SDR/PQ code transfer. Matrix/range only; no tonemapping or EOTF here.
    matrix = "bt2020" if sig=="PQ" else "bt709"
    encode_rgb = f"scale=in_color_matrix={matrix}:in_range=tv:out_range=pc,format=rgba64le"
    decode_rgb = f"scale=out_color_matrix={matrix}:in_range=pc:out_range=tv,format={fmt}"
    echo_prepare = run(prefix+["-i",low,"-vf",encode_rgb,"-an","-f","rawvideo",raw_in],work/"echo_input.log")
    if raw_in.stat().st_size != w*h*8*source_frames:
        raise RuntimeError("RGBA16 input frame count mismatch")
    echo_json = work/"echo_native.json"
    echo_wall = run([ROOT/"EchoBench.exe",raw_in,raw_out,w,h,src,dst,sig,flow_scale],work/"echo_native.log",stdout=echo_json)
    echo_native = json.loads(echo_json.read_text(encoding="utf-8"))
    if echo_native["generated_frames"] != len(schedule(source_frames,src,dst)):
        raise RuntimeError("Native generated frame count mismatch")
    if raw_out.stat().st_size != w*h*8*truth_frames:
        raise RuntimeError("Echo output count mismatch")
    # Direct RGB original-frame contract: every exact source timestamp is byte-identical.
    stride = w*h*8
    with raw_in.open("rb") as a, raw_out.open("rb") as b:
        for j in range(truth_frames):
            if j*src % dst == 0 and j*src//dst < source_frames:
                a.seek(j*src//dst*stride)
                b.seek(j*stride)
                if a.read(stride) != b.read(stride):
                    raise RuntimeError("Echo original RGB frame changed")
    echo_convert = run(prefix+["-f","rawvideo","-pixel_format","rgba64le","-video_size",f"{w}x{h}",
                               "-framerate",dst,"-i",raw_out,"-vf",decode_rgb,"-an","-f","rawvideo",echo_yuv],work/"echo_output.log")
    if frames(echo_yuv,w,h,depth)!=truth_frames:
        raise RuntimeError("Echo YUV frame count mismatch")
    # Use installed production vpy and plugin pair, same baseline default algorithm.
    args = [vs,"--progress","-c","y4m"]
    params = {"input":low,"plugin_dir":plugins,"target_num":dst,"target_den":1,"algo":13,
              "analyse_profile":"ENCODEGUI","scene_mode":0,"mask_area":100,"speed":"FGS",
              "tuning":"FGS","block_size":"auto","exact":1,"lean":0}
    if sig=="PQ":
        params.update({"hdr10":1,"hdr_backend":"GPU16"})
    for k,v in params.items():
        args += ["--arg",f"{k}={v}"]
    svp_wall = run(args+[vpy,"-"],work/"svp_native.log",stdout=svp_y4m)
    svp_convert = run(prefix+["-i",svp_y4m,"-an","-pix_fmt",fmt,"-f","rawvideo",svp_yuv],work/"svp_output.log")
    if frames(svp_yuv,w,h,depth)!=truth_frames:
        raise RuntimeError("OpenSVPFlow output count mismatch (not silently trimmed)")
    info.update({"echo":echo_native,"echo_original_rgb_identity":True,
                 "echo_raw_pipeline_seconds":echo_prepare+echo_wall+echo_convert,
                 "svp_raw_pipeline_seconds":svp_wall+svp_convert,
                 "svp_producer_seconds":svp_wall,
                 "echo_metrics":metrics(ff,echo_yuv,truth,w,h,depth,src,dst,source_frames,work,"echo"),
                 "svp_metrics":metrics(ff,svp_yuv,truth,w,h,depth,src,dst,source_frames,work,"svp"),
                 "echo_original_yuv_metrics":metrics(ff,echo_yuv,truth,w,h,depth,src,dst,source_frames,work,"echo_original",original=True),
                 "svp_original_yuv_metrics":metrics(ff,svp_yuv,truth,w,h,depth,src,dst,source_frames,work,"svp_original",original=True)})
    info["raw_pipeline_speed_ratio"]=info["svp_raw_pipeline_seconds"]/info["echo_raw_pipeline_seconds"]
    # The timing is offline raw file pipeline, not final production encode.
    for tag, raw in (("EchoFG",echo_yuv),("OpenSVPFlow",svp_yuv),("Truth",truth)):
        raw_to_media(ff,raw,work/f"{tag}.mkv",fmt,w,h,dst,sig,work/f"{tag}_media.log")
    # Raw files and intermediates are not packaged, or retained after successful comparison.
    for path in (master,low,truth,raw_in,raw_out,echo_yuv,low_yuv,svp_y4m,svp_yuv):
        path.unlink()
    info["status"]="PASS"
    info["visual"]="NOT_RUN"

def probe_sources(ffprobe, root):
    if not root.is_dir():
        return {}
    matches={}
    for path in sorted(root.iterdir()):
        if not path.is_file() or path.suffix.lower() not in (".mp4",".mkv",".mov",".ts",".m2ts",".webm"):
            continue
        try:
            p=subprocess.run([str(ffprobe),"-v","error","-select_streams","v:0","-show_streams",
                              "-of","json",str(path)],capture_output=True,timeout=12,check=True)
            s=json.loads(p.stdout)["streams"][0]
            from fractions import Fraction
            fps=Fraction(s["avg_frame_rate"])
            if fps.denominator!=1 or int(fps) not in (50,60) or Fraction(s["r_frame_rate"])!=fps:
                continue
            if s.get("field_order","unknown") not in ("progressive","unknown"):
                continue
            w,h=s["width"],s["height"]
            if (w,h)!=(1920,1080):
                continue
            if s.get("color_range") not in ("tv",None,"unknown"):
                continue
            trc=s.get("color_transfer")
            pix=s.get("pix_fmt")
            if trc=="smpte2084" and pix=="yuv420p10le" and s.get("color_space")=="bt2020nc" and s.get("color_primaries")=="bt2020":
                sig="PQ"
            elif trc in ("bt709",None,"unknown") and pix=="yuv420p" and s.get("color_space") in ("bt709",None,"unknown") and s.get("color_primaries") in ("bt709",None,"unknown"):
                sig="SDR"
            else:
                continue
            if sig not in matches:
                matches[sig]=(path,int(fps))
            if len(matches)==2:
                break
        except (ValueError,ZeroDivisionError,KeyError,IndexError,subprocess.SubprocessError,OSError):
            continue
    return matches

def self_test():
    assert schedule(3,30,60)==[1,3]
    assert schedule(4,24,60)==[1,2,3,4,6,7]
    assert schedule(24,24,60)[-1]==57
    print("Timeline schedule checks PASS")

def main():
    parser=argparse.ArgumentParser()
    parser.add_argument("--self-test",action="store_true")
    parser.add_argument("--fgs",type=Path,default=FGS)
    parser.add_argument("--ffmpeg",type=Path,default=FFMPEG)
    parser.add_argument("--benchmark",type=Path,default=BENCHMARK)
    parser.add_argument("--quick",action="store_true",help="Only 1080p SDR 2x coarse test")
    args=parser.parse_args()
    if args.self_test:
        self_test()
        return 0
    tag=uuid.uuid4().hex[:8]
    results=ROOT/f"Results_EchoFG_{tag}"
    results.mkdir()
    summary={"schema":1,"status":"FAIL","cases":[],"scope":"isolated raw benchmark, not production encode",
             "missing":["NVIDIA OF route","HLG","scene-cut guard","production GPU interop"]}
    try:
        ff=choose(args.ffmpeg)
        fp=choose(ff.with_name("ffprobe.exe"))
        svp_root=args.fgs/"_OpenSVPFlow"
        vs=choose(svp_root/".venv"/"Scripts"/"vspipe.exe")
        vpy=choose(svp_root/"FilmGrain_OpenSVPFlow.vpy")
        plugins=svp_root/"Plugins"
        exe=choose(ROOT/"EchoBench.exe")
        svp1=choose(plugins/"svpflow1_vs.dll")
        svp2=choose(plugins/"svpflow2_vs.dll")
        summary["tools"]={k:{"path":str(v),"sha256":sha(v)} for k,v in
                          {"ffmpeg":ff,"ffprobe":fp,"vspipe":vs,"vpy":vpy,"svp1":svp1,"svp2":svp2,"echo":exe}.items()}
        if (ROOT/"CI_PROOF.txt").is_file():
            shutil.copy2(ROOT/"CI_PROOF.txt",results/"CI_PROOF.txt")
        run([ff,"-version"],results/"ffmpeg_version.log")
        # 1080p coarse first; 4K group runs only after corresponding SDR/PQ first case succeeds.
        cases=[("SDR_1080_2x",dict(width=1920,height=1080,src=30,dst=60,sig="SDR",duration=2))]
        if not args.quick:
            cases += [
                ("PQ_1080_2x",dict(width=1920,height=1080,src=30,dst=60,sig="PQ",duration=2)),
                ("SDR_1080_2p5x",dict(width=1920,height=1080,src=24,dst=60,sig="SDR",duration=2)),
                ("PQ_1080_2p5x",dict(width=1920,height=1080,src=24,dst=60,sig="PQ",duration=2)),
                ("SDR_4K_2x",dict(width=3840,height=2160,src=30,dst=60,sig="SDR",duration=1)),
                ("PQ_4K_2x",dict(width=3840,height=2160,src=30,dst=60,sig="PQ",duration=1))]
            real_sources=probe_sources(fp,args.benchmark)
            summary["real_truth_sources"]={sig:{"path":str(path),"fps":fps} for sig,(path,fps) in real_sources.items()}
            summary["real_truth_unavailable"]=[sig for sig in ("SDR","PQ") if sig not in real_sources]
            for sig,(path,fps) in real_sources.items():
                target=fps
                cases.append((f"{sig}_real",dict(width=1920,height=1080,src=target//2,dst=target,sig=sig,duration=2,source=path)))
        # Require safe free space based on raw data plus inspection and intermediate files.
        blocked=set()
        for name,params in cases:
            info={"case":name,"status":"FAIL","visual":"NOT_RUN"}
            summary["cases"].append(info)
            if params["sig"] in blocked:
                info.update(status="BLOCKED",reason="Earlier case in same signal group failed")
                continue
            if shutil.disk_usage(results).free < 14*1024**3:
                info.update(status="BLOCKED",reason="Need at least 14 GiB temporary workspace")
                continue
            try:
                run_case(ff,vs,vpy,plugins,results/name,info,**params)
                # A/B real output inspection; never infer visual PASS from process success.
                if name in ("SDR_1080_2x","PQ_1080_2x") or name.endswith("_real"):
                    for label in ("EchoFG","OpenSVPFlow","Truth"):
                        print(label,results/name/f"{label}.mkv")
                        os.startfile(str(results/name/f"{label}.mkv"))
                        input("Inspect and close this clip, then press Enter to continue: ")
                    ans=input("All three clips correct (no corruption/color errors)? [y/n]: ").strip().lower()
                    info["visual"]="PASS" if ans=="y" else "FAIL"
                    if ans!="y":
                        info["status"]="FAIL"
                if info["status"]!="PASS":
                    blocked.add(params["sig"])
            except Exception as ex:
                info["error"]=str(ex)
                info["traceback"]=traceback.format_exc()
                blocked.add(params["sig"])
            write_json(results/"summary.json",summary)
        if summary["cases"] and all(x["status"]=="PASS" for x in summary["cases"]):
            summary["status"]="PASS"
    except Exception as ex:
        summary["error"]=str(ex)
        summary["traceback"]=traceback.format_exc()
    finally:
        write_json(results/"summary.json",summary)
        archive=results.with_suffix(".zip")
        with zipfile.ZipFile(archive,"w",zipfile.ZIP_DEFLATED) as z:
            for path in results.rglob("*"):
                if path.is_file() and path.suffix.lower() in (".json",".log",".txt"):
                    z.write(path,path.relative_to(results))
        print(f"\nSTATUS={summary['status']}\nRESULTS={archive}\nVideo outputs retained locally: {results}",flush=True)
    return 0 if summary["status"]=="PASS" else 1

if __name__=="__main__":
    sys.exit(main())
