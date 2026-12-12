# P04-D direct signal and timeline candidate

Baseline: 52cbe5865a22a48324bb0eba3077b3bc57c9cb73, Windows candidate run 48907824973 passed. Frozen P03-B1 Source and lock unchanged.

Implemented in the production overlay:
- 8-bit BGRA8 / 10-bit RGBA16 UNORM decoded and synthesized full-resolution textures, unchanged RIFE 4.6 FP16 model and synthesis. Signal-domain RGB interpolation (not a linear-light HDR redesign); RGB saturation behavior remains inherited. Explicit H.273 non-constant-luminance matrices (709, 601, FCC, 240M, 2020 NCL) and source full/limited range. Missing SDR tags default individually to 709/TV. H.264 output remains 8-bit; explicit HDR preserve needs HEVC/AV1 Main10. RIFE AUTO preserves admitted PQ/HLG instead of applying the legacy SVP fallback rule.
- Native NVENC v4 signal ABI separate from the v3 encoder-options ABI; VUI/AV1 sequence color signaling and matching shader quantization. HEVC mastering and content light fields use the SDK's per-picture static metadata API; AV1 uses the existing compressed IVF metadata writer immediately before final remux. Source-proven metadata in the first compressed access unit and FFprobe stream side data; reconcile both, support container-only complete groups, reject conflicts and incomplete groups, no invented defaults, exact same-codec bitstream fields, standards-unit rounding across codecs, final prefix validation. Later-changing metadata and dynamic HDR formats are not verified by this prefix proof.
- CFR normalization relative to the first actual displayed video PTS. Reject deviations outside the compressed Matroska pipe's millisecond rounding rather than quietly regularizing VFR. Shared final A/V origin handling retained.
- Bound Workshop resource validated against target identity at execution; map style/loop/model and restoration model active at actual elapsed output frame times (not a claim of pixel restoration for inserted frames), apply strength once, task-owned mapped table. Prove native IVF frame count, rational rate, permutation of presentation indices, and identical coded packet order after metadata application. Bound route also proves visible independent frame headers and applied seed/enabled state; actual hidden/reused frame structures that cannot preserve these semantics fail explicitly. Ordinary grain presets/tables do not require this more restrictive header proof, but must retain IVF clock.
- Correct UHQ preset lookahead resolution to honor the preset enable flag; remove the prototype 4096x2160 cap, use the actual D3D11 texture ceiling and native NVDEC/NVENC resolution capabilities; no speculative changes to verified encoder settings.

## P04-D GPU graph interop

The user authorized the independent FFmpeg fork test branch `rampageX/FFmpeg:test/rife-gpu-bridge`. Its candidate targets exact upstream Stable 9.1 commit 0cad0744d7b8346c4100412f72cf338f814862d9 plus the existing host-image-copy patch. No master/Stable release change.

- `rife_gpu` accepts CUDA or Vulkan NV12/P010 hardware frames. Vulkan derives CUDA by device UUID and uses FFmpeg's existing hardware transfer functions. The FGS-side DLL matches the CUDA adapter LUID, registers **private** D3D11 plane textures with CUDA, and exchanges separate NT-handle shared D3D11 planes (never registers a shared resource with CUDA). Keyed mutex acquire/release, D3D11 query/fence, CUDA stream synchronization and bounded pipe control messages protect producer/consumer ownership. The original supervisor owns worker lifetime. No full-resolution host frame IPC. The bridge has additional GPU copies and fences; speed and hardware support require F.
- The GPU IPC worker uses the exact pinned model, existing analyzer/synthesizer and cut/snap policy, with 8-bit BGRA8 or 10-bit RGBA16 synthesis. Actual monotonic input PTS establish the output CFR clock; tail duration uses the actual last frame duration, otherwise last observed delta or nominal source period. No repeated inference algorithm development.
- FGS uses the normal HEVC/H.264/AV1 picture encoder graph with a virtual progressive target-rate/color planning view. The actual source stays the one video input. GPU deinterlace and Vulkan tone map precede RIFE; existing selected post effects remain after RIFE, including color/LUT/resize/crop/border/grain. Matching GPU upload boundaries are joined and NV12/P010/planar 4:2:0 changes use GPU conversion. Explicit existing software filters (e.g. W3FDIF, CPU tone curves, CPU LUT/Bilateral) retain their in-process host-frame boundaries; never a cross-process pixel pipe or silent GPU failure fallback. One final original NVENC encode; AV1 metadata application/remux is compressed only.
- HDR-to-SDR uses the existing Hable/Vulkan-only curves and options; the explicitly selected CPU curves remain unchanged. SDR color tags and removal of stale static metadata are checked. PQ/HLG retain full-depth signal and source-proven static metadata; HEVC restores exact global link and per-frame metadata immediately before NVENC, while AV1 removes conflicting tail metadata and uses the existing compressed metadata writer; dynamic metadata is not preserved. AV1 exact IVF clock and bound Workshop remap are checked after the existing post graph. The direct native route remains available for unfiltered inputs.
- Development graph route can use explicitly configured `FG_RIFE_FFMPEG` (absolute candidate ffmpeg.exe), or the configured main FFmpeg only if it actually has `rife_gpu`. `FG_RIFE_WORKER_DIR`, `FG_RIFE_TRT_DIR` retain the pinned runtime contract. FGS candidate worker artifact includes FGS_RifeGpuBridge.dll. A complete FFmpeg static candidate build is independent of production Stable. Preview/UI/CLI exposure and release work remain E/F.

## Remaining verification

Windows compile and non-GPU shader/clock/graph contracts do not establish physical GPU interop, visual quality, color/noise accuracy, performance or successful arbitrary filter combinations. F must verify a representative real GPU graph first (CUDA and Vulkan field paths, PQ/HLG, HDR->SDR, LUT+resize+grain/frame, AV1 bound table and tail/cancellation), then the meaningful variations. Existing genuinely unsupported formats and dynamic HDR preserve are rejected, not silently substituted. Do not claim all combinations verified by CI.

## E/F FFmpeg channel policy (2026-12-12)

Stable must use unpatched official FFmpeg and ordinary SVT-AV1. Master/Nightly must combine the host-image-copy and overlay-vulkan-timebase patches, RIFE GPU bridge/HDR static filter patch and SVT-AV1-HDR. Filtered RIFE now resolves the captured existing special FFmpeg setting, checks required filters, logs the selected executable, and retains only the explicit development override. The native direct RIFE route remains on the ordinary executable. Existing SVT selection uses the same path resolver. The legacy Vulkan interop/overlay routes and capability probes still require migration before switching the published Stable build. GUI/CLI, preview, runtime packaging and real GPU acceptance remain open.

### E: GPU route migration

Selected special FFmpeg now owns the P010/Vulkan/CUDA capability probe (both executable stamps invalidate the cached profile) and the HEVC/H264/AV1 encode stages using the host-copy option, GPU border/overlay or planned late HDR/FRUC direct graph rewrite. Existing ordinary stages and remux remain on main. Special stage path/reason is logged before preparation. RIFE tail shares its exact candidate. Physical GPU confirmation is pending; do not remove existing timestamp guards or declare F complete.

Task logs now identify actual executable role, absolute tool path where selected, cached version and purpose for ordinary/special stages including SVT. AV1 removes owned temporary assets if special tool admission fails. The legacy SVT+FRUC combination gate is retained pending unified-build acceptance. Physical overlay behavior and existing unsupported combinations still require F-stage verification.

### E: shared editor/startup and preview

RIFE is stored preset index 6/display index 5; existing indices are unchanged. Classic/Compact share the same editor and captured engine. CLI startup accepts --interpolation=rife (imports files, does not automatically encode). The portable worker defaults to _RifeWorker with user-provided TensorRT 10.14.1.48 in _RifeWorker/TensorRT; explicit development overrides remain supported. UI checks presence only; execution checks pinned hashes and real GPU capability. Preview uses the existing compressed keyframe clip and re-probe, with no second video encode; bound Workshop table preview is explicitly rejected until its original timeline can be preserved. Output preview spool remains disabled for RIFE native stages. Windows and physical GPU validation pending.

### E/F: portable staging and resource lifecycle

Candidate installer uses the locked original user-supplied ZIP and current CI-built worker binaries; no redistribution of the full original archive or proprietary TensorRT. New destinations only, transactional sibling staging, startup proof and hash manifest, original notices retained. CI exercises WorkerOnly with a special-character path. RTX 4080 external SM89 runtime copied from the user's verified installation. Other GPU architecture runtime support remains pending. Preview continuation preserves the inner request's no-spool policy, filtered RIFE sets task-local TEMP/TMP, and diagnostics are logged before existing owned-directory cleanup. Physical GPU matrix and final packaging remain outstanding.

### E/F final admission review

Shared RIFE target validation now rejects targets at or below the progressive/field rate in the editor and production paths, including the existing 240 fps ceiling. Multipliers retain the source-stream reference. HDR route tooltips identify the RIFE signal/field and special-tool requirements without claiming GPU readiness. Filtered RIFE uses the common special executable and matching ffprobe preflight. Post-preparation identity/policy failure cleans the prepared request before discarding it. Windows CI and actual hardware acceptance remain required.

### P04-F first physical report corrections (candidate)

Direct CFR handling normalizes only millisecond rounding and isolated one-tick
holes on the same nominal lattice, retaining elapsed source time. Other VFR
deviations remain rejected. RIFE preview uses compressed DTS-safe clipping
with proven key packet origin. Master-only Vulkan/CUDA imports are keyed by CUDA
context, not by device alone; Stable remains unpatched. See P04F_ACCEPTANCE.md
for original report provenance and consolidated repeat test. GPU acceptance
is not established by these source fixes or Windows CI.
