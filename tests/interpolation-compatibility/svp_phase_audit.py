"""Exercise the bundled native OpenSVPFlow CPU10 renderer on real file PTS."""
import argparse
import ast
from bisect import bisect_right
from dataclasses import dataclass
from fractions import Fraction
from pathlib import Path
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[2]
SCRIPT = ROOT / "_OpenSVPFlow/FilmGrain_OpenSVPFlow.vpy"
PLUGINS = SCRIPT.parent / "Plugins"


def test_clock():
    nodes = [n for n in ast.parse(SCRIPT.read_text(encoding="utf-8")).body
             if isinstance(n, ast.ClassDef) and n.name == "SourceClock"]
    assert len(nodes) == 1
    exec(compile(ast.Module(body=nodes, type_ignores=[]), str(SCRIPT), "exec"), globals())
    tb = Fraction(1, 1000)
    clock = SourceClock.from_pts([-43, -3, 77, 117], tb, Fraction(25))
    assert not clock.regular and clock.ticks == (0, 40, 120, 160)
    assert [clock.sample(n, Fraction(50), True) for n in range(10)] == [
        (0,0),(0,128),(1,0),(1,64),(1,128),(1,192),(2,0),(2,128),(3,0),(3,0)]
    assert SourceClock.from_pts([700, 740, 780], tb, Fraction(25)).regular
    reorder = SourceClock.from_pts([100, 180, 140, 180], tb, Fraction(25))
    assert reorder.order == (0,2,3) and reorder.ticks == (0,40,80)
    print("PASS OpenSVPFlow signed clock, irregular native phases, CFR, duplicate ordering")


def run(cmd):
    p = subprocess.run([str(x) for x in cmd], capture_output=True, timeout=120)
    assert p.returncode == 0, p.stderr.decode("utf-8", errors="replace")
    return p.stdout, p.stderr.decode("utf-8", errors="replace")


def y4m(data, rate):
    header, _, tail = data.partition(b"\n")
    assert b"W160" in header and b"H96" in header and rate in header.split(), header
    assert b"C420p10" in header, header
    size = 160*96*3
    frames = []
    while tail:
        tag, sep, tail = tail.partition(b"\n")
        assert sep and tag.startswith(b"FRAME") and len(tail) >= size
        frames.append(tail[:size])
        tail = tail[size:]
    return frames


def native_audit(ffmpeg, vspipe):
    with tempfile.TemporaryDirectory(prefix="FGS SVP & ( ) ^ % ! normalized ") as tmp:
        for irregular in (False, True):
            path = Path(tmp) / ("irregular.mkv" if irregular else "regular.mkv")
            graph = "select='not(eq(mod(n,5),2))'," if irregular else ""
            graph += "setpts=PTS+5/TB,format=yuv420p10le"
            run([ffmpeg,"-hide_banner","-v","error","-y","-f","lavfi","-i",
                 "testsrc2=s=160x96:r=25:d=0.48","-vf",graph,
                 "-fps_mode:v","passthrough","-c:v","ffv1","-pix_fmt","yuv420p10le",
                 "-colorspace","bt2020nc","-color_primaries","bt2020","-color_trc","smpte2084",path])
            original, _ = run([ffmpeg,"-v","error","-i",path,"-map","0:v:0",
                               "-fps_mode:v","passthrough","-pix_fmt","yuv420p10le","-f","rawvideo","-"])
            size = 160*96*3
            src = [original[n:n+size] for n in range(0,len(original),size)]
            args = [vspipe,"--requests","1","-c","y4m"]
            for key,value in dict(input=path,plugin_dir=PLUGINS,target_num=100,target_den=1,
                                  hdr10=1,hdr_backend="CPU10",transient_source=1).items():
                args += ["--arg",f"{key}={value}"]
            result, log = run([*args,SCRIPT,"-"])
            out = y4m(result,b"F100:1")
            print(log, end="")
            assert ("mode=PTS-scheduled" if irregular else "mode=CFR") in log, log
            anchors = [4*n for n in range(12) if not irregular or n%5!=2]
            assert len(anchors) == len(src)
            assert len(out) > anchors[-1], (len(out), anchors)
            assert all(out[i] == f for i,f in zip(anchors,src)), "source frame identity lost"
            assert any(out[i] != out[i-1] and out[i] != out[i+1]
                       for i in range(1,len(out)-1) if i not in anchors), "no synthetic picture"
            print("PASS native CPU10 producer", "VFR" if irregular else "CFR", len(src), len(out))


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("--ffmpeg")
    p.add_argument("--vspipe")
    args = p.parse_args()
    test_clock()
    if args.ffmpeg and args.vspipe:
        native_audit(args.ffmpeg,args.vspipe)
