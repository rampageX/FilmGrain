$ErrorActionPreference = 'Stop'
$env:FGS_PLATE_UI_PACKAGE = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
function Find-Tool([string]$Preferred, [string]$Name) {
    if (Test-Path -LiteralPath $Preferred -PathType Leaf) { return $Preferred }
    $tool = Get-Command $Name -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($tool -and $tool.Source -notlike '*\WindowsApps\*') { return $tool.Source }
    throw ('Missing tool: ' + $Name + '. Expected at ' + $Preferred)
}
$env:FGS_PLATE_UI_FFMPEG = Find-Tool 'E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe' 'ffmpeg.exe'
$env:FGS_PLATE_UI_GRAV = Find-Tool 'E:\EnCoder\FFMpeg\grav1synth\grav1synth.exe' 'grav1synth.exe'
$env:FGS_PLATE_UI_NVENC = Find-Tool 'E:\EnCoder\FFMpeg\NVEncC\NVEncC64.exe' 'NVEncC64.exe'
$python = Find-Tool 'D:\msys64\ucrt64\bin\python.exe' 'python.exe'
$runner = Join-Path $PSScriptRoot 'av1_plate_preview_J7V4.py'
& $python $runner
exit $LASTEXITCODE
