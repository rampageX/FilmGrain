# FGS 待办与兼容性追踪

## 当前工作
- [Route Liberation 后续任务](FGS_Route_Liberation_TODO.md)：v5.1.12 Stable 后续，R15m 与 R13c UI 优先；只读取相关历史证据。

## 独立待办（按实际收益重启）
- AV1 颗粒与胶片边框联合接入：见 Route Liberation B09 和 [FGB-04](../film-border/FILM_BORDER_INTEGRATION.md#fgb-04--av1-颗粒与胶片边框联合接入todo)。
- HDR→SDR 高级 GPU 预览的 HDR/SDR 显示对照、Windows HDR 白点研究仍为独立低优先级课题。先完成 R13c 实机 UI；不重复已经通过的首帧/seek。

## 历史记录（非当前全量待办）
- [Deep Dig 结项记录](FGS_4K_GPU_Deep_Dig_TODO.md)：已发布的优化保持，G03b/G07/G08/FGSIM 等按 Deferred 边界。
- [FFmpeg 9.1 HDR GPU 边框旧互操作调查](FGS_FFmpeg91_HDR_Border_GPU_Interop_TODO.md)：历史 P1 记录；现有 FGS 9.1 构建已有 PQ/HLG 实机证据，旧构建故障不作为当前生产阻断。仅真实新回归重启。
- [FGB-02 PC Full Range 旧限制](FGS_FGB02_Full_Range_TODO.md)：历史文档，后续已验证部分 PC/TV、AI 和边框组合见 Route Liberation，不能将旧全量限制当作现状。

旧任务卡和全部验收记录在固定 Git Commit 内保存，当前 TODO 只维护仍未完成的范围。
