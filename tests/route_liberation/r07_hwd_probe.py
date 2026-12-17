"""R07h: D3D11VA selected-state production preparation on 8-bit SDR HEVC FRUC."""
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
    for key in ("candidate","sdr","ffmpeg","out"):
        p.add_argument("--"+key,type=Path,required=True)
    a=p.parse_args()
    candidate,sdr,ffmpeg=[getattr(a,k).resolve(strict=True) for k in ("candidate","sdr","ffmpeg")]
    ffprobe=ffmpeg.with_name("ffprobe.exe")
    out=a.out.resolve()
    root=out/("R07_hwd_inputs_"+uuid.uuid4().hex[:12])
    root.mkdir(parents=True,exist_ok=False)
    # Reuse an existing short clip; only stream-copy longer inputs.
    header=json.loads(subprocess.run([str(ffprobe),"-v","error","-show_format","-of","json",str(sdr)],capture_output=True,check=True,timeout=30).stdout)
    if float(header["format"]["duration"])>12:
        target=root/"sdr.mkv"
        clip(sdr,target,ffmpeg)
        sdr=target
    report=probe(sdr,ffprobe)
    v=video(report)
    if not short_sample(report) or v.get("codec_name")!="h264" or v.get("pix_fmt") not in {"yuv420p","nv12"}:
        raise ValueError("R07h requires a short progressive 8-bit H264 SDR source")
    manifest=root/"manifest.json"
    manifest.write_text(json.dumps({"schema":1,"cases":[{"id":"R07_D3D11VA_SDR_HEVC_FRUC","label":"candidate","source":str(sdr),"expect_route":"r04-hevc-fruc"}]},indent=2),encoding="utf-8")
    env=dict(os.environ,FGS_RL_R07_HWD_PRODUCTION="d3d11va")
    env.pop("FGS_RL_R07_HWD_DIAGNOSTIC",None)
    return subprocess.call([sys.executable,str(Path(__file__).with_name("runtime_batch.py")),"--manifest",str(manifest),"--candidate",str(candidate),"--ffmpeg",str(ffmpeg),"--out",str(out),"--visual-gate","--run"],env=env,shell=False)

if __name__=="__main__":
    sys.exit(main())
