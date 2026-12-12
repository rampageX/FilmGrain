param([Parameter(Mandatory=$true)][string]$CaseJson)
$ErrorActionPreference='Stop'
Set-StrictMode -Version 2.0
$c=Get-Content -LiteralPath $CaseJson -Raw | ConvertFrom-Json
$dir=[string]$c.Dir
$oldTemp=$env:TEMP; $oldTmp=$env:TMP
try {
    $env:TEMP=[string]$c.SessionTemp; $env:TMP=$env:TEMP
    [Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
    Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RifeP04BAudit.cs')))
    $settings=[System.Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($p in $c.Settings.PSObject.Properties) { $settings.Add($p.Name,[string]$p.Value) }
    $outputs=[RifeP04BAudit]::RunF([string]$c.Exe,[string]$c.AppRoot,$dir,[string[]]@($c.Inputs),
        [string]$c.Stable,[string]$c.Special,[string]$c.Worker,[string]$c.TensorRT,[string]$c.Grav,
        [string]$c.Mode,$settings,[string]$c.Table,[string]$c.Reject,[int]$c.CancelMs,[bool]$c.Queue)
    ConvertTo-Json -InputObject @($outputs) -Depth 3 | Set-Content -LiteralPath (Join-Path $dir 'Outputs.json') -Encoding UTF8
    exit 0
} catch {
    $null=[IO.Directory]::CreateDirectory($dir)
    $_ | Out-String | Set-Content -LiteralPath (Join-Path $dir 'Failure.txt') -Encoding UTF8
    Write-Host $_ -ForegroundColor Red
    exit 1
} finally { $env:TEMP=$oldTemp; $env:TMP=$oldTmp }
