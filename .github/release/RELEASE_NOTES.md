# Film Grain Studio v5.1.13

- BT.601（PAL/NTSC）源域 GPU Normalized LUT：HEVC NVENC 的独立 LUT、Grain Plate、Digital Grain、烧录字幕，以及对应 Resize/Crop＋动态 Expand Canvas 组合扩展；保留实际 matrix、primaries、transfer、PC/TV 范围与原始时间轴。字幕在已处理画面之后烧录，随后进行外扩；无需 CPU LUT 回退。Digital Grain 保持既有 8-bit 颗粒量化边界。
- 四档 LUT 强度预览与正式编码共用 BT.601 GPU Normalized LUT 核心，显示转换不改变正式输出的源域信号。真实 PAL PC 四档预览两次取帧与人工确认通过。
- HDR→SDR Hable＋Resize/Crop＋GPU Normalized LUT/Color Grade 后烧录字幕，再进入 Vulkan 动态外扩；SDR BT.709 TV 的 GPU LUT、Plate/Digital Grain 后烧录字幕并外扩。高级 GPU 预览 HDR→SDR Resize/Crop 与动态 Expand 实机 UI 验收通过。
- 验收：R15m/n 共 4 条新增生产路线、R16a/b/c 共 15 组编码验收；两项预览 UI 通过。NTSC TV/PAL PC 原始标签、音频 payload、PTS 与必要几何检查通过；独立 BT.601 CPU/GPU LUT 色块最大差 1 个 10-bit code。Windows 生产图、历史回归与 35 项单测通过，验收过程中的测试器修复不修改已通过生产核心。
- 保留真实硬件、色彩与格式限制。BT.601 Color Grade、BT.601 FRUC 混合 GPU LUT 的源域色彩和中间像素验证延后，AV1 胶片边框仍未开放；不将这些组合列为本次已验收。详细结项及测试证据见 [固定验收记录](https://github.com/rampageX/FilmGrain/blob/9cdc5ba9efcb31907bddfbe6ef3be1012b4ac606/docs/todo/FGS_Route_Liberation_TODO.md)。
