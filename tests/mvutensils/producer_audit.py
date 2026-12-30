"""Exercise the real vspipe file/Y4M route with legal special-character paths."""
import os
from pathlib import Path
import subprocess
import sys
import tempfile

SCRIPT = Path(__file__).resolve().parents[2] / "_MVUtensils" / "FilmGrain_MVUtensils.vpy"


def run(path, interpolate=True, **overrides):
    args = dict(input=str(path), source_cfr="1", source_progressive="1",
                source_num="24000", source_den="1001", target_num="48000",
                target_den="1001", mvu_interpolate=str(int(interpolate)))
    plugin = SCRIPT.parent / "Plugins" / "mvutensils.dll"
    if plugin.is_file():
        args["plugin_path"] = str(plugin)
    args.update(overrides)
    cmd = ["vspipe", "-c", "y4m"]
    for name, value in args.items():
        cmd += ["--arg", f"{name}={value}"]
    cmd += [str(SCRIPT), "-"]
    return subprocess.run(cmd, capture_output=True, timeout=120)


def read_y4m(data, count, rate):
    header, sep, rest = data.partition(b"\n")
    assert sep and header.startswith(b"YUV4MPEG2 "), header
    assert b"W128" in header.split() and b"H96" in header.split(), header
    assert rate in header.split() and b"C420" in header, header
    frame_size = 128 * 96 * 3 // 2
    frames = []
    while rest:
        tag, sep, rest = rest.partition(b"\n")
        assert sep and tag.startswith(b"FRAME"), tag[:64]
        assert len(rest) >= frame_size
        frames.append(rest[:frame_size])
        rest = rest[frame_size:]
    assert len(frames) == count, len(frames)
    return frames


def main():
    with tempfile.TemporaryDirectory(prefix="FGS MVU & ( ) ^ % ! 中文 ") as tmp:
        path = Path(tmp) / "源 & (test) ^ %.y4m"
        src = []
        with path.open("wb") as f:
            f.write(b"YUV4MPEG2 W128 H96 F24000:1001 Ip A1:1 C420jpeg\n")
            for n in range(12):
                y = bytearray([64] * (128 * 96))
                for row in range(24, 56):
                    x = 12 + n * 2
                    y[row*128+x:row*128+x+32] = bytes([144]) * 32
                frame = bytes(y) + bytes([128]) * (128 * 96 // 2)
                src.append(frame)
                f.write(b"FRAME\n" + frame)
        for interpolate in (False, True):
            result = run(path, interpolate, verify_clock="1")
            assert result.returncode == 0, result.stderr.decode(errors="replace")
            output = read_y4m(result.stdout, 24 if interpolate else 12,
                              b"F48000:1001" if interpolate else b"F24000:1001")
            assert output[::2] == src if interpolate else output == src
            print("PASS vspipe", "2x" if interpolate else "source FPS", len(output))
        result = run(path, True, verify_clock="1", mvu_method="flowinter")
        assert result.returncode == 0, result.stderr.decode(errors="replace")
        assert read_y4m(result.stdout, 24, b"F48000:1001")[::2] == src
        for mode in ("motion", "sad", "occlusion", "compensate", "flow", "scene", "global"):
            result = run(path, True, verify_clock="1", transport_depth="8", mvu_diagnostic=mode)
            assert result.returncode == 0, (mode, result.stderr.decode(errors="replace"))
            frames = read_y4m(result.stdout, 12, b"F24000:1001")
            if mode in ("motion", "sad", "occlusion"):
                assert all(f[128*96:] == bytes([128])*(128*96//2) for f in frames)
            print("PASS diagnostic transport", mode)
        result = run(path, False, verify_clock="1", mvu_denoise_radius="1", mvu_stabilize="vectors", mvu_blur="30")
        assert result.returncode == 0, result.stderr.decode(errors="replace")
        read_y4m(result.stdout, 12, b"F24000:1001")
        for bad in (dict(source_cfr="0"), dict(source_progressive="0"),
                    dict(source_num="25"), dict(hdr_sdr_pipe="1")):
            result = run(path, False, **bad)
            assert result.returncode != 0 and not result.stdout, bad
        print("PASS producer restore-only and fail-closed boundary tests")


if __name__ == "__main__":
    main()
