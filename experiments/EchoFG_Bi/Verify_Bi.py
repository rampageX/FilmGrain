#!/usr/bin/env python3
# SPDX-License-Identifier: MIT
import argparse,json,sys
from pathlib import Path
HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(HERE.parent/'EchoFG_Center'))
from Build_Center import inventory
def main():
    p=argparse.ArgumentParser();p.add_argument('--runtimes',type=Path,required=True);p.add_argument('--out',type=Path,required=True);a=p.parse_args()
    data={d.name:inventory(d) for d in sorted(a.runtimes.iterdir()) if d.is_dir()}
    expected={'dropin/13.cso','dropin/14.cso'}
    for m in ('Raw','Fixed5'):
        b,v=data[m],data[m+'_Bi']
        if len(b)!=29 or set(b)!=set(v):raise ValueError('Inventory mismatch')
        changed={k for k in b if b[k]!=v[k]}
        shaders={k for k in changed if k.endswith('.cso')}
        if shaders!=expected or 'EchoDropIn.exe' not in changed or changed-expected-{'EchoDropIn.exe','EchoProducer.exe'}:raise ValueError('Isolation failure: '+str(changed))
    a.out.write_text(json.dumps({'baseline':'0ab8e8da5afa002060e0b01be5afaa85b798f24e','changed_shaders':sorted(expected),'runtime_files':data},indent=2)+'\n',encoding='utf-8')
if __name__=='__main__':main()
