# Monitor telemetry contract

Baseline: v5.6.0 (97d5137c). This is a read-only observation contract: no encoder, filter, clock, mux or GPU arguments are changed.

| Production route | Authorized bitrate source | Excluded source |
| --- | --- | --- |
| HEVC / H.264 NVENC | Final FFmpeg consumer, stderr progress block (muxed bytes) | HDR/field workfile, pipe input and producer |
| AV1 NVENC (direct or IVF; Digital Grain, FGSIM, plate, workshop) | Final FFmpeg consumer, stderr progress block (encoded IVF or container bytes) | FFV1 interpolation/HDR/field workfile, grain apply/strength, remux |
| x264 / x265 | Final pass, FFmpeg stderr progress block (muxed bytes) | FFV1 render cache, analysis/refinement passes, separate HDR/field workfile |
| SVT-AV1 / Tritium, including workshop | Final pass, FFmpeg stdout video packet records | Muxed progress size, intermediate render, injected grain, final remux and proof |
| RIFE Direct | Existing worker video-only TS/IVF and final native counters | Audio/container remux |
| RIFE Filtered | Existing final FFmpeg route (same as HEVC/H.264/AV1 above) | IPC phase/producer logs |
| EchoFG / OpenSVPFlow / NVEncC AI or FRUC producer | Final FFmpeg consumer | Producer and optional FFV1 preprocessing |
| FRUC Vulkan (inline or separate) | Final FFmpeg consumer | Separate FFV1 preprocessing |
| Video enhancement / AI 2x / VSR / TrueHDR | Existing NVEncC consumer video kbps estimate | AI VFG NUT producer |
| Standalone HDR-to-SDR | Final FFmpeg consumer | Preparation/probe |
| AV1 grain bake | Final FFmpeg consumer | Probe/validation |
| AV1 grain replacement / stream copy | None (no new encoded video) | Extraction, metadata, remux |
| Clip preview | Following actual encode stage | Preliminary clip extraction |

The old monitor consumed unqualified FFmpeg progress from separate FFV1 render stages (potentially hundreds/thousands of Mbps), plus partial progress blocks. Existing native pipe producer log prefixes already prevented ordinary exact-key matching; this was not evidence that every pipe route was broken. Remux detection depended on command text and did not cover every form of stream copy.

The shared bridge attaches the stage object only to the actual consumer's output and marks its start. The production plans explicitly opt in; unclassified stages are diagnostic only. FFmpeg blocks require a matching size and time in the same complete block. A time/counter discontinuity starts a measurement epoch without mixing old bytes with a new clock. Accurate high bitrate is unrestricted. Stream-copy-only jobs show no encoder bitrate. Regular FFmpeg progress is labelled muxed (audio and container overhead may be included); SVT is video-only and NVEncC enhancement is labelled as an estimate.

FPS, speed, ETA and overall progress remain stage progress, not bitrate; the bridge already sends producer diagnostics without invoking the progress parser, and resets its progress state at each stage. The bitrate panel retains the completed encode statistics through subsequent stages. Existing original tool logging is retained; the existing high-frequency SVT packet telemetry is still consumed without writing every packet to disk.

Windows CI runs the monitor audit, existing RIFE/SVT and enhancement audits, and UI startup for both binaries. Real GPU acceptance remains required for render and interpolation combinations; the synthetic audit proves origin separation and counter consistency, not actual output quality.
