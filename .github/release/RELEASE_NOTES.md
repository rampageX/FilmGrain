# Film Grain Studio v5.3.3

- RIFE：修复高级设置快捷入口异常，调整插帧菜单顺序，保留原预设存储编号；显示 Warm Up、Direct FPS、Speed 和 ETA。
- 修复 RIFE 后台准备期间暗色文件列表和日志区域白屏，保持原生绘制启用，同时锁定队列编辑。
- 特殊 FFmpeg 配置刷新使用与生产准入一致的 rife_gpu、fgs_hdr_static 滤镜帮助检测，并保留 SVT-AV1-HDR 与 Host Copy 检测；overlay_vulkan 时间戳修复不以滤镜存在性代替实测。
- Grain Table：Workshop 优先，其余按名称排序；提示 Full／Loop／Model 的实际覆盖时长和风险，限制高级预览随机选点及结束范围。
- 修复 RIFE 零秒预览遇到首视频关键帧 PTS 晚于容器起点的情况，保留 DTS/PTS、无损裁剪及压缩包哈希保护。
- V9H2 与之前 N6T3 用户验收通过；RIFE Worker 保持不变。
