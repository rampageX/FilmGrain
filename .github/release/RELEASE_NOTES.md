# Film Grain Studio v5.1.21

- PQ 转 SDR 后使用 NVEncC AI 插帧再应用 CPU LUT 时，显式按 BT.709 limited 做 LUT 前后的 YUV/RGB 转换。RTX 4080 实机确认 75% LUT、10-bit SDR 输出、帧时间戳和原音轨通过。
- HLG 保留 HDR＋NVEncC AI＋Grain Plate＋Expand Canvas 完成 RTX 4080 实机验收。50 fps 片源输出 100 fps，保留 10-bit BT.2020 HLG 和原音轨。
