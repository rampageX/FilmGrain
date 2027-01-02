# Film Grain Studio

[English](README.md) · 简体中文

> **Film Grain Studio v5.10.0 · Stable** 是一款 Windows 视频处理工具，可为视频添加胶片颗粒、调整色彩和画幅，并批量编码输出。版本记录见 [CHANGELOG.md](CHANGELOG.zh-CN.md)。

<table>
  <tr>
    <td width="50%" align="center"><a href="images/Film_Grain_Studio.jpg"><img src="images/Film_Grain_Studio.jpg" width="100%" alt="Film Grain Studio 浅色界面"></a></td>
    <td width="50%" align="center"><a href="images/Film_Grain_Studio_Dark.jpg"><img src="images/Film_Grain_Studio_Dark.jpg" width="100%" alt="Film Grain Studio 深色界面"></a></td>
  </tr>
</table>

从 [Releases](https://github.com/rampageX/FilmGrain/releases/latest) 下载并解压 Stable ZIP，打开 Classic（`FilmGrain_Studio.exe`）或 Compact（`FilmGrain_Studio_Compact.exe`），按首次运行提示配置依赖，再拖入视频开始。

## 功能

**编码与封装**支持 AV1、HEVC、H.264 的硬件或 CPU 编码，可按目标质量或码率输出 MP4、MKV，并设置音轨保留、转码和字幕烧录。

<a name="hevc真实扫描-grain-plate"></a>

**胶片颗粒**可选胶片预设、ISO、Grain Table、真实扫描 Grain Plate、数字颗粒及 GPU 颗粒。颗粒工坊可从视频提取颗粒模型，预览、选段并移植到其他视频。已有 AV1 视频可以免重编码添加或替换颗粒参数，也可将解码后的颗粒烘焙进画面。[扫描颗粒说明](docs/FGS_Grain.zh-CN.md#hevc真实扫描-grain-plate)

<a name="lut-gallery-与-film-look"></a>

**LUT 与色彩纠正**可在图库挑选 LUT，也可在 LUT 工坊调整色彩、套用经典胶片风格并保存自定义 LUT。[LUT 图库说明](docs/FGS_Video_Processing.zh-CN.md#lut-gallery-与-film-look)

**HDR**支持在兼容路线保留 HDR10 或 HLG，也可把 HDR 转为 SDR。支持 TrueHDR 的设备可把 SDR 转为 HDR。

**反交错与插帧**可把隔行素材转为逐行视频，也可用 OpenSVPFlow、EchoFG、FRUC 或 NVEncC AI 提高帧率。

**前处理与胶片边框**支持降噪、裁剪、缩放和电影画幅。胶片边框可覆盖或扩展画面，支持静态、动态及自定义样式。

**预览**提供颗粒和 LUT 的四档对照、高级 GPU 单帧调整及短片编码预览，方便在处理整片前确认效果。

**批量处理**可给整批视频套用相同设置，也可逐个配置。支持保存常用预设、查看编码进度和任务日志。

## 技术文档

[安装与工作流](docs/FGS_Usage_and_Setup.zh-CN.md) · [编码、音轨与封装](docs/FGS_Encoding.zh-CN.md) · [胶片颗粒](docs/FGS_Grain.zh-CN.md) · [画面处理](docs/FGS_Video_Processing.zh-CN.md)
