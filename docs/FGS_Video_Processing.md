<a name="画面处理"></a>
# Video Processing

English · [简体中文](FGS_Video_Processing.zh-CN.md)

Technical reference for cropping, resizing, HDR, frame interpolation, LUTs, film borders and GPU previews.

[Project home](../README.md) · [Version history](../CHANGELOG.md)

<a name="前处理"></a>
## Preprocessing

"Preprocessing..." at the top of the encoding area opens three tabs: "Filter / Resize / Crop". Enabled modules appear in the label, e.g. "Preprocessing [bilateral] [Resize 1080p]". Subtitle settings precede the framing options. The filter tab currently provides CPU Bilateral; Resize uses Vulkan/libplacebo Lanczos (see [Resize](#画面缩放resize)).

Disabled by default; when enabled the defaults are `sigmaS=3 / sigmaR=0.05 / planes=1`. sigmaS controls spatial radius (0–512), sigmaR controls tolerance of differences between pixels (0–1), and planes is a channel bitmask (0–15; 1=Y, 2=U, 4=V, 6=UV, 7=YUV, 0=no processing). Stronger values do not necessarily improve image quality; compare the defaults first.

CPU Bilateral follows the existing deinterlacing, HDR conversion and interpolation stages and precedes color grading/LUTs and newly added grain. It enters the filter as `yuv420p10le`; output pixel format is determined by the original encoding path. Existing 8-bit boundaries in certain SDR interpolation, FGSIM and digital-grain paths are not upgraded to 10-bit by this. Hardware decoding retains its existing policy; the CPU filter may reduce speed.

<a name="前处理的组合与预览"></a>
## Preprocessing Combinations and Preview

As of v5.0.88, **progressive SDR CPU Bilateral + real scanned Grain Plate + film border** can retain GPU S4: Bilateral still runs on the CPU, scanned grain and static/animated borders are composited in Vulkan/libplacebo, then forwarded to CUDA/NVENC; there is no additional CPU border fallback. HDR, non-Plate and other unverified preprocessing combinations retain their existing restrictions.

Preprocessing participates in unified/independent configuration, per-task snapshots, and simple/full presets. It is disabled in older configurations and when loading older presets. Confirming the settings window saves changes; cancelling keeps the previous values. Restoring defaults requires confirmation. Window position and size are remembered separately and not stored in tasks or presets.

The encoding preview at the bottom uses the same production parameters as final encoding. Four-way grain previews use the same Bilateral filter construction; when enabled, the AV1 synthetic-grain comparison first processes a common base clip of up to 40 frames. Four-way LUT-only comparisons and color grading tools remain independent for their original purposes rather than previewing the entire processing chain. The encoding preview is authoritative for overall image quality. AV1 grain replacement without re-encoding and the standalone grain-baking tool do not provide preprocessing.

<a name="画面缩放resize"></a>
## Resize

In v5.5.3, compatible regular HDR→SDR + Resize graphs can fuse adjacent Vulkan/libplacebo filters, eliminating the intermediate download and re-upload. The original resizing algorithm, dimensions, and color parameters are unchanged; final planar-format output still uses the original encoding tail. For actual eligibility, fallback and RTX 4080 acceptance see [GPU Zero-Copy II](FGS_Encoding.md#普通编码-gpu-zero-copy-ii).

Select 720p / 1080p / 1440p / 2160p or custom width and height on "Preprocessing → Resize". Disabled by default. Uses Vulkan/libplacebo Lanczos and reports an explicit error if unavailable; it does not substitute another algorithm. The initial check is cached by FFmpeg file identity and is not repeated when opening settings.

Preserving the display aspect ratio is enabled by default: selected dimensions define a bounding box without padding or extra cropping. Resizing 3840×1600 to 1080p produces 1920×800; portrait 1080×1920 produces 608×1080. Custom dimensions permit stretching only after aspect-ratio preservation is disabled; output dimensions are even and pixels are square. Existing framing crops occur before resizing, and black-bar masking coordinates scale proportionally.

Resize runs after existing deinterlacing, interpolation and HDR conversion, before added grain. Bilateral precedes Resize; color grading and LUTs follow it. Output filename includes the `_RS宽x高` (width × height) suffix; automatic bitrate, grain buffers and subtitle layout use final dimensions. Original baked-in grain scales with the picture, while new grain is generated at output dimensions.

Unified/independent configurations, simple/full presets, encoding preview and four-way grain preview share the resizing parameter core. Four-way 1:1 preview displays output pixels. Older presets lacking Resize fields disable it. AV1 grain replacement without re-encoding and standalone grain baking do not support this transformation; use the main encoding workflow.

HDR Preserve does not additionally enable Tonemap; HDR→SDR uses existing processing routes. CPU encoding can still use GPU resizing. Windows builds, typical resizing cases, HEVC PQ/HLG label checks and user manual acceptance passed; conclusions apply only to tested combinations.

<a name="预览与可视化画幅"></a>
## Preview and Visual Framing

Four-way grain preview defaults to "1:1 Center". The preview window offers a timeline: click/drag to select the starting position and release to generate all four variants, or enter HH:MM:SS and click Generate. Displayed samples still use keyframe-based starting positions, so the actual start may be earlier.

When enabled, the LUT Workshop button is highlighted: C indicates color correction, L classic film. Right-click to clear one or both.

"Preprocessing → Crop" directly adjusts mode, ratio and four edges. "Visual Crop" opens a standalone window. Release after dragging the timeline, or enter a time and press Enter to select a frame. Use eight handles to resize or drag within the box to move it. Individual edge pixel counts can be entered. The preview displays the valid area and output size. HDR conversion applies only to the preview display.

AV1, HEVC, x264, H.264 NVENC and the visual window share the framing geometry core. Automatic framing retains the original even-height and origin rounding; manual cropping preserves exact pixel settings. Automatic bitrate and the ASS subtitle canvas use cropped output dimensions. Adding black bars retains original output dimensions, and AV1 no-reencode mode does not perform pixel cropping.

Advanced settings has seven tabs: AV1, HEVC, H264, Interpolation, HDR, Audio and Other. Crop parameters are set in the visual window; the color grading window size is still switched by right-clicking its button.

## Cinematic Style

AV1 / HEVC / H.264 share framing. "Cinematic Style" on the main interface applies the original approximately **2.39:1** black-bar effect, and its shortcut opens the visual window accordingly. Applying a custom preprocessing crop switches to custom framing. The visual crop window offers original framing or **2.39:1 widescreen, 1.43:1 full-frame IMAX, 1.90:1 IMAX, 16:9 modern HD, 16:10 design workstation, 20:9 smartphone, 4:3 classic screen, 1:1 Polaroid**, and manual adjustment of all four edges.

- **Add black bars**: keep original resolution and black out everything outside the selected region.
- **Crop**: output only the selected valid area. For 1920×1080 with 100 pixels each top and bottom and 80 each left and right, output is 1760×880; black bars using the same settings still output 1920×1080.

Optionally lock drag aspect ratio, synchronize left/right or top/bottom edges. Dragging within the box moves only its position, unlocking the corresponding opposite edges along the direction of movement. Crop output width and height automatically align to even values. No-reencode mode does not perform pixel cropping.

Enable "Crop after Resize" to frame the full picture after resizing; edge pixel counts refer to the resized canvas. Both coordinate sets are saved separately; when Resize is disabled, original-image coordinates are used. Click Apply to save; Cancel does not save. Recheck boundaries when switching to different-sized footage; edge values must leave at least 2×2 pixels in the source.

Black bars are added after grain compositing. Use black bars if subtitles should sit in the bar area, or crop to remove unused pixels.

---

The task-completion log displays total elapsed time, including preparation, I/O, processing, validation and cleanup; each queued item is timed separately, excluding queue waiting.

<a name="胶片边框film-border"></a>
## Film Border

"Add Border" offers overlay or expanded-canvas modes. Expand Canvas adds film base around the processed picture, supports crop/Resize, and applies to accepted progressive HEVC NVENC, H.264 NVENC, AV1 NVENC, x264 and x265 paths. Compatibility of Expand Canvas with standalone cinematic framing, Resize/Crop and interpolation depends on the actual processing combination. Accepted HEVC NVENC automatic Bob, SVP/NVEncC AI, and Resize/Crop paths can use animated Expand Canvas.

S4 Vulkan/libplacebo→CUDA GPU borders support these progressive scanned Grain Plate combinations:

- **HDR PQ/HLG (BT.2020 TV Limited)**: HEVC NVENC supports LUTs, color correction or both. Grading preserves the original high-bit-depth order; grain and static or animated borders are composited on GPU.
- **SDR BT.709 TV Limited**: HEVC/H.264 NVENC supports LUTs, color correction, Resize, crop before resize, resize before crop, and standalone crops with even origins. Borders are positioned relative to the final canvas. H.264 converts to NV12 within CUDA.

**v5.5.5 subtitle burn-in**: Eligible regular progressive SDR BT.709 TV HEVC/H.264 NVENC supports subtitle burn-in before Classic Overlay or Expand Canvas (no grain or scanned Grain Plate); crop/framing precedes subtitles. With Grain Plate, the subtitle stage uses one CPU frame round trip but borders are still composited by Vulkan/libplacebo → CUDA. This is not claimed to be end-to-end Zero-Copy. HDR, PC/BT.601, interpolation, interlaced and special LUT combinations retain existing eligibility limits.

**AV1 NVENC**: Accepted progressive SDR/PQ/HLG paths for Overlay and Expand Canvas, including metadata grain, Digital Grain, FGSIM, HDR Preserve/HDR→SDR, MKV and MP4. Metadata grain applies to the entire decoded image, including the border; pixel grain is applied before borders. When S4 eligibility is met, P010 passes through Vulkan/libplacebo → CUDA → AV1 NVENC GPU compositing without downloading whole frames to CPU. Other accepted combinations use the production CPU compositor. PC HDR, BT.601, interlaced/temporal, AV1 Copy/SVT retain their original restrictions.

The accepted HEVC NVENC BT.709 TV and BT.601 PC/TV GPU Normalized LUT + scanned grain or Digital Grain + subtitle burn-in combinations burn in subtitles after grain, then proceed to Vulkan animated Expand Canvas; other combinations depend on actual graph and capabilities.


**v5.0.84**: SDR BT.709 TV Limited HEVC/H.264 NVENC prioritizes Vulkan/libplacebo→CUDA GPU compositing when combining scanned Grain Plate and film borders, avoiding repeated whole-frame downloads for CPU border overlays. On RTX 4080 at 1080p, the tested combination recovered from about 15 fps to about 142 fps. The HDR HEVC PQ/HLG S4 GPU path remains. Stage text above the task log marks only actually executed high-cost CPU combinations in orange (e.g. GPU grain + CPU border, HDR software tone mapping, CPU Bilateral or SVP HDR CPU10), not standalone SDR borders or ordinary CPU encoding.


"Add Border" in the encoding area opens a standalone GPU preview window to select **Dark 35mm** or **FGS Classic Black** and configure static/animated film effects. Animation permits amplitude, speed and random frequency adjustment; defaults are 1.0. Classic Black supports changing the upper-left edge imprint and bottom number. Built-in styles cannot be deleted.

Custom film borders support importing a single **1920×1080, 8-bit RGBA PNG**. The video window can use a translucent overlay that meets the specification; pixel-by-pixel validation precedes import. See [FILM_BORDER_ASSET_SPEC.md](film-border/FILM_BORDER_ASSET_SPEC.md) for dimensions, transparency, file requirements and rejection reasons. Custom styles can be deleted. FGS provides motion independently and does not require two assets. Output suffix uses the border name plus `_S`/`_D` without an additional ID; duplicate names are rejected in the naming dialog. Video framing supports dragging, resizing and precise X/Y positioning inside the window; see [FILM_BORDER_FRAMING_SPEC.md](film-border/FILM_BORDER_FRAMING_SPEC.md).

**v5.0.82**: Primary FFmpeg officially takes over `fruc_vulkan` filter capability checking and AV1/HEVC/H.264/CPU execution. Special FFmpeg remains independent for SVT-AV1-HDR and experimental features. With the [FGS FFmpeg Windows x64 static builds](https://github.com/rampageX/FFmpeg/releases), Stable `9.1.git-FGS-*` was accepted on RTX 4080 for PQ/HLG borders, SVP/NVEncC AI interpolation combinations, and AV1/SVT paths. New FFmpeg S4 GPU borders use `disable_host_image_copy=1` only when detected as supported; older builds retain their original parameters. SVT parameter grain accepts `grav1synth ≥ 0.2.2` (including the v0.2.3 Full Range fix). The separate special SVT-HDR cannot currently combine with primary FFmpeg FRUC within one CPU encoding graph. FFmpeg and grav1synth remain external programs configured by the user.

**v5.0.81**: HEVC NVENC can combine OpenSVPFlow (GPU16/CPU10) or NVEncC AI FrameGen with film borders. Supports verified SDR BT.709 TV Limited, HDR PQ/HLG BT.2020 TV Limited, static/animated borders, preinstalled and custom styles; after interpolation, Vulkan/libplacebo composites and sends frames to CUDA/NVENC. HDR NVEncC AI requires an NVEncC build including upstream #811. PC Full Range was not yet enabled in this historical release; see current path documentation and [historical TODO](https://github.com/rampageX/FilmGrain/blob/ff7a2fbe3a06621e6cf1ab6d09f7907959649ece/docs/todo/FGS_FGB02_Full_Range_TODO.md) for subsequent acceptance scope. Ineligible formats or GPU pipelines display the reason in Chinese; runtime failures also warn without automatically switching to CPU borders. AV1 borders, FRUC Vulkan + borders, and HDR→SDR borders were not enabled at that time.

Currently accepted HEVC NVENC border paths extend to PC/TV BT.709, explicit BT.601, HDR Preserve and HDR→SDR, supporting selected CPU/GPU LUT, Color Grade, Grain Plate, Digital Grain and subtitle combinations. Animated Expand Canvas creates film base outside the processed picture, retaining the central picture and source timeline through precise region copies; subtitles, interpolation, grain, color and geometry must follow actual processing order. Advanced GPU preview supports and has passed acceptance for combined HDR→SDR Resize/Crop and animated Expand Canvas previews. Accepted GPU Normalized LUT followed by subtitle burn-in and Expand Canvas includes representative HDR→SDR, BT.709 TV and BT.601 PC/TV combinations. SDR BT.709 TV Classic Overlay supports CPU LUT plus color correction. Automatic Bob or OpenSVPFlow can combine with scanned Grain Plate and animated Expand Canvas, and regular SDR HEVC S4 supports uploading software frames following source hardware decoding. AV1 Grain Plate PC Range, HDR→SDR and temporal mixed-border combinations follow the production eligibility above; other unaccepted combinations retain actual capability constraints. Detailed acceptance boundaries are in [current TODO](todo/README.md) and CHANGELOG.

See [FILM_BORDER_INTEGRATION.md](film-border/FILM_BORDER_INTEGRATION.md) for development/integration tracking.

Stable includes **15 film borders** as of v5.0.80 (9 with left/right sprockets, 6 with top/bottom sprockets), located in `Utils/_FilmBorders/User`. Their PNG, RAW, names and window data undergo SHA256 integrity checks in Windows builds. HLG borders use two-stage libplacebo all-GPU compositing; PQ retains the original GPU path, without an additional NVEncC dependency.

In Git source, the Dark original RAW is losslessly archived as `.raw.gz` and restored to byte-identical `.raw` before the Windows build. Runtime ZIP already includes PNG and expanded RAW; no user archive processing is needed.

## HDR Preserve / HDR→SDR

On RTX 4080, eligible progressive 10-bit BT.2020 Limited PQ/HLG, original frame rate, software decoding and HEVC Main10 Vulkan Hable/Spline/BT.2390 HDR→SDR paths support GPU direct transfer at both ends. No Plate, same-size Plate and ordinary scanned Plate requiring bilinear GPU resizing are eligible; both Vulkan device flags are retained. The grain selection area shows actual dimensions and path hints. Borders, LUTs, other filters or incompatible combinations on the above G06 path retain the original routes; Hable retains existing GPU checks and CPU fallback.

HEVC NVENC + FRUC Vulkan + ordinary scanned Grain Plate supports HDR Preserve FRUC → Plate → CUDA two-stage GPU direct transfer and SDR/HDR→SDR Plate → CUDA tail direct transfer. Original SDR NV12→P010 conversion, HDR→SDR tone mapping and timeline remain unchanged. Supports same-size Plate and GPU bilinear resizing; missing source color/field-order labels, PC/TV, and 8/10-bit do not introduce additional restrictions. Incompatible actual graphs or hardware retain original processing routes and log the reason.

Click the shortcut beside HDR input information to open the HDR→SDR window. HDR input processing in the shortcut window shares configuration with main advanced settings; adjust policy and tone mapping and click OK to apply to the main workflow, or Cancel without saving. Start Encoding or Start Queue uses the window's current parameters for an independent conversion. Hable, Spline and BT.2390 offer "CPU Hable Reference", comparing the default CPU result on the left with the current result on the right. With NVEncC configured, "NVEncC Hable Reference" compares its defaults against the same frame on the right. Standalone conversion outputs 10-bit BT.709 SDR and supports HEVC/AV1 NVENC, MKV/MP4 and VBR/CQ. For queue clips, inputs shorter than the requested duration are processed in full; inputs whose start is out of range are clipped from the beginning.

FGS identifies HDR10/PQ or HLG from FFprobe. HEVC Main10 and AV1 Main10 HDR Preserve paths aim to preserve existing HDR signals rather than fabricate mastering metadata that did not exist in the source.

Progressive HEVC HDR→SDR tasks with grain and interpolation disabled perform HDR conversion, grading, LUTs, framing and subtitles within the same encoding process, reducing intermediate video I/O. Hable prioritizes Vulkan/libplacebo and falls back to the original CPU algorithm if capability is insufficient; Spline and BT.2390 require Vulkan. Other manually selected algorithms retain their values. Grain, interpolation, interlaced and HDR Preserve combinations retain their respective paths.

Currently preserved and verified items include:

- Actual 10-bit video path;
- BT.2020 Color Primaries;
- PQ / SMPTE ST 2084, or HLG / ARIB STD-B67;
- BT.2020 non-constant matrix;
- Limited / Full Range (according to source signaling);

Complete preservation of static metadata such as mastering luminance, Mastering Display, MaxCLL / MaxFALL has not been verified across all encoding/interpolation paths. The color tags above alone do not establish that these fields were passed through.

HEVC NVENC explicitly uses `p010le` to avoid merely displaying Main 10 Profile while actually encoding 8-bit video. AV1 Main10 retains its 10-bit NVENC route.

After main output completes, 10-bit pixel format and HDR Primaries / Transfer / Matrix / Range are checked again. Mismatched HDR signaling prevents the result from being treated as normally completed output.

FGS follows this principle:

> **Preserve HDR information present in the source; do not fabricate HDR mastering metadata absent from the source.**

Thus online HDR files containing only BT.2020 + PQ + 10-bit and no Mastering Display / MaxCLL / MaxFALL do not acquire fictitious values.

Progressive AV1/HEVC HDR Preserve supports FRUC Vulkan with P010 10-bit interpolation input/output; AV1 lossless interpolation intermediates use FFV1 10-bit. On first use, FGS validates high-bit-depth processing by current FRUC FFmpeg and the device. Failure stops explicitly without automatic downgrade to 8-bit. PQ/BT.2020 and HLG can retain original signaling. Restrictions on interlaced FRUC and H.264/x264 HDR Preserve still apply. This path does not imply full preservation of Dolby Vision RPU, HDR10+ dynamic metadata, or all static metadata.

<a name="hdr-处理策略"></a>
### HDR Processing Policy

Advanced Settings → HDR provides:

```text
Auto: convert only incompatible paths to SDR
Preserve HDR
Force conversion to SDR
```

In Auto mode, compatible HDR/HLG deinterlacing and progressive high-bit-depth OpenSVPFlow do not perform tone mapping; incompatible x264/H.264, CPU FGSIM or SDR-only interpolation routes first convert to BT.709 SDR. With explicit Preserve HDR, incompatible combinations stop and show the reason without converting to SDR automatically. HLG + OpenSVPFlow GPU16/CPU10 has user hardware test records; other formats follow existing eligibility checks.

The HDR shortcut settings or Advanced → HDR can save brightness, saturation and other adjustments separately for each tone-mapping algorithm. Each slider can be reset individually; brightness defaults to 0, saturation to 1. Sliders apply only to HDR→SDR.

Tone Mapping defaults to **Hable**, with these other options:

```text
Mobius
Reinhard
Gamma
Linear
Clip
Vulkan Spline
Vulkan BT.2390
```

Spline supports curve contrast and BT.2390 supports highlight knee offset; both support Vulkan contrast recovery, brightness and saturation. If current FFmpeg does not support a separate Spline slope, that slider is disabled.

HDR→SDR creates a lossless 10-bit HEVC Main10 working file with a random suffix, cleaned after completion or failure. It is only an internal intermediate and does not change final output naming.

Dolby Vision RPU or HDR10+ dynamic metadata is not processed currently; test special HDR, unusual mastering metadata, and Dolby Vision footage using short clips first.

---

<a name="lut--cc-与保持-hdr"></a>
### LUT / CC and HDR Preserve

With AUTO or Preserve HDR, AV1 NVENC, HEVC NVENC, SVT-AV1 and x265 can apply color correction, external HDR LUTs, or both to HDR sources while retaining HDR output. The five classic film LUT sets can likewise be applied to HDR-encoded signals while preserving PQ/HLG. Selecting Convert to SDR always uses SDR processing.

HDR grading computes contrast, brightness, saturation, Gamma and black-and-white in 16-bit YUV; neutral parameters pass directly through. It adjusts PQ/HLG encoded signals, not nit-based exposure, and does not tone map first. SDR retains the original eq/hue algorithm. HDR LUTs enter 16-bit RGB via explicit matrix/range conversion and return to the original HDR color domain. The LUT's creative domain is not automatically recognized or converted: select a LUT whose input and output match the source HDR. Ordinary BT.709 or HDR→SDR LUTs may alter colors and brightness; the program will not automatically reinterpret output as SDR.

Four-way grain generation uniformly displays the current variant (1/4 to 4/4) and its intensity; intensity is not total progress. Image-preview scaling dimensions align to even numbers to avoid HDR chroma-sampling conflicts. Grain-table preview ignores empty events without time coverage and retains required model inheritance. For HDR Preserve, the color grading window and four-way LUT comparison apply the same HDR grading/LUT algorithms before converting to SDR for display; image preview is not calibrated HDR luminance. The four-way comparison compares LUT only, excluding CC. After applying a four-way LUT or confirming color grading, the main LUT thumbnail uses the returned video frame as reference and displays only the LUT effect; graded or LUT-applied imagery is not reused as original input and processed again. The gallery reference remains independent; main-window thumbnails remain SDR illustrations. Final video does not receive display-only SDR conversion or additional whole-video intermediates or encoding stages. Four-way LUT comparison caches only one high-bit-depth base frame. Source MDCV/CLLI follows existing preservation rules without fabrication or remeasurement; graded picture peak may no longer equal source static information.

<a name="svt--x265-默认保留-hdr"></a>
### SVT / x265 Preserve HDR by Default

SVT/x265 AUTO preserves source HDR by default. Hardware decoding, source codec/bit depth/sampling, frame rate, scaling, framing, subtitles and missing static metadata no longer cause refusal to preserve HDR. Final video uses the current CPU encoder's 10-bit 4:2:0 encoding and known source color tags; this does not mean sampling or bit depth are bit-for-bit unchanged. Unified and independent GUI queues use the same policy.

Explicit conversion to SDR still converts. AUTO converts if CPU FGSIM or an incompatible interpolation route is used. Progressive 10-bit BT.2020/PQ OpenSVPFlow can preserve HDR10; HLG on the same path has user GPU16/CPU10 test records. Explicit Preserve HDR still supports high-bit-depth grading/LUTs; incompatible output encoding/interpolation stops with an error, never switching automatically to SDR. FRUC retains P010 precision checks and stops on failure; unsupported hardware is not presented as a success.

For HEVC PQ/BT.2020 input, FGS attempts to read existing MDCV/CLLI before encoding, passing them to SVT via mastering-display/content-light or to x265 in original integer units via master-display/max-cll. Values absent in the source are never fabricated, and failed extraction does not block HDR preservation. Final validation checks explicit conflicts in known color tags; incomplete static information no longer fails validation. Extraction of static data from all input formats is not promised, nor preservation of Dolby Vision/HDR10+ dynamic information.

<a name="nvenc-av1-静态-hdr-信息保留"></a>
### NVENC AV1 Static HDR Metadata Preservation

When HEVC HDR10 input is preserved as HDR output, FGS initially reads source mastering-display (mastering display gamut/luminance) and CLLI (MaxCLL/MaxFALL), injects them into final AV1 after existing encoding and grain processing, and verifies actual metadata OBU values. Hardware decoding, black-bar masking, Resize, interpolation, preset grain and its strength no longer bypass this step; GUI single jobs and queues share the execution core.

Reading and writing are independent of image processing and frame-rate selection, so users need not disable everyday features to preserve the metadata. HEVC input bit depth/sampling no longer restricts metadata extraction; video is still converted according to the selected AV1 Main10 path. Missing fields are not fabricated: if only mastering-display or CLLI exists, each is retained independently; when both are absent, the log explains and encoding proceeds normally. The operation preserves source declarations rather than remeasuring MaxCLL/MaxFALL after filters or grain.

Final muxing reuses the existing IVF and two-process pipe without new whole-video intermediates or video encoding; IVF at input/grain stages need not contain these static OBUs, as the final output is checked. Logs identify fields found in the source; writing or actual-value verification failures are reported as errors. HDR→SDR does not copy these source HDR fields.

Frame-rate processing retains original rules. This change decoupled static metadata retention from frame-rate eligibility without extending frame-rate fixes. Existing regular SOURCE/KEEP branch and MP4 final packet duration handling remain; NVENC HDR ISO other than 100% still uses the original CFR behavior.

<a name="hdr-转-sdr-能力检查"></a>
## HDR-to-SDR Capability Checks

As of v5.0.93, the HDR→SDR Vulkan Hable filter is probed separately. If a standalone HDR→SDR intermediate is required, HEVC NVENC Main10 lossless encoding capability is checked separately.

<a name="hdr-转-sdrgpu-默认与兼容回退"></a>
## HDR-to-SDR: GPU Default and Compatibility Fallback

Default Hable conversion actually checks Vulkan/libplacebo capabilities before shared preprocessing. It uses GPU when supported and automatically retains the CPU route with an explanatory task log when unsupported. Spline and BT.2390 are Vulkan-only, with explicit errors on failure; other tone-mapping algorithms retain their existing implementations. HDR Preserve is unaffected. Source release preparation packages require Windows compilation first.

<a name="sdr--truehdr"></a>

<a name="视频增强"></a>
## Video Enhancement

Select a single-video-stream, even-dimension SDR video, then open **Video Enhancement** beside input information. This module is independent of the main encoding workflow and uses NVEncC Windows x64, an NVIDIA GPU and compatible drivers supporting the selected feature. Hardware filter initialization failures are reported without silent fallback. Existing HDR Preserve and HDR→SDR continue to use original paths.

- Resolution: native or applicable 720p, 1080p, 1440p, 2160p, preserving aspect ratio and even dimensions. Auto uses Streaming Ultra (23) at native resolution and RTX VSR (4) for upscaling. Upscaling with AI disabled uses Lanczos3. Other VSR modes are available according to output dimensions; Denoise and Deblur can be selected at native resolution. VSR strength is adjustable.
- Deblock selection: Off (default), Standard (legacy NVEncC), Grid Deblock or Neural Deblock. Grid and Neural use an independent D3D11 worker, five strength levels (default 3), and lossless raw-frame streaming before VSR, TrueHDR and sharpening. GPU errors stop the operation rather than switching algorithms. Only SDR input is supported by Video Enhancement.
- Optional CAS sharpening and libplacebo Deband. Deband uses grain_y=0, grain_c=0 with no additional grain synthesis. Filters are not stacked by default; compare them based on the footage.
- TrueHDR can be enabled independently, retaining contrast, saturation, mid-tone and peak luminance settings. It runs at the end of picture processing and outputs BT.2020/PQ 10-bit. HDR10 MaxCLL 1000 cd/m² and MaxFALL 300 cd/m² are fixed presets rather than measured values; Mastering Display peak changes with peak luminance.
- HEVC / AV1 NVENC 10-bit, MKV / MP4, CQ / VBR, automatic bitrate and advanced encoding options. Audio follows FGS audio configuration; codec, color, dimensions and number of audio tracks are validated before output.

Interlaced SDR first undergoes NVEncC CUDA YADIF Bob 2×, e.g. 29.97i → 59.94p. Supported progressive 8/10-bit 4:2:0 SDR can enable independent AI interpolation 2×; interpolation comes first (10-bit input is converted to 8-bit first) and a NUT pipe feeds the selected enhancement filters and final encoding, with no intermediate video file. It does not stack with interlaced Bob. The queue uses unified configuration and skips unsuitable HDR footage; AI interpolation applies only to eligible progressive input.

Same-frame preview supports side-by-side, swipe comparison, synchronized zoom, 1:1 and reusing decoded source frames. Native enhancement Y4M can retain 16-bit 4:4:4; TrueHDR preview uses PQ→SDR display conversion. Missing or unspecified SDR matrix metadata defaults to BT.709, including SD dimensions; explicit BT.601 tags are retained. Still frames do not generate interpolation, so use "Encode 10s Preview" to observe motion. Preview encoding start and duration can be specified; footage shorter than requested clip duration is automatically processed in full. The window saves independent settings.

Runtime monitoring uses the final encoder's progress, fps and ETA. Video bitrate charts and size are estimated from NVEncC cumulative video bitrate and output-frame count, excluding audio and never treating uncompressed AI pipe bitrate as output bitrate.

CLI: `FilmGrain_Studio.exe --video-enhance "<input video>" [options.json]` defaults to Auto enhancement and preserves SDR. Compatible with old `--truehdr` entry point and `Utils/TrueHDR.settings.json`; old JSON without new fields still uses HDR-only. Scripts can wait for exit and capture stdout to read the complete encoding log. See [v5.6.0 changelog](../CHANGELOG.md) for hardware test evidence.

<a name="自动反交错与-field-rate"></a>
## Automatic Deinterlacing and Field-rate

The GUI enables automatic deinterlacing by default and determines whether source footage is interlaced using FFprobe `field_order`. Explicit MP4/MOV `fiel` declarations supplement missing FFprobe reports; GUI, native tasks and automated tests share probing and decision logic.

| Mode | Positioning | Field-rate |
|---|---|---|
| BWDIF Vulkan | Optional | `send_field` |
| BWDIF CUDA | Default | `send_field` |
| W3FDIF Complex | High-quality comparison | `mode=field` |
| Off | No deinterlacing | — |

When `field_order` is `tt`, `bb`, `tb` or `bt`, automatic deinterlacing is enabled and outputs one frame per field:

```text
29.97i → 59.94p
25i    → 50p
```

Field-rate output takes precedence over ordinary cinematic frame-rate selection. Progressive/unknown sources retain normal progressive frame-rate logic.

**QTGMC (Rust) (v5.10.0):** Select QTGMC (Rust) in the deinterlacing list; its adjacent ellipsis opens speed (Slower/Faster), multiplier (2x field-rate/1x source-rate), and field order (Auto/TFF/BFF). Defaults: Slower, 2x, Auto; explicit QTGMC selection also accepts unmarked SDR input. Auto uses probed field order, otherwise assumes TFF and logs it. The pinned standalone v0.6.2 CLI ships at `_QTGMC/qtgmc.exe`; its license and companion-source link are in that directory. The encoded preview and ordinary encoding share a binary Y4M pipeline before other picture processing; the original source supplies audio and subtitles. Windows automated production-route and maintainer RTX 4080/i5-13600K DVD acceptance: 0A2BEBB3 / CI 53329071766. Interactive still-frame previews retain their existing display-only filter. HDR and VFR preservation are not covered by this first candidate.


As of v5.0.87, **BWDIF Vulkan + scanned Grain Plate** on eligible routes requiring no HDR→SDR pre-conversion and no interpolation uses the same Vulkan filter graph for 2× field-rate deinterlacing and scanned grain mixing, without writing deinterlacing results to a whole-video FFV1 temporary file. Original field order, PTS, audio/video starting points and HDR Preserve signaling are unchanged. FGSIM, interpolated Plate, HDR→SDR and interlaced protection in HDR Preserve + border still use their existing routes.

<a name="自动电影帧率"></a>
## Automatic Cinematic Frame Rate

For progressive sources, Auto first converts the average frame-rate fraction returned by FFprobe to a numeric value, then identifies VFR and mathematically equivalent nonstandard fractions, e.g. `60/2` or `19001/317`.

| Source frame-rate family | Output |
|---|---|
| Around 23.976 / 29.97 / 47.952 / 59.94 / 119.88 | 23.976 CFR |
| Around 24 / 25 / 30 / 48 / 50 / 60 / 100 / 120 | 24.000 CFR |
| Unusual frame rates that cannot reliably be classified | Preserve source |

Interlaced sources with automatic deinterlacing directly use Field-rate ×2 rather than ordinary cinematic frame-rate conversion.

Checking A/V synchronization is still recommended for unusual VFR footage.

---

GPU preview window sliders are ordered by video frame, grain intensity and LUT intensity; enter time, choose a random frame or click the timeline to locate frames. With timeline focus, use left/right arrow keys to fine-tune one frame at a time. Closing the FGS main window also closes GPU preview windows.

HDR-capable interpolation choices precede NVEncC FRUC in the main interface. Settings shortcuts use an ellipsis; buttons supporting right-click actions show the corresponding tooltip on hover.

<a name="插帧opensvpflow-与-fruc-vulkan"></a>
## Frame Interpolation: OpenSVPFlow and FRUC Vulkan

The shortcut beside the interpolation dropdown opens advanced settings for only the selected interpolation method. Both OpenSVP options share parameters; FRUC Vulkan and NVEncC AI have separate settings. NVEncC FRUC has no separate advanced parameters. The HDR shortcut displays HDR policy and Tone Mapping independently. Confirm, Cancel and Restore Defaults in shortcut windows affect only that feature; the complete advanced settings entry remains.

The interpolation tab in Advanced Settings is grouped into left and right columns: OpenSVPFlow parameters on the left, FRUC Vulkan and NVEncC AI on the right, separated by dividers. Hover over controls or headings for parameter explanations and eligibility limitations.

Target frame rate defaults to 60 and supports valid absolute rates (e.g. `59.94`, `60000/1001`) and multipliers (e.g. `2x`, `2.5x`, `3x`); actual operation must meet selected engine and input capability conditions. When interpolation actually runs, its target takes over output frame rate without stacking ordinary cinematic frame-rate conversion.

### OpenSVPFlow

Install the optional environment in .NET first-run setup; the private Python / VapourSynth environment is in `_OpenSVPFlow`. Enabled only after CPU and GPU/OpenCL self-tests pass, without hardcoding GPU models.

Advanced → Interpolation offers SmoothFps Algo, Analyse Profile and Artifact Mask Area. Current recommended baseline: Algo 13, pel=1 / gpu=1 / full=true, EncodeGUI-inspired Analyse and cover=80 / area=100 / area_sharp=1.2. Smooth uses scene.mode=0 and Balanced uses scene.mode=3.

Ordinary OpenSVPFlow SDR remains YUV420P8. Progressive HDR requiring SDR conversion first runs shared Tone Mapping. For AUTO or explicit Preserve of progressive 10-bit 4:2:0 BT.2020/PQ HDR10, choose GPU16 (8-bit optical-flow analysis + 16-bit GPU rendering) or CPU10 (8-bit analysis + 10-bit CPU rendering), producing YUV420P10. HLG uses the same high-bit-depth path; users reported both GPU16/CPU10 passed after upgrading to the paired `nightly-20261106-badc0de392ac`, but other specifications remain untested. AV1 FFV1 interpolation intermediates use 10-bit. Interlaced HDR/HLG/SDR bypass the selected interpolation engine and use tested deinterlacing and 2x field rate; incompatible encoding/interpolation formats convert to SDR. User hardware tests completed HDR10 GPU16 59.94 fps and CPU10 mutually exclusive parameters on T600; HLG metadata and untested hardware combinations still require checking actual outputs individually.

Covered HEVC/x264/H.264 NVENC routes use a VSPipe Y4M → FFmpeg pipe; AV1 uses shared lossless FFV1 preprocessing. Not all routes can be described as having no intermediate video. Progressive SDR x264 TS/M2TS/MTS directly reads the original media, preparing the common start point and video-relative delay for each pass, without manual remux beforehand.

Advanced → Interpolation provides native "Update OpenSVPFlow Plugins": in-place upgrade of private VapourSynth R82 / BestSource 21.0, then download/ZIP verification, staged CPU/GPU/HDR10 self-tests, backup, replacement and installation-location recheck. If plugin replacement fails or is cancelled, FGS attempts to restore previous DLLs and version records (pip environment upgrades are not rolled back). On success restart FGS and redetect hardware; close other processes using plugins before updating. Bundled plugins are the test baseline; private environment, cache and plugin backups are local runtime state. See [_OpenSVPFlow/UPGRADE_GUIDE.md](../_OpenSVPFlow/UPGRADE_GUIDE.md) for full operations, version checks and fallback.

<a name="高级参数"></a>
#### Advanced Parameters

Adjust in Advanced → Interpolation:

| Setting | Values | Effect |
|---|---|---|
| Speed | FGS / medium / fast / faster / fastest | Adjusts pel, automatic block size, overlap and refine; FGS retains existing cost settings |
| Tuning | FGS / weak (low-artifact priority) / film / smooth / animation | weak uses shorter coarse searches and enables cut blending in normal scene mode; animation uses type=2, distance=-6, no refine; film/smooth currently equivalent |
| Block Size | auto / 8 / 16 / 32 | auto follows Speed/Tuning; explicit choice overrides only block size |

Defaults `FGS / FGS / auto` retain existing Super, Analyse and SmoothFps parameters; older INI missing new keys uses these defaults. Algo, Mask Area, main-interface scene mode and target frame rate remain independent. BASE supports only the new default settings; selecting other presets explicitly switches the UI to Analyse Profile ENCODEGUI and disables it. An invalid manually configured combination stops preparation and reports the actual reason.

This maps frontend presets, rather than passing `speed` / `tuning` API fields directly to plugins. Mapping references actual scripts of [OpenSVPFlow](https://github.com/Z1xus/open-svpflow) and [smoothie web](https://smoothie.z1x.us/) as of 2026-10-12; retains FGS `full:true`, rational frame rate, cubic/linear, Algo, Mask and scene mode. FGS Speed with new Tuning retains pel=1 and automatic 16 blocks (except animation), so identical output to the website is not claimed. Ordinary SDR retains original GPU path; HDR10 Preserve permits GPU16/CPU10 high-bit-depth rendering.

<a name="实验性高速分析"></a>
#### Experimental Fast Analysis

Advanced → Interpolation provides two independent switches at lower left:

| Switch | Default | Actual parameters and conditions |
|---|---|---|
| Experimental Fast Analysis | Off | Passes `gpu:1,exact:false` to Analyse when enabled, allowing more GPU fast-analysis paths; when off retains original exact-analysis parameters |
| Lean Super | Off | Available only with Fast Analysis on; adds `lean:true` to Super and retains existing speed-level `pel=1/2,gpu=1,full:true` |

Fast Analysis may change motion vectors and increase VRAM; no fixed speed or quality gain is promised. Compare the same clip with defaults, Fast alone, then Fast + Lean. Lean Super may reduce CPU/memory work but does not guarantee lower whole-pipeline VRAM. Turning off Fast also disables Lean; restoring defaults turns both off.

When HDR10 rendering uses CPU10, both full and shortcut advanced settings automatically clear and disable these switches; switch back to GPU16 to manually enable them again. Saved CPU10 settings force `SVP_EXACT=true`, `SVP_LEAN=false`; older presets/queue snapshots follow the same constraints at the shared production entry. CPU10 SmoothFps uses `cubic:0`; GPU16/SDR unchanged.

New keys default to `SVP_EXACT=true` and `SVP_LEAN=false` in old configurations, and participate in full presets, per-file configuration and task snapshots. Simple presets follow the rule of retaining destination advanced values for omitted parameters. By default no new DLL parameters are sent, and original Super / Analyse / SmoothFps parameter strings are unchanged. Logs include `exact`, `lean` and all three actual parameter strings to confirm activation.

Both OpenSVPFlow DLLs must be from the same build supporting `exact` / `lean`. Experimental mode probes for the Lean Super capability marker to prevent old plugins silently ignoring parameters. If capability is insufficient, it prompts for paired plugin upgrade or disabling Fast Analysis, without locking to a version. This verifies the svpflow1 feature generation; svpflow2 must still be paired and actual rendering verified. Experimental options affect only the actual OpenSVPFlow route, not existing FRUC, HDR direct transfer, interlaced bypass or AV1 stream-copy selection.

Parameter reference: [OpenSVPFlow upstream README](https://github.com/Z1xus/open-svpflow#on-top-of-svpflow). This integration does not indicate a confirmed speedup on RTX 4080 / T600; GPU performance, VRAM and visual quality require hardware comparisons.

<a name="重复帧still-与-peel"></a>
#### Duplicate Frames, Still and Peel

Advanced → Interpolation preserves Algo, Analyse, Speed/Tuning/Block Size and FRUC parameters on the left, with these SVP options on the right. Restore Defaults affects the whole page; confirm to save.

| Option | Default and recommendation | Purpose |
|---|---|---|
| Duplicate frame threshold dedup | 0=off; recommended enabled value 0.5, range 0–10 | Identifies isolated duplicate frames from sampled luminance differences and spreads subsequent motion over two frame durations |
| Protect static text / logos (Still) | Off; limit 4.5, edge 5, tolerance 30 | GPU static mask reduces trailing artifacts around fixed text and logos |
| Peel HUD and re-composite (Peel) | Off; limit 6 | GPU HUD extraction and re-compositing |

All new options default off, preserving existing interpolation parameters. dedup does not reconstruct per-frame timestamps or fix VFR/A/V synchronization and cannot handle arbitrary runs of duplicate frames. Ordinary SDR remains YUV420P8/SmoothFps; progressive HDR10 and eligible HLG permit CPU10/GPU16 high-bit-depth paths; other HDR, interlaced bypass and FRUC follow actual capabilities. New installs of FGS private VapourSynth use R82 / BestSource 21.0. Full advanced settings and OpenSVPFlow shortcut can check for updates, show local/remote versions and update after confirmation. "Rebuild Runtime Environment" recreates the virtual environment and private configuration using FGS independent Python, restoring the previous backup on failure.

v5.0.96 includes the two `nightly-20261123-badc0debd33f` plugin DLLs with a verified HDR interpolation fix. See [_OpenSVPFlow/Plugins/BUNDLED_DLL_SHA256.txt](../_OpenSVPFlow/Plugins/BUNDLED_DLL_SHA256.txt) for actual SHA-256. The previous fixed DLL hash runtime gate was removed; future online updates must be paired and pass CPU/GPU/HDR self-tests. New builds are not guaranteed to behave like this tested pairing on all footage.

### FRUC Vulkan

FRUC Vulkan always uses the configured primary FFmpeg (which must actually provide `fruc_vulkan`), never switching to special FFmpeg. FFmpeg 9.1 Stable provides the filter; actual support depends on capability detection. Advanced → Interpolation offers perf (slow / medium / fast, default medium) and grid (auto / 1 / 2 / 4 / 8, default auto).

Ordinary hardware detection probes primary FFmpeg for the filter and Vulkan optical-flow runtime support. When unavailable the dropdown item is grayed; selecting it shows a concise reason and restores the previous choice. Full detection information remains in diagnostic logs. Status bar shows a red cross, with tooltip distinguishing FFmpeg filter/version limitations, device/driver/grid limitations and other failures. Detection must address current settings; e.g. grid 8 with support mask 0x7 must be rejected rather than permitted because other grids are available.

Covered progressive SDR routes for AV1, HEVC, x264 and H.264 NVENC use shared FRUC preprocessing. The timeline is normalized to a common audio/video starting point and video-relative delay is restored; AV1 muxing uses actual IVF probe results. No additional output -r/CFR fills delayed initial frames. Other containers, VFR, negative starting points or edited sources still need footage-specific validation; untested combinations cannot be assumed synchronized.


<a name="能力诊断"></a>
#### Capability Diagnostics

Shared preflight checks actual build fps/perf/grid options and performance constants, retaining small-sample runtime evidence and errors for device 0. Successful preflight does not imply actual input or encoding combination passes. Task logs retain FFmpeg version, requested parameters and reported device/grid; unreported information is not inferred. The interpolation selection and FRUC hardware status tooltip share a concise summary rather than showing entire diagnostic logs or paths; failures direct users to the task log. Defaults remain medium/auto; auto is resolved by FGS to the largest available grid, preserving timeline strategy.

FGS auto prioritizes speed: after detecting the current device support set, choose the largest available grid and pass the explicit value to FFmpeg. E.g. support for 1/2/4 selects 4; FFmpeg native auto's "finest grid" semantics are no longer used directly. Advanced UI displays the resolved AUTO value and hides known unsupported choices; unsupported values in older configuration are labeled and require reselection. Logs show supported set and actual choice. Coarser grids reduce vector and memory overhead; impact on image quality depends on footage, and finer grids can be selected manually. No unexposed upstream hint or sc_threshold is added, and Vulkan is not assumed to feed NVENC directly.

<a name="opensvpflow--hdr-总体预设"></a>
## OpenSVPFlow · HDR Overall Preset

Select OpenSVPFlow · HDR in the main interface, then choose Smooth or Balanced under Overall Preset in advanced or shortcut settings. Hover to see current SmoothFps scene parameters. HDR high-bit-depth OpenSVPFlow filenames distinguish rendering backend: `_SVP50C` means CPU10 and `_SVP50G` means GPU16; existing SDR `_SVP50` is unchanged. Bottom-right `SVP-GPU` uses the same `vspipe` GPU self-test command as online updates. Hover to view failure reasons, click to refresh; other hardware capabilities still follow cache policy.

## MVUtensils · HDR

MVUtensils is a CPU motion-processing engine under Interpolation, not Video Enhancement. The main interpolation checkbox enables the module; its advanced **Interpolate** switch can be disabled to retain source CFR (or schedule VFR to the nominal CFR) while using temporal Degrain, stabilization (FFT global estimate or motion vectors) and FlowBlur independently or together. FlowFPS permits rational target rates; FlowInter supports integer 1–8x with explicit phase synthesis. Motion analysis is shared by each graph stage; vectors are recalculated after pixel-changing stages. High-depth analysis can optionally use 8-bit samples while rendering at the original depth. The seven SDR diagnostic output modes replace normal video and retain source rate; the filename carries `_Diag_`. Mask output is limited-range SDR with neutral chroma; HDR diagnostic outputs are rejected.

The pinned native plugin uses private VapourSynth R82 / BestSource R21, independent of the OpenSVPFlow binaries. Current file transport is P8 or P10; P12 is processed natively and explicitly converted to P10 for the encoder. Exact decoded timestamps on the nominal CFR grid (within one container tick) retain the native fast path. Off-grid timestamps, including stream-copy preview boundaries and genuine VFR, are scheduled on the requested constant-rate output grid using the actual adjacent presentation timestamps and the native 1/256 synthesis phase (FlowInter uses the same native extra-mask synthesis kernel via the variable-phase FlowFPS graph). Restoration and diagnostics operate on original presentation-order frames at the nominal analysis rate; with interpolation disabled, VFR uses time-based frame selection at nominal CFR, not VFR output. The indexed BestSource duration determines output length; reordered/duplicate timestamps use presentation order (last frame wins equal PTS) and a nominal final-frame duration. Missing timestamps are inferred only from an otherwise proven CFR grid; an ambiguous clock or unestablished audio origin remains an error; existing interlaced bypass is retained. From v5.9.0, the accepted native plugin ships in Stable; use the MVUtensils setup entry if the private runtime is missing. The shortcut button opens the independent advanced settings; it does not change other interpolation presets. Windows CI qualified both editions, actual x264/x265/Tritium SDR/PQ/HLG outputs and timing/audio checks. RTX 4080 / 617.14 physical tests qualified HEVC/AV1 doubling, H.264 restore and 1080p25 SDR visual/UI acceptance. The 497-frame clip gave 994 frames at 50 fps or 497 frames with Interpolate disabled; copied audio packet hashes matched. The encoder-stage rates were 158.42 fps (FlowFPS) and 22.15 fps (Degrain radius 2 + vector stabilization + FlowBlur 30 + refinement), not general performance guarantees. Each pixel-changing filter requires additional motion analysis and CPU work; high CPU load is expected and NVENC accelerates encoding, not MVUtensils. No real-machine HDR NVIDIA claim. See `_MVUtensils/SOURCE_AND_LICENSES.txt` in Stable for the exact corresponding source and hashes.

## OccFGv3 · HDR

From v5.9.2, FGS replaces stored index 7 (OccFGv2) with the pinned MPCVR-Plus 3.9 OccFGv3 engine (commit `22e9ecfc`). Old presets and `--interpolation=occfgv2` remain compatible; the new startup option is `--interpolation=occfgv3`. Block motion search and a 15-layer network retain the accepted FGS bidirectional and grain-aware options, scene protection, Y4M bridge, and CFR/VFR timeline. Output filename uses `_OccFGv3<fps>`. Optional coarse NVIDIA Optical Flow uses the installed driver; upstream CoarseMean handles lack of that internal capability without switching interpolation engine. The RIFE hybrid is not integrated. RTX 4080 1080p SDR acceptance (A23EBF9F / Windows CI 52964373650) confirms better subjective quality than v2, successful NVOF and final exact timestamp validation. Complex thin-object occlusion under flashes still favors VFG. On the tested 60-second clip at 72000/1001 fps, OccFGv3 unidirectional completed in 20.386 s, versus VFG Medium 22.530 s; bidirectional took 21.307 s and degraded the tested occlusion shot. Unidirectional remains recommended and the default; the optional bidirectional setting remains available. WARP validated actual SDR/PQ/HLG/VFR shader dispatch, not physical HDR, 4K or T600 performance. Stable uses the exact accepted runtime and provides matching source and licenses. See `experiments/OccFGv3/README.md`.

## EchoFG · HDR

Since v5.2.15, EchoFG advanced/shortcut settings offer two additional independent options:

- **Motion Estimation: Unidirectional (default) / Bidirectional**. Bidirectional independently estimates reverse motion for each source-frame pair requiring synthesis and reuses it for generated frames within that pair; may improve occlusion and fine lines, but increases GPU compute and VRAM overhead.
- **Grain-aware Motion Analysis: off by default**. The Fixed5 five-tap separable binomial low-pass (5×5) applies only to the motion-analysis luma pyramid input, not blurring original synthesis input or actively removing source grain. Enable it for heavy-grain footage based on visual results.

The two options can be freely combined; defaults fully retain the original algorithm. Existing analysis scaling and cut protection remain, without changes to source-format eligibility, output color or timeline. Blind tests of real footage do not establish universal improvement, and this is not a default quality upgrade. Research records: [EchoFG Motion Estimation project](https://github.com/rampageX/FilmGrain/blob/ff7a2fbe3a06621e6cf1ab6d09f7907959649ece/docs/todo/FGS_EchoFG_GrainAware_Motion_Project.md).

**EchoFG · HDR** is a standalone interpolation engine equivalent in hierarchy to OpenSVPFlow, listed below OccFGv3 · HDR. Uses Direct3D 11 GPU optical flow and frame synthesis, reusing existing Y4M encoder consumers and HDR output strategy, without VapourSynth/SVP plugins. Windows builds provide two EXEs, 25 shaders and MIT license in `_EchoFG`; advanced/shortcut settings adjust cut threshold (0–100, default 10) and analysis scale (2/4, default 2). Selecting EchoFG does not change OpenSVPFlow presets; output filename uses `_EchoFG<fps>`. Advanced GPU preview displays source frames, not generated frames; use encoded preview for actual interpolation effect. Current production eligibility follows real signaling, format and graph: SDR P8 BT.709, PQ/HLG 4:2:0 P10/P12 (explicit range for P12). P12 hardware decode, HDR→SDR combined with hardware decode and other unverified combinations are not automatically enabled; no silent engine switching or software-encoding fallback. E9 HLG Preserve and SDR conversion, E10 4K SDR/H.264, PC/P12 PQ/HEVC, and GUI PQ/AV1 preview have passed hardware and visual acceptance. A standalone PQ/AV1 tester previously incorrectly rejected the second producer for formal AV1 HDR muxing; actual GUI encoding evidence exists and no retest is needed. E10b restored SDR Y4M BT.709 tags; decoded-pixel SHA256 was identical before and after the fix. After original author's repository was deleted, the MPCVR-Plus MIT core snapshot was adopted; source and the original revision that could not be rechecked are in `experiments/EchoFG/UPSTREAM.txt`. Local source can generate `_EchoFG` via `bash experiments/EchoFG/build_ucrt64.sh` in MSYS2 UCRT64 (destination must not already exist), without VS2022. Formal releases still use Windows MSVC build.

<a name="rife-ai--hdr-tensorrt-gpu-插帧"></a>
## RIFE AI · HDR TensorRT GPU Interpolation

Direct NVDEC and Special FFmpeg Filtered GPU graphs share the production core, integrating existing H.264/HEVC/AV1 NVENC parameters, previews and queues. GPU residency is determined by the actual graph; accepted effects in the HDR code-value domain allow explicitly logged software-filter boundaries. Supports eligible SDR, PQ/HLG Preserve and HDR→SDR; HDR AUTO matches actual production decisions. AV1 Grain Workshop uses a reference-slot metadata writer to map actual displayed frames, applying strength once without additional pixel encoding; ordinary grav1synth is unchanged. Representative hardware acceptance completed on RTX 4080 / SM89 and T600 / SM75; supports nine FP16 models, default 4.6. T600 lacks AV1 hardware decoding/encoding; Direct retains 1:1 SAR protection. v5.5.0 supports VFR using real PTS, retaining the original fast path when full packet-clock evidence establishes CFR. No automatic downgrade of interpolation or hardware encoding. Installation: [Installation and Workflow](FGS_Usage_and_Setup.md).

TensorRT engine cache (v5.9.3): both RIFE routes share the portable FGS root `_RifeCache/tensorrt`. Engines are keyed by the pinned upstream model hash, inference dimensions, GPU, TensorRT version and optimization level; the worker still creates a fresh CUDA context and validates the engine per task. Cache access is serialized across workers; an invalidated existing engine is rebuilt once. Delete this cache only when all RIFE jobs have stopped. RTX 4080 physical acceptance of candidate 9C971D4C: Direct and Filtered cache hits at 720p/1080p/2160p took approximately 0.27–0.29 s (engine readiness). The accepted release routes source codecs outside the standalone NVDEC worker to the existing Special FFmpeg CUDA graph, subject to real hardware decode and pixel-format capability; it retains signed MP4 edit-list keyframe preroll for zero-aligned preview and retries only task-owned work-directory cleanup. MPEG-2/VP9, VFR, preview cutting and cleanup were accepted by the maintainer in 363DE857 (CI 52988450001).

<a name="nvencc-ai-的-hdr-支持"></a>
## NVEncC AI HDR Support

NVEncC AI interpolation supports 10-bit HDR10 (PQ)/HLG paths tested on RTX 4080: progressive 4:2:0, BT.2020 NCL, TV (Limited) range, HEVC/AV1 output, Low/Medium/High and integer 2–8×. Requires a recent NVEncC build with upstream [#811](https://github.com/rigaya/NVEnc/pull/811) HDR VFG and [#813 fix](https://github.com/rigaya/NVEnc/commit/36a0efba40a74b452351fcf88eaa92dc19b9c7d9); no longer scans EXE private diagnostic strings or retains compatibility branches for old builds. Explicit PC (Full) 10-bit BT.2020 4:2:0 PQ/HLG has extended VFG HDR eligibility; actual capability and output range depend on production path. True 12-bit/4:4:4 and other incompatible inputs follow HDR output strategy, and explicit PRESERVE does not convert to SDR. Tested footage passed, not all HDR static SEI and A/V timing combinations.

<a name="nvencc-插帧"></a>
## NVEncC Interpolation

In configuration, set the **NVEncC directory** containing `NVEncC64.exe`. Interpolation adds `NVEncC FRUC` and `NVEncC AI` while retaining OpenSVP/FRUC Vulkan. Unconfigured tools, failed optional tool version/help checks or known unsupported hardware are grayed with reasons upon selection. Directory can remain empty without affecting other features.

Optional tool version, help and device list are read on demand during configuration checks, interpolation menu opening or actual execution, cached by NVEncC path/file signature. Updating FGS EXE does not invalidate cache or add startup hardware detection. Passing this check only establishes the feature entry exists; DLL and actual input availability are confirmed at runtime. Failure stops without engine switching.

NVEncC FRUC uses 8-bit SDR; NVEncC AI additionally supports qualifying 10-bit HDR Preserve described above. High-bit-depth native SDR and interlaced inputs retain previous protections, with no silent precision reduction. When HDR AUTO/Convert to SDR is selected, existing HDR→SDR preprocessing completes before entering NVEncC. Current NVEncC production explicitly uses software decoding `avsw`; GPU decode switch does not mean hardware decoding was verified, and software fallback is logged.

NVEncC FRUC uses the existing target frame rate. AI interpolation permits only integer 2–8× source frame rate, e.g. `2x`, `3x`. Noninteger multiples such as 23.976→60 stop with a reason rather than filling with duplicated/dropped frames. Advanced → Interpolation provides AI low/medium/high (default medium), cut detection enabled. Presets, unified/independent queues and encoding previews share native preparation entry and settings snapshots. Source AV1 → SVT with replacement of external parameter grain has not yet verified NVEncC disabling original grain synthesis, so this combination stops; existing paths remain unchanged.

NVEncC returns uncompressed frames to the original core via a **NUT binary memory pipe**, not final lossy encoding, and no whole-video raw/NUT benchmark disk dump. Single-pass HEVC/H.264/CPU directly consumes the pipe; supported AV1 direct routes skip whole-video FFV1. AV1 interpolation caches not eligible for direct transfer, existing CPU multipass render caches and HDR→SDR working files remain and are cleaned after task completion. No claim that all encoding paths have no intermediates.

NVEncC status bar is an independent separated group displaying optional tool version and detection status; hover for individual FRUC/AI results, click to refresh NVEncC only, not all hardware. Unconfigured status is gray; startup reads existing cache only.

<a name="av1-插帧直连"></a>
## AV1 Direct Interpolation

**AV1 NVENC + NVEncC FRUC** uses raw NUT direct transfer for native SDR and HDR→SDR working files meeting direct-transfer conditions, eliminating whole-video FFV1 while retaining IVF, parameter grain, BT.709 color tags and audio/video origin compensation. Requires NVEncC build with upstream #813 fix; no fork fingerprint checks. NVEncC is user-configured, not bundled or automatically replaced; known NUT pipe-end warnings remain in original logs.

As of v5.0.91, **AV1 NVENC + NVEncC AI** sends NVEncC NUT raw frames directly to AV1 encoding where existing SDR/PQ/HLG and 10-bit HDR contracts permit, eliminating whole-video FFV1 temporary files while retaining IVF, optional grav1synth, audio remux, origin compensation and existing MDCV/CLLI rules. Other protective fallbacks remain.

As of v5.0.90, **AV1 NVENC + OpenSVPFlow** sends OpenSVPFlow Y4M output directly to AV1 encoding, without whole-video FFV1, when bit depth and HDR Preserve contracts match and HDR→SDR is disabled. Original IVF→parameter grain→remux, A/V start compensation and supported SDR/PQ/HLG paths remain. Other producers select routes according to their implemented direct-transfer conditions.

As of v5.0.89, **AV1 NVENC + FRUC Vulkan** supports direct interpolation and encoding of MP4 (including B frames) and MKV inputs to AV1 IVF under original safety gates, without creating full-length FFV1 first. Existing IVF→remux/parameter-grain workflow muxes the result, retaining audio/video origins and HDR P010 signaling. Other filter combinations retain existing protective constraints.

<a name="输出实时预览"></a>
## Live Output Preview

A standalone window opens automatically when encoding starts by default. Right-click Output Preview or open Advanced → Other to disable automatic opening; left-click anytime to open. If auto-opening is off and the queue starts with no window open, ordinary MP4 displays only after muxing completes, while MKV can still read the in-progress output. The window independently samples and compares source and encoded output. Default sliding divider; Space toggles side-by-side, arrow keys move the divider. Encoding MKV is sampled from the output file. Ordinary MP4 also writes encoded video packets to a temporary MKV in the same directory for preview, cleaned after the task. Paths requiring separate grain synthesis or remuxing begin preview at final output stage. Each side samples according to its own field order and color tags. Interlaced video is deinterlaced first; PQ/HLG converts to SDR for display.

<a name="色彩纠正与-lut-实时预览"></a>
## Color Correction and Real-Time LUT Preview

The main interface **Film Look / LUT Gallery** area provides a **LUT Workshop** button. After selecting the current frame, use "Reference Image..." to automatically match and fill in 12 parameters, or adjust each individually. Exposure increments are 0.05 EV and other increments are 1. Matching strength defaults to 35%, adjustable from 0–100% with immediate rematching. Sliders across the three tabs reset individually with ↺ on the right; Reset on each tab restores that tab's values. Both color correction and style transfer directly export 33³ .cube and can compose the currently enabled LUT.

"Legacy Color Correction" retains the original grading method; existing presets can still load their original parameters. Legacy parameter ranges:

- Contrast: -2.00–2.00, default 1.00;
- Brightness: -1.00–1.00, default 0.00;
- Saturation: 0.00–3.00, default 1.00;
- Gamma: 0.01–3.00, default 1.00;
- Black-and-white mode: independent switch;
- All numeric values step by 0.01; ↺ on the right restores each default independently.

The preview display adjusts to current screen working area. Click the timeline to jump directly to the position, drag the slider to locate continuously, or use left/right arrow keys with focus to fine-tune one frame at a time (nominal frame-rate steps for VFR). "Hold to View Original" temporarily bypasses color correction and LUT for comparison.

Color correction, classic film and style transfer share "Hold to View Original" and "Reset All"; you can also **hold Space to view the original and release to restore the effect** within this window. Double-click video to switch Fit to Window / source-pixel **1:1** preview. Hold the left mouse button in 1:1 mode to drag the image (does not modify final output scaling or cropping). LUT intensity slider steps by 1% without tick marks.

1:1 mode caches the **complete source-pixel preview frame**. Dragging changes only display coordinates, without restarting FFmpeg, decoding, recalculating LUT or uploading GPU textures. WPF/D3D composites display when Windows graphics acceleration is available; other environments fall back to GDI rendering of the cached picture. Changing video time or grading parameters still creates a new frame via existing FFmpeg filters, ensuring the same grading algorithm as final encoding. Entering 1:1 for the first time or adjusting parameters processes full resolution and may take longer than normal preview. This display optimization does not change GPU advanced preview (libplacebo+D3D11) or any production encoding path.

Workshop reuses LUT Gallery with intensity in 1% steps (0% disables LUT effect). The style transfer tab matches automatically after image selection and offers overall strength, color matching and tonal curve adjustment. C/L/S on the main window indicate Color Correction, Classic Film and Style Transfer. Composite grading strength and switches in advanced GPU preview are comparison-only; standalone LUTs can be returned. Apply synchronizes LUT path, enable state and intensity to the main interface; Cancel does not overwrite prior settings.

Right-click **LUT Workshop** in the main interface and select **Large Interface** to enlarge preview when screen space permits. Both color grading and classic film export default to `FGS_FilmLUT` in the LUT root. Color correction parameters and these UI options are stored in `FilmGrain_Config.ini`. Outputs with color correction enabled gain the `_CC` suffix.

<a name="lut-gallery-与-film-look"></a>
## LUT Gallery and Film Look

Default LUT root:

```text
E:\Adobe Portable\LUTs
```

The .NET configuration-page and gallery preview operations invoke FFmpeg directly to generate thumbnails and the Gallery index. Pure 1D CUBE is explicitly marked unsupported and not passed to lut3d.

The main-interface LUT checkbox displays the selected mode: green `(GPU)` or yellow `(CPU)`. Right-click to switch; the log remains authoritative for actual encoding path.

Gallery supports:

- All LUTs, Recent and Favorites;
- Search, folder filtering and thumbnails. Search accepts multiple keywords in any order, case-insensitive, with separators such as spaces/hyphens (e.g. `250 K` finds Kodak Vision3 250D). All keywords must match name or relative path; single-letter keywords match word starts. Existing continuous substring queries remain valid. This rule applies only to gallery filtering and does not change strict LUT/film-grain stock matching;
- The first cell on every page is always the unprocessed reference original, with up to 23 remaining LUT cells. The original does not participate in search, favorites, recent history or LUT counts; double-click to view it enlarged;
- Page dropdown, previous/next page, PageUp/PageDown;
- Right-click menu, favorites, double-click to open full-size preview using system-associated image viewer, Enter or "Use Selected LUT" to apply, Esc to cancel;
- 0% / 25% / 50% / 75% / 100% LUT intensity, with 0% disabling the effect;
- Resolve CUBE compatibility processing and tetrahedral interpolation.

<a name="lut-工坊与色彩纠正sdr-胶片模型"></a>
### LUT Workshop and Color Correction (SDR Film Models)

The main interface provides adjacent LUT Gallery and LUT Workshop entries. LUT Workshop opens the existing frame-selection preview and color correction window. Switch between Color Correction and Classic Film tabs on the right; adjustments can jointly affect the picture. Classic Film offers five classic negative + motion-picture print combinations: Kodak Vision3 50D/250D/500T with 2383, Vision3 500T with 2393, and Fuji Eterna 500 with 3513DI. Only three film sliders remain: exposure, temperature and saturation; LUT intensity uses the existing preview-window slider.

Apply returns the current effect directly to the main interface, **without requiring a file to be saved**. Save LUT... independently generates reusable `.cube` and `.film.json` edit recipe, **without applying it automatically**. Exported `.cube` always contains the full film effect; the recipe records current intensity, avoiding repeated intensity application via FGS's slider. An applied unsaved LUT is a program-session temporary file and expires when FGS closes; save it manually to reuse across sessions.

The five reference LUTs were calculated offline with the spectral engine of [Spectral Film LUT](https://github.com/JanLohse/spectral_film_lut) v0.18.13. Runtime does not require Python/Qt or its approximately 200 MB standalone application; licensing and generation source are in `_LUT_Tools/FilmLut/`. Creative sliders do not recalculate the spectral model. The five LUTs were originally created for SDR BT.709/Gamma 2.4. HDR Preserve applies the same style curves directly to PQ/HLG signals while preserving source transfer function. Final encoding uses existing `lut3d` pipeline with no extra intermediate video file.

<a name="参考图"></a>
### Reference Image

Factory reference:

```text
_LUT_Tools\LUT_Reference_Default.jpg
```

Selecting Change Reference Image in Gallery creates:

```text
_LUT_Tools\LUT_Reference_Current.jpg
```

Subsequent full Gallery rebuild, missing thumbnail generation on GUI configuration page and standalone preview generator prioritize current reference image and fall back to the default only when absent.

`LUT_Reference_Current.jpg` is user runtime state and is not preinstalled in release packages by default.

<a name="更新预览图"></a>
### Updating Preview Images

Gallery can directly synchronize previews:

- Generate previews for new or missing LUTs, and regenerate previews older than source LUT or current reference image modification time;
- Do not regenerate existing valid previews;
- Perform restricted cleanup of generated previews corresponding to deleted source LUTs, only in expected generated directories and naming conventions; do not scan and delete unrelated files;
- Do not recursively delete preview directories;
- Immediately refresh matching count and current total after updates.

<a name="智能过滤"></a>
### Smart Filtering

Smart Filtering aims to **hide high-confidence purely technical conversion LUTs** from large libraries, not delete any files.

Classification results:

```text
Technical
Combined
Creative
Keep
```

Only `Technical` is hidden; `Combined / Creative / Keep` remain visible.

Classification considers the `.cube` file header, filename and directory context, e.g.:

```text
Input / Output Color Space
Utility / Technical / Transform / Conversion
CST / IDT / ODT
Log → Rec.709
Tone Map / Gamut Map
Full / Legal Range
Shaper
```

Creative Families are recognized across files: if a creative Look has multiple input-specific versions such as S-Log3, V-Log, LogC or Rec.709, it is preferentially treated as Combined and kept, avoiding misclassification of creative LUTs with embedded technical conversions as pure Utility LUTs.

Smart Filtering:

- Does not move LUTs;
- Does not delete LUTs;
- Does not rename LUTs;
- Changes only the current Gallery display;
- Writes a report to `<LUT_ROOT>\_LUT_PREVIEWS\_LUT_SMART_FILTER_REPORT.csv`.

<a name="最近使用与我的最爱"></a>
### Recent and Favorites

LUT Gallery is the primary maintenance interface for Recent/Favorites data. The Studio main interface's two dropdowns read this data and reuse Gallery thumbnails.

Recent deduplicates and limits the item count. Applying a LUT from Gallery updates Recent; choosing a LUT from Studio Favorites adds it to Recent when encoding actually begins.

<a name="图库固定模式与收藏位置"></a>
## Gallery Fixed Mode and Favorite Position

Fixed mode determines full-page capacity using current card size and actual available area, not a fixed outer frame such as 1610×950. Mouse wheel continues cycling pages when fixed; transient size changes from minimizing or layout adjustment do not unlock it. Closing saves content-area dimensions, restored at next opening; old outer-frame sizes remain compatible.

In ordinary directories and Recent, clicking a star updates only favorite state, preserving directory, search, page and current card. Removing a Favorite while in Favorites stays on the current page; if the last page becomes empty, return to the last valid page. Directory popup list and scrollbar follow light/dark theme.


Favorited stars show solid yellow; removing favorites restores the hollow star. Clicking the version number at bottom right in the main interface opens the GitHub project home. The `[?]` links beside primary FFmpeg and special FFmpeg in configuration respectively open the original Windows Stable download page and special SVT-AV1-Tritium build download page. FGS builds are available at [rampageX/FFmpeg Releases](https://github.com/rampageX/FFmpeg/releases); hover to view the URL.

<a name="lut-强度与四档对照"></a>
## LUT Intensity and Four-Way Comparison

Ordinary 3D CUBE at 100% intensity directly uses the LUT result, without original-picture split or per-frame blending. For 25%/50%/75%, generate a temporary reduced-intensity LUT and apply it as a 100% LUT. Original LUT is unchanged and no video intermediate is added. Special combination LUTs with a one-dimensional shaper retain original blending.

The main-interface LUT thumbnail has a one-pixel gray border and a centered "Directory-Name" (without file extension) label below. It uses the Gallery current reference image or built-in reference by default and updates with the intensity slider. Slider and percentage are centered as a group, offering 0%/25%/50%/75%/100%; 0% skips LUT processing and displays the unprocessed reference. Background logic coalesces rapid changes and caches results.

After clicking any variant in four-way LUT comparison or confirming the grading window, the raw video frame from the last successful preview time becomes the current main window's "temporary reference image". It excludes grading and LUT; HDR frames convert to SDR for thumbnail display. Main-interface intensity changes, Recent or Favorites selection, and subsequent Gallery LUT choices regenerate the thumbnail from this image. Only confirming another comparison or grading preview replaces it. Cancel or absence of a successful preview does not replace it. The temporary reference does not modify Gallery reference image or configuration and is cleaned on main window close.

Click the thumbnail to randomly extract a frame from the currently probed video and generate a four-grid comparison at 25%, 50%, 75%, 100%. Drag the timeline or enter HH:MM:SS then click Generate, or press Enter to update. Default fits entire image; view the original, switch to centered 1:1, or click a variant to return its value and enable the LUT. The four tiles share a single base frame and compare LUT only, without grain or grading. Interlaced input is deinterlaced first; HDR Preserve applies the corresponding HDR LUT before converting to SDR for preview. Grading-window LUT preview also uses the same temporary-LUT intensity processing.

<a name="gpu-normalized-lut-的混合处理"></a>
## GPU Normalized LUT Combined Processing

HEVC NVENC HDR→SDR + NVEncC AI supports GPU Normalized LUT with scanned Grain Plate and optional Expand Canvas when actual Vulkan/P010→CUDA capability and processing graph constraints are met. Existing HDR→SDR preprocessing and 8-bit AI NUT remain; subsequent processing uses BT.709 TV. GPU LUT, Plate and expanded-canvas compositing pass directly to CUDA/NVENC, retaining original audio tracks and video timeline. Advanced GPU preview supports this Expand Canvas combination, still as still-frame and seek interaction. Exact Normalized LUT results are represented by four-way LUT comparison and final encoding.

AV1 NVENC GPU Normalized LUT supports tested SDR Resize/Crop, Classic Overlay, Expand Canvas and AV1 Film Grain metadata combinations as well as LUT following PQ/HLG→SDR, NVEncC AI and Classic Overlay mixed paths, subject to actual graph, CUBE and hardware interop eligibility. Post-LUT GPU compositing passes directly to CUDA/AV1 NVENC, retaining original IVF, grav1synth and audio muxing strategy. Advanced preview uses the existing still-frame/Seek renderer; exact Normalized LUT results are based on final encoding and corresponding comparison tool. CUBE RGB nodes outside [0,1] are ineligible for current Normalized LUT; existing CPU path remains.

When AV1 NVENC preserves HDR, TV-range PQ/HLG GPU Normalized LUT can combine with accepted Resize/Crop, Classic Overlay and Expand Canvas; PC-range PQ/HLG supports standalone GPU LUT. Standalone HDR LUT four-way comparison and advanced GPU still-frame preview use source-domain Normalized LUT, with four-way comparison converted to SDR for display. SDR BT.709 TV GPU LUT + Digital Grain uses Vulkan Nearest NV12 quantization, passes directly to CUDA/NVENC after grain and eliminates full-frame CPU readback between LUT and grain. SDR Digital Grain supports GPU Classic Overlay and Expand Canvas.

<a name="高级-gpu-实时预览独立窗口"></a>
## Advanced Real-Time GPU Preview (Standalone Window)

"Advanced Preview Adjustments..." in the grain area opens an independent interactive single-frame GPU window to adjust **grain strength and 3D LUT strength** simultaneously, dragging sliders to see changes directly. Supports built-in film presets and selected Grain Tables for AV1/SVT-AV1, plus Grain Plate (MOV) used in HEVC/H.264/x264/SVT pixel scanned modes. FGSIM supports Light/Normal/Medium/Heavy; Digital Grain supports 0.15–1.00 (0.05 increments). Previewing only 3D LUT is also possible. AV1 parameter grain adjusts in 1% steps, scanned Grain Plate at 15%–100% (5% steps), LUT at 0%–100% (1% steps). Only Apply to FGS returns selections; closing or cancelling does not modify main-interface parameters.

AV1 NVENC Grain Plate advanced preview shows crop/Resize, PQ/HLG Preserve or SDR conversion, Classic Overlay, Expand Canvas and live LUT/Grade. Enable grain then open Advanced Preview Adjustments. Inputs lacking duration display only the first frame. Unknown-duration interlaced, HDR and mixed processing still follow production eligibility checks. Ordinary progressive SDR Matroska can encode full-length AV1 Grain Plate when preserving source frame rate and outputting MKV; grain loops are bounded by end-of-main-video signal. View precise LUT, interpolation, burned subtitles and post-processing cinematic black bars using output preview.

Opening automatically selects a random frame appropriate to clip duration. Bottom controls allow timecode entry, random frame, click timeline to jump, and use left/right keys with timeline focus to fine-tune frame selection (nominal frame-rate steps for VFR). Window remembers previous position, size and maximized state and avoids moving offscreen after multi-monitor layout changes. **Dragging sliders** redraws live via libplacebo/D3D11 without re-extracting video; **changing frames** still uses FFmpeg to decode the source once, synchronously extracting the corresponding looped Grain Plate frame for scanned grain. Short, regular ProRes Grain Plates in 10-bit 4:2:2 or 10/12-bit 4:4:4 (including supported alpha pixel formats) use fast loop seek for initial extraction and frame changes; unqualified timelines retain ordinary loop seek. Earlier RTX 4080 user tests reduced grain extraction time from about 3–4.5 seconds to about 0.28 seconds. Source-frame extraction varies by footage and hardware; frame-change latency is not slider-rendering latency.

Supports verified progressive **SDR BT.709 PC/TV, BT.601 PAL/NTSC and common untagged SDR**, and progressive or interlaced **HDR BT.2020 PQ/HLG**. SDR preview converts actual signaling to BT.709 TV P10 with valid-signal default interpretation for missing tags; preview conversions do not alter encoding output range. Interlaced HDR is deinterlaced by field order on initial extraction and frame change before uploading 10-bit progressive frames. With Windows HDR display enabled, an HDR swapchain is requested; otherwise GPU mapping to SDR display is used. Compatible HDR Preserve combinations can preview FGSIM and Digital Grain too. Digital Grain generates a fixed-seed noise base on first extraction and frame changes. Currently does not offer interlaced SDR, live ISO model generation, AV1 no-reencode path or continuous video playback. Pure 3D `.cube` LUT works; 1D/combined LUTs are not supported yet. GPU window is intended for interactive evaluation of grain and color tone; processing order differs from final encoding and pixel-perfect equivalence is not guaranteed. Final quality depends on existing encoding preview and final output. The original four-way grain/LUT previews remain. Explicit BT.601 HEVC NVENC GPU Normalized LUT four-way preview and final encoding use the same source-domain LUT core, converting preview display to BT.709 without altering output tags or range. Previewing LUT, color correction, HDR or border alone does not require grain; HDR→SDR can use advanced preview independently, with identical tone-mapping filter for first and later frames, without requiring borders or LUT. Selected borders still follow original combination restrictions. Grain Plate/AV1 parameter grain previews require the corresponding grain enabled.

<a name="vfr-插帧v550"></a>
### VFR Interpolation (v5.5.0)

RIFE, EchoFG and OccFGv3 use actual displayed-frame PTS and last-frame duration to generate CFR video at the requested rational frame rate, without rearranging source timeline by average FPS. Original relative audio timing is preserved; output is checked against final frame count and CFR grid. AV1, HDR, preview and queues reuse accepted paths; coverage remains constrained by actual decoding, encoding, signaling and interop capabilities. Advanced GPU source-frame preview does not play generated frames. See [VFR project acceptance record](https://github.com/rampageX/FilmGrain/blob/ff7a2fbe3a06621e6cf1ab6d09f7907959649ece/docs/todo/FGS_EchoFG_RIFE_VFR_TODO.md).

### Interpolation compatibility (v5.9.3)

Shared MP4/MOV/M4V preview retains signed edit-list preroll and verifies the key packet, PTS and discard flag for that boundary. Registered task temporary files and empty directories are retried and logged; persistent caches are not swept. The original NVEncC AI integer-rate planning rational is frozen through preview re-probing, and NUT/FFV1 consumers retain irregular timestamps instead of imposing the nominal output cadence. A task-owned preview input disables the BestSource persistent index in OpenSVPFlow/MVUtensils. Existing device and format gates and NVEncC FRUC engine behavior are unchanged. OpenSVPFlow uses actual PTS and native 1/256 phases for VFR, retaining CFR fast paths. Streaming HDR→SDR Y4M VFR remains unavailable. EchoFG/OccFGv3 perform actual conversion of supported explicitly signaled non-BT.709 P8 SDR to BT.709 TV. Maintainer accepted E71096FF (CI 53065045504); untested combinations are not qualified.
