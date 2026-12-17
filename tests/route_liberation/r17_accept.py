"""R17c actual production Classic, temporal Plate, and source hardware decode."""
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
from r13_hdr_expand import strict_open, yes_no, write_lut, picture_pts, check_clock
from r15_expand import probe, packets, geometry, verify_bob, write
from r04_digital_batch import clip
from r10_plate_eof import derive

ROUTES=("r17-classic-cpu","r17-bob-plate","r17-svp-plate","r17-s4-hwd")
FIELDS={"tt","tb","bt","bb"}
SDR={"color_range":"tv","color_space":"bt709","color_primaries":"bt709","color_transfer":"bt709"}

def check_name(route,name):
    stem=Path(name).stem
    classic=route==ROUTES[0];plate=route in ROUTES[1:3];hwd=route==ROUTES[3]
    if ("_FILMCLASSIC35D" not in stem or ("_EXPNAT" in stem)!= (not classic) or
        ("_STR80" in stem)!=plate or ("_FG_" in stem)!=plate or ("_LUT_" in stem)!=classic or
        ("_DI_BWC" in stem)!=(route==ROUTES[1]) or ("_SVP" in stem)!=(route==ROUTES[2]) or
        stem.endswith("_HWD")!=hwd or "_HWD_PLAN_" in stem):
        raise ValueError("output name differs")

def validate(route,before,after,sp,dp,name,log):
    a,b=sm.video(before),sm.video(after)
    if b.get("codec_name")!="hevc" or b.get("pix_fmt") not in ("p010le","yuv420p10le"):
        raise ValueError("HEVC Main10 required")
    if any(b.get(k)!=v for k,v in SDR.items()) or b.get("field_order")!="progressive":
        raise ValueError("SDR TV BT.709 progressive output required")
    # Natural Expand uses the source sample rectangle, including non-square SAR handling.
    size=(a["width"],a["height"]) if route==ROUTES[0] else geometry(a,False)
    if (b["width"],b["height"])!=size:
        raise ValueError("output geometry differs: expected "+str(size))
    if sm.known_sar(b)!=(sm.known_sar(a) or 1):
        raise ValueError("sample aspect ratio differs")
    check_name(route,name)
    if [s.get("codec_name") for s in before["streams"] if s["codec_type"]=="audio"]!=[s.get("codec_name") for s in after["streams"] if s["codec_type"]=="audio"]:
        raise ValueError("audio codec topology differs")
    n=int(a["nb_read_frames"]);m=int(b["nb_read_frames"])
    x=next(t for t in sm.packet_timeline(before,sp) if t[0]=="video")
    y=next(t for t in sm.packet_timeline(after,dp) if t[0]=="video")
    if len(x[1])!=n or len(y[1])!=m or any(q<=p for p,q in zip(y[1],y[1][1:])):
        raise ValueError("video packet count/increasing PTS differs")
    if route==ROUTES[1]:
        evidence=verify_bob(before,after,sp,dp,log)
    elif route==ROUTES[2]:
        want=picture_pts(log)
        if abs(len(want)-2*n)>2 or not sm.r04_rate_matches(a,b):
            raise ValueError("SVP 2x cadence differs")
        evidence=check_clock(y[1],want,y[3])
        evidence.update(sm.verify_r03_packets(before,after,sp,dp,None))
    else:
        evidence=sm.verify_packets(before,after,sp,dp)
    if route==ROUTES[3]:
        evidence["hardware_decode"]=sm.r07_actual_hwd(log,graph_marker="[fgsfilm_gpu_video]",expected_frames=n)
    return dict(evidence,geometry="PASS",signal="PASS",frames="PASS",codec="PASS")

def self_test():
    names=("in_HEVC_LUT_test_FILMCLASSIC35D.mkv","in_HEVC_DI_BWC_FG_TEST_STR80_FILMCLASSIC35D_EXPNAT.mkv",
           "in_HEVC_SVP2x_FG_TEST_STR80_FILMCLASSIC35D_EXPNAT.mkv","in_HEVC_FILMCLASSIC35D_EXPNAT_HWD.mkv")
    for i,r in enumerate(ROUTES):
        check_name(r,names[i])
        try:check_name(r,names[(i+1)%4])
        except ValueError:pass
        else:raise AssertionError("wrong filename accepted")
    wrapper=(rb.HERE/"Run_R17Adapter.ps1").read_text(encoding="utf-8-sig")
    match=re.search(r"\[ValidateSet\(([^)]*)\)\]\[string\]\$ExpectRoute",wrapper)
    assert match and tuple(re.findall(r"'([^']+)'",match.group(1)))==ROUTES+("r19-hdr-svp-plate","r20-ai-plate","r23-hdr-ai-overlay","r23-hdr-ai-expand","r23-hdr-ai-overlay-grade","r23-hdr-sdr-ai-overlay","r24-hdr-sdr-ai-cpu-lut","r25-hdr-sdr-ai-gpu-lut","r26-hdr-sdr-ai-gpu-lut-plate","r27-hdr-sdr-ai-gpu-lut-plate-expand")
    print("PASS R17 route and naming dispatch (GPU NOT_RUN)")

def source_clip(source,kind,root,ffmpeg,ffprobe):
    if source is None:raise ValueError("source not selected")
    source=source.resolve(strict=True)
    info=json.loads(subprocess.run([str(ffprobe),"-v","error","-show_format","-show_streams","-of","json",str(source)],capture_output=True,check=True,timeout=30).stdout)
    sm.sdr_grade_defaults(sm.video(info))
    if float(info["format"]["duration"])>12:
        target=root/(kind+".mkv")
        clip(source,target,ffmpeg)
        source=target
    before=probe(source,ffprobe);v=sm.video(before)
    sm.sdr_grade_defaults(v)
    if (v.get("field_order") in FIELDS)!=(kind=="field"):raise ValueError("actual source field classification differs")
    return source,before,packets(source,ffprobe)

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for k in ("candidate","ffmpeg","out","proof","plate","sdr","field","svp-root"):p.add_argument("--"+k,type=Path)
    p.add_argument("--self-test",action="store_true")
    a=p.parse_args()
    if a.self_test:self_test();return 0
    if any(getattr(a,k) is None for k in ("candidate","ffmpeg","out","proof","plate")):p.error("runtime paths required")
    root=a.out.resolve()/("Results_RL_R17c_"+uuid.uuid4().hex[:12]);root.mkdir(parents=True)
    summary={"schema":1,"status":"FAIL","visual":"NOT_RUN","cases":[]};cancel=threading.Event()
    try:
        exe=a.candidate.resolve(strict=True);ffmpeg=a.ffmpeg.resolve(strict=True);ffprobe=ffmpeg.with_name("ffprobe.exe").resolve(strict=True)
        proof=dict(line.split("=",1) for line in a.proof.read_text(encoding="ascii").splitlines() if "=" in line)
        if rb.sha256(exe)!=proof.get("ExecutableSHA256","").lower():raise ValueError("EXE SHA256 mismatch")
        summary["commit"]=proof["GitCommit"];shutil.copy2(a.proof,root/"CI_PROOF.txt")
        plate=a.plate.resolve(strict=True);lut=root/"controlled.cube";write_lut(lut)
        summary["hashes"]={k:rb.sha256(v) for k,v in (("exe",exe),("ffmpeg",ffmpeg),("ffprobe",ffprobe),("plate",plate),("lut",lut),("adapter",rb.HERE/"RouteRuntimeAdapter.cs"))}
        sources={};errors={}
        for route in ROUTES:
            row={"route":route,"status":"NOT_RUN","visual":"NOT_RUN"};summary["cases"].append(row)
            if cancel.is_set():row["reason"]="cancelled";continue
            kind="field" if route==ROUTES[1] else "sdr"
            if route==ROUTES[2] and a.svp_root is None:row["reason"]="OpenSVPFlow unavailable";continue
            if kind not in sources and kind not in errors:
                try:
                    chosen=getattr(a,kind)
                    if kind=="field" and chosen is None:
                        if "sdr" not in sources:sources["sdr"]=source_clip(a.sdr,"sdr",root,ffmpeg,ffprobe)
                        # Only when no real BT.709 field asset exists, reuse the verified fixture helper.
                        chosen=derive(sources["sdr"][0],root/"derived_field.mkv",ffmpeg,ffprobe,True)
                        row["field_fixture"]="derived only because no suitable interlaced asset was located"
                    sources[kind]=source_clip(chosen,kind,root,ffmpeg,ffprobe)
                except Exception as exc:errors[kind]=repr(exc)
            if kind in errors:row["reason"]=errors[kind];continue
            case=root/route;case.mkdir();row["status"]="FAIL"
            try:
                source,before,sp=sources[kind]
                row["source"]=str(source);row["source_sha256"]=rb.sha256(source)
                write(case/"source_probe.json",before);write(case/"source_packets.json",sp)
                isolated=case/"isolated & ( ) ^ % !";isolated.mkdir()
                inp=isolated/("input"+source.suffix);shutil.copy2(source,inp)
                if rb.sha256(inp)!=row["source_sha256"]:raise ValueError("isolated input hash differs")
                argv=[rb.powershell_path(),"-NoProfile","-STA","-ExecutionPolicy","Bypass","-File",rb.HERE/"Run_R17Adapter.ps1","-Exe",exe,"-Root",isolated,"-InputFile",inp,"-Ffmpeg",ffmpeg,"-ExpectRoute",route]
                if route in ROUTES[1:3]:argv+=["-Plate",plate]
                if route==ROUTES[0]:argv+=["-Lut",lut]
                if route==ROUTES[2]:argv+=["-SvpRoot",a.svp_root.resolve(strict=True)]
                print("Running:",route,flush=True)
                row["process"]=rb.run_process(argv,root,case/"runtime.log",850,cancel)
                log=(case/"runtime.log").read_text(encoding="utf-8",errors="replace")
                outputs=list((isolated/"output").glob("*.mkv"))
                if len(outputs)==1:
                    output=outputs[0];row["output"]=str(output);row["output_sha256"]=rb.sha256(output)
                    after=probe(output,ffprobe);dp=packets(output,ffprobe)
                    write(case/"output_probe.json",after);write(case/"output_packets.json",dp)
                if "R12_CAPABILITY_NOT_RUN:" in log:
                    row.update(status="NOT_RUN",reason="real interop capability absent");continue
                if row["process"]["status"]!="PASS" or len(outputs)!=1 or "[RL R17] actual prepared graph PASS: "+route not in log:
                    raise ValueError("production path failed; see runtime.log")
                row["media"]=validate(route,before,after,sp,dp,output.name,log)
                for k in ("dup","drop"):
                    n=max([int(x) for x in re.findall(r"(?:%s_frames=|\b%s=)\s*(\d+)"%(k,k),log)],default=None)
                    row[k+"_frames"]=n
                    if n not in (None,0):raise ValueError("nonzero "+k)
                row["automatic"]="PASS"
                row["visual"]=review_output(route+" (check color, film border, grain, motion and sync)",output,opener=strict_open if os.name=="nt" else None,confirm=yes_no)
                row["status"]="PASS" if row["visual"]=="PASS" else "FAIL"
            except KeyboardInterrupt:cancel.set();row["reason"]="cancelled"
            except Exception as exc:row["reason"]=repr(exc)
        summary["visual"]=visual_status(summary["cases"])
        states=[r["status"] for r in summary["cases"]]
        summary["status"]="PASS" if states and all(x=="PASS" for x in states) else "PARTIAL" if "PASS" in states and "FAIL" not in states else "FAIL"
    except KeyboardInterrupt:summary["reason"]="cancelled"
    except Exception as exc:summary["reason"]=repr(exc)
    finally:
        write(root/"summary.json",summary);archive=root.with_suffix(".zip")
        with zipfile.ZipFile(archive,"w",zipfile.ZIP_DEFLATED) as z:
            for folder in [root]+[root/r for r in ROUTES]:
                if folder.is_dir():
                    for f in folder.iterdir():
                        if f.is_file() and f.suffix in (".json",".log",".txt",".cube"):z.write(f,f.relative_to(root))
        print(json.dumps(summary,ensure_ascii=False,indent=2));print("Return:",archive)
    return 0 if summary["status"]=="PASS" else 1

if __name__=="__main__":sys.exit(main())
