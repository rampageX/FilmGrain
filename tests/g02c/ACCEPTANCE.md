# G02/G03c · M6V3 实机验收（Windows CI 通过后执行）

基线 v5.1.09；只替换 FGS 主 EXE。先备份原 EXE，候选 EXE 改名为 FilmGrain_Studio.exe。不要更新配置或其它运行时。使用本次 A/B 已测试的 Stable / Master FFmpeg，先测 Stable；不要求 T600 重复测试。

## 主路线

- GUI 拖入 4K SDR / HDR PQ / HLG 素材；同时覆盖缺失色彩及场序标签、PC/TV、8/10bit 的真实输入。选择 HEVC、Grain Plate、FRUC Vulkan、medium、AUTO、2x；不启用 LUT/CC/预处理/缩放裁剪/胶片边框/GPU 解码。截取 8 秒，短于 8 秒则整片。颗粒强度 35%。
- 固定 Plate：`D:\Film_Grain\4K\Kodak_Vision3_250D.mov` 与 `D:\Film_Grain\1080p\Kodak_Vision3_250D_1920x1080_24fps.mov`。每条主路线各做同尺寸 / 需要缩放，先核对 GUI 中 Plate 的真实尺寸提示。主界面的帧率 AUTO/SOURCE 都应允许，FRUC 接管输出帧率；若回退，提交 [G02c eligibility] 日志。

| 源与策略 | 预期日志 / UI |
| --- | --- |
| HDR 保留 PQ（HLG 补一组） | `[G02c] FRUC -> Plate -> CUDA`；P010 FRUC 后无下载，Plate 后直接 CUDA；Main10 / 原 HDR 标签 |
| HDR PQ→SDR（Hable；HLG/BT.2390 补一组） | `[G02c] Plate -> CUDA; FRUC CPU conversion retained`；HDR merged FRUC，原 NV12/CPU 转换保留；Main10 BT.709 |
| SDR BT.709 | 同上；无 HDR 转换；Main10 BT.709 |

全部日志应保留 AUTO 实际解析为 grid=4、两项设备标志、`-fps_mode:v passthrough`、`[FRUC timeline]`，无 `-pix_fmt` 输出软件转换参数；源、颗粒和音频选项均原样。按输出视频实际起止及音频起点检查播放同步、颗粒及色彩；同基线参数比较耗时即可，不强制复跑独立 A/B。

## 保护路线及清理

- 在主路线中任意一条改为 1.5x 或 fast；符合实际图及硬件约束时应仍走 GPU 直通。再关闭 FRUC 验证原 G04 / G06（HDR→SDR）提示与执行保持一致。S4 内/外框各使用现有已通过的设置回归，NVEncC FRUC / AV1 不应进入 G02c。
- 用特殊字符/中文路径至少完成一条主路线；再中途取消一次，确认进程退出、无本次新增临时文件或残留未完成输出。
- 回传任务日志、出现异常的输出 MediaInfo/ffprobe 或截图。通过 Windows CI 不等于 GPU 实机通过；验收前不发布、不关闭总项。

M6V3 补测：保留用户的真实素材标签（包括缺场序、缺 SDR color_*、8bit、PC/TV），不要求补标签；先测 HDR 保留 PQ/HLG 与 SDR/HDR→SDR，再测 Fast、其它实际支持的 grid 和非 2× 目标。检查 [G02c source]、实际直通标记、画面、音画同步和输出色彩。实际工具不支持的 grid 不强制运行。

验收结论：M6V3 Windows CI #46208931981 成功；用户确认画面、色彩及音画同步正常，含 50 VFR TS→100fps 的 94.2ms 偏移恢复。详见总任务卡 §11.5。v5.1.10 正式接入获授权。
