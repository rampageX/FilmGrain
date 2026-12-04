# AV1 Plate liberation WIP

Base: 61f28cda35eb51cc728cb88b77a92f3f1eb8d5d4. Candidate only; no GPU PASS or release. One consolidated 4080 package only after L0-L2.

- Existing HEVC processed picture and independent clock: NativeHevcCore plate base/AppendGpuFilter, G02c and R09/R10 PTS guard. Preserve existing AV1 ordinary and normalized LUT tails; build mixed picture before Plate, scale to processed dimensions, compose black bars/subtitles after Plate, and retain AV1 IVF/remux.
- Audit required: source and producer clock, geometry/SAR, source versus processed signal, HDR metadata, border raw/Expand and LUT input, CPU/GPU LUT filename and preview hint, hardware decode, preview clipping and paired graph. CI contract tests are not physical GPU evidence.
- Remaining unknown duration: current loop guard rejects duplicate PTS, not a proof of termination for an infinite Plate loop. Preserve finite bound until primary EOF is demonstrated. Existing NVEncC/SVP policy and actual HDR signal checks retained. Need audit advanced preview equivalence, all real temporal/field routes and cross-product constraints before any user test package.

- Follow-up candidate: establish effective source/producer signal before picture filters, reuse source-domain CPU LUT, planar 10-bit subtitle burn-in, and match clean/full format. Keep existing HDR merge device flags across AV1 border signal suffix. Add contracts; do not infer GPU acceptance.
