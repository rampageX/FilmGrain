"""Run actual Windows FGS production CPU route against verified fixtures."""
import argparse
import hashlib
import json
import os
import shutil
import subprocess
from pathlib import Path
from fixtures import probe

def run(a):
    a.root.mkdir(parents=True,exist_ok=False)
    evidence={}
    for name,kind in [("normal.mp4","MP4"),("normal_hevc.mp4","MP4"),("cover_png.mp4","MP4"),("cover_jpg.mp4","MP4"),("normal_vfr.mp4","MP4"),("cover_vfr_png.mp4","MP4"),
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
            frames=probe(a.ffprobe,out,["-select_streams","v:0","-show_frames"])["frames"]
            row["frames"]=len(frames)
            row["tail_pts"]=[x.get("pts") for x in frames[-5:]]
            if "vfr" in name:
                pts=[int(x["pts"]) for x in frames]
                row["vfr_intervals"]=sorted(set(y-x for x,y in zip(pts,pts[1:])))
                row["av_offset"]=float(d["streams"][0]["start_time"])-float(d["streams"][1]["start_time"])
        evidence[name]=row
        print(name,json.dumps(row,ensure_ascii=True),flush=True)
        if name in ("normal.mp4","normal_hevc.mp4","cover_png.mp4","cover_jpg.mp4","normal_vfr.mp4","cover_vfr_png.mp4","resources.mkv"):
            assert status=="0" and out.exists(),log[-5000:]
            assert row["frames"]==(70 if "vfr" in name else 150) and not row["warning"],row
        def packet_signature(path,selector):
            return [(x.get("pts_time"),x.get("dts_time"),x.get("duration_time"),x["data_hash"])
                    for x in probe(a.ffprobe,path,["-select_streams",selector,"-show_packets","-show_data_hash","sha256"])["packets"]]
        if name in ("normal.mp4","normal_vfr.mp4"):
            normal_signatures=[packet_signature(out,x) for x in ("v:0","a:0")]
            normal_options=next(x.split("options: ",1)[1].strip() for x in log.splitlines() if "264 - core" in x)
            normal_video_fields={k:d["streams"][0].get(k) for k in ("profile","pix_fmt","has_b_frames","width","height","time_base","duration","avg_frame_rate","start_time")}
            if "vfr" in name:assert len(row["vfr_intervals"])>1 and abs(row["av_offset"]-0.25)<0.075,row
        if name.startswith("cover_"):
            assert row["streams"][-1]==("video","png" if name.endswith("png.mp4") else "mjpeg",1),row
            assert len([x for x in row["streams"] if x[0]=="video"])==2,row
            assert packet_signature(source,"v:1")[0][-1]==packet_signature(out,"v:1")[0][-1],row
            # The unmodified baseline itself does not produce identical x264 packet bytes
            # across cover/no-cover jobs (frame-threaded ABR). Compare actual options,
            # packet clocks, stream properties and the copied audio bytes instead.
            assert [x[:3] for x in packet_signature(out,"v:0")]==[x[:3] for x in normal_signatures[0]],"Video clocks changed"
            assert packet_signature(out,"a:0")==normal_signatures[1],"Audio clocks or content changed"
            assert next(x.split("options: ",1)[1].strip() for x in log.splitlines() if "264 - core" in x)==normal_options,"Encoder options changed"
            assert {k:d["streams"][0].get(k) for k in normal_video_fields}==normal_video_fields,"Video properties changed"
            assert row["chapters"]==[("0.000000","2.000000","One"),("2.000000","5.000000","Two")],row
        if name=="resources.mkv":
            assert [s[0] for s in row["streams"]]==["video","audio","subtitle","attachment"],row
            orig=probe(a.ffprobe,source,["-show_streams","-show_data_hash","sha256"])
            assert orig["streams"][-1]["extradata_hash"]==d["streams"][-1]["extradata_hash"],row
            assert packet_signature(source,"s:0") == packet_signature(out,"s:0"),"Subtitle content or timestamp changed"
            assert row["chapters"]==[("0.000000","2.000000","One"),("2.000000","5.000000","Two")],row
        if name.startswith("bad_nal"):
            assert row["nal_diagnostic"] and row["warning"] and status=="0" and out.exists(),row
        else:
            assert not row["warning"],row
    def extra_case(label,name,flags,keep=False,queue=False):
        case=a.root/(label+" & ( ) ^ % ! 中文")
        case.mkdir()
        srcdir=case/"first" if queue else case
        if queue:srcdir.mkdir()
        source=srcdir/name;shutil.copyfile(a.fixtures/name,source)
        before=hashlib.sha256(source.read_bytes()).hexdigest()
        env=dict(os.environ,FGS_KEEP_FAILED_OUTPUTS="1" if keep else "0")
        if queue:
            other=case/"last";other.mkdir();second=other/"normal.mp4";shutil.copyfile(a.fixtures/"normal.mp4",second)
            flags=["-QueueInput",str(second.resolve())]
        p=subprocess.run(["powershell.exe","-NoProfile","-ExecutionPolicy","Bypass","-File",
            str(Path(__file__).with_name("Run_MediaCompatibility.ps1")),"-Exe",str(a.exe),"-Root",str(case.resolve()),
            "-InputFile",str(source.resolve()),"-Ffmpeg",str(a.ffmpeg),"-Container","MP4",*flags],
            capture_output=True,timeout=250,env=env)
        log=p.stdout.decode("utf-8",errors="replace")+"\n"+p.stderr.decode("utf-8",errors="replace")
        (case/"production.log").write_text(log,encoding="utf-8")
        assert p.returncode==0 and hashlib.sha256(source.read_bytes()).hexdigest()==before,log[-5000:]
        if queue:
            assert [x for x in log.splitlines() if x.startswith("ITEM=WARNING=")]==["ITEM=WARNING=True","ITEM=WARNING=False"],log[-5000:]
            assert "QUEUE=WARNING=True" in log and "QUEUE=0|False|" in log,log[-5000:]
            assert [Path(x[7:]).exists() for x in log.splitlines() if x.startswith("OUTPUT=")]==[True,True]
        else:
            result=next(x[7:] for x in log.splitlines() if x.startswith("RESULT="))
            assert result.split("|",2)[0]!="0" and "WARNING=False" in log,log[-5000:]
            assert not Path(next(x[7:] for x in log.splitlines() if x.startswith("OUTPUT="))).exists()
            staging=Path(next(x[8:] for x in log.splitlines() if x.startswith("STAGING=")))
            assert staging.exists()==keep,(staging,keep,log[-2000:])
        print("PASS",label,flush=True)
    extra_case("strict_nal","bad_nal_h264.mp4",["-Strict"])
    extra_case("validation_cleanup","normal.mp4",["-RejectValidation"])
    extra_case("validation_retention","normal.mp4",["-RejectValidation"],keep=True)
    extra_case("queue_warning_then_clean","bad_nal_h264.mp4",[],queue=True)
    (a.root/"baseline.json").write_text(json.dumps(evidence,indent=2,ensure_ascii=False),encoding="utf-8")
    print("PASS scoped cover and NAL warning candidate")
if __name__=="__main__":
    p=argparse.ArgumentParser()
    for n in ("exe","ffmpeg","ffprobe","fixtures","root"):p.add_argument("--"+n,required=True,type=Path)
    run(p.parse_args())
