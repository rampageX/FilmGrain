FGS GW04-A2 — SVT 正常 Random Access GOP
=====================================

本包是 v5.2.11 的实验覆盖包，不是正式发行版。
复制一份 v5.2.11 完整目录，将 ZIP 解压覆盖到副本根目录。
保留共享配置、Stable FFmpeg 和普通 grav1synth。
本路线使用已验证的 Master FFmpeg 特殊版，不替换 Stable 默认配置。
GrainWorkshop_TestTools/ReferenceWriter 是固定实验参考时钟写入器，不替换普通 grav1synth。

定向测试（任选 Classic 或 Compact；已验收用户无需重复）：
1. 加载 GW04_SVT_TestMedia/GW04_SVT_Input.mkv，选择 SVT-AV1、AV1 颗粒 metadata、MKV。
2. 关闭预览编码、影院剪裁、缩放、插帧、LUT、色彩纠正及其它效果，保持原帧率。
3. 工坊导入 GW04_SVT_Model.tbl，选风格移植动态循环，0–4 秒，目标时长 4 秒，强度 50%。
4. 应用到当前任务，执行完整编码。输出时长 4 秒、可播放、有颗粒、声音正常。
   GW04_SVT_CI_Reference_50pct.mkv 是参考文件，不要求逐文件哈希一致。
   日志应显示 [Workshop SVT]、正常 GOP、精确时钟、参考拓扑与完整 signalled model 校验。

当前限完整 SDR、逐行、8/10-bit 4:2:0、单视频流 MKV、零视频起点、源帧率、无空间/颜色/字幕效果。
HDR、AV1 NVENC、插帧和预览编码未开放；不改变 GOP 或静默降级。
