#!/usr/bin/env python3
# SPDX-License-Identifier: MIT
# Run on a local Git checkout. No branch, commit, or worktree changes.
import argparse, hashlib, json, subprocess
from pathlib import Path
BASE='0ab8e8da5afa002060e0b01be5afaa85b798f24e'
ROOT='experiments/EchoFG/'
HASHES={'upstream/EchoFlow.cpp':'93ac1eae6adb689a5cd5dcda2281e99c56c9d808','upstream/EchoFlow.h':'dd0f1ac2b68a1aceef730ed29d4885d0cbd0e66f','upstream/cs_echo_flow.hlsl':'340aeb3c996ead07383dc488ae5a9e3deb77c1c9','prepare.py':'06d8a738124640d13bf8d0588ef0563a69135d52','prepare_dropin.py':'35cf21760d97eeb1ba6c915578edd4662c9a7ba1'}
def blob(b):return hashlib.sha1(b'blob '+str(len(b)).encode()+b'\0'+b).hexdigest()
def replace(s,a,b):
    if s.count(a)!=1:raise ValueError('Patch anchor mismatch: '+repr(a))
    return s.replace(a,b,1)
def cpp_patches(mode):
    return [
        ('\tm_filtered.Release();','\tm_gaRaw.Release();\n\tm_filtered.Release();'),
        ('\tif (SUCCEEDED(hr)) hr = m_filtered.Create','\tif (SUCCEEDED(hr)) hr = m_gaRaw.Create(pDevice, aw, ah, DXGI_FORMAT_R16_FLOAT);\n\tif (SUCCEEDED(hr)) hr = m_filtered.Create'),
        ('{ m_luma[cur][0].pUav }, &c, sizeof(c), Groups(m_lw[0], 8), Groups(m_lh[0], 8));',
         '{ m_gaRaw.pUav }, &c, sizeof(c), Groups(m_lw[0], 8), Groups(m_lh[0], 8));\n'
         '\t\tFlowConstants ga = { m_lw[0], m_lh[0], m_lw[0], m_lh[0] };\n'
         f'\t\tga.flags = {mode}u;\n'
         '\t\tRun(pContext, Down, { m_gaRaw.pSrv }, { m_luma[cur][0].pUav }, &ga, sizeof(ga), Groups(m_lw[0], 8), Groups(m_lh[0], 8));')]
HEADER=[('\tTex m_filtered;', '\tTex m_gaRaw;\n\tTex m_filtered;')]
def shader_patches(ga):
    anchor='RWTexture2D<float> uDst : register(u0);\n[numthreads(8, 8, 1)]\nvoid main(uint3 id : SV_DispatchThreadID) {'
    new='RWTexture2D<float> uDst : register(u0);\n'+ga+'\n[numthreads(8, 8, 1)]\nvoid main(uint3 id : SV_DispatchThreadID, uint3 group : SV_GroupID, uint lane : SV_GroupIndex) {\n    if (flags != 0u) { GAFilter(id, group, lane); return; }'
    return [(anchor,new)]
def apply(s,patches):
    for a,b in patches:s=replace(s,a,b)
    return s

def append_prepare(data, operations):
    # Keep staging self-contained for existing MSVC and UCRT64 builders, which copy a fixed file list.
    extra='\n# EGM02-A1 isolated generated-source overlay\n'
    extra+='def _ga_apply(path, changes):\n    p = root / path\n    s = p.read_text(encoding="utf-8")\n    for a, b in changes:\n        if s.count(a) != 1:\n            raise RuntimeError("EGM02 anchor mismatch: " + repr(a))\n        s = s.replace(a, b, 1)\n    p.write_bytes(s.encode("utf-8"))\n'
    for path,changes in operations:extra+=f'_ga_apply({path!r}, {changes!r})\n'
    return data+extra.encode('utf-8')

def main():
    p=argparse.ArgumentParser();p.add_argument('--repo',type=Path,required=True);p.add_argument('--out',type=Path,required=True);a=p.parse_args();repo=a.repo.resolve();out=a.out.resolve()
    if out.exists():raise FileExistsError(out)
    if out==repo or repo in out.parents:raise ValueError('Use a staging directory outside the repository')
    # git archive applies checkout EOL conversions (core.autocrlf / attributes).
    # Read the pinned Git objects directly, preserving exact blob bytes.
    tree=subprocess.check_output(['git','-C',str(repo),'ls-tree','-r','-z',BASE,'--',ROOT.rstrip('/')])
    files={}
    for entry in tree.split(b'\0'):
        if not entry:continue
        meta,rawpath=entry.split(b'\t',1)
        mode,kind,sha=meta.decode('ascii').split()
        path=rawpath.decode('utf-8')
        if kind!='blob' or mode not in ('100644','100755') or not path.startswith(ROOT) or '..' in Path(path).parts or '\\' in path:raise ValueError('Unsafe tree entry: '+path)
        data=subprocess.check_output(['git','-C',str(repo),'cat-file','blob',sha])
        if blob(data)!=sha:raise ValueError('Git object mismatch: '+path)
        files[path[len(ROOT):]]=data
    for n,h in HASHES.items():
        if blob(files[n])!=h:raise ValueError('Baseline blob mismatch: '+n)
    ga=Path(__file__).with_name('GA_Filter.hlsli').read_text(encoding='utf-8')
    # Verify every anchor against the actual pinned source before creating output.
    for n,ops in [('upstream/EchoFlow.cpp',cpp_patches(1)),('upstream/EchoFlow.h',HEADER),('upstream/cs_echo_flow.hlsl',shader_patches(ga))]:apply(files[n].decode('utf-8'),ops)
    out.mkdir(parents=True,exist_ok=False)
    for label,mode in [('Raw',0),('Fixed5',1),('Adaptive',2)]:
        dest=out/label;modified=dict(files)
        if mode:
            modified['prepare.py']=append_prepare(files['prepare.py'],[('EchoFlow.cpp',cpp_patches(mode)),('EchoFlow.h',HEADER)])
            modified['prepare_dropin.py']=append_prepare(files['prepare_dropin.py'],[('dropin/cs_echo_flow.hlsl',shader_patches(ga))])
        for n,data in modified.items():
            path=dest/n;path.parent.mkdir(parents=True,exist_ok=True);path.write_bytes(data)
        for n,h in HASHES.items():
            if n.startswith('upstream/') and blob((dest/n).read_bytes())!=h:raise ValueError('Upstream mutation')
    (out/'EGM02_stage.json').write_text(json.dumps({'baseline':BASE,'variants':['Raw','Fixed5','Adaptive'],'upstream_preserved':True,'source_blob_hashes':HASHES},indent=2)+'\n',encoding='utf-8')
    print('Staged:',out)
if __name__=='__main__':main()
