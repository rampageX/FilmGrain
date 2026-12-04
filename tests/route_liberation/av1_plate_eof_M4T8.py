"""Production AV1 Grain Plate EOF, A/V timeline and cancellation acceptance."""
import argparse
from fractions import Fraction
import hashlib
import json
from pathlib import Path
import subprocess
import uuid
import zipfile

ROOT = Path(__file__).resolve().parents[2]
VIDEO_FRAMES = 48


def run(argv, log, timeout):
    argv = [str(item) for item in argv]
    log.with_suffix(".argv.json").write_text(json.dumps(argv, indent=2), encoding="utf-8")
    with log.open("wb") as stream:
        try:
            result = subprocess.run(argv, stdout=stream, stderr=subprocess.STDOUT, timeout=timeout)
        except subprocess.TimeoutExpired:
            return {"status": "TIMEOUT"}
    return {"status": "EXITED" if result.returncode == 0 else "ERROR", "exit": result.returncode}


def probe(ffprobe, file, *options):
    data = subprocess.check_output(
        [ffprobe, "-v", "error", *options, "-of", "json", file], timeout=20
    )
    return json.loads(data)


def fixture(ffmpeg, ffprobe, folder, audio, seconds=2):
    file = folder / "source.mkv"
    inputs = ["-f", "lavfi", "-i", f"testsrc2=s=640x360:r=24:d={seconds}"]
    audio_args = ["-an"]
    if audio:
        inputs += ["-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:duration=2.25"]
        audio_args = ["-c:a", "flac"]
    rc = run([ffmpeg, "-nostdin", "-y", "-v", "error", *inputs,
              "-c:v", "libx264", "-bf", "0", "-pix_fmt", "yuv420p", *audio_args,
              "-live", "1", "-f", "matroska", file], folder / "fixture.log", 30)
    if rc["status"] != "EXITED":
        raise ValueError("fixture generation failed")
    info = probe(ffprobe, file, "-show_format", "-show_streams", "-count_frames")
    if any(item.get("duration") not in (None, "", "N/A")
           for item in [info["format"], *info["streams"]]):
        raise ValueError("fixture unexpectedly advertises duration")
    if int(info["streams"][0]["nb_read_frames"]) != seconds * 24:
        raise ValueError("fixture frame count")
    if sum(item["codec_type"] == "audio" for item in info["streams"]) != int(audio):
        raise ValueError("fixture audio topology")
    (folder / "fixture.json").write_text(json.dumps(info, indent=2), encoding="utf-8")
    return file


def timestamps(ffprobe, file):
    video = probe(ffprobe, file, "-select_streams", "v:0", "-show_frames",
                  "-show_entries", "frame=best_effort_timestamp_time")["frames"]
    audio = probe(ffprobe, file, "-select_streams", "a:0", "-show_packets",
                  "-show_entries", "packet=pts_time,duration_time,data_hash",
                  "-show_data_hash", "sha256").get("packets", [])
    return [Fraction(frame["best_effort_timestamp_time"]) for frame in video], audio


def compare(ffprobe, source, output, folder):
    original, source_audio = timestamps(ffprobe, source)
    encoded, output_audio = timestamps(ffprobe, output)
    result = {"source_video_pts": list(map(str, original)),
              "output_video_pts": list(map(str, encoded)),
              "source_audio": source_audio, "output_audio": output_audio}
    (folder / "timelines.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    if len(original) != VIDEO_FRAMES or len(encoded) != VIDEO_FRAMES:
        raise ValueError(f"frame count: source={len(original)} output={len(encoded)}")
    if any(y <= x for x, y in zip(encoded, encoded[1:])):
        raise ValueError("duplicate or non-increasing output PTS")
    if any(abs((a-original[0]) - (b-encoded[0])) > Fraction(1, 1000)
           for a, b in zip(original, encoded)):
        raise ValueError("video PTS drift exceeds 1 ms")
    if len(source_audio) != len(output_audio):
        raise ValueError("audio packet count")
    for a, b in zip(source_audio, output_audio):
        if (a["data_hash"] != b["data_hash"] or
                abs(Fraction(a["pts_time"])-original[0]-Fraction(b["pts_time"])+encoded[0]) > Fraction(1, 1000) or
                abs(Fraction(a["duration_time"])-Fraction(b["duration_time"])) > Fraction(1, 1000)):
            raise ValueError("audio packet payload, timing or A/V offset differs")



def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--ffmpeg", required=True, type=Path)
    parser.add_argument("--fixture-only", type=Path)
    args = parser.parse_args()
    ffmpeg = args.ffmpeg.resolve(strict=True)
    ffprobe = ffmpeg.with_name("ffprobe" + ffmpeg.suffix)
    if args.fixture_only:
        for audio in (False, True):
            path = args.fixture_only / ("audio" if audio else "video")
            path.mkdir(parents=True)
            fixture(ffmpeg, ffprobe, path, audio)
        print("PASS durationless audio and video fixture generation")
        return 0

    root = ROOT / ("Results_AV1_Plate_EOF_" + uuid.uuid4().hex[:10])
    root.mkdir()
    summary = {"status": "FAIL", "cases": {}}
    try:
        exe = ROOT / "FilmGrain_Studio.exe"
        proof = ROOT / "CI_PROOF.txt"
        meta = dict(line.split("=",1) for line in proof.read_text(encoding="ascii").splitlines() if "=" in line)
        if hashlib.sha256(exe.read_bytes()).hexdigest() != meta["ExecutableSHA256"]:
            raise ValueError("candidate EXE digest mismatch")
        (root / "CI_PROOF.txt").write_bytes(proof.read_bytes())
        plate = root / "diagnostic plate.mov"
        rc = run([ffmpeg, "-nostdin", "-y", "-v", "error", "-f", "lavfi", "-i",
                  "nullsrc=s=640x360:r=24:d=0.5,format=yuv422p10le,noise=alls=4:allf=t+u",
                  "-c:v", "prores_ks", "-profile:v", "0", plate], root / "plate.log", 25)
        if rc["status"] != "EXITED":
            raise ValueError("diagnostic Plate generation failed")
        adapter = Path(__file__).with_name("Run_RuntimeAdapter.ps1")
        for name, audio, cancellation in (
            ("video-only", False, False), ("video-audio", True, False), ("cancel", False, True)
        ):
            folder = root / (name + " & ( ) ^ % !")
            folder.mkdir()
            try:
                source = fixture(ffmpeg, ffprobe, folder, audio, seconds=8 if cancellation else 2)
                route = "r18-av1-plate-eof-cancel" if cancellation else "r18-av1-plate-eof"
                result = run(["powershell.exe","-NoProfile","-ExecutionPolicy","Bypass",
                              "-File",adapter,"-Exe",exe,"-Root",folder,"-InputFile",source,
                              "-Ffmpeg",ffmpeg,"-Plate",plate,"-ExpectRoute",route], folder / "production.log", 400)
                summary["cases"][name] = result
                if result["status"] != "EXITED":
                    continue
                log = (folder / "production.log").read_text(encoding="utf-8", errors="replace")
                outputs = list((folder / "output").glob("*.mkv"))
                if cancellation:
                    if outputs or "PASS production cancellation after frame=" not in log:
                        raise ValueError("production cancellation proof missing")
                else:
                    if len(outputs) != 1 or "PASS RL-R00b production execution" not in log:
                        raise ValueError("production output or completion proof missing")
                    result["output"] = str(outputs[0])
                    result["output_sha256"] = hashlib.sha256(outputs[0].read_bytes()).hexdigest()
                    if "_AV1_" not in outputs[0].name or "_STR80" not in outputs[0].stem:
                        raise ValueError("unexpected AV1 Grain Plate output name")
                    info = probe(ffprobe, outputs[0], "-select_streams", "v:0", "-show_streams")
                    if info["streams"][0]["codec_name"] != "av1":
                        raise ValueError("output is not AV1")
                    compare(ffprobe, source, outputs[0], folder)
                result["status"] = "PASS"
            except Exception as exc:
                summary["cases"].setdefault(name, {}).update(status="FAIL", reason=repr(exc))
        if all(case["status"]=="PASS" for case in summary["cases"].values()):
            summary["status"] = "PASS"
    except Exception as exc:
        summary["error"] = repr(exc)
    finally:
        (root / "summary.json").write_text(json.dumps(summary,indent=2),encoding="utf-8")
        target = root.with_suffix(".zip")
        with zipfile.ZipFile(target,"w",zipfile.ZIP_DEFLATED) as archive:
            for path in sorted(root.rglob("*")):
                if path.is_file() and path.suffix in (".txt",".log",".json"):
                    archive.write(path,path.relative_to(root))
        print("RESULTS="+str(target))
        print("STATUS="+summary["status"])
    return 0 if summary["status"]=="PASS" else 1


if __name__ == "__main__":
    raise SystemExit(main())
