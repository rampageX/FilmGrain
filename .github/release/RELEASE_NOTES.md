# Film Grain Studio v5.2.01

- 状态栏的 FFmpeg 与 NVEncC 详情改用紧凑窗口，单击查看、双击定向刷新。FFmpeg 显示实际生效的稳定版和特殊版路径及版本，并列出显卡和驱动。NVEncC 分别显示 FRUC、AI 和 TrueHDR 能力。
- 启动时检查 NVEncC TrueHDR 能力。不可用时，SDR → TrueHDR 入口置灰，悬停可查看原因。
- 切换编码格式时优先选用该格式可用的硬件编码器，避免沿用上一格式的 CPU 选择。
- 打开 LUT 图库时显示可取消的后台扫描窗口，图库内容就绪后再打开。
