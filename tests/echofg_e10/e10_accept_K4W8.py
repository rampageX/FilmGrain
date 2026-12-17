# SPDX-License-Identifier: MIT
"""E10: directed production routes, isolated actual GUI, and preview encode."""
from pathlib import Path
from fractions import Fraction
import os,sys,json,re,shutil,subprocess,threading,traceback,uuid,zipfile
HERE=Path(__file__).resolve().parent
if not (HERE/"route_benchmark.py").is_file():
    sys.path.insert(0,str(HERE.parent/"route_liberation"))
import route_benchmark as rb
import runtime_smoke as sm
from r15_expand import probe,packets,write
from r13_hdr_expand import check_clock,strict_open
from runtime_batch import review_output
from r04_digital_batch import clip
HOME=Path(r"E:\EnCoder\FilmGrain_Studio")
BENCH=Path(r"H:\Tester & ( ) ^ % ! -=\Benchmark")
if not BENCH.is_dir():BENCH=Path(r"H:\Tester\Benchmark")
MISSING=(None,"","unknown","unspecified")
CASES=(("PQ_AV1_HWD","pq-av1","pq"),("4K_SDR_H264_HWD","sdr-h264","4k"),("PC_P12_HEVC","pq-p12","p12"))
def need(ok,msg):
    if not ok:raise ValueError(msg)
def read(p):return p.read_text(encoding="utf-8-sig",errors="replace")
def ask(prompt):
    if os.name!="nt":return input(prompt+" [y/N] ").lower().strip()=="y"
    import ctypes
    return ctypes.windll.user32.MessageBoxW(0,prompt,"FGS EchoFG E10",0x4|0x100|0x10000)==6
def header(fp,path):
    out=subprocess.run([str(fp),"-v","error","-show_streams","-show_format","-of","json",str(path)],capture_output=True,check=True,timeout=30,shell=False)
    return json.loads(out.stdout)
def suitable(v,kind):
    if v.get("field_order") in ("tt","tb","bt","bb"):return False
    if kind=="4k":
        return ((v.get("width",0)>=3840 or v.get("height",0)>=2160)
            and v.get("pix_fmt")=="yuv420p"
            and v.get("color_range") in MISSING+("tv",)
            and all(v.get(k) in MISSING+("bt709",) for k in ("color_space","color_primaries","color_transfer")))
    return (v.get("color_transfer")=="smpte2084" and v.get("color_space")=="bt2020nc"
        and v.get("color_primaries")=="bt2020" and v.get("color_range") in (("pc",) if kind=="p12" else MISSING+("tv","pc"))
        and v.get("pix_fmt")==("yuv420p12le" if kind=="p12" else "yuv420p10le"))
def pick(fp,kind,required=True):
    state=Path(os.environ.get("LOCALAPPDATA",str(HERE)))/"FilmGrainStudio"/"EchoFG_E10_TestPaths.json"
    try:cache=json.loads(read(state))
    except Exception:cache={}
    known={"pq":"1080p HDR 59.94 30s HEVC.mkv","4k":"2160p SDR-Untagged 23.98 110s VP9.mkv"}
    items=[Path(cache[kind])] if cache.get(kind) else []
    if kind in known:items.append(BENCH/known[kind])
    if BENCH.is_dir():items+=sorted((p for p in BENCH.iterdir() if p.is_file() and p.suffix.lower() in (".mkv",".mp4",".mov",".ts",".m2ts",".avi",".webm")),key=lambda p:p.stat().st_size)
    def valid(p):
        try:return p.is_file() and suitable(sm.video(header(fp,p)),kind)
        except Exception:return False
    def save(p):
        cache[kind]=str(p.resolve())
        try:state.parent.mkdir(parents=True,exist_ok=True);write(state,cache)
        except OSError:pass
        return p.resolve()
    for p in dict.fromkeys(items):
        if valid(p):return save(p)
    if not required:return None
    if os.name=="nt":
        cmd="Add-Type -AssemblyName System.Windows.Forms; [Console]::OutputEncoding=New-Object System.Text.UTF8Encoding($false); $d=New-Object System.Windows.Forms.OpenFileDialog; $d.Title='EchoFG E10: select "+kind+" source'; $d.Filter='Video|*.mkv;*.mp4;*.mov;*.ts;*.m2ts;*.avi;*.webm|All|*.*'; $d.InitialDirectory=$env:FGS_E10_INITIAL; if($d.ShowDialog() -eq 'OK'){[Console]::WriteLine($d.FileName)}"
        env=dict(os.environ,FGS_E10_INITIAL=str(BENCH))
        while True:
            p=subprocess.run([str(rb.powershell_path()),"-NoProfile","-STA","-Command",cmd],capture_output=True,timeout=600,env=env,shell=False)
            path=p.stdout.decode("utf-8-sig",errors="replace").strip()
            if not path:return None
            if valid(Path(path)):return save(Path(path))
            if not ask("Selected file does not meet "+kind+" signal/pixel requirements. Select another?"):return None
    return None
def evidence(log,variant):
    need("[E10] prepared production graph PASS" in log and "PASS E10 actual production execution" in log,"Actual production markers missing")
    need(re.search(r"starting pipe: .*EchoProducer\.exe -> ",log,re.I),"EchoProducer not executed")
    need("encoder_exit=0 producer_exit=0" in log and "decoder_exit=0 interpolation_exit=0" in log,"Pipe exits missing")
    rows=re.findall(r"ECHO_STATS=(\{[^\r\n]+\})",log)
    need(len(rows)==1,"Exactly one native statistics record required")
    result={"native":json.loads(rows[0])}
    if variant=="pq-p12":
        need("decode_requested=cpu surface=none" in log,"Explicit P12 software decode not observed")
        result["backend"]="cpu"
    else:
        m=re.search(r"decode_requested=(cuda|d3d11va) surface=(nv12|p010le)",log)
        need(m,"Requested hardware decoder missing")
        need(m[2]==("nv12" if variant=="sdr-h264" else "p010le"),"Unexpected hardware surface")
        fmt="cuda" if m[1]=="cuda" else "d3d11"
        need(re.search(r"Format "+fmt+r" chosen by get_format",log,re.I),"Hardware decode not actually selected")
        result.update(backend=m[1],surface=m[2])
    return result
def validate(variant,before,after,sp,dp,log):
    s,o=sm.video(before),sm.video(after);ev=evidence(log,variant);n=ev["native"]
    need((s["width"],s["height"])==(o["width"],o["height"]),"Output geometry differs")
    codec={"pq-av1":"av1","sdr-h264":"h264","pq-p12":"hevc"}[variant]
    need(o.get("codec_name")==codec and o.get("pix_fmt")==("yuv420p" if codec=="h264" else "yuv420p10le"),"Output codec/depth differs")
    if codec=="h264":
        expected={"color_range":"tv","color_space":"bt709","color_primaries":"bt709","color_transfer":"bt709"}
        need(all(o.get(k) in MISSING+(v,) for k,v in expected.items()),"SDR signal conflicts")
    else:
        expected={"color_range":"pc" if s.get("color_range")=="pc" else "tv","color_space":"bt2020nc","color_primaries":"bt2020","color_transfer":"smpte2084"}
        need(all(o.get(k)==v for k,v in expected.items()),"HDR signal differs")
    ev["output_tags"]={k:o.get(k) for k in expected}
    track=next(t for t in sm.packet_timeline(after,dp) if t[0]=="video")
    need(n["input_frames"]==int(s["nb_read_frames"]),"Decoded frame count differs")
    need(n["output_frames"]==2*n["input_frames"]-1==len(track[1])==int(o["nb_read_frames"]),"Interpolated frame count differs")
    need(n["generated_frames"]>0,"No generated frames")
    target=2*Fraction(s["avg_frame_rate"])
    ev["clock"]=check_clock(track[1],[Fraction(i)/target for i in range(len(track[1]))],track[3])
    ev["packets"]=sm.verify_r03_packets(before,after,sp,dp,None)
    return ev
def short_input(source,workspace,ff,fp):
    meta=header(fp,source)
    try:duration=float(meta["format"]["duration"])
    except Exception:duration=999
    if duration<=10:
        inp=workspace/("input"+source.suffix.lower());shutil.copy2(source,inp)
    else:
        inp=workspace/"input.mkv";clip(source,inp,ff)
    return inp
def p12_fixture(pq,workspace,ff,fp):
    inp=workspace/"input_pc_p12.mkv"
    sr=sm.video(header(fp,pq)).get("color_range")
    ir="pc" if sr=="pc" else "tv"
    args=[ff,"-hide_banner","-nostdin","-n","-i",pq,"-t","4","-map","0:v:0","-map","0:a?",
          "-vf","scale=in_range="+ir+":out_range=pc,format=yuv420p12le","-c:v","ffv1","-level","3",
          "-color_range","pc","-colorspace","bt2020nc","-color_primaries","bt2020","-color_trc","smpte2084","-c:a","copy",inp]
    with (workspace.parent/"fixture.log").open("wb") as log:
        subprocess.run([str(x) for x in args],stdout=log,stderr=subprocess.STDOUT,check=True,timeout=300,shell=False)
    need(suitable(sm.video(header(fp,inp)),"p12"),"Generated fixture does not have PC/P12/PQ signal")
    return inp
def gui_test(root,exe,pq,ff,fp):
    case=root/"UI_PREVIEW";case.mkdir()
    row={"case":"UI_PREVIEW","status":"FAIL","visual":"NOT_RUN"}
    try:
        need(pq is not None,"PQ source unavailable")
        need((HOME/"Lang").is_dir() and (HOME/"GpuAdvancedPreview"/"fgs_gpu_preview.exe").is_file(),"Installed stable UI assets or preview renderer missing")
        app=case/"UI & ( ) ^ % ! 中文";app.mkdir()
        shutil.copy2(exe,app/"FilmGrain_Studio.exe")
        shutil.copy2(HERE/"FilmGrain_Config.default.ini",app)
        shutil.copytree(HERE/"_EchoFG",app/"_EchoFG")
        for rel in ("Lang","GpuAdvancedPreview","_AV1_Grain_Tables","_LUT_Tools/FilmLut","Presets/Initial"):
            if (HOME/rel).is_dir():
                shutil.copytree(HOME/rel,app/rel,ignore=shutil.ignore_patterns("FilmGrain_Language.ini"))
        for rel in ("Utils/FGS.ico","_LUT_Tools/LUT_Reference_Default.jpg"):
            if (HOME/rel).is_file():
                (app/rel).parent.mkdir(parents=True,exist_ok=True);shutil.copy2(HOME/rel,app/rel)
        output=case/"output";output.mkdir()
        temp=case/"temp";temp.mkdir()
        grav=Path(r"E:\EnCoder\FFMpeg\grav1synth\grav1synth.exe")
        cfg={"FFMPEG_DIR":str(ff.parent),"GRAV1SYNTH":str(grav),"NVENC_DIR":r"E:\EnCoder\FFMpeg\NVEncC","SETUP_VERSION":"2","UI_THEME":"DARK","GRAIN_ENABLED":"false","GPU_DECODE":"true","HDR_POLICY":"PRESERVE","INTERPOLATION_TARGET_FPS":"2x","ECHO_SCENE_THRESHOLD":"10","ECHO_SYNTH_SCALE":"2","OUTPUT_MODE":"CUSTOM","OUTPUT_CUSTOM_DIR":str(output),"TEMP_MODE":"CUSTOM","TEMP_CUSTOM_DIR":str(temp)}
        (app/"FilmGrain_Config.ini").write_text("\n".join(k+"="+v for k,v in cfg.items())+"\n",encoding="utf-8-sig")
        row["renderer_sha256"]=rb.sha256(app/"GpuAdvancedPreview"/"fgs_gpu_preview.exe")
        row["source_sha256"]=rb.sha256(pq)
        if not ask("E10 UI: close any other FGS instance. The isolated candidate will open a PQ source with EchoFG selected. Check dark-mode startup, the EchoFG quick settings and Advanced GPU Preview (seek/apply). Then enable Preview encode (5 seconds, start 00:00:00), keep EchoFG, run it, and close the candidate after completion. Ready?"):
            row.update(status="NOT_RUN",reason="UI not started");return row
        env=dict(os.environ);env.pop("FGS_GPU_PREVIEW_EXE",None)
        p=subprocess.run([str(app/"FilmGrain_Studio.exe"),"--interpolation=echofg",str(pq)],cwd=app,env=env,timeout=1800,shell=False)
        row["exit_code"]=p.returncode
        logs=list((app/"Logs").glob("FGS_Task_*.log"))
        for i,path in enumerate(logs):shutil.copy2(path,case/("task_"+str(i)+".log"))
        for i,path in enumerate((app/"Logs").glob("FGS_Session_*.log")):shutil.copy2(path,case/("session_"+str(i)+".log"))
        files=[f for f in output.rglob("*") if f.is_file() and f.suffix.lower() in (".mkv",".mp4",".mov")]
        need(p.returncode==0 and len(files)==1,"One isolated preview output required")
        f=files[0];row.update(output=str(f),output_sha256=rb.sha256(f))
        write(case/"output_probe.json",probe(f,fp));write(case/"output_packets.json",packets(f,fp))
        log="\n".join(read(x) for x in logs)
        need("[Preview] actual_clip_seconds=" in log and re.search(r"starting pipe: .*EchoProducer\.exe -> ",log,re.I) and "encoder_exit=0 producer_exit=0" in log,"Actual EchoFG preview pipeline evidence missing")
        need("_EchoFG" in f.name and "_SVP" not in f.name,"Preview name not EchoFG")
        n=re.findall(r"ECHO_STATS=(\{[^\r\n]+\})",log)
        need(len(n)==1 and json.loads(n[0])["generated_frames"]>0,"Actual interpolated preview frames not verified")
        row["automatic"]="PASS"
        row["ui"]="PASS" if ask("Did dark-mode startup, EchoFG quick settings, the source-frame advanced preview, seek and apply all work correctly?") else "FAIL"
        row["visual"]=review_output("EchoFG actual preview encode",f,opener=strict_open,confirm=lambda q:"y" if ask(q) else "n")
        row["status"]="PASS" if row["ui"]==row["visual"]=="PASS" else "FAIL"
    except Exception as e:row.update(error=repr(e),traceback=traceback.format_exc())
    finally:write(case/"result.json",row)
    return row
def main():
    if sys.argv[1:]==["--self-test"]:
        base="[E10] prepared production graph PASS\nPASS E10 actual production execution\nstarting pipe: C:\\EchoProducer.exe -> ffmpeg.exe\nencoder_exit=0 producer_exit=0\ndecoder_exit=0 interpolation_exit=0\nECHO_STATS={\"input_frames\":10}\n"
        assert evidence(base+"decode_requested=cuda surface=p010le\nFormat cuda chosen by get_format","pq-av1")["backend"]=="cuda"
        assert evidence(base+"decode_requested=cpu surface=none","pq-p12")["backend"]=="cpu"
        try:evidence(base+"decode_requested=cuda surface=p010le\nFormat yuv420p chosen by get_format","pq-av1")
        except ValueError:pass
        else:raise AssertionError("Hardware fallback accepted")
        assert suitable({"width":3840,"pix_fmt":"yuv420p"},"4k")
        assert not suitable({"width":3840,"pix_fmt":"yuv420p","color_transfer":"smpte2084"},"4k")
        assert not suitable({"width":3840,"pix_fmt":"yuv420p","field_order":"tt"},"4k")
        print("PASS E10 directed parser and effective source selection (GPU/UI NOT_RUN)")
        return 0
    root=HERE/("Results_EchoFG_E10_"+uuid.uuid4().hex[:8]);root.mkdir()
    summary={"schema":1,"status":"FAIL","cases":[],"scope":"new directed production routes and actual UI preview; no repeated E9 HLG cases"}
    cancel=threading.Event()
    try:
        exe=HERE/"FilmGrain_Studio_E10_K4W8.exe"
        manifest=json.loads(read(HERE/"E10_MANIFEST.json"))
        for name,sha in manifest["files"].items():need(rb.sha256(HERE/name)==sha,"Package hash differs: "+name)
        summary["manifest"]=manifest
        ff=sm.locate_ffmpeg(None);fp=ff.with_name("ffprobe.exe")
        need(shutil.disk_usage(root).free>=4*1024**3,"Need 4 GiB scratch")
        summary["hashes"]={"ffmpeg":rb.sha256(ff),"ffprobe":rb.sha256(fp)}
        pq=pick(fp,"pq");sdr=pick(fp,"4k");p12=pick(fp,"p12",False)
        for kind,variant,key in CASES:
            case=root/kind;case.mkdir()
            row={"case":kind,"variant":variant,"status":"FAIL","visual":"NOT_RUN"};summary["cases"].append(row)
            try:
                source=pq if key=="pq" else sdr if key=="4k" else p12 or pq
                if source is None:row.update(status="BLOCKED",reason="No matching source");continue
                row.update(source=str(source),source_sha256=rb.sha256(source))
                workspace=case/"isolated & ( ) ^ % ! 中文";workspace.mkdir()
                shutil.copytree(HERE/"_EchoFG",workspace/"_EchoFG")
                if key=="p12" and p12 is None:
                    row["fixture_policy"]="Explicit four-second PC/P12 format qualification from existing PQ; not native 12-bit camera detail"
                    inp=p12_fixture(source,workspace,ff,fp)
                else:inp=short_input(source,workspace,ff,fp)
                before=probe(inp,fp);sp=packets(inp,fp)
                write(case/"source_probe.json",before);write(case/"source_packets.json",sp)
                row["fixture_sha256"]=rb.sha256(inp)
                args=[rb.powershell_path(),"-NoProfile","-STA","-ExecutionPolicy","Bypass","-File",HERE/"Run_E10Runtime.ps1","-Exe",exe,"-Root",workspace,"-InputFile",inp,"-Ffmpeg",ff,"-Variant",variant]
                print("Running "+kind,flush=True)
                path=case/"runtime.log"
                row["process"]=rb.run_process(args,case,path,1000,cancel)
                log=read(path);outputs=list((workspace/"output").glob("*.mkv"))
                if len(outputs)==1:
                    output=outputs[0];row.update(output=str(output),output_sha256=rb.sha256(output))
                    after=probe(output,fp);dp=packets(output,fp)
                    write(case/"output_probe.json",after);write(case/"output_packets.json",dp)
                need(row["process"]["status"]=="PASS" and len(outputs)==1,"Production execution failed; inspect runtime.log")
                row["evidence"]=validate(variant,before,after,sp,dp,log)
                need("_EchoFG" in output.name and "_SVP" not in output.name,"EchoFG output name missing")
                need("[E10] OpenSVPFlow directory absent; output name and options PASS" in log,"Independent runtime not verified")
                row["automatic"]="PASS"
                row["visual"]=review_output(kind,output,opener=strict_open,confirm=lambda q:"y" if ask(q) else "n")
                row["status"]="PASS" if row["visual"]=="PASS" else "FAIL"
            except KeyboardInterrupt:cancel.set();row["reason"]="cancelled";break
            except Exception as e:row.update(error=repr(e),traceback=traceback.format_exc())
            finally:write(root/"summary.json",summary)
        if not cancel.is_set():summary["cases"].append(gui_test(root,exe,pq,ff,fp))
        states=[r["status"] for r in summary["cases"]]
        summary["status"]="PASS" if len(states)==4 and all(x=="PASS" for x in states) else "FAIL" if "FAIL" in states else "PARTIAL"
    except Exception as e:summary.update(error=repr(e),traceback=traceback.format_exc())
    finally:
        write(root/"summary.json",summary)
        archive=root.with_suffix(".zip")
        with zipfile.ZipFile(archive,"w",zipfile.ZIP_DEFLATED) as z:
            for p in root.rglob("*"):
                if p.is_file() and p.suffix in (".log",".json",".txt") and not any(part.startswith(("isolated ","UI & ")) for part in p.relative_to(root).parts):
                    z.write(p,p.relative_to(root))
        print("STATUS="+summary["status"]+"\nRESULTS="+str(archive),flush=True)
    return 0 if summary["status"]=="PASS" else 1
if __name__=="__main__":raise SystemExit(main())
