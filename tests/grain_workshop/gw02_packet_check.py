import hashlib
import json
import os
import pathlib
import re
import shutil
import subprocess
import sys
import urllib.request

root = pathlib.Path(sys.argv[1]).resolve()
root.mkdir(parents=True, exist_ok=True)
driver = pathlib.Path(sys.argv[2]).resolve()
tools = root.parent/"packet-tools"
tools.mkdir(parents=True, exist_ok=True)
def sha(p):
    return hashlib.sha256(p.read_bytes()).hexdigest()
def run(args, log):
    result = subprocess.run([str(x) for x in args], stdout=subprocess.PIPE,
                            stderr=subprocess.STDOUT, timeout=180)
    (root/log).write_bytes(result.stdout)
    if result.returncode:
        raise RuntimeError(f"{args[0]} exit {result.returncode}: {result.stdout[-3000:]!r}")
    return result.stdout
import zipfile
ffzip = tools/"ffmpeg.zip"
urllib.request.urlretrieve("https://github.com/GyanD/codexffmpeg/releases/download/9.1/ffmpeg-9.1-essentials_build.zip",ffzip)
assert sha(ffzip)=="b9bbbb3acece000cbeec994f856649354e52c773807841e78908374b24d658fd","FFmpeg asset hash"
with zipfile.ZipFile(ffzip) as z:
    z.extractall(tools/"ffmpeg")
matches=list((tools/"ffmpeg").rglob("ffmpeg.exe"))
assert len(matches)==1
ffmpeg=matches[0]
ffprobe=ffmpeg.with_name("ffprobe.exe")
assert ffprobe.is_file()
run([ffmpeg, "-version"], "ffmpeg-version.log")
run([ffprobe, "-version"], "ffprobe-version.log")
archive = tools/"grav1synth.zip"
url = "https://github.com/rampageX/grav1synth/releases/download/v0.2.3/grav1synth-v0.2.3-windows-x64.zip"
urllib.request.urlretrieve(url, archive)
assert sha(archive) == "ac137d6ef47dbfdb3fa870354a294e7b1f53f054884aa14fd2aff983f0c8fc91", "grav1synth asset hash"
import zipfile
with zipfile.ZipFile(archive) as z:
    z.extractall(tools/"grav")
matches = list((tools/"grav").rglob("grav1synth.exe"))
assert len(matches)==1
grav = matches[0]
run([grav, "--version"], "grav-version.log")
def probe(file, label):
    j=json.loads(run([ffprobe,"-v","error","-select_streams","v:0","-show_entries",
                      "stream=time_base:packet=pts,duration","-of","json",file], label+".json"))
    num,den=map(int,j["streams"][0]["time_base"].split("/"))
    pts=[int(x["pts"]) for x in j["packets"]]
    return num,den,pts,j["packets"]
def trace(file, label):
    data=run([ffmpeg,"-hide_banner","-i",file,"-map","0:v","-c","copy","-bsf:v","trace_headers","-f","null","-"],label+".trace.log").decode(errors="replace")
    frames=[]
    current=None
    for line in data.splitlines():
        if "[trace_headers @" not in line: continue
        if "Packet:" in line:
            m=re.search(r"\bpts (-?\d+)",line)
            assert m,line
            current={"pts":int(m.group(1)),"fields":{},"headers":0}
            frames.append(current)
        elif current is not None:
            if re.search(r"\] Frame Header\s*$",line):
                current["headers"]+=1
            m=re.search(r"\]\s+\d+\s+(\w+(?:\[\d+\])?)\s+[01]+\s+=\s+(-?\d+)\s*$",line)
            if m:
                key,value=m.group(1),int(m.group(2))
                if key in ("apply_grain","grain_seed","num_y_points","point_y_value[0]","point_y_value[1]","point_y_scaling[0]","point_y_scaling[1]"):
                    assert key not in current["fields"],(key,current)
                    current["fields"][key]=value
    return frames
report={"ffmpeg_archive_sha256":sha(ffzip),"ffmpeg_sha256":sha(ffmpeg),"ffprobe_sha256":sha(ffprobe),"grav_exe_sha256":sha(grav),"grav_archive_sha256":sha(archive),"cases":{}}
for mode in ("cfr","vfr"):
    clean=root/(mode+"-clean.mkv")
    grain=root/(mode+"-grain.mkv")
    table=root/(mode+".tbl")
    args=[ffmpeg,"-v","error","-f","lavfi","-i","testsrc2=size=64x64:rate=24","-frames:v","12"]
    if mode=="vfr":
        args+=["-vf",r"settb=1/1000,setpts=50*N+17*mod(N\,3)","-fps_mode","passthrough","-enc_time_base","1/1000"]
    args+=["-c:v","libaom-av1","-cpu-used","8","-g","1","-lag-in-frames","0","-pix_fmt","yuv420p","-y",clean]
    run(args,mode+"-encode.log")
    n,d,pts,packets=probe(clean,mode+"-before")
    assert len(pts)==12 and pts[0]==0 and all(a<b for a,b in zip(pts,pts[1:])),pts
    if mode=="vfr":
        assert pts==[50*i+17*(i%3) for i in range(12)],pts
        assert len(set(b-a for a,b in zip(pts,pts[1:])))==2,pts
        # Fixture-defined terminal timestamp, not an inferred media duration.
        assert (n,d)==(1,1000)
        end=600
    else:
        end=pts[-1]+int(packets[-1]["duration"])
    ptsfile=root/(mode+"-pts.txt")
    ptsfile.write_text("\n".join(map(str,pts))+"\n",encoding="ascii")
    run([driver,ptsfile,end,n,d,table],mode+"-map.log")
    run([grav,"apply",clean,"-o",grain,"-g",table],mode+"-apply.log")
    an,ad,after,_=probe(grain,mode+"-after")
    assert (an,ad,after)==(n,d,pts), (mode,after,pts)
    frames=trace(grain,mode)
    assert len(frames)==12 and [f["pts"] for f in frames]==pts,frames
    seeds=[]
    for i,f in enumerate(frames):
        assert f["headers"]==1,f
        k=i%6
        enabled=k in (0,1,4,5)
        fields=f["fields"]
        assert fields.get("apply_grain")==int(enabled),(mode,i,fields)
        if enabled:
            original=100 if k<2 else 65000
            # Each table event is separate, so the existing writer increments
            # its own seed exactly once. Record rather than disguise this.
            expected=(original+10956)&65535
            assert fields.get("grain_seed")==expected,(mode,i,fields,expected)
            assert fields.get("num_y_points")==2,(mode,i,fields)
            assert [fields.get("point_y_value[0]"),fields.get("point_y_value[1]")]==[0,255],fields
            assert [fields.get("point_y_scaling[0]"),fields.get("point_y_scaling[1]")]==([6,12] if k<2 else [24,32]),fields
            seeds.append({"frame":i,"table":original,"bitstream":expected})
    # Verify complete software decoding, not GPU or pixel equivalence.
    run([ffmpeg,"-v","error","-i",grain,"-map","0:v","-f","null","-"],mode+"-decode.log")
    report["cases"][mode]={"packet_pts":pts,"time_base":[n,d],"fixture_end_pts":end,"frames":frames,"seed_changes":seeds}
    print(f"PASS {mode}: 12 packet PTS, 8 active / 2 disabled / 2 gaps, scaling and writer seed increment")
(root/"packet-report.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
# Keep the test evidence, not third-party executable distribution.
shutil.rmtree(tools)
