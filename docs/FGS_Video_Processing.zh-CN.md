# 画面处理

[English](FGS_Video_Processing.md) · 简体中文

裁剪、缩放、HDR、插帧、LUT、胶片边框和 GPU 预览的技术参考。

[项目首页](../README.zh-CN.md) · [版本记录](../CHANGELOG.zh-CN.md)

## 前处理

编码区顶部的「前处理...」打开「滤波／缩放／剪裁」三页；启用后显示已用模块，例如「前处理 [bilateral] [Resize 1080p]」。字幕位于画幅处理选项前方。滤波页目前提供 CPU Bilateral；缩放页使用 Vulkan/libplacebo Lanczos，见[画面缩放](#画面缩放resize)。

默认关闭，启用默认值为 `sigmaS=3 / sigmaR=0.05 / planes=1`。sigmaS 控制空间范围（0–512），sigmaR 控制像素差异容忍度（0–1），planes 为通道位掩码（0–15；1=Y、2=U、4=V、6=UV、7=YUV，0=不处理）。数值越强不代表画质越好，建议先比较默认值。

CPU 双边滤波位于现有反交错、HDR 转换和插帧之后，调色/LUT及新增颗粒之前；以 `yuv420p10le` 进入滤镜，输出像素格式由原编码路线决定。原有部分 SDR 插帧、FGSIM 和数字颗粒路线的 8-bit 边界不因此升级为 10-bit。硬件解码保留原策略，CPU 滤镜可能降低速度。

## 前处理的组合与预览

v5.0.88 起，**逐行 SDR 的 CPU Bilateral＋真实扫描 Grain Plate＋胶片边框**可保留 GPU S4：Bilateral 仍在 CPU 前处理，扫描颗粒与静/动态边框在 Vulkan/libplacebo 合成，再送 CUDA/NVENC；不再额外退回 CPU 边框。HDR、非 Plate 与其它未验证前处理保持原限制。

前处理参与统一/独立配置、逐任务快照以及简单/完整预设。旧配置默认关闭；旧预设加载时也恢复关闭。设置窗确认后保存，取消保留原值；恢复默认值需确认后才应用。窗口位置和大小单独记忆，不进入任务或预设。

底部编码预览与正式编码使用相同生产参数。颗粒四格预览使用相同双边滤波构造；启用时，AV1 合成颗粒对照先处理一份最多 40 帧的公共底片。LUT 单项四档对照和调色工具仍按其原有用途独立显示，并非完整处理链预览。完整画质以编码预览为准。AV1 不重编码替换颗粒和独立颗粒烘焙工具不提供前处理。

## 画面缩放（Resize）

v5.5.3 的兼容 HDR→SDR＋Resize 普通图可融合相邻 Vulkan/libplacebo 滤镜，消除中间下载和重新上传；原缩放算法、尺寸和色彩参数不变，最终平面格式输出仍使用原编码尾端。实际准入、回退和 RTX 4080 验收见 [GPU Zero-Copy II](FGS_Encoding.zh-CN.md#普通编码-gpu-zero-copy-ii)。

在「前处理 → 缩放」页选择 720p / 1080p / 1440p / 2160p 或自定义宽高；默认关闭。使用 Vulkan/libplacebo Lanczos，缺少支持时明确报错，不自动替换算法。首次检查按 FFmpeg 文件身份缓存，不因打开设置重复探测。

保持显示宽高比默认开启：指定尺寸表示边界框，不补边、不额外裁剪。3840×1600 缩至 1080p 输出 1920×800；1080×1920 竖屏输出 608×1080。自定义尺寸取消保持比例后才允许拉伸；输出采用偶数尺寸及方形像素。现有画幅裁剪先于缩放，遮黑边坐标按比例换算。

Resize 在现有反交错、插帧和 HDR 转换阶段之后，在新增颗粒之前执行；bilateral 位于 Resize 之前，调色与 LUT 位于之后。输出文件名附带 `_RS宽x高`；自动码率、颗粒缓冲区和字幕布局使用最终尺寸。已有原片颗粒会随画面缩放，新增颗粒在输出尺寸下生成。

统一/独立配置、简单/完整预设、编码预览及四档颗粒预览共用缩放参数核心。四档 1:1 显示输出像素；旧预设没有 Resize 字段时关闭 Resize。不重编码替换 AV1 颗粒与独立颗粒烘焙不支持此变换，需使用主编码流程。

HDR 保留不额外启用 Tonemap；HDR→SDR 沿用既有处理路径。CPU 编码仍可使用 GPU 缩放。Windows 构建、典型缩放与 HEVC PQ/HLG 标签检查及用户人工验收已通过；结论限于已测组合。

## 预览与可视化画幅

颗粒四档预览默认开启“1:1 中心”。预览窗口提供时间轴，可点击/拖动选择起始位置，松开后生成四档；也可输入 HH:MM:SS 后点击生成。显示样本仍按关键帧起点取样，实际起点可能提前。

启用时 LUT 工坊按钮高亮，C 表示色彩纠正，L 表示经典胶片。右键可单独清除或全部清除。

“前处理 → 剪裁”可直接调整模式、比例和四边。“可视化裁剪”打开独立窗口。拖动时间轴后松手，或输入时间后按回车选帧。用八个控制点调整大小，或直接拖动框内移动位置。四边像素可单独输入。预览显示有效区域与输出尺寸。HDR 只转换预览显示。

AV1、HEVC、x264、H.264 NVENC 与可视化窗口共用画幅几何核心。自动画幅沿用原来的偶数高度和起点取整；手动裁剪保留精确像素设置。自动码率和 ASS 字幕画布使用裁剪后的输出宽高；加黑边仍使用原输出宽高，AV1 不重编码模式不执行像素裁剪。

高级设置包含 AV1、HEVC、H264、插帧、HDR、音频、其它七页。裁剪参数在可视化窗口设置，调色窗口大小仍由调色按钮右键切换。

## Cinematic Style

AV1 / HEVC / H.264 共用画幅处理。主界面的“影院样式”应用原有约 **2.39:1** 的加黑边效果，其快捷按钮也按此打开可视化窗口。应用前处理里的自定义剪裁时会切换为自定义画幅。可视化裁剪窗口可选原始画幅或 **2.39:1 宽银幕、1.43:1 IMAX 全尺寸、1.90:1 IMAX、16:9 现代高清、16:10 设计工作站、20:9 智能手机、4:3 经典屏幕、1:1 拍立得**，也可手动调整四边。

- **加黑边**：保留原分辨率，将选定区域之外遮黑。
- **裁剪**：只输出选定有效区域。1920×1080 上下各 100、左右各 80，输出为 1760×880；相同设置的加黑边输出仍为 1920×1080。

可选保持拖动比例、左右同步或上下同步。拖动框内只移动位置，沿移动方向解除对应的对边同步。裁剪输出宽、高自动对齐到偶数。不重编码模式不执行像素裁剪。

勾选“缩放后剪裁”可在完整画面缩放后取景，四边像素按缩放后的画布计算。两种坐标分别保存，关闭缩放时使用原图坐标。点击“应用”保存，取消不保存。换用不同尺寸素材时应重新确认边界，四边数值必须在素材中保留至少 2×2 像素。

黑边在颗粒合成之后添加。需要字幕放在黑边区域时可选加黑边，需要减少无效像素时可选裁剪。

---

每项任务结束日志显示总耗时，包含准备、I/O、处理、验证及清理；队列各项独立计时，不计排队等待。

## 胶片边框（Film Border）

「添加边框」可选覆盖式或外扩式。外扩在处理后的画面四周添加片基，支持画面裁剪与 Resize，适用于已验收的逐行 HEVC NVENC、H.264 NVENC、AV1 NVENC、x264、x265 路线。外扩与独立电影画幅、Resize/Crop、插帧的兼容性由实际处理组合决定；已验收的 HEVC NVENC 自动 Bob、SVP/NVEncC AI 及 Resize/Crop 路线可使用动态外扩。

S4 Vulkan/libplacebo→CUDA GPU 边框支持以下逐行素材的扫描 Grain Plate 组合：

- **HDR PQ／HLG（BT.2020 TV Limited）**：HEVC NVENC 支持 LUT、色彩纠正或两者同时启用。调色保留原高位深顺序，颗粒与静态或动态边框在 GPU 合成。
- **SDR BT.709 TV Limited**：HEVC／H.264 NVENC 支持 LUT、色彩纠正、Resize、先剪后缩、先缩后剪及偶数起点的单独剪裁。边框按最终画布定位。H.264 在 CUDA 内转 NV12。

**v5.5.5 字幕烧录**：符合准入的普通逐行 SDR BT.709 TV HEVC/H.264 NVENC 可在 Classic Overlay 或 Expand Canvas 前烧录字幕（无颗粒或扫描 Grain Plate），裁剪／画幅先于字幕。Grain Plate 的字幕阶段使用一次 CPU 画面往返，边框仍由 Vulkan/libplacebo → CUDA 合成；不宣称全程 Zero-Copy。HDR、PC/BT.601、插帧、隔行及特殊 LUT 组合保留既有准入限制。

**AV1 NVENC**：已验收逐行 SDR/PQ/HLG 的 Overlay 与 Expand Canvas 路线，覆盖 metadata grain、Digital Grain、FGSIM、HDR Preserve／HDR→SDR，以及 MKV／MP4。metadata grain 作用于完整解码画面（包括边框），像素颗粒在边框前完成。符合 S4 条件时，P010 经 Vulkan/libplacebo → CUDA → AV1 NVENC GPU 合成，不下载整帧到 CPU；其他已验收组合沿用生产 CPU compositor。PC HDR、BT.601、隔行／temporal、AV1 Copy／SVT 仍保留原限制。

已验收的 HEVC NVENC BT.709 TV、BT.601 PC/TV GPU Normalized LUT＋扫描颗粒或 Digital Grain＋烧录字幕组合，可在颗粒之后烧录字幕，再进入 Vulkan 动态外扩；其他组合仍按实际处理图及能力决定。


**v5.0.84**：SDR BT.709 TV Limited 的 HEVC/H.264 NVENC 在组合扫描 Grain Plate 与胶片边框时，优先使用 Vulkan/libplacebo→CUDA GPU 合成，避免重复把整帧下载到 CPU 做边框叠加；RTX 4080、1080p 实测组合由约 15 fps 恢复至约 142 fps。HDR HEVC 的 PQ/HLG S4 GPU 路线继续保留。任务日志上方的阶段文字仅对实际执行的高开销 CPU 组合标橙色（如 GPU 颗粒＋CPU 边框、HDR 软件色调映射、CPU Bilateral 或 SVP HDR CPU10），不将单独 SDR 边框或普通 CPU 编码误报为严重回退。


编码区的「添加边框」可在独立的 GPU 预览窗口中选择 **Dark 35mm** 或 **FGS Classic Black**，设置静态/动态胶片效果。动态效果可调整晃动幅度、速度及随机频率；默认 1.0。Classic Black 支持修改左上边印与底部编号；内置款不能删除。

自定义胶片框支持导入单张 **1920×1080、8-bit RGBA PNG**，视频画窗可使用符合规范的半透明叠加层，导入前进行逐像素校验。详细的制作尺寸、透明区域、文件要求和拒绝原因见 [FILM_BORDER_ASSET_SPEC.md](film-border/FILM_BORDER_ASSET_SPEC.md)。自定义样式可以删除，运动效果由 FGS 独立提供，不需要两张素材。输出文件名后缀直接使用边框名称及 `_S`／`_D`，不追加 ID；在命名对话框拒绝重复名称。视频构图支持在画窗内拖动、缩放与 X/Y 精确定位，详见 [FILM_BORDER_FRAMING_SPEC.md](film-border/FILM_BORDER_FRAMING_SPEC.md)。

**v5.0.82**：主 FFmpeg 正式接管 `fruc_vulkan` 的滤镜能力检查和 AV1／HEVC／H.264／CPU 执行；特殊版 FFmpeg 独立保留用于 SVT-AV1-HDR／新功能实验。采用 [FGS FFmpeg Windows x64 静态构建](https://github.com/rampageX/FFmpeg/releases)，Stable `9.1.git-FGS-*` 已在 RTX 4080 验收 PQ／HLG 边框、SVP／NVEncC AI 插帧组合及 AV1／SVT 路线。新版 FFmpeg 的 S4 GPU 边框仅在检测支持时使用 `disable_host_image_copy=1`，旧版保持原参数。SVT 参数颗粒接受 `grav1synth ≥ 0.2.2`（包含 v0.2.3 Full Range 修复）；独立特殊版 SVT-HDR 暂不能与主 FFmpeg FRUC 在同一 CPU 编码图组合。FFmpeg 和 grav1synth 仍为用户自行配置的外部程序。

**v5.0.81**：HEVC NVENC 可将 OpenSVPFlow（GPU16／CPU10）或 NVEncC AI FrameGen 与胶片边框组合编码。支持已验证的 SDR BT.709 TV Limited、HDR PQ／HLG BT.2020 TV Limited，静态／动态边框、预装及自定义样式；插帧后由 Vulkan/libplacebo 合成并送往 CUDA/NVENC。HDR NVEncC AI 要求包含上游 #811 的 NVEncC 构建。该历史版本的 PC Full Range 尚未开放，后续已验收范围见当前路线说明及 [历史 TODO](https://github.com/rampageX/FilmGrain/blob/ff7a2fbe3a06621e6cf1ab6d09f7907959649ece/docs/todo/FGS_FGB02_Full_Range_TODO.md)。不满足格式或 GPU 管线要求时显示中文原因，任务运行中失败也显示警告，不自动改走 CPU 边框。该版本的 AV1 边框、FRUC Vulkan＋边框、HDR→SDR 边框当时尚未开放。

当前 HEVC NVENC 胶片边框的已验收路线扩展至 PC/TV BT.709、明确 BT.601、HDR Preserve 与 HDR→SDR，并支持选定的 CPU/GPU LUT、Color Grade、Grain Plate、Digital Grain 和字幕组合。动态外扩在已处理画面外生成片基，精确区域复制保留中心画面与原画时间轴；字幕、插帧、颗粒、色彩及几何必须符合实际处理顺序。高级 GPU 预览已支持并验收 HDR→SDR Resize/Crop 与动态外扩的混合预览。已验收 GPU Normalized LUT 后烧录字幕外扩包括 HDR→SDR、BT.709 TV 及 BT.601 PC/TV 代表性组合。SDR BT.709 TV 的 Classic Overlay 支持 CPU LUT 与色彩纠正组合；自动 Bob 或 OpenSVPFlow 可与扫描 Grain Plate、动态外扩组合，普通 SDR HEVC S4 支持源文件硬解后软件帧上传。AV1 Grain Plate 的 PC Range、HDR→SDR 和时域混合边框按上文生产准入执行；其余未验收组合保留实际能力限制。详细验收边界见 [当前待办](todo/README.md) 和 CHANGELOG。

开发/整合追踪见 [FILM_BORDER_INTEGRATION.md](film-border/FILM_BORDER_INTEGRATION.md)。

Stable 从 v5.0.80 起预装 **15 款胶片边框**（左右齿孔 9 款、上下齿孔 6 款），位于 `Utils/_FilmBorders/User`；其 PNG、RAW、名称和画窗数据均在 Windows 构建时进行 SHA256 完整性检查。HLG 边框采用两阶段 libplacebo 全 GPU 合成，PQ 继续使用原 GPU 路线，不额外依赖 NVEncC。

Git 源码中 Dark 原始 RAW 以 `.raw.gz` 无损归档，Windows 构建前会自动恢复为逐字节一致的 `.raw`。运行时 ZIP 已包含 PNG 与展开后的 RAW，无需用户处理归档。

## HDR Preserve / HDR→SDR

RTX 4080 上，符合条件的逐行 10-bit BT.2020 Limited PQ/HLG、原帧率、软件解码、HEVC Main10 的 Vulkan Hable/Spline/BT.2390 HDR→SDR 路线支持 GPU 双端直通。无 Plate、同尺寸 Plate 和需要 bilinear GPU 缩放的普通扫描 Plate 均可使用；保留两个 Vulkan 设备标志。颗粒选择区显示实际尺寸及路线提示。上述 G06 路线的边框、LUT、其它滤镜或不符合条件的组合保留原路线；Hable 保留既有 GPU 检查及 CPU 回退。

HEVC NVENC + FRUC Vulkan + 普通扫描 Grain Plate 支持 HDR 保留的 FRUC → Plate → CUDA 双段 GPU 直通，以及 SDR/HDR→SDR 的 Plate → CUDA 尾段直通。SDR 的 NV12→P010 原转换、HDR→SDR 色调映射及时间轴不变。支持同尺寸 Plate 和 GPU bilinear 缩放；源色彩/场序标签缺失、PC/TV、8/10bit 不构成额外限制。实际图或硬件不兼容时保留原处理路径并记录原因。

点击 HDR 输入信息旁的快捷按钮可打开 HDR → SDR 窗口。快捷窗口中的 HDR 输入处理与主高级设置共享配置；调整策略及色调映射后点「确定」应用到主流程，取消不保存；点「开始编码」或「开始队列」使用窗口当前参数独立转换。Hable、Spline 和 BT.2390 下可勾选「CPU Hable 参照」，用左侧 CPU 默认值对照右侧当前处理效果。配置 NVEncC 后，也可选「NVEncC Hable 参照」，用其默认参数对照右侧同一帧。独立转换输出 10-bit BT.709 SDR，支持 HEVC／AV1 NVENC、MKV／MP4 和 VBR／CQ。队列截取时，短于指定时长的素材处理整段，起点越界的素材从片头截取。

FGS 会根据 FFprobe 结果识别 HDR10/PQ 或 HLG。HEVC Main10 与 AV1 Main10 的 HDR Preserve 路线会尽量保持源视频已有的 HDR 信号，而不是人为伪造源中不存在的 mastering metadata。

逐行、关闭颗粒与插帧的 HEVC HDR→SDR 任务，会在同一编码进程完成 HDR 转换、调色、LUT、画幅和字幕，减少中间视频读写。Hable 优先使用 Vulkan/libplacebo，能力不足时回退原 CPU 算法；Spline 和 BT.2390 必须使用 Vulkan；其余手选算法保持原值。颗粒、插帧、隔行和 HDR 保留组合沿用各自处理路径。

当前保持与验证的项目包括：

- 实际 10-bit 视频路径；
- BT.2020 Color Primaries；
- PQ / SMPTE ST 2084，或 HLG / ARIB STD-B67；
- BT.2020 non-constant matrix；
- Limited / Full Range（按源信号）；

母版亮度、Mastering Display、MaxCLL / MaxFALL 等静态元数据尚未在所有编码／插帧路径验证完整保留，不能仅凭上述色彩标记认定它们已透传。

HEVC NVENC 会显式使用 `p010le`，避免只显示 Main 10 Profile、实际码流仍为 8-bit。AV1 Main10 继续使用 10-bit NVENC 路线。

主输出完成后会再次检查 10-bit 像素格式及 HDR Primaries / Transfer / Matrix / Range；HDR 信号不匹配时不把结果作为正常完成输出。

FGS 的原则是：

> **保留源已有的 HDR 信息，不伪造源不存在的 HDR mastering metadata。**

因此某些网络 HDR 文件只有 BT.2020 + PQ + 10-bit、没有 Mastering Display / MaxCLL / MaxFALL 时，输出也不会人为补写虚构值。

AV1／HEVC 的逐行 HDR 保留路线支持 FRUC Vulkan：插帧输入和输出使用 P010 10bit；AV1 的无损插帧中间文件使用 FFV1 10bit。首次使用会验证当前 FRUC FFmpeg 和设备的高位深处理，失败明确停止，不自动降为 8bit。PQ／BT.2020 和 HLG 可按原信号处理；隔行 FRUC、H.264／x264 的 HDR 保留限制仍需遵守。此路线不代表 Dolby Vision RPU、HDR10+ 动态元数据或全部静态元数据的完整保留。

### HDR 处理策略

高级设置 → HDR 提供：

```text
自动：仅不兼容流程转 SDR
保持 HDR
强制转换为 SDR
```

自动模式下，兼容 HDR/HLG 的反交错与逐行高位深 OpenSVPFlow 不执行 Tone Mapping；不兼容的 x264/H.264、CPU FGSIM 或 SDR-only 插帧路线先转换为 BT.709 SDR。显式选择「保持 HDR」时，不兼容组合直接停止并显示原因；不自动切换到 SDR。HLG + OpenSVPFlow GPU16/CPU10 已有用户实测记录，其它格式仍按现有准入判断。

在 HDR 快捷设置或「高级 → HDR」中可为每种色调映射算法单独保存亮度、饱和度及其他调节值。滑条右侧可单项复位，亮度默认 0，饱和度默认 1。滑条仅在 HDR→SDR 时生效。

Tone Mapping 默认使用 **Hable**，还可选择：

```text
Mobius
Reinhard
Gamma
Linear
Clip
Vulkan Spline
Vulkan BT.2390
```

Spline 支持曲线对比度，BT.2390 支持高光拐点偏移，两者均支持 Vulkan 对比度恢复、亮度及饱和度调节。当前 FFmpeg 不支持独立 Spline 斜率时，该滑条禁用。

HDR→SDR 会建立随机后缀的 10-bit HEVC Main10 无损工作文件，任务结束或失败后清理。工作文件仅作为内部中间层，不改变正式输出命名策略。

当前不处理 Dolby Vision RPU 或 HDR10+ 动态 metadata；特殊 HDR、非常规 mastering metadata 与 Dolby Vision 素材建议先使用短片验证。

---

### LUT / CC 与保持 HDR

AV1 NVENC、HEVC NVENC、SVT-AV1 和 x265 在 AUTO 或「保持 HDR」下，可对 HDR 源应用色彩纠正、外部 HDR LUT，或同时应用两者，并保留 HDR 输出。五套经典胶片 LUT 也可应用于 HDR 编码信号，并保留 PQ／HLG。选择「转 SDR」时始终走 SDR 处理。

HDR 调色使用 16-bit YUV 信号计算对比度、亮度、饱和度、Gamma 与黑白；中性参数直接通过。它调整 PQ/HLG 编码信号，不是以尼特为单位的曝光控制，也不先做色调映射。SDR 继续使用原 eq/hue 算法。HDR LUT 经显式矩阵/范围转换进入 16-bit RGB，再返回原 HDR 颜色域；不自动识别或转换 LUT 的创作域，需选择输入与输出都匹配源 HDR 的 LUT。普通 BT.709 或 HDR→SDR LUT 可能改变颜色与亮度，不代表程序会自动重新解释为 SDR 输出。

颗粒四档生成统一显示当前档位（1/4至4/4）和对应强度，强度值不是总进度百分比。图片预览的缩放宽高按偶数对齐，避免HDR色度采样尺寸冲突。颗粒表预览忽略无时间覆盖的空事件，并保留所需模型继承。调色窗口与 LUT 四档对照在保持 HDR 时先应用同一 HDR 调色/LUT 算法，再转 SDR 显示；图片预览不是 HDR 亮度校准。四档只比较 LUT，不含 CC。LUT四档应用或调色窗口确定后，主窗LUT缩略图以返回的视频帧为参考，只展示LUT效果；不把调色或已套LUT的画面再当作原图重复处理。图库参考图保持独立，主窗缩略图仍为SDR示意。正式视频不加入显示用 SDR 转换，不增加整片中间文件或编码阶段；LUT 四档只缓存一个高位深基础帧。源 MDCV/CLLI 沿用已有保留规则，不编造、不重新测量；调色后的画面峰值不一定仍等于源静态信息。

### SVT / x265 默认保留 HDR

SVT / x265 的 AUTO 默认保留源 HDR。硬解、源编码/位深/采样、帧率、缩放、画幅、字幕及静态 metadata 缺失不再作为拒绝保留的条件。最终视频按当前 CPU 编码器的 10-bit 4:2:0 编码，沿用已知源颜色标记；这不表示源采样或位深逐字节不变。GUI 的统一和独立队列使用同一策略。

明确选择转 SDR 时仍转换。AUTO 在使用 CPU FGSIM 或不兼容的插帧路线时转换；渐进式 10-bit BT.2020/PQ OpenSVPFlow 可保留 HDR10，HLG 同路线已有用户 GPU16/CPU10 测试记录。显式保持 HDR 仍可使用高位深调色/LUT；不兼容的输出编码/插帧处理会报错停止，不自动转 SDR。FRUC 保留 P010 精度检查和失败停止；硬件不支持不冒充成功。

HEVC PQ/BT.2020 源在编码前尝试读取已有 MDCV/CLLI，分别经 mastering-display/content-light 参数交给 SVT，或经原始整数单位的 master-display/max-cll 参数交给 x265；源中没有的值不编造，读取不到也不阻止保留 HDR。最终检查已知颜色标记的明确冲突；静态信息不完整不再判失败。此处不承诺所有输入格式的静态信息提取，也不承诺 Dolby Vision/HDR10+ 动态信息保留。

### NVENC AV1 静态 HDR 信息保留

HEVC HDR10 输入保持 HDR 输出时，FGS 在开始读取源中的 mastering-display（制作显示器色域／亮度）与 CLLI（MaxCLL／MaxFALL），在原有编码、颗粒处理完成后写入最终 AV1，并核对实际 metadata OBU 数值。硬解、遮黑边、缩放、插帧、预设颗粒及其强度不再让此步骤被绕过；GUI 的单任务和队列共用执行核心。

读取与写入独立于画面处理及帧率选择，不要求用户为保留这些信息关闭日常功能。HEVC 输入的位深／采样不再作为元数据读取的限制；视频仍按所选 AV1 Main10 路线转换。源中没有的字段不编造：只有 mastering-display 或只有 CLLI 时分别保留，全部缺失时日志说明并继续正常编码。此操作保留源声明值，不重新测量滤镜和颗粒处理后的 MaxCLL／MaxFALL。

最终封装复用已有 IVF 和双进程管道，无新增整片中间文件或视频编码；输入／颗粒阶段的 IVF 不必已有这些静态 OBU，检查对象是最终输出。日志说明源中哪些字段存在；写入或实际值核对失败会报错。HDR→SDR 不复制这些源 HDR 信息。

帧率处理维持原规则。本次只拆开静态信息保留与帧率准入条件，没有扩大帧率修复。既有普通 SOURCE/KEEP 分支及 MP4 末包时长处理保留；NVENC HDR ISO 非100%仍沿用原 CFR。

## HDR 转 SDR 能力检查

v5.0.93 起，HDR→SDR 的 Vulkan Hable 滤镜独立探测。需要写入独立 HDR→SDR 中间文件时，另检查 HEVC NVENC Main10 无损编码能力。

## HDR 转 SDR：GPU 默认与兼容回退

默认 Hable 转换在共享预处理开始前实际检查 Vulkan/libplacebo 能力，支持时使用 GPU；不支持时自动沿用 CPU 并在任务日志说明原因。Spline 和 BT.2390 仅使用 Vulkan，失败时明确报错；其他色调映射算法保持原实现。HDR 保留不受影响。源码发布准备包需先完成 Windows 编译。

<a name="sdr--truehdr"></a>

## 视频增强

选中单视频流、偶数尺寸 SDR 视频，在输入信息旁打开 **视频增强**。本模块独立于主编码流程；使用支持对应功能的 NVEncC Windows x64、NVIDIA GPU 与兼容驱动，硬件滤镜初始化失败时报错，不静默回退。已有 HDR 保留及 HDR→SDR 仍使用原路线。

- 分辨率：原分辨率或适用的 720p、1080p、1440p、2160p，保持画面宽高比并使用偶数尺寸。Auto 模式原分辨率使用 Streaming Ultra (23)，放大使用 RTX VSR (4)。关闭 AI 后若选放大，使用 Lanczos3。其他 VSR 模式按输出尺寸开放；原分辨率可选 Denoise、Deblur。VSR 强度可调。
- 去块算法：关闭（默认）、标准（原 NVEncC 算法）、Grid Deblock、Neural Deblock。后两者采用独立 D3D11 原生引擎，五档强度（默认 3），在 VSR、TrueHDR、锐化之前流式处理原始帧；GPU 失败明确报错，不静默回退。视频增强仅接收 SDR 输入。
- 可选 CAS 锐化和 libplacebo Deband；Deband 使用 grain_y=0, grain_c=0，不额外合成颗粒。默认不叠加这些滤镜，根据素材对照选择。
- 可独立启用 TrueHDR，保留对比度、饱和度、中间调、峰值亮度，位于画面处理末尾，输出 BT.2020/PQ 10-bit。HDR10 MaxCLL 1000 cd/m²、MaxFALL 300 cd/m² 是固定预设而非实测；Mastering Display 峰值随峰值亮度变化。
- HEVC / AV1 NVENC 10-bit、MKV / MP4、CQ / VBR、自动码率和高级编码选项。音轨沿用 FGS 音频配置，输出前核验编码格式、色彩、尺寸及音轨数量。

隔行 SDR 在 NVEncC 内先做 CUDA YADIF Bob 2×，例如 29.97i → 59.94p。支持的逐行 8/10-bit 4:2:0 SDR 可独立启用 AI 插帧 2×，先插帧（10-bit 输入先转 8-bit），以 NUT 管道送入所选增强滤镜及最终编码，不生成中间视频文件；不与隔行 Bob 叠加。队列使用统一配置，跳过不适用的 HDR 素材；AI 插帧仅应用于符合条件的逐行输入。

同帧预览支持并排、滑动对照、同步缩放、1:1 与重复使用已解码原帧。原生增强 Y4M 可保留 16-bit 4:4:4，TrueHDR 预览使用 PQ→SDR 显示转换；SDR 缺失或未指定矩阵统一按 BT.709 解释（含 SD 尺寸），保留明确 BT.601 标签；静帧不生成插帧，请用「试压 10 秒」观察运动。可指定预览编码起点和时长，短于设定截取时长的素材自动处理整片。窗口保存独立设置。

运行监控使用最终编码器的进度、帧率和 ETA。视频码率曲线及大小依据 NVEncC 累计视频码率与输出帧数估算，不包括音频，也不把 AI 管道未压缩码率当成输出码率。

CLI：`FilmGrain_Studio.exe --video-enhance "<输入视频>" [options.json]` 默认 Auto 增强、保留 SDR；兼容旧 `--truehdr` 入口及 `Utils/TrueHDR.settings.json`，旧 JSON 未提供新增字段时仍为 HDR-only。脚本等待退出并捕获标准输出可读取完整编码日志。实机证据见 [v5.6.0 变更记录](../CHANGELOG.zh-CN.md)。

## 自动反交错与 Field-rate

GUI 默认启用自动反交错，并根据 FFprobe 的 `field_order` 判断输入是否为隔行素材。MP4/MOV 中明确的 `fiel` 声明用于补齐 FFprobe 漏报；GUI、原生任务与自动测试共用探测和判断。

| 模式 | 定位 | Field-rate |
|---|---|---|
| BWDIF Vulkan | 可选 | `send_field` |
| BWDIF CUDA | 默认 | `send_field` |
| W3FDIF Complex | 高质量对照 | `mode=field` |
| 关闭 | 不进行反交错 | — |

当 `field_order` 为 `tt`、`bb`、`tb` 或 `bt` 时，自动反交错启用，并按“一场一帧”输出：

```text
29.97i → 59.94p
25i    → 50p
```

Field-rate 输出优先于普通电影帧率选择。progressive / unknown 素材保持正常逐行帧率逻辑。

**QTGMC (Rust)（v5.10.0）：** 在反交错算法列表选择 QTGMC (Rust)，右侧省略号打开快捷设置，可选择速度（Slower / Faster）、倍率（2x 场率 / 1x 原帧率）与场序（Auto / TFF / BFF）。默认 Slower、2x、Auto；主动选择 QTGMC 时也接受未标记隔行的 SDR 素材。Auto 采用探测场序，缺失时按 TFF 处理并记日志。固定独立 v0.6.2 CLI 随正式包提供，位于 `_QTGMC/qtgmc.exe`；该目录包含许可及对应源码包链接。编码预览与普通编码共享二进制 Y4M 管道，先反交错再进行画面处理，音轨字幕使用原源。Windows 自动生产路线及维护者 RTX 4080／i5-13600K DVD 实机已验收（0A2BEBB3／CI 53329071766）；交互式单帧预览仍保留现有显示滤镜。第一版未覆盖 HDR 和 VFR 保真。

v5.0.87 起，**BWDIF Vulkan＋扫描 Grain Plate** 在无需 HDR→SDR 预转换、没有插帧的适用路线中，使用同一 Vulkan 滤镜图完成 2× 场率反交错和扫描颗粒混合，不再将反交错结果写为整片 FFV1 临时文件。原场序、PTS、音画起点和 HDR Preserve 信令保持不变；FGSIM、插帧 Plate、HDR→SDR 和 HDR Preserve＋边框的隔行保护仍沿用既有路线。

## 自动电影帧率

对于逐行素材，自动模式会先把 FFprobe 返回的平均帧率分数换算为数值，再识别 VFR 和数学上等价的非标准分数，例如 `60/2` 或 `19001/317`。

| 源帧率族 | 输出 |
|---|---|
| 23.976 / 29.97 / 47.952 / 59.94 / 119.88 附近 | 23.976 CFR |
| 24 / 25 / 30 / 48 / 50 / 60 / 100 / 120 附近 | 24.000 CFR |
| 无法可靠归类的特殊帧率 | 保持源帧率 |

隔行素材启用自动反交错时直接采用 Field-rate ×2，不再走普通电影帧率转换。

特殊 VFR 素材仍建议检查音画同步。

---

GPU 预览窗口按视频帧、颗粒强度、LUT 强度排列滑杆；可输入时间、随机选帧或单击时间轴定位，时间轴获得焦点后可按左右方向键逐帧微调。关闭 FGS 主窗口时，GPU 预览窗口也会关闭。

主界面支持 HDR 的插帧选项排在 NVEncC FRUC 前面。设置快捷入口标有省略号；支持右键操作的按钮悬停时显示相应提示。

## 插帧：OpenSVPFlow 与 FRUC Vulkan

主界面插帧下拉框旁的快捷按钮，仅打开当前插帧方式的高级设置小窗；两种 OpenSVP 共用参数，FRUC Vulkan 和 NVEncC AI 分别设置。NVEncC FRUC 没有独立高级参数。HDR 快捷按钮单独显示 HDR 策略与 Tone Mapping。小窗的确定、取消和恢复默认仅作用于当前功能；完整高级设置入口仍保留。

高级设置的插帧页采用左右分组：OpenSVPFlow 参数集中在左列，FRUC Vulkan 与 NVEncC AI 设置位于右列，各类型通过分隔线区分。参数说明与适用限制请悬停对应控件或标题查看。

目标帧率默认 60，支持有效绝对帧率（如 `59.94`、`60000/1001`）及倍率（如 `2x`、`2.5x`、`3x`）；实际使用必须满足所选引擎和输入的能力条件。真正执行插帧时，由插帧目标接管输出帧率，不再叠加普通电影帧率转换。

### OpenSVPFlow

在 .NET 首次运行设置中安装可选环境；私有 Python / VapourSynth 环境位于 `_OpenSVPFlow`。CPU 与 GPU/OpenCL 自检通过后才启用，不按 GPU 型号硬编码。

高级 → 插帧提供 SmoothFps Algo、Analyse Profile、Artifact Mask Area 等设置。当前推荐基线为 Algo 13、pel=1 / gpu=1 / full=true、EncodeGUI-inspired Analyse 与 cover=80 / area=100 / area_sharp=1.2。平滑使用 scene.mode=0，平衡使用 scene.mode=3。

OpenSVPFlow 普通 SDR 路线仍使用 YUV420P8。逐行 HDR 需转 SDR 时，先执行共享 Tone Mapping。AUTO 或显式 Preserve 的逐行 10-bit 4:2:0 BT.2020/PQ HDR10 可选择 GPU16（8-bit 光流分析 + 16-bit GPU 渲染）或 CPU10（8-bit 分析 + 10-bit CPU 渲染），输出 YUV420P10；HLG 使用相同高位深路径，用户反馈更新至 `nightly-20261106-badc0de392ac` 配对后 GPU16/CPU10 均测试通过，其它规格尚未覆盖。AV1 FFV1 插帧中间文件使用 10-bit。隔行 HDR/HLG/SDR 输入一律跳过所选插帧器，改走已测试的反交错和 2x 场率；不兼容的编码/插帧格式转 SDR。T600 上 HDR10 GPU16 的 59.94 fps 及 CPU10 参数互斥已完成用户实测；HLG 元数据及未测硬件组合仍需按输出逐项核对。

HEVC/x264/H.264 NVENC 已覆盖路线使用 VSPipe Y4M → FFmpeg 管道，AV1 使用共享 FFV1 无损预处理；不能笼统声称全部路线都没有中间视频。逐行 SDR x264 TS/M2TS/MTS 直接读取原媒体，每遍准备公共起点与视频相对延迟，不要求先手工 remux。

高级 → 插帧提供原生“更新 OpenSVPFlow 插件”：先原地升级私有 VapourSynth R82 / BestSource 21.0，再下载 / ZIP 校验、暂存 CPU/GPU/HDR10 自检、备份、替换和安装位置复检，插件替换失败或取消会尝试恢复原 DLL 与版本记录（pip 环境升级不回滚）。成功后重启 FGS 并重检测硬件；更新前关闭其他占用插件的进程。随包插件作为本次测试基线，私有环境、缓存与插件备份属于本机运行状态。完整操作、版本校验和回退见 [_OpenSVPFlow/UPGRADE_GUIDE.md](../_OpenSVPFlow/UPGRADE_GUIDE.md)。

#### 高级参数

在“高级 → 插帧”调整：

| 设置 | 可选值 | 生效方式 |
|---|---|---|
| Speed | FGS / medium / fast / faster / fastest | 调整 pel、自动块尺寸、重叠及 refine；FGS 保持已有成本设置 |
| Tuning | FGS / weak（低伪影优先）/ film / smooth / animation | weak 改为较短 coarse 搜索并在正常场景模式启用切镜混合；animation 使用 type=2、distance=-6、无 refine；film/smooth 当前同义 |
| Block Size | auto / 8 / 16 / 32 | auto 随 Speed/Tuning 选择；指定值只覆盖块尺寸 |

三项默认 `FGS / FGS / auto` 保持既有 Super、Analyse、SmoothFps 参数；旧 INI 未含新键时使用这些默认值。Algo、Mask Area、主界面场景模式与目标帧率仍独立生效。BASE 仅支持新项默认值，选择其他预设时界面明确切换并禁用 Analyse Profile 为 ENCODEGUI；手动配置非法组合则停止准备并报实际原因。

这是对前端预设的映射，不是向插件直接传入 `speed` / `tuning` API 字段。映射参考 2026-10-12 的 [OpenSVPFlow](https://github.com/Z1xus/open-svpflow) 与 [smoothie 网页](https://smoothie.z1x.us/) 实际脚本；保留 FGS 的 `full:true`、有理数帧率、cubic/linear、Algo、Mask 和场景模式。FGS Speed 配合新 Tuning 时保留 pel=1、自动 16 块（animation 除外），因此不宣称与网页整个输出完全一致。普通 SDR 仍走原 GPU 路径；HDR10 保留模式可选 GPU16/CPU10 高位深渲染。

#### 实验性高速分析

“高级 → 插帧”左下方提供两个独立开关：

| 开关 | 默认 | 实际参数与条件 |
|---|---|---|
| 实验性高速分析 | 关闭 | 开启后向 Analyse 传入 `gpu:1,exact:false`，允许更多 GPU 快速分析路径；关闭时保留原精确分析参数 |
| 精简 Super | 关闭 | 仅高速分析开启时可用，向 Super 增加 `lean:true`；保留现有速度档位的 `pel=1/2,gpu=1,full:true` |

高速分析可能改变运动矢量并增加显存，不承诺固定的速度或画质收益；建议按“默认 → 仅高速 → 高速＋精简”分别比较同一片段。精简 Super 可减少 CPU / 内存工作，但不保证降低整个流程的显存。关闭高速分析会同时取消精简 Super；恢复本页默认会关闭两项。

HDR10 渲染选 CPU10 时，完整和快捷高级设置均自动取消并禁用这两个开关；切回 GPU16 可重新手动启用。保存的 CPU10 设置固定 `SVP_EXACT=true`、`SVP_LEAN=false`；旧预设/队列快照在共用生产端也执行同样约束。CPU10 的 SmoothFps 使用 `cubic:0`，GPU16/SDR 不变。

新项使用 `SVP_EXACT=true`、`SVP_LEAN=false` 作为旧配置缺省值，纳入完整预设、逐文件配置与任务快照；简易预设沿用未包含高级参数保持目标现值的规则。默认不向 DLL 添加新参数，Super / Analyse / SmoothFps 的原参数字符串保持不变。日志包含 `exact`、`lean` 和实际三个参数字符串，便于确认是否生效。

需要支持 `exact` / `lean` 的同一构建的两只 OpenSVPFlow DLL。实验模式使用精简 Super 的能力标记探测，防止旧插件静默忽略参数；能力不足时提示成对更新插件或关闭高速分析，不按版本号锁定依赖。该探测验证 svpflow1 的新功能代际；svpflow2 仍需成对匹配并以实际渲染验证。实验项只影响 OpenSVPFlow 实际执行路线，不改变 FRUC、HDR 直通、隔行旁路及 AV1 stream-copy 的既有选择。

参数依据：[OpenSVPFlow 上游 README](https://github.com/Z1xus/open-svpflow#on-top-of-svpflow)。当前接入不代表已在 RTX 4080 / T600 上确认提速；GPU 性能、显存与肉眼画质仍需实机对比。

#### 重复帧、Still 与 Peel

“高级 → 插帧”左侧保留算法、分析、Speed/Tuning/Block Size 和 FRUC 参数，右侧为以下 SVP 选项；恢复默认作用于整页，确定后保存。

| 选项 | 默认及建议 | 用途 |
|---|---|---|
| 重复帧阈值 dedup | 0 关闭；建议开启值 0.5，范围 0–10 | 按采样亮度差判断孤立重复帧，将后续运动跨两个帧时长展开 |
| 保护静止文字 / Logo（Still） | 关闭；limit 4.5、edge 5、tolerance 30 | GPU 静止遮罩，减少固定文字与 Logo 拖影 |
| 剥离 HUD 后重合成（Peel） | 关闭；limit 6 | GPU HUD 剥离再合成 |

所有新选项默认关闭，保留既有插帧参数。dedup 不重建逐帧时间戳，不是 VFR 或音画同步修复；也不能处理任意连续重复帧。普通 SDR 仍为 YUV420P8/SmoothFps；逐行 HDR10 与符合条件的 HLG 可选 CPU10/GPU16 高位深路径，其它 HDR、隔行旁路及 FRUC 仍按实际能力处理。FGS 私有 VapourSynth 环境首次安装即为 R82 / BestSource 21.0；高级设置与 OpenSVPFlow 快捷设置都可检查更新，显示本地和远程版本并在确认后更新。选择「重建运行环境」可用 FGS 独立 Python 重新创建虚拟环境和私有配置，失败时恢复先前备份。

v5.0.96 携带已验证 HDR 插帧修复的 `nightly-20261123-badc0debd33f` 两只插件 DLL，实际 SHA-256 见 [_OpenSVPFlow/Plugins/BUNDLED_DLL_SHA256.txt](../_OpenSVPFlow/Plugins/BUNDLED_DLL_SHA256.txt)。原配套插件已取消对固定 DLL 哈希的运行门槛；后续如再次在线更新，必须成对更新并通过 CPU/GPU/HDR 自检，不保证新构建在所有素材上与本次测试配对表现相同。

### FRUC Vulkan

FRUC Vulkan 固定使用配置中的主 FFmpeg（需实际提供 `fruc_vulkan` 滤镜），不再切换到特殊版程序。FFmpeg 9.1 Stable 已提供该滤镜，实际支持以能力检测为准。高级 → 插帧提供 perf（slow / medium / fast，默认 medium）和 grid（auto / 1 / 2 / 4 / 8，默认 auto）。

常规硬件检测针对主 FFmpeg 探测 `fruc_vulkan` 滤镜及 Vulkan 光流运行能力。不可用时下拉项置灰，选择后显示简明原因并恢复原选项；完整检测信息保留在诊断日志。状态栏显示红色叉，悬浮提示区分 FFmpeg 滤镜 / 版本限制、设备 / 驱动 / 网格限制及其他失败原因。能力检查必须针对当前设置；例如网格 8 而 support mask 为 0x7 时提示不支持，不能只因其他网格可用就放行。

AV1、HEVC、x264、H.264 NVENC 的已覆盖逐行 SDR 路线接入共享 FRUC 预处理。时间轴按音视频共同起点归一并恢复视频相对延迟；AV1 封装使用实际 IVF 探测结果。不叠加额外输出 -r/CFR 去补齐延迟首帧。不同容器、VFR、负起点或剪辑源仍应按具体素材验证，未测组合不能推断为同步通过。


#### 能力诊断

共享预检核对实际构建的 fps/perf/grid 选项及性能常量，保留设备 0 的小样本运行证据与错误；成功不等于实际输入或编码组合通过。任务日志保留 FFmpeg 版本、请求参数及实际返回的设备/网格，未报告的信息不推测。插帧选择与 FRUC 硬件状态 tooltip 共用简短摘要，不显示完整诊断日志或路径；失败时提示查看任务日志。参数默认仍 medium/auto；auto 由 FGS 解析为最大可用网格，时间轴策略保持。

FGS 的 auto 采用速度优先策略：检测当前设备支持集合后，选择最大可用网格，并以明确数值传给 FFmpeg。例如支持 1/2/4 时选择 4；FFmpeg 原生 auto 的“最细网格”语义不再直接使用。高级界面显示 AUTO 的解析值并隐藏已知不支持项；旧配置的不支持值会标注并要求改选。任务日志显示支持集合和实际选值。较粗网格减少向量与内存开销，画质影响因素材而异，可手选更细网格。没有增加上游未暴露的 hint 或 sc_threshold，也没有假定 Vulkan 可直接交给 NVENC。

## OpenSVPFlow · HDR 总体预设

主界面选择「OpenSVPFlow · HDR」后，可在高级设置或快捷小窗的「总体预设」选平滑或平衡。悬停可查看当前 SmoothFps 场景参数。HDR 高位深 OpenSVPFlow 插帧按后端区分输出文件名：`_SVP50C` 为 CPU10，`_SVP50G` 为 GPU16；SDR 原有 `_SVP50` 命名不变。右下角 `SVP-GPU` 使用与在线更新相同的 `vspipe` GPU 自检命令，悬停查看失败原因、点击主动刷新；其余硬件能力仍按缓存策略检测。

## MVUtensils · HDR

MVUtensils 是「插帧」中的独立 CPU 运动处理引擎，不属于视频增强。主界面插帧总开关启用整个模块；高级参数中的**启用插帧**可单独关闭，以源 CFR（VFR 按实际时间轴输出标称 CFR）独立或组合使用时域 Degrain 降噪、两种防抖（FFT 全局运动／运动矢量）和 FlowBlur 运动模糊。FlowFPS 支持分数目标帧率；FlowInter 支持 1–8 倍整数倍率的逐相位合成。各处理阶段共用运动分析实现，像素变换后重新计算矢量。高位深素材可选 8-bit 分析，合成仍用原位深。七种 SDR 诊断模式替换正常输出并保持源帧率，文件名含 `_Diag_`；遮罩使用 TV 范围、色度中性，拒绝 HDR 诊断输出。

固定原生插件复用私有 VapourSynth R82 / BestSource R21 环境，独立于 OpenSVPFlow DLL。当前文件传输为 P8 或 P10；P12 原生处理后显式转换 P10 再交编码器。解码原始 PTS 符合标称 CFR 网格（容许一个封装时基刻度）时保留原生快速路径。偏离网格的真实 VFR、流复制预览边界等依据相邻帧实际 PTS 在目标 CFR 网格上调度，插值使用原生 1/256 相位（FlowInter 通过可变相位 FlowFPS 图复用同一原生额外遮罩合成内核）；恢复与诊断按原始显示帧序和标称分析帧率处理，关闭插帧时 VFR 按实际时间选择帧输出标称 CFR，不输出 VFR。正常显示顺序使用 BestSource 索引时长；乱序或重复 PTS 按显示时间排序（同刻取最后一帧），末帧按标称时长计算。缺失 PTS 仅在其他帧足以证明 CFR 网格时推算；时间轴不明确或无法建立音频原点仍明确报错；隔行延用现有旁路。v5.9.0 起 Stable 随附已验收原生插件；缺少私有环境时使用 MVUtensils 依赖安装入口。快捷按钮打开独立高级参数，不改变其他插帧预设。Windows CI 已验证双界面及真实 x264/x265/Tritium SDR/PQ/HLG 输出、时序与音频；RTX 4080／617.14 实机通过 HEVC/AV1 倍频、H.264 恢复及 1080p25 SDR 画质/UI 验收。497 帧素材输出 994 帧（50fps），或关闭插帧后维持 497 帧；音频包哈希一致。该次素材和参数的编码阶段速度分别为 158.42 fps（FlowFPS）和 22.15 fps（Degrain 半径 2＋矢量防抖＋FlowBlur 30＋精细分析），并非普遍性能保证。改变像素的滤镜需要额外运动分析和 CPU 计算，高 CPU 负载属于正常现象；NVENC 加速编码而非 MVUtensils。未宣称 HDR NVIDIA 实机已验收。确切对应源码及哈希见 Stable 中 `_MVUtensils/SOURCE_AND_LICENSES.txt`。

## OccFGv3 · HDR

自 v5.9.2 起，FGS 将存储索引 7 的 OccFGv2 替换为 MPCVR-Plus 3.9 的 OccFGv3（固定提交 `22e9ecfc`）。旧预设和 `--interpolation=occfgv2` 继续兼容，新的命令行入口为 `--interpolation=occfgv3`。使用分块运动搜索和 15 层神经网络，保留 FGS 已验收的双向运动选项、颗粒感知、场景切换保护、Y4M 以及 CFR/VFR 时间轴；输出后缀变为 `_OccFGv3<fps>`。可选粗估计使用系统驱动的 NVOF，未具备该内部能力时使用上游 CoarseMean，不切换插帧算法。RIFE 混合模式未接入。RTX 4080 1080p SDR 实机验收（A23EBF9F／Windows CI 52964373650）确认画质优于 v2，NVOF 启用且最终时间轴校验通过；爆闪叠加细小物体遮挡仍逊于 VFG。测试的 60 秒素材在 72000/1001 fps 下单向耗时 20.386 秒，VFG Medium 耗时 22.530 秒；双向耗时 21.307 秒且该遮挡镜头效果下降，故仍推荐默认单向，保留双向选项。WARP 实际执行 SDR/PQ/HLG/VFR Shader，不代表 HDR、4K 或 T600 实机验收。正式版使用已验收运行库并提供对应源码与许可证。详见 `experiments/OccFGv3/README.md`。

## EchoFG · HDR

自 v5.2.15 起，EchoFG 的高级/快捷设置另有两个独立选项：

- **运动估计：单向（默认）/ 双向**。双向在每个需要合成的源帧对独立估计反向运动，并复用于该帧对的生成帧；可能改善遮挡和细线条，但增加 GPU 计算与显存开销。
- **抗颗粒运动分析：默认关闭**。Fixed5 五点可分离二项式低通（5×5）仅作用于运动分析亮度金字塔入口，不模糊原始合成输入，不主动移除源颗粒。重颗粒素材可按实际观感启用。

两项可任意组合，默认完全保留原版算法。使用原有分析缩放和切镜保护，不改变源格式准入、输出色彩或时间轴。真实素材盲测并不证明普遍收益，不作默认画质升级。研究记录见 [EchoFG 运动估计专项](https://github.com/rampageX/FilmGrain/blob/ff7a2fbe3a06621e6cf1ab6d09f7907959649ece/docs/todo/FGS_EchoFG_GrainAware_Motion_Project.md)。

**EchoFG · HDR** 与 OpenSVPFlow 为同级、独立插帧引擎，菜单位于 OccFGv3 · HDR 下方。使用 Direct3D 11 GPU 光流和帧合成，复用现有 Y4M 编码消费者及 HDR 输出策略，无需 VapourSynth/SVP 插件。`_EchoFG` 随 Windows 构建提供两个 EXE、25 个 Shader 和 MIT 许可证；高级/快捷设置可调整切镜阈值（0–100，默认 10）及分析缩放（2/4，默认 2）。选择 EchoFG 不改变 OpenSVPFlow 预设；输出文件名使用 `_EchoFG<fps>`。高级 GPU 预览显示源帧，不播放生成帧；实际插帧效果使用预览编码查看。当前生产准入以真实信号、格式和处理图为准，SDR P8 BT.709、PQ/HLG 4:2:0 P10/P12（P12 明确范围）；P12 硬解、HDR→SDR 联合硬解及其它尚未验证的组合不自动放开，不静默切换引擎或转软编。E9 HLG 保留与转 SDR、E10 4K SDR/H.264、PC/P12 PQ/HEVC 及 GUI PQ/AV1 预览均已实机及视觉验收。独立 PQ/AV1 测试器曾误拒绝正式 AV1 HDR 封装的第二个生产者，已有 GUI 实际编码证据，无需重测。E10b 已恢复 SDR Y4M 的 BT.709 标签，修复前后解码像素 SHA256 一致。原作者仓库删除后采用 MPCVR-Plus MIT 核心快照，来源及无法复核的原 revision 见 `experiments/EchoFG/UPSTREAM.txt`。本地源码可在 MSYS2 UCRT64 终端执行 `bash experiments/EchoFG/build_ucrt64.sh` 生成 `_EchoFG`（目标目录不得已存在）；不需要 VS2022。正式发布仍使用 Windows MSVC 构建。

## RIFE AI · HDR TensorRT GPU 插帧

Direct NVDEC 和 Special FFmpeg Filtered GPU 图共用生产核心，接入现有 H.264/HEVC/AV1 NVENC 参数、预览及队列。按实际图决定 GPU 驻留；已验收的 HDR 代码域效果允许明确记录的软件滤镜边界。支持已准入的 SDR、PQ/HLG 保留及 HDR→SDR；HDR AUTO 与实际生产判断一致。AV1 颗粒工坊使用参考槽元数据写入器映射实际显示帧，强度一次应用，无额外像素编码；普通 grav1synth 不变。RTX 4080 / SM89 和 T600 / SM75 已完成代表性实机验收；支持 9 个 FP16 模型，默认 4.6。T600 不支持 AV1 硬解/硬编；Direct 保留 1:1 SAR 保护。v5.5.0 起使用真实 PTS 支持 VFR，完整包时钟证明为 CFR 时沿用原快速路线。不自动降级插帧或硬件编码。安装见 [安装与工作流](FGS_Usage_and_Setup.zh-CN.md)。

TensorRT Engine 持久缓存（v5.9.3）：两条 RIFE 路线共用 FGS 根目录下的 `_RifeCache/tensorrt`。沿用固定上游的模型哈希、推理尺寸、GPU、TensorRT 版本及优化等级键；每任务仍独立创建 CUDA 上下文并验证 Engine。跨 Worker 串行访问缓存，失效的已有 Engine 重新构建一次。仅在全部 RIFE 任务停止时清理此缓存。RTX 4080 候选版 9C971D4C 实机验收：720p/1080p/2160p 的 Direct 和 Filtered 缓存命中后 Engine 就绪约 0.27–0.29 秒。正式版将独立 NVDEC Worker 不支持的源编码交由现有 Special FFmpeg CUDA 图处理，以实际硬解及像素格式能力为准；零对齐 MP4 预览保留编辑列表的负 PTS 关键帧预滚，并仅重试清理任务独占工作目录。MPEG-2/VP9、VFR、预览裁剪和清理已由维护者验收（363DE857／CI 52988450001）。

## NVEncC AI 的 HDR 支持

NVEncC AI 插帧支持通过 RTX 4080 测试的 10-bit HDR10(PQ)/HLG 路线：逐行 4:2:0、BT.2020 NCL、TV(Limited) 范围，HEVC/AV1 输出，Low/Medium/High 与整数 2–8 倍。依赖包含上游 [#811](https://github.com/rigaya/NVEnc/pull/811) HDR VFG 和 [#813 修复](https://github.com/rigaya/NVEnc/commit/36a0efba40a74b452351fcf88eaa92dc19b9c7d9) 的最新 NVEncC 构建；不再扫描 EXE 私有诊断字符串，也不为旧构建保留兼容分支。明确 PC(Full) 的 10-bit BT.2020 4:2:0 PQ/HLG 已扩展 VFG HDR 准入，实际能力与输出范围按生产路线判定；真正 12-bit/4:4:4 等不兼容输入仍按 HDR 输出策略处理，显式 PRESERVE 不转 SDR。已验证素材通过，不代表所有 HDR 静态 SEI 与音画时序组合均已验证。

## NVEncC 插帧

配置窗口可设置包含 `NVEncC64.exe` 的 **NVEncC 目录**。插帧新增 `NVEncC FRUC` 和 `NVEncC AI`，现有 OpenSVP/FRUC Vulkan 保留。未配置、未通过可选工具版本/帮助检查或已知硬件不支持时显示灰色，选择时说明原因。目录可留空，不影响其他功能。

可选工具的版本、帮助和设备列表在配置检查、打开插帧菜单或实际执行时按需读取，并按 NVEncC 路径/文件签名缓存。FGS EXE 更新不使该缓存失效，不增加启动硬件检测。通过此检查只表示功能入口存在，DLL 和实际输入的可用性由真实运行确认；失败停止，不更换引擎。

NVEncC FRUC 使用 8-bit SDR；NVEncC AI 还支持符合上述要求的 10-bit HDR 保留。高位深原生 SDR 和隔行输入维持原有保护，不静默降精度。HDR 选择 AUTO/转 SDR 时，沿用原有 HDR→SDR 前处理完成后再进入 NVEncC。当前 NVEncC 生产端明确使用软件解码 `avsw`，GPU 硬解开关不代表其已经通过硬解验证，日志记录软件回退。

NVEncC FRUC 使用现有目标帧率。AI 插帧只允许源帧率整数 2～8 倍，例如 `2x`、`3x`；23.976→60 等非整数倍率停止并提示，不用重复/丢帧补齐。高级→插帧提供 AI low/medium/high，默认 medium，切镜检测开启。预设、统一/独立队列和编码预览共用原生准备入口及设置快照。源 AV1 转 SVT 并替换外部参数颗粒的组合尚未验证 NVEncC 关闭源颗粒合成，因此该组合停止；不改变既有路线。

NVEncC 通过未压缩 **NUT 二进制内存管道**交回原编码核心，不做最终有损编码，也不添加测速用的 raw/NUT 整片落盘。HEVC/H.264/CPU 单次编码直接消费管道；AV1 已支持的直连路线不写整片 FFV1；不满足直连条件的 AV1 插帧缓存、CPU 多遍编码原有渲染缓存及 HDR→SDR 原有工作文件仍沿用并在任务后清理。此处并不承诺所有编码路线都没有中间文件。

状态条的 NVEncC 为独立分隔组，显示可选工具版本和检测状态；悬停查看 FRUC / AI 各自结果，点击仅刷新 NVEncC，不触发整机硬件重测。未配置显示灰色，启动只读取已有缓存。

## AV1 插帧直连

**AV1 NVENC＋NVEncC FRUC** 对符合直连条件的原生 SDR 及 HDR→SDR 工作文件使用 raw NUT 直连，取消整片 FFV1 中转，保留 IVF、参数颗粒、BT.709 色彩标记和音画起点补偿。需要包含上游 #813 修复的 NVEncC 构建，不再检测 Fork 指纹。NVEncC 由用户配置，不随 FGS 打包或自动替换；已知 NUT 管道尾部告警保留原日志。

v5.0.91 起，**AV1 NVENC＋NVEncC AI** 在既有 SDR/PQ/HLG 及 10-bit HDR 合同允许时，将 NVEncC 输出的 NUT 原始帧直接送入 AV1 编码，不再生成整片 FFV1 临时文件；保留 IVF、可选 grav1synth、音频 remux、起点补偿和原有 MDCV/CLLI 规则。其它保护性回退保持不变。

v5.0.90 起，**AV1 NVENC＋OpenSVPFlow** 在位深与 HDR Preserve 合同匹配、未启用 HDR→SDR 时，将 OpenSVPFlow 输出的 Y4M 直接送入 AV1 编码，不再写入整片 FFV1 临时视频；原 IVF→参数颗粒→remux、音视频起点补偿和已支持的 SDR／PQ／HLG 路线保留。其它插帧生产者按各自已实现的直连条件选择路线。

v5.0.89 起，**AV1 NVENC＋FRUC Vulkan** 在原安全门槛允许时，支持 MP4（包括 B 帧）与 MKV 输入直接插帧编码至 AV1 IVF，不再先生成整片 FFV1；仍由原始 IVF→remux／参数颗粒流程封装成品，保留音视频起点及 HDR P010 信令。其他滤镜组合继续遵守既有保护限制。

## 输出实时预览

默认在开始编码时自动打开独立窗口。右键「输出预览」或打开「高级 → 其它」可关闭自动打开。左键可随时打开预览。关闭自动打开且启动队列时窗口未打开，普通 MP4 在封装完成后出画，MKV 仍可读正在写入的成片。窗口独立取样并比较原片与编码输出。默认用滑动分割线，按空格切换左右并排，方向键可移动分割线。编码中的 MKV 从输出文件取帧。普通 MP4 同时将已编码的视频包写入同目录临时 MKV，供预览取帧，任务结束后清理。需要单独合成颗粒或重封装的路线在最终输出阶段开始预览。两侧分别按各自的场序和色彩标记取帧。隔行先反交错，PQ／HLG 转为 SDR 显示。

## 色彩纠正与 LUT 实时预览

主界面 **电影风格 / LUT 图库** 区域提供 **LUT 工坊** 按钮。选定当前帧后，可用「参考图片…」自动匹配并填入 12 项参数，也可逐项手动调整。曝光以 0.05 EV 递增，其余以 1 递增。匹配强度默认 35%，可在 0–100% 间修改并立即重新匹配。三页滑杆用右侧 ↺ 单项复位，各页「重置」恢复本页数值。色彩纠正和风格迁移均直接导出 33³ .cube，可合成当前启用的 LUT。

「旧版色彩纠正」保留原有调色方式，既有预设可以继续加载原参数。旧版参数范围如下。

- 对比度：-2.00–2.00，默认 1.00；
- 亮度：-1.00–1.00，默认 0.00；
- 饱和度：0.00–3.00，默认 1.00；
- Gamma：0.01–3.00，默认 1.00；
- 黑白模式：独立开关；
- 所有数值步进均为 0.01；右侧 ↺ 可单独恢复默认值。

预览画面按当前屏幕工作区调整。时间线支持单击直接跳转到所点位置、拖动滑块连续定位；获得焦点后按左右方向键逐帧微调（VFR 按名义帧率步进）；“按住查看原图”可临时旁路色彩纠正和 LUT，方便比较。

色彩纠正、经典胶片、风格迁移共用「按住查看原图」和「全部重置」；也可以在此窗口内**按住空格查看原图、松开恢复效果**。双击视频画面切换适应窗口／源像素 **1:1** 预览，在 1:1 模式按住鼠标左键可拖动画面（不会修改正式输出的缩放或裁剪）。LUT 强度滑杆为无刻度的 1% 步进。

1:1 模式缓存**完整的源像素预览帧**；拖动时只改变显示坐标，不重复启动 FFmpeg、解码、重算 LUT 或上传 GPU 纹理。Windows 图形加速可用时由 WPF/D3D 合成显示，其他环境回退至缓存画面的 GDI 绘制。更换视频时间或调色参数仍由现有 FFmpeg 滤镜生成新帧，确保与正式编码使用相同的调色算法；首次进入 1:1 或调整参数时处理完整分辨率，可能比普通预览耗时。此显示优化不改变 GPU 高级预览（libplacebo+D3D11）或任何正式编码链路。

工坊复用 LUT 图库，强度按 1% 步进（0% 关闭 LUT 效果）。风格迁移页选图后自动匹配，可调总强度、色彩匹配和明暗曲线。主界面 C／L／S 分别表示色彩纠正、经典胶片、风格迁移。高级 GPU 预览的合成调色强度与开关仅供对照，独立 LUT 可回传。点击“应用”后，LUT 路径、启用状态和强度同步回主界面；点击“取消”不会覆盖主界面原设置。

右键主界面的 **LUT 工坊** 按钮选择 **大界面**，可在屏幕空间允许时进一步放大预览。调色和经典胶片导出均默认打开 LUT 根目录下的 `FGS_FilmLUT`。色彩纠正参数与该界面选项都保存在 `FilmGrain_Config.ini`。启用色彩纠正的输出文件增加 `_CC` 标识。

## LUT Gallery 与 Film Look

默认 LUT 根目录：

```text
E:\Adobe Portable\LUTs
```

.NET 配置页和图库内的预览操作直接调度 FFmpeg，生成缩略图与Gallery索引。纯1D CUBE明确标记不支持，不送入lut3d。

主界面 LUT 复选框旁显示所选模式：绿色 `(GPU)` 或黄色 `(CPU)`；右键切换，实际编码路线仍以日志为准。

Gallery 支持：

- 全部 LUT、最近使用和我的最爱；
- 搜索、文件夹筛选与缩略图；搜索支持任意顺序的多个关键词、大小写及空格/连字符等分隔符（如 `250 K` 可找到 Kodak Vision3 250D）。所有关键词须匹配名称或相对路径，单字母关键词匹配词首；原连续子串查询仍有效。此规则仅用于图库筛选，不改变 LUT 与胶片颗粒的严格型号匹配；
- 每页固定第一格为未经 LUT 处理的参考原图，其余最多 23 格为 LUT；原图不参与搜索、收藏、最近使用与 LUT 数量统计，可双击查看大图；
- 页码下拉、上一页 / 下一页、PageUp / PageDown；
- 右键菜单、收藏、双击打开完整尺寸预览图（使用系统关联的图片查看器）、Enter 或「使用选中的 LUT」应用与 Esc 取消；
- 0% / 25% / 50% / 75% / 100% LUT 强度，0%关闭效果；
- Resolve CUBE 兼容处理与 tetrahedral 插值。

### LUT 工坊与色彩纠正（SDR 胶片模型）

主界面提供并列的「LUT 图库」与「LUT 工坊」入口。「LUT 工坊」打开现有选帧预览和色彩纠正窗口，右侧可在「色彩纠正」「经典胶片」两页切换，调整能够共同作用于画面。经典胶片提供五套经典负片＋电影正片组合：Kodak Vision3 50D／250D／500T 配 2383、Vision3 500T 配 2393，以及 Fuji Eterna 500 配 3513DI。仅保留曝光、冷暖、饱和度三个胶片滑杆；LUT 强度共用预览窗口原有滑杆。

「应用」直接将当前效果带回主界面，**不强制保存文件**；「保存 LUT…」单独生成可复用的 `.cube` 与 `.film.json` 编辑配方，**不自动应用**。导出的 `.cube` 始终为完整胶片效果，配方记录当前强度，避免再次通过 FGS 的 LUT 强度滑杆时重复叠加。未保存直接应用的 LUT 为程序运行期临时文件，关闭 FGS 后失效；需要跨次运行复用时请手动保存。

五套基准 LUT 来自 [Spectral Film LUT](https://github.com/JanLohse/spectral_film_lut) v0.18.13 的光谱引擎离线计算，运行时无需 Python / Qt 或其约 200MB 独立程序；许可及生成来源见 `_LUT_Tools/FilmLut/`。创意滑杆不重新计算光谱模型。五套 LUT 原本按 SDR BT.709／Gamma 2.4 制作。HDR 保留路线直接在 PQ／HLG 信号上应用同一套风格曲线，保留源传递函数。正式编码继续走既有 `lut3d` 管线，无额外中间视频文件。

### 参考图

出厂参考图：

```text
_LUT_Tools\LUT_Reference_Default.jpg
```

在 Gallery 中选择“更换参考图”后，会生成：

```text
_LUT_Tools\LUT_Reference_Current.jpg
```

之后 Gallery 全量重建、GUI 配置页补建缺失缩略图以及独立预览生成器都优先使用当前参考图；不存在时才回退默认图。

`LUT_Reference_Current.jpg` 属于用户运行时状态，正式发布包默认不预置。

### 更新预览图

Gallery 可以直接同步预览：

- 补建新增或缺失的 LUT 预览，并重新生成早于源 LUT 或当前参考图修改时间的预览；
- 已存在的有效预览不重复生成；
- 对已删除源 LUT 的对应生成预览执行受限清理，仅处理预期生成目录和命名，不扫描删除无关文件；
- 不递归删除预览目录；
- 更新后立即刷新匹配数量和当前总数。

### 智能过滤

智能过滤的目标是从大型 LUT 库中**隐藏高置信度的纯技术转换 LUT**，而不是删除任何文件。

分类结果：

```text
Technical
Combined
Creative
Keep
```

只有 `Technical` 会被隐藏；`Combined / Creative / Keep` 继续显示。

判断会综合 `.cube` 文件头、文件名和目录上下文，例如：

```text
Input / Output Color Space
Utility / Technical / Transform / Conversion
CST / IDT / ODT
Log → Rec.709
Tone Map / Gamut Map
Full / Legal Range
Shaper
```

同时会跨文件识别 Creative Family：同一个创意 Look 如果同时有 S-Log3、V-Log、LogC、Rec.709 等多个输入适配版本，则优先判为 Combined 并保留，避免把内部包含技术转换的创意 LUT 当成纯 Utility LUT。

智能过滤：

- 不移动 LUT；
- 不删除 LUT；
- 不重命名 LUT；
- 只改变 Gallery 当前显示；
- 报告写入 `<LUT_ROOT>\_LUT_PREVIEWS\_LUT_SMART_FILTER_REPORT.csv`。

### 最近使用与我的最爱

LUT Gallery 是 Recent / Favorites 数据的主要维护界面。Studio 主界面的两个下拉列表读取这些数据并复用 Gallery 缩略图。

Recent 保持去重并限制数量；从 Gallery 正式选择 LUT 时更新 Recent，从 Studio 的 Favorites 选择 LUT 后则在实际开始编码时登记 Recent。

## 图库固定模式与收藏位置
固定界面按当前卡片尺寸与实际可用区域判断整页容量，不以 1610×950 等固定外框尺寸为门槛。固定状态下滚轮继续循环翻页；最小化及布局调整的短暂尺寸变化不解除固定。关闭后保存内容区域尺寸，重新打开时恢复；旧外框尺寸仍兼容。

普通目录和最近使用中，点击星标仅更新收藏状态，保留目录、搜索、页码与当前卡片；在“我的最爱”取消收藏后仍停留当前页，末页为空时退到最后一个有效页。目录弹出列表与滚动条跟随深浅主题。


收藏后星标显示黄色实心星，取消收藏恢复空心星。主界面右下角版本号可点击打开项目 GitHub 主页。配置页主 FFmpeg 与特殊版 FFmpeg 标签旁的 `[?]` 分别打开原有 Windows Stable 下载页及 SVT-AV1-Tritium 特殊构建下载页面；FGS 自编版在 [rampageX/FFmpeg Releases](https://github.com/rampageX/FFmpeg/releases) 提供，悬停可查看网址。

## LUT 强度与四档对照

普通3D CUBE的100%强度直接使用LUT结果，不再保留原图分流和逐帧混合。25%/50%/75%先生成已降低强度的临时LUT，再按100%方式应用；原LUT文件不修改，不增加视频中间文件。带一维整形表的特殊组合LUT保留原混合方式。

主界面LUT小图带1像素灰色边框，下方居中显示“目录-名称”（去掉扩展名）。小图使用图库当前参考图，缺省时使用内置参考图，并跟随强度滑杆更新；强度滑杆与百分比整体居中，提供0%/25%/50%/75%/100%，0%跳过LUT处理并显示未套LUT的参考图；后台合并快速切换请求并缓存结果。

在LUT四档对照中点击任一档确认，或在调色窗口点击确定后，最后成功预览时刻的原始视频帧成为当前主窗口的“临时参考图”。参考帧不含调色和LUT；HDR帧转换为SDR供缩略图显示。主界面切换强度、最近使用、我的最爱，或进入图库选择其他LUT返回后，均使用此图重新生成小图；再次确认其他对照帧或调色预览帧才替换。取消或没有成功预览帧时不替换。临时参考图不会修改图库参考图或配置，关闭主窗口后清理。

点击小图，从当前已探测视频随机截取一帧，生成25%、50%、75%、100%四格对照。可以拖动时间轴或输入HH:MM:SS后点击生成，也可按回车更新。默认全图缩放显示，可查看原图、切换1:1居中或点击档位回填并启用LUT。四格共用同一基础帧，仅比较LUT，不叠加颗粒和调色；隔行输入先反交错，HDR 保留路线先应用对应 HDR LUT，再转 SDR 供预览。调色窗口的LUT预览也使用相同临时LUT强度处理。

## GPU Normalized LUT 的混合处理

HEVC NVENC 的 HDR→SDR＋NVEncC AI 在符合实际 Vulkan/P010→CUDA 能力及处理图约束时，支持 GPU Normalized LUT，叠加扫描 Grain Plate，并可使用 Expand Canvas。沿用 HDR→SDR 前处理及 8-bit AI NUT，后续按 BT.709 TV 处理，GPU LUT、Plate 和外扩合成后直通 CUDA/NVENC，保留原音轨及画面时间轴。高级 GPU 预览支持该外扩混合组合，仍为静帧及 seek 交互；精确 Normalized LUT 以四档 LUT 对照及正式编码为准。

AV1 NVENC 的 GPU Normalized LUT 在符合实际处理图、CUBE 与硬件互操作准入时，支持 SDR Resize/Crop、Classic Overlay、Expand Canvas 和 AV1 Film Grain metadata 的已验证组合，以及 PQ/HLG 转 SDR 后的 LUT、NVEncC AI 与 Classic Overlay 混合路线。LUT 后的 GPU 合成直通 CUDA/AV1 NVENC，保留原有 IVF、grav1synth 和音轨封装策略。高级预览使用现有静帧及 Seek 渲染器；精确 Normalized LUT 以正式编码及对应对照工具为准。超出 [0,1] 的 CUBE RGB 节点不符合当前 Normalized LUT 准入，既有 CPU 路线保留。

AV1 NVENC 保留 HDR 时，TV 范围 PQ/HLG 的 GPU Normalized LUT 可与已验收的 Resize/Crop、Classic Overlay 和 Expand Canvas 组合；PC 范围 PQ/HLG 支持独立 GPU LUT。独立 HDR LUT 四档对照与高级 GPU 单帧预览使用源域 Normalized LUT，四档对照转 SDR 显示。SDR BT.709 TV 的 GPU LUT + Digital Grain 使用 Vulkan Nearest NV12 量化，颗粒处理后直通 CUDA/NVENC，消除 LUT 与颗粒之间的整帧 CPU 回读。SDR Digital Grain 支持 GPU Classic Overlay 及 Expand Canvas。

## 高级 GPU 实时预览（独立窗口）

颗粒区域的「高级预览调整…」打开独立的 GPU 单帧交互窗口，可同时调整 **颗粒强度与 3D LUT 强度**，直接拖动滑杆观察变化。支持 AV1／SVT-AV1 的内置胶片预设及已选 Grain Table，以及 HEVC／H.264／x264／SVT 像素扫描模式使用的 Grain Plate（MOV）。FGSIM 支持 Light／Normal／Medium／Heavy 四档，Digital Grain 支持 0.15–1.00（0.05 步进）。也可只预览 3D LUT。AV1 参数颗粒按 1% 步进调整，扫描 Grain Plate 为 15%–100%（5% 步进），LUT 为 0%–100%（1% 步进）。点击「应用到 FGS」才回传选项，直接关闭或取消不修改主界面参数。

AV1 NVENC Grain Plate 的高级预览可查看裁剪／缩放、PQ／HLG 保留或转 SDR、Classic Overlay、Expand Canvas 和实时 LUT／Grade。启用颗粒后打开「高级预览调整…」。素材缺少时长时仅显示首帧。 未知时长的隔行、HDR 和混合处理仍按生产准入检查。普通逐行 SDR Matroska 在保持源帧率、输出 MKV 的条件下，可走 AV1 Grain Plate 全片编码，循环颗粒由主视频结束信号限定。精确 LUT、插帧、烧录字幕及后置电影黑边请使用输出预览查看。

打开时自动选择适合当前片长的随机帧；底部可输入时间码、随机换帧、单击时间轴跳转到指定位置，时间轴获得焦点后可按左右方向键逐帧微调（VFR 按名义帧率步进）。窗口会记住上次位置、大小和最大化状态，并在多屏布局变化时避免跑出屏幕。**拖动滑杆**使用 libplacebo／D3D11 GPU 实时重绘，不重新抽取视频；**换帧**仍使用 FFmpeg 解码一次原片，扫描颗粒则同步抽取对应的循环 Grain Plate 帧。短时、规则的 ProRes Grain Plate（10-bit 4:2:2、10/12-bit 4:4:4 及支持的 Alpha 像素格式）在首次抽帧与换帧时使用快速循环定位；不满足时间轴校验条件时保留普通循环定位。此前 RTX 4080 用户测试中，颗粒抽帧从约 3–4.5 秒降至约 0.28 秒；原片抽帧时间随素材和硬件变化，不能把换帧延迟等同于滑杆渲染延迟。

支持已验证的逐行 **SDR BT.709 PC/TV、BT.601 PAL/NTSC 及常见未标注 SDR**，以及逐行或隔行 **HDR BT.2020 PQ／HLG**。SDR 预览按实际信号转换到 BT.709 TV P10，缺失标签使用有效信号默认解释；预览转换不改变编码输出范围。隔行 HDR 在首次抽帧和换帧时按场序反交错，再上传 10-bit 逐行帧。Windows HDR 显示启用时请求 HDR 交换链，否则在 GPU 上映射为 SDR 显示。保留 HDR 的兼容组合也可预览 FGSIM 和 Digital Grain。Digital Grain 在首次抽帧及换帧时生成固定种子的噪声底图。当前不提供隔行 SDR、ISO 实时模型生成、AV1 不重编码路线或连续视频播放。纯 3D `.cube` LUT 可用，1D／复合 LUT 暂不支持。GPU 窗口用于交互判断颗粒和色调，处理顺序与正式编码存在差异，不能承诺逐像素一致；最终画质以原有编码预览和正式输出为准。原有四档颗粒／LUT 预览保留。明确 BT.601 的 HEVC NVENC GPU Normalized LUT 四档预览与正式编码使用同一源域 LUT 核心，预览显示转换为 BT.709，不改变编码输出标签或范围。只预览 LUT、色彩纠正、HDR 或边框时无需启用颗粒；HDR→SDR 可独立使用高级预览，首帧与换帧沿用同一色调映射滤镜，不要求启用边框或 LUT；已选边框仍遵循原组合限制。Grain Plate／AV1 参数颗粒预览需启用对应颗粒。

### VFR 插帧（v5.5.0）

RIFE、EchoFG 和 OccFGv3 依据实际显示帧的 PTS 及末帧持续时间生成目标有理数帧率的 CFR 视频，不以平均 FPS 重排源时间轴。保持原音轨相对时间、按最终帧数和 CFR 格点检查输出。AV1、HDR、预览及队列均复用已验收路线；适用范围仍受实际解码、编码、信号与互操作能力限制。高级 GPU 源帧预览不播放生成帧。参见 [VFR 专项验收记录](https://github.com/rampageX/FilmGrain/blob/ff7a2fbe3a06621e6cf1ab6d09f7907959649ece/docs/todo/FGS_EchoFG_RIFE_VFR_TODO.md)。

### 插帧兼容性（v5.9.3）

共用 MP4/MOV/M4V 预览对负 PTS edit-list preroll 保留原关键包、时间戳及丢弃标记并校验。已登记任务临时文件和空目录有界重试与日志，不扫持久缓存。NVEncC AI 的原始整数倍率规划帧率在预览重新探测时冻结，NUT/FFV1 消费端保留不规则时间戳而非强制名义输出节拍。任务所有的临时预览源不写 OpenSVPFlow/MVUtensils 的持久 BestSource 索引。保留现有设备/格式门槛与 NVEncC FRUC 引擎行为。OpenSVPFlow 真 VFR 按实际 PTS 和 1/256 原生相位合成，保留 CFR 快路径。流式 HDR→SDR Y4M 的 VFR 路线暂不开放。EchoFG/OccFGv3 对明确标记且支持的非 BT.709 P8 SDR 实际转换至 BT.709 TV。维护者已验收 E71096FF（CI 53065045504），未测试组合不标记为已验收。
