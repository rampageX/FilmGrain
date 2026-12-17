"""One deterministic PC BT.709 LUT case: real production CPU/GPU, no Plate."""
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
    p = argparse.ArgumentParser()
    for key in ("candidate", "ffmpeg", "out"):
        p.add_argument("--" + key, type=Path, required=True)
    mode = p.add_mutually_exclusive_group()
    mode.add_argument("--untagged",action="store_true")
    mode.add_argument("--legacy-sar",action="store_true")
    mode.add_argument("--plate",type=Path,help="PC LUT+Plate combination with matching 1080p Plate")
    a = p.parse_args()
    a.candidate = a.candidate.resolve(strict=True)
    a.ffmpeg = a.ffmpeg.resolve(strict=True)
    folder = a.out.resolve() / ("Results_RL_Lut_" + uuid.uuid4().hex[:12])
    folder.mkdir(parents=True)
    cancel = threading.Event()
    report = {"status": "FAIL", "visual": "NOT_RUN", "gpu": "NOT_RUN"}
    try:
        ffprobe = a.ffmpeg.with_name("ffprobe.exe")
        assets = folder / "assets"
        assets.mkdir()
        src = assets / "1080p PC BT709 10bit 30 6s FFV1.mkv"
        lut = assets / "Deterministic Warm & (test).cube"
        rows = ["LUT_3D_SIZE 17"]
        for b in range(17):
            for g in range(17):
                for r in range(17):
                    x,y,z = r/16,g/16,b/16
                    rows.append("%.9f %.9f %.9f" % (0.02+0.94*x+0.025*y, 0.01+0.96*y, 0.015+0.91*z+0.025*x))
        lut.write_text("\n".join(rows)+"\n", encoding="ascii")
        tags = ["-color_range","pc","-colorspace","bt709","-color_primaries","bt709","-color_trc","bt709"]
        graph = ("drawbox=x=80:y=80:w=240:h=180:color=black:t=fill,"
                 "drawbox=x=360:y=80:w=240:h=180:color=white:t=fill,"
                 "drawbox=x=640:y=80:w=240:h=180:color=gray:t=fill,"
                 "scale=in_range=tv:out_range=pc:in_color_matrix=bt601:out_color_matrix=bt709,"
                 "format=yuv420p10le,setparams=range=full:colorspace=bt709:color_primaries=bt709:color_trc=bt709")
        if a.untagged:
            src = assets / "1080p SDR-Untagged 10bit 30 6s FFV1.mkv"
            graph = graph.replace("out_range=pc","out_range=tv").replace("range=full:colorspace=bt709:color_primaries=bt709:color_trc=bt709","range=unspecified:colorspace=unknown:color_primaries=unknown:color_trc=unknown")
            tags = ["-color_range","unknown","-colorspace","unknown","-color_primaries","unknown","-color_trc","unknown"]
        codec = ["-c:v","ffv1","-threads:v","4"]
        size = "1920x1080"
        if a.legacy_sar:
            size = "1440x1080"
            src = assets / "1080p PC BT709 8bit SAR4-3 30 6s H264.mkv"
            graph = graph.replace("format=yuv420p10le,","format=yuvj420p,setsar=4/3,")
            codec = ["-c:v","libx264","-preset","ultrafast","-crf","18","-threads:v","4"]
        cmd=[a.ffmpeg,"-v","error","-nostdin","-f","lavfi","-i",f"testsrc2=size={size}:rate=30:duration=6",
             "-f","lavfi","-i","sine=frequency=440:sample_rate=48000:duration=6",
             "-vf",graph,"-map","0:v:0","-map","1:a:0",*codec,
             *tags,"-c:a","pcm_s16le","-t","6",src]
        if rb.run_process(cmd,assets,folder/"asset.log",120,cancel)["status"]!="PASS":
            raise RuntimeError("PC test asset generation failed")
        v=video(probe(src,ffprobe))
        if a.untagged:
            if v.get("pix_fmt")!="yuv420p10le" or v.get("nb_read_frames")!="180" or v.get("color_range") not in (None,"","unknown","unspecified","tv") or any(v.get(k) not in (None,"","unknown","unspecified") for k in ("color_space","color_primaries","color_transfer")):
                raise ValueError("Generated source is not untagged TV SDR")
        elif a.legacy_sar:
            if any(v.get(k)!=val for k,val in {"pix_fmt":"yuvj420p","color_range":"pc","color_space":"bt709","color_primaries":"bt709","color_transfer":"bt709","sample_aspect_ratio":"4:3","display_aspect_ratio":"16:9","nb_read_frames":"180"}.items()):
                raise ValueError("Generated legacy PC SAR source differs")
        elif any(v.get(k)!=val for k,val in {"pix_fmt":"yuv420p10le","color_range":"pc","color_space":"bt709","color_primaries":"bt709","color_transfer":"bt709","nb_read_frames":"180"}.items()):
            raise ValueError("Generated PC source labels/frame count differ")
        extra = {}
        if a.plate:
            plate = a.plate.resolve(strict=True)
            pinfo = subprocess.run([str(ffprobe),"-v","error","-select_streams","v:0","-show_entries","stream=width,height","-of","json",str(plate)],capture_output=True,text=True,check=True,timeout=30)
            pv = json.loads(pinfo.stdout)["streams"][0]
            if (pv.get("width"),pv.get("height")) != (1920,1080):
                raise ValueError("R01g requires the fixed 1920x1080 Plate")
            extra = {"plate":str(plate)}
            report["plate_sha256"] = rb.sha256(plate)
        report.update(source_sha256=rb.sha256(src), lut_sha256=rb.sha256(lut))
        plan=folder/"manifest.json"
        plan.write_text(json.dumps({"schema":1,"cases":[
            {"id":"CPU","source":str(src),"label":"candidate","lut":str(lut),"expect_route":"lut-plate-cpu" if extra else "lut-cpu",**extra},
            {"id":"GPU","source":str(src),"label":"candidate","lut":str(lut),"expect_route":"lut-plate-gpu" if extra else "lut-gpu",**extra}
        ]},ensure_ascii=False),encoding="utf-8")
        label = "PC BT.709 yuvj420p SAR 4:3" if a.legacy_sar else "untagged SDR (default BT.709 TV) 10-bit" if a.untagged else "PC BT.709 10-bit"
        print("One 6s "+label+" source; CPU tetrahedral -> GPU Normalized. "+("Plate 80%; GPU direct required." if extra else "No Plate.")+" Stop on failure.",flush=True)
        print("Check PLAN / actual route and frame tags. Compare local CPU and GPU outputs.",flush=True)
        batch=folder/"batch"
        r=subprocess.run([sys.executable,str(HERE/"runtime_batch.py"),"--manifest",str(plan),"--candidate",str(a.candidate),"--ffmpeg",str(a.ffmpeg),"--out",str(batch),"--run"],shell=False)
        archives=list(batch.glob("Results_RL_Batch_*.zip"))
        if len(archives)!=1:
            raise RuntimeError("missing batch evidence")
        shutil.copy2(archives[0],folder/"batch_results.zip")
        with zipfile.ZipFile(archives[0]) as z:
            summary=json.loads(z.read("summary.json"))
        if r.returncode or summary["status"]!="PASS":
            raise RuntimeError("CPU/GPU production comparison stopped; inspect batch_results.zip")
        cpu,gpu=[x["summary"] for x in summary["results"]]
        report["gpu"]="PASS"
        for label, row in (("cpu",cpu),("gpu",gpu)):
            sample=Path(row["lut_sample"])
            if rb.sha256(sample)!=row["lut_sample_sha256"]:
                raise ValueError("sample fingerprint mismatch")
            report[label+"_output"]=row["output"]
        cmd=[a.ffmpeg,"-hide_banner","-nostdin","-i",cpu["lut_sample"],"-i",gpu["lut_sample"],
             "-lavfi","[0:v]setpts=PTS-STARTPTS[a];[1:v]setpts=PTS-STARTPTS[b];[a][b]psnr=stats_file=psnr_frames.log","-an","-f","null","NUL"]
        if rb.run_process(cmd,folder,folder/"psnr.log",60,cancel)["status"]!="PASS":
            raise RuntimeError("pre-encode PSNR failed")
        s=(folder/"psnr.log").read_text(encoding="utf-8",errors="replace")
        m=re.search(r"PSNR y:(\S+) u:(\S+) v:(\S+) average:(\S+)",s)
        if not m:
            raise ValueError("PSNR summary absent")
        report["psnr_db"]=dict(zip(("y","u","v","average"),m.groups()))
        report["screening"]="REVIEW" if float(m.group(4))<50 else "PASS"
        report["status"]="PASS"
        print("PSNR:",report["psnr_db"],"screening:",report["screening"])
        print("CPU:",cpu["output"],"GPU:",gpu["output"],sep="\n")
    except (Exception, KeyboardInterrupt) as exc:
        cancel.set()
        report["error"]=repr(exc)
        print("STOP:",exc,flush=True)
    finally:
        print("Results:",rb.package(folder,report))
    return 0 if report["status"]=="PASS" else 1


if __name__=="__main__":
    sys.exit(main())
