# Film Grain Studio v5.5.1

- AV1 NVENC 开放 B-frames、B-reference、Lookahead、Spatial AQ 和 Temporal AQ；默认编码策略保持不变。
- FAST / STD 支持手动调节；UHQ 继续由编码器决定帧结构、Lookahead 与 Temporal AQ，保留手动设置，Spatial AQ 可调。
- 快捷与完整高级设置共用控件、独立保存各编码器参数，Classic / Compact 主题一致；FFmpeg 和 RIFE 原生 NVENC 共用参数生成。
- K8V4 实机验收通过，Windows 双 UI 和 AV1 参数契约通过。RIFE / EchoFG 运行库保持原有已验收版本。
