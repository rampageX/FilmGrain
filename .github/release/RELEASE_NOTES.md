# Film Grain Studio v5.1.11

- 符合条件的普通 SDR HEVC NVENC Digital Grain 使用 GPU Shader 动态噪声、形态学整形及 Cubic 缩小，P010 经 Vulkan → CUDA 直通 NVENC；保留原强度公式、8bit 中间处理策略与 Main10 输出，无需修改 FFmpeg。
- 颗粒强度下方显示预计 GPU 直通或原 CPU 路线，实际执行日志记录原因；GUI/CLI 共用编码核心。HDR、插帧、硬解、LUT/色彩纠正及其它未接入组合仍使用既有处理图。
- G05b 独立 A/B：4K Digital Grain 55 吞吐 15.58 → 38.62 FPS；G05c 直通 38.65 → 42.55 FPS。J6R4 实机验收通过：4K 23.98/24p、1080p PC/TV、8/10bit、缺失色彩标签、AV1/H.264/VP9、强度55/75/90，保留范围与色彩标签；四文件队列全部成功，LUT + Digital Grain CPU 路线回归通过。用户确认音画同步、色彩正确，GPU 颗粒更柔和自然。
- G03b NV12 → P010 等价 GPU 格式转换暂时搁置，保留原 CPU 转换；FGSIM 延后。
