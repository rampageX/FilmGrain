# SPDX-License-Identifier: MIT
"""E7 producer-only swap against real FGS production preparation and execution."""
from pathlib import Path
from fractions import Fraction
import os,sys,subprocess,shutil,json,re,uuid,threading,zipfile,traceback,hashlib
HERE=Path(__file__).resolve().parent
ROOT=HERE
# CI layout and small delivery layout both reuse existing route helpers.
if not (HERE/"route_benchmark.py").is_file():
    sys.path.insert(0,str(HERE.parent/"route_liberation"))
import route_benchmark as rb
import runtime_smoke as sm
from r15_expand import probe,packets,geometry,write
from r13_hdr_expand import picture_pts,check_clock,strict_open,yes_no,write_lut
from r12_mixed_601 import canvas
from runtime_batch import review_output
from r04_digital_batch import clip
FF=Path(r"E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe")
FGS=Path(r"E:\EnCoder\FilmGrain_Studio")
MEDIA=Path(r"H:\Tester & ( ) ^ % ! -=\Benchmark")
PLATE=Path(r"D:\Film_Grain\1080p\Kodak_Vision3_250D_1920x1080_24fps.mov")
CASES=(("SDR_mixed","r12-mixed-svp","1080p SDR 50 RateUnknown 28s H264.ts","bt709"),
       ("PQ_plate","r19-hdr-svp-plate","1080p HDR 59.94 30s HEVC.mkv","smpte2084"),
       ("HLG_plate","r19-hdr-svp-plate","1080p HLG 50 30s HEVC.mp4","arib-std-b67"))
def need(ok,msg):
    if not ok:raise ValueError(msg)
def sha(p):return rb.sha256(p)
def read(p):return p.read_text(encoding="utf-8-sig",errors="replace")
def parse_swap(log):
    m=re.findall(r"\[E7\] CONSUMER_BEFORE=([0-9a-f]{64}) CONSUMER_AFTER=([0-9a-f]{64})",log)
    need(len(m)==1 and m[0][0]==m[0][1],"Consumer graph identity missing")
    need("[E7] producer-only swap PASS" in log,"Swap marker missing")
    need(re.search(r"starting pipe: .*EchoProducer\.exe -> ",log,re.I),"EchoProducer not executed")
    native=re.findall(r"ECHO_STATS=(\{[^\r\n]+\})",log)
    need(len(native)==1 and "decoder_exit=0 interpolation_exit=0" in log,"Native producer statistics missing")
    return {"consumer_sha256":m[0][0],"native":json.loads(native[0])}
def validate(kind,before,after,sp,dp,log):
    s,o=sm.video(before),sm.video(after)
    tr=next(c[3] for c in CASES if c[0]==kind)
    size=canvas(1264,696) if kind=="SDR_mixed" else geometry(s,False)
    need((o["width"],o["height"])==size,"Expand geometry differs")
    need(o.get("codec_name")=="hevc" and o.get("pix_fmt")=="yuv420p10le","HEVC Main10 required")
    tags={"color_range":"tv","color_space":"bt709" if tr=="bt709" else "bt2020nc","color_primaries":"bt709" if tr=="bt709" else "bt2020","color_transfer":tr}
    need(all(o.get(k)==v for k,v in tags.items()),"Output color signal differs: "+repr({k:o.get(k) for k in tags}))
    evidence=parse_swap(log)
    track=next(t for t in sm.packet_timeline(after,dp) if t[0]=="video")
    evidence["clock"]=check_clock(track[1],picture_pts(log),track[3])
    native=evidence["native"]
    need(native["input_frames"]==int(s["nb_read_frames"]),"Source decode frame count differs")
    need(len(track[1])==native["output_frames"]==int(o["nb_read_frames"]),"Producer/encoder frame count differs")
    need(native["generated_frames"]>0,"No interpolated frames")
    evidence["packets"]=sm.verify_r03_packets(before,after,sp,dp,None)
    return evidence
def main():
    if sys.argv[1:]==["--self-test"]:
        h="a"*64
        x="[E7] CONSUMER_BEFORE="+h+" CONSUMER_AFTER="+h+"\n[E7] producer-only swap PASS\nstarting pipe: C:\\EchoProducer.exe -> ffmpeg.exe\nECHO_STATS={\"input_frames\":10}\ndecoder_exit=0 interpolation_exit=0"
        assert parse_swap(x)["native"]["input_frames"]==10
        try:parse_swap(x.replace("CONSUMER_AFTER="+h,"CONSUMER_AFTER="+"b"*64))
        except ValueError:pass
        else:raise AssertionError("changed graph accepted")
        assert canvas(1264,696)==(1444,944)
        print("PASS E7 result contract (no GPU)")
        return 0
    root=ROOT/("Results_EchoFG_E7_"+uuid.uuid4().hex[:8]);root.mkdir()
    summary={"status":"FAIL","cases":[],"scope":"unmodified FGS production core; test-only swap"}
    cancel=threading.Event()
    try:
        exe=ROOT/"FilmGrain_Studio_E7_R5C8.exe";producer=ROOT/"EchoProducer.exe"
        manifest=json.loads(read(ROOT/"E7_MANIFEST.json"))
        for name,expected in manifest["files"].items():
            need(sha(ROOT/name)==expected,"File hash mismatch: "+name)
        summary["manifest"]=manifest
        ff=FF.resolve(strict=True);fp=ff.with_name("ffprobe.exe")
        svp=(FGS/"_OpenSVPFlow").resolve(strict=True)
        need(shutil.disk_usage(root).free>=4*1024**3,"Need 4 GiB scratch")
        media=MEDIA if MEDIA.is_dir() else Path(r"H:\Tester\Benchmark")
        lut=root/"controlled.cube";write_lut(lut)
        plate=PLATE
        summary["hashes"]={"ffmpeg":sha(ff),"ffprobe":sha(fp),"lut":sha(lut)}
        if plate.is_file():summary["hashes"]["plate"]=sha(plate)
        for kind,route,name,tr in CASES:
            folder=root/kind;folder.mkdir()
            row={"case":kind,"route":route,"status":"FAIL","visual":"NOT_RUN"};summary["cases"].append(row)
            try:
                source=media/name
                if not source.is_file():row.update(status="NOT_RUN",reason="Known source unavailable");continue
                if route=="r19-hdr-svp-plate" and not plate.is_file():row.update(status="NOT_RUN",reason="Grain Plate unavailable");continue
                print("Running",kind,flush=True)
                row.update(source=str(source),source_sha256=sha(source))
                workspace=folder/"isolated & ( ) ^ % ! 中文";workspace.mkdir()
                # Use the existing lossless short remux helper; retain source files unchanged.
                inp=workspace/"input.mkv";clip(source,inp,ff)
                before=probe(inp,fp);sp=packets(inp,fp)
                write(folder/"source_probe.json",before);write(folder/"source_packets.json",sp)
                row["fixture_sha256"]=sha(inp)
                args=[rb.powershell_path(),"-NoProfile","-STA","-ExecutionPolicy","Bypass","-File",HERE/"Run_E7Adapter.ps1",
                      "-Exe",exe,"-Root",workspace,"-InputFile",inp,"-Ffmpeg",ff,"-SvpRoot",svp,"-Producer",producer,"-ExpectRoute",route]
                args+=["-Lut",lut] if kind=="SDR_mixed" else ["-Plate",plate]
                log_path=folder/"runtime.log"
                row["process"]=rb.run_process(args,folder,log_path,850,cancel)
                log=read(log_path)
                outputs=list((workspace/"output").glob("*.mkv"))
                if len(outputs)==1:
                    output=outputs[0];row.update(output=str(output),output_sha256=sha(output))
                    after=probe(output,fp);dp=packets(output,fp)
                    write(folder/"output_probe.json",after);write(folder/"output_packets.json",dp)
                need(row["process"]["status"]=="PASS" and len(outputs)==1,"Production execution failed; inspect runtime.log")
                marker="[RL R12] actual prepared graph PASS: " if kind=="SDR_mixed" else "[RL R17] actual prepared graph PASS: "
                need(marker+route in log,"Existing route observer did not pass")
                row["evidence"]=validate(kind,before,after,sp,dp,log)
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
            # Do not traverse isolated workspace, media, or any SVP junction.
            for p in [root/"summary.json"]+[p for c in summary["cases"] for p in (root/c["case"]).glob("*") if p.is_file() and p.suffix in (".log",".json",".txt")]:
                z.write(p,p.relative_to(root))
        print("STATUS="+summary["status"]+"\nRESULTS="+str(archive),flush=True)
    return 0 if summary["status"]=="PASS" else 1
if __name__=="__main__":sys.exit(main())
