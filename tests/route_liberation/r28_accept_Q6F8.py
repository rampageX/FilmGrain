"""R28 concentrated, production AV1 film border validation."""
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

GROUPS = (
    ("sdr", ("r28-sdr-lut","r28-sdr-lut-overlay","r28-sdr-lut-resize","r28-sdr-lut-expand-native")),
    ("pq", ("r28-pq-lut","r28-pq-lut-expand")),
    ("hlg", ("r28-hlg-lut-overlay",)),
    ("pq", ("r28-pq-ai-lut-overlay","r28-pq-ai-lut-overlay-native")),
    ("hlg", ("r28-hlg-ai-lut",)),
)
HDR_PRESERVE_GROUPS = {"pq": (("pq", ("r28-pq-preserve-lut",)),), "hlg": (("hlg", ("r28-hlg-preserve-lut",)),)}
HDR_MIXED_GROUPS = (
    ("pq", ("r28-pq-preserve-lut-resize",)),
    ("pq", ("r28-pq-preserve-lut-overlay",)),
    ("hlg", ("r28-hlg-preserve-lut-overlay",)),
    ("hlg", ("r28-hlg-preserve-lut-expand",)),
)
D7M3_GROUPS = (
    ("pq", ("r28-pq-preserve-lut-pc",)),
    ("hlg", ("r28-hlg-preserve-lut-pc",)),
    ("sdr", ("r28-sdr-lut-digital",)),
)
FIELDS={"tt","tb","bt","bb"}
SDR={"color_range":"tv","color_space":"bt709","color_primaries":"bt709","color_transfer":"bt709"}

def signal(v,kind,pc=False):
    if kind=="sdr":
        sm.sdr_grade_defaults(v,allow_pc=True)
        return
    transfer="smpte2084" if kind=="pq" else "arib-std-b67"
    if any(v.get(k)!=x for k,x in {"color_range":"pc" if pc else "tv","color_space":"bt2020nc","color_primaries":"bt2020","color_transfer":transfer}.items()):
        raise ValueError("source does not match "+kind+(" PC" if pc else " TV")+" BT.2020")

def check_name(route,name):
    stem=Path(name).stem
    expand="-expand" in route
    if "_AV1_" not in stem or "_75_G" not in stem or ("_FILMCLASSIC35" in stem)!=("-overlay" in route or expand) or ("_EXPNAT" in stem)!=expand:
        raise ValueError("unexpected output name: "+name)
    if ("_GS_" in stem)!= route.endswith(("-native","-digital")):
        raise ValueError("grain output token differs: "+name)
    if Path(name).suffix.lower()!=(".mp4" if "-expand" in route else ".mkv"):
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
    want=dict(SDR)
    if "-preserve-lut" in route:
        want.update(color_space="bt2020nc",color_primaries="bt2020",color_transfer="smpte2084" if kind=="pq" else "arib-std-b67")
    if route.endswith("-pc"):want["color_range"]="pc"
    if kind=="sdr":want["color_range"]=sm.sdr_grade_range(a)
    if any(b.get(k)!=v for k,v in want.items()):raise ValueError("output color signal differs: "+str(want))
    expand="-expand" in route
    size=geometry(a,False) if expand else (a["width"],a["height"])
    if "-resize" in route:
        ratio=Fraction(a["width"],a["height"])*(sm.known_sar(a) or 1)
        even=lambda x:max(2,2*int(x/2+Fraction(1,2)))
        size=(1280,min(720,even(Fraction(1280)/ratio))) if ratio>=Fraction(1280,720) else (min(1280,even(720*ratio)),720)
    if (b["width"],b["height"])!=size:raise ValueError("output size differs: "+str(size))
    if (sm.known_sar(b) or 1)!=(1 if "-resize" in route else (sm.known_sar(a) or 1)):
        raise ValueError("sample aspect ratio differs")
    ai="-ai-" in route
    n=int(a["nb_read_frames"])
    if int(b["nb_read_frames"])!=(2*n-1 if ai else n):raise ValueError("decoded frame count changed")
    x=sm.packet_timeline(before,sp);y=sm.packet_timeline(after,dp)
    xv=[t for t in x if t[0]=="video"];yv=[t for t in y if t[0]=="video"]
    xa=[t for t in x if t[0]=="audio"];ya=[t for t in y if t[0]=="audio"]
    if len(xv)!=1 or len(yv)!=1 or len(xa)!=len(ya):raise ValueError("track topology changed")
    u,v=xv[0],yv[0]
    expected=u[1]
    if ai:
        expected=[p for x,y in zip(u[1],u[1][1:]) for p in (x,(x+y)/2)]+[u[1][-1]]
    if len(expected)!=len(v[1]) or any(q<=p for p,q in zip(v[1],v[1][1:])):raise ValueError("video PTS count/order changed")
    tol=max(Fraction(2,1000),u[3]+v[3])
    worst=max(abs((p-u[1][0])-(q-v[1][0])) for p,q in zip(expected,v[1]))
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
            if not expand or bc[i]!="aac":raise ValueError("unexpected audio conversion")
            if abs((p[1][0]-u[1][0])-(q[1][0]-v[1][0]))>Fraction(1,10) or abs((p[1][-1]-u[1][0])-(q[1][-1]-v[1][0]))>Fraction(1,10):raise ValueError("AAC A/V endpoints differ")
            audio.append("AAC_CONVERT_PASS")
    return {"geometry":"PASS","signal":"PASS","frames":"PASS","packet_timeline":"PASS","max_relative_pts_error_seconds":float(worst),"audio":audio}

def self_test():
    for kind,routes in GROUPS+HDR_MIXED_GROUPS+D7M3_GROUPS:
        for r in routes:
            name="in_AV1_FAST_VBR20000"+("_GS_TEST" if r.endswith(("-native","-digital")) else "")+"_LUT_test_75_G"+("_FILMCLASSIC35D" if "-overlay" in r or "-expand" in r else "")+("_EXPNAT.mp4" if "-expand" in r else ".mkv")
            check_name(r,name)
            try:check_name(r,name.replace("_75_G","_75_C"))
            except ValueError:pass
            else:raise AssertionError("missing GPU name guard")
    assert len({r for _,rs in GROUPS for r in rs})==10
    # No duration gate; MP4 Expand (including names ending in -expand) may use AAC policy.
    assert "-expand" in "r28-pq-lut-expand"
    print("PASS R28 test route/name dispatch; GPU NOT_RUN")

def source_clip(source,kind,root,ffmpeg,ffprobe,pc=False):
    if source is None:raise ValueError("source not selected")
    source=source.resolve(strict=True)
    info=json.loads(subprocess.run([str(ffprobe),"-v","error","-show_format","-show_streams","-of","json",str(source)],capture_output=True,check=True,timeout=30).stdout)
    signal(sm.video(info),kind,pc)
    if kind=="sdr" and sm.sdr_grade_range(sm.video(info))!="tv":
        raise ValueError("AV1 S4 GPU SDR route requires effective BT.709 TV range")
    if sm.video(info).get("field_order") in FIELDS:raise ValueError("R28 temporal border is outside this acceptance")
    original=source
    # No fixed-duration sample gate; run the existing selected source.
    before=probe(source,ffprobe);signal(sm.video(before),kind,pc)
    return source,before,packets(source,ffprobe),original

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for k in ("candidate","ffmpeg","out","proof","sdr","pq","hlg","grav","lut","nvenc"):
        default=os.environ.get("FGS_R28_"+k.upper()) if k in ("sdr","pq","hlg") else None
        p.add_argument("--"+k,type=Path,default=Path(default) if default else None)
    p.add_argument("--self-test",action="store_true")
    preserve_args=p.add_mutually_exclusive_group()
    preserve_args.add_argument("--hdr-preserve-pq",action="store_true")
    preserve_args.add_argument("--hdr-preserve-hlg",action="store_true")
    preserve_args.add_argument("--hdr-preserve-mixed",action="store_true")
    preserve_args.add_argument("--d7m3-production",action="store_true")
    a=p.parse_args()
    if a.self_test:self_test();return 0
    preserve_kind="pq" if a.hdr_preserve_pq else "hlg" if a.hdr_preserve_hlg else None
    groups=D7M3_GROUPS if a.d7m3_production else HDR_MIXED_GROUPS if a.hdr_preserve_mixed else HDR_PRESERVE_GROUPS[preserve_kind] if preserve_kind else GROUPS
    if any(getattr(a,k) is None for k in ("candidate","ffmpeg","out","proof","lut")):p.error("runtime paths required")
    prefix="Results_AV1_D7M3_Production_" if a.d7m3_production else "Results_AV1_HDR_Mixed_LUT_" if a.hdr_preserve_mixed else "Results_AV1_HDR10_LUT_" if a.hdr_preserve_pq else "Results_AV1_HLG_LUT_" if a.hdr_preserve_hlg else "Results_RL_R28_"
    root=a.out.resolve()/(prefix+uuid.uuid4().hex[:12]);root.mkdir(parents=True)
    summary={"schema":1,"status":"FAIL","visual":"NOT_RUN","cases":[]};cancel=threading.Event()
    try:
        exe=a.candidate.resolve(strict=True);ffmpeg=a.ffmpeg.resolve(strict=True);ffprobe=ffmpeg.with_name("ffprobe.exe").resolve(strict=True)
        proof=dict(line.split("=",1) for line in a.proof.read_text(encoding="ascii").splitlines() if "=" in line)
        if rb.sha256(exe)!=proof.get("ExecutableSHA256","").lower():raise ValueError("EXE SHA256 mismatch")
        summary["commit"]=proof["GitCommit"];summary["mode"]="R28 AV1 GPU normalized LUT and HDR-to-SDR AI";shutil.copy2(a.proof,root/"CI_PROOF.txt")
        selected_lut=a.lut.resolve(strict=True)
        summary["lut"]={"path":str(selected_lut),"sha256":rb.sha256(selected_lut)}
        summary["hashes"]={k:rb.sha256(v) for k,v in (("exe",exe),("ffmpeg",ffmpeg),("ffprobe",ffprobe),("adapter",rb.HERE/"RouteRuntimeAdapter.cs"),("lut",selected_lut))}
        for tool in ("grav","nvenc"):
            value=getattr(a,tool)
            if value:
                tool_path=value if tool=="grav" else value/"NVEncC64.exe"
                if tool_path.is_file():summary["hashes"][tool]=rb.sha256(tool_path)
        if preserve_kind:
            import hdr_preserve_fixture
            setattr(a,preserve_kind,hdr_preserve_fixture.produce(ffmpeg,root,hlg=a.hdr_preserve_hlg))
            summary["mode"]="AV1 "+preserve_kind.upper()+" Preserve GPU LUT"
        if a.hdr_preserve_mixed:
            import hdr_preserve_fixture
            summary["mode"]="AV1 HDR Preserve GPU LUT with geometry and borders"
            for kind in ("pq","hlg"):
                fixture_dir=root/(kind+"_fixture");fixture_dir.mkdir()
                setattr(a,kind,hdr_preserve_fixture.produce(ffmpeg,fixture_dir,hlg=kind=="hlg",mixed=True))
        if a.d7m3_production:
            import hdr_preserve_fixture
            summary["mode"]="D7M3 AV1 PC HDR and SDR GPU quantization"
            for kind in ("pq","hlg"):
                fixture_dir=root/(kind+"_fixture");fixture_dir.mkdir()
                setattr(a,kind,hdr_preserve_fixture.produce(ffmpeg,fixture_dir,hlg=kind=="hlg",mixed=True,pc=True))
            a.sdr=root/"SDR_Digital_Grain_fixture.mkv"
            cmd=[str(ffmpeg),"-hide_banner","-nostdin","-loglevel","error",
                 "-f","lavfi","-i","testsrc2=size=1920x1080:rate=24000/1001",
                 "-f","lavfi","-i","sine=frequency=440:sample_rate=48000:duration=2.002",
                 "-map","0:v:0","-map","1:a:0","-frames:v","48","-c:v","ffv1","-pix_fmt","yuv420p10le",
                 "-color_range","tv","-colorspace","bt709","-color_primaries","bt709","-color_trc","bt709",
                 "-field_order","progressive","-c:a","aac","-b:a","128k",str(a.sdr)]
            with (root/"SDR_fixture.log").open("w",encoding="utf-8") as log:
                subprocess.run(cmd,stdout=log,stderr=subprocess.STDOUT,check=True,timeout=90)
        sources={};errors={}
        for kind,routes in groups:
            gate=True
            for route in routes:
                row={"route":route,"status":"NOT_RUN","visual":"NOT_RUN"};summary["cases"].append(row)
                if cancel.is_set() or not gate:row["reason"]="group representative failed or cancelled";continue
                if route.endswith("-native") and not a.grav:row["reason"]="grav1synth unavailable";continue
                if "-ai-" in route and not a.nvenc:row["reason"]="NVEncC unavailable";continue
                if kind not in sources and kind not in errors:
                    try:sources[kind]=source_clip(getattr(a,kind),kind,root,ffmpeg,ffprobe,pc=a.d7m3_production and kind!="sdr")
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
                    case_lut=(rb.HERE/"R28_Reference_LUT.cube").resolve(strict=True) if a.d7m3_production and kind=="sdr" else selected_lut
                    row["lut_sha256"]=rb.sha256(case_lut)
                    argv=[rb.powershell_path(),"-NoProfile","-STA","-ExecutionPolicy","Bypass","-File",rb.HERE/"Run_R28Adapter_Q6F8.ps1","-Exe",exe,"-Root",isolated,"-InputFile",inp,"-Ffmpeg",ffmpeg,"-ExpectRoute",route,"-Lut",case_lut]
                    if a.nvenc:argv+=["-Nvenc",a.nvenc.resolve(strict=True)]
                    if a.grav:argv+=["-Grav",a.grav.resolve(strict=True)]
                    print("Running:",route,flush=True)
                    row["process"]=rb.run_process(argv,root,case/"runtime.log",max(850,int(float(before["format"]["duration"])*12)+400),cancel)
                    log=(case/"runtime.log").read_text(encoding="utf-8",errors="replace")
                    outputs=[f for f in (isolated/"output").glob("*") if f.suffix.lower() in (".mkv",".mp4")]
                    if len(outputs)==1:
                        output=outputs[0];row["output"]=str(output);row["output_sha256"]=rb.sha256(output)
                        after=probe(output,ffprobe);dp=packets(output,ffprobe)
                        write(case/"output_probe.json",after);write(case/"output_packets.json",dp)
                    if row["process"]["status"]!="PASS" or len(outputs)!=1 or "[RL R28] actual prepared graph PASS: "+route not in log:
                        # Preserve and report the actual failure rather than hiding the
                        # reason behind a generic production-path assertion.
                        errors_found=[x.strip() for x in log.splitlines() if "Exception calling" in x or "Production preparation rejected" in x or "RL-R02b" in x or "Error" in x]
                        raise ValueError("production path failed: "+(" | ".join(errors_found[-3:]) if errors_found else str(row["process"])))
                    row["media"]=validate(route,kind,before,after,sp,dp,output.name,log)
                    row["grain_headers"]=grain_headers(output,ffmpeg,case,route.endswith("-native"))
                    if preserve_kind or (a.d7m3_production and kind!="sdr"):
                        if kind=="pq" and ("MDCV=有 CLLI=有" not in log or "source-proven HDR OBU stream" not in log):
                            raise ValueError("source-proven MDCV and CLLI execution evidence missing")
                        row["pixel_reference"]=hdr_preserve_fixture.compare(ffmpeg,inp,output,case_lut,case,pc=a.d7m3_production)
                        write(case/"pixel_reference.json",row["pixel_reference"])
                        if any(plane["p95_abs"]>12 for plane in row["pixel_reference"].values()):
                            raise ValueError("HDR encoded flat-patch P95 exceeds 12 code values vs CPU LUT")
                    if a.hdr_preserve_mixed:
                        if kind=="pq" and ("MDCV=有 CLLI=有" not in log or "source-proven HDR OBU stream" not in log):
                            raise ValueError("source-proven HDR10 MDCV/CLLI verification missing")
                        if row["media"]["audio"]!=["COPY_PASS"]:
                            raise ValueError("controlled AAC source packet retention not proven")
                        row["pixel_reference"]="NOT_APPLICABLE_GEOMETRY_CHANGED"
                    if a.d7m3_production and row["media"]["audio"]!=["COPY_PASS"]:
                        raise ValueError("controlled AAC source packet retention not proven")
                    row["automatic"]="PASS"
                    row["visual"]=review_output(route+" (check LUT color, border geometry, grain, motion and sync)",output,opener=strict_open if os.name=="nt" else None,confirm=yes_no)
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
