"""Native GPU Workshop renderer audit; WARP is used only in CI."""
import pathlib
import struct
import subprocess
import sys

exe, folder = map(pathlib.Path, sys.argv[1:3])
exe = exe.resolve()
folder.mkdir(parents=True, exist_ok=True)
width, height = 128, 96
n = width * height
model = folder / "reference & 中文.tbl"
model.write_text(
    "filmgrn1\nE 0 10000000 1 123 1\np 0 6 0 8 0 1 0 0 0 0 0 0\n"
    "sY 2 0 120 255 120\nsCb 0\nsCr 0\ncY\ncCb 0\ncCr 0\n",
    encoding="ascii",
)

def pixels(path):
    data = path.read_bytes()
    assert data[:2] == b"BM"
    offset, = struct.unpack_from("<I", data, 10)
    w, h = struct.unpack_from("<ii", data, 18)
    bits, = struct.unpack_from("<H", data, 28)
    assert (w, h, bits) == (width, -height, 32)
    assert len(data) == offset + n * 4
    return data[offset:]

for signal, depth, y in [("sdr", 8, 128), ("sdr-full", 10, 512),
                         ("pq-full", 10, 512), ("hlg", 10, 512)]:
    raw = folder / (signal + ".yuv")
    samples = [y] * n + [128 if depth == 8 else 512] * (n // 2)
    raw.write_bytes(bytes(samples) if depth == 8 else struct.pack("<" + "H" * len(samples), *samples))
    clean, grain = folder / "clean.bmp", folder / "grain.bmp"
    subprocess.run([str(exe), "--audit-workshop-pair", str(raw), str(width), str(height),
                    str(depth), signal, str(model), "100", str(clean), str(grain)], check=True)
    a, b = pixels(clean), pixels(grain)
    assert a != b, ("no grain difference", signal)
    assert all(a[i] == b[i] == 255 for i in range(3, len(a), 4))
    print("PASS D3D11 WARP Workshop pair:", signal, depth,
          "different RGB components:", sum(x != y for x, y in zip(a, b)))
    raw.unlink()
    clean.unlink()
    grain.unlink()
