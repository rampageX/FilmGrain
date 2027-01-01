# Film Grain Studio v5.9.3

## English

- RIFE AI: persistent TensorRT engine cache across jobs and compatible inputs/resolutions; retain actual compatibility keys and per-task validation. Expanded MPEG-2/VP9 routing through Special FFmpeg where supported, preserve VFR and signed preview preroll, and clean only task-owned temporary work.
- Shared interpolation: preserve signed MP4/MOV/M4V edit-list preroll and keyframe identity; bounded cleanup retries for registered task files/directories; no deletion of persistent caches, user media or other jobs. OpenSVPFlow and MVUtensils do not persist BestSource indices for ephemeral preview sources.
- NVEncC AI: preserve the nominal integer 2–8x planning rational and actual irregular timestamps. OpenSVPFlow uses actual source PTS and native interpolation phases for genuine VFR, retaining the CFR fast path. VFR streaming HDR→SDR Y4M remains unavailable; other hardware and format gates remain unchanged.
- EchoFG / OccFGv3: actual conversion of explicitly signaled supported non-BT.709 P8 SDR to BT.709 limited-range; not a metadata relabel. Existing P8 and hardware requirements remain.
- Audio: Follow Container / Smart Copy convert packetized DVD/Blu-ray LPCM to AAC for MKV; Copy All explicitly rejects incompatible tracks rather than silently transcoding.
- Maintainer accepted RIFE 363DE857 (Windows CI 52988450001) and compatibility candidate E71096FF (Windows CI 53065045504). Preserve the exact accepted managed RIFE DLL, native dependencies and MVUtensils runtime. No new NVEncC FRUC engine changes or broader device qualification claimed.

## 简体中文

- RIFE AI：跨任务及兼容素材／分辨率复用 TensorRT Engine 持久缓存，保留实际兼容键和逐任务验证。支持能力允许时通过 Special FFmpeg 扩展 MPEG-2／VP9 路线，保留 VFR 与预览负 PTS 预滚，只清理任务独占的临时工作目录。
- 共用插帧：保留 MP4／MOV／M4V signed edit-list preroll 及关键帧身份；已登记任务临时文件／目录有界重试清理，不删除持久缓存、用户媒体或其他任务文件。OpenSVPFlow 与 MVUtensils 不为独有临时预览源写入持久 BestSource 索引。
- NVEncC AI：保留标称整数 2–8 倍率规划和实际不规则时间戳。OpenSVPFlow 使用真实源 PTS 和原生合成相位支持真 VFR，保留 CFR 快路径。流式 HDR→SDR Y4M 的 VFR 路线仍未开放，其余硬件及格式门槛保持不变。
- EchoFG／OccFGv3：将明确标记且支持的非 BT.709 P8 SDR 实际转换至 BT.709 TV，不只重标元数据，保留 P8 及硬件要求。
- 音频：跟随容器／智能复制在 MKV 中将 DVD／Blu-ray 封包 LPCM 转为 AAC；全部复制明确拒绝不兼容轨道，不擅自转码。
- 维护者已验收 RIFE 363DE857（Windows CI 52988450001）及兼容性候选 E71096FF（Windows CI 53065045504）。保留已验收的 RIFE 托管 DLL、原生依赖和 MVUtensils 运行库；不改 NVEncC FRUC 专属引擎，不扩张其他设备实机验收范围。
