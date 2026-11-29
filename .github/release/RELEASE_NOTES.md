# Film Grain Studio v5.1.10

- HEVC NVENC + FRUC Vulkan + 普通扫描 Grain Plate：HDR 保留（PQ/HLG）启用 FRUC → Plate → CUDA 双段 GPU 直通；SDR 与 HDR→SDR 启用 Plate → CUDA 尾段直通，保留原 NV12→P010 转换与 HDR 色调映射。
- 同尺寸 Plate 及双向 GPU bilinear 缩放均适用；保留原编码参数、色彩策略、帧率和音画时间轴。缺失色彩/场序标签、8bit/10bit、PC/TV、SAR、合法 FRUC 档位/grid/倍率不再是额外准入限制；日志记录源信息及实际传输路径。
- M6V3 Windows CI #46208931981 通过；用户确认 PQ/HLG、SDR 8/10bit、Untagged PC/TV、Fast/Medium、同尺寸/异尺寸 Plate 的画面与色彩正常；50 VFR→100 FPS MPEG-TS 音画同步实测通过。4K PQ 同参 8 秒预览耗时 11.546→7.228 秒。
- AGENTS.md 新增生产快速路径准入规范；G04/G06/S4 原有生产路线保留。
