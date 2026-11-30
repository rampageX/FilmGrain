"""A11 missing SDR tags: one shared clip, two distinct production paths."""
import argparse
import json
import math
from pathlib import Path
import subprocess
import sys
import uuid
from r04_digital_batch import clip
from r05_av1_hdr_grade import valid_lut
from runtime_smoke import probe, video, short_sample, sdr_grade_defaults
from runtime_batch import validate_plan

HERE=Path(__file__).resolve().parent

def make_cases(source,lut):
    common={"label":"candidate","source":str(source),"lut":str(lut)}
    return [
        dict(common,id="A11_AV1_UNTAGGED_GPU_GRADE_FRUC",expect_route="r04-av1-grade-gpu-fruc"),
        dict(common,id="A11_HEVC_UNTAGGED_CPU_GRADE",expect_route="r04-hevc-grade"),
    ]

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for key in ("candidate","sdr","lut","ffmpeg","out"):
        p.add_argument("--"+key,type=Path)
    p.add_argument("--plan-only",action="store_true")
    p.add_argument("--check-lut",type=Path)
    a=p.parse_args()
    if a.check_lut is not None:
        try:
            return 0 if valid_lut(a.check_lut) else 1
        except (OSError,ValueError):
            return 1
    if a.plan_only:
        print(json.dumps({"status":"NOT_RUN","cases":validate_plan({"schema":1,"cases":make_cases("untagged.mkv","LUT.cube")})},indent=2))
        return 0
    if any(getattr(a,k) is None for k in ("candidate","sdr","lut","ffmpeg","out")):
        p.error("all runtime paths are required")
    source=a.sdr.resolve(strict=True)
    lut=a.lut.resolve(strict=True)
    ffmpeg=a.ffmpeg.resolve(strict=True)
    ffprobe=ffmpeg.with_name("ffprobe.exe").resolve(strict=True)
    if not valid_lut(lut):
        raise ValueError("Expected a valid 3D CUBE LUT")
    root=a.out.resolve()/("R06_defaults_inputs_"+uuid.uuid4().hex[:12])
    root.mkdir(parents=True,exist_ok=False)
    report=subprocess.run([str(ffprobe),"-v","error","-show_entries","format=duration","-of","default=nw=1:nk=1",str(source)],capture_output=True,check=True,timeout=30,shell=False)
    duration=float(report.stdout.strip())
    if not math.isfinite(duration) or duration<=0:
        raise ValueError("Invalid source duration")
    if duration>12:
        dest=root/"sdr.mkv"
        clip(source,dest,ffmpeg)
        source=dest
    before=probe(source,ffprobe)
    if not short_sample(before):
        raise ValueError("Expected short progressive SDR sample")
    v=video(before)
    defaults=sdr_grade_defaults(v)
    if not defaults:
        dest=root/"untagged.mkv"
        bsf={"av1":"av1_metadata","hevc":"hevc_metadata","h264":"h264_metadata"}.get(v["codec_name"])
        if not bsf:
            raise ValueError("No metadata-only stripping route for this source codec")
        # Do not change the actual range or samples. Only remove the three color labels.
        cmd=[str(ffmpeg),"-hide_banner","-nostdin","-n","-i",str(source),"-map","0:v:0","-map","0:a?","-c","copy","-bsf:v",bsf+"=colour_primaries=2:transfer_characteristics=2:matrix_coefficients=2" if bsf!="av1_metadata" else bsf+"=color_primaries=2:transfer_characteristics=2:matrix_coefficients=2","-color_primaries","2","-color_trc","2","-colorspace","2","-color_range","tv",str(dest)]
        with dest.with_suffix(".log").open("wb") as log:
            subprocess.run(cmd,stdout=log,stderr=subprocess.STDOUT,check=True,timeout=60,shell=False)
        after=probe(dest,ffprobe)
        w=video(after)
        for key in ("width","height","pix_fmt","nb_read_frames","color_range"):
            if v.get(key)!=w.get(key):
                raise ValueError("Metadata-only fixture changed "+key)
        if any(w.get(k) not in (None,"","unknown","unspecified") for k in ("color_space","color_primaries","color_transfer")):
            raise ValueError("Metadata-only fixture still has explicit color labels")
        source=dest
        defaults=sdr_grade_defaults(w)
    if not defaults:
        raise ValueError("Expected actual missing SDR tags")
    print("Actual missing SDR tags:",defaults,flush=True)
    manifest=root/"manifest.json"
    cases=validate_plan({"schema":1,"cases":make_cases(source,lut)})
    manifest.write_text(json.dumps({"schema":1,"cases":cases},indent=2),encoding="utf-8")
    return subprocess.call([sys.executable,str(HERE/"runtime_batch.py"),"--manifest",str(manifest),"--candidate",str(a.candidate.resolve(strict=True)),"--ffmpeg",str(ffmpeg),"--out",str(a.out.resolve()),"--visual-gate","--run"],shell=False)

if __name__=="__main__":
    sys.exit(main())
