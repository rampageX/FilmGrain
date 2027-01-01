"""Synthetic command-level tests; GPU inference is deliberately not asserted."""
import argparse
import json
import subprocess
from pathlib import Path

p = argparse.ArgumentParser()
p.add_argument("--ffmpeg", required=True)
p.add_argument("--ffprobe", required=True)
p.add_argument("--root", type=Path, required=True)
p.add_argument("--phase", choices=("prepare", "verify"), required=True)
a = p.parse_args()
a.root.mkdir(parents=True, exist_ok=True)

def ff(*args):
    return subprocess.check_output([a.ffmpeg, "-v", "error", "-nostdin", "-y", *map(str, args)])

def probe(f, *args):
    return json.loads(subprocess.check_output([a.ffprobe, "-v", "error", *args, "-of", "json", str(f)]))

def key(f):
    return probe(f, "-select_streams", "v:0", "-read_intervals", "%+#1",
                 "-show_packets", "-show_data_hash", "sha256",
                 "-show_entries", "packet=pts_time,dts_time,flags,data_hash")["packets"][0]

def hashes(f):
    raw = ff("-i", f, "-an", "-frames:v", "30", "-f", "framemd5", "-")
    return [line.split(b",")[-1].strip() for line in raw.splitlines() if not line.startswith(b"#")]

def audio_lead(f):
    def first(stream):
        frames = probe(f, "-select_streams", stream, "-read_intervals", "%+#90",
                       "-show_frames", "-show_entries", "frame=best_effort_timestamp_time")["frames"]
        return float(frames[0]["best_effort_timestamp_time"])
    return first("v:0") - first("a:0")

base, edit = a.root / "base.mp4", a.root / "edited.mp4"
if a.phase == "prepare":
    for codec, ext, options in (("pcm_dvd", "vob", ["-f", "dvd"]),
                                ("pcm_bluray", "m2ts", ["-mpegts_m2ts_mode", "1", "-f", "mpegts"])):
        audio = a.root / (codec+"."+ext)
        ff("-f","lavfi","-i","sine=frequency=440:sample_rate=48000:duration=1",
           "-ac","2","-c:a",codec,*options,audio)
        assert probe(audio,"-select_streams","a:0","-show_entries","stream=codec_name")["streams"][0]["codec_name"]==codec
    ff("-f","lavfi","-i","sine=frequency=880:sample_rate=48000:duration=1","-ac","2","-c:a","flac",a.root/"compatible.flac")
    ff("-f", "lavfi", "-i", "testsrc2=size=160x90:rate=30000/1001",
       "-f", "lavfi", "-i", "sine=frequency=1000:sample_rate=48000",
       "-vf", "select='not(eq(mod(n,7),3))'", "-fps_mode", "vfr", "-t", "8",
       "-c:v", "libx264", "-g", "90", "-bf", "3", "-c:a", "aac", base)
    ff("-ss", "0.4", "-i", base, "-c", "copy", edit)
    k = key(edit)
    assert float(k["pts_time"]) < 0 and "D" in k["flags"], k
    # Known bug: ordinary make_zero clip loses discard status even when bytes match.
    old = a.root / "old.mp4"
    ff("-noaccurate_seek", "-ss", "0", "-i", edit, "-t", "3", "-map", "0",
       "-map", "-0:d?", "-c", "copy", "-avoid_negative_ts", "make_zero", old)
    print("Fixture old/new source key:", key(old), k)
    # Basic generic clip sanity on codecs without a whitelist, nonzero start.
    for codec, ext in (("mpeg2video", "mpg"), ("libvpx-vp9", "mkv")):
        source, cut = a.root / ("source." + ext), a.root / ("cut." + ext)
        ff("-f", "lavfi", "-i", "testsrc2=size=160x90:rate=25", "-t", "4",
           "-c:v", codec, "-g", "25", source)
        ff("-noaccurate_seek", "-ss", "1", "-i", source, "-t", "2",
           "-map", "0", "-map", "-0:d?", "-c", "copy", "-avoid_negative_ts", "make_zero", cut)
        assert len(hashes(cut)) == 30, codec
    print("PASS MPEG2/VP9 nonzero generic stream-copy decode")
    # Synthetic NUT carrying irregular presentation times through the updated
    # consumer timing options. This tests FFmpeg, not NVEncC hardware inference.
    nut, out = a.root / "clock.nut", a.root / "clock.mkv"
    ff("-f", "lavfi", "-i", "testsrc2=size=160x90:rate=60", "-vf",
       "select='not(eq(mod(n,5),3))'", "-t", "1", "-c:v", "rawvideo", "-fps_mode",
       "passthrough", "-f", "nut", nut)
    ff("-i", nut, "-c:v", "ffv1", "-enc_time_base:v", "1/1000000", "-fps_mode", "passthrough", out)
    def times(f):
        return [float(x["pts_time"]) for x in probe(f, "-select_streams", "v:0",
                "-show_packets", "-show_entries", "packet=pts_time")["packets"]]
    before, after = times(nut), times(out)
    assert len(before) == len(after) and all(abs(x-y) <= .0011 for x, y in zip(before, after))
    assert len(set(after)) == len(after)
    print("PASS actual irregular NUT -> FFV1 PTS, count and order")
else:
    audio_outputs = list(a.root.glob("FilmGrain_Studio*-pcm_*-*.mkv"))
    assert len(audio_outputs)==8, audio_outputs
    def audio_hash(path, track):
        packets=probe(path,"-select_streams",track,"-show_packets","-show_data_hash","sha256","-show_entries","packet=data_hash")["packets"]
        return [p["data_hash"] for p in packets]
    flac=audio_hash(a.root/"compatible.flac","a:0")
    for f in audio_outputs:
        stream=probe(f,"-select_streams","a","-show_entries","stream=codec_name")["streams"]
        assert [x["codec_name"] for x in stream]==["aac","flac"],(f,stream)
        assert audio_hash(f,"a:1")==flac,f
        print("PASS",f.name,"AAC optical-disc PCM; FLAC packet SHA256 unchanged")
    clips = list(a.root.glob("*-signed.mp4"))
    assert len(clips) == 2, clips
    k, h, lead = key(edit), hashes(edit), audio_lead(edit)
    assert len(h) == 30
    for dst in clips:
        ck = key(dst)
        assert ck["data_hash"] == k["data_hash"] and ck["flags"] == k["flags"], (k, ck)
        assert abs(float(ck["pts_time"]) - float(k["pts_time"])) < .002, (k, ck)
        assert hashes(dst) == h, dst
        assert abs(audio_lead(dst)-lead) <= .025, (dst, audio_lead(dst), lead)
        print("PASS", dst.name, "original signed key, first 30 decoded frame hashes, A/V lead")
