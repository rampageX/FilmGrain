# FGS Route Liberation · v5.1.14 后续任务

基线：v5.1.14 Stable 发布基线，已验收生产提交 `39c2c24849550a1c158e901b550cc20781e42226`，Windows CI [46835047687](https://github.com/rampageX/FilmGrain/actions/runs/46835047687)。[R17 固定验收记录](https://github.com/rampageX/FilmGrain/blob/86b8741a9e46f05a8ef11e00a393a65e3874f804/docs/todo/FGS_Route_Liberation_TODO.md)；[R15m–R16c 固定证据](https://github.com/rampageX/FilmGrain/blob/9cdc5ba9efcb31907bddfbe6ef3be1012b4ac606/docs/todo/FGS_Route_Liberation_TODO.md)。

## 1. 下一步（R18）

- [x] R17 集中代表性验收完成：Classic SDR CPU LUT/色彩、BT.709 TV Bob/SVP + Plate Expand、普通 SDR S4 源硬解。其余未验收组合仍保留约束。
- [x] R18 首轮 AV1 胶片边框集成与集中实机验收完成：RTX 4080 / Driver 617.14，13/13 生产路线及人工画面 PASS；覆盖 SDR/PQ/HLG、Overlay/Expand Canvas、metadata grain、Digital Grain、FGSIM、HDR Preserve/→SDR、MKV/MP4。结果 ZIP `Results_RL_R18_369e5fb3c74a.zip`，生产 Commit `9ef36bd63e35285cb7a131f6f058d8999214feb7`，EXE SHA256 `2EBEB917BB6B49C71A96204D1739C99BA6A8FF4087C6C161EBB892E676196641`。 AV1 metadata grain 对整个解码画面生效（含边框）；像素颗粒在边框前完成。首轮边框在 P010 路线 CPU 合成，日志明确标注 CPU readback/compositor 成本。PC HDR、BT.601、隔行/temporal、AV1 Copy/SVT 不在首轮解限范围。Windows CI：[L0–L2 #46844962067](https://github.com/rampageX/FilmGrain/actions/runs/46844962067)，启动器参数修复 CI：[ #46847399045](https://github.com/rampageX/FilmGrain/actions/runs/46847399045).
- [ ] 其他项目依第 2 节实际优先级，不重复已验收路线，不重启无收益的旧实验。

## 2. 剩余审查与延期

| 项目 | 当前边界 / 下一步 |
|---|---|
| A02/A03/A07/A09 | BT.601 独立 GPU LUT、Plate/DG、字幕、Expand 组合和四档预览已完成。BT.601 Color Grade 的源域 RGB/OKLab 模型与 FRUC 源域 GPU LUT 的 NV12 中间像素验证明确 Deferred；保留现有生产行为。其他 FRUC PC/未知标签按实际中间信号审查。 |
| A05/A08/A10/A11/E06 | 实际未实现的格式、混合效果、硬解与设备交接；保留已验收代表性路线。HDR Preserve 10-bit DG GPU R08 因像素/吞吐拒绝，保留 CPU luma 优化。 |
| B01/B02/C02/C03/E01/E02/E04/E05 | PC PQ 转 SDR Overlay/AI 有标签证据但旧独立电平视觉未确认；普通 PC HLG Overlay 等仅在必要新用例补证。已关闭的 PC/BT.601 预览及 UI 不重审。 |
| B04/B05/B06/B07/B08 | R17 已验收 Classic SDR CPU LUT/色彩、BT.709 TV Bob/SVP + Plate Expand；其他 Classic、HDR temporal、NVEncC AI + Plate 及其他未验收组合保留约束。已验收 R12–R17 不重测。 |
| B09 | AV1 NVENC 胶片边框 13/13 CPU 合成路线已实机/视觉验收；R18 S4 Vulkan→CUDA→AV1 GPU 路线开发已完成 L0–L2，首次 RTX 4080 测试被 adapter 错误要求独立 `p010le` argv 拦截，未进入 AV1 编码；adapter 已修正并 Windows CI PASS #46877268818，待 8 条 GPU 路线实机验收。 |
| B10 | 审查显式 S4 实验 FFmpeg override 的实际用途，不随意删除。 |
| C01/C08/C09 | NVEncC SDR 高位深、TrueHDR AI 8-bit 边界、NVDEC 与管道同步；无新能力证据前保持策略。 |
| C06/D01–D07/E03 | AV1 源颗粒替换＋插帧、非 MOV/MP4 容器直接封装/替换、未验收 HDR/颗粒/硬解组合、高级替换预览。 |
| C05/D08 | HDR AI＋FGSIM、SVT-AV1-HDR/FRUC 独立构建 Deferred；不增加默认软件路线。 |

## 3. 已关闭与历史证据

- R17 四条代表性生产路线实机/视觉 PASS；Classic 源时钟、Bob Plate 最终中心区域与 PTS 独立校验通过。详细证据固定在 [R17 历史记录](https://github.com/rampageX/FilmGrain/blob/86b8741a9e46f05a8ef11e00a393a65e3874f804/docs/todo/FGS_Route_Liberation_TODO.md)，不重复测试。
- R18 首轮 CPU 合成 13/13 实机/视觉 PASS；R18 S4 GPU 首轮结果 `Results_RL_R18_322620715984(1).zip`，RTX 4080/617.14 能力探测通过，但 6 条实际组在 adapter 的旧断言 `command.Contains("p010le")` 失败、2 条依赖组 NOT_RUN，未进入 AV1 编码。修复为在 `-filter_complex` 图中检查 P010；Windows CI #46877268818 PASS，adapter patch `FGS_RL_R18_S4_AdapterFix_R7M3.zip`，待 L3 实机重测。

- R15a–n 共 40 条生产路线；R13c 高级预览混合 UI PASS。
- R16a/b/c 共 15 组 GPU 编码（2+4+9），BT.601 四档预览两次取帧及画质 PASS。
- 已关闭 A01、A03 SDR 默认解释（未证明 FRUC 中间信号除外）、A06、A12、A13、A14、B03 已验收 PC SDR AI Overlay、C04、C07。
- [R00–R15l 历史证据](https://github.com/rampageX/FilmGrain/blob/317e7c1de1696ed710e88a76fa3a69efb2652566/docs/todo/FGS_Route_Liberation_TODO.md)
- [R15m–R16c 完整验收记录](https://github.com/rampageX/FilmGrain/blob/9cdc5ba9efcb31907bddfbe6ef3be1012b4ac606/docs/todo/FGS_Route_Liberation_TODO.md)
- Deep Dig 已结项和延期边界沿用，不重开 G03b/G07/G08/FGSIM。

## 4. 开工与交付

开工先读 master 的 AGENTS.md、本 TODO 和当前相关源码，核对 HEAD 与正式 Release/CI 产物。统一按 L0–L3 风险分组，集中开发、集中实机；只在首次同窗交付完整源码，其余仅变更 EXE 和脚本，测试器问题仅补丁或离线复验。禁止自动创建分支、PR、Release，需用户明确授权；Windows CI 主动验证。不重复已接受的编码/UI。使用实际生产命名及外层时间轴绑定正反例，不能以编译或模拟替代实机。证据保留固定 Git 历史；活跃卡只维护剩余工作。
