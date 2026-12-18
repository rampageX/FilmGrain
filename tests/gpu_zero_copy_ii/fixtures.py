"""Short 10-bit SDR/PQ/HLG inputs with converted color signals."""
import argparse
import json
import subprocess
from pathlib import Path

def run(a):
    p = subprocess.run([str(x) for x in a], capture_output=True, timeout=240)
    if p.returncode:
        raise RuntimeError(p.stderr.decode(errors="replace"))
    return p.stdout

def make(ffmpeg, ffprobe, root):
    root.mkdir(parents=True, exist_ok=True)
    for name, size, trc, dur in (
        ("sdr8", "1920x1080", "bt709", 4),
        ("sdr10", "1920x1080", "bt709", 4),
        ("pq4k", "3840x2160", "smpte2084", 5),
        ("hlg10", "1920x1080", "arib-std-b67", 4),
    ):
        mat = "bt709" if trc == "bt709" else "bt2020nc"
        pri = "bt709" if trc == "bt709" else "bt2020"
        pixel = "yuv420p" if name == "sdr8" else "yuv420p10le"
        vf = "format=" + pixel
        if trc != "bt709":
            vf = ("zscale=matrixin=709:transferin=709:primariesin=709:rangein=limited:"
                  "matrix=2020_ncl:transfer=" + trc + ":primaries=2020:range=limited:npl=100," + vf)
        out = root / (name + ".mkv")
        x265 = "pools=4:frame-threads=2:log-level=error:keyint=48:colorprim=" + pri + ":transfer=" + trc + ":colormatrix=" + mat + ":range=limited"
        if trc == "smpte2084":
            x265 += ":hdr10=1:master-display=G(8500,39850)B(6550,2300)R(35400,14600)WP(15635,16450)L(10000000,1):max-cll=1000,400"
        run([ffmpeg, "-hide_banner", "-v", "error", "-y", "-f", "lavfi", "-i",
             f"testsrc2=s={size}:r=24:d={dur}", "-f", "lavfi", "-i", f"sine=frequency=440:sample_rate=48000:duration={dur}",
             "-vf", vf, "-c:v", "libx265", "-preset", "ultrafast", "-crf", "24", "-x265-params", x265,
             "-pix_fmt", pixel, "-color_range", "tv", "-color_trc", trc, "-color_primaries", pri,
             "-colorspace", mat, "-c:a", "aac", "-b:a", "128k", "-shortest", out])
        evidence = json.loads(run([ffprobe, "-v", "error", "-show_streams", "-show_format", "-of", "json", out]))
        video = evidence["streams"][0]
        assert video["pix_fmt"] == pixel and video["color_transfer"] == trc, evidence
        (root / (name + ".json")).write_text(json.dumps(evidence, indent=2), encoding="utf-8")

if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    for key in ("ffmpeg", "ffprobe", "root"):
        parser.add_argument("--" + key, required=True, type=Path)
    args = parser.parse_args()
    make(args.ffmpeg, args.ffprobe, args.root)
