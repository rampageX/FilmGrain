"""GPU-independent exact packet/decoded-frame timing tests with real FFmpeg fixtures.

Compile NativePacketProbe.cpp and EchoClockTests.cpp (C++17) first.
Run: python Verify_Transport.py --native-probe /path/to/NativePacketProbe
     --echo-clock /path/to/EchoClockTests [--ffmpeg ffmpeg --ffprobe ffprobe]
No private media, no source modifications, no GPU/video synthesis claims.
"""
import argparse
import json
from fractions import Fraction
from pathlib import Path
import subprocess
import tempfile


def run(args, **kwargs):
    return subprocess.run(args, check=True, **kwargs)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--native-probe", type=Path, required=True)
    p.add_argument("--echo-clock", type=Path, required=True)
    p.add_argument("--ffmpeg", default="ffmpeg")
    p.add_argument("--ffprobe", default="ffprobe")
    a = p.parse_args()
    native = str(a.native_probe.resolve())
    echo = str(a.echo_clock.resolve())
    ff = a.ffmpeg
    probe = a.ffprobe
    with tempfile.TemporaryDirectory(prefix="FGS-VFR-Transport-") as directory:
        def encode(name, rate, duration, filters, codec, opts):
            args = [ff, "-v", "error", "-f", "lavfi", "-i", f"testsrc2=s=64x64:r={rate}:d={duration}"]
            if filters:
                args += ["-vf", filters, "-fps_mode", "vfr"]
            run(args + ["-c:v", codec] + opts + ["-y", name], cwd=directory)

        encode("cfr30.mp4", 30, 1, "", "libx264", ["-bf", "3"])
        encode("vfr.mp4", 60, 1, "select=not(eq(mod(n\\,7)\\,1))", "libx264", ["-bf", "3"])
        encode("hdr-vfr.mp4", 60, 1, "select=not(eq(mod(n\\,11)\\,3)+eq(mod(n\\,11)\\,4)),format=yuv420p10le",
               "libx265", ["-x265-params", "pools=1:frame-threads=1:log-level=error", "-color_primaries", "bt2020",
                           "-color_trc", "smpte2084", "-colorspace", "bt2020nc"])
        encode("av1-vfr.mkv", 60, 0.5, "select=not(eq(mod(n\\,5)\\,2))", "libaom-av1", ["-cpu-used", "8", "-threads", "2"])
        run([ff, "-v", "error", "-itsoffset", "2.125", "-i", "vfr.mp4", "-map", "0:v:0",
             "-c", "copy", "-copyts", "-y", "offset.mp4"], cwd=directory)
        for filename, codec in [("cfr30.mp4", 4), ("vfr.mp4", 4), ("hdr-vfr.mp4", 8), ("av1-vfr.mkv", 11), ("offset.mp4", 4)]:
            packet_info = json.loads(run([probe, "-v", "error", "-select_streams", "v:0", "-show_packets",
                "-show_streams", "-show_entries", "packet=pts,duration:stream=time_base", "-of", "json", filename],
                cwd=directory, capture_output=True).stdout)
            tb = Fraction(packet_info["streams"][0]["time_base"])
            packets = packet_info["packets"]
            remux = filename + ".live.mkv"
            run([ff, "-v", "error", "-copyts", "-i", filename, "-map", "0:v:0", "-an", "-sn", "-dn", "-copyinkf",
                 "-c:v", "copy", "-avoid_negative_ts", "disabled", "-f", "matroska", "-live", "1",
                 "-cluster_time_limit", "100", "-write_crc32", "0", "-y", remux], cwd=directory)
            native_pts = [int(line.split()[0]) for line in run([native, remux, str(codec)], cwd=directory,
                          capture_output=True, text=True).stdout.splitlines()]
            if len(packets) != len(native_pts):
                raise RuntimeError(f"{filename}: remux packet count mismatch")
            worst = max(abs(Fraction(val, 10000000) - int(src["pts"]) * tb) for val, src in zip(native_pts, packets))
            if worst > Fraction(1, 2000):
                raise RuntimeError(f"{filename}: packet binding outside nearest-ms error: {worst}")
            log_name = filename + ".showinfo.log"
            with open(Path(directory) / log_name, "wb") as log:
                run([ff, "-hide_banner", "-nostdin", "-nostats", "-copyts", "-i", filename, "-map", "0:v:0",
                     "-an", "-sn", "-dn", "-vf", "showinfo=checksum=0", "-fps_mode", "passthrough",
                     "-pix_fmt", "yuv420p10le" if codec == 8 else "yuv420p", "-strict", "-1",
                     "-f", "yuv4mpegpipe", "-"], cwd=directory, stdout=subprocess.DEVNULL, stderr=log)
            result = run([echo, log_name], cwd=directory, capture_output=True, text=True).stdout.strip()
            print(f"{filename}: native packets={len(native_pts)}, max error={worst}; {result}")
        # Same aggregate duration/count/timebase as the user's reported screen
        # recording, NOT its original PTS or pixel data.
        n = 3903
        pts = [i * (1065068 - 256) // (n - 1) for i in range(n)]
        metadata = Path(directory) / "fractal-metadata-only.log"
        with metadata.open("w", encoding="ascii") as f:
            f.write("[Parsed_showinfo_0 @ 0x1] config in time_base: 1/15360, frame_rate: 60/1\n")
            for i, val in enumerate(pts):
                dur = 256 if i == n - 1 else pts[i + 1] - val
                f.write(f"[Parsed_showinfo_0 @ 0x1] n: {i} pts: {val} duration: {dur}\n")
        result = run([echo, str(metadata)], capture_output=True, text=True).stdout.strip()
        if "frames=3903 output_frames=4161" not in result:
            raise RuntimeError("Fractal aggregate timing contract failed")
        print("Fractal metadata-only model:", result)


if __name__ == "__main__":
    main()
