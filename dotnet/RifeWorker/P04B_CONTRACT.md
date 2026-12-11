# P04-B development production route

Status: source integration implemented; Windows build and GPU acceptance pending. Not a released feature.

The explicit shared-core request selects FG_MODE=HEVC, FG_SVP_INTERPOLATE=1,
FG_INTERPOLATION_ENGINE=RIFE, FG_SPEED=RIFE_P4, FG_NVENC_RATE_CONTROL=CQP,
FG_RIFE_QP=integer 0..51. Use FG_INTERPOLATION_TARGET_FPS and FG_CONTAINER (MKV/MP4).
Set FG_GRAIN_ENABLED=0; disable picture effects, burn-in and encode preview.
Explicit encoder options must match the frozen P4 HQ profile (two B frames,
no AQ, multipass, lookahead, high-motion or SFE overrides). This is not VBR/CQ.
Worker location is FG_RIFE_WORKER_DIR (default _RifeWorker); FG_RIFE_TRT_DIR is
the external TensorRT directory. No GPU/engine fallback. No UI or CLI changes.

The worker receives the whole source and emits HEVC Main 8-bit BT.709 TV,
using the locked RIFE 4.6 FP16 model, 832x448 flow, scene cut guard, GpuInput.
10-bit input is intentionally quantized to 8-bit by the frozen worker.
The native worker enforces source CFR at runtime. Other color signals, picture
filters and non-square/rotated sources are not admitted by this stage.

FGS muxes the encoded video by stream copy with original source audio policy,
MKV copied subtitles and attachments, metadata and chapters, or MP4 hvc1
and existing faststart/audio policy. The shared encoded-remux timeline
restores the relative video/audio origins. No second video encode.
Worker metrics must show zero full-resolution CPU pixel payloads and zero
batch shared-fence releases; the output is probed before an atomic rename.
Temporary video, logs and TensorRT cache are task-owned on a fixed disk;
diagnostics are copied to the task log before cleanup. No new AppData cache.

The Windows candidate workflow compiles both EXEs, runs shared-core contracts and
timeline regressions, builds the committed-source worker and runs its supervised
non-GPU startup. The acceptance ZIP contains the main EXEs and the four generated
FGS worker components, source, build evidence and a SHA256 manifest. START.cmd
stages the user's exact pinned portable ZIP and existing external TensorRT; no
local SDK/compiler, prototype archive, RAMDisk or AppData cache is needed.

Required next: successful candidate CI, real common-core HEVC run, MKV/MP4 audio
and timestamp checks, rejection/cancellation, output collision and work cleanup.
Do not mark P04-B complete until these are verified. P04-C remains unopened.
