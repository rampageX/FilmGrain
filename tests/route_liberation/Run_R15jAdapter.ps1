param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [string]$Root,
    [string]$InputFile,
    [string]$Ffmpeg,
    [string]$Plate='',
    [string]$Lut='',
    [ValidateSet('r15j-pc-grade-plate-cpu','r15j-pc-grade-digital-gpu','r15j-tv-grade-digital-cpu')][string]$ExpectRoute
)
$ErrorActionPreference='Stop'
$source=Join-Path $PSScriptRoot 'RouteRuntimeAdapter.cs'
Add-Type -TypeDefinition ([IO.File]::ReadAllText($source))
$env:FGS_S4_GPU_BORDER='1'
Remove-Item Env:FGS_S4_GPU_FFMPEG -ErrorAction SilentlyContinue
Remove-Item Env:FGS_RL_R07_HWD_PRODUCTION -ErrorAction SilentlyContinue
Remove-Item Env:FGS_RL_R07_HWD_DIAGNOSTIC -ErrorAction SilentlyContinue
[RouteRuntimeAdapter]::Run((Resolve-Path -LiteralPath $Exe).Path,$Root,$InputFile,$Ffmpeg,$Plate,$Lut,$ExpectRoute)
