#!/usr/bin/env python3
# SPDX-License-Identifier: MIT
"""CPU-only probe of the built native entry; no GPU or mocked executable."""
import argparse, subprocess
from pathlib import Path
def main():
    p=argparse.ArgumentParser();p.add_argument('--runtime',type=Path,required=True);a=p.parse_args()
    exe=a.runtime.resolve()/'EchoDropIn.exe'
    for sig,depth in [('SDR','420mpeg2'),('PQ','420p10'),('HLG','420p10')]:
        header=f'YUV4MPEG2 W1920 H1080 F24000:1001 Ip A1:1 C{depth} XCOLORRANGE=LIMITED\n'.encode()
        expected=header.replace(b'F24000:1001',b'F60000:1001')
        base=[str(exe),'60000','1001',sig,'TV','10','2']
        for grain in (False,True):
            for bi in (False,True):
                flags=(['--grain-aware'] if grain else [])+(['--bidirectional'] if bi else [])
                r=subprocess.run(base+flags+['--contract-probe'],input=header,capture_output=True,check=True)
                assert r.stdout==expected,(sig,flags,r.stdout)
                assert f'ECHO_MOTION grain_aware={int(grain)} bidirectional={int(bi)}'.encode() in r.stderr
        for bad in (['--grain-aware','--grain-aware'],['--bidirectional','--bidirectional'],['--unexpected'],['--grain-aware','cpu']):
            r=subprocess.run(base+bad+['--contract-probe'],input=header,capture_output=True)
            assert r.returncode!=0 and not r.stdout,(sig,bad)
    print('PASS EGM06 native four combinations, SDR/PQ/HLG, legacy header, invalid option rejection; GPU NOT_RUN')
if __name__=='__main__':main()
