param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [string]$Root,
    [string]$InputFile,
    [string]$Ffmpeg,
    [string]$Plate='',
    [string]$Lut='',
    [ValidateSet('r16c-601-digital','r16c-601-digital-expand','r16c-601-lut-sub','r16c-601-plate-sub','r16c-601-digital-sub','r16c-601-lut-sub-expand','r16c-601-plate-sub-expand','r16c-601-digital-sub-expand')][string]$ExpectRoute
)
$ErrorActionPreference='Stop'
$source=Join-Path $PSScriptRoot 'RouteRuntimeAdapter.cs'
Add-Type -TypeDefinition ([IO.File]::ReadAllText($source))
$env:FGS_S4_GPU_BORDER='1'
Remove-Item Env:FGS_S4_GPU_FFMPEG -ErrorAction SilentlyContinue
Remove-Item Env:FGS_RL_R07_HWD_PRODUCTION -ErrorAction SilentlyContinue
Remove-Item Env:FGS_RL_R07_HWD_DIAGNOSTIC -ErrorAction SilentlyContinue
[RouteRuntimeAdapter]::Run((Resolve-Path -LiteralPath $Exe).Path,$Root,$InputFile,$Ffmpeg,$Plate,$Lut,$ExpectRoute)
