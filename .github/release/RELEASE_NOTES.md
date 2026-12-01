# Film Grain Studio v5.1.12

- GPU 路线解限：以真实 Vulkan/P010→CUDA/HEVC 能力探测替代固定显卡型号门槛；拆分 Grain Plate 与 GPU Normalized LUT 准入，扩展 PC/TV BT.709、非 1:1 SAR、缺失 SDR 标签及兼容像素格式；独立 LUT 及已验收的 Resize/Crop、调色、FRUC、Plate 组合保留实际 GPU 直通路径。
- 色彩与输出策略：SDR 缺失矩阵/原色/传输按 BT.709 解释，范围未知默认 TV，明确 PC/yuvj 保留 Full Range 语义，日志记录缺失项；显式保持 HDR 不再悄悄改为 SDR。扩展已验收的 PC HDR NVEncC AI、12-bit HDR OpenSVPFlow GPU16 及 PC/BT.601/未标注 SDR 预览路线。
- Digital Grain：扩展已验收的 SDR、HDR→SDR HEVC/H.264/AV1 及选定 LUT、调色、FRUC、字幕、CUDA/D3D11VA 解码组合；HDR Preserve 保持 10-bit luma-only 颗粒与原 chroma，采用验证过的等价 seed 优化，不使用 SDR 8-bit 颗粒链。
- 胶片边框：扩展已验收的 HEVC NVENC PC/TV、BT.601、HDR Preserve、HDR→SDR、自动 Bob、SVP/NVEncC AI、Resize/Crop、CPU/GPU LUT、Color Grade、Grain Plate、Digital Grain 与 CPU LUT 烧录字幕等代表性组合。动态外扩使用独立画面/纹理时钟及原画精确区域复制；修复 Plate EOF 重复尾帧和边框时钟问题，保留实际音视频 PTS、音频 payload、位深与色彩信令。不是所有参数的任意组合均已开放。
- UI 与稳定性：同步 GUI/CLI 核心、直通预判、原帧率选择、PC/BT.601 高级预览首帧与 seek；支持 VFR、合法特殊字符路径，保持真实能力、格式与处理顺序约束。未完成的 HDR→SDR GPU LUT 后烧录字幕（R15m）、混合高级预览 UI 验收、AV1 胶片边框及其它残余组合不计为已验收。
- 阶段验收：Route Liberation R01–R15l 的详细 L0–L3 证据保留在 [历史任务卡](https://github.com/rampageX/FilmGrain/blob/317e7c1de1696ed710e88a76fa3a69efb2652566/docs/todo/FGS_Route_Liberation_TODO.md)；R15a–l 36 条新增路线实机验收通过。正式生产基线为 R15l `7244cdb5f97a1cee2246fcf671a4a5452bfc150e`，对应 Windows CI [46663233832](https://github.com/rampageX/FilmGrain/actions/runs/46663233832)。
