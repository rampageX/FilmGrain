"""Controlled HEVC PQ HDR10 source and CPU LUT reference for the AV1 acceptance."""
from array import array
from pathlib import Path
import subprocess
import sys

WIDTH, HEIGHT, PATCH = 384, 192, 48
Y = (64, 96, 160, 240, 384, 512, 720, 900)
UV = ((512, 512), (544, 490), (460, 558), (574, 531))


def little_endian(values):
    result = array("H", values)
    if sys.byteorder != "little":
        result.byteswap()
    return result


def fixture(path):
    luma = little_endian(Y[x // PATCH] for y in range(HEIGHT) for x in range(WIDTH))
    chroma = [little_endian(UV[y // (PATCH // 2)][c]
                           for y in range(HEIGHT // 2) for x in range(WIDTH // 2))
              for c in range(2)]
    path.write_bytes(b"".join(plane.tobytes() for plane in (luma, *chroma)))


def unpack(path):
    samples = array("H")
    samples.frombytes(path.read_bytes())
    if sys.byteorder != "little":
        samples.byteswap()
    return samples


def metrics(first, second):
    offset = 0
    out = {}
    for key, divisor in (("Y", 1), ("Cb", 2), ("Cr", 2)):
        width, height, patch = WIDTH // divisor, HEIGHT // divisor, PATCH // divisor
        diffs = []
        means = []
        for row in range(height // patch):
            for col in range(width // patch):
                points = [offset + (row * patch + y) * width + col * patch + x
                          for y in range(patch // 4, patch * 3 // 4)
                          for x in range(patch // 4, patch * 3 // 4)]
                delta = [int(second[i]) - int(first[i]) for i in points]
                diffs.extend(abs(d) for d in delta)
                means.append(round(sum(delta) / len(delta), 3))
        diffs.sort()
        out[key] = {"mae": round(sum(diffs) / len(diffs), 3),
                    "p95_abs": diffs[(len(diffs) - 1) * 95 // 100],
                    "max_abs": diffs[-1], "signed_patch_means": means}
        offset += width * height
    return out


def produce(ffmpeg, root, hlg=False, mixed=False, pc=False):
    raw = root / "hdr10-input.yuv"
    fixture(raw)
    if pc:
        # D7M3 equivalent full-range codes, not a relabelled limited-range picture.
        count = WIDTH * HEIGHT
        full = [min(1023,max(0,round((v-64)*1023/876))) if i<count else
                min(1023,max(0,round((v-512)*1023/896+512))) for i,v in enumerate(unpack(raw))]
        raw.write_bytes(little_endian(full).tobytes())
    output = root / ("hlg-fixture.mkv" if hlg else "hdr10-with-mdcv-clli.mkv")
    transfer = "arib-std-b67" if hlg else "smpte2084"
    x265 = f"pools=1:frame-threads=1:colorprim=bt2020:transfer={transfer}:colormatrix=bt2020nc:range={'full' if pc else 'limited'}"
    if not hlg:
        x265 += (":hdr10=1:master-display=G(13250,34500)B(7500,3000)R(34000,16000)"
                 "WP(15635,16450)L(10000000,50):max-cll=1000,400")
    argv = [str(ffmpeg), "-hide_banner", "-nostdin", "-loglevel", "error",
            "-stream_loop", "-1", "-f", "rawvideo", "-pixel_format", "yuv420p10le",
            "-video_size", f"{WIDTH}x{HEIGHT}", "-framerate", "24000/1001" if mixed else "24", "-i", str(raw)]
    if mixed:
        argv += ["-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:duration=2.002",
                 "-map", "0:v:0", "-map", "1:a:0", "-c:a", "aac", "-b:a", "128k"]
    else:
        argv += ["-an"]
    argv += ["-frames:v", "48", "-c:v", "libx265", "-preset", "ultrafast", "-crf", "12",
            "-x265-params", x265, "-color_range", "pc" if pc else "tv", "-colorspace", "bt2020nc",
            "-color_primaries", "bt2020", "-color_trc", transfer, "-field_order", "progressive",
            str(output)]
    with (root / "HDR10_fixture.log").open("w", encoding="utf-8") as log:
        subprocess.run(argv, stdout=log, stderr=subprocess.STDOUT, check=True, timeout=90)
    return output


def compare(ffmpeg, source, encoded, lut, directory, pc=False):
    (directory / "reference.cube").write_bytes(lut.read_bytes())
    cpu_graph = ("zscale=matrixin=bt2020nc:matrix=gbr:rangein=tv:range=pc,format=gbrp16le,"
                 "split=2[original][effect];[effect]lut3d=file=reference.cube:interp=tetrahedral"
                 "[graded];[graded][original]blend=all_mode=normal:all_opacity=0.75,"
                 "zscale=matrixin=gbr:matrix=bt2020nc:rangein=pc:range=tv,format=yuv420p10le")
    if pc:
        cpu_graph = cpu_graph.replace("rangein=tv:range=pc","rangein=pc:range=pc").replace("rangein=pc:range=tv","rangein=pc:range=pc")
    for name, path, graph in (("cpu", source, cpu_graph), ("gpu", encoded, None)):
        argv = [str(ffmpeg), "-hide_banner", "-nostdin", "-loglevel", "error",
                "-i", str(path), "-filter_complex_threads", "1"]
        if graph:
            argv += ["-filter_complex", graph]
        argv += ["-frames:v", "1", "-an", "-threads:v", "1", "-pix_fmt", "yuv420p10le",
                 "-f", "rawvideo", str(directory / (name + ".yuv"))]
        with (directory / (name + "_pixel_probe.log")).open("w", encoding="utf-8") as log:
            subprocess.run(argv, cwd=directory, stdout=log, stderr=subprocess.STDOUT, check=True, timeout=60)
    cpu, gpu = [unpack(directory / (name + ".yuv")) for name in ("cpu", "gpu")]
    if len(cpu) != WIDTH * HEIGHT * 3 // 2 or len(gpu) != len(cpu):
        raise ValueError("HDR10 pixel comparison geometry differs")
    measured = metrics(cpu, gpu)
    return measured
