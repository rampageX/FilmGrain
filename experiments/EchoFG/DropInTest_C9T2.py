# SPDX-License-Identifier: MIT
# GPU acceptance for the E5 binary contract; intentionally not a speed benchmark.
import hashlib,json,os,re,shutil,subprocess,sys,uuid,zipfile
from pathlib import Path
from fractions import Fraction
from array import array
import traceback
ROOT=Path(__file__).resolve().parent
FF=Path(r"E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe")
MEDIA=Path(r"H:\Tester & ( ) ^ % ! -=\Benchmark")
EXE=ROOT/"EchoDropIn.exe"

def need(ok,msg):
    if not ok: raise RuntimeError(msg)
def digest(p):
    h=hashlib.sha256()
    with p.open("rb") as f:
        for x in iter(lambda:f.read(1024*1024),b""): h.update(x)
    return h.hexdigest()
def run(args,log,inp=None,out=None):
    args=list(map(str,args))
    with log.open("wb") as err:
        err.write((json.dumps(args,ensure_ascii=False)+"\n").encode());err.flush()
        i=inp.open("rb") if inp else None
        o=out.open("wb") if out else None
        try:
            r=subprocess.run(args,stdin=i if i else subprocess.DEVNULL,stdout=o if o else err,stderr=err,timeout=240)
            need(r.returncode==0,f"{log.name}: exit {r.returncode}")
        finally:
            if i:i.close()
            if o:o.close()
def text(p): return p.read_text(encoding="utf-8",errors="replace")
def header(line):
    v=line.decode("ascii").strip().split()
    need(v[0]=="YUV4MPEG2","Missing Y4M magic")
    a={s[0]:s[1:] for s in v[1:] if not s.startswith("X")}
    w,h=int(a["W"]),int(a["H"]);d={"420mpeg2":8,"420jpeg":8,"420":8,"420p10":10,"420p12":12}[a["C"]]
    return w,h,Fraction(a["F"].replace(":","/")),d,a.get("A","0:0"),next((s for s in v if s.startswith("XCOLORRANGE=")),None)
def iter_frames(p):
    with p.open("rb") as f:
        w,h,fr,d,_,_=header(f.readline())
        stride=w*h*3//2*(1 if d==8 else 2)
        while True:
            line=f.readline()
            if not line:return
            need(line==b"FRAME\n","Frame marker not clean")
            b=f.read(stride);need(len(b)==stride,"Truncated Y4M frame");yield b
def quantize(b,w,h,depth,full):
    if depth!=12:return b
    a=array("H");a.frombytes(b)
    need(sys.byteorder=="little","Little endian host required")
    for i,x in enumerate(a):
        need(x<=4095,"Invalid P12")
        if not full:y=min(1023,(x+2)//4)
        elif i<w*h:y=(x*1023+2047)//4095
        else:
            d=x-2048;y=max(0,min(1023,512+(1 if d>=0 else -1)*((abs(d)*1023+2047)//4095)))
        a[i]=y
    return a.tobytes()
def create_synthetic(p,depth,full,rate,centered=False):
    w,h,n=320,180,12
    k=1<<(depth-8);mx=(1<<depth)-1
    lo=0 if full else 16*k;hi=mx if full else 235*k
    c="420jpeg" if depth==8 and centered else "420mpeg2" if depth==8 else f"420p{depth}"
    with p.open("wb") as f:
        f.write(f"YUV4MPEG2 W{w} H{h} F{rate.numerator}:{rate.denominator} Ip A4:3 C{c} XCOLORRANGE={'FULL' if full else 'LIMITED'}\n".encode())
        for t in range(n):
            # Stationary neutral patches plus moving bright rectangle. Hard cut at 6.
            base=lo+(hi-lo)*(1 if t<6 else 3)//5
            ys=array("H" if depth>8 else "B",[base])*(w*h)
            for y in range(40,100):
                for x in range(12+t*5,82+t*5):ys[y*w+x]=hi-2*k
            cs=array("H" if depth>8 else "B",[128*k])*(w*h//2)
            f.write(b"FRAME\n"+ys.tobytes()+cs.tobytes())
    return n
def analyze(inp,out,target,full,n):
    with inp.open("rb") as f: a=header(f.readline())
    with out.open("rb") as f: b=header(f.readline())
    w,h,fr,d,aspect,_=a
    need(b==(w,h,target,min(d,10),aspect,"XCOLORRANGE="+("FULL" if full else "LIMITED")),"Y4M header mismatch")
    ratio=target/fr; src,dst=ratio.denominator,ratio.numerator
    count=(n-1)*dst//src+1; original=0; generated=0
    it=iter_frames(inp); source=next(it); source_i=0
    min_code=1<<min(d,10); max_code=0
    for j,frame in enumerate(iter_frames(out)):
        need(j<count,"Too many output frames")
        if j*src%dst==0:
            i=j*src//dst
            while source_i<i:
                source=next(it);source_i+=1
            need(frame==quantize(source,w,h,d,full),f"Source timestamp {i} pixel mismatch")
            original+=1
        else:
            generated+=1
            if d>8:
                ar=array("H");ar.frombytes(frame)
            else:ar=frame
            mn,mx=min(ar),max(ar);min_code=min(min_code,mn);max_code=max(max_code,mx)
            need(mx < (1<<min(d,10)),"Invalid output code")
    need(original+generated==count,"Frame count mismatch")
    need(generated>0,"No generated timestamp")
    return {"input_fps":str(fr),"output_fps":str(target),"input_depth":d,"output_depth":min(d,10),"range":"PC" if full else "TV","output_frames":count,"original_timestamps":original,"intermediate_timestamps":generated,"original_policy":"P12 rounded to P10" if d==12 else "byte exact","generated_code_min":min_code,"generated_code_max":max_code}
def source_info(p):
    fp=FF.with_name("ffprobe.exe")
    q=subprocess.run([str(fp),"-v","error","-select_streams","v:0","-show_streams","-of","json",str(p)],capture_output=True,check=True,timeout=30)
    return json.loads(q.stdout)["streams"][0]
def native(inp,out,target,sig,full,log):
    run([EXE,target.numerator,target.denominator,sig,"PC" if full else "TV",10,2],log,inp,out)
    m=re.findall(r"ECHO_STATS=(\{[^\r\n]+\})",text(log))
    need(len(m)==1,"Missing native stats")
    return json.loads(m[0])
def real_case(folder,path,sig,c):
    s=source_info(path);need(s.get("pix_fmt")=="yuv420p10le" and s.get("color_primaries")=="bt2020" and s.get("color_space")=="bt2020nc" and s.get("color_transfer")==("arib-std-b67" if sig=="HLG" else "smpte2084"),"Source HDR signal not eligible")
    need(s.get("chroma_location","left")=="left","Unsupported HDR chroma siting")
    full=s.get("color_range")=="pc"; need(s.get("color_range") in ("pc","tv"),"Range untagged")
    fr=Fraction(s["avg_frame_rate"]); target=fr*2; n=24
    inp=folder/"input.y4m"; out=folder/"output.y4m"
    run([FF,"-hide_banner","-v","error","-nostdin","-i",path,"-map","0:v:0","-frames:v",n,"-an","-sn","-dn","-pix_fmt","yuv420p10le","-r",str(fr),"-strict","-1","-f","yuv4mpegpipe","-"],folder/"decode.log",out=inp)
    c["native"]=native(inp,out,target,sig,full,folder/"native.log")
    c["contract"]=analyze(inp,out,target,full,n)
    c["source"]=str(path); c["source_stream"]=s
    # Lossless source frame check is separate from encoded output tag check.
    # Explicit VUI stamping avoids the E3 shared NVENC tag-loss defect.
    tc="arib-std-b67" if sig=="HLG" else "smpte2084"
    trc=18 if sig=="HLG" else 16
    tag="pc" if full else "tv"
    dst=folder/(sig+"_EchoFG_HEVC.mkv")
    run([FF,"-hide_banner","-v","error","-nostdin","-y","-f","yuv4mpegpipe","-i","-","-an","-c:v","hevc_nvenc","-preset","p4","-rc","constqp","-qp","24","-pix_fmt","p010le","-color_range",tag,"-colorspace","bt2020nc","-color_primaries","bt2020","-color_trc",tc,"-bsf:v",f"hevc_metadata=video_full_range_flag={int(full)}:colour_primaries=9:transfer_characteristics={trc}:matrix_coefficients=9",dst],folder/"encode.log",inp=out)
    m=source_info(dst);need(m.get("pix_fmt")=="yuv420p10le" and m.get("color_range")==tag and m.get("color_transfer")==tc and m.get("color_space")=="bt2020nc" and m.get("color_primaries")=="bt2020","Final HEVC signal mismatch")
    c["encoded_stream"]=m; c["visual"]="NOT_RUN"
    inp.unlink();out.unlink()
def self_test():
    import tempfile
    with tempfile.TemporaryDirectory() as d:
        d=Path(d);a=d/"a.y4m";b=d/"b.y4m"
        n=create_synthetic(a,12,True,Fraction(24000,1001))
        with b.open("wb") as f:
            f.write(b"YUV4MPEG2 W320 H180 F60000:1001 Ip A4:3 C420p10 XCOLORRANGE=FULL\n")
            frames=list(iter_frames(a))
            for j in range((n-1)*5//2+1):
                f.write(b"FRAME\n"+quantize(frames[j*2//5],320,180,12,True))
        assert analyze(a,b,Fraction(60000,1001),True,n)["output_frames"]==28
    print("E5 verifier self-test PASS (CPU fixture, not GPU)")
def main():
    if sys.argv[1:]==["--self-test"]:self_test();return 0
    root=ROOT/("Results_EchoFG_E5_"+uuid.uuid4().hex[:8]);root.mkdir()
    result={"status":"FAIL","cases":[],"scope":"standalone Y4M backend contract, no FGS integration or visual acceptance"}
    try:
        proof=text(ROOT/"DROPIN_CI_PROOF.txt"); result["ci_proof"]=proof
        need(digest(EXE)==dict(line.split("=",1) for line in proof.splitlines() if "=" in line)["dropin_sha256"].lower(),"EXE SHA mismatch")
        result["shaders"]={p.name:digest(p) for p in sorted((ROOT/"dropin").glob("*.cso"))};need(len(result["shaders"])==25,"Shader count mismatch")
        cases=[("SDR_TV_P8_24to60",8,False,"SDR",Fraction(24),Fraction(60),False),
               ("SDR_PC_P8_NTSC",8,True,"SDR",Fraction(24000,1001),Fraction(60000,1001),True),
               ("PQ_TV_P10_2x",10,False,"PQ",Fraction(30),Fraction(60),False),
               ("PQ_PC_P10_24to60",10,True,"PQ",Fraction(24),Fraction(60),False),
               ("HLG_TV_P10_2x",10,False,"HLG",Fraction(25),Fraction(50),False),
               ("HLG_PC_P12_24to60",12,True,"HLG",Fraction(24),Fraction(60),False),
               ("PQ_TV_P12_NTSC",12,False,"PQ",Fraction(24000,1001),Fraction(60000,1001),False)]
        for name,d,full,sig,fr,target,centered in cases:
            print("Test",name,flush=True);folder=root/name;folder.mkdir()
            c={"case":name,"status":"FAIL"};result["cases"].append(c)
            try:
                inp=folder/"input.y4m";out=folder/"output.y4m"
                n=create_synthetic(inp,d,full,fr,centered)
                c["native"]=native(inp,out,target,sig,full,folder/"native.log")
                c["contract"]=analyze(inp,out,target,full,n)
                need(c["native"]["output_frames"]==c["contract"]["output_frames"] and c["native"]["original_frames"]==c["contract"]["original_timestamps"],"Native stats disagreement")
                need(c["native"]["generated_frames"]>0 and c["native"]["guarded_frames"]>0,"No generated or guarded frame")
                c["status"]="PASS";inp.unlink();out.unlink()
            except Exception as e:c["error"]=str(e);c["traceback"]=traceback.format_exc()
            if len(result["cases"])==1 and c["status"]!="PASS":break
        if all(c["status"]=="PASS" for c in result["cases"]):
            for sig,name in (("PQ","1080p HDR 59.94 30s HEVC.mkv"),("HLG","1080p HLG 50 30s HEVC.mp4")):
                print("Real",sig,flush=True);folder=root/("real_"+sig);folder.mkdir()
                c={"case":"real_"+sig,"status":"FAIL"};result["cases"].append(c)
                try:
                    if not (MEDIA/name).is_file():c.update(status="NOT_RUN",reason="Known source missing");continue
                    need(shutil.disk_usage(root).free>=2*1024**3,"Need 2 GiB workspace")
                    real_case(folder,MEDIA/name,sig,c);c["status"]="PASS"
                except Exception as e:c["error"]=str(e);c["traceback"]=traceback.format_exc()
        result["status"]="PASS" if all(c["status"]=="PASS" for c in result["cases"]) else "PARTIAL" if all(c["status"] in ("PASS","NOT_RUN") for c in result["cases"]) else "FAIL"
    except Exception as e: result["error"]=str(e);result["traceback"]=traceback.format_exc()
    finally:
        (root/"summary.json").write_text(json.dumps(result,ensure_ascii=False,indent=2),encoding="utf-8")
        z=root.with_suffix(".zip")
        with zipfile.ZipFile(z,"w",zipfile.ZIP_DEFLATED) as a:
            for p in root.rglob("*"):
                if p.is_file() and p.suffix in (".json",".log",".txt"):a.write(p,p.relative_to(root))
        print("STATUS="+result["status"]+"\nRESULTS="+str(z),flush=True)
    return 0 if result["status"] in ("PASS","PARTIAL") else 1
if __name__=="__main__":sys.exit(main())
