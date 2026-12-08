# Film Grain Studio v5.2.12

- 新增颗粒工坊（Grain Workshop）：从视频提取或导入标准 TBL，支持场景检测、独立分析与预览时间、完整表保存、动态循环和单一模型风格移植；强度一次性写入普通可复用颗粒表，可保存到 Workshop 图库或应用于当前 AV1 任务。
- GPU 实时原图／颗粒预览提供并排、仅颗粒、仅原图及滑动对比，默认滑动对比；支持 1:1 平移、随机时间、自动刷新、窗口位置和尺寸记忆。隔行素材先用 BWDIF 单帧率反交错，保留分析时间轴；主编码反交错策略不变。
- Classic / Compact 共用工坊及编码核心，Grain Table 下拉列表悬停显示完整路径。Stable 自带固定 SvtFgEssential、SvtScdEssential 分析器及对应源码、完整许可和 SHA256 清单，不依赖测试工具目录。
- 通过真实 CFR/VFR、TFF/BFF、大表、双界面及 AV1 编码回归；用户确认 1080p AV1 NVENC 动态颗粒移植和 MKV 封装成功。普通 SVT Random Access 动态表不承诺逐帧精确还原，参考帧感知写入器保留研究，不作为正式依赖。
