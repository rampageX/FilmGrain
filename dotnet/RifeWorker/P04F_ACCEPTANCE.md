# P04-F consolidated hardware acceptance

This is a candidate acceptance contract, not a passed hardware report or a release authorization. Do not send intermediate test packages. Run one representative combined GPU task on RTX 4080 first, then the meaningful variations in the same acceptance session. Stop only for genuine blockers; preserve logs and failed-task evidence. T600 is a separate capability check, not a request to emulate RTX 4080 features.

## Fixed tool provenance

- FGS: authorized branch test/rife-integration; acceptance package must record its exact final commit, both EXE hashes, worker hashes, original portable lock and installed runtime evidence.
- Special FFmpeg: rampageX/FFmpeg test/rife-gpu-bridge at 6d819fa3e175b6491a62771f0e2ae39c359bbc5a, upstream Master 38a0c7b67e85eddfc54a353e8f23dbcdaabd1803, Windows filter contract and full-static candidate run 48923231294 passed. Artifact 16595675510, Actions ZIP digest sha256:fc1fb96aef5c79cafad963ee35af51c07c0eec849c85c9ea9c8da05d458edc6f. Verify archive and internal hash manifest before staging.
- Main FFmpeg: unmodified official Stable build, with no FGS patches or custom SVT-HDR. Record actual binary hashes and version; do not use the previously patched Stable as negative/control evidence.
- TensorRT: user-supplied locked 10.14.1.48 SM89 runtime for RTX 4080, original RIFE v4.6 model and pinned upstream portable. Keep all installation assets local. T600/SM75 compatibility is not established by the SM89 lock.
- No new branches, PR, merge or formal release without explicit authorization. Preserve frozen P03-B1 evidence.

## RTX 4080 matrix

| ID | Representative case | Required evidence |
| --- | --- | --- |
| F01 | 4K HDR PQ HEVC -> 60/59.94 RIFE -> HDR HEVC Main10; GPU LUT/color + resize + Grain Plate or Digital Grain + Expand Canvas where admitted | Special graph, actual GPU residency and adapter, single video encode, no raw frame IPC, static HDR metadata, frame clock, visual flash montage, audio sync, throughput |
| F02 | HLG -> RIFE with GPU BWDIF Vulkan and HDR preserve; use an actual interlaced source when available | Field order/cadence, HLG signal, GPU bridge/fences, tail and audio clock |
| F03 | HDR PQ/HLG -> SDR via existing Vulkan tone mapping, RIFE, H.264 or HEVC; exercise CUDA BWDIF on interlaced material | BT.709 range/transfer, stale HDR metadata removed, expected bit depth, output cadence |
| F04 | SDR progressive CFR direct RIFE, AV1 NVENC with Workshop bound TBL/full-source mapping, non-100% strength and a loop | Direct NVDEC worker path, correct frame mapping, single strength application, IVF/mux timing, AV1 grain evidence |
| F05 | RIFE filtered AV1 with LUT/resize and HDR static metadata, MP4 or MKV | Special filter graph, HDR/AV1 metadata writer, no extra encode, container and A/V validation |
| F06 | Short RIFE preview and multi-file queue (both editor layouts), cancel one running job and retry | Keyframe-copy preview, original offset, no unnecessary spool, captured settings, cleanup/logs, no leftover owned work, no output overwrite |
| F07 | Ordinary HEVC/AV1 (no FGS patched feature), then non-RIFE LUT/CC GPU normalized route, Digital Grain, Grain Plate, HDR -> SDR direct and FRUC + Plate | Main role for ordinary stages; Special for each patched GPU path, cache uses selected binary, no regressions in GPU residency and timing |
| F08 | GPU Classic Overlay and static/dynamic Expand Canvas, non-integer cadence | Special overlay patch; frame PTS match, no duplicated/dropped tail, retained graph guards |
| F09 | SVT-AV1-HDR 10-bit CPU encode with static metadata | Special encoder, parameters and metadata, no standard SVT substitution |
| F10 | Missing/misconfigured Special executable, missing worker/TensorRT, unsupported codec/format | Actionable failure, no silent algorithm/encoder substitution, no leaked temporary files |

Use existing real sample assets wherever possible; no need to rerun the frozen P03 matrix. F01-F10 are coverage groups, not a Cartesian product. For F01/F02, run meaningful supported combinations; if a legacy route has a documented incompatibility, record it rather than relaxing admission or claiming success. Bound Workshop cropped previews remain explicitly blocked until exact original-axis mapping is implemented; full-source acceptance is required. SVT+FRUC remains guarded until the unified single-process route is qualified.

## T600

First check actual capabilities and runtime compatibility; do not substitute an SM89-specific TensorRT resource as evidence of SM75 support. Verify ordinary supported HEVC/H.264 and existing special Vulkan interop/overlay on the T600, plus clear rejection of unsupported RIFE/AV1 paths if unavailable. Run only a representative RIFE task if its exact runtime and actual GPU support are established.

## Delivery and report

One acceptance package with both main EXEs, matching verified worker binaries, local installer, special FFmpeg pinned provenance (or a single verified archive input), scripted configuration and evidence collection. Reuse existing FGS assets, no write into live installation unless explicitly directed; local work directory, no AppData test cache. Collect source/output ffprobe, task log including FFmpeg role/path/version/reason, worker metrics/clock/metadata proof, output frame count/duration, throughput, resource cleanup/cancellation, and user's visual/A/V Yes/No checks. Keep output media local, report ZIP excludes full media and runtime binaries.

Outstanding before delivery: latest FGS CI including portable installation, actual unified test launcher/matrix report, runtime/license audit and GPU acceptance. Confirm UI HDR route/field-rate prediction and special-FFmpeg preflight for every late rewrite; do not claim complete solely from Windows compilation. Formal release packaging remains blocked until acceptance and explicit authorization.

## Unified runner

Windows candidate CI packages F01-F10 under a single random-suffix root and START.cmd. The tester uses the shared preparation, actual encoder and production queue coordinator, both EXE builds, and user-selected source files. It records tool channel/path/version/reason and independent decoded frame/packet, source/output signal, audio packet hash and header evidence. F01 gates subsequent RIFE GPU graph variants; independent direct and old-feature cases continue even when that graph fails. F06 executes a compressed preview and cancels/retries a real two-file coordinator queue; CLI startup and live editor review are separate evidence. Missing source types or unavailable hardware are recorded and never marked PASS. T600 has no SM75 qualification yet, so only existing routes and real negative cases are executed. The package does not redistribute the original portable, TensorRT or driver binaries. The verified installer retains upstream notices; final redistribution/license review is still required before a formal release.

Use the exact outer Actions artifact 16595675510 as the sole Special FFmpeg archive input; the launcher validates its SHA256 and the inner ZIP manifest, stages both tools in a unique local run and records actual executable hashes. Supply an unmodified official Stable executable with its own ffprobe; the script rejects FGS filter or SVT-HDR leakage. Source assets are read-only, temporary work and output stay below the test root. Report contains evidence, not source/output media or runtime binaries. CI checks parser, launcher matrix contract and both production EXE contracts but does not execute the GPU matrix.

F01 and F05 preserve the existing HDR code-domain LUT and digital-grain path rather than treating the SDR normalized LUT as an HDR LUT. Their RIFE worker must remain GPU-resident (zero pixel IPC); an explicitly logged in-process software picture-filter boundary is expected/allowed for these selected effects. F03 and real field-only F02 require GPU-only picture boundaries. If F01 is rejected before execution, a single simpler HDR LUT/resize case is attempted without concealing the original result. F07 exercises the actual GPU Normalized LUT/CC route. F08 uses the qualified HDR or Grain Plate GPU Overlay rather than mislabeling ordinary CPU SDR no-grain Overlay. No production admission changes.

The acceptance package now includes the pinned upstream MIT license and both original third-party notices independently of the user-supplied portable ZIP. Decoded presentation timestamps are measured directly (not assuming AV1 packets equal displayed frames). T600 unsupported Vulkan/P010/CUDA cases are reported from actual capability evidence, not emulated or claimed successful.
