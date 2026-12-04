# Film Grain Studio v5.1.26

- AV1 NVENC 新增真实扫描 Grain Plate，直接烘焙像素，不写入新的 Film Grain metadata。扫描 MOV、循环、缩放与 1–100% 强度复用既有 Plate 机制；原有五种 AV1 颗粒模式及已保存选择保持兼容。
- 已验收 SDR 独立 Plate、SDR GPU Normalized LUT + Plate、HLG Preserve Plate、PQ Preserve GPU LUT + Plate、SDR Classic Overlay + Plate、PQ Preserve GPU LUT + Plate + Expand Canvas。P010 Vulkan 合成后直通 CUDA/AV1 Main10，无合成后的整帧 CPU 回读；保留 IVF/remux、源画面时钟和原音轨策略。
- HDR Preserve 保留实际 PQ/HLG BT.2020 信号；PQ 继续使用源证据驱动的 HDR10 OBU 元数据处理，不虚构缺失的 MDCV/CLLI。动态边框复用合成前源画面时钟。
- GUI 与 CLI 共用 Plate 生产核心；高级 GPU 预览支持已验收的 SDR LUT + Plate 与 PQ LUT + Plate + Expand 交互，沿用静帧渲染、Seek 及强度应用机制。
- 六条编码路线实机及画面验收通过；F6V2 UI 由用户确认正常，测试器会话日志文件共享异常独立保留，原始日志证明 Seek 和 Apply 成功。PC 边框、插帧及 HDR→SDR Plate 组合暂未开放。

详细证据见 [Route Liberation TODO](https://github.com/rampageX/FilmGrain/blob/v5.1.26/docs/todo/FGS_Route_Liberation_TODO.md)。
