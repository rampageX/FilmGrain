"""Explicit single-file production-core smoke adapter (not a matrix)."""
import argparse
import gzip
import json
import math
from fractions import Fraction
import os
from pathlib import Path
import shutil
import subprocess
import sys
import threading
import uuid

import route_benchmark as rb

STABLE = Path(r"E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe")
FGS = Path(r"E:\EnCoder\FilmGrain_Studio")
BENCHMARK = Path(r"H:\Tester & ( ) ^ % ! -=\Benchmark")
OLD_BENCHMARK = Path(r"H:\Tester\Benchmark")
R03_GRADE = {"r03-fruc-grade", "r03-cpu-tone-grade"}
R22_HLG_OVERLAY = {"hdr-hlg-pc-overlay", "hdr-hlg-tv-overlay"}
R21_HDR_OVERLAY = {"hdr-pc-overlay", "hdr-tv-overlay"} | R22_HLG_OVERLAY
R21_AI_OVERLAY = {"r21-ai-pc-overlay", "r21-ai-tv-overlay"}
R10_PLATE = set(["r10-hevc-plate","r10-h264-plate","r10-x264-plate","r10-hevc-plate-lut","r10-hevc-plate-fruc","r10-h264-plate-fruc","r10-hevc-plate-hdr","r10-hevc-plate-field","r10-hevc-plate-vfr"])
R09_HDR = {"r09-hevc-hdr-grain","r09-av1-hdr-grain","r09-hevc-hdr-plate","r09-hevc-hdr-plate-resize-lut"}
R04_DIGITAL = {"r04-hevc", "r04-av1-hdr-grade-bars-sub-gpu-fruc", "r04-av1-hdr-grade-standalone-crop-gpu-fruc", "r04-av1-hdr-resize-grade-crop-gpu-fruc", "r04-av1-hdr-resize-grade-cpu", "r04-av1-hdr-resize-grade-gpu-fruc", "r04-av1-hdr-grade-cpu", "r04-av1-hdr-grade-gpu-fruc", "r04-h264", "r04-hevc-fruc", "r04-h264-fruc", "r04-hevc-grade", "r04-hdr-grade-fruc", "r04-av1", "r04-av1-fruc", "r04-av1-hdr", "r04-av1-hdr-fruc", "r04-av1-grade-cpu", "r04-av1-grade-gpu-fruc"}


def probe(path, ffprobe):
    p = subprocess.run([str(ffprobe), "-v", "error", "-count_frames", "-show_streams",
                        "-show_format", "-of", "json", str(path)],
                       capture_output=True, timeout=60, check=True, shell=False)
    return json.loads(p.stdout)


def video(report):
    return next(s for s in report["streams"] if s["codec_type"] == "video")


def short_sample(report, hdr=False):
    s = video(report)
    duration = float(report["format"]["duration"])
    return (math.isfinite(duration) and 0 < duration <= 12 and
            max(int(s["width"]), int(s["height"])) <= 1920 and
            ((s.get("color_transfer") in {"smpte2084", "arib-std-b67"}) == hdr) and
            s.get("field_order", "unknown") in {"progressive", "unknown", ""})


def known_sar(stream):
    value = stream.get("sample_aspect_ratio")
    if value in (None, "", "N/A", "0:1", "unknown"):
        return None
    n = Fraction(value.replace(":", "/"))
    if n <= 0:
        raise ValueError("invalid SAR: " + value)
    return n


def r04_rate_matches(source, output):
    target=2*Fraction(source["avg_frame_rate"])
    reported=Fraction(output["avg_frame_rate"])
    if target<=0 or reported<=0:
        return False
    if reported==target:
        return True
    # Container rational estimate is bounded by the full-span PTS rounding tolerance.
    frames=int(output["nb_read_frames"])
    tolerance=max(Fraction(2,1000),Fraction(source["time_base"])+Fraction(output["time_base"]))
    return abs(1/reported-1/target)*max(1,frames-1)<=tolerance


def verify(source, output, hdr_to_sdr=False, profile=None):
    a, b = video(source), video(output)
    h264 = (profile in R04_DIGITAL and profile.startswith("r04-h264")) or (profile in R10_PLATE and profile.startswith(("r10-h264","r10-x264")))
    if b.get("codec_name") != ("av1" if profile and profile.startswith(("r04-av1","r09-av1")) else "h264" if h264 else "hevc") or b.get("pix_fmt") not in ({"yuv420p", "nv12"} if h264 else {"yuv420p10le", "p010le"}):
        raise ValueError("output encoder/bit depth differs")
    resized=(profile in R04_DIGITAL and "-resize-" in profile) or profile=="r09-hevc-hdr-plate-resize-lut"
    if profile=="r04-av1-hdr-grade-standalone-crop-gpu-fruc":
        if (b["width"],b["height"])!=(1904,1056) or not r04_rate_matches(a,b) or abs(int(b["nb_read_frames"])-2*int(a["nb_read_frames"]))>2:
            raise ValueError("AV1 standalone crop geometry/cadence differs")
    elif resized:
        expected_size=(1264,696) if profile=="r04-av1-hdr-resize-grade-crop-gpu-fruc" else (1280,720)
        if (b["width"],b["height"])!=expected_size or known_sar(b)!=1:
            raise ValueError("R06 Resize geometry/SAR mismatch")
        if profile.endswith("-fruc"):
            if not r04_rate_matches(a,b) or abs(int(b["nb_read_frames"])-2*int(a["nb_read_frames"]))>2:
                raise ValueError("R06 FRUC cadence/frame count mismatch")
        elif Fraction(b["avg_frame_rate"])!=Fraction(a["avg_frame_rate"]) or b["nb_read_frames"]!=a["nb_read_frames"]:
            raise ValueError("R06 ordinary cadence/frame count mismatch")
    elif profile in R03_GRADE:
        factor = 2 if profile == "r03-fruc-grade" else 1
        if (b.get("width"),b.get("height")) != (1280,720):
            raise ValueError("R03 geometry mismatch")
        if Fraction(b["avg_frame_rate"]) != Fraction(a["avg_frame_rate"])*factor:
            raise ValueError("R03 output cadence mismatch")
        if abs(int(b["nb_read_frames"])-int(a["nb_read_frames"])*factor)>factor:
            raise ValueError("R03 output frame count mismatch")
    elif profile in R10_PLATE and profile.endswith(("-fruc","-field")):
        if (b["width"],b["height"])!=(a["width"],a["height"]) or not r04_rate_matches(a,b) or int(b["nb_read_frames"])!=2*int(a["nb_read_frames"]):
            raise ValueError("R10 doubled cadence/frame count differs")
        if profile.endswith("-field") and b.get("field_order")!="progressive":
            raise ValueError("R10 field output is not progressive")
    elif profile in R04_DIGITAL and profile.endswith("-fruc"):
        if (b["width"], b["height"]) != (a["width"], a["height"]):
            raise ValueError("R04 geometry mismatch")
        if not r04_rate_matches(a,b) or abs(int(b["nb_read_frames"])-2*int(a["nb_read_frames"]))>2:
            raise ValueError("R04 FRUC cadence/frame count mismatch")
    elif profile in R21_AI_OVERLAY:
        if (b["width"],b["height"])!=(a["width"],a["height"]) or Fraction(b["avg_frame_rate"])!=2*Fraction(a["avg_frame_rate"]):
            raise ValueError("R21 NVEncC AI geometry/cadence mismatch")
        # NVVFX generates multiplier-1 intermediate frames for each adjacent source pair.
        # At 2x, N source frames therefore produce N + (N-1) = 2N-1 frames;
        # it does not extrapolate an extra frame beyond the final source frame.
        expected_frames=2*int(a["nb_read_frames"])-1
        if int(b["nb_read_frames"])!=expected_frames or b.get("field_order")!="progressive":
            raise ValueError("R21 NVEncC AI frame count/scan mismatch (expected 2N-1=%d)" % expected_frames)
    else:
        for key in ("width", "height", "nb_read_frames"):
            if not a.get(key) or a[key] != b.get(key):
                raise ValueError("video mismatch: " + key)
    sar = 1 if resized else known_sar(a)
    if sar is not None and sar != known_sar(b):
        raise ValueError("sample aspect ratio changed")
    for key in ("color_range", "color_space", "color_primaries", "color_transfer"):
        expected = ("tv" if key == "color_range" else "bt709") if hdr_to_sdr else a.get(key)
        if profile in R04_DIGITAL and expected in (None, "", "unknown", "unspecified"):
            expected = ("pc" if a.get("pix_fmt","").startswith("yuvj") else "tv") if key == "color_range" else "bt709"
        if expected not in (None, "", "unknown", "unspecified") and expected != b.get(key):
            raise ValueError("tag mismatch: " + key)
    sa = [s for s in source["streams"] if s["codec_type"] == "audio"]
    sb = [s for s in output["streams"] if s["codec_type"] == "audio"]
    if [s["codec_name"] for s in sa] != [s["codec_name"] for s in sb]:
        raise ValueError("audio stream mismatch")
    dur = abs(float(source["format"]["duration"])-float(output["format"]["duration"]))
    if not math.isfinite(dur) or dur > 0.20:
        raise ValueError("duration mismatch: " + str(dur))
    return {"format_and_frame_count": "PASS", "known_color_tags": "PASS",
            "audio_codec_count": "PASS", "duration": "PASS",
            "sar": "PASS" if sar is not None else "NOT_APPLICABLE",
            "packet_timeline": "NOT_RUN", "visual": "NOT_RUN"}


def packets(path, ffprobe):
    p = subprocess.run([str(ffprobe), "-v", "error", "-show_packets", "-show_data_hash", "sha256",
                        "-show_entries", "packet=stream_index,pts,dts,duration,data_hash",
                        "-of", "json", str(path)], capture_output=True, timeout=60,
                       check=True, shell=False)
    return json.loads(p.stdout)["packets"]


def packet_timeline(report, rows):
    tracks = [s for s in report["streams"] if s["codec_type"] in {"video", "audio"}]
    data = []
    for s in tracks:
        base = Fraction(s["time_base"])
        pp = [p for p in rows if p["stream_index"] == s["index"]]
        if not pp or any(p.get("pts") in (None, "N/A") for p in pp):
            raise ValueError("packet PTS absent")
        pts = [int(p["pts"]) * base for p in pp]
        dts = [int(p["dts"]) * base for p in pp if p.get("dts") not in (None, "N/A")]
        if any(b < a for a, b in zip(dts, dts[1:])):
            raise ValueError("packet DTS regressed")
        data.append((s["codec_type"], sorted(pts),
                     [p.get("data_hash") for p in pp], base))
    return data


def verify_packets(src, dst, src_packets, dst_packets):
    a, b = packet_timeline(src, src_packets), packet_timeline(dst, dst_packets)
    av = [t for t in a if t[0] == "video"]
    bv = [t for t in b if t[0] == "video"]
    aa = [t for t in a if t[0] == "audio"]
    ba = [t for t in b if t[0] == "audio"]
    if len(av) != 1 or len(bv) != 1 or len(aa) != len(ba):
        raise ValueError("track topology changed")
    origin_a, origin_b = av[0][1][0], bv[0][1][0]
    worst = Fraction(0)
    for x, y in zip(av + aa, bv + ba):
        if len(x[1]) != len(y[1]):
            raise ValueError("packet count changed: " + x[0])
        # Compare each presentation time relative to a common video origin.
        # Allow rounding in the two container time bases, not arbitrary A/V drift.
        tolerance = max(Fraction(2,1000), x[3] + y[3])
        drift = max(abs((p-origin_a)-(q-origin_b)) for p,q in zip(x[1],y[1]))
        worst = max(worst,drift)
        if drift > tolerance:
            raise ValueError("relative PTS changed: %s %.6fs > %.6fs" % (x[0],drift,tolerance))
        if x[0] == "audio" and (None in x[2] or None in y[2] or x[2] != y[2]):
            raise ValueError("audio packet hashes changed")
    return {"packet_timeline":"PASS","audio_packet_hash":"PASS" if aa else "NOT_APPLICABLE",
            "max_relative_pts_error_seconds":float(worst)}


def verify_r03_packets(src, dst, src_packets, dst_packets, profile):
    a,b=packet_timeline(src,src_packets),packet_timeline(dst,dst_packets)
    av=[t for t in a if t[0]=="video"];bv=[t for t in b if t[0]=="video"]
    aa=[t for t in a if t[0]=="audio"];ba=[t for t in b if t[0]=="audio"]
    if len(av)!=1 or len(bv)!=1 or len(aa)!=len(ba):
        raise ValueError("R03 track topology changed")
    x,y=av[0],bv[0]
    target=2*Fraction(video(src)["avg_frame_rate"]) if (profile in R04_DIGITAL and profile.endswith("-fruc")) or (profile in R10_PLATE and profile.endswith(("-fruc","-field"))) or profile in R21_AI_OVERLAY else Fraction(video(dst)["avg_frame_rate"])
    step=1/target
    tolerance=max(Fraction(2,1000),x[3]+y[3])
    origin_a,origin_b=x[1][0],y[1][0]
    if any(abs(p-origin_b-i*step)>tolerance for i,p in enumerate(y[1])):
        raise ValueError("R03 video cadence/PTS mismatch")
    if profile in R10_PLATE and (len(y[1])!=2*len(x[1]) or abs((x[1][-1]-origin_a)+step-(y[1][-1]-origin_b))>tolerance):
        raise ValueError("R10 doubled timeline endpoint differs")
    if abs((x[1][-1]-origin_a)-(y[1][-1]-origin_b))>2*step+tolerance:
        raise ValueError("R03 video endpoint mismatch")
    for u,v in zip(aa,ba):
        if len(u[1])!=len(v[1]) or None in u[2] or u[2]!=v[2]:
            raise ValueError("R03 copied audio packet count/payload changed")
        if any(abs((p-origin_a)-(q-origin_b))>max(tolerance,u[3]+v[3]) for p,q in zip(u[1],v[1])):
            raise ValueError("R03 copied audio timeline changed")
    return {"packet_timeline":"PASS","audio_packet_hash":"PASS" if aa else "NOT_APPLICABLE"}


def sdr_grade_range(stream):
    value=stream.get("color_range")
    legacy=stream.get("pix_fmt","").startswith("yuvj")
    if value in (None,"","unknown","unspecified"):
        return "pc" if legacy else "tv"
    if value=="pc" or (value=="tv" and not legacy):
        return value
    raise ValueError("R04 grade range/format incompatible")


def lut_output_tags(stream, route):
    """Expected pre-encode and encoded tags; independent of the C# graph."""
    missing = (None, "", "unknown", "unspecified")
    matrix = stream.get("color_space")
    if route == "lut-gpu" and matrix in ("smpte170m", "bt470bg"):
        tags = {"color_range": sdr_grade_range(stream), "color_space": matrix}
        for key in ("color_primaries", "color_transfer"):
            value = stream.get(key)
            value = "bt709" if value in missing else value
            if value not in ("bt709", "smpte170m", "bt470bg", "bt470m"):
                raise ValueError("unsupported BT.601 LUT source tag: " + key)
            tags[key] = value
        return tags
    return {"color_range": "pc" if stream.get("color_range") == "pc" else "tv",
            "color_space": "bt709", "color_primaries": "bt709", "color_transfer": "bt709"}


def sdr_grade_defaults(stream,allow_pc=False):
    range_code=sdr_grade_range(stream)
    if range_code=="pc" and not allow_pc:
        raise ValueError("This runner requires SDR TV")
    fields=[]
    for key,option,expected,default in (("color_range","range",range_code,"full" if range_code=="pc" else "limited"),("color_primaries","color_primaries","bt709","bt709"),("color_transfer","color_trc","bt709","bt709"),("color_space","colorspace","bt709","bt709")):
        value=stream.get(key)
        if value in (None,"","unknown","unspecified"):
            fields.append(option+"="+default)
        elif value!=expected:
            raise ValueError("R04 grade requires effective BT.709 TV")
    return "setparams="+":".join(fields)+"," if fields else ""


def actual_encoder_commands(log, encoder):
    """Extract actual encoder arguments, excluding producer and plan records."""
    import re
    single = "[Process] args="
    piped = "[Process] encoder_cwd="
    codec = re.escape(encoder)
    option = r"(?:-c(?::v(?::\d+)?)?|-codec(?::v(?::\d+)?)?|-vcodec)"
    # Production arguments include a codec option. Keep the historical bare
    # codec-at-start format used by the existing offline graph fixtures.
    codec_token = r'(?:(?:^|\s)(?:"' + option + r'"|' + option + r')\s+|^)(?:"' + codec + r'"|' + codec + r')(?=\s|$)'
    commands = []
    for line in log.splitlines():
        if line.startswith(single):
            args = line[len(single):]
        elif line.startswith(piped):
            payload = line[len(piped):]
            # Windows paths cannot contain double quotes; prefer the quoted
            # argument delimiter when the cwd itself contains ' args='.
            at = payload.find(' args="-')
            if at < 0:
                at = payload.find(" args=-")
            if at < 0:
                continue
            args = payload[at + len(" args="):]
        else:
            continue
        if re.search(codec_token, args):
            commands.append(args)
    return commands


def actual_route(log, expected, source=None):
    # Only check commands emitted by the execution core, not the earlier plan.
    if expected in R10_PLATE:
        return actual_r10_route(log,expected)
    encoder = "av1_nvenc" if expected.startswith(("r04-av1","r09-av1")) else "h264_nvenc" if expected in R04_DIGITAL and expected.startswith("r04-h264") else "hevc_nvenc"
    commands = actual_encoder_commands(log, encoder)
    if len(commands) != 1:
        raise ValueError("expected one actual HEVC NVENC command")
    cmd = commands[0]
    if expected in R21_HDR_OVERLAY:
        # ExecutionCore serializes ArgumentList tokens as quoted arguments:
        # "-color_range" "tv". Normalize quotes before checking token pairs.
        route_cmd = cmd.replace('"', '')
        if "libplacebo=tonemapping=spline:" not in route_cmd or "overlay=" not in route_cmd or "-color_range tv" not in route_cmd or "-color_trc bt709" not in route_cmd or "-colorspace bt709" not in route_cmd:
            raise ValueError("R21 PQ-to-SDR Overlay production graph/VUI differs")
        if expected in R22_HLG_OVERLAY:
            wanted = "pc" if expected.endswith("-pc-overlay") else "tv"
            tag = "setparams=range=" + wanted + ":color_primaries=bt2020:color_trc=arib-std-b67:colorspace=bt2020nc"
            if tag not in route_cmd or source is None or video(source).get("color_transfer") != "arib-std-b67" or video(source).get("color_range") != wanted:
                raise ValueError("R22 HLG input signal/production graph differs")
            return "R22_HDR_HLG_TO_SDR_OVERLAY"
        return "R21_HDR_PQ_TO_SDR_OVERLAY"
    if expected in R21_AI_OVERLAY:
        route_cmd = cmd.replace('"', '')
        # R21 is the ordinary two-input S4 Overlay route: libplacebo composes
        # the P010 picture and RGBA border on Vulkan before the CUDA upload.
        # overlay_vulkan belongs to the separate Expand Canvas graph.
        if ("hwupload=derive_device=cuda" not in route_cmd or
                "libplacebo=inputs=2:" not in route_cmd or "overlay_vulkan=" in route_cmd):
            raise ValueError("R21 NVEncC AI S4 Classic Overlay production graph absent")
        wanted_range="pc" if expected.endswith("-pc-overlay") else "tv"
        if "-color_range "+wanted_range not in route_cmd or "-color_trc bt709" not in route_cmd or "-colorspace bt709" not in route_cmd:
            raise ValueError("R21 NVEncC AI output VUI differs")
        return "R21_NVENC_AI_S4_OVERLAY_"+wanted_range.upper()
    if expected.startswith("plate-") and "blend_vulkan" not in cmd:
        raise ValueError("actual Plate filter absent")
    direct = "hwupload=derive_device=cuda" in cmd
    if expected in R09_HDR:
        v=video(source)
        if "[RL R09] pre-encode actual prepared graph PASS: "+expected not in log:
            raise ValueError("R09 actual preparation gate missing")
        if "tonemap=" in cmd or "lut_type=normalized" in cmd or "__FGS_G05D_" in cmd:
            raise ValueError("R09 HDR algorithm changed")
        if "-plate" in expected:
            stamp=",select='isnan(prev_selected_pts)+gt(pts,prev_selected_pts)',setparams=range="+v["color_range"]+":color_primaries=bt2020:color_trc="+v["color_transfer"]+":colorspace=bt2020nc,hwupload=derive_device=cuda"
            lut=expected.endswith("-lut")
            if not direct or stamp not in cmd or "blend_vulkan=all_mode=overlay" not in cmd or "-pix_fmt" in cmd or "disable_multiplane=1,disable_host_image_copy=1" not in cmd or ("lut3d=" in cmd)!=lut or (lut and "w=1280:h=720" not in cmd):
                raise ValueError("R09 actual HDR Plate direct route differs")
            return "R09_HDR_PLATE_DIRECT"+("_RESIZE_LUT" if lut else "")
        if direct or "[seedsrc]scale=2560:1440:flags=neighbor,format=yuv420p,lutyuv=y=128:u=128:v=128,noise=" not in cmd or "[yout][ub][vb]mergeplanes=" not in cmd or "-pix_fmt" not in cmd:
            raise ValueError("R09 actual HDR seed route differs")
        return "R09_HDR_FUSED_"+("AV1" if expected.startswith("r09-av1") else "HEVC")
    if expected in R04_DIGITAL:
        fruc=expected.endswith("-fruc")
        hook=cmd.find("custom_shader_path=__FGS_G05D_")
        cuda=cmd.find("hwupload=derive_device=cuda")
        grade=expected in {"r04-hevc-grade","r04-av1-grade-cpu","r04-av1-hdr-grade-cpu","r04-av1-hdr-resize-grade-cpu"}
        gpu_av1_grade=expected in {"r04-av1-grade-gpu-fruc","r04-av1-hdr-grade-gpu-fruc","r04-av1-hdr-resize-grade-gpu-fruc","r04-av1-hdr-resize-grade-crop-gpu-fruc","r04-av1-hdr-grade-standalone-crop-gpu-fruc","r04-av1-hdr-grade-bars-sub-gpu-fruc"}
        resized="-resize-" in expected
        standalone_crop=expected=="r04-av1-hdr-grade-standalone-crop-gpu-fruc"
        crop_filter=",crop=w=1904:h=1056:x=8:y=12:exact=1" if standalone_crop else ""
        grain_tail="hwdownload,format=p010le,format=yuv420p"+crop_filter+",hwupload,libplacebo=format=p010le:"
        hdr_grade=expected=="r04-hdr-grade-fruc"
        av1=expected.startswith("r04-av1")
        lut=cmd.find("lut3d=")
        normalized=cmd.find("lut_type=normalized")
        tone=cmd.find("libplacebo=tonemapping=hable:")
        if hdr_grade and (not 0<=tone<cmd.find("fruc_vulkan=")<normalized<hook or "_CC_" not in cmd or not cmd.rstrip().rstrip('"').endswith("_G_SDR_Hable.mkv") or "[Color grade] 33³ composed LUT" not in log or "sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL" not in cmd or "hwdownload,format=p010le,format=yuv420p,hwupload,libplacebo=format=p010le:" not in cmd):
            raise ValueError("R04 actual HDR GPU grade graph differs")
        hdr_av1=expected.startswith("r04-av1-hdr")
        source_grade=video(source) if source is not None and not hdr_av1 and not hdr_grade and (grade or gpu_av1_grade) else None
        defaults=sdr_grade_defaults(source_grade,allow_pc=True) if source_grade is not None else ""
        grade_range=sdr_grade_range(source_grade) if source_grade is not None else "tv"
        if grade_range=="pc":
            if "-color_range pc" not in cmd.replace('"','') or "[RL R06e] PC actual frame signal PASS:" not in log:
                raise ValueError("PC actual frame range proof or encoder tags missing")
            if gpu_av1_grade and "lut_type=normalized:format=p010le:colorspace=bt709:range=full" not in cmd:
                raise ValueError("PC normalized LUT range differs")
        if defaults and ("[0:v:0]"+defaults not in cmd or "[SDR defaults] missing/unknown:" not in log):
            raise ValueError("Missing source defaults before conversion or diagnostic")
        gpu_entry="format=yuv420p,settb=expr=1/1000,"+("setparams=range="+("full" if grade_range=="pc" else "limited")+":color_primaries=bt709:color_trc=bt709:colorspace=bt709," if defaults else "")+"format=p010le,"
        if expected=="r04-av1-hdr-grade-bars-sub-gpu-fruc":
            import re
            bars="format=yuv420p,drawbox=x=0:y=0:w=iw:h=80:color=black:t=fill,drawbox=x=0:y=1000:w=iw:h=80:color=black:t=fill"
            match=re.search(re.escape(bars)+r",format=yuv420p10le,subtitles=filename='(?:__FGSUB_|__FGS_SUB_)[0-9a-f]{32}\.ass',format=p010le,format=yuv420p,hwupload,libplacebo=format=p010le:",cmd)
            if not match or not normalized<match.start()<hook or "drawbox=" in cmd[hook:]:
                raise ValueError("AV1 pre-grain bars/subtitles order differs")
            grain_tail="hwdownload,format=p010le,"+match.group(0)
        if hdr_av1:
            tone_at=tone if fruc else cmd.find("tonemap=tonemap=mobius")
            delete=cmd.find("sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL")
            scale=cmd.find("libplacebo=w=1280:h=720")
            if resized and (not delete<scale<(lut if grade else normalized) or (fruc and not cmd.find("fruc_vulkan=")<scale) or "setsar=1" not in cmd):
                raise ValueError("AV1 resized grade geometry/order differs")
            if expected=="r04-av1-hdr-resize-grade-crop-gpu-fruc":
                crop=cmd.find("format=yuv444p10le,crop=w=1264:h=696:x=7:y=11:exact=1,format=yuv420p10le")
                if not scale<crop<normalized or "drawbox=" in cmd:
                    raise ValueError("AV1 post-resize crop/chroma order differs")
            if standalone_crop and (not normalized<cmd.find(crop_filter)<hook or scale>=0 or "drawbox=" in cmd):
                raise ValueError("AV1 standalone crop must follow LUT and 8-bit conversion")
            if not 0<=tone_at<delete<hook or (grade and not delete<lut<hook) or (fruc and not delete<cmd.find("fruc_vulkan=")<hook) or ("hwupload=derive_device=cuda,setpts=PTS-STARTPTS"+("" if fruc else ",setpts=PTS-STARTPTS")+"[vout]") not in cmd:
                raise ValueError("AV1 merged HDR tone/clock differs")
        if gpu_av1_grade and (not 0<=cmd.find("fruc_vulkan=")<normalized<hook or grain_tail not in cmd or "[Color grade] 33³ composed LUT" not in log):
            raise ValueError("AV1 actual GPU grade graph differs")
        if not hdr_grade and not gpu_av1_grade and normalized>=0:
            raise ValueError("unexpected R04 normalized LUT")
        if av1 and ("-f ivf" not in cmd.replace('"','') or "-highbitdepth" not in cmd or (fruc and ("-enc_time_base:v" not in cmd or "passthrough" not in cmd or ("format=yuv420p,settb=expr=1/1000,format=yuv420p10le," if resized else gpu_entry if gpu_av1_grade else "format=yuv420p,settb=expr=1/1000,format=yuv420p,hwupload,libplacebo=format=p010le:") not in cmd)) or (not fruc and "setpts=PTS-STARTPTS[vout]" not in cmd)):
            raise ValueError("AV1 IVF/timeline contract differs")
        if grade and (not 0<=lut<hook or "interp=tetrahedral" not in cmd or "lut_type=normalized" in cmd or (not av1 and "_CC_" not in cmd) or "[Color grade] 33³ composed LUT" not in log):
            raise ValueError("R04 actual CPU LUT/grade prefix differs")
        if not grade and lut>=0:
            raise ValueError("unexpected R04 LUT")
        if ("[RL R04] pre-encode actual prepared graph PASS: "+expected not in log or hook<0 or cuda<=hook or
            ("fruc_vulkan=" in cmd)!=fruc or ("scale_cuda=format=nv12" in cmd)!=expected.startswith("r04-h264") or
            "disable_multiplane=1,disable_host_image_copy=1" not in cmd or "-pix_fmt" in cmd or
            "hwdownload" in cmd[hook:] or (fruc and not 0<=cmd.find("fruc_vulkan=")<hook)):
            raise ValueError("R04 actual digital route differs")
        return "R04_DIGITAL_"+("AV1" if av1 else "H264" if expected.startswith("r04-h264") else "HEVC")+("_FRUC" if fruc else "")+("_HDR_GPU_GRADE" if hdr_grade else "_GPU_GRADE" if gpu_av1_grade else "_GRADE" if grade else "")+("_HDR_SDR" if hdr_av1 else "")+("_RESIZE" if resized else "")+("_CROP" if "-crop-" in expected else "")+("_BARS_SUB" if expected=="r04-av1-hdr-grade-bars-sub-gpu-fruc" else "")+"_DIRECT"
    if expected in R03_GRADE:
        fruc=expected=="r03-fruc-grade"
        if ("[RL R03] pre-encode actual prepared graph PASS: "+expected not in log or
            "[Color grade] 33³ composed LUT" not in log or "_CC_" not in cmd or
            not direct or "blend_vulkan" not in cmd or "lut_type=normalized" not in cmd or
            "lut3d=" in cmd or ("fruc_vulkan=" in cmd)!=fruc or
            "libplacebo=w=1280:h=720" not in cmd or
            (not fruc and "tonemap=tonemap=mobius" not in cmd)):
            raise ValueError("R03 actual grade route differs")
        return "R03_FRUC_GRADE_DIRECT" if fruc else "R03_CPU_TONE_GRADE_DIRECT"
    if expected == "plate-direct" and not direct:
        raise ValueError("actual Plate direct route absent")
    if expected == "plate-existing" and direct:
        raise ValueError("baseline unexpectedly used direct route")
    if expected.startswith("hdr-"):
        want_direct = expected == "hdr-direct"
        if direct != want_direct or ("hwdownload" in cmd) == want_direct or "libplacebo=tonemapping=spline:" not in cmd or ("disable_multiplane=1,disable_host_image_copy=1" in cmd) != want_direct or "color_trc=bt709:range=tv:format=p010le:" not in cmd:
            raise ValueError("actual HDR route differs")
        return "HDR_VULKAN_CUDA_DIRECT" if direct else "HDR_VULKAN_DOWNLOAD_EXISTING"
    if expected.startswith("lut-"):
        gpu = "lut_type=normalized" in cmd
        cpu = "lut3d=" in cmd
        combined = expected.startswith("lut-plate-")
        want_gpu = expected.endswith("-gpu")
        if direct != want_gpu or ("blend_vulkan" in cmd) != combined or (want_gpu and (not gpu or cpu)) or (not want_gpu and (not cpu or gpu)):
            raise ValueError("actual LUT/Plate route differs")
        if not combined and want_gpu and ("hwdownload" in cmd or "-pix_fmt" in cmd or "disable_multiplane=1,disable_host_image_copy=1" not in cmd):
            raise ValueError("actual A13 standalone LUT transport differs")
        return ("GPU_NORMALIZED_PLATE_DIRECT" if gpu else "CPU_TETRAHEDRAL_PLATE_EXISTING") if combined else ("GPU_NORMALIZED_DIRECT" if gpu else "CPU_TETRAHEDRAL")
    return "VULKAN_CUDA_DIRECT" if direct else "EXISTING"


def actual_r10_route(log,route):
    import re
    encoder="libx264" if route.startswith("r10-x264") else "h264_nvenc" if route.startswith("r10-h264") else "hevc_nvenc"
    commands = actual_encoder_commands(log, encoder)
    if len(commands)!=1 or "[RL R10] pre-encode actual prepared graph PASS: "+route not in log:
        raise ValueError("R10 actual command/observer absent")
    cmd=commands[0]
    guard=",select='isnan(prev_selected_pts)+gt(pts,prev_selected_pts)'"
    blend="[basevk][grainvk]blend_vulkan=all_mode=overlay:all_opacity="
    b=cmd.find(blend);g=cmd.find(guard)
    direct=route in {"r10-hevc-plate","r10-hevc-plate-lut","r10-hevc-plate-fruc","r10-hevc-plate-vfr"}
    if b<0 or g<0 or g!=cmd.find(",",b) or cmd.count(guard)!=1 or ("hwupload=derive_device=cuda" in cmd)!=direct or ("fruc_vulkan=" in cmd)!=route.endswith("-fruc") or ("lut_type=normalized" in cmd)!=route.endswith("-lut") or ("bwdif_cuda=" in cmd)!=route.endswith("-field"):
        raise ValueError("R10 actual Plate boundary/transport differs")
    if not direct and not cmd[g:].startswith(guard+",hwdownload,format=p010le"):
        raise ValueError("R10 download tail differs")
    if route.endswith("-hdr") and ("tonemap=" in cmd or "arib-std-b67" not in cmd or "bt2020nc" not in cmd):
        raise ValueError("R10 HDR signal differs")
    if any(int(v)!=0 for v in re.findall(r"\b(?:dup|drop|dup_frames|drop_frames)\s*=\s*(\d+)",log)):
        raise ValueError("R10 FFmpeg reported duplicate/dropped frames")
    return route.upper().replace("-","_")

def r07_actual_hwd(log, graph_marker="custom_shader_path=__FGS_G05D_", expected_frames=None):
    """Require hardware selection from the real encode process, not the preflight."""
    import re
    selected = re.findall(r"^\[RL R07\] bound backend=(cuda|d3d11va);", log, re.M)
    if len(selected) != 1 or "[RL R07] actual source injection/remux isolation PASS" not in log:
        raise ValueError("R07 missing source-bound backend evidence")
    backend = selected[0]
    lines = log.splitlines()
    commands = [i for i, line in enumerate(lines) if "[Process] args=" in line]
    enc = [i for i in commands if any(v in lines[i] for v in ("av1_nvenc","hevc_nvenc","h264_nvenc")) and graph_marker in lines[i]]
    if len(enc) != 1:
        raise ValueError("R07 real encoder process missing")
    i = enc[0]
    cmd = lines[i].replace('"', '')
    if "-hwaccel "+backend+" -i " not in cmd or "-loglevel debug" not in cmd or "hwaccel_output_format" in cmd:
        raise ValueError("R07 actual input decode options differ")
    if any("-hwaccel" in lines[j] for j in commands if j != i):
        raise ValueError("R07 unexpected HWD on another process")
    end = next((j for j in range(i+1,len(lines)) if "[Process] exit=" in lines[j]),None)
    if end is None or lines[end].strip() != "[Process] exit=0":
        raise ValueError("R07 actual encoder process exit not successful")
    body = "\n".join(lines[i+1:end])
    # Stream-info probing precedes the actual source decoder thread.
    marker = re.search(r"\[vist#0:0/[^\n]+\] \[dec:[^\n]+\] Starting thread",body)
    if not marker:
        raise ValueError("R07 actual source decoder thread not found")
    body = body[marker.end():]
    formats = re.findall(r"Format (\w+) chosen by get_format", body, re.I)
    wanted = "cuda" if backend == "cuda" else "d3d11"
    if not formats or any(v.lower()!=wanted for v in formats):
        raise ValueError("R07 actual decoder hardware selection absent or changed: "+repr(formats))
    if backend=="cuda" and not re.search(r"Format cuda requires hwaccel \w+_nvdec initialisation",body,re.I):
        raise ValueError("R07 actual NVDEC initialization absent")
    if backend=="d3d11va" and not re.search(r"Format d3d11 requires hwaccel \w+_d3d11va2 initialisation",body,re.I):
        raise ValueError("R07 actual D3D11VA initialization absent")
    counts=re.findall(r"Input stream #0:0 \(video\):.*?(\d+) frames decoded; (\d+) decode errors",body)
    if len(counts)!=1 or int(counts[0][0])<=0 or int(counts[0][1])!=0:
        raise ValueError("R07 missing successful full decode counts")
    if expected_frames is not None and int(counts[0][0])!=expected_frames:
        raise ValueError("R17 actual source decode count differs")
    if not re.search(r"graph 0 input from stream 0:0.*?pixfmt:(?:nv12|yuv420p|p010le|yuv420p10le)\b",body):
        raise ValueError("R07 CPU frame graph input not established")
    if re.search(r"Failed setup for format|hardware accelerator failed|hwaccel initialisation returned error",body,re.I):
        raise ValueError("R07 actual decoder hardware setup failed")
    return backend


def locate_ffmpeg(explicit):
    if explicit is not None:
        return explicit.resolve(strict=True)
    if STABLE.is_file():
        return STABLE
    cfg = FGS / "FilmGrain_Config.ini"
    if cfg.is_file():
        for line in cfg.read_text(encoding="utf-8-sig", errors="replace").splitlines():
            key, sep, value = line.partition("=")
            if sep and key.strip().upper() == "FFMPEG_DIR":
                candidate = Path(value.strip().strip('"')) / "ffmpeg.exe"
                if candidate.is_file():
                    return candidate
    raise FileNotFoundError("Stable FFmpeg not found; pass --ffmpeg explicitly")


def validate_av1_grade_name(name, route):
    if route in R10_PLATE:
        encoder="_X264_" if route.startswith("r10-x264") else "_H264_NVENC_" if route.startswith("r10-h264") else "_HEVC_"
        if encoder not in name or "_FG_" not in name or "_STR80" not in name or (route.endswith("-lut") and not name.endswith("_G.mkv")) or (route.endswith("-fruc") and "_FRUC" not in name) or (route.endswith("-field") and "_DI_BWC" not in name) or "_SDR_" in name or not name.endswith(".mkv"):
            raise ValueError("R10 output naming differs")
    if route.startswith(("r04-av1-grade-","r04-av1-hdr-grade-","r04-av1-hdr-resize-grade-")):
        cpu=route.endswith("-cpu")
        hdr=route.startswith("r04-av1-hdr")
        suffix=("_C_SDR_Mobius" if cpu else "_G_SDR_Hable") if hdr else ("_C" if cpu else "_G")
        if route=="r04-av1-hdr-grade-bars-sub-gpu-fruc":
            suffix+="_SUB"
        if "_CC_" not in name or not name.endswith(suffix+".mkv"):
            raise ValueError("AV1 final LUT route name differs")


def stage_r21_border_assets(exe, root):
    source = exe.parent / "Utils" / "_FilmBorders"
    target = root / "Utils" / "_FilmBorders"
    png = source / "cinema35_dark_1920x1080.png"
    raw = source / "cinema35_dark_1920x1080_rgba.raw"
    archive = source / "cinema35_dark_1920x1080_rgba.raw.gz"
    if not png.is_file():
        raise FileNotFoundError("R21 Dark film border PNG missing beside the test EXE")
    target.mkdir(parents=True, exist_ok=True)
    shutil.copy2(png, target / png.name)
    if raw.is_file():
        shutil.copy2(raw, target / raw.name)
    elif archive.is_file():
        with gzip.open(archive, "rb") as src, open(target / raw.name, "wb") as dst:
            shutil.copyfileobj(src, dst)
    else:
        raise FileNotFoundError("R21 Dark film border RGBA texture missing")
    if (target / raw.name).stat().st_size != 1920 * 1080 * 4:
        raise ValueError("R21 Dark film border RGBA texture size mismatch")


def cleanup_failed_root(root, summary):
    # A successful encoder/remux is valuable evidence even if subsequent
    # naming, probe, packet or hash validation fails. Never discard it.
    if root is not None and root.is_dir() and summary.get("process",{}).get("status")!="PASS":
        try:
            shutil.rmtree(root)
        except OSError as cleanup:
            summary["cleanup_error"]=repr(cleanup)


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--exe", type=Path, required=True)
    ap.add_argument("--source", type=Path, required=True, help="Existing <=12s 1080p SDR sample; no whole library scan")
    ap.add_argument("--ffmpeg", type=Path)
    ap.add_argument("--plate", type=Path)
    ap.add_argument("--lut", type=Path)
    ap.add_argument("--out", type=Path, default=Path.cwd() / "RouteBenchmarkResults")
    ap.add_argument("--expect-route", choices=["any", "plate-direct", "plate-existing", "lut-cpu", "lut-gpu", "lut-plate-cpu", "lut-plate-gpu", "hdr-existing", "hdr-direct", *sorted(R21_HDR_OVERLAY | R21_AI_OVERLAY | R03_GRADE | R04_DIGITAL | R09_HDR | R10_PLATE)], default="any")
    ap.add_argument("--run", action="store_true", help="Explicit authorization for ONE hardware smoke case")
    a = ap.parse_args()
    if not a.run:
        print("NOT_RUN: use --run for one isolated GPU smoke case")
        return 0
    folder = a.out.resolve() / ("Results_RL_R00b_" + uuid.uuid4().hex[:12])
    folder.mkdir(parents=True, exist_ok=False)
    summary = {"schema": 1, "case_id": "RL-R00b-SMOKE", "status": "FAIL",
               "gpu": "NOT_RUN", "visual": "NOT_RUN", "cache": "disabled"}
    cancel = threading.Event()
    root = None
    try:
        exe, source = a.exe.resolve(strict=True), a.source.resolve(strict=True)
        ffmpeg = locate_ffmpeg(a.ffmpeg)
        ffprobe = ffmpeg.with_name("ffprobe.exe").resolve(strict=True)
        plate = a.plate.resolve(strict=True) if a.plate else None
        lut = a.lut.resolve(strict=True) if a.lut else None
        before = probe(source, ffprobe)
        r03=a.expect_route in R03_GRADE
        r04=a.expect_route in R04_DIGITAL
        hdr_digital=a.expect_route=="r04-hdr-grade-fruc" or a.expect_route.startswith("r04-av1-hdr")
        grade_digital=a.expect_route in {"r04-hevc-grade","r04-hdr-grade-fruc","r04-av1-grade-cpu","r04-av1-grade-gpu-fruc","r04-av1-hdr-grade-cpu","r04-av1-hdr-grade-gpu-fruc","r04-av1-hdr-resize-grade-cpu","r04-av1-hdr-resize-grade-gpu-fruc","r04-av1-hdr-resize-grade-crop-gpu-fruc","r04-av1-hdr-grade-standalone-crop-gpu-fruc","r04-av1-hdr-grade-bars-sub-gpu-fruc"}
        if r04 and (plate or bool(lut)!=grade_digital):
            raise ValueError("R04 digital asset mismatch")
        if grade_digital and not hdr_digital:
            sdr_grade_defaults(video(before),allow_pc=True)
        r09=a.expect_route in R09_HDR
        r10=a.expect_route in R10_PLATE
        r10_hdr=r10 and a.expect_route.endswith("-hdr")
        r10_field=r10 and a.expect_route.endswith("-field")
        hdr = r10_hdr or r09 or r03 or hdr_digital or a.expect_route.startswith("hdr-")
        if r10:
            v=video(before)
            if not plate or bool(lut)!=a.expect_route.endswith("-lut") or (v["width"],v["height"])!=(1920,1080):
                raise ValueError("R10 asset mismatch")
            if r10_field and (v.get("field_order") not in {"tt","tb","bt","bb"} or Fraction(v["avg_frame_rate"])!=25 or not 0<float(before["format"]["duration"])<=12):
                raise ValueError("R10 field source mismatch")
        r16_source601 = a.expect_route == "lut-gpu" and video(before).get("color_space") in ("smpte170m", "bt470bg")
        if not r16_source601 and not r10_field and not short_sample(before, hdr):
            raise ValueError("Smoke requires a short progressive 1080p asset of the expected HDR/SDR class; test scope only")
        if hdr_digital:
            v=video(before)
            if (v["width"],v["height"])!=(1920,1080) or v.get("color_transfer")!="arib-std-b67" or v.get("color_range")!="tv" or v.get("color_space")!="bt2020nc" or v.get("color_primaries")!="bt2020" or Fraction(v["avg_frame_rate"])!=50:
                raise ValueError("R04 HDR grade requires explicit 1080p50 HLG BT.2020 TV")
        if r09:
            v=video(before)
            if (v["width"],v["height"])!=(1920,1080) or v.get("pix_fmt") not in {"yuv420p10le","p010le"} or v.get("color_transfer")!="arib-std-b67" or v.get("color_range")!="tv" or v.get("color_space")!="bt2020nc" or v.get("color_primaries")!="bt2020" or Fraction(v["avg_frame_rate"])!=50 or known_sar(v)!=1:
                raise ValueError("R09 requires progressive 1080p50 10-bit HLG TV BT.2020 SAR1:1")
            if bool(plate)!=("-plate" in a.expect_route) or bool(lut)!=a.expect_route.endswith("-lut"):
                raise ValueError("R09 asset mismatch")
        if hdr and not r03 and not hdr_digital and not r09 and not r10 and (plate or lut):
            raise ValueError("R01h first smoke excludes Plate and LUT")
        if r03:
            v=video(before)
            if not plate or not lut or (v["width"],v["height"])!=(1920,1080) or v.get("color_transfer")!="arib-std-b67" or v.get("color_range")!="tv" or Fraction(v["avg_frame_rate"])!=50 or known_sar(v)!=1:
                raise ValueError("R03 requires 1080p50 HLG TV SAR1:1 and both assets")
            # Header-only Plate geometry check; do not decode the entire Plate.
            pp=subprocess.run([str(ffprobe),"-v","error","-select_streams","v:0","-show_entries","stream=width,height","-of","json",str(plate)],capture_output=True,timeout=30,check=True)
            pv=json.loads(pp.stdout)["streams"][0]
            if (pv["width"],pv["height"])!=(1920,1080):
                raise ValueError("R03 Plate geometry mismatch")
        root = folder / "isolated & ( ) ^ % !"
        root.mkdir()
        inp = root / source.name
        shutil.copy2(source, inp)
        if a.expect_route in (R21_HDR_OVERLAY | R21_AI_OVERLAY):
            stage_r21_border_assets(exe, root)
        summary["expect_route"] = a.expect_route
        if a.expect_route.startswith("plate-") and not plate:
            raise ValueError("Plate expectation requires --plate")
        if a.expect_route.startswith("lut-") and (not lut or bool(plate) != a.expect_route.startswith("lut-plate-")):
            raise ValueError("LUT expectation requires matching LUT/Plate assets")
        summary.update(source_sha256=rb.sha256(inp), exe_sha256=rb.sha256(exe),
                       ffmpeg_sha256=rb.sha256(ffmpeg), ffprobe_sha256=rb.sha256(ffprobe),
                       plate_sha256=rb.sha256(plate) if plate else None, lut_sha256=rb.sha256(lut) if lut else None)
        (folder / "source_probe.json").write_text(json.dumps(before, indent=2), encoding="utf-8")
        args = [rb.powershell_path(), "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass",
                "-File", rb.HERE / "Run_RuntimeAdapter.ps1", "-Exe", exe,
                "-Root", root, "-InputFile", inp, "-Ffmpeg", ffmpeg, "-ExpectRoute", a.expect_route]
        if plate:
            args += ["-Plate", plate]
        if lut:
            args += ["-Lut", lut]
        summary["gpu"] = "ATTEMPTED"
        row = rb.run_process(args, root, folder / "runtime.log", 600, cancel)
        summary["process"] = row
        if row["status"] != "PASS":
            raise RuntimeError("adapter failed; inspect runtime.log")
        outputs = list((root / "output").glob("*.mkv"))
        if len(outputs) != 1:
            raise ValueError("expected one isolated MKV")
        summary["output"] = str(outputs[0])
        summary["output_sha256"] = rb.sha256(outputs[0])
        validate_av1_grade_name(outputs[0].name,a.expect_route)
        after = probe(outputs[0], ffprobe)
        (folder / "output_probe.json").write_text(json.dumps(after, indent=2), encoding="utf-8")
        summary["checks"] = verify(before, after, hdr and not r09 and not r10_hdr, a.expect_route)
        cadence_check=r03 or (r04 and a.expect_route.endswith("-fruc")) or (r10 and a.expect_route.endswith(("-fruc","-field"))) or a.expect_route in R21_AI_OVERLAY
        packet_check=verify_r03_packets if cadence_check else verify_packets
        packet_args=[before, after, packets(inp, ffprobe), packets(outputs[0], ffprobe)]
        if cadence_check:packet_args.append(a.expect_route)
        summary["checks"].update(packet_check(*packet_args))
        runtime_log = (folder / "runtime.log").read_text(encoding="utf-8", errors="replace")
        summary["actual_route"] = actual_route(runtime_log, a.expect_route, before)
        hwd_selection=os.environ.get("FGS_RL_R07_HWD_PRODUCTION")
        hwd_production=hwd_selection in {"1","d3d11va"}
        hwd_diagnostic=os.environ.get("FGS_RL_R07_HWD_DIAGNOSTIC")
        if hwd_production or hwd_diagnostic in {"1","d3d11va"}:
            if a.expect_route not in {"r04-av1","r04-hevc","r04-av1-fruc","r04-hevc-fruc","r04-h264","r04-h264-fruc","r04-av1-hdr-fruc"}:
                raise ValueError("R07 wrong representative route")
            summary["hwd_backend"] = r07_actual_hwd(runtime_log)
            if hwd_production and (summary["hwd_backend"]!=("d3d11va" if hwd_selection=="d3d11va" else "cuda") or not outputs[0].stem.endswith("_HWD") or "; PRODUCTION preparation" not in runtime_log):
                raise ValueError("R07 production binding/name differs")
            if hwd_diagnostic=="d3d11va" and (summary["hwd_backend"]!="d3d11va" or "; TEST ONLY;" not in runtime_log):
                raise ValueError("R07 D3D11VA diagnostic backend differs")
            summary["actual_route"] += "_HWD" if hwd_production else "_HWD_DIAGNOSTIC"
            summary["test_only"] = not hwd_production or hwd_selection=="d3d11va"
            if hwd_selection=="d3d11va":
                if "[RL R07] TEST-selected D3D11VA; real second preparation and timeline binding" not in runtime_log:
                    raise ValueError("R07 selected-state preparation evidence absent")
                summary["backend_selection"]="test-selected; production preparation"
        if list(root.rglob("__FGS_G05D_*.hook")) or list(root.rglob("__FGS_G04C_*.cube")):
            raise ValueError("shader residue")
        # Preserve sample for visual review outside ZIP; do not upload media automatically.
        summary["output"] = str(outputs[0])
        if a.expect_route.startswith("lut-"):
            sample = root / "lut_sample.mkv"
            sp = video(probe(sample, ffprobe))
            expected_tags = lut_output_tags(video(before), a.expect_route)
            source601 = expected_tags["color_space"] in ("smpte170m", "bt470bg")
            if source601:
                if "[RL R16a] source-domain GPU graph and four-frame CPU reference PASS" not in runtime_log:
                    raise ValueError("R16a source-domain observer missing")
                if not outputs[0].stem.endswith("_G") or "_LUT_" not in outputs[0].stem or "_FG_" in outputs[0].stem:
                    raise ValueError("R16a final GPU LUT name differs")
                ref = root / "lut_cpu_reference.mkv"
                rv = video(probe(ref, ffprobe))
                if rv.get("nb_read_frames") != "4" or rv.get("pix_fmt") != "yuv420p10le" or any(rv.get(k) != v for k,v in expected_tags.items()):
                    raise ValueError("CPU reference format or labels differ")
                summary["lut_cpu_reference"] = str(ref)
                summary["lut_cpu_reference_sha256"] = rb.sha256(ref)
                summary["lut_reference_tags"] = expected_tags
            if any(video(after).get(k)!=v for k,v in expected_tags.items()):
                raise ValueError("actual encoded LUT output color tags differ")
            if any(video(before).get(k) in (None,"","unknown","unspecified") for k in expected_tags) and "[SDR defaults] missing/unknown:" not in (folder / "runtime.log").read_text(encoding="utf-8",errors="replace"):
                raise ValueError("missing SDR interpretation log")
            if sp.get("nb_read_frames") != "4" or any(sp.get(k)!=v for k,v in expected_tags.items()) or sp.get("pix_fmt") != "yuv420p10le":
                raise ValueError("pre-encode sample format/labels differ")
            source_sar = known_sar(video(before))
            if source_sar is not None and known_sar(sp) != source_sar:
                raise ValueError("pre-encode sample SAR differs")
            summary["lut_sample_sar"] = sp.get("sample_aspect_ratio")
            summary["lut_sample"] = str(sample)
            summary["lut_sample_sha256"] = rb.sha256(sample)
        summary["status"] = "PASS"
        summary["gpu"] = "PASS"
    except (Exception, KeyboardInterrupt) as exc:
        cancel.set()
        summary["error"] = repr(exc)
        cleanup_failed_root(root,summary)
    finally:
        print("Results:", rb.package(folder, summary))
    return 0 if summary["status"] == "PASS" else 1


if __name__ == "__main__":
    sys.exit(main())
