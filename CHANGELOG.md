# Changelog

English · [简体中文](CHANGELOG.zh-CN.md)

## v5.10.0 — QTGMC Rust Deinterlacing (2027-01-03)

- Added QTGMC (Rust) v0.6.2 to deinterlacing, with an adjacent quick-settings dialog for Slower/Faster, 2x field rate/1x source rate and Auto/TFF/BFF. Defaults: Slower, 2x, Auto; BWDIF CUDA remains the default algorithm. Explicit QTGMC selection accepts unmarked SDR input, logs Auto field-order fallback to TFF, and does not silently substitute another deinterlacer.
- The shared FFmpeg decode -> QTGMC -> FFmpeg encode pipeline processes video before crop, resize, grading and grain; original audio/subtitles/chapters remain on the source path. Encoded previews share this route; interactive still previews retain existing display filters. HDR and exact VFR timing are not covered. The pinned standalone GPL-2.0-only CLI is bundled with notices and matching upstream source and locked Cargo dependencies in the companion source asset.
- Maintainer accepted 0A2BEBB3 (Windows CI 53329071766: both UI editions, quick settings and task-state round trip, production CPU routes, PAL TFF/BFF 50p/25p, nonzero preview cut, SAR, explicit BT.601, 10-bit and AC-3 packet hash, cancellation). On i5-13600K / RTX 4080, 1080p25 -> 50p HEVC Main10 QTGMC pipe measured 68.07 / 176.60 fps (Slower/Faster), with whole task times 7.743 / 3.103 s; representative DVD picture quality was accepted. Results apply to those tested clips and settings.

## v5.9.3 — Interpolation Compatibility and RIFE Cache (2027-01-01)

- RIFE AI: persistent TensorRT engine cache across jobs and compatible inputs/resolutions; retain actual compatibility keys and per-task validation. Expanded MPEG-2/VP9 routing through Special FFmpeg where supported, preserve VFR and signed preview preroll, and clean only task-owned temporary work.
- Shared interpolation: preserve signed MP4/MOV/M4V edit-list preroll and keyframe identity; bounded cleanup retries for registered task files/directories; no deletion of persistent caches, user media or other jobs. OpenSVPFlow and MVUtensils do not persist BestSource indices for ephemeral preview sources.
- NVEncC AI: preserve the nominal integer 2–8x planning rational and actual irregular timestamps. OpenSVPFlow uses actual source PTS and native interpolation phases for genuine VFR, retaining the CFR fast path. VFR streaming HDR→SDR Y4M remains unavailable; other hardware and format gates remain unchanged.
- EchoFG / OccFGv3: actual conversion of explicitly signaled supported non-BT.709 P8 SDR to BT.709 limited-range; not a metadata relabel. Existing P8 and hardware requirements remain.
- Audio: Follow Container / Smart Copy convert packetized DVD/Blu-ray LPCM to AAC for MKV; Copy All explicitly rejects incompatible tracks rather than silently transcoding.
- Maintainer accepted RIFE 363DE857 (Windows CI 52988450001) and compatibility candidate E71096FF (Windows CI 53065045504). Preserve the exact accepted managed RIFE DLL, native dependencies and MVUtensils runtime. No new NVEncC FRUC engine changes or broader device qualification claimed.

## v5.9.2 — OccFGv3 Interpolation (2026-12-31)

- Replaced OccFGv2 with the standalone OccFGv3 engine from MPCVR-Plus 3.9 (pinned commit `22e9ecfc`). Independent D3D11 synthesis, optional driver-based NVOF coarse motion, 64 shaders, existing scene protection, SDR/PQ/HLG transport and exact CFR/VFR clocks; EchoFG and all other interpolation engines are unchanged. Existing saved selections and the legacy CLI alias continue to work.
- Maintainer accepted `A23EBF9F` on RTX 4080 (Windows CI 52964373650: both EXEs, all shaders, WARP SDR/PQ/HLG/VFR synthesis, native transport, old preset migration and runtime integrity). On one 60-second 1080p SDR clip, OccFGv3 at 60 fps completed in 19.447 s; at 72000/1001 fps it completed in 20.386 s versus VFG Medium at 22.530 s. NVOF and final output timestamp validation passed.
- Visual acceptance: better than v2 on the tested material, with good fast fisheye motion, panning and flashes; VFG still handled complex thin-object occlusion better. Bidirectional estimation took 21.307 s at the same target rate and looked worse on the tested shot, so unidirectional remains recommended and the default is unchanged. No physical HDR, 4K, T600 or broader hardware qualification is claimed. Exact accepted runtime hashes and full corresponding source accompany the release.

## v5.9.1 — MVUtensils Timeline and Grain Compatibility (2026-12-31)

- Fixed MVUtensils false CFR rejections caused by actual decoded timestamps and stream-copy preview boundaries. Genuine VFR is scheduled on the target CFR timeline with the native motion synthesis engine; restoration without interpolation samples the nominal CFR timeline. Ambiguous clocks still fail explicitly.
- Fixed private VapourSynth APPDATA propagation through the SVT-AV1 metadata grain wrapper (existing grain tables and built-in presets), and ensured a new custom output directory exists.
- Reordered the eight interpolation choices: OpenSVPFlow, MVUtensils, OccFGv2, EchoFG, RIFE AI, NVEncC AI, FRUC Vulkan, NVEncC FRUC. Original labels, saved engine IDs, and processing settings are unchanged.
- Maintainer accepted EF2F191D; Windows CI 52893752531 passed 46 actual CPU routes and six NVENC planning cases, including VFR, CFR preview/full-file boundaries and SVT-AV1 grain modes. The accepted native MVUtensils DLL and corresponding source are unchanged.

## v5.9.0 — MVUtensils Motion Processing (2026-12-31)

- Added MVUtensils · HDR, an independent CPU motion-processing engine in Interpolation with its own six-page advanced/quick settings. Disable Interpolate inside the module to retain the source frame rate while processing temporal Degrain, FFT or vector stabilization, and FlowBlur independently or together; includes FlowFPS, integer 1–8x FlowInter, motion analysis controls and seven SDR diagnostic outputs.
- Reuses the shared VapourSynth R82 / BestSource R21 runtime and existing Y4M encoding consumers; the pinned standalone MVUtensils plugin and static FFTW dependencies have matching GPL corresponding sources and licenses. Supports progressive CFR and compatible SDR, PQ and HLG routes, including native 8/10/12-bit analysis with explicit 12-to-10-bit encoder transport; irregular VFR is rejected explicitly, and interlaced bypass is retained. Existing interpolation engines and Video Enhancement remain separate.
- Fixed HDR advanced settings help text clipping and repaint/layout overlap when switching HDR input handling modes.
- Maintainer accepted B05893B3 (Windows CI 52784350066: both editions, native graph, real x264/x265/SVT-AV1-Tritium CPU routes, SDR/PQ/HLG color signaling, timestamps and copied audio). RTX 4080 / driver 617.14 real-machine HEVC/AV1 2x and H.264 restoration passed; the 1080p25 SDR clip (497 frames) produced 994/497 frames with exact audio-packet hashes and user-confirmed motion, restoration and UI. Measured encoder-stage 158.42 / 22.15 fps on the tested clip and settings; combined restoration is CPU intensive. HDR on physical NVIDIA hardware and other combinations are not claimed as real-machine qualified.

## v5.8.2 — ProRes 4444 Grain Preview (2026-12-29)

- Fixed GPU advanced preview for ProRes 4444 Grain Plates, including FGG Simulation and Color4444: short, regular 4:4:4 plates now use the existing bounded loop seek instead of repeatedly decoding the plate up to the source video's timestamp.
- The first frame and timeline seeks share the same loop period; the existing ProRes 422 path, timeline checks and production encoding are unchanged.
- Maintainer accepted 284FE25F on RTX 4080; Windows candidate CI 52519634998 passed both EXE builds, pixel-format gate and UI startup checks.

## v5.8.1 — Binary Pipe Reliability and SDR Preview (2026-12-29)

- Hardened the common two- and three-process binary streaming executor: suppress the redirected-stdin UTF-8 BOM before process startup and close the binary streams directly, preserving streamed bytes.
- Monitor every process and copy operation concurrently. Upstream or downstream errors terminate the remaining processes and report the failing stage and exit status instead of waiting indefinitely. Existing encoding and interpolation algorithms are unchanged.
- Aligned missing or unspecified SDR preview matrix handling with the existing BT.709 default; retain explicitly tagged BT.601 (PAL/NTSC), without inferring the missing matrix from SD dimensions.
- Maintainer accepted CDA40FA7; Windows candidate CI 52442657036 passed both editions, byte-exact pipe fixtures, decoder/producer/encoder failure injection, SD color-matrix checks and native Deblock regression tests.

## v5.8.0 — Grid and Neural Deblock (2026-12-29)

- Added Grid Deblock and Neural Deblock from MPCVR-Plus 3.8 to the independent SDR Video Enhancement module. Off remains the default; Standard retains the original NVEncC deblock and existing settings. Grid and Neural offer five strength levels (default 3).
- The native D3D11 compute worker uses the upstream embedded neural weights (60,832 weights), protects real lines and streams decoded frames before enhancement filters without a lossy intermediate. GPU failure is reported explicitly; no silent algorithm fallback.
- Fixed the MPEG-2 raw NUT relay, cancellation handling and missing TrueHDR preview information in the dark Compact window.
- HDR input retains the original direct HDR-to-SDR entry; the main encoding pipeline and existing interpolation engines are unchanged. Interlaced input cannot enable AI interpolation.
- Maintainer accepted 55478AFF on RTX 4080, including standalone and combined enhancement filters. Windows candidate CI 52438012092 passed both editions and native reference tests. T600 Video Enhancement was unavailable; no compatibility or throughput claim is made. Corresponding GPL source is supplied separately.

## v5.7.2 — LUT and FGG Film Stock Integration (2026-12-26)

- The LUT Workshop now supports fuzzy search with multiple keywords in any order; film/grain integration retains exact stock identities, verified aliases and explicitly marked approximate mappings to avoid mismatching emulsions.
- Added a recommended grain entry from the LUT interface. It displays matching MOV files found under the scanned Grain root directory; grain is enabled only by an explicit selection, without automatically replacing the current grain or changing its strength.
- Equally supports FGG Classic and Simulation grayscale and color Color4444 plates; accepts older MOV files with some optional naming fields omitted, excluding Alpha and unfinished files.
- Added a dark-themed film stock catalog via `[?]`, directly synchronized with the 57 stocks, BW/C and negative/reversal classifications, and engine support in FGG v2.5.1; the catalog is available even when no recommendation exists.
- Recognizes explicit Spektrafilm 1-LUT bundle metadata. Recommendations do not change color conversion, GPU routes, the encoding core or external dependencies.
- User confirmed real-machine acceptance of 5EB8073F and authorized release directly after correcting the catalog-description layout; Windows CI 51956191299 passed both entry points and stock-mapping regression tests.

## v5.7.1 — Preview Frame Selection and HDR→SDR Fixes (2026-12-26)

- Unified video preview frame selection: click the timeline to seek directly, drag to seek continuously, and use the left/right arrow keys for frame-by-frame adjustment once the slider has focus. Applies to the LUT Workshop, grain preview/Workshop, video enhancement, independent Advanced GPU Preview and other interfaces; VFR steps use the known nominal frame rate and do not claim exact PTS frame stepping.
- The Grain Workshop grain-model and target-video timelines respond independently to arrow keys, retain slider focus during GPU preview and coalesce successive frame selection requests. Original and grained images are replaced simultaneously once the new frame is fully ready; no deliberate clearing, avoiding black flashes when changing frames or adjusting grain strength.
- Fixed the incorrect prerequisite requiring a film border for advanced HDR→SDR GPU preview. Existing tone mapping is available without borders, LUTs or scanned grain; the first frame and subsequent frame selections use the same filter while retaining selected border-combination and color-capability restrictions.
- Encoding core, interpolation engines and external dependencies unchanged.
- User confirmed final real-machine UI acceptance of 42ED27C2 and authorized release; Windows CI 51909347938 passed both entry points' regression tests, and independent GPU preview native single-frame stepping CI 51905632032 passed.

## v5.7.0 — OccFGv2 Independent Interpolation Engine (2026-12-26)

- Added the independent D3D11 OccFGv2 · HDR interpolation engine ahead of EchoFG; retained existing EchoFG and saved presets. Ported occlusion detection and compositing algorithms from MPCVR-Plus 3.6 and retained FGS motion analysis, scene-cut protection, HDR/SDR and precise CFR/VFR timing.
- In real-machine RTX 4080 A/B testing, the user confirmed better spectator head/hand edges and occlusion handling in a lateral-panning Rammstein clip; not a universal quality or performance guarantee. Supports shared scene-cut, bidirectional motion and grain-resistant motion analysis options; OccFGv2 automatically selects the compositing analysis scale.
- The independent runtime directly reuses accepted Windows CI binaries and shaders, adding about 1.4 MiB unpacked. Corresponding source and GPL/MIT licenses are provided with the release; insufficient capabilities produce an error without silently switching engines.
- Corrected the SVT-AV1 border button message to “SVT-AV1 is not yet available”; border feature eligibility unchanged.
- User confirmed 2791FA9F UI and real-machine encoding acceptance and authorized release; Windows CI 51878085430 passed both entry points, engine contracts and UI regression tests. T600 has not yet undergone real-machine acceptance.

## v5.6.3 — SVT Detection and Configuration UI Fixes (2026-12-23)

- Fixed the special FFmpeg configuration page incorrectly identifying older SVT-AV1-HDR as Tritium; actual encoder and automatic Film Grain detection results are displayed separately.
- SVT / x265 output filenames no longer include HIGH10; x264 uses the H10 suffix when 10-bit is enabled.
- Adjusted spacing between path configuration entries and detection information so the bottom explanations are not obscured.

## v5.6.2 — Advanced Encoding Settings Layout and Dropdown Improvements (2026-12-22)

- Split AV1 NVENC and SVT-AV1-Tritium advanced settings into separate pages, with SVT-AV1 immediately after AV1; reused OpenSVPFlow control dimensions and row spacing, with 14 parameters on the left and actual encoding parameters on the right, without scrolling. Each page restores its own defaults.
- AV1 / SVT-AV1 / HEVC / H264 expanded dropdown widths follow their controls; only Encoder Tuning on the dedicated SVT-AV1 advanced page uses 150%. All quick popups use matching widths.
- User confirmed 3A4CA737 UI acceptance and authorized release; Windows CI 51020515808 passed 31 advanced-page and 11 SVT quick-popup native dropdown width checks for both entry points, plus other UI regressions. Encoding core, parameters, filters and external dependencies unchanged.

## v5.6.1 — Runtime Monitoring Data Source Fix (2026-12-22)

- Unified runtime monitoring data sources: only final encoding processes update bitrate, output size and graphs, excluding intermediate FFV1 rendering, multipass analysis, raw video pipes, subsequent grain injection and remuxing; fixes anomalous bitrates in some Digital Grain, FGSIM and interpolation combinations.
- FFmpeg statistics are calculated from the same complete progress block; clock rollback and counter resets are resampled independently, missing feedback displays “—”, and genuinely high bitrates remain unrestricted. Retained SVT video-only packets, RIFE Direct, NVEncC video enhancement estimates and existing stage progress.
- User confirmed the B0EB3D8B real-machine monitoring fix and authorized release; Windows CI 50983155549 passed 17 monitoring regressions per entry point, RIFE/SVT, video enhancement and UI checks. Encoding parameters, filters, GPU routes and external dependencies unchanged.

## v5.6.0 — Video Enhancement Module (2026-12-22)

- Expanded standalone SDR→TrueHDR into a video enhancement module supporting SDR preservation or conversion to HDR10, HEVC/AV1 10-bit, MKV/MP4, CQ/VBR and advanced encoding options; main encoding chain, old TrueHDR CLI and HDR→SDR routes unchanged.
- RTX VSR defaults to Auto: Streaming Ultra (23) at native resolution and VSR (4) for upscaling; other VSR modes, Deblock, CAS and libplacebo Deband without added grain are selectable. AI 2× can be combined with spatial filters and TrueHDR; interlaced SDR automatically uses CUDA YADIF Bob 2× without additional AI interpolation.
- Same-frame preview supports slider comparison, side-by-side, synchronized zoom and 1:1, and 10-second trial encoding; reuses decoded originals, retains NVEncC native 16-bit 4:4:4 enhancement preview and fixes Y4M range parameters and green display.
- Runtime monitoring uses progress, speed, ETA, position and estimated video bitrate graphs from the final NVEncC encoder, excluding raw AI interpolation NUT statistics; corrected button heights and advanced encoding layout.
- RTX 4080 / NVEncC 9.44 real-machine acceptance: output verification passed for AI 2× + VSR4 + TrueHDR + HEVC and AV1 4K60 routes; 720p SDR VFR → AV1 4K60 measured 103.72 fps (only the tested material and settings). User confirmed D6EB6D3B and authorized release; Windows CI 50960828036 passed both entry points, preview parameters, combinations and monitoring regressions.

## v5.5.7 — SVT-AV1-Tritium and RIFE Runtime Monitoring (2026-12-20)

- CPU AV1 migrated to SVT-AV1-Tritium (special FFmpeg Master, Tritium df7cd89); supports the old SVT-AV1-HDR's supported parameters, retains existing HDR and Film Grain workflows and FGS defaults; Stable FFmpeg remains the official build.
- Added FGS Grain Hunter tuning, Encoder Tuning and advanced options including Daala, automatic Film Grain analysis, FGS Seed/Multiplier, scene detection, Min Keyint, Auto Tiling and Low Memory; HandBrake tuning links to VQ; corrected dark borders and layout in parameter preview. GPL mc-denoise, which is not compiled in, is not exposed.
- Fixed truncation of fractional SVT CRF by the FFmpeg integer option, supports 0.25 steps and verifies the actual applied value; live SVT bitrate is measured using video-only packets.
- RIFE shows warm-up and actual video processing time separately; Direct live bitrate uses the completed encoding clock and bytes of the video-only temporary TS/IVF stream (including lightweight video encapsulation overhead but excluding audio); final audio muxing does not overwrite statistics. Filtered retains its original statistics route. RIFE Worker, EchoFG and other accepted GPU routes unchanged.
- User confirmed the 0BAAEBD0 accepted build and authorized formal release; Windows CI 50590839365 passed both entry point builds, SVT parameters, CRF, monitoring timing and bitrate, and UI startup regressions.

## v5.5.6 — LUT Gallery Original Comparison and Incremental Previews (2026-12-20)

- The first cell on each LUT Gallery page always displays the untreated reference original, followed by up to 23 LUTs; All LUTs, Recent and Favorites behave consistently. The original can be viewed enlarged and is excluded from favorites, recent history and LUT counts.
- When updating preview images, missing or outdated previews are built/refreshed according to source LUT, current reference image and preview JPG modification times, retaining unchanged valid thumbnails. A same-name replacement LUT with a newer modification time no longer requires clearing the gallery cache.
- User accepted F8DC386A and confirmed release; Windows CI 50578548509 passed both entry point builds, gallery paging and compatibility, incremental preview updates and startup checks. Encoding core and external dependencies unchanged.

## v5.5.5 — Subtitle Burning and GPU Borders (2026-12-19)

- For progressive SDR BT.709 TV-range material, HEVC / H.264 NVENC extend the subtitle-burning GPU-border route to Classic Overlay and Expand Canvas, compatible with supported Grain Plate or disabled grain, Resize/Crop, color correction and CPU LUT combinations.
- Crop and libass subtitle burning are completed before borders, with the grain route downloading and re-uploading images only at this boundary; reused S4 Vulkan/libplacebo → CUDA compositing, retaining P010 for HEVC and converting to NV12 on GPU for H.264. Logs identify CPU subtitles and GPU borders; original HDR, interpolation and accepted combination safeguards remain.
- User passed the 84934154 real-machine test and confirmed release; Windows CI 50504289937 passed both entry point builds, existing S4 border regression and new subtitle graph ordering checks. Dependencies unchanged.

## v5.5.4 — Two Main UI Tabs (2026-12-19)

- Classic / Compact main UI now has Encoding Settings and Runtime Monitoring tabs sharing the input file list, video information and encoding actions, reducing main window height and enlarging border preview.
- Runtime Monitoring dynamically lists all Windows physical engines of the current GPU, retaining CPU, GPU, RAM, VRAM and live bitrate statistics; the task log spans two columns and supports wheel and keyboard navigation.
- Automatically switches tabs only when the first task actually starts, not if preflight rejects or is canceled; users can freely switch while encoding. Fixed null references in log painting, lingering column lines and wheel response after Compact hides its scrollbar, retaining dark theme and native fast painting.
- User confirmed final D510B9 test; Classic / Compact Windows CI 50346789157 all green. Encoding core and external dependencies unchanged.

## v5.5.3 — GPU Zero-Copy II (2026-12-18)

- GPU Zero-Copy II: direct same-bit-depth NVDEC → NVENC hardware decode/encode in ordinary routes; compatible HDR→SDR graphs use Vulkan/CUDA interoperability and fuse host round-trips between same-bit-depth Vulkan filters. GPU paths are probed according to actual source, filters and hardware encoder capabilities, retaining original signals, encoding settings and accepted independent routes.
- Switching Special FFmpeg retains the original 1 ms MKV time base; 8-bit bit-depth conversions without proven pixel equivalence and ineligible graphs retain the original hardware encoding route, without automatic software fallback.
- RTX 4080 real-machine A/B: first round 9/9 and second round 6/6 successful encodes; second round enabled optimization for five groups and retained the original route for one. Frame count, PTS, color and audio information matched, with identical pre-encode pixel hashes for the first 12 frames of every group. Second-round encoding-stage throughput for 4K HDR→SDR + Resize, AV1 and HEVC was approximately +142%, +25% and +16%, respectively; short-sample eligibility overhead and HLG fluctuation are not promised gains.
- Classic/Compact Windows CI 50289104889 all green; retains accepted RIFE/EchoFG and existing dependencies, without new user configuration options.

## v5.5.2 — Media Compatibility (2026-12-17)

- Supports unchanged copying of one embedded PNG/MJPEG cover in verified ordinary SDR single-input MP4 encoding graphs: X264, non-interlaced direct H.264/HEVC NVENC graphs and supported direct AV1 NVENC muxing graphs. Main video parameters, audio tracks, chapters and original timeline strategy unchanged.
- Direct FFmpeg stages recognize specified H.264/HEVC NAL damage diagnostics; successful exit still explicitly displays a completion warning and retains the result, while nonzero exit and existing failure cleanup/retention strategies remain unchanged. No NAL bitstream repair is performed.
- RTX 4080 cover A/B passed 44 encodes, preserved all 16/16 cover packet hashes, and matched 22/22 main video compressed packet hashes and timestamps; six real-machine NAL warning cases passed. Classic/Compact Windows CI 50035178331 all green.
- PTS/DTS monotonicity protection, NVDEC buffers, AV1 IVF clock, other special data tracks and lossless remux remain unchanged for now; see dedicated TODO.

## v5.5.1 — AV1 NVENC Advanced Encoding Parameters (2026-12-16)

- AV1 NVENC exposes B-frames, B-reference, Lookahead, Spatial AQ and Temporal AQ; default encoding behavior unchanged. Quick and full advanced settings share existing themed controls; UHQ retains automatic frame structure, Lookahead and TAQ, with separate persistent FAST / STD manual settings. FFmpeg / RIFE share encoding parameters.

## v5.5.0 — RIFE / EchoFG VFR Interpolation (2026-12-14)

- RIFE AI · HDR and EchoFG · HDR now officially support VFR interpolation based on actual display PTS, producing CFR at a target rational frame rate. RIFE retains the original fast route for material proven CFR by the complete compressed-packet clock; non-CFR calculations use real display intervals rather than rearranging the timeline by average frame rate.
- Preserves original video/audio relative timelines and actual final-frame duration; adds final frame-count and compressed-video CFR grid checks. RIFE Direct remains GPU-resident and fixes AVC/HEVC decoded-picture identity binding; EchoFG HDR→SDR reuses the timed tone mapping pipeline without generating intermediate HDR working files.
- Encoding preview, queue cancellation and retries, and Classic/Compact share the core; AV1 admission follows actual device capability without automatic software fallback. Interpolation engines/runtimes reuse fixed hashes accepted on real hardware.
- RTX 4080 16/16 and T600 8/8 (including targeted HDR retests), both UIs passed. Both engines output 4161 frames / 69.35 s from the original Fractal 60 FPS VFR recording; this round does not evaluate speed or claim verification of all formats, models or long-video combinations.
- Older RIFE environments require a Worker update via check/repair in Advanced Settings; upstream models and TensorRT versions unchanged. Stable FFmpeg remains the official build; special graphs use existing Master/Nightly.

## v5.4.0 — RIFE Multiple Models and T600 Compatibility (2026-12-14)

- RIFE AI · HDR supports nine FP16 models (default 4.6), automatically detects SM75/SM89 and installs pinned TensorRT 10.14.1.48 as needed. Representative T600 H.264/HEVC SDR, HDR, 4K Lite and LUT Filtered routes tested on real hardware; AV1 hardware decoding/encoding is still rejected according to device capability, without silent downgrade.
- Fixed rational clock selection and multiplier parsing when nominal and average frame rates differ in RIFE / EchoFG; retains existing PTS and hardware admission safeguards. Arbitrary VFR support remains a separate TODO.
- Fixed false rejections caused by RIFE Filtered GPU Bridge process image path aliases; switched to Windows file identity verification without relaxing security checks.
- Restored full session logs from startup to exit, retaining separate task logs; fixed white scrollbars appearing when dragging the Compact window during log warm-up/refresh.
- Classic / Compact Windows CI and representative real-machine acceptance passed; no claim that all model combinations or long-video stability have been verified.

## v5.3.5 — RIFE Runtime Installation and AV1 Cut Fix (2026-12-13)

- RIFE AI advanced settings add online download/install, offline install, integrity checks and repair; when the runtime is missing, selecting “Install Now” directly opens this UI. Retains accepted SM89 Worker and pinned version; downloads only necessary TensorRT files without bundling the runtime.
- Fixed lossless cutting of some AV1 material where the muxer removed non-picture OBUs such as Temporal Delimiter, causing keyframe-match failure; retains keyframe PTS, encoded data integrity and DTS timeline protection.
- Classic / Compact dual entry point builds, Windows CI and user real-machine installation, popup and cutting acceptance passed. T600/SM75 and DirectML remain disabled.

## v5.3.4 — Grain Workshop Drag and Drop (2026-12-13)

- Grain Workshop: analysis and independent preview material support dragging and dropping a single video file from Explorer, retaining the existing browse entry, unsaved grain-table protection and busy-state restriction.
- Classic / Compact share interaction logic; Windows dual entry point builds and Workshop UI regression passed, as did user real-machine drag-and-drop acceptance. Grain extraction, GPU preview, encoding core and dependencies unchanged.

## v5.3.3 — RIFE and Grain Table Interaction Fixes (2026-12-13)

- RIFE: fixed advanced settings shortcut errors; reordered the interpolation menu while retaining original preset storage IDs; displays Warm Up, Direct FPS, Speed and ETA.
- Fixed white flashes in dark file lists and the log area during RIFE background preparation; native painting remains enabled while queue editing is locked.
- Special FFmpeg configuration refresh uses the same rife_gpu and fgs_hdr_static filter help detection as production admission, and retains SVT-AV1-HDR and Host Copy detection; filter presence is not used as a substitute for actual overlay_vulkan timestamp-fix testing.
- Grain Table: Workshop first, others sorted by name; shows actual coverage and risks of Full / Loop / Model and restricts Advanced Preview random selection/end ranges.
- Fixed RIFE zero-second preview when initial video keyframe PTS is later than the container start, preserving DTS/PTS, lossless crop and compressed packet hash protection.
- V9H2 and preceding N6T3 passed user acceptance; RIFE Worker unchanged.

## v5.3.2 — Interim Audit Stability Fixes (2026-12-13)

- Fixed AV1 / CPU output staging, no-overwrite commits and finished-product protection on failure/cancellation.
- Separated clip preview and full-video state; releases grain Workshop temporary-table binding only after actual consumption and successful commit.
- Fixed H.264 NVENC automatic VBR tiers, interpolation multiplier filtering and same-volume disk space peak estimation.
- Classic / Compact: fixed queue history, final item elapsed time, CPU warning and reset notification; moved lengthy RIFE preparation to the background and reuses dependency validation for the same queue.
- Fixed missing pinned dependencies in manual border and EchoFG packaging workflows. RIFE Worker and accepted hardware scope unchanged.
- User accepted A7K9 test build; formal package rebuilt by Windows runner.

## v5.3.1 — TrueHDR Static Metadata Improvements (2026-12-12)

- SDR → TrueHDR: adds default MaxCLL 1000 and MaxFALL 300 static metadata to HEVC / AV1 output (not measured values), without changing color conversion, peak settings or HDR preservation routes.

- HEVC real-machine MediaInfo verification passed; HEVC / AV1 parameter contracts, old FRUC / NVEncC AI / Bilateral regressions and dedicated Windows CI passed. RIFE Worker unchanged.

## v5.3.0 — RIFE GPU Interpolation (2026-12-12)

- Added RIFE 4.6 TensorRT GPU interpolation, with Direct / Filtered routes integrated into HEVC, H.264 and AV1 NVENC encoding parameters, preview and queue.
- Supports accepted SDR, PQ/HLG preservation, HDR→SDR and compatible filter combinations; AV1 Grain Workshop uses reference-slot-aware metadata writing, applying strength once without additional pixel encoding.
- Fixed the inconsistency between Classic / Compact RIFE HDR AUTO display and the actual route.
- RTX 4080 / SM89 real-machine 28 PASS / 1 N/A / 0 FAIL, with HDR AUTO passing on both UIs. T600/SM75 and other GPU architectures deferred.
- Optional _RifeSetup reuses accepted Worker, without bundling the original upstream portable distribution, TensorRT or special FFmpeg; Stable FFmpeg remains the official build.

## v5.2.22 — Popup Theme Consistency Fix (2026-12-11)

- Fixed colors of common confirmation, information, warning and error dialogs in Classic / Compact to follow the current FGS theme, including nested windows and title bars.
- Retained dark first paint and white-flash prevention; fixed restoration of light theme in settings windows and tabs.
- Windows UI regressions for both entry points and user real-machine acceptance passed.

## v5.2.21 — Compact Log Scrollbar Fix (2026-12-11)

- Fixed white scrollbar reappearance in the Compact main task log when moving, enlarging or shrinking the window, retaining original scrolling and automatic positioning.
- Windows UI regressions for both entry points, 12 consecutive move/resize tests and user real-machine acceptance passed.

## v5.2.20 — Restore Original OpenSVPFlow Runtime Mechanism (2026-12-10)

- Reverted full OpenSVPFlow portability introduced in v5.2.18, restoring v5.2.17 Python/VapourSynth virtual environment initialization, maintenance and execution, and original Windows release build process.
- Retains accepted v5.2.19 LUT and Border Workshop layouts. Existing releases and corresponding third-party source attachments remain unchanged.

## v5.2.19 — LUT and Border Workshop Layout Improvements (2026-12-10)

- LUT Workshop Color Correction page uses four equal-width columns and unified button heights/alignment; rearranged Export LUT, Reset, Import .cube, Reset All and Original Comparison entries, retaining original operations on other pages.
- Border Workshop unifies mode, time seeking and asset management control sizes, enlarges fonts and fixes white background of disabled X/Y composition inputs in Expand Canvas.
- Classic / Compact share the changes; special Windows dual-UI CI and user real-machine acceptance passed. Encoding, grading, borders and OpenSVPFlow processing unchanged.
- Stable continues to use separate corresponding third-party source attachments without duplicating large OpenSVPFlow source inside the runtime package.

## v5.2.18 — Fully Portable OpenSVPFlow (2026-12-10)

- Fully portable OpenSVPFlow · HDR runtime: independent bundled Python, VapourSynth R82, BestSource R21 and application-local CRT; no initialization, Python installation or online environment reconstruction required.
- Updates and rollbacks maintain only portable plugins; offline verification paths after rebuilding, migration and updates adjusted together.
- Classic / Compact share the runtime. T600 SDR/PQ/HLG, CPU10/GPU16 and special-character directory migration acceptance passed; pinned source rebuild, corresponding source/license archive and complete offline packaging Windows CI passed.

## v5.2.17 — Window Coordination and Extracted Grain Protection (2026-12-10)

- Fixed minimization of modal child windows such as Grain Workshop, LUT Gallery and Color Correction not matching the main window; restoration preserves original state and modality.
- Grain Workshop adds unsaved extraction-result protection: when closing Workshop, extracting again, changing input, importing another table or applying to current task, prompts to save the full original table, discard or cancel (default). Failed/canceled saving does not lose the original; exporting derived tables alone is not considered saving the full original.
- Organized preset Grain Tables and updated homepage screenshots, retaining user-submitted resource directories and filenames.
- Classic / Compact share fixes. Both features passed Windows dedicated dual-UI CI and user real-machine acceptance; grain analyzers and encoding algorithms unchanged.

## v5.2.16 — Grain Workshop Extraction Progress and Temporary Directory (2026-12-09)

- Grain Workshop adds live extraction progress: percentage, actual pipeline throughput fps, elapsed time, ETA and estimated completion time. Displayed below the table information on the right, only during extraction; scene detection estimates separately, without fabricated ETA for unknown duration or finalization.
- Extraction working directory follows FGS temporary directory configuration (analysis material directory, system temporary directory or custom directory), retaining independent random subdirectories and automatic cleanup.
- Fixed overlapping Save Mode explanation text due to insufficient space.
- Classic / Compact share changes. Windows dual-UI builds, layout and progress/directory contract checks passed; user confirmed 4K live extraction interface. Grain analyzers, extraction algorithm and encoding core unchanged.

## v5.2.15 — EchoFG Grain Resistance and Bidirectional Motion Estimation (2026-12-09)

- EchoFG · HDR adds two independent advanced options: grain-resistant motion analysis (Fixed5) and full bidirectional motion estimation. Both disabled by default to preserve original unidirectional algorithm and existing settings.
- Grain resistance affects only motion-analysis luma and does not blur the original composited image; bidirectional mode calculates the reverse motion field independently and can improve some occlusions/details at added computational cost. Select per material; no universal quality improvement promised.
- Classic / Compact share configuration, presets, task core and unified native runtime; no new external dependencies.
- RTX 4080 acceptance: 12 SDR/PQ/HLG groups with four combinations matched the research build pixel-for-pixel across 732 frames; seven actual H.264, HEVC and AV1 NVENC encodes passed, including audio packet, timeline and color-tag validation. T600 completed research-build compatibility testing.
- EchoFG heavy-grain motion estimation project concluded, with unused experimental routes archived; reusable regression tests retained.

## v5.2.14 — Grain Workshop Cold Startup Painting Fix (2026-12-08)

- Fixed Grain Workshop white flash on cold startup, particularly with 4K input.
- Fixed the flicker where the window border appeared before the client area, briefly revealing the main window; now displays the complete window after first paint.
- Classic / Compact share the fix; dual-UI Windows CI and user visual acceptance passed. Grain algorithm, GPU preview and encoding workflow unchanged.

## v5.2.13 — AV1 Fast Detection and Grain Workshop Temporary Tables (2026-12-08)

- Optimized AV1 grain information detection. After a video is dropped in, a time-limited background sample examines packets near the beginning. AV1 no-reencode processing remains available when sampling is inconclusive.
- Grain Workshop “Apply” generates a temporary TBL specific to the current task. Retained for retries when queued, failed or canceled, cleaned after success or queue removal. Startup reclaims abnormal-exit remnants. “Save Grain…” adds to the permanent library; imported original tables remain read-only.
- Stable and source both provide MSYS2 UCRT64 analyzer build scripts supporting the supplied pinned source or independently modified source.

## v5.2.12 — Grain Workshop (2026-12-08)

- Added Grain Workshop: extracts or imports standard TBL from video, supports scene detection, independent analysis/preview times, full table saving, dynamic loop and single-model style transfer; strength is written once to a normal reusable grain table, which can be saved to the Workshop library or applied to the current AV1 task.
- Real-time GPU original/grained preview offers side-by-side, grain-only, original-only and slider comparisons (default slider); supports 1:1 panning, random time, automatic refresh, remembered window position and size. Interlaced material first uses BWDIF at single frame rate to retain analysis timeline; main encoding deinterlacing strategy unchanged.
- Classic / Compact share Workshop and encoding core; hovering Grain Table dropdown shows full paths. Stable bundles pinned SvtFgEssential and SvtScdEssential analyzers, corresponding source, full licenses and SHA256 manifest, without dependence on test tool directories.
- Passed real CFR/VFR, TFF/BFF, large-table, dual-UI and AV1 encoding regressions; user confirmed 1080p AV1 NVENC dynamic grain transfer and MKV muxing success. Normal SVT Random Access dynamic tables do not promise exact reconstruction frame by frame; reference-frame-aware writer remains research, not a formal dependency.

## v5.2.11 — MKV Muxing and Long Filename Fixes (2026-12-06)

- Fixed MKV muxing timestamp rollback with multiple audio tracks and sparse soft subtitles. FFmpeg reads subtitles to be copied independently, muxing according to original timeline while retaining source audio and subtitles. AV1 restores original B-frame settings.
- All encoding routes, TrueHDR, HDR→SDR and encoding preview share long-filename protection. Overlong generated filenames are automatically shortened with distinguishing suffixes. SVT Grain Table results are named in the final output directory, prioritizing CRF, LUT, color grading and grain tags.
- Preset Manager supports double-clicking to apply presets. Stable ZIP provides both Classic and Compact.

## v5.2.10 — Compact Grain Table UI Fix (2026-12-06)

- Compact's existing Grain Table row aligns title, dropdown, refresh and resolution filter controls.
- Expanded list narrows to row width and scrollbar follows the dark theme. Refresh button is square and matches the dropdown's height and top/bottom edges.
- Stable ZIP provides both Classic and Compact.

## v5.2.09 — Dual UI Theme and Layout Fixes (2026-12-06)

- Fixed black background in Classic and Compact encoding status area under light theme; bitrate graph colors adjusted accordingly.
- FFmpeg Details windows in both builds automatically wrap and grow with text length to fully show paths and versions.
- Classic top uses a single-line technical explanation, encoding status aligns at the top, Q feedback moves before encoding settings, and total queue time moves to the last row.

## v5.2.08 — Compact Task Area Layout (2026-12-05)

- Widened Compact task log, realigned encoding status and interval bitrate graph; Q feedback moved to the first status row.
- Total queue time and completion state displayed on one line at the bottom of encoding status.

## v5.2.07 — Unified Classic / Compact Dual UI Release (2026-12-05)

- The same Stable ZIP provides Classic and Compact entry points, sharing the encoding core, GPU preview component, settings and resources.
- Each UI independently remembers main window position, size and maximized state; retains single-instance protection.
- Compact adds composited real-video border thumbnails, compact layout and restoration improvements; both interfaces copy complete logs.
- Fixed TS preview encoding start for offset timestamps.
- Fixed Compact task log edge scrollbar white flash and bitrate-graph border ghosting during window resize.

## v5.2.06 — Completed Output Protection and Phase Closure (2026-12-05)

**This development and acceptance round is formally complete.** v5.2.06 includes three fixes after interim code review; user has confirmed the test build passed.

- HEVC / H.264 NVENC use task-specific staging files. Existing same-name finished files are preserved; failure or cancellation cleans only this task's staged outputs.
- If cancellation arrives after successful TrueHDR commit, completed output is preserved. Queued tasks not yet started stop.
- Formal releases unify runtime package UI startup checks and AV1 Grain Plate production contract checks.
- Streamlined project development conventions; automatic acceptance and test-package details are in the test instructions.

## v5.2.05 — AV1 Grain Plate Advanced Preview and EOF (2026-12-05)

- Advanced GPU single-frame preview supports AV1 Grain Plate crop/resize, PQ/HLG preservation or SDR conversion, PC Range HDR borders and live LUT/Grade. Unknown-duration material can display its first frame and apply settings.
- For ordinary progressive SDR Matroska → MKV at source frame rate, the main image EOF limits the grain loop of AV1 Grain Plate with unknown duration. Retains original A/V alignment and IVF → MKV muxing.
- On RTX 4080, J7V4 passed four image/application groups and three known-duration frame-seek cases. Two production encodes with M4T8 + L7P2 ended naturally, retained 48 frames, matched PTS frame by frame, and preserved all 106 audio packets in the sample with audio. Production cancellation triggered at frame 7 and cleanup passed.

## v5.2.04 — AV1 Grain Plate Mixed Encoding Route Liberation (2026-12-05)

- Removed historical mixed-feature restrictions on AV1 NVENC Grain Plate production and preview encoding: Cinematic Frame, Resize/Crop, CPU/GPU LUT, Bilateral, Color Correction, Grade, subtitles, Classic Overlay, Expand Canvas, and OpenSVPFlow HDR, EchoFG HDR, FRUC Vulkan, NVEncC AI / FRUC and three deinterlacing methods within their actual individual capabilities.
- Extended PQ/HLG Preserve, PC Range Plate borders and HDR→SDR Plate; retains effective color domain, processed Plate geometry, independent image/texture clocks, P010 Vulkan→CUDA/AV1 Main10, IVF/remux and audio strategy. Actual hardware, texture, format, size and EOF safeguards remain, without silent software fallback.
- GUI notices and production preparation share admission checks; fixed overly broad combination gate rejecting preview encoding after clipping, and the grain-strength preview working directory for relative-path LUTs.
- RTX 4080 consolidated acceptance 25/25 PASS (including two actual preview encodes and paired pixel validation). Q4M8/M7K2/N4T7 retained valid outputs and were rechecked against actual PTS/audio and bounded EOF; final PQ Crop + GPU LUT passed pixel A/B on three matching-PTS frames, no AV1 metadata grain and manual visual acceptance. Windows candidate CI 47396517609 and 47400701131 PASS.
- Not closed this round: advanced GPU single-frame preview compatibility for new mixed routes and safe EOF admission for unknown-duration material, retained as TODO.
- AGENTS.md requires LF for all Git text (including direct GitHub API writes), Windows working tree CRLF conversion via .gitattributes; retains script BOM conventions. Formal merge normalizes this round's committed text and cleans up temporary test launchers and special CI.

## v5.2.03 — EchoFG UI, Logs and Local UCRT64 Build (2026-12-05)

- Interpolation menu moves EchoFG · HDR below OpenSVPFlow · HDR, retaining existing preset IDs and compatibility mappings.
- Corrected residual OpenSVPFlow labels in EchoFG HDR routes, task status and timeline logs; added hover explanations of scene-cut protection threshold and frame-synthesis analysis scale.
- Added `experiments/EchoFG/build_ucrt64.sh`: builds `_EchoFG` independently using MSYS2 UCRT64 GCC without Visual Studio/ATL; retains formal Windows MSVC packaging. Automatically verifies both native EXEs, 25 shaders, license and SHA256 manifest.
- Git Bash scripts enforce LF checkout to avoid Windows CRLF breaking `set -o pipefail`; locally generated EchoFG runtime and temporary build directories do not enter Git.
- User confirmed X8R3 menu, logs and GPU encoding acceptance, local UCRT64 build and self-check. Windows CI 47379715586 and 47383272065 passed MSVC/GCC, production contracts and packaging rehearsal; MSVC/GCC SHA256 matched for all 25 shaders.
- Existing eligibility restrictions for AV1 Grain Plate combined with additional geometry, interpolation, color grading, subtitles, etc. unchanged; restrictions discovered this round are consolidated in subsequent route liberation tasks.

## v5.2.02 — EchoFG · HDR Independent Interpolation Engine (2026-12-04)

- Independent EchoFG HDR interpolation engine reuses formal Y4M encoding chain with independent advanced/quick settings and presets; output uses `_EchoFG<fps>`, with no OpenSVPFlow dependency.
- Corrected engine names in interpolation bypass and format messages; clarified that Advanced Preview renders only source frames and actual generated frames can be observed through preview encoding.
- Windows CI and formal packaging reuse EchoFG native build script, verifying two EXEs, 25 shaders, MIT license and SHA256 manifest.
- Two E9 HLG routes and E10 4K SDR/H.264, PC/P12 PQ/HEVC and GUI PQ/AV1 actual preview encodes passed hardware and manual visual acceptance. Fixed E10 tester's mistaken identification of a second producer in AV1 HDR muxing; standalone PQ/AV1 batch case itself was not executed, with no repeated real-machine request.
- E10b fixes BT.709 color signaling to SDR Y4M consumer; real-machine 4K H.264 NVENC, CUDA/NV12, 192→383 frames, all three BT.709 tags and TV Range, PTS/audio packet validation all PASS. New and old decoded pixel SHA256 exactly match, preserving E10 manual visual acceptance. Accepted source `8dcbf2a5d4028affe0df7506f105323825509e25`, Windows CI `47367641209` (verification and packaging rehearsal both PASS), native runtime retains E10 `feba243949023fadac68441dc886c0aef944348b`; hardware results `Results_EchoFG_E10b_6f7906c7.zip`.

## v5.2.01 — Status Bar and Daily Operation Adjustments (2026-12-04)

- FFmpeg and NVEncC details in the status bar use compact windows; click to view and double-click for targeted refresh. FFmpeg displays actual effective Stable and Special paths/versions, with GPU and driver. NVEncC displays FRUC, AI and TrueHDR capabilities separately.
- Checks NVEncC TrueHDR capability on startup; when unavailable, SDR → TrueHDR entry is disabled with reason on hover.
- Switching encoding format prefers the available hardware encoder for that format, avoiding carrying over CPU choice from previous format.
- Opening the LUT Gallery displays a cancelable background scan window, then opens the gallery once content is ready.

## v5.2.0 — Route Liberation Closure (2026-12-04)

- Completed Route Liberation. See [route documentation](https://github.com/rampageX/FilmGrain/blob/v5.2.0/docs/todo/FGS_Route_Liberation_TODO.md) for acceptance records and unopened combinations.
- When AV1 NVENC Grain Plate uses Overlay, missing textures or wrong dimensions are signaled in advance below grain strength. Preliminary assessment and formal encoding share texture checking.
- Documentation synchronized with Stable command-line entry. Ordinary file arguments import into GUI; TrueHDR still supports standalone command-line operation.

## v5.1.26 — AV1 NVENC Grain Plate (2026-12-04)

- AV1 NVENC adds real scanned Grain Plate, baked directly into pixels without new Film Grain metadata. Scanned MOV, looping, resizing and 1–100% strength reuse existing Plate mechanism; five existing AV1 grain modes and saved choices remain compatible.
- Accepted SDR standalone Plate, SDR GPU Normalized LUT + Plate, HLG Preserve Plate, PQ Preserve GPU LUT + Plate, SDR Classic Overlay + Plate and PQ Preserve GPU LUT + Plate + Expand Canvas. P010 Vulkan compositing passes directly to CUDA/AV1 Main10 without full-frame CPU readback after compositing; retains IVF/remux, source image clock and original audio strategy.
- HDR Preserve retains actual PQ/HLG BT.2020 signal; PQ continues source-evidence-driven HDR10 OBU metadata handling without fabricating missing MDCV/CLLI. Dynamic borders reuse the source image clock before compositing.
- GUI and CLI share Plate production core; Advanced GPU Preview supports accepted SDR LUT + Plate and PQ LUT + Plate + Expand interactions, retaining still-frame rendering, Seek and strength application.
- Six encoding routes passed real-machine and visual acceptance; user confirmed F6V2 UI worked. Tester session log file-sharing anomaly retained separately; original logs prove successful Seek and Apply. PC borders, interpolation and HDR→SDR Plate combinations not yet enabled.

See [Route Liberation TODO](https://github.com/rampageX/FilmGrain/blob/24559a94b86cd0a2cd6cb7a824ef2806dec48565/docs/todo/FGS_Route_Liberation_TODO.md) for detailed evidence.

## v5.1.25 — AV1 GPU Routes and HDR LUT Preview (2026-12-04)

- AV1 NVENC SDR Digital Grain supports GPU Classic Overlay; grain and border are completed in Vulkan then pass directly to CUDA/NVENC; reuses source image PTS to drive border textures.
- HDR Preserve GPU Normalized LUT extends to accepted Resize/Crop, Classic Overlay and Expand Canvas combinations for TV PQ/HLG, and standalone LUT for PC PQ/HLG. Retains BT.2020, original HDR transfer and range; PQ source MDCV/CLLI continue to be written and verified. No full-frame readback after LUT.
- Optimized SDR BT.709 TV GPU LUT + Digital Grain: Vulkan P010 → Nearest NV12 quantization → grain shader → CUDA → AV1 Main10, eliminating full-frame CPU readback between LUT and grain and preserving existing 8-bit grain input semantics.
- HDR Preserve LUT four-way comparison displays SDR after production Normalized LUT; standalone HDR LUT advanced GPU single-frame interactive preview binds canonical CUBE to source-frame Normalized LUT, retaining D3D11 display, strength adjustment and Seek.
- Q7M4, K8V3, P4N8 encodes and V5N8 four-way comparison passed hardware tests; user confirmed main T9H4 Advanced Preview functions passed, with tester misjudgment recorded separately. AV1 NVENC Grain Plate remains an independent future feature.

See [Route Liberation TODO](https://github.com/rampageX/FilmGrain/blob/24559a94b86cd0a2cd6cb7a824ef2806dec48565/docs/todo/FGS_Route_Liberation_TODO.md) for detailed evidence.

## v5.1.24 — AV1 HDR Preserve GPU LUT and Gallery Compatibility (2026-12-03)

- LUT Gallery and preview rebuilding share GPU Normalized CUBE validation. Incompatible items are counted as unsupported in rebuild logs; old indexes/thumbnails cannot restore them to gallery. Original CUBE files may still be selected manually.
- AV1 NVENC SDR Digital Grain can be combined with GPU Expand Canvas. Grain processing and expansion compositing complete in Vulkan, then CUDA feeds AV1 Main10.
- AV1 NVENC adds standalone PQ HDR10 / HLG Preserve GPU Normalized LUT route for admitted TV-range HEVC Main10 sources. Retains BT.2020 and original HDR transfer tags; PQ output continues writing and verifying source MDCV and CLLI.
- Four-way GPU Normalized LUT comparison, 75% application, SDR Color Grade and 75% base LUT compositing passed real-machine acceptance. In PQ/HLG comparisons against CPU LUT, 95% of sample points differed by at most one 10-bit code value, maximum three codes.

See [Route Liberation TODO](https://github.com/rampageX/FilmGrain/blob/24559a94b86cd0a2cd6cb7a824ef2806dec48565/docs/todo/FGS_Route_Liberation_TODO.md) for detailed evidence.

## v5.1.23 — AV1 GPU Normalized LUT Mixed Routes (2026-12-03)

- AV1 NVENC supports accepted GPU Normalized LUT combinations with Resize/Crop, Classic Overlay, Expand Canvas and AV1 Film Grain metadata. When actual Vulkan/P010→CUDA capabilities and graph constraints are met, no full-frame download to CPU occurs after LUT; metadata grain is still injected after AV1 encoding, preserving original muxing/audio strategy.
- AV1 PQ/HLG→SDR supports GPU Normalized LUT; HDR→SDR + NVEncC AI supports accepted mixed LUT and Classic Overlay routes. Retains HDR→SDR working file and 8-bit AI NUT boundary, outputting BT.709 TV AV1 Main10.
- Main UI AV1 GPU LUT passthrough indication and production admission share border checks; Advanced GPU Preview opens corresponding SDR expanded, HDR→SDR LUT and AI Overlay combinations, retaining existing still-frame and Seek renderers.
- R28 RTX 4080 encoding and visual acceptance 10/10 PASS; representative Advanced Preview and user visual confirmation 3/3 PASS. Frame counts, PTS, color, geometry, audio and AV1 grain headers passed; MP4 Opus uses existing SMART AAC conversion. LUT Gallery compatibility filtering, separate four-way LUT visual acceptance and other unopened AV1 combinations remain for later.

See [Route Liberation TODO](https://github.com/rampageX/FilmGrain/blob/24559a94b86cd0a2cd6cb7a824ef2806dec48565/docs/todo/FGS_Route_Liberation_TODO.md) for detailed evidence.

## v5.1.22 — HDR to SDR AI Mixed GPU Passthrough (2026-12-03)

- HEVC NVENC HDR→SDR + NVEncC AI supports mixed GPU Normalized LUT, Grain Plate and Expand Canvas routes. Retains HDR→SDR working file and 8-bit AI NUT, interpreting picture as BT.709 TV; after LUT, Plate and expansion compositing, passes via Vulkan→CUDA to HEVC Main10 without additional full-frame readback or intermediate video.
- Fixed duplicate binding of ordinary timeline and HDR pipeline in this mixed expansion route; retains source audio, AI image clock, independent dynamic-border texture clock and PTS protection.
- R25–R27 RTX 4080 real-machine and visual acceptance passed: PQ 59.94→119.88 fps, 3597/3597 frames, AI picture clock maximum relative PTS error 0.5 ms, original AAC 1292/1292 packets identical; R27 dynamic expansion 1920×1080→2196×1460. PQ/HLG static and dynamic expansion production graph contracts passed.
- Advanced GPU Preview opens corresponding mixed combination; first display, five seeks, color, grain and expanded picture passed real-machine and user confirmation; still uses original interactive still-frame renderer. See [Route Liberation TODO](https://github.com/rampageX/FilmGrain/blob/24559a94b86cd0a2cd6cb7a824ef2806dec48565/docs/todo/FGS_Route_Liberation_TODO.md) for detailed evidence.

## v5.1.21 — NVEncC AI SDR LUT Color Correction (2026-12-03)

- When CPU LUT follows NVEncC AI interpolation after PQ-to-SDR conversion, YUV/RGB conversion before/after LUT explicitly uses BT.709 limited. RTX 4080 hardware confirms 75% LUT, 10-bit SDR output, frame timestamps and original audio passed.
- HLG HDR Preserve + NVEncC AI + Grain Plate + Expand Canvas completed RTX 4080 real-machine acceptance. 50 fps source produces 100 fps while preserving 10-bit BT.2020 HLG and original audio.

## v5.1.20 — NVEncC AI Border Combinations and OpenSVPFlow Global Preset (2026-12-03)

- Interpolation dropdown merges as “OpenSVPFlow · HDR”. Advanced settings and quick popup share a top “Global Preset” with Smooth or Balanced; hover shows SmoothFps algorithm ID and actual scene parameters. Old presets and queued tasks retain original choices.
- When HEVC NVENC preserves PQ / HLG HDR, NVEncC AI can combine with Grain Plate, S4 Classic Overlay and HDR grading. PQ + Grain Plate + Expand Canvas passed hardware acceptance; HLG + external LUT + Color Grade + Plate + Classic Overlay passed hardware acceptance.
- PQ / HLG to SDR supports Vulkan Spline → NVEncC AI → S4 Classic Overlay. AI intermediate stage is 8-bit, finished output is BT.709 TV HEVC Main10 with audio from source.
- Fixed occasional extra frame in PQ high-frame-rate AI + Plate + Overlay. Border texture driven by image PTS.

## v5.1.19 — LUT UI Improvements and Task Log Redesign (2026-12-03)

- Main UI task log now uses FGS stage timeline, displaying file, stage, rate-limited in-place total progress and metrics, and success/failure/cancellation result; no longer displays raw tool output. Original Session/Task file logs, right-side encoding monitor and encoding workflow unchanged.

- Double-clicking the LUT Gallery opens full-size preview without directly applying; Enter or existing Apply button confirms. Main UI LUT checkbox shortened to LUT, mode fully displayed as green (GPU) or yellow (CPU), retaining right-click switching.

## v5.1.18 — AV1 No-Reencode Quick MKV/WebM Replacement (2026-12-03)

- AV1 Film Grain add/replace without reencoding: direct processing for single-video-stream, zero-start MKV/WebM → MKV/MP4 (CFR/VFR), avoiding full-video IVF extraction; ISO retains color checks of the first four packets, static Grain Table supports strength adjustment. Original MP4 eligibility and dynamic table, nonzero/unknown-start, multiple-video-stream and unsupported output container safeguards remain.
- R22c actual Windows production execution without GPU 6/6 PASS; validated original base image, PTS/DTS/duration, FLAC/Opus audio and subtitle payload, output naming and source integrity. See Route Liberation TODO.
- R22d HDR CICP, chapters and attachments 3/3 PASS; R22e MKV → MP4 4/4 PASS, maximum relative video PTS error 0 ms, AAC COPY and FLAC/Opus to AAC matched independent direct source-mux reference.
- R22f HDR10 Mastering Display/MaxCLL/MaxFALL fully preserved in actual MKV/MP4 AV1 OBUs; static Grain Table 70% cross-container replacement passed.
- R22g WebM VFR/Opus and no-audio untagged SDR MKV/MP4 fast path 3/3 PASS; base image/timing and original audio or SMART AAC conversion remain consistent.
- Test framework recognizes dual-process encoder logs; R22b T600 PC/TV HLG → SDR Overlay supplementary pixel evidence passed, production route unchanged.

## v5.1.17 — PC Range Level Verification and NVEncC AI Overlay (2026-12-03)

- Completed R21 pixel-level PC/TV Range acceptance on four real GPU routes: PC PQ → SDR Classic Overlay, TV PQ → SDR Classic Overlay, PC SDR Full → NVEncC AI FrameGen 2× → Classic Overlay, TV SDR Limited → NVEncC AI FrameGen 2× → Classic Overlay.
- Both PQ PC/TV outputs are HEVC Main10, BT.709 TV Limited, with maximum gray difference of one P010 code. AI PC/TV outputs retain PC Full / TV Limited respectively; PC performs Full→Limited normalization before AI, TV does not perform PC-specific normalization. 48 input frames output 95 frames under NVVFX adjacent-frame interpolation rules, 48 fps progressive; maximum normalized grayscale difference between routes 0.001142 (threshold 0.04).
- R21 only verifies existing production behavior, without changing production encoding core or expanding unaccepted combination admission. Automatic post-checker still has a dual-process log identification flaw; independent offline pixel verification confirmed correct results; test framework defect deferred for unified repair. Manual visual status NOT_RUN.
- HDR temporal, OpenSVPFlow and FRUC interpolation combinations remain Deferred; subsequent review prioritizes practically valuable NVEncC AI FrameGen combinations without exhaustive permutations. NVEncC 9.42 remains current verification baseline; no proactive upgrade to 9.43.

## v5.1.16 — HDR Interpolation and AI Interpolation with Scanned Grain Expansion (2026-12-02)

- HEVC NVENC preserving TV PQ/HLG HDR supports combining high-bit-depth OpenSVPFlow interpolation, scanned Grain Plate and GPU Expand Canvas borders. PQ and HLG both passed real encoding, visuals, timeline and audio verification.
- HEVC NVENC BT.709 TV SDR supports NVEncC AI interpolation, scanned Grain Plate and GPU Expand Canvas. Dynamic borders and static borders lacking some color tags passed real encoding, visuals, timeline and audio validation; missing SDR color tags interpreted as BT.709.
- These combinations require pure scanned grain, without mixed resize, crop, grading, LUT, preprocessing or burned-in subtitles. Other unaccepted routes retain original behavior. See [Route Liberation TODO](https://github.com/rampageX/FilmGrain/blob/24559a94b86cd0a2cd6cb7a824ef2806dec48565/docs/todo/FGS_Route_Liberation_TODO.md) for detailed acceptance records.

## v5.1.15 — AV1 GPU Film Borders and Timeline Fixes (2026-12-02)

- Formal AV1 NVENC film border integration: accepted progressive SDR/PQ/HLG Overlay and Expand Canvas routes covering AV1 metadata grain, Digital Grain, FGSIM, HDR Preserve / HDR→SDR and MKV / MP4. Initial 13/13 production routes and manual visuals passed; metadata grain applies to entire decoded image including borders, pixel grain is completed before borders.
- AV1 S4 GPU borders: eligible P010 routes use Vulkan/libplacebo → CUDA → AV1 NVENC without downloading full frames to CPU. S4 GPU 8/8 automatic and visual acceptance passed. Reuses R17d source-PTS texture clock fix for extra EOF frame on PQ 59.94 Overlay Off, yielding 481/481 frames, max relative PTS error 1 ms and AAC COPY pass.
- PC HDR, BT.601, interlaced/temporal, AV1 Copy/SVT and other unaccepted combinations retain original restrictions. Windows CI: [46882913690](https://github.com/rampageX/FilmGrain/actions/runs/46882913690), [46885030440](https://github.com/rampageX/FilmGrain/actions/runs/46885030440). See [Route Liberation TODO](https://github.com/rampageX/FilmGrain/blob/24559a94b86cd0a2cd6cb7a824ef2806dec48565/docs/todo/FGS_Route_Liberation_TODO.md) for detailed limits and evidence.

## v5.1.14 — Classic Overlay, Temporal Plate and S4 Hardware Decoding (2026-12-02)

- HEVC NVENC Classic Overlay: SDR BT.709 TV CPU LUT + Color Correction combinations retain Vulkan/CUDA border composition; static textures driven by actual picture clock, fixing excess trailing frames caused by uneven PTS.
- BT.709 TV automatic Bob or OpenSVPFlow combined with scanned Grain Plate and dynamic Expand Canvas uses GPU border composition. Bob branch restores original image clock after motion-border rendering then copies center image exactly, avoiding duplicate trailing PTS.
- Ordinary SDR HEVC S4 expansion supports verified source hardware decoding: decoded software frames upload to Vulkan with CUDA/NVENC after border processing; no claim of cross-process GPU zero-readback. GUI/CLI share admission and production core.
- R17 four representative production routes passed real-machine and visual acceptance. Classic 202→202 frames, zero PTS error; Bob 219 decoded→438 frames, all center Y/UV plane checksums match Plate original, zero original PTS error and maximum encoded PTS 0.5 ms; SVP Plate, actual CUDA hardware decoding and audio validation passed. Windows CI [46835047687](https://github.com/rampageX/FilmGrain/actions/runs/46835047687).
- AV1 film borders, HDR temporal + Plate, NVEncC AI + Plate and other unaccepted combinations retain original restrictions; BT.601 deferred items unchanged. See [R17 pinned acceptance record](https://github.com/rampageX/FilmGrain/blob/86b8741a9e46f05a8ef11e00a393a65e3874f804/docs/todo/FGS_Route_Liberation_TODO.md) for detailed evidence.

## v5.1.13 — BT.601 GPU LUT Routes and Mixed Effects Stable Release (2026-12-02)

- BT.601 (PAL/NTSC) source-domain GPU Normalized LUT: extends HEVC NVENC standalone LUT, Grain Plate, Digital Grain, burned-in subtitles and corresponding Resize/Crop + dynamic Expand Canvas combinations; retains actual matrix, primaries, transfer, PC/TV range and original timeline. Subtitles are burned after processed picture, followed by expansion; no CPU LUT fallback needed. Digital Grain retains existing 8-bit grain quantization boundary.
- Four-way LUT strength preview and production encoding share BT.601 GPU Normalized LUT core; display conversion does not change source-domain signal of formal output. Real PAL PC four-way preview passed two frame selections and manual confirmation.
- Subtitles burn after HDR→SDR Hable + Resize/Crop + GPU Normalized LUT/Color Grade, followed by Vulkan dynamic expansion; SDR BT.709 TV similarly burns subtitles after GPU LUT and Plate/Digital Grain then expands. Advanced GPU Preview HDR→SDR Resize/Crop and dynamic Expand passed real-machine UI acceptance.
- Acceptance: four new production routes in R15m/n and 15 encoding groups in R16a/b/c; two preview UIs passed. NTSC TV/PAL PC original tags, audio payload, PTS and necessary geometry passed; independent BT.601 CPU/GPU LUT color patches differ by at most one 10-bit code. Windows production graphs, historical regressions and 35 unit tests passed; tester fixes during acceptance do not modify passed production core.
- Actual hardware, color and format restrictions retained. BT.601 Color Grade and BT.601 FRUC mixed GPU LUT source-domain color and intermediate pixel validation deferred, AV1 film borders still unopened; these combinations are not counted as accepted. See [pinned acceptance record](https://github.com/rampageX/FilmGrain/blob/9cdc5ba9efcb31907bddfbe6ef3be1012b4ac606/docs/todo/FGS_Route_Liberation_TODO.md) for detailed closure and evidence.

## v5.1.12 — Route Liberation Interim Stable Release (2026-12-01)

- GPU route liberation: replaced fixed GPU model gates with actual Vulkan/P010→CUDA/HEVC capability probing; separated Grain Plate and GPU Normalized LUT admission, expanding PC/TV BT.709, non-1:1 SAR, missing SDR tags and compatible pixel formats; standalone LUT and accepted Resize/Crop, grading, FRUC and Plate combinations retain actual GPU passthrough.
- Color and output strategy: missing SDR matrix/primaries/transfer interpreted as BT.709, unknown range defaults to TV, explicitly PC/yuvj retains Full Range semantics, missing items logged; explicit HDR preservation no longer silently converts to SDR. Extended accepted PC HDR NVEncC AI, 12-bit HDR OpenSVPFlow GPU16 and PC/BT.601/untagged SDR preview routes.
- Digital Grain: extended accepted SDR, HDR→SDR HEVC/H.264/AV1 and selected LUT, grading, FRUC, subtitle, CUDA/D3D11VA decoding combinations; HDR Preserve retains 10-bit luma-only grain and original chroma, using verified equivalent seed optimization rather than SDR 8-bit grain chain.
- Film borders: expanded representative accepted HEVC NVENC PC/TV, BT.601, HDR Preserve, HDR→SDR, auto Bob, SVP/NVEncC AI, Resize/Crop, CPU/GPU LUT, Color Grade, Grain Plate, Digital Grain and CPU LUT subtitle burning combinations. Dynamic expansion uses separate image/texture clocks and exact original-picture region copying; fixed duplicate trailing Plate EOF frame and border clock issues, retaining actual A/V PTS, audio payload, bit depth and color signaling. Arbitrary combinations of all parameters are not enabled.
- UI and stability: synchronized GUI/CLI core, passthrough prediction, original frame-rate selection, PC/BT.601 Advanced Preview first frame and seek; supports VFR and paths with legal special characters, retaining actual capability, format and processing order constraints. Unfinished subtitle burning after HDR→SDR GPU LUT (R15m), mixed Advanced Preview UI acceptance, AV1 film borders and other remaining combinations are not counted as accepted.
- Interim acceptance: detailed L0–L3 evidence for Route Liberation R01–R15l retained in [historical task card](https://github.com/rampageX/FilmGrain/blob/317e7c1de1696ed710e88a76fa3a69efb2652566/docs/todo/FGS_Route_Liberation_TODO.md); all 36 new R15a–l routes passed real-machine acceptance. Formal production baseline is R15l `7244cdb5f97a1cee2246fcf671a4a5452bfc150e`, corresponding Windows CI [46663233832](https://github.com/rampageX/FilmGrain/actions/runs/46663233832).

## v5.1.11 — Digital Grain GPU Acceleration and CUDA Passthrough (2026-11-29)

- Eligible ordinary SDR HEVC NVENC Digital Grain uses GPU shader dynamic noise, morphological shaping and Cubic downscaling, with P010 Vulkan → CUDA passthrough to NVENC. Retains original strength formula, 8bit intermediate processing and Main10 output without FFmpeg modifications.
- Below grain strength, displays predicted GPU passthrough or original CPU route; actual log records reason. GUI/CLI share encoding core. HDR, interpolation, hardware decode, LUT/Color Correction and other unintegrated combinations continue using existing graphs.
- Independent G05b A/B: 4K Digital Grain 55 throughput 15.58 → 38.62 FPS; G05c passthrough 38.65 → 42.55 FPS. J6R4 real-machine acceptance passed: 4K 23.98/24p, 1080p PC/TV, 8/10bit, missing color tags, AV1/H.264/VP9, strength 55/75/90, with range and color tags retained; all four queued files succeeded and LUT + Digital Grain CPU regression passed. User confirmed A/V sync, correct colors and softer, more natural GPU grain.
- G03b equivalent NV12 → P010 GPU format conversion shelved temporarily, retaining original CPU conversion; FGSIM deferred.

## v5.1.10 — FRUC Vulkan + Grain Plate GPU Passthrough (2026-11-29)

- HEVC NVENC + FRUC Vulkan + ordinary scanned Grain Plate: HDR Preserve (PQ/HLG) enables dual-stage FRUC → Plate → CUDA GPU passthrough; SDR and HDR→SDR enable final Plate → CUDA passthrough, retaining original NV12→P010 conversion and HDR tone mapping.
- Supports same-size Plate and bidirectional GPU bilinear scaling, retaining original encoding parameters, color strategy, frame rate and A/V timeline. Missing color/field order tags, 8bit/10bit, PC/TV, SAR and valid FRUC modes/grid/multipliers are no longer extra eligibility restrictions; logs record source information and actual transfer path.
- M6V3 Windows CI #46208931981 passed; user confirmed normal pictures and color with PQ/HLG, SDR 8/10bit, Untagged PC/TV, Fast/Medium, same/different-size Plate; 50 VFR→100 FPS MPEG-TS A/V sync passed real-machine testing. Same-parameter 4K PQ eight-second preview time 11.546→7.228 seconds.
- AGENTS.md adds production fast-path admission rules; retains original G04/G06/S4 production routes.

## v5.1.09 — HDR→SDR Dual-End GPU Passthrough and Quick Settings (2026-11-28)

- Eligible RTX 4080 HEVC Main10 HDR→SDR routes support Vulkan→CUDA dual-end GPU passthrough for Hable, Spline, BT.2390, without Plate, same-size and GPU-scaled Plate. Retains bilinear, tone parameters, timeline and both Vulkan flags; does not expand to unverified interpolation, border or LUT combinations.
- Grain selection UI displays actual dimensions and current GPU passthrough/GPU scaling/ordinary processing route; no separate Plate for widescreen required.
- HDR→SDR quick advanced settings add HDR input handling, synchronized with main Advanced Settings; standalone conversion still performs HDR→SDR.
- K8H3 Windows CI and user real-machine acceptance passed; G04 GPU/CPU LUT, S4 internal/external borders, FRUC, cancellation cleanup, special-character path and A/V sync regressions passed.

## v5.1.08 — GPU LUT, Plate CUDA Passthrough and Grain Table Sorting (2026-11-28)

- On RTX 4080, eligible SDR BT.709 Limited HEVC Main10 defaults to GPU Normalized LUT, switchable to CPU tetrahedral. Checkbox displays selected G/C; output name adds _G/_C according to actual route.
- Ordinary scanned Grain Plate supports Vulkan → CUDA passthrough. GPU/CPU LUT plus Kodak Plate, 4K60 10-bit SDR and 1080p standalone GPU LUT passed real testing.
- AV1 Grain Table displays all by default; resolution filtering enabled only when checked. Two Dune2 tables moved unchanged into 2160p with new 00_3840x2160_ prefix.
- Fixed AV1 blocked by saved HEVC outer-border parameters; unified BT.2390 display name.

## v5.1.07 — Vulkan Spline / BT.2390 and TrueHDR Queue (2026-11-28)

- HDR → SDR adds Vulkan Spline and BT.2390, sharing tone mapping parameters between main workflow, standalone conversion and same-frame preview.
- Spline curve contrast and BT.2390 highlight knee adapt to current FFmpeg/libplacebo parameters; Spline slope slider disabled if independent adjustment unsupported. Supports brightness, saturation and Vulkan contrast restoration adjustments, with individual reset for standalone preview sliders.
- SDR → TrueHDR queue interpolates eligible progressive material only if AI Interpolation 2× is checked; interlaced material still automatically Bob 2×, progressive retains source frame rate when unchecked.
- Candidate CB8F27 passed user real-machine acceptance.

## v5.1.06 — NVEncC Hable Same-Frame Reference (2026-11-28)

- HDR → SDR Hable preview adds “NVEncC Hable Reference,” selectable when NVEncC64.exe exists in configured directory; uses vpp-colorspace default Hable parameters, affecting only left image.
- NVEncC reference and right image use same lossless extracted HDR frame, avoiding offset during split comparisons. NVEncC reference displays using 8-bit Y4M.
- Added Hable and Mobius algorithm explanations to parameter area. Windows hardware confirmed NVEncC same-frame comparison and default tone-mapping effect.

## v5.1.05 — HDR → SDR Preview and Standalone Batch Conversion (2026-11-28)

- Shortcut next to HDR input information opens HDR → SDR window, supporting same-frame slider, side-by-side and single-image preview. “OK” applies tone mapping parameters to main workflow; alternatively independently batch-converts using current window parameters.
- Hable preview adds “CPU Hable Reference”: left uses CPU default Hable, right displays current route and parameters. Hable prefers Vulkan; other algorithms follow selection.
- Standalone conversion supports HEVC / AV1 NVENC, MKV / MP4, VBR / CQ and whole-queue clipping. Material shorter than requested clip duration processes the entire clip; material with out-of-bounds start clips from beginning.
- RTX 4080 accepted CPU/Vulkan Hable previews; standalone queue with Mobius + HEVC NVENC completed four PQ/HLG clips including 12-bit 4:4:4 and special-character paths, and all four outputs passed verification.

## v5.1.04 — Expanded Border Supports Resize and Crop (2026-11-28)

- Expand Canvas film borders support standalone resizing, standalone cropping, crop then resize, and resize then crop. Resized/cropped picture retains processed dimensions when entering film-gate opening.
- Fixed border settings window verifying extracted frames against source dimensions. Preview first frame and timeline frame extraction use processed geometry; canvas dimension hint refreshes after preprocessing changes.
- Windows candidate V6K9R3 (CI #46028885998) passed; real-machine combination with grain accepted.

## v5.1.03 — Expand Canvas Film Borders (2026-11-27)

- Added “Expand Canvas” film borders. Original image retains its size with film base added around it. Supports accepted HEVC NVENC, H.264 NVENC, x264 and x265 routes.
- Expansion adjusts film base sampling to material opening, repeats full segments at perforation pitch and limits dynamic displacement. Fixed custom 300 DPI PNG shrinking to top left on expansion; updated custom-border manual.
- Windows P8D3 candidate CI #46007906070 passed, user confirmed hardware test passed.

## v5.1.02 — NVEncC Upstream Fixes and HDR→SDR FRUC Direct Connection (2026-11-27)

- Removed fork-specific binary fingerprint detection, caching and HDR build status notices for NVEncC FRUC (upstream #813) and 10-bit HDR AI VFG (upstream #811). Requires newest NVEncC build including both upstream fixes without retaining old compatibility branch; current formal NVEncC 9.41 predates both fixes, users must configure an updated build themselves.
- Fixed interpolation timeline probing when video stream start_time is missing: retrieves actual timestamp from first decoded video frame as needed, retains original A/V compensation; fails explicitly if no valid timestamp is obtainable.
- R08b completes HDR→SDR → NVEncC FRUC → AV1 NVENC direct connection: retains verified lossless HEVC SDR working file, removes FFV1 encode/decode and whole-video intermediate, restores BT.709 tags. RTX 4080 same-parameter 4K 30→60fps, eight-second PQ→SDR hardware time decreased from 36.616 to 16.228 seconds (55.7% elapsed-time reduction); 479 frames, user confirmed normal A/V.
- #813 original failing H.264 SDR 50fps MPEG-TS eight-second preview → 100fps AV1 direct route succeeded, NVEncC output 803 frames; three additional SDR outputs had actual decoded frame counts 480/600/2635, all without decoder errors. Existing FRUC NUT trailing warnings are still logged, not suppressed.
- HDR AI VFG 4K PQ 30 seconds → 60fps AV1 10-bit passthrough succeeded, NVEncC output 1799 frames; BT.2020/PQ/TV tags and output validation passed, user confirmed A/V sync; this material did not verify preservation of static MDCV/CLLI.
- Windows candidate CI #45858333067 passed (13 regression scripts); 10 timeline tests, R04c, R08b and existing routes passed. Latest-dependency principle recorded in AGENTS.md.

## v5.1.01 — R04c NVEncC FRUC → AV1 NVENC Direct Connection (2026-11-25)

- R04c: after detecting a build with NVEncC #813 fix, progressive SDR NVEncC FRUC → AV1 NVENC connects via raw NUT pipe, eliminating whole-video FFV1 intermediate; unknown or old builds retain original route. Retains IVF, grav1synth parameter grain, muxing and A/V compensation; does not automatically replace NVEncC.
- RTX 4080 hardware: eight seconds 60fps (486 frames), ten seconds 47.952fps + Classic35 (487 frames), full 215 seconds 60fps (12,896 frames), all completed normally and user confirmed A/V sync. Full task 96.824 seconds; special-character path passed.
- Windows test CI #45569568503 passed, Framework API 3037/3037, R01–R04c and other regressions passed. Upstream PR #814 pending review; existing NUT pipeline warnings retained; downstream frame-by-frame completeness not independently confirmed.

## v5.1.00 — TrueHDR Path Compatibility Fix (2026-11-24)

- Fixed FFprobe JSON parsing failure potentially caused by Chinese output paths after TrueHDR encoding. Output verification reuses main UI probing fields.
- Windows regression uses real dual-audio HDR10 sample covering Chinese paths, I:\-=Converter=- and special characters within filenames.

## v5.0.99 — TrueHDR Queue and AI 2× (2026-11-24)

- TrueHDR supports batch encoding with unified settings, skips HDR, automatically applies Bob to interlaced SDR, automatically AI 2× to eligible progressive SDR, and directly converts other convertible SDR to HDR10.
- Supports reducing 10-bit SDR to 8-bit before AI 2×, outputting final 10-bit HDR10. Live preview marks 10-bit and 8-bit in orange on existing information line.
- TrueHDR video clipping can apply to entire queue. Main UI and TrueHDR automatically process the full video if material is shorter than requested clip duration.

## v5.0.98 — TrueHDR Interlaced SDR 2× Deinterlacing (2026-11-24)

- SDR → TrueHDR automatically enables CUDA YADIF Bob for interlaced SDR, producing one frame per field. 1080i 29.97 frames / 59.94 fields can output 1080p59.94 HDR10.
- Deinterlacing, TrueHDR and HEVC / AV1 encoding complete within one NVEncC process, without intermediate video files. Both sides of comparison preview also use Bob.

## v5.0.97 — SDR → TrueHDR (2026-11-24)

- Added SDR → TrueHDR, supporting NVEncC HEVC Main10 and AV1 10-bit HDR10 output, VBR/CQ and independent parameters.
- Live image uses NVEncC Y4M and HWEncVppPreview PQ→SDR display logic. Left 16:10 preview defaults to slider comparison, with draggable single-image 1:1.
- Supports trial encoding, FPS and speed multiplier display, and automatic retry when live frame retrieval encounters keyframe offset.
- GUI and `--truehdr` command line share execution and output validation. RTX 4080 accepted HEVC, AV1 and preview interface.

## v5.0.96 — HDR→SDR Adjustment and Advanced Settings (2026-11-24)

- HDR quick settings and “Advanced → HDR” add independent adjustment of six HDR→SDR algorithms. Brightness and saturation displayed first, each individually resettable.
- Hable prefers Vulkan/libplacebo; CPU-route brightness and saturation processed in 10-bit SDR. Updated HDR page explanation and evenly spaced layout between sliders and page bottom.
- “Advanced → Other” adds MP4 web playback optimization and automatic output preview while encoding, sharing settings with their respective right-click menus.

## v5.0.95 — OpenSVPFlow Update Check and Runtime Rebuild (2026-11-24)

- Added “Check for Updates” and “Rebuild Runtime” to both Advanced Settings and OpenSVPFlow quick settings.
- Update check only compares current plugin and remote versions; updates to the shown version after confirmation.
- Rebuild reuses initial installation workflow, defaulting to independent FGS Python. Existing virtual environment and private configuration backed up first and restored on failure.

## v5.0.94 — R08 HDR→SDR Direct Connection and OpenSVPFlow Update (2026-11-24)

- R08a: eligible single-pass interlaced HDR→SDR encoding directly chains deinterlacing and Hable, removing the full-video HEVC working file.
- R08b: eligible progressive HDR→SDR → OpenSVPFlow or NVEncC AI → AV1 NVENC uses end-to-end pipe, removing both full-video HEVC and FFV1 working files. Existing multipass, pixel grain and incompatible routes keep using working files.
- Bundled OpenSVPFlow Windows DLL pair updated to `nightly-20261123-badc0debd33f`. This nightly resolves HDR interpolation in [OpenSVPFlow #16](https://github.com/Z1xus/open-svpflow/issues/16), confirmed by user hardware testing.
- RTX 4080 passed preview acceptance for three deinterlacing routes, NVEncC AI NUT direct connection and OpenSVPFlow Y4M direct connection.

## v5.0.93 — R07 HDR→SDR Hable Probe (2026-11-23)

- R07: HDR→SDR Vulkan/libplacebo Hable probe processes three frames with actual source and filter chain, checks filter via wrapped_avframe. Final encoder checked under each route's original rules.
- Only routes requiring standalone HDR→SDR intermediate files independently check HEVC NVENC Main10 lossless encoding with 1920×1080 P010.
- Windows 2022 candidate CI #45208621662 passed. RTX 4080 hardware passed PQ→AV1 NVENC single-pass, HLG→x265 single-pass and 1080i29.97 interlaced PQ→HEVC lossless intermediate→AV1 NVENC with A/V sync confirmed.

## v5.0.92 — R05 Workspace Preflight Budgeted from Actual Execution Plan (2026-11-23)

- AV1 + interpolation no longer unconditionally reserves a whole-video FFV1 working file; preflight reads prepared execution plan and budgets only FFV1 intermediate stages actually written. Retains finished output, grain and preview caches, safety free-space reservation and original protective fallback.
- GUI single task, unified queue and independently configured queue share budget core; multi-file temporary-volume peaks and cumulative output-volume sizes handled separately, insufficient safe space still blocks. Direct OpenSVPFlow Y4M → AV1 NVENC passed hardware; full-length NVEncC FRUC original FFV1 fallback result also passed without erroneously removing its disk-space budget.
- Windows 2022 R05 CI #45174501386 success: .NET Framework 4.8, 7/7 static routes, 3/3 CLR, five Windows disk-boundary simulations and R01–R04b regressions passed. Real-machine logs available for GUI independent queue freeze/preparation and skipping failed tasks while continuing to later ones.
- Cancellation cleanup, actual disk peak and same-parameter original-route performance difference not specifically measured; no speedup percentage supplied. NVEncC 9.41 FRUC raw EOF failure and OpenSVPFlow HDR 59.94→60 boundary failure are independent upstream issues; this version does not change producers; R04c/R04 remain unfinished.

## v5.0.91 — NVEncC AI (Including HDR 10-bit) → AV1 NVENC NUT Direct Connection (2026-11-23)

- R04b: raw NUT video stream from NVEncC AI interpolation producer passes directly to AV1 NVENC encoding, without generating whole-video FFV1/MKV working video; final stage still uses IVF→optional grav1synth→original remux and A/V start compensation.
- Retains existing AI 10-bit HDR PQ / HLG, P010/BT.2020, source static MDCV/CLLI injection and original protective thresholds; does not relax HDR→SDR or change NVEncC FRUC (R04c) and R05 workspace preflight.
- Windows 2022 R04b CI #45142687854 success: .NET Framework 4.8, Framework API 2996/2996, R01–R04b/HDR regression passed. RTX 4080 real clips SDR 23.976→47.952, PQ 24→48 (with MDCV/CLLI) and HLG 29.97→59.94 3/3 exit=0, user confirmed image and sound normal; all showed NVEncC AI NUT direct to AV1, no whole-video FFV1.
- Complete three-item queue took 11.261 seconds; no same-parameter v5.0.90 original-route total duration, CPU/GPU peaks, working-file peaks, failure/cancellation cleanup or this round's grav1synth output hardware tests were obtained, so no speedup percentage calculated. R04b accepted; overall R04 remains unfinished before R04c acceptance.

## v5.0.90 — AV1 NVENC + OpenSVPFlow Y4M Direct Connection Removes Whole-Video FFV1 Intermediate (2026-11-23)

- R04a: OpenSVPFlow Y4M frames directly piped to AV1 NVENC, eliminating encoding, writing and rereading original full FFV1/MKV working file. Encoding still produces IVF, retaining original grav1synth grain, audio remux, frame-rate normalization and A/V start compensation.
- Direct connection enabled only for original OpenSVPFlow interpolator, disallowed for HDR→SDR or where Y4M output bit depth does not meet HDR Preserve contract; NVEncC AI/FRUC and other protective fallbacks retain old route; R04b/c and R05 unchanged.
- Windows 2022 R04a CI #45136177066 success: Framework API 2996/2996, R04a pipeline/fractional timeline and R01–R03, HDR, callback regressions. RTX 4080 hardware SDR 1080p, PQ HDR10 4K and HLG 4K + Classic35 parameter grain all exit=0, user confirmed normal images and A/V sync; three-item queue 64.884 seconds.
- No same-parameter v5.0.89 old-route whole-task duration, CPU/GPU peaks or workspace peak available; real HDR10 MDCV/CLLI and specifically nonzero clock-offset sources not independently tested; no speedup percentage claimed.

## v5.0.89 — AV1 NVENC + FRUC Vulkan Direct Encoding Removes Unnecessary Container Fallback (2026-11-23)

- R03: separated AV1 NVENC + FRUC Vulkan direct encoding eligibility from `SimpleSource` final direct-container output eligibility; when safeguards are met, MP4 (including B-frames) and MKV inputs need no whole-video FFV1 intermediate, retaining original IVF encoding and final remux/parameter grain route.
- Retains original video/audio start compensation, SOURCE/AUTO clock, SDR and P010 HDR10 PQ/HLG color tags; existing safeguards for interlacing, SFE, HDR→SDR, Digital/FGSIM pixel grain, LUT, Resize, subtitles, borders, etc. not relaxed.
- Windows 2022 R03 CI #45126794637 passed: .NET 4.8 build, Framework API 2996/2996, 12 R03 route-selection and protection threshold groups, R02/R01/HLG-PQ/callback regressions. RTX 4080 actual AV1 NVENC + FRUC Vulkan 25→50 fps six encodes all exit=0; user confirmed normal image, sound and A/V sync; six-item queue 9.895 seconds.
- Synthetic PQ10 sample this round contains no MDCV/CLLI; real source HDR10 static metadata, parameter-grain GPU output and old-version same-parameter whole-task performance comparison not tested on hardware; no speedup percentage against old route claimed.

## v5.0.88 — CPU Bilateral + SDR Grain Plate Retains GPU S4 Film Borders (2026-11-23)

- R02: permits CPU Bilateral preprocessing exactly matching original construction only under no interpolation, progressive SDR, real scanned Grain Plate and previously permitted GPU S4 conditions; other preprocessing remains subject to original S4 safeguards.
- Retains original Bilateral 10-bit software filter, sigmaS/sigmaR/planes parameters and relative LUT/grading/grain order; subsequent grain mixes in Vulkan blend_vulkan and borders are composited with libplacebo before CUDA/NVENC encoding. HEVC Main10 and H.264 High retain original output format, Alpha, dimensions and timeline contracts.
- Windows 2022 R02 CI #45121702403 passed: Framework API 2996/2996, 32 route assertions, existing S4 static/dynamic/Alpha framing, R01 PTS/field order, HLG/PQ and callback regressions; software intermediate section comparison 8/8, six matching frames per group.
- T600 sample with AAC, HEVC/H.264 NVENC × Bilateral on/off × static/dynamic border real tasks 8/8 exit_code=0, all resulting outputs included audio; user confirmed “all visually normal”. Full queue times (Bilateral on/off): HEVC static 9.752/7.069 seconds, dynamic 8.750/6.971 seconds; H.264 static 9.010/7.075 seconds, dynamic 17.503/7.183 seconds. No second software border/hwdownload.
- Same-parameter v5.0.87 old-route full-task duration, CPU/GPU peaks, workspace peak and independent A/V sync measurement not obtained this round; no optimization-speedup percentage calculated or inferred. HDR, FGSIM and other Bilateral combinations retain protective restrictions.

## v5.0.87 — BWDIF Vulkan + Scanned Grain Plate Removes Whole-Video FFV1 Intermediate (2026-11-23)

- R01: in HEVC/H.264 NVENC and shared CPU encoding scan route, non-HDR→SDR, no-interpolation BWDIF Vulkan + real scanned Grain Plate reuses same Vulkan filter graph for per-field deinterlacing and grain composition, no longer writing and reading whole-video `__FGS_FIELDS_*.mkv` CPU FFV1 first.
- Preserves TFF/BFF, 2× Field-rate, original FFV1/MKV fractional-field-rate clock quantization semantics, video/audio start, 10-bit PQ/HLG tags and existing safeguards. FGSIM, HDR→SDR, interpolation Plate, and HDR Preserve + interlaced border restrictions retain original behavior.
- Fixed `No such filter: ''` caused by excess comma before GPU filter graph output label during testing; added field order conflict fallback to auto, integer/fractional field rate and output-label concatenation assertions.
- Windows 2022 CI [#45117181714](https://github.com/rampageX/FilmGrain/actions/runs/45117181714) passed: .NET Framework 4.8 compile and API 2996/2996, R01 clock/field order, HDR PQ/HLG graph and S4 GPU border regressions. T600 six successful encodes for SDR TFF/BFF and PQ TFF each using Vulkan/CUDA, output 59.94p; user confirmed normal images and A/V sync with audio material.
- No same-condition performance percentage conclusion comparing new version to original 5.0.86 full FFV1 route; for coverage of HLG, 25i and other samples outside this round's GPU outputs, see separate task card.

## v5.0.86 — HDR Grading and SDR Resize/Crop Combinations with GPU Borders (2026-11-23)

- Progressive BT.2020 TV Limited PQ/HLG HEVC NVENC video can combine LUT, Color Correction or both with scanned Grain Plate and static/dynamic film borders via original high-bit-depth grading into S4 Vulkan/libplacebo→CUDA GPU border channel.
- SDR BT.709 TV Limited HEVC / H.264 NVENC scanned Grain Plate + film borders supports Resize, crop then resize, resize then crop and standalone crop with even origin. Resize positions border according to output canvas; standalone crop retains source-size grain mixing. H.264 outputs NV12 within CUDA.
- Two new R6K4P9 combinations passed RTX 4080 hardware acceptance. Subtitle-burning combinations retain existing processing order.

## v5.0.85 — Keep GPU Border Fast Path with Multiple SDR Effects (2026-11-23)

- Fixed SDR BT.709 TV Limited scanned Grain Plate + film borders with LUT/Color Correction incorrectly excluded from S4 GPU by `lutCompatName` or `colorFilter` checks and falling back to CPU border compositing.
- Retains original Color Correction→3D LUT (including strength and blending opacity)→scanned grain→border order; pre-upload CPU color/LUT filters feed directly into Vulkan grain blending and libplacebo borders, then CUDA/NVENC encoding. HEVC retains P010; H.264 converts to NV12 in CUDA.
- Fix only opens non-interpolated progressive SDR BT.709 TV Limited Grain Plate combinations; HDR PQ/HLG, Resize/Crop, subtitle burning, FGSIM, Digital Grain and other routes retain original safeguards for separate later study.
- User confirmed L8Q3W7 test build passed; Windows CI builds and positive/negative checks passed, including S4 GPU border, PQ/HLG graphs, Native UI composition, thumbnails and combined-effect filter ordering.
- Three GPU combinations requiring investigation tracked in `docs/film-border/FGS_GPU_COMBINATION_FALLBACK_AUDIT.md`.

## v5.0.84 — Scanned Grain + Border GPU Acceleration and CPU Performance Warnings (2026-11-23)

- SDR BT.709 TV Limited HEVC/H.264 NVENC + scanned Grain Plate + film borders now uses existing Vulkan grain composition, libplacebo borders and CUDA/NVENC passthrough; removes `hwdownload` and CPU border overlay from combination path. H.264 converts to NV12 in CUDA; HDR HEVC PQ/HLG S4 GPU route and verified dynamic border parameters unchanged.
- RTX 4080 1080p scanned grain + dynamic border combination measured restored from around 15 fps to around 142 fps; user confirmed results. Standalone CPU border composition at about 150+ fps no longer incorrectly reports severe fallback.
- Stage bar above task log adds orange high-cost CPU route warnings matching actual FFmpeg filter graph and OpenSVPFlow backend: CPU border after GPU grain, Digital Grain + CPU border, CPU Bilateral, HDR software tone mapping, HDR SVP CPU10. Ordinary CPU encoding, standalone SDR border, ordinary hardware-decoding fallback and single `hwdownload` do not trigger high-risk warnings.
- Windows CI adds positive/negative performance-warning regressions; full compilation, PQ/HLG, S4 GPU borders, Native UI composition/thumbnails and CPU performance-warning checks passed.



- Main “Start Encoding” button right-click menu adds MP4 Faststart (web playback optimization), disabled by default and remembered; not a per-file preset, does not modify video quality or other encoding parameters.
- AV1/HEVC/H.264 NVENC, SVT-AV1/x265/x264 CPU, AV1 no-reencode grain replacement and AV1 grain-baking MP4 outputs share same runtime toggle. When off, no automatic `-movflags +faststart`; when enabled, only added to final MP4 muxing, not MKV or intermediate files.
- Retains final stream-copy muxing and existing timing verification after single-pass SVT AV1 parameter-grain encoding; `RetargetMetadataEncode` handles original parameters with faststart enabled or disabled.

## v5.0.83 — LUT Gallery Folder Interaction and Smart Filtering Fixes (2026-11-22)

- Folder dropdown widened from 250px to 500px; expanded list automatically fits longest name without exceeding screen; hovering shows full selected folder path.
- Fixed Dehancer film LUT header `Rec.709 input transform: enabled` mistakenly filtered by technical keyword `transform`. Recognizes `Film Profile` film marker and fixes creative keyword matching for underscore-separated `Kodak_2383` / `Teal_Orange`.
- Retains `Technical` / `Creative` / `Combined` classification and hiding rules for technical LUTs; Rec709→LogC, Utility Transform, Gamut Map and other technical cases remain Technical. Nine regression tests cover creative, technical and Combined.
- Retains Gallery dark theme, preview cache, user Favorites/Recent, dual entry points and window memory; video encoding core unchanged.
## v5.0.82 — FFmpeg 9.1 Stable Build, Unified Main FRUC and AV1 Grain Compatibility (2026-11-22)

- Supports FGS Windows x64 static build based on official FFmpeg Stable `release/9.1`. GPU border Vulkan/CUDA interop patch automatically adds `disable_host_image_copy=1` only for FFmpeg supporting new device option; no unknown parameter for older FFmpeg. RTX 4080 hardware passed PQ, HLG GPU borders and SVP / NVEncC AI combined with dynamic borders.
- `fruc_vulkan` is now uniformly provided by main FFmpeg: AV1, HEVC, H.264, CPU routes and capability detection no longer use Special FRUC. Special FFmpeg configuration, SVT-AV1-HDR experimental encoder and separate SVT-HDR capability detection remain; combined independent SVT-HDR with main FFmpeg FRUC explicitly rejected, without secretly switching executable.
- Unified `grav1synth` version threshold for SVT AV1 container grain and AV1 ISO strength optimization to **≥0.2.2**, fixing v0.2.3 false incompatibility aborting preview. Invalid versions or below threshold still explicitly rejected.
- Retains v5.0.81 accepted S4 GPU border, PQ/HLG, SVP/AI, 15 included borders and existing unsupported combination restrictions; does not package FFmpeg or grav1synth.

## v5.0.81 — FGB-02 Interpolation + GPU Film Borders and Failure Popups

- HEVC NVENC adds formal combined pipeline for OpenSVPFlow / NVEncC AI FrameGen and film borders; interpolated video goes through S4 Vulkan/libplacebo GPU compositing then CUDA/NVENC encoding, original audio retains shared PTS/sync logic.
- Corrected post-interpolation stream renumbering, target frame rate and color tags before GPU; supports accepted SDR BT.709, PQ HDR10 and HLG (all TV Limited), static/dynamic borders, custom composition and 15 assets. HLG retains original two-stage GPU conversion.
- Task preparation failures display explicit Chinese reason and original error, in-process combined failures show one notice per round. No silent CPU fallback when GPU unsupported.
- PC Full Range remains protectively rejected and tracked in `docs/todo/`; AV1, FRUC Vulkan and HDR→SDR border restrictions unchanged.
- Accepted encoder, preview, standalone interpolation and standalone border routes not restructured.

## v5.0.80 — GPU HLG Film Border Fix and 15 Preinstalled Borders

- HLG HDR 10-bit film borders use two-stage all-GPU Vulkan/libplacebo composition: first composited on GPU, then converted to HLG P010 and passed directly to CUDA/NVENC; fixes green blocks in original HLG GPU output. Static/dynamic border and composition retained, no added NVEncC dependency and no CPU `zscale`/`hwdownload`.
- PQ HDR retains verified single-stage GPU route without changing existing encoding, color and HDR signaling logic.
- Film-border preview uses accepted thumbnail gallery and dark navigation interaction, retaining existing static/dynamic switching, wheel zoom, dragging and X/Y composition.
- Formal Stable first preinstalls 15 accepted 1920×1080 RGBA film borders (nine left/right perforation types and six top/bottom). Each includes PNG, RAW, name and aperture metadata, 60 files total; Windows build verifies SHA256 for each using pinned manifest and checks Stable ZIP completeness.
- 15 borders originate from pinned source package, deployed to runtime directory `Utils/_FilmBorders/User`; developer's personal User directory is not a release source. Two original built-in borders and old user-import entries remain compatible.
- Three film-border design docs moved to `docs/film-border/`, keeping root tidy; new project-root `AGENTS.md` contains development, testing and release conventions.
- Existing unsupported AV1 borders, borders with interpolation, HDR→SDR border combinations remain restricted; Windows HDR/MPO drag issue experimental code not included.

## v5.0.79 — Custom Film Border Left/Right and Top/Bottom Perforation Import v1.2

- “Add Border → Import” can choose left/right or top/bottom perforations, applying respective central aperture limits: left/right width 1600–1780, height 900–1020; top/bottom width 1600–1910, height 700–860.
- Last successfully imported aperture width/height remembered separately for each layout; new asset .aperture saves width/height/layout in three columns.
- Compatible with older two-column .aperture (original import width 1630–1730, height 698–798), old 1680×748 assets without .aperture and two original built-in borders, without changing existing images and encoding routes.
- Retains 1920×1080 RGBA8 PNG requirement, semi-transparent Alpha, obstruction checks and synchronized GPU preview/production encoding composition. User verified 15 converted assets, both import types, preview, static/dynamic and HEVC encoding.
- Existing safeguards for AV1 borders, borders with interpolation and HDR→SDR borders not lifted; stopped HDR image-dragging research not merged.

## v5.0.78 — Custom Border Naming and AV1 Unavailable Notice Fixes

- NVENC_AV1, SVT-AV1 and AV1 grain-replacement-only routes disable “Add Border” with gray “Unavailable”; switching back to HEVC/H.264/x265/x264 automatically restores previous border selection.
- AV1 encoding plan ignores inapplicable retained border settings, avoiding previous WinForms unhandled exception; other unsupported combinations still use standard FGS dialog.
- SVT-AV1 film border and Film Grain integration recorded in FGB-04 TODO, remaining prohibited at encoder side.
- Custom border output uses `_FILMUSER_<border name>_S` or `_FILMUSER_<border name>_D` with no GUID/short ID; built-in border naming retained.
- Import naming dialog rejects duplicates directly on confirmation, including case differences and conflicts after replacing illegal Windows filename characters; validates again before import and encoding old borders.
- Only changes display name propagation, output filename and related validation, not accepted FFmpeg filters or GPU compositing routes.

## v5.0.77 — GPU Film Borders and Interactive Composition

- Formally integrates built-in Dark 35mm / Classic Black film borders, custom PNG import/deletion and edge-print text; static/dynamic modes and shake amplitude, speed and random frequency are included in independent GPU preview and encoding configuration.
- Cinematic film composition supports live panning, zooming, X/Y positioning and reset; main “Add Border” button shows style, active highlighting and right-click clearing.
- Fixed Crop page “OK” error `Undefined preset parameter: CINEMATIC_CROP_PRESET`: completed preset validation and optional field compatibility for Simple/Full presets. Explicit selection of 2.39:1, IMAX and other presets takes precedence, particularly when source geometry is near target ratio instead of reverting to “Original Aspect”; manual/visual editing still displays “Custom”.
- “Add Border” GPU preview moves time input, random frame, seek and 1:1 hint together below “Select Video Frame” slider, centered horizontally; border selection, motion sliders, composition, X/Y and Apply order unchanged and moved downward, with increased panel height against overlap. Ordinary Advanced GPU Preview layout unchanged.

- “Preprocessing” button appends actually selected crop preset name (removes ratio prefix, e.g. `[Crop IMAX]`); after manual entry, visual modification or reset becomes `[Crop Custom]`. Preset identity recorded separately, not inferred from aspect ratio.
- Unified control heights and horizontal alignment for two dropdowns and Visual Crop button on the preprocessing Crop page.
- Border GPU Preview X/Y labels and numeric inputs centered as a group; numeric input height matches frame time input, maintaining alignment after window resize.

- Cinematic Style initially disabled by default, with independent global INI setting remembering last toggle; no longer infers default enabled from crop configuration. Retains original crop migration and encoding behavior.
- “Add Border” reuses “Preprocessing” SetEffectButtonState highlight background and ContextMenuStrip right-click clear style; clearing sets only mode OFF, retaining user border assets, motion parameters and composition settings.

- Restored accepted S4 GPU border Vulkan/libplacebo P010 → CUDA → NVENC **all-GPU passthrough**. Reverted 6ac6f389 `hwdownload` intermediate (RTX 4080 4K dropped to 4–5 fps) and 6f9bf215 three-plane mapping experiment, with encoding core matching a6a88201; UI, aperture import, composition, configuration memory and other later features not reverted. Hardware comparison: 2026-11-07 Stable `n9.0.2-48-gd4070a14ce` runs GPU passthrough correctly, same-day Git master `N-128546-g2d7eacee24` reports CUDA external VRAM mapping error. Recommend main FFmpeg point to Stable, Special FFmpeg to Git master (uncheck “Same as Main FFmpeg”); FRUC Vulkan / SVT-AV1-HDR retain Special detection. Existing `FGS_S4_GPU_FFMPEG` test environment variable can independently point to GPU-border FFmpeg. RTX 4080 hardware verification previously completed; later UI changes regression-verified by Windows CI.

- User PNG import aperture initial prefilled size changed to **1650×720**, remembering last successfully imported width/height; cancellation/failure does not change memory; built-in borders and old 1680×748 asset compatibility unchanged.

- “Add Border” adds composition editing mode: drag video within transparent aperture, continuous mouse-anchor wheel zoom, 1.00–3.00× slider, precise X/Y editing and recenter.
- Composition parameters uniformly saved as FocusX/FocusY/Zoom, shared by preview, CPU x264/x265, NVENC and applicable HDR GPU libplacebo routes. Default 0.5/0.5/1.0 retains old FFmpeg geometry graph.
- Border PNG, edge prints and perforations excluded from composition transforms; old dynamic Gate Weave still acts on final composite. Composition mode independent of existing double-click 1:1 inspection.
- Windows CI adds composition parameters/FFmpeg graph, Native mouse-anchor and boundary math checks. Retains deferred FGB-01, FGB-02 and FGB-03 restrictions.

## v5.0.76 — LUT Gallery Display Fix

- Fixed brief display of an incomplete Gallery window before loading when opening it from LUT Workshop.

## v5.0.75 — GPU Preview and UI Improvements

- GPU preview sliders and buttons unified with FGS dark theme; video frame, grain and LUT sliders rearranged, with centered time input, seek and hints.
- Closing FGS main window closes GPU preview windows too, without starting new preview processes during shutdown.
- NVEncC AI interpolation tagged HDR and placed before NVEncC FRUC, compatible with existing presets and independent configurations.
- Main UI quick settings show ellipsis; added feature tips for right-click menu entry.

## v5.0.74 — NVEncC AI HDR Automatic Capability Detection

- Removed NVEncC HDR VFG .enable marker file, directly detects proprietary 10-bit CUDA route code characteristics inside NVEncC64.exe.
- Configuration window displays supported/unsupported/not detected HDR VFG 10-bit results; bottom-right NVEncC hover adds AI HDR ✓/✗.
- Both displays share existing detection result and path/file information cache; updated together when changing path and forcing refresh, without extra GPU benchmark.
- RTX 4080 experimental NVEncC runs HDR interpolation without marker and normal build correctly rejects HDR VFG; original SDR and HDR interpolation routes unchanged.
- Updated docs and release manifest; formal runtime no longer carries obsolete .enable file.

## v5.0.73 — NVEncC AI 10-bit HDR Interpolation

- Progressive PQ/HLG, BT.2020 NCL, TV range, 10-bit 4:2:0 material formally supports AI VFG HDR preservation for HEVC/AV1.
- VFG NUT video pipe and AV1 FFV1 intermediate preserve 10-bit and actual HDR color tags.
- Existing Low/Medium/High and integer 2–8× frame rate choices unchanged.
- PC HDR and 12-bit/4:4:4 HDR do not use HDR VFG; retains existing automatic SDR fallback.
- HDR VFG requires experimental NVEncC verified on RTX 4080 and supplied .enable file beside its NVEncC64.exe; no replacement of the ordinary NVEncC installation.
- HDR static SEI, differing A/V timelines and HLG chroma precision still require further sample-specific verification.

## v5.0.72 — Visual Crop and Resize Order

- Added use-case descriptions to crop presets, plus 1.43:1 and 1.90:1 IMAX ratios.
- Fixed chroma corruption when post-resize cropping 10-bit images precisely at odd origin positions.
- Crop page adds crop after resize. Frame the full resized picture using new canvas dimensions; each coordinate set saved separately.
- Preprocessing adds Crop page for direct mode, aspect ratio and four-side settings or opening Visual Crop. Main UI Cinematic Style fixed to original approximately 2.39:1 letterbox effect.
- Visual Crop supports eight-handle and edge resizing, in-frame movement, independently entered four sides, aspect lock and opposite-edge sync. Added aspect presets, even-dimension alignment and Chinese/English UI switching.

## v5.0.71 — Style Transfer and Preview Experience

- LUT Workshop adds style transfer with automatic reference-image matching, overall strength, color matching, and tonal curves. The main interface shows C/L/S, each of which can be cleared individually by right-clicking.
- LUT Workshop selects a random frame on opening, unifies individual and page resets, and directly exports 33³ LUTs for color correction and style transfer. Preview reuses the current composite LUT and decodes the original image on demand when entering 1:1 mode.
- Advanced GPU preview now accepts BT.709 SDR interlaced material. Composite grading identifies preview strength with an asterisk and an in-window hint; independent LUT strength can still be sent back.
- Live output comparison processes interlaced material according to each stream's field order and distinguishes waits for the first frame, muxing, and final output. The automatic opening preference during encoding can be remembered via right-click.
- CPU and GPU monitor bars add easing; the HDR status bar identifies the OpenSVPFlow PQ/HLG route and CPU10/GPU16 backend.

## v5.0.70 — Live Output Preview

- The default output is now MKV; saved presets continue to select their specified format.
- Output preview opens automatically when encoding begins. Encoding continues if the window is closed, and it can be reopened from the right side of Start Encoding.
- Standard MP4 output supports live comparison, with encoded packets branched into a temporary preview file.

- Added a standalone output preview window with a sliding comparison and side-by-side comparison. It reads actual encoded output frames; PQ/HLG is mapped to SDR in the preview.

- Multistage routes such as AV1 built-in grain display the preview at the final output stage.

## v5.0.69 — LUT Workshop and Reference-Image Grading

- LUT Workshop completes theme and initial drawing before becoming visible and switches to the GPU preview container only when the first frame is ready.

- Fixed a black main-window thumbnail after applying only color correction.

- The Classic Film switch is restored from the current task and retains its state when changing pages or film parameters. Selecting a reference image automatically matches it; the default strength is 35%, adjustable from 0–100%.

- Widened Workshop parameter sliders and displayed the Import and Legacy Color Correction buttons separately. Color grading and Classic Film both start saving in the `FGS_FilmLUT` subdirectory.
- The main interface displays enabled Workshop items as C/L, which can be cleared via right-click. Preprocessing is highlighted when enabled; right-clicking can turn off Bilateral, resizing, or all preprocessing.

- LUT Workshop adds 12 grading controls, current-frame reference-image matching, and 33³/65³ .cube export. Grading parameters are saved with simple or full presets and can also be used in per-file independent configurations.
- Workshop and advanced GPU preview use the same composite LUT. Production encoding continues using the existing LUT route and HDR strategy.

## v5.0.68

- Preprocessing resizing adds Vulkan EWA Lanczos Sharp and single-stage SharpHQ, resizes directly to the target dimensions, and supports PQ/HLG preservation.
- Resize targets add 2×, 4×, 1/2, and 1/4; custom targets accept pixel dimensions, multiples, and fractions.
- Scanned grain strength supports 1–100%, with 1% increments in both the main interface and advanced GPU preview; preview can send the actual strength back.

## v5.0.67 — FGSIM and Digital Grain Advanced GPU Preview (2026-11-12)

- Advanced GPU preview adds four FGSIM levels (Light, Normal, Medium, Heavy) and Digital Grain (0.15–1.00, increment 0.05), directly redrawing the current frame while dragging the strength control.
- Supports PQ/HLG in compatible HDR-preserving combinations. FGSIM reuses the original grain texture and calculation rules, compositing a 10-bit luminance difference for HDR. Digital Grain generates a noise base image with a fixed seed when changing frames; masks and blending are calculated on the GPU when adjusting strength.
- Both modes can be previewed together with a LUT. Press G to toggle grain, and click "Apply to FGS" to send settings back.

## v5.0.66 — Advanced GPU Preview for Interlaced HDR (2026-11-12)

- Advanced GPU preview supports interlaced BT.2020 PQ/HLG. Both the initial opening and subsequent frame changes within the window use BWDIF deinterlacing according to field order and submit a 10-bit progressive frame retaining the original transfer function to the GPU.
- LUT and grain sliders continue to redraw the already-uploaded single frame in real time.

## v5.0.65 — HDR LUT, Color Correction, and GPU Preview (2026-11-12)

- HDR AUTO mode supports high-bit-depth color correction and 3D LUTs. AV1/HEVC NVENC, SVT-AV1, and x265 preserve PQ/HLG output in compatible combinations.
- The five Classic Film sets in LUT Workshop can be used with HDR material, supporting exposure, warmth, saturation, and LUT strength. LUT Workshop and four-way comparison apply effects first, then convert to SDR images for display.
- Advanced GPU preview adds progressive BT.2020 PQ/HLG, with real-time LUT adjustment and source-frame switching. When Windows HDR display is enabled, it requests HDR output; SDR display uses GPU tone mapping.

## v5.0.64 — Targeted Hardware Refresh and HDR Interpolation Fixes (2026-11-12)

- The SVP-GPU, FRUC, and SVT-HDR status-bar buttons recheck only their respective components. Successful OpenSVPFlow plugin updates refresh only SVP capability.
- The NVEncC interpolation detection cache moves to `Utils`. Old caches in the root matching the current tool are migrated automatically.
- Interpolation dropdown width follows the control width. The two OpenSVP options are renamed "Smooth · HDR" and "Balanced · HDR".
- Corrected FFV1 temporary-space estimation for AV1 interpolation queues. High-bit-depth HDR is estimated using 16-bit sample storage; only interlaced sources where interpolation is actually bypassed skip this estimate.
- Corrected the render flag passed to SVP when HDR AUTO converts to SDR. Encoding preview determines the route from input reprobed after trimming.

## v5.0.63 — Automatic HDR/HLG Passthrough and OpenSVPFlow Interpolation (2026-11-12)

- Fixed inconsistent SVP-GPU self-tests between the status bar and online updates: the original status bar passed FFmpeg's `NUL` output target to `vspipe`; both now use the discard target `--` already used by online updates. Old detection caches are invalidated once. Clicking SVP-GPU forces a manual refresh and hovering shows the failure reason. Successful online plugin updates automatically refresh detection once, without repeatedly checking in normal operation.
- Added C/G to high-bit-depth HDR SVP output filenames: `_SVP50C` denotes CPU10 and `_SVP50G` denotes GPU16. AV1, HEVC/H.264, and CPU encoding routes share this convention, avoiding false skips due to identical names when switching backends. Existing SDR 8-bit SVP filenames remain unchanged.
- When HDR/HLG interlaced sources use BWDIF CUDA, BWDIF Vulkan, or W3FDIF, AUTO no longer forces SDR conversion merely because interpolation is enabled. Interlaced input automatically bypasses OpenSVPFlow, FRUC Vulkan, and NVEncC interpolation, performs 2x field-rate deinterlacing, and logs the actual reason.
- AUTO now includes OpenSVPFlow high-bit-depth processing for progressive BT.2020/PQ HDR10; 10-bit BT.2020/HLG is also enabled, preserving the source HLG tag. After updating OpenSVPFlow, the user reported playback tests passed on both HLG + SVP CPU10/GPU16 routes; this is not extended to other untested formats. Incompatible HDR Preserve encoding/interpolation combinations automatically convert to SDR; actual hardware or dependency errors still stop processing.
- The entire HDR status line uses bold green (passthrough), orange (convert to SDR), or red (processing condition error). Removed the vague "some processing bypassed" and "current combination not supported" messages. Completed output directory hints, setting descriptions, and runtime logs.
- Corrected the input-area hint: displays either the source directory or a clickable "Custom Directory" link (opens the configured path in Explorer) based on `OUTPUT_MODE` and refreshes immediately after saving the configuration. A prominent red "File already exists!" appears to the right of the input bar only for an actual same-name output conflict; otherwise it is hidden without adding row height. Hover to inspect long paths.
- The user confirmed this round of testing passed.
- The official package includes the `nightly-20261106-badc0de392ac` Windows DLL pair updated online and tested by the user, with updated hash manifest and native upgrade instructions. The user reported the old DLLs showed a black/green right half on HLG GPU16, while GPU16 and CPU10 both passed with the new DLLs. Both DLLs are byte-for-byte identical to the upstream Windows release assets for the same tag.

## v5.0.62 — OpenSVPFlow HDR10 High-Bit-Depth Interpolation (2026-11-11)

- The existing SDR interpolation workflow is retained. Explicit HDR Preserve with progressive 10-bit PQ/BT.2020 4:2:0 input supports OpenSVPFlow 0.1.3 high-bit-depth rendering. Advanced settings default to GPU16 and also allow CPU10; both use a separate P8 copy for optical flow analysis, while rendering and Main10 output are not reduced to 8-bit.
- AV1 interpolation FFV1 intermediates are now 10-bit; HEVC/AV1/CPU share SVP Producer arguments. FRUC, NVEncC, and interlaced bypass rules are unchanged. Unsupported HDR input explicitly stops.
- FGS private VapourSynth installation and online plugin updates now use R82 + BestSource 21.0, upgrading the existing .venv in place and preserving configuration. Added CPU10/GPU16 high-bit-depth plugin detection to avoid misidentifying old plugins.
- Corrected a false execution-stage notification triggered by the HDR10 enable flag: actual activation is marked "OpenSVP HDR10 enabled"; "OpenSVP bypassed" only appears when interlaced input is genuinely bypassed. Execution notifications now also distinguish GPU16 from CPU10 rendering.
- Fixed a real-world CPU10 startup failure: this branch explicitly passes `cubic:0` to avoid `SVSmoothFps: 'cubic' mode isn't available with CPU rendering`; GPU16 and SDR retain their `cubic:1` settings. The user confirmed other tests OK after adapting CPU10.
- CPU10 advanced settings are mutually exclusive: selecting CPU10 in full or quick SVP settings automatically clears and disables "Experimental High-Speed Analysis" and "Lean Super", which become selectable again when switching back to GPU16. Saving enforces `SVP_EXACT=true`/`SVP_LEAN=false`. The shared Producer also enforces CPU10-compatible arguments for old presets and queue snapshots; GPU16 or SDR execution parameters are unchanged.
- User hardware verification: HEVC HDR10 29.97→59.94 fps with GPU16 on a T600 output 1237 frames, exit 0. After fixing cubic and parameter conflicts for CPU10, the user reported other SVP tests OK; GUI mutual-exclusion testing was also accepted. Python syntax and simulated SDR/GPU16/CPU10 pipelines passed; A/V sync, HDR metadata, and other hardware combinations not individually confirmed are not extrapolated.
- The package retains the OpenSVPFlow DLL baseline used in this round of testing and records SHA-256 for both DLLs, with guidance for in-place upgrades, verification, and rollback of the native R82 environment and DLLs. Online updates still fetch the latest upstream matching Windows plugins, perform staged self-tests, and roll back failures.

## v5.0.61 — LUT/Grain Operation Order and Classic Film Naming

- Rearranged the right side of the main interface to LUT → Grain → Advanced GPU Preview and exchanged the layout proportions and margins of the two sections; LUT/grain processing order, parameter binding, presets, and encoding workflow remain unchanged.
- Restored Kodak/Fujifilm brand prefixes for the five Classic Film sets in LUT Workshop. Temporary CUBEs generated by direct application and default manually saved filenames both use the film name plus an 8-digit random hexadecimal suffix rather than long generic GUID names.
- Updated the advanced-settings startup regression check for the current seven-page interface. The user has confirmed commonly used functions passed testing; this does not claim verification of all hardware, formats, or combinations.

## v5.0.60 — Fix Missing Classic Film LUT Runtime Assets

- Fixed v5.0.59 Stable omitting `_LUT_Tools/FilmLut`: the five Classic Film CUBEs, `profiles.json`, licenses, and source notes are packaged together. The official source itself had not lost these files.
- Before publishing, the Windows runner directly checks the final Stable ZIP for all five CUBEs and accompanying metadata and stops publication if anything is missing, avoiding omissions when checking only the source stage.
- LUT Workshop preview and encoding algorithms, parameters, interface, GPU cache, HDR/SDR, and other validated features are unchanged.

## v5.0.59 — LUT Workshop, Color Correction, and GPU-Cached Preview

- The main interface now offers "LUT Gallery" and "LUT Workshop" side-by-side. The Workshop integrates the former color correction, frame selection timeline, and LUT strength with two pages, including "Classic Film". Five SDR BT.709 film combinations generated offline by Spectral Film LUT support exposure, warmth, and saturation adjustment without running the upstream standalone 200 MB program; Classic Film is SDR-only, and the existing HDR processing branch remains unchanged.
- Workshop supports LUT strength in 1% increments, press-and-hold original-image bypass (including Space), double-click switching between native pixels at 1:1 and fit-to-window, and dragging to pan. Saving a film LUT/recipe is independent of "Apply"; Cancel does not overwrite main-window settings.
- Fixed stutter during 1:1 dragging caused by repeatedly launching FFmpeg to extract frames, crop, grade, and generate Bitmaps: caches the complete original and graded frames. WPF GPU textures are used only for display and panning, without repeated decoding/LUT calculation/texture uploading. If hardware graphics composition is unavailable, falls back to cached GDI drawing, freeing VRAM and image handles on window closure.
- Parameter or time changes continue to use the existing FFmpeg filter chain for preview, without adding a GPU grading algorithm. Standalone libplacebo+D3D11 advanced preview, production encoding color/LUT math, configuration, HDR/SDR, and encoding parameters remain unchanged.
- Automated checks passed: complete .NET Framework v4.8 compilation, Framework API audit, 5,586 film LUT numerical assertions, and 12 panning cache architecture checks. The user tested on T600 4 GB: smooth 1080p panning, strength/parameter refresh about 600–700 ms, switching to 1:1 about 500 ms, and initial frame extraction about 1–1.8 seconds, without anomalies. RTX 4080 was not yet tested on this version.

## v5.0.58 — Enhanced AV1 Quick Transcoding and Grain Baking

- Extended "AV1 Bake..." into quick transcoding of finished AV1 videos: HEVC NVENC, H.264 NVENC, CPU x265, and CPU x264, each showing its applicable advanced encoding settings. CQ/CRF, VBR, Preset, Lookahead, Multipass, HEVC SFE, and hardware decoding controls reuse existing parameter validation and remember encoder switches. Original AV1 grain synthesis logic and main encoding routes are unchanged.
- HDR10 AV1 can be baked to HEVC NVENC Main10 or x265 Main10, preserving PQ/BT.2020 and Mastering Display, MaxCLL/MaxFALL actually present in the source; output is committed only after checking the actual bitstream, without forcing SDR conversion. H.264 8-bit still explicitly rejects HDR preservation, without fabricating static information absent in the source.
- Added an optional experimental AV1 NVDEC grain synthesis route with actual per-file CUDA hardware decoding prechecks. HEVC NVENC additionally permits 8-bit AV1 to convert NV12→P010 in VRAM via `scale_cuda` before Main10 encoding. The 10-bit passthrough route is retained. Incompatible combinations are disabled based on encoder capability; precheck failure does not silently fall back.
- AV1 baking integrates shared queue timing and detailed completion records, supporting single/multiple files, actual encoding parameters, and per-item outcomes. Startup preparation failures end timing correctly. The queue logging switch continues to follow the existing settings.
- "Selected Video Information" consistently shows actual SDR/HDR bit depth. Scan tags appear only when an explicit value is present and are placed at the end of the line; unknown status no longer displays "Scan tag —". Video stream bitrate that cannot be reliably detected remains unknown instead of being fabricated using stale MKV statistics tags.
- The AV1 baking entry point is enabled only when the selected video and pending queue are confirmed to be AV1. The button is grayed out for non-AV1, mixed queues, or files awaiting probing, and refreshes automatically when adding/removing/switching files, probing completes, or queue state changes. AV1 validation before execution is retained.
- The user confirmed the main AV1 baking transcode routes, R3 queue functions, R4 8-bit→HEVC Main10 NVDEC, and R5 information-bar adjustments on RTX 4080. This feedback does not imply pixel-for-pixel identity between all NVDEC Film Grain and libdav1d output, or verification of all HDR sources or encoding parameter combinations. The official runtime is built and audited by the Windows runner.

## v5.0.57 — Advanced GPU Real-Time Preview

- Added standalone advanced GPU single-frame preview: AV1/SVT built-in film presets and Grain Table, scanned Grain Plate for HEVC/H.264/x264/SVT, and 3D LUTs support immediate sliding preview in one window. Applying sends strength back to the existing main interface; Cancel leaves parameters unchanged. Production encoding core and the original four-level preview are unchanged.
- AV1 parametric grain and LUTs can be adjusted in 1% increments; Grain Plate uses 5% increments. The window remembers position/size, selects an initial frame randomly, and provides precise time jumping and random frame reselection. Supports limited-range progressive SDR BT.709 only. ISO/Digital/FGSIM, HDR, and continuous playback remain handled by existing functionality.
- Optimized positioning and parallel frame extraction of ProRes Grain Plates in looping material to avoid decoding linearly from the beginning of a long video each time. The user tested on RTX 4080: grain frame extraction reduced from about 3–4.5 seconds to about 0.28 seconds, with initial video frame extraction about 0.7 seconds. Slider adjustment requires no new frame extraction; appearance is close to production output, without guaranteeing pixel-for-pixel equality.
- Official Windows release pipeline adds MSYS2 UCRT64 compilation, collection of helper EXEs and recursive DLL dependencies, libplacebo licensing, and package contents validation. Stable includes a standalone runtime directory; Source includes the C source, build scripts, and tests. Existing encoding workflows and Legacy isolation are unchanged.

## v5.0.56 — Quick Settings and Improved Window Rendering

- Audited rendering strategies window by window: full advanced settings, all quick settings, and normal configuration dialogs reuse the settings-window compositing buffer. Long list/log windows buffer only their backgrounds and static operation areas; image/playback windows and the main window retain existing partial-buffer strategies.
- Fixed native child controls flashing white on the first and subsequent openings of the SVP quick dialog. Unified normal settings rendering; preview optimizes only the toolbar, without changing encoding or parameter logic.
- Fixed old presets and bundled initial presets missing NVENC_AI_MODE preventing the preset window from opening. Adds medium to the copy during reading, without rewriting the original file. Existing quality values are preserved; invalid values and other missing required fields are still rejected.
- HDR and interpolation quick buttons now open their respective feature dialogs, with consistent buttons and themes. Both OpenSVP modes share SVP parameters; FRUC Vulkan and NVEncC AI are displayed separately, and NVEncC FRUC explicitly has no independent advanced parameters.
- Existing controls and defaults are reused. Quick dialogs only save or restore parameters for the current feature. Full advanced settings are retained, with no changes to encoding execution logic.

## v5.0.55 — Optimized Initial Rendering of Advanced Settings

- Removed the analysis-strategy dropdown's independent 360-pixel width so it follows the control width, consistent with other dropdowns on the page.
- Advanced-settings window and all tabs set their theme backgrounds early and buffer background drawing. The target page is selected after batch completion of control layout and theme application, improving white-background flashes on first opening or quick-entry opening.
- No changes to encoding parameters, control layout, page saving, restore defaults, or hardware detection logic.

## v5.0.54 — Interpolation Settings Layout

- OpenSVPFlow parameters are centralized in the left column, with FRUC Vulkan and NVEncC AI grouped in the right column. Control sizes, alignment, and keyboard order are unified.
- Removed the persistent explanatory paragraph on the interpolation page; descriptions and limitations are incorporated into the relevant control tooltips. Settings, dependencies, restore defaults, and execution arguments are retained.

## v5.0.53 — Unified Dark Dialogs and Documentation Cleanup

- Long-message dialogs use the existing native dark scrollbar theme and reapply it on handle recreation.
- Unified dialogs now have a width of 400 logical pixels, with the text and dialog sharing a background color and the button group centered.
- Unified in-app confirmation, information, warning, and error popups into dark windows, reusing existing themed controls. Buttons, default focus, and return values are retained; long texts can be scrolled and copied.
- Moved explanations of AV1/SVT, HDR, LUT/CC, and intermediate files that preceded the two screenshots back to their respective sections; only the introduction and CHANGELOG link remain at the top.
- Documented the boundary for content before README screenshots in the project conventions.

## v5.0.52 — Optional NVEncC Interpolation

- The status bar displays NVEncC version and detection status independently; hovering shows FRUC/AI, clicking refreshes only the optional tool.

- Renamed displayed interpolation options: only FRUC Vulkan is labelled HDR; neither NVEncC option carries the SDR suffix. Processing scope and detection rules remain unchanged.

- Fixed long help output being truncated at 64 KB and causing FRUC to be incorrectly reported unavailable. Explicit compile flags are recognized first and the optional tool detection cache is refreshed.

- Optional NVEncC directory, on-demand version/capability cache, two SDR interpolation options, and AI quality setting.
- Reuses existing binary pipelines, A/V timeline, failure/cancellation cleanup, and retains the original encoding core and cache stages.
- Explicit integer AI multipliers and blocks for HDR preservation, interlaced, and high-bit-depth SDR; known unsupported hardware is not enabled.
- Synchronized configuration snapshots, per-file queues, presets, and encoding preview; no release or remote modifications.

## v5.0.51 — HDR Preview Fixes and Unified Preview Displays

- Uniformly constrained color-grading window, LUT base frame, and four-level comparison image resizing to even width/height, fixing zscale sampling-size errors when an HDR preview has odd dimensions. Production encoding dimensions or color routes are unchanged.
- Grain Table preview supports unsigned 64-bit timestamps, skips zero-duration events, and retains model inheritance. This fixes an Invalid grain event error when previewing bundled Netflix tables from non-zero start times. Out-of-order events, malformed data, or absence of valid coverage still fail explicitly. Original tables and production encoding routes are preserved.
- When confirming the grading window, the original video reference frame from the last successful preview time is returned to the main window to refresh the LUT thumbnail. Cancel or absence of a successful frame preserves the original image. Reference frames include neither CC nor LUT to avoid duplicate application; they are cached by time and reused on parameter adjustment.
- Parametric and pixel grain uniformly display 1/4 through 4/4 and current strength; Digital Grain and FGSIM retain actual numbers/levels. Strength percentages are no longer easily mistaken for overall progress. Generation algorithms, commands, and stages are unchanged.
- Cleaned up current preview instructions and outdated HDR limitation wording. Existing encoding, hardware-decoding fallback, hardware caching, and standalone AV1 no-reencoding functionality are retained.
- Local short tests of FFmpeg composited image dimensions, Grain Table data/timeline checks, and source-difference checks completed. The user reported unified preview display passed. This environment had no .NET compiler; source checks are not counted as Windows builds or actual RTX4080 encoding tests. Official packages continue to be built by the Windows runner.

## v5.0.50 — HDR Color Correction and LUT, SVT AV1 Input, UI Refresh

- AV1/HEVC NVENC, SVT-AV1, and x265 support LUT and CC with explicit "Preserve HDR"; fixed the NVENC HDR branch bypassing LUT and showing an incorrect bypass hint. HDR CC uses 16-bit YUV calculations, passing neutral parameters directly through; HDR LUT uses explicit matrix/range conversion and 16-bit RGB processing. SDR algorithms, AUTO, and explicit SDR conversion strategies are retained.
- The color-grading window and four-level LUT comparison perform the respective HDR processing before converting to SDR for display, and explain this display purpose. Four-level comparison continues to compare LUT only, excluding CC. The added cache is single-frame high-bit-depth, without adding a production encoding stage or whole-video media file. Source MDCV/CLLI follows existing preservation capability without fabrication or remeasurement.
- SVT external parametric grain accepts AV1 input instead of rejecting it solely by format. libdav1d disables source grain synthesis, and only grain frame side data is removed to avoid baking the old model before applying the new one. Hardware-decoding requests explicitly fall back to software, while GPU filters remain. Grain OFF, dedicated baking, and standalone no-reencoding replacement are unchanged.
- Fixed menu flicker and strength slider white-background flicker when switching encoders or software/hardware backend in the grain section. Reselecting the same encoder/backend no longer rebuilds controls; menu numbering, defaults, and saved selection are retained.
- Fixed HDR hints incorrectly reporting SDR conversion when SVT/x265 starts or switches before unrelated parameters are ready. After saving Resize, Grain Table size filtering, current selection, and HDR hint refresh immediately without switching other controls.
- Fixed subsequent preparation or validation errors still reporting exit_code=0 after a successful previous stage. Retains the original exception and reports a nonzero result.
- Updated main README, runtime package notes, localized hints, and release notes, removing outdated wording about AV1 HDR not being fixed. Continued temporary delivery file exclusion rules.
- The user confirmed in normal use on the current T600 laptop that anti-flicker UI, SVT AV1 source processing, and picture output for HDR+LUT+CC+grain passed. These reports are not extended to actual testing of RTX4080/NVENC or all combinations.
- Local checks completed: 46-module C#5/.NET Framework4.8 reference compilation, HDR status/command checks, grain-bearing AV1 decode reference, 10-bit gradient and LUT short filter tests, selective side data, and exceptional-exit checks. Windows runner official build results are determined by the release workflow; no SVP/FGSIM capability is added, and dynamic HDR preservation is not expanded.

## v5.0.49 — SVT / x265 Preserve HDR by Default

- SVT and x265 AUTO preserve HDR by default; removed restrictions rejecting preservation solely due to source encoding, bit depth/subsampling, hardware decoding, frame rate, resizing, framing, or incomplete static information. GUI, CLI, and unified/independent queues share the decision logic, with synchronized UI hints.
- Explicit SDR conversion and known SDR grading/LUT, CPU FGSIM shader, and OpenSVPFlow routes still convert or explain conflicts according to actual capabilities. Existing FRUC P010 precision validation and fail-stop behavior are retained. x264 HDR strategy remains unchanged.
- Existing HEVC PQ source MDCV/CLLI is passed field-by-field to SVT mastering-display/content-light or x265 master-display/max-cll, using each encoder's required units without fabricating absent values. If x265 lacks CLLI, its default zero placeholder is disabled. HDR is still preserved when static information cannot be read; complete color labels are not treated as proof that all metadata is preserved.
- Fixed PathTooLongException caused by SVT parametric grain intermediates repeatedly inheriting long source names. Internally uses short names inside unique task directories; official output naming remains unchanged. Corrected pre-grain validation logs, no longer claiming complete static OBU verification.
- Adds no video encoding or whole-video media files. Continues using fixes for NVENC HDR, grain strength optimization, no-reencoding grain functionality, and hardware caching. Long-path limitations for shared preview trimming, final output, and extremely deep temporary directories still exist and are documented in README.
- Windows/RTX4080 user confirmed SVT HDR and path fixes in normal use; actual x265 output was 720p Main10, BT.2020/PQ, retaining Display P3, 0.0001–1000 cd/m², MaxCLL 1505/MaxFALL 1012, and the user confirmed normal picture output.
- Local checks completed: 46-module C#5/.NET Framework 4.8 reference compilation, SVT/x265 strategies and command plans, grain-stage/strength regressions, extraction and merging of source static values, and actual HEVC SEI/color/frame-count checks for four x265 short clips. Official Windows runner build results come from the release workflow; the checks above are not extended to DV/HDR10+ dynamic metadata or arbitrary combinations.
- Release exclusion rules cover this round's temporary instructions, manifests, path reports, and delivery ZIP, keeping them out of official runtime and source release packages.

## v5.0.48 — AV1 HDR Static Metadata Preservation

- Retains v5.0.47 SVT parametric grain, unified defaults, and menu order; hardware detection and caching strategies are unchanged.
- Corrected the entry point for NVENC AV1 HDR static metadata preservation. Separated it from frame-rate handling so it no longer skips due to hardware decoding, black-bar masking, resizing, interpolation, or grain selection. Reads real source metadata at the start, writes it during final muxing, and checks actual AV1 OBUs.
- Preserves MDCV or CLLI individually when only one exists in the source; does not fabricate missing fields or reject ordinary HDR input for their absence. Removed the source 10-bit/4:2:0 restriction applied solely to metadata reading. The original strict SVT reading entry point retains its behavior.
- Reuses existing encoding, grain strength, and pipeline/muxing processes, without additional full-video media intermediates or encoding. HDR→SDR does not use this HDR writing process. Standalone no-reencoding addition/replacement of AV1 grain remains separate.
- Existing frame-rate execution rules are unchanged. Retains prior controlled SOURCE/KEEP and MP4 last-packet-duration fixes, and NVENC HDR ISO strength below 100% continues using the original CFR route.
- Six groups of local plan comparisons confirmed unchanged original encoding parameters, covering hardware decoding, black-bar masking, both plus preset 75%, grain OFF, and digital grain. Actual returned IVF validated writing/muxing with complete/partial/missing static metadata and unchanged decoded images. Reference assemblies for 46 modules compiled successfully. These checks are recorded separately from user hardware testing below; the formal Windows runner build is still determined by release workflow results.
- RTX4080 Windows user actual acceptance passed: AV1 HDR + hardware decoding + black-bar masking + preset grain, also passed with additional resizing. This is actual usage feedback, not proof of all processing combinations or byte-for-byte identity of all metadata.
- Cleaned up README and this round's test-file cleanup rules; individual round encoding test packages are no longer bundled. Official runtime package continues to be built by the Windows runner.

## v5.0.47 — SVT Parametric Grain and Limited HDR10 Preservation

- SVT-AV1 adds Film Preset / Photon ISO / Grain Table, reusing grav1synth 0.2.2 and grain strength handling. SVT internal grain is disabled to avoid adding grain twice. Older pixel-grain modes are retained.
- Unified default AV1 family and recommended film presets; uses SVT when NVENC AV1 is unavailable. Preserves explicit selections in existing presets/queues without redundant hardware detection.
- All grain menus arranged in the relative order Film Preset, ISO, scanned grain, Grain Table, Digital, GPU Film Grain, showing only existing capabilities of each route. Storage numbers and defaults are preserved.
- SVT parametric grain uses one CPU encode, outputs clean MKV, then applies the model and stream-copies into the output container. Audio is processed once according to the output strategy. Retains existing NVENC disk-write optimization and strict fallback conditions.
- Fixed SVT parametric-grain output redirection falsely reporting a changed execution boundary with legal path/quoting forms.
- When HEVC probing lacks color fields, bounded VUI evidence supplements missing fields without overwriting explicit conflicts.
- Conditionally enables SVT preservation for ordinary HEVC HDR10: software decode, source frame rate, no extra picture processing, and grain OFF or external parametric model. Checks input MDCV/CLLI and actual output metadata OBUs; stops on failure without fabricating metadata.
- Windows/T600 short tests cover HDR10 grain OFF, Film/ISO/Table 100% and 50%, MP4, controlled variable frame rate, audio copying, model failure, and cancellation before application. In-progress cancellation, arbitrary long videos, and all processing combinations are not thereby validated. Final menu ordering completed local compilation and numbering checks; Windows build/actual UI still require pre-release confirmation.
- Scope of HLG, DV, and HDR10+ preservation is not expanded. Parametric grain when reencoding AV1 sources is not yet enabled. Standalone no-reencoding functionality is unchanged.
- Known issues: NVENC AV1 HDR static metadata loss and constant frame-rate issues are not yet fixed and await separate RTX 4080 investigation. HDR ISO strength below 100% may use the original full-video strength fallback; see README for associated intermediate files and seed behavior.

## v5.0.46 — Reduced Repeated AV1 Disk Writes and Improved Startup Cache

- Some simple, progressive SDR, fixed-cadence MOV/MP4 sources with grain/interpolation disabled can directly output AV1 containers, avoiding clean IVF and separate remux. Retains audio, chapter, and MKV ancillary-stream mapping strategy and reuses existing source-clock adaptation. Strict eligibility; complex cases keep the original route.
- With the same FFmpeg, a simple progressive SDR FRUC route with grain disabled can connect directly to AV1 encoding, avoiding an FFV1 intermediate. Retains IVF/remux and existing 8-bit 4:2:0/millisecond time-base boundaries; interpolation precision strategy is unchanged.
- In normal encoding with grav1synth 0.2.2, progressive SDR, and no interpolation, Photon ISO below 100% strength can extract a static model from a small prefix of the actual clean bitstream, scale it, and apply it to the whole video only once, reducing full-video grain IVF, inspect, and second apply. If the model/context requirements are not met, selects the original route before full-video application; cancellation stops immediately.
- ISO logging clearly distinguishes encoding/muxing routes from grain metadata routes and explains that the stage count before model inspection is tentative to avoid confusing changing stage counts with duplicate processing.
- Long filenames in the main file list now use middle ellipsis according to the actual column width, preserving the beginning and more trailing text for easier recognition of suffixes/version numbers. Full names, paths, sort keys, and tooltip contents remain unchanged. Supports light and dark themes.
- Successful startup logs display only the GPU name, removing incomplete AV1/HEVC markers; capability status and failure diagnostics are retained.
- Ordinary FGS EXE replacements no longer invalidate the two layers of native capability caches. Uses an independent detection-rule version and is strictly compatible with currently valid old startup caches. Changes to environment, tools/DLLs/plugins, related strategies, forced manual detection, and failure retries are retained; confirmed successful caches do not trigger repeated detection.
- GUI and CLI continue to share the processing core. No additional hardware probes, no changes to other encoding routes, HDR metadata, or early cleanup policies. Optimization scope is not expanded merely for workflow unification.

### Verification Scope

- Six old/new actual-core comparisons with 4-second 720p samples passed on RTX4080 Windows, covering MP4/MKV, integer/fractional frame rates, and two groups of ISO/strength/chroma settings. Expected reduction in whole-video intermediates, old/new picture/audio hashes, complete ISO tables, and packet timelines passed.
- Three groups covering the official shared preparation entry point, CUDA hardware decode selection, and official executor passed. Registered temporary files were cleaned up completely. Maximum difference in old/new packet PTS/duration was 0. Source audio in MKV has about 0.333 ms quantization deviation, which cannot be described as zero deviation relative to the source.
- 53 local processing/filename checks and 29 isolated cache checks passed. Cache checks use simulated environment and detection results; filename checks use simulated character widths. Reference assembly compilation and Framework API audit passed. Official products continue to be built and audited by the Windows runner.
- UI/cache logic checks do not replace validation of all Windows font/DPI/registry environments. Short-sample results are not expanded into acceptance of all GUI interactions, multiple tracks/attachments, HDR/VFR/SVP, hybrid graphics, or sustained long-video resource behavior.
- The short-video ISO route has fixed preparation overhead, and some 4-second samples in this round were slightly slower. No acceleration promised for all lengths or untested percentages inferred.

### Retained Boundaries and Known Items

- Direct-container/direct-FRUC routes are currently enabled only for simple sources passing the existing MOV fixed-timetable check. Many files with reordering/edit lists and MKV sources continue using the old route.
- The occasional previously missing full-path hover tooltip is not claimed fixed in this version; middle ellipsis does not change the tooltip source.
- AV1 NVENC MDCV/CLLI metadata remains a separate outstanding issue. HDR, high-bit-depth, SVP, and similar precision/compatibility policies have not been comprehensively altered.

## v5.0.45 — Vulkan GPU Binding and Simplified Capability Area

- Fixed Vulkan device selection on hybrid graphics systems: reuse the NVIDIA GPU name from existing hardware detection to avoid confusing Vulkan device 0 with NVENC/CUDA device 0. Covers Resize, scanned grain, HDR Tonemap, Vulkan deinterlacing, FRUC, FGSIM, related previews, and capability checks.
- Removed the path trying device 0 after FGSIM verification failure; initialization failure on the specified GPU does not switch to integrated graphics. Existing explicit software-processing fallback remains; the device selection itself adds no probes.
- Relevant caches distinguish selected GPU/new strategy to avoid using results from another GPU; first update allows a one-time refresh. Task logs add the requested Vulkan GPU name.
- Simplified bottom capability area with separators for NVENC, interpolation components, and special SVT builds, without category headings. Retains H.264, HEVC, AV1, AV1-UHQ, FRUC, SVP-GPU, and SVT-AV1, with dependency notes available on hover. Removed x264 and High10 status items.
- Removed five startup x264 capability tests and related cache fields, interface/preset restrictions. CPU encoding options are no longer disabled by the hardware capability cache. Advanced High10 option and pre-execution validation are retained; configuration capture no longer silently disables that option based on old capability results.
- Restored the confirmed two-page Preprocessing UI (Filter/Resize), widened dimensions, consistent gray explanatory text, and per-page restore defaults. Fixed the baseline issue of an omitted UI patch during release preparation.
- Main window uses its default dimensions as its minimum size, allowing enlargement only. Previously saved smaller sizes are automatically raised to this minimum. Reverted delayed column-width correction and forced width refresh added for the startup horizontal scrollbar to prevent a white bar appearing and then disappearing. Windows appearance awaits real-world confirmation.
- This round does not change scaling algorithms, grain strength, pixel format, encoding quality parameters, or timestamp processing. The QueueHistory fix in the Windows build manifest is retained to avoid omitting the queue-record module in release builds.

### Verification Scope

- Compilation completed using Microsoft .NET Framework 4.8 reference assemblies; 28 actual parameter construction/device-strategy checks and Framework API audit passed.
- Returned T600 Windows logs confirm that both HEVC NVENC and x264 Vulkan processing selected NVIDIA T600 Laptop GPU; two 30-second tasks each completed 721 frames and exited normally.
- The logs above cannot prove the absence of pixel anomalies. Picture regressions for all combinations with the original flicker issue are not yet complete; no promise that "all flicker has been eliminated." RTX 4080 regressions for this round await hardware confirmation.

### Known Pending Issues

- The full-path hover tooltip in the file list is still occasionally missing.
- Missing AV1 NVENC MDCV/CLLI metadata remains a separate outstanding item, untouched this round.

## v5.0.44 — Queue Display and Completion Records

- Fixed file lists sometimes becoming black, requiring mouseover to display, or having misaligned rows when restoring/switching back to the main window after prolonged heavy load. Retains queue contents and normal scroll position.
- Added total queue duration, counting preparation, file switches, and finalization from the Start click and retaining the result after completion or cancellation. Logs distinguish the last item's duration from total queue duration.
- Added a default-off "Show detailed records after queue completes" option below the file list. Records input/output, status, processing items, actual execution stages, completion time and duration for each item, with overall queue duration, file statistics, and total successful output size. In unified mode, workflow is grouped at the end and matching workflows are merged; independent mode displays each item. No popup on deliberate cancellation.
- Completion records use a themed 16:9 default window, without native bright text borders and scrollbars. Color levels, sections, and whitespace distinguish information; supports scroll wheel/keyboard browsing and copying the entire text. Removed the summary row at the bottom of real-time encoding monitoring and balanced spacing.
- Fixed the ability to select "AV1 No Reencoding" for non-AV1 material under independent configuration. The option is only available when a single selected item is confirmed to be AV1. File switching and configuration restoration synchronize checks; retains pre-start validation with no new hardware checks or media probing.
- The user accepted display restoration after heavy load, completion record layout, and AV1 entry-point fixes in this round. 28 records/eligibility logic checks, light/dark-theme rich-text data checks, Framework compilation and API audit passed. Verification conclusions are limited to tested combinations.

### Known Pending Issues

- The full-path hover tooltip in the file list is still occasionally missing; this version does not claim it is resolved.
- Missing AV1 NVENC MDCV/CLLI metadata is a separate outstanding item; modification scope has not expanded this round.

## v5.0.43 — Resize Picture Dimensions

- Added Vulkan/libplacebo Lanczos picture resizing with 720p, 1080p, 1440p, 2160p, and custom dimensions, disabled by default. Preserve display aspect ratio is enabled by default, with support for SAR and even alignment.
- Resize is integrated into all six main encoding routes, unified/independent configurations, simple/full presets, encoding preview, and four-level grain preview. Old presets without recorded Resize settings default to disabled.
- Actual framing crop occurs before resizing; new grain is generated at the final dimensions. Automatic bitrate, subtitle layout, and grain buffers use output dimensions, adding the filename suffix _RSwidthxheight.
- The Preprocessing window is split into Filter/Resize pages, with unified explanatory text colors and separate restoration of defaults for each page. Fixed right-side controls and bottom buttons being obscured in narrow windows while retaining window position/size memory.
- When hardware AV1 is not supported, manually selecting AV1 automatically enables CPU·SVT. Startup hardware fallback strategy is retained, reusing the existing capability cache and adding no probes.
- Output frame rate defaults to "Keep Source Frame Rate"; existing presets continue to restore recorded settings. Original deinterlacing and interpolation frame-rate restrictions remain unchanged.
- Native Windows build and Framework API audit passed, as did 10 groups of dimension/frame-count/timestamp and HEVC PQ/HLG 10-bit tag checks, and the user's manual acceptance. With Resize disabled, 24 encoding plans match the original baseline. Verification conclusions are limited to tested combinations.
- Existing HDR, hardware decoding, and interpolation processing architecture is retained; missing AV1 NVENC MDCV/CLLI metadata remains a separate outstanding item, unchanged here.

## v5.0.42 — Preprocessing Framework and CPU Bilateral

- Added a "Preprocessing" settings window with CPU Bilateral filtering as the first feature, disabled by default. Default enabled parameters are sigmaS=3, sigmaR=0.05, planes=1.
- Preprocessing supports persistent parameters, unified/independent configurations, per-task snapshots, and simple/full presets. Old configurations and old presets are compatible as disabled.
- Bilateral integrates with the existing six encoding routes, encoding preview, and four-level grain comparison, before grading, LUTs, and new grain. Retains existing hardware/software frame conversion and encoder output formats.
- Added a full-width Preprocessing button at the top of the encoding area, showing [bilateral] when enabled. Subtitles move before framing options, and the encoding settings move down by one row.
- The settings window uses the existing dark theme with OK/Cancel, restore defaults, and memory for window position and size. Actual FFmpeg support for CPU 10-bit bilateral is checked before execution.
- Windows build, Framework API audit, and 303 automated checks passed. UI regression automation passed after fixing test controls, and the user's manual acceptance passed. Verification conclusions are limited to tested combinations.

## v5.0.41 — Automatic Baking Bitrate Display

- The AV1 grain baking window in automatic mode displays the actual calculated target bitrate, updates with the selected baking encoder, and no longer grays out a fixed 16000 placeholder.
- Clarified that automatic bitrate uses the source video's frame rate and the normal tier. If targets differ across multiple files, displays their range; the numeric field displays the lowest value.
- Switching between automatic and manual retains manual input; encoding parameters and other processing workflows remain unchanged.
- Baking bitrate display and switching passed the user's manual testing.

## v5.0.40 — Faster AV1 Grain Strength and Completed Preview Coverage

- Accelerated AV1 grain strength below 100%: external Grain Tables and 14 built-in film presets first scale the original table, then write grain once, eliminating whole-segment model extraction and the second video-stream rewrite dedicated to strength adjustment. Shared by ordinary encoding and no-reencoding addition/replacement; original routes retained for 100% and ISO.
- AV1 Film Preset, ISO, and Grain Table four-level previews support non-AV1 sources such as H.264 and HEVC. Accurately extract up to 40 frames into one temporary AV1 segment shared by all four levels, prioritizing existing NVENC capability and using software conversion when AV1 hardware encoding is unavailable.
- Four-level preview for built-in presets and external tables reads the original tables directly, eliminating model extraction and retaining complete event timelines and final-segment continuation.
- Standardized percentage grain strength to start at 15% in 5% increments; four-level comparison uses 15% / 40% / 70% / 100%. Preview selections match main-window values; FGSIM retains named levels.
- Restored the missing "AV1 No Reencoding · Add/Replace Film Grain" entry in the encoding dropdown and supports switching back to ordinary encoding.
- Built-in preset data corresponds to grav1synth v0.2.2. Actual application consistency across all 14 models and application/decoding after optimization were tested. The design in which presets continue using the final model after about 10 seconds, with random seeds still incrementing, is unchanged.

## v5.0.39 — Real-Time Encoding Monitoring

- Added real-time encoding monitoring in the task-log area, preserving logs on the left and displaying encoding statistics and a green bitrate curve on the right.
- Displays CQ/CRF/VBR, feedback Q, FPS, Speed, ETA, video position, encoded output size, total elapsed time, and a summary of grain/LUT/interpolation/HDR strategies.
- Interval bitrate is calculated from exact output bytes and changes in video time; the curve retains the last 240 samples. Average and peak are displayed, with UI redraws at most once every 500 ms.
- Retains the encoding-stage curve and statistics during AV1 grain writing, muxing, and after task completion to avoid mixing in muxing speed. Fixed stage hints remaining at Preparing and statistics cleared due to mixed-precision sampling.
- Simplified redundant speed displays, hid the log scrollbar, and adjusted left/right layout and bitrate scale within the box. Complete logs and copy entry point remain available.
- Encoding parameters and grain processing chains remain unchanged.

## v5.0.38 — Grain Generator Entry and Documentation Fixes

- Added a Film Grain Generator project link to README's free Grain Plate resources so users can generate their preferred grain effect files.
- Added a recommended generator hint below scanned grain strength in the main window, with only the project name hyperlinked; text uses the light/dark-theme informational colors.
- Added a [?] link for grav1synth on the configuration page, opening the homepage of the grav1synth project used here.
- Fixed abnormal font size due to a missing blank line between README's FRUC auto strategy explanation and a separator.

## v5.0.37 — Scanned Grain Simplification and Preview Fixes

- Scanned grain uses the selected MOV directly, removing generation, integrity scanning, and automatic selection of original-dimension and 1080p HEVC lossless caches. Existing cache files are not automatically deleted.
- Vulkan resizing is skipped when grain dimensions match the composited picture; mismatched dimensions or failed probing retain the original workflow, continuing compatibility with external MOV files.
- Fixed black images at some selected points in four-level pixel-grain preview by accurately decoding the chosen time from the original video and resetting timestamps of the temporary lossless segment to zero.
- Scanned grain strength is now 10%–100% in 5% increments, and the four levels 25% / 50% / 75% / 100% all apply accurately.

## v5.0.36 — GPU Hardware Decoding and Queue Operations

- Added a global GPU hardware decoding switch in the main window, disabled by default. Settings propagate to INI, simple/full presets, and per-file snapshots. FFmpeg CUDA/D3D11VA or BestSource is integrated according to actual stage. First-frame probe failure logs the reason and falls back to software decoding; output with hardware decoding enabled adds `_HWD`.
- The existing system-memory filter chain is retained. Intermediate files, bypass audio/subtitles, and no-reencoding do not force hardware decoding. Baking existing AV1 grain continues to use libdav1d. Hardware decoding benefits depend on material and workflow; this round of actual testing showed no acceleration, so it remains disabled by default.
- Double-clicking files reuses the right-click Reset Status action. Added a reset button to return all queue files to Waiting at once, retaining configurations and existing outputs. Reset is disabled during running tasks.
- Double-clicking the filename, size, or status column header cycles ascending, descending, and original insertion order; switching columns begins at ascending. Sizes are compared by actual byte count, with insertion order retained for ties. Header arrows show current sort; order cannot be changed during tasks.
- Aligned multi-engine parallel, CQ mode, and GPU hardware decoding on the same row. The preset dropdown is as wide as AV1 Bake above; its reset button on the left matches Clear in size and position.

## v5.0.35 — Simplified Advanced Settings and Description Styles

- Removed SVT-AV1 advanced-settings target quality, bitrate mode, and automatic quality entries duplicating main-window controls. The main window continues to control these consistently; original initialization on switching strategies is retained.
- Parameter area now uses themed text with no border or scrollbar and adds the "Actual Encoding Parameters" title. Body text uses the subdued colors of other descriptions, retaining strategy and Grain linkage.
- Full advanced settings and standalone AV1 popup share one implementation; simultaneously subdued the description text color on the Other page.

## v5.0.34 — OpenSVPFlow Experimental High-Speed Analysis and Cancellation Fix

- Advanced → Interpolation adds high-speed analysis (Analyse exact=false) and lean Super (lean=true) switches, both off by default. Turning off high-speed clears and disables lean.
- New settings propagate to INI, full presets, per-file configuration, state snapshots, shared vspipe arguments, and actual Python parameter construction. Restoring this page's defaults returns to exact analysis.
- Default parameter strings remain unchanged. Experimental mode detects plugin capabilities and reports unsupported conditions without locking to a specific nightly. Logs show actual exact / lean and the three plugin parameter strings.
- Cancellation only signals; the executing thread terminates the entire vspipe / FFmpeg process tree. Exit polling, log EOF, and pipe-copy finalization all avoid infinite waits so residual processes cannot leave the task stuck in cancellation.

## v5.0.33 — Optimized Initial UI Rendering and Long-Task Refresh

- Logs and processing progress are refreshed in combined 100-ms batches, filtering duplicate FFmpeg/vspipe progress text. Limits the visible buffer and trims it in segments, retaining full disk logs and reducing UI refresh overhead on long tasks.
- Taskbar state and progress no longer make redundant Shell calls for unchanged values. Queue reset and existing encoding workflows are retained.
- Language selection offers Auto, Chinese, and English. New configurations default to the system display language; existing manual choices are retained and take effect after restart. Chinese logs use Microsoft YaHei UI 9 pt, while English retains Consolas 9 pt.
- LUT Gallery completes theme, size restoration, and initial batch loading before display. Top and bottom control areas use composited drawing and solid backgrounds to eliminate initial white backgrounds, white edges, and brief background bleed-through.
- First display of the main window temporarily enables child-window compositing and restores ordinary refresh after drawing completes, eliminating white flashes from controls appearing one by one. No fixed delay or Splash is added.

## v5.0.32 — Queue Reset and Taskbar Progress

- Added "Reset Status" to the file-list context menu, supporting single/multi-selection and unified/independent configuration modes. When idle, selected files return to "Waiting" so processing can start again, retaining other configurations and existing outputs.
- Taskbar icon synchronizes main-window processing progress; multiple files show existing total queue progress. An indeterminate animation appears when no explicit percentage is available, and progress clears after completion, failure, or cancellation.
- Taskbar progress is restored after window recreation or Explorer restart. Shell interface errors do not affect media processing.

## v5.0.31 — LUT Gallery and Help Links

- LUT Gallery pinned mode validates capacity after layout stabilizes. Fixed loss of pinned state due to temporary layouts, minimization, or window-border differences; saves content-area dimensions and supports old dimensions.
- Adding or removing favorites preserves the current directory, search, and page number; clearing the last favorites page returns to the last valid page. Favorite markers become solid yellow stars and retain their appearance when switching light/dark themes.
- Completed dark-mode support for the directory dropdown popup and native scrollbars, retaining existing border, arrow, and text rendering.
- The main-window version number at bottom right links to the project's GitHub homepage; added [?] recommended download links and URL hints next to the main FFmpeg and special FFmpeg paths on the configuration page.

## v5.0.30 — Queue Reliability, Resuming, and Capability Detection

- Batch queue media information now uses serial, deduplicated reading, with quick switching, multiple selection, and pre-start checks reusing valid results, avoiding missing source frame rate or Media probe not ready.
- In independent mode, the first selection of an unconfigured file uses the current workflow; returning to a configured file restores its own configuration, retaining subtitle binding, presets, and shared preview scope.
- Restarting skips completed items in the current list; after removing failed items, resumes remaining incomplete items. Advanced → Other adds "Skip failed files in queue", off by default. When enabled, errors continue; cancellation still stops, and a failure summary is retained at the end.
- Capability detection and special FFmpeg configuration checks add SVT-AV1-HDR. The status bar displays the full FFmpeg version identifier, with detection results reused from cache.
- Fixed read-back compatibility for short invalid zero chroma coefficients from inspect during AV1 grain percentage processing, retaining valid AR and the original 100% route.

## v5.0.29 — Trimmed Input A/V Sync and Shared Timeline

- Fixed trimmed input bypassing shared timeline preparation in ordinary CPU single-pass encoding with grain enabled, covering SVT, Plate, cinematic frame rate, and other combinations accepted this round.
- Ordinary SDR CPU/NVENC timeline binding is centralized in a common task-preparation entry point; duplicate binding is skipped. AV1 final muxing and the TS OpenSVPFlow route reuse shared compensation and retain original A/V offsets.
- Dedicated timeline probing is reused by file identity within the same task. Logs record original start, compensation source, and actual probe/reuse counts. No additional full-video remuxing, transcoding, or repeated video preprocessing.
- Retains valid audio lead and nonzero starting points. Negative delay is not directly treated as corruption, nor is leading audio automatically cut. Timeline anomalies outside the validated scope still require retaining the material and logs for inspection.

## v5.0.28 — Three CPU Routes and Unified Advanced Settings

- Organized user presets under Presets\User. Legacy directories are migrated as a complete directory, with IDs and quick bindings retained. Stops with a warning if both locations contain data or old presets are damaged; does not overwrite.

- Encoder selection is unified as AV1 / HEVC / H264, with CPU switches respectively using SVT-AV1-HDR / x265 / x264. SVT and x265 support VBR / CRF and baking Digital, FGSIM, and real scanned grain.
- Full advanced settings has tabs for AV1, HEVC, and H264, with respective hardware and software options. The small button next to speed/quality opens a quick dialog only for the current encoding mode. Both entries share settings and validation, with audio on a separate page.
- Grain tuning for SVT / x265 / x264 independently offers Auto, On, and Off, allowing tuning for source-video grain without adding new grain.
- SVT adds FGS Recommended / HandBrake Tuning. Actively switching populates reference preset / RF, which can then be modified; underlying parameters are displayed read-only. HandBrake's 10-second GOP is converted according to output frame rate.
- Added experimental x265 Threaded ME, off by default. Requires CRF and at least 32 logical processors, explicitly stopping if conditions are not met.
- New settings reuse per-file configuration and frozen task snapshots. Full presets save advanced tuning; simple presets retain target-file advanced values not included in the preset. Hardware capability cache continues to be reused.
- SVT requires FFmpeg supporting HDR-branch arguments and verifies actual encoding before execution, without silently switching encoders. New SVT / x265 routes support SDR and HDR-to-SDR; HDR preservation is not yet enabled. Existing GPU P010 HDR FRUC route is unchanged.

## v5.0.27 — HDR FRUC and Independent Batch File Configuration

- Independent mode supports Shift/Ctrl multi-selection, batch application of presets, and pasting configurations. Separately preserves advanced settings not included in simple presets and target subtitle bindings, validates the whole batch before committing, and still requires a single source when copying/saving presets.
- The AV1 / HEVC HDR preservation route adds P010 Vulkan FRUC; on first use, the selected build is verified with actual interpolated-frame 10bit color-level samples. Failure stops instead of reducing to 8bit.
- AV1 interpolation intermediate files use FFV1 10bit. Final HDR validation checks both bit depth and color tags. Existing SDR and OpenSVPFlow behavior is retained.
- This round does not promise full passthrough of static mastering/CLL or dynamic HDR metadata; the verified scope is P010 precision, color signals, and actual material tested, not all parameter combinations or lossless picture guarantees.

- Fixed the main-window HDR status line still reporting FRUC preservation as unsupported or displaying interpolation bypass.
- Updated README with the H.264 NVENC grain route, Grain Table strength, HEVC SFE, and automatic bitrate tables.

## v5.0.26 — Preset Bar Layout and Dark-Control Fixes

- Moved preset management before the selector. Independent Configuration aligns left with Add Files; the management button matches Remove Selected in position and size, and the dropdown spans the actual range from Clear to AV1 Bake.
- Fixed inconsistency between custom dark checkbox spacing and autosizing causing wrapped or misaligned text. Automatic single-line text is measured with the same font and spacing.
- The purpose description in Save Preset reuses the dark border container, fixing a native white border and bringing the title closer to the input area.

## v5.0.25 — Preset Configuration System

- Added a preset configuration system supporting simple/full presets, create, apply, update/save, save as, name and purpose description, import/export, and delete.
- The main window adds a preset selector and manager. Right-clicking offers five replaceable shortcut positions, bound by stable ID to remain valid after renaming; deleting presets clears their bindings in sync.
- Presets reuse unified settings, per-file configuration, and frozen task snapshots, saving automatic/manual states. Advanced parameters omitted in simple presets retain current target values; local tool paths, library root directories, UI preferences, and shared preview settings are not overwritten.
- Queue context menu supports saving presets from unified settings or independent files, opening the manager, and copying/pasting full configurations between independent files. Specific subtitle binding remains with the target video.
- Standalone JSON files carry a format version and field allowlist, with temporary writes followed by replacement. Supports portable resource references, relocating missing resources, and cached hardware capability validation before applying.
- Manager details display by effective workflow, hiding alternate parameters for disabled items. Shortcut hints are concise, keep menus open, and do not steal focus. Detail borders and scrollbars adapt to light and dark themes.
- Fixed inconsistent copies of grain and grading status, truncated Digital Grain descriptions, and text-layout changes and white dropdown inner borders when enabling/disabling dark controls.
- Five bundled initial presets use a release allowlist. User presets and shortcut bindings are stored locally and independently; upgrades do not overwrite user modifications.

## v5.0.24 — Dark-Control Rendering and Hardware Hint Fixes

- Fixed repeated border flicker when hovering over single-line fields such as paths, preserving native input, selection, cursor, and layout dimensions.
- Improved dark dropdown border and arrow rendering to reduce hover flicker, retaining opening, value selection, editable contents, and scaling behavior.
- Unified dark numeric-field borders, hover, and focus colors. Up/down arrows use symmetric pixel drawing and buffered display, eliminating arrow flicker and bright lines between editor and buttons.
- Restored hover tooltips for bottom hardware capability labels, still adapted to light and dark themes.
- Selecting unavailable FRUC Vulkan shows only a concise reason and restores the original option; complete detection information remains in diagnostic logs.

## v5.0.23 — Release Packaging Fix and Runtime Package Slimming

- Fixed a ZIP manifest verification failure on the Windows runner caused by mixing short and long temporary-directory paths. Relative paths are generated by directory hierarchy and specific file differences displayed on failure.
- Official Stable becomes a compact portable runtime package, retaining the application, default configuration, language files, and runtime resources, no longer bundling dotnet source, Legacy historical implementation, project screenshots, or development/release files.
- Local release builds simultaneously generate the Source package and SHA256 using the same committed source archive as Stable. The source package records version, commit, and SHA256 of corresponding runtime EXEs.
- The release runtime package clears local tool, grain, and LUT paths from the default configuration; initial startup prompts for dependency specification or installation. The development-directory default configuration remains unchanged.
- GitHub Release automatically publishes only the Stable runtime package and its SHA256. Source is retained in local output and workflow Artifact; encoding functionality and parameters are unchanged.

## v5.0.22 — Separate Runtime and Source Packages

- Official Stable becomes a compact portable runtime package, retaining the application, default configuration, language files, and runtime resources, no longer bundling dotnet source, Legacy historical implementation, project screenshots, or development/release files.
- Local release builds simultaneously generate the Source package and SHA256 using the same committed source archive as Stable. The source package records version, commit, and SHA256 of corresponding runtime EXEs.
- The release runtime package clears local tool, grain, and LUT paths from the default configuration; initial startup prompts for dependency specification or installation. The development-directory default configuration remains unchanged.
- GitHub Release automatically publishes only the Stable runtime package and its SHA256. Source is retained in local output and workflow Artifact; encoding functionality and parameters are unchanged.

## v5.0.21 — Advanced-Settings Tooltip Positioning

- Fixed long tooltips for H.264 / HEVC Lookahead and OpenSVPFlow tuning presets appearing far from the mouse. Positions according to the work area of the display containing the pointer and adjusts position near edges.
- Recognizes the native WinForms tooltip window class name, retaining light/dark themes and long-text wrapping.

## v5.0.20 — NVENC CQ and Themed Tooltips

- AV1, HEVC, and H.264 NVENC add shared CQ target quality mode as an alternative to existing VBR. x264 and AV1 no-reencoding routes retain existing behavior.
- CQ reuses the existing Auto checkbox, directly displaying recommended values for each encoder. Supports seven numerical presets and manual decimal input, separately retaining automatic/manual values and VBR/CQ settings.
- Advanced pages add separate maximum CQ bitrate for each encoder, enabled by default and editable or switchable off. Reaching the limit in complex scenes may prevent target quality from being maintained.
- CQ settings fully propagate to unified/per-file configurations, frozen tasks, output naming, and logs. Older configurations lacking the new fields continue using VBR.
- Application tooltips uniformly follow light/dark themes, with width-limited wrapping of long text. Covers main window, settings, subtitles, LUT Gallery, resource monitoring, toolbars, and file list.
- Fixed long tooltips for H.264 / HEVC Lookahead and OpenSVPFlow tuning presets appearing far from the mouse. Positions according to the work area of the display containing the pointer and adjusts position near edges.

## v5.0.19 — Independent File Configuration and Queue Status

- Added independent file configuration. With "Independent Configuration" checked, edit each file using the main interface and advanced window. Switching files preserves settings, and switching back to unified mode does not delete existing independent configurations.
- On start, freezes each file's parameters for the current round and executes sequentially in list order. Unified and independent modes share existing task preparation and execution workflows.
- Added a status column to the file list, automatically selecting/displaying the current file during execution and correctly distinguishing finished, failed, canceled, and unexecuted.
- Encoding preview switch, start time, and duration in seconds remain shared main-window settings. File or mode switching no longer restores old values.
- Fixed potential black frames caused by FGSIM always using Vulkan device 0 on dual-GPU systems. Prioritizes NVIDIA by name and validates the device with an actual shader-pixel precheck.
- Removed dedicated CQ/QP linkage between FGSIM and HEVC/H.264 NVENC; uniformly uses normal automatic or manual VBR, retaining grain algorithm and existing strength.

## v5.0.18 — Advanced Encoding Tabs and Independent AQ Settings

- Split advanced encoding into AV1 / HEVC and H.264 / x264 pages, with upper and lower sections for each encoder, headings, and fine separators.
- HEVC and H.264 NVENC Spatial AQ and Temporal AQ are aligned in rows, separately configured and saved, and enabled according to each encoder's actual capabilities.
- Old shared AQ configuration serves as the initial value for both routes individually. Existing independent values take priority and later changes do not overwrite the other route. AV1 settings are retained; x264 does not use NVENC AQ parameters.
- Restore Defaults on each page resets only the current page. Audio remains shared by all four routes and is explicitly labeled. The advanced window is shortened and retains a no-scroll layout.
- Advanced button and speed quick entry locate the current encoder's page; interpolation and HDR quick entries are adapted to the new page numbers.

## v5.0.17 — Task Lifecycle and AV1 Grain Baking Fixes

- Fixed encoding potentially starting even after canceling during task status notification. Queue switching also rechecks cancel and close state.
- Checks output existence and nonzero size before and after final commit to avoid treating missing output as success. Cleanup is limited to task-owned temporary files, no longer deleting multipass logs from other tasks with broad wildcards.
- Fixed known limited/full range potentially being lost when standalone AV1 grain baking outputs to x264 / H.264 NVENC. Explicitly writes H.264 SPS in the same encoding output without adding an encoding pass and retains strict color validation.
- Advanced settings enable controls according to each available NVENC encoder's Spatial AQ / Temporal AQ capability; added default values, applicability conditions, and clarification that x264 is unaffected.
- Clarified Lookahead is a requested depth, with actual support depending on the encoder, B-frame configuration, and runtime environment. Retains the 32 option; does not treat 27 as a fixed RTX 4080 hardware limit.
- Fixed wildcard misparsing in build audits for paths containing Chinese, single quotes, square brackets, and similar characters. Improved logs of execution arguments, working directory, and exit status.

## v5.0.16 — Standalone H.264 NVENC Encoding and Four-Route Workflow Optimization

- Added a main H.264 NVENC encoding route alongside AV1, HEVC, and x264, reusing HEVC grading, LUT, grain, subtitle, framing, deinterlacing, interpolation, and audio workflows. Output High / 4:2:0 / 8-bit; HDR AUTO converts to SDR.
- Removed "Also generate H.264 upload version" and its additional-copy route. Standalone grain bake tool for existing AV1 remains available.
- H.264 / HEVC can separately set Multipass, B-frames, B-reference frames, and Lookahead, with validation based on actual measured capabilities. FGS recommended hints list specific values and applicability conditions; expanded advanced settings and reorganized description placement.
- Added HEVC SFE split-frame multi-engine encoding, disabled by default. Detects and prechecks HEVC capabilities independently; when off, explicitly disables supported implicit SFE. H.264 does not support this option.
- Extended eligible merged HDR→SDR workflows to reduce intermediate video. x264 multipass interpolation shares a single complete render cache to avoid repeated interpolation, LUT, grain, and subtitle processing.
- Fixed A/V offset from HDR→SDR→OpenSVPFlow using an intermediate video's timeline. Retains original source audio and video start points and rational output frame rate.
- All four routes use safe relative subtitle filenames, fixing subtitle filter parsing failures when paths contain Chinese, single quotes, and similar characters.
- Fixed startup exception caused by SFE hints before hardware information loaded; reorganized build checks and removed development delivery entry points.

## v5.0.15 — Combined HEVC HDR Encoding

- For progressive HEVC HDR→SDR tasks with grain and interpolation disabled, combines HDR conversion, color grading, LUT, and final encoding, eliminating a separate HDR intermediate video and its read/write and decode.
- Preserves original conversion algorithms, LUT strength, framing, subtitles, and audio timeline. Hable continues prioritizing Vulkan/libplacebo, falling back to CPU on actual capability detection failure; other manually selected algorithms retain their chosen values.
- The combined route selects Vulkan devices by detected GPU name to avoid differing Vulkan and CUDA indices on multi-GPU systems.
- Grain, interpolation, interlaced, HDR preservation, and existing main-output reuse combinations follow the original processing route; preview encoding reuses the same task implementation.

## v5.0.14 — LUT Strength Optimization and Video Comparison

- LUT 100% directly uses the result. Standard 3D CUBE at 25%/50%/75% pregenerates temporary reduced-strength LUTs to reduce per-frame branching/blending, without modifying original files or adding video intermediates. Combined 1D+3D LUTs retain the original blending method, with an immediate hint in the main UI.
- Main-window LUT thumbnails add a 1-pixel gray border and centered directory name and update with strength. Slider and percentage are centered together; added 0% to disable LUT effects, skipping LUT processing in production tasks.
- Four-level LUT comparison randomly selects an actual video frame and can regenerate through the timeline or exact time, displaying the full image by default. After confirming a level, the original frame serves as the temporary main-window reference image. It persists when changing strength, Recently Used, My Favorites, or returning after selecting other LUTs from the gallery. Replaced only by confirming another comparison frame and cleaned up when closing the main window.
- Removed additional relative strength for Digital Grain, scanned grain, and FGSIM; directly adjusts each original parameter and previews actual strengths. Old pixel relative-strength configurations no longer trigger a blending branch.
- Digital Grain retains 0.01 increments and original strength references. Scanned grain changes to ten levels from 10%–100%. FGSIM provides four levels: Light 0.10, Normal 0.15, Medium 0.20, Heavy 0.30; default Medium.
- Built-in AV1 presets, ISO, and TBL retain ten strength levels from 10%–100%, with in-place performance hint for strengths other than 100%.

## v5.0.13 — CPU Monitoring Fix and Task Duration

- CPU monitoring prioritizes Processor Utility statistics corresponding to Task Manager to correct the original time-utilization metric being markedly too low on some systems. Retains fallback when unavailable.
- The OpenSVPFlow weak tuning preset's Chinese label becomes "Prefer Low Artifacts", with an effect/tradeoff explanation; underlying argument remains weak.
- FRUC optical-flow grid AUTO now selects the largest grid supported by the device. Completed supported-set recognition, option filtering, and actual selected-value logging; manual grid selection is unchanged.
- Default deinterlacing changes to BWDIF CUDA; Vulkan and W3FDIF remain manually selectable. For HEVC Grain Plate / FGSIM combinations not requiring HDR→SDR, CUDA avoids the standalone deinterlacing intermediate file used by the Vulkan route.
- Shows total duration at each task's end, covering preparation, I/O, all processing stages, validation, and cleanup. Failures and cancellations also display it. Queue statistics are per-item and exclude queue waiting.

## v5.0.12 — System Resource Monitoring and Grain Preview Improvements

- Main window adds CPU, GPU, physical memory, and dedicated VRAM monitoring. Values are centered within bars and adapt to light, dark, and follow-system themes.
- GPU monitoring prioritizes Windows busiest-engine utilization for the monitored GPU; hovering displays the device and statistical source, and NVML fallback is explicitly identified when unavailable.
- Resource collection runs in the background, slows when minimized, and does not block first display or trigger repeated hardware capability checks.
- Four-level grain preview displays according to current UI language. Automatically chooses a random point and generates preview on opening; information area shows generation progress and actual keyframe start time.
- Common tags and explicit option names of interpolation advanced settings are translated into Chinese, retaining plugin-specific terminology such as Still / Peel and original parameter values.
- Removed fixed nightly DLL hash restrictions on new OpenSVPFlow options, permitting plugin upgrades by the user. Missing-file, actual loading, and incompatible-parameter error hints are retained.

## v5.0.11 — Pinned LUT Gallery and Mouse-Wheel Paging

- LUT Gallery adds "Pin UI": once all 24 cards per page are fully visible, the window size can be locked and scrollbars hidden. Unpinning restores resizing and ordinary scrolling.
- While pinned, the mouse wheel cycles pages when over the thumbnail area. Previous/Next page buttons likewise wrap from first to last and vice versa.
- Coalesces rapid consecutive wheel events to avoid skipping multiple pages in one scroll; the search field, directory, and page-number control areas retain existing wheel behavior.
- Saves gallery pinned state and window size; if available space is insufficient on restore, automatically returns to resizable mode with ordinary scrolling so cards are not clipped.
- Existing gallery filtering, favorites, Recently Used, preview updates, and theme behavior are retained. Encoding parameters, encoding core, dependencies, and output quality are unchanged.

## v5.0.10 — Startup Cache and UI Responsiveness Optimizations

- Added cross-process hardware capability cache: initial detection creates the cache; later valid hits directly restore capabilities and UI state, reducing flashes and repeated detection after startup.
- Refreshes capabilities selectively based on changes to driver, tools, and related parameters. Failure retries, manual refresh, and pre-execution checks are retained.
- Grain tables, films, and LUT lists load as actually needed and reuse cache; manual refresh is retained.
- Reduced repeated layout during encoding-area construction and repeated refresh when following the system theme.
- Full GPU name is displayed at bottom left; improved contrast between dark checkbox backgrounds and checkmarks.
- Window state, theme, single-instance behavior, startup files, and shutdown cleanup are retained. Encoding parameters, grain/HDR strategies, dependencies, and output quality are unchanged.

## v5.0.09 — Reduced Repeated Hardware Detection and Input Selection Fix

- When confirming path configuration or advanced settings, refreshes detection only after tools or parameters affecting capability actually change. Confirmation without modifications and unrelated setting changes no longer repeat detection.
- Reuses Native and FRUC capability results within the current process, refreshing by group when related tools, dependencies, or FRUC parameters change. Startup detection and manual forced refresh via the FRUC status bar are retained.
- Coalesces identical detection requests to avoid repeated startup on consecutive operations. Handles the latest request when configuration changes and prevents old detection callbacks from overwriting new state.
- Fixed a null reference on first FRUC precheck cache miss, retaining failure retries and pre-execution checks for the three encoding routes.
- Fixed leftover text-selection highlighting after editable dropdown values are filled in, preserving input, character selection, and dropdown interaction while focused.
- Encoding parameters, encoding core, grain/HDR strategies, dependencies, and output quality are unchanged.

## v5.0.08 — Window State Memory and LUT Gallery Responsiveness

- Main interface remembers normal window location, size, and normal/maximized state. Closing while minimized does not reopen minimized; restores to an accessible area after display or work-area changes.
- LUT Gallery remembers window size, retaining initial default dimensions and centered opening behavior.
- Reuses gallery cards and unchanged current thumbnails, reducing repeated control creation when searching, filtering, or paging. Sorting, favorites, Recently Used, smart filtering, selection, and preview behaviors are retained.
- Removed performance sampling and experimental paths from this stage. Encoding core, dependencies, grain/HDR strategies, and output quality are unchanged.

## v5.0.07 — Dark-Control Rendering Fixes During Resizing

- Fixed blank space after the rightmost file-list header column appearing white, preserving existing column layout and native scrollbar behavior.
- Fixed editable dropdowns for video bitrate, grain strength, and similar fields briefly turning white around the arrow or right edge during resizing, with white remaining after resizing ends. Completed dark overlays after native rendering and coalesced final redraws once resizing finishes.
- Retains accepted v5.0.06 inner-border fill optimization and LUT Gallery initial-frame fix. Encoding core, dependencies, and output strategies are unchanged.

## v5.0.06 — Faster Dark Rendering and LUT Gallery Initial-Frame Fix

- Optimized dark dropdown inner-border rendering by replacing outline strokes with four narrow filled rectangles, retaining accepted colors, pixel boundaries, and input, dropdown, and focus behavior while improving window rendering responsiveness.
- Fixed LUT Gallery control areas briefly appearing white on opening. Initial theme application and gallery loading now complete before the window first appears, preserving existing loading, caching, filtering, paging, and selection logic.
- Cleaned up temporary performance diagnostics, experimental branches, and acceptance tools from this stage. Retained existing advanced-page quick navigation. Encoding core, dependencies, HDR/grain strategies, and output quality are unchanged.

## v5.0.05 — Follow System and Unified Child-Window Theme

- Added three theme modes: "Follow System / Light / Dark", responding to Windows application theme changes at runtime. Retains status-bar Sun/Moon click switching and theme persistence.
- Initial startup without configuration defaults to Follow System; upgrades retain previous light/dark selections and other personal parameters. Restoring encoding or path parameter defaults does not change theme.
- Extended the existing theme to advanced settings, path configuration, proxy, AV1 grain baking, dependency wizard, tool tasks, subtitles, grain preview, cropping, color grading, and LUT Gallery. Improved dynamic controls, app context menus, and native tool log scrollbars.
- Application windows uniformly use the FGS icon, retaining accepted colors, layout, and light-mode restoration behavior.

- Final Windows M3Q9LD automated checks had FAIL=0. The user confirmed all manual items from each acceptance batch and THEME_ROUND1_M7Q4VX.md passed. See docs/theme/RELEASE_VALIDATION_5.0.05.md for acceptance boundaries.
- Product version 5.0.05, file/assembly version 5.0.5.0. Official Windows runner build and release are still pending maintainer execution.

## v5.0.04 — Main Interface Light/Dark Themes

- Added a unified main-interface dark color scheme while preserving original layout. Sun/Moon icon switches themes on click and saves the choice; older configurations default to light.
- Unified main-window button, input, dropdown, list, and log colors, preserving conspicuous enabled-grading state. Fixed light-mode restoration of the dynamic film panel and bright editable-input borders.
- File list and logs adopt the verified native dark scrollbar solution and retain mouse scrolling. File-list adapts column widths, logs wrap lines, eliminating horizontal scrolling requirements.
- Main-window grain strength and preview duration now use editable preset dropdowns, retaining manual values and original valid ranges.
- Encoding core, HDR/grain strategies, video preview image, and output are unchanged. Child-window themes are not yet unified.
- Product version 5.0.04; file/assembly version 5.0.4.0. See docs/theme/RELEASE_VALIDATION_5.0.04.md for acceptance scope and limitations.

## v5.0.03 — GPU by Default for HDR-to-SDR

- The HDR→SDR shared entry point for all three encoding routes now tries Vulkan/libplacebo Hable by default, enabling dynamic peak detection, using clip gamut mapping, and disabling local contrast recovery. Actual capability-check failure automatically falls back to the original CPU route with the reason logged. Errors during production processing still explicitly stop.
- Retains original implementations of other tone mapping algorithms, HDR PRESERVE, intermediate-file encoding settings, and personal parameters. Existing Vulkan deinterlacing device is reused by the shared stage without rebinding the filter device.
- Right-clicking "Auto 2.39:1" in visual cropping restores the entire original frame and zeros top/bottom/left/right values. Explicit original-frame state distinguishes it from Auto 2.39:1. Preview matches the three routes' shared geometry core; Apply saves and Cancel does not. Left-click restores Auto mode, and manually editing values leaves reset state.

### Verification and Release Preparation

- RTX 4080: manual acceptance passed for pictures and cuts in the two PQ/HLG segments under Option D. After warmup, three formal measurements produced median actual 4K HLG preprocessing durations of CPU 14.34s / GPU 7.73s, and PQ of 18.05s / 10.51s, reduced by about 46.1% / 41.8%, respectively. This is neither a full-task speedup multiplier nor a guarantee of mathematically identical picture quality between implementations.
- Standalone benchmark 118 PASS, 0 FAIL, 2 out-of-scope SKIP; shared product entry 30 PASS, 0 FAIL, 0 SKIP. Actual GPU selection, real preprocessing encoding, simulated missing-capability CPU fallback, and output frame count/timeline/color tag checks passed.
- The user reported all GUI tasks passed. This feedback is not extended into a complete automated matrix of every hardware, algorithm, and interlaced combination. The new GPU HDR route on T600 has not yet been separately accepted.
- Fixed semantic conflict between right-click reset and automatic framing, using an independent original-frame state across preview, configuration, and shared three-route geometry planning. Final Windows checks: 41 PASS, 0 FAIL, 0 SKIP. Right-click event, complete preview region, original-size CROP/BARS plan with no filter, left-click returning to Auto, and manual editing exiting reset state all passed. User confirmed right-click behavior as expected. Product version 5.0.03, file/assembly version 5.0.3.0; 5.0.02 EXEs are not reused as the new release product.
- README maintains current usage instructions only; special-project records remain in test documentation. Official Stable is built and packaged by the Windows runner. This delivery is release preparation, without commits, pushes, branch creation, PRs, Tags, or Releases.

## v5.0.02 — Decoupled Audio Strategy and NVENC Multipass

- Decoupled container and audio strategies: Follow Container (default retains MP4 AAC256/MKV copy), Smart Preserve, Strict Copy, and Convert All to AAC. Main-window container labels no longer claim fixed audio formats or bitrates.
- Smart MP4 copies AAC/MP3/AC3/EAC3 according to a conservative compatibility policy, otherwise transcodes to AAC. Multi-audio decisions are per track. AAC 128k can be preserved unchanged in MP4 without forcing MKV or raising it to 256k. Main output, upload copy, AV1 no-reencoding remux, and standalone bake use the same audio core. Upload/bake first-audio-track and stereo conversion scope has not expanded.
- AAC bitrate options are 128/160/192/256/320 kbps or near-source-track bitrate. Source bitrate preferentially uses per-track metadata, estimates from at most 128 packets when absent, and falls back by channel count with logs. This is not a guarantee of equal quality across encoders or a full-file read to estimate bitrate.
- AV1/HEVC main outputs can independently override NVENC multipass. Default FGS Recommended retains the original parameters item by item; manual values are disabled/qres/fullres, with explicit stop when hardware does not support the choice. Other video parameters, defaults, and dependencies are unchanged; upload/standalone bake add no new video overrides.

### Verification and Release Preparation

- Windows specialized checks: 52 PASS, 0 FAIL, 0 SKIP; GUI build, Framework/version resource audit, and two-location EXE consistency also passed, totaling 55 PASS. 20 default encoding plans match v5.0.01. Plan checks are not represented as actual encoding.
- Actual validation includes matching compressed audio hashes after preserving AAC128 to MP4, Opus-to-AAC, per-track processing of mixed audio, independent MKV audio selection, no-audio input, special-character paths, serial queues, and standalone x264 baking. Six actual NVENC encodes of AV1/HEVC each with disabled/qres/fullres all passed.
- AV1 no-reencoding remux in this round validates the audio parameter plan without actually running grav1synth; it does not count as complete grain-processing regression. GUI layout, saving/restoring default settings, AAC/Opus source playback, and A/V sync at beginning and end have been manually confirmed to pass.
- Windows acceptance products at the time had version 5.0.01 / 5.0.1.0. This round only upgrades version fields and documents to 5.0.02 / 5.0.2.0 without changing accepted functionality. New-version products are reaudited through Windows build, without reusing old EXEs or claiming a new-version audit is finished.
- The six missing-hardware records from the earlier Linux/Mono local results of 46 PASS, 0 FAIL, 6 SKIP are retained; the Windows hardware tests above have completed them. Evidence from this round is in the special-project documentation and release preparation materials; README maintains current usage instructions only. Official Stable is always built and packaged by the Windows runner. This delivery has not been committed, pushed, or released.

## v5.0.01 — Media Probe Cache Validity Fix

### Fixes

- Media probe cache uniformly validates normalized path, file length, last-write/creation UTC time, and FFprobe path and file metadata. Rejects old data when the same path is replaced, deleted and recreated, or tools change. Unchanged input continues to reuse the cache, without reading the entire file to validate it.
- Validates identity at probe start, completion, and UI callback application, using request sequence numbers to intercept late callbacks and prevent old file results from overwriting new file information.
- UI, preview, single-file, and queue workflows share the same validity decision. If input or FFprobe changes after preparation but before actual execution, stops explicitly and requests reprobe/preparation without resetting user parameters.
- Already-open grain, cropping, and grading previews check input changes when continuing rendering or applying results. No changes to preview playback, encoding workflows, grain, HDR strategies, precision, quality defaults, or dependencies.

### Verification and Release Preparation

- Specialized Windows automated tests: 17 PASS, 0 FAIL, 1 SKIP, including real SDR/PQ/HLG probes, cache reuse, file replacement/recreation, late callback, tool changes, actual transcoding with special-character paths, native x264 preparation and actual encoding, and actual queue file replacement blocking. The only SKIP is full NVENC/AV1/SVP quality regression outside this stage's scope; does not mean the complete three-route encoding matrix was rerun.
- Manual confirmation passed for updated media information after replacing a file at the same path in the main UI and for the stop hint and parameter retention when replacing a file after opening a preview.
- Fix EXEs accepted in this round using version 5.0.00: 1,600 API resolutions at each of two locations, 0 failures; physical Windows Framework audit passed with correct version resources and consistent EXEs in both locations. This evidence is not represented as a 5.0.01 product audit; updated-version EXEs are regenerated and audited through the Windows build process.
- Corrected the specialized HDR sample generator by explicitly setting frame color properties and encoding tags and verifying actual properties after generation. Test cases prepare their own state and retain actual probe information. Previous PQ assertion and related HLG failure reports are retained and not counted as product HDR strategy fixes.
- Product version 5.0.01; file/assembly and fixed numerical version 5.0.1.0. Official Stable is always built and packaged by the Windows runner. This delivery is release preparation only, without commits, pushes, branches, PRs, Tags, or Releases.

## v5.0.00 — .NET Native Milestone

- Based on published v4.8.27, retains the accepted .NET native runtime, AV1/HEVC/x264 three-route encoding, and shared workflows, upgrading the version to 5.0.00.
- Completed Windows EXE details: product name and file description are FilmGrain Studio; file version, assembly version, and Windows fixed numerical version are 5.0.0.0; product version string is 5.0.00. Release synchronizer automatically generates both formats from the same release version.
- Build audit checks both managed version attributes and native VERSIONINFO. Local build, EXEs at both locations, and official Windows runner build perform the same checks, stopping on absence or inconsistency.
- This version retains the v4.8.27 preview implementation that passed automated tests and manual spot checks. Encoding, grain, HDR strategies, quality defaults, and dependencies remain unchanged. Version resource fixes do not count as acceptance of new video encoding.
- Official Stable is rebuilt and packaged by the Windows runner from this version's source.

## v4.8.27 — Faster Four-Level Pixel Grain Preview

### Optimization

- In the shared pixel-preview image-generation function, 25%/50%/75% now use FFmpeg native normal blend. Original image 0%, 100%, and other percentages retain original paths. Grain intermediate video, HDR display transform, sampled frames, resolution, and precision remain unchanged, as do main encoding parameters, quality defaults, and dependencies.

### Hardware Tests and Verification

- RTX 4080, driver 617.14, FFmpeg9.0.2; 1080p/4K×FGSIM/Grain Plate×SDR/PQ/HLG, totaling 12 actual preview cases. Each case shares one 32-frame two-stream FFV1 intermediate video and generates original and 25/50/75/100% images with alternating implementation order, three rounds per implementation.
- 212 PASS, 0 FAIL, 0 SKIP: 6 sample properties, 2 preparation, 12 input, 180 whole-level PNG consistency, and 12 actual preview tasks. The 180 items are not 180 main-video encodes; each compares all 8 PNGs at the corresponding level, totaling 1,440 byte-identical file pairs.
- The table below shows medians of two repeat runs, with first observations recorded separately. System/GPU caches were not cleared. Only original-image + four-level image generation is compared, including process startup, decoding, blending, HDR display transform, PNG encoding, and disk writing; not full GUI waiting time or pure blend-filter cost.

| 4K Route | Old Implementation | New Implementation | Time Reduction |
|---|---:|---:|---:|
| FGSIM SDR | 11.10 s | 9.82 s | 11.5% |
| FGSIM PQ | 9.91 s | 7.58 s | 23.6% |
| FGSIM HLG | 10.65 s | 7.40 s | 30.5% |
| Grain Plate SDR | 19.90 s | 18.59 s | 6.6% |
| Grain Plate PQ | 13.46 s | 11.64 s | 13.5% |
| Grain Plate HLG | 15.76 s | 14.04 s | 10.9% |

- 60 local real FFmpeg RGB frame hash/PTS comparison items passed: SDR8/10/16-bit, PQ10/HLG10, 0/10/25/50/75/100%, first frame/skip-initial sampling. Small-dimension software validation does not count toward Windows/NVIDIA actual preview runs. Framework API product audit: 1,573 resolutions, 0 failures.
- The user confirmed necessary manual spot checks of SDR/HDR preview passed.
- Closed the previous short-sample HDR input testing gap: original FFprobe confirmed old generated samples lacked transfer/primaries. Test generator adds explicit frame color properties, libx264 VUI, and post-generation validation. Corrected result: 22 PASS, 0 FAIL, 0 SKIP, including 8 actual encodes. Previous failure reports are retained; this is not a product HDR parsing fix and not extended to all HDR combinations passing.
- Official Stable is rebuilt by the Windows runner from this version's source; preparation package does not carry old EXEs. No commits, pushes, Tags, or Releases were executed.

## v4.8.26 — Faster Pixel Grain Relative Strength

### Optimization

- AV1, HEVC, and x264 share a pixel-grain relative-strength function: 25%/50%/75% now use FFmpeg native normal blend, retaining original full/clean images and bit depths. 100% directly uses the original complete grain image; other percentages retain original expressions and rounding behavior.
- GUI and native execution/test entry points use the same core. No reduction in precision or grain, and no modification of HDR strategy, encoding quality defaults, presets, or dependencies. AV1 metadata grain strength is outside the scope of this pixel blending optimization.

### Hardware Performance Tests

- RTX 4080, driver 617.14, FFmpeg 9.0.2; same roughly 130-second 4K SDR material at 50% relative strength, reference/candidate order alternating by round, three runs each. The table gives the medians of the two repeat runs; initial observations are recorded separately, without claiming cleared system/GPU caches.

| Route | Old Route | New Route | Time Reduction |
|---|---:|---:|---:|
| AV1 FGSIM | 144.0 s | 76.0 s | 47.2% |
| HEVC FGSIM | 144.3 s | 98.7 s | 31.6% |
| HEVC Grain Plate | 270.9 s | 182.2 s | 32.7% |
| x264 FGSIM | 204.3 s | 100.0 s | 51.1% |
| x264 Grain Plate | 320.0 s | 224.3 s | 29.9% |
| AV1 FGSIM + upload copy | 231.9 s | 163.8 s | 29.4% |
| HEVC Grain Plate + upload copy | 588.7 s | 411.6 s | 30.1% |

- Data represents whole-task wall-clock cost, including preparation/execution/output validation; the combined filter/encoding stage cannot be separately described as pure grain cost. Upload copy denotes local copy encoding, not network upload. Benefits represent only current material, hardware, and parameters; 25%/75% did not undergo long-clip speed comparisons at the same scale.

### Verification and Test Tools

- First completed three repetitions each of 42 representative 1080p/4K cases for 126 actual baseline measurements, covering five actual FGSIM/Plate routes, grain-off baseline, representative HDR preservation/SDR conversion, upload copy, and pixel preview. Not 126 different functionality combinations.
- After optimization, 66 actual pre-encoding frame hash/PTS comparisons passed, including 25%/50%/75%, SDR, PQ/HLG preservation and conversion to SDR, and HEVC Plate upload filters. The first 16 frames of each picture stream were sampled, not an exhaustive full-video pixel test.
- Seven 4K/50% combinations completed three actual encodes each on the old and new routes, 42 total. Original report 40 PASS, 2 FAIL: two first-run HEVC Plate upload output paths were 262 characters and misreported missing by the test harness's .NET File.Exists. Windows native file queries and FFprobe read-only reverification of all four original outputs passed, confirming both encoding outputs normal. Original report is retained; reverification does not count as new encoding.
- Test harness output directories shortened to r0/r1/r2; CSV first/repeat labels unchanged. Adds complete missing-path diagnosis and read-only reverification tool for specified old runs. This fix is limited to test tools, not a claim of general product support for extremely long paths.
- Exhaustive 8/10-bit component pairings, 16-bit random/boundary sample comparisons, and 109 graph checks passed in this environment; these are not Windows/NVIDIA actual encode counts.
- The user confirmed necessary manual picture quality and A/V sync spot checks passed for optimized SDR, HDR preservation, and upload copies.
- Coverage is limited to actual routes and materials of this round, not extended to complete regression of FRUC/SVP, interlaced, High10, multipass, or all supplementary HDR metadata. Eight previous short-sample HDR input check failures were not deemed fixed simply because long clips passed; they are not included in success counts.
- Official Stable is rebuilt from the same source by the Windows runner, undergoes Framework API product audit, and is packaged.

## v4.8.25 — Specialized Grain HDR Verification and Plate Upload Fix

### Fixes

- Fixed a preparation-stage cannot derive Grain Plate upload filter error with HEVC Grain Plate at relative strength other than 100% and upload copy enabled. The upload graph now retains complete strength compositing before converting to upload bit depth; 100% continues using the original route.
- GUI/CLI share native HEVC core, so the fix applies to both. HDR strategies, default encoding quality parameters, grain presets, and dependencies are unchanged.

### Specialized Verification

- Reviewed five actual routes: AV1 FGSIM, HEVC/x264 FGSIM, and Grain Plate. AV1 metadata grain is not counted as a Grain Plate test.
- Covered representative combinations of PQ/HLG, AUTO/PRESERVE/SDR, relative strength 100%/50%, crop/black bars, grading/LUT, and upload, separately checking production output, lossless preview intermediate files, and display conversion.
- Completed actual encoding of the original matrix's 126 supported combinations in stages, alongside four passing 100% upload cross-regression tasks, totaling 130 different actual tasks; not a single full rerun. Plans and simulated capability gating are not included in actual encodes.
- Final targeted report: 207 PASS / 0 FAIL / 0 SKIP, including 8 actual tasks. Previously passing FGSIM and Plate tasks are merged according to actual coverage, without accumulating repeated software checks into total passing count.
- Corrected the specialized test adapter omitting the Plate path. Retained product gating and output assertions, not relaxing checks to resolve failures.
- The user confirmed necessary manual acceptance of actual material grain/highlights/skin tones, crop dragging, and A/V sync of main output/upload copies passed.
- Recorded HDR preprocessing, combined grain-filter and encoding cost, muxing, upload, and preview durations. Small samples are insufficient to prove 4K or long-clip bottlenecks; this version does not implement acceleration.
- Coverage boundaries: not equivalent to a full regression of FRUC/SVP, interlaced, High10, multipass, supplemental dynamic HDR metadata, and all external materials.
- Official Stable continues to be built by the Windows runner. This round only prepares documentation without commits, pushes, Tags, or Releases.

## v4.8.24 — Unified framing across three encoding paths and dedicated HDR validation

### Unified framing across three encoding paths

- Automatic approximately 2.39:1 framing, manual symmetrical vertical/horizontal cropping, and letterboxing now share one framing core across AV1, HEVC, and x264. The visual cropping window uses the same geometry directly.
- Retain validated defaults, automatic rounding, manual exact=1 cropping, letterbox filters, and output naming. Cropping changes output dimensions; letterboxing preserves the original encoding dimensions. Calculate the effective content area and output dimensions separately.
- Check propagation of post-crop dimensions through automatic bitrate, ASS subtitle canvas, main output, and AV1/HEVC upload copies for all three paths. No inconsistency requiring separate modification was found; dedicated plan and actual output checks passed.

### HDR policy correction

- Fix an issue where the conflict check between forced HDR preservation (PRESERVE) and SDR color correction/LUT was only effective with grain disabled. Conflicting combinations now produce an explicit warning and are rejected regardless of grain status; UI and native execution validation are synchronized.
- Existing AUTO / SDR conversion policies, encoding quality defaults, and dependencies remain unchanged; x264 still does not support preserving HDR.
- Explicitly distinguish production output color processing from HDR display conversion in the grain preview window. An SDR preview does not mean that production output is converted to SDR.

### Dedicated testing and validation

- Add dedicated local framing/HDR tests: automatically generate short SDR, PQ, and HLG samples and strictly check primaries, transfer, matrix, and 10-bit. Unexpected input fails instead of substituting SDR samples for HDR.
- Fix SDR test samples that lacked BT.709 primaries/transfer tags: add frame-level setparams at generation and output the exact assertion fields. No gates were relaxed and no production encoding core was modified on this basis.
- Final Windows report for this round: **312 PASS / 0 FAIL / 0 SKIP, exit code 0**, comprising 16 software-only checks, 220 processing-plan checks, and 76 actual NVIDIA encodes. Plan checks are not equivalent to actual encoding.
- Cover PQ/HLG preserve/convert-to-SDR policies supported by the three paths, 100%/50% relative grain strength, color correction toggle, subtitle canvas, crop/letterbox, and upload copies. The user confirmed necessary manual validation of image quality, crop dragging, and A/V synchronization.
- Validation is limited to combinations actually tested and does not represent full regression of every FGSIM, external Grain Plate, custom AV1 grain table, and FRUC/SVP cross-combination or HDR ancillary metadata. This round does not independently establish the root cause of HDR misclassification in older pixel tests.
- Official Stable continues to be built by the Windows runner through the unified release core and undergoes Framework API binary auditing. The release preparation package does not include old product EXEs; Dry Run and official publication are performed by the maintainer.

## v4.8.23 — Four-level grain strength comparison and visual cropping

### Grain strength and four-level comparison

- Add 1–100% relative strength for AV1 Film Preset, Photon ISO, and Grain Table, defaulting to 100%. Regular encoding and addition/replacement without re-encoding share grain parameter scaling and retain the model seed. 100% uses the original workflow; other output names include `_GSxx`.
- Add shared relative pixel-grain strength for HEVC/x264 Grain Plate, Digital Grain and FGSIM, and AV1 Digital Grain and FGSIM. Retain original style levels. Below 100%, composite using the difference between ungrained and grained frames in the same processing chain; 100% preserves the original filter graph.
- Four-up preview simultaneously displays 25%, 50%, 75%, and 100% using the same clip, frame, and grain sample. Supports precise HH:MM:SS, click/drag timeline sampling, original image toggling, viewing sampled frames, and clicking a level to apply it. Centered 1:1 is enabled by default.
- AV1 metadata preview requires AV1 input; pixel-grain preview uses filters of the current encoding path and accepts probed video. Store the two strength settings separately. Preview compares grain only; HDR display conversion does not mean production output converts to SDR, and production HDR policy remains unchanged.

### Visual cropping and UI adjustments

- The Cinematic Style advanced entry opens a dedicated crop window with timeline frame selection, precise time, mask, effective/output dimensions, numeric input, and dragging of all four edges. Vertical and horizontal adjustments are symmetrical independently and may be combined. Apply saves; Cancel does not.
- With nonzero left/right, zero top/bottom means no vertical cropping; when both horizontal and vertical values are zero, retain automatic approximately 2.39:1. Auto clears manual crop values. Cropping changes output dimensions; letterboxing keeps original dimensions and blacks out the image outside the effective area.
- All three encoding paths propagate horizontal crop, output width, and subtitle preparation dimensions together. No-re-encode mode does not perform pixel cropping.
- With color correction enabled, the button uses orange background, white text, and a Color Correction Enabled tooltip; disabling restores the normal style. Continue to select the large color-correction interface by right-clicking the button.
- Remove the Other page from Advanced Settings, retaining Encoding, Interpolation, and HDR. The dedicated window replaces the old cropping entry.

### Validation and release

- Windows AV1 strength checks (70), pixel-grain checks (252), original crop UI checks (99), and extended crop checks (585) passed; the user confirmed the corresponding manual validation. These are staged checks, not one full regression run.
- Some intended HDR combinations in the pixel-grain test report were actually tagged SDR, so this batch is not automated coverage evidence for the complete HDR preservation path. This release did not modify HDR policy on that basis.
- Six actual FFmpeg executions and dimension checks for vertical/horizontal crop and letterbox filters from all three paths completed; C# 5 build and Microsoft .NET Framework API binary audit passed. Validation covers tested combinations and manually confirmed results.
- Official Stable is built by the Windows runner through the unified release core and undergoes Framework API binary auditing. The release preparation package contains no EXE; the maintainer still performs Dry Run and official publication.

## v4.8.22 — Preview encoding and Advanced Settings shortcuts across three paths

### Preview encoding across three paths

- Add a Preview Encoding toggle before the main progress bar. Start time can be entered freely in `HH:MM:SS` format (e.g. `01:33:20`), default `00:00:00`. Duration is in seconds, default `30`.
- AV1, HEVC, and x264 share lossless keyframe-aligned cutting followed by processing with current encoding settings. Actual start and duration may differ; no precise-frame trimming compensation is used.
- Probe the temporary clip again and process according to its actual timeline. Output names contain `_PREVIEW_HHMMSS_Ns` to distinguish them from full-length output. When unchecked, process the entire source through the original path.
- Shared task workflow handles cutting, subsequent encoding, cancellation, and temporary file cleanup; check illegal times and start positions beyond source duration.
- Adjust external subtitle offsets against the actual first copied packet; embedded subtitles are cut with the streams. Retain existing encoding parameters and processing policies.

### Advanced Settings shortcuts

- Add small shortcut arrows beside HDR processing information, HEVC/x264 speed and quality, interpolation, and Cinematic Style, linking directly to the HDR, Encoding, Interpolation, and Other pages respectively.
- Fix clipped HDR arrow and invisible interpolation arrow; retain original interpolation method box width, shortening only the frame-rate box to make space.
- Add Large Interface to the Color Correction button right-click menu, synchronized bidirectionally with the existing Advanced–Other option.

### Validation and release

- **All 48** Windows shared preview automated checks passed: time entry, external ASS offset, shared cutting plans for five modes, keyframe start, continued processing after cutting, out-of-range validation, and failure/cancellation cleanup. Mode labels cover x264, HEVC, AV1, AV1BAKE, and AV1COPY; automated checks validate shared entry points and decoding, not a full regression of actual encoding by all five encoders.
- The user confirmed manual tests for this round. This environment also checked MP4/MKV/TS (including B-frames) stream-copy cutting, keyframe first packet, decoding, and video packet content consistency. Validation only applies to the actual test scope.
- Official Stable continues to be built by the Windows runner through the unified release core and undergoes Framework API binary auditing. The release preparation package contains no old EXE; the maintainer still performs Dry Run and official publication.

## v4.8.21 — AV1 pixel-grain baking and upload-compatible copies

This version adds an SDR baking entry point which synthesizes existing AV1 Film Grain metadata into pixel grain, supporting H.264 and HEVC output, and an optional NVENC encoder for the AV1 main workflow's H.264 upload copy. Existing three-path encoding, AV1 no-re-encode Fast/compatibility, preview, interpolation, and HDR policies are retained. Official Stable is built by the Windows runner.

### Direct AV1 grain baking

- Add an AV1 Bake... entry beside the input list, batch re-encoding existing AV1. Software libdav1d explicitly enables grain synthesis, using only grain already in the source without introducing new noise or repeating main UI interpolation, LUT, color correction, subtitles, or cinematic framing.
- Choose x264 single-pass VBR, H.264 NVENC P7/VBR, or HEVC NVENC Main10 P7/VBR; automatic bitrate follows the selected path recommendation, manual bitrate is supported, and output directory follows global settings.
- H.264 uses High 8-bit 4:2:0; HEVC uses Main10/P010 and MP4 hvc1, preserving 10-bit input and converting 8-bit input to 10-bit. If audio exists, encode it as AAC 256 kbps, stereo, 48 kHz.
- HEVC selects bf=4 or bf=0 through actual encode preflight and logs it. Unsupported parameter combinations are not forced on T600. HEVC Main10 requires suitable decoding support; H.264 remains the preferred choice for broad playback and upload compatibility.
- Preserve source timeline and explicit SDR color tags without filling in missing tags arbitrarily. Atomically commit a unique temporary output after verification without overwriting existing files. Reuse existing logging, progress, queue, and cancellation mechanism.
- Current scope is ordinary progressive SDR AV1 at even dimensions and 4:2:0 8/10-bit. HDR/BT.2020 baking is deferred; NVDEC is not integrated, so software decoding remains the default and grain is not disabled for acceleration.

### H.264 upload copies

- Right-click the AV1 upload-copy checkbox to choose x264 (default) or H.264 NVENC. NVENC uses single-pass processing; original x264 2/3-pass settings and HEVC main-path upload workflow are retained.
- Fix the Chinese Cancel button label in the baking window; encoding preflight uses a 1080p test image to avoid false results from small sizes.

### Validation and documentation

- The Chinese one-click test calls actual FGS preparation, execution, and commit cores. It covers all three baking outputs, independent grain synthesis reference, format/bit depth/frame count/per-frame timeline/A/V start/color tags, cancellation cleanup, existing output, and collision protection, and regresses original x264 multipass and upload settings.
- Technical checks passed on RTX 4080 for 1080p (1,200 frames) and 4K (235 frames); per-frame native-bit-depth pixels and timelines before encoding agree between libdav1d and libaom. Relative per-frame timeline deviations and A/V start changes were zero for all three outputs; untagged source transfer characteristics and primaries remain unverified.
- The user confirmed H.264/HEVC grain image quality, beginning/end playback sync, GUI automatic bitrate, and queue cancellation. Grain synthesis before encoding and visual grain retention after encoding are validated separately; lossy output need not match source pixels exactly.
- README places baking entry, compatible scope, bit depth and upload-encoder explanations in the corresponding feature sections; CHANGELOG independently records release history. Tests cover actual samples and combinations, not arbitrary media, platforms, or hardware; the original full three-path matrix was not rerun, and T600 HEVC hardware validation was not completed.

## v4.8.20 — Faster AV1 grain, accurate preview, and documentation cleanup

This version improves the efficiency and accurate comparison preview of adding/replacing AV1 grain without re-encoding, and fixes related GUI information reading and layout issues; existing three-path encoding, interpolation, and HDR cores are retained. Official Stable is built by the Windows runner.

### AV1 processing without re-encoding

- Static external grain tables and built-in presets are processed directly on qualifying zero-start, uniform-timeline MP4 sources, eliminating full-file IVF extraction. Retain original grain parameters, source stream mappings, audio policy, chapters/metadata, and naming.
- On first ISO extraction, check the opening four packets against original IVF dimensions, transfer, and color range; process directly only when they match. Restore the original workflow upon failure, timeout, missing FFprobe, or mismatch. Successful results use a session cache of up to 64 entries; recheck on source/tool identity or probed color changes; clear on restart.
- MKV, VFR, complex edit lists, nonzero/unknown start, and dynamic external grain tables retain the compatibility workflow and show the specific reason. Film dynamic tables remain dynamic after strength reduction; do not force Fast.
- Built-in presets, ISO, and static tables check the opening output sequence header by default; dynamic external tables retain full checking. Full checking can be enabled and saved via right-click on Preview. Task log now includes stage timing.

### Accurate grain preview and UI

- Add same-frame no-grain/actual-grain comparison with up to eight sampled images, a slider, playback, 1:1 center crop, and HDR display conversion. Reuse FFmpeg/libdav1d without new interpolation environment dependencies.
- Add missing start_time to GUI FFprobe requests; read preview information from the actual video path. Generate automatically on opening the window, prevent repeated clicks during generation, and display the reason upon loading failure.
- Use the newer FFmpeg fps_mode parameter; expand preview extraction range, skip near-black opening frames by default, sample identical frames on both sides, and show skipped count. Can disable and regenerate. Preserve fully black content with a notification.
- Unify Preview button label to Preview (Right-click to switch mode), fix row height and margins. Log fps/speed/ETA automatically displays on one line; fix four buttons compressed by nested table margins.

### Documentation and validation

- Reorganize README by feature: consolidate OpenSVPFlow advanced parameters, dedup/Still/Peel, and FRUC capability diagnostics into Interpolation; place grain toggle, logs, naming, timeline, and build instructions in their proper sections. Remove temporary patch label history; CHANGELOG separately retains release history.
- 80 sets of preset/ISO parameters agree; comparisons of actual SDR/PQ/HLG/full-range, existing grain, MP4/MKV output, color mismatch fallback, and failure cleanup passed. Windows user logs show 242 SDR and 241 HDR items passed; the user confirmed all three modes of the new cut samples entered Fast, preview black screen was resolved, and log buttons work.
- Build and Framework API audit passed. Results cover actual samples/combinations and do not imply image quality/A/V sync guarantees for all features combined or arbitrary media; original full three-path matrix was not rerun.
- Add bundled grain table `Netflix_FGS_Dune2_Strength75.txt`, scaling luma and chroma intensity curves to 75% of original parameters while retaining texture and dynamic segmentation; original strength table is also retained. Independent Video_StreamCut cutting/repair script is not part of the FGS release.
- Fix version synchronization to update only the README version marker and preserve introduction and sections, preventing releases from overwriting reorganized content.

## v4.8.19 — Startup logs and UI improvements

This version streamlines startup logs, limits duplicate GUI launches, and adjusts main UI and LUT Gallery layout. Build and Framework API audit passed.

- FRUC startup detection details are written only to the full Session log, no longer the main UI log area; version, complete log path, and concise hardware summary remain. Interpolation dropdown and status bar tooltips, detection logic, and actual task error display are unchanged.

- GUI uses a session-named mutex to limit duplicate launches; root EXE and dotnet/build share the gate. Duplicate launch prompts switching to the existing window; internal hardware probes and CheckOnly are unaffected.
- Remove Preview wording from main UI core description. LUT Gallery top section automatically sizes to controls, reduce default window width and bottom whitespace to show three full rows of thumbnails at default size; narrow windows may wrap the toolbar.

## v4.8.18 — OpenSVPFlow duplicate-frame and static-mask options

Add OpenSVPFlow dedup, Still, and Peel, and improve interpolation settings on the same page. On 2026-10-13, the user confirmed completion of this round's automated and manual feature validation and confirmed the K6W2PJ UI adjustment passed. Official Stable continues to be packaged by the Windows runner.

- Add SVP_DEDUP, SVP_STILL, SVP_PEEL, and thresholds to the shared interpolation entry across three paths; all off by default. Disabled options retain original plugin parameters. Settings persistence, restore on restart, and restore defaults are integrated.
- Default dedup threshold 0, recommended starting at 0.5; adjusts interpolation for isolated duplicate frames without deleting output frames and is not used as a VFR or cut-clip A/V sync fix.
- Still protects static text/logos, default limit=4.5, edge=5, tolerance=30; Peel strips/recomposites HUD, default limit=6. Both apply only to the current GPU path; visual effects depend on the source.
- Companion plugin is nightly-20261011-deadbadae0d9. Verify hashes of both DLLs when any new option is enabled and explicitly stop for unsupported plugins; disabling new options retains original compatibility behavior.
- The advanced interpolation page uses two columns: narrow the dropdowns on the left while retaining full Analyse dropdown width; place new options and thresholds on the right and remove the separate new-options page. Restore defaults on the current page resets both columns, saving on OK.
- Retain OpenSVPFlow bypass for HDR passthrough and interlaced input; FRUC does not receive new options. Shared start, audio mapping, subtitles, upload copies, and existing interpolation timeline processing are unchanged.
- Fix CPU-specific parameters, 23-frame output assertion, and duplicate-frame neighborhood detection in the local probe; close script file handles. User-tested CPU output demonstrates dedup works; the user confirmed the entire automated and manual validation passed. Probe differences only establish parameter effects on output, not image-quality improvements by themselves.
- 454 simulated assertions and 2,801 default parameter comparisons passed; accumulated UI builds had zero Framework API audit failures. Test samples, Tests_Shared, and temporary delivery tags do not enter official Stable.

## v4.8.17 — Global grain toggle and grainless timeline fixes

This version adds the enabled-by-default Enable Grain global toggle, allowing interpolation, color correction, LUT, subtitles, and other processing without grain. The app continues to use the current .NET implementation. The user confirmed the scheduled tests and cumulative supplementary tests passed; official Stable is built through the Windows release workflow.

- Persist to `[General] GRAIN_ENABLED`; enable if the key is absent in an older INI. Disabling grays out grain controls while retaining parameters; re-enabling and restarting restores state. GUI, snapshots, native tasks, and automated tests share the decision.
- When disabled, all three paths truly skip Digital Grain, Grain Plate, FGSIM, and regular AV1 grav1synth metadata addition/replacement; do not substitute strength 0, require dependencies of unexecuted grain steps, or generate grain-only resources. Other actual features and dependencies execute/are checked normally.
- Disabling removes automatic `tune grain` from actual libx264 main output/upload copy; NVENC does not inherit x264 parameters. Retain preset, bitrate, and other quality settings; grainless output drops the grain naming marker for this run; log/status explicitly display Grain: Off.
- Automatic HDR decisions are based only on actually enabled processing, so a saved FGSIM selection no longer converts grainless tasks to SDR; color correction/LUT and explicit HDR policy limits remain. No silent processing bypass.
- Dedicated AV1 no-re-encode mode forces grain on with a tooltip, restoring ordinary-mode toggle preference on entering/leaving; grain detection/viewing remain independent. Disabling grain is not denoising, does not remove source pixel grain, does not promise original input metadata is retained through normal AV1 re-encoding, and adds no removal step.
- Fix restoration of relative A/V start of cut TS in normal no-grain x264/HEVC and AV1 muxing; upload copies retain the main output timeline. Grainless HEVC+SVP TS/MTS/M2TS pipeline now uses existing shared timeline processing, retaining leading audio. No changes to FRUC/SVP algorithms or expansion to arbitrary grain-enabled timeline combinations.
- Local tests support standardized samples, ClipOnly, encoder path/interpolation filtering, and actual frame-rate logging. Fix default path initialization, concurrent log writes, and PowerShell error truncation; retain complete exceptions/exit codes. Technical start tolerance remains 70 ms; quality/HDR/sync still require manual observation. Tests_Shared is included only in complete test packages, not GitHub or official Stable ZIP.
- Final 341 simulated assertions, 11 default-enabled plans compared against initial Stable, explicit Microsoft Framework reference assembly build, and binary API audit passed. Software execution and content time-matching records are separate. On 2026-10-12 the user confirmed G7N2VX and all cumulative supplementary tests passed, including ordinary cut TS, FRUC, and V3K8MS HEVC/AV1+SVP; not extended to untested hardware, HDR, NVENC/Vulkan, or arbitrary combinations.
- Reorganize current .NET instructions and remove old CLI/BAT instructions from current README; Legacy archive remains unchanged. Preserve release tool UTF-8 Git path reading, special paths, benchmark history tracking/Stable exclusion, same-version failure retries, and BuildTools staging rules. This batch does not mix in performance optimization, LUT resolution, framework upgrades, or extra UI changes.

## v4.8.16 — Interpolation parameters, capability diagnostics, and build verification

This version improves OpenSVPFlow advanced parameters, FRUC Vulkan capability diagnostics, advanced settings layout, and Framework binary compatibility checks. The app runtime continues to use the existing .NET implementation.

- Add OpenSVPFlow Speed (FGS/medium/fast/faster/fastest), Tuning (FGS/weak/film/smooth/animation), and Block Size (auto/8/16/32), uniformly integrated into shared configuration and all three execution paths. Default FGS/FGS/auto retain existing plugin parameters. film/smooth are currently synonyms and no different algorithm effect is claimed; explicitly handle combinations of BASE and non-default new presets, without adding script fallback.
- Place Restore Defaults uniformly to the left of OK at equal height on all Advanced Settings pages, retaining current-page-only restoration and saving on confirmation; move interpolation explanations into control/label tooltips; OpenSVPFlow plugin update button is bottom left and visible only on the Interpolation page.
- Shared FRUC preflight checks actual FFmpeg fps/perf/grid and performance constants, distinguishing input errors, missing dependencies, unsupported build/grid combinations, device restrictions, and runtime exceptions; preserve real reasons and do not cache failures. Retain fixed device 0 and small 128×128 NV12 sample strategy; success does not establish availability of all input/encoding combinations.
- FRUC task logs record build version, requested parameters, and actual device/grid evidence; do not guess unreported information. Interpolation selection and bottom hardware status share concise tooltip; full verbose diagnostics stay in logs. Defaults remain medium/auto; auto is the finest grid supported by the device and does not mean speed-first.
- Fix omission from the release source staging directory allowlist: include BuildTools in both directory recognition and source manifest, preventing filter omission of offline Framework gate source/DLL/license. Other local environment/test/binary exclusions remain; support retry after synchronization of 4.8.16 without committing.
- Add offline Framework API binary auditing to non-Windows prebuild, local Windows build, and official package verification. Must use explicit Microsoft Framework API baseline, not fall back to Mono default references. Root/compatibility EXEs must agree; audit failure stops delivery or publication.
- This round's Windows binaries and test program API audits had zero failures; 55 FRUC and 429 existing software assertions, paired three-path simulated plans, and 100 SVP parameter combination checks passed. Software/simulation results do not replace hardware encoding evidence.
- The user confirmed this round's OpenSVPFlow A–E and Advanced Settings layout validation passed, as well as the simplified FRUC tooltip. RTX4080 + 2026-09-24-git-5253641e62 FFmpeg completed 18 FRUC observation cases at 1080p, 4K, actual cut TS, and target 60fps; frame count/frame rate/audio/start time automated checks passed, no anomalies were found by manual inspection, and TS A/V sync was normal. Tests cover shared FRUC filter+x264/AAC observation path, not every NVENC/HDR/grain/LUT/subtitle combination.
- This hardware selected grid=1 under auto; grid=1/2/4 usable, grid=8 explicitly rejected and excluded by device without silent substitution. Coarser grid speed results represent parameter tradeoffs, not optimization of algorithm or end-to-end encoding implementation; defaults unchanged.
- Local tests support standardized sample names, warm-up and three null benchmarks, separate audio observation video generation, separate preview encode timing, and direct FFmpeg CPU/working set collection. GPU/OFA/VRAM not collected; previous SVP launcher CPU/memory columns are not used in resource conclusions. Tests_Shared remains only in complete test deliveries and excluded from GitHub and official Stable ZIP.
- No changes to encoding filter order, existing bit depth/HDR policy, frame-rate parsing, output naming, A/V timeline, cancellation, queue, or temporary file cleanup. Legacy archive, algorithm dependencies, and textures were not incidentally changed; release tooling retains UTF-8 Git manifest reading, special paths, benchmark history tracking, and same-version failure retry rules. Maintainer performs official publication; Dry Run does not constitute publication.

## v4.8.15 — Full .NET migration

This release completes the migration of the application runtime to .NET. The historical testing entries below retain their status at the time; this entry governs current acceptance results.

- Root .NET EXE and serial queue are fixed to Native; remove native selection checkbox, Legacy compatibility backend, and fallback to Bridge BAT for unknown preparation failures. Unified preparation entry retains actual causes; input errors/insufficient dependencies/unsupported combinations explicitly stop.
- Executor and queue reject scripts and CMD/PowerShell/VBS hosts; retain actual algorithm dependencies including FFmpeg, grav1synth, Python/VapourSynth.
- Archive a total of 29 scripts (old CLI, old PowerShell GUI, Bridge/no-re-encode BAT, and old helpers) under Legacy; shared configuration, Lang, SVP vpy/plugins, and FGSIM templates/textures remain in their original locations; root EXE can operate independently.
- Cumulatively take over three-path interlaced HDR AUTO/OFF, HDR preservation/conversion, device separation and filter order, and generating supplemental upload copies from existing main output. Interlaced OpenSVPFlow bypasses optical flow under existing rules; original unsupported combinations remain explicit boundaries.
- Successful probes that find no AV1 Film Grain metadata correctly mark ADDED; unknown/failed probes must not be treated as grainless. Addition/replacement retains input, existing naming, and timeline behavior.
- Windows Full 101 encoding + 6 boundary tests passed; Next 29+10 combined 39 technical items, Native-only 6+1 combined 7 technical items passed. Combined results are not a single full matrix rerun. The user confirmed relevant manual items and latest ADDED image/sync; untested hardware/containers/timestamps/cuts and arbitrary combinations are not counted as passed.
- Release tooling unifies source staging, Dry Run overlay, and official ZIP directory manifests; include new Legacy files and record old-path removals, exclude Tests_Shared, user config/cache/environments, backups, and test delivery markers. Check language keys directly from .NET source without running old GUI/language scripts.
- Release command synchronizes .NET ReleaseVersion and Stable label, README/TXT, baseline, CHANGELOG, and Release Notes before actual build. Official build recompiles and checks agreement of root/compatibility EXEs and their actual version constants. Maintainer specifies next official version; Dry Run is not publication.
- Release preparation Windows supplementary test fix: filter according to Git tracked/unignored new file manifest and stage literally in batches, compatible with existing .gitignore; build function explicitly receives release version and retains actual EXE version/Stable validation after compilation. Product source, algorithms, and validated EXE unchanged.
- Chinese Git repository path validation reads redirected UTF-8 directly, avoiding mojibake in Git root paths under Windows PowerShell 5.1/CP936. Shared Git manifest reading without changing console encoding; retain top-level directory and non-repository stop boundaries.
- Release staging permits already tracked benchmark history reports to remain tracked, leaves changes to reports out of this release, and excludes them only from Stable; Dry Run retains same HEAD history to avoid mismatch with official release validation. If target version was written to working tree before failure, support retry of same version based on HEAD baseline.


## Same-batch test revision NativeFinish_H6R2KP — 2026-10-11

- Review V8C3RN Windows Next: 29 technical passes, 10 failures, 0 skipped; AV1 upload supplementation of existing main outputs passed 9/9 with unchanged main hashes. Other manual items passed within original scope as confirmed by the user.
- Fix OFF intermediate and test output validation incorrectly requiring progressive; allow field tags to remain after processing while retaining original frame rate, 10-bit, dimensions, color, and audio track checks. Progressive requirements for AUTO and SVP remain.
- Provide supplementary test entry for the 10 failures; Next supports failed-result, sample, and single-item filtering. 105 logic checks, 39 new / 101 old simulated plans, actual CPU OFF field tags, and AV1 supplemental upload regression passed. Ten revised Windows items await retest.
- Product version remains 4.8.14, actual root and compatibility EXE build tag is NativeFinish_H6R2KP; no Git / release / unrelated UI changes.

## Unreleased test NativeFinish_V8C3RN — 2026-10-11

- All three paths take over interlaced HDR+OFF; shared intermediate validation supports source frame rate while preserving no-deinterlacing semantics and common A/V start, with synchronized GUI HDR Preserve gate.
- Existing AV1 main outputs can now natively generate supplemental x264 upload copies; support VBR1/2PASS/3PASS, validate output first, exclude main file from cleanup, and verify the file remains unchanged on each pass.
- Known input/dependency/parameter/unsupported errors explicitly stop rather than mistakenly triggering Legacy. Retain compatibility fallback for unmigrated and unknown reasons.
- New Next automated scope 39 items, 89 logic checks, regression of 39 new plans and 101 old plans; actual CPU AV1 reuse passed all three pass modes. This batch's Windows hardware/GUI/sync validation is not yet complete.
- Product version remains 4.8.14, root and compatibility EXE build tag synchronized to NativeFinish_V8C3RN; previous batch user's Windows Full 101 encodes + 6 boundaries and C–I/early G retests passed.
- Retain build/release and Legacy compatibility modes; no GitHub modifications. Test tools are local and not part of official Stable ZIP.

## Local test package revision L2W6QN — 2026-10-11

- Fix Full item 022 test definition incorrectly enabling extra upload from x264 main output; add -CaseName single-item entry; logic assertions increased to 77.
- Fix item C gray interpolation target explanation and item I independent copy validation sequence.
- User's Windows Full: 100 actual technical encodes passed, 6 explicit stop boundaries passed, sole failure was above test definition error; revised item still awaits standalone Windows retest; manual visual/sync validation is not thereby complete.
- Product source, EXE, and build/release tools unchanged; product version 4.8.14 and EXE build label NativeFields_M7P4LX remain.

## Unreleased test NativeFields_M7P4LX — 2026-10-11

- Fix bundled EXE failing to start due to single-character Trim overloads (e.g. String.Trim(Char)) not available in Windows .NET Framework.
- Recompile delivery EXE using Microsoft .NET Framework 4.5 reference assemblies; IL inspection no longer finds single-character Trim references.
- Retain Q8N2TZ interlace detection/field order fix and all cumulative migration. Product version remains 4.8.14; actual build label changes to NativeFields_M7P4LX. Windows GUI review pending.

## Unreleased test NativeFields_Q8N2TZ — 2026-10-11

- Supplement detection of explicitly interlaced fiel declaration of first MP4/MOV video track; retain known FFprobe field order, do not guess unknown or invalid structure.
- Automated tests reuse GUI MediaProbeCore, log probe source, and support -SampleSet I_SDR,I_HLG supplementary runs.
- Product version remains 4.8.14; actual EXE build label synchronized. When container field order is explicit, deinterlace using tff/bff; other parameter semantics retained. Windows GUI/hardware supplementary testing pending.

## Unreleased test NativeFields_R6K9VM — 2026-10-11

- Based solely on this round's v4.8.14 Stable ZIP; no product version upgrade, actual EXE displays test label; no official publication or Git operations.
- Shared interlaced HDR→SDR preprocessing: selected W3FDIF / BWDIF CUDA / BWDIF Vulkan deinterlaces first, then tone maps; validate actual dimensions, 10-bit, BT.709 TV, progressive and 2x field rate in consumer phase. All three paths avoid duplicate deinterlacing.
- Complete Native takeover of HEVC interlaced HDR Preserve + AUTO, HDR Digital Grain/FGSIM deinterlacing prefix, and related GUI gate.
- Shared interlaced HDR+SVP bypass rules retain AUTO-requested SDR conversion decision and Preserve policy; interlaced source uses field-rate output without adding interlaced frame optical flow or interlaced FRUC support.
- BWDIF Vulkan and FGSIM/scanned grain separately scheduled as processes with FFV1 lossless intermediate files; restore relative video delay in encoding/upload stages; AV1 remux uses shared IVF timeline reconstruction.
- Existing output and known unsupported combinations explicitly reported at single-file/queue entry, avoiding erroneous Legacy triggers; retain existing HEVC main output supplemental upload and genuinely unmigrated Legacy boundaries.
- Add local Chinese automated test entry and layered evidence records; Tests_Shared retained in full test ZIP, not committed or included in official Stable. Build, simulated plans, and software execution results do not replace Windows NVENC/Vulkan/GUI/queue/A/V sync validation; earlier uncovered G items remain uncovered.

## v4.8.14 — 2026-10-11

This release consolidates migration results after v4.8.13, with user-confirmed Q9AOL2 as the code baseline; log window streamlining also passed user retesting. This description prepares v4.8.14 and does not indicate a Release has been created or pushed.

### .NET entry point and shared execution

- Add root FilmGrain_Studio.exe to directly launch the WinForms UI without BAT/VBS/PS1. dotnet/build compatibility EXE uses the same implementation and configuration.
- Support dropping files on EXE or passing multiple files via shortcut/command line; resolve relative paths against launch working directory, deduplicate while preserving order. Import to list only, without automatic encoding.
- Integrate AV1, HEVC, and x264 into .NET serial multi-file queue, preparing each item and selecting Native/Legacy path. Failure or cancellation stops subsequent items, protects completed outputs, and cleans registered preparation resources.
- Phases, progress, logs, cancellation, and completion results reflect true execution chain, including queue number, preprocessing, encoding passes, upload, and verification; cancellation is no longer overwritten by later completion progress, and Phase 3.5.8 Bridge is no longer fixed text.

### Interpolation, capability detection, and timeline

- Include FRUC Vulkan in ordinary hardware detection, independently check actual FFmpeg filter, Vulkan optical flow, and current perf/grid capability. Distinguish FFmpeg limitations, hardware/driver/grid limits, and other errors; disable unavailable dropdown items.
- Status bar uses independent green check/red cross, full version, driver, and failure reason in tooltip; refresh on config change or explicit redetection, defer during running tasks.
- Covered progressive SDR FRUC across three paths uses shared preprocessing and common A/V start, restoring relative video delay. Final AV1 mux reconstructs timeline based on actual IVF probe, avoiding extra CFR padding of delayed first frame.
- Integrate AV1 SDR OpenSVPFlow into .NET pipeline and FFV1 lossless preprocessing; all three paths share producer parameters, lifecycle, and timeline preparation.
- Covered progressive PQ/HLG → SDR → OpenSVPFlow uses shared conversion, actual intermediate video validation, and relative start handling; related HEVC/AV1 upload copies retain relative A/V start of main output.
- Interlaced SDR + OpenSVPFlow + AUTO bypasses optical flow per rules and deinterlaces to field rate; covered HEVC/AV1 paths with explicit HDR Preserve bypass SVP and retain HDR/source FPS. Bypass decisions use each item's frozen state, not global configuration changes.
- x264 progressive SDR TS/M2TS/MTS OpenSVPFlow no longer requires manual remux first. Prepare common A/V start and relative video delay independently for each pass, retaining original color tags, multipass and grain paths.

### Native auxiliary tools

- Migrate ordinary hardware probing into .NET, retaining NVENC, Main10/High10, B-frame/AQ, SFE, NVDEC, Vulkan, x264 and SVP gates; independent cache, per-item diagnostics, cancellation, timeouts, and cleanup.
- Main/color correction windows share native LUT Gallery; preview, reference images, and deletion are synchronized via direct FFmpeg scheduling. Retain search, recents, favorites, and intelligent filtering. Pure 1D CUBE explicitly marked unsupported; failed overwrite preserves existing successful preview.
- Grain Plate native-resolution/1080p HEVC lossless cache executed by .NET; publish only after 10-bit sample hashes from same filtered stream agree with cache decode results. Failure/cancellation does not publish; original MOV retained.
- Migrate first-run download/installation chain into .NET, preserving unified proxy, pinned component versions, private Python/VapourSynth environment, ZIP/CRC/component validation, and existing installation protection.
- Advanced → Interpolation adds native OpenSVPFlow plugin update, staging/install location CPU/GPU self-tests, backups, and failure/cancellation rollback; no changes to system Python or personal VapourSynth configuration.
- All three FGSIM paths share texture and hook preparation, preferring valid local textures and falling back to bundled textures if missing. Cache validated by texture, template, preset, and content; retain online update entry.

### Startup and Framework fixes

- Build delivered binaries using official Microsoft .NET Framework 4.5 reference assemblies, avoiding Mono defaults selecting APIs absent from Windows Framework; root and compatibility EXE remain identical.
- Fix API checker false positives resolving MemberRef without generic context; directly parse metadata signatures while retaining actual missing API failure checks. Mono.Cecil is exclusively a checker dependency.
- Fix WinExe setting Console.OutputEncoding without console when output redirected causing Invalid Handle; startup diagnostics, GPU identity, and NVENC engine count uniformly emitted directly to UTF-8 BOM-free pipes.
- Add --startup-check diagnostics without GUI or config writes and actual binary launch regression; old check command forwards compatibly.

### Streamlined log window

- Long FFmpeg diagnostics from successful hardware probes, internal startup info, and repeated task parameter dumps are written only to full log files, not the UI.
- Hide identifiable FFmpeg build banners, library versions, and machine progress lines in log window; status continues showing progress, fps, speed, ETA. Phases, fallback, cancellation, results, warnings, failures, and unknown diagnostics retained.
- No changes to FFmpeg commands, progress parsing, encoding parameters, or complete log persistence. AV1 grain check failure retains summary; full stderr stays in Session log.
- Add 38 display-policy/full-file assertions; 27 binary startup, 33 shared execution, and 20 pipeline regressions passed; user separately completed Windows log display, encoding, and cancellation retests.

### Release cleanup

- .NET and Legacy UI, startup diagnostics, release version file, and descriptions unified at v4.8.14; official UI does not display random test suffixes.
- Add user-supplied and selected AV1 grain table `_AV1_Grain_Tables/Netflix_FGS_Dune2.txt`, preserving original content.
- Release core rebuilds and verifies both identical .NET EXEs from source; new native source and grain table included in required manifest.
- Official ZIP excludes native hardware cache, private environments, dependency downloads, generated hooks, logs, test directories, and this round's delivery notes; local and Windows runner use same release core.

### Validation scope and retained boundaries

- User confirmed required tests through 4FH3JQ passed, including previously confirmed migration rounds. Results cover only actually completed items, media, and combinations in each description. Samples from early shared sync G items not fully tested cannot be generalized as passed.
- Automated checks include plans/failure injection, real subprocesses, software FFmpeg, Framework metadata, and binary diagnostics; do not replace individual Windows GUI, NVENC/Vulkan, actual SVP, queue, and A/V sync hardware tests.
- Preserve original HDR, three grain types, subtitles, LUT, cinematic framing, deinterlacing, upload copies, AV1 no-re-encode grain and validated special path boundaries. Uncovered interlaced HDR / interpolation and other combinations clearly fall back or stop, not silently changing HDR.
- Legacy GUI, CLI, PS1/BAT, and unmigrated special execution chains remain; this version is not fully script-free. Switching between the two .NET entry points may trigger hardware redetection because current EXE path participates in cache signature; this nonblocking behavior has not been adjusted.
- UI layout, LUT resolution, and grain performance refinement deferred. No additional encoding combinations enabled due to release notes reorganization.

## v4.8.13 — 2026-10-01

### Added

* .NET Preview adds independent Task Log and full log persistence, separating task execution logs from UI logs to facilitate diagnosing individual encodes and media checking issues.
* Log Directory button supports right-click FGS log cleanup; handles only `Logs\FGS_*.log`, never deletes Logs directory or its other files, retains in-use logs that cannot be deleted.
* Config adds log retention limit, keeping newest 100 FGS files by default; configurable 0–10000, `0` means unlimited. Creating new Session / Task logs automatically removes older logs beyond limit.

### Improvements and fixes

* AV1 media grain check adds bitstream precheck: first use FFmpeg `trace_headers` to read `film_grain_params_present`; when explicitly 0, show No AV1 Film Grain metadata found and skip grav1synth inspect, avoiding TagBits error on ordinary grainless AV1. Detected metadata still uses original grav1synth inspect workflow.
* Standalone AV1 no-re-encode Film Grain addition/replacement workflow unchanged; this AV1 Inspect fix only changes the media grain information check entry.
* Fix .NET RichTextBox log autoscroll possibly throwing during certain updates; retain full log writing, with task execution unaffected by UI display failures.
* Update bundled OpenSVPFlow `svpflow1_vs.dll`, `svpflow2_vs.dll`, and version record; generated `_OpenSVPFlow\_PluginBackup` remains excluded as local backup directory and does not enter Git or official release packages.
* Add root `/Logs` and `_OpenSVPFlow/_PluginBackup/` runtime directories to `.gitignore` to prevent logs and plugin update backups entering version control.

## v4.8.12 — 2026-09-30

### Added

* .NET Preview adds three Native single-file encoding execution paths: AV1, HEVC, and x264; each uses Native only for covered combinations, with other scenarios continuing via existing Legacy Bridge.
* AV1 Native supports Film Preset, Photon ISO (luma/chroma), and Grain Table metadata grain, along with Digital Grain and FGSIM pixel grain; retain AV1 no-re-encode Film Grain addition/replacement.
* Covered AV1 Native single-file combinations include color correction, monochrome, CUBE LUT, Cinematic framing, burned-in subtitles, high-motion profile, hardware-gated SFE, automatic deinterlacing and Field-rate output, HDR Preserve / HDR→SDR, and SDR H.264 upload copy.
* x264 and HEVC Native integrate their respective validated single-file encoding/grain handling paths; x264 includes multipass encoding and validated interpolation, HEVC retains its covered HDR, subtitle and upload-version processing.

### Improvements and fixes

* Correct AV1 grain information bar to display actually selected luma/chroma planes; fix startup error during AV1 no-re-encode grain replacement.
* Correct AV1 HDR Preserve + FGSIM status to avoid incorrectly showing Convert to SDR - Hable; when HDR Preserve is explicitly selected and Native FGSIM conditions are unmet, prevent silent fallback to Legacy that would change HDR.
* Add covered AV1 Native paths for HDR Digital Grain, interlaced HDR, and HDR FGSIM; H.264 upload copy under HDR Preserve continues to be skipped per existing rules.
* User completed corresponding Windows tests of x264 Native, HEVC Native, and AV1 Native and passed; results cover only listed media, parameters, and combinations of each test description.
* This version does not modify multi-file queue, shared preprocessing, Phase 3.5.8 Bridge encoding-in-progress status, or shared FRUC Vulkan A/V sync execution path; these remain handled by existing paths.

## v4.8.11

### Added

* .NET UI adds first-run settings: check FFmpeg/ffprobe and grav1synth paths; specify a location or download/install. User can choose whether to use FFmpeg from system PATH. Setup version and quick path check jointly determine whether to prompt again; time-consuming hardware capability tests continue using cache.
* Add `--setup-test=missing` launch parameter: first scan simulates missing external dependencies, with actual validation once paths are specified. Uses independent temporary config without overwriting normal `FilmGrain_Config.ini`; no actual installation in test mode.
* Optional OpenSVPFlow interpolation installation uses `_OpenSVPFlow\.venv`; Python defaults to installation within FGS's `_Dependencies` and only tries system Python when explicitly checked. If interpolation environment is missing and interpolation enabled, .NET prompts entering Settings.

### Improvements and fixes

* Grain Plate output filename appends selected grain strength (e.g. `_FG_S35H_STR85`) in place of the V20 marker without actual parameter meaning; Native HEVC, Native x264, and Legacy Bridge naming agree.
* FFmpeg uses gyan.dev Full build; download complete Windows-revised grav1synth runtime directory; downloads support HTTP proxy for this installation and update configured tool paths upon success.
* VapourSynth configuration saved in FGS `_OpenSVPFlow\_UserConfig`; installation validation, hardware detection, and interpolation encoding use same private config, avoiding writes to personal VapourSynth configuration.
* Add `[?]` beside Grain Plate and LUT labels in .NET and official PS1 path configuration, opening corresponding project README sections in default browser; widen label column to fix Chinese label wrapping.
* Grain Plate and LUT remain user-provided material directories; .NET, official PS1 GUI and CLI inherit shared config and existing encoding backend.

## v4.8.10

### Added

* Official ZIP adds directly runnable .NET GUI preview `dotnet\build\FilmGrain_Studio_NET_Preview.exe`, including C# source and local build script; original `FilmGrain_Universal_GUI.bat` remains official entry point.
* .NET UI restores AV1 / HEVC / x264 encoding, AV1 no-re-encode grain replacement, media information and AV1 grain checks, subtitles, LUT Gallery and color correction, paths and advanced settings; continue reusing validated encoding BATs, utilities, and unified configuration.

### Improvements and fixes

* Check temporary/output directory write permissions and available space before encoding; show explicit launch-location guidance if complete application directory cannot be found.
* When .NET saves `FilmGrain_Config.ini`, write temporary file to same directory before replacing original; configuration keys remain shared with official GUI.
* Windows release build compiles preview EXE from committed .NET source and checks file exists before generating ZIP. Dry-run uses same build core to avoid reusing old local build outputs.


## v4.8.9

### Added

* Main Cinematic Style / LUT Gallery adds independent **Color Correction**, supporting contrast, brightness, saturation, Gamma, and monochrome; formally integrates results into AV1, HEVC, x264 and related grain chains.
* New independent live color-correction/LUT preview window: default video preview 720×480; select any video frame from timeline, click to move one frame in direction, double-click to jump directly, drag slider to seek continuously.
* Color sliders support steps of 0.01 and numeric entry; double-click any slider to reset individually; hold button to view original image temporarily.
* Directly open existing LUT Gallery from live preview window to change current LUT and preview final combined color correction and LUT at 25% / 50% / 75% / 100% strength; confirmation synchronizes to main UI.
* Advanced Settings → Other adds **Use large 1280×700 color adjustment interface**; enabled live preview expands to 960×540, while original compact layout remains default.

### Improvements and fixes

* Persist Color Correction parameters: enabled state, contrast, brightness, saturation, Gamma, and monochrome uniformly saved in root `FilmGrain_Config.ini`; large interface option also saved with Advanced Settings.
* LUT selection, enabled state, and strength in color correction window synchronize to main UI only on OK. Cancel does not overwrite original settings; Gallery recent/favorite logic is retained.
* Adjust main LUT area layout, reduce Clear button size and add explanation; button only clears current LUT and disables processing, never deletes LUT files.
* Fix native timeline slider clicks possibly causing `Value` property exception by using custom-drawn timeline with separate state management; fix inability to detect double-click reset of adjustment sliders in some Windows environments.
* Output with color correction enabled gets `_CC` marker; task log records Contrast / Brightness / Saturation / Gamma and monochrome state.

## v4.8.8

- Unify default AV1 / HEVC NVENC Standard parameters: P7, VBR, 10-bit, Full Resolution Multipass, B-frames 4.
- Spatial AQ defaults to Strength 8, Temporal AQ off by default, applied uniformly to AV1 / HEVC.
- Adjust NVENC Lookahead to 27.
- Streamline AQ and H.264 High10 descriptions in advanced encoding settings.
- Fix FGSIM shader path parsing when paths contain spaces, single quotes, and other special characters.
- Benchmark README adds LG OLED DAYDREAMS demo video link.

## v4.8.7

### Added

* Add temporary directory location settings supporting source video directory, system temporary directory, and custom directory.
* System/custom temporary directory use a `FilmGrain_Studio` subdirectory for runtime temporary files to avoid polluting selected directory directly.
* Add output destination directory settings, supporting source video directory or custom output directory; default remains current source video directory.
* Temporary and output destination settings uniformly saved to root `FilmGrain_Config.ini`.
* GUI and CLI share the same directory configuration core; AV1, HEVC, x264, H.264 upload copy, and AV1 no-re-encode grain addition/replacement all follow corresponding path settings.

### Improvements and fixes

* Check temporary/output path validity, write permissions, and available space.
* Batch task output space check uses estimated total requirements of current task.
* Fix PowerShell path validation incorrectly failing when custom directory ends with a backslash ``.
* Normalize directory paths for validation without changing user's selected destination directory.


## v4.8.6 — 2026-09-20

- Configuration page adds temporary directory policy: default current video directory, or use system temporary directory/custom directory; choosing system temp automatically disables custom path.
- Configuration page adds output directory policy: default current video directory or unify output in a user-selected custom directory.
- GUI, CLI, AV1 / HEVC / x264 main paths, H.264 upload copies, and AV1 no-re-encode grain addition/replacement all read temporary/output directory settings; AV1 final naming stays within selected output directory.
- Create paths, check write permissions, and available space separately for temporary and output directories; estimate required space from input and processing route with safety margin, warning clearly when space may be insufficient.
- Fix invalid quote possibly left when output directory ends in a backslash passed to Windows PowerShell probe script, causing `CreateDirectory` to report "Illegal characters in path"; user completed actual tests across AV1, HEVC, and x264.
- Consolidate user config into root `FilmGrain_Config.ini`: beyond FFmpeg / grav1synth / Grain / LUT paths, save GUI language, LUT Gallery intelligent filtering state, and all adjustable items in Advanced Settings Encoding / Interpolation / HDR / Other.
- Each of four Advanced Settings pages gets independent Restore Defaults for current page only; HEVC Spatial AQ / Temporal AQ, x264 bitrate mode and Preset, H.264 High10, OpenSVPFlow parameters, HDR policy / Tone Mapping and Cinematic Style custom framing persist.
- Older `Lang\FilmGrain_Language.ini` used only as one-time migration source; after migration, language selection managed by unified config; official package no longer includes old config.
- `FilmGrain_Config.ps1` uses merge-save, updating one setting group without overwriting other saved items; GUI, CLI, StudioBridge, and LUT Gallery continue sharing same configuration source.
- Official package includes currently validated OpenSVPFlow `svpflow1_vs.dll`, `svpflow2_vs.dll`, and `open-svpflow-version.txt` to avoid repeated downloads during normal use. Generated `.env`, `_PluginBackup`, and local `_HardwareCaps.json` remain excluded as runtime state.
- Add `.gitignore` to manage local runtime state, and make root `release.bat` a local-only release tool no longer tracked by Git or included in Stable ZIP.
- Official release script synchronously validates unified config, OpenSVPFlow plugins, and runtime exclusion rules; continues using Windows Server 2022 Release workflow without creating, switching, or merging branches.
- User actually tested configuration persistence and UI behavior; AV1 / HEVC / x264 encoding core, Grain algorithms, HDR / LUT / deinterlacing / interpolation chains, and AAC 256k policy receive no additional refactoring.

## v4.8.5 — 2026-09-19

- Advanced Settings → Encoding formally adds HEVC AQ manual controls: **Spatial AQ 0 / 4 / 8 / 10 / 12 / 15**, continuing to default to **8**; `0` disables Spatial AQ.
- **Temporal AQ** remains independent checkbox, continuing enabled by default; actual activation remains constrained by HEVC hardware capability detection.
- HEVC AQ options affect only HEVC main encoding; AV1, x264, and H.264 upload copies retain original AQ logic; bitrate, Grain, HDR, OpenSVPFlow, deinterlacing and AAC 256k are not changed.
- Official release based on control implementation in `v4.8.4_AQTEST_Q8N4R` with completed actual encoding/screenshot comparison, only extends Spatial AQ levels and restores official version marker; user decided against extra testing.
- Official GUI version and release package updated to `v4.8.5` / `FilmGrain_Studio_v4.8.5_Stable.zip`.

## v4.8.4 — 2026-09-19

- Three main encoding paths in main UI's Encoding Method dropdown simplified to **AV1 / HEVC / x264**, no longer placing grav1synth, scanned Grain, or default VBR mode in encoder name, avoiding confusion with independent Grain selections.
- Update Simplified Chinese and English resources together; unavailable hardware still explicitly indicated, but main path names no longer tied to one grain implementation.
- Special workflow name **AV1 No Re-encode · Add/Replace Film Grain** (Chinese and English) unchanged.
- Only GUI display text and version modified; internal encoder indices, GUI/CLI shared StudioBridge, grain algorithms, bitrate, output naming, AAC 256k and other validated encoding logic unchanged.
- Multilingual test package `v4.8.3 TEST H7Q2M` passed actual user testing; official GUI and package updated to `v4.8.4` / `FilmGrain_Studio_v4.8.4_Stable.zip`.

## v4.8.3 — 2026-09-19

- Advanced Settings → Encoding → x264 bitrate mode adds **VBR 3-Pass**, executed strictly in `Pass 1 → Pass 3 → Pass 2` order; default remains VBR 1-Pass.
- GUI / CLI, Grain Plate, Digital Grain, FGSIM, OpenSVPFlow, and H.264 upload copies for AV1 / HEVC support 3-Pass together; preset, tune grain, automatic bitrate, High Motion, VBV, AAC 256k and other existing parameters unchanged.
- Non-default 3-Pass output appends `_3PASS`; intermediate pass failure immediately stops and cleans passlog; FGSIM first-pass failure correctly preserves exit code.
- Unify filename ordering for AV1 / HEVC / x264 main output and H.264 upload copies, arranging encoding method, encoding parameters, grain and parameters, LUT, HDR/subtitle, and other tags in GUI settings panel order.
- AV1 no-re-encode Film Grain metadata addition/replacement compatible with older and current output names; repeated replacement updates only grain marker and retains single `_ADDED` / `_REPLACED` suffix.
- 3-Pass and new naming passed actual user testing; official GUI and release package updated to `v4.8.3` / `FilmGrain_Studio_v4.8.3_Stable.zip`.

## v4.8.2 — 2026-09-18

- Officially integrate FGS Benchmark v1.0: `Utils/FGS_Benchmark.cmd` and companion PS1 call existing StudioBridge, providing full 12-item matrix B01–B09, Q01–Q03.
- Automatically collect environment, source information, full-workflow elapsed time, output frames, processing FPS, MPix/s, file size, average bitrate, and realtime multiplier; generate CSV and Markdown reports. Generate same-frame PNG from specified zero-based frame number, enabling native grain decoding for AV1 screenshots.
- Repository adds two actual benchmark records: frame 313 from Taylor Swift - Look What You Made Me Do, and frame 543 from LG OLED DAYDREAMS. Both completed 12/12 tests in user's RTX 4080 / FGS v4.8.1 environment; preserve original test version, do not rewrite as v4.8.2.
- Benchmark instructions merged into main README and `benchmark/README.md`; changes managed by this CHANGELOG, with no separate Benchmark README/CHANGELOG maintained.
- Windows release workflow excludes full `benchmark/` directory and verifies Benchmark CMD/PS1 must be packaged, benchmark result directories must not; screenshots, reports, and test videos do not enlarge official packages.
- Retain validated Benchmark scripts as-is, without modifying StudioBridge, GUI/CLI encoding core or AV1 / HEVC / x264 parameters; AAC remains 256k.
- GUI status version and official package updated to `v4.8.2` / `FilmGrain_Studio_v4.8.2_Stable.zip`.

## v4.8.1 — 2026-09-18

- Reorganize `README.md`: only maintain current version's functionality, principles, settings, usage suggestions, and known limitations; no longer duplicate version-by-version history, which is maintained exclusively in `CHANGELOG.md`.
- Reorganize three main AV1 / HEVC / H.264 encoding paths, and four grain methods: AV1 Film Grain metadata, real scanned Grain Plate, Digital Grain, and GPU Film Grain (FGSIM); simultaneously reorganize HDR, LUT, deinterlacing, OpenSVPFlow, subtitles, bitrate, upload masters, localization, path configuration, and package structure explanations.
- Retain and continue using the user-augmented v4.8.0 CHANGELOG as official version history baseline.
- GitHub Release pages standardized on Chinese and product descriptions consistent with README; README explains how to use current functionality, CHANGELOG describes version changes.
- Fully inherit v4.8.0 program files and validated features; this version does not modify StudioBridge, AV1 / HEVC / x264, FGSIM, Digital Grain, Grain Plate, HDR, LUT, OpenSVPFlow, deinterlacing, bitrate, subtitles, containers, or AAC 256k encoding logic.
- Official version and release package updated to `v4.8.1` / `FilmGrain_Studio_v4.8.1_Stable.zip`.

## v4.8.0 — 2026-09-18

- Officially introduce Simplified Chinese / English multilingual UI.
- Extract GUI text from program logic into Lang\\zh-CN.ini and Lang\\en-US.ini. Select UI language in upper-right corner; saving and reopening Studio applies it. Missing keys fall back to Simplified Chinese.
- Encoders, bitrate modes, CLI arguments, configuration protocol, and output naming retain fixed internal identifiers; language selection does not change AV1 / HEVC / x264 / FGSIM / HDR / LUT / OpenSVPFlow encoding logic.
- Bilingualize main UI, dynamic dropdowns, media information, Tooltip, subtitles, path configuration and common prompts; English UI uses independent default/minimum window widths to prevent longer text compressing right-side controls.
- Windows PowerShell 5.1 language enumeration compatibility also fixed and included in release smoke test.

## v4.7.5 — 2026-09-18

- Unify grain mode into a single **GPU Film Grain (FGSIM)** item; UI no longer lists Light / Medium / Heavy separately. FGSIM still internally maps the validated Light `0.10`, Medium `0.20`, Heavy `0.30` levels without changes to core algorithm, shader, filter graph, or grain effect.
- Digital Grain, Grain Plate, and GPU Film Grain (FGSIM) use unified **Film Grain Strength** slider. Digital Grain retains Fast Noise intensity control, Grain Plate retains blend ratio control, FGSIM maps slider to Light / Medium / Heavy.
- Fix `Only one filter device can be used` when FGSIM and BWDIF Vulkan simultaneously enabled; BWDIF Vulkan and libplacebo reuse FGSIM-created `vk` filter device instead of creating `deintvk` or appending a second `-filter_hw_device`.
- Only UI parameter passing and HEVC+FGSIM encoding parameter selection changed. AV1, x264 Grain, ordinary HEVC VBR, Digital Grain, Grain Plate, output containers, AAC 256k, interpolation, LUT, HDR, and validated FGSIM pipeline unchanged.
- Official package version normalized to `v4.7.5`, removing test build markers and test documentation.

## v4.7.0 — 2026-09-16

- Officially add **Digital Grain · Fast Noise** as shared pixel-grain engine across AV1 / HEVC / H.264 x264 main paths; does not require external Grain Plate or replace existing AV1 Film Grain metadata or real scanned Grain routes.
- Digital Grain strength becomes continuous slider `0.10–1.00`, default `0.55`; observed references are `0.30` subtle, `0.40` light, `0.55` medium, `0.68` approximately similar to HEVC CT35 85%, `0.75+` pronounced/heavy.
- SDR Digital Grain uses Fast Noise + luma-dependent Mask with approximately 1.333× compositing; measured 1080p / 1440p filter performance about 3× earlier GEQ reference implementation.
- Add 10-bit Digital Grain path under AV1 / HEVC HDR Preserve: only modify Y luma plane, leaving U/V chroma unchanged. Fix test-stage `alphamerge/overlay` negotiating HDR main image down to 8-bit, darkening image and disabling grain.
- Advanced Settings adds **HDR processing policy**: Auto: Convert to SDR for incompatible workflows only (default), Preserve HDR, Force SDR conversion.
- Add HDR→SDR Tone Mapping fallback, default Hable, with Mobius / Reinhard / Gamma / Linear / Clip selectable. In Auto, when x264, BT.709 LUT, OpenSVPFlow, H.264 upload copy, or other SDR-only process is present, convert PQ/HLG input to BT.709 SDR before entering original chain.
- HDR→SDR uses random-suffixed 10-bit HEVC Main10 lossless working file in source directory to avoid cache conflicts; clean it on completion or failure. Fix test-stage working path expanded too early in CMD parenthesis blocks, missing/incorrect activation subroutine label structures, etc.
- AV1 HDR Digital Grain and HDR→SDR+LUT scenarios have completed actual user validation.
- Official version at bottom-right GUI updated to `v4.7.0`; UI uniformly uses Digital Grain wording, with Beta / TEST build markers removed.
- Official package removes v4.7.0 Beta/HDR2SDR test notes and temporary build labels; README / CHANGELOG / README_FilmGrain_Studio / README_Toolkit / STABLE_BASELINE updated together.
- Retain AAC 256k, GUI/CLI shared StudioBridge, HDR Preserve, LUT Gallery, AV1 SFE, OpenSVPFlow, subtitles, Cinematic Style, Batch Summary, and other validated encoding parameters.

## v4.6.3.1 — 2026-09-12

- Fix unstable Windows script line endings in official v4.6.3 ZIP packaged by Linux/Ubuntu runner; could cause CMD to report `The system cannot find the batch label specified` even when label exists.
- v4.6.3.1 does not modify AV1 / HEVC / x264, LUT Gallery, HDR Preserve, Grain, OpenSVPFlow, subtitles, bitrate, AAC 256k, or other encoding parameters; functionality identical to validated v4.6.3.
- Official FGS Release fixed to Windows Server runner; BAT/VBS/CMD in final ZIP forced to CRLF without BOM, PS1 forced to UTF-8 BOM + CRLF.
- Release gate checks all extracted final ZIP BAT/VBS/CMD/PS1 for line endings, BOM, Chinese curly quotes in PS1, trailing spaces after BAT `^`, and static `goto/call :label` targets.
- AV1+LUT path completed actual user validation using Windows CRLF test package M8Q4X.

## v4.6.3 — 2026-09-12

- LUT Gallery adds **Update Preview Images** to synchronize LUT previews directly in gallery, without manually launching BAT from Utils.
- Update mode builds only new/missing LUT previews; existing Change Reference Image retains original behavior of selecting new image and rebuilding all.
- Deletion sync uses conservative safety policy: delete only individual `*_preview.jpg` files explicitly recorded in old Gallery index whose source LUTs are confirmed absent; corresponding Gallery thumbnails precisely deleted by full preview path hash.
- No recursive deletion of preview directories; delete parent only with non-recursive `Directory.Delete(path, false)` when confirmed empty. Protect `_LUT_PREVIEWS` root and thumbnail cache tree.
- Gallery reloads immediately upon completion; top Matched / Total count refreshes without reopening; bottom left shows Added X / Removed Y / Current total Z.
- LUT Gallery UI adjustment: Disable LUT moved to bottom after Use Selected LUT; Update Preview Images after Change Reference Image; pagination right-aligned; folder-dropdown spacing fixed; intelligent-filter status simplified to Intelligent Filter X.
- Feature passed actual add/delete LUT and UI refresh tests; AV1 / HEVC / x264 encoding parameters, HDR Preserve, Grain, OpenSVPFlow, subtitles, AAC 256k, and H.264 upload-copy logic unchanged.

## v4.6.2.1 — 2026-09-12

- Fix AV1/HEVC Generate H.264 Upload Copy in manual bitrate mode possibly reporting `Invalid Studio H.264 upload bitrate` incorrectly.
- After Studio GUI validates integer limits, StudioBridge no longer invokes a second PowerShell/CMD validation of `FG_UPLOAD_BITRATE`; directly use same validated `FG_UPLOAD_BITRATE / FG_UPLOAD_MAXRATE / FG_UPLOAD_BUFSIZE`.
- Manual upload bitrate continues using average bitrate, `maxrate = 3×`, `bufsize = 6×`; e.g. 10000 kbps corresponds to 10000k / 30000k / 60000k.
- AV1 and HEVC H.264 upload copies share same fix branch; x264 main output does not create duplicate H.264 upload copy.
- Existing manual bitrate across AV1 / HEVC / x264 main paths still uses shared `FG_BITRATE / FG_MAXRATE / FG_BUFSIZE` route; no changes to encoding parameters, automatic bitrate, HDR, Grain, LUT, OpenSVPFlow, subtitles, or AAC 256k behavior.
- Fix validated by user on v4.6.2_H264UploadBitrate_TEST_K7M4Q test package.
- Official release restores clean version and filenames without TEST_K7M4Q test markers.


## v4.6.2 — 2026-09-11

- Officially introduce **HDR Preserve**, covering HEVC Main10 and AV1 Main10.
- HDR input automatically detects BT.2020 + PQ / HLG and preserves Primaries / Transfer / Matrix / Range.
- HEVC NVENC now forces `p010le`, fixing Main10 profile with actual 8-bit.
- AV1 continues using `p010le + highbitdepth=1`.
- Final HDR output adds FFprobe signal verification; verification failure does not retain invalid output.
- Mastering Display / MaxCLL / MaxFALL originally present in the source preserved through existing FFmpeg/NVENC path; not fabricated if absent.
- Current HDR Preserve safely bypasses OpenSVPFlow YUV420P8, H.264 x264 main output, H.264 upload copy, and existing LUT processing chain.
- After GUI selects a single HDR file and media probe completes, OpenSVPFlow, H.264 upload-copy, and LUT areas are visually grayed; switching back to SDR restores them. Encoding core still performs safe bypass per file.
- HEVC HDR10/PQ and AV1 HDR both completed actual user testing; 10-bit, BT.2020, PQ, image colors, and original static HDR10 metadata remained normal.
- LUT Gallery adds **Intelligent Filtering**.
- Classification expanded to `Technical / Combined / Creative / Keep`; only high-confidence pure `Technical` items are hidden.
- Add cross-file Creative Family identification: same creative Look with multiple S-Log3 / V-Log / LogC / Rec.709 input variants is preferentially classified Combined and retained.
- Prioritize retention when creative evidence such as Kodak 2383/2393, Film Print / Film Tone / Film Boost / ETERNA exists.
- Intelligent-filter scan report saved to `_LUT_PREVIEWS\_LUT_SMART_FILTER_REPORT.csv`.
- Minor LUT Gallery UI fixes: None / Disable LUT shortened to Disable LUT; widen status area so hidden count displays more fully.
- Official package retains currently organized public AV1 Grain Table collection categorized by 720p / 1080p / 1440p / 2160p and adds upstream source descriptions.
- Clean runtime state `_HardwareCaps.json`, `LUT_Reference_Current.jpg`, local OpenSVPFlow DLL/version state/`_PluginBackup` and similar items from official package.
- Official version marker at bottom of GUI updated to `v4.6.2`.
- README / CHANGELOG / README_FilmGrain_Studio / README_Toolkit / STABLE_BASELINE updated together.
- Official release excludes HDR/LUT Smart Filter test patches, HOTFIX filenames, and test markers.

## v4.6.1 — 2026-09-11

- Film Grain Studio officially adds a dedicated FGS app icon; main title bar and Windows taskbar consistently display red FGS icon instead of default PowerShell icon.
- Taskbar icon set jointly via separate `AppUserModelID`, `RelaunchIconResource`, and form Icon; retain existing hidden PowerShell launch via VBS without additional Launcher EXE.
- Add official `01_Update_OpenSVPFlow.bat` / `Update_OpenSVPFlow.ps1` in `_OpenSVPFlow`: automatically query latest `Z1xus/open-svpflow` Release, download Windows x64 ZIP, and perform CPU and GPU/OpenCL smoke tests before and after replacement.
- Updater automatically backs up current `svpflow1_vs.dll` / `svpflow2_vs.dll` into `_OpenSVPFlow\_PluginBackup` before replacement and rolls back automatically if post-install verification fails. Download temporary directory uses random suffix with restricted safe cleanup scope.
- Updater records `Plugins\open-svpflow-version.txt`, leaves files unchanged if already at latest Release on subsequent runs.
- `00_Setup.bat` retains validated pinned-version first-install duty without changing interpolation parameters or encoding chain; v4.6.1 does not modify AV1 / HEVC / x264, SFE, Grain, LUT, subtitles, deinterlacing, bitrate, Batch Summary, or MPEG-TS sync logic.
- Official release restores clean filenames and `v4.6.1` marker, excludes icon TEST, SVPFlow Benchmark, and OpenSVPFlow TEST updater; README / CHANGELOG remain separate.

## v4.6.0 — 2026-09-11

- Officially introduce **AV1 NVENC multi-engine parallelism / Split Frame Encoding (SFE)**. Add **Multi-Engine Parallel ×N** below Speed / Quality in main window; tooltip displays `NVENC: Split Frame Encoding (SFE)`.
- `×N` determined by NVIDIA NVENC capability detection rather than hard-coded GPU models; RTX 4080 tested at ×2. StudioBridge adds `-split_encode_mode N` only when capable; GUI/CLI continue sharing encoding core.
- SFE allowed only in **AV1 Standard / AV1 UHQ**; AV1 FAST, HEVC, H.264 x264 Grain, and AV1 no-re-encode automatically grayed and unchecked. RTX 4080 testing shows actual end-to-end acceleration for Standard/UHQ; FAST and HEVC Grain not enabled.
- SFE adds **grav1synth 0.2.2+** dependency check. Multi-Engine Parallel automatically disabled for versions below 0.2.2, unknown versions, or unavailable paths; Hardware Caps cache signature records grav1synth path, file status, and version.
- With grav1synth v0.2.2 standalone `OBU_FRAME_HEADER / OBU_TILE_GROUP` compatibility fix for NVENC SFE output, AV1 FAST / Standard / UHQ SFE tests all complete Film Grain injection, remuxing, and final Header verification.
- Fix runtime errors with **interlaced media + OpenSVPFlow interpolation**. OpenSVPFlow remains progressive-only. Progressive input continues using OpenSVPFlow 60 fps; interlaced input automatically bypasses OpenSVPFlow per file and uses existing Field-rate deinterlacing, e.g. 29.97i → 59.94p, 25i → 50p.
- Mixed batch jobs support per-file progressive/interlaced detection without extra intermediate video or second transcode. Deinterlacing still offers BWDIF Vulkan, BWDIF CUDA, or W3FDIF Complex.
- Retain v4.5.2.2 Batch Summary `Started / Completed / Elapsed` compatibility fix, unified AAC 256k policy, LUT / Grain / subtitles / Cinematic / H.264 upload copy, MPEG-TS timestamp sync, and other validated encoding parameters unchanged.
- Official version restores clean identifier `v4.6.0`, excludes TEST build files; README / CHANGELOG remain separate.

## v4.5.2.2 — 2026-09-10

- Fix v4.5.2 compatibility issue on some Windows / PowerShell environments where Batch Summary `Started`, `Completed`, and `Elapsed` all displayed `Unavailable`.
- Timing implementation separately retrieves start UTC ticks, local start time, local completion time, and total seconds, instead of combining values into a line for secondary splitting by `for /f`, reducing failures from layered CMD/PowerShell quoting and delimiter differences.
- `Elapsed` retrieves integer seconds only from PowerShell, then BAT formats cumulative `HH:mm:ss`; start/completion remain local time.
- Add pure BAT fallback timer using `%DATE% / %TIME%`: can still report start, completion, and batch elapsed when PowerShell time command fails, avoiding all three fields reverting directly to `Unavailable`.
- Fix remains in GUI/CLI shared `FilmGrain_Universal_HEVC_AV1_StudioBridge.bat`, with same statistics definition for both entries. Revised build actually tested on user's laptop and desktop.
- Except Batch Summary timing compatibility, no changes to AV1 / HEVC / x264 encoding parameters, Grain, LUT, subtitles, deinterlacing, OpenSVPFlow, H.264 upload copies, AAC 256k, or other validated processing logic.
- Official release restores clean version `v4.5.2.2`, no test build labels, test updaters, or temporary backups; README/CHANGELOG remain separate.

## v4.5.2 — 2026-09-10

- GUI/CLI shared **Batch Summary** adds `Started`, `Completed`, `Elapsed`, showing start time, completion time, and actual total elapsed after batch completes.
- Timer starts after all encoding parameters confirmed and just before entering Batch processing, ends at final `:FINISHED` summary; main encoding and actually enabled subsequent phases such as OpenSVPFlow, x264 2-Pass, and H.264 upload copy all included in one total.
- `Started / Completed` display local system time as `yyyy-MM-dd HH:mm:ss`; `Elapsed` computes difference in UTC ticks and displays `HH:mm:ss`, avoiding cross-midnight errors and continuing to accumulate hours beyond 24.
- Timing only added to GUI/CLI shared `FilmGrain_Universal_HEVC_AV1_StudioBridge.bat`, same statistics definition across both, without copying a second core.
- Feature completed actual user testing; v4.5.1 AV1 / HEVC / x264, bitrate policies, Grain, LUT, subtitles, deinterlacing, OpenSVPFlow, upload copies, and audio processing unchanged.
- Official release restores clean identifier `v4.5.2`, no BatchTime test updater, test build name, or temporary backups; README/CHANGELOG remain separate.

## v4.5.1 — 2026-09-09

- H.264 x264 Grain default policy changes from `preset slow + tune grain + true 2-pass` to **`preset faster + tune grain + VBR single-pass`**; actual user testing completed, significantly reducing ordinary x264 Grain time.
- Advanced Settings → Encoding adds **x264 bitrate mode**: `VBR single-pass (default/recommended)` and `VBR 2-Pass`. Fully retain 2-Pass for user-selected tasks requiring more precise average bitrate/file size allocation, no longer forcing it for Film Grain retention.
- Advanced Settings → Encoding adds **x264 Preset**: `Faster (default/recommended)`, `Medium`, `Slow`; all continue fixed `tune grain`, with automatic bitrate, high motion, `maxrate = 3×`, `bufsize = 6×`, 10-bit preprocessing / 8-bit dither and High10 logic unchanged.
- H.264 x264 Grain main path and AV1/HEVC Generate H.264 Upload Copy read same x264 Preset / Pass settings; upload copies still fixed High 8-bit, High10 remains exclusive to H.264 main output.
- GUI and CLI simultaneously support new x264 Preset / Pass selection; default Faster + VBR single-pass outputs retain clean official filenames; append parameter-identifying suffix only for Medium/Slow or 2-Pass, avoiding default and non-default outputs erroneously considered already existing.
- Independent `Utils\AV1_FilmGrain_Bake_for_Social_Upload.bat` excluded from this change and retains validated `slow + tune grain + 2-pass` standalone tool strategy.
- Official release based on v4.5.1 test version validated by user; remove test build labels and descriptions; AV1/HEVC parameters and existing processing chain unchanged.

## v4.5.0 — 2026-09-09

- **H.264 x264 Grain officially upgraded to third main encoding path**, alongside AV1 NVENC and HEVC NVENC. Reuses scanned Grain / LUT / Cinematic / subtitle / deinterlacing / OpenSVPFlow preprocessing, final `libx264 / preset slow / tune grain / true 2-pass`.
- H.264 defaults to 10-bit preprocessing until final encoding boundary and outputs more compatible High Profile 8-bit; use error-diffusion dither if capabilities pass. Advanced Settings adds **H.264 High10 (experimental)**, default off, using `yuv420p10le / High 10 Profile` when on.
- Unified **visible automatic bitrate policy** across AV1 / HEVC / H.264 main paths: calculate from encoder + output resolution + final FPS + high-motion state; show actual kbps in main UI, task log simultaneously prints resolution tier, 60 fps baseline, FPS factor, `b:v`, `3× maxrate`, `6× bufsize`. Respect manual bitrate when auto disabled.
- Unified 60 fps auto-bitrate baseline: normal motion AV1/HEVC/x264 respectively for 720p `3.5/4/5M`, 1080p `5/6/7.5M`, 1440p `7/8/10M`, 2160p `10/12/15M`; high motion respectively `6/7/10M`, `9/11/15M`, `12/15/20M`, `18/22/30M`.
- FPS factor uses nonlinear scaling suitable for grain material: 24≈0.60, 25≈0.62, 30≈0.70, 50≈0.90, 60=1.00, 120≈1.65, with interpolation between. Cinematic cropping, field-rate, and OpenSVPFlow final dimensions/FPS all participate in calculation.
- Global **High Motion** controls all three paths: beyond increased automatic bitrate, AV1 / HEVC NVENC use Lookahead 32, Fullres Multipass, adaptive B, and scene-cut if actually supported; x264 uses `b_strategy 2` when detected supported, still retaining `slow + tune grain + 2-pass`.
- HEVC/AV1 **Generate H.264 Upload Copy** drops old NVENC fixed bitrate and x264 Tier selections, fixed to unified x264 Grain 8-bit; upload copy has independent auto/manual bitrate box but shares resolution/final FPS/high-motion policy with x264 Grain main path; VBV remains 3×/6×. High10 does not affect upload copy.
- H.264 main path, High10, HEVC, AV1, OpenSVPFlow interpolation, and relevant combinations completed actual user testing; v4.4.3 MPEG-TS OpenSVPFlow A/V sync fix and v4.4.5 interpolation+H.264 upload reuse logic unchanged.
- Official package restores clean version marker `v4.5.0`, removing test descriptions/TEST labels; README and CHANGELOG remain separate.

## v4.4.5 — 2026-09-09

- When OpenSVPFlow 60 fps interpolation enabled, GUI/CLI no longer disable **Generate H.264 Upload Copy**; interpolation and upload master can complete in same task.
- AV1+OpenSVPFlow upload route continues reusing final AV1 main output, using `libdav1d` to synthesize AV1 Film Grain metadata into real grain pixels before H.264 generation, without repeated interpolation.
- HEVC+OpenSVPFlow adds dedicated upload branch directly reusing final HEVC main output with completed 60 fps interpolation, scanned Grain, LUT, Cinematic, and subtitles; then generates H.264 without rerunning OpenSVPFlow or rendering Grain/LUT/framing/subtitles again.
- HEVC upload route without OpenSVPFlow retains v4.4.4 behavior, directly repeating Grain/LUT/deinterlacing/Cinematic from original source to avoid normal workflow second-generation transcode from main HEVC output.
- H.264 upload quality and bitrate rules remain: three NVENC P7 levels and three `libx264 / preset slow / tune grain / 2-pass` levels; x264 continues FPS + resolution + motion factor scaling, VBV `maxrate = average bitrate × 3`, `bufsize = average bitrate × 6`.
- H.264 upload audio remains unified **AAC 256 kbps / stereo / 48 kHz**; v4.4.3 validated `.ts / .mts / .m2ts + OpenSVPFlow` A/V timestamp sync fix unchanged.

## v4.4.4 — 2026-09-09

- Update standalone `Utils\AV1_FilmGrain_Bake_for_Social_Upload.bat`: synchronize H.264 upload encoder from old `h264_nvenc` to **libx264 / preset slow / tune grain / 2-pass**, matching validated Studio x264 Grain high-quality strategy.
- Standalone tool adds input codec detection: AV1 uses `libdav1d` to synthesize Film Grain metadata into real grain pixels; HEVC and other inputs use FFmpeg automatic decoding, fixing repeated `Unknown OBU type` and conversion failure when HEVC output was forced through libdav1d.
- Standalone x264 upload tool synchronizes Studio Recommended / High Quality / Extreme levels and normal motion 0.5× / high motion 1.0× budget; bitrate scales by actual FPS + resolution + motion factor, VBV `maxrate = average bitrate × 3`, `bufsize = average bitrate × 6`.
- Reconnect standalone upload tool to unified project `FilmGrain_Config.ini` / `FilmGrain_Config_Load.bat` path config; official release retains no test-stage hard-coded FFmpeg path.
- Restore/unify standalone H.264 upload audio to **AAC 256 kbps / stereo / 48 kHz**.
- Other v4.4.3 validated OpenSVPFlow MPEG-TS timestamp sync, GUI/CLI encoding core and Film Grain functionality unchanged.

## v4.4.3 — 2026-09-08

- Fix A/V sync problem with **OpenSVPFlow + MPEG-TS inputs**.
- For `.ts` / `.mts` / `.m2ts` with OpenSVPFlow enabled, automatically detect source video and audio start timestamps and preserve original relative A/V timing.
- HEVC+OpenSVPFlow and AV1+OpenSVPFlow both completed actual validation.
- Timeline correction applies solely to MPEG-TS inputs with OpenSVPFlow enabled; MP4/MKV and other ordinary containers and non-interpolation processes retain original stable path.
- Fix addresses loss of original MPEG-TS PTS offsets when VSPipe rebuilds video timeline from zero.

This file records major changes in official releases. `README.md` maintains only current-version features and instructions, without repeating version update summaries.

## v4.4.2 — 2026-09-07

- Officially introduce **OpenSVPFlow GPU 60 fps interpolation**: local `_OpenSVPFlow` runtime installed once via `00_Setup.bat`, pinned VapourSynth R79, BestSource 21.0, and `open-svpflow nightly-20260804-5ef4260`. Capability detection uses actual CPU/GPU/OpenCL smoke testing rather than hard-coded GPU models.
- Main UI adds two interpolation modes, **Smooth / Auto Balance**: default Smooth corresponds to `scene.mode=0`, Auto Balance to `scene.mode=3`; default retains validated Algo 13, `Super pel=1 / gpu=1 / full=true`, and EncodeGUI-inspired Analyse profile.
- Add separate **Advanced…** settings window in upper right, classified by Encoding / Interpolation / Other; current advanced interpolation items support SmoothFps Algo, Analyse Profile, Artifact Mask Area, and restoring recommended values. Common items remain on main UI; future advanced parameters consolidated in this window.
- OpenSVPFlow uses **VSPipe Y4M → FFmpeg pipeline**, avoiding huge intermediate video on HEVC and AV1 main chains; add FFprobe validation of SVP route output/AV1 intermediate to avoid Windows CMD pipe exit code masking FFmpeg failure. HEVC+OpenSVPFlow+LUT+Grain completed actual testing.
- OpenSVPFlow mutually exclusive with auto deinterlacing/normal cinematic frame-rate selection; once enabled, output frame rate taken over at 60 fps. Current version accepts progressive input only, H.264 upload copy temporarily disabled with interpolation; validated interpolation path uses YUV420P8 internally, intended for progressive SDR interpolation, not HDR/end-to-end 10-bit fidelity chain.
- Studio UI uses approximately **1320×960** client area and 32 / 35 / 33 three-column layout as new baseline. GPU, driver, FFmpeg, configuration cache, and AV1 / UHQ / HEVC-Vulkan / OpenSVPFlow capacities moved to bottom single-line StatusStrip, displaying version/build marker on right.
- Fix Output Frame Rate incorrectly grayed after startup when interpolation unchecked; now lock Field-rate only when currently selected source explicitly detected interlaced; progressive/unknown keep frame rate dropdown enabled.
- Enable native ToolTip on file list; hover shows full filename even when truncated by column width.
- Test/RC/temporary Bugfix build's lower-right version bar uses complete build label and random anti-cache suffix; official release restores clean version **`v4.4.2`**.
- Official package removes test-stage `FilmGrain_Studio_DEBUG.bat` and `README_OpenSVPFlow_TEST.txt`; README/CHANGELOG remain separate. PS1 continues UTF-8 BOM, checking for absence of `“ ” ‘ ’`, the four Chinese curly quotes that may cause Windows PowerShell 5.1 misparsing.

## v4.4.1 — 2026-09-06

- Integrate **existing AV1 Grain Tables (film / Photon)** from test branch into Studio: recursively load `.tbl / .txt`, reusing same Grain Table for regular AV1 re-encoding and AV1 No Re-encode · Add/Replace Film Grain.
- `_AV1_Grain_Tables` categorized by `720p / 1080p / 1440p / 2160p` resolution. GUI shows nearest tier to source by default; unlabeled checkbox on right switches to all resolutions and ToolTip shows current automatic match.
- Within same resolution tier, parse actual dimensions such as `3840x1600 / 3840x2160` and sort by proximity to source size, improving selection efficiency of Grain Tables for 1440p/4K cinematic framing.
- Fix Chinese path mojibake in Grain Table branch GUI logs; background CMD, temporary result files, and .NET log reading uniformly use UTF-8.
- Fix output filenames accumulating old `_AV1GS_... / _AV1FG_...` tags on repeated AV1 no-re-encode grain addition/replacement; now replace only Grain tag and retain existing encoding information to avoid unlimited filename growth.
- All project paths re-encoding audio unified to **AAC 256 kbps**; MP4 main output, AV1 no-re-encode MP4, and H.264 upload copy all 256k. Original audio-preserving paths using `-c:a copy`, such as MKV, unchanged.
- GUI hardware information area localizes capability cache state to Chinese: first successful detection displays Configuration: Adapted, cache read displays Configuration: Cached. Internal cache state fields remain original English values to avoid affecting logic.
- README officially adds two sources of ready-made Grain Tables: `Boulder08/chunknorris` and `nekotrix/AV1-Photon-Noise-Tables`. Official packages do not redistribute third-party Grain Table data.

## v4.3.1 — 2026-09-06

- Fix missing-preview creation via Create Thumbnails in GUI configuration after changing LUT Gallery reference image reverting to factory reference and causing inconsistent thumbnail reference images within same Gallery.
- Retain `_LUT_Tools\LUT_Reference_Default.jpg` as read-only factory reference; when user changes reference image in Gallery, uniformly convert/save selected image as `_LUT_Tools\LUT_Reference_Current.jpg`.
- Gallery full rebuild, GUI config missing thumbnails, and standalone LUT preview generator all prioritize `LUT_Reference_Current.jpg`; fall back to `LUT_Reference_Default.jpg` only if current image absent.
- `LUT_Reference_Current.jpg` is runtime user state, not preinstalled in official release. Created automatically after first reference change; latest reference remains reusable after moving entire toolkit without external path to original image.
- LUT selection, Recent / Favorites, preview naming, no-overwrite policy for existing thumbnails, and encoding core retain v4.3.0 validated behavior.


## v4.3.0 — 2026-09-06

- Refine auto-naming of AV1 no-re-encode mode: if source has no Film Grain, output `_AV1FG_<Preset>_ADDED`; if source already has Film Grain, output `_AV1FG_<Preset>_REPLACED`.
- On repeated grain replacements, automatically remove old project-generated trailing `_AV1FG_..._ADDED/REPLACED` chain before writing current grain name, avoiding unlimited filename growth after multiple tests.
- Final filename cleanup now occurs after successful AV1 Film Grain verification; independent `FilmGrain_AV1_FinalizeName.ps1` performs Literal/.NET path operations to avoid secondary parsing of Chinese paths and CMD special characters such as `& ^ ( ) !`.
- If Studio GUI has completed source AV1 grain detection, reuse result directly for `ADDED / REPLACED`; standalone BAT invokes helper only once for shell-free `grav1synth inspect` via `.NET Process`.
- Fix PowerShell 5.1 treating normal grav1synth stderr `INFO` as `NativeCommandError`, and Chinese mojibake in final rename output in GUI logs.
- AV1 video stream handling, grav1synth injection, remuxing, and final Film Grain validation retain v4.2.9 validated logic; changes limited to output naming and log display.


## v4.2.9 — 2026-09-06

- Officially integrate `AV1_Grav1synth_Add_Replace_FilmGrain_NoReencode.bat` into Studio GUI. For single AV1 input, Encoding Method adds **AV1 No Re-encode · Add/Replace Film Grain**; video stream not re-encoded, only AV1 Film Grain metadata added/replaced.
- Selecting AV1 no-re-encode automatically disables bitrate, speed, deinterlacing, output frame rate, LUT, Cinematic, H.264 upload copy, and other re-encoding features. AV1 Film Grain parameters and MP4/MKV container selections remain available. Standalone BAT multi-file capability unchanged.
- Add async `grav1synth inspect` for selected AV1 input, displaying media information on separate line **AV1 Film Grain: None / Luma / Luma + Chroma**. Remove low-value container field to reserve fixed space for grain status.
- Normalize Chinese UI text for Encoding Method and AV1 Grain settings including AV1 · grav1synth Film Grain (default), HEVC · Scanned Film Grain, AV1 · Film Grain Metadata, Grain Method, Film Preset, Film Format, Film Stock, ISO Sensitivity, and Luma + Chroma. Proper names such as AV1/HEVC/grav1synth, preset and film model names retain English.
- GUI **Configuration → Grain Root Directory** refresh extends statistics to original MOV, native-resolution Cache, and 1080p Cache; if missing, enable Generate High-Speed Cache, directly invoking existing `FilmGrain_MOV_to_HEVC_Lossless_Cache.bat` to fill missing caches of both types, without overwriting existing files.
- Cache BAT adds optional `1 / 2 / 3` mode parameter; GUI passes `3` directly for noninteractive generation, avoiding log window inability to provide keyboard input to `set /p` menu. Standalone BAT still retains original interactive menu.
- GUI **Configuration → LUT Root Directory** refresh extends statistics to both `.cube` LUT and Gallery previews. If missing, enable Create Thumbnails using default reference to generate only missing previews without overwriting existing thumbnails. To change reference and fully rebuild, still use LUT Gallery's Change Reference Image.
- LUT preview generation script adds explicit FFmpeg path entry so GUI uses FFmpeg from current unified config; AV1 no-re-encode tool adds Studio noninteractive entry. GUI and standalone Utils continue sharing the same validated processing core.
- Retain v4.2.1 unified path config, hardware capability probing, and HEVC/AV1 main encoding core unchanged. This release focuses on consolidating commonly used standalone Utils into GUI and synchronizing related status display and interactions.



## v4.2.1 — 2026-09-06

- Add root unified path configuration `FilmGrain_Config.ini`; GUI, CLI, StudioBridge and associated Utils read external dependency paths from one configuration, ending separately maintained hard-coded paths across scripts.
- GUI adds **Configuration…** in upper right to centrally manage FFmpeg, grav1synth, HEVC Grain root, and LUT root. Internal project scripts still use relative paths so toolkit remains portable.
- Simplify FFmpeg setting to one **FFmpeg Directory**, default `E:\EnCoder\FFMpeg\x64\bin`; program automatically uses `ffmpeg.exe` and `ffprobe.exe` within directory without separately configuring executables.
- All configuration paths provide Browse… and `↻` Refresh. Browsing triggers detection immediately; manually entered paths do not automatically scan until user explicitly refreshes.
- FFmpeg detection displays availability and individual versions of `ffmpeg.exe` / `ffprobe.exe`; grav1synth displays executable detection and version.
- Grain root refresh recursively counts original `.mov` Grain Plates; LUT root refresh counts `.cube` LUTs usable by Gallery.
- Save only performs fast path existence check and writes INI, without launching FFmpeg/grav1synth or scanning directories recursively to avoid unnecessary pauses.
- GUI hardware information adds FFmpeg version alongside NVIDIA driver version and capability cache status.
- `FilmGrain_Config.ini` uses UTF-8 without BOM; PS1 / BAT handle encoding and CMD special characters through unified config reader, retaining project rules for BAT/VBS without BOM and PS1 UTF-8 BOM.
- Retain v4.1.0 validated HEVC / AV1 / subtitles / H.264 upload / deinterlacing / Cinematic / LUT / Grain encoding logic unchanged. Changes limited to consolidating configuration and status display.
- Before official release, rerun script encoding, BOM, CRLF, CMD `^` continuation trailing whitespace, residual old FFmpeg `13.0\bin` path, file layout, and ZIP CRC audit.


## v4.1.0 — 2026-09-05

- Decouple subtitles from H.264 upload copy into an **independent toggle**; no requirement to enable Generate H.264 Upload Copy to burn subtitles.
- Main HEVC / AV1 output can now burn subtitles directly; if H.264 upload copy also generated, it includes same subtitle set.
- On AV1 path, subtitles burned into Main10 base image before Film Grain metadata injection; subsequent H.264 upload copy directly inherits burned-in subtitles, avoiding repeated burning.
- Main output filenames with subtitles append `_SUB` to avoid overwriting/confusion with subtitle-free versions.
- Simplify/unify subtitle positioning: no longer determine lower Cinematic black-bar height; always reference **bottom edge of final output image**.
- Default bottom subtitle margin adjusted from v4.0.0's 25 px to **5 px (1920-width baseline)**, still scaled proportionally by output width.
- When top/bottom black bars enabled, they are part of final output; subtitles naturally occupy bottom bar. Without bars, subtitles sit directly at bottom of video and can overlap a small part of image.
- Retain embedded text subtitles, same-name external subtitles, browse external subtitles, GB18030 fallback, `huiwen-mincho`, 1080p baseline font size 69, white text with black Outline 1 / Shadow 1.
- Other v4.0.0 encoding logic unchanged: x264 `slow + tune grain + 2-pass`, FPS + resolution + motion-scaled bitrate, VBV 3× / 6×, all three NVENC P7 tiers.
- Before official release, rerun BAT/VBS BOM, PS1 BOM, BAT label reference, CMD `^` continuation, CRLF, Markdown/TXT encoding and ZIP CRC audit.

## v4.0.0 — 2026-09-05

- H.264 upload path officially upgraded to core v4 feature: retain NVENC P7 fixed-bitrate tiers and adopt **libx264 / preset slow / tune grain / 2-pass** as high-quality grain-retention path.
- Simplify NVENC upload tiers to `6000 / 8000 / 15000 kbps`, default still 8000 kbps; NVENC tiers not automatically scaled by resolution.
- x264 Grain continues Recommended / High Quality / Extreme tiers; bitrate algorithm extended from v3.4.0 FPS scaling to **FPS + actual output resolution + motion factor**.
- x264 automatic bitrate formula: `60p tier baseline × FPS/60 × sqrt(output pixels / 1920×1080) × motion factor`, rounded to 500 kbps increments.
- Add **High Motion Video** checkbox, off by default: normal motion uses 0.5× full automatic bitrate; check to restore 1.0× high-motion budget. Actual 1080p60 recommended tier corresponds to 7.5M / 15M.
- Resolution scaling uses square root of pixel area: 720p≈0.67×, 1080p=1×, 1440p≈1.33×, 4K=2×; 4K no longer uses same total bitrate as 1080p.
- **Actual effective output dimensions** after Cinematic crop participate in x264 bitrate calculation, so cinematic sizes like 1920×804 and 3840×1608 automatically obtain reasonable bitrates.
- x264 Grain retains validated VBV: `maxrate = average × 3`, `bufsize = average × 6`, constraining transient bitrate peaks on extremely fast scenes while retaining grain.
- Reorganize Studio UI: place High Motion Video and Subtitles… separately below H.264 upload quality row; framing/driver/capability and other informational text moves down to avoid crowded wrapping in Cinematic/upload options section.
- H.264 burned-in subtitles retain v3.4.0 validated approach: embedded, same-name external, browse external, GB18030 fallback, `huiwen-mincho`, 1080p baseline font size 69, default 25 px from effective image bottom edge scaled by output width.
- GUI/CLI retain shared `StudioBridge` encoding core; CLI x264 Grain selection likewise supports high-motion switch and FPS/resolution scaling.
- Before official release, rerun BAT/VBS BOM, PS1 BOM, BAT label references, CMD `^` continuation, CRLF, Markdown/TXT encoding, and ZIP CRC audit.

## v3.4.0 — 2026-09-05

- H.264 upload copy adds **hard subtitle burning**, affecting only upload copy, not main HEVC/AV1 output.
- Subtitle sources include embedded text subtitle dropdown selection, same-directory same-name `.srt / .ass / .ssa / .vtt` automatic match, and browsing local subtitle file; multi-file tasks match each file automatically.
- Add external subtitle charset compatibility: automatic Unicode BOM/strict UTF-8 detection, non-UTF-8 Chinese subtitles fall back automatically to **GB18030 (compatible with common GBK / ANSI)**.
- Default subtitle style becomes `huiwen-mincho`, 1080p baseline font size `69`, white text, black Outline 1 / Shadow 1; default distance from effective picture bottom adjusted from testing-stage 20 px to **25 px**. Font size, margin, outline, and shadow automatically scale proportionally by width relative to 1920 px.
- Move Studio Subtitles… button to **same row as Cinematic Style**; redistribute H.264 upload row space to avoid wrapping Generate H.264 Upload Copy text.
- Simplify H.264 NVENC upload tiers to `6000 / 8000 / 15000 kbps`, uniformly upgrade to **preset P7**; default still 8000 kbps.
- Add CPU high-quality upload path **libx264 / preset slow / tune grain / 2-pass** for more efficient retention of real film grain.
- x264 Grain provides Recommended / High Quality / Extreme tiers with **average bitrate automatically scaled to actual output FPS**: 60p baselines 15 / 20 / 25 Mbps respectively, 24p about 6 / 8 / 10 Mbps, final values rounded to 500 kbps increments.
- All three x264 Grain tiers use tested stable VBV `maxrate = average × 3`, `bufsize = average × 6`. 60p recommended tier equals 15M / 45M / 90M, resolving playback block artifacts from uncontrolled instant bitrate spikes in extremely high-motion scenes with unrestricted 2-pass.
- AV1 upload path continues using `libdav1d` to synthesize Film Grain metadata into real grain pixels before compression; HEVC upload path continues rerunning Grain/LUT/deinterlacing/Cinematic from original video to avoid second-generation transcode from main output.
- GUI and CLI continue sharing `StudioBridge` encoding core; before official release, recheck all BAT label references, CMD special characters, `^` continuations, file encoding, and ZIP CRC.

## v3.3.1 — 2026-09-04

- H.264 upload master changes from AV1-exclusive to **shared HEVC / AV1**, enabled simultaneously in GUI and CLI.
- Add H.264 upload bitrate selections: `6000 / 8000 / 10000 / 12000 / 15000 / 18000 / 20000 / 30000 kbps`; default 8000 kbps. Output filename includes selected bitrate for multi-tier testing.
- HEVC upload version directly reruns same Grain/LUT/deinterlacing/Cinematic chain from original video before H.264 encoding, avoiding second-generation transcode from main HEVC output.
- Merge `FilmGrain_MOV_to_HEVC_Lossless_Cache.bat` and old 1080p Cache tool; unified script generates native-resolution, 1080p, or both Cache types; remove old `FilmGrain_MOV_to_1080p_HEVC_Lossless_Cache.bat`.
- Cache verification becomes **actual 10-bit sample-exact**: reference SHA-256 from same P010 frame stream as NVENC, normalized to `yuv420p10le` before comparison, fixing false validation failures caused by P010 low 6-bit padding differences on T600; RTX 4080 and T600 Laptop actual tests passed.
- Fix `StudioBridge.bat` erroneously saved as UTF-8 BOM causing `@echo off` failure and BAT debug command echoing in GUI logs.
- GUI/Studio mode no longer displays single-file `Actual commands` debug output; CLI single-file mode keeps it for troubleshooting.
- Formalize release encoding rules and check before packaging: **BAT/VBS use BOM-free ASCII-compatible encoding; Windows PowerShell 5.1 PS1 uses UTF-8 BOM; Markdown UTF-8; Chinese TXT UTF-8 BOM.**

## v3.3 — 2026-09-04

- Add automatic deinterlacing and Field-rate output.
  - Default: **BWDIF Vulkan**.
  - Alternative: **BWDIF CUDA**.
  - High-quality comparison: **W3FDIF Complex**.
  - Automatically read FFprobe `field_order`; `tt / bb / tb / bt` considered interlaced, progressive/unknown automatically bypassed.
  - 29.97i automatically outputs 59.94p; 25i automatically outputs 50p.
- Film Grain Studio's output frame rate prompt shows e.g. `Auto (29.97i → 59.94p)` for detected interlaced media.
- HEVC and AV1 share Cinematic Style framing:
  - **Letterbox · Keep Original Resolution** (default, suitable for adding subtitles to black bars later);
  - **Crop · Output Effective Approximately 2.39:1 Image**.
- HEVC scanned Grain path still adds black bars after Grain compositing so no scanned grains appear in pure-black areas.
- Ordinary AV1, AV1+LUT, and AV1 UHQ share Cinematic framing selection logic.
- Official CLI entry now directly invokes interactive mode of `Utils\FilmGrain_Universal_HEVC_AV1_StudioBridge.bat`; GUI and CLI henceforth share the same encoding core instead of separately maintaining two scripts.
- CLI adds deinterlacing method selection simultaneously, using same Field-rate, Cinematic, LUT, Grain, and encoding parameter logic as GUI.
- Fix incorrect CMD `IF /I NOT` syntax ordering in Cinematic summary to avoid unexpected token errors before encoding in Letterbox/Crop modes.

## v3.2 — 2026-09-03

- LUT Gallery adds **Change Reference Image**, directly selecting new image and overwriting all generated LUT previews.
- Show separate progress window during generation, temporarily lock Gallery operations, automatically refresh thumbnails upon completion.
- Page number changes from entry box to read-only dropdown that displays current page and permits selecting any page directly.
- Retain existing Previous/Next, PageUp/PageDown wraparound, search, folder filter, Recent, and Favorites behavior.

## v3.1 — 2026-09-03

- Add actual NVIDIA GPU, driver, and FFmpeg capability probing rather than hard-coding parameters based on fixed GPU models.
- Automatically detect AV1, HEVC, H.264 NVENC, Main10, B-frame, B-reference, Spatial / Temporal AQ, Lookahead, Multipass, NVDEC CUDA, and Vulkan, only enabling parameters actually supported by environment.
- Add **AV1 UHQ**; shown only for GPU/driver/FFmpeg combinations passing micro-encoding test.
- Add `Utils\_HardwareCaps.json` capability cache; read directly if environment unchanged.
- H.264 social upload master automatically selects 6 / 8 / 10 / 12 Mbps based on effective resolution.
- Fix T600 / RTX 4080 capability detection and cache-state display issues.

## v3.0 — 2026-09-02

- Organize Film Grain project into official stable release structure; unify GUI/CLI entry points and `Utils`, `_LUT_Tools` directories.
- Remove historical standalone version numbers from script filenames; fixed component filenames, with project version only in complete release archive.
- Combine GUI Studio, CLI, HEVC scanned Grain, AV1+grav1synth, LUT Gallery, Cinematic Style, automatic film frame rate, MP4/MKV, and multi-file handling into one toolkit.
- `README.md` serves as baseline for GitHub project's current functionality and instructions.
