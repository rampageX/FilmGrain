# Film Grain Studio v5.3.0

- 新增 RIFE 4.6 TensorRT GPU 插帧，Direct / Filtered 路线接入 HEVC、H.264、AV1 NVENC 编码参数、预览及队列。
- 支持已验收的 SDR、PQ/HLG 保留、HDR→SDR 和兼容滤镜组合；AV1 颗粒工坊采用参考槽感知元数据写入，强度一次应用，无额外像素编码。
- 修复 Classic / Compact 的 RIFE HDR AUTO 显示与实际路线不一致的问题。
- RTX 4080 / SM89 实机 28 PASS / 1 N/A / 0 FAIL，双界面 HDR AUTO 通过。T600/SM75 及其他 GPU 架构延后。
- 可选 _RifeSetup 复用已验收 Worker，不捆绑原始上游 portable、TensorRT 或特殊 FFmpeg；Stable FFmpeg 保持官方构建。
