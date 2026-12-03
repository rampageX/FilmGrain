# Film Grain Studio v5.1.17

- R21 完成 PC Range 独立电平验证：PC PQ → SDR Classic Overlay 输出 BT.709 TV Limited；PC SDR Full → NVEncC AI FrameGen 2× 前执行 Full→Limited 归一化，最终 Overlay 输出保持 PC Full。等效 TV 输入对照路线保持 TV Limited。
- 四条路线均完成真实 GPU 编码及离线像素级核验。PQ PC/TV 输出灰阶最大差异 1 个 P010 code；AI PC/TV 输出 95 帧（48 帧输入、2× 插帧按相邻帧对生成 47 张中间帧），48 fps、progressive，归一化灰阶最大差异 0.001142（阈值 0.04）。
- 本次为已存在生产路线的电平验收与文档结项，不改变生产编码核心，不新增组合准入。R21 自动后置检查器的双进程日志识别缺陷留待测试框架后续修复，不影响已独立验证的四路成品。人工视觉状态为 NOT_RUN。
- HDR temporal / SVP / FRUC 插帧组合继续 Deferred；后续优先评估有实际价值的 NVEncC AI FrameGen 组合，不做全排列。NVEncC 维持已验证的 9.42，不主动升级 9.43。
