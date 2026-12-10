"""Check actual packaged source and binary hashes against the same-build evidence."""
import argparse
import json
from pathlib import Path
from validate_rebuilt_inputs import check

p = argparse.ArgumentParser()
p.add_argument('--svp', type=Path, required=True)
p.add_argument('--source', type=Path, default=None)
a = p.parse_args()
source = a.source if a.source is not None else a.svp/'CorrespondingSource'
record = json.loads((source/'correspondence.json').read_text(encoding='utf-8'))
actual = {f.relative_to(source).as_posix() for f in source.rglob('*') if f.is_file() and f != source/'correspondence.json'}
if actual != set(record['files']):
    raise RuntimeError('Source inventory mismatch')
for rel, sha in record['files'].items():
    check(source/rel, sha)
runtime = a.svp/'Runtime'
manifest = json.loads((runtime/'runtime.json').read_text(encoding='utf-8'))
if {k: v for k, v in manifest['inputs'].items() if k.endswith('.whl')} != record['wheels']:
    raise RuntimeError('Runtime wheel provenance mismatch')
for rel, sha in record['wheel_files'].items():
    check(runtime/'Lib/site-packages'/rel, sha)
plugins = list(runtime.glob('Lib/site-packages/vapoursynth/plugins/*bestsource*.dll'))
if len(plugins) != 1:
    raise RuntimeError('Expected one BestSource DLL')
check(plugins[0], record['bestsource_dll'])
print('PASS packaged source inventory and reconstructed Runtime correspondence')
