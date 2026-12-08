#!/usr/bin/env python3
# SPDX-License-Identifier: MIT
# Isolated Windows A/B: three separately built runtimes, same input and parameters.
import argparse, hashlib, json, subprocess, sys, time
from pathlib import Path
MODES=('Raw','Fixed5','Adaptive')
HERE=Path(__file__).resolve().parent

def check_runtime(root):
    manifest=root/'SHA256.txt'; expected={}
    for line in manifest.read_text(encoding='ascii').splitlines():
        h,n=line.split('  ',1);n=n.replace('\\','/');p=Path(n)
        if p.is_absolute() or '..' in p.parts or n in expected:raise ValueError('Unsafe or duplicate manifest entry: '+n)
        expected[n]=h.lower()
    names={'EchoProducer.exe','EchoDropIn.exe','UPSTREAM.txt','EchoStorm-LICENSE.txt','dropin/ToRgb.cso','dropin/ToYuv.cso'}|{f'dropin/{i}.cso' for i in range(23)}
    if set(expected)!=names:raise ValueError('Unexpected runtime inventory: '+str(root))
    for n,h in expected.items():
        if hashlib.sha256((root/n).read_bytes()).hexdigest()!=h:raise ValueError('Runtime hash mismatch: '+str(root/n))
    return expected

def main():
    p=argparse.ArgumentParser();p.add_argument('--runtimes',type=Path,required=True);p.add_argument('--out',type=Path,required=True);p.add_argument('--ffmpeg',type=Path,required=True);p.add_argument('--ffprobe',type=Path,required=True);p.add_argument('--ticks',type=int,default=60);p.add_argument('--profile',choices=('clean','fine','heavy','coarse'),default='heavy');a=p.parse_args()
    out=a.out.resolve();ff=str(a.ffmpeg.resolve());fp=str(a.ffprobe.resolve());rt=a.runtimes.resolve()
    if not Path(ff).is_file() or not Path(fp).is_file():raise FileNotFoundError('FFmpeg or FFprobe')
    if a.ticks<2 or a.ticks%2:raise ValueError('ticks must be positive even')
    from Verify_EGM02_Builds import verify
    manifests=verify(rt)['modes']
    out.mkdir(parents=True,exist_ok=False);fixture=out/'fixture'
    subprocess.run([sys.executable,str(HERE/'EGM01_Truth_Bench.py'),'--out',str(fixture),'--video','--ticks',str(a.ticks),'--profile',a.profile,'--ffmpeg',ff],check=True)
    src=fixture/f'EGM01_{a.profile}_input_30.mkv';reports={}
    tags=['-color_range','tv','-colorspace','bt709','-color_primaries','bt709','-color_trc','bt709']
    for m in MODES:
        d=out/m;d.mkdir();tmp=d/'untagged.mkv';dst=d/'output.mkv'
        # Scene guard intentionally off for known continuous synthetic motion.
        cmd=[str(rt/m/'EchoProducer.exe'),ff,str(src),'30','1','60','1','SDR','TV','P8','indexed','0','2','cpu']
        enc=[ff,'-hide_banner','-loglevel','error','-n','-f','yuv4mpegpipe','-color_range','tv','-colorspace','bt709','-i','pipe:0','-map','0:v:0','-c:v','ffv1','-level','3','-threads','4',*tags,str(tmp)]
        (d/'commands.json').write_text(json.dumps([cmd,enc],indent=2)+'\n',encoding='utf-8')
        t=time.perf_counter()
        with (d/'producer.log').open('wb') as log,(d/'ffmpeg.log').open('wb') as elog:
            prod=subprocess.Popen(cmd,stdout=subprocess.PIPE,stderr=log)
            try:
                try:consumer=subprocess.Popen(enc,stdin=prod.stdout,stderr=elog)
                finally:prod.stdout.close()
                rc=consumer.wait()
                if rc and prod.poll() is None:prod.terminate()
                prc=prod.wait()
                if rc or prc:raise RuntimeError(f'{m}: producer={prc}, encoder={rc}; inspect logs')
            finally:
                if prod.poll() is None:prod.kill();prod.wait()
        wall=time.perf_counter()-t
        subprocess.run([ff,'-hide_banner','-loglevel','error','-n','-i',str(tmp),'-map','0:v:0','-c','copy',*tags,str(dst)],check=True);tmp.unlink()
        subprocess.run([sys.executable,str(HERE/'EGM01_Score.py'),'--fixture',str(fixture),'--candidate',str(dst),'--out',str(d/'score.json'),'--ffmpeg',ff,'--ffprobe',fp],check=True)
        stats=[x.split('ECHO_STATS=',1)[1] for x in (d/'producer.log').read_text(encoding='utf-8',errors='replace').splitlines() if 'ECHO_STATS=' in x]
        if len(stats)!=1:raise ValueError('Expected exactly one ECHO_STATS record')
        reports[m]={'echo_stats':json.loads(stats[0]),'pipeline_seconds':wall,'score':json.loads((d/'score.json').read_text()),'runtime_sha256':manifests[m]}
        (out/'results.json').write_text(json.dumps({'profile':a.profile,'ticks':a.ticks,'timing_note':'pipeline includes lossless encode; ECHO_STATS includes I/O; neither is GPU-only','modes':reports},indent=2)+'\n',encoding='utf-8')
    print('EGM02 A/B contracts passed; visual and GPU timing acceptance still required.')
if __name__=='__main__':main()
