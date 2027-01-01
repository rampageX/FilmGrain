# RIFE release distribution

v5.5.0 supports VFR on the qualified RTX 4080 / SM89 and T600 / SM75 routes.
Other GPU architectures and DirectML remain deferred. Classic and Compact share the same installed worker.

## Install / update

In Classic or Compact, select RIFE and open its adjacent advanced settings shortcut. Download / Repair retrieves the locked v1.0.2 portable archive and the appropriate four locked SM75 or SM89 TensorRT entries from NVIDIA using HTTP ranges (not the whole wheel). Local install accepts the original ZIP and TensorRT directory. Verify checks pinned component hashes and the installed manifest. A valid existing installation is retained; confirmed repair stages a new verified runtime and retains the old folder as a backup. Downloads, staging and logs remain local to FGS. Cancel is cooperative, including before the final directory swap. All nine FP16 models are verified; 4.6 remains the default. DirectML remains deferred. The existing console installer remains an offline alternative.

The optional _RifeSetup kit contains only the five FGS worker binaries
from the exact accepted VFR engine artifact 16731606771 with the managed DLL replaced by the physically accepted persistent-cache artifact (363de857 / CI 52988450001), local installers, provenance and
notices. It is not the 182745334-byte upstream portable runtime. Existing
FGS users who already have the exact verified _RifeWorker need not install
again; previous managed DLL versions require Download / Repair or the updated offline kit. For the offline console alternative, start INSTALL_RIFE.cmd in _RifeSetup
for a fresh installation (or to verify an existing one). Provide the original AiFrameGenerator v1.0.2
portable ZIP and the separately obtained locked TensorRT 10.14.1.48 matching GPU
directory. Both are verified by SHA256. The offline console alternative does not download files. Both installers
avoid AppData, driver delivery and silent overwrite. The installed folder is _RifeWorker.
An existing incompatible installation is not overwritten. Close FGS and
use a separate fresh FGS directory for a clean installation if necessary.

Stable FFmpeg remains official. Select the pinned Special Master/Nightly
FFmpeg build only for FGS-patched features; no FFmpeg binary is included
in this kit. Direct RIFE Workshop uses the FGS in-process reference-slot
metadata writer and ordinary official FFmpeg trace_headers. Other
grav1synth routes remain unchanged.

## v5.4.0 qualification and provenance (2026-12-14)

- Exact T8K6 worker set: artifact 16709960121, CI 49193827062; lock records all five hashes. K8N4 managed worker was rebuilt once, GPU bridge alone was rebuilt for executable file identity validation. Other three native binaries remain the exact initial accepted set.
- New GPU bridge CI job 151334988075 package log 2026-12-14T01:47:17.6073987Z confirms GCC/CRT/headers/winpthreads versions match the audited native toolchain below; same license texts and source references apply.
- T600 SM75 representative 1080p SDR/HDR, 4K Lite and Filtered LUT execution accepted. AV1 NVDEC/NVENC unavailable on SM75, no fallback. Long-film and exhaustive model/format matrix not claimed; K6R9 UI accepted. Arbitrary valid display-PTS VFR support was subsequently qualified in v5.5.0; see [VFR acceptance record](https://github.com/rampageX/FilmGrain/blob/ff7a2fbe3a06621e6cf1ab6d09f7907959649ece/docs/todo/FGS_EchoFG_RIFE_VFR_TODO.md).

## Original provenance and licensing audit (2026-12-12)

- All five worker hashes in rife-distribution-lock.json independently
  match the exact tested second-round installed manifest and CI artifact
  16601769183 (run 48939963042, commit 1e441ed91d96). The outer artifact
  SHA256 also matches GitHub. No worker rebuild or architecture change.
- FGS worker source and build scripts are in dotnet/RifeWorker at that
  commit; the source continuity check compares Source, Production,
  pinned lock and original build/installer against it. FGS is MIT.
- AI Video Frame Generation, Interpolate-it, RIFE weights and associated
  upstream MIT notices are retained in Notices. The original external
  portable archive and its actual license/runtime files remain external;
  the existing installer copies its original notices locally.
  No redistribution of Windows ML Runtime, ONNX/DirectML runtime,
  upstream .NET runtime, NVIDIA TensorRT or driver DLLs by this kit.
- NVIDIA NVENC/NVDEC interface headers carry the included MIT-style
  notice. Native PE imports were inspected: Windows system UCRT/kernel,
  plus D3D11/DXGI/OLE for the GPU bridge; NVIDIA components are loaded
  externally. No FFmpeg or third-party runtime DLL copied into the kit.
- All four native PEs contain GCC 16.2.0 MSYS2 Rev7 and MinGW/winpthreads
  symbols. The GCC runtime exception 3.1 applies to eligible independent
  code compiled with GCC; full GPLv3 and runtime exception texts are
  retained. MSYS2 GCC release identity: 16.2.0-7,
  https://packages.msys2.org/package/mingw-w64-ucrt-x86_64-gcc
  and corresponding source
  https://mirror.msys2.org/mingw/sources/mingw-w64-gcc-16.2.0-7.src.tar.zst .
  GCC texts from https://github.com/gcc-mirror/gcc/tree/releases/gcc-16.2.0 .
- MinGW-w64 CRT and winpthreads published MSYS2 packages available before
  the accepted build: 14.0.0.r777.g38da246f8-2 (2026-12-07).
  Original package license files extracted from the CRT archive
  SHA256 70e07cad0db01e5f2d8a84a8c30df1704a7e9e470af3eb887d08cdb6648ef8a5
  and winpthreads archive SHA256
  69f8c86b48ef19de90537423be321ce315bb0342213532b448330a48d1408f79.
  Their source-only packages are:
  https://mirror.msys2.org/mingw/sources/mingw-w64-crt-14.0.0.r777.g38da246f8-2.src.tar.zst
  and https://mirror.msys2.org/mingw/sources/mingw-w64-winpthreads-14.0.0.r777.g38da246f8-2.src.tar.zst .
  The original Windows CI job 150522253474 installation log at
  2026-12-12T06:09:32Z explicitly lists these exact CRT, headers,
  winpthreads/libwinpthread and GCC/libgcc/libstdc++ package versions.
  The PE compiler strings corroborate it. The package archive digests
  above are the independently retrieved exact-version notice archives;
  the original runner recorded package versions, not downloaded archive
  hashes. Future native rebuilds must retain the full package inventory.
- Special FFmpeg is distributed separately by its own project; the FGS
  ZIP does not redistribute that binary. Preserve its corresponding
  source and GPL notices in the FFmpeg distribution, not the FGS kit.

The kit holds no upstream runtime, model binary or third-party standalone
DLL, and does not change existing GPU execution. It is assembled from
the exact accepted worker binary set; the original archive or a prior
identical _RifeSetup directory may be used as the input to
Build_RifeSetupKit.ps1. Keep the worker lock updated if worker source
changes; do not silently rebuild and reuse old GPU acceptance.

This is an engineering distribution audit; physical acceptance is scoped to the actual recorded tests.

## v5.5.0 qualification (2026-12-14)

- Engine commit d58330f38e45606f13b4437c9d7bb939a2825537, artifact 16731606771, CI 49244738093; 43 manifest hashes matched. Host 4bc35e88d8501c4a1bd003fda676641f9e73aa9c, CI 49250330900. Native package inventory in job 151499718603 at 2026-12-14T08:31:18.6924878Z matches GCC 16.2.0-7 and CRT/headers/winpthreads 14.0.0.r777.g38da246f8-2; original notices remain applicable.
- RTX 4080 16/16 PASS, T600 8/8 across second-round SDR and final HDR reports; both UI entries passed. Runtime hashes and report digests recorded in the accepted distribution lock. EchoFG executables and shaders reuse the exact qualified bytes too.
- Existing v5.4.0 Worker does not match the new pin. Run Verify/Repair from RIFE advanced settings; external upstream model and TensorRT versions remain unchanged. No speed or exhaustive combinations claim.
