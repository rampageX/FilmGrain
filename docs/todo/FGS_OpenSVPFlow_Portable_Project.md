# SVP-P · OpenSVPFlow 运行环境便携化

基线：a779f290274eab17afebbc72daadb56e9bac7960。测试分支 test/opensvpflow-portable，未经授权不合并或发布。

- P01：核对现有安装、检测、生产及更新入口；R82 原生 VSScript 相对路径定位可避免 .venv 与绝对路径配置。
- P02：Windows 独立 Runtime 构建和迁移验证已提交，待 CI。Python 3.14.10 x64 embeddable、R82、BestSource 21.0，官方 SHA256 固定。构建机 pip 只用于安装固定 wheel，发行运行环境不携带 pip；直接使用上游原生 vspipe.exe。
- P03：统一 FGS Runtime 定位和子进程隔离；先不改算法及已验收参数，保留旧环境供迁移。
- P04：插件更新与依赖检测适配；Runtime 与 SVP DLL 成对更新逻辑分离，失败不静默降级。
- P05：Windows 发行打包、无网络和干净系统验证。核查 MSVC DLL 依赖、再分发许可及对应源码义务后才分发 Runtime。
- P06：T600/4080 集中验证 SDR、PQ、HLG、CPU10、GPU16 及现有正式编码和预览路线。

当前仅 P02 隔离实验，不修改 FGS 编码核心、现有 .venv 或正式发行布局。
