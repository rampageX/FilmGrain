# FGS Grain Workshop（颗粒工坊）专项立项

- 状态：创意工具路线已完成用户验收，纳入 v5.2.12 发布候选；精确原片还原和进一步性能优化留作研究 TODO。
- 立项日期：2026-12-06。
- 参考基线：FGS v5.2.11，立项前 master 523a2ca8c787100b71de13fdc665630d1f60252e。开工时重新核对 HEAD 和稳定版本。
- 上游：[SvtFgEssential 1.1.0 / SVT-AV1-Essential v4.3.1-fgs_hotfix](https://github.com/nekotrix/SVT-AV1-Essential/releases/tag/v4.3.1-fgs_hotfix-Essential)，[工具说明](https://github.com/nekotrix/SVT-AV1-Essential/blob/v4.3.1-fgs_hotfix-Essential/Tool/SvtFgEssential/README.md)。

## 当前目标（2026-12-08，取代旧阶段准入计划）

- 提取或导入约 100 MiB 的标准 TBL，支持时间码选段、预览、强度调整和按目标时长循环（尾段截断）。
- 生成普通可复用 TBL；强度在导出时一次性写入，应用到当前任务时主界面强度为 100%。沿用原有 AV1 NVENC、AV1 不重编码及 SVT 路线，不新增编解码限制。
- 已完成的参考帧感知写入器、精确还原及实验组合路线留作研究，不再作为普通创意移植的前置条件。普通写入器的 SVT RA 动态表时序错配风险仍存在，不作精确还原承诺。
- 验收以大表编辑响应、标准表兼容性、实际画面为主。仅在确有性能问题时深入优化。以下为历史立项及实验计划，非当前发布门槛。

## 目标与边界

将真实视频的颗粒统计特征提取为 AV1 动态颗粒表，建立可复用的胶片风格素材，提供独立颗粒工坊，复用现有 AV1 Grain Table、grav1synth、GPU 预览、强度调整及编码核心。两种用途分别建模：

- 原片还原：保留时间关系，按目标处理画面建立或匹配颗粒表；没有覆盖的时间不静默填充。降噪与颗粒重建作为独立实验，验证是否改善画质/码率，不默认启用降噪。
- 风格移植：从源素材采样统计模型，应用于其他视频；明确循环/映射策略、边界过渡和种子变化，避免原素材镜头亮度或时间关系造成不自然颗粒跳变。比较动态循环与稳定代表性模型，验收后再定默认策略。

不要求换用 SVT 软编码或替换 FFmpeg 基线，不生成大型中间颗粒视频作为常规路径，不在首阶段扩大到 HEVC/H.264 像素颗粒、重新设计编码核心或一次开放全部组合路线。功能入口和最终分发方案待阶段验收后确认。两套 UI 共用功能和资源。

## 已有证据（用户实测，非自动化报告）

- 1080p Rammstein 演唱会约一分钟，SvtFgEssential 分析速度约 70 fps（用户报告；确切参数、帧率、CPU 占用、表文件尚未留档）。
- 生成的 .tbl 已在 FGS 应用于 GT7 片段，用户主观评价颗粒逼真、柔和。
- GPU 高级预览 seek 到超过一分钟的位置时，正确提示所选时间没有 AV1 颗粒。
- 上述证据支持基础导入和预览覆盖检查，但不能据此认定全部表格式、编码时间轴、HDR 或循环处理已经通过；不重复无意义的基础 UI 验收。

## GW01 补充实测与待验证问题（2026-12-06）

- 长片用户实测：Rammstein.Live.in.Mexico.City.2026.BDRemux.1080p-dotK.mkv，1920×1080，205232 帧，工具报告 23.98 fps。使用 `--strength -1 --seed -1 --table`，报告分析耗时 29:57、114.21 fps，205006 帧生成颗粒参数，文本颗粒表 83.8 MiB。未使用场景检测；工具建议先以 SvtScdEssential 检测关键帧。用户观察到分析前有较长的无输出读文件阶段，实际端到端耗时未测，不能将工具报告耗时视为总耗时。
- Windows 路径复现：同一素材经英文目录软链接可成功分析，但原路径 `H:\Live！\蓝光\Rammstein.Live.in.Mexico.City.2026.BDRemux.1080p-dotK\Rammstein.Live.in.Mexico.City.2026.BDRemux.1080p-dotK.mkv` 报 `FFMS2 Error: Failed to create indexer ... Can't open ...`。确认失败阶段为 FFMS2 创建索引器；Unicode 参数转换与底层打开机制尚未区分，中文和全角标点应分别测试。不能以软链接作为正式解决方案。
- 优先验证 FFmpeg → Y4M stdin 流式分析，与 FFMS2 原生输入进行等帧、等位深、等色彩及时间轴对照；核实工具对 8/10-bit 4:2:0、HDR 采样、场景检测帧号、VFR/裁剪时间映射、Unicode 输入及输出路径、异常退出/取消的行为。Y4M 管道不自动保留全部源时间戳与 HDR 元数据，须明确映射规则；不默认转换色彩或降位深。仅在质量和正确性通过后比较耗时、资源占用与是否可避免预索引；另查 FFMS2 索引缓存及原生 Unicode 修复可能性。
- 分别记录进程启动、初始化/索引、分析、写表和端到端耗时；无可用进度时显示不确定进度，不伪造百分比。对 83.8 MiB 级动态表测试导入、内存、随机 seek、预览与 grav1synth 写入；仅在性能证据支持时引入索引或缓存。另比较有无场景检测的视觉质量、耗时及模型变化；评估代表性模型提取作为风格移植候选，不改变原片还原时间轴。
- 上述均为后续 GW01 验证项，目前不启动实现。

## 分阶段推进（每阶段独立验收）

| 阶段 | 内容 | 设备 / 出口条件 |
| --- | --- | --- |
| GW01 技术原型 | 独立工具版本、许可与依赖；收集代表性动态表、解析及时间单位；先单素材验证，再覆盖 1080p/2160p SDR、PQ、HLG，区分统计模型合理性和 HDR 信号保真；检查场景切换、强光、黑边、运动与重复颗粒；记录分析速度及资源占用 | T600/CPU 优先；形成可重复的测试证据、已知限制与技术选择，不修改生产路径 |
| GW02 核心模块 | 独立颗粒表操作：读取/验证、时间裁剪、重基准、强度调整、循环/映射、种子及边界处理；验证帧率、VFR、插帧、缩放、输出时长；对不支持的输入明确报错，不改现有 Grain Table 的默认行为 | T600 优先；单元与契约测试通过，代表性预览人工确认，格式和时间轴规则冻结 |
| GW03 工坊 UI | 先评审布局与交互，再实现提取进度/取消、源素材时间范围、模式选择、强度、预览、命名保存/导入图库；沿用 LUT 工坊及既有 GPU 预览组件，检查 DPI、窗口记忆、主题、Classic/Compact 一致性；暂不自动嵌入每次编码任务 | T600 优先；用户认可实际操作和视觉效果，再接入生产流程 |
| GW04 正式集成 | 复用 AV1 NVENC 和 grav1synth；检查真实输出 AV1 颗粒元数据、动态表时钟、预览与成品一致性、SDR/PQ/HLG 和有价值的处理组合；比较码率、画质与耗时；明确降噪选项及不适用情形 | RTX 4080 集中实机验收；Windows CI、两入口、回归、许可与分发审核通过后，由用户授权发布 |

T600 不支持 AV1 NVENC，不能代替 4080 的最终硬编验收。需要 GPU 能力的 HDR/预览/组合测试按实际设备能力安排，不凭 GPU 型号推断生产准入。

## 工程纪律与质量门槛

- 先原型后产品；一个阶段一个清晰出口，不为赶进度跨阶段或提前宣布完成。
- 开工遵循 AGENTS.md；最小改动，优先复用既有代码。工具依赖固定并验证可再分发许可、便携性、中文及特殊字符路径、取消及失败清理。
- 先一个真实样本；必要时扩展测试矩阵。保留测试材料、命令、版本、帧率、分辨率、位深、色彩标签、表时间覆盖、结果及主观评价；用户实测与自动验证分别记录。
- 不将 SvtFgEssential 的 ARM 加速数据当作 x86 性能结论，不将 SDR 的颗粒分析结果外推至 HDR。分析速度、色彩保真和颗粒视觉质量分别评估。
- 每阶段验收前不扩范围；涉及架构、UI 方案、默认行为或有损处理的选择先确认。集中必要实机验收，避免重复测试和返工。
- 当前下一步：用户择时启动 GW01，优先在 T600 上做独立分析与颗粒表验证。没有启动指令前保持待办状态。

## GW04-B priority update (2026-12-07)

- Product priority: select characteristic donor grain segments, loop them on different targets, preview and adjust strength. Exact original restoration is retained, but deeper restoration-specific research is optional.
- Performance optimization deferred after successful correctness regressions and mixed performance results; see [GW04-B benchmark and optional TODO](../../tests/grain_workshop/GW04B_PERFORMANCE.md). No further optimization gate before route liberation.
- First spatial candidate: source-coordinate crop for SVT style transfer only; retain strict full presentation-clock and signalled-model proof, actual planned output dimensions, no temporal effects. Grain synthesis operates on the final pixel grid; no claim of source grain realization restoration. Black bars, resize, combined spatial routes, LUT/color, HDR, NVENC and interpolation remain separate admission gates pending evidence.
