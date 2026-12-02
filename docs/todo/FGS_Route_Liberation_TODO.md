# FGS Route Liberation · v5.1.13 后续任务

基线：v5.1.13 Stable，已验收生产提交 `985c90e8cf06d426febc664761fa4665be0b707f`，Windows CI [46798948263](https://github.com/rampageX/FilmGrain/actions/runs/46798948263)、[46803154108](https://github.com/rampageX/FilmGrain/actions/runs/46803154108)。完整验收结项：[固定 R15m–R16c 证据](https://github.com/rampageX/FilmGrain/blob/9cdc5ba9efcb31907bddfbe6ef3be1012b4ac606/docs/todo/FGS_Route_Liberation_TODO.md)。

## 1. 下一步（新窗）

- [ ] 优先审查剩余非 BT.601 路线，按实际收益和共同生产核心集中开发：Classic Overlay 混合效果、时间序列＋颗粒/Plate，及可复用的硬解/设备交接。先 L0 核实是否已有证据，再集中 L1/L2/L3。
- [ ] AV1 胶片边框单独评估：AV1 metadata grain、像素烘焙、几何、容器与 HDR 策略；不把 HEVC 的 S4 直通直接套给 AV1。
- [ ] 其他项目依第 2 节实际优先级，不重复已验收路线，不重启无收益的旧实验。

## 2. 剩余审查与延期

| 项目 | 当前边界 / 下一步 |
|---|---|
| A02/A03/A07/A09 | BT.601 独立 GPU LUT、Plate/DG、字幕、Expand 组合和四档预览已完成。BT.601 Color Grade 的源域 RGB/OKLab 模型与 FRUC 源域 GPU LUT 的 NV12 中间像素验证明确 Deferred；保留现有生产行为。其他 FRUC PC/未知标签按实际中间信号审查。 |
| A05/A08/A10/A11/E06 | 实际未实现的格式、混合效果、硬解与设备交接；保留已验收代表性路线。HDR Preserve 10-bit DG GPU R08 因像素/吞吐拒绝，保留 CPU luma 优化。 |
| B01/B02/C02/C03/E01/E02/E04/E05 | PC PQ 转 SDR Overlay/AI 有标签证据但旧独立电平视觉未确认；普通 PC HLG Overlay 等仅在必要新用例补证。已关闭的 PC/BT.601 预览及 UI 不重审。 |
| B04/B05/B06/B07/B08 | 剩余 Classic Overlay、时间序列＋颗粒/Plate、其他色彩域的 LUT/颗粒/字幕及非 BT.709 Color Grade；已验收 R12–R16 组合不重测。 |
| B09 | AV1 胶片边框未实际集成，独立立项。 |
| B10 | 审查显式 S4 实验 FFmpeg override 的实际用途，不随意删除。 |
| C01/C08/C09 | NVEncC SDR 高位深、TrueHDR AI 8-bit 边界、NVDEC 与管道同步；无新能力证据前保持策略。 |
| C06/D01–D07/E03 | AV1 源颗粒替换＋插帧、非 MOV/MP4 容器直接封装/替换、未验收 HDR/颗粒/硬解组合、高级替换预览。 |
| C05/D08 | HDR AI＋FGSIM、SVT-AV1-HDR/FRUC 独立构建 Deferred；不增加默认软件路线。 |

## 3. 已关闭与历史证据

- R15a–n 共 40 条生产路线；R13c 高级预览混合 UI PASS。
- R16a/b/c 共 15 组 GPU 编码（2+4+9），BT.601 四档预览两次取帧及画质 PASS。
- 已关闭 A01、A03 SDR 默认解释（未证明 FRUC 中间信号除外）、A06、A12、A13、A14、B03 已验收 PC SDR AI Overlay、C04、C07。
- [R00–R15l 历史证据](https://github.com/rampageX/FilmGrain/blob/317e7c1de1696ed710e88a76fa3a69efb2652566/docs/todo/FGS_Route_Liberation_TODO.md)
- [R15m–R16c 完整验收记录](https://github.com/rampageX/FilmGrain/blob/9cdc5ba9efcb31907bddfbe6ef3be1012b4ac606/docs/todo/FGS_Route_Liberation_TODO.md)
- Deep Dig 已结项和延期边界沿用，不重开 G03b/G07/G08/FGSIM。

## 4. 开工与交付

开工先读 master 的 AGENTS.md、本 TODO 和当前相关源码，核对 HEAD 与正式 Release/CI 产物。统一按 L0–L3 风险分组，集中开发、集中实机；只在首次同窗交付完整源码，其余仅变更 EXE 和脚本，测试器问题仅补丁或离线复验。禁止自动创建分支、PR、Release，需用户明确授权；Windows CI 主动验证。不重复已接受的编码/UI。使用实际生产命名及外层时间轴绑定正反例，不能以编译或模拟替代实机。证据保留固定 Git 历史；活跃卡只维护剩余工作。

## R17 集中候选

- 已授权 test/route-liberation-r17 与 Windows CI；基线 12662d50120bdc3fba8fd1f19ed64d6cf21b5e22 为 R17a，CI 46816687991 L2 PASS，Artifact 15574110949（已下载核对 EXE）。
- R17b 集中实机：Classic CPU LUT/色彩、BT.709 TV Bob + Plate、SVP + Plate、普通 S4 源文件 HWD；实际生产观察器检查混合前时钟、纹理输入/音频映射、后置媒体及真实解码证据。四组独立，逐例视觉确认。L2 待验、L3 NOT_RUN；不重复 R15/R16。AV1 边框单独留 R18；HDR temporal、NVEncC AI Plate 和 IPC 不在此次范围。

- R17b CI 46819514060：生产编译及 Python/PowerShell PASS，C# 文件名负例因错误捕获类型失败。R17c 使用无异常布尔判据，实际生产图契约与实机 observer 同步；显式 R17 Plate 准入覆盖有效缺失标签，Classic 本轮限 SDR；没有现成 BT.709 场素材才生成短 fixture。重新完整 Windows CI，未执行 L3。

- R17c L2 PASS 46819887679; Results_RL_R17c_c4340deac0f6.zip SHA256 991fcad8075e5cbe4008335e33a6bf33b21283ab39571c69d7637fbbf2b778a9. SVP Plate 202→403 frames, exact PTS, audio/visual PASS; S4 CUDA HWD 202→202, actual NVDEC, all PASS; no repeat. Classic 202→203 with 80 ms source gap filled; Bob 220 source packets/219 decoded, 438 output with final duplicate PTS. Both visual NOT_RUN. R17d test-only: retain exact source and EXE, raw diagnostic baseline and clock variants with decoded PTS reference. Production unchanged; no encoding, no visual, no new EXE delivery. Actual GPU raw results required before integrating either variant.

- R17d Results_RL_R17d_f7c67e4c6f37.zip SHA256 d26c387b08f8782253d5fbcaf7e64cfd5476602742d59c3e5982fb4587056652: raw Classic original 203 frames versus 202 decoded; source-master still texture 202 frames, zero PTS error, first 201 picture checksums equal original, final source PTS restored. Candidate approved for R17e production graph only, visual NOT_RUN. Bob Plate early 438/438 exact PTS; original and AVTB-only candidate both 438 with duplicated last PTS, 33.5 ms error, all 438 full-frame checksums identical; reject AVTB-only candidate. Upstream fork overlay_vulkan copies main props and framesync can change sync level at EOF; do not assume exact installed source. R17e candidate exclusively for previously failed dynamic Bob Plate: reuse true preblend Bob clock canvas as main after motion art, then exact picture region copy, post-copy monotonic guard. No change to SVP/HWD or other accepted routes. Before actual production encode, same prepared graph raw center compare against hash-bound R17d Plate trace, including all PTS, size and plane checksums; failed raw gate blocks encoding. Bob oracle uses decoded source frames and decoded video origin for audio, not discarded packet preroll. Classic and Bob resumed together, no repeated passed cases. L2 pending, GPU/visual NOT_RUN.
