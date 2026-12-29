# Film Grain Studio v5.8.1

## English

- Hardened the common two- and three-process binary streaming executor: suppress the redirected-stdin UTF-8 BOM before process startup and close the binary streams directly, preserving streamed bytes.
- Monitor every process and copy operation concurrently. Upstream or downstream errors terminate the remaining processes and report the failing stage and exit status instead of waiting indefinitely. Existing encoding and interpolation algorithms are unchanged.
- Aligned missing or unspecified SDR preview matrix handling with the existing BT.709 default; retain explicitly tagged BT.601 (PAL/NTSC), without inferring the missing matrix from SD dimensions.
- Maintainer accepted CDA40FA7; Windows candidate CI 52442657036 passed both editions, byte-exact pipe fixtures, decoder/producer/encoder failure injection, SD color-matrix checks and native Deblock regression tests.

## 简体中文

- 加固共用的双进程及三进程二进制管道执行核心：在进程启动前消除重定向标准输入的 UTF-8 BOM，并直接关闭二进制流，保持传输字节完整。
- 同时监控各进程与管道复制操作；上下游失败时停止剩余进程，报告故障环节及退出状态，避免无限等待。现有编码及插帧算法不变。
- SDR 预览缺失或未指定的矩阵统一采用现有 BT.709 默认规则，保留明确标注的 BT.601（PAL/NTSC），不依据 SD 分辨率猜测缺失矩阵。
- 维护者验收 CDA40FA7；Windows 候选 CI 52442657036 通过双界面、字节完整性、解码器／生产者／编码器故障注入、SD 色彩矩阵及原生 Deblock 回归测试。
