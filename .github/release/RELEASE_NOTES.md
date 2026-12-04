# Film Grain Studio v5.2.02

- 独立 EchoFG HDR 插帧引擎，复用正式 Y4M 编码链，独立高级/快捷设置与预设；输出 `_EchoFG<fps>`，不依赖 OpenSVPFlow。
- 修正插帧旁路及格式提示中的引擎名称，明确高级预览仅渲染源帧，实际生成帧通过预览编码观察。
- Windows CI 与正式打包复用 EchoFG 原生构建脚本，验证两个 EXE、25 个 Shader、MIT 许可证及 SHA256 清单。
- E9 的两条 HLG 路线及 E10 的 4K SDR/H.264、PC/P12 PQ/HEVC、GUI PQ/AV1 实际预览编码通过实机及人工画质验收。修正 E10 测试器对 AV1 HDR 封装第二个生产者的误判；独立 PQ/AV1 批处理用例本身未执行，不重复要求实机。
- E10b 修复 SDR Y4M 消费端 BT.709 色彩信号传递；实机 4K H.264 NVENC、CUDA/NV12、192→383 帧、BT.709 三项及 TV Range、PTS/音频包校验全部 PASS。新旧解码像素 SHA256 完全一致，保留 E10 人工画质验收。验收源码 `8dcbf2a5d4028affe0df7506f105323825509e25`，Windows CI `47367641209`（验证及正式打包演练均 PASS），原生运行库沿用 E10 `feba243949023fadac68441dc886c0aef944348b`；实机结果 `Results_EchoFG_E10b_6f7906c7.zip`。
