"""Copy upstream license texts and exact linked MSYS2 package license files."""
import argparse
import json
from pathlib import Path, PurePosixPath
import re
import shutil
import tarfile

LICENSE = re.compile(r'^(license|licence|copying|copyright|notice|patents)(?:[._-]|$)', re.I)


def from_archives(report):
    target = report/'licenses'/'fixed-source'
    for archive in sorted((report/'sources').glob('*.tar.gz')):
        count = 0
        with tarfile.open(archive, 'r|gz') as tar:
            for member in tar:
                parts = PurePosixPath(member.name).parts
                embedded = parts[0] == 'nv-codec-headers' and parts[-1].endswith('.h')
                if not member.isfile() or not (LICENSE.match(parts[-1]) or embedded):
                    continue
                if len(parts) < 2 or '/' in parts[0] or any(x in ('..', '.') or '\\' in x or ':' in x for x in parts):
                    raise RuntimeError('Unsafe license archive path: '+member.name)
                if member.size > 5*1024*1024:
                    raise RuntimeError('Unexpectedly large license file: '+member.name)
                out = target.joinpath(*parts)
                out.parent.mkdir(parents=True, exist_ok=True)
                with tar.extractfile(member) as src, out.open('xb') as dst:
                    shutil.copyfileobj(src, dst)
                count += 1
        if not count:
            raise RuntimeError('No recognizable license in source archive: '+archive.name)
        print('LICENSE', archive.name, count)


def fields(path):
    data = {}
    for block in path.read_text(encoding='utf-8').split('\n\n'):
        parts = block.strip().splitlines()
        if len(parts) >= 2:
            data[parts[0]] = parts[1:]
    return data


def from_msys(report, msys):
    rows = json.loads((report/'linked-archives.json').read_text(encoding='utf-8'))
    packages = {(r['package']['name'], r['package']['version']) for r in rows if 'package' in r}
    for database in (msys/'var/lib/pacman/local').iterdir():
        if not (database/'desc').is_file() or not (database/'files').is_file():
            continue
        meta = fields(database/'desc')
        key = (meta.get('%NAME%', [''])[0], meta.get('%VERSION%', [''])[0])
        if key not in packages:
            continue
        files = fields(database/'files').get('%FILES%', [])
        licenses = [f for f in files if f.startswith('clang64/share/licenses/') and not f.endswith('/')]
        if not licenses:
            raise RuntimeError('No installed license files in linked package: '+str(key))
        dest = report/'licenses'/'msys2'/key[0]
        for rel in licenses:
            src = msys/rel
            if not src.is_file():
                raise RuntimeError('Missing installed license: '+rel)
            out = dest.joinpath(*PurePosixPath(rel).parts[3:])
            out.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(src, out)
        (dest/'package-license.txt').write_text('\n'.join(meta.get('%LICENSE%', []))+'\n', encoding='utf-8')
        packages.remove(key)
        print('LICENSE', key, len(licenses))
    if packages:
        raise RuntimeError('Missing actual linked package database: '+str(packages))


if __name__ == '__main__':
    p = argparse.ArgumentParser()
    p.add_argument('--report', type=Path, required=True)
    p.add_argument('--msys-root', type=Path)
    a = p.parse_args()
    from_archives(a.report)
    if a.msys_root:
        from_msys(a.report, a.msys_root)
    print('PASS corresponding license files')
