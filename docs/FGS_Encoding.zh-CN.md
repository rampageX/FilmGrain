# 编码、音轨与封装

[English](FGS_Encoding.md) · 简体中文

编码器选择、质量与码率、音轨策略、字幕和成品封装的技术参考。

[项目首页](../README.zh-CN.md) · [版本记录](../CHANGELOG.zh-CN.md)

## 编码器与后端

主界面提供 AV1 / HEVC / H264 三个编码家族，勾选旁边 CPU 开关切换软件编码：

| 编码家族 | 硬件方式 | CPU 方式 | Film Grain |
|---|---|---|---|
| **AV1** | AV1 Main10 NVENC | SVT-AV1-Tritium，10bit | 两种后端支持 Film Preset / Photon ISO / Grain Table 参数颗粒及 Digital / FGSIM / 扫描 Grain Plate |
| **HEVC** | HEVC Main10 NVENC | x265，10bit | 数字颗粒、FGSIM、真实扫描 Grain Plate |
| **H264** | H.264 NVENC High，8bit | x264，可选 High10 | 数字颗粒、FGSIM、真实扫描 Grain Plate |

SVT / x265 提供 VBR 与 CRF；x264 沿用单遍／两遍／三遍 VBR。CPU 表示最终压缩编码使用软件，插帧、扫描颗粒或 HDR 转 SDR 等前处理仍可能使用 GPU。SVT / x265 支持 SDR 与 HDR 转 SDR。SVT 默认保留 HDR，已知 SDR 处理及显式转 SDR 除外，详见 HDR 章节说明；x265 同样默认保留 HDR。

默认配置为 **AV1 Main10 + MP4 + AAC 256k**，输出帧率默认「保持原帧率」。已保存预设按预设自己的帧率选择恢复。

默认统一选择 AV1 家族：支持 NVENC AV1 时使用 NVENC，否则选择 CPU·SVT。依赖缺失时明确报错。已保存的显式预设和队列选择保持原值。

## CPU 编码

主界面的编码方式为 AV1 / HEVC / H264，右侧 CPU 开关分别选择 SVT-AV1-Tritium / x265 / x264。未勾选时使用原有 NVENC 路线。不重编码入口保留。

| CPU 路线 | 码率模式 | 颗粒 | 默认 preset |
| --- | --- | --- | --- |
| AV1 / SVT-AV1-Tritium | CRF / 单遍目标码率 | Film Preset / ISO / Table 编码后应用参数模型；Digital / 扫描 / FGSIM 像素烘焙；内部 film-grain=0，Grain 调优另行控制 | 6 |
| HEVC / x265 | CRF / 单遍目标码率 | 同上；开启颗粒时 tune=grain | medium |
| H264 / x264 | 原有单遍／两遍／三遍 | 原有三种像素颗粒 | faster |

SVT 与 x265 的质量模式使用 CRF，不能把数值与 NVENC CQ 横向比较。默认 CRF 起点分别为 30 / 22，不保证视觉无损；自动 CRF 使用这两个起点。速度行右侧箭头打开当前实际编码方式的小窗（NVENC / SVT / x265 / x264），只保存该方式的高级选项。主界面“高级设置”保留完整七页，AV1 / HEVC / H264 各页均含对应硬件和软件选项。两种入口共用控件、配置键、默认值和校验；HDR 和插帧箭头分别打开当前功能的小窗，仅保存对应参数。

SVT-AV1-Tritium 实验编码需特殊版 FFmpeg 中的对应编码器；使用独立特殊版路径时，FGS 执行前验证 10-bit、实际参数及 Tritium（旧 HDR 版亦可用于原参数）标识，不静默更换编码器。正式 FFmpeg 负责 FRUC Vulkan，特殊版只提供 SVT 特殊版 与实验性功能；独立特殊版 SVT 特殊版 暂不能与正式版 FRUC 共用单进程编码图。编码器能力检查按程序路径、大小、修改时间及参数缓存，浏览或应用预设不触发全面硬件检测。

x265 Threaded ME 为实验开关，默认关闭。官方说明其要求至少 32 个逻辑处理器，且与 VBV 不兼容；本版仅允许 CRF 组合，条件不满足直接提示，不假装启用。高频 CPU / 4K 不保证加速；13600K / 5800H 不满足上述线程门槛。

CPU 路线支持 SDR 和 HDR 转 SDR；SVT 的 AUTO 默认保留 HDR，x265 同样默认保留 HDR。扫描颗粒、FRUC、部分反交错／FGSIM 等预处理仍可能使用 GPU，CPU 开关指最终视频压缩。GPU AV1 / HEVC 已有的 P010 HDR 路线维持原有实现。

简单预设包含 CPU 编码器及 CRF／码率模式；CPU preset、Threaded ME 为高级设置，简单预设保留目标值，完整预设保存它们。旧格式预设缺少 CPU 编码器标识时，原 slot 2 仍解释为 x264。

## NVENC CQ 目标质量模式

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

## 高级编码：音频与 NVENC Multipass

音频策略与 MP4/MKV 容器分别选择。高级 → 音频提供：

- **跟随容器（默认）**：保留原有行为，MP4 转 AAC，MKV 复制原音轨（DVD／Blu-ray 封包 LPCM：pcm_dvd/pcm_bluray 例外，转 AAC）；AAC 默认 256 kbps。
- **智能保留**：MP4 按保守兼容策略复制 AAC/MP3/AC3/EAC3，其它音轨转 AAC；MKV 保留原音轨，pcm_dvd/pcm_bluray 例外，转 AAC。已有 AAC 128 kbps 可直接保留到 MP4，不会因为默认 256 kbps 再编码。
- **全部复制**：保留压缩音轨；不符合 MP4 兼容策略或 MKV 遇到 pcm_dvd/pcm_bluray 时停止并提示，不擅自转换。
- **全部转 AAC**：可对 MP4 或 MKV 输出 AAC；码率可选 128/160/192/256/320 kbps。

AAC 码率仅对实际重编码的音轨生效，复制音轨忽略此设置。“接近源音轨”逐条读取音频码率；缺失时最多读取 128 个音频包估算，再取相近的常用 AAC 码率。仍未知时按声道回退：单声道 64、双声道 128、多声道 384 kbps，并在任务日志说明。该选项控制码率和体积，不承诺跨编码格式同等音质；不会用整个视频文件的总码率冒充音频码率。

主输出保留原有多音轨映射；独立烘焙仍只处理第一音轨，转换时沿用双声道/48 kHz 规则。智能模式复制兼容的单/双声道音轨时保留原采样率和压缩数据；多声道独立烘焙需转换，严格复制模式会明确停止。Opus 转 AAC 是本工具面向播放器兼容性的策略，不表示所有 MP4 实现都不能容纳 Opus。

AV1、HEVC 与 H.264 NVENC 主输出可分别选择 NVENC Multipass：**FGS 推荐（默认）／关闭／四分之一分辨率／完整分辨率**。FGS 推荐：快速档优先 QRes，标准 / AV1 UHQ / 高动态优先 FullRes，并按各编码器实测能力处理；手动值仅覆盖该主编码线的 multipass，不重设其它参数。不支持的手动档位明确停止；独立烘焙维持已有视频推荐组合。NVENC multipass 是逐帧内部分析，不是 x264 整片两遍编码。

x264 插帧两遍/三遍共用一次完整渲染后的无损缓存，插帧、LUT、颗粒、字幕和画幅仅计算一次。非插帧 x264 多遍仍逐遍计算滤镜；是否增加整片缓存需要结合片长、效果负载和磁盘成本评估，目前不默认生成。

### SVT-AV1-Tritium 高级设置

SVT 的 CRF 支持 0.25 步进。整数沿用 FFmpeg 的 CRF 选项，小数由 SVT 原生参数传递，执行前检查编码器报告的实际 CRF。正常 SVT 编码监控的区间／平均码率与字节数采用视频包的 PTS、时长和大小，不含音轨或封装开销；RIFE Direct 使用现有视频专用 TS／IVF 临时流的已完成输出时钟与字节数（含轻量视频流封装开销，不含音轨）；结束时使用原生编码计数，最终音频封装不覆盖该统计。其他路线保留原有封装码率统计并明确标注。

推荐使用 [FGS FFmpeg Master/Nightly](https://github.com/rampageX/FFmpeg/releases)，Stable 不变。旧 SVT-AV1-HDR 仍可使用其支持的原参数，新参数不受支持时执行前停止，不静默移除。FGS 原有默认 preset、质量、调校方案、Grain 调优及内部 film-grain=0 均保持。Tritium 自身未显式指定的参数沿用该编码器默认值，可能不同于 HDR 版。

- **FGS Grain Hunter**：独立的源颗粒保留方案。选择后填入 preset 6、CQ 30.5、tune 6、Daala 2、Daala RD 1、Daala Filtering 0、内部 film-grain 0、scd 1、min-keyint -1、auto-tiling 1、low-memory 0；可继续调整。切换调校方案重新填入该方案的参数，避免 Hunter 参数残留到 HandBrake 或 FGS 推荐。用户在 HandBrake Tritium 1080p 战车样本初测为 50 FPS / 19 Mbps，对照 VQ 75 FPS / 17 Mbps，主观颗粒和锐度更好；非同码率对比，不主张普遍画质效率优势。
- 微调：AUTO 沿用旧 Grain 调优（0/VQ 或 6/Grain）；显式 0、1、2、4、5、6 覆盖 Grain 调优。主动选择 HandBrake 调校时联动 VQ、preset 4、CQ 30.5 与原基础参数；选择 FGS 时恢复原方案初始值。SSIM、MS-SSIM、VMAF 仅支持 CQ；IQ（3）仅用于静态图像，不在视频微调列表中开放。
- Daala / RD / Filtering：分别 0–4、0–1、0–3；DEFAULT 不传参。
- 内部 Film Grain：默认 0，-1 为自动分析，需关闭 FGS 添加颗粒；不更改既有 Film Preset、Grain Table、Workshop。Seed 留空为默认，-1 为内置池，或逗号分隔 1–65535；Multiplier 为 DEFAULT 或 0–2，仅自动分析时传递。
- SCD、Auto Tiling 为 DEFAULT / 0 / 1；Min Keyint 为 DEFAULT、-1、0 或正整数帧；Low Memory 为 DEFAULT / 0 / 1 / 2。
- 独立的 SVT-AV1 高级页沿用 OpenSVPFlow 的控件布局：左侧单列设置，右侧显示实际编码字符串，无需滚动。VMAF 等可选功能由实际编码预检决定；未编入 mc-denoise，不开放。

SVT / x265 的输出文件名不附加位深后缀；x264 启用 10-bit 时使用 `_H10` 后缀。

高级编码按 AV1、SVT-AV1、HEVC、H264 排列。AV1 页仅包含 NVENC 硬件设置，SVT-AV1 页包含 SVT-AV1-Tritium 软件设置；HEVC 和 H264 各自保留对应的 NVENC 与 CPU 设置（x265 / x264）。AV1、HEVC 与 H264 NVENC 的 Spatial AQ（默认8，0关闭）和 Temporal AQ（默认关闭）独立保存，只对该编码器支持的能力生效；不影响另一家族或 CPU 编码。音频为全部编码共用设置，单独放在“音频”页。恢复默认只重置当前页，确定后保存；取消不保存。

Lookahead 的数值是请求深度，可能受到编码器、B 帧、驱动及 FFmpeg 缓冲配置约束；不能仅凭可选数值判断实际深度，也不将 27 视为 RTX 4080 的固定上限。

## AV1 UHQ

当硬件能力探测确认当前 GPU、驱动与 FFmpeg 支持时，速度 / 质量中会出现 **UHQ**：

```text
preset：p4
tune：uhq
multipass：fullres
```

UHQ 由编码器自身进行更深入的时域分析和帧结构决策。能力探测未通过的环境不会显示该选项。

### AV1 / HEVC SFE 多引擎并行

AV1 Standard / UHQ 可选 **“多引擎并行 ×N”**，对应 NVIDIA NVENC Split Frame Encoding (SFE)。

HEVC 主编码同样支持 **“多引擎并行 ×N”**，默认关闭，按 HEVC 自身能力检测决定是否可用及引擎数量。AV1 与 HEVC 分别检查，不能以 AV1 可用推断 HEVC 可用。SFE 将一个编码任务分配给多个编码引擎，提高单任务吞吐量，可能降低压缩效率；它不会并行运行多个队列文件。H.264 NVENC 和 x264 不提供 SFE。

`×N` 由当前硬件实际编码引擎数量和能力检测决定，不按 GPU 型号硬编码。启用颗粒时SFE同时检查grav1synth **0.2.2或更高版本**兼容性；关闭颗粒时只要求实际编码器能力，不因颗粒专用grav1synth缺失阻止SFE；AV1 FAST、H.264 NVENC 与 x264 不使用该选项。HEVC 不依赖仅用于 AV1 颗粒元数据的 grav1synth；其开关与限制另见“H.264 NVENC 主编码线与 HEVC SFE”。

## NVENC AQ 与帧结构

`高级设置 → AV1 / HEVC / H264` 分别提供对应 NVENC 的独立 Spatial AQ 与 Temporal AQ 控制。Spatial AQ 可选 `0 / 4 / 8 / 10 / 12 / 15`，默认 `8`，其中 `0` 表示关闭；Temporal AQ 为同行复选框并默认关闭。三线分别保存并服从各自能力检测，不作用于 CPU 编码。AV1 FAST / STD 同样可手动设置 B-frames、B-reference、Lookahead、Spatial AQ 和 Temporal AQ，默认维持 FGS 推荐及 SAQ 8 / TAQ 关闭。UHQ 保留编码器自动 B 帧、B 参考、Lookahead 和 TAQ，用户的手动配置不丢失；Spatial AQ 仍可调整。普通 FFmpeg 和 RIFE 原生 NVENC 共用参数生成。

## H.264 NVENC 主编码线与 HEVC SFE

H.264 NVENC 与 AV1、HEVC、x264 同级，共用 HEVC 的 LUT、调色、颗粒、字幕、画幅、反交错、OpenSVPFlow、FRUC 与音频处理流程。附加上传副本功能已移除，每个普通任务只生成所选编码器的一个主输出。

H.264 NVENC 使用 High / 4:2:0 / 8-bit，Fast P5、Standard P7，按本编码器实测能力选择 Multipass、B帧、B参考帧、Lookahead 和 AQ。高级设置可分别覆盖 AV1（FAST / STD）/ H.264 / HEVC 的 Multipass、B帧、B参考帧和 Lookahead；FGS 推荐 B 帧为 4、B 参考为 middle；Lookahead 为快速 16 / 标准 27 / 高动态 32，需对应编码器支持。悬停各控件或标签可查看具体推荐与限制。不支持的手动设置明确停止。

H.264 自动码率采用与 x264 相同的推荐档位。HDR 输入在 AUTO / 转SDR下转为 BT.709，保留HDR10会停止。x264 High10 开关仅作用于 x264。

HEVC 多引擎并行使用 NVENC Split Frame Encoding（SFE），默认关闭；按 HEVC 独立查询引擎数量并进行真实 FFmpeg 小样本预检，允许后才启用选项。H.264 不支持 SFE。SFE 提高单任务吞吐量，可能降低压缩效率；已在 RTX 4080 上通过码流切片检查确认实际分帧。

## CPU Grain 调优

SVT、x265、x264 的高级选项均提供 Grain 调优：自动（默认，随添加颗粒）、开启（不添加新颗粒也针对源视频颗粒调优）、关闭（不使用调优，仍可添加颗粒）。三个编码器分别保存；完整窗口与速度／质量旁小窗共用设置。此项属于高级参数，完整预设保存，简单预设保留目标当前值。旧配置缺失此项按自动处理。

### SVT 调校方案

高级设置提供 FGS 推荐、HandBrake 调教。主动选择方案才填入参考值：FGS 为 preset 6 / RF30 / 自动 Grain；HandBrake 为截图 preset 4 / RF30.5 / VQ。随后可修改 preset、质量或切换 VBR；重新打开窗口不恢复参考值。底层参数固定、只读且可复制，不能输入任意命令。HandBrake 使用截图的 variance boost、QM、ac-bias、tf-strength、qp-scale-compress-strength、sharpness 六项均为1；keyint=10s 按实际编码输出帧率换算成 FFmpeg 的帧数 GOP（四舍五入）。FGS 两方案都固定 hbd-mds=1、film-grain=0，Grain 调优仍可独立覆盖 tune。名称表示截图参考组合，不承诺与不同版本 HandBrake 输出完全一致。方案属高级设置，完整预设保存、简单预设保留目标当前值；旧配置默认 FGS。

### CPU 依赖与高级入口

主 FFmpeg 路径指向同时包含 ffmpeg.exe、ffprobe.exe 的目录；FRUC Vulkan 始终在主 FFmpeg 检测和执行。SVT-AV1-Tritium 的实验 CPU 路线可指定独立特殊版 FFmpeg；普通 libsvtav1 不因编码器同名而被误认为 SVT 特殊版。相关参数在执行前经短编码验证并缓存，不支持则停止。独立特殊版 SVT 特殊版 与主 FFmpeg FRUC 的单进程组合暂不支持。SVT 参数颗粒的外部 `grav1synth` 最低版本为 0.2.2。

速度／质量旁的小箭头只显示当前实际编码方式的高级设置；原高级按钮保留 AV1 / HEVC / H264 / 插帧 / HDR / 音频 / 其它七页。两入口使用同一组参数；小窗恢复默认只影响当前方式，完整窗口恢复默认作用于当前页，确定后保存，取消不保存。

x265 默认 medium，可选 tune=grain。实验性 Threaded ME 默认关闭，当前要求 CRF、至少32个逻辑处理器；VBR 或处理器不足时停止并说明，不静默丢弃选择。它不保证加速。

旧版根目录 UserPresets 在首次使用预设时自动迁移到 Presets\User，预设ID与五个快捷绑定一起保留。新目录已有用户数据且旧目录非空时停止预设操作并列出两处路径，不自动覆盖或合并；旧目录损坏也会停止迁移并保留原件。

## 自动码率与高动态

AV1 NVENC / HEVC NVENC / H.264 NVENC / x264 共用可见的 VBR 自动码率策略。H.264 NVENC（`h264_nvenc`）采用与 x264 相同的普通／高动态推荐档位；CQ 模式使用目标质量设置，不套用下表的平均码率。主界面的“视频码率”直接显示计算后的 kbps，不是隐藏黑盒；编码开始后日志会再次输出分辨率档位、60 fps 基准、最终 FPS、FPS 系数、`b:v`、`maxrate` 与 `bufsize`。

### 60 fps 码率基准

| 输出档位 | AV1 普通 | HEVC 普通 | x264 普通 | H.264 NVENC 普通 | AV1 高动态 | HEVC 高动态 | x264 高动态 | H.264 NVENC 高动态 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| 720p | 3500k | 4000k | 5000k | 5000k | 6000k | 7000k | 10000k | 10000k |
| 1080p | 5000k | 6000k | 7500k | 7500k | 9000k | 11000k | 15000k | 15000k |
| 1440p | 7000k | 8000k | 10000k | 10000k | 12000k | 15000k | 20000k | 20000k |
| 2160p | 10000k | 12000k | 15000k | 15000k | 18000k | 22000k | 30000k | 30000k |

分辨率档位按最终输出画面长边选择：

```text
≤ 1280 → 720p
≤ 1920 → 1080p
≤ 2560 → 1440p
其余   → 2160p
```

最终码率再按最终输出 FPS 使用平滑系数：

```text
24 fps  ≈ 0.60
25 fps  ≈ 0.62
30 fps  ≈ 0.70
50 fps  ≈ 0.90
60 fps  = 1.00
120 fps ≈ 1.65
```

中间帧率线性插值，并按 500 kbps 步进取整。Field-rate 与 OpenSVPFlow 产生的最终 FPS 都会参与计算。

统一 VBV：

```text
maxrate = 平均码率 × 3
bufsize = 平均码率 × 6
```

### 高动态

“高动态”指高速运动 / 高复杂度画面，**不是 HDR**。

启用后除了提高自动码率，还会在能力探测允许时启用更适合复杂运动的编码器参数。取消“自动”后可以直接输入自定义 kbps；程序不会因为切换高动态而覆盖手动平均码率，但仍会按该值计算 3× / 6× VBV。

## 字幕

字幕直接烧写进所选主编码输出。

处理逻辑：

- HEVC：字幕直接烧写进主 HEVC 处理链；
- AV1：字幕烧写进 Main10 基础画面，再注入 Film Grain metadata；
- H.264 x264 Grain：字幕在前处理阶段完成后进入最终 x264 编码；
- 带字幕的主输出文件名增加 `_SUB`。

字幕来源支持：

- 内嵌文本字幕；
- 同目录同名 `.srt / .ass / .ssa / .vtt`；
- 浏览外部字幕文件；
- 多文件任务自动匹配。

外部字幕会优先按 Unicode BOM / 严格 UTF-8 识别；不是合法 UTF-8 时自动回退 **GB18030**，兼容常见 GBK / ANSI 中文字幕。

默认样式：

```text
字体：huiwen-mincho
字号：69（1920×1080 基准）
颜色：白色
Outline / Shadow：黑色 1 / 1
距最终输出底部：5 px
对齐：水平居中
```

字号、边距、描边和阴影可在 GUI 中调整，并按输出宽度相对 1920 px 等比缩放。

字幕位置始终以**最终输出画面的底边**为基准。启用 Cinematic 黑边时，字幕自然落在下黑边；不启用黑边时则直接位于视频底部。

## 容器与音频

### MP4

默认输出容器。

主输出音频转换为：

```text
AAC 256 kbps
```

可选启用 `faststart`，默认关闭。MP4 兼容模式不写入不兼容的字幕、附件和数据流。

### MKV

尽量复制并保留：

- 原始音频；
- 字幕；
- 附件；
- 数据流；
- 章节；
- metadata。

更适合完整归档。

---

### 剪切 TS 与音画起点

普通无颗粒x264/HEVC转码保留音视频共同起点，在LUT等局部时钟处理后恢复视频相对延迟；AV1临时IVF使用局部视频时钟，最终封装恢复相对延迟。无颗粒HEVC＋SVP的TS/MTS/M2TS管道复用x264的共享时间轴处理，保留前导音频。共用二进制管道防止标准输入 BOM 污染，同时监控全部连接进程及字节复制操作，非零退出或管道故障时停止剩余进程。

以上说明适用于无颗粒路线；启用颗粒的时间轴组合需按实际输出检查音画起点。

## 剪切文件的音画时间轴

FGS 保留输入的音视频时间关系。非零起点、音频提前（包括 TS 关键帧前保留的音频）不单独视为文件损坏，无需先把播放器显示的负延迟归零。处理后的视频出现前可能仍有一段声音。

普通 SDR 的 CPU / NVENC 任务在共同入口绑定时间轴；AV1 最终封装、HDR、反交错及插帧复用各自已有的共享处理，不重复添加普通补偿。FGS 不为此额外执行整片重封装、转码，也不主动裁掉开头有效音频。探测失败会停止；缺失或跳变时间戳、素材内容本身失步等情况需要保留原文件和日志另行检查，不能视为本轮修复已经覆盖。

日志中的 `source_common`、`video_delay`、`audio_shift` 以及 AV1 的 `coded_video_origin` 用于核对时间轴来源与补偿。任务结束的 `[Timeline probes] unique=... reused=...` 仅统计时间轴专用探测：同一任务内文件身份未变时复用，文件改变则重新探测，不跨任务缓存。该数字不代表所有媒体、硬件或帧率探测次数。

## 输出文件命名

输出名称按 GUI 面板顺序组织：原名 → 编码方式 → 速度 / 非默认多遍参数 → 码率 / 位深 → 帧率 / 反交错 / 画幅 → 颗粒及参数 → LUT → HDR / 字幕等其它标识。

- `Nature_AV1_UHQ_6000k_24p_GS_Classic35.mp4`
- `Nature_X264_SLOW_3PASS_18000k_24p_FG_DG68.mp4`
- `Nature_HEVC_FAST_12000k_24p_FG_CT35_STR85.mp4`

AV1 无重编码替换兼容旧版与当前名称，只更新颗粒部分，并保留单个 `_REPLACED` / `_ADDED`。旧顺序文件不会自动改名；新任务按当前名称判断是否已存在。

## 媒体兼容性（v5.5.2）

普通 SDR X264 单输入、单遍 MP4 的受验证图、H.264/HEVC NVENC 非隔行普通直接图，以及 AV1 NVENC 已支持的直接封装图中，主视频在前且仅有一个 PNG/MJPEG attached_pic 时，以独立流复制封面，不改变主视频编码设置或已有音频、章节映射。其他图、NVENC 隔行、AV1 IVF、封面在主视频前、多封面及特殊资源轨仍沿用原实现。直接 FFmpeg 阶段的指定 H.264/HEVC NAL 损伤诊断在成功退出时显示完成警告，保留现有输出，不改变失败清理、严格模式、日志或音画时间轴。警告不表示码流已被修复，也不保证所有损伤均可检出。详见 [专项验收](https://github.com/rampageX/FilmGrain/blob/ff7a2fbe3a06621e6cf1ab6d09f7907959649ece/docs/todo/FGS_Media_Compatibility_TODO.md)与[当前待办](todo/README.md)。

## 普通编码 GPU Zero-Copy II

v5.5.3 在实际普通编码图中按源格式、GPU 编解码与滤镜互操作能力自动准入。逐行 4:2:0 同位深 NVDEC CUDA→NVENC、符合原 P010 前置/尾端条件的 HDR→SDR 图，以及同位深 Vulkan 下载/上传融合，可减少主机内存传输。保持原编码器、码率/质量、音轨、时序和信号设置。预检未通过时保留原硬编图；真实硬编码失败不自动转软编。独立插帧、颗粒、复杂图或存在新像素转换的路线不强行改写。仅在确需 Vulkan/CUDA 互操作时使用已配置的 Special FFmpeg；若原 Stable MKV 采用固定 1 ms 时基而 Special 提供可配置时基，保持 1 ms。日志 `[GPU Zero-Copy II] active` 标明源、编码尾端与融合边界；未证明 8-bit 深度转换像素等价时保留原图。

RTX 4080 两轮实机（验收源码 `520303c4b6e47f983a168ab286afc265d3939159`；[Windows CI](https://github.com/rampageX/FilmGrain/actions/runs/50289104889)）：第二轮 HEVC SDR10、HEVC PQ/HLG HDR→SDR、AV1 PQ HDR→SDR、HEVC PQ HDR→SDR＋Resize 全部通过，H.264 SDR8 安全回退；6/6 完成，帧数、时间戳、音轨信息、色彩标签、前 12 帧编码前像素哈希逐组一致。第一轮 AV1 SDR10、CPU 解码→Vulkan→CUDA AV1 亦通过。第二轮实际编码阶段 4K HDR→SDR＋Resize 56.34→136.36 FPS、AV1 HDR→SDR 55.30→68.97 FPS、HEVC HDR→SDR 67.42→78.43 FPS；短样本前置准入开销及 HLG 波动不代表长片收益。最终平面格式 Resize 输出仍保留原主机下载/编码尾端，不宣称全流程零拷贝。
