# Film Grain Studio

English · [简体中文](README.zh-CN.md)

> **Film Grain Studio v5.10.0 · Stable** is a Windows video-processing tool for adding film grain, adjusting color and framing, and encoding videos in batches. See [CHANGELOG.md](CHANGELOG.md) for version history.

<table>
  <tr>
    <td width="50%" align="center"><a href="images/Film_Grain_Studio.jpg"><img src="images/Film_Grain_Studio.jpg" width="100%" alt="Film Grain Studio light interface"></a></td>
    <td width="50%" align="center"><a href="images/Film_Grain_Studio_Dark.jpg"><img src="images/Film_Grain_Studio_Dark.jpg" width="100%" alt="Film Grain Studio dark interface"></a></td>
  </tr>
</table>

Download and extract the Stable ZIP from [Releases](https://github.com/rampageX/FilmGrain/releases/latest), launch Classic (`FilmGrain_Studio.exe`) or Compact (`FilmGrain_Studio_Compact.exe`), configure the dependencies as prompted on first launch, and drag in your videos to get started.

<a name="功能"></a>
## Features

**Encoding and muxing** supports hardware and CPU encoding of AV1, HEVC and H.264, MP4 and MKV output at a target quality or bitrate, audio-track retention and transcoding, and subtitle burn-in.

<a name="hevc真实扫描-grain-plate"></a>

**Film grain** offers film presets, ISO, Grain Tables, real scanned Grain Plates, digital grain and GPU grain. The Grain Workshop extracts grain models from video, previews and selects segments, and transfers them to other videos. Existing AV1 videos can have grain parameters added or replaced without re-encoding, or have decoded grain baked into the picture. [Scanned grain documentation](docs/FGS_Grain.md#hevc真实扫描-grain-plate)

<a name="lut-gallery-与-film-look"></a>

**LUTs and color correction** lets you select LUTs from the gallery or use the LUT Workshop to adjust color, apply classic film looks, and save custom LUTs. [LUT Gallery documentation](docs/FGS_Video_Processing.md#lut-gallery-与-film-look)

**HDR** preserves HDR10 or HLG on compatible paths and converts HDR to SDR. Devices supporting TrueHDR can convert SDR to HDR.

**Deinterlacing and frame interpolation** converts interlaced footage to progressive video and increases frame rates using OpenSVPFlow, EchoFG, FRUC or NVEncC AI.

**Preprocessing and film borders** supports denoising, cropping, resizing and cinematic aspect ratios. Film borders can overlay or expand the canvas and come in static, animated and custom styles.

**Preview** provides four-way grain and LUT comparisons, advanced single-frame GPU adjustment and short encoded previews, so you can confirm results before processing the full video.

**Batch processing** applies the same settings to multiple videos or configures each individually. Save frequently used presets and view encoding progress and task logs.

<a name="技术文档"></a>
## Technical Documentation

[Installation and workflow](docs/FGS_Usage_and_Setup.md) · [Encoding, audio and muxing](docs/FGS_Encoding.md) · [Film grain](docs/FGS_Grain.md) · [Video processing](docs/FGS_Video_Processing.md)
