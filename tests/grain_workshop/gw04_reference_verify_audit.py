"""Run actual isolated .NET verifier against pinned Windows CI native media evidence."""
import json
import re
import subprocess
import sys
from pathlib import Path

exe, root, output = map(Path, sys.argv[1:4])
output.mkdir(parents=True, exist_ok=True)
report = {}

def run(trace, clock, table, label, reject=False):
    p = subprocess.run([str(exe), str(trace), str(clock), str(table)], capture_output=True, text=True, timeout=60)
    (output/(label+".log")).write_text(p.stdout+p.stderr,encoding="utf-8")
    if reject:
        assert p.returncode and "Workshop reference proof:" in p.stderr,(label,p.returncode,p.stdout,p.stderr)
    else:
        assert p.returncode == 0,(label,p.stderr)
        hash_, shown, hidden, reused, fields = p.stdout.strip().split()
        return dict(hash=hash_,shown=int(shown),hidden=int(hidden),reused=int(reused),fields=int(fields))

for mode in ("limited8","full10"):
    base = list(root.rglob(mode+"-base-frames.json"))
    # Both visible-frame and native GOP evidence are retained. Select native directory.
    base = [p for p in base if p.parent.name == "GW04NativeModelMedia"]
    assert len(base)==1,base
    d = base[0].parent
    frames=json.loads(base[0].read_text(encoding="utf-8"))
    pts=[f["pts"] for f in frames["frames"]]
    num,den=frames["streams"][0]["time_base"].split("/")
    end=pts[-1]+frames["frames"][-1]["duration"]
    clock=output/(mode+".clock")
    clock.write_text(f"{num} {den} {end}\n"+"\n".join(map(str,pts))+"\n",encoding="ascii")
    source=d/(mode+"-base.trace.log")
    actual=d/(mode+"-output.trace.log")
    table=d/(mode+".tbl")
    b=run(source,clock,"-",mode+"-base")
    a=run(actual,clock,table,mode+"-final")
    assert b["hash"]==a["hash"] and a["shown"]==96 and a["hidden"]==a["reused"]==47 and a["fields"]==2734,(b,a)
    raw=actual.read_text(encoding="utf-8")
    # Tamper syntax and presentation independently; verification must fail.
    for field in ("grain_seed","clip_to_restricted_range","ar_coeffs_y_plus_128[0]","cb_offset","frame_to_show_map_idx"):
        pattern=r"(\b"+re.escape(field)+r"\s+[01]+\s+=\s+)(\d+)"
        changed,n=re.subn(pattern,lambda m:m[1]+str(int(m[2])^1),raw,count=1)
        assert n==1,field
        bad=output/(mode+"-bad.trace.log")
        bad.write_text(changed,encoding="utf-8")
        run(bad,clock,table,mode+"-reject-"+field.replace("[","_").replace("]",""),True)
    changed,n=re.subn(r"(Packet:.*?pts )0,",r"\g<1>1,",raw,count=1)
    assert n==1
    bad=output/(mode+"-bad.trace.log");bad.write_text(changed,encoding="utf-8")
    run(bad,clock,table,mode+"-reject-pts",True)
    bad.unlink()
    report[mode]=dict(a,topology_match=True,negative_tests=6)
    print("PASS Framework actual reference verification",mode,report[mode],flush=True)
(output/"report.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
