"""Sequential runtime cases with per-output visual gates when requested. No commands from JSON."""
import argparse
import json
import os
import re
from pathlib import Path
import subprocess
import sys
import threading
import uuid
import zipfile

import route_benchmark as rb

HERE = Path(__file__).resolve().parent


def validate_plan(data):
    if data.get("schema") != 1 or not isinstance(data.get("cases"), list) or not data["cases"]:
        raise ValueError("invalid/empty runtime plan")
    if len(data["cases"]) > 12:
        raise ValueError("split oversized runtime batch; maximum 12 cases")
    seen = set()
    for row in data["cases"]:
        cid = row["id"]
        if not re.fullmatch("[A-Za-z0-9_-]+",cid) or cid in seen:
            raise ValueError("invalid/duplicate case id")
        seen.add(cid)
        if not row.get("source") or row.get("label") not in {"baseline","candidate"}:
            raise ValueError("missing source or label")
        if row.get("expect_route","any") not in {"any","plate-direct","plate-existing","lut-cpu","lut-gpu","lut-plate-cpu","lut-plate-gpu","hdr-existing","hdr-direct","hdr-pc-overlay","hdr-tv-overlay","hdr-hlg-pc-overlay","hdr-hlg-tv-overlay","r21-ai-pc-overlay","r21-ai-tv-overlay","r03-fruc-grade","r03-cpu-tone-grade","r04-hevc","r04-h264","r04-hevc-fruc","r04-h264-fruc","r04-hevc-grade","r04-hdr-grade-fruc","r04-av1","r04-av1-fruc","r04-av1-hdr","r04-av1-hdr-fruc","r04-av1-grade-cpu","r04-av1-grade-gpu-fruc","r04-av1-hdr-grade-cpu","r04-av1-hdr-grade-gpu-fruc","r04-av1-hdr-resize-grade-cpu","r04-av1-hdr-resize-grade-gpu-fruc","r04-av1-hdr-resize-grade-crop-gpu-fruc","r04-av1-hdr-grade-standalone-crop-gpu-fruc","r04-av1-hdr-grade-bars-sub-gpu-fruc","r09-hevc-hdr-grain","r09-av1-hdr-grain","r09-hevc-hdr-plate","r09-hevc-hdr-plate-resize-lut","r10-hevc-plate","r10-h264-plate","r10-x264-plate","r10-hevc-plate-lut","r10-hevc-plate-fruc","r10-h264-plate-fruc","r10-hevc-plate-hdr","r10-hevc-plate-field","r10-hevc-plate-vfr"}:
            raise ValueError("unknown route expectation")
        if row.get("expect_route","any").startswith("plate-") and not row.get("plate"):
            raise ValueError("missing Plate")
        if row.get("expect_route","any").startswith("lut-") and (not row.get("lut") or bool(row.get("plate")) != row.get("expect_route","any").startswith("lut-plate-")):
            raise ValueError("missing LUT or mismatched Plate")
        if row.get("expect_route","any").startswith("hdr-") and (row.get("plate") or row.get("lut")):
            raise ValueError("R01h first smoke excludes Plate and LUT")
        if row.get("expect_route","any").startswith("r03-") and (not row.get("plate") or not row.get("lut")):
            raise ValueError("R03 grade requires both assets")
        route=row.get("expect_route","any")
        if route.startswith("r04-") and (row.get("plate") or bool(row.get("lut"))!=(route in {"r04-hevc-grade","r04-hdr-grade-fruc","r04-av1-grade-cpu","r04-av1-grade-gpu-fruc","r04-av1-hdr-grade-cpu","r04-av1-hdr-grade-gpu-fruc","r04-av1-hdr-resize-grade-cpu","r04-av1-hdr-resize-grade-gpu-fruc","r04-av1-hdr-resize-grade-crop-gpu-fruc","r04-av1-hdr-grade-standalone-crop-gpu-fruc","r04-av1-hdr-grade-bars-sub-gpu-fruc"})):
            raise ValueError("R04 digital asset mismatch")
        if route.startswith("r09-") and (bool(row.get("plate"))!=("-plate" in route) or bool(row.get("lut"))!=route.endswith("-lut")):
            raise ValueError("R09 asset mismatch")
        if route.startswith("r10-") and (not row.get("plate") or bool(row.get("lut"))!=route.endswith("-lut")):
            raise ValueError("R10 asset mismatch")
        if "group" in row and (not isinstance(row["group"],str) or not re.fullmatch("[A-Za-z0-9_-]+",row["group"])):
            raise ValueError("invalid group")
        if set(row)-{"id","source","label","expect_route","plate","lut","group"}:
            raise ValueError("unknown case fields")
    return data["cases"]


def gated(cases, dispatch):
    results = []
    failed_groups=set()
    aborted=False
    for row in cases:
        group=row.get("group","default")
        if aborted or group in failed_groups:
            results.append({"id":row["id"],"status":"NOT_RUN","reason":"cancelled" if aborted else "earlier case in group did not pass"})
            continue
        try:
            result = dispatch(row)
            if result.get("status") not in {"PASS","FAIL","BLOCKED"}:
                raise ValueError("invalid result status")
            results.append(dict(result,id=row["id"]))
        except KeyboardInterrupt as exc:
            aborted=True
            results.append({"id":row["id"],"status":"FAIL","reason":repr(exc)})
        except Exception as exc:
            results.append({"id":row["id"],"status":"FAIL","reason":repr(exc)})
        if results[-1]["status"]!="PASS":failed_groups.add(group)
    return results


def review_output(case_id, output, opener=None, confirm=None):
    """Only explicit confirmation of this output counts as visual PASS."""
    print("Inspect output:",case_id,output,flush=True)
    if not output or not Path(output).is_file():
        print("Visual output missing.",flush=True)
        return "FAIL"
    if opener is None and os.name=="nt":
        opener=os.startfile
    if opener is not None:
        try:
            opener(str(output))
        except OSError as exc:
            print("Player launch failed; open the displayed path manually:",exc,flush=True)
    else:
        print("Open the displayed path manually.",flush=True)
    if confirm is None:
        confirm=input
    return "PASS" if confirm("Colour, grain and motion correct for "+case_id+"? [y/N] ").strip().lower()=="y" else "FAIL"


def visual_status(results):
    states=[r.get("visual","NOT_RUN") for r in results]
    if "FAIL" in states:return "FAIL"
    if states and all(v=="PASS" for v in states):return "ALL_CASES_PASS"
    if "PASS" in states:return "PARTIAL"
    return "NOT_RUN"


def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--manifest",type=Path,required=True)
    p.add_argument("--baseline",type=Path)
    p.add_argument("--candidate",type=Path)
    p.add_argument("--ffmpeg",type=Path)
    p.add_argument("--out",type=Path,default=Path.cwd()/"RouteBenchmarkResults")
    p.add_argument("--run",action="store_true")
    p.add_argument("--visual-gate",action="store_true",help="Open and confirm every successful output before the next case")
    a=p.parse_args()
    cases=validate_plan(json.loads(a.manifest.read_text(encoding="utf-8-sig")))
    if not a.run:
        print(json.dumps({"status":"NOT_RUN","cases":cases},ensure_ascii=True,indent=2))
        return 0
    root=a.out.resolve()/("Results_RL_Batch_"+uuid.uuid4().hex[:12])
    root.mkdir(parents=True,exist_ok=False)
    cancel=threading.Event()
    def dispatch(row):
        exe=a.baseline if row["label"]=="baseline" else a.candidate
        if exe is None or not exe.is_file():
            return {"status":"BLOCKED","reason":"selected executable missing"}
        case=root/row["id"]
        case.mkdir()
        argv=[sys.executable,HERE/"runtime_smoke.py","--run","--exe",exe.resolve(),
              "--source",Path(row["source"]).resolve(),"--out",case,
              "--expect-route",row.get("expect_route","any")]
        for key in ("plate","lut"):
            if row.get(key):argv += ["--"+key,Path(row[key]).resolve()]
        if a.ffmpeg:argv+=["--ffmpeg",a.ffmpeg.resolve()]
        print("Running:",row["id"],flush=True)
        p=rb.run_process(argv,Path.cwd(),root/(row["id"]+".log"),900,cancel)
        files=list(case.glob("Results_*.zip"))
        if len(files)!=1:
            return {"status":"FAIL","reason":"missing unique case diagnostics","process":p}
        with zipfile.ZipFile(files[0]) as z:
            summary=json.loads(z.read("summary.json"))
        ok=p["status"]=="PASS" and summary.get("status")=="PASS" and summary.get("gpu")=="PASS"
        visual="NOT_RUN"
        if ok and a.visual_gate:
            visual=review_output(row["id"],summary.get("output"))
            ok=visual=="PASS"
        return {"status":"PASS" if ok else "FAIL","summary":summary,"visual":visual,"archive":str(files[0].relative_to(root))}
    results=gated(cases,dispatch)
    status="PASS" if all(x["status"]=="PASS" for x in results) else "FAIL"
    summary={"schema":1,"status":status,"visual":visual_status(results),"results":results,"manifest_sha256":rb.sha256(a.manifest)}
    (root/"summary.json").write_text(json.dumps(summary,ensure_ascii=False,indent=2),encoding="utf-8")
    archive=root.with_suffix(".zip")
    with zipfile.ZipFile(archive,"w",compression=zipfile.ZIP_DEFLATED) as z:
        for f in sorted(root.glob("*.log")):z.write(f,f.name)
        z.write(root/"summary.json","summary.json")
        if any(row.get("expect_route","").startswith("r10-") for row in cases):
            z.write(a.manifest,"manifest.json")
            for f in sorted(a.manifest.parent.iterdir()):
                if f.is_file() and f.suffix in {".log",".txt"}:z.write(f,"fixture_diagnostics/"+f.name)
        for f in sorted(root.glob("*/Results_*.zip")):z.write(f,str(f.relative_to(root)))
    print("Results:",archive)
    return 0 if status=="PASS" else 1


if __name__=="__main__":
    sys.exit(main())
