"""R08 pre-encode HDR Digital Grain oracle. No encoder or shader is simulated.
Use fixture to create planar little-endian 10-bit frames; compare raw outputs of
actual reference and candidate graphs (not decoded lossy NVENC output).
"""
import argparse
import array
import hashlib
import json
import math
from pathlib import Path
import sys
import unittest

W, H, FRAMES, TILE = 512, 128, 8, 32
Y_SIZE = W * H
FRAME_SIZE = Y_SIZE * 3 // 2


def levels(signal):
    black, white = (64, 940) if signal == "tv" else (0, 1023)
    return [black, black+1, black+2, black+3, black+4, black+16,
            black+64, black+128, black+256, black+384, black+512,
            black+640, white-3, white-2, white-1, white]


def fixture(signal):
    codes = levels(signal)
    y = array.array("H", [codes[x//TILE] for x in range(W)] * H)
    low, high = (64, 960) if signal == "tv" else (0, 1023)
    chroma = [low, low+1, 256, 257, 480, 481, 511, 512, 513, 544, 545, 768, 769, high-2, high-1, high]
    u = array.array("H", [chroma[(x//16)%16] for x in range(W//2)] * (H//2))
    v = array.array("H", [chroma[(15-x//16)%16] for x in range(W//2)] * (H//2))
    return (y+u+v) * FRAMES


def pack(values):
    values = array.array("H", values)
    if sys.byteorder != "little":
        values.byteswap()
    return values.tobytes()


def read(path):
    data = path.read_bytes()
    if len(data) != FRAME_SIZE * FRAMES * 2:
        raise ValueError("expected eight complete 512x128 yuv420p10le frames")
    result = array.array("H")
    result.frombytes(data)
    if sys.byteorder != "little":
        result.byteswap()
    return result


def measure(values, source, signal):
    if len(values) != len(source) or any(v > 1023 for v in values):
        raise ValueError("wrong frame length or non-10-bit code values")
    black = levels(signal)[0]
    chroma_exact = all(values[f*FRAME_SIZE+Y_SIZE:(f+1)*FRAME_SIZE] ==
                       source[f*FRAME_SIZE+Y_SIZE:(f+1)*FRAME_SIZE] for f in range(FRAMES))
    results = []
    for tile, level in enumerate(levels(signal)):
        delta = [[values[f*FRAME_SIZE+y*W+x]-level for y in range(H)
                  for x in range(tile*TILE, (tile+1)*TILE)] for f in range(FRAMES)]
        flat = [v for frame in delta for v in frame]
        mean = sum(flat)/len(flat)
        std = math.sqrt(sum((v-mean)**2 for v in flat)/len(flat))
        spatial = math.sqrt(sum((frame[i]-frame[i-1])**2 for frame in delta
                                for i in range(len(frame)) if i%TILE)/
                            (FRAMES*H*(TILE-1)))
        temporal = math.sqrt(sum((a-b)**2 for f in range(1, FRAMES)
                                 for a, b in zip(delta[f], delta[f-1]))/
                             ((FRAMES-1)*H*TILE))
        results.append(dict(level=level, mean=mean, std=std, spatial=spatial,
                            temporal=temporal, minimum=min(flat), maximum=max(flat),
                            residues=sorted({(level+v)%4 for v in flat})))
    legal = all(row["minimum"]+row["level"] >= black and row["maximum"] <= 0
                for row in results)
    return dict(chroma_exact=chroma_exact, legal_luma=legal,
                black_exact=results[0]["minimum"] == results[0]["maximum"] == 0,
                tiles=results)


def compare(reference, candidate, signal, absolute=2.0, relative=0.20):
    """Provisional statistical gate: calibrate against real GPU before admission."""
    if absolute < 0 or not 0 <= relative <= 1:
        raise ValueError("invalid tolerance")
    src = fixture(signal)
    ref, cand = measure(reference, src, signal), measure(candidate, src, signal)
    errors = []
    for name, item in (("reference", ref), ("candidate", cand)):
        for key in ("chroma_exact", "legal_luma", "black_exact"):
            if not item[key]:
                errors.append(name+": "+key)
    # A no-op reference must not accidentally qualify an ineffective candidate.
    if not any(row["std"] > 2 and row["temporal"] > 2 for row in ref["tiles"]):
        errors.append("reference: missing temporal grain")
    for a, b in zip(ref["tiles"], cand["tiles"]):
        if a["minimum"] == a["maximum"] == 0:
            if b["minimum"] != 0 or b["maximum"] != 0:
                errors.append(f"{a['level']}: reference unchanged plateau altered")
        else:
            for key in ("mean", "std", "spatial", "temporal"):
                tolerance = max(absolute, abs(a[key])*relative)
                if abs(a[key]-b[key]) > tolerance:
                    errors.append(f"{a['level']}: {key} outside tolerance")
            if len(a["residues"]) >= 3 and len(b["residues"]) < 3:
                errors.append(f"{a['level']}: low two-bit diversity lost")
    return dict(status="PASS" if not errors else "FAIL", errors=errors,
                reference=ref, candidate=cand, tolerance=dict(absolute=absolute, relative=relative))


class PixelOracleTests(unittest.TestCase):
    def test_positive_and_negative(self):
        for signal in ("tv", "pc"):
            src = fixture(signal)
            effect = array.array("H", src)
            # A constructed grain field is ONLY a unit test of the oracle.
            for f in range(FRAMES):
                for y in range(H):
                    for x in range(8*TILE, 9*TILE):
                        i = f*FRAME_SIZE+y*W+x
                        effect[i] -= (x+y+f*7)%21
            self.assertEqual(compare(effect, effect, signal)["status"], "PASS")
            self.assertEqual(compare(effect, src, signal)["status"], "FAIL")
            changed = array.array("H", effect)
            changed[Y_SIZE] += 1
            self.assertIn("candidate: chroma_exact", compare(effect, changed, signal)["errors"])
            changed = array.array("H", effect)
            changed[0] += 1
            self.assertIn("candidate: black_exact", compare(effect, changed, signal)["errors"])
            changed = array.array("H", effect)
            changed[12*TILE] -= 1
            self.assertTrue(any("unchanged plateau" in e for e in compare(effect, changed, signal)["errors"]))
            changed = array.array("H", effect)
            for f in range(FRAMES):
                for y in range(H):
                    for x in range(8*TILE, 9*TILE):
                        i = f*FRAME_SIZE+y*W+x
                        changed[i] &= ~3
            self.assertTrue(any("low two-bit diversity" in e for e in compare(effect, changed, signal)["errors"]))
            self.assertEqual(compare(src, src, signal)["status"], "FAIL")


def main():
    p = argparse.ArgumentParser(description=__doc__)
    sub = p.add_subparsers(dest="command", required=True)
    f = sub.add_parser("fixture")
    f.add_argument("--range", choices=("tv", "pc"), required=True)
    f.add_argument("--out", type=Path, required=True)
    c = sub.add_parser("compare")
    c.add_argument("--range", choices=("tv", "pc"), required=True)
    c.add_argument("--reference", type=Path, required=True)
    c.add_argument("--candidate", type=Path, required=True)
    c.add_argument("--absolute", type=float, default=2.0)
    c.add_argument("--relative", type=float, default=0.20)
    a = p.parse_args()
    if a.command == "fixture":
        data = pack(fixture(a.range))
        with a.out.open("xb") as dest:
            dest.write(data)
        print(json.dumps(dict(width=W, height=H, frames=FRAMES, range=a.range,
                              pix_fmt="yuv420p10le", sha256=hashlib.sha256(data).hexdigest())))
        return 0
    report = compare(read(a.reference), read(a.candidate), a.range, a.absolute, a.relative)
    print(json.dumps(report, indent=2))
    return 0 if report["status"] == "PASS" else 1


if __name__ == "__main__":
    sys.exit(main())
