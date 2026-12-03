# FGS Route Liberation · v5.1.17 后续任务

基线：v5.1.17 Stable 已正式发布，发布提交 `28557191980bf6d9510228fdec9ffe6f3c57b5d5`；[GitHub Release v5.1.17](https://github.com/rampageX/FilmGrain/releases/tag/v5.1.17)。Windows Release CI [47016367667](https://github.com/rampageX/FilmGrain/actions/runs/47016367667) PASS；合并后回归 [47016367628](https://github.com/rampageX/FilmGrain/actions/runs/47016367628) PASS。Stable SHA256 `a3b9db9a0ded73ff2e13ae0af53d32b9a517d364a1cef76b383e01d67a265af6`；Release_and_Source SHA256 `79d59eb14ca5790a6aaf2bdc82c0f172a86e09c65ef722b12f92edbd198d0c27`；Source ZIP SHA256 `233661b7578e8d983d4189ab5aebed97f6abcd76ec5f3f896b7d7f1a54fa864f`；正式 EXE SHA256 `08593330bffa3ef20cdcab5e616c5bd32412bce55a33ff6384bcdc520a1e46e4`。R21 测试分支与 v5.1.17 发布分支均在 Release CI 成功后按精确 SHA/祖先关系检查自动清理。`Release_and_Source.zip` 为临时整合包，等待用户确认下载后再删除。

此前基线：v5.1.15 Stable 已正式发布，发布提交 `ca681aa4fc19fc14189419a69098d1d1c18d336e`；[GitHub Release v5.1.15](https://github.com/rampageX/FilmGrain/releases/tag/v5.1.15)。Windows Release CI [46887393114](https://github.com/rampageX/FilmGrain/actions/runs/46887393114) PASS，合并后回归 CI [46887393129](https://github.com/rampageX/FilmGrain/actions/runs/46887393129) PASS。Stable SHA256 `565768f452927e3f7855114a63f9e04fb0d56155c2fbe620a5ffbaf79682399f`；Release_and_Source SHA256 `7235d98e0ed09c3562eb630d2be8beb03546b9cc260bccea340e39b8bf439146`；Source ZIP SHA256 `dfa9382623e3295ee6a533ac6e056f3251e52a4768266c0ce6718f2b7d013a84`；正式 EXE SHA256 `b23ea884251ee969b47fe9cf75660f18018f99ac9351fe1f85f9df69a5936b9b`。R18 实机证据：`Results_RL_R18_369e5fb3c74a.zip`、`Results_RL_R18_a47d2c6b2654.zip`；R18 测试分支已在正式发布成功后自动清理。[R17 固定验收记录](https://github.com/rampageX/FilmGrain/blob/86b8741a9e46f05a8ef11e00a393a65e3874f804/docs/todo/FGS_Route_Liberation_TODO.md)；[R15m–R16c 固定证据](https://github.com/rampageX/FilmGrain/blob/9cdc5ba9efcb31907bddfbe6ef3be1012b4ac606/docs/todo/FGS_Route_Liberation_TODO.md)。

## 1. 下一步

- [x] R17 集中代表性验收完成：Classic SDR CPU LUT/色彩、BT.709 TV Bob/SVP + Plate Expand、普通 SDR S4 源硬解。其余未验收组合仍保留约束。
- [x] R18 首轮 AV1 胶片边框集成与集中实机验收完成：RTX 4080 / Driver 617.14，13/13 生产路线及人工画面 PASS；覆盖 SDR/PQ/HLG、Overlay/Expand Canvas、metadata grain、Digital Grain、FGSIM、HDR Preserve/→SDR、MKV/MP4。结果 ZIP `Results_RL_R18_369e5fb3c74a.zip`，生产 Commit `9ef36bd63e35285cb7a131f6f058d8999214feb7`，EXE SHA256 `2EBEB917BB6B49C71A96204D1739C99BA6A8FF4087C6C161EBB892E676196641`。 AV1 metadata grain 对整个解码画面生效（含边框）；像素颗粒在边框前完成。首轮边框在 P010 路线 CPU 合成，日志明确标注 CPU readback/compositor 成本。PC HDR、BT.601、隔行/temporal、AV1 Copy/SVT 不在首轮解限范围。Windows CI：[L0–L2 #46844962067](https://github.com/rampageX/FilmGrain/actions/runs/46844962067)，启动器参数修复 CI：[ #46847399045](https://github.com/rampageX/FilmGrain/actions/runs/46847399045).
- [x] R19 实机验收：保留 TV PQ/HLG HDR 的 HEVC NVENC，逐行高位深 OpenSVPFlow → 扫描 Grain Plate → GPU 外扩边框。复用 R17 的独立边框时钟、精确中心画面复制和原音轨时间轴，保留 10-bit BT.2020 PQ/HLG 输出。适用条件与既有 SVP 输入及 GPU 互通能力一致，纯 Plate 不混用缩放、裁剪、LUT、调色、预处理或烧录字幕。PC HDR、HDR→SDR、隔行 HDR 和其它插帧引擎继续按既有路线处理。
  - 基线为 v5.1.15 生产提交 `ca681aa4fc19` 与仅更新 TODO 的 `9e6e9b3702ee`。Windows CI 核对真实生产计划及原音轨绑定。实机单卡串行，优先既有短片，PQ 通过客观验收及画面确认后再跑 HLG；未通过的项目保留证据。M7Q4 Windows CI #46891484483 PASS。RTX 4080（617.14）PQ 实机结果 `Results_RL_R19_f813a96d3326.zip` 中生产预检通过，测试器旧 HDR→SDR 检查在启动前误拦截，编码和视觉均未运行。测试器修复 CI #46892769488 PASS；`Results_RL_R19_1570a923c103.zip` PQ/HLG 两组自动及人工视觉 PASS，PQ 3597/3597 帧、PTS 最大误差 0.50 ms，HLG 3007/3007 帧、PTS 零误差，色彩、几何及音轨 payload PASS。生产 EXE SHA256 `1ed445a200651038f7c1797397736b5c54f7241f746a566fdf3850350fcf1a85`，生产提交 `de3777299812abcf5857a0e256aca6ba40762bba`，测试器修复提交 `99a1fb10409018481f82c3b26aa00f40e36952b5`。
- [x] R20 已验收：SDR BT.709 TV HEVC NVENC，NVEncC AI 插帧 → Grain Plate → GPU 外扩边框，复用 R17/R19 时钟。首例实机 `Results_RL_R20_091f6fb66492.zip`：25→50 FPS、NVEncC AI/Plate/GPU 外扩真实路线 PASS，993/993 帧、PTS 零误差、BT.709 信号、画面、几何和音频 payload PASS。生产 EXE SHA256 `24d8d82548934ba334009f0c1f403ed7a898dfd87d3549dce3ab33803e47e22b`，生产提交 `8b00cced8f0f0db5dd833c35addc1ed3c3fd567d`；测试启动器修复提交 `b0db7aefe307b6f3c665dec4f6508569b00b4f31`、Windows CI #46899831377 PASS。未标注 SDR 静态边框 `Results_RL_R20_6d430bf3ec67.zip`：4080 / 617.14，4K VP9 23.976 → 47.952 FPS，5297/5297 帧、PTS 最大误差 0.5 ms、BT.709、画面、几何及 Opus 音轨 payload PASS；适配器帧记录修复 `df2a5765a26b09a274e167e12158218fb0e6e79c`、Windows CI #46903832309 PASS。
- [x] **R21 PC Range 独立电平实机验收**：PC PQ→SDR Classic Overlay、TV PQ→SDR Classic Overlay、PC SDR Full→NVEncC AI FrameGen 2×→Classic Overlay、TV SDR Limited→NVEncC AI FrameGen 2×→Classic Overlay 四路全部完成真实 GPU 编码及独立像素核验。PQ PC/TV：HEVC Main10、BT.709 TV Limited、48 帧、PTS 和灰阶像素 gate PASS，最大 patch 差异 1 个 P010 code。AI PC/TV：NVEncC 9.42 AI 2× 与 HEVC Main10 正常退出；PC producer 确认 `range:full->limited`，TV 不执行 PC 专用归一化；输出分别保持 PC Full / TV Limited，48fps progressive。48 帧输入输出 95 帧，PTS 0–1.958s，最大 PTS 误差 0.5ms，末帧 PTS 与源一致；NVVFX 按相邻帧对生成 `multiplier-1` 张中间帧，2× 正确输出 `2N-1=95`，不是丢帧。AI 输出离线解码像素 gate：PC Y 全范围 0–1023；TV patch medians `[64,92,172,284,504,723,887,939]`，patch interior 与 UV 保持 TV legal range；PC/TV 归一化最大差异 `0.001142`（阈值 0.04），PASS。首轮/中间测试器问题均已定位：单帧 Matroska stream-loop 的 42ms cadence、C# NVEncC 参数 token 引号断言、AI 2× 错误要求 96 帧，均属测试器判据，不是生产编码故障。最终 `Results_RL_R21_cd358d734c94.zip` 中四路真实成品已生成；其自动后置脚本仍报 `expected one actual HEVC NVENC command`，原因是双进程日志采用 `[Process] encoder_cwd=... args=...` / `producer_cwd=... args=...`，旧 parser 只识别 `[Process] args=`。对 ZIP 内实际 HEVC 成品离线解码，复用 R21 `raw_metrics()` 与 `validate_ai_pair()` 重新核验，四路 pixel gate 全 PASS；`Results_RL_R21_f86c3ac89e07.zip` 的 AI 成品独立复核得到相同像素指标。此双进程 observer/parser 缺陷不影响 R21 成品验收，列为后续测试框架通用修复，不要求用户重跑。Windows CI #47012733118 PASS（Windows 2022 build、C# adapter self-test、Python tests、R21 pixel-oracle、PS1/CMD checks）；最终测试源码 Commit `162b90853fbf478e3b5f46e2c73b34591742102d`。生产编码核心和生产 EXE 未修改；R21 为客观像素 gate，人工视觉 `NOT_RUN`。

- **R22 下一阶段**：先审查 NVEncC AI FrameGen 与 HDR PQ/HLG、Grain Plate、S4 Classic Overlay/Expand、LUT/Color Grade 的真实生产兼容性，挑有实际使用价值的组合做 pairwise/定向验证；HDR temporal 插帧（OpenSVPFlow/SVP/FRUC）不纳入。Classic 只挑明确有价值且尚未验收的组合。保持 NVEncC 9.42，不升级 9.43。测试框架双进程 observer/parser 识别缺陷可随 R22 测试器统一修复，不要求为 R21 重跑 GPU。

## 2. 剩余审查与延期

| 项目 | 当前边界 / 下一步 |
|---|---|
| A02/A03/A07/A09 | BT.601 独立 GPU LUT、Plate/DG、字幕、Expand 组合和四档预览已完成。BT.601 Color Grade 的源域 RGB/OKLab 模型与 FRUC 源域 GPU LUT 的 NV12 中间像素验证明确 Deferred；保留现有生产行为。其他 FRUC PC/未知标签按实际中间信号审查。 |
| A05/A08/A10/A11/E06 | 实际未实现的格式、混合效果、硬解与设备交接；保留已验收代表性路线。HDR Preserve 10-bit DG GPU R08 因像素/吞吐拒绝，保留 CPU luma 优化。 |
| B01/B02/C02/C03/E01/E02/E04/E05 | R21 已完成 PC PQ→SDR Overlay 与 PC SDR→NVEncC AI Overlay 的 PC/TV 等效对照像素验收，验证 Full/Limited 归一化、P010 legal range 与输出 VUI。普通 PC HLG Overlay 等仅在确有实际价值时补证；不重复 R21 已验收路线。已关闭的 PC/BT.601 预览及 UI 不重审。 |
| B04/B05/B06/B07/B08 | R17 已验收 Classic SDR CPU LUT/色彩、BT.709 TV Bob/SVP + Plate Expand；R19/R20 已验收组合见第 1 节。HDR temporal（OpenSVPFlow/SVP/FRUC）插帧组合按用户决定 Deferred，不进入当前组合矩阵。后续只挑有实际价值的 Classic 组合，以及 NVEncC AI FrameGen 与 HDR PQ/HLG、Plate、S4 Overlay/Expand、LUT/色彩处理的代表性组合；先核对真实生产图和适用性，再按技术共性分组，不做全排列。NVEncC 维持用户当前已验证的 9.42，不主动升级 9.43。已验收 R12–R17 不重测。 |
| B09 | R18 AV1 首轮 CPU 合成 13/13 PASS；S4 GPU 8/8 自动及视觉 PASS。PQ 59.94 Overlay Off 尾帧多 1 已通过 R17d source-PTS texture clock 修复，定向复测 481/481 帧、PTS 最大相对误差 1 ms、PQ 标签及 AAC COPY 均 PASS。 |
| B10 | 已审查并保留 `FGS_S4_GPU_FFMPEG`：仅 NativeHevcCore 的 S4 GPU HEVC/H.264 路线读取；显式路径用于实际 GPU 编码阶段及 `disable_host_image_copy=1` 能力探测。未设置时回退 `FFMPEG_DIR`；AV1 NativeAv1Core 不读取此变量。测试器主动清除此变量，依赖主 FFmpeg 路径。无删除或重构必要。 |
| C01/C08/C09 | NVEncC SDR 高位深、TrueHDR AI 8-bit 边界、NVDEC 与管道同步；无新能力证据前保持策略。 |
| C06/D01–D07/E03 | AV1 源颗粒替换＋插帧、非 MOV/MP4 容器直接封装/替换、未验收 HDR/颗粒/硬解组合、高级替换预览。 |
| C05/D08 | HDR NVEncC AI＋FGSIM 组合 Deferred；这不影响标准 HDR NVEncC AI + Plate/Overlay/Expand/LUT 混合路线的优先级。SVT-AV1-HDR/FRUC 独立构建 Deferred；不增加默认软件路线。 |

## 3. 已关闭与历史证据

- R17 四条代表性生产路线实机/视觉 PASS；Classic 源时钟、Bob Plate 最终中心区域与 PTS 独立校验通过。详细证据固定在 [R17 历史记录](https://github.com/rampageX/FilmGrain/blob/86b8741a9e46f05a8ef11e00a393a65e3874f804/docs/todo/FGS_Route_Liberation_TODO.md)，不重复测试。
- R18 首轮 CPU 合成 13/13 实机/视觉 PASS；R18 S4 GPU 首次结果 `Results_RL_R18_8c6818c0043f.zip`：7/8 自动及视觉 PASS，唯一失败 PQ 59.94 Overlay Off 输出 482 帧、源 481 帧，首 481 帧 PTS 与源对齐，额外尾帧位于 8.025s。根因是循环 CFR RGBA 纹理的 clock-gated overlay 在 1ms 源时基 EOF 边界多出一帧；修复复用 R17d `GpuSourceClockTexture`，source/output 任一帧率为 fractional 时由源 PTS 驱动静态纹理，保留严格帧数校验。Windows CI #46882913690 PASS；定向复测 `Results_RL_R18_a47d2c6b2654.zip` SHA256 `089c0457f6613fcee3090dfa2cce0bd56a4ad94d0f1de138ee4b8924bec61ca9`，481/481 帧，最大相对 PTS 误差 1 ms，视觉 PASS。输出 SHA256 `31e81d7c428025b69287c884193afe41c61316b0aea0f7094ff14ff759dd4502`。

- R15a–n 共 40 条生产路线；R13c 高级预览混合 UI PASS。
- R16a/b/c 共 15 组 GPU 编码（2+4+9），BT.601 四档预览两次取帧及画质 PASS。
- 已关闭 A01、A03 SDR 默认解释（未证明 FRUC 中间信号除外）、A06、A12、A13、A14、B03 已验收 PC SDR AI Overlay、C04、C07。
- [R00–R15l 历史证据](https://github.com/rampageX/FilmGrain/blob/317e7c1de1696ed710e88a76fa3a69efb2652566/docs/todo/FGS_Route_Liberation_TODO.md)
- [R15m–R16c 完整验收记录](https://github.com/rampageX/FilmGrain/blob/9cdc5ba9efcb31907bddfbe6ef3be1012b4ac606/docs/todo/FGS_Route_Liberation_TODO.md)
- Deep Dig 已结项和延期边界沿用，不重开 G03b/G07/G08/FGSIM。

## 4. 开工与交付

开工先读 master 的 AGENTS.md、本 TODO 和当前相关源码，核对 HEAD 与正式 Release/CI 产物。统一按 L0–L3 风险分组，集中开发、集中实机；只在首次同窗交付完整源码，其余仅变更 EXE 和脚本，测试器问题仅补丁或离线复验。禁止自动创建分支、PR、Release，需用户明确授权；Windows CI 主动验证。不重复已接受的编码/UI。使用实际生产命名及外层时间轴绑定正反例，不能以编译或模拟替代实机。证据保留固定 Git 历史；活跃卡只维护剩余工作。
