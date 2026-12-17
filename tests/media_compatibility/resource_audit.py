"""Compare production resource handling against the frozen master; observations are not acceptance of missing tracks."""
import argparse, hashlib, json, shutil, subprocess
from pathlib import Path
from fixtures import probe

def signature(tool,p,select):
    return [(x.get("pts_time"),x.get("dts_time"),x.get("duration_time"),x.get("data_hash"))
            for x in probe(tool,p,["-select_streams",select,"-show_packets","-show_data_hash","sha256"]).get("packets",[])]
def chapters(d):
    return [(x["start_time"],x["end_time"],x.get("tags",{}).get("title")) for x in d.get("chapters",[])]
def data_tracks(d):
    return [(x.get("codec_name"),x.get("codec_tag_string")) for x in d["streams"] if x["codec_type"]=="data"]
def audit(a,exe,side,name):
    case=a.root/side/(Path(name).stem+" & ( ) ^ % ! 中文")
    case.mkdir(parents=True)
    source=case/name;shutil.copyfile(a.fixtures/name,source)
    sha=hashlib.sha256(source.read_bytes()).hexdigest()
    cmd=["powershell.exe","-NoProfile","-ExecutionPolicy","Bypass","-File",str(Path(__file__).with_name("Run_MediaCompatibility.ps1")),
         "-Exe",str(exe),"-Root",str(case.resolve()),"-InputFile",str(source.resolve()),"-Ffmpeg",str(a.ffmpeg),"-Container","MKV" if name.endswith(".mkv") else "MP4"]
    p=subprocess.run(cmd,capture_output=True,timeout=210)
    log=p.stdout.decode("utf-8",errors="replace")+"\n"+p.stderr.decode("utf-8",errors="replace")
    (case/"production.log").write_text(log,encoding="utf-8")
    assert hashlib.sha256(source.read_bytes()).hexdigest()==sha,"Source modified"
    assert p.returncode==0,log[-3000:]
    out=Path(next(x[7:] for x in log.splitlines() if x.startswith("OUTPUT=")))
    result=next(x[7:] for x in log.splitlines() if x.startswith("RESULT="))
    assert result.startswith("0|False|") and out.is_file(),log[-4000:]
    src=probe(a.ffprobe,source,["-show_streams","-show_chapters","-show_data_hash","sha256"])
    dst=probe(a.ffprobe,out,["-show_streams","-show_chapters","-show_data_hash","sha256"])
    (case/"source.json").write_text(json.dumps(src,indent=2),encoding="utf-8")
    (case/"output.json").write_text(json.dumps(dst,indent=2),encoding="utf-8")
    frames=len(probe(a.ffprobe,out,["-select_streams","v:0","-show_frames"])["frames"])
    assert frames==150,(name,frames)
    assert signature(a.ffprobe,source,"a:0")==signature(a.ffprobe,out,"a:0"),"Audio packet bytes or clock differ"
    row={"frames":frames,"source_data":data_tracks(src),"output_data":data_tracks(dst),
         "source_chapters":chapters(src),"output_chapters":chapters(dst)}
    if name=="font_resources.mkv":
        old=next(x for x in src["streams"] if x["codec_type"]=="attachment")
        new=next(x for x in dst["streams"] if x["codec_type"]=="attachment")
        assert old["codec_name"]==new["codec_name"]=="ttf"
        assert old["extradata_hash"]==new["extradata_hash"]
        assert old["tags"]["filename"]==new["tags"]["filename"]=="FGSTestFont.ttf"
        assert signature(a.ffprobe,source,"s:0")==signature(a.ffprobe,out,"s:0")
        assert chapters(src)==chapters(dst)
        row["font_sha256"]=new["extradata_hash"]
    if name=="long_chapters.mp4":
        row["chapters_preserved"]=chapters(src)==chapters(dst)
    if name=="unknown_data.mp4":
        row["unknown_tracks_preserved"]=data_tracks(src)==data_tracks(dst)
    print(side,name,json.dumps(row,ensure_ascii=True),flush=True)
    return row
if __name__=="__main__":
    p=argparse.ArgumentParser()
    for key in ("base","candidate","ffmpeg","ffprobe","fixtures","root"):p.add_argument("--"+key,required=True,type=Path)
    a=p.parse_args()
    results={}
    for name in ("long_chapters.mp4","font_resources.mkv","rtp_hint.mp4","unknown_data.mp4"):
        base=audit(a,a.base,"master",name);candidate=audit(a,a.candidate,"candidate",name)
        assert base==candidate,"Resource behavior changed unexpectedly"
        results[name]={"master":base,"candidate":candidate}
    (a.root/"resources.json").write_text(json.dumps(results,indent=2),encoding="utf-8")
    print("PASS paired resource audit; existing missing tracks are NOT preservation PASS",flush=True)
