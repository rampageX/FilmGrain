Film Grain Studio - 使用说明
============================

当前产品版本：v5.10.0；构建 Stable。

颗粒菜单统一按胶片预设（推荐）、感光度 ISO、扫描颗粒文件、现成 Grain Table、Digital Grain、GPU Film Grain 排列，各路线只显示已支持项目。默认值及已保存预设/队列的选择不变。SVT 扫描颗粒位于第三；HEVC/H.264 软硬编码的扫描颗粒位于第一；AV1 NVENC 在原五种模式后新增扫描颗粒，支持 SDR/PQ/HLG、HDR→SDR、几何、LUT、调色、字幕、边框及兼容插帧/反交错混合编码，强度 1–100%；需要实际 AV1/Vulkan P010→CUDA 能力及有限时长。AV1 不重编码替换仍不提供扫描颗粒。新增高级 GPU 预览混合组合暂列待办。

SVT Film Preset / ISO / Grain Table 使用 grav1synth 0.2.2 的外部参数颗粒，内部 film-grain=0。支持AV1源；此路线关闭旧颗粒合成，使用软件解码，GPU滤镜仍按能力运行。颗粒OFF不主动移除源颗粒。
「自动」或「保持 HDR」下，AV1/HEVC NVENC、SVT 和 x265 支持 LUT 与高位深色彩纠正；逐行 10-bit 4:2:0 BT.2020/PQ HDR10 和 HLG 在「自动」下可使用 OpenSVPFlow GPU16 或 CPU10。隔行输入按 2x 场率反交错并跳过插帧器。请选择匹配源HDR输入/输出颜色域的LUT。调色窗口及LUT四档转换为SDR显示，不作HDR亮度校准。
NVENC AV1已接入HEVC HDR10源中已有MDCV/CLLI的写入；SVT/x265沿用各自既有静态信息传递。源缺失值不编造，调色后的峰值不重新测量。具体格式能力及限制见画面处理文档：https://github.com/rampageX/FilmGrain/blob/master/docs/FGS_Video_Processing.md
切换编码/软硬后端时颗粒区使用缓冲刷新；保存Resize立即更新Grain Table筛选和HDR提示。
像素颗粒直接调整各自原有强度，不再使用额外相对强度混合。

NVEncC AI 插帧的 HDR10(PQ)/HLG 10-bit 直通仅适用逐行 4:2:0 BT.2020 NCL TV 范围；使用包含上游 #811 与 #813 修复的最新 NVEncC64.exe，FGS 不再检测实验构建指纹，不为旧版保留兼容分支。PC HDR 或真正 12-bit/4:4:4 不走本 HDR VFG 路线。
运行：双击 FilmGrain_Studio.exe（Classic）或 FilmGrain_Studio_Compact.exe（Compact），或把视频拖到任一 EXE；两者共享配置及资源，主窗口位置及尺寸独立记忆，保留单实例互斥。启动只导入，不自动编码。
同路径视频被替换或 FFprobe 变化时，请重新选择视频完成探测；执行前检测到变化会停止，原有用户参数保留。
预览窗口提示输入变化时，请关闭窗口、重新选择视频后再打开。
颗粒区「高级预览调整」使用随包提供的 GpuAdvancedPreview/fgs_gpu_preview.exe 和运行 DLL；支持 SDR BT.709 的 AV1 预设／Grain Table、扫描 Grain Plate 及 3D LUT 的 GPU 单帧交互调整。点击应用才回传，「高级 GPU 实时预览」说明：https://github.com/rampageX/FilmGrain/blob/master/docs/FGS_Video_Processing.md#高级-gpu-实时预览独立窗口
颗粒工坊支持提取、导入、选段、循环、GPU 滑动对比和保存普通 AV1 Grain Table；提取工具位于 _GrainWorkshop，提取时右侧显示进度、耗时及预计完成时刻；提取临时目录遵从配置。详情见 docs/FGS_Grain.md。
RIFE AI · HDR 为可选 TensorRT 引擎，高级设置可选 9 个 FP16 模型（默认 4.6）。RTX 4080 / SM89 与 T600 / SM75 已完成代表性实机测试。在线下载安装、离线安装、校验和修复自动选择对应架构的 TensorRT 10.14.1.48；原始 AiFrameGenerator v1.0.2 portable ZIP 与 NVIDIA 运行库不随包分发。已安装环境通过校验即可复用；升级旧 Worker 时使用修复。特殊 GPU 滤镜另行配置已验证的 Special FFmpeg Master/Nightly；Stable FFmpeg 保持官方构建。T600 不支持 AV1 硬解/硬编，Direct 仍要求 CFR 与 1:1 SAR；其他 GPU 架构及任意 VFR 待验收。详见 dotnet/RifeWorker/RIFE_DISTRIBUTION.md。

Stable 为便携运行包；Source 为开发源码包，二者用途不同。
请保持运行包内程序、语言文件及资源的相对位置。首次运行按提示指定或安装 FFmpeg/FFprobe 与需要的依赖。
前处理提供滤波与缩放两页；Resize 使用 Vulkan/libplacebo Lanczos，支持常用分辨率、自定义宽高与保持显示比例，默认关闭。
OccFGv3 · HDR 位于 EchoFG 前面，独立运行库 _OccFGv3；共享切镜、双向运动及抗颗粒运动分析，自动选择分析尺度；推荐默认单向运动估计。EchoFG · HDR 位于 OccFGv3 · HDR 下方，是独立的 D3D11 GPU 插帧引擎，不依赖 VapourSynth/OpenSVPFlow。独立快捷及高级设置支持切镜阈值（默认 10）、分析缩放（默认 2）、单向/双向运动估计和抗颗粒运动分析（后两项默认保持单向、关闭）；实际生成帧通过预览编码查看，高级 GPU 预览仍显示源帧。输出文件名包含 _EchoFG<fps>。具体准入限制：https://github.com/rampageX/FilmGrain/blob/master/docs/FGS_Video_Processing.md#echofg--hdr
默认保持原帧率；无硬件 AV1 时主动选择 AV1 自动启用 CPU·SVT。
主编码家族选择 AV1、HEVC、H264；CPU 开关切换 SVT-AV1-Tritium、x265、x264；启用颗粒默认开启，可关闭后只做插帧、调色等处理。

AV1 不重编码模式仅添加/替换 Film Grain metadata，不重新编码视频；音频独立于容器选择，默认 MP4 转 AAC 256k，MKV 复制音轨。
符合条件的 MP4 静态表和内置预设自动使用 Fast；ISO 核对色彩后选择 Fast 或 compatibility。
MKV、动态外部颗粒表、复杂裁剪时间轴等保留 compatibility。这是处理路径，不是失败。
颗粒预览默认1:1居中，支持随机选点、时间轴及精确时间；各模式四档使用真实参数，生成提示统一为1/4至4/4及对应强度。图片预览缩放按偶数尺寸对齐。
Digital Grain步进0.01；扫描颗粒10%–100%十档；FGSIM提供Light/Normal/Medium/Heavy四档。
AV1内置预设、ISO、TBL提供10%–100%十档强度，默认100%；非100%显示性能提示。
LUT提供0/25/50/75/100%强度，0%关闭效果；普通3D LUT预先调整表强度，组合LUT保留混合并提示。
点击LUT小图可用实际视频帧生成四档对照，默认全图显示，支持随机选点、时间轴和精确时间。
LUT四档确认或调色窗口确定后，最后成功预览的原始视频帧作为主窗临时参考图，切换LUT或强度均沿用；取消或没有成功帧时不替换。主窗缩略图只展示LUT效果，关闭主窗口后清理。
预览默认跳过开头近黑帧，最多八张采样图；HDR 显示转换不改正式输出。

AV1 烘焙：输入列表旁“AV1 烘焙...”将已有 AV1 颗粒合成为像素，输出 H.264 或 HEVC / AAC。
支持 HEVC/H.264 NVENC 与 x265/x264 四种编码器，CQ/CRF、VBR、Preset 等设置按编码器显示；HDR10 可保留至 HEVC Main10/x265。可选实验性 NVDEC 逐文件硬解预检，8-bit AV1 转 HEVC NVENC Main10 使用 GPU NV12→P010 转换。源颗粒只合成一次，不运行主界面插帧、LUT 或字幕；广泛兼容优先 H.264。

文件队列：启动默认统一设置；勾选“独立配置”后，单选文件并用主界面和高级窗口编辑。切换文件自动保留设置，切回统一不删除已有独立配置。
开始后冻结本轮参数，按列表顺序执行；状态列显示等待、处理中、结束、失败、已取消或未执行，选中行自动跟随当前文件。
文件队列与独立配置仅在本次会话保留。

预览编码：勾选进度条前的“预览编码”，输入可编辑的 HH:MM:SS 起始时间（如 01:33:20）及持续秒数（默认 30）。
AV1/HEVC/x264/H.264 NVENC 先按关键帧无损裁剪，再按当前设置处理；实际起点和时长允许偏差。
预览开关、起始和持续为主窗口共用值，文件与模式切换时保持，只有主动编辑才改变。
输出名包含 _PREVIEW_，临时片段在完成/失败/取消后清理；不勾选则处理全片。
速度/质量旁的小箭头打开当前编码方式专用小窗；HDR、插帧、Cinematic Style 的箭头保留各自入口。
“色彩纠正”右键可切换“大界面”。

完整日志位于 Logs；失败时保留 Task 日志和参数。日志目录按钮右键可清理 FGS 日志。
用户配置 FilmGrain_Config.ini 使用时生成，正式包不含个人设置。
功能说明见 README.md；版本变化见 CHANGELOG.md。

Cinematic Style 高级入口打开独立可视化裁剪窗口，上下/左右分别对称调整。
左右非零时，上下0表示不裁上下；自动2.39:1清除手动值。裁剪改变尺寸，加黑边保留尺寸。
调色开启时主按钮为橙色并显示已启用；高级设置不再保留其它页。

四线画幅与可视化窗口共用几何计算；裁剪后的宽高用于自动码率和字幕画布，黑边保留原尺寸。
AV1/HEVC NVENC、SVT 和 x265 的 HDR 保留路线支持高位深调色与 LUT（含经典胶片）。高级 GPU 预览支持逐行或隔行 BT.2020 PQ／HLG。
逐行 HEVC HDR→SDR 合并转换与最终编码，省去 HDR 中间视频；符合 G06c 条件的 RTX 4080 Vulkan Hable/Spline/BT.2390 路线支持无 Plate、同尺寸及 GPU 缩放 Plate 双端直通。颗粒区显示实际尺寸和路线。HDR 快捷高级设置与主设置共享 HDR 输入处理策略。其它组合保留原路线。

高级-音频：音频可选跟随容器（默认）、智能保留、全部复制或全部转 AAC；AAC 可选接近源码率、128/160/192/256/320 kbps。
智能模式可把 AAC 128k 原样保留到 MP4；不兼容音轨按所选码率转 AAC。复制音轨忽略码率选项。
AV1/HEVC/H.264 NVENC 主输出分别提供 Multipass；HEVC/H.264 NVENC 分别提供 B 帧、B 参考与 Lookahead。
悬停控件查看 FGS 推荐值：Multipass 随速度/硬件能力选择；B=4、B 参考=middle、Lookahead 快速16/标准27/高动态32。
HEVC SFE 默认关闭，需要多 NVENC 引擎并通过独立预检；H.264 不支持 SFE。不支持的手动选项明确停止。
H.264 NVENC 输出 High 8-bit，HDR AUTO 转 SDR；不支持保留 HDR10。主流程不再附加 H.264 上传副本。

界面主题：状态栏太阳/月亮单击指定浅色或暗色，右键选择跟随系统／浅色／暗色，自动保存。首次无配置默认跟随系统，升级保留已有选择及其他个人参数。恢复其他参数默认值不改变主题；恢复主题默认请右键选择跟随系统。
主界面及相关应用子窗口、应用右键菜单统一主题，窗体使用 FGS 图标。视频画面、缩略图、颜色结果与导出内容保持原样。文件和目录选择、系统菜单采用 Windows 外观。应用内确认、信息、警告和错误提示统一暗色；400 逻辑像素宽，按钮居中，长内容可滚动和复制。

NVENC CQ：主界面勾选 CQ 模式，复用“自动”复选框显示推荐数值；也可直接填写 CQ。数值越低目标质量越高，码率和体积随内容变化。
高级页可分别设置 AV1 / HEVC / H.264 CQ 最高码率（默认 80 / 100 / 120 Mbps），可修改或关闭。VBR 与 CQ、各编码器及文件独立配置分别保留。
工具提示支持深浅主题与长文本换行。

底部显示 GPU、FFmpeg、NVENC 能力及 FRUC／SVP-GPU／特殊 SVT-AV1 组件状态；用分隔符区分，无分类标题，停留约半秒显示提示。不再显示或启动探测普通 x264／High10。选择不可用的 FRUC Vulkan 时显示简明原因并恢复原选项，完整检测信息保留在诊断日志。

预设：在独立配置所在行打开“预设管理”，右键选择五个快捷位置。统一模式保存/应用统一设置，独立模式只作用于选中文件。简单预设不覆盖未包含的高级参数；完整预设包含适用的高级处理配置。
个人预设与快捷绑定保存在 Presets\User；请保留并备份此目录。升级不覆盖用户修改。分享使用管理器导入/导出，资源缺失时按提示重新定位。

CPU：SVT/x265支持VBR与CRF，x264保留VBR及整片多遍。三者Grain调优可独立选择自动/开启/关闭。SVT调校方案主动切换填参考值，preset与RF仍可修改，底层参数只读。SVT与x265默认保留源HDR；已知不兼容处理按实际能力说明。具体静态信息支持范围：https://github.com/rampageX/FilmGrain/blob/master/docs/FGS_Video_Processing.md#nvenc-av1-静态-hdr-信息保留

旧版根目录 UserPresets 在首次使用预设时自动迁移到 Presets\User，预设ID与五个快捷绑定一起保留。新目录已有用户数据且旧目录非空时停止预设操作并列出两处路径，不自动覆盖或合并；旧目录损坏也会停止迁移并保留原件。

队列耗时与完成记录：
日志上方的全队列耗时包括准备、文件切换及收尾，结束/取消后保留；实时监控中的耗时属于当前文件。
列表下“队列完成后显示详细记录”默认关闭；勾选后正常结束或失败终止显示记录，主动取消不弹窗。
统一模式流程集中在末尾，独立模式逐项显示；包含输入/输出、状态、流程、完成时间、耗时、文件统计及成功输出大小。
记录窗口默认16:9、只读、无滚动条；滚轮/方向键/PageUp/PageDown 浏览，“复制记录”复制全文，Esc 关闭。
AV1 不重编码仅对当前已确认 AV1 的单选文件提供；不适用于 HEVC/H.264，且不会自动转换成普通重编码任务。
已知：完整路径悬停提示仍偶发不显示；极深目录及极长输出名称仍可能触及Windows路径限制。

混合显卡：所有主动创建的 Vulkan 处理设备统一跟随已检测的 NVIDIA 显卡名称，不假定设备0就是独显；任务日志记录请求设备，不增加重复硬件检测。

插帧高级设置：左列为 OpenSVPFlow 参数，右列分组显示 FRUC Vulkan 与 NVEncC AI；悬停控件或标题查看说明与限制。

HDR 与插帧快捷设置：快捷按钮仅打开当前功能的小窗；OpenSVPFlow 与 EchoFG 分别使用独立参数，OccFGv3 与 EchoFG 共享运动分析参数，FRUC Vulkan 与 NVEncC AI 分别设置，NVEncC FRUC 无独立高级参数。确定、取消及恢复默认仅作用于当前功能；完整高级设置仍保留。

普通 SDR HEVC NVENC 的兼容处理链默认使用 GPU Digital Grain：动态噪声、形态学整形、Cubic 缩小及亮度遮罩均在 GPU 合成，P010 直接经 Vulkan → CUDA 送入 NVENC。颗粒强度下方显示预计路线，实际以运行日志为准。PC/TV 与缺失色彩标签不构成额外准入限制；保留现有 8bit 中间处理与 Main10 输出策略。HDR、插帧、硬解、LUT／色彩纠正及其他尚未接入的处理链继续使用原算法。
