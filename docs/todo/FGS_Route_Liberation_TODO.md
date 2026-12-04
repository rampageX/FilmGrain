# FGS Route Liberation · v5.2.0 结项

上一正式基线为 [v5.1.26 Stable](https://github.com/rampageX/FilmGrain/releases/tag/v5.1.26)，master 和标签均指向 `24559a94b86cd0a2cd6cb7a824ef2806dec48565`。Windows [发布构建](https://github.com/rampageX/FilmGrain/actions/runs/47283134485) 与 [master 回归](https://github.com/rampageX/FilmGrain/actions/runs/47283134554) 已通过。正式整合包、Stable、Source 和 EXE 的 SHA256 已核对。源码包 SOURCE_BUILD_INFO.txt 中的提交和 EXE 指纹也已核对。

## 已完成

- v5.1.26 AV1 NVENC Grain Plate 六组编码验收覆盖 SDR、PQ、HLG、GPU LUT、Classic Overlay 和 Expand Canvas。F6V2 高级预览主体和人工验收通过。自动验收器读取仍打开的日志时出现 IOException，原始 FAIL 记录保留，实际 Seek 和 Apply 证据有效。
- v5.1.25 及以前的 AV1 Digital Grain、GPU Normalized LUT、HDR Preserve 几何/边框、独立 HDR LUT 高级预览及 PC Range 独立 HDR LUT，沿用各自的代表性验收。HDR 独立 LUT 动态定位精度未做专项验收。混合 LUT 高级预览的逐像素等价性留待专项验证。
- R00–R28、Deep Dig I 和上述版本的证据、结果 ZIP、CI 与哈希均见 [v5.1.26 固定验收档案](https://github.com/rampageX/FilmGrain/blob/24559a94b86cd0a2cd6cb7a824ef2806dec48565/docs/todo/FGS_Route_Liberation_TODO.md)。已有验收覆盖的路线无需重复跑。

## 结项清单

- [x] 更新正式基线，清理待发布、已完成路线预审及重复历史任务，保留固定 Git 引用。
- [x] 核对正式入口。普通命令行文件参数导入 GUI，单任务和队列走 `NativeExecutionPreparationCore`。独立 `--truehdr` 走 TrueHDR 核心。Legacy 交互 CLI 未随 Stable 分发。README 已同步描述正式编码入口。
- [x] 核对 AV1 Plate 与 HDR LUT 的准入关系。Plate 提示和生产共用 `PlateRejection`，正式准备继续校验素材和实际处理图。独立 HDR LUT 高级预览复用正式 LUT 图的准入，混合 Plate/LUT 使用交互渲染器。
- [x] AV1 Plate 的 GUI 提示和正式构图共用 GPU 边框纹理检查。Overlay 纹理缺失或尺寸不符时提前提示，Expand Canvas 沿用自己的几何和纹理路径。
- [x] 结项候选 `1ec4a59a67fdd1fdf635367073efddac48e46287` 已通过 [Windows CI](https://github.com/rampageX/FilmGrain/actions/runs/47284736474)，源码和 EXE 已核验。正式基线见 [v5.2.0 Stable](https://github.com/rampageX/FilmGrain/releases/tag/v5.2.0)。

## 能力边界和延期

| 项目 | 当前边界 |
|---|---|
| AV1 NVENC Plate | 需要 AV1 NVENC、Vulkan P010 → CUDA 能力、有效偶数尺寸及有限时长。合格 PQ/HLG Preserve、HDR→SDR、PC Range Plate 边框及额外 temporal、几何、调色和字幕的代表性组合已验收；仍按真实插帧器、输入信号、纹理与处理图能力准入。高级 GPU 混合预览及未知时长 EOF 见下文。 |
| AV1 HDR Preserve GPU LUT | 独立路线按已验收 PC/TV 范围开放，混合几何及边框按各自生产条件。保留 PQ/HLG 的源信号要求。 |
| AV1 源颗粒替换 | 独立 GPU 高级预览延期，现有入口指向原有预览。动态 Grain Table 可走现有免重编码提取/应用/重封装路径并执行完整检查。容器直读快速路径要求覆盖全片的单一有效事件，扩展动态表快路径留待实际需求及时间轴证据。 |
| 其余延期 | BT.601 冷门混合组合、HDR temporal 排列和 SVT 软件路线继续延期。NVEncC 维持 9.42。HDR 高位深 Digital Grain 及 NVEncC AI 跨进程和 8-bit 边界有新证据再评估。 |

## Deep Dig II

v5.2.0 结束后，优先做 AV1 metadata grain、Digital Grain、FGSIM、Grain Plate 等码率 A/B。记录底图画质、颗粒时空特征、主观自然度、体积和性能。随后按实际收益核对 4K 瓶颈和预览与成品的一致性。

## AV1 Grain Plate · v5.2.04 集中编码解限已验收

- [x] 完成正式编码与预览编码的混合路线扩展；几何、五种插帧引擎、三种反交错、CPU/GPU LUT、Bilateral、调色、Grade、字幕、Classic Overlay、Expand Canvas、PQ/HLG Preserve、PC Range 及 HDR→SDR 的 25 项实机验收全部通过。
- [x] 两例原始预览故障（PQ + Cinematic Frame、PQ + SVP 2x）真实裁剪后编码成功；细化共用预检。修复颗粒强度预览 LUT 工作目录，保留生产编码图。
- [x] 合并 Q4M8/M7K2/N4T7 有效验收，排除测试器路径冲突、LUT 工作目录、帧率标签、A/B 帧数误判。按实际 PTS、音频包哈希、有限视频 EOF 和同 PTS 像素差异判断；FRUC 尾部相对源视频 EOF 只增加约 8.01 ms。无需重复 25 项编码矩阵。
- 证据：Accepted production: `fb710af93d52f985a7758dd9222ed46f6d9638bb` (M7K2), Windows CI 47400701131 PASS, prior Q4M8 `b18f1f999c8a9c5d801a11c0ab801531519a8c7c` CI 47396517609 PASS. M7K2 source SHA256 `bfc36fe7ba70549506564f9bee7fddb409ae31d3fd54dd88d03e3f3dffc7bcdd`; EXE SHA256 `f712e54274608c4ad9c15fa1f10e7c1238bcb06012bd4d7cd42dc51660074fa2`. `Results_AV1_PlateLib_477c5a3ffd65.zip` SHA256 `acb687feae61b566bf5156e6678c2a24ffad69b77b650ab66f6936a7603dd7c7`: 24 PASS, one tester-only A/B frame-count FAIL; `Results_AV1_PlateFinal_355ac1f7bb63.zip` SHA256 `a2164425f6381acaff1ad28d05b3cddb8b2c6b5b2ff749e56f775b98a4aea88a`: same output SHA256 and prior summary verified, three same-PTS A/B frames differ, visual and no AV1 metadata grain PASS. Combined matrix 25/25 accepted. No remaining production encoding failure in matrix.
- 临时矩阵、适配器与 CI 历史：固定 [M7K2 源码](https://github.com/rampageX/FilmGrain/tree/fb710af93d52f985a7758dd9222ed46f6d9638bb)；可复用生产契约保留在 `dotnet/BuildTools/Test_AV1_GrainPlate.ps1` 和 `tests/route_liberation/RouteRuntimeAdapter.cs`。

## 下一阶段 TODO（按优先级）

- [ ] **AV1 Grain Plate 高级 GPU 预览混合路线。** 从现有 F6V2、R15m/R13c、R27 及 HEVC 高级预览的已验收实现入手，比较 `FilmGrain_GpuAdvancedPreview.cs`、原生 `experiments/GpuSingleFrame/preview_win.c`、GUI 准入和正式 AV1 处理图。明确源帧静态/Seek 预览不生成插帧；核对 Crop/Resize、LUT/Grade、PC/TV、PQ/HLG、HDR→SDR、边框、颗粒与字幕能力和显示提示。仅在现有实现基础上开放实际兼容组合，不能宣称未验证的像素等价。集中验收首次打开、Seek、调节/应用、主题及有代表性的画面对照；不用再跑已通过的编码矩阵。
- [ ] **未知时长素材的 EOF 安全准入。** 当前有限时长保护是为循环 Plate 输入，`prev_selected_pts` 去重本身不能证明主视频 EOF 后滤镜终止。优先检查已有 HEVC/AV1 独立时钟及 EOF/PTS 修复（R09/R10/R11）、FFmpeg 实际 blend_vulkan/framesync 支持与可靠视频流时长。用有限但容器无 duration 的真实样本验证无无限循环、无重复尾帧、视频/音频时钟和取消；无法证明安全则保留明确拒绝，不伪造 duration，不静默转软编。代表性验证 4080；L0–L2 先集中完成，不增加无意义检测。

其它既有延期和 Deep Dig II 保持原优先级；本阶段不重复 EchoFG 或已验收 AV1 编码路线。


### AV1 Plate 高级预览候选 J7V4

- 基线 `e25028ad8a23f038853324c36bb57eb851cea2b1`，相对 v5.2.04 标签仅规范化换行。正式整合包 SHA256 与发布记录一致，源码包内文件与标签 Git blobs 按 LF 核对一致。
- 高级预览复用单帧解码、Cinematic Frame/Resize 几何、HDR→SDR tone mapper、实时 Plate shader 和边框渲染器。测试四组：SDR Crop/Resize＋CPU LUT、PQ Full Range＋Overlay＋GPU LUT、HLG→SDR＋Expand＋Grade、未知时长首帧与应用。
- 实时 LUT 和 Grade 使用交互渲染器，精确颜色与合成顺序以输出预览为准。插帧生成帧、烧录字幕、独立色彩纠正、Bilateral 及后置电影黑边仍通过输出预览查看。
- 无时长素材可以打开独立首帧预览，时轴隐藏。全片编码仍要求有限时长。R09/R10/R11 的去重和独立时钟验证均不能代替当前 `blend_vulkan` 对主输入 EOF 和循环次输入终止的实证。
- RTX 4080 实测提交 `acbd39d`，结果 `Results_AV1_Plate_UI_6970b24a440f.zip`。四组画面均通过，已知时长三组跳帧和应用通过。未知时长首帧正常、无跳帧，颗粒和 LUT 均应用为 98%。原测试器预期取消，故给出 UI FAIL。按应用场景复核通过，取消未覆盖。未知时长全片编码 EOF 仍待独立验证。


### AV1 Plate 未知时长编码 EOF

- K8R6 在 RTX 4080 实机中，去掉 Plate 输入时长上限的原图超时。主画面分出 2×2 时钟，通过画外 overlay shortest 限定循环 Plate 后，纯视频和带音轨样片自然退出，逐帧 PTS 完全一致，保留 48 帧及全部 106 个音频包，取消后临时成品清理。
- M4T8 将限定逻辑接入生产普通 SDR Matroska → MKV 源帧率路线，复用 IVF 编码及现有 A/V 对齐封装。HDR、插帧、边框及其它处理组合需另行验证。
- 待实机验证生产编码入口的自然结束、封装、时间线及取消。测试器自动生成样片，既有预览验收有效。
