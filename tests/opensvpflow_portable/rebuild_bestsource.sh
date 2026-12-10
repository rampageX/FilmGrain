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
    sha="${sha%    git init -q "$name"
    git -C "$name" remote add origin "$url"
    git -C "$name" fetch --depth=1 origin "$sha"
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
)
make -C nv-codec-headers install PREFIX=/clang64
cmake -S uavs3d -B uavs3d/build -DCMAKE_POLICY_VERSION_MINIMUM=3.10 -DCOMPILE_10BIT=1 --install-prefix /clang64 -G Ninja
ninja -C uavs3d/build install
cmake -S xevd -B xevd/build -DCMAKE_POLICY_VERSION_MINIMUM=3.10 -DCOMPILE_10BIT=1 --install-prefix /clang64 -G Ninja
ninja -C xevd/build install
mv /clang64/lib/xevd/libxevd.a /clang64/lib
(
    cd FFmpeg
    ./configure --prefix=/clang64 --enable-gpl --enable-version3 --disable-programs --disable-doc --disable-avdevice --disable-swresample --disable-swscale --disable-avfilter --disable-encoders --disable-muxers --enable-lcms2 --enable-libdav1d --enable-libdavs2 --enable-libjxl --enable-libopus --enable-libuavs3d --enable-libxevd --enable-libxml2 --disable-nvenc --cc=clang --cxx=clang++ --pkg-config-flags=--static --enable-pic --disable-debug
    cp ffbuild/config.mak config.h config_components.h "$report/"
    make -j"$jobs" install
)
(
    cd bestsource
    # Use the already captured libp2p tree plus the unchanged upstream
    # Meson overlay. No implicit HEAD fetch during compilation.
    mkdir -p subprojects/libp2p
    git -C "$work/libp2p" archive HEAD | tar -xf - -C subprojects/libp2p
    cp -a subprojects/packagefiles/libp2p/. subprojects/libp2p/
    # Use the fixed VS version as build header provider; this official wheel
    # is a build input only and is not part of the source-build artifact.
    uv venv --python 3.14 .build-venv
    uv pip install --python .build-venv/Scripts/python.exe 'vapoursynth==82' meson-python
    map="$(cygpath -m "$report/bestsource-link.map")"
    uv build --wheel --no-build-isolation --python .build-venv/Scripts/python.exe \
        -Csetup-args="-Dprefer_static=true" -Csetup-args="-Db_lto=true" \
        -Csetup-args="-Dcpp_link_args=['-static','-Wl,-Map,$map']" -Csetup-args="-Denable_avisynth=false"
    test -s "$report/bestsource-link.map"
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
# The map establishes which static archive inputs actually reached the link.
# Resolve package owners and collect exact source-only tarball candidates.
# A subsequent review must verify their content and licensing before publishing.
"$FGS_BUILD_PYTHON" "$(cygpath -w "$here/collect_bestsource_packages.py")" --map "$(cygpath -w "$report/bestsource-link.map")" --report "$(cygpath -w "$report")" --msys-root "$(cygpath -w /)"
(cd "$report/sources" && sha256sum *.tar.gz > SHA256SUMS.txt)
echo "PASS same-version BestSource source-build experiment; distribution approval remains blocked"
\r'}"
    [[ "$sha" =~ ^[0-9a-f]{40}$ ]] || { echo "Invalid source lock entry: $name ($sha)" >&2; exit 1; }
    echo "Fetching fixed source: $name $sha"
    git init -q "$name"
    git -C "$name" remote add origin "$url"
    git -C "$name" fetch --depth=1 origin "$sha"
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
)
make -C nv-codec-headers install PREFIX=/clang64
cmake -S uavs3d -B uavs3d/build -DCMAKE_POLICY_VERSION_MINIMUM=3.10 -DCOMPILE_10BIT=1 --install-prefix /clang64 -G Ninja
ninja -C uavs3d/build install
cmake -S xevd -B xevd/build -DCMAKE_POLICY_VERSION_MINIMUM=3.10 -DCOMPILE_10BIT=1 --install-prefix /clang64 -G Ninja
ninja -C xevd/build install
mv /clang64/lib/xevd/libxevd.a /clang64/lib
(
    cd FFmpeg
    ./configure --prefix=/clang64 --enable-gpl --enable-version3 --disable-programs --disable-doc --disable-avdevice --disable-swresample --disable-swscale --disable-avfilter --disable-encoders --disable-muxers --enable-lcms2 --enable-libdav1d --enable-libdavs2 --enable-libjxl --enable-libopus --enable-libuavs3d --enable-libxevd --enable-libxml2 --disable-nvenc --cc=clang --cxx=clang++ --pkg-config-flags=--static --enable-pic --disable-debug
    cp ffbuild/config.mak config.h config_components.h "$report/"
    make -j"$jobs" install
)
(
    cd bestsource
    # Use the already captured libp2p tree plus the unchanged upstream
    # Meson overlay. No implicit HEAD fetch during compilation.
    mkdir -p subprojects/libp2p
    git -C "$work/libp2p" archive HEAD | tar -xf - -C subprojects/libp2p
    cp -a subprojects/packagefiles/libp2p/. subprojects/libp2p/
    # Use the fixed VS version as build header provider; this official wheel
    # is a build input only and is not part of the source-build artifact.
    uv venv --python 3.14 .build-venv
    uv pip install --python .build-venv/Scripts/python.exe 'vapoursynth==82' meson-python
    map="$(cygpath -m "$report/bestsource-link.map")"
    uv build --wheel --no-build-isolation --python .build-venv/Scripts/python.exe \
        -Csetup-args="-Dprefer_static=true" -Csetup-args="-Db_lto=true" \
        -Csetup-args="-Dcpp_link_args=['-static','-Wl,-Map,$map']" -Csetup-args="-Denable_avisynth=false"
    test -s "$report/bestsource-link.map"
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
# The map establishes which static archive inputs actually reached the link.
# Resolve package owners and collect exact source-only tarball candidates.
# A subsequent review must verify their content and licensing before publishing.
"$FGS_BUILD_PYTHON" "$(cygpath -w "$here/collect_bestsource_packages.py")" --map "$(cygpath -w "$report/bestsource-link.map")" --report "$(cygpath -w "$report")" --msys-root "$(cygpath -w /)"
(cd "$report/sources" && sha256sum *.tar.gz > SHA256SUMS.txt)
echo "PASS same-version BestSource source-build experiment; distribution approval remains blocked"
