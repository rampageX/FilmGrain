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
    for name,kind in [("normal.mp4","MP4"),("normal_hevc.mp4","MP4"),("cover_png.mp4","MP4"),("cover_jpg.mp4","MP4"),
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
        warnings=[l[8:] for l in log.splitlines() if l.startswith("WARNING=")]
        assert len(warnings)==1,log[-5000:]
        row={"warning":warnings[0]=="True","probe":probe_line[0],"result":results[0],"output_exists":out.exists(),
             "nal_diagnostic":any(x in log.lower() for x in ["invalid nal","error splitting","nal unit","error while decoding"])}
        if out.exists():
            d=probe(a.ffprobe,out,["-show_streams","-show_chapters","-show_data_hash","sha256"])
            (case/"output.probe.json").write_text(json.dumps(d,indent=2),encoding="utf-8")
            row["streams"]=[(s["codec_type"],s.get("codec_name",""),s.get("disposition",{}).get("attached_pic",0)) for s in d["streams"]]
            row["chapters"]=[(c["start_time"],c["end_time"],c.get("tags",{}).get("title")) for c in d.get("chapters",[])]
            row["frames"]=len(probe(a.ffprobe,out,["-select_streams","v:0","-show_frames"])["frames"])
        evidence[name]=row
        print(name,json.dumps(row,ensure_ascii=True),flush=True)
        if name in ("normal.mp4","normal_hevc.mp4","cover_png.mp4","cover_jpg.mp4","resources.mkv"):
            assert status=="0" and out.exists(),log[-5000:]
            assert row["frames"]==150 and not row["warning"],row
        def packet_signature(path,selector):
            return [(x.get("pts_time"),x.get("dts_time"),x.get("duration_time"),x["data_hash"])
                    for x in probe(a.ffprobe,path,["-select_streams",selector,"-show_packets","-show_data_hash","sha256"])["packets"]]
        if name=="normal.mp4":
            normal_signatures=[packet_signature(out,x) for x in ("v:0","a:0")]
        if name.startswith("cover_"):
            assert row["streams"][-1]==("video","png" if name=="cover_png.mp4" else "mjpeg",1),row
            assert len([x for x in row["streams"] if x[0]=="video"])==2,row
            assert packet_signature(source,"v:1")[0][-1]==packet_signature(out,"v:1")[0][-1],row
            assert [packet_signature(out,x) for x in ("v:0","a:0")]==normal_signatures,"Main A/V packet content or timestamp changed"
            assert row["chapters"]==[("0.000000","2.000000","One"),("2.000000","5.000000","Two")],row
        if name=="resources.mkv":
            assert [s[0] for s in row["streams"]]==["video","audio","subtitle","attachment"],row
            orig=probe(a.ffprobe,source,["-show_streams","-show_data_hash","sha256"])
            assert orig["streams"][-1]["extradata_hash"]==d["streams"][-1]["extradata_hash"],row
        if name.startswith("bad_nal"):
            assert row["nal_diagnostic"] and row["warning"] and status=="0" and out.exists(),row
        else:
            assert not row["warning"],row
    (a.root/"baseline.json").write_text(json.dumps(evidence,indent=2,ensure_ascii=False),encoding="utf-8")
    print("PASS scoped cover and NAL warning candidate")
if __name__=="__main__":
    p=argparse.ArgumentParser()
    for n in ("exe","ffmpeg","ffprobe","fixtures","root"):p.add_argument("--"+n,required=True,type=Path)
    run(p.parse_args())
