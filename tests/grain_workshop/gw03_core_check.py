import hashlib, json, pathlib, random, shutil, struct, subprocess, sys, urllib.request, zipfile
root=pathlib.Path(sys.argv[1]).resolve()
driver=pathlib.Path(sys.argv[2]).resolve()
app=pathlib.Path(sys.argv[3]).resolve()
analyzers=pathlib.Path(sys.argv[4]).resolve()
tools=root.parent/"GW03-fixture-tools"
tools.mkdir(parents=True,exist_ok=True)
root.mkdir(parents=True,exist_ok=True)
def sha(p):
    h=hashlib.sha256()
    with p.open("rb") as f:
        for block in iter(lambda:f.read(1024*1024),b""):h.update(block)
    return h.hexdigest()
def download(name,url,digest,exe):
    z=tools/(name+".zip")
    urllib.request.urlretrieve(url,z)
    assert sha(z)==digest,(name,"asset hash")
    with zipfile.ZipFile(z) as f:f.extractall(tools/name)
    files=list((tools/name).rglob(exe))
    assert len(files)==1,files
    return files[0]
ff=download("ffmpeg","https://github.com/rampageX/FFmpeg/releases/download/fgs-2026.11.22-hdr/FGS-FFmpeg-Stable-Windows-x64-Static.zip","8af79a2acf9c314eb3ab335721fd8766ff1ed75772a9614f591c549164667c33","ffmpeg.exe")
grav=download("grav","https://github.com/rampageX/grav1synth/releases/download/v0.2.3/grav1synth-v0.2.3-windows-x64.zip","ac137d6ef47dbfdb3fa870354a294e7b1f53f054884aa14fd2aff983f0c8fc91","grav1synth.exe")
probe=ff.with_name("ffprobe.exe")
def run(args,log):
    p=subprocess.run([str(x) for x in args],stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=300)
    (root/log).write_bytes(p.stdout)
    if p.returncode:raise RuntimeError(f"{args[0]} {p.returncode}: {p.stdout[-6000:]!r}")
    return p.stdout
for exe,name in [(ff,"ffmpeg"),(probe,"ffprobe"),(grav,"grav")]:
    run([exe,"-version" if name!="grav" else "--version"],name+"-version.log")
rng=random.Random(371)
w,h,n=320,240,96
raw=tools/"source.y4m"
with raw.open("wb") as f:
    f.write(b"YUV4MPEG2 W320 H240 F24:1 Ip A1:1 C420p10\n")
    chroma=struct.pack("<"+"H"*(w*h//2),*([512]*(w*h//2)))
    for i in range(n):
        base=80 if i<48 else 160
        y=[4*(base+(rng.randint(-12,12) if i>=48 else 0)) for _ in range(w*h)]
        f.write(b"FRAME\n"+struct.pack("<"+"H"*len(y),*y)+chroma)
special=root/"media & ( ) ^ % ! 中文"
special.mkdir()
for mode in ("cfr","vfr"):
    dest=special/(mode+".mkv")
    args=[ff,"-hide_banner","-v","error","-i",raw]
    if mode=="vfr":args+=["-vf",r"settb=1/1000,setpts=50*N+17*mod(N\,3)","-fps_mode","passthrough","-enc_time_base","1/1000"]
    args+=["-c:v","ffv1","-pix_fmt","yuv420p10le","-color_range","tv","-colorspace","bt709","-color_primaries","bt709","-color_trc","bt709","-y",dest]
    run(args,mode+"-generate.log")
for name,extra in [("clean",["-f","lavfi","-i","nullsrc=s=320x240:r=24,format=yuv420p10le,geq=lum=64+876*X/(W-1):cb=512:cr=512","-frames:v","2"]),("long",["-stream_loop","9","-i",special/"cfr.mkv"])]:
    run([ff,"-v","error",*extra,"-c:v","ffv1","-pix_fmt","yuv420p10le","-color_range","tv","-y",special/(name+".mkv")],name+"-generate.log")
# The actual test uses special-character paths for source and output.
run([driver,"core",app,ff,grav,analyzers,special],"core.log")
def ceil_tick(p,n,d):return (p*n*10000000+d-1)//d
report={}
for mode in ("cfr","vfr"):
    src=special/(mode+".mkv")
    j=json.loads(run([probe,"-v","error","-select_streams","v:0","-show_entries","stream=time_base:frame=pts,duration","-show_frames","-of","json",src],mode+"-probe.json"))
    num,den=map(int,j["streams"][0]["time_base"].split("/"))
    pts=[(ceil_tick(int(f["pts"]),num,den),ceil_tick(int(f["pts"])+int(f["duration"]),num,den)) for f in j["frames"]]
    start,end=(0,None) if mode=="cfr" else (10500000,45500000)
    pts=[p for p in pts if p[0]>=start and (end is None or p[0]<end)]
    data=[tuple(map(int,line.split()[1:])) for line in (special/(mode+".tbl")).read_text(encoding="ascii").splitlines() if line.startswith("E ")]
    expected=[(p[0],pts[i+1][0] if i+1<len(pts) else min(p[1],end) if end is not None else p[1]) for i,p in enumerate(pts)]
    assert [(x[0],x[1]) for x in data]==expected,(mode,len(data),len(expected),data[:3],expected[:3],data[-3:],expected[-3:])
    assert any(x[2] for x in data),(mode,"no active grain")
    report[mode]={"events":len(data),"active":sum(x[2] for x in data),"first":data[0][0],"last":data[-1][1],"source_sha256":sha(src),"table_sha256":sha(special/(mode+".tbl"))}
    print("PASS independent",mode,"decoded PTS",report[mode])
    src.unlink()
for name in ("clean","long"):(special/(name+".mkv")).unlink()
(root/"report.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
shutil.rmtree(tools)
