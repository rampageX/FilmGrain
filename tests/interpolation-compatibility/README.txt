FGS 插帧兼容性候选版（未发布）
独立复制已配置好的 v5.9.2 或上一轮 RIFE 测试目录。退出所有相关进程。
运行 START.cmd，输入独立测试目录与 YES。启动带提交后缀的 Classic/Compact EXE。
候选保留 363DE857 验收的精确 RIFE DLL；不要运行 RIFE 下载/修复。
测试：
1. 使用之前 RIFE 裁剪出错的 H.264 VFR MP4，分别选 NVEncC AI、MVUtensils、EchoFG 或 OccFGv3、FRUC Vulkan，预览起点 0，检查首帧、画面和音轨；另选非零起点做回归。
2. 用相同 VFR MP4 做 NVEncC AI 2x 或 60000/1001（29.97 源），检查出片时间、帧数、时序和音画同步；另用 CFR 测试。GPU 输出未由 CI 实机验证。
3. 编码中止一次，检查日志中的 cleanup warning、FGS 临时目录；正常结束再次检查。有效 RIFE 持久缓存及源文件不应消失。
4. OpenSVPFlow、MVUtensils 使用临时预览源时不写持久 BestSource 索引；正常源缓存行为不变。
文件：BUILD_INFO、CandidateHashes、MediaAudit.log。请提供 FGS 任务日志，若有故障附源媒体信息。
未实现：OpenSVPFlow 真 VFR 任意相位调度；EchoFG/OccFGv3 明确非 BT.709 SDR 转换；未放宽真实设备、像素格式限制。
