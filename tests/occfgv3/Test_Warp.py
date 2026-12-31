"""Headless WARP contract, not physical GPU quality/performance qualification."""
import array
import json
from pathlib import Path
import subprocess
import sys
import re

W, H = 96, 64
root = Path(sys.argv[1]).resolve()
exe = root / "EchoDropIn.exe"

def pack(values, depth):
    if depth == 8:
        return bytes(values)
    a = array.array("H", values)
    if sys.byteorder != "little":
        a.byteswap()
    return a.tobytes()

def frame(i, depth, full):
    shift = 6 * i
    s = 1 << (depth - 8)
    # Repeated texture, translation and foreground edge; no external media.
    y = []
    for row in range(H):
        for x in range(W):
            v = 45 + ((x + 96 - shift) // 6 % 4) * 18 + (row // 8 % 3) * 6
            if 18 + shift <= x < 38 + shift and 17 <= row < 41:
                v = 192
            y.append(v * s)
    return pack(y + [128 * s] * (W * H // 2), depth)

def run(signal, depth, full, target, bidirectional, timed=False):
    frames = [frame(i, depth, full) for i in range(3)]
    range_tag = "FULL" if full else "LIMITED"
    chroma = "420mpeg2" if depth == 8 else "420p10"
    header = f"YUV4MPEG2 W{W} H{H} F25:1 Ip A1:1 C{chroma} XCOLORRANGE={range_tag}"
    pts = [(0,40),(40,60),(100,40)]
    if timed:
        header += " XFGS_PTS=1:1:1000"
    data = (header+"\n").encode()
    for i, f in enumerate(frames):
        data += (f"FRAME XPTS={pts[i][0]} XDURATION={pts[i][1]}\n" if timed else "FRAME\n").encode() + f
    args = [str(exe), "--occ3-warp-test", str(target), "1", signal, "PC" if full else "TV", "0", "2"]
    if bidirectional:
        args += ["--grain-aware", "--bidirectional"]
    proc = subprocess.run(args, input=data, stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=180)
    log = proc.stderr.decode("utf-8", "replace")
    if proc.returncode != 0:
        raise RuntimeError(log)
    if "OCCFGV3_COARSE=CoarseMean" not in log or "WARP (test only)" not in log:
        raise RuntimeError("Unexpected WARP runtime path: "+log)
    stats = json.loads(re.search(r"ECHO_STATS=(\{[^\r\n]+\})",log).group(1))
    expected = 14 if timed else (len(frames)-1)*(target//25)+1
    result_header, payload = proc.stdout.split(b"\n",1)
    if f"F{target}:1".encode() not in result_header or f"XCOLORRANGE={range_tag}".encode() not in result_header:
        raise RuntimeError("Header/range changed")
    n = len(frames[0]); stride = n+6
    if len(payload) != expected*stride or stats["output_frames"] != expected or stats["generated_frames"] <= 0:
        raise RuntimeError(f"Unexpected output count: {stats} bytes={len(payload)}")
    pics=[]
    for at in range(0,len(payload),stride):
        if payload[at:at+6] != b"FRAME\n":
            raise RuntimeError("Invalid frame marker")
        pics.append(payload[at+6:at+stride])
    endpoints = [0,4,10] if timed else [i*(target//25) for i in range(3)]
    for i,j in enumerate(endpoints):
        if pics[j] != frames[i]:
            raise RuntimeError("Original frame changed")
    if timed and any(x != frames[-1] for x in pics[11:]):
        raise RuntimeError("VFR tail changed")
    for i,p in enumerate(pics):
        if i in endpoints or timed and i>10:
            continue
        values = array.array("H") if depth==10 else None
        if depth==10:
            values.frombytes(p[:W*H*2])
            if sys.byteorder!="little": values.byteswap()
        else:
            values=p[:W*H]
        if max(values)-min(values)<(16<<(depth-8)) or max(values)>((1<<depth)-1):
            raise RuntimeError("Generated frame blank or out of code range")
    if pics[1] == frames[0] or pics[1] == frames[1]:
        raise RuntimeError("Generated frame duplicated a source endpoint")
    print(f"PASS {signal} P{depth} {range_tag} target={target} bidirectional={bidirectional} vfr={timed} {stats}", flush=True)

run("SDR", 8, False, 100, True)
run("PQ", 10, True, 50, True)
run("HLG", 10, False, 50, False)
run("SDR", 8, False, 100, True, timed=True)
print("PASS actual OccFGv3 shader execution on WARP; physical GPU/performance/visual qualification NOT_RUN")
