# SPDX-License-Identifier: MIT
# Physical D3D11 regression: exact source frames, cut guard, tail and range.
import argparse, array, json, re, subprocess, sys
from pathlib import Path


def frame(w,h,depth,full,index):
    factor=1<<(depth-8); lo=0 if full else 16*factor; hi=((1<<depth)-1) if full else 235*factor
    y=[lo if index<3 else hi]*(w*h)
    if index<3:
        for j in range(18,54):
            for i in range(8+index*9,40+index*9): y[j*w+i]=hi
    values=y+[128*factor]*(w*h//2)
    if depth==8:return bytes(values)
    a=array.array('H',values)
    if sys.byteorder!='little':a.byteswap()
    return a.tobytes()


def main():
    p=argparse.ArgumentParser();p.add_argument('--root',type=Path,required=True);p.add_argument('--report',type=Path,required=True);a=p.parse_args()
    a.report.mkdir(parents=True,exist_ok=True)
    for mode in ('EchoFGProfile','OccFGv2'):
        exe=a.root/('_'+mode)/'EchoDropIn.exe'
        for signal,depth in [('SDR',8),('PQ',10),('HLG',10)]:
            for full in (False,True):
                tag='FULL' if full else 'LIMITED';w,h=128,72
                chroma='420mpeg2' if depth==8 else '420p10'
                hdr=f'YUV4MPEG2 W{w} H{h} F30:1 Ip A1:1 C{chroma} XCOLORRANGE={tag}\n'.encode()
                src=[frame(w,h,depth,full,i) for i in range(5)]
                data=hdr.rstrip(b'\n')+b' XFGS_PTS=1:1:30\n'+b''.join(f'FRAME XPTS={i} XDURATION=1\n'.encode()+x for i,x in enumerate(src))
                run=subprocess.run([str(exe),'60','1',signal,'PC' if full else 'TV','10','2','--bidirectional','--grain-aware'],input=data,capture_output=True,timeout=120)
                name=f'{mode}-{signal}-{tag}';(a.report/(name+'.log')).write_bytes(run.stderr)
                if run.returncode:raise RuntimeError(f'{name}: native run failed ({run.returncode})')
                header,body=run.stdout.split(b'\n',1)
                assert header+b'\n'==hdr.replace(b'F30:1',b'F60:1'),name
                size=len(src[0]);out=[]
                while body:
                    assert body.startswith(b'FRAME\n') and len(body)>=6+size,name
                    out.append(body[6:6+size]);body=body[6+size:]
                assert len(out)==10 and out[::2]==src and out[-1]==src[-1],name
                match=re.search(rb'ECHO_STATS=(\{[^\r\n]+\})',run.stderr);assert match,name
                stat=json.loads(match[1]);assert stat['guarded_frames']>=1 and stat['generated_frames']>=1,name
                assert b'ECHO_GPU_TIMING ' in run.stderr,name
                assert re.search(rb'ECHO_GPU_TIMING [^\r\n]*\r?\nECHO_STATS=',run.stderr),name
                if mode=='OccFGv2':assert b'OCCFGV2 upstream=' in run.stderr,name
                print('PASS',name,stat,flush=True)
if __name__=='__main__':main()
