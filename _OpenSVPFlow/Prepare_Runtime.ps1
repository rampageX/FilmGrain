param(
    [string]$Output = (Join-Path $PSScriptRoot 'Runtime'),
    [string]$CrtDir = ''
)
$ErrorActionPreference = 'Stop'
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
