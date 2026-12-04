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
| AV1 NVENC Plate | 需要 AV1 NVENC 和 Vulkan P010 → CUDA 能力，逐行、有效偶数尺寸、已知时长。HDR Plate 支持合格 PQ/HLG Preserve。GPU 边框有独立信号和纹理要求。HDR→SDR Plate、PC Range Plate 边框及额外 temporal、几何、调色和字幕组合延期。 |
| AV1 HDR Preserve GPU LUT | 独立路线按已验收 PC/TV 范围开放，混合几何及边框按各自生产条件。保留 PQ/HLG 的源信号要求。 |
| AV1 源颗粒替换 | 独立 GPU 高级预览延期，现有入口指向原有预览。动态 Grain Table 可走现有免重编码提取/应用/重封装路径并执行完整检查。容器直读快速路径要求覆盖全片的单一有效事件，扩展动态表快路径留待实际需求及时间轴证据。 |
| 其余延期 | BT.601 冷门混合组合、HDR temporal 排列和 SVT 软件路线继续延期。NVEncC 维持 9.42。HDR 高位深 Digital Grain 及 NVEncC AI 跨进程和 8-bit 边界有新证据再评估。 |

## Deep Dig II

v5.2.0 结束后，优先做 AV1 metadata grain、Digital Grain、FGSIM、Grain Plate 等码率 A/B。记录底图画质、颗粒时空特征、主观自然度、体积和性能。随后按实际收益核对 4K 瓶颈和预览与成品的一致性。

## AV1 Grain Plate 后续集中解限（v5.2.03）

- [ ] 审查并集中扩展 `NativeAv1Core.PlateRejection()` 对额外几何（Cinematic Frame、Resize/Crop）、插帧（OpenSVPFlow / EchoFG 等）、预处理、调色和字幕的限制。先复用已验收的 AV1 P010 Vulkan/CUDA Plate、HEVC 组合及共享 Y4M 生产图，逐项核对处理顺序、有效色彩域、颗粒时钟及画面几何，再按实际能力开放；不得只删除 gate。
- [ ] 将真实准入原因细化并在预览裁剪/正式任务启动前使用共用预检；核对 GUI/CLI、预览编码与正式编码一致性，避免裁剪成功后才抛出笼统错误。
- 2026-12-05 两份实际日志：1080p 24 fps PQ HEVC、HDR Preserve、AV1 NVENC、扫描 Grain Plate。首例启用 Cinematic Frame 且未插帧；第二例关闭 Cinematic Frame、启用 SVP 2x。两次预览无损裁剪 FFmpeg exit=0，后续生产准备均被 `AV1 Grain Plate: additional geometry, temporal, grade or subtitle effects are not enabled on this route` 拒绝。不是 EchoFG 或 GCC 构建故障。v5.2.03 不改变这些准入规则，集中下一阶段处理。
