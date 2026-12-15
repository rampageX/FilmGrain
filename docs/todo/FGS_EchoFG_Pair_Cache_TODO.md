# FGS · EchoFG 帧对合成缓存优化（Deferred）

- 登记：2026-12-15；用户明确暂不实施，因高倍率／高帧率插帧使用较少。独立低优先级 P3，不重启已结项的 EGM，不阻塞当前开发。
- 登记基线：`43f17d940556fa407f35df39c89e3906b795419d`。开工时重新核对 AGENTS.md、生产源码、实际发行 runtime 锁及最新上游。
- 依据：[MPCVR-Plus 3.5](https://github.com/HumbleUser33/MPCVR-Plus/releases/tag/MPCVR-Plus-3.5)，[帧对缓存提交](https://github.com/HumbleUser33/MPCVR-Plus/commit/1f38df3079b0110fae914d6a88d8b9ea5e1fd101)，[3.4→3.5 差异](https://github.com/HumbleUser33/MPCVR-Plus/compare/MPCVR-Plus-3.4...MPCVR-Plus-3.5)。

## 已核实

3.5 修改 MIT 标注的 EchoSynth11.cpp/.h，按帧对复用不依赖插帧时刻和随机种子的误差、splat、颗粒统计中间缓冲；每个生成帧仍单独合成并推进随机种子。上游 RTX 4060 测得第一帧／同帧对后续帧 GPU 合成耗时：1080p SDR（颗粒匹配启用）1.20/0.54 ms，4K SDR 3.51/1.53 ms，1080p HDR 1.60/1.17 ms；144/144 x4 对照输出逐字节一致。非 FGS 实机成绩，不能等同于端到端吞吐。30→60 通常只有一个中间帧，基本无收益；24→60 有部分收益，高倍率更有价值。

FGS 当前已复用同帧对光流，冻结 upstream 仍为 3.3。实际构建包含 Fixed5、完整双向运动和真实 PTS 路线；不得直接覆盖文件。当前 DropIn 的 grain 参数为 0，不能直接套用上游启用颗粒匹配的性能数据。

## 重启时的实施及验收

- 核对实际 Build_Runtime.ps1 生成源码及 prepare 脚本，评估 MIT 核心增量来源与授权；不导入 GPL FrameMaker。现有来源锁和 EGM 变更需保留并可追溯。
- 独立适配缓存，以单调帧对标识、正反运动场代际和相关常量为键，不依赖复用纹理地址；切镜、seek/reset、资源重建、运动及色彩配置变化、失败时失效。审计双向路径读写缓冲、时刻和随机种子依赖，保留无缓存参考模式。
- 同源同设置对照 Raw/Fixed5 × 单向/双向，CFR/VFR、SDR/PQ/HLG、24→60、30→60、24→120；验证生成帧字节一致（或有明确解释的等价证据）、原始帧、场景保护、PTS、输出帧数和音画同步。禁止静默回退。
- RTX 4080 单文件先粗测再定向矩阵，记录 GPU 合成及完整编码吞吐/显存；有实际使用收益才考虑正式接入。T600 只做必要兼容补测。无收益则继续 Deferred。
- OccFG 上游已因画质不佳撤回，不引入；3.5 未提供新的重颗粒运动估计算法。RIFE 4.26 属独立模型研究，不纳入本项；实时 RIFE→EchoFG 自动回退不适用 FGS。

本次只登记文档，不修改代码、依赖、运行库锁、版本，不创建分支或发布。
