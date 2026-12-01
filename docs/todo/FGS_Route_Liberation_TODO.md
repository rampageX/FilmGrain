# FGS Route Liberation · 处理路线解限专项

- 状态：RL-R03 L0 审查中；RL-R01/R02 代表性验收阶段完成，保留未验证组合；RL-R00 普通 HEVC 实机调用已验证，通用缓存及完整路线覆盖仍待后续。47 项为待审查事项，不等于 47 个已证实的 Bug。
- 基线：FilmGrain Studio v5.1.11，master，`d70dbeace933baa295cf251b2b0480fca7a9df1f`。
- 来源：v5.1.11 完整源码、G09 结项记录、随后全模块准入审计 A01–E06。
- 独立专项：使用 RL-R00–RL-R05，避免与既有 R01–R08 历史专项编号冲突。
- 原则：最小改动、保留现有稳定路线、GUI/CLI 共用生产执行核心、默认硬编，不静默降位深、改范围、转 SDR 或转软编。不要求每项单独实机验收。
- 目标：5 个整改工作包，先做一个复用测试框架；尽量将用户参与集中在 5–8 轮，实际轮数以验收证据为准。不是 GPU 调用次数的承诺，也不是硬性放行上限。
- 开工前读取最新版 AGENTS.md、Deep Dig 结项总卡及本文件，核对当前 master/完整工作源码；若源码连续性不明，停止实施并索要最新完整包。
- 未经明确授权不创建分支、PR、触发 CI 或发布。每次完成阶段及时更新本卡，测试包、完整源码及构建证明同步。

## 1. 统一验证与资源预算（适用于全部阶段）

| 层级 | 内容 | 执行环境 | 放行要求 |
| --- | --- | --- | --- |
| L0 | 核对限制位置、上游实际接口、已验证路线、处理顺序及真实风险 | 开发侧 | 区分必要约束、无效门槛、未实现组合及误导提示；无证据不删除 |
| L1 | 调用正式准入/图生成核心，验证参数、分支、元数据、GUI/CLI 一致性及异常 | 开发侧/CI | 新旧契约与负例均通过；模拟能力不得冒充 GPU 实测 |
| L2 | Windows 编译、静态契约、脚本编码、路径、日志、清理及取消等可模拟部分 | Windows CI | 失败不得交用户；正式 runner 和既有 CI 结构不随意改动 |
| L3 | 真实 GPU 单文件短片、必要组合、画面与实际路线验收 | 用户 4080 | 先粗测，满足门槛后才运行剩余用例；人工视觉门槛不能被自动跳过 |

### 1.1 测试选择

- 按共享处理图、实际代码变更和风险分组，不按审计编号逐个发包。约束组合采用 pairwise 加明确高风险组合，不构造全参数笛卡尔积。不可实现的组合标记 BLOCKED/DEFERRED，不能用 SKIP 算通过。
- 先复用 AGENTS 固定素材和既有有效证据；只在差异真正影响输出或性能时重新运行基线。缓存以生产执行文件/相关代码与测试方案指纹、依赖构建、GPU/驱动、输入与 LUT/Plate 等资产内容指纹、参数/色彩/时间轴为依据；不能仅凭版本号复用。来源不清或受改动影响则失效。缓存不写入生产配置。
- 基线和候选使用相同源文件、截取区间、配置、依赖及对照目标。禁用跨任务混用输出。逐项区分字节级等价（要求包/解码哈希一致）和允许数值差异（先定义容差及视觉验收条件）；不把 PSNR 单值当作画质/色彩正确性证明。
- 新路线先输出预判、限制原因、实际命令和预计用时/磁盘预算（无法估算则标未知）；预判失败时不启动编码。首个短片必须实际命中新路线且自动校验通过；涉及主观画质、色彩、边框等，需用户确认首个 A/B 再扩矩阵。纯客观检查通过可在同一批次自动继续；异常停止当前工作包。无需用户反复手点所有组合。
- 机器可判定：进程退出、帧数、PTS/DTS/时长、位深、格式、色彩标签、音频/字幕/章节保留、音画时间轴一致性、必要时解码哈希及临时文件清理。标签只能证明信令，不能证明实际颜色；画质、主观颗粒、边框、真实音画同步仍按风险安排人工观察。
- 性能仅对有明确收益假设的路线做 A/B；默认先一对，差异在噪声内不扩大矩阵，只有可能改变决策才交错复测。G08 保持自动 Surfaces/Delay，不重复参数扫掠。

### 1.2 资源与安全策略（测试工具专用，非生产运行时限制）

- 功能默认 1080p、5–10 秒；只有 4K 特有问题/性能/SFE/实际尺寸衔接才选 2160p，优先 8–12 秒，时间轴/尾帧/取消等用能覆盖实际风险的最短素材。短片不足时说明理由再扩大。
- GPU 重负载串行：同一时刻只允许一个编码/预览/解码重负载测试；必要的管道内多个进程视为同一个任务。后台预检、解码校验不与性能测试争资源。轻量 CPU 契约可限并发（默认最多 4 个且不超过可用逻辑核数），重 CPU 视频处理串行。性能采样期间不运行并行 CPU 契约。
- 用户取消温控要求；保留 GPU 单任务、CPU 轻量并发、超时和取消保护。不增加温度探测或调度依赖。
- 一键运行，可取消；取消后退出子进程、清理本轮拥有的临时文件、保留日志与用户原文件。测试目录隔离，禁止通配删除源目录内容；中断/失败也尽可能生成 Results ZIP。测试失败不自动降级到软编。
- 不重复执行 4080/T600 两套矩阵。T600 仅用于有独立硬件价值的定向测试（真实能力差异），不为普通逻辑测试再跑一遍。
- 默认不要求用户安装新 SDK、Python 或 Visual Studio Build Tools；沿用已有路径和工具，依赖不足才报告。仅在明确缺少本轮必要资产时提示选择，不全盘扫描，不重复询问。

## 2. RL-R00 · 统一测试框架（首先实施）

状态：TODO；不改生产编码行为，不接入新的快速路线。

- [ ] 审查并复用 `dotnet/BuildTools/Test_G02c_FrucPlate.ps1`、`Test_G04c_GpuLut.ps1`、`Test_G05d_DigitalGrain.ps1`、`Test_G06c_HdrGpuDirect.ps1` 等已有反射/契约工具，以及 `Legacy/Utils/FGS_Benchmark.ps1` 的可用资产定位、日志与结果逻辑；旧版 Benchmark 不直接当作当前生产核心的验收依据。
- [ ] 确认现行 GUI/CLI 入口、生产请求构造、图生成和执行边界。优先复用正式 CLI 或已有契约接口，必要时最小测试适配器调用同一核心；禁止复制一套测试专用编码图或把模拟成功当作真实运行成功。
- [ ] 建立稳定测试入口和版本化 case manifest（case_id、来源审查编号、输入类别、参数、预期路线、禁止变化、依赖、验收类型、耗时/资源预算、先决用例）。支持 plan-only、基线/候选、单例、失败重测、按工作包批量运行。
- [ ] 统一自动定位、隔离工作目录、进程树取消、日志/结果 ZIP、缓存指纹及失效策略。BAT/CMD/VBS 无 BOM、PS1 UTF-8 BOM 且禁止中文弯引号；所有路径用安全参数传递，防止 CMD 特殊字符和 PowerShell 列表被包装成 PSObject。
- [ ] 统一结果状态：PASS、FAIL、BLOCKED、DEFERRED、NOT_RUN；分别记录 static/CI/GPU/visual 证据。结果中记录预判与实际图、工具/驱动/EXE 指纹、日志、自动校验、未执行理由、可选 A/B 样本及耗时采样。
- [ ] 接入轻量 CPU 并发限制、GPU 单任务、超时和取消保护。模拟正常/进程异常退出/超时/取消/路径异常。
- [ ] 先在 L0–L2 验证；本阶段优先不消耗用户 GPU，首个真实短片 smoke 合并到 RL-R01 首测。若真实调用仍未验证，明确标明，不声称框架已经 GPU 验收。

验收门槛：Windows 编译/现有契约通过；plan-only 不启动 GPU 编码；模拟运行验证失败停止、缓存失效、取消及完整 Results ZIP；真实调用首测在 RL-R01 完成。交付框架完整源码与说明，用户只需双击入口及回传结果。

## 3. RL-R01 · 历史准入解限（10 项）

状态：TODO；依赖 RL-R00 的 L0–L2 验收。

| ID | 审查事项 | 处理及验收重点 |
| --- | --- | --- |
| A01 | G04/G06 固定 RTX 4080 | 改真实能力判断；模拟 4080/T600/其他 NVIDIA、能力不足的负例 |
| A02 | GPU LUT 仅 BT.709 TV | 先确定写死色彩的转换位置；验证 PC/BT.601 数值及标签，无法等价则保留明确限制 |
| A03 | LUT 缺失 range/matrix 拒绝 | 沿用现有识别，未知标签不额外强制补写；核对实际图及像素 |
| A04 | G04/G06 非 1:1 SAR | 验证显示比例、缩放及输出 SAR，解限有证据的路线 |
| A05 | 源格式白名单 | 按实际转换后的帧格式/互操作能力判断，保留真实不支持格式 |
| A06 | Plate 与 LUT 共用过严准入 | 优先解耦；无 LUT 时不得继承 LUT 色彩限制 |
| A07 | G06 限 Limited BT.2020 10bit 420 | 核对 Vulkan 转换、保留 HDR 与 HDR→SDR 的真实边界；与 RL-R02 共用色彩测试 |
| C07 | NVEncC AI 最低版本判断 | 检查功能检测能否替代，保留必要兼容要求及 #813 修复基线 |
| E04 | LUT 强度预览继承旧门槛 | 与同一能力及色彩逻辑保持一致 |
| E05 | UI 直通预判与实际执行不一致 | 复用生产判定；包括混合强度等条件，预测与实际日志分别记录 |

先做 A06/E05/A01 的真实代码核查，优先无 LUT Plate；再进入色彩相关变更。固定 1080p SDR 短片首测：原本被排除的 PC/未知标签 Plate；确认提示及实际图，检查画面、色彩、SAR、音频。后续合并少量 LUT/HDR 代表例及 4K 必要性能对照。预计 1–2 轮；A02/A07 的共同色彩证据可与 RL-R02 共用，禁止重复测试。

## 4. RL-R02 · 色彩兼容性及输出语义（9 项）

状态：代表性验收阶段完成（R02m J6P9）；C04 L1/L2/UI PASS；B01、B07、C02 已有 L3 编码证据（PC PQ 视觉待补）；R02g Q5L8 B02 普通 PC/TV HDR Overlay L1/L2 PASS (46274420236)，PC PQ 动态 Overlay L3/视觉 PASS，HLG 实机待验。B03 R02j H8N4 L3/视觉/音画同步 PASS；E01 R02j L1/L2 PASS、边框入口恢复；C03 R02k T4M7 12-bit TV PQ GPU16 L3/视觉/音画同步 PASS；E02 R02m J6P9 两组明确 BT.601 UI/视觉 PASS，缺失标签初帧/seek PASS。依赖 RL-R01 准入与色彩契约。

| ID | 审查事项 | 处理及验收重点 |
| --- | --- | --- |
| B01 | HDR→SDR 禁止边框 | 验证转换/边框顺序及输出 SDR |
| B02 | HDR 边框限制 Limited BT.2020 | R02g 普通 PC/TV PQ/HLG Overlay L1/L2 PASS；PC PQ 动态 L3/视觉 PASS；HLG 实机及客观电平待验；外扩/颗粒/插帧组合不扩大 |
| B03 | SDR AI + 边框限制 BT.709 TV | M6T4 producer 灰阶客观 PASS；R02j PC 8-bit AI 普通动态 Overlay L3 编码/视觉/音画同步 PASS |
| B07 | 外扩边框限制 PC/BT.601 | 验证边框合成、色彩与几何不变 |
| C02 | NVEncC HDR AI 输入限制 | 核查实际 SDK/工具格式，PC HDR 可行性，不擅自改变算法 |
| C03 | OpenSVPFlow 高位深 HDR 限制 | R02k 12-bit PC/TV PQ/HLG 输入、GPU16/CPU10、Main10 输出 L1/L2 PASS；12-bit TV PQ GPU16 L3/视觉/音画同步 PASS |
| C04 | 显式 PRESERVE 被改为 SDR | L1/L2 PASS；R02m H264 PRESERVE 红色错误、AUTO 橙色 HDR→SDR UI PASS；无需编码 |
| E01 | 高级 GPU 预览 PC SDR | R02j 8/10-bit PC BT.709 普通预览及边框设置 L1/L2 PASS；8-bit PC 边框设置入口恢复；R02m 10-bit PC BT.709 高级预览初帧/seek/色彩/电平 PASS |
| E02 | 高级 GPU 预览拒绝 BT.601/未知标签 | R02m J6P9 L1/L2 PASS；BT470BG/BT470M/BT470M 与 SMPTE170M 三项标签组合实机 UI/视觉 PASS；缺失原色/传输标签实机初帧及 seek PASS，独立视觉未明示 |

共享色彩契约优先，避免把各图硬拼成一张。用 SDR PC/TV、BT.601/709、未知标签及必要 PQ/HLG 小样覆盖。先选 C04 的失败语义（可在 L1/L2 验证）及一个真实边框/预览代表例；主观色彩检查通过才扩展。预计 1–2 轮。

## 5. RL-R03 · GPU 组合流水线扩展（16 项）

状态：L0 审查中；RL-R01/R02 代表性验收完成，按底层互操作分组，不强制新算法。

| ID | 审查事项 | 处理及验收重点 |
| --- | --- | --- |
| A08 | G04/G06 排除 AUTO FPS/Resize/Crop/调色等 | 保留顺序、几何、时间轴，按共享图扩展 |
| A09 | G02/G03c FRUC + Plate 组合限制 | 复用已验收 FRUC 图及双端直通 |
| A10 | Digital Grain 仅普通 SDR HEVC | HDR/AV1/H.264 按真实格式及画质支持分别核查 |
| A11 | Digital Grain + LUT/调色/插帧/字幕/边框/硬解 | 按顺序及共享 GPU 图扩展 |
| A12 | 额外像素颗粒混合强度门槛 | 已核实不适用：`PixelGrainStrengthCore.Read` 固定返回100，历史选项已退役；不新增限制，不安排实机测试 |
| A13 | GPU LUT 单独使用仍下载 | **PASS / K8V3**：独立 GPU Normalized LUT Vulkan→CUDA→NVENC，TV/PC/缺标签实机通过 |
| A14 | HDR→SDR 算法路线差异 | 先复核 Mobius 等实际实现及原审计结论；已有 Vulkan 实现则直接关闭该项，不重复开发 |
| B04 | 插帧边框与 Resize/LUT/调色/字幕组合 | 保留 S4 合成顺序及显示几何 |
| B05 | 外扩边框禁止插帧 | 验证插帧与外扩尺寸顺序 |
| B06 | 外扩边框禁止隔行 | 反交错后按实际逐行图验证 |
| B08 | 外扩 + HDR/Resize/Crop 限颗粒/字幕 | 高风险几何与格式定向用例 |
| C01 | NVEncC 高位深 SDR 插帧 | 核查工具/模型实际位深支持，禁止不经确认降位深 |
| C05 | NVEncC HDR AI + FGSIM | 不强行提前启用已 Deferred 的 FGSIM；可延期 |
| C08 | 独立 TrueHDR AI 部分 SDR 先降 8bit | 研究真实支持，不改变现有已验收算法顺序 |
| C09 | NVEncC 插帧软件解码 | 研究实际 NVDEC 衔接及同步 |
| E06 | S4/NVEncC 等硬解请求被改软解 | 区分真实硬件/格式限制与历史退化，保留日志 |

优先选择 A13、A08/A09/A11 中复用收益明确的路线，其他项按实际风险筛选。采用一张常用组合图首测，再按不同衔接补最小集合；4K 仅验证实际吞吐收益。G07 跨进程 GPU IPC 不重启，不擅自修改 FFmpeg/NVEncC；FGSIM 仍可延期。预计 1–2 轮是目标，不以轮数为由接入未经验证的复杂组合。

## 6. RL-R04 · AV1 专项解限（11 项）

状态：TODO；依赖相关色彩/时间轴契约，优先减少不必要的中间文件。

| ID | 审查事项 | 处理及验收重点 |
| --- | --- | --- |
| B09 | AV1 边框禁用 | 核对既有 TODO、AV1 Film Grain 语义和实际依赖，不盲目放开 |
| C06 | 源 AV1 颗粒替换 + NVEncC 插帧 | 核对源颗粒抑制，避免重复合成 |
| D01 | AV1 直接封装依赖 MOV 时间表 | MKV/其他容器实际时间轴，不删除保护 |
| D02 | AV1 直接封装排除 HDR/颗粒/后处理 | 按输出语义及实际图分类验证 |
| D03 | AV1 FRUC 直通排除复杂组合 | 优先避免 FFV1；保留帧数/PTS |
| D04 | HDR→SDR + 插帧 + 颗粒 FFV1 中间文件 | 核对能否复用管道，避免 #813 回归 |
| D05 | AV1 不重编码颗粒替换限定 MP4 | 验证容器、时基、颗粒表对应帧 |
| D06 | AV1 HDR 普通优化限制源格式/场序 | 核对真实转换及 HDR 元数据 |
| D07 | 颗粒烘焙硬解位深组合限制 | 按 GPU 格式转换能力及画面验证 |
| D08 | SVT-AV1-HDR 独立构建与 FRUC 不共图 | 若当前依赖不支持则 Deferred，不引入新软编路线 |
| E03 | AV1 不重编码颗粒替换无高级 GPU 预览 | 独立研究预览语义，不影响正确的最终输出 |

先以一个 AV1 短片验证容器/时间轴和颗粒语义，再选择必要的 VFR、HDR、音频偏移、尾帧、取消及中间文件组合。实际 SVT 测试只在相关依赖及用户选择允许时执行，不新增默认软编。预计 1 轮；真实未实现能力延期。

## 7. RL-R05 · 清理、综合审计与发布（1 项 + 回归）

状态：TODO；依赖前序包均有明确终态。

- [ ] B10：审查 S4 实验 FFmpeg 环境变量覆盖；仅在确认不属于仍需保留的显式调试接口时清理，核对实际选用构建。
- [ ] 逐项核验 A01–E06 的状态、代码位置、必要限制理由和证据链接；每项必须有 PASS / 保留必要约束 / DEFERRED / 原审计不成立等明确结论，不能用整体编码成功代替。
- [ ] 仅回归受本轮改动影响的已验收 G02/G03c/G04/G05/G06/S4、普通 SDR/HDR/AV1 等生产路线；必要时验证 GUI/CLI 一致性、用户显式选择、特殊字符/中文、取消与临时文件清理。
- [ ] 更新 README 当前行为、独立 CHANGELOG、AGENTS 及本任务卡；完整记录未放开原因，不承诺全组合支持。
- [ ] 用户确认最终源码及 EXE 后按正式 Windows runner 发布规范处理；获授权后清理已合并 test/* 与已发布 release/*，恢复干净发布文件名。

预计 1 轮综合实机验收；有有效证据的项目不重跑。

## 8. 进度与交接

| 工作包 | 审查编号数量 | 当前状态 | 用户实机安排 |
| --- | ---: | --- | --- |
| RL-R00 | 0（基础框架） | L1/L2 + 普通 HEVC L3 通过；通用缓存待完善 | 原则上合并至 R01 |
| RL-R01 | 10 | R01a/R01b PASS；R01c 4080 客观 PASS；R01d PC 独立 LUT PASS；R01e 未标注 SDR LUT PASS；R01f 非方形 SAR/yuvj420p 独立 LUT PASS；R01g PC LUT+Plate PASS；R01h HDR PC PQ 8bit SAR L1/L2/L3/visual PASS；R01i C07/E04/E05 L1/L2/UI PASS；R01j 帧率状态修复 L1/L2/UI PASS；其他 GPU 实测延期 | 1–2 轮 |
| RL-R02 | 9 | C04 L1/L2/UI PASS；B01/B07/C02 已有 L3 编码证据，PC PQ 视觉待补；B02 普通 Overlay R02g L1/L2 PASS，PC PQ 动态 L3/视觉 PASS；B03 R02j L3/视觉/音画同步 PASS；E01 R02j L1/L2 + R02m UI/视觉 PASS；C03 R02k 12-bit TV PQ GPU16 L3/视觉/音画同步 PASS；E02 R02m 两组明确 BT.601 UI/视觉 PASS，缺失标签初帧/seek PASS | 先单文件粗测，再决定矩阵 |
| RL-R03 | 16 | L0 审查中 | 1–2 轮 |
| RL-R04 | 11 | TODO | 1 轮 |
| RL-R05 | 1 + 回归 | TODO | 1 轮 |
| 合计 | 47 | 已立项 | 5–8 轮目标 |

每次交接记录：基线 Commit/EXE 指纹；已完成编号及证据；仍保留的限制及理由；新增/修改测试资产；已消耗实机轮次；当前唯一下一步；用户需要提供的具体文件。所有变化以实际源码审查为准，不能把本表待审查描述当作既定事实。

### 本次立项记录

- 2026-11-29：由 G09 后全模块准入审计建立本任务表。G07/G08/FGSIM/G03b 等既有 Deferred 结论不因本专项自动重开。新建 AGENTS 补充规则，待授权并入仓库。此阶段无生产代码变动，无 GPU 实机测试，无 GitHub 写操作。

### RL-R00a · 基础入口候选（2026-11-29）

- 基线 master 已核实为 `d70dbeace933baa295cf251b2b0480fca7a9df1f`；授权范围仅 test/route-liberation-r00 与 Windows CI，不创建 PR，不发布。
- 已复用 G02c/G04c/G05d/G06c 四个现有生产核心反射契约，新增版本化 manifest、plan-only、按 case/work-package 筛选、失败重测、有限 CPU 并发、进程超时/取消、独立日志及 Results ZIP，记录 EXE/脚本/runner/manifest 指纹。暂不复用缓存，避免把无效结果当证据。
- 温控策略仅纯逻辑模拟（80/70/85、连续3次、5分钟上限、遥测丢失阻断），尚未接真实 NVIDIA 遥测或 GPU 调度，不是已生效的显卡保护。
- L1/L2 Windows CI 待结果；没有修改生产编码代码。R00a 不是 RL-R00 结项。R00b 尚需生产准备/执行适配器、实际资产/依赖定位、运行时校验、视觉门槛、缓存失效及一键实机入口；真实 GPU 首测仍合并至 RL-R01。用户实机轮数 0。

### RL-R00b · 执行适配器候选（2026-11-29）

- R00a commit `48269117d55f3ea895b2e03c68e4af944b6b6712`，Windows run 46243815375 成功，4 Python tests + 4 套既有契约通过，GPU/visual NOT_RUN。
- 用户明确取消温控；从 AGENTS、任务表、runner、manifest 和测试删除该机制。不改变既有生产硬件能力探测。
- 新增测试专用 C# 反射适配器，调用生产媒体探测、硬件探测、环境生成、执行准备、执行核心；独立 Python 单样本驱动，隔离源副本、输出与配置，Stable 自动定位，独立输出检查及失败结果打包。仅允许显式启动单个短 1080p SDR 测试样本；不将该范围限制加入生产代码。
- Windows CI 待验证适配器绑定及单元测试；真实 GPU 执行、资产自动选择、完整 packet/timeline 检查、pairwise 批次、证据缓存、失败重测实机入口仍待 R00 后续实现或随 R01 首测补齐。不可宣称 R00 全部结项。用户 GPU 实机轮数仍为 0。

### RL-R00c · 验收执行器候选

- R00b `709ebff3f0a5ab731f23184f077101fae805c72d` Windows CI 46244638647 通过，包括生产适配器绑定与既有契约；不等于真实执行通过。
- 新增顺序 runtime manifest 执行器，第一例失败即停止派发，基线/候选独立标记，失败日志统一 ZIP；新增实际图与预判匹配、相对 packet PTS/DTS 顺序、音频 packet SHA256、输出 SHA256 检查及相应单元测试。只检查普通 HEVC SDR 单文件，不泛化到插帧/HDR/容器转换。严格时间轴检查出现合法封装差异时保留诊断，不自动改生产逻辑。
- Windows CI 待通过。GPU 结果缓存仍禁用，缺乏可靠运行时身份前不重用；素材自动定位、一键实机入口与实际 GPU smoke 合并 R01 首测。用户实机轮数 0；生产源码未改。

### RL-R01a · 首批候选（A06 部分、E05 部分）

- R00c `19330bcfa5ccc104a8bee886399cb3858d507a03` Windows run 46245231251 通过。框架 L1/L2 已通过，真实 GPU、缓存等未完成事项继续单独记录。沿用已授权 test/route-liberation-r00 分支，不新增分支、PR 或正式发布。
- A06：仅无 LUT 的普通 SDR Plate，独立于 Normalized LUT 的色彩门槛；原 Plate 图及其色彩处理不变，仅替换 Vulkan->CPU 末端为 CUDA。保持已验证 4080、P010-compatible 源格式、SAR、几何与组合保护。LUT 同时使用仍沿用旧门槛。明确未知标签的原常规图可能本来就补 BT.709 TV；本轮不改变其行为。A01/A02/A03(LUT)/A04/A05/A07 待后续。
- E05 部分：Plate UI 使用独立 transport predicate，实际执行日志仍为最终证据。
- 新增真实 NativeHevcCore 计划对比契约，PC/未知标签无 LUT 下只允许替换末端，禁止改变原 blend；负例保留。CI 待验收。
- R01a 实机入口：仅选一个 <=12 秒 1080p SDR PC/未标注样本与 1080p Plate，使用原 v5.1.11 EXE 与候选 EXE 顺序执行，基线失败自动停止；返回 Results_RL_Batch ZIP，输出视频留本地供人工比较。工具自动定位已知 Python、FFmpeg、基线路径，缺少资产才选择。首次真实 GPU 适配器也在此轮验证，若适配器/封装校验失败不据此宣称生产回归。GPU cache 继续关闭。用户实机轮次 0，当前未验收。

### RL-R01a 修正记录

- Windows run 46246119497 编译、runner、适配器通过，但 G04c 新增契约失败：Partial pixel blend admitted。下载结果包核对。重新读取生产 `PixelGrainStrengthCore.Read`，确认相对像素颗粒强度早已退役，始终返回100；旧保存值不会改变处理图。A12 审查项标为 Not applicable（已退役），E05 不再以该项为预判缺口。撤销多余检查，契约反而保证旧值不影响现有生产图。原先审计判断错误；不改真实 Plate strength。
- A06 独立普通 Plate transport 变更仍保留。重新触发 CI，尚未通过实机。

### RL-R01a 首次实机与 F8P3 修正

- Windows CI 46246292355 通过，用户首轮 BASE 真实编码通过：1080p SDR PC H264、yuvj420p、30 FPS、10 秒、300 帧，HEVC Main10 PC BT.709，PTS 最大误差 0.333 ms；源无音频，音频校验不适用。候选仅在硬件探测之后被 plan gate 拦截，正式编码未执行。A05 的历史格式白名单遗漏 yuvj420p，非 CUDA 执行失败。只在纯 Plate transport 增补 yuvj420p，不改 LUT、其他格式或 GPU/SAR 门槛。扩充实际生产图契约及负例。
- 候选重测使用既有 BASE 证据，读取用户本地上次结果 ZIP，核验原版 EXE 指纹、源/Plate/FFmpeg/FFprobe SHA256、旧结果；只执行一例新候选。GPU/驱动身份在新日志对照，不开启通用缓存。旧 BASE 视频留本地供视觉比较。用户实机轮次 1，候选未验收。

### RL-R01a F8P3 验收（2026-11-29）

- CI 46246958443 / commit `1560bf9d41fde54179b524359b8a9a0f02d71496`；基线结果 `Results_RL_Batch_72b1d022db4d.zip`，候选 `Results_RL_Batch_ebdf7a583d59.zip`。同源、Plate、FFmpeg/FFprobe SHA256；RTX 4080 / 617.14。候选 EXE SHA256 `0a5062c2c525e72da32b150073f5ce51e6c831a69e3fdb1720b2507c1983cf23`。实际 Vulkan->CUDA，HEVC Main10 PC BT.709、300帧、PTS 0.333 ms；200 -> 241.35 FPS。用户肉眼确认画面无异常。A06 的 PC SDR 纯 Plate、A05 的 yuvj420p 子项 PASS；无音频，未验证音频 payload；R00 真实执行适配器普通 HEVC PASS。此前相同素材不得重跑。E05 UI 仍待专门观察；A05 其他格式等仍待审查。

### RL-R01b 候选（A04 部分，A06/A03 补证）

- 仅纯 Plate transport 移除 SAR 1:1 条件；原处理图不变，LUT/HDR 的 SAR 门槛保留。CI 图契约扩大至 4:3，输出验收新增显式 SAR 比对。合并一条 6 秒合成源（1920x1080 H.264、SAR 4:3、色彩矩阵/原色/传输未标注、PCM音频），原 v5.1.11 与候选 A/B，验证未标注源的既有输出语义、几何和音频 payload/PTS。自动生成素材，自动使用已知 Plate；不重复 PC 测试。Windows CI 待结果；未宣称 A04 或 A06 全部通过。

### RL-R01b H3M8 验收（2026-11-29）

- Windows CI 46247785068 / commit `039226141f7f56db4a76c0081add1b711c787d7f`；候选 EXE SHA256 `0e21e1b2857391d296c48b8aa1c8b179108b25f2a646f91bd0d96a2c074ca47f`。实机 Results_RL_Batch_8c4bf490bfdc.zip：BASE EXISTING / CANDIDATE VULKAN_CUDA_DIRECT；同源、同 Plate、同 FFmpeg/FFprobe，格式/帧数、SAR、色彩标签、时长、音频 Packet SHA256、相对 PTS 误差 0 ms 全部通过。用户确认 BASE/CANDIDATE 视觉无异常，补录人工 PASS。A04/A06 纯 Plate 子项 PASS；其他 LUT/HDR 限制不变。无需重跑基线。

### RL-R01c M7Q2 候选（A01）

- 现有 NativeHardwareProbe 的 HEVC Main10 与 Vulkan 探测分别验证编码和 P010 Vulkan 上传/缩放/下载，不能证明 CUDA 互操作；G02c/G05d 现有 NVIDIA 型号宽松条件不构成独立能力证据。复用原设备选择、P010 处理、双 Vulkan 标志和 CUDA/NVENC 尾链，新增一项 2 帧实际 HEVC Main10 probe，保留原探测及已验收 G02c/G05d 准入，不调整它们的处理图。
- 新能力进入现有 Native cache 签名（旧缓存自动失效一次），G04/G06 普通分支与现有 GUI 共用 predicate，探测失败/未知保持原硬编路线；已证明不具备 HEVC 或不匹配 NVIDIA 设备不放行。源格式、LUT 色彩、HDR、几何、组合等约束不变。CI 模拟 4080/T600/3060 正反例与实际 Plate 生产图，不计为 GPU 验收。
- Windows CI 待验收；T600 只做 candidate 单文件 6 秒粗测，不跑 BASE 或 4080 已通过素材。先看 Plate 强度下的 GPU 直通提示（尺寸已识别），实际 probe/生产日志与输出检查为准；失败停止。通用 GPU 测试缓存仍关闭。A01 未结项。

### RL-R01c M7Q2 实机拦截及 N4V8 修正（2026-11-29）

- CI 46249571632 / commit `35ed01dfbb260648a109cd6a02264a3e390b27ab` L1/L2 PASS。T600 当前不可实测，改为 RTX 4080 回归。`Results_RL_Batch_074db34b3887.zip`，EXE SHA256 `80f0830b1be7a207115555a9e5efe7f9a33869a63555e5c610b670be4c39cda3`，RTX 4080 / 617.14。普通 HEVC Main10、Vulkan P010 和 Blend 探测均 PASS；新增 P010 CUDA HEVC 探测输出 64x64，NVENC InitializeEncoder 明确拒绝低于最小尺寸（invalid param 8）。计划拒绝直通，正式编码 NOT_RUN；不能据此判定硬件互操作不支持。
- 修正只涉及探测输入 1280x720、输出 640x360（既有 Main10 探测已验证尺寸）、保留两帧及原直通尾链，更新 NativeProbeContract 至 v4 避免复用假阴性缓存；同步图契约。候选 N4V8，4080 仅重跑一例 candidate；非 4080 仅有 CI 模拟准入证据，不标为实机 PASS。未更改生产路线或其他门槛。

### RL-R01c N4V8 客观验收（2026-11-29）

- Windows CI 46250167237 / commit `7ccaca10099b0bffb30ea620ae0c5e7031353a72` L1/L2 PASS；`Results_RL_Batch_c2e67ba58d22.zip`，EXE SHA256 `4b33726c46b611bbf6a35be62f7d5c0ae980a1f67df7fc3182a25ace25f5a92a`，RTX 4080 / 617.14。日志明确记录 640x360 两帧 `[Vulkan P010 -> CUDA HEVC] PASS`，实际生产图 VULKAN_CUDA_DIRECT，HEVC Main10、1920x1080、180帧、SAR 4:3、BT.709 TV、音频 Packet SHA256、时长、相对 PTS 误差 0 ms 均 PASS；特殊字符路径执行成功。人工视觉本次 NOT_RUN；原 R01b 相同处理图视觉已 PASS，本轮仅改能力准入，不再重复编码。
- A01 固定型号门槛已解除；4080 客观回归 PASS，非 4080 正反例契约 PASS、真实 GPU 验收 DEFERRED（T600 当前不可测），不标为实机通过。保留 E05 GUI 人工检查待办。通用测试证据缓存仍关闭。
- 唯一下一步：R01d，联合审查 A02/A03 的 Normalized GPU LUT 色彩准入，先定位 PC/TV、BT.601/709 与缺失标签的现有转换/量化范围和 CPU 参考差异；先 L0/L1 再决定最小修改，A07 留待共享 HDR 色彩证据。未授权新分支、PR 或发布。

### RL-R01d K9P4 候选：PC BT.709 standalone LUT（2026-11-29）

- L0 核对 G04c NormalizedFilter、NativeHevcCore 输出标签、NativeLutStrengthPreviewForm 四档取样/显示；三处固定 BT.709 Limited，直接去掉准入会误标 PC/BT.601。复查既有 G04c 视觉门槛（50 dB 初筛而非放行标准）；本地 FFmpeg 7.1 CPU 代理实验确认显式 PC BT.709 的 RGB16 tetrahedral -> P010 仍为 PC，FFV1 中间件需显式传出 PC 标签；本地 Vulkan 初始化失败，非用户 Stable GPU 证据。
- 本候选仅开放完整标注 BT.709 PC 的独立 LUT，保持既有 TV 图、像素格式白名单、SAR、其它处理组合。共用 RangeCode/SignalFor/OutputColorArgs/DisplayRgbFilter，三处生产调用与四档 GPU 预览同步。PC LUT+Plate、BT.601 与缺失 range/matrix/PC primaries/trc 仍用原精确模式；待首例视觉确认后再扩展 A02/A03，不把 PC 结果泛化成 BT.601/未知。A05 yuvj420p LUT 未解限。
- Windows CI 增加实际生产图 CPU/GPU 正反例（LUT 初始化进程为 plan-only shim；不计 GPU 证据）。沿用统一 runner/生产执行适配器，首测自动生成一例 1080p PC 10bit BT.709 6s 与非平凡标准 CUBE；同一候选 EXE CPU/GPU 分别执行，采样同一生产图编码前4帧并检查真实 PC 帧标签、PSNR Y/U/V，实际编码检查输出标签、帧数、SAR、音频 payload/PTS；对照视频保留本地，不重复 R01a/b/c。首次失败停止，视觉确认后再扩组合。CI/GPU/visual 待验收。

### RL-R01d K9P4 验收（2026-11-29）

- Windows CI 46251361415 / commit `82c249cd1510e543bf26acd55cae5b3c6eb4f508`，L1/L2 PASS。实机 `Results_RL_Lut_8891466b2f74.zip`，CPU/GPU 同一 EXE SHA256 `c2c2c249572be6a827fc61dd3ea77d6936ecfc4b355e301fc4b0640be0685a81`、FFmpeg SHA256 `2dcfa6d24b5076ab9f92b22655d241d76d549fdbe0e3ae7805cf5af9b5d29331`。CPU_TETRAHEDRAL / GPU_NORMALIZED 实际执行，HEVC Main10、180帧、BT.709 PC、SAR、音频 Packet SHA256、相对 PTS 误差0 ms均通过。编码前无损 PSNR Y/U/V/avg 51.461450/49.973487/47.653321/50.315365 dB，达到初筛门槛。用户确认视觉通过，人工 PASS。A02 的完整标注 BT.709 PC 独立 LUT 子项 PASS，不重复编码。
- 下一步 R01e：先核对 BT.601 已标注素材及缺失矩阵时 CPU 精确路线的实际 swscale 色彩选择，区分输入矩阵与输出矩阵；需要转换而非仅重标记时保留原路线直到有证据。PC LUT+Plate、A03 缺失标签及 A02 BT.601 仍待验收；四档预览人工检查未单独执行。未创建分支、PR 或发布。

### RL-R01e 用户决策（2026-11-29）

- 用户明确简化 SDR 缺失色彩标签策略：矩阵、原色、传输缺失或 unknown/unspecified 统一按 BT.709 解释缺失项；缺失范围默认 TV，显式 PC 或 yuvj 格式按 Full Range。记录日志即可，不弹窗、不额外探测、不因分辨率推断 BT.601、不因标签缺失降级。保留明确的有效标签，HDR PQ/HLG 不变，不改源文件。该规则同步 AGENTS，取代上一节优先研究 BT.601 的计划。
- 既有可检索实机记录未发现明确 BT.601/smpte170m/bt470bg 标注样本。A02 的明确 BT.601 LUT 扩展降优先级，暂保留原 CPU 精确路线，不安排专项实机测试；不能把已知 BT.601 当作未知 BT.709。相关 RL-R02 项亦不为 BT.601 单独扩矩阵。
- 唯一下一步 R01e：优先 A03，统一共享缺失标签解释、日志与 GPU LUT 准入，GUI/CLI、四档预览一致；只验证一个未标注 SDR 代表例及必要静态正反例，不重复 K9P4。此次仅调整规则和计划，无生产代码、CI、PR 或发布变动。

### RL-R01e W6T2 候选（A03）

- 按用户确认规则：明确 BT.601 保留 CPU LUT + NVENC（任务不拒绝），纯 Plate 无该色彩门槛；不安排 BT.601 专项。GPU LUT 准入缺失项使用 BT.709/TV 默认解释，已标 PC 仍 Full Range；PC+Plate 与 legacy yuvj420p GPU LUT 格式门槛暂保留（非缺失标签拦截）。
- 共享 G04c 默认解释及日志，GPU LUT 输入转换前显式设定缺失标签，普通符合媒体条件的 CPU LUT 同样在 RGB 转换前解释；输出标签同步，四档 GPU 预览同核心。已完整标注及已知非 BT.709 处理图、HDR、纯 Plate、其他复杂路线不改。不是全项目所有色彩路径一次性改写；后续专项沿用规则。
- 首测复用 K9P4 同一测试框架及 CUBE，只生成一条 1080p/10bit/6s 未标注矩阵、原色、传输的 SDR（FFV1 可能由解码器报告 TV，本地 CPU 代理已复现）；CPU/GPU 编码前无损4帧、实际 NVENC 输出色彩、音画同步、默认解释日志检查，用户视觉验收。缺失范围、PC 缺项、BT.601 负例等静态覆盖，不重测 K9P4。CI/GPU/visual 待验收。

### RL-R01e W6T2 验收（2026-11-29）

- Windows CI 46253252995 / commit `0a298c874928a7366cd3f56b361959313f4b9360`，L1/L2 PASS；实机 `Results_RL_Lut_825a18fe59db.zip`，同一 EXE SHA256 `1b3526fb92247479fbbf5a63d098045c46aa1a93b689ed973269b5e099db3406`、FFmpeg SHA256 `2dcfa6d24b5076ab9f92b22655d241d76d549fdbe0e3ae7805cf5af9b5d29331`。RTX 4080 / 617.14。CPU_TETRAHEDRAL / GPU_NORMALIZED 实际执行均 PASS，日志 `[SDR defaults] missing/unknown: color_space=bt709, color_primaries=bt709, color_transfer=bt709`，输出 BT.709 TV、HEVC Main10、180帧、SAR、音频 Packet SHA256、相对 PTS 误差0 ms均通过。编码前 PSNR Y/U/V/avg 56.082139/51.901775/49.805562/53.504852 dB；用户确认无色差，visual PASS。A03 普通独立 LUT 子项通过；未知范围及 PC 缺项静态契约通过。无需重复 R01d/e。
- 下一步 R01f：优先审查 A04 LUT 非方形 SAR 与 A05 legacy yuvj420p LUT 格式转换，复用 R01b 几何证据及 R01d/e 色彩核心，先确认实际 P010 数值与范围，按风险设计单例。PC LUT+Plate 仍待验收；明确 BT.601 继续保留兼容路线，不安排专项。四档预览人工检查待办。未创建分支、PR 或发布。

### RL-R01f J8V3 候选（A04/A05）

- L0：复核 R01b 纯 Plate SAR 4:3 真实通过、R01d PC LUT 及 R01e 默认解释。Linux FFmpeg 7.1.5 实际生成 H.264 yuvj420p/BT.709 PC/SAR4:3，format=p010le 和 format=gbrp16le,format=p010le 均在 showinfo 保留 PC/SAR4:3；显式 primaries/trc 的样本也保留 BT.709 标签。libplacebo 本地 help 的 normalize_sar 默认 false（非 Windows GPU 证据）。无须强制 setsar 或额外范围转换。
- 最小修改：G04c MediaEligible 移除 SAR 白名单，加入实际有效 Full Range 的 yuvj420p；明确冲突的 TV yuvj 保留旧路线。不改现有滤镜、硬件、预览共享调用、色彩语义或 NVENC 参数。TV LUT+Plate 准入同步扩大到非方形 SAR；PC+Plate 仍保留原限制，444/422 等格式不在本轮放开。CI 检查共享资格、实际计划、PC/SAR 图等价、正反例及 TV LUT+Plate 计划；不将静态检查记为实机。
- 复用 K9P4/W6T2 runner，首次一个 H.264 1440x1080 SAR4:3 DAR16:9 8bit yuvj420p PC BT.709 6s，与原合成 LUT 75% CPU/GPU 对照；输入及编码前样本 SAR、输出 SAR、标签、180帧、音频 packet/PTS 自动校验，人工确认比例/色彩。无需选择资产，不重复既有样本；未安排 TV LUT+Plate 实机回归，待本例通过再决定。CI/GPU/visual 待验收。

### RL-R01f J8V3 验收（2026-11-29）

- Windows CI 46255729165 / commit `1c2f889859e3d8c02b02a5b39379893221fc3b27` 编译及契约 PASS。实机 `Results_RL_Lut_bdf50a207872.zip`，CPU/GPU 同一 EXE SHA256 `28248fad80542e1fe463c7ddaae443725cc03c7f3b4003186738dc449717abb6`，FFmpeg SHA256 `2dcfa6d24b5076ab9f92b22655d241d76d549fdbe0e3ae7805cf5af9b5d29331`。CPU_TETRAHEDRAL / GPU_NORMALIZED 均实际执行 PASS，源 1440x1080 H.264 yuvj420p PC BT.709 SAR4:3/DAR16:9，编码前样本与 HEVC Main10 输出 SAR 4:3、180帧、已知色彩标签、音频 Packet SHA256、相对 PTS 误差 0 ms 均通过。编码前 PSNR Y/U/V/avg 54.795367/49.073290/45.958920/50.706189 dB，用户确认无色差、比例正常，visual PASS。A04/A05 独立 LUT 子项通过，不重复 R01f。TV LUT+Plate 非方形 SAR 仍仅有静态契约；其他格式、HDR SAR 未标为实机通过。
- 唯一下一步 R01g：核对 PC LUT+Plate 的实际 blend_vulkan 输入范围及输出语义，优先利用已通过的 R01a PC Plate 与 R01d PC LUT，合并必要组合证据，不重复单独 LUT。明确 BT.601 保留原兼容路线。后续 A07 HDR 共用色彩审查、C07 版本检查及 E04/E05 人工 UI 验收仍待处理。未改生产代码，未创建分支、PR 或发布。

### RL-R01g P7M4 候选（A02/A06 PC LUT+Plate）

- L0：R01a PC 纯 Plate、R01d PC 独立 LUT、R01f 独立 LUT SAR/legacy 已实机视觉通过。上游 FFmpeg 9.0/trunk `vf_blend_vulkan.c` 的 `blend_frame` 从 top（本图 basevk）复制帧属性，要求两个输入 sw_format 相同；原图 Plate 和 LUT 输出均 P010，混合算法及 Plate 数值域保持原样。参考 https://ffmpeg.org/doxygen/trunk/vf__blend__vulkan_8c_source.html 。不增加范围转换、探测或重标记，不改 PC CPU LUT 参考处理图；PC 非 canonical LUT 或显式 CPU 仍使用原 transport。
- 最小修改：共享 G04c RouteEligible 移除 PC 组合限制；PC PlateTransportEligible 需 GPU 模式且 canonical CUBE，生产仅 PC g04cGpu=true 才启用 combined direct。TV 及纯 Plate 图不变，明确 BT.601 继续旧路线。已有预览/GUI 共用准入，CLI 共用核心。静态生产图正反例验证实际 normalized full range、blend、CUDA tail 及输出标签；CPU 旧路线不变。
- 单例：同一 1080p PC BT.709 10bit 6s、原合成 LUT 75%、固定 Kodak Vision3 250D 1080p Plate 80%，同 EXE CPU 参考 vs GPU 组合直通。自动检查图/实际执行、色彩/帧数/SAR、音频 hash/PTS、最后 Vulkan 帧无损4帧对照（仅诊断命令将 CUDA 尾链换为 hwdownload；实际编码仍直通）。首例视觉确认颗粒、色彩，不重复纯 Plate 或独立 LUT；未新增分支、PR 或发布。CI/GPU/visual 待验收。

### RL-R01g P7M4 验收（2026-11-29）

- Windows CI 46257142397 / commit `b750a0414595118de3400f49003a5234fdde0106`，L1/L2 PASS。实机 `Results_RL_Lut_f8f406de29c6.zip`，同一 EXE SHA256 `20061273e26a54cec8381ada6056b03a8820b2536175900b9ed9da050ebfb37c`、FFmpeg SHA256 `2dcfa6d24b5076ab9f92b22655d241d76d549fdbe0e3ae7805cf5af9b5d29331`、Plate SHA256 `58ac05b9eaa80b65476545a33d698ac84d831e9ea5579d32a473a9d7dea8598b`；RTX 4080 / 617.14。实际 CPU_TETRAHEDRAL_PLATE_EXISTING / GPU_NORMALIZED_PLATE_DIRECT 均 PASS，HEVC Main10、PC BT.709、SAR、帧数、音频 packet hash、时长及相对 PTS 误差 0 ms 均通过。编码前 PSNR Y/U/V/avg 51.509649/49.973529/47.644813/50.337351 dB；用户确认色彩与颗粒无异常，visual PASS。A02 PC 及 A06 PC LUT+Plate 子项通过，不再重跑。明确 BT.601 保留兼容路线。
- 唯一下一步 R01h（A07/A04 HDR）：审查 G06c 的 HDR 限幅、格式及 SAR 门槛，复用已通过的 G06 HDR→SDR 和 R01c 互操作证据；优先明确 PC HDR 的实际范围转换和输出语义，单例验证，不为缺失元数据增加探测，不重跑已通过 SDR。C07、E04/E05 仍待审查；非方形 TV LUT+Plate 仅静态契约，不额外标为实机 PASS。本次仅记录验收，不改生产代码、不创建分支、PR 或发布。

### RL-R01h H8Q4 候选（A07/A04 HDR→SDR）

- L0：HEAD 与 P7M4 记录一致。G06c 的限制位于共享 RouteEligible；GUI Plate 提示和生产 NativeHevcCore 共用该 predicate。BuildTunedToSdr 已按原始 PC/TV 指定输入范围，BuildTunedGpuArguments 在 format=p010le 上传前显式标注 BT.2020/PQ/HLG，libplacebo 实际输出 BT.709 TV P010，合并后清理 HDR 元数据并传入 CUDA/NVENC；不增加转换、不改变 HDR 保留路线。G06c 原 PQ/HLG、双标志及 R01c 互操作已有证据。
- 本地 FFmpeg 7.1.5 CPU 代理：8/10/12-bit 4:2:0 在 PC/TV 六组转换到 P010 后 showinfo 保留原范围、BT.2020/PQ、SAR 4:3；libplacebo help 的 normalize_sar 默认为 false。未执行 Windows GPU。最小修改仅允许显式 PC/TV、yuv420p/yuv420p10le/p010le/yuv420p12le 及非方形 SAR；保留 BT.2020nc、BT.2020 原色、逐行、偶数尺寸、硬件互操作、算法与组合保护。未知 HDR range、422/444/16bit 暂保留旧路线；不重复 SDR。
- L1：既有 G06c 反射契约扩大到 PC/TV 72 个图组合及格式/SAR 正反例，验证输入 signal、P010、输出 BT.709 TV、SAR 不强制归一、共享时间轴/元数据、CUDA 尾链及 CPU fallback。L2 Windows CI 待验收；L3 首测拟一个 PC PQ 8bit 1440x1080 SAR4:3 短样本，对照既有 Vulkan HDR→SDR 路线和直通，先确认实际图、比例、色彩及音频，不安排矩阵。12bit 等仅静态证据，未标实机 PASS。

- 第一阶段 Windows CI 46260524950 / commit `6b0007328d1a1b0e80f28a7b5b9b1f448e75f64c` L1/L2 PASS。第二阶段仅扩充测试专用执行器及打包，生产核心不变：单一 1440x1080 PQ PC 8bit SAR4:3 6s FFV1+PCM 合成源（BT.709 图案转换为 BT.2020 PQ）；同一候选 EXE 实际硬件 probe 通过后，参考组仅在测试能力对象关闭 interop 资格，候选不修改能力。Spline 强制走 Vulkan，执行前包裹原生产 worker preparation 检查真实图及 range、双标志、传输，不命中即停止；编码后检查 BT.709 TV Main10、180帧、SAR、音频 packet hash、相对 PTS 及编码后 PSNR 初筛（非编码前精度证据）。用户比较 BASE/DIRECT 比例、色彩；本轮无 Plate，无 SDR 重测。测试脚本及打包 Windows CI 待验收；GPU/visual NOT_RUN。

- 第二阶段 Windows CI 46260816955 / commit `9ee01e6d55e2b405dd314ed48568d69f56066578` 全部 PASS，artifact `FGS_RL_R01h_H8Q4_Test_and_Source`（15309644153）；生产核心、既有反射及 Plate 生产图契约、测试适配器和 runner 单测、打包均通过。本地 CPU 代理实际生成 6 秒源并确认 180 帧、PC PQ BT.2020、yuv420p、SAR 4:3、DAR 16:9。唯一下一步：用户运行 H8Q4 Smoke 单源 A/B，回传 Results_RL_Hdr ZIP 并确认色彩、比例；未做实机，A07/A04 HDR 未结项。12bit 仅静态/CPU 转换证据，未知 HDR range、422/444/16bit 保留旧路线。

### RL-R01h H8Q4 实机验收（2026-11-29）

- 实机 `Results_RL_Hdr_ac762fbab4a3.zip`，同一 EXE SHA256 `6bab77b2be8e6244649817ccff9112c0d3a68fab3cfe561a2e5a22b63bd69970`、FFmpeg SHA256 `2dcfa6d24b5076ab9f92b22655d241d76d549fdbe0e3ae7805cf5af9b5d29331`，RTX 4080 / 617.14；真实 P010 CUDA HEVC probe PASS，两组生产预执行检查及 HDR_VULKAN_DOWNLOAD_EXISTING / HDR_VULKAN_CUDA_DIRECT 实际编码 PASS。源 PC PQ BT.2020nc yuv420p 1440x1080 SAR4:3；两组 HEVC Main10 BT.709 TV、180帧、SAR4:3/DAR16:9、音频 packet SHA256、时长及相对 PTS 误差0 ms均通过。编码后全片解码 PSNR Y/U/V/avg 均 inf；用户确认图像正常，visual PASS。编码进程 elapsed 0.74s/0.63s，仅记录，不作为性能基准。A04 HDR 非方形 SAR、A07 PC PQ 8bit 子项 PASS；既有 TV PQ/HLG 10bit 证据继续有效。
- 12bit 仅静态/CPU 转换证据，不标为 GPU PASS；未知 HDR range、422/444/16bit 保留既有路线。PC HLG 与 HDR+Plate 新组合仅静态契约，不重复已验收 SDR 或原 G06。下一步 R01i：审查 C07 的 NVEncC AI 版本门槛及实际功能检测，再核对 E04/E05 预判/生产一致性；优先 L0/L1，无必要不消耗 GPU，12bit 如需实机补证与后续 HDR 相关工作合并。未修改生产代码、未创建分支、PR 或发布。

### RL-R01i K4M7 候选（C07/E04/E05）

- C07 L0：上游 NVEnc 9.36 Release 明确首次加入 FrameGen（#801）；9.42 Release 明确 #811 HDR10 输入与 #813 raw FRUC 修复。9.42 NVEncCore/NVEncCmd.cpp 的版本输出含 nvvfx yes/no，help 在 ENABLE_NVVFX 下列出 --vpp-nvvfx-framegen。现有 9.36 数字门槛不证明运行能力；改为共享 HasAi 读取真实功能选项、raw 输出格式/位深参数，明确 nvvfx=no 时拒绝。保留版本元数据、真实设备枚举、硬件及输入格式约束、整数倍率、运行时错误和 NUT 生产参数；不改 FRUC 检测与生产链，不降低已验收 9.42 依赖基线，不为旧版本新增兼容。缓存签名 v4，旧探测结果失效一次；不增加探测命令。上游证据：https://github.com/rigaya/NVEnc/releases/tag/9.36 、https://github.com/rigaya/NVEnc/releases/tag/9.42 、https://github.com/rigaya/NVEnc/blob/9.42/NVEncCore/NVEncCmd.cpp 。
- E04 L0：四档 LUT 入口已经共用 G04c RouteEligible/WantsGpu/TryCanonicalCube 与同一个 NormalizedFilter/SignalFor/DisplayRgbFilter 核心；R01d/e/f/g 的放行自动同步，不另造预览白名单、不改滤镜。人工 UI 验收仍待。
- E05 L0：Plate UI 原先直接调用 G02c Route，而生产 FRUC 另有真实预检，旧缓存、待检测、失败时可能错误显示 FRUC 直通。只修 UI 预判：复用现有 capability snapshot 并核对 FFmpeg 路径、perf、grid；分别显示待确认/不可用，当前能力通过才复用原共享路线判定。实际运行仍执行现有预检（HDR10 独立检查）和图保护，普通 G04/G06 编码逻辑不变，不新增 GPU 探测。提示明确是预测，以日志为准。L1 扩展 G02c 契约覆盖新 helper、版本/功能正反例和 FRUC 原保护；L2 Windows CI 待验收。用户仅需检查 UI 与 LUT 四档预览，不重跑已验收的编码矩阵。未创建新分支、PR 或发布。

- Windows CI 46262948110 / commit `e3875d86f188774e9b6da55218b41808f01796ad` 全部 PASS；artifact `FGS_RL_R01i_K4M7_Test_and_Source`（15310976998），EXE 与完整源码对应。下一步仅做人工 UI 验收：HEVC SDR PC/普通 SDR 已验收素材，Grain Plate，先不开插帧观察 GPU 直通；再开 FRUC Vulkan 观察对应直通预测；GPU LUT 四档预览检查 GPU Normalized 状态（可关闭插帧恢复普通路线），NVEncC AI 在已验收依赖及设备上仍可选。无须重新编码 SDR/HDR 矩阵；真实运行能力和 12bit 补证不标为本轮实机通过。未创建分支、PR 或发布。

### RL-R01i K4M7 UI 验收 / R01j V6N2 帧率状态修复

- 用户确认 K4M7 四项 UI 验收均通过：普通 Plate、FRUC Plate 提示、SDR GPU Normalized 四档预览、NVEncC AI 选择。C07/E04/E05 UI PASS。首次四档未显示 GPU Normalized 并非新 LUT 白名单问题：关闭插帧后 FPS 仍为 AUTO，手动选择保持原帧率即恢复。用户复现插帧开关触发问题。
- R01j 根因：初始化为 index=1，插帧及隔行自动反交错临时强制 index=0，恢复分支只 Enabled=true；CaptureFileEditor 将临时 AUTO 写入 memento/预设，统一队列也可能误用所选隔行素材的显示态。修复：独立保存 ordinaryFpsIndex（默认 1，仅用户选择或既有 memento/预设恢复修改）；强制显示不覆盖偏好；普通输出与码率推荐按真实偏好；插帧的执行状态仍为 AUTO，反交错仍由已验证生产核心按素材 2x。保持预设 schema 不变，尊重主动选择 AUTO 的旧预设；不改任何 FFmpeg 滤镜链。新增纯状态契约；Windows CI 与人工 UI 待验。下一步只需开关插帧、切换逐行/隔行以及主动 AUTO 恢复，不重新编码矩阵。

- R01j V6N2 Windows CI 46264521075 / commit `6cc477baa398407b1d9290a21aae2926d4499531` 全部 PASS，artifact `FGS_RL_R01j_V6N2_Test_and_Source`（15311398023）。编译、帧率状态契约、既有生产反射与 Plate 生产图契约及打包通过。人工 UI 验收尚未完成；仅需验证插帧开关、逐行/隔行切换及主动 AUTO 恢复，无需编码。

- R01j V6N2 人工 UI 验收 PASS：用户确认保持源帧率开关插帧、逐行/隔行往返、主动 AUTO 开关插帧三项均已修复。R01i 四项 UI 验收保持 PASS。V6N2 为当前已验收候选基线，未变更生产编码图；其他未执行 GPU 组合仍保留原验证状态。RL-R01 本阶段验收结束，下一步 RL-R02 先审查 HDR 策略与色彩/边框共享路线，明确 PRESERVE 与 AUTO 语义，再按实际依赖筛选单例；12bit 补证并入相关 HDR 验证，不重跑已通过 SDR。未创建分支、PR 或发布。

### RL-R02a · C04 输出策略审计（2026-11-29）

- 基线：V6N2 完整源码 `6cc477baa398407b1d9290a21aae2926d4499531`；EXE SHA256 `823FA1E8927D6BF33C200771D7CD55BFAACD50B66EA9CB8441BD37A0A6280E4D` 与 CI 证明一致；Windows run 46264521075 contracts success。远端 `0edcb5e7a0bce0a0dec1777623e7c1cc7c004513` 相比该源码仅两次本总表文档提交，无生产源码差异；用户已验收 V6N2。无需重取源码。
- 确认 C04：`FilmGrain_BridgeRequestPreparationCore.cs:42–86` 的 `SdrFallbackReason` / `TryResolve` 将明确 PRESERVE 改写为 SDR。触发范围为 H264/x264、启用 CPU FGSIM、NVEncC FRUC、未达到 `Hdr10Eligible` 的 NVEncC AI、未达到 `SupportsHighDepthSvpHdr` 的 SVP。隔行插帧旁路发生在 HDR 判断之前，应保持该顺序。该行为是 README 338/761/797 已记载的旧策略，不是 R01j 新回归；但与本专项明确输出语义冲突。
- `NativeExecutionPreparationCore.TryPrepareCore` 216 行及 NativeAv1Core 24 / NativeHevcCore 32 / NativeX264DigitalGrainCore 21 均调用公共解析器；实际生产执行受此改写影响。`SharedGrainCore.CpuHdrToSdr` / `HdrColorProcessingCore.NvencToSdr` 在 PRESERVE 时返回 false，原有 `ValidateHdr`、`SvtHdr10Core.CheckScope` 及 NVEncC Validate 的拒绝逻辑部分被前置改写绕开。GUI `UpdateHdrRouteStatus` 4273/4334 共用解析器，已有红色错误状态及 tooltip；`UsesHdrColorPreview` 4250 把解析失败与有效 SDR 路线都表示为 false，其调色/LUT 及高级/边框预览调用方必须区分，不允许错误路线被显示为有效 SDR。CPU x265 边框预览还直接调用 CpuHdrToSdr，需核对同一策略。现有普通 EXE CLI 仅导入视频；测试 RouteRuntimeAdapter 反射调用 NativeExecutionPreparationCore.TryPrepare，真实共享核心契约可以覆盖 GUI/队列及测试入口；不要误称已有普通自动编码 CLI，独立 TrueHDR CLI 不受此项策略整改影响。
- 目标契约：HDR 源 AUTO 保持既有自动策略（兼容则保留，既有 SDR-only 处理则转 SDR）；PRESERVE 只允许 HDR 保留，现有不兼容组合在共用准备层明确失败并给出具体原因，不修改输入状态、不删除用户选定处理；SDR 明确转 BT.709 SDR。SDR 源不因 PRESERVE 被制造成 HDR；AV1 不重编码只替换颗粒元数据，不执行 Tone Mapping，保留其已验收特殊语义。保留隔行自动旁路、原有 FRUC 高位深能力检查、NVEncC #811/#813、原有 HDR FGSIM 支持范围和 AUTO 行为；PRESERVE 不等于逐字节保持源位深/采样或全部动态元数据。
- 唯一下一步 RL-R02b：最小修改公共解析失败语义与 UI/预览错误传播，保留现有滤镜图和 AUTO 行为；同步 README 当前策略与 CHANGELOG。先调用真实共享解析器/生产核心做 L1：PQ/HLG 的 AUTO/PRESERVE/SDR，H264/x264、CPU FGSIM、NVEncC FRUC、符合/不符合现有准入的 NVEncC AI 和 SVP、FRUC Vulkan、隔行旁路、SDR 源、禁用颗粒时旧 FGSIM 选择、AV1 copy 特殊语义、配置/请求字典未被改写，以及 GUI 错误与执行错误一致。L2 使用现有 Windows CI。上游格式扩展 C02/C03、边框、预览色彩域扩展仍待独立审查；此次不扩大支持范围、不重启 Deferred 项、不要求实机。不将 L0 审查记为修复 PASS。
- 本次仅更新总表，未修改生产代码或测试代码，不发布测试 EXE、不触发无意义的 Windows CI；后续修复提交再执行 L1/L2。

### RL-R02b · C04 输出策略修复 Q7M4

- 共享 `TryResolve` 不再改写显式 PRESERVE，已知不兼容组合返回具体失败原因；保留原 AUTO/SDR、隔行先旁路及 GPU FGSIM 显式保留。原请求字典不变。将生产策略拒绝提前至无损截取预览规划前，成功的截取仍按原始快照在切片探测后重新解析；AV1 不重编码不执行编码专用 HDR 检查。
- GUI 状态继续使用公共解析器；调色/LUT/高级 GPU/边框预览统一区分失败和正常 SDR，含 x265 预览，捕获实际 SVP HDR 后端配置。README 与 CHANGELOG 同步。无滤镜图、上游依赖或硬件准入扩展。
- `RouteRuntimeAdapter.SelfTest` 新增真实共享策略反射契约（PQ/HLG、三策略、编码器、FGSIM 开关、NVEncC FRUC/AI、SVP、FRUC Vulkan、PC/12bit、隔行、SDR、请求不变），直接调用生产准备入口检查整片和截取拒绝一致，AV1 copy 截取只规划不执行。Windows CI Q7M4 构建及全契约待确认；不记为实机/人工 UI PASS。

- Q7M4 Windows CI [46267796932](https://github.com/rampageX/FilmGrain/actions/runs/46267796932) / 生产源码 `c5a925174012c9e237c053f453527afdd90c3145` 全部 PASS：Python 单测和计划、Windows 编译、包含 C04 的 RuntimeAdapter SelfTest、既有生产反射契约、Plate 生产图契约、完整源码打包。artifact `FGS_RL_R02b_Q7M4_Test_and_Source`（15313260138），合同诊断 15312881256。人工 UI 仅需一个 HDR 样本切换 H.264 NVENC + PRESERVE/AUTO 检查主界面状态和 LUT/调色预览错误；无需实际编码或重复 R01。可合并到下一轮 UI 验收，不阻塞下一阶段 L0 色彩/边框共享核心审查（B01/B02/B03/B07）。不扩大 NVEncC/SVP 格式能力；GPU 验收 NOT_RUN。

### RL-R02c · 边框共享色彩/输出语义 L0（2026-11-29）

- 基线 `b513089840aab5259008a5f35a35afae609d6486`，R02b Q7M4 L1/L2 PASS。用户明确无需当前单独测试，继续后续工作；C04 人工 UI 保留待验并合并后续代表例。V6N2 本地解包与该 HEAD 的 NativeHevcCore、NativeX264DigitalGrainCore、FilmBorderExpandCanvasCore、SharedHdrPreprocessCore、LutCatalogCore、InterpolationFrameRateCore、FILM_BORDER_INTEGRATION.md 的 LF Git blob SHA 全部一致；已单独读取远端 R02b GpuAdvancedPreview 的新策略入口，未把旧 UI 当现行代码。
- B01：NativeHevcCore 82–87 / NativeX264DigitalGrainCore 218–227 先决定实际 HDR 输出，再调用共享 FilmBorderEncodingCore.TryCreate；2028–2029 直接拒绝 HDR 输入转 SDR。SharedHdrPreprocessCore 294–298、BuildTunedGpuArguments、MergeHevcArguments/MergeEncodeArguments 已有真实 HDR→BT.709 TV P010、删除 HDR side data、输出标签及时间轴处理。边框在最终效果后追加，但 AppendFilter 动态 SDR 分支 2228 的 RestoreColorTags(media) 会重新贴原始源 HDR 标签，静态分支也无统一输出信号契约；因此仅删拒绝会引入实际风险（不是当前可达生产回归）。Expand 的输入色彩检查亦读取源 HDR 标签；fgb02/s4GpuBorder 条件按源 IsHdr 而非合成时 SDR。当前 OpenFilmBorderSettings/OpenGpuAdvancedPreview 有独立 HDR→SDR 拒绝，不能只解生产入口。优先普通非插帧 Overlay，保留现有 HDR→SDR 转换前缀、边框最终合成和音频/时钟，不引入新色调映射或强制中转；不要改变现有 GPU 路线，不把未验证组合转入新 CPU 路线。预览须复用实际 Tone Mapping 算法和参数、以 SDR 显示，不能用 HDR 显示预览冒充 SDR 输出；可先完成 L1/L2 后合并验收。插帧/Expand 的 B01 交叉组合暂留原保护，逐步处理。
- B02：TryCreate 2030–2033 拒绝 PC HDR，AppendHdrTexture 使用 zscale range=limited 及 limited setparams；AppendGpuFilter 的 libplacebo 输出/HLG finish/尾部标签写死 limited，但 BuildHevcArgs hdrInfo 仍按源 HdrRange 写编码 VUI。删除 guard 会出现实际像素 Limited 而编码 VUI Full 的风险。R01h 已验收 PC PQ 8bit 的 HDR→SDR，不证明 PC HDR 保留边框；现阶段保持限制。选择明确的合成域与输出域，实际转换像素而非改标签；优先保留源范围，保持 PQ/HLG HLG 两阶段转换及 HDR side data，需客观黑白位/边框亮度和视觉验证。
- B03：NativeHevcCore 390–400 先按源标签拒绝 PC/非709，437 的 s4Signal 强制 BT.709 Limited；AppendGpuFilter、BuildHevcArgs GpuSdr 同样限定。NVEncC AttachProducer 使用 SDR raw 8bit YUV420/NUT、matrix/primaries/transfer auto，未显式指定 SDR range；不能从命令或源标签断言 producer 像素范围，须核对上游实际输出契约及 NUT 承载标签，不能在进入 libplacebo 前把 PC 或 BT.601 冒充 709 TV。复用既有 R01 SDR RangeCode/缺省解释原则；明确 BT.601 保留兼容路线，不为本项追加专项 BT.601 矩阵。维持 NVEncC #811/#813 与已有 FGB-02 时钟、禁止静默 CPU 回退。
- B07：TryCreate 2056–2061 先限制色彩；ExpandSignal 仅返回 BT.709/PQ/HLG，AppendFilter/AppendGpuFilter 调用 TextureFilter/CpuGraph/GpuGraph 时 fullRange 恒 false。三个 helper 已有 SDR fullRange 参数，但调用未传递，不能据此宣布 PC 已支持。CpuGraph 复制中心样本（xstack），GpuGraph region copy，错误标签不会自动转换中心像素；因此必须纹理转换、移动黑边、视频信号、输出 VUI 一致，不可只放行。BT.601 还涉及 matrix/primaries/transfer 独立映射，不能以一个 transfer 枚举代替。优先 BT.709 PC 及缺标签，复用 G04cLutCore.RangeCode/HasDefaults/DefaultsDiagnostic，保留非方 SAR、画窗、crop/resize、时间轴；明确 BT.601 继续兼容路线，暂不专测。HDR fullRange guard 不在 SDR PC 变更中移除。当前 GPU 预览另有色彩门槛，须与生产一致后再验收。
- 实施顺序：R02d 先建立最小的边框合成有效信号（实际输出而非原始标签）及 B01 普通 Overlay 生产/预览契约；R02e 再做 B07 BT.709 PC/缺标签共享外扩纹理/图/VUI，随后 B02、B03 与 C02/C03/E01/E02 共用证据。保持已验证 BT.709 TV、HDR Limited、Overlay/Expand 默认视觉/几何/性能，保留 AV1 边框、外扩插帧/隔行及其他 Deferred 保护。不得把 R02c L0 视为已解限或 GPU PASS。R02c 仅更新总表，无生产修改、无 CI、无用户实机。下一轮先 L1/L2，再决定是否需要一个短片合并验证；不重复 R01 或另安排 C04 单独测试。

### RL-R02d · B01 普通 HDR→SDR Overlay K8P6

- 仅解除逐行、无插帧、普通 Overlay 的 HDR→SDR 限制；Plan.SdrFromHdr 显式区分源 HDR 与实际输出 SDR。沿用合并 HDR Tone Mapping 和原有软件 Overlay，不走 HDR GPU border，不引入中间文件。8/10-bit alpha 纹理以 BT.709 TV 转换，动态黑门和静态/动态输出明确 BT.709 TV，不恢复原 HDR 标签。其他边框路径分支保持不变。保留外扩/隔行/插帧/AV1 guard；本次非新 GPU 边框加速。日志标明 software Overlay。
- 边框设置及带 Overlay 的高级预览使用生产 BuildTunedToSdr/SelectTunedAutomatic，初始抽帧与后续 seek 共用既有 --picture-filter/--picture-device；HDR 源按 SDR 输出域渲染纹理、调色和预览，不传 HDR 显示参数，不修改原生 GPU 预览程序。现有预览源色彩准入不扩展至缺失 HDR 标签。
- 本地 FFmpeg 7.1.5 软件参考图验证了 8/10-bit alpha overlay、动态黑门可执行，白/黑电平落在 235/16 与 940/64 附近；不是 FGS GPU 实测。Windows CI 新增共享生产 TryCreate/AppendFilter、HEVC/H264 生产计划及 HDR merge、预览转换和 guard 契约。现阶段只记 L0/候选，L1/L2 待 CI；不要求用户立即实机，合并后续验证。

### RL-R02e / B07：普通 BT.709 PC SDR 外扩

- R02d K8P6 Windows CI 全部 PASS：46269274886，artifact 15313935784，生产源码 a4c8d626。人工实机及视觉尚未执行。
- PC 及缺标签 yuvj 源按 R01 色彩契约进入现有外扩区域复制，纹理、动态图、CPU/GPU 路线及编码 VUI 使用同一 range；缺标签日志明确解释；已标注 TV 路线不变。
- PC 初次开放限普通图像（关闭颗粒、Resize、预处理、LUT/CC、字幕）；隔行/插帧、BT.601、矛盾 TV/yuvj 标签及 HDR Full Range 不扩大。本次不静默更换已有 GPU 路线。边框设置预览实际转换为有限范围供现有 SDR 渲染器显示；高级预览 PC 仍属 E01。
- 新增真实生产 HEVC/H264/x264 静态契约；本地 CPU 参考黑位试验不等同 GPU 实测。待 Windows CI，待合并实机验收。

### RL-R02f / C02：NVEncC 10-bit PC HDR VFG

- R02e M7H4 Windows CI 46270042865 全部 PASS；artifact 15313083224，生产源码 635a9fc6。未执行人工/UI/GPU。
- 上游 9.42 `NVEncCore/NVEncFilterNvvfx.cpp` 的 P010→RGB10A2 及 RGB10A2→P010 两次 CUDA 调用均传入 `vuiInfo.colorrange == RGY_COLORRANGE_FULL`；`NVEncCore.cpp` 将当前 vuiInfo 传给 FrameGeneration。接受 P010/YV12_10/内部 YV12_16，要求 BT.2020 NCL。证据 https://github.com/rigaya/NVEnc/blob/9.42/NVEncCore/NVEncFilterNvvfx.cpp 和 https://github.com/rigaya/NVEnc/blob/9.42/NVEncCore/NVEncCore.cpp 。不把内部 YV12_16 支持解释为源 12/16-bit 无损输出。
- 候选只开放明确 PC 的 10-bit 420 PQ/HLG（原 TV 路线不变），从共享生产 state 传递 range；NVEncC --colorrange、NUT 直通消费者及 FFV1 中转的实际标签同步，编码 VUI 沿用源 range。保留 9.42 #811/#813、既有硬件、帧率、位深、4:2:0、未知 HDR range 及 FGSIM 保护；不改上游、不自动回退。L1/L2 契约检查生产 producer、消费者和 FFV1 路线；实机 PC 电平尚未验收。B02/B03 暂不据此开放边框组合。

- R02f 初次 CI 46270462980：Windows 编译、R02b/d/e 契约通过；新 VFG 测试错误地假定 ProcessStartInfo 序列化的参数不带引号，未进入实机。改用生产 SplitArguments 核对 token，不改生产参数；新随机后缀 D4W9。

- R02f D4W9 Windows CI 46270581867 全部 PASS：artifact 15313692845；生产源码 ca6b19ab5ff90297ee7c2ea75b65780499ec4136。CI 未执行 GPU 编码/视觉验收。用户无需每阶段单独测试；本包累计 R02b/d/e/f。首次实机只用已有两个短样本、三次普通 HEVC 编码，先检查 UI 路线后开始：HDR PC PQ 10bit 无颗粒/无插帧/HDR→SDR + 动态 Overlay（B01，输出 BT.709 TV）；同一 HDR PC PQ 关闭边框，PRESERVE + NVEncC AI 2x（C02，输出 PQ BT.2020 PC 10bit）；BT.709 PC SDR 无额外处理、动态 Expand Canvas（B07，输出 BT.709 PC，中心画面完整）。每次 5–10s，回传日志及色彩/几何/音画同步结果。实际确认后再扩展组合；不用重复 R01、TV/HDR 已验收矩阵或第二台电脑。
- 剩余项审查：C03 的实际 `_OpenSVPFlow/FilmGrain_OpenSVPFlow.vpy` 高位深分支目前明确拒绝非 YUV420P10，GPU16 由 P10 转 P16 渲染再回 P10；仅放宽 C# 会在生产脚本报错。12/16bit 应先建立真实输入转换和 range 保持契约；保留已有 HDR 12bit CPU 证据，未标 GPU PASS。E01 的原生 `experiments/GpuSingleFrame/preview_win.c` 只接受 `--source-color pq|hlg|pq-full|hlg-full`；独立 SDR PC 不能仅改 C# 准入。E02 的 BT.601/未知标签需按实际像素转换或声明 renderer 输入矩阵，而不是一律 BT.709。B02/B03 的完整范围边框图尚未开放，待新 PC 实机证据后再扩展。保持生产 master 不动，不建新分支/PR/Release。

- R02f D4W9 用户 RTX 4080 实机 2026-11-29 22:15–22:18：三项均 exit=0，用户确认画面正常。B01 使用 1080p PQ **TV** 10-bit 59.94，CLASSIC_WEAVE，Vulkan Hable→BT.709 TV→software Overlay→HEVC Main10，音频 copy，14.046s，视觉 PASS（PC HDR 输入交叉组合未验）。C02 同一 TV PQ 片源，NVEncC 9.42 AI 2x NUT 10bit，limited 标志、119.88 fps、1201 frames、producer/encoder exit=0、post-run validation passed、16.491s，TV 回归 PASS；不是 PC 新路线实测。B07 1080p SDR 10bit PC 29.97，USER 动态外扩，1920x1080→2016x1396、SAR 1:1、offset 48,158、纹理/移动 libplacebo/输出 VUI 均 full/pc，Vulkan region copy→CUDA，4.944s，视觉 PASS。音频均 copy，未单独报告主观音画同步。下一步只补明确标记 PC 的 PQ 10bit 420 VFG 2x，若无样本可先记录 PC 未验；无需重复上述三项。C04 人工 UI 尚未独立验收。

- R02f D4W9 PC PQ 补证：2026-11-29 22:27–22:28 RTX 4080、Stable、1080p HDR PC 59.94 VFR 29s HEVC.mp4（实际 yuv420p10le PC BT.2020 NCL PQ）。B01 PC PQ→Vulkan Hable→BT.709 TV→用户动态 Overlay→HEVC Main10，14.447s，exit=0；C02 PRESERVE + NVEncC 9.42 AI x2，--colorrange full，raw NUT yuv420p10le，消费端 setparams full，输出 PQ BT.2020 PC Main10 119.88fps，1203 frames，producer 133.82fps，任务11.410s，双端 exit=0，post-run validation passed。两项 L3 编码及输出标签 PASS；本次用户仅回传日志，未单独确认 PC 样本视觉与音画同步，不记为视觉或像素电平客观 PASS。无需重复编码。下一步基于已验收路线审查 B02/B03、C03/E01/E02；保持原保护，未创建分支/PR/Release。


### RL-R02g N8Q3 · B02 普通 PC HDR Overlay

- 核对 D4W9 EXE SHA256、完整源码 ca6b19ab、远端 fc572b04：仅总表有三次后续提交，关键生产文件 LF Git blob 一致。沿用已授权测试分支。
- 首轮只开放逐行 HEVC NVENC、无颗粒/插帧/外扩的明确 PC BT.2020 PQ/HLG Overlay；需命中原 S4 Vulkan/libplacebo→CUDA 路线，不静默使用 limited CPU 边框。Full Range 源经实际 full→full P010 格式转换，输入信令、libplacebo 合成范围、HLG PQ→HLG finish、CUDA 后信令和 VUI 均一致；RGBA 纹理仍按现有 full RGB/sRGB 转换，TV 路线不改。保留其它 S4 准入保护。原生高级及边框设置预览复用 pq-full/hlg-full，初始抽帧及 seek 保持全范围，不改 native renderer。
- 增加真实生产图 PQ/HLG × PC/TV × 静态/动态及负例契约；Windows CI、GPU 像素电平及人工视觉均待验，不将 L0 或图标签当作 L3。下一步 Windows CI 后先用 R02f PC PQ 样本查看边框设置和高级预览，再单文件 8 秒 HEVC PRESERVE 普通动态 Overlay，无颗粒/插帧/其它效果；日志确认 S4/Full Range，核对画面和输出标签，不重复 B01/B07/C02 编码。B03、C03、E01/E02 仍待后续实施。未创建新分支、PR 或 Release。

- R02g N8Q3 Windows CI 46274080439：编译及旧 R02b/d/e/f 契约通过，新 B02 夹具无法通过真实 zscale 帮助探测。Q5L8 仅修正 no-GPU 测试夹具：独立测试 EXE 只应答 zscale 帮助，不模拟任何编码或 GPU 成功，不改变生产能力检查及生产源码。

- R02g Q5L8 Windows CI 46274420236 全部 PASS，artifact 15315432992，生产源码 a9b0b895708bf1c151954d6cda061902466bba0d；PQ/HLG × PC/TV × 静态/动态的生产图契约及负例通过，既有运行时契约与完整源码打包通过。GPU 像素/视觉 NOT_RUN。B03 尚需核实 NVEncC SDR producer 实际 range（本轮上游文件请求 404，未据此扩大准入）；C03 需建立高位深输入归一化与 Main10 输出精度契约；E01/E02 需建立 renderer 实际色彩域与输入转换契约。下一步仅 B02 单个 PC PQ 文件先 UI 后 8 秒编码，补人工 PRESERVE 路线检查，不重复已通过编码。

- R02g Q5L8 实机 2026-11-29 22:49–22:52，RTX 4080 Stable，1080p PC PQ 10bit 59.94 VFR HEVC；用户 ILFORD_HP5_PLUS_400 动态 Overlay，无颗粒，截取实际 8.041367s。GPU 高级预览抽帧及 seek 正常；实际生产日志 [RL-R02g] PC HDR Overlay / Full Range / S4 Vulkan -> CUDA，full→full P010，RGBA 纹理 full RGB/sRGB，libplacebo PQ BT.2020 range=full，CUDA 后 full，NVENC Main10 VUI PC，输出 1920x1080 SAR1:1 59.94，音频 copy，exit=0，post-run validation passed，12.533s。用户确认画面正常，PC PQ 动态 Overlay L3/视觉 PASS；未测客观像素电平、HLG PC、静态实机，未单独确认音画同步。无需重复本次编码。B03 继续审查 producer 真实 SDR 范围。


### RL-R02h M6T4 · B03 upstream range diagnosis

- Source continuity: downloaded Q5L8 artifact 15315432992; CI proof GitCommit=a9b0b895708bf1c151954d6cda061902466bba0d, EXE SHA256=0cdae3894ba34afaa646e0682b67749d7ba26e12b464c7fd69de963f1b053d19; comparison to 80749009 shows two subsequent docs-only commits.
- NVEnc 9.42 upstream `NVEncFilterNvvfx.cpp` 875–915: 8-bit source/destination Crop converters assign matrix but not range; 1147–1163/1189–1209: original frames copied and generated frames use separate RGB32 conversion. `NVEncFilterCrop.cu` 2752–2772: RGB32 packed path does not select Full Range special case, which is restricted to RGB_F32; default conversion templates use Limited Range. Thus PC SDR cannot be admitted by relabeling; source review suggests unequal original/generated levels, actual producer still needs measurement. Existing HDR 10-bit kernels are separate. Preserve #811/#813.
- `NVEncCore.cpp` 3016–3047, 3136: colorspace filter precedes NVVFX_FRAME_GENERATION in progressive VPP order; candidate experiment `--vpp-colorspace range=full:limited` with explicit BT.709 Limited output before AI, no additional production intermediate file. Upstream: https://github.com/rigaya/NVEnc/blob/9.42/NVEncCore/NVEncFilterNvvfx.cpp ; https://github.com/rigaya/NVEnc/blob/9.42/NVEncCore/NVEncFilterCrop.cu ; https://github.com/rigaya/NVEnc/blob/9.42/NVEncCore/NVEncCore.cpp . No production changes or new CI run.
- Standalone M6T4 probe: one synthetic 640x360 24fps one-second PC BT.709 input, baseline and pre-normalized raw NUT producer runs sequentially, sample eight flat luma patches per frame without pixel conversion by stream-copy extracting raw packets, record original/generated parity, range tags and producer logs in Results ZIP. Local CPU fixture byte-exact roundtrip and raw NUT extraction/sampling passed; RTX GPU measurement NOT_RUN. No FGS settings or production source changed; B03 remains blocked pending actual producer level evidence. Next: return one Results ZIP; if candidate produces consistent TV levels, review S4 output range restoration before exposing PC compatibility. No separate BT.601 matrix.

- R02h M6T4 RTX4080 real producer result 2026-11-29 23:03, 47 frames each: baseline original [0,16,64,96,128,192,235,255], generated [16,16,64,96,128,192,235,235]; pre-AI `--vpp-colorspace range=full:limited` original/generated both [16,30,71,98,126,181,218,235], max error to TV=0. NUT range unknown on both, so explicitly set consumer Limited; no claim of lossless 8-bit range conversion or chroma verification.

### RL-R02i K7V2 · B03 first production candidate

- Q5L8 source compared to 3127c6e2: three docs-only commits; changed production files verified against source LF Git blob hashes. B03 PC SDR 8-bit BT.709 HEVC NVENC + NVEncC AI ordinary Overlay/no grain only: normalize PC→TV inside producer before AI, raw NUT consumer declares TV before P010 conversion, libplacebo outputs actual Full Range BT.709, CUDA/VUI PC. Preserve TV, HDR 10-bit, other routes and guards; no new workfile. This is not bit-exact PC→TV→PC; chroma and final PC output pending GPU check. Explicit PC yuv420p/yuvj420p with BT.709 tags only initially; non-709, high-depth, grain, SVP/FRUC and Expand remain gated. Actual producer flag derived in shared HEVC graph, not persisted. Windows CI and real production contract pending; then one real PC SDR file, 8s, AI 2x + dynamic Overlay, no grain, inspect logs and alternating levels/visual; GPU preview E01/E02 separately. No new branch/PR/Release.

- R02i K7V2 Windows CI 46276689365 全部 PASS，artifact 15316306381；生产源码 c74c7bb940893eae833a915b793feab1e9107258。编译、runner、生产 RuntimeAdapter（PC/TV graph + 实际 producer 参数 + NUT signal + VUI + guards）、旧反射契约及 Plate 契约均通过，完整源码打包通过。下一步：单一明确 8-bit PC BT.709 420 SDR 1080p 短片，HEVC NVENC + NVEncC AI 2x + 动态普通 Overlay、无颗粒/LUT/调色/Resize；确认启动预检无旧 PC 拒绝，日志 [RL-R02i]、producer colorspace full:limited、raw NUT limited、libplacebo range=full、输出 PC BT.709 Main10、双端退出及视觉无交替闪动。高级 GPU SDR PC 预览仍属 E01；不要用它作为 B03 准入判据。B02 已通过 PC PQ 动态，无需重复。E01 L0 补查：native renderer 已有 s_source_full 与 FULL levels、数字颗粒归一化参数；但 source-color 参数只接受 HDR，seek FFmpeg 的 scale range 由 s_hdr_transfer 门控，必须同步初次抽帧及 seek、LUT/Plate/预览图的实际语义，不能仅解除 C# 限制。C03 保持原高位深约束，E02 明确 BT.601 仍待处理。未创建分支/PR/Release。


### RL-R02j H8N4 · E01 PC SDR preview closes B03 UI blocker

- User 2026-11-29 23:25: K7V2 source 1080p SDR PC 29.97 31s HEVC.mp4, explicit 8-bit 420 BT.709 Full; after clearing the selected border, left-click opens `Source color format or size is not supported by this preview.` B03 encoding not yet run. Root cause: independent old `!full` gates in OpenFilmBorderSettings and OpenGpuAdvancedPreview, not source mismatch. K7V2 artifact proof and EXE SHA256 25d1ac3190cf67759c1741ba21ee4701023c87b7dda478ff34e9b8ba82c58017 verified; a0253e5f only docs after c74c7bb9, LF blob hashes checked.
- Reuse existing picture-filter contract and limited SDR viewer (same mechanism as HDR→SDR and PC Expand preview): real zscale PC→TV into 10-bit planar BT.709 for ordinary preview only; first frame and all seeks use exactly same filter. Source color defaults from existing G04c/ExpandSdrColorEligible, reject explicit non-709, contradictory range and unvalidated depth. No native viewer rebuild, no change to AI or production encoding or existing Expand/HDR/TV preview graphs. Existing advanced-preview AI border display limitation retained; border settings itself accepts AI enabled and previews source frame, not generated AI frames. Local FFmpeg 7.1.5 CPU exact Y tests 8-bit [0,16,64,96,128,192,235,255] -> [64,119,284,394,504,724,871,940], 10-bit [0,64,256,384,512,768,940,1023] -> [64,119,283,393,502,722,869,940]; zscale required (existing Stable supports it). No GPU/visual claim. CI and UI test pending; first reopen border settings after clear using same 8-bit PC file, seek/choose border with AI enabled; if normal, run original B03 8s encode. No repeat B02.

- R02j H8N4 Windows CI 46278742177 全部 PASS，artifact 15316844850，生产源码 0e9cea21ba200d2ec53992c7f72dee22db8a1689；原 B03 生产回归与 PC SDR 首帧/seek 实际转换契约通过。补充本地 FFmpeg 8/10-bit 八级 Y/U/V 数值测量与 zscale 范围转换预期一致。下一步仅同一 8-bit PC SDR 文件、AI 2x 开启，清除边框后重新打开设置，检查首帧与 seek、选择普通动态边框并开始原 B03 8 秒测试；确认色彩/亮度及编码日志。无需重新测 B02。E01 高级预览未实际模拟 AI 插帧，E02/C03 尚未实施。未建立分支/PR/Release。

- R02j H8N4 实机 2026-11-29 23:32–23:33，RTX4080 Stable，明确 PC BT.709 8-bit yuvj420p 1080p 29.97。边框设置重新可用，日志 USER_20181F37BAD00BABA413ABC98A1AAFDF_STATIC/WEAVE。实际截取8.074733s，B03 命中 [RL-R02i]，NVEncC 9.42 VPP 日志 range:full->limited 在 nvvfx-framegen 之前，YUV444→RGB32→YUV444→YV12；NUT consumer limited，P010 limited，libplacebo range=full，CUDA setparams full、VUI pc；HEVC Main10 PC BT.709 1920x1080 59.94，音频 copy，producer 483 frames /118.44fps，encoder_exit=0 producer_exit=0，总任务7.655s。B03 L3 编码 PASS，边框选择恢复；无用户单独视觉/音画同步确认，不冒充 PASS。无需重复编码。E01 高级预览与 10-bit PC 实机视觉仍未验。下一步 C03 高位深 HDR OpenSVPFlow 真实输入转换契约，随后 E02；保留原保护。

- 用户补充确认 R02j H8N4 B03 PC SDR AI 2x + 普通动态 Overlay 成片视觉正常、音画同步；代表性用例 L3/视觉/音画同步全部 PASS，不重复编码。E01 独立高级预览及 10-bit PC 视觉、C03/E02 仍按原计划验证。


### RL-R02k T4M7 · C03 P12 HDR OpenSVPFlow

- H8N4 artifact EXE SHA256 9f78f5db986f1fc5c838149a2be5e46306ab82f400f0a0eceac9994b24303030 matches CI proof 0e9cea21; compare to 221e7cc3 is three docs-only commits, edited production blobs verified. Read AGENTS, Route Liberation and Deep Dig cards; keep G07/FGSIM deferred. B03 L3/visual/audio confirmed.
- Preserve existing P10 producer and all SDR routes. New explicitly PC/TV BT.2020 NCL PQ/HLG P12 4:2:0 input uses shared policy plus actual BestSource format check; P8 analysis, P12 directly to P16 GPU render, P16 to P10 after SmoothFps; explicit CPU10 mode instead quantizes P12 to P10 before render. Both retain declared range and transfer, output 10-bit (not 12-bit preservation). Known PC/TV range required for P12, 422/444/16-bit unchanged. New Y4M consumer prefix declares actual P10 signal before format/resize/grade in HEVC/AV1/CPU cores; FFV1 intermediate signal if needed. Main HDR route tooltip and settings reflect 12→10. No plugin update, no additional intermediate; no silent 8-bit or software-encoder fallback.
- Runtime adapter asserts actual HEVC producer and consumer, PQ/HLG PC/TV GPU16/CPU10, shared policy, recursion/old state reset and prior guards; Python syntax check. CI pending; Linux has no VapourSynth runtime, actual BestSource/zimg/SmoothFps pixel output requires Windows GPU check. Package must include matching _OpenSVPFlow/FilmGrain_OpenSVPFlow.vpy alongside EXE and full source. Next first 8s actual P12 PQ/PC (or TV) HEVC PRESERVE GPU16 + OpenSVPFlow 2x, grain/LUT/grade/border off, check HDR status tooltip 12-bit input -> 10-bit output, log P12/P16/P10, output tags, frame count, vision/audio. No repeat of B03/B02. E02 and remaining independent E01 UI pending.

- R02k T4M7 Windows CI 46279807946 全部 PASS，artifact 15317109352，生产源码 67dc2f7df7061d6bfada02caaba6d0b238d29976；Python syntax, Windows build, R02k actual HEVC graph/producer and prior runtime/reflection/Plate contracts, complete source archive and paired vpy packaging PASS. GPU and VapourSynth pixel output NOT_RUN. 用户先替换 EXE 及同包 _OpenSVPFlow/FilmGrain_OpenSVPFlow.vpy，保留现有 DLL、.venv、配置；单一真实 12-bit PQ 420 BT.2020 PC 或 TV 文件，保持 HDR、GPU16、OpenSVPFlow 2x、关闭颗粒/LUT/调色/边框，8s。开始前确认主界面 HDR 保留状态的 tooltip 含 12-bit 输入 → 10-bit 输出；日志应见 P12/P16/P10。只需回传日志、色彩与音画同步。若没有 P12 素材，先准备合成测试源，不要求重复 P10 已验收路线。E02 L0 已定位：native SDR renderer 固定 BT.709 limited，当前两个预览入口仍有显式 BT.601 / unknown TV 门槛；下一阶段应复用 R02j picture-filter 将明确 601 真正转换至 BT.709 SDR（含 matrix/primaries/transfer），缺失项按 AGENTS 默认解释，首帧/seek 同步，不修改编码图。未创建分支/PR/Release。

- R02k T4M7 实机 2026-11-29 23:58，RTX4080 Stable，hevc_4k24P_rext_12bit_420_pq.mp4，3840x2160 24fps yuv420p12le TV BT.2020 NCL PQ，GPU16 OpenSVPFlow 2x，HDR PRESERVE；实际 vspipe P12 TV→P8 analysis/P16 GPU render/P10 output，GPU renderer active RTX4080，Y4M yuv420p10le 48fps，consumer 显式 TV/PQ/BT.2020，HEVC Main10 2160p48 TV PQ，FLAC copy；449 frames/10.80s (41.58fps)，encoder_exit=0 producer_exit=0，post-run validation passed，总耗时13.378s。用户确认色彩画面正常、音画同步；代表性 C03 L3/视觉/音画同步 PASS，不重复本用例。源含 mastering/CLL，日志未证明其输出保留，仍按原 HDR metadata 约束。VapourSynth 对新增 _ColorRange 两次发出弃用警告，建议 _Range；后续先核实新旧属性取值及现有版本接口再做最小修改，不能直接改名。CPU10/PC/HLG P12 尚无独立实机证据，下一项 E02。


### RL-R02l W3C8 · E02 BT.601/unknown SDR preview

- T4M7 artifact verified EXE SHA256 a1d43e2a1c9bf2995fed5b3de37162c440e45aef1b49ace3316217301e37059a / CI commit 67dc2f7d; e326cd30 comparison contains two docs-only commits. Production LF hashes matched archive. Read AGENTS/Deep Dig; C03 12-bit TV PQ GPU16 L3/visual/audio PASS; no repeat encoding.
- Native viewer fixed BT.709 Limited SDR display. Reuse R02j picture-filter contract in both ordinary border settings and advanced GPU preview. BT.601 SMPTE170M / BT470BG source matrix, primaries and transfer interpreted independently; zscale actual color and level transform to BT.709 TV planar P10, after existing bwdif for interlaced; missing/unknown/unspecified tags default independently to BT.709, unknown range TV except yuvj full; log defaults and route. No guess by dimensions; no relabel explicit 601 as 709. Existing PC BT.709 preview/fully tagged TV 709/Expand/HDR/production encoding unchanged; new format scope actual tested YUV 420/422/444 8/10/12, yuvj, NV12/P010/yuyv422; unsupported other matrices/transfers not admitted by new helper. Existing unrelated legacy fallback untouched. No new probes or native EXE replacement.
- Linux FFmpeg 7.1.5 CPU conversion tested real filter for 15 listed YUV formats with BT470BG primaries/transfer/matrix, plus SMPTE170M and mixed tags; all exit 0. Eight existing runner unit tests PASS. L1 new reflection contract exercises actual filter builder, per-field defaults, PC/TV/unknown, interlaced parity, identical initial/seek, invalid cases. GPU visual and actual UI NOT_RUN; Windows CI pending.
- C03 warning: VapourSynth R82 pinned by _OpenSVPFlow/README.txt and upgrade guide; official API https://vapoursynth.com/doc/apireference.html#reserved-frame-properties confirms _Range 1=full/0=limited, reversed from deprecated _ColorRange; replace only P12 SetFrameProps values accordingly; existing P10/SDR pipe untouched. Package paired .vpy. No branch/PR/release. Next single existing tagged BT.601 DVD source (prefer PAL 576i or NTSC), ordinary Overlay and advanced GPU preview with selected border, no encode, check first image and seek against same source in player; observe [RL-R02l] conversion log. Unknown tag check separately only if needed. Existing 601 encoding and Expand limitations not changed.

- R02l W3C8 Windows CI 46282273690 全部 PASS，artifact 15318517771，生产源码 bb3750efed0b5266ab2fc0c825ca52eb6699de9d。Python syntax、Windows build、actual preview filter/seek reflection contract、既有 runner/runtime/reflection/Plate 回归及完整源码打包均通过。补充 CPU FFmpeg 7.1.5 实际 TFF/BFF 720x576 抽帧测试八例全部成功（1244160 bytes P10），BT.601 SMPTE170M/BT470BG matrix-only PC/TV 四例的均匀色块 YUV 与独立 BT.601->RGB->BT.709 矩阵公式的整数码值完全一致；完整 PAL/NTSC primaries+transfer 路线实际执行成功，但未做独立完整色度参考或 UI 验收。第一轮只测一个明确 BT.601 源，普通 Overlay 边框设置/高级 GPU 预览、拖动 seek，不编码；记录 [RL-R02l]，若有缺失项则 [SDR defaults]。须同包替换 EXE 与 _OpenSVPFlow/FilmGrain_OpenSVPFlow.vpy；C03 新 _Range 取值已核对 API，未重新跑 GPU。保留原 Expand、编码约束和其它未测色彩格式，未创建分支/PR/release。


### RL-R02m J6P9 · E02 BT.470M 补充准入

- W3C8 实机边框设置被拒绝。MediaInfo 误报 AVC 50x16；用户独立 ffprobe（probesize/analyzeduration 100M）报告正常 MPEG2 720x480 29.97 BFF yuv420p TV，matrix=bt470bg, primaries=bt470m, transfer=bt470m，SAR 8:9。现有 CanSdr601OrDefaultPreview 明确拒绝 bt470m 原色/传输；此为已确认的准入遗漏，FGS 自身 probe 结果未单独证明。修复允许合法 bt470m 原色/传输，保留其它条件、实际 zscale 转换、首帧/seek、外扩和编码保护。Linux FFmpeg 实测 720x480 BFF、用户同色彩标签完整滤镜单帧 exit0；新增实际生产滤镜契约覆盖两种 601 matrix + bt470m primaries/trc，PC/TV/unknown 和 parity。Windows CI 待验。
- W3C8 artifact SHA256 ec5fecafda6efb74c94271bfcda4bb2c00fe311dfa71ba15344252c5c7ffabf4，EXE SHA256 a02652f4aee511b3261a0778e5960f7c753b98d41f7c2c14a194a0a4f46f0073 与 proof 一致，生产 commit bb3750ef，4539f092 仅 docs 后续；相关源码、测试、workflow、README/CHANGELOG blob 均与完整包 LF hashes 一致。下一步同一 VOB、外扩0、关闭插帧，边框设置首帧与 seek、高级预览、日志。若仍拒绝，核对默认 ffprobe/FGS 实际 probe 数据，不假定大 probe 等同生产。无新分支/PR/Release。

- R02m Windows CI 46283426939 全部 PASS，artifact 15318942671，生产 c69aeee2ce474242f4779b59e7b53da66e55cedc；下载 ZIP SHA256 aa96d6f4f03d348d65887f81199317b1681b41306349994b61859fbc67cbf919 已核对 API digest，proof GitCommit 一致。仅 EXE 有改动，VPY 与 W3C8 相同；同一 VOB 优先重验边框设置与 seek/高级预览，若失败按生产 ProbeEntries 原样获取实际探测 JSON。暂不扩大矩阵，不重复 C03/B03。

- R02m J6P9 实机 2026-11-30 00:24，用户确认两种 BT.601 素材均 OK；截图日志 [RL-R02l] SDR preview tv bt470bg/bt470m/bt470m -> BT.709 TV P10 (initial/seek; preview only)，以及 tv smpte170m/smpte170m/smpte170m -> BT.709 TV P10，VOB probe valid=True success=True。两种明确 BT.601 代表性 UI/视觉 PASS，不重复测试；缺失标签独立实机仍未验，不能将其标 PASS。未改生产编码、外扩保护。下一步单个 SDR-Untagged 素材检查预览及默认解释日志，不需要编码；顺带收敛 E01/C04 尚欠 UI 证据，随后复核总表剩余项目。

- R02m J6P9 实机 2026-11-30 00:26：用户截图 [SDR defaults] missing/unknown: color_primaries=bt709, color_transfer=bt709；[RL-R02l] SDR preview tv bt709/bt709/bt709 -> BT.709 TV P10 (initial/seek; preview only)。高级预览首次抽帧视频294ms、颗粒144ms，并行294ms；Grain Plate ProRes 定位及三次切换抽帧日志正常。缺失标签实机默认解释/初帧/seek PASS；截图未单独明示主观色彩确认，不额外声称视觉验收。已验两组明确 BT.601 不重复。下一步收敛 E01/C04 UI 欠项并复核 RL 总表。


### RL-R02m 收尾 / RL-R03 L0（2026-11-30）

- 用户确认 E01：1920x1080 HEVC Main10 29.97、4:2:0 PC BT.709，J6P9 高级 GPU 预览首帧、seek、色彩及黑白电平均正常。现有无效果预览入口拒绝打开，测试按要求启用扫描颗粒进入，不修改入口限制。C04：H264 PRESERVE 红色错误、AUTO 橙色 HDR→SDR 提示，UI PASS；未要求编码。保留 E02 缺失标签主观色彩未单独确认的记录。
- RL-R02 代表性验收阶段关闭，非全组合放行：B01/C02 PC PQ 视觉/主观音画同步、B02 HLG/静态实机及客观电平、B07 BT.601 外扩、C03 PC/HLG/CPU10 实机与新版 _Range GPU 复验，均无独立实机证据，延期或保留原限制；不重复已验收组合。C04 本次只验主界面。G07/FGSIM 继续延期。
- 上传 J6P9 ZIP SHA256 aa96d6f4f03d348d65887f81199317b1681b41306349994b61859fbc67cbf919 与 CI artifact 15318942671 一致，EXE SHA256 9f5c0bd5a664b18799485f20481bee3c7a310e4163295bdf7404ef009a6756e9 与 proof 一致，完整源码 ZIP CRC PASS；生产 c69aeee2ce474242f4779b59e7b53da66e55cedc，HEAD b4449f047 之间仅三个专项文档提交。Windows CI 46283426939 全部 PASS。
- RL-R03 分组：A13/A08/A09/A14 GPU transport/组合；A10/A11/A12 Digital Grain（A12 不适用）；B04/B05/B06/B08 边框；C01/C08/C09/E06 位深及硬解；C05 FGSIM Deferred。优先 A13：独立 GPU LUT 当前 NormalizedFilter + Download，与已验收 G04c CUDA 尾链、能力探针及 BuildHevcArgs 兼容性对照；A14 初查生产 SelectTunedAutomatic 仅 Hable 自动 Vulkan、Spline/BT.2390 Vulkan-only，Mobius 等仍选 CPU，不能以预览支持宣称生产已实现。保留算法语义，待专项审查。下一步先 A13 L1/L2，未修改生产代码。

### RL-R03a · A13 · K8V3

- 基线 R02m J6P9：完整 Artifact SHA256 与 CI 46283426939 一致；生产 c69aeee2ce474242f4779b59e7b53da66e55cedc，开工 HEAD b438aaa926b5b2beafa9c0d83cddc9658a9f2d51，仅 TODO 差异。
- L0：独立 GPU Normalized LUT 生产图只替换末端 `hwdownload,format=p010le` 为既有 `hwupload=derive_device=cuda`；复用 G04c P010 CUDA HEVC 能力、两项设备标志及现有 NVENC 硬件帧参数。LUT 算法、强度、PC/TV、缺失标签解释、时间轴、四档预览、其他组合与 CPU LUT 保持。GUI 复用 LUT 强度下提示行，缓存 canonical CUBE 判断，不新增硬件探测。
- L1/L2：原实际生产图契约增加 TV/PC、缺失标签、0% bypass、CPU/能力失败保护、编码参数检查；Runner 的匹配版本 lut-gpu 现要求 CUDA 直通，实际执行与计划均检查。Python 单元测试 8/8 PASS、plan-only PASS；Windows CI 与实机待验收。首测仅普通 1080p SDR BT.709 5–10s 单文件，HEVC、原帧率、软件解码、关闭颗粒与其他处理、标准 CUBE 75%；先看 LUT 强度下 GPU LUT · Vulkan → CUDA 直通，再编码并核对实际日志及画面/标签/音画。
- A14 审查：SharedHdrPreprocessCore.SelectTunedAutomatic 仅 Hable 及 RequiresVulkan 的 spline/BT.2390 进入 Vulkan，Mobius 生产仍走 CPU；暂不改动，不能依据预览关闭。其他 RL-R03 组合未实施。
- L2 PASS：Windows run 46286086754，生产 738e7f80c45b933d796122bc02bc176a6638dc4a，全部实际生产契约和编译通过。Artifact 15319294163，SHA256 579503564f1dc37bb421ca29fcc20c9eeeee840090978b0db26a511e952b12d3，K8V3 完整源码与 EXE 由同一 CI 生成；EXE SHA256 记录于包内 RL_R03a_CI_PROOF.txt，尚未重新本地下载核验。唯一下一步：A13 单文件 L3 及 UI 预判；通过后再决定 PC/缺标签及性能的最小回归范围。不关闭 A13。
- L3 首测 PASS（2026-11-30 00:56，RTX 4080，Stable FFmpeg 9.1，K8V3）：1080p SDR BT.709 TV H264 23.976，MIL-Fury 75%，颗粒/硬解关闭，原帧率，HEVC MKV。GUI LUT 强度下直通提示已截图确认；实际生产日志 [G04c] LUT=GPU Normalized; LUT transport=Vulkan -> CUDA -> NVENC，libplacebo P010 后 hwupload=derive_device=cuda，尾部 setpts，无 hwdownload、无 -pix_fmt，设备标志 disable_multiplane=1,disable_host_image_copy=1；Main10/TV/BT.709/23.976，Opus copy，特殊字符路径成功，exit=0；实际截取 8.098417s，任务 3.014s、队列 3.069s。用户确认画面、色彩、音画同步正常；用户约定此后实机日志未注明异常即默认视觉及音画正常，不重复追问。下一步仅补 PC BT.709 / SDR 缺失色彩标签（有 PC+Untagged 则合并成一个用例），保持其它参数、先预判后编码；4K 吞吐另择有决策价值的同条件对照，不重复本次 TV 正常标签样本。
- A13 L3 边界回归 PASS（2026-11-30 00:59，K8V3）：1080p SDR 10bit PC HEVC 29.97、2160p SDR-Untagged VP9 23.976，VEL Warm Film 75%，HEVC MKV，均实际 libplacebo P010 -> hwupload=derive_device=cuda -> setpts -> NVENC，无末端 hwdownload；PC 保持 full/pc，4K 缺 primaries/trc 正确解释为 BT.709，TV 保持 limited/tv；输出均 Main10、原尺寸/帧率、音频 copy，队列 2/2 exit=0，failed=0，not_run=0，6.872s。用户按约定未报告视觉或音画异常。A13 代表性功能验收关闭，不重复三组，不宣称已量化吞吐提升。唯一下一步 A08 L0，按实际生产图分离几何/时间轴/调色组合准入，优先最小可复用几何路径，不同时放开所有组合。

### RL-R03b · A08a · M7Q4

- A08 L0：ResizeCore 已有 Lanczos/EWA Vulkan 缩放及软件帧回读，不能仅放开 G04c/G06c 的准入，否则 NormalizedFilter 会丢失 Resize 前缀，Crop/字幕等后置 CPU 滤镜也会破坏 CUDA 尾部；AUTO FPS、调色、HDR 合并图分别审查。首个候选仅普通 SDR BT.709/缺标签、HEVC、Grain Plate、Lanczos Resize，无 LUT/插帧/裁剪/字幕/调色/边框/硬解。保持 Resize 原图、尺寸、SAR、颗粒尺寸处理及时间轴，只将既有 Plate 最末回读换为 G04c CUDA 尾链；Resize 前段仍有回读，非全链零回读。GUI 同共享资格及现有 Plate 提示行，明确 Resize 原路线。其它 Resize 算法及组合保持原图。真实生产图契约要求关闭能力与开启能力的图只有尾部差异，并检查保护、NVENC 参数。Windows CI 和单文件 L3 待验。选择此小步以避免一次放开全部几何及帧率组合；先测 1080p→720p Lanczos + Plate（无 LUT），预判提示 Plate → CUDA 直通 · Resize 原路线，再编码 8 秒。
- L2 PASS：Windows run 46287476427、生产 5334255d8428949778b4661a5939d9dcd6ba670a，编译、既有契约及新增 A08a 实际生产图契约全部通过；Artifact 15320277723，SHA256 e4c76622a5cc6692ec43a8b6afdc925ca01cb88c4fc271a1df58d1f7fb6a1a9a。EXE 和完整源码同一 CI 生成，内部 EXE hash 尚未独立下载复核。唯一下一步 M7Q4 单文件预判+L3；A08 尚未关闭。
- M7Q4 L3 首测 PASS（2026-11-30 01:11）：1080p AV1 SDR TV BT.709 23.976 -> 720p Lanczos + Agfa CT Precisa 1080p Plate 80% -> HEVC Main10，实际 scale_vulkan 1280x720 / blend_vulkan / CUDA 尾链，原 Resize 回读保留，AAC copy，exit=0，5.345s，用户无视觉异常。发现未启用剪裁但勾选缩放后剪裁时不显示直通，取消即恢复。源码确认 A08a 额外 !ResizeCore.CropAfter(s) 阻断 dormant 配置；FG_CINEMATIC_FRAME 已由共享准入拒绝实际启用 Crop/Bars。

### RL-R03c · A08a 修复 · T9N2
- 最小修改：只删除 A08a 额外 CropAfter 开关限制，保留实际 Crop/Bars、几何、其他组合保护，GUI/CLI 共用同一判断。契约检查剪裁关闭且保留非零剪裁边距/顺序时与原直通图完全相同；实际后剪裁时仍有 crop 且禁止直通。ResizeCore 和 CinematicFrameCore 不改。Windows CI 待验；优先同一文件、剪裁关闭而缩放后剪裁勾选，预判恢复后编码一次验证，不重复 M7Q4 正常组合。
- L2 PASS：Windows run 46288422593、生产 73366eefccabf20f99263a21f745af5078aa20cb，编译及所有生产契约通过；Artifact 15321132563，SHA256 f9008a41df305a557bd8d8922ebefd839cbeec96bc2f1e3ac4d208df4a131cdf。内部 EXE hash 尚未独立下载复核。唯一下一步：T9N2 同一文件、剪裁关闭但后剪裁勾选，先预判直通，再编码 8 秒。A08a 修复实机待验。
- T9N2 L3 PASS（2026-11-30 01:16）：同一 1080p AV1、720p Lanczos、Agfa Plate 80%、关闭剪裁而保留后剪裁选项，实际 A08a CUDA 尾链，Main10/BT.709 TV/1280x720/23.976、AAC copy、exit=0、3.268s，未报告视觉异常。A08a 及 dormant crop 修复关闭；不重复测试。

### RL-R03d · A08b · H8P6
- L0：ResizeCore.BuildFilters 的 EWA_SHARP 使用既有 Vulkan libplacebo（ewa_lanczossharp/ewa_lanczos）及回读，EWA_SHARP_HQ 使用既有 4:4:4 中间格式、antiringing=0.6、blue dithering 及转换。两者均在 Plate 前完成，沿用原生产图与工具检测，放开共享 ResizePlateTransportEligible 的两种算法，末端复用 A08a CUDA 传输。真实生产图契约分别比较能力关闭/开启，只允许末端差异；检查 HQ 专属参数、尺寸和 NVENC。实际 Crop、AUTO FPS、其他组合保护不变。先同一 1080p AV1 -> 720p EWA Lanczos SharpHQ + Plate 单文件，预判提示与 A08a 相同，8 秒；通过后补普通 EWA（不同内部图），不重复 Lanczos。Windows CI 待验。
- L2 PASS：Windows run 46288817408、生产 9cca4b7e49d2d2884384d0e7cc983e96ebcc3e5a，编译及全部生产契约通过；Artifact 15320669293，SHA256 7434a19f5a0bfb66eea81649b8038fd1dde4e7a07f320603ada476bdb0f0ca3b。内部 EXE hash 尚未独立下载复核。唯一下一步 H8P6 SharpHQ 单文件预判+L3，普通 EWA 待后续补验；A08b 未关闭。
- H8P6 L3 PASS（2026-11-30 01:22）：同一 1080p AV1、720p、Agfa Plate 80%，SharpHQ 和普通 EWA 均真实 Vulkan blend -> CUDA -> HEVC，保留各自原滤镜及 HQ 4:4:4/antiringing/dithering，Main10/BT.709 TV/1280x720/23.976、AAC copy、exit=0，3.479s/3.637s，无视觉异常报告。A08b 关闭，不重复测试。

### RL-R03e · A08c · Q6M8
- L0：ResizeCore 已将前/后实际 Crop 放入 resize.Prefix，并清空 frame.Filter；Plate 使用 resize.Width/Height。仅当共享判定确认实际 Crop 已消化、无残余 frame.Filter、非黑边时，放开既有 A08 CUDA 尾链。保持 Resize/Crop/Plate 算法及顺序，实际滤镜图契约比较能力开关，覆盖前剪裁、后剪裁、奇数偏移的 4:4:4 路线，保留 Crop-only 与黑边限制。先同一 1080p AV1 -> Lanczos 720p -> 后剪裁 L8/T12/R8/B12 -> Plate 80%，预判 1264x696 CUDA 直通，编码 8 秒。Windows CI 待验。
- L2 PASS：Windows run 46289539424、生产 851746ad4cf7dd93cf27ea746a31c5f02dbb3587，编译及全部生产契约通过；Artifact 15321219298，SHA256 042a24a6db4185f19b7e1333b9ce41a12d2fadd1e575db80f5840ea9f3f0c83d。内部 EXE hash 尚未独立下载复核。用户已下载 Q6M8，下一步后剪裁单文件预判+L3；A08c 未关闭。
- Q6M8 L3 后剪裁首测 PASS（2026-11-30 01:28）：1080p AV1 23.976 -> Lanczos 1280x720 -> Crop L8/T12/R8/B12 1264x696 -> Agfa Plate scale_vulkan 1264x696 80% -> blend_vulkan -> CUDA -> HEVC Main10 BT.709 TV，SAR 1:1，AAC copy，exit=0，3.196s，无视觉异常报告。下一步同一 Q6M8 补前剪裁及奇数偏移后剪裁两种不同实际几何图，先看直通提示，后编码；已验后剪裁偶数偏移不重复。
- 用户实测 GUI 输入奇数剪裁边距自动偶数对齐；取消奇数偏移 GUI 实机用例，不改现有 UI。奇数偏移仅有 CI 生产图契约覆盖，不宣称 GPU 实机验证。下一步只补前剪裁 L8/T12/R8/B12，其他参数不变。
- Q6M8 L3 前剪裁 PASS（2026-11-30 01:30）：L8/T12/R8/B12 -> 1904x1056 -> Lanczos 1280x710 -> Plate scale_vulkan 1280x710 -> CUDA -> HEVC，Main10/BT.709 TV/23.976/SAR1:1、AAC copy、exit=0、2.534s，无视觉异常报告。A08c GUI 可达前/后剪裁关闭；奇数偏移仅 CI 契约 PASS。

### RL-R03f · A08d · V4R7
- L0：AUTO FPS 由 NativeHevcCore.TryResolveAutoFps 产生既有前置 fps 滤镜，Plate 使用同 target，SharedOrdinaryTimelineCore 现有逻辑去掉 -r、passthrough、还原 A/V delay。仅普通 SDR BT.709/缺标签 HEVC 无 LUT Plate（有/无已支持 Resize/Crop），共享资格复用实际 FPS 解析，保留前置转换和时间轴，不放开 LUT/HDR/FRUC/调色等。实际生产契约覆盖 59.94->23.976、25->24、23.976 保持，有/无 Resize，能力关闭/开启图只允许 CUDA 尾部差异。首测 1080p SDR 59.94 或 29.97、AUTO FPS、Plate 80%、无 Resize/Crop/LUT/插帧，预判 GPU 直通后编码 8 秒；Windows CI 待验。
- L2 PASS：Windows run 46290363821、生产 42bcb6cf428ed682c1c3e9c4c3d141af061c7478，编译及全部生产契约通过；Artifact 15321762084，SHA256 882d462eee6d2d4ac6b0849ff452aeb0a459a2c789194604d0ae70f58b2882c3。内部 EXE hash 尚未独立下载复核。下一步 V4R7 59.94/29.97 AUTO + Plate 单文件预判及 L3，A08d 未关闭。
- V4R7 L3 首轮 PASS（2026-11-30 01:41）：1080p SDR BT.709 TV H264 29.97/59.94，两项 AUTO -> 24000/1001，实际源和 Plate fps=24000/1001，blend_vulkan -> CUDA -> HEVC Main10，原时间轴补偿及 AAC copy，2/2 exit=0、failed=0、not_run=0，队列 4.020s，无视觉异常报告；MP4 UDTA retry 非致命且发生在源解封装。下一步同一 V4R7 仅补另一帧率族及已开放 Resize 组合，选 25fps SDR -> AUTO 24 + Lanczos 720p + Plate；不重复 29.97/59.94 原尺寸。A08d 尚未关闭。
- V4R7 L3 补测 PASS（2026-11-30 01:44）：1080p SDR BT.709 TV 25 -> fps=24 -> Lanczos 1280x720 -> 24fps Plate scale_vulkan -> blend_vulkan -> CUDA -> HEVC Main10、AAC copy，exit=0、2.729s，无视觉异常报告。A08d 代表性实机关闭，不重复测试。

### RL-R03g · A08e · N6K3
- L0：GPU Normalized LUT 在普通 AUTO+Plate 原受空 fpsFilter 门槛，不能仅解除限制（原 GPU 图忽略 fpsFilter）。仅无 Resize/Crop/调色/插帧/硬解的普通 SDR HEVC Native Plate，复用 AUTO 解析和 G04c canonical GPU LUT，将已有 fpsFilter 前置于 NormalizedFilter，采样图同样保留 fps，Plate 用同 target，输出标签及时间轴保持。GUI Plate 提示用共享资格及 canonical 检测；CPU LUT、能力不足、其它组合保留旧路线。真实生产契约对比 SOURCE 23.976 与 AUTO 29.97->23.976 图，除 fps 前缀及随机 CUBE 文件名外一致，覆盖 TV/PC、CPU 和能力不足。首测 1080p SDR 29.97、AUTO、GPU LUT 75%、Plate 80%、无 Resize/Crop，预判直通后编码 8 秒并看色彩。Windows CI 待验。
- L2 PASS：Windows run 46291534591、生产 ad994c610c81606e293e4712c0ec3eb1b86b94e4，编译及全部生产契约通过；Artifact 15322680845，SHA256 b96fbcf188716bfd655b059942b739448fca3cb541ce4fba7bdfd9b390c6ef45。内部 EXE hash 尚未独立下载复核。下一步 N6K3 AUTO + GPU LUT + Plate 29.97 单文件预判及 L3，A08e 未关闭。
- N6K3 L3 首测 PASS（2026-11-30 01:50）：1080p SDR TV BT.709 H264 29.97 -> fps=24000/1001 -> GPU Normalized VEL Warm Film 75% -> Agfa Plate 80% 同尺寸同帧率 -> blend_vulkan -> CUDA -> HEVC Main10，BT.709 TV、AAC copy、exit=0、2.464s，无视觉异常报告。下一步仅补 PC 全范围及另一 AUTO 帧率族的代表性用例（优先 PC 30/60/25fps，如无则 PC 29.97/59.94），原尺寸、GPU LUT+Plate；通过后关闭 A08e。不得重复 TV 29.97。
- N6K3 L3 PC 补测 PASS（2026-11-30 01:53）：1080p PC BT.709 30fps yuvj420p H264（文件名误写 HEVC）-> fps=24 -> GPU Normalized VEL Warm Film 75%（range=full）-> Agfa Plate 80% -> Vulkan blend -> CUDA -> HEVC Main10 PC 24fps，AAC copy，exit=0，2.326s，无视觉异常报告。swscale deprecated pixel format 为旧 yuvj420p 非致命提示，输出 PC 标签正确。A08e 代表性实机关闭，不重复测试。

### RL-R03h · A08f · P7J4
- L0：复用已验收的 Resize/Crop 软件帧输出前缀及 A08e GPU Normalized LUT/Plate CUDA 尾链。只放开普通 SDR HEVC Native Plate + canonical GPU LUT + 既有三种 Resize 算法、已前置处理的 Crop、SOURCE/KEEP/AUTO；保留原 Resize 前缀及顺序、HQ 参数、帧率、Plate 尺寸，缺失 SDR 标签在 Resize 前解释，输出沿用 G04c 标签。CPU LUT、残留黑边、调色/其它组合保持原图。不宣称全链零回读。CI 真实生产图对比无 LUT 原 Resize 前缀、TV/PC、三种算法、AUTO、前置后剪裁、CPU/能力保护及缺标签。先用 1080p SDR TV 29.97 H264、AUTO、Lanczos 720p、VEL Warm Film GPU 75%、Plate 80%，无剪裁，8 秒，预判 Plate → CUDA 直通 · Resize 原路线；实机核验色彩。Windows CI 待验。
- L2 PASS：Windows run 46292351446、生产 94f71194bc080de8885c886c91e0a15578650def，编译及全部生产契约通过；Artifact 15322796687，SHA256 3b479ddbd9b0ef15b90ea61992bd3a08098ff58273b8dd32e0dc68b099f4f534。内部 EXE hash 尚未独立下载复核。下一步 P7J4 AUTO + Lanczos 720p + GPU LUT + Plate 单文件预判及 L3；A08f 未关闭。
- P7J4 L3 首测 PASS（2026-11-30 02:03）：1080p SDR TV BT.709 H264 29.97 -> fps=24000/1001 -> Lanczos 1280x720 -> VEL Warm Film GPU Normalized 75% -> Agfa Plate 80% scale_vulkan 1280x720 -> blend_vulkan -> CUDA -> HEVC Main10 TV 23.976、AAC copy、exit=0、2.440s，无视觉异常报告。02:02 首次 LUT=off 仅命中 A08d，不计 A08f。下一步同一 P7J4 用 PC 30fps + AUTO + EWA_SHARP_HQ 720p + 后剪裁 L8/T12/R8/B12 + 同 LUT/Plate，合并验证不同色彩范围、HQ 4:4:4 与 Crop 衔接，不重复普通 Lanczos；A08f 未关闭。
- P7J4 L3 PC/SharpHQ PASS（2026-11-30 02:04）：1080p PC BT.709 30fps yuvj420p H264 -> fps=24 -> EWA_SHARP_HQ 1280x720（antiringing=0.6/dithering=blue/yuv444p10le）-> GPU Normalized VEL Warm Film 75% range=full -> Agfa Plate 80% -> CUDA -> HEVC Main10 PC 24fps，AAC copy，exit=0、3.170s，无视觉异常报告。实际图无 crop，未覆盖 Crop + LUT；不判定 Crop 代码失败。下一步同一 P7J4 仅启用实际剪裁并确认预判 1264x696，保持其余参数，补该组合；A08f 未关闭。
- P7J4 L3 后剪裁补测 PASS（2026-11-30 02:05）：1080p PC BT.709 30fps -> fps=24 -> SharpHQ 1280x720 -> Crop L8/T12/R8/B12 1264x696 -> VEL Warm Film GPU Normalized 75% full -> Agfa Plate 80% scale_vulkan 1264x696 -> blend_vulkan -> CUDA -> HEVC Main10 PC 24fps、SAR1:1、AAC copy、exit=0、2.635s，无视觉异常报告。A08f 代表性实机关闭，不重复测试。剩余 A08 调色及 HDR 组合需单独审查。

### RL-R03i · A08g · T8K5
- L0：BridgeRequestPreparationCore 已把激活的调色配方与基础 LUT 合成 BT.709 33³ LUT（节点限制 [0,1]、强度100），然后清除传统色彩校正开关；原 G04c 共享准入因配方/OriginalLutKey 阻止 GPU Normalized。仅普通 SDR HEVC Native Plate 接入已合成 canonical cube；GUI 预判基于实际配方、文件存在及共享限制，不在 timer 生成 cube，生产必须存在 bridge 标记/100%/校正已消化并通过真实 canonical 校验。复用已验收 FPS/Resize/Crop 顺序，CPU 精确及其它路线保持。调色变换、cube 生成、基础 LUT 合成、HDR 与传统 eq/hue 不改。CI 契约走真实 BridgeRequestPreparationCore.TryPrepareCore，覆盖纯调色和基础 LUT 合成、TV/PC、SOURCE/AUTO+Resize、CPU 和能力保护，未合成状态不放行。首测普通 1080p SDR BT.709、HEVC、保持帧率、Plate80%、GPU LUT 模式、仅调色（对比度+10），无基础 LUT/Resize/Crop/插帧，8秒；先看颗粒强度下方 GPU 直通 · 同尺寸，再编码并确认色彩。Windows CI 待验；用户休息，实机待其返回。
- Windows run 46293697545 编译/旧契约 PASS，新增调色契约失败：测试反射错误地查找文件同名 BridgeRequestPreparationCore.TryPrepareCore，实际入口为 NativeExecutionPreparationCore.TryPrepareCore，GetMethod 返回 null。仅修正测试反射类名并打印完整异常；生产代码不改。测试包后缀改 K5V8；重新 Windows CI 待验。
- L2 PASS：Windows run 46293838506、HEAD f096b3bb7003514d8fb210237f6ad0c5ec164d33，编译及全部生产契约（含真实 NativeExecutionPreparationCore 调色合成）通过；Artifact 15322528806，SHA256 5913762dd8161b56b8b6a64c2f811e41ae1260972b93f55227a62bbadb3afffa。内部 EXE hash 尚未独立下载复核。K5V8 实机 L3 待验；用户休息。首测纯 SDR 调色（对比度+10）、GPU LUT 模式、无基础 LUT、Plate80%、保持原帧率、无 Resize/Crop/插帧、8秒，先看颗粒提示。
- A08 后续 HDR 预审（仅 L0）：G06cHdrCore.TryApply 同时删除 tone map 下载、Plate 前上传与最终下载，且拒绝任何剩余 hwdownload；MergeEncodeArguments 在旧图前拼接 tone map 及 PTS 处理，末尾保留 select 去除重复 PTS。Resize/LUT/eq/hue 需要软件帧，不能直接放开当前 G06c 准入。候选拆分为保留 HDR→SDR/软件前缀、仅改 Plate 最终边界，保留 SelectTunedAutomatic 的实际探测及 Hable 已有回退；按合并后生产图核验尾部及时间轴，另立小步，不混入 K5V8。A14 Mobius 等仍须单独核验算法语义。未改 HDR 代码。
- K5V8 L3 首测 PASS（2026-11-30 10:17）：1080p SDR TV BT.709 H264 29.97 SOURCE，纯调色配方 0,10,0,0,0,0,0,0,0,0,0,0 -> 33³ composed LUT -> GPU Normalized -> Agfa Plate 80% 同尺寸 fps=30000/1001 -> blend_vulkan -> CUDA -> HEVC Main10 TV 29.97、AAC copy、exit=0、2.857s，输出 _CC_1423debf_G，无视觉异常报告。下一步同一 K5V8 补 PC 30fps + AUTO + Lanczos 720p + 原调色配方 + 基础 VEL Warm Film 75% + Plate80%，确认实际 GPU 合成 LUT、尺寸、PC 标签与画面；通过后关闭 A08g。不重复已验收纯调色路线。
- K5V8 L3 PC/Resize PASS（2026-11-30 10:19）：1080p SDR PC BT.709 H264 30fps -> Lanczos 1280x720 -> 33³ composed GPU Normalized range=full -> Agfa Plate 80% 30fps scale_vulkan -> CUDA -> HEVC Main10 PC 30fps、AAC copy、exit=0、3.512s，无视觉异常报告。实际保持30fps，AUTO 未覆盖；BuildLutNamingSuffix 对合成调色统一使用 _CC_ 配方哈希，文件名不能证明基础 LUT 是否启用，日志也未记录基础 LUT。下一步保持同一 K5V8 及其余参数，确认 AUTO 与基础 LUT 启用（主窗截图），输出24fps，再编码一次；不判定为生产代码失败。A08g 尚未关闭。
- K5V8 L3 AUTO 补测 PASS（2026-11-30 10:21）：1080p PC BT.709 H264 30 -> fps=24 -> Lanczos 1280x720 -> 33³ composed GPU Normalized LUT full -> Agfa Plate 80% 24fps scale_vulkan -> CUDA -> HEVC Main10 PC 24fps、AAC copy、exit=0、2.489s，无视觉异常报告。首次因同名输出存在停止，重试成功。基础 LUT 名称/强度未在日志独立记录，不能由 _CC_ 哈希推断；真实 bridge 的基础 LUT 合成已通过 L2 契约。A08g 代表性直通 L3 关闭，不重复测试。
- 独立待修：合成调色 BuildLutNamingSuffix 仅哈希调色配方，不区分基础 LUT/强度，可能导致不同合成效果同名输出；本轮碰到已存在保护，但不能仅凭日志断言既有文件的参数不同。后续审查各编码核心命名及合成 LUT 日志，避免混入 HDR 直通改动。
- 用户补充视觉验收：10:21 输出明显具有 VEL Warm Film LUT 效果，确认基础 LUT 已实际生效；A08g 的调色+基础 LUT+AUTO+Resize+Plate 组合视觉通过。

### RL-R03j · A08h · H7Q2
- L0：基线 K5V8 f096b3bb7003514d8fb210237f6ad0c5ec164d33 到 c9009d16741f22afa5abcfc439268f3cfd0cf5c0 只有 TODO 更新。复用 G06c 源信号及曲线门槛、A08 Resize/Crop/AUTO 共享准入与 G04c PlateDirectGraph。HDR→SDR + Native HEVC Plate + Resize 只替换尾端；原 tone map（含已有 Hable CPU 过滤回退）、Resize、Crop、FPS、色彩、EOF select 与 PTS 保留；MergeEncodeArguments 重绑定 Vulkan 时仅对已具备直通尾及对应标志的 Plate 图保留两个互操作标志。HDR LUT/调色/黑边/插帧及现有 G06c 全直通不改。测试真实 NativeHevcCore 计划与实际 MergeEncodeArguments，对比 PQ/HLG、TV/PC、SOURCE/AUTO 及 Hable 原 CPU/GPU 前缀、最终标签/时钟，另覆盖 SharpHQ 后裁剪及保护条件。首测 HDR PQ 1080p 或 2160p、Hable 转 SDR、保持原帧率、Lanczos 720p、Plate80%、关闭 LUT/调色/剪裁/插帧，8s；预判 Plate → CUDA 直通 · Resize 原路线。CI 待验；不宣称 HDR 至编码全链无回读。
- L2 PASS：Windows run 46341584212、生产 f4721f2c83fecbcf0a1c83fcb9cac654315178f7，编译及全部生产契约通过；Artifact 15342242524，SHA256 ac271b93e7a2ab974aa17a24cebf34313d7d4cff1f2a9ddbc50badc46b9d9aba。内部 EXE hash 尚未独立下载复核。H7Q2 实机 L3 待验；先单文件 HDR PQ Hable 转 SDR + SOURCE + Lanczos 720p + Plate 80%，关闭其它效果，8秒；先看 Plate → CUDA 直通 · Resize 原路线，核查实际合并图保留 HDR/Resize 前缀及 select/时钟，仅末端 CUDA、BT.709 TV HEVC Main10。A08h 未关闭。
- H7Q2 L3 首测 PASS（2026-11-30 10:39）：1080p PQ TV BT.2020 HEVC Main10 59.94 SOURCE -> Vulkan Hable peak_detect=1/gamut_mode=clip -> 原 HDR 元数据清理/SDR TV BT.709 -> Lanczos 1280x720 -> Agfa Plate80% scale_vulkan -> blend_vulkan -> CUDA -> 原 select/PTS -> HEVC Main10 TV 59.94、AAC copy、exit=0、5.770s，无视觉异常报告。实际 Vulkan 设备双标志、HDR 合并前缀及 Resize 回读保留正确。下一步同一 H7Q2 仅补 HLG + AUTO + SharpHQ 720p + 后剪裁 L8/T12/R8/B12 + Plate80%，Hable 转 SDR，关闭 LUT/调色/插帧，8秒；预判 1264x696 Plate → CUDA 直通 · Resize 原路线，按素材 AUTO 帧率族核验输出。通过后关闭 A08h，不重复 PQ 首测。
- H7Q2 L3 HLG 高覆盖补测 PASS（2026-11-30 10:42）：1080p HLG TV BT.2020 Main10 50fps -> Vulkan Hable/SDR metadata cleanup -> fps=24 -> SharpHQ 1280x720（antiringing=0.6/dithering=blue/yuv444p10le）-> Crop L8/T12/R8/B12 1264x696 -> Agfa Plate80% fps=24/scale_vulkan 1264x696 -> blend_vulkan -> CUDA -> 原 select/PTS -> HEVC Main10 BT.709 TV 24fps、SAR1:1、AAC copy、exit=0、4.914s，无视觉异常报告。A08h 代表性实机关闭，不重复 PQ/HLG Resize 测试。

### RL-R03k · A08i · C9M4
- L0：H7Q2 f4721f2c83fecbcf0a1c83fcb9cac654315178f7 到 57203d986194591bfbdb1671e1918d36be3b1e59 仅 TODO。HDR→SDR 普通 HEVC Native Plate 的已存在软件 eq/hue、tetrahedral LUT、真实 bridge 合成调色均在 Plate 上传前运行；复用 A08h 合并图设备标志及 G04c CUDA 尾替换，保持 CPU/GPU LUT 选择的原有 HDR 实际处理方式（仍为 CPU tetrahedral），不引入 GPU LUT 算法或改变 HDR 保留。共享准入覆盖 SOURCE/KEEP/AUTO、既有 Resize/Crop；CI 对比实际 LUT/合成调色/传统 eq+hue 图、CPU/GPU 偏好、真实 HDR merge 前后除尾外一致、BT.709 TV。首测 1080p PQ Hable 转 SDR、HEVC、保持原帧率、VEL Warm Film 75%（CPU 精确）、Plate80%、无 Resize/Crop/插帧/调色，8秒；预判 Plate → CUDA 直通 · 调色/LUT 原路线。Windows CI 待验。
- L2 PASS：Windows run 46342938350、生产 ad8ad494d195072d377aa5c0416cea3ee8082343，编译及全部生产契约通过；Artifact 15342414908，SHA256 4ae236da93de127433d39100b5a0e9fa0a52fc6767605a54ae2b539d03da9882。内部 EXE hash 尚未独立下载复核。C9M4 实机 L3 待验，按上述首测单文件参数；预判 Plate → CUDA 直通 · 调色/LUT 原路线，实际 LUT=CPU tetrahedral，A08i HDR -> SDR/color/LUT unchanged; Plate tail only，BT.709 TV Main10。未关闭 A08i。
- C9M4 L3 首测 PASS（2026-11-30 11:00）：1080p PQ TV BT.2020 Main10 59.94 SOURCE -> Vulkan Hable -> SDR BT.709 TV metadata cleanup -> VEL Warm Film75% CPU tetrahedral -> Agfa Plate80% 同尺寸 -> blend_vulkan -> CUDA -> 原 select/PTS -> HEVC Main10 TV 59.94、AAC copy、exit=0、6.143s，无视觉异常报告。下一步同一 C9M4 用 1080p HLG 50fps、Hable 转 SDR、AUTO 24fps、Lanczos 720p、VEL Warm Film75% CPU 精确 + 调色对比度+10、Plate80%、无剪裁/插帧，8秒；预判 Plate → CUDA 直通 · Resize 原路线。覆盖真实合成调色与 LUT、HLG/AUTO/Resize，成功后关闭 A08i，不重复单 LUT 测试。
- C9M4 L3 HLG 补测 PASS（2026-11-30 11:02）：1080p HLG TV BT.2020 Main10 50fps -> Vulkan Hable/SDR metadata cleanup -> fps=24 -> Lanczos 1280x720 -> 33³ composed LUT 对比度+10（CPU tetrahedral）-> Agfa Plate80% fps=24/scale_vulkan -> blend_vulkan -> CUDA -> 原 select/PTS -> HEVC Main10 BT.709 TV 24fps、SAR1:1、AAC copy、exit=0、4.666s，无视觉异常报告。日志不独立列出合成前基础 LUT 名称，基础 LUT 合成由 L2 真实 bridge 契约覆盖。A08i 代表性实机关闭，不重复 CPU LUT/调色尾端测试。

### RL-R03l · A08j · N8Q6
- L0：已确认 C9M4 ad8ad494d195072d377aa5c0416cea3ee8082343 至 e3d8b9dc6c4b6777e0b197717807ba9126b06e9b 仅 TODO，上一窗口未落库的 A08j 修改未恢复，按已验收生产基线重新实现。仅 HDR→SDR 普通 Native HEVC Plate + canonical GPU Normalized LUT 或真实 bridge 合成 LUT：复用 A08i 尾端及 A08e/f/g 的 FPS/Resize/Crop/LUT 算法，GPU LUT 使用转换后的 BT.709 TV 而非原 HDR PC/TV；CPU/非 canonical/传统调色/HDR Preserve 保持原图。四档 LUT 对照使用共享 HDR 转 SDR 选择及 GPU Normalized；GUI Plate 预判区分 GPU LUT 与仅尾端直通。生产图契约新增 PQ/HLG、PC/TV、SOURCE/AUTO、真实合成、CPU/能力/非 canonical/legacy/Preserve、实际合并时钟和预览取帧。Windows CI 待验，未交付实机。首测 PQ 1080p Hable 转 SDR、HEVC、保持原帧率、VEL Warm Film GPU 75%、Plate80%，关闭 Resize/Crop/调色/插帧；先看 Plate 下方 GPU Normalized LUT + Plate → CUDA 直通，再验四档，最后编码8秒。

- Windows run 46346113979：编译、旧生产契约通过；新增 A08j cadence/Resize prefix LUT 断言失败，未上传候选 EXE。本次只增强失败图诊断（完整 OLD/NEW、边界及参数），后缀 Q8V3，未改生产代码。

- Q8V3 run 46346299242 诊断确认真实新图已为 BT.709 TV GPU Normalized + Plate CUDA，失败为测试误把 CPU LUT 固定成 split/blend；实际强度已在 cube 中合成，CPU 路线为单 lut3d。将断言前缀边界固定到共同的 format=gbrp16le,setpts=PTS-STARTPTS,，保留完整图及其余契约，生产代码不改。候选后缀 V7M3。
- L2 PASS：Windows run 46346433400、构建 0b94f5d4551ded132f55f06aeb3c0038cd312183、生产修改 4305a50853239e7f8916d1f2811cca78e40c22bc，全部编译和生产契约成功。Artifact 15344571129，SHA256 007e9f2962b351c2aac3bf2d5a14e4535d7d1db718b8afbc981c04499c929313。内部 EXE hash 尚未独立下载复核。V7M3 L3 待验，先按上述 PQ/Hable 单文件检查 Plate 提示及四档 LUT，再编码 8 秒；A08j 未关闭，不重复 A08a–i 实机。
- V7M3 L3 首测 PASS（2026-11-30 11:24）：四档预览状态 HDR → SDR BT.709 TV · GPU Normalized；1080p PQ TV BT.2020 Main10 59.94 SOURCE -> Vulkan Hable/SDR metadata cleanup -> 33³ composed LUT（对比度+10）GPU Normalized limited -> Agfa Plate80% 同尺寸 -> blend_vulkan -> CUDA -> 原 select/PTS -> HEVC Main10 BT.709 TV 59.94、SAR1:1、AAC copy、exit=0、5.104s，无视觉异常报告。实际调色开启，不能当作独立普通 LUT 验收；合成前基础 LUT 名称/强度未独立记录，不从 _CC_ 哈希推断。下一步同一 V7M3 仅补 HLG 50fps + AUTO 24 + Lanczos 720p + VEL Warm Film GPU75%（关闭调色）+ Plate80%，Hable 转 SDR、无剪裁/插帧，先看 GPU Normalized LUT + Plate → CUDA 直通 · Resize 原路线，8秒。通过后关闭 A08j，不重复 PQ 合成路线。
- V7M3 L3 HLG 补测 PASS（2026-11-30 11:27）：1080p HLG TV BT.2020 Main10 50fps -> Vulkan Hable/SDR cleanup -> fps=24 -> Lanczos 1280x720 -> VEL Warm Film75% GPU Normalized limited（无合成调色）-> Agfa Plate80% fps=24/scale_vulkan 1280x720 -> blend_vulkan -> CUDA -> 原 select/PTS -> HEVC Main10 BT.709 TV 24fps、SAR1:1、AAC copy、exit=0、4.698s，无视觉异常报告。A08j 代表性实机关闭；A08a–j 已验收组合不重复测试。下一步审查 A08 剩余限制，转入 A09 FRUC + Plate；不宣称整链零回读。

### A08 阶段终态审查 / A09a · RL-R03m K4R8
- A08a–j 已完成代表性 L3。仍保留 Crop-only/残余后置 frame.Filter、黑边、SDR CPU 精确/非 canonical LUT 与 Resize/AUTO 组合、HDR 保留 Resize/调色、单独 HDR→SDR AUTO 无 Resize 等未独立验证限制；不将这些视作已验收，也不直接删除保护。独立 HDR LUT/无 Plate、硬解、预处理、字幕、非 Native Plate 等需按各自实际图审查。G07/FGSIM 继续 Deferred。A08 后续不重测已验收组合。
- A09a L0：复用 G02c 的 runtime auto-grid 解析后实际图改写及 A08 已验收 Resize/Crop 几何资格。仅普通 SDR 或 HDR→SDR HEVC FRUC Vulkan + Native Plate + Resize（含已消化前/后 Crop），确认 CUDA 互操作和实际 Plate 尺寸，保留原 NV12 FRUC→软件帧、三种 Resize、帧率及 HLG/PQ tone/时钟；只把 blend_vulkan 末端下载换成 CUDA，HDR 保留 P010/最终信号、LUT/调色、残余黑边不放开。共享 GUI 提示与实际 stage 路线；CI 调用真实 NativeHevcCore.TryPrepare、实际 HDR merge 及 G02c.Apply，预检/元数据模拟不宣称 GPU 实测。首测 1080p SDR 23.976 或 25fps、FRUC Vulkan 2x Medium AUTO、Lanczos 720p、HEVC、Plate80%，关闭 LUT/调色/剪裁，8秒；先看 Plate → CUDA 直通 · FRUC/Resize 原路线 · GPU 缩放，再核验编码。Windows CI 待验。
- L2 PASS：Windows run 46347773215、生产 cf7ed881e93c98b26280fcea9d55c3e3a7dcfcc2，全部编译及真实生产图契约（含 FRUC stage 路线）通过。Artifact 15344543639，SHA256 ca9d2b893945fdb8ba40272cacdee55acb0389996fc46d0273974dbb716a7489；内部 EXE hash 尚未独立下载复核。K4R8 L3 待验，按上述 SDR FRUC 2x + Lanczos 720p + Plate80% 单文件预判后编码8秒。HDR Preserve、LUT/调色仍未放开。A14 并行 L0 核对：SharedHdrPreprocessCore 的 RequiresVulkan 仅 Spline/BT.2390，Hable GPU 优先，Mobius/Reinhard/Gamma/Linear/Clip 为实际 CPU tone map，参数语义不等同，不能直接把算法名传给 Vulkan；后续独立审查 CPU tone map 后 Plate 尾端优化，保留原曲线。
- K4R8 L3 SDR 首测 PASS（2026-11-30 11:38）：1080p SDR BT.709 TV H264 8bit 24000/1001 -> FRUC NV12 48000/1001 Medium AUTO grid4 -> 原 Lanczos 1280x720 -> Agfa Plate80% GPU 缩放 -> blend_vulkan -> CUDA -> 原 FRUC timeline 恢复 0.007s 视频偏移 -> HEVC Main10 BT.709 TV 47.952fps SAR1:1、Opus copy、exit=0、4.511s，无视觉异常报告。实际 A09a 路线生效。尚需同一候选 HLG→SDR 的实际合并时钟验证，合并覆盖 EWA SharpHQ 和 Resize 后 Crop：1080p HLG 50fps、Hable 转 SDR、FRUC Vulkan 2x Medium AUTO、720p EWA SharpHQ、后 Crop 左右8/上下12、Plate80%、关闭 LUT/调色/边框，8秒，先检查 Plate → CUDA 直通 · FRUC/Resize 原路线 · GPU 缩放。通过即关闭 A09a 代表性验收，不重测 SDR。

- K4R8 L3 HLG 补测 PASS（2026-11-30 11:42）：HLG 50fps -> Hable Vulkan BT.709 TV -> FRUC NV12 100fps Medium AUTO grid4 -> EWA SharpHQ 1280x720 -> exact crop L8 T12 R8 B12 1264x696 -> Agfa Plate80% scale_vulkan -> CUDA -> 原 HDR merge select/PTS -> HEVC Main10 BT.709 TV 100fps SAR1:1、AAC copy、exit=0、7.923s，无视觉异常报告。A09a 代表性验收关闭，已验收 SDR/HDR→SDR Resize/Crop 不重测。

### 独立修复 · RL-R03n P6N2
- L0/L1：Native HEVC/H264、AV1、CPU 共用 ColorGradeCore.PreparedOutputSuffix，真实 bridge 在原始 LUT 被替换为 100% 合成 cube 前保留基础路径/实际强度；合成且基础 LUT 有效时 `_LUT_原名_原强度_CC_12位合成cube内容SHA256前缀`，不依赖随机临时路径；无基础 LUT 或强度0保持旧调色配方哈希。日志增加基础 LUT 路径/原强度。只改命名/诊断，不改 LUT/调色算法或滤镜链。真实 bridge 生产契约验证相同组合稳定、不同强度不同名、同名不同内容区分、零强度与无基础相同、各编码核心统一。Windows CI 待验。此项为客观命名修复，不需重新跑已验收 GPU 矩阵。

- P6N2 L2 PASS：Windows run 46348919177、生产 a8f24c850b7db13c718684b7d02950e840c5504b；Artifact 15345029675，SHA256 b35f848cd4d1b83d93a4e37833e3d0fa96b316c58161048c9fdcb8489adea3b1。全部生产契约成功；未独立下载复核内部 EXE hash。客观命名缺陷在生产 bridge 和三个编码核心契约中关闭，不重跑 GPU。A14a 下一步保留 Mobius 等原 CPU tone map，先复用 plain Plate CUDA tail，不切换曲线或引入 GPU 近似。

### A14a · RL-R03o M7Q4
- L0/L1：Mobius、Reinhard、Gamma、Linear、Clip 在实际 SelectTunedAutomatic 中保持 CPU zscale/tonemap（不是 Vulkan 实现）。仅 HEVC 普通 Native Plate、HDR→SDR、实际 Plate 尺寸偶数且 P010 CUDA 能力已验证；保留全部原 CPU 曲线参数、前/后 Crop/Resize、SOURCE/AUTO、色彩标签及时间轴；仅替换 Plate 末端下载为 CUDA。Hable/Spline/BT.2390 现有路线不变；LUT/调色/FRUC/HDR Preserve 不扩大。GUI 预判明确 CPU Tone Map 原路线。新增生产图契约覆盖 5 CPU 曲线、PQ/HLG、SOURCE/AUTO、无 Resize/720p、真实 SelectTunedAutomatic 与 MergeEncodeArguments；首测 1080p PQ 59.94、Mobius 转 SDR、AUTO、Lanczos 720p、Plate80%，关闭 LUT/调色/插帧/剪裁，8秒。先看 Plate → CUDA 直通 · CPU Tone Map 原路线 · Resize 原路线，实际日志 CPU selected algorithm=mobius + A14a。Windows CI 待验。

- M7Q4 Windows run 46349202044：生产编译及旧契约通过；新增测试 Add-Type 内局部变量 `cpu` 与父作用域重名，尚未执行 A14a 契约。R8K5 仅修改测试变量名、候选后缀，不改生产代码。

- R8K5 L2 PASS：Windows run 46349308162、构建 5a610ae737d9faa6db8fa18e77de12ba59077a35、生产 d002713072aeac86f364bae1c5b7cf0bf7b50a6a；全部生产图契约通过（含 A14a 40 组）；Artifact 15345297860，SHA256 89afc426078291065786b1ff25871ad105e4f85759aea35101e2f856bdd4da34，内部 EXE hash 尚未独立下载复核。L3 待验，先按单文件 Mobius/PQ/AUTO/Lanczos 720p/Plate80% 验证 CPU Tone Map 原路线及 CUDA 尾端；不要求重测 A09a 或合成 LUT 命名。A14 GPU 曲线等价及 LUT/调色组合仍待独立审查。

- R8K5 L3 PASS（2026-11-30 11:53）：PQ TV 1080p 60000/1001 → 原 CPU zscale/tonemap Mobius desat=2 → AUTO 24000/1001 → Lanczos 1280x720 → Agfa Plate80% GPU 缩放 → CUDA → 原 HDR merged select/PTS → HEVC Main10 BT.709 TV 23.976fps、AAC copy、exit=0、5.887s，无视觉异常报告。首段独立 HDRtoSDR 工具不计入 A14a；第二段实际新路线生效。A14a 代表性 L3 关闭，其他四个 CPU 曲线共用相同已验证尾端、L2 已覆盖，不重复 GPU 测试。A14 GPU 曲线等价仍未证明。

### A09b · RL-R03p J6V9
- A09b 保留 HDR FRUC P010 预检、插帧下载、原 Resize/Crop、原 HDR 信号及时间轴，仅复用 G02c Both 已验证的最终 setparams → CUDA 尾端；实际图必须匹配 P010 FRUC、Resize、最终 HDR 信号，失败保持原图。与 A09a 共用资格及 UI，增加明确 HDR P010 提示。生产契约调用真实 NativeHevcCore 和 Apply，反射隔离已有 P010 预检缓存仅用于无 GPU 的 L1；PQ/HLG、PC/TV、三种 Resize、前后 Crop、异常 HDR 标签边界与保护。首测 1080p PQ 29.97 或 59.94fps、HDR Preserve、FRUC Vulkan 2x Medium AUTO、Lanczos 720p、HEVC、Plate80%、关闭 LUT/调色/边框/剪裁、8秒。先看 Plate → CUDA 直通 · HDR P010 FRUC/Resize 原路线 · GPU 缩放。Windows CI 待验。

- J6V9 L2 PASS：Windows run 46350052987、生产 cf9455457e60cbcc58b4f842c844c82f155cb1fb，全部生产图契约通过；Artifact 15345742825，SHA256 b2c44be84c72b0c978144bf77347db45fca8b1ab9d7e5f542a896823062fea98，内部 EXE hash 尚未独立下载复核。用户已下载，按上述单文件 HDR Preserve + FRUC + Resize + Plate 进行 L3。

- J6V9 L3 PQ 首测 PASS（2026-11-30 12:00）：1080p PQ TV Main10 59.94fps → FRUC P010 2x（实际 clip probe rational 38002/317，显示 119.88）Medium AUTO grid4 → 原 Lanczos 1280x720 → Agfa Plate80% GPU 缩放 → 原 HDR setparams → CUDA → HEVC Main10 BT.2020 PQ TV 119.88fps SAR1:1、AAC copy、HDR post-run validation passed、exit=0、9.455s，无视觉异常报告。A09b 新路线生效。静态 mastering/CLL 及动态 HDR metadata 仍按原路线不保证保留。补测 HLG Preserve 50→100fps、EWA SharpHQ 720p + 后 Crop L8 T12 R8 B12、Plate80%、8秒，验证 HLG 输出及 HDR 几何组合；通过关闭代表性 L3，不重测 PQ。

- J6V9 L3 HLG 补测 PASS（2026-11-30 12:02）：1080p HLG TV Main10 50fps → P010 FRUC 100fps Medium AUTO grid4 → EWA SharpHQ 1280x720 保留 HLG 信号 → exact crop L8 T12 R8 B12 1264x696 → Agfa Plate80% GPU 缩放 → HDR setparams → CUDA → HEVC Main10 BT.2020 HLG TV 100fps SAR1:1、AAC copy、HDR post-run validation passed、exit=0、7.215s，无视觉异常报告。A09b 代表性实机关闭；A09a/b 已通过组合不重复测试。静态 mastering/CLL 与动态 HDR metadata 保留语义不变。

### A09c · RL-R03q T4H7
- SDR/HDR→SDR HEVC FRUC + 普通 LUT + Native Plate：保留原 NV12 FRUC、CPU tetrahedral LUT（即使选 GPU 时现有路线实际仍为 CPU）、Resize/Crop、HDR merge 与时钟，只将 Plate 尾端下载换成 CUDA。沿用 A09a 的几何资格，实际 LUT 文件与已验证互操作；合成调色、HDR Preserve LUT 暂不扩大。共享 GUI 显示 FRUC/CPU LUT 原路线，实际图严格检查 FRUC、tetrahedral、P010 上传与末尾边界。真实生产 stage 契约覆盖 SDR/PQ/HLG 转 SDR、Resize OFF/720、CPU/GPU 偏好、75/100% 及图异常保护。首测 1080p SDR 23.976fps、FRUC 2x Medium AUTO、Lanczos 720p、VEL Warm Film 75% CPU LUT、Plate80%、无调色/边框/剪裁，8秒。先看 Plate → CUDA 直通 · FRUC/CPU LUT 原路线 · GPU 缩放。Windows CI 待验。

- T4H7 提交后复核真实 MergeFrucArguments：HDR→SDR 路线在 Plate 下载后追加既有 select/setpts，原 A09c 严格末尾检查仅识别 SDR 未合并图。N5P8 仅扩展为这两种精确末尾边界；不删改 HDR merge 时间轴，不放宽其他图。重新执行 Windows CI。

- T4H7 run 46350935037 失败证据确认：HDR merge 保留 select/setpts，而原严格尾端未匹配，未破坏原图。N5P8 L2 PASS：Windows run 46351040662、生产 d3cb1223ca4c906af9ad815ac2152c2832f4e136，全部契约通过。Artifact 15345814142，SHA256 de1952378444a812f3d121009eb8754cc8147d7368c9d1919bc1c84026a28a41，内部 EXE hash 未独立下载复核。L3 待验，按上述 SDR FRUC/CPU LUT + Resize + Plate 先单文件验收。A09a/b 不重复测试。

- N5P8 L3 SDR 首测 PASS（2026-11-30 12:09）：1080p SDR TV BT.709 H264 8bit 24000/1001 → NV12 FRUC 48000/1001 Medium AUTO grid4 → Lanczos 1280x720 → 后 Crop L8 T12 R8 B12 1264x696 → VEL Warm Film75% CPU tetrahedral（预混 cube）→ Agfa Plate80% GPU 缩放 → CUDA → 原 7ms 视频偏移恢复 → HEVC Main10 BT.709 TV 47.952fps SAR1:1、Opus copy、exit=0、4.804s，无视觉异常报告。实际 A09c 生效；前置 G04c 提示 existing 为准备时状态，运行期 G02c 确认直通。尚需 HLG→SDR merged FRUC + CPU LUT 代表例（1080p HLG 50fps，Hable，2x Medium AUTO，Resize OFF，VEL Warm Film75% CPU，Plate80%，关闭 Crop/调色/边框，8秒）。通过关闭 A09c，不重复 SDR。GPU Normalized FRUC 为独立后续项。

- N5P8 L3 HLG 补测 PASS（2026-11-30 12:11）：1080p HLG TV 50fps → Hable Vulkan BT.709 TV → 原 1/50→1/1000 工作文件时钟 → NV12 FRUC 100fps Medium AUTO grid4 → VEL Warm Film75% CPU tetrahedral → Agfa 同尺寸 Plate80% → CUDA → 原 select/setpts → HEVC Main10 BT.709 TV 1920x1080 100fps SAR1:1、AAC copy、exit=0、8.436s，无视觉异常报告。A09c 代表性 L3 关闭，A09a/b/c 不重复测试。下一项审查 FRUC + GPU Normalized LUT，保持原 FRUC 位深与时钟；HDR Preserve LUT 不混入 SDR 归一化路线。

### A09d · RL-R03r F7M2
- BT.709 TV 已明确标注 SDR 或 HDR→SDR FRUC + 普通 canonical LUT GPU preference + Native Plate：复用 G04c NormalizedFilter 与节点强度混合，HDR 转 SDR 使用实际 BT.709 TV；原 NV12 FRUC、Resize/Crop、HDR merge、时钟与 Plate 原图不变。G02c 运行期精确匹配 normalized LUT/P010 及 SDR 或 HDR merged 末尾后替换下载为 CUDA；CPU、非 canonical、PC/缺标签 SDR、HDR Preserve、合成调色原保护保留。GUI 提示共享资格，四档预览复用 GPU LUT 核心（静态取帧，不模拟插帧）；日志准备态明确 pending FRUC graph validation。契约覆盖 SDR/PQ/HLG、Resize OFF/720、CPU/GPU、75/100%、异常图、非 canonical、PC/缺标签保护。首测 1080p SDR BT.709 TV 23.976、FRUC 2x Medium AUTO、Lanczos720、VEL Warm Film75% GPU Normalized、Plate80%、关闭调色/边框/剪裁、8秒，先看 Plate → CUDA 直通 · FRUC + GPU Normalized LUT · GPU 缩放，四档预览 GPU Normalized。Windows CI 待验。

- F7M2 L2 PASS：Windows run 46351963391、生产 25b30a49bf27fc350887f989ff9d57ffe28802f5，全部生产契约通过。Artifact 15345964891，SHA256 8dd398aa618a3955ebf69c65afcab2a90f0ab2ad71c68d3589d79e1ac4f4140a，内部 EXE hash 尚未独立下载复核。L3 待验，按上述 SDR TV FRUC + GPU Normalized LUT + Resize + Plate 单文件及四档预览检查；CPU LUT 已验收不重测。PC/缺标签 SDR 和 HDR Preserve LUT 仍不扩大。

- F7M2 L3 SDR 首测 PASS（2026-11-30 12:18）：1080p SDR TV BT.709 H264 8bit 24000/1001 → NV12 FRUC 48000/1001 Medium AUTO grid4 → Lanczos 1280x720 → VEL Warm Film75% GPU Normalized P010 BT.709 TV → Agfa Plate80% GPU 缩放 → CUDA → 原7ms视频偏移恢复 → HEVC Main10 BT.709 TV 47.952fps SAR1:1、Opus copy、exit=0、4.488s，_75_G 命名正确，无视觉异常报告。四档预览未在日志中独立确认。A09d 补测 HLG→SDR GPU Normalized LUT + FRUC merged，1080p HLG50fps Hable、2x Medium AUTO、EWA SharpHQ 720p、后 Crop L8 T12 R8 B12、VEL Warm Film75% GPU、Plate80%、关闭调色/边框、8秒；检查四档预览 GPU Normalized 及色彩。通过关闭代表性 L3，不重测 SDR。

- F7M2 L3 HLG 补测 PASS（2026-11-30 12:21）：HLG TV 1080p50 → Hable Vulkan BT.709 TV → 原 HDR merge clock → NV12 FRUC 100fps Medium AUTO grid4 → EWA SharpHQ 1280x720 → exact post crop L8 T12 R8 B12 1264x696 → VEL Warm Film75% GPU Normalized → Agfa Plate80% GPU scaling → CUDA → 原 select/setpts → HEVC Main10 BT.709 TV 100fps SAR1:1 AAC copy、exit=0、8.700s。实际 A09d 编码代表性 L3 关闭，无视觉异常报告；四档预览画面/模式未独立确认，不视为已验收。输出 BT.709 参数重复但一致，未改变输出语义，暂不重构。后续审查 A09e HDR Preserve LUT/调色尾端，与 SDR normalized 分离；不重复已验收编码组合。

- F7M2 四档 LUT 预览 L3 用户明确确认：GPU Normalized 显示正确、色彩正常。A09d 编码及预览全部关闭，不重测。

### A09e · RL-R03s D8J3
- HDR Preserve FRUC + 原 HDR LUT/调色 + Native Plate：实际 P010 FRUC 预检不变，HDR zscale/CPU tetrahedral LUT 或高位深 lutyuv 原图完整保留，真实 bridge 生成的 HDR-domain 33³ 合成 LUT 使用原算法与命名。仅在 CUDA 互操作已验证、原几何约束满足、无残余后置滤镜时，通过严格 P010/原 HDR 色彩处理/末端 HDR setparams 验证，替换最终 Plate 下载为 CUDA。GUI 共享资格，明确 HDR P010 FRUC/调色/LUT 原路线；不采用 SDR GPU Normalized。生产契约覆盖 PQ/HLG、PC/TV、Resize OFF/720、普通 LUT/真实合成 LUT/legacy 调色，异常图和黑边保护。首测 PQ 1080p59.94、HDR Preserve、FRUC 2x Medium AUTO、Lanczos720、VEL Warm Film75%（HDR 域原路线，CPU 精确）、Plate80%、关闭调色/边框/Crop、8秒。先看 Plate → CUDA 直通 · HDR P010 FRUC/调色/LUT 原路线 · GPU 缩放。Windows CI 待验。

- D8J3 L2 PASS：Windows run 46353086266、生产 ef5e76a7698fc307dca6a837e78add5d321b35b1，全部生产图契约通过（A09e 24组）。Artifact 15347207553，SHA256 06104abfda46c20d2e371a067a692f99692a11261a050c51b496c795f3b172a1，内部 EXE hash 未独立下载复核。L3 待验，按上述 PQ HDR Preserve + FRUC + 原 HDR LUT + Resize + Plate 单文件先粗测；不重新验收 A09d。HDR LUT 仅原 HDR 编码信号域，静态 mastering/CLL 与动态 HDR metadata 原有保留规则不变。

- D8J3 L3 PQ 首测 PASS（2026-11-30 12:29/12:30）：1080p PQ TV Main10 59.94fps → P010 FRUC 119.88fps Medium AUTO grid4 → Lanczos 1280x720 → 原 HDR zscale RGB16 tetrahedral VEL Warm Film75% LUT → BT.2020 PQ TV → Agfa Plate80% GPU scaling → HDR setparams → CUDA → HEVC Main10 BT.2020 PQ TV 119.88fps SAR1:1、AAC copy、HDR post-run validation passed、exit=0、10.360s及9.207s；中间同名输出保护正常拒绝覆盖，无视觉异常报告。补测 HLG Preserve 1080p50、FRUC 2x Medium AUTO、EWA SharpHQ720p、后 Crop L8 T12 R8 B12、VEL Warm Film75% CPU + 非零调色（亮度或饱和度，实际 bridge 33³合成）、Plate80%、8秒、无边框；通过关闭 A09e 代表性 L3，不重复 PQ。HDR 元数据原保留语义不变。

- D8J3 L3 HLG 普通 LUT PASS（2026-11-30 12:33）：HLG TV 1080p50 → P010 FRUC100 Medium AUTO grid4 → EWA SharpHQ720p → 后 Crop 1264x696 → 原 HDR 域 VEL Warm Film75% CPU LUT → Agfa Plate80% GPU scaling → HDR setparams → CUDA → HEVC Main10 BT.2020 HLG TV100 SAR1:1 AAC copy、HDR post-run validation passed、exit=0、8.633s，无视觉异常报告。日志无 [Color grade] 33³ composed LUT，文件名仅 _LUT_VEL_Warm_Film_75_C，无 _CC_，故不计为合成调色验收。PQ/HLG 普通 LUT 均已通过，不再重测；只补测实际启用且应用非零调色的 HLG 合成 LUT，其他参数保持原样。原因尚未确认，不认定为程序 Bug。

- D8J3 L3 HLG 合成调色 PASS（2026-11-30 12:35）：HLG TV 1080p50 → P010 FRUC100 Medium AUTO grid4 → EWA SharpHQ720p → 后 Crop 1264x696 → 原 HDR 域 33³ composed LUT（recipe=4,0,0,0,0,0,0,0,0,0,0,0；VEL Warm Film75%）→ Agfa Plate80% GPU scaling → HDR setparams → CUDA → HEVC Main10 BT.2020 HLG TV100 SAR1:1 AAC copy、HDR post-run validation passed、exit=0、9.080s，无视觉异常报告。文件后缀 _LUT_VEL_Warm_Film_75_CC_7e3bed1de4a5_C 正确。A09e 代表性实机关闭；A09a-e 不重复测试。静态 mastering/CLL 与动态 HDR metadata 保留规则不变。下一步审查 A09 剩余组合，或转 A10/A11；不视未验证组合为已完成。

### A09f · RL-R03t W6K4
- SDR/HDR→SDR FRUC + 合成调色（可选 base LUT）+ Native Plate：只扩展 A09c/d 现有准入，生产必须存在真实 bridge 合成 cube、100%及原 LUT marker，继续实际 canonical 判定；CPU精确/非canonical原 CPU tetrahedral，符合 A09d 信号合同的 canonical GPU preference 复用 NormalizedFilter，实际图验证及 HDR merge/时钟不变。GUI 预判合成 LUT GPU 待验证而非虚报已选 GPU；现有调色预览不改。12组真实 bridge 契约覆盖 SDR/PQ/HLG、CPU/GPU、仅调色/合成 base LUT+Resize，核对原图/名称、CUDA末端。首测 1080p SDR BT.709 TV 23.976、FRUC2x Medium AUTO、Lanczos720、VEL Warm Film75% GPU、曝光+0.2 EV、Plate80%、无边框/Crop、8秒，预判 Plate → CUDA 直通 · FRUC/合成 LUT（GPU 待验证） · GPU 缩放。Windows CI 待验。PC/缺标签 FRUC GPU LUT 保留已有路径，需独立色彩合同审查；不重测 A09e。

- W6K4 L2 PASS：Windows run 46354518823，生产 4bd6480cff5b21c30bf790f1a7e372fd21bac227，Artifact 15347716769，SHA256 1a1608cbabcabbd728cda84b8a0a13c65395a8d28c59e58bfa8112ea995de8c5，内部 EXE hash 未独立下载复核。A09f L3 待验，不单独交付用户测试。
- 2026-11-30 测试流程整改：用户指出 A09 连续小版本重复手动使用相同素材，现有 AGENTS 统一路线验证与测试资源保护规范未充分执行。开发子项和实机批次分离；后续相关子项完成 L0-L2 后合并交付，以共享生产 CLI/统一 Route Benchmark 自动定位现有素材、首个代表例通过后串行执行必要差异测试，自动核对图/输出/日志并一次回传 Results ZIP。人工只验收必要的视觉/UI 差异。A09a-e 已通过且未受影响的组合不重测；A09f 待验并入下一批，不视为 PASS。未确认实机前不正式发布。下一步审查 A09 剩余关键限制及 A10/A11 可复用路径，优先设计批量验收而非逐子项交付。

### A14b · RL-R03u B7N4
- 已复核 AGENTS；A14b 仅将已有 A08i/j 的 HDR→SDR 色彩/LUT + Plate 尾端资格扩展到 A14a 已验证的 CPU Tone Map（Mobius/Reinhard/Gamma/Linear/Clip）。原色调算法、色彩、几何、时间轴及全 GPU tone fusion 资格不变。5 个定向生产图契约覆盖 CPU 算法、CPU/GPU LUT、合成/旧调色及 Resize/AUTO。L2 待验，L3 与 A09f 合并，不单独交付。统一运行器原先仅验证无插帧/无缩放的 HEVC；需扩展真实执行及独立验收后再交付单次批次。

- A14b B7N4 L2 PASS：run 46355342082，生产 fe0c166d6d901b11c003c7b95fd98790b6ccd947，Artifact 15348680346，SHA256 087b8dfa671d7ec1f117890a1930baea20c48f0e4a0f830e0d84bc776b0209a3；不单独交付。统一运行器 4c1a243d09437ca97b2952fd0250421db703a84d Windows run 46355628516 PASS（含新验收逻辑 unit test、真实 PreparedObserver 绑定与既有契约）。
- RL-R03v K8T5 合并验收：仅 A09f/A14b 两个新路线，复用同一 1080p HLG50 TV 原片、Agfa1080p Plate、VEL Warm Film LUT；自动无损截取 8秒一次，首例 Hable+FRUC2x+合成 GPU LUT+720p+Plate，次例 Mobius CPU tone+合成 GPU LUT+720p+Plate（无 FRUC），两者只覆盖未验收关键差异。编码前真实 PreparedObserver 检查，首次客观通过后一次人工视觉确认再执行次例，失败停止；自动核对输出标签、帧数/尺寸/PTS/音频包/实际图，单 Results ZIP。无需重复 A09a-e 或 A14a。新入口待 CI 验证；实际 GPU 仍 NOT_RUN。A10 L0 复核 G05d Graph 强制 yuv420p 输入，Shader 以 SDR 8-bit 亮度/alpha 校准；不将 HDR Preserve 或 H264/AV1 直接套用现有 P010 HEVC 图，后续按真实输出语义审查。

- K8T5 L2 PASS：Windows run 46355885423，构建 f26e0e1725df26663141b50b71ff0808f4a1e49c，Artifact 15348342539 SHA256 43f7391e5c9c1dd0f2e5c86a1f5bf48e9131edd2f76e35509f4949354364f1d8。L3 Results_RL_Batch_bd4bb329e790.zip 两例 PASS；EXE SHA256 52c721713f5b11bc8b764c902df3e768c05cb8b44864a96e994ca79a1f4691e5（启动器按 CI proof 校验），同一 HLG 素材 SHA256 a9eebf3ba52d4559054f4486e341920a70adad20e3ac289a4c217c9821791cd4。A09f Hable+FRUC100+合成 GPU LUT+720p+Plate CUDA，806帧，实际编码6.45s，人工视觉 PASS；A14b Mobius CPU tone+合成 GPU LUT+720p+Plate CUDA，无FRUC，403帧，实际编码4.60s，人工视觉 NOT_RUN；两例真实图、Main10 BT.709 TV/SAR、尺寸、时间轴、音频包 hash 均通过。A09f/A14b 代表性编码验收关闭，不重复 A09a-f/A14a-b；第二例视觉未单独确认，不记为视觉 PASS。单素材双路线自动化方案实机通过。下一步 A10/A11 先审查 SDR Digital Grain 与 HDR/位深/编码器及前置颜色滤镜的真实语义，保留 HDR Preserve 不降位深及现有 AV1/H264 路线；继续归并实机批次。

- 用户再次明确：回传测试结果未追加画面评价即画面 OK。K8T5 两例已实际完成，第二例 A14b 按用户确认规则补记视觉 PASS；保留原始 ZIP 的脚本 visual=NOT_RUN 字段，验收记录以此次用户确认规则为准。A09f/A14b 全部关闭，不重测。AGENTS 同步补充该规则。

### A10/A11 · RL-R04a Q7M3 — SDR transport first
- 核对 HEAD 4d8534e9a6608122e93707886c5fbe80a869486f、完整 Git Tree 294fe2ee0e62806877520804f0679dce9ebde08e；复核 G05a-d/G09 历史、HEVC/H264/AV1/CPU 生产图及预览。现有 HDR Preserve Digital Grain 使用原10-bit Y平面、保留U/V；SDR G05d 为RGB alpha，不能直接套用。HDR→SDR 合并器当前仅为 Plate 保留互操作标志，四档颗粒预览也需核对实际转换；暂不扩大 HDR。AV1 Main10 需要独立编码帧、IVF时钟及hook生命周期审查，暂不扩大。现有10bit SDR Digital Grain算法仍为8bit中间处理，不宣称全程10bit。LUT/调色/字幕/边框/硬解仍保持现有保护，不冒称全解限。
- 首批生产候选：纠正G05d缺矩阵按分辨率猜601的旧逻辑，缺项默认BT.709/TV或明确JPEG全范围，保留显式标签；真实图在转换前补缺项并记录。普通 SDR H264 复用G05d P010 shader与S4 CUDA→NV12，SDR FRUC保留原NV12下载、时钟和前处理，再接G05d；两条新增路线需真实P010/CUDA能力，旧普通HEVC准入不变。H264提示共享准入；四档预览保持CPU可读P010。新增生产图契约与能力负例、720x480缺标签和显式601。Windows CI待验；不单独交用户实机，待相邻组合L0-L2及批量运行器准备完成再交付。

- Q7M3 L2 PASS：Windows run 46357995488，构建 9f7da0c2b266619da5de62670f4d3f0551c32b42，候选 Artifact 15349805466 SHA256 87f3da1b32cbc7dd42145b875b40a0721df608ee69ac8fc7c405332dff423455；原回归契约通过。L3 NOT_RUN，不要求用户测试。
- RL-R04b M2J8：仅扩展统一 runtime adapter/smoke/batch 三个 SDR Digital Grain 期望（H264、HEVC+FRUC、H264+FRUC），用真实 PreparedObserver 检查最终 hook、FRUC 次序、CUDA 尾、NV12、无软件 pix_fmt；独立核对色彩/编码格式/尺寸/帧数/PTS/音频包，能力不足停止。未改变生产代码。L2 待验，L3 未执行。后续与其他 A10/A11 组合统一验收，不单独交付测试。

- R04b M2J8 Windows CI 46358432648 PASS，构建 9936f80314ae40c2d18ed06f92be0df40469b042；L3 NOT_RUN。
- RL-R04c N5V7：A11 SDR BT.709 TV 现有 CPU tetrahedral LUT/合成调色 + Digital Grain GPU 尾链候选。直接复用经过 OptimizeGraph 的原生产 LUT/强度前缀与 yuv420p 边界，不更换 LUT 算法、不将 CPU LUT 冒称 GPU Normalized，要求实测 P010/CUDA 能力；PC/非709/缺标签组合暂保留原图。L1 增加真实合成图前缀一致性、名称、负例。GPU Normalized LUT 与 HDR/AV1 等仍未解除，L2 待验，L3 NOT_RUN。

- R04c N5V7 L2 PASS：Windows run 46359189795，构建 42ed11173d684b231dffb2f4ae7eb81360490116，候选 Artifact 15349543069 SHA256 fc7d7e536b492da143ac9a49e15e5166a6e030d1cf6e45788865c55640972b02；首轮测试局部变量名冲突已修正，生产核心未变。L3 NOT_RUN。
- RL-R04d H8Q4：仅扩展既有统一验收框架 r04-hevc-grade，真实 CPU tetrahedral LUT/33³ 合成调色在 Digital Grain hook 前，预执行 PreparedObserver 拦截错图、检查 _CC_、禁止无关素材，独立核验颜色/编码/时钟/音频；与 r04-h264-fruc 共用 SDR 样片的代表性覆盖候选。暂不单独交付，L2 待验，L3 NOT_RUN。

- R04d H8Q4 L2 PASS：Windows run 46359470710，构建 580d71076f89094824674db212f47d5f45ad351b，Artifact 15350031532 SHA256 38ccd8ab26df3516a9e41a259023dafae40dfab94a9f055d0c719786e1455729。L3 NOT_RUN。
- RL-R04e P7K9：A11 SDR BT.709 TV GPU Normalized LUT/合成调色与 Digital Grain 共用真实 G04c CUBE staging/强度/标签，保留原 8-bit 粒子校准边界：GPU LUT P010 → 下载 P010 → yuv420p → 上传 Vulkan → G05d → CUDA。此候选并非零拷贝，不主张提速或全程10bit；避免未经证实的 Vulkan P010→420p 平面转换改变校准。原 CPU LUT 路线与不支持 canonical LUT 的处理不变；新增 GPU 组合的 hook staging 失败明确退出，不生成误标 LUT 输出。L1 增加 FRUC/合成 LUT、能力负例。L2 待验、L3 NOT_RUN，继续合并验收。

- RL-R04f B6M2：A10 progressive PQ/HLG → SDR Digital Grain，使用原 G06c source 资格和实际 P010/CUDA 能力，合并转换及原时钟、BT.709 TV 标记不变；G05d 只看转换后 SDR 信号，不以 HDR 源 range/matrix 计算 RGB alpha。合并器仅为实际 G05d CUDA 尾保留互操作标志。四档数字颗粒 HDR→SDR 预览先对同一短片用真实所选 tone map 转一次 FFV1 10bit，再运行四档；HDR Preserve 仍走原 10bit YUV。CI 契约验证 CPU/GPU tone-map 合并图、预览参数和 Preserve 负例。L2 待验，L3 NOT_RUN。

- RL-R04g V8J5：A10 AV1 SDR ordinary SOURCE/KEEP、无 LUT/Resize/FRUC/SFE 等复杂效果，真实 Av1Available + 已实测 P010/CUDA capability。保留原 IVF→remux、video-only setpts、Main10/highbitdepth、音频及输出名称；只将原 SDR Digital Grain filter 换成校准 G05d、Vulkan→CUDA，并注册临时 hook/预览 CPU 可读图。L1 测真实 NativeAv1Core 参数、所有权、缺能力 CPU 图保留。AV1 HDR/FRUC/LUT 继续保护，L2 待验，L3 NOT_RUN。

- R04e P7K9 L2 PASS：Windows run 46360272431、Artifact 15349689112 SHA256 31bf4b03886d8e52b6a60e4b678da0059c75656bbb3725ae5cc8aa8a6d35c08e。
- R04f B6M2 L2 PASS：Windows run 46360556200、Artifact 15349299465 SHA256 7a060829dbc2dfd518a446588b237680583312d1af44b9ae344e284807491452；L3 NOT_RUN。
- R04g V8J5 L2 PASS：Windows run 46360861869、Artifact 15350405847 SHA256 3136d4bdfe03b92cf42dc55c67cb7d8ce98cedda03aefda3c2da160c74d95c2e；L3 NOT_RUN。
- R04h T9N4：统一 R04 GPU 运行器新增 HLG→Vulkan Hable→FRUC→GPU normalized composed LUT→原 8bit Digital Grain→HEVC 及 AV1 ordinary Main10 IVF/remux；真实 PreparedObserver 检查以及独立输出和音频/PTS核对。单批次使用已有 HLG50、1080p BT.709 TV CFR SDR 及 VEL Warm Film LUT；各 stream copy 8秒一次，首例 HDR复杂路线自动通过后仅一次视觉门，随后同 SDR 片 H264+FRUC、HEVC CPU composed LUT、AV1 Main10。只需 RTX4080，不重测 Plate 或已验收 K8T5；回传单 Results ZIP。候选 L2 待验、L3 NOT_RUN。

- R04i U6D3：AV1 数字颗粒强度下方同步显示共同 GPU/CPU route hint；部分像素颗粒混合预判保留原图。合并测试启动器修正空默认路径选择器、严格核对 HLG 来源，Windows CI 增加启动器语法及 BOM 检查。未改变已验证编码图。L2 待验，L3 NOT_RUN。

- U6D3 实机回传 Results_RL_Batch_587218442ed2.zip：EXE SHA256 91977697363f1826f249f63d0ab2799934473faf8f28cae121b18c4fb073ad2a；RTX4080 driver617.14，Stable FFmpeg SHA256 2dcfa6d24b5076ab9f92b22655d241d76d549fdbe0e3ae7805cf5af9b5d29331。HLG 1080p50 TV 403帧，Hable实际 Vulkan preflight PASS、FRUC Grid4、P010→CUDA PASS、GPU normalized composed LUT 及数字颗粒计划已选中。PreparedObserver 拒绝最终命令，正式编码 NOT_RUN；其余三个用例未运行。明确测试误判：C#/Python 对输出要求 _G.mkv，但合法实际文件名 _CC_87ab19ae5aba_G_SDR_Hable.mkv。最终准备命令旧日志未打印，不能证明其他条件均通过。
- R04j W3P8：只修正两个验收工具的 HDR 输出后缀断言，失败时打印真实最终命令；新增 U6D3 观察图经生产 MergeFrucArguments 后直接调用同一 C# observer 回归，并同步 Python 正负例。原 EXE 和生产代码不变。补丁启动器复用原 manifest（SHA256 65a073dd862a1e0725af885ad93983b85d5d34a4ca218e288a62485c2a99eba6）与 U6D3 EXE，缺失 manifest 才回原启动器。Windows CI 待验，L3 NOT_RUN。

- W3P8 Results_RL_Batch_32906c808ec3.zip SHA256 d2d7a6f0078d6de480a378e63e70ad107ed4f43fb42fd73de5c45b25a670e45a：首例 A10_HDR_GPU_GRADE_FRUC L3 PASS（HLG50→Vulkan Hable→FRUC100→33³合成GPU normalized LUT→8bit SDR G05d→CUDA→HEVC Main10 BT.709 TV，403→806帧，FFmpeg 5.91s/136fps；音频 payload/PTS、SAR、颜色、视觉全部 PASS），关闭此代表例，不重复。第二例 SDR AV1 10bit BT.709 TV 30000/1001 240帧→FRUC60000/1001→G05d→CUDA NV12→H264 8bit 480帧，2.26s/211fps、exit=0；MKV avg_frame_rate 19001/317 导致旧分数严格比较误拒绝，PTS及音频hash尚未检查，不能记全PASS。旧 runner 在异常后删除隔离输出，需只补跑第二例，第三四未运行。R04k F5N7：测试专用修正，rate估计差异须在整段容器时基误差内，逐帧PTS以实际目标（源率×2）核对，实际probe分数回归及错误帧率/掉帧/PTS负例；成功编码后校验失败保留输出。续跑工具核验原ZIP、manifest、EXE、FFmpeg/ffprobe、原SDR片和LUT hash，仅后三例，不重复首例，不重复视觉门。生产代码未变，L2待验。

- R04k F5N7 L2 PASS：Windows run 46363070921，测试补丁 Artifact 15351057619 SHA256 19f4c779ba3e84c4f68957986f1185384939eb643d3068d0bb36355cbfd5d350。L3 续测 Results_RL_Batch_a1e61382474c.zip SHA256 2daf685312425c6bd42159797a99734666c3896a09d41e03712813749ed0ef21，三例均 PASS。原 U6D3 EXE、Stable FFmpeg/ffprobe、SDR 片与 LUT 指纹一致。H264 FRUC：240→480帧，CUDA NV12、8bit BT.709 TV、215.29fps/2.22s；CPU 合成 LUT HEVC：240帧、Main10 BT.709 TV、192.07fps/1.24s、PTS 最大差0；AV1：240帧、Main10 BT.709 TV、GPU P010→CUDA→IVF→原 remux、0.99s编码+0.02s remux、PTS 最大差1ms。三例色彩/SAR/帧数/时长/实际生产图/音频包 SHA256/PTS 全通过；用户回传无画面异常，按 AGENTS 视觉 PASS。合并 W3P8 首例，R04 四个代表例验收关闭，不重复。HDR Preserve 的10-bit YUV luma 原算法、AV1 组合效果、非 BT.709 TV LUT、部分强度混合、字幕/边框/硬解等保护不视为完成。后续按真实图审查，保留既有色彩及时钟语义；不得重复验证无影响已验收路线。

### RL-R05a M4V7 — AV1 SDR FRUC + Digital Grain
- 以 R04 已验收 U6D3 生产代码及 R04k 测试器为基准。L0 对照已验证 H264 FRUC G05d 与 AV1 自有 directFruc IVF/remux：复用 FRUC 8-bit NV12→yuv420p、原 Matroska 1/1000 时钟和 AV1 `-enc_time_base:v`，缺标签在 FRUC 前补齐。仅 SDR 无其他效果且同一既有 directFruc 资格及真实 AV1/P010 CUDA capability，解除 FFV1 文件；保留原 AV1 IVF→remux、音频和 cadence。FGS_AV1_ROUTES_LEGACY/字幕/Resize/LUT/非 FRUC/HDR 保持保护。L1 真实生产图/两阶段/临时文件及准入负例；L2 待验，L3 NOT_RUN，暂不交用户测试。

- R05a M4V7 L2 PASS：Windows run 46363741929；Artifact 15351144390 SHA256 9421292003697c57ea8a1d32b2d38e9f769458a32a1f02fda8322dc074d75d51。R05b C7K4 生产代码不变，加入 AV1 FRUC 真实 PreparedObserver、两阶段 IVF/remux、FRUC 目标 cadence/PTS/audio hash/标签/Main10 检验，生产 InputFilter+EncoderGraph 观察器回归及错误时钟/直通负例；唯一新用例 D03_AV1_FRUC_DIGITAL 复用 R04 SDR 8s clip，不重测四个已验收例。L2 待验；L3 NOT_RUN。

- R05b C7K4 L2 PASS：Windows run 46364641079、Artifact 15352410132 SHA256 f8287a5b75c13edff0c62d8f8d6ea5514789de3115390e65cee12ccda51e1268。L3 PASS：Results_RL_Batch_67e12d6b1477.zip SHA256 9fdd9d1aa2d51f36c7e61f49d5b6de716da41bf019654ad1c3c44eaa2cee3b2f；EXE 4e369735e1598cbcbb4f517fc28ebe1eca7eb1a3b8a3764d13f1edbd970eddb0；原 SDR clip/FFmpeg/ffprobe 指纹一致。240→480 帧，60000/1001，FRUC grid4，Vulkan→CUDA P010 AV1 IVF，2.22s/215.92fps + remux 0.04s；真实两阶段、无 FFV1，Main10 BT.709 TV、SAR、时长、音频包 hash/PTS、清理均 PASS；按 AGENTS 用户视觉 PASS。D03 此组合关闭。日志已有重复 -copyts 和 remux 重复 -c 的既有无害参数，不作为本轮重构目标。
- R05c N8Q2：仅 progressive HDR→SDR 普通及 FRUC AV1 Digital Grain（非 HDR Preserve）。复用 R04f 已验收转换、G06c 资格与 BT.709 TV synthetic media；实际 merged encode / merged FRUC 接入已验证 AV1 IVF/remux；识别 AV1 video-only setpts 尾部以保留 Vulkan interop flags；L1 验证 PQ/HLG、CPU/Vulkan Hable 两种实际 merge 图和 HDR Preserve 负例；L2 待验，L3 NOT_RUN。

- R05c N8Q2 L2 PASS：Windows run 46379271360；Artifact 15357617683 SHA256 35e5ac4676c16418cdf88b404c5508e4eb55f887fd58a2661da52b17d48d656e。R05d J6P3 生产代码不变；测试器增加真实 merged Hable Vulkan→FRUC→Digital Grain→AV1 与 Mobius CPU→Digital Grain→AV1 两例，实际 observer 复用生产 MergeFrucArguments/MergeEncodeArguments，验证 HDR metadata 删除、时钟、P010 CUDA、IVF/remux、音频和 PTS；复用同一 HLG 短片，首次画面门后自动继续第二例。L2 待验，L3 NOT_RUN。

- R05d Windows CI 46379712764 在新 observer 自检失败，生产 R05c L2 不受影响；普通 AV1 原 NormalizeVideoOnly + HDR MergeEncodeArguments 各保留一次 video-only PTS 归零。R05e T4M8 仅验收断言及相应真实 graph fixture 修正：FRUC 一次归零，普通合并两次；失败打印完整图，生产代码不变。L2 待验。

- T4M8 R05e L2 PASS (46379918795; Artifact 15357423409), L3 Results_RL_Batch_0010584b9cea.zip SHA256 630aa7349d92c2e36eeba6e8d5c4784361fc2f298e74f26d7a1119d238770ad5; EXE 81ccb9d8f98786d09c18b989423aba9cce7edd313831d16a9c2e7250a891dd92. HLG 403→806 Hable Vulkan FRUC AV1、403→403 CPU Mobius AV1 均 PASS，Main10 SDR BT.709 TV，实际 CUDA尾链、音频hash/PTS、视觉 PASS，关闭两个代表例。
- R05f V7K2：AV1 SDR LUT/合成调色 + Digital Grain，保留原 AV1 tetrahedral/8bit 边界；GPU Normalized 复用已验证 G04c，保留量化边界；FRUC 仍使用原 1/1000 时钟及 IVF/remux，仅校准 LUT 组合解除工作文件。新的合格 AV1 LUT 命名 _G/_C；未合格旧路径不变；HDR+LUT、Resize、字幕、硬解、HDR Preserve 保持原路径。L1 真实组合、负例及资产清理，L2 待验。仅后续两条 SDR 代表例需要实机。

- R05f Windows CI 46383518664：编译及既有契约 PASS，新 AV1 PC LUT/FRUC 负例进入原 FFV1 路线但旧 plan-only shim 无 encoder=ffv1 文本；R05g P9H4 补 shim 响应并断言 PC fallback 的实际输入为 _fruc.mkv。生产代码不变。实机工具增加 AV1 CPU grade ordinary + GPU grade FRUC 真实 observer 及独立校验、输出命名 _C/_G、原 8s SDR 片和 VEL LUT；先 GPU FRUC 代表例，视觉 PASS 后自动 CPU 例。L2 待验。

- R05g P9H4 L2 PASS：Windows run 46383980486；Artifact 15359323531 SHA256 2d71ad7ed727a809ada4d3790afd2904532fb82d913368b241d74c48098ace13。L3 PASS：Results_RL_Batch_0e5ca4f25636.zip SHA256 7fc85b6ebe5045eb33948c8cdd8fc12e4013e1cd9880357c4ab641a93be4c873；EXE SHA256 ac3e84558191deff1e22609ee51e9f8a7990dd89fa59c2fdd53488873ba38d25；原 SDR 8s/LUT/Stable FFmpeg/ffprobe 指纹一致。A11_AV1_GPU_GRADE_FRUC：240→479 帧，容器估计 19001/317，目标 60000/1001，实际逐帧 PTS PASS，143.06fps/3.34s + remux 0.04s，_G.mkv；A11_AV1_CPU_GRADE：240→240 帧，30000/1001，135.91fps/1.76s + remux 0.02s，_C.mkv，最大相对 PTS 差1ms。两例均真实 P010 CUDA AV1 IVF/remux、Main10 BT.709 TV、SAR、时长、音频 hash、清理 PASS；用户未报告画面异常按 AGENTS 视觉 PASS，原第二例 visual=NOT_RUN 保留。GPU LUT仍保留已校准8-bit量化边界，不称全链零拷贝。两条代表例关闭，不重复。下一阶段优先审查 AV1 HDR→SDR + LUT/调色 + Digital Grain（含 FRUC），复用 R05c 已验收 HDR merge 与 R05f 已验收 SDR LUT 尾链，HDR Preserve 不改；仅源码/L1/L2 通过且确需实机再交付。未开新分支/PR/Release。

- R05h K6R9：AV1 HDR→SDR + LUT/合成调色 + Digital Grain（含 FRUC），仅解除 G05d 共用准入中的 AV1 HDR LUT 额外排除项；现有 G06c 真实 HDR 源资格及 P010/CUDA、R05c HDR merge、R05f LUT/8-bit 边界、IVF/remux 及 HDR Preserve 原10-bit算法不变。L1 新增 PQ/HLG 生产准备及真实 merge 图、能力/Preserve 负例；运行器增加两例共用 HLG 短片和 LUT、真实 PreparedObserver、独立验证及本地验证资产路径缓存。测试包候选 L2 待验，L3 NOT_RUN，不重测 R04/R05 已关闭组合。仅 L2 PASS 后交付实机。未新建分支、PR 或 Release。

- R05h K6R9 L2 PASS：Windows run 46386508546，Artifact 15360458035 SHA256 3dc1efd14aabb700b1fcdcf31ab60101acd7f1016bf8cbf561d8b31db880237f，EXE SHA256 be0ebdb04f2c13f43abf93013b74c64dc4a054260b19e2d48dedcf35df67e2c3。Results_RL_Batch_a5c780994652.zip SHA256 84cb17a1f8b2e4b2d0ca67e4b3608e6ad9be1b91ec535596ec9737c56931b2fc，首例 PowerShell ExpectRoute ValidateSet 拒绝新 route，未进入生产编码；第二例 NOT_RUN，L3 未验收。R05i N4T7 仅补齐两条入口白名单，添加跨 Python/PowerShell/batch 路由集合契约及 Windows 参数绑定回归；补丁复用原 EXE、manifest、HLG 403帧短片和工具/LUT 指纹，仅续跑原两例，禁止重新截取或重选。生产代码不变，L2 待验。

- R05i N4T7 L2 PASS：Windows run 46391119139，Overlay 15363460848 SHA256 fc6fc60521ce97ec7c72574265c06ee6dd9b630681558c6e763931588bc406d5。L3 Results_RL_Batch_50fe0e3e2e60.zip SHA256 60661ab657f554bc39b8b388762333498c86095aad24e0cc47c3d825d214173d；原 K6R9 EXE、FFmpeg/ffprobe、manifest、HLG clip 和 LUT 指纹一致。Hable Vulkan FRUC100→GPU 合成 LUT→原8-bit Digital Grain→P010 CUDA AV1 IVF/remux，806帧、115.85fps/6.95s + remux 0.08s；Mobius CPU→CPU 合成 LUT→G05d→AV1，403帧、约85fps/4.76s + remux 0.04s。两例 BT.709 TV、10-bit、SAR、帧数、时长、PTS、音频包hash、实际生产图及视觉 PASS（用户回传无异常，第二例原始 visual=NOT_RUN 保留）。关闭 R05h 两个代表例。R05i 仅测试器修复，生产 Commit 仍为 169d6e2abcac584d180ada3fac6c8782fd746d1b。

### RL-R06a T8V4 — AV1 Resize + Digital Grain
- 对照已验收 HEVC 的 G05d/Resize 与 AV1 旧滤镜：AV1 原候选整体排除 Resize，且 hook 使用源尺寸。仅解除真实 Resize 前缀可保留的 AV1 SDR/HDR→SDR Digital Grain；CPU LUT 保留原 tetrahedral 前缀、GPU Normalized LUT 和普通无 LUT 路线接入现有 ResizeCore.Prefix，按实际 resize.Width/Height 生成原算法 hook。FRUC 后才执行原 Resize、保留 IVF/remux、已校准8-bit量化、HDR Preserve、黑边/字幕/硬解/部分强度等保护；不修改 HEVC 算法。L1 增加 PQ/HLG merged Resize+grade、GPU/CPU、原始图与 shader 实际尺寸、普通 SDR Resize/FRUC 契约。统一运行器新增两条 HDR 转 SDR + 720p Resize + 合成 LUT 代表例，优先复用 R05i 原 HLG短片，缓存路径机制保持；真实 observer 验证 Resize 顺序/尺寸、独立输出/时钟/音频。L2 待验，L3 NOT_RUN。无需重复 R05h 无 Resize 组合。后续尚未关闭：非 BT.709 TV LUT、独立 Crop/黑边/字幕/硬解/部分强度以及 HDR Preserve 专用10-bit算法的优化审查；不得强行套用 SDR shader。

- R06a T8V4 L2 PASS：run 46392951867，Artifact 15364227525 SHA256 3751a99091688e6869bc01c4cb6ab9a011fca38e39384a3bc674d43a8d7c444c；下载完整源码并核对生产文件、AGENTS、TODO 的 Git blob（归一化 CRLF→LF）、EXE SHA256 7ce546879b7c149d7665d76cf745d003892479581f7d96218360ac0b804c38d3 与 CI proof/实机一致。L3 Results_RL_Batch_4edfa0bf882b.zip SHA256 2bc3e7d8a957dbd475669c6ff4d81223e8ed4f26ea0a0dc8ff5375349e93e820，原 HLG 403帧、LUT、Stable FFmpeg/ffprobe 指纹一致。Hable+FRUC+Resize+GPU grade AV1 806帧/100fps，118.31fps/6.81s+remux 0.04s；Mobius+Resize+CPU grade AV1 403帧/50fps，约88fps/4.59s+remux 0.02s；均1280×720、SAR1:1、10bit BT.709 TV、时长/PTS/音频包hash及真实图 PASS，按 AGENTS 用户视觉 PASS（原第二例 visual=NOT_RUN 保留）。两代表例关闭，不重测。

### RL-R06b H4N8 — AV1 FRUC prepared Resize/Crop
- L0：ResizeCore 已消费实际 Crop 的场景，AV1 FRUC 仍受 FrucEncodeSource 的 FG_CINEMATIC_FRAME 限制；A08c/A09e 已验证相同 Resize/Crop 技术。仅 DigitalFrucEncodeSource 接收实际 frame/resize，验证存在真实 crop 前缀、无残余 frame.Filter/黑边后才在资格副本中清除旧标志；不改 Resize 算法、原 crop 顺序或 P010/8bit/IVF 时钟；独立 Crop、黑边、字幕、HDR Preserve 等保护不变。L1 在现有生产合并契约中补 PQ/HLG 的 Resize 前/后 Crop（后 Crop 奇数偏移全色度转换）、尺寸 shader、负例；运行器补单一 HLG Hable→FRUC100→720p Resize→7,11,9,13 后 Crop（1264×696）→GPU composed LUT→G05d→AV1 的真实 observer 与输出/PTS/音频检查。只需一个实机用例，复用 R06a 原 HLG clip/LUT/工具；L2 待验，L3 NOT_RUN。不创建新分支/PR/Release。

- R06b H4N8 L2 PASS：run 46400559095，Artifact 15368794030 SHA256 d3f18e71bc88bb4846baab3c94ed557b7393ec61972d753193a81cafa2a24f17；已独立下载完整包并核对 EXE SHA256 cebb4d47a82bc647077ff99dfe3d5f9fb243ab909722e8a5d89d7a4b9cce4f9a 与 CI proof/实机一致、生产 AV1/HEVC 文件及 AGENTS/TODO 的 Git blob 与当前 HEAD 相符。L3 Results_RL_Batch_c035fa2e597d.zip SHA256 9f9cd919d3e9eb034040a3b165cc02bcd2ef47d644090755a0317c2ce589a737：原 HLG 403帧、LUT、Stable FFmpeg/ffprobe 指纹一致。Hable→FRUC100 grid4→720p Resize→yuv444p10le 奇数偏移后 Crop→GPU composed LUT→8-bit G05d→CUDA AV1 IVF/remux，1264×696 806帧/100fps，FFmpeg 显示108fps/7.44s+remux 0.04s，10bit BT.709 TV、SAR、时长/PTS/音频包hash、实际图、视觉门全 PASS，关闭代表例，不重测。

### RL-R06c M7P2 — AV1 standalone Crop
- L0：AV1 既有 BuildFilterGraph 的独立 Crop 在 LUT 和 yuv420p 量化之后、颗粒之前，与 ResizeCore 已消费的 Crop 不同。仅允许真实单一 Crop、无 bars、Resize 关闭时复用 AV1 G05d，使用实际 frame.ActiveWidth/Height；GPU LUT/普通无 LUT 保留 8-bit→Crop→Shader，CPU LUT 保留完整原始前缀及 Crop。FRUC 仅清除符合实际图的旧资格标志，不修改其他工作文件准入、HDR Preserve、字幕、黑边、HEVC/H264 或原裁切算法。L1 扩充 PQ/HLG、CPU/GPU HDR→SDR、独立 Crop 尺寸/次序/着色器契约，保留 Resize 前后 Crop 和独立 bars 负例。L3 计划仅一个 HLG Hable→FRUC→GPU LUT→8-bit→独立 Crop 1904×1056→Digital Grain→AV1（复用原素材），不重复 Resize 路线。L2 待验，L3 NOT_RUN；不创建新分支/PR/Release。

- R06c M7P2 L2 PASS：run 46402603001，Artifact 15370596705 SHA256 f63ce48d8308c0be698d281ffd3989db35bae2372f8e386ab9a9d3368174ec61；完整源码已下载，归一化 CRLF 后 AV1/HEVC、AGENTS/TODO 与 Git blob 一致，EXE SHA256 b47fddfeda5fda182b1fa502e0608311839f4471dbd5ce75d61dfc3ebcba3255 与 CI proof、实机一致。L3 Results_RL_Batch_ca6bca8b2025.zip SHA256 faebebccb9a962d7a6bbd5dd8aff9cb1a344c92ec0a82033da9fde21572c9e4f；源/FFmpeg/ffprobe/LUT 指纹一致。实际 HDR→SDR→FRUC100→GPU normalized LUT→yuv420p→独立 Crop 1904×1056→G05d→P010 CUDA AV1 IVF/remux，806帧100fps，121.42fps/6.63s+remux 0.08s，BT.709 TV 10bit SAR1:1，PTS/音频payload hash/视觉门 PASS，关闭代表例。不重测。记录本例 CQ21 输出平均码率100.83Mbps（包含音频/封装），尚未做有/无颗粒或旧算法对照，不据此调整 CQ、颗粒算法或码率。

### RL-R06d B6W3 — A11 missing SDR signal labels
- 复核 G04c MediaEligible/RangeCode/NormalizedFilter 与 G05d DefaultSignal、原 CPU LUT 图。按 AGENTS 解除有效 BT.709 TV 的缺失/unknown/unspecified 标签限制：在原 AV1/HEVC/H264 处理图入口、FRUC/Resize/CPU RGB 转换之前补齐缺项；GPU LUT 原 range/色彩设置及 8-bit 量化、Shader、CUDA 尾链、AV1 IVF/remux 保留。输出显式标记实际解释，日志记录原始缺项。明确 PC/yuvj 全范围的 LUT→8-bit 色度/范围转换仍需独立像素证据，保留现有路线；显式非709、HDR Preserve 保持不变。PixelGrainStrengthCore.Read 已固定100，旧部分混合强度退役，不作为继续解限项。L1 加入 HEVC/AV1 CPU/GPU、FRUC 有无、范围缺失或明确 TV、明确非709 负例；统一观察器按实际缺项独立验证入口和编码标签。L3 计划复用原 R04/R05g SDR 短片，必要时仅 stream copy + metadata bsf 制作 untagged 资产，核验实际标签及帧数；AV1 GPU LUT+FRUC 与 HEVC CPU LUT 两个代表例，一次视觉门，现有白名单不增。L2 待验，L3 NOT_RUN。不新建分支/PR/Release。

- R06d B6W3 L2 PASS：run 46404833875，Artifact 15371039066 SHA256 e350d23eee6261afc3e0cb4cf52e708c9d0bb606d8af29fb8942df79c8db5e82；完整源/EXE SHA256 13ceb089b9bb2e2d720e44a652c9657eba9deba8dce326b44c035a1ece5a7e81 与实机及 CI proof 一致，生产 AV1/HEVC 与 AGENTS/TODO 的 LF Git blob 相符。L3 Results_RL_Batch_9fc4714f13db.zip SHA256 80664ed90aa02781e932e557d86490557e384efc020b9e9db0a4ccbc25af0f75；同一 H264 SDR 1080p25 TV 202帧/8.08s，矩阵/原色/传输确实缺失，源 SHA256 5621f60d9c4b6a8c0f7035b0fa6966dbcd6fc891017239352b2e05e32bc7bc6c；两实际图在首个转换前补齐缺项，AV1 GPU LUT FRUC50 404帧/144fps/2.80s+remux 0.04s，HEVC CPU LUT 202帧/174.18fps/1.15s。两例实际 G05d CUDA、Main10 BT.709 TV、SAR、PTS、音频 payload、视觉 PASS（保留第二例原 visual=NOT_RUN）；关闭两代表路线，不重复测试。

### RL-R06e Q8F4 — A11 full-range BT.709 PC
- L0：R01d/f/g 已验收 GPU LUT PC、legacy yuvj420p 及 PC LUT+Plate，G05d 原普通 PC 实机通过。独立本地 FFmpeg 7.1.5 256×16 中性 10-bit PC 灰阶，原 CPU identity tetrahedral→yuv420p 和 P010→yuv420p 均保留实际 Y 0..255、中心128、PC BT.709 标签；本地无 Vulkan driver，非 Stable 实机证据。候选仅扩大既有 G04c MediaEligible（明确非709/矛盾 TV yuvj 不放开），保留原量化、full-range shader、FRUC、IVF/remux 图；PC LUT 输出显式 PC。L1 增加 HEVC/H264/AV1 CPU/GPU 与 FRUC 组合、full shader、色彩和负例。测试工具复用原 SDR 素材，必要时仅隔离副本实际 TV→PC 转换+FFV1（测试资产制作，非生产工作文件），核对原音频包/PTS；使用用户 Stable 重跑数值 ramp 检验，真实 PreparedObserver 在 FRUC 后、8-bit 颗粒前和最终 Vulkan 输出取少量帧核对 PC 标签（诊断下载，不改实际编码），失败停止并保留 Results。两代表例 AV1 GPU LUT+FRUC、HEVC CPU LUT，单视觉门；L2 待验，L3 NOT_RUN。PC GPU 真实像素/视觉待验，不以 L1/L2 代替。明确非709 保持既有兼容路径，不重开此前已约定不专项测试的 BT.601。未新建分支/PR/Release。

- R06e 首次 Windows run 46407232967：Python、生产编译、adapter binding/通用 reflection PASS，实际图测试的嵌入 C# 局部变量 pcGraph 与旧契约作用域重名导致 Add-Type 编译失败；仅修正新块变量前缀，生产核心不变。未交付首个 CI 失败包，沿用尚未交付的 Q8F4 标识，完整 CI 重验。

- R06e Q8F4 L2 PASS：run 46407449480，Artifact 15373965844 SHA256 58416fe35391a6affb82c0635cea18622616347be4744884600b20d4068f96ae；完整源 archive 的 Git commit 43dc43024b0009678750b0e98005de21834586b9，归一化 LF 后 AV1/HEVC、两个生产图契约、AGENTS/TODO 的 Git blob 均相符，EXE SHA256 56c4271c4bf506833eb699a284aaf9f2011438785253eae2dccb5fdfcfd8362d 与 CI proof/实机一致。L3 Results_RL_Batch_774d0a4fff53.zip SHA256 8c813ef2861cf3de16228fc1662c4726c22150611a80fbf2f27665acae5bf9a1；Stable FFmpeg/ffprobe/LUT 指纹一致。CPU identity tetrahedral LUT→8-bit 与 P010→8-bit 灰阶数值 Y min=0/mid=128/max=255，均 PASS；隔离 TV→PC 测试资产 SHA256 6c41181802732fa09ffe959378e85d7a83630c3147163685f70284b17bc10cc4，原 PTS/音频包 hash 保留。AV1 GPU LUT+FRUC50 404帧/136.33fps/2.96s+remux0.06s，HEVC CPU LUT 202帧/126.14fps/1.60s；真实 FRUC后/颗粒前/Vulkan输出的 PC BT.709 帧标签分别3/2个边界至少4帧，实际 CUDA 尾链、10bit、PTS/音频payload/SAR、视觉 PASS（原第二例 visual=NOT_RUN 保留）。关闭两代表路线，不重测。灰阶数值证据属于 CPU LUT/P010量化，真实 GPU 边界是帧信令检查，不冒称 GPU 全像素数值等价。诊断预检与生产编码耗时分离。

### RL-R06f C9L5 — AV1 pre-grain bars + text subtitles
- L0 复核 NativeAv1Core.BuildFilterGraph、NativeHevcCore 既有 Digital Grain 图、ResizeCore 和 NativeSubtitlePrepareCore：AV1 独立黑边、烧录字幕位于颗粒之前；HEVC/H264 的黑边和字幕位于颗粒之后，不能搬到前面。AV1 Resize bars 同样位于颗粒之后，保留现有保护。候选仅扩大 AV1 独立黑边及成功准备的文本字幕，将原 drawbox、字幕转换/烧录及二次 8-bit 量化完整保留在 Shader 前；FRUC 资格副本清除已由实际生产图处理的旧标志，原字幕准备失败/清理路径不变。不改 HDR Preserve、HEVC/H264、硬解、Film Border；无新 GPU 字幕实现、无额外下载。L1 在原真实生产准备中组合独立 bars/字幕有无及 CPU ordinary/GPU FRUC，验证顺序、8-bit 边界、Resize bars 负例及缺字幕失败；仅用 plan-only shim 复制 ASS fixture 模拟工具转换，不声称 GPU 验收。L3 一例 HLG Hable→FRUC→GPU composed LUT→独立80px上下黑边→文本字幕→G05d→AV1，自动生成外部 SRT 双时间段，原素材及工具复用。视觉确认黑边、字幕时序和画质；不要求用户另找字幕。L2 待验，L3 NOT_RUN。后续硬解审查需核对 HWD Select 实际 decode backend 与混合设备图，不直接删除保护；HDR Preserve 需专用原10bit亮度算法，不套 SDR shader。不新建分支/PR/Release。

- R06f C9L5 L2 PASS：run 46409823958，Artifact 15372864634 SHA256 f1baded2c5d81d5f5bf04da79d620f70763aee5e1c3e7303669a78d4e4c1928e；完整源码 commit 13b46be6f04e99ff39956ad4f71f5de17e96f498、归一化 LF 的关键 blob 与 Git 一致，EXE SHA256 d2e367b012432631f3f98f1ccfb56b4abfcd9c9c49a051e94222a8e41d677bb1 与实机一致。L3 Results_RL_Batch_bb28962e8696.zip SHA256 ab537a95aaef6dea8e1d7d97c57c1c2eca7016b827c7a2ef002eb3a89a294ab9：实际生产 prepared observer/编码/remux PASS，806帧、96.59fps/8.34s+remux0.08s，实际 1920×1080 100fps BT.709 TV 10-bit、libass字体初始化、无 FFV1。Python 最终命名漏判 _SUB 后缀，且旧清理逻辑在 hash 前校验失败时可能删除成品；独立媒体/视觉 NOT_RUN，不计L3通过。已在本地重放原始 runtime.log 的 actual_route 验证 PASS。R06g V3J7 仅测试工具修复：Python 命名与实际 adapter 同步、正负回归、编码成功后先记录输出指纹并保留成品（含校验失败）；续跑入口核验原批次 ZIP、manifest、EXE、素材、LUT、工具 SHA256，成品仍在则仅补核验，否则只复跑原唯一用例，原短片不再截取。既有成品原始 hash 缺失时按原输出路径/大小及独立媒体证据校验并明确记录限制。生产核心完全不变，不新建分支/PR/Release。L2 待验，L3 待补验。

- R06g V3J7 L2 PASS：Windows run 46411034679，Overlay 15373259796 SHA256 ced6b5bb4c9a230defd18191e1e0f5bb1d75225c686465260ef06b7cade76b5f。L3 Results_RL_Batch_db7e3c8ce4f8.zip SHA256 f32e723b705c9ca62b42084178bf14aea6c9bb44b4f4e27ab490dadb7fed24ec，原 manifest d5655adde65d019e54314d55028bd5797200a8413f8ff3ac1ccc857431a8ee32、C9L5 EXE SHA256 d2e367b012432631f3f98f1ccfb56b4abfcd9c9c49a051e94222a8e41d677bb1、原 HLG 短片、LUT、FFmpeg/ffprobe SHA256 均相符。旧清理导致原成品缺失，实际仅复跑原唯一用例；结果 806 帧、94.97fps/8.48s + remux 0.08s、1920×1080 100fps AV1 Main10 BT.709 TV SAR1:1，输出 SHA256 406a39c008dea09a78bbf23d36779025637d78bf5ed19b83a0d38bf97dae8620，实际 R04_DIGITAL_AV1_FRUC_GPU_GRADE_HDR_SDR_BARS_SUB_DIRECT，独立图/色彩/帧数/时长/音频包 SHA256/PTS/清理/名称及首例视觉门全部 PASS。原素材未改，测试 SRT 自动生成、0.5–2.5s FIRST、3.5–6.5s SECOND，上下各80px黑边。关闭 R06f/R06g AV1 独立黑边+烧录字幕代表路线，不再重测。生产 commit 仍为 13b46be6f04e99ff39956ad4f71f5de17e96f498。

### RL-R07 · A11 hardware decode L0 review
- 复核真实 NativeExecutionPreparationCore.TryPrepare、HardwareDecodeCore.Select/ApplyArguments、BridgeExecutionCore.BuildStartInfo、NativeAv1Core/NativeHevcCore：HWD 初次准备清除旧 backend/source，探测实际 get_format cuda/d3d11 后二次准备；仅源视频 input zero 注入 -hwaccel，不对 IVF/remux stream copy 注入。现有 HWD 探针是独立首帧解码，不验证后续 Vulkan→CUDA 混合设备图；G05d 对请求/已选 backend 整体拒绝。已核实源连续性：R06f 完整 Git archive + R06g 仅测试/AGENTS/TODO/workflow 八文件差异。下一步应按真实已选 backend 与源绑定、实测 P010/CUDA 能力分层，保持未选/不支持和既有 S4、HDR Preserve、NVEncC 等保护；验证实际命令的 HWD 注入、实际硬件解码选择及最终编码图，不能把独立首帧探针当作混合图证据，也不能宣称全链零拷贝。优先合并 AV1/HEVC 共享前缀的代表性验证，不重复已验收字幕、Crop、Resize；尚未修改生产核心，L1/L2/L3 新路线未执行。

### RL-R07a N8Q4 — mixed-device diagnostic before production admission
- R06f source archive and R06g overlay SHA256 verified; current HEAD diff only 8 test/doc/workflow files. L0 confirms -hwaccel without hwaccel_output_format: existing CPU frame quantization before Vulkan upload, then CUDA encoder handoff; not zero-copy end to end. First diagnostic keeps all production guards: test adapter calls actual HardwareDecodeCore.Select on the existing ordinary AV1 G05d prepared graph, binds selected backend/source, uses actual BridgeExecutionCore injection, validates source input zero and remux isolation, enables debug only on real encoding process. Independent evidence requires actual process get_format backend, successful encode/remux, frame/PTS/audio checks and visual gate. One prior H264 SDR short clip, no LUT/FRUC/HDR/resize re-test. Test-only output naming unchanged; no production code change. Windows L1/L2 pending, GPU NOT_RUN. No branch/PR/release created.

- R07a N8Q4 Windows L2 PASS run 46413498701, Artifact 15375387581. EXE SHA256 24368351530c414402c5ca73cb113515245aa1a6be03527777eecfbba756038a matches CI proof and result. Results_RL_Batch_dd4e764e49fe.zip SHA256 0e809e9b2e548f10a4b7a9305ba6d2d081d0ff94c76eeaf8dbe4ab2b6636d49e: real source cuda binding, production Process args, actual decoder thread NVDEC initialized, system-memory nv12 at graph input, G05d Vulkan/P010/CUDA AV1 202 decoded/encoded frames, 0 decode errors, 0.99s, remux PASS, frame/color/SAR/PTS/audio payload PASS. Original FAIL is test parser incorrectly including pre-thread yuv420p stream-info selection; raw result retained, visual by user return convention, no rerun of diagnostic. Corrected parser restricts evidence to decoder-thread lifetime and checks NVDEC init, full decode count and CPU-frame boundary.

### RL-R07b K6T8 — source-bound CUDA production admission
- Native AV1/HEVC actual preparation passes source path to shared G05d eligibility; only selected CUDA backend bound to source, non-planning, ordinary non-interpolated SDR and existing capability/geometry/filter guards qualify. No change to HWD probe/injection, CPU-frame 8-bit quantization, shaders, remux, naming, D3D11VA/H264/FRUC/HDR Preserve/S4 restrictions. UI's pre-selection reason remains conservative. Test adapter uses real TryPrepare with FG_GPU_DECODE=1; verifies backend binding and _HWD suffix without post-preparation environment injection; real decoder debug evidence and existing graph/media checks. Same H264 source, HEVC then AV1, one batch; AV1 validates actual second preparation rather than repeating R07a diagnostic. L2 pending, GPU NOT_RUN. No new branch/PR/Release.

- R07b K6T8 Windows L2 PASS run 46415210222, Artifact 15375619782 SHA256 ac376be31acf70d47c3c0a9eff35920ffaf3ec20075c3ea73e24ce25386a181f; source archive commit 78bfad65cc3e36980afee5019f70d478dd9f4032, EXE SHA256 aa2a754c59ea12c6a2e7346fc30b2abdcb13c2f51e249f342191f8659444ace9 matches proof/results. Results_RL_Batch_9b038ab4d7c3.zip SHA256 62e06b8ce0c7713331f11e4b676495a5127812c5552c4fc322ba9dfc11a51983. Both real production HWD + G05d paths PASS, same H264 source SHA256 a204b5f1e106561714c50b2c57e5264b791c17840d0eb7db427be143b02de3e2, both 202 decoded/encoded frames, 0 decode errors, actual cuda, _HWD suffix, media/PTS/audio hashes PASS. HEVC encode 0.99s, AV1 1.00s + remux 0.02s. Outer batch visual FIRST_CASE_PASS records automatic playback of HEVC only; raw AV1 visual NOT_RUN is preserved. User subsequently explicitly confirmed manually opening and watching both outputs of all previous two-case batches, including R07b, with no abnormal visual observations. Both R07b outputs therefore have user-confirmed visual PASS; earlier two-case visual acceptances remain valid. No repeat playback or encoding required. Retained AV1 output (SHA256 2b356c564a3b2be5f0d321cb31cdc7766c527dfe56b0c0de35acd27117b0999e). Historical batch-first visual gates are not proof other outputs were viewed; preserve originals. R07c M4P9 test-only: shared --visual-gate opens/confirms each successful output before continuing, records ALL_CASES_PASS/PARTIAL/FAIL/NOT_RUN, missing output and rejected visual fail, retained outputs untouched. AGENTS updated; no production changes. Windows test-only CI pending; no new branch/PR/release.

- User clarification: previous two-case batches were all manually viewed in addition to the first automatic playback. Preserve raw runner visual fields as original evidence; manual confirmation closes the outstanding visual evidence, including R07b. R07b L3 PASS, no repeated testing. R07c is a test-tool improvement only, not a prerequisite for retrospective acceptance.

- R07c M4P9 Windows L2 PASS run 46416826381. Production unchanged. R07b and earlier two-case visual acceptance confirmed by user, no repeat.

### RL-R07d J8M3 — selected CUDA + SDR FRUC
- L0 reviewed full R07b archive (SHA256 ac376be31acf70d47c3c0a9eff35920ffaf3ec20075c3ea73e24ce25386a181f) and five test/doc/workflow differences to d1c9d45. HWD ApplyArguments injects only source input zero, no hwaccel_output_format. Existing HEVC G05d graph inserts SharedFrucCore.InputFilter before quantized grain; AV1 uses same FRUC CPU-frame boundary, same-binary direct IVF prerequisite and final remux. Admit only explicit FFmpeg FRUC in existing source-bound CUDA SDR predicate; existing interlace, HDR, other interpolation, S4 and device/geometry guards retained. Extend common adapter contract for AV1/HEVC selected/wrong-source/NVEncC FRUC gates, reuse existing actual graph/PTS/media checks and R07 real decoder evidence. First GPU representative AV1 FRUC 2x using same H264 clip; no ordinary HWD repeat. HEVC FRUC remains pending separate runtime evidence if required. Per-output visual gate from R07c included. L2 pending; GPU NOT_RUN. No new branch/PR/release.

- R07d J8M3 L2 PASS run 46417771074, artifact 15376623484 SHA256 f6d846ecf35bf55a0cb5f33ea4b9ab76ad2d40d8344bb087a80e70c73a32e19a. Independently downloaded archive, Git archive comment 96c495caafcaca3cac0412f5567224dea88aba2e; eight critical LF Git blobs match, EXE SHA256 dfaf721c74f452c772aa89ae0648e54d89d92fe93f352adf3ff61e978ef66ad8 matches CI proof and actual result. L3 Results_RL_Batch_ca8544af45f0.zip SHA256 58f9414fc94aaadee19f2ae29979996104fc9c60911e96514a8fd339f54824a7, input SHA256 f4823dbec6f8cbd0eeae2c27b680884625881159147edcece6f4b654137475f8. Actual source-bound CUDA decode, H264 202 decoded frames 0 errors, graph input nv12, FRUC50 grid4, 404 AV1 frames 215.90fps/1.87s + remux 0.04s, no FFV1, actual output _FRUC50_GS_DG55_HWD, media/PTS/SAR/audio packet SHA256 and ALL_CASES_PASS visual. Close representative AV1 SDR HWD+FRUC, no repeat. R07c visual gate verified for one case; per-output two-case contract PASS in CI.

### RL-R07e P4K7 — H264 CUDA decode, remaining SDR FRUC representatives
- Compare R04k L3 H264 FRUC CUDA NV12 8-bit tail and R07d actual CUDA decoder CPU NV12 ingress; HEVC shares native G05d EncoderGraph, H264 adds already validated scale_cuda=format=nv12 after existing P010 Vulkan/CUDA handoff. Minimal shared HardwareDecodeEligible extends encoder list to H264, no algorithm/command generation changes; real capability and existing SDR/interpolation/geometry/other guards unchanged. Expand adapter and independent actual encoder evidence for H264, retain wrong-source, D3D11VA, unsupported mode and NVEncC negative checks. Two new cases, H264 FRUC first then HEVC FRUC, same short source and per-output visual gate. No AV1 or ordinary HEVC repetition. HDR/ D3D11VA remain guarded; L2 pending, L3 NOT_RUN; no new branch/PR/release.

- R07e P4K7 L2 PASS run 46418892020 artifact 15377304211 SHA256 3bb850eead37f9286e2e88ce9df3ca5f0c5806eb4caa7dae489e84644ae4e7cc; independently downloaded full source/EXE, proof GitCommit f989a58ee9362a713e4ce09cd261b8f86091f585 and EXE SHA256 ed8db952599bb1a2158b7188f67a21d03ea7f550000e72dd30344ec30230ead5 match result. Results_RL_Batch_e611688803ad.zip SHA256 381c6160e6e0d8ab1a4e8163549527a25d7a65bfa6d6db681403c884e8d17def: same input b55f2e0c26b6eafcbee4b76a18b1a95ceff1c0bb6253d4bcba27c18a7231dc07, actual CUDA 202 decoded frames/0 errors, CPU NV12 input, FRUC50 grid4, G05d P010→CUDA, H264 scale_cuda NV12 404 frames 188.89fps/2.13s, HEVC Main10 404 frames 225.42fps/1.79s. Both naming/colour/PTS/SAR/audio packet hash and separate visual gates PASS (ALL_CASES_PASS). Close SDR HWD FRUC representatives across all three encoders, no repeat.

### RL-R07f V6H2 — selected CUDA HDR-to-SDR
- L0: compare R07d/e CUDA software-frame boundary with existing R05d/e and R06 HLG Vulkan Hable→FRUC→8-bit→G05d graph. HWD injects only -hwaccel, no hardware output format; 10-bit decode should return CPU P010/yuv420p10le before the existing tone mapper. Expand only shared HardwareDecodeEligible to actual NvencToSdr; existing RouteReason requires G06cHdrCore.SourceEligible and measured interop. HDR Preserve, non-FFmpeg interpolation, field, D3D11VA and S4 guards unchanged. Contract PQ/HLG converted policy and Preserve negative for all three encoder modes, real source binding unchanged. One HEVC Main10 HLG→Hable→FRUC100→Digital Grain→AV1 representative, reuse existing HLG short clip and persistent asset resolver, no LUT or SDR repeat. Existing independent graph, metadata/timestamp/audio, actual decode and visual gate. L2 pending L3 NOT_RUN. No new branch/PR/Release.

- R07f V6H2 L2 PASS run 46420279239 artifact 15379180492 SHA256 373da9d312b14a0c3a0e0f6009230c7a53e99e10c3275f91c916f1bc5cfc2437. Downloaded archive, Git commit 5c278fe54ff906da820f9cab36f217cd4e8ea3dc, eight key LF Git blobs verified, EXE SHA256 782992ea495e72c27f9d9a7c4a00104c04f35da5c250a3fc07047fc4eb187e4d matches CI proof and real result. L3 Results_RL_Batch_30a5461ca856.zip SHA256 120714722ac7d022e4b36ba1f3a5fba9cedfb1a6a1c904bb5be52e2456f94e8c, source SHA256 913d91092788fd05af03f86ffaad295c07f323254891764ef7f0a657a3b535f4. Real HEVC NVDEC 403 frames/0 errors, CPU p010le ingress, BT.2020 HLG TV→Vulkan Hable BT.709 TV→FRUC100 grid4→8-bit G05d→P010 CUDA AV1 IVF/remux, 806 frames 187.41fps/4.30s + remux 0.08s; _HWD name, all media/PTS/SAR/audio hash and ALL_CASES_PASS visual. No repeat. This is not zero-copy from decode.

### RL-R07g T9N4 — D3D11VA fallback diagnostic
- L0: HardwareDecodeCore.Select tries CUDA then D3D11VA; actual FFmpeg ApplyArguments supports both and source zero only, never injects into remux. CUDA is preferred on RTX 4080, so normal selection cannot intentionally cover the D3D11VA fallback. No changes to production backend priority or G05d admission. Test adapter explicitly binds D3D11VA only to the already prepared real R07f graph, uses real ApplyArguments at actual process start, checks input zero/remux isolation, and demands real decoder thread get_format d3d11, CPU frame ingress, successful whole decode (0 errors), existing graph/media/PTS/audio checks and visual confirmation. This is a test-only backend override, not evidence of normal Select choosing D3D11VA. Reuse the same HLG clip: only new backend is under test, high-bit-depth case selected to cover relevant transport boundary. No new dependency, no additional first-frame probe, no CUDA rerun. Production EXE unchanged in behavior. L2 pending, L3 NOT_RUN; no branch/PR/release.

- R07g T9N4 L2 PASS run 46422336472 artifact 15379362834 SHA256 3201c206206d3272f7ea11bd301c45c4f712dc906719c506afef43ef695fd3d4; full source archive comment a52629ec44722a45030f7ad09c9e932e044fe626, all eight critical LF Git blobs and EXE SHA256 a3668599e8a73f632edcbc4654f3eb7589013a153178cd7e4a3d25a1070b79d3 match CI and result. L3 Results_RL_Batch_a032c52c9e02.zip SHA256 70bdac047817cf82c6b85c50b71da5ab1dd7fea3e9290c0bb909394a1b99bdbc, same HLG source SHA256 913d91092788fd05af03f86ffaad295c07f323254891764ef7f0a657a3b535f4. Real decoder thread chose d3d11, hevc_d3d11va2 initialized, CPU p010le ingress, 403 decoded/0 errors, Hable→FRUC100→G05d→CUDA→AV1 806 frames 177.81fps/4.53s + remux 0.09s, all media, PTS, audio hash and visual PASS. Output SHA256 cd9beb333d5898f1854a6f63e814ca3922070b343995580f90156935f35615ad. Test-only selection, not normal fallback selection. Keep CUDA priority, no repeat HLG GPU test.

### RL-R07h L8V5 — D3D11VA production admission
- Extend existing source-bound predicate to accept the verified d3d11va backend, retain CUDA priority and all capability, planning, source, HDR Preserve, interpolation, S4 and geometry constraints. No change to Select or ApplyArguments. Extend existing contracts to both backends and reject unsupported/unbound state, require actual d3d11va2 init in log. Test adapter supplies selected state (not post-prepare request injection), invokes shipping TryPrepareCore and SharedInputTimelineCore.Bind, checks real _HWD and real execution. Explicit test-selected state, not claim that normal Select chose D3D11VA. One new 8-bit H264 SDR→FRUC→HEVC case using prior SDR short clip; covers alternate bit depth and genuine selected-state preparation, no repeat HLG/AV1 or CUDA. L2 pending L3 NOT_RUN. No new branch/PR/release.

- R07h L8V5 L2 PASS Windows run 46423899236, artifact 15380312231 SHA256 5ea3d9998e0ac1cf6cf0a2d4316e67a7e93ae459e1cb879b991e17c5cbfd31f1; downloaded archive comment b53d8bdd6ed5acd8081fd8da1480a06b16cb0918, ten critical LF Git blob hashes independently matched, EXE SHA256 f2848c6d5f81132ab6c9b518587eb8689161241876980da01d0babe19b51820f matches CI proof and real result. Results_RL_Batch_c26e5839d842.zip SHA256 5da5edd6f1f802458755dd16ccc2c5fcdf9fbc3e586e6baf53df42d54377eff6; source SHA256 652401ed51e0b30838dbcca85064891237313e44ce22c5b75b0195db2d147544. Actual selected-state production preparation and timeline binding, source zero -hwaccel d3d11va, actual decoder thread chose d3d11 and initialized h264_d3d11va2, CPU NV12 graph input, 202 decoded/0 errors, FRUC50 grid4, 8-bit G05d -> P010 Vulkan/CUDA -> HEVC Main10, 404 frames 228.36fps/1.76s, exit=0; 1920x1080 BT.709 TV SAR1:1 50fps, _HWD filename, format/frame count/colour/duration/SAR/PTS/audio codec and packet SHA256 PASS; output SHA256 03b9e0140ff828682f8c3fa1f04f222eef0d3885028eb37fc1046cec1a25045c; ALL_CASES_PASS visual. Test-selected backend, not natural fallback selection. CUDA priority unchanged. R07 L3 representative acceptance CLOSED; no repeated tests of accepted routes. No production change after R07h.

### RL-R08 — HDR Preserve 10-bit procedural Digital Grain (A10/A11 remaining)
- User explicitly requested new window after R07 acceptance. Next L0 only: inspect SharedGrainCore existing HDR 10-bit procedural pixel-grain CPU algorithm, NativeHevcCore and NativeAv1Core production graphs, G05d shader/graph, FGSIM and HDR LUT/Plate/FRUC P010 paths and pixel-grain preview. Current G05d SDR graph deliberately quantizes to yuv420p and is not suitable for HDR Preserve. Compare numerical 10-bit luma/chroma/range behavior, PQ/HLG transfer, BT.2020 matrix, full/limited range, clipping and existing grain amplitude/spatial-temporal behavior before choosing minimal transport optimization. Preserve HDR signal and static metadata according to existing policy, no promise of dynamic metadata beyond existing behavior, no SDR quantization or tone mapping, no accidental changes to SDR shader, AV1 metadata synthesis or FGSIM. Prefer existing 10-bit algorithm and validated P010/CUDA boundary; objectively compare actual pixels using reference and candidate before visual acceptance. First representative HEVC Main10 HDR Preserve ordinary 5–10s, no unnecessary combinations; expand AV1 and P010 FRUC after evidence. No new branch/PR/release. R08 L0 pending, no implementation or GPU run yet.

- R08 L0 verified 9509867a41d4c2fd4016ec2e049e18fab20532ff identical to branch, one TODO-only commit after b53d8bdd6ed5acd8081fd8da1480a06b16cb0918. Artifact 15380312231 and EXE SHA256 independently matched, source archive comment matches production. Reviewed SharedGrainCore, NativeHevcCore, NativeAv1Core, G05d shader, G02c/SharedFrucCore, HDR FGSIM and pixel_grain_hook in experiments/GpuSingleFrame/preview_win.c. HDR procedural reference has untouched 10-bit base U/V, 8-bit noise and range-normalized mask branches only, alpha10 and Y-only lut2 (black 64 TV/0 PC). Advanced preview already implements Y-only delta formula in source transfer domain; G05d SDR MAIN RGB multiplication is not an HDR substitute. FGSIM retains original U/V; P010 FRUC and G04c CUDA tail are validated transport techniques, not proof an RGB shader preserves HDR chroma. AV1 applies frame/subtitle before procedural grain, HEVC after; preserve ordering. Candidate direction: separate HDR code-value shader, reuse calibrated noise stages only; first verify native-luma hook or neutral 10-bit luma proxy plus untouched original chroma, then evaluate full P010/CUDA direct tail only with pixel evidence. Preserve existing metadata policy, no tone mapping, no SDR base quantization. Local FFmpeg 7.1.5 reference graph experiment on 512x128 eight frames, strength55, four PQ/HLG x TV/PC cases: exact chroma and black, unchanged four highlight code values, temporal grain and lower-two-bit diversity; PQ/HLG code-domain statistics identical at each range. No local Vulkan device (VK_ERROR_INCOMPATIBLE_DRIVER), no GPU result. R08 pixel oracle uses pre-encoder raw YUV reference/candidate, explicit provisional tolerances (2 code values / 20% for per-tile mean/std/spatial/temporal RMS), exact chroma/black/unchanged plateaus, darkening direction and low-bit diversity; calibrate tolerances on real Stable FFmpeg GPU evidence, never count oracle unit fixtures as GPU evidence. L0 reviewed, candidate production changes and GPU/CI acceptance pending. User requests larger batches, combined L0–L2 work and automated gated multi-case acceptance in one download; AGENTS updated. No new branch/PR/release.

- R08a Q7V4 independent diagnostic (not a production version): package FGS_RL_R08a_Q7V4_Pixel_Diagnostic.zip, SHA256 33a42bc4085164a8e1c0fee30496073026b31596c565057f506f0b5f4b951659, 756664 bytes; includes unchanged R07h reference EXE and complete diagnostic scripts, not a replacement EXE or another 100MB source download. Pixel oracle committed c68087b672155feea486b4d9bf4e985c34e41d34, blob 11bdeafe328f634395256d67ae91dbfb831d9f94 matches locally tested file. Experimental runner/launcher source included in diagnostic ZIP, not yet committed; retain ZIP for continuity. Reflects actual NativeAv1Core.AppendHdrProceduralFilter and G05d noise hook from SHA256-pinned reference; candidate retains original U/V, neutral full-range 10-bit code proxy only, independently replaces SDR alpha tail with HDR Y-only formula. Local FFmpeg 7.1.5 found lutyuv default clipval clips PC endpoints and automatic scale changed code values; explicit y=val and same-range/matrix swscale followed by HDR restamp solved CPU proxy identity (zero errors TV/PC, saturated chroma). Eight local reference graph cases passed oracle self-comparison (PQ/HLG, TV/PC, strength30/55/100). Python tests and BOM/CMD checks passed. Real Windows reflection, Vulkan identity and candidate shader not executed here; push-triggered CI result unavailable through current connector (combined status empty, push runs not exposed). Diagnostic does not modify production config or EXE, uses synthetic fixtures only, no visual gate; first failure stops expansion and keeps logs, reports and raw pixels locally. L3 NOT_RUN. User returns Results_RL_R08a_*.zip. No new branch/PR/release.

- R08a Q7V4 L3 diagnostic: Results_RL_R08a_04ba6e93a3c6.zip, pinned R07h EXE matches, actual Stable FFmpeg SHA256 2dcfa6d24b5076ab9f92b22655d241d76d549fdbe0e3ae7805cf5af9b5d29331, real RTX 4080/libplacebo 7.396.0. TV identity exact PASS; PC identity FAIL, 32768 changed samples, max absolute error 1; both FFmpeg commands succeeded with 8 complete frames. No exact failing code or plane in original summary; 8 grain cases NOT_RUN. Reflection succeeded. Do not admit the old P010 proxy or loosen the identity requirement. R08b M6K3 diagnostic uses original Y/U/V split, explicitly expands only isolated luma to full-range gray16, replicates to neutral RGB16, GPU RGBA64LE (GBRP16LE alternate only if first fails), extracts R and converts back to gray10, merges untouched original U/V and restamps source HDR. Both range tags and all 1024 luma values passed exact local CPU roundtrip for both carriers. Real GPU support/identity unverified. Automatically reads previous locally retained raw PC pixels if fingerprints match, reports exact per-plane code transitions without rerun. Both range identities required before eight independent objective grain comparisons; collect all statistical failures without relaxing thresholds. No production code or EXE change, no new CI or branch/PR/Release. Small diagnostic package FGS_RL_R08b_M6K3_Pixel_Diagnostic.zip, SHA256 e93e3954eb5ad6f42a8141aeba57e12da78105c972c7bc46c73c640615030c2a, 757648 bytes; scripts retained in ZIP, not yet committed. Return Results_RL_R08b_*.zip.

- R08b M6K3 real diagnostic Results_RL_R08b_79047869a1cb.zip: same reference EXE and Stable FFmpeg hashes as R08a. Previous retained raw PC output confirms only Y 1022->1021 (32768 samples). Both RGB16 carriers in both range tags produce identical 99712 changed Y samples across 234 distinct input codes, all -1; chroma exact, all eight grain cases NOT_RUN. Do not change production or treat ±1 as identity. Likely shared 16-bit intermediate precision/16->10-bit conversion interaction, not yet isolated on actual Stable GPU. R08c T9J2 diagnostic captures CPU and actual GPU gray16 intermediates and exact bucket reports, tests explicit normalized rounding plus bit-replicated restoration, and alternative centered code carrier (code*64+32, linear-tagged proxy, explicit bucket decode and exact bit-replicated restoration); all 1024 codes in both range tags exact on local FFmpeg 7.1.5 CPU transport for both variants. Explicit bit replication matters: local naive normalized rescaling showed 7424 mismatches on exhaustive ramp despite passing simple two-row test. Select a strictly exact GPU carrier only; prefer centered if both pass. Independently test GPU noise generation only, using original shipping CPU mask/blend/alpha/Y-only lut2 and untouched U/V, regardless of transport success. Local CPU-only noise graph glue checked for black/chroma/legal luma, not actual noise shader validation. Eight grain comparisons per selected candidate, all failures retained; up to sixteen comparisons if transport passes. Oracle thresholds unchanged. R08c ZIP FGS_RL_R08c_T9J2_Pixel_Diagnostic.zip SHA256 10b875545d197a937e7790f21459ad4aa8180fa62eb7bec821d97a2a8f4ec036, 762310 bytes; verified archive and unchanged reference EXE, Python compile/unit and script BOM checks. Scripts retained in package, not committed to production. Windows execution and GPU output NOT_RUN; no new CI, branch, PR or release. Return Results_RL_R08c_*.zip.

- R08c T9J2 actual Results_RL_R08c_aa26f5566031.zip SHA256 5fadb2b6dfc5b0d8a28c5538d89e6578f314aae068867100e69bd2ece86f84f8: same reference EXE and Stable FFmpeg. Round identity TV/PC all 1024 codes exact, zero changed Y/U/V, GPU 16-bit error max 31.8768 without crossing round bucket. Center failed already at CPU stage (417792 mismatched samples per range), rejected. Round and noise each 4/8 statistical PASS; all 16 chroma/black/legal luma PASS, PQ/HLG same parameter raw SHA matches. PC range reference noise final scale actually PC->TV; candidate noise labeled TV without code conversion, likely explains excessive variance (PC55 Y384 ref std 20.44 vs noise candidate 24.74). Round TV100 rare highlight residue failures remain. No production admission. R08d V5N8 corrects explicit noise range conversion; adds morphology-only GPU route using actual reference final CPU resize/range conversion; corrects round shader two-step alpha conversion (TV->gray8 then bit-replicated gray10, not direct TV->10); adds packed reference mask G and original ten-bit Y R/B, preserving original mask quantization, with exhaustive R identity and G code identity gates for both ranges. Local FFmpeg 7.1.5 exhaustive 256 noise mapping and alpha mapping both exact, six actual reference mask combinations CPU pack/unpack exact, packed R 1024 codes both ranges zero error, both new noise graphs CPU glue black/chroma/legal PASS, oracle unit test and Python compile/BOM checks PASS. Reuse neutral round identity only on matching FFmpeg and GPU device UUID/driver; otherwise recheck. No repeat center. Up to 32 grain comparisons (four candidates x eight existing cases), unchanged oracle, independent failures collected; first packed transport failure blocks packed only. Package FGS_RL_R08d_V5N8_Pixel_Diagnostic.zip SHA256 f041e01c66fa1381f0618330dce73a6ac4aa19dc05f0f3cc5030c2a9b087b592, 760154 bytes, includes pinned R07h EXE and diagnostic sources, no production code change, no Windows CI or GPU candidate execution yet. Return Results_RL_R08d_*.zip. No new branch/PR/release.

- R08d V5N8 actual Results_RL_R08d_6169c5bd79ea.zip SHA256 8e7296dd5b9bb94f6528561227b68e998dd1e457719b6d7372752301af07932c: pinned R07h EXE and Stable FFmpeg match. Noise and Morph each 8/8 PASS; Packed 7/8, Round 6/8. Packed exhaustive Y and G mask identity both ranges PASS; Round identity reused with matching GPU/driver. Round HLG PC30 loses low-two-bit diversity at Y16, both Packed and Round PQ TV100 lose it at 937–939. Overall 29/32, retain failed routes as diagnostic only. Range correction successful, unchanged oracle; no production or visual admission. R08e F4P7 benchmarks only Noise/Morph against reflected shipping HDR filter (actual resolution passed to reflection), 1080p PQ TV 120 frames and 4K HLG PC 192 frames, 24fps, strength55, synthetic source, P010 null output, two reverse-order trials per case, default filter thread scheduling, sequential. Wall time and FFmpeg benchmark rtime retained, frame counts and HDR metadata checked. Need actual benefit before production integration; this is graph throughput, not NVENC or production acceptance. Local FFmpeg CPU reference smoke test and progress/metadata parser both ranges PASS; Python compile, ZIP integrity, EXE SHA and BOM checks PASS. No Windows/GPU execution yet. FGS_RL_R08e_F4P7_Performance_Diagnostic.zip SHA256 d8f9ab458aca89da1c2cd7cde18a832b925b40fc293af1c83417c8f5d35d41da, 766734 bytes. Scripts retained in ZIP, no production change, branch/PR/release or new CI. Return Results_RL_R08e_*.zip.

- R08e F4P7 actual Results_RL_R08e_a1edc7806020.zip SHA256 dc0d966bb0a7049652409294d5c00ac82d41862734c75a8438b1a06c520b4fd8, both pinned EXE/Stable fingerprints match; 12/12 execution/media checks PASS, visual NOT_RUN. Median wall seconds 1080p PQ TV reference 1.065, Noise 8.406, Morph 13.690 (speedups 0.127/0.078); 4K HLG PC reference 6.654, Noise 49.147, Morph 85.064 (0.135/0.078). Both pixel-qualified hybrid candidates rejected for throughput, no production admission; actual graphs add RGBA conversions, upload/download, extraction and merge, individual bottleneck costs not isolated. R08 GPU optimization DEFERRED: Round/Packed failed pixel oracle, Noise/Morph failed throughput. Do not repeat or weaken criteria. Existing HDR 10-bit CPU grain + hardware encoder retained. Future GPU work requires a materially different fused native-plane path, not another mixed-format roundtrip. R08f H3M9 independent CPU exact optimization: both NativeAv1Core and NativeHevcCore use first upscale solely to establish noise seed dimensions, then overwrite every Y/U/V code with 128. Test two candidates (nearest-neighbor seed upscale only; fused 10->8bit seed conversion plus nearest-neighbor upscale) without changing final grain downscale, HDR base, mask, RNG or timestamps. Local FFmpeg 7.1.5 exact 8-frame hashes for both candidates across 20 combinations, 5 sizes, PQ/HLG, PC/TV and 30/55/100; local default-thread SHA256 parser and actual HDR output metadata smoke PASS at 1080p PQ TV and 4K HLG PC. Local timing indicates potential benefit, not Windows performance proof. R08f package 772360 bytes SHA256 af2fb62c58bec56b56e8e1afd6528863535485b25d7f442f817eb4c4d484e4de; unchanged reference EXE, diagnostic sources included, 40 exact candidate comparisons then only eligible candidates benchmarked against reference, two reverse-order trials at the existing 1080p/4K sizes. No new GPU tests, no visual test, no production code changes, no new CI/branch/PR/release. Windows exactness and speed NOT_RUN. Only if actual Stable results justify benefit consider integrating both cores together; otherwise stop this optimization. Return Results_RL_R08f_*.zip.

- R08f H3M9 actual Results_RL_R08f_abb5661aa2de.zip SHA256 12cbcf19e31fe607496d5042038541fdb45b7f983d42f4a174a2666ba5a8a86f, reference EXE f2848c6d5f81132ab6c9b518587eb8689161241876980da01d0babe19b51820f and Stable FFmpeg 2dcfa6d24b5076ab9f92b22655d241d76d549fdbe0e3ae7805cf5af9b5d29331 match. Independently parsed all 40 candidate/reference SHA256 framehash files (8 frames each, 320 comparisons including timestamps and sizes), all identical. 12/12 performance/media PASS, P010 PQ TV and HLG PC. Median wall time reference/neighbor/fused 1080p 1.055/1.054/1.040 s (1.001x/1.014x), 4K 6.733/6.569/6.358 s (1.025x/1.059x). Fused wins; both 4K trials faster than both reference trials, but benefit is modest and 1080p essentially flat. Accept as bit-exact graph-level candidate only, not production or GPU/visual acceptance. L0 verified both NativeAv1Core.AppendHdrProceduralFilter and NativeHevcCore HDR Preserve branch contain the same unique [seedsrc]format=yuv420p,scale=W:H,lutyuv=y=128:u=128:v=128,noise= prefix. Pending batched production change: replace only that prefix in both cores with [seedsrc]scale=W:H:flags=neighbor,format=yuv420p,lutyuv=y=128:u=128:v=128,noise=; preserve subsequent grain resize, range, HDR metadata, geometry/subtitle ordering, SDR, FGSIM, AV1 synthesis. Do not independently distribute a 100MB test package for this modest optimization; fold into next meaningful production batch, add actual graph contract in both cores and validate Windows CI and representative production HEVC/AV1 Preserve before claiming production PASS. R08 GPU study CLOSED with GPU fast path DEFERRED, CPU candidate pending integration. No further standalone R08 diagnostics or repeat GPU routes without materially different native-plane method. Production baseline unchanged b53d8bdd6ed5acd8081fd8da1480a06b16cb0918; no new branch/PR/release or CI requested by this documentation-only change. Next L0: inventory remaining A01–E06 restrictions and choose related high-value batch; preserve existing acceptance evidence.


## RL-R09 L0 reconciliation (2026-11-30)

Baseline verified: branch at 5b9ea35f50384e1df3819b1f9bdef1300fa92199, 11 commits ahead of accepted b53d8bdd6ed5acd8081fd8da1480a06b16cb0918; only AGENTS, TODO and the R08 pixel checker changed. Artifact 15380312231 and embedded EXE matched the pinned SHA256 values. Status below distinguishes accepted representative routes from unverified residuals; do not count residuals as PASS.

| ID | Reconciled status / residual |
| --- | --- |
| A01 | Model gate removed; real capability required; close fixed-model restriction. |
| A02 | PC/TV BT.709 admitted; explicit BT.601 normalized LUT still needs color-domain equivalence, not generic tag removal. |
| A03 | Missing SDR defaults implemented and accepted; FRUC GPU LUT admission still separately constrained by intermediate signal. |
| A04 | R01 SAR representative routes accepted; retain actual geometry protection. |
| A05 | Source formats expanded (including legacy yuvj); actual 420/P010 conversion and interop constraints remain. |
| A06 | Plain Plate and LUT admission separated; close shared artificial gate. |
| A07 | HDR-to-SDR PC/TV PQ/HLG expanded; preserve actual supported input and signal boundaries. |
| A08 | R03 representative AUTO/Resize/Crop/grade/converted HDR variants accepted; ordinary HDR Preserve Plate still downloads P010; R09 candidate below. |
| A09 | R03 A09a-f accepted representative FRUC routes; do not expand PC/unknown GPU LUT until FRUC intermediate range semantics are verified. |
| A10 | SDR/converted HDR Digital Grain expanded to HEVC/H264/AV1; R08 GPU Preserve study closed/deferred; exact CPU seed optimization enters R09. |
| A11 | R04-R07 accepted selected LUT/grade/FRUC/bars/subtitle/HWD combinations; unvalidated combinations retain guards; not all combinations PASS. |
| A12 | Closed N/A: PixelGrainStrengthCore.Read returns 100. |
| A13 | Closed PASS K8V3; no repeat. |
| A14 | Selected CPU curve semantics retained; A14a/b independent GPU tail accepted, no forced algorithm substitution. |
| B01 | Ordinary HDR-to-SDR Overlay admitted; interpolated/Expand combinations separate. |
| B02 | Ordinary PC HDR Overlay accepted representative PQ; remaining HLG/level and complex combinations retain evidence boundaries. |
| B03 | PC SDR AI Overlay accepted; no repeat. |
| B04 | S4 mixed effects remain geometry/format-sensitive; separate directed study. |
| B05 | Expand plus interpolation remains restricted in FilmBorderEncodingCore; distinct order/PTS work, not R09. |
| B06 | Expand plus interlace remains restricted; actual deinterlaced graph needed. |
| B07 | PC BT.709 plain Expand accepted; BT.601/noncanonical paths require separate color validation. |
| B08 | HDR/geometry/effects Expand combinations not closed; keep existing protections. |
| B09 | AV1 border not integrated; separate native graph and container semantics. |
| B10 | Explicit experimental FGS_S4_GPU_FFMPEG override remains; no new dependency or global override in R09. |
| C01 | NVEncC SDR producer still outputs 8-bit; no unverified high-bit-depth admission. |
| C02 | PC HDR AI representative evidence recorded in R02; do not infer wider combinations. |
| C03 | R02k 12-bit OpenSVPFlow representative acceptance; close previous blanket rejection. |
| C04 | Explicit PRESERVE vs AUTO output policy corrected; accepted UI, no repeat. |
| C05 | HDR AI + FGSIM deferred. |
| C06 | AV1 source replacement remains separate from interpolated encode; need explicit suppression/synthesis semantics before changes. |
| C07 | R01i capability/version admission reviewed and accepted; retain genuine tool constraints. |
| C08 | TrueHdrCore.DownconvertsForAi explicitly handles 10-bit SDR to 8-bit; defer until native higher-depth proof. |
| C09 | NVEncC AttachProducer uses --avsw; distinct device and pipe synchronization study. |
| D01 | Av1RouteOptimizationCore.SimpleSource relies on verified regular MOV timeline; other containers not proven. |
| D02 | Direct AV1 container remains guarded by actual effects/timeline/HDR semantics; no blanket removal. |
| D03 | Accepted representative AV1 FRUC Digital Grain direct routes R05-R07; retain unvalidated combinations. |
| D04 | Accepted merged HDR-to-SDR FRUC Digital Grain path; other metadata/FGSIM paths retain intermediate file where needed. |
| D05 | NativeAv1GrainReplaceCore.CanUseDirectInput requires regular MP4 timeline; other containers retain existing path. |
| D06 | NvencHdr10StreamCore ordinary HDR optimization retained; expanded format/field-order semantics not yet established. |
| D07 | NativeAv1BakeCore GPU decode/depth combination requires independent format/visual evidence; not R09. |
| D08 | SVT-AV1-HDR separate build/FRUC integration deferred; no new software path. |
| E01 | R02j/m PC SDR preview representative acceptance; no repeat. |
| E02 | R02m explicit BT.601 and missing-tag preview improvements accepted to recorded extent; do not infer unviewed outputs. |
| E03 | AV1 replacement advanced GPU preview remains distinct research, deferred. |
| E04 | LUT preview shares admitted signal/capability routes; retain separately necessary preview constraints. |
| E05 | R01-R07 prediction/production fixes accepted per route; R09 uses shared admission for new hint. |
| E06 | R07 CUDA/D3D11VA selected-state G05d admission accepted; S4/NVEncC transport not implied. |

R09a K7M9 candidate: integrate R08f Fused seed-only change in AV1 and HEVC; add eight real TryPrepare graph contracts (mode x transfer x range). Add ordinary HDR Preserve Plate tail candidate using the already verified A09b/e signal stamp and derived CUDA device, independent of HDR LUT/grade/Resize prefix. Gate by actual source/Plate dimensions, measured P010 CUDA capability and existing ordinary route protections. Keep CPU-readable preview, original output metadata, and existing transport if exact terminal boundary differs. Add eight real HEVC capability-on/off comparisons, malformed graph negative, update two obsolete HDR Preserve exclusion assertions. GUI shares admission. L1/L2 pending, L3 NOT_RUN. CI produces matching contract build only, not a user package, until one-click runtime acceptance is ready. No new branch, PR or Release.

- R09a K7M9 production candidate commit 29e64ca5bb44bda5935933cfa0cb7330704d0e1f: Windows run 46440785683 compiled production, failed only new G05d test IList.LastIndexOf compilation. Fixed test lookup in 8758d12a30d79861135d1cdf151b10493416b7a2, Windows run 46440958781 all jobs PASS. R09b N6K4 adds the existing runtime adapter route contracts, grouped gated batch, and persistent asset launcher, no production code changes. Same short 1080p50 TV HLG clip for four outputs: HEVC and AV1 HDR Digital Grain (Fused), HEVC plain HDR Plate, HEVC HDR Plate + 720p Resize/LUT. Separate grain/Plate failure groups; each output is played for explicit confirmation. Actual executed graph, media metadata, geometry, frame count, PTS, audio packets, output retention and hashes checked. R09b L2 pending, GPU/visual NOT_RUN; do not repeat R08 pixel experiments or R07 routes. No branch, PR or Release.

- R09b N6K4 L2 Windows run 46441970535 all PASS at 7dde24014c884253007cd071a24732963d179a41, artifact 15390561111 SHA256 8dff92cd4b1b1e65b6180ea93f1d0445699dcf28bce30ff3d251287e00317e02; downloaded full source archive comment matches commit, EXE SHA256 e0cf197ab087b60d35623ab5888aedec24e381f33a9c816c96e07d6c53a7b786 matches proof and returned results. L3 Results_RL_Batch_b300efc21072.zip SHA256 cd276ed51c8b383f7e0be5ebf0fa737ff4b1ed153c8769c029ccb919fadb90e6; source 913d91092788fd05af03f86ffaad295c07f323254891764ef7f0a657a3b535f4, Stable 2dcfa6d24b5076ab9f92b22655d241d76d549fdbe0e3ae7805cf5af9b5d29331. HEVC and AV1 R08f Fused actual prepared/executed seed graphs, 403 frames each, 111.16/112.55fps, exact relative PTS and copied audio payload, HDR VUI/SAR/media/visual all PASS; R08f production integration CLOSED, no repeat. Ordinary HDR Preserve Plate actual Vulkan P010 -> CUDA -> HEVC Main10, 221.43fps, exit 0, output SHA256 da10a48b169fbe5b8cb887c2678f1051c30f8be535998b57067a342c7df98eb5; independent verification FAIL 405 vs source 403 frames (FFmpeg drop=2), visual NOT_RUN. Resize/LUT NOT_RUN. Do not admit Plate candidate as accepted. Source starts 0.06s, 50fps, duration tag/container 8.12s, actual 403 frames = 8.06s. Grain input and output capped by container 8.12s. Checked rampageX/FFmpeg master vf_blend_vulkan.c and framesync.c: dual-input init permits EXT_INFINITY after main EOF, no exposed shortest option, blend_frame copies top frame props; hypothesis repeated main EOF PTS can extend output under CFR. Not yet proven on actual Stable. R09c P7T2 small standalone diagnostic ZIP SHA256 8a88d2644314403a6a223d22977f8e5b5728f08235f63faff334edd16e16babc (21117 bytes): pin original source/Plate/Stable/ffprobe hashes, reconstruct the exact actual command and historical download tail; capture uncapped pre-CFR showinfo frame PTS/checksums, compare source packet PTS; inspect unmodified CUDA graph if historical does not show repeated EOF PTS. Only if repeated final PTS established and full source prefix exact, try metadata-only select='isnan(prev_selected_pts)+gt(pts,prev_selected_pts)' on Vulkan output before existing HDR signal stamp/CUDA upload, check exact raw prefix and checksums, then use original NVENC/CFR/audio args and full strict media/PTS/audio hash checks. No arbitrary frame cap, no altered output verification. Local FFmpeg 7.1.5 CPU synthetic repeated-PTS actual filter/parser smoke (6 -> 3 frames with identical first three checksums/PTS), Python compile, CMD/PS1 BOM and ZIP integrity PASS; actual Vulkan select support and real timeline NOT_RUN. No production edit or CI, no new branch/PR/release. Preserve prior accepted Fused tests; next return Results_RL_R09c_*.zip. Diagnostic code retained in standalone ZIP, not yet production integration.

- R09c P7T2 real Results_RL_R09c_8fa8c515bc1d.zip SHA256 99e8b8123accae14cac14905f3aed7684dcfe079030c21df4f0ae3e043c4025e: pinned Stable/ffprobe/source/Plate hashes match. Independently parsed raw showinfo: historical 406 frames, 403 exact source PTS prefix, final three repeats at 8.04s (grain pixels can change despite equal PTS). Candidate 403 frames, all 403 PTS and showinfo pixel checksums identical to original valid prefix. Actual CUDA/NVENC encode with metadata-only select immediately after blend and before HDR stamp/CUDA upload passes full media, 403 frames, zero relative PTS error, copied audio packet hash; output SHA256 ca0f3f2e66638ffdb4b175ef5867af3ab2bf5321ccf641044c0d7c0bfe18e4fd. Root cause confirmed historical blend_vulkan EOF extension, not new CUDA tail. R09d M8Q5 changes only G06cHdrCore.TryPreservePlateTail to insert the exact validated select expression; updates capability on/off production contract and actual C#/Python route checks including absent-filter negative. No arbitrary frame limit or relaxed validation. Historical non-direct fallback and other Plate graphs intentionally untouched; broader EOF remediation separate pending work, not claimed fixed. R09d batch only plain HDR Plate and Resize/LUT on same HLG source, each visual gate; no repeat Fused. L2 pending, L3 NOT_RUN. No new branch/PR/release.


- R09d M8Q5 L3 accepted: Windows run 46446973307 all PASS, artifact 15392810528 SHA256 e544e007e65c8bed10961edd33e698fc9e9e757092ea03fb320632e893f83a06, independently downloaded artifact, full-source ZIP comment 9607240871ddce5c9aae8d08c6630e0e52dd26b0, EXE SHA256 984a601b36adebe52f4902a65e44864990cb5b6d129f561700d39cea64fa6649 matches CI proof and both returned cases. Results_RL_Batch_aae787e566c9.zip SHA256 6fff79e5d0d30be464ce51d52141c8e2e62f1bb48df23c89c8a517c6715a2eda, source/Stable/ffprobe/Plate hashes match R09c. Actual prepared/executed graph contains the validated strictly increasing PTS select immediately after blend, original HDR stamp then derived CUDA upload, actual HEVC Main10. Plain 1920x1080 HLG TV 50fps SAR1:1: 403 frames, 216.66fps / 1.86s, output SHA256 77d34fb15fd38dc73dc163d6a9b23e151f5cf2d36a4502491de4c3651789d2ec. Resize/LUT 1280x720 same signal and cadence: 403 frames, 135.83fps / 2.96s, output SHA256 a908316e7120d3fbb030064a98ea98a8810e2ce6729fba25da187b4c67759a2a, original CPU tetrahedral LUT VEL Warm Film 75 C, LUT SHA256 4ca71fc3a3bbe7e5fa86a917596feb4fd1f7aa552be676ab52e8aca89e40b1ff. Both actual FFmpeg logs dup=0/drop=0, exit=0, media/frame count/HDR tags/SAR/packet PTS (zero relative error)/copied audio SHA256 PASS; batch ALL_CASES_PASS with individual visual=PASS. L3 CLOSED for R09 production batch including R08f previously accepted HEVC/AV1, no repeat. No branch/PR/release.

### RL-R10 L0 candidate — historical Plate EOF remediation

R09c demonstrated the historical download graph itself emits three extra frames at repeated final PTS (406 vs 403), with exact source prefix. R09d fixes the newly admitted Preserve CUDA tail only. Full R09d source inventory: NativeHevcCore ordinary non-S4 Plate builder still constructs unguarded blend -> download -> frame/subtitle -> format, and G04cLutCore.PlateDirectGraph changes only the terminal transport; NativeX264DigitalGrainCore also has an unguarded Plate blend builder. Existing SharedHdrPreprocessCore.MergeEncodeArguments adds the same select at output, SharedInterpolationEncodeCore.NormalizeRenderedCadence/BuildRenderCache already protect their render paths. G02cFrucPlateCore.ApplyVerifiedGraph depends on exact graph tails; S4 uses different clock/geometry composition. Do not blanket-replace every blend graph or add duplicate select filters, do not change FRUC or S4 behavior based only on an ordinary HLG test. Next L0: review actual final arguments after ordinary, merged HDR, FRUC, SVP, field, S4 and shared render timeline preparation; identify unprotected ordinary paths and minimally apply a shared or narrowly scoped pre-download/post-blend PTS guard, with a capability-off case and normal SDR path contracts. Assess VFR/discontinuous input semantics and any remaining genuine timing constraint before extending. R09 accepted production baseline 9607240871ddce5c9aae8d08c6630e0e52dd26b0; no repeat of its four accepted cases unless impacted. Prefer fold remaining related timeline changes into next meaningful batch, not a standalone repeated full test cycle. L0 inventory only; no R10 production modification or new CI requested yet.
### RL-R10a J7K4 — L0 audit and L1 candidate

- Baseline fa4edb46cd1f4ac5701bbb36eb66893829513e14 is exactly one documentation-only commit above accepted R09d production 9607240871ddce5c9aae8d08c6630e0e52dd26b0. Artifact 15392810528 and embedded EXE SHA256 matched; complete source archive commit matched.
- Ordinary non-border NativeHevcCore and NativeX264DigitalGrainCore lacked the EOF guard in normal/field and NVEncC pipe paths. Add the known R09c expression immediately after the exact Plate blend boundary. Existing R09d Preserve direct guard unchanged. FRUC adds the same guard only after G02c has rewritten the final actual graph; merged HDR and shared cache/cadence adapters retain existing placement and avoid a second guard. Unrecognized and film-border graphs remain unchanged; no new dependency, download, forced frame cap or hardware gate.
- Upstream blend_vulkan inherits top frame properties and framesync uses EXT_INFINITY on the main input. Strictly increasing VFR/nonzero origins can retain their timestamps; true duplicate/backward source PTS are not distinguishable from repeated blend PTS using this expression. Discontinuous/nonmonotonic and S4 clock semantics remain unaccepted, require separate evidence. No broad global blend replacement.
- L1 adds actual HEVC/H264 ordinary graph/clock, capability-on/off HDR Preserve graph, final FRUC preparation using plan-only metadata shim, and guard idempotence contracts. Windows CI contract-only artifact, GPU/visual NOT_RUN. Do not ship the old R09d launcher with this build. L3 needs a consolidated affected-route batch including CPU Plate, field, ordinary and interpolated cases after Windows contracts pass; do not repeat R09d accepted CUDA or R08 research.

- R10a J7K4 L2 PASS Windows run 46451542798, artifact 15394267506 SHA256 ef51622aaa4fd6a80e771b9c612b3c907464f23a37ae21aa4b5bfc263d796c52, EXE SHA256 18c4cd5edd44ba3157825a0cffd73cbca517178a309e8a2e83631e69c910761d. R10b V7M3 adds directed actual prepared and executed graph checks and media oracle for ordinary HEVC Plate/LUT, H264/x264 download, HDR capability-off fallback, FRUC direct/download, BWDIF CUDA and VFR nonzero-origin derived fixture; uses existing gated runner and stored assets, each output explicitly reviewed. No production code modification in this batch; L2 pending, L3 NOT_RUN. Nonmonotonic source and S4 remain excluded. No new branch, PR or Release.

- R10b V7M3 L3 CLOSED: Windows run 46454125433 all PASS at eb2e0230e83b8071d402c4683e4cb4d5d9bc08af; artifact 15395196493 SHA256 998f8ff268892cbb24a47645a31a96f805d26b12bd2e37e3522ec05db261d77f independently verified, nested source ZIP comment matches commit, EXE SHA256 572f1c308216a884dd263dea1a0f1c706f8e73baa1e982a383cd250cc42ba100 matches proof and all nine returned cases. Results_RL_Batch_13833d6fd17a.zip SHA256 897896e7eeb075360efb181ae3ea3e3960965ec2ca50f8717cb38545b453f15d, manifest SHA256 8cfa143f69e4b902d0ef1560c43d2c23eaa6e7a1a33f2de66a380dd5a2a. Independently checked all nested source/output probes and actual process commands, exactly one validated post-blend PTS guard, correct download/CUDA boundaries, dup/drop zero, exit 0, all media and copied audio hash checks PASS; all nine individual batch visual PASS. Ordinary HEVC 202/202 192.46fps; normalized GPU LUT+Plate 202/202 163.70fps; H264 202/202 157.24fps; x264 202/202 96.93fps; HLG Preserve capability-off fallback 403/403 175.01fps; FRUC HEVC direct 202/404 187.80fps, H264 download 202/404 147.82fps; BWDIF CUDA 202/404 180.99fps, progressive output; VFR 173/173 with zero relative PTS error, source video/audio starts 0.400/0.080 and output 0.320/0.000, exact 320ms delay preserved. No rerun of accepted R09/R10 cases. R10 production baseline eb2e0230e83b8071d402c4683e4cb4d5d9bc08af (production code identical to R10a fe92f98d25a755e15471d62a302cafb8779c2f9b). Source nonmonotonic PTS and S4 not claimed fixed. No new branch/PR/release.

### RL-R11 L0 — border clock and residual Plate EOF inventory

- Reconciled S4/Expand clock in R10b accepted full source: NativeHevcCore S4 Plate builder passes blend_vulkan output directly to [fgsfilm_gpu_video] (optional geometry download/upload) rather than ordinary graph; FilmBorderEncodingCore.AppendGpuFilter has a distinct no-grain texture clock gate (GpuClockGated = !expand && !grainEnabled), while S4 Plate goes to two-input libplacebo and then CUDA. Expand GPU uses single-frame texture, normalizes video and texture to AVTB, splits source clock/exact picture, and uses two overlay_vulkan operations. Existing R9D2 timing evidence does not itself establish EOF behavior for Plate + S4. CPU Expand xstack shortest=1 is different from Vulkan framesync. The ordinary guard is intentionally excluded from border graphs in R10. Do not blanket insert at terminal vout or assume no-grain route failure.
- Next: L0 inventory actual S4 classic/Expand, CPU border fallback, interpolated and deinterlaced admissible graphs, and compare existing accepted tests and upstream framesync semantics. Only use a directed short EOF/PTS diagnostic where missing evidence justifies it; keep border color/geometry and clock unchanged, no forced CFR or frame count. Reuse accepted R09 HLG and R10 SDR/VFR fixtures, not a broad new matrix. No R11 production change yet. 

- R11a K8M4 L0: accepted R10b full source/EXE/artifact verified independently. Classic GPU Overlay loops raw RGBA; no-grain source clock gates texture via off-screen shortest overlay, Plate path lacks that gate. GPU Expand single PNG, AVTB on both inputs, two overlay_vulkan; CPU Expand uses source-derived split and xstack shortest=1. CPU HLG Overlay is separate zscale/overlay and its Plate builder is also excluded from R10 guard. Upstream fork master blend/overlay copy main props; libplacebo uses independent queued PTS and forwards status when inputs drain, not the same dual-input framesync. Exact Stable runtime still needs evidence. B04 FGB-02 requires progressive HEVC and actual S4 geometry/effects guards; B05/B06 blocked by TryCreate interpolation/fields gate; B07 explicit BT.601 and PC mixed effects remain gated; B08 HDR or geometry-changed Expand requires S4, subtitles/partial grain excluded. Do not remove gates based on L0 alone.
- Diagnostic only, production unchanged: one existing HLG TV 1080p50 fixture and 1080p Plate, Classic static Overlay no-grain control, Overlay Plate, Expand Plate, and explicit test-only existing S4 disable switch for CPU Overlay Plate. Actual production core prepares each route; observer derives uncapped raw post-blend trace and pre-encoder full graph trace (retains original output time bound only, substitutes download/showinfo/null for CUDA/encoder for diagnostic) without changing original encode command. Exact raw PTS, output geometry/color/bit depth/frame count/relative PTS/audio hashes, output retention. No forced frames, no new GPU gate or production download. Independent groups continue after failures; no visual acceptance claimed. Reuse R10b pinned EXE and existing asset cache, prioritize T600, no FRUC/AV1 or R10 re-encode. Windows CI no-GPU contracts pending; real GPU NOT_RUN. Next return one Results_RL_R11a ZIP and decide whether targeted guard/clock work is justified. No new branch, PR or release.

- R11a K8M4 L2 Windows run 46459800323 PASS, diagnostic-only artifact 15396809471 SHA256 132b4048a3f143ed5e17a1d372c0bff18bc4ea8ff933947f6d6c95f3b10c5dce; real Results_RL_R11a_b92d41e604bb.zip SHA256 ca5a33a1a1c480a3e2b3d8045452036b38828607ec77efe8288b2c4940bad9e8, R10b EXE and Stable/ffprobe/Plate hashes match accepted baseline. Independently checked actual commands, raw logs and output probes: RTX 4080, HLG TV 1920x1080 50fps 403 source frames. No-grain control raw/output 403/403 PASS, exact relative PTS/audio, dup/drop zero. Three Plate routes raw blend 406/403, first 403 PTS exact plus three repeats of 8.04s. GPU Classic raw border 407/403 (four new monotonic tail PTS), GPU Expand raw border 406/403 (three repeats), CPU Classic raw border 410/403 (three repeats plus four new PTS). All three actual encoded files 406 frames, same HLG TV/SAR; Expand 2196x1460. All three objective FAIL; no visual gate. Final select cannot remove synthesized monotonically increasing tail.
- R11b N6Q2 candidate: for ordinary non-interpolated progressive, full-strength Plate border (excluding HDR-to-SDR merged graph), reuse proven immediate post-blend PTS guard before download/geometry/compositor. GPU Classic reuses existing successful no-grain source clock: split cadence-normalized base software frames immediately before existing hwupload, no new GPU download or geometry/color change. GPU Expand retains AVTB/two overlays; CPU HDR Classic with this guard uses shortest=1 on existing overlay. No artificial frame cap or new CFR, no admission gate removed. FGB-02 interpolation, interlace, HDR-to-SDR merge and other B04-B08 combinations remain separate. Actual production plan contracts for HLG Classic/Expand/CPU, raw trace contracts preserve original encode args; early trace strips only unused clock branch; final raw diagnostic uncapped (original Plate input time bound retained). Windows L2 pending, GPU L3 NOT_RUN. Same HLG/Plate only, skip accepted no-grain control, three independent affected cases with strict frame/PTS/audio/tags/SAR/geometry and explicit individual visual confirmation; preserve successful files and one ZIP. No new branch/PR/release.

- R11b N6Q2 L3 PASS — ordinary Plate border EOF remediation accepted at production commit e5f670a56886b9e3d62b7770a0c00f84a630c369. Windows run 46540620284 all PASS; artifact 15435877836 SHA256 e4db8ac34b9d14397c89d837a0c52f53b7f3363820759e3196dc0638737a9ced, nested full source ZIP comment matches commit, EXE SHA256 a2f6dbbb412228ab10cc707f7d6ff8383b858d8b0ea510c35926c2233807ebd5 independently matched CI proof and returned run. Results_RL_R11b_98f291ccb2c1.zip SHA256 04c80316221c46c501ab2fe069bae945f9034e7bcc06c26ea16edfa90c72ab21. T600 Laptop GPU, original HLG 1080p50 source and same FFmpeg/ffprobe fingerprints as R11a; substituted Ilford Delta 3200 1080p24 Plate (different asset from R11a; not a matched pixel A/B). Independently re-parsed six raw showinfo traces and output probes/packet timelines: GPU Classic Overlay, GPU Expand and CPU Classic Overlay all 403/403/403 frames (post-blend/post-border/encoded), exact relative PTS, dup/drop zero, color/bit depth/SAR/duration/copied audio hash PASS; Expand 2196x1460, all three explicit individual visual PASS. Exactly one immediate post-blend guard in actual production commands, GPU Classic source-clock split and shortest texture gate present, GPU Expand unchanged two-overlay geometry, both GPU graphs no hwdownload and direct CUDA tail; CPU Classic shortest=1 and existing download. Ordinary EOF subtask closed; do not repeat these three or no-grain control. B04–B08 combination work remains separate; do not claim all border combinations accepted. User resolved Windows Store alias issue locally and explicitly requested normal launcher without additional Python detection patches; no launcher changes from temporary local workarounds included in this commit.
