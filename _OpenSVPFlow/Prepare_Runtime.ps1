param(
    [string]$Output = (Join-Path $PSScriptRoot 'Runtime'),
    [string]$CrtDir = '',
    [string]$RebuiltWheels = '',
    [switch]$UseBuildMachineCrt
)
$ErrorActionPreference = 'Stop'
if ($UseBuildMachineCrt) {
    if ($CrtDir) { throw 'Specify either CrtDir or UseBuildMachineCrt, not both.' }
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $vs = (& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath | Select-Object -First 1)
    if (-not $vs) { throw 'Visual Studio C++ REDIST source not found.' }
    $redist = Join-Path $vs 'VC\Redist\MSVC'
    $candidates = @(Get-ChildItem -LiteralPath $redist -Directory | Where-Object { $_.Name -match '^\d+\.\d+\.\d+$' } | Sort-Object { [version]$_.Name } -Descending)
    foreach ($version in $candidates) {
        foreach ($edition in @('Microsoft.VC143.CRT','Microsoft.VC145.CRT')) {
            $candidate = Join-Path $version.FullName ('x64\' + $edition)
            if (Test-Path -LiteralPath (Join-Path $candidate 'msvcp140.dll') -PathType Leaf) { $CrtDir = $candidate; break }
        }
        if ($CrtDir) { break }
    }
    if (-not $CrtDir) { throw 'Official x64 CRT REDIST directory not found.' }
    foreach ($name in @('msvcp140.dll','vcruntime140.dll','vcruntime140_1.dll')) {
        $sig = Get-AuthenticodeSignature -LiteralPath (Join-Path $CrtDir $name)
        if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch 'Microsoft Corporation') { throw ('Unverified CRT: ' + $name) }
    }
}
if (Test-Path -LiteralPath $Output) { throw 'Runtime already exists. Preserve it and use a fresh test copy.' }
$work = Join-Path ([IO.Path]::GetTempPath()) ('FGS-SVP-bootstrap-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
try {
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $archive = Join-Path $work 'python-3.14.10-embed-amd64.zip'
    Write-Host 'Downloading fixed CPython embedded archive...'
    Invoke-WebRequest -UseBasicParsing -Uri 'https://www.python.org/ftp/python/3.14.10/python-3.14.10-embed-amd64.zip' -OutFile $archive
    if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ine '90905e64a840557d8c1bc4f5b74db3d7ee85e3ffb217611cac1c7813acea4159') { throw 'Python archive SHA256 mismatch.' }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $bootstrap = Join-Path $work 'Python'
    [IO.Compression.ZipFile]::ExtractToDirectory($archive,$bootstrap)
    $python = Join-Path $bootstrap 'python.exe'
    $argsList = @((Join-Path $PSScriptRoot 'build_portable_runtime.py'),'--output',$Output,'--python-archive',$archive)
    if ($CrtDir) { $argsList += @('--crt-dir',$CrtDir) }
    if ($RebuiltWheels) { $argsList += @('--rebuilt-wheels',$RebuiltWheels) }
    & $python @argsList
    if ($LASTEXITCODE -ne 0) { throw 'Portable Runtime build failed.' }
    $pipe = Join-Path $Output 'Lib\site-packages\vapoursynth\vspipe.exe'
    & $pipe --version
    if ($LASTEXITCODE -ne 0) { throw 'VSPipe failed. Verify the installed Microsoft x64 VC Runtime or use the official REDIST source.' }
    Write-Host 'Portable Runtime ready. No Python, pip or VapourSynth installed on Windows.'
    if (-not $CrtDir) { Write-Host 'Local test uses the existing system VC Runtime if required; no system files copied.' }
} finally {
    if ([IO.Directory]::Exists($work)) { [IO.Directory]::Delete($work,$true) }
}
