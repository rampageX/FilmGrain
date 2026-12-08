# GW01 fixed analyzer distribution evidence (development only)

Status: original fixed binaries retained; engineering distribution audit completed 2026-12-08; formal package must still pass the pinned manifest and Windows release gates. This is a technical license review, not a legal opinion.

## Fixed source and build

- Source: nekotrix/SVT-AV1-Essential commit `2a341eb3ac218bfabbf20dc8e5a80ce20370c76c` (SVT-AV1 4.3.1).
- FGS prototype branch commit: `cb4b626a8da2daea77065b5e2ddd1a3f635c9625`.
- Windows CI: https://github.com/rampageX/FilmGrain/actions/runs/47656077711
- Original artifact 15990696259 SHA256 `1da01ed18de87bf2d26243ddfc73bfca11da8ae7d74e3aad2ca6379be579d381`. Expected expiry 2026-12-20. Preserve that archive before expiry; the test overlay includes notices but is not a replacement for original build evidence.
- SvtFgEssential.exe: `56df534a0be76994e31322dc7f20389b369245418f237064b155f36500f032bc`
- SvtScdEssential.exe: `11135ef5a34bc0f3d30f9f87b2a85e2d72bccc3c2201f588992afc886f726806`
- CMake Release, BUILD_TOOLS=ON, BUILD_APPS=OFF, BUILD_SHARED_LIBS=OFF, BUILD_TESTING=OFF, COMPILE_C_ONLY=OFF, USE_FFMS2=OFF, USE_WEBM_IO=OFF; static linker, -Wl,-t.
- Actual GCC 16.2.0-7, mingw-w64 CRT and winpthreads 14.0.0.r777.g38da246f8-1, binutils 2.47-5, CMake 4.5.1-1, NASM 3.02-1, Ninja 1.13.2-1; UCRT64 MSYS2.

## Notice coverage and remaining verification

The original artifact contains source-commit.txt, options.txt, toolchain.txt, packages.txt, CMakeCache.txt, configure.log, build.log, package file lists, PE import reports, SHA256SUMS.txt, and complete collected notice files. Both EXEs' PE import reports contain Windows system/UCRT DLLs only; no FFMS2, WebM, GCC runtime or winpthreads DLL imports. The actual link trace lists CRT startup objects, libmingw32.a, libmingwex.a, libmsvcrt.a, libgcc.a, libgcc_eh.a, libpthread.a and Windows import libraries. A listed archive is not proof that every member was retained in the executable.

| Component | Evidence/notice |
|---|---|
| SVT/AOM/Intel code | Exact upstream LICENSE.md (BSD-3-Clause-Clear), LICENSE-BSD2.md, PATENTS.md (AOM Patent License 1.0). The artifact's three upstream notices match their fixed-commit Git blobs. Preserve complete notices including applicable per-file copyright notices. |
| Optional WebM/FFMS2 | Disabled by verified CMake options. Do not infer additional linked libraries solely from a notice collected for a source-tree dependency. |
| MinGW-w64 CRT | COPYING, COPYING.MinGW-w64-runtime.txt, COPYING.MinGW-w64.txt collected from the actual installed package. Runtime notices distinguish parts with BSD/public-domain/LGPL/ZPL terms. |
| GCC runtime | COPYING3 and COPYING.RUNTIME collected from the actual GCC package. Runtime Exception conditions must be checked against the actual linked runtime members and build process. |
| winpthreads | COPYING collected from the actual installed package. |

Upstream source anchors:
- https://github.com/nekotrix/SVT-AV1-Essential/tree/2a341eb3ac218bfabbf20dc8e5a80ce20370c76c
- LICENSE.md Git blob aff96d15ed2018f3867a87ff8f1120c2ab93fe41
- LICENSE-BSD2.md Git blob 4d380cfb5c8b1406cdfbe0388b81d642304ab766
- PATENTS.md Git blob 1de4dd7531b907d3b597161172fb27ef70a998ad

Runtime notice SHA256 (exact bytes in original artifact):
- CRT COPYING: 99a69660981156c21336fdb5661f89341b013c94e4bf9e1c7467b4745718397f
- CRT COPYING.MinGW-w64-runtime.txt: 1db8da07b436c68833c0673ffee3d9fcb2526047f3820b81661865dfedc79a1f
- CRT COPYING.MinGW-w64.txt: f38e6194bd3bfa1b654f118e5acefe0aead437bbe669eee43957ccc65a7127f1
- GCC COPYING.RUNTIME: 9d6b43ce4d8de0c878bf16b54d8e7a10d9bd42b75178153e3af6a815bdc90f74
- GCC COPYING3: 8ceb4b9ee5adedde47b31e975c1d90c73ad27b6b165a1dcd80c7c545eb65b903
- winpthreads COPYING: 63263614cdd29f2f93cba85e992f041b31f9fc7b4033692f31269489a8a1b177

Remaining release blockers: establish exact retained static archive members/per-file notices (linker map or equivalent reproduction with pinned toolchain), confirm matching source availability and any license-specific distribution obligations, verify final package contains all required notices. If a reproducible map requires a rebuild, record the relationship to the original binaries and obtain separate acceptance for any changed EXEs. Do not claim LGPL/GPL obligations are absent based solely on PE imports or a broad runtime exception. No new analyzer binaries, distribution approval, or release in this increment.

## Distribution audit completion (2026-12-08)

- Windows CI 47994934879 PASS, artifact 16138208198 SHA256 75e0f8d5a69237379bc881c0759902f89c6061180619591133eef185c1e385e4. Original artifact SHA256 verified. Six package revisions differ (CRT/headers/winpthreads/libwinpthread, CMake and libpsl); upstream CRT source revision unchanged; both rebuilt binaries differ from the originals only at PE timestamp/checksum bytes (five bytes per executable). All executable sections, 8/10-bit smoke tables and scene outputs match. Original accepted executables remain pinned.
- GNU ld double trace identified pulled runtime members, not merely candidate archives. Reviewed MinGW startup/CRT object sources at 38da246f8, and GCC stack/constructor support under GPLv3 with Runtime Library Exception 3.1. No winpthreads archive member was pulled, and FFMS2/WebM were disabled. Complete source archive and upstream/runtime notices preserved.
- Formal package manifest and source/notice attribution: `.github/release/grain_analyzers.sha256`, `.github/release/GRAIN_ANALYZER_NOTICE.txt`. Only those verified files and attribution enter `_GrainWorkshop`; no rebuilt analyzers, ReferenceWriter or test media. First release bootstraps from the original and audit artifacts, subsequent release builds reuse the published v5.2.12 Stable bundle with identical hashes.
