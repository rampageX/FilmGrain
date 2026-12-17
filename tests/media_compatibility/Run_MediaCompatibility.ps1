param([Parameter(Mandatory=$true)][string]$Exe, [Parameter(Mandatory=$true)][string]$Root,
    [Parameter(Mandatory=$true)][string]$InputFile,[Parameter(Mandatory=$true)][string]$Ffmpeg,
    [ValidateSet('MP4','MKV')][string]$Container, [switch]$Strict, [switch]$RejectValidation, [string]$QueueInput)
$ErrorActionPreference='Stop'
Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'MediaCompatibilityAudit.cs')))
if ($QueueInput) {
    [MediaCompatibilityAudit]::RunQueue((Resolve-Path -LiteralPath $Exe).Path,(Resolve-Path -LiteralPath $Root).Path,(Resolve-Path -LiteralPath $InputFile).Path,(Resolve-Path -LiteralPath $QueueInput).Path,(Resolve-Path -LiteralPath $Ffmpeg).Path)
} else {
    [MediaCompatibilityAudit]::Run((Resolve-Path -LiteralPath $Exe).Path,(Resolve-Path -LiteralPath $Root).Path,(Resolve-Path -LiteralPath $InputFile).Path,(Resolve-Path -LiteralPath $Ffmpeg).Path,$Container,[bool]$Strict,[bool]$RejectValidation)
}
