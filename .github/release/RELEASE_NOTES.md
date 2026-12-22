# Film Grain Studio v5.6.0

- 原独立 SDR→TrueHDR 扩展为视频增强模块，支持 SDR 保持或转 HDR10、HEVC/AV1 10-bit、MKV/MP4、CQ/VBR 与高级编码选项；主编码链、旧 TrueHDR CLI 和 HDR→SDR 路线不变。
- RTX VSR 默认 Auto：原分辨率采用 Streaming Ultra (23)，放大采用 VSR (4)；可选其他 VSR 模式、Deblock、CAS、无新增颗粒的 libplacebo Deband。AI 2× 可与空间滤镜及 TrueHDR 组合；隔行 SDR 自动 CUDA YADIF Bob 2×，不叠加 AI 插帧。
- 同帧预览支持滑动比较、并排、同步缩放与 1:1、10 秒试压；复用已解码原帧，保留 NVEncC 原生 16-bit 4:4:4 增强预览，修复 Y4M 范围参数和绿色显示问题。
- 运行监控接入最终 NVEncC 编码器的进度、速度、ETA、位置和视频码率估算曲线，排除 AI 插帧 NUT 原始数据统计；修正按钮高度及高级编码布局。
- RTX 4080 / NVEncC 9.44 实机验收：AI 2× + VSR4 + TrueHDR + HEVC、AV1 4K60 路线输出验证通过；720p SDR VFR → AV1 4K60 实测 103.72 fps（仅该素材及设置）。用户确认 D6EB6D3B 并授权发布；Windows CI 50960828036 双入口、预览参数、组合及监控回归通过。
