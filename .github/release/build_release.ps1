[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^\d+(?:\.\d+){2,3}$')]
    [string]$Version,

    [Parameter()]
    [string]$RepositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path,

    [Parameter()]
    [string]$OutputDirectory = '',

    [Parameter()]
    [switch]$ValidateOnly
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2.0

$CrLf = [char]13 + [char]10
$Utf8Bom = New-Object System.Text.UTF8Encoding($true)
$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$Utf8Strict = New-Object System.Text.UTF8Encoding($false, $true)

. (Join-Path $PSScriptRoot 'release_layout.ps1')

function Get-NormalizedFullPath {
    param([Parameter(Mandatory = $true)][string]$Path)
    return [System.IO.Path]::GetFullPath($Path).TrimEnd('\', '/')
}

function Assert-File {
    param(
        [Parameter(Mandatory = $true)][string]$Root,
        [Parameter(Mandatory = $true)][string]$RelativePath
    )
    $path = Join-Path $Root $RelativePath
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Required file missing: $RelativePath"
    }
}

function Assert-Directory {
    param(
        [Parameter(Mandatory = $true)][string]$Root,
        [Parameter(Mandatory = $true)][string]$RelativePath
    )
    $path = Join-Path $Root $RelativePath
    if (-not (Test-Path -LiteralPath $path -PathType Container)) {
        throw "Required directory missing: $RelativePath"
    }
}

function Convert-ByteNewlinesToCrLf {
    param([Parameter(Mandatory = $true)][byte[]]$Bytes)

    $stream = New-Object System.IO.MemoryStream
    try {
        for ($i = 0; $i -lt $Bytes.Length; $i++) {
            $b = $Bytes[$i]
            if ($b -eq 13) {
                if (($i + 1) -lt $Bytes.Length -and $Bytes[$i + 1] -eq 10) {
                    $i++
                }
                $stream.WriteByte(13)
                $stream.WriteByte(10)
                continue
            }
            if ($b -eq 10) {
                $stream.WriteByte(13)
                $stream.WriteByte(10)
                continue
            }
            $stream.WriteByte($b)
        }
        return $stream.ToArray()
    }
    finally {
        $stream.Dispose()
    }
}

function Read-LangKeys {
    param([Parameter(Mandatory = $true)][string]$Path)

    $keys = @{}
    foreach ($line in [System.IO.File]::ReadAllLines($Path, [System.Text.Encoding]::UTF8)) {
        $trim = $line.Trim()
        if (-not $trim -or $trim.StartsWith('#') -or $trim.StartsWith(';')) {
            continue
        }
        $eq = $line.IndexOf('=')
        if ($eq -gt 0) {
            $keys[$line.Substring(0, $eq).Trim()] = $true
        }
    }
    return $keys
}

function Test-ReleaseMetadata {
    param(
        [Parameter(Mandatory = $true)][string]$Root,
        [Parameter(Mandatory = $true)][string]$ReleaseVersion
    )

    $versionFile = Join-Path $Root '.github\release\version.txt'
    $notesFile = Join-Path $Root '.github\release\RELEASE_NOTES.md'
    $baselineFile = Join-Path $Root 'STABLE_BASELINE.txt'
    $changeFile = Join-Path $Root 'CHANGELOG.md'
    $changeZhFile = Join-Path $Root 'CHANGELOG.zh-CN.md'

    foreach ($path in @($versionFile, $notesFile, $baselineFile, $changeFile, $changeZhFile)) {
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
            throw "Release metadata file missing: $path"
        }
    }

    $versionText = [System.IO.File]::ReadAllText($versionFile).Trim()
    if ($versionText -ne $ReleaseVersion) {
        throw "version.txt does not match v$ReleaseVersion"
    }

    $escapedVersion = [regex]::Escape($ReleaseVersion)

    $baseline = [System.IO.File]::ReadAllText($baselineFile)
    $baselineMatch = [regex]::Match($baseline, '(?m)^\s*v?(\d+(?:\.\d+){2,3})\s*$')
    if (-not $baselineMatch.Success -or $baselineMatch.Groups[1].Value -ne $ReleaseVersion) {
        throw "STABLE_BASELINE.txt version does not match v$ReleaseVersion"
    }

    $sectionPattern = '(?ms)^##[ \t]+v' + $escapedVersion + '(?=[ \t\r\n]|$)[^\r\n]*\r?\n(?<body>.*?)(?=^##[ \t]+|\z)'
    foreach ($path in @($changeFile, $changeZhFile)) {
        $sections = [regex]::Matches([System.IO.File]::ReadAllText($path), $sectionPattern)
        if ($sections.Count -ne 1 -or [string]::IsNullOrWhiteSpace($sections[0].Groups['body'].Value)) {
            throw "Missing, empty or duplicate changelog entry for v$ReleaseVersion in $path"
        }
    }

    $notes = [System.IO.File]::ReadAllText($notesFile)
    if ($notes -notmatch ('(?m)^#\s+Film Grain Studio v' + $escapedVersion + '\s*$')) {
        throw "RELEASE_NOTES.md title does not match v$ReleaseVersion"
    }
    $bilingualNotes = [regex]::Match($notes, '(?ms)^## English[ \t]*\r?\n(?<en>.*?)^## 简体中文[ \t]*\r?\n(?<zh>.*)\z')
    if (-not $bilingualNotes.Success -or [string]::IsNullOrWhiteSpace($bilingualNotes.Groups['en'].Value) -or [string]::IsNullOrWhiteSpace($bilingualNotes.Groups['zh'].Value)) {
        throw 'RELEASE_NOTES.md must contain nonempty English and Simplified Chinese sections in that order.'
    }

    $native = [System.IO.File]::ReadAllText((Join-Path $Root 'dotnet\FilmGrain_Studio_NET_Preview.cs'))
    $nativeVersion = [regex]::Match($native, 'internal const string ReleaseVersion\s*=\s*"([0-9.]+)"')
    if (-not $nativeVersion.Success -or $nativeVersion.Groups[1].Value -ne $ReleaseVersion) {
        throw '.NET release version does not match release metadata.'
    }
    if ($native -notmatch 'internal const string BuildLabel\s*=\s*"Stable"' -or $native -notmatch 'private const string TestBuild\s*=\s*Program\.BuildLabel\s*;') {
        throw '.NET formal source still contains a test-build label.'
    }


}

function Test-SourceLayout {
    param(
        [Parameter(Mandatory = $true)][string]$Root,
        [Parameter(Mandatory = $true)][string]$ReleaseVersion
    )

    foreach ($relative in $RequiredPackageFiles) {
        Assert-File -Root $Root -RelativePath $relative
    }
    foreach ($relative in $RequiredPackageDirectories) {
        Assert-Directory -Root $Root -RelativePath $relative
    }
    foreach ($retired in $RetiredSourceFiles) {
        if (Test-Path -LiteralPath (Join-Path $Root $retired)) { throw ('Retired script remains outside Legacy: ' + $retired) }
    }
    Test-ReleaseMetadata -Root $Root -ReleaseVersion $ReleaseVersion
}

function Remove-PackageExclusions {
    param([Parameter(Mandatory = $true)][string]$StageRoot)

    foreach ($relative in $ExcludedPackagePaths) {
        $path = Join-Path $StageRoot $relative
        if (Test-Path -LiteralPath $path) {
            Remove-Item -LiteralPath $path -Recurse -Force
        }
    }

    foreach ($pattern in $ExcludedRootDeliveryPatterns) {
        Get-ChildItem -LiteralPath $StageRoot -File -Force |
            Where-Object { $_.Name -like $pattern } |
            Remove-Item -Force
    }

    foreach ($dirName in $ExcludedRecursiveDirectoryNames) {
        $matches = @(
            Get-ChildItem -LiteralPath $StageRoot -Directory -Force -Recurse -ErrorAction SilentlyContinue |
                Where-Object { $_.Name -eq $dirName } |
                Sort-Object { $_.FullName.Length } -Descending
        )
        foreach ($match in $matches) {
            if (Test-Path -LiteralPath $match.FullName) {
                Remove-Item -LiteralPath $match.FullName -Recurse -Force
            }
        }
    }
}

function Normalize-PackageTextFiles {
    param([Parameter(Mandatory = $true)][string]$StageRoot)

    Get-ChildItem -LiteralPath $StageRoot -Recurse -Filter '*.ps1' -File | ForEach-Object {
        $bytes = [System.IO.File]::ReadAllBytes($_.FullName)
        $offset = 0
        if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) {
            $offset = 3
        }
        $text = $Utf8Strict.GetString($bytes, $offset, $bytes.Length - $offset)
        $text = [regex]::Replace($text, '\r\n|\r|\n', $CrLf)
        [System.IO.File]::WriteAllText($_.FullName, $text, $Utf8Bom)
    }

    $langRoot = Join-Path $StageRoot 'Lang'
    if (Test-Path -LiteralPath $langRoot -PathType Container) {
        Get-ChildItem -LiteralPath $langRoot -Filter '*.ini' -File | ForEach-Object {
            $bytes = [System.IO.File]::ReadAllBytes($_.FullName)
            $offset = 0
            if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) {
                $offset = 3
            }
            $text = $Utf8Strict.GetString($bytes, $offset, $bytes.Length - $offset)
            $text = [regex]::Replace($text, '\r\n|\r|\n', $CrLf)
            [System.IO.File]::WriteAllText($_.FullName, $text, $Utf8NoBom)
        }
    }

    Get-ChildItem -LiteralPath $StageRoot -Recurse -File |
        Where-Object { $_.Extension.ToLowerInvariant() -in @('.bat', '.cmd', '.vbs') } |
        ForEach-Object {
            $bytes = [System.IO.File]::ReadAllBytes($_.FullName)
            if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) {
                throw "UTF-8 BOM found in Windows script: $($_.FullName)"
            }
            [byte[]]$normalized = Convert-ByteNewlinesToCrLf -Bytes $bytes
            [System.IO.File]::WriteAllBytes($_.FullName, $normalized)
        }
}

function Build-DotNetPreview {
    param(
        [Parameter(Mandatory = $true)][string]$StageRoot,
        [Parameter(Mandatory = $true)][ValidatePattern('^\d+(?:\.\d+){2,3}$')][string]$ReleaseVersion
    )

    $script = Join-Path $StageRoot 'dotnet\build_NET_Preview.bat'
    $buildDirectory = Join-Path $StageRoot 'dotnet\build'
    $executable = Join-Path $buildDirectory 'FilmGrain_Studio_NET_Preview.exe'
    $rootExecutable = Join-Path $StageRoot 'FilmGrain_Studio.exe'

    # The release must compile committed source, never reuse a local test executable.
    if (Test-Path -LiteralPath $buildDirectory) {
        Remove-Item -LiteralPath $buildDirectory -Recurse -Force
    }
    if (Test-Path -LiteralPath $rootExecutable) { Remove-Item -LiteralPath $rootExecutable -Force }
    Assert-File -Root $StageRoot -RelativePath 'dotnet\build_NET_Preview.bat'
    Write-Host '[FGS] Building .NET Preview from staged source...'
    # Build the standalone GPL worker from the committed, accepted source.
    $nativeTemp=Join-Path $env:TEMP ('FGS_Deblock_'+[guid]::NewGuid().ToString('N'))
    $oldTemp=$env:RUNNER_TEMP
    $oldEmbed=$env:FGS_EMBED_DEBLOCK
    try {
        if (!$env:RUNNER_TEMP) { $env:RUNNER_TEMP=$env:TEMP }
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $StageRoot 'experiments\NeuralDeblock\Build_Runtime.ps1') -DestinationRoot $nativeTemp
        if ($LASTEXITCODE -ne 0) { throw 'Native Deblock build failed.' }
        $null=[IO.Directory]::CreateDirectory($buildDirectory)
        $worker=Join-Path $nativeTemp 'FgsDeblock.exe'
        Copy-Item -LiteralPath $worker -Destination $buildDirectory
        $expectedHash=(Get-FileHash -LiteralPath $worker -Algorithm SHA256).Hash
        $env:FGS_EMBED_DEBLOCK='1'
        & $script both
        if ($LASTEXITCODE -ne 0) { throw ".NET Preview build failed with exit code $LASTEXITCODE" }
        foreach ($name in @('FilmGrain_Studio.exe','FilmGrain_Studio_Compact.exe')) {
            $assembly=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $StageRoot $name)))
            $stream=$assembly.GetManifestResourceStream('FGS.Deblock.Native')
            if (!$stream) { throw "Missing native Deblock resource: $name" }
            try {
                $sha=[Security.Cryptography.SHA256]::Create()
                try { $actual=[BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','') } finally { $sha.Dispose() }
                if ($actual -ine $expectedHash) { throw "Native Deblock resource mismatch: $name" }
            } finally { $stream.Dispose() }
        }
    } finally {
        $env:RUNNER_TEMP=$oldTemp
        $env:FGS_EMBED_DEBLOCK=$oldEmbed
        if (Test-Path -LiteralPath $nativeTemp) { Remove-Item -LiteralPath $nativeTemp -Recurse -Force }
    }
    Assert-File -Root $StageRoot -RelativePath 'dotnet\build\FilmGrain_Studio_NET_Preview.exe'
    Assert-File -Root $StageRoot -RelativePath 'FilmGrain_Studio.exe'
    if ((Get-FileHash -LiteralPath $executable -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $rootExecutable -Algorithm SHA256).Hash) {
        throw 'Root and compatible .NET executables differ.'
    }
    if ((Get-Item -LiteralPath $executable).Length -le 0) {
        throw '.NET Preview executable is empty.'
    }
    Test-NativeExecutableMetadata -Executable $rootExecutable -ReleaseVersion $ReleaseVersion
    $compactExecutable = Join-Path $StageRoot 'FilmGrain_Studio_Compact.exe'
    Assert-File -Root $StageRoot -RelativePath 'FilmGrain_Studio_Compact.exe'
    if ((Get-FileHash -LiteralPath $compactExecutable -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath (Join-Path $buildDirectory 'FilmGrain_Studio_Compact.exe') -Algorithm SHA256).Hash) { throw 'Compact root/build executable mismatch.' }
    Test-NativeExecutableMetadata -Executable $compactExecutable -ReleaseVersion $ReleaseVersion -ExpectedLabel 'Compact'
}

function Get-Ucrt64ImportNames {
    param([string]$Binary, [string]$Objdump)
    $output = @(& $Objdump -p $Binary 2>&1)
    if ($LASTEXITCODE -ne 0) { throw ('Cannot inspect GPU preview dependencies: ' + $Binary) }
    foreach ($match in [regex]::Matches(($output -join "`n"), '(?im)^\s*DLL Name:\s*(\S+)\s*$')) {
        $match.Groups[1].Value
    }
}

function Build-GpuAdvancedPreview {
    param([Parameter(Mandatory = $true)][string]$StageRoot)

    $candidates = @($env:FGS_MSYS2_ROOT, $env:MSYS2_ROOT, 'D:\msys64', 'C:\msys64')
    $msysRoot = ''
    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path -LiteralPath (Join-Path $candidate 'usr\bin\bash.exe') -PathType Leaf) -and
            (Test-Path -LiteralPath (Join-Path $candidate 'ucrt64\bin\gcc.exe') -PathType Leaf)) {
            $msysRoot = $candidate
            break
        }
    }
    if (-not $msysRoot) { throw 'MSYS2 UCRT64 build tools missing. Install GCC, pkgconf, libplacebo and binutils; set FGS_MSYS2_ROOT.' }

    $ucrtBin = Join-Path $msysRoot 'ucrt64\bin'
    $bash = Join-Path $msysRoot 'usr\bin\bash.exe'
    $objdump = Join-Path $ucrtBin 'objdump.exe'
    if (-not (Test-Path -LiteralPath $objdump -PathType Leaf)) { throw 'MSYS2 UCRT64 objdump.exe is required to collect runtime DLLs.' }
    $source = Join-Path $StageRoot 'experiments\GpuSingleFrame'
    $builtExe = Join-Path $source 'fgs_gpu_preview.exe'
    $runtime = Join-Path $StageRoot 'GpuAdvancedPreview'
    Assert-File -Root $source -RelativePath 'build_ucrt64.sh'
    if (Test-Path -LiteralPath $runtime) { Remove-Item -LiteralPath $runtime -Recurse -Force }
    if (Test-Path -LiteralPath $builtExe) { Remove-Item -LiteralPath $builtExe -Force }

    # Pass directories as the process working directory, not as shell-quoted
    # text: both local release.bat and the runner must handle special paths.
    $oldPath = $env:PATH
    $oldSystem = $env:MSYSTEM
    $oldChere = $env:CHERE_INVOKING
    Write-Host '[FGS] Building UCRT64 GPU preview from staged source...'
    try {
        $env:MSYSTEM = 'UCRT64'
        $env:CHERE_INVOKING = '1'
        $env:PATH = $ucrtBin + ';' + (Join-Path $msysRoot 'usr\bin') + ';' + $oldPath
        Push-Location -LiteralPath $source
        try {
            & $bash --noprofile --norc -c './build_ucrt64.sh'
            if ($LASTEXITCODE -ne 0) { throw ('GPU preview UCRT64 build/test failed: exit ' + $LASTEXITCODE) }
        } finally { Pop-Location }
    } finally {
        $env:PATH = $oldPath
        $env:MSYSTEM = $oldSystem
        $env:CHERE_INVOKING = $oldChere
    }
    Assert-File -Root $source -RelativePath 'fgs_gpu_preview.exe'
    [IO.Directory]::CreateDirectory($runtime) | Out-Null
    Copy-Item -LiteralPath $builtExe -Destination (Join-Path $runtime 'fgs_gpu_preview.exe') -Force

    # Collect the recursive PE import closure from the SAME UCRT64 toolchain
    # that compiled the EXE. The portable Stable ZIP must not require MSYS2.
    $queue = New-Object 'System.Collections.Generic.Queue[string]'
    $queue.Enqueue((Join-Path $runtime 'fgs_gpu_preview.exe'))
    $seen = @{}
    while ($queue.Count -gt 0) {
        $binary = $queue.Dequeue()
        foreach ($dll in @(Get-Ucrt64ImportNames -Binary $binary -Objdump $objdump)) {
            if ($dll -ieq 'msys-2.0.dll') { throw 'The GPU helper accidentally linked the MSYS runtime.' }
            if ($seen.ContainsKey($dll)) { continue }
            $seen[$dll] = $true
            $origin = Join-Path $ucrtBin $dll
            if (Test-Path -LiteralPath $origin -PathType Leaf) {
                $target = Join-Path $runtime $dll
                Copy-Item -LiteralPath $origin -Destination $target -Force
                $queue.Enqueue($target)
                continue
            }
            if ($dll -match '^(?i:api-ms-|ext-ms-)') { continue }
            $systemDll = Join-Path (Join-Path $env:WINDIR 'System32') $dll
            if (-not (Test-Path -LiteralPath $systemDll -PathType Leaf)) {
                throw ('GPU preview import is neither a bundled UCRT64 DLL nor a Windows system DLL: ' + $dll)
            }
        }
    }
    if (-not @(Get-ChildItem -LiteralPath $runtime -Filter 'libplacebo-*.dll' -File).Count) {
        throw 'GPU preview dependency closure is missing the libplacebo runtime.'
    }

    $license = Join-Path $msysRoot 'ucrt64\share\licenses\libplacebo\LICENSE'
    if (-not (Test-Path -LiteralPath $license -PathType Leaf)) {
        throw 'Cannot locate the LGPL libplacebo license required for redistribution.'
    }
    Copy-Item -LiteralPath $license -Destination (Join-Path $runtime 'LICENSE_libplacebo.txt') -Force
    $notice = @(
        'GPU Advanced Preview runtime dependencies (MSYS2 UCRT64)',
        'Built from the included experiments/GpuSingleFrame source.',
        'libplacebo is licensed LGPL-2.1-or-later; see LICENSE_libplacebo.txt.',
        'Upstream: https://github.com/haasn/libplacebo',
        'MSYS2 packages: https://packages.msys2.org/',
        'Bundled DLLs (recursively inspected PE imports):'
    ) + @(Get-ChildItem -LiteralPath $runtime -Filter '*.dll' -File | ForEach-Object { $_.Name } | Sort-Object)
    [IO.File]::WriteAllText((Join-Path $runtime 'THIRD_PARTY_RUNTIME.txt'), ($notice -join $CrLf) + $CrLf, $Utf8NoBom)
    Write-Host ('[FGS] GPU preview staged with ' + @($seen.Keys | Where-Object { Test-Path -LiteralPath (Join-Path $runtime $_) }).Count + ' UCRT64 DLLs.')
}

function Test-NativeExecutableMetadata {
    param([string]$Executable, [string]$ReleaseVersion, [string]$ExpectedLabel = 'Stable')
    & (Join-Path ([IO.Path]::GetDirectoryName($Executable)) 'dotnet\BuildTools\Test_Framework_Api.ps1') -Executable $Executable
    $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($Executable))
    $program = $assembly.GetType('FilmGrainStudioPreview.Program', $true)
    $flags = [Reflection.BindingFlags]::NonPublic -bor [Reflection.BindingFlags]::Static
    $version = $program.GetField('ReleaseVersion', $flags)
    $label = $program.GetField('BuildLabel', $flags)
    if ($null -eq $version -or $null -eq $label -or $version.GetRawConstantValue() -ne $ReleaseVersion -or $label.GetRawConstantValue() -ne $ExpectedLabel) {
        throw 'Built .NET EXE release version / edition label does not match staged source.'
    }
}

function Install-GrainWorkshopRuntime {
    param([string]$SourceRoot, [string]$StageRoot)
    $source = $env:FGS_GRAIN_ANALYZER_DIR
    if (-not $source) { $source = Join-Path $SourceRoot '_GrainWorkshop' }
    if (-not (Test-Path -LiteralPath $source -PathType Container)) {
        throw 'Fixed Grain Workshop runtime missing. Extract _GrainWorkshop from v5.2.12 Stable or set FGS_GRAIN_ANALYZER_DIR.'
    }
    $manifest = Join-Path $PSScriptRoot 'grain_analyzers.sha256'
    $destination = Join-Path $StageRoot '_GrainWorkshop'
    if (Test-Path -LiteralPath $destination) { throw 'Unexpected preexisting Grain Workshop stage.' }
    [IO.Directory]::CreateDirectory($destination) | Out-Null
    $seen = @{}
    foreach ($line in [IO.File]::ReadAllLines($manifest)) {
        if (-not $line.Trim()) { continue }
        if ($line -notmatch '^([a-f0-9]{64})  ([A-Za-z0-9_./-]+)$') { throw 'Invalid grain analyzer manifest entry.' }
        $hash = $Matches[1]; $relative = $Matches[2]
        if ($relative.StartsWith('/') -or (($relative -split '/') -contains '..') -or $seen.ContainsKey($relative)) {
            throw ('Unsafe or duplicate grain analyzer manifest path: ' + $relative)
        }
        $seen[$relative] = $true
        $file = Join-Path $source $relative
        Assert-File -Root $source -RelativePath $relative
        if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ine $hash) {
            throw ('Grain Workshop SHA256 mismatch: ' + $relative)
        }
        $target = Join-Path $destination $relative
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
        Copy-Item -LiteralPath $file -Destination $target
    }
    foreach ($required in @('SvtFgEssential.exe','SvtScdEssential.exe','SVT-AV1-Essential-2a341eb3-source.tar.gz','licenses/upstream/LICENSE.md','licenses/upstream/LICENSE-BSD2.md','licenses/upstream/PATENTS.md')) {
        if (-not $seen.ContainsKey($required)) { throw ('Grain Workshop manifest missing: ' + $required) }
    }
    Copy-Item -LiteralPath $manifest -Destination (Join-Path $destination 'SHA256SUMS.txt')
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'GRAIN_ANALYZER_NOTICE.txt') -Destination (Join-Path $destination 'SOURCE_AND_LICENSES.txt')
    $localBuilder = Join-Path $SourceRoot 'experiments\GrainWorkshop\build_ucrt64.sh'
    Copy-Item -LiteralPath $localBuilder -Destination (Join-Path $destination 'build_grain_workshop_analyzers.sh')
    Write-Host '[FGS] Fixed Grain Workshop analyzer binaries, source and notices verified.'
}

# Keep the separately distributed Rust CLI identical to the accepted upstream
# binary. Its entire pinned source tree and locked crate sources go into the
# companion archive, never into the Stable runtime ZIP.
function Install-QtgmcRuntime {
    param([string]$StageRoot,[string]$SourceRoot)
    $tag='v0.6.2'
    $commit='9c737f34763f8584f1c2b7fb03d782859355a407'
    $archiveHash='21a6d4ca8724b6f71cf1813fd6d6e24d0fad24853b017f74aad10a6f40b5e4b4'
    $work=Join-Path $StageRoot '_QtgmcDownload'
    $zip=Join-Path $work 'qtgmc-windows-x86_64.zip'
    $unpacked=Join-Path $work 'unpacked'
    $dest=Join-Path $StageRoot '_QTGMC'
    $null=[IO.Directory]::CreateDirectory($work)
    $null=[IO.Directory]::CreateDirectory($dest)
    try {
        Invoke-WebRequest -UseBasicParsing -Uri ('https://github.com/nico579/qtgmc-rs/releases/download/'+$tag+'/qtgmc-windows-x86_64.zip') -OutFile $zip
        if((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ine $archiveHash){throw 'Accepted QTGMC CLI archive digest mismatch'}
        Expand-Archive -LiteralPath $zip -DestinationPath $unpacked
        $cli=@(Get-ChildItem -LiteralPath $unpacked -Filter 'qtgmc.exe' -File -Recurse)
        if($cli.Count -ne 1){throw 'Expected exactly one QTGMC CLI executable'}
        foreach($name in @('qtgmc.exe','LICENSE','README.md','README.fr.md','CREDITS.md','THIRD-PARTY-LICENSES.txt')){
            $from=Join-Path $cli[0].DirectoryName $name
            if(!(Test-Path -LiteralPath $from -PathType Leaf)){throw ('Missing QTGMC upstream file: '+$name)}
            $to=Join-Path $dest $name
            Copy-Item -LiteralPath $from -Destination $to
            if((Get-FileHash -LiteralPath $from -Algorithm SHA256).Hash -ine (Get-FileHash -LiteralPath $to -Algorithm SHA256).Hash){throw ('QTGMC staged hash mismatch: '+$name)}
        }
        $cliHash=(Get-FileHash -LiteralPath (Join-Path $dest 'qtgmc.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
        [IO.File]::WriteAllText((Join-Path $dest 'SHA256.txt'),($cliHash+'  qtgmc.exe'+$CrLf),$Utf8NoBom)
        & git -c core.autocrlf=false clone --depth 1 --branch $tag 'https://github.com/nico579/qtgmc-rs.git' $SourceRoot
        if($LASTEXITCODE -ne 0){throw 'QTGMC corresponding source retrieval failed'}
        $actual=(& git -C $SourceRoot rev-parse HEAD).Trim()
        if($LASTEXITCODE -ne 0 -or $actual -ne $commit){throw 'QTGMC corresponding source commit mismatch'}
        foreach($name in @('Cargo.toml','Cargo.lock','LICENSE','CREDITS.md','THIRD-PARTY-LICENSES.txt','.cargo/config.toml','weights/nnedi3_weights.bin','.github/workflows/release.yml')){
            Assert-File -Root $SourceRoot -RelativePath $name
        }
        $lock=Join-Path $SourceRoot 'Cargo.lock'
        $lockHash=(Get-FileHash -LiteralPath $lock -Algorithm SHA256).Hash
        # Cargo vendor preserves the exact crate content and license files
        # authenticated by Cargo.lock. Retain the upstream static CRT flags.
        Push-Location -LiteralPath $SourceRoot
        try {
            $vendorConfig=@(& cargo vendor --locked --versioned-dirs vendor)
            if($LASTEXITCODE -ne 0 -or -not ($vendorConfig -match 'directory\s*=\s*"vendor"')){throw 'QTGMC locked Cargo vendor failed'}
            $configPath=Join-Path $SourceRoot '.cargo/config.toml'
            $config=[IO.File]::ReadAllText($configPath)
            [IO.File]::WriteAllText($configPath,($config.TrimEnd()+$CrLf+$CrLf+($vendorConfig -join $CrLf)+$CrLf),$Utf8NoBom)
            & cargo metadata --locked --offline --format-version 1 | Out-Null
            if($LASTEXITCODE -ne 0){throw 'QTGMC offline source dependency validation failed'}
        } finally {Pop-Location}
        if((Get-FileHash -LiteralPath $lock -Algorithm SHA256).Hash -ine $lockHash){throw 'QTGMC Cargo.lock changed'}
        Remove-Item -LiteralPath (Join-Path $SourceRoot '.git') -Recurse -Force
        $instructions="QTGMC v0.6.2 standalone upstream CLI (GPL-2.0-only). Commit: $commit. Accepted Windows archive SHA256: $archiveHash. qtgmc.exe SHA256: $cliHash. Upstream Rust toolchain 1.100.0, MSVC Windows x86_64. Install the Rust toolchain and MSVC build tools, then run: cargo +1.100.0 build --release --locked --offline --bin qtgmc. The original upstream release workflow and full source, weights, Cargo.lock and vendored crate sources are provided here. The only source-package configuration addition directs Cargo to the vendored dependencies. The shipped executable is the unmodified upstream binary, not a locally rebuilt binary."
        [IO.File]::WriteAllText((Join-Path $SourceRoot 'FGS_BUILD_INSTRUCTIONS.txt'),($instructions+$CrLf),$Utf8NoBom)
        Write-Host ('[FGS] QTGMC upstream CLI SHA256: '+$cliHash+'; matching vendored source verified')
    } finally {Remove-Item -LiteralPath $work -Recurse -Force}
}

function Test-PackageContent {
    param(
        [Parameter(Mandatory = $true)][string]$StageRoot,
        [Parameter(Mandatory = $true)][string]$ReleaseVersion
    )

    foreach ($relative in $RequiredPackageFiles) {
        Assert-File -Root $StageRoot -RelativePath $relative
    }
    # Fail the Windows release if either bundled SVP DLL differs from the
    # tested pair documented alongside it. Keep the two DLLs in lockstep.
    $svpPlugins = Join-Path $StageRoot '_OpenSVPFlow\Plugins'
    $svpLines = @(
        Get-Content -LiteralPath (Join-Path $svpPlugins 'BUNDLED_DLL_SHA256.txt') |
            Where-Object { $_ -match '^[0-9a-fA-F]{64}\s{2}svpflow[12]_vs\.dll$' }
    )
    if ($svpLines.Count -ne 2) { throw 'Expected exactly two OpenSVPFlow DLL SHA-256 entries.' }
    foreach ($line in $svpLines) {
        $parts = $line -split '\s+', 2
        $actual = (Get-FileHash -LiteralPath (Join-Path $svpPlugins $parts[1]) -Algorithm SHA256).Hash
        if ($actual -ine $parts[0]) { throw ('Bundled OpenSVPFlow DLL SHA-256 mismatch: ' + $parts[1]) }
    }
    foreach ($relative in $ExcludedPackagePaths) {
        if (Test-Path -LiteralPath (Join-Path $StageRoot $relative)) { throw ('Excluded path remains in stage: ' + $relative) }
    }
    Assert-File -Root $StageRoot -RelativePath 'dotnet\build\FilmGrain_Studio_NET_Preview.exe'
    Assert-File -Root $StageRoot -RelativePath 'FilmGrain_Studio.exe'
    Assert-File -Root $StageRoot -RelativePath 'GpuAdvancedPreview\fgs_gpu_preview.exe'
    Assert-File -Root $StageRoot -RelativePath 'GpuAdvancedPreview\LICENSE_libplacebo.txt'
    Assert-File -Root $StageRoot -RelativePath 'GpuAdvancedPreview\THIRD_PARTY_RUNTIME.txt'
    foreach ($relative in @('_GrainWorkshop\SvtFgEssential.exe','_GrainWorkshop\SvtScdEssential.exe','_GrainWorkshop\SHA256SUMS.txt','_GrainWorkshop\SOURCE_AND_LICENSES.txt','_GrainWorkshop\SVT-AV1-Essential-2a341eb3-source.tar.gz','_GrainWorkshop\build_grain_workshop_analyzers.sh')) { Assert-File -Root $StageRoot -RelativePath $relative }
    foreach ($relative in @('_EchoFG\EchoProducer.exe','_EchoFG\EchoDropIn.exe','_EchoFG\EchoStorm-LICENSE.txt','_EchoFG\UPSTREAM.txt','_EchoFG\SHA256.txt')) { Assert-File -Root $StageRoot -RelativePath $relative }
    foreach ($relative in @('_MVUtensils\Check_MVUtensils.vpy','_MVUtensils\FilmGrain_MVUtensils.vpy','_MVUtensils\FGS_MVUtensils.py','_MVUtensils\Plugins\mvutensils.dll','_MVUtensils\Plugins\LICENSE.txt','_MVUtensils\FFTW-COPYING.txt','_MVUtensils\FFTW-COPYRIGHT.txt')) { Assert-File -Root $StageRoot -RelativePath $relative }
    foreach ($relative in @('_QTGMC/qtgmc.exe','_QTGMC/LICENSE','_QTGMC/CREDITS.md','_QTGMC/THIRD-PARTY-LICENSES.txt','_QTGMC/SHA256.txt')) { Assert-File -Root $StageRoot -RelativePath $relative }
    $qtgmcExpected=([IO.File]::ReadAllText((Join-Path $StageRoot '_QTGMC/SHA256.txt')).Trim() -split '\s+',2)[0]
    if((Get-FileHash -LiteralPath (Join-Path $StageRoot '_QTGMC/qtgmc.exe') -Algorithm SHA256).Hash -ine $qtgmcExpected){throw 'QTGMC staged CLI digest mismatch'}
    $echoShaders = @(Get-ChildItem -LiteralPath (Join-Path $StageRoot '_EchoFG\dropin') -File -Filter '*.cso')
    if ($echoShaders.Count -ne 25) { throw 'EchoFG staged shader inventory mismatch.' }
    foreach ($relative in @('_OccFGv3\EchoProducer.exe','_OccFGv3\EchoDropIn.exe','_OccFGv3\EchoStorm-LICENSE.txt','_OccFGv3\GPL-3.0.txt','_OccFGv3\NVIDIA-OpticalFlow-LICENSE.txt','_OccFGv3\OCC_UPSTREAM.txt','_OccFGv3\SHA256.txt')) { Assert-File -Root $StageRoot -RelativePath $relative }
    $occShaders = @(Get-ChildItem -LiteralPath (Join-Path $StageRoot '_OccFGv3\dropin') -File -Filter '*.cso')
    if ($occShaders.Count -ne 64) { throw 'OccFGv3 staged shader inventory mismatch.' }
    $nativeExe = Join-Path $StageRoot 'dotnet/build/FilmGrain_Studio_NET_Preview.exe'
    $rootExe = Join-Path $StageRoot 'FilmGrain_Studio.exe'
    if ((Get-FileHash -LiteralPath $nativeExe -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $rootExe -Algorithm SHA256).Hash) { throw 'Root and compatible EXEs differ.' }
    Test-NativeExecutableMetadata -Executable $rootExe -ReleaseVersion $ReleaseVersion
    Test-NativeExecutableMetadata -Executable (Join-Path $StageRoot 'FilmGrain_Studio_Compact.exe') -ReleaseVersion $ReleaseVersion -ExpectedLabel 'Compact'
    foreach ($relative in $RequiredPackageDirectories) {
        Assert-Directory -Root $StageRoot -RelativePath $relative
    }

    # Read .NET literal language keys directly; never execute a Legacy helper.
    $usedKeys = @(
        Get-ChildItem -LiteralPath (Join-Path $StageRoot 'dotnet') -Filter '*.cs' -File | ForEach-Object {
            $text = [System.IO.File]::ReadAllText($_.FullName)
            [regex]::Matches($text, '\b(?:lang|language)\.T\("([^"\\]+)"\)') | ForEach-Object { $_.Groups[1].Value }
        } | Sort-Object -Unique
    )

    $zh = Read-LangKeys -Path (Join-Path $StageRoot 'Lang\zh-CN.ini')
    $en = Read-LangKeys -Path (Join-Path $StageRoot 'Lang\en-US.ini')
    $missingZh = @($usedKeys | Where-Object { -not $zh.ContainsKey($_) })
    $missingEn = @($usedKeys | Where-Object { -not $en.ContainsKey($_) })

    if ($missingZh.Count) {
        throw ('Missing zh-CN keys: ' + ($missingZh -join ', '))
    }
    if ($missingEn.Count) {
        throw ('Missing en-US keys: ' + ($missingEn -join ', '))
    }

    Get-ChildItem -LiteralPath $StageRoot -Recurse -Filter '*.ps1' -File | ForEach-Object {
        $tokens = $null
        $errors = $null
        [void][System.Management.Automation.Language.Parser]::ParseFile($_.FullName, [ref]$tokens, [ref]$errors)
        if ($errors.Count) {
            throw ('PowerShell parse failed: ' + $_.FullName + ' :: ' + (($errors | ForEach-Object { $_.Message }) -join ' | '))
        }
        $text = [System.IO.File]::ReadAllText($_.FullName)
        if (
            $text.IndexOf([char]0x201C) -ge 0 -or
            $text.IndexOf([char]0x201D) -ge 0 -or
            $text.IndexOf([char]0x2018) -ge 0 -or
            $text.IndexOf([char]0x2019) -ge 0
        ) {
            throw ('Curly quote found in ' + $_.FullName)
        }
    }

    Get-ChildItem -LiteralPath $StageRoot -Recurse -File |
        Where-Object { $_.Extension.ToLowerInvariant() -in @('.bat', '.cmd', '.vbs') } |
        ForEach-Object {
            $bytes = [System.IO.File]::ReadAllBytes($_.FullName)
            if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) {
                throw ('UTF-8 BOM found in Windows script: ' + $_.FullName)
            }

            for ($i = 0; $i -lt $bytes.Length; $i++) {
                if ($bytes[$i] -eq 10 -and ($i -eq 0 -or $bytes[$i - 1] -ne 13)) {
                    throw ('LF-only newline found in Windows script: ' + $_.FullName)
                }
            }

            $raw = [System.Text.Encoding]::Default.GetString($bytes)
            if ($_.Extension.ToLowerInvariant() -in @('.bat', '.cmd')) {
                $lines = $raw -split '\r\n'
                for ($lineIndex = 0; $lineIndex -lt $lines.Length; $lineIndex++) {
                    if ($lines[$lineIndex] -match '\^[ \t]+$') {
                        throw ('Caret trailing whitespace: ' + $_.FullName + ':' + ($lineIndex + 1))
                    }
                }
                $first = $lines | Where-Object { $_.Trim() } | Select-Object -First 1
                if ($null -eq $first -or $first.Trim().ToLowerInvariant() -ne '@echo off') {
                    throw ('Missing @echo off: ' + $_.FullName)
                }
            }
        }
}

# Runtime packaging is independent of repository source staging.
$RuntimeFiles = @(
    'FilmGrain_Studio.exe', 'FilmGrain_Studio_Compact.exe', 'FilmGrain_Config.default.ini',
    'CHANGELOG.md', 'CHANGELOG.zh-CN.md', 'LICENSE', 'README_FilmGrain_Studio.txt',
    'Utils/FGS.ico',
    # Original verified Dark artwork must be checked in before any Stable build.
    # Do not stage the developer's personal User/ directory or generate stand-ins.
    'Utils/_FilmBorders/cinema35_dark_1920x1080.png',
    'Utils/_FilmBorders/cinema35_dark_1920x1080_rgba.raw',
    'Presets/Initial/01.fgspreset.json',
    'Presets/Initial/02.fgspreset.json',
    'Presets/Initial/03.fgspreset.json',
    'Presets/Initial/04.fgspreset.json',
    'Presets/Initial/05.fgspreset.json',
    'Utils/_FilmGrainSimplified/FilmGrainSimplified.hook.template',
    'Utils/_FilmGrainSimplified/NoiseFallback_512x512_RGBA8.rgba',
    'Utils/_FilmGrainSimplified/THIRD_PARTY_LICENSE_FilmGrainSimplified.txt',
    '_LUT_Tools/LUT_Reference_Default.jpg'
)
$RuntimeDirectories = @('Lang', '_AV1_Grain_Tables', '_LUT_Tools/FilmLut', '_OpenSVPFlow', '_MVUtensils', '_QTGMC', '_EchoFG', '_OccFGv3', 'GpuAdvancedPreview', '_GrainWorkshop', '_RifeSetup')

function Get-RuntimeRelativeFiles {
    param([string]$Directory, [string]$Prefix = '')
    foreach ($item in Get-ChildItem -LiteralPath $Directory -Force -ErrorAction Stop) {
        if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw ('Unexpected reparse point in runtime stage: ' + $item.FullName)
        }
        $relative = $Prefix + $item.Name
        if ($item.PSIsContainer) {
            Get-RuntimeRelativeFiles -Directory $item.FullName -Prefix ($relative + '/')
        } else {
            $relative
        }
    }
}

function New-RuntimeStage {
    param([string]$Source, [string]$Destination)
    New-Item -ItemType Directory -Path $Destination -Force | Out-Null
    foreach ($relative in $RuntimeFiles) {
        Assert-File -Root $Source -RelativePath $relative
        $target = Join-Path $Destination $relative
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
        Copy-Item -LiteralPath (Join-Path $Source $relative) -Destination $target -Force
    }
    foreach ($relative in $RuntimeDirectories) {
        Assert-Directory -Root $Source -RelativePath $relative
        Copy-Item -LiteralPath (Join-Path $Source $relative) -Destination (Join-Path $Destination $relative) -Recurse -Force
    }
    $darkRaw = Join-Path $Destination 'Utils\_FilmBorders\cinema35_dark_1920x1080_rgba.raw'
    if ((Get-Item -LiteralPath $darkRaw).Length -ne 1920*1080*4) {
        throw 'Dark 35mm original RGBA texture is missing or has an invalid byte length.'
    }
    Add-Type -AssemblyName System.Drawing
    $darkPng = Join-Path $Destination 'Utils\_FilmBorders\cinema35_dark_1920x1080.png'
    $image = New-Object System.Drawing.Bitmap($darkPng)
    try {
        if ($image.Width -ne 1920 -or $image.Height -ne 1080) {
            throw 'Dark 35mm original PNG must be 1920x1080.'
        }
    } finally { $image.Dispose() }
    # Install the pinned 15 accepted custom borders only into this disposable runtime stage.
    # Never copy a developer's personal User folder.
    & (Join-Path $Source 'dotnet\BuildTools\Install_Bundled_FilmBorders.ps1') -SourceRoot $Source -DestinationRoot $Destination
    if (-not $?) { throw 'Preinstalled film borders verification failed.' }
    # Only sanitize the disposable runtime copy, never the developer defaults.
    $configPath = Join-Path $Destination 'FilmGrain_Config.default.ini'
    $config = [IO.File]::ReadAllText($configPath)
    $config = [regex]::Replace($config, '(?m)^(FFMPEG_DIR|GRAV1SYNTH|GRAIN_ROOT|LUT_ROOT|FRUC_FFMPEG_PATH|FRUC_FFMPEG_SAME_AS_MAIN)=[^\r\n]*', '$1=')
    [IO.File]::WriteAllText($configPath, $config, (New-Object Text.UTF8Encoding($true)))
    $readmePath = Join-Path $Destination 'README_FilmGrain_Studio.txt'
    $readme = [IO.File]::ReadAllText($readmePath)
    $readme = $readme.Replace('README.md', 'https://github.com/rampageX/FilmGrain#readme')
    [IO.File]::WriteAllText($readmePath, $readme, $Utf8NoBom)
    foreach ($relative in $RuntimeFiles) { Assert-File -Root $Destination -RelativePath $relative }
    foreach ($relative in $RuntimeDirectories) { Assert-Directory -Root $Destination -RelativePath $relative }
    # Build relative paths from names, not from absolute path string lengths.
    # TEMP may contain RUNNER~1 while enumeration expands it to runneradmin.
    $script:RuntimeExpectedEntries = @(Get-RuntimeRelativeFiles -Directory $Destination | Sort-Object)
}

function Test-ZipContent {
    param([Parameter(Mandatory = $true)][string]$ZipPath)
    $archive = [System.IO.Compression.ZipFile]::OpenRead($ZipPath)
    try {
        $entries = @($archive.Entries | Where-Object { $_.Name } | ForEach-Object { $_.FullName.Replace('\', '/') } | Sort-Object)
        $difference = @(Compare-Object $script:RuntimeExpectedEntries $entries)
        if ($difference.Count) {
            $details = @($difference | Select-Object -First 20 | ForEach-Object {
                $kind = if ($_.SideIndicator -eq '<=') { 'Missing from ZIP' } else { 'Unexpected in ZIP' }
                $kind + ': ' + $_.InputObject
            }) -join '; '
            throw ('Runtime ZIP does not match the runtime stage. ' + $details)
        }
        # The source-stage audit does not cover the smaller runtime ZIP.
        # These FilmLut assets are needed by the classic-film preview and encoder.
        $filmLutFiles = @($RequiredPackageFiles | ForEach-Object { $_.Replace('\', '/') } |
            Where-Object { $_.StartsWith('_LUT_Tools/FilmLut/', [StringComparison]::OrdinalIgnoreCase) })
        if (@($filmLutFiles | Where-Object { $_ -like '*.cube' }).Count -ne 5) {
            throw 'Release manifest does not contain all five classic-film CUBE profiles.'
        }
        foreach ($required in $filmLutFiles) {
            if ($entries -notcontains $required) { throw ('Required FilmLut asset missing from runtime ZIP: ' + $required) }
        }
        # Require the full immutable 15-style resource collection in every formal Stable.
        $manifestPath = Join-Path $RepositoryRoot 'Utils\_FilmBorders\FGS_Bundled_15.manifest.txt'
        Assert-File -Root $RepositoryRoot -RelativePath 'Utils\_FilmBorders\FGS_Bundled_15.manifest.txt'
        $requiredBorderFiles = @(
            Get-Content -LiteralPath $manifestPath |
            Where-Object { $_ -match '^[0-9a-fA-F]{64}  [A-F0-9]{32}\.(?:png|raw|label|aperture)$' } |
            ForEach-Object { 'Utils/_FilmBorders/User/' + ($_ -split '  ')[1] }
        )
        if ($requiredBorderFiles.Count -ne 60) { throw ('Expected 60 preinstalled border files; got ' + $requiredBorderFiles.Count) }
        foreach ($relative in $requiredBorderFiles) {
            if ($entries -notcontains $relative) { throw ('Stable ZIP is missing required film-border asset: ' + $relative) }
        }
        foreach ($relative in @('_RifeSetup/INSTALL_RIFE.cmd','_RifeSetup/Install_RifeWorker.ps1','_RifeSetup/Install_RifeRuntimeUI.ps1','_RifeSetup/rife-lock.json','_RifeSetup/rife-distribution-lock.json','_RifeSetup/SHA256SUMS.txt')) {
            if ($entries -notcontains $relative) { throw ('Stable ZIP is missing RIFE setup file: ' + $relative) }
        }
        if (@($entries | Where-Object { $_ -match '^_RifeWorker/|^_RifeSetup/.*(?:nvinfer|nvonnxparser|onnxruntime|DirectML|ffmpeg|ffprobe)[^/]*[.]dll$|^_RifeSetup/.*[.]onnx$' }).Count) {
            throw 'External RIFE runtime leaked into Stable ZIP.'
        }
        foreach ($relative in @('_MVUtensils/Plugins/mvutensils.dll','_MVUtensils/Plugins/LICENSE.txt','_MVUtensils/FFTW-COPYING.txt','_MVUtensils/FFTW-COPYRIGHT.txt','_MVUtensils/SOURCE_AND_LICENSES.txt','_MVUtensils/Check_MVUtensils.vpy','_MVUtensils/FilmGrain_MVUtensils.vpy','_MVUtensils/FGS_MVUtensils.py')) {
            if ($entries -notcontains $relative) { throw ('Stable ZIP is missing MVUtensils file: ' + $relative) }
        }
        if (@($entries | Where-Object { $_ -match '^_MVUtensils/.*(?:[.]tar(?:[.]|$)|[.]zip$|[.]whl$|[.]zst$)' }).Count) { throw 'MVUtensils corresponding source leaked into Stable ZIP.' }
        foreach ($relative in @('_QTGMC/qtgmc.exe','_QTGMC/LICENSE','_QTGMC/CREDITS.md','_QTGMC/THIRD-PARTY-LICENSES.txt','_QTGMC/SHA256.txt','_QTGMC/SOURCE_AND_LICENSES.txt')) {
            if ($entries -notcontains $relative) { throw ('Stable ZIP is missing QTGMC file: ' + $relative) }
        }
        if (@($entries | Where-Object { $_ -match '^_QTGMC/.*(?:[.]zip$|[.]rs$|Cargo[.]lock$|/vendor/)' }).Count) { throw 'QTGMC corresponding source leaked into Stable ZIP.' }
        if (@($entries | Where-Object { $_ -match '^(dotnet|Legacy|images|benchmark|[.]github)/' }).Count) { throw 'Developer content found in runtime ZIP.' }
        foreach ($entry in $archive.Entries) {
            if (-not $entry.Name) { continue }
            $stream = $entry.Open()
            try { $stream.CopyTo([IO.Stream]::Null) } finally { $stream.Dispose() }
        }
    } finally { $archive.Dispose() }
}

function New-ReleaseSourceArchive {
    param([string]$CommittedArchive, [string]$Destination, [string]$Commit, [string]$ReleaseVersion, [string]$RuntimeExeHash, [string]$CompactExeHash)
    $inputZip = [IO.Compression.ZipFile]::OpenRead($CommittedArchive)
    $outputZip = $null
    try {
        $outputZip = [IO.Compression.ZipFile]::Open($Destination, [IO.Compression.ZipArchiveMode]::Create)
        $expected = @()
        foreach ($entry in $inputZip.Entries) {
            if (-not $entry.Name) { continue }
            $relative = $entry.FullName.Replace('\', '/')
            if (Test-ExcludedSourcePath $relative) { continue }
            if ($relative -eq 'SOURCE_BUILD_INFO.txt') { throw 'Reserved source build metadata already exists in committed source.' }
            $target = $outputZip.CreateEntry($relative, [IO.Compression.CompressionLevel]::Optimal)
            $target.LastWriteTime = $entry.LastWriteTime
            $sourceStream = $entry.Open()
            $targetStream = $target.Open()
            try { $sourceStream.CopyTo($targetStream) } finally { $targetStream.Dispose(); $sourceStream.Dispose() }
            $expected += $relative
        }
        foreach ($relative in @($RequiredPackageFiles) + @('release.bat', '.github/release/build_release.ps1', '.github/release/release_layout.ps1', '.github/release/grain_analyzers.sha256', '.github/release/occfgv3-lock.json', '.github/release/mvutensils-lock.json', '.github/release/GRAIN_ANALYZER_NOTICE.txt', '.github/workflows/release.yml')) {
            if ($expected -notcontains $relative.Replace('\', '/')) { throw ('Source ZIP required entry missing: ' + $relative) }
        }
        $info = 'Version=v' + $ReleaseVersion + $CrLf + 'Commit=' + $Commit + $CrLf + 'RuntimeExecutableSHA256=' + $RuntimeExeHash + $CrLf + 'CompactExecutableSHA256=' + $CompactExeHash + $CrLf + 'Source=committed HEAD used for the Stable build' + $CrLf
        $metadata = $outputZip.CreateEntry('SOURCE_BUILD_INFO.txt')
        $writer = New-Object IO.StreamWriter($metadata.Open(), $Utf8NoBom)
        try { $writer.Write($info) } finally { $writer.Dispose() }
        $outputZip.Dispose(); $outputZip = $null
    } finally {
        if ($outputZip) { $outputZip.Dispose() }
        $inputZip.Dispose()
    }
    $check = [IO.Compression.ZipFile]::OpenRead($Destination)
    try {
        $actual = @($check.Entries | Where-Object { $_.Name } | ForEach-Object { $_.FullName.Replace('\', '/') })
        if (@(Compare-Object (@($expected) + @('SOURCE_BUILD_INFO.txt')) $actual).Count) { throw 'Source ZIP entry set mismatch.' }
        foreach ($entry in $check.Entries) {
            if (-not $entry.Name) { continue }
            $stream = $entry.Open()
            try { $stream.CopyTo([IO.Stream]::Null) } finally { $stream.Dispose() }
        }
    } finally { $check.Dispose() }
}

$RepositoryRoot = Get-NormalizedFullPath -Path $RepositoryRoot
if (-not (Test-Path -LiteralPath $RepositoryRoot -PathType Container)) {
    throw "Repository root not found: $RepositoryRoot"
}

$gitTopPath = Get-NormalizedFullPath -Path (Get-ReleaseGitTopLevel -Root $RepositoryRoot)
if (-not [string]::Equals($RepositoryRoot, $gitTopPath, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "RepositoryRoot must be the Git top-level directory: $gitTopPath"
}

Test-SourceLayout -Root $RepositoryRoot -ReleaseVersion $Version

if ($ValidateOnly) {
    Write-Host "[FGS] Shared release source validation passed for v$Version."
    exit 0
}

$trackedSource = @(Get-ReleaseTrackedPaths -Root $RepositoryRoot)
$badSource = @($trackedSource | Where-Object { Test-ForbiddenTrackedSourcePath $_ })
if ($badSource.Count) { throw ('Local-only files tracked in release source: ' + ($badSource -join ', ')) }

if (-not $OutputDirectory) {
    $OutputDirectory = $RepositoryRoot
}
$OutputDirectory = Get-NormalizedFullPath -Path $OutputDirectory
if (-not (Test-Path -LiteralPath $OutputDirectory -PathType Container)) {
    New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
}

$name = "FilmGrain_Studio_v${Version}_Stable"
$zipPath = Join-Path $OutputDirectory ($name + '.zip')
$shaPath = $zipPath + '.sha256'
$sourceZipPath = Join-Path $OutputDirectory ("FilmGrain_Studio_v${Version}_Source.zip")
$sourceShaPath = $sourceZipPath + '.sha256'
$sourceZipPending = Join-Path $env:TEMP ('FGS_SourceOutput_' + [guid]::NewGuid().ToString('N') + '.zip')
$sourceCommit = (& git -C $RepositoryRoot rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or $sourceCommit -notmatch '^[0-9a-f]{40,64}$') { throw 'Could not identify source HEAD.' }
$stageRoot = Join-Path $env:TEMP ('FGS_Release_' + [guid]::NewGuid().ToString('N'))
$runtimeRoot = Join-Path $env:TEMP ('FGS_Runtime_' + [guid]::NewGuid().ToString('N'))
$sourceArchive = Join-Path $env:TEMP ('FGS_Source_' + [guid]::NewGuid().ToString('N') + '.zip')

Add-Type -AssemblyName System.IO.Compression.FileSystem

try {
    New-Item -ItemType Directory -Path $stageRoot -Force | Out-Null

    & git -C $RepositoryRoot archive --format=zip "--output=$sourceArchive" HEAD
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $sourceArchive -PathType Leaf)) {
        throw 'git archive failed.'
    }

    [System.IO.Compression.ZipFile]::ExtractToDirectory($sourceArchive, $stageRoot)
    # The repo stores the accepted Dark RAW as a lossless gzip, not a PNG re-encode.
    # The restoration validates exact original SHA256 and aborts if missing.
    & (Join-Path $stageRoot 'dotnet\BuildTools\Restore_FilmBorderDarkAssets.ps1') -Root $stageRoot

    # Validate the committed HEAD before any package-only exclusions are applied.
    Test-SourceLayout -Root $stageRoot -ReleaseVersion $Version

    $occLockBytes=[IO.File]::ReadAllBytes((Join-Path $stageRoot '.github\release\occfgv3-lock.json'))
    $occLock=[Text.Encoding]::UTF8.GetString($occLockBytes) | ConvertFrom-Json
    $mvuLockBytes=[IO.File]::ReadAllBytes((Join-Path $stageRoot '.github/release/mvutensils-lock.json'))
    $mvuLock=[Text.Encoding]::UTF8.GetString($mvuLockBytes) | ConvertFrom-Json
    Remove-PackageExclusions -StageRoot $stageRoot
    Normalize-PackageTextFiles -StageRoot $stageRoot
    Build-DotNetPreview -StageRoot $stageRoot -ReleaseVersion $Version
    Build-GpuAdvancedPreview -StageRoot $stageRoot
    Install-GrainWorkshopRuntime -SourceRoot $RepositoryRoot -StageRoot $stageRoot
    # Reuse the exact verified worker binaries, never upstream portable or TensorRT.
    $rifeInput = $env:FGS_RIFE_WORKER_AUDIT_DIR
    if (-not $rifeInput) { $rifeInput = Join-Path $RepositoryRoot '_RifeSetup' }
    if (-not (Test-Path -LiteralPath $rifeInput -PathType Container)) { throw 'RIFE worker set missing: supply accepted artifact directory or an exact previous _RifeSetup.' }
    & (Join-Path $stageRoot 'dotnet\RifeWorker\Build_RifeSetupKit.ps1') -ArtifactRoot $rifeInput -Destination (Join-Path $stageRoot '_RifeSetup')
    if (-not $?) { throw 'RIFE setup kit validation failed.' }
    # Reuse the exact physical-test EchoFG runtime too. Never silently rebuild
    # native executables or shaders and attach the old physical acceptance.
    $echoInput=$env:FGS_ECHO_RUNTIME_DIR
    if(!$echoInput){$echoInput=Join-Path $RepositoryRoot '_EchoFG'}
    $engineLock=Get-Content -LiteralPath (Join-Path $stageRoot 'dotnet\RifeWorker\rife-distribution-lock.json') -Raw | ConvertFrom-Json
    $echoDest=Join-Path $stageRoot '_EchoFG'
    if(Test-Path -LiteralPath $echoDest){throw 'Unexpected committed EchoFG runtime'}
    $null=[IO.Directory]::CreateDirectory($echoDest)
    foreach($p in $engineLock.echoSHA256.PSObject.Properties){
        $from=Join-Path $echoInput $p.Name
        if(!(Test-Path -LiteralPath $from -PathType Leaf) -or (Get-FileHash -LiteralPath $from -Algorithm SHA256).Hash -ine $p.Value){throw "Accepted EchoFG digest mismatch: $($p.Name)"}
        $to=Join-Path $echoDest $p.Name
        $null=[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
        Copy-Item -LiteralPath $from -Destination $to
        if((Get-FileHash -LiteralPath $to -Algorithm SHA256).Hash -ine $p.Value){throw "Staged EchoFG digest mismatch: $($p.Name)"}
    }
    $occInput=$env:FGS_OCC_RUNTIME_DIR
    if(!$occInput){$occInput=Join-Path $RepositoryRoot '_OccFGv3'}
    $occDest=Join-Path $stageRoot '_OccFGv3'
    if(Test-Path -LiteralPath $occDest){throw 'Unexpected committed OccFGv3 runtime'}
    $null=[IO.Directory]::CreateDirectory($occDest)
    foreach($p in $occLock.runtimeSHA256.PSObject.Properties){
        $from=Join-Path $occInput $p.Name
        if(!(Test-Path -LiteralPath $from -PathType Leaf) -or (Get-FileHash -LiteralPath $from -Algorithm SHA256).Hash -ine $p.Value){throw "Accepted OccFGv3 digest mismatch: $($p.Name)"}
        $to=Join-Path $occDest $p.Name
        $null=[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
        Copy-Item -LiteralPath $from -Destination $to
        if((Get-FileHash -LiteralPath $to -Algorithm SHA256).Hash -ine $p.Value){throw "Staged OccFGv3 digest mismatch: $($p.Name)"}
    }
    # Keep the exact physically accepted MVUtensils native plugin; the producer
    # scripts are built from committed FGS source, not copied from a test package.
    $mvuInput=$env:FGS_MVU_RUNTIME_DIR
    $mvuSourceZip=$env:FGS_MVU_SOURCE_ZIP
    if(!$mvuInput -or !$mvuSourceZip){throw 'Supply the accepted MVUtensils runtime and corresponding source archive via FGS_MVU_RUNTIME_DIR / FGS_MVU_SOURCE_ZIP.'}
    if(!(Test-Path -LiteralPath $mvuSourceZip -PathType Leaf) -or (Get-FileHash -LiteralPath $mvuSourceZip -Algorithm SHA256).Hash -ine $mvuLock.sourceArchiveSHA256){throw 'MVUtensils corresponding source archive digest mismatch'}
    $mvuDest=Join-Path $stageRoot '_MVUtensils'
    if(Test-Path -LiteralPath (Join-Path $mvuDest 'Plugins')){throw 'Unexpected committed MVUtensils plugin runtime'}
    foreach($p in $mvuLock.runtimeSHA256.PSObject.Properties){
        $from=Join-Path $mvuInput $p.Name
        if(!(Test-Path -LiteralPath $from -PathType Leaf) -or (Get-FileHash -LiteralPath $from -Algorithm SHA256).Hash -ine $p.Value){throw "Accepted MVUtensils digest mismatch: $($p.Name)"}
        $to=Join-Path $mvuDest $p.Name
        $null=[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
        Copy-Item -LiteralPath $from -Destination $to
        if((Get-FileHash -LiteralPath $to -Algorithm SHA256).Hash -ine $p.Value){throw "Staged MVUtensils digest mismatch: $($p.Name)"}
    }
    $qtgmcSource=Join-Path $stageRoot '_QtgmcCorrespondingSource'
    Install-QtgmcRuntime -StageRoot $stageRoot -SourceRoot $qtgmcSource
    Test-PackageContent -StageRoot $stageRoot -ReleaseVersion $Version
    New-RuntimeStage -Source $stageRoot -Destination $runtimeRoot

    # Keep verified third-party corresponding source out of the runtime ZIP.
    # The release workflow publishes this companion asset alongside Stable.
    $thirdSourcePath=Join-Path $OutputDirectory 'ThirdParty_CorrespondingSource.zip'
    $thirdStage=Join-Path $env:TEMP ('FGS_ThirdSource_'+[guid]::NewGuid().ToString('N'))
    $null=[IO.Directory]::CreateDirectory($thirdStage)
    try {
        $grain=Join-Path $runtimeRoot '_GrainWorkshop'
        $sourceName='SVT-AV1-Essential-2a341eb3-source.tar.gz'
        foreach($name in @($sourceName,'build_grain_workshop_analyzers.sh','SOURCE_AND_LICENSES.txt')){
            Copy-Item -LiteralPath (Join-Path $grain $name) -Destination $thirdStage
        }
        Copy-Item -LiteralPath (Join-Path $grain 'licenses') -Destination $thirdStage -Recurse
        Copy-Item -LiteralPath (Join-Path $grain 'SHA256SUMS.txt') -Destination $thirdStage
        # Full source for the standalone GPL/MIT executable and shaders, including
        # the exact sibling EchoFG transport used by prepare.py.
        $occSource=Join-Path $thirdStage 'OccFGv3_Source'
        $occExperiments=Join-Path $occSource 'experiments'
        $null=[IO.Directory]::CreateDirectory($occExperiments)
        foreach($component in @('EchoFG','OccFGv3')){
            Copy-Item -LiteralPath (Join-Path $stageRoot ('experiments\'+$component)) -Destination $occExperiments -Recurse
        }
        [IO.File]::WriteAllBytes((Join-Path $occSource 'occfgv3-lock.json'),$occLockBytes)
        Copy-Item -LiteralPath (Join-Path $stageRoot 'LICENSE') -Destination $occSource
        $deblockSource=Join-Path $thirdStage 'NeuralDeblock_Source\experiments'
        $null=[IO.Directory]::CreateDirectory($deblockSource)
        Copy-Item -LiteralPath (Join-Path $stageRoot 'experiments\NeuralDeblock') -Destination $deblockSource -Recurse
        # Preserve the exact accepted source archive, including the FFTW package
        # source, patches, build instructions and upstream GPL source.
        $mvuThird=Join-Path $thirdStage 'MVUtensils_Source'
        $null=[IO.Directory]::CreateDirectory($mvuThird)
        Copy-Item -LiteralPath $mvuSourceZip -Destination (Join-Path $mvuThird $mvuLock.sourceArchiveName)
        [IO.File]::WriteAllBytes((Join-Path $mvuThird 'mvutensils-lock.json'),$mvuLockBytes)
        Move-Item -LiteralPath $qtgmcSource -Destination (Join-Path $thirdStage 'QTGMC_Source')
        if(Test-Path -LiteralPath $thirdSourcePath){Remove-Item -LiteralPath $thirdSourcePath -Force}
        [IO.Compression.ZipFile]::CreateFromDirectory($thirdStage,$thirdSourcePath,[IO.Compression.CompressionLevel]::Optimal,$false)
        $sourceHash=(Get-FileHash -LiteralPath (Join-Path $grain $sourceName) -Algorithm SHA256).Hash.ToLowerInvariant()
        $thirdHash=(Get-FileHash -LiteralPath $thirdSourcePath -Algorithm SHA256).Hash.ToLowerInvariant()
        $qtgmcNotice=Join-Path $runtimeRoot '_QTGMC/SOURCE_AND_LICENSES.txt'
        $qtgmcText="QTGMC v0.6.2 standalone upstream CLI: GPL-2.0-only. Upstream commit 9c737f34763f8584f1c2b7fb03d782859355a407. Original CLI archive SHA256: 21a6d4ca8724b6f71cf1813fd6d6e24d0fad24853b017f74aad10a6f40b5e4b4. The complete corresponding source, weights, locked Cargo dependencies and build instructions are provided in QTGMC_Source in the companion release asset: https://github.com/rampageX/FilmGrain/releases/download/v$Version/ThirdParty_CorrespondingSource.zip`r`nAsset SHA256: $thirdHash`r`nSee LICENSE, CREDITS.md, THIRD-PARTY-LICENSES.txt and SHA256.txt.`r`n"
        [IO.File]::WriteAllText($qtgmcNotice,$qtgmcText,$Utf8NoBom)
        $occNotice=Join-Path $runtimeRoot '_OccFGv3\SOURCE_AND_LICENSES.txt'
        $occText="OccFGv3 standalone runtime: GPL-3.0-or-later; preserved EchoStorm MIT notices. MPCVR-Plus commit $($occLock.upstreamCommit). Accepted FGS source $($occLock.acceptedFGSCommit), Windows CI $($occLock.acceptedCI). Corresponding source and build scripts: OccFGv3_Source/experiments/OccFGv3/Build_Runtime.ps1 and sibling EchoFG in the companion archive. Build with Python and MSVC on Windows using RUNNER_TEMP. Corresponding source asset: https://github.com/rampageX/FilmGrain/releases/download/v$Version/ThirdParty_CorrespondingSource.zip`r`nAsset SHA256: $thirdHash`r`n"
        [IO.File]::WriteAllText($occNotice,$occText,$Utf8NoBom)
        $deblockNotice=Join-Path $runtimeRoot '_Deblock'
        $null=[IO.Directory]::CreateDirectory($deblockNotice)
        Copy-Item -LiteralPath (Join-Path $stageRoot 'experiments\NeuralDeblock\upstream\LICENSE.txt') -Destination (Join-Path $deblockNotice 'GPL-3.0.txt')
        Copy-Item -LiteralPath (Join-Path $stageRoot 'experiments\NeuralDeblock\UPSTREAM.txt') -Destination $deblockNotice
        $deblockText="Grid/Neural Deblock standalone embedded runtime: GPL-3.0-or-later. MPCVR-Plus 3.8 commit 077b1ca6109ca9cf53cac4d20143ebc1b7534edd. FGS source and Windows build scripts: NeuralDeblock_Source/experiments/NeuralDeblock/Build_Runtime.ps1 in the companion archive. Corresponding source asset: https://github.com/rampageX/FilmGrain/releases/download/v$Version/ThirdParty_CorrespondingSource.zip`r`nAsset SHA256: $thirdHash`r`n"
        [IO.File]::WriteAllText((Join-Path $deblockNotice 'SOURCE_AND_LICENSES.txt'),$deblockText,$Utf8NoBom)
        $mvuNotice=Join-Path $runtimeRoot '_MVUtensils/SOURCE_AND_LICENSES.txt'
        $mvuText="MVUtensils standalone VapourSynth plugin: GPL-2.0-or-later; statically linked FFTW 3.3.11-2, GPL-2.0-or-later. Upstream commit $($mvuLock.upstreamCommit). Accepted native runtime FGS source $($mvuLock.acceptedFGSCommit), Windows CI $($mvuLock.acceptedCI). Accepted producer source $($mvuLock.acceptedProducerCommit), Windows CI $($mvuLock.acceptedProducerCI). Full corresponding sources and build instructions: MVUtensils_Source/$($mvuLock.sourceArchiveName) in the companion archive. See Plugins/LICENSE.txt and FFTW-COPYING.txt / FFTW-COPYRIGHT.txt. Corresponding source asset: https://github.com/rampageX/FilmGrain/releases/download/v$Version/ThirdParty_CorrespondingSource.zip`r`nAsset SHA256: $thirdHash`r`nMVUtensils corresponding source SHA256: $($mvuLock.sourceArchiveSHA256)`r`n"
        [IO.File]::WriteAllText($mvuNotice,$mvuText,$Utf8NoBom)
        $notice=Join-Path $grain 'SOURCE_AND_LICENSES.txt'
        $text=[IO.File]::ReadAllText($notice).Replace('The complete corresponding upstream git archive is included as','The complete corresponding upstream git archive is provided in the companion release asset as')
        $text += "`r`nCorresponding source asset: https://github.com/rampageX/FilmGrain/releases/download/v$Version/ThirdParty_CorrespondingSource.zip`r`nAsset SHA256: $thirdHash`r`nUpstream archive SHA256: $sourceHash`r`n"
        [IO.File]::WriteAllText($notice,$text,$Utf8NoBom)
        foreach($name in @($sourceName,'build_grain_workshop_analyzers.sh')){Remove-Item -LiteralPath (Join-Path $grain $name) -Force}
        $manifest=Join-Path $grain 'SHA256SUMS.txt'
        [IO.File]::WriteAllLines($manifest,[string[]]@([IO.File]::ReadAllLines($manifest) | Where-Object {$_ -notmatch '  SVT-AV1-Essential-2a341eb3-source[.]tar[.]gz$'}),$Utf8NoBom)
        $script:RuntimeExpectedEntries=@(Get-RuntimeRelativeFiles -Directory $runtimeRoot | Sort-Object)
        Write-Host ('[FGS] Third-party corresponding source SHA256: '+$thirdHash)
    } finally {Remove-Item -LiteralPath $thirdStage -Recurse -Force}

    if (Test-Path -LiteralPath $zipPath) {
        Remove-Item -LiteralPath $zipPath -Force
    }
    if (Test-Path -LiteralPath $shaPath) {
        Remove-Item -LiteralPath $shaPath -Force
    }

    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $runtimeRoot,
        $zipPath,
        [System.IO.Compression.CompressionLevel]::Optimal,
        $false
    )

    Test-ZipContent -ZipPath $zipPath

    $hash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
    [System.IO.File]::WriteAllText(
        $shaPath,
        ($hash + '  ' + [System.IO.Path]::GetFileName($zipPath) + $CrLf),
        $Utf8NoBom
    )

    $runtimeExeHash = (Get-FileHash -LiteralPath (Join-Path $runtimeRoot 'FilmGrain_Studio.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
    New-ReleaseSourceArchive -CommittedArchive $sourceArchive -Destination $sourceZipPending -Commit $sourceCommit -ReleaseVersion $Version -RuntimeExeHash $runtimeExeHash -CompactExeHash ((Get-FileHash -LiteralPath (Join-Path $runtimeRoot 'FilmGrain_Studio_Compact.exe') -Algorithm SHA256).Hash.ToLowerInvariant())
    $sourceHash = (Get-FileHash -LiteralPath $sourceZipPending -Algorithm SHA256).Hash.ToLowerInvariant()
    Move-Item -LiteralPath $sourceZipPending -Destination $sourceZipPath -Force
    [IO.File]::WriteAllText($sourceShaPath, ($sourceHash + '  ' + [IO.Path]::GetFileName($sourceZipPath) + $CrLf), $Utf8NoBom)
    Write-Host "[FGS] Source ZIP    : $sourceZipPath"
    Write-Host "[FGS] Source SHA256 : $sourceShaPath"
    Write-Host "[FGS] Source commit : $sourceCommit"

    Write-Host "[FGS] Shared release build passed."
    Write-Host "[FGS] ZIP    : $zipPath"
    Write-Host "[FGS] SHA256 : $shaPath"
    Write-Host "[FGS] Digest : $hash"
}
finally {
    if (Test-Path -LiteralPath $sourceZipPending) {
        Remove-Item -LiteralPath $sourceZipPending -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path -LiteralPath $runtimeRoot) {
        Remove-Item -LiteralPath $runtimeRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path -LiteralPath $stageRoot) {
        Remove-Item -LiteralPath $stageRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path -LiteralPath $sourceArchive) {
        Remove-Item -LiteralPath $sourceArchive -Force -ErrorAction SilentlyContinue
    }
}
