"""Single deterministic SDR test asset, not a production encoding route."""
import argparse
import json
from pathlib import Path
import subprocess
import sys
import threading
import uuid

import route_benchmark as rb
from runtime_smoke import probe, video, known_sar
from fractions import Fraction

BASE_SHA="0360b8cfa934dba1670c4d9b63ddabb5eb3fc3bb6c7edcecf696f64b982df233"
HERE=Path(__file__).resolve().parent


def main():
    p=argparse.ArgumentParser()
    for name in ("candidate","ffmpeg","plate","out"):
        p.add_argument("--"+name,type=Path,required=True)
    p.add_argument("--baseline",type=Path)
    p.add_argument("--candidate-only",action="store_true")
    a=p.parse_args()
    a.out=a.out.resolve()
    folder=a.out/("RL_R01b_Asset_"+uuid.uuid4().hex[:12])
    folder.mkdir(parents=True,exist_ok=False)
    try:
        if not a.candidate_only and (a.baseline is None or rb.sha256(a.baseline)!=BASE_SHA):
            raise ValueError("Installed baseline is not verified v5.1.11")
        for path in (a.candidate,a.ffmpeg,a.plate):
            if not path.is_file():
                raise FileNotFoundError(path)
        ffprobe=a.ffmpeg.with_name("ffprobe.exe")
        # The test asset is CPU-generated once; no change to FGS hardware encoding.
        asset=folder/"1080p SDR Untagged SAR4-3 PCM 30 6s H264.mkv"
        args=[a.ffmpeg,"-v","error","-nostdin","-f","lavfi","-i","testsrc2=size=1920x1080:rate=30:duration=6",
              "-f","lavfi","-i","sine=frequency=440:sample_rate=48000:duration=6",
              "-vf","setsar=4/3,format=yuv420p","-map","0:v:0","-map","1:a:0",
              "-c:v","libx264","-preset","ultrafast","-crf","18","-threads:v","4",
              "-c:a","pcm_s16le","-t","6",asset]
        result=rb.run_process(args,folder,folder/"asset.log",120,threading.Event())
        if result["status"]!="PASS":
            raise RuntimeError("Test asset generation failed")
        report=probe(asset,ffprobe);v=video(report)
        (folder/"asset_probe.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
        if known_sar(v)!=Fraction(4,3) or v["nb_read_frames"]!="180":
            raise ValueError("Generated SAR or frame count differs")
        if any(v.get(k) not in (None,"","unknown","unspecified") for k in ("color_space","color_primaries","color_transfer")):
            raise ValueError("Generated color labels are not missing")
        if not any(s["codec_type"]=="audio" and s["codec_name"]=="pcm_s16le" for s in report["streams"]):
            raise ValueError("Generated PCM audio missing")
        pl=video(probe(a.plate,ffprobe))
        if (pl["width"],pl["height"])!=(1920,1080):
            raise ValueError("Select a 1920x1080 Plate")
        manifest={"schema":1,"cases":[
            {"id":"BASE","label":"baseline","source":str(asset),"plate":str(a.plate.resolve()),"expect_route":"plate-existing"},
            {"id":"CANDIDATE","label":"candidate","source":str(asset),"plate":str(a.plate.resolve()),"expect_route":"plate-direct"}
        ]}
        if a.candidate_only:
            manifest["cases"]=manifest["cases"][1:]
        plan=folder/"manifest.json"
        plan.write_text(json.dumps(manifest,ensure_ascii=False),encoding="utf-8")
        print("One new 6s source: SAR 4:3, missing color primaries/matrix/transfer, PCM audio.",flush=True)
        print("CANDIDATE only; stop on failure." if a.candidate_only else "BASE -> CANDIDATE; stop on failure. Compare local output videos.",flush=True)
        args=[sys.executable,str(HERE/"runtime_batch.py"),"--manifest",str(plan),
              "--candidate",str(a.candidate.resolve()),"--ffmpeg",str(a.ffmpeg.resolve()),"--out",str(a.out),"--run"]
        if not a.candidate_only:
            args+=["--baseline",str(a.baseline.resolve())]
        return subprocess.run(args,shell=False).returncode
    except (Exception,KeyboardInterrupt) as exc:
        print("BLOCKED:",exc,flush=True)
        print("Results:",rb.package(folder,{"status":"BLOCKED","gpu":"NOT_RUN","error":repr(exc)}),flush=True)
        return 1


if __name__=="__main__":
    sys.exit(main())
