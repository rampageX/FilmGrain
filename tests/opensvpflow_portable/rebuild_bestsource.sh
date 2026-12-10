#!/usr/bin/env bash
# Windows CLANG64 source-build experiment. No public binary artifact.
set -Eeuo pipefail
trap 'echo "BestSource build failed at line $LINENO: $BASH_COMMAND" >&2' ERR
[[ "$MSYSTEM" == CLANG64 ]]
here="$(cd "$(dirname "$0")" && pwd)"
work="$(mktemp -d /tmp/fgs-bs21-XXXXXX)"
trap 'rm -rf "$work"' EXIT
report="$1"
mkdir -p "$report"
report="$(cd "$report" && pwd)"
mkdir -p "$report/sources"
cd "$work"
# Record every installed package and tool version. This first experiment
# discovers the exact binary package set; it is not a frozen release build.
pacman -Q > "$report/msys2-packages.txt"
clang --version > "$report/clang-version.txt"
uv --version > "$report/uv-version.txt"
while read -r name url sha; do
    [[ -n "$name" && "$name" != \#* ]] || continue
    sha="${sha%$'\r'}"
    [[ "$sha" =~ ^[0-9a-f]{40}$ ]] || { echo "Invalid source lock entry: $name ($sha)" >&2; exit 1; }
    echo "Fetching fixed source: $name $sha"
    git init -q "$name"
    git -C "$name" remote add origin "$url"
    if [[ "$name" == davs2 ]]; then
        # Upstream version.sh reads the origin/master revision count.
        # Use full ancestry of the pinned commit, never today's master.
        git -C "$name" fetch origin "$sha"
        git -C "$name" update-ref refs/remotes/origin/master "$sha"
    else
        git -C "$name" fetch --depth=1 origin "$sha"
    fi
    git -C "$name" checkout --detach FETCH_HEAD
    [[ "$(git -C "$name" rev-parse HEAD)" == "$sha" ]]
    git -C "$name" archive --format=tar.gz --prefix="$name/" -o "$report/sources/$name-$sha.tar.gz" HEAD
done < "$here/bestsource_sources.lock"
cp "$here/bestsource_sources.lock" "$report/"
cp "$here/rebuild_bestsource.sh" "$report/"
# Follow the original R21 CLANG64 job's flags; no decoder is intentionally removed.
jobs=4
(
    cd davs2/build/linux
    CC=clang++ ./configure --prefix=/clang64 --disable-cli --enable-pic
    make -j"$jobs" install
    cp davs2.pc davs2_config.h "$report/"
)
# Do not inherit Python setup's pkg-config search path.
unset PKG_CONFIG_PATH PKG_CONFIG_LIBDIR
export PKG_CONFIG_PATH=/clang64/lib/pkgconfig:/clang64/share/pkgconfig
pkg-config --modversion davs2
pkg-config --static --cflags --libs davs2
pkg-config --atleast-version=1.6.0 davs2
make -C nv-codec-headers install PREFIX=/clang64
cmake -S uavs3d -B uavs3d/build -DCMAKE_POLICY_VERSION_MINIMUM=3.10 -DCOMPILE_10BIT=1 --install-prefix /clang64 -G Ninja
ninja -C uavs3d/build install
cmake -S xevd -B xevd/build -DCMAKE_POLICY_VERSION_MINIMUM=3.10 -DCOMPILE_10BIT=1 --install-prefix /clang64 -G Ninja
ninja -C xevd/build install
mv /clang64/lib/xevd/libxevd.a /clang64/lib
(
    cd FFmpeg
    ./configure --prefix=/clang64 --enable-gpl --enable-version3 --disable-programs --disable-doc --disable-avdevice --disable-swresample --disable-swscale --disable-avfilter --disable-encoders --disable-muxers --enable-lcms2 --enable-libdav1d --enable-libdavs2 --enable-libjxl --enable-libopus --enable-libuavs3d --enable-libxevd --enable-libxml2 --disable-nvenc --cc=clang --cxx=clang++ --pkg-config-flags=--static --enable-pic --disable-debug || { cp ffbuild/config.log "$report/ffmpeg-config-failed.log"; tail -n 80 ffbuild/config.log >&2; exit 1; }
    cp ffbuild/config.mak config.h config_components.h "$report/"
    make -j"$jobs" install
)
(
    cd bestsource
    # R21 uses std::vector on Windows without including its standard header.
    # Newer libc++ no longer provides the accidental transitive include.
    grep -Fxq '#include <cassert>' src/bsshared.cpp
    sed -i '/^#include <cassert>$/a #include <vector>' src/bsshared.cpp
    git diff -- src/bsshared.cpp > "$report/bestsource-r21-vector-header.patch"
    test -s "$report/bestsource-r21-vector-header.patch"
    # Use the already captured libp2p tree plus the unchanged upstream
    # Meson overlay. No implicit HEAD fetch during compilation.
    mkdir -p subprojects/libp2p
    git -C "$work/libp2p" archive HEAD | tar -xf - -C subprojects/libp2p
    cp -a subprojects/packagefiles/libp2p/. subprojects/libp2p/
    # Use the fixed VS version as build header provider; this official wheel
    # is a build input only and is not part of the source-build artifact.
    # Meson rejects absolute include directories within its own source tree.
    # Keep the build interpreter and installed VS headers beside, not inside,
    # the BestSource checkout. The explicit Windows path avoids MSYS conversion.
    venv="$work/bestsource-build-venv"
    uv venv --python "$FGS_BUILD_PYTHON" "$venv"
    build_python="$(cygpath -w "$venv/Scripts/python.exe")"
    uv pip install --python "$build_python" 'vapoursynth==82' 'meson==1.12.1' 'meson-python==0.22.1'
    "$build_python" -c 'import vapoursynth as vs; print("VapourSynth build headers:", vs.get_include())'
    uv pip freeze --python "$build_python" > "$report/python-build-packages.txt"
    map="$(cygpath -m "$report/bestsource-link.map")"
    repro="$(cygpath -m "$work/bestsource-link-inputs.tar")"
    uv build --wheel --no-build-isolation --python "$build_python" \
        -Csetup-args="-Dprefer_static=true" -Csetup-args="-Db_lto=true" \
        -Csetup-args="-Dcpp_link_args=['-static','-Wl,-Map,$map','-Wl,--reproduce=$repro','-Wl,--verbose']" -Csetup-args="-Denable_avisynth=false" 2>&1 | tee "$report/bestsource-build.log"
    test -s "$report/bestsource-link.map"
    test -s "$work/bestsource-link-inputs.tar"
    wheel="$(find dist -maxdepth 1 -name '*.whl' -print -quit)"
    test -n "$wheel"
    sha256sum "$wheel" | sed 's@  dist/@  @' > "$report/wheel.sha256"
    # Keep binary only within this job for the native runtime smoke test.
    mkdir -p "$work/wheel"
    unzip -q "$wheel" -d "$work/wheel"
    dll="$(find "$work/wheel" -name '*bestsource*.dll' -print -quit)"
    test -n "$dll"
    sha256sum "$dll" | awk '{print $1 "  libbestsource.dll"}' > "$report/plugin.sha256"
    # Prepare the same pinned upstream runtime (private Python + R82).
    # Use the workflow's native Windows build Python, not MSYS Python.
    "$FGS_BUILD_PYTHON" "$(cygpath -w "$here/../../_OpenSVPFlow/build_portable_runtime.py")" --output "$(cygpath -w "$work/Runtime")"
    plugin_dir="$work/Runtime/Lib/site-packages/vapoursynth/plugins"
    original="$(find "$plugin_dir" -maxdepth 1 -iname '*bestsource*.dll' -print -quit)"
    test -n "$original"
    rm "$original"
    cp "$dll" "$plugin_dir/$(basename "$original")"
    # Exercise an actual relocated source build with the original test harness,
    # regenerate its manifest to reflect the changed DLL. No binary published.
    "$FGS_BUILD_PYTHON" "$(cygpath -w "$here/verify_rebuilt_bestsource.py")" --runtime "$(cygpath -w "$work/Runtime")" --report "$(cygpath -w "$report/rebuild-smoke.json")"
)
# LLD COFF maps lose archive provenance; its reproduction archive preserves
# actual linker inputs. Only names/metadata are exported, never the binary tar.
# Include every archive input conservatively, even if no member was extracted.
"$FGS_BUILD_PYTHON" "$(cygpath -w "$here/collect_bestsource_packages.py")" --map "$(cygpath -w "$report/bestsource-link.map")" --repro "$(cygpath -w "$work/bestsource-link-inputs.tar")" --report "$(cygpath -w "$report")" --msys-root "$(cygpath -w /)"
(cd "$report/sources" && sha256sum *.tar.gz > SHA256SUMS.txt)
# Optional local staging for the subsequent combined Runtime verification. No
# CI upload or public distribution is authorized by this switch.
if [[ -n "${FGS_BESTSOURCE_WHEEL_OUTPUT:-}" ]]; then
    mkdir -p "$FGS_BESTSOURCE_WHEEL_OUTPUT"
    wheel="$(find "$work/bestsource/dist" -maxdepth 1 -name '*.whl' -print -quit)"
    [[ -n "$wheel" ]]
    target="$FGS_BESTSOURCE_WHEEL_OUTPUT/$(basename "$wheel")"
    [[ ! -e "$target" ]]
    cp "$wheel" "$target"
    [[ "$(sha256sum "$target" | cut -d ' ' -f1)" == "$(cut -d ' ' -f1 "$report/wheel.sha256")" ]]
fi
echo "PASS same-version BestSource source-build experiment; distribution approval remains blocked"
