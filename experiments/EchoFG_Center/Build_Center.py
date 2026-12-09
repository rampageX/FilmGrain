#!/usr/bin/env python3
# SPDX-License-Identifier: MIT
# Isolated EGM04-A7: only Holes bytecode changes within each A/B group.
import argparse, hashlib, json, shutil, subprocess, sys
from pathlib import Path
HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(HERE.parent/'EchoFG_GA'))
from Stage_EGM02 import blob, replace
SYNTH='7ad1febc34060f04cfa8cf711457ac79a17d72cd'
MODES=('Raw','Fixed5')
WEIGHTS=(2,5)
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def inventory(p):
    return {f.relative_to(p).as_posix():sha(f) for f in sorted(p.rglob('*')) if f.is_file() and f.name!='SHA256.txt'}
def patch(s,w):
    if w not in WEIGHTS:raise ValueError(w)
    start=s.index('float Agree(int2 p, float2 u)')
    end=s.index('// ---- marks',start)
    frag=s[start:end]
    frag=replace(frag,'s += Lev(SmpA(q + t * u) - SmpC(q - (1.0 - t) * u));',
                 f's += ((x == 0 && j == 0) ? {w}.0 : 1.0) * Lev(SmpA(q + t * u) - SmpC(q - (1.0 - t) * u));')
    frag=replace(frag,'best / 9.0);   // (nine samples summed)',f'best / {8+w}.0);   // weighted mean, normalized to original error units')
    return s[:start]+frag+s[end:]
def manifest(p):
    (p/'SHA256.txt').write_bytes((''.join(f'{h.upper()}  {n.replace(chr(47),chr(92))}\n' for n,h in inventory(p).items())).encode('ascii'))
def main():
    p=argparse.ArgumentParser();p.add_argument('--stage',type=Path,required=True);p.add_argument('--runtimes',type=Path,required=True);p.add_argument('--out',type=Path,required=True);a=p.parse_args()
    stage=a.stage.resolve()/'Raw';rt=a.runtimes.resolve();out=a.out.resolve()
    original=(stage/'upstream/cs_echo_synth.hlsl').read_bytes()
    if blob(original)!=SYNTH or (stage/'dropin/cs_echo_synth.hlsl').read_bytes()!=original:raise ValueError('Synth source mismatch')
    base={m:inventory(rt/m) for m in MODES}
    for m in MODES:
        if len(base[m])!=29:raise ValueError('Unexpected baseline inventory')
    for w in WEIGHTS:
        d=stage/f'center{w}';shutil.copytree(stage/'dropin',d)
        (d/'cs_echo_synth.hlsl').write_bytes(patch(original.decode('utf-8'),w).encode('utf-8'))
        subprocess.run([str(stage/'CompileDropIn.exe'),str(d)],check=True)
        for m in MODES:
            dest=rt/f'{m}_Center{w}';shutil.copytree(rt/m,dest)
            for i in range(10,23):
                if i!=17 and sha(d/f'{i}.cso')!=base[m][f'dropin/{i}.cso']:raise ValueError(f'Unexpected compiled shader change {i}')
            shutil.copyfile(d/'17.cso',dest/'dropin/17.cso')
            if (dest/'dropin/17.cso').read_bytes()[:4]!=b'DXBC':raise ValueError('Bad shader')
            manifest(dest)
            changed={k for k,v in inventory(dest).items() if v!=base[m][k]}
            if changed!={'dropin/17.cso'}:raise ValueError(f'Isolation failure: {changed}')
    if sha(rt/'Raw_Center2/dropin/17.cso')==sha(rt/'Raw_Center5/dropin/17.cso'):raise ValueError('Weights compiled identically')
    proof={'baseline':'0ab8e8da5afa002060e0b01be5afaa85b798f24e','synth_blob':SYNTH,'weights':list(WEIGHTS),'changed_only':'dropin/17.cso','runtime_files':{d.name:inventory(d) for d in sorted(rt.iterdir()) if d.is_dir()}}
    out.write_bytes((json.dumps(proof,indent=2)+'\n').encode('utf-8'))
if __name__=='__main__':main()
