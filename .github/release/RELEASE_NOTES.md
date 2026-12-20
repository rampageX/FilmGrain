# Film Grain Studio v5.5.7

- CPU AV1 迁移至 SVT-AV1-Tritium（特殊版 FFmpeg Master，Tritium df7cd89）；兼容旧 SVT-AV1-HDR 的受支持参数，保留原有 HDR 与 Film Grain 工作流、FGS 默认值，Stable FFmpeg 仍为官方构建。
- 新增 FGS Grain Hunter 调校方案、编码器微调以及 Daala、自动 Film Grain 分析、FGS Seed/Multiplier、场景检测、Min Keyint、Auto Tiling、Low Memory 等高级选项；HandBrake 调校联动 VQ，修正参数预览暗色边框及布局。不开放未编入的 GPL mc-denoise。
- 修复 SVT CRF 小数被 FFmpeg 整数选项截断的问题，支持 0.25 步进并核验实际生效值；SVT 实时码率以纯视频包计量。
- RIFE 独立显示预热与实际视频处理耗时；Direct 实时码率读取视频专用 TS/IVF 临时流的已完成编码时钟及字节数（含视频流轻量封装开销、不含音轨），最终音频封装不覆盖统计；Filtered 保留原统计路径。RIFE Worker、EchoFG 及其他已验收 GPU 路线不变。
- 用户确认 0BAAEBD0 验收版本并授权正式发布；Windows CI 50590839365 双入口编译、SVT 参数、CRF、监控计时与码率、UI 启动回归全部通过。
