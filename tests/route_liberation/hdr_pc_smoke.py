"""One synthetic PC PQ 8-bit 4:2:0 SAR 4:3 source; same production EXE A/B."""
import argparse
import json
from pathlib import Path
import shutil
import subprocess
import sys
import threading
import uuid
import zipfile
import re

import route_benchmark as rb
from runtime_smoke import probe, video

HERE = Path(__file__).resolve().parent

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for key in ("candidate","ffmpeg","out"):
        p.add_argument("--"+key,type=Path,required=True)
    a=p.parse_args()
    a.candidate=a.candidate.resolve(strict=True)
    a.ffmpeg=a.ffmpeg.resolve(strict=True)
    folder=a.out.resolve()/("Results_RL_Hdr_"+uuid.uuid4().hex[:12])
    folder.mkdir(parents=True)
    cancel=threading.Event()
    report={"status":"FAIL","visual":"NOT_RUN","gpu":"NOT_RUN"}
    try:
        ffprobe=a.ffmpeg.with_name("ffprobe.exe").resolve(strict=True)
        assets=folder/"assets"
        assets.mkdir()
        src=assets/"1080p PQ PC 8bit SAR4-3 30 6s FFV1.mkv"
        graph=("drawbox=x=80:y=80:w=240:h=180:color=black:t=fill,"
               "drawbox=x=360:y=80:w=240:h=180:color=white:t=fill,"
               "drawbox=x=640:y=80:w=240:h=180:color=gray:t=fill,"
               "zscale=pin=bt709:tin=bt709:min=bt709:rin=limited:p=bt2020:t=linear:m=gbr:npl=1000,"
               "format=gbrpf32le,zscale=p=bt2020:t=smpte2084:m=bt2020nc:r=full:npl=1000,"
               "format=yuv420p,setsar=4/3,setparams=range=full:colorspace=bt2020nc:color_primaries=bt2020:color_trc=smpte2084")
        tags=["-color_range","pc","-colorspace","bt2020nc","-color_primaries","bt2020","-color_trc","smpte2084"]
        cmd=[a.ffmpeg,"-v","error","-nostdin","-f","lavfi","-i","testsrc2=size=1440x1080:rate=30:duration=6",
             "-f","lavfi","-i","sine=frequency=440:sample_rate=48000:duration=6","-vf",graph,
             "-map","0:v:0","-map","1:a:0","-c:v","ffv1","-threads:v","4",*tags,"-c:a","pcm_s16le","-t","6",src]
        if rb.run_process(cmd,assets,folder/"asset.log",120,cancel)["status"]!="PASS":
            raise RuntimeError("HDR test asset generation failed")
        v=video(probe(src,ffprobe))
        expected={"pix_fmt":"yuv420p","color_range":"pc","color_space":"bt2020nc","color_primaries":"bt2020",
                  "color_transfer":"smpte2084","sample_aspect_ratio":"4:3","display_aspect_ratio":"16:9","nb_read_frames":"180"}
        if any(v.get(k)!=val for k,val in expected.items()):
            raise ValueError("Generated HDR source differs")
        report["source_sha256"]=rb.sha256(src)
        plan=folder/"manifest.json"
        plan.write_text(json.dumps({"schema":1,"cases":[
            {"id":"BASE","source":str(src),"label":"candidate","expect_route":"hdr-existing"},
            {"id":"DIRECT","source":str(src),"label":"candidate","expect_route":"hdr-direct"}]},ensure_ascii=False),encoding="utf-8")
        print("One 6s PC PQ 8bit SAR4:3 source; Spline Vulkan tone mapping, no Plate. Same EXE; reference disables only test interop qualification. Stop on failure.",flush=True)
        print("The worker verifies the actual prepared graph before NVENC; compare BASE and DIRECT local outputs.",flush=True)
        batch=folder/"batch"
        r=subprocess.run([sys.executable,str(HERE/"runtime_batch.py"),"--manifest",str(plan),"--candidate",str(a.candidate),"--ffmpeg",str(a.ffmpeg),"--out",str(batch),"--run"],shell=False)
        archives=list(batch.glob("Results_RL_Batch_*.zip"))
        if len(archives)!=1:
            raise RuntimeError("missing batch evidence")
        shutil.copy2(archives[0],folder/"batch_results.zip")
        with zipfile.ZipFile(archives[0]) as z:
            summary=json.loads(z.read("summary.json"))
        if r.returncode or summary["status"]!="PASS":
            raise RuntimeError("HDR production comparison stopped; inspect batch_results.zip")
        base,direct=[x["summary"] for x in summary["results"]]
        for key in ("source_sha256","exe_sha256","ffmpeg_sha256","ffprobe_sha256"):
            if base[key]!=direct[key]:
                raise ValueError("A/B fingerprint mismatch: "+key)
        for label,row in (("base",base),("direct",direct)):
            if rb.sha256(Path(row["output"]))!=row["output_sha256"]:
                raise ValueError("output fingerprint mismatch")
            report[label+"_output"]=row["output"]
        report["gpu"]="PASS"
        # Encoded output comparison is a screening measure, not pre-encode precision.
        cmd=[a.ffmpeg,"-hide_banner","-nostdin","-i",base["output"],"-i",direct["output"],
             "-lavfi","[0:v]setpts=PTS-STARTPTS[a];[1:v]setpts=PTS-STARTPTS[b];[a][b]psnr=stats_file=psnr_frames.log","-an","-f","null","NUL"]
        if rb.run_process(cmd,folder,folder/"psnr.log",60,cancel)["status"]!="PASS":
            raise RuntimeError("Encoded output PSNR failed")
        s=(folder/"psnr.log").read_text(encoding="utf-8",errors="replace")
        m=re.search(r"PSNR y:(\S+) u:(\S+) v:(\S+) average:(\S+)",s)
        if not m:
            raise ValueError("PSNR summary absent")
        report["encoded_psnr_db"]=dict(zip(("y","u","v","average"),m.groups()))
        report["screening"]="REVIEW" if float(m.group(4))<50 else "PASS"
        report["status"]="PASS"
        print("Encoded PSNR:",report["encoded_psnr_db"],"screening:",report["screening"])
        print("BASE:",base["output"],"DIRECT:",direct["output"],sep="\n")
    except (Exception,KeyboardInterrupt) as exc:
        cancel.set()
        report["error"]=repr(exc)
        print("STOP:",exc,flush=True)
    finally:
        print("Results:",rb.package(folder,report))
    return 0 if report["status"]=="PASS" else 1

if __name__=="__main__":
    sys.exit(main())
