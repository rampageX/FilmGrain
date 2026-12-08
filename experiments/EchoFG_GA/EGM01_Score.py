#!/usr/bin/env python3
# SPDX-License-Identifier: MIT
# Score withheld midpoint luma, with distinct grain / structure metrics.
import argparse, json, math, subprocess
from contextlib import contextmanager
from pathlib import Path
import numpy as np
from scipy.ndimage import gaussian_filter, distance_transform_edt

def probe(ffprobe,path):
    d=json.loads(subprocess.check_output([ffprobe,'-v','error','-select_streams','v:0','-show_streams','-show_frames','-show_entries','stream=width,height,pix_fmt,color_range,color_space,color_transfer,color_primaries,r_frame_rate:frame=pts_time','-of','json',str(path)]))
    return d['streams'][0], [float(x['pts_time']) for x in d['frames']]
@contextmanager
def decoder(ffmpeg,path):
    p=subprocess.Popen([ffmpeg,'-hide_banner','-loglevel','error','-i',str(path),'-map','0:v:0','-an','-sn','-fps_mode','passthrough','-f','rawvideo','-pix_fmt','yuv420p','-'],stdout=subprocess.PIPE)
    try:
        yield p.stdout
        if p.stdout.read(1):raise ValueError('Unexpected additional frames')
        if p.wait():raise RuntimeError('Decode failed')
    finally:
        p.stdout.close()
        if p.poll() is None:p.kill();p.wait()
def frame(s,w,h):
    b=s.read(w*h*3//2)
    if len(b)!=w*h*3//2:raise EOFError('Incomplete frame')
    return b,np.frombuffer(b,dtype=np.uint8,count=w*h).reshape(h,w).astype(np.float32)/219-16/219

def ssim_map(x,y):
    # Gaussian weighted SSIM (sigma=1.5, truncated at 3.5 sigma), legal-range luma normalized.
    f=lambda a:gaussian_filter(a,1.5,truncate=3.5)
    a,b=f(x),f(y);va=np.maximum(f(x*x)-a*a,0);vb=np.maximum(f(y*y)-b*b,0);cov=f(x*y)-a*b
    return ((2*a*b+.01**2)*(2*cov+.03**2))/((a*a+b*b+.01**2)*(va+vb+.03**2))
def regions(ids,v,t):
    c=ids[t];h,w=c.shape;y,x=np.indices(c.shape,dtype=np.int32)
    dx,dy=v[c].transpose(2,0,1);visible=[]
    for sign in (-1,1):
        xx=x+sign*dx;yy=y+sign*dy
        visible.append((xx>=0)&(xx<w)&(yy>=0)&(yy<h)&(ids[t+sign][np.clip(yy,0,h-1),np.clip(xx,0,w-1)]==c))
    # A midpoint may lack a matching visible surface in either endpoint.
    occlusion=~(visible[0]&visible[1]);edge=(distance_transform_edt(c==1)<=6)&(distance_transform_edt(c!=1)<=6)
    return {'all':np.ones(c.shape,bool),'edge':edge,'occlusion':occlusion,'wire':c==2,'background':(c==0)&~edge&~occlusion}
def main():
    ap=argparse.ArgumentParser();ap.add_argument('--fixture',type=Path,required=True);ap.add_argument('--candidate',type=Path,required=True);ap.add_argument('--out',type=Path,required=True);ap.add_argument('--ffmpeg',default='ffmpeg');ap.add_argument('--ffprobe',default='ffprobe');ap.add_argument('--oracle-self-test',action='store_true',help='Score clean truth itself, skipping original-frame identity only');a=ap.parse_args()
    if a.out.exists():raise FileExistsError(a.out)
    cfg=json.loads((a.fixture/'EGM01_fixture.json').read_text());w,h=cfg['size'];n=cfg['truth_frames'];profile=cfg['profile']
    truth=a.fixture/'EGM01_clean_truth_60.mkv';source=a.fixture/f'EGM01_{profile}_input_30.mkv';data=np.load(a.fixture/'EGM01_truth_masks.npz');ids=data['ids'];v=data['velocity']
    if ids.shape!=(n,h,w):raise ValueError('Truth mask shape mismatch')
    if a.oracle_self_test and a.candidate.resolve()!=truth.resolve():raise ValueError('Oracle mode only accepts the clean truth itself')
    metadata={}
    for key,path,rate,count in [('truth',truth,60,n),('source',source,30,cfg['input_frames']),('candidate',a.candidate,60,n)]:
        m,pts=probe(a.ffprobe,path);metadata[key]=m
        if (m['width'],m['height'],m['pix_fmt'])!=(w,h,'yuv420p') or len(pts)!=count:raise ValueError(f'{key} geometry / format / count mismatch')
        if any(abs(p-i/rate)>0.0011 for i,p in enumerate(pts)):raise ValueError(f'{key} timeline mismatch')
    stats={};identical=0;grain=[]
    with decoder(a.ffmpeg,truth) as tr,decoder(a.ffmpeg,source) as so,decoder(a.ffmpeg,a.candidate) as ca:
        for t in range(n):
            _,x=frame(tr,w,h);b,y=frame(ca,w,h)
            if t%2==0:
                s,_=frame(so,w,h);identical+=int(s==b);continue
            xs=gaussian_filter(x,1.2);ys=gaussian_filter(y,1.2);ss=ssim_map(x,y);ss_struct=ssim_map(xs,ys)
            grain.append(float(np.sqrt(np.mean(((y-ys)-(x-xs))**2))))
            for k,m in regions(ids,v,t).items():
                acc=stats.setdefault(k,dict(n=0,sse=0.,smooth_sse=0.,ssim=0.,smooth_ssim=0.));acc['n']+=int(m.sum());acc['sse']+=float(np.sum((x[m]-y[m])**2,dtype=np.float64));acc['smooth_sse']+=float(np.sum((xs[m]-ys[m])**2,dtype=np.float64));acc['ssim']+=float(ss[m].sum(dtype=np.float64));acc['smooth_ssim']+=float(ss_struct[m].sum(dtype=np.float64))
    def psnr(s,n):return None if s==0 else -10*math.log10(s/n) # null means identical / infinite PSNR
    scores={k:dict(samples=z['n'],psnr=psnr(z['sse'],z['n']),structure_psnr=psnr(z['smooth_sse'],z['n']),ssim=z['ssim']/z['n'],structure_ssim=z['smooth_ssim']/z['n']) for k,z in stats.items() if z['n']}
    report=dict(oracle_self_test=a.oracle_self_test,metadata=metadata,original_frames_identical=identical,original_frames_expected=cfg['input_frames'],odd_frames=n//2,regions=scores,highpass_residual_rms_mean=float(np.mean(grain)),notes='Null PSNR is infinite. Structure metrics attenuate but do not eliminate random grain. Highpass residual includes motion errors. Not a direct grain fidelity measurement.')
    report['identity_pass']=None if a.oracle_self_test else identical==cfg['input_frames'];report['tags_pass']=all(metadata['candidate'].get(k)==val for k,val in {'color_range':'tv','color_space':'bt709','color_transfer':'bt709','color_primaries':'bt709'}.items())
    a.out.write_text(json.dumps(report,indent=2,allow_nan=False)+'\n',encoding='utf-8');print(json.dumps(report,indent=2))
    if not report['tags_pass'] or report['identity_pass'] is False:raise SystemExit(1)
if __name__=='__main__':main()
