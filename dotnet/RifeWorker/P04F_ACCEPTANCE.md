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

## First real RTX 4080 report and incremental retest

First report: FGS d4193571a5b3, Special 6d819fa3e175, RTX 4080 driver 617.14,
11 PASS / 10 FAIL / 4 NOT_RUN. Summary, matrix, prior runtime and per-case
evidence digests are pinned in tests/rife/P04F_PreviousLock.json. No private
source paths or media are committed. Do not treat prior passes as new
binary/GPU evidence.

- F01 reached Vulkan/CUDA/D3D11 RIFE and failed waiting on an imported CUDA
  semaphore. The original Vulkan frame cache held the imports of the first
  CUDA context even when a different context of the same GPU used that frame.
  The Master-only context-local import patch (Special c04e024ef68a, run
  48937095489) keeps independent imports, checks UUIDs and releases in the
  owning context. Timeline type and values remain unchanged, no pixel
  download added. Real cross-context GPU proof remains pending.
- F04 and F06 queue hit an isolated hole at SDR source display frame 1450:
  60.435 -> 60.519 seconds with 24000/1001 nominal cadence. Direct NVDEC
  accepts only isolated single missing nominal ticks with millisecond
  rounding, retains that time in the output and logs the hole. Nonmonotonic,
  off-lattice, larger or repeated gaps still fail. Worker and FGS verify
  source decoded count, elapsed clock ticks and exact rational output count.
- F06 preview uses a compressed preroll probe to recover key DTS (a seeked
  MKV key may have DTS=N/A), source-relative DTS output seek with copyts,
  rejects nonmonotonic DTS, and identifies the actual copied key via source
  packet hash. Drop only open-GOP leading packets with display time before
  that random-access key (not displayable when decoding from the key),
  avoiding invalid DTS in the worker's second Matroska remux. A compressed
  packet prefix must also be complete in presentation
  order: a stock amount=0 packet-drop BSF gates video by DTS while audio is
  copied through the selected presentation end. This avoids orphaned future
  reference frames at the preview tail. No video pre-encode or spool.
  Ordinary preview path unchanged.
- F07 AV1 had one explicit CFR duplicate, not a lost frame: exactly fills
  the 1451-frame source's 1452-tick span. The oracle requires the nominal
  lattice, count and duplication evidence; no arbitrary +/-1 tolerance.
  Ordinary Plate, HDR-to-SDR and FRUC+Plate used stock Stable because the
  executed graph had no patched features. Validate the old committed
  outputs without encoding; additionally exercise their intended direct
  GPU tails with GPU decode disabled. The combined LUT/CC case uses the
  already-admitted composed grade + Plate path with GPU decode disabled.
  Classic Overlay uses libplacebo=inputs=2, not overlay_vulkan; the actual
  filter graph and patched options determine which binary is mandatory.
- Both real GUI-subsystem EXEs now have explicit redirected startup
  subprocess pipes in the acceptance tool, including a non-GPU Windows CI
  test; interactive editor review remains real-machine-only.
- Incremental package includes both main EXEs, changed worker binaries,
  scripts and build evidence only. START.cmd prompts for the original
  Run-* directory and locates a bundled Special archive if present; otherwise
  prompts for the verified new archive. F03 first qualifies the actual
  supplied HDR field source with a short CUDA decode + scale_cuda check; if
  the H.264 High10 sample is unsupported, use the already supplied HLG field
  reference only if its GPU probe succeeds, never CPU decode fallback. Verify the pinned report,
  prior Candidate assets, installed runtime, border resources, unchanged
  source and tool SHA256s; stage a separate local run and overlay the new
  binaries there. No portable/TensorRT redownload, no live installation or
  AppData changes. Revalidate eligible prior outputs by their recorded
  SHA256, frame/packet and route evidence, otherwise execute once. Frozen
  PASS results retain their original proof and commit identity. Re-run
  failures and previously gated RIFE cases together, then CLI/UI proof.
  Full FGS source and GPU variants remain on the authorized test branches;
  no formal release or merge. RTX 4080 first, SM75 later.

## Second real RTX 4080 report (2026-12-12)

Evidence: Report_P04F_20261212-145405_48dd95.zip, SHA256
5e2a8c16494be7b314f1d00df7d4dd7cc69a196f4e5aea9ecef370ffafaaba2b.
Tested FGS 1e441ed91d96dca860774d85ecf0eb892cce7bb7 (Windows CI
48939963042) and Special c04e024ef68acfef6d07b18f76cfff335e28beed
(CI 48937095489); RTX 4080 SM89, driver 617.14. Summary: 26 PASS,
1 NOT_APPLICABLE (F01-BASE), 1 FAIL (F04), no missing coverage.
Retain original provenance for frozen passes and revalidated prior outputs;
do not rerun unaffected cases. The physical acceptance gate remains open.

- F01/F02/F03/F05 and F06 preview/queue passed. F01/F05 preserve PQ,
  F02 preserves HLG; F03 explicitly converts to SDR. Both editor startup
  reports select RIFE. User observed HDR-to-SDR selected in both editor
  confirmation windows; startup evidence does not capture that control.
  Audit AUTO/persisted state and actual shared UI/CLI planning with PQ,
  HLG and SDR inputs; distinguish a displayed inactive preference from
  an actual conversion. Do not change default policy without evidence.
- F04 is the only failed matrix case. Direct RIFE completed 3630 AV1
  pictures from 1451 decoded source pictures / 1452 clock ticks, at
  154.035 output fps, worker exit 0, P7 HQ, B=4, lookahead=27.
  Production failed before grain injection in
  WorkshopTaskTable.TraceVisibleOrdered: "Workshop hidden/reused/multiple
  AV1 frame headers at packet 1". This is not an acceptance-script-only
  failure. F05 trace demonstrates valid hidden/reused/multi-header AV1
  structures; F04 raw IVF/header trace is not retained, so its precise
  triggering structure is unproven.
- Deferred at user's request until advanced-model quota recovers.
  Investigate actual bundled grav1synth writer and AV1 reference-slot /
  presentation mapping for hidden frames and show_existing_frame.
  Prove effective displayed grain model and seed, exact timing, packet
  ordering, one strength application, no pixel re-encode. Cover Direct
  and Filtered bound Workshop; preserve ordinary grain and Fast routes.
  Keep strict rejection for unprovable mappings; do not simply bypass
  validation, force B=0, lower preset or silently substitute a writer.
  Retain bounded diagnostic header evidence on failure. CI first; then
  one incremental F04/affected-route GPU retest only.

### SM75 preparation (not hardware acceptance)

User permits preparatory work while F04 is deferred. Keep SM89 lock and
production binaries unchanged. Existing rife-lock.json pins only the
SM89 TensorRT builder resource. Establish exact compatible SM75 runtime
distribution/version and file hashes from upstream before changing the
architecture admission contract; do not infer support from SM89 DLLs.
T600 lacks AV1 hardware encoding and is not an SM89 equivalence test.
When RTX 4080 acceptance closes, qualify actual SM75 runtime and device,
then representative supported HEVC/H.264 routes, capability rejection,
and existing Special GPU paths only. No new branch, PR, merge or release.

SM75 upstream preparation verified: the exact pinned AiFrameGenerator
commit bc1553f85b4fdef4f0d5b1e0b3b423e2f69f4268, file
engine/src/InterpolatIt.Core/Inference/TensorRtInstallation.cs, explicitly
lists capability 75 for TensorRT 10.14.1.48, CUDA 12 Windows wheel:
https://pypi.nvidia.com/tensorrt-cu12-libs/tensorrt_cu12_libs-10.14.1.48-py2.py3-none-win_amd64.whl
The three common license/parser/runtime hashes match the existing SM89
lock. The SM75-specific nvinfer_builder_resource_sm75_10.dll is 157635696
bytes; expected SHA256
92a1928ff0715a8eca415cba4c39dd58e82abf168761c16c88c092e521523be8.
Reuse common verified files, obtain only the missing architecture-specific
resource if possible. This is source-proven provenance, not a locally
verified binary or proof of T600 execution. Architecture-specific installer
and admission changes are deferred until the RTX 4080 gate closes.

## Release scope decision (2026-12-12)

At the user's direction, T600/SM75 and other unqualified GPU architectures
are deferred to post-release compatibility work. They are not acceptance
or release gates for the initial RIFE delivery. Complete F04 and its
affected-route incremental RTX 4080 retest, resolve the HDR UI observation
as applicable, and finish the existing distribution/license and Windows
CI requirements. Preserve the SM89 runtime lock and existing non-RIFE
hardware support. Do not enable unqualified RIFE architectures or silently
fall back to another algorithm. Keep the SM75 provenance above for later
work; no additional SM75 development or physical testing in this phase.
Formal merge/release still requires explicit authorization. This decision
supersedes the earlier sequence that placed SM75 qualification immediately
after closing the RTX 4080 gate.


## Third-round candidate (2026-12-12)

F04 source investigation: second-round grav1synth binary SHA256
e9fc3c05280c5d30a5f08d37c38d6d5e35372a3324efaad70963056727330630
matches the released v0.2.3 asset (ZIP SHA256
ac137d6ef47dbfdb3fa870354a294e7b1f53f054884aa14fd2aff983f0c8fc91,
source 95b1717d09181f456a0939f3f5a7b736d60d7634). It uses a packet
timestamp for all coded headers in the packet and mutates the selected
segment seed. Second-round F05 header trace shows hidden reference and
shown frame in one packet, then show-existing of the hidden reference.
F04 itself did not retain its raw IVF; do not claim the exact original
trigger is proved.

Candidate F04 repair: the explicit FGS in-process RIFE bound Workshop
writer maps the hidden coded frame to its actual subsequent displayed
PTS using reference slots. FFmpeg trace_headers is bound to the raw sized
IVF OBUs; preserve all original non-grain bits, tile payload, geometry,
packet order and rational clock. Write the selected model/seed once in
the actual coded header. Reused frames inherit the referenced header;
unpresented frames have disabled grain. No re-encode, B-frame change,
fallback, new tool/runtime, or change to ordinary grav1synth/SVT/copy.
Independent full effective grain-model/reference topology proof on the
result; reject unknown/ambiguous or unsupported structures with bounded
diagnostic trace. Both direct and filtered RIFE share this implementation.
Local actual 8-bit/10-bit random-access and 10-bit all-intra CPU fixtures
passed exact topology/full grain syntax and grain-off decoded frame MD5
identity (including non-100% strength, disabled spans and chroma models).
These are CPU bitstream proofs, not NVENC physical evidence.

HDR display root cause: shared editor/preview AUTO used legacy SVP
fallback and UI interlace bypass despite the production RIFE planner.
The UI/preview now uses the actual RIFE ToSdr decision and keeps
RIFE field processing; persist AUTO/PRESERVE/SDR unchanged. PQ/HLG/SDR
and HEVC/AV1/H264 shared planning and config retention are CI contracts.

Incremental package pins the complete second-round report, preserves
all 26 PASS and one N/A with original provenance, and runs only the
direct F04, then the representative filtered F04, and HDR AUTO
Classic/Compact UI confirmations. Reuse the exact locked installed
worker and Special binary; no original portable, TensorRT or Special
archive download, no T600. Windows 9.1 fixture grain-off decoding uses
-export_side_data +film_grain (not the removed -filmgrain option).
See RIFE_DISTRIBUTION.md for the optional release kit and license audit.
No physical pass or formal release authorization is implied.

## Third real RTX 4080 report — physical gate closed (2026-12-12)

Report_P04F_20261212-193014_015005.zip SHA256 f58a4812b5467eb39ee054cf6f9a9c82223ba89d70d87389f14bc0755cfc65bb. Summary SHA256 0a624cd525ac3f33590e88609432643e11d3b72dfa7254e93ed7f95702f6b869; Matrix SHA256 2b3f4480a302824b25c6e8386c1081e2abacce7ff28ec2e8fcbff0ac23b2cc14; installed manifest 284e4e440a4fd7ea3e4761fe6db36f6f7cd7b449ae15121fc8d47ae5a2871c2e. FGS 092ae2e80271214185b03c337046a494c54e5781, CI 48967777395, artifact 16613509620; Classic SHA256 51246b3b4b7a411cf02af94ced5c3a2b632e57c70133bd7d71fc3c94c35a0979, Compact 815f6d5b4139f78183c6ba0bbfc038447f49df0615485edadbfb9113c4389e72. Special c04e024ef68acfef6d07b18f76cfff335e28beed, CI 48937095489, artifact 16600289499, SHA256 8f5851ad88387cc9143ccc83d78520838ce0d2035d79d33da14a2b4b7b0b50f9. Driver 617.14, SM89. Installed manifest matches all five locked Worker binaries.

28 PASS, F01-BASE N/A, zero FAIL, no missing coverage, both HDR AUTO UI PASS. Frozen 26 PASS retain second-round provenance. F04 Direct 3630 frames 1920x1080; Filtered 3631 frames 1280x720 GPU-resident prefix and tail. Both AV1 10-bit BT.709, target 60000/1001, max PTS error 0.5 ms, three audio COPY_PASS and visual PASS. Logs confirm 65% once, no pixel re-encode. Direct hidden/reused 1406/1406, full grain fields 449958; Filtered 1408/1408, 450081. Output SHA256 Direct d82e75691570e19abea003c226abeb31a8961db38078bb566c5e453f7cb1afb1; Filtered 628d7bd9370b08fd3b3fa15cba17bf302b20e3008420bad85a1f07e4b3fa19a1.

User explicitly authorized v5.3.0 build, merge, release and accepted branch cleanup. Preserve all reusable source, locks, tests, P03/P04 documents and SM75 provenance in master. Preserve rampageX/FFmpeg test/rife-gpu-bridge until its patches are retained in the intended Master/Nightly build. T600 qualification starts a new device-specific run from published source and locked Worker with newly selected media, without reliance on user retaining local RTX test files. No SM75 qualification claim. Formal release CI remains a separate gate. No private media or paths committed.
