#!/usr/bin/env python3
# SPDX-License-Identifier: MIT
# Independent synthetic fixture and CPU SAD proxy; NOT EchoFG or GPU results.
import argparse, json, subprocess
from pathlib import Path
import numpy as np
from scipy.ndimage import gaussian_filter, convolve1d, distance_transform_edt
W,H=1920,1080
SEED=20261208
V=np.array([[1,0],[-2,1],[2,-1]],dtype=np.int32) # xy per 60 Hz tick
PROFILES={'clean':(0.,0.),'fine':(.025,0.),'heavy':(.06,0.),'coarse':(.06,.8)}
MODES=('raw','binomial3','binomial5')
class Scene:
    def __init__(self):
        rng=np.random.default_rng(SEED)
        def tex(s,amp):
            a=gaussian_filter(rng.standard_normal((H,W),dtype=np.float32),s)
            return a*(amp/a.std())
        self.bg=.42+tex(5,.055)+tex(.9,.018)
        self.fg=.63+tex(2,.065)+tex(.7,.025)
        y,x=np.ogrid[:H,:W]
        self.fgmask=((x-960)/260)**2+((y-540)/215)**2<1
        self.wire=(np.abs(x-360-(y-250)*.38)<2.1)&(y>250)&(y<790)
    def render(self,t):
        def shift(a,k):
            dx,dy=V[k]*t
            return np.roll(a,(dy,dx),(0,1))
        a=shift(self.bg,0);ids=np.zeros((H,W),np.uint8)
        m=shift(self.fgmask,1);a[m]=shift(self.fg,1)[m];ids[m]=1
        m=shift(self.wire,2);a[m]=.82;ids[m]=2
        return np.clip(a,0,1),ids

def noisy(a,t,profile):
    sigma,blur=PROFILES[profile]
    if not sigma:return a.copy()
    n=np.random.default_rng(SEED+10000+t).standard_normal(a.shape,dtype=np.float32)
    if blur:n=gaussian_filter(n,blur);n/=n.std()
    # Approximate signal-dependent grain; not calibrated film or AV1 grain.
    amp=.65+.7*np.sqrt(np.clip(4*a*(1-a),0,1))
    return np.clip(a+sigma*n*amp,0,1)

def pre(a,mode):
    if mode=='raw':return a
    k=np.array([1,2,1] if mode=='binomial3' else [1,4,6,4,1],np.float32);k/=k.sum()
    return convolve1d(convolve1d(a,k,axis=0),k,axis=1)

def masks(p,c):
    y,x=np.indices(c.shape,dtype=np.int32);v=-V[c]*2
    xx=x+v[:,:,0];yy=y+v[:,:,1]
    valid=(xx>=0)&(xx<W)&(yy>=0)&(yy<H)
    visible=valid&(p[np.clip(yy,0,H-1),np.clip(xx,0,W-1)]==c)
    edge=(distance_transform_edt(c==1)<=6)&(distance_transform_edt(c!=1)<=6)
    safe=(x>=20)&(x<W-20)&(y>=20)&(y<H-20)
    return v,{'background':safe&visible&(c==0)&~edge&(distance_transform_edt(c!=2)>6),'foreground':safe&visible&(c==1)&~edge,'edge':safe&visible&edge&(c!=2),'wire':safe&visible&(c==2),'disocclusion':safe&valid&~visible}

def proxy(scene,out):
    cand=np.array([(x,y) for y in range(-4,5) for x in range(-4,5)],np.int32)
    cand=cand[np.argsort(np.sum(cand*cand,axis=1),kind='stable')]
    rows=[];counts=[]
    for t in (0,12,24):
        p,pi=scene.render(t);c,ci=scene.render(t+2);v,ms=masks(pi,ci)
        rng=np.random.default_rng(SEED+t);parts=[];labels=[]
        counts.append({k:int(m.sum()) for k,m in ms.items()})
        for name,m in ms.items():
            if name=='disocclusion':continue # no visible correspondence
            ix=np.flatnonzero(m);n=min(800,len(ix));parts.append(rng.choice(ix,n,replace=False));labels.extend([name]*n)
        ys,xs=np.unravel_index(np.concatenate(parts),(H,W));labels=np.array(labels);gt=v[ys,xs]
        for profile in PROFILES:
            a=noisy(p,t,profile);b=noisy(c,t+2,profile)
            for mode in MODES:
                aa=pre(a,mode);bb=pre(b,mode)
                for patch in (3,8):
                    g=np.arange(patch)-patch//2;yy=ys[:,None,None]+g[None,:,None];xx=xs[:,None,None]+g[None,None,:]
                    q=bb[yy,xx];best=np.zeros((len(xs),2),np.int32);bc=np.full(len(xs),np.inf,np.float32)
                    for dx,dy in cand:
                        cost=np.mean(np.abs(q-aa[yy+dy,xx+dx]),axis=(1,2));take=cost<bc;best[take]=[dx,dy];bc[take]=cost[take]
                    err=np.linalg.norm(best-gt,axis=1)
                    for name in ('background','foreground','edge','wire'):
                        k=labels==name
                        rows.append(dict(tick=t,profile=profile,mode=mode,patch=patch,region=name,n=int(k.sum()),epe=float(err[k].mean()),exact=float((err[k]==0).mean()),bad2=float((err[k]>2).mean())))
        print('proxy pair',t,t+2,'complete',flush=True)
    result={'kind':'CPU exhaustive integer SAD proxy, not EchoFG','size':[W,H],'seed':SEED,'profiles':PROFILES,'motion_per_tick':V.tolist(),'mask_counts':counts,'rows':rows}
    (out/'EGM01_proxy.json').write_text(json.dumps(result,indent=2)+'\n',encoding='utf-8')
    for profile in PROFILES:
        for patch in (3,8):
            for region in ('background','foreground','edge','wire'):
                vals=[]
                for mode in MODES:
                    a=[r for r in rows if (r['profile'],r['patch'],r['region'],r['mode'])==(profile,patch,region,mode)]
                    vals.append(sum(r['epe']*r['n'] for r in a)/sum(r['n'] for r in a))
                print(profile,patch,region,*[f'{v:.3f}' for v in vals])

def video(scene,out,ffmpeg,profile,ticks):
    def launch(name,rate):
        cmd=[ffmpeg,'-hide_banner','-loglevel','error','-n','-f','rawvideo','-pixel_format','yuv420p','-video_size',f'{W}x{H}','-framerate',str(rate),'-color_range','tv','-colorspace','bt709','-i','-','-c:v','ffv1','-level','3','-threads','4','-color_range','tv','-colorspace','bt709','-color_primaries','bt709','-color_trc','bt709',str(out/name)]
        return subprocess.Popen(cmd,stdin=subprocess.PIPE)
    names=['EGM01_clean_truth_60.mkv',f'EGM01_{profile}_input_30.mkv','EGM01_truth_masks.npz','EGM01_fixture.json']
    if any((out/n).exists() for n in names):raise FileExistsError('Use an empty fixture directory')
    ps=[];idslist=[];chroma=bytes([128])*(W*H//2)
    def yuv(a):return np.rint(16+219*a).astype(np.uint8).tobytes()+chroma
    try:
        ps.append(launch(names[0],60));ps.append(launch(names[1],30))
        for t in range(ticks+1):
            a,ids=scene.render(t);ps[0].stdin.write(yuv(a))
            if t%2==0:ps[1].stdin.write(yuv(noisy(a,t,profile)))
            idslist.append(ids)
        for p in ps:p.stdin.close()
        rc=[p.wait() for p in ps]
        if any(rc):raise RuntimeError(f'FFmpeg failed: {rc}')
    finally:
        for p in ps:
            if p.poll() is None:p.kill();p.wait()
    # FFV1 encoder in FFmpeg 7.1.5 drops primaries/TRC on first mux; stream-copy
    # remux preserves those explicit Matroska tags. No pixels are re-encoded.
    for name in names[:2]:
        original=out/name; tagged=out/(name+'.tagged.mkv')
        subprocess.run([ffmpeg,'-hide_banner','-loglevel','error','-n','-i',str(original),'-map','0:v:0','-c','copy','-color_range','tv','-colorspace','bt709','-color_primaries','bt709','-color_trc','bt709',str(tagged)],check=True)
        tagged.replace(original)
    np.savez_compressed(out/names[2],ids=np.stack(idslist),velocity=V)
    (out/names[3]).write_text(json.dumps(dict(size=[W,H],truth_fps=60,input_fps=30,truth_frames=ticks+1,input_frames=ticks//2+1,profile=profile,seed=SEED,range='tv',matrix='bt709',notes='Odd ticks are withheld clean truth; independent grain is unpredictable; exclude tail holds.'),indent=2)+'\n',encoding='utf-8')

def main():
    ap=argparse.ArgumentParser();ap.add_argument('--out',type=Path,required=True);ap.add_argument('--proxy',action='store_true');ap.add_argument('--video',action='store_true');ap.add_argument('--profile',choices=PROFILES,default='heavy');ap.add_argument('--ticks',type=int,default=60);ap.add_argument('--ffmpeg',default='ffmpeg');a=ap.parse_args()
    if not (a.proxy or a.video):ap.error('choose --proxy or --video')
    if a.ticks<2 or a.ticks%2:ap.error('--ticks must be positive and even')
    a.out.mkdir(parents=True,exist_ok=True);s=Scene()
    if a.proxy:proxy(s,a.out)
    if a.video:video(s,a.out,a.ffmpeg,a.profile,a.ticks)
if __name__=='__main__':main()
