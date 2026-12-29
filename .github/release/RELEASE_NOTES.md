# Film Grain Studio v5.8.2

## English

- Fixed GPU advanced preview for ProRes 4444 Grain Plates, including FGG Simulation and Color4444: short, regular 4:4:4 plates now use the existing bounded loop seek instead of repeatedly decoding the plate up to the source video's timestamp.
- The first frame and timeline seeks share the same loop period; the existing ProRes 422 path, timeline checks and production encoding are unchanged.
- Maintainer accepted 284FE25F on RTX 4080; Windows candidate CI 52519634998 passed both EXE builds, pixel-format gate and UI startup checks.

## 简体中文

- 修复 ProRes 4444 扫描颗粒（包括 FGG Simulation 与 Color4444）的 GPU 高级预览：短时、规则的 4:4:4 颗粒使用既有快速循环定位，不再按源视频时间戳反复解码颗粒。
- 首次抽帧与时间轴切帧共用同一循环周期；保留原 ProRes 422 路径、时间轴校验及正式编码流程。
- 维护者在 RTX 4080 上验收 284FE25F；Windows 候选 CI 52519634998 通过双 EXE 编译、像素格式准入和 UI 启动检查。
