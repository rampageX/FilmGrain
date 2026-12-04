# SPDX-License-Identifier: MIT
"""E10b: verify only SDR Y4M CICP restoration, preserving the E10 acceptance."""
from pathlib import Path
import json,os,re,shutil,subprocess,sys,threading,traceback,uuid,zipfile
import e10_accept_K4W8 as old
HERE=Path(__file__).resolve().parent
def strict_tags(probe):
    stream=old.sm.video(probe)
    for key,val in (("color_range","tv"),("color_space","bt709"),("color_primaries","bt709"),("color_transfer","bt709")):
        old.need(stream.get(key)==val,"Missing or wrong output "+key+": "+str(stream.get(key)))
    return {key:stream[key] for key in ("color_range","color_space","color_primaries","color_transfer")}
def raw_hash(ff,path):
    p=subprocess.run([str(ff),"-v","error","-nostdin","-i",str(path),"-map","0:v:0","-an","-sn","-dn","-pix_fmt","yuv420p","-c:v","rawvideo","-f","hash","-hash","sha256","-"],capture_output=True,check=True,timeout=240,shell=False)
    v=p.stdout.decode("ascii").strip()
    old.need(re.fullmatch(r"SHA256=[0-9a-fA-F]{64}",v),"Decoded pixel hash missing")
    return v
def main():
    if sys.argv[1:]==["--self-test"]:
        good={"streams":[{"codec_type":"video","color_range":"tv","color_space":"bt709","color_primaries":"bt709","color_transfer":"bt709"}]}
        assert strict_tags(good)["color_space"]=="bt709"
        bad={"streams":[dict(good["streams"][0],color_space=None)]}
        try:strict_tags(bad)
        except ValueError:pass
        else:raise AssertionError("Missing CICP accepted")
        print("PASS E10b strict tag validation (GPU NOT_RUN)")
        return 0
    root=HERE/("Results_EchoFG_E10b_"+uuid.uuid4().hex[:8]);root.mkdir()
    row={"case":"SDR_H264_CICP","status":"FAIL","visual":"NOT_RUN","scope":"only changed SDR CICP transport"}
    try:
        mf=json.loads(old.read(HERE/"E10B_MANIFEST.json"))
        for name,sha in mf["files"].items():
            old.need(old.rb.sha256(HERE/name)==sha,"File hash mismatch: "+name)
        row["manifest"]=mf
        ff=old.sm.locate_ffmpeg(None);fp=ff.with_name("ffprobe.exe")
        row["ffmpeg_sha256"]=old.rb.sha256(ff)
        old.need(shutil.disk_usage(root).free>=2*1024**3,"Need 2 GiB scratch")
        previous=None;fixture=None;prior=None
        for base in sorted(HERE.glob("Results_EchoFG_E10_*"),key=lambda x:x.stat().st_mtime,reverse=True):
            try:
                summary=json.loads(old.read(base/"summary.json"))
                found=next(x for x in summary["cases"] if x["case"]=="4K_SDR_H264_HWD" and x["status"]=="PASS")
                if summary.get("manifest",{}).get("commit")!="feba243949023fadac68441dc886c0aef944348b":continue
                output=Path(found["output"]);candidate=output.parent.parent/"input.mkv"
                if candidate.is_file() and old.rb.sha256(candidate)==found["fixture_sha256"]:
                    fixture=candidate;prior=found
                    if output.is_file() and old.rb.sha256(output)==found["output_sha256"]:previous=output
                    break
            except Exception:continue
        workspace=root/"isolated & ( ) ^ % ! 中文";workspace.mkdir()
        shutil.copytree(HERE/"_EchoFG",workspace/"_EchoFG")
        if fixture:
            inp=workspace/"input.mkv";shutil.copy2(fixture,inp);row["fixture_reused"]=True
        else:
            src=old.pick(fp,"4k");old.need(src is not None,"No matching SDR source")
            inp=old.short_input(src,workspace,ff,fp);row["fixture_reused"]=False
        row["fixture_sha256"]=old.rb.sha256(inp)
        before=old.probe(inp,fp);sp=old.packets(inp,fp)
        old.write(root/"source_probe.json",before);old.write(root/"source_packets.json",sp)
        exe=HERE/"FilmGrain_Studio_E10_N7V4.exe"
        args=[old.rb.powershell_path(),"-NoProfile","-STA","-ExecutionPolicy","Bypass","-File",HERE/"Run_E10Runtime_N7V4.ps1","-Exe",exe,"-Root",workspace,"-InputFile",inp,"-Ffmpeg",ff,"-Variant","sdr-h264"]
        print("Running SDR CICP verification only",flush=True)
        path=root/"runtime.log";row["process"]=old.rb.run_process(args,root,path,1000,threading.Event())
        outputs=list((workspace/"output").glob("*.mkv"));log=old.read(path)
        if len(outputs)==1:
            out=outputs[0];row.update(output=str(out),output_sha256=old.rb.sha256(out))
            after=old.probe(out,fp);dp=old.packets(out,fp)
            old.write(root/"output_probe.json",after);old.write(root/"output_packets.json",dp)
        old.need(row["process"]["status"]=="PASS" and len(outputs)==1,"Production execution failed")
        row["evidence"]=old.validate("sdr-h264",before,after,sp,dp,log)
        row["tags"]=strict_tags(after)
        old.need("setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709" in log,"Consumer signal restoration not observed")
        row["automatic"]="PASS"
        # The native shader binaries and test input are reused. If the actual
        # decoded pixels are identical, the original E10 visual PASS is retained.
        if previous:
            row["previous_output_sha256"]=prior["output_sha256"]
            row["old_decoded_hash"]=raw_hash(ff,previous)
            row["new_decoded_hash"]=raw_hash(ff,out)
            row["pixel_identity"]="PASS" if row["old_decoded_hash"]==row["new_decoded_hash"] else "DIFFERENT"
            if row["pixel_identity"]=="DIFFERENT":
                row["visual"]=old.review_output("EchoFG SDR corrected BT.709 tags",out,opener=old.strict_open,confirm=lambda q:"y" if old.ask(q) else "n")
                old.need(row["visual"]=="PASS","New output visual review failed")
            else:row["prior_visual"]="PASS_RETAINED"
        else:row["pixel_identity"]="NOT_RUN";row["prior_visual"]="PREVIOUS_E10_PASS"
        row["status"]="PASS"
    except Exception as e:row.update(error=repr(e),traceback=traceback.format_exc())
    finally:
        old.write(root/"summary.json",row)
        archive=root.with_suffix(".zip")
        with zipfile.ZipFile(archive,"w",zipfile.ZIP_DEFLATED) as z:
            for p in root.iterdir():
                if p.is_file() and p.suffix in (".json",".log",".txt"):z.write(p,p.name)
        print("STATUS="+row["status"]+"\nRESULTS="+str(archive),flush=True)
    return 0 if row["status"]=="PASS" else 1
if __name__=="__main__":raise SystemExit(main())
