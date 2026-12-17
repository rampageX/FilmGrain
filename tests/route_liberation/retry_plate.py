"""R01a retry: reuse only an explicitly selected, verified prior baseline; run ONE candidate."""
import argparse
import io
import json
from pathlib import Path
import re
import subprocess
import sys
import zipfile
import route_benchmark as rb

def prior(zip_path):
    with zipfile.ZipFile(zip_path) as z:
        summary=json.loads(z.read("summary.json"))
        bases=[r for r in summary["results"] if r["id"]=="BASE" and r["status"]=="PASS"]
        if len(bases)!=1:
            raise ValueError("No unique passed BASE case")
        b=bases[0]
        with zipfile.ZipFile(io.BytesIO(z.read(b["archive"].replace("\\","/")))) as inner:
            s=json.loads(inner.read("summary.json"))
            if s!=b["summary"] or s["status"]!="PASS" or s["actual_route"]!="EXISTING" or s["lut_sha256"] is not None:
                raise ValueError("Baseline proof does not match")
            if s["exe_sha256"]!="0360b8cfa934dba1670c4d9b63ddabb5eb3fc3bb6c7edcecf696f64b982df233":
                raise ValueError("Not the verified v5.1.11 baseline")
            if any(s["checks"].get(k)!="PASS" for k in ("format_and_frame_count","known_color_tags","packet_timeline","duration")):
                raise ValueError("Baseline checks incomplete")
            p=json.loads(inner.read("source_probe.json"))
            source=Path(p["format"]["filename"])
            log=inner.read("runtime.log").decode("utf-8-sig",errors="replace")
            commands=[l for l in log.splitlines() if l.startswith("[Process] args=") and '"hevc_nvenc"' in l]
            if len(commands)!=1:
                raise ValueError("Missing unique baseline command")
            inputs=re.findall(r'(?:^|\s)"-i"\s+"([^"]+)"',commands[0])
            if len(inputs)!=2:
                raise ValueError("Expected two explicit baseline inputs")
            plate=Path(inputs[1])
            identity=[l for l in log.splitlines() if l.startswith("GPU=")]
            if len(identity)!=1:
                raise ValueError("Missing GPU identity")
            return s,source,plate,identity[0]

def verify_inputs(s,source,plate,ffmpeg):
    for path,key in ((source,"source_sha256"),(plate,"plate_sha256"),(ffmpeg,"ffmpeg_sha256"),(ffmpeg.with_name("ffprobe.exe"),"ffprobe_sha256")):
        if not path.is_file() or rb.sha256(path)!=s[key]:
            raise ValueError("Baseline input/tool changed or missing: "+str(path))

def main():
    p=argparse.ArgumentParser()
    p.add_argument("--prior",type=Path,required=True)
    p.add_argument("--exe",type=Path,required=True)
    p.add_argument("--ffmpeg",type=Path,required=True)
    p.add_argument("--out",type=Path,required=True)
    a=p.parse_args()
    s,source,plate,identity=prior(a.prior)
    verify_inputs(s,source,plate,a.ffmpeg)
    print("Verified previous BASE: source, Plate, FFmpeg and FFprobe SHA256.",flush=True)
    print("Previous GPU:",identity,flush=True)
    print("BASE output:",s["output"],flush=True)
    # Do not claim same GPU environment until the new run's own identity is checked.
    manifest={"schema":1,"cases":[{"id":"CANDIDATE","label":"candidate","source":str(source),"plate":str(plate),"expect_route":"plate-direct"}]}
    a.out.mkdir(parents=True,exist_ok=True)
    import uuid
    path=a.out/("RL_Retry_"+uuid.uuid4().hex[:12]+".json")
    path.write_text(json.dumps(manifest,ensure_ascii=False),encoding="utf-8")
    print("Running one candidate only; previous BASE is retained.",flush=True)
    return subprocess.run([sys.executable,str(Path(__file__).with_name("runtime_batch.py")),"--manifest",str(path),"--candidate",str(a.exe),"--ffmpeg",str(a.ffmpeg),"--out",str(a.out),"--run"],shell=False).returncode

if __name__=="__main__":
    sys.exit(main())
