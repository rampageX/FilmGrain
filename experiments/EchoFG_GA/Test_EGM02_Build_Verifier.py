#!/usr/bin/env python3
# SPDX-License-Identifier: MIT
# Synthetic files test the verifier, not Windows binaries or shader execution.
import hashlib, tempfile, unittest
from pathlib import Path
from Verify_EGM02_Builds import verify
from Run_EGM02_AB import MODES

def manifest(d):
    lines=[]
    for p in sorted(d.rglob('*')):
        if p.is_file() and p.name!='SHA256.txt':
            lines.append(hashlib.sha256(p.read_bytes()).hexdigest()+'  '+p.relative_to(d).as_posix().replace('/',chr(92)))
    (d/'SHA256.txt').write_text('\n'.join(lines)+'\n',encoding='ascii')

class TestVerifier(unittest.TestCase):
    def setUp(self):
        self.temp=tempfile.TemporaryDirectory(); self.addCleanup(self.temp.cleanup); self.root=Path(self.temp.name)
        for m in MODES:
            d=self.root/m; (d/'dropin').mkdir(parents=True)
            for name in ['EchoProducer.exe','EchoDropIn.exe']:
                (d/name).write_bytes(b'MZ'+m.encode())
            for name in ['UPSTREAM.txt','EchoStorm-LICENSE.txt']:
                (d/name).write_bytes(b'fixture')
            for name in [str(i) for i in range(23)]+['ToRgb','ToYuv']:
                (d/'dropin'/f'{name}.cso').write_bytes(b'DXBC'+bytes(40)+name.encode()+(b'GA' if name=='1' and m!='Raw' else b''))
            manifest(d)
    def change(self,m,name,data,rehash=True):
        d=self.root/m; (d/name).write_bytes(data)
        if rehash:manifest(d)
    def test_valid(self):self.assertEqual(verify(self.root)['gpu'],'NOT_RUN')
    def test_unrelated_shader(self):
        self.change('Adaptive','dropin/2.cso',b'DXBC'+bytes(40)+b'changed')
        with self.assertRaisesRegex(ValueError,'unrelated file differs'):verify(self.root)
    def test_wrong_ga(self):
        self.change('Adaptive','dropin/1.cso',(self.root/'Raw/dropin/1.cso').read_bytes())
        with self.assertRaisesRegex(ValueError,'identical to Raw'):verify(self.root)
    def test_mode_shader_diverges(self):
        self.change('Adaptive','dropin/1.cso',b'DXBC'+bytes(40)+b'other')
        with self.assertRaisesRegex(ValueError,'bytecode differs'):verify(self.root)
    def test_manifest_mismatch(self):
        self.change('Raw','EchoDropIn.exe',b'MZcorrupt',False)
        with self.assertRaisesRegex(ValueError,'hash mismatch'):verify(self.root)
    def test_bad_header(self):
        self.change('Raw','dropin/2.cso',b'broken')
        with self.assertRaisesRegex(ValueError,'invalid DXBC'):verify(self.root)
    def test_extra_file(self):
        (self.root/'Raw/extra.dll').write_bytes(b'extra')
        with self.assertRaisesRegex(ValueError,'inventory mismatch'):verify(self.root)
    def test_identical_exe(self):
        self.change('Adaptive','EchoDropIn.exe',(self.root/'Raw/EchoDropIn.exe').read_bytes())
        with self.assertRaisesRegex(ValueError,'separate mode-specific'):verify(self.root)
if __name__=='__main__':unittest.main(verbosity=2)
