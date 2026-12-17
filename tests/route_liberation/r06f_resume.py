"""Resume exactly the R06f C9L5 case after its test-only naming failure."""
import argparse
import io
import json
import os
from pathlib import Path
import subprocess
import sys
import uuid
import zipfile

import route_benchmark as rb
from runtime_batch import validate_plan
from runtime_smoke import (actual_route, packets, probe, validate_av1_grade_name,
                           verify, verify_r03_packets)

ROUTE="r04-av1-hdr-grade-bars-sub-gpu-fruc"
CASE="A11_AV1_HDR_BARS_SUB_GPU_GRADE_FRUC"
BATCH="Results_RL_Batch_bb28962e8696"
INNER="Results_RL_R00b_36343d1551c5"
PREVIOUS_SHA="ab537a95aaef6dea8e1d7d97c57c1c2eca7016b827c7a2ef002eb3a89a294ab9"
MANIFEST_SHA="d5655adde65d019e54314d55028bd5797200a8413f8ff3ac1ccc857431a8ee32"
EXPECTED_SIZE=101269446


def assert_hash(path, expected):
    if not path.is_file() or rb.sha256(path)!=expected:
        raise ValueError("Missing or changed original asset: "+str(path))


def main():
    p=argparse.ArgumentParser(description=__doc__)
    for key in ("candidate","ffmpeg","out"):
        p.add_argument("--"+key,type=Path,required=True)
    a=p.parse_args()
    out=a.out.resolve()
    previous=out/(BATCH+".zip")
    assert_hash(previous,PREVIOUS_SHA)
    with zipfile.ZipFile(previous) as z:
        batch=json.loads(z.read("summary.json"))
        with zipfile.ZipFile(io.BytesIO(z.read(CASE+"/"+INNER+".zip"))) as inner:
            summary=json.loads(inner.read("summary.json"))
            log=inner.read("runtime.log")
    if batch["manifest_sha256"]!=MANIFEST_SHA or summary["expect_route"]!=ROUTE or summary["process"]["status"]!="PASS" or summary["error"]!="ValueError('AV1 final LUT route name differs')":
        raise ValueError("Unexpected original result")
    manifests=[f for f in sorted(out.glob("R05_hdr_grade_inputs_*/manifest.json")) if rb.sha256(f)==MANIFEST_SHA]
    if not manifests:
        raise FileNotFoundError("Original manifest not found")
    manifest=manifests[0]
    cases=validate_plan(json.loads(manifest.read_text(encoding="utf-8-sig")))
    if len(cases)!=1 or cases[0]["id"]!=CASE or cases[0]["expect_route"]!=ROUTE:
        raise ValueError("Unexpected original case")
    source=Path(cases[0]["source"]).resolve()
    lut=Path(cases[0]["lut"]).resolve()
    ffmpeg=a.ffmpeg.resolve()
    ffprobe=ffmpeg.with_name("ffprobe.exe")
    for path,key in ((source,"source"),(lut,"lut"),(a.candidate,"exe"),(ffmpeg,"ffmpeg"),(ffprobe,"ffprobe")):
        assert_hash(path,summary[key+"_sha256"])
    original_root=out/BATCH/CASE/INNER/"isolated & ( ) ^ % !"
    outputs=list((original_root/"output").glob("*.mkv"))
    if not outputs:
        print("Old validation cleanup removed the output. Re-run ONLY the original case; all asset hashes verified.",flush=True)
        return subprocess.call([sys.executable,str(rb.HERE/"runtime_batch.py"),"--manifest",str(manifest),"--candidate",str(a.candidate.resolve()),"--ffmpeg",str(ffmpeg),"--out",str(out),"--visual-gate","--run"],shell=False)
    if len(outputs)!=1:
        raise ValueError("Multiple old outputs; no automatic replacement")
    output=outputs[0]
    validate_av1_grade_name(output.name,ROUTE)
    if output.stat().st_size!=EXPECTED_SIZE:
        raise ValueError("Original output size differs from recorded remux")
    print("Existing output found: verify only, no re-encode.",flush=True)
    root=out/("Results_RL_Batch_"+uuid.uuid4().hex[:12])
    folder=root/CASE/INNER
    folder.mkdir(parents=True)
    (folder/"runtime.log").write_bytes(log)
    summary.pop("error",None)
    summary.update(status="FAIL",gpu="ATTEMPTED",visual="NOT_RUN",output=str(output),original_result_sha256=PREVIOUS_SHA,
                   resume="existing output; original hash was not recorded, name and size match original remux")
    visual="NOT_RUN"
    try:
        before=probe(source,ffprobe)
        after=probe(output,ffprobe)
        for name,value in (("source_probe.json",before),("output_probe.json",after)):
            (folder/name).write_text(json.dumps(value,indent=2),encoding="utf-8")
        summary["output_sha256"]=rb.sha256(output)
        summary["checks"]=verify(before,after,True,ROUTE)
        summary["checks"].update(verify_r03_packets(before,after,packets(source,ffprobe),packets(output,ffprobe),ROUTE))
        summary["actual_route"]=actual_route(log.decode("utf-8",errors="replace"),ROUTE,before)
        if list(original_root.rglob("__FGS_G05D_*.hook")) or list(original_root.rglob("__FGS_G04C_*.cube")):
            raise ValueError("shader residue")
        summary.update(status="PASS",gpu="PASS")
        print("Inspect:",output,flush=True)
        if os.name=="nt":
            try:os.startfile(str(output))
            except OSError:pass
        visual="PASS" if input("Colour, grain, black bars and both timed captions correct? [y/N] ").strip().lower()=="y" else "FAIL"
    except (Exception,KeyboardInterrupt) as exc:
        summary.update(status="FAIL",error=repr(exc))
    inner_zip=rb.package(folder,summary)
    ok=summary["status"]=="PASS" and visual=="PASS"
    result={"schema":1,"status":"PASS" if ok else "FAIL","visual":"FIRST_CASE_PASS" if visual=="PASS" else "NOT_RUN",
            "manifest_sha256":MANIFEST_SHA,"results":[{"id":CASE,"status":"PASS" if ok else "FAIL","summary":summary,"visual":visual,"archive":str(inner_zip.relative_to(root))}]}
    with zipfile.ZipFile(root.with_suffix(".zip"),"w",compression=zipfile.ZIP_DEFLATED) as z:
        z.writestr("summary.json",json.dumps(result,indent=2))
        z.write(inner_zip,str(inner_zip.relative_to(root)))
    print("Results:",root.with_suffix(".zip"))
    return 0 if ok else 1


if __name__=="__main__":
    sys.exit(main())
