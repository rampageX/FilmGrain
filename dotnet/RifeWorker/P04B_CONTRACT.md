# P04-B · HEVC production integration (revised)

Status: P04-A accepted. The shared HEVC route, remux/timeline, supervisor,
cleanup, both EXE builds and frozen worker startup have passed non-GPU
candidate CI. The previous P4/CQP-only candidate is superseded; do not ask
the user to run it. Full HEVC production source and Windows CI passed at 69dc8c623a27 (run 48830373605). Real GPU acceptance remains pending, consolidated in F. Existing branch test/rife-integration, baseline 54d559f6365113c5de158bdea1f6befae77b1c43;
verify live HEAD before work.

## Scope

- Reuse the accepted P03-B1 GpuInput + TensorRT full-resolution GPU-resident
  architecture, RIFE 4.6 algorithm/model, and existing shared-core route.
  Do not reopen P03 algorithm research, B2 Batch, or unrelated features.
- Integrate the existing FGS HEVC encoder controls in one implementation:
  FAST/STD, VBR/CQ (existing bitrate, quality and limit semantics), AQ,
  lookahead, B frames/B references, multipass and other applicable existing
  encoder options. Use current FGS parameter builders and actual NVENC
  capability checks as the authority. No required RIFE_P4/CQP/QP-only
  setting; no artificial restriction inherited from the prototype. Do not
  equate CQ with constant QP or silently ignore user-selected options.
- Extend the production native encoder/worker configuration as necessary.
  Preserve the original P04-A frozen source and evidence hashes; maintain
  a separately identifiable production delta and reproducible build.
  Do not overwrite historical evidence to make changed sources appear
  identical. No change to the accepted interpolation math/model/shaders
  solely to implement encoder parameters.
- Preserve FGS HEVC output depth and color signaling semantics for the
  admitted SDR route. Explicitly distinguish internal 8-bit RIFE precision
  from an encoded Main10 output; do not silently downgrade a high-depth
  request or misrepresent 8-to-10 conversion as true high-depth synthesis.
  HDR/true high-depth and complex picture-filter interoperability are
  addressed in D, without a separate B-stage user test.
- Retain one hardware video encode and shared FGS audio policy, copied
  MKV subtitles/attachments, metadata/chapters, MP4 policy, timestamps,
  cancellation, failure and collision guards, atomic output commit, and
  task-owned cleanup. No alternate engine/CPU fallback, full-resolution
  CPU frame pipe, or second video encode. Keep current runtime and cache
  ownership, avoid new AppData caches or RAMDisk dependence.
- Only actual hardware/format/implementation constraints determine
  admission. UI/CLI changes belong to E; H.264/AV1 and grain table to C;
  filters/HDR/high depth to D; portable distribution and final integrated
  verification to F. Keep shared interfaces compatible across these phases.

## Verification and delivery

- Developer performs Windows builds of both main EXEs and worker, native
  configuration and capability contracts, accepted/invalid parameter
  coverage, shared timeline/mux regression, supervised startup and
  error/cancellation/cleanup tests. Reuse the existing candidate CI and
  test code; replace obsolete P4/CQP-only assertions. Do not claim GPU
  acceptance from mock/CI tests.
- B is an internal implementation milestone, not a user acceptance gate.
  Once B's internal CI is green, continue C–F under the existing authorized
  scope. Consolidate real GPU cases into one final test package (reuse
  previously verified cases; run a representative source first, then
  automate only the meaningful variations), one report upload and
  necessary picture/audio/UI confirmation. No per-parameter packages or
  repeated P03 benchmarking. If a genuine algorithm/GPU synchronization/
  high-depth blocker requires a stronger model, state exactly what needs
  it; do not substitute repeated manual tests.
- Do not merge master, create branches or PRs, or release without
  explicit authorization. Keep this contract short; record actual
  verification evidence rather than expanding the plan into a test diary.
