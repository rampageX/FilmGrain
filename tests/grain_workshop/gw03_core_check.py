import atexit, hashlib, json, pathlib, random, shutil, struct, subprocess, sys, urllib.request, zipfile
root=pathlib.Path(sys.argv[1]).resolve()
driver=pathlib.Path(sys.argv[2]).resolve()
app=pathlib.Path(sys.argv[3]).resolve()
analyzers=pathlib.Path(sys.argv[4]).resolve()
tools=root.parent/"GW03-fixture-tools"
tools.mkdir(parents=True,exist_ok=True)
atexit.register(shutil.rmtree,tools,ignore_errors=True)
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
# Interlaced sources exercise the same BWDIF parity as the existing still preview.
for order,mode in [("tff","interleave_top"),("bff","interleave_bottom")]:
    run([ff,"-v","error","-f","lavfi","-i","testsrc2=s=320x240:r=50:d=2,noise=alls=10:allf=t+u",
         "-vf","tinterlace=mode="+mode,"-c:v","ffv1","-pix_fmt","yuv420p",
         "-color_range","tv","-colorspace","bt709","-color_primaries","bt709","-color_trc","bt709","-y",special/(order+".mkv")],order+"-generate.log")
# The actual test uses special-character paths for source and output.
run([driver,"core",app,ff,grav,analyzers,special],"core.log")
def ceil_tick(p,n,d):return (p*n*10000000+d-1)//d
report={}
for order in ("tff","bff"):
    src=special/(order+".mkv")
    j=json.loads(run([probe,"-v","error","-select_streams","v:0","-show_entries","stream=time_base,field_order:frame=pts,duration","-show_frames","-of","json",src],order+"-probe.json"))
    assert j["streams"][0]["field_order"] in ("tt","bb","tb","bt")
    num,den=map(int,j["streams"][0]["time_base"].split("/"))
    pts=[(ceil_tick(int(f["pts"]),num,den),ceil_tick(int(f["pts"])+int(f["duration"]),num,den)) for f in j["frames"]]
    pts=[p for p in pts if 4000000<=p[0]<16000000]
    expected=[(p[0],pts[i+1][0] if i+1<len(pts) else min(p[1],16000000)) for i,p in enumerate(pts)]
    data=[tuple(map(int,line.split()[1:])) for line in (special/(order+".tbl")).read_text(encoding="ascii").splitlines() if line.startswith("E ")]
    assert [(x[0],x[1]) for x in data]==expected,(order,data[:3],expected[:3],data[-3:],expected[-3:])
    assert any(x[2] for x in data),(order,"no active grain")
    # FFmpeg's stream field_order describes coded/display ordering; use the
    # actual field flags from the generated fixture for the reference.
    ref=run([ff,"-v","error","-ss","0.8","-noautorotate","-i",src,"-map","0:v:0","-an","-sn","-dn",
        "-frames:v","1","-vf","bwdif=mode=send_frame:parity="+order+":deint=all,scale=in_range=limited:out_range=limited,format=yuv420p",
        "-pix_fmt","yuv420p","-f","rawvideo","-"],order+"-reference.raw")
    assert (special/(order+".raw")).read_bytes()==ref,(order,"GPU preview base differs from deinterlaced reference")
    print("PASS interlaced",order,"source clock events",len(data),"preview raw bytes",len(ref))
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
# Independent reference-slot diagnostic for ordinary random-access GOPs.
# AV1 show_existing_frame displays the grain of the previously refreshed
# slot; it does not have a new film-grain model in its own header.
def trace_packets(path,label):
    import re
    trace=run([ff,"-hide_banner","-nostats","-i",path,"-map","0:v:0","-c","copy",
        "-bsf:v","trace_headers","-f","null","-"],label+".trace.log").decode(errors="replace")
    packets=[]
    header=None
    for line in trace.splitlines():
        if "[trace_headers @" not in line:continue
        body=line.split("]",1)[1].strip()
        if body.startswith("Packet:"):
            packets.append([])
            header=None
        elif body=="Frame Header" and packets:
            header={}
            packets[-1].append(header)
        elif header is not None:
            m=re.match(r"^\d+\s+(\w+(?:\[\d+\])?)\s+[01]+\s+=\s+(-?\d+)\s*$",body)
            if m:header[m.group(1)]=int(m.group(2))
    j=json.loads(run([probe,"-v","error","-select_streams","v:0","-show_packets",
        "-show_entries","packet=pts:stream=time_base","-of","json",path],label+"-packets.json"))
    from fractions import Fraction
    n,d=map(int,j["streams"][0]["time_base"].split("/"))
    assert len(packets)==len(j["packets"]),(label,len(packets),len(j["packets"]))
    return [(Fraction(int(p["pts"])*n,d),headers) for p,headers in zip(j["packets"],packets)]
def displayed_models(packets):
    slots=[None]*8
    displayed={}
    hidden=existing=0
    for pts,headers in packets:
        for h in headers:
            if h.get("show_existing_frame")==1:
                existing+=1
                model=slots[h["frame_to_show_map_idx"]]
                assert model is not None,("unproved show-existing slot",pts,h)
                if model["type"]==0:slots=[model]*8
                assert pts not in displayed,("multiple visible frames in packet",pts)
                displayed[pts]=model
                continue
            show=h["show_frame"]
            typ=h["frame_type"]
            if not show:hidden+=1
            enabled=h.get("apply_grain",0)==1
            if enabled:
                # Fixed grav1synth writes explicit updates for inter frames.
                if typ==1:assert h["update_grain"]==1,("unexpected inherited update",pts)
                curve=[(h["point_y_value["+str(i)+"]"],h["point_y_scaling["+str(i)+"]"]) for i in range(h["num_y_points"])]
            else:curve=[]
            model={"enabled":enabled,"seed":h.get("grain_seed"),"curve":curve,"type":typ}
            flags=255 if typ==0 and show or typ==3 else h["refresh_frame_flags"]
            for i in range(8):
                if flags&(1<<i):slots[i]=model
            if show:
                assert pts not in displayed,("multiple visible frames in packet",pts)
                displayed[pts]=model
    return displayed,hidden,existing
def svt_normal_discovery(src):
    from fractions import Fraction
    report={}
    # Stable's ordinary SVT build is NOT the FGS production SVT-AV1-HDR route.
    # The preceding Stable random-access failures (0xc0000005) remain diagnostic
    # evidence only. Pin the matching special build and check its fingerprint.
    svtff=download("svt-hdr","https://github.com/rampageX/FFmpeg/releases/download/fgs-2026.11.22-hdr/FGS-FFmpeg-Master-Windows-x64-Static.zip","6dd17ee5f84251bb41550bc139c8221431c622519ee672c685ba8960d32ae9ac","ffmpeg.exe")
    run([svtff,"-version"],"svt-hdr-version.log")
    # Never alter production GOP, tuning or fallback policy.
    for name,lowdelay,preset in [("random-access-p6",False,"6"),("random-access-p12",False,"12"),("low-delay-candidate",True,"6")]:
        argsfile=root/(name+"-production-args.txt")
        run([driver,"svtargs",app,argsfile,preset],name+"-production-args.log")
        args=argsfile.read_text(encoding="utf-8").splitlines()
        assert "-g" not in args and "libsvtav1" in args
        if lowdelay:
            i=args.index("-svtav1-params")+1
            args[i]+=":pred-struct=1"
        base=special/(name+".mkv")
        cmd=[svtff,"-v","error","-i",src,"-map","0:v:0","-an","-vf","scale=640:480",*args,
            "-color_range","tv","-colorspace","bt709","-color_primaries","bt709","-color_trc","bt709",
            "-fps_mode","passthrough","-enc_time_base","1/1000","-y",base]
        p=subprocess.run([str(x) for x in cmd],stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=300)
        (root/(name+"-encode.log")).write_bytes(p.stdout)
        if p.returncode:
            report[name]={"encoded":False,"exit":p.returncode,"exit_hex":hex(p.returncode & 0xffffffff),"reason":p.stdout.decode(errors="replace")[-1500:]}
            print("GW04 SVT GOP discovery",name,json.dumps(report[name],ensure_ascii=True))
            if base.exists():base.unlink()
            continue
        assert b"SVT-AV1-HDR" in p.stdout,(name,"production SVT fingerprint missing",p.stdout[-3000:])
        pts,end=clock_probe(base,name+"-source-clock")
        assert pts and end is not None and len(set(pts))==len(pts)
        source_packets=trace_packets(base,name+"-source")
        base_models,hidden,existing=displayed_models(source_packets)
        assert sorted(base_models)==pts,(name,"reference trace did not explain decoded frames")
        gate=subprocess.run([str(driver),"visible",str(app),str(ff),str(base)],stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=300)
        (root/(name+"-gate.log")).write_bytes(gate.stdout)
        if hidden or existing:
            assert gate.returncode!=0 and b"Workshop" in gate.stdout,(name,"unsupported frames accepted")
        # Every visible frame has a deliberately distinct expected grain model,
        # including disabled frames. The table timestamps are actual PTS.
        ticks=[-(-v.numerator*10000000//v.denominator) for v in pts+[end]]
        table=special/(name+".tbl")
        expected={}
        lines=["filmgrn1"]
        for i,(a,b) in enumerate(zip(ticks,ticks[1:])):
            enable=i%3!=0;seed=100+i;curve=[(0,10+i%30),(255,50+i%40)] if enable else []
            expected[pts[i]]={"enabled":enable,"seed":(seed+10956)&65535 if enable else None,"curve":curve}
            lines.append(f"E {a} {b} {int(enable)} {seed} {int(enable)}")
            if enable:
                lines.extend(["p 0 6 0 8 0 1 0 0 0 0 0 0",f"sY 2 0 {curve[0][1]} 255 {curve[1][1]}","sCb 0","sCr 0","cY","cCb 0","cCr 0"])
        table.write_text("\n".join(lines)+"\n",encoding="ascii")
        grained=special/(name+"-grain.mkv")
        q=subprocess.run([str(x) for x in [grav,"apply",base,"-o",grained,"-g",table,"--replace","-y"]],
            stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=300)
        (root/(name+"-apply.log")).write_bytes(q.stdout)
        result={"encoded":True,"hidden":hidden,"show_existing":existing,"frames":len(pts),
            "visible_gate":gate.returncode==0,"writer_exit":q.returncode,"parameters":args}
        if q.returncode==0:
            actual_pts,actual_end=clock_probe(grained,name+"-output-clock")
            result["exact_clock"]=(pts,end)==(actual_pts,actual_end)
            actual,hh,ee=displayed_models(trace_packets(grained,name+"-output"))
            assert sorted(actual)==actual_pts,(name,"output reference trace not explained")
            model_errors=[];seed_errors=[]
            for pt,exp in expected.items():
                a=actual.get(pt)
                if a is None or a["enabled"]!=exp["enabled"] or a["curve"]!=exp["curve"]:
                    model_errors.append(str(pt))
                if exp["enabled"] and (a is None or a["seed"]!=exp["seed"]):seed_errors.append(str(pt))
            result.update({"output_hidden":hh,"output_show_existing":ee,"model_mismatches":len(model_errors),
                "seed_mismatches":len(seed_errors),"first_model_errors":model_errors[:8],"first_seed_errors":seed_errors[:8]})
            # Base pixels must not be changed by parameter metadata writing.
            def pixels(file,label):
                raw=run([ff,"-v","error","-c:v","libdav1d","-filmgrain","0","-i",file,"-map","0:v:0",
                    "-an","-f","framemd5","-"],label+".framemd5").decode()
                return [x.split(",")[-1].strip() for x in raw.splitlines() if x and not x.startswith("#")]
            result["base_pixels_unchanged"]=pixels(base,name+"-base")==pixels(grained,name+"-grained")
            if not hidden and not existing and result["visible_gate"]:
                assert result["exact_clock"] and result["base_pixels_unchanged"] and not model_errors and not seed_errors,(name,result)
        report[name]=result
        print("GW04 SVT GOP discovery",name,json.dumps(result,ensure_ascii=True))
        for file in (base,grained):
            if file.exists():file.unlink()
    (root/"svt-gop-report.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
    assert any(v.get("encoded") for k,v in report.items() if k.startswith("random-access")),("no ordinary SVT stream to analyze",report)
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
    if mode=="cfr":
        # Retain the actual independently verified 96-frame fixture, not a
        # second locally regenerated encoder sample, for one manual UI pass.
        manual=root.parent/"GW04Manual"
        manual.mkdir()
        shutil.copy2(coded,manual/"GW04_CFR_Input.mkv")
        shutil.copy2(table,manual/"GW04_CFR_Model.tbl")
        shutil.copy2(final,manual/"GW04_CFR_CI_Reference_50pct.mkv")
        (manual/"SHA256SUMS.txt").write_text("".join(sha(x)+" *"+x.name+"\n" for x in sorted(manual.iterdir())),encoding="ascii")
        svt_normal_discovery(src)
    final.unlink()
    for file in (coded,grained,ivf,src):file.unlink()
    if mode=="cfr":clip.unlink()
(root/"clock-report.json").write_text(json.dumps(clock_report,indent=2),encoding="utf-8")
for name in ("clean","long"):(special/(name+".mkv")).unlink()
(root/"report.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
shutil.rmtree(tools)
