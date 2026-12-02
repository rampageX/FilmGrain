# FGS Route Liberation · v5.1.12 后续任务

基线：v5.1.12 Stable / R15l 实机验收生产提交 `7244cdb5f97a1cee2246fcf671a4a5452bfc150e`，Windows CI [46663233832](https://github.com/rampageX/FilmGrain/actions/runs/46663233832)。R15a–l 36 条路线 PASS；R01–R14 已有证据不重测。阶段收口采用 R15l 生产树，明确排除 R15m 未验收代码。开工只读 AGENTS、本卡、当前工作相关的源码；不要把所有历史记录搬进会话。

## 1. 当前优先工作

- [x] **R15m（B08/A11/B04）**：HDR→SDR Hable→Resize/Crop→GPU Normalized LUT+Color Grade→10-bit libass→P010 Vulkan 动态外扩→CUDA HEVC。N6W9 真实编码、客观后置核验、两段字幕及人工画质均 PASS；见下方证据。无颗粒、无 CPU LUT 回退。旧候选和误分派故障已经解决，不重复编码。
- [x] **R13c 高级 GPU 预览 UI**：HDR→SDR+Resize/Crop+动态 Expand，真实初帧、色彩、电平、几何及 9 次 seek 均 PASS，不重复编码或 UI。
- [x] **R15n（B08/B04/A11）**：原生有效 BT.709 TV SDR 的 GPU Normalized LUT、LUT+Grain Plate、LUT+Digital Grain 后烧录字幕再 Expand，三条真实生产路线及人工画质 PASS。缺 matrix 的源文件按 BT.709 处理，见下方证据。
- [x] **R16a（A02/A07）**：BT.601 独立 GPU Normalized LUT，NTSC TV 8-bit、PAL PC 10-bit 实机及人工画质 PASS；源域标签、SAR、PTS 保留，Vulkan→CUDA→NVENC 直通，与 CPU 参考色块最大偏差 1 code。见下方证据。
- [x] **R16b（A02/A07/A09）**：BT.601 普通 GPU LUT+Plate、GPU LUT+Expand、GPU LUT+Plate+Expand 三条生产路线四组实机与画质均 PASS。J8P6 仅执行三组未验收案例，完整保留原 PAL PC LUT+Expand PASS；见下方证据。
- [ ] **R16c 最终集中批次（A02/A07/A09/B04，L1/L2 待 CI）**：审查 BT.601 GPU LUT+Digital Grain（普通及 Expand）的源域、8-bit shader 量化边界、范围和输出标签。复用 R16a/b 与现有 G05d BT.601 standalone grain 处理；不直接放宽共用 LUT 准入，不重启 HDR Preserve GPU grain 研究，不重测 R16a/b。

## 2. 按实际收益和证据安排的剩余审查

| 项目 | 当前边界 / 下一步 |
|---|---|
| A02/A03/A07/A09 | BT.601 独立 GPU Normalized LUT 与 Plate/Expand 三条混合路线已通过 R16a/b；Digital Grain、FRUC PC/未知标签及其它色彩域，按实际中间信号验证。PC/TV BT.709、已验收 HDR/FRUC/Plate 不重测。 |
| A05/A08/A10/A11/E06 | 仅剩实际未实现的格式、混合效果、硬解和设备交接组合；R04–R15 已验收的代表性路线保留。HDR Preserve 10-bit Digital Grain GPU 候选 R08 因像素/吞吐拒绝，保留 CPU luma 优化，不重启旧研究。 |
| B01/B02/C02/C03/E01/E02/E04/E05 | 记录原有实机/视觉/UI 边界：PC PQ 转 SDR Overlay/AI 有 L3 标签证据但旧单独电平视觉未确认；普通 PC HLG Overlay、其它高位深/显示组合仅在有必要的新用例时补证。既有 PC/BT.601 预览、UI 预判不得重新审计已关闭部分。 |
| B04/B05/B06/B07/B08 | R12–R15n 已有自动 Bob、SVP/NVEncC AI、PC/TV/BT.601、HDR Preserve/转换、几何、CPU/GPU LUT、Grade、Plate/DG 和 CPU 字幕、HDR→SDR GPU LUT＋字幕及原生有效 BT.709 TV SDR GPU LUT/Plate/DG＋字幕等具体证据。剩余 Classic Overlay 混合效果、时间序列＋颗粒/Plate、其他色彩域的 GPU LUT/颗粒＋字幕及非 BT.709 Color Grade，按真实顺序分组。 |
| B09 | AV1 胶片边框尚未实际集成；区分 AV1 metadata grain 与像素烘焙、几何及容器，单独立项。 |
| B10 | 审查显式 S4 实验 FFmpeg override 是否仍需保留；不随意删除调试能力。 |
| C01/C08/C09 | NVEncC SDR 高位深、TrueHDR AI 8-bit 边界、NVDEC 与管道同步；无实际能力证据前保持处理策略。 |
| C06/D01–D07/E03 | AV1 源颗粒替换＋插帧、非 MOV/MP4 容器直接封装/替换、未验收 HDR/颗粒/硬解组合、高级替换预览；R05–R07 已验证的直接 FRUC/转换/数字颗粒组合保留。 |
| C05/D08 | HDR AI＋FGSIM、SVT-AV1-HDR 与 FRUC 独立构建：Deferred，不新增默认软件路线。 |
| 测试框架 | 保留真实生产契约和历史测试脚本作回归；新用例分派必须有独立正负例，避免 R15m 重复进入 R12。统一入口按风险分层；不重跑 L3 已通过项目。证据缓存须按实际指纹校验，不因版本号盲目失效/复用。 |

已明确关闭：A01 固定型号门槛、A03 SDR 默认解释（不含尚未证明的 FRUC 中间信号）、A06 Plate/LUT 共用人工门槛、A12 退役、A13 独立 GPU LUT、A14 不强换算法、B03 已验收 PC SDR AI Overlay、C04 HDR 输出策略、C07 能力/版本审查；其它代表性成果见历史证据，不把整项剩余组合当 PASS。保留真实格式/设备/时钟及输出语义保护。

## 3. 历史证据（按需读取）

- [R00–R15l 全部原始任务卡、47 项清单和逐轮验收](https://github.com/rampageX/FilmGrain/blob/317e7c1de1696ed710e88a76fa3a69efb2652566/docs/todo/FGS_Route_Liberation_TODO.md)，固定 Commit，完整保留，不再作为活跃 TODO 全文。
- [R09 逐编号核对](https://github.com/rampageX/FilmGrain/blob/317e7c1de1696ed710e88a76fa3a69efb2652566/docs/todo/FGS_Route_Liberation_TODO.md#rl-r09-l0-reconciliation-2026-11-30)，R12–R15 后续证据见同文件。
- [R15l 用户验收记录](https://github.com/rampageX/FilmGrain/blob/317e7c1de1696ed710e88a76fa3a69efb2652566/docs/todo/FGS_Route_Liberation_TODO.md#rl-r15l-c8w4-l3-complete-2026-12-01)，实际 HLG 两组各 1504 帧/1407 AAC 包，相对 PTS 和音频 payload 精确、visual PASS。
- [旧 R15m 候选](https://github.com/rampageX/FilmGrain/commit/6fbc64781ec73e69701afa83a5cfdd2e8db47213)；该提交保留 Git 历史但不属于 v5.1.12 的生产树。
- 旧 Deep Dig 专项以原结项和 Deferred 边界为准，不重开 G03b/G07/G08/FGSIM。

每阶段只追加当前结论、待办、必要证据链接；阶段发布后历史日志留 Git 固定版本，活跃卡保持简洁。禁止新分支/PR/Release 除非用户明确授权；遵循 AGENTS 的 Windows CI 和单次集中交付要求。

### 新基线 R15m N6W9（2026-12-01）
- 已授权新建 `test/route-liberation-r00`，master 保持 `d656f62a71d0ddaab834c310eaad1698527f84a9`。恢复准确 R15m 生产差异，修复 R12 observer 误入并新增真实图/分派正反契约。N6W9 生产提交 `97accf48571b43369a2ffb4c261e2faca689f6df`，Windows CI [46678764520](https://github.com/rampageX/FilmGrain/actions/runs/46678764520) PASS，完整 Artifact 15503577955 SHA256 `20f8355196f54902d65f4e87678042607b5f4a6d3cb258cb30a7cc4bd1c38b9a`；EXE SHA256 `63d23212d9b93420a29a0a84c6a9fed6d3659e1d49c10d522deaeee8b4e8b08c`。后续仅加 R13c UI 驱动和统一启动器，真实 MainForm/真实探测/原有 GPU 渲染器，隔离配置，不重复 R13c 编码。R15m 与 R13c GPU/UI NOT_RUN；通过 Windows 驱动编译与绑定检查后集中交付，唯一下一步为实机验收。

### N6W9 实机证据（2026-12-01）
- 最终测试提交 `348dec323c23aa9662eca23c3c4378e7af09d2cb`，Windows CI [46680717141](https://github.com/rampageX/FilmGrain/actions/runs/46680717141) PASS，Artifact 15503059563 SHA256 `139d7fb4e7f321aaa468fc2972961d22e6c6cd96089d6c8c197dca1ea076d8d8`；EXE `fb02ba9f2ecb50bf90d3589f1a0797a82dd019c83fe1b47dac64608a553f8d37`。用户返回 Results_RL_R15m_b18e0937cc23.zip SHA256 `04be460c1e1284cb514fd3f05a6678862bf75ca68e6d933e369dcb09eb876976`，CRC PASS。
- R13c UI/visual PASS；真实 MainForm、实际 HLG RTX 4080 GPU 预览、Hable→1280x720→1264x696→动态 Expand，9 次真实 seek；driver `42990ba99da0012cc273874d961291db4960f544d43260cde55fcccf31789118`，renderer `4b3376853e365d7b616150d5bd2beb9c7738e72e81ff7572bbe8ea212ad90d1d`。关闭 R13c，勿重测。
- R15m 生产进程 exit 0、实际图 PASS，真实 Hable→Resize/Crop→GPU Normalized LUT+Grade→10-bit libass→Vulkan Expand→CUDA HEVC Main10，BT.709 TV、1444x944、1504 帧及 1407 AAC 包；离线使用原始 probe/packet 证据通过修正后的完整 validate，PTS 误差 0、音频 payload 一致。原错误为 Python MIXED 和 SUB 分类遗漏 GRADE_HDR_SUB，同时导致几何、DG 和字幕通用命名判据错误。修正两处分类并增加实际最终 validator 正例及四个负例，本地 self-test 与 35 项 unittest PASS。无生产代码改动。成品 SHA256 `2d4672c444b3e7ca3738f33c79621b6b69af3e6196eba9cd7303ac035f33aed7` 已记录；visual NOT_RUN。唯一下一步：仅补观看既有成品，确认 0.5–2.5s/3.5–6.5s 两条字幕及画面，不重新编码、不复测 R13c。

### N6W9 结项（2026-12-01）
- 补观看 Results_RL_R15m_Visual_610c961f80b9.zip SHA256 `22534304bacff6b6513be4f899dc0b2498387a2c71909fc28d803f469da4e01d`，ZIP CRC PASS，原始结果 SHA256、成品 SHA256、实机 Commit 与前述证据一致；visual=PASS，encoding=NOT_RUN（未重新编码），r13c=NOT_RETESTED。R15m/R13c 关闭。R15a–m 共 37 条新生产路线已接受。
- 测试器修正提交 `cd41219d57b48740d10310ad0ef79581cf3bd7cc`，Windows CI [46683143761](https://github.com/rampageX/FilmGrain/actions/runs/46683143761) PASS，完整 Artifact 15506311156 SHA256 `7a739a2e9c22e93c6f1251c5b6513a84b45a9a2462e6714fe2e5ff7f9b054d75`，内部源码归档 GitCommit 与 EXE/driver CI proof、CRC 均一致。此 CI 构建 EXE `f411060c25d044ce1cec75e65c64643d609903b8075fe332d251d5bb832da4e8`，生产源码不变；实机证据仍绑定原 N6W9 EXE，不混淆哈希。
- R15n 初步 L0：NativeHevcCore 现有 s4ExpandGpuLutSubtitle 仅允许 expandHdrSdr 且无颗粒；原生 SDR 仍受该门槛限制。现有普通 Plate/DG 路线已在颗粒后烧字幕，S4 Plate 直通则无字幕边界，SDR G05d Expand 与 HDR Digital Expand 仍明确排斥字幕。比较 R15m 的 10-bit libass 下载/上传与现有 PlatePtsGuard、G05d ExpandPicture、HDR Digital P010 尾部、SharedOrdinaryTimelineCore；不能直接放开总门槛，否则可能丢字幕或改变 PTS。优先复用已验收顺序，保留原始范围/位深和输出时钟，禁止静默 CPU LUT 回退。下一步完成各路线实际生产图契约与测试分类正反例，确认真实字幕时机后集中交付。资源预算单 GPU 串行、优先已有短素材；不再复测 R15m/R13c。此记录为 L0 初查，不表示候选已实现。

### R15n K4T7 候选
- L0 对照已验收 R15m 的 10-bit libass 边界、R15c 的 PlatePtsGuard/独立 artwork 时钟、R15g 的 G05d GPU LUT→8-bit grain→P010 路线。新增原生有效 BT.709 TV SDR：GPU Normalized LUT 后字幕；GPU LUT+Plate 后字幕；GPU LUT+Digital Grain 后字幕。复用真实生产图，在最终 picture 后仅插入 hwdownload/P010→libass→P010/hwupload，随后原有 Vulkan exact Expand/CUDA；保持原有无字幕图，复用 SharedOrdinaryTimelineCore。原有 PC/HDR Preserve 组合准入不扩大。补真实生产契约（明确/unknown/unspecified 标签及场序，PC 反例）、分派、完整最终 Python validator 正/负例，单 SDR 素材及 Plate 串行三例。L2/GPU/视觉尚未执行，下一步以 Windows CI 实际结果为准。

- K4T7 Windows CI [46685790719](https://github.com/rampageX/FilmGrain/actions/runs/46685790719) 全部 PASS；候选生产/测试 Commit `d7ccef3de1f682343d632452ab723b50d0d3baa0`，完整 Artifact 15510700248 SHA256 `3b0f8daf59f6cacc625efcdedc79459cdb3c73480b21849504f51ec17fa877ee`，EXE SHA256 `efdeac64a5791c2c9e506a028d8f809f98e061747ddbb55f681dfbfa6b1dbcd9`，完整源码 SHA256 `d9b38930d08925accb269a65fb5f700a5916403f7c6f75ba3c7a33d5596811d0`。外/内 ZIP CRC、源码 Git archive Commit、九个变更 blob（按 Git LF 规范化）、EXE proof、脚本及 BOM 均一致。实际 CI 日志确认 R15n 真实生产图/时钟契约 PASS、35 项单测 PASS；下载完整源码再次运行同一 self-test/35 项 PASS。轻量交付 `FGS_RL_R15n_K4T7_Test.zip` SHA256 `eaf0b5dabb0c82e058dc4d3271fb8007ecbf1f3aaab541f0cea03ba7f107add4`，867789 bytes，17 files，无重复源码/预览组件；隔离 Python import/--help PASS。唯一下一步：一次真实 GPU 验收三例（GPU LUT、GPU LUT+Plate、GPU LUT+DG，均在字幕之后 Expand），实际 GPU/visual NOT_RUN；不重复 R15m/R13c。其它新准入组合未获独立 L3 证据，不整体标记 PASS。

### R15n K4T7 实机结项（2026-12-02）
- `Results_RL_R15n_6c16dd8ea522.zip` SHA256 `4820fcc5e38848960d9f455c2a5829c946d4037a79de39a5ff46898d4b730644`，CRC PASS，Commit/EXE 与上方 CI proof 一致。真实 T600，1080p H.264 25fps progressive TV SDR，原始 matrix 缺失、primaries/trc BT.709；源 SHA256 `2f42ec505a6983447da34743a451f8f3146916e219e4848b889e94791b84f068`。3/3 实际生产图、自动/视觉 PASS。三组均输出 1444×944 HEVC Main10 BT.709 TV、750 帧、1406 AAC 包，dup/drop=0、音频 payload 一致、最大相对 PTS 误差 0.333333 ms。实际编码速度 LUT 78.30、Plate 62.59、DG 44.78 FPS。Plate Ilford Delta 3200 Soft 24fps 强度80；DG55。输出 SHA256 依次 `c304a38adaa3a656889764fa6d62797d31a31624dad0ce66b3c12f3a7ebbd133` / `9fe7a4a829597e34d4bee81ba64ac1c1bf61c96a1281ff04e52e5184c61fd158` / `186b0df2b209364859cb6a5f4af238a886d6d06d4b8833ec5f42504ef89366dd`。R15a–n 共40条新生产路线已接受。
- R16 初步 L0：G04cLutCore.MediaEligible 固定 BT.709，SignalFor、NormalizedFilter、OutputColorArgs、DisplayRgbFilter 同样写死 BT.709；因此仅扩展 MediaEligible 会造成显式 BT.601 被重新打标签。现有 FilmBorderEncodingCore.ExpandSdr601ColorEligible/ExpandSourceSignal 与 BT.601 CPU LUT、纹理合成和预览已具备源域信号处理。优先研究独立 BT.601 GPU LUT 的真实输入/输出色彩域、RGB LUT 强度及 PC/TV 保留；先审查所有 G04c 调用者、合成 Grade 域保护和输出标签，再按独立受控图与 CPU 参考完成 L0–L2。尚未修改生产代码或证明新 GPU 路线；不扩大既有组合准入。

### R16a H6K3 candidate
- Narrow standalone HEVC GPU Normalized LUT eligibility to include existing effective BT.601 source domains. Keep BT.709-only shared Plate/FRUC/Digital/Grade eligibility unchanged. Preserve actual matrix, primaries, transfer, levels and SAR; display conversion only for preview.
- L0: reuse validated source signal and RGB LUT reference. Local FFmpeg generated short NTSC TV 8-bit and PAL PC 10-bit color-patch fixtures and four-frame CPU references with matching signal tags; no GPU claim. L1/L2 pending CI; L3 controlled real GPU encode, four-frame actual graph sample versus CPU reference, packet/SAR/tag checks and visual acceptance. No additional real source selection required. Patch 8-code screen and 50dB PSNR review are diagnostic only, not production admission thresholds.

- H6K3 Windows CI [46790325346](https://github.com/rampageX/FilmGrain/actions/runs/46790325346) PASS, production/test commit `418b1dcdd8c2e19f7e9aaa767db5322c8fae6242`; first CI 46790172467 failed only at test adapter IList.LastIndexOf compilation, corrected with concrete List. 35 runner unit tests, independent signal/fixture/patch tests, existing reflection contracts and R16a actual HEVC graph contracts PASS. Complete artifact 15560897788 SHA256 `2bd1e1c4fd3c6df5e94083a4a4f874336bbc69b94b6a395d4a3ff29884af4380`; EXE `3626d5d9c5976c6d6142cc53830448bea2bf5b939343817813013127b57df869`; full source `7a3c1158c45b08b08e89e0ceb83f5b26cd3b4c40fc4bc47ed77def062208de23`. Outer/inner ZIP CRC, archive commit, EXE proof, launcher/script equality, BOM and local extracted-source unit tests verified. Lightweight package 828188 bytes, SHA256 `1220cbde25966d84518e8da925dc3311a58fb2b8b1c25057b782d498a926a4e6`. L3 GPU/visual NOT_RUN. Next: one R16a test launch, automatic NTSC TV and PAL PC fixtures and CPU/GPU comparison; return single Results ZIP. No accepted R15 re-test.

### R16a H6K3 实机结项（2026-12-02）
- `Results_RL_R16a_9cf810a233f8.zip` SHA256 `21994e0d2e4f9d7a53e6b73ce469f4e4333042c6e9f37fc9d51eb492997fb9f2`，外/内 ZIP CRC PASS，Commit/EXE 与 CI proof 匹配。T600 实机，两组实际生产图 GPU_NORMALIZED_DIRECT，外层 visual PASS，均输出 HEVC Main10、100 帧、PTS 误差0。NTSC 720×480 TV 8-bit→10-bit，SMPTE170M 三标签、SAR 8:9、188 PCM 音频帧及音频包哈希保留；PAL 720×576 PC 10-bit，BT.470BG matrix/primaries、BT.709 transfer、SAR 16:15，无音轨。四帧 GPU/CPU参考平均 PSNR 51.698225/50.571298 dB，色块均值最大差均为1个10-bit code；输出 SHA256 `aca5ab77e2aae319c00d3aa7e86f01fbd96aa72bb0707e9e4a6ab12ee6d03a37` / `f41e20fd18121a2c487a680faf2700499f8459cdbd29d53042b49d9785d2a143`。关闭独立 LUT；预览显示转换有代码契约但本轮没有真实 UI 验收，不能计作新 UI PASS。
- 下一步 R16b L0：比较现有 BT.601 Plate/Expand 源域的实际合成及标签与独立 GPU LUT。单 GPU 串行，使用已验证的短色彩夹具，复用 CPU 参考，仅对必要的新混合路线集中实机验收。尚无 R16b 生产改动。

### R16b M7Q4 候选
- 基线 `b1c479cc009bef8c151e85949100ec92875f92c4` 仅文档领先已验收 R16a 生产提交；已重新核验 Artifact 15560897788 外/内 ZIP CRC、完整源码 GitCommit 和 SHA256、EXE CI proof。L0 发现 G04c 普通 Plate 与 BT.601 Expand 仍有独立准入限制；R16a NormalizedFilter/OutputColorArgs 已保留源域。复用普通 code-domain Plate blend、源域 BT.601 artwork 转换和 S4 独立时钟，不放宽共用 MediaEligible、FRUC、Grade、字幕或隔行混合路线。显式 GPU Expand 无合格图时仍报错，不降级；普通 Plate 原有非 canonical CPU 路线不被误标为直通。L1 加实际图和分派正/负例，L2 待 CI。L3 计划四个定向组合：NTSC TV 普通 LUT+Plate，PAL PC LUT+Expand，NTSC TV/PAL PC LUT+Plate+Expand。使用 R16a 已验证夹具（SHA256 匹配则复用，否则重新生成）、实际 Grain Plate，单 GPU 串行、代表例失败停止依赖用例，保存实际命令和完整 probe/packet evidence，逐例必要视觉。无需重测独立 LUT。唯一下一步：Windows CI 通过并核验产物后集中实机交付。

- M7Q4 L1/L2 PASS：[Windows CI 46792877184](https://github.com/rampageX/FilmGrain/actions/runs/46792877184)，候选提交 `8b46b3e02caacdf62f2074a5d23337d2f1dd1851`。前两次 CI 46792451181 / 46792654479 分别修正测试对实际 CUDA 尾部 setpts 的匹配及旧 BT.601 普通 LUT+Plate 禁入断言；均未追加生产代码修改。35 runner tests、实际生产图契约、历史回归和 Windows 打包 PASS。Artifact 15563080284 SHA256 `f09e902023acd4a1bb443e9fb36d3e8c0d2b772de4bde4f1e7621053bb4e73a2`；EXE `c473f577be89ffde5750ee4f0874cb6ba40b5012d8cc789629ddff75761927d6`；完整源码 `c3daa1156c7ca538c2f8951f4db7274a3ac8e5b8f1aad6390c4483c97d22c47b`。已实际下载并核对双层 CRC、源码 archive commit、EXE CI proof、脚本与源码一致性及编码；本地提取源码 35 tests 和独立 validator PASS，轻量包独立 validator PASS。轻量包 `FGS_RL_R16b_M7Q4_Test.zip` 874622 bytes SHA256 `a87fe31526499c183f062832752a1039c69e279587bde2ea142c382a4d0280be`。L3 GPU/visual NOT_RUN；唯一下一步执行 M7Q4 launcher，一次集中四组实机验收，返回 Results ZIP。R16a 不重测。

### R16b M7Q4 partial L3 / J8P6 resume
- `Results_RL_R16b_267d563b092f.zip` SHA256 `eee70b3e035ab97899ec50b62b909a181cecf65274548b72884e139fba814f99` CRC PASS，实机 EXE/Commit 与 M7Q4 CI proof 一致。PAL PC LUT+Expand 实际编码/自动/视觉 PASS：1080×884 HEVC Main10 BT.470BG matrix/primaries, BT.709 transfer, PC、SAR 1:1、100 帧、dup/drop=0、PTS 误差0、无音轨，成品 `eed4971d9506d2ea2e5b145e976a8a41296a71de81a96e60d3c9fa50014d430f`。NTSC 普通 Plate 实际准备图包含合法的 `hwupload=derive_device=cuda,setpts=PTS-STARTPTS+0/TB[vout]`，旧 observer 的 actual 判断仅放宽 Expand，抛异常在 FFmpeg 编码之前；非硬件失败。两个 Plate+Expand 依赖例 NOT_RUN。仅修改测试：所有三个 R16b route 的真实 SharedOrdinaryTimelineCore.Build zero/nonzero delay 正例及无 CUDA 尾部反例；actual 必须 copyts/itsoffset/passthrough。J8P6 续测使用原 M7Q4 EXE；验证原结果 CRC/hash、媒体、工具/素材/输出指纹并保留 PAL PC PASS，绝不重复播放或编码。仅执行未运行的三组。L2 修正待 CI。

- J8P6 Windows CI [46796096558](https://github.com/rampageX/FilmGrain/actions/runs/46796096558) 全部 PASS，测试提交 `cdb25823a3ce96b8e4e0a8f380e0436df726bf6c`；先前 46795864328 暴露 L1 直接调用 NativeHevcCore 而遗漏 SharedInputTimelineCore.Bind 外层绑定，现复用实际外层 binder。35 单测和全部真实图/历史契约通过。Artifact 15563213828 SHA256 `f3eeb831f0bfd27d468703601cab16857642248081425fc8b19d2cf1b3b1aa3a`，完整源码 `0f0fff5d3f1aad4983568fd5c273278567d71da8c5da3393a7aed94becc8fd8a`，CI 新构建 EXE `b82be3dd873c6452f0c5f59d92a2d53e45b08bf17b7bcd8086e2890ae22dc963`（不交付、不用于此次实机）。两层 CRC、Git archive Commit、EXE proof 均一致；逐文件比较确认无生产变化。原结果的媒体/包证据离线完整复验 PASS，续测错误 commit/EXE 指纹拒绝，本地模拟 Windows 文件指纹验证后证据复制 PASS；实际 Windows 文件尚需续测时核验。仅交付四份测试脚本 `FGS_RL_R16b_Resume_J8P6.zip`，57831 bytes SHA256 `ce1ffbcab8e353bdaea72250e5f53c29ba49d9a949e3a0420589dccc7a7de4ec`。解压到已有 M7Q4 测试目录覆盖两份脚本，保留原 EXE、CI proof 和原 Results ZIP/成品，运行 Resume_RL_R16b_J8P6.cmd。唯一下一步：三个未验收案例实机，PAL PC LUT+Expand 复用原 PASS，禁止重复播放/编码。

### R16b M7Q4 / J8P6 实机结项（2026-12-02）
- `Results_RL_R16b_deb34240bff5.zip` SHA256 `b4932465082ab9303f5f94b6360fa69d2e578f620d947fbcba70d4a3512bd9cb`，CRC PASS，原 M7Q4 Commit/EXE hash 与 CI proof 一致，J8P6 adapter SHA256 `32c54a0a4d9abf940a7f07da7e735b60e0bcd330a52a5b2a257ccc1b84f810d6` 与已交付补丁一致。原 PAL PC LUT+Expand 的实际日志及源/输出 probe、packet 文件逐字节等同上一轮，retained PASS，未重新编码。T600 Laptop GPU 616.92，全部四组实际 graph、自动/视觉 PASS。原始 R16a 两种 fixture SHA256 不变；LUT warm 75，Plate Ilford Delta 3200 Soft STR80。四组均 HEVC Main10、100 帧，dup/drop=0、原始色彩标签/范围保留，按原始 packet PTS 逐一核对完全一致；两组 NTSC 各188 PCM 音频包 data_hash 一致。普通 Plate 720×480 SAR 8:9；三组 Expand 1080×884 SAR 1:1。实际 graph 均 normalized LUT、CUDA upload、hevc_nvenc，无 lut3d；有 Plate 的三组命中 blend_vulkan，有 Expand 的三组各两个 overlay_vulkan。普通 Plate 79.90、保留 PAL LUT+Expand 83.16、NTSC Plate+Expand 52.14、PAL Plate+Expand 49.99 FPS。三个新成品 SHA256 `e2b274de851fd64bf3ffb052d0cc3bf5b9560e4180b873083f4277da3c5496f9` / `f222cce6d1798da15fb66f56eb39c42a382fec5210ccdc34e3ef2410ca9931a7` / `06423f9abeb6907d8d9af166e1e9d386c1e8c55b0ffcb915333a5d54a77dc25f`。R16b 关闭，不重测。
- R16c L0 初查：G05d Shader 已含 smpte170m/bt470bg 的 0.299/0.587/0.114 权重及 PC/TV span/black 参数；DefaultSignal 保留有效 BT.601 标签，但 LutEligible 仍使用 BT.709-only G04c.MediaEligible，CanExpandPicture 仍使用 ExpandSdrColorEligible。不能仅放宽公共 gate：必须检查实际 LUT 后 P010→8-bit→shader→P010 的色彩及输出标签、Expand source-domain artwork 和时钟，保留现有 FRUC/Grade/字幕等限制。单 GPU 串行，优先复用 R16a fixture 与已验收普通 DG 对照，仅对新图集中验收。尚未修改 R16c 生产代码。

### R16c 最终集中批次
- 用户要求 BT.601 收口后再发布新版并开新窗。一次集中验收八条普通/Expand GPU LUT + Digital Grain/字幕（含 Plate、DG 后字幕）以及真实 MainForm 四档 LUT GPU 预览；9 个定向编码样例及 UI，R16a/b 不重测。使用现有 G05d 8-bit shader 边界、R15n libass 和 R16b region/时钟，独立组串行，失败不静默回退。
- Color Grade：现有 GradeSignal SDR、OKLab/合成 LUT 模型按 BT.709 RGB，不能用 BT.601 标签直接套用；源域色彩模型及 UI/导出/像素参考需要单独设计。保留原路径，明确 Deferred，不视为 PASS。
- FRUC：现有 GPU LUT 尾部/校验固定 BT.709 TV，NV12 插帧中间域的 BT.601 PC/TV 像素及标签未经真实证据验证；保持原准入，Deferred，不标 PASS。无需因这两项未解限阻塞已验收版本，但发布前必须明确说明。
- 当前候选尚未 L2/L3；不得提前发布。

- R16c T9K6 L0–L2 PASS：生产/测试提交 `985c90e8cf06d426febc664761fa4665be0b707f`，[Windows CI 46798948263](https://github.com/rampageX/FilmGrain/actions/runs/46798948263) 全部成功。35 单测、R16c 独立 validator、R16b/c 真实生产图及实际外层时钟、真实 MainForm/UI 驱动绑定、完整历史反射回归通过。Artifact 15565174312 SHA256 `3ac72cc88f8eaf55bf7d4debf0f94ee640691a344c2964bdff3bd7bd5d1dba90`；源码 ZIP `e3532ba2a37b66fc6b3a14bbe06d2bbc867cd461d356dcee6cdb005eaa6ebab9`，归档 Commit 与生产提交一致；EXE `00a22593f0f2966214f8243292e838315e19e6067add23f62936cf6f911fb919`，UI 驱动 `dd3ebbd979932f2cf7ac0b2b13b80709f7d1bd66c1c3249c91692e1bd3ed925e`。实际下载核对双层 CRC、EXE/driver proof、源码与交付脚本内容及编码；轻量 ZIP 909270 bytes SHA256 `a94632947dc7a80df87f923c0ac91fdf7e2457cf745e607c046746b2611cbfa4`，本地独立 validator PASS。L3 GPU/Visual/UI 尚未执行。解压到已有独立 R16b 测试目录，运行 Start_RL_R16c_T9K6.cmd，返回一个 Results ZIP；不重复 R16a/b。Color Grade 与 FRUC 源域 GPU LUT 明确 Deferred，不视为 PASS。用户已要求通过后发布新版，验收完成前不得发布；新版发布后整理 TODO 并生成接力卡。

### R16c T9K6 partial L3 / Q4N8 resume
- `Results_RL_R16c_25f49d653f08.zip` SHA256 `a65ee9084f7fbb797ab9cb8e9eab105dab13088300e99d3f2cd8fb43053b6035` CRC PASS，EXE/Commit 对应原 T9K6 CI proof。6/9 编码自动及视觉 PASS：NTSC DG、PAL DG Expand、NTSC LUT subtitle Expand、PAL Plate subtitle Expand、NTSC/PAL DG subtitle Expand。全部 100 frames、dup/drop=0、PTS=0、有效源域标签及适用音频哈希保留。普通 LUT/Plate/DG subtitle 在真实生产编码前被旧 adapter `_SUB_` 判据错误拒绝；生产命名核心的 `subSuffix` 是 `_SUB`，没有后续 border 时位于 stem 末尾。真实四档 UI 首次 GPU Normalized render generation=1 position=2 成功，未观察到第二个位置，不记视觉 PASS。
- Q4N8 仅修改测试器：统一 terminal `_SUB` / `_SUB_` token 判据，L1 直接检查真实生产注册输出、缺失及伪 token 反例，Python 同步正反例。UI 自动在首帧人工 Yes 后通过实际 Time 文本框与 Render 按钮切换位置，第二次真实四档渲染后确认 Yes/No；无需手动拖动或关闭。续测验证原 ZIP/EXE/素材/依赖/实际成品及 GPU 驱动指纹，保留六组 PASS，仅执行三组未编码及 UI。原 T9K6 EXE 不变，UI driver 独立 CI proof；暂不发布。L2 修正待 CI。
