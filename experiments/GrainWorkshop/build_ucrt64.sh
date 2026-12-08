#!/usr/bin/env bash
set -euo pipefail

usage() {
    printf 'Usage: bash %s [SVT-AV1-Essential source directory]\n' "${0##*/}"
    printf '%s\n' 'Run in MSYS2 UCRT64. With no argument, use the verified source archive.' \
        'Outputs go to experiments/GrainWorkshop/runtime and are refreshed on each successful build.'
}

if [[ ${1:-} == --help ]]; then usage; exit 0; fi
if (( $# > 1 )); then usage >&2; exit 2; fi
if [[ ${MSYSTEM:-} != UCRT64 ]]; then
    printf '%s\n' 'Run this script in MSYS2 UCRT64.' >&2
    exit 1
fi

toolchain=/ucrt64/bin
for tool in gcc g++ cmake ninja nasm objdump; do
    if [[ ! -x "$toolchain/$tool.exe" ]]; then
        printf 'Missing %s.exe. Install the UCRT64 toolchain packages:\n' "$tool" >&2
        printf '%s\n' 'pacman -S --needed mingw-w64-ucrt-x86_64-{gcc,cmake,ninja,nasm,binutils}' >&2
        exit 1
    fi
done

script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)
if [[ ${script_dir##*/} == _GrainWorkshop ]]; then
    fgs_root=$(dirname -- "$script_dir")
    project_dir="$fgs_root/experiments/GrainWorkshop"
else
    project_dir="$script_dir"
    fgs_root=$(cd -- "$project_dir/../.." && pwd -P)
fi

work=$(mktemp -d)
output="$project_dir/runtime"
staging=
cleanup() {
    if [[ -n "$staging" ]]; then
        if [[ -d "$staging/previous" && ! -e "$output" ]]; then
            if ! mv -T -- "$staging/previous" "$output"; then
                printf 'Previous runtime retained at %s\n' "$staging/previous" >&2
                rm -rf -- "$work"
                return 1
            fi
        fi
        rm -rf -- "$staging"
    fi
    rm -rf -- "$work"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

if (( $# == 1 )); then
    source_dir=$(cd -- "$1" && pwd -P)
else
    archive_name=SVT-AV1-Essential-2a341eb3-source.tar.gz
    archive="$script_dir/$archive_name"
    if [[ ! -f "$archive" ]]; then archive="$fgs_root/_GrainWorkshop/$archive_name"; fi
    if [[ ! -f "$archive" ]]; then archive="$fgs_root/$archive_name"; fi
    if [[ ! -f "$archive" ]]; then
        printf 'Missing %s. Use the Stable package or pass the source directory.\n' "$archive_name" >&2
        exit 1
    fi
    printf '%s  %s\n' 'de9a303f0ad7c95c9238a98fd4603ec1bfe3f0a4d028c73c7f57270d59f5956f' "$archive" | sha256sum --check
    source_dir="$work/source"
    mkdir -- "$source_dir"
    tar -xzf "$archive" --strip-components=1 -C "$source_dir"
fi
if [[ ! -f "$source_dir/CMakeLists.txt" ]]; then
    printf 'No CMakeLists.txt in %s\n' "$source_dir" >&2
    exit 1
fi

export PATH="$toolchain:$PATH"
export MSYS2_ARG_CONV_EXCL='*'
source_win=$(cygpath -am "$source_dir")
build_win=$(cygpath -am "$work/build")
bin_win=$(cygpath -am "$work/build/bin")
toolchain_win=$(cygpath -am "$toolchain")

"$toolchain/cmake.exe" -S "$source_win" -B "$build_win" -G Ninja \
    "-DCMAKE_C_COMPILER=$toolchain_win/gcc.exe" "-DCMAKE_CXX_COMPILER=$toolchain_win/g++.exe" \
    "-DCMAKE_MAKE_PROGRAM=$toolchain_win/ninja.exe" "-DCMAKE_ASM_NASM_COMPILER=$toolchain_win/nasm.exe" \
    "-DCMAKE_OUTPUT_DIRECTORY=$bin_win" -DCMAKE_BUILD_TYPE=Release \
    -DBUILD_SHARED_LIBS=OFF -DBUILD_APPS=OFF -DBUILD_TOOLS=ON -DBUILD_TESTING=OFF \
    -DUSE_FFMS2=OFF -DUSE_WEBM_IO=OFF -DNATIVE=OFF -DCOMPILE_C_ONLY=OFF -DSVT_AV1_LTO=OFF \
    '-DCMAKE_EXE_LINKER_FLAGS=-static -Wl,-t'
"$toolchain/cmake.exe" --build "$build_win" --target SvtFgEssential SvtScdEssential

names=(SvtFgEssential.exe SvtScdEssential.exe)
for name in "${names[@]}"; do
    file="$work/build/bin/$name"
    test -s "$file"
    "$toolchain/objdump.exe" -p "$(cygpath -am "$file")" > "$work/$name.imports"
    if grep -Ei 'DLL Name:.*(ffms|avcodec|avformat|avutil|swscale|swresample|libgcc|libstdc|libwinpthread|msys-)' "$work/$name.imports"; then
        printf 'Unexpected runtime DLL import in %s\n' "$name" >&2
        exit 1
    fi
    "$file" --version
done

mkdir -p -- "$project_dir"
lock="$project_dir/.runtime-build"
if ! mkdir -- "$lock"; then
    printf 'Another runtime update owns %s\n' "$lock" >&2
    exit 1
fi
staging="$lock"
next="$staging/next"
mkdir -- "$next"
for name in "${names[@]}"; do cp -- "$work/build/bin/$name" "$next/"; done
(cd -- "$next" && sha256sum -- "${names[@]}" > SHA256SUMS.txt && sha256sum --check SHA256SUMS.txt)

if [[ -e "$output" || -L "$output" ]]; then
    if [[ -L "$output" || ! -d "$output" ]]; then
        printf 'Expected an analyzer runtime directory at %s\n' "$output" >&2
        exit 1
    fi
    shopt -s nullglob dotglob
    for entry in "$output"/*; do
        case "${entry##*/}" in
            SvtFgEssential.exe|SvtScdEssential.exe|SHA256SUMS.txt)
                if [[ -f "$entry" && ! -L "$entry" ]]; then continue; fi
                ;;
        esac
        printf 'Unexpected entry in analyzer runtime directory: %s\n' "$entry" >&2
        exit 1
    done
    mv -T -- "$output" "$staging/previous"
fi
mv -T -- "$next" "$output"
printf '\nAnalyzer runtime: %s\n' "$(cygpath -am "$output")"
