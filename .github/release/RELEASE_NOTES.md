# Film Grain Studio v5.9.0

## English

- Added MVUtensils · HDR, an independent CPU motion-processing engine in Interpolation with its own six-page advanced/quick settings. Disable Interpolate inside the module to retain the source frame rate while processing temporal Degrain, FFT or vector stabilization, and FlowBlur independently or together; includes FlowFPS, integer 1–8x FlowInter, motion analysis controls and seven SDR diagnostic outputs.
- Reuses the shared VapourSynth R82 / BestSource R21 runtime and existing Y4M encoding consumers; the pinned standalone MVUtensils plugin and static FFTW dependencies have matching GPL corresponding sources and licenses. Supports progressive CFR and compatible SDR, PQ and HLG routes, including native 8/10/12-bit analysis with explicit 12-to-10-bit encoder transport; irregular VFR is rejected explicitly, and interlaced bypass is retained. Existing interpolation engines and Video Enhancement remain separate.
- Fixed HDR advanced settings help text clipping and repaint/layout overlap when switching HDR input handling modes.
- Maintainer accepted B05893B3 (Windows CI 52784350066: both editions, native graph, real x264/x265/SVT-AV1-Tritium CPU routes, SDR/PQ/HLG color signaling, timestamps and copied audio). RTX 4080 / driver 617.14 real-machine HEVC/AV1 2x and H.264 restoration passed; the 1080p25 SDR clip (497 frames) produced 994/497 frames with exact audio-packet hashes and user-confirmed motion, restoration and UI. Measured encoder-stage 158.42 / 22.15 fps on the tested clip and settings; combined restoration is CPU intensive. HDR on physical NVIDIA hardware and other combinations are not claimed as real-machine qualified.

## 简体中文

- 新增独立 CPU 运动处理引擎 MVUtensils · HDR，位于「插帧」，提供独立六页高级参数及快捷入口。关闭模块内的「启用插帧」即可保持源帧率，独立或组合使用时域 Degrain 降噪、FFT／矢量防抖和 FlowBlur 运动模糊；提供 FlowFPS、1–8 倍整数 FlowInter、运动分析参数及七种 SDR 诊断输出。
- 复用私有 VapourSynth R82／BestSource R21 环境和现有 Y4M 编码消费者；固定独立 MVUtensils 插件及静态 FFTW 依赖，随正式版提供 GPL 对应源码与许可证。支持逐行 CFR 和兼容 SDR、PQ、HLG 路线，包括原生 8/10/12-bit 分析及 P12 显式转换 P10 的编码传输；不规则 VFR 明确拒绝，隔行沿用现有旁路。现有插帧引擎及视频增强保持独立。
- 修复 HDR 高级设置切换输入处理方式时说明文字截断，以及滑条容器重叠导致的布局与重绘异常。
- 维护者验收 B05893B3（Windows CI 52784350066：双界面、原生处理图、真实 x264/x265/SVT-AV1-Tritium CPU 路线、SDR/PQ/HLG 色彩信号、时间轴及音频复制）。RTX 4080／驱动 617.14 实机 HEVC/AV1 2 倍插帧及 H.264 恢复通过；1080p25 SDR 素材（497 帧）输出 994/497 帧，音频包哈希完全一致，插帧、恢复画质及 UI 经用户确认。该素材与参数下编码阶段分别实测 158.42／22.15 fps；组合恢复 CPU 负载较高。不将 HDR NVIDIA 实机及其他未测组合标为已验收。
