# FGS · 媒体兼容性专项（P1 / v5.5.2 部分修复，其他路线延期）

2026-12-15：根据 dotOrcA v1.6.0 经验完成初步只读源码审查。用户决定等待推理额度充足后再启动；不创建测试分支，不修改生产代码。用户补充允许开发者制作短缺陷素材后进行一次集中 GPU 实机自动验收，不测试数小时原故障影片。建议每周额度恢复满额、五小时额度接近满额时由用户明确启动；这不是承诺完成所需额度。

## 2026-12-17 专项实施记录（历史，测试阶段）
- 实际基线 FGS v5.5.1 master `a5751a0a3dc5f0b47f951ba4b1d818fd48f9cfcc`；dotOrcA v1.7.1 main `c5af954aa4c7beb9190368923198292b0c3fbc98`。获用户明确授权创建 `test/media-compatibility`，不授权 PR、合并或发布。
- P01：固定 Windows Stable FFmpeg 9.1，合成约 5 秒素材，并验证实际包/帧及诊断。Classic/Compact 真实 X264 生产准备/执行基线 [CI 49997403696](https://github.com/rampageX/FilmGrain/actions/runs/49997403696) 全绿（观测，不是修复通过）。MP4 PNG/MJPEG 封面丢失；MKV 字幕、代表性附件及章节已保留；H.264/HEVC 损坏素材 exit=0 却分别只输出 149/121 帧；异常 MKV 输入末三帧 PTS 4900/4900/4892，普通 X264 输出末三帧均 4900。
- P02 候选：只处理一条主视频在前、单 PNG/MJPEG attached_pic 的普通 SDR X264 单输入单遍 MP4 图；保留原视频流计数和主视频选取策略，对实际编码参数限定为主视频流，封面独立 stream copy。其余图、硬编、封面在首视频位置、多封面、复杂资源轨均不改。既有章节/音轨映射、FastStart 和 MKV 行为不变。MP4 章节引用验证、长章节、RTP hint、未知数据轨、真实字体附件及其他编码输出组合仍待。
- P03 候选：直接 FFmpeg stderr 仅精确识别 H.264/HEVC decoder Invalid NAL unit size / Error splitting the input into NAL units；成功退出仍保留成品，但状态及队列记录为警告，不当作干净成功。非零退出、取消、发布提交、完整日志、失败成品保留/清理策略不变。未实施码流修复、容错参数全局调整、独立 pipe/RIFE 日志解析、自动无损 remux（缺少可证实仅封装损坏的真实生产样本）。
- P02/P03 实际候选 [CI 49999389818](https://github.com/rampageX/FilmGrain/actions/runs/49999389818) Classic/Compact 全绿：PNG/MJPEG 封面包哈希、章节、帧数、主视频实际编码选项及 PTS/DTS、音频包 SHA256 等一致；正常 H.264/HEVC 无误告警，损坏输出带警告、输出保留、严格模式非零退出、验证失败清理/保留及前警告后正常队列全通过。原版多线程 ABR 的主视频压缩包自身不是位级一致，不以此作为验收断言；封面/音频复制包仍逐哈希验证。最终生产候选 `d714bcc3b6d4ac774d6199877b217d4a7c8748af`、[CI 50000006194](https://github.com/rampageX/FilmGrain/actions/runs/50000006194) 双入口 28 个命名用例全部通过（每入口 10 素材 + 4 错误/队列用例；队列用例实际编码两项）；[完整原始证据](https://github.com/rampageX/FilmGrain/actions/runs/50000006194/artifacts/17090349337)。CFR 150 帧；VFR 无/有封面均 70 帧，输出间隔 512/1024/1536 ticks，初始音画偏移均 0.266667 秒（源偏移 0.25 秒；本候选不额外改变现有量化）；MKV 字幕包内容/时钟和代表性附件 SHA256、章节全部一致。异常时钟输出末三帧仍 4900/4900/4900，仅作基线证据，不计作时间轴修复通过。
- P04：异常时钟素材已确证，但无真实 NVIDIA GPU 证明其触发 NVENC DTS 失败或 NVDEC surfaces 耗尽；不改 PTS、时间基、NVDEC 参数，不动 B 帧/BRef/Lookahead/AQ、HDR 或独立插帧时钟。缺失 PTS、PQ/HLG、多路 GPU 处理和完整硬件 A/B 仍待。无法稳定复现 NVDEC 短样本前不发人工测试包。
- P05：仅完成上述 Windows 实际生产 CPU 入口及双 UI 编译/启动回归；不是全矩阵通过。没有真实 GPU 验收，不声称 NVENC/CUDA/独立插帧路线已验收。当前候选只留测试分支，待剩余证据满足后再集中交付。各项测试原始日志、素材指纹、媒体元数据及输出由 CI artifact 保留。
- 自包含短样本生成器和真实生产 adapter 在 `tests/media_compatibility/`，独立 Windows workflow 在 `.github/workflows/media-compatibility-windows.yml`。

## 2026-12-17 资源 A/B 与集中 GPU 诊断包

- 生产代码未再修改。测试源 `8c14ce10a86df99b4163bbf4ae54ade8f2fcafe3`、[Windows CI 50004750018](https://github.com/rampageX/FilmGrain/actions/runs/50004750018) 全绿，Classic/Compact 双入口复跑既有 28 个命名用例，另各执行 master/候选四个资源样本（共 16 次真实 X264 生产编码），以及集中包 CPU 舒适路径自检。固定 FFmpeg 9.1。
- 长章节：150 帧稀疏时间轴，两个章节 0–1 秒、1–10800 秒，master/候选均保留名称及精确时间与章节数据轨，暂无依据调整生产 movie_timescale 或 FastStart。早期无效样本（真实媒体仅 5 秒）被 FFmpeg 9.1 裁短，已改为真实稀疏时间轴，不计入验收。
- MKV 真实 TTF 字体、字幕、章节、音频和帧数双入口均一致；字体 SHA256 `ba12fb68955a4697d9d5ff61c881376f00e754394c23d6959f7f7c46adb0b092` 原样保留。
- RTP Hint（两个 data + `rtp `）和合成未知数据轨（两个 data + `zzzz`）：master 与候选均未保留。是既有普通 X264 MP4 路线的资源缺口，不算修复通过；候选未扩大丢弃范围。未知数据轨不可静默白名单放行，保留专项待办，待证实可安全保留后再改。
- [完整 CPU 原始证据](https://github.com/rampageX/FilmGrain/actions/runs/50004750018/artifacts/17092882480)；[GPU 诊断包 R8K4](https://github.com/rampageX/FilmGrain/actions/runs/50004750018/artifacts/17092333493) 使用相同短样本、固定 FFmpeg、master/候选实际 Classic 入口与真实硬件能力探测；支持情况、实际 CUDA 解码、编码器输入时基、帧/包时间戳、音频、封面、NAL 诊断与 surfaces 日志自动收集，唯一 START.cmd，生成一个 Report ZIP。不要求主观画质或长片测试。包内增加 5 秒 1080p60 HEVC 压力素材，但尚未复现 NVDEC surfaces 耗尽。
- GPU 包是 A/B 诊断，不是 P04 或 P05 GPU 验收；普通 NVENC PTS、NVDEC 缓冲、GPU 封面均未修改。实际 NVIDIA 结果未返回前，不将缺陷未复现、未支持或未运行标作通过。缺失 PTS、HDR 等完整受影响生产矩阵尚不具备验收证据。只对已证明安全的路线继续实施，禁止改变独立插帧时钟。

## 2026-12-17 RTX 4080 实机 A/B 结果（N9K2）

- R8K4 的 .NET 下载区标记与 PowerShell 多用例 JSON 数组读取问题已在测试工具修复，不涉及生产。N9K2 对两份已校验 SHA256 的隔离 EXE 单独去下载标记、重验哈希；Windows CI 主动模拟该标记，使用含中文和特殊字符的路径、三例 CPU 实际编码及真实硬件能力检测自检。[Windows CI 50008512963](https://github.com/rampageX/FilmGrain/actions/runs/50008512963) 全绿。
- 实机报告 `Report_MediaCompatibility_20261217-162143-e48a6f2b.zip` SHA256 `733380307a925e27b67f45fb3e5b465db75b14c130dc2289e2e2882619849b76`（用户报告留原处，不公开机器路径和原始日志）。RTX 4080 / 617.14，基线 `a5751a0a3dc5f0b47f951ba4b1d818fd48f9cfcc`，候选 `e677440ecf35b0105cdb8209416f920a28c8bc45`。各 28 个实际 Classic 生产用例（25 个确认 CUDA 解码；3 个 CPU 解码），共 56 次 NVENC 编码 exit=0，无 runner error，源 SHA256 一致且不变；A/B 每项测得的帧数、PTS/DTS 序列、视频/音频元数据、封面/章节一致。此为受测普通 SDR 路线证据，不代表全部生产矩阵。
- P03：两种损坏源在 H264/HEVC/AV1 NVENC 输出各出现真实 NAL 诊断并成功退出，六个候选均产生警告且保留成品；其余 22 个候选无误告警。H.264 损坏源可解码 149 帧、HEVC 121 帧；原版和候选输出相同，不能称为码流修复。结合之前 CPU 错误处理用例，指定诊断候选有实机回归证据。
- P04 H264/HEVC 普通图：真实编码输入时基 1/30，`-fps_mode:v passthrough`，正常 VFR 70/70 帧、输出初始偏移 0.266667 秒，后续间隔与源一致。异常时钟源末三帧 4.900/4.900/4.892 秒，输出末三帧均 4.900 秒，150/150 帧，复现重复 PTS；未复现 DTS 封装退出失败。实际命令仍含 bf=3、BRef Middle、lookahead=16、SAQ/TAQ；下一阶段只在普通图真实编码时基上研究单调保护，保持现有 offset 和正常时钟，不直接覆盖共享 setpts，不动质量参数。
- P04 AV1 原有独立 IVF 中间封装：正常 VFR 实际命令为 CFR、时基 37/525，70→71 帧（dup=1），输出偏移 0.281905 秒，间隔被量化成 CFR；异常时钟 150→149 帧（编码日志 drop=2，最终 ffprobe 149 帧）。原版与候选完全一致。原比较器仅对 A/B 差异及输出单调性检查，故误列 MATCH / TIMELINE_DEFECT_NOT_REPRODUCED；人工核验源/成品帧计数确认既有缺口，不算通过。后续测试须显式比较源/输出帧计数、正常 VFR 间隔及同步；AV1 IVF 图不能套用 H264/HEVC 末端保护，独立设计并验证后才可改。
- P02：三个 NVENC 编码器各测试一个 PNG、一个 MJPEG attached_pic；六个均丢封面（原版及候选一致）。该缺口尚未修复；普通 H264/HEVC 直接封装及 AV1 多阶段封装需分别验证独立映射和复用附件，不盲目改变主视频选择。既有 X264 封面候选不受影响。
- NVDEC：1080p60 HEVC 5 秒压力源 300/300 帧，实际 CUDA，原版/候选无 surfaces 耗尽诊断；未复现，不增加 threads/extra_hw_frames。P03 remux 未出现仅封装失败的可验证成品；仍延期。
- 下一阶段优先研究普通 H264/HEVC PTS 与三个 NVENC 单封面图的最小改动，先以开发者自动化证明 CPU/命令/真实封装安全性，再决定是否集中实机验证。AV1 时钟独立专项、RTP/未知轨、缺失 PTS、HDR/其他受影响组合、remux、NVDEC 等不足证据项暂不修改。此次只更新文档，不新增生产改动、不合并不发布；实机未验收路径不得标成通过。

## 2026-12-17 第二阶段：直接 NVENC 封面候选、时间轴研究（未合并）

- 封面候选 `f7818efe8debf452f45bcfe226131441b7b8f3eb` / [Windows CI 50012565083](https://github.com/rampageX/FilmGrain/actions/runs/50012565083) 全绿。延用既有单封面 MP4 探测和普通时间轴绑定，H264/HEVC 只识别明确的单输入、一次编码、普通 SDR 滤镜图，AV1 只在原有直接封装分支（不扩大 SimpleSource）按已知图使用同一封面复制器。所有已识别 NVENC 视频选项仅改流限定符及添加独立封面 map/copy/attached_pic，原参数值不变，未知图/未知选项保留原路线。X264 原行为仍通过，HDR/IVF/插帧/专用图不改。
- CI 重新编译 Classic/Compact，既有 CPU 28 命名用例、16 次资源 A/B 和包入口自检通过；额外两版各 9 个真实生产命令规划（模拟正向硬件能力，仅构造命令、不实际编码，不是 GPU 证据）：原版六封面无复制，候选六封面有独立映射，三正常无封面不增加映射；主视频 B 帧、BRef、lookahead、AQ、VBV、tag、编码时基等实际可用选项值一致。第一轮 CI 捕获漏列的 stream-specific VBV 选项，修正后通过。独立本地 FFmpeg 7.1 参考流 remux 验证 H264/HEVC/AV1 与 PNG/JPEG 六组合封面 packet SHA256 原样可保留（非 NVENC 编码验收）。
- [K4M7 定向实机包](https://github.com/rampageX/FilmGrain/actions/runs/50012565083/artifacts/17095479589)：每版 22 项（H264/HEVC 各 8、AV1 6），正常对照、单 PNG/MJPEG 封面，H264/HEVC VFR PNG，CPU/CUDA decode + NVENC encode。新增独立源/输出帧计数和正常 VFR 间隔观测、封面 packet SHA256 / disposition 判定，原报告的 AV1 计数漏判已修正。复用 N9K2 NAL、时钟和 NVDEC 证据，不重跑无关项目。尚未获得本候选真实 GPU 证据，不得合并/发布。未覆盖的隔行 OFF 等可能命中同图的输入须在交付前明确限缩作用域或补足自动证据。
- 时间轴研究：`tests/media_compatibility/clock_guard_study.py` 为独立 CPU FFmpeg 命令对照，不改变生产参数。固定 Windows 9.1 的正常 CFR 150、VFR 70 帧，两种研究保护（显式 settb+编码时基、保留滤镜时基仅重复/倒退时递增）均保留原输出 PTS，坏钟 150 帧末三帧由 4.900/4.900/4.900 改为 4.900/4.933/4.967 秒。相同研究在本地 FFmpeg 7.1 旧夹具上，显式 rescale 造成正常 VFR 初始 PTS 0.25→约 0.266 秒；不能笼统声称跨版本无影响。不重设滤镜时基的备选保留正常 PTS，但不能处理不同源 PTS 在真实编码时基上合并的全部情况，且编码时基推断未证实普适。都不进生产；后续补真实编码时基、非整数帧率、临界舍入和高精度 VFR 等证明。
- [CPU/时钟研究原始证据](https://github.com/rampageX/FilmGrain/actions/runs/50012565083/artifacts/17096432129)。AV1 IVF 时间轴、未知轨、NVDEC 和 remux 仍按上一记录延期；不将本次封面候选误标为 P01–P05 全部完成。

## 2026-12-17 K4M7 实机回归及候选收口

- 实机报告 `Report_MediaCompatibility_20261217-164845-717465a2.zip` SHA256 `bd281139688b9880688f3172fea5d30307ffeb2c9b22410331fe3505655993b5`，RTX 4080 / 617.14，master `a5751a0a3dc5f0b47f951ba4b1d818fd48f9cfcc`，实际受测候选 `f7818efe8debf452f45bcfe226131441b7b8f3eb`。每版 22 例（11 CPU 解码、11 实际 CUDA 解码、全部 NVENC 编码），44 次均 exit=0，无 runner error。16 个封面候选（H264 6、HEVC 6、AV1 4）均原样保留 PNG/MJPEG 压缩包 SHA256 和 attached_pic disposition，master 均丢失；六组无封面对照无额外封面。
- 独立比较 22 组实际主视频压缩包 SHA256 序列、帧计数、PTS/DTS、视频/音频元数据、章节、源文件哈希，全部 A/B 一致；四组 H264/HEVC VFR 70/70 帧、普通素材 150/150 帧。实际命令仅去除新增的封面 map/copy/disposition，并将主视频 stream specifier 还原、路径归一化后逐项一致，未改变 B 帧/BRef/lookahead/AQ 等值。此次 GPU 包未逐包比较音频 SHA256，不能声称 GPU 音频位级验证；已有 CPU 音频包验证。NAL 采用 N9K2 真实诊断证据，未重复。
- 仅限缩 H264/HEVC NVENC 新封面复制到未检测为隔行的已支持图，原隔行 OFF 路线、X264 候选、AV1 SimpleSource 边界保持不变；加入真实隔行 PNG 短样本，Windows Classic 基线/候选实际生产命令规划负向回归，不把模拟硬件能力视为实际 GPU 编码证据。此次限缩只退出新增封面分支，不改变原时间轴或编码准入；不要求重复 GPU 验收。
- P01 基线、P02 受证普通图的单封面复制、P03 指定 NAL 诊断及受影响 P05 回归可按证据收口。P02 剩余特殊轨（RTP/未知数据、精确章节引用判别、其他封面图）、P03 无损 remux、P04 PTS/DTS 与 AV1 IVF 时钟、NVDEC 均继续 TODO；不修改这些生产路线，也不改变 HDR、独立插帧、FastStart 或编码质量。没有完整 P01–P05 全矩阵通过的结论。2026-12-17 用户授权收口及正式发布 v5.5.2；受验证修复纳入正式构建，剩余项目延期。

- 最终生产候选 `4940467989bf872c8d68980298e06b3df092e528`，[Windows CI 50035178331](https://github.com/rampageX/FilmGrain/actions/runs/50035178331) 全绿。Classic/Compact 均完成编译、UI 启动、28 个命名生产 CPU 用例及 16 次资源 A/B（合计）；Classic 基线/候选命令规划各 11 例，H264/HEVC 实际隔行 PNG 输入在两版均不启用新增封面映射，普通六封面候选仍保留独立映射，正常对照不增加映射。此次仅 Classic EXE 的命令规划和包启动自检使用模拟正向 NVENC 能力，Compact 共享编码核心通过 CPU 实际入口。详见 [原始 CI 证据](https://github.com/rampageX/FilmGrain/actions/runs/50035178331/artifacts/17107205617)。

## 基线与证据（历史）

- FGS v5.5.0，审查时 master `ffb2919a8f6f4d63a6cda4166d0896d5859a5736`。
- dotOrcA v1.6.0，main/release `5823bc9b34c193a13721555fe4747e269e1d2d81`，[CI 49539606634](https://github.com/rampageX/dotOrcA/actions/runs/49539606634)，8 个 job 全绿。
- 开工重核两个 HEAD、FGS AGENTS.md、tests/README.md、当前 TODO、源码连续性及相关旧验收，读取 dotOrcA 的 pipeline、timeline、media、archive、process 和回归测试。
- 只读初审已确认下述实现差异；尚未运行 FGS 专项故障复现或生产回归。当前 Windows CI 不具备已确认的 NVIDIA GPU 自动验收；没有相应硬件证据时仅保留 TODO。
- 建议测试分支 `test/media-compatibility`，必须先获用户明确授权；未经授权不建分支、PR、不合并、不发布。

## P01–P05（集中施工、一次交付）

| 阶段 | 范围与验收 |
|---|---|
| P01 基线回归 | 用固定 FFmpeg/ffprobe、现有真实生产 adapter 与合成素材先复现问题；分别记录现状、期望与实际证据，不重复研发已有功能。 |
| P02 媒体资源兼容 | 主视频/封面区分；MP4 PNG/MJPEG attached_pic、章节与长章节；MKV 字幕、字体附件及数据轨；RTP hint 和经验证的章节轨处理；保持现有资源映射及容器选择。 |
| P03 异常诊断与封装修复 | 可恢复 NAL 诊断、真正码流损坏、成功退出伴诊断、非零退出；复用日志、验证、失败文件策略与提交机制。只对已证明属于封装问题的成品研究一次无损 remux，并验明流、章节、色彩、同步与文件保护。 |
| P04 时间轴及 NVDEC | 仅实际受影响的普通编码路线；按编码器真实时基、保持正常 PTS/VFR、初始同步偏移、帧数、HDR 与 NVENC 全部质量参数。CUDA NVDEC 参数只在真实受影响输入验证后添加。无真实 GPU 自动化验收则不修改相关生产代码。 |
| P05 集中回归 | 按实际影响覆盖 SDR/PQ/HLG、H.264/HEVC/AV1、CPU/CUDA 解码、反交错、VFR、LUT/颗粒/边框及独立插帧入口；复用未受影响的既往证据。Classic/Compact Windows CI、实际生产入口、完整报告、源码 commit、CI 链接。开发者自行运行和修复；仅缺少 NVIDIA 设备的必要实机项目允许用户运行一次短样本自动验收包。 |

## 设计边界与具体发现

### 时间轴
- `FilmGrain_SharedPipeTimelineCore.cs` 中 SharedOrdinaryTimelineCore 的 `setpts=PTS-STARTPTS+delay/TB` 恢复视频相对音频偏移；不可覆盖。FGS 有 CFR、demux、filter、独立插帧时钟等多路线。
- dotOrcA 的末端 `settb` + `setpts` 单调保护仅将重复/倒退 PTS 修为 previous+1 tick，缺失 PTS 原样传递，并非缺失时间戳修复器。复用原真实 FFmpeg 滤镜测试并补 CFR/VFR、重复/倒退/缺失 PTS、初始音视频偏移、帧计数/间隔/时长/同步、真实 B 帧、BRef、Lookahead、AQ 输出证据。
- RIFE、EchoFG、SVP、FRUC 等独立时间轴不能套用普通 NVENC 方案，保持已验收行为。
- 重点：SharedPipeTimelineCore、BridgeRequestPreparationCore、BridgeExecutionCore、NativeHevcCore、NativeAv1Core、NativeX264DigitalGrainCore。

### NVIDIA 解码
- HardwareDecodeCore.ApplyArguments 已按真实源输入插入 CUDA/D3D11VA；不能全局加参数，也不能影响 stream-copy、辅助输入、CPU/Vulkan/独立引擎。
- dotOrcA 候选 `-threads:v 1 -extra_hw_frames 8` 仅用于实际 NVDEC CUDA。必须复现 No decoder surfaces left 并自动验证真实 GPU 行为；无环境则延期。

### 资源保留
- MediaProbeCore.ProbeEntries 目前缺 disposition、codec_tag_string、章节详情；Parse 计所有 video 并取首个 video。NativeHevc/Av1/X264 等生产图多处使用 0:v:0；只改探测会导致索引不一致，须核对预览/生产/封装、辅助阶段及真实输入索引后方可改。
- 借鉴 dotOrcA 0:V:0 及独立封面映射；不要全局替换、全局 map 0 或让封面走 NVENC。验证 PNG/JPEG 两种封面实际 disposition 与内容、流数。
- 已有 HEVC/H264 MKV 音频、字幕、附件映射，AV1 MKV 另有数据轨，HDR retainStreams 也有保留逻辑；不能重复、覆盖或扩大现有容器限制。真实 MP4 moov/trak/tref/chap、Track ID、章节数共同验证后才识别 bin_data/text 章节轨；RTP hint 只精确识别 data + rtp 空格。未知数据轨不得被新白名单静默吞掉，也不引入新生产准入限制。
- 复用 tests/route_liberation/r22c_mkv_production.py、r22d_mkv_hdr.py、r22e_mkv_mp4.py 等，补封面、字体附件 SHA256、字幕内容、章节标题/精确时间、长章节与 RTP/未知数据轨。先证实长章节问题再考虑 movie_timescale；保持现有 FastStart。

### NAL 与封装诊断
- dotOrcA 无 NAL 码流修复，JUL-424 已确认为源文件损坏。FGS 已有 stderr 实时收集、FullLogFileCore、PostRunValidation、特定时间戳拒绝逻辑，以及 FGS_KEEP_FAILED_OUTPUTS=1。不能全局增 discardcorrupt/ignore_err，不能取消 xerror 或将损坏输出静默成功。
- 不直接复制 dotOrcA 任意 stderr 即警告的策略；准确区分正常进度、可恢复诊断和失效，只有自动测试能可靠判别才改变任务状态。验证正常 H.264/HEVC、可恢复 NAL、真实损坏、exit=0 带诊断、非零退出、取消、失败输出原有保留/清理；不引入新全量预扫描。
- BridgeExecutionCore 已有 ValidateOutputFiles、PostRunValidation、PostRunClockValidation、PostRunCommit 与失败清理。dotOrcA remux 映射 v/a/s，不能照搬至有附件/数据轨的 FGS。候选修复须保留完整资源、章节、时间轴、HDR、源及已提交成品，失败遵循既有策略；不重编码，不扩大清理范围。
- 不移植 hybrid_fragmented、存档 _WARN/人工替换/失败队列持久化/容器跟源等专属行为，不替换日志系统，不改变 GUI 或编码参数界面。

## 短缺陷素材与实机验收（用户补充授权，2026-12-15）

- 优先自行合成 5–30 秒缺陷视频，目标每个样本不超过一分钟；必要时才考虑略长短片。禁止要求用户压制原来 2–3 小时的故障影片。
- PTS 重复/倒退/缺失、初始音视频偏移、H.264/HEVC NAL 损坏、MP4 封面、MKV 字幕/附件及特殊数据轨均优先建立可分发的短样本。长章节采用稀疏时间轴构造，避免大量实际编码帧。
- 生成后用 ffprobe 帧/包时间戳、元数据、解码日志等独立证据核实异常确实保留（封装器可能重写异常时间戳）。不能仅证明测试器或人工构造滤镜有问题。必要时研究无损裁切原故障片并确认仍能触发同一故障，不让用户自行裁片。
- NVDEC 缓冲耗尽需维持真实解码及滤镜/编码资源压力；短样本能否复现尚未知。如不能在短样本上稳定触发原故障，则保留 TODO，不以长视频实测或假设替代证据。
- 开发者在 CI 完成所有可自动验证的工作后，将确需真实 NVIDIA GPU 的项目集中为一个自包含短样本 A/B 验收包（基线/候选相同素材与配置、真实生产入口、自动断言帧数/时间戳/同步/资源/参数与日志、唯一 START.cmd、自动收集完整报告）。用户只运行一键测试，无需主观播放检查、挑选素材或手工排查；若不能自动判定则不交付该修改。
- 此补充只放宽实机执行地点和短样本运行限制，不放宽自动通过门槛、不意味着立即启动专项。

## 强制安全门槛

最小改动、Classic/Compact GUI/CLI 共用核心；不关闭 B 帧/BRef/Lookahead/AQ、不强制 CFR、不自动软编、不增加生产预扫描/准入限制、不全局注入 FFmpeg 参数、不修改既有 HDR 与音画同步策略。测试器自检或 Windows CI 绿灯不能代替真实生产 GPU 执行。无自动证据证明修改安全，保留现状及待办并记录缺失证据；用户仅运行开发者准备的一键短样本 GPU 自动验收；不要求人工辨别画质、手动分析日志或长片复压。正式版只能在用户另行明确授权且验收完成后进入发布流程。

## 原 P1 登记（历史证据）

**NVDEC 缓冲池与异常 PTS/DTS 兼容（P1，待虎鲸验收后启动）**：dotOrcA 存档长跑发现 `No decoder surfaces left` 与 `Non-monotonic DTS` 两类独立问题。专项 A/B 实测证实一份源素材片尾 PTS 倒退，按编码时基仅将重复/倒退 PTS 修正为前一输出 PTS+1 tick 后，3574/3574 帧成功封装，B 帧 3、BRef Middle、Lookahead 16、AQ 保留；NVDEC 候选采用 `-threads:v 1 -extra_hw_frames 8`，原缓冲耗尽素材仍待复测。虎鲸候选 commit `f25eb3f147ed58958cb1bb00cfc1a315c55d75d1`（完整应用验收待完成）。FGS 初查 AV1/HEVC 和共享时间轴代码：CUDA 解码未见专项缓冲设置，部分 HDR/VFR 路线使用 passthrough，普通 CFR 可能已规避异常；实际 FGS 故障尚未复现。启动时核对最新基线及虎鲸最终验收证据，复用失败素材和同一 FFmpeg 对照，按真实 NVDEC 输入与保留 PTS 的生产路线集中定位；必要时应用最小时间戳修复和解码缓冲策略，保留正常 VFR、音画同步、HDR、原 B 帧策略及 GPU 驻留，不强制 CFR、不关闭 B 帧、不全局盲加参数、不增加预扫描或自动软编。仅对受影响路线修改，集中回归 Classic/Compact 共用核心，代表性 SDR/HDR、隔行及 VFR 组合；实际 RIFE/其他独立引擎按不同时间轴实现另行判断。不在本次待办登记时修改生产代码。
