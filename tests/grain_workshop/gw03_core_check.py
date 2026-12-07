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
# GW04-A clock route discovery: fixed Stable FFmpeg, actual SVT all-intra
# stream, direct container writer and IVF extraction. Do not confuse a rejected
# precision/cadence route with a working production gate.
clock_report={}
def clock_probe(file,label):
    j=json.loads(run([probe,"-v","error","-select_streams","v:0","-show_entries",
        "stream=time_base:frame=pts,duration","-show_frames","-of","json",file],label+".json"))
    from fractions import Fraction
    n,d=map(int,j["streams"][0]["time_base"].split("/"))
    fs=j["frames"]
    if not fs or any("pts" not in f for f in fs):
        return [],None
    pts=[Fraction(int(f["pts"])*n,d) for f in fs]
    duration=fs[-1].get("duration")
    end=Fraction((int(fs[-1]["pts"])+int(duration))*n,d) if duration not in (None,"N/A",0,"0") else None
    return pts,end
def clock_case(src,coded,table,name,first=0,required=False):
    dest=special/(name+".tbl")
    sp,se=clock_probe(src,name+"-source")
    op,oe=clock_probe(coded,name+"-coded")
    next_idx=first+len(op)
    expected=bool(op and sp and se is not None and oe is not None and
        op[0]==0 and sp[0]==0 and next_idx<=len(sp) and
        [v-sp[first] for v in sp[first:next_idx]]==op and
        (sp[next_idx] if next_idx<len(sp) else se)-sp[first]==oe)
    p=subprocess.run([str(driver),"clock",str(app),str(ff),str(src),str(coded),str(table),str(dest),str(first)],
        stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=300)
    (root/(name+"-clock.log")).write_bytes(p.stdout)
    accepted=p.returncode==0
    if accepted:
        assert expected,(name,"accepted changed timeline")
        assert dest.exists()
    else:
        assert not dest.exists(),(name,"failed route published table")
        assert b"Workshop" in p.stdout or b"Output PTS" in p.stdout,(name,p.stdout[-3000:])
    if required:assert accepted,(name,p.stdout[-3000:])
    clock_report[name]={"exact_frame_clock":expected,"accepted":accepted,"frames":len(op),
        "first":first,"end":str(oe),"reason":p.stdout.decode(errors="replace")[-800:]}
    print("GW04 clock",name,json.dumps(clock_report[name],ensure_ascii=True))
    return accepted,dest
# First use an actual all-intra SVT stream as both source and target: exact
# presentation identity is known. This must pass, not merely be reported.
for mode in ("cfr","vfr"):
    src=special/(mode+".mkv")
    coded=special/(mode+"-svt.mkv")
    table=special/(mode+".tbl")
    run([ff,"-v","error","-i",src,"-map","0:v:0","-an","-c:v","libsvtav1",
         "-preset","12","-crf","40","-g","1","-svtav1-params","film-grain=0",
         "-pix_fmt","yuv420p10le","-fps_mode","passthrough","-enc_time_base","1/1000","-y",coded],mode+"-svt.log")
    # Restoration table is generated on the original FFV1 source clock. If
    # the SVT encoder changed timestamps, this must not be accepted.
    accepted,mapped=clock_case(src,coded,table,mode+"-svt-map")
    # Self clock case uses a synthetic broad table with coverage across both files.
    static=special/(mode+"-clock-model.tbl")
    static.write_text("filmgrn1\nE 0 18446744073709551615 1 100 1\np 0 6 0 8 0 1 0 0 0 0 0 0\nsY 2 0 12 255 24\nsCb 0\nsCr 0\ncY\ncCb 0\ncCr 0\n",encoding="ascii")
    _,direct=clock_case(coded,coded,static,mode+"-direct-clock",required=True)
    grained=special/(mode+"-direct-grain.mkv")
    run([grav,"apply",coded,"-o",grained,"-g",direct,"--replace","-y"],mode+"-direct-apply.log")
    clock_case(coded,grained,static,mode+"-direct-output",required=True)
    run([ff,"-v","error","-i",grained,"-map","0:v:0","-f","null","-"],mode+"-direct-decode.log")
    ivf=special/(mode+"-extract.ivf")
    run([ff,"-v","error","-i",coded,"-map","0:v:0","-c:v","copy","-f","ivf","-y",ivf],mode+"-ivf.log")
    clock_case(coded,ivf,static,mode+"-ivf-clock")
    # Use a known all-intra keyframe start and the copied packet identity, not requested seconds.
    if mode=="cfr":
        from fractions import Fraction
        begin,_=clock_probe(coded,"slice-start")
        first=60
        clip=special/"clock-clip.mkv"
        run([ff,"-v","error","-ss",str(float(begin[first])),"-i",coded,"-map","0:v:0","-c","copy",
             "-frames:v","16","-avoid_negative_ts","make_zero","-y",clip],"slice-extract.log")
        def hashes(file,label):
            j=json.loads(run([probe,"-v","error","-select_streams","v:0","-show_packets","-show_data_hash","sha256","-show_entries","packet=data_hash","-of","json",file],label+".json"))
            return [x["data_hash"] for x in j["packets"]]
        base=hashes(coded,"slice-source-hash");actual=hashes(clip,"slice-clip-hash")
        matches=[i for i in range(len(base)-len(actual)+1) if base[i:i+len(actual)]==actual]
        assert len(actual)==16 and len(matches)==1 and matches[0]>0,"actual nonzero keyframe slice packet identity"
        clock_case(coded,clip,static,"cfr-slice",matches[0])
    # Exercise the actual NativeAv1GrainReplaceCore + BridgeExecutionCore,
    # not a standalone grav1synth command. The bound table is unscaled.
    task=special/(mode+"-production")
    run([driver,"copy",app,ff,grav,coded,table,task,"style",src],mode+"-production.log")
    final=pathlib.Path((task/"output-path.txt").read_text(encoding="utf-8"))
    op,oe=clock_probe(final,mode+"-production-final")
    cp,ce=clock_probe(coded,mode+"-production-base")
    assert (op,oe)==(cp,ce),mode
    run([ff,"-v","error","-i",final,"-map","0:v:0","-f","null","-"],mode+"-production-decode.log")
    # Independent bitstream luma check against source table, with one and only
    # one integer 50% scale. Disabled and uncovered times remain distinct in
    # the resource and both must be disabled in the output stream.
    import re
    entries=[]
    for line in table.read_text(encoding="ascii").splitlines():
        if line.startswith("E "):
            a,b,en,seed,update=map(int,line.split()[1:])
            entries.append({"a":a,"b":b,"enabled":bool(en),"seed":seed,"curve":[]})
        elif line.strip().startswith("sY "):
            entries[-1]["curve"]=list(map(int,line.split()[2:]))
    trace=run([ff,"-hide_banner","-nostats","-i",final,"-map","0:v:0","-c","copy","-bsf:v","trace_headers","-f","null","-"],mode+"-production.trace.log").decode(errors="replace")
    frames=[]
    for line in trace.splitlines():
        if "[trace_headers @" not in line:continue
        if "Packet:" in line:frames.append({})
        elif frames:
            m=re.search(r"\]\s+\d+\s+(\w+(?:\[\d+\])?)\s+[01]+\s+=\s+(-?\d+)\s*$",line)
            if m:frames[-1][m.group(1)]=int(m.group(2))
    assert len(frames)==len(cp),mode
    active=0
    for pts,fields in zip(cp,frames):
        tick=-(-pts.numerator*10000000//pts.denominator)
        ev=next((e for e in entries if e["a"]<=tick<e["b"]),None)
        en=bool(ev and ev["enabled"])
        assert fields.get("apply_grain",0)==int(en),(mode,tick,fields,ev)
        if en:
            active+=1
            assert fields["grain_seed"]==(ev["seed"]+10956)&65535,(mode,tick)
            curve=ev["curve"]
            assert fields["num_y_points"]==len(curve)//2
            for i in range(len(curve)//2):
                assert fields["point_y_value["+str(i)+"]"]==curve[2*i]
                assert fields["point_y_scaling["+str(i)+"]"]==(curve[2*i+1]*50+50)//100
    assert active>0,(mode,"no active output")
    print("PASS actual production copy",mode,"active",active,"of",len(frames),"exact PTS and one strength scale")
    final.unlink()
    for file in (coded,grained,ivf,src):file.unlink()
    if mode=="cfr":clip.unlink()
(root/"clock-report.json").write_text(json.dumps(clock_report,indent=2),encoding="utf-8")
for name in ("clean","long"):(special/(name+".mkv")).unlink()
(root/"report.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
shutil.rmtree(tools)
