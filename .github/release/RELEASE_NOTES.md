# Film Grain Studio v5.1.14

- HEVC NVENC Classic Overlay：SDR BT.709 TV 的 CPU LUT 与色彩纠正组合保留 Vulkan/CUDA 边框合成；静态纹理由真实画面时钟驱动，修复非等间隔 PTS 导致的多余尾帧。
- BT.709 TV 的自动 Bob 或 OpenSVPFlow 与扫描 Grain Plate、动态 Expand Canvas 组合使用 GPU 边框合成。Bob 分支在运动边框渲染后恢复原画时钟，再精确复制中心画面，避免尾帧 PTS 重复。
- 普通 SDR HEVC S4 外扩支持已验证的源文件硬件解码：解码后软件帧上传 Vulkan，边框处理后 CUDA/NVENC；不宣称跨进程 GPU 零回读。GUI/CLI 共用准入及生产核心。
- R17 四条代表性生产路线实机及画质验收通过。Classic 202→202 帧、PTS 零误差；Bob 219 解码帧→438 帧，全部中心 Y/UV 平面校验值与 Plate 原图一致，原始图 PTS 零误差，编码 PTS 最大 0.5 ms；SVP Plate、实际 CUDA 硬解和音频校验通过。Windows CI [46835047687](https://github.com/rampageX/FilmGrain/actions/runs/46835047687)。
- AV1 胶片边框、HDR 时间序列＋Plate、NVEncC AI＋Plate 和其他未验收组合仍保留原限制；BT.601 延期项目不变。详细证据见 [R17 固定验收记录](https://github.com/rampageX/FilmGrain/blob/86b8741a9e46f05a8ef11e00a393a65e3874f804/docs/todo/FGS_Route_Liberation_TODO.md)。
