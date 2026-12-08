# FGS · EchoFG 重颗粒运动估计优化专项

- 立项：2026-12-08
- 状态：TODO / Deferred，未开工；独立实验，待用户明确启动。
- 范围：仅研究重颗粒素材的运动矢量稳健性与 EchoFG 插帧质量；不引入 DLAA、降噪输出、DLSS、VFG 或其他画质处理功能。
- 仓库：`rampageX/FilmGrain`；初始文档基线：`45a6d038bcadfd9182d21fbe963bc9a29f12bb51`。
- 开工前读取 AGENTS.md，核对最新已验收版本、EchoFG 生产入口和构建契约。本文不改变当前默认算法、UI、依赖或编码路线。

## 1. 立项目的

随机胶片颗粒在相邻帧间变化，可能被局部运动估计误认为真实位移，造成背景抖动、运动边缘破碎、拖影及插帧颗粒异常。研究仅用于估计运动的抗颗粒处理：在不改变供合成的原始图像、不清除原片颗粒的前提下，提高全局与局部运动场的可靠性。优先关注真实重颗粒演唱会、老电影、快速摇镜和爆闪场景。

保留 FGS 已验收的 EchoFG 与 OpenSVPFlow 路线；新增方案若获益有限，不改变稳定默认值。

## 2. 上游证据与许可边界

参考 [MPCVR-Plus 3.4 发布说明](https://github.com/HumbleUser33/MPCVR-Plus/releases/tag/MPCVR-Plus-3.4)，固定提交 `c3d5a7cd0a75a58511926a65250442323002e601`，对比 [3.3 → 3.4](https://github.com/HumbleUser33/MPCVR-Plus/compare/MPCVR-Plus-3.3...MPCVR-Plus-3.4)。

- FGS 当前 EchoStorm 移植来源见 [UPSTREAM.txt](../../experiments/EchoFG/UPSTREAM.txt)，固定于 3.3 `adc077115266196ab704298f6cf17f2bcacdf49f`。3.4 未修改其中列出的 MIT 核心文件；改动主要在外围运动估计、矢量合并及边缘修正。
- 上游的 Camera Motion 在模糊后的分析帧估计平移、缩放、旋转，并根据邻域及局部匹配证据区分主体运动；Camera + Raw 进一步选择匹配更好的局部光流，Edge Aegis 修复边缘与遮挡区域。
- 上游 RTX 4060 的 1080p 重颗粒测试：Raw OF 边缘 PSNR 33.80 dB，Camera + Raw + Edge Aegis 34.21 dB（+0.41 dB）；对应 GPU 耗时 0.93 → 3.05 ms。全画面质量基本持平，干净素材全画面低 0.18 dB；4K 重颗粒全画面低 0.08 dB、边缘高 0.17 dB。上游因此仍以 Raw OF 为默认。此处不是 FGS 的实机成绩，也不代表 RTX 4080 的编码吞吐。
- 原始依据：[README-DLSS5.md（固定版本）](https://github.com/HumbleUser33/MPCVR-Plus/blob/MPCVR-Plus-3.4/README-DLSS5.md) 与 [FG_BENCH.md](https://github.com/HumbleUser33/MPCVR-Plus/blob/MPCVR-Plus-3.4/tools/dlssnr_probe/FG_BENCH.md)。相关上游提交：`4325346dc157`、`3bf5394e4f3a`、`6c6d0ac24afc`。
- [MotionStage.h](https://github.com/HumbleUser33/MPCVR-Plus/blob/MPCVR-Plus-3.4/Source/Motion/MotionStage.h) 明示 GPLv3；FGS 为 MIT。仅借鉴一般算法思想及公开测量结果，独立设计实现，不直接移植 GPL C++、HLSL 或测试代码，不改变 FGS 许可。新增依赖与代码须逐项确认授权和来源；既有 EchoStorm MIT 文件及来源记录保持不变。
- 上游使用 NVIDIA Optical Flow 的 Camera + Raw 组合与 FGS 现有 EchoStorm 路径并不等价。不得将上游收益直接套用到 FGS，也不以新增 NVIDIA OF 运行库作为先决条件。

## 3. 分阶段 TODO

| ID | 状态 | 任务与出口 |
| --- | --- | --- |
| EGM00 | TODO | 审计 FGS 当前 EchoFG DropIn / Producer / GPU shader、运动场格式与方向、场景切换、分辨率、色彩和计时契约；建立生产基线，确认许可及可接入位置。 |
| EGM01 | TODO | 独立基准：生成已知真实运动、遮挡和可控时域颗粒的 CFR 素材；单个 1080p 代表样本先粗测，再扩展 4K、SDR、PQ、HLG 和 24→60 fps。对照当前 EchoFG，OpenSVPFlow 仅作辅助参照。 |
| EGM02 | TODO | 实验 A：仅在运动分析支路进行适度低通或多尺度降采样，原始合成输入保持不变；比较颗粒误匹配、边缘和 GPU 开销。无收益即关闭，不强行推进。 |
| EGM03 | TODO | 实验 B：独立实现稳健全局相似变换（平移、旋转、缩放）与局部残差置信度；按匹配误差、纹理及邻域一致性保留真实主体运动。对静止、摇镜、缩放、遮挡和低纹理分别验证。 |
| EGM04 | TODO | 实验 C（可选）：前后向一致性、边缘引导矢量修正与半分辨率计算；只有 EGM02/03 暴露明显边缘缺陷且修正收益足够时实施。 |
| EGM05 | TODO | 真实素材 A/B：重颗粒老电影、演唱会（含爆闪）、快速运动及干净对照；核对颗粒自然度、拖影、背景抖动、主体边缘、HDR 亮部及整段性能。 |
| EGM06 | TODO | 仅当 A/B 支持且用户授权时接入现有 EchoFG 高级预设，作为明确的可选重颗粒模式；保持原默认、生产路径、预览/正式编码语义及错误处理。无明显视觉收益则归档关闭。 |

## 4. 验收与停止条件

- 画质：已知真值素材分别报告全画面、运动边缘、遮挡区的 PSNR/SSIM，矢量端点误差（有真值时），并观察时域抖动与颗粒统计。随机颗粒不可预测，额外使用干净真值和固定颗粒生成规则分离运动误差与颗粒误差，不单凭 PSNR 判断。
- 真实素材：同源、同目标帧率、同输出参数逐帧 A/B；关注爆闪、强灯光、暗部、场景切换和动态主体。不得把运动分析支路的平滑误当成应输出的画面。
- 契约：原始帧保持当前生产基线的精度与时序语义；不新增额外像素格式转换、不改变 SDR/PQ/HLG 色彩标签、帧数、PTS、尾帧、音轨、字幕或 VFR 既有处理政策；不得静默切换插帧引擎。
- 性能：分别记录 flow/synth GPU ms、端到端 fps、耗时、显存、主机往返及实际编码路线；在 RTX 4080 先验证，T600 仅补测兼容性边界。先粗测，后定向矩阵，复用既有测试素材与一键验证脚本。
- 继续投入的条件：重颗粒真实素材存在可重复、可见的插帧改善，且干净素材无不可接受退步；性能代价与改善相称。+0.41 dB 仅为上游参照，不设为生产门槛。若只有合成指标改善、速度下降明显、许可不明确或实机观感无改善，保留原算法并归档，不强行发布。
- Windows CI 只证明构建及自动契约，GPU/视觉验收须由实机完成。具体量化预算在 EGM01 基线完成后确定，未经用户确认不进入生产。

## 5. 开工时的交付

优先复用 `experiments/EchoFG/` 及 `tests/echofg_*/`；独立实验、单文件先行，后集中提供 RTX 4080 一键 A/B 测试包。记录提交、算法配置、源素材与运行结果；不要求用户反复跑无效矩阵。未经明确授权不创建分支、PR 或正式发布。当前仅立项记录，无源码修改，无 CI 要求，无新版本。
