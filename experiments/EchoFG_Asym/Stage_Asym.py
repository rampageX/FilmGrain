#!/usr/bin/env python3
# SPDX-License-Identifier: MIT
"""A11: reuse A10 exactly, set only auxiliary analysis scale."""
import argparse, shutil, subprocess, sys
from pathlib import Path
HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(HERE.parent/'EchoFG_GA'))
from Stage_EGM02 import blob, replace
PIN='cb4b765d075fe9f59f0644232ff8d75a98191521'
OLD=' if(!reverse.Init(d)||!reverse.Ensure(d,w,h))throw std::runtime_error("Reverse flow init");'
NEW=' reverse.SetAnalysisScale(flow.AnalysisScale()*2);\n'+OLD+'\n std::cerr<<"A11_REVERSE_SCALE="<<reverse.AnalysisScale()<<" MAIN_SCALE="<<flow.AnalysisScale()<<"\\n";'
def main():
    p=argparse.ArgumentParser();p.add_argument('--repo',type=Path,required=True);p.add_argument('--out',type=Path,required=True);a=p.parse_args()
    base=HERE.parent/'EchoFG_Bi'/'Stage_Bi.py'
    if blob(base.read_bytes().replace(b'\r\n',b'\n'))!=PIN:raise ValueError('A10 stage source mismatch')
    subprocess.run([sys.executable,str(base),'--repo',str(a.repo),'--out',str(a.out)],check=True)
    for mode in ('Raw','Fixed5'):
        src=a.out/(mode+'_Bi');dst=a.out/(mode+'_Half')
        shutil.copytree(src,dst)
        target=dst/'EchoDropIn.cpp'
        target.write_bytes(replace(target.read_text(encoding='utf-8'),OLD,NEW).encode('utf-8'))
        for path in src.rglob('*'):
            if path.is_file() and path.name!='EchoDropIn.cpp' and path.read_bytes()!=(dst/path.relative_to(src)).read_bytes():raise ValueError('Unexpected source mutation')
    print('A11 source delta: reverse analysis scale only; diagnostic log added.')
if __name__=='__main__':main()
