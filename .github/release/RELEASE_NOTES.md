# Film Grain Studio v5.10.0

## English

- Added QTGMC (Rust) v0.6.2 to deinterlacing, with an adjacent quick-settings dialog for Slower/Faster, 2x field rate/1x source rate and Auto/TFF/BFF. Defaults: Slower, 2x, Auto; BWDIF CUDA remains the default algorithm. Explicit QTGMC selection accepts unmarked SDR input, logs Auto field-order fallback to TFF, and does not silently substitute another deinterlacer.
- The shared FFmpeg decode -> QTGMC -> FFmpeg encode pipeline processes video before crop, resize, grading and grain; original audio/subtitles/chapters remain on the source path. Encoded previews share this route; interactive still previews retain existing display filters. HDR and exact VFR timing are not covered. The pinned standalone GPL-2.0-only CLI is bundled with notices and matching upstream source and locked Cargo dependencies in the companion source asset.
- Maintainer accepted 0A2BEBB3 (Windows CI 53329071766: both UI editions, quick settings and task-state round trip, production CPU routes, PAL TFF/BFF 50p/25p, nonzero preview cut, SAR, explicit BT.601, 10-bit and AC-3 packet hash, cancellation). On i5-13600K / RTX 4080, 1080p25 -> 50p HEVC Main10 QTGMC pipe measured 68.07 / 176.60 fps (Slower/Faster), with whole task times 7.743 / 3.103 s; representative DVD picture quality was accepted. Results apply to those tested clips and settings.

## 简体中文

- 新增 QTGMC (Rust) v0.6.2 反交错算法，右侧快捷设置支持速度 Slower／Faster、2 倍场率／1 倍原帧率及 Auto／TFF／BFF 场序。默认 Slower、2x、Auto；默认算法仍为 BWDIF CUDA。主动选择 QTGMC 可处理未标记隔行的 SDR 素材，场序 Auto 缺失时按 TFF 处理并记日志，不悄悄切换算法。
- 复用 FFmpeg 解码 → QTGMC → FFmpeg 编码二进制管道，在裁切、缩放、调色和加颗粒前处理视频；音轨、字幕及章节沿用原源路线。编码预览共用管道，交互式单帧预览沿用现有显示滤镜。暂未覆盖 HDR 和精确保留 VFR 时间轴。随包提供固定版本独立 GPL-2.0-only CLI 和许可证，对应上游源码及锁定的 Cargo 依赖放入第三方源码包。
- 维护者验收 0A2BEBB3（Windows CI 53329071766：双界面、快捷设置与任务状态回读、实际 CPU 编码路线、PAL TFF／BFF 50p／25p、非零起点预览、SAR、明确 BT.601、10-bit、AC-3 音频包哈希及取消清理）。i5-13600K／RTX 4080 实测 1080p25→50p HEVC Main10，QTGMC 管道 Slower／Faster 分别为 68.07／176.60 fps，整条任务耗时 7.743／3.103 秒；代表性 DVD 画质经维护者验收。成绩仅对应此次素材及设置。
