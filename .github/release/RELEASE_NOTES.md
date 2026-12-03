# Film Grain Studio v5.1.22

- HEVC NVENC 的 HDR→SDR＋NVEncC AI 支持 GPU Normalized LUT、Grain Plate 及 Expand Canvas 混合路线。沿用 HDR→SDR 工作文件与 8-bit AI NUT，按 BT.709 TV 解释画面；LUT、Plate 和外扩合成完成后通过 Vulkan→CUDA 送入 HEVC Main10，无额外整帧回读或中间视频。
- 修复该混合外扩路线中普通时间轴与 HDR 管道重复绑定的问题；保留原片音轨、AI 画面时钟、动态边框独立纹理时钟和 PTS 保护。
- R25–R27 RTX 4080 实机及画面验收通过：PQ 59.94→119.88 fps，3597/3597 帧，AI 图片时钟最大相对 PTS 误差 0.5 ms，原 AAC 1292/1292 包一致；R27 动态外扩 1920×1080→2196×1460。PQ/HLG 静态与动态外扩生产图契约通过。
- 高级 GPU 预览开放相应混合组合，首次显示、5 次 seek、色彩、颗粒和外扩画面经实机与用户确认通过；仍沿用原有静帧交互渲染器。详细证据见 [Route Liberation TODO](https://github.com/rampageX/FilmGrain/blob/v5.1.22/docs/todo/FGS_Route_Liberation_TODO.md)。
