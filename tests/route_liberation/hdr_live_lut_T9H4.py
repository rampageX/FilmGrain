"""HDR Preserve four-strength UI acceptance; real MainForm, no encoding."""
import json,os,shutil,threading,uuid,zipfile
from pathlib import Path
import route_benchmark as rb
import hdr_preserve_fixture as fixture

def main():
    package=Path(os.environ["FGS_R28_UI_PACKAGE"])
    root=package/"RouteBenchmarkResults"/("Results_HDR_Live_LUT_T9H4_"+uuid.uuid4().hex[:12]);root.mkdir(parents=True)
    summary={"schema":1,"status":"FAIL","cases":[]}
    try:
        exe=package/"FilmGrain_Studio_HDR_Live_LUT_T9H4.exe"
        driver=package/"HdrLiveLutAudit_T9H4.exe"
        proof=package/"HDR_Live_LUT_T9H4_CI_PROOF.txt"
        shutil.copy2(proof,root/"CI_PROOF.txt")
        meta=dict(x.split("=",1) for x in proof.read_text(encoding="ascii").splitlines() if "=" in x)
        helper=package/"GpuAdvancedPreview/fgs_gpu_preview.exe"
        for file,key in ((exe,"ExecutableSHA256"),(driver,"UiDriverSHA256"),(helper,"RendererSHA256")):
            if rb.sha256(file)!=meta[key].lower():raise ValueError(key+" mismatch")
        summary["commit"]=meta["GitCommit"]
        home=Path(os.environ["FGS_R28_UI_HOME"])
        lut=package/"tests/route_liberation/HDR10_Curved_Reference.cube"
        ffmpeg=Path(os.environ["FGS_R28_UI_FFMPEG"]);grav=Path(os.environ["FGS_R28_UI_GRAV"]);nvenc=Path(os.environ["FGS_R28_UI_NVENC"])
        for route,hlg,pc in (("pq-tv",False,False),("hlg-pc",True,True)):
            row={"route":route,"status":"FAIL","visual":"NOT_RUN"};summary["cases"].append(row)
            case=root/route;case.mkdir()
            try:
                source=fixture.produce(ffmpeg,case,hlg=hlg,mixed=True,pc=pc)
                app=case/"Isolated FGS & ( ) ^ % !";app.mkdir()
                candidate=app/"FilmGrain_Studio.exe";shutil.copy2(exe,candidate);shutil.copy2(driver,app/driver.name)
                shutil.copy2(home/"FilmGrain_Config.default.ini",app);shutil.copytree(home/"Lang",app/"Lang")
                report=case/"preview_report.txt"
                row["hashes"]={k:rb.sha256(v) for k,v in (("exe",candidate),("driver",driver),("renderer",helper),("source",source),("lut",lut),("ffmpeg",ffmpeg))}
                row["process"]=rb.run_process([app/driver.name,candidate,source,ffmpeg,grav,helper,lut,report,route,nvenc],app,case/"ui_process.log",600,threading.Event())
                contents=report.read_text(encoding="utf-8",errors="replace").splitlines() if report.is_file() else []
                row["visual"]="PASS" if "Visual=PASS" in contents else "FAIL" if "Visual=FAIL" in contents else "NOT_RUN"
                row["status"]="PASS" if row["process"]["status"]=="PASS" and "UI=PASS" in contents and row["visual"]=="PASS" else "FAIL"
            except Exception as exc:row["reason"]=repr(exc)
        summary["status"]="PASS" if len(summary["cases"])==2 and all(r["status"]=="PASS" for r in summary["cases"]) else "FAIL"
    except Exception as exc:summary["reason"]=repr(exc)
    finally:
        (root/"summary.json").write_text(json.dumps(summary,ensure_ascii=False,indent=2),encoding="utf-8")
        archive=root.with_suffix(".zip")
        with zipfile.ZipFile(archive,"w",zipfile.ZIP_DEFLATED) as z:
            for f in root.rglob("*"):
                if f.is_file() and f.suffix in (".json",".log",".txt",".png") and ("Isolated FGS & ( ) ^ % !" not in f.parts or f.parent.name=="Logs"):z.write(f,f.relative_to(root))
        print("RESULTS="+str(archive));print("STATUS="+summary["status"])
    return 0 if summary["status"]=="PASS" else 1
if __name__=="__main__":raise SystemExit(main())
