# FGS 待办与兼容性追踪

## 当前工作
- [Route Liberation 后续任务](FGS_Route_Liberation_TODO.md)：v5.1.12 Stable 后续，R15m 与 R13c UI 优先；只读取相关历史证据。

## 独立待办（按实际收益重启）
- **高级功能离线帮助（待规划）**：将短提示难以讲清的功能整理为简明图文说明，优先覆盖各插帧引擎、高级选项及各工坊（如颗粒工坊的三种保存模式）。正式发行包统一附带 `doc/`，Classic / Compact 在对应功能附近提供快捷帮助入口，直接打开本地对应文档，无需联网。复用现有技术文档，面向实际使用说明用途、选项区别、适用场景及操作示例，必要时配示意图；随版本维护，不堆积到首页 README 或 Tooltip。待用户确认后实施。
- [EchoFG 重颗粒运动估计优化专项](FGS_EchoFG_GrainAware_Motion_Project.md)：独立实验 TODO，待启动；只研究抗颗粒运动估计和插帧质量，保留原默认，不引入 DLAA。
- [Grain Workshop · 颗粒工坊专项](FGS_Grain_Workshop_Project.md)：已立项，等待用户启动 GW01。自动原片颗粒提取、风格移植、独立核心及 UI 分阶段打磨；前期 T600，最终 RTX 4080 验收。
- OpenSVPFlow 运行环境便携化（待规划，暂不实施）：研究随 FGS 分发私有 Python、VapourSynth R82、BestSource 21.0 和 VSPipe，保留现有插件及脚本，不要求用户安装前置软件或联网执行 pip，不修改系统 PATH／注册表。优先验证可再分发许可、二进制依赖、目录迁移、中文及特殊字符路径、干净 Windows 环境和现有 SDR／PQ／HLG、CPU10／GPU16 路线的行为一致性；不重写插帧引擎，不扩大路线范围。实施方案、打包方式和优先级待用户确认。
- AV1 颗粒与胶片边框联合接入：见 Route Liberation B09 和 [FGB-04](../film-border/FILM_BORDER_INTEGRATION.md#fgb-04--av1-颗粒与胶片边框联合接入todo)。
- HDR→SDR 高级 GPU 预览的 HDR/SDR 显示对照、Windows HDR 白点研究仍为独立低优先级课题。先完成 R13c 实机 UI；不重复已经通过的首帧/seek。

## 历史记录（非当前全量待办）
- [Deep Dig 结项记录](FGS_4K_GPU_Deep_Dig_TODO.md)：已发布的优化保持，G03b/G07/G08/FGSIM 等按 Deferred 边界。
- [FFmpeg 9.1 HDR GPU 边框旧互操作调查](FGS_FFmpeg91_HDR_Border_GPU_Interop_TODO.md)：历史 P1 记录；现有 FGS 9.1 构建已有 PQ/HLG 实机证据，旧构建故障不作为当前生产阻断。仅真实新回归重启。
- [FGB-02 PC Full Range 旧限制](FGS_FGB02_Full_Range_TODO.md)：历史文档，后续已验证部分 PC/TV、AI 和边框组合见 Route Liberation，不能将旧全量限制当作现状。

旧任务卡和全部验收记录在固定 Git Commit 内保存，当前 TODO 只维护仍未完成的范围。
