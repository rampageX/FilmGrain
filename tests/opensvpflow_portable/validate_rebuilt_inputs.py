"""Fail closed when locally reconstructed wheels and their source records disagree."""
import argparse
import hashlib
import json
import re
import shutil
from pathlib import Path
import zipfile


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def check(path, expected):
    if digest(path) != expected:
        raise RuntimeError('SHA256 mismatch: ' + str(path))


def checksum_line(line, allow_dist=False):
    # GNU sha256sum uses a space for text and '*' for binary mode (MSYS2).
    match = re.fullmatch(r'([0-9a-f]{64}) [ *]((?:dist/)?[A-Za-z0-9_.+-]+)', line.strip())
    if not match:
        raise RuntimeError('Invalid checksum record: '+line)
    sha, name = match.groups()
    if allow_dist and name.startswith('dist/'):
        name = name[5:]
    if '/' in name or name in ('.', '..'):
        raise RuntimeError('Invalid checksum filename: '+name)
    return sha, name


def verify(wheels, vs, bs, msys, output=None):
    v = json.loads((vs / 'rebuilt-wheel.json').read_text(encoding='utf-8'))
    check(wheels / v['wheel'], v['sha256'])
    for name, sha in v['sources'].items():
        check(vs / 'sources' / name, sha)
    bs_hash, bs_name = checksum_line((bs / 'wheel.sha256').read_text(), allow_dist=True)
    check(wheels / bs_name, bs_hash)
    plugin_hash, _ = checksum_line((bs / 'plugin.sha256').read_text())
    with zipfile.ZipFile(wheels / bs_name) as z:
        plugins = [n for n in z.namelist() if n.lower().endswith('.dll') and 'bestsource' in n.lower()]
        if len(plugins) != 1 or hashlib.sha256(z.read(plugins[0])).hexdigest() != plugin_hash:
            raise RuntimeError('BestSource DLL differs from recorded build')
    for line in (bs / 'sources' / 'SHA256SUMS.txt').read_text().splitlines():
        sha, name = checksum_line(line)
        check(bs / 'sources' / name, sha)
    rows = json.loads((bs / 'linked-archives.json').read_text(encoding='utf-8'))
    if not rows or any('classification' in r for r in rows):
        raise RuntimeError('Unresolved static linker inputs')
    linked = {(r['package']['base'], r['package']['version']) for r in rows if 'package' in r}
    inventory = json.loads((msys / 'msys-source-inventory.json').read_text(encoding='utf-8'))
    if linked != {(r['base'], r['version']) for r in inventory}:
        raise RuntimeError('MSYS2 sources do not match actual linked package versions')
    for r in inventory:
        check(msys / r['source'], r['sha256'])
        check(msys / (r['source'] + '.sig'), r['signature_sha256'])
    if set(p.name for p in wheels.glob('*.whl')) != {v['wheel'], bs_name}:
        raise RuntimeError('Unexpected wheel input')
    wheel_files = {}
    for name in (v['wheel'], bs_name):
        with zipfile.ZipFile(wheels/name) as z:
            for item in z.infolist():
                if item.is_dir() or not item.filename.lower().endswith(('.dll', '.exe', '.pyd')):
                    continue
                parts = item.filename.split('/')
                if parts[0].endswith('.data'):
                    if parts[1] == 'scripts':
                        continue
                    if parts[1] not in ('purelib', 'platlib'):
                        raise RuntimeError('Unsupported wheel scheme')
                    parts = parts[2:]
                rel = '/'.join(parts)
                if rel in wheel_files:
                    raise RuntimeError('Overlapping native wheel file: '+rel)
                with z.open(item) as stream:
                    wheel_files[rel] = hashlib.file_digest(stream, 'sha256').hexdigest()
    if output is not None:
        output.mkdir(parents=True, exist_ok=False)
        shutil.copytree(vs, output / 'VapourSynth-R82')
        shutil.copytree(bs, output / 'BestSource-R21')
        shutil.copytree(msys, output / 'MSYS2-signed-sources')
        records = {'wheels': {v['wheel']: v['sha256'], bs_name: bs_hash}, 'bestsource_dll': plugin_hash, 'wheel_files': wheel_files,
                   'files': {p.relative_to(output).as_posix(): digest(p) for p in sorted(output.rglob('*')) if p.is_file()}}
        (output / 'correspondence.json').write_text(json.dumps(records, indent=2)+'\n', encoding='utf-8')
    print('PASS reconstructed wheel hashes, DLL hash, and corresponding source archive inventory')


if __name__ == '__main__':
    p = argparse.ArgumentParser()
    for name in ('wheels', 'vs', 'bs', 'msys'):
        p.add_argument('--' + name, required=True, type=Path)
    p.add_argument('--output', type=Path)
    a = p.parse_args()
    verify(a.wheels, a.vs, a.bs, a.msys, a.output)
