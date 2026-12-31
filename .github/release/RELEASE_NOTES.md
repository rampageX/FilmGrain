# Film Grain Studio v5.9.2

## English

- Replaced OccFGv2 with the standalone OccFGv3 engine from MPCVR-Plus 3.9 (pinned commit `22e9ecfc`). Independent D3D11 synthesis, optional driver-based NVOF coarse motion, 64 shaders, existing scene protection, SDR/PQ/HLG transport and exact CFR/VFR clocks; EchoFG and all other interpolation engines are unchanged. Existing saved selections and the legacy CLI alias continue to work.
- Maintainer accepted `A23EBF9F` on RTX 4080 (Windows CI 52964373650: both EXEs, all shaders, WARP SDR/PQ/HLG/VFR synthesis, native transport, old preset migration and runtime integrity). On one 60-second 1080p SDR clip, OccFGv3 at 60 fps completed in 19.447 s; at 72000/1001 fps it completed in 20.386 s versus VFG Medium at 22.530 s. NVOF and final output timestamp validation passed.
- Visual acceptance: better than v2 on the tested material, with good fast fisheye motion, panning and flashes; VFG still handled complex thin-object occlusion better. Bidirectional estimation took 21.307 s at the same target rate and looked worse on the tested shot, so unidirectional remains recommended and the default is unchanged. No physical HDR, 4K, T600 or broader hardware qualification is claimed. Exact accepted runtime hashes and full corresponding source accompany the release.

## 简体中文

- 将 OccFGv2 替换为源自 MPCVR-Plus 3.9 的独立 OccFGv3 引擎（固定提交 `22e9ecfc`）。独立 D3D11 合成、可选系统驱动 NVOF 粗运动估计、64 个 Shader，保留切镜保护、SDR/PQ/HLG 传输和精确 CFR/VFR 时间轴；EchoFG 及其它插帧引擎不变。旧预设和旧版 CLI 别名继续兼容。
- 维护者在 RTX 4080 上验收 `A23EBF9F`（Windows CI 52964373650：双 EXE、全部 Shader、WARP SDR/PQ/HLG/VFR 合成、原生传输、旧预设迁移与运行库完整性）。一段 60 秒 1080p SDR 素材实测：60 fps 耗时 19.447 秒；72000/1001 fps 耗时 20.386 秒，VFG Medium 耗时 22.530 秒。NVOF 成功启用，成品时间轴校验通过。
- 画质验收：测试素材优于 v2，高速鱼眼、平移与爆闪表现良好，复杂细小物体遮挡仍逊于 VFG。相同目标帧率开启双向运动估计耗时 21.307 秒，该镜头效果反而变差，因此推荐单向，默认设置不变。不将 HDR、4K、T600 或其它硬件标为实机已验证。正式版附已验收运行库哈希及完整对应源码。
