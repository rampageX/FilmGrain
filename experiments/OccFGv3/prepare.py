# SPDX-License-Identifier: MIT
# Generate an isolated 3.9 runtime. The checked-in upstream sources remain unmodified.
import hashlib
from pathlib import Path
import re
import shutil
import subprocess
import sys

root = Path(__file__).resolve().parent
up = root / "upstream"
work = Path(sys.argv[1]).resolve()
if work.exists():
    raise RuntimeError("Candidate work directory already exists")

def git_blob(data):
    return hashlib.sha1(b"blob " + str(len(data)).encode() + b"\0" + data).hexdigest()

for line in (root / "UPSTREAM.txt").read_text(encoding="utf-8").splitlines()[4:]:
    original, normalized, path = line.split("  ", 2)
    data = (up / path).read_bytes()
    if not path.endswith(".npz"):
        data = data.replace(b"\r\n", b"\n")
    if git_blob(data) != normalized:
        raise RuntimeError("Upstream blob mismatch: " + path)

shutil.copytree(root.parent / "EchoFG", work)
subprocess.run([sys.executable, str(work / "prepare.py")], check=True)
subprocess.run([sys.executable, str(work / "prepare_dropin.py")], check=True)
# The original EchoFG motion passes and FGS Y4M/clock adapter remain unchanged.
# Keep the new engine's original relative C++ layout; only adapt includes/resources.
shutil.copytree(up / "Source", work / "occ3" / "Source")
src = work / "occ3" / "Source"
shaders = work / "dropin"
ss = up / "Shaders" / "d3d11"
for name in ("cs_occ3_motion.hlsl", "cs_occ3_net.hlsl", "occ3_common.hlsli", "cs_echo_synth.hlsl"):
    shutil.copyfile(ss / name, shaders / name)
shutil.copytree(ss / "occ3_net", shaders / "occ3_net")
# The FGS HLG analysis extension is an overlay on the same upstream EchoStorm helper.
# Preserve original PQ/SDR code and HLG code-domain synthesis.
base_hdr = (ss / "echo_hdr.hlsli").read_text(encoding="utf-8")
fgs_hdr = (shaders / "echo_hdr.hlsli").read_text(encoding="utf-8")
assert "if(encoding==3u)" in fgs_hdr and "HlgToNits" in fgs_hdr
assert base_hdr.replace("\n", "").count("float3 ToSdr(") == 1

def patch(path, pairs):
    p = work / path
    s = p.read_text(encoding="utf-8")
    for old, new in pairs:
        if s.count(old) != 1:
            raise RuntimeError(f"{path}: anchor mismatch {old!r}")
        s = s.replace(old, new, 1)
    p.write_text(s, encoding="utf-8", newline="\n")

inc = '#include "../../resource.h"\n#include "../../Helper.h"'
for path in ("occ3/Source/FrameGen/occ/OccSynth3.cpp", "occ3/Source/FrameGen/echo/EchoSynth11.cpp"):
    patch(path, [(inc, '#include "ShaderLoader.h"')])
patch("occ3/Source/GpuPass.h", [
    ('#include "Utils/Util.h"   // GetDataFromResource', '#include "ShaderLoader.h" // FGS standalone shader lookup')])
patch("occ3/Source/DLSS/DlssOpticalFlow.cpp", [
    ('#include "stdafx.h"', '#include "stdafx.h"\n#include <algorithm>\n#include <format>\n#include <vector>')])
# Report exact internal motion path without adding selection/fallback to the host.
patch("occ3/Source/FrameGen/occ/OccSynth3.h", [
    ('const std::wstring& Status() const { return m_status; }',
     'const std::wstring& Status() const { return m_status; }\n\tbool UsedCoarseFlow() const { return m_bCoarse; }')])
# Upstream's native coarse path assumes grid 4 and a fixed scale of four. If
# the device cannot return exactly that grid, use upstream CoarseMean instead.
patch("occ3/Source/FrameGen/occ/OccSynth3.cpp", [
    ('&& m_CoarseFlow.Bidirectional()) {', '&& m_CoarseFlow.Bidirectional() && m_CoarseFlow.GridSize() == 4) {')])
# Shader inventory: exact upstream compile order, including dormant RIFE entry
# points required by COccSynth3::Init. No RIFE runtime or motion is passed.
synth = ["Clear","Err0","Box5","ErrA","Splat","Hyp1","Hyp2","Holes","Synth","GrainStat","MakeView"]
compile_cmd = (up / "Shaders" / "compile_shaders.cmd").read_text(encoding="utf-8")
spec = [(f"cs_echo_flow.hlsl", "main", [("PASS", str(i))]) for i in range(6)]
spec += [("cs_echo_flowfix.hlsl", x, []) for x in ("Luma","TileMode","Decide","Apply")]
spec += [("cs_echo_synth.hlsl", x, []) for x in synth]
occ_ids = []
for line in compile_cmd.splitlines():
    m = re.search(r'/Fo "[^"]*\\(cs_occ3_\w+)\.cso" "d3d11\\([^"]+)" /E (\w+)(.*)$', line)
    if m:
        name, path, entry, flags = m.groups()
        occ_ids.append("IDF_CS_11_" + name.removeprefix("cs_").upper())
        spec.append((path.replace("\\", "/"), entry, [(x, "1") for x in re.findall(r"/D(\w+)", flags)]))
assert len(occ_ids) == 41 and len(spec) == 62
# Verify the upstream resource IDs match the compile script ordering.
resources = (up / "Source" / "resource.h").read_text(encoding="utf-8")
first = int(re.search(r"#define IDF_CS_11_OCC3_FIRST\s+(\d+)", resources).group(1))
for i, name in enumerate(occ_ids):
    m = re.search(r"#define " + name + r"\s+(\d+)", resources)
    assert m and int(m.group(1)) == first + i, name
p = work / "ShaderLoader.h"
s = p.read_text(encoding="utf-8")
a = s.index("IDF_CS_11_ECHO_SYNTH_CLEAR")
b = s.index("ShaderTotal", a)
s = s[:a] + ", ".join("IDF_CS_11_ECHO_SYNTH_" + x.upper() for x in synth) + ", " + ", ".join(occ_ids) + ", ShaderTotal, IDF_CS_11_OCC3_FIRST = " + occ_ids[0] + s[b+len("ShaderTotal"):]
p.write_text(s, encoding="utf-8", newline="\n")
# Reuse the proven shader load/write path. D3DCompile macro storage remains live.
rows = []
for path, entry, macros in spec:
    values = [f'{{"{key}","{value}"}}' for key, value in macros] + ["{nullptr,nullptr}"]
    values += ["{nullptr,nullptr}"] * (3 - len(values))
    rows.append('  {L"' + path + '","' + entry + '",{' + ",".join(values) + '}},')
p = work / "ShaderLoader.cpp"
s = p.read_text(encoding="utf-8")
a = s.index(" const char* entries[]=")
b = s.index("  if(errors)", a)
s = s[:a] + ''' struct Spec { const wchar_t* file; const char* entry; D3D_SHADER_MACRO macros[3]; };
 static const Spec specs[] = {
''' + "\n".join(rows) + '''
 };
 static_assert(std::size(specs)==ShaderTotal);
 for(UINT i=0;i<ShaderTotal;++i){
  const auto& item=specs[i];
  auto file=dir/item.file;
  CComPtr<ID3DBlob> errors;
  auto hr=D3DCompileFromFile(file.c_str(),item.macros,D3D_COMPILE_STANDARD_FILE_INCLUDE,item.entry,"cs_5_0",D3DCOMPILE_OPTIMIZATION_LEVEL3,0,&blobs[i],&errors);
''' + s[b:]
p.write_text(s, encoding="utf-8", newline="\n")

# Keep production file/stream endpoints and clocks exactly. No implicit engine
# fallback. WARP is reachable only by explicit test invocation, never the host.
patch("EchoDropIn.cpp", [
    ('#include "EchoSynth11.h"', '#include "occ3/Source/FrameGen/occ/OccSynth3.h"\n#include <optional>'),
    ('using Bytes=std::vector<uint8_t>;', 'using Bytes=std::vector<uint8_t>;\n' + (root / "GpuTiming.inc").read_text(encoding="utf-8")),
    ('const auto dir=std::filesystem::absolute(argv[0]).parent_path()/L"dropin";',
     'const auto dir=std::filesystem::absolute(argv[0]).parent_path()/L"dropin";\n const bool warpTest=argc>1&&std::wstring(argv[1])==L"--occ3-warp-test";\n if(warpTest){--argc;++argv;}'),
    ('std::cerr<<"ECHO_MOTION grain_aware="', 'std::cerr<<"OCCFGV3 upstream=22e9ecfc6e60879f23e080d97d0d5284d084bf7b\\n";\n std::cerr<<"ECHO_MOTION grain_aware="'),
    ('if(!adapter)throw std::runtime_error("NVIDIA adapter not found");', 'if(!warpTest&&!adapter)throw std::runtime_error("NVIDIA adapter not found");'),
    ('D3D11CreateDevice(adapter,D3D_DRIVER_TYPE_UNKNOWN', 'D3D11CreateDevice(warpTest?nullptr:adapter.p,warpTest?D3D_DRIVER_TYPE_WARP:D3D_DRIVER_TYPE_UNKNOWN'),
    ('std::wcerr<<L"Adapter: "<<desc.Description', 'std::wcerr<<L"Adapter: "<<(warpTest?L"WARP (test only)":desc.Description)'),
    ('CEchoFlow flow,reverse;CEchoSynth11 synth;synth.SetAnalysisScale(scale);', 'CEchoFlow flow,reverse;COccSynth3 synth;'),
    ('synth.Ensure(d,w,h)', 'synth.Ensure(d,c,w,h)'),
    ('Texture a,b,g;a.init', 'std::wcerr<<synth.Status()<<L"\\n";\n Texture a,b,g;a.init'),
    ('auto start=Clock::now();', 'std::optional<GpuTiming> gpu;\n if(!warpTest)gpu.emplace(d.p);\n int priorCoarse=-1;\n auto start=Clock::now();'),
    ('if(!motion){flow.Measure', 'if(gpu)gpu->begin(c);\n    if(!motion){flow.Measure'),
    ('motion=true;}\n    if(!synth.Make', 'motion=true;}\n    if(gpu)gpu->motionEnd(c);\n    if(!synth.Make'),
    ('synth.Make(c,a.s,b.s,flow.MotionView(),g.u,float(t),enc,203.f,0.f,0.f,options.bidirectional?reverse.MotionView():nullptr)',
     'synth.Make(c,a.s,b.s,flow.MotionView(),options.bidirectional?reverse.MotionView():nullptr,g.u,float(t),enc,203.f,enc==0?1.f:0.f,pair+1,pair+1,pair+2)'),
    ('bridge.download(c,g,out);writeFrame(out);++generated;', 'if(gpu)gpu->end(c);\n    const int coarse=synth.UsedCoarseFlow()?1:0;\n    if(coarse!=priorCoarse){std::cerr<<"OCCFGV3_COARSE="<<(coarse?"NVOF":"CoarseMean")<<"\\n";priorCoarse=coarse;}\n    bridge.download(c,g,out);if(gpu)gpu->collect(c);writeFrame(out);++generated;'),
    ('double elapsed=std::chrono::duration<double>(Clock::now()-start).count();', 'if(gpu)gpu->report();\n double elapsed=std::chrono::duration<double>(Clock::now()-start).count();')])
