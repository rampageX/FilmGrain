"""GW04-B baseline only: real looped AV1 packets, no production changes.
Windows OS peak working set per child, independent clock/pixel proof, streamed trace.
The native writer metric covers both passes together, not individual pass timings.
"""
import ctypes
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import time
import urllib.request
import zipfile
from fractions import Fraction
from ctypes import wintypes

audit, writer, out = map(lambda x: Path(x).resolve(), sys.argv[1:4])
out.mkdir(parents=True, exist_ok=True)
env = dict(os.environ)
env.pop("FGS_GW04_REFERENCE_PLAN", None)

class Counters(ctypes.Structure):
    _fields_ = [("cb", wintypes.DWORD), ("PageFaultCount", wintypes.DWORD)] + [
        (name, ctypes.c_size_t) for name in (
            "PeakWorkingSetSize", "WorkingSetSize", "QuotaPeakPagedPoolUsage",
            "QuotaPagedPoolUsage", "QuotaPeakNonPagedPoolUsage", "QuotaNonPagedPoolUsage",
            "PagefileUsage", "PeakPagefileUsage")]
memory = ctypes.WinDLL("psapi", use_last_error=True).GetProcessMemoryInfo
memory.argtypes = [wintypes.HANDLE, ctypes.POINTER(Counters), wintypes.DWORD]
memory.restype = wintypes.BOOL

def peak(p):
    c = Counters()
    c.cb = ctypes.sizeof(c)
    if not memory(int(p._handle), ctypes.byref(c), c.cb):
        return None
    return int(c.PeakWorkingSetSize)

def wait(processes, start, limit=5400):
    peaks = [0 for _ in processes]
    try:
        while True:
            for i,p in enumerate(processes):
                n = peak(p)
                if n is not None:
                    peaks[i] = max(peaks[i], n)
            if all(p.poll() is not None for p in processes):
                break
            if time.monotonic()-start > limit:
                raise TimeoutError("benchmark stage")
            time.sleep(.15)
        if any(p.returncode for p in processes):
            raise RuntimeError("child exit codes "+str([p.returncode for p in processes]))
        return {"wall_seconds":round(time.monotonic()-start,3),
                "peak_working_set_bytes":[n or None for n in peaks]}
    finally:
        for p in processes:
            if p.poll() is None:
                p.kill()
                p.wait()

def run(args, name):
    dest = out/(name+".log")
    with dest.open("wb") as f:
        start=time.monotonic()
        p=subprocess.Popen([str(x) for x in args],stdout=f,stderr=subprocess.STDOUT,env=env)
        stat=wait([p],start)
    print(name,stat,flush=True)
    return stat,dest

def proof(ff, file, clock, table, name):
    dest=out/(name+".log")
    cmd=[ff,"-hide_banner","-nostdin","-nostats","-loglevel","info","-copyts","-i",file,
         "-map","0:v:0","-c","copy","-bsf:v","trace_headers","-f","null","-"]
    with dest.open("wb") as f:
        start=time.monotonic()
        a=subprocess.Popen([str(x) for x in cmd],stdout=subprocess.DEVNULL,stderr=subprocess.PIPE,env=env)
        try:
            b=subprocess.Popen([str(audit),"trace",str(clock),str(table)],stdin=a.stderr,stdout=f,stderr=subprocess.STDOUT,env=env)
        except BaseException:
            a.kill();a.wait();raise
        finally:
            a.stderr.close()
        stat=wait([a,b],start)
    stat["peak_order"]=["ffmpeg","Framework verifier"]
    result=dest.read_text(encoding="ascii")
    row=next(x.split()[1:] for x in result.splitlines() if x.startswith("PROOF "))
    stat["proof"]=dict(zip(("topology","shown","hidden","reused","fields"),[row[0]]+list(map(int,row[1:]))))
    print(name,stat,flush=True)
    return stat

def exact_clock(probe,file,n,name):
    stat,dest=run([probe,"-v","error","-select_streams","v:0","-show_frames",
        "-show_entries","stream=time_base:frame=pts,duration","-of","json",file],name+"-decode-clock")
    j=json.loads(dest.read_bytes())
    tb=Fraction(j["streams"][0]["time_base"]);frames=j["frames"]
    assert len(frames)==n,(name,len(frames),n)
    assert all(int(x["pts"])*tb==Fraction(i,25) for i,x in enumerate(frames)),name
    assert (int(frames[-1]["pts"])+int(frames[-1]["duration"]))*tb==Fraction(n,25),name
    packet_stat,pdest=run([probe,"-v","error","-select_streams","v:0","-show_packets",
        "-show_entries","stream=time_base:packet=pts,duration","-of","json",file],name+"-packet-clock")
    pj=json.loads(pdest.read_bytes());ptb=Fraction(pj["streams"][0]["time_base"]);packets=pj["packets"]
    assert len(packets)==n and all(int(x["pts"])*ptb==Fraction(i,25) for i,x in enumerate(packets)),name
    assert (int(packets[-1]["pts"])+int(packets[-1]["duration"]))*ptb==Fraction(n,25),name
    clock=out/(name+".clock")
    with clock.open("w",encoding="ascii") as w:
        w.write(f"{tb.numerator} {tb.denominator} {int(Fraction(n,25)/tb)}\n")
        for x in frames:w.write(str(x["pts"])+"\n")
    dest.unlink();pdest.unlink()
    return clock,{"decoded":stat,"demux":packet_stat}

def table(path,n):
    # Explicit chroma, maximum point counts and AR lag, varying every frame.
    with path.open("w",encoding="ascii") as f:
        f.write("filmgrn1\n")
        for i in range(n):
            f.write(f"E {i*400000} {(i+1)*400000} 1 {(65000+i*37)&65535} 1\n")
            f.write(f"p 3 {6+i%4} {i%4} {8+i%4} 0 {i%2} 31 73 260 41 83 380\n")
            for tag,count in (("sY",14),("sCb",10),("sCr",10)):
                f.write(tag+" "+str(count)+" "+" ".join(
                    f"{j*255//(count-1)} {8+(i+j*3)%64}" for j in range(count))+"\n")
            for tag,count,m in (("cY",24,15),("cCb",25,17),("cCr",25,19)):
                f.write(tag+" "+" ".join(str((i+j)%m-m//2) for j in range(count))+"\n")

def pixel_hash(ff,file,name):
    stat,dest=run([ff,"-v","error","-c:v","libdav1d","-filmgrain","0","-i",file,
        "-map","0:v:0","-an","-f","hash","-hash","sha256","-"],name+"-pixels")
    return dest.read_text(encoding="ascii").strip(),stat

# Download fixed Master build, identical to prior verified route.
archive=out/"ffmpeg.zip"
urllib.request.urlretrieve("https://github.com/rampageX/FFmpeg/releases/download/fgs-2026.11.22-hdr/FGS-FFmpeg-Master-Windows-x64-Static.zip",archive)
with archive.open("rb") as f:
    assert hashlib.file_digest(f,"sha256").hexdigest()=="6dd17ee5f84251bb41550bc139c8221431c622519ee672c685ba8960d32ae9ac"
with zipfile.ZipFile(archive) as z:z.extractall(out/"ffmpeg")
archive.unlink()
ff,=list((out/"ffmpeg").rglob("ffmpeg.exe"));probe=ff.with_name("ffprobe.exe")
fixture=out/"fixture.mkv"
encode,_=run([ff,"-v","error","-f","lavfi","-i","testsrc2=size=128x96:rate=25",
    "-frames:v","100","-an","-c:v","libsvtav1","-pix_fmt","yuv420p10le","-preset","6",
    "-svtav1-params","hbd-mds=1:film-grain=0:tune=0","-crf","40","-color_range","tv",
    "-colorspace","bt709","-color_primaries","bt709","-color_trc","bt709",
    "-fps_mode","passthrough","-enc_time_base","1/1000","-y",fixture],"fixture-encode")
report={"fixture_encode":encode,"cases":{}}
for n in (100,100000,200000):
    name=str(n);base=out/(name+"-base.mkv");final=out/(name+"-final.mkv")
    tbl=out/(name+".tbl");table(tbl,n)
    mux,_=run([ff,"-v","error","-stream_loop",str(n//100-1),"-i",fixture,
        "-map","0:v:0","-c","copy","-y",base],name+"-loop-mux")
    clock,clock_stat=exact_clock(probe,base,n,name+"-base")
    lookup,lookup_log=run([audit,"lookup",clock,tbl],name+"-lookup")
    assert f"LOOKUP {n} " in lookup_log.read_text(encoding="ascii")
    clean=proof(ff,base,clock,"-",name+"-clean-trace")
    assert clean["proof"]["shown"]==n and clean["proof"]["hidden"]==clean["proof"]["reused"]>0
    native,_=run([writer,"apply",base,"-o",final,"-g",tbl,"--replace","--reference-clock","-y"],name+"-native")
    fc,final_stat=exact_clock(probe,final,n,name+"-final")
    actual=proof(ff,final,fc,tbl,name+"-final-trace")
    assert all(clean["proof"][k]==actual["proof"][k] for k in ("topology","shown","hidden","reused"))
    assert actual["proof"]["fields"]>140*n
    bh,bp=pixel_hash(ff,base,name+"-base");fh,fp=pixel_hash(ff,final,name+"-final")
    assert bh.startswith("SHA256=") and bh==fh
    report["cases"][name]={"loop_mux":mux,"clean_clock":clock_stat,"lookup":lookup,
        "clean_trace":clean,"native_two_pass":native,"final_clock":final_stat,"final_trace":actual,
        "clean_pixels":bp,"final_pixels":fp,"pixel_hash":bh,"table_bytes":tbl.stat().st_size,
        "exact_clock":True,"topology_match":True,"base_pixels_unchanged":True}
    (out/"report.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
    for p in (base,final,tbl,clock,fc):p.unlink()
