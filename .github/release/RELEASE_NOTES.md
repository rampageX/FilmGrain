# Film Grain Studio v5.1.23

- AV1 NVENC 支持 GPU Normalized LUT 与 Resize/Crop、Classic Overlay、Expand Canvas 及 AV1 Film Grain metadata 的已验收组合。符合实际 Vulkan/P010→CUDA 能力及处理图约束时，LUT 后不下载整帧至 CPU；metadata grain 仍在 AV1 编码后注入，保留原片封装音轨策略。
- AV1 PQ/HLG→SDR 支持 GPU Normalized LUT；HDR→SDR＋NVEncC AI 支持 LUT 与 Classic Overlay 的已验收混合路线。保留 HDR→SDR 工作文件与 8-bit AI NUT 边界，最终输出 BT.709 TV AV1 Main10。
- 主界面 AV1 GPU LUT 直通提示与生产准入共享边框校验；高级 GPU 预览开放相应 SDR 外扩、HDR→SDR LUT 和 AI Overlay 组合，仍使用既有静帧及 Seek 渲染器。
- R28 RTX 4080 编码及画面 10/10 PASS，代表性高级预览及用户画面确认 3/3 PASS。帧数、PTS、色彩、几何、音轨及 AV1 grain headers 通过；MP4 Opus 采用既有 SMART 转 AAC 策略。LUT 图库兼容性过滤、四档 LUT 单独视觉验收及其他未开放 AV1 组合留待后续。

详细证据见 [Route Liberation TODO](https://github.com/rampageX/FilmGrain/blob/v5.1.23/docs/todo/FGS_Route_Liberation_TODO.md)。
