# FGS · 4K GPU 流水线深度优化专项（Deep Dig）

- 立项：2026-11-28。
- 状态：G00 进行中；G01 首批聚焦 LUT + Grain Plate；G04 已随 v5.1.08 发布；G05 的 FGSIM 延后；G06a 独立 A/B 及缩放隔离完成；G06b 独立缩放验证完成；G06c 生产接入及颗粒选择提示验收完成，G06 关闭（v5.1.09）；G02/G03a 独立 A/B 完成；G02/G03c M6V3 Windows CI 与用户实机验收完成，纳入 v5.1.10；G03b 搁置（§12）；G05 Digital Grain 已正式发布 v5.1.11（§13.1）；G07 静态可行性研究完成、生产接入 Deferred（§14）；G08a 独立 A/B 粗测完成，无明显收益；保留 NVENC 自动缓冲，G08 接入关闭、底层精确背压计时 Deferred（§15.2）；G09a 综合审计及用户补证通过（§16.5）；本轮专项按已验收优化范围结项。G00/G01 广义全路线矩阵及 Deferred 项保留，不宣称全量覆盖。
- 初始生产基线：v5.1.07，master / Release tag 对应提交 `72f498b253443982ec144178a6a7570777f0476a`。
- 仓库：rampageX/FilmGrain；底层优先使用现有 FFmpeg / libplacebo / NVEncC，必要时研究 rampageX/FFmpeg。
- 本专项独立于此前 R 系列慢路径修复与 FGB 兼容性跟踪。每轮先读 AGENTS.md，核对最新已验收生产基线；文档更新不改变发行版本。

## 1. 目标与边界

主要改善 RTX 4080 的 3840×2160 复杂编码流水线实际吞吐；保持 1080p 性能、现有输出效果及功能。优先消除已证实无必要的主机往返、中间文件、重复格式转换和显存读写；不以降低质量、改变算法、缩减编码功能或偷换编码参数换速度。GUI/CLI 共用核心，不引入 Python 生产依赖；不重构已经验证的路线，不放开 FGB 现有保护条件。BAT/VBS 无 BOM，PS1 UTF-8 BOM，覆盖中文及特殊字符路径。测试以 Windows、RTX 4080 为主；T600 仅在涉及其特有能力边界时安排验证。未经明确授权不创建分支、PR 或发布。只有在基准和画质证据支持时才改生产源码。

## 2. 立项依据

vidpipe 上游提交 `d7d317fff55fa5acdbc130ffe73eb0b5f1508c58`，MIT。参考 [性能日志](https://github.com/venki-byte/vidpipe/blob/d7d317fff55fa5acdbc130ffe73eb0b5f1508c58/docs/perf-log.md) 与 [CUDA 内核](https://github.com/venki-byte/vidpipe/blob/d7d317fff55fa5acdbc130ffe73eb0b5f1508c58/src/vidpipe/color/kernel_src.py)。

2026-11-28 RTX 4080 实机结果，原始证据包：
- L8R2：`Results_20261128_141744_0c7879.zip`，21/21 视频测试通过；540p→4K SRVGG 46.12→54.20 FPS。
- N6V3：`Results_4K_20261128_142732_d49299.zip`，27/27 视频测试、16/16 内核测试通过。原生 4K identity D→D_kernel 稳态 128.08→132.78 FPS；非默认 stream 无明显收益，E / E_kernel 未超越对应串行路线。
- 4K NV12 FP16 Limited：YUV→RGB 3.096→0.081 ms；RGB→YUV 3.038→0.051 ms。
- 4K P010 FP16 Limited：YUV→RGB 3.128→0.119 ms；RGB→YUV 3.199→0.118 ms。BT.709 内核验证不等于 BT.2020/PQ/HLG 全链验证。
- 实验仅证明相对 vidpipe 自身多次 PyTorch 算子实现的优化。FFmpeg 参照编码参数与计时口径不同，不作为等价加速比。NVENC 调用耗时增加，背压仅为待验证假设。
- 原始 ZIP 保留于用户侧；本文件记录可追溯文件名与数据，不将测试产物、模型或大型依赖提交仓库。

## 3. 总任务卡

| ID | 优先级 | 状态 | 内容与关闭条件 |
| --- | --- | --- | --- |
| G00 | P0 | 关键路线静态审计完成（§16）；广义全路线矩阵 Deferred | 源码审计：GUI/CLI 实际计划入口、解码、处理、插帧、颗粒、边框、编码、预览参考；按路径记录设备/像素格式/位深/颜色/PTS/进程和工作文件边界，区分已验证融合、必要边界、疑似冗余、未确认路线，产出路线矩阵和可复现命令依据。 |
| G01 | P0 | 重点路线独立 A/B 已取得；统一全量基准 Deferred（§16） | 建立真实 FGS 4K 性能基准；单项/组合及纯编码对照、4K 30/60、SDR/PQ/HLG；记录日志、实际滤镜图、全任务耗时与稳态 FPS、CPU/GPU 编解码和显存、输出及时间轴；按瓶颈重排 G02–G08。 |
| G02 | P1 | G02/G03c 已验收，v5.1.10（§11.5）；其余传输优化待审计 | 消除不必要 CPU/CUDA/Vulkan 主机帧传输及中间工作文件；先复用已有 S4、R01/R02/R07/R08 路线，证明画质与时间轴等价。不得把 GPU 间映射等同于零复制。 |
| G03 | P1 | G03c 已验收，v5.1.10；G03b Deferred（§12） | 消除重复像素格式、位深、色彩转换；核对自动插入转换、chroma siting、范围、矩阵、量化及抖动，保留必要精度。 |
| G04 | P1（首项） | 已发布 v5.1.08（8d3f0ec5），见 §9.9 | LUT/色彩纠正融合：先审计现有 CPU LUT 与 GPU 预览/libplacebo 实现；验证插值、强度混合、顺序、HDR 保留，再决定是否需新内核。 |
| G05 | P2（FGSIM 延后） | Digital Grain 已发布 v5.1.11（§13.1）；FGSIM 延后 | Digital Grain、Grain Plate、FGSIM 分开研究；优先避免 GPU 后下载及重复合成，保留随机性、时序、纹理、HDR luma delta 与边框/字幕顺序。 |
| G06 | P2 | 完成，G06a/G06b/G06c 验收通过；v5.1.09 | HDR→SDR 色调映射与后续 GPU 滤镜衔接，保持现有曲线、参数、HLG/PQ、亮度、色域及预览一致性。 |
| G07 | P2 | 静态研究完成，生产接入 Deferred（§14） | 跨进程插帧 GPU 显存直通可行性；验证进程/设备支持、资源生命周期、同步、PTS/VFR/音频、取消及尾帧；无安全等价机制则关闭。 |
| G08 | P2 | G08a 无收益关闭；底层背压计时 Deferred（§15.2） | NVENC 吞吐与背压：同编码器/预设/RC/AQ/B 帧/多 pass/位深、同源输入，分别计时提交、等待、flush；若实际瓶颈在编码则可提前。 |
| G09 | P0 | G09a 验收通过，按专项范围结项（§16.5） | 综合性能、画质、兼容性与用户实机验收；通过后才允许按 AGENTS.md 走正式发布。 |

每项按“审计→独立 A/B→最小改动→用户验收→文档结项”进行；无收益或不可等价的任务标记关闭及原因，不强行实现。G00/G01 未完成前不得按表盲目开改 G02–G08。

## 4. G00 首轮源码证据（已开始）

下列行号均指初始生产提交 `72f498b253443982ec144178a6a7570777f0476a`；为静态路径发现，不是已测性能缺陷。

| 路线 | 证据（dotnet/） | 初步分类 |
| --- | --- | --- |
| HEVC/H.264 NVENC S4 Grain Plate + 边框 | FilmGrain_NativeHevcCore.cs:405–439, 483–505, 1970–2050 | 已有 Vulkan blend→libplacebo/边框→CUDA 路线；普通 Plate 仍显式下载，Expand 裁剪部分组合也存在下载/再上传。比较适用条件，不移除保护。 |
| HDR/SDR FGSIM | FilmGrain_NativeHevcCore.cs:521–555；FilmGrain_NativeAv1Core.cs:580–593 | Shader 后显式下载；HDR 保留还包含 extractplanes/lut2/mergeplanes 的 luma delta；按用户决定延后，必须保证原色度及量化行为。 |
| LUT+颗粒 | FilmGrain_NativeHevcCore.cs:489–496, 977–983；FilmGrain_NativeAv1Core.cs:554–581；FilmGrain_NativeX264DigitalGrainCore.cs:409–436 | gbrp16le→split→lut3d→blend→YUV；CPU 前缀和独立 GPU 处理相邻，先比较已有调色/预览实现。 |
| HDR→SDR / BWDIF | FilmGrain_SharedHdrPreprocessCore.cs:315, 552–553；FilmGrain_NativeHevcCore.cs:678–745 | 有 GPU 后下载的构图；已有 mergedHdr/mergedFrucHdr/inlineVulkanPlate 路径，部分条件仍创建 workfile；需按具体组合核对。 |
| Vulkan 缩放 | FilmGrain_Preprocessing.cs:726–752 | 常规 Lanczos/EWA 路径显式上传、libplacebo、下载；HQ 路线涉及高色度格式，不能随意合并。 |
| FRUC / 外部插帧 | FilmGrain_InterpolationFrameRateCore.cs:420, 726–727, 941；FilmGrain_NativeAv1Core.cs:267, 314 | FRUC 片段显式下载；外部路线存在 Y4M/NUT pipe；需要核对所有实际合并路径和 PTS 保障。 |
| CPU 编码 x264/x265 | FilmGrain_NativeX264DigitalGrainCore.cs:403–456, 525–541 | GPU→CPU 编码边界及多 pass 本身可能是必要操作；不能按 NVENC 直通策略机械删除。 |
| AV1 粒子烘焙成功案例 | FilmGrain_NativeAv1Core.cs:1037–1072 | 已有 NVDEC→scale_cuda→NVENC 直接硬件帧传递；软件编码分支需要下载。作为 G02 参考，不等于主 AV1 流水线。 |

已有文档必须交叉核对：[S4 GPU 组合审计](../film-border/FGS_GPU_COMBINATION_FALLBACK_AUDIT.md)、[FGB-02](FGS_FGB02_Full_Range_TODO.md)、[FFmpeg 9.1 HDR 互操作](FGS_FFmpeg91_HDR_Border_GPU_Interop_TODO.md)。既有 TODO 的状态不在本次立项中擅自修改。

G00 下一步：逐条追踪入口、共享 helper、执行器和最终参数，补齐 AV1 metadata grain / SVT-AV1、数字颗粒、TrueHDR、预览复用、音视频时间轴与 FFmpeg 底层实现；提取真实执行命令，制作 G01 可自动重复的基准矩阵。当前只完成首轮静态定位，未完成全路线审计，不宣布 G00 关闭。

## 5. G01 / G09 验收规范

- 先记录当前生产依赖版本、驱动、GPU、源文件属性及全部编码/滤镜参数；每组同一素材与同一处理语义，至少三轮，报告中位数、离散程度及全任务耗时；预热与启动/flush 口径分离。
- 基线：无滤镜 NVENC、单项 Resize/BWDIF/FRUC、LUT/CC、三类颗粒、边框；再按允许组合覆盖复杂路线与 HDR→SDR；SDR 8/10bit、PQ/HLG 10bit、4K30/60，1080p 作为回归对照。
- 保存源/输出 ffprobe、完整命令、滤镜设备与实际执行日志、帧数/PTS、时长、音频同步、码率/大小、CPU/GPU/VRAM；诊断采样只在实验执行期间开启。不把不同编码参数或不同输出语义的 FPS 当收益。
- 对可逐像素等价的滤镜比较帧 hash；浮点/量化差异事先定义误差与精度门槛，再做高光、灰阶、饱和色、颗粒、边框及字幕人工检查；非确定颗粒采用固定种子或统计与视觉对照。
- 记录实际提升、画质影响和适用条件；以用户认可的可重复净收益作为放行条件。无明显收益关闭，1080p 无明显倒退，禁止静默降位深、HDR 转 SDR、改范围或改变帧率。
- 自动测试应可从当前目录运行，支持 Unicode 和 `H:\Tester & ( ) ^ % ! -=\`，不强制下载新依赖、不做常驻监控。测试脚本、原始报告和结果可追溯到基线与候选提交；正式发行保持现有规范。

## 6. 2026-11-28 优先级调整：LUT + Grain Plate

用户决定先做 LUT＋颗粒 CPU/GPU 混合链，FGSIM 延后。先完成该范围的 G00/G01 切片，不等待其余路线全量审计；未获 A/B 证据前仍不修改生产逻辑。首批 SDR BT.709 Limited、HEVC NVENC Main10、普通 Grain Plate（扫描颗粒），不加 FGSIM、边框、插帧、字幕、CC 或缩放；随后再验证 CC、HDR PQ/HLG 和其他组合。

- 生产基线：`FilmGrain_NativeHevcCore.cs:483–505, 976–983, 991–1040`。主视频 CPU 转 gbrp16le→split→lut3d tetrahedral→blend 强度→P010→Vulkan；颗粒独立上传→blend_vulkan；普通 Plate 最后 hwdownload→NVENC。S4 已有 Vulkan→CUDA 的成功路径。
- 现有预览：`experiments/GpuSingleFrame/preview_win.c:616–678, 1894–1909` 已用 pl_lut_parse_cube、PL_LUT_NATIVE 及预混合 identity LUT 节点实现 GPU 调色强度，且有 Plate hook。预览并不自动证明与正式 CPU tetrahedral 等价。
- FFmpeg Fork master `8687110e9275d07e0eb5f244108b886938905d2c` 的 `libavfilter/vf_libplacebo.c:1848–1853` 支持 lut 与 lut_type=native/normalized/conversion；Stable 9.1 的实际二进制选项需由用户侧 -h filter=libplacebo 核对，当前仓库无 release/9.1 分支。先用现有滤镜，不预设需改 FFmpeg。
- 首批 A/B：A 现有 CPU LUT+Vulkan Plate+下载；B libplacebo GPU LUT+相同 Plate+下载；C 在 B 基础上复用 Vulkan→CUDA 直通；D 无 LUT 的 Plate 控制组。可另加 CPU LUT+直通以隔离两个变量。全部保持相同编码参数、输出格式、颗粒输入、强度、PTS/帧数。
- GPU LUT 的插值、色度重采样、范围、强度混合、DOMAIN_MIN/MAX 和越界裁切可能不同；先用标准 [0,1] standalone 3D CUBE 及预混合节点，强度 25/75/100，独立检查编码前画面。实际比较若不满足精度，不以速度替代画质；研究 tetrahedral shader 或保留原实现。HDR 的 LUT 前缀另行验证，禁止直接套 SDR native LUT。
- 先使用无新依赖的自动测试脚本收集滤镜选项、同源性能及编码前差异。测试方向不等于生产实现，FGSIM 不进入首批矩阵。

## 7. G04 T4K8 首轮实机记录（2026-11-28）

- 证据：`Results_G04_20261128_144443_e2b9ff.zip`；FFmpeg `9.1.git-FGS-47b92841e33b-20261122`。
- 15 轮中 9 成功、6 失败；成功组均通过 360 帧独立解码检查。端到端 FPS 中位数：A CPU LUT+Plate+下载 4.9535；B GPU LUT+Plate+下载 5.0844（+2.64%）；D 无 LUT+Plate+下载 5.3594。C/E 直通均 0 帧，`cuExternalMemoryGetMappedMipmappedArray` / `CUDA_ERROR_INVALID_VALUE`。
- 编码前 FFV1 8 帧对照：LUT PSNR 31.557318 dB / SSIM 0.988887（V 28.829117 dB）；Plate 后 31.587256 dB / 0.988786。GPU LUT 当前不满足等价替换要求。
- **实验设计偏差**：T4K8 给全部组强制 `vulkan=vk:0,disable_multiplane=1`，而生产普通 Plate 使用 VulkanDevicePolicy.Spec，不加该标志；S4 按适用条件添加 disable_multiplane、探测 disable_host_image_copy，并在 blend_vulkan 后经过 libplacebo/边框输出才派生 CUDA。因此 5 FPS 原因未明，T4K8 不能作为生产性能基线。不能直接认定互操作底层补丁失效。
- 下一轮 G04a：使用明确的 NVIDIA 设备名并保存 verbose 设备日志；先以默认 Vulkan 配置复现生产普通 Plate，短片探针比较 disable_multiplane、支持时 disable_host_image_copy、blend_vulkan 后直接派生 vs libplacebo P010 中继（S4 参考），再跑成功路线。纯 NVENC、上传/下载、Plate 原尺寸/缩放、blend、完整编码分开计时，查清异常低速。对比 10-bit 编码前帧的 hash/像素差异；中继不得改变颗粒/色彩。失败路线不重复长测。
- 下一轮 G04b：使用 identity LUT、0/75/100% 和灰阶/色条，分别比较 CPU 与 GPU 的矩阵/范围、4:2:0 重采样、LUT 插值、量化及裁切；先验证无 LUT/identity 对照，避免直接将差异归咎于插值。G04a 优先，FGSIM 仍延期。没有生产源码修改。

## 8. G04a Q7M2 独立诊断包（2026-11-28，待实机）

- 核对 tag v5.1.07 与文档提交 b56af154：3 个后续提交仅涉及 TODO 文档及索引，生产源码仍为 72f498b2。已重读 AGENTS.md、普通 Plate/S4 图和设备参数、S4 组合审计与 FFmpeg 9.1 互操作 TODO。
- 新发现：FFmpeg Fork 构建对应提交 [47b92841e33b 的 hwcontext_vulkan.c](https://github.com/rampageX/FFmpeg/blob/47b92841e33b/libavutil/hwcontext_vulkan.c) 读取 disable_multiplane（1945–1952 附近），但未读取 disable_host_image_copy。其 HOST_IMAGE_COPY 扩展选择受 ReBAR 判断影响（1012 附近）；初始化成功并不证明未知字典选项有效。Q7M2 分别探测 D/M/H/MH 并检查实际 extension verbose 日志；H/MH 若无实际禁用证据，跳过重复长测。不能据此宣称已定位低速根因，也不在本轮修改生产检测。
- 测试包 FGS_G04a_Q7M2_Test.zip：现有 Python 标准库 + 同一 FFmpeg 9.1 构建；指定原视频与原 Plate，不下载依赖。P00/P01 源解码/纯 HEVC NVENC，P02 上传下载，P03 原 Plate 解码/上传下载，P04 实际需要时的 Vulkan bilinear 缩放，P05 blend GPU/null 与下载/null，P06 普通 Plate；各设备配置分别探测下载、直接 CUDA、libplacebo P010 单输入中继 CUDA。8 帧探针，120 帧 × 3 轮默认性能测试（可选 360），成功编码独立解码计数；预编码 10-bit FFV1 hash/PTS/PSNR，色彩标签单独记录。GPU-only null sink 仅作诊断，不保证逐帧同步。原 T4K8 脚本和参数未能检索，默认选统一 FAST-style Main10 p5 VBR 20M/qres/LA16/AQ8/B4，85% opacity；实际参数全部记录，不能直接声称与 T4K8 严格同参数。
- 已完成 Python 语法和模拟流程检查（12 个模拟性能组、6 组模拟画质对照、失败直通及无效 host 标志长测跳过、特殊字符路径、ZIP 校验）；模拟数值不作实测数据。Windows GPU 实机未执行。等待 Results_G04a_*.zip，G04a 未关闭，G04b 和 FGSIM 延后，无生产源码改动。

### 8.1 R9V4 替代 Q7M2

用户补充原 `FGS_DeepDig_G04_T4K8(1).zip`，核实其为全自动合成素材测试。Q7M2 的手动输入和不同编码参数属于交付偏差，废弃。R9V4 完整复用原 L8R2 Python 查找逻辑、FFmpeg 查找顺序、testsrc2 4K30 360 帧及 1080p30 60 帧 noise seed=12345 的 H.264 NVENC 素材生成命令，保持 35% Plate、HEVC Main10 P5 HQ VBR 25M/max50M/buf100M/B4/LA16/AQ8、MP4 输出，360 帧×3；G04a 不生成 LUT。明确 RTX 4080 设备名，保留各组合短探针，H/MH 无扩展禁用证据时跳过长测。记录生成命令及素材 hash。BAT/PS1 编码及 ZIP 检查、Python 语法检查通过；模拟子进程测试因环境耗时超时，未完成全矩阵模拟；已走通自动定位、生成及部分互操作探针，Windows GPU 实测待回传。无生产源码变动。交付 `FGS_G04a_R9V4_Test.zip`，双击 `Run_G04a_R9V4.bat`，仅回传 Results_G04a ZIP。

### 8.2 R9V4 实测与 K6P3 直通复验（2026-11-28）

- 原始证据：Results_G04a_20261128_151025_96024c.zip；RTX 4080 / 617.14，FFmpeg 9.1.git-FGS-47b92841e33b-20261122，SHA256 2dcfa6d24b5076ab9f92b22655d241d76d549fdbe0e3ae7805cf5af9b5d29331。30/30 性能轮通过，实际编码均独立解码 360 帧；P00/P01/P02/P03 decode/P03 native/P04/P05 GPU/P05 DL/P06/M DL 中位 FPS 分别 271.5641/92.9026/110.0127/377.6385/247.5803/155.436/118.0341/86.1834/67.2234/5.1012。
- P06 与 I_M_DL 的实际命令除输出路径和 disable_multiplane=1 外一致，67.22→5.10 FPS（13.18 倍差距）。上轮约 5 FPS 是实验设备参数导致，不是普通 Plate 生产路线。底层具体耗时机制仍未知。P05 GPU null sink 与 NVENC 口径不同，不相减。
- D/H 直通和中继均失败，日志为一张多平面图像对应两平面不能映射 CUDA；M 两种直通均 CUDA_ERROR_INVALID_VALUE / cuExternalMemoryGetMappedMipmappedArray；MH 两者均 8/8 帧编码及独立解码通过，日志明确 Transferred Vulkan image to CUDA! / Using input frames context (format cuda)。不能将 transfer 等同严格零复制。
- 所有配置仍宣告 VK_EXT_host_image_copy；MH 成功与静态源代码未读取选项存在待核实差异，不能断言 host flag 无效或已禁用该 feature。R9V4 以扩展是否消失作为 H/MH 长测门槛，误跳过成功的 MH 路线。M/D 下载 8/8 hash 与 PTS 一致；单输入 libplacebo 中继 0/8 hash 相同，PTS 一致，Y/U/V/avg PSNR 70.652452/42.769296/38.265134/44.721546 dB，不选为普通 Plate 等价路线。
- K6P3 独立复验包 FGS_G04a_K6P3_Test.zip：直接复用 R9V4 全自动素材/编码/启动器；三轮交替 8 帧 M、M0（host=0）、MH（host=1）直接 CUDA 探针，记录实际成功而不以扩展日志筛选；成功过的路线及 D/MH 下载基准进入 360 帧×3 长测，连续两次失败停止重试；32 帧 FFV1 编码前 hash/PTS/PSNR（CUDA 直通额外下载仅用于质量采样），完整命令与独立输出解码计数。已验证 Python 语法及 ZIP/BOM，待 Windows 实机。G04a 未关闭，G04b 继续延后，不改生产源码，不创建分支或 PR。

### 8.3 K6P3 实机复验：G04a 独立诊断通过（2026-11-28）

- 证据：Results_G04a_20261128_152031_339544.zip；FFmpeg 9.1.git-FGS-47b92841e33b-20261122，SHA256 2dcfa6d24b5076ab9f92b22655d241d76d549fdbe0e3ae7805cf5af9b5d29331。4K30 SDR BT.709 Limited，1080p Plate，35%，HEVC Main10 P5，360帧×3轮。
- M、M0、MH 交替短探针分别 0/3、0/3、3/3 成功；M/M0 为 cuExternalMemoryGetMappedMipmappedArray / CUDA_ERROR_INVALID_VALUE；MH 日志记录 Transferred Vulkan image to CUDA!，NVENC 输入 cuda frames context。9/9 长测成功，全部独立解码 360 帧。P06 67.1103 FPS（5.3643s），MH 下载 66.7993 FPS（5.3893s），MH 直通 82.7985 FPS（4.3479s），对 P06 吞吐 +23.38%。两标志同时启用消除 M 单标志的异常低速；不宣称已证实底层耗时机制或严格零复制。
- MH 下载及 MH 直通编码前采样均为 32/32 hash 相同、PTS 相同、Y/U/V PSNR inf；FFprobe 一致为 10-bit BT.709 Limited，长测 3840×2160、30fps、12s。三条路线首轮输出文件均 41,207,971 字节（未保存输出文件 hash，不声明码流完全相同）。不使用 libplacebo 中继。
- 修正先前对 disable_host_image_copy 可能无效的推测：三个交替探针明确显示参数值影响实测结果，即使设备日志均宣告 VK_EXT_host_image_copy；静态源代码与二进制行为差异尚待追溯，不据此移除任何标志。用户特别要求保留此前耗费大量实机验证的两个参数及既有成功路线。禁止全局修改 Vulkan 设备策略、S4、HDR PQ/HLG、FRUC 等已有验收路径。
- G04a 独立诊断目标完成；仅登记候选路线：普通 SDR HEVC Main10 Plate blend_vulkan 后直接 hwupload=derive_device=cuda，显式同时启用两标志，省去 CPU 下载；尚未接入生产。G04b 优先验证 LUT 色彩等价性；生产接入前需真实素材、有音轨、4K60/1080p、组合及完整时间轴回归。保持旧路线不变，不擅自扩展 H264/HDR/AV1。无生产源码改动、无新分支/PR。

## 9. G04b H3N8 LUT 色彩等价性诊断（2026-11-28，待实机）

- 开工读取 AGENTS.md 和总卡，生产仍为 v5.1.07/72f498b2；重读预览 preview_win.c 的 LUT 节点预混合及 PL_LUT_NATIVE 设置，并对照 T4K8 原脚本、K6P3 运行环境及实际 libplacebo 选项。上游 renderer.h 区分 renderer LUT 的 native gamma RGB、normalized linear RGB；不将 frame LUT 的 raw image 语义混同。
- 独立包 FGS_G04b_H3N8_Test.zip，复用 K6P3 自动定位、Python 和 T4K8 固定合成素材；生成 576×288 10-bit BT.709 Limited 色块、灰阶、斜坡、色度棋盘格，另测原 4K30 前4帧。CPU gbrp16le tetrahedral、0/25/75/100% 逐像素混合、identity 和预混合25/75%节点；GPU libplacebo native/normalized、无 LUT、identity、默认及 bilinear/disable_linear/sigmoid=0 组合，显式 BT.709 CPU 矩阵/范围往返、RGB16 桥接；RGB16 输入输出隔离和 5^3 非线性交叉项 LUT 的三线性/四面体对照。
- FFV1 无损输出，逐帧 SHA256/PTS、分量 PSNR、色块中心码值、ffprobe 标签/帧数、日志与实际命令；失败组合保留日志，不影响其余组。OK 仅是命令成功，非画质放行。先定位差异，之后明确候选的画质标准再长测，不以单一 PSNR 放行。
- 本地 Linux FFmpeg CPU 色块对照、显式矩阵、RGB16 插值、hash/PTS/PSNR 与色块采样检查通过；Python 语法、BAT 无 BOM/PS1 BOM、ZIP 校验通过。Windows GPU 未执行。双击 Run_G04b_H3N8.bat，回传 Results_G04b_*.zip。无生产源码或全局设备策略改动，无新分支/PR；G04a 双标志直通路线不参与本轮颜色诊断，FGSIM 仍延后。

### 9.1 H3N8 实测及 J4C7 复验（2026-11-28）

- 证据 Results_G04b_20261128_152858_72e0f2.zip；FFmpeg SHA256 同 K6P3。60/60 render OK；52/52 comparison OK（命令成功，不等价于像素验收），PTS 一致。4K source 75% native 31.557272 dB，native tuned 31.411917 dB，normalized 53.810407 dB；色块最大中心平均码值偏差分别 82、82、1（10-bit）。CPU 0% 等于 CPU RGB 往返；显式 BT.709 与 CPU 自动矩阵往返 hash 相同。无 LUT GPU 往返也有色度差异，不能归因于 LUT 插值。
- RGB16 stress 对照：GPU vs CPU tetrahedral 75.930247 dB、GPU vs CPU trilinear 47.503555 dB、CPU tetrahedral vs trilinear 47.413919 dB（chart）。支持 GPU 插值近似 tetrahedral，不据此声称逐像素完全一致。CPU 节点预混合与逐像素 blend 仍有微小量化差异。
- 复查 FFmpeg vf_libplacebo.c：LUT 绑定 pl_frame；FGS preview_win.c 绑定 pl_render_params，native 语义不同。参考 https://github.com/haasn/libplacebo/blob/master/src/include/libplacebo/renderer.h 。normalized 才是当前 FFmpeg RGB CUBE 的候选。H3N8 RGB bridge 日志显示 gbrp16le GBR/full -> P010 GBR/full，随后 setparams 仅重标记为 BT.709 limited，属于实验设计错误，不能据此否定 RGB 桥接。J4C7 显式 scale=out_color_matrix=bt709:in_range=pc:out_range=tv,format=p010le 后设置标签。
- FGS_G04b_J4C7_Test.zip 复用原 H3N8 自动输入、环境、日志及 launcher；52 renders / 40 comparisons。normalized identity/25/75/100/stress，修正 RGB bridge 对照，混合 RGB/YUV 路线及独立 chroma_location、up/downscaler、clip、disable_linear/sigmoid 参数。仍为颜色诊断，不做长时间性能测、不接 Plate/CUDA、不改生产及既有两个 Vulkan 标志。Python 语法、矩阵 dry-run、CPU 显式转换代理、BAT/PS1 编码及 ZIP 校验通过，GPU 实机待回传。双击 Run_G04b_J4C7.bat，回传 Results_G04b ZIP。G04b 未关闭。

### 9.2 J4C7 实测及 V8L2 完整链吞吐验证（2026-11-28）

- 证据 Results_G04b_20261128_153637_94290f.zip；FFmpeg SHA256 同 K6P3。52/52 renders、40/40 comparisons 命令成功，PTS 全一致，非像素完全等价。RGB16 bridge source PSNR：plain 75.257197、identity 75.257488、25% 78.938025、75% 66.395049、100% 68.106521、stress 70.590058 dB；chart 对应 74.589130/74.589130/67.955319/72.019538/66.412938/73.892060 dB；平坦色块中心平均最大码值偏差均为 1。显式 RGB full→BT.709 limited 转换解决 H3N8 bridge 错误。Normalized 75% 53.810407 dB（source），bilinear 44.609221、bicubic 43.289199、nearest 44.218037、center 51.019501；clip/left/nolinear 与默认一致，暂不继续调这些参数。混合 RGB/YUV 路线仍不及完整 RGB bridge。不能用 PSNR 或色块均值替代全部像素验收。
- V8L2 独立包 FGS_G04b_V8L2_Test.zip：复用 J4C7 CPU LUT 与显式 RGB16 bridge、K6P3 Plate/编码/自动输入。CPU/RGB bridge/normalized 三种 LUT × 默认 Vulkan 下载或 MH 双标志 CUDA 直通；75% LUT、35% Plate，4K30 360帧×3轮，先8帧编码及独立解码探针，成功路线进行32帧 Plate 后编码前 FFV1 hash/PTS/PSNR 及长测；连续两次失败停止。CPU_DIRECT 是判断 LUT 增量收益的关键参照。Normalized 仅诊断，不放行画质。RGB bridge 有额外 RGB16 上传/下载，必须先证实完整链净收益；否则保留 CPU LUT。沿用现有 T4K8 生成器、L8R2 环境和编码参数，不下载新依赖。Python 语法、6组图构造、模拟失败跳过/轮转、BAT/PS1 编码与 ZIP 检查通过；未执行 Windows GPU。双击 Run_G04b_V8L2.bat，回传 Results_G04b ZIP。G04b 尚未关闭，不改生产及既有 S4/HDR/FRUC 设备标志，不新建分支或 PR。

### 9.3 V8L2 实测：当前 GPU LUT 方案不放行，CPU LUT + CUDA 直通通过独立验证（2026-11-28）

- 证据 Results_G04b_20261128_154355_c783c7.zip；config.json 确认 FFmpeg SHA256 同 K6P3、RTX 4080、4K30/360 帧×3、LUT75%/Plate35%、HEVC Main10 P5 HQ VBR25M/max50M/buf100M/B4/LA16/AQ8。6/6 短探针、6/6 质量采样、18/18 性能轮均成功，全部长测独立解码 360 帧，BT.709 Limited 10-bit 标签一致。
- 中位 FPS（wall，包含启动和 flush、不含独立解码）：CPU_DL 36.6652、CPU_DIRECT 44.3094、RGB_DL 31.6647、RGB_DIRECT 36.1858、NORM_DL 62.7364、NORM_DIRECT 80.2645。CPU_DIRECT 对 CPU_DL +20.85%；RGB_DIRECT 对 CPU_DIRECT -18.33%。RGB bridge 不具备净性能收益，关闭此实现。Normalized 保留后续研究价值，但不得替换生产 LUT。
- quality.json：CPU_DIRECT 对 CPU_DL 编码前 32/32 hash 相同、Y/U/V PSNR inf；RGB_DL/DIRECT 均 0/32，平均 PSNR 66.373389 dB；NORM_DL/DIRECT 均 0/32，平均 53.763366 dB（V 48.588465 dB）；全部 PTS 相同。未开展真实素材的主观画质验收，不放行两种 GPU LUT。G04b 现有 libplacebo 候选评估完成，后续融合颜色转换/重采样与 LUT 的等价 GPU 实现另列研究，不阻塞 G04a。
- 下一阶段 G04c：仅准备 G04a 已验证路线的生产最小接入及实机验收，普通 SDR BT.709 Limited progressive HEVC Main10 Grain Plate（无 LUT/原 CPU LUT），双标志同时启用，blend_vulkan 后直接派生 CUDA，不加 libplacebo 中继；严格检查末端 CPU 滤镜、像素颗粒强度、帧率、输入范围等边界，不适用则保持原图与参数。旧 S4/HDR/FRUC、H264/AV1、字幕、复杂几何、其它颗粒、既有设备策略不动；真实素材及音轨、4K30/60、1080p、PTS/帧数/色彩、取消及特殊路径回归后再考虑发布。GUI/CLI 共用核心。生产源码本轮未改，未建分支/PR；后续 Windows CI 或分支须明确授权。

### 9.4 用户决策：Normalized GPU LUT 拟作为默认，修订 G04c 验收目标（2026-11-28）

- 本节取代 9.3 中“Normalized 不得替换生产 LUT”的阶段性决定，以及原 G04c 仅接入 CPU LUT + CUDA 的范围限制。历史实验数据不变。用户同意将创意 LUT 与无损传输分别验收：创意 LUT 不强求 CPU/GPU 逐像素一致，GPU Normalized 经真实素材视觉验收及兼容性验收后作为适用路线默认；原 CPU tetrahedral 保留为可选精确模式。显存传输优化仍须逐像素等价。
- 依据 V8L2：CPU_DL 36.6652、CPU_DIRECT 44.3094、NORM_DIRECT 80.2645 FPS；Normalized 相对原链 +118.91%，相对 CPU_DIRECT +81.15%；编码前综合 PSNR 53.763366 dB、V 48.588465 dB，H3N8/J4C7 平坦色块中心平均偏差不超过 1 个 10-bit 码值。50 dB 综合 PSNR 是建议的 FGS 初筛门槛而非行业标准或自动放行条件；低于门槛或局部/分量异常须专项分析，不能仅凭均值否决或接受。色度重采样为剩余偏差的主要待验证解释，不声明肉眼不可见。
- G04c 第一步：独立真实素材 A/B（先 LUT 单独，后 LUT+Plate），使用 FGS 实际 CUBE 与强度 0/25/75/100%，覆盖肤色、灰阶、高光暗部、天空、霓虹、高饱和边缘、渐变及细纹理；同帧无损输出、随机 A/B/滑动及 1:1 对照，保存 PSNR 分量、局部异常、范围/矩阵/标签、裁切、PTS；0% 应按既有 LUT bypass 语义处理。核对实际 LUT DOMAIN_MIN/MAX、越界、兼容 LUT 转换、预混合节点强度与预览，确认适用边界。只有用户确认视觉表现后接入默认路线。
- G04c 第二步：初期范围限已验证的普通 SDR BT.709 Limited progressive HEVC Main10 Grain Plate，含无 LUT/CPU 精确/GPU 高速；单独 LUT 的 GPU 路线也先独立验证，未通过不得扩大默认适用范围。GPU 用 FFmpeg libplacebo lut_type=normalized 与既有预混合节点技术；不采用已淘汰的 RGB16 桥接或 native YUV LUT。直接 CUDA 使用 disable_multiplane=1,disable_host_image_copy=1，严禁全局修改、删减或重排既有成功设备策略。GUI/CLI 同核心、预览与编码一致性需验收；不支持的 LUT、色彩、硬件或流程组合沿用原 CPU 路线，明确显示实际模式。HDR PQ/HLG、S4、FRUC、H264/AV1、FGSIM、复杂几何/字幕等不擅自扩展。4K30/60、1080p、音画同步、取消、特殊路径及旧路线回归通过后才发布。
- 交接时仅更新文档，无生产源码、分支或 PR 变动。下一窗先读取 AGENTS.md 及本总卡，核对 v5.1.07/72f498b2 与最新 master；先交付独立视觉验收包，未经明确授权不创建分支/PR/触发 Windows CI。测试素材优先复用既有全自动合成测试并提供真实片段选择机制，不强制下载依赖。

### 9.5 G04c M9K4 独立真实素材视觉验收（待实机）

- 已核对 v5.1.07/72f498b2 与 master/6ff4cbd3，仅 TODO 文档和索引变更；完整读取 AGENTS.md 和本卡。用户提供原 FGS_G04b_V8L2_Test(1).zip，继承其 CPU tetrahedral、GPU normalized、Plate blend、MH 双标志和 L8R2 启动器，不重新下载依赖。
- 交付 FGS_G04c_M9K4_Test.zip（SHA256 8a4306d3f43f5986d3cabde2db053c45d596830fb9b6e620a60c984482db8552）。选择多个真实 SDR BT.709 Limited progressive YUV420 8/10-bit 源、一个实际 FGS standalone 3D CUBE、可选真实 Plate（取消使用 V8L2 固定种子 Plate），每个源默认三个可指定的时间位置，每处连续四帧；0% 真 bypass，25/75/100% CPU blend 与 GPU 节点预混合。仅标准 [0,1] 输入域和有限 [0,1] 节点，非标准 LUT 不裁切或静默替换。单独 LUT 和 LUT+Plate 35% 分别测试；Plate CPU/GPU 各自比较默认 Vulkan 下载与 MH CUDA 直通后下载采样，要求 hash/PTS 等价。无损 FFV1 保留本地，第二帧统一 BT.709 YUV→RGB 16-bit PNG 供 localhost 浏览器盲测，屏幕实际显示精度另计；随机 A/B、滑动、单张、1:1、拖动及备注。回传仅日志、PSNR、帧 hash/PTS、局部 4×4 区域及 nominal range 统计、盲测答案和映射，不含实际媒体。50 dB 仅初筛。该包不进行生产 NVENC 编码或测速。
- 本地 Linux CPU 代理输出、10-bit 标签、帧 hash/PSNR、PNG、LUT/滤镜图矩阵、局部码值统计、特殊字符路径及 localhost API 验证通过；Python/JS 语法、BAT/PS1 BOM、ZIP 检查通过。Windows GPU、浏览器实际交互及 PowerShell 启动器待验收。G04c 第一阶段尚未关闭，等待 Results_G04c_*.zip。无生产源码变动，未创建分支或 PR；文档更新使用 skip ci。

### 9.6 M9K4 第一轮真实素材实测（2026-11-28）

- 证据 Results_G04c_20261128_163415_a08080.zip；FFmpeg SHA256 同 K6P3/V8L2。AV1_SDR.mp4，1920×1080/60fps/10-bit BT.709 Limited，缺 transfer/primaries 经用户确认 SDR，取 2/5/8 秒各4帧；Fujiflex-Crystal-Archive-New-Version.cube，33³；使用自动生成的固定 Plate，35%。66 个无损输出的格式/色彩标签均为 yuv420p10le/BT.709 Limited。
- 24/24 盲测答案 same（含6组零强度控制），45/45 PTS 一致；27/27 严格等价比较通过（108/108 帧 hash 一致，含21组显存传输）。18组非零强度 CPU/GPU 比较中17组综合 PSNR ≥50dB，范围49.901986–62.362243dB。单独 LUT 25/75/100% 最低分别58.622404/52.254194/49.901986dB；Plate 后最低58.968583/55.619903/53.545125dB。
- S02_LUT_100：综合49.901986dB，Y/U/V 56.186662/44.174551/48.695926dB；第二帧 Y/U/V 平均绝对误差1.045/2.651/1.498码值，最大55/84/61码值，U 最大误差区域平均8.062码值。该帧两边均无 nominal range 越界；盲测 same。全组累计 Y 越界计数两边均991340，U/V 均0；不将累计计数相同解释为逐像素裁切等价。保留低于初筛门槛的记录，不单凭0.1dB差距否决创意 LUT。首轮视觉验收通过，未覆盖不同真实源、真实扫描 Plate 和4K视觉验收；复用 M9K4 补测，无须开发新包。完成后进入生产最小接入，未改生产源码/分支/PR，文档提交使用 skip ci。

### 9.7 M9K4 第二轮真实素材验收：视觉阶段通过（2026-11-28）

- 证据 Results_G04c_20261128_165102_35e8cc.zip；FFmpeg SHA256 同 V8L2。真实 VP9 UHD SDR 3840×2160 24000/1001 8-bit BT.709 Limited，缺 transfer/primaries 经用户确认 SDR；取22.097/55.242/88.388秒各4帧。VEL_Warm_Film.cube 33³，35% Plate 仍为固定种子合成素材（make_plate.argv.json）。特殊字符路径 H:\\Tester & ( ) ^ % ! -=\\。
- 24组视觉对照，18组 same、6组 skip（用户说明全黑内容跳过），无可见差异报告；非零强度中14组 same、4组 skip。45/45 PTS 一致，27/27 严格等价比较108/108帧 hash一致。18组非零强度 CPU/GPU 综合PSNR 59.975215–69.046313dB，均超过50dB初筛线。第一轮用户补充：素材有重颗粒，使用屏幕放大镜仍看不出差异。
- 两轮独立真实素材视觉验收通过，结束 G04c 第一阶段，不再提高画质门槛或重启 RGB16 桥接。实际扫描 Plate、生产 NVENC 编码、4K30/60、1080p、预览一致性、音画同步、取消、特殊字符路径、GUI/CLI 核心及旧路线回归仍属于第二阶段验收。按9.4严格限定初期适用范围，保留CPU精确模式及两项 Vulkan 标志；未经授权不建分支、PR或触发Windows CI。生产源码尚未改动。

### 9.8 G04c Q8V6 生产候选（待 CI 和实机）

- 用户授权 test/g04c-gpu-lut 和 Windows CI。核对 v5.1.07 完整源码及后续文档提交。仅对 RTX 4080、HEVC Main10、BT.709 Limited progressive、原帧率、软件解码、无其它滤镜组合的普通路线放行。默认 GPU Normalized；右键 LUT 勾选框可选 CPU tetrahedral，LUT_PROCESSING_MODE / FG_LUT_PROCESSING_MODE。标准独立 CUBE 节点 [0,1]、2–65 阶，0% bypass；超出条件保留原 CPU 路线。无 LUT/CPU/GPU 的普通 Plate 直通均保留两标志；LUT 单独 GPU 下载。颗粒采样图保留 CPU 帧。LUT 四档预览使用原尺寸 FFV1 取帧和共同 Normalized 图；输出预览沿用生产计划；独立高级实时预览保留旧渲染器并提示差异。无版本变更，无正式发布；CI 和 RTX 4080 实机验收待执行。

### 9.9 G04c 正式版收尾（2026-11-28）

- M4P6（7708f88a）用户验收通过。4K 23.976 fps + Kodak Plate 的 GPU Normalized／CPU tetrahedral 均走 Vulkan → CUDA，任务耗时 10.824／14.029 秒。4K60 10-bit SDR 和 1080p VFR 独立 GPU LUT 成功，均输出 HEVC Main10 并复制 AAC 音轨。
- AV1 外框保护、Grain Table 默认显示全部、LUT G/C 显示和 BT.2390 大小写随 v5.1.08 收尾。日志覆盖特殊路径和音轨复制，未单独记录播放验收及取消清理。

- 正式版发布提交 `8d3f0ec5635b3690ca53216087cf68fd7acd6953`，[v5.1.08 Release](https://github.com/rampageX/FilmGrain/releases/tag/v5.1.08)，Windows CI `46142945244` 成功。Stable 与完整源码均核对两份 Dune2 表已移入 `2160p` 并带 `00_3840x2160_` 前缀，测试分支已删除。

## 10. G06 HDR→SDR GPU 滤镜衔接（2026-11-28）

- 基线 v5.1.08 / `8d3f0ec5635b3690ca53216087cf68fd7acd6953`，开工时 master 只领先一个 TODO 文档提交。SharedHdrPreprocessCore.cs:321 的 Vulkan 色调映射后下载，:427 经过 planar 10-bit CPU 格式，NativeHevcCore.cs:518–527 的 Plate 前上传及合成后下载是首批目标；:461 的 G04c 适用条件明确排除 HDR→SDR。现有合并编码已去除逐行 HDR 中间文件，保留现有时间轴和颜色处理。
- Q7M2 实测证据 Results_G06_20261128_201743_d5b43e.zip；FFmpeg SHA256 `2dcfa6d24b5076ab9f92b22655d241d76d549fdbe0e3ae7805cf5af9b5d29331`。4K PQ 30fps + Kodak Vision3 250D Plate 35%，原链/双标志/前端/末端/双端中位 FPS 30.2242/30.8700/41.9844/34.0144/51.3421，双端 +69.87%；无 Plate 58.5007→65.0736。1080p 三种 PQ/HLG 素材无 Plate 113.6344→123.2177、127.6848→147.9808、166.7067→198.4264 FPS，帧 hash/PTS 一致。1080p 使用 4K Plate 时，双标志本身导致与原链的像素差异；仅去除传输并非差异来源。
- R8K4 实测证据 Results_G06_20261128_210449_73e9a4.zip，同 FFmpeg SHA256。4K HLG 60fps、同尺寸 Kodak Plate、8 秒/480 帧，HEVC Main10 P5 HQ VBR25M/max50M/buf100M/B4/LA16/AQ8。Hable、Spline、BT.2390 各默认/非默认，7 路共42组32帧采样均 hash/PTS 一致（无 Plate 与对应无 Plate 基准比较）；21轮编码成功且独立解码480帧。原链/双标志/前端/末端/双端中位 FPS 34.8411/35.3435/51.5209/42.2713/68.3875，双端 +96.28%；无 Plate 68.2820→84.5738，+23.86%。同 Plate 的编码文件大小均25832667字节，不据此声明码流相同。抽查双端输出 BT.709 Limited 10-bit 60fps，8秒，AAC 音轨起点0；播放同步及取消仍需生产验收。
- R8K4 缩放隔离：仅对原4K ProRes HQ 10-bit BT.709 Limited Plate 执行相同 fps/format/上传/下载，默认、仅 disable_multiplane、仅 disable_host_image_copy、双标志四组原尺寸均8/8 hash相同；加入 scale_vulkan=1920x1080:scaler=bilinear 后分别8/8、0/8、8/8、0/8。仅 disable_multiplane 和双标志的缩放输出 hash 彼此相同，Y/U/V PSNR 28.4432/inf/inf，综合30.2041dB。已隔离到 disable_multiplane=1 与此缩放组合，尚未确认底层采样机理及哪个布局符合理论 bilinear。1080p HLG Hable 完整图仅保留默认设备或仅 host 标志并去掉前端往返，32/32 hash及PTS与原图一致，尚未测速且未验证其它曲线。
- 首批生产候选（待授权及源码审计）：RTX 4080、逐行、原帧率、软件解码、HEVC Main10、仅 Vulkan HDR→SDR（Hable/Spline/BT.2390），不附加 LUT/CC/几何/字幕/插帧/其它滤镜；无 Plate 或普通同尺寸 Plate 35% 等既有完整强度语义，复用 G04/S4 双标志及 CUDA 派生，保持色彩参数、metadata 清除和合并时间轴/EOF select。缩放 Plate 暂保留原链，默认设备前端优化另行验证后再放行。不全局改动两标志，不擅自改变已有 G04/S4；G04 及其它使用双标志且缩放 Plate 的路径需单独核对，不能从4K→1080结果直接推断所有缩放方向。保留 CPU 算法及既有 fallback。实际 GUI/CLI 入口、预览、独立 HDR→SDR 工具与 encoder pix_fmt 约束需继续审计；正式接入、Windows CI、真实播放、取消/临时文件和回归未执行。G06 尚未关闭，生产源码不变。

### 10.1 用户决策与 G06b/G06c 接力（2026-11-28）

- 用户已制作 2160p、1080p 两套扫描 Plate，不要求为每种电影宽高比另制颗粒。优先解决缩放异常，暂缓 G06c 正式接入；完全同尺寸只是当前双端直通的验证边界，不是永久产品限制。
- G06b：先核实 `SharedGrainCore.NeedsPlateScaling` 的完整定义及实际处理尺寸、Plate 尺寸探测、缩放顺序；NativeHevcCore.cs:240/295/503 已确认以 processingWidth/processingHeight 调用该 helper。以 R8K4 的独立 scale_vulkan 隔离为起点，复用已验证测试框架和同一 FFmpeg。追查实际 Stable 二进制对应的 FFmpeg 源码（不能假定 fork master 等于 Stable），重点比较 multiplane / separate-plane 的 P010 luma、chroma 格式、采样坐标及 shader。用可计算参考图（常量、斜坡、脉冲、棋盘）和真实 Plate 判定哪一条符合 bilinear；不先假定默认布局一定正确。覆盖 3840×2160→1920×1080、1920×1080→1920×800、3840×2160→3840×1600、反向放大及非等比例缩放，并保留原尺寸控制组。分别比较默认、单 multiplane、单 host、双标志，记录 Y/U/V 误差、帧 hash、PTS、色彩范围与标签；有候选修复后验证完整 HDR→SDR+Plate 双端直通及 SDR G04 缩放路线、性能和 S4 等受影响路径。不得以裁剪替代现有缩放、不得全局删除或改变两项 Vulkan 标志，不以用户新增 Plate 分辨率绕过问题。若需要 FFmpeg 修复，先定位并给出最小补丁及独立复现；未经明确授权不建分支、PR 或触发 Windows CI。
- G06c：待 G06b 得到可复现、正确的缩放方案及完整链验证后，再按第10节边界接入；缩放未解决的路线仍保留安全原路径，不静默宣称高速。颗粒选择界面新增实际尺寸与动态路线提示（匹配且当前编码组合支持直通 / 需要缩放但已验证支持直通 / 使用常规路线），由共享核心的真实处理尺寸和路线资格决定，而非只按宽度或文件名标签判断；参数变化应同步更新。复用既有控件，GUI/CLI 编码核心一致，提示不得承诺未经验证的性能。正式接入前核对预览、时间轴、音频、取消、临时文件、特殊字符路径和已验收旧路线。G06a 关闭独立诊断阶段；G06 总项仍未关闭。本次仅更新文档，不改生产源码。

### 10.2 G06b 首轮静态诊断（2026-11-28）

- 重读 AGENTS.md 及本卡；master 相对生产 8d3f0ec5 的比较仅列出本 TODO 变化。按实测版本字符串读取 FFmpeg Fork 47b92841e33b 的 `libavfilter/vf_scale_vulkan.c`、`libavfilter/vulkan/scale.comp.glsl`、`libavutil/vulkan.c`、`libavutil/hwcontext_vulkan.c`。此为版本标识指向的源码，8.2/8.3 记录的 host 选项源码与实测差异尚未解决，不宣称完整构建源码已核实。
- P010 默认候选为一张 G10X6/B10X6R10X6 双平面图像；disable_multiplane 路径使用独立 R16_UNORM / R16G16_UNORM 图像。视图创建根据实际图像数量选择 COLOR 或 PLANE aspect。scale_vulkan 使用归一化坐标、VK_FILTER_LINEAR 和 CLAMP_TO_EDGE；MODE_COPY 的 Y 采样使用 (pos+0.5)/imageSize(output) 经 crop_range/crop_off 调整，UV 另外按 chroma siting 和 textureSize(input) 计算。尚未获得实际 Vulkan 图像尺寸或采样结果，不能确认哪个布局正确，也不应直接修改公共 Shader。
- 生产 NativeHevcCore：processingWidth/Height 来自 ResizePlan 或输入尺寸，Plate 转 P010 后上传、按 grainScale 选择 scale_vulkan=bilinear，再 blend_vulkan。G04cDirect 的资格未排除 grainScale；此前 K6P3 合成 Plate 1080p→4K 等价，而 R8K4 真实 Plate 4K→1080p 不等价，需用同一确定性样本覆盖放大/缩小及单轴缩放，不能概括所有方向。SharedGrainCore 完整定义未定位（猜测文件名返回404），继续审计。
- 下一轮优先使用输入像素中心映射 x=(xo+0.5)*Wi/Wo-0.5、y=(yo+0.5)*Hi/Ho-0.5 的四邻域插值独立参考（边缘 clamp，P010 按有效10-bit比较）；用常量、斜坡、脉冲、棋盘及真实 Plate 区分几何采样误差与量化误差，记录四个设备选项和实际帧/视图尺寸证据；nearest 可作为定位采样器的辅助对照，不作为生产替换。候选修复后才进入完整链。
- 已在 Library 定位 FGS_G06_R8K4_Test.zip、FGS_G06_Q7M2_Test.zip 和对应 R8K4 Results ZIP，但原始字节 materialization 被拒绝；需要用户重新附上最新 R8K4 完整测试包及其结果，保持测试框架连续性。未编写替代测试包，未确认根因，未修改生产或 FFmpeg 源码，未建分支/PR，未触发 CI。

### 10.3 G06b N4V7 数学参考与缩放隔离（待实机）

- 用户补传 R8K4/Q7M2 完整测试 ZIP 和 R8K4 原始结果 ZIP，已恢复测试框架连续性。原始 config、Plate probe、隔离 argv/log/hash/PSNR 与第10节记录一致：4K ProRes HQ yuv422p10le 转 P010 后上传，原尺寸等价，加入 1920×1080 bilinear 后 M_ONLY/DUAL 的 Y 不等价。无新的 GPU 实测结论。
- 交付 FGS_G06b_N4V7_Test.zip，SHA256 `713ca9899d8e0339280d1eab444b67a73d48943f8711e3789db71b46655e6715`。复用 R8K4 的 Python 标准库、Windows BAT/PS1 启动器、设备参数、命令与日志保存；强制核对同一 Stable FFmpeg SHA256。选择 2160p 和 1080p 真实扫描 Plate，不需 HDR 输入。两套尺寸各四帧确定性图（常量/XY斜坡/脉冲网格/棋盘）及真实 Plate 两帧，原尺寸上传下载、显式原尺寸缩放、4K→1080、4K→3840×1600、1080→1920×800、1080→4K、1080→2560×1440，另含 nearest 定位控制；22组×4设备配置，共88次短渲染。
- 独立数学参考直接计算 Y 像素中心 bilinear、clamp-to-edge，固定网格、边缘和随机坐标采样，记录误差/异常位置，非全帧理论比较；全帧及Y/U/V哈希、范围、showinfo PTS/色彩标签、布局间差异PSNR。UV 暂不宣称独立 chroma siting 正确；nearest 半点舍入仅作诊断。计时不用于性能验收；实际 Vulkan 视图尺寸及根因仍未确认。
- Python 语法、参考算法、CPU P010 格式往返、12组 CPU 代理矩阵及特殊字符路径、BAT/PS1 BOM、ZIP 完整性检查通过；Windows GPU 和最终 PTS 正则比较尚待实机，CPU swscale 不作为数学参考。双击 Run_G06b_N4V7.bat，回传 Results_G06b ZIP。无生产/FFmpeg 源码变更、无新分支/PR、无 CI；完整 HDR→SDR 与 G04 缩放链留待正确候选路线验证。

### 10.4 G06b N4V7 实测：双标志布局符合 Y 数学参考；J8P3 完整链复验（2026-11-28）

- 证据 Results_G06b_20261128_213514_f447b5.zip；Stable FFmpeg SHA256 与 R8K4 一致，88/88 渲染成功。22组66帧的 M_ONLY/DUAL 全帧 hash 66/66 一致；DEFAULT/H_ONLY 对应帧一致。原尺寸仅上传下载全布局一致。1080p 原尺寸显式 scale_vulkan 和 4K→1080p 出现异常：DEFAULT/H_ONLY 的真实 Plate Y 最大采样误差分别151/196个10-bit码值，M_ONLY/DUAL 分别0/0.75。合成1080p identity 棋盘最大873、脉冲812码值；4K→1080p 合成脉冲最大402；双标志上述棋盘和脉冲采样符合数学参考。合成非恒定图在这两种输出1080p的情形中UV平面hash也不同，尚不能以旧真实Plate UV一致推广。4K→3840×1600、1080p→1920×800、1080p→4K/2560×1440 四布局完全相同，真实Plate Y最大采样误差1.15/1.08/0.94/0.98。修正“默认布局是正确参照”的隐含假设；目前双标志路线是更准确的Y采样候选，而不是异常来源。原始PTS布尔值33/66为false，系真实Plate showinfo额外处理第三帧而输出仅两帧导致长度判断错误；重新核对实际输出对应前N帧PTS，66/66一致。
- 最可能的底层解释为目标1080高度被按1088参与归一化坐标。N4V7 identity棋盘坐标(1090,135)理论940，实测67；以1088为分母的预测67.22。1080p斜坡(104,956)实测471、该模型471.97；4K→1080p脉冲(1024,306)实测530、该模型531.01。部分点仍有其他小量差异；实际图像尺寸/Shader编译来源和根因仍未确认。不能据此修改全局设备标志、公共Shader或宣称上游Bug已经完全定位。
- 交付 FGS_G06b_J8P3_Test.zip，SHA256 `6ae18dd0298ed4f0aae56bc64951cee51794f6d5444dcfe04a2d97264b930550`；复用N4V7和R8K4原脚本。第一阶段26次合成短渲染，默认/双标志、1072/1080/1082/1088/1090/1104及相邻宽度、控制组，比较真实尺寸和16/32对齐尺寸采样模型；新增UV中心色度位置假设下的独立参考及全平面hash，不宣称已确认实际色度位置。第二阶段选择真实逐行HDR/SDR与两套Plate，交叉非同尺寸；HDR Hable/Spline/BT.2390 默认/非默认六组，SDR普通无LUT的G04形态；A_BASE默认下载、B_FLAGS双标志下载、E_BOTH双端直通。用双标志下载32帧hash/PTS而非默认布局作为直通等价基准，同时记录相对默认的差异。通过质量门槛后进行8秒×3次HEVC Main10同参性能、独立解码、输出PTS及音频起点检查。
- 本地Python语法、Y/UV identity数学参考、18组HDR/SDR滤镜图构造、特殊字符路径、BAT/PS1编码、ZIP检查通过，未执行Windows GPU。等待Results_G06b_J8P3 ZIP；G04 GPU LUT组合、S4/FRUC回归、播放同步和正式接入仍待后续验证。不修改生产或FFmpeg源码、不创建分支/PR、不触发CI。

### 10.5 G06b J8P3 实测：缩放路线独立验收通过，进入 G06c（2026-11-28）

- 证据 Results_G06b_J8P3_20261128_214307_54d7b3.zip，Stable SHA256 与 Q7M2/R8K4/N4V7 相同。26/26 合成短渲染成功。默认布局的 1920×1080/1082/1090、1918×1080/1922×1080 最大 Y 采样误差分别873/867.95/853.94/875.54/865；双标志分别0/2.91/2.74/3.11/3.24。1072/1088/1104/800 与 3840×2160 控制组布局间4/4帧hash一致。4K→1080默认Y最大402、UV最大850，双标志Y 0.5、UV 0.75。UV 独立参考以 center siting 为条件；合成源标签 unspecified，不能推广所有色度位置。双标志13组最大Y误差4、UV 3.3，来自插值/量化参考差异，不宣称与数学浮点值逐像素完全相同。
- 默认布局1080/1082以1088作Y采样分母，1090以1104作分母，最大误差降至2.51/2.51/2.74；1918×1080按1920×1088预测最大2.51，1922×1080按1952×1088预测最大6.19。强证据支持默认多平面布局对齐尺寸参与归一化导致采样错误，但尚未直接读取 GPU imageSize/textureSize 或确认驱动与Shader的责任，不宣称底层根因已完全定位。不以裁剪、强制对齐输出或删除设备标志规避。独立上游最小复现/诊断可以后续单列，不阻塞正确双标志路线。
- 六个真实源，两套真实扫描Plate，9个非同尺寸组合；29组参数（4个HDR组合×6曲线参数、5个SDR组合×1），87/87采样成功；E_BOTH 对 B_FLAGS 29/29组、928/928帧hash/PTS一致。默认对双标志21/29组一致；3840×1608 SDR的两组Plate及1080p HLG六组曲线差异均为0/32 hash，不能以默认布局做正确性金标准。81/81编码及独立解码通过，27组三路线的完整输出逐帧PTS/duration列表一致，81组视频及音频起点0。HLG短源132帧，其余192或240帧，比较均使用实际帧数。未开展播放同步人工确认。
- A_BASE→E_BOTH 中位FPS：2560×1440 HDR/2160p Plate 42.70→56.17 (+31.5%)，/1080p 58.17→83.50 (+43.5%)；3840×1608 SDR/2160p 44.99→52.43 (+16.5%)，/1080p 62.40→74.77 (+19.8%)；2560×1072 SDR/2160p 62.16→66.55 (+7.1%)，/1080p 96.20→115.39 (+19.9%)；3840×2160 HDR/1080p 34.33→61.65 (+79.6%)；1920×1080 HLG/2160p 34.38→37.47 (+9.0%)；3840×2160 SDR/1080p 51.33→63.46 (+23.6%)。HDR完整链为Hable默认测速，其余曲线做32帧质量等价验证。
- G06b 独立缩放路线验收完成，G06c 可按第10/10.1节既有生产条件接入同尺寸与需要缩放的普通Plate及无Plate路线，保留两标志和现有算法、强度、时间轴；不得扩大为所有硬件/所有组合自动直通。G04 已有缩放候选保持不变；本轮SDR不含LUT，G04 GPU/CPU LUT组合、S4、FRUC、播放同步、取消清理、预览/GUI/CLI一致性及实际路线提示均列入生产候选回归，尚未通过。对默认多平面异常暂不全局修改；上游专项另列研究。G06总项仍未关闭。仅更新文档，未改生产/FFmpeg源码、未创建分支/PR或触发CI；G06c Windows CI及分支需用户明确授权。

### 10.6 G06c M9K6 生产候选（Windows CI 与实机待验）

- 从 v5.1.08 整合包核对正式 Release SHA256、生产源码及 master 文档提交。用户已授权 test/g06c-hdr-gpu-direct 和 Windows CI。仅共享 HEVC Main10 原帧率软件解码的 RTX 4080 普通路线、BT.2020 Limited PQ/HLG 10-bit、Hable/Spline/BT.2390；无 Plate 或已探测实际尺寸的偶数宽高 Plate，保留 bilinear。排除 LUT/CC/缩放裁剪/边框/插帧/其它滤镜组合，保留 G04/S4/FRUC 原路线。合并时间轴及参数生成后才启用双标志并移除传输，Hable 保留原 CPU 回退。颗粒区复用主题标签，异步探测实际尺寸，动态判断当前选中视频及完整状态。新增 G06c Windows 静态契约和受保护路线回归。未进行 GPU 实机或用户验收，未发布，G06 未关闭。
- M9K6 Windows CI：C# 编译及 Framework API 3053/3053 通过；新增 G06c 图契约发现 gamut_mode 前的 libplacebo 选项分隔符应为冒号，候选不交付。R7Q2 仅修正该边界及测试包后缀，重跑同一套契约。
- G06c R7Q2：Windows 编译、36 组 G06c 滤镜图契约以及 G04/R08/R07/R02/S4/R03/R04c/时间轴契约通过；旧 UI 启动测试仍以单参数反射调用已增加可选第二参数的 ShowTrueHdrDialog，触发 TargetParameterCountException。V4N8 仅修正测试调用及交付后缀，生产代码与 R7Q2 相同，重新运行 Windows CI；待实机验收，不关闭 G06。

### 10.7 G06c V4N8 实机日志及 HDR 快捷设置（2026-11-28）

- Windows CI 46154455433 全部通过。用户回传任务日志：8/8 G06c 编码成功，包括 4K PQ59.94 无 Plate / 同尺寸 / 1080p Plate，以及 1920×804 HLG 与 1080p/4K Plate、Hable/Spline/BT.2390 非默认参数；均记录双标志与 CUDA 派生，保留 AAC。4K 同尺寸 32.020s、1080p Plate 22.528s；HLG 宽银幕两尺寸 Plate 5.405s/10.139s。G04 GPU Normalized / CPU tetrahedral 独立 LUT、S4 内框及外扩 GPU 路线成功。NVEncC FRUC 10-bit SDR 按原安全门槛拒绝，换 8-bit VFR 素材成功；FRUC Vulkan HDR 保留成功（未测试 HDR→SDR + FRUC）。日志未证明播放同步、取消后清理、CLI 实机或 Plate UI 提示验收，G06 未关闭。
- 用户要求 HDR→SDR 快捷高级设置增加 HDR 输入处理。K8H3 在已验收候选 V4N8 基础上仅复用主高级设置的 ThemeComboBox、现有语言键和 HDR_POLICY 值映射；确定保存主编码策略及曲线参数，取消不写，独立开始编码仍明确 HDR→SDR，不改变独立工具语义。下移 HDR 专用控件 30px 保留原窗口大小，SDR→TrueHDR 不变。新增实际窗口三策略读回及 OK/Cancel 审计；待 Windows CI 与用户 UI 验收。

### 10.8 G06 结项（2026-11-28）

- 正式发布基线为用户验收的 K8H3 commit `e85c78f85ea68e12bf69eba92d45005ef2ff8557`，Windows CI #46157003187 成功。V4N8 的 G06c 核心未变；K8H3 仅新增共享 HDR 输入策略 UI。用户确认提示、取消清理、设置及音画同步正常。
- 补充日志：AV1 HDR→SDR BT.2390 + FRUC Vulkan 59.94→119.88 成功；HEVC + 4K Ilford Plate + HDR→SDR BT.2390 + FRUC Vulkan，10.016 秒片段，13.413 秒完成，HEVC Main10 BT.709 119.88 FPS；取消测试进程树正常退出。G04 GPU/CPU LUT、S4 内外框及 NVEncC FRUC 回归保留原路线。现行 .NET 普通编码没有独立 CLI 入口（README 明确命令行仅导入文件），该项不适用；不修改归档 Legacy BAT。
- G06a/G06b/G06c 全部结项。默认多平面布局采样异常继续列为上游专项，不修改 FFmpeg 公共 Shader 或全局设备策略，不阻塞已验证路线。正式发布 v5.1.09，Windows runner 打包；发布成功后按已验收 SHA 删除 test/g06c-hdr-gpu-direct 及 release/v5.1.09。

## 11. G02/G03a FRUC Vulkan 独立 A/B（2026-11-29）

- 生产基线 v5.1.09 / `beeb4a5fe9d2bbd21e3f81073b21824762723852`。原始证据：`Results_G02_G03a_K7R4_20261128_233255_f8c7f2.zip`、`Results_G02_G03a_K7R4_20261129_010102_2c19f1.zip`、`Results_G02_G03a_SDR_M4N8_20261129_013926_9d7380.zip`。首包 SDR 源因色彩元数据不完整跳过；第二包新增 24p PQ；M4N8 补齐 4K 24p 10-bit BT.709 Limited SDR。三包均分开记录 Stable/Master。
- 实际测试为 HEVC Main10 P5 HQ VBR25M/max50M/buf100M/B4/LA16/AQ8，FRUC 2× medium、grid=4（8 探针失败，设备 mask=0x7；不是 grid=7），Plate 35%、同尺寸 2160p 与异尺寸 1080p，32 帧质量采样、6 秒×3 轮测速。M4N8 Stable SHA256 `2dcfa6d24b5076ab9f92b22655d241d76d549fdbe0e3ae7805cf5af9b5d29331`，Master `414ac5eba6fa445798fb6aadd2b4a8db4b5daa9bd11140a44a8dd242566af51f`。
- 路线定义：A_BASE 默认设备及 CPU 往返；B_FLAGS 双标志下载；P_GPU FRUC→Plate 去除主机往返（HDR保留 P010 直接衔接；SDR/HDR→SDR 使用 libplacebo NV12→P010）；T_CUDA 保留原 FRUC 前后转换、Plate 后 hwupload=derive_device=cuda；PT_GPU 后两段联合。H_CPU_SHORT、H_LP、H_TONE8 分别测试 HDR→SDR 到 FRUC 的 CPU 简化、GPU 转换及直接 NV12 输出。
- HDR 保留：P_GPU/T_CUDA/PT_GPU 入围，编码前采样 hash/PTS 通过。首包 Stable PQ 2160p/1080p Plate A_BASE→PT_GPU 为37.19→61.24、45.84→77.68 FPS；HLG 37.84→61.88、45.88→77.95。Master 分别36.78→60.41、45.20→77.23；HLG36.75→56.05、45.65→77.78。第二包 24p PQ Stable 33.28→52.68、41.27→59.85；Master 34.05→54.32、42.35→60.42。
- HDR→SDR：T_CUDA 入围；首包 Stable PQ 34.02→38.84、38.71→46.10，HLG32.33→37.06、38.50→45.53 FPS；Master PQ33.38→38.65、38.44→45.79，HLG33.54→38.97、38.64→45.72。三条前端简化/直通路线 H_CPU_SHORT/H_LP/H_TONE8 在 FRUC 前均为0/32 hash，不能作为等价替换。SDR/HDR→SDR 的 P_GPU 在 Plate 前即0/32 hash，PTS仍一致；差异先隔离到 NV12→P010 转换实现，不宣称已确定量化/范围/色度差异的根因或视觉影响。
- M4N8 SDR：四组（两构建×两Plate尺寸）B_FLAGS/T_CUDA 编码前均32/32 hash及PTS一致；P_GPU/PT_GPU均0/32 hash、PTS一致。A_BASE→T_CUDA 中位 FPS：Stable 2160p 38.5013→46.6128（+21.1%）、1080p 45.0709→55.0030（+22.0%）；Master 2160p 37.5122→45.1945（+20.5%）、1080p 44.0032→54.4511（+23.7%）。36/36编码成功，全部288帧，Main10 BT.709 Limited、PTS/帧数/节奏/音视频起点及时间轴比较、独立解码通过；未进行人工播放验收。
- G02/G03a 本轮独立 A/B 完成，生产候选：HDR保留 P010 FRUC→普通 Vulkan Plate→CUDA/NVENC 双段直通；SDR及HDR→SDR 保留已有 FRUC NV12 与 CPU 格式转换，仅开放 Plate→CUDA/NVENC。两个 Vulkan 标志必须保留；仍须核对生产路线资格、实际 grid/性能档位、尺寸和缩放、合并时间轴、色彩及输出参数，禁止扩大至未经验证组合。G04/G06/S4 已验收路线不改，FGSIM 不研究。G03a 非等价转换保留原链，可单列 G03b 研究量化差异；在有新的等价证据或用户明确认可视觉差异前不接入。
- 下一阶段建议 G02/G03c 最小生产接入与实机验收，重点是真实 GUI 路线、原时间轴、音画播放、取消清理及 G04/G06/S4 回归；仅已验证的 HEVC Main10 普通 Plate 组合，不改变现有插帧位深与精度。无生产源码改动，无新分支/PR/CI；正式测试分支与 Windows CI 需明确授权。G02/G03 总项仍未关闭。

### 11.1 G02/G03c Q8M6 本地候选（2026-11-29）

- 官方 v5.1.09 整合包 SHA256 `b1090f6d9d2e6b2272699e27c4335e9cacf1ba3953ebd1dd7247817fa9f219ec`；内部 Stable SHA256 与官方一致。关键生产 C# 的 LF Git blob 与 `beeb4a5f` 一致；master `e2304565` 相对该生产提交仅 AGENTS.md 与本 TODO 变化，已同步并验证两份最新文档的 Git blob。
- 仅普通 RTX 4080 HEVC Main10 / 软件解码 / 10-bit 逐行 Limited BT.709/PQ/HLG / FRUC Vulkan 2× medium / grid 4（AUTO 缓存证据与实际解析均为4）/ 已探测偶数宽高 Plate。排除 LUT、CC、其它滤镜、边框、缩放裁剪、硬解、非验证 grid/性能档与无 Plate；既有配置不改，非入围组合保持原路径。复用 G04/G06 公共普通路线资格及两设备标志，既有 G04/G06 非插帧条件不变。
- NativeHevcCore 仅标记符合条件的 FRUC 主阶段；SharedFrucCore.PrepareStage 在 HDR 合并及 AUTO grid 解析之后、既有时间轴处理之前应用 G02c。HDR 保留消除 P010 FRUC 后下载/再上传，保留 setpts 与 HDR 信号；SDR/HDR→SDR 仅替换 Plate 后下载/软件格式为 CUDA 派生，保留 NV12 与 CPU NV12→P010 原链以及 HDR→SDR 前端和合并时钟。保留 Plate bilinear/强度、NVENC 参数及音频；只有实际启用才移除输出 -pix_fmt p010le。GUI 复用 Plate 提示，同一 Route 判断；实际执行日志显示真实路线及缩放。AUTO 实际 grid 不符则保持原参数。
- 已准备 Windows 反射契约（22组图，另有资格、AUTO 回退、保护路线及时间轴）和 Windows 专用测试分支 workflow，计划同时运行 G04/G06/S4/R01/R02/R03/R04a/R04b/R04c/R07/R08/时间轴/UI 既有回归。Windows CI 通过后由同一 commit 输出替换 EXE 与完整 source ZIP；`tests/g02c/ACCEPTANCE.md` 为用户验收清单。当前仅本地源码，未创建分支、未触发 CI、未编译或 GPU 实测、未发布，G02/G03 总项不关闭。G03b 保留为独立研究。

### 11.2 G02/G03c R7K2 候选修正（2026-11-29）

- Q8M6 Windows CI 通过；实机 Fast/Medium 常规编码成功，但 Medium AUTO 与手动 grid 4 均未实际启用直通，不能结项。源码确认原普通路线的 FPS SOURCE/KEEP 条件错误用于 FRUC；FRUC 分支已先于 AUTO FPS 分支处理。R7K2 仅对 FRUC 接纳合法 AUTO，保留 G04/G06 原限制与所有图形变换及其它保护条件；增加回退原因日志及 GUI AUTO 契约。实际用户状态仍需日志确认，不声称已确定唯一回退原因。待 Windows CI 与 GPU 实测。

### 11.3 G02/G03c J4N8 候选修正（2026-11-29）

- R7K2 实机 HDR 30→60、1080p Plate、Medium AUTO 解析 grid 4，编码成功（11.546 秒）但资格日志明确为 field_order 为空。现有 MediaProbeCore 的帧级探测仅返回隔行结果，未记录逐行帧证据，不能断言原始容器一定有场序而裁剪丢失。J4N8 复用已有探测，至少 3 帧有效且全部逐行时才记录独立证据；仅 G02c 消费该证据，不更改 FieldOrder、隔行判定、G04/G06 资格或任何滤镜链。缺失证据、混合场序及明确隔行仍不放行。增加契约覆盖。待 Windows CI 和实机验收。

### 11.4 G02/G03c M6V3 生产准入修订（2026-11-29）

- 用户明确要求不将实验控制变量变为生产限制，新增 AGENTS.md 强制规范。本节取代 11.1–11.3 的实验性准入限制；保留原 A/B 证据与历史。撤销 J4N8 的帧级证据专项修改，沿用既有媒体探测/反交错。源 bit depth、PC/TV、缺失/非典型 color_*、未知场序、SAR、合法 perf/grid/目标帧率均不作为 G02c 拦截条件；输出仍沿用原 P010/NV12 图、色彩、音频、时钟和 NVENC 参数。NVIDIA 适配器与原 HEVC/FRUC 能力检测保留，不再按 4080 型号拦截 G02c。现有硬解、其它效果/几何变换、明确隔行及 P010 4:2:0 尺寸限制保留，实际图不匹配时记录并保留原硬编图。执行失败不静默重试/转软编。G04/G06/S4 既有生产资格和图不改。
- 增加实际媒体诊断日志、缺失标签/8bit/PC/TV/场序/参数/图不匹配契约；真实 GPU 验收仍待执行。未开放非等价 NV12→P010 GPU 转换，也未开启 HDR→SDR 前端直通。

### 11.5 G02/G03c M6V3 验收结项（2026-11-29）

- 验收提交 `f12151a2fe046ddda3aaed228e9d1201adffe6b1`，Windows CI #46208931981 成功。日志 20261129-010306：PQ 4K 30→60、1080p Plate、Medium AUTO grid 4 双段直通，11.546→7.228 秒，HDR 输出校验通过。
- 20261129-050756：PQ/HLG 保留 Medium/Fast、SDR 10bit、PQ/HLG→SDR Vulkan Hable，同尺寸/缩放 Plate 实际直通及成功退出；20261129-051239：4K VP9 8bit 缺 primaries/transfer/field_order，23.976→47.952、TV 与 1080p H264 8bit Untagged PC，30→60，同尺寸/异尺寸 Plate 共四项成功，保留源范围与缺失标签。PC yuvj420p 的 swscale deprecated pixel format 警告保留。20261129-051643：1080p 50 VFR MPEG-TS→100fps，1080p/2160p Plate 两项均成功，保留裁剪后 94.2ms 视频偏移和 AAC copy。用户确认画面、色彩及音画同步正常，授权发布 v5.1.10。
- G02/G03c 生产接入子项关闭；未改变 G04/G06/S4、HDR→SDR 前端或非等价 NV12→P010 GPU 转换；G03b 独立研究保留。AGENTS.md 新生产准入规范随版本合入。正式发布以验收提交为父提交，仅版本、文档和发布 CI 清理变更。

## 12. G03b NV12 → P010 独立研究（2026-11-29）

- N5K7 回包：Stable 的 scale_vulkan 同尺寸异格式转换失败（swscale -129）；libplacebo 默认/无抖动/最近邻均未通过合成筛选，合法高频色度棋盘 U/V PSNR 8.52/8.52/7.42 dB，范围外码值被截断。CPU 位深扩展 code ×4 精确；无真实视频矩阵。Q7F2/R8C3/N5K7 启动器问题已经定位，缺失场序与色度位置不得阻断实验。
- 用户决定需要改 FFmpeg 则暂时搁置。G03b Deferred，等待上游逐平面 Vulkan 转换支持；现有生产 CPU 转换保留，不修改 FFmpeg。完整原始独立记录保存在 G03b/G05c 本地总卡与回包中。

## 13. G05 Digital Grain GPU 化（2026-11-29）

- G05a P4D6：复用高级预览的 GPU alpha 合成及 FGSIM 的 custom_shader_path 机制（不改 FGSIM）；动态 PRNG、deflate 15、dilation 10、contrast 3、4/3 生成尺寸与 cubic 缩小，按原强度公式合成。4K AV1 SDR TV BT.709、强度55、96帧 CPU 5.9185s/GPU 2.5102s，2.36×；GPU 均值偏暗。
- G05b H6R2：补齐 alphamerge TV→PC alpha 映射。CPU 6.1603s/GPU 2.4855s，2.48×；残差均值 -7.4904/-7.7349、标准差 5.0787/5.0269、横向 RMS 5.6797/5.5974、时序 RMS 6.6431/6.5190；用户视觉无可察觉差异。原测试片段 PTS 6.169s 导致播放延迟，属于独立脚本问题。
- G05c K3V8：复用同一校准 Shader，libplacebo 输出 P010，Vulkan disable_multiplane=1,disable_host_image_copy=1 → hwupload=derive_device=cuda → HEVC NVENC。REF/DIRECT 2.484/2.256s、38.65/42.55FPS，+10.1%；Y/U/V PSNR 58.65/58.45/58.99dB，最大2个10bit码值。96帧，首PTS0、末4s，颜色/位深一致、解码成功，日志确认 Vulkan→CUDA，用户确认不再卡顿。独立粗测通过；不改 FFmpeg。音频 AAC 仅用于独立测试剪辑修复，不改变正式编码音频策略。
- G05d J6R4：用户授权 test/g05d-digital-grain-gpu 与 Windows CI；以 v5.1.10 / 0f7f43dc8e2bbb8bf0bcbe7f91d23dce03b0590f 为基线。NativeHevcCore 的普通 SDR HEVC Digital Grain 候选复用已验证 hook、Vulkan flags 与 P010 CUDA 尾链。强度和处理尺寸动态生成，允许 PC/TV、缺失标签、不同 FPS/源编码/源位深/SAR、NVIDIA 型号；不为快速路径添加媒体探测。普通编码统一时间轴、音频、NVENC 参数不变。保留既有 HDR/插帧/硬解/LUT/后处理组合图，GUI 在 Digital Grain 强度下显示预计路线，CLI 与 GUI 共用核心。独立素材的色彩与范围观察仍需真实生产 PC/TV/非典型标签验证，不能仅凭图契约放行。候选未发布，Windows 构建与 GPU 实机验收待完成。先单文件短片，看提示再启动；通过后才扩展回归。G07、G08 与综合审计随后，FGSIM 延后。


### 13.1 G05d J6R4 生产验收结项（2026-11-29）

- 验收 commit `7589f124f17641af7b402dfe2a8ae9bf5d7d8aaf`；用户回传同 commit 的 Windows CI EXE + 完整源码，BUILD_PROOF 与 EXE SHA256 `bc93fb759787289557fa572e22748ee334da1246e0089f57009e9ce57cb90605` 一致，关键生产源码及 AGENTS/TODO LF Git blob 与仓库一致。保留已验收 Shader；发布只变更版本、文档、CI 清理。
- 20261129-070232：4K 24p Digital Grain 55/75/90，30/30/28.65 秒任务分别 9.136/8.602/8.351 秒；4K 23.98p 强度90，30 秒任务 9.539 秒。全部 G05d GPU/P010/Vulkan→CUDA，Main10、BT.709 TV、音频复制及实际时间轴补偿正确。用户评价颗粒更柔和自然，实用度显著提升。
- 20261129-071003：1080p Untagged PC AV1 30、1080p 10bit TV AV1 29.97、1080p PC H.264 30、2160p Untagged TV VP9 23.98，强度90，四项均实际命中 GPU 图，队列 11.867s，failed=0。保留 PC/TV 与缺失标签，AAC/Opus copy、无音频正常。10bit 源仍按原 SDR Digital Grain format=yuv420p 中间处理，最终 P010 Main10，不宣称全程 10bit。另测 1080p 10bit SDR + LUT：实际原 CPU tetrahedral + CPU Digital Grain 图，成功退出。用户确认色彩正确、音画同步；首个越界预览起点在重设为0后正常，与 G05d 无关。
- G05 Digital Grain 子项关闭；保持现有 HDR、硬解、插帧、LUT、边框等未接入组合处理图。FGSIM 延后，G03b 搁置。下一阶段 G07 跨进程 GPU 直通：先独立可行性研究，再 G08 NVENC 吞吐和背压；不因研究强行改变正式路线。


## 14. G07 跨进程 GPU 直通可行性研究（2026-11-29）

### 14.1 基线与实际进程边界

- 基线 v5.1.11 / `d70dbeace933baa295cf251b2b0480fca7a9df1f`。用户上传正式整合包，内部 SOURCE_BUILD_INFO 与 Release commit 一致；Stable EXE SHA256 实测 `0360b8cfa934dba1670c4d9b63ddabb5eb3fc3bb6c7edcecf696f64b982df233`。master AGENTS.md 与 TODO 的 LF Git blob 分别 `d7d86617de3e0cdf741d65242cf8527f74b10175`、`57d472323f585817e772b03c7d8d38c607fa02ba`，与包内文档一致，完整读取。正式 Release 页面确认已发布；分支查询仅 master，test/ 与 release/ 查询均为空。Release 页面显示 Assets 4，但附件清单未加载，未独立验证远程附件逐项名称，不擅自删除。
- `dotnet/FilmGrain_InterpolationFrameRateCore.cs:756–787,1012–1037`：SharedSvpCore 将 vspipe Y4M 输出交给 FFmpeg；NVEncC FRUC/VFG 改用 `--avsw --avsync vfr -c raw --output-format nut -o -`，软件 YUV420 8/10-bit（HDR VFG 保留 10-bit），消费者用 NUT，保留原时间轴适配与色彩信号。NVEncC 插帧 GPU 输出跨进程前经过主机缓冲；若消费者使用 GPU 编码/滤镜，再上传。OpenSVPFlow CPU10 与 GPU16 的内部 GPU 拷贝不作同一断言。
- `FilmGrain_NativeHevcCore.cs:781–796,1357–1385`：HEVC/H.264 管道输入仍走现有音频与时间轴；`FilmGrain_NativeAv1Core.cs:187–214,259–317,460–511`：AV1 按实际路线选择直通或预处理文件，符合条件的 HDR→SDR + VFG/SVP 为三进程链。`FilmGrain_SharedHdrPreprocessCore.cs:331–357`：前级 FFmpeg 输出 YUV420P10LE NUT 或 Y4M。VFG 输出位深按现有参数；不假设每条边界同帧率/位深。`FilmGrain_InterpolationFrameRateCore.cs:812–835`：非直通组合可写 FFV1，不能不经验证移除。
- `FilmGrain_TrueHdrCore.cs:238–288,382–398`：AI 2× + TrueHDR 是 NVEncC→NVEncC NUT，明确保持 SDR 插帧在 TrueHDR 前，保留音频及 10→8bit AI 既有行为。无 AI 时不跨该边界。
- `FilmGrain_BridgeExecutionCore.cs:595–706`：.NET 分别转发两段 BaseStream.CopyTo，关闭消费者 stdin 传递 EOF，处理日志、退出码、取消和线程回收。不是共享显存。普通 FRUC Vulkan、G02/G03c/G04/G05/G06/S4 现有同进程 GPU 路线不改。`FilmGrain_NativeAv1Core.cs:1388–1405` 的 HDR OBU writer→FFmpeg 传的是已压缩 IVF 码流，不是 GPU 帧，排除。当前审计未发现独立 FFmpeg→FFmpeg 的直接未压缩生产 pipe；有通过其它生产者的链和文件阶段。

### 14.2 上游证据及接口边界

- [NVEncCore.cpp](https://github.com/rigaya/NVEnc/blob/master/NVEncCore/NVEncCore.cpp)（本轮读取 Git blob `9ba95001c9b40212a74377ebd32e296ea1a40b67`）1648–1664：AllocateBufferRawOutput 分配 RGY_MEM_TYPE_CPU / allocHost；6293–6304 选择硬编任务或 PipelineTaskOutputRaw；[rgy_output_avcodec.cpp](https://github.com/rigaya/NVEnc/blob/master/NVEncCore/rgy_output_avcodec.cpp) blob `9a51bd4680445bd35b8884a9cc89dc90d59a8e96` 964–1026、3538–3573：raw 输出为软件像素格式，转换后 avcodec_send_frame；[NVEncCmd.cpp](https://github.com/rigaya/NVEnc/blob/master/NVEncCore/NVEncCmd.cpp) blob `d3722220e0e77001bf26d9528f1744518b6ef370` 检查未发现 CUDA IPC / external memory 命令入口。不将 master 审计冒充用户已安装的二进制实测。
- [FFmpeg rawenc.c](https://github.com/FFmpeg/FFmpeg/blob/master/libavcodec/rawenc.c) blob `97726db5993e7e640092a385f61c3a91da3b3ad6` 49–60：raw packet 使用 av_image_copy_to_buffer。[rampageX/FFmpeg hwcontext_vulkan.c](https://github.com/rampageX/FFmpeg/blob/master/libavutil/hwcontext_vulkan.c) blob `023b11224ea06c94d9d422840f047bb7c1d31867` 4088、4116、4160、4175：Win32 memory/semaphore handle 与 CUDA import 已实现，属于同一 FFmpeg 进程内硬件帧映射，不是 CLI IPC 协议。fork 的 release/9.1 ref 查询 404；未核实 Stable 具体底层源码快照，不把 master 等同于已安装 Stable。
- [Vulkan External Memory/Synchronization](https://docs.vulkan.org/guide/latest/extensions/external.html)、[Win32 External Semaphore](https://docs.vulkan.org/refpages/latest/refpages/source/VK_KHR_external_semaphore_win32.html)：跨进程可导出/导入 Win32 资源句柄及同步对象，需验证实际格式、设备和 handle type。[CUDA Driver IPC](https://docs.nvidia.com/cuda/cuda-driver-api/group__CUDA__MEM.html) 明确 Windows 传统 IPC 有性能代价；[CUDA VMM](https://docs.nvidia.com/cuda/cuda-driver-api/group__CUDA__VA.html) 支持可共享分配句柄。[D3D11 CreateSharedHandle](https://learn.microsoft.com/en-us/windows/desktop/api/DXGI1_2/nf-dxgi1_2-idxgiresource1-createsharedhandle)、[OpenSharedResource1](https://learn.microsoft.com/en-us/windows/win32/api/d3d11_1/nf-d3d11_1-id3d11device1-opensharedresource1) 可共享资源，需 keyed mutex/fence 等同步。普通 NUT/Y4M/raw、RAM 共享内存或调整管道缓冲不能自动获得 GPU 资源。
- [GStreamer 1.24](https://gstreamer.freedesktop.org/releases/1.24/) 已有 d3d11ipcsink/src，证明 Windows 跨进程 GPU 帧共享并非理论空想，但现有 FFmpeg/NVEncC CLI 无配套端点；不引入新框架或替换现有算法。
- NVEncCore.cpp 3010–3138，特别 3131、3136：上游 master 固定 NGX_TRUEHDR 在 NVVFX_FRAME_GENERATION 前；NVEncC 文档/issue #758 确认命令行顺序不决定滤镜顺序。FGS 需要 SDR VFG→TrueHDR；简单合并命令会改变处理顺序、位深及色彩语义，不作为等价优化。简单插帧直接 NVEncC 编码在工具层可行，但会替换 FGS 编码/颗粒/时间轴及封装路线，不在 G07 擅自实施。

### 14.3 成本、保护和重启条件

- 3840×2160 4:2:0 8-bit 每帧 12,441,600 B，60fps 单边界有效载荷 746,496,000 B/s；10-bit 使用16-bit存储每帧 24,883,200 B，60fps 为 1,492,992,000 B/s。两条 10-bit 60fps 边界理论总有效载荷 2,985,984,000 B/s；不代表 FGS 当前三进程链的实际位深/帧率组合、PCIe 实际计数或性能瓶颈。没有实机吞吐数据，不宣称 GPU IPC 加速比。
- 若以后立项 IPC：两端需要兼容的可共享 GPU surface pool、GPU UUID/LUID、格式/plane/pitch/offset、内存句柄与同步句柄导出及导入（Win32 NT handle 正确复制和关闭），有界 ring slot 及 ready/release 同步，保持帧序、PTS/duration/timebase、颜色/范围/HDR、音频原有时钟。禁止生产者在消费者/NVENC 尚持有帧时复用。4K 8槽 NV12/P010 有效载荷约 99.53/199.07 MB，不含 pitch 对齐、额外缓存或驱动开销；不能用指针地址直接跨进程。EOF 必须 drain 全部槽及编码 flush，异常退出、取消、超时、设备丢失时解除等待并释放资源，回归 #813 短片尾帧。
- 当前不具备无需修改端点或替换已验收处理路线的可实施 GPU IPC 方案。G07 静态可行性研究完成，生产接入 Deferred；未写 IPC 原型、未执行 GPU/Windows 实测、不改 FGS/FFmpeg/NVEncC、不创建分支/PR、不触发 CI。无需用户实机验证理论不可接入的路线。重启条件：出现可兼容的两端 GPU IPC 接口，或 G08/实际测量确认主机传输严重限制吞吐且用户明确批准底层改造；先单文件短片验证帧及时间轴、取消和尾帧，再扩大矩阵。
- 后续 G08 优先读取现有 G01/G02/G03/G04/G05/G06 与 vidpipe 证据，区分 GPU 滤镜、主机传输、NVENC 编码及回压。只在仍有未知的关键瓶颈时安排单文件 A/B；编码参数、源、位深、色彩、时间轴及输出验证不变。标准 FFmpeg/NVEncC CLI 可见计时不等于 NVENC API submit/wait/flush 精确拆分；若需要上游修改，先讨论。
- 本总卡为本地更新交付，尚未推送 master；不改变发行版本。


## 15. G08a K7M4 · NVENC Surface / Delay（2026-11-29）

- 用户同意 G07 Deferred，继续 G08。完整读取 v5.1.11 整合包内部 AGENTS、原总卡及 G07 本地更新，SOURCE_BUILD_INFO 基线 d70dbeace933baa295cf251b2b0480fca7a9df1f，AGENTS/TODO LF blob 与此前 master 查询一致。G07 文档尚未推送；保留历史已验收生产源码不改。
- 既有证据：G04a P01 92.9026 FPS（纯 NVENC 对照）、G04a K6P3 Plate 直通82.7985、G04b Normalized LUT+Plate 80.2645、G06a HLG 无 Plate 84.5738。不同输入/处理图仅用于筛选研究方向；未证明 NVENC 或管道是唯一瓶颈。
- 生产 NativeHevcCore.cs:1129–1159，BridgeEnvironmentCore.cs:585–636，NativeAv1Core.cs:320–340：FGS 已有 preset、multipass、lookahead、AQ、B frame、SFE 等质量配置及能力判断；搜索现有 .NET 代码未发现显式 surfaces/delay。保留这些质量设置和既有 Vulkan/CUDA 图。
- 核实实际历史 Stable 构建版本 9.1.git-FGS-47b92841e33b-20261122 对应 [nvenc.c](https://github.com/rampageX/FFmpeg/blob/47b92841e33b/libavcodec/nvenc.c) blob 6e7331405f379f754d4897755a7e3f697744a873，975–1015、1091–1110、1747、2617–2655、2717–2728，以及 nvenc_hevc.c blob 94ba34c48b43289184974979219412876cf9b53e 85/95 和 nvenc.h 41。B4 时 frameIntervalP=5，LA16/27/32 的自动 surfaces 26/37/42，默认 async_depth=surfaces-1，LA 上限 min(surfaces,delay)-frameIntervalP-4。输出门槛按 ready+pending 与 delay 比较，flush 绕过正常门槛。最大64个注册帧；该构建源码 enableEncodeAsync=0，nvEncLockBitstream doNotWait=0；CLI delay 并不启用 SDK 异步模式。NVIDIA SDK 13.1 编码指南建议合理缓冲，但不把增加缓冲视为已证实加速。
- A_AUTO 自动26/25（按上游公式、须实机核对），B_POOL40_DELAY31（显式40/31，理论保持 LA16，增加资源重叠窗口）。预计最多额外14个 P010 帧有效载荷约332 MiB，非实际额外显存保证。只测固定 4K30、12s、360帧、SDR BT.709 Limited、HEVC Main10 P5 HQ VBR25M/max50M/buf100M、QRES、LA16、AQ8、B4 middle、Temporal AQ off、SFE disabled、1080p Kodak Plate 35% bilinear 至4K，双 Vulkan 标志→CUDA。自动生成单一源（AAC 音轨），可手动指定；不重复历史矩阵、不替换正式编码参数。
- G08a K7M4 首轮一个素材一对 A/B。确认 LA16、GPU interop、独立解码360帧、色彩/位深、音轨、stream/packet hash、PTS/DTS/duration 及 decoded framemd5 签名；差异停测待审，首轮增益<3% 停止；否则交替重复至3对，中位增益≥5% 且每对正收益才入围。采样 progress 时间戳及可选 nvidia-smi 利用率/显存；不把外部计时当作 API submit/wait/flush 拆分。
- 交付 FGS_G08a_K7M4_Test.zip；BAT 无 BOM、Python 标准库、固定依赖自动定位、子进程参数数组、报告路径特殊字符测试。已通过 Python 语法、Linux 模拟子进程/progress/签名比较及 ZIP 完整性检查。无 Windows/RTX 4080 实测，首测输出差异、实际性能和显存待回传。G08 未结项，未修改 FGS/FFmpeg/NVEncC 源码、未创建分支/PR、未触发 CI。本总卡为本地更新，未推送。

### 15.1 G08a T9C2 测试夹具修正

- Results_G08a_20261129_155545_920ae5：A_AUTO 退出0，360帧/360视频包，12秒、HEVC Main10、4K30、TV/BT.709 matrix、563音频包；日志确认 Vulkan→CUDA、LA16，FFmpeg progress 85.08 FPS，elapsed 4.23s。合成源与输出均缺 primaries/transfer，旧夹具在严格色彩验收中断，B 未执行，不能计算候选收益。
- T9C2 只修独立夹具：合成源 H.264 与 A/B HEVC 输出分别使用 metadata BSF 指定 BT.709 Limited VUI；如上一轮源仍在同目录且 SHA256 一致，先无重编码重封装修复合成源；否则重新生成。保留图、编码参数、严格标签/解码检查及筛选阈值；A/B 使用同样 BSF 并重新计时。保存具体不匹配字段及验收前计时。BAT 无 BOM、随机后缀。Python 编译及 ZIP 完整性检查通过；本地软件编码验证两个 metadata BSF 均能正确写出标签，未运行 Windows GPU。不是生产标签修复，不改变生产媒体准入；G08 未结项，不推送仓库。


### 15.2 G08a T9C2 实机验收与关闭（2026-11-29）

- 证据包 `Results_G08a_20261129_160136_3c6598.zip`；RTX 4080、617.14、Stable `9.1.git-FGS-47b92841e33b-20261122`，FFmpeg SHA256 `2dcfa6d24b5076ab9f92b22655d241d76d549fdbe0e3ae7805cf5af9b5d29331`。源与 Plate 在 A/B 完全相同；双 Vulkan flags、1080p Plate→4K bilinear、35% overlay、P010→CUDA、HEVC Main10 P5 HQ VBR25M、LA16、B4、QRES、SFE disabled。T9C2 夹具色彩标签修正成功，不是生产代码变更。
- A_AUTO：360帧 / 4.8240189s = 74.62657 FPS；B_POOL40_DELAY31：360帧 / 4.8688231s = 73.93984 FPS；端到端收益 -0.92023%。FFmpeg 自身末尾 elapsed 4.25/4.23s，均约85 FPS；与外部全任务时间口径不同。采样峰值全卡显存3548/3746 MiB（+198 MiB），活跃阶段 NVENC 采样均52%，不能据此推断双引擎分配或唯一瓶颈。首次 progress 1.182413/1.220329s；非实际首包延迟。
- 两组输出均40,955,180 B，360视频包、563 AAC 音频包。独立比较两份 ffprobe JSON 的 streams 和 packets 数组完全相同（含包 SHA256、PTS/DTS/duration）；独立解码 framemd5 全文完全一致（360帧）；4K30 Main10 BT.709 Limited，LA16，日志确认 Vulkan→CUDA，未发现解码错误。未对完整容器文件作 SHA256 比对，不宣称容器逐字节一致。
- `summary.json` 状态 `first_pair_no_clear_gain`，按预设3%筛选阈值停止。单对短片仅足以淘汰本候选，不是统计显著减速证据，也不排除其它编码配置/素材存在差异。没有依据继续扩大同候选矩阵。自动 surfaces/delay 保留，不改已验收生产质量参数、GUI/CLI 或底层工具。
- G08a 候选关闭；G08 不安排额外无证据参数扫掠，生产接入关闭；NVENC submit/wait/flush API 级精确计时尚未完成，现有外部日志无法分离，作为 Deferred 记录。重启条件：实际生产链出现可复现的编码背压瓶颈、有新的低风险等价优化机制，或获用户授权进行底层测量/改造。G09 先汇总既有验收证据、补齐 G00/G01 未覆盖的必要审计，再只对缺失关键证据安排实机，不重跑已通过组合。
- 本总卡仅本地更新，未推送 GitHub；未修改 FGS/FFmpeg/NVEncC、未创建分支或 PR、未触发 CI。建议进入 G09。


## 16. G09a · 综合审计与缺口补证（2026-11-29）

### 16.1 基线、源码与静态检查

- 重新解开用户提供的 `FilmGrain_Studio_v5.1.11_Release_and_Source.zip`，SOURCE_BUILD_INFO 指向 `d70dbeace933baa295cf251b2b0480fca7a9df1f`。Stable 主 EXE 实测 SHA256 `0360b8cfa934dba1670c4d9b63ddabb5eb3fc3bb6c7edcecf696f64b982df233`，与源码包记录一致。
- 完整读取包内 AGENTS.md 与本地 G08 结项总卡。AGENTS、仓库原 TODO 及下列五个关键 C# 文件的 LF Git blob 与本轮 master 读取一致：NativeHevcCore `b150175363e2735035b0e96036bfc2709da58f8f`、Studio_NET_Preview `df7bdbfe2384ef1634151f59257b4714e0be4953`、LutCatalogCore `bd6ef95bc35689cb86176dae3c9a5eab09211d51`、SharedHdrPreprocessCore `d9902b0919b302d17dfc59330de3f6713f932bf3`、InterpolationFrameRateCore `6e0c6559874ab48617dedc33960056f080e772da`。AGENTS/TODO 分别 `d7d86617de3e0cdf741d65242cf8527f74b10175` / `57d472323f585817e772b03c7d8d38c607fa02ba`。分支查询仅见 master；本地 G07/G08 记录尚未写回远程。正式 Release 使用 windows-2022 runner；远程附件逐项清单本轮未核实。
- 在正式源码执行 `python tests/r05/verify_source_contract.py` 通过：GUI 入口及计划空间检查、7/7 合成 FFV1 阶段分类。此为静态契约，不是 Windows CLR 或 GPU 执行。扫描所有 BAT/CMD/VBS/PS1 的 BOM 及 PS1 四种弯引号，发现仅归档 `tests/archive/Test_FilmBorderClassicVisual.ps1` 缺 UTF-8 BOM；未见生产/现行测试脚本 BOM 异常或 PS1 弯引号。归档问题记录，不擅改历史文件。

### 16.2 关键路线与验收证据复用

| 路线 | 已有证据（总卡） | 本轮处理 |
| --- | --- | --- |
| G04 CPU LUT + Plate / GPU Normalized + Plate / 独立 GPU LUT | §8.3、§9.4–9.9；真实 1080p/4K 视觉、32/108 帧级传输证据按各独立实验原记录；生产 M4P6 | 不重复画质或吞吐矩阵 |
| G06 HDR→SDR 无 Plate / 同尺寸 / 缩放 Plate | §10.6–10.8；4K PQ59.94、宽银幕 HLG、非默认曲线、取消及同步；独立 §10.0–10.5 | 不重复 |
| G02/G03c FRUC Vulkan + Plate | §11.5；PQ/HLG 保留、SDR/HDR→SDR、8/10bit、缺失标签、PC/TV、50 VFR TS→100fps 保留偏移 | 不重复 |
| G05 Digital Grain | §13.1；4K 23.98/24p、1080p PC/TV、缺失标签、LUT+Digital Grain 旧图、四项队列、画面及同步 | 补正式 v5.1.11 四档预览、实际运行取消和 hook 清理 |
| S4 边框 / 外扩、旧 CPU 路线、AV1 / NVEncC FRUC | §10.7–10.8、S4 审计文档、G05d LUT 保护回归 | 保留原保护，按现有证据不重跑 |
| G07/G08 | §14、§15.2 | 无适合接入的方案，保持默认，Deferred 条件不变 |

本轮 G04–G06/G02 历史证据使用已有总卡的追溯记录，不声称重新读取所有原始历史 ZIP；原始历史回包未在当前容器挂载。G01 原定统一全量矩阵（全部处理项、同参三轮、4K30/60 和 1080p 对照）未完整执行。已经取得专项 A/B 与生产验收，不将不同素材、编码图、计时口径的结果拼成一个总加速比。G00 全路线矩阵同样不冒称完成。若后续需要完整可复现全量性能报告，另行明确范围；不为形式上的矩阵关闭重复用户已通过测试。

### 16.3 现有边界与发现（不改源码）

- `FilmGrain_BridgeRequestPreparationCore.cs:281–283`：AV1、HEVC/H.264、CPU 编码由统一准备器分派。README 356–362 普通 EXE 命令行只导入文件、不自动编码；TrueHDR 另有专用 CLI（README 107），不把归档 Legacy BAT 当作现行普通编码 CLI。G09 无须伪造普通编码 CLI 实机验收。
- `FilmGrain_LutCatalogCore.cs:121–153` 与 `FilmGrain_SharedHdrPreprocessCore.cs:174–187`：G04/G06 保留早期验证范围，包括 RTX 4080 精确型号、输入范围/颜色、SAR 等。G04 GPU Normalized 的 Signal 常量及 NativeHevcCore 769–770 明确写 BT.709 Limited；直接删除限制会改变部分输入的色彩语义。G02c 使用 FrucBaseEligible；G05d 不限制源位深、PC/TV、缺标签或固定 GPU 型号（保留真实格式及能力保护）。按 AGENTS 的生产准入原则记录 G04/G06 未统一之处；不在结项审计无证据扩大，不把保护路线称为执行错误。若另立扩大适用范围任务，先拆分纯传输与色彩算法、证明等价并独立测试。
- `NativeHevcCore.cs:464–488,650–667,756–791,822–865,1796–1839`：G05d 限普通 SDR HEVC Digital Grain；实际正式输出 hook 经 P010→CUDA，采样图保留下载；两项 Vulkan 标志未全局推广。暂存 hook 由计划接管，准备失败 finally 删除。`BridgeExecutionCore.cs:465–519,931–948`：取消/失败删除输出（诊断留存例外不适用于取消），finally 清理计划临时文件；普通清理函数捕获删除异常，故需实际补证。`Test_G05d_DigitalGrain.ps1` 包含实际计划构建、特殊字符路径、hook 所有权和显式清理契约；未在本 Linux 环境执行 Windows 反射测试。
- `NativeGrainPreviewForm.cs:286–336`：四档颗粒预览复用正式准备器，逐档真实强度，执行工作目录与 hook 匹配，finally 清理。`Av1GrainTableSelectionCore.cs:1652–1660`：PreviewArguments 改为双轨 FFV1；不使用最终 CUDA 帧直接交给软件编码。README 143、161 明确四档预览与独立高级实时预览的区别。G05d 发布记录未单独覆盖正式版四档预览或运行中取消；优先补齐此项，而非再次做所有路线的编码。

### 16.4 唯一新增实机用例（G09a）

- 使用原 v5.1.11，无替换 EXE、无新依赖。4080 / Stable；选一个有音轨、非全黑、长度足以取消的 4K SDR 视频（尽量 1 分钟或更长）；原帧率、HEVC NVENC、Digital Grain 55，其它处理关闭（LUT/CC/插帧/硬解/边框/字幕/缩放裁剪）。在颗粒强度下方先确认 `Digital Grain · GPU → CUDA 直通`。若无此提示，不启动任务，先回传截图。
- 同一素材打开**四档颗粒预览**（不是高级实时预览），确认四档正常显示、选择的强度可正确应用，关闭窗口无错误。若失败即停止，回传错误详情。
- 回到主界面保持 Digital Grain 55，取消截取限制或设足够长，开始编码；进度实际运行后取消。确认任务结束、无该任务残留 FFmpeg、无新增 `__FGS_G05D_*.hook`（源视频所在目录）、无该次未完成输出。已有文件不删除。回传该次完整任务日志和四档/清理观察即可，不要求重新跑正常完成、HDR、FRUC、LUT、S4 或 T600。
- 成功后登记证据，再判断 G09 是否可以按专项验收范围收尾；若失败，仅针对实际错误定位。G00/G01 未完成的广义交付范围保留记录，不强行宣布全量完成。未修改生产源码，未编译、未触发 Windows CI、未创建分支/PR、未发布。总卡为本地更新。


### 16.5 G09a 正式版补证与专项结项（2026-11-29）

- 证据：`SnowShot_2026-11-29_16-17-05.png`、`粘贴的文本 (1)(20261129-081759).txt`，用户确认“一切正常”。四档像素颗粒预览 0.15/0.40/0.70/1.00 均正常显示，强度梯度可见；交互应用及清理以用户观察为依据，不由截图单独证明。
- v5.1.11 .NET Stable / RTX 4080，2160p SDR 23.98 AV1 215 秒，8-bit BT.709 TV、AAC。路径含 `& ( ) ^ % !`。实际测试保留截取功能，先无损裁剪约 30.03 秒，再走正式 HEVC 编码核心，而非整片编码。日志明确 G05d GPU/P010/Vulkan -> CUDA、strength=55，P5/HQ/LA16/B4、Main10、AAC copy。PID 34440 收到取消，进程退出 1，runner `exit_code=1 cancelled=1`，任务耗时 3.343 秒（日志 106–112 行）。用户确认清理正常；日志无独立文件系统残留清单，不冒称已自动检查全部目录。hook 此次位于预览工作目录。
- 随后同源 8 秒截取约 8.010884 秒重新执行相同 G05d 图，Main10/P010 BT.709 TV，PID 36652 正常退出，`exit_code=0 cancelled=0`，任务耗时 3.306 秒（日志 167–220 行）。取消后重新执行通过，无需新增测试矩阵。此次未独立复测不截取的长任务，不将截取路线当作整片实测。
- G09a 补证通过；结合 §16.1–16.3 既有证据，按已验收专项范围关闭 G09 和本轮 Deep Dig。保持 v5.1.11 生产基线，无新 EXE、版本升级或重复发布。G00/G01 广义全路线/统一三轮基准 Deferred；G03b、FGSIM、G07 生产 GPU IPC、G08 API 级背压计时仍保留各自重启条件。G04/G06 早期严格准入边界是后续独立扩展候选，须先证明色彩/范围/SAR 等价并遵守 AGENTS，不删除现有保护。
- 总卡本地归档，尚未写回 GitHub；未修改生产源码、未创建分支/PR、未触发 CI。本轮不要求用户再做实机测试。
