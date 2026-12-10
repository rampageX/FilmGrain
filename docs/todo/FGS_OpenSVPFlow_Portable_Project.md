# SVP-P · OpenSVPFlow 运行环境便携化

基线：a779f290274eab17afebbc72daadb56e9bac7960。测试分支 test/opensvpflow-portable，未经授权不合并或发布。

- P01：核对现有安装、检测、生产及更新入口；R82 原生 VSScript 相对路径定位可避免 .venv 与绝对路径配置。
- P02：Windows 独立 Runtime 构建、中文及特殊字符迁移、BestSource 实际解码、SDR/HDR CPU 探测通过（CI 48472859528，c65e8810264f）。Python 3.14.10 x64 embeddable、R82、BestSource 21.0，官方 SHA256 固定。构建机 pip 只用于安装固定 wheel，发行运行环境不携带 pip；直接使用上游原生 vspipe.exe。
- P03：统一 Runtime 定位、能力缓存及子进程隔离；双 UI 编译、真实原生 VSPipe、迁移及 CPU 探测通过（CI 48474671246，68425e95068b）。
- P04：便携维护只离线校验 Runtime 清单与 CPU/GPU 探测；插件更新不调用 pip，仅成对更新 DLL，复用原回滚。旧 .venv 可继续维护，缺失 Runtime 不新建 .venv。待 Windows CI。
- P05：Windows 发行打包、无网络和干净系统验证。核查 MSVC DLL 依赖、再分发许可及对应源码义务后才分发 Runtime。
- P06：T600/4080 集中验证 SDR、PQ、HLG、CPU10、GPU16 及现有正式编码和预览路线。

当前进入 P04；不修改插帧参数、既有 .venv 或正式发行布局。P05 尚需核验再分发许可、MSVC 依赖及完整 Stable 打包。
