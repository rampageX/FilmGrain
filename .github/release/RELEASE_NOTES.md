# Film Grain Studio v5.8.0

## English

- Added Grid Deblock and Neural Deblock from MPCVR-Plus 3.8 to the independent SDR Video Enhancement module. Off remains the default; Standard retains the original NVEncC deblock and existing settings. Grid and Neural offer five strength levels (default 3).
- The native D3D11 compute worker uses the upstream embedded neural weights (60,832 weights), protects real lines and streams decoded frames before enhancement filters without a lossy intermediate. GPU failure is reported explicitly; no silent algorithm fallback.
- Fixed the MPEG-2 raw NUT relay, cancellation handling and missing TrueHDR preview information in the dark Compact window.
- HDR input retains the original direct HDR-to-SDR entry; the main encoding pipeline and existing interpolation engines are unchanged. Interlaced input cannot enable AI interpolation.
- Maintainer accepted 55478AFF on RTX 4080, including standalone and combined enhancement filters. Windows candidate CI 52438012092 passed both editions and native reference tests. T600 Video Enhancement was unavailable; no compatibility or throughput claim is made. Corresponding GPL source is supplied separately.

## 简体中文

- 在独立的 SDR 视频增强模块中引入 MPCVR-Plus 3.8 的 Grid Deblock 和 Neural Deblock。默认关闭；标准算法保留原 NVEncC 去块及旧配置。Grid 和 Neural 支持五档强度，默认 3。
- 原生 D3D11 Compute 引擎使用上游内嵌的 60,832 个神经网络权重，保护真实线条，并在增强滤镜之前流式处理解码帧，不生成有损中间文件。GPU 失败明确报错，不静默切换算法。
- 修复 MPEG-2 原始 NUT 数据流、取消处理及暗黑 Compact 界面 TrueHDR 预览信息消失的问题。
- HDR 输入保留原 HDR 转 SDR 单入口；主编码管线及现有插帧引擎不变。隔行输入不能启用 AI 插帧。
- 维护者在 RTX 4080 上验收 55478AFF，包含独立及组合增强滤镜。Windows 候选 CI 52438012092 通过双界面及原生参考测试。T600 视频增强不可用，不宣称其兼容性或端到端性能。另附 GPL 对应源码。
