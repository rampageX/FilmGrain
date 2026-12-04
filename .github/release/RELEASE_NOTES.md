# Film Grain Studio v5.2.03

- 插帧菜单将 EchoFG · HDR 移至 OpenSVPFlow · HDR 下方，保留原有预设编号及兼容映射。
- 修正 EchoFG HDR 路线、任务状态及时间轴日志中的 OpenSVPFlow 残留显示；补充切镜保护阈值和帧合成分析缩放的悬停说明。
- 新增 `experiments/EchoFG/build_ucrt64.sh`：使用 MSYS2 UCRT64 GCC 独立编译 `_EchoFG`，不需要 Visual Studio/ATL；保留正式 Windows MSVC 打包方式。两个原生 EXE、25 个 Shader、许可证和 SHA256 清单自动验证。
- Git Bash 脚本强制 LF 检出，避免 Windows CRLF 造成 `set -o pipefail` 失败；本地生成的 EchoFG 运行库及临时构建目录不进入 Git。
- 用户确认 X8R3 菜单、日志及 GPU 编码验收通过，本机 UCRT64 编译及自检通过。Windows CI 47379715586 和 47383272065 的 MSVC、GCC、生产契约与打包演练均通过；MSVC/GCC 的 25 个 Shader SHA256 一致。
- AV1 Grain Plate 与额外几何、插帧、调色、字幕等组合的现有准入限制不变；本轮发现的限制集中列入路线解放后续任务。
