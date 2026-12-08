"""Actual FGS shared SVT route, fixed experimental writer; CI-only Python oracle."""
import argparse
import hashlib
import json
import pathlib
import shutil
import subprocess
import tempfile
import urllib.request
import zipfile
from fractions import Fraction
from gw04_model_oracle import Model, compare_payloads, read_payloads
from gw04_reference_plan import make_plan, read_trace, ticks

p=argparse.ArgumentParser()
for k in ("evidence","driver","app","writer"):
    p.add_argument(k,type=pathlib.Path)
p.add_argument("--gpu-resize",action="store_true",help="Run only actual GPU Resize cases on a Vulkan-capable machine")
p.add_argument("--ffmpeg",type=pathlib.Path,help="Use an existing Master ffmpeg.exe instead of downloading the pinned release")
a=p.parse_args()
out=a.evidence.resolve();out.mkdir(parents=True,exist_ok=True)
driver=a.driver.resolve();app=a.app.resolve();writer=a.writer.resolve()

def run(args,label):
    p=subprocess.run([str(x) for x in args],stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=300)
    (out/label).write_bytes(p.stdout)
    if p.returncode:raise RuntimeError((label,p.returncode,p.stdout[-6000:]))
    return p.stdout

def download(root,name,url,hash_,exe):
    z=root/(name+".zip");urllib.request.urlretrieve(url,z)
    with z.open("rb") as f:assert hashlib.file_digest(f,"sha256").hexdigest()==hash_
    with zipfile.ZipFile(z) as f:f.extractall(root/name)
    files=list((root/name).rglob(exe));assert len(files)==1
    return files[0]

def clock(probe,file,label):
    j=json.loads(run([probe,"-v","error","-select_streams","v:0","-show_frames","-show_entries",
        "stream=time_base:frame=pts,duration","-of","json",file],label+"-frames.json"))
    tb=Fraction(j["streams"][0]["time_base"]);fs=j["frames"]
    assert fs and fs[-1]["duration"]>0
    return [int(f["pts"])*tb for f in fs],(fs[-1]["pts"]+fs[-1]["duration"])*tb

def trace(ff,probe,file,label,pts):
    j=json.loads(run([probe,"-v","error","-select_streams","v:0","-show_packets","-show_entries",
        "stream=time_base:packet=pts","-of","json",file],label+"-packets.json"))
    raw=run([ff,"-hide_banner","-nostats","-copyts","-i",file,"-map","0:v:0","-c","copy",
        "-bsf:v","trace_headers","-f","null","-"],label+".trace.log").decode(errors="replace")
    rows,stats=make_plan(read_trace(raw,j),pts)
    return rows,stats,raw

def pixels(ff,file,label):
    raw=run([ff,"-v","error","-c:v","libdav1d","-filmgrain","0","-i",file,
        "-map","0:v:0","-an","-f","framemd5","-"],label+".framemd5").decode()
    return [x.split(",")[-1].strip() for x in raw.splitlines() if x and not x.startswith("#")]

def audio_hash(probe,file,label):
    j=json.loads(run([probe,"-v","error","-select_streams","a:0","-show_packets","-show_data_hash","sha256",
        "-show_entries","packet=pts,duration,data_hash","-of","json",file],label+"-audio.json"))
    assert j["packets"]
    return j["packets"]

def make_table(path,pts,end):
    expected={}
    lines=["filmgrn1"]
    b=[ticks(x) for x in pts+[end]]
    for i,(start,stop) in enumerate(zip(b,b[1:])):
        seed=(65000+i*37)&65535
        if i%3==0:
            lines.append(f"E {start} {stop} 0 {seed} 0")
            continue
        explicit=i%3==1
        lag=1;n=2*lag*(lag+1)
        y=((0,12+i%20),(255,42+i%20))
        cb=((0,17),(255,33)) if explicit else ()
        cr=((0,19),(255,35)) if explicit else ()
        params=(lag,7,1,9,int(not explicit),1,31,73,260,41,83,380)
        coeffs=((1,-2,3,-4),(2,-3,4,-5,6),(-1,2,-3,4,-5))
        model=Model(params,(y,cb,cr),coeffs)
        # Independent 50% expected curve scaling (not the FGS generated table).
        scaled=Model(params,tuple(tuple((x,(v*50+50)//100) for x,v in c) for c in model.curves),coeffs)
        expected[start]=(scaled,seed)
        lines += [f"E {start} {stop} 1 {seed} 1","p "+" ".join(map(str,params))]
        for name,curve in zip(("sY","sCb","sCr"),model.curves):
            lines.append(" ".join([name,str(len(curve))]+[str(v) for pair in curve for v in pair]))
        for name,coeff in zip(("cY","cCb","cCr"),coeffs):
            lines.append(" ".join([name]+[str(x) for x in coeff]))
    path.write_text("\n".join(lines)+"\n",encoding="ascii")
    return expected

report={}
cases=[("cfr",False,"style",""),("vfr",True,"restore",""),
       ("cfr-crop",False,"style-loop","crop"),("vfr-crop",True,"style-loop","crop"),
       ("restore-crop-reject",False,"restore","restore-crop")]
if a.gpu_resize:
    cases=[("cfr-lanczos",False,"style-loop","resize-lanczos"),
           ("vfr-ewa",True,"style-loop","resize-ewa"),
           ("vfr-ewahq-full",True,"style-loop","resize-ewahq")]
with tempfile.TemporaryDirectory(prefix="GW04_SVT_") as tmp:
    root=pathlib.Path(tmp)
    ff=a.ffmpeg.resolve() if a.ffmpeg else download(root,"ff","https://github.com/rampageX/FFmpeg/releases/download/fgs-2026.11.22-hdr/FGS-FFmpeg-Master-Windows-x64-Static.zip",
        "6dd17ee5f84251bb41550bc139c8221431c622519ee672c685ba8960d32ae9ac","ffmpeg.exe")
    probe=ff.with_name("ffprobe.exe")
    assert ff.is_file() and probe.is_file(), "FFmpeg and ffprobe must be together"
    run([ff,"-version"],"ffmpeg-version.log")
    with ff.open("rb") as stream:
        (out/"ffmpeg-sha256.txt").write_text(hashlib.file_digest(stream,"sha256").hexdigest()+"\n",encoding="ascii")
    stock=writer/"grav1synth.exe" if a.gpu_resize else download(root,"stock","https://github.com/rampageX/grav1synth/releases/download/v0.2.3/grav1synth-v0.2.3-windows-x64.zip",
        "ac137d6ef47dbfdb3fa870354a294e7b1f53f054884aa14fd2aff983f0c8fc91","grav1synth.exe")
    assert stock.is_file()
    for name,vfr,mode,spatial in cases:
        folder=root/(name+" & ( ) ^ % ! \u4e2d\u6587");folder.mkdir()
        source=folder/"input.mkv"
        source_range="pc" if name=="vfr-ewahq-full" else "tv"
        params=[ff,"-v","error","-f","lavfi","-i","testsrc2=size=640x480:rate=24:duration=4",
                "-f","lavfi","-i","sine=frequency=440:sample_rate=48000:duration=4",
                "-map","0:v:0","-map","1:a:0","-c:v","ffv1","-pix_fmt","yuv420p10le","-c:a","pcm_s16le",
                "-color_range",source_range,"-colorspace","bt709","-color_primaries","bt709","-color_trc","bt709"]
        vf=[]
        if source_range=="pc":vf+=["scale=in_range=tv:out_range=pc","setparams=range=full:color_primaries=bt709:color_trc=bt709:colorspace=bt709"]
        if vfr:vf+=[r"settb=1/1000,setpts=50*N+17*mod(N\,3)"]
        if vf:params+=["-vf",",".join(vf)]
        params+=["-fps_mode","passthrough","-enc_time_base:v","1/1000","-y",source]
        run(params,name+"-generate.log")
        pts,end=clock(probe,source,name+"-source");assert len(pts)==96
        assert (len(set(b-a for a,b in zip(pts,pts[1:])))>1) if vfr else (end==4)
        table=folder/"models.tbl";expected=make_table(table,pts,end)
        app_root=folder/"app";app_root.mkdir()
        dest=app_root/"GrainWorkshop_TestTools"/"ReferenceWriter"
        shutil.copytree(writer,dest)
        clean=app_root/"CI_clean.mkv"
        try:
            run([driver,"svtroute",app,ff,stock,source,table,app_root,mode,spatial],name+"-production.log")
        except RuntimeError:
            if clean.exists():
                cp,ce=clock(probe,clean,name+"-failed-clean")
                print("SOURCE",pts[-3:],end,"CLEAN",cp[-3:],ce,flush=True)
                for file,tag in [(source,"source"),(clean,"clean")]:
                    print(tag,json.dumps(json.loads(run([probe,"-v","error","-show_streams","-show_format","-of","json",file],name+"-failed-"+tag+"-streams.json")),ensure_ascii=True),flush=True)
            raise
        if spatial=="restore-crop":
            assert not (app_root/"output-path.txt").exists()
            report[name]={"rejected":True}
            continue
        final=pathlib.Path((app_root/"output-path.txt").read_text(encoding="utf-8"))
        dims={"crop":(592,416),"resize-lanczos":(320,240),"resize-ewa":(1280,960),"resize-ewahq":(320,240)}.get(spatial,(640,480))
        for f,tag,size in [(source,"source",(640,480)),(clean,"clean",dims),(final,"final",dims)]:
            j=json.loads(run([probe,"-v","error","-select_streams","v:0","-show_entries",
                "stream=width,height,pix_fmt,color_range,color_space,color_transfer,color_primaries","-of","json",f],name+"-"+tag+"-format.json"))["streams"][0]
            assert (j["width"],j["height"])==size and j["pix_fmt"]=="yuv420p10le",(name,tag,j)
            fields=("color_range","color_space","color_transfer","color_primaries")
            expected_color=(source_range,"bt709","bt709","bt709")
            observed=tuple(j.get(k) for k in fields)
            if tag=="source":
                # FFV1 fixture may omit primaries/transfer despite the CLI options.
                # Verify its actual known labels; only the output must carry
                # the fully resolved SDR signal under the FGS default policy.
                assert all(v in (None,"unknown","unspecified",want) for v,want in zip(observed,expected_color)),(name,tag,j)
                if source_range=="pc":assert observed[0]=="pc",(name,"full-range fixture not signalled",j)
                print("SOURCE SDR tags",name,dict(zip(fields,observed)),flush=True)
            else:
                assert observed==expected_color,(name,tag,j)
        assert clock(probe,clean,name+"-clean")==clock(probe,final,name+"-final")== (pts,end)
        rows,stats,_=trace(ff,probe,clean,name+"-clean",pts)
        assert stats["hidden"]>0 and stats["show_existing"]>0,stats
        actual,_,raw=trace(ff,probe,final,name+"-final",pts)
        assert rows==actual
        counts,errors=compare_payloads(actual,read_payloads(raw,True),expected,True)
        assert not errors,(name,errors[:2])
        assert pixels(ff,clean,name+"-clean")==pixels(ff,final,name+"-final")
        assert audio_hash(probe,source,name+"-source")==audio_hash(probe,clean,name+"-clean")==audio_hash(probe,final,name+"-final")
        report[name]=dict(counts,topology=stats,exact_clock=True,base_pixels_unchanged=True,audio_packets_unchanged=True,model_mismatches=0)
        print("PASS actual shared SVT route",name,json.dumps(report[name]),flush=True)
        if a.gpu_resize:
            media=out/"samples";media.mkdir(exist_ok=True)
            shutil.copy2(source,media/(name+"-input.mkv"))
            shutil.copy2(final,media/(name+"-output.mkv"))
            shutil.copy2(table,media/(name+"-model.tbl"))
        if name=="cfr":
            creative=folder/"creative";creative.mkdir()
            run([driver,"svtroute",app,ff,stock,source,table,creative,"creative",""],"creative-production.log")
            product=pathlib.Path((creative/"output-path.txt").read_text(encoding="utf-8"))
            cp,ce=clock(probe,product,"creative-output")
            assert len(cp)==len(pts) and abs(ce-end)<=Fraction(1,24),(cp[-1],ce,end)
            run([ff,"-v","error","-i",product,"-map","0:v:0","-f","null","-"],"creative-decode.log")
            inspected=creative/"actual.tbl"
            run([stock,"inspect",product,"-o",inspected,"-y"],"creative-inspect.log")
            active=sum(line.split()[3]=="1" for line in inspected.read_text(encoding="utf-8").splitlines() if line.startswith("E "))
            assert active>0,"no active AV1 grain in ordinary creative output"
            assert [x["data_hash"] for x in audio_hash(probe,source,"creative-source")]==[x["data_hash"] for x in audio_hash(probe,product,"creative-output")]
            report["creative"]={"decoded_frames":len(cp),"active_events":active,"audio_payload_unchanged":True,"stock_writer":True}
            print("PASS ordinary creative SVT",json.dumps(report["creative"]),flush=True)
            planroot=folder/"plan-audit";planroot.mkdir()
            run([driver,"svtroute",app,ff,stock,source,table,planroot,"style-loop","resize-plan"],"resize-plan.log")
            report["resize-plan"]={"passed":True,"gpu_executed":False}
            print("PASS Resize admission/geometry contracts (no GPU execution)",flush=True)
            media=out.parent/"GW04SvtManual";media.mkdir()
            shutil.copy2(source,media/"GW04_SVT_Input.mkv")
            shutil.copy2(table,media/"GW04_SVT_Model.tbl")
            shutil.copy2(final,media/"GW04_SVT_CI_Reference_50pct.mkv")
(out/"report.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
