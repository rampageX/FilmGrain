"""Research-only guard A/B; never changes production FFmpeg commands or claims NVENC proof."""
import argparse
import json
import subprocess
from pathlib import Path

def main():
    p=argparse.ArgumentParser()
    for key in ("ffmpeg","ffprobe","fixtures","root"):
        p.add_argument("--"+key,required=True)
    a=p.parse_args()
    root=Path(a.root);root.mkdir(parents=True,exist_ok=True)
    records={}
    expr={
        "baseline":"",
        "rescale":",settb=expr=1/30,setpts='if(isnan(PTS),PTS,if(isnan(PREV_OUTPTS),PTS,max(PTS,PREV_OUTPTS+1)))'",
        # Research alternative: no rescale or explicit encoder time base. It
        # cannot guarantee repair of distinct source PTS collapsing on encode.
        "native_guard":",setpts='if(isnan(PTS),PTS,if(isnan(PREV_OUTPTS),PTS,if(lte(PTS,PREV_OUTPTS),PREV_OUTPTS+ceil(1/(30*TB)),PTS)))'",
    }
    for fixture,delay in (("normal.mp4","0"),("normal_vfr.mp4","0.25"),("bad_clock.mkv","0")):
        cases={}
        for variant,tail in expr.items():
            output=root/(Path(fixture).stem+"_"+variant+Path(fixture).suffix)
            args=[a.ffmpeg,"-v","error","-n","-copyts","-itsoffset","0","-i",str(Path(a.fixtures)/fixture),
                  "-filter_complex","[0:v:0]format=yuv420p,setpts=PTS-STARTPTS+"+delay+"/TB"+tail+"[vout]",
                  "-map","[vout]","-map","0:a?","-c:v","libx264","-bf","3","-fps_mode:v","passthrough"]
            if variant=="rescale":args+=["-enc_time_base:v","1/30"]
            args+=["-c:a","copy",str(output)]
            proc=subprocess.run(args,capture_output=True,text=True,encoding="utf-8",errors="replace")
            case={"exit":proc.returncode,"stderr":proc.stderr,"args":args}
            if proc.returncode==0:
                probe=subprocess.run([a.ffprobe,"-v","error","-select_streams","v:0","-show_frames","-show_entries","frame=pts_time","-of","json",str(output)],capture_output=True,check=True)
                pts=[x.get("pts_time") for x in json.loads(probe.stdout)["frames"]]
                case.update(frames=len(pts),pts=pts,strictly_increasing=all(x is not None and y is not None and float(y)>float(x) for x,y in zip(pts,pts[1:])))
            cases[variant]=case
        for variant in ("rescale","native_guard"):
            cases[variant]["same_as_baseline"]=cases[variant].get("pts")==cases["baseline"].get("pts") and cases[variant]["exit"]==cases["baseline"]["exit"]==0
        records[fixture]=cases
    (root/"clock_guard_study.json").write_text(json.dumps(records,indent=2),encoding="utf-8")
    print("CLOCK_GUARD_RESEARCH_ONLY: measured CPU CLI output, not a production or NVENC acceptance")
if __name__=="__main__":main()
