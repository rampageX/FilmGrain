# FGS 待办与兼容性追踪

## 当前工作
- [Route Liberation 后续任务](FGS_Route_Liberation_TODO.md)：v5.1.12 Stable 后续，R15m 与 R13c UI 优先；只读取相关历史证据。

## 独立待办（按实际收益重启）
- SvtFgEssential 自动原片颗粒提取（研究待办，优先于 VSR，暂不实施）：基线 [SVT-AV1-Essential v4.3.1-fgs_hotfix / SvtFgEssential 1.1.0](https://github.com/nekotrix/SVT-AV1-Essential/releases/tag/v4.3.1-fgs_hotfix-Essential)。首先独立验证 `--strength -1 --table` 输出的动态 AV1 颗粒表能否直接导入现有 Grain Table、grav1synth 应用及预览路线；检查表格式、逐帧事件、时间单位、裁剪/预览起点、VFR、插帧与缩放后时间轴及目标分辨率匹配。测试 1080p/2160p SDR、PQ、HLG，比较分析耗时、颗粒重现、降噪前后码率与重复叠加风险；可选 SvtScdEssential 场景检测，验证独立工具许可及便携分发。优先复用 RTX 4080 AV1 NVENC 和现有元数据写入，不更换 SVT/FFmpeg 基线，不引入大型中间颗粒视频；验证通过后再决定是否增加 Auto · Source Grain 入口。
- OpenSVPFlow 运行环境便携化（待规划，暂不实施）：研究随 FGS 分发私有 Python、VapourSynth R82、BestSource 21.0 和 VSPipe，保留现有插件及脚本，不要求用户安装前置软件或联网执行 pip，不修改系统 PATH／注册表。优先验证可再分发许可、二进制依赖、目录迁移、中文及特殊字符路径、干净 Windows 环境和现有 SDR／PQ／HLG、CPU10／GPU16 路线的行为一致性；不重写插帧引擎，不扩大路线范围。实施方案、打包方式和优先级待用户确认。
- AV1 颗粒与胶片边框联合接入：见 Route Liberation B09 和 [FGB-04](../film-border/FILM_BORDER_INTEGRATION.md#fgb-04--av1-颗粒与胶片边框联合接入todo)。
- HDR→SDR 高级 GPU 预览的 HDR/SDR 显示对照、Windows HDR 白点研究仍为独立低优先级课题。先完成 R13c 实机 UI；不重复已经通过的首帧/seek。

## 历史记录（非当前全量待办）
- [Deep Dig 结项记录](FGS_4K_GPU_Deep_Dig_TODO.md)：已发布的优化保持，G03b/G07/G08/FGSIM 等按 Deferred 边界。
- [FFmpeg 9.1 HDR GPU 边框旧互操作调查](FGS_FFmpeg91_HDR_Border_GPU_Interop_TODO.md)：历史 P1 记录；现有 FGS 9.1 构建已有 PQ/HLG 实机证据，旧构建故障不作为当前生产阻断。仅真实新回归重启。
- [FGB-02 PC Full Range 旧限制](FGS_FGB02_Full_Range_TODO.md)：历史文档，后续已验证部分 PC/TV、AI 和边框组合见 Route Liberation，不能将旧全量限制当作现状。

旧任务卡和全部验收记录在固定 Git Commit 内保存，当前 TODO 只维护仍未完成的范围。
