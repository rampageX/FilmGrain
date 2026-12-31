param([string]$Exe,[string]$Root,[string]$InputFile,[string]$Ffmpeg,[string]$Mode,[string]$OptionsFile,[switch]$Reject,[string]$SpecialFfmpeg,[switch]$PlanOnly,[string]$GrainMode,[string]$GrainTable)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
[void](New-Item -ItemType Junction -Path (Join-Path $Root '_OpenSVPFlow') -Target ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../_OpenSVPFlow'))))
[void](New-Item -ItemType Junction -Path (Join-Path $Root '_MVUtensils') -Target ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../_MVUtensils'))))
Add-Type -Path @((Join-Path $PSScriptRoot '../media_compatibility/MediaCompatibilityAudit.cs'),(Join-Path $PSScriptRoot 'MvuProductionAudit.cs'))
[MvuProductionAudit]::Run($Exe,$Root,$InputFile,$Ffmpeg,$Mode,[IO.File]::ReadAllText($OptionsFile),[bool]$Reject,$SpecialFfmpeg,[bool]$PlanOnly,$GrainMode,$GrainTable)
