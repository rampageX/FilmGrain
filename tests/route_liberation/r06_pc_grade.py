"""PC Digital Grain: two representative paths, same verified short video."""
import argparse
import json
import math
from pathlib import Path
import struct
import subprocess
import sys
import uuid
import zipfile

from r04_digital_batch import clip
from r05_av1_hdr_grade import valid_lut
from runtime_smoke import (probe, video, short_sample, sdr_grade_defaults,
                           sdr_grade_range, packets, verify_packets)
from runtime_batch import validate_plan
from route_benchmark import sha256

HERE=Path(__file__).resolve().parent


def make_cases(source,lut):
    common={"label":"candidate","source":str(source),"lut":str(lut)}
    return [
        dict(common,id="A11_AV1_PC_GPU_GRADE_FRUC",expect_route="r04-av1-grade-gpu-fruc"),
        dict(common,id="A11_HEVC_PC_CPU_GRADE",expect_route="r04-hevc-grade"),
    ]


def quantization_probe(ffmpeg,root):
    width,height=256,16
    ramp=root/"ramp.yuv"
    ramp.write_bytes(struct.pack("<"+"H"*(width*height*3//2),
        *([round(x*1023/(width-1)) for _ in range(height) for x in range(width)]+[512]*(width*height//2))))
    (root/"identity.cube").write_text("LUT_3D_SIZE 2\n"+"\n".join(f"{r} {g} {b}" for b in (0,1) for g in (0,1) for r in (0,1))+"\n",encoding="ascii")
    signal="setparams=range=full:color_primaries=bt709:color_trc=bt709:colorspace=bt709,"
    filters={"cpu_lut":"format=gbrp16le,lut3d=file=identity.cube:interp=tetrahedral,format=yuv420p",
             "p010_quantization":"format=p010le,format=yuv420p"}
    results={}
    for key,graph in filters.items():
        cmd=[str(ffmpeg),"-hide_banner","-nostdin","-v","info","-filter_threads","1","-f","rawvideo",
             "-pixel_format","yuv420p10le","-video_size",f"{width}x{height}","-framerate","25","-i",str(ramp),
             "-frames:v","1","-vf",signal+graph+",showinfo","-c:v","rawvideo","-threads:v","1",
             "-pix_fmt","yuv420p","-f","rawvideo","-"]
        p=subprocess.run(cmd,cwd=root,capture_output=True,timeout=30,shell=False)
        (root/(key+".log")).write_bytes(p.stderr)
        p.check_returncode()
        if len(p.stdout)!=width*height*3//2:
            raise ValueError("Incomplete PC ramp: "+key)
        y=p.stdout[:width*height]
        center=y[128]
        log=p.stderr.decode("utf-8",errors="replace")
        if min(y)>1 or max(y)<254 or abs(center-128)>2 or "color_range:pc color_space:bt709 color_primaries:bt709 color_trc:bt709" not in log:
            raise ValueError("PC quantization lost range: "+key)
        results[key]={"status":"PASS","min_y":min(y),"max_y":max(y),"mid_y":center}
    return results


def prepare_source(source,ffmpeg,ffprobe,root):
    duration=float(subprocess.run([str(ffprobe),"-v","error","-show_entries","format=duration",
        "-of","default=nw=1:nk=1",str(source)],capture_output=True,check=True,timeout=30,shell=False).stdout.strip())
    if not math.isfinite(duration) or duration<=0:
        raise ValueError("Invalid source duration")
    if duration>12:
        short=root/"sdr.mkv"
        clip(source,short,ffmpeg)
        source=short
    before=probe(source,ffprobe)
    v=video(before)
    if not short_sample(before):
        raise ValueError("Expected short progressive SDR")
    defaults=sdr_grade_defaults(v,allow_pc=True)
    range_code=sdr_grade_range(v)
    if range_code=="pc" and not defaults:
        return source,{"kind":"existing PC clip","sha256":sha256(source)}
    # Convert values, not just metadata, in an isolated lossless test fixture.
    # The original TV video and all user files remain unchanged.
    dest=root/"pc.mkv"
    range_filter="scale=in_range="+range_code+":out_range=pc:in_color_matrix=bt709:out_color_matrix=bt709,format=yuv420p10le"
    graph=defaults+range_filter+",setparams=range=full:color_primaries=bt709:color_trc=bt709:colorspace=bt709"
    cmd=[str(ffmpeg),"-hide_banner","-nostdin","-n","-copyts","-i",str(source),"-map","0:v:0","-map","0:a?",
         "-vf",graph,"-c:v","ffv1","-threads:v","4","-fps_mode:v","passthrough","-c:a","copy",
         "-color_range","pc","-colorspace","bt709","-color_primaries","bt709","-color_trc","bt709",str(dest)]
    with (root/"source_prepare.log").open("wb") as log:
        subprocess.run(cmd,stdout=log,stderr=subprocess.STDOUT,check=True,timeout=120,shell=False)
    after=probe(dest,ffprobe)
    w=video(after)
    for key in ("width","height","nb_read_frames","avg_frame_rate","sample_aspect_ratio"):
        if v.get(key)!=w.get(key):
            raise ValueError("PC fixture changed "+key)
    if sdr_grade_range(w)!="pc" or sdr_grade_defaults(w,allow_pc=True) or w.get("pix_fmt")!="yuv420p10le":
        raise ValueError("PC fixture has wrong range or format")
    timeline=verify_packets(before,after,packets(source,ffprobe),packets(dest,ffprobe))
    return dest,{"kind":"isolated full-range conversion","source_sha256":sha256(source),"sha256":sha256(dest),"timeline":timeline}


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
        print(json.dumps({"status":"NOT_RUN","cases":validate_plan({"schema":1,"cases":make_cases("pc.mkv","LUT.cube")})},indent=2))
        return 0
    if any(getattr(a,k) is None for k in ("candidate","sdr","lut","ffmpeg","out")):
        p.error("all runtime paths required")
    out=a.out.resolve()
    root=out/("R06_pc_inputs_"+uuid.uuid4().hex[:12])
    root.mkdir(parents=True,exist_ok=False)
    proof={"status":"FAIL","phase":"PC preflight"}
    try:
        ffmpeg=a.ffmpeg.resolve(strict=True)
        ffprobe=ffmpeg.with_name("ffprobe.exe").resolve(strict=True)
        lut=a.lut.resolve(strict=True)
        if not valid_lut(lut):
            raise ValueError("Expected valid 3D CUBE LUT")
        proof["ffmpeg_sha256"]=sha256(ffmpeg)
        proof["quantization"]=quantization_probe(ffmpeg,root)
        source,proof["source"]=prepare_source(a.sdr.resolve(strict=True),ffmpeg,ffprobe,root)
        proof["status"]="PASS"
    except (Exception,KeyboardInterrupt) as exc:
        proof["error"]=repr(exc)
    def write_proof(z):
        z.writestr("pc_preflight.json",json.dumps(proof,indent=2,ensure_ascii=False))
        for f in sorted(root.glob("*.log")):
            z.write(f,"pc_preflight/"+f.name)
    if proof["status"]!="PASS":
        archive=out/("Results_RL_Batch_"+uuid.uuid4().hex[:12]+".zip")
        with zipfile.ZipFile(archive,"w",compression=zipfile.ZIP_DEFLATED) as z:
            z.writestr("summary.json",json.dumps({"schema":1,"status":"FAIL","visual":"NOT_RUN","results":[],"reason":"PC preflight failed; production NOT_RUN"},indent=2))
            write_proof(z)
        print("Results:",archive,flush=True)
        return 1
    print("PC preflight PASS:",proof,flush=True)
    manifest=root/"manifest.json"
    manifest.write_text(json.dumps({"schema":1,"cases":validate_plan({"schema":1,"cases":make_cases(source,lut)})},indent=2),encoding="utf-8")
    before=set(out.glob("Results_RL_Batch_*.zip"))
    rc=subprocess.call([sys.executable,str(HERE/"runtime_batch.py"),"--manifest",str(manifest),
        "--candidate",str(a.candidate.resolve(strict=True)),"--ffmpeg",str(ffmpeg),"--out",str(out),"--visual-gate","--run"],shell=False)
    new=set(out.glob("Results_RL_Batch_*.zip"))-before
    if len(new)!=1:
        raise RuntimeError("Expected one batch result archive")
    with zipfile.ZipFile(next(iter(new)),"a",compression=zipfile.ZIP_DEFLATED) as z:
        write_proof(z)
    return rc


if __name__=="__main__":
    sys.exit(main())
