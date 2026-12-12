# RIFE P04 integration

Status: P04-A complete. P04-B shared-core foundation and Windows candidate CI passed; P4/CQP-only candidate superseded by the [revised P04-B contract](P04B_CONTRACT.md). HEVC production encoder parameter integration passed Windows candidate CI at 69dc8c623a27 (run 48830373605). P04-C H.264/AV1, AV1 metadata grain and UHQ passed Windows candidate CI at 7424977ab8b5 (run 48906660603); GPU verification remains pending. P04-D direct signal candidate adds full-resolution 10-bit RGBA16 UNORM synthesis for SDR/PQ/HLG, matrix/range-aware input and output, source-prefix static HDR metadata, and target-bound Workshop output-clock mapping. Windows build and GPU acceptance are distinct; see P04D_STATUS.md. HDR-to-SDR and the existing CUDA/Vulkan picture-filter graph are not connected. No UI/CLI exposure or release.

## Frozen source and evidence

- FGS master 5d5f9e113f2fc318599f604943f4faa3a18f860b.
- Exact V7H3 archive and embedded B1 hashes in rife-lock.json.
- Native NVDEC, NVENC, supervisor and FramePrefetch byte-identical to embedded B1. V7H3 managed GpuInput path is retained; GpuInputBatch is not the production route.
- 20-second B1 report contains Core, model, FFmpeg and FFprobe hashes. Final 300-second report received and verified: exit 0, 18001 frames, 104.183 FPS, GpuInput, zero full-resolution host frame transfers, zero shared-fence releases; Core and model hashes match. Actual local TensorRT DLL and license hashes now match the pinned upstream SM89 files (P04-A report 20261211-235958). The report identifies Run_P03B1_Long_L8Q4.ps1, which is not present under that name in the archive; it does not contain source-file hashes. No algorithm/shader changes.
- Frozen original source is in Source/. The build now stages committed source, verifies all 19 pinned SHA256 values, and compiles only the verified private copy. Keep the exact archive as historical evidence; it is no longer a required build input.

## Development build

Run Build_RifeWorker.ps1 in Windows PowerShell 5.1 with explicit paths to the original official v1.0.2 portable ZIP, .NET 10.0.404 dotnet.exe and MSYS2 UCRT64 g++.exe. Optional -PrototypeZip retains compatibility with the A-stage launcher and verifies the archive if supplied; compilation never reads it. Optional -StartupProbe runs only the supervised non-GPU entry probe. No SDK or GPU-runtime download, no GPU encoding, no AppData cache, no RAMDisk. Build and logs stay under this directory's .work with a unique subdirectory. Do not commit .work. Original inputs are read-only. The build verifies the frozen Source first, then overlays the fixed list of Production files and records ProductionSourceHashes.json. Use -FrozenPrototype to reproduce the unmodified historical worker. Production uses NV12 H.264 High or P010 HEVC/AV1 Main10, with BGRA8 full-resolution synthesis for 8-bit input and RGBA16 UNORM for 10-bit input (unchanged FP16 inference, GPU verification pending), native VBR/CQ, capability checks and a dynamically sized input ring; the actual resolved B-frame/reference/lookahead settings and ring size are logged. Production NVENC uses nv-codec-headers n13.0.19.0 (header Git blob 894b215be706f7d0711a78d8a1a645b38e6d18b1; driver 570.0+), enabling AV1 UHQ and 4-engine SFE when supported. The frozen SDK 12.2 header and prototype remain unchanged. This builds the worker only; the P04-B shared-core route is separate. No silent fallback. Windows build and supervised non-GPU startup were verified at f89909a44754. The log-file correction and committed-source build are covered by the P04-B Windows candidate workflow.

## Third-party boundaries

Upstream commit bc1553f85b4fdef4f0d5b1e0b3b423e2f69f4268, MIT. Read LICENSE, THIRD-PARTY-NOTICES.txt and engine/THIRD-PARTY-NOTICES.md at that commit. RIFE 4.6 model from Practical-RIFE / vs-rife, MIT per upstream notices. Windows ML Runtime remains under separate Microsoft terms; preserve its actual notices, review exact package and redistribution before release. TensorRT 10.14.1.48 is proprietary and not bundled; original upstream installer acquires it on user request. NVIDIA driver libraries not distributed. Preserve actual notices including nv-codec-headers, .NET, native runtime components. Portable download 182745334 bytes; do not assume this entire package is the FGS release payload. Release size optimization is P04-F.

## Later phases

B: complete native HEVC production route, existing HEVC encoder parameters and supervision. C: H.264/AV1 encoding controls and grain table. D: HDR/high-depth and filter interoperability. E: shared UI/CLI/preview/queue. F: distribution and consolidated GPU acceptance. B–F are continuous development stages, not separate user acceptance gates. A development worker is not an enabled feature.

Expected TensorRT hashes for the RTX 4080 (SM89) are pinned from the exact upstream TensorRtInstallation.cs. Actual local SM89 files verified. Source files are individually pinned as well; the import tool copies only code, tests and the native notice, not acceptance logs or proprietary DLLs.

Long-run report SHA256: 546012461bc9d5ef631fcbe2c1acc93252bdcedac99bf773fa3721c9927bc3d3. FFmpeg SHA256 corrected to the value in RuntimeHashes.txt; prior lock had a transcription error.

P04-A Windows attempt 20261211-235958: exact archive import, portable ZIP, SDK ZIP and TensorRT file checks passed. Build stopped before compilation in SDK discovery. Resolve the compiler directly from the selected dotnet.exe directory and probe its version; do not parse native console paths. Optional WorkRoot allows a shorter caller-owned local .work directory. Windows rebuild and supervised startup passed on 2026-12-12; see P04A_ACCEPTANCE.md.
