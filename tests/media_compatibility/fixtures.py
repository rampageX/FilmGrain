"""Create reproducible short media inputs; verify actual demuxed defects."""
import argparse
import hashlib
import json
import struct
import subprocess
from pathlib import Path

def run(args, log=None, check=True):
    p = subprocess.run([str(x) for x in args], capture_output=True, timeout=120)
    if log is not None:
        with log.open("ab") as f:
            f.write((repr([str(x) for x in args]) + "\nexit=" + str(p.returncode) + "\n").encode())
            f.write(p.stderr + b"\n")
    if check and p.returncode:
        raise RuntimeError(p.stderr.decode(errors="replace"))
    return p

def probe(tool, path, extra=()):
    return json.loads(run([tool, "-v", "error", *extra, "-of", "json", path]).stdout)

def video_packets(tool, path):
    return probe(tool, path, ["-select_streams","v:0","-show_packets"])["packets"]

def patch_clock(path):
    data = bytearray(path.read_bytes())
    def vint(i, identifier=False):
        first = data[i]
        n = next(n for n in range(1,9) if first & (1 << (8-n)))
        v = int.from_bytes(data[i:i+n], "big")
        return (v if identifier else v & ((1 << (7*n))-1)), n
    def elements(start, end):
        while start < end:
            ident, n = vint(start, True)
            size, m = vint(start+n)
            off = start+n+m
            stop = off+size
            if stop > end: raise ValueError("Unexpected EBML extent")
            yield ident, off, stop
            start = stop
    blocks = []
    for i,s,e in elements(0,len(data)):
        if i != 0x18538067: continue
        for j,a,b in elements(s,e):
            if j != 0x1f43b675: continue
            clock = None
            for k,c,f in elements(a,b):
                if k == 0xe7: clock = int.from_bytes(data[c:f],"big")
                if k == 0xa3:
                    track,n = vint(c)
                    if track == 1:
                        if clock is None: raise ValueError("Missing cluster clock")
                        blocks.append((c+n,clock,struct.unpack_from(">h",data,c+n)[0]))
    if len(blocks) != 150: raise ValueError("Unexpected simple video block count")
    previous = blocks[-3][1]+blocks[-3][2]
    for idx,delta in [(-2,0),(-1,-8)]:
        off,cl,_=blocks[idx]
        struct.pack_into(">h",data,off,previous-cl+delta)
    path.write_bytes(data)

def patch_nal(prober, source, dest):
    data = bytearray(source.read_bytes())
    packets = video_packets(prober,source)
    # Pick a non-keyframe near the middle; MP4 AVC/HEVC NAL length fields are four bytes.
    packet=next(p for p in packets[60:] if "K" not in p["flags"] and int(p["size"])>8)
    offset,size=int(packet["pos"]),int(packet["size"])
    first=int.from_bytes(data[offset:offset+4],"big")
    if not 0 < first <= size-4: raise ValueError("Not a length-prefixed NAL packet")
    struct.pack_into(">I",data,offset,size+100)
    dest.write_bytes(data)

def make(ffmpeg, ffprobe, root):
    root.mkdir(parents=True,exist_ok=False)
    log=root/"commands.log"
    def ff(*args):
        return run([ffmpeg,"-hide_banner","-v","error","-y",*args],log)
    base=root/"normal.mp4"
    ff("-f","lavfi","-i","testsrc2=size=320x180:rate=30:duration=5",
       "-f","lavfi","-i","sine=frequency=997:sample_rate=48000:duration=5",
       "-c:v","libx264","-threads:v","2","-pix_fmt","yuv420p","-g","30","-bf","0",
       "-c:a","aac","-shortest",base)
    meta=root/"chapters.txt"
    meta.write_text(";FFMETADATA1\n[CHAPTER]\nTIMEBASE=1/1000\nSTART=0\nEND=2000\ntitle=One\n[CHAPTER]\nTIMEBASE=1/1000\nSTART=2000\nEND=5000\ntitle=Two\n",encoding="utf-8")
    ff("-f","lavfi","-i","color=c=blue:s=96x96","-frames:v","1","-threads","1",root/"cover.png")
    ff("-i",root/"cover.png","-frames:v","1","-threads","1",root/"cover.jpg")
    evidence={}
    for ext,codec in [("png","png"),("jpg","mjpeg")]:
        out=root/("cover_"+ext+".mp4")
        ff("-i",base,"-i",root/("cover."+ext),"-i",meta,"-map","0:v","-map","0:a",
           "-map","1:v","-map_chapters","2","-c","copy","-disposition:v:1","attached_pic",out)
        p=probe(ffprobe,out,["-show_streams","-show_chapters"])
        cover=[x for x in p["streams"] if x.get("disposition",{}).get("attached_pic")==1]
        assert len(cover)==1 and cover[0]["codec_name"]==codec and len(p["chapters"])==2
        assert any(x["codec_type"]=="data" and x.get("codec_tag_string")=="text" for x in p["streams"])
        evidence[out.name]=p
    # Actual interlaced input is outside the GPU-validated cover-copy graph scope.
    interlaced=root/"interlaced.mp4"
    ff("-i",base,"-map","0:v:0","-map","0:a","-vf","tinterlace=mode=interleave_top",
       "-c:v","libx264","-threads:v","2","-flags","+ilme+ildct","-x264-params","tff=1","-c:a","copy",interlaced)
    interlaced_cover=root/"interlaced_cover_png.mp4"
    ff("-i",interlaced,"-i",root/"cover.png","-map","0:v:0","-map","0:a","-map","1:v:0",
       "-c","copy","-disposition:v:1","attached_pic",interlaced_cover)
    p=probe(ffprobe,interlaced_cover,["-show_streams"])
    assert p["streams"][0]["field_order"] in ("tt","tb","bb","bt") and p["streams"][-1]["disposition"]["attached_pic"]==1,p
    evidence[interlaced_cover.name]=p
    vfrraw=root/"source_vfr.mp4"
    vfr=root/"normal_vfr.mp4"
    ff("-i",base,"-vf","select='not(mod(n,3))+not(mod(n,5))',setpts=PTS+0.25/TB",
       "-fps_mode","passthrough","-c:v","libx264","-threads:v","2","-bf","0","-c:a","copy",vfrraw)
    ff("-i",vfrraw,"-i",meta,"-map","0:v","-map","0:a","-map_chapters","1","-c","copy",vfr)
    fpts=[int(x["pts"]) for x in probe(ffprobe,vfr,["-select_streams","v:0","-show_frames"])["frames"]]
    assert len(fpts)==70 and len(set(y-x for x,y in zip(fpts,fpts[1:])))>1,fpts
    p=probe(ffprobe,vfr,["-show_streams"])
    assert float(p["streams"][0]["start_time"])-float(p["streams"][1]["start_time"])>0.2
    evidence[vfr.name]={"frames":len(fpts),"pts":fpts,"video_start":p["streams"][0]["start_time"],"audio_start":p["streams"][1]["start_time"]}
    vfrcover=root/"cover_vfr_png.mp4"
    ff("-i",vfrraw,"-i",root/"cover.png","-i",meta,"-map","0:v","-map","0:a","-map","1:v",
       "-map_chapters","2","-c","copy","-disposition:v:1","attached_pic",vfrcover)
    p=probe(ffprobe,vfrcover,["-show_streams","-show_chapters"])
    assert len(p["chapters"])==2 and p["streams"][-1]["disposition"]["attached_pic"]==1
    evidence[vfrcover.name]=p
    sub=root/"fixture.srt";sub.write_text("1\n00:00:00,500 --> 00:00:02,500\nFGS fixture\n",encoding="utf-8")
    attachment=root/"fixture.bin";attachment.write_bytes(b"FGS fixture attachment\x00\x01\xff")
    mkv=root/"resources.mkv"
    ff("-i",base,"-i",sub,"-i",meta,"-map","0:v","-map","0:a","-map","1:s",
       "-map_chapters","2","-c","copy","-c:s","srt","-attach",attachment,
       "-metadata:s:t:0","mimetype=application/octet-stream","-metadata:s:t:0","filename=fixture.bin",mkv)
    p=probe(ffprobe,mkv,["-show_streams","-show_chapters","-show_data_hash","sha256"])
    assert [x["codec_type"] for x in p["streams"]]==["video","audio","subtitle","attachment"]
    assert p["streams"][-1]["extradata_hash"].lower()=="sha256:"+hashlib.sha256(attachment.read_bytes()).hexdigest()
    assert len(p["chapters"])==2
    evidence[mkv.name]=p
    clock=root/"bad_clock.mkv"
    ff("-i",base,"-map","0","-c","copy","-cluster_time_limit","10000",clock)
    patch_clock(clock)
    pts=[int(x["pts"]) for x in video_packets(ffprobe,clock)]
    assert len(pts)==150 and pts[-3]==pts[-2] and pts[-1]<pts[-2],pts[-5:]
    frames=probe(ffprobe,clock,["-select_streams","v:0","-show_frames"])["frames"]
    fpts=[int(x["pts"]) for x in frames]
    assert len(fpts)==150 and fpts[-3]==fpts[-2] and fpts[-1]<fpts[-2],fpts[-5:]
    evidence[clock.name]={"packets":len(pts),"last_pts":pts[-5:],"decoded_last_pts":fpts[-5:]}
    hevc=root/"normal_hevc.mp4"
    ff("-i",base,"-map","0:v","-map","0:a","-c:v","libx265","-x265-params","pools=1:frame-threads=1:bframes=0:keyint=30",
       "-preset","ultrafast","-c:a","copy",hevc)
    for source,name in [(base,"bad_nal_h264.mp4"),(hevc,"bad_nal_hevc.mp4")]:
        dest=root/name
        patch_nal(ffprobe,source,dest)
        p=run([ffmpeg,"-hide_banner","-v","error","-i",dest,"-map","0:v:0","-an","-f","null","-"],log,False)
        diag=p.stderr.decode(errors="replace")
        assert "NAL" in diag or "nal" in diag,diag
        strict=run([ffmpeg,"-hide_banner","-v","error","-xerror","-i",dest,"-map","0:v:0","-an","-f","null","-"],log,False)
        assert strict.returncode!=0,(strict.returncode,strict.stderr)
        evidence[name]={"exit":p.returncode,"diagnostic":diag,"strict_exit":strict.returncode}
    # Long chapters, original synthetic OpenType/TTF attachment, and genuine hint/data sample entries.
    import base64
    font=root/"FGSTestFont.ttf"
    font.write_bytes(base64.b64decode("AAEAAAAKAIAAAwAgT1MvMkUARDUAAAEoAAAAYGNtYXAAdABcAAABkAAAADxnbHlmGREteQAAAdQAAAAYaGVhZC/+ygYAAACsAAAANmhoZWEFFgH2AAAA5AAAACRobXR4AlgAAAAAAYgAAAAIbG9jYQAAAAwAAAHMAAAACG1heHAABQAFAAABCAAAACBuYW1l6bUnogAAAewAAAEycG9zdAAIACQAAAMgAAAAKAABAAAAAQAApi/PVV8PPPUAAQPoAAAAAOdJQxwAAAAA50lDHAAyAAACJgLuAAAAAwACAAAAAAAAAAEAAAMg/zgAAAJYAAAAZAH0AAEAAAAAAAAAAAAAAAAAAAABAAEAAAADAAMAAQAAAAAAAgAAAAAAAAAAAAAAAAAAAAAAAwJYAZAABQAEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAPz8/PwAAACAAQQMg/zgAAAMgAMgAAAAAAAAAAAAAAAAAAAAgAAACWAAAAAAAAAAAAAIAAAADAAAAFAADAAEAAAAUAAQAKAAAAAYABAABAAIAIABB//8AAAAgAEH////h/8EAAQAAAAAAAAAAAAAAAAAMAAEAMgAAAiYC7gACAAAzExMy+voC7v0SAAAACgB+AAEAAAAAAAEADQAAAAEAAAAAAAIABwANAAEAAAAAAAMAEwAUAAEAAAAAAAQAFQAnAAEAAAAAAAYAEwAUAAMAAQQJAAEAGgA8AAMAAQQJAAIADgBWAAMAAQQJAAMAJgBkAAMAAQQJAAQAKgCKAAMAAQQJAAYAJgBkRkdTIFRlc3QgRm9udFJlZ3VsYXJGR1NUZXN0Rm9udC1SZWd1bGFyRkdTIFRlc3QgRm9udCBSZWd1bGFyAEYARwBTACAAVABlAHMAdAAgAEYAbwBuAHQAUgBlAGcAdQBsAGEAcgBGAEcAUwBUAGUAcwB0AEYAbwBuAHQALQBSAGUAZwB1AGwAYQByAEYARwBTACAAVABlAHMAdAAgAEYAbwBuAHQAIABSAGUAZwB1AGwAYQByAAAAAgAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAADAAAAAwAk"))
    font_mkv=root/"font_resources.mkv"
    ff("-i",base,"-i",sub,"-i",meta,"-map","0:v","-map","0:a","-map","1:s",
       "-map_chapters","2","-c","copy","-c:s","srt","-attach",font,
       "-metadata:s:t:0","mimetype=application/x-truetype-font","-metadata:s:t:0","filename=FGSTestFont.ttf",font_mkv)
    p=probe(ffprobe,font_mkv,["-show_streams","-show_chapters","-show_data_hash","sha256"])
    assert p["streams"][-1]["codec_type"]=="attachment" and p["streams"][-1]["codec_name"]=="ttf"
    assert p["streams"][-1]["extradata_hash"].lower()=="sha256:"+hashlib.sha256(font.read_bytes()).hexdigest()
    evidence[font_mkv.name]=p
    long_meta=root/"long_chapters.txt"
    long_meta.write_text(";FFMETADATA1\n[CHAPTER]\nTIMEBASE=1/1000\nSTART=0\nEND=1000\ntitle=Start\n[CHAPTER]\nTIMEBASE=1/1000\nSTART=1000\nEND=10800000\ntitle=Three hours\n",encoding="utf-8")
    long_out=root/"long_chapters.mp4"
    sparse=root/"long_sparse_video.mp4"
    ff("-i",base,"-vf","setpts='if(eq(N,149),10800/TB,PTS)'","-fps_mode","passthrough","-enc_time_base","1/1000",
       "-c:v","libx264","-threads:v","2","-bf","0","-c:a","copy","-map_chapters","-1",sparse)
    ff("-i",sparse,"-i",long_meta,"-map","0:v","-map","0:a","-map_chapters","1","-c","copy","-movie_timescale","1000",long_out)
    p=probe(ffprobe,long_out,["-show_streams","-show_chapters","-show_format"])
    assert abs(float(p["chapters"][-1]["end_time"])-10800)<0.001 and p["streams"][0]["nb_frames"]=="150",p
    assert 10800<=float(p["format"]["duration"])<11000,p
    evidence[long_out.name]=p
    hints=root/"rtp_hint.mp4"
    ff("-i",base,"-map","0:v","-map","0:a","-c","copy","-movflags","+rtphint",hints)
    p=probe(ffprobe,hints,["-show_streams"])
    assert len([x for x in p["streams"] if x["codec_type"]=="data" and x["codec_tag_string"]=="rtp "])==2,p
    evidence[hints.name]=p
    data=bytearray(hints.read_bytes())
    def boxes(lo,hi):
        while lo<hi:
            size,tag=struct.unpack_from(">I4s",data,lo);head=8
            if size==1:size=struct.unpack_from(">Q",data,lo+8)[0];head=16
            elif size==0:size=hi-lo
            assert size>=head and lo+size<=hi
            yield tag,lo+head,lo+size
            lo+=size
    def patch_stsd(lo,hi):
        changed=0
        for tag,start,end in boxes(lo,hi):
            if tag in (b"moov",b"trak",b"mdia",b"minf",b"stbl"):changed+=patch_stsd(start,end)
            if tag==b"stsd":
                for sample,a,b in boxes(start+8,end):
                    if sample==b"rtp ":
                        data[a-4:a]=b"zzzz";changed+=1
        return changed
    assert patch_stsd(0,len(data))==2
    unknown=root/"unknown_data.mp4"
    unknown.write_bytes(data)
    p=probe(ffprobe,unknown,["-show_streams"])
    assert len([x for x in p["streams"] if x["codec_type"]=="data" and x["codec_tag_string"]=="zzzz"])==2,p
    evidence[unknown.name]=p
    # A short high-pressure NVDEC observation, not an assertion that exhaustion is reproduced.
    stress=root/"hwd_stress.mkv"
    ff("-f","lavfi","-i","testsrc2=size=1920x1080:rate=60:duration=5",
       "-c:v","libx265","-preset","ultrafast","-x265-params","pools=2:frame-threads=2:bframes=4:ref=4:keyint=60",
       "-pix_fmt","yuv420p",stress)
    p=probe(ffprobe,stress,["-show_streams","-show_format"])
    assert p["streams"][0]["width"]==1920 and p["streams"][0]["avg_frame_rate"]=="60/1" and p["streams"][0]["has_b_frames"]>0
    evidence[stress.name]=p
    (root/"fixture_evidence.json").write_text(json.dumps(evidence,indent=2,ensure_ascii=False),encoding="utf-8")
    print("PASS short fixture validation",clock.name,pts[-3:], "NAL/cover/resources")

if __name__=="__main__":
    p=argparse.ArgumentParser()
    for n in ("ffmpeg","ffprobe","root"):p.add_argument("--"+n,required=True,type=Path)
    a=p.parse_args();make(a.ffmpeg,a.ffprobe,a.root)
