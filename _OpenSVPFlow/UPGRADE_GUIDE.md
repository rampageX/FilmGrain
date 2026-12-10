# OpenSVPFlow 便携运行环境与插件维护

## 使用与升级

完整便携 Stable 包解压即可使用 OpenSVPFlow。保留两个主 EXE、
`_OpenSVPFlow/Runtime`、两只 .vpy 和 Plugins 的相对目录位置。
Runtime 自带 Python 3.14.10、VapourSynth R82、BestSource 21.0、VSPipe
及所需本地 VC Runtime，无需联网初始化或安装前置组件。
首次运行设置只提供离线校验，不需要配置系统 Python。

建议新版本解压至独立目录，按需迁移个人配置及预设。不要迁移旧
.venv 或旧 _UserConfig，不要混装不同版本 EXE、脚本或 DLL。
保留旧目录可用于回退。旧版 .venv 安装仍可使用原维护路径，
但便携 Runtime 存在时不会回退到旧环境。

## 插件检查更新

高级 → 插帧 → 检查更新：显示本地及远程插件版本，确认后下载匹配
Windows DLL 对，校验资产和 ZIP，暂存执行 SDR CPU/GPU、HDR CPU10/GPU16
四项自检，再备份原 DLL 与版本标记、替换、复检。
失败或取消时恢复原配对；回滚不完整时日志列出备份位置。
便携 Runtime 固定不变，不执行 pip，不更新 Python/VapourSynth/BestSource。
成功后自动刷新 SVP 能力，无需重启。

随包插件仍为实测配对 nightly-20261123-badc0debd33f；
SHA256 见 Plugins/BUNDLED_DLL_SHA256.txt。在线更新后哈希可正常变化。

## 离线校验与恢复

高级 → 插帧 → 校验运行环境：检查 Runtime/runtime.json 中的 SHA256，
验证 VSPipe 启动及 SDR CPU/GPU、HDR CPU10/GPU16。
此操作不联网、不重建环境。若 Runtime 或脚本缺失或损坏，
关闭 FGS 后从对应完整发行包恢复，不从系统复制 Python/VS 文件。
插件问题可从对应 _PluginBackup/UpdateNET_* 备份恢复成对 DLL 与版本标记。

在 FGS 根目录 PowerShell 中核验实际版本：

```powershell
& '.\_OpenSVPFlow\Runtime\Lib\site-packages\vapoursynth\vspipe.exe' --version
Get-Content -LiteralPath '.\_OpenSVPFlow\Runtime\runtime.json' -Raw
Get-Content -LiteralPath '.\_OpenSVPFlow\Plugins\open-svpflow-version.txt'
```

编码日志中的 producer 路径应指向 Runtime 下的原生 VSPipe；
GPU16 实际渲染标记为 P16-GPU/P10-output，CPU10 为 CPU10-output。
能力检测及 HDR 路线准入沿用现有实现。旧 .venv 的安装与 pip 维护
仅适用于已有旧环境，不属于便携模式。

源码工作区尚未构建 Runtime 时，可用 Prepare_Runtime.ps1 构建测试环境；
该脚本在构建时联网，不是正式包用户的初始化步骤。
