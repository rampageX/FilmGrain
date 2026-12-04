param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [switch]$SelfTest,
    [switch]$PlateEof,
    [switch]$CancelPlateEof,
    [string]$Root,
    [string]$InputFile,
    [string]$Ffmpeg,
    [string]$Plate='',
    [string]$Lut='',
    [switch]$Av1Copy,
    [string]$Grav='',
    [string]$Av1CopyMode='PRESET',
    [string]$Av1CopyTable='',
    [string]$Av1CopyStrength='100',
    [string]$Av1CopyAction='ADDED',
    [ValidateSet('MKV','MP4')][string]$Av1CopyContainer='MKV',
    [ValidateSet('COPY','SMART','AAC','FGS')][string]$Av1CopyAudio='COPY',
    [ValidateSet('any','plate-direct','plate-existing','lut-cpu','lut-gpu','lut-plate-cpu','lut-plate-gpu','hdr-existing','hdr-direct','hdr-pc-overlay','hdr-tv-overlay','hdr-hlg-pc-overlay','hdr-hlg-tv-overlay','r21-ai-pc-overlay','r21-ai-tv-overlay','r03-fruc-grade','r03-cpu-tone-grade','r04-hevc','r04-h264','r04-hevc-fruc','r04-h264-fruc','r04-hevc-grade','r04-hdr-grade-fruc','r04-av1','r04-av1-fruc','r04-av1-hdr','r04-av1-hdr-fruc','r04-av1-grade-cpu','r04-av1-grade-gpu-fruc','r04-av1-hdr-grade-cpu','r04-av1-hdr-grade-gpu-fruc','r04-av1-hdr-resize-grade-cpu','r04-av1-hdr-resize-grade-gpu-fruc','r04-av1-hdr-resize-grade-crop-gpu-fruc','r04-av1-hdr-grade-standalone-crop-gpu-fruc','r04-av1-hdr-grade-bars-sub-gpu-fruc','r09-hevc-hdr-grain','r09-av1-hdr-grain','r09-hevc-hdr-plate','r09-hevc-hdr-plate-resize-lut','r10-hevc-plate','r10-h264-plate','r10-x264-plate','r10-hevc-plate-lut','r10-hevc-plate-fruc','r10-h264-plate-fruc','r10-hevc-plate-hdr','r10-hevc-plate-field','r10-hevc-plate-vfr')][string]$ExpectRoute='any'
)
$ErrorActionPreference='Stop'
$source=Join-Path $PSScriptRoot 'RouteRuntimeAdapter.cs'
Add-Type -TypeDefinition ([IO.File]::ReadAllText($source))
$resolved=(Resolve-Path -LiteralPath $Exe).Path
if($SelfTest){[RouteRuntimeAdapter]::SelfTest($resolved);exit 0}
if($Av1Copy){[RouteRuntimeAdapter]::RunAv1Copy($resolved,$Root,$InputFile,$Ffmpeg,$Grav,$Av1CopyMode,$Av1CopyTable,$Av1CopyStrength,$Av1CopyAction,$Av1CopyContainer,$Av1CopyAudio);exit 0}
if($PlateEof -and $CancelPlateEof){throw 'Choose one AV1 Plate EOF scenario.'}
$route=$ExpectRoute
if($PlateEof){$route='r18-av1-plate-eof'}
if($CancelPlateEof){$route='r18-av1-plate-eof-cancel'}
[RouteRuntimeAdapter]::Run($resolved,$Root,$InputFile,$Ffmpeg,$Plate,$Lut,$route)
