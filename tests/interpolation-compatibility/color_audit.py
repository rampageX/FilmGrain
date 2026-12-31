"""Run actual host-produced FFmpeg decoder arguments; verify pixel and PTS changes."""
import argparse
from pathlib import Path
import re
import subprocess

p = argparse.ArgumentParser()
p.add_argument("--ffmpeg",required=True)
p.add_argument("--root",type=Path,required=True)
a = p.parse_args()
a.root.mkdir(parents=True,exist_ok=True)

def ff(*args):
    p = subprocess.run([a.ffmpeg,*map(str,args)],capture_output=True,timeout=60)
    assert p.returncode == 0, p.stderr.decode(errors="replace")
    return p.stdout,p.stderr.decode(errors="replace")

for file in sorted(a.root.glob("*-color-args.txt")):
    name = file.name.removesuffix("-color-args.txt").rsplit("-",1)[-1]
    args = file.read_text(encoding="utf-8-sig").splitlines()
    src = Path(args[args.index("-i")+1])
    # Legal special-character file paths come directly from the compiled host.
    matrix,prim,trc,range_ = {
        "pal":("bt470bg","bt470bg","bt470bg","tv"),
        "ntsc":("smpte170m","smpte170m","smpte170m","tv"),
        "full":("smpte170m","smpte170m","smpte170m","pc"),
        "partial":("bt470bg","bt709","bt709","tv"),
    }[name]
    ff("-v","error","-y","-f","lavfi","-i","testsrc2=s=160x96:r=25:d=0.32",
       "-vf","select='not(eq(n,2))',setpts=PTS+3/TB",
       "-fps_mode:v","passthrough","-c:v","ffv1","-pix_fmt","yuv420p",
       "-colorspace",matrix,"-color_primaries",prim,"-color_trc",trc,"-color_range",range_,src)
    out,log=ff(*args)
    raw,original_log=ff("-hide_banner","-v","info","-copyts","-i",src,
       "-map","0:v:0","-vf","showinfo=checksum=0","-fps_mode:v","passthrough",
       "-pix_fmt","yuv420p","-f","rawvideo","-")
    stamps=lambda s: re.findall(r"\bn:\s*\d+\s+pts:\s*(-?\d+)\s+pts_time:([^\s]+)",s)
    assert stamps(log)==stamps(original_log) and len(stamps(log))==7, (log,original_log)
    assert "color_range:tv color_space:bt709 color_primaries:bt709 color_trc:bt709" in log
    header,_,tail=out.partition(b"\n")
    assert header.startswith(b"YUV4MPEG2") and b"C420" in header
    size=160*96*3//2
    frames=[]
    while tail:
        tag,sep,tail=tail.partition(b"\n")
        assert sep and tag.startswith(b"FRAME") and len(tail)>=size
        frames.append(tail[:size]);tail=tail[size:]
    converted=b"".join(frames)
    assert len(converted)==len(raw) and converted!=raw, "pixels unchanged (relabel)"
    # Independent direct reference conversion: no host argument list, no timing relay.
    reference,_=ff("-v","error","-i",src,"-map","0:v:0","-vf",
        f"zscale=matrixin={matrix}:primariesin={prim}:transferin={trc}:rangein={'full' if range_=='pc' else 'limited'}:matrix=bt709:primaries=bt709:transfer=bt709:range=limited,format=yuv420p",
        "-fps_mode:v","passthrough","-pix_fmt","yuv420p","-f","rawvideo","-")
    assert converted==reference, name
    print("PASS",file.name,name,"actual pixels, exact PTS, BT.709 TV tags")
assert len(list(a.root.glob("*-color-args.txt")))==8
