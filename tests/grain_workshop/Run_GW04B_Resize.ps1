param(
    [string]$FFmpeg = '',
    [string]$Python = 'D:\msys64\ucrt64\bin\python.exe'
)
$ErrorActionPreference = 'Stop'
$fgs = Split-Path -Parent $PSScriptRoot
$app = Join-Path $fgs 'FilmGrain_Studio.exe'
$writer = Join-Path $fgs 'GrainWorkshop_TestTools\ReferenceWriter'
$audit = Join-Path $PSScriptRoot 'GW03Audit.exe'
$test = Join-Path $PSScriptRoot 'gw04_svt_route_check.py'
foreach ($file in @($Python,$app,$audit,$test,(Join-Path $writer 'grav1synth.exe'))) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw ('Missing: '+$file) }
}
$stamp = (Get-Date -Format 'yyyyMMdd_HHmmss')+'_'+([Guid]::NewGuid().ToString('N').Substring(0,6))
$out = Join-Path $PSScriptRoot ('Results_'+$stamp)
[void](New-Item -ItemType Directory -Path $out)
$log = Join-Path $out 'console.log'
$zip = Join-Path $PSScriptRoot ('Results_GW04B_Resize_'+$stamp+'.zip')
$arguments = @($test,$out,$audit,$app,$writer,'--gpu-resize')
if ($FFmpeg) {
    if (-not (Test-Path -LiteralPath $FFmpeg -PathType Leaf)) { throw ('Missing FFmpeg: '+$FFmpeg) }
    $arguments += @('--ffmpeg',$FFmpeg)
}
$code = 1
try {
    $ErrorActionPreference = 'Continue'
    & $Python @arguments 2>&1 | Tee-Object -FilePath $log
    $code = $LASTEXITCODE
} finally {
    $ErrorActionPreference = 'Stop'
    ('ExitCode='+$code) | Set-Content -LiteralPath (Join-Path $out 'EXIT_CODE.txt') -Encoding ascii
    Get-FileHash -LiteralPath $app,$audit -Algorithm SHA256 | Format-List | Out-String | Set-Content -LiteralPath (Join-Path $out 'EXECUTABLES_SHA256.txt') -Encoding utf8
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($out,$zip)
    Write-Host ('Results: '+$zip)
}
if ($code -ne 0) { Write-Host 'FAILED - send the result ZIP.' -ForegroundColor Red } else { Write-Host 'PASS - send the result ZIP.' -ForegroundColor Green }
exit $code
