"""Two AV1 HDR-to-SDR routes using a single short HLG source."""
import argparse
import json
from pathlib import Path
import subprocess
import sys
import uuid
from r04_digital_batch import clip
from runtime_batch import validate_plan
from runtime_smoke import probe

HERE=Path(__file__).resolve().parent
def main():
    p=argparse.ArgumentParser(description=__doc__)
    for key in ("candidate","hlg","ffmpeg","out"):
        p.add_argument("--"+key,type=Path,required=True)
    a=p.parse_args()
    source=a.hlg.resolve(strict=True)
    ffmpeg=a.ffmpeg.resolve(strict=True)
    root=a.out.resolve()/("R05_hdr_inputs_"+uuid.uuid4().hex[:12])
    root.mkdir(parents=True,exist_ok=False)
    if float(probe(source,ffmpeg.with_name("ffprobe.exe"))["format"]["duration"])>12:
        dest=root/"hlg.mkv"
        clip(source,dest,ffmpeg)
        source=dest
    manifest=root/"manifest.json"
    cases=validate_plan({"schema":1,"cases":[{"id":"D04_AV1_HDR_FRUC_DIGITAL","label":"candidate","source":str(source),"expect_route":"r04-av1-hdr-fruc"},{"id":"A10_AV1_HDR_CPU_TONE_DIGITAL","label":"candidate","source":str(source),"expect_route":"r04-av1-hdr"}]})
    manifest.write_text(json.dumps({"schema":1,"cases":cases},indent=2),encoding="utf-8")
    return subprocess.call([sys.executable,str(HERE/"runtime_batch.py"),"--manifest",str(manifest),"--candidate",str(a.candidate.resolve()),"--ffmpeg",str(ffmpeg),"--out",str(a.out.resolve()),"--visual-gate","--run"],shell=False)
if __name__=="__main__":
    sys.exit(main())
