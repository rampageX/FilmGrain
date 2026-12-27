[CmdletBinding()]
param([string]$RepositoryRoot = (Join-Path $PSScriptRoot '../..'))
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2.0
$RepositoryRoot = [IO.Path]::GetFullPath($RepositoryRoot)
$utf8 = New-Object System.Text.UTF8Encoding($false)
$synchronizer = Join-Path $RepositoryRoot '.github/release/sync_native_version.ps1'
$metadataBuilder = Join-Path $RepositoryRoot '.github/release/build_release.ps1'
$tokens = $null
$parseErrors = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile($metadataBuilder,[ref]$tokens,[ref]$parseErrors)
if ($parseErrors.Count) { throw 'Release builder has PowerShell syntax errors.' }
$fn = $ast.Find({param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Test-ReleaseMetadata'},$true)
if ($null -eq $fn) { throw 'Release metadata validator not found.' }
. ([scriptblock]::Create($fn.Extent.Text))
function Write-Fixture([string]$Relative,[string]$Text) {
    $path = Join-Path $fixture $Relative
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
    [IO.File]::WriteAllText($path,$Text,$utf8)
}
function Read-Fixture([string]$Relative) {
    return [IO.File]::ReadAllText((Join-Path $fixture $Relative))
}
function New-Fixture {
    $script:fixture = Join-Path ([IO.Path]::GetTempPath()) ('FGS release & (中) ' + [guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($fixture)
    Write-Fixture '.github/release/version.txt' '5.7.2'
    Write-Fixture '.github/release/RELEASE_NOTES.md' '# old'
    Write-Fixture 'dotnet/FilmGrain_Studio_NET_Preview.cs' @'
internal const string ReleaseVersion = "5.7.2";
internal const string FileReleaseVersion = "5.7.2.0";
internal const string BuildLabel = "Stable";
private const string TestBuild = Program.BuildLabel;
'@
    Write-Fixture 'README.md' "# Film Grain Studio`n`n> **Film Grain Studio v5.7.2 · Stable** English"
    Write-Fixture 'README.zh-CN.md' "# Film Grain Studio`n`n> **Film Grain Studio v5.7.2 · Stable** 中文"
    Write-Fixture 'README_FilmGrain_Studio.txt' '当前产品版本：v5.7.2；构建 Stable。'
    Write-Fixture 'README_Toolkit.txt' '当前产品版本：v5.7.2；构建 Stable。'
    Write-Fixture 'STABLE_BASELINE.txt' "Film Grain Studio formal stable baseline`n`nBaseline:`nv5.7.2`nSupersedes:`nv5.7.1"
    Write-Fixture 'CHANGELOG.md' "## v5.7.3 — New`n`n- English update`n`n## v5.7.2 — Previous`n`n- Previous English`n"
    Write-Fixture 'CHANGELOG.zh-CN.md' "## v5.7.3 — 更新`n`n- 中文更新`n`n## v5.7.2 — 上一版`n`n- 历史中文`n"
}
function Remove-Fixture {
    if ($fixture -and (Test-Path -LiteralPath $fixture)) { Remove-Item -LiteralPath $fixture -Recurse -Force }
}
function Expect-SyncFailure([string]$Name,[string]$Version) {
    $before = @{}
    foreach ($file in Get-ChildItem -LiteralPath $fixture -Recurse -File -Force) {
        $before[$file.FullName] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    }
    $failed = $false
    try { & $synchronizer -RepositoryRoot $fixture -Version $Version } catch { $failed = $true }
    if (-not $failed) { throw "$Name did not fail." }
    foreach ($file in Get-ChildItem -LiteralPath $fixture -Recurse -File -Force) {
        if (-not $before.ContainsKey($file.FullName) -or $before[$file.FullName] -ne (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash) {
            throw "$Name changed metadata before failing: $($file.FullName)"
        }
        $before.Remove($file.FullName)
    }
    if ($before.Count -ne 0) { throw "$Name deleted metadata before failing." }
    Write-Host "PASS $Name"
}
New-Fixture
try {
    & $synchronizer -RepositoryRoot $fixture -Version '5.7.3'
    Test-ReleaseMetadata -Root $fixture -ReleaseVersion '5.7.3'
    $notes = Read-Fixture '.github/release/RELEASE_NOTES.md'
    if ($notes -notmatch '(?s)## English\s+- English update\s+## 简体中文\s+- 中文更新' -or $notes -match 'Previous English|历史中文') { throw 'Wrong release-note language order or section contents.' }
    foreach ($name in @('README.md','README.zh-CN.md')) {
        if ((Read-Fixture $name) -notmatch '\*\*Film Grain Studio v5\.7\.3 · Stable\*\*') { throw "README version not synchronized: $name" }
    }
    Write-Host 'PASS bilingual release and README synchronization'
    $failed = $false
    Write-Fixture '.github/release/RELEASE_NOTES.md' "# Film Grain Studio v5.7.3`n`n## English`n`n- English update"
    try { Test-ReleaseMetadata -Root $fixture -ReleaseVersion '5.7.3' } catch { $failed = $true }
    if (-not $failed) { throw 'Builder accepted monolingual notes.' }
    Write-Host 'PASS builder rejects monolingual notes'
} finally { Remove-Fixture }
foreach ($case in @('missing','duplicate','empty','missing-readme')) {
    New-Fixture
    try {
        switch ($case) {
            'missing' { Write-Fixture 'CHANGELOG.zh-CN.md' "## v5.7.2 — 上一版`n`n- 历史中文" }
            'duplicate' { Write-Fixture 'CHANGELOG.zh-CN.md' "## v5.7.3 — 更新`n- 中文更新`n## v5.7.3 — 重复`n- 重复条目" }
            'empty' { Write-Fixture 'CHANGELOG.zh-CN.md' "## v5.7.3 — 更新`n`n## v5.7.2 — 上一版`n- 历史中文" }
            'missing-readme' { Remove-Item -LiteralPath (Join-Path $fixture 'README.zh-CN.md') }
        }
        Expect-SyncFailure $case '5.7.3'
    } finally { Remove-Fixture }
}
New-Fixture
try {
    & $synchronizer -RepositoryRoot $fixture -Version '5.7.2'
    Test-ReleaseMetadata -Root $fixture -ReleaseVersion '5.7.2'
    Write-Host 'PASS same-version retry'
} finally { Remove-Fixture }
New-Fixture
try {
    Write-Fixture 'CHANGELOG.md' "## Unreleased cumulative changes`n`n- Pending English"
    Write-Fixture 'CHANGELOG.zh-CN.md' "## 未发布累计修订`n`n- 待发中文"
    & $synchronizer -RepositoryRoot $fixture -Version '5.7.3'
    Test-ReleaseMetadata -Root $fixture -ReleaseVersion '5.7.3'
    if ((Read-Fixture '.github/release/RELEASE_NOTES.md') -notmatch '(?s)## English\s+- Pending English\s+## 简体中文\s+- 待发中文') { throw 'Pending bilingual section was not synchronized.' }
    Write-Host 'PASS bilingual pending section'
} finally { Remove-Fixture }
# Check actual committed metadata too; no writes to the repository.
$actualVersion = [IO.File]::ReadAllText((Join-Path $RepositoryRoot '.github/release/version.txt')).Trim()
Test-ReleaseMetadata -Root $RepositoryRoot -ReleaseVersion $actualVersion
$versionPattern = '(?m)^##[ \t]+v(?<version>\d+(?:\.\d+)+)(?=[ \t\r\n]|$)'
$enVersions = @([regex]::Matches([IO.File]::ReadAllText((Join-Path $RepositoryRoot 'CHANGELOG.md')),$versionPattern) | ForEach-Object { $_.Groups['version'].Value })
$zhVersions = @([regex]::Matches([IO.File]::ReadAllText((Join-Path $RepositoryRoot 'CHANGELOG.zh-CN.md')),$versionPattern) | ForEach-Object { $_.Groups['version'].Value })
if (($enVersions -join ',') -cne ($zhVersions -join ',')) { throw 'Bilingual changelog version order differs.' }
Write-Host 'PASS current repository release metadata'
