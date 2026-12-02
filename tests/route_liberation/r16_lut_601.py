"""R16a: controlled BT.601 GPU LUT signal and pixel acceptance."""
import argparse
import array
import json
import math
import re
import shutil
import subprocess
import sys
import threading
import uuid
from pathlib import Path

import route_benchmark as rb
import runtime_smoke as sm
from runtime_batch import review_output

CASES = [
    ("601-NTSC-TV-8bit", 480, "smpte170m", "smpte170m", "tv", "yuv420p", "8/9", True),
    ("601-PAL-PC-10bit", 576, "bt470bg", "bt709", "pc", "yuv420p10le", "16/15", False),
]
CUBE = """LUT_3D_SIZE 2
0.025 0.020 0.015
0.925 0.020 0.035
0.050 0.950 0.015
0.950 0.950 0.035
0.025 0.020 0.935
0.925 0.020 0.955
0.050 0.950 0.935
0.950 0.950 0.955
"""

def fixture_command(ffmpeg, path, case):
    _, h, matrix, trc, levels, pix, sar, audio = case
    graph = ",".join(["drawbox=x=%d:y=32:w=96:h=64:color=%s:t=fill" %
        (24+i*112, color) for i,color in enumerate(("black","white","gray","red","green","blue"))] +
        ["scale=in_color_matrix=bt601:out_color_matrix=bt601:in_range=tv:out_range="+levels,
         "format="+pix, "setsar="+sar,
         "setparams=range="+("full" if levels=="pc" else "limited")+":colorspace="+matrix+
         ":color_primaries="+matrix+":color_trc="+trc])
    args = [ffmpeg,"-v","error","-nostdin","-y","-filter_threads","2","-f","lavfi","-i",
            "testsrc2=size=720x%d:rate=25:duration=4"%h]
    if audio:
        args += ["-f","lavfi","-i","sine=frequency=440:sample_rate=48000:duration=4"]
    args += ["-vf",graph,"-c:v","ffv1","-threads:v","2","-pix_fmt",pix,
             "-color_range",levels,"-colorspace",matrix,"-color_primaries",matrix,"-color_trc",trc]
    if audio:
        args += ["-c:a","pcm_s16le"]
    return args+[path]

def patch_means(data,h):
    a=array.array("H")
    a.frombytes(data)
    if sys.byteorder!="little": a.byteswap()
    if len(a)!=720*h*3//2: raise ValueError("reference raw frame size differs")
    result=[]
    for i in range(6):
        cx=24+i*112+48
        values=[]
        for offset,w,scale in ((0,720,1),(720*h,360,2),(720*h+180*h,360,2)):
            x,y=cx//scale,64//scale
            r=8//scale
            values.append(sum(a[offset+j*w+k] for j in range(y-r,y+r) for k in range(x-r,x+r))/(4*r*r))
        result.append(values)
    return result

def raw(ffmpeg,path):
    return subprocess.run([str(ffmpeg),"-v","error","-i",str(path),"-map","0:v:0","-frames:v","1",
                           "-pix_fmt","yuv420p10le","-f","rawvideo","-"],capture_output=True,check=True,timeout=30).stdout

def quality(ffmpeg,cpu,gpu,h,log):
    p=subprocess.run([str(ffmpeg),"-hide_banner","-i",str(cpu),"-i",str(gpu),"-lavfi",
                      "[0:v]setpts=PTS-STARTPTS[a];[1:v]setpts=PTS-STARTPTS[b];[a][b]psnr",
                      "-an","-f","null","-"],capture_output=True,timeout=60)
    log.write_bytes(p.stderr)
    values=re.findall(r"PSNR y:([0-9.]+|inf) u:([0-9.]+|inf) v:([0-9.]+|inf) average:([0-9.]+|inf)",p.stderr.decode(errors="replace"))
    if p.returncode or not values: raise ValueError("PSNR comparison failed")
    c,g=patch_means(raw(ffmpeg,cpu),h),patch_means(raw(ffmpeg,gpu),h)
    delta=max(abs(a-b) for row1,row2 in zip(c,g) for a,b in zip(row1,row2))
    score=float(values[-1][-1])
    return {"patch_cpu_yuv":c,"patch_gpu_yuv":g,"max_patch_delta_10bit":delta,
            "patch_limit_10bit":8,"patch_status":"PASS" if delta<=8 else "FAIL",
            "psnr_db":values[-1],"psnr_screen":"PASS" if score>=50 else "REVIEW"}

def self_test():
    for cid,h,m,t,r,p,s,a in CASES:
        tags=sm.lut_output_tags({"color_space":m,"color_primaries":m,"color_transfer":t,"color_range":r,"pix_fmt":p},"lut-gpu")
        assert tags=={"color_space":m,"color_primaries":m,"color_transfer":t,"color_range":r}
        cmd=fixture_command("ffmpeg","out.mkv",(cid,h,m,t,r,p,s,a))
        assert cmd[cmd.index("-pix_fmt")+1]==p
        assert patch_means(bytes(720*h*3),h)==[[0.,0.,0.]]*6
    assert sm.lut_output_tags({"color_space":"smpte170m","pix_fmt":"yuv420p"},"lut-gpu")["color_primaries"]=="bt709"
    for bad in ({"color_space":"bt470bg","color_primaries":"bt2020"},{"color_space":"bt470bg","color_range":"tv","pix_fmt":"yuvj420p"}):
        try: sm.lut_output_tags(bad,"lut-gpu")
        except ValueError: pass
        else: raise AssertionError("invalid input accepted")
    print("PASS R16a independent signal, fixture and patch contracts")

def main():
    p=argparse.ArgumentParser()
    p.add_argument("--self-test",action="store_true")
    p.add_argument("--candidate",type=Path)
    p.add_argument("--ffmpeg",type=Path)
    p.add_argument("--proof",type=Path)
    p.add_argument("--out",type=Path)
    a=p.parse_args()
    if a.self_test:
        self_test()
        return 0
    folder=a.out.resolve()/("Results_RL_R16a_"+uuid.uuid4().hex[:12])
    folder.mkdir(parents=True)
    report={"schema":1,"status":"FAIL","results":[]}
    cancel=threading.Event()
    try:
        exe=a.candidate.resolve(strict=True); ffmpeg=sm.locate_ffmpeg(a.ffmpeg)
        proof=dict(line.split("=",1) for line in a.proof.read_text(encoding="utf-8-sig").splitlines() if "=" in line)
        if rb.sha256(exe).lower()!=proof["ExecutableSHA256"].lower(): raise ValueError("candidate hash differs")
        report.update(commit=proof["GitCommit"],exe_sha256=rb.sha256(exe),ffmpeg_sha256=rb.sha256(ffmpeg))
        shutil.copy2(a.proof,folder/"CI_PROOF.txt")
        assets=folder/"fixtures"; assets.mkdir()
        lut=assets/"warm.cube"; lut.write_text(CUBE,encoding="ascii")
        ready=True
        for case in CASES:
            cid,h,m,t,r,pix,sar,audio=case
            row={"case_id":cid,"status":"NOT_RUN","visual":"NOT_RUN"}
            report["results"].append(row)
            if not ready: continue
            try:
                row["status"]="FAIL"
                src=assets/(cid+".mkv")
                if rb.run_process(fixture_command(ffmpeg,src,case),assets,folder/(cid+"_fixture.log"),90,cancel)["status"]!="PASS":
                    raise ValueError("fixture creation failed")
                v=sm.video(sm.probe(src,ffmpeg.with_name("ffprobe.exe")))
                if any(v.get(k)!=x for k,x in {"width":720,"height":h,"nb_read_frames":"100","color_space":m,"color_primaries":m,"color_transfer":t,"color_range":r,"pix_fmt":pix,"sample_aspect_ratio":sar.replace("/",":")}.items()):
                    raise ValueError("fixture metadata differs: "+str(v))
                case_dir=folder/cid; case_dir.mkdir()
                result=rb.run_process([sys.executable,rb.HERE/"runtime_smoke.py","--run","--exe",exe,"--source",src,
                                       "--out",case_dir,"--expect-route","lut-gpu","--ffmpeg",ffmpeg,"--lut",lut],
                                      assets,folder/(cid+"_runner.log"),720,cancel)
                zips=list(case_dir.glob("Results_RL_R00b_*.zip"))
                if len(zips)!=1: raise ValueError("runtime evidence missing")
                shutil.copy2(zips[0],folder/(cid+"_runtime.zip"))
                data=json.loads((zips[0].with_suffix("")/"summary.json").read_text(encoding="utf-8"))
                row["runtime"]=data
                if result["status"]!="PASS" or data["status"]!="PASS": raise ValueError("GPU route failed")
                cpu=Path(data["lut_cpu_reference"]); gpu=Path(data["lut_sample"])
                for path,key in ((cpu,"lut_cpu_reference_sha256"),(gpu,"lut_sample_sha256")):
                    if rb.sha256(path)!=data[key]: raise ValueError("sample hash changed")
                row["quality"]=quality(ffmpeg,cpu,gpu,h,folder/(cid+"_psnr.log"))
                print(json.dumps(row["quality"],indent=2),flush=True)
                if row["quality"]["patch_status"]!="PASS": raise ValueError("flat patch color difference exceeds screen")
                def confirm(prompt):
                    import ctypes
                    msg=cid+"\n"+str(data["output"])+"\nCheck color bars, levels, aspect ratio and motion. Correct?"
                    return "y" if ctypes.windll.user32.MessageBoxW(None,msg,"FGS R16a",0x4|0x100|0x10000)==6 else "n"
                row["visual"]=review_output(cid,data["output"],confirm=confirm)
                if row["visual"]!="PASS": raise ValueError("visual rejected")
                row["status"]="PASS"
            except Exception as exc:
                row["error"]=repr(exc);ready=False
        if all(row["status"]=="PASS" for row in report["results"]): report["status"]="PASS"
    except (Exception,KeyboardInterrupt) as exc:
        report["error"]=repr(exc);cancel.set()
    finally:
        print("Results:",rb.package(folder,report),flush=True)
    return 0 if report["status"]=="PASS" else 1

if __name__=="__main__":
    sys.exit(main())
