"""Real FGS production encoding. Explicitly distinct from GPU/visual acceptance."""
import argparse
from fractions import Fraction
from pathlib import Path
import hashlib
import json
import subprocess
import shutil
import re
import os

REPO = Path(__file__).resolve().parents[2]


def run(args, timeout=120):
    p = subprocess.run([str(x) for x in args], capture_output=True, timeout=timeout)
    assert p.returncode == 0, p.stderr.decode("utf-8", errors="replace")
    return p.stdout


def probe(ffprobe, path, *args):
    return json.loads(run([ffprobe, "-v", "error", *args, "-of", "json", path]))


def make_fixture(ffmpeg, path, vfr=False, hdr=None, rate="24000/1001", duration="1", tail=False):
    args = [ffmpeg, "-hide_banner", "-v", "error", "-y", "-itsoffset", "0.2",
            "-f", "lavfi", "-i", f"testsrc2=size=128x96:rate={rate}:duration={duration}",
            "-f", "lavfi", "-i", f"sine=frequency=440:sample_rate=48000:duration={float(duration)+.4}",
            "-map", "0:v", "-map", "1:a"]
    if tail:
        # An otherwise-CFR clock with a gap in the last three display frames.
        n = round(float(duration)*float(Fraction(rate)))-3
        args += ["-vf", f"setpts=PTS+if(gte(N\\,{n})\\,1\\,0)"]
    elif vfr:
        # Multiple frame durations, not just an altered average frame rate.
        args += ["-vf", "setpts=PTS+floor(N/4)+floor(N/7)"]
    if hdr:
        depth, transfer, color_range = hdr
        range_param = "full" if color_range == "pc" else "limited"
        params = f"log-level=error:pools=1:frame-threads=1:colorprim=bt2020:transfer={transfer}:colormatrix=bt2020nc:range={range_param}"
        args += ["-c:v", "libx265", "-preset", "ultrafast", "-x265-params", params, "-pix_fmt", f"yuv420p{depth}le", "-color_range", color_range,
                 "-colorspace", "bt2020nc", "-color_trc", transfer, "-color_primaries", "bt2020"]
    else:
        args += ["-c:v", "libx264", "-pix_fmt", "yuv420p", "-color_range", "tv",
                 "-colorspace", "bt709", "-color_trc", "bt709", "-color_primaries", "bt709"]
    args += ["-fps_mode", "passthrough", "-c:a", "aac", path]
    run(args)


def packets(ffprobe, path):
    return probe(ffprobe, path, "-select_streams", "a:0", "-show_packets", "-show_data_hash", "sha256")["packets"]


def check(ffprobe, src, out, rate_multiplier, scheduled=False, log=""):
    def video(p):
        return probe(ffprobe, p, "-select_streams", "v:0", "-show_frames", "-show_streams")
    original, result = video(src), video(out)
    before_frames = original["frames"]
    frames = result["frames"]
    num = int(re.search(r"target_num=(\d+)", log)[1])
    den = int(re.search(r"target_den=(\d+)", log)[1])
    expected_rate = Fraction(num, den)
    actual_scheduled = "[MVUtensils timeline] mode=PTS-scheduled" in log
    if scheduled:
        assert actual_scheduled, log[-8000:]
    if actual_scheduled:
        # Compare source display span plus the final sample duration, not
        # len(source)*mult (which is wrong for a variable time base).
        tb = Fraction(original["streams"][0]["time_base"])
        last = before_frames[-1]
        dur = int(last.get("duration", last.get("pkt_duration", 0)) or 0)
        assert dur > 0, last
        ticks = int(last["best_effort_timestamp"])-int(before_frames[0]["best_effort_timestamp"])+dur
        expected_count = ticks*tb*expected_rate
        nearest_count = (2*expected_count.numerator+expected_count.denominator)//(2*expected_count.denominator)
        assert abs(len(frames)-nearest_count) <= 1, (len(frames), nearest_count, expected_count)
    else:
        assert len(frames) == len(before_frames)*rate_multiplier, (len(before_frames),len(frames))
    rate = Fraction(result["streams"][0]["avg_frame_rate"])
    assert abs(float(rate-expected_rate)) < .1, (rate,expected_rate)
    pts = [float(f["best_effort_timestamp_time"]) for f in frames]
    assert all(y > x for x,y in zip(pts,pts[1:])), pts
    assert max(abs(p-pts[0]-i/float(expected_rate)) for i,p in enumerate(pts)) <= .003, pts
    before, after = packets(ffprobe, src), packets(ffprobe, out)
    assert [p["data_hash"] for p in before] == [p["data_hash"] for p in after], "Copied audio bytes differ"
    source_delay = float(original["frames"][0]["best_effort_timestamp_time"]) - float(before[0]["pts_time"])
    actual_delay = pts[0] - float(after[0]["pts_time"])
    assert abs(actual_delay-source_delay) < .01, (source_delay,actual_delay)
    if original["streams"][0].get("color_primaries")=="bt2020":
        for prop in ("color_range","color_space","color_transfer","color_primaries"):
            assert result["streams"][0].get(prop)==original["streams"][0].get(prop),(prop, original["streams"][0],result["streams"][0])
        assert result["streams"][0]["pix_fmt"]=="yuv420p10le"
    return {"frames":len(frames),"rate":str(rate),"av_delay":actual_delay}


def main():
    p=argparse.ArgumentParser()
    p.add_argument("--ffmpeg", type=Path, required=True)
    p.add_argument("--root", type=Path, required=True)
    p.add_argument("--special", type=Path, required=True)
    p.add_argument("--grav1synth", type=Path)
    a=p.parse_args()
    a.root.mkdir(parents=True, exist_ok=True)
    ffprobe=a.ffmpeg.with_name("ffprobe.exe")
    cfr=a.root/"cfr.mkv";vfr=a.root/"vfr.mkv"
    make_fixture(a.ffmpeg,cfr)
    make_fixture(a.ffmpeg,vfr,True)
    tail=a.root/"tail50.mp4"
    make_fixture(a.ffmpeg,tail,rate="50",duration="1.08",tail=True)
    # Exact 30.080 s, 1504-frame 50 fps HLG source and the same stream-copy
    # command used by FGS preview. Depending on muxer/B-frame boundaries the
    # last preview timestamp may no longer be on the source CFR grid.
    hlg50=a.root/"hlg50-full.mp4"
    cut50=a.root/"hlg50-30s.mp4"
    make_fixture(a.ffmpeg,hlg50,rate="50",duration="30.08",hdr=(10,"arib-std-b67","tv"))
    run([a.ffmpeg,"-hide_banner","-v","error","-noaccurate_seek","-ss","0","-i",hlg50,
         "-t","30","-map","0","-map","-0:d?","-c","copy","-avoid_negative_ts","make_zero",cut50])
    # 23.976 fps concert-style source with a discontinuity at frame ~1450,
    # covering the opposite symptom: truncated preview works, whole clip
    # previously raised an error as it reached the final source frames.
    tail24=a.root/"concert-tail.mkv"
    cut24=a.root/"concert-tail-60s.mkv"
    make_fixture(a.ffmpeg,tail24,rate="24000/1001",duration="60.61",tail=True)
    run([a.ffmpeg,"-hide_banner","-v","error","-noaccurate_seek","-ss","0","-i",tail24,
         "-t","60","-map","0","-map","-0:d?","-c","copy","-avoid_negative_ts","make_zero",cut24])
    pv=a.root/"vfr-pq10.mkv"
    make_fixture(a.ffmpeg,pv,vfr=True,hdr=(10,"smpte2084","tv"))
    pq=a.root/"pq10.mkv";hlg=a.root/"hlg12.mkv"
    make_fixture(a.ffmpeg,pq,hdr=(10,"smpte2084","tv"))
    make_fixture(a.ffmpeg,hlg,hdr=(12,"arib-std-b67","pc"))
    for path,depth,transfer,ran in ((pq,10,"smpte2084","tv"),(hlg,12,"arib-std-b67","pc")):
        source_tags=probe(ffprobe,path,"-select_streams","v:0","-show_streams")["streams"][0]
        expected=dict(pix_fmt=f"yuv420p{depth}le",color_range=ran,color_transfer=transfer,color_space="bt2020nc",color_primaries="bt2020")
        assert all(source_tags.get(key)==value for key,value in expected.items()),(path,source_tags)
    cases = (
            ("interpolate",{},2,cfr,"X264"),
            ("flowinter",{"method":"flowinter"},2,cfr,"X264"),
            ("diagnostic",{"diagnostic":"occlusion"},1,cfr,"X264"),
            ("restore",{"interpolate":"false","denoise_radius":"1","stabilize":"vectors","blur":"30","refine":"true"},1,cfr,"X264"),
            ("x265_pq10",{},2,pq,"X265"),
            ("x265_hlg12",{},2,hlg,"X265"),
            ("svt_sdr",{},2,cfr,"SVT"),
            ("nvenc_hevc_plan",{},-1,cfr,"HEVC"),
            ("nvenc_av1_plan",{},-1,cfr,"AV1"),
            ("nvenc_h264_plan",{"interpolate":"false","denoise_radius":"1"},-1,cfr,"H264"),
            ("vfr_flowfps",{},2,vfr,"X264"),
            ("vfr_flowinter",{"method":"flowinter"},2,vfr,"X264"),
            ("vfr_restore",{"interpolate":"false","denoise_radius":"1","stabilize":"vectors","blur":"30"},1,vfr,"X264"),
            ("vfr_pq",{},2,pv,"X265"),
            ("vfr_svt",{},2,vfr,"SVT"),
            ("tail50",{},2,tail,"X264"),
            ("hlg50_full",{},2,hlg50,"X265"),
            ("hlg50_preview",{},2,cut50,"X265"),
            ("tail24_full",{},2,tail24,"X264"),
            ("tail24_preview",{},2,cut24,"X264"))
    if a.grav1synth:
        hlgshort=a.root/"hlg50-grain.mp4"
        make_fixture(a.ffmpeg,hlgshort,rate="50",duration="1.08",hdr=(10,"arib-std-b67","tv"))
        # Use actual HDR HLG/PQ, not just a mock preparation or SDR.
        # Both an ordinary 50fps stream and irregular PTS go through each
        # external metadata-grain option with the real stock writer.
        cases += tuple((f"meta_{kind}_{grain}",{},2,source,"SVT")
                       for kind,source in (("hlg",hlgshort),("vfr",pv))
                       for grain in ("PRESET","TABLE","ISO"))
    for exe in ("FilmGrain_Studio.exe","FilmGrain_Studio_Compact.exe"):
        for label,options,mult,source,mode in cases:
            # Runtime junctions live in a dedicated case directory, never in the source repo.
            case=a.root/(exe+" "+label+" & ( ) ^ % ! 中文")
            case.mkdir()
            src=case/source.name;shutil.copyfile(source,src)
            sha=hashlib.sha256(src.read_bytes()).hexdigest()
            opt=case/"options.json";opt.write_text(json.dumps(options),encoding="utf-8")
            cmd=["powershell.exe","-NoProfile","-ExecutionPolicy","Bypass","-File",str(Path(__file__).with_name("Run_MvuProduction.ps1")),
                 "-Exe",str(REPO/exe),"-Root",str(case),"-InputFile",str(src),"-Ffmpeg",str(a.ffmpeg),"-Mode",mode,"-OptionsFile",str(opt)]
            if mult==0:cmd+=["-Reject"]
            if mult<0:cmd+=["-PlanOnly"]
            if mode=="SVT":cmd+=["-SpecialFfmpeg",str(a.special)]
            env=None
            grain_mode=None
            if label.startswith("meta_"):
                grain_mode=label.rsplit("_",1)[1]
                cmd+=["-GrainMode",grain_mode]
                if grain_mode=="TABLE":
                    table=case/"existing & ( ) ^ % ! 中文.tbl"
                    shutil.copyfile(REPO/"_AV1_Grain_Tables/1080p/1080p_ultra_high_grain_16mm_iso2000_size8.txt",table)
                    cmd+=["-GrainTable",str(table)]
                # Deliberately start with an empty unrelated user profile.
                # Production must retain the configured private VS APPDATA.
                empty_profile=case/"UnconfiguredProfile"
                empty_profile.mkdir()
                env=dict(os.environ,APPDATA=str(empty_profile),FGS_TEST_GRAV1SYNTH=str(a.grav1synth))
            result=subprocess.run(cmd,capture_output=True,timeout=250,env=env)
            log=result.stdout.decode("utf-8",errors="replace")+"\n"+result.stderr.decode("utf-8",errors="replace")
            (case/"production.log").write_text(log,encoding="utf-8")
            for junction in ("_OpenSVPFlow","_MVUtensils"):
                if (case/junction).exists():
                    (case/junction).rmdir()
            assert result.returncode==0, log[-7000:]
            assert hashlib.sha256(src.read_bytes()).hexdigest()==sha
            output=Path(next(line[7:] for line in log.splitlines() if line.startswith("OUTPUT=")))
            if mult<0:
                assert not output.exists() and "PLAN_ONLY_PASS="+mode in log,log[-5000:]
                print("PASS",exe,label,"planning only; NVIDIA not executed",flush=True)
            elif mult:
                assert output.is_file() and "_MVUtensils" in output.name
                if label=="diagnostic":assert "_Diag_occlusion" in output.name,output.name
                evidence=check(ffprobe,src,output,mult,scheduled=label.startswith(("vfr_","meta_vfr_")) or label in ("tail50","tail24_full"),log=log)
                if grain_mode:
                    assert "PRIVATE_APPDATA_PRESERVED=" in log,log[-5000:]
                    inspected=case/"actual-grain.tbl"
                    run([a.grav1synth,"inspect",output,"-o",inspected,"-y"])
                    active=sum(line.split()[3]=="1" for line in inspected.read_text(encoding="utf-8").splitlines() if line.startswith("E "))
                    assert active>0,("no active AV1 film grain",label)
                    evidence["active_grain_events"]=active
                print("PASS",exe,label,evidence,flush=True)
            else:
                assert not output.exists() and "missing valid presentation timestamps" in log, log[-5000:]
                print("PASS",exe,label,flush=True)


if __name__=="__main__":
    main()
