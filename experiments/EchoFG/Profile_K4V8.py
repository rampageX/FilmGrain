# SPDX-License-Identifier: MIT
import hashlib,json,subprocess,sys,time,uuid,zipfile
from pathlib import Path
root=Path(__file__).resolve().parent
exe=root/"EchoProfile.exe"
def sha(p):
    return hashlib.sha256(p.read_bytes()).hexdigest()
def main():
    out=root/("Results_EchoFG_Profile_"+uuid.uuid4().hex[:8])
    out.mkdir()
    summary={"status":"FAIL","cases":[],"scope":"GPU resident synthetic microbenchmark, no production or quality claim"}
    try:
        summary["exe_sha256"]=sha(exe)
        proof=root/"PROFILE_CI_PROOF.txt"
        if proof.exists():
            summary["ci_proof"]=proof.read_text(encoding="utf-8-sig")
            expected=dict(line.split("=",1) for line in summary["ci_proof"].splitlines() if "=" in line)
            if expected.get("profile_sha256","").lower()!=summary["exe_sha256"]:
                raise RuntimeError("EXE hash differs from CI proof")
        else:
            raise RuntimeError("Missing CI proof")
        summary["shaders_sha256"]={p.name:sha(p) for p in sorted((root/"upstream").glob("*.cso"))}
        if len(summary["shaders_sha256"])!=23:
            raise RuntimeError("Expected 23 shader bytecode files")
        # First 1080p coarse test. Then independent 4K/scale/HDR-code cases.
        cases=[(1920,1080,1,2,"SDR"),(3840,2160,2,2,"SDR"),
               (3840,2160,2,4,"SDR"),(3840,2160,4,4,"SDR"),
               (1920,1080,1,2,"PQ"),(3840,2160,2,2,"PQ")]
        for w,h,fs,ss,sig in cases:
            name=f"{w}x{h}_{sig}_F{fs}_S{ss}"
            c={"case":name,"status":"FAIL"}
            summary["cases"].append(c)
            print("Profiling",name,flush=True)
            args=[str(exe),str(w),str(h),str(fs),str(ss),sig]
            with (out/(name+".log")).open("w",encoding="utf-8") as log:
                log.write(json.dumps(args,ensure_ascii=False)+"\n");log.flush()
                r=subprocess.run(args,stdout=subprocess.PIPE,stderr=log,timeout=180)
            (out/(name+".json")).write_bytes(r.stdout)
            c["exit_code"]=r.returncode
            if r.returncode==0:
                data=json.loads(r.stdout)
                if data["measured_pairs"]!=108 or (data["width"],data["height"],data["flow_scale"],data["synth_scale"],data["signal"])!=(w,h,fs,ss,sig):
                    raise RuntimeError("Profiler result contract mismatch")
                c.update(status="PASS",data=data)
                print("  flow %.3f ms | synth %.3f ms | pair %.3f ms"%(data["flow"]["median_ms"],data["synth"]["median_ms"],data["pair"]["median_ms"]),flush=True)
            elif len(summary["cases"])==1:
                break
        if len(summary["cases"])==len(cases) and all(c["status"]=="PASS" for c in summary["cases"]):
            summary["status"]="PASS"
    except Exception as e:
        import traceback
        summary["error"]=str(e)
        summary["traceback"]=traceback.format_exc()
    finally:
        (out/"summary.json").write_text(json.dumps(summary,ensure_ascii=False,indent=2),encoding="utf-8")
        archive=out.with_suffix(".zip")
        with zipfile.ZipFile(archive,"w",zipfile.ZIP_DEFLATED) as z:
            for p in out.iterdir():
                z.write(p,p.name)
        print("\nSTATUS="+summary["status"]+"\nRESULTS="+str(archive),flush=True)
    return 0 if summary["status"]=="PASS" else 1
if __name__=="__main__":
    sys.exit(main())
