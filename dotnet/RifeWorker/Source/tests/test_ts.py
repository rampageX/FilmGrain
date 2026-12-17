#!/usr/bin/env python3
"""Local development test; not the GPU production path or a fallback."""
import json, pathlib, struct, subprocess as sp, tempfile
here=pathlib.Path(__file__).resolve().parent
def call(*args):
    sp.run([str(x) for x in args],check=True,stderr=sp.PIPE,stdout=sp.PIPE)
def output(*args):
    return sp.check_output([str(x) for x in args],stderr=sp.PIPE)
def packets(p):
    return json.loads(output("ffprobe","-v","error","-select_streams","v:0","-show_packets","-of","json",p))["packets"]
def hashes(p):
    txt=output("ffmpeg","-v","error","-i",p,"-map","0:v:0","-f","framemd5","-")
    return [l.rsplit(b",",1)[1].strip() for l in txt.splitlines() if not l.startswith(b"#")]
def check(rate,frames,tmp):
    a,b=map(int,rate.split("/"))
    original=tmp/"original.mkv";raw=tmp/"raw.hevc";manifest=tmp/"input.bin";ts=tmp/"out.ts";mux=tmp/"out.mkv"
    call("ffmpeg","-v","error","-y","-f","lavfi","-i",f"testsrc2=size=256x144:rate={rate}","-frames:v",frames,"-c:v","libx265","-preset","ultrafast","-x265-params","bframes=2:b-adapt=0:aud=1:keyint=30:min-keyint=30:scenecut=0:pools=1:frame-threads=1:log-level=error",original)
    call("ffmpeg","-v","error","-y","-i",original,"-c:v","copy","-bsf:v","hevc_mp4toannexb","-f","hevc",raw)
    data=raw.read_bytes()
    rawpk=packets(raw)
    aus=[data[int(p["pos"]):int(p["pos"])+int(p["size"])] for p in rawpk]
    pk=packets(original)
    assert len(aus)==len(pk)==frames,(len(aus),len(pk),frames)
    with manifest.open("wb") as f:
        for p,au in zip(pk,aus):
            idx=round(float(p["pts_time"])*a/b)
            f.write(struct.pack("<QII",idx,len(au),int("K" in p["flags"]))+au)
    print(output(tmp/"ts_test",manifest,ts,a,b).decode().strip())
    call("ffmpeg","-v","error","-y","-i",ts,"-map","0:v:0","-c:v","copy","-r",rate,"-fps_mode","passthrough",mux)
    mp=packets(mux)
    assert len(mp)==frames
    pts=[round(float(p["pts_time"])*a/b) for p in mp]
    expected=[round(float(p["pts_time"])*a/b) for p in pk]
    assert pts==expected,(pts[:10],expected[:10])
    assert hashes(mux)==hashes(original),"Decoded frames differ after TS/remux"
    ordered=sorted(float(p["pts_time"]) for p in mp)
    assert abs(ordered[0])<=0.002
    assert max(abs(t-ordered[0]-i*b/a) for i,t in enumerate(ordered))<=0.0015
    print(f"PASS {rate}: {frames} frames, exact decoded frame hashes and presentation indices")
    if rate=="60000/1001" and frames==127:
        audio=tmp/"source.wav";old_mux=tmp/"old_audio.mkv";new_mux=tmp/"new_audio.mkv"
        call("ffmpeg","-v","error","-y","-f","lavfi","-i","sine=frequency=1000:sample_rate=48000","-t","4",audio)
        for v,o in [(original,old_mux),(mux,new_mux)]:
            call("ffmpeg","-v","error","-y","-i",v,"-ss","0","-i",audio,"-map","0:v:0","-map","1:a:0?","-c:v","copy","-c:a","aac","-b:a","320k","-t",str(frames*b/a),o)
        def ap(p):
            return json.loads(output("ffprobe","-v","error","-select_streams","a:0","-show_packets","-of","json",p))["packets"]
        assert [(x["pts"],x.get("duration"),x["size"]) for x in ap(old_mux)]==[(x["pts"],x.get("duration"),x["size"]) for x in ap(new_mux)]
        assert hashes(old_mux)==hashes(new_mux)==hashes(original)
        print("PASS synthetic AAC remux: video hashes, audio packet PTS/duration/size identical")
with tempfile.TemporaryDirectory() as d:
    tmp=pathlib.Path(d)
    call("g++","-std=c++17","-Wall","-Wextra","-Werror",here/"ts_test.cpp","-o",tmp/"ts_test")
    for rate,frames in [("60/1",1202),("60000/1001",127),("25/1",61),("24000/1001",71),("60/1",1),("60/1",2),("60/1",3)]:
        check(rate,frames,tmp)
