# SVP-P · OpenSVPFlow 运行环境便携化

基线：a779f290274eab17afebbc72daadb56e9bac7960。测试分支 test/opensvpflow-portable，未经授权不合并或发布。

- P01：核对现有安装、检测、生产及更新入口；R82 原生 VSScript 相对路径定位可避免 .venv 与绝对路径配置。
- P02：Windows 独立 Runtime 构建、中文及特殊字符迁移、BestSource 实际解码、SDR/HDR CPU 探测通过（CI 48472859528，c65e8810264f）。Python 3.14.10 x64 embeddable、R82、BestSource 21.0，官方 SHA256 固定。构建机 pip 只用于安装固定 wheel，发行运行环境不携带 pip；直接使用上游原生 vspipe.exe。
- P03：统一 FGS Runtime 定位、能力缓存及生产子进程隔离，保留旧环境供迁移（仅 Runtime 不存在时选择旧环境）；待双 UI 编译及契约 CI。
- P04：插件更新与依赖检测适配；Runtime 与 SVP DLL 成对更新逻辑分离，失败不静默降级。
- P05：Windows 发行打包、无网络和干净系统验证。核查 MSVC DLL 依赖、再分发许可及对应源码义务后才分发 Runtime。
- P06：T600/4080 集中验证 SDR、PQ、HLG、CPU10、GPU16 及现有正式编码和预览路线。

当前进入 P03，只接入运行环境选择与子进程启动；不修改插帧参数、现有 .venv 或正式发行布局。P04 更新与安装入口尚未适配便携 Runtime。
