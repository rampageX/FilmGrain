# Film Grain Studio v5.5.0

- RIFE AI · HDR 与 EchoFG · HDR 正式支持基于实际显示 PTS 的 VFR 插帧，按目标有理数帧率输出 CFR。RIFE 对完整压缩包时钟证明为 CFR 的素材沿用原快速路线；非 CFR 按真实显示间隔计算，不按平均帧率重排时间轴。
- 保留原视频、音轨相对时间轴及实际末帧时长；增加最终帧数和压缩视频 CFR 格点校验。RIFE Direct 保留 GPU 驻留，修复 AVC/HEVC 解码图片身份绑定；EchoFG HDR→SDR 复用定时色调映射管道，不生成中间 HDR 工作文件。
- 编码预览、队列取消与重试、Classic/Compact 共用核心；按实际设备能力准入 AV1，不自动转软编。插帧引擎及运行库复用已实机验收的固定哈希。
- RTX 4080 16/16、T600 8/8（含 HDR 定向复测），双 UI 通过。原始 Fractal 60 FPS VFR 录屏两引擎均输出 4161 帧 / 69.35 s；本轮不评价速度，不宣称所有格式、模型及长片组合已经验证。
- 旧版 RIFE 运行环境需通过高级设置的校验/修复更新 Worker；上游模型与 TensorRT 版本保持不变。Stable FFmpeg 仍为官方构建，特殊图使用既有 Master/Nightly。
