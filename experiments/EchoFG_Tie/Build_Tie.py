#!/usr/bin/env python3
# SPDX-License-Identifier: MIT
"""EGM04-A9: translation-invariant half-tie quantization of Splat only."""
import argparse,json,shutil,subprocess,sys
from pathlib import Path
HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(HERE.parent/'EchoFG_Center'))
from Build_Center import inventory, manifest, sha, SYNTH, blob, replace
OLD='const int2 d = int2(round(float2(p) + k * vec / float(scale)));'
NEW='const int2 d = p + int2(floor(k * vec / float(scale) + 0.5));'
def main():
    p=argparse.ArgumentParser();p.add_argument('--stage',type=Path,required=True);p.add_argument('--runtimes',type=Path,required=True);p.add_argument('--out',type=Path,required=True);a=p.parse_args()
    stage=a.stage.resolve()/'Raw';rt=a.runtimes.resolve()
    original=(stage/'upstream/cs_echo_synth.hlsl').read_bytes()
    if blob(original)!=SYNTH or (stage/'dropin/cs_echo_synth.hlsl').read_bytes()!=original:raise ValueError('Synth source mismatch')
    d=stage/'tie';shutil.copytree(stage/'dropin',d)
    (d/'cs_echo_synth.hlsl').write_bytes(replace(original.decode('utf-8'),OLD,NEW).encode('utf-8'))
    subprocess.run([str(stage/'CompileDropIn.exe'),str(d)],check=True)
    for m in ('Raw','Fixed5'):
        base=inventory(rt/m)
        if len(base)!=29:raise ValueError('Unexpected baseline inventory')
        for i in range(10,23):
            if i!=14 and sha(d/f'{i}.cso')!=base[f'dropin/{i}.cso']:raise ValueError(f'Unexpected compiled shader change {i}')
        dest=rt/(m+'_Tie');shutil.copytree(rt/m,dest)
        shutil.copyfile(d/'14.cso',dest/'dropin/14.cso')
        if (dest/'dropin/14.cso').read_bytes()[:4]!=b'DXBC':raise ValueError('Bad shader')
        manifest(dest)
        changed={k for k,v in inventory(dest).items() if v!=base[k]}
        if changed!={'dropin/14.cso'}:raise ValueError(f'Isolation failure: {changed}')
    proof={'baseline':'0ab8e8da5afa002060e0b01be5afaa85b798f24e','synth_blob':SYNTH,'old':OLD,'new':NEW,'changed_only':'dropin/14.cso','runtime_files':{d.name:inventory(d) for d in sorted(rt.iterdir()) if d.is_dir()}}
    a.out.write_bytes((json.dumps(proof,indent=2)+'\n').encode('utf-8'))
if __name__=='__main__':main()
