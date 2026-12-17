# Film Grain Studio v5.5.2

- 支持受验证的普通 SDR 单输入 MP4 编码图中原样复制单个 PNG/MJPEG 内嵌封面：X264、H.264/HEVC NVENC 非隔行直接图及 AV1 NVENC 已支持的直接封装图。主视频编码参数、音轨、章节及原有时间轴策略不变。
- 直接 FFmpeg 阶段识别指定 H.264/HEVC NAL 损伤诊断；成功退出仍明确显示完成警告、保留成品，非零退出及原有失败清理/保留策略不变。不进行 NAL 码流修复。
- RTX 4080 封面 A/B 44 次编码通过，16/16 封面包哈希原样保留，22/22 主视频压缩包哈希及时间戳一致；六个 NAL 实机警告用例通过。Classic/Compact Windows CI 50035178331 全绿。
- PTS/DTS 单调保护、NVDEC 缓冲、AV1 IVF 时钟、其他特殊数据轨及无损 remux 暂不修改，详见专项 TODO。
