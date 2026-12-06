Warning: truncated output (original token count: 38719)
Total output lines: 1723

# Film Grain Studio

> **Film Grain Studio v5.2.10 · Stable · .NET Native-only。** AV1、HEVC、x264、H.264 NVENC使用当前.NET原生实现；历史版本变化见 [CHANGELOG.md](CHANGELOG.md)。

<table>
  <tr>
    <td width="50%" align="center"><a href="images/Film_Grain_Studio.jpg"><img src="images/Film_Grain_Studio.jpg" width="100%" alt="Original"></a></td>
    <td width="50%" align="center"><a href="images/Film_Grain_Studio_Dark.jpg"><img src="images/Film_Grain_Studio_Dark.jpg" width="100%" alt="Dark Mode"></a></td>
  </tr>
</table>

---

基于 **FFmpeg、NVIDIA NVENC、libx264 与 grav1synth** 的 Windows 视频处理工具。同一发行包内提供 Classic（`FilmGrain_Studio.exe`）和 Compact（`FilmGrain_Studio_Compact.exe`）两个 .NET 图形界面入口，支持向 EXE 传入或拖入视频文件。两者共享编码核心、配置及所有资源，主窗口位置和尺寸分别记忆，不同时运行。

Film Grain Studio 的目标不是只提供一种“加颗粒”方法，而是把几种不同思路的 Film Grain 处理方式统一到同一套工作流中：可以使用 AV1 Film Grain metadata，也可以把真实扫描 Grain Plate、数字颗粒或 GPU Film Grain 直接烘焙进像素；同时保留 HDR、LUT、反交错、插帧、字幕、Cinematic Style、自动码率和多文件处理。

NVEncC AI 插帧支持通过 RTX 4080 测试的 10-bit HDR10(PQ)/HLG 路线：逐行 4:2:0、BT.2020 NCL、TV(Limited) 范围，HEVC/AV1 输出，Low/Medium/High 与整数 2–8 倍。依赖包含上游 [#811](https://github.com/rigaya/NVEnc/pull/811) HDR VFG 和 [#813 修复](https://github.com/rigaya/NVEnc/commit/36a0efba40a74b452351fcf88eaa92dc19b9c7d9) 的最新 NVEncC 构建；不再扫描 EXE 私有诊断字符串，也不为旧构建保留兼容分支。明确 PC(Full) 的 10-bit BT.2020 4:2:0 PQ/HLG 已扩展 VFG HDR 准入，实际能力与输出范围按生产路线判定；真正 12-bit/4:4:4 等不兼容输入仍按 HDR 输出策略处理，显式 PRESERVE 不转 SDR。已验证素材通过，不代表所有 HDR 静态 SEI 与音画时序组合均已验证。

HEVC NVENC 的 HDR→SDR＋NVEncC AI 在符合实际 Vulkan/P010→CUDA 能力及处理图约束时，支持 GPU Normalized LUT，叠加扫描 Grain Plate，并可使用 Expand Canvas。沿用 HDR→SDR 前处理及 8-bit AI NUT，后续按 BT.709 TV 处理，GPU LUT、Plate 和外扩合成后直通 CUDA/NVENC，保留原音轨及画面时间轴。高级 GPU 预览支持该外扩混合组合，仍为静帧及 seek 交互；精确 Normalized LUT 以四档 LUT 对照及正式编码为准。

AV1 NVENC 的 GPU Normalized LUT 在符合实际处理图、CUBE 与硬件互操作准入时，支持 SDR Resize/Crop、Classic Overlay、Expand Canvas 和 AV1 Film Grain metadata 的已验证组合，以及 PQ/HLG 转 SDR 后的 LUT、NVEncC AI 与 Classic Overlay 混合路线。LUT 后的 GPU 合成直通 CUDA/AV1 NVENC，保留原有 IVF、grav1synth 和音轨封装策略。高级预览使用现有静帧及 Seek 渲染器；精确 Normalized LUT 以正式编码及对应对照工具为准。超出 [0,1] 的 CUBE RGB 节点不符合当前 Normalized LUT 准入，既有 CPU 路线保留。

AV1 NVENC 保留 HDR 时，TV 范围 PQ/HLG 的 GPU Normalized LUT 可与已验收的 Resize/Crop、Classic Overlay 和 Expand Canvas 组合；PC 范围 PQ/HLG 支持独立 GPU LUT。独立 HDR LUT 四档对照与高级 GPU 单帧预览使用源域 Normalized LUT，四档对照转 SDR 显示。SDR BT.709 TV 的 GPU LUT + Digital Grain 使用 Vulkan Nearest NV12 量化，颗粒处理后直通 CUDA/NVENC，消除 LUT 与颗粒之间的整帧 CPU 回读。SDR Digital Grain 支持 GPU Classic Overlay 及 Expand Canvas。

AV1 NVENC 的扫描 Grain Plate 直接合成至 P010 像素，复用 MOV 扫描、循环、缩放和连续强度调节。正式编码及预览编码已扩展至 Cinematic Frame、Resize/Crop、CPU/GPU LUT、Bilateral、色彩纠正、Grade、字幕、Classic Overlay、Expand Canvas、PQ/HLG Preserve（包括 PC Range 边框）与 HDR→SDR；支持符合各自能力条件的 OpenSVPFlow、EchoFG、FRUC Vulkan、NVEncC AI / FRUC 及 BWDIF CUDA / Vulkan、W3FDIF。先处理画面再按有效几何缩放 Plate，保留实际色彩信号和独立时钟；Vulkan 合成后直通 CUDA/AV1 Main10，沿用 IVF/remux 和音轨策略，不添加 AV1 metadata grain。需要 AV1 NVENC、Vulkan P010→CUDA 互操作能力、有效偶数尺寸、兼容纹理及可确定的有限时长；不静默转软编。高级 GPU 单帧混合预览仍按已验证范围使用，新增组合及未知时长素材的 EOF 安全准入见 [当前待办](docs/todo/FGS_Route_Liberation_TODO.md)。

主界面选择「OpenSVPFlow · HDR」后，可在高级设置或快捷小窗的「总体预设」选平滑或平衡。悬停可查看当前 SmoothFps 场景参数。HDR 高位深 OpenSVPFlow 插帧按后端区分输出文件名：`_SVP50C` 为 CPU10，`_SVP50G` 为 GPU16；SDR 原有 `_SVP50` 命名不变。右下角 `SVP-GPU` 使用与在线更新相同的 `vspipe` GPU 自检命令，悬停查看失败原因、点击主动刷新；其余硬件能力仍按缓存策略检测。

**EchoFG · HDR** 与 OpenSVPFlow 为同级、独立插帧引擎，菜单位于 OpenSVPFlow · HDR 下方。使用 Direct3D 11 GPU 光流和帧合成，复用现有 Y4M 编码消费者及 HDR 输出策略，无需 VapourSynth/SVP 插件。`_EchoFG` 随 Windows 构建提供两个 EXE、25 个 Shader 和 MIT 许可证；高级/快捷设置可调整切镜阈值（0–100，默认 10）及分析缩放（2/4，默认 2）。选择 EchoFG 不改变 OpenSVPFlow 预设；输出文件名使用 `_EchoFG<fps>`。高级 GPU 预览显示源帧，不播放生成帧；实际插帧效果使用预览编码查看。当前生产准入以真实信号、格式和处理图为准，SDR P8 BT.709、PQ/HLG 4:2:0 P10/P12（P12 明确范围）；P12 硬解、HDR→SDR 联合硬解及其它尚未验证的组合不自动放开，不静默切换引擎或转软编。E9 HLG 保留与转 SDR、E10 4K SDR/H.264、PC/P12 PQ/HEVC 及 GUI PQ/AV1 预览均已实机及视觉验收。独立 PQ/AV1 测试器曾误拒绝正式 AV1 HDR 封装的第二个生产者，已有 GUI 实际编码证据，无需重测。E10b 已恢复 SDR Y4M 的 BT.709 标签，修复前后解码像素 SHA256 一致。原作者仓库删除后采用 MPCVR-Plus MIT 核心快照，来源及无法复核的原 revision 见 `experiments/EchoFG/UPSTREAM.txt`。本地源码可在 MSYS2 UCRT64 终端执行 `bash experiments/EchoFG/build_ucrt64.sh` 生成 `_EchoFG`（目标目录不得已存在）；不需要 VS2022。正式发布仍使用 Windows MSVC 构建。

主界面提供 AV1 / HEVC / H264 三个编码家族，勾选旁边 CPU 开关切换软件编码：

| 编码家族 | 硬件方式 | CPU 方式 | Film Grain |
|---|---|---|---|
| **AV1** | AV1 Main10 NVENC | SVT-AV1-HDR，10bit | 两种后端支持 Film Preset / Photon ISO / Grain Table 参数颗粒及 Digital / FGSIM / 扫描 Grain Plate |
| **HEVC** | HEVC Main10 NVENC | x265，10bit | 数字颗粒、FGSIM、真实扫描 Grain Plate |
| **H264** | H.264 NVENC High，8bit | x264，可选 High10 | 数字颗粒、FGSIM、真实扫描 Grain Plate |

SVT / x265 提供 VBR 与 CRF；x264 沿用单遍／两遍／三遍 VBR。CPU 表示最终压缩编码使用软件，插帧、扫描颗粒或 HDR 转 SDR 等前处理仍可能使用 GPU。SVT / x265 支持 SDR 与 HDR 转 SDR。SVT 默认保留 HDR，已知 SDR 处理及显式转 SDR 除外，详见 HDR 章节说明；x265 同样默认保留 HDR。

默认配置为 **AV1 Main10 + MP4 + AAC 256k**，输出帧率默认「保持原帧率」。已保存预设按预设自己的帧率选择恢复。

默认统一选择 AV1 家族：支持 NVENC AV1 时使用 NVENC，否则选择 CPU·SVT。依赖缺失时明确报错。已保存的显式预设和队列选择保持原值。

### 画面缩放（Resize）

「前处理」包含「滤波」与「缩放」两页，说明文字沿用统一的次要文字配色；恢复默认值仅作用于当前页。在「缩放」页选择 720p / 1080p / 1440p / 2160p 或自定义宽高；默认关闭。使用 Vulkan/libplacebo Lanczos，缺少支持时明确报错，不自动替换算法。首次检查按 FFmpeg 文件身份缓存，不因打开设置重复探测。

保持显示宽高比默认开启：指定尺寸表示边界框，不补边、不额外裁剪。3840×1600 缩至 1080p 输出 1920×800；1080×1920 竖屏输出 608×1080。自定义尺寸取消保持比例后才允许拉伸；输出采用偶数尺寸及方形像素。现有画幅裁剪先于缩放，遮黑边坐标按比例换算。

Resize 在现有反交错、插帧和 HDR 转换阶段之后，在新增颗粒之前执行；bilateral 位于 Resize 之前，调色与 LUT 位于之后。输出文件名附带 `_RS宽x高`；自动码率、颗粒缓冲区和字幕布局使用最终尺寸。已有原片颗粒会随画面缩放，新增颗粒在输出尺寸下生成。

统一/独立配置、简单/完整预设、编码预览及四档颗粒预览共用缩放参数核心。四档 1:1 显示输出像素；旧预设没有 Resize 字段时关闭 Resize。不重编码替换 AV1 颗粒与独立颗粒烘焙不支持此变换，需使用主编码流程。

HDR 保留不额外启用 Tonemap；HDR→SDR 沿用既有处理路径。CPU 编码仍可使用 GPU 缩放。Windows 构建、典型缩放与 HEVC PQ/HLG 标签检查及用户人工验收已通过；结论限于已测组合。


主界面提供整机 CPU、GPU、物理内存及专用显存监控。CPU 优先使用任务管理器对应的 Processor Utility 口径，不可用时回退时间占用口径。GPU 优先显示当前监控显卡的 Windows 最忙引擎占用；悬停可查看设备名称和统计来源，`GPU*` 表示已回退 NVIDIA NVML 口径，与任务管理器可能存在差异。

任务日志区右侧提供实时编码监控：目标 CQ/CRF/VBR、编码器反馈 Q、FPS、Speed、ETA、视频位置、编码输出大小及当前文件耗时。反馈 Q 与设定 CQ 的含义不同，无有效反馈显示“—”。绿色曲线表示按输出字节与视频时间差计算的区间码率，保留最近 240 个采样点；码率包含当前输出流的封装数据，受写入缓冲影响，不是逐帧码率。AV1 后续写颗粒和封装阶段保留编码统计，完成后保留曲线；“编码输出”指编码阶段输出大小，可能与最终文件大小不同。

颗粒四档预览打开后自动随机选点生成画面，也可通过时间轴或精确时间重新选择片段；按当前界面语言显示，并可点击档位应用颗粒强度。

### NVENC CQ 目标质量模式

AV1 NVENC、HEVC NVENC 和 H.264 NVENC 可在主窗口的多引擎并行旁勾选 **CQ 模式**。下方的“视频码率”会切换为“目标质量 CQ”，可选择或直接输入数值。取消勾选恢复该编码器之前的 VBR 码率和自动状态；三个编码器各自保存 CQ 开关与数值，独立文件配置也分别保存。

- CQ 数值越小，目标质量越高，输出码率和体积随内容变化；它不是恒定 QP，也不保证固定体积。CQ 默认勾选现有的“自动”复选框，数值框直接显示推荐值：AV1 25、HEVC 22、H.264 20，作为兼顾画质与体积的经验起点，已有手动数值保持不变。自动推荐在高动态、启用颗粒时各降低 1；手动数值不随这些选项改变。推荐不承诺视觉无损，也不从分辨率或源码率猜测内容复杂度。
- HEVC / H.264 的FGS 数值目标为 1–51（可输入小数）；AV1 为 1–63，旧 FFmpeg 可能仅支持到 51。实际任务按所用 FFmpeg 的编码器帮助核对范围，不支持时停止并说明原因。0 在 FFmpeg 中表示自动，FGS 不将其作为数值目标。
- CQ 使用 `-rc vbr -cq N -b:v 0`，不套用 VBR 的码率策略。高级设置内，各路独立提供 CQ 码率上限普通文本框，默认开启：AV1 80、HEVC 100、H.264 120 Mbps；可修改（1–2000 Mbps）或取消勾选。启用时传入 `-maxrate NM -bufsize 2NM`，提供 2 秒 VBV 缓冲；禁用时不传自定义上限及缓冲参数。上限可能使复杂画面达不到目标质量，不保证体积或播放器兼容性。CQ 与 VBR 复用原“自动”复选框，各自保存自动状态和手动值。勾选时显示实际推荐数值，取消后恢复上次手填数值；直接输入会取消自动。CQ 列表中不包含 AUTO。
- 速度 / 质量、Multipass、SAQ / TAQ、B 帧 / B 参考、Lookahead 和 SFE 继续按各自原有能力检查与限制工作。CQ 不绕过硬件限制；手动 CQ 不因颗粒开关或 FGSIM 预设改变；自动推荐仅按通用颗粒总开关调整，不读取 FGSIM 档位。
- 每路提供 7 个可编辑数值，下面按“质量优先 → 均衡 → 小体积”列出。需要更细控制可手填合法小数；低数值用于更重视细节的素材，高数值适合更重视空间的日常视频，应先短预览。

| 编码器 | 质量优先 | 均衡起点 | 小体积 |
| --- | --- | --- | --- |
| AV1 | 20、22 | 24、25、26 | 28、30 |
| HEVC | 18、20 | 21、22、23 | 24、26 |
| H.264 | 16、18 | 19、20、21 | 22、24 |

- 输出文件以 `_CQ23` 等标识目标质量，VBR 仍以原来的 `码率k` 命名。完整任务日志记录模式、用户质量和实际命令。
- 旧配置未包含新设置时仍使用 VBR。x264、不重编码添加 AV1 颗粒和独立的像素烘焙功能保持原有方式；SVT / x265 的 CRF 见 CPU 设置说明。

### 高级编码：音频与 NVENC Multipass

音频策略与 MP4/MKV 容器分别选择。高级 → 音频提供：

- **跟随容器（默认）**：保留原有行为，MP4 转 AAC，MKV 复制原音轨；AAC 默认 256 kbps。
- **智能保留**：MP4 按保守兼容策略复制 AAC/MP3/AC3/EAC3，其它音轨转 AAC；MKV 保留原音轨。已有 AAC 128 kbps 可直接保留到 MP4，不会因为默认 256 kbps 再编码。
- **全部复制**：保留压缩音轨；不符合 MP4 兼容策略时停止并提示，不擅自转换。
- **全部转 AAC**：可对 MP4 或 MKV 输出 AAC；码率可选 128/160/192/256/320 kbps。

AAC 码率仅对实际重编码的音轨生效，复制音轨忽略此设置。“接近源音轨”逐条读取音频码率；缺失时最多读取 128 个音频包估算，再取相近的常用 AAC 码率。仍未知时按声道回退：单声道 64、双声道 128、多声道 384 kbps，并在任务日志说明。该选项控制码率和体积，不承诺跨编码格式同等音质；不会用整个视频文件的总码率冒充音频码率。

主输出保留原有多音轨映射；独立烘焙仍只处理第一音轨，转换时沿用双声道/48 kHz 规则。智能模式复制兼容的单/双声道音轨时保留原采样率和压缩数据；多声道独立烘焙需转换，严格复制模式会明确停止。Opus 转 AAC 是本工具面向播放器兼容性的策略，不表示所有 MP4 实现都不能容纳 Opus。

AV1、HEVC 与 H.264 NVENC 主输出可分别选择 NVENC Multipass：**FGS 推荐（默认）／关闭／四分之一分辨率／完整分辨率**。FGS 推荐：快速档优先 QRes，标准 / AV1 UHQ / 高动态优先 FullRes，并按各编码器实测能力处理；手动值仅覆盖该主编码线的 multipass，不重设其它参数。不支持的手动档位明确停止；独立烘焙维持已有视频推荐组合。NVENC multipass 是逐帧内部分析，不是 x264 整片两遍编码。

x264 插帧两遍/三遍共用一次完整渲染后的无损缓存，插帧、LUT、颗粒、字幕和画幅仅计算一次。非插帧 x264 多遍仍逐遍计算滤镜；是否增加整片缓存需要结合片长、效果负载和磁盘成本评估，目前不默认生成。

高级编码按 AV1、HEVC、H264 各占一页，每页包含对应的 NVENC 硬件与 CPU 软件设置（SVT-AV1-HDR / x265 / x264）。HEVC 与 H264 NVENC 的 Spatial AQ（默认8，0关闭）和 Temporal AQ（默认关闭）独立保存，只对该编码器支持的能力生效；不影响另一家族或 CPU 编码。音频为全部编码共用设置，单独放在“音频”页。恢复默认只重置当前页，确定后保存；取消不保存。

Lookahead 的数值是请求深度，可能受到编码器、B 帧、驱动及 FFmpeg 缓冲配置约束；不能仅凭可选数值判断实际深度，也不将 27 视为 RTX 4080 的固定上限。

### 输入文件与媒体信息

媒体信息缓存会核对文件路径、长度、最后写入时间等元数据及 FFprobe 配置。同路径文件被替换或探测工具变化后，旧信息不会继续用于任务准备。若任务执行前输入已变化，程序停止并提示重新探测；请重新选择该视频并重新准备任务，原有用户参数保留。已经打开的预览窗口提示输入变化时，请关闭窗口、重新选择视频后再打开。

### SDR → TrueHDR

选中一条单视频流、偶数尺寸的 SDR 视频，点击输入信息旁的 **SDR → TrueHDR**。独立窗口可选择 HEVC NVENC 或 AV1 NVENC、MKV 或 MP4、VBR 或 CQ，以及对比度、饱和度、中间调亮度和峰值亮度。设置中的 NVEncC 路径须指向支持 NGX TrueHDR 的 Windows x64 版本。需要 NVIDIA RTX 显卡和兼容驱动。能力检测未通过时，SDR → TrueHDR 入口置灰，悬停可查看原因。

隔行 SDR 在同一个 NVEncC 进程内先经 CUDA YADIF Bob 反交错，每场输出一帧（如 29.97 帧／59.94 场转换到 59.94p）；预览两侧也采用相同的反交错。符合条件的逐行 8/10-bit 4:2:0 SDR 可选 NVEncC AI 插帧 2×，10-bit 会在插帧前降至 8-bit，使用 NUT 管道送入 TrueHDR，不生成中间视频文件。窗口显示当前路线。「开始队列」对待处理列表应用窗口的统一配置，跳过 HDR 和不符合条件的素材；隔行 SDR 自动 Bob，勾选「AI 插帧 2×」时才给符合条件的逐行 SDR 插帧，其余能做 TrueHDR 的 SDR 直接转换。预览编码对每个待处理素材使用同一组截取起点和时长，预览片段完成后仍可运行整片队列。主界面和 TrueHDR 遇到总时长短于设定截取时长的素材时，自动处理整片。TrueHDR 是 NVEncC 内的最后一个画面处理步骤，随后直接编码为 BT.2020/PQ 10-bit。音轨沿用 FGS 的音频配置，输出前核验编码格式、色彩标记和音轨数量。窗口保存独立的编码及画面选项。

左侧实时画面采用 16:10 视区，支持适应窗口、1:1、单张、并排和滑动对比。预览由 NVEncC 输出 Y4M 样帧，显示转换沿用 HWEncVppPreview 的标量逻辑，PQ→SDR 采用 203 nit 参考白。

命令行入口为 `FilmGrain_Studio.exe --truehdr "<输入视频>" [options.json]`。可传入窗口生成的 `Utils/TrueHDR.settings.json`。从脚本运行时等待进程退出并捕获标准输出以读取编码日志。

### 预览与可视化画幅

颗粒四档预览默认开启“1:1 中心”。预览窗口提供时间轴，可点击/拖动选择起始位置，松开后生成四档；也可输入 HH:MM:SS 后点击生成。显示样本仍按关键帧起点取样，实际起点可能提前。

启用时 LUT 工坊按钮高亮，C 表示色彩纠正，L 表示经典胶片。右键可单独清除或全部清除。

“前处理 → 剪裁”可直接调整模式、比例和四边。“可视化裁剪”打开独立窗口。拖动时间轴后松手，或输入时间后按回车选帧。用八个控制点调整大小，或直接拖动框内移动位置。四边像素可单独输入。预览显示有效区域与输出尺寸。HDR 只转换预览显示。

AV1、HEVC、x264、H.264 NVENC 与可视化窗口共用画幅几何核心。自动画幅沿用原来的偶数高度和起点取整；手动裁剪保留精确像素设置。自动码率和 ASS 字幕画布使用裁剪后的输出宽高；加黑边仍使用原输出宽高，AV1 不重编码模式不执行像素裁剪。

高级设置包含 AV1、HEVC、H264、插帧、HDR、音频、其它七页。裁剪参数在可视化窗口设置，调色窗口大小仍由调色按钮右键切换。

### LUT 强度与四档对照

普通3D CUBE的100%强度直接使用LUT结果，不再保留原图分流和逐帧混合。25%/50%/75%先生成已降低强度的临时LUT，再按100%方式应用；原LUT文件不修改，不增加视频中间文件。带一维整形表的特殊组合LUT保留原混合方式。

主界面LUT小图带1像素灰色边框，下方居中显示“目录-名称”（去掉扩展名）。小图使用图库当前参考图，缺省时使用内置参考图，并跟随强度滑杆更新；强度滑杆与百分比整体居中，提供0%/25%/50%/75%/100%，0%跳过LUT处理并显示未套LUT的参考图；后台合并快速切换请求并缓存结果。

在LUT四档对照中点击任一档确认，或在调色窗口点击确定后，最后成功预览时刻的原始视频帧成为当前主窗口的“临时参考图”。参考帧不含调色和LUT；HDR帧转换为SDR供缩略图显示。主界面切换强度、最近使用、我的最爱，或进入图库选择其他LUT返回后，均使用此图重新生成小图；再次确认其他对照帧或调色预览帧才替换。取消或没有成功预览帧时不替换。临时参考图不会修改图库参考图或配置，关闭主窗口后清理。

点击小图，从当前已探测视频随机截取一帧，生成25%、50%、75%、100%四格对照。可以拖动时间轴或输入HH:MM:SS后点击生成，也可按回车更新。默认全图缩放显示，可查看原图、切换1:1居中或点击档位回填并启用LUT。四格共用同一基础帧，仅比较LUT，不叠加颗粒和调色；隔行输入先反交错，HDR 保留路线先应用对应 HDR LUT，再转 SDR 供预览。调色窗口的LUT预览也使用相同临时LUT强度处理。

### 像素颗粒强度与四档对比

Digital Grain、扫描颗粒文件及 FGSIM 直接调整各自原有算法，不再提供额外相对强度或增加正式编码的干净支路混合。旧配置的 PIXEL_GRAIN_STRENGTH 不再生效。

| 模式 | 强度控制 | 四格预览 |
|---|---|---|
| Digital Grain | 0.10–1.00，步进0.01；参考说明不变 | 0.25 / 0.50 / 0.75 / 1.00 |
| 扫描颗粒文件 | 10%–100%，步进5%；直接控制原有合成强度 | 25% / 50% / 75% / 100% |
| FGSIM | Light 0.10 / Normal 0.15 / Medium 0.20 / Heavy 0.30 | 四个实际预设 |

FGSIM 在任务执行前以实际 shader 检查 GPU 输出像素，优先选择可用的 NVIDIA Vulkan 设备；未通过检查时尝试默认设备，均失败则停止并提示日志位置。Vulkan 设备编号与 NVENC 编号互不对应，不再直接认定设备 0 可用于 FGSIM。

预览分别运行每档真实参数，不使用相对强度混合近似；保留时间轴、随机选点、1:1居中、原图对照及HDR显示转换。扫描颗粒四档均可应用，准确回填主界面；滑杆按5%步进保留25%和75%。像素颗粒预览从原视频准确解码选定时间点，使用时间戳归零的临时无损片段，避免关键帧复制切片造成的开头黑屏。扫描颗粒初始值为80%，FGSIM仍默认Medium 0.20。预览仅比较颗粒，不包含LUT、调色、插帧、字幕和电影画幅；实际输出的HDR策略保持原有规则。

### AV1 颗粒强度与四档对比

- AV1 的 Film Preset、Photon ISO、Grain Table 支持 `颗粒强度 %`，界面使用10%–100%的十档滑杆，默认100%；设置自动保存。AV1 普通编码与不重编码添加/替换共用同一缩放核心。数字颗粒、FGSIM、HEVC/x264/H.264 NVENC 使用上方各自的原生强度控制。
- 强度相对当前模型：如果加载的表本身已经弱化到 75%，再选择 50%，约相当于原始曲线幅度的 37.5%；百分比描述参数幅度，不保证主观观感线性。
- 选择一个 AV1 输入，启用颗粒并选择上述模式，点击颗粒区域的“预览”。输入 `HH:MM:SS` 起始时间，点击“生成四档”，同时比较15%、40%、70%、100%，可点击应用对应强度。
- 四格使用同一关键帧样本、相同采样帧及同一模型中的种子。点击档位标题将该百分比应用回主窗口；关闭窗口不修改选择。“查看原图”临时显示关闭源合成颗粒后的参考图；“1:1 中心”检查局部纹理。
- 起始点允许按关键帧提前，完成后显示实际起点。动态颗粒表按实际起点平移，并解析继承模型；遇到无法解析的表停止并报错。窗口显示最多 8 个间隔采样帧，用于纹理对比，不能据此判断音画同步或真实运动节奏。
- 此窗口只比较颗粒，不包含 LUT、调色、插帧或字幕；HDR 使用 Hable 转 SDR 显示，最终 HDR 效果仍需检查正式输出。它与进度条前的“预览编码（默认 30 秒）”是两个不同入口。
- 100% 保留原处理流程。外部 Grain Table 低于 100% 时，先缩放所选表的强度曲线，再一次应用颗粒，省去强度调整专用的模型提取和第二次视频流重写；正常编码、不重编码及四档预览共用表缩放逻辑。内置预设低于100%也使用完整原始表先缩放、再一次应用；Photon ISO低于100%时，符合条件的普通逐行SDR、无插帧编码（grav1synth 0.2.2）从实际clean码流小前缀生成模型，先缩放小表再整片apply一次；小模型或尺寸／颜色上下文不符时，在整片apply前沿用原路线。其它ISO分支保留原处理方式；视频像素不因此重新编码。小前缀准备有固定成本，短片不保证更快。

### 高级 GPU 实时预览（独立窗口）

颗粒区域的「高级预览调整…」打开独立的 GPU 单帧交互窗口，可同时调整 **颗粒强度与 3D LUT 强度**，直接拖动滑杆观察变化。支持 AV1／SVT-AV1 的内置胶片预设及已选 Grain Table，以及 HEVC／H.264／x264／SVT 像素扫描模式使用的 Grain Plate（MOV）。FGSIM 支持 Light／Normal／Medium／Heavy 四档，Digital Grain 支持 0.15–1.00（0.05 步进）。也可只预览 3D LUT。AV1 参数颗粒按 1% 步进调整，扫描 Grain Plate 为 15%–100%（5% 步进），LUT 为 0%–100%（1% 步进）。点击「应用到 FGS」才回传选项，直接关闭或取消不修改主界面参数。

AV1 NVENC Grain Plate 的高级预览可查看裁剪／缩放、PQ／HLG 保留或转 SDR、Classic Overlay、Expand Canvas 和实时 LUT／Grade。启用颗粒后打开「高级预览调整…」。素材缺少时长时仅显示首帧。 未知时长的隔行、HDR 和混合处理仍按生产准入检查。普通逐行 SDR Matroska 在保持源帧率、输出 MKV 的条件下，可走 AV1 Grain Plate 全片编码，循环颗粒由主视频结束信号限定。精确 LUT、插帧、烧录字幕及后置电影黑边请使用输出预览查看。

打开时自动选择适合当前片长的随机帧；底部可输入时间码、随机换帧或跳转到指定位置。窗口会记住上次位置、大小和最大化状态，并在多屏布局变化时避免跑出屏幕。**拖动滑杆**使用 libplacebo／D3D11 GPU 实时重绘，不重新抽取视频；**换帧**仍使用 FFmpeg 解码一次原片，扫描颗粒则同步抽取对应的循环 Grain Plate 帧。ProRes Grain Plate 支持快速循环定位，在 RTX 4080 用户测试中，颗粒抽帧从约 3–4.5 秒降至约 0.28 秒；原片抽帧时间随素材和硬件变化，不能把换帧延迟等同于滑杆渲染延迟。

支持已验证的逐行 **SDR BT.709 PC/TV、BT.601 PAL/NTSC 及常见未标注 SDR**，以及逐行或隔行 **HDR BT.2020 PQ／HLG**。SDR 预览按实际信号转换到 BT.709 TV P10，缺失标签使用有效信号默认解释；预览转换不改变编码输出范围。隔行 HDR 在首次抽帧和换帧时按场序反交错，再上传 10-bit 逐行帧。Windows HDR 显示启用时请求 HDR 交换链，否则在 GPU 上映射为 SDR 显示。保留 HDR 的兼容组合也可预览 FGSIM 和 Digital Grain。Digital Grain 在首次抽帧及换帧时生成固定种子的噪声底图。当前不提供隔行 SDR、ISO 实时模型生成、AV1 不重编码路线或连续视频播放。纯 3D `.cube` LUT 可用，1D／复合 LUT 暂不支持。GPU 窗口用于交互判断颗粒和色调，处理顺序与正式编码存在差异，不能承诺逐像素一致；最终画质以原有编码预览和正式输出为准。原有四档颗粒／LUT 预览保留。明确 BT.601 的 HEVC NVENC GPU Normalized LUT 四档预览与正式编码使用同一源域 LUT 核心，预览显示转换为 BT.709，不改变编码输出标签或范围。只预览 LUT、色彩纠正、HDR 或边框时无需启用颗粒；Grain Plate／AV1 参数颗粒预览需启用对应颗粒。


完整版本变化、Bug 修复与历史发布记录统一维护在 [`CHANGELOG.md`](CHANGELOG.md)。README 只介绍**当前版本的功能、工作原理、设置方式和使用建议**，不重复记录逐版本更新流水。

---

<table>
  <tr>
    <td width="50%" align="center"><a href="images/Original.png"><img src="images/Original.png" width="100%" alt="Original"></a><br><sub>Original Video</sub></td>
    <td width="50%" align="center"><a href="images/FGS_AV1_UHQ_11000k_GS_Modern35_2_Frame_73.png"><img src="images/FGS_AV1_UHQ_11000k_GS_Modern35_2_Frame_73.png" width="100%" alt="AV1 Real Grain"></a><br><sub>AV1 + Native Film Grain</sub></td>
  </tr>
</table>

---

## 下载与包的区别

从 [Releases](https://github.com/rampageX/FilmGrain/releases) 下载 `FilmGrain_Studio_v版本_Stable.zip`，解压后启动根目录的 EXE，首次运行按提示指定或安装依赖。下载文件的 SHA256 以 GitHub Release 提供的校验信息为准。

Stable 不附带开发源码、Legacy 历史实现或项目截图，也不预装完整外部依赖环境；但已随包提供 `GpuAdvancedPreview/fgs_gpu_preview.exe` 及其 UCRT64 运行 DLL，无须用户安装 MSYS2。请将开发目录和日常运行副本分开；升级运行副本时保留个人配置及已安装依赖。

维护者执行 `release.bat 版本号` 后，当前开发目录会生成 Stable、Source 及各自 SHA256。Source 包含源码、构建与发布工具、项目图片及运行资源，不含编译后的 EXE；维护者可通过 Windows runner 的临时 Release_and_Source 整合包取得与正式版匹配的完整源码。Source 不单独上传到 Release 页面。GitHub 自带的 Source code 下载入口仍指向版本 Tag。

Source 与 Stable 来自同一次已提交源码归档，`SOURCE_BUILD_INFO.txt` 记录源码 commit 和对应运行 EXE 的 SHA256。当前磁盘状态的 `Working_Source_日期时间.zip` 用于开发交接，按导出规则包含未提交修改和新文件，不会自动上传为 Release 附件。

## 胶片边框（Film Border）

「添加边框」可选覆盖式或外扩式。外扩在处理后的画面四周添加片基，支持画面裁剪与 Resize，适用于已验收的逐行 HEVC NVENC、H.264 NVENC、AV1 NVENC、x264、x265 路线。外扩与独立电影画幅、Resize/Crop、插帧的兼容性由实际处理组合决定；已验收的 HEVC NVENC 自动 Bob、SVP/NVEncC AI 及 Resize/Crop 路线可使用动态外扩。

S4 Vulkan/libplacebo→CUDA GPU 边框支持以下逐行素材的扫描 Grain Plate 组合：

- **HDR PQ／HLG（BT.2020 TV Limited）**：HEVC NVENC 支持 LUT、色彩纠正或两者同时启用。调色保留原高位深顺序，颗粒与静态或动态边框在 GPU 合成。
- **SDR BT.709 TV Limited**：HEVC／H.264 NVENC 支持 LUT、色彩纠正、Resize、先剪后缩、先缩后剪及偶数起点的单独剪裁。边框按最终画布定位。H.264 在 CUDA 内转 NV12。

**AV1 NVENC**：已验收逐行 SDR/PQ/HLG 的 Overlay 与 Expand Canvas 路线，覆盖 metadata grain、Digital Grain、FGSIM、HDR Preserve／HDR→SDR，以及 MKV／MP4。metadata grain 作用于完整解码画面（包括边框），像素颗粒在边框前完成。符合 S4 条件时，P010 经 Vulkan/libplacebo → CUDA → AV1 NVENC GPU 合成，不下载整帧到 CPU；其他已验收组合沿用生产 CPU compositor。PC HDR、BT.601、隔行／temporal、AV1 Copy／SVT 仍保留原限制。

已验收的 HEVC NVENC BT.709 TV、BT.601 PC/TV GPU Normalized LUT＋扫描颗粒或 Digital Grain＋烧录字幕组合，可在颗粒之后烧录字幕，再进入 Vulkan 动态外扩；其他组合仍按实际处理图及能力决定。


**v5.0.84**：SDR BT.709 TV Limited 的 HEVC/H.264 NVENC 在组合扫描 Grain Plate 与胶片边框时，优先使用 Vulkan/libplacebo→CUDA GPU 合成，避免重复把整帧下载到 CPU 做边框叠加；RTX 4080、1080p 实测组合由约 15 fps 恢复至约 142 fps。HDR HEVC 的 PQ/HLG S4 GPU 路线继续保留。任务日志上方的阶段文字仅对实际执行的高开销 CPU 组合标橙色（如 GPU 颗粒＋CPU 边框、HDR 软件色调映射、CPU Bilateral 或 SVP HDR CPU10），不将单独 SDR 边框或普通 CPU 编码误报为严重回退。


编码区的「添加边框」可在独立的 GPU 预览窗口中选择 **Dark 35mm** 或 **FGS Classic Black**，设置静态/动态胶片效果。动态效果可调整晃动幅度、速度及随机频率；默认 1.0。Classic Black 支持修改左上边印与底部编号；内置款不能删除。

自定义胶片框支持导入单张 **1920×1080、8-bit RGBA PNG**，视频画窗可使用符合规范的半透明叠加层，导入前进行逐像素校验。详细的制作尺寸、透明区域、文件要求和拒绝原因见 [FILM_BORDER_ASSET_SPEC.md](docs/film-border/FILM_BORDER_ASSET_SPEC.md)。自定义样式可以删除，运动效果由 FGS 独立提供，不需要两张素材。输出文件名后缀直接使用边框名称及 `_S`／`_D`，不追加 ID；在命名对话框拒绝重复名称。视频构图支持在画窗内拖动、缩放与 X/Y 精确定位，详见 [FILM_BORDER_FRAMING_SPEC.md](docs/film-border/FILM_BORDER_FRAMING_SPEC.md)。

**v5.0.82**：主 FFmpeg 正式接管 `fruc_vulkan` 的滤镜能力检查和 AV1／HEVC／H.264／CPU 执行；特殊版 FFmpeg 独立保留用于 SVT-AV1-HDR／新功能实验。采用 [FGS FFmpeg Windows x64 静态构建](https://github.com/rampageX/FFmpeg/releases)，Stable `9.1.git-FGS-*` 已在 RTX 4080 验收 PQ／HLG 边框、SVP／NVEncC AI 插帧组合及 AV1／SVT 路线。新版 FFmpeg 的 S4 GPU 边框仅在检测支持时使用 `disable_host_image_copy=1`，旧版保持原参数。SVT 参数颗粒接受 `grav1synth ≥ 0.2.2`（包含 v0.2.3 Full Range 修复）；独立特殊版 SVT-HDR 暂不能与主 FFmpeg FRUC 在同一 CPU 编码图组合。FFmpeg 和 grav1synth 仍为用户自行配置的外部程序。

**v5.0.81**：HEVC NVENC 可将 OpenSVPFlow（GPU16／CPU10）或 NVEncC AI FrameGen 与胶片边框组合编码。支持已验证的 SDR BT.709 TV Limited、HDR PQ／HLG BT.2020 TV Limited，静态／动态边框、预装及自定义样式；插帧后由 Vulkan/libplacebo 合成并送往 CUDA/NVENC。HDR NVEncC AI 要求包含上游 #811 的 NVEncC 构建。该历史版本的 PC Full Range 尚未开放，后续已验收范围见当前路线说明及 [历史 TODO](docs/todo/FGS_FGB02_Full_Range_TODO.md)。不满足格式或 GPU 管线要求时显示中文原因，任务运行中失败也显示警告，不自动改走 CPU 边框。该版本的 AV1 边框、FRUC Vulkan＋边框、HDR→SDR 边框当时尚未开放。

当前 HEVC NVENC 胶片边框的已验收路线扩展至 PC/TV BT.709、明确 BT.601、HDR Preserve 与 HDR→SDR，并支持选定的 CPU/GPU LUT、Color Grade、Grain Plate、Digital Grain 和字幕组合。动态外扩在已处理画面外生成片基，精确区域复制保留中心画面与原画时间轴；字幕、插帧、颗粒、色彩及几何必须符合实际处理顺序。高级 GPU 预览已支持并验收 HDR→SDR Resize/Crop 与动态外扩的混合预览。已验收 GPU Normalized LUT 后烧录字幕外扩包括 HDR→SDR、BT.709 TV 及 BT.601 PC/TV 代表性组合。SDR BT.709 TV 的 Classic Overlay 支持 CPU LUT 与色彩纠正组合；自动 Bob 或 OpenSVPFlow 可与扫描 Grain Plate、动态外扩组合，普通 SDR HEVC S4 支持源文件硬解后软件帧上传。AV1 Grain Plate 的 PC Range、HDR→SDR 和时域混合边框按上文生产准入执行；其余未验收组合保留实际能力限制。详细验收边界见 [当前待办](docs/todo/FGS_Route_Liberation_TODO.md) 和 CHANGELOG。

开发/整合追踪见 [FILM_BORDER_INTEGRATION.md](docs/film-border/FILM_BORDER_INTEGRATION.md)。

Stable 从 v5.0.80 起预装 **15 款胶片边框**（左右齿孔 9 款、上下齿孔 6 款），位于 `Utils/_FilmBorders/User`；其 PNG、RAW、名称和画窗数据均在 Windows 构建时进行 SHA256 完整性检查。HLG 边框采用两阶段 libplacebo 全 GPU 合成，PQ 继续使用原 GPU 路线，不额外依赖 NVEncC。

Git 源码中 Dark 原始 RAW 以 `.raw.gz` 无损归档，Windows 构建前会自动恢复为逐字节一致的 `.raw`。运行时 ZIP 已包含 PNG 与展开后的 RAW，无需用户处理归档。

## 前处理

编码区顶部的「前处理...」打开「滤波／缩放／剪裁」三页；启用后显示已用模块，例如「前处理 [bilateral] [Resize 1080p]」。字幕位于画幅处理选项前方。滤波页目前提供 CPU Bilateral；缩放页使用 Vulkan/libplacebo Lanczos，见上方「画面缩放（Resize）」。

默认关闭，启用默认值为 `sigmaS=3 / sigmaR=0.05 / planes=1`。sigmaS 控制空间范围（0–512），sigmaR 控制像素差异容忍度（0–1），planes 为通道位掩码（0–15；1=Y、2=U、4=V、6=UV、7=YUV，0=不处理）。数值越强不代表画质越好，建议先比较默认值。

CPU 双边滤波位于现有反交错、HDR 转换和插帧之后，调色/LUT及新增颗粒之前；以 `yuv420p10le` 进入滤镜，输出像素格式由原编码路线决定。原有部分 SDR 插帧、FGSIM 和数字颗粒路线的 8-bit 边界不因此升级为 10-bit。硬件解码保留原策略，CPU 滤镜可能降低速度。

v5.0.93 起，HDR→SDR 的 Vulkan Hable 滤镜独立探测。需要写入独立 HDR→SDR 中间文件时，另检查 HEVC NVENC Main10 无损编码能力。

v5.0.92 起，**工作空间预检**依据实际执行计划识别需要生成的整片 FFV1 工作文件：FRUC Vulkan、OpenSVPFlow Y4M 和 NVEncC AI NUT 等 AV1 直连路径不再因“AV1＋插帧”被额外预留整片 FFV1；仍需 FFV1 的回退路径继续按实际计划收费。保留输出、颗粒/预览缓存、安全保留量与多文件队列临时峰值/输出累计量。上游 OpenSVPFlow HDR 59.94→60、NVEncC FRUC raw EOF 异常不在 R05 改动范围。

**AV1 NVENC＋NVEncC FRUC** 对符合直连条件的原生 SDR 及 HDR→SDR 工作文件使用 raw NUT 直连，取消整片 FFV1 中转，保留 IVF、参数颗粒、BT.709 色彩标记和音画起点补偿。需要包含上游 #813 修复的 NVEncC 构建，不再检测 Fork 指纹。NVEncC 由用户配置，不随 FGS 打包或自动替换；已知 NUT 管道尾部告警保留原日志。

v5.0.91 起，**AV1 NVENC＋NVEncC AI** 在既有 SDR/PQ/HLG 及 10-bit HDR 合同允许时，将 NVEncC 输出的 NUT 原始帧直接送入 AV1 编码，不再生成整片 FFV1 临时文件；保留 IVF、可选 grav1synth、音频 remux、起点补偿和原有 MDCV/CLLI 规则。其它保护性回退保持不变。

v5.0.90 起，**AV1 NVENC＋OpenSVPFlow** 在位深与 HDR Preserve 合同匹配、未启用 HDR→SDR 时，将 OpenSVPFlow 输出的 Y4M 直接送入 AV1 编码，不再写入整片 FFV1 临时视频；原 IVF→参数颗粒→remux、音视频起点补偿和已支持的 …18719 tokens truncated…NC 的 Preset、Multipass、B 帧、B 参考、Lookahead、AQ 及 HEVC SFE 按对应真实能力显示／校验；x265/x264 高级项复用现有编码核心。x264 烘焙当前只支持单遍 8-bit，不开放不兼容的两遍／High10。编码器切换及重新打开窗口尽量保留各自参数。

支持偶数尺寸、逐行、4:2:0 8/10-bit AV1 输入。SDR 可输出上述四种编码；**HDR10 AV1 仅保留至 HEVC NVENC／x265 Main10**，不强制 HDR→SDR。源中已有的 PQ、BT.2020、Mastering Display、MaxCLL/MaxFALL 尽量保留，并在提交成片前核对实际 HEVC 码流；源缺失的静态信息不伪造。H.264 8-bit 路线不提供 HDR 保留。普通 SDR 的 BT.709 等明确色彩标签同样保留，缺失标签不擅自补齐。

软件解码默认使用 `libdav1d -filmgrain 1`。可勾选实验性 **NVDEC 硬解**：必须逐文件通过真实 CUDA 解码及短编码预检，失败不静默回退。HEVC NVENC Main10 支持 10-bit 源的 CUDA P010 路线，以及 8-bit 源经 `scale_cuda` 在 GPU 上 NV12→P010 转换；8-bit 提升为 10-bit 不增加原始细节，也不使 SDR 变成 HDR。CPU x265 的 NVDEC 路线仍限 10-bit 输入，H.264 8-bit 输出不接受 10-bit 源的 NVDEC 路线。NVDEC 与 libdav1d 的颗粒画面仍建议在相同编码设置下连续播放对比。

输出目录沿用全局设置，文件名包含 `_BAKED_`、编码器、Main10（若适用）、CQ／码率及 NVDEC（若启用）标识。默认音频为 AAC 256 kbps／双声道／48 kHz；原音频策略仍按设置处理。单／多文件沿用主界面队列计时、进度、详细记录开关、失败／取消清理；先编码到唯一临时文件，验证成功后才提交正式输出，不覆盖已有文件。HEVC NVENC 会先验证 `bf=4`，不支持时再预检 `bf=0`，两组均失败则停止，绝不自动切到其它编码器。

HEVC Main10 需要播放器具备 HEVC 10-bit 解码能力；Windows 系统播放器可能需要 HEVC 扩展，见 [Microsoft 支持说明](https://support.microsoft.com/en-us/windows/apps/photos/photos-app-video-editor-error-can-t-view-this-file-type)。MP4 `hvc1` 不保证所有浏览器、电视或二次转码平台都支持；上传平台未确认支持时优先选 H.264 High 8-bit/AAC。HEVC 质量与首尾同步需播放确认，有损输出不要求与源逐像素相同。

H.264 NVENC 使用真实参数预检，不可用时提示改选 x264，不静默降低参数或更换编码器；HEVC 的 B 帧兼容方案按上文单独验证。x264、x265 和 NVENC 输出均为有损编码，颗粒合成正确性与编码后的视觉保留需要分别验证。

### H.264 NVENC 主编码线与 HEVC SFE

H.264 NVENC 与 AV1、HEVC、x264 同级，共用 HEVC 的 LUT、调色、颗粒、字幕、画幅、反交错、OpenSVPFlow、FRUC 与音频处理流程。附加上传副本功能已移除，每个普通任务只生成所选编码器的一个主输出。

H.264 NVENC 使用 High / 4:2:0 / 8-bit，Fast P5、Standard P7，按本编码器实测能力选择 Multipass、B帧、B参考帧、Lookahead 和 AQ。高级设置可分别覆盖 H.264 / HEVC 的 Multipass、B帧、B参考帧和 Lookahead；FGS 推荐 B 帧为 4、B 参考为 middle；Lookahead 为快速 16 / 标准 27 / 高动态 32，需对应编码器支持。悬停各控件或标签可查看具体推荐与限制。不支持的手动设置明确停止。

H.264 自动码率采用与 x264 相同的推荐档位。HDR 输入在 AUTO / 转SDR下转为 BT.709，保留HDR10会停止。x264 High10 开关仅作用于 x264。

HEVC 多引擎并行使用 NVENC Split Frame Encoding（SFE），默认关闭；按 HEVC 独立查询引擎数量并进行真实 FFmpeg 小样本预检，允许后才启用选项。H.264 不支持 SFE。SFE 提高单任务吞吐量，可能降低压缩效率；已在 RTX 4080 上通过码流切片检查确认实际分帧。

---

## 为现有 AV1 免重编码添加或替换 Film Grain

输入列表只有一个 AV1 文件、媒体探测完成后，在编码方式中选择“AV1 不重编码 · 添加/替换胶片颗粒”。该模式固定启用颗粒，并禁用码率、速度、反交错、LUT、Cinematic等需要重新编码的功能。

没有 Film Grain metadata 时添加，已有时替换；视频流始终不重新编码。输出名称使用 `_ADDED` / `_REPLACED`，连续替换不会无限累积颗粒标签。MKV 尽量保留源音频、字幕、附件、数据流、章节和元数据；MP4 按高级编码的音频策略复制兼容音轨或转 AAC（默认沿用 AAC 256 kbps），不保留字幕、附件和数据流。失败记录实际原因并清理未完成输出和任务临时文件。

### 自动快速处理与兼容流程

符合条件时直接让 grav1synth 读取源 MP4，或单视频流、零起点的 MKV/WebM（MKV 或 MP4 输出），省去整片 IVF 提取；随后沿用原来的源流映射和输出封装。MKV/WebM 支持 CFR/VFR，不套用 MP4 sample-table 检查。其它输入先提取 IVF，再添加/替换颗粒并封装。`compatibility` 表示选择了原处理流程，不表示任务失败。

| 颗粒模式 | 快速处理条件 |
|---|---|
| 内置预设 | 常规 MP4、视频零起点、均匀帧时间且无非零 composition offset 或复杂编辑列表；或单视频流、零起点的 MKV/WebM → MKV/MP4（CFR/VFR） |
| Photon ISO | 满足上述时间轴条件，并且开头四包 IVF 的尺寸、传递函数和色彩范围与源探测结果一致 |
| Grain Table | 满足上述时间轴条件，且表只有一个启用事件，从零开始并覆盖整个视频 |

MKV/WebM 多视频流、MP4 VFR、非零或未知起点、复杂编辑列表及动态外部颗粒表保留兼容流程。无重编码裁剪的 MP4 可能藏有播放器不显示的前置视频包；即使 FFprobe 显示起点为零，也不保证满足快速条件。选择关键帧重新裁样本可改善时间轴，但可能丢掉开头画面，不能用强制归零代替同步检查。

ISO 首次出现“核对原 IVF 色彩条件后选择处理路径”；后续 `fast` 或 `compatibility` 日志才是最终路径。缺少 FFprobe、核对失败/超时或色彩不一致时保留兼容流程。核对成功可在同一次 FGS 运行中复用，源文件、工具或探测色彩信息变化后重新核对，重启也会重新核对；不新增磁盘缓存。首次核对有开销，短视频不保证更快。

### 颗粒预览与输出检查

AV1 内置预设、ISO 和 Grain Table 四档预览均可使用其它编码的片源：先准确截取最多 40 帧、保持分辨率转为一段临时 AV1，四档共用这段基底。优先复用已检测到的 AV1 NVENC 能力；不支持时使用 libaom-av1 软件转换。AV1 片源继续使用原有复制路径。外部表按实际片段起点偏移，不修改原表；短片段编码仅用于颗粒比较，不代表最终编码画质，也不包含 LUT、插帧等主流程效果。

颗粒区域的“预览(右键切换模式)”左键打开对照预览，右键设置自动快速路径和完整颗粒检查，设置保存到配置文件。

预览打开后自动生成，左右使用同一帧比较无颗粒画面与实际解码合成的颗粒效果；最多显示八张采样图，支持滑块、播放和 1:1 中心裁切。默认跳过开头近黑帧，底部显示跳过数量；可关闭该项后重新生成。全黑内容会保留并提示，加载失败显示原因。HDR 预览仅为显示而转换，不改正式输出的 HDR 策略。预览复用 FFmpeg / libdav1d，不新增 Python 或 VapourSynth 依赖。

默认对内置预设、ISO 和静态表检查开头 sequence header；动态外部颗粒表保留完整输出检查。需要时可从预览按钮右键开启完整检查。任务日志记录各处理阶段耗时。

---

## 多语言界面

GUI 使用独立语言资源文件：

```text
Lang\zh-CN.ini
Lang\en-US.ini
```

其中：

- `zh-CN.ini`：简体中文，同时作为缺失翻译的 fallback；
- `en-US.ini`：English；

右上角可以选择界面语言。保存后重新打开 Film Grain Studio 生效。

多语言只影响 GUI 显示文字，不改变：

- 原生任务执行判断；
- 编码器内部 ID；
- 码率模式；
- 配置协议；
- 输出命名。

简体中文保持原来的主窗口布局；English 使用更宽的默认 / 最小窗口宽度，以避免较长英文文本压缩右侧控件。未来新增语言时，也可以在语言文件中定义适合该语言的窗口宽度。

---

## 环境与统一路径配置

外部路径统一保存在根目录：

```text
FilmGrain_Config.ini
```

GUI 右上角的 **配置** 可以修改并保存。当前GUI、原生任务及实际辅助功能读取同一份配置。

FilmGrain_Config.ini 同时是 FGS 唯一的用户自定义配置文件，不再使用独立的语言偏好配置文件。除外部工具路径外，还保存临时目录与输出目录策略、当前 GUI 语言、LUT Gallery“智能过滤”状态、“高级设置”中的全部可修改项目，以及色彩纠正参数。高级设置界面保留“编码 / 插帧 / HDR”三页，每页的“恢复默认”只影响当前页面。自定义画幅在前处理的剪裁页设置；调色窗口大小在色彩纠正按钮右键设置。

主要配置分组：

- [Paths]：FFmpeg、grav1synth、Grain、LUT 路径，以及临时目录、输出目录模式与自定义路径；
- [General]：GUI语言、统一网络代理、日志限制、颗粒总开关GRAIN_ENABLED；
- [LUTGallery]：智能过滤状态；
- [Advanced.RateControl]：三个 NVENC 编码器独立的 VBR / CQ 模式、CQ 手动数值、自动推荐开关，以及可选 CQ 码率上限；
- [Advanced.Encoding]：H.264 High10、x264 Preset / VBR 模式、HEVC Spatial AQ / Temporal AQ；
- [Advanced.Interpolation]：插帧目标 FPS / 倍率、FRUC perf / grid、SmoothFps Algo、Analyse Profile、Artifact Mask Area；
- [Advanced.HDR]：HDR 输入处理、Tone Mapping；
- [Advanced.Other]：Cinematic Style 自定义画幅、色彩调整 1280×700 大界面；
- [ColorCorrection]：色彩纠正启用状态、对比度、亮度、饱和度、Gamma 与黑白模式。

升级旧版本时，如果检测到旧的 Lang\FilmGrain_Language.ini，启动时会自动把语言选择迁移到 FilmGrain_Config.ini。

默认值：

```text
GPU：NVIDIA GPU 自动检测
FFmpeg 目录：E:\EnCoder\FFMpeg\x64\bin
grav1synth：E:\EnCoder\FFMpeg\grav1synth\grav1synth.exe
HEVC Grain 库：D:\Film_Grain
LUT 根目录：E:\Adobe Portable\LUTs
临时目录：视频当前目录；可选系统临时目录或自定义目录
输出目录：视频当前目录；可选自定义目录
```

配置界面中：

- Grain 与 LUT 路径标签旁的 `[?]` 使用系统默认浏览器打开项目 README 的对应说明；
- FFmpeg / FFprobe 显示版本；
- grav1synth 显示版本；
- Grain 根目录统计 MOV 颗粒文件，直接使用所选 MOV；
- LUT 根目录统计 `.cube` LUT 与 Gallery 预览；
- 临时目录与输出目录分别检查目录创建、写入权限与可用空间；
- 浏览选择后立即检测；
- 手工输入后由用户点击 `↻` 再检测；
- 保存时不重新执行长时间扫描。

`FilmGrain_Config.ini` 使用UTF-8无BOM，由当前.NET配置层读写，支持中文、空格及特殊字符路径。

#### 临时目录与输出目录

Film Grain Studio 支持独立配置运行时临时文件位置与最终输出位置。

临时目录可选择源视频目录、系统临时目录或自定义目录。使用系统临时目录或自定义目录时，中间文件统一放入对应位置的 `FilmGrain_Studio` 子目录。

最终输出默认仍保存在源视频所在目录，也可以指定自定义输出目录。

相关设置统一保存到根目录 `FilmGrain_Config.ini`，当前原生任务共用，并应用于 AV1、HEVC、x264、H.264 NVENC以及 AV1 不重编码添加/替换颗粒流程。

任务开始前会检查相关目录的有效性、写入条件和可用空间；批量任务会按预计总输出需求进行空间判断。


开始任务前，FGS 会根据输入文件大小和实际处理路线分别估算临时空间与输出空间，并额外保留安全余量。批量任务按目标磁盘汇总或取峰值检查；检测到空间可能不足时会先提示，由用户决定是否继续。

### grav1synth 0.2.2+

启用AV1 Film Grain metadata处理时使用 **grav1synth 0.2.2 或更高版本**；关闭颗粒的普通AV1编码/SFE不要求仅用于颗粒的grav1synth。0.2.2 修复 NVENC Split Frame Encoding 输出中 standalone `OBU_FRAME_HEADER / OBU_TILE_GROUP` 的兼容问题。

下载最新版：

[rampageX / grav1synth Releases](https://github.com/rampageX/grav1synth/releases/latest)

---

## 硬件能力自动探测

.NET界面直接执行受控的短编码、设备与子进程探测。

通过小型实际编码测试判断当前 GPU、NVIDIA 驱动与 FFmpeg 的真实能力，而不是根据 GPU 型号写死参数。

| 能力 | 自动处理 |
|---|---|
| AV1 / HEVC / H.264 NVENC + x264 Grain | 实际验证编码路径；不可用时禁用相关选择或明确停止 |
| Main10 / High10 | 验证 AV1 / HEVC 10-bit、x264 High10 与 10→8bit dither |
| B-frame / B-reference | 不支持时不传递相关参数 |
| Spatial AQ / Temporal AQ | 分别探测并按能力启用 |
| Lookahead / Multipass | 按 fullres / qres 实际支持情况选择 |
| NVDEC CUDA / Vulkan | 只在实际路径通过后启用 |
| AV1 UHQ | `-tune uhq` 微型编码成功时才显示 |
| AV1 / HEVC SFE | 分别检测对应编码器引擎数量并预检 `-split_encode_mode N`；H.264 不提供 |
| FRUC Vulkan | 独立检查实际 FFmpeg 滤镜、Vulkan 光流运行和当前 perf / grid；不可用时说明原因 |
| OpenSVPFlow GPU/OpenCL | 本地 VSPipe、插件与 GPU/OpenCL smoke test 均通过后才启用 |

检测结果缓存到：

```text
Utils\_HardwareCaps_NET.json（.NET）
```

GPU、驱动、FFmpeg、相关依赖或探测规则变化后会重新检测；符合签名条件时复用缓存，FRUC 仍独立复查。可主动重检测，任务运行时延后刷新。当前两处 .NET EXE 路径参与缓存签名，切换根目录 / build 入口可能触发重检测；这不表示硬件实际能力被清空。

.NET 底部状态栏使用独立绿色勾 / 红色叉显示编码与插帧能力；完整版本、驱动、缓存状态及不可用原因在悬浮提示中查看。

---

## 当前默认设置

| 项目 | 默认值 |
|---|---|
| 编码与 Grain 方式 | AV1 Main10 + grav1synth |
| 启用颗粒 | 开启；旧INI缺少GRAIN_ENABLED时同样开启 |
| 输出容器 | MP4 |
| 音频 | 默认 AAC 256 kbps，可在高级编码中调整 |
| 速度模式 | FAST：p5 / qres multipass / lookahead 16 |
| Cinematic Style | 开启；加黑边、保留原分辨率 |
| 反交错 | 自动；BWDIF Vulkan |
| 输出帧率 | 隔行 Field-rate ×2；逐行自动电影帧率 |
| 插帧 | 关闭；目标默认 60 fps，可设置有效帧率或倍率 |
| GPU | 自动检测 |
| LUT | 关闭 |
| AV1 Grain | Film Preset |
| AV1 Film Preset | Classic35 / Fujifilm Eterna 250D |
| 视频码率 | 自动推荐并直接显示 |
| 高动态 | 关闭 |
| x264 Preset | Faster |
| x264 码率模式 | VBR 单次 |
| H.264 High10 | 关闭 |
| 界面语言 | 简体中文 |
| 日志条目限制 | 100；`0` 表示不限制 |

---

## 工具包结构

以下为 Source／开发仓库的目录示意；Stable 只携带必需运行文件和 `GpuAdvancedPreview/`，不包含 `dotnet/`、`experiments/`、`images/` 或 `Legacy/`。

```text
FilmGrain_Studio.exe
GpuAdvancedPreview/（独立实时预览 EXE、运行 DLL、第三方许可）
FilmGrain_Config.default.ini
FilmGrain_Config.ini（用户生成；交付包不携带）
README.md / CHANGELOG.md
README_FilmGrain_Studio.txt / README_Toolkit.txt
STABLE_BASELINE.txt（原始基线与当前验收说明）
dotnet/（C# 源码、build_NET_Preview.bat、build/兼容 EXE）
experiments/GpuSingleFrame/（GPU 预览 C 源码与 UCRT64 构建、测试；仅 Source 包）
Lang/（zh-CN.ini、en-US.ini）
Utils/（FGS.ico、_FilmGrainSimplified/模板与备用纹理）
_LUT_Tools/（LUT 参考图；Current 为用户生成）
_AV1_Grain_Tables/（颗粒表）
_OpenSVPFlow/（.vpy、Plugins；私有环境按需安装）
Legacy/
    FilmGrain_Universal_CLI.bat
    FilmGrain_Universal_GUI.bat
    Utils/（旧 Bridge、不重编码 BAT、旧 GUI 和助手）
    _LUT_Tools/（旧图库 PS1）
    _OpenSVPFlow/（旧安装/更新脚本）
    dotnet/Setup_Dependencies.ps1
Tests_Shared/（仅本地测试；不提交、不进入正式 Stable ZIP）
```

根 .NET EXE 运行时保持配置、`Lang`、`Utils` 资源、`_LUT_Tools` 参考图、`_AV1_Grain_Tables` 和 `_OpenSVPFlow` 运行资源的相对位置。`Legacy` 是可选独立归档目录，移走它不会让 .NET 改用脚本；缺少真正依赖时显示实际原因。

---

## FFmpeg 与 NVIDIA 驱动

当前已验证环境使用：

```text
NVIDIA Driver 617.14
FFmpeg Stable 9.1.git-FGS (rampageX/FFmpeg Windows x64 static)
```

默认 FFmpeg / FFprobe 目录：

```text
E:\EnCoder\FFMpeg\x64\bin
```

项目不根据固定 GPU 型号或 NVENC API 版本直接决定功能开关，实际可用能力仍由启动时的小型编码测试决定。最低驱动要求取决于当前 FFmpeg 构建采用的 NVENC API / `nv-codec-headers`。

更换 GPU、升级 NVIDIA 驱动或替换 FFmpeg 后，能力缓存会自动失效并重新检测。

混合显卡机器上的 Vulkan 序号与 NVENC/CUDA 序号互不等同。FGS 的 Vulkan 处理统一按现有检测识别的 NVIDIA 显卡名称选择设备，相关能力检查与编码／预览共用策略；不因独显初始化失败改用核显。任务日志中的 `[GPU] requested Vulkan adapter=...` 记录请求设备，FFmpeg 详细报告中的 `Using device:` 可核实实际设备。

底部仅展示 NVENC 能力，以及安装／更换组件后可扩展 FGS 的能力，顺序为 `H.264 / HEVC / AV1 / AV1-UHQ | FRUC / SVP-GPU | SVT-AV1`。组间以分隔符区分，无分类标题；悬停查看依赖与不可用原因。SVT-AV1 项检查本项目所需的特殊 10-bit SVT 构建及参数，不承诺 HDR 元数据保留。普通 x264／High10 不再占用底部空间，也不再执行启动时的五项 x264 能力测试；High10 高级选项仍在实际使用前校验，软件编码不会因旧硬件能力缓存被禁用。


需要人工检查时可以使用：

```bat
ffmpeg -hide_banner -encoders | findstr /i "hevc_nvenc av1_nvenc"
ffmpeg -hide_banner -filters  | findstr /i "blend_vulkan scale_vulkan bwdif bwdif_vulkan bwdif_cuda w3fdif"
ffmpeg -hide_banner -hwaccels | findstr /i "cuda vulkan"
ffmpeg -hide_banner -h decoder=libdav1d
```

升级驱动或 FFmpeg 后建议至少重新测试：

- HEVC / AV1 Main10；
- 29.97i → 59.94p、25i → 50p；
- Vulkan Grain 合成；
- 23.976 / 24 fps 转换后的时长与音画同步；
- MP4 / MKV 音频、字幕、附件与章节行为；
- AV1 最终 `grav1synth inspect`；
- 实际编码速度。

不要把外部 FFmpeg 目录中的 DLL 覆盖到 grav1synth 目录，两者的运行时依赖应保持独立。

---

## 已知限制

- 当前应用面向 Windows / .NET Framework WinForms；
- HEVC/AV1 NVENC需要NVIDIA GPU；x264使用CPU，实际CUDA/Vulkan/插帧能力另按所选功能检查；AV1、UHQ、B-frame、AQ和NVDEC等取决于GPU、驱动及FFmpeg组合；
- HEVC / H.264 扫描 Grain 会增加编码压力和码率需求；
- H.264 x264 Grain 使用 CPU 编码，选择 Medium / Slow 或 2-Pass 会显著增加耗时；
- AV1 Film Grain 的显示依赖播放器和解码器正确实现 Film Grain Synthesis；
- 部分平台和转码软件会移除 AV1 Film Grain metadata；
- MP4 兼容模式不会保留字幕、附件和数据流；
- 启用 LUT 时，部分处理链会转为软件滤镜路径，速度可能下降；
- 自动反交错依赖 FFprobe `field_order`，异常标记素材需要人工确认；
- OpenSVPFlow 逐行 SDR 继续使用 YUV420P8；AUTO/Preserve 下符合条件的逐行 BT.2020/PQ 或 HLG 10-bit 4:2:0 输入可使用 CPU10 / GPU16 并保持 10-bit 输出，默认目标 60 fps；隔行按原规则绕过；
- RL-R02k 候选：明确 PC/TV 的 12-bit BT.2020 PQ/HLG 4:2:0 可进入 OpenSVPFlow 高位深路线，GPU16 从 P12 直接转 P16 渲染后输出 P10；CPU10 先转 P10。保留实际 HDR 范围，最终为 10-bit；12-bit TV PQ GPU16 已通过实机及视觉/音画同步验收。须同时更新匹配的 `.vpy`。
- OpenSVPFlow 高位深路线采用 8-bit 运动分析与高位深渲染分离：GPU16 输出经 P16 转回 P10；T600 上已有 HDR10 实机成功记录，用户更新 DLL 后报告 HLG GPU16/CPU10 通过，其它未测 HDR 格式不能据此推断支持；
- H.264 High10 为实验功能，兼容性明显低于标准 H.264 High 8-bit；
- HDR Preserve 的 AV1 静态 HDR10 核验限于前述明确准入路线；HEVC Main10 沿用现有处理。Dolby Vision RPU 与 HDR10+ 动态 metadata 不在当前处理范围；
- LUT 智能过滤属于保守启发式分类，不保证能从任意 `.cube` 数值表完全推断创作者意图；
- 特殊 HDR、VFR、多视频流和非常规容器建议先使用短片验证；
- 强制取消任务可能留下未完成输出或 `__AV1GS_TMP_*` 临时目录；
- 重要素材应保留原文件，并在归档前检查画面、音频、时长、流信息和 Film Grain 验证结果。

---

## 如何选择

**AV1 + grav1synth**  
适合重视低码率效率、批量处理，以及希望在较低码率下仍保留明显 Film Grain 的场景。Film Grain 由播放器解码时合成。

**HEVC + 真实扫描 Grain**  
适合重视真实 Grain Plate 质感、10-bit 主输出和 NVENC 编码速度的场景。

**H.264 x264 Grain**  
适合需要真实像素颗粒，同时更重视 H.264 平台兼容性和 `tune grain` 颗粒保留的场景。

**Digital Grain**  
适合不想准备 Grain Plate、希望直接使用连续强度控制和较高处理速度的场景。

**GPU Film Grain (FGSIM)**  
适合希望使用 GPU shader 路线生成颗粒的场景。

当前默认：

> **AV1 Main10 + grav1synth Film Grain，输出 MP4 / AAC 256k。**

需要上传到会二次转码的视频平台时，再额外生成一份将 Grain 烘焙到像素的 H.264 / AAC 上传母版。

## 构建与发布

本地构建运行 `dotnet\build_NET_Preview.bat`。正式 Stable 由 Windows runner 从同一源码构建两处 EXE，并执行 Microsoft Framework API 成品审计；审计失败会停止构建或发布。

维护者使用 `release.bat --dry-run <版本号>` 检查发布准备，通过后执行 `release.bat <版本号>`。版本变化与验证范围见 [CHANGELOG.md](CHANGELOG.md)。


### HDR 转 SDR：GPU 默认与兼容回退

默认 Hable 转换在共享预处理开始前实际检查 Vulkan/libplacebo 能力，支持时使用 GPU；不支持时自动沿用 CPU 并在任务日志说明原因。Spline 和 BT.2390 仅使用 Vulkan，失败时明确报错；其他色调映射算法保持原实现。HDR 保留不受影响。源码发布准备包需先完成 Windows 编译。


### 界面主题

高级设置各分页在显示前完成主题底色、目标页控件与布局准备，并使用背景缓冲；快捷入口直接打开对应页。

应用内确认、信息、警告和错误提示统一使用暗色弹框；宽度为 400 逻辑像素，随 DPI 缩放，高度随文字增长，按钮整组居中。文字与框体同底色；超出屏幕可容纳高度的长消息使用暗色滚动条，支持选择和 Ctrl+C 复制。文件和目录选择仍使用系统窗口。

普通设置窗和高级设置快捷小窗使用统一的子控件合成绘制与背景缓冲；列表、日志及图片预览保留独立更新，仅对适合的操作区应用局部缓冲。

程序自身的确认、信息、警告和错误弹框统一使用暗色窗口、现有主题控件及 FGS 图标；按钮含义、默认焦点和返回结果沿用原调用。长内容可滚动，Ctrl+C 复制标题和消息。文件及文件夹选择器使用 Windows 原生窗口。

状态栏太阳/月亮单击切换浅色或暗色，并固定为手动选择；右键选择“跟随系统／浅色／暗色”，菜单显示当前模式，悬停提示显示实际生效主题。选择自动保存，首次无配置启动默认跟随 Windows 应用主题；升级保留原有浅色或暗色选择及其他个人参数。

跟随系统时，启动读取 Windows 默认应用模式，并在运行期间响应系统变化；手动指定时不受系统变化影响。系统读取失败使用浅色，监听失败保留启动读取结果。恢复路径或编码参数默认值不改变主题；恢复主题默认请右键选择“跟随系统”。

统一主题覆盖主界面、网络代理、AV1 颗粒烘焙、路径配置、高级设置、依赖向导、工具任务、字幕设置、颗粒预览、裁剪、调色及 LUT 图库。已打开与随后打开的应用窗口、应用右键菜单随主题更新，窗体统一使用 FGS 图标。视频、缩略图、颗粒纹理及字幕色块保持实际内容。

工具提示跟随当前窗口的深浅主题，长文本自动换行并限制宽度。主窗口、设置、字幕、LUT 图库、资源监控、工具栏、文件列表与底部硬件状态标签共用提示绘制。提示在鼠标附近显示，靠近屏幕边缘时自动调整到当前显示器工作区内；包括高级设置中的 Lookahead 与 OpenSVPFlow 调教预设。

系统文件、颜色、字体和消息对话框、系统菜单及标题栏采用 Windows 自身外观，部分原生控件边缘与焦点显示受 Windows 版本影响。完整日志通过系统关联程序打开，外部程序外观由其自身决定。

主界面百分比颗粒强度从 15% 起、每步 5%，四档对比统一为 15% / 40% / 70% / 100%，选中值原样同步；FGSIM 保留命名档位；预览时长提供 30/60/120 秒，可手动输入 1～86400 整数秒。文件列表列宽适配窗口，完整路径可通过悬停提示查看；日志自动换行，保留垂直滚动。

### 文件队列设置模式

文件区提供“独立配置”勾选框，启动时默认不勾选，即统一设置模式。统一模式为列表中所有文件使用当前设置；独立模式下单选文件即可在原主界面和高级窗口编辑，切换文件会保留该文件的设置。多选用于批量应用预设或粘贴配置，不把主界面手动编辑自动广播给所有选中文件。切回统一模式不会删除已有独立配置，再次进入独立模式会恢复。

首次进入独立模式及新加入的文件，先从进入该模式时的统一设置创建独立副本；首次手动选中尚未设置的文件时，继承上一文件当前流程。返回已设置文件则恢复自身配置；显式应用预设或粘贴的配置保留。工具路径、输出/临时目录、主题、代理和硬件能力仍为应用全局设置。文件队列与独立配置仅在当前会话中保留。点击开始后冻结本轮配置，按列表顺序执行。

文件列表显示文件名、大小和状态（等待、处理中、结束、失败、已取消或未执行）；完整路径保留在悬停提示中。开始执行后自动选中正在处理的文件并滚动到该行，完成后跟随下一项。

底部“预览编码／起始／持续”为当前主窗口共用设置。切换文件、切换统一或独立模式、队列自动选择下一项时均保留当前值，只有主动编辑才改变；开始时仍将这组值冻结到本轮任务。

### CPU Grain 调优

SVT、x265、x264 的高级选项均提供 Grain 调优：自动（默认，随添加颗粒）、开启（不添加新颗粒也针对源视频颗粒调优）、关闭（不使用调优，仍可添加颗粒）。三个编码器分别保存；完整窗口与速度／质量旁小窗共用设置。此项属于高级参数，完整预设保存，简单预设保留目标当前值。旧配置缺失此项按自动处理。

### SVT 调校方案

高级设置提供 FGS 推荐、HandBrake 调教。主动选择方案才填入参考值：FGS 为 preset 6 / RF30 / 自动 Grain；HandBrake 为截图 preset 4 / RF30.5 / VQ。随后可修改 preset、质量或切换 VBR；重新打开窗口不恢复参考值。底层参数固定、只读且可复制，不能输入任意命令。HandBrake 使用截图的 variance boost、QM、ac-bias、tf-strength、qp-scale-compress-strength、sharpness 六项均为1；keyint=10s 按实际编码输出帧率换算成 FFmpeg 的帧数 GOP（四舍五入）。FGS 两方案都固定 hbd-mds=1、film-grain=0，Grain 调优仍可独立覆盖 tune。名称表示截图参考组合，不承诺与不同版本 HandBrake 输出完全一致。方案属高级设置，完整预设保存、简单预设保留目标当前值；旧配置默认 FGS。

### CPU 依赖与高级入口

主 FFmpeg 路径指向同时包含 ffmpeg.exe、ffprobe.exe 的目录；FRUC Vulkan 始终在主 FFmpeg 检测和执行。SVT-AV1-HDR 的实验 CPU 路线可指定独立特殊版 FFmpeg；普通 libsvtav1 不因编码器同名而被误认为 SVT-HDR。相关参数在执行前经短编码验证并缓存，不支持则停止。独立特殊版 SVT-HDR 与主 FFmpeg FRUC 的单进程组合暂不支持。SVT 参数颗粒的外部 `grav1synth` 最低版本为 0.2.2。

速度／质量旁的小箭头只显示当前实际编码方式的高级设置；原高级按钮保留 AV1 / HEVC / H264 / 插帧 / HDR / 音频 / 其它七页。两入口使用同一组参数；小窗恢复默认只影响当前方式，完整窗口恢复默认作用于当前页，确定后保存，取消不保存。

x265 默认 medium，可选 tune=grain。实验性 Threaded ME 默认关闭，当前要求 CRF、至少32个逻辑处理器；VBR 或处理器不足时停止并说明，不静默丢弃选择。它不保证加速。

旧版根目录 UserPresets 在首次使用预设时自动迁移到 Presets\User，预设ID与五个快捷绑定一起保留。新目录已有用户数据且旧目录非空时停止预设操作并列出两处路径，不自动覆盖或合并；旧目录损坏也会停止迁移并保留原件。


### 剪切文件的音画时间轴

FGS 保留输入的音视频时间关系。非零起点、音频提前（包括 TS 关键帧前保留的音频）不单独视为文件损坏，无需先把播放器显示的负延迟归零。处理后的视频出现前可能仍有一段声音。

普通 SDR 的 CPU / NVENC 任务在共同入口绑定时间轴；AV1 最终封装、HDR、反交错及插帧复用各自已有的共享处理，不重复添加普通补偿。FGS 不为此额外执行整片重封装、转码，也不主动裁掉开头有效音频。探测失败会停止；缺失或跳变时间戳、素材内容本身失步等情况需要保留原文件和日志另行检查，不能视为本轮修复已经覆盖。

日志中的 `source_common`、`video_delay`、`audio_shift` 以及 AV1 的 `coded_video_origin` 用于核对时间轴来源与补偿。任务结束的 `[Timeline probes] unique=... reused=...` 仅统计时间轴专用探测：同一任务内文件身份未变时复用，文件改变则重新探测，不跨任务缓存。该数字不代表所有媒体、硬件或帧率探测次数。


### 批量队列的媒体信息读取

添加多个文件后，FGS 在后台按队列顺序串行读取媒体信息。选中或多选文件只更新界面，不取消其它文件正在进行的读取；已完成且文件身份未变化的结果直接复用。主 FFmpeg 或输入文件改变时，已有结果会失效。

编码开始前会检查本轮未完成的队列文件。若还有文件正在读取，界面显示剩余数量，不冻结不完整的逐文件配置；就绪后再次点击开始。真正读取失败的文件会汇总提示，可将对应文件移除后重新添加来重试。普通/独立队列共用此就绪检查。日志的 `[Media probe] start/complete` 用于核对实际读取次数，不增加编码或硬件检测。

### 独立模式连续设置
首次选中尚未独立设置的文件时，继承当前文件的处理流程，便于连续只改一两项。再次选中已设置的文件会恢复其自身配置；预设和粘贴明确分配的配置也会保留。字幕绑定仍属于目标文件，预览开关、起点和时长继续共用。未选中过的队列文件仍保留原始默认配置，继承仅发生于手动选中时。


### 特殊版 FFmpeg 能力检测
主 FFmpeg 配置下显示 `fruc_vulkan` 能力，FRUC 状态栏检测及实际编码统一使用主 FFmpeg；特殊版 FFmpeg 仅显示 SVT-AV1-HDR 独立检测（保留实验入口）。SVT-HDR 检测采用 64×64 单帧 10-bit、hbd-mds=1 / tune=6 微型编码，结果随工具签名缓存；不修改编码配置。单击状态栏 FFmpeg 可查看实际生效的稳定版和特殊版路径、版本，以及显卡和驱动。单击 NVEncC 可查看 FRUC、AI、TrueHDR 能力及工具详情。双击任一标签可定向刷新对应信息。

### 队列失败、续跑与重新处理
高级 → 其它 → **跳过队列中失败的文件**：默认关闭；开启后，执行失败保留“失败”状态并继续下一项。该选项属于整个队列，在开始时固定，不跟随逐文件配置或预设变化；用户取消始终停止整个队列。存在失败时，最终结果仍报告失败，日志保留逐项结果。启动前的配置、媒体信息和空间检查仍须通过。

再次点击开始时，跳过当前列表中已完成的文件，按原列表顺序重试失败、取消和未执行项；移除失败项后可直接继续剩余项。完成状态保留到重置状态、移除或清空列表，不跨程序重启保存。需要重做文件时，选中后右键选择“重置状态”，状态恢复为“等待”，再点击开始即可。支持单选、多选及统一/独立模式；只重置所选文件的队列状态，不改变配置、预设、字幕绑定、裁剪、预览范围或已生成的文件。队列运行期间不可重置。修改配置本身不会自动重做已完成文件。

AV1 颗粒百分比处理兼容 grav1synth inspect 对无色度颗粒平面输出的短零系数：仅补齐不参与渲染的色度零系数，保持事件时间、随机种子和有效 AR 系数；100% 仍走原路线。


### 图库固定模式与收藏位置
固定界面按当前卡片尺寸与实际可用区域判断整页容量，不以 1610×950 等固定外框尺寸为门槛。固定状态下滚轮继续循环翻页；最小化及布局调整的短暂尺寸变化不解除固定。关闭后保存内容区域尺寸，重新打开时恢复；旧外框尺寸仍兼容。

普通目录和最近使用中，点击星标仅更新收藏状态，保留目录、搜索、页码与当前卡片；在“我的最爱”取消收藏后仍停留当前页，末页为空时退到最后一个有效页。目录弹出列表与滚动条跟随深浅主题。


收藏后星标显示黄色实心星，取消收藏恢复空心星。主界面右下角版本号可点击打开项目 GitHub 主页。配置页主 FFmpeg 与特殊版 FFmpeg 标签旁的 `[?]` 分别打开原有 Windows Stable 下载页及 SVT-AV1-HDR 实验构建页面；FGS 自编版在 [rampageX/FFmpeg Releases](https://github.com/rampageX/FFmpeg/releases) 提供，悬停可查看网址。

### 任务栏处理进度

任务栏图标同步主界面处理进度：无明确百分比时显示滚动动画，有明确进度后显示进度条。多文件沿用现有队列总进度，统一/独立模式均支持；完成、失败、取消及启动失败后清除。最小化后仍可查看，不增加媒体探测或改变编码流程。

任务日志显示 FGS 自身的准备、文件切换、处理阶段、进度及完成/失败/取消结果；阶段变化新增记录，当前总进度、FPS、Speed、ETA 原位更新（最多每秒一次）。蓝色为正在处理，黄色为 CPU 高开销提示或取消，绿色为成功，红色为失败；已离开的阶段采用低对比度颜色。复制/清空仅操作可见阶段记录，完整日志按钮打开未删减的原始日志文件。右侧实时编码监视器、任务栏进度、磁盘 Session/Task 日志及编码流程不变。

### 自动选择界面语言

语言下拉提供自动、中文、English 三档，保存后重新打开生效。新配置默认 AUTO，按 Windows 当前显示语言选择（中文系统使用中文，其它使用英文），不依据地区格式或键盘语言。已有手动设置保留。中文日志字体为 Microsoft YaHei UI 9 pt，英文为 Consolas 9 pt；外部工具原始日志保持原文。

### 内置预设百分比强度
非100%的内置胶片预设使用与 grav1synth v0.2.2 一致的完整原始表，先缩放强度、再向视频应用一次；普通编码和不重编码添加/替换共用此路径。100%保留原 --preset 路径。预设四档预览直接使用完整原表生成各档，不再提取模型；ISO保留原处理。原始表压缩内置在程序中，无需安装额外表文件。更新 grav1synth 或自定义其内置预设时需同时核对这些表；本轮测试脚本比较14种预设的实际输出。

### AV1 颗粒烘焙的自动码率

烘焙窗口按所选烘焙编码器、源分辨率和源帧率采用普通档推荐，不使用主界面的输出帧率或高动态选项。自动模式显示目标码率（kbps）；多文件目标不同时显示范围。VBR 实际平均码率可能与目标不同。


### NVEncC 插帧

配置窗口可设置包含 `NVEncC64.exe` 的 **NVEncC 目录**。插帧新增 `NVEncC FRUC` 和 `NVEncC AI`，现有 OpenSVP/FRUC Vulkan 保留。未配置、未通过可选工具版本/帮助检查或已知硬件不支持时显示灰色，选择时说明原因。目录可留空，不影响其他功能。

可选工具的版本、帮助和设备列表在配置检查、打开插帧菜单或实际执行时按需读取，并按 NVEncC 路径/文件签名缓存。FGS EXE 更新不使该缓存失效，不增加启动硬件检测。通过此检查只表示功能入口存在，DLL 和实际输入的可用性由真实运行确认；失败停止，不更换引擎。

NVEncC FRUC 使用 8-bit SDR；NVEncC AI 还支持符合上述要求的 10-bit HDR 保留。高位深原生 SDR 和隔行输入维持原有保护，不静默降精度。HDR 选择 AUTO/转 SDR 时，沿用原有 HDR→SDR 前处理完成后再进入 NVEncC。当前 NVEncC 生产端明确使用软件解码 `avsw`，GPU 硬解开关不代表其已经通过硬解验证，日志记录软件回退。

NVEncC FRUC 使用现有目标帧率。AI 插帧只允许源帧率整数 2～8 倍，例如 `2x`、`3x`；23.976→60 等非整数倍率停止并提示，不用重复/丢帧补齐。高级→插帧提供 AI low/medium/high，默认 medium，切镜检测开启。预设、统一/独立队列和编码预览共用原生准备入口及设置快照。源 AV1 转 SVT 并替换外部参数颗粒的组合尚未验证 NVEncC 关闭源颗粒合成，因此该组合停止；不改变既有路线。

NVEncC 通过未压缩 **NUT 二进制内存管道**交回原编码核心，不做最终有损编码，也不添加测速用的 raw/NUT 整片落盘。HEVC/H.264/CPU 单次编码直接消费管道；AV1 已支持的直连路线不写整片 FFV1；不满足直连条件的 AV1 插帧缓存、CPU 多遍编码原有渲染缓存及 HDR→SDR 原有工作文件仍沿用并在任务后清理。此处并不承诺所有编码路线都没有中间文件。

状态条的 NVEncC 为独立分隔组，显示可选工具版本和检测状态；悬停查看 FRUC / AI 各自结果，点击仅刷新 NVEncC，不触发整机硬件重测。未配置显示灰色，启动只读取已有缓存。
