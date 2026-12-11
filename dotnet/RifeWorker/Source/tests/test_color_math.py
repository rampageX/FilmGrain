"""Verify the GPU shader's BT.709 math against CPU swscale (non-GPU test)."""
import numpy as np, subprocess as sp
rng=np.random.default_rng(7)
w,h=128,72
for depth in (8,10):
    for full in (False,True):
        mult=1<<(depth-8); maxv=(1<<depth)-1
        ymin,ymax=(0,maxv) if full else (16*mult,235*mult)
        cmin,cmax=(0,maxv) if full else (16*mult,240*mult)
        dt='uint8' if depth==8 else '<u2'
        y=rng.integers(ymin,ymax+1,(h,w)).astype(dt)
        u=rng.integers(cmin,cmax+1,(h//2,w//2)).astype(dt)
        v=rng.integers(cmin,cmax+1,(h//2,w//2)).astype(dt)
        yv=(y.astype(float)-ymin)/(ymax-ymin)
        cspan=maxv if full else 224*mult
        uv=(u.astype(float)-128*mult)/cspan
        vv=(v.astype(float)-128*mult)/cspan
        def expand(c):
            if depth==8:return np.repeat(np.repeat(c,2,0),2,1)
            # swscale high-depth path: vertical centered bicubic, horizontal point.
            out=np.empty((h,w//2),float)
            for row in range(h):
                j=row//2
                offsets=(-2,-1,0,1) if row%2==0 else (-1,0,1,2)
                weights=(-.028125,.240625,.871875,-.084375) if row%2==0 else (-.084375,.871875,.240625,-.028125)
                out[row]=sum(weight*c[min(max(j+off,0),h//2-1)] for off,weight in zip(offsets,weights))
            return np.repeat(out,2,1)
        uv=expand(uv);vv=expand(vv)
        rom=np.stack([yv+1.8556*uv,yv-.187324*uv-.468124*vv,yv+1.5748*vv],2)
        shader=np.round(np.clip(rom,0,1)*255).astype(np.uint8)
        cmd=['ffmpeg','-v','error','-f','rawvideo','-pixel_format','yuv420p' if depth==8 else 'yuv420p10le','-video_size',f'{w}x{h}','-color_range','pc' if full else 'tv','-i','pipe:0','-frames:v','1','-vf','scale=in_color_matrix=bt709:out_range=full,format=bgra','-f','rawvideo','pipe:1']
        r=sp.run(cmd,input=y.tobytes()+u.tobytes()+v.tobytes(),capture_output=True,check=True)
        cpu=np.frombuffer(r.stdout,'uint8').reshape(h,w,4)[:,:,:3]
        err=np.abs(shader.astype(int)-cpu.astype(int))
        rms=np.sqrt(np.mean(err**2))
        psnr=float('inf') if rms==0 else 20*np.log10(255/rms)
        print(f"{depth}-bit {'full' if full else 'limited'}: max error={err.max()}, MAE={err.mean():.4f}, PSNR={psnr:.2f} dB")
        assert err.max()<=25 and psnr>44, "Color conversion differs materially"
