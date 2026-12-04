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
