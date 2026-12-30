"""Real FGS production encoding. Explicitly distinct from GPU/visual acceptance."""
import argparse
from fractions import Fraction
from pathlib import Path
import hashlib
import json
import subprocess
import shutil

REPO = Path(__file__).resolve().parents[2]


def run(args, timeout=120):
    p = subprocess.run([str(x) for x in args], capture_output=True, timeout=timeout)
    assert p.returncode == 0, p.stderr.decode("utf-8", errors="replace")
    return p.stdout


def probe(ffprobe, path, *args):
    return json.loads(run([ffprobe, "-v", "error", *args, "-of", "json", path]))


def make_fixture(ffmpeg, path, vfr=False):
    args = [ffmpeg, "-hide_banner", "-v", "error", "-y", "-itsoffset", "0.2",
            "-f", "lavfi", "-i", "testsrc2=size=128x96:rate=24000/1001:duration=1",
            "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:duration=1.4",
            "-map", "0:v", "-map", "1:a"]
    if vfr:
        args += ["-vf", "setpts=PTS+if(gte(N\\,12)\\,2\\,0)"]
    args += ["-c:v", "libx264", "-pix_fmt", "yuv420p", "-color_range", "tv",
             "-colorspace", "bt709", "-color_trc", "bt709", "-color_primaries", "bt709",
             "-fps_mode", "passthrough", "-c:a", "aac", path]
    run(args)


def packets(ffprobe, path):
    return probe(ffprobe, path, "-select_streams", "a:0", "-show_packets", "-show_data_hash", "sha256")["packets"]


def check(ffprobe, src, out, rate_multiplier):
    def video(p):
        return probe(ffprobe, p, "-select_streams", "v:0", "-show_frames", "-show_streams")
    original, result = video(src), video(out)
    assert len(result["frames"]) == len(original["frames"]) * rate_multiplier, (len(original["frames"]),len(result["frames"]))
    rate = Fraction(result["streams"][0]["avg_frame_rate"])
    assert abs(float(rate)-24000/1001*rate_multiplier) < .1, rate
    frames = result["frames"]
    pts = [float(f["best_effort_timestamp_time"]) for f in frames]
    assert all(y > x for x,y in zip(pts,pts[1:])), pts
    assert max(abs(p-pts[0]-i/(24000/1001*rate_multiplier)) for i,p in enumerate(pts)) <= .003, pts
    before, after = packets(ffprobe, src), packets(ffprobe, out)
    assert [p["data_hash"] for p in before] == [p["data_hash"] for p in after], "Copied audio bytes differ"
    source_delay = float(original["frames"][0]["best_effort_timestamp_time"]) - float(before[0]["pts_time"])
    actual_delay = pts[0] - float(after[0]["pts_time"])
    assert abs(actual_delay-source_delay) < .01, (source_delay,actual_delay)
    return {"frames":len(frames),"rate":str(rate),"av_delay":actual_delay}


def main():
    p=argparse.ArgumentParser()
    p.add_argument("--ffmpeg", type=Path, required=True)
    p.add_argument("--root", type=Path, required=True)
    a=p.parse_args()
    a.root.mkdir(parents=True, exist_ok=True)
    ffprobe=a.ffmpeg.with_name("ffprobe.exe")
    cfr=a.root/"cfr.mkv";vfr=a.root/"vfr.mkv"
    make_fixture(a.ffmpeg,cfr)
    make_fixture(a.ffmpeg,vfr,True)
    for exe in ("FilmGrain_Studio.exe","FilmGrain_Studio_Compact.exe"):
        for label,options,mult,source in (
            ("interpolate",{},2,cfr),
            ("restore",{"interpolate":"false","denoise_radius":"1","stabilize":"vectors","blur":"30","refine":"true"},1,cfr),
            ("reject_vfr",{},0,vfr)):
            # Runtime junctions live in a dedicated case directory, never in the source repo.
            case=a.root/(exe+" "+label+" & ( ) ^ % ! 中文")
            case.mkdir()
            src=case/source.name;shutil.copyfile(source,src)
            sha=hashlib.sha256(src.read_bytes()).hexdigest()
            opt=case/"options.json";opt.write_text(json.dumps(options),encoding="utf-8")
            cmd=["powershell.exe","-NoProfile","-ExecutionPolicy","Bypass","-File",str(Path(__file__).with_name("Run_MvuProduction.ps1")),
                 "-Exe",str(REPO/exe),"-Root",str(case),"-InputFile",str(src),"-Ffmpeg",str(a.ffmpeg),"-Mode","X264","-OptionsFile",str(opt)]
            if mult==0:cmd+=["-Reject"]
            result=subprocess.run(cmd,capture_output=True,timeout=250)
            log=result.stdout.decode("utf-8",errors="replace")+"\n"+result.stderr.decode("utf-8",errors="replace")
            (case/"production.log").write_text(log,encoding="utf-8")
            for junction in ("_OpenSVPFlow","_MVUtensils"):
                if (case/junction).exists():
                    (case/junction).rmdir()
            assert result.returncode==0, log[-7000:]
            assert hashlib.sha256(src.read_bytes()).hexdigest()==sha
            output=Path(next(line[7:] for line in log.splitlines() if line.startswith("OUTPUT=")))
            if mult:
                assert output.is_file() and "_MVUtensils" in output.name
                print("PASS",exe,label,check(ffprobe,src,output,mult),flush=True)
            else:
                assert not output.exists() and "VFR or invalid source PTS" in log, log[-5000:]
                print("PASS",exe,label,flush=True)


if __name__=="__main__":
    main()
