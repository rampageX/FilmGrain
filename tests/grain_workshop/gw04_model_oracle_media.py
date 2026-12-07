"""Exercise the complete-field oracle on actual 8/10-bit 4:2:0 AV1 media.
Stock writer: explicitly low-delay fixture, no production GOP change.
Optional native candidate: normal Random Access GOP, same field expectations.
"""
import argparse
import hashlib
import json
import os
import subprocess
import tempfile
import urllib.request
import zipfile
from fractions import Fraction
from pathlib import Path
from gw04_model_oracle import Model, compare_payloads, read_payloads
from gw04_reference_plan import make_plan, read_trace, ticks

a = argparse.ArgumentParser()
a.add_argument("evidence", type=Path)
a.add_argument("--candidate", type=Path)
args = a.parse_args()
out = args.evidence.resolve()
out.mkdir(parents=True, exist_ok=True)
candidate = args.candidate.resolve() if args.candidate else None
env = dict(os.environ)
env.pop("FGS_GW04_REFERENCE_PLAN", None)


def run(command, name):
    p = subprocess.run([str(x) for x in command], stdout=subprocess.PIPE,
                       stderr=subprocess.STDOUT, timeout=300, env=env)
    (out / name).write_bytes(p.stdout)
    if p.returncode:
        raise RuntimeError((name, p.returncode, p.stdout[-4000:]))
    return p.stdout


def download(root, name, url, expected, filename):
    z = root / (name + ".zip")
    urllib.request.urlretrieve(url,z)
    with z.open("rb") as f:
        assert hashlib.file_digest(f,"sha256").hexdigest() == expected
    with zipfile.ZipFile(z) as f:
        f.extractall(root / name)
    files = list((root / name).rglob(filename))
    assert len(files) == 1, files
    return files[0]


def clock(probe, file, label):
    j = json.loads(run([probe, "-v", "error", "-select_streams", "v:0", "-show_frames",
        "-show_entries", "stream=time_base:frame=pts,duration", "-of", "json", file], label + "-frames.json"))
    tb = Fraction(j["streams"][0]["time_base"])
    frames = j["frames"]
    assert frames and int(frames[-1]["duration"]) > 0
    pts = [int(f["pts"])*tb for f in frames]
    end = (int(frames[-1]["pts"])+int(frames[-1]["duration"]))*tb
    return pts, end


def trace(ff, probe, file, label, pts):
    j = json.loads(run([probe, "-v", "error", "-select_streams", "v:0", "-show_packets",
        "-show_entries", "stream=time_base:packet=pts", "-of", "json", file], label+"-packets.json"))
    raw = run([ff,"-hide_banner","-nostats","-i",file,"-map","0:v:0","-c","copy",
               "-bsf:v","trace_headers","-f","null","-"],label+".trace.log").decode(errors="replace")
    rows, topology = make_plan(read_trace(raw,j),pts)
    return rows, topology, raw


def pixels(ff, file, label):
    raw = run([ff,"-v","error","-c:v","libdav1d","-filmgrain","0","-i",file,
               "-map","0:v:0","-an","-f","framemd5","-"], label+".framemd5").decode()
    return [line.split(",")[-1].strip() for line in raw.splitlines() if line and not line.startswith("#")]


def model_at(i):
    # Mix explicit chroma, from-luma and luma-only; span lag 0..3,
    # signed AR coefficients, all legal shift values and 9-bit offsets.
    kind = i % 5
    if kind == 0 or kind == 4:
        return None
    lag = (i // 5) % 4
    n = 2*lag*(lag+1)
    luma = ((0,8+i%20),(128,20+i%24),(255,38+i%32))
    explicit = kind == 1
    from_luma = int(kind == 2)
    cb = ((0,12),(128,22+i%20),(255,35)) if explicit else ()
    cr = ((0,17),(128,29+i%20),(255,43)) if explicit else ()
    coeff = tuple((j+i)%15-7 for j in range(n))
    cb_coeff = tuple((j+2*i)%17-8 for j in range(n+1)) if explicit or from_luma else (0,)*(n+1)
    cr_coeff = tuple((j+3*i)%19-9 for j in range(n+1)) if explicit or from_luma else (0,)*(n+1)
    p = (lag,6+i%4,i%4,8+(i+1)%4,from_luma,i%2,31,73,260,41,83,380)
    return Model(p,(luma,cb,cr),(coeff,cb_coeff,cr_coeff))


def table(path,pts,end):
    active = {}
    lines = ["filmgrn1"]
    boundaries = [ticks(t) for t in pts+[end]]
    for i,(start,stop) in enumerate(zip(boundaries,boundaries[1:])):
        model = model_at(i)
        seed = (65000+i*37)&65535
        if model is None:
            # Distinct explicit disable and uncovered gap.
            if i%5==0:
                lines.append(f"E {start} {stop} 0 {seed} 0")
            continue
        active[start]=(model,seed)
        lines.append(f"E {start} {stop} 1 {seed} 1")
        lines.append("p "+" ".join(map(str,model.p)))
        for name,curve in zip(("sY","sCb","sCr"),model.curves):
            lines.append(" ".join([name,str(len(curve))]+[str(v) for pair in curve for v in pair]))
        for name,coeff in zip(("cY","cCb","cCr"),model.coeffs):
            lines.append(" ".join([name]+[str(v) for v in coeff]))
    path.write_text("\n".join(lines)+"\n",encoding="ascii")
    return active


report = {}
with tempfile.TemporaryDirectory(prefix="GW04_model_") as tmp:
    root=Path(tmp)
    ff=download(root,"ffmpeg","https://github.com/rampageX/FFmpeg/releases/download/fgs-2026.11.22-hdr/FGS-FFmpeg-Master-Windows-x64-Static.zip",
                "6dd17ee5f84251bb41550bc139c8221431c622519ee672c685ba8960d32ae9ac","ffmpeg.exe")
    probe=ff.with_name("ffprobe.exe")
    writer=candidate or download(root,"stock","https://github.com/rampageX/grav1synth/releases/download/v0.2.3/grav1synth-v0.2.3-windows-x64.zip",
                "ac137d6ef47dbfdb3fa870354a294e7b1f53f054884aa14fd2aff983f0c8fc91","grav1synth.exe")
    for name,fmt,limited in [("limited8","yuv420p",True),("full10","yuv420p10le",False)]:
        folder=root/(name+" & ( ) ^ % ! \u4e2d\u6587")
        folder.mkdir()
        base=folder/"base.mkv"
        params="film-grain=0:tune=0"+("" if candidate else ":pred-struct=1")
        if fmt.endswith("10le"):
            params="hbd-mds=1:"+params
        log=run([ff,"-v","error","-f","lavfi","-i","testsrc2=size=640x480:rate=24",
            "-frames:v","96","-an","-c:v","libsvtav1","-pix_fmt",fmt,"-preset","6",
            "-svtav1-params",params,"-crf","40","-color_range","tv" if limited else "pc",
            "-colorspace","bt709","-color_primaries","bt709","-color_trc","bt709",
            "-fps_mode","passthrough","-enc_time_base","1/1000","-y",base],name+"-encode.log")
        assert b"SVT-AV1-HDR" in log
        pts,end=clock(probe,base,name+"-base")
        assert len(pts)==96
        rows,topology,_=trace(ff,probe,base,name+"-base",pts)
        assert (topology["hidden"]>0 and topology["show_existing"]>0) if candidate else (topology["hidden"]==topology["show_existing"]==0)
        tbl=folder/"models.tbl"
        active=table(tbl,pts,end)
        (out/(name+".tbl")).write_bytes(tbl.read_bytes())
        final=folder/"grain.mkv"
        command=[writer,"apply",base,"-o",final,"-g",tbl,"--replace","-y"]
        if candidate:
            command+=["--reference-clock"]
        run(command,name+"-apply.log")
        assert clock(probe,final,name+"-output")== (pts,end)
        actual_rows,_,raw=trace(ff,probe,final,name+"-output",pts)
        assert actual_rows==rows
        counts,errors=compare_payloads(actual_rows,read_payloads(raw,limited),active,limited)
        (out/(name+"-errors.json")).write_text(json.dumps(errors,indent=2),encoding="utf-8")
        assert not errors,(name,errors[:2])
        assert pixels(ff,base,name+"-base")==pixels(ff,final,name+"-output")
        report[name]=dict(counts,topology=topology,model_mismatches=0,exact_clock=True,base_pixels_unchanged=True)
        print("PASS actual complete-model syntax",name,json.dumps(report[name]),flush=True)
(out/"report.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
