#!/usr/bin/env bash
set -euo pipefail

# Run in the MSYS2 UCRT64 shell. No Visual Studio or ATL installation is needed.
if [[ "${MSYSTEM:-}" != UCRT64 ]]; then
    echo 'Open the MSYS2 UCRT64 shell first.' >&2
    exit 2
fi
if (( $# > 1 )); then
    echo 'Usage: build_ucrt64.sh [new destination directory]' >&2
    exit 2
fi
src=$(cd -- "$(dirname -- "$0")" && pwd -P)
dest=$(realpath -m -- "${1:-$src/../../_EchoFG}")
if [[ -e "$dest" || -L "$dest" ]]; then
    echo "Destination already exists: $dest" >&2
    exit 2
fi
for tool in g++ python.exe objdump; do
    command -v "$tool" >/dev/null || { echo "Missing UCRT64 tool: $tool" >&2; exit 2; }
done
[[ $(g++ -dumpmachine) == x86_64-w64-mingw32 ]] || { echo 'Expected x64 MinGW GCC.' >&2; exit 2; }
mkdir -p -- "$(dirname -- "$dest")"
work=$(mktemp -d -- "$(dirname -- "$dest")/.EchoFG-build.XXXXXXXX")
trap 'rm -rf -- "$work"' EXIT
mkdir -p "$work/src" "$work/runtime/dropin"
cp -- "$src"/{stdafx.h,EchoComPtr.h,Test_ComPtr.cpp,CompileDropIn.cpp,ShaderLoader.cpp,ShaderLoader.h,EchoDropIn.cpp,EchoProducer.cpp,DropInContract.h,prepare.py,prepare_dropin.py,UPSTREAM.txt} "$work/src/"
cp -R -- "$src/upstream" "$src/dropin" "$work/src/"
cd -- "$work/src"
python.exe prepare.py
python.exe prepare_dropin.py
common=(-std=c++20 -O2 -Wall -Wextra -D_WIN32_WINNT=0x0A00 -DUNICODE -D_UNICODE -static -static-libgcc -static-libstdc++)
g++ "${common[@]}" Test_ComPtr.cpp -o Test_ComPtr.exe
./Test_ComPtr.exe
g++ "${common[@]}" -municode CompileDropIn.cpp ShaderLoader.cpp -o CompileDropIn.exe -ld3dcompiler
./CompileDropIn.exe dropin
g++ "${common[@]}" -municode EchoDropIn.cpp EchoFlow.cpp EchoSynth11.cpp ShaderLoader.cpp -o EchoDropIn.exe -ld3d11 -ldxgi -ld3dcompiler -ldxguid -luuid
./EchoDropIn.exe --compile-only
./EchoDropIn.exe --self-test
g++ "${common[@]}" -municode EchoProducer.cpp -o EchoProducer.exe -lshell32
./EchoProducer.exe --self-test
# Disallow dependency on MSYS2 runtime DLLs in the deployed executables.
for exe in EchoDropIn.exe EchoProducer.exe; do
    imports=$(objdump -p "$exe")
    if grep -Eiq 'DLL Name:.*(msys-2\.0|libgcc|libstdc\+\+|libwinpthread)' <<< "$imports"; then
        echo "Unexpected compiler runtime dependency: $exe" >&2; exit 1
    fi
    cp -- "$exe" ../runtime/
done
cp -- UPSTREAM.txt upstream/EchoStorm-LICENSE.txt ../runtime/
for name in {0..22}.cso ToRgb.cso ToYuv.cso; do
    cp -- "dropin/$name" ../runtime/dropin/
done
# The package is staged first; do not overwrite a previous accepted runtime.
python.exe - "$(cygpath -w "$work/runtime")" "$(cygpath -w "$dest")" <<'PYBUILD'
from pathlib import Path
import hashlib, sys
root, dest = map(Path, sys.argv[1:])
expected = ['EchoProducer.exe','EchoDropIn.exe','UPSTREAM.txt','EchoStorm-LICENSE.txt']
expected += [f'dropin/{i}.cso' for i in range(23)] + ['dropin/ToRgb.cso','dropin/ToYuv.cso']
actual = sorted(p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file())
assert actual == sorted(expected), 'Unexpected runtime inventory'
lines = []
for name in sorted(expected):
    data = (root/name).read_bytes()
    if name.endswith('.cso'):
        assert len(data) >= 32 and data[:4] == b'DXBC', name
    if name.endswith('.exe'):
        assert data[:2] == b'MZ', name
    lines.append(hashlib.sha256(data).hexdigest().upper()+'  '+name.replace('/',chr(92)))
(root/'SHA256.txt').write_text('\n'.join(lines)+'\n', encoding='ascii')
if dest.exists():
    raise FileExistsError(dest)
root.rename(dest)
print('EchoFG runtime verified: two EXEs, 25 shaders, license and manifest.')
PYBUILD
printf 'Built: %s\n' "$dest"
