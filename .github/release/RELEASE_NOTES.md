# Film Grain Studio v5.9.1

## English

- Fixed MVUtensils false CFR rejections caused by actual decoded timestamps and stream-copy preview boundaries. Genuine VFR is scheduled on the target CFR timeline with the native motion synthesis engine; restoration without interpolation samples the nominal CFR timeline. Ambiguous clocks still fail explicitly.
- Fixed private VapourSynth APPDATA propagation through the SVT-AV1 metadata grain wrapper (existing grain tables and built-in presets), and ensured a new custom output directory exists.
- Reordered the eight interpolation choices: OpenSVPFlow, MVUtensils, OccFGv2, EchoFG, RIFE AI, NVEncC AI, FRUC Vulkan, NVEncC FRUC. Original labels, saved engine IDs, and processing settings are unchanged.
- Maintainer accepted EF2F191D; Windows CI 52893752531 passed 46 actual CPU routes and six NVENC planning cases, including VFR, CFR preview/full-file boundaries and SVT-AV1 grain modes. The accepted native MVUtensils DLL and corresponding source are unchanged.

## 简体中文

- 修复 MVUtensils 因实际解码时间戳与流复制预览边界导致的 CFR 误判。真实 VFR 按目标 CFR 时间轴调度，复用原生运动合成引擎；关闭插帧的恢复路线按标称 CFR 时间轴取帧。无法建立可靠时钟时仍明确报错。
- 修复 SVT-AV1 现成颗粒与内置预设的元数据颗粒包装层未传递私有 VapourSynth APPDATA，以及新建自定义输出目录缺失的问题。
- 插帧选项重新排序：OpenSVPFlow、MVUtensils、OccFGv2、EchoFG、RIFE AI、NVEncC AI、FRUC Vulkan、NVEncC FRUC。原全称、已保存的引擎编号及处理参数不变。
- 维护者验收 EF2F191D；Windows CI 52893752531 通过 46 条真实 CPU 路线及 6 条 NVENC 规划检查，涵盖 VFR、CFR 全片／预览边界及 SVT-AV1 颗粒模式。已验收 MVUtensils 原生 DLL 与对应源码保持不变。
