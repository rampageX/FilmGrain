# Film Grain Studio v5.1.25

- AV1 NVENC 的 SDR Digital Grain 支持 GPU Classic Overlay，颗粒与边框在 Vulkan 内完成后直通 CUDA/NVENC；复用源画面 PTS 驱动边框纹理。
- HDR Preserve GPU Normalized LUT 扩展至 TV PQ/HLG 的 Resize/Crop、Classic Overlay、Expand Canvas 已验收组合，以及 PC PQ/HLG 独立 LUT。保留 BT.2020、原 HDR 传输特性及范围，PQ 源 MDCV/CLLI 继续写入并验证。LUT 后不回读整帧。
- SDR BT.709 TV 的 GPU LUT + Digital Grain 优化：Vulkan P010 → Nearest NV12 量化 → 颗粒 Shader → CUDA → AV1 Main10，消除 LUT 与颗粒之间的整帧 CPU 回读，保持既有 8-bit 颗粒输入语义。
- HDR Preserve LUT 四档对照使用正式 Normalized LUT 后转 SDR 显示；独立 HDR LUT 高级 GPU 单帧交互预览将 canonical CUBE 绑定至源帧 Normalized LUT，保留 D3D11 显示、强度调整与 Seek。
- Q7M4、K8V3、P4N8 编码及 V5N8 四档对照实机通过；T9H4 高级预览由用户确认主体功能通过，测试器判定异常单独记录。AV1 NVENC Grain Plate 仍为独立待开发功能。

详细证据见 [Route Liberation TODO](https://github.com/rampageX/FilmGrain/blob/v5.1.25/docs/todo/FGS_Route_Liberation_TODO.md)。
