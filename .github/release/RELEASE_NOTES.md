# Film Grain Studio v5.1.24

- LUT 图库及预览重建共用 GPU Normalized CUBE 校验。不兼容项在重建日志中计为不支持，旧索引和缩略图无法将其带回图库。原始 CUBE 可继续手工选择。
- AV1 NVENC 的 SDR Digital Grain 可与 GPU Expand Canvas 合用。颗粒处理和外扩合成在 Vulkan 内完成，再经 CUDA 交给 AV1 Main10。
- AV1 NVENC 新增单独的 PQ HDR10／HLG Preserve GPU Normalized LUT 路线，适用于已准入的 TV 范围 HEVC Main10 片源。保留 BT.2020 与原 HDR 传输标签，PQ 输出继续写入并验证源片已有的 MDCV 和 CLLI。
- 四档 GPU Normalized LUT 对照、75% 回填、SDR Color Grade 与 75% 基础 LUT 合成均完成实机验收。PQ／HLG 与 CPU LUT 对照时，95% 采样点偏差不超过 1 个 10-bit 码值，最大 3 码。

详细证据见 [Route Liberation TODO](https://github.com/rampageX/FilmGrain/blob/v5.1.24/docs/todo/FGS_Route_Liberation_TODO.md)。
