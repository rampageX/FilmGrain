# 胶片颗粒

[English](FGS_Grain.md) · 简体中文

颗粒模式、强度、对照预览和现有 AV1 颗粒处理的技术参考。

[项目首页](../README.zh-CN.md) · [版本记录](../CHANGELOG.zh-CN.md)

## 颗粒工坊（Grain Workshop）

颗粒工坊面向个人创意风格移植，使用随包提供的 `_GrainWorkshop` 分析器提取视频颗粒统计参数，生成普通 AV1 Film Grain Table。入口在主界面预览按钮左侧，两套界面共用。

- 分析素材与独立预览素材均可从资源管理器拖放单个视频文件到路径框或对应按钮，亦可继续浏览选择。拖放不改变分析与预览的独立性，拒绝目录、多文件和非视频扩展名，忙碌期间禁止切换；分析素材切换仍遵从未保存原表保护。
- 分析素材、提取范围与独立预览画面可分别选择；结束时间留空分析到 EOF。支持 8/10-bit 4:2:0；隔行素材使用 BWDIF 单倍帧率分析和预览，保持源时间轴。可选场景检测与优化种子。
- 提取时在右侧颗粒表信息下方显示阶段进度、管道吞吐 fps、累计耗时、预计剩余和完成时刻；结束后隐藏。根据已传输帧的真实时间戳与近期吞吐估算，不把源时长或已送入分析器的帧数当作分析完成。场景检测和提取分别估算，未知时长、等待数据、收尾阶段暂不提供 ETA。
- 提取工作目录遵循配置中的临时目录模式：视频所在目录（以分析素材为准）、系统临时目录的 `FilmGrain_Studio` 子目录、自定义临时目录的 `FilmGrain_Studio` 子目录；均建立独立 `FGS_GW_<GUID>` 工作目录并在任务日志记录路径。保留二进制流式分析和原有清理策略；预览缓存及队列任务资源生命周期不变。
- 导入或提取颗粒表后，通过颗粒时间和画面时间滑条独立选择，单击定位后按左右方向键逐帧微调；GPU 抽帧期间保留焦点及上一组画面，多个选帧请求合并至最后位置，新原图与颗粒图同时就绪后替换。默认滑动对比，可切换并排、仅原图、仅颗粒及 1:1 平移。HDR 预览映射为 SDR 显示，不改变正式输出信号。
- 完整颗粒表保留全表；风格移植 · 动态循环将指定时间范围重复到目标时长并截断尾段；单一模型将当前有效模型延续到目标时长。循环区间须有效且在颗粒表覆盖范围内。
- 「应用」为当前 AV1 任务生成普通临时 TBL。排队、失败或取消时保留给当前任务重试，成功或移出队列后清理，重启时清理已无运行实例持有的残留。「保存颗粒...」才会创建永久 TBL，默认保存至图库的 Workshop 子目录。导入原表保持只读。强度写入生成的表，主界面按 100% 应用一次。
- 新提取的原始表未永久保存时，关闭工坊、重新提取、更换分析素材、导入其他表或应用到当前任务前会提示保存完整表（100% 强度）、不保存或取消（默认）。保存取消或失败时不丢弃原表；导出循环表、单一模型或降低强度的表不视为完整原表已保存。已导入的永久表无需此提醒。
- 普通表沿用 AV1 NVENC、AV1 不重编码与 SVT 的既有处理路线；预览不是精确原片还原，已有烘焙颗粒仍保留。普通 grav1synth 写入的 SVT Random Access 动态模型存在时序错配风险；精确还原参考写入器不随正式包分发。

分析器为独立进程，来源、许可、对应上游源码及固定 SHA256 在 `_GrainWorkshop/SOURCE_AND_LICENSES.txt` 和随包清单中。无需安装 FFMS2，也无需额外安装这两个分析工具。

在 MSYS2 UCRT64 中进入源码根目录，安装工具链并运行构建脚本：

```bash
pacman -S --needed mingw-w64-ucrt-x86_64-{gcc,cmake,ninja,nasm,binutils}
bash experiments/GrainWorkshop/build_ucrt64.sh
```

脚本会验证随包的源码归档。归档可放在源码根目录、`experiments/GrainWorkshop/` 或 `_GrainWorkshop/`。要编译自行修改的上游源码，在命令末尾传入解包并修改后的源码目录。每次成功编译都会更新固定的 `experiments/GrainWorkshop/runtime/`，其中包含两个 EXE 和 SHA256 清单。

源码编译的 FGS 可直接双击启动。工坊优先使用 `_GrainWorkshop/` 中随包提供的分析器，并校验正式版固定 SHA256。源码树无随包目录时会自动使用 `experiments/GrainWorkshop/runtime/`，并校验本地产物的 SHA256 清单。也可用 `FGS_GRAIN_WORKSHOP_DEV_DIR` 指定其他独立的开发目录。Stable 包内的编译脚本位于 `_GrainWorkshop/build_grain_workshop_analyzers.sh`。

## Film Grain 方式

FGS 当前把几种不同性质的颗粒方案放在同一项目中。它们的主要区别不是“谁更高级”，而是**颗粒最终存在哪里、如何生成、是否需要播放器参与以及适合什么场景**。

| Grain 方式 | 颗粒位置 | 主要特点 | 适用路线 |
|---|---|---|---|
| **AV1 Film Grain metadata** | AV1 码流参数，由播放器解码时合成 | 码率效率高；颗粒不直接编码进每个像素 | AV1 |
| **真实扫描 Grain Plate** | 直接烘焙进像素 | 使用真实胶片扫描素材，质感由 Grain Plate 决定 | AV1 / HEVC / H.264 NVENC / CPU 路线 |
| **Digital Grain · Fast Noise** | 直接烘焙进像素 | 不依赖外部 Grain Plate；速度较高；强度连续可调 | AV1 / HEVC / H.264 NVENC / x264 |
| **GPU Film Grain (FGSIM)** | 直接烘焙进像素 | 使用 GPU shader / Vulkan 路径生成 Film Grain 效果 | AV1 / HEVC / H.264 NVENC / x264 |

四条主编码路线尽量共用同一套画幅、字幕、LUT、反交错、OpenSVPFlow 与码率策略；真正不同的部分主要集中在 Film Grain 机制和最终编码器。

H.264 NVENC 使用与 HEVC 共用的像素颗粒处理，可选 Digital Grain、真实扫描 Grain Plate 或 FGSIM；不支持 AV1 Film Grain metadata。其主输出为 High / 4:2:0 / 8-bit，HDR 素材需先转 SDR。

---

### 启用颗粒

主界面颗粒区域的“启用颗粒”默认勾选。关闭后，颗粒类型、强度、文件等控件灰显但保留原参数，重新开启即可恢复；开关状态保存到根目录 `FilmGrain_Config.ini` 的 `[General] GRAIN_ENABLED`，重启恢复，旧 INI 缺少此项时默认开启。

| 路线 | 关闭后的行为 |
|---|---|
| x264 / HEVC / H.264 NVENC | 真正跳过 Digital Grain、Grain Plate 叠加和 FGSIM 滤镜 |
| AV1 普通重新编码 | 跳过像素颗粒和 grav1synth 添加/替换 Film Grain metadata |
| 依赖及临时资源 | 不要求本任务未使用的颗粒文件、表、纹理或仅用于颗粒的 grav1synth，不生成仅供颗粒的资源 |
| x264 主输出和独立 x264 烘焙 | 取消 FGS 自动附加的 `tune grain`；preset、码率和其它质量设置保持 |
| 命名与状态 | 去掉本次添加颗粒的文件名标记，日志/状态显示“颗粒：关闭” |

插帧、调色、LUT、字幕、画幅、反交错等继续按实际设置执行，其依赖仍正常检查。HDR 自动判定只考虑实际启用的处理：关闭颗粒时，保存的 FGSIM 选择不会使输出自动转 SDR；实际调色/LUT等限制与用户明确 HDR 策略仍生效。

关闭表示“不主动添加 FGS 颗粒”，不是降噪，不清除输入已有像素颗粒。普通 AV1 重编码使用实际 FFmpeg 解码路径，输入已有 Film Grain metadata 可能在解码时合成为像素；不承诺重新编码原样保留 metadata，也不自动增加清除步骤。颗粒检测/查看独立于添加开关。

“AV1 不重编码 · 添加/替换胶片颗粒”专用模式强制启用颗粒并禁用总开关；tooltip说明原因。进入/离开该模式保留并恢复普通转码开关状态，不静默转为重新编码。

---

### AV1 / SVT 颗粒选择

默认选择 AV1 家族：支持 NVENC AV1 时使用硬件编码，否则使用 CPU·SVT。两者默认均为胶片预设（推荐），共有选择在后端切换时保留。SVT 依赖缺失时明确报错。

颗粒菜单统一按胶片预设（推荐）、感光度 ISO、扫描颗粒文件、现成 Grain Table、Digital Grain、GPU Film Grain 排列，各路线只显示已支持项目。默认值及已保存预设/队列的选择保持。切换编码或软硬后端时，颗粒菜单与强度滑杆使用缓冲刷新；重选相同编码/后端保留现有控件。AV1 NVENC 在原五种模式后增加扫描颗粒文件，原有模式编号和已保存选择不变；AV1 不重编码替换仍不提供扫描颗粒。

保存前处理设置后，Grain Table 立即按有效输出尺寸刷新筛选和当前选择，沿用显示全部表及独立配置的原选择规则。SVT/x265 的 HDR 路线提示只读取相关处理选项，不依赖码率输入或颗粒文件是否已加载；正式任务仍执行完整校验。

<table>
  <tr>
    <td width="50%" align="center"><a href="../images/Original.png"><img src="../images/Original.png" width="100%" alt="Original"></a><br><sub>Original Video</sub></td>
    <td width="50%" align="center"><a href="../images/FGS_AV1_UHQ_11000k_GS_Modern35_2_Frame_73.png"><img src="../images/FGS_AV1_UHQ_11000k_GS_Modern35_2_Frame_73.png" width="100%" alt="AV1 Real Grain"></a><br><sub>AV1 + Native Film Grain</sub></td>
  </tr>
</table>

## AV1：grav1synth Film Grain

启用metadata颗粒的AV1模式先编码相对干净的Main10视频，再由grav1synth将Film Grain参数写入AV1 bitstream；关闭颗粒时跳过该写入步骤。所选文件信息在后台抽查开头最多 96 个 AV1 视频包的头部，FFmpeg 限时 5 秒。抽查未检出时会明确标注抽查范围。拖入文件时不会全片扫读或导出颗粒表，正式任务的输出校验仍按任务路线运行。

AV1元数据颗粒的主链为：原视频 → Main10编码为clean IVF → grav1synth写入颗粒参数 → 恢复音频和容器内容 → MP4／MKV。所需的模型提取／强度调整按模式执行，不是所有任务都额外进行整片inspect。

### 减少AV1中间文件的条件

| 路线 | 可减少的处理 | 首批条件与保留边界 |
|---|---|---|
| 颗粒OFF直接容器 | clean IVF、独立remux | 来源帧率、无插帧、逐行SDR、无像素效果／SFE，并通过已有MOV固定时间表检查 |
| FRUC直接接AV1 | FRUC的FFV1／MKV中间文件 | 同一FFmpeg、颗粒OFF、逐行SDR、固定时间表通过检查、无像素效果／SFE；普通帧率选原始，插帧目标另设，仍保留IVF／remux |
| Photon ISO非100% | 整片未缩放grain IVF、整片inspect和第二次apply | grav1synth 0.2.2、普通逐行SDR、无插帧；模型来自实际clean前缀，核对尺寸／transfer／range |

前两条不包含Bilateral、Resize、调色、LUT、画幅或字幕等像素处理。许多带B帧重排／编辑时间表的MOV／MP4和MKV来源暂时继续原路线，不代表这些输入不能正常处理。HDR、隔行、VFR、SVP及其它复杂分支保留对应的既有处理方式。

FRUC这次仅省去落盘，保留原SDR 8-bit 4:2:0和毫秒时间基边界，不因此提升为全链高位深。ISO成功采用小模型后，有效总阶段数会更新；准备失败在整片apply前选择原路线，运行中编码／apply失败仍停止，不自动重跑整片。

这里的 Grain 不会在编码阶段直接写进每一个像素。播放器解码 AV1 时，根据码流中的 Film Grain 参数实时生成颗粒。

AV1 Grain Table 默认显示所有档位，勾选下拉框旁的复选框后按当前分辨率筛选。

### 中间文件与颗粒强度

SVT 参数颗粒的任务目录使用唯一随机名称，内部媒体固定短名 video.clean.mkv、video.grain.mkv、video.strength.mkv，避免重复拼接源文件长名称。正式输出仍使用原有命名。 共用关键帧预览裁剪与正式输出仍继承源名称，极深目录或极长名称加处理后缀仍可能触及 Windows/.NET 路径限制；内部短名修复不代表全程序支持任意长路径。

SVT 颗粒 OFF 为一次编码直接输出。外部参数颗粒通常为 clean MKV → 应用颗粒 MKV → 最终复制封装，Film/Table 非100%先缩放参数表。SDR ISO 非100%仅在符合原严格条件时使用小前缀建模；HDR 不符合该优化条件，可能沿用整片 grain MKV → inspect → 强度表 → strength MKV 的回退，再最终封装。不会因此增加第二次视频编码，模型应用失败不重试。

强度缩放保留待应用表的其它参数；grav1synth 写入码流时会递增 seed。ISO 回退多应用一次时，最终随机纹理并非仅对同一噪声做幅度缩放。NVENC 原有直接输出、直接 FRUC、小前缀优化及硬件缓存规则保持。

### Film Preset

内置 Film 格式：

```text
Classic35
Modern35
16mm
Super8
MaxMid
```

Classic35、Modern35 和 16mm 还可以选择 Fujifilm Eterna 250D/500T、Kodak Vision3 250D/200T。

### Photon ISO

高级模式提供：

```text
ISO 400
ISO 800
ISO 1600
ISO 3200
ISO 6400
Custom ISO
```

并可选择 `Luma only` 或 `Luma + chroma`。

### 现成 Grain Table

AV1 可直接加载 `_AV1_Grain_Tables` 中的 `.tbl` / `.txt` Grain Table。目录推荐按以下分辨率分类：

```text
_AV1_Grain_Tables\
├─ 720p\
├─ 1080p\
├─ 1440p\
└─ 2160p\
```

GUI 会根据源视频分辨率自动匹配最接近的档位：

```text
≤ 1280  → 720p
≤ 1920  → 1080p
≤ 2560  → 1440p
> 2560  → 2160p
```

也可以勾选 Grain Table 列表旁的无文字复选框显示全部分辨率。

FGS 同时支持旧式 `1080p` 命名与 `3840x2160`、`3840x1600` 等实际宽高命名；同一档位中，带实际宽高的表会按与源视频尺寸的接近程度优先排序。电影画幅素材建议优先使用**与源或最终输出宽高完全一致**的 Grain Table，其次再按 2160p / 1440p / 1080p 档位近似匹配。

示例：

```text
LOTR FOTR Remastered · Light · 1080p · B/W · AOM
Star Trek TNG · Medium · 1080p · Color · SVT · P2
16mm · ISO 1000 · Medium · 1080p · Size8 · Photon
ISO 400 · 3840×2160 · sRGB · Photon
ISO 800 · 3840×2160 · BT.2020 · Photon
```

推荐来源：

- [Boulder08 / chunknorris](https://github.com/Boulder08/chunknorris) — `av1-graintables` 中包含多种影视来源、AOM / SVT 与 Photon Noise 表。
- [nekotrix / AV1-Photon-Noise-Tables](https://github.com/nekotrix/AV1-Photon-Noise-Tables) — 提供大量按实际分辨率生成的 Photon Noise 表，尤其适合 1440p / 4K。

项目正式包中整理的 Grain Table 继续按分辨率分类，具体上游来源见 `_AV1_Grain_Tables\README.txt`。第三方表文件仍受其原项目条款约束，FGS 只负责扫描、分类、选择和调用。

选择 Grain Table 后，Film 格式、Film stock、ISO 与 Chroma 参数自动禁用，因为颗粒参数已经由表文件本身决定。

两份动态 Dune2 颗粒表位于 `_AV1_Grain_Tables/2160p/`，文件名为 `00_3840x2160_Netflix_FGS_Dune2_Orig.txt` 和 `00_3840x2160_Netflix_FGS_Dune2_MOD_E3.txt`。AV1 不重编码时使用兼容流程。

Grain Table 支持主界面的 10%–100% 十档强度调节，100% 保持所选表原效果；低于 100% 按比例调整表内颗粒强度曲线，保留纹理系数及分段事件，并在应用前生成临时强度表，原表不改动。强度相对于当前所选表；如果使用已减弱的外部表，再调低百分比会进一步减弱。关闭颗粒请使用“启用颗粒”总开关。影视来源的表可能包含多个随时间变化的事件，降低强度不会把动态表变成静态表；AV1 不重编码时仍按实际快速条件选择路径。

## AV1 Film Grain 最终验证

AV1 任务完成前会运行：

```text
grav1synth inspect
```

只有最终输出中的 Film Grain 信息通过检查，任务才计为成功。

相关项目：

- [rust-av / grav1synth](https://github.com/rust-av/grav1synth)
- [本项目使用的 Windows 修订版](https://github.com/rampageX/grav1synth)

## SVT 外部参数颗粒

SVT 的 Film Preset / Photon ISO / Grain Table 复用 grav1synth 0.2.2 与现有强度处理，编码器内部 film-grain=0，不叠加像素颗粒。编码一次到 clean MKV，再应用参数颗粒并复制封装，音频按输出策略处理一次。Digital / FGSIM / 扫描颗粒仍使用各自的像素处理路线。配置单独特别版 FFmpeg 时，SVT 使用该已选工具，不要求启用 FRUC。

SVT 的外部参数颗粒路线接受源 AV1：源视频使用 libdav1d 软件解码并关闭原颗粒合成，只移除帧上的颗粒参数，不删除 HDR 静态信息；原有 GPU 滤镜仍可使用。随后编码一次并应用所选新模型，无额外整片媒体文件。颗粒 OFF 沿用原行为，不主动移除源颗粒；专用颗粒烘焙和独立 AV1 不重编码添加/替换功能保持原路线。OpenSVPFlow直接通过BestSource读取原AV1时，当前接口未接入关闭源颗粒合成的控制，此组合会明确说明限制；关闭OpenSVPFlow即可使用，普通缩放及FRUC仍按原能力处理。

## HEVC：真实扫描 Grain Plate

HEVC 主线适合将真实扫描 Grain Plate 直接合成到视频像素，再使用 Main10 NVENC 编码。

```text
原始视频 + 真实扫描 Grain Plate
            ↓
     Vulkan Overlay
            ↓
  P010 / HEVC Main10 NVENC
            ↓
        MP4 或 MKV
```

主要特点：

- 递归扫描 Grain 根目录中的 `.mov` Grain Plate；
- 支持真实 35mm、Super 35、16mm、Super 16、8mm 及自定义素材；
- Film Grain Strength 连续可调；
- 使用 Vulkan 路径完成 Grain 缩放与合成；
- 支持 LUT、Cinematic Style、反交错、自动电影帧率、字幕、OpenSVPFlow、MP4 / MKV 与多文件处理；
- HDR 输入可进入 Main10 HDR Preserve 工作流。

## Grain MOV 直接使用

扫描颗粒直接读取所选 MOV，不再生成或自动选用同名 HEVC 无损 MKV 缓存。
配置页只扫描 MOV 数量；已有缓存文件不会自动删除。

颗粒尺寸与合成画面一致时，跳过颗粒的 Vulkan 缩放；尺寸不同或尺寸探测失败时，
保留原有缩放流程。网上下载的 MOV 仍按同一流程兼容。

使用生成器时，可直接导出与目标画面匹配的 Full HD 或 4K UHD 灰底 ProRes MOV，
无需事先转码。P010 工作格式转换、帧率匹配及颗粒强度控制仍按原流程执行。

免费 Grain Plate 素材：

- [Film Grain Generator](https://github.com/rampageX/FilmGrain-Generator)：可以生成自己喜欢的颗粒效果文件，供 FGS 扫描颗粒模式使用。

- [TDCAT Free DCI 4K Film Grain Plates](https://tdcat.squarespace.com/downloads/filmgrain)
- [Cinema Tools 4K DCI 35mm Film Grain](https://www.cinematools.co/film-grain)
- [DylanJohn Film Grain](https://drive.google.com/file/d/1cog6ROibJaNNcp4krO6BeQm8_kBTy7Pc/view)
- [KestFilms Media - FILM GRAIN PACK](https://kestfilms.com/film-grain-pack)

推荐目录结构：

```text
D:\Film_Grain\
├─ CinemaTools\
├─ TDCAT-Light\
└─ TDCAT-Heavy\
```

## LUT 与 FGG 胶片联动

选择已启用的 LUT 后，主界面 LUT 名称旁可显示推荐颗粒数。点击推荐入口，从现有 Grain 根目录的匹配 MOV 中选择一个；此操作显式启用扫描颗粒模式，保留原强度。切换 LUT、仅查看推荐、无匹配或关闭 LUT 不会主动覆盖已选颗粒。所有版本由同一颗粒目录缓存提供，新增文件可从推荐菜单刷新。AV1 不重编码模式不提供像素颗粒联动。

- 独立映射表：`_LUT_Tools/FilmLut/film_stock_map.json`，以 FGG v2.5.1（`1aff6c5d6c21b7bf297938e86cb9092ed5a99de7`）Simulation 的 57 个型号为主索引，Classic 的 37 个型号为子集。不修改任何旧文件名、颗粒算法或配方结构。
- 只匹配确切胶片名称、核对后的别名、内置胶片配置和明确标记的近似别名。不同乳剂/速度不能仅凭名称相似合并。FGG 的中性灰和彩色 MOV 导出名保留引擎及尺寸等信息。Simulation 彩色 ProRes 4444（`_U140_Sim_..._Color4444[_Gain...][_序号].mov`，FGG 验收基线 `ece2dd6464ae0d6d8b37f18a83073d16512737d0`）与灰度板同等推荐，由用户明确选择；不额外修改混合算法或强度，也不自动优先彩色板。Alpha、未完成产物不自动推荐，其他手工命名素材仍能正常手选。
- LUT 标题旁的 `[?]` 始终提供只读 FGG 胶片目录（BW/C、NEG/REV、Classic/Unified 支持）。型号、类型和引擎支持直接从 FGG Fork 指定 Git 提交的三份模型 JSON 生成；更新时运行 `python tests/film_stock/sync_fgg_catalog.py --fgg-root <FGG checkout> --ref <FGG commit>`，CI 使用 `--check` 核对。运行时不联网。
- 历史 Simulation 文件名可省略尺寸、fps、编码标记，保留完整型号和 Uxxx_Sim 标识；Classic 至少保留尺寸或 fps；Overlay 仍须保留明确的非 Alpha 格式。
- Spektrafilm 的标准 1-LUT `bundle.json` 可用于识别同目录、明确列为 combined / input_rgb → output_rgb 的 CUBE 所对应负片。元数据仅用于推荐；不会改变 LUT 色彩空间转换、准入或 GPU 路线。Spektrafilm Rec.709 以 BT.1886 EOTF 编码，不能仅凭 Rec.709 字样等同于 FGS 原有 BT.709 输入编码。未验证的 LUT 不宣称兼容或替换现有内置资源。

## AV1 NVENC 扫描 Grain Plate

AV1 NVENC 的扫描 Grain Plate 直接合成至 P010 像素，复用 MOV 扫描、循环、缩放和连续强度调节。正式编码及预览编码已扩展至 Cinematic Frame、Resize/Crop、CPU/GPU LUT、Bilateral、色彩纠正、Grade、字幕、Classic Overlay、Expand Canvas、PQ/HLG Preserve（包括 PC Range 边框）与 HDR→SDR；支持符合各自能力条件的 OpenSVPFlow、EchoFG、FRUC Vulkan、NVEncC AI / FRUC 及 BWDIF CUDA / Vulkan、W3FDIF。先处理画面再按有效几何缩放 Plate，保留实际色彩信号和独立时钟；Vulkan 合成后直通 CUDA/AV1 Main10，沿用 IVF/remux 和音轨策略，不添加 AV1 metadata grain。需要 AV1 NVENC、Vulkan P010→CUDA 互操作能力、有效偶数尺寸、兼容纹理及可确定的有限时长；不静默转软编。高级 GPU 单帧混合预览仍按已验证范围使用，新增组合及未知时长素材的 EOF 安全准入见 [当前待办](todo/README.md)。

## H.264：x264 Grain

H.264 x264 Grain 与 HEVC 共用真实扫描 Grain、LUT、Cinematic Style、字幕、反交错、Field-rate、OpenSVPFlow 等前处理，只在最终编码器边界切换为 libx264。

默认编码：

```text
libx264
preset faster
tune grain（仅启用颗粒时自动附加）
VBR 单次
High Profile / yuv420p
```

高级设置可选择：

```text
Preset：Faster / Medium / Slow
码率模式：VBR 单次 / VBR 2-Pass / VBR 3-Pass
```

`3-Pass` 为高级可选模式，严格执行 Pass 1 → Pass 3 → Pass 2，沿用所有现有 x264 参数；默认仍为 VBR 单次，非默认输出追加 `_3PASS` 标识。

`2-Pass` 主要用于更精确地分配给定平均码率 / 文件大小，不是颗粒保留的必要条件。启用颗粒时FGS的x264路线自动附加`tune grain`；关闭颗粒时跳过此项，仍保留用户的preset与码率。

普通 H.264 主线尽量维持 10-bit 前处理，到最终编码边界再转换为兼容性更好的 8-bit High Profile；能力探测通过时使用 error-diffusion dither。

高级设置提供 **H.264 High10（实验）**。启用并通过能力检测后，最终编码使用：

```text
yuv420p10le
High 10 Profile
```

High10 更适合本地测试和高位深链路验证；浏览器、电视、硬件解码和部分平台兼容性明显低于普通 H.264 High，该开关仅作用于 x264 主输出。

## Digital Grain · Fast Noise

Digital Grain 是 AV1 / HEVC / x264 / H.264 NVENC 四条主线都可调用的通用**像素颗粒引擎**。它不依赖外部 Grain Plate，也不是 AV1 Film Grain metadata；颗粒在编码前直接烘焙进像素。

强度使用连续滑杆：

```text
0.10 – 1.00
```

默认 `0.55`。当前实测参考：

| 强度 | 观感 |
|---:|---|
| 0.30 | 轻微 |
| 0.40 | 轻 |
| 0.55 | 中等 |
| 0.68 | 约接近 HEVC CT35 85% 的颗粒存在感 |
| 0.75+ | 明显 / 偏重 |

SDR 路径使用约 1.333× 分辨率的 Fast Noise 生成、形态学整形、亮度相关 Mask 后回缩到输出分辨率；相比早期 GEQ 随机颗粒参考实现，在 1080p / 1440p 实测具有明显的滤镜性能优势。

普通 SDR HEVC NVENC 的兼容处理链默认使用 GPU Digital Grain：动态噪声、形态学整形、Cubic 缩小及亮度遮罩均在 GPU 合成，P010 直接经 Vulkan → CUDA 送入 NVENC。颗粒强度下方显示预计路线，实际以运行日志为准。PC/TV 与缺失色彩标签不构成额外准入限制；保留现有 8bit 中间处理与 Main10 输出策略。HDR、插帧、硬解、LUT／色彩纠正及其他尚未接入的处理链继续使用原算法。

HDR Preserve 下，AV1 / HEVC 使用 10-bit 亮度颗粒路径，只修改 Y 平面，U/V 色度保持不变。HDR 与 SDR 的强度数值不要求严格视觉等效，仍建议以最终画面观感微调。

## GPU Film Grain (FGSIM)

GPU Film Grain (FGSIM) 是另一条**像素烘焙型** Film Grain 路线，使用已验证的 GPU shader / Vulkan / libplacebo 工作流生成颗粒。

主界面仍使用统一的 **Film Grain Strength** 控件；内部将强度映射到已经验证的 Light 0.10 / Normal 0.15 / Medium 0.20 / Heavy 0.30 四档，而不是在界面上暴露三套独立算法。

FGSIM 与 BWDIF Vulkan 共用同一个 Vulkan filter device，避免重复创建 filter device。

## 像素颗粒强度与四档对比

颗粒四档预览自动随机选点，也可通过时间轴或精确时间重新选择片段。点击档位可应用颗粒强度。

Digital Grain、扫描颗粒文件及 FGSIM 直接调整各自原有算法，不再提供额外相对强度或增加正式编码的干净支路混合。旧配置的 PIXEL_GRAIN_STRENGTH 不再生效。

| 模式 | 强度控制 | 四格预览 |
|---|---|---|
| Digital Grain | 0.10–1.00，步进0.01；参考说明不变 | 0.25 / 0.50 / 0.75 / 1.00 |
| 扫描颗粒文件 | 10%–100%，步进5%；直接控制原有合成强度 | 25% / 50% / 75% / 100% |
| FGSIM | Light 0.10 / Normal 0.15 / Medium 0.20 / Heavy 0.30 | 四个实际预设 |

FGSIM 在任务执行前以实际 shader 检查 GPU 输出像素，优先选择可用的 NVIDIA Vulkan 设备；未通过检查时尝试默认设备，均失败则停止并提示日志位置。Vulkan 设备编号与 NVENC 编号互不对应，不再直接认定设备 0 可用于 FGSIM。

预览分别运行每档真实参数，不使用相对强度混合近似；保留时间轴、随机选点、1:1居中、原图对照及HDR显示转换。扫描颗粒四档均可应用，准确回填主界面；滑杆按5%步进保留25%和75%。像素颗粒预览从原视频准确解码选定时间点，使用时间戳归零的临时无损片段，避免关键帧复制切片造成的开头黑屏。扫描颗粒初始值为80%，FGSIM仍默认Medium 0.20。预览仅比较颗粒，不包含LUT、调色、插帧、字幕和电影画幅；实际输出的HDR策略保持原有规则。

## AV1 颗粒强度与四档对比

- AV1 的 Film Preset、Photon ISO、Grain Table 支持 `颗粒强度 %`，界面使用10%–100%的十档滑杆，默认100%；设置自动保存。AV1 普通编码与不重编码添加/替换共用同一缩放核心。数字颗粒、FGSIM、HEVC/x264/H.264 NVENC 使用上方各自的原生强度控制。
- 强度相对当前模型：如果加载的表本身已经弱化到 75%，再选择 50%，约相当于原始曲线幅度的 37.5%；百分比描述参数幅度，不保证主观观感线性。
- 选择一个 AV1 输入，启用颗粒并选择上述模式，点击颗粒区域的“预览”。输入 `HH:MM:SS` 起始时间，点击“生成四档”，同时比较15%、40%、70%、100%，可点击应用对应强度。
- 四格使用同一关键帧样本、相同采样帧及同一模型中的种子。点击档位标题将该百分比应用回主窗口；关闭窗口不修改选择。“查看原图”临时显示关闭源合成颗粒后的参考图；“1:1 中心”检查局部纹理。
- 起始点允许按关键帧提前，完成后显示实际起点。动态颗粒表按实际起点平移，并解析继承模型；遇到无法解析的表停止并报错。窗口显示最多 8 个间隔采样帧，用于纹理对比，不能据此判断音画同步或真实运动节奏。
- 此窗口只比较颗粒，不包含 LUT、调色、插帧或字幕；HDR 使用 Hable 转 SDR 显示，最终 HDR 效果仍需检查正式输出。它与进度条前的“预览编码（默认 30 秒）”是两个不同入口。
- 100% 保留原处理流程。外部 Grain Table 低于 100% 时，先缩放所选表的强度曲线，再一次应用颗粒，省去强度调整专用的模型提取和第二次视频流重写；正常编码、不重编码及四档预览共用表缩放逻辑。内置预设低于100%也使用完整原始表先缩放、再一次应用；Photon ISO低于100%时，符合条件的普通逐行SDR、无插帧编码（grav1synth 0.2.2）从实际clean码流小前缀生成模型，先缩放小表再整片apply一次；小模型或尺寸／颜色上下文不符时，在整片apply前沿用原路线。其它ISO分支保留原处理方式；视频像素不因此重新编码。小前缀准备有固定成本，短片不保证更快。

## 内置预设百分比强度
非100%的内置胶片预设使用与 grav1synth v0.2.2 一致的完整原始表，先缩放强度、再向视频应用一次；普通编码和不重编码添加/替换共用此路径。100%保留原 --preset 路径。预设四档预览直接使用完整原表生成各档，不再提取模型；ISO保留原处理。原始表压缩内置在程序中，无需安装额外表文件。更新 grav1synth 或自定义其内置预设时需同时核对这些表；本轮测试脚本比较14种预设的实际输出。

## 无色度模型的强度处理

AV1 颗粒百分比处理兼容 grav1synth inspect 对无色度颗粒平面输出的短零系数：仅补齐不参与渲染的色度零系数，保持事件时间、随机种子和有效 AR 系数；100% 仍走原路线。

## 为现有 AV1 免重编码添加或替换 Film Grain

输入列表只有一个 AV1 文件、媒体探测完成后，在编码方式中选择“AV1 不重编码 · 添加/替换胶片颗粒”。该模式固定启用颗粒，并禁用码率、速度、反交错、LUT、Cinematic等需要重新编码的功能。

没有 Film Grain metadata 时添加，已有时替换；视频流始终不重新编码。输出名称按已确认的源颗粒情况使用 `_ADDED` 或 `_REPLACED`，源颗粒情况未确认时使用 `_APPLIED`。连续应用会更新原颗粒标签。MKV 尽量保留源音频、字幕、附件、数据流、章节和元数据；MP4 按高级编码的音频策略复制兼容音轨或转 AAC（默认沿用 AAC 256 kbps），不保留字幕、附件和数据流。失败记录实际原因并清理未完成输出和任务临时文件。

### 自动快速处理与兼容流程

符合条件时直接让 grav1synth 读取源 MP4，或单视频流、零起点的 MKV/WebM（MKV 或 MP4 输出），省去整片 IVF 提取；随后沿用原来的源流映射和输出封装。MKV/WebM 支持 CFR/VFR，不套用 MP4 sample-table 检查。其它输入先提取 IVF，再添加/替换颗粒并封装。`compatibility` 表示选择了原处理流程，不表示任务失败。

| 颗粒模式 | 快速处理条件 |
|---|---|
| 内置预设 | 常规 MP4、视频零起点、均匀帧时间且无非零 composition offset 或复杂编辑列表；或单视频流、零起点的 MKV/WebM → MKV/MP4（CFR/VFR） |
| Photon ISO | 满足上述时间轴条件，并且开头四包 IVF 的尺寸、传递函数和色彩范围与源探测结果一致 |
| Grain Table | 满足上述时间轴条件，且表只有一个启用事件，从零开始并覆盖整个视频 |

MKV/WebM 多视频流、MP4 VFR、非零或未知起点、复杂编辑列表及动态外部颗粒表保留兼容流程。无重编码裁剪的 MP4 可能藏有播放器不显示的前置视频包；即使 FFprobe 显示起点为零，也不保证满足快速条件。选择关键帧重新裁样本可改善时间轴，但可能丢掉开头画面，不能用强制归零代替同步检查。

ISO 首次出现“核对原 IVF 色彩条件后选择处理路径”；后续 `fast` 或 `compatibility` 日志才是最终路径。缺少 FFprobe、核对失败/超时或色彩不一致时保留兼容流程。核对成功可在同一次 FGS 运行中复用，源文件、工具或探测色彩信息变化后重新核对，重启也会重新核对；不新增磁盘缓存。首次核对有开销，短视频不保证更快。

### 颗粒预览与输出检查

AV1 内置预设、ISO 和 Grain Table 四档预览均可使用其它编码的片源：先准确截取最多 40 帧、保持分辨率转为一段临时 AV1，四档共用这段基底。优先复用已检测到的 AV1 NVENC 能力；不支持时使用 libaom-av1 软件转换。AV1 片源继续使用原有复制路径。外部表按实际片段起点偏移，不修改原表；短片段编码仅用于颗粒比较，不代表最终编码画质，也不包含 LUT、插帧等主流程效果。

颗粒区域的“预览(右键切换模式)”左键打开对照预览，右键设置自动快速路径和完整颗粒检查，设置保存到配置文件。

预览打开后自动生成，左右使用同一帧比较无颗粒画面与实际解码合成的颗粒效果；最多显示八张采样图，支持滑块、播放和 1:1 中心裁切。默认跳过开头近黑帧，底部显示跳过数量；可关闭该项后重新生成。全黑内容会保留并提示，加载失败显示原因。HDR 预览仅为显示而转换，不改正式输出的 HDR 策略。预览复用 FFmpeg / libdav1d，不新增 Python 或 VapourSynth 依赖。

默认对内置预设、ISO 和静态表检查开头 sequence header；动态外部颗粒表保留完整输出检查。需要时可从预览按钮右键开启完整检查。任务日志记录各处理阶段耗时。

## AV1 颗粒烘焙与 H.264 上传母版

视频平台通常会重新编码上传文件，因此 AV1 Film Grain metadata 很可能无法继续保留。可选择独立 H.264 NVENC 主编码线；已有 AV1 也可使用下方独立颗粒烘焙工具。

### 将已有 AV1 的颗粒烘焙为兼容副本

输入列表旁的 **AV1 烘焙...** 是已有 AV1 成片的快捷转码入口，可将源内现有 AV1 Film Grain 合成进输出像素，转成 HEVC / H.264 MP4；没有 Film Grain metadata 时也可以直接转码，不额外制造颗粒。不调用 grav1synth 重新生成模型，也不应用主界面的插帧、LUT、调色、字幕、电影画幅或其它颗粒引擎设置。

可选 **HEVC NVENC Main10、H.264 NVENC 8-bit、CPU x265 Main10、CPU x264 8-bit**。各编码器使用独立的烘焙 CQ/CRF 或 VBR 参数，支持自动／手动码率，NVENC 的 Preset、Multipass、B 帧、B 参考、Lookahead、AQ 及 HEVC SFE 按对应真实能力显示／校验；x265/x264 高级项复用现有编码核心。x264 烘焙当前只支持单遍 8-bit，不开放不兼容的两遍／High10。编码器切换及重新打开窗口尽量保留各自参数。

支持偶数尺寸、逐行、4:2:0 8/10-bit AV1 输入。SDR 可输出上述四种编码；**HDR10 AV1 仅保留至 HEVC NVENC／x265 Main10**，不强制 HDR→SDR。源中已有的 PQ、BT.2020、Mastering Display、MaxCLL/MaxFALL 尽量保留，并在提交成片前核对实际 HEVC 码流；源缺失的静态信息不伪造。H.264 8-bit 路线不提供 HDR 保留。普通 SDR 的 BT.709 等明确色彩标签同样保留，缺失标签不擅自补齐。

软件解码默认使用 `libdav1d -filmgrain 1`。可勾选实验性 **NVDEC 硬解**：必须逐文件通过真实 CUDA 解码及短编码预检，失败不静默回退。HEVC NVENC Main10 支持 10-bit 源的 CUDA P010 路线，以及 8-bit 源经 `scale_cuda` 在 GPU 上 NV12→P010 转换；8-bit 提升为 10-bit 不增加原始细节，也不使 SDR 变成 HDR。CPU x265 的 NVDEC 路线仍限 10-bit 输入，H.264 8-bit 输出不接受 10-bit 源的 NVDEC 路线。NVDEC 与 libdav1d 的颗粒画面仍建议在相同编码设置下连续播放对比。

输出目录沿用全局设置，文件名包含 `_BAKED_`、编码器、Main10（若适用）、CQ／码率及 NVDEC（若启用）标识。默认音频为 AAC 256 kbps／双声道／48 kHz；原音频策略仍按设置处理。单／多文件沿用主界面队列计时、进度、详细记录开关、失败／取消清理；先编码到唯一临时文件，验证成功后才提交正式输出，不覆盖已有文件。HEVC NVENC 会先验证 `bf=4`，不支持时再预检 `bf=0`，两组均失败则停止，绝不自动切到其它编码器。

HEVC Main10 需要播放器具备 HEVC 10-bit 解码能力；Windows 系统播放器可能需要 HEVC 扩展，见 [Microsoft 支持说明](https://support.microsoft.com/en-us/windows/apps/photos/photos-app-video-editor-error-can-t-view-this-file-type)。MP4 `hvc1` 不保证所有浏览器、电视或二次转码平台都支持；上传平台未确认支持时优先选 H.264 High 8-bit/AAC。HEVC 质量与首尾同步需播放确认，有损输出不要求与源逐像素相同。

H.264 NVENC 使用真实参数预检，不可用时提示改选 x264，不静默降低参数或更换编码器；HEVC 的 B 帧兼容方案按上文单独验证。x264、x265 和 NVENC 输出均为有损编码，颗粒合成正确性与编码后的视觉保留需要分别验证。

## AV1 颗粒烘焙的自动码率

烘焙窗口按所选烘焙编码器、源分辨率和源帧率采用普通档推荐，不使用主界面的输出帧率或高动态选项。自动模式显示目标码率（kbps）；多文件目标不同时显示范围。VBR 实际平均码率可能与目标不同。

## 如何选择

**AV1 + grav1synth**  
适合重视低码率效率、批量处理，以及希望在较低码率下仍保留明显 Film Grain 的场景。Film Grain 由播放器解码时合成。

**HEVC + 真实扫描 Grain**  
适合重视真实 Grain Plate 质感、10-bit 主输出和 NVENC 编码速度的场景。

**H.264 x264 Grain**  
适合需要真实像素颗粒，同时更重视 H.264 平台兼容性和 `tune grain` 颗粒保留的场景。

**Digital Grain**  
适合不想准备 Grain Plate、希望直接使用连续强度控制和较高处理速度的场景。

**GPU Film Grain (FGSIM)**  
适合希望使用 GPU shader 路线生成颗粒的场景。

当前默认：

> **AV1 Main10 + grav1synth Film Grain，输出 MP4 / AAC 256k。**

需要上传到会二次转码的视频平台时，再额外生成一份将 Grain 烘焙到像素的 H.264 / AAC 上传母版。
