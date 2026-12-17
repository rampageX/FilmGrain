param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [switch]$SelfTest,
    [string]$Root,
    [string]$InputFile,
    [string]$Ffmpeg,
    [string]$Plate='',
    [string]$Lut='',
    [ValidateSet('r11-hlg-overlay-control','r11-hlg-overlay-plate','r11-hlg-expand-plate','r11-hlg-overlay-cpu')][string]$ExpectRoute='r11-hlg-overlay-control'
)
$ErrorActionPreference='Stop'
$source=Join-Path $PSScriptRoot 'RouteRuntimeAdapter.cs'
Add-Type -TypeDefinition ([IO.File]::ReadAllText($source))
$resolved=(Resolve-Path -LiteralPath $Exe).Path
if($SelfTest){[RouteRuntimeAdapter]::SelfTest($resolved);exit 0}
[RouteRuntimeAdapter]::Run($resolved,$Root,$InputFile,$Ffmpeg,$Plate,$Lut,$ExpectRoute)
