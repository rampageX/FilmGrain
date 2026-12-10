[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$RuntimeRoot,
    [Parameter(Mandatory=$true)][string]$Destination,
    [Parameter(Mandatory=$true)][ValidatePattern('^\d+(?:\.\d+){2,3}$')][string]$Version
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2.0
Add-Type -AssemblyName System.IO.Compression.FileSystem
$svp = Join-Path $RuntimeRoot '_OpenSVPFlow'
$source = Join-Path $svp 'CorrespondingSource'
$recordPath = Join-Path $source 'correspondence.json'
$notice = Join-Path $svp 'SourceNotices'
if (Test-Path -LiteralPath $notice) { throw 'Unexpected preexisting source notices.' }
$record = [IO.File]::ReadAllText($recordPath) | ConvertFrom-Json
$expected = @{}
foreach ($prop in $record.files.PSObject.Properties) {
    $rel = [string]$prop.Name
    if ($rel -match '(^/|\\|:|(^|/)\.\.?(/|$))' -or $prop.Value -notmatch '^[a-fA-F0-9]{64}$' -or $expected.ContainsKey($rel)) { throw ('Invalid correspondence entry: ' + $rel) }
    $expected[$rel] = [string]$prop.Value
}
if ($expected.Count -eq 0) { throw 'Empty source inventory.' }
if (@(Get-ChildItem -LiteralPath $source -Force -Recurse | Where-Object { ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 }).Count) { throw 'Unexpected source reparse point.' }
$expected['correspondence.json'] = (Get-FileHash -LiteralPath $recordPath -Algorithm SHA256).Hash
$pending = $Destination + '.' + [guid]::NewGuid().ToString('N') + '.tmp'
try {
    [IO.Compression.ZipFile]::CreateFromDirectory($source, $pending, [IO.Compression.CompressionLevel]::Optimal, $true)
    $archive = [IO.Compression.ZipFile]::OpenRead($pending)
    try {
        $seen = @{}
        $sha = [Security.Cryptography.SHA256]::Create()
        try {
            foreach ($entry in $archive.Entries) {
                if (-not $entry.Name) { continue }
                $name = $entry.FullName.Replace('\','/')
                if (-not $name.StartsWith('CorrespondingSource/', [StringComparison]::Ordinal)) { throw ('Unexpected ZIP entry: ' + $name) }
                $rel = $name.Substring('CorrespondingSource/'.Length)
                if ($seen.ContainsKey($rel) -or -not $expected.ContainsKey($rel)) { throw ('Unexpected source ZIP entry: ' + $rel) }
                $stream = $entry.Open()
                try { $actual = [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','') } finally { $stream.Dispose() }
                if ($actual -ine $expected[$rel]) { throw ('Source ZIP hash mismatch: ' + $rel) }
                $seen[$rel] = $true
            }
        } finally { $sha.Dispose() }
        if ($seen.Count -ne $expected.Count) { throw 'Incomplete corresponding source ZIP.' }
    } finally { $archive.Dispose() }
    [IO.Directory]::CreateDirectory($notice) | Out-Null
    Copy-Item -LiteralPath $recordPath -Destination (Join-Path $notice 'correspondence.json')
    foreach ($name in @('VapourSynth-R82','BestSource-R21')) {
        $licenses = Join-Path (Join-Path $source $name) 'licenses'
        if (-not (Test-Path -LiteralPath $licenses -PathType Container)) { throw ('Required license directory missing: ' + $name) }
        $target = Join-Path $notice $name
        [IO.Directory]::CreateDirectory($target) | Out-Null
        Copy-Item -LiteralPath $licenses -Destination (Join-Path $target 'licenses') -Recurse
    }
    $name = [IO.Path]::GetFileName($Destination)
    $hash = (Get-FileHash -LiteralPath $pending -Algorithm SHA256).Hash.ToLowerInvariant()
    $url = 'https://github.com/rampageX/FilmGrain/releases/download/v' + $Version + '/' + $name
    $text = @(
        'OpenSVPFlow complete third-party corresponding source (separate free download):',
        $url,
        ('SHA256: ' + $hash),
        'The adjacent correspondence.json identifies exact source and binary hashes.',
        'Copyright and license notices are included in Stable.',
        'Keep the source archive available for as long as the corresponding binaries are offered.'
    ) -join [Environment]::NewLine
    [IO.File]::WriteAllText((Join-Path $notice 'SOURCE_DOWNLOAD.txt'), $text + [Environment]::NewLine, (New-Object Text.UTF8Encoding($false)))
    Move-Item -LiteralPath $pending -Destination $Destination -Force
    Remove-Item -LiteralPath $source -Recurse -Force
    Write-Host ('[FGS] Verified separate corresponding source ZIP: ' + $Destination)
} finally {
    if (Test-Path -LiteralPath $pending) { Remove-Item -LiteralPath $pending -Force }
}
