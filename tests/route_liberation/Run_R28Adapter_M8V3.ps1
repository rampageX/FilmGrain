param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [string]$Root,[string]$InputFile,[string]$Ffmpeg,[string]$Grav='',[string]$Lut,[string]$Nvenc='',
    [Parameter(Mandatory=$true)][ValidatePattern('^r28-')][string]$ExpectRoute
)
$ErrorActionPreference='Stop'
$source=Join-Path $PSScriptRoot 'RouteRuntimeAdapter.cs'
Add-Type -TypeDefinition ([IO.File]::ReadAllText($source))
$env:FGS_RL_R18_GRAV=$Grav
$env:FGS_RL_R12_NVENC_DIR=$Nvenc
Remove-Item Env:FGS_S4_GPU_FFMPEG -ErrorAction SilentlyContinue
Remove-Item Env:FGS_RL_R07_HWD_PRODUCTION -ErrorAction SilentlyContinue
Remove-Item Env:FGS_RL_R07_HWD_DIAGNOSTIC -ErrorAction SilentlyContinue
[RouteRuntimeAdapter]::Run((Resolve-Path -LiteralPath $Exe).Path,$Root,$InputFile,$Ffmpeg,'',$Lut,$ExpectRoute)
