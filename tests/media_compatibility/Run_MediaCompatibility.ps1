param([Parameter(Mandatory=$true)][string]$Exe, [Parameter(Mandatory=$true)][string]$Root,
    [Parameter(Mandatory=$true)][string]$InputFile,[Parameter(Mandatory=$true)][string]$Ffmpeg,
    [ValidateSet('MP4','MKV')][string]$Container)
$ErrorActionPreference='Stop'
Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'MediaCompatibilityAudit.cs')))
[MediaCompatibilityAudit]::Run((Resolve-Path -LiteralPath $Exe).Path,(Resolve-Path -LiteralPath $Root).Path,(Resolve-Path -LiteralPath $InputFile).Path,(Resolve-Path -LiteralPath $Ffmpeg).Path,$Container)
