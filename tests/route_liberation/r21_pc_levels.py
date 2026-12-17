#!/usr/bin/env python3
"""RL-R21 real-output pixel-level checks for PQ->SDR Overlay and SDR NVEncC AI Overlay."""
import argparse
import array
import math
import hashlib
import json
import os
from pathlib import Path
from fractions import Fraction
import shutil
import subprocess
import sys
import uuid
import zipfile

WIDTH, HEIGHT, FPS, DURATION = 1920, 1080, 24, 2
PATCH_X, PATCH_WIDTH = 160, 200
PATCH_Y0, PATCH_Y1, PATCH_INSET = 160, 920, 30
PQ_NITS = [0.0, 0.1, 1.0, 10.0, 50.0, 203.0, 1000.0, 10000.0]
SDR_FULL_CODES = [0, 8, 32, 64, 128, 192, 240, 255]
PNG_SHA256 = "921d54afb402c4eb66aa85bdd9343e85455eab885c09fff3b26a5c15f2c830d0"
RAW_GZ_SHA256 = "3248de0f141d8426b646256ebb0ae54840d034ade829fc9e94f1a96749d68540"
RAW_SHA256 = "d51d6f9496c939d6b8b8ab60e5cd96bddc4111497ba7e9d010669b479b781b66"
RAW_BYTES = 8294400
ROUTES = [("hdr-pc-overlay", "hdr", "pc"), ("hdr-tv-overlay", "hdr", "tv"),
          ("r21-ai-pc-overlay", "ai", "pc"), ("r21-ai-tv-overlay", "ai", "tv")]
HLG_ROUTES = [("hdr-hlg-pc-overlay", "hlg", "pc"), ("hdr-hlg-tv-overlay", "hlg", "tv")]
HLG_FULL_CODES = [0, 64, 128, 256, 512, 768, 896, 1023]


def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for block in iter(lambda: f.read(1024 * 1024), b""):
            h.update(block)
    return h.hexdigest()


def pq_oetf(nits):
    m1, m2 = 2610.0 / 16384.0, 2523.0 / 32.0
    c1, c2, c3 = 3424.0 / 4096.0, 2413.0 / 128.0, 2392.0 / 128.0
    linear = max(0.0, min(10000.0, float(nits))) / 10000.0
    power = linear ** m1
    return ((c1 + c2 * power) / (1.0 + c3 * power)) ** m2


def pq_codes(input_range):
    full = [int(round(pq_oetf(n) * 1023.0)) for n in PQ_NITS]
    return full if input_range == "pc" else [64 + int(round(v * 876.0 / 1023.0)) for v in full]


def hdr_codes(kind, input_range):
    if kind == "hdr":
        return pq_codes(input_range)
    if kind != "hlg":
        raise ValueError("unsupported HDR fixture")
    return list(HLG_FULL_CODES) if input_range == "pc" else [64 + int(round(v * 876.0 / 1023.0)) for v in HLG_FULL_CODES]


def sdr_codes(input_range):
    return list(SDR_FULL_CODES) if input_range == "pc" else [16 + int(round(v * 219.0 / 255.0)) for v in SDR_FULL_CODES]


def make_frame(path, bit_depth, patch_codes, background_code, chroma_code):
    if bit_depth == 10:
        y = array.array("H")
        for row in range(HEIGHT):
            y.extend(array.array("H", [background_code]) * WIDTH)
            offset = row * WIDTH
            for i, code in enumerate(patch_codes):
                start = PATCH_X + i * PATCH_WIDTH
                y[offset + start:offset + start + PATCH_WIDTH] = array.array("H", [code]) * PATCH_WIDTH
        c_count = (WIDTH // 2) * (HEIGHT // 2)
        uv = array.array("H", [chroma_code]) * c_count
        with open(path, "wb") as f:
            y.tofile(f)
            uv.tofile(f)
            uv.tofile(f)
    else:
        y = bytearray([background_code]) * (WIDTH * HEIGHT)
        for row in range(HEIGHT):
            offset = row * WIDTH
            for i, code in enumerate(patch_codes):
                start = PATCH_X + i * PATCH_WIDTH
                y[offset + start:offset + start + PATCH_WIDTH] = bytes([code]) * PATCH_WIDTH
        c_count = (WIDTH // 2) * (HEIGHT // 2)
        with open(path, "wb") as f:
            f.write(y)
            f.write(bytes([chroma_code]) * c_count)
            f.write(bytes([chroma_code]) * c_count)


def run_checked(args, log, cwd=None, timeout=180, env=None):
    p = subprocess.run([str(x) for x in args], cwd=str(cwd) if cwd else None, env=env,
                       stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                       text=True, errors="replace", timeout=timeout, shell=False)
    with open(log, "a", encoding="utf-8", newline="\n") as f:
        f.write("\n$ " + subprocess.list2cmdline([str(x) for x in args]) + "\n")
        f.write(p.stdout or "")
        if not (p.stdout or "").endswith("\n"):
            f.write("\n")
    if p.returncode:
        raise RuntimeError("command failed (%d): %s\n%s" % (p.returncode, args[0], (p.stdout or "")[-6000:]))
    return p.stdout


def remux_source_tags(ffmpeg, source, tags, log, cwd):
    tagged = source.with_name(source.stem + "_tagged" + source.suffix)
    run_checked([ffmpeg, "-hide_banner", "-loglevel", "error", "-y",
                 "-i", source, "-map", "0:v:0", "-c:v", "copy"] + tags + [tagged], log, cwd)
    tagged.replace(source)


def repeat_raw_frame(path, frame_count):
    frame = Path(path).read_bytes()
    with open(path, "wb") as f:
        for _ in range(frame_count):
            f.write(frame)


def make_source(ffmpeg, case_root, kind, input_range, log):
    hdr = kind in ("hdr", "hlg")
    bit_depth = 10 if hdr else 8
    pix_fmt = "yuv420p10le" if hdr else "yuv420p"
    codes = hdr_codes(kind, input_range) if hdr else sdr_codes(input_range)
    background = codes[5] if hdr else (128 if input_range == "pc" else 126)
    raw = case_root / "source_frame.yuv"
    source = case_root / "input.mkv"
    frame_count = FPS * DURATION
    make_frame(raw, bit_depth, codes, background, 512 if hdr else 128)
    repeat_raw_frame(raw, frame_count)
    tags = ["-color_range", input_range,
            "-color_primaries", "bt2020" if hdr else "bt709",
            "-color_trc", "arib-std-b67" if kind == "hlg" else "smpte2084" if hdr else "bt709",
            "-colorspace", "bt2020nc" if hdr else "bt709"]
    # Encode the repeated raw frames once. Stream-copy looping a one-frame Matroska
    # packet repeats its rounded 41 ms packet duration and creates a false 42 ms CFR.
    # A single rawvideo -> FFV1 encode preserves exact pixels and the real 24 fps PTS.
    run_checked([ffmpeg, "-hide_banner", "-loglevel", "error", "-y",
                 "-f", "rawvideo", "-pixel_format", pix_fmt,
                 "-video_size", "%dx%d" % (WIDTH, HEIGHT), "-framerate", str(FPS)] +
                # Rawvideo has no color metadata. Declare all four source tags
                # before input and again on output to prevent implicit swscale conversion.
                tags + ["-i", raw, "-frames:v", str(frame_count), "-c:v", "ffv1",
                        "-level", "3", "-pix_fmt", pix_fmt] + tags + [source], log, case_root)
    # FFV1 encoding preserves pixel data but some FFmpeg builds omit primaries/TRC
    # from Matroska stream metadata. Re-mux losslessly to stamp the declared tags.
    remux_source_tags(ffmpeg, source, tags, log, case_root)
    raw.unlink(missing_ok=True)
    return source


def probe(ffprobe, path, log):
    p = subprocess.run([str(ffprobe), "-v", "error", "-select_streams", "v:0",
                        "-show_entries", "stream=codec_name,width,height,pix_fmt,color_range,color_space,color_primaries,color_transfer,field_order,avg_frame_rate,nb_frames,nb_read_frames",
                        "-of", "json", str(path)], stdout=subprocess.PIPE,
                       stderr=subprocess.PIPE, text=True, errors="replace", timeout=60, shell=False)
    with open(log, "a", encoding="utf-8", newline="\n") as f:
        f.write("\n$ ffprobe " + str(path) + "\n" + (p.stderr or ""))
    if p.returncode:
        raise RuntimeError("ffprobe failed: " + str(path) + "\n" + p.stderr)
    streams = json.loads(p.stdout).get("streams", [])
    if not streams:
        raise RuntimeError("no video stream: " + str(path))
    return streams[0]


def verify_source_timeline(ffprobe, source, log):
    args = [str(ffprobe), "-v", "error", "-select_streams", "v:0",
            "-show_streams", "-show_packets",
            "-show_entries", "stream=time_base:packet=pts_time", "-of", "json", str(source)]
    p = subprocess.run(args, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                       text=True, errors="replace", timeout=60, shell=False)
    with open(log, "a", encoding="utf-8", newline="\n") as f:
        f.write("\n$ " + subprocess.list2cmdline(args) + "\n")
        f.write(p.stdout or "")
        if p.stderr:
            f.write(p.stderr)
    if p.returncode:
        raise RuntimeError("source timeline ffprobe failed: " + p.stderr[-4000:])
    report = json.loads(p.stdout)
    streams, packets = report.get("streams", []), report.get("packets", [])
    if len(streams) != 1 or len(packets) != FPS * DURATION:
        raise ValueError("generated source packet count differs: %d" % len(packets))
    time_base = Fraction(streams[0]["time_base"])
    pts = [Fraction(packet["pts_time"]) for packet in packets if packet.get("pts_time") not in (None, "N/A")]
    if len(pts) != FPS * DURATION or any(b <= a for a, b in zip(pts, pts[1:])):
        raise ValueError("generated source PTS missing, duplicated or non-monotonic")
    max_error = max(abs(actual - Fraction(index, FPS)) for index, actual in enumerate(pts))
    if max_error > time_base:
        raise ValueError("generated source is not %d fps CFR: max relative PTS error %.6fs > time base %.6fs" %
                         (FPS, float(max_error), float(time_base)))
    return {"gate": "PASS", "frames": len(pts), "time_base": str(time_base),
            "max_pts_error_seconds": float(max_error)}


def decode_raw(ffmpeg, source, pix_fmt, frames, out, log):
    run_checked([ffmpeg, "-hide_banner", "-loglevel", "error", "-y", "-i", source,
                 "-map", "0:v:0", "-frames:v", str(frames), "-pix_fmt", pix_fmt,
                 "-fps_mode", "passthrough", "-f", "rawvideo", out], log, out.parent)


def histogram_median(hist):
    total = sum(hist)
    if total <= 0:
        raise ValueError("empty patch")
    target, seen = (total - 1) // 2, 0
    for value, count in enumerate(hist):
        seen += count
        if seen > target:
            return value
    return len(hist) - 1


def source_patch_medians(raw_path, pix_fmt):
    bit_depth = 10 if pix_fmt == "yuv420p10le" else 8
    bps, max_code = (2, 1023) if bit_depth == 10 else (1, 255)
    y_count = WIDTH * HEIGHT
    c_count = (WIDTH // 2) * (HEIGHT // 2)
    frame_bytes = (y_count + 2 * c_count) * bps
    data = Path(raw_path).read_bytes()
    if len(data) != frame_bytes:
        raise ValueError("source fixture decode must contain exactly one frame")
    if bit_depth == 10:
        values = array.array("H")
        values.frombytes(data)
        if sys.byteorder != "little":
            values.byteswap()
    else:
        values = data
    y = values[:y_count]
    medians = []
    for patch in range(8):
        x0 = PATCH_X + patch * PATCH_WIDTH + PATCH_INSET
        x1 = PATCH_X + (patch + 1) * PATCH_WIDTH - PATCH_INSET
        hist = [0] * (max_code + 1)
        for row in range(PATCH_Y0, PATCH_Y1):
            offset = row * WIDTH
            for value in y[offset + x0:offset + x1]:
                hist[int(value)] += 1
        medians.append(histogram_median(hist))
    return medians


def output_patch_rects():
    # R21 uses the validated 1680x990 cinema aperture inside a 1920x1080 output.
    # The source is scaled to 1760x990, center-cropped by 40px, then padded at
    # (120,45). Sample the transformed patch interiors, not their source coords.
    scale = max(1680.0 / WIDTH, 990.0 / HEIGHT)
    scaled_width = int(round(WIDTH * scale))
    crop_x = (scaled_width - 1680.0) / 2.0
    pad_x = (WIDTH - 1680.0) // 2
    pad_y = (HEIGHT - 990.0) // 2
    offset_x = pad_x - crop_x
    rects = []
    for patch in range(8):
        source_x0 = PATCH_X + patch * PATCH_WIDTH + PATCH_INSET
        source_x1 = PATCH_X + (patch + 1) * PATCH_WIDTH - PATCH_INSET
        x0 = int(math.ceil(offset_x + scale * source_x0))
        x1 = int(math.floor(offset_x + scale * source_x1))
        y0 = int(math.ceil(pad_y + scale * PATCH_Y0))
        y1 = int(math.floor(pad_y + scale * PATCH_Y1))
        rects.append((x0, x1, y0, y1))
    return rects


def raw_metrics(raw_path, pix_fmt, frames_to_use=4):
    bit_depth = 10 if pix_fmt == "yuv420p10le" else 8
    bps, max_code = (2, 1023) if bit_depth == 10 else (1, 255)
    y_count = WIDTH * HEIGHT
    c_count = (WIDTH // 2) * (HEIGHT // 2)
    frame_bytes = (y_count + 2 * c_count) * bps
    data = Path(raw_path).read_bytes()
    if not data or len(data) % frame_bytes:
        raise ValueError("raw frame payload size mismatch: " + str(raw_path))
    frame_count = len(data) // frame_bytes
    use_frames = list(range(0, min(frame_count, frames_to_use * 2), 2)) or [0]
    y_min, y_max, u_min, u_max, v_min, v_max = max_code, 0, max_code, 0, max_code, 0
    histograms = [[0] * (max_code + 1) for _ in range(8)]
    patch_min = [max_code] * 8
    patch_max = [0] * 8
    patch_rects = output_patch_rects()
    for frame_index in range(frame_count):
        payload = data[frame_index * frame_bytes:(frame_index + 1) * frame_bytes]
        if bit_depth == 10:
            values = array.array("H")
            values.frombytes(payload)
            if sys.byteorder != "little":
                values.byteswap()
        else:
            values = payload
        y = values[:y_count]
        u = values[y_count:y_count + c_count]
        v = values[y_count + c_count:y_count + 2 * c_count]
        y_min, y_max = min(y_min, min(y)), max(y_max, max(y))
        u_min, u_max = min(u_min, min(u)), max(u_max, max(u))
        v_min, v_max = min(v_min, min(v)), max(v_max, max(v))
        if frame_index not in use_frames:
            continue
        for patch, (x0, x1, y0, y1) in enumerate(patch_rects):
            hist = histograms[patch]
            for row in range(y0, y1):
                offset = row * WIDTH
                values_in_patch = y[offset + x0:offset + x1]
                patch_min[patch] = min(patch_min[patch], min(values_in_patch))
                patch_max[patch] = max(patch_max[patch], max(values_in_patch))
                for value in values_in_patch:
                    hist[int(value)] += 1
    return {"pix_fmt": pix_fmt, "frames": frame_count, "sampled_frames": use_frames,
            "y_min": int(y_min), "y_max": int(y_max), "u_min": int(u_min), "u_max": int(u_max),
            "v_min": int(v_min), "v_max": int(v_max),
            "patch_min": patch_min, "patch_max": patch_max,
            "patch_medians": [histogram_median(h) for h in histograms]}


def expected_source_tags(kind, input_range):
    if kind in ("hdr", "hlg"):
        return (input_range, "bt2020", "arib-std-b67" if kind == "hlg" else "smpte2084", "bt2020nc")
    return (input_range, "bt709", "bt709", "bt709")


def assert_tags(stream, color_range, primaries="bt709", transfer="bt709", matrix="bt709"):
    expected = {"color_range": color_range, "color_primaries": primaries,
                "color_transfer": transfer, "color_space": matrix}
    for key, value in expected.items():
        if stream.get(key) != value:
            raise ValueError("tag mismatch %s: expected %s got %s" % (key, value, stream.get(key)))


def assert_tv_legal(metrics, tolerance=3):
    # Lanczos resampling may ring at sharp synthetic patch edges; global Y min/max
    # remain diagnostic. Gate the flat patch interiors where source levels are known.
    patch_min = metrics.get("patch_min", [])
    patch_max = metrics.get("patch_max", [])
    if len(patch_min) != 8 or len(patch_max) != 8:
        raise ValueError("TV patch-interior luma metrics missing")
    if min(patch_min) < 64 - tolerance or max(patch_max) > 940 + tolerance:
        raise ValueError("TV patch-interior luma outside legal P010 range: %d..%d" %
                         (min(patch_min), max(patch_max)))
    if metrics["u_min"] < 64 - tolerance or metrics["u_max"] > 960 + tolerance:
        raise ValueError("TV U outside legal P010 range: %d..%d" % (metrics["u_min"], metrics["u_max"]))
    if metrics["v_min"] < 64 - tolerance or metrics["v_max"] > 960 + tolerance:
        raise ValueError("TV V outside legal P010 range: %d..%d" % (metrics["v_min"], metrics["v_max"]))


def assert_monotonic(values, tolerance=5):
    for a, b in zip(values, values[1:]):
        if b + tolerance < a:
            raise ValueError("gray patch order is not monotonic: %s" % values)


def max_diff(a, b):
    return max(abs(x - y) for x, y in zip(a, b))


def normalize_patches(values, color_range):
    black, white = (0, 1023) if color_range == "pc" else (64, 940)
    return [(v - black) / float(white - black) for v in values]


def validate_hlg_output(metrics):
    medians = metrics["patch_medians"]
    assert_monotonic(medians)
    assert_tv_legal(metrics)
    if medians[0] > 96 or medians[-1] - medians[0] < 400:
        raise ValueError("HLG tone-mapped patches have incorrect black or collapsed contrast")


def validate_hdr_pair(pc, tv, hlg=False):
    assert_monotonic(pc["patch_medians"])
    assert_monotonic(tv["patch_medians"])
    assert_tv_legal(pc)
    assert_tv_legal(tv)
    delta = max_diff(pc["patch_medians"], tv["patch_medians"])
    if delta > 8:
        raise ValueError("HDR PC/TV equivalent-input output mismatch: max patch delta=%d P010 codes" % delta)
    if hlg:
        validate_hlg_output(pc)
        validate_hlg_output(tv)
    return {"max_patch_delta_p010": delta, "gate": "PASS"}


def validate_ai_pair(pc, tv):
    assert_monotonic(pc["patch_medians"])
    assert_monotonic(tv["patch_medians"])
    if pc["y_min"] < 0 or pc["y_max"] > 1023 or pc["u_min"] < 0 or pc["u_max"] > 1023 or pc["v_min"] < 0 or pc["v_max"] > 1023:
        raise ValueError("PC AI Overlay output outside full P010 range")
    assert_tv_legal(tv)
    black_pc, white_pc = pc["patch_medians"][0], pc["patch_medians"][-1]
    black_tv, white_tv = tv["patch_medians"][0], tv["patch_medians"][-1]
    if black_pc > 32 or white_pc < 991 or abs(black_tv - 64) > 24 or abs(white_tv - 940) > 24:
        raise ValueError("AI Overlay black/white endpoints do not match declared output ranges")
    delta = max_diff(normalize_patches(pc["patch_medians"], "pc"), normalize_patches(tv["patch_medians"], "tv"))
    if delta > 0.04:
        raise ValueError("AI Overlay PC/TV normalized patch mismatch: %.5f" % delta)
    return {"max_patch_delta_normalized": delta, "gate": "PASS"}


def verify_border_assets(package_root):
    folder = package_root / "Utils" / "_FilmBorders"
    png = folder / "cinema35_dark_1920x1080.png"
    archive = folder / "cinema35_dark_1920x1080_rgba.raw.gz"
    raw = folder / "cinema35_dark_1920x1080_rgba.raw"
    if not png.is_file() or sha256(png) != PNG_SHA256:
        raise ValueError("Dark film border PNG missing or SHA256 differs from the accepted FGS asset")
    if not archive.is_file() or sha256(archive) != RAW_GZ_SHA256:
        raise ValueError("Dark film border RAW.GZ missing or SHA256 differs from the accepted FGS asset")
    if raw.is_file() and (raw.stat().st_size != RAW_BYTES or sha256(raw) != RAW_SHA256):
        raise ValueError("Dark film border RAW differs from the accepted FGS asset")


def run_smoke(python, runtime_smoke, exe, ffmpeg, source, case_root, route, nvenc, log):
    smoke_root = case_root / "smoke"
    smoke_root.mkdir()
    env = os.environ.copy()
    if nvenc is None:
        env.pop("FGS_RL_R12_NVENC_DIR", None)
    else:
        env["FGS_RL_R12_NVENC_DIR"] = str(nvenc)
    env["FGS_S4_GPU_BORDER"] = "1" if route.startswith("r21-ai-") else "0"
    env.pop("FGS_S4_GPU_FFMPEG", None)
    args = [python, runtime_smoke, "--exe", exe, "--source", source, "--ffmpeg", ffmpeg,
            "--out", smoke_root, "--expect-route", route, "--run"]
    p = subprocess.run([str(x) for x in args], env=env, stdout=subprocess.PIPE,
                       stderr=subprocess.STDOUT, text=True, errors="replace", timeout=900, shell=False)
    (case_root / "runtime_smoke_console.log").write_text(p.stdout or "", encoding="utf-8")
    with open(log, "a", encoding="utf-8", newline="\n") as f:
        f.write("\n=== %s ===\n%s\n" % (route, p.stdout or ""))
    summaries = sorted(smoke_root.glob("Results_RL_R00b_*/summary.json"))
    if not summaries:
        raise RuntimeError("runtime_smoke did not produce a summary for %s (exit %d)" % (route, p.returncode))
    smoke_summary_path = summaries[-1]
    smoke_summary = json.loads(smoke_summary_path.read_text(encoding="utf-8"))
    if p.returncode or smoke_summary.get("status") != "PASS":
        raise RuntimeError("production smoke failed for %s: %s" % (route, smoke_summary.get("error") or p.stdout[-5000:]))
    output = Path(smoke_summary["output"])
    if not output.is_file():
        raise FileNotFoundError("production output missing: " + str(output))
    local_output = case_root / "output.mkv"
    shutil.copy2(output, local_output)
    folder = smoke_summary_path.parent
    for name in ("runtime.log", "source_probe.json", "output_probe.json"):
        path = folder / name
        if path.is_file():
            shutil.copy2(path, case_root / name)
    shutil.copy2(smoke_summary_path, case_root / "runtime_smoke_summary.json")
    expected_actual = ("R21_NVENC_AI_S4_OVERLAY_" + ("PC" if route.endswith("-pc-overlay") else "TV")) if route.startswith("r21-ai-") else "R21_HDR_PQ_TO_SDR_OVERLAY"
    if route.startswith("hdr-hlg-"):
        expected_actual = "R22_HDR_HLG_TO_SDR_OVERLAY"
    if smoke_summary.get("actual_route") != expected_actual:
        raise ValueError("R21 runtime route identity mismatch: " + repr(smoke_summary.get("actual_route")))
    shutil.rmtree(smoke_root, ignore_errors=True)
    return local_output, smoke_summary


def self_test():
    pc, tv = pq_codes("pc"), pq_codes("tv")
    assert len(pc) == 8 and pc[0] == 0 and pc[-1] == 1023
    assert tv[0] == 64 and tv[-1] == 940 and all(a < b for a, b in zip(pc, pc[1:]))
    assert sdr_codes("pc")[0] == 0 and sdr_codes("pc")[-1] == 255
    assert sdr_codes("tv")[0] == 16 and sdr_codes("tv")[-1] == 235
    assert max_diff([64, 300, 940], [64, 301, 940]) == 1
    assert max_diff(normalize_patches([0, 512, 1023], "pc"), normalize_patches([64, 502, 940], "tv")) < 0.002
    print("PASS R21 synthetic range fixtures and pixel-oracle self-test")


def run(args):
    ffmpeg = Path(args.ffmpeg).resolve()
    ffprobe = ffmpeg.with_name("ffprobe.exe")
    exe = Path(args.exe).resolve()
    hlg_only = getattr(args, "hlg_only", False)
    routes = HLG_ROUTES if hlg_only else ROUTES
    nvenc = None if hlg_only else Path(args.nvenc).resolve()
    package_root = Path(__file__).resolve().parents[2]
    runtime_smoke = Path(__file__).with_name("runtime_smoke.py")
    if not ffmpeg.is_file() or not ffprobe.is_file() or not exe.is_file() or not runtime_smoke.is_file():
        raise FileNotFoundError("FFmpeg, FFprobe, test EXE or runtime_smoke.py is missing")
    if nvenc is not None and not (nvenc / "NVEncC64.exe").is_file():
        raise FileNotFoundError("NVEncC64.exe missing: " + str(nvenc))
    verify_border_assets(package_root)
    out_root = Path(args.out).resolve()
    out_root.mkdir(parents=True, exist_ok=True)
    result_dir = out_root / (("Results_RL_R22b_" if hlg_only else "Results_RL_R21_") + uuid.uuid4().hex[:12])
    result_dir.mkdir(parents=True, exist_ok=False)
    log = result_dir / "run.log"
    summary = {"schema": 1, "label": "RL-R22b HLG PC/TV to SDR Overlay pixel levels" if hlg_only else "RL-R21 PQ PC->SDR Overlay and SDR PC->NVEncC AI Overlay pixel levels",
               "status": "RUNNING", "visual": "NOT_RUN", "gpu": "NOT_STARTED",
               "production_exe_sha256": sha256(exe), "ffmpeg_sha256": sha256(ffmpeg),
               "nvenc_directory": str(nvenc) if nvenc is not None else None, "cases": {}, "error": None}
    try:
        for route, kind, input_range in routes:
            case_root = result_dir / route
            case_root.mkdir()
            source = make_source(str(ffmpeg), case_root, kind, input_range, log)
            source_stream = probe(str(ffprobe), source, log)
            source_timeline = verify_source_timeline(str(ffprobe), source, log)
            expected = expected_source_tags(kind, input_range)
            actual = (source_stream.get("color_range"), source_stream.get("color_primaries"),
                      source_stream.get("color_transfer"), source_stream.get("color_space"))
            if actual != expected or (source_stream.get("width"), source_stream.get("height")) != (WIDTH, HEIGHT):
                raise ValueError("generated input tags/geometry differ for " + route + ": " + repr(actual))
            if source_stream.get("field_order") not in ("progressive", "unknown", ""):
                raise ValueError("generated input is not progressive: " + route)
            source_raw = case_root / "source_decoded.yuv"
            source_pix_fmt = "yuv420p10le" if kind in ("hdr", "hlg") else "yuv420p"
            decode_raw(str(ffmpeg), source, source_pix_fmt, 1, source_raw, log)
            source_codes = source_patch_medians(source_raw, source_pix_fmt)
            expected_codes = hdr_codes(kind, input_range) if kind in ("hdr", "hlg") else sdr_codes(input_range)
            if source_codes != expected_codes:
                raise ValueError("generated input pixel codes differ for " + route +
                                 ": expected " + repr(expected_codes) + " got " + repr(source_codes))
            source_raw.unlink(missing_ok=True)
            summary["cases"][route] = {"status": "SOURCE_PASS", "input": source.name,
                                       "input_sha256": sha256(source), "input_tags": source_stream,
                                       "source_timeline": source_timeline,
                                       "source_pixel_codes": source_codes, "source_pixel_gate": "PASS"}

        summary["gpu"] = "ATTEMPTED"
        for route, kind, input_range in routes:
            case_root = result_dir / route
            if hlg_only and input_range == "tv" and summary["cases"][routes[0][0]]["status"] != "ENCODE_PASS":
                summary["cases"][route].update(status="NOT_RUN", error="PC first-case gate failed")
                continue
            try:
                output, smoke = run_smoke(sys.executable, str(runtime_smoke), str(exe), str(ffmpeg),
                                          str(case_root / "input.mkv"), case_root, route, nvenc, log)
                stream = probe(str(ffprobe), output, log)
                summary["cases"][route].update(status="ENCODE_PASS", output=output.name,
                                               output_sha256=sha256(output), output_tags=stream,
                                               runtime_actual_route=smoke.get("actual_route"),
                                               runtime_checks=smoke.get("checks"))
                raw = case_root / "decoded_output.yuv"
                decode_raw(str(ffmpeg), output, "yuv420p10le", 8, raw, log)
                summary["cases"][route]["pixels"] = raw_metrics(raw, "yuv420p10le")
                raw.unlink(missing_ok=True)
                if hlg_only:
                    assert_tags(stream, "tv")
                    validate_hlg_output(summary["cases"][route]["pixels"])
            except Exception as exc:
                summary["cases"][route].update(status="FAIL", error=repr(exc))
                with open(log, "a", encoding="utf-8", newline="\n") as f:
                    f.write("\nFAIL %s: %r\n" % (route, exc))

        failures = []
        pc_key, tv_key = routes[0][0], routes[1][0]
        transfer_label = "HLG" if hlg_only else "PQ"
        if all(summary["cases"].get(k, {}).get("status") == "ENCODE_PASS" for k in (pc_key, tv_key)):
            try:
                pc = summary["cases"][pc_key]
                tv = summary["cases"][tv_key]
                assert_tags(pc["output_tags"], "tv")
                assert_tags(tv["output_tags"], "tv")
                pc["pixel_gate"] = validate_hdr_pair(pc["pixels"], tv["pixels"], hlg=hlg_only)
                tv["pixel_gate"] = {"paired_with": pc_key, "gate": "PASS"}
            except Exception as exc:
                failures.append(transfer_label + " PC/TV Overlay: " + repr(exc))
                summary["cases"][pc_key]["pixel_gate"] = {"gate": "FAIL", "error": repr(exc)}
        else:
            failures.append(transfer_label + " PC/TV Overlay paired encode incomplete")

        if hlg_only:
            pass  # This independent HDR pair does not use NVEncC AI.
        elif all(summary["cases"].get(k, {}).get("status") == "ENCODE_PASS" for k in ("r21-ai-pc-overlay", "r21-ai-tv-overlay")):
            try:
                pc = summary["cases"]["r21-ai-pc-overlay"]
                tv = summary["cases"]["r21-ai-tv-overlay"]
                assert_tags(pc["output_tags"], "pc")
                assert_tags(tv["output_tags"], "tv")
                pc["pixel_gate"] = validate_ai_pair(pc["pixels"], tv["pixels"])
                tv["pixel_gate"] = {"paired_with": "r21-ai-pc-overlay", "gate": "PASS"}
            except Exception as exc:
                failures.append("PC SDR NVEncC AI Overlay: " + repr(exc))
                summary["cases"]["r21-ai-pc-overlay"]["pixel_gate"] = {"gate": "FAIL", "error": repr(exc)}
        else:
            failures.append("PC SDR AI PC/TV paired encode incomplete")

        if failures:
            summary["status"] = "FAIL"
            summary["error"] = " | ".join(failures)
        else:
            summary["status"] = "PASS"
    except Exception as exc:
        summary["status"] = "FAIL"
        summary["error"] = repr(exc)
        with open(log, "a", encoding="utf-8", newline="\n") as f:
            f.write("\nFATAL: %r\n" % exc)
    finally:
        summary["run_log_sha256"] = sha256(log) if log.exists() else ""
        summary_path = result_dir / "summary.json"
        summary_path.write_text(json.dumps(summary, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        archive = out_root / (result_dir.name + ".zip")
        with zipfile.ZipFile(archive, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as z:
            for item in sorted(result_dir.rglob("*")):
                if item.is_file() and not item.is_symlink():
                    z.write(item, item.relative_to(result_dir))
        print("RESULTS=" + str(archive))
        print("STATUS=" + summary["status"])
        print("SUMMARY=" + str(summary_path))
    return 0 if summary["status"] == "PASS" else 1


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--self-test", action="store_true")
    parser.add_argument("--hlg-only", action="store_true", help="R22b HLG PC/TV pair, no NVEncC AI")
    parser.add_argument("--exe")
    parser.add_argument("--ffmpeg")
    parser.add_argument("--nvenc")
    parser.add_argument("--out", default="Results")
    args = parser.parse_args()
    if args.self_test:
        self_test()
        return 0
    for name in (("exe", "ffmpeg") if args.hlg_only else ("exe", "ffmpeg", "nvenc")):
        if not getattr(args, name):
            parser.error("--%s is required" % name)
    return run(args)


if __name__ == "__main__":
    sys.exit(main())
