# Film Grain Studio v5.1.18

- AV1 免重编码 Film Grain 添加/替换：符合条件的单视频流、零起点 MKV/WebM 输入可直接处理，输出 MKV 或 MP4，支持 CFR/VFR，省去整片 IVF 提取。Preset、Photon ISO、静态 Grain Table 及强度调整沿用统一生产核心；ISO 保留开头四包色彩条件核对。MP4 原时间表准入与动态表、非零/未知起点、多视频流等必要保护不变。
- R22c–g 共 18 条无 GPU 真实生产验收全部通过：逐帧底图、PTS/DTS、音频、字幕、章节、附件及 HDR CICP；跨容器 MP4 视频最大相对 PTS 误差 0 ms。HDR10 Mastering Display 和 MaxCLL/MaxFALL 在实际 AV1 OBU 中保留。MP4 保持原音频和辅助流映射策略，动态 HDR 扩展元数据未专项验收。
- R22b：T600 PC/TV HLG → SDR Classic Overlay 两组独立电平验证通过，灰阶最大差异 1 个 10-bit code；R22a 修复测试器双进程 encoder 日志识别。
- 其他未验收组合保持既有行为；HDR temporal 继续 Deferred，后续 NVEncC AI FrameGen 混合路线按既定优先级处理。NVEncC 保持 9.42 验证基线，不主动升级 9.43。
