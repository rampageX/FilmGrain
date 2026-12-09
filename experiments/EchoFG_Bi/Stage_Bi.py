#!/usr/bin/env python3
# SPDX-License-Identifier: MIT
"""A10 independent reverse flow; original quantization, matching and synthesis preserved."""
import argparse, shutil, subprocess, sys
from pathlib import Path
HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(HERE.parent/'EchoFG_GA'))
from Stage_EGM02 import apply, append_prepare, blob
HASHES={'upstream/EchoSynth11.cpp':'0de667a60d7b180c84dcc5bbd5d602183fb908f0','upstream/EchoSynth11.h':'d7feda4e3b8910719a9aff3480bce758b88296cd','upstream/cs_echo_synth.hlsl':'7ad1febc34060f04cfa8cf711457ac79a17d72cd'}
SIG=('ID3D11ShaderResourceView* pMotion, ID3D11UnorderedAccessView* pOut,','ID3D11ShaderResourceView* pMotion, ID3D11ShaderResourceView* pReverse, ID3D11UnorderedAccessView* pOut,')
CPP=[SIG,('!pMotion || !pOut','!pMotion || !pReverse || !pOut'),('{ pBefore, pNow, pMotion, nullptr }','{ pBefore, pNow, pMotion, pReverse }'),
('\tbOk = bOk && pass(Clear, 0, 0, 0.0f);\n',''),
('\tbOk = bOk && pass(Splat, 1, 0, 1.0f);\n\tbOk = bOk && pass(Splat, 1, 1, 1.0f);\n','')]
SHADER=[
('Texture2D<float2> tV : register(t2);','Texture2D<float2> tV : register(t2);\nTexture2D<float2> tReverse : register(t3);'),
('// Grain matching. A frame made','float2 ReverseAt(int2 a) {\n    float2 s = float2(0, 0);\n    [loop] for (uint y = 0; y < scale; ++y) [loop] for (uint x = 0; x < scale; ++x) s += tReverse[min(uint2(a) * scale + uint2(x, y), fsize - 1)];\n    return s / float(scale * scale);\n}\n\n// Grain matching. A frame made'),
('    float e = 1e4;\n    if (bK2[i] != kEmpty) { const float2 c = Cen(p); e = Lev(SmpA(c) - SmpC(c - Unpack(bV2[i]))); }\n    bEa0[i] = asuint(e);','    const float2 c = Cen(p);\n    bEa0[i] = asuint(Lev(SmpA(c) - SmpC(c + ReverseAt(p))));'),
('if (mode == 2) { if (bK2[i] == kEmpty) return; vec = -Unpack(bV2[i]); err = asfloat(bB2[i]); }','if (mode == 2) { vec = ReverseAt(p); err = asfloat(bB2[i]); }')]
DROP=[
('CEchoFlow flow;CEchoSynth11 synth;','CEchoFlow flow,reverse;CEchoSynth11 synth;'),
(' if(!synth.Init(d)',' if(!reverse.Init(d)||!reverse.Ensure(d,w,h))throw std::runtime_error("Reverse flow init");\n if(!synth.Init(d)'),
('if(!motion){flow.Measure(c,b.s,a.s,enc,203.f);motion=true;}','if(!motion){flow.Measure(c,b.s,a.s,enc,203.f);reverse.Prime(c,b.s,enc,203.f);reverse.Measure(c,a.s,b.s,enc,203.f);motion=true;}'),
('egm::texture(c,flow.Motion(),capture.dir/L"motion.rg16f");','egm::texture(c,flow.Motion(),capture.dir/L"motion.rg16f");\n     egm::texture(c,reverse.Motion(),capture.dir/L"reverse_motion.rg16f");'),
('flow.MotionView(),g.u','flow.MotionView(),reverse.MotionView(),g.u')]
def main():
    p=argparse.ArgumentParser();p.add_argument('--repo',type=Path,required=True);p.add_argument('--out',type=Path,required=True);a=p.parse_args()
    subprocess.run([sys.executable,str(HERE.parent/'EchoFG_Diagnostics'/'Stage_Diagnostic.py'),'--repo',str(a.repo),'--out',str(a.out)],check=True)
    for mode in ('Raw','Fixed5'):
        src=a.out/mode;dst=a.out/(mode+'_Bi')
        for path,h in HASHES.items():
            if blob((src/path).read_bytes())!=h:raise ValueError('Baseline blob mismatch: '+path)
        for path,patches in [('upstream/EchoSynth11.cpp',CPP),('upstream/EchoSynth11.h',[SIG]),('upstream/cs_echo_synth.hlsl',SHADER),('EchoDropIn.cpp',DROP)]:
            apply((src/path).read_text(encoding='utf-8'),patches)
        shutil.copytree(src,dst)
        p=dst/'prepare.py'
        p.write_bytes(append_prepare(p.read_bytes(),[('EchoSynth11.cpp',CPP),('EchoSynth11.h',[SIG])]))
        p=dst/'prepare_dropin.py'
        p.write_bytes(append_prepare(p.read_bytes(),[('dropin/cs_echo_synth.hlsl',SHADER)]))
        p=dst/'EchoDropIn.cpp';p.write_bytes(apply(p.read_text(encoding='utf-8'),DROP).encode('utf-8'))
    print('A10 generated source overlays staged; upstream unchanged')
if __name__=='__main__':main()
