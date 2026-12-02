# Film Grain Studio v5.1.16

- HEVC NVENC 保留 TV PQ/HLG HDR 时，支持高位深 OpenSVPFlow 插帧、扫描 Grain Plate 和 GPU Expand Canvas 外扩边框组合。PQ、HLG 均通过实际编码、画面、时间轴和音轨校验。
- HEVC NVENC BT.709 TV SDR 支持 NVEncC AI 插帧、扫描 Grain Plate 和 GPU Expand Canvas 组合。动态边框及缺失部分色彩标记的静态边框均通过实际编码、画面、时间轴与音轨校验；缺失的 SDR 色彩标记按 BT.709 解释。
- 此次组合要求纯扫描颗粒，未混合缩放、裁剪、调色、LUT、预处理和烧录字幕。其他未验收路线保持原有行为。详细验收记录见 [Route Liberation TODO](docs/todo/FGS_Route_Liberation_TODO.md)。
