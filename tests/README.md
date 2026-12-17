# FGS developer tests

This directory contains reusable regression code, not runtime dependencies. Keep build-time regression helpers in their existing dotnet/BuildTools location. EchoFG regression remains available through its manual Windows workflow; TrueHDR and the master merge/release workflows retain their dependencies.

- route_liberation/: shared Route Benchmark, actual production-core adapters, media/packet verification and Python regression tests.
- echofg_e8/, echofg_e9/, echofg_e10/: current EchoFG contracts, parsers and latest targeted acceptance entry points.
- truehdr/, r05/, r08/, expand-canvas/, archive/: retained independent regression checks, including those referenced by current CI.

Use _Tests_Local/ (gitignored) for temporary test launchers, delivery archives and local Results directories. After acceptance, remove one-shot test assets and retired workflows from master; the historical sources remain available from the applicable release tags/commits. Never ignore the tracked reusable test suite or release build dependencies.

## 实机验收与测试包

- 优先复用实际生产入口、共享 Route Benchmark 和现有素材。只按直接影响测试结论的属性筛选素材，信号解释沿用生产规则。优先使用已有短片，只有当尺寸、性能、时间轴或尾帧需要时才增加分辨率或时长。必须准备副本时，核验关键媒体属性及时间轴，保护原始文件。
- 每组先跑一个代表性用例，核对实际路线、退出码与相关媒体指标。首例通过后扩组，失败只暂停有依赖的用例。GPU 和重 CPU 编码串行，独立的轻量检查可有限并发。T600 只承担有独立验证价值的用例，避免两台机器重复跑整套矩阵。
- 仅确需主观验收时自动打开对应真实成品，显示用例及输出路径。只有实际确认后的用例记视觉 PASS。测试器自身故障优先离线补验，避免重跑已通过的编码。复用验收结果前核对源码／EXE、测试方案、依赖、机器和素材指纹。
- 工具和素材按显式参数、有效的路径记忆、测试环境默认位置依次查找。缺少必需文件时才提示选择，验证后按用途持久化。Stable 和 Master 分开记录，各用同目录 ffprobe。机器路径和固定 A/B 素材由测试工具或专项记录维护。
- 测试器隔离输出并自动收集实际命令、媒体证据、退出码和诊断。成功后先记成品路径及 SHA256，再执行后置验收，后置检查失败时保留已成功成品。集中回传一个 Results ZIP。
- Windows CI 保存对应的完整源码和 EXE。窗口内首次实机交付附完整源码、主 EXE、测试器、必要依赖和 CI 证明。后续生产修改提供主 EXE 及对应验证材料，仅测试器有改动时提供变化文件。合并前清理临时测试启动器和专用 CI，保留仍由构建或 CI 引用的测试。

- 每次独立实机测试 ZIP 使用带随机后缀的独立顶层目录，根目录只放一个 `START.cmd` 入口；工具脚本置于子目录。不得覆盖或混用历史测试目录。包应自包含必要运行库；若必须依赖历史素材或报告，自动寻找并校验，找不到才提示选择，交付前明确告知。入口校验版本和运行库哈希，报告 ZIP 完整性校验通过后再使用正式文件名并打开报告所在目录。

- `echofg_egm06/`：保留四组合 Native 入口探测与定向生产执行 adapter；不依赖已归档的一次性研究目录。真实 GPU 测试需独立素材与 NVIDIA 设备，CI self-test 不视为 GPU 验收。

- `media_compatibility/`：媒体兼容性专项短样本生成与实际 X264 生产准备/执行 adapter；Windows CI 双入口、封面/附件/章节/字幕、帧和时钟、指定 NAL 警告及失败保留/队列验证。CPU 通过不能替代真实 NVIDIA GPU 验收。新增真实字体、三小时稀疏章节、RTP Hint/未知数据轨的 master/候选 A/B；`Run_Bundle.ps1` 与 `Run_GpuSuite.ps1` 生成实机短样本诊断记录，未复现/未运行不等于通过，详见专项 TODO（CI 50004750018）。
