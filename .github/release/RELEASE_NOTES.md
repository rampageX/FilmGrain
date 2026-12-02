# Film Grain Studio v5.1.15

- AV1 NVENC 胶片边框正式集成：已验收逐行 SDR/PQ/HLG 的 Overlay 与 Expand Canvas 路线，覆盖 AV1 metadata grain、Digital Grain、FGSIM、HDR Preserve／HDR→SDR，以及 MKV／MP4。首轮 13/13 生产路线及人工画面验收通过；metadata grain 作用于完整解码画面（包括边框），像素颗粒在边框前完成。
- AV1 S4 GPU 边框：符合条件的 P010 路线采用 Vulkan/libplacebo → CUDA → AV1 NVENC，不下载整帧到 CPU。S4 GPU 8/8 自动及视觉验收通过。复用 R17d source-PTS texture clock 修复 PQ 59.94 Overlay Off 的 EOF 多一帧，最终 481/481 帧、最大相对 PTS 误差 1 ms，AAC COPY 通过。
- 验收环境：RTX 4080，Driver 617.14。Windows CI [46882913690](https://github.com/rampageX/FilmGrain/actions/runs/46882913690) 与 [46885030440](https://github.com/rampageX/FilmGrain/actions/runs/46885030440)。
- PC HDR、BT.601、隔行／temporal、AV1 Copy／SVT 等未验收组合仍保留原限制；HDR temporal Plate、NVEncC AI Plate 与既有延期项目不在本次开放范围。
