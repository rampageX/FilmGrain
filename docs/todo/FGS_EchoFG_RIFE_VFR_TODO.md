# EchoFG / RIFE VFR follow-up (deferred)

## 2026-12-13 physical observations (RTX 4080)

- M8Q2 main EXEs: commit 0a9930cf088d8925f5682ac166fd114d90d12ff7, Windows CI 49085341423; requires K8N4 RIFE runtime (CI 49077845840, commit f73a86ed7f18770971dbc0d512bd470f74707f4b). M8Q2 includes the J7P4 nominal-rate fix and EchoFG rational-clock fix. Use this exact pair for T600 qualification.
- User confirmed 30 FPS Mandelbrot-Zoomer recording completes with RIFE and EchoFG after the fixes. EchoFG, NVEncC AI and the better interpolation routes were visually comparable; SVP and NVEncC FRUC were less smooth on this specific rapid-zoom material. RIFE 4.10 looked slightly smoother than 4.6 on this material. These are user observations, not universal rankings or full nine-model acceptance.
- 30 FPS metadata: r_frame_rate=30/1, avg_frame_rate=7895040/263081, time_base=1/15360, duration=68.510677, nb_frames=2056. Nominal-rate selection corrected the source clock without weakening existing validation.
- 60 FPS browser recording: r_frame_rate=60/1, avg_frame_rate=14987520/266267 (56.28756 FPS), time_base=1/15360, duration=69.340365, nb_frames=3903. User reports both EchoFG and RIFE AI fail on this material. The metadata alone does not establish exactly where or why frames were missed; capture actual PTS before diagnosing. No evidence that the filtered RIFE route was specifically tested on this source.

## Deferred scope

- Do not expand this SM75/multi-model candidate to include arbitrary VFR support. User agreed to defer until T600 acceptance is complete.
- Future work: test exact presentation timestamps and variable-duration samples; investigate actual-PTS interpolation in EchoFG and RIFE Direct and existing Filtered behavior. Preserve source duration and audio/video timeline. Do not simply loosen rational or PTS validation, force CFR, or silently switch backend/CPU encoding. Keep existing CFR routes unchanged. Use both fractal zoom and ordinary/flash-montage sources for comparative acceptance.
- 2026-12-14: T600 representative Direct SDR/HDR, 4K Lite (32.489 output FPS), and T8K6 Filtered LUT (1797 output frames, exit 0, no full-resolution host transfers) completed; K6R9 scrollbar accepted. AV1 input rejected by actual SM75 hardware capability. Long-film stability not exhaustively tested. User authorized v5.4.0 release and deferred VFR to independent work. No private media or logs committed.
