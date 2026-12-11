"""Local validation of the exact native packet bridge (no NVDEC hardware claim)."""
from pathlib import Path
import subprocess as sp, tempfile, json
home=Path(__file__).resolve().parent
def run(*args):
    return sp.check_output([str(x) for x in args],stderr=sp.PIPE)
def hashes(path,fmt=None):
    args=["ffmpeg","-v","error"]
    if fmt:args+=["-f",fmt]
    data=run(*args,"-i",path,"-map","0:v:0","-f","framemd5","-")
    return [l.rsplit(b",",1)[1].strip() for l in data.splitlines() if not l.startswith(b"#")]
def check(tmp,codec,pix,ident,fmt,params):
    src=tmp/(codec+".mkv");pipe=tmp/"pipe.mkv";raw=tmp/"stream.raw";pts=tmp/"pts.txt"
    rate="24000/1001"
    run("ffmpeg","-v","error","-y","-f","lavfi","-i","testsrc2=size=160x90:rate="+rate,"-frames:v","67","-pix_fmt",pix,"-c:v",codec,*params,src)
    # Pipe output specifically, so unknown Segment / streaming Cluster behavior
    # matches the Windows production command.
    data=run("ffmpeg","-v","error","-i",src,"-map","0:v:0","-an","-sn","-dn","-c:v","copy","-avoid_negative_ts","disabled","-f","matroska","-live","1","-cluster_time_limit","100","-write_crc32","0","pipe:1")
    pipe.write_bytes(data)
    run(tmp/"mkv_packets_test",ident,pipe,raw,pts)
    pks=json.loads(run("ffprobe","-v","error","-select_streams","v:0","-show_packets","-show_entries","packet=pts_time","-of","json",pipe))["packets"]
    actual=[int(x.split()[0]) for x in pts.read_text().splitlines()]
    expected=[round(float(x["pts_time"])*10000000) for x in pks]
    assert actual==expected,(actual[:10],expected[:10])
    a,b=hashes(src),hashes(raw,fmt)
    assert a==b,(len(a),len(b),next((i for i,(x,y) in enumerate(zip(a,b)) if x!=y),None))
    print(f"PASS {codec}/{pix}: {len(actual)} compressed packets, exact 10MHz timestamps, {len(a)} matching decoded frames")
with tempfile.TemporaryDirectory() as d:
    tmp=Path(d)
    run("g++","-std=c++17","-O2","-Wall","-Wextra","-Werror",home/"mkv_packets_test.cpp","-o",tmp/"mkv_packets_test")
    checks=[
        ("libx264","yuv420p","4","h264",["-preset","ultrafast","-bf","2","-g","30"]),
        ("libx265","yuv420p10le","8","hevc",["-preset","ultrafast","-x265-params","log-level=error:pools=1:frame-threads=1:bframes=2:keyint=30"]),
        ("libaom-av1","yuv420p10le","11","obu",["-cpu-used","8","-threads","2","-g","30","-lag-in-frames","16"]),
    ]
    for c,p,i,f,args in checks:check(tmp,c,p,i,f,args)
