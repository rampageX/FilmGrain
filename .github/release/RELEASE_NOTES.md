# Film Grain Studio v5.1.20

- 插帧下拉框合并为「OpenSVPFlow · HDR」。高级设置和快捷小窗顶部共享「总体预设」，可选平滑或平衡；悬停显示 SmoothFps 算法号和实际场景参数。旧预设与队列任务保留原选择。
- HEVC NVENC 保留 PQ／HLG HDR 时，NVEncC AI 可与 Grain Plate、S4 Classic Overlay 和 HDR 调色组合。PQ + Grain Plate + Expand Canvas 通过实机验收；HLG + 外部 LUT + Color Grade + Plate + Classic Overlay 通过实机验收。
- PQ／HLG 转 SDR 支持 Vulkan Spline → NVEncC AI → S4 Classic Overlay。AI 中间段为 8-bit，成品为 BT.709 TV HEVC Main10，音轨取自原片。
- 修复 PQ 高帧率 AI + Plate + Overlay 偶发多一帧的问题。边框纹理由画面 PTS 驱动。
