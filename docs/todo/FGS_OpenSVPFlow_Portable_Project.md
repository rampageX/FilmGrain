# SVP-P · OpenSVPFlow 运行环境便携化

基线：a779f290274eab17afebbc72daadb56e9bac7960。测试分支 test/opensvpflow-portable，未经授权不合并或发布。

- P01：核对现有安装、检测、生产及更新入口；R82 原生 VSScript 相对路径定位可避免 .venv 与绝对路径配置。
- P02：Windows 独立 Runtime 构建、中文及特殊字符迁移、BestSource 实际解码、SDR/HDR CPU 探测通过（CI 48472859528，c65e8810264f）。Python 3.14.10 x64 embeddable、R82、BestSource 21.0，官方 SHA256 固定。构建机 pip 只用于安装固定 wheel，发行运行环境不携带 pip；直接使用上游原生 vspipe.exe。
- P03：统一 Runtime 定位、能力缓存及子进程隔离；双 UI 编译、真实原生 VSPipe、迁移及 CPU 探测通过（CI 48474671246，68425e95068b）。
- P04：便携维护只离线校验 Runtime 清单与 CPU/GPU 探测；插件更新不调用 pip，仅成对更新 DLL，复用原回滚。旧 .venv 可继续维护，缺失 Runtime 不新建 .venv。两轮 CI 通过（48475232913，f75aa6b373a2），包括模拟插件更新失败后的真实文件回滚；GPU 探测结果模拟。
- P05a：已核实 wheel 发布来源与 SHA256；BestSource Windows wheel 静态链接 GPL FFmpeg，原始构建日志已过保留期。R82 也含浮动 HEAD 子项目。运行 PE 依赖及许可文件审计，见 [P05 发行准入](FGS_OpenSVPFlow_Distribution_Audit.md)。P05b：对应源码和依赖许可未闭合前不接入正式发行、不上传 Runtime 二进制。
- P06：T600 实机验收通过：SDR 正式编码，PQ/HLG CPU10/GPU16 预览编码，迁移后 PQ GPU16 正式编码（1499 帧、129.62 fps、双进程退出码 0、输出校验通过）。全部实际使用私有 Runtime，画质与播放人工验收通过。用户明确取消 RTX 4080 重复测试。

P05a 审计及 P05b CRT 本地部署 CI 48479505709 全绿。按用户决定：再分发准入独立列为后续 TODO，不阻塞技术开发和 P06。无 pip 的固定 wheel 本地构建、双 EXE 测试覆盖包 CI 48484321631 全绿，a1a6cc792e4d 已实机验收。正式分发尚未授权；未上传待审计的第三方 Runtime 二进制。

- P07：首次运行、离线校验、在线插件更新后能力刷新及文档已同步。完整离线 Stable ZIP 和维护专项 CI 48494577612 / 48494577474 全绿，T600 实机验收完成；仅剩对应源码及再分发准入，不再扩展功能。
