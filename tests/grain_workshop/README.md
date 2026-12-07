# GW02-A: isolated grain table contract candidate

No production entry point or build script changes. This is a Windows Framework contract test candidate, not a shipping product.

* filmgrn1: ordered half-open unsigned 100 ns intervals. Zero-duration updates can establish inheritance; empty coverage is distinct from explicit disabled grain. No invented events in holes.
* Parse using a TextReader, validate tags/counts/ranges/order, preserve seed including zero and the unsigned maximum end sentinel. Inactive chroma single-zero normalization matches existing FGS compatibility behavior. Canonical output is LF text, not byte preservation of original whitespace.
* Crop clips and rebases; active inherited models are materialized. Scale uses existing FGS integer amplitude rounding, 1..100. Repeat uses explicit finite source window, preserves gaps, clips final partial period and enforces explicit event budget. HoldModelAt requires a caller-selected active sample: no unvalidated automatic representative selection.
* MapFrames requires explicitly supplied analysis-clock sample timestamps, output frame boundaries, and source frame indices. It does not extract PTS, infer cadence or select interpolation provenance. Repeated output-to-source mappings preserve seeds; no automatic reseeding or HDR gain.
* No assumptions that a table describes a different resolution, signal domain or bit depth accurately. Spatial rescaling, CFR/VFR actual media clock acquisition, analyzer output retiming, interpolation route policies, downstream grav1synth gap/seed semantics and visual behavior remain unverified.
* Tests include synthetic semantics, bundled library formats and 205232 synthetic events on a Unicode/special-character path. This is not the original 83.8 MiB dynamic table or a GPU test. Full-size authentic dynamic tables and downstream behavior remain a separate gate. No automatic representative choice, boundary smoothing or distribution approval.

## GW02-B consumer adapter candidate

The FGS grav1synth fork (main, Cargo.lock av1-grain 0.4.2) uses the crate parser, which requires a full model for each active event regardless of the update flag and discards disabled intervals. Canonical core storage is not the consumer export format. The adapter resolves inheritance, drops zero-length events, retains disabled intervals without a body and never fills holes. An independent Rust test uses exactly av1-grain 0.4.2 with only its parse feature, checks every expected segment/seed/boundary and selected scaled curve parameters. The dependency is CI-only; the resolved transitive Cargo.lock is collected as evidence, not yet pinned in the repo.

Source references: https://github.com/rust-av/av1-grain/blob/v0.4.2/src/parse.rs and https://github.com/rampageX/grav1synth/blob/main/src/parser/frame.rs. Source inspection also found that the writer increments each matched segment seed with DEFAULT_GRAIN_SEED and selects segments by a linear search. Parser compatibility does not prove bitstream seed identity or long-table injection performance. Actual encoded-packet clocks, bitstream output and throughput remain separate gates.
