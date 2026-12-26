# SPDX-License-Identifier: MIT
# Generate an isolated runtime from the existing EchoFG transport plus the exact 3.6 synthesis.
import hashlib
import shutil
import subprocess
import sys
from pathlib import Path

root = Path(__file__).resolve().parent
up = root / 'upstream'
work = Path(sys.argv[1]).resolve()
reference = len(sys.argv) == 3 and sys.argv[2] == "reference"
if work.exists():
    raise RuntimeError('Candidate work directory already exists')
for line in (root / 'UPSTREAM.txt').read_text().splitlines()[4:]:
    sha, path = line.split('  ', 1)
    data = (up / Path(path).name).read_bytes()
    # Windows checkout may normalize line endings; upstream blobs are LF.
    data = data.replace(b'\r\n', b'\n')
    assert hashlib.sha1(b'blob ' + str(len(data)).encode() + b'\0' + data).hexdigest() == sha, path
shutil.copytree(root.parent / 'EchoFG', work)
subprocess.run([sys.executable, str(work / 'prepare.py')], check=True)
subprocess.run([sys.executable, str(work / 'prepare_dropin.py')], check=True)

def patch(path, pairs):
    p = work / path
    s = p.read_text(encoding='utf-8')
    for old, new in pairs:
        if s.count(old) != 1:
            raise RuntimeError(f'{path}: anchor mismatch {old!r}')
        s = s.replace(old, new, 1)
    p.write_text(s, encoding='utf-8', newline='\n')

if not reference:
    for name in ('EchoSynth11.cpp','EchoSynth11.h','GpuPass.h'):
        shutil.copyfile(up / name, work / name)
    patch('EchoSynth11.cpp', [('#include "../../resource.h"\n#include "../../Helper.h"', '#include "ShaderLoader.h"')])
    patch('EchoSynth11.h', [('#include "../../GpuPass.h"', '#include "GpuPass.h"')])
    patch('GpuPass.h', [('#include "Utils/Util.h"   // GetDataFromResource', '#include "ShaderLoader.h" // FGS standalone resource adapter')])
    for name in ('cs_echo_synth.hlsl','cs_echo_judge.hlsl','echo_judge_net.hlsli','echo_hdr.hlsli'):
        shutil.copyfile(up / name, work / 'dropin' / name)
    # 10 existing motion shaders then 11 upstream synthesis and 11 judge entries.
    synth = ['Clear','Err0','Box5','ErrA','Splat','Hyp1','Hyp2','Holes','Synth','GrainStat','MakeView']
    judge = ['Half','Field','Refine','Median','FromA','Own','Keep','Judge','Weigh','Draw','Grain']
    p = work / 'ShaderLoader.h'
    s = p.read_text(); a = s.index('IDF_CS_11_ECHO_SYNTH_CLEAR'); b = s.index('ShaderTotal', a)
    s = s[:a] + ', '.join('IDF_CS_11_ECHO_SYNTH_'+x.upper() for x in synth) + ', ' + ', '.join('IDF_CS_11_ECHO_JUDGE_'+x.upper() for x in judge) + ', ' + s[b:]
    p.write_text(s, encoding='utf-8', newline='\n')
    patch('ShaderLoader.cpp', [
        ('"Luma","TileMode","Decide","Apply","Clear","Err0","Box5","ErrA","Splat","Hyp1","Hyp2","Holes","Synth","MarkPrep","MarkLarge","MarkUpdate","GrainStat"', ','.join('"'+x+'"' for x in ['Luma','TileMode','Decide','Apply']+synth+judge)),
        ('i<10?L"cs_echo_flowfix.hlsl":L"cs_echo_synth.hlsl"','i<10?L"cs_echo_flowfix.hlsl":i<21?L"cs_echo_synth.hlsl":L"cs_echo_judge.hlsl"')])
    # Preserve clock, endpoints, cut guard and bridge as-is. Use 3.6 player's synthesis settings.
    patch('EchoDropIn.cpp', [
        ('CEchoFlow flow,reverse;CEchoSynth11 synth;synth.SetAnalysisScale(scale);','CEchoFlow flow,reverse;CEchoSynth11 synth;synth.SetJudged(true);'),
        ('std::cerr<<"ECHO_MOTION grain_aware="','std::cerr<<"OCCFGV2 upstream=e92fae0f7c392acc151b3854e6c91457f240d31c\\n";\n std::cerr<<"ECHO_MOTION grain_aware="'),
        ('Texture a,b,g;a.init','std::wcerr<<synth.Status()<<L"\\n";\n Texture a,b,g;a.init'),
        ('float(t),enc,203.f,0.f,0.f,options.bidirectional?reverse.MotionView():nullptr','float(t),enc,203.f,0.6f,enc==0?1.f:0.f,pair+1,pair+1,pair+2,options.bidirectional?reverse.MotionView():nullptr')])

# Measure the actual GPU dispatch span, excluding YUV staging and encoder time.
# Both experimental executables use the same instrumentation. No per-pass flush.
patch('EchoDropIn.cpp', [
    ('using Bytes=std::vector<uint8_t>;', 'using Bytes=std::vector<uint8_t>;\n'+(root/'GpuTiming.inc').read_text()),
    ('auto start=Clock::now();', 'GpuTiming gpu(d);\n auto start=Clock::now();'),
    ('if(!motion){flow.Measure', 'gpu.begin(c);\n    if(!motion){flow.Measure'),
    ('motion=true;}\n    if(!synth.Make', 'motion=true;}\n    gpu.motionEnd(c);\n    if(!synth.Make'),
    ('bridge.download(c,g,out);writeFrame(out);++generated;', 'gpu.end(c);\n    bridge.download(c,g,out);gpu.collect(c);writeFrame(out);++generated;'),
    ('double elapsed=std::chrono::duration<double>(Clock::now()-start).count();','gpu.report();\n double elapsed=std::chrono::duration<double>(Clock::now()-start).count();')])
