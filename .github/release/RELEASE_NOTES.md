# Film Grain Studio v5.5.5

- SDR BT.709 TV 逐行素材：HEVC / H.264 NVENC 扩展 Classic Overlay 与 Expand Canvas 的字幕烧录 GPU 边框路径，兼容受支持的 Grain Plate 或关闭颗粒、Resize/Crop、色彩纠正及 CPU LUT 组合。
- 在边框前完成裁剪与 libass 字幕烧录，颗粒路线只在该边界下载并重新上传画面；复用 S4 Vulkan/libplacebo → CUDA 合成，HEVC 保持 P010，H.264 在 GPU 转 NV12。日志标明 CPU 字幕与 GPU 边框；原有 HDR、插帧及已验收组合保持保护条件。
- 用户通过 84934154 实机测试并确认发布；Windows CI 50504289937 双入口编译、原有 S4 边框回归及新字幕图顺序检查通过。依赖不变。
