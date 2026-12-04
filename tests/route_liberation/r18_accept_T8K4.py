"""R18 concentrated, production AV1 film border validation."""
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
import runtime_smoke as sm
from runtime_batch import review_output, visual_status
from r13_hdr_expand import strict_open, yes_no
from r15_expand import probe, packets, geometry, write
from r04_digital_batch import clip

GROUPS = (
    ("sdr", ("r18-sdr-overlay-off","r18-sdr-overlay-digital","r18-sdr-overlay-fgsim","r18-sdr-overlay-native")),
    ("sdr", ("r18-sdr-expand-off","r18-sdr-expand-native","r18-sdr-expand-digital")),
    ("pq", ("r18-hdr-pq-overlay-off","r18-hdr-pq-expand-native")),
    ("hlg", ("r18-hdr-hlg-expand-off","r18-hdr-hlg-overlay-native")),
    ("pq", ("r18-hdr-pq-convert-expand-off","r18-hdr-pq-convert-overlay-digital")),
)
S4_GPU_GROUPS = (
    ("sdr", ("r18-s4-sdr-overlay-off","r18-s4-sdr-overlay-native")),
    ("sdr", ("r18-s4-sdr-expand-off","r18-s4-sdr-expand-native")),
    ("pq", ("r18-s4-hdr-pq-overlay-off",)),
    ("pq", ("r18-s4-hdr-pq-expand-native",)),
    ("hlg", ("r18-s4-hdr-hlg-expand-off",)),
    ("hlg", ("r18-s4-hdr-hlg-overlay-native",)),
)
S4_PQ_OVERLAY_GROUPS = (("pq", ("r18-s4-hdr-pq-overlay-off",)),)
DIGITAL_EXPAND_GROUPS = (("sdr", ("r18-s4-sdr-expand-digital",)),)
DIGITAL_OVERLAY_GROUPS = (("sdr", ("r18-s4-sdr-overlay-digital",)),)
PLATE_GROUPS = (("sdr", ("r18-av1-plate",)),)
PLATE_LUT_GROUPS = (("sdr", ("r18-av1-plate-lut",)),)
PLATE_BORDER_GROUPS = (("sdr", ("r18-av1-plate-overlay",)), ("pq", ("r18-av1-plate-pq-expand-lut",)))
PLATE_HDR_GROUPS = (("pq", ("r18-av1-plate-pq-lut",)), ("hlg", ("r18-av1-plate-hlg",)))
FIELDS={"tt","tb","bt","bb"}
SDR={"color_range":"tv","color_space":"bt709","color_primaries":"bt709","color_transfer":"bt709"}

def signal(v,kind):
    if kind=="sdr":
        sm.sdr_grade_defaults(v,allow_pc=True)
        return
    transfer="smpte2084" if kind=="pq" else "arib-std-b67"
    if any(v.get(k)!=x for k,x in {"color_range":"tv","color_space":"bt2020nc","color_primaries":"bt2020","color_transfer":transfer}.items()):
        raise ValueError("source does not match "+kind+" TV BT.2020")

def check_name(route,name):
    stem=Path(name).stem
    if route.startswith("r18-av1-plate"):
        if route in ("r18-av1-plate-overlay","r18-av1-plate-pq-expand-lut"):
            if "_FILMCLASSIC35" not in stem or ("_EXPNAT" in stem)!=("expand" in route):raise ValueError("AV1 Plate border name differs")
            stem=stem.split("_FILMCLASSIC35",1)[0]
        if "_AV1_" not in stem or "_FG_" not in stem or (not stem.endswith("_STR80") if not route.endswith("-lut") else not ("_STR80_LUT_" in stem and stem.endswith("_75_G"))) or "_GS_" in stem or Path(name).suffix.lower()!=".mkv":
            raise ValueError("unexpected AV1 Plate output name: "+name)
        return
    if "_AV1_" not in stem or "_FILMCLASSIC35" not in stem or ("_EXPNAT" in stem)!=("-expand-" in route):
        raise ValueError("unexpected output name: "+name)
    if ("_GS_" in stem)!= (not route.endswith("-off")):
        raise ValueError("grain output token differs: "+name)
    if Path(name).suffix.lower()!=(".mp4" if "-expand-" in route else ".mkv"):
        raise ValueError("output container differs")

def grain_headers(output,ffmpeg,case,native):
    cmd=[str(ffmpeg),"-hide_banner","-loglevel","info","-nostdin","-i",str(output),"-map","0:v:0","-c:v","copy","-bsf:v","trace_headers","-frames:v","4","-f","null","-"]
    p=subprocess.run(cmd,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=60,check=True,shell=False)
    text=p.stdout.decode("utf-8",errors="replace")
    lines=[x for x in text.splitlines() if "film_grain_params_present" in x or "apply_grain" in x]
    (case/"grain_headers.txt").write_text("\n".join(lines),encoding="utf-8")
    present=any(re.search(r"film_grain_params_present.*=\s*1\s*$",x) for x in lines)
    applies=any(re.search(r"apply_grain.*=\s*1\s*$",x) for x in lines)
    if not any("film_grain_params_present" in x for x in lines):
        raise ValueError("missing AV1 sequence header film grain field")
    if native and not (present and applies):raise ValueError("AV1 metadata grain missing")
    if not native and (present or applies):raise ValueError("unexpected AV1 metadata grain in pixel/no-grain route")
    return {"film_grain_params_present":present,"apply_grain":applies}

def validate(route,kind,before,after,sp,dp,name,log):
    a,b=sm.video(before),sm.video(after)
    if b.get("codec_name")!="av1" or b.get("pix_fmt") not in ("p010le","yuv420p10le"):
        raise ValueError("AV1 Main10 output required")
    check_name(route,name)
    if route.startswith("r18-av1-plate"):
        missing=(None,"","unknown","unspecified")
        want={k:(a.get(k) if a.get(k) not in missing else "bt709") for k in ("color_space","color_primaries","color_transfer")}
        want["color_range"]=sm.sdr_grade_range(a) if kind=="sdr" else a["color_range"]
        if any(b.get(k)!=v for k,v in want.items()):raise ValueError("output color signal differs: "+str(want))
        expected=geometry(a,False) if "expand" in route else (a["width"],a["height"])
        if expected!=(b["width"],b["height"]) or (sm.known_sar(a) or 1 if "expand" in route or not route.endswith("overlay") else 1)!=(sm.known_sar(b) or 1):raise ValueError("output geometry/SAR differs")
        if int(a["nb_read_frames"])!=int(b["nb_read_frames"]):raise ValueError("decoded frame count changed")
        if kind=="pq" and a.get("codec_name")=="hevc" and ("source-proven HDR OBU stream" not in log or "[NVENC HDR10] 已读取实际源静态信息" not in log):
            raise ValueError("source-proven HDR10 OBU execution evidence missing")
        return dict(sm.verify_packets(before,after,sp,dp),geometry="PASS",signal="PASS",frames="PASS")
    if kind=="sdr" or "-convert-" in route:
        want=dict(SDR)
        if kind=="sdr":want["color_range"]=sm.sdr_grade_range(a)
    else:want={k:a[k] for k in SDR}
    if any(b.get(k)!=v for k,v in want.items()):raise ValueError("output color signal differs: "+str(want))
    expand="-expand-" in route
    size=geometry(a,False) if expand else (a["width"],a["height"])
    if (b["width"],b["height"])!=size:raise ValueError("output size differs: "+str(size))
    if (sm.known_sar(b) or 1)!=((sm.known_sar(a) or 1) if expand else 1):
        raise ValueError("sample aspect ratio differs")
    # No interpolation in this work package. Exact frames and relative PTS.
    if int(a["nb_read_frames"])!=int(b["nb_read_frames"]):raise ValueError("decoded frame count changed")
    x=sm.packet_timeline(before,sp);y=sm.packet_timeline(after,dp)
    xv=[t for t in x if t[0]=="video"];yv=[t for t in y if t[0]=="video"]
    xa=[t for t in x if t[0]=="audio"];ya=[t for t in y if t[0]=="audio"]
    if len(xv)!=1 or len(yv)!=1 or len(xa)!=len(ya):raise ValueError("track topology changed")
    u,v=xv[0],yv[0]
    if len(u[1])!=len(v[1]) or any(q<=p for p,q in zip(v[1],v[1][1:])):raise ValueError("video PTS count/order changed")
    tol=max(Fraction(2,1000),u[3]+v[3])
    worst=max(abs((p-u[1][0])-(q-v[1][0])) for p,q in zip(u[1],v[1]))
    if worst>tol:raise ValueError("relative video PTS changed: "+str(float(worst)))
    # COPY is requested; the real container policy may transcode an incompatible audio codec.
    ac=[s.get("codec_name") for s in before["streams"] if s["codec_type"]=="audio"]
    bc=[s.get("codec_name") for s in after["streams"] if s["codec_type"]=="audio"]
    audio=[]
    for i,(p,q) in enumerate(zip(xa,ya)):
        if ac[i]==bc[i]:
            if len(p[1])!=len(q[1]) or p[2]!=q[2] or None in p[2]:raise ValueError("copied audio packets differ")
            if any(abs((s-u[1][0])-(t-v[1][0]))>max(tol,p[3]+q[3]) for s,t in zip(p[1],q[1])):raise ValueError("copied audio PTS differ")
            audio.append("COPY_PASS")
        else:
            if "-expand-" not in route or bc[i]!="aac":raise ValueError("unexpected audio conversion")
            if abs((p[1][0]-u[1][0])-(q[1][0]-v[1][0]))>Fraction(1,10) or abs((p[1][-1]-u[1][0])-(q[1][-1]-v[1][0]))>Fraction(1,10):raise ValueError("AAC A/V endpoints differ")
            audio.append("AAC_CONVERT_PASS")
    return {"geometry":"PASS","signal":"PASS","frames":"PASS","packet_timeline":"PASS","max_relative_pts_error_seconds":float(worst),"audio":audio}

def self_test():
    expected={
        "SDR":r"H:\Tester & ( ) ^ % ! -=\Benchmark\1080p SDR 25 20s H264.mp4",
        "PQ":r"H:\Tester & ( ) ^ % ! -=\Benchmark\1080p HDR 59.94 30s HEVC.mkv",
        "HLG":r"H:\Tester & ( ) ^ % ! -=\Benchmark\1080p HLG 50 30s HEVC.mp4",
    }
    if any(os.environ.get("FGS_R18_"+key) is not None for key in expected):
        for key,value in expected.items():
            if os.environ.get("FGS_R18_"+key)!=value:
                raise AssertionError("PowerShell environment handoff corrupted "+key+" path")
    for groups in (GROUPS,S4_GPU_GROUPS,S4_PQ_OVERLAY_GROUPS,DIGITAL_EXPAND_GROUPS,DIGITAL_OVERLAY_GROUPS):
        for kind,routes in groups:
            for r in routes:
                name="in_AV1_FAST_VBR20000"+("" if r.endswith("-off") else "_GS_TEST")+"_FILMCLASSIC35D"+("_EXPNAT.mp4" if "-expand-" in r else ".mkv")
                check_name(r,name)
                try:check_name(r,name.replace("_FILMCLASSIC35D",""))
                except ValueError:pass
                else:raise AssertionError("missing name guard")
    assert len({r for _,rs in GROUPS for r in rs})==13
    assert len({r for _,rs in S4_GPU_GROUPS for r in rs})==8
    assert len({r for _,rs in S4_PQ_OVERLAY_GROUPS for r in rs})==1
    check_name("r18-av1-plate","input_AV1_FAST_VBR20000_FG_Kodak_STR80.mkv")
    check_name("r18-av1-plate-lut","input_AV1_FAST_VBR20000_FG_Kodak_STR80_LUT_Reference_75_G.mkv")
    check_name("r18-av1-plate-pq-lut","input_AV1_FAST_VBR20000_FG_Kodak_STR80_LUT_Reference_75_G.mkv")
    check_name("r18-av1-plate-hlg","input_AV1_FAST_VBR20000_FG_Kodak_STR80.mkv")
    check_name("r18-av1-plate-overlay","input_AV1_FAST_VBR20000_FG_Kodak_STR80_FILMCLASSIC35D.mkv")
    check_name("r18-av1-plate-pq-expand-lut","input_AV1_FAST_VBR20000_FG_Kodak_STR80_LUT_Reference_75_G_FILMCLASSIC35D_EXPNAT.mkv")
    for bad in ("input_AV1_FAST_FG_Kodak_STR80_SUB.mp4","input_AV1_FAST_GS_Kodak_STR80.mkv"):
        try:check_name("r18-av1-plate",bad)
        except ValueError:pass
        else:raise AssertionError("AV1 Plate name guard")
    print("PASS R18 argument-free video path handoff (SDR/PQ/HLG incl. CMD metacharacters) and route/name dispatch; GPU NOT_RUN")

def source_clip(source,kind,root,ffmpeg,ffprobe):
    if source is None:raise ValueError("source not selected")
    source=source.resolve(strict=True)
    info=json.loads(subprocess.run([str(ffprobe),"-v","error","-show_format","-show_streams","-of","json",str(source)],capture_output=True,check=True,timeout=30).stdout)
    plate=getattr(source_clip,"av1_plate",False)
    if plate:
        v=sm.video(info)
        if kind=="sdr":
            if v.get("color_transfer") in ("smpte2084","arib-std-b67"):raise ValueError("ordinary SDR required")
        elif v.get("color_transfer")!=("smpte2084" if kind=="pq" else "arib-std-b67") or v.get("color_range") not in ("pc","tv") or v.get("color_space")!="bt2020nc" or v.get("color_primaries")!="bt2020":
            raise ValueError("HDR Plate source signal does not match requested PQ/HLG Preserve")
        if not 0<float(info["format"]["duration"])<=60:raise ValueError("Plate test resource budget: source duration outside 0..60 seconds")
    else:signal(sm.video(info),kind)
    if getattr(source_clip,"s4_gpu_only",False) and kind=="sdr" and sm.sdr_grade_range(sm.video(info))!="tv":
        raise ValueError("AV1 S4 GPU SDR route requires effective BT.709 TV range")
    if sm.video(info).get("field_order") in FIELDS:raise ValueError("R18 temporal border is outside this acceptance")
    original=source
    if not plate and float(info["format"]["duration"])>12:
        target=root/(kind+".mkv");clip(source,target,ffmpeg);source=target
    before=probe(source,ffprobe)
    if not plate:signal(sm.video(before),kind)
    return source,before,packets(source,ffprobe),original

def main():
    source_clip.s4_gpu_only=False
    p=argparse.ArgumentParser(description=__doc__)
    for k in ("candidate","ffmpeg","out","proof","sdr","pq","hlg","grav","fgsim"):
        default=os.environ.get("FGS_R18_"+k.upper()) if k in ("sdr","pq","hlg") else None
        p.add_argument("--"+k,type=Path,default=Path(default) if default else None)
    p.add_argument("--self-test",action="store_true")
    p.add_argument("--s4-gpu-only",action="store_true")
    p.add_argument("--s4-pq-overlay-only",action="store_true")
    p.add_argument("--av1-digital-expand",action="store_true")
    p.add_argument("--av1-digital-overlay",action="store_true")
    p.add_argument("--av1-plate",action="store_true")
    p.add_argument("--plate",type=Path)
    p.add_argument("--av1-plate-lut",action="store_true")
    p.add_argument("--av1-plate-hdr",action="store_true")
    p.add_argument("--av1-plate-pq-retry",action="store_true")
    p.add_argument("--av1-plate-border",action="store_true")
    p.add_argument("--av1-plate-overlay-retry",action="store_true")
    p.add_argument("--lut",type=Path)
    a=p.parse_args()
    if a.self_test:self_test();return 0
    if a.s4_pq_overlay_only and not a.s4_gpu_only:p.error("--s4-pq-overlay-only requires --s4-gpu-only")
    if a.av1_plate_lut or a.av1_plate_hdr or a.av1_plate_border:a.av1_plate=True
    groups=PLATE_BORDER_GROUPS[:1] if a.av1_plate_overlay_retry else PLATE_BORDER_GROUPS if a.av1_plate_border else PLATE_HDR_GROUPS[:1] if a.av1_plate_pq_retry else PLATE_HDR_GROUPS if a.av1_plate_hdr else PLATE_LUT_GROUPS if a.av1_plate_lut else PLATE_GROUPS if a.av1_plate else DIGITAL_OVERLAY_GROUPS if a.av1_digital_overlay else DIGITAL_EXPAND_GROUPS if a.av1_digital_expand else S4_PQ_OVERLAY_GROUPS if a.s4_pq_overlay_only else S4_GPU_GROUPS if a.s4_gpu_only else GROUPS
    source_clip.s4_gpu_only=a.s4_gpu_only or a.av1_digital_expand or a.av1_digital_overlay
    source_clip.av1_plate=a.av1_plate
    if any(getattr(a,k) is None for k in ("candidate","ffmpeg","out","proof")):p.error("runtime paths required")
    root=a.out.resolve()/("Results_RL_R18_"+uuid.uuid4().hex[:12]);root.mkdir(parents=True)
    summary={"schema":1,"status":"FAIL","visual":"NOT_RUN","cases":[]};cancel=threading.Event()
    try:
        exe=a.candidate.resolve(strict=True);ffmpeg=a.ffmpeg.resolve(strict=True);ffprobe=ffmpeg.with_name("ffprobe.exe").resolve(strict=True)
        proof=dict(line.split("=",1) for line in a.proof.read_text(encoding="ascii").splitlines() if "=" in line)
        if rb.sha256(exe)!=proof.get("ExecutableSHA256","").lower():raise ValueError("EXE SHA256 mismatch")
        summary["commit"]=proof["GitCommit"];summary["mode"]="R18 S4 GPU PQ Overlay retest" if a.s4_pq_overlay_only else "R18 S4 GPU" if a.s4_gpu_only else "R18 full";shutil.copy2(a.proof,root/"CI_PROOF.txt")
        summary["hashes"]={k:rb.sha256(v) for k,v in (("exe",exe),("ffmpeg",ffmpeg),("ffprobe",ffprobe),("adapter",rb.HERE/"RouteRuntimeAdapter.cs"))}
        if a.av1_digital_expand or a.av1_digital_overlay:
            fixture=root/"SDR_BT709_TV_fixture.mkv"
            # Flat regions make grain and content/border transitions easy to inspect.
            cmd=[str(ffmpeg),"-hide_banner","-nostdin","-loglevel","error","-f","lavfi",
                 "-i","testsrc2=size=1920x1080:rate=24000/1001","-frames:v","96",
                 "-pix_fmt","yuv420p","-c:v","ffv1","-color_range","tv",
                 "-colorspace","bt709","-color_primaries","bt709","-color_trc","bt709",
                 "-field_order","progressive",str(fixture)]
            row=rb.run_process(cmd,root,root/"fixture.log",90,cancel)
            if row["status"]!="PASS":raise ValueError("SDR fixture generation failed")
            a.sdr=fixture
            summary["mode"]="AV1 Digital Grain and S4 GPU "+("Classic Overlay" if a.av1_digital_overlay else "Expand")
        if a.av1_plate:
            if not a.plate:raise ValueError("Grain Plate not supplied")
            a.plate=a.plate.resolve(strict=True)
            summary["mode"]="AV1 NVENC Grain Plate + GPU film border" if a.av1_plate_border else "AV1 NVENC HDR Preserve Grain Plate" if a.av1_plate_hdr else "AV1 NVENC Grain Plate + GPU LUT" if a.av1_plate_lut else "AV1 NVENC Grain Plate"
            summary["plate"]=str(a.plate);summary["hashes"]["plate"]=rb.sha256(a.plate)
            if a.av1_plate_lut or a.av1_plate_hdr or a.av1_plate_border:
                if not a.lut:raise ValueError("reference LUT not supplied")
                a.lut=a.lut.resolve(strict=True);summary["hashes"]["lut"]=rb.sha256(a.lut)
        sources={};errors={}
        for kind,routes in groups:
            gate=True
            for route in routes:
                row={"route":route,"status":"NOT_RUN","visual":"NOT_RUN"};summary["cases"].append(row)
                if cancel.is_set() or not gate:row["reason"]="group representative failed or cancelled";continue
                if route.endswith("-native") and not a.grav:row["reason"]="grav1synth unavailable";continue
                if route.endswith("-fgsim") and not a.fgsim:row["reason"]="FGSIM assets unavailable";continue
                if kind not in sources and kind not in errors:
                    try:sources[kind]=source_clip(getattr(a,kind),kind,root,ffmpeg,ffprobe)
                    except Exception as exc:errors[kind]=repr(exc)
                if kind in errors:row["reason"]=errors[kind];continue
                case=root/route;case.mkdir();row["status"]="FAIL"
                try:
                    source,before,sp,original=sources[kind]
                    row["original_source"]=str(original);row["source"]=str(source);row["source_sha256"]=rb.sha256(source)
                    write(case/"source_probe.json",before);write(case/"source_packets.json",sp)
                    isolated=case/"isolated & ( ) ^ % !";isolated.mkdir()
                    inp=isolated/("input"+source.suffix);shutil.copy2(source,inp)
                    if rb.sha256(inp)!=row["source_sha256"]:raise ValueError("isolated input hash differs")
                    if route.endswith("-fgsim"):
                        dest=isolated/"Utils"/"_FilmGrainSimplified";dest.mkdir(parents=True)
                        for name in ("FilmGrainSimplified.hook.template","NoiseFallback_512x512_RGBA8.rgba"):
                            shutil.copy2(a.fgsim/name,dest/name)
                    argv=[rb.powershell_path(),"-NoProfile","-STA","-ExecutionPolicy","Bypass","-File",rb.HERE/"Run_R18Adapter_T8K4.ps1","-Exe",exe,"-Root",isolated,"-InputFile",inp,"-Ffmpeg",ffmpeg,"-ExpectRoute",route]
                    if a.grav:argv+=["-Grav",a.grav.resolve(strict=True)]
                    if a.av1_plate:argv+=["-Plate",a.plate]
                    if route.startswith("r18-av1-plate") and route.endswith("-lut"):argv+=["-Lut",a.lut]
                    print("Running:",route,flush=True)
                    row["process"]=rb.run_process(argv,root,case/"runtime.log",850,cancel)
                    log=(case/"runtime.log").read_text(encoding="utf-8",errors="replace")
                    outputs=[f for f in (isolated/"output").glob("*") if f.suffix.lower() in (".mkv",".mp4")]
                    if len(outputs)==1:
                        output=outputs[0];row["output"]=str(output);row["output_sha256"]=rb.sha256(output)
                        after=probe(output,ffprobe);dp=packets(output,ffprobe)
                        write(case/"output_probe.json",after);write(case/"output_packets.json",dp)
                    if row["process"]["status"]!="PASS" or len(outputs)!=1 or "[RL R18] actual prepared graph PASS: "+route not in log:
                        raise ValueError("production path failed; see runtime.log")
                    row["media"]=validate(route,kind,before,after,sp,dp,output.name,log)
                    row["grain_headers"]=grain_headers(output,ffmpeg,case,route.endswith("-native"))
                    row["automatic"]="PASS"
                    row["visual"]=review_output(route+(" (check scanned grain, border geometry, color, motion and sync)" if a.av1_plate_border else " (check scanned grain, color, motion and sync)" if a.av1_plate else " (check border geometry, signal, grain, motion and sync)"),output,opener=strict_open if os.name=="nt" else None,confirm=yes_no)
                    row["status"]="PASS" if row["visual"]=="PASS" else "FAIL"
                except KeyboardInterrupt:cancel.set();row["reason"]="cancelled"
                except Exception as exc:row["reason"]=repr(exc)
                if route==routes[0] and row["status"]!="PASS":gate=False
        summary["visual"]=visual_status(summary["cases"])
        states=[r["status"] for r in summary["cases"]]
        summary["status"]="PASS" if states and all(x=="PASS" for x in states) else "PARTIAL" if "PASS" in states and "FAIL" not in states else "FAIL"
    except KeyboardInterrupt:summary["reason"]="cancelled"
    except Exception as exc:summary["reason"]=repr(exc)
    finally:
        write(root/"summary.json",summary);archive=root.with_suffix(".zip")
        with zipfile.ZipFile(archive,"w",zipfile.ZIP_DEFLATED) as z:
            for folder in [root]+[root/r for _,rs in groups for r in rs]:
                if folder.is_dir():
                    for f in folder.iterdir():
                        if f.is_file() and f.suffix in (".json",".log",".txt"):z.write(f,f.relative_to(root))
        print(json.dumps(summary,ensure_ascii=False,indent=2));print("Return:",archive)
    return 0 if summary["status"]=="PASS" else 1

if __name__=="__main__":sys.exit(main())
