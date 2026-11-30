"""R07g: D3D11VA fallback diagnostic on the established Main10 HLG graph."""
import argparse
import json
import os
from pathlib import Path
import subprocess
import sys
import uuid

from r04_digital_batch import clip
from runtime_smoke import probe, short_sample, video

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for key in ("candidate","hlg","ffmpeg","out"):
        p.add_argument("--"+key,type=Path,required=True)
    a=p.parse_args()
    candidate,hlg,ffmpeg=[getattr(a,k).resolve(strict=True) for k in ("candidate","hlg","ffmpeg")]
    ffprobe=ffmpeg.with_name("ffprobe.exe")
    out=a.out.resolve()
    root=out/("R07_hwd_inputs_"+uuid.uuid4().hex[:12])
    root.mkdir(parents=True,exist_ok=False)
    # Reuse an existing short clip; only stream-copy longer inputs.
    header=json.loads(subprocess.run([str(ffprobe),"-v","error","-show_format","-of","json",str(hlg)],capture_output=True,check=True,timeout=30).stdout)
    if float(header["format"]["duration"])>12:
        target=root/"hlg.mkv"
        clip(hlg,target,ffmpeg)
        hlg=target
    report=probe(hlg,ffprobe)
    v=video(report)
    if not short_sample(report, True) or v.get("codec_name")!="hevc" or v.get("pix_fmt") not in {"yuv420p10le","p010le"} or v.get("color_transfer")!="arib-std-b67":
        raise ValueError("R07f requires a short progressive HEVC Main10 HLG source")
    manifest=root/"manifest.json"
    manifest.write_text(json.dumps({"schema":1,"cases":[{"id":"R07_D3D11VA_HLG_AV1_FRUC","label":"candidate","source":str(hlg),"expect_route":"r04-av1-hdr-fruc"}]},indent=2),encoding="utf-8")
    env=dict(os.environ,FGS_RL_R07_HWD_DIAGNOSTIC="d3d11va")
    env.pop("FGS_RL_R07_HWD_PRODUCTION",None)
    return subprocess.call([sys.executable,str(Path(__file__).with_name("runtime_batch.py")),"--manifest",str(manifest),"--candidate",str(candidate),"--ffmpeg",str(ffmpeg),"--out",str(out),"--visual-gate","--run"],env=env,shell=False)

if __name__=="__main__":
    sys.exit(main())
