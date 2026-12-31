FGS 插帧兼容性候选版（未发布）
独立复制已配置好的 v5.9.2 或上一轮 RIFE 测试目录。退出所有相关进程。
运行 START.cmd，输入独立测试目录与 YES。启动带提交后缀的 Classic/Compact EXE。
候选保留 363DE857 验收的精确 RIFE DLL；不要运行 RIFE 下载/修复。
测试：
新增定向实机验收（之前已验收的项目不必重复）：
1. OpenSVPFlow：先用真正 VFR H.264 MP4 选择 2x 或固定 60fps。任务日志应出现 mode=PTS-scheduled；检查运动中间帧、播放时长、音画同步、预览 0 和非零起点。再用一段 CFR 确认 mode=CFR。
2. EchoFG 和 OccFGv3：分别用带明确 BT.601 PAL/NTSC 标签的 P8 SDR 素材，确认出现 [SDR normalization]；检查成品色彩和音画同步。若有 PC 素材也检查 Full Range -> TV 的正常亮度。保留现有 P8 和 HDR 硬件限制。
3. GPU 未实测。OpenSVPFlow 流式 HDR->SDR Y4M 的 VFR 路线明确未开放（无逐帧 PTS 身份证据）；不将强制 CFR 当作真 VFR。旧 CFR 路线保留。
