# 安装、配置与工作流

[English](FGS_Usage_and_Setup.md) · 简体中文

运行包、依赖、预设、任务队列、诊断和源码构建的参考。

[项目首页](../README.zh-CN.md) · [版本记录](../CHANGELOG.zh-CN.md)

## 下载与包的区别

从 [Releases](https://github.com/rampageX/FilmGrain/releases) 下载 `FilmGrain_Studio_v版本_Stable.zip`，解压后启动根目录的 EXE，首次运行按提示指定或安装依赖。下载文件的 SHA256 以 GitHub Release 提供的校验信息为准。

Stable 不附带开发源码、Legacy 历史实现或项目截图，也不预装完整外部依赖环境；但已随包提供 `GpuAdvancedPreview/fgs_gpu_preview.exe` 及其 UCRT64 运行 DLL，无须用户安装 MSYS2。请将开发目录和日常运行副本分开；升级运行副本时保留个人配置及已安装依赖。

维护者执行 `release.bat 版本号` 后，当前开发目录会生成 Stable、Source 及各自 SHA256。Source 包含源码、构建与发布工具、项目图片及运行资源，不含编译后的 EXE；维护者可通过 Windows runner 的临时 Release_and_Source 整合包取得与正式版匹配的完整源码。Source 不单独上传到 Release 页面。GitHub 自带的 Source code 下载入口仍指向版本 Tag。

Source 与 Stable 来自同一次已提交源码归档，`SOURCE_BUILD_INFO.txt` 记录源码 commit 和对应运行 EXE 的 SHA256。当前磁盘状态的 `Working_Source_日期时间.zip` 用于开发交接，按导出规则包含未提交修改和新文件，不会自动上传为 Release 附件。

## 快速开始

### 首次运行与依赖准备

首次启动 .NET 图形界面时会检查已配置的 FFmpeg / ffprobe 与 grav1synth 路径，按需打开“首次运行设置”。FFmpeg 和 ffprobe 是主编码必需工具；grav1synth 用于 AV1 Film Grain。可以指定已有程序，也可以在 FGS 副本中下载：FFmpeg 采用 gyan.dev 的 Full 构建，grav1synth 使用 [Windows 修订版发布包](https://github.com/rampageX/grav1synth/releases/latest) 的完整文件目录。新工具默认安装在 FGS 根目录的 `_Dependencies` 下。发现系统 PATH 中的 FFmpeg 时，由用户决定是否使用。

OpenSVPFlow 是可选的插帧功能，目标帧率默认 60，可使用支持的绝对帧率或倍率，需要 Python 3.12+、VapourSynth 和插件。安装时默认使用 FGS 内的 Python，只有勾选“使用系统 Python”才尝试系统现有安装；插帧的虚拟环境位于 `_OpenSVPFlow\.venv`，VapourSynth 的 Python 路径配置保存在 `_OpenSVPFlow\_UserConfig`。启用插帧但环境缺失时，.NET 界面会提示打开设置。Grain Plate 与 LUT 是自备素材目录，无须在首次运行时安装；“配置”中的两个 `[?]` 分别指向项目首页对应入口，说明分别见 [扫描 Grain Plate](FGS_Grain.zh-CN.md#hevc真实扫描-grain-plate) 和 [LUT Gallery](FGS_Video_Processing.zh-CN.md#lut-gallery-与-film-look) 章节。

下载与更新使用统一的网络代理设置，可选择系统代理、自定义 HTTP 代理或直连。首次运行安装由 .NET 直接完成，保留下载验证、私有 Python 环境与现有插件保护；`--setup-test=missing` 只模拟首次扫描缺失，使用独立临时配置，可测试指定路径和界面流程，不会在该模式执行安装。常规启动继续使用根目录 `FilmGrain_Config.ini`；已完成设置后仍会快速检查核心工具路径，路径失效会重新提示，耗时硬件能力检测复用有效缓存，普通主EXE替换不使缓存失效；显卡／驱动、工具及DLL／插件、相关检测规则或配置改变时仍按对应范围刷新，手动强制检测保留。检测规则更新成功写回缓存后不重复执行；请不要为升级主动清除硬件缓存。.NET只执行当前原生实现，不支持的组合、输入错误、探测未就绪、依赖不足和准备异常均说明实际原因并停止。

### GUI 图形界面

启动根目录的 `FilmGrain_Studio.exe`（Classic）或 `FilmGrain_Studio_Compact.exe`（Compact）。两者共享配置与资源，主窗口位置及大小独立记忆。

支持将一个或多个视频拖到 EXE，或通过快捷方式 / 命令行传入文件；相对路径按启动工作目录解析，重复输入保留首个位置。启动只导入列表，不自动编码。请保持完整应用目录，不要只复制 EXE。

源码包本地构建后，`dotnet\build\FilmGrain_Studio_NET_Preview.exe` 与根目录 Classic EXE 内容一致。Stable ZIP 提供根目录的 Classic 与 Compact 两个入口。

启动重复 GUI 时提示切换到现有窗口。同一 Windows 会话中的根 EXE、兼容 EXE 和不同目录副本共用单实例限制，内部检测子进程不受影响。

基本流程：

1. 添加或拖入一个或多个视频。
2. 编码家族选择 AV1、HEVC 或 H264；勾选 CPU 使用 SVT-AV1-Tritium、x265 或 x264；颗粒方式在下方独立选择。
3. 按需勾选或关闭“启用颗粒”，设置输出容器、码率、输出帧率和反交错方式。
4. 按需启用 Cinematic Style、LUT、字幕、OpenSVPFlow / FRUC Vulkan、HDR 处理等功能。
5. 点击“开始编码”。右键“开始编码”或打开「高级 → 其它」可设置“MP4 网页播放优化 (faststart)”：默认关闭，全局记忆；启用时仅为 MP4 成品添加 `-movflags +faststart`，方便网页渐进式播放，但大文件会增加封装读写时间。MKV 不受影响。
6. 在任务区查看当前阶段、进度、`fps`、`speed`、`ETA` 与完整日志；Task Log 会单独保存，便于定位单次任务问题。

文件列表的长文件名按实际列宽在中间显示 `...`，保留开头和更多末尾文字，便于辨认版本号及扩展名；加宽窗口／列时自动显示更多内容。完整名称、排序依据和完整路径保持，悬停仍使用原完整路径提示。

GUI 输出默认保存在源视频所在目录，也可以在右上角“配置”中选择统一的自定义输出目录；已有同名输出时会跳过，不直接覆盖。

日志窗口聚焦阶段、结果、警告与失败原因；成功硬件探测的长段 FFmpeg 诊断、参数转储和逐行进度不再刷屏。原始内容继续写入完整 Session / Task 日志文件，任务状态区仍显示进度、fps、speed 和 ETA；未知诊断不会被一律隐藏。

FGS 运行日志保存在根目录 `Logs`。主界面的“日志目录”按钮左键用于打开该目录，右键可清理 FGS 自己生成的 `FGS_*.log`；不会删除 `Logs` 目录或其中的其他文件。配置中的“日志条目限制”控制自动保留数量，默认 `100`，可设置 `0–10000`，其中 `0` 表示不限制；创建新的 Session / Task 日志时会自动清理超出上限的旧日志。

完整 Session 日志保留版本、完整日志路径和显卡名称；能力状态与失败原因仍通过原能力区及完整日志查看。FRUC 启动检测详情写入完整 Session 日志；实际状态与失败原因在插帧下拉框及状态栏 tooltip 查看。阶段显示与总耗时保留在日志工具栏，四个日志按钮独立显示。

高级设置各页的“恢复默认”位于确定左侧，只恢复当前页、确定后保存；插帧说明使用控件/标签tooltip，插件更新按钮仅在插帧页显示。

### 预览编码：先处理一小段

主界面底部、进度条前提供“预览编码”复选框。勾选后设置：

| 项目 | 输入 | 默认值 |
| --- | --- | --- |
| 起始 | 可编辑的 `HH:MM:SS`，例如 `01:33:20` | `00:00:00` |
| 持续 | 正整数秒，范围 1–86400 | `30` 秒 |

再点击原有“开始编码”按钮。AV1、HEVC、x264、H.264 NVENC 先共用关键帧 stream-copy 裁剪，再运行当前所选处理。开始时间不是固定值；实际片段起点和持续时间允许因关键帧、封装索引与时间戳产生偏差，不以重新编码或精确帧裁剪强行补齐。

输出名含 `_PREVIEW_HHMMSS_Ns`，其中 `Ns` 表示请求的秒数，不保证最终时长精确相等。输出位置沿用当前配置。临时裁剪片段在成功、失败或取消后清理；不勾选时继续处理全片。参数只保留在当前窗口中，不写入正式预设。多文件队列对各文件使用同一时间设置，超出任一输入时长会阻止准备。

外挂字幕根据实际复制的首个视频包校准时间偏移，内嵌字幕随源流裁剪。该功能用于检验当前处理效果，与颗粒对照、调色实时预览是不同入口。

### 高级设置快捷入口

| 主界面位置 | 点击箭头后打开 |
| --- | --- |
| HDR 输入的处理流程信息 | 独立 HDR 设置小窗 |
| AV1 / HEVC / H264 速度与质量 | 当前编码方式的独立高级小窗，仅显示当前 NVENC 或 CPU 设置 |
| 插帧 | 当前插帧方式的小窗；OpenSVP 两种模式共用参数，NVEncC FRUC 提示无独立高级参数 |
| 已启用的影院样式 | 打开按原版 2.39:1 加黑边设置的可视化裁剪窗口 |

“LUT 工坊”按钮右键可切换“大界面”；重新打开工坊窗口时生效。

### 预设配置系统

旧版 v1 预设缺少后来新增的 NVEncC AI 质量字段时，读取副本按 medium 补齐，不改写原文件；已有质量值保留。

在“独立配置”所在行选择预设可立即应用；“预设管理”左键打开管理器，右键选择五个快捷预设。管理器浏览列表不会修改当前配置，点击“应用”才生效。统一模式作用于统一设置；独立模式作用于明确选中的文件；支持 Shift 连选、Ctrl 加选后批量应用同一预设。

- **简单预设**：主界面处理流程、HDR/音频策略、裁剪数值、调色及字幕样式；不包含编码与插帧的高级调优。未包含的高级参数保持当前设置，因此不同高级设置可能得到不同输出。
- **完整预设**：增加高级编码、CQ 上限、插帧调优、色调映射等配置；不包含工具路径、资源库根目录、输出/临时目录、机器能力、界面偏好或预览编码范围。
- 支持新建、更新保存、另存为、重命名/说明、删除、导入/导出和五个快捷绑定。绑定使用稳定 ID，重命名后继续有效。
- 统一模式可从管理器或队列右键保存当前统一配置，无须启用独立配置；独立模式则保存明确选中文件的配置。
- 独立模式下，单选文件右键可复制完整处理配置，再用 Shift／Ctrl 多选目标文件批量粘贴。菜单显示目标数量，管理器列出目标文件；保存／更新预设仍要求单选来源。简单预设分别保留每个目标未包含的高级参数；整批校验通过后才修改配置。字幕具体文件/轨道属于目标视频，不跨视频复制。预设字幕策略保存“关闭”“自动匹配”，或对指定字幕使用“保留目标绑定”，并保存样式。
- LUT、颗粒表和扫描颗粒保存相对资源库引用；库外资源显式使用外部文件引用。缺失时指出具体资源并允许重新定位；重新定位后可从当前配置更新保存预设。
- `Presets/Initial` 仅存放五份随附初始方案；个人预设保存在程序目录的 `Presets\User/*.fgspreset.json`，五个快捷绑定保存在 `Presets\User/quick.json`。分享请使用管理器导出，不必复制整份 INI。请自行备份 `Presets\User`。
- 详情仅展示当前编码器和当前算法的生效参数；关闭项只显示“关闭”，备用设置仍保存在预设中。资源缺失或兼容性问题单独提示。
- 初始方案首次复制到本机预设目录；之后升级不覆盖用户修改或删除。完整说明与参数在管理器右侧详情框查看；快捷菜单与主界面选择器的悬停提示仅显示主要流程和必要问题。管理器列表不显示重复悬停提示。

### .NET 执行范围与多文件队列

AV1、HEVC、x264、H.264 NVENC 共用 .NET 串行队列。每个输入分别探测、准备并判断 Native 支持范围，再按冻结的任务参数执行；不会把上一项的预处理状态沿用到下一项。队列显示当前文件编号、实际阶段、进度与最终结果。失败或取消停止后续项，保留已成功输出；取消期间不会继续把进度更新为成功。

共享预处理按实际路线处理 FRUC、OpenSVPFlow、HDR 转 SDR、时间轴与工作文件；最终封装和验证继续保留各编码器的职责。日志显示实际原生执行阶段。只有最终验证完成后才显示成功。

四线共用的辅助功能包括硬件能力检测、LUT 图库与预览、参考图及索引同步、Grain Plate MOV 扫描、首次运行依赖安装、OpenSVPFlow 插件更新，以及 FGSIM 纹理 / hook 准备。这些入口由 .NET 原生实现执行。

Native 按当前处理组合选择 HDR 保留或 SDR 转换。隔行 HDR/HLG 通过 BWDIF CUDA、BWDIF Vulkan、W3FDIF 的已测试路线直通；隔行启用任一插帧器时，自动跳过插帧并按所选反交错算法输出 2x 场率。逐行 10-bit BT.2020/PQ 的 OpenSVPFlow 高位深路线已验证；HLG 使用相同高位深采样路径，用户已反馈更新 DLL 后 GPU16 与 CPU10 两条路线通过实测（其它格式仍需逐项验证）。H.264/x264、CPU FGSIM、仅支持 SDR 的 NVEncC 插帧或不兼容的 SVP 格式在 AUTO 下转 SDR；显式选择「保持 HDR」时拒绝不兼容组合，提示具体原因，不改变输出策略。硬件/依赖缺失及其它真正的准备失败仍明确报错，不尝试 BAT。

AV1 不重编码添加／替换颗粒仅对已确认 AV1 的单文件开放；独立配置时按当前单选文件判断，HEVC／H.264、媒体信息未就绪、无选择或多选时不提供该选项。现有不适用的队列请求在启动前停止并提示，不把它当作普通重编码执行。

AV1 不重编码添加 / 替换颗粒由 .NET 执行独立的视频 stream-copy 工作流。Legacy GUI、CLI 保留在源码包的 Legacy 目录，与根 EXE 独立，不进入 Stable 运行包。Source 包提供 `dotnet\` C# 源码及 `build_NET_Preview.bat`；Windows 构建会同时更新两处 EXE。运行资源和实际算法依赖应保持原位置。

### 队列耗时与完成记录

任务日志上方显示全队列耗时，包含点击开始后的准备、文件间切换及收尾，切换文件不归零；结束或取消后保留，下一次开始重新计时。实时编码面板中的耗时属于当前文件；任务日志另外记录末项耗时与全队列总耗时。

文件列表下方的 **队列完成后显示详细记录** 默认关闭，按本次点击开始时的勾选状态生效。勾选后，正常结束或失败终止时显示独立记录窗口，主动取消不弹窗。记录包含各项输入与输出、状态、处理项目、实际执行阶段、完成时间和单项耗时，并汇总全队列总耗时、成功／失败／取消／未执行数量及成功输出总大小；未完成的输出只标为目标，不当作成功文件。

统一模式的流程集中显示在记录末尾；相同流程合并，因素材而异的流程注明适用队列序号。独立模式每项显示自己的流程。处理项目来自任务设置，执行阶段按实际运行顺序记录。

窗口默认 16:9，随主题显示，只读且无滚动条；可用滚轮、方向键及 Page Up／Page Down 浏览。底部居中的“复制记录”复制全文，“关闭”或 Esc 关闭；也可 Ctrl+A／Ctrl+C 复制。窗口内容固定为本次任务，不随后续设置修改。

文件列表的完整路径悬停提示仍可能偶发不显示，留待后续处理。

### 从命令行导入视频

```bat
FilmGrain_Studio.exe "D:\Videos\sample.mp4"
```

该参数只导入图形界面的输入列表，不自动编码；当前不提供旧交互CLI、Bridge BAT或旧参数兼容入口。

## 输入文件与媒体信息

媒体信息缓存会核对文件路径、长度、最后写入时间等元数据及 FFprobe 配置。同路径文件被替换或探测工具变化后，旧信息不会继续用于任务准备。若任务执行前输入已变化，程序停止并提示重新探测；请重新选择该视频并重新准备任务，原有用户参数保留。已经打开的预览窗口提示输入变化时，请关闭窗口、重新选择视频后再打开。

## 多语言界面

GUI 使用独立语言资源文件：

```text
Lang\zh-CN.ini
Lang\en-US.ini
```

其中：

- `zh-CN.ini`：简体中文，同时作为缺失翻译的 fallback；
- `en-US.ini`：English；

右上角可以选择界面语言。保存后重新打开 Film Grain Studio 生效。

多语言只影响 GUI 显示文字，不改变：

- 原生任务执行判断；
- 编码器内部 ID；
- 码率模式；
- 配置协议；
- 输出命名。

简体中文保持原来的主窗口布局；English 使用更宽的默认 / 最小窗口宽度，以避免较长英文文本压缩右侧控件。未来新增语言时，也可以在语言文件中定义适合该语言的窗口宽度。

## 自动选择界面语言

语言下拉提供自动、中文、English 三档，保存后重新打开生效。新配置默认 AUTO，按 Windows 当前显示语言选择（中文系统使用中文，其它使用英文），不依据地区格式或键盘语言。已有手动设置保留。中文日志字体为 Microsoft YaHei UI 9 pt，英文为 Consolas 9 pt；外部工具原始日志保持原文。

## 界面主题

高级设置各分页在显示前完成主题底色、目标页控件与布局准备，并使用背景缓冲；快捷入口直接打开对应页。

应用内确认、信息、警告和错误提示统一使用暗色弹框；宽度为 400 逻辑像素，随 DPI 缩放，高度随文字增长，按钮整组居中。文字与框体同底色；超出屏幕可容纳高度的长消息使用暗色滚动条，支持选择和 Ctrl+C 复制。文件和目录选择仍使用系统窗口。

普通设置窗和高级设置快捷小窗使用统一的子控件合成绘制与背景缓冲；列表、日志及图片预览保留独立更新，仅对适合的操作区应用局部缓冲。

程序自身的确认、信息、警告和错误弹框统一使用暗色窗口、现有主题控件及 FGS 图标；按钮含义、默认焦点和返回结果沿用原调用。长内容可滚动，Ctrl+C 复制标题和消息。文件及文件夹选择器使用 Windows 原生窗口。

状态栏太阳/月亮单击切换浅色或暗色，并固定为手动选择；右键选择“跟随系统／浅色／暗色”，菜单显示当前模式，悬停提示显示实际生效主题。选择自动保存，首次无配置启动默认跟随 Windows 应用主题；升级保留原有浅色或暗色选择及其他个人参数。

跟随系统时，启动读取 Windows 默认应用模式，并在运行期间响应系统变化；手动指定时不受系统变化影响。系统读取失败使用浅色，监听失败保留启动读取结果。恢复路径或编码参数默认值不改变主题；恢复主题默认请右键选择“跟随系统”。

统一主题覆盖主界面、网络代理、AV1 颗粒烘焙、路径配置、高级设置、依赖向导、工具任务、字幕设置、颗粒预览、裁剪、调色及 LUT 图库。已打开与随后打开的应用窗口、应用右键菜单随主题更新，窗体统一使用 FGS 图标。视频、缩略图、颗粒纹理及字幕色块保持实际内容。

工具提示跟随当前窗口的深浅主题，长文本自动换行并限制宽度。主窗口、设置、字幕、LUT 图库、资源监控、工具栏、文件列表与底部硬件状态标签共用提示绘制。提示在鼠标附近显示，靠近屏幕边缘时自动调整到当前显示器工作区内；包括高级设置中的 Lookahead 与 OpenSVPFlow 调教预设。

系统文件、颜色、字体和消息对话框、系统菜单及标题栏采用 Windows 自身外观，部分原生控件边缘与焦点显示受 Windows 版本影响。完整日志通过系统关联程序打开，外部程序外观由其自身决定。

主界面百分比颗粒强度从 15% 起、每步 5%，四档对比统一为 15% / 40% / 70% / 100%，选中值原样同步；FGSIM 保留命名档位；预览时长提供 30/60/120 秒，可手动输入 1～86400 整数秒。文件列表列宽适配窗口，完整路径可通过悬停提示查看；日志自动换行，保留垂直滚动。

## 环境与统一路径配置

外部路径统一保存在根目录：

```text
FilmGrain_Config.ini
```

GUI 右上角的 **配置** 可以修改并保存。当前GUI、原生任务及实际辅助功能读取同一份配置。

FilmGrain_Config.ini 同时是 FGS 唯一的用户自定义配置文件，不再使用独立的语言偏好配置文件。除外部工具路径外，还保存临时目录与输出目录策略、当前 GUI 语言、LUT Gallery“智能过滤”状态、“高级设置”中的全部可修改项目，以及色彩纠正参数。高级设置界面包含 AV1、HEVC、H264、插帧、HDR、音频和其它七页，每页的“恢复默认”只影响当前页面。自定义画幅在前处理的剪裁页设置；调色窗口大小在色彩纠正按钮右键设置。

主要配置分组：

- [Paths]：FFmpeg、grav1synth、Grain、LUT 路径，以及临时目录、输出目录模式与自定义路径；
- [General]：GUI语言、统一网络代理、日志限制、颗粒总开关GRAIN_ENABLED；
- [LUTGallery]：智能过滤状态；
- [Advanced.RateControl]：三个 NVENC 编码器独立的 VBR / CQ 模式、CQ 手动数值、自动推荐开关，以及可选 CQ 码率上限；
- [Advanced.Encoding]：H.264 High10、x264 Preset / VBR 模式、HEVC Spatial AQ / Temporal AQ；
- [Advanced.Interpolation]：插帧目标 FPS / 倍率、FRUC perf / grid、SmoothFps Algo、Analyse Profile、Artifact Mask Area；
- [Advanced.HDR]：HDR 输入处理、Tone Mapping；
- [Advanced.Other]：Cinematic Style 自定义画幅、色彩调整 1280×700 大界面；
- [ColorCorrection]：色彩纠正启用状态、对比度、亮度、饱和度、Gamma 与黑白模式。

升级旧版本时，如果检测到旧的 Lang\FilmGrain_Language.ini，启动时会自动把语言选择迁移到 FilmGrain_Config.ini。

默认值：

```text
GPU：NVIDIA GPU 自动检测
FFmpeg 目录：E:\EnCoder\FFMpeg\x64\bin
grav1synth：E:\EnCoder\FFMpeg\grav1synth\grav1synth.exe
HEVC Grain 库：D:\Film_Grain
LUT 根目录：E:\Adobe Portable\LUTs
临时目录：视频当前目录；可选系统临时目录或自定义目录
输出目录：视频当前目录；可选自定义目录
```

配置界面中：

- Grain 与 LUT 路径标签旁的 `[?]` 使用系统默认浏览器打开项目 README 的对应说明；
- FFmpeg / FFprobe 显示版本；
- grav1synth 显示版本；
- Grain 根目录统计 MOV 颗粒文件，直接使用所选 MOV；
- LUT 根目录统计 `.cube` LUT 与 Gallery 预览；
- 临时目录与输出目录分别检查目录创建、写入权限与可用空间；
- 浏览选择后立即检测；
- 手工输入后由用户点击 `↻` 再检测；
- 保存时不重新执行长时间扫描。

`FilmGrain_Config.ini` 使用UTF-8无BOM，由当前.NET配置层读写，支持中文、空格及特殊字符路径。

#### 临时目录与输出目录

Film Grain Studio 支持独立配置运行时临时文件位置与最终输出位置。

临时目录可选择源视频目录、系统临时目录或自定义目录。使用系统临时目录或自定义目录时，中间文件统一放入对应位置的 `FilmGrain_Studio` 子目录。

最终输出默认仍保存在源视频所在目录，也可以指定自定义输出目录。

相关设置统一保存到根目录 `FilmGrain_Config.ini`，当前原生任务共用，并应用于 AV1、HEVC、x264、H.264 NVENC以及 AV1 不重编码添加/替换颗粒流程。

任务开始前会检查相关目录的有效性、写入条件和可用空间；批量任务会按预计总输出需求进行空间判断。


开始任务前，FGS 会根据输入文件大小和实际处理路线分别估算临时空间与输出空间，并额外保留安全余量。批量任务按目标磁盘汇总或取峰值检查；检测到空间可能不足时会先提示，由用户决定是否继续。

### grav1synth 0.2.2+

启用AV1 Film Grain metadata处理时使用 **grav1synth 0.2.2 或更高版本**；关闭颗粒的普通AV1编码/SFE不要求仅用于颗粒的grav1synth。0.2.2 修复 NVENC Split Frame Encoding 输出中 standalone `OBU_FRAME_HEADER / OBU_TILE_GROUP` 的兼容问题。

下载最新版：

[rampageX / grav1synth Releases](https://github.com/rampageX/grav1synth/releases/latest)

## 可选 RIFE 运行环境

RIFE AI · HDR 为可选 TensorRT 引擎，高级设置可选 9 个 FP16 模型（默认 4.6）。RTX 4080 / SM89 与 T600 / SM75 已完成代表性实机测试。在线下载安装、离线安装、校验和修复自动选择对应架构的 TensorRT 10.14.1.48；原始 AiFrameGenerator v1.0.2 portable ZIP 与 NVIDIA 运行库不随包分发。已安装环境通过校验即可复用；升级旧 Worker 时使用修复。特殊 GPU 滤镜另行配置已验证的 Special FFmpeg Master/Nightly；Stable FFmpeg 保持官方构建。T600 不支持 AV1 硬解/硬编，Direct 仍要求 CFR 与 1:1 SAR；其他 GPU 架构及任意 VFR 待验收。详见 dotnet/RifeWorker/RIFE_DISTRIBUTION.md。

## 插帧工作空间预检

v5.0.92 起，**工作空间预检**依据实际执行计划识别需要生成的整片 FFV1 工作文件：FRUC Vulkan、OpenSVPFlow Y4M 和 NVEncC AI NUT 等 AV1 直连路径不再因“AV1＋插帧”被额外预留整片 FFV1；仍需 FFV1 的回退路径继续按实际计划收费。保留输出、颗粒/预览缓存、安全保留量与多文件队列临时峰值/输出累计量。上游 OpenSVPFlow HDR 59.94→60、NVEncC FRUC raw EOF 异常不在 R05 改动范围。

## 硬件能力自动探测

.NET界面直接执行受控的短编码、设备与子进程探测。

通过小型实际编码测试判断当前 GPU、NVIDIA 驱动与 FFmpeg 的真实能力，而不是根据 GPU 型号写死参数。

| 能力 | 自动处理 |
|---|---|
| AV1 / HEVC / H.264 NVENC + x264 Grain | 实际验证编码路径；不可用时禁用相关选择或明确停止 |
| Main10 / High10 | 验证 AV1 / HEVC 10-bit、x264 High10 与 10→8bit dither |
| B-frame / B-reference | 不支持时不传递相关参数 |
| Spatial AQ / Temporal AQ | 分别探测并按能力启用 |
| Lookahead / Multipass | 按 fullres / qres 实际支持情况选择 |
| NVDEC CUDA / Vulkan | 只在实际路径通过后启用 |
| AV1 UHQ | `-tune uhq` 微型编码成功时才显示 |
| AV1 / HEVC SFE | 分别检测对应编码器引擎数量并预检 `-split_encode_mode N`；H.264 不提供 |
| FRUC Vulkan | 独立检查实际 FFmpeg 滤镜、Vulkan 光流运行和当前 perf / grid；不可用时说明原因 |
| OpenSVPFlow GPU/OpenCL | 本地 VSPipe、插件与 GPU/OpenCL smoke test 均通过后才启用 |

检测结果缓存到：

```text
Utils\_HardwareCaps_NET.json（.NET）
```

GPU、驱动、FFmpeg、相关依赖或探测规则变化后会重新检测；符合签名条件时复用缓存，FRUC 仍独立复查。可主动重检测，任务运行时延后刷新。当前两处 .NET EXE 路径参与缓存签名，切换根目录 / build 入口可能触发重检测；这不表示硬件实际能力被清空。

.NET 底部状态栏使用独立绿色勾 / 红色叉显示编码与插帧能力；完整版本、驱动、缓存状态及不可用原因在悬浮提示中查看。

## FFmpeg 与 NVIDIA 驱动

当前已验证环境使用：

```text
NVIDIA Driver 617.14
FFmpeg Stable 9.1.git-FGS (rampageX/FFmpeg Windows x64 static)
```

默认 FFmpeg / FFprobe 目录：

```text
E:\EnCoder\FFMpeg\x64\bin
```

项目不根据固定 GPU 型号或 NVENC API 版本直接决定功能开关，实际可用能力仍由启动时的小型编码测试决定。最低驱动要求取决于当前 FFmpeg 构建采用的 NVENC API / `nv-codec-headers`。

更换 GPU、升级 NVIDIA 驱动或替换 FFmpeg 后，能力缓存会自动失效并重新检测。

混合显卡机器上的 Vulkan 序号与 NVENC/CUDA 序号互不等同。FGS 的 Vulkan 处理统一按现有检测识别的 NVIDIA 显卡名称选择设备，相关能力检查与编码／预览共用策略；不因独显初始化失败改用核显。任务日志中的 `[GPU] requested Vulkan adapter=...` 记录请求设备，FFmpeg 详细报告中的 `Using device:` 可核实实际设备。

底部仅展示 NVENC 能力，以及安装／更换组件后可扩展 FGS 的能力，顺序为 `H.264 / HEVC / AV1 / AV1-UHQ | FRUC / SVP-GPU | SVT-AV1`。组间以分隔符区分，无分类标题；悬停查看依赖与不可用原因。SVT-AV1 项检查本项目所需的特殊 10-bit SVT 构建及参数，不承诺 HDR 元数据保留。普通 x264／High10 不再占用底部空间，也不再执行启动时的五项 x264 能力测试；High10 高级选项仍在实际使用前校验，软件编码不会因旧硬件能力缓存被禁用。


需要人工检查时可以使用：

```bat
ffmpeg -hide_banner -encoders | findstr /i "hevc_nvenc av1_nvenc"
ffmpeg -hide_banner -filters  | findstr /i "blend_vulkan scale_vulkan bwdif bwdif_vulkan bwdif_cuda w3fdif"
ffmpeg -hide_banner -hwaccels | findstr /i "cuda vulkan"
ffmpeg -hide_banner -h decoder=libdav1d
```

升级驱动或 FFmpeg 后建议至少重新测试：

- HEVC / AV1 Main10；
- 29.97i → 59.94p、25i → 50p；
- Vulkan Grain 合成；
- 23.976 / 24 fps 转换后的时长与音画同步；
- MP4 / MKV 音频、字幕、附件与章节行为；
- AV1 最终 `grav1synth inspect`；
- 实际编码速度。

不要把外部 FFmpeg 目录中的 DLL 覆盖到 grav1synth 目录，两者的运行时依赖应保持独立。

## 特殊版 FFmpeg 能力检测
主 FFmpeg 配置下显示 `fruc_vulkan` 能力，FRUC 状态栏检测及实际编码统一使用主 FFmpeg；特殊版 FFmpeg 刷新显示实际识别的 SVT-AV1-Tritium 或 SVT-AV1-HDR、自动颗粒状态、Host Copy 微型设备初始化、rife_gpu 与 fgs_hdr_static 滤镜存在性。overlay_vulkan 时间戳修复需要实际时序验证，不把滤镜存在当作修复证据。SVT 特殊版 检测采用 64×64 单帧 10-bit、hbd-mds=1 / tune=6 微型编码，结果随工具签名缓存；识别为 Tritium 后另以 film-grain=-1 进行自动颗粒微型编码检测，不修改编码配置。单击状态栏 FFmpeg 可查看实际生效的稳定版和特殊版路径、版本，以及显卡和驱动。单击 NVEncC 可查看 FRUC、AI、TrueHDR 能力及工具详情。双击任一标签可定向刷新对应信息。

## 当前默认设置

| 项目 | 默认值 |
|---|---|
| 编码与 Grain 方式 | AV1 Main10 + grav1synth；选择支持的 NVENC 或 CPU·SVT |
| 启用颗粒 | 开启；旧INI缺少GRAIN_ENABLED时同样开启 |
| 输出容器 | MP4 |
| 音频 | 默认 AAC 256 kbps，可在高级编码中调整 |
| 速度模式 | FAST：p5 / qres multipass / lookahead 16 |
| Cinematic Style | 关闭 |
| 反交错 | 自动；BWDIF CUDA |
| 输出帧率 | 保持原帧率；隔行自动反交错使用 Field-rate ×2 |
| 插帧 | 关闭；目标默认 60 fps，可设置有效帧率或倍率 |
| GPU | 自动检测 |
| LUT | 关闭 |
| AV1 Grain | Film Preset |
| AV1 Film Preset | Classic35 / Fujifilm Eterna 250D |
| 视频码率 | 自动推荐并直接显示 |
| 高动态 | 关闭 |
| x264 Preset | Faster |
| x264 码率模式 | VBR 单次 |
| H.264 High10 | 关闭 |
| 界面语言 | 自动，跟随 Windows 显示语言 |
| 日志条目限制 | 100；`0` 表示不限制 |

## 文件队列设置模式

文件区提供“独立配置”勾选框，启动时默认不勾选，即统一设置模式。统一模式为列表中所有文件使用当前设置；独立模式下单选文件即可在原主界面和高级窗口编辑，切换文件会保留该文件的设置。多选用于批量应用预设或粘贴配置，不把主界面手动编辑自动广播给所有选中文件。切回统一模式不会删除已有独立配置，再次进入独立模式会恢复。

首次进入独立模式及新加入的文件，先从进入该模式时的统一设置创建独立副本；首次手动选中尚未设置的文件时，继承上一文件当前流程。返回已设置文件则恢复自身配置；显式应用预设或粘贴的配置保留。工具路径、输出/临时目录、主题、代理和硬件能力仍为应用全局设置。文件队列与独立配置仅在当前会话中保留。点击开始后冻结本轮配置，按列表顺序执行。

文件列表显示文件名、大小和状态（等待、处理中、结束、失败、已取消或未执行）；完整路径保留在悬停提示中。开始执行后自动选中正在处理的文件并滚动到该行，完成后跟随下一项。

底部“预览编码／起始／持续”为当前主窗口共用设置。切换文件、切换统一或独立模式、队列自动选择下一项时均保留当前值，只有主动编辑才改变；开始时仍将这组值冻结到本轮任务。

## 批量队列的媒体信息读取

添加多个文件后，FGS 在后台按队列顺序串行读取媒体信息。选中或多选文件只更新界面，不取消其它文件正在进行的读取；已完成且文件身份未变化的结果直接复用。主 FFmpeg 或输入文件改变时，已有结果会失效。

编码开始前会检查本轮未完成的队列文件。若还有文件正在读取，界面显示剩余数量，不冻结不完整的逐文件配置；就绪后再次点击开始。真正读取失败的文件会汇总提示，可将对应文件移除后重新添加来重试。普通/独立队列共用此就绪检查。日志的 `[Media probe] start/complete` 用于核对实际读取次数，不增加编码或硬件检测。

### 独立模式连续设置
首次选中尚未独立设置的文件时，继承当前文件的处理流程，便于连续只改一两项。再次选中已设置的文件会恢复其自身配置；预设和粘贴明确分配的配置也会保留。字幕绑定仍属于目标文件，预览开关、起点和时长继续共用。未选中过的队列文件仍保留原始默认配置，继承仅发生于手动选中时。

## 队列失败、续跑与重新处理
高级 → 其它 → **跳过队列中失败的文件**：默认关闭；开启后，执行失败保留“失败”状态并继续下一项。该选项属于整个队列，在开始时固定，不跟随逐文件配置或预设变化；用户取消始终停止整个队列。存在失败时，最终结果仍报告失败，日志保留逐项结果。启动前的配置、媒体信息和空间检查仍须通过。

再次点击开始时，跳过当前列表中已完成的文件，按原列表顺序重试失败、取消和未执行项；移除失败项后可直接继续剩余项。完成状态保留到重置状态、移除或清空列表，不跨程序重启保存。需要重做文件时，选中后右键选择“重置状态”，状态恢复为“等待”，再点击开始即可。支持单选、多选及统一/独立模式；只重置所选文件的队列状态，不改变配置、预设、字幕绑定、裁剪、预览范围或已生成的文件。队列运行期间不可重置。修改配置本身不会自动重做已完成文件。

## 系统与编码监控

主界面右侧分为“编码设置”和“运行监控”两个标签页，左侧文件列表、媒体信息和底部编码操作始终共用。首个任务通过预检并进入运行状态时自动切到运行监控，预检拒绝或取消时不切换；运行中可随时切换，后续队列项不强制切回；窗口大小保持不变。原有边框预览位于编码与画幅下方，使用腾出的高度等比放大。

运行监控页左侧提供整机 CPU、GPU、物理内存及专用显存监控。CPU 优先使用任务管理器对应的 Processor Utility 口径，不可用时回退时间占用口径。GPU 优先显示当前监控显卡的 Windows 最忙引擎占用；悬停可查看设备名称和统计来源，`GPU*` 表示已回退 NVIDIA NVML 口径，与任务管理器可能存在差异。各物理引擎按 Windows GPU Engine 计数器动态列出，同一引擎的进程用量合计；未提供有效采样的引擎显示“—”。

运行监控页右侧提供实时编码监控、下方横跨两列显示任务日志，支持鼠标滚轮、方向键和翻页键（Compact 保持无滚动条）：目标 CQ/CRF/VBR、编码器反馈 Q、FPS、Speed、ETA、视频位置、编码输出大小及当前文件耗时。反馈 Q 与设定 CQ 的含义不同，无有效反馈显示“—”。绿色曲线表示按输出字节与视频时间差计算的区间码率，保留最近 240 个采样点；码率仅来自最终编码进程，排除中间渲染、分析遍、插帧生产端及其他辅助进程。普通 FFmpeg 路线为封装码率（受音轨、封装及写入缓冲影响），SVT 为纯视频包，RIFE Direct 为视频流，视频增强为 NVEncC 视频码率估算。没有有效反馈或仅复制流时显示“—”；颗粒注入、重封装及完成后保留已有编码曲线。时间或计数重置时重新采样。“编码输出”指编码阶段输出大小，可能与最终文件大小不同。

## 任务栏处理进度

任务栏图标同步主界面处理进度：无明确百分比时显示滚动动画，有明确进度后显示进度条。多文件沿用现有队列总进度，统一/独立模式均支持；完成、失败、取消及启动失败后清除。最小化后仍可查看，不增加媒体探测或改变编码流程。

任务日志显示 FGS 自身的准备、文件切换、处理阶段、进度及完成/失败/取消结果；阶段变化新增记录，当前总进度、FPS、Speed、ETA 原位更新（最多每秒一次）。蓝色为正在处理，黄色为 CPU 高开销提示或取消，绿色为成功，红色为失败；已离开的阶段采用低对比度颜色。复制/清空仅操作可见阶段记录，完整日志按钮打开未删减的原始日志文件。右侧实时编码监视器、任务栏进度、磁盘 Session/Task 日志及编码流程不变。

## 已知限制

- 当前应用面向 Windows / .NET Framework WinForms；
- HEVC/AV1 NVENC需要NVIDIA GPU；x264使用CPU，实际CUDA/Vulkan/插帧能力另按所选功能检查；AV1、UHQ、B-frame、AQ和NVDEC等取决于GPU、驱动及FFmpeg组合；
- HEVC / H.264 扫描 Grain 会增加编码压力和码率需求；
- H.264 x264 Grain 使用 CPU 编码，选择 Medium / Slow 或 2-Pass 会显著增加耗时；
- AV1 Film Grain 的显示依赖播放器和解码器正确实现 Film Grain Synthesis；
- 部分平台和转码软件会移除 AV1 Film Grain metadata；
- MP4 兼容模式不会保留字幕、附件和数据流；
- 启用 LUT 时，部分处理链会转为软件滤镜路径，速度可能下降；
- 自动反交错依赖 FFprobe `field_order`，异常标记素材需要人工确认；
- OpenSVPFlow 逐行 SDR 继续使用 YUV420P8；AUTO/Preserve 下符合条件的逐行 BT.2020/PQ 或 HLG 10-bit 4:2:0 输入可使用 CPU10 / GPU16 并保持 10-bit 输出，默认目标 60 fps；隔行按原规则绕过；
- RL-R02k 候选：明确 PC/TV 的 12-bit BT.2020 PQ/HLG 4:2:0 可进入 OpenSVPFlow 高位深路线，GPU16 从 P12 直接转 P16 渲染后输出 P10；CPU10 先转 P10。保留实际 HDR 范围，最终为 10-bit；12-bit TV PQ GPU16 已通过实机及视觉/音画同步验收。须同时更新匹配的 `.vpy`。
- OpenSVPFlow 高位深路线采用 8-bit 运动分析与高位深渲染分离：GPU16 输出经 P16 转回 P10；T600 上已有 HDR10 实机成功记录，用户更新 DLL 后报告 HLG GPU16/CPU10 通过，其它未测 HDR 格式不能据此推断支持；
- H.264 High10 为实验功能，兼容性明显低于标准 H.264 High 8-bit；
- HDR Preserve 的 AV1 静态 HDR10 核验限于前述明确准入路线；HEVC Main10 沿用现有处理。Dolby Vision RPU 与 HDR10+ 动态 metadata 不在当前处理范围；
- LUT 智能过滤属于保守启发式分类，不保证能从任意 `.cube` 数值表完全推断创作者意图；
- 特殊 HDR、VFR、多视频流和非常规容器建议先使用短片验证；
- 强制取消任务可能留下未完成输出或 `__AV1GS_TMP_*` 临时目录；
- 重要素材应保留原文件，并在归档前检查画面、音频、时长、流信息和 Film Grain 验证结果。

## 工具包结构

以下为 Source／开发仓库的目录示意；Stable 只携带必需运行文件和 `GpuAdvancedPreview/`，不包含 `dotnet/`、`experiments/`、`images/` 或 `Legacy/`。

```text
FilmGrain_Studio.exe / FilmGrain_Studio_Compact.exe
GpuAdvancedPreview/（独立实时预览 EXE、运行 DLL、第三方许可）
FilmGrain_Config.default.ini
FilmGrain_Config.ini（用户生成；交付包不携带）
README.md / CHANGELOG.md
README_FilmGrain_Studio.txt / README_Toolkit.txt
STABLE_BASELINE.txt（原始基线与当前验收说明）
dotnet/（C# 源码、build_NET_Preview.bat、build/兼容 EXE）
experiments/GpuSingleFrame/（GPU 预览 C 源码与 UCRT64 构建、测试；仅 Source 包）
Lang/（zh-CN.ini、en-US.ini）
Utils/（FGS.ico、_FilmGrainSimplified/模板与备用纹理）
_LUT_Tools/（LUT 参考图；Current 为用户生成）
_AV1_Grain_Tables/（颗粒表）
_OpenSVPFlow/（.vpy、Plugins；私有环境按需安装）
Legacy/
    FilmGrain_Universal_CLI.bat
    FilmGrain_Universal_GUI.bat
    Utils/（旧 Bridge、不重编码 BAT、旧 GUI 和助手）
    _LUT_Tools/（旧图库 PS1）
    _OpenSVPFlow/（旧安装/更新脚本）
    dotnet/Setup_Dependencies.ps1
Tests_Shared/（仅本地测试；不提交、不进入正式 Stable ZIP）
```

根 .NET EXE 运行时保持配置、`Lang`、`Utils` 资源、`_LUT_Tools` 参考图、`_AV1_Grain_Tables` 和 `_OpenSVPFlow` 运行资源的相对位置。`Legacy` 是可选独立归档目录，移走它不会让 .NET 改用脚本；缺少真正依赖时显示实际原因。

## 构建与发布

本地构建运行 `dotnet\build_NET_Preview.bat`。正式 Stable 由 Windows runner 从同一源码构建两处 EXE，并执行 Microsoft Framework API 成品审计；审计失败会停止构建或发布。

维护者使用 `release.bat --dry-run <版本号>` 检查发布准备，通过后执行 `release.bat <版本号>`。版本变化与验证范围见 [CHANGELOG.md](../CHANGELOG.zh-CN.md)。
