# FGS Route Liberation · v5.1.16 后续任务

基线：v5.1.16 Stable 已正式发布，发布提交 `803a5761349e94c87a9b2ed93a3df1e7bb97e619`；[GitHub Release v5.1.16](https://github.com/rampageX/FilmGrain/releases/tag/v5.1.16)。Windows Release CI [46906432847](https://github.com/rampageX/FilmGrain/actions/runs/46906432847) PASS；合并后回归 [46906432853](https://github.com/rampageX/FilmGrain/actions/runs/46906432853) PASS；发布前检查 [46905824983](https://github.com/rampageX/FilmGrain/actions/runs/46905824983) PASS。Stable SHA256 `eb4ea8428255306c764d5c0ecfe4af7cf066881c578fc1598a1fdbf05d566a8f`；Release_and_Source SHA256 `fa79805bea6ea505bb09e6ae0febb2246696d95e9101f07ec9818629874543d7`；Source ZIP SHA256 `ed8b5d197832318b7d19676de41079c488aa45696ef0568f982abbb56e724305`；正式 EXE SHA256 `032a89774f087eb4a83addd553b9778c32ffa48e05608b57ef6d80985544d905`。已验收测试分支在发布流程中清理。整合包须等用户确认下载后才能移除。

此前基线：v5.1.15 Stable 已正式发布，发布提交 `ca681aa4fc19fc14189419a69098d1d1c18d336e`；[GitHub Release v5.1.15](https://github.com/rampageX/FilmGrain/releases/tag/v5.1.15)。Windows Release CI [46887393114](https://github.com/rampageX/FilmGrain/actions/runs/46887393114) PASS，合并后回归 CI [46887393129](https://github.com/rampageX/FilmGrain/actions/runs/46887393129) PASS。Stable SHA256 `565768f452927e3f7855114a63f9e04fb0d56155c2fbe620a5ffbaf79682399f`；Release_and_Source SHA256 `7235d98e0ed09c3562eb630d2be8beb03546b9cc260bccea340e39b8bf439146`；Source ZIP SHA256 `dfa9382623e3295ee6a533ac6e056f3251e52a4768266c0ce6718f2b7d013a84`；正式 EXE SHA256 `b23ea884251ee969b47fe9cf75660f18018f99ac9351fe1f85f9df69a5936b9b`。R18 实机证据：`Results_RL_R18_369e5fb3c74a.zip`、`Results_RL_R18_a47d2c6b2654.zip`；R18 测试分支已在正式发布成功后自动清理。[R17 固定验收记录](https://github.com/rampageX/FilmGrain/blob/86b8741a9e46f05a8ef11e00a393a65e3874f804/docs/todo/FGS_Route_Liberation_TODO.md)；[R15m–R16c 固定证据](https://github.com/rampageX/FilmGrain/blob/9cdc5ba9efcb31907bddfbe6ef3be1012b4ac606/docs/todo/FGS_Route_Liberation_TODO.md)。

## 1. 下一步

- [x] R17 集中代表性验收完成：Classic SDR CPU LUT/色彩、BT.709 TV Bob/SVP + Plate Expand、普通 SDR S4 源硬解。其余未验收组合仍保留约束。
- [x] R18 首轮 AV1 胶片边框集成与集中实机验收完成：RTX 4080 / Driver 617.14，13/13 生产路线及人工画面 PASS；覆盖 SDR/PQ/HLG、Overlay/Expand Canvas、metadata grain、Digital Grain、FGSIM、HDR Preserve/→SDR、MKV/MP4。结果 ZIP `Results_RL_R18_369e5fb3c74a.zip`，生产 Commit `9ef36bd63e35285cb7a131f6f058d8999214feb7`，EXE SHA256 `2EBEB917BB6B49C71A96204D1739C99BA6A8FF4087C6C161EBB892E676196641`。 AV1 metadata grain 对整个解码画面生效（含边框）；像素颗粒在边框前完成。首轮边框在 P010 路线 CPU 合成，日志明确标注 CPU readback/compositor 成本。PC HDR、BT.601、隔行/temporal、AV1 Copy/SVT 不在首轮解限范围。Windows CI：[L0–L2 #46844962067](https://github.com/rampageX/FilmGrain/actions/runs/46844962067)，启动器参数修复 CI：[ #46847399045](https://github.com/rampageX/FilmGrain/actions/runs/46847399045).
- [x] R19 实机验收：保留 TV PQ/HLG HDR 的 HEVC NVENC，逐行高位深 OpenSVPFlow → 扫描 Grain Plate → GPU 外扩边框。复用 R17 的独立边框时钟、精确中心画面复制和原音轨时间轴，保留 10-bit BT.2020 PQ/HLG 输出。适用条件与既有 SVP 输入及 GPU 互通能力一致，纯 Plate 不混用缩放、裁剪、LUT、调色、预处理或烧录字幕。PC HDR、HDR→SDR、隔行 HDR 和其它插帧引擎继续按既有路线处理。
  - 基线为 v5.1.15 生产提交 `ca681aa4fc19` 与仅更新 TODO 的 `9e6e9b3702ee`。Windows CI 核对真实生产计划及原音轨绑定。实机单卡串行，优先既有短片，PQ 通过客观验收及画面确认后再跑 HLG；未通过的项目保留证据。M7Q4 Windows CI #46891484483 PASS。RTX 4080（617.14）PQ 实机结果 `Results_RL_R19_f813a96d3326.zip` 中生产预检通过，测试器旧 HDR→SDR 检查在启动前误拦截，编码和视觉均未运行。测试器修复 CI #46892769488 PASS；`Results_RL_R19_1570a923c103.zip` PQ/HLG 两组自动及人工视觉 PASS，PQ 3597/3597 帧、PTS 最大误差 0.50 ms，HLG 3007/3007 帧、PTS 零误差，色彩、几何及音轨 payload PASS。生产 EXE SHA256 `1ed445a200651038f7c1797397736b5c54f7241f746a566fdf3850350fcf1a85`，生产提交 `de3777299812abcf5857a0e256aca6ba40762bba`，测试器修复提交 `99a1fb10409018481f82c3b26aa00f40e36952b5`。
- [x] R20 已验收：SDR BT.709 TV HEVC NVENC，NVEncC AI 插帧 → Grain Plate → GPU 外扩边框，复用 R17/R19 时钟。首例实机 `Results_RL_R20_091f6fb66492.zip`：25→50 FPS、NVEncC AI/Plate/GPU 外扩真实路线 PASS，993/993 帧、PTS 零误差、BT.709 信号、画面、几何和音频 payload PASS。生产 EXE SHA256 `24d8d82548934ba334009f0c1f403ed7a898dfd87d3549dce3ab33803e47e22b`，生产提交 `8b00cced8f0f0db5dd833c35addc1ed3c3fd567d`；测试启动器修复提交 `b0db7aefe307b6f3c665dec4f6508569b00b4f31`、Windows CI #46899831377 PASS。未标注 SDR 静态边框 `Results_RL_R20_6d430bf3ec67.zip`：4080 / 617.14，4K VP9 23.976 → 47.952 FPS，5297/5297 帧、PTS 最大误差 0.5 ms、BT.709、画面、几何及 Opus 音轨 payload PASS；适配器帧记录修复 `df2a5765a26b09a274e167e12158218fb0e6e79c`、Windows CI #46903832309 PASS。
- [x] **R21 PC Range 独立电平实机验收**：`Results_RL_R21_f86c3ac89e07.zip` 四路均已实际运行。PQ PC/TV：HEVC Main10、BT.709 TV、48 帧、PTS 和灰阶像素 gate 全 PASS，`max_patch_delta_p010=1`。AI PC/TV：NVEncC 9.42 AI 2× 与 HEVC Main10 均正常退出；PC producer 日志确认 `range:full->limited`，TV 未执行 PC 归一化；输出分别正确标记 PC Full / TV Limited，48fps progressive。两路各 48 帧输入输出 95 帧，PTS 0–1.958s，48fps 最大 PTS 误差 0.5ms，末帧 PTS 与源一致。旧测试器错误要求 96 帧；NVEncC 官方定义是每对相邻源帧生成 `multiplier-1` 张中间帧，因此 2× 正确帧数为 `N+(N-1)=2N-1=95`，不属于丢帧。AI 输出离线解码像素 gate：PC Y 全范围 0–1023，patch medians `[0,33,126,257,513,770,962,1023]`；TV patch medians `[64,92,172,284,504,723,887,939]`，patch interior 与 UV 均在 TV legal range；归一化最大差异 `0.001142`（阈值 0.04），PASS。修复仅改测试器 `runtime_smoke.py` 的预期帧数为 2N-1，并将 `test_runtime.py` 改为 95 PASS、96/94 及隔行 FAIL；生产编码核心及 EXE 不变。Windows CI #47012273329 PASS（Windows 2022 build、C# adapter self-test、Python tests、R21 pixel-oracle、PS1/CMD checks）；Commit `c04d4eba31530bc31f142f06e805345f8b45af13`；Artifact `15674711963`；CI EXE SHA256 `32f12d7fc6dee45124a4dcd7c1af5e1beb31e80f9fbaa7673e11462e91f0836d`。与实测 M9R3 EXE `3d5f645ed7697f5c20d1599b2d37daf772d51ca05c8bcb5215a466ee77caebe0` 比较，仅 PE COFF timestamp、PrivateImplementationDetails GUID、MVID 构建元数据有差异，其余字节完全一致；不替换 EXE。GPU 像素验收 PASS；`visual=NOT_RUN`（本任务为客观像素 gate）。

## 2. 剩余审查与延期

| 项目 | 当前边界 / 下一步 |
|---|---|
| A02/A03/A07/A09 | BT.601 独立 GPU LUT、Plate/DG、字幕、Expand 组合和四档预览已完成。BT.601 Color Grade 的源域 RGB/OKLab 模型与 FRUC 源域 GPU LUT 的 NV12 中间像素验证明确 Deferred；保留现有生产行为。其他 FRUC PC/未知标签按实际中间信号审查。 |
| A05/A08/A10/A11/E06 | 实际未实现的格式、混合效果、硬解与设备交接；保留已验收代表性路线。HDR Preserve 10-bit DG GPU R08 因像素/吞吐拒绝，保留 CPU luma 优化。 |
| B01/B02/C02/C03/E01/E02/E04/E05 | R21 正在分别验收 PC PQ→SDR Overlay 与 PC SDR→NVEncC AI Overlay 的真实输出像素电平；各自使用等效 TV Range 对照输入，验证 range 归一化、P010 legal range 和输出 VUI。普通 PC HLG Overlay 等仅在必要新用例补证。已关闭的 PC/BT.601 预览及 UI 不重审。 |
| B04/B05/B06/B07/B08 | R17 已验收 Classic SDR CPU LUT/色彩、BT.709 TV Bob/SVP + Plate Expand；R19/R20 已验收组合见第 1 节。HDR OpenSVPFlow/FRUC temporal 组合按用户决定无限期 Deferred，不做全排列；NVEncC AI FrameGen 是唯一优先插帧引擎，R21 后优先审查 HDR PQ/HLG AI 与 Plate、S4 Overlay/Expand、LUT/色彩处理的实际组合，按真实处理图分组，不做全排列。NVEncC 维持用户当前已验证版本，不主动升级 9.43。已验收 R12–R17 不重测。 |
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
