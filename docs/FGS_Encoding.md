<a name="编码音轨与封装"></a>
# Encoding, Audio and Muxing

English · [简体中文](FGS_Encoding.zh-CN.md)

Technical reference for encoder selection, quality and bitrate, audio policies, subtitles and final output muxing.

[Project homepage](../README.md) · [Changelog](../CHANGELOG.md)

<a name="编码器与后端"></a>
## Encoders and Backends

The main window provides three encoder families, AV1 / HEVC / H264. Check the adjacent CPU toggle to switch to software encoding:

| Encoder family | Hardware option | CPU option | Film Grain |
|---|---|---|---|
| **AV1** | AV1 Main10 NVENC | SVT-AV1-Tritium, 10-bit | Both backends support Film Preset / Photon ISO / Grain Table parameter grain as well as Digital / FGSIM / scanned Grain Plate |
| **HEVC** | HEVC Main10 NVENC | x265, 10-bit | Digital Grain, FGSIM, real scanned Grain Plate |
| **H264** | H.264 NVENC High, 8-bit | x264, optional High10 | Digital Grain, FGSIM, real scanned Grain Plate |

SVT / x265 offer VBR and CRF; x264 retains single-pass / two-pass / three-pass VBR. CPU means final video compression uses software; preprocessing such as interpolation, scanned grain or HDR-to-SDR conversion can still use the GPU. SVT / x265 support SDR and HDR-to-SDR conversion. SVT preserves HDR by default except for known SDR processing and explicit SDR conversion; see the HDR section for details. x265 also preserves HDR by default.

Default configuration is **AV1 Main10 + MP4 + AAC 256k**, with output frame rate defaulting to “Keep Original Frame Rate”. Saved presets restore their own frame-rate choices.

The AV1 family is selected uniformly by default: NVENC if AV1 NVENC is supported, otherwise CPU · SVT. Missing dependencies produce an explicit error. Saved explicit presets and queue selections retain their original values.

<a name="cpu-编码"></a>
## CPU Encoding

The main window encoding options are AV1 / HEVC / H264, with the CPU toggle on the right selecting SVT-AV1-Tritium / x265 / x264 respectively. Leaving it unchecked uses the original NVENC route. The no-reencode entry remains available.

| CPU route | Rate control | Grain | Default preset |
| --- | --- | --- | --- |
| AV1 / SVT-AV1-Tritium | CRF / single-pass target bitrate | Film Preset / ISO / Table apply parameter models after encoding; Digital / scanned / FGSIM bake pixels; internal film-grain=0, Grain tuning controlled separately | 6 |
| HEVC / x265 | CRF / single-pass target bitrate | Same as above; tune=grain when grain is enabled | medium |
| H264 / x264 | Existing single-pass / two-pass / three-pass | Three existing pixel-grain modes | faster |

SVT and x265 quality modes use CRF; their numeric values cannot be directly compared with NVENC CQ. The default CRF starting points are 30 / 22 respectively, with no guarantee of visual losslessness; automatic CRF uses those two starting points. The arrow on the right of the speed row opens a popup for the actual current encoding method (NVENC / SVT / x265 / x264), saving only that method's advanced options. The main-window Advanced Settings retain the full seven pages; the AV1 / HEVC / H264 pages each include corresponding hardware and software options. Both entry points share controls, configuration keys, defaults and validation; the HDR and interpolation arrows open popups for their current functions, saving only corresponding parameters.

Experimental SVT-AV1-Tritium encoding requires the corresponding encoder in Special FFmpeg. When a separate Special FFmpeg path is used, FGS validates 10-bit operation, actual parameters and Tritium identification before execution (the old HDR edition may also use its supported original parameters), without silently changing encoders. Main FFmpeg handles FRUC Vulkan; Special provides only the special SVT edition and experimental functions. Combining separate Special SVT with FRUC from main FFmpeg in one encoding process is not yet supported. Encoder capability checks are cached by executable path, size, modification time and parameters; browsing or applying presets does not trigger comprehensive hardware detection.

x265 Threaded ME is experimental and disabled by default. Official documentation requires at least 32 logical processors and incompatibility with VBV; this version only allows CRF combinations and directly reports unmet conditions rather than pretending the setting is active. High-frequency CPUs / 4K do not guarantee acceleration; 13600K / 5800H do not meet that thread threshold.

CPU routes support SDR and HDR-to-SDR conversion; SVT AUTO preserves HDR by default, as does x265. Preprocessing such as scanned grain, FRUC, some deinterlacing and FGSIM can still use the GPU; the CPU toggle refers to final video compression. Existing GPU AV1 / HEVC P010 HDR routes retain their original implementation.

Simple presets include the CPU encoder and CRF/bitrate mode; CPU preset and Threaded ME are advanced settings, with simple presets retaining current target values and full presets saving them. When older presets lack a CPU encoder identifier, original slot 2 still means x264.

<a name="nvenc-cq-目标质量模式"></a>
## NVENC CQ Target Quality Mode

AV1 NVENC, HEVC NVENC and H.264 NVENC support the **CQ Mode** checkbox beside multi-engine parallel encoding in the main window. The “Video Bitrate” field below switches to “Target Quality CQ”, with a selectable or directly editable value. Unchecking restores that encoder's prior VBR bitrate and automatic state; the three encoders independently save CQ switch and value, as do independently configured files.

- Smaller CQ values request higher quality; output bitrate and size vary with content. This is not constant QP and does not guarantee fixed size. CQ initially checks the existing “Auto” checkbox, displaying recommended values directly: AV1 25, HEVC 22, H.264 20, as empirical starting points balancing quality and size. Existing manual values remain unchanged. Automatic recommendations decrease by 1 each when High Motion or grain is enabled; manual values do not change with these options. Recommendations do not promise visual losslessness or guess content complexity from resolution or source bitrate.
- HEVC / H.264 FGS numeric targets are 1–51 (fractional input accepted); AV1 is 1–63, though older FFmpeg may only support up to 51. The actual task checks the range against its FFmpeg encoder help and stops with an explanation if unsupported. In FFmpeg, 0 means automatic; FGS does not treat it as a numeric target.
- CQ uses `-rc vbr -cq N -b:v 0` without applying VBR bitrate strategy. Advanced Settings provide independent CQ bitrate-cap text fields per route, enabled by default: AV1 80, HEVC 100, H.264 120 Mbps; adjustable (1–2000 Mbps) or unchecked. When enabled, passes `-maxrate NM -bufsize 2NM` to provide a 2-second VBV buffer; disabled omits customized cap and buffer parameters. A cap can prevent complex images from reaching target quality and guarantees neither size nor player compatibility. CQ and VBR reuse the original “Auto” checkbox, separately storing automatic state and manual value. When checked, the actual recommended value is displayed; unchecking restores the last manual value, and typing directly disables automatic operation. The CQ list does not contain AUTO.
- Speed / Quality, Multipass, SAQ / TAQ, B-frames / B-reference, Lookahead and SFE continue following their own original capability checks and limits. CQ does not bypass hardware restrictions; manual CQ is unchanged by grain switch or FGSIM preset; automatic recommendation is adjusted only by the general grain switch, without reading the FGSIM tier.
- Seven editable values are provided per route, arranged below from Quality Priority → Balanced → Small Size. For finer control enter a valid decimal manually; choose lower values for detail-critical material and higher values for everyday video where space is more important. Use a short preview first.

| Encoder | Quality priority | Balanced starting points | Small size |
| --- | --- | --- | --- |
| AV1 | 20, 22 | 24, 25, 26 | 28, 30 |
| HEVC | 18, 20 | 21, 22, 23 | 24, 26 |
| H.264 | 16, 18 | 19, 20, 21 | 22, 24 |

- Output filenames identify target quality with e.g. `_CQ23`; VBR retains original `bitratek` naming. Complete task log records mode, user quality and actual command.
- Old configuration without new settings still uses VBR. x264, no-reencode AV1 grain addition and standalone pixel baking retain existing methods; for SVT / x265 CRF see CPU settings.

<a name="高级编码音频与-nvenc-multipass"></a>
## Advanced Encoding: Audio and NVENC Multipass

Audio strategy is selected separately from the MP4/MKV container. Advanced → Audio provides:

- **Follow Container (default)**: retains original behavior, MP4 converts to AAC and MKV copies original audio except packetized DVD/Blu-ray LPCM (pcm_dvd/pcm_bluray), which is converted to AAC; AAC defaults to 256 kbps.
- **Smart Copy**: MP4 copies AAC/MP3/AC3/EAC3 under a conservative compatibility policy, converting other tracks to AAC; MKV retains original tracks except pcm_dvd/pcm_bluray, which must be converted to AAC. Existing AAC 128 kbps can be copied directly to MP4 without reencoding to default 256 kbps.
- **Copy All**: preserves compressed audio; stops and reports incompatibility if tracks do not meet MP4 compatibility policy or are pcm_dvd/pcm_bluray offered to MKV, without conversion at its own discretion.
- **Convert All to AAC**: outputs AAC in MP4 or MKV; bitrate selectable as 128/160/192/256/320 kbps.

AAC bitrate applies only to tracks actually reencoded, not copied tracks. “Near Source Audio” reads each track's bitrate; if absent, reads up to 128 audio packets to estimate it, then selects a nearby common AAC bitrate. If still unknown, falls back by channels: mono 64, stereo 128, multichannel 384 kbps, noting this in task log. The option controls bitrate and size, not a promise of equal quality across codecs; total video-file bitrate is not substituted for audio bitrate.

Main output retains original multi-audio-track mapping; standalone baking still handles only the first audio track and follows stereo/48 kHz rules when converting. Smart mode copying compatible mono/stereo keeps original sample rate and compressed data; multichannel standalone baking requires conversion and strict copy mode stops explicitly. Opus-to-AAC conversion is this tool's player-compatibility policy, not a statement that all MP4 implementations reject Opus.

AV1, HEVC and H.264 NVENC main outputs independently select NVENC Multipass: **FGS Recommended (default) / Off / Quarter Resolution / Full Resolution**. FGS recommendation: Fast prefers QRes, Standard / AV1 UHQ / High Motion prefer FullRes, according to actual measured capability of each encoder. Manual values override only multipass for the corresponding main encoding route, without resetting other parameters. Unsupported manual tiers stop explicitly; standalone baking retains original recommended video combinations. NVENC multipass is internal frame-by-frame analysis, not x264 full-video two-pass encoding.

x264 interpolation two-pass/three-pass shares a single lossless cache after full rendering, so interpolation, LUT, grain, subtitles and framing are calculated once. Non-interpolated x264 multipass still calculates filters on every pass; adding a whole-video cache requires evaluating duration, effect cost and disk usage, and is not generated by default.

<a name="svt-av1-tritium-高级设置"></a>
### SVT-AV1-Tritium Advanced Settings

SVT CRF supports 0.25 increments. Integer CRF uses the existing FFmpeg option, decimals pass via native SVT parameters, and actual CRF reported by encoder is checked before execution. Normal SVT encoding monitor interval/average bitrate and byte count use video-packet PTS, duration and size, excluding audio and muxing overhead. RIFE Direct uses completed output clock and bytes from existing video-only TS/IVF temporary stream (including lightweight video-stream muxing overhead, excluding audio); native encoding counters are used at completion, and final audio muxing does not overwrite statistics. Other routes retain original container bitrate statistics and explicitly label them.

Recommended: [FGS FFmpeg Master/Nightly](https://github.com/rampageX/FFmpeg/releases), with Stable unchanged. Old SVT-AV1-HDR can still use its supported original parameters; unsupported new parameters stop before execution rather than being silently removed. Existing FGS defaults for preset, quality, tuning scheme, Grain tuning and internal film-grain=0 remain. Parameters not explicitly set in Tritium use that encoder's default values, potentially differing from HDR version.

- **FGS Grain Hunter**: independent source-grain preservation scheme. Selection fills preset 6, CQ 30.5, tune 6, Daala 2, Daala RD 1, Daala Filtering 0, internal film-grain 0, scd 1, min-keyint -1, auto-tiling 1, low-memory 0; further adjustment allowed. Switching schemes fills that scheme's parameters again, preventing Hunter parameters leaking into HandBrake or FGS Recommended. Initial user HandBrake Tritium 1080p Rammstein sample measured 50 FPS / 19 Mbps versus VQ 75 FPS / 17 Mbps, with subjectively better grain and sharpness; not a same-bitrate comparison and no universal quality/efficiency advantage claimed.
- Tuning: AUTO retains original Grain tuning (0/VQ or 6/Grain); explicit 0, 1, 2, 4, 5, 6 override Grain tuning. Explicitly choosing HandBrake tuning links VQ, preset 4, CQ 30.5 and original base parameters; selecting FGS restores original scheme initial values. SSIM, MS-SSIM and VMAF only support CQ; IQ (3) is for still images only, not exposed in video tuning list.
- Daala / RD / Filtering: 0–4, 0–1 and 0–3 respectively; DEFAULT omits parameters.
- Internal Film Grain: default 0, -1 for auto analysis, requiring FGS grain addition to be off; does not change existing Film Preset, Grain Table or Workshop. Seed blank for default, -1 for built-in pool, or comma-separated 1–65535; Multiplier DEFAULT or 0–2, passed only for auto analysis.
- SCD, Auto Tiling are DEFAULT / 0 / 1; Min Keyint is DEFAULT, -1, 0 or positive integer frames; Low Memory is DEFAULT / 0 / 1 / 2.
- Independent SVT-AV1 advanced page reuses OpenSVPFlow control layout: single-column settings on left, actual encoding string on right, without scrolling. Optional features such as VMAF gated by actual encoding preflight; mc-denoise not compiled and not exposed.

SVT / x265 output filenames do not append bit-depth suffixes; x264 uses `_H10` when 10-bit is enabled.

Advanced encoding pages are ordered AV1, SVT-AV1, HEVC, H264. AV1 page contains only NVENC hardware settings; SVT-AV1 page contains SVT-AV1-Tritium software settings; HEVC and H264 retain corresponding NVENC and CPU settings (x265 / x264). AV1, HEVC and H264 NVENC separately save Spatial AQ (default 8, 0 off) and Temporal AQ (default off), effective only when the corresponding encoder supports them; other families and CPU encoding unaffected. Audio is shared across all encoders on its own Audio page. Restore Defaults resets only the current page, saved on confirmation; cancellation does not save.

Lookahead value is requested depth, potentially limited by encoder, B-frames, driver and FFmpeg buffer configuration; actual depth cannot be deduced solely from selectable values, and 27 is not considered a fixed RTX 4080 maximum.

## AV1 UHQ

When hardware capability detection confirms current GPU, driver and FFmpeg support, **UHQ** appears in Speed / Quality:

```text
preset：p4
tune：uhq
multipass：fullres
```

UHQ uses encoder-native deeper temporal analysis and frame-structure decisions. Environments not passing capability detection do not show the option.

<a name="av1--hevc-sfe-多引擎并行"></a>
### AV1 / HEVC SFE Multi-Engine Parallel Encoding

AV1 Standard / UHQ offers **“Multi-Engine Parallel ×N”**, corresponding to NVIDIA NVENC Split Frame Encoding (SFE).

HEVC main encoding likewise offers **“Multi-Engine Parallel ×N”**, disabled by default, with availability and engine count determined by HEVC's own capability detection. AV1 and HEVC are checked independently: AV1 availability does not imply HEVC availability. SFE distributes one encoding task across multiple encoding engines to improve single-task throughput and may reduce compression efficiency; it does not run multiple queued files in parallel. H.264 NVENC and x264 do not provide SFE.

`×N` is determined by actual hardware encoding engine count and detection, not hardcoded GPU models. With grain enabled, SFE also checks compatibility with grav1synth **0.2.2 or above**; with grain disabled, only actual encoder capability is required, and missing grain-specific grav1synth does not prevent SFE. AV1 FAST, H.264 NVENC and x264 do not use this option. HEVC does not depend on the AV1 metadata-grain-only grav1synth; for its toggle and restrictions see “H.264 NVENC Main Encoding Route and HEVC SFE”.

<a name="nvenc-aq-与帧结构"></a>
## NVENC AQ and Frame Structure

`Advanced Settings → AV1 / HEVC / H264` each provide independent corresponding NVENC Spatial AQ and Temporal AQ controls. Spatial AQ choices are `0 / 4 / 8 / 10 / 12 / 15`, default `8`, where `0` means Off; Temporal AQ is a same-row checkbox disabled by default. The three routes save independently and follow their own capability detection, without affecting CPU encoding. AV1 FAST / STD also permit manual B-frames, B-reference, Lookahead, Spatial AQ and Temporal AQ; defaults retain FGS Recommended and SAQ 8 / TAQ off. UHQ retains automatic encoder B-frames, B-reference, Lookahead and TAQ without losing user's manual configuration; Spatial AQ remains adjustable. Ordinary FFmpeg and RIFE native NVENC share parameter generation.

<a name="h264-nvenc-主编码线与-hevc-sfe"></a>
## H.264 NVENC Main Encoding Route and HEVC SFE

H.264 NVENC is on the same level as AV1, HEVC and x264, sharing HEVC LUT, grading, grain, subtitles, framing, deinterlacing, OpenSVPFlow, FRUC and audio workflows. Additional upload-copy functionality removed; each ordinary task generates only one main output using selected encoder.

H.264 NVENC uses High / 4:2:0 / 8-bit, Fast P5 and Standard P7, selecting Multipass, B-frames, B-reference, Lookahead and AQ based on actual measured capability. Advanced Settings can separately override Multipass, B-frames, B-reference and Lookahead for AV1 (FAST / STD) / H.264 / HEVC. FGS recommended four B-frames and middle B-reference; Lookahead Fast 16 / Standard 27 / High Motion 32, subject to corresponding encoder support. Hover on controls or labels for details of recommendations and limits. Unsupported manual settings explicitly stop.

H.264 automatic bitrate uses the same recommendation tiers as x264. HDR input converts to BT.709 in AUTO / Convert to SDR; selecting Preserve HDR10 stops. The x264 High10 toggle applies only to x264.

HEVC multi-engine parallel encoding uses NVENC Split Frame Encoding (SFE), off by default; independently queries HEVC engine count and performs real FFmpeg small-sample preflight before enabling. H.264 does not support SFE. SFE improves single-task throughput, potentially lowering compression efficiency; actual split-frame encoding confirmed via bitstream slice inspection on RTX 4080.

<a name="cpu-grain-调优"></a>
## CPU Grain Tuning

Advanced SVT, x265 and x264 options provide Grain Tuning: Auto (default, follows grain addition), On (tunes for source-video grain even without new grain) and Off (disables tuning, still permits grain addition). Saved independently for three encoders; full settings and popup next to Speed/Quality share settings. This is an advanced parameter, stored in full presets; simple presets preserve current target value. Old configurations without it use Auto.

<a name="svt-调校方案"></a>
### SVT Tuning Schemes

Advanced Settings provides FGS Recommended and HandBrake tuning. Explicitly choosing a scheme fills reference values: FGS preset 6 / RF30 / automatic Grain; HandBrake screenshot preset 4 / RF30.5 / VQ. Preset, quality or VBR switch can be modified afterward; reopening dialog does not restore reference values. Underlying parameters are fixed, read-only and copyable, without accepting arbitrary commands. HandBrake uses six screenshot settings all set to 1: variance boost, QM, ac-bias, tf-strength, qp-scale-compress-strength, sharpness. keyint=10s converted into FFmpeg GOP frame count based on actual encoding output frame rate (rounded to nearest). Both FGS schemes fix hbd-mds=1 and film-grain=0, and Grain tuning can still independently override tune. Names indicate screenshot reference combination and do not promise output identical to different HandBrake versions. Scheme is an advanced setting, saved in full presets; simple presets retain current target value; old configurations default to FGS.

<a name="cpu-依赖与高级入口"></a>
### CPU Dependencies and Advanced Settings Entry Points

Main FFmpeg path points to a directory containing both ffmpeg.exe and ffprobe.exe; FRUC Vulkan is always detected/executed in main FFmpeg. Experimental SVT-AV1-Tritium CPU route may specify independent Special FFmpeg; ordinary libsvtav1 is not mistaken for Special SVT just because the encoder name matches. Relevant parameters verified with a short encode and cached before execution; unsupported parameters stop. Single-process combination of separate Special SVT and main FFmpeg FRUC not supported yet. Minimum version of external `grav1synth` for SVT parameter grain is 0.2.2.

Arrow beside Speed/Quality displays only advanced settings for current actual encoding method; original Advanced button retains seven pages AV1 / HEVC / H264 / Interpolation / HDR / Audio / Other. Both entry points use the same parameters; restoring defaults in popup affects only current method, whereas in full window it affects current page. Confirm to save; cancel does not save.

x265 defaults to medium, with optional tune=grain. Experimental Threaded ME defaults to off, currently requires CRF and at least 32 logical processors; VBR or insufficient processors stops with explanation, without silently dropping selection. It does not guarantee speedup.

Legacy root UserPresets is automatically migrated to Presets\User on first preset use, preserving preset IDs with all five shortcut bindings. If new directory already has user data and old directory is nonempty, preset operations stop with both paths listed, without automatic overwrite or merge; old directory corruption also stops migration and preserves originals.

<a name="自动码率与高动态"></a>
## Automatic Bitrate and High Motion

AV1 NVENC / HEVC NVENC / H.264 NVENC / x264 share visible VBR automatic bitrate strategy. H.264 NVENC (`h264_nvenc`) follows same Normal/High Motion recommendation tiers as x264. CQ mode uses target quality instead of average bitrate table below. Main “Video Bitrate” directly displays calculated kbps, not a hidden black box; after encoding begins, log again outputs resolution tier, 60 fps baseline, final FPS, FPS factor, `b:v`, `maxrate` and `bufsize`.

<a name="60-fps-码率基准"></a>
### 60 fps Bitrate Baseline

| Output tier | AV1 Normal | HEVC Normal | x264 Normal | H.264 NVENC Normal | AV1 High Motion | HEVC High Motion | x264 High Motion | H.264 NVENC High Motion |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| 720p | 3500k | 4000k | 5000k | 5000k | 6000k | 7000k | 10000k | 10000k |
| 1080p | 5000k | 6000k | 7500k | 7500k | 9000k | 11000k | 15000k | 15000k |
| 1440p | 7000k | 8000k | 10000k | 10000k | 12000k | 15000k | 20000k | 20000k |
| 2160p | 10000k | 12000k | 15000k | 15000k | 18000k | 22000k | 30000k | 30000k |

Resolution tier selected by long side of final output:

```text
≤ 1280 → 720p
≤ 1920 → 1080p
≤ 2560 → 1440p
Other  → 2160p
```

Final bitrate then uses a smooth factor based on final output FPS:

```text
24 fps  ≈ 0.60
25 fps  ≈ 0.62
30 fps  ≈ 0.70
50 fps  ≈ 0.90
60 fps  = 1.00
120 fps ≈ 1.65
```

Linearly interpolate intermediate frame rates, rounding to 500 kbps increments. Final FPS from Field-rate and OpenSVPFlow participates in calculations.

Unified VBV:

```text
maxrate = average bitrate × 3
bufsize = average bitrate × 6
```

<a name="高动态"></a>
### High Motion

“High Motion” means fast motion / highly complex images, **not HDR**.

When enabled, it increases automatic bitrate and uses encoder parameters more suited to complex motion where capability detection permits. Uncheck Auto to enter custom kbps directly; switching High Motion does not override manual average bitrate, but still calculates 3× / 6× VBV from that value.

<a name="字幕"></a>
## Subtitles

Subtitles are directly burned into selected main encoding output.

Processing logic:

- HEVC: subtitles burned directly into main HEVC processing chain;
- AV1: subtitles burned into Main10 base picture, followed by Film Grain metadata injection;
- H.264 x264 Grain: subtitles completed in preprocessing before final x264 encoding;
- Main output filenames with subtitles add `_SUB`.

Supported subtitle sources:

- Embedded text subtitles;
- Same-directory, same-name `.srt / .ass / .ssa / .vtt`;
- Browse to an external subtitle file;
- Automatic matching in multi-file tasks.

External subtitles are detected using Unicode BOM / strict UTF-8 first; invalid UTF-8 automatically falls back to **GB18030**, compatible with common GBK / ANSI Chinese subtitles.

Default style:

```text
Font: huiwen-mincho
Font size: 69 (1920×1080 baseline)
Color: white
Outline / Shadow: black 1 / 1
Distance from final output bottom: 5 px
Alignment: horizontally centered
```

Font size, margins, outline and shadow can be adjusted in GUI and scale proportionally to output width relative to 1920 px.

Subtitle positioning always uses **bottom edge of final output picture** as reference. Cinematic letterboxing naturally places subtitles in lower black bar; without letterboxing they appear directly at the bottom of the video.

<a name="容器与音频"></a>
## Containers and Audio

### MP4

Default output container.

Main output audio converts to:

```text
AAC 256 kbps
```

Optional `faststart` is off by default. MP4 compatibility mode does not write incompatible subtitles, attachments and data streams.

### MKV

Copies and retains wherever possible:

- Original audio;
- Subtitles;
- Attachments;
- Data streams;
- Chapters;
- Metadata.

More suitable for complete archives.

---

<a name="剪切-ts-与音画起点"></a>
### Cut TS and Audio/Video Start

Ordinary grain-free x264/HEVC conversion retains common A/V start, restoring relative video delay after local clock processing such as LUT. AV1 temporary IVF uses local video clock and restores relative delay at final muxing. Grain-free HEVC + SVP TS/MTS/M2TS pipe reuses x264 shared timeline processing to preserve leading audio. The common binary pipe executor prevents redirected-stdin BOM contamination and monitors all connected processes and byte-copy operations concurrently; a nonzero exit or broken stream stops the remaining processes.

These descriptions apply to grain-free routes; grain-enabled timeline combinations need actual output A/V start verification.

<a name="剪切文件的音画时间轴"></a>
## Audio/Video Timelines of Cut Files

FGS retains input A/V temporal relationships. Nonzero start and early audio (including audio retained before TS keyframe) alone are not considered file corruption; there is no need to zero negative delay displayed by a player first. Some audio may still precede the processed video.

Ordinary SDR CPU/NVENC tasks bind timeline at common entry point; AV1 final muxing, HDR, deinterlacing and interpolation reuse existing shared processing without repeated ordinary compensation. FGS does not additionally remux/transcode the entire video or deliberately trim valid initial audio. Detection failure stops. Missing/jumping timestamps and desynchronization within the material need separate examination with original files and logs retained and cannot be assumed covered by these fixes.

Log fields `source_common`, `video_delay`, `audio_shift` and AV1's `coded_video_origin` verify timeline source and compensation. Task-end `[Timeline probes] unique=... reused=...` counts timeline-specific probes only: within a task, unchanged file identity is reused; changed file triggers repeat probing; no cross-task caching. These numbers do not represent all media, hardware or frame-rate probing.

<a name="输出文件命名"></a>
## Output Filenames

Output names follow GUI panel order: original name → encoding method → speed / nondefault multipass parameters → bitrate / bit depth → frame rate / deinterlacing / aspect → grain and parameters → LUT → HDR/subtitles and other identifiers.

- `Nature_AV1_UHQ_6000k_24p_GS_Classic35.mp4`
- `Nature_X264_SLOW_3PASS_18000k_24p_FG_DG68.mp4`
- `Nature_HEVC_FAST_12000k_24p_FG_CT35_STR85.mp4`

AV1 no-reencode replacement supports old and current names, updating only the grain part and retaining one `_REPLACED` / `_ADDED`. Old-order files are not automatically renamed; new tasks check existing outputs by current naming scheme.

<a name="媒体兼容性v552"></a>
## Media Compatibility (v5.5.2)

In verified ordinary SDR X264 single-input, single-pass MP4 graphs, H.264/HEVC NVENC non-interlaced ordinary direct graphs and AV1 NVENC supported direct muxing graphs, a single PNG/MJPEG attached_pic following the main video is stream-copied separately without changing main video encoding settings or existing audio/chapter mappings. Other graphs, NVENC interlacing, AV1 IVF, cover before main video, multiple covers and special resource tracks retain original implementation. Specified H.264/HEVC NAL damage diagnostics during direct FFmpeg stages display completion warning on successful exit, preserving existing output without changing failure cleanup, strict mode, logs or A/V timeline. Warning does not mean bitstream repaired or guarantee all damage detectable. See [dedicated acceptance](https://github.com/rampageX/FilmGrain/blob/ff7a2fbe3a06621e6cf1ab6d09f7907959649ece/docs/todo/FGS_Media_Compatibility_TODO.md) and [current TODO](todo/README.md).

<a name="普通编码-gpu-zero-copy-ii"></a>
## Ordinary Encoding GPU Zero-Copy II

v5.5.3 automatically admits actual ordinary encoding graphs according to source format, GPU decoding/encoding and filter interoperability capabilities. Progressive 4:2:0 same-bit-depth NVDEC CUDA→NVENC, HDR→SDR graphs meeting original P010 front/end conditions, and same-bit-depth Vulkan download/upload fusion reduce host memory transfers. Retains original encoder, bitrate/quality, audio, timing and signal settings. Failed preflight retains original hardware graph; real hardware encoding failures do not automatically switch to software. Standalone interpolation, grain, complex graphs and routes involving new pixel conversion are not forcibly rewritten. Uses configured Special FFmpeg only when Vulkan/CUDA interoperability is actually needed; if original Stable MKV uses fixed 1 ms time base and Special offers configurable time base, keeps 1 ms. Log `[GPU Zero-Copy II] active` identifies source, encoding tail and fusion boundary; retains original graph when 8-bit depth conversion pixel equivalence is not demonstrated.

Two RTX 4080 real-machine rounds (accepted source `520303c4b6e47f983a168ab286afc265d3939159`; [Windows CI](https://github.com/rampageX/FilmGrain/actions/runs/50289104889)): in round two, HEVC SDR10, HEVC PQ/HLG HDR→SDR, AV1 PQ HDR→SDR, HEVC PQ HDR→SDR + Resize all passed, with safe H.264 SDR8 fallback. 6/6 completed; frame count, timestamp, audio information, color tags and pre-encode pixel hashes for first 12 frames matched each group. First-round AV1 SDR10 and CPU decode→Vulkan→CUDA AV1 also passed. Round-two actual encoding-stage throughput: 4K HDR→SDR + Resize 56.34→136.36 FPS, AV1 HDR→SDR 55.30→68.97 FPS, HEVC HDR→SDR 67.42→78.43 FPS; short-sample prerequisite overhead and HLG fluctuation do not represent long-video benefits. Final planar-format Resize output still retains original host download/encoding tail, without claiming whole-pipeline zero-copy.

