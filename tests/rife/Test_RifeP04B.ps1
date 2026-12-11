param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [string]$Root,
    [string]$InputFile,
    [string]$Ffmpeg,
    [string]$Worker,
    [string]$TensorRT,
    [string]$Target='60',
    [string]$Quality='22',
    [ValidateSet('MKV','MP4')][string]$Container='MKV',
    [int]$CancelMs=0
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version 2.0
if ([string]::IsNullOrWhiteSpace($Root)) { $Root=Join-Path $PSScriptRoot ('work-'+[guid]::NewGuid().ToString('N')) }
$null=[IO.Directory]::CreateDirectory($Root)
$oldTemp=$env:TEMP; $oldTmp=$env:TMP
try {
    $env:TEMP=$Root; $env:TMP=$Root
    if (-not ('RifeP04BAudit' -as [type])) { Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RifeP04BAudit.cs'))) }
    $exePath=(Get-Item -LiteralPath $Exe).FullName
    if ([string]::IsNullOrWhiteSpace($InputFile)) { [RifeP04BAudit]::Contract($exePath,$Root); return }
    $media=(Get-Item -LiteralPath $InputFile).FullName
    $ff=(Get-Item -LiteralPath $Ffmpeg).FullName
    $runtime=(Get-Item -LiteralPath $Worker).FullName
    $trt=(Get-Item -LiteralPath $TensorRT).FullName
    $result=[RifeP04BAudit]::Run($exePath,$Root,$media,$ff,$runtime,$trt,$Target,$Quality,$Container,$CancelMs)
    if ($result) {
        $probe=Join-Path ([IO.Path]::GetDirectoryName($ff)) 'ffprobe.exe'
        & $probe -v error -show_streams -show_format -show_chapters -of json $media | Set-Content -LiteralPath (Join-Path $Root 'Source.json') -Encoding UTF8
        if ($LASTEXITCODE -ne 0) { throw 'Source report probe failed' }
        & $probe -v error -show_streams -show_format -show_chapters -of json $result | Set-Content -LiteralPath (Join-Path $Root 'Output.json') -Encoding UTF8
        if ($LASTEXITCODE -ne 0) { throw 'Output report probe failed' }
        Write-Host "Output: $result"
    }
} finally { $env:TEMP=$oldTemp; $env:TMP=$oldTmp }
