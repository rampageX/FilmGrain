# OpenSVPFlow 便携化测试

这是双 EXE 测试覆盖包，不是正式发行包。先复制当前完整 FGS 到独立测试目录，退出所有 FGS 实例，再将本包解压覆盖测试副本。保留原 FGS、原 .venv 和原插件；使用同一组已验证 SVP DLL。

双击 START.cmd。首次从 python.org / PyPI 下载固定 SHA256 的 Python embedded 3.14.10、VapourSynth R82、BestSource 21.0 并在 _OpenSVPFlow/Runtime 中生成私有环境。不安装系统 Python 或 Build Tools，不执行 pip，不修改 PATH／注册表。首次需要网络；完成后编码离线运行。测试包不含待审计的第三方 Runtime 二进制。本机测试暂复用已存在的 Microsoft x64 VC Runtime；CI 另验证应用本地 CRT 三件套。若 VSPipe 启动失败，保留错误，不降级或安装系统组件。

先用原有短 SDR 样本选择 OpenSVPFlow，预览编码和完整编码各一次，检查实际 producer 日志路径包含 _OpenSVPFlow/Runtime。然后使用现有 PQ / HLG 样本，CPU10 / GPU16 各选一次，检查画面、输出 FPS、色彩标签、声画同步。T600 先试短样本；4080 后续对比原版。把整份测试副本搬到另一目录，旧位置不存在后再启动并重复短片。原 .venv 不需删除；如果想验证彻底无旧环境，可在测试副本内关闭 FGS 后改名备份。

失败请保留完整任务日志、硬件检测结果和 COMMIT.txt。正式发布另行授权。
