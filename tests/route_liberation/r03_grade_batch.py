"""Two directed R03 cases, using one isolated stream-copy clip and the shared runner."""
import argparse
import json
from pathlib import Path
import subprocess
import sys
import uuid

import route_benchmark as rb

HERE=Path(__file__).resolve().parent

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for key in ("candidate","source","plate","lut","ffmpeg","out"):
        p.add_argument("--"+key,type=Path,required=True)
    p.add_argument("--run",action="store_true")
    a=p.parse_args()
    if not a.run:
        print("NOT_RUN: A09f FRUC grade, A14b CPU tone grade; one shared HLG clip")
        return 0
    root=a.out.resolve()/("R03_inputs_"+uuid.uuid4().hex[:12])
    root.mkdir(parents=True,exist_ok=False)
    clip=root/"hlg.mkv"
    manifest=root/"manifest.json"
    source=a.source.resolve(strict=True)
    ffmpeg=a.ffmpeg.resolve(strict=True)
    cmd=[str(ffmpeg),"-hide_banner","-nostdin","-n","-noaccurate_seek","-ss","0","-i",str(source),"-t","8","-map","0:v:0","-map","0:a?","-c","copy","-avoid_negative_ts","make_zero",str(clip)]
    with (root/"clip.log").open("wb") as log:
        subprocess.run(cmd,stdout=log,stderr=subprocess.STDOUT,check=True,timeout=60,shell=False)
    shared={"source":str(clip),"label":"candidate","plate":str(a.plate.resolve(strict=True)),"lut":str(a.lut.resolve(strict=True))}
    cases=[dict(shared,id="A09f",expect_route="r03-fruc-grade"),dict(shared,id="A14b",expect_route="r03-cpu-tone-grade")]
    manifest.write_text(json.dumps({"schema":1,"cases":cases},indent=2),encoding="utf-8")
    print("Shared clip:",clip,flush=True)
    return subprocess.call([sys.executable,str(HERE/"runtime_batch.py"),"--manifest",str(manifest),"--candidate",str(a.candidate.resolve(strict=True)),"--ffmpeg",str(ffmpeg),"--out",str(a.out.resolve()),"--visual-gate","--run"],shell=False)

if __name__=="__main__":
    sys.exit(main())
