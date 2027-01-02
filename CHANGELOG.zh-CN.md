# 版本记录

[English](CHANGELOG.md) · 简体中文

## v5.10.0 — QTGMC Rust 反交错（2027-01-03）

- 新增 QTGMC (Rust) v0.6.2 反交错算法，右侧快捷设置支持速度 Slower／Faster、2 倍场率／1 倍原帧率及 Auto／TFF／BFF 场序。默认 Slower、2x、Auto；默认算法仍为 BWDIF CUDA。主动选择 QTGMC 可处理未标记隔行的 SDR 素材，场序 Auto 缺失时按 TFF 处理并记日志，不悄悄切换算法。
- 复用 FFmpeg 解码 → QTGMC → FFmpeg 编码二进制管道，在裁切、缩放、调色和加颗粒前处理视频；音轨、字幕及章节沿用原源路线。编码预览共用管道，交互式单帧预览沿用现有显示滤镜。暂未覆盖 HDR 和精确保留 VFR 时间轴。随包提供固定版本独立 GPL-2.0-only CLI 和许可证，对应上游源码及锁定的 Cargo 依赖放入第三方源码包。
- 维护者验收 0A2BEBB3（Windows CI 53329071766：双界面、快捷设置与任务状态回读、实际 CPU 编码路线、PAL TFF／BFF 50p／25p、非零起点预览、SAR、明确 BT.601、10-bit、AC-3 音频包哈希及取消清理）。i5-13600K／RTX 4080 实测 1080p25→50p HEVC Main10，QTGMC 管道 Slower／Faster 分别为 68.07／176.60 fps，整条任务耗时 7.743／3.103 秒；代表性 DVD 画质经维护者验收。成绩仅对应此次素材及设置。

## v5.9.3 — 插帧兼容性与 RIFE 缓存（2027-01-01）

- RIFE AI：跨任务及兼容素材／分辨率复用 TensorRT Engine 持久缓存，保留实际兼容键和逐任务验证。支持能力允许时通过 Special FFmpeg 扩展 MPEG-2／VP9 路线，保留 VFR 与预览负 PTS 预滚，只清理任务独占的临时工作目录。
- 共用插帧：保留 MP4／MOV／M4V signed edit-list preroll 及关键帧身份；已登记任务临时文件／目录有界重试清理，不删除持久缓存、用户媒体或其他任务文件。OpenSVPFlow 与 MVUtensils 不为独有临时预览源写入持久 BestSource 索引。
- NVEncC AI：保留标称整数 2–8 倍率规划和实际不规则时间戳。OpenSVPFlow 使用真实源 PTS 和原生合成相位支持真 VFR，保留 CFR 快路径。流式 HDR→SDR Y4M 的 VFR 路线仍未开放，其余硬件及格式门槛保持不变。
- EchoFG／OccFGv3：将明确标记且支持的非 BT.709 P8 SDR 实际转换至 BT.709 TV，不只重标元数据，保留 P8 及硬件要求。
- 音频：跟随容器／智能复制在 MKV 中将 DVD／Blu-ray 封包 LPCM 转为 AAC；全部复制明确拒绝不兼容轨道，不擅自转码。
- 维护者已验收 RIFE 363DE857（Windows CI 52988450001）及兼容性候选 E71096FF（Windows CI 53065045504）。保留已验收的 RIFE 托管 DLL、原生依赖和 MVUtensils 运行库；不改 NVEncC FRUC 专属引擎，不扩张其他设备实机验收范围。

## v5.9.2 — OccFGv3 插帧（2026-12-31）

- 将 OccFGv2 替换为源自 MPCVR-Plus 3.9 的独立 OccFGv3 引擎（固定提交 `22e9ecfc`）。独立 D3D11 合成、可选系统驱动 NVOF 粗运动估计、64 个 Shader，保留切镜保护、SDR/PQ/HLG 传输和精确 CFR/VFR 时间轴；EchoFG 及其它插帧引擎不变。旧预设和旧版 CLI 别名继续兼容。
- 维护者在 RTX 4080 上验收 `A23EBF9F`（Windows CI 52964373650：双 EXE、全部 Shader、WARP SDR/PQ/HLG/VFR 合成、原生传输、旧预设迁移与运行库完整性）。一段 60 秒 1080p SDR 素材实测：60 fps 耗时 19.447 秒；72000/1001 fps 耗时 20.386 秒，VFG Medium 耗时 22.530 秒。NVOF 成功启用，成品时间轴校验通过。
- 画质验收：测试素材优于 v2，高速鱼眼、平移与爆闪表现良好，复杂细小物体遮挡仍逊于 VFG。相同目标帧率开启双向运动估计耗时 21.307 秒，该镜头效果反而变差，因此推荐单向，默认设置不变。不将 HDR、4K、T600 或其它硬件标为实机已验证。正式版附已验收运行库哈希及完整对应源码。

## v5.9.1 — MVUtensils 时间轴与颗粒兼容性（2026-12-31）

- 修复 MVUtensils 因实际解码时间戳与流复制预览边界导致的 CFR 误判。真实 VFR 按目标 CFR 时间轴调度，复用原生运动合成引擎；关闭插帧的恢复路线按标称 CFR 时间轴取帧。无法建立可靠时钟时仍明确报错。
- 修复 SVT-AV1 现成颗粒与内置预设的元数据颗粒包装层未传递私有 VapourSynth APPDATA，以及新建自定义输出目录缺失的问题。
- 插帧选项重新排序：OpenSVPFlow、MVUtensils、OccFGv2、EchoFG、RIFE AI、NVEncC AI、FRUC Vulkan、NVEncC FRUC。原全称、已保存的引擎编号及处理参数不变。
- 维护者验收 EF2F191D；Windows CI 52893752531 通过 46 条真实 CPU 路线及 6 条 NVENC 规划检查，涵盖 VFR、CFR 全片／预览边界及 SVT-AV1 颗粒模式。已验收 MVUtensils 原生 DLL 与对应源码保持不变。

## v5.9.0 — MVUtensils 运动处理（2026-12-31）

- 新增独立 CPU 运动处理引擎 MVUtensils · HDR，位于「插帧」，提供独立六页高级参数及快捷入口。关闭模块内的「启用插帧」即可保持源帧率，独立或组合使用时域 Degrain 降噪、FFT／矢量防抖和 FlowBlur 运动模糊；提供 FlowFPS、1–8 倍整数 FlowInter、运动分析参数及七种 SDR 诊断输出。
- 复用私有 VapourSynth R82／BestSource R21 环境和现有 Y4M 编码消费者；固定独立 MVUtensils 插件及静态 FFTW 依赖，随正式版提供 GPL 对应源码与许可证。支持逐行 CFR 和兼容 SDR、PQ、HLG 路线，包括原生 8/10/12-bit 分析及 P12 显式转换 P10 的编码传输；不规则 VFR 明确拒绝，隔行沿用现有旁路。现有插帧引擎及视频增强保持独立。
- 修复 HDR 高级设置切换输入处理方式时说明文字截断，以及滑条容器重叠导致的布局与重绘异常。
- 维护者验收 B05893B3（Windows CI 52784350066：双界面、原生处理图、真实 x264/x265/SVT-AV1-Tritium CPU 路线、SDR/PQ/HLG 色彩信号、时间轴及音频复制）。RTX 4080／驱动 617.14 实机 HEVC/AV1 2 倍插帧及 H.264 恢复通过；1080p25 SDR 素材（497 帧）输出 994/497 帧，音频包哈希完全一致，插帧、恢复画质及 UI 经用户确认。该素材与参数下编码阶段分别实测 158.42／22.15 fps；组合恢复 CPU 负载较高。不将 HDR NVIDIA 实机及其他未测组合标为已验收。

## v5.8.2 — ProRes 4444 颗粒预览（2026-12-29）

- 修复 ProRes 4444 扫描颗粒（包括 FGG Simulation 与 Color4444）的 GPU 高级预览：短时、规则的 4:4:4 颗粒使用既有快速循环定位，不再按源视频时间戳反复解码颗粒。
- 首次抽帧与时间轴切帧共用同一循环周期；保留原 ProRes 422 路径、时间轴校验及正式编码流程。
- 维护者在 RTX 4080 上验收 284FE25F；Windows 候选 CI 52519634998 通过双 EXE 编译、像素格式准入和 UI 启动检查。

## v5.8.1 — 二进制管道可靠性与 SDR 预览（2026-12-29）

- 加固共用的双进程及三进程二进制管道执行核心：在进程启动前消除重定向标准输入的 UTF-8 BOM，并直接关闭二进制流，保持传输字节完整。
- 同时监控各进程与管道复制操作；上下游失败时停止剩余进程，报告故障环节及退出状态，避免无限等待。现有编码及插帧算法不变。
- SDR 预览缺失或未指定的矩阵统一采用现有 BT.709 默认规则，保留明确标注的 BT.601（PAL/NTSC），不依据 SD 分辨率猜测缺失矩阵。
- 维护者验收 CDA40FA7；Windows 候选 CI 52442657036 通过双界面、字节完整性、解码器／生产者／编码器故障注入、SD 色彩矩阵及原生 Deblock 回归测试。

## v5.8.0 — Grid 与 Neural 去块（2026-12-29）

- 在独立的 SDR 视频增强模块中引入 MPCVR-Plus 3.8 的 Grid Deblock 和 Neural Deblock。默认关闭；标准算法保留原 NVEncC 去块及旧配置。Grid 和 Neural 支持五档强度，默认 3。
- 原生 D3D11 Compute 引擎使用上游内嵌的 60,832 个神经网络权重，保护真实线条，并在增强滤镜之前流式处理解码帧，不生成有损中间文件。GPU 失败明确报错，不静默切换算法。
- 修复 MPEG-2 原始 NUT 数据流、取消处理及暗黑 Compact 界面 TrueHDR 预览信息消失的问题。
- HDR 输入保留原 HDR 转 SDR 单入口；主编码管线及现有插帧引擎不变。隔行输入不能启用 AI 插帧。
- 维护者在 RTX 4080 上验收 55478AFF，包含独立及组合增强滤镜。Windows 候选 CI 52438012092 通过双界面及原生参考测试。T600 视频增强不可用，不宣称其兼容性或端到端性能。另附 GPL 对应源码。

## v5.7.2 — LUT 与 FGG 胶片联动（2026-12-26）

- LUT 工坊支持多关键词、任意顺序的模糊搜索；胶片与颗粒联动保持准确型号、核对别名及明确标记的近似对应，避免跨乳剂误匹配。
- 新增 LUT 推荐颗粒入口，按已扫描的 Grain 根目录显示匹配 MOV；显式选择才启用颗粒，不自动替换当前颗粒或改变强度。
- 同等支持 FGG Classic、Simulation 灰度与彩色 Color4444 板；兼容省略部分附加命名字段的历史 MOV，排除 Alpha 和未完成文件。
- 新增 `[?]` 暗黑胶片目录，直接同步 FGG v2.5.1 的 57 个型号、BW/C 和负片/反转片分类、引擎支持；无推荐时仍可查看。
- 支持识别明确的 Spektrafilm 1-LUT bundle 元数据，推荐功能不改变色彩转换、GPU 路线、编码核心或外部依赖。
- 用户确认 5EB8073F 实机验收通过，授权修正目录说明文字布局后直接发布；Windows CI 51956191299 双入口及型号映射回归通过。

## v5.7.1 — 预览选帧交互与 HDR→SDR 修复（2026-12-26）

- 统一视频预览选帧交互：单击时间轴直接定位，拖动连续定位，滑条获得焦点后按左右方向键逐帧微调。适用于 LUT 工坊、颗粒预览／工坊、视频增强及独立高级 GPU 预览等；VFR 时按已知名义帧率步进，不宣称精确 PTS 逐帧。
- 颗粒工坊的颗粒模型与目标视频时间轴独立响应方向键，GPU 预览期间保持滑条焦点、合并连续选帧请求；原图与颗粒图在新帧完整就绪后同时替换，不再主动清屏，避免切帧及调整颗粒强度时闪黑。
- 修复 HDR→SDR 高级 GPU 预览错误依赖胶片边框的准入条件。不选边框、LUT 或扫描颗粒也可走现有色调映射；首帧与后续选帧使用同一滤镜，保留所选边框组合和色彩能力限制。
- 编码核心、插帧引擎及外部依赖不变。
- 用户确认 42ED27C2 最终实机 UI 验收并授权发布；Windows CI 51909347938 双入口回归通过，独立 GPU 预览单帧步进原生测试 CI 51905632032 通过。

## v5.7.0 — OccFGv2 独立插帧引擎（2026-12-26）

- 新增 OccFGv2 · HDR 独立 D3D11 插帧引擎，位于 EchoFG 前面；保留现有 EchoFG 及已保存预设。移植 MPCVR-Plus 3.6 的遮挡判定与合成算法，沿用 FGS 已有运动分析、切镜保护、HDR/SDR 及精确 CFR/VFR 时序。
- RTX 4080 实机 A/B 中，用户确认《战车》横移片段的观众头手边缘及遮挡表现更佳；非普遍画质或性能保证。支持共享切镜、双向运动与抗颗粒运动分析选项；OccFGv2 自动选择合成分析尺度。
- 独立运行库直接复用已验收的 Windows CI 二进制及着色器，新增约 1.4 MiB 解压体积。对应源码和 GPL/MIT 许可证随发布提供；能力不足时报错，不静默切换引擎。
- 修正 SVT-AV1 边框按钮提示为“SVT-AV1 暂时未开放”；不改变边框功能准入。
- 用户确认 2791FA9F 界面及实机编码通过并授权发布；Windows CI 51878085430 双入口、引擎契约及 UI 回归通过。T600 尚未实机验收。

## v5.6.3 — SVT 检测与配置界面修复（2026-12-23）

- 修复特殊版 FFmpeg 配置页将旧版 SVT-AV1-HDR 误显示为 Tritium；分别显示实际编码器与自动 Film Grain 检测结果。
- SVT / x265 输出文件名不再附带 HIGH10；x264 启用 10-bit 时使用 H10 后缀。
- 调整路径配置窗口的条目与检测信息间距，避免底部说明被遮挡。

## v5.6.2 — 高级编码设置布局与下拉框优化（2026-12-22）

- AV1 NVENC 与 SVT-AV1-Tritium 高级设置分为独立页面，SVT-AV1 紧跟 AV1；沿用 OpenSVPFlow 的控件尺寸与行距，左侧 14 项参数，右侧实际编码参数，无需滚动。两页分别恢复默认值。
- AV1 / SVT-AV1 / HEVC / H264 下拉框展开宽度跟随控件；仅独立 SVT-AV1 高级页的编码器微调为 150%，快捷小窗全部同宽。
- 用户确认 3A4CA737 界面验收并授权发布；Windows CI 51020515808 双入口通过 31 项高级页及 11 项 SVT 快捷小窗原生下拉宽度检查和其它 UI 回归。编码核心、参数、滤镜及外部依赖不变。

## v5.6.1 — 运行监控数据源修复（2026-12-22）

- 统一运行监控数据源：仅最终编码进程更新码率、输出大小与曲线，排除 FFV1 中间渲染、多遍分析、原始视频管道、后续颗粒注入及重新封装，修复部分数字颗粒、FGSIM 和插帧组合的异常码率。
- FFmpeg 统计按同一完整进度块计算；时钟回退和计数重置独立重新采样，无反馈显示“—”，不限制真实高码率。保留 SVT 纯视频包、RIFE Direct、NVEncC 视频增强估算和原有阶段进度。
- 用户确认 B0EB3D8B 实机运行监控修复并授权发布；Windows CI 50983155549 双入口各 17 项监控回归、RIFE/SVT、视频增强及 UI 验证通过。编码参数、滤镜、GPU 路线及外部依赖不变。

## v5.6.0 — 视频增强模块（2026-12-22）

- 原独立 SDR→TrueHDR 扩展为视频增强模块，支持 SDR 保持或转 HDR10、HEVC/AV1 10-bit、MKV/MP4、CQ/VBR 与高级编码选项；主编码链、旧 TrueHDR CLI 和 HDR→SDR 路线不变。
- RTX VSR 默认 Auto：原分辨率采用 Streaming Ultra (23)，放大采用 VSR (4)；可选其他 VSR 模式、Deblock、CAS、无新增颗粒的 libplacebo Deband。AI 2× 可与空间滤镜及 TrueHDR 组合；隔行 SDR 自动 CUDA YADIF Bob 2×，不叠加 AI 插帧。
- 同帧预览支持滑动比较、并排、同步缩放与 1:1、10 秒试压；复用已解码原帧，保留 NVEncC 原生 16-bit 4:4:4 增强预览，修复 Y4M 范围参数和绿色显示问题。
- 运行监控接入最终 NVEncC 编码器的进度、速度、ETA、位置和视频码率估算曲线，排除 AI 插帧 NUT 原始数据统计；修正按钮高度及高级编码布局。
- RTX 4080 / NVEncC 9.44 实机验收：AI 2× + VSR4 + TrueHDR + HEVC、AV1 4K60 路线输出验证通过；720p SDR VFR → AV1 4K60 实测 103.72 fps（仅该素材及设置）。用户确认 D6EB6D3B 并授权发布；Windows CI 50960828036 双入口、预览参数、组合及监控回归通过。

## v5.5.7 — SVT-AV1-Tritium 与 RIFE 运行监控（2026-12-20）

- CPU AV1 迁移至 SVT-AV1-Tritium（特殊版 FFmpeg Master，Tritium df7cd89）；兼容旧 SVT-AV1-HDR 的受支持参数，保留原有 HDR 与 Film Grain 工作流、FGS 默认值，Stable FFmpeg 仍为官方构建。
- 新增 FGS Grain Hunter 调校方案、编码器微调以及 Daala、自动 Film Grain 分析、FGS Seed/Multiplier、场景检测、Min Keyint、Auto Tiling、Low Memory 等高级选项；HandBrake 调校联动 VQ，修正参数预览暗色边框及布局。不开放未编入的 GPL mc-denoise。
- 修复 SVT CRF 小数被 FFmpeg 整数选项截断的问题，支持 0.25 步进并核验实际生效值；SVT 实时码率以纯视频包计量。
- RIFE 独立显示预热与实际视频处理耗时；Direct 实时码率读取视频专用 TS/IVF 临时流的已完成编码时钟及字节数（含视频流轻量封装开销、不含音轨），最终音频封装不覆盖统计；Filtered 保留原统计路径。RIFE Worker、EchoFG 及其他已验收 GPU 路线不变。
- 用户确认 0BAAEBD0 验收版本并授权正式发布；Windows CI 50590839365 双入口编译、SVT 参数、CRF、监控计时与码率、UI 启动回归全部通过。

## v5.5.6 — LUT 图库原图对比与增量预览（2026-12-20）

- LUT 图库每页第一格固定显示未经 LUT 处理的参考原图，其余最多 23 个 LUT；全部 LUT、最近使用、我的最爱一致。原图支持查看大图，不参与收藏、最近使用或 LUT 数量统计。
- 更新预览图时依据源 LUT、当前参考图与预览 JPG 的修改时间补建缺失或刷新过期预览，保留未变化的有效缩略图；同名替换且更新时间较新的 LUT 无需清空图库缓存。
- 用户验收 F8DC386A 并确认发布；Windows CI 50578548509 双入口编译、图库分页与兼容性、增量预览更新及启动检查全部通过。编码核心、外部依赖不变。

## v5.5.5 — 字幕烧录与 GPU 边框（2026-12-19）

- SDR BT.709 TV 逐行素材：HEVC / H.264 NVENC 扩展 Classic Overlay 与 Expand Canvas 的字幕烧录 GPU 边框路径，兼容受支持的 Grain Plate 或关闭颗粒、Resize/Crop、色彩纠正及 CPU LUT 组合。
- 在边框前完成裁剪与 libass 字幕烧录，颗粒路线只在该边界下载并重新上传画面；复用 S4 Vulkan/libplacebo → CUDA 合成，HEVC 保持 P010，H.264 在 GPU 转 NV12。日志标明 CPU 字幕与 GPU 边框；原有 HDR、插帧及已验收组合保持保护条件。
- 用户通过 84934154 实机测试并确认发布；Windows CI 50504289937 双入口编译、原有 S4 边框回归及新字幕图顺序检查通过。依赖不变。

## v5.5.4 — 主界面双标签页（2026-12-19）

- Classic / Compact 主界面分为编码设置、运行监控两个标签页；共享输入文件列表、视频信息和编码操作，降低主窗口高度，扩大边框预览。
- 运行监控动态列出当前 GPU 的全部 Windows 物理引擎，保留 CPU、GPU、内存、显存及实时码率统计；任务日志横跨两列，支持滚轮及键盘浏览。
- 首项任务实际进入运行状态才自动切换，预检拒绝或取消不切换；编码期间可自由切换。修复日志绘制空引用、残留列线及 Compact 隐藏滚动条后的滚轮响应，保留暗色与原生快速绘制。
- 用户确认最终 D510B9 测试，Classic / Compact Windows CI 50346789157 全绿；编码核心及外部依赖不变。

## v5.5.3 — GPU Zero-Copy II（2026-12-18）

- GPU Zero-Copy II：普通同位深 NVDEC → NVENC 硬解硬编直通；兼容 HDR→SDR 图使用 Vulkan/CUDA 互操作，并融合等位深 Vulkan 滤镜之间的主机往返。GPU 路径按实际源、滤镜和硬编能力探测，保留原信号、编码设置及已验收独立路线。
- 切换 Special FFmpeg 时保留原 MKV 1 ms 时基；未证明像素等价的 8-bit 位深转换及不满足准入的图保留原硬件编码路线，不自动转软编。
- RTX 4080 实机 A/B：第一轮 9/9、第二轮 6/6 编码成功；第二轮 5 组启用优化、1 组保持原路线，帧数、PTS、色彩及音轨信息一致，每组前 12 帧编码前像素哈希一致。4K HDR→SDR＋Resize、AV1、HEVC 的第二轮编码阶段吞吐分别约 +142%、+25%、+16%；短样本准入开销及 HLG 波动不计入收益承诺。
- Classic/Compact Windows CI 50289104889 全绿；沿用已验收的 RIFE/EchoFG 与现有依赖，不增加用户配置项。

## v5.5.2 — 媒体兼容性（2026-12-17）

- 支持受验证的普通 SDR 单输入 MP4 编码图中原样复制单个 PNG/MJPEG 内嵌封面：X264、H.264/HEVC NVENC 非隔行直接图及 AV1 NVENC 已支持的直接封装图。主视频编码参数、音轨、章节及原有时间轴策略不变。
- 直接 FFmpeg 阶段识别指定 H.264/HEVC NAL 损伤诊断；成功退出仍明确显示完成警告、保留成品，非零退出及原有失败清理/保留策略不变。不进行 NAL 码流修复。
- RTX 4080 封面 A/B 44 次编码通过，16/16 封面包哈希原样保留，22/22 主视频压缩包哈希及时间戳一致；六个 NAL 实机警告用例通过。Classic/Compact Windows CI 50035178331 全绿。
- PTS/DTS 单调保护、NVDEC 缓冲、AV1 IVF 时钟、其他特殊数据轨及无损 remux 暂不修改，详见专项 TODO。

## v5.5.1 — AV1 NVENC 高级编码参数（2026-12-16）

- AV1 NVENC 开放 B-frames、B-reference、Lookahead、Spatial AQ 与 Temporal AQ；默认编码行为保持不变。快捷与完整高级设置共用现有主题控件；UHQ 保留自动帧结构、Lookahead 和 TAQ，FAST / STD 的手动设置独立保存。FFmpeg / RIFE 共用编码参数。

## v5.5.0 — RIFE / EchoFG VFR 插帧（2026-12-14）

- RIFE AI · HDR 与 EchoFG · HDR 正式支持基于实际显示 PTS 的 VFR 插帧，按目标有理数帧率输出 CFR。RIFE 对完整压缩包时钟证明为 CFR 的素材沿用原快速路线；非 CFR 按真实显示间隔计算，不按平均帧率重排时间轴。
- 保留原视频、音轨相对时间轴及实际末帧时长；增加最终帧数和压缩视频 CFR 格点校验。RIFE Direct 保留 GPU 驻留，修复 AVC/HEVC 解码图片身份绑定；EchoFG HDR→SDR 复用定时色调映射管道，不生成中间 HDR 工作文件。
- 编码预览、队列取消与重试、Classic/Compact 共用核心；按实际设备能力准入 AV1，不自动转软编。插帧引擎及运行库复用已实机验收的固定哈希。
- RTX 4080 16/16、T600 8/8（含 HDR 定向复测），双 UI 通过。原始 Fractal 60 FPS VFR 录屏两引擎均输出 4161 帧 / 69.35 s；本轮不评价速度，不宣称所有格式、模型及长片组合已经验证。
- 旧版 RIFE 运行环境需通过高级设置的校验/修复更新 Worker；上游模型与 TensorRT 版本保持不变。Stable FFmpeg 仍为官方构建，特殊图使用既有 Master/Nightly。

## v5.4.0 — RIFE 多模型与 T600 兼容（2026-12-14）

- RIFE AI · HDR 支持 9 个 FP16 模型（默认 4.6），自动识别 SM75/SM89 并按需安装锁定的 TensorRT 10.14.1.48。T600 代表性 H.264/HEVC SDR、HDR、4K Lite 及 LUT Filtered 路线已完成实机测试；AV1 硬解/硬编仍按设备能力拒绝，不静默降级。
- 修复 RIFE / EchoFG 标称帧率与平均帧率不一致时的有理数时钟选择及倍率解析；保留原有 PTS 和硬件准入保护。任意 VFR 支持作为独立待办。
- 修复 RIFE Filtered GPU Bridge 进程映像路径别名导致的误拒绝；改为 Windows 文件身份校验，不放宽安全检查。
- 恢复从启动到退出的完整会话日志，独立任务日志继续保留；修复 Compact 日志列表在热身/刷新期间拖动窗口露出白色滚动条的故障。
- Classic / Compact Windows CI 与代表性实机验收通过；未宣称全部模型组合或长片稳定性已验证。

## v5.3.5 — RIFE 运行环境安装与 AV1 截取修复（2026-12-13）

- RIFE AI 高级设置新增在线下载安装、离线安装、完整性校验及修复；缺失运行环境时可直接选择「现在安装」打开该界面。沿用已验收的 SM89 Worker 与锁定版本，仅下载必要的 TensorRT 文件，不捆绑运行库。
- 修复部分 AV1 素材无损截取时封装器移除 Temporal Delimiter 等非画面 OBU 导致关键帧匹配失败的问题；保留关键帧 PTS、编码数据完整性及 DTS 时间轴保护。
- Classic / Compact 双入口编译、Windows CI 与用户实机安装、弹窗及截取验收通过。T600/SM75 及 DirectML 仍未启用。

## v5.3.4 — 颗粒工坊拖放（2026-12-13）

- 颗粒工坊：分析素材和独立预览素材支持从资源管理器拖放单个视频文件，保留原有浏览入口、未保存颗粒表保护及忙碌状态限制。
- Classic / Compact 共用交互逻辑；Windows 双入口编译与工坊 UI 回归通过，用户实机拖放验收通过。颗粒提取、GPU 预览、编码核心及依赖不变。

## v5.3.3 — RIFE 与颗粒表交互修复（2026-12-13）

- RIFE：修复高级设置快捷入口异常，调整插帧菜单顺序，保留原预设存储编号；显示 Warm Up、Direct FPS、Speed 和 ETA。
- 修复 RIFE 后台准备期间暗色文件列表和日志区域白屏，保持原生绘制启用，同时锁定队列编辑。
- 特殊 FFmpeg 配置刷新使用与生产准入一致的 rife_gpu、fgs_hdr_static 滤镜帮助检测，并保留 SVT-AV1-HDR 与 Host Copy 检测；overlay_vulkan 时间戳修复不以滤镜存在性代替实测。
- Grain Table：Workshop 优先，其余按名称排序；提示 Full／Loop／Model 的实际覆盖时长和风险，限制高级预览随机选点及结束范围。
- 修复 RIFE 零秒预览遇到首视频关键帧 PTS 晚于容器起点的情况，保留 DTS/PTS、无损裁剪及压缩包哈希保护。
- V9H2 与之前 N6T3 用户验收通过；RIFE Worker 保持不变。

## v5.3.2 — 阶段审核稳定性修复（2026-12-13）

- 修复 AV1／CPU 输出暂存、无覆盖提交及失败／取消时的成品保护。
- 分离片段预览和全片状态，仅在实际消费颗粒工坊临时表并成功提交后释放绑定。
- 修复 H.264 NVENC 自动 VBR 档位、插帧倍率筛选和同卷磁盘空间峰值估算。
- Classic／Compact：修复队列历史、末项耗时、CPU 警示及重置提示；RIFE 耗时准备移至后台并复用同队列的依赖校验。
- 修复边框和 EchoFG 手动打包工作流缺失锁定依赖的情况。不改变 RIFE Worker 或已验收硬件范围。
- A7K9 测试版获用户验收；正式包由 Windows runner 重建。

## v5.3.1 — TrueHDR 静态元数据完善（2026-12-12）

- SDR → TrueHDR：HEVC／AV1 输出补充 MaxCLL 1000、MaxFALL 300 默认静态元数据（非实测值），不改变色彩转换、峰值设置或 HDR 保留路线。

- HEVC 实机 MediaInfo 验证通过；HEVC／AV1 参数契约、旧 FRUC／NVEncC AI／Bilateral 回归及 Windows 专项 CI 通过。RIFE Worker 不变。

## v5.3.0 — RIFE GPU 插帧（2026-12-12）

- 新增 RIFE 4.6 TensorRT GPU 插帧，Direct / Filtered 路线接入 HEVC、H.264、AV1 NVENC 编码参数、预览及队列。
- 支持已验收的 SDR、PQ/HLG 保留、HDR→SDR 和兼容滤镜组合；AV1 颗粒工坊采用参考槽感知元数据写入，强度一次应用，无额外像素编码。
- 修复 Classic / Compact 的 RIFE HDR AUTO 显示与实际路线不一致的问题。
- RTX 4080 / SM89 实机 28 PASS / 1 N/A / 0 FAIL，双界面 HDR AUTO 通过。T600/SM75 及其他 GPU 架构延后。
- 可选 _RifeSetup 复用已验收 Worker，不捆绑原始上游 portable、TensorRT 或特殊 FFmpeg；Stable FFmpeg 保持官方构建。

## v5.2.22 — 弹窗主题一致性修复（2026-12-11）

- 修复 Classic / Compact 公共确认框、提示框、警告框及错误框的配色，使其跟随当前 FGS 主题，包括嵌套窗口和标题栏。
- 保留暗色首次绘制及防白闪机制，修复设置窗口和标签页的浅色恢复。
- Windows 双入口 UI 回归及用户实机验收通过。

## v5.2.21 — Compact 日志滚动条修复（2026-12-11）

- 修复 Compact 主界面任务日志在拖动、放大或缩小窗口时重新出现白色滚动条的问题，保留原有日志滚动及自动定位。
- Windows 双入口 UI 回归、连续 12 次移动及缩放测试和用户实机验收通过。

## v5.2.20 — 恢复原有 OpenSVPFlow 运行机制（2026-12-10）

- 撤回 v5.2.18 引入的 OpenSVPFlow 完整便携化，恢复 v5.2.17 的 Python/VapourSynth 虚拟环境初始化、维护及运行机制，以及原有 Windows 发行构建流程。
- 保留 v5.2.19 已验收的 LUT 工坊和边框工坊布局。既有发行版及对应第三方源码附件保持不变。

## v5.2.19 — LUT 与边框工坊布局优化（2026-12-10）

- LUT 工坊色彩纠正页改用四等宽列，统一按钮高度与对齐；导出 LUT、重置、导入 .cube、全部重置及原图对比入口重新排列，保留其他页面原有操作。
- 边框工坊统一模式、时间跳转及素材管理控件尺寸，增大字体，修复外扩式画面构图 X/Y 输入框禁用态白底。
- Classic / Compact 共用修改；Windows 双 UI 专项 CI 与用户实机验收通过。编码、调色、边框及 OpenSVPFlow 处理逻辑不变。
- Stable 继续采用独立第三方对应源码附件，不在运行包内重复存放大体积 OpenSVPFlow 源码。

## v5.2.18 — OpenSVPFlow 完整便携化（2026-12-10）

- OpenSVPFlow · HDR 运行环境完整便携化：内置独立 Python、VapourSynth R82、BestSource R21 与应用本地 CRT，无需初始化、安装 Python 或联网重建环境。
- 更新与回滚只维护便携插件；重建、迁移、更新后的离线校验路径同步调整。
- Classic / Compact 共用运行环境。T600 SDR/PQ/HLG、CPU10/GPU16、特殊字符目录迁移验收通过；固定源码重建、对应源码与许可证归档、完整离线封包 Windows CI 通过。

## v5.2.17 — 窗口联动与颗粒提取保护（2026-12-10）

- 修复颗粒工坊、LUT 图库、色彩纠正等模态子窗口最小化与主窗口不同步的问题；恢复时保留原窗口状态和模态关系。
- 颗粒工坊新增未保存提取结果保护：关闭工坊、重新提取、更换分析素材、导入其他表或应用到当前任务前，提示保存完整原表、不保存或取消（默认）。保存失败或取消不丢失原表；仅导出衍生表不视为保存完整原表。
- 整理预置 Grain Table，更新首页截图，保留用户提交的资源目录及文件命名。
- Classic / Compact 共享修复。两项功能通过 Windows 双 UI 专项 CI 和用户实机验收；颗粒分析器及编码算法不变。

## v5.2.16 — 颗粒工坊提取进度与临时目录（2026-12-09）

- 颗粒工坊新增实时提取进度：百分比、实际管道吞吐 fps、已耗时、预计剩余和预计完成时刻。进度显示位于右侧颗粒表信息下方，仅提取时显示；场景检测分阶段估算，未知时长和收尾阶段不伪造 ETA。
- 提取工作目录遵从 FGS 临时目录配置（分析素材所在目录、系统临时目录或自定义目录），独立随机子目录及自动清理策略保留。
- 修正保存模式说明文字空间不足导致的遮挡。
- Classic / Compact 共用改动。Windows 双 UI 编译、布局与进度/目录契约验证通过；用户已确认 4K 素材实时提取界面。颗粒分析器、提取算法及编码核心不变。

## v5.2.15 — EchoFG 抗颗粒与双向运动估计（2026-12-09）

- EchoFG · HDR 新增两个独立高级选项：抗颗粒运动分析（Fixed5）及完整双向运动估计。默认均关闭，保持原版单向算法及旧配置行为。
- 抗颗粒处理仅作用于运动分析亮度，不模糊原始合成画面；双向模式独立计算反向运动场，可改善部分遮挡和细节，但增加计算开销。按素材选择，不承诺普遍画质提升。
- Classic / Compact 共享配置、预设、任务核心和统一原生运行库；无新增外部依赖。
- RTX 4080 验收：12 组 SDR/PQ/HLG 四组合与科研版共 732 帧逐像素一致；7 组实际 H.264、HEVC、AV1 NVENC 编码通过，音频包、时间轴及色彩标签校验通过。T600 已完成科研版兼容性测试。
- EchoFG 重颗粒运动估计专项结项，未采用的实验路线归档；保留可复用回归测试。

## v5.2.14 — 颗粒工坊冷启动绘制修复（2026-12-08）

- 修复颗粒工坊冷启动时的白闪，特别是 4K 输入场景。
- 修复窗口边框先显示、客户区短暂透出主界面的闪烁；首次绘制完成后整体显示。
- Classic / Compact 共用修复，双界面 Windows CI 和用户视觉验收通过。颗粒算法、GPU 预览与编码流程保持不变。

## v5.2.13 — AV1 快速检测与颗粒工坊临时表（2026-12-08）

- 优化 AV1 颗粒信息检测。拖入视频后，后台限时抽查片头视频包。抽查结果未定时仍可使用 AV1 不重编码处理。
- 颗粒工坊「应用」生成当前任务专用的临时 TBL。排队、失败和取消时保留供重试，任务成功或移出队列后清理。启动时回收异常退出的残留。「保存颗粒…」用于永久入库，导入的原表保持只读。
- Stable 和源码均提供 MSYS2 UCRT64 分析器编译脚本，可使用随包固定源码或自行修改的源码。

## v5.2.12 — 颗粒工坊（2026-12-08）

- 新增颗粒工坊（Grain Workshop）：从视频提取或导入标准 TBL，支持场景检测、独立分析与预览时间、完整表保存、动态循环和单一模型风格移植；强度一次性写入普通可复用颗粒表，可保存到 Workshop 图库或应用于当前 AV1 任务。
- GPU 实时原图／颗粒预览提供并排、仅颗粒、仅原图及滑动对比，默认滑动对比；支持 1:1 平移、随机时间、自动刷新、窗口位置和尺寸记忆。隔行素材先用 BWDIF 单帧率反交错，保留分析时间轴；主编码反交错策略不变。
- Classic / Compact 共用工坊及编码核心，Grain Table 下拉列表悬停显示完整路径。Stable 自带固定 SvtFgEssential、SvtScdEssential 分析器及对应源码、完整许可和 SHA256 清单，不依赖测试工具目录。
- 通过真实 CFR/VFR、TFF/BFF、大表、双界面及 AV1 编码回归；用户确认 1080p AV1 NVENC 动态颗粒移植和 MKV 封装成功。普通 SVT Random Access 动态表不承诺逐帧精确还原，参考帧感知写入器保留研究，不作为正式依赖。

## v5.2.11 — MKV 封装与长文件名修复（2026-12-06）

- 修复带多条音轨和稀疏软字幕的 MKV 封装时间戳回跳。FFmpeg 独立读取要复制的字幕，按原时间轴封装，保留源音轨及字幕。AV1 恢复原有 B 帧设置。
- 各编码路线、TrueHDR、HDR→SDR 和编码预览共用长文件名保护。生成的文件名超限时自动缩短并附区分后缀。SVT Grain Table 成品按最终输出目录命名，优先保留 CRF、LUT、调色及颗粒标签。
- 预设管理器支持双击应用预设。Stable ZIP 同时提供 Classic 和 Compact。

## v5.2.10 — Compact Grain Table 界面修复（2026-12-06）

- Compact 的现成 Grain Table 行对齐标题、下拉框、刷新按钮及分辨率筛选框。
- 展开列表按行宽收窄，滚动条跟随暗色主题。刷新按钮为与下拉框等高、上下边缘对齐的正方形。
- Stable ZIP 同时提供 Classic 和 Compact。

## v5.2.09 — 双界面主题与布局修复（2026-12-06）

- 修复 Classic 和 Compact 在亮色主题下的编码状态区黑底，码率图同步调整配色。
- 两版 FFmpeg 详情窗口按文本长度自动换行和增高，完整显示路径及版本。
- Classic 顶部改用单行技术说明，编码状态区顶部对齐，反馈 Q 放在编码设置前，全队列耗时移到末行。

## v5.2.08 — Compact 任务区布局（2026-12-05）

- Compact 任务日志加宽，编码状态和区间码率图重新对齐，反馈 Q 移到状态首行。
- 全队列耗时和完成状态在编码状态区末行单行显示。

## v5.2.07 — Classic / Compact 双界面统一发行（2026-12-05）

- 同一 Stable ZIP 提供 Classic 和 Compact 两个入口，共用编码核心、GPU 预览组件、配置和资源。
- 两个界面独立记忆主窗口位置、尺寸和最大化状态；保留单实例保护。
- Compact 增加实际视频合成边框缩略图、紧凑布局及恢复优化；两个界面均复制完整日志。
- 修复带偏移时间戳的 TS 预览编码起点。
- 修复 Compact 任务日志边缘滚动条白闪，以及缩放窗口时码率曲线的边框残影。

## v5.2.06 — 成品保护与阶段收尾（2026-12-05）

**本轮开发与验收正式完结。** v5.2.06 收录阶段性代码审查后的三项修复，用户已确认测试版通过。

- HEVC／H.264 NVENC 使用任务专用暂存文件。检测到同名成品时保留已有文件，失败或取消只清理本任务的暂存输出。
- TrueHDR 提交成功后收到取消，已完成的成品会保留。队列中尚未开始的任务会停止。
- 正式发布统一运行包内 UI 启动检查和 AV1 Grain Plate 生产契约检查。
- 精简项目开发约定，自动验收与测试包细则收录在测试说明。

## v5.2.05 — AV1 Grain Plate 高级预览与 EOF（2026-12-05）

- 高级 GPU 单帧预览支持 AV1 Grain Plate 的裁剪／缩放、PQ／HLG 保留或转 SDR、PC Range HDR 边框及实时 LUT／Grade。未知时长素材可显示首帧并应用参数。
- 普通逐行 SDR Matroska → MKV 保持源帧率时，未知时长的 AV1 Grain Plate 由主画面 EOF 限定颗粒循环。沿用源 A/V 对齐和 IVF → MKV 封装。
- RTX 4080 上，J7V4 四组画面与应用通过，三个有时长用例跳帧通过。M4T8 + L7P2 的两组生产编码自然结束并保留 48 帧，逐帧 PTS 完全一致，带音轨样片保留全部 106 个音频包。生产取消在第 7 帧触发，清理通过。

## v5.2.04 — AV1 Grain Plate 混合编码路线解限（2026-12-05）

- 解除 AV1 NVENC Grain Plate 正式编码与预览编码的历史混合功能限制：Cinematic Frame、Resize/Crop、CPU/GPU LUT、Bilateral、色彩纠正、Grade、字幕、Classic Overlay、Expand Canvas，以及符合各自真实能力的 OpenSVPFlow HDR、EchoFG HDR、FRUC Vulkan、NVEncC AI / FRUC 和三种反交错。
- 扩展 PQ/HLG Preserve、PC Range Plate 边框、HDR→SDR Plate；保持有效色彩域、处理后的 Plate 几何、画面与纹理独立时钟、P010 Vulkan→CUDA/AV1 Main10、IVF/remux 和音轨策略。实际硬件、纹理、格式、尺寸和 EOF 安全限制保留，不静默转软编。
- GUI 提示及正式准备共享准入检查；修复预览编码先裁剪后被笼统组合 gate 拒绝的问题，以及相对路径 LUT 的颗粒强度预览工作目录。
- RTX 4080 集中验收 25/25 PASS（含两例真实预览编码及配对像素验证）。Q4M8/M7K2/N4T7 保留有效成品、按实际 PTS/音频及有限 EOF 复核；最后 PQ Crop + GPU LUT 在三个同 PTS 帧上通过像素 A/B、AV1 无 metadata grain 和人工画质验收。Windows 候选 CI 47396517609、47400701131 PASS。
- 本轮未结项：新增混合路线的高级 GPU 单帧预览兼容性及未知时长素材的 EOF 安全准入，保留 TODO。
- AGENTS.md 强制所有 Git 文本（含直接 GitHub API 写入）使用 LF，Windows 工作区 CRLF 由 .gitattributes 转换；保留脚本 BOM 规范。正式合并规范化本轮提交的文本并清理临时测试启动器与专用 CI。

## v5.2.03 — EchoFG 界面、日志与 UCRT64 本地构建（2026-12-05）

- 插帧菜单将 EchoFG · HDR 移至 OpenSVPFlow · HDR 下方，保留原有预设编号及兼容映射。
- 修正 EchoFG HDR 路线、任务状态及时间轴日志中的 OpenSVPFlow 残留显示；补充切镜保护阈值和帧合成分析缩放的悬停说明。
- 新增 `experiments/EchoFG/build_ucrt64.sh`：使用 MSYS2 UCRT64 GCC 独立编译 `_EchoFG`，不需要 Visual Studio/ATL；保留正式 Windows MSVC 打包方式。两个原生 EXE、25 个 Shader、许可证和 SHA256 清单自动验证。
- Git Bash 脚本强制 LF 检出，避免 Windows CRLF 造成 `set -o pipefail` 失败；本地生成的 EchoFG 运行库及临时构建目录不进入 Git。
- 用户确认 X8R3 菜单、日志及 GPU 编码验收通过，本机 UCRT64 编译及自检通过。Windows CI 47379715586 和 47383272065 的 MSVC、GCC、生产契约与打包演练均通过；MSVC/GCC 的 25 个 Shader SHA256 一致。
- AV1 Grain Plate 与额外几何、插帧、调色、字幕等组合的现有准入限制不变；本轮发现的限制集中列入路线解放后续任务。

## v5.2.02 — EchoFG · HDR 独立插帧引擎（2026-12-04）

- 独立 EchoFG HDR 插帧引擎，复用正式 Y4M 编码链，独立高级/快捷设置与预设；输出 `_EchoFG<fps>`，不依赖 OpenSVPFlow。
- 修正插帧旁路及格式提示中的引擎名称，明确高级预览仅渲染源帧，实际生成帧通过预览编码观察。
- Windows CI 与正式打包复用 EchoFG 原生构建脚本，验证两个 EXE、25 个 Shader、MIT 许可证及 SHA256 清单。
- E9 的两条 HLG 路线及 E10 的 4K SDR/H.264、PC/P12 PQ/HEVC、GUI PQ/AV1 实际预览编码通过实机及人工画质验收。修正 E10 测试器对 AV1 HDR 封装第二个生产者的误判；独立 PQ/AV1 批处理用例本身未执行，不重复要求实机。
- E10b 修复 SDR Y4M 消费端 BT.709 色彩信号传递；实机 4K H.264 NVENC、CUDA/NV12、192→383 帧、BT.709 三项及 TV Range、PTS/音频包校验全部 PASS。新旧解码像素 SHA256 完全一致，保留 E10 人工画质验收。验收源码 `8dcbf2a5d4028affe0df7506f105323825509e25`，Windows CI `47367641209`（验证及正式打包演练均 PASS），原生运行库沿用 E10 `feba243949023fadac68441dc886c0aef944348b`；实机结果 `Results_EchoFG_E10b_6f7906c7.zip`。

## v5.2.01 — 状态栏与日常操作调整（2026-12-04）

- 状态栏的 FFmpeg 与 NVEncC 详情改用紧凑窗口，单击查看、双击定向刷新。FFmpeg 显示实际生效的稳定版和特殊版路径及版本，并列出显卡和驱动。NVEncC 分别显示 FRUC、AI 和 TrueHDR 能力。
- 启动时检查 NVEncC TrueHDR 能力。不可用时，SDR → TrueHDR 入口置灰，悬停可查看原因。
- 切换编码格式时优先选用该格式可用的硬件编码器，避免沿用上一格式的 CPU 选择。
- 打开 LUT 图库时显示可取消的后台扫描窗口，图库内容就绪后再打开。

## v5.2.0 — Route Liberation 结项（2026-12-04）

- 完成 Route Liberation 结项。验收记录和未开放组合见 [路线文档](https://github.com/rampageX/FilmGrain/blob/v5.2.0/docs/todo/FGS_Route_Liberation_TODO.md)。
- AV1 NVENC Grain Plate 启用 Overlay 时，纹理缺失或尺寸错误会在颗粒强度下方提前提示。预判与正式编码共用纹理检查。
- 文档已同步 Stable 的命令行入口。普通文件参数导入 GUI，TrueHDR 仍可独立从命令行运行。

## v5.1.26 — AV1 NVENC Grain Plate（2026-12-04）

- AV1 NVENC 新增真实扫描 Grain Plate，直接烘焙像素，不写入新的 Film Grain metadata。扫描 MOV、循环、缩放与 1–100% 强度复用既有 Plate 机制；原有五种 AV1 颗粒模式及已保存选择保持兼容。
- 已验收 SDR 独立 Plate、SDR GPU Normalized LUT + Plate、HLG Preserve Plate、PQ Preserve GPU LUT + Plate、SDR Classic Overlay + Plate、PQ Preserve GPU LUT + Plate + Expand Canvas。P010 Vulkan 合成后直通 CUDA/AV1 Main10，无合成后的整帧 CPU 回读；保留 IVF/remux、源画面时钟和原音轨策略。
- HDR Preserve 保留实际 PQ/HLG BT.2020 信号；PQ 继续使用源证据驱动的 HDR10 OBU 元数据处理，不虚构缺失的 MDCV/CLLI。动态边框复用合成前源画面时钟。
- GUI 与 CLI 共用 Plate 生产核心；高级 GPU 预览支持已验收的 SDR LUT + Plate 与 PQ LUT + Plate + Expand 交互，沿用静帧渲染、Seek 及强度应用机制。
- 六条编码路线实机及画面验收通过；F6V2 UI 由用户确认正常，测试器会话日志文件共享异常独立保留，原始日志证明 Seek 和 Apply 成功。PC 边框、插帧及 HDR→SDR Plate 组合暂未开放。

详细证据见 [Route Liberation TODO](https://github.com/rampageX/FilmGrain/blob/24559a94b86cd0a2cd6cb7a824ef2806dec48565/docs/todo/FGS_Route_Liberation_TODO.md)。

## v5.1.25 — AV1 GPU 路线与 HDR LUT 预览（2026-12-04）

- AV1 NVENC 的 SDR Digital Grain 支持 GPU Classic Overlay，颗粒与边框在 Vulkan 内完成后直通 CUDA/NVENC；复用源画面 PTS 驱动边框纹理。
- HDR Preserve GPU Normalized LUT 扩展至 TV PQ/HLG 的 Resize/Crop、Classic Overlay、Expand Canvas 已验收组合，以及 PC PQ/HLG 独立 LUT。保留 BT.2020、原 HDR 传输特性及范围，PQ 源 MDCV/CLLI 继续写入并验证。LUT 后不回读整帧。
- SDR BT.709 TV 的 GPU LUT + Digital Grain 优化：Vulkan P010 → Nearest NV12 量化 → 颗粒 Shader → CUDA → AV1 Main10，消除 LUT 与颗粒之间的整帧 CPU 回读，保持既有 8-bit 颗粒输入语义。
- HDR Preserve LUT 四档对照使用正式 Normalized LUT 后转 SDR 显示；独立 HDR LUT 高级 GPU 单帧交互预览将 canonical CUBE 绑定至源帧 Normalized LUT，保留 D3D11 显示、强度调整与 Seek。
- Q7M4、K8V3、P4N8 编码及 V5N8 四档对照实机通过；T9H4 高级预览由用户确认主体功能通过，测试器判定异常单独记录。AV1 NVENC Grain Plate 仍为独立待开发功能。

详细证据见 [Route Liberation TODO](https://github.com/rampageX/FilmGrain/blob/24559a94b86cd0a2cd6cb7a824ef2806dec48565/docs/todo/FGS_Route_Liberation_TODO.md)。

## v5.1.24 — AV1 HDR 保留 GPU LUT 与图库兼容性（2026-12-03）

- LUT 图库及预览重建共用 GPU Normalized CUBE 校验。不兼容项在重建日志中计为不支持，旧索引和缩略图无法将其带回图库。原始 CUBE 可继续手工选择。
- AV1 NVENC 的 SDR Digital Grain 可与 GPU Expand Canvas 合用。颗粒处理和外扩合成在 Vulkan 内完成，再经 CUDA 交给 AV1 Main10。
- AV1 NVENC 新增单独的 PQ HDR10／HLG Preserve GPU Normalized LUT 路线，适用于已准入的 TV 范围 HEVC Main10 片源。保留 BT.2020 与原 HDR 传输标签，PQ 输出继续写入并验证源片已有的 MDCV 和 CLLI。
- 四档 GPU Normalized LUT 对照、75% 回填、SDR Color Grade 与 75% 基础 LUT 合成均完成实机验收。PQ／HLG 与 CPU LUT 对照时，95% 采样点偏差不超过 1 个 10-bit 码值，最大 3 码。

详细证据见 [Route Liberation TODO](https://github.com/rampageX/FilmGrain/blob/24559a94b86cd0a2cd6cb7a824ef2806dec48565/docs/todo/FGS_Route_Liberation_TODO.md)。

## v5.1.23 — AV1 GPU Normalized LUT 混合路线（2026-12-03）

- AV1 NVENC 支持 GPU Normalized LUT 与 Resize/Crop、Classic Overlay、Expand Canvas 及 AV1 Film Grain metadata 的已验收组合。符合实际 Vulkan/P010→CUDA 能力及处理图约束时，LUT 后不下载整帧至 CPU；metadata grain 仍在 AV1 编码后注入，保留原片封装音轨策略。
- AV1 PQ/HLG→SDR 支持 GPU Normalized LUT；HDR→SDR＋NVEncC AI 支持 LUT 与 Classic Overlay 的已验收混合路线。保留 HDR→SDR 工作文件与 8-bit AI NUT 边界，最终输出 BT.709 TV AV1 Main10。
- 主界面 AV1 GPU LUT 直通提示与生产准入共享边框校验；高级 GPU 预览开放相应 SDR 外扩、HDR→SDR LUT 和 AI Overlay 组合，仍使用既有静帧及 Seek 渲染器。
- R28 RTX 4080 编码及画面 10/10 PASS，代表性高级预览及用户画面确认 3/3 PASS。帧数、PTS、色彩、几何、音轨及 AV1 grain headers 通过；MP4 Opus 采用既有 SMART 转 AAC 策略。LUT 图库兼容性过滤、四档 LUT 单独视觉验收及其他未开放 AV1 组合留待后续。

详细证据见 [Route Liberation TODO](https://github.com/rampageX/FilmGrain/blob/24559a94b86cd0a2cd6cb7a824ef2806dec48565/docs/todo/FGS_Route_Liberation_TODO.md)。

## v5.1.22 — HDR 转 SDR AI 混合 GPU 直通（2026-12-03）

- HEVC NVENC 的 HDR→SDR＋NVEncC AI 支持 GPU Normalized LUT、Grain Plate 及 Expand Canvas 混合路线。沿用 HDR→SDR 工作文件与 8-bit AI NUT，按 BT.709 TV 解释画面；LUT、Plate 和外扩合成完成后通过 Vulkan→CUDA 送入 HEVC Main10，无额外整帧回读或中间视频。
- 修复该混合外扩路线中普通时间轴与 HDR 管道重复绑定的问题；保留原片音轨、AI 画面时钟、动态边框独立纹理时钟和 PTS 保护。
- R25–R27 RTX 4080 实机及画面验收通过：PQ 59.94→119.88 fps，3597/3597 帧，AI 图片时钟最大相对 PTS 误差 0.5 ms，原 AAC 1292/1292 包一致；R27 动态外扩 1920×1080→2196×1460。PQ/HLG 静态与动态外扩生产图契约通过。
- 高级 GPU 预览开放相应混合组合，首次显示、5 次 seek、色彩、颗粒和外扩画面经实机与用户确认通过；仍沿用原有静帧交互渲染器。详细证据见 [Route Liberation TODO](https://github.com/rampageX/FilmGrain/blob/24559a94b86cd0a2cd6cb7a824ef2806dec48565/docs/todo/FGS_Route_Liberation_TODO.md)。

## v5.1.21 — NVEncC AI 的 SDR LUT 色彩修正（2026-12-03）

- PQ 转 SDR 后使用 NVEncC AI 插帧再应用 CPU LUT 时，显式按 BT.709 limited 做 LUT 前后的 YUV/RGB 转换。RTX 4080 实机确认 75% LUT、10-bit SDR 输出、帧时间戳和原音轨通过。
- HLG 保留 HDR＋NVEncC AI＋Grain Plate＋Expand Canvas 完成 RTX 4080 实机验收。50 fps 片源输出 100 fps，保留 10-bit BT.2020 HLG 和原音轨。

## v5.1.20 — NVEncC AI 边框组合与 OpenSVPFlow 总体预设（2026-12-03）

- 插帧下拉框合并为「OpenSVPFlow · HDR」。高级设置和快捷小窗顶部共享「总体预设」，可选平滑或平衡；悬停显示 SmoothFps 算法号和实际场景参数。旧预设与队列任务保留原选择。
- HEVC NVENC 保留 PQ／HLG HDR 时，NVEncC AI 可与 Grain Plate、S4 Classic Overlay 和 HDR 调色组合。PQ + Grain Plate + Expand Canvas 通过实机验收；HLG + 外部 LUT + Color Grade + Plate + Classic Overlay 通过实机验收。
- PQ／HLG 转 SDR 支持 Vulkan Spline → NVEncC AI → S4 Classic Overlay。AI 中间段为 8-bit，成品为 BT.709 TV HEVC Main10，音轨取自原片。
- 修复 PQ 高帧率 AI + Plate + Overlay 偶发多一帧的问题。边框纹理由画面 PTS 驱动。

## v5.1.19 — LUT 界面优化与任务日志重做（2026-12-03）

- 主界面任务日志改为 FGS 阶段时间线：显示文件、阶段、限频原位更新的总进度和指标、成功/失败/取消结果；不再显示工具原始输出。原始 Session/Task 文件日志、右侧编码监视器和编码流程保持不变。

- LUT 图库双击打开完整尺寸预览图，不直接应用；Enter 或原有应用按钮确认。主界面 LUT 复选框缩短为 LUT，模式完整显示为绿色 (GPU) 或黄色 (CPU)，保留右键切换。

## v5.1.18 — AV1 免重编码 MKV/WebM 快速替换（2026-12-03）

- AV1 免重编码添加/替换 Film Grain：单视频流、零起点的 MKV/WebM → MKV/MP4 支持直接处理（CFR/VFR），省去整片 IVF 提取；ISO 保留开头四包色彩核对，静态 Grain Table 支持强度调整。MP4 原准入及动态表、非零/未知起点、多视频流和不支持的输出容器保护保持不变。
- R22c Windows 无 GPU 真实生产执行 6/6 PASS；核验原始底图、PTS/DTS/duration、FLAC/Opus 音频与字幕 payload、输出命名和源文件完整性。详见 Route Liberation TODO。
- R22d HDR CICP、章节和附件专项 3/3 PASS；R22e MKV → MP4 4/4 PASS，视频 PTS 最大相对误差 0 ms，AAC COPY 和 FLAC/Opus 转 AAC 与独立源直封参考一致。
- R22f HDR10 Mastering Display/MaxCLL/MaxFALL 在 MKV/MP4 实际 AV1 OBU 中完整保留；静态 Grain Table 70% 跨容器替换通过。
- R22g WebM VFR/Opus、无音轨未标注 SDR 的 MKV/MP4 快速路径 3/3 PASS；视频底图和时序、原音轨或 SMART 转 AAC 策略保持一致。
- 测试框架识别双进程 encoder 日志；R22b T600 PC/TV HLG → SDR Overlay 像素补证通过，生产路线未变。

## v5.1.17 — PC Range 电平验证与 NVEncC AI Overlay（2026-12-03）

- 完成 R21 四条真实 GPU 路线的 PC/TV Range 像素级验收：PC PQ → SDR Classic Overlay、TV PQ → SDR Classic Overlay、PC SDR Full → NVEncC AI FrameGen 2× → Classic Overlay、TV SDR Limited → NVEncC AI FrameGen 2× → Classic Overlay。
- PQ PC/TV 输出均为 HEVC Main10、BT.709 TV Limited，灰阶最大差异 1 个 P010 code。AI PC/TV 输出分别保持 PC Full / TV Limited；PC 在 AI 前执行 Full→Limited 归一化，TV 不执行 PC 专用归一化。48 帧输入按 NVVFX 相邻帧插值规则输出 95 帧，48 fps progressive；两路归一化灰阶最大差异 0.001142（阈值 0.04）。
- R21 仅验证既有生产行为，不修改生产编码核心，不扩大未验收组合准入。自动后置检查器仍有双进程日志识别缺陷，已由独立离线像素核验确认成品正确；测试框架缺陷留待后续统一修复。人工视觉状态为 NOT_RUN。
- HDR temporal、OpenSVPFlow 与 FRUC 插帧组合继续 Deferred；后续优先审查实际有价值的 NVEncC AI FrameGen 组合，不做全排列。NVEncC 9.42 保持当前验证基线，不主动升级 9.43。

## v5.1.16 — HDR 插帧与 AI 插帧扫描颗粒外扩（2026-12-02）

- HEVC NVENC 保留 TV PQ/HLG HDR 时，支持高位深 OpenSVPFlow 插帧、扫描 Grain Plate 和 GPU Expand Canvas 外扩边框组合。PQ、HLG 均通过实际编码、画面、时间轴和音轨校验。
- HEVC NVENC BT.709 TV SDR 支持 NVEncC AI 插帧、扫描 Grain Plate 和 GPU Expand Canvas 组合。动态边框及缺失部分色彩标记的静态边框均通过实际编码、画面、时间轴与音轨校验；缺失的 SDR 色彩标记按 BT.709 解释。
- 此次组合要求纯扫描颗粒，未混合缩放、裁剪、调色、LUT、预处理和烧录字幕。其他未验收路线保持原有行为。详细验收记录见 [Route Liberation TODO](https://github.com/rampageX/FilmGrain/blob/24559a94b86cd0a2cd6cb7a824ef2806dec48565/docs/todo/FGS_Route_Liberation_TODO.md)。

## v5.1.15 — AV1 GPU 胶片边框与时间轴修复（2026-12-02）

- AV1 NVENC 胶片边框正式集成：已验收逐行 SDR/PQ/HLG 的 Overlay 与 Expand Canvas 路线，覆盖 AV1 metadata grain、Digital Grain、FGSIM、HDR Preserve／HDR→SDR，以及 MKV／MP4。首轮 13/13 生产路线及人工画面验收通过；metadata grain 作用于完整解码画面（包括边框），像素颗粒在边框前完成。
- AV1 S4 GPU 边框：符合条件的 P010 路线采用 Vulkan/libplacebo → CUDA → AV1 NVENC，不下载整帧到 CPU。S4 GPU 8/8 自动及视觉验收通过。复用 R17d source-PTS texture clock 修复 PQ 59.94 Overlay Off 的 EOF 多一帧，最终 481/481 帧、最大相对 PTS 误差 1 ms，AAC COPY 通过。
- PC HDR、BT.601、隔行／temporal、AV1 Copy／SVT 等未验收组合仍保留原限制。Windows CI：[46882913690](https://github.com/rampageX/FilmGrain/actions/runs/46882913690)、[46885030440](https://github.com/rampageX/FilmGrain/actions/runs/46885030440)。详细边界与证据见 [Route Liberation TODO](https://github.com/rampageX/FilmGrain/blob/24559a94b86cd0a2cd6cb7a824ef2806dec48565/docs/todo/FGS_Route_Liberation_TODO.md)。

## v5.1.14 — Classic Overlay、时间序列 Plate 与 S4 硬解（2026-12-02）

- HEVC NVENC Classic Overlay：SDR BT.709 TV 的 CPU LUT 与色彩纠正组合保留 Vulkan/CUDA 边框合成；静态纹理由真实画面时钟驱动，修复非等间隔 PTS 导致的多余尾帧。
- BT.709 TV 的自动 Bob 或 OpenSVPFlow 与扫描 Grain Plate、动态 Expand Canvas 组合使用 GPU 边框合成。Bob 分支在运动边框渲染后恢复原画时钟，再精确复制中心画面，避免尾帧 PTS 重复。
- 普通 SDR HEVC S4 外扩支持已验证的源文件硬件解码：解码后软件帧上传 Vulkan，边框处理后 CUDA/NVENC；不宣称跨进程 GPU 零回读。GUI/CLI 共用准入及生产核心。
- R17 四条代表性生产路线实机及画质验收通过。Classic 202→202 帧、PTS 零误差；Bob 219 解码帧→438 帧，全部中心 Y/UV 平面校验值与 Plate 原图一致，原始图 PTS 零误差，编码 PTS 最大 0.5 ms；SVP Plate、实际 CUDA 硬解和音频校验通过。Windows CI [46835047687](https://github.com/rampageX/FilmGrain/actions/runs/46835047687)。
- AV1 胶片边框、HDR 时间序列＋Plate、NVEncC AI＋Plate 和其他未验收组合仍保留原限制；BT.601 延期项目不变。详细证据见 [R17 固定验收记录](https://github.com/rampageX/FilmGrain/blob/86b8741a9e46f05a8ef11e00a393a65e3874f804/docs/todo/FGS_Route_Liberation_TODO.md)。

## v5.1.13 — BT.601 GPU LUT 路线与混合效果稳定版（2026-12-02）

- BT.601（PAL/NTSC）源域 GPU Normalized LUT：HEVC NVENC 的独立 LUT、Grain Plate、Digital Grain、烧录字幕，以及对应 Resize/Crop＋动态 Expand Canvas 组合扩展；保留实际 matrix、primaries、transfer、PC/TV 范围与原始时间轴。字幕在已处理画面之后烧录，随后进行外扩；无需 CPU LUT 回退。Digital Grain 保持既有 8-bit 颗粒量化边界。
- 四档 LUT 强度预览与正式编码共用 BT.601 GPU Normalized LUT 核心，显示转换不改变正式输出的源域信号。真实 PAL PC 四档预览两次取帧与人工确认通过。
- HDR→SDR Hable＋Resize/Crop＋GPU Normalized LUT/Color Grade 后烧录字幕，再进入 Vulkan 动态外扩；SDR BT.709 TV 的 GPU LUT、Plate/Digital Grain 后烧录字幕并外扩。高级 GPU 预览 HDR→SDR Resize/Crop 与动态 Expand 实机 UI 验收通过。
- 验收：R15m/n 共 4 条新增生产路线、R16a/b/c 共 15 组编码验收；两项预览 UI 通过。NTSC TV/PAL PC 原始标签、音频 payload、PTS 与必要几何检查通过；独立 BT.601 CPU/GPU LUT 色块最大差 1 个 10-bit code。Windows 生产图、历史回归与 35 项单测通过，验收过程中的测试器修复不修改已通过生产核心。
- 保留真实硬件、色彩与格式限制。BT.601 Color Grade、BT.601 FRUC 混合 GPU LUT 的源域色彩和中间像素验证延后，AV1 胶片边框仍未开放；不将这些组合列为本次已验收。详细结项及测试证据见 [固定验收记录](https://github.com/rampageX/FilmGrain/blob/9cdc5ba9efcb31907bddfbe6ef3be1012b4ac606/docs/todo/FGS_Route_Liberation_TODO.md)。

## v5.1.12 — Route Liberation 阶段性稳定版（2026-12-01）

- GPU 路线解限：以真实 Vulkan/P010→CUDA/HEVC 能力探测替代固定显卡型号门槛；拆分 Grain Plate 与 GPU Normalized LUT 准入，扩展 PC/TV BT.709、非 1:1 SAR、缺失 SDR 标签及兼容像素格式；独立 LUT 及已验收的 Resize/Crop、调色、FRUC、Plate 组合保留实际 GPU 直通路径。
- 色彩与输出策略：SDR 缺失矩阵/原色/传输按 BT.709 解释，范围未知默认 TV，明确 PC/yuvj 保留 Full Range 语义，日志记录缺失项；显式保持 HDR 不再悄悄改为 SDR。扩展已验收的 PC HDR NVEncC AI、12-bit HDR OpenSVPFlow GPU16 及 PC/BT.601/未标注 SDR 预览路线。
- Digital Grain：扩展已验收的 SDR、HDR→SDR HEVC/H.264/AV1 及选定 LUT、调色、FRUC、字幕、CUDA/D3D11VA 解码组合；HDR Preserve 保持 10-bit luma-only 颗粒与原 chroma，采用验证过的等价 seed 优化，不使用 SDR 8-bit 颗粒链。
- 胶片边框：扩展已验收的 HEVC NVENC PC/TV、BT.601、HDR Preserve、HDR→SDR、自动 Bob、SVP/NVEncC AI、Resize/Crop、CPU/GPU LUT、Color Grade、Grain Plate、Digital Grain 与 CPU LUT 烧录字幕等代表性组合。动态外扩使用独立画面/纹理时钟及原画精确区域复制；修复 Plate EOF 重复尾帧和边框时钟问题，保留实际音视频 PTS、音频 payload、位深与色彩信令。不是所有参数的任意组合均已开放。
- UI 与稳定性：同步 GUI/CLI 核心、直通预判、原帧率选择、PC/BT.601 高级预览首帧与 seek；支持 VFR、合法特殊字符路径，保持真实能力、格式与处理顺序约束。未完成的 HDR→SDR GPU LUT 后烧录字幕（R15m）、混合高级预览 UI 验收、AV1 胶片边框及其它残余组合不计为已验收。
- 阶段验收：Route Liberation R01–R15l 的详细 L0–L3 证据保留在 [历史任务卡](https://github.com/rampageX/FilmGrain/blob/317e7c1de1696ed710e88a76fa3a69efb2652566/docs/todo/FGS_Route_Liberation_TODO.md)；R15a–l 36 条新增路线实机验收通过。正式生产基线为 R15l `7244cdb5f97a1cee2246fcf671a4a5452bfc150e`，对应 Windows CI [46663233832](https://github.com/rampageX/FilmGrain/actions/runs/46663233832)。

## v5.1.11 — Digital Grain GPU 加速与 CUDA 直通（2026-11-29）

- 符合条件的普通 SDR HEVC NVENC Digital Grain 使用 GPU Shader 动态噪声、形态学整形及 Cubic 缩小，P010 经 Vulkan → CUDA 直通 NVENC；保留原强度公式、8bit 中间处理策略与 Main10 输出，无需修改 FFmpeg。
- 颗粒强度下方显示预计 GPU 直通或原 CPU 路线，实际执行日志记录原因；GUI/CLI 共用编码核心。HDR、插帧、硬解、LUT/色彩纠正及其它未接入组合仍使用既有处理图。
- G05b 独立 A/B：4K Digital Grain 55 吞吐 15.58 → 38.62 FPS；G05c 直通 38.65 → 42.55 FPS。J6R4 实机验收通过：4K 23.98/24p、1080p PC/TV、8/10bit、缺失色彩标签、AV1/H.264/VP9、强度55/75/90，保留范围与色彩标签；四文件队列全部成功，LUT + Digital Grain CPU 路线回归通过。用户确认音画同步、色彩正确，GPU 颗粒更柔和自然。
- G03b NV12 → P010 等价 GPU 格式转换暂时搁置，保留原 CPU 转换；FGSIM 延后。

## v5.1.10 — FRUC Vulkan + Grain Plate GPU 直通（2026-11-29）

- HEVC NVENC + FRUC Vulkan + 普通扫描 Grain Plate：HDR 保留（PQ/HLG）启用 FRUC → Plate → CUDA 双段 GPU 直通；SDR 与 HDR→SDR 启用 Plate → CUDA 尾段直通，保留原 NV12→P010 转换与 HDR 色调映射。
- 同尺寸 Plate 及双向 GPU bilinear 缩放均适用；保留原编码参数、色彩策略、帧率和音画时间轴。缺失色彩/场序标签、8bit/10bit、PC/TV、SAR、合法 FRUC 档位/grid/倍率不再是额外准入限制；日志记录源信息及实际传输路径。
- M6V3 Windows CI #46208931981 通过；用户确认 PQ/HLG、SDR 8/10bit、Untagged PC/TV、Fast/Medium、同尺寸/异尺寸 Plate 的画面与色彩正常；50 VFR→100 FPS MPEG-TS 音画同步实测通过。4K PQ 同参 8 秒预览耗时 11.546→7.228 秒。
- AGENTS.md 新增生产快速路径准入规范；G04/G06/S4 原有生产路线保留。

## v5.1.09 — HDR→SDR 双端 GPU 直通与快捷设置（2026-11-28）

- RTX 4080 符合条件的 HEVC Main10 HDR→SDR 路线支持 Vulkan→CUDA 双端 GPU 直通，适用于 Hable、Spline、BT.2390、无 Plate、同尺寸及 GPU 缩放 Plate。保留 bilinear、色调参数、时间轴及两个 Vulkan 标志；不扩大至插帧、边框、LUT 等未经验证的组合。
- 颗粒选择界面显示实际尺寸及当前 GPU 直通／GPU 缩放／常规处理路线，不要求为宽银幕另制 Plate。
- HDR→SDR 快捷高级设置新增 HDR 输入处理，与主高级设置同步；独立转换仍执行 HDR→SDR。
- K8H3 Windows CI 及用户实机验收通过；G04 GPU/CPU LUT、S4 内外边框、FRUC、取消清理、特殊字符路径和音画同步回归通过。

## v5.1.08 — GPU LUT、Plate CUDA 直通与 Grain Table 排序（2026-11-28）

- RTX 4080 上，符合条件的 SDR BT.709 Limited HEVC Main10 默认使用 GPU Normalized LUT，可切换 CPU tetrahedral。复选框显示所选 G/C，输出名称按实际路线添加 _G/_C。
- 普通扫描 Grain Plate 支持 Vulkan → CUDA 直通。实测通过 GPU／CPU LUT 加 Kodak Plate，以及 4K60 10-bit SDR 和 1080p 独立 GPU LUT。
- AV1 Grain Table 默认显示全部，勾选才按分辨率筛选。两份 Dune2 表原样移入 2160p，新增 00_3840x2160_ 前缀。
- 修复 AV1 被已保存的 HEVC 外框参数拦截的问题，统一 BT.2390 显示名称。

## v5.1.07 — Vulkan Spline / BT.2390 与 TrueHDR 队列（2026-11-28）

- HDR → SDR 新增 Vulkan Spline 和 BT.2390，主流程、独立转换及同帧预览共用色调映射参数。
- Spline 曲线对比度、BT.2390 高光拐点适配当前 FFmpeg/libplacebo 参数；不支持独立 Spline 斜率时禁用该滑条。支持亮度、饱和度和 Vulkan 对比度恢复调节，独立预览滑条支持单项重置。
- SDR → TrueHDR 队列仅在勾选 AI 插帧 2× 时对符合条件的逐行素材插帧；隔行素材仍自动 Bob 2×，未勾选时逐行保持原帧率。
- CB8F27 候选版已由用户实机验收通过。

## v5.1.06 — NVEncC Hable 同帧参照（2026-11-28）

- HDR → SDR 的 Hable 预览新增「NVEncC Hable 参照」。配置目录中存在 NVEncC64.exe 时可选，使用 vpp-colorspace 的默认 Hable 参数，只影响左图。
- NVEncC 参照与右图共用同一张无损 HDR 抽帧，避免分割对比时画面错位。NVEncC 参照使用 8-bit Y4M 显示。
- 参数区新增 Hable 和 Mobius 算法说明。Windows 实机已确认 NVEncC 同帧对照及默认色调映射效果。

## v5.1.05 — HDR → SDR 预览与独立批量转换（2026-11-28）

- HDR 输入信息旁的快捷按钮打开 HDR → SDR 窗口，支持同帧滑动、并排和单图预览。「确定」将色调映射参数应用于主流程；也可使用窗口当前参数独立批量转换。
- Hable 预览新增「CPU Hable 参照」，左侧使用 CPU 默认 Hable，右侧显示当前路径及参数。Hable 优先使用 Vulkan，其它算法按所选方式处理。
- 独立转换支持 HEVC／AV1 NVENC、MKV／MP4、VBR／CQ 和全队列截取。素材短于设定截取时长时处理整段，起点越界的素材从片头截取。
- RTX 4080 实机验收了 CPU／Vulkan Hable 预览；独立队列以 Mobius＋HEVC NVENC 完成 4 条 PQ／HLG 素材，包含 12-bit 4:4:4 和特殊字符路径，4 条输出均通过成品校验。

## v5.1.04 — 外扩边框支持缩放与画面裁剪（2026-11-28）

- 外扩式胶片边框支持单独缩放、单独裁剪、先裁后缩和先缩后裁。缩放或裁剪后的画面保持原尺寸进入片基画窗。
- 修复边框设置窗口按源视频尺寸校验抽帧的问题。预览首帧和时间轴抽帧使用处理后的几何，前处理变化后刷新画布尺寸提示。
- Windows 候选 V6K9R3（CI #46028885998）通过，带颗粒的实机组合已验收。

## v5.1.03 — 外扩式胶片边框（2026-11-27）

- 新增「外扩式」胶片边框。原画保持原尺寸，片基加在四周。支持已验收的 HEVC NVENC、H.264 NVENC、x264 和 x265 路线。
- 外扩按素材开窗调整片基取样，按齿距重复完整片段，并限制动态位移。修复自制 300 DPI PNG 外扩时缩到左上角的问题，更新自制边框手册。
- Windows P8D3 候选 CI #46007906070 通过，用户确认实机测试通过。

## v5.1.02 — NVEncC 上游修复与 HDR→SDR FRUC 直连（2026-11-27）

- 移除 NVEncC FRUC（上游 #813）及 10-bit HDR AI VFG（上游 #811）的 Fork 专用二进制指纹检测、缓存和 HDR 构建状态提示。要求使用包含两项上游修复的最新 NVEncC 构建，不保留旧构建兼容分支；当前正式 NVEncC 9.41 早于两项修复，用户需自行配置已更新构建。
- 修复插帧时间轴探测遇到视频流 start_time 缺失时失败的问题：按需从首个解码视频帧获取实际时间戳，保留原音画补偿；无法取得有效时间戳则明确失败。
- R08b 补齐 HDR→SDR → NVEncC FRUC → AV1 NVENC 直连：保留已验证的 HEVC 无损 SDR 工作文件，取消 FFV1 编解码与整片中转，恢复 BT.709 标记。RTX 4080 同参 4K 30→60fps、8 秒 PQ→SDR 实测由 36.616 秒降至 16.228 秒（耗时减少 55.7%）；479 帧，用户确认音画正常。
- #813 原故障素材 H.264 SDR 50fps MPEG-TS 8 秒预览→100fps AV1 直连成功，NVEncC 输出 803 帧；另外三项 SDR 成品实际解码帧数 480/600/2635，均无解码报错。FRUC NUT 已知尾部告警继续记录，不屏蔽。
- HDR AI VFG 4K PQ 30 秒→60fps AV1 10-bit 直通成功，NVEncC 输出 1799 帧，BT.2020/PQ/TV 标记和成品校验通过，用户确认音画同步；本次素材未验证静态 MDCV/CLLI 保留。
- Windows 候选 CI #45858333067 通过（13 组回归脚本）；时间轴 10 项测试、R04c、R08b 和既有路线通过。最新依赖原则写入 AGENTS.md。

## v5.1.01 — R04c NVEncC FRUC → AV1 NVENC 直连（2026-11-25）

- R04c：识别含 NVEncC #813 修复的构建后，逐行 SDR NVEncC FRUC → AV1 NVENC 使用 raw NUT 管道直连，取消整片 FFV1 中转；未知或旧构建保留原路线。保留 IVF、grav1synth 参数颗粒、封装和音画补偿；不自动替换 NVEncC。
- RTX 4080 实机：8 秒 60fps（486 帧）、10 秒 47.952fps＋Classic35（487 帧）、完整 215 秒 60fps（12,896 帧），均正常完成，用户确认音画同步。完整任务 96.824 秒；特殊字符路径通过。
- Windows 测试 CI #45569568503 通过，Framework API 3037/3037，R01～R04c 等回归通过。上游 PR #814 待审核，NUT 管道既有告警仍保留；未独立确认下游逐帧完整性。

## v5.1.00 — TrueHDR 路径兼容修复（2026-11-24）

- 修复 TrueHDR 编码结束后，中文输出路径可能导致 FFprobe JSON 解析失败的问题。成品校验复用主界面探测字段。
- Windows 回归以真实 HDR10 双音轨样片覆盖中文路径、I:\-=Converter=- 及文件名内的特殊字符。

## v5.0.99 — TrueHDR 队列与 AI 2×（2026-11-24）

- TrueHDR 支持统一设置批量编码，跳过 HDR，隔行 SDR 自动 Bob，符合条件的逐行 SDR 自动 AI 2×，其余可转换的 SDR 直接转 HDR10。
- 支持 10-bit SDR 在 AI 2× 前降为 8-bit，最终输出 10-bit HDR10。实时预览在现有信息行橙色标示 10-bit 与 8-bit。
- TrueHDR 视频截取可应用到整个队列。主界面和 TrueHDR 遇到短于设定截取时长的素材时，自动处理整片。

## v5.0.98 — TrueHDR 隔行 SDR 2× 反交错（2026-11-24）

- SDR → TrueHDR 自动对隔行 SDR 启用 CUDA YADIF Bob，每场输出一帧。1080i 29.97 帧／59.94 场可输出 1080p59.94 HDR10。
- 反交错、TrueHDR 和 HEVC／AV1 编码由同一个 NVEncC 进程完成，无需中间视频文件。对比预览两侧也使用 Bob。

## v5.0.97 — SDR → TrueHDR（2026-11-24）

- 新增 SDR → TrueHDR，支持 NVEncC HEVC Main10 和 AV1 10-bit HDR10 输出、VBR/CQ 与独立参数。
- 实时画面采用 NVEncC Y4M 与 HWEncVppPreview 的 PQ→SDR 显示逻辑。左侧 16:10 预览默认滑动比较，单张 1:1 可拖动。
- 支持预览编码、FPS 与倍速显示，实时取帧遇到关键帧偏移时自动重试。
- GUI 与 `--truehdr` 命令行共享执行和输出校验。RTX 4080 已验收 HEVC、AV1 与预览界面。

## v5.0.96 — HDR→SDR 调节与高级设置（2026-11-24）

- HDR 快捷设置与「高级 → HDR」加入六种 HDR→SDR 算法的独立调节。亮度和饱和度优先显示，每项可单独复位。
- Hable 优先使用 Vulkan/libplacebo，CPU 路线的亮度和饱和度在 10-bit SDR 上处理。HDR 页说明更新，并在滑条与页底之间等距布局。
- 「高级 → 其它」新增 MP4 网页播放优化及编码时自动打开输出预览，与各自的右键菜单共用设置。

## v5.0.95 — OpenSVPFlow 更新检查与运行环境重建（2026-11-24）

- 高级设置与 OpenSVPFlow 快捷设置同步加入「检查更新」和「重建运行环境」。
- 检查更新只比较当前插件与远程版本，确认后才更新到显示的版本。
- 重建复用初始化安装流程，默认使用 FGS 独立 Python。现有虚拟环境和私有配置先备份，失败时恢复。

## v5.0.94 — R08 HDR→SDR 直连与 OpenSVPFlow 更新（2026-11-24）

- R08a：符合条件的单遍隔行 HDR→SDR 编码直接串联反交错与 Hable，去掉整片 HEVC 工作文件。
- R08b：符合条件的逐行 HDR→SDR → OpenSVPFlow 或 NVEncC AI → AV1 NVENC 走全程管道，去掉 HEVC 和 FFV1 两份整片工作文件。原有多遍、像素颗粒和不兼容路线继续使用工作文件。
- 随包 OpenSVPFlow Windows DLL 成对更新至 `nightly-20261123-badc0debd33f`。该 nightly 修复 [OpenSVPFlow #16](https://github.com/Z1xus/open-svpflow/issues/16) 的 HDR 插帧问题，已由用户实测确认。
- RTX 4080 已通过三种反交错路线、NVEncC AI NUT 直连和 OpenSVPFlow Y4M 直连的预览验收。

## v5.0.93 — R07 HDR→SDR Hable 探针（2026-11-23）

- R07：HDR→SDR 的 Vulkan/libplacebo Hable 探针用实际源和滤镜链处理三帧，通过 wrapped_avframe 检查滤镜。成品编码器按各路线原有规则检查。
- 仅需要独立 HDR→SDR 中间文件的路线，单独用 1920×1080 P010 检查 HEVC NVENC Main10 无损编码。
- Windows 2022 候选 CI #45208621662 通过。RTX 4080 实机通过 PQ→AV1 NVENC 单遍、HLG→x265 单遍及 1080i29.97 PQ 隔行→HEVC 无损中间文件→AV1 NVENC，音画同步已确认。

## v5.0.92 — R05 工作空间预检按实际执行计划估算（2026-11-23）

- AV1 + 插帧不再无条件预留整片 FFV1 工作文件；预检读取已经准备完成的执行计划，只有实际需要写出的 FFV1 中转阶段才计费。保留成品、颗粒及预览缓存、安全空闲预留与原保护性回退。
- GUI 单任务、统一队列、独立配置队列共享预算核心；多文件临时盘峰值与输出盘累计量分别处理，安全不足继续阻断。直连 OpenSVPFlow Y4M → AV1 NVENC 实机通过；NVEncC FRUC 原 FFV1 回退全长成品亦通过，未误删其磁盘计费。
- Windows 2022 R05 CI #45174501386 success：.NET Framework 4.8，7/7 静态路线、3/3 CLR、5 组 Windows 磁盘边界模拟及 R01–R04b 回归均通过。GUI 独立队列冻结/准备、跳过失败继续后项已有实机日志。
- 取消清理、实际磁盘峰值与同参旧路性能差异未专项测量，不填提速百分比。NVEncC 9.41 FRUC raw EOF 故障及 OpenSVPFlow HDR 59.94→60 边界故障均为独立上游问题，本版未动生产者；R04c/R04 仍未完成。

## v5.0.91 — NVEncC AI（含 HDR 10-bit）→ AV1 NVENC NUT 直连（2026-11-23）

- R04b：NVEncC AI 插帧生产者的 NUT 原始视频流直接交给 AV1 NVENC 编码阶段，不再生成整片 FFV1/MKV 工作视频；最终仍使用 IVF→可选 grav1synth→原 remux 与音视频起点补偿。
- 保持既有 AI 10-bit HDR PQ／HLG、P010/BT.2020、源静态 MDCV/CLLI 注入与原保护门槛；不放宽 HDR→SDR、不改 NVEncC FRUC（R04c）和 R05 工作空间预检。
- Windows 2022 R04b CI #45142687854 success，.NET Framework 4.8、Framework API 2996/2996、R01–R04b/HDR 回归通过。RTX 4080 实片 SDR 23.976→47.952、PQ 24→48（有 MDCV/CLLI）、HLG 29.97→59.94 共 3/3 exit=0，用户确认画面声音正常；均显示 NVEncC AI NUT direct to AV1，无整片 FFV1。
- 三项完整队列 11.261 秒；未取得 v5.0.90 同参数旧路总耗时、CPU/GPU 峰值、工作文件峰值、失败/取消清理以及本轮 grav1synth 成品实测，不计算提速百分比。R04b 已验收，R04 总项在 R04c 验收前仍未完成。

## v5.0.90 — AV1 NVENC＋OpenSVPFlow Y4M 直连移除整片 FFV1 中转（2026-11-23）

- R04a：OpenSVPFlow 的 Y4M 帧直接通过管道输入 AV1 NVENC，省去原完整 FFV1/MKV 工作文件的编码、写盘和重读。编码阶段仍输出 IVF，沿用原 grav1synth 颗粒、音轨 remux、帧率归一化及 A/V 起点补偿。
- 直连只对原 OpenSVPFlow 插帧器启用，禁止 HDR→SDR 或 Y4M 输出位深与 HDR Preserve 合同不匹配的场景；NVEncC AI/FRUC 和其它保护性回退维持旧路径，R04b/c 与 R05 未修改。
- Windows 2022 R04a CI #45136177066 success：Framework API 2996/2996、R04a 管道/分数时间轴与 R01–R03、HDR、回调回归。RTX 4080 实机 SDR 1080p、PQ HDR10 4K、HLG 4K＋Classic35 参数颗粒三项皆 exit=0，用户确认画面及音画同步正常；三项队列 64.884 秒。
- 当前无 v5.0.89 旧路同参数整任务耗时、CPU/GPU 峰值及工作空间峰值，也未独立实测真实 HDR10 MDCV/CLLI 或非零时钟偏移专门片源，不宣称提速百分比。

## v5.0.89 — AV1 NVENC＋FRUC Vulkan 直连编码解除不必要容器回退（2026-11-23）

- R03：AV1 NVENC＋FRUC Vulkan 的编码直连资格与 `SimpleSource` 最终容器直出资格分离；符合保护条件时，MP4（含 B 帧）与 MKV 输入无需生成整片 FFV1 中转，保持原 IVF 编码及最终 remux／参数颗粒路径。
- 沿用原有视频／音频起点补偿、SOURCE／AUTO 时钟、SDR 与 P010 HDR10 PQ／HLG 色彩标签；隔行、SFE、HDR→SDR、数字／FGSIM 像素颗粒、LUT、Resize、字幕、边框等原有保护条件不放开。
- Windows 2022 R03 CI #45126794637 通过：.NET 4.8 构建、Framework API 2996/2996、R03 12 组选路与保护门槛、R02／R01／HLG-PQ／回调回归。RTX 4080 实际 AV1 NVENC＋FRUC Vulkan 25→50 fps 六段编码均 exit=0，用户确认画面、声音与音画同步正常；六项队列共 9.895 秒。
- 本次合成 PQ10 样本不携带 MDCV／CLLI，未实测真实 HDR10 静态元数据源、参数颗粒 GPU 成品或旧版同参完整任务性能对照；不宣称旧路提速百分比。

## v5.0.88 — CPU Bilateral＋SDR Grain Plate 保留 GPU S4 胶片边框（2026-11-23）

- R02：仅在无插帧、逐行 SDR、真实扫描 Grain Plate、原已允许 GPU S4 的条件下，允许与原构造精确一致的 CPU Bilateral 前处理；其它前处理仍受原 S4 保护性门槛限制。
- 保留原 Bilateral 的 10-bit 软件滤镜及 sigmaS/sigmaR/planes 参数、相对 LUT／调色／颗粒顺序；后续颗粒在 Vulkan blend_vulkan 混合，边框由 libplacebo 合成后经 CUDA/NVENC 编码。HEVC Main10 与 H.264 High 保持原输出格式、Alpha／尺寸／时间轴合同。
- Windows 2022 R02 CI #45121702403 通过：Framework API 2996/2996、32 组选路断言、已有 S4 静态／动态／Alpha 画幅、R01 PTS／场序、HLG/PQ 及回调回归；软件中间段对照 8/8，每组 6 帧一致。
- T600 带 AAC 素材，HEVC/H.264 NVENC × Bilateral 开/关 × 静/动态边框真实任务 8/8 exit_code=0，均生成包含音轨的成品，用户确认“目测都正常”。完整队列时间（Bilateral 开/关）：HEVC 静态 9.752/7.069 秒、动态 8.750/6.971 秒；H.264 静态 9.010/7.075 秒、动态 17.503/7.183 秒。无第二次软件边框／hwdownload。
- 本轮未取得 v5.0.87 旧路径同参数整任务耗时、CPU/GPU 峰值、工作空间峰值及独立音画同步量测；不计算或推定优化提速百分比。HDR、FGSIM、其它 Bilateral 组合仍沿用保护性限制。

## v5.0.87 — BWDIF Vulkan＋扫描 Grain Plate 移除整片 FFV1 中转（2026-11-23）

- R01：HEVC/H.264 NVENC 与共用 CPU 编码扫描路径中，非 HDR→SDR、无插帧的 BWDIF Vulkan＋真实扫描 Grain Plate 复用同一 Vulkan 滤镜图进行逐场反交错及颗粒合成，不再先写整片 `__FGS_FIELDS_*.mkv` CPU FFV1 再读取。
- 保持 TFF/BFF、2× Field-rate、分数场率的 FFV1/MKV 原有时钟量化语义、视频/音频起点、10-bit PQ/HLG 色彩标记与原有保护条件。FGSIM、HDR→SDR、插帧 Plate、HDR Preserve＋边框隔行限制保持原行为。
- 修复测试期间 GPU 过滤图输出标签前多余逗号导致的 `No such filter: ''`，增加场序冲突回退 auto、整数/分数场率及输出标签拼接断言。
- Windows 2022 CI [#45117181714](https://github.com/rampageX/FilmGrain/actions/runs/45117181714) 通过：.NET Framework 4.8 编译及 API 2996/2996、R01 时钟/场序检查、HDR PQ/HLG 图及 S4 GPU 边框回归；T600 对 SDR TFF/BFF、PQ TFF 各 Vulkan/CUDA 共 6 次编码成功，输出 59.94p，用户确认画面及带音频素材音画同步正常。
- 未作新版对原 5.0.86 整片 FFV1 路线的同条件性能百分比结论；HLG、25i 等非本次 GPU 成品样本的覆盖情况见独立任务卡。

## v5.0.86 — HDR 调色及 SDR 缩放／剪裁组合的 GPU 边框（2026-11-23）

- HEVC NVENC 的逐行 BT.2020 TV Limited PQ／HLG 视频，可将 LUT、色彩纠正或两者同时与扫描 Grain Plate、静态／动态胶片边框组合，经原高位深调色流程进入 S4 Vulkan/libplacebo→CUDA GPU 边框通道。
- SDR BT.709 TV Limited 的 HEVC／H.264 NVENC 扫描 Grain Plate＋胶片边框支持 Resize、先剪后缩、先缩后剪及偶数起点的单独剪裁。Resize 按输出画布定位边框，单独剪裁保留源尺寸的颗粒混合。H.264 在 CUDA 内输出 NV12。
- R6K4P9 的两项新增组合已通过 RTX 4080 实机验收。字幕烧录组合沿用现有处理顺序。

## v5.0.85 — SDR 多效果组合保持 GPU 边框快速通道（2026-11-23）

- 修复 SDR BT.709 TV Limited 的扫描 Grain Plate＋胶片边框叠加 LUT／色彩纠正时，S4 GPU 通道被 `lutCompatName` 或 `colorFilter` 条件错误排除、退回 CPU 边框合成的问题。
- 保留原有色彩纠正→3D LUT（含强度与混合透明度）→扫描颗粒→边框顺序；由 GPU 上传前的 CPU 色彩/LUT 滤镜直接进入 Vulkan 颗粒混合和 libplacebo 边框，再经 CUDA/NVENC 编码。HEVC 保持 P010；H.264 仍在 CUDA 中转换为 NV12。
- 修复仅放开非插帧、逐行 SDR BT.709 TV Limited Grain Plate 组合；HDR PQ/HLG、Resize/剪裁、字幕烧录、FGSIM、数字颗粒等其它路线保持原保护条件，后续单独研究。
- 用户已确认 L8Q3W7 测试版通过；Windows CI 编译及正反例测试通过，包括 S4 GPU 边框、PQ/HLG 图、Native UI 构图、缩略图和多效果组合滤镜顺序。
- 待研究的三项 GPU 组合在 `docs/film-border/FGS_GPU_COMBINATION_FALLBACK_AUDIT.md` 跟踪。

## v5.0.84 — 扫描颗粒＋边框 GPU 加速及 CPU 性能警示（2026-11-23）

- SDR BT.709 TV Limited 的 HEVC/H.264 NVENC＋扫描 Grain Plate＋胶片边框改走既有 Vulkan 颗粒合成、libplacebo 边框及 CUDA/NVENC 直通；去除组合路径中的 `hwdownload` 和 CPU 边框叠加。H.264 在 CUDA 内转 NV12，HDR HEVC PQ/HLG S4 GPU 路线及已验证动态边框参数保持不变。
- RTX 4080 1080p 扫描颗粒＋动态边框组合实测由约 15 fps 恢复至约 142 fps；用户确认效果。单独边框约 150+ fps 的 CPU 合成不再误报严重回退。
- 任务日志上方阶段栏增加高开销 CPU 路线橙色提示，匹配实际 FFmpeg 滤镜图与 OpenSVPFlow 后端：GPU 颗粒后 CPU 边框、数字颗粒＋CPU 边框、CPU Bilateral、HDR 软件色调映射、HDR SVP CPU10。普通 CPU 编码、单独 SDR 边框、普通硬解回退及单一 `hwdownload` 不触发高风险提示。
- Windows CI 增加上述性能提示正反例回归；已通过完整编译、PQ/HLG、S4 GPU 边框、Native UI 构图/缩略图及 CPU 性能警示检查。



- 主界面“开始编码”按钮右键菜单新增 MP4 Faststart（网页播放优化）开关，默认关闭并记忆；不是独立文件预设，不修改视频画质或其它编码参数。
- AV1／HEVC／H.264 NVENC、SVT-AV1／x265／x264 CPU、AV1 不重编码颗粒替换及 AV1 烘焙的 MP4 输出共用同一执行状态开关。关闭时不再自动追加 `-movflags +faststart`；开启时仅在 MP4 成品封装追加，不影响 MKV 和中间文件。
- 保留 SVT AV1 参数颗粒单遍编码后的最终流复制封装与既有时序校验；`RetargetMetadataEncode` 同时兼容开启或关闭 faststart 的原始参数。

## v5.0.83 — LUT 图库文件夹交互及智能过滤修正（2026-11-22）

- 文件夹下拉框由 250px 加宽至 500px；下拉列表按最长名称自动扩展（不超出屏幕），鼠标悬停显示完整已选文件夹路径。
- 修复 Dehancer 胶片 LUT 文件头 `Rec.709 input transform: enabled` 被技术关键词 `transform` 误判过滤的问题。支持 `Film Profile` 胶片标记识别，并修复下划线分隔的 `Kodak_2383` / `Teal_Orange` 创意词匹配。
- 保留 `Technical` / `Creative` / `Combined` 判定及技术 LUT 隐藏规则；Rec709→LogC、Utility Transform、Gamut Map 等技术用例继续识别为 Technical。9 项回归测试覆盖创意、技术与 Combined。
- 沿用图库已有暗黑主题、预览缓存、用户收藏／最近使用、双入口及窗口记忆，不变更视频编码核心.
## v5.0.82 — FFmpeg 9.1 稳定构建、FRUC 主版统一及 AV1 颗粒兼容（2026-11-22）

- 支持基于官方 FFmpeg Stable `release/9.1` 的 FGS Windows x64 静态构建。GPU 边框使用 Vulkan/CUDA 互操作补丁时，仅对支持新设备选项的 FFmpeg 自动追加 `disable_host_image_copy=1`；旧 FFmpeg 不增加未知参数。RTX 4080 实测通过 PQ、HLG GPU 边框以及 SVP／NVEncC AI 与动态边框组合。
- `fruc_vulkan` 统一由主 FFmpeg 提供：AV1、HEVC、H.264、CPU 路线与能力检测不再使用特殊版 FRUC。特殊版 FFmpeg 配置、SVT-AV1-HDR 试验编码器和独立 SVT-HDR 能力检测保留；独立 SVT-HDR 与主 FFmpeg FRUC 同时组合明确拒绝，不暗中切换执行程序。
- SVT AV1 容器颗粒及 AV1 ISO 强度优化的 `grav1synth` 版本门槛统一为 **≥0.2.2**，修复 v0.2.3 被误判不兼容而中止预览的问题。版本无效或低于门槛仍明确拒绝。
- 继续保留 v5.0.81 已验收的 S4 GPU 边框、PQ/HLG、SVP/AI、15 款内置边框和现有不支持组合限制；本版不打包 FFmpeg 或 grav1synth。

## v5.0.81 — FGB-02 插帧＋GPU 胶片边框及失败弹窗

- HEVC NVENC 新增 OpenSVPFlow／NVEncC AI FrameGen 与胶片边框的正式组合管线；插帧视频先经 S4 Vulkan/libplacebo GPU 合成，再由 CUDA/NVENC 编码，原始音频沿用公共 PTS/同步逻辑。
- 修正插帧后素材流重编号、GPU 之前的目标帧率及色彩标记；支持已验收的 SDR BT.709、PQ HDR10 与 HLG（均 TV Limited），静态／动态边框、自定义构图及 15 款素材。HLG 保留原有两阶段 GPU 转换。
- 任务准备失败显示明确中文原因及原始错误，运行中组合失败每轮一次提示。无 GPU 支持不静默切换 CPU 路线。
- PC Full Range 继续保护性拒绝并转入 `docs/todo/` 追踪；不解除 AV1、FRUC Vulkan 或 HDR→SDR 边框限制。
- 编码器、预览和独立插帧／独立边框的已验收路径不重构。

## v5.0.80 — GPU HLG 胶片边框修复及 15 款预装边框

- HLG HDR10-bit 胶片边框改用两阶段 Vulkan/libplacebo 全 GPU 合成：先在 GPU 合成，再转换为 HLG P010 并直通 CUDA/NVENC；修复原 HLG GPU 路线输出绿色块的问题。静态／动态边框与构图功能均保留，不增加 NVEncC 依赖，也不使用 CPU `zscale`／`hwdownload`。
- PQ HDR 保留已验证的单阶段 GPU 路线，不改既有编码、色彩和 HDR 信令逻辑。
- 胶片边框预览采用已验收的缩略图图库和暗黑导航交互，保留现有静态／动态切换、滚轮缩放、拖动与 X/Y 构图操作。
- 正式 Stable 首次预装 15 款已验收的 1920×1080 RGBA 胶片边框（9 款左右齿孔、6 款上下齿孔）。每款含 PNG、RAW、名称及画窗元数据，共 60 个文件；Windows 构建以固定清单逐文件校验 SHA256，并检查 Stable ZIP 不缺项。
- 15 款边框来自固定源包，打包到运行目录 `Utils/_FilmBorders/User`；不使用开发者个人 User 目录作为发布源。两款原内置边框和旧用户导入记录继续兼容。
- 三份胶片边框设计文档移至 `docs/film-border/`，根目录保持整洁；新增项目根目录 `AGENTS.md` 作为开发、测试和发布约定。
- 维持 AV1 边框、边框与插帧、HDR→SDR 边框等现有不支持组合的限制；本版不纳入 Windows HDR/MPO 拖动问题的实验代码。

## v5.0.79 — 自定义胶片边框左右／上下齿孔导入 v1.2

- 「添加边框 → 导入」可选择左右齿孔或上下齿孔，分别应用中心画窗范围：左右宽 1600–1780、高 900–1020；上下宽 1600–1910、高 700–860。
- 两种布局的上次成功导入画窗宽高分别记忆；新素材 .aperture 保存宽／高／布局三列。
- 兼容旧版两列 .aperture（原导入宽 1630–1730、高 698–798）、无 .aperture 的 1680×748 老素材以及两款原有内置边框，不改变既有画面和编码路线。
- 保留 1920×1080 RGBA8 PNG 要求、Alpha 半透明效果、防遮挡检查和同步的 GPU 预览／正式编码合成。用户已验证 15 款转换素材、两类导入、预览、静态／动态与 HEVC 编码。
- 本版不解除 AV1 边框、边框与插帧、HDR→SDR 边框等现有防护限制；不合入已停止的 HDR 拖动画面研究。

## v5.0.78 — 自定义边框命名及 AV1 不可用提示修复

- NVENC_AV1、SVT-AV1 和 AV1 仅替换颗粒路线禁用“添加边框”，灰色显示“暂不可用”；切回 HEVC/H.264/x265/x264 自动恢复原有边框选择。
- AV1 编码计划忽略不适用的保留边框配置，避免原先的 WinForms 未处理异常；其余尚未支持的组合仍由 FGS 标准消息框提示。
- SVT-AV1 胶片边框与 Film Grain 联合接入记入 FGB-04 TODO，继续保持编码端禁止。
- 自定义边框输出采用 `_FILMUSER_<边框名称>_S` 或 `_FILMUSER_<边框名称>_D`，不附加 GUID/短 ID；保留内置边框现有命名。
- 导入命名对话框在确认时直接拒绝重名，包括大小写差异、Windows 非法文件名字符替换后的冲突；导入前及旧边框编码前重复校验。
- 仅修改显示名称的传递、输出文件名与相关校验，不修改已验收的 FFmpeg 滤镜和 GPU 合成路径。

## v5.0.77 — GPU 胶片边框与交互式构图

- 正式接入内置 Dark 35mm／Classic Black 胶片边框、自定义 PNG 导入／删除与边印文字；静态／动态模式和晃动幅度、速度、随机频率进入独立 GPU 预览与编码配置。
- 电影胶片构图支持实时平移、缩放、X/Y 定位和重置；主界面「添加边框」按钮显示样式、启用高亮及右键清空。
- 修复剪裁页「确定」报 `未定义的预设参数: CINEMATIC_CROP_PRESET`：补齐预设校验和 Simple/Full 预设的可选字段兼容。直接选择 2.39:1、IMAX 等预设后优先保留用户明确选择，尤其是源画面已接近目标比例时不再跳回「原始画幅」；手动或可视化编辑仍显示「自定义」。
- 「添加边框」GPU 预览将时间输入、随机一帧、跳转及 1:1 提示一起移到「选择视频帧」滑条下方，整体水平居中；边框选择、运动滑杆、构图、X/Y、应用按钮顺序不变并向下顺移，增加面板高度防止重叠。普通高级 GPU 预览布局保持不变。

- 「前处理」按钮追加实际选定的剪裁预设名称（去掉比例前缀，如 `[剪裁 IMAX]`）；手动输入、可视化修改或重置后改为 `[剪裁 自定义]`。预设身份单独记录，不凭画幅比例推测。
- 前处理剪裁页两个下拉框与可视化剪裁按钮统一控件高度并水平对齐。
- 边框 GPU 预览 X/Y 标签及数值框作为整体水平居中；数值框高度沿用帧时间输入框，改变窗口尺寸后保持对齐。

- 影院样式首次默认关闭，使用独立的全局 INI 设置记住最后一次开关状态；不再根据剪裁配置反推默认开启。保留原有剪裁迁移及编码行为。
- 「添加边框」复用「前处理」的 SetEffectButtonState 高亮底色及 ContextMenuStrip 右键清空样式；清空仅设置模式 OFF，保留用户边框素材、运动参数和构图设置。

- 恢复已验收 S4 GPU 边框 Vulkan/libplacebo P010 → CUDA → NVENC **全 GPU 直通**。撤销 6ac6f389 的 `hwdownload` 中转（RTX 4080 上 4K 降至 4–5 fps）和 6f9bf215 的三平面映射试验，编码核心与 a6a88201 一致；UI、画窗导入、构图、配置记忆及其他后续功能不回退。实机对照：2026-11-07 的 Stable `n9.0.2-48-gd4070a14ce` 能正常运行 GPU 直通，而同日 Git master `N-128546-g2d7eacee24` 报 CUDA 外部显存映射错误。推荐主 FFmpeg 指向 Stable，特殊版 FFmpeg 指向 Git master（取消「与主 FFmpeg 相同」）；FRUC Vulkan / SVT-AV1-HDR 保留特殊版探测。现有 `FGS_S4_GPU_FFMPEG` 测试环境变量仍可单独指定 GPU 边框 FFmpeg。此前已完成 RTX 4080 实机验证，后续 UI 变更由 Windows CI 回归验证。

- 用户 PNG 导入画窗首次预填改为 **1650×720**，记忆上一次成功导入时的宽高；取消/失败不修改记忆，内置边框及旧素材的 1680×748 兼容参数不变。

- 「添加边框」内新增构图编辑模式：透明画窗内拖动视频、滚轮鼠标锚点连续缩放、1.00–3.00 倍滑杆、X/Y 精确编辑及恢复居中。
- 构图参数统一保存为 FocusX/FocusY/Zoom，预览、CPU x264/x265、NVENC 和适用的 HDR GPU libplacebo 路线共用。默认 0.5/0.5/1.0 继续沿用旧 FFmpeg 几何图。
- 边框 PNG、边印、齿孔不参与构图变换；旧动态 Gate Weave 继续作用于最终合成画面。构图模式独立于原来的双击 1:1 检视。
- Windows CI 增加构图参数/FFmpeg 图、Native 鼠标锚点、边界数学检查。保留 FGB-01、FGB-02、FGB-03 延期限制。

## v5.0.76 — LUT 图库显示修复

- 修复从 LUT 工坊打开图库时，图库界面加载前短暂显示不完整窗体的问题。

## v5.0.75 — GPU 预览与界面优化

- GPU 预览的滑杆、按钮与 FGS 暗色主题统一；视频帧、颗粒和 LUT 滑杆重新排列，时间输入、跳转和提示调整为居中布局。
- 关闭 FGS 主窗口时同步关闭 GPU 预览窗口，关闭期间不再启动新的预览进程。
- NVEncC AI 插帧选项标记 HDR 并排在 NVEncC FRUC 前；兼容已有预设和独立配置。
- 主界面快捷设置入口显示省略号，右键菜单入口增加功能提示。

## v5.0.74 — NVEncC AI HDR 能力自动识别

- 取消 NVEncC HDR VFG 的 .enable 标记文件，改为直接识别 NVEncC64.exe 内 10-bit CUDA 路线的专有代码特征。
- 配置窗口显示 HDR VFG 10-bit 的支持／不支持／未检测结果；右下角 NVEncC 悬停提示新增 AI HDR ✓／✗。
- 两处显示共用已有检测结果及路径/文件信息缓存；切换路径和强制刷新时同步更新，不额外跑 GPU 基准。
- RTX 4080 实验版 NVEncC 可无需标记直接运行 HDR 插帧，普通版会正确拒绝 HDR VFG；原 SDR 与 HDR 插帧处理路线保持不变。
- 更新说明与发布清单，正式运行包不再带无效的 .enable 文件。

## v5.0.73 — NVEncC AI 10-bit HDR 插帧

- PQ/HLG、BT.2020 NCL、TV 范围、10-bit 4:2:0 逐行素材正式接入 AI VFG HDR 保留，用于 HEVC/AV1。
- VFG NUT 视频管道和 AV1 FFV1 中间文件保持 10-bit，并传递实际 HDR 色彩标记。
- 原有 Low/Medium/High 及整数 2～8 倍帧率选项不变。
- PC HDR、12-bit/4:4:4 HDR 不启用 HDR VFG；保留既有自动 SDR 回退。
- HDR VFG 需配置经过 RTX 4080 实测的实验版 NVEncC，并将随包的 .enable 文件放在该 NVEncC64.exe 同目录；未替换普通 NVEncC 安装。
- HDR 静态 SEI、不同音画时间轴与 HLG 色度精度仍需按素材继续验证。

## v5.0.72 — 可视化剪裁与缩放顺序

- 剪裁预设增加用途说明，并新增 1.43:1 和 1.90:1 两档 IMAX 画幅。
- 修复缩放后剪裁在奇数起点精确裁剪 10-bit 画面时出现的色度花屏。
- 剪裁页新增缩放后剪裁。缩放完整画面后，以新的画布尺寸取景；两种坐标各自保存。
- 前处理新增剪裁页，可直接设置模式、比例和四边，或打开可视化剪裁。主界面的影院样式固定为原有约 2.39:1 加黑边效果。
- 可视化裁剪支持八点和边线缩放、框内平移、四边独立输入、比例锁定与对边同步。新增画幅预设、偶数尺寸对齐与中英文界面切换。

## v5.0.71 — 风格迁移与预览体验

- LUT 工坊新增风格迁移，支持参考图自动匹配、总强度、色彩匹配和明暗曲线。主界面显示 C／L／S，并可右键分别清除。
- LUT 工坊打开时随机选帧，统一单项和页面重置，色彩纠正和风格迁移直接导出 33³ LUT。预览复用当前合成 LUT，进入 1:1 时按需解码原图。
- 高级 GPU 预览开放 BT.709 SDR 隔行素材。合成调色用星号与窗口内提示标明预览强度，独立 LUT 强度仍可回传。
- 实时输出对照按各自场序处理隔行素材，区分首帧、封装和最终输出等待。右键可记忆是否随编码自动打开。
- CPU、GPU 监控条加入缓动，HDR 状态栏标明 OpenSVPFlow 的 PQ／HLG 路线与 CPU10／GPU16 后端。

## v5.0.70 — 实时输出预览

- 默认输出改为 MKV，已保存的预设仍按预设选择格式。
- 编码开始时自动打开输出预览，关闭窗口后编码继续，可从开始编码右侧重新打开。
- 普通 MP4 输出支持实时对照，编码包分流至临时预览文件。

- 新增独立输出预览窗口，支持滑动对照和左右并排。读取实际编码输出帧，PQ／HLG 在预览中映射到 SDR。

- AV1 内置颗粒等多阶段路线在最终输出阶段显示预览。

## v5.0.69 — LUT 工坊与参考图调色

- LUT 工坊在显示前完成主题和首轮绘制，首帧就绪后再切换到 GPU 预览容器。

- 修复仅启用色彩纠正时应用后主界面缩略图黑屏。

- 经典胶片开关随当前任务恢复，切页和改胶片参数时保持开关状态。选参考图后自动匹配，强度默认 35%，可改为 0–100%。

- 工坊加宽参数滑杆，独立显示导入和旧版色彩纠正按钮。调色与经典胶片统一从 `FGS_FilmLUT` 子目录开始保存。
- 主界面用 C／L 显示工坊启用项，右键可清除。前处理启用后高亮，右键可关闭 Bilateral、缩放或全部。

- LUT 工坊新增 12 项调色、当前帧参考图匹配及 33³／65³ .cube 导出。调色参数随简单或完整预设保存，也可用于单文件独立配置。
- 工坊和高级 GPU 预览使用同一套合成 LUT。正式编码沿用现有 LUT 路径与 HDR 策略。

## v5.0.68

- 前处理缩放新增 Vulkan EWA Lanczos Sharp 和单段 SharpHQ，直接缩放到目标尺寸，支持保留 PQ／HLG。
- 缩放目标新增 2×、4×、1/2 和 1/4，自定义支持像素尺寸、倍数及分数。
- 扫描颗粒强度支持 1–100%，主界面和 GPU 高级预览均以 1% 为步进，预览可回传实际强度。

## v5.0.67 — FGSIM 与 Digital Grain 高级 GPU 预览（2026-11-12）

- 高级 GPU 预览新增 FGSIM 四档（Light、Normal、Medium、Heavy）和 Digital Grain（0.15–1.00，步进 0.05），拖动强度时直接重绘当前帧。
- 在保留 HDR 的兼容组合中支持 PQ／HLG。FGSIM 复用原颗粒纹理与计算规则，HDR 合成 10-bit 亮度差分。Digital Grain 在换帧时生成固定种子的噪声底图，调节强度时由 GPU 计算遮罩与混合。
- 两种模式均可与 LUT 一起预览，按 G 切换颗粒，点击「应用到 FGS」回传设置。

## v5.0.66 — 隔行 HDR 高级 GPU 预览（2026-11-12）

- 高级 GPU 预览支持隔行 BT.2020 PQ／HLG。首次打开和窗口内换帧均按场序执行 BWDIF 反交错，向 GPU 提交保留原传递函数的 10-bit 逐行帧。
- LUT 与颗粒滑杆继续在已上传的单帧上实时重绘。

## v5.0.65 — HDR LUT、色彩纠正与 GPU 预览（2026-11-12）

- HDR 自动模式支持高位深色彩纠正及 3D LUT。AV1／HEVC NVENC、SVT-AV1 与 x265 在兼容组合下保留 PQ／HLG 输出。
- LUT 工坊的五套经典胶片可用于 HDR 素材，支持曝光、冷暖、饱和度及 LUT 强度。LUT 工坊和四格对照先应用效果，再转换为 SDR 图片显示。
- 高级 GPU 预览接入逐行 BT.2020 PQ／HLG，支持实时调整 LUT 和切换原片帧。Windows HDR 显示启用时请求 HDR 输出，SDR 显示使用 GPU 色调映射。

## v5.0.64 — 硬件专项刷新与 HDR 插帧修正（2026-11-12）

- SVP-GPU、FRUC 和 SVT-HDR 状态栏按钮各自只复检对应项目。OpenSVPFlow 插件更新成功后只刷新 SVP 能力。
- NVEncC 插帧检测缓存迁入 `Utils`。匹配当前工具的旧根目录缓存会自动迁移。
- 插帧下拉列表跟随控件宽度。OpenSVP 两项改为「平滑 · HDR」和「平衡 · HDR」。
- 修正 AV1 插帧队列的 FFV1 临时空间估算。高位深 HDR 按 16-bit 样本存储估算，只有实际绕过插帧的隔行源才跳过这项估算。
- 修正 HDR AUTO 转 SDR 时传入 SVP 的渲染标记。编码预览按裁剪后重新探测的输入判定路线。

## v5.0.63 — HDR/HLG 自动直通与 OpenSVPFlow 插帧（2026-11-12）

- 修正状态栏 SVP-GPU 自检与在线更新自检不一致的问题：原状态栏将 FFmpeg 的 `NUL` 输出目标传给 `vspipe`，现统一使用在线更新已经采用的 `--` 丢弃输出目标；同时使旧检测缓存失效一次。点击 SVP-GPU 可手动强制刷新并悬停查看失败原因；插件在线更新成功后自动刷新一次检测，平时不反复检测。
- HDR 高位深 SVP 输出名补 C/G：`_SVP50C` 表示 CPU10、`_SVP50G` 表示 GPU16；AV1、HEVC/H.264 及 CPU 编码路线共用，避免切换后端产生同名误跳过。原有 SDR 8-bit SVP 文件名维持不变。
- HDR/HLG 隔行源使用 BWDIF CUDA、BWDIF Vulkan、W3FDIF 时，AUTO 不再因启用插帧而强制转 SDR；隔行自动绕过 OpenSVPFlow、FRUC Vulkan、NVEncC 插帧，执行 2x 场率反交错并记录实际原因。
- 逐行 BT.2020/PQ HDR10 的 OpenSVPFlow 高位深处理接入 AUTO；同样开放 10-bit BT.2020/HLG，保持源 HLG 标签。用户反馈更新 OpenSVPFlow 后 HLG + SVP CPU10/GPU16 两条路线均通过播放测试；其它未测试格式不据此扩展。不兼容的 HDR Preserve 编码/插帧组合自动转 SDR，实际硬件或依赖错误仍停止。
- HDR 状态整行使用加粗绿色（直通）、橙色（转 SDR）、红色（处理条件错误）；去除笼统的“部分处理旁路”和“当前组合暂不支持”。补全输出目录提示、设置说明、运行日志。
- 修正输入区提示：根据 `OUTPUT_MODE` 显示源目录或可点击的「自定义目录」链接（调用资源管理器打开已配置路径）；配置保存后即时刷新。输入栏右侧仅在实际出现同名输出冲突时显示醒目红色「文件已存在！」，平时隐藏，不占用新增行高；长路径通过鼠标悬停查看。
- 用户确认本轮测试通过。
- 随正式包提供用户在线更新并实测的 `nightly-20261106-badc0de392ac` Windows DLL 对，更新哈希清单和原生升级说明；用户反馈旧 DLL 在 HLG GPU16 出现右半黑绿，新 DLL 下 GPU16/CPU10 均通过。两只 DLL 均与上游同标签 Windows 发布资产逐字节一致。

## v5.0.62 — OpenSVPFlow HDR10 高位深插帧（2026-11-11）

- 保留 SDR 既有插帧流程；显式 HDR Preserve 的逐行 10-bit PQ/BT.2020 4:2:0 输入支持 OpenSVPFlow 0.1.3 的高位深渲染。高级设置默认 GPU16，也可选 CPU10，光流分析均用独立 P8 副本；渲染和 Main10 输出不降到 8-bit。
- AV1 插帧 FFV1 中间文件改用 10-bit；HEVC/AV1/CPU 共用 SVP Producer 传参；不改变 FRUC、NVEncC 或隔行绕过规则。不支持的 HDR 输入明确停止。
- FGS 私有 VapourSynth 安装与插件在线更新改为 R82 + BestSource 21.0，在已有 .venv 原地升级并保留配置；新增 CPU10/GPU16 高位深插件探测，避免旧插件误判。
- 修正 HDR10 开通标记触发的执行阶段误报：实际启用时标记「OpenSVP HDR10 已启用」，仅隔行真正旁路才显示「OpenSVP 已绕过」；执行通知同步区分 GPU16 与 CPU10 渲染。
- CPU10 实测启动失败修复：该分支显式传 `cubic:0`，避免 `SVSmoothFps: 'cubic' mode isn't available with CPU rendering`；GPU16 与 SDR 的 `cubic:1` 配置不动。用户确认 CPU10 适配后其它测试 OK。
- CPU10 高级设置互斥：完整和快捷 SVP 设置中，选择 CPU10 自动取消并禁用「实验性高速分析」与「精简 Super」，切回 GPU16 恢复可选；保存时强制 `SVP_EXACT=true`/`SVP_LEAN=false`。共享 Producer 对旧预设和队列快照也强制使用 CPU10 兼容参数，不修改 GPU16 或 SDR 的执行参数。
- 用户实机验证：T600 上 GPU16 的 HEVC HDR10 29.97→59.94 fps 任务输出 1237 帧、exit 0；CPU10 经修正 cubic 与参数冲突后，用户反馈其它 SVP 测试 OK，GUI 互斥测试亦已验收。Python 语法及 SDR/GPU16/CPU10 模拟管线通过；未逐项确认的音画同步、HDR 元数据和其它硬件组合不作扩大推断。
- 随包保留本轮测试所用的 OpenSVPFlow DLL 基线，记录两只 DLL 的 SHA-256；提供原生 R82 环境及 DLL 原地升级、验证、回退指引。在线更新仍会获取上游最新 Windows 配套插件，并执行暂存自检与失败回滚。

## v5.0.61 — LUT 与颗粒操作顺序、经典胶片命名

- 主界面右侧调整为 LUT → 颗粒 → GPU 高级预览，交换两区布局比例与边距；不改变 LUT/颗粒处理顺序、参数绑定、预设或编码流程。
- LUT 工坊的五套经典胶片恢复柯达／富士品牌前缀（英文 Kodak/Fujifilm）；直接应用生成的临时 CUBE 与手动保存的默认文件名统一为胶片名加 8 位随机十六进制后缀，不再使用长 GUID 通用名称。
- 更新高级设置的启动回归检查以匹配当前七页界面。用户已确认常用功能测试通过；未据此宣称所有硬件、格式和组合均经过验证。

## v5.0.60 — 修复经典胶片 LUT 运行包缺失

- 修复 v5.0.59 Stable 运行包未包含 `_LUT_Tools/FilmLut` 的问题：将五套经典胶片 CUBE、`profiles.json`、许可证和来源说明一同打包；正式源码本身并未丢失这些文件。
- Windows runner 发布前直接检查最终 Stable ZIP 内五个 CUBE 及随附元数据，缺失即中止发布，避免仅检查源码阶段而漏检实际运行包。
- 不改变 LUT 工坊预览与编码算法、参数、界面、GPU 缓存、HDR/SDR 或其他已验证功能。

## v5.0.59 — LUT 工坊与色彩纠正、GPU 缓存预览

- 主界面并列提供「LUT 图库」与「LUT 工坊」；工坊整合原色彩纠正、选帧时间线、LUT 强度与「经典胶片」两页。五套由 Spectral Film LUT 离线生成的 SDR BT.709 胶片组合可调整曝光、冷暖及饱和度，无需运行上游 200 MB 的独立程序；胶片仅用于 SDR，HDR 原处理分支保持原样。
- 工坊支持 LUT 强度 1% 步进、原图按住旁路（含空格）、双击切换原像素 1:1 与窗口适应、鼠标拖动平移；保存胶片 LUT／配方与「应用」独立，取消不覆盖主界面设置。
- 修复 1:1 拖动反复启动 FFmpeg 取帧、裁剪、调色及生成 Bitmap 的卡顿：缓存原始和调色后的完整帧，WPF GPU 纹理仅做显示与平移，不重复解码／计算 LUT／上传纹理；硬件图形合成不可用时回退缓存 GDI 绘制，关闭窗口时释放显存与图像句柄。
- 参数或时间改变仍使用现有 FFmpeg 滤镜链产生预览，不新增 GPU 调色算法；独立的 libplacebo+D3D11 高级预览、正式编码的色彩／LUT 数学、配置、HDR/SDR 和编码参数均保持不变。
- 自动检查：.NET Framework v4.8 全量编译、框架 API 审计、5586 项胶片 LUT 数值断言与 12 项平移缓存架构检查通过。用户 T600 4 GB 实测 1080p 平移流畅、强度／参数刷新约 600–700 ms、切换 1:1 约 500 ms、首次取帧约 1–1.8 秒，无异常；RTX 4080 此版尚待实测。

## v5.0.58 — AV1 快捷转码与颗粒烘焙增强

- 扩展「AV1 烘焙...」为 AV1 成片快捷转码：HEVC NVENC、H.264 NVENC、CPU x265、CPU x264 四种输出，各自显示适用的高级编码设置；CQ/CRF、VBR、Preset、Lookahead、Multipass、HEVC SFE 与硬解控制复用现有参数校验，保留编码器切换记忆。原 AV1 颗粒合成逻辑和主编码处理路线不变。
- HDR10 AV1 可烘焙到 HEVC NVENC Main10 或 x265 Main10，保留 PQ/BT.2020 和源中实际存在的 Mastering Display、MaxCLL/MaxFALL；按实际码流核对后再提交输出，不强制转 SDR。H.264 8-bit 仍明确拒绝 HDR 保留，不伪造源缺失的静态信息。
- 新增可选的 AV1 NVDEC 颗粒合成实验路径，逐文件实际预检 CUDA 硬解；HEVC NVENC 进一步允许 8-bit AV1 经 `scale_cuda` 在显存内转换 NV12→P010 后编码 Main10。10-bit 直通路线保留；不兼容组合按编码器能力禁用，预检失败不静默回退。
- AV1 烘焙接入共用队列计时与详细完成记录，支持单／多文件、实际编码参数与逐项结果；启动准备失败时正确结束计时。队列记录开关继续按原设置生效。
- 「所选视频信息」统一显示 SDR/HDR 实际位深，扫描标记仅在存在明确值时显示并放至行尾；未知状态不再显示「扫描标记 —」。无法可靠探测的视频流码率仍显示未知，不使用陈旧的 MKV 统计标签伪造数值。
- AV1 烘焙入口仅在选中视频和待处理队列均已确认是 AV1 时启用；非 AV1、混合队列及待探测文件直接将按钮置灰，添加／删除／切换文件、探测完成和队列状态变化时自动刷新。执行前的 AV1 校验仍保留。
- 用户在 RTX 4080 上确认 AV1 烘焙主要转码路线、R3 队列功能、R4 8-bit→HEVC Main10 NVDEC 和 R5 信息栏调整通过。此反馈不等同于所有 NVDEC Film Grain 与 libdav1d 逐像素一致、所有 HDR 源或所有编码参数组合已验证；正式运行包由 Windows runner 构建与审计。

## v5.0.57 — 高级 GPU 实时预览

- 新增独立的高级 GPU 单帧预览：AV1／SVT 内置胶片预设和 Grain Table、HEVC／H.264／x264／SVT 的扫描 Grain Plate，以及 3D LUT 支持同窗拖动即时预览。应用后回传原有主界面强度，取消不修改参数；正式编码核心与原四档预览不变。
- AV1 参数颗粒与 LUT 可按 1% 调整，Grain Plate 按 5% 档位调整；窗口记忆位置／大小，随机选取初始帧，提供精确时间跳转与重新随机选帧。仅支持有限范围逐行 SDR BT.709；ISO／Digital／FGSIM、HDR 和连续播放仍由原有功能处理。
- 优化 ProRes Grain Plate 在循环素材中的定位及并行抽帧，避免每次从长视频起点线性解码。RTX 4080 用户测试颗粒抽帧由约 3–4.5 秒降到约 0.28 秒，初次视频抽帧约 0.7 秒；滑杆调整无需重新抽帧，画面效果与正式输出接近但不保证逐像素一致。
- 正式 Windows 发布链新增 MSYS2 UCRT64 构建、辅助 EXE 与递归 DLL 依赖收集、libplacebo 许可及包内容校验；Stable 携带独立运行目录，Source 包含 C 源码、构建脚本与测试。不改变既有编码工作流及 Legacy 隔离。

## v5.0.56 — 快捷设置与窗口绘制完善

- 逐窗审核绘制策略：完整高级设置、各快捷设置及普通配置弹框复用设置窗体合成缓冲；长列表/日志窗口仅缓冲背景和静态操作区，图像/播放窗口及主窗保持原有局部策略。
- 修复 SVP 快捷小窗首次及反复打开时的原生子控件白闪；统一普通设置窗绘制策略，预览仅优化操作条，不改编码及参数逻辑。
- 修复旧预设及随附初始预设缺少 NVENC_AI_MODE 时无法打开预设窗口：读取时在副本补 medium，不改写原文件；已有质量值保留，非法值及其它必填缺失仍拒绝。
- HDR 和插帧快捷按钮改为对应功能的小窗口，统一按钮与主题；OpenSVP 两种模式共用 SVP 参数，FRUC Vulkan、NVEncC AI 分开显示，NVEncC FRUC 明确无独立高级参数。
- 复用原控件和默认值，小窗仅保存或恢复当前功能参数；完整高级设置仍保留，编码执行逻辑不变。

## v5.0.55 — 高级设置首次绘制优化

- 分析方案下拉列表取消独立 360 像素宽度，跟随控件宽度，与本页其它下拉框一致。
- 高级设置窗体及所有分页提前设置主题底色并缓冲背景绘制；批量完成控件布局与主题应用后选择目标页，改善首次打开与快捷入口的白底闪现。
- 不改编码参数、控件布局、页面保存、恢复默认与硬件检测逻辑。

## v5.0.54 — 插帧设置布局

- OpenSVPFlow 参数集中到左列，FRUC Vulkan 与 NVEncC AI 设置在右列分组，统一控件尺寸、对齐及键盘顺序。
- 移除插帧页常驻说明段落，说明与限制合并到对应控件提示；保留设置值、联动、恢复默认与执行参数。

## v5.0.53 — 统一暗色提示框与文档整理

- 长消息提示框接入既有原生暗色滚动条主题，随句柄重建重新应用。
- 统一提示框调整为 400 逻辑像素宽，文字与框体同底色，按钮整组居中。
- 统一应用内确认、信息、警告和错误弹框为暗色窗口，复用现有主题控件；保留按钮、默认焦点及返回值，长文本可滚动和复制。
- 将两张软件截图前的 AV1/SVT、HDR、LUT/CC 和中间文件说明分别移回相关章节；顶部仅保留简介和 CHANGELOG 指引。
- 在项目约定中固定 README 截图前的内容边界。

## v5.0.52 — 可选 NVEncC 插帧

- 状态条独立显示 NVEncC 版本和检测状态，悬停查看 FRUC/AI；点击仅刷新可选工具。

- 插帧选项显示名称调整：仅 FRUC Vulkan 标注 HDR，NVEncC 两项不再附加 SDR；处理范围与检测规则不变。

- 修复长帮助输出被 64KB 截断导致 FRUC 错误显示不可用；优先识别明确编译标志，并刷新可选工具检测缓存。

- 可选 NVEncC 目录、按需版本/功能缓存、两条 SDR 插帧选项与 AI 质量设置。
- 复用现有二进制管道、音画时间轴、失败/取消清理，保持原编码核心及既有缓存阶段。
- AI 整数倍率、HDR 保留/隔行/高位深 SDR 的明确拦截；已知不支持硬件不开放。
- 同步配置快照、逐文件队列、预设与编码预览；不发布、不修改远端。

## v5.0.51 — HDR预览修复与预览显示统一

- 调色窗口、LUT基础帧及四档图片缩放统一约束偶数宽高，修复HDR预览因奇数尺寸触发zscale采样尺寸错误；不改变正式编码尺寸或色彩路线。
- 颗粒表预览支持无符号64-bit时间戳，跳过零时长事件并保留模型继承，修复随包Netflix表在非零起点预览时报Invalid grain event的问题；倒序、格式错误或缺少有效覆盖仍明确失败。原表及正式编码路线保持。
- 调色窗口确定后，把最后成功预览时刻的原始视频参考帧传回主窗，刷新LUT缩略图；取消或没有成功帧时保留原图。参考帧不含CC或LUT，避免重复套用；按时刻缓存，调参数时复用。
- 参数颗粒与像素颗粒统一显示1/4至4/4及当前强度，Digital Grain和FGSIM保留实际数值/档位；强度百分比不再容易误读为总进度。生成算法、命令与阶段不变。
- 整理当前预览说明及旧HDR限制表述；保留既有编码、硬解回退、硬件缓存及独立AV1不重编码功能。
- 本地完成FFmpeg合成图片尺寸短测、颗粒表数据/时间轴检查及源码差异检查；用户反馈预览显示统一通过。本轮环境无.NET编译器，不将源码检查记为Windows构建或RTX4080编码实测；正式包仍由Windows runner构建。

## v5.0.50 — HDR调色与LUT、SVT AV1输入、界面刷新

- AV1/HEVC NVENC、SVT-AV1和x265在显式选择「保持HDR」时支持LUT和CC；修复NVENC HDR分支跳过LUT及错误旁路提示。HDR CC使用16-bit YUV计算，中性参数直接通过；HDR LUT使用显式矩阵/范围转换和16-bit RGB处理。SDR算法、AUTO和明确转SDR策略保持。
- 调色窗口与LUT四档先执行对应HDR处理，再转SDR供图片显示，并说明显示用途。四档仍只比较LUT，不含CC；新增的是单帧高位深缓存，不增加正式编码阶段或整片媒体文件。源MDCV/CLLI沿用原保留能力，不伪造、不重新测量。
- SVT外部参数颗粒接受AV1输入，不再按格式一律拒绝。使用libdav1d关闭源颗粒合成，只删除颗粒帧side data，避免旧模型烘焙后叠加新模型。硬解请求明确软件回退，GPU滤镜保持；颗粒OFF、专用烘焙及独立不重编码替换不变。
- 修复颗粒区切换编码/软硬后端时的菜单闪烁与强度滑杆白底闪烁；重选相同编码/后端不重复重建控件，菜单编号、默认值及保存选择保持。
- 修复SVT/x265启动或切换时，因无关参数尚未就绪导致HDR提示误显示转SDR。保存Resize后立即刷新Grain Table尺寸筛选、当前选择和HDR提示，无需切换其它控件。
- 修复上一阶段成功后，后续准备或验证异常仍报告exit_code=0的问题；保留原异常并报告非零结果。
- 更新主README、运行包说明、语言提示和发布说明，清除AV1 HDR尚未修复等过时表述；延续临时交付文件排除规则。
- 用户在当前T600笔记本正常使用确认界面防闪烁、SVT AV1源处理，以及HDR+LUT+CC+颗粒组合画面通过。这些反馈不扩展为RTX4080/NVENC或所有组合均已实测。
- 本地完成46模块C#5/.NET Framework4.8参考编译、HDR状态/命令检查、带颗粒AV1解码参照、10-bit渐变与LUT滤镜短测、选择性side data及异常退出检查。Windows runner正式构建结果以发布工作流为准；不新增SVP/FGSIM能力，不扩展动态HDR保留范围。

## v5.0.49 — SVT / x265 默认保留 HDR

- SVT 与 x265 的 AUTO 默认保留 HDR；移除仅因源编码、位深/采样、硬解、帧率、缩放、画幅或静态信息不全而拒绝保留的限制。GUI、CLI、统一/独立队列共用判断，界面提示同步。
- 显式转 SDR 和已知 SDR 调色/LUT、CPU FGSIM shader、OpenSVPFlow 路线仍按实际能力转换或说明冲突；保留既有 FRUC P010 精度校验与失败停止。x264 的 HDR 策略不变。
- HEVC PQ 源已有 MDCV/CLLI 按项传入 SVT mastering-display/content-light 或 x265 master-display/max-cll；分别采用各编码器要求的单位，不编造缺失值。x265 缺少 CLLI 时关闭其默认零值占位。读取不到静态信息继续保留 HDR，不把颜色标签完整等同于所有 metadata 已保留。
- 修复 SVT 参数颗粒中间文件重复继承长源名称导致的 PathTooLongException；内部改用唯一任务目录下的短名，正式输出命名不变。更正颗粒前校验日志，不再声称已核验完整静态 OBU。
- 不增加视频编码或整片媒体文件；沿用 NVENC HDR 修复、颗粒强度优化、不重编码颗粒功能和硬件缓存。共用预览裁剪、最终输出及极深临时目录的长路径边界仍存在，README 已明确。
- Windows/RTX4080 用户正常使用确认 SVT HDR 及路径修复通过；x265 实测输出为 720p Main10、BT.2020/PQ，保留 Display P3、0.0001–1000 cd/m²、MaxCLL 1505/MaxFALL 1012，用户确认画面正常。
- 本地完成 46 模块 C#5/.NET Framework 4.8 参考编译、SVT/x265 策略与命令计划、颗粒阶段/强度回归、源静态值提取和参数合并，以及 x265 四组短片的实际 HEVC SEI/颜色/帧数检查。正式 Windows runner 构建结果以发布工作流为准；上述检查不扩展为 DV/HDR10+ 动态信息或任意组合验证。
- 发布排除规则覆盖本轮临时说明、清单、路径报告及交付ZIP，不混入正式运行包或源码发布包。

## v5.0.48 — AV1 HDR 静态信息保留

- 保留 v5.0.47 的 SVT 参数颗粒、统一默认值和菜单顺序，不改变硬件检测与缓存策略。
- 修正 NVENC AV1 HDR 静态信息保留入口：与帧率处理分开，不再因硬解、遮黑边、缩放、插帧或颗粒选择而跳过；开始读入真实源 metadata，最后封装写入并核对实际 AV1 OBU。
- 源中只有 MDCV 或只有 CLLI 时分别保留，缺少的项不伪造、不因此拒绝普通 HDR 输入；移除仅为元数据读取而设置的源10-bit/4:2:0限制。SVT 原严格读取入口行为保持。
- 复用已有编码、颗粒强度和管道／封装流程，无新增整片媒体中间文件或编码。HDR→SDR不使用此HDR写入；不重编码添加／替换AV1颗粒保持独立。
- 不改已有帧率执行规则；保留此前受控 SOURCE/KEEP 和 MP4 末包时长修复，NVENC HDR ISO 非100%继续原 CFR。
- 本地六组计划对照确认原编码参数不变，覆盖硬解、遮黑边、二者加预设75%、颗粒OFF和数字颗粒；实际回传IVF验证完整／部分／缺失静态metadata的写入、封装及解码画面不变，46模块参考程序集编译通过。这些检查与下述用户实测分开记录；正式Windows runner构建仍以发布工作流结果为准。
- RTX4080 Windows 用户实际验收通过：AV1 HDR＋硬解＋遮黑边＋预设颗粒，追加缩放后同样通过。本条为实际使用反馈，不冒充对全部处理组合或所有元数据逐字节一致的证明。
- 整理README和本轮测试文件清理规则；不再附带逐轮编码测试包。正式运行包仍由Windows runner构建。

## v5.0.47 — SVT 参数颗粒与受限 HDR10 保留

- SVT-AV1 新增 Film Preset / Photon ISO / Grain Table，复用 grav1synth 0.2.2 和颗粒强度处理；关闭 SVT 内部颗粒，避免重复加颗粒。旧像素颗粒模式继续保留。
- 统一默认 AV1 家族及推荐胶片预设；无 NVENC AV1 时使用 SVT，保留已有预设/队列的显式选择，不新增重复硬件检测。
- 全部颗粒菜单按胶片预设、ISO、扫描颗粒、Grain Table、Digital、GPU Film Grain 的相对顺序排列，仅显示各路线已有能力；保留存储编号和默认值。
- SVT 参数颗粒复用一次 CPU 编码，输出 clean MKV 后应用模型并复制封装；音频按输出策略处理一次。保留 NVENC 的既有落盘优化及严格回退条件。
- 修复 SVT 参数颗粒输出重定向在合法路径/引号形式下误报执行边界改变的问题。
- HEVC 探测缺少颜色字段时，使用有界 VUI 证据补全缺失项；不覆盖明确冲突。
- 有条件开放普通 HEVC HDR10 的 SVT 保留：软件解码、源帧率、无额外画面处理，颗粒 OFF 或外部参数模型；核对输入 MDCV/CLLI 和输出实际 metadata OBU，失败停止，不伪造元数据。
- Windows/T600 短测覆盖 HDR10 颗粒 OFF、Film/ISO/Table 100%与50%、MP4、受控变帧率、复制音频、模型失败及应用前取消。运行中取消、任意长片及所有处理组合未据此验证。最后菜单排序已完成本地编译和编号检查，Windows 构建/实际界面仍需发布前确认。
- 不扩大 HLG、DV、HDR10+ 保留范围；源 AV1 重编码参数颗粒暂不开放；独立不重编码功能不变。
- 已知问题：NVENC AV1 HDR 静态信息丢失与固定帧率问题尚未修复，待 RTX 4080 分别定位。HDR ISO 非100%可能使用原整片强度回退，相关中间文件与 seed 行为见 README。

## v5.0.46 — 减少 AV1 重复落盘与启动缓存改进

- 简单、逐行SDR且关闭颗粒／插帧的部分固定节奏MOV／MP4来源，可直接输出AV1容器，省去clean IVF及独立remux；沿用音频、章节及MKV附属流映射策略，复用现有源时钟适配。严格准入，复杂情况保留原路线。
- 同一FFmpeg、简单逐行SDR且关闭颗粒的FRUC路线可直接接AV1编码，省去FFV1中间文件；保留IVF／remux及原有8-bit 4:2:0、毫秒时间基边界，不改变插帧精度策略。
- grav1synth 0.2.2、逐行SDR、无插帧的普通编码中，Photon ISO低于100%强度可从实际clean码流的小前缀取得静态模型，缩放后整片只apply一次，减少整片grain IVF、inspect及第二次apply。模型／上下文不符合要求时，在整片apply前选择原路线；取消直接停止。
- ISO日志明确区分编码／封装路线与颗粒元数据路线，说明模型检查前阶段总数暂定，避免将动态阶段数变化误认为重复处理。
- 主文件列表长文件名按实际列宽中间省略，保留开头及更多末尾文字，便于辨认后缀／版本号；完整名称、路径、排序依据和悬停内容不变。浅色／暗色均支持。
- 启动成功日志只显示显卡名称，移除不完整的AV1／HEVC标记；能力状态和失败诊断保留。
- 普通FGS EXE替换不再使两层原生能力缓存失效；改用独立检测规则版本，并严格兼容当前有效旧启动缓存。环境、工具／DLL／插件、相关策略变化、手动强制检测及失败重试保持；成功缓存确认后不重复检测。
- GUI与CLI继续共享处理核心；未新增硬件探测，未改其它编码路线、HDR元数据或提前清理策略。不为统一流程扩大优化范围。

### 验证范围

- RTX4080 Windows六组4秒720p实际核心旧／新对照通过，覆盖MP4／MKV、整数／分数帧率和两组ISO／强度／chroma设置；预期整片中间文件减少，新旧画面／音频哈希、ISO完整表、包时间轴通过。
- 正式共享准备入口、CUDA硬解选择与正式执行器三组通过，登记临时文件清理完成。新旧包PTS／duration最大差值0；源音频在MKV约0.333ms量化偏差，不能称相对源零偏差。
- 本地53项处理／文件名检查及29项隔离缓存检查通过；缓存检查使用模拟环境和检测结果，文件名检查使用模拟字符宽度。参考程序集编译及Framework API审计通过；正式成品仍由Windows runner构建与审计。
- UI／缓存逻辑检查不替代所有Windows字体／DPI／注册表环境；短样本结果不扩张为所有GUI交互、多轨附件、HDR／VFR／SVP、混合显卡及长片持续资源行为全部验收。
- 短片ISO方案有固定准备成本，本轮部分4秒样本稍慢；不承诺所有片长提速，不推导未经实测的百分比。

### 保留边界与已知事项

- 直接容器／直接FRUC目前仅对通过既有MOV固定时间表检查的简单来源启用；许多带重排／编辑时间表的文件及MKV来源继续旧路线。
- 完整路径悬停提示此前偶发不显示的问题，本版不宣称修复；中间省略不改动提示来源。
- AV1 NVENC的MDCV／CLLI元数据问题仍为独立遗留项；HDR、高位深、SVP等精度与兼容性策略未因此整体调整。

## v5.0.45 — Vulkan 显卡绑定与能力区精简

- 修正混合显卡环境中的 Vulkan 设备选择：复用现有硬件检测得到的 NVIDIA 显卡名称，避免把 Vulkan 设备 0 误认为 NVENC/CUDA 的设备 0。覆盖 Resize、扫描颗粒、HDR Tonemap、Vulkan 反交错、FRUC、FGSIM、相关预览与能力检查。
- 移除 FGSIM 验证失败后尝试设备 0 的路径；指定显卡初始化失败时不转用核显。原有明确的软件处理回退策略保留，设备选择本身不增加探测进程。
- 相关缓存按所选显卡／新策略区分，避免沿用其他显卡的验证结果；首次更新允许刷新一次。任务日志增加请求使用的 Vulkan 显卡名称。
- 精简底部能力区，以分隔符区分 NVENC、插帧组件和特殊 SVT 构建；不显示分类标题。保留 H.264、HEVC、AV1、AV1-UHQ、FRUC、SVP-GPU、SVT-AV1，依赖说明通过悬停查看；去掉 x264 与 High10 状态项。
- 删除启动时的五项 x264 能力测试及相关缓存字段、界面／预设限制；CPU 编码选项不再由硬件能力缓存禁用。高级 High10 选项与执行前校验保留，配置捕获不再因旧能力结果静默关闭该选项。
- 恢复已确认的前处理两页界面（滤波／缩放）、加宽尺寸、统一灰色说明及分页面恢复默认值；修正发布准备时遗漏 UI 补丁的基线问题。
- 主窗口以默认尺寸为最小尺寸，仅允许放大；恢复之前保存的较小窗口时自动提升至此下限。撤销为启动水平滚动条新增的延迟列宽校正及强制宽度刷新，避免白条先出现再消失。Windows 外观待实机确认。
- 本轮不改变缩放算法、颗粒强度、像素格式、编码质量参数或时间戳处理。同步保留 Windows 构建清单的 QueueHistory 修复，防止发布构建缺少队列记录模块。

### 验证范围

- 使用微软 .NET Framework 4.8 参考程序集完成编译；28 项实际参数构造／设备策略检查与 Framework API 审计通过。
- T600 Windows 返回日志确认 HEVC NVENC、x264 的 Vulkan 处理均选中 NVIDIA T600 Laptop GPU，两个 30 秒任务各完成 721 帧并正常退出。
- 上述日志不能证明像素无异常；原有闪烁问题的全部组合尚未完成画面回归，不作“所有闪烁已消除”的承诺。RTX 4080 的本轮回归待实机确认。

### 已知待处理项

- 文件列表的完整路径悬停提示仍偶发不显示。
- AV1 NVENC 的 MDCV／CLLI 元数据缺失仍属独立遗留项，本轮未修改。

## v5.0.44 — 队列显示与完成记录

- 修复长时间重负载后恢复／切回主窗口时，文件列表可能黑屏、需鼠标划过才显示或行位置错位的问题；保留队列内容与正常滚动位置。
- 新增全队列耗时，从点击开始计入准备、文件切换与收尾，完成或取消后保留结果；日志区分末项耗时与全队列总耗时。
- 文件列表下新增默认关闭的“队列完成后显示详细记录”。记录输入／输出、状态、处理项目、实际执行阶段、每项完成时间与耗时，并汇总全队列耗时、文件统计及成功输出总大小。统一模式流程集中在末尾，相同流程合并；独立模式逐项显示。主动取消不弹窗。
- 完成记录采用默认 16:9 的主题窗口，无原生亮色文本边框及滚动条；用色阶、分段和留白区分信息，支持滚轮／键盘浏览及全文复制。删除实时编码监控底部摘要行并均衡间距。
- 修复独立配置下非 AV1 素材仍可选择“AV1 不重编码”的入口问题。只有当前单选且已确认 AV1 时提供该选项；切换文件及恢复配置同步检查，沿用启动前校验，不新增硬件检测或媒体探测。
- 本轮用户已验收重负载恢复显示、完成记录排版及 AV1 入口修正；28 项记录／资格逻辑检查、深浅主题富文本数据检查、Framework 编译与 API 审计通过。验证结论限于已测组合。

### 已知待处理项

- 文件列表的完整路径悬停提示仍偶发不显示，本版不宣称已解决。
- AV1 NVENC 的 MDCV／CLLI 元数据缺失仍属独立遗留项，本轮未扩大修改范围。

## v5.0.43 — Resize 画面缩放

- 新增 Vulkan/libplacebo Lanczos 画面缩放，支持 720p、1080p、1440p、2160p 与自定义尺寸，默认关闭；保持显示宽高比默认开启，支持 SAR 与偶数对齐。
- Resize 接入六条主编码路线、统一/独立配置、简单/完整预设、编码预览及四档颗粒预览；旧预设未记录 Resize 时自动关闭。
- 画幅实际裁剪先于缩放，新增颗粒在最终尺寸下生成；自动码率、字幕布局及颗粒缓冲区同步使用输出尺寸，文件名增加 _RS宽x高。
- 前处理窗口分为「滤波／缩放」两页，说明文字配色统一，各页独立恢复默认值；修正窄窗口右侧控件与底部按钮遮挡，保留窗口尺寸位置记忆。
- 不支持硬件 AV1 时，用户主动选择 AV1 自动启用 CPU·SVT；启动时的硬件回退策略保留，复用已有硬件能力缓存，不增加检测。
- 输出帧率默认「保持原帧率」，已有预设继续按记录恢复；反交错和插帧原有帧率约束不变。
- Windows 本机构建与 Framework API 审计通过，10 组尺寸／帧数／时间戳及 HEVC PQ/HLG 10-bit 标签检查通过，用户人工验收通过。Resize 关闭时 24 组编码计划与原基线一致；验证结论限于已测组合。
- 保留现有 HDR、硬解和插帧处理架构；AV1 NVENC MDCV/CLLI 元数据缺失仍为独立遗留项，本版未修改。

## v5.0.42 — 前处理框架与 CPU Bilateral

- 新增「前处理」设置窗口，首项为 CPU Bilateral 双边滤波；默认关闭，启用默认参数为 sigmaS=3、sigmaR=0.05、planes=1。
- 前处理支持参数持久化、统一/独立配置、逐任务快照及简单/完整预设；旧配置与旧预设按关闭状态兼容。
- Bilateral 接入现有六条编码路线、编码预览与颗粒四档对照，位于调色、LUT 和新增颗粒之前；沿用现有软硬件帧转换及编码器输出格式。
- 编码区顶部新增全宽前处理按钮，启用时显示 [bilateral]；字幕移至画幅选项前方，编码设置整体下移一行。
- 设置窗沿用深色主题，支持确认/取消、恢复默认值及窗口位置大小记忆；运行前按实际 FFmpeg 检查 CPU 10-bit bilateral 支持。
- Windows 构建、Framework API 审计与 303 项自动检查通过；修正测试控件后 UI 自动回归通过，用户人工验收通过。验证结论限于已测组合。

## v5.0.41 — 烘焙自动码率显示

- AV1 颗粒烘焙窗口在自动模式显示实际计算的目标码率，随所选烘焙编码器更新，不再灰显固定的 16000 占位值。
- 明确自动码率使用源视频帧率和普通档；多文件目标不同时显示范围，数字框显示最低值。
- 自动／手动切换保留手动输入；编码参数及其他处理流程不变。
- 烘焙码率显示及切换已由用户人工测试通过。

## v5.0.40 — AV1颗粒强度加速与预览补齐

- 加速 AV1 非100%颗粒强度：外部 Grain Table 与14种内置胶片预设先缩放原始表，再一次写入颗粒，省去强度调整专用的整段模型提取和第二次视频流重写。普通编码与不重编码添加/替换共用；100%和ISO原路径保留。
- AV1胶片预设、ISO、Grain Table四档预览支持H.264、HEVC等非AV1片源：准确截取最多40帧转为一段临时AV1，四档共用，优先复用已有NVENC能力，无AV1硬编码时使用软件转换。
- 内置预设与外部表四档预览直接读取原表，省去模型提取；保留完整事件时间轴和末段延续。
- 百分比颗粒强度统一15%起、5%步进，四档对比统一15% / 40% / 70% / 100%，预览选择与主界面数值一致；FGSIM保留原命名档位。
- 恢复编码方式下拉框中遗漏的“AV1不重编码 · 添加/替换胶片颗粒”入口，并支持切回普通编码。
- 内置预设数据与grav1synth v0.2.2对应；14种模型的实际应用一致性及优化后应用/解码已测试。未改变预设约10秒后沿用最后模型、随机种子继续递增的设计。

## v5.0.39 — 实时编码监控

- 任务日志区新增实时编码监控，左侧保留日志，右侧显示编码统计与绿色码率曲线。
- 显示 CQ/CRF/VBR、反馈 Q、FPS、Speed、ETA、视频位置、编码输出大小、总耗时及颗粒/LUT/插帧/HDR 策略摘要。
- 区间码率按精确输出字节与视频时间增量计算，曲线保留最近 240 个样本；显示平均及峰值，UI 最多每 500ms 重绘一次。
- AV1 写入颗粒、封装及任务完成后保留编码阶段曲线与统计，避免混入封装速度；修正阶段提示停留在准备中及精度混采导致统计清空的问题。
- 精简重复速度显示，隐藏日志滚动条，调整左右布局及框内码率刻度；完整日志和复制入口保留。
- 编码参数与颗粒处理链保持不变。

## v5.0.38 — 颗粒生成器入口与文档修正

- README 免费 Grain Plate 素材增加 Film Grain Generator 项目入口，可生成自己喜欢的颗粒效果文件。
- 主界面扫描颗粒强度下方新增生成器推荐提示，仅项目名称为超链接；文字沿用浅色／暗色主题的信息配色。
- 配置页 grav1synth 新增 [?] 链接，打开本项目使用的 grav1synth 项目主页。
- 修复 README 中 FRUC auto 策略说明与分割线之间缺少空行造成的字号异常。

## v5.0.37 — 扫描颗粒精简与预览修复

- 扫描颗粒直接使用所选 MOV，移除原尺寸和 1080p HEVC 无损缓存的生成、完整度扫描及自动选用；已有缓存文件不自动删除。
- 颗粒尺寸与合成画面一致时跳过 Vulkan 缩放，尺寸不同或探测失败时保留原流程，继续兼容外部 MOV。
- 修复像素颗粒四档预览在部分选点黑屏：从原视频准确解码选定时间点，并将临时无损片段的时间戳归零。
- 扫描颗粒强度改为 10%–100%、5% 步进，25% / 50% / 75% / 100% 四档均可准确应用。

## v5.0.36 — GPU 硬件解码与队列操作

- 主界面新增 GPU 硬件解码总开关，默认关闭；设置贯通 INI、简单/完整预设和逐文件快照。根据实际阶段接入 FFmpeg CUDA/D3D11VA 或 BestSource，首帧探测失败时记录原因并软解回退，硬解启用输出加 `_HWD`。
- 保留现有系统内存滤镜链；中间文件、旁路音频/字幕、不重编码不强制硬解，AV1 已有颗粒烘焙继续使用 libdav1d。硬解收益取决于素材与流程，本轮实测未见提速，默认继续关闭。
- 双击文件复用右键重置状态；新增重置按钮，一次将所有队列文件恢复为等待，保留配置与已有输出。运行任务期间不允许重置。
- 双击文件名、大小、状态列标题，循环切换升序、降序与原始加入顺序；切换列从升序开始。大小按真实字节数比较，同值保持加入顺序；标题箭头指示当前排序，运行任务期间不调整顺序。
- 多引擎并行、CQ 模式、GPU 硬件解码同排对齐；预设下拉框与上方 AV1 烘焙同宽，其左侧重置按钮与清空同尺寸、同位置。

## v5.0.35 — 高级设置精简与说明样式

- 移除 SVT-AV1 高级设置中与主界面重复的目标质量、码率模式和自动质量入口，主界面继续统一控制；保留方案切换的原初始化规则。
- 参数区改为无边框、无滚动条的主题文本，增加“实际编码参数”标题；正文采用与其它说明一致的弱化配色，保留方案及 Grain 联动。
- 整合高级设置与 AV1 独立弹窗共用同一实现；同步弱化“其它”页说明文字颜色。

## v5.0.34 — OpenSVPFlow 实验性高速分析与取消修复

- 高级 → 插帧新增高速分析（Analyse exact=false）与精简 Super（lean=true）开关，默认均关闭；关闭高速会清除并禁用精简。
- 新项贯通 INI、完整预设、逐文件配置、状态快照、共享 vspipe 参数与实际 Python 参数构造；恢复本页默认返回精确分析。
- 默认参数字符串保持原样；实验模式探测插件能力并提示不支持情况，不锁定固定 nightly。日志显示实际 exact / lean 及三个插件参数字符串。
- 取消操作仅发出信号，由执行线程终止 vspipe / FFmpeg 整棵进程树；退出轮询、日志 EOF 与管道复制收尾均避免无限等待，防止残留进程使任务卡在取消中。

## v5.0.33 — 界面首帧与长任务刷新优化

- 日志与处理进度每 100 毫秒合并刷新，过滤 FFmpeg/vspipe 重复进度文本；限制可见缓冲并分段裁剪，完整磁盘日志继续保留，减少长任务中的界面刷新负担。
- 任务栏相同状态和进度不重复调用 Shell；保留队列重置及现有编码流程。
- 语言选择提供自动、中文、English 三档。新配置默认跟随系统显示语言，已有手动选择保留，重启生效；中文日志采用 Microsoft YaHei UI 9 pt，英文保留 Consolas 9 pt。
- LUT 图库在显示前完成主题、尺寸恢复和首批加载，上下控件区合成绘制并使用实色背景，消除首次显示时的白底、白边及短暂透底。
- 主界面首屏临时启用子窗口合成，绘制完成后恢复常规刷新，消除控件逐块白闪；不增加固定延时或 Splash。

## v5.0.32 — 队列重置与任务栏进度

- 文件列表右键新增“重置状态”，支持单选、多选以及统一/独立配置模式；空闲时将所选文件恢复为“等待”，可再次开始处理，保留其它配置及已有输出。
- 任务栏图标同步主界面处理进度，多文件显示现有队列总进度；无明确百分比时显示滚动动画，完成、失败或取消后清除。
- 任务栏进度在窗口重建或 Explorer 重启后恢复，Shell 接口异常不影响媒体处理。

## v5.0.31 — LUT 图库与帮助链接

- LUT 图库固定模式延后至布局稳定后验证容量；修复短暂布局、最小化及窗口边框差异导致固定状态丢失的问题，保存内容区域尺寸并兼容旧尺寸。
- 收藏或取消收藏保留当前目录、搜索和页码；收藏末页清空后退至最后有效页。收藏星标改为黄色实心星，深浅主题切换时保持。
- 目录下拉弹出列表及原生滚动条补齐暗色适配，沿用现有边框、箭头与文字绘制。
- 主界面右下角版本号链接项目 GitHub 主页；配置页主 FFmpeg、特殊版 FFmpeg 路径旁新增 [?] 推荐下载链接及网址提示。

## v5.0.30 — 队列可靠性、续跑与能力检测

- 批量队列媒体信息改为串行去重读取，快速切换、多选及开始前检查复用有效结果，避免缺少源帧率或 Media probe not ready。
- 独立模式首次选中未设置文件时沿用当前流程；返回已设置文件时恢复自身配置，保留字幕绑定、预设及共用预览范围。
- 再次开始跳过当前列表的已完成项；移除失败项后从剩余未完成项继续。高级 → 其它新增“跳过队列中失败的文件”，默认关闭；开启后遇错继续，取消仍停止，最终保留失败汇总。
- 能力检测及特殊版 FFmpeg 配置检查新增 SVT-AV1-HDR；状态栏显示完整 FFmpeg 版本标识，检测结果复用缓存。
- 修复 AV1 颗粒百分比处理中 inspect 短无效色度零系数的回读兼容问题，保留有效 AR 与 100% 原路线。

## v5.0.29 — 剪切输入音画同步与共享时间轴

- 修正剪切输入在普通 CPU 单遍、开启颗粒时跳过共享时间轴准备的问题；覆盖本轮验收的 SVT、Plate、电影帧率等组合。
- 普通 SDR 的 CPU / NVENC 时间轴绑定集中到共同任务准备入口，重复绑定会跳过；AV1 最终封装及 TS 的 OpenSVPFlow 路线复用共享补偿，保留原始音画偏移。
- 时间轴专用探测在同一任务内按文件身份复用，日志记录原始起点、补偿来源与实际探测/复用次数；不增加整片重封装、转码或重复视频预处理。
- 保留合法音频提前与非零起点；不将负延迟直接视为损坏，也不自动裁掉开头音频。时间轴异常不在已验证范围内时仍需保留素材和日志检查。

## v5.0.28 — CPU 三线与统一高级设置

- 用户预设整理至 Presets\User；旧目录按完整目录迁移，ID与快捷绑定保留；两处已有数据或旧预设损坏时停止并提示，不覆盖。

- 编码选择统一为 AV1 / HEVC / H264，CPU 开关分别使用 SVT-AV1-HDR / x265 / x264；SVT、x265 支持 VBR / CRF 与数字、FGSIM、真实扫描颗粒烘焙。
- 完整高级设置按 AV1、HEVC、H264 分页，包含各自硬件与软件选项；速度／质量旁小按钮只打开当前编码方式的小窗，两入口共用设置与校验，音频单独成页。
- SVT / x265 / x264 的 Grain 调优可独立选择自动、开启、关闭，支持不添加新颗粒而针对源视频颗粒调优。
- SVT 新增 FGS 推荐 / HandBrake 调教；主动切换填入参考 preset / RF，随后仍可修改，底层参数只读显示。HandBrake 的10秒 GOP按输出帧率换算。
- 新增 x265 实验性 Threaded ME，默认关闭；要求 CRF 且至少32个逻辑处理器，不满足时明确停止。
- 新设置复用逐文件配置及冻结任务快照；完整预设保存高级调校，简单预设保留目标未包含的高级值。继续复用硬件能力缓存。
- SVT 要求支持 HDR 分支参数的 FFmpeg，执行前真实编码验证，不静默换编码器。新增 SVT / x265 路线支持 SDR / HDR 转 SDR，HDR 保留尚未开放；既有 GPU P010 HDR FRUC 路线不变。

## v5.0.27 — HDR FRUC 与独立文件批量配置

- 独立模式支持 Shift/Ctrl 多选，批量应用预设及粘贴配置；分别保留简单预设未包含的高级设置和目标字幕绑定，整批校验后提交，复制／保存预设仍要求单一来源。
- AV1 / HEVC 的 HDR 保留路线接入 P010 Vulkan FRUC，首次使用以真实插值帧的 10bit 色阶样本验证所选构建，失败停止而不降为 8bit。
- AV1 插帧中间文件使用 FFV1 10bit；最终 HDR 校验同时检查位深和色彩标记。SDR 与 OpenSVPFlow 既有行为保留。
- 此轮不承诺静态母版/CLL 或动态 HDR 元数据完整透传；已验证范围为 P010 精度、色彩信号及受测实际素材，不扩展为全部参数组合或画质无损保证。

- 修正主窗口 HDR 状态行仍将 FRUC 保留判为不支持或显示插帧绕过的问题。
- 更新 README 的 H.264 NVENC 颗粒路线、Grain Table 强度、HEVC SFE 和自动码率表。

## v5.0.26 — 预设栏布局与暗色控件修正

- 预设管理移到选择器之前；独立配置左对齐添加文件，管理按钮与移除所选同位置同尺寸，下拉框跨越清空至 AV1 烘焙的实际范围。
- 修复暗色勾选框自绘间距与自动尺寸不一致导致文字换行、错位的问题；自动单行文字按相同字体和间距测量。
- 保存预设的用途说明复用暗色边框容器，修复白色原生边框并让标题靠近输入区域。

## v5.0.25 — 预设配置系统

- 新增预设配置系统：支持简单／完整预设、新建、应用、更新保存、另存为、名称与用途说明、导入／导出和删除。
- 主界面新增预设选择器与管理器；右键提供五个可替换快捷位置，稳定 ID 绑定在重命名后继续有效，删除预设同步清除绑定。
- 预设复用统一设置、逐文件配置和冻结任务快照，保存自动／手动状态；简单预设未包含的高级参数保持目标当前值，不覆盖本机工具路径、资源库根目录、界面偏好和共用预览设置。
- 队列右键支持从统一设置或独立文件保存预设、打开管理器，以及独立文件间完整配置复制／粘贴；具体字幕绑定继续属于目标视频。
- 独立 JSON 文件带格式版本及字段白名单，采用临时写入后替换；支持可迁移资源引用、缺失资源重新定位和应用前缓存硬件能力校验。
- 管理器详情按生效流程显示，关闭项隐藏备用参数；快捷提示精简且保持菜单打开、不抢焦点；详情边框和滚动条适配深浅主题。
- 修复颗粒与调色状态副本不一致、数字颗粒说明截断，以及暗色控件启用／禁用时的文字布局变化和下拉框白色内边框。
- 五份随附初始预设使用发布白名单；用户预设及快捷绑定独立保存在本机，升级不覆盖用户修改。

## v5.0.24 — 暗色控件绘制与硬件提示修复

- 修复路径等单行输入框在鼠标悬停时边框反复闪烁；保留原生输入、选择、光标和布局尺寸。
- 改进暗色下拉框的边框及箭头绘制，减少鼠标滑过时的闪烁，保留展开、选值、可编辑内容和缩放处理。
- 统一数字输入框的暗色边框、悬停与焦点配色；上下箭头采用对称像素绘制和缓冲显示，消除箭头闪烁及编辑区与按钮之间的亮线。
- 恢复底部硬件能力标签的悬停提示，提示继续适配深浅主题。
- 选择不可用的 FRUC Vulkan 时仅显示简明原因并恢复原选项；完整检测信息保留在诊断日志。

## v5.0.23 — 发布打包修复与运行包精简

- 修复 Windows runner 临时目录短路径与长路径混用导致运行包 ZIP 清单核对失败的问题；按目录层级生成相对路径，并在失败时显示具体文件差异。
- 正式 Stable 改为精简便携运行包，保留程序、默认配置、语言文件和运行资源，不再附带 dotnet 源码、Legacy 历史实现、项目截图及开发发布文件。
- 本地发布构建同时生成 Source 源码包及 SHA256，与 Stable 使用同一次已提交源码归档；源码包记录版本、commit 和对应运行 EXE 的 SHA256。
- 发布运行包清空默认配置中的本机工具、颗粒和 LUT 路径，首次运行按提示指定或安装依赖；开发目录中的默认配置保持原样。
- GitHub Release 仅自动发布 Stable 运行包及其 SHA256；Source 保留在本地输出和工作流 Artifact 中，编码功能和参数保持不变。

## v5.0.22 — 运行包与源码包分离

- 正式 Stable 改为精简便携运行包，保留程序、默认配置、语言文件和运行资源，不再附带 dotnet 源码、Legacy 历史实现、项目截图及开发发布文件。
- 本地发布构建同时生成 Source 源码包及 SHA256，与 Stable 使用同一次已提交源码归档；源码包记录版本、commit 和对应运行 EXE 的 SHA256。
- 发布运行包清空默认配置中的本机工具、颗粒和 LUT 路径，首次运行按提示指定或安装依赖；开发目录中的默认配置保持原样。
- GitHub Release 仅自动发布 Stable 运行包及其 SHA256；Source 保留在本地输出和工作流 Artifact 中，编码功能和参数保持不变。

## v5.0.21 — 高级设置提示定位

- 修复 H.264 / HEVC Lookahead 及 OpenSVPFlow 调教预设的长提示偏离鼠标问题；按指针所在显示器工作区定位，靠边时调整位置。
- 识别 WinForms 原生提示窗口类名，保留深浅主题与长文本换行。

## v5.0.20 — NVENC CQ 与主题提示

- AV1、HEVC、H.264 NVENC 新增通用 CQ 目标质量模式，与原有 VBR 并列选择；x264 和 AV1 不重编码路线保持原有行为。
- CQ 复用现有“自动”复选框，直接显示各编码器的推荐数值；支持七个数值预置及手动小数输入，自动与手动值、VBR 与 CQ 设置分别保留。
- 高级页新增各编码器独立的 CQ 最高码率，默认启用，可输入修改或关闭；复杂场景达到上限时可能无法维持目标质量。
- CQ 设置完整进入统一／逐文件配置、冻结任务、输出命名和日志；旧配置缺少新字段时继续使用 VBR。
- 应用工具提示统一跟随深浅主题，长文本限宽换行；覆盖主窗口、设置、字幕、LUT 图库、资源监控、工具栏与文件列表。
- 修复 H.264 / HEVC Lookahead 及 OpenSVPFlow 调教预设的长提示偏离鼠标问题；按指针所在显示器工作区定位，靠边时调整位置。

## v5.0.19 — 文件独立配置与队列状态

- 新增文件独立配置：勾选“独立配置”后，复用主界面和高级窗口编辑每个文件；切换文件保留设置，切回统一模式不删除已有独立配置。
- 开始时冻结本轮各文件参数，按列表顺序逐项执行；统一与独立模式共用现有任务准备和执行流程。
- 文件列表增加状态列，执行时自动选中并显示当前文件，正确区分结束、失败、取消和未执行。
- 预览编码开关、起始时间和持续秒数保持主窗口共用，文件或模式切换不再恢复旧值。
- 修复双显卡环境下 FGSIM 固定使用 Vulkan 设备 0 可能输出黑帧的问题；按名称优先选择 NVIDIA，并以实际 shader 像素预检验证设备。
- 移除 FGSIM 与 HEVC／H.264 NVENC 专用 CQ／QP 联动，统一使用正常自动或手动 VBR；保留颗粒算法与原有强度。

## v5.0.18 — 高级编码分页与独立 AQ 设置

- 高级编码拆分为 AV1 / HEVC、H.264 / x264 两页，各编码器按上下区域排列，增加所属标题与细分隔线。
- HEVC 与 H.264 NVENC 的 Spatial AQ、Temporal AQ 同行排列，分别设置、分别保存，并各自按实际编码器能力启用。
- 旧共享 AQ 配置作为两条编码线各自的初始值；已有独立值优先，后续修改互不覆盖，保留 AV1 原有设置，x264 不使用 NVENC AQ 参数。
- 各页恢复默认值仅重置当前页；音频继续四线共用并明确标注。高级窗口缩短，保留无滚动布局。
- 高级按钮与速度快捷入口定位当前编码器所属页，插帧与 HDR 快捷入口同步适配新页码。

## v5.0.17 — 任务生命周期与 AV1 颗粒烘焙修复

- 修复任务状态通知期间取消后仍可能启动编码的问题；队列切换同样复核取消与关闭状态。
- 最终提交前后核对输出文件存在且非空，避免缺失输出被当作成功；清理仅针对任务拥有的临时文件，不再按宽泛通配符删除其他任务的多遍日志。
- 修复独立 AV1 颗粒烘焙输出为 x264 / H.264 NVENC 时，已知 limited/full 范围可能丢失的问题；在同一次编码输出中显式写入 H.264 SPS，不增加视频编码遍数，保留严格色彩校验。
- 高级设置分别按可用 NVENC 编码器的 Spatial AQ / Temporal AQ 能力启用控件；补充默认值、适用条件与 x264 不受影响的说明。
- 澄清 Lookahead 是请求深度，具体支持取决于编码器、B 帧组合与运行环境；保留 32 选项，不将 27 当作 RTX 4080 固定硬件上限。
- 修复构建审核在含中文、单引号及方括号等路径下的通配符误解析，完善执行参数、工作目录和退出状态日志。

## v5.0.16 — H.264 NVENC 独立编码与四线流程优化

- 新增与 AV1、HEVC、x264 同级的 H.264 NVENC 主编码线，复用 HEVC 的调色、LUT、颗粒、字幕、画幅、反交错、插帧和音频处理流程。输出 High / 4:2:0 / 8-bit，HDR AUTO 转为 SDR。
- 移除“同时生成 H.264 上传版”及附加副本路线。已有 AV1 的独立颗粒烘焙工具继续保留。
- H.264 / HEVC 可分别设置 Multipass、B 帧、B 参考帧与 Lookahead；按各自实测能力验证。FGS 推荐提示列出具体值和适用条件，高级设置扩大并整理说明位置。
- 新增 HEVC SFE 多引擎分帧编码，默认关闭；独立检测 HEVC 能力并预检，关闭时明确禁用已支持的隐式 SFE。H.264 不支持此选项。
- 扩展符合条件的 HDR→SDR 合并流程，减少中间视频；x264 插帧多遍共享一次完整渲染缓存，避免重复插帧、LUT、颗粒和字幕处理。
- 修复 HDR→SDR→OpenSVPFlow 使用中间视频时间线导致的音画偏移；保留原片音频和视频起点，保持有理数输出帧率。
- 四线统一使用安全相对字幕文件名，修复路径含中文、单引号等字符时的字幕滤镜解析失败。
- 修复硬件信息尚未加载时 SFE 提示引发的启动异常；整理构建检查，清除开发交付入口。

## v5.0.15 — HEVC HDR 合并编码

- 逐行、关闭颗粒和插帧的 HEVC HDR→SDR 任务，合并 HDR 转换、调色、LUT 与最终编码，省去独立 HDR 中间视频及其读写和解码。
- 保持原有转换算法、LUT 强度、画幅、字幕和音频时间线。Hable 继续优先采用 Vulkan/libplacebo，实际能力检测失败时回退 CPU；手选其它算法保持原值。
- 合并路径按已检测显卡名称选择 Vulkan 设备，避免多显卡机器上 Vulkan 与 CUDA 序号不同。
- 颗粒、插帧、隔行、HDR 保留及已有主输出复用等组合沿用原处理路径；预览编码复用相同任务实现。

## v5.0.14 — LUT 强度优化与视频对照

- LUT 100%直接使用结果；普通3D CUBE的25%/50%/75%预先生成降强度临时LUT，减少逐帧分流与混合，不修改原文件或增加视频中间文件。1D＋3D组合LUT保留原混合方式，并在主界面即时提示。
- 主界面LUT小图增加1像素灰框与居中目录名称，随强度更新；滑杆与百分比整体居中，新增0%关闭LUT效果，正式任务跳过LUT处理。
- LUT四档对照使用实际视频随机取帧，可通过时间轴或精确时间重新生成，默认全图显示。确认档位后，该原始帧作为主窗口临时参考图；切换强度、最近使用、我的最爱或从图库选取其他LUT返回均沿用，再次确认对照帧才替换，关闭主窗口后清理。
- Digital Grain、扫描颗粒与FGSIM移除额外相对强度，直接调整各自原有参数，预览使用真实强度；旧像素相对强度配置不再触发混合支路。
- Digital Grain保留0.01步进及原强度参考；扫描颗粒改为10%–100%十档；FGSIM提供Light 0.10、Normal 0.15、Medium 0.20、Heavy 0.30四档，默认Medium。
- AV1内置预设、ISO、TBL保留10%–100%十档强度，非100%显示就地性能提示。

## v5.0.13 — CPU 监控修正与任务耗时

- CPU 监控优先采用与任务管理器对应的 Processor Utility 统计口径，修正原时间占用口径在部分系统上明显偏低的问题；保留不可用时的回退。
- OpenSVPFlow 调校预设 weak 中文显示为“低伪影优先”，补充效果取舍说明；底层参数保持 weak。
- FRUC 光流网格 AUTO 改为选择设备支持的最大网格；补齐支持集合识别、选项过滤和实际选值日志，手动网格保持原值。
- 默认反交错算法改为 BWDIF CUDA，Vulkan 和 W3FDIF 仍可手选。对于无需 HDR→SDR 的 HEVC Grain Plate / FGSIM 组合，CUDA 可避免 Vulkan 路径的独立反交错中间文件。
- 每项任务结束显示总耗时，涵盖任务准备、I/O、所有处理阶段、验证及清理；失败或取消同样显示。队列按项独立统计，不计排队等待。

## v5.0.12 — 系统资源监控与颗粒预览改进

- 主界面新增 CPU、GPU、物理内存和专用显存监控；条形内居中显示数值，适配浅色、暗色及跟随系统主题。
- GPU 优先采用所监控显卡的 Windows 最忙引擎占用；悬停显示设备与统计来源，不可用时明确标识 NVML 回退。
- 资源采集后台运行，最小化时降低频率，不阻塞首次显示或触发硬件能力重复检测。
- 颗粒四档预览按当前界面语言分别显示；打开后自动随机选点并生成预览，信息区显示生成进度与实际关键帧起始时间。
- 插帧高级设置中的常用标签和明确的选项名称中文化，保留 Still / Peel 等插件专用术语及原始参数值。
- 取消 OpenSVPFlow 新选项对固定 nightly DLL 哈希的限制，允许自行升级插件；保留文件缺失、实际加载及参数不兼容错误提示。

## v5.0.11 — LUT 图库固定与滚轮翻页

- LUT 图库新增“固定界面”：完整显示每页 24 张卡片后，可固定窗口大小并隐藏滚动条；取消后恢复缩放和普通滚动。
- 固定状态下，鼠标位于缩略图区域时可滚轮循环翻页；上页／下页按钮同步支持首尾循环。
- 合并快速连续滚轮事件，避免一次滑动跳过多页；搜索框、文件夹及页码控件区域保留原滚轮行为。
- 保存图库固定状态和窗口大小；恢复时若可用空间不足，自动恢复可缩放与普通滚动，避免卡片被裁切。
- 保留现有图库筛选、收藏、最近使用、预览更新与主题行为；编码参数、编码核心、依赖及输出质量不变。

## v5.0.10 — 启动缓存与界面响应优化

- 新增跨进程硬件能力缓存：首次检测建立缓存，后续有效命中时直接恢复能力和界面状态，减少启动后的闪烁与重复检测。
- 根据驱动、工具与相关参数变化局部刷新能力；保留失败重试、手动刷新和执行前检查。
- 颗粒表、胶片与 LUT 列表按实际使用加载并复用缓存，保留手动刷新。
- 减少编码区域构建时的重复布局，以及跟随系统主题时的重复刷新。
- 左下角显示完整显卡名称；提高暗色复选框背景与勾选标记的对比度。
- 保留窗口状态、主题、单实例、启动文件与关闭清理行为；编码参数、颗粒／HDR 策略、依赖及输出质量不变。

## v5.0.09 — 减少重复硬件检测与输入选区修复

- 路径配置与高级设置确认时，仅在影响能力的工具或参数实际变化后刷新检测；无修改确认及无关设置修改不再重复检测。
- 复用本次进程中的 Native 与 FRUC 能力结果，相关工具、依赖或 FRUC 参数变化时按组刷新；保留启动检测及 FRUC 状态栏手动强制刷新。
- 合并相同检测请求，避免连续操作重复启动；配置变化时处理最新请求，并防止旧检测回调覆盖新状态。
- 修复 FRUC 首次预检缓存未命中时的空引用，保留失败后的重试及三条编码线的执行前检查。
- 修复可编辑下拉框回填数值后残留文字选区高亮的问题，保留有焦点时的输入、选字及下拉交互。
- 编码参数、编码核心、颗粒／HDR 策略、依赖及输出质量不变。

## v5.0.08 — 窗口状态记忆与 LUT 图库响应

- 主界面记住正常窗口的位置、大小及正常／最大化状态；最小化关闭不以最小化启动，显示器或工作区变化时恢复到可操作区域。
- LUT 图库记住窗口大小，保留首次默认尺寸及居中打开行为。
- 复用图库卡片与未变化的当前缩略图，减少搜索、筛选和翻页时的重复控件创建；保留排序、收藏、最近使用、智能过滤、选择和预览行为。
- 移除本阶段性能采样及实验路径；编码核心、依赖、颗粒／HDR 策略和输出质量不变。

## v5.0.07 — 暗色控件缩放绘制修复

- 修复文件列表标题栏最右端列外空白区域显示白色的问题，保留现有列布局及原生滚动条行为。
- 修复视频码率、颗粒强度等可编辑下拉框在窗口缩放时，箭头区域或右侧边缘短暂变白、停止缩放后仍残留的问题；补齐原生绘制后的暗色覆盖，并合并缩放结束阶段的补绘。
- 保留 v5.0.06 已验收的内侧边框填充优化及 LUT 图库首帧修复。编码核心、依赖和输出策略不变。

## v5.0.06 — 暗色绘制提速与 LUT 图库首帧修复

- 优化暗色下拉框内侧边框绘制，以四条窄矩形填充替代描边，保留已验收的颜色、像素边界及输入、展开和焦点行为，改善窗口绘制响应。
- 修复 LUT 图库打开时控件区域短暂显示白色的问题：首次主题应用及图库加载在窗口首次显示前完成，保留原有加载、缓存、筛选、翻页和选择逻辑。
- 清理本阶段临时性能诊断、实验分支及验收工具；保留现有高级页快捷跳转。编码核心、依赖、HDR／颗粒策略及输出质量不变。

## v5.0.05 — 跟随系统与子窗口统一主题

- 新增“跟随系统／浅色／暗色”三种主题模式，运行期间响应 Windows 应用主题变化；保留状态栏太阳/月亮单击切换和主题保存。
- 首次无配置启动默认跟随系统，升级保留原有浅色／暗色选择与其他个人参数；恢复编码或路径参数默认值不改变主题。
- 将现有主题扩展至高级设置、路径配置、代理、AV1 颗粒烘焙、依赖向导、工具任务、字幕、颗粒预览、裁剪、调色和 LUT 图库；完善动态控件、应用右键菜单及原生工具日志滚动条。
- 应用窗体统一使用 FGS 图标，保持已验收配色、布局及浅色恢复行为。

- Windows 最终 M3Q9LD 自动检查 FAIL=0；用户确认各批人工验收及 THEME_ROUND1_M7Q4VX.md 全部人工项目通过。验收边界见 docs/theme/RELEASE_VALIDATION_5.0.05.md。
- 产品版本5.0.05，文件/程序集版本5.0.5.0；正式 Windows runner 构建及发布尚待维护者执行。

## v5.0.04 — 主界面浅色／暗色主题

- 新增统一主界面暗色配色，保留原布局；太阳/月亮图标单击切换并保存，旧配置默认浅色。
- 统一主界面按钮、输入、下拉、列表与日志等配色，保留调色已启用的醒目状态；修复动态胶片面板的浅色恢复及可编辑输入亮边。
- 文件列表和日志采用实测通过的原生暗色滚动条方案，保留鼠标滚动；文件列表适配列宽，日志换行，取消水平滚动需求。
- 主界面颗粒强度、预览持续时间改为可编辑档位下拉，保留手动值及原有效范围。
- 不改编码核心、HDR/颗粒策略、视频预览图像及输出。子窗口主题尚未统一。
- 产品版本5.0.04；文件/程序集版本5.0.4.0。验收范围与限制见 docs/theme/RELEASE_VALIDATION_5.0.04.md。

## v5.0.03 — GPU 默认 HDR 转 SDR

- 三条编码线共用的 HDR→SDR 入口默认尝试 Vulkan/libplacebo Hable：开启动态峰值检测、使用 clip 色域映射，关闭局部对比恢复。实际能力检查失败自动回退原 CPU 路线并记录原因；正式处理期间的错误仍明确停止。
- 保留其他 tone mapping 算法的原实现、HDR PRESERVE、中间文件编码设置及个人参数。已有 Vulkan 反交错设备由共享阶段复用，不重复绑定滤镜设备。
- 可视化裁剪“自动 2.39:1”按钮右键恢复完整原始画幅并将上下/左右数值清零；以显式原始画幅状态区分自动 2.39:1。预览与三线共享几何核心一致，应用保存、取消不保存；左键恢复自动模式，手动修改数值退出重置状态。

### 验证与发布准备

- RTX 4080：D 方案 PQ/HLG 两段画面与切镜人工验收通过。预热后三轮正式测量，真实 4K HLG 预处理中位耗时 CPU 14.34s / GPU 7.73s，PQ 为 18.05s / 10.51s，分别减少约 46.1% / 41.8%。这不是完整任务加速倍数，也不是跨实现数学等画质保证。
- 独立基准 118 PASS、0 FAIL，2 项范围外 SKIP；共享产品入口 30 PASS、0 FAIL、0 SKIP。GPU 实际选择、真实预处理编码、模拟缺能力 CPU 回退及输出帧数/时间轴/色彩标记检查通过。
- 用户反馈 GUI 任务全部通过；该反馈不扩大为每种硬件、算法、隔行组合的完整自动矩阵。T600 的新 GPU HDR 路径仍未独立验收。
- 修正右键清零与自动画幅的语义冲突，使用独立原始画幅状态贯通预览、配置及三线共享几何计划。最终 Windows 检查 41 PASS、0 FAIL、0 SKIP；右键事件、完整预览区域、CROP/BARS 原尺寸无滤镜计划、左键恢复自动、手动修改退出重置状态均通过，用户确认右键行为符合预期。产品版本 5.0.03，文件/程序集版本 5.0.3.0；不沿用 5.0.02 的 EXE 作为新版本成品。
- README 只维护当前使用说明，专项记录留在测试文档。正式 Stable 由 Windows runner 构建打包；本交付为发布准备，不提交、推送、创建分支、PR、Tag 或 Release。

## v5.0.02 — 音频策略解耦与 NVENC Multipass

- 解耦容器与音频策略：跟随容器（默认保持 MP4 AAC256/MKV 复制）、智能保留、严格复制、全部转 AAC。主界面容器标签不再宣称固定音频格式或码率。
- 智能 MP4 按保守兼容策略复制 AAC/MP3/AC3/EAC3，否则转 AAC；多音轨逐条决策。AAC 128k 可原样保留到 MP4，不强制 MKV 或升为 256k。主输出、上传副本、AV1 不重编码重封装及独立烘焙接入同一音频核心；上传/烘焙的第一音轨及双声道转换范围不扩张。
- AAC 码率可选 128/160/192/256/320 kbps 或接近源音轨。源码率优先取每条音轨元数据，缺失时最多 128 包估算，再按声道回退并记录日志；不是跨编码器等音质保证，不读取整片估算。
- AV1/HEVC 主输出可分别覆盖 NVENC multipass；默认 FGS 推荐逐项保留原参数，手动值为 disabled/qres/fullres，硬件不支持则明确停止。其它视频参数、默认值与依赖不变，上传/独立烘焙不新增视频覆盖项。

### 验证与发布准备

- Windows 专项 52 PASS、0 FAIL、0 SKIP，另有 GUI 构建、Framework/版本资源审计、两处 EXE 一致性三项通过，共 55 PASS。20 项默认编码计划与 v5.0.01 对照一致；计划检查不冒充真实编码。
- 真实验证包括 AAC128 保留到 MP4 后压缩音频哈希一致、Opus 转 AAC、混合音轨逐条处理、MKV 音频独立选择、无音轨、特殊字符路径、串行队列及独立 x264 烘焙；AV1/HEVC 各 disabled/qres/fullres 的六项真实 NVENC 编码全部通过。
- AV1 不重编码重封装本轮验证音频参数计划，未实际执行 grav1synth；不计作完整颗粒处理回归。GUI 布局、设置保存/恢复默认，以及 AAC/Opus 片源播放与首尾音画同步已人工确认通过。
- Windows 验收成品当时版本为 5.0.01 / 5.0.1.0；本次仅升级版本字段和整理文档至 5.0.02 / 5.0.2.0，不改已验收功能。新版本成品仍由 Windows 构建重新审计，不沿用旧 EXE 或冒充已完成新版本审计。
- 较早 Linux/Mono 本地结果 46 PASS、0 FAIL、6 SKIP 的六项缺硬件记录保留；上述 Windows 实测已补齐。本轮证据见专项文档及发布准备资料，README 仅维护当前使用说明。正式 Stable 固定由 Windows runner 构建打包，本交付未提交、推送或发布。

## v5.0.01 — 媒体探测缓存有效性修复

### 修复

- 媒体探测缓存统一核对规范化路径、文件长度、最后写入/创建 UTC 时间，以及 FFprobe 路径和文件元数据。同路径换片、删除重建或工具变化后拒绝旧信息；输入未变化时继续复用缓存，不为缓存校验读取整片。
- 探测开始、结束及界面回调应用时校验身份，并用请求序号拦截迟到回调，防止旧文件结果覆盖新文件信息。
- 界面、预览、单文件及队列共用有效性判断。准备后、实际执行前发现输入或 FFprobe 变化时明确停止，要求重新探测及准备，不重设用户参数。
- 已打开的颗粒、裁剪和调色预览在继续渲染或应用结果时检查输入变化。不修改预览播放、编码流程、颗粒、HDR 策略、精度、质量默认值或依赖。

### 验证与发布准备

- Windows 专项自动测试 17 PASS、0 FAIL、1 SKIP：包括真实 SDR/PQ/HLG 探测、缓存复用、换片/重建、迟到回调、工具变化、特殊字符路径真实转码、原生 x264 准备及真实编码、真实队列换片拦截。唯一 SKIP 为本阶段范围外的 NVENC/AV1/SVP 全线质量回归，不代表三线完整编码矩阵已重跑。
- 主界面同路径换片后媒体信息更新，以及打开预览后换片的停止提示和参数保留，均已人工确认通过。
- 以 5.0.00 版本号验收的本轮修复 EXE：两处各 1600 项 API 解析、0 失败；physical Windows Framework 审计通过，版本资源正确、两处 EXE 一致。此证据不冒充 5.0.01 成品审计，升级版本后的 EXE 由 Windows 构建流程重新生成并审计。
- 修正专项 HDR 样本生成器：显式设置帧色彩属性及编码标记，生成后校验实际属性；用例独立准备状态并保留实际探测信息。此前 PQ 断言及 HLG 连带失败报告保留，不计为产品 HDR 策略修复。
- 产品版本 5.0.01；文件/程序集及固定数值版本 5.0.1.0。正式 Stable 固定由 Windows runner 构建打包。本交付仅为发布准备，未提交、推送、创建分支、PR、Tag 或 Release。

## v5.0.00 — .NET 原生版里程碑

- 以已发布的v4.8.27为基线，沿用已验收的.NET原生运行时、AV1/HEVC/x264三线编码及共享工作流，版本升级至5.0.00。
- 补齐Windows EXE详细信息：产品名称、文件说明为FilmGrain Studio；文件版本、程序集及Windows固定数值版本为5.0.0.0；产品版本字符串为5.0.00。发布同步器从同一发布版本自动生成两种格式。
- 构建审计同时检查托管版本属性和原生VERSIONINFO；本机构建、两处EXE及Windows runner正式构建均执行相同检查，缺失或不一致即停止。
- 本版沿用4.8.27已通过自动测试和人工抽查的预览实现，编码、颗粒、HDR策略、质量默认值及依赖保持原设置。版本资源修复不计为新增视频编码验收。
- 正式Stable由Windows runner从本版源码重新构建和打包。

## v4.8.27 — 像素颗粒四档预览提速

### 优化

- 共用像素预览图片生成函数中，25%／50%／75%改用FFmpeg原生normal blend；原图0%、100%及其他百分比保留原路径。颗粒中间视频、HDR显示变换、采样帧、分辨率和精度不变，主编码参数、质量默认值及依赖不变。

### 实测与验证

- RTX 4080、驱动617.14、FFmpeg9.0.2；1080p/4K×FGSIM/Grain Plate×SDR/PQ/HLG，共12个实际预览案例。每例共用同一份32帧双路FFV1中间视频，以新旧实现交替顺序生成原图和25/50/75/100%图片，各三轮。
- 212 PASS、0 FAIL、0 SKIP：6项样本属性、2项准备、12项输入、180项整档PNG一致性及12项实际预览任务。180项不是180次主视频编码；每项比较该档全部8份PNG，累计1440对文件字节一致。
- 下表为两次重复运行的中位数，首次观察单独记录；未清除系统/GPU缓存。仅比较原图＋四档图片生成，包含进程启动、解码、混合、HDR显示变换、PNG编码与写盘，不代表完整GUI等待时间或纯混合滤镜成本。

| 4K路线 | 旧实现 | 新实现 | 耗时减少 |
|---|---:|---:|---:|
| FGSIM SDR | 11.10秒 | 9.82秒 | 11.5% |
| FGSIM PQ | 9.91秒 | 7.58秒 | 23.6% |
| FGSIM HLG | 10.65秒 | 7.40秒 | 30.5% |
| Grain Plate SDR | 19.90秒 | 18.59秒 | 6.6% |
| Grain Plate PQ | 13.46秒 | 11.64秒 | 13.5% |
| Grain Plate HLG | 15.76秒 | 14.04秒 | 10.9% |

- 本地60项真实FFmpeg RGB帧哈希/PTS对照通过：SDR8/10/16位、PQ10/HLG10、0/10/25/50/75/100%及首帧/跳过开头取样。小尺寸软件验证不计入Windows/NVIDIA真实预览次数；Framework API成品审计1573项解析、0失败。
- 用户已确认SDR/HDR预览的必要人工抽查通过。
- 关闭此前短样本HDR输入测试缺口：原始FFprobe确认旧生成样本缺失transfer/primaries；测试生成器增加显式帧色彩属性、libx264 VUI及生成后校验。修正后22 PASS、0 FAIL、0 SKIP，包含8次真实编码。旧失败报告保留；不是产品HDR解析修复，也不扩大为所有HDR组合通过。
- 正式Stable由Windows runner从本版源码重新构建；准备包不携带旧EXE。未执行提交、推送、Tag或Release。

## v4.8.26 — 像素颗粒相对强度提速

### 优化

- AV1、HEVC、x264共用像素颗粒相对强度函数：25%／50%／75%改用FFmpeg原生normal blend，保持原full/clean图及位深；100%直接使用原完整颗粒图，其他百分比保持原表达式与舍入行为。
- GUI和原生执行/测试入口共用同一核心；未降低精度、弱化颗粒或调整HDR策略、编码质量默认值、预设及依赖。AV1元数据颗粒强度不属于本次像素混合优化范围。

### 性能实测

- RTX 4080、驱动617.14、FFmpeg 9.0.2；约130秒的同一4K SDR素材，50%相对强度，参考/候选顺序按轮交替，各三遍。下表为两次重复运行的中位数，首次观察单独记录，不声称清空系统/GPU缓存。

| 路线 | 旧路径 | 新路径 | 耗时减少 |
|---|---:|---:|---:|
| AV1 FGSIM | 144.0秒 | 76.0秒 | 47.2% |
| HEVC FGSIM | 144.3秒 | 98.7秒 | 31.6% |
| HEVC Grain Plate | 270.9秒 | 182.2秒 | 32.7% |
| x264 FGSIM | 204.3秒 | 100.0秒 | 51.1% |
| x264 Grain Plate | 320.0秒 | 224.3秒 | 29.9% |
| AV1 FGSIM＋上传副本 | 231.9秒 | 163.8秒 | 29.4% |
| HEVC Grain Plate＋上传副本 | 588.7秒 | 411.6秒 | 30.1% |

- 数据是整条任务墙钟成本，包含准备/执行/输出验证；滤镜与编码融合阶段不能拆称纯颗粒耗时。上传副本指本地副本编码，不是网络上传。收益仅代表本轮素材、硬件和参数，25%／75%未做同规模长片速度对照。

### 验证与测试工具

- 先完成42个1080p/4K代表案例各三遍、共126次真实基线测量，覆盖五条实际FGSIM/Plate路线、关闭颗粒基线、代表HDR保留/转SDR、上传副本和像素预览；不是126个不同功能组合。
- 优化后66项真实编码前帧哈希/PTS对比通过，包含25%／50%／75%、SDR、PQ/HLG保留及转SDR、HEVC Plate上传滤镜；每图抽取前16帧，不等同整片像素穷举。
- 7个4K/50%组合旧、新各三遍，共42次实际编码完成。原报告40 PASS、2 FAIL：两项首次HEVC Plate上传输出路径262字符，被测试器.NET File.Exists误判缺失；Windows原生文件查询及FFprobe只读复核4份原输出全部通过，确认两次编码输出正常。原报告保留，复核不计作新增编码。
- 测试器输出目录缩短为r0/r1/r2，CSV首次/重复标签不变；补充完整缺失路径诊断及指定旧轮次只读复核工具。该修复只针对测试工具，不宣称产品通用超长路径支持。
- 本环境8/10位分量配对穷举、16位随机/边界样本对比及109项图形检查通过；这些不是Windows/NVIDIA真实编码次数。
- 用户已确认优化后SDR、HDR保留与上传副本的必要人工画质及音画同步抽查通过。
- 覆盖限于本轮实际路线和素材，不扩大到FRUC/SVP、隔行、High10、多遍编码及所有附加HDR元数据的完整回归。短样本先前8项HDR输入检查失败未据长片通过认定为已修复；不纳入成功计数。
- 正式Stable由Windows runner按同一源码重建、执行Framework API成品审计并打包。

## v4.8.25 — 颗粒 HDR 专项验证与 Plate 上传修复

### 修复

- 修复 HEVC Grain Plate 在相对强度非100%且启用上传副本时，准备阶段提示 cannot derive Grain Plate upload filter 的问题。上传图形现在保留完整的强度合成，再转换为上传位深；100%沿用原路径。
- GUI/CLI共用原生HEVC核心，修复同时生效。不改HDR策略、默认编码质量参数、颗粒预设或依赖。

### 专项验证

- 梳理AV1 FGSIM、HEVC/x264 FGSIM和Grain Plate五条实际路线；AV1元数据颗粒不作为Grain Plate测试。
- 覆盖PQ/HLG、AUTO/PRESERVE/SDR、相对强度100%/50%、裁剪/黑边、调色/LUT及上传代表组合；分别检查正式输出、无损预览中间文件和显示转换。
- 分阶段完成原矩阵126个支持组合的真实编码，另有4个100%上传交叉回归任务通过，共130个不同真实任务；不是一次全量重跑。计划和模拟能力门禁不计入真实编码。
- 最后定向报告207 PASS / 0 FAIL / 0 SKIP，含8个真实任务；此前通过的FGSIM与Plate任务按实际覆盖合并，不累加重复软件检查为总通过数。
- 修正专项测试适配器漏传Plate路径的问题；保持产品门禁与输出断言，不以放宽检查处理失败。
- 用户已确认真实素材颗粒/高光/肤色、裁剪拖动和主输出/上传副本音画同步等必要人工验收通过。
- 记录HDR预处理、颗粒滤镜与编码合并成本、封装、上传及预览耗时。小样本不足以证明4K或长片瓶颈，本版本未实施提速。
- 覆盖边界：不等于FRUC/SVP、隔行、High10、多遍编码、动态HDR附加元数据和所有外部素材的完整回归。
- 正式Stable继续使用Windows runner构建；本轮仅准备文档，不执行提交、推送、Tag或Release。

## v4.8.24 — 三线画幅统一与 HDR 专项验证

### 三线画幅统一

- AV1、HEVC、x264 的自动约 2.39:1、手动上下/左右对称裁剪和加黑边统一使用共享画幅核心；可视化裁剪窗口直接复用相同几何结果。
- 保留已验收的默认值、自动取整、手动裁剪 exact=1、黑边滤镜及输出命名。裁剪改变输出尺寸，加黑边保持原编码尺寸；有效内容区域与输出尺寸分别计算。
- 核对三线自动码率、ASS 字幕画布、主输出和 AV1/HEVC 上传副本的裁剪后尺寸传递，未发现需要另行修改的不一致；通过专项计划及实际输出检查。

### HDR 策略修正

- 修复强制保留 HDR（PRESERVE）时，SDR 调色/LUT 冲突检查仅在关闭颗粒时生效的问题。现在不论颗粒开关状态，冲突组合均明确提示并拒绝；界面与原生执行校验同步。
- AUTO / 转 SDR 的既有处理策略、编码质量默认值和依赖保持不变；x264 仍不支持保留 HDR。
- 明确区分正式输出色彩处理与颗粒预览窗口的 HDR 显示转换。预览的 SDR 显示不表示正式输出被转为 SDR。

### 专项测试与验收

- 新增本地画幅/HDR 专项测试：自动生成 SDR、PQ、HLG 短样本，严格探测原色、传递函数、矩阵和 10-bit；输入不符合预期即失败，不以 SDR 样本代替 HDR。
- 修正 SDR 测试样本缺少 BT.709 原色/传递函数标记的问题：生成时增加帧级 setparams，并输出具体断言字段；未放宽门禁，未据此改动正式编码核心。
- Windows 本轮最终报告：**312 PASS / 0 FAIL / 0 SKIP，退出码 0**，其中纯软件验证 16 项、处理计划检查 220 项、NVIDIA 实际编码 76 项；计划检查不等同于真实编码。
- 覆盖三线支持的 PQ/HLG 保留/转 SDR 策略、颗粒相对强度 100%/50%、调色开关、字幕画布、裁剪/黑边和上传副本；用户已确认画质、裁剪拖动及音画同步等必要人工验收通过。
- 验收限于实际测试组合，不代表 FGSIM、外部 Grain Plate、自选 AV1 颗粒表、FRUC/SVP 所有交叉组合或 HDR 附加元数据的完整回归；旧版像素测试中的 HDR 误分类不能直接由本轮推定根因。
- 正式 Stable 继续由 Windows runner 调用统一发布核心构建并执行 Framework API 成品审计。发布准备包不含旧产品 EXE；Dry Run 和正式发布由维护者执行。

## v4.8.23 — 颗粒强度四档对比与可视化裁剪

### 颗粒强度与四档对比

- AV1 Film Preset、Photon ISO、Grain Table 新增 1–100% 相对强度，默认 100%；普通编码与不重编码添加/替换共用颗粒参数缩放，保留模型种子。100% 沿用原流程，非 100% 输出名带 `_GSxx`。
- HEVC/x264 的 Grain Plate、数字颗粒、FGSIM，以及 AV1 的数字颗粒、FGSIM 增加共用的像素颗粒相对强度。保留原风格档位，低于 100% 使用同一处理链原图与颗粒图的差值合成；100% 保持原滤镜图。
- 四格预览同时显示 25%、50%、75%、100%，使用同片段、同帧和同次颗粒样本；支持精确 HH:MM:SS、点击/拖动时间轴选取样本、原图切换、采样帧查看及点击档位应用。默认开启 1:1 居中。
- AV1 元数据预览需要 AV1 输入；像素颗粒预览使用当前编码线滤镜，接受已探测的视频。两类强度分别保存。预览只比较颗粒；HDR 显示转换不代表正式输出转 SDR，正式 HDR 策略保持原行为。

### 可视化裁剪与界面调整

- Cinematic Style 高级入口打开独立裁剪窗口，支持时间轴选帧、精确时间、遮罩、有效/输出尺寸、数值输入和四边拖动。上下与左右分别对称调整，可组合使用；应用保存，取消不保存。
- 左右非零时，上下 0 表示不裁上下；左右为 0 且上下为 0 时沿用自动约 2.39:1。自动按钮清除手动裁剪值。裁剪改变输出尺寸；加黑边保持原尺寸并遮黑区域外画面。
- 三条编码线同步传递左右裁剪、输出宽度及字幕准备尺寸。不重编码模式不执行像素裁剪。
- 调色开启时按钮使用橙底白字和“调色已启用”提示；关闭恢复普通样式。调色大界面继续由按钮右键选择。
- 高级设置移除“其它”页，仅保留编码、插帧、HDR；原裁剪入口由专用窗口替代。

### 验证与发布

- Windows AV1 强度检查 70 项、像素颗粒检查 252 项、原裁剪 UI 检查 99 项及扩展裁剪检查 585 项通过；用户已确认相应人工验收。以上是分阶段检查，不是单次全量回归。
- 像素颗粒测试报告中的部分预期 HDR 组合实际标记为 SDR，因此该批结果不作为完整 HDR 保留路径的自动覆盖证据；本版未据此修改 HDR 策略。
- 三线生成的横纵裁剪/黑边滤镜已完成 6 项实际 FFmpeg 执行与尺寸检查；C# 5 构建和 Microsoft .NET Framework API 成品审计通过。实际验收范围以测试组合和人工确认内容为准。
- 正式 Stable 由 Windows runner 调用统一发布核心构建，并执行 Framework API 成品审计。发布准备包不包含 EXE；维护者仍需执行 Dry Run 和正式发布。

## v4.8.22 — 三线预览编码与高级设置快捷入口

### 三线预览编码

- 主界面进度条前新增“预览编码”开关；起始时间可以自由输入，格式为 `HH:MM:SS`（例如 `01:33:20`），默认 `00:00:00`。持续时间以秒为单位，默认 `30` 秒。
- AV1、HEVC、x264 共用关键帧无损裁剪，再按当前编码设置处理。实际起点和时长允许偏差，不使用精确帧裁剪补偿。
- 临时片段重新探测，后续处理按实际片段时间轴执行；输出名包含 `_PREVIEW_HHMMSS_Ns`，与整片输出区分。不勾选时仍按原路径处理全片。
- 共用任务流程处理裁剪、后续编码、取消和临时文件清理；检查非法时间与超出源时长的起点。
- 外挂字幕按实际复制首包校准偏移；内嵌字幕随流裁剪。保留现有编码参数与处理策略。

### 高级设置快捷入口

- HDR 处理信息、HEVC/x264 速度与质量、插帧、Cinematic Style 旁新增小型快捷箭头，分别直达高级设置中的 HDR、编码、插帧、其它页面。
- 修正 HDR 箭头裁切、插帧箭头不显示的问题；插帧方式框保持原宽，仅缩短帧率框为快捷入口留出空间。
- “色彩纠正”按钮右键增加“大界面”，与“高级－其它”的现有选项双向同步。

### 验证与发布

- Windows 共用预览自动检查 **48 项全部通过**：时间输入、外挂 ASS 偏移、五种模式的共用裁剪计划、关键帧起点、裁剪后继续处理、越界校验，以及失败/取消清理。模式标签覆盖 x264、HEVC、AV1、AV1BAKE、AV1COPY；自动检查验证共用入口和解码，不等同于五种编码器的全量真实编码回归。
- 用户已确认本轮人工测试通过。本环境另完成 MP4/MKV/TS（含 B 帧）的 stream-copy 裁剪、首包关键帧、解码与视频包内容一致性检查。验收仅适用于实际测试范围。
- 正式 Stable 继续由 Windows runner 调用统一发布核心构建，并执行 Framework API 成品审计。发布准备包不含旧 EXE；仍需维护者 Dry Run 和正式发布。

## v4.8.21 — AV1 像素颗粒烘焙与上传兼容副本

本版新增将已有 AV1 Film Grain metadata 合成为像素颗粒的 SDR 烘焙入口，支持 H.264 与 HEVC 输出，并为 AV1 主流程的 H.264 上传副本增加可选 NVENC。已有三线编码、AV1 不重编码 Fast/compatibility、预览、插帧及 HDR 处理策略保留。正式 Stable 使用 Windows runner 构建。

### AV1 直接颗粒烘焙

- 输入列表旁新增“AV1 烘焙...”入口，批量重新编码已有 AV1；软件 libdav1d 明确开启颗粒合成，只使用源内已有颗粒，不新增噪声，不重复运行主界面插帧、LUT、调色、字幕或电影画幅。
- 可选 x264 单次 VBR、H.264 NVENC P7/VBR、HEVC NVENC Main10 P7/VBR；自动码率沿用所选编码线推荐，支持手动码率，输出目录沿用全局设置。
- H.264 使用 High 8-bit 4:2:0；HEVC 使用 Main10/P010、MP4 hvc1，10-bit 输入保留位深，8-bit 输入转换为 10-bit。音频存在时编码为 AAC 256 kbps、双声道、48 kHz。
- HEVC 通过实际编码预检选择 bf=4 或 bf=0 并记录；不支持的参数组合不会被强制用于 T600。HEVC Main10 需要对应解码支持，广泛播放及上传兼容仍优先 H.264。
- 保留源时间轴和明确的 SDR 色彩标签，缺失标签不擅自补齐。唯一临时输出验证后原子提交，不覆盖已有文件；复用原日志、进度、队列及取消机制。
- 当前范围为偶数尺寸、逐行、4:2:0 8/10-bit 普通 SDR AV1。HDR/BT.2020 烘焙延后；NVDEC 尚未接入，默认仍是软件解码，不为提速关闭颗粒。

### H.264 上传副本

- AV1 上传版复选框右键可选择 x264（默认）或 H.264 NVENC。NVENC 固定单次处理，原 x264 2/3-Pass 设置及 HEVC 主线的上传流程保留。
- 修正烘焙窗口取消按钮中文标题；编码预检使用 1080p 测试画面，避免小尺寸导致误判。

### 验证与文档

- 中文一键测试调用实际 FGS 准备、执行和提交核心；覆盖三种烘焙输出、颗粒合成独立参考、格式/位深/帧数/逐帧时间轴/音画起点/色彩标签、取消清理、已有输出及碰撞保护，并回归原 x264 多遍和上传设置。
- RTX 4080 上 1080p（1200 帧）及 4K（235 帧）技术检查通过；libdav1d 与 libaom 编码前原生位深逐帧像素及时间轴一致。三种输出的逐帧相对时间轴偏差及音画起点变化均为 0；源未标记的色彩传递函数和原色保留为未验证。
- 用户确认 H.264/HEVC 颗粒画质、首尾播放同步及 GUI 自动码率、队列取消通过。编码前颗粒合成与编码后视觉保留分别验收，有损输出不要求与源像素完全相同。
- README 将烘焙入口、兼容范围、位深及上传编码器说明归入相应功能章节；CHANGELOG 独立记录版本历史。测试覆盖实际样本与组合，不代表任意素材、平台或硬件已验证；本轮未重跑原三线完整矩阵，未完成 T600 HEVC 实机验收。

## v4.8.20 — AV1 颗粒提速、真实预览与文档整理

本版完善 AV1 不重编码添加/替换颗粒的处理效率与真实对照预览，修复相关 GUI 信息读取和布局问题；既有三线编码、插帧和 HDR 处理核心保持。正式 Stable 使用 Windows runner 构建。

### AV1 不重编码处理

- 静态外部颗粒表、内置预设在符合条件的零起点、均匀时间轴 MP4 上直接处理，省去整片 IVF 提取；保留原颗粒参数、源流映射、音频策略、章节/元数据与命名。
- ISO 首次提取开头四包核对原 IVF 的尺寸、传递函数和色彩范围，一致才直接处理；失败、超时、缺少 FFprobe 或不一致时恢复原流程。成功结果使用最多 64 项的会话内缓存，源文件/工具身份或探测色彩变化后重新核对，重启清空。
- MKV、VFR、复杂编辑列表、非零/未知起点及动态外部颗粒表保留兼容流程，并显示具体原因。影视动态表减弱强度后仍是动态表，不强行启用 Fast。
- 内置预设、ISO 和静态表默认检查输出开头 sequence header，动态外部表保留完整检查；完整检查可通过预览按钮右键启用并保存。任务日志新增阶段耗时。

### 真实颗粒预览与界面

- 新增同帧无颗粒/实际颗粒对照，支持最多八张采样图、滑块、播放、1:1 中心裁切及 HDR 显示转换。复用 FFmpeg/libdav1d，不新增插帧环境依赖。
- 补齐 GUI FFprobe 请求中的 start_time；按实际视频路径读取预览信息。窗口打开后自动生成，生成时防重复点击，加载失败显示原因。
- 使用新版 FFmpeg 的 fps_mode 参数；扩大预览截取范围，默认跳过开头近黑帧，左右同帧取样并显示跳过数量，可关闭后重生成。全黑内容保留并提示。
- 预览按钮文案统一为“预览(右键切换模式)”，修正行高和边距。日志 fps/speed/ETA 自动单行显示，修复四个按钮被嵌套表格边距压扁的问题。

### 文档与验证

- README 按功能重整：OpenSVPFlow 高级参数、dedup/Still/Peel 和 FRUC 能力诊断合并到插帧章节；颗粒开关、日志、命名、时间轴和构建说明各归其位。移除临时补丁标签流水，CHANGELOG 独立保留发布历史。
- 80 组预设/ISO 参数对照一致；实际 SDR/PQ/HLG/全范围、已有颗粒、MP4/MKV 输出、色彩不一致回退及失败清理对照通过。Windows 用户日志 SDR 242 项、HDR 241 项通过；用户确认新裁剪样本的三种模式进入 Fast、预览黑屏已解决、日志按钮正常。
- 构建与 Framework API 审计通过。测试结果只覆盖实际样本和组合，不扩展为所有功能叠加或任意素材的画质/音画同步保证；本轮未重跑三线完整矩阵。
- 新增随包颗粒表 `Netflix_FGS_Dune2_Strength75.txt`：亮度与彩色强度曲线缩放为原参数的 75%，保留纹理与动态分段；原强度表同时保留。独立 Video_StreamCut 裁剪/修复脚本不纳入 FGS 发布。
- 修正版本同步仅更新 README 的版本标记，保留简介和章节内容，避免发布时覆盖重新整理的正文。

## v4.8.19 — 启动日志与界面完善

本版精简启动日志、限制重复 GUI 启动并调整主界面与 LUT 图库布局。编译及 Framework API 审计通过。

- FRUC 启动检测详情只写入完整 Session 日志，不再显示在主界面日志区；版本、完整日志路径及简短硬件摘要保留。插帧下拉框及状态栏 tooltip、检测逻辑和实际任务错误显示保持。

- GUI 使用同一会话命名互斥量限制重复启动，根 EXE 与 dotnet/build 共用门禁；重复启动提示切换到现有窗口，内部硬件探针及 CheckOnly 不受影响。
- 主界面核心说明移除 Preview 字样。LUT 图库顶部随控件内容自动高度，缩窄默认窗口及底部留白，在默认尺寸完整显示三行缩略图；窄窗口工具栏可换行。

## v4.8.18 — OpenSVPFlow 重复帧与静止遮罩选项

新增 OpenSVPFlow dedup、Still、Peel，完善同页插帧设置。2026-10-13 用户确认本轮自动化与人工功能验证完成，并确认 K6W2PJ 界面调整通过。正式 Stable 继续由 Windows runner 打包。

- 三线共用插帧入口新增 SVP_DEDUP、SVP_STILL、SVP_PEEL 及阈值，默认全部关闭；关闭时保持原有插件参数，设置保存、重启恢复及恢复默认贯通。
- dedup 阈值默认 0，建议从 0.5 开始；针对孤立重复帧调整插值，不删除输出帧，不作为 VFR 或剪切片段音画同步修复。
- Still 用于保护静止文字/Logo，默认 limit=4.5、edge=5、tolerance=30；Peel 用于 HUD 剥离再合成，默认 limit=6。两项只用于当前 GPU 路径，画面效果取决于素材。
- 配套插件为 nightly-20261011-deadbadae0d9。开启任一新选项时校验两枚 DLL 哈希，不支持的插件明确停止；关闭新选项时保留原有兼容行为。
- 高级插帧页采用左右两列：左侧下拉框收窄，Analyse 展开列表保留完整宽度；右侧放置新选项及阈值，移除独立新选项页。当前页恢复默认同时恢复两列，确定后保存。
- 保留 HDR 直通及隔行输入的 OpenSVPFlow 旁路；FRUC 不传入新选项。未改动共同起点、音频映射、字幕、上传副本或现有插帧时间轴处理。
- 修正本地探针的 CPU 专用参数、23 帧输出断言及重复帧邻域检测，关闭脚本文件句柄。用户实测 CPU 输出证明 dedup 有效；全套自动化与人工验收由用户确认通过。探针差异只证明参数影响输出，不单独证明画质改善。
- 454 项模拟断言及 2801 组默认参数对照通过；累计 UI 构建的 Framework API 审计零失败。测试素材、Tests_Shared 和临时交付标识不进入正式 Stable。

## v4.8.17 — 颗粒总开关与无颗粒时间轴修复

本版增加默认开启的“启用颗粒”总开关，允许只执行插帧、调色、LUT、字幕及其它处理。应用继续使用当前.NET实现；本轮既定测试及累计补测已由用户确认通过，正式Stable由Windows发布流程构建。

- 开关保存到`[General] GRAIN_ENABLED`，旧INI缺项时开启；关闭后颗粒控件灰显但保留参数，重新开启及重启恢复状态。GUI、快照、原生任务和自动测试共用判断。
- 关闭时三线真正跳过Digital Grain、Grain Plate、FGSIM及普通AV1的grav1synth metadata添加/替换；不以强度0代替，不要求未执行的颗粒依赖，不生成仅供颗粒的资源。其它实际功能及依赖正常执行/检查。
- 关闭时取消实际libx264主输出/上传副本自动`tune grain`；NVENC不套用x264参数。保留preset、码率和其它质量设置；无颗粒输出去掉本次颗粒命名标记，日志/状态明确显示“颗粒：关闭”。
- HDR自动判断只依据实际启用的处理，保存的FGSIM选择不再使无颗粒任务转SDR；调色/LUT及明确HDR策略限制保持，不静默跳过处理。
- AV1不重编码专用模式固定颗粒开启并给出tooltip，进出时恢复普通模式开关偏好；颗粒检测/查看保持独立。关闭不是降噪，不清除源像素颗粒，也不承诺普通AV1重编码原样保留输入metadata，不新增清除步骤。
- 修复普通无颗粒x264/HEVC及AV1封装中剪切TS相对音画起点的恢复，上传副本保留主输出时间轴；无颗粒HEVC＋SVP的TS/MTS/M2TS管道接入现有共享时间轴处理，保留前导音频。没有修改FRUC/SVP算法或扩大到启用颗粒的任意时间轴组合。
- 本地测试支持规范样本、ClipOnly、编码线/插帧筛选及实际帧率记录；修复参数默认路径初始化、并发日志写入和PowerShell错误截断，保留完整异常/退出码。技术起点容差仍70ms，画质/HDR/同步仍需人工观察。Tests_Shared只在完整测试包保留，不进入GitHub或正式Stable ZIP。
- 最终341项模拟断言、11种默认开启计划与初始Stable对比、明确Microsoft Framework参考程序集构建及成品API审计通过；软件执行与内容时间匹配记录单独保留。2026-10-12用户确认G7N2VX及累计补测全数通过，包括普通剪切TS、FRUC以及V3K8MS的HEVC/AV1＋SVP；不扩大到未测硬件、HDR、NVENC/Vulkan或任意组合。
- 整理当前.NET使用说明，移除当前README中旧CLI/BAT操作指引；Legacy归档未修改。保留发布工具的UTF-8 Git路径读取、特殊路径、benchmark历史跟踪/Stable排除、同版号失败重试及BuildTools暂存规则。本批不混入性能优化、LUT分辨率、框架升级或额外UI改动。

## v4.8.16 — 插帧参数、能力诊断与构建校验

本版完善 OpenSVPFlow 高级参数、FRUC Vulkan 能力诊断、高级设置布局及 Framework 成品兼容性校验。应用运行时继续使用既有 .NET 实现。

- OpenSVPFlow 新增 Speed（FGS/medium/fast/faster/fastest）、Tuning（FGS/weak/film/smooth/animation）及 Block Size（auto/8/16/32），共享配置与三线执行入口统一接入；默认 FGS/FGS/auto 保留既有插件参数。film/smooth 当前同义，不宣称具有不同算法效果；BASE 与非默认新预设的组合明确处理，不增加脚本回退。
- 高级设置所有页面的“恢复默认”统一位于确定按钮左侧、等高，并保留只恢复当前页、确定后保存的行为；插帧说明改为控件/标签 tooltip；OpenSVPFlow 插件更新按钮位于底部左侧，仅在插帧页显示。
- FRUC 共享预检核对实际 FFmpeg 的 fps/perf/grid 及性能常量，区分输入错误、依赖缺失、构建/网格组合不支持、设备限制和运行异常，保留实际原因，失败不缓存。固定设备0与128×128 NV12小样本策略保持，成功不代表所有输入/编码组合可用。
- FRUC 任务日志记录构建版本、请求参数及实际设备/网格证据；未报告的信息不猜测。插帧选择与底部硬件状态共用简短 tooltip，完整 verbose 诊断保留在日志中。默认仍 medium/auto；auto 为设备支持的最细网格，不能理解为速度优先。
- 修复发布源码暂存的目录白名单遗漏：BuildTools同时纳入目录识别与源码清单，离线Framework门禁源码/DLL/许可不再被筛选器漏掉；其他本地环境/测试/成品排除规则保持，支持4.8.16已同步未提交状态重试。
- 新增离线 Framework API 成品审计，接入非Windows预构建、Windows本机构建与正式包校验；必须使用明确的 Microsoft Framework API 基准，不能回落至 Mono 默认引用。根/兼容 EXE 要求一致，审计失败停止交付或发布。
- 本轮 Windows 成品与测试程序 API 审计零失败；55项FRUC及429项既有软件断言、三线配对模拟计划、100组SVP参数组合检查通过。软件/模拟结果不代替硬件编码结果。
- 用户确认 OpenSVPFlow 本轮A–E及高级设置布局验收通过；确认 FRUC tooltip 精简效果通过。RTX4080 + 2026-09-24-git-5253641e62 FFmpeg 的1080p、4K、实际剪切TS、目标60fps共18个FRUC观察案例完成，帧数/帧率/音频/起始时间自动检查通过，人工观察未发现异常，TS音画同步正常。测试覆盖共享FRUC滤镜+x264/AAC观察路径，不扩展为所有NVENC/HDR/颗粒/LUT/字幕组合通过。
- 当前实机 auto 选择grid=1，grid=1/2/4可用，grid=8被设备明确拒绝并排除，没有静默改用其他参数。网格变粗的速度结果属于参数取舍，不表示算法或端到端编码实现已优化；未修改默认值。
- 本地测试支持规范命名样本、预热与三次null基准、单独生成带音频观察视频、分开记录预览编码耗时，并采集直接FFmpeg的CPU/工作集。没有采集GPU/OFA/显存；此前SVP启动器CPU/内存列不用于资源结论。Tests_Shared只随完整测试交付保留，继续排除GitHub与正式Stable ZIP。
- 本轮未改变编码过滤顺序、既有位深/HDR策略、帧率解析、输出命名、音画时间轴、取消、队列或临时文件清理。Legacy归档、算法依赖和纹理未顺带修改；发布工具继续保留UTF-8 Git清单读取、特殊路径、benchmark历史跟踪及同版号失败重试规则。正式发布仍由维护者执行，Dry Run不等于发布。

## v4.8.15 — 完全 .NET 迁移

本版完成应用运行时 .NET 迁移。以下历史测试条目保留当时状态，当前验收结果以本条为准。

- 根 .NET EXE 和串行队列固定 Native，删除原生选择框、Legacy 兼容后端和未知准备失败转 Bridge BAT；统一准备入口保留实际原因，输入错误/依赖不足/不支持组合明确停止。
- 执行器和队列拒绝脚本及 CMD/PowerShell/VBS 宿主；保留 FFmpeg、grav1synth、Python/VapourSynth 等实际算法依赖。
- 旧 CLI、旧 PowerShell GUI、Bridge/不重编码 BAT 和旧助手共 29 个脚本归入 Legacy，共享配置、Lang、SVP vpy/插件、FGSIM 模板/纹理保留原位置；根 EXE 可独立运行。
- 累计接管三线隔行 HDR AUTO/OFF、HDR 保留/转换、设备分离与过滤顺序、已有主输出补上传；隔行 OpenSVPFlow 按既有规则绕过光流，原不支持组合保持明确边界。
- 成功探测未发现 AV1 Film Grain metadata 正确标识 ADDED；未知/失败探测不能当作无颗粒。添加/替换保留输入、现有命名和时间轴行为。
- Windows Full 101 编码＋6 边界通过；Next 29＋10 合并 39 技术项、Native-only 6＋1 合并 7 技术项通过，合并结果不是单次完整矩阵重跑。用户确认相关人工项目及最新 ADDED 画面/同步；未测硬件/容器/时间戳/剪辑及任意组合不扩大为通过。
- 发布工具统一源码暂存、Dry Run 覆盖与正式 ZIP 的目录清单；纳入 Legacy 新增并记录旧路径删除，排除 Tests_Shared、用户配置/缓存/环境、备份和测试交付标记；直接从 .NET 源码核对语言键，不再执行旧 GUI/语言脚本。
- 发布命令在实际构建前同步 .NET ReleaseVersion 和 Stable 标签、README/TXT、基线、CHANGELOG 和 Release Notes；正式构建重新编译，核对根/兼容 EXE 一致及其实际版本常量。下一正式版本号由维护者指定，Dry Run 不等于发布。
- 发布准备 Windows 补测修复：按 Git 已跟踪/未忽略新文件清单过滤并逐字面分批暂存，兼容现有 .gitignore；构建函数显式接收发布版本，保留编译后实际 EXE 版本/Stable 校验。产品源码、算法和已验收 EXE 不变。
- 中文 Git 仓库路径校验直接使用重定向 UTF-8 输出，避免 Windows PowerShell 5.1/CP936 将 Git 根目录读成乱码；共享 Git 文件清单读取，不改变控制台编码，保留顶层目录与非仓库停止边界。
- 发布暂存允许仓库已有 benchmark 历史报告继续跟踪，退出本次报告改动并仅在 Stable 排除；Dry Run 保留相同 HEAD 历史，避免与正式发布校验不一致。失败前已写入目标版本的工作区支持依据 HEAD 基线重试同一版号。

## 同批测试修订 NativeFinish_H6R2KP — 2026-10-11

- 审阅 V8C3RN Windows Next：29 项技术通过、10 项失败、0 跳过；AV1 已有主成品补上传 9/9 通过且主哈希保持不变。其他人工项按用户确认记录在原范围内通过。
- 修正 OFF 中间校验和测试输出校验误要求 progressive；允许处理后保留场标记，保持原帧率、10-bit、尺寸、色彩及音轨检查。AUTO 与 SVP 的逐行要求保持。
- 提供失败 10 项补测入口，Next 支持失败结果、样本和单项筛选；105 项逻辑、新 39 / 旧 101 模拟计划、真实 CPU OFF 场标记及 AV1 补上传回归通过。修订后 Windows 10 项待补测。
- 产品版本仍为 4.8.14，实际根与兼容 EXE 构建标签为 NativeFinish_H6R2KP；无 Git / 发布 / 无关 UI 改动。

## 未发布测试 NativeFinish_V8C3RN — 2026-10-11

- 三线接管隔行 HDR＋OFF；共享中间验证支持原帧率，保留不反交错语义及音画公共起点，GUI HDR Preserve 门槛同步。
- AV1 已有主成品可原生补生成 x264 上传；支持 VBR1/2PASS/3PASS，先验证成品、排除主文件清理、各遍核对文件未改变。
- 已知输入/依赖/参数/不支持错误明确停止，不误触发 Legacy；未迁移与未知原因保留兼容回退。
- 新 Next 自动范围 39 项、89 项逻辑检查、39 新计划及 101 旧计划回归；真实 CPU AV1 复用三种遍次通过。本批 Windows 硬件/GUI/同步验收尚未完成。
- 产品版本保持 4.8.14，根与兼容 EXE 构建标签同步为 NativeFinish_V8C3RN；上批用户 Windows Full 101 编码＋6 边界与 C–I/早期 G 复测通过。
- 保留构建/发布与 Legacy 兼容模式，不修改 GitHub；测试工具本地使用，不进入正式 Stable ZIP。

## 本地测试包修订 L2W6QN — 2026-10-11

- 修正 Full 第 022 项误启用 x264 主输出额外上传的测试定义；新增 -CaseName 单项入口，逻辑断言增至 77 项。
- 修正 C 项灰色插帧目标说明及 I 项独立副本验收次序。
- 用户 Windows Full：100 项实际编码技术通过，6 个明确停止边界通过，唯一失败项为上述测试定义错误；修正项仍待 Windows 单项复测，人工画面/同步验收未据此完成。
- 产品源代码、EXE 和构建/发布工具未变；产品版本 4.8.14，EXE 构建标签 NativeFields_M7P4LX 保持。

## 未发布测试 NativeFields_M7P4LX — 2026-10-11

- 修复随包 EXE 引用了 Windows .NET Framework 不提供的 String.Trim(Char) 等单字符 Trim 重载而无法启动的问题。
- 使用 Microsoft .NET Framework 4.5 参考程序集重新编译交付 EXE，IL 检查不再存在单字符 Trim 引用。
- 保留 Q8N2TZ 隔行探测/场序修复与全部累计迁移。产品版本仍为 4.8.14，实际构建标签改为 NativeFields_M7P4LX；Windows GUI 复核待完成。

## 未发布测试 NativeFields_Q8N2TZ — 2026-10-11

- MP4/MOV 首个视频轨的明确 fiel 隔行声明补探测，保留 FFprobe 已知场序；不猜测未知或无效结构。
- 自动测试复用 GUI MediaProbeCore，记录探测来源，支持 -SampleSet I_SDR,I_HLG 补跑。
- 产品版本仍为 4.8.14；实际 EXE 构建标签同步更新；明确容器场序时反交错按 tff/bff 执行，其他参数语义保持。Windows GUI/硬件补测待完成。

## 未发布测试 NativeFields_R6K9VM — 2026-10-11

- 只基于本轮 v4.8.14 Stable ZIP；产品版本未升级，实际 EXE 显示测试标识；未执行正式发布或 Git 操作。
- 共享隔行 HDR→SDR 预处理：所选 W3FDIF / BWDIF CUDA / BWDIF Vulkan 先反交错，再做色调映射；在消费阶段验证真实尺寸、10-bit、BT.709 TV、逐行和 2x 场率；三线避免重复反交错。
- 补齐 HEVC 隔行 HDR Preserve + AUTO 的 Native 接管、HDR 数字颗粒/FGSIM 反交错前缀及相关 GUI 门槛。
- 共享隔行 HDR + SVP 绕过规则，保留 AUTO 请求引起的 SDR 转换决策与 Preserve 策略；隔行源使用场率输出，没有新增交错帧光流或隔行 FRUC 支持。
- BWDIF Vulkan 与 FGSIM / 扫描颗粒分进程调度、使用 FFV1 无损中间文件；恢复编码/上传阶段相对视频延迟；AV1 remux 沿用共享 IVF 时间轴回填。
- 已有输出与已知不支持组合在单文件/队列入口明确报告，避免误触发 Legacy；保留 HEVC 已有主输出补上传及真正未接管的 Legacy 边界。
- 新增本地中文自动测试入口和分层验证记录；Tests_Shared 保留于完整测试 ZIP，不提交、不进入正式 Stable 发布包。编译、模拟计划与软件执行结果不替代 Windows NVENC/Vulkan/GUI/队列/音画同步验收，早期未覆盖 G 项仍未覆盖。

## v4.8.14 — 2026-10-11

本版汇总 v4.8.13 之后的累计迁移成果，以用户确认通过的 Q9AOL2 为代码基线；日志窗口精简亦已完成用户复测。本说明用于 v4.8.14 发布准备，不表示已创建 Release 或推送。

### .NET 入口与共享执行

- 新增根目录 FilmGrain_Studio.exe，直接启动 WinForms 界面，无需 BAT/VBS/PS1 启动；dotnet/build 兼容 EXE 使用同一实现与配置。
- 支持拖入 EXE、快捷方式或命令行传入多个文件，按启动工作目录解析相对路径、去重并保留顺序；只导入列表，不自动编码。
- AV1、HEVC、x264 接入 .NET 串行多文件队列，逐项准备与 Native/Legacy 路线选择；失败或取消停止后续项，保护已完成输出并清理已注册的准备资源。
- 阶段、进度、日志、取消与完成结果按真实执行链显示，包含队列编号、预处理、编码遍次、上传与验证；取消不再被后续进度覆盖为完成，不再固定显示 Phase 3.5.8 Bridge。

### 插帧、能力检测与时间轴

- FRUC Vulkan 纳入常规硬件检测，独立检查实际 FFmpeg 滤镜、Vulkan 光流与当前 perf/grid 能力；区分 FFmpeg 限制、硬件/驱动/网格限制及其他错误，不可用下拉项禁用。
- 状态栏采用独立绿色勾/红色叉，完整版本、驱动及失败原因移入悬浮提示；配置改变或主动重检测时刷新，任务运行中延后。
- 三线已覆盖的逐行 SDR FRUC 使用共享预处理与共同音画起点，恢复视频相对延迟；AV1 最终封装按实际 IVF 探测回填时间轴，避免额外 CFR 补齐延迟首帧。
- AV1 SDR OpenSVPFlow 接入 .NET 管道与 FFV1 无损预处理；三线共用生产器参数、生命周期与时间轴准备。
- 已覆盖的逐行 PQ/HLG → SDR → OpenSVPFlow 使用共享转换、真实中间视频验证及相对起点处理；相关 HEVC/AV1 上传副本保留主成品音画相对起点。
- 隔行 SDR + OpenSVPFlow + AUTO 按规则绕过光流并执行场率反交错；明确 HDR Preserve 的已覆盖 HEVC/AV1 路线绕过 SVP并保留 HDR/源 FPS。绕过决策按单项冻结状态执行，不改全局配置。
- x264 逐行 SDR TS/M2TS/MTS OpenSVPFlow 不再要求先手工 remux；每遍独立准备音画公共起点和视频相对延迟，保留原色彩标签、多遍与颗粒路线。

### 原生辅助工具

- 常规硬件探测迁入 .NET，保留 NVENC、Main10/High10、B-frame/AQ、SFE、NVDEC、Vulkan、x264 与 SVP 门槛；独立缓存、逐项诊断、取消、超时与清理。
- 主窗口/调色窗口共享原生 LUT 图库，预览、参考图与删除同步直接调度 FFmpeg；保留搜索、最近、收藏和智能过滤。纯 1D CUBE 明确标记不支持，失败覆盖保留既有成功预览。
- Grain Plate 原分辨率/1080p HEVC 无损缓存由 .NET 执行，同次过滤流 10-bit 样本哈希与缓存解码结果一致后才发布；失败或取消不发布，原 MOV 保留。
- 首次运行下载与安装链迁入 .NET，保留统一代理、固定组件版本、私有 Python/VapourSynth 环境、ZIP/CRC/组件验证及已有安装保护。
- 高级 → 插帧增加原生 OpenSVPFlow 插件更新，暂存及安装位置 CPU/GPU 自检、备份与失败/取消回滚；不改系统 Python 或个人 VapourSynth 配置。
- 三线 FGSIM 共用纹理与 hook 准备，优先有效本地纹理，缺失时使用随包备用纹理；缓存按纹理、模板、预设和内容校验，保留在线更新入口。

### 启动与 Framework 修复

- 交付成品改用微软 .NET Framework 4.5 官方引用集编译，避免 Mono 默认引用集选中 Windows Framework 不存在的 API；根目录与兼容 EXE 保持相同。
- 修复 API 检查器无泛型上下文解析 MemberRef 的误报，直接解析元数据签名并保留真正缺失 API 的失败检查；Mono.Cecil 只作为检查工具依赖。
- 修复 WinExe 在无控制台且重定向输出时设置 Console.OutputEncoding 引发“句柄无效”；启动诊断、GPU 身份和 NVENC 引擎数统一直接输出无 BOM UTF-8 管道。
- 增加无 GUI、无配置写入的 --startup-check 诊断与实际成品启动回归；原检查命令兼容转发。

### 日志窗口精简

- 成功硬件探测的长段 FFmpeg 诊断、启动内部信息、重复任务参数转储只写完整日志文件，不再刷屏。
- 日志窗口隐藏可识别的 FFmpeg 构建横幅、库版本与机器进度行；状态区继续显示进度、fps、speed、ETA。阶段、回退、取消、结果、警告、失败和未知诊断保留。
- 不修改 FFmpeg 命令、进度解析、编码参数或完整日志保存；AV1 颗粒检查失败保留摘要，完整 stderr 留在 Session 日志。
- 新增 38 项显示策略 / 完整文件断言，27 项成品启动、33 项共享执行及 20 项管道回归通过；用户另已完成本轮 Windows 日志显示、编码和取消复测。

### 发布整理

- .NET 与 Legacy 界面、启动诊断、发布版本文件和说明统一为 v4.8.14；正式界面不显示随机测试后缀。
- 随包新增用户提供并选用的 AV1 颗粒表 `_AV1_Grain_Tables/Netflix_FGS_Dune2.txt`，保留原始文件内容。
- 发布核心从源码重建并校验两处相同的 .NET EXE；新增原生源码与颗粒表加入必需清单。
- 正式 ZIP 排除原生硬件缓存、私有环境、依赖下载、生成 hook、日志、测试目录与本轮交付说明；本地和 Windows runner 共用同一发布核心。

### 验证范围与保留边界

- 用户确认截至 4FH3JQ 的所需测试通过，包括此前逐轮确认的迁移测试；结论只覆盖各说明中实际完成的项目、素材和组合。早期共享同步 G 项未完全测试的样本不能概括为通过。
- 自动检查包含计划/故障注入、真实子进程、软件 FFmpeg、Framework 元数据与成品诊断；它们不代替 Windows GUI、NVENC/Vulkan、真实 SVP、队列和音画同步的逐项实测。
- 保留原有 HDR、三种颗粒、字幕、LUT、电影画幅、反交错、上传副本、AV1 不重编码颗粒及已验证特殊路线的边界。未覆盖的隔行 HDR / 插帧和其他组合仍清晰回退或停止，不静默改变 HDR。
- Legacy GUI、CLI、PS1/BAT 与未迁移特殊执行链继续保留，本版不是完全无脚本版本。两个 .NET 入口切换可能因当前 EXE 路径参与缓存签名而重检测硬件，此非阻塞行为尚未调整。
- UI 排布、LUT 分辨率与颗粒处理性能细化后置。没有因发布说明整理放开新的编码组合。

## v4.8.13 — 2026-10-01

### 新增

* .NET Preview 新增独立 Task Log 与完整日志保存，任务执行日志与界面日志分离，便于定位单次编码和媒体检查问题。
* “日志目录”按钮支持右键清理 FGS 日志；只处理 `Logs\FGS_*.log`，不会删除 Logs 目录或其中的其他文件，正在使用而无法删除的日志会保留。
* 配置新增日志条目限制，默认保留最新 100 个 FGS 日志文件；可设置 0–10000，`0` 表示不限制。创建新的 Session / Task 日志时自动清理超出上限的旧日志。

### 改进与修复

* AV1 媒体颗粒检查增加 bitstream 预检查：先通过 FFmpeg `trace_headers` 读取 `film_grain_params_present`；明确为 0 时显示“未发现 AV1 Film Grain metadata”并跳过 grav1synth inspect，避免普通无颗粒 AV1 触发 TagBits 错误。检测到 Film Grain metadata 时仍沿用原 grav1synth inspect 流程。
* AV1 不重编码添加 / 替换 Film Grain 的独立工作流保持不变；本次 AV1 Inspect 修复只调整媒体颗粒信息检查入口。
* 修复 .NET RichTextBox 日志自动滚动在部分更新时可能触发异常的问题；保留完整日志写入，不因界面日志显示失败影响任务执行。
* 更新随包 OpenSVPFlow `svpflow1_vs.dll`、`svpflow2_vs.dll` 及版本记录；更新产生的 `_OpenSVPFlow\_PluginBackup` 继续作为本机备份目录排除，不进入 Git / 正式发布包。
* `.gitignore` 增加根目录 `/Logs` 与 `_OpenSVPFlow/_PluginBackup/` 运行时目录排除，避免日志和插件更新备份进入版本控制。

## v4.8.12 — 2026-09-30

### 新增

* .NET Preview 增加 AV1、HEVC、x264 三条 Native 单文件编码执行路径；每条路线仅在已覆盖的组合中使用 Native，其他场景继续由现有 Legacy Bridge 处理。
* AV1 Native 支持 Film Preset、Photon ISO（亮度 / 色度）和 Grain Table 元数据颗粒，以及 Digital Grain、FGSIM 像素颗粒；保留 AV1 不重编码添加 / 替换 Film Grain。
* AV1 Native 已覆盖的单文件组合接入色彩校正、黑白、CUBE LUT、Cinematic 画幅、硬字幕、高动态配置、受硬件能力门控的 SFE、自动反交错与 Field-rate 输出、HDR Preserve / HDR→SDR，以及 SDR H.264 上传副本。
* x264 与 HEVC Native 接入各自已验证的单文件编码和颗粒处理路线；x264 包含多遍编码与已验证的插帧路线，HEVC 保留其已覆盖的 HDR、字幕与上传版处理。

### 改进与修复

* 修正 AV1 颗粒信息栏：显示实际选择的亮度 / 色度平面；修复 AV1 不重编码替换颗粒时启动报错。
* 修正 AV1 HDR Preserve + FGSIM 状态显示，避免信息栏错误显示“转 SDR - Hable”；当显式选择 HDR Preserve 而 Native FGSIM 条件不满足时阻止静默回退到会改变 HDR 的 Legacy 路线。
* AV1 Native 新增 HDR Digital Grain、隔行 HDR 与 HDR FGSIM 的已覆盖路径；HDR Preserve 下 H.264 上传副本继续按既有规则跳过。
* x264 Native、HEVC Native、AV1 Native 的对应 Windows 测试组已由用户完成并通过；测试结论只覆盖各测试说明中列出的素材、参数和组合。
* 本版不修改多文件队列、共享预处理、Phase 3.5.8 Bridge 编码处理中状态及 FRUC Vulkan 音画同步共享执行链路；这些仍由原有路径处理。

## v4.8.11

### 新增

* .NET 界面增加首次运行设置：检查 FFmpeg / ffprobe 和 grav1synth 路径；提供指定位置或下载并安装。FFmpeg 可由用户选择是否使用系统 PATH 中的版本。设置版本与快速路径检查共同决定是否再次提示；耗时硬件能力测试继续使用缓存。
* 新增 `--setup-test=missing` 启动参数：首次扫描模拟外部依赖缺失，指定路径后可真实验证；使用独立临时配置，不覆盖日常 `FilmGrain_Config.ini`，测试模式不执行真实安装。
* 可选 OpenSVPFlow 插帧安装采用 `_OpenSVPFlow\.venv`；Python 默认安装在 FGS 的 `_Dependencies` 中，只有用户主动勾选时才尝试系统 Python。插帧环境缺失且用户启用插帧时，.NET 界面提示进入设置。

### 改进与修复

* Grain Plate 输出文件名追加所选颗粒强度（如 `_FG_S35H_STR85`），替代无实际参数含义的 V20 标记；Native HEVC、Native x264 与 Legacy Bridge 命名一致。
* FFmpeg 使用 gyan.dev Full 构建，grav1synth 下载 Windows 修订版的完整运行目录；下载支持本次安装的 HTTP 代理，成功后更新配置中的工具路径。
* VapourSynth 配置保存在 FGS 内的 `_OpenSVPFlow\_UserConfig`，安装验证、硬件能力检测及插帧编码使用相同私有配置，避免写入用户个人 VapourSynth 配置。
* .NET 和正式 PS1 的路径配置窗口在 Grain Plate、LUT 标签旁增加 `[?]`，通过系统默认浏览器打开项目 README 相应章节；加宽标签列，修正中文标签换行。
* Grain Plate 和 LUT 继续作为用户自备素材目录；.NET、正式 PS1 GUI 与 CLI 沿用共享配置及原有编码后端。

## v4.8.10

### 新增

* 正式 ZIP 增加可直接运行的 .NET 图形界面预览版 `dotnet\build\FilmGrain_Studio_NET_Preview.exe`，并附带 C# 源码和本地编译脚本；原 `FilmGrain_Universal_GUI.bat` 仍为正式入口。
* .NET 界面恢复 AV1 / HEVC / x264 编码、AV1 不重编码更换颗粒、媒体信息及 AV1 颗粒检查、字幕、LUT 图库与色彩纠正、路径和高级设置；继续复用已验证的编码 BAT、辅助工具与统一配置。

### 改进与修复

* 编码启动前检查临时目录和输出目录的写入权限与可用空间；找不到完整程序目录时显示明确的启动位置提示。
* .NET 保存 `FilmGrain_Config.ini` 时先写同目录临时文件，再替换原文件；配置键继续与正式 GUI 共用。
* Windows 发布构建从已提交的 .NET 源码编译预览 EXE，并在生成 ZIP 前检查文件存在；dry-run 使用同一构建核心，避免复用本机旧的编译产物。

## v4.8.9

### 新增

* 主界面“电影风格 / LUT 图库”新增独立 **色彩纠正** 功能，支持对比度、亮度、饱和度、Gamma 与黑白模式，并将结果正式接入 AV1、HEVC、x264 及相关 Grain 处理链。
* 新增独立的色彩纠正与 LUT 实时预览窗口：默认视频预览为 720×480，可通过时间线选择任意视频帧；单击按方向逐帧移动、双击直接跳转、拖动滑块连续定位。
* 色彩调整滑杆支持 0.01 步进及数值输入；双击任一滑杆可单独恢复默认值，并可按住按钮临时查看原图。
* 实时预览窗口内可直接打开现有 LUT Gallery，切换当前 LUT，并以 25% / 50% / 75% / 100% 强度叠加预览色彩纠正与 LUT 的最终效果；确认后同步回主界面。
* 高级设置 → 其他新增 **色彩调整使用 1280×700 大界面**；启用后实时预览画面扩大至 960×540，默认仍保持原有紧凑界面。

### 改进与修复

* 新增色彩纠正参数持久化：启用状态、对比度、亮度、饱和度、Gamma 与黑白模式统一保存到根目录 `FilmGrain_Config.ini`；大界面选项也随高级设置保存。
* 色彩纠正窗口内选择的 LUT、启用状态与强度仅在点击“确定”后同步到主界面；点击“取消”不会覆盖原设置，同时保留 Gallery 的最近使用与我的最爱逻辑。
* 调整主界面 LUT 区域布局，缩小“清除”按钮并为其增加说明；该按钮只取消当前 LUT 和关闭 LUT 处理，不会删除 LUT 文件。
* 修复原生时间线滑杆点击可能触发 `Value` 属性异常的问题，改用自绘时间线与独立状态管理；修复部分 Windows 环境中调整滑杆无法识别双击复位的问题。
* 启用色彩纠正的输出文件追加 `_CC` 标识；任务日志记录 Contrast / Brightness / Saturation / Gamma 及黑白状态。

## v4.8.8

- 统一 AV1 / HEVC NVENC Standard 默认编码参数：P7、VBR、10-bit、Full Resolution Multipass、B-frames 4。
- Spatial AQ 默认 Strength 8，Temporal AQ 默认关闭，并统一作用于 AV1 / HEVC。
- NVENC Lookahead 调整为 27。
- 精简高级编码设置中的 AQ 与 H.264 High10 说明。
- 修复 FGSIM 在包含空格、单引号等特殊字符路径下的 shader 路径解析问题。
- Benchmark README 增加 LG OLED DAYDREAMS 演示视频链接。

## v4.8.7

### 新增

* 新增临时目录位置配置，支持源视频目录、系统临时目录和自定义目录。
* 系统临时目录与自定义临时目录统一使用 `FilmGrain_Studio` 子目录保存运行时临时文件，避免直接污染所选目录。
* 新增输出目标目录配置，可继续输出到源视频所在目录，也可指定自定义输出目录；默认行为仍保持输出到源视频当前目录。
* 临时目录与输出目标目录设置统一保存到根目录 `FilmGrain_Config.ini`。
* GUI 与 CLI 共用相同的目录配置核心，AV1、HEVC、x264、H.264 上传版及 AV1 不重编码添加/替换颗粒流程统一遵循对应路径设置。

### 改进与修复

* 增加临时目录和输出目录的路径有效性、写入权限及可用空间检查。
* 批量任务的输出空间检查按当前任务预计总需求进行判断。
* 修复自定义目录以反斜杠 `\` 结尾时，PowerShell 路径验证可能错误失败的问题。
* 路径检查会先规范化用于验证的目录路径，不改变用户实际选择的目标目录。


## v4.8.6 — 2026-09-20

- 配置页新增临时目录策略：默认使用视频当前目录，也可切换到系统临时目录或自定义目录；选择系统临时目录时自定义路径自动禁用。
- 配置页新增输出目录策略：默认继续输出到视频当前目录，也可统一输出到用户选择的自定义目录。
- GUI、CLI、AV1 / HEVC / x264 主线、H.264 上传副本及 AV1 免重编码添加/替换颗粒流程统一读取临时目录与输出目录配置；AV1 最终命名保持在所选输出目录内完成。
- 临时目录与输出目录分别执行路径创建、写入权限与可用空间检查；根据输入文件及处理路线估算所需空间并保留安全余量，空间可能不足时给出明确提示。
- 修复输出目录以反斜杠结尾时传入 Windows PowerShell 检测脚本可能残留非法引号、导致 `CreateDirectory` 报“Illegal characters in path”的问题；AV1、HEVC、x264 三线已完成用户实际测试。
- 用户配置统一收口到根目录 `FilmGrain_Config.ini`：除 FFmpeg / grav1synth / Grain / LUT 路径外，统一保存 GUI 语言、LUT Gallery 智能过滤状态，以及高级设置“编码 / 插帧 / HDR / 其他”中的全部可修改项目。
- 高级设置四个页面分别提供独立“恢复默认”，只恢复当前页面；HEVC Spatial AQ / Temporal AQ、x264 码率模式与 Preset、H.264 High10、OpenSVPFlow 参数、HDR 策略 / Tone Mapping、Cinematic Style 自定义画幅均可持久化。
- 旧版 `Lang\FilmGrain_Language.ini` 仅作为一次性迁移来源；语言选择迁移后由统一配置管理，正式包不再携带该旧配置文件。
- `FilmGrain_Config.ps1` 改为合并式保存，更新某组配置时不覆盖其它已保存项目；GUI、CLI、StudioBridge 与 LUT Gallery 继续共享同一配置来源。
- 正式包随附当前已验证的 OpenSVPFlow `svpflow1_vs.dll`、`svpflow2_vs.dll` 与 `open-svpflow-version.txt`，避免正常使用时重复下载；安装生成的 `.env`、`_PluginBackup` 及本机 `_HardwareCaps.json` 仍作为运行时状态排除。
- 新增 `.gitignore` 管理本机运行状态，并将根目录 `release.bat` 调整为仅本地使用的发布工具，不再由 Git 跟踪，也不进入 Stable ZIP。
- 正式发布脚本同步校验统一配置、OpenSVPFlow 插件与运行时排除规则；继续使用 Windows Server 2022 Release 工作流，不创建、切换或合并分支。
- 本次配置持久化与界面行为已经过用户实际测试；AV1 / HEVC / x264 编码核心、Grain 算法、HDR / LUT / 反交错 / 插帧处理链及 AAC 256k 策略不做额外重构。

## v4.8.5 — 2026-09-19

- 高级设置 → 编码正式加入 HEVC AQ 手动控制：**Spatial AQ 0 / 4 / 8 / 10 / 12 / 15**，默认继续为 **8**；`0` 表示关闭 Spatial AQ。
- **Temporal AQ** 保持独立复选框，默认继续开启；实际启用仍受 HEVC 硬件能力检测结果约束。
- HEVC AQ 选项仅影响 HEVC 主编码；AV1、x264 与 H.264 上传副本继续沿用原有 AQ 逻辑，不调整码率、Grain、HDR、OpenSVPFlow、反交错或 AAC 256k。
- 正式版基于已完成实际编码/截图对比的 `v4.8.4_AQTEST_Q8N4R` 控件实现，仅扩展 Spatial AQ 档位并恢复正式版本标识；用户决定不再进行额外测试。
- GUI 正式版本号与发布包更新为 `v4.8.5` / `FilmGrain_Studio_v4.8.5_Stable.zip`。

## v4.8.4 — 2026-09-19

- 主界面“编码方式”下拉菜单的三条主编码路线简化为 **AV1 / HEVC / x264**，不再把 grav1synth、扫描 Grain 或默认 VBR 模式写进编码器名称，避免与可独立选择的 Grain 方式混淆。
- 简体中文与英文语言资源同步更新；硬件不可用状态仍保留明确提示，但不再把主线名称绑定到某一种颗粒实现。
- **AV1 不重编码 · 添加/替换胶片颗粒** / **AV1 No Re-encode · Add/Replace Film Grain** 特殊工作流名称保持不变。
- 本次仅调整 GUI 显示文字与版本号；内部编码器索引、GUI / CLI 共用 StudioBridge、颗粒算法、码率、输出命名、AAC 256k 及其它已验证编码逻辑均未修改。
- 多语言测试包 `v4.8.3 TEST H7Q2M` 已通过用户实际测试；正式 GUI 与发布包更新为 `v4.8.4` / `FilmGrain_Studio_v4.8.4_Stable.zip`。

## v4.8.3 — 2026-09-19

- 高级设置 → 编码 → x264 码率模式新增 **VBR 3-Pass**，严格按 `Pass 1 → Pass 3 → Pass 2` 执行；默认继续使用 VBR 1-Pass。
- GUI / CLI、Grain Plate、Digital Grain、FGSIM、OpenSVPFlow 以及 AV1 / HEVC 的 H.264 上传副本同步支持 3-Pass；preset、tune grain、自动码率、High Motion、VBV 与 AAC 256k 等既有参数保持不变。
- 非默认 3-Pass 输出追加 `_3PASS`；中间遍失败会立即停止并清理 passlog，FGSIM 多遍第一遍失败会正确保留返回码。
- 统一 AV1 / HEVC / x264 主输出及 H.264 上传副本的文件名顺序，按 GUI 设置面板排列编码方式、编码参数、颗粒及参数、LUT、HDR / 字幕等其它标识。
- AV1 无重编码添加 / 替换 Film Grain metadata 兼容旧版与当前输出名称；重复替换只更新颗粒标识，并保留单个 `_ADDED` / `_REPLACED` 后缀。
- 3-Pass 与新命名均已通过用户实际测试；正式 GUI 版本号与发布包更新为 `v4.8.3` / `FilmGrain_Studio_v4.8.3_Stable.zip`。

## v4.8.2 — 2026-09-18

- 正式集成 FGS Benchmark v1.0：`Utils/FGS_Benchmark.cmd` 与配套 PS1 调用既有 StudioBridge，提供 B01–B09、Q01–Q03 完整 12 项测试矩阵。
- 自动采集环境、源信息、完整流程耗时、输出帧数、处理 FPS、MPix/s、文件大小、平均码率和实时倍速，生成 CSV 与 Markdown 报告；按指定的 0 起始帧号生成同帧 PNG，AV1 截图启用原生颗粒解码。
- 仓库新增两组实测记录：Taylor Swift - Look What You Made Me Do 片段第 313 帧、LG OLED DAYDREAMS 片段第 543 帧。两组均在用户 RTX 4080 / FGS v4.8.1 环境下完成 12/12 测试；这些记录保留原始测试版本，不改写为 v4.8.2。
- Benchmark 使用说明并入主 README 和 `benchmark/README.md`，变更记录统一由本 CHANGELOG 维护，不另行维护独立 Benchmark README/CHANGELOG。
- Windows 发布流程排除整个 `benchmark/` 目录，并校验 Benchmark CMD/PS1 必须入包、实测目录不得入包；截图、报告及测试视频不增加正式包体积。
- 保留已验证 Benchmark 脚本原样，不修改 StudioBridge、GUI/CLI 编码核心或 AV1 / HEVC / x264 参数；AAC 仍为 256k。
- GUI 状态版本与正式发布包更新为 `v4.8.2` / `FilmGrain_Studio_v4.8.2_Stable.zip`。

## v4.8.1 — 2026-09-18

- 重新整理 `README.md`：README 只维护当前版本的功能说明、工作原理、设置方式、使用建议与已知限制，不再重复记录逐版本更新流水；历史版本变化统一由 `CHANGELOG.md` 维护。
- 重新梳理 AV1 / HEVC / H.264 三条主编码路线，以及 AV1 Film Grain metadata、真实扫描 Grain Plate、Digital Grain、GPU Film Grain (FGSIM) 四类颗粒方式；同步整理 HDR、LUT、反交错、OpenSVPFlow、字幕、码率、上传母版、多语言、路径配置与工具包结构说明。
- 保留并继续以用户补充完善后的 v4.8.0 CHANGELOG 作为正式版本历史基准。
- GitHub Release 页面统一使用中文，并采用与 README 一致的产品说明口径；README 负责“当前功能怎么用”，CHANGELOG 负责“版本发生了什么变化”。
- 完整继承 v4.8.0 的程序文件与已验证功能；本版不修改 StudioBridge、AV1 / HEVC / x264、FGSIM、Digital Grain、Grain Plate、HDR、LUT、OpenSVPFlow、反交错、码率、字幕、容器或 AAC 256k 编码逻辑。
- 正式版本号与发布包更新为 `v4.8.1` / `FilmGrain_Studio_v4.8.1_Stable.zip`。

## v4.8.0 — 2026-09-18

- 正式加入 简体中文 / English 多语言界面。
- GUI 文本从程序逻辑中抽离到 Lang\\zh-CN.ini 与 Lang\\en-US.ini，右上角可选择界面语言，保存后重新打开 Studio 生效；缺失键自动回退简体中文。
- 编码器、码率模式、CLI 参数、配置协议与输出命名继续使用固定内部标识，语言切换不改变 AV1 / HEVC / x264 / FGSIM / HDR / LUT / OpenSVPFlow 编码逻辑。
- 主界面、动态下拉框、媒体信息、Tooltip、字幕、路径配置及常用提示均完成双语化；英文界面使用独立的默认/最小窗口宽度，避免较长英文文本压缩右侧控件。
- Windows PowerShell 5.1 语言枚举兼容性也已修复并纳入发布 smoke test。

## v4.7.5 — 2026-09-18

- 颗粒模式统一为单一的 **GPU Film Grain (FGSIM)** 项，界面不再分别显示 Light / Medium / Heavy；FGSIM 内部仍映射已经验证的 Light `0.10`、Medium `0.20`、Heavy `0.30` 三档，不调整核心算法、shader、filter graph 或颗粒效果。
- Digital Grain、Grain Plate 与 GPU Film Grain (FGSIM) 统一使用 **Film Grain Strength** 滑杆；Digital Grain 继续控制 Fast Noise 强度，Grain Plate 继续控制混合比例，FGSIM 根据滑杆映射 Light / Medium / Heavy。
- 修复 FGSIM 与 BWDIF Vulkan 同时启用时的 `Only one filter device can be used` 错误；BWDIF Vulkan 与 libplacebo 统一复用 FGSIM 已创建的 `vk` filter device，不再创建 `deintvk` 或追加第二个 `-filter_hw_device`。
- 仅调整 UI 参数传递与 HEVC + FGSIM 的编码参数选择；AV1、x264 Grain、普通 HEVC VBR、Digital Grain、Grain Plate、输出容器、AAC 256k、插帧、LUT、HDR 及已验证 FGSIM pipeline 保持原样。
- 正式包版本号统一为 `v4.7.5`，清理测试构建标识与测试说明文件。

## v4.7.0 — 2026-09-16

- 正式加入 **数字颗粒 · Fast Noise**，作为 AV1 / HEVC / H.264 x264 三条主编码线共用的像素颗粒引擎；不依赖外部 Grain Plate，也不替换既有 AV1 Film Grain metadata 或真实扫描 Grain 路线。
- 数字颗粒强度改为连续滑杆 `0.10–1.00`，默认 `0.55`；实测参考为 `0.30` 轻微、`0.40` 轻、`0.55` 中等、`0.68` 约接近 HEVC CT35 85%、`0.75+` 明显/偏重。
- SDR 数字颗粒采用 Fast Noise + 亮度相关 Mask 的约 1.333× 合成路线；1080p / 1440p 实测相对早期 GEQ 参考实现约有 3× 滤镜性能优势。
- AV1 / HEVC HDR Preserve 下新增 10-bit 数字颗粒路径：只修改 Y 亮度平面，U/V 色度保持不变；修复测试期 `alphamerge/overlay` 导致 HDR 主画面被协商到 8-bit、画面变暗且颗粒失效的问题。
- 高级设置新增 **HDR 处理策略**：`自动：仅不兼容流程转 SDR`（默认）、`保持 HDR`、`强制转换为 SDR`。
- 新增 HDR→SDR Tone Mapping fallback，默认使用 Hable，可选 Mobius / Reinhard / Gamma / Linear / Clip；自动模式在 x264、BT.709 LUT、OpenSVPFlow 或 H.264 上传版等 SDR-only 流程出现时，先将 PQ/HLG 输入转换为 BT.709 SDR，再进入原有处理链。
- HDR→SDR 使用源目录随机后缀的 10-bit HEVC Main10 无损工作文件，避免缓存冲突；完成或失败后统一清理。修复测试期工作文件路径在 CMD 括号块中提前展开、激活子程序标签缺失/结构错误等问题。
- AV1 HDR 数字颗粒已完成用户侧实际验证；HDR→SDR + LUT 场景完成用户侧实际验证。
- GUI 右下角正式版本号更新为 `v4.7.0`；用户界面统一使用“数字颗粒”命名，不再显示 Beta / TEST 构建标识。
- 正式包移除 v4.7.0 Beta/HDR2SDR 测试说明与临时构建标签；README / CHANGELOG / README_FilmGrain_Studio / README_Toolkit / STABLE_BASELINE 同步更新。
- 延续 AAC 256k、GUI/CLI 共用 StudioBridge、HDR Preserve、LUT Gallery、AV1 SFE、OpenSVPFlow、字幕、Cinematic Style、Batch Summary 与其它已验证编码参数。

## v4.6.3.1 — 2026-09-12

- 修复 v4.6.3 正式 ZIP 由 Linux/Ubuntu runner 打包后，Windows 脚本换行格式不稳定的问题；该问题可导致 CMD 出现标签明明存在却提示 `The system cannot find the batch label specified`。
- v4.6.3.1 不修改 AV1 / HEVC / x264、LUT Gallery、HDR Preserve、Grain、OpenSVPFlow、字幕、码率、AAC 256k 或其它编码参数；功能内容与已验证的 v4.6.3 完全一致。
- 正式 FGS Release 固定使用 Windows Server runner；最终 ZIP 内 BAT/VBS/CMD 强制 CRLF + 无 BOM，PS1 强制 UTF-8 BOM + CRLF。
- 发布门禁对最终 ZIP 解压后的全部 BAT/VBS/CMD/PS1 检查换行、BOM、PS1 中文弯引号、BAT `^` 行尾空格，以及静态 `goto/call :label` 目标。
- AV1 + LUT 路线已使用 Windows CRLF 测试包 M8Q4X 完成用户侧实际验证。

## v4.6.3 — 2026-09-12

- LUT Gallery 新增 **“更新预览图”**，直接在图库中同步 LUT 预览，不再需要手动进入 Utils 运行批处理工具。
- 更新模式只补建新增或缺失的 LUT 预览；现有“更换参考图”继续保持选择新参考图并全量重建的原有行为。
- 删除同步采用保守安全策略：仅删除旧 Gallery 索引中明确记录、且源 LUT 已确认不存在的单个 `*_preview.jpg`；对应 Gallery 缩略图按完整预览路径哈希精确删除。
- 禁止递归删除预览目录；父目录仅在确认已经为空时使用非递归 `Directory.Delete(path, false)` 删除，`_LUT_PREVIEWS` 根目录与缩略图缓存树均受保护。
- 更新完成后 Gallery 立即重新加载，顶部 `匹配 / 共` 数量无需重新打开即可刷新；左下角显示本次 `新增 X / 删除 Y / 当前共 Z`。
- LUT Gallery UI 调整：`禁用 LUT` 移至底部并放在“使用选中的 LUT”之后；“更新预览图”位于“更换参考图”之后；分页控件整体右对齐；文件夹下拉框间距修正；智能过滤状态简化为 `智能过滤 X`。
- 本次功能经新增 LUT、删除 LUT 与 UI 刷新实际测试通过；AV1 / HEVC / x264 编码参数、HDR Preserve、Grain、OpenSVPFlow、字幕、AAC 256k 与 H.264 上传版逻辑均未修改。

## v4.6.2.1 — 2026-09-12

- 修复 AV1 / HEVC “同时生成 H.264 上传版”在手动码率模式下可能错误提示 `Invalid Studio H.264 upload bitrate` 的问题。
- Studio GUI 已完成整数范围校验后，StudioBridge 不再对 `FG_UPLOAD_BITRATE` 重复调用第二套 PowerShell/CMD 校验，而是直接使用同一组已验证的 `FG_UPLOAD_BITRATE / FG_UPLOAD_MAXRATE / FG_UPLOAD_BUFSIZE`。
- 手动上传码率继续统一采用平均码率、`maxrate = 3×`、`bufsize = 6×`；例如 10000 kbps 对应 10000k / 30000k / 60000k。
- AV1 与 HEVC 的 H.264 上传副本共用同一修复分支；x264 主输出不创建重复的 H.264 上传副本。
- AV1 / HEVC / x264 三条主编码线现有手动码率仍走共享 `FG_BITRATE / FG_MAXRATE / FG_BUFSIZE` 路径，本次不修改其编码参数、自动码率、HDR、Grain、LUT、OpenSVPFlow、字幕或 AAC 256k 行为。
- 修复已由用户在 v4.6.2_H264UploadBitrate_TEST_K7M4Q 测试包上验证通过。
- 正式发布恢复干净版本号与文件名，不包含 TEST_K7M4Q 测试标记。

## v4.6.2 — 2026-09-11

- 正式加入 **HDR Preserve**，覆盖 HEVC Main10 与 AV1 Main10。
- HDR 输入自动检测 BT.2020 + PQ / HLG，并保持 Primaries / Transfer / Matrix / Range。
- HEVC NVENC 正式强制 `p010le`，修复 Main10 Profile 但实际 8-bit 的问题。
- AV1 继续使用 `p010le + highbitdepth=1`。
- 最终 HDR 输出增加 FFprobe 信号校验；验证失败不保留错误成片。
- 源文件原本存在的 Mastering Display / MaxCLL / MaxFALL 按现有 FFmpeg/NVENC 路径保留；源本来缺失时不伪造。
- 当前 HDR Preserve 安全旁路 OpenSVPFlow YUV420P8、H.264 x264 主输出、H.264 上传版与现有 LUT 处理链。
- GUI 选中单个 HDR 文件并完成媒体探测后，OpenSVPFlow、H.264 上传版与 LUT 区域会视觉灰显；切回 SDR 自动恢复，编码核心仍按文件执行安全旁路。
- HEVC HDR10/PQ 与 AV1 HDR 均完成用户侧实际测试；10-bit、BT.2020、PQ、画面色彩及源静态 HDR10 metadata 保持正常。
- LUT Gallery 新增 **智能过滤**。
- 分类扩展为 `Technical / Combined / Creative / Keep`，仅高置信度纯 `Technical` 被隐藏。
- 新增跨文件 Creative Family 识别：同一创意 Look 存在 S-Log3 / V-Log / LogC / Rec.709 等多输入版本时，优先判为 Combined 并保留。
- Kodak 2383/2393、Film Print / Film Tone / Film Boost / ETERNA 等创意证据优先保留。
- 智能过滤扫描结果写入 `_LUT_PREVIEWS\_LUT_SMART_FILTER_REPORT.csv`。
- LUT Gallery UI 小修：`无 / 禁用 LUT` 缩短为 `禁用 LUT`，状态区域加宽，使隐藏数量更易完整显示。
- 正式发布包保留当前整理的公开 AV1 Grain Table 集合，按 720p / 1080p / 1440p / 2160p 分类，并补充上游来源说明。
- 正式包清理 `_HardwareCaps.json`、`LUT_Reference_Current.jpg`、OpenSVPFlow 本机 DLL/version state/`_PluginBackup` 等运行时状态。
- GUI 底部正式版本标识更新为 `v4.6.2`。
- README / CHANGELOG / README_FilmGrain_Studio / README_Toolkit / STABLE_BASELINE 同步更新。
- 正式版不包含 HDR/LUT Smart Filter 测试 Patch、HOTFIX 文件名或测试标记。

## v4.6.1 — 2026-09-11

- Film Grain Studio 正式加入专用 FGS 应用图标；主窗口标题栏与 Windows 任务栏统一显示红色 FGS 图标，不再使用 PowerShell 默认图标。
- 任务栏图标通过独立 `AppUserModelID`、`RelaunchIconResource` 与窗体 Icon 协同设置，继续沿用现有 VBS 隐藏 PowerShell 启动方式，不引入额外 Launcher EXE。
- `_OpenSVPFlow` 新增正式 `01_Update_OpenSVPFlow.bat` / `Update_OpenSVPFlow.ps1`：自动查询 `Z1xus/open-svpflow` 最新 Release，下载 Windows x64 ZIP，并在替换前后执行 CPU 与 GPU/OpenCL smoke test。
- 更新器在替换 `svpflow1_vs.dll` / `svpflow2_vs.dll` 前自动备份当前插件到 `_OpenSVPFlow\_PluginBackup`；安装后验证失败会自动回滚。下载临时目录使用随机后缀并限制安全清理范围。
- 更新器记录 `Plugins\open-svpflow-version.txt`，后续再次运行时若已是最新 Release 则不修改文件。
- `00_Setup.bat` 继续保留已验证的固定版本首次安装职责，不改既有插帧参数与编码链；v4.6.1 不修改 AV1 / HEVC / x264、SFE、Grain、LUT、字幕、反交错、码率、Batch Summary 或 MPEG-TS 同步逻辑。
- 正式版恢复干净文件名和 `v4.6.1` 标识，不包含图标 TEST、SVPFlow Benchmark 或 OpenSVPFlow TEST 更新器；README / CHANGELOG 继续分离维护。

## v4.6.0 — 2026-09-11

- 正式加入 **AV1 NVENC 多引擎并行 / Split Frame Encoding (SFE)**。主界面“速度 / 质量”下方新增 **“多引擎并行 ×N”**，Tooltip 显示 `NVENC: Split Frame Encoding (SFE)`。
- `×N` 由 NVIDIA NVENC 能力检测决定，不按 GPU 型号硬编码；RTX 4080 实测为 ×2。StudioBridge 仅在能力满足时追加 `-split_encode_mode N`，GUI / CLI 继续共用同一编码核心。
- SFE 仅在 **AV1 Standard / AV1 UHQ** 允许启用；AV1 FAST、HEVC、H.264 x264 Grain 与 AV1 不重编码模式自动灰显并取消勾选。RTX 4080 实测 Standard / UHQ 完整流程有实际加速，FAST 与 HEVC Grain 路线不纳入启用范围。
- SFE 新增 **grav1synth 0.2.2+** 依赖检测。低于 0.2.2、版本无法识别或路径不可用时，“多引擎并行”自动禁用；Hardware Caps 缓存签名同时记录 grav1synth 路径、文件状态与版本。
- 配合 grav1synth v0.2.2 修复 NVENC SFE 输出中的 standalone `OBU_FRAME_HEADER / OBU_TILE_GROUP` 兼容问题，AV1 FAST / Standard / UHQ 的 SFE 测试均可完成 Film Grain 注入、转封装与最终 Header 验证。
- 修复 **隔行素材 + OpenSVPFlow 插帧** 的运行错误。OpenSVPFlow 仍保持 progressive-only；逐行输入继续使用 OpenSVPFlow 60 fps，隔行输入则按文件自动旁路 OpenSVPFlow，并使用现有 Field-rate 反交错路线，例如 29.97i → 59.94p、25i → 50p。
- 混合批量任务支持逐文件判断 progressive / interlaced；不增加额外中间视频，也不增加第二次转码。反交错算法仍可使用 BWDIF Vulkan、BWDIF CUDA 或 W3FDIF Complex。
- 保持 v4.5.2.2 的 Batch Summary `Started / Completed / Elapsed` 兼容性修复、AAC 256k 统一策略、LUT / Grain / 字幕 / Cinematic / H.264 上传版、MPEG-TS 时间戳同步与其它已验证编码参数不变。
- 正式版恢复干净版本标识 `v4.6.0`，不包含 TEST 构建文件；README / CHANGELOG 继续分离维护。

## v4.5.2.2 — 2026-09-10

- 修复 v4.5.2 在部分 Windows / PowerShell 环境中 Batch Summary 的 `Started`、`Completed`、`Elapsed` 同时显示 `Unavailable` 的兼容性问题。
- 计时实现改为分别获取开始 UTC ticks、开始本地时间、结束本地时间与总秒数，不再把多个返回值拼接到同一行后交给 `for /f` 二次拆分，降低 CMD / PowerShell 多层引号与分隔解析差异带来的失败概率。
- `Elapsed` 只从 PowerShell 获取纯整数秒数，再由 BAT 统一格式化为累计 `HH:mm:ss`；开始 / 完成时间仍显示本机本地时间。
- 新增 `%DATE% / %TIME%` 纯 BAT 后备计时路径：当 PowerShell 时间命令无法正常返回时，仍可给出开始时间、完成时间与批次耗时，避免直接回落为三项 `Unavailable`。
- 修复继续位于 GUI / CLI 共用的 `FilmGrain_Universal_HEVC_AV1_StudioBridge.bat`，两种入口统计口径一致。该修正版已在用户的笔记本与台式机上完成实际测试。
- 除 Batch Summary 计时兼容性外，不修改 AV1 / HEVC / x264 编码参数、Grain、LUT、字幕、反交错、OpenSVPFlow、H.264 上传副本、AAC 256k 或其他已验证处理逻辑。
- 正式发布恢复干净版本标识 `v4.5.2.2`，不包含测试构建标识、测试更新器或临时备份文件；README 与 CHANGELOG 继续分离维护。

## v4.5.2 — 2026-09-10

- GUI / CLI 共用的 **Batch Summary** 新增 `Started`、`Completed`、`Elapsed` 三项，批处理结束后可直接查看本批任务的开始时间、完成时间与实际总耗时。
- 计时起点位于全部编码参数确认完成、正式进入 Batch 处理之前；终点位于最终 `:FINISHED` 汇总入口，因此主编码以及任务实际启用的 OpenSVPFlow、x264 2-Pass、H.264 上传副本等后续阶段均计入同一总耗时。
- `Started / Completed` 使用本机本地时间显示为 `yyyy-MM-dd HH:mm:ss`；`Elapsed` 使用 UTC ticks 计算时间差并显示为 `HH:mm:ss`，跨午夜不会导致耗时统计错误，超过 24 小时时小时数继续累计。
- 计时逻辑只加入 GUI / CLI 共用的 `FilmGrain_Universal_HEVC_AV1_StudioBridge.bat`，两种入口保持同一统计口径，没有复制第二套编码核心。
- 本功能已完成用户侧实际测试；v4.5.1 的 AV1 / HEVC / x264、码率策略、Grain、LUT、字幕、反交错、OpenSVPFlow、上传副本及音频处理逻辑均未修改。
- 正式发布恢复干净版本标识 `v4.5.2`，不包含 BatchTime 测试更新器、测试构建名或临时备份文件；README 与 CHANGELOG 继续分离维护。

## v4.5.1 — 2026-09-09

- H.264 x264 Grain 的默认编码策略由 `preset slow + tune grain + true 2-pass` 调整为 **`preset faster + tune grain + VBR 单次`**；该组合已完成用户侧实际测试，显著降低日常 x264 Grain 编码耗时。
- 高级设置 → 编码新增 **x264 码率模式**：`VBR 单次（默认 / 推荐）` 与 `VBR 2-Pass`。2-Pass 完整保留，供需要更精确平均码率 / 文件大小分配的任务主动选择，不再作为 Film Grain 保留的强制条件。
- 高级设置 → 编码新增 **x264 Preset**：`Faster（默认 / 推荐）`、`Medium`、`Slow`；三档均继续固定使用 `tune grain`，自动码率、高动态、`maxrate = 3×`、`bufsize = 6×`、10-bit 前处理 / 8-bit dither 与 High10 逻辑保持不变。
- H.264 x264 Grain 主线与 AV1 / HEVC 的“同时生成 H.264 上传版”统一读取同一组 x264 Preset / Pass 设置；上传副本继续固定 High 8-bit，High10 仍只作用于 H.264 主输出。
- GUI 与 CLI 同步支持新的 x264 Preset / Pass 选择；默认 Faster + VBR 单次输出保持干净正式文件名，仅在选择 Medium / Slow 或 2-Pass 时追加参数识别后缀，避免非默认参数成片与默认成片互相误判为已存在。
- 独立 `Utils\AV1_FilmGrain_Bake_for_Social_Upload.bat` 不在本次改动范围内，继续保留其已验证的 `slow + tune grain + 2-pass` 独立工具策略。
- 正式发布基于用户验证通过的 v4.5.1 测试版，移除测试构建标识与测试说明；AV1 / HEVC 编码参数和既有处理链未作修改。

## v4.5.0 — 2026-09-09

- **H.264 x264 Grain 正式升级为第三条主编码线**，与 AV1 NVENC、HEVC NVENC 同级；复用扫描 Grain / LUT / Cinematic / 字幕 / 反交错 / OpenSVPFlow 前处理，最终使用 `libx264 / preset slow / tune grain / true 2-pass`。
- H.264 默认保持 10-bit 前处理到最终编码边界，再输出兼容性更好的 High Profile 8-bit；能力探测通过时使用 error-diffusion dither。高级设置新增 **H.264 High10（实验）**，默认关闭，启用后使用 `yuv420p10le / High 10 Profile`。
- AV1 / HEVC / H.264 三条主线统一加入**可见的自动码率策略**：按编码器 + 输出分辨率 + 最终 FPS + 高动态状态计算，主界面直接显示实际 kbps，任务日志同步打印分辨率档位、60 fps 基准、FPS 系数、`b:v`、`3× maxrate` 与 `6× bufsize`；取消自动后尊重用户手动码率。
- 统一 60 fps 自动码率基准：普通动态 AV1/HEVC/x264 分别为 720p `3.5/4/5M`、1080p `5/6/7.5M`、1440p `7/8/10M`、2160p `10/12/15M`；高动态分别为 `6/7/10M`、`9/11/15M`、`12/15/20M`、`18/22/30M`。
- FPS 系数采用适合颗粒素材的非线性联动：24≈0.60、25≈0.62、30≈0.70、50≈0.90、60=1.00、120≈1.65，中间值插值；Cinematic 裁剪、Field-rate 与 OpenSVPFlow 最终尺寸/FPS 均参与实际计算。
- 全局 **“高动态”** 统一控制三条主线：除提高自动码率外，AV1 / HEVC NVENC 在实际能力允许时使用 Lookahead 32、Fullres Multipass、adaptive B 与 scene-cut；x264 在探测支持时使用 `b_strategy 2`，并继续保留 `slow + tune grain + 2-pass`。
- HEVC / AV1 的 **“同时生成 H.264 上传版”** 淘汰旧 NVENC 固定码率和 x264 Tier 选择，统一固定为 x264 Grain 8-bit；上传副本拥有独立的自动/手动码率框，但与主线 x264 Grain 共用分辨率 / 最终 FPS / 高动态策略，VBV 继续使用 3× / 6×。High10 不作用于上传副本。
- H.264 主线、High10、HEVC、AV1、OpenSVPFlow 插帧及相关组合功能已完成实际用户侧测试；v4.4.3 的 MPEG-TS OpenSVPFlow A/V 同步修复和 v4.4.5 的插帧 + H.264 上传复用逻辑保持不变。
- 正式发布包恢复干净版本标识 `v4.5.0`，移除测试说明 / TEST 构建标签；README 与 CHANGELOG 继续分离维护。

## v4.4.5 — 2026-09-09

- OpenSVPFlow 60 fps 插帧开启时，GUI / CLI 不再禁用 **“同时生成 H.264 上传版”**，插帧与上传母版可以在同一任务中完成。
- AV1 + OpenSVPFlow 上传路线继续复用最终 AV1 主成片，由 `libdav1d` 将 AV1 Film Grain metadata 合成为真实颗粒像素后再生成 H.264，不重复运行插帧。
- HEVC + OpenSVPFlow 新增专用上传分支：直接复用已经完成 60 fps 插帧、扫描 Grain、LUT、Cinematic 与字幕处理的最终 HEVC 主成片，再生成 H.264；不再次运行 OpenSVPFlow，也不重复渲染 Grain / LUT / 画幅 / 字幕。
- 未启用 OpenSVPFlow 的 HEVC 上传路线保持 v4.4.4 既有逻辑，仍从原始视频直接重走 Grain / LUT / 反交错 / Cinematic 处理链，避免普通流程从主 HEVC 成片二次转码。
- H.264 上传质量与码率规则保持不变：NVENC P7 三档，以及 `libx264 / preset slow / tune grain / 2-pass` 三档；x264 继续按 FPS + 分辨率 + 动态系数联动，VBV 为 `maxrate = 平均码率 × 3`、`bufsize = 平均码率 × 6`。
- H.264 上传音频继续统一为 **AAC 256 kbps / stereo / 48 kHz**；v4.4.3 已验证的 `.ts / .mts / .m2ts + OpenSVPFlow` A/V 时间戳同步修复保持不变。

## v4.4.4 — 2026-09-09

- 更新独立 `Utils\AV1_FilmGrain_Bake_for_Social_Upload.bat`：H.264 上传编码由旧 `h264_nvenc` 路线同步为 **libx264 / preset slow / tune grain / 2-pass**，与 Studio 已验证的 x264 Grain 高质量策略保持一致。
- 独立工具新增输入编码探测：AV1 使用 `libdav1d` 将 Film Grain metadata 合成为真实颗粒像素；HEVC 等输入使用 FFmpeg 自动解码，修复 HEVC 成片被强制交给 libdav1d 后持续出现 `Unknown OBU type` 并转换失败的问题。
- x264 独立上传工具同步 Studio 的推荐 / 高质量 / 极高三档，以及普通动态 0.5× / 高动态 1.0× 预算；码率按实际 FPS + 分辨率 + 动态系数联动，VBV 保持 `maxrate = 平均码率 × 3`、`bufsize = 平均码率 × 6`。
- 独立上传工具重新接回项目统一 `FilmGrain_Config.ini` / `FilmGrain_Config_Load.bat` 路径配置，不在正式版中保留测试阶段的 FFmpeg 硬编码路径。
- H.264 独立上传音频恢复并统一为 **AAC 256 kbps / stereo / 48 kHz**。
- 其余 v4.4.3 已验证的 OpenSVPFlow MPEG-TS 时间戳同步、GUI / CLI 编码核心及 Film Grain 功能保持不变。

## v4.4.3 — 2026-09-08

- 修复 **OpenSVPFlow + MPEG-TS 系列输入** 的音画同步问题。
- 支持 `.ts` / `.mts` / `.m2ts` 在启用 OpenSVPFlow 插帧时自动检测源视频与音频起始时间戳，并保留原始 A/V 相对时间关系。
- HEVC + OpenSVPFlow 与 AV1 + OpenSVPFlow 均完成实际测试验证。
- 该时间轴修正仅作用于 MPEG-TS 系列输入且仅在 OpenSVPFlow 启用时生效，MP4 / MKV 等普通容器以及非插帧流程保持原稳定路径。
- 修复源于 VSPipe 重建视频时间轴从 0 开始时，丢失 MPEG-TS 原始 PTS 偏移的问题。

本文件记录正式发布版本的主要变化。`README.md` 只维护当前版本功能与使用说明，不再重复版本更新摘要。

## v4.4.2 — 2026-09-07

- 正式加入 **OpenSVPFlow GPU 60 fps 插帧**：本地 `_OpenSVPFlow` 运行环境由 `00_Setup.bat` 一次性安装，固定 VapourSynth R79、BestSource 21.0 与 `open-svpflow nightly-20260804-5ef4260`；能力检测通过实际 CPU / GPU/OpenCL smoke test 决定是否启用，不按 GPU 型号硬编码。
- 主界面新增 **“平滑 / 自动平衡”** 两种插帧模式：默认平滑对应 `scene.mode=0`，自动平衡对应 `scene.mode=3`；默认继续使用已验证的 Algo 13、`Super pel=1 / gpu=1 / full=true` 与 EncodeGUI-inspired Analyse profile。
- 右上角新增独立 **“高级…”** 设置窗体，按“编码 / 插帧 / 其他”分类；当前插帧高级项支持 SmoothFps Algo、Analyse Profile、Artifact Mask Area，并提供恢复推荐值。常用项继续留在主界面，后续高级参数统一收口到该窗体。
- OpenSVPFlow 处理使用 **VSPipe Y4M → FFmpeg 管道**，HEVC 与 AV1 主链均避免生成巨大中间视频；新增 SVP 路线输出 / AV1 中间文件 FFprobe 验证，避免 Windows CMD 管道错误码掩盖 FFmpeg 失败。HEVC + OpenSVPFlow + LUT + Grain 已完成实际测试。
- OpenSVPFlow 与自动反交错 / 普通电影帧率选择互斥；启用后输出帧率由 OpenSVPFlow 接管为 60 fps。当前版本仅接受逐行输入，H.264 上传副本在插帧启用时暂时关闭；已验证插帧路径内部为 YUV420P8，因此定位为逐行 SDR 插帧，不作为 HDR / 端到端 10-bit 保真链。
- Studio UI 以约 **1320×960** 客户区与 32 / 35 / 33 三列布局作为新基线；GPU、驱动、FFmpeg、配置缓存及 AV1 / UHQ / HEVC-Vulkan / OpenSVPFlow 能力统一移入最底部单行 StatusStrip，最右侧显示版本/构建标识。
- 修复启动后在未勾选插帧时“输出帧率”仍被错误灰化的问题：现在只有当前选中素材被明确检测为隔行时才锁定 Field-rate；逐行 / unknown 素材保持帧率下拉可用。
- 文件列表启用原生 ToolTip；长文件名即使在列宽中被截断，鼠标悬停仍可查看完整文件名。
- 测试 / RC / 临时 Bugfix 构建的右下角版本栏使用完整构建标识和随机防缓存后缀；正式发布恢复干净版本号 **`v4.4.2`**。
- 正式包移除测试期 `FilmGrain_Studio_DEBUG.bat` 与 `README_OpenSVPFlow_TEST.txt`，README / CHANGELOG 分离维护；PS1 继续使用 UTF-8 BOM，并在发布前确认不存在 `“ ” ‘ ’` 四种可能导致 Windows PowerShell 5.1 误解析的中文弯引号。

## v4.4.1 — 2026-09-06

- 将 **现成 AV1 Grain Table（影视 / Photon）** 从测试支线正式纳入 Studio：支持递归加载 `.tbl / .txt`，普通 AV1 重编码与“AV1 不重编码 · 添加/替换胶片颗粒”统一复用同一 Grain Table。
- `_AV1_Grain_Tables` 按 `720p / 1080p / 1440p / 2160p` 分辨率分类；GUI 默认只显示与源视频最接近的档位，右侧无文字复选框可切换为显示全部分辨率，ToolTip 显示当前自动匹配档位。
- 同一分辨率档位内支持解析 `3840x1600 / 3840x2160` 等实际宽高并按与源视频尺寸的接近程度优先排序，改善 1440p / 4K 电影画幅 Grain Table 的选择效率。
- 修复 Grain Table 分支 GUI 日志中的中文路径乱码：后台 CMD、临时结果文件与 .NET 日志读取统一按 UTF-8 处理。
- 修复 AV1 不重编码反复添加/替换颗粒时输出文件名继续叠加旧 `_AV1GS_... / _AV1FG_...` 标签的问题；现在只替换 Grain 标签并保留既有编码信息，避免文件名无限增长。
- 全项目凡发生音频重编码的路径统一为 **AAC 256 kbps**；MP4 主输出、AV1 不重编码 MP4 与 H.264 上传版统一使用 256k。MKV 等使用 `-c:a copy` 的原始音频保留路线不变。
- GUI 硬件信息区将能力缓存状态中文化：首次完成探测显示 **`配置：已适配`**，直接读取缓存时显示 **`配置：已缓存`**；底层缓存状态字段继续保持原有英文值，避免影响既有逻辑。
- README 正式加入两个现成 Grain Table 来源：`Boulder08/chunknorris` 与 `nekotrix/AV1-Photon-Noise-Tables`。正式包不重新分发第三方 Grain Table 数据。

## v4.3.1 — 2026-09-06

- 修复 LUT Gallery 更换参考图后，从 GUI 配置页“创建缩略图”补建缺失预览时又使用出厂默认参考图，导致同一 Gallery 中缩略图参考画面不一致的问题。
- 保留 `_LUT_Tools\LUT_Reference_Default.jpg` 作为只读的出厂默认参考图；用户在 Gallery 中执行“更换参考图”后，将所选图片统一转换并保存为 `_LUT_Tools\LUT_Reference_Current.jpg`。
- Gallery 全量重建、GUI 配置页补建缺失缩略图以及独立 LUT 预览生成器统一优先使用 `LUT_Reference_Current.jpg`；当前参考图不存在时才回退 `LUT_Reference_Default.jpg`。
- `LUT_Reference_Current.jpg` 为运行时用户状态文件，不预置在正式发布包中；首次更换参考图后自动生成，因此工具包整体移动后仍可继续复用最近一次参考图，不依赖原始图片外部路径。
- LUT 选择、Recent / Favorites、预览命名、已有缩略图不覆盖策略及编码核心保持 v4.3.0 已验证逻辑不变。


## v4.3.0 — 2026-09-06

- 细化 AV1 不重编码模式的自动命名：源文件没有 Film Grain 时输出 `_AV1FG_<Preset>_ADDED`，源文件已有 Film Grain 时输出 `_AV1FG_<Preset>_REPLACED`。
- 连续替换颗粒时，自动清理文件名末尾由本项目生成的旧 `_AV1FG_..._ADDED/REPLACED` 链，再写入当前颗粒名称，避免测试多次后文件名无限增长。
- 最终文件名整理改为在 AV1 Film Grain 验证成功后执行；使用独立 `FilmGrain_AV1_FinalizeName.ps1` 通过 Literal/.NET 路径操作完成，避免中文路径以及 `& ^ ( ) !` 等 CMD 特殊字符参与二次解析。
- Studio GUI 已经完成源 AV1 颗粒检测时直接复用该结果判断 `ADDED / REPLACED`；独立 BAT 使用时才由 helper 通过 `.NET Process` 进行一次 shell-free `grav1synth inspect`。
- 修复 PowerShell 5.1 将 grav1synth 正常 stderr `INFO` 输出视为 `NativeCommandError` 的问题，以及最终改名结果在 GUI 日志窗口中显示中文乱码的问题。
- AV1 视频流处理、grav1synth 注入、转封装与最终 Film Grain 验证流程保持 v4.2.9 已验证逻辑不变，本次仅收口输出命名与日志显示。


## v4.2.9 — 2026-09-06

- 将 `AV1_Grav1synth_Add_Replace_FilmGrain_NoReencode.bat` 正式接入 Studio GUI：单个 AV1 输入时，“编码方式”新增 **`AV1 不重编码 · 添加/替换胶片颗粒`**，视频流不重新编码，仅添加或替换 AV1 Film Grain metadata。
- 选择 AV1 不重编码模式后，自动禁用码率、速度、反交错、输出帧率、LUT、Cinematic、H.264 上传版等需要重编码的功能；AV1 胶片颗粒参数与 MP4 / MKV 容器选择继续可用。独立 BAT 的多文件能力保持不变。
- 所选 AV1 视频增加 `grav1synth inspect` 异步检测，并在媒体信息独立一行显示 **`AV1 胶片颗粒：无 / 亮度 / 亮度 + 色度`**；媒体信息去除价值较低的容器字段，为颗粒状态留出固定显示空间。
- 编码方式与 AV1 Grain 设置区统一中文界面文案：`AV1 · grav1synth 胶片颗粒（默认）`、`HEVC · 扫描胶片颗粒`、`AV1 · 胶片颗粒元数据`、`颗粒方式`、`胶片预设`、`胶片格式`、`胶片型号`、`感光度 ISO`、`亮度 + 色度` 等；AV1 / HEVC / grav1synth、预设名和胶片型号等专有名词继续保留英文。
- GUI **配置 → Grain 根目录** 的刷新扩展为同时统计原始 MOV、原分辨率 Cache 与 1080p Cache；发现缺失时启用 **“生成高速缓存”**，直接调用现有 `FilmGrain_MOV_to_HEVC_Lossless_Cache.bat` 补齐缺失的两类 Cache，已有文件不覆盖。
- Cache BAT 新增可选 `1 / 2 / 3` 模式参数，GUI 直接传入 `3` 进行非交互生成，避免日志窗口无法向 `set /p` 菜单传递键盘输入；单独双击 BAT 时仍保留原交互菜单。
- GUI **配置 → LUT 根目录** 的刷新扩展为同时统计 `.cube` LUT 与 Gallery 预览图；存在缺失时启用 **“创建缩略图”**，使用默认参考图只生成缺失预览，不覆盖已有缩略图；更换参考图并全部重建仍由 LUT Gallery 的“更换参考图”完成。
- LUT 预览生成脚本新增显式 FFmpeg 路径入口，以便 GUI 使用当前统一配置中的 FFmpeg；AV1 无重编码工具新增 Studio 非交互入口，GUI 与独立 Utils 继续共用同一套已验证处理核心。
- 保持 v4.2.1 的统一路径配置、硬件能力探测以及 HEVC / AV1 主编码核心不变；本次发布重点是将常用零散 Utils 能力收进 GUI，并统一相关状态显示与交互。


## v4.2.1 — 2026-09-06

- 新增根目录统一路径配置 `FilmGrain_Config.ini`；GUI、CLI、StudioBridge 与相关 Utils 工具统一从同一配置读取外部依赖路径，结束各脚本分别维护硬编码路径的方式。
- GUI 右上角新增 **“配置…”**，集中管理 FFmpeg、grav1synth、HEVC Grain 根目录与 LUT 根目录；项目内部脚本仍使用相对路径，保持工具包可整体移动。
- FFmpeg 配置精简为单一 **FFmpeg 目录**，默认 `E:\EnCoder\FFMpeg\x64\bin`；程序自动使用该目录内的 `ffmpeg.exe` 与 `ffprobe.exe`，不再分别配置两个执行文件。
- 配置窗口各路径统一提供“浏览…”与 `↻` 刷新。浏览选择后立即检测；手工输入后不自动扫描，由用户点击刷新明确触发检测。
- FFmpeg 检测同时显示 `ffmpeg.exe` / `ffprobe.exe` 是否可用及各自版本；grav1synth 显示可执行文件检测与版本。
- Grain 根目录刷新时递归统计原始 `.mov` Grain Plate 数量；LUT 根目录刷新时统计可用于 Gallery 的 `.cube` LUT 数量。
- “保存”仅执行快速路径存在性检查并写入 INI，不再启动 FFmpeg / grav1synth 或递归扫描目录，避免保存配置时出现不必要停顿。
- GUI 硬件信息区增加 FFmpeg 版本，与 NVIDIA 驱动版本及能力缓存状态一并显示。
- `FilmGrain_Config.ini` 使用 UTF-8 无 BOM；PS1 / BAT 分别通过统一配置读取层处理编码和 CMD 特殊字符，继续遵循 BAT/VBS 无 BOM、PS1 UTF-8 BOM 的项目规则。
- 保持 v4.1.0 已验证的 HEVC / AV1 / 字幕 / H.264 上传 / 反交错 / Cinematic / LUT / Grain 编码逻辑不变，本次重点仅收口配置与状态显示。
- 正式发布前重新执行脚本编码、BOM、CRLF、CMD `^` 续行尾空白、旧 FFmpeg `13.0\bin` 路径残留、文件结构与 ZIP CRC 审计。


## v4.1.0 — 2026-09-05

- 字幕功能从 H.264 上传副本中解耦，改为**独立开关**；不再要求勾选“同时生成 H.264 上传版”才能烧写字幕。
- 主 HEVC / AV1 输出现在都可直接烧写字幕；如同时生成 H.264 上传副本，副本也会包含同一套字幕。
- AV1 路线中字幕先烧写进 Main10 基础画面，再注入 Film Grain metadata；后续 H.264 上传副本直接继承已烧写字幕，避免重复烧写。
- 带字幕的主输出文件名增加 `_SUB`，避免与无字幕版本覆盖或混淆。
- 字幕定位逻辑简化并统一：不再判断下方 Cinematic 黑边高度，而是始终以**最终输出画面底边**为基准定位。
- 默认字幕底部边距由 v4.0.0 的 25 px 调整为 **5 px（1920 宽基准）**，仍按输出宽度等比缩放。
- 启用上下黑边时，黑边属于最终输出画面，字幕自然位于下黑边；不启用黑边时，字幕直接位于视频底部并允许覆盖少量画面内容。
- 继续保留内嵌文本字幕、同名外部字幕、浏览外部字幕、GB18030 回退、`huiwen-mincho`、1080p 基准字号 69、白字黑色 Outline 1 / Shadow 1。
- 其余 v4.0.0 编码逻辑保持不变：x264 `slow + tune grain + 2-pass`、FPS + 分辨率 + 动态联动码率、VBV 3× / 6×、NVENC P7 三档均未改动。
- 正式发布前重新执行 BAT/VBS BOM、PS1 BOM、BAT 标签引用、CMD `^` 续行、CRLF、Markdown/TXT 编码与 ZIP CRC 审计。

## v4.0.0 — 2026-09-05

- H.264 上传路线正式升级为 v4 核心功能：保留 NVENC P7 固定码率档，同时将 **libx264 / preset slow / tune grain / 2-pass** 作为高质量颗粒保留路线。
- NVENC 上传档精简为 `6000 / 8000 / 15000 kbps`，默认仍为 8000 kbps；NVENC 档不参与自动分辨率联动。
- x264 Grain 继续提供“推荐 / 高质量 / 极高”三档；码率算法由 v3.4.0 的 FPS 联动升级为 **FPS + 实际输出分辨率 + 动态系数三重联动**。
- x264 自动码率公式：`60p 档位基准 × FPS/60 × sqrt(输出像素数 / 1920×1080) × 动态系数`，最终按 500 kbps 步进取整。
- 新增 **“高动态视频”** 复选框，默认不勾选：普通动态使用完整自动码率的 0.5×；勾选后恢复 1.0× 高动态预算。1080p60 推荐档实测对应 7.5M / 15M。
- 分辨率联动采用像素面积平方根：720p≈0.67×、1080p=1×、1440p≈1.33×、4K=2×；4K 不再沿用 1080p 的同一总码率。
- Cinematic 裁剪后的**实际有效输出尺寸**参与 x264 码率计算，因此 1920×804、3840×1608 等电影画幅也可自动获得合理码率。
- x264 Grain 继续使用已验证的 VBV：`maxrate = average × 3`、`bufsize = average × 6`，在保持颗粒的同时限制极端高速镜头中的瞬时码率峰值。
- Studio UI 重新整理：H.264 上传质量行下方单独放置“高动态视频”和“字幕…”；画幅 / 驱动 / 能力等纯信息文字顺势下移，避免 Cinematic 与上传选项区域拥挤换行。
- H.264 硬字幕沿用 v3.4.0 已验证方案：内嵌字幕、同名外部字幕、浏览外部字幕、GB18030 回退、`huiwen-mincho`、1080p 基准字号 69、默认距有效画面下沿 25 px，并按输出宽度缩放。
- GUI / CLI 继续共用 `StudioBridge` 编码核心；CLI 的 x264 Grain 选择同样支持高动态开关与 FPS / 分辨率联动。
- 正式发布前重新执行 BAT/VBS BOM、PS1 BOM、BAT 标签引用、CMD `^` 续行、CRLF、Markdown/TXT 编码与 ZIP CRC 审计。

## v3.4.0 — 2026-09-05

- H.264 上传版新增 **硬字幕烧写**，仅作用于上传副本，不改变主 HEVC / AV1 成片。
- 字幕来源支持内嵌文本字幕下拉选择、同目录同名 `.srt / .ass / .ssa / .vtt` 自动匹配，以及浏览本地字幕文件；多文件任务支持逐文件自动匹配。
- 外部字幕新增字符集兼容：Unicode BOM / 严格 UTF-8 自动识别，非 UTF-8 中文字幕自动回退 **GB18030（兼容常见 GBK / ANSI）**。
- 字幕样式默认改为 `huiwen-mincho`、1080p 基准字号 `69`、白字、黑色 Outline 1 / Shadow 1；默认距有效画面下沿由测试阶段的 20 px 调整为 **25 px**。字号、边距、描边和阴影按输出宽度相对 1920 px 自动等比缩放。
- Studio 的“字幕…”按钮移至 **Cinematic Style 同一行**；H.264 上传版一行重新分配布局空间，避免“同时生成 H.264 上传版”文字换行。
- H.264 NVENC 上传档精简为 `6000 / 8000 / 15000 kbps`，统一升级为 **preset P7**；默认仍为 8000 kbps。
- 新增 CPU 高质量上传路线：**libx264 / preset slow / tune grain / 2-pass**，用于更高效地保留真实胶片颗粒。
- x264 Grain 提供“推荐 / 高质量 / 极高”三档，并按**实际输出 FPS 自动联动平均码率**：60p 基准分别为 15 / 20 / 25 Mbps，24p 约为 6 / 8 / 10 Mbps，最终值按 500 kbps 步进取整。
- x264 Grain 三档统一采用实测稳定的 VBV：`maxrate = average × 3`、`bufsize = average × 6`。60p 推荐档即 15M / 45M / 90M，解决无限制 2-pass 在极高动态镜头中瞬时码率异常飙升导致的播放色块问题。
- AV1 上传路线继续由 `libdav1d` 将 Film Grain metadata 合成为真实颗粒像素后再压制；HEVC 上传路线继续从原始视频重新走 Grain / LUT / 反交错 / Cinematic 处理链，避免从主成片二次转码。
- GUI / CLI 继续共用 `StudioBridge` 编码核心；正式发布前重新检查全部 BAT 标签引用、CMD 特殊字符、`^` 续行、文件编码与 ZIP CRC。

## v3.3.1 — 2026-09-04

- H.264 上传母版由 AV1 专属功能改为 **HEVC / AV1 共用**，GUI 与 CLI 同步开放。
- H.264 上传版新增码率选择：`6000 / 8000 / 10000 / 12000 / 15000 / 18000 / 20000 / 30000 kbps`；默认 8000 kbps，输出文件名包含所选码率，便于多档测试。
- HEVC 上传版直接从原始视频重新走同一套 Grain / LUT / 反交错 / Cinematic 处理链后编码 H.264，避免先经过主 HEVC 成片再二次转码。
- 合并 `FilmGrain_MOV_to_HEVC_Lossless_Cache.bat` 与旧 1080p Cache 工具；统一脚本可生成原始分辨率、1080p 或两种 Cache，旧 `FilmGrain_MOV_to_1080p_HEVC_Lossless_Cache.bat` 删除。
- Cache 校验改为 **实际 10-bit sample-exact**：参考 SHA-256 来自与 NVENC 相同的同一 P010 帧流，并规范化为 `yuv420p10le` 后比较，修复 T600 上因 P010 低 6 位填充差异导致的假校验失败；RTX 4080 与 T600 Laptop 均实测通过。
- 修复 `StudioBridge.bat` 被误保存为 UTF-8 BOM 后导致 `@echo off` 失效、GUI 日志窗口回显 BAT 调试命令的问题。
- GUI / Studio 模式不再显示单文件 `Actual commands` 调试输出；CLI 单文件模式继续保留，便于排错。
- 发布文件编码规则固化并在打包前检查：**BAT/VBS 使用无 BOM 的 ASCII 兼容编码；Windows PowerShell 5.1 的 PS1 使用 UTF-8 BOM；Markdown 使用 UTF-8；中文 TXT 使用 UTF-8 BOM。**

## v3.3 — 2026-09-04

- 新增自动反交错与 Field-rate 输出。
  - 默认：**BWDIF Vulkan**。
  - 备选：**BWDIF CUDA**。
  - 高质量对照：**W3FDIF Complex**。
  - 自动读取 FFprobe `field_order`；`tt / bb / tb / bt` 视为隔行，progressive / unknown 自动旁路。
  - 29.97i 自动输出 59.94p；25i 自动输出 50p。
- Film Grain Studio 的输出帧率提示会针对已识别的隔行素材显示类似 `自动（29.97i → 59.94p）`。
- HEVC 与 AV1 统一 Cinematic Style 画幅处理：
  - **加黑边 · 保留原分辨率**（默认，适合后期在黑边区域添加字幕）；
  - **裁剪 · 输出有效约 2.39:1 画面**。
- HEVC 扫描 Grain 路线的黑边继续在 Grain 合成之后添加，保持纯黑区域不叠加扫描颗粒。
- AV1 普通、AV1 + LUT 与 AV1 UHQ 共用相同的 Cinematic 画幅选择逻辑。
- CLI 正式入口改为直接调用 `Utils\FilmGrain_Universal_HEVC_AV1_StudioBridge.bat` 的交互模式；GUI 与 CLI 从此共用同一编码核心，避免核心功能两套脚本分别维护。
- CLI 同步加入反交错方式选择，并与 GUI 使用相同的 Field-rate、Cinematic、LUT、Grain 与编码参数逻辑。
- 修复 Cinematic 摘要中的 CMD `IF /I NOT` 语法顺序错误，避免 Letterbox / Crop 模式在开始编码前报“此时不应有 …”。

## v3.2 — 2026-09-03

- LUT Gallery 新增 **更换参考图**，可直接选择新图片并覆盖生成全部 LUT 预览。
- 生成期间显示独立进度窗口，Gallery 暂时锁定操作，完成后自动刷新缩略图。
- 当前页码由输入框改为只读下拉菜单，可显示当前页并直接选择任意页面。
- 保留上一页 / 下一页、PageUp / PageDown 首尾循环、搜索、文件夹筛选、Recent 与收藏等既有行为。

## v3.1 — 2026-09-03

- 新增 NVIDIA GPU、驱动与 FFmpeg 实际能力探测，不再依赖固定 GPU 型号写死参数。
- 自动探测 AV1、HEVC、H.264 NVENC、Main10、B-frame、B-reference、Spatial / Temporal AQ、Lookahead、Multipass、NVDEC CUDA 与 Vulkan，并只启用当前环境实际支持的参数。
- 新增 **AV1 UHQ**；只有微型编码测试通过的 GPU / 驱动 / FFmpeg 组合才显示。
- 新增 `Utils\_HardwareCaps.json` 能力缓存；环境未变化时直接读取缓存。
- H.264 社交平台上传母版改为按有效分辨率自动选择 6 / 8 / 10 / 12 Mbps。
- 修复 T600 / RTX 4080 能力探测与缓存状态显示相关问题。

## v3.0 — 2026-09-02

- 将 Film Grain 项目整理为正式稳定发布结构，统一 GUI / CLI 入口与 `Utils`、`_LUT_Tools` 目录。
- 清理各脚本文件名中历史遗留的独立版本号；组件固定文件名，项目版本号只体现在完整发布压缩包上。
- GUI Studio、CLI、HEVC 扫描 Grain、AV1 + grav1synth、LUT Gallery、Cinematic Style、自动电影帧率、MP4 / MKV、多文件处理等整合为统一工具包。
- `README.md` 作为 GitHub 项目的当前功能与使用说明基准。

