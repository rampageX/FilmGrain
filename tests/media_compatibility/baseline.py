"""Run actual Windows FGS production CPU route against verified fixtures."""
import argparse
import hashlib
import json
import shutil
import subprocess
from pathlib import Path
from fixtures import probe

def run(a):
    a.root.mkdir(parents=True,exist_ok=False)
    evidence={}
    for name,kind in [("normal.mp4","MP4"),("cover_png.mp4","MP4"),("cover_jpg.mp4","MP4"),
                      ("resources.mkv","MKV"),("bad_clock.mkv","MKV"),("bad_nal_h264.mp4","MP4"),("bad_nal_hevc.mp4","MP4")]:
        case=a.root/(Path(name).stem+" & ( ) ^ % ! 中文")
        case.mkdir()
        source=case/name;shutil.copyfile(a.fixtures/name,source)
        before=hashlib.sha256(source.read_bytes()).hexdigest()
        p=subprocess.run(["powershell.exe","-NoProfile","-ExecutionPolicy","Bypass","-File",
            str(Path(__file__).with_name("Run_MediaCompatibility.ps1")),"-Exe",str(a.exe),"-Root",str(case.resolve()),
            "-InputFile",str(source.resolve()),"-Ffmpeg",str(a.ffmpeg),"-Container",kind],
            capture_output=True,timeout=210)
        log=p.stdout.decode("utf-8",errors="replace")+"\n"+p.stderr.decode("utf-8",errors="replace")
        (case/"production.log").write_text(log,encoding="utf-8")
        assert p.returncode==0,log[-5000:]
        assert before==hashlib.sha256(source.read_bytes()).hexdigest(),"Source changed"
        probe_line=[l for l in log.splitlines() if l.startswith("PROBE=")]
        outputs=[l[7:] for l in log.splitlines() if l.startswith("OUTPUT=")]
        results=[l[7:] for l in log.splitlines() if l.startswith("RESULT=")]
        assert len(outputs)==len(results)==len(probe_line)==1,log[-5000:]
        out=Path(outputs[0]);status=results[0].split("|",2)[0]
        row={"probe":probe_line[0],"result":results[0],"output_exists":out.exists(),
             "nal_diagnostic":any(x in log.lower() for x in ["invalid nal","error splitting","nal unit","error while decoding"])}
        if out.exists():
            d=probe(a.ffprobe,out,["-show_streams","-show_chapters","-show_data_hash","sha256"])
            (case/"output.probe.json").write_text(json.dumps(d,indent=2),encoding="utf-8")
            row["streams"]=[(s["codec_type"],s.get("codec_name",""),s.get("disposition",{}).get("attached_pic",0)) for s in d["streams"]]
            row["chapters"]=[(c["start_time"],c["end_time"],c.get("tags",{}).get("title")) for c in d.get("chapters",[])]
            row["frames"]=len(probe(a.ffprobe,out,["-select_streams","v:0","-show_frames"])["frames"])
        evidence[name]=row
        print(name,json.dumps(row,ensure_ascii=True),flush=True)
        if name in ("normal.mp4","cover_png.mp4","cover_jpg.mp4","resources.mkv"):
            assert status=="0" and out.exists(),log[-5000:]
            assert row["frames"]==150,row
        if name=="resources.mkv":
            assert [s[0] for s in row["streams"]]==["video","audio","subtitle","attachment"],row
            orig=probe(a.ffprobe,source,["-show_streams","-show_data_hash","sha256"])
            assert orig["streams"][-1]["extradata_hash"]==d["streams"][-1]["extradata_hash"],row
        if name.startswith("bad_nal"):
            assert row["nal_diagnostic"],"Production log failed to report verified NAL damage"
    (a.root/"baseline.json").write_text(json.dumps(evidence,indent=2,ensure_ascii=False),encoding="utf-8")
    print("PASS baseline observation (not candidate acceptance)")
if __name__=="__main__":
    p=argparse.ArgumentParser()
    for n in ("exe","ffmpeg","ffprobe","fixtures","root"):p.add_argument("--"+n,required=True,type=Path)
    run(p.parse_args())
