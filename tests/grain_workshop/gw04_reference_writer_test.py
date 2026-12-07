"""Real-media reference-clock experiment. No FGS or upstream production changes."""
import hashlib
import json
import os
import pathlib
import shutil
import subprocess
import sys
import tempfile
import urllib.request
import zipfile
from fractions import Fraction
from gw04_reference_plan import MAX, make_plan, read_trace, save_plan, ticks

out = pathlib.Path(sys.argv[1]).resolve()
candidate = pathlib.Path(sys.argv[2]).resolve()
out.mkdir(parents=True, exist_ok=True)


def run(args, log, env=None, expected_failure=False):
    p = subprocess.run([str(a) for a in args], stdout=subprocess.PIPE,
                       stderr=subprocess.STDOUT, env=env, timeout=300)
    (out / log).write_bytes(p.stdout)
    if expected_failure:
        assert p.returncode and b"reference plan" in p.stdout.lower(), (log, p.returncode, p.stdout[-2000:])
    elif p.returncode:
        raise RuntimeError((log, p.returncode, p.stdout[-4000:]))
    return p.stdout


def download(root, name, url, digest, exe):
    z = root / (name + ".zip")
    urllib.request.urlretrieve(url, z)
    with z.open("rb") as f:
        assert hashlib.file_digest(f, "sha256").hexdigest() == digest
    with zipfile.ZipFile(z) as f:
        f.extractall(root / name)
    files = list((root / name).rglob(exe))
    assert len(files) == 1, files
    return files[0]


def clock(probe, path, label):
    j = json.loads(run([probe, "-v", "error", "-select_streams", "v:0", "-show_frames",
        "-show_entries", "stream=time_base:frame=pts,duration", "-of", "json", path], label + "-frames.json"))
    tb = Fraction(j["streams"][0]["time_base"])
    fs = j["frames"]
    assert fs and int(fs[-1]["duration"]) > 0
    return [int(f["pts"]) * tb for f in fs], (int(fs[-1]["pts"]) + int(fs[-1]["duration"])) * tb


def trace(ff, probe, path, label, pts):
    j = json.loads(run([probe, "-v", "error", "-select_streams", "v:0", "-show_packets",
        "-show_entries", "stream=time_base:packet=pts", "-of", "json", path], label + "-packets.json"))
    text = run([ff, "-hide_banner", "-nostats", "-i", path, "-map", "0:v:0", "-c", "copy",
        "-bsf:v", "trace_headers", "-f", "null", "-"], label + ".trace.log").decode(errors="replace")
    packets = read_trace(text, j)
    rows, report = make_plan(packets, pts)
    return rows, report, [h for _, hs in packets for h in hs]


def pixel_hashes(ff, path, label):
    s = run([ff, "-v", "error", "-c:v", "libdav1d", "-filmgrain", "0", "-i", path,
        "-map", "0:v:0", "-an", "-f", "framemd5", "-"], label + ".framemd5").decode()
    return [x.split(",")[-1].strip() for x in s.splitlines() if x and not x.startswith("#")]


def video_packet_hashes(probe, path, label):
    j = json.loads(run([probe, "-v", "error", "-select_streams", "v:0", "-show_packets",
        "-show_data_hash", "sha256", "-show_entries", "packet=data_hash", "-of", "json", path], label + "-hashes.json"))
    return [p["data_hash"] for p in j["packets"]]


def mismatches(rows, headers, expected):
    assert len(rows) == len(headers)
    model_errors = seed_errors = 0
    for row, h in zip(rows, headers):
        if row[0] == "R":
            continue
        tick = row[6]
        en, seed, curve = expected[tick] if tick != MAX else (False, None, [])
        actual_en = h.get("apply_grain", 0) == 1
        if actual_en:
            actual_curve = [(h["point_y_value[" + str(i) + "]"], h["point_y_scaling[" + str(i) + "]"])
                            for i in range(h["num_y_points"])]
        else:
            actual_curve = []
        model_errors += int(actual_en != en or actual_curve != curve or
                            (en and row[3] == 1 and h.get("update_grain") != 1))
        seed_errors += int(en and h.get("grain_seed") != seed)
    return model_errors, seed_errors


def negative_plan_tests():
    def new(typ, show, hint, flags=0):
        return {"show_existing_frame": 0, "frame_type": typ, "show_frame": show,
                "order_hint": hint, "refresh_frame_flags": flags, "showable_frame": 1}
    def reuse(slot):
        return {"show_existing_frame": 1, "frame_to_show_map_idx": slot}
    p = [(Fraction(0), [new(0, 1, 0)]),
         (Fraction(1), [new(1, 0, 2, 1), new(1, 1, 1)]),
         (Fraction(2), [reuse(0)])]
    rows, report = make_plan(p, [Fraction(i) for i in range(3)])
    assert report["retimed_coded_frames"] == 1 and rows[1][6] == 20_000_000
    for bad, pts in [(p + [(Fraction(3), [reuse(0)])], [Fraction(i) for i in range(4)]),
                     (p[:2] + [(Fraction(2), [reuse(7)])], [Fraction(i) for i in range(3)]),
                     (p, [Fraction(0), Fraction(1), Fraction(3)])]:
        try:
            make_plan(bad, pts)
        except ValueError:
            pass
        else:
            raise AssertionError("unsupported reference plan accepted")


negative_plan_tests()
report = {}
with tempfile.TemporaryDirectory(prefix="GW04_ref_") as tmp:
    root = pathlib.Path(tmp)
    ff = download(root, "ffmpeg", "https://github.com/rampageX/FFmpeg/releases/download/fgs-2026.11.22-hdr/FGS-FFmpeg-Master-Windows-x64-Static.zip",
        "6dd17ee5f84251bb41550bc139c8221431c622519ee672c685ba8960d32ae9ac", "ffmpeg.exe")
    probe = ff.with_name("ffprobe.exe")
    stock = download(root, "stock", "https://github.com/rampageX/grav1synth/releases/download/v0.2.3/grav1synth-v0.2.3-windows-x64.zip",
        "ac137d6ef47dbfdb3fa870354a294e7b1f53f054884aa14fd2aff983f0c8fc91", "grav1synth.exe")
    run([ff, "-version"], "ffmpeg-version.log")
    run([stock, "--version"], "stock-version.log")
    run([candidate, "--version"], "candidate-version.log")
    for name, n, vfr in [("cfr", 96, False), ("vfr", 192, True)]:
        work = root / (name + " & ( ) ^ % ! \u4e2d\u6587")
        work.mkdir()
        base = work / "base.mkv"
        args = [ff, "-v", "error", "-f", "lavfi", "-i", "testsrc2=size=640x480:rate=24", "-frames:v", str(n), "-an"]
        if vfr:
            args += ["-vf", r"settb=1/1000,setpts=50*N+17*mod(N\,3)"]
        args += ["-c:v", "libsvtav1", "-pix_fmt", "yuv420p10le", "-preset", "6",
                 "-svtav1-params", "hbd-mds=1:film-grain=0:tune=0", "-crf", "40",
                 "-color_range", "tv", "-colorspace", "bt709", "-color_primaries", "bt709",
                 "-color_trc", "bt709", "-fps_mode", "passthrough", "-enc_time_base", "1/1000", "-y", base]
        log = run(args, name + "-encode.log")
        assert b"SVT-AV1-HDR" in log
        pts, end = clock(probe, base, name + "-base")
        assert len(pts) == n and (not vfr or len(set(b-a for a,b in zip(pts,pts[1:]))) > 1)
        rows, topology, _ = trace(ff, probe, base, name + "-base", pts)
        assert topology["hidden"] > 0 and topology["show_existing"] > 0 and topology["retimed_coded_frames"] > 0, topology
        plan = out / (name + ".refplan")
        save_plan(plan, rows)
        table = work / "dynamic.tbl"
        expected = {}
        lines = ["filmgrn1"]
        t = [ticks(v) for v in pts + [end]]
        for i, (a, b) in enumerate(zip(t, t[1:])):
            en = i % 3 != 0
            seed = 100 + i
            curve = [(0, 10 + i % 30), (255, 50 + i % 40)] if en else []
            expected[a] = (en, (seed + 10956) & 65535 if en else None, curve)
            lines.append(f"E {a} {b} {int(en)} {seed} {int(en)}")
            if en:
                lines += ["p 0 6 0 8 0 1 0 0 0 0 0 0",
                          f"sY 2 0 {curve[0][1]} 255 {curve[1][1]}", "sCb 0", "sCr 0",
                          "cY", "cCb 0", "cCr 0"]
        table.write_text("\n".join(lines) + "\n", encoding="ascii")
        def apply(exe, dest, env, label, reject=False):
            run([exe, "apply", base, "-o", dest, "-g", table, "--replace", "-y"],
                name + "-" + label + ".log", env, reject)
        plain = dict(os.environ)
        plain.pop("FGS_GW04_REFERENCE_PLAN", None)
        mapped = dict(plain, FGS_GW04_REFERENCE_PLAN=str(plan))
        stock_file, fixed = work / "stock.mkv", work / "fixed.mkv"
        apply(stock, stock_file, plain, "stock")
        apply(candidate, fixed, mapped, "fixed")
        # Production candidate must discover the map inside the native reader,
        # not consume the external Python/trace plan. The latter is an oracle.
        native = work / "native.mkv"
        log = run([candidate,"apply",base,"-o",native,"-g",table,"--replace","--reference-clock","-y"],
                  name+"-native.log",plain)
        assert b"[ReferenceClock]" in log, "native discovery did not run"
        assert video_packet_hashes(probe,native,name+"-native")==video_packet_hashes(probe,fixed,name+"-external-plan")
        assert clock(probe,native,name+"-native")== (pts,end)
        native_rows,_,native_headers=trace(ff,probe,native,name+"-native",pts)
        assert native_rows==rows and mismatches(native_rows,native_headers,expected)==(0,0)
        assert pixel_hashes(ff,base,name+"-native-base")==pixel_hashes(ff,native,name+"-native-output")
        if not vfr:
            # Coalesced broad intervals are deliberately not admitted in native
            # mode yet; FGS must materialize the exact per-display-frame table.
            broad=work/"broad.tbl"
            broad.write_text("filmgrn1\nE 0 18446744073709551615 1 100 1\np 0 6 0 8 0 1 0 0 0 0 0 0\nsY 2 0 12 255 24\nsCb 0\nsCr 0\ncY\ncCb 0\ncCr 0\n",encoding="ascii")
            refused=work/"refused.mkv"
            run([candidate,"apply",base,"-o",refused,"-g",broad,"--replace","--reference-clock","-y"],
                name+"-native-unmaterialized.log",plain,True)
            assert not refused.exists(),"preflight failure created output"
            existing=work/"protected.mkv"
            existing.write_bytes(b"do not overwrite")
            run([candidate,"apply",base,"-o",existing,"-g",table,"--replace","--reference-clock","-y"],
                name+"-native-existing.log",plain,True)
            assert existing.read_bytes()==b"do not overwrite"
        for file, label in [(stock_file, "stock"), (fixed, "fixed")]:
            assert clock(probe, file, name + "-" + label) == (pts, end), (name, label, "clock")
        a, _, ah = trace(ff, probe, stock_file, name + "-stock", pts)
        b, _, bh = trace(ff, probe, fixed, name + "-fixed", pts)
        assert rows == a == b, (name, "reference structure changed")
        stock_errors = mismatches(a, ah, expected)
        fixed_errors = mismatches(b, bh, expected)
        assert stock_errors[0] > 0 and fixed_errors == (0, 0), (name, stock_errors, fixed_errors)
        pixels = pixel_hashes(ff, base, name + "-base")
        assert len(pixels) == n and pixels == pixel_hashes(ff, fixed, name + "-fixed"), name
        if not vfr:
            unchanged = work / "ordinary.mkv"
            apply(candidate, unchanged, plain, "no-plan")
            assert video_packet_hashes(probe, stock_file, name + "-stock") == video_packet_hashes(probe, unchanged, name + "-no-plan")
            bad = out / "bad.refplan"
            altered = [r.copy() for r in rows]
            altered[0][1] += 1
            save_plan(bad, altered)
            apply(candidate, work / "bad.mkv", dict(plain, FGS_GW04_REFERENCE_PLAN=str(bad)), "bad-plan", True)
            extra = out / "extra.refplan"
            save_plan(extra, rows + [["R", 0, 0]])
            apply(candidate, work / "extra.mkv", dict(plain, FGS_GW04_REFERENCE_PLAN=str(extra)), "extra-plan", True)
        report[name] = dict(topology, stock_model_errors=stock_errors[0], stock_seed_errors=stock_errors[1],
                            candidate_model_errors=fixed_errors[0], candidate_seed_errors=fixed_errors[1],
                            native_matches_external_packet_hashes=True, native_model_errors=0, native_seed_errors=0,
                            exact_clock=True, topology_unchanged=True, base_pixels_unchanged=True)
        print("PASS experimental reference writer", name, json.dumps(report[name]), flush=True)
(out / "report.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
