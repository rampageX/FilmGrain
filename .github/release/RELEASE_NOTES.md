# Film Grain Studio v5.2.11

- 修复带多条音轨和稀疏软字幕的 MKV 封装时间戳回跳。FFmpeg 独立读取要复制的字幕，按原时间轴封装，保留源音轨及字幕。AV1 恢复原有 B 帧设置。
- 各编码路线、TrueHDR、HDR→SDR 和编码预览共用长文件名保护。生成的文件名超限时自动缩短并附区分后缀。SVT Grain Table 成品按最终输出目录命名，优先保留 CRF、LUT、调色及颗粒标签。
- 预设管理器支持双击应用预设。Stable ZIP 同时提供 Classic 和 Compact。
