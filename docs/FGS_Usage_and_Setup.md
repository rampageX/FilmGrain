# Installation, configuration, and workflow

Reference for runtime packages, dependencies, presets, task queues, diagnostics, and building from source.

English · [简体中文](FGS_Usage_and_Setup.zh-CN.md)

[Project home](../README.md) · [Changelog](../CHANGELOG.md)

<a name="下载与包的区别"></a>

## Downloads and package differences

Download `FilmGrain_Studio_v<version>_Stable.zip` from [Releases](https://github.com/rampageX/FilmGrain/releases), extract it, and start the EXE in the root directory. On first run, follow the prompts to specify or install dependencies. Use the checksum information provided on GitHub Release to verify the SHA256 of downloaded files.

Stable does not include development source code, historical Legacy implementations, project screenshots, or a preinstalled complete external dependency environment. It does include `GpuAdvancedPreview/fgs_gpu_preview.exe` and its UCRT64 runtime DLLs, so users do not need to install MSYS2. Keep the development directory separate from the daily-use copy; preserve personal configuration and installed dependencies when upgrading the runtime copy.

When the maintainer runs `release.bat <version>`, Stable and Source archives and their respective SHA256 checksums are generated in the current development directory. Source includes source code, build and release tools, project images, and runtime resources, but not compiled EXEs. The maintainer can obtain complete source matching the official release via the Windows runner's temporary combined Release_and_Source package. Source is not uploaded separately to the Release page. GitHub's own Source code download remains tied to the version tag.

Source and Stable come from the same committed source archive; `SOURCE_BUILD_INFO.txt` records the source commit and SHA256 of corresponding runtime EXEs. `Working_Source_<date-time>.zip` reflects the current disk state for development handoff, including uncommitted changes and new files according to export rules; it is not automatically uploaded as a Release attachment.

<a name="快速开始"></a>

## Quick start

<a name="首次运行与依赖准备"></a>

### First run and dependency preparation

On first launch, the .NET GUI checks configured FFmpeg / ffprobe and grav1synth paths and opens First Run Setup if needed. FFmpeg and ffprobe are required for main encoding; grav1synth is used for AV1 Film Grain. Existing programs may be specified, or downloaded within the FGS copy: FFmpeg uses the Full build from gyan.dev, and grav1synth uses the complete file directory from the [Windows revised release](https://github.com/rampageX/grav1synth/releases/latest). New tools are installed under `_Dependencies` in FGS root by default. If FFmpeg is found on system PATH, the user decides whether to use it.

OpenSVPFlow is an optional interpolation feature, with default target frame rate 60 and support for absolute frame rates or multipliers. It requires Python 3.12+, VapourSynth and plugins. Installation uses Python within FGS by default and only tries existing system Python if Use System Python is checked. The virtual environment is in `_OpenSVPFlow\.venv`; VapourSynth Python path configuration is stored in `_OpenSVPFlow\_UserConfig`. If interpolation is enabled but the environment is missing, .NET prompts opening settings. Grain Plate and LUT are user-supplied material directories and need not be installed on first run. The two `[?]` buttons in Configuration link to corresponding entries on the project home page; see [Scanned Grain Plate](FGS_Grain.md#hevc真实扫描-grain-plate) and [LUT Gallery](FGS_Video_Processing.md#lut-gallery-与-film-look) respectively.

Downloads and updates use shared network proxy settings: system proxy, custom HTTP proxy, or direct connection. .NET directly performs first-run installation while retaining download verification, private Python environment, and existing plugin protection. `--setup-test=missing` only simulates missing dependencies during first scan, uses a separate temporary configuration, and allows testing path specification and UI without installing anything in that mode. Normal startup continues using root `FilmGrain_Config.ini`; after setup completion, core tool paths are still checked quickly and invalid paths cause setup prompts to recur. Time-consuming hardware capability checks reuse valid cache; ordinary replacement of main EXE does not invalidate cache. Changes to GPU/driver, tools and DLLs/plugins, related probing rules or configuration refresh the applicable scope; manual forced probing remains available. Successfully updated detection rules are written back to cache without repeated execution. Do not proactively clear hardware cache when upgrading. .NET executes only the current native implementation, explaining actual reasons and stopping for unsupported combinations, input errors, incomplete probes, insufficient dependencies, and preparation exceptions.

<a name="gui-图形界面"></a>

### GUI

Start root `FilmGrain_Studio.exe` (Classic) or `FilmGrain_Studio_Compact.exe` (Compact). They share configuration and resources, with independently remembered main window position and size.

Drop one or more videos onto the EXE, or pass files through a shortcut/command line. Relative paths resolve against the startup working directory, preserving first occurrence of duplicate inputs. Startup only imports the list and does not automatically begin encoding. Keep the entire application directory intact, not just the EXE.

After local build from the Source package, `dotnet\build\FilmGrain_Studio_NET_Preview.exe` is identical in content to root Classic EXE. Stable ZIP provides two entry points at root, Classic and Compact.

Launching a duplicate GUI prompts switching to existing window. Root EXE, compatibility EXE, and copies in different directories share the single-instance limit within the same Windows session; internal detection subprocesses are unaffected.

Basic workflow:

1. Add or drop one or more videos.
2. Select AV1, HEVC, or H264 encoding family; check CPU to use SVT-AV1-Tritium, x265, or x264. Choose grain method independently below.
3. Enable or disable Enable Grain as desired and set output container, bitrate, output frame rate, and deinterlacing method.
4. Enable Cinematic Style, LUT, subtitles, OpenSVPFlow / FRUC Vulkan, HDR processing, etc. as required.
5. Click Start Encoding. Right-click Start Encoding or open Advanced → Other to configure MP4 web playback optimization (faststart): disabled by default and remembered globally; adds `-movflags +faststart` only to completed MP4 output for progressive web playback, though large files incur additional muxing I/O time. MKV unaffected.
6. Monitor current stage, progress, `fps`, `speed`, `ETA`, and full logs in task area; Task Log is saved separately for single-task troubleshooting.

Long filenames in file list are truncated with `...` in the middle according to actual column width, retaining the beginning and more of the ending so versions/extensions are easier to distinguish. Widening the window/column reveals more text automatically. Full filename, sort key, and complete path remain; hovering still shows original full-path tooltip.

GUI output defaults to source video directory; a unified custom output directory is available in Configuration at upper right. Existing same-name output is skipped rather than overwritten directly.

Log window focuses on stages, results, warnings, and failures. Long successful hardware FFmpeg diagnostics, parameter dumps, and per-line progress no longer flood display. Original content continues in complete Session / Task log files; task status area still displays progress, fps, speed, and ETA. Unknown diagnostics are not indiscriminately hidden.

FGS runtime logs live in root `Logs`. Left-click Log Directory in main UI to open it, right-click to clean FGS-generated `FGS_*.log` only. The `Logs` directory and its other files are never deleted. Configuration's Log Entry Limit controls auto retention, default `100`, range `0–10000`, with `0` unlimited. Creating new Session / Task log automatically removes older logs beyond limit.

Full Session log retains version, complete log path, and GPU name; capability status and failure reasons remain available through original capability area and full log. FRUC startup probe details go to full Session log; actual status and failures are available in interpolation dropdown and status bar tooltip. Stage and total elapsed time remain in log toolbar with four independent log buttons.

Restore Defaults on each Advanced Settings page is to the left of OK, resets only the current page, and saves on confirmation; interpolation descriptions use control/label tooltips, and plugin update button appears only on Interpolation page.

<a name="预览编码先处理一小段"></a>

### Preview encoding: process a short clip first

The Preview Encoding checkbox is located near the bottom of main window before progress bar. Once checked, configure:

| Item | Input | Default |
| --- | --- | --- |
| Start | Editable `HH:MM:SS`, e.g. `01:33:20` | `00:00:00` |
| Duration | Positive integer seconds, range 1–86400 | `30` seconds |

Then click existing Start Encoding button. AV1, HEVC, x264, and H.264 NVENC first share a keyframe-aligned stream-copy cut, then run currently selected processing. Start time is not fixed. Actual clip start and duration may differ due to keyframes, container index, and timestamps rather than being forced exact through re-encoding or precise-frame cutting.

Output name contains `_PREVIEW_HHMMSS_Ns`, with `Ns` indicating requested seconds, not a guarantee that final duration is precisely equal. Output location follows current configuration. Temporary cut clip is cleaned after success, failure, or cancellation; unchecked processes entire source. Parameters remain in current window only, not saved in formal presets. Multi-file queue uses same time settings per file and prevents preparation if any input's duration is exceeded.

External subtitle timing offset is calibrated to actual first copied video packet; embedded subtitles are cut along with source streams. This function validates current processing effect and is separate from grain comparison and live color correction preview.

<a name="高级设置快捷入口"></a>

### Advanced Settings shortcuts

| Main UI location | Arrow opens |
| --- | --- |
| HDR input processing workflow information | Independent compact HDR settings window |
| AV1 / HEVC / H264 speed and quality | Independent advanced compact window for current encoding method, showing current NVENC or CPU settings only |
| Interpolation | Compact window for current interpolation method; two OpenSVP modes share parameters; NVEncC FRUC indicates no independent advanced parameters |
| Enabled Cinematic Style | Opens visual cropping window configured with original 2.39:1 letterboxing |

Right-click LUT Workshop button to toggle Large Interface; takes effect on reopening workshop window.

<a name="预设配置系统"></a>

### Preset system

When a legacy v1 preset lacks the subsequently added NVEncC AI quality field, fill medium in the loaded copy without rewriting original file; retain existing quality value.

Select preset on same row as Independent Settings to apply instantly. Left-click Preset Manager to open manager; right-click to choose five quick presets. Browsing manager list does not alter current configuration; click Apply to take effect. Unified mode applies to unified settings; independent mode targets explicitly selected files. Shift range-select and Ctrl multi-select allow batch applying same preset.

- **Simple preset**: main UI processing workflow, HDR/audio policy, crop dimensions, color correction, and subtitle style; excludes advanced encoding/interpolation tuning. Omitted advanced parameters retain current values, so different advanced settings may produce different output.
- **Complete preset**: adds advanced encoding, CQ limit, interpolation tuning, tone mapping, etc.; excludes tool paths, material library roots, output/temp directories, machine capabilities, UI preferences, and preview encode range.
- Supports create, update/save, save as, rename/description, delete, import/export, and five quick bindings. Bindings use stable IDs and remain valid after rename.
- Unified mode can save current unified config from manager or queue right-click without enabling independent config. Independent mode saves the explicitly selected file's configuration.
- In independent mode, right-click a single source file to copy full processing configuration, then Shift/Ctrl multi-select targets to paste in batch. Menu displays target count, manager lists target files; save/update preset still requires single selected source. Simple presets separately preserve omitted advanced parameters of each target; config changes only after validation of entire batch. Actual subtitle files/tracks belong to the target video and are not copied across videos. Presets save subtitle policy Off, Auto Match, or Keep Target Binding for specified subtitles, and save style.
- LUT, grain tables, and scanned grain store relative library references; external resources explicitly store external file references. Missing resources are identified and may be relocated; once relocated, update preset from current config.
- `Presets/Initial` contains only five bundled starter presets; personal presets saved in application directory `Presets\User/*.fgspreset.json`, five quick bindings in `Presets\User/quick.json`. Share via manager export, without copying entire INI. Back up `Presets\User` yourself.
- Details show only active parameters of current encoder and algorithm; disabled items display Off only, while standby settings remain in preset. Missing resources or compatibility problems indicated separately.
- Initial presets are copied to local preset directory upon first use; later upgrades do not overwrite user changes or deletions. Full descriptions and parameters available in manager's right detail box. Hover tooltips in quick menu and main selector show only main workflow and necessary issues. Manager list does not show duplicate hover tips.

<a name="net-执行范围与多文件队列"></a>

### .NET execution scope and multi-file queue

AV1, HEVC, x264, H.264 NVENC share .NET serial queue. Each input is separately probed/prepared and checked for Native support, then executed with frozen task parameters; preprocessing state from a previous item does not carry over. Queue displays current file number, actual phase, progress, and final result. Failure or cancellation stops later items, retaining successful outputs; while cancelling, progress is not subsequently changed to success.

Shared preprocessing handles FRUC, OpenSVPFlow, HDR-to-SDR, timeline, and working files according to actual path. Each encoder retains its own final muxing and verification responsibilities. Logs show actual native execution phases; success is displayed only after final verification completes.

Shared auxiliary functionality across four paths includes hardware capability detection, LUT Gallery and preview, reference image and index sync, Grain Plate MOV scanning, first-run dependency installation, OpenSVPFlow plugin update, and FGSIM texture/hook preparation. These entries execute in native .NET implementation.

Native chooses HDR preservation or SDR conversion based on current processing combination. Interlaced HDR/HLG passes through tested BWDIF CUDA, BWDIF Vulkan, and W3FDIF paths. Interlaced input with any interpolator enabled automatically skips interpolation and uses selected deinterlacer to output 2x field rate. Progressive 10-bit BT.2020/PQ OpenSVPFlow high-bit-depth path validated; HLG uses the same high-bit-depth sampling path, with the user reporting GPU16 and CPU10 passed actual tests after DLL update (other formats still require individual validation). H.264/x264, CPU FGSIM, SDR-only NVEncC interpolation, and incompatible SVP formats convert to SDR under AUTO. Explicit Preserve HDR rejects incompatible combinations, indicating specific reason without changing output policy. Hardware/dependency shortages and other genuine preparation failures still report explicit errors and do not try BAT.

AV1 no-re-encode grain addition/replacement is available only for a confirmed single AV1 file; in independent settings, judge currently single-selected file. HEVC/H.264, unready media info, no selection, or multiple selections do not offer the option. Existing inapplicable queue requests stop before launch with notification rather than performing ordinary re-encoding.

AV1 no-re-encode grain addition/replacement uses a standalone .NET video stream-copy workflow. Legacy GUI/CLI remain in Source package Legacy directory, independent of root EXE and excluded from Stable runtime package. Source includes `dotnet\` C# source and `build_NET_Preview.bat`; Windows builds update EXEs in both locations. Runtime resources and actual algorithm dependencies should retain original locations.

<a name="队列耗时与完成记录"></a>

### Queue timing and completion records

Above task log, elapsed time covers entire queue including preparation after starting, switching files, and finalization; it does not reset when changing files. Retained after completion/cancellation, starts anew next run. Elapsed time in live encoding panel applies to current file; task log additionally records last item and total queue times.

**Show detailed record after queue completes** below file list is off by default and uses state at Start click. If enabled, a separate record window is shown on normal completion or termination due to failure, not on deliberate cancellation. Records include each input/output, status, processing items, actual execution phases, completion time, and per-item elapsed. Summarize total queue elapsed, counts of successes/failures/cancellations/unexecuted tasks, and total size of successful outputs; incomplete outputs listed as target only, not successful files.

Unified mode workflow appears together at end of record; identical workflows merged, workflows differing by source labelled with corresponding queue indexes. Independent mode shows each item's own workflow. Processing items come from task settings, execution stages recorded in actual running order.

The default 16:9 window follows theme, is read-only, and has no scrollbar; browse with mouse wheel, arrows, or Page Up / Page Down. Copy Record centered at bottom copies all text; Close/Esc closes. Ctrl+A/Ctrl+C also supported. Window content is fixed to this task and does not follow later settings changes.

Full-path hover tooltip in file list may still occasionally fail to display; deferred for later.

<a name="从命令行导入视频"></a>

### Import videos from command line

```bat
FilmGrain_Studio.exe "D:\Videos\sample.mp4"
```

Argument only imports into GUI input list, without automatically encoding. Old interactive CLI, Bridge BAT, and legacy parameter compatibility entries are not currently provided.

<a name="输入文件与媒体信息"></a>

## Input files and media information

Media information cache checks metadata such as path, length, last-write time, plus FFprobe configuration. If file at same path is replaced or probing tool changes, old info is no longer used in task preparation. If input changes before task execution, program stops and prompts re-probing. Reselect video and prepare task again, retaining original user parameters. If an open preview window reports input change, close it, reselect video, and reopen.

<a name="多语言界面"></a>

## Multilingual interface

GUI uses standalone language resource files:

```text
Lang\zh-CN.ini
Lang\en-US.ini
```

Where:

- `zh-CN.ini`: Simplified Chinese, also fallback for missing translations;
- `en-US.ini`: English;

Select UI language at upper right. Save and reopen Film Grain Studio to take effect.

Localization affects GUI display text only, not:

- native task execution decisions;
- internal encoder IDs;
- bitrate modes;
- configuration protocol;
- output naming.

Simplified Chinese retains original main-window layout; English uses wider default/minimum window width to prevent longer English text from compressing right-side controls. Future languages may define suitable window widths in their language files too.

<a name="自动选择界面语言"></a>

## Automatic UI language selection

Language dropdown offers Auto, Chinese, and English, applied after save and reopen. New configs default to AUTO based on current Windows display language (Chinese for Chinese systems, otherwise English), not locale formatting or keyboard language. Existing manual settings preserved. Chinese logs use Microsoft YaHei UI 9 pt and English logs use Consolas 9 pt; external tools' original logs remain unchanged.

<a name="界面主题"></a>

## UI theme

Advanced Settings pages prepare theme background, destination page controls/layout before display and use background buffering; shortcut entries open corresponding page directly.

In-app confirmations, information, warnings, and errors use unified dark dialog boxes. Width is 400 logical pixels, DPI-scaled; height increases with text, buttons centered as a group. Text and dialog share background. Messages taller than available screen height use dark scrollbars with selection and Ctrl+C support. File and directory pickers still use system windows.

Ordinary settings windows and advanced shortcuts use unified child-control compositing and background buffering. Lists, logs, and picture previews retain independent updates; only suitable operation areas use local buffering.

Program confirmations, information, warning, and error dialogs use unified dark windows, existing themed controls, and FGS icon. Button semantics, default focus, and return results retain original invocation. Long content scrolls; Ctrl+C copies title and message. File/folder pickers use native Windows windows.

Click sun/moon in status bar to switch light/dark and pin manual selection; right-click to select Follow System / Light / Dark, with menu showing current mode and tooltip showing active theme. Selection auto-saved; fresh launch without config defaults to Windows app theme; upgrade retains previous light/dark selection and other personal parameters.

When following system, read default Windows app mode at startup and respond to system changes while running; manual selection ignores system changes. System read failure uses light; listener failure retains startup result. Resetting paths/encoding parameters does not change theme; to restore theme default, right-click Follow System.

Unified theme covers main UI, network proxy, AV1 grain baking, path configuration, Advanced Settings, dependency wizard, utility tasks, subtitle settings, grain preview, cropping, color correction, and LUT Gallery. Open and subsequently opened app windows and right-click menus update with theme; all forms use FGS icon. Videos, thumbnails, grain textures, and subtitle color patches retain actual content.

Tooltips follow current window light/dark theme; long text wraps with limited width. Main window, settings, subtitles, LUT Gallery, resource monitor, toolbar, file list, and bottom hardware labels share tooltip painting. Tooltip displays near mouse and adjusts within current monitor working area near edges; includes Lookahead and OpenSVPFlow tuning presets in Advanced Settings.

System file, color, font and message dialogs, system menus, and title bars use Windows own appearance; some native control borders/focus display depend on Windows version. Full logs open through system association and external app appearance is its own.

Main UI percentage grain strength begins at 15%, step 5%; four-level comparison uses 15% / 40% / 70% / 100%, selected value synchronized unchanged. FGSIM retains named levels. Preview duration offers 30/60/120 seconds or manual integer 1–86400. File columns fit window, full paths available on hover. Log wraps automatically and retains vertical scrolling.

<a name="环境与统一路径配置"></a>

## Environment and unified path configuration

External paths are stored together in root:

```text
FilmGrain_Config.ini
```

**Configuration** at upper right in GUI allows modification and saving. Current GUI, native tasks, and actual auxiliary features read the same configuration.

FilmGrain_Config.ini is also FGS's sole user-customized config file; a separate language preferences file is no longer used. Besides paths to external tools, it saves temporary/output directory policies, current GUI language, LUT Gallery Intelligent Filtering state, all configurable Advanced Settings items, and color correction parameters. Advanced Settings interface has seven pages: AV1, HEVC, H264, Interpolation, HDR, Audio, and Other. Restore Defaults on each page affects only that page. Custom framing is set on Preprocessing → Crop; color correction window size on right-click of Color Correction button.

Main configuration groups:

- [Paths]: FFmpeg, grav1synth, Grain, LUT paths, and temporary/output directory modes and custom paths;
- [General]: GUI language, unified network proxy, log limit, global grain toggle GRAIN_ENABLED;
- [LUTGallery]: intelligent filtering state;
- [Advanced.RateControl]: independent VBR/CQ modes, manual CQ value, automatic recommendation toggle, and optional CQ bitrate cap for three NVENC encoders;
- [Advanced.Encoding]: H.264 High10, x264 Preset / VBR mode, HEVC Spatial AQ / Temporal AQ;
- [Advanced.Interpolation]: interpolation target FPS / multiplier, FRUC perf / grid, SmoothFps Algo, Analyse Profile, Artifact Mask Area;
- [Advanced.HDR]: HDR input treatment, Tone Mapping;
- [Advanced.Other]: Cinematic Style custom framing, 1280×700 large color adjustment interface;
- [ColorCorrection]: enabled state, contrast, brightness, saturation, Gamma, and monochrome.

When upgrading older versions, if old Lang\FilmGrain_Language.ini is detected, language choice is automatically migrated to FilmGrain_Config.ini at startup.

Defaults:

```text
GPU: NVIDIA GPU auto-detection
FFmpeg directory: E:\EnCoder\FFMpeg\x64\bin
grav1synth: E:\EnCoder\FFMpeg\grav1synth\grav1synth.exe
HEVC Grain library: D:\Film_Grain
LUT root directory: E:\Adobe Portable\LUTs
Temporary directory: current video directory; system temp or custom directory optional
Output directory: current video directory; custom directory optional
```

In Configuration:

- `[?]` beside Grain and LUT path labels opens relevant project README instructions in default system browser;
- FFmpeg / FFprobe display versions;
- grav1synth displays version;
- Grain root directory counts MOV grain files, using selected MOV directly;
- LUT root directory counts `.cube` LUTs and Gallery previews;
- Temporary/output directories separately check directory creation, write permission and available space;
- Detect immediately after browsing;
- After manual entry, click `↻` to detect again;
- On save, do not repeat lengthy scanning.

`FilmGrain_Config.ini` uses UTF-8 without BOM and is read/written by current .NET config layer, supporting paths with Chinese, spaces, and special characters.

<a name="临时目录与输出目录"></a>

#### Temporary and output directories

Film Grain Studio supports independent configuration of runtime temporary file location and final output location.

Temporary directory may be source video directory, system temporary directory, or a custom directory. For system or custom temporary directories, intermediate files go into `FilmGrain_Studio` subdirectory at selected location.

Final output still defaults to the source video directory; a custom output directory can also be specified.

Related settings are uniformly saved in root `FilmGrain_Config.ini`, shared by current native tasks, and applied to AV1, HEVC, x264, H.264 NVENC, and AV1 no-re-encode grain addition/replacement.

Before task starts, check directory validity, writability, and available space. Batch jobs check space according to estimated total output requirements.


Before starting, FGS independently estimates temporary and output space according to input size and actual processing path, reserving additional safety margin. Batch tasks aggregate or take peak space usage per target disk; if potential shortage detected, prompt before proceeding for user decision.

<a name="grav1synth-022"></a>

### grav1synth 0.2.2+

AV1 Film Grain metadata processing uses **grav1synth 0.2.2 or later**; ordinary AV1 encoding/SFE with grain disabled does not require grain-only grav1synth. 0.2.2 fixes standalone `OBU_FRAME_HEADER / OBU_TILE_GROUP` compatibility in NVENC Split Frame Encoding output.

Download latest:

[rampageX / grav1synth Releases](https://github.com/rampageX/grav1synth/releases/latest)

<a name="可选-rife-运行环境"></a>

## Optional RIFE runtime environment

RIFE AI · HDR is an optional TensorRT engine; Advanced Settings offers 9 FP16 models (default 4.6). RTX 4080 / SM89 and T600 / SM75 have completed representative actual testing. Online download/installation, offline installation, validation, and repair automatically select TensorRT 10.14.1.48 matching the architecture. Original AiFrameGenerator v1.0.2 portable ZIP and NVIDIA runtime are not redistributed with the package. Installed environment reused if verification passes; use Repair when upgrading old Worker. For special GPU filters, configure verified Special FFmpeg Master/Nightly separately; Stable FFmpeg retains official build. T600 does not support AV1 hardware decoding/encoding; Direct still requires CFR and 1:1 SAR; other GPU architectures and arbitrary VFR await validation. See dotnet/RifeWorker/RIFE_DISTRIBUTION.md for details.

<a name="插帧工作空间预检"></a>

## Interpolation workspace preflight

Since v5.0.92, **workspace preflight** recognizes full-length FFV1 work files actually required by execution plan. AV1 direct paths such as FRUC Vulkan, OpenSVPFlow Y4M, and NVEncC AI NUT no longer reserve extra full-length FFV1 for "AV1 + interpolation". Fallback paths requiring FFV1 continue accounting for actual plan. Retain output, grain/preview cache, safety reserve, multi-file queue peak temp space/cumulative output. Upstream OpenSVPFlow HDR 59.94→60 and NVEncC FRUC raw EOF anomalies are outside R05 changes.

<a name="硬件能力自动探测"></a>

## Automatic hardware capability detection

.NET GUI directly runs controlled short encoding, device, and subprocess probes.

Determine true capabilities of current GPU, NVIDIA driver, and FFmpeg via small actual encode tests rather than hard-coding parameters based on GPU model.

| Capability | Automatic handling |
|---|---|
| AV1 / HEVC / H.264 NVENC + x264 Grain | Actually validate encoding path; disable relevant choices or explicitly stop if unavailable |
| Main10 / High10 | Validate AV1/HEVC 10-bit, x264 High10, and 10→8-bit dither |
| B-frame / B-reference | Do not pass associated parameters if unsupported |
| Spatial AQ / Temporal AQ | Probe independently and enable according to capability |
| Lookahead / Multipass | Select according to actual fullres/qres support |
| NVDEC CUDA / Vulkan | Enable only after actual route passes |
| AV1 UHQ | Display only when `-tune uhq` micro-encode succeeds |
| AV1 / HEVC SFE | Independently detect respective encoder engine counts and preflight `-split_encode_mode N`; not offered for H.264 |
| FRUC Vulkan | Independently check actual FFmpeg filter, Vulkan optical flow execution, and current perf/grid; explain reasons if unavailable |
| OpenSVPFlow GPU/OpenCL | Enable only after local VSPipe, plugins, and GPU/OpenCL smoke test pass |

Detection results are cached at:

```text
Utils\_HardwareCaps_NET.json (.NET)
```

GPU, driver, FFmpeg, related dependencies or probe-rule changes trigger redetection. Reuse cache when signature matches; FRUC independently rechecked. Manual redetection available, delayed while tasks run. Current two .NET EXE paths participate in cache signature; switching root/build entrance may trigger redetection, not indicating actual hardware capability cleared.

.NET bottom status bar uses independent green check / red cross for encoding and interpolation capabilities; full version, driver, cache status and unavailable reasons available in hover tooltip.

<a name="ffmpeg-与-nvidia-驱动"></a>

## FFmpeg and NVIDIA drivers

Current validated environment:

```text
NVIDIA Driver 617.14
FFmpeg Stable 9.1.git-FGS (rampageX/FFmpeg Windows x64 static)
```

Default FFmpeg / FFprobe directory:

```text
E:\EnCoder\FFMpeg\x64\bin
```

Project does not decide feature switches directly from fixed GPU model or NVENC API version; actual capabilities remain determined by startup micro-encode tests. Minimum driver requirements depend on NVENC API / `nv-codec-headers` used by current FFmpeg build.

Replacing GPU, updating NVIDIA driver, or replacing FFmpeg automatically invalidates capability cache and triggers redetection.

On mixed-GPU machines, Vulkan device indices are not equivalent to NVENC/CUDA indices. FGS uniformly selects Vulkan processing device by NVIDIA GPU name identified through existing detection, sharing policy among related capability checks and encoding/preview; discrete GPU initialization failure does not cause fallback to integrated GPU. Task log `[GPU] requested Vulkan adapter=...` records requested device; FFmpeg verbose report `Using device:` verifies actual one.

Bottom displays only NVENC capability and capabilities that can expand FGS after installing/replacing components, in order `H.264 / HEVC / AV1 / AV1-UHQ | FRUC / SVP-GPU | SVT-AV1`. Groups divided by separators, no category headings; hover to inspect dependencies and unavailability reasons. SVT-AV1 checks specialized 10-bit SVT build and parameters needed by this project, without promising HDR metadata preservation. Ordinary x264/High10 no longer occupy bottom space or perform five x264 capability tests at startup. High10 advanced option still verified before actual use; software encoding is not disabled by stale hardware cache.


For manual checks, use:

```bat
ffmpeg -hide_banner -encoders | findstr /i "hevc_nvenc av1_nvenc"
ffmpeg -hide_banner -filters  | findstr /i "blend_vulkan scale_vulkan bwdif bwdif_vulkan bwdif_cuda w3fdif"
ffmpeg -hide_banner -hwaccels | findstr /i "cuda vulkan"
ffmpeg -hide_banner -h decoder=libdav1d
```

After updating driver or FFmpeg, retest at least:

- HEVC / AV1 Main10;
- 29.97i → 59.94p, 25i → 50p;
- Vulkan Grain compositing;
- Duration and A/V sync after 23.976 / 24 fps conversion;
- MP4 / MKV audio, subtitles, attachments, and chapter behavior;
- AV1 final `grav1synth inspect`;
- Actual encoding speed.

Do not overwrite grav1synth directory with DLLs from external FFmpeg directory; their runtime dependencies should remain separate.

<a name="特殊版-ffmpeg-能力检测"></a>

## Special FFmpeg capability detection

Main FFmpeg configuration displays `fruc_vulkan` capability; FRUC status-bar probe and actual encoding both use main FFmpeg. Special FFmpeg refresh shows actually detected SVT-AV1-Tritium or SVT-AV1-HDR, automatic grain status, Host Copy micro-device initialization, and presence of rife_gpu and fgs_hdr_static filters. overlay_vulkan timestamp fix requires actual timeline verification; filter presence is not fix evidence. Special SVT detection uses 64×64 single-frame 10-bit micro-encode, hbd-mds=1 / tune=6, result cached with tool signature; after Tritium detection, separately probe automatic grain with film-grain=-1 micro-encode without altering encoding settings. Click FFmpeg on status bar to view actual active Stable and Special paths/versions, GPU and driver. Click NVEncC to see FRUC, AI, TrueHDR capabilities and tool details. Double-click either label to refresh corresponding info specifically.

<a name="当前默认设置"></a>

## Current default settings

| Item | Default |
|---|---|
| Encoding and Grain method | AV1 Main10 + grav1synth; select supported NVENC or CPU·SVT |
| Enable Grain | Enabled; also enabled if old INI lacks GRAIN_ENABLED |
| Output container | MP4 |
| Audio | Default AAC 256 kbps, adjustable in advanced encoding |
| Speed mode | FAST: p5 / qres multipass / lookahead 16 |
| Cinematic Style | Off |
| Deinterlacing | Auto; BWDIF CUDA |
| Output frame rate | Keep source frame rate; automatic interlaced deinterlacing uses Field-rate ×2 |
| Interpolation | Off; default target 60 fps, valid frame rate or multiplier configurable |
| GPU | Auto-detect |
| LUT | Off |
| AV1 Grain | Film Preset |
| AV1 Film Preset | Classic35 / Fujifilm Eterna 250D |
| Video bitrate | Auto-recommend and directly display |
| High Motion | Off |
| x264 Preset | Faster |
| x264 bitrate mode | VBR single-pass |
| H.264 High10 | Off |
| UI language | Auto, follows Windows display language |
| Log entry limit | 100; `0` unlimited |

<a name="文件队列设置模式"></a>

## File queue settings modes

File area provides Independent Settings checkbox, unchecked by default at startup, i.e. unified settings mode. Unified mode uses current settings for all listed files; in independent mode select one file to edit in existing main UI/advanced windows, preserving its settings when switching. Multi-select is for applying presets or pasting config in batch, not automatically broadcasting manual main-UI edits to all selected files. Switching to unified mode does not delete existing independent configs; re-entering independent mode restores them.

On initial entry into independent mode and for newly added files, create independent copy from unified settings at mode entry. When first manually selecting a file not yet configured, inherit previous file's current workflow. Returning to a configured file restores own config; explicit preset or pasted config retained. Tool paths, output/temp directories, theme, proxy, and hardware capabilities remain application-global. File queue and independent settings retained only in current session. Starting freezes this round's configuration and processes list order.

File list displays name, size and status (Waiting, Processing, Finished, Failed, Cancelled, or Not Executed); full path remains accessible by hover tooltip. After starting, automatically select/scroll to processing file and follow next item after completion.

Preview Encoding / Start / Duration at bottom are common settings for current main window. Retain values when switching files, switching unified/independent mode, or auto-selecting next queue item; changed only by active editing. At start, freeze these values into current task.

<a name="批量队列的媒体信息读取"></a>

## Media information reading in batch queues

After adding multiple files, FGS reads media information sequentially in background according to queue order. Selecting single/multiple files only updates UI, does not cancel reading of other files; reuse completed results with unchanged file identity. Changing main FFmpeg or input invalidates existing results.

Before encoding, inspect unfinished queued files this round. If files still being read, UI shows remaining count, without freezing incomplete per-file config; click Start again when ready. Actual read failures are summarized; retry by removing and re-adding affected files. Normal/independent queues share this readiness check. Log `[Media probe] start/complete` checks actual read count without additional encoding or hardware detection.

<a name="独立模式连续设置"></a>

### Continuous configuration in independent mode

First selection of file not yet independently configured inherits current file's processing workflow, allowing consecutive edits of only one or two items. Selecting previously configured file restores own settings; explicit preset/pasted configs also retained. Subtitle binding belongs to target file, preview switch/start/duration stay shared. Queue files never selected retain original default config; inheritance only occurs on manual selection.

<a name="队列失败续跑与重新处理"></a>

## Queue failures, resumption, and reprocessing

Advanced → Other → **Skip failed files in queue**: disabled by default. When enabled, execution failure keeps Failed status and proceeds to next item. This option applies to whole queue, frozen on Start and not following per-file configs or preset changes. User cancellation always stops entire queue. If any failures occur, final result still reports failure, with per-item results retained in log. Pre-start config, media info, and space checks must still pass.

On another Start, skip files completed in current list and retry failed, cancelled, and unexecuted items in original list order. After removing failed items, continue remaining directly. Completion status persists until reset, removal, or list clear, but not across application restart. To redo a file, select it and right-click Reset Status to restore Waiting, then click Start. Supports single/multi-selection and unified/independent modes; resets only selected queue status, not config, presets, subtitle bindings, crop, preview range, or generated files. Cannot reset during queue run. Configuration changes alone do not automatically redo completed files.

<a name="系统与编码监控"></a>

## System and encoding monitoring

Right side of main UI divided into Encoding Settings and Runtime Monitor tabs; left file list, media info, and bottom encoding operations always shared. Automatically switch to Runtime Monitor when first task passes preflight and runs; no switch on preflight refusal/cancellation. Switch tabs anytime while running; subsequent queue items do not force return. Window size unchanged. Original border preview sits below encoding/framing, scaled proportionally within available height.

Runtime Monitor left side shows whole-system CPU, GPU, physical memory, and dedicated VRAM. CPU prefers Processor Utility definition matching Task Manager; fallback to time-used definition if unavailable. GPU prefers Windows busiest-engine utilization for current monitored adapter; hover to see device name and statistics source; `GPU*` indicates fallback to NVIDIA NVML measurement, which may differ from Task Manager. Physical engines listed dynamically from Windows GPU Engine counters, summing process usage for same engine; engines lacking valid samples display "—".

Right side of Runtime Monitor provides live encoding monitoring with task log spanning both columns below, supporting wheel, arrows, and page keys (Compact retains no scrollbar): target CQ/CRF/VBR, encoder feedback Q, FPS, Speed, ETA, video position, encoding output size, and current file elapsed. Feedback Q differs semantically from configured CQ; displays "—" without valid feedback. Green curve indicates interval bitrate calculated from output bytes and video-time differences, keeping last 240 samples. Bitrate comes solely from final encoding process, excluding intermediate rendering, analysis passes, interpolation producers, and other helpers. Ordinary FFmpeg path reports muxed bitrate (affected by audio, container, write buffering), SVT pure video packets, RIFE Direct video stream, and video enhancement NVEncC video bitrate estimate. No valid feedback or stream-copy only displays "—"; grain injection/remuxing and completed tasks retain prior encoding curve. Time or counter reset starts sampling anew. Encoding Output is size of encoding-stage output, potentially different from final size.

<a name="任务栏处理进度"></a>

## Taskbar processing progress

Taskbar icon synchronizes main UI progress: scrolling animation without definite percentage, progress bar once progress known. Multi-file uses existing total queue progress in both unified/independent modes. Clear after completion, failure, cancellation, or launch failure. Visible when minimized, without increasing media probes or altering encoding workflow.

Task log displays FGS's own preparation, file switches, stages, progress, and success/failure/cancellation. Add a line on stage changes; update current total progress, FPS, Speed, and ETA in place (at most once per second). Blue for processing, yellow for high CPU overhead warning or cancellation, green for success, red for failure; previous stages use lower-contrast colors. Copy/Clear operates only on visible stage records; full log button opens untrimmed original logs. Live encoding monitor on right, taskbar progress, disk Session/Task logs, and encoding workflow unchanged.

<a name="已知限制"></a>

## Known limitations

- Current app targets Windows / .NET Framework WinForms;
- HEVC/AV1 NVENC requires NVIDIA GPU; x264 uses CPU. Actual CUDA/Vulkan/interpolation capability checked separately according to selected feature; AV1, UHQ, B-frame, AQ, and NVDEC depend on GPU, driver, and FFmpeg combination;
- HEVC / H.264 scanned Grain increases encoding load and bitrate requirements;
- H.264 x264 Grain uses CPU encoding; Medium/Slow or 2-Pass significantly increases elapsed time;
- AV1 Film Grain display depends on correct Film Grain Synthesis implementation by player and decoder;
- Some platforms/transcoding software remove AV1 Film Grain metadata;
- MP4 compatibility mode does not retain subtitles, attachments, and data streams;
- Enabling LUT may switch some chains to software filters and reduce speed;
- Automatic deinterlacing relies on FFprobe `field_order`; anomalously tagged media requires manual confirmation;
- Progressive SDR OpenSVPFlow continues using YUV420P8. Qualifying progressive BT.2020/PQ or HLG 10-bit 4:2:0 input under AUTO/Preserve may use CPU10 / GPU16 and retain 10-bit output, default target 60 fps; interlaced bypass follows original rules;
- RL-R02k candidate: explicit PC/TV 12-bit BT.2020 PQ/HLG 4:2:0 may enter OpenSVPFlow high-bit-depth path. GPU16 converts P12 directly to P16 for rendering then outputs P10; CPU10 converts to P10 first. Retain actual HDR range, final 10-bit. 12-bit TV PQ GPU16 passed actual hardware and visual/A/V sync validation. Matching `.vpy` must also update.
- OpenSVPFlow high-bit-depth path separates 8-bit motion analysis and high-bit-depth rendering: GPU16 output converts P16 back to P10. T600 has successful actual HDR10 records; user reports HLG GPU16/CPU10 passed after DLL update. Other untested HDR formats cannot be inferred supported;
- H.264 High10 experimental, clearly less compatible than standard H.264 High 8-bit;
- AV1 static HDR10 validation under HDR Preserve limited to explicitly admitted paths described above; HEVC Main10 uses existing processing. Dolby Vision RPU and HDR10+ dynamic metadata outside current scope;
- LUT intelligent filtering is conservative heuristic classification, not guaranteed to fully infer creator intent from arbitrary `.cube` numerical tables;
- For unusual HDR, VFR, multi-video streams, and nonstandard containers, validate a short clip first;
- Forced task cancellation may leave incomplete output or `__AV1GS_TMP_*` temporary directories;
- Keep important original media and check image, audio, duration, stream info, and Film Grain validation before archiving.

<a name="工具包结构"></a>

## Toolkit structure

Below is a directory overview for Source/development repository. Stable includes only required runtime files and `GpuAdvancedPreview/`, without `dotnet/`, `experiments/`, `images/`, or `Legacy/`.

```text
FilmGrain_Studio.exe / FilmGrain_Studio_Compact.exe
GpuAdvancedPreview/ (standalone live preview EXE, runtime DLLs, third-party licenses)
FilmGrain_Config.default.ini
FilmGrain_Config.ini (user-generated; not provided in delivery package)
README.md / CHANGELOG.md
README_FilmGrain_Studio.txt / README_Toolkit.txt
STABLE_BASELINE.txt (original baseline and current validation notes)
dotnet/ (C# source, build_NET_Preview.bat, build/ compatibility EXE)
experiments/GpuSingleFrame/ (GPU preview C source, UCRT64 build and tests; Source package only)
Lang/ (zh-CN.ini, en-US.ini)
Utils/ (FGS.ico, _FilmGrainSimplified/ templates and fallback textures)
_LUT_Tools/ (LUT reference image; Current generated by user)
_AV1_Grain_Tables/ (grain tables)
_OpenSVPFlow/ (.vpy, Plugins; private environment installed as needed)
Legacy/
    FilmGrain_Universal_CLI.bat
    FilmGrain_Universal_GUI.bat
    Utils/ (old Bridge, no-re-encode BAT, old GUI and helpers)
    _LUT_Tools/ (old Gallery PS1)
    _OpenSVPFlow/ (old install/update scripts)
    dotnet/Setup_Dependencies.ps1
Tests_Shared/ (local testing only; not committed or included in official Stable ZIP)
```

At runtime, root .NET EXE retains relative locations of config, `Lang`, `Utils` resources, `_LUT_Tools` reference images, `_AV1_Grain_Tables`, and `_OpenSVPFlow` runtime resources. `Legacy` is an optional standalone archive directory; removing it does not cause .NET to use scripts, and missing genuine dependencies display actual reasons.

<a name="构建与发布"></a>

## Build and release

Local build runs `dotnet\build_NET_Preview.bat`. Official Stable builds EXEs in both locations from the same source on Windows runner and performs Microsoft Framework API binary audit; audit failure stops build or release.

The maintainer uses `release.bat --dry-run <version>` to check release preparation, then executes `release.bat <version>` after passing. See [CHANGELOG.md](../CHANGELOG.md) for version changes and validation scope.
