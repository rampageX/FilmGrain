#!/usr/bin/env python3
# SPDX-License-Identifier: MIT
"""Check runtime inventories and shader isolation; does not assert GPU validation."""
import argparse, json, re
from pathlib import Path
from Run_EGM02_AB import check_runtime, MODES
from Stage_EGM02 import BASE

def verify(root):
    manifests = {}
    for mode in MODES:
        d = root / mode
        hashes = check_runtime(d)
        files = {p.relative_to(d).as_posix() for p in d.rglob('*') if p.is_file()}
        if files != set(hashes) | {'SHA256.txt'}:
            raise ValueError(f'{mode}: runtime inventory mismatch')
        for name, digest in hashes.items():
            if not re.fullmatch(r'[0-9a-f]{64}', digest):
                raise ValueError(f'{mode}: invalid SHA256 {name}')
            data = (d / name).read_bytes()
            if name.endswith('.cso') and (len(data) < 32 or data[:4] != b'DXBC'):
                raise ValueError(f'{mode}: invalid DXBC {name}')
            if name.endswith('.exe') and data[:2] != b'MZ':
                raise ValueError(f'{mode}: invalid EXE {name}')
        manifests[mode] = hashes
    raw = manifests['Raw']
    for mode in MODES[1:]:
        other = manifests[mode]
        for name in raw:
            if name == 'dropin/1.cso':
                if raw[name] == other[name]:
                    raise ValueError(f'{mode}: GA shader is identical to Raw')
            elif name.endswith('.cso') or name in ('UPSTREAM.txt', 'EchoStorm-LICENSE.txt'):
                if raw[name] != other[name]:
                    raise ValueError(f'{mode}: unrelated file differs: {name}')
    if manifests['Fixed5']['dropin/1.cso'] != manifests['Adaptive']['dropin/1.cso']:
        raise ValueError('Experimental shader bytecode differs between Fixed5 and Adaptive')
    if len({m['EchoDropIn.exe'] for m in manifests.values()}) != 3:
        raise ValueError('Expected separate mode-specific DropIn binaries')
    return {'baseline': BASE, 'shader_isolation': 'PASS', 'manifest_integrity': 'PASS',
            'gpu': 'NOT_RUN', 'visual': 'NOT_RUN', 'modes': manifests}

def main():
    p = argparse.ArgumentParser(); p.add_argument('--runtimes', type=Path, required=True); p.add_argument('--out', type=Path, required=True); a = p.parse_args()
    proof = verify(a.runtimes.resolve()); a.out.parent.mkdir(parents=True, exist_ok=True)
    with a.out.open('x', encoding='utf-8') as f: json.dump(proof, f, indent=2); f.write('\n')
    print('Build inventory / shader isolation PASS. GPU NOT_RUN.')
if __name__ == '__main__': main()
