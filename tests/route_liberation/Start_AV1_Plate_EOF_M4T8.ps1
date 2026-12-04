$ErrorActionPreference = 'Stop'
$python = 'D:\msys64\ucrt64\bin\python.exe'
$ffmpeg = 'E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe'
if (-not (Test-Path -LiteralPath $python -PathType Leaf)) { throw "Python missing: $python" }
if (-not (Test-Path -LiteralPath $ffmpeg -PathType Leaf)) { throw "FFmpeg missing: $ffmpeg" }
& $python (Join-Path $PSScriptRoot 'av1_plate_eof_M4T8.py') --ffmpeg $ffmpeg
exit $LASTEXITCODE
