# Film Grain Studio v5.2.04

- 解除 AV1 NVENC Grain Plate 正式编码与预览编码的历史混合功能限制：Cinematic Frame、Resize/Crop、CPU/GPU LUT、Bilateral、色彩纠正、Grade、字幕、Classic Overlay、Expand Canvas，以及符合各自真实能力的 OpenSVPFlow HDR、EchoFG HDR、FRUC Vulkan、NVEncC AI / FRUC 和三种反交错。
- 扩展 PQ/HLG Preserve、PC Range Plate 边框、HDR→SDR Plate；保持有效色彩域、处理后的 Plate 几何、画面与纹理独立时钟、P010 Vulkan→CUDA/AV1 Main10、IVF/remux 和音轨策略。实际硬件、纹理、格式、尺寸和 EOF 安全限制保留，不静默转软编。
- GUI 提示及正式准备共享准入检查；修复预览编码先裁剪后被笼统组合 gate 拒绝的问题，以及相对路径 LUT 的颗粒强度预览工作目录。
- RTX 4080 集中验收 25/25 PASS（含两例真实预览编码及配对像素验证）。Q4M8/M7K2/N4T7 保留有效成品、按实际 PTS/音频及有限 EOF 复核；最后 PQ Crop + GPU LUT 在三个同 PTS 帧上通过像素 A/B、AV1 无 metadata grain 和人工画质验收。Windows 候选 CI 47396517609、47400701131 PASS。
- 本轮未结项：新增混合路线的高级 GPU 单帧预览兼容性及未知时长素材的 EOF 安全准入，保留 TODO。
- AGENTS.md 强制所有 Git 文本（含直接 GitHub API 写入）使用 LF，Windows 工作区 CRLF 由 .gitattributes 转换；保留脚本 BOM 规范。正式合并规范化本轮提交的文本并清理临时测试启动器与专用 CI。
