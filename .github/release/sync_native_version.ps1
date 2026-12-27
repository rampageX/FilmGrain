[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$RepositoryRoot,
    [Parameter(Mandatory=$true)][ValidatePattern('^\d+(?:\.\d+){2,3}$')][string]$Version
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2.0
$RepositoryRoot = [IO.Path]::GetFullPath($RepositoryRoot)
$crlf = [char]13 + [char]10
function Read-ReleaseText([string]$Relative) {
    $path = Join-Path $RepositoryRoot $Relative
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw ('Missing release metadata: ' + $Relative) }
    return [IO.File]::ReadAllText($path)
}
function Write-ReleaseText([string]$Relative, [string]$Text) {
    $path = Join-Path $RepositoryRoot $Relative
    $bytes = [IO.File]::ReadAllBytes($path)
    $bom = $bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF
    $encoding = New-Object System.Text.UTF8Encoding($bom)
    [IO.File]::WriteAllText($path, [regex]::Replace($Text, '\r\n|\r|\n', $crlf), $encoding)
}
# Prepare and validate every new value before touching any file.
$native = Read-ReleaseText 'dotnet/FilmGrain_Studio_NET_Preview.cs'
$pattern = '(internal const string ReleaseVersion\s*=\s*)"([0-9.]+)"'
$m = [regex]::Matches($native, $pattern)
if ($m.Count -ne 1) { throw 'Native ReleaseVersion must occur exactly once.' }
$native = $native.Substring(0,$m[0].Index) + $m[0].Groups[1].Value + '"' + $Version + '"' + $native.Substring($m[0].Index+$m[0].Length)
$parsedVersion = [version]$Version
$fixedVersion = '{0}.{1}.{2}.{3}' -f $parsedVersion.Major,$parsedVersion.Minor,[Math]::Max(0,$parsedVersion.Build),[Math]::Max(0,$parsedVersion.Revision)
$filePattern = '(internal const string FileReleaseVersion\s*=\s*)"([0-9.]+)"'
$fileMatch = [regex]::Matches($native,$filePattern)
if ($fileMatch.Count -ne 1) { throw 'Native FileReleaseVersion must occur exactly once.' }
$native = $native.Substring(0,$fileMatch[0].Index) + $fileMatch[0].Groups[1].Value + '"' + $fixedVersion + '"' + $native.Substring($fileMatch[0].Index+$fileMatch[0].Length)
$buildPattern = '(internal const string BuildLabel\s*=\s*)"[^"\r\n]+"'
$m = [regex]::Matches($native,$buildPattern)
if ($m.Count -ne 1 -or $native -notmatch 'private const string TestBuild\s*=\s*Program\.BuildLabel\s*;') { throw 'Unexpected Native build-label declaration.' }
$native = $native.Substring(0,$m[0].Index) + $m[0].Groups[1].Value + '"Stable"' + $native.Substring($m[0].Index+$m[0].Length)
$previous = (Read-ReleaseText '.github/release/version.txt').Trim()
if ($previous -notmatch '^\d+(?:\.\d+){2,3}$') { throw 'Invalid previous version.txt.' }
# A failed release may already have written its target version in the working
# tree. Use the committed baseline for same-version retry/downgrade decisions.
# Non-Git standalone test directories keep the existing file-based behavior.
. (Join-Path $PSScriptRoot 'release_layout.ps1')
$committedVersion = ''
try { $committedVersion = (Invoke-ReleaseGitUtf8 -Root $RepositoryRoot -GitArguments 'show HEAD:.github/release/version.txt').Trim() } catch { }
if ($committedVersion) {
    if ($committedVersion -notmatch '^\d+(?:\.\d+){2,3}$') { throw 'Invalid committed release version.' }
    $previous = $committedVersion
}
$change = Read-ReleaseText 'CHANGELOG.md'
$changeZh = Read-ReleaseText 'CHANGELOG.zh-CN.md'
$pendingEnPattern = '(?m)^##[ \t]+Unreleased cumulative changes[^\r\n]*'
$pendingZhPattern = '(?m)^##[ \t]+未发布累计修订[^\r\n]*'
if ([version]$Version -lt [version]$previous -or ([version]$Version -eq [version]$previous -and ($change -match $pendingEnPattern -or $changeZh -match $pendingZhPattern))) { throw 'Pending changes require a newer version than the published baseline.' }
$section = '(?ms)^##[ \t]+v' + [regex]::Escape($Version) + '(?=[ \t\r\n]|$)[^\r\n]*\r?\n(?<body>.*?)(?=^##[ \t]+|\z)'
$matchesEn = [regex]::Matches($change,$section)
$matchesZh = [regex]::Matches($changeZh,$section)
if ($matchesEn.Count -eq 0 -and $matchesZh.Count -eq 0) {
    if ([version]$Version -le [version]$previous) { throw 'Published version cannot consume pending changes; choose a newer version.' }
    $pendingEn = [regex]::Matches($change,$pendingEnPattern)
    $pendingZh = [regex]::Matches($changeZh,$pendingZhPattern)
    if ($pendingEn.Count -ne 1 -or $pendingZh.Count -ne 1) { throw ('Both CHANGELOG files require an explicit v' + $Version + ' section or one matching pending cumulative section.') }
    $change = $change.Substring(0,$pendingEn[0].Index) + '## v' + $Version + ' — Complete .NET migration' + $change.Substring($pendingEn[0].Index+$pendingEn[0].Length)
    $changeZh = $changeZh.Substring(0,$pendingZh[0].Index) + '## v' + $Version + ' — 完全 .NET 迁移' + $changeZh.Substring($pendingZh[0].Index+$pendingZh[0].Length)
    $change = [regex]::Replace($change,'(?m)^Product version remains[^\r\n]*','This release completes the application runtime migration to .NET. Historical test entries retain their original status; see this entry for current acceptance results.')
    $changeZh = [regex]::Replace($changeZh,'(?m)^产品版本暂保持[^\r\n]*','本版完成应用运行时 .NET 迁移。以下历史测试条目保留当时状态，当前验收结果以本条为准。')
    $matchesEn = [regex]::Matches($change,$section)
    $matchesZh = [regex]::Matches($changeZh,$section)
}
if ($matchesEn.Count -ne 1 -or $matchesZh.Count -ne 1 -or [string]::IsNullOrWhiteSpace($matchesEn[0].Groups['body'].Value) -or [string]::IsNullOrWhiteSpace($matchesZh[0].Groups['body'].Value)) { throw 'Release changelog sections must exist exactly once and be nonempty in both languages.' }
$notes = '# Film Grain Studio v' + $Version + $crlf + $crlf + '## English' + $crlf + $crlf + $matchesEn[0].Groups['body'].Value.Trim() + $crlf + $crlf + '## 简体中文' + $crlf + $crlf + $matchesZh[0].Groups['body'].Value.Trim() + $crlf
# Keep both README bodies and layouts intact; synchronize only their version markers.
function Update-ReadmeVersion([string]$Text) {
    $intro = [regex]::Matches($Text,'(?m)^> \*\*Film Grain Studio v[0-9.]+')
    if ($intro.Count -ne 1) { throw 'Unexpected README version marker.' }
    $marker = '> **Film Grain Studio v' + $Version
    return $Text.Substring(0,$intro[0].Index) + $marker + $Text.Substring($intro[0].Index+$intro[0].Length)
}
$readme = Update-ReadmeVersion (Read-ReleaseText 'README.md')
$readmeZh = Update-ReadmeVersion (Read-ReleaseText 'README.zh-CN.md')
$readmeZh = [regex]::Replace($readmeZh,'产品版本仍为 4\.8\.14[^\r\n]*','产品版本与实际 EXE 显示为 v' + $Version + '，构建标签 Stable。')
$studio = Read-ReleaseText 'README_FilmGrain_Studio.txt'
$toolkit = Read-ReleaseText 'README_Toolkit.txt'
foreach ($name in @('studio','toolkit')) {
    $text = Get-Variable -Name $name -ValueOnly
    if ($text -notmatch '(?m)^当前产品版本：[^\r\n]*') { throw 'TXT product version line missing.' }
    $text = [regex]::Replace($text,'(?m)^当前产品版本：[^\r\n]*','当前产品版本：v' + $Version + '；构建 Stable。')
    $text = [regex]::Replace($text,'(?m)^Tests_Shared[^\r\n]*\r?\n','')
    Set-Variable -Name $name -Value $text
}
$baselineOld = Read-ReleaseText 'STABLE_BASELINE.txt'
$supersedes = $previous
if ($previous -eq $Version) {
    $old = [regex]::Match($baselineOld,'(?m)^Supersedes:\r?\n(v[0-9.]+)')
    $supersedes = if ($old.Success) { $old.Groups[1].Value.TrimStart('v') } else { '' }
}
$baseline = @(
    'Film Grain Studio formal stable baseline', '', 'Baseline:', ('v' + $Version), 'Supersedes:', ('v' + $supersedes), '',
    'GitHub Release asset:', ('FilmGrain_Studio_v' + $Version + '_Stable.zip'), '',
    'Local source archive and workflow artifact:', ('FilmGrain_Studio_v' + $Version + '_Source.zip'), '',
    'Application runtime: .NET Native-only. Stable contains runtime files only; Legacy is retained in Source.',
    'Acceptance applies only to explicitly tested combinations, not every container/timestamp/clip/hardware combination.',
    'Root and compatible executables are rebuilt from the same committed C# source with Stable label; only the root EXE enters Stable.',
    'Source uses the same committed archive and records the commit and runtime EXE SHA256 in SOURCE_BUILD_INFO.txt.',
    'Shared Lang, SVP vpy/plugins, FGSIM template/texture and original grain tables remain in their shared locations.',
    'Exclude local configuration, caches, private environments, downloads, generated hooks, logs, Tests_Shared and test-delivery markers.',
    'Local release and Windows runner use the same build_release.ps1 and release_layout.ps1.',
    'Commit, tag and remote publication are maintainer actions; successful Dry Run alone is not publication.'
) -join $crlf
# Ensure all output destinations exist before the first write.
[void](Read-ReleaseText '.github/release/RELEASE_NOTES.md')
Write-ReleaseText 'dotnet/FilmGrain_Studio_NET_Preview.cs' $native
Write-ReleaseText '.github/release/version.txt' ($Version + $crlf)
Write-ReleaseText 'CHANGELOG.md' $change
Write-ReleaseText 'CHANGELOG.zh-CN.md' $changeZh
Write-ReleaseText '.github/release/RELEASE_NOTES.md' $notes
Write-ReleaseText 'README.md' $readme
Write-ReleaseText 'README.zh-CN.md' $readmeZh
Write-ReleaseText 'README_FilmGrain_Studio.txt' $studio
Write-ReleaseText 'README_Toolkit.txt' $toolkit
Write-ReleaseText 'STABLE_BASELINE.txt' ($baseline + $crlf)
Write-Host ('[FGS] Native source and release metadata synchronized for v' + $Version + ' / Stable. EXEs must be rebuilt from this source.')
