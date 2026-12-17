# SPDX-License-Identifier: MIT
# Keep upstream snapshots unchanged; compile only the isolated adapter.
from pathlib import Path
root = Path(__file__).resolve().parent
for name in ('EchoFlow', 'EchoSynth11'):
    s = (root/'upstream'/f'{name}.cpp').read_text(encoding='utf-8')
    old = '#include "../../resource.h"\n#include "../../Helper.h"'
    assert s.count(old) == 1
    s = s.replace(old, '#include "ShaderLoader.h"')
    if name == 'EchoFlow':
        old = 'if (FAILED(pContext->Map(m_pConstants, 0, D3D11_MAP_WRITE_DISCARD, 0, &mapped))) {\n\t\treturn;\n\t}'
        assert s.count(old) == 1
        s = s.replace(old, old.replace('return;', 'throw std::runtime_error("EchoFlow Map failed");'))
    (root/f'{name}.cpp').write_text(s, encoding='utf-8')
    h = (root/'upstream'/f'{name}.h').read_bytes()
    assert h.count(b'#include <atlbase.h>') == 1
    (root/f'{name}.h').write_bytes(h.replace(b'#include <atlbase.h>', b'#include "EchoComPtr.h"'))

# EGM06: generated production overlays; upstream snapshots remain unchanged.
def _motion_patch(path, changes):
    p = root / path
    s = p.read_text(encoding='utf-8')
    for old, new in changes:
        if s.count(old) != 1:
            raise RuntimeError('EchoFG motion anchor mismatch: ' + repr(old))
        s = s.replace(old, new, 1)
    p.write_bytes(s.encode('utf-8'))
_motion_patch("EchoFlow.cpp", [["\tm_filtered.Release();","\tm_gaRaw.Release();\n\tm_filtered.Release();"],["\tif (SUCCEEDED(hr)) hr = m_filtered.Create","\tif (SUCCEEDED(hr) && m_grainAware) hr = m_gaRaw.Create(pDevice, aw, ah, DXGI_FORMAT_R16_FLOAT);\n\tif (SUCCEEDED(hr)) hr = m_filtered.Create"],["\t\tRun(pContext, Luma, { pFrame }, { m_luma[cur][0].pUav }, &c, sizeof(c), Groups(m_lw[0], 8), Groups(m_lh[0], 8));","\t\tif (m_grainAware) {\n\t\t\tRun(pContext, Luma, { pFrame }, { m_gaRaw.pUav }, &c, sizeof(c), Groups(m_lw[0], 8), Groups(m_lh[0], 8));\n\t\t\tFlowConstants ga = { m_lw[0], m_lh[0], m_lw[0], m_lh[0] };\n\t\t\tga.flags = 1u;\n\t\t\tRun(pContext, Down, { m_gaRaw.pSrv }, { m_luma[cur][0].pUav }, &ga, sizeof(ga), Groups(m_lw[0], 8), Groups(m_lh[0], 8));\n\t\t} else {\n\t\t\tRun(pContext, Luma, { pFrame }, { m_luma[cur][0].pUav }, &c, sizeof(c), Groups(m_lw[0], 8), Groups(m_lh[0], 8));\n\t\t}"]])
_motion_patch("EchoFlow.h", [["\tvoid Forget() { m_bPrevious = false; }","\tvoid Forget() { m_bPrevious = false; }\n\tvoid SetGrainAware(bool enabled) { if (m_grainAware != enabled) { ReleaseTextures(); m_grainAware = enabled; } }"],["\tTex m_filtered;","\tTex m_gaRaw;\n\tbool m_grainAware = false;\n\tTex m_filtered;"]])
_motion_patch("EchoSynth11.cpp", [["const float soften, const float grain)","const float soften, const float grain, ID3D11ShaderResourceView* pReverse)"],["{ pBefore, pNow, pMotion, nullptr }","{ pBefore, pNow, pMotion, pReverse }"],["\tbOk = bOk && pass(Clear, 0, 0, 0.0f);","\tif (!pReverse) bOk = bOk && pass(Clear, 0, 0, 0.0f);"],["\tbOk = bOk && pass(Splat, 1, 0, 1.0f);\n\tbOk = bOk && pass(Splat, 1, 1, 1.0f);","\tif (!pReverse) {\n\t\tbOk = bOk && pass(Splat, 1, 0, 1.0f);\n\t\tbOk = bOk && pass(Splat, 1, 1, 1.0f);\n\t}"],["pass(ErrA, 0, 0, 0.0f)","pass(ErrA, pReverse ? 1u : 0u, 0, 0.0f)"],["pass(Splat, 2, 0, now)","pass(Splat, pReverse ? 3u : 2u, 0, now)"],["pass(Splat, 2, 1, now)","pass(Splat, pReverse ? 3u : 2u, 1, now)"]])
_motion_patch("EchoSynth11.h", [["float whiteNits, float soften, float grain);","float whiteNits, float soften, float grain, ID3D11ShaderResourceView* pReverse = nullptr);"]])
