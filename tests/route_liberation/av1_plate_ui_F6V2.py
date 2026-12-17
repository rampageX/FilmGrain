"""R28 UI-only acceptance; use production form and real renderer, never encode."""
import json,os,shutil,threading,uuid,zipfile
from pathlib import Path
import route_benchmark as rb

def main():
    package=Path(os.environ["FGS_PLATE_UI_PACKAGE"])
    root=package/"RouteBenchmarkResults"/("Results_AV1_Plate_UI_"+uuid.uuid4().hex[:12]);root.mkdir(parents=True)
    summary={"schema":1,"status":"FAIL","cases":[]}
    try:
        exe=package/"FilmGrain_Studio_AV1_GrainPlate_UI_F6V2.exe"
        driver=package/"Av1PlatePreviewAudit_F6V2.exe"
        proof=package/"AV1_GrainPlate_UI_F6V2_CI_PROOF.txt"
        shutil.copy2(proof,root/"CI_PROOF.txt")
        meta=dict(x.split("=",1) for x in proof.read_text(encoding="ascii").splitlines() if "=" in x)
        for file,key in ((exe,"ExecutableSHA256"),(driver,"UiDriverSHA256")):
            if rb.sha256(file)!=meta[key].lower():raise ValueError(key+" mismatch")
        summary["commit"]=meta["GitCommit"]
        home=Path(os.environ["FGS_PLATE_UI_HOME"]);helper=home/"GpuAdvancedPreview/fgs_gpu_preview.exe"
        lut=package/"tests/route_liberation/R28_Reference_LUT.cube"
        ffmpeg=Path(os.environ["FGS_PLATE_UI_FFMPEG"]);grav=Path(os.environ["FGS_PLATE_UI_GRAV"]);nvenc=Path(os.environ["FGS_PLATE_UI_NVENC"])
        plate=Path(os.environ["FGS_PLATE_UI_PLATE"]).resolve(strict=True)
        for route,kind in (("sdr-lut-plate","SDR"),("pq-lut-plate-expand","PQ")):
            row={"route":route,"status":"FAIL","visual":"NOT_RUN"};summary["cases"].append(row)
            case=root/route;case.mkdir()
            try:
                source=Path(os.environ["FGS_PLATE_"+kind]).resolve(strict=True)
                app=case/"Isolated FGS & ( ) ^ % !";app.mkdir()
                candidate=app/"FilmGrain_Studio.exe";shutil.copy2(exe,candidate);shutil.copy2(driver,app/driver.name)
                shutil.copy2(home/"FilmGrain_Config.default.ini",app);shutil.copytree(home/"Lang",app/"Lang")
                report=case/"preview_report.txt"
                row["hashes"]={k:rb.sha256(v) for k,v in (("exe",candidate),("driver",driver),("source",source),("lut",lut),("renderer",helper),("ffmpeg",ffmpeg),("grav",grav),("nvenc",nvenc),("plate",plate))}
                row["process"]=rb.run_process([app/driver.name,candidate,source,ffmpeg,grav,helper,lut,report,route,nvenc,plate],app,case/"ui_process.log",840,threading.Event())
                contents=report.read_text(encoding="utf-8",errors="replace").splitlines() if report.is_file() else []
                row["visual"]="PASS" if "Visual=PASS" in contents else "FAIL" if "Visual=FAIL" in contents else "NOT_RUN"
                row["status"]="PASS" if row["process"]["status"]=="PASS" and "UI=PASS" in contents and row["visual"]=="PASS" else "FAIL"
            except Exception as exc:row["reason"]=repr(exc)
        summary["status"]="PASS" if len(summary["cases"])==2 and all(r["status"]=="PASS" for r in summary["cases"]) else "FAIL"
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
if __name__=="__main__":raise SystemExit(main())
