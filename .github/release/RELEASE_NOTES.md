# Film Grain Studio v5.4.0

- RIFE AI · HDR 支持 9 个 FP16 模型（默认 4.6），自动识别 SM75/SM89 并按需安装锁定的 TensorRT 10.14.1.48。T600 代表性 H.264/HEVC SDR、HDR、4K Lite 及 LUT Filtered 路线已完成实机测试；AV1 硬解/硬编仍按设备能力拒绝，不静默降级。
- 修复 RIFE / EchoFG 标称帧率与平均帧率不一致时的有理数时钟选择及倍率解析；保留原有 PTS 和硬件准入保护。任意 VFR 支持作为独立待办。
- 修复 RIFE Filtered GPU Bridge 进程映像路径别名导致的误拒绝；改为 Windows 文件身份校验，不放宽安全检查。
- 恢复从启动到退出的完整会话日志，独立任务日志继续保留；修复 Compact 日志列表在热身/刷新期间拖动窗口露出白色滚动条的故障。
- Classic / Compact Windows CI 与代表性实机验收通过；未宣称全部模型组合或长片稳定性已验证。
