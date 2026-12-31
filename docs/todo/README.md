# FGS TODO

> 基线：v5.6.0（2026-12-22 更新）。本文件是唯一当前待办入口；按正确性、实际使用收益、风险及重启成本排序。P1 优先处理；P2 有价值、择期；P3 延期研究／按需重启。当前没有已确认的 P0 发布阻断缺陷。排序不代表授权开工。

## P1 · 媒体正确性与兼容性

- [ ] **1. 普通编码 PTS/DTS 与 AV1 IVF 时钟（优先）**：两条独立路线。H.264/HEVC NVENC 已复现片尾 PTS 重复，尚未复现 DTS 封装失败；按真实编码时基研究仅修复重复/倒退 PTS 的单调保护，不能覆盖现有音频偏移、正常 VFR 或缺失 PTS 策略。AV1 IVF 已实测正常 VFR 70→71 帧、坏钟 150→149 帧；独立研究保持实际显示帧数、间隔和 A/V 同步，不套用普通 NVENC 方案。保留 B 帧、BRef、Lookahead、AQ、HDR、FastStart 及独立插帧时钟。先完成非整数帧率、时基舍入与正常/异常短样本的自动证明，才允许改动。[证据](https://github.com/rampageX/FilmGrain/blob/ff7a2fbe3a06621e6cf1ab6d09f7907959649ece/docs/todo/FGS_Media_Compatibility_TODO.md)
- [ ] **2. 封装异常成品保护、资源保留**：v5.5.2 已完成受验证普通 SDR 单 PNG/MJPEG 封面复制和指定 NAL 完成告警，不重复。剩余：其他封面图（HDR、IVF、隔行、插帧、多封面、封面在前）、准确识别章节引用及 RTP hint/未知数据轨、长章节；保留已支持的字幕、字体、章节及数据轨。仅对已证明属于封装异常且可读的成品研究一次无损 remux，验证流/附件哈希、章节、HDR 和时间轴，保留源及成品保护；真实 NAL 损伤不冒称修复、不放宽错误策略。[证据](https://github.com/rampageX/FilmGrain/blob/ff7a2fbe3a06621e6cf1ab6d09f7907959649ece/docs/todo/FGS_Media_Compatibility_TODO.md)
- [ ] **3. NVDEC 缓冲耗尽（阻塞于复现）**：实际 CUDA 路线短样本尚未重现 `No decoder surfaces left`；只有稳定复现并自动验证后才评估 `-threads:v 1 -extra_hw_frames 8` 等最小局部方案。禁止全局注入、改变 CPU/Vulkan/独立插帧路径或让用户重压数小时原片。[证据](https://github.com/rampageX/FilmGrain/blob/ff7a2fbe3a06621e6cf1ab6d09f7907959649ece/docs/todo/FGS_Media_Compatibility_TODO.md)

- [ ] **插帧专项后续证据**：OpenSVPFlow 候选以真实 PTS 选择原生 SmoothFps 1/256 相位，CFR 保留既有图；待 Windows 原生插件及 GPU 实机验收，包括场景保护、实际持续时间与 A/V 时序；流式 HDR→SDR Y4M 的 VFR 帧身份仍待证明，暂不开放。EchoFG/OccFGv3 候选以 timed decoder 实际转换明确非 BT.709 P8 SDR 至 BT.709 TV，保留 P8 和硬件门槛；待 GPU 实机和画质验收，不将仅色标或 CPU 合成素材验证冒充 GPU 证据。共享预览仅对已复现的 ISO BMFF signed preroll 路线修补，其他非零起点/开放 GOP 的全格式压缩尾部与 AV1 mux OBU 等价性按实际故障继续证明，不套用 RIFE 专属尾门槛。NVEncC AI 实际 GPU VFR 输出与 AV1 metadata/多遍组合需实机证据。
 
## P2 · 日常体验与创作收益

- [ ] **4. 离线帮助**：确认设计后，将各插帧引擎、编码高级选项、颗粒/LUT/边框工坊及颗粒表三种保存模式等整理为简明图文帮助。发行包附本地 `doc/`，Classic/Compact 对应功能附近可直接打开；复用技术文档，首页 README 和 Tooltip 不堆细节。
- [ ] **5. 高级预览与成品一致性**：检查有真实需求的混合 LUT/Grade、HDR 独立 LUT 动态定位、AV1 源颗粒替换独立 GPU 预览；需要精确结果仍用正式输出预览。HDR/SDR 显示对照、HDR 白点与 1:1 拖动亮度旧问题只在当前版本复现后研究，不重复已通过的首帧/seek。RIFE v5.3.3 已有 Warm Up、Direct FPS/Speed/ETA，Filtered 使用 FFmpeg 统计；预热与视频处理耗时独立显示（读取既有 worker 阶段时戳，v5.5.7 已交付）；仅在当前版本发现阶段/ETA/封装覆盖性能数据等具体问题时修补，不重做进度系统。[路线证据](https://github.com/rampageX/FilmGrain/blob/ff7a2fbe3a06621e6cf1ab6d09f7907959649ece/docs/todo/FGS_Route_Liberation_TODO.md)
- [ ] **6. 有实际需求的路线解限**：AV1 Grain Plate 普通逐行 SDR Matroska→MKV、源帧率未知时长 EOF 已验收；其余未知时长 HDR、插帧、隔行、边框或其他封装组合需单独证明 EOF、尾帧、PTS/音轨、取消。剩余 BT.601 冷门组合、PC/TV、HDR temporal、SVT/AV1 颗粒与边框等先查最新生产图及旧证据，避免把历史 FGB 全量限制当现状；AV1 不重编码模式仍不加像素边框；用户自定义 PNG 仅有真实样本时补导入/编辑/删除/预览/成品验收。不能靠删除保护解限。[路线](https://github.com/rampageX/FilmGrain/blob/ff7a2fbe3a06621e6cf1ab6d09f7907959649ece/docs/todo/FGS_Route_Liberation_TODO.md) · [旧边框边界](https://github.com/rampageX/FilmGrain/blob/ff7a2fbe3a06621e6cf1ab6d09f7907959649ece/docs/film-border/FILM_BORDER_INTEGRATION.md)
- [ ] **7. 颗粒画质/体积等价 A/B（Deep Dig II）**：用同素材、同码率或等画质口径比较 AV1 metadata grain、Digital Grain、FGSIM、Grain Plate 的底图质量、颗粒自然度、体积和速度；结合肉眼与客观指标，不凭单项分数改变默认值。优先真实素材短片，随后按测得瓶颈决定优化；不强制引入降噪。[原计划](https://github.com/rampageX/FilmGrain/blob/ff7a2fbe3a06621e6cf1ab6d09f7907959649ece/docs/todo/FGS_Route_Liberation_TODO.md)

- [ ] **胶片联动后续视觉研究（P2–P4）**：Spektrafilm `3bb2c2d2801ff68b92019cf1dbcbb133d60832bc` 的 LUT Creator 支持 full-chain 1lut CUBE + bundle 元数据；先核对用户 BornGraded/HaldCLUT 的视觉覆盖，只有实际缺失风格才离线生成，并实测 SDR BT.709 传输/TV-PC 与 GPU Normalized，不引入 Python 常驻。FGG v2.5.0 Simulation 在 `upstream-120/src-tauri/src/mov.rs` 中以中性均匀目标渲染、抽取 16-bit RGB 亮度残差并把 U/V 写成 512，彩色信息在导出前丢失。最小研究方向是在 FGG 新版引擎增加可选中性彩色残差输出（保留灰度格式及旧算法），先测 Y/U/V 均值、协方差、B&W 中性、4:2:0 保留程度，再用现有 FGS Overlay 对比。FGS 原生 GPU 高级预览 `plate_overlay_hook` 已独立混合 Y/U/V；生产 P010 `blend_vulkan` 支持常量分量 opacity，但不支持逐像素曝光权重；自适应亮度只能在证明收益后研究专用 Vulkan shader 与原生预览等价性。禁止只改预览、修改旧默认、用 RGB 白噪声冒充染料云或破坏 ZERO-COPY；暂不修改 FGG/FFmpeg。

## P3 · 延期 / 条件明确后再启动

- [ ] **8. 颗粒工坊精确还原与性能**：创意提取/导入、Full/Loop/Model、临时表和预览已交付，不再重做 GW01–04。SVT RA 动态表参考帧时序偏差、精确还原、空间裁剪/缩放/黑边、时间轴/插帧、HDR 或其他扩展，仅在明确需求和完整信号/时钟证明下研究。当前普通表不承诺逐帧还原；大表或长片有真实瓶颈才做剖析/缓存，动态容器直读快路径按同原则；无需把已替换的 FFMS2 路线重新开发。[工坊证据](https://github.com/rampageX/FilmGrain/blob/ff7a2fbe3a06621e6cf1ab6d09f7907959649ece/docs/todo/FGS_Grain_Workshop_Project.md) · [GW04-B 性能](../../tests/grain_workshop/GW04B_PERFORMANCE.md)
- [ ] **9. EchoFG 帧对缓存**：用户已明确延期（高倍率使用少）。MPCVR-Plus 3.5 的 MIT 合成中间缓存仅在同帧对多个生成帧有价值；独立适配现有 Fixed5/双向/PTS 路线，验证缓存失效、字节等价、时序、场景与实测吞吐。只在实际高倍率收益明显时采用；不导入 GPL FrameMaker、不引入 OccFG、不给 RIFE 自动回退。[证据](https://github.com/rampageX/FilmGrain/blob/ff7a2fbe3a06621e6cf1ab6d09f7907959649ece/docs/todo/FGS_EchoFG_Pair_Cache_TODO.md)
- [ ] **10. 4K GPU 深度优化**：G00/G01 全路线/统一基准未全量完成，但不补形式矩阵。仅在测得瓶颈时研究剩余主机往返、G04/G06 旧硬件/色彩/SAR 准入、HDR 高位深 Digital Grain 与 FGSIM（保持 luma delta）、像素格式/色度转换；GPU Zero-Copy II 已验收的普通直通和 HDR 滤镜融合不重复开发；8-bit→Main10 / H.264 8→10→8 恒等转换尚未在真实设备证明像素等价，继续保留原图。G03b NV12→P010 等仅在上游可证明逐平面等价、确有收益时研究；禁止为此专改 FFmpeg 或降低质量。G07 只评估尚存 NVEncC/SVP 等跨进程 CPU 帧边界，已有 RIFE GPU IPC 不重复；须有端点/同步与吞吐证据。G08 自动缓冲保持不变，仅 NVENC 被证明是瓶颈时研究 API 级背压计时。[证据](https://github.com/rampageX/FilmGrain/blob/ff7a2fbe3a06621e6cf1ab6d09f7907959649ece/docs/todo/FGS_4K_GPU_Deep_Dig_TODO.md)
- [ ] **11. OpenSVPFlow 完整便携化（暂停）**：v5.2.18 曾实现，v5.2.20 已撤回至原虚拟环境机制；不作为当前缺陷或再次集成任务。只有用户重新提出必要性、分发/许可/维护成本可接受时再评估，保持现有运行、更新及重建机制。
- [ ] **12. RIFE 其他 GPU 架构/DirectML 与长片边界**：SM75/SM89、CFR/VFR、HDR、已支持模型的代表性路线已验收；其他架构、DirectML、非一一对应包/显示时钟等新边界，仅按实际用户需求和真实缺陷验证，不做无目标的全模型×全格式矩阵，不强行准入不支持的硬件。[VFR 验收](https://github.com/rampageX/FilmGrain/blob/ff7a2fbe3a06621e6cf1ab6d09f7907959649ece/docs/todo/FGS_EchoFG_RIFE_VFR_TODO.md) · [运行库](../../dotnet/RifeWorker/RIFE_DISTRIBUTION.md)

- [ ] **13. 动态 HDR 元数据与插帧（延期研究）**：参考 [FrankyRenderer v1.2.7](https://github.com/mryx007/FrankyRenderer/commit/8e8534f9ccab857809330bddf302951d58c20fb0)，独立提取 RPU／HDR10+，按真实显示 PTS 关联插帧输出，在场景切换/VFR 样本验证前帧持有策略。优先 HEVC HDR10+／DV P8.1，再评估 AV1；P7 转 P8.1 不保留增强层，P5 不按普通 HDR10 处理。验证调色/缩放后的元数据适用性、SDR 清理、码流/封装及音画同步；复用现有静态 HDR 与时间轴机制，独立实现（不移植 GPL 代码），不改已验收插帧算法。仅按实际需求启动。


## 已结项 / 不重复开发

- MVUtensils（v5.9.0）：独立插帧引擎及六页高级参数，时域降噪、防抖、运动模糊、FlowFPS/FlowInter、诊断模式、CPU/NVENC 代表性路线及 UI/画质通过验收。v5.9.1 已验收实际时间轴 CFR/VFR（目标 CFR 输出）及 SVT 颗粒组合；其他未验证组合仅在实际需求时研究。固定 DLL 与对应源码见发行锁。[说明](../FGS_Video_Processing.zh-CN.md#mvutensils--hdr) · [CI 52784350066](https://github.com/rampageX/FilmGrain/actions/runs/52784350066)。

- 视频增强（v5.6.0，原 #14）：独立 SDR 入口集成 RTX VSR、Deblock、CAS、Deband、可选 TrueHDR 和 AI 2×，默认 Auto 原尺寸 Q23、放大 Q4，Deband 不加颗粒。RTX 4080 代表性实机验收与监控已确认；不重复研发，不把未测试组合视为已验收。[说明](../FGS_Video_Processing.md#视频增强) · [CI 50960828036](https://github.com/rampageX/FilmGrain/actions/runs/50960828036)。

- GPU Zero-Copy II（v5.5.3）：RTX 4080 两轮普通编码 A/B，第二轮 5 组通过、1 组安全保留原图；HDR→SDR＋Resize 融合、HEVC/AV1 直通及 MKV 时基保持已验收。证据见 [编码参考](../FGS_Encoding.md#普通编码-gpu-zero-copy-ii) 与 [CI 50289104889](https://github.com/rampageX/FilmGrain/actions/runs/50289104889)。

- Route Liberation 与 Deep Dig 已验收范围（LUT、HDR→SDR、FRUC Vulkan、GPU Digital Grain、AV1 Plate/边框与混合预览等）；旧 FFmpeg 9.1 HDR 边框互操作及 FGB-02 Full Range 全面限制不再作为当前阻断。
- 颗粒工坊创意模式（v5.2.12 起）、EchoFG Fixed5/完整双向（v5.2.15）、RIFE Direct/Filtered 与实时进度（v5.3.x）、SM75/九模型（v5.4.0）、EchoFG/RIFE 真实 PTS VFR（v5.5.0）、AV1 NVENC 高级参数（v5.5.1）、单封面与 NAL 告警受验证范围（v5.5.2）。
- 原专项记录及所有已登记证据没有删除历史，只从当前目录去重归档：[整理前完整 TODO 目录](https://github.com/rampageX/FilmGrain/tree/ff7a2fbe3a06621e6cf1ab6d09f7907959649ece/docs/todo) · [Route Liberation 完整早期验收](https://github.com/rampageX/FilmGrain/blob/24559a94b86cd0a2cd6cb7a824ef2806dec48565/docs/todo/FGS_Route_Liberation_TODO.md) · [CHANGELOG](../../CHANGELOG.md)。

## 实施规则

遵循 [AGENTS.md](../../AGENTS.md) 与 [测试说明](../../tests/README.md)。先核实最新源码和真实生产入口，优先复用旧验收；一项功能集中施工，只在确需 NVIDIA 实机时提供一次自包含的自动短样本 A/B 验收（优先 5–30 秒，原则上不超过一分钟）。保护源、成品、编码参数、色彩及音画时间轴；自动证据不足则保留原行为及 TODO。无用户明确授权不启动专项分支、PR 或发布。
