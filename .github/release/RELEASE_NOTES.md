# Film Grain Studio v5.3.5

- RIFE AI 高级设置新增在线下载安装、离线安装、完整性校验及修复；缺失运行环境时可直接选择「现在安装」打开该界面。沿用已验收的 SM89 Worker 与锁定版本，仅下载必要的 TensorRT 文件，不捆绑运行库。
- 修复部分 AV1 素材无损截取时封装器移除 Temporal Delimiter 等非画面 OBU 导致关键帧匹配失败的问题；保留关键帧 PTS、编码数据完整性及 DTS 时间轴保护。
- Classic / Compact 双入口编译、Windows CI 与用户实机安装、弹窗及截取验收通过。T600/SM75 及 DirectML 仍未启用。
