# Film Grain

Technical reference for grain modes, strength, comparison previews, and grain processing on existing AV1 video.

English · [简体中文](FGS_Grain.zh-CN.md)

[Project Home](../README.md) · [Changelog](../CHANGELOG.md)

<a name="颗粒工坊grain-workshop"></a>

## Grain Workshop

Grain Workshop is intended for personal creative style transfer. It uses the bundled `_GrainWorkshop` analyzers to extract video grain statistics and generate standard AV1 Film Grain Tables. The entry point is to the left of the main-window preview button and is shared by both interfaces.

- For both the analysis material and the independent preview material, drag and drop a single video file from Explorer onto the path field or corresponding button, or continue browsing to select a file. Drag and drop does not change the independence of analysis and preview, rejects folders, multiple files, and non-video extensions, and is disabled while busy. Switching analysis material still protects unsaved original tables.
- Analysis material, extraction range, and independent preview frame can be selected separately; leaving the end time empty analyzes to EOF. Supports 8/10-bit 4:2:0. Interlaced material uses BWDIF at single frame rate for analysis and preview, preserving the source timeline. Optional scene detection and seed optimization.
- During extraction, stage progress, pipeline throughput in fps, elapsed time, estimated remaining time, and expected completion time are shown beneath the grain-table information on the right, then hidden when finished. Estimates are based on the real timestamps of transferred frames and recent throughput, not on treating source duration or the number of frames fed into the analyzer as completed analysis. Scene detection and extraction are estimated separately; ETA is not provided when duration is unknown, while waiting for data, or during finalization.
- The extraction working directory follows the temporary-directory mode from configuration: video directory (based on analysis material), the `FilmGrain_Studio` subdirectory of the system temporary directory, or the `FilmGrain_Studio` subdirectory of a custom temporary directory. Each creates a separate `FGS_GW_<GUID>` working directory and logs its path. Binary streaming analysis and existing cleanup strategy are retained; preview-cache and queued-task resource lifecycles are unchanged.
- After importing or extracting a grain table, independently select grain time and picture time via sliders, click to seek, and fine-tune frame by frame with the left/right arrow keys. During GPU frame extraction, focus and the previous pair of images are retained; multiple frame requests coalesce to the final position. The new original and grain image replace the previous pair together when both are ready. Sliding comparison is the default, with alternatives for side-by-side, original only, grain only, and 1:1 panning. HDR preview is mapped to SDR for display and does not change the production output signal.
- Complete Grain Table retains the entire table; Style Transfer · Dynamic Loop repeats the specified time range up to target duration and truncates the final segment; Single Model extends the currently valid model to target duration. The loop range must be valid and within the grain table's coverage.
- "Apply" generates a standard temporary TBL for the current AV1 task. It is retained for retries while queued, after failure or cancellation, and cleaned up after success or removal from the queue. On restart, remnants no longer held by a running instance are cleaned up. Only "Save Grain..." creates a permanent TBL, saved to the gallery's Workshop subdirectory by default. Imported original tables remain read-only. Strength is written into the generated table, and the main interface applies it once at 100%.
- If a newly extracted original table has not been permanently saved, closing the Workshop, re-extracting, changing analysis material, importing another table, or applying it to the current task prompts to save the complete table (100% strength), Don't Save, or Cancel (default). Canceling or failing to save does not discard the original table. Exporting a loop table, single model, or reduced-strength table does not count as saving the complete original table. Imported permanent tables need no such prompt.
- Standard tables use the existing AV1 NVENC, AV1 no-reencoding, and SVT processing routes. Preview is not an exact reproduction of the original video, and existing baked grain remains. Dynamic SVT Random Access models written by standard grav1synth carry a risk of temporal misalignment; the reference writer for exact reproduction is not distributed in the official package.

Analyzers run as independent processes. Sources, licenses, corresponding upstream source code, and pinned SHA256 hashes are documented in `_GrainWorkshop/SOURCE_AND_LICENSES.txt` and the bundled manifest. Installing FFMS2 or installing the two analysis tools separately is unnecessary.

In MSYS2 UCRT64, enter the source root, install the toolchain, and run the build script:

```bash
pacman -S --needed mingw-w64-ucrt-x86_64-{gcc,cmake,ninja,nasm,binutils}
bash experiments/GrainWorkshop/build_ucrt64.sh
```

The script verifies the bundled source archive. The archive can be placed in the source root, `experiments/GrainWorkshop/`, or `_GrainWorkshop/`. To compile modified upstream source, pass the extracted and modified source directory at the end of the command. Each successful build updates the fixed `experiments/GrainWorkshop/runtime/` directory, containing two EXEs and a SHA256 manifest.

FGS built from source can be launched by double-clicking directly. Workshop prioritizes bundled analyzers in `_GrainWorkshop/` and verifies against the official pinned SHA256 hashes. When the source tree lacks the bundled directory, it automatically uses `experiments/GrainWorkshop/runtime/` and verifies the local artifacts against the SHA256 manifest. An alternative separate development directory can be specified with `FGS_GRAIN_WORKSHOP_DEV_DIR`. The Stable package's build script is located at `_GrainWorkshop/build_grain_workshop_analyzers.sh`.

<a name="film-grain-方式"></a>

## Film Grain Modes

FGS currently brings multiple types of grain solutions together in one project. Their primary differences are not "which is more advanced," but **where the grain ultimately resides, how it is generated, whether it requires player participation, and which scenarios it suits**.

| Grain Mode | Grain Location | Main Characteristics | Applicable Routes |
|---|---|---|---|
| **AV1 Film Grain metadata** | AV1 bitstream parameters, synthesized by the player during decoding | High bitrate efficiency; grain is not directly encoded in each pixel | AV1 |
| **Real scanned Grain Plate** | Baked directly into pixels | Uses real film scans; texture is determined by the Grain Plate | AV1 / HEVC / H.264 NVENC / CPU routes |
| **Digital Grain · Fast Noise** | Baked directly into pixels | No external Grain Plate required; relatively fast; continuously adjustable strength | AV1 / HEVC / H.264 NVENC / x264 |
| **GPU Film Grain (FGSIM)** | Baked directly into pixels | Uses the GPU shader / Vulkan route to create a Film Grain effect | AV1 / HEVC / H.264 NVENC / x264 |

The four main encoding routes share framing, subtitles, LUT, deinterlacing, OpenSVPFlow, and bitrate strategies as much as possible. The actual differences mainly concern the Film Grain mechanism and final encoder.

H.264 NVENC uses the same pixel-grain processing as HEVC, with Digital Grain, real scanned Grain Plate, or FGSIM options; it does not support AV1 Film Grain metadata. Its main output is High / 4:2:0 / 8-bit, requiring HDR source material to be converted to SDR first.

---

<a name="启用颗粒"></a>

### Enable Grain

"Enable Grain" in the main-window grain section is checked by default. When disabled, grain type, strength, file, and other controls are grayed out but retain their parameters, which return on reenabling. The switch state is saved as `[General] GRAIN_ENABLED` in root `FilmGrain_Config.ini` and restored on restart. Old INIs without the setting default to enabled.

| Route | Behavior When Disabled |
|---|---|
| x264 / HEVC / H.264 NVENC | Actually skips Digital Grain, Grain Plate overlay, and FGSIM filters |
| Ordinary AV1 reencoding | Skips pixel grain and addition/replacement of Film Grain metadata by grav1synth |
| Dependencies and temporary resources | Does not require grain files, tables, textures, or grain-only grav1synth not used by the task, and does not generate grain-only resources |
| x264 main output and standalone x264 bake | Omits FGS's automatically added `tune grain`; preset, bitrate, and other quality settings remain |
| Naming and status | Removes the current added-grain filename tag; logs/status show "Grain: Off" |

Interpolation, grading, LUT, subtitles, framing, deinterlacing, and other features continue according to actual settings, with their dependencies checked normally. Automatic HDR decisions consider only processing actually enabled: when grain is disabled, a saved FGSIM selection does not automatically convert output to SDR. Actual grading/LUT limitations and the user's explicit HDR policy still apply.

Disabling grain means "Do not actively add FGS grain", not denoising, and does not remove pixel grain already in the source. Ordinary AV1 reencoding uses the actual FFmpeg decode route; existing source Film Grain metadata may be synthesized into pixels during decoding. Reencoding does not promise unchanged preservation of metadata, nor does it automatically add a removal stage. Grain detection/inspection is independent of the add-grain switch.

Dedicated "AV1 No Reencoding · Add/Replace Film Grain" mode forces grain enabled and disables the global switch, with a tooltip explaining why. Entry/exit retain and restore the ordinary transcoding switch state, without silently switching to reencoding.

---

<a name="av1--svt-颗粒选择"></a>

### AV1 / SVT Grain Selection

Default encoder family is AV1: hardware encoding when NVENC AV1 is supported, CPU·SVT otherwise. Both default to Film Preset (Recommended), retaining shared selections when switching backends. Missing SVT dependencies give an explicit error.

The grain menu is consistently ordered by Film Preset (Recommended), ISO Sensitivity, Scanned Grain File, Existing Grain Table, Digital Grain, GPU Film Grain, with each route displaying only supported features. Defaults and saved preset/queue selections are retained. When switching encoders or hardware/software backends, the grain menu and strength slider use buffered refresh; reselecting the same encoder/backend retains existing controls. AV1 NVENC appends scanned grain file after its original five modes without changing existing mode numbers or saved selections. AV1 no-reencoding replacement still does not offer scanned grain.

After saving preprocessing settings, Grain Table immediately refreshes filtering and current selection according to effective output dimensions, following existing selection rules for Show All Tables and Independent Configuration. SVT/x265 HDR route hints read only related processing options, independent of bitrate input or whether a grain file is loaded. Production tasks still undergo full validation.

<table>
  <tr>
    <td width="50%" align="center"><a href="../images/Original.png"><img src="../images/Original.png" width="100%" alt="Original"></a><br><sub>Original Video</sub></td>
    <td width="50%" align="center"><a href="../images/FGS_AV1_UHQ_11000k_GS_Modern35_2_Frame_73.png"><img src="../images/FGS_AV1_UHQ_11000k_GS_Modern35_2_Frame_73.png" width="100%" alt="AV1 Real Grain"></a><br><sub>AV1 + Native Film Grain</sub></td>
  </tr>
</table>

<a name="av1grav1synth-film-grain"></a>

## AV1: grav1synth Film Grain

AV1 modes with metadata grain enabled first encode a relatively clean Main10 video, then grav1synth writes Film Grain parameters into the AV1 bitstream. Disabling grain skips that writing stage. Selected-file information samples the headers of up to the first 96 AV1 video packets in the background, with a 5-second FFmpeg time limit. If none are detected, the sampling scope is explicitly stated. Dragging in files does not trigger full-video scans or grain-table exports. Production output verification still follows the task route.

The main AV1 metadata-grain chain is: original video → Main10 encoding to clean IVF → grav1synth writing grain parameters → restore audio and container contents → MP4/MKV. Model extraction/strength adjustment is performed according to mode; not every task additionally runs full-video inspect.

<a name="减少av1中间文件的条件"></a>

### Conditions for Reducing AV1 Intermediate Files

| Route | Processing That Can Be Avoided | Initial Conditions and Retained Boundaries |
|---|---|---|
| Grain OFF direct container | clean IVF, independent remux | Source frame rate, no interpolation, progressive SDR, no pixel effects/SFE, and passes existing MOV fixed-timetable check |
| FRUC directly to AV1 | FRUC FFV1/MKV intermediate files | Same FFmpeg, Grain OFF, progressive SDR, fixed timetable passes check, no pixel effects/SFE; ordinary frame rate set to Original with interpolation target separately configured; still retains IVF/remux |
| Photon ISO below 100% | Whole-video unscaled grain IVF, whole-video inspect and second apply | grav1synth 0.2.2, ordinary progressive SDR, no interpolation; model obtained from actual clean prefix, dimensions/transfer/range checked |

The first two routes exclude pixel processing such as Bilateral, Resize, grading, LUT, framing, and subtitles. Many MOV/MP4 with B-frame reordering/edit lists and MKV sources temporarily remain on the original route, which does not mean those inputs cannot be processed normally. HDR, interlaced, VFR, SVP, and other complex branches retain their corresponding established processing.

FRUC here only removes disk writes, retaining the original SDR 8-bit 4:2:0 and millisecond time-base boundaries; it does not thereby become a high-bit-depth end-to-end chain. After successful use of the smaller ISO model, the effective total stage count is updated; preparation failure chooses the original route before whole-video apply. Encoding/apply failure during execution still stops without automatically rerunning the whole video.

This grain is not written directly into each pixel during encoding. When decoding AV1, the player generates grain in real time based on Film Grain parameters in the bitstream.

AV1 Grain Table displays all tiers by default; check the checkbox beside the dropdown to filter by current resolution.

<a name="中间文件与颗粒强度"></a>

### Intermediate Files and Grain Strength

SVT parametric-grain task directories use unique random names, with fixed short internal media filenames video.clean.mkv, video.grain.mkv, and video.strength.mkv, avoiding repeated concatenation of long source names. Official output keeps its original naming. Shared keyframe preview trimming and official output still inherit source names. Extremely deep directories or extremely long names with processing suffixes can still hit Windows/.NET path limits; fixing internal short names does not signify support for arbitrary long paths throughout the app.

SVT Grain OFF encodes once directly to output. External parametric grain usually follows clean MKV → grain-applied MKV → final copy-muxing, with Film/Table below 100% scaling the parameter table first. SDR ISO below 100% uses small-prefix modeling only when existing strict conditions are met; HDR does not meet these optimization conditions and may use the full-video grain MKV → inspect → strength table → strength MKV fallback before final muxing. It does not add a second video encode, and model-application failure does not retry.

Strength scaling preserves other parameters of the target table; grav1synth increments seed when writing to the bitstream. When ISO fallback applies a model an additional time, the final random texture is not merely amplitude scaling of the same noise. Existing NVENC direct output, direct FRUC, small-prefix optimization, and hardware cache rules are retained.

### Film Preset

Built-in Film formats:

```text
Classic35
Modern35
16mm
Super8
MaxMid
```

Classic35, Modern35, and 16mm can also select Fujifilm Eterna 250D/500T, Kodak Vision3 250D/200T.

### Photon ISO

Advanced modes provide:

```text
ISO 400
ISO 800
ISO 1600
ISO 3200
ISO 6400
Custom ISO
```

With a choice of `Luma only` or `Luma + chroma`.

<a name="现成-grain-table"></a>

### Existing Grain Table

AV1 can directly load `.tbl` / `.txt` Grain Tables from `_AV1_Grain_Tables`. Recommended directory organization by resolution:

```text
_AV1_Grain_Tables\
├─ 720p\
├─ 1080p\
├─ 1440p\
└─ 2160p\
```

The GUI automatically matches the closest tier according to source video resolution:

```text
≤ 1280  → 720p
≤ 1920  → 1080p
≤ 2560  → 1440p
> 2560  → 2160p
```

The unlabeled checkbox beside the Grain Table list can also be checked to show all resolutions.

FGS supports both legacy `1080p` naming and actual width/height names such as `3840x2160` and `3840x1600`. Within the same tier, tables named by actual dimensions are prioritized by proximity to source video size. For cinematic framing material, prioritize a Grain Table **exactly matching the source or final output width and height**, then approximate by the 2160p / 1440p / 1080p tiers.

Examples:

```text
LOTR FOTR Remastered · Light · 1080p · B/W · AOM
Star Trek TNG · Medium · 1080p · Color · SVT · P2
16mm · ISO 1000 · Medium · 1080p · Size8 · Photon
ISO 400 · 3840×2160 · sRGB · Photon
ISO 800 · 3840×2160 · BT.2020 · Photon
```

Recommended sources:

- [Boulder08 / chunknorris](https://github.com/Boulder08/chunknorris) — `av1-graintables` includes a variety of film and TV sources, AOM / SVT, and Photon Noise tables.
- [nekotrix / AV1-Photon-Noise-Tables](https://github.com/nekotrix/AV1-Photon-Noise-Tables) — provides many Photon Noise tables generated for actual resolutions, especially suitable for 1440p / 4K.

Grain Tables organized in the official project package continue to be categorized by resolution. See `_AV1_Grain_Tables\README.txt` for specific upstream sources. Third-party tables remain governed by their original project terms. FGS only scans, categorizes, selects, and invokes them.

After selecting Grain Table, Film format, Film stock, ISO, and Chroma settings are automatically disabled because grain parameters are already determined by the table file.

Two dynamic Dune2 grain tables reside in `_AV1_Grain_Tables/2160p/`, named `00_3840x2160_Netflix_FGS_Dune2_Orig.txt` and `00_3840x2160_Netflix_FGS_Dune2_MOD_E3.txt`. They use the compatibility route for AV1 no-reencoding.

Grain Table supports the main interface's ten strength levels from 10%–100%. 100% retains the selected table's original effect; below 100% scales the table's grain strength curves, retaining texture coefficients and segmented events, and generates a temporary strength table before applying, without modifying the original table. Strength is relative to the currently selected table: reducing the percentage of an already weakened external table weakens it further. Use the "Enable Grain" global switch to turn grain off. Tables from film and TV material may contain multiple events changing over time; lowering strength does not turn a dynamic table into a static table. AV1 no-reencoding selects a route according to the actual fast-path conditions.

<a name="av1-film-grain-最终验证"></a>

## AV1 Film Grain Final Verification

Before an AV1 task completes, it runs:

```text
grav1synth inspect
```

A task counts as successful only after checking Film Grain information in the final output.

Related projects:

- [rust-av / grav1synth](https://github.com/rust-av/grav1synth)
- [Windows revision used by this project](https://github.com/rampageX/grav1synth)

<a name="svt-外部参数颗粒"></a>

## SVT External Parametric Grain

SVT Film Preset / Photon ISO / Grain Table reuse grav1synth 0.2.2 and existing strength processing, with encoder internal film-grain=0, without overlaying pixel grain. Encodes once to clean MKV, then applies parametric grain and copy-muxes, processing audio once according to output policy. Digital / FGSIM / scanned grain continue using their own pixel-processing routes. When a separate special FFmpeg version is configured, SVT uses the selected tool and does not require FRUC to be enabled.

SVT's external parametric-grain route accepts AV1 sources: source video uses libdav1d software decoding with original grain synthesis disabled, removing only grain parameters on frames and not HDR static metadata. Existing GPU filters remain usable. It then encodes once and applies the selected new model, with no extra whole-video media file. Grain OFF retains original behavior and does not actively remove source grain; dedicated grain baking and standalone AV1 no-reencoding add/replace retain their original routes. When OpenSVPFlow reads source AV1 directly through BestSource, the current interface does not integrate controls to disable source-grain synthesis. This combination explicitly explains the limitation; disable OpenSVPFlow to use the route, with normal scaling and FRUC continuing according to existing capabilities.

<a name="hevc真实扫描-grain-plate"></a>

## HEVC: Real Scanned Grain Plate

The main HEVC route is suitable for compositing real scanned Grain Plates directly into video pixels, then encoding with Main10 NVENC.

```text
Original Video + Real Scanned Grain Plate
            ↓
     Vulkan Overlay
            ↓
  P010 / HEVC Main10 NVENC
            ↓
        MP4 or MKV
```

Main features:

- Recursively scans `.mov` Grain Plates in the Grain root directory;
- Supports real 35mm, Super 35, 16mm, Super 16, 8mm, and custom materials;
- Continuously adjustable Film Grain Strength;
- Uses the Vulkan route for grain resizing and compositing;
- Supports LUT, Cinematic Style, deinterlacing, automatic cinematic frame rate, subtitles, OpenSVPFlow, MP4 / MKV, and multi-file processing;
- HDR inputs can enter the Main10 HDR Preserve workflow.

<a name="grain-mov-直接使用"></a>

## Direct Use of Grain MOV

Scanned grain reads the selected MOV directly, without generating or automatically selecting an identically named HEVC lossless MKV cache.
The configuration page only scans the number of MOVs; existing cache files are not automatically deleted.

When grain dimensions match those of the composited picture, Vulkan grain resizing is skipped. For different dimensions or failed dimension probing,
the existing resizing workflow is retained. MOVs downloaded online remain compatible through the same workflow.

When using the generator, you can directly export a Full HD or 4K UHD gray-background ProRes MOV matching the target picture
without prior transcoding. P010 working-format conversion, frame-rate matching, and grain-strength control still follow the original workflow.

Free Grain Plate resources:

- [Film Grain Generator](https://github.com/rampageX/FilmGrain-Generator): generate grain-effect files to your preference for use in FGS scanned grain mode.

- [TDCAT Free DCI 4K Film Grain Plates](https://tdcat.squarespace.com/downloads/filmgrain)
- [Cinema Tools 4K DCI 35mm Film Grain](https://www.cinematools.co/film-grain)
- [DylanJohn Film Grain](https://drive.google.com/file/d/1cog6ROibJaNNcp4krO6BeQm8_kBTy7Pc/view)
- [KestFilms Media - FILM GRAIN PACK](https://kestfilms.com/film-grain-pack)

Recommended directory structure:

```text
D:\Film_Grain\
├─ CinemaTools\
├─ TDCAT-Light\
└─ TDCAT-Heavy\
```

<a name="lut-与-fgg-胶片联动"></a>

## LUT and FGG Film Stock Integration

After selecting an enabled LUT, the main interface may display the recommended grain count beside its LUT name. Click the recommendation entry point to select one of the matching MOVs in the existing Grain root directory. This explicitly enables scanned grain mode and retains the original strength. Switching LUTs, only viewing recommendations, having no matches, or disabling LUT does not proactively overwrite selected grain. All variants use the same grain-directory cache; new files can be refreshed from the recommendation menu. AV1 no-reencoding does not offer pixel-grain integration.

- Independent mapping table: `_LUT_Tools/FilmLut/film_stock_map.json`, primarily indexed by 57 FGG v2.5.1 (`1aff6c5d6c21b7bf297938e86cb9092ed5a99de7`) Simulation models, with 37 Classic models as a subset. No changes to any previous filenames, grain algorithms, or recipe structure.
- Matches only exact film names, confirmed aliases, built-in film profiles, and explicitly marked approximate aliases. Different emulsions/speeds cannot be merged merely due to similar names. FGG neutral-gray and color MOV export names retain engine, dimensions, and related information. Simulation color ProRes 4444 (`_U140_Sim_..._Color4444[_Gain...][_sequence].mov`, FGG acceptance baseline `ece2dd6464ae0d6d8b37f18a83073d16512737d0`) is recommended on equal terms with grayscale plates, explicitly chosen by the user. Does not additionally modify blending algorithm or strength, or automatically prioritize color plates. Alpha and incomplete artifacts are not automatically recommended; other manually named materials can still be selected normally.
- The `[?]` beside the LUT title always provides a read-only FGG film catalog (BW/C, NEG/REV, Classic/Unified support). Models, types, and engine support are generated directly from three model JSON files at the specified Git commit of the FGG Fork. On update, run `python tests/film_stock/sync_fgg_catalog.py --fgg-root <FGG checkout> --ref <FGG commit>`, with CI validating via `--check`. No runtime network access.
- Historical Simulation filenames may omit dimensions, fps, and codec tags, retaining the complete model and Uxxx_Sim identifier. Classic must retain at least dimensions or fps; Overlay must still retain an explicit non-Alpha format.
- Spektrafilm's standard 1-LUT `bundle.json` can identify the negative film corresponding to a CUBE in the same directory explicitly listed as combined / input_rgb → output_rgb. Metadata is for recommendations only and does not alter LUT color-space conversion, eligibility, or GPU routes. Spektrafilm Rec.709 is encoded using BT.1886 EOTF and cannot be equated with FGS's existing BT.709 input encoding solely from the wording Rec.709. Unvalidated LUTs are not claimed compatible and do not replace existing built-in resources.

<a name="av1-nvenc-扫描-grain-plate"></a>

## AV1 NVENC Scanned Grain Plate

AV1 NVENC scanned Grain Plate composites directly into P010 pixels, reusing MOV scanning, looping, resizing, and continuous strength control. Production and preview encoding have expanded to Cinematic Frame, Resize/Crop, CPU/GPU LUT, Bilateral, color correction, Grade, subtitles, Classic Overlay, Expand Canvas, PQ/HLG Preserve (including PC Range borders), and HDR→SDR. Supports OpenSVPFlow, EchoFG, FRUC Vulkan, NVEncC AI / FRUC, and BWDIF CUDA / Vulkan, W3FDIF according to their respective capability conditions. First processes the picture, then resizes the Plate to effective geometry, retaining actual color signals and independent clocks. After Vulkan compositing, passes directly through to CUDA/AV1 Main10, following IVF/remux and audio strategies without adding AV1 metadata grain. Requires AV1 NVENC, Vulkan P010→CUDA interoperability, valid even dimensions, compatible texture, and determinable finite duration. Does not silently switch to software encoding. Advanced GPU single-frame blend preview still follows its verified scope. For safe EOF eligibility of new combinations and unknown-duration material, see [Current TODO](todo/README.md).

<a name="h264x264-grain"></a>

## H.264: x264 Grain

H.264 x264 Grain shares real scanned Grain, LUT, Cinematic Style, subtitles, deinterlacing, Field-rate, OpenSVPFlow, and other preprocessing with HEVC, switching to libx264 only at the final encoder boundary.

Default encoding:

```text
libx264
preset faster
tune grain (automatically appended only when grain is enabled)
VBR single-pass
High Profile / yuv420p
```

Advanced settings offer:

```text
Preset: Faster / Medium / Slow
Bitrate Mode: VBR Single-Pass / VBR 2-Pass / VBR 3-Pass
```

`3-Pass` is an advanced optional mode that strictly executes Pass 1 → Pass 3 → Pass 2 and retains all existing x264 parameters. The default remains single-pass VBR; non-default output adds the `_3PASS` identifier.

`2-Pass` is mainly for more precise distribution of a given average bitrate / file size, not a prerequisite for preserving grain. FGS's x264 route automatically appends `tune grain` when grain is enabled; disabling grain skips this option and retains the user's preset and bitrate.

The normal H.264 main route maintains 10-bit preprocessing as much as possible and converts to more compatible 8-bit High Profile at the final encoding boundary, using error-diffusion dither if capability detection passes.

Advanced settings offer **H.264 High10 (Experimental)**. When enabled and capability detection passes, final encoding uses:

```text
yuv420p10le
High 10 Profile
```

High10 better suits local testing and high-bit-depth-chain validation; browser, TV, hardware decoding, and some platform compatibility are significantly lower than normal H.264 High. This switch affects only x264 main output.

## Digital Grain · Fast Noise

Digital Grain is a general-purpose **pixel-grain engine** available to all four main routes, AV1 / HEVC / x264 / H.264 NVENC. It neither depends on an external Grain Plate nor uses AV1 Film Grain metadata; grain is baked directly into pixels before encoding.

Strength uses a continuous slider:

```text
0.10 – 1.00
```

Default `0.55`. Current measured reference:

| Strength | Appearance |
|---:|---|
| 0.30 | Very subtle |
| 0.40 | Light |
| 0.55 | Medium |
| 0.68 | Approximately the grain presence of HEVC CT35 85% |
| 0.75+ | Noticeable / heavy |

The SDR route uses Fast Noise generation at approximately 1.333× resolution, morphological shaping, a luminance-dependent Mask, then downscales to output resolution. Compared with the early GEQ random-grain reference implementation, measured filter performance at 1080p / 1440p has a significant advantage.

Compatible ordinary SDR HEVC NVENC processing chains use GPU Digital Grain by default. Dynamic noise, morphological shaping, Cubic downscaling, and luminance masking are all composited on GPU, with P010 directly sent to NVENC through Vulkan → CUDA. The expected route is displayed below grain strength, with actual execution determined by runtime logs. PC/TV and missing color tags do not constitute extra eligibility restrictions; existing 8bit intermediate processing and Main10 output policies are retained. HDR, interpolation, hardware decoding, LUT/color correction, and other processing chains not yet integrated continue using the original algorithm.

With HDR Preserve, AV1 / HEVC use a 10-bit luminance-grain route, modifying only the Y plane and keeping U/V chroma unchanged. HDR and SDR strength values need not be strictly visually equivalent; fine-tuning based on the final picture is recommended.

## GPU Film Grain (FGSIM)

GPU Film Grain (FGSIM) is another **pixel-baked** Film Grain route, generating grain with the verified GPU shader / Vulkan / libplacebo workflow.

The main interface continues using the unified **Film Grain Strength** control. Internally, it maps strength to the four verified Light 0.10 / Normal 0.15 / Medium 0.20 / Heavy 0.30 levels instead of exposing three separate algorithms in the interface.

FGSIM and BWDIF Vulkan share the same Vulkan filter device, avoiding repeated filter-device creation.

<a name="像素颗粒强度与四档对比"></a>

## Pixel Grain Strength and Four-Level Comparison

The four-level grain preview automatically selects a random point; segments can also be reselected through the timeline or exact time. Clicking a level applies its grain strength.

Digital Grain, scanned grain files, and FGSIM directly adjust their original algorithms, no longer offering additional relative strength or adding a clean-branch blend in production encoding. Old configuration PIXEL_GRAIN_STRENGTH no longer takes effect.

| Mode | Strength Control | Four-Way Preview |
|---|---|---|
| Digital Grain | 0.10–1.00, increments of 0.01; reference description unchanged | 0.25 / 0.50 / 0.75 / 1.00 |
| Scanned grain file | 10%–100%, 5% increments; directly controls original compositing strength | 25% / 50% / 75% / 100% |
| FGSIM | Light 0.10 / Normal 0.15 / Medium 0.20 / Heavy 0.30 | Four actual presets |

Before task execution, FGSIM checks actual GPU output pixels with the actual shader, prioritizing an available NVIDIA Vulkan device. If the check fails, tries the default device; if both fail, stops and reports the log location. Vulkan device numbers and NVENC device numbers do not correspond; device 0 is no longer directly assumed usable for FGSIM.

Preview runs each level with its actual parameters, without a relative-strength blending approximation. Retains the timeline, random point selection, 1:1 center, original-image comparison, and HDR display conversion. All four scanned grain levels can be applied, accurately returning to the main interface; the slider's 5% increments retain 25% and 75%. Pixel-grain preview accurately decodes the selected time from the original video, uses temporary lossless segments with timestamps reset to zero, and avoids initial black frames caused by keyframe copy trimming. Initial scanned grain strength is 80%; FGSIM still defaults to Medium 0.20. Preview compares only grain, excluding LUT, grading, interpolation, subtitles, and cinematic framing. The actual output HDR policy keeps its original rules.

<a name="av1-颗粒强度与四档对比"></a>

## AV1 Grain Strength and Four-Level Comparison

- AV1 Film Preset, Photon ISO, and Grain Table support `Grain Strength %` using a ten-level 10%–100% slider, default 100%, with automatic saving. Ordinary AV1 encoding and no-reencoding addition/replacement share the same scaling core. Digital Grain, FGSIM, and HEVC/x264/H.264 NVENC use their native individual strength controls above.
- Strength is relative to the current model. If the loaded table itself has already been weakened to 75%, selecting 50% corresponds to approximately 37.5% of the original curve amplitude. Percentages describe parameter amplitude and do not guarantee linear subjective appearance.
- Select an AV1 input, enable grain, select one of the modes above, and click "Preview" in the grain area. Enter the `HH:MM:SS` start time and click "Generate Four Levels" to compare 15%, 40%, 70%, and 100% simultaneously and apply a strength by clicking.
- All four panels use one keyframe sample, the same sampled frames, and seeds from the same model. Clicking the level heading applies that percentage to the main window; closing does not change selection. "View Original" temporarily displays the reference picture with source grain synthesis disabled. "1:1 Center" examines local texture.
- The start point may move earlier according to keyframes, with the actual start shown afterward. Dynamic grain tables are shifted according to actual start and inherited models are resolved. An unparseable table stops with an explicit error. The window displays up to eight interval-sampled frames for texture comparison and cannot be used to assess A/V sync or actual motion cadence.
- This window compares only grain, not LUT, grading, interpolation, or subtitles. HDR uses Hable conversion to SDR for display, and final HDR appearance still needs to be checked at production output. This and "Encoding Preview (default 30 seconds)" before the progress bar are distinct entry points.
- 100% retains original processing. For external Grain Tables below 100%, first scales the selected table's strength curves, then applies grain once, eliminating strength-adjustment-specific model extraction and a second video-stream rewrite. Ordinary encoding, no-reencoding, and four-level preview share table-scaling logic. Built-in presets below 100% also use the complete original table, scaling first and applying once. For Photon ISO below 100%, qualifying ordinary progressive SDR, non-interpolated encoding (grav1synth 0.2.2) generates a model from a small prefix of the actual clean bitstream, scales the small table, then applies it once to the whole video. If small model or dimensions/color context do not match, uses the original route before whole-video apply. Other ISO branches retain original processing. Video pixels are not reencoded because of this process. Small-prefix preparation has fixed overhead, so short videos are not guaranteed to be faster.

<a name="内置预设百分比强度"></a>

## Built-In Preset Percentage Strength
Non-100% built-in film presets use complete original tables matching grav1synth v0.2.2, scaling strength first and applying to video once. Ordinary encoding and no-reencoding addition/replacement share this route. 100% retains the original --preset route. Preset four-level preview directly uses the complete original tables for each level without extracting models; ISO retains original processing. Original tables are compressed and embedded in the program, requiring no additional table files. Upgrading grav1synth or customizing its built-in presets requires checking these tables too. This round's test script compares actual outputs for all 14 presets.

<a name="无色度模型的强度处理"></a>

## Strength Processing for Models Without Chroma

AV1 grain percentage processing accommodates short zero coefficients output by grav1synth inspect for chroma planes without grain, padding only unused chroma zero coefficients while preserving event times, random seeds, and valid AR coefficients. 100% still uses the original route.

<a name="为现有-av1-免重编码添加或替换-film-grain"></a>

## Adding or Replacing Film Grain in Existing AV1 Without Reencoding

When the input list contains only one AV1 file and media probing is complete, select "AV1 No Reencoding · Add/Replace Film Grain" from encoding options. This mode always enables grain and disables bitrate, speed, deinterlacing, LUT, Cinematic, and other features that require reencoding.

Adds Film Grain metadata when absent and replaces it when present. The video stream is never reencoded. Output names use `_ADDED` or `_REPLACED` according to confirmed source grain status, or `_APPLIED` when source status is unconfirmed. Repeated application updates the original grain tag. MKV preserves source audio, subtitles, attachments, data streams, chapters, and metadata as much as possible. MP4 copies compatible tracks or transcodes to AAC according to advanced encoding audio policy (default continues AAC 256 kbps), without retaining subtitles, attachments, or data streams. Failure logs the actual reason and cleans up incomplete output and task temporary files.

<a name="自动快速处理与兼容流程"></a>

### Automatic Fast Processing and Compatibility Workflow

When eligible, grav1synth directly reads source MP4, or MKV/WebM with a single video stream and zero start (MKV or MP4 output), eliminating whole-video IVF extraction. Then uses existing source stream mapping and output muxing. MKV/WebM supports CFR/VFR without applying MP4 sample-table checks. Other inputs first extract IVF, then add/replace grain and mux. `compatibility` means the original workflow was chosen, not task failure.

| Grain Mode | Conditions for Fast Processing |
|---|---|
| Built-in preset | Ordinary MP4, zero video start, uniform frame times and no nonzero composition offset or complex edit lists; or single-video-stream, zero-start MKV/WebM → MKV/MP4 (CFR/VFR) |
| Photon ISO | Meets the timeline conditions above, with dimensions, transfer function, and color range of the first four IVF packets matching source probe results |
| Grain Table | Meets the timeline conditions above, and the table contains only one enabled event starting at zero and covering the whole video |

MKV/WebM with multiple video streams, MP4 VFR, nonzero or unknown starting points, complex edit lists, and dynamic external grain tables retain the compatibility workflow. MP4 trimmed without reencoding may contain preceding video packets not displayed by the player. Even if FFprobe shows zero start, the fast-path conditions are not guaranteed. Trimming the sample again at a keyframe may improve its timeline but can lose opening pictures; forced zero cannot replace a sync check.

ISO first reports "Choose processing route after checking original IVF color conditions". Subsequent `fast` or `compatibility` logs indicate the final route. Missing FFprobe, failed/timed-out checks, or inconsistent color retains the compatibility workflow. Successful checks can be reused within the same FGS run, and are repeated after source file, tool, or probed color information changes, as well as after restarting. No disk cache is added. The first check incurs overhead, so short videos are not guaranteed faster.

<a name="颗粒预览与输出检查"></a>

### Grain Preview and Output Checks

AV1 built-in presets, ISO, and Grain Table four-level preview also support source material with other codecs. First accurately extracts up to 40 frames, retains resolution, and converts them to one temporary AV1 segment shared by all four levels. Prioritizes reuse of detected AV1 NVENC capability; when unsupported, uses libaom-av1 software conversion. AV1 source material retains the original copy route. External tables are offset to actual segment start without modifying the original table. Short-segment encoding is only for grain comparison, does not represent final encoding quality, and excludes main workflow effects such as LUT and interpolation.

In the grain area, left-click "Preview (Right-Click to Switch Mode)" to open comparison preview; right-click to set automatic fast path and comprehensive grain check. Settings are saved to the configuration file.

After opening, the preview generates automatically, with left/right comparing the same frame without grain and with grain synthesized through actual decoding. It displays up to eight sampled images and supports a slider, playback, and 1:1 center cropping. By default, nearly black opening frames are skipped, with the skipped count shown at the bottom; this option can be disabled and preview regenerated. Fully black material is retained with a notice, and load failure displays reasons. HDR preview conversion is for display only and does not change production output HDR policy. Preview reuses FFmpeg / libdav1d with no new Python or VapourSynth dependencies.

Built-in presets, ISO, and static tables default to checking the beginning sequence header; dynamic external grain tables retain complete output checking. Full checking can be enabled via the preview button's context menu when needed. Task logs record durations for each processing stage.

<a name="av1-颗粒烘焙与-h264-上传母版"></a>

## AV1 Grain Baking and H.264 Upload Master

Video platforms typically reencode uploaded files, so AV1 Film Grain metadata is unlikely to be retained. The standalone H.264 NVENC main encoding route can be selected; existing AV1 can also use the standalone grain baking tool described below.

<a name="将已有-av1-的颗粒烘焙为兼容副本"></a>

### Bake Existing AV1 Grain into a Compatible Copy

**AV1 Bake...** beside the input list is a quick transcoding entry point for existing finished AV1 material, compositing existing source AV1 Film Grain into output pixels and converting to HEVC / H.264 MP4. Material without Film Grain metadata can also be transcoded directly, without manufacturing additional grain. Does not call grav1synth to generate models again or apply main-window interpolation, LUT, grading, subtitles, cinematic framing, or other grain-engine settings.

Options are **HEVC NVENC Main10, H.264 NVENC 8-bit, CPU x265 Main10, CPU x264 8-bit**. Each encoder uses independent baking CQ/CRF or VBR parameters with automatic/manual bitrate. NVENC Preset, Multipass, B-frames, B-reference, Lookahead, AQ, and HEVC SFE are displayed/validated according to actual capabilities. x265/x264 advanced items reuse the existing encoding core. x264 baking currently supports only single-pass 8-bit, without incompatible two-pass/High10. Switching encoders and reopening the window retain respective parameters as much as possible.

Supports even-dimension, progressive, 4:2:0 8/10-bit AV1 input. SDR can produce any of the four codecs listed above; **HDR10 AV1 is preserved only to HEVC NVENC / x265 Main10**, without forcing HDR→SDR. Existing PQ, BT.2020, Mastering Display, MaxCLL/MaxFALL in the source are preserved as far as possible, with actual HEVC bitstream checked before committing the result; missing source static information is not fabricated. H.264 8-bit does not offer HDR preservation. Explicit color tags such as ordinary SDR BT.709 are likewise retained; missing tags are not arbitrarily populated.

Software decoding defaults to `libdav1d -filmgrain 1`. Experimental **NVDEC Hardware Decoding** can be checked: each file must pass actual CUDA decoding and short-encoding prechecks, with no silent fallback on failure. HEVC NVENC Main10 supports the CUDA P010 route for 10-bit sources and NV12→P010 conversion of 8-bit sources on GPU through `scale_cuda`. Increasing bit depth from 8-bit to 10-bit does not add source detail or turn SDR into HDR. CPU x265's NVDEC route remains restricted to 10-bit input; H.264 8-bit output does not accept the NVDEC route for a 10-bit source. Grain images from NVDEC and libdav1d should still be compared in continuous playback with the same encoding settings.

Output directory follows global settings. Filename contains `_BAKED_`, the encoder, Main10 (where applicable), CQ/bitrate, and NVDEC (when enabled). Default audio is AAC 256 kbps / stereo / 48 kHz; original audio policy is still applied according to settings. Single/multiple files use main-window queue timing, progress, detailed-record switch, and failure/cancellation cleanup. Encoding writes to a unique temporary file first, commits official output only after successful verification, and does not overwrite existing files. HEVC NVENC first verifies `bf=4`, then prechecks `bf=0` if unsupported; if both fail, stops, never switching to another encoder automatically.

HEVC Main10 requires a player with HEVC 10-bit decoding capability. Windows built-in player may require HEVC extensions; see [Microsoft Support](https://support.microsoft.com/en-us/windows/apps/photos/photos-app-video-editor-error-can-t-view-this-file-type). MP4 `hvc1` does not guarantee support in every browser, TV, or secondary transcoding platform. Where upload-platform support is unconfirmed, prefer H.264 High 8-bit/AAC. HEVC quality and A/V sync at the beginning and end require playback confirmation; lossy output is not expected to be pixel-identical to the source.

H.264 NVENC performs prechecks with actual parameters. When unavailable, suggests choosing x264 and does not silently lower parameters or change encoder. HEVC's B-frame compatibility options are independently verified as described above. x264, x265, and NVENC outputs are all lossy encodes. Correctness of grain synthesis and visual retention after encoding need separate verification.

<a name="av1-颗粒烘焙的自动码率"></a>

## Automatic Bitrate for AV1 Grain Baking

The baking window uses the recommended normal tier according to the selected baking encoder, source resolution, and source frame rate, without using the main-window output frame rate or high-motion option. Automatic mode shows target bitrate (kbps); if targets differ across files, a range is shown. Actual VBR average bitrate may differ from the target.

<a name="如何选择"></a>

## How to Choose

**AV1 + grav1synth**  
Suitable when prioritizing bitrate efficiency, batch processing, and retaining noticeable Film Grain at relatively low bitrates. Film Grain is synthesized by the player during decoding.

**HEVC + Real Scanned Grain**  
Suitable when prioritizing authentic Grain Plate texture, 10-bit main output, and NVENC encoding speed.

**H.264 x264 Grain**  
Suitable when real pixel grain is needed, with a greater emphasis on H.264 platform compatibility and `tune grain` grain retention.

**Digital Grain**  
Suitable when you do not want to prepare a Grain Plate and prefer direct continuous strength control and higher processing speed.

**GPU Film Grain (FGSIM)**  
Suitable when you want to generate grain using a GPU shader route.

Current default:

> **AV1 Main10 + grav1synth Film Grain, output MP4 / AAC 256k.**

When uploading to a video platform that reencodes videos, additionally generate an H.264 / AAC upload master with Grain baked into pixels.
