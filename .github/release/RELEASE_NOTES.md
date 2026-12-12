# Film Grain Studio v5.3.1

- SDR → TrueHDR：HEVC／AV1 输出默认补充 MaxCLL 1000 nits、MaxFALL 300 nits（固定预设，非逐帧实测）。
- 不改变 TrueHDR 画质处理、Mastering Display 峰值设置或已有 HDR 保留路线。
- 用户 HEVC Main10 HDR10 实机 MediaInfo 确认两项元数据正确；Windows TrueHDR 命令及历史回归测试全部通过（CI 48981805946）。
- Classic / Compact 共用修改。RIFE Worker、依赖及硬件验收范围与 v5.3.0 相同。
