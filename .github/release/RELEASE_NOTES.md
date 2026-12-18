# Film Grain Studio v5.5.3

- GPU Zero-Copy II：普通同位深 NVDEC → NVENC 硬解硬编直通；兼容 HDR→SDR 图使用 Vulkan/CUDA 互操作，并融合等位深 Vulkan 滤镜之间的主机往返。GPU 路径按实际源、滤镜和硬编能力探测，保留原信号、编码设置及已验收独立路线。
- 切换 Special FFmpeg 时保留原 MKV 1 ms 时基；未证明像素等价的 8-bit 位深转换及不满足准入的图保留原硬件编码路线，不自动转软编。
- RTX 4080 实机 A/B：第一轮 9/9、第二轮 6/6 编码成功；第二轮 5 组启用优化、1 组保持原路线，帧数、PTS、色彩及音轨信息一致，每组前 12 帧编码前像素哈希一致。4K HDR→SDR＋Resize、AV1、HEVC 的第二轮编码阶段吞吐分别约 +142%、+25%、+16%；短样本准入开销及 HLG 波动不计入收益承诺。
- Classic/Compact Windows CI 50289104889 全绿；沿用已验收的 RIFE/EchoFG 与现有依赖，不增加用户配置项。
