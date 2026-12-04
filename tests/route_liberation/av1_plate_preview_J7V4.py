"""AV1 Plate still-frame UI acceptance against the production renderer."""
import json,os,shutil,subprocess,threading,uuid,zipfile
from pathlib import Path
import route_benchmark as rb


def inputs(package, ffmpeg):
    folder=next((p for p in (Path(r"H:\Tester & ( ) ^ % ! -=\Benchmark"),
        Path(r"H:\Tester\Benchmark")) if p.is_dir()),package)
    ffprobe=ffmpeg.with_name("ffprobe.exe")
    if not ffprobe.is_file():
        raise FileNotFoundError(ffprobe)
    paths=folder.iterdir() if folder!=package else ()
    found={}
    def signal(path):
        probe=subprocess.run([ffprobe,"-v","error","-select_streams","v:0",
            "-show_entries","stream=color_transfer,color_range,width,height:format=duration",
            "-of","json",path],capture_output=True,timeout=15,check=True)
        result=json.loads(probe.stdout)
        stream=result["streams"][0]
        transfer=stream.get("color_transfer")
        if transfer=="smpte2084":
            return "PQ" if stream.get("color_range")=="pc" else ""
        if transfer=="arib-std-b67":
            return "HLG"
        return "SDR"
    for path in sorted(paths,key=lambda p:("1080" not in p.name,p.name.lower())):
        if path.suffix.lower() not in {".mp4",".mkv",".mov",".ts",".webm"}:
            continue
        try:
            key=signal(path)
        except (ValueError,KeyError,IndexError,subprocess.SubprocessError):
            continue
        if key:
            found.setdefault(key,path)
        if len(found)==3:
            break
    return found, signal, folder

def select(kind, folder):
    env=dict(os.environ, FGS_PICK_KIND=kind, FGS_PICK_FOLDER=str(folder))
    command = """Add-Type -AssemblyName System.Windows.Forms
$d=New-Object System.Windows.Forms.OpenFileDialog
$d.InitialDirectory=$env:FGS_PICK_FOLDER
$d.Title='Select '+$env:FGS_PICK_KIND
if ($d.ShowDialog() -eq 'OK') { [Console]::OutputEncoding=[Text.Encoding]::UTF8; $d.FileName }
"""
    response=subprocess.run(["powershell.exe","-NoProfile","-STA","-Command",command],
        env=env,capture_output=True,encoding="utf-8",check=True)
    return Path(response.stdout.strip()) if response.stdout.strip() else None

def main():
    package=Path(os.environ["FGS_PLATE_UI_PACKAGE"])
    root=package/"RouteBenchmarkResults"/("Results_AV1_Plate_UI_"+uuid.uuid4().hex[:12]);root.mkdir(parents=True)
    summary={"schema":1,"status":"FAIL","cases":[]}
    try:
        exe=package/"Runtime/FilmGrain_Studio.exe"
        driver=package/"Av1PlatePreviewAudit.exe"
        proof=package/"CI_PROOF.txt"
        shutil.copy2(proof,root/"CI_PROOF.txt")
        meta=dict(x.split("=",1) for x in proof.read_text(encoding="ascii").splitlines() if "=" in x)
        for file,key in ((exe,"ExecutableSHA256"),(driver,"UiDriverSHA256")):
            if rb.sha256(file)!=meta[key].lower():raise ValueError(key+" mismatch")
        summary["commit"]=meta["GitCommit"]
        home=package/"Runtime";helper=home/"GpuAdvancedPreview/fgs_gpu_preview.exe"
        if rb.sha256(helper)!=meta["RendererSHA256"].lower():raise ValueError("RendererSHA256 mismatch")
        lut=package/"tests/route_liberation/R28_Reference_LUT.cube"
        ffmpeg=Path(os.environ["FGS_PLATE_UI_FFMPEG"]);grav=Path(os.environ["FGS_PLATE_UI_GRAV"]);nvenc=Path(os.environ["FGS_PLATE_UI_NVENC"])
        plate=Path(r"D:\Film_Grain\1080p\Kodak_Vision3_250D_1920x1080_24fps.mov")
        if not plate.is_file():
            plate=select("Grain Plate",Path(r"D:\Film_Grain"))
        if plate is None or not plate.is_file():
            raise FileNotFoundError("Grain Plate")
        found, signal, folder=inputs(package,ffmpeg)
        cache_path=Path(os.environ.get("LOCALAPPDATA",str(package)))/"FGS_PlatePreview_Assets.json"
        try:
            cached=json.loads(cache_path.read_text(encoding="utf-8"))
        except (OSError,ValueError):
            cached={}
        for route,kind in (("sdr-crop-resize","SDR"),("pq-pc-overlay","PQ"),
                ("hlg-sdr-expand","HLG"),("unknown-duration","RAW")):
            row={"route":route,"status":"FAIL","visual":"NOT_RUN"};summary["cases"].append(row)
            case=root/route;case.mkdir()
            try:
                if kind=="RAW":
                    source=case/"duration-unknown.h264"
                    subprocess.run([ffmpeg,"-nostdin","-hide_banner","-loglevel","error","-y",
                        "-f","lavfi","-i","testsrc2=s=640x360:r=24","-frames:v","8",
                        "-c:v","libx264","-f","h264",source],capture_output=True,timeout=40,check=True)
                else:
                    source=found.get(kind)
                    remembered=Path(cached.get(kind,""))
                    if source is None and remembered.is_file() and signal(remembered)==kind:
                        source=remembered
                    if source is None:
                        source=select("PQ Full Range" if kind=="PQ" else kind,folder)
                        if source is None or signal(source)!=kind:
                            raise ValueError("Missing matching "+kind+" source")
                        cached[kind]=str(source)
                        cache_path.write_text(json.dumps(cached,ensure_ascii=False),encoding="utf-8")
                app=case/"Isolated FGS & ( ) ^ % !";app.mkdir()
                candidate=app/"FilmGrain_Studio.exe";shutil.copy2(exe,candidate);shutil.copy2(driver,app/driver.name)
                shutil.copy2(home/"FilmGrain_Config.default.ini",app);shutil.copytree(home/"Lang",app/"Lang")
                if kind in {"PQ","HLG"}:
                    shutil.copytree(home/"Utils/_FilmBorders",app/"Utils/_FilmBorders")
                report=case/"preview_report.txt"
                row["hashes"]={k:rb.sha256(v) for k,v in (("exe",candidate),("driver",driver),("source",source),("lut",lut),("renderer",helper),("ffmpeg",ffmpeg),("grav",grav),("nvenc",nvenc),("plate",plate))}
                row["process"]=rb.run_process([app/driver.name,candidate,source,ffmpeg,grav,helper,lut,report,route,nvenc,plate],app,case/"ui_process.log",840,threading.Event())
                contents=report.read_text(encoding="utf-8",errors="replace").splitlines() if report.is_file() else []
                row["visual"]="PASS" if "Visual=PASS" in contents else "FAIL" if "Visual=FAIL" in contents else "NOT_RUN"
                row["status"]="PASS" if row["process"]["status"]=="PASS" and "UI=PASS" in contents and row["visual"]=="PASS" else "FAIL"
            except Exception as exc:row["reason"]=repr(exc)
        summary["status"]="PASS" if len(summary["cases"])==4 and all(r["status"]=="PASS" for r in summary["cases"]) else "FAIL"
        summary["visual"]="ALL_CASES_PASS" if all(r["visual"]=="PASS" for r in summary["cases"]) else "NOT_ALL_PASS"
    except Exception as exc:summary["reason"]=repr(exc)
    finally:
        (root/"summary.json").write_text(json.dumps(summary,ensure_ascii=False,indent=2),encoding="utf-8")
        archive=root.with_suffix(".zip")
        with zipfile.ZipFile(archive,"w",zipfile.ZIP_DEFLATED) as z:
            for f in root.rglob("*"):
                if f.is_file() and f.suffix in (".json",".log",".txt") and ("Isolated FGS & ( ) ^ % !" not in f.parts or f.parent.name=="Logs"):z.write(f,f.relative_to(root))
        print("RESULTS="+str(archive));print("STATUS="+summary["status"])
    return 0 if summary["status"]=="PASS" else 1
if __name__=="__main__":
    if "--self-test" in __import__("sys").argv:
        print("PASS preview launcher imports")
    else:
        raise SystemExit(main())
