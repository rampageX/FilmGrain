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

## VFR engine candidate P01-P04 (test/interpolation-vfr)

Baseline: v5.4.0, master 4d671a9d4b4a2adf8d90823d45e300ad23339cbe. The accepted distribution lock and production GUI/CLI remain untouched. The candidate must not be installed as an accepted release before hardware qualification.

### Shared mathematical contract (PTS v1)

For first displayed PTS P0, source timebase a/b, destination rate n/d, source positions are (PTS-P0)*a*n, and target positions are k*d*b. Compare as exact integers (managed BigInteger; portable C++ unsigned 128-bit limbs); calculate the model timestep only after selecting the adjacent pair. Emit targets on [left,right), never re-index irregular source frames. Existing scene guards and model endpoint constraints remain. The first frame normalizes the video-only timeline to zero; the original PTS and timebase are evidence for preserving the original audio/video offset at the caller. For the final interval use explicit positive final frame duration, then last positive display interval if duration is unavailable; single frame may use the supplied nominal period. No guessed intermediate frame timestamps. Reject unknown, duplicate or non-increasing displayed PTS instead of relabeling them.

For duration D and target n/d, output count is ceil(D*n/d), output PTS k*d/n, encoded duration count*d/n. Exact equality is impossible for an arbitrary non-grid D at a strict constant rate; the final-frame extension is less than one target period. At 69.340365 s and 60 FPS this is 4161 frames / 69.350000 s; the actual Fractal recording's decoded PTS and last duration are still required. The legacy CFR paths retain their existing counts and behavior.

### Direct worker candidate

- Explicit development opt-in: AFG_SOURCE_CLOCK=pts, AFG_FFPROBE=absolute sibling ffprobe.exe. Without opt-in (or with cfr) existing CFR cadence validation and encoding settings are unchanged.
- FFprobe reads exact source **packet** PTS, duration and timebase without full-resolution pixel decoding/transit. FFmpeg stream-copies video with copyts; its Matroska transport has millisecond timing resolution. The new fgs_dec_feed_clocked ABI verifies each packet's rounded transport PTS against the original source clock and supplies a unique nonzero timestamp token to CUVID. Display callbacks recover original metadata using that token, not decode index or rounded time. Sub-millisecond transport collisions do not merge source timestamps. Checks include packet count, display PTS order, duplicate tokens and non-discard missing presentations. Source hard failures remain hard failures; valid media with missing/non-bijective packet-to-presentation timing (e.g. some unusual AV1 superframes) needs explicit further qualification, not synthetic timestamps.
- Full-resolution data remains NVDEC -> D3D11 -> TensorRT-assisted synthesis -> native NVENC; no new CPU pixel staging. Frozen Source/ and original native exports remain unchanged; Production/native/NvdecBridge.cpp overlays the new optional ABI. Candidate requires matching managed and native binaries.
- AFG_DURATION positive limits target positions on the exact timeline and retains the next source frame needed for interpolation; zero processes full source. Existing zero-start Direct contract remains. PTS route is video-only (AFG_AUDIO=0); final shared FGS mux must use the original source origin and exact output count. Metrics source_clock_mode=pts, source_timebase, source_first_pts, source_last_pts, source_last_duration, source_last_delta, source_end_policy, source_exact_expected_frames. Legacy cfr metrics retained unchanged.
- Filtered already receives display PTS, duration and timebase through ABI v1 (GpuIpcSession.Read / RifeGpuBridge::push). It uses the same exact clock and end count, with no metadata-only probe, native decode or extra pixel transfers. Special FFmpeg host filter + real VFR execution/PTS propagation still need physical validation; no change to the host or GUI routing in this branch.

### EchoFG candidate

- Legacy indexed route unchanged. Explicit producer cadence vfr uses FFmpeg decoded-frame showinfo=checksum=0 (integer PTS / duration / input timebase) with fps_mode passthrough and copyts; no fps filter, no frame duplication/drop to a source CFR. One decoder, one generator. The producer joins metadata and unmodified Y4M frames in display order, relays bytes in bounded chunks and checks the counts and child exits. Existing CPU pixel transport is neither enlarged to another full-frame buffer nor claimed to be GPU-only.
- Private input Y4M extension: header XFGS_PTS=1:a:b, each frame FRAME XPTS=signed-int64 XDURATION=nonnegative-int64 plus newline and original payload. Output remains ordinary CFR Y4M. Source nominal rate is not used for the interpolation intervals or target-ratio gate. Output target must be positive and <=240 FPS. Unknown or invalid metadata fails, no fallback. ECHO_CLOCK records first/last and final-duration evidence; ECHO_STATS includes tail_frames.
- Existing GPU synthesis, HDR bridge, scene guard, grain-aware and bidirectional motion options are retained. FFmpeg showinfo integer duration support is required; pinned recommended FFmpeg must be used.

### Verification and handoff

- Portable clock contracts: negative origin, irregular gaps, sub-millisecond identities, rational products, single/tail duration, huge timestamps and malformed input. Windows workflow also exercises the actual producer's timed relay with test-only decoder/sink, special paths and a huge Y4M nominal rate. These tests are not GPU proofs.
- Windows candidate workflow: .github/workflows/interpolation-vfr-windows.yml; pinned worker and native builds, EchoFG formal runtime builder, exact source archive, source hashes, worker binaries and candidate SHA256 manifest. Accepted distribution lock remains untouched.
- Local FFmpeg 7.1.6 synthetic H.264 B-frame VFR: 51 input packets/frames, exact source 1/15360 clock, Matroska remux 51 packets with max rounding error 1/3000 s, showinfo + exact EchoFG clock yielded 60 frames at 60 FPS. This is transport/clock evidence, not an encoded GPU video.
- Pending real GPU qualification: actual 30/60 FPS Fractal files, ordinary CFR/VFR, flash montage, HDR, H.264/HEVC/AV1 within hardware decoder support, scene transitions, final encoded CFR duration/count, source-relative audio PTS, peak memory, throughput vs accepted baseline, Filtered real VFR and SM75/SM89. No private media checked in.

Only after internal candidate CI succeeds: hand off GUI/CLI core opt-in and selection policy, FGS metrics verification, preview/queue and runtime install, original audio/subtitles timestamp handling, hardware acceptance and official distribution lock/release to the next model. No release or master merge here.
