$ErrorActionPreference='Stop'
Set-StrictMode -Version 2.0
$root=$PSScriptRoot
$work=Join-Path $root ('Run-'+[guid]::NewGuid().ToString('N').Substring(0,10))
$report=Join-Path $work 'Report'
$null=[IO.Directory]::CreateDirectory($report)
$oldTemp=$env:TEMP; $oldTmp=$env:TMP
$env:TEMP=$work; $env:TMP=$work
function Ask([string]$label,[string]$default='') {
    $v=(Read-Host $label).Trim().Trim('"')
    if (-not $v) { $v=$default }
    if (-not $v) { throw "Required: $label" }
    return $v
}
function NeedFile([string]$path) {
    $f=Get-Item -LiteralPath $path
    if ($f.PSIsContainer) { throw "Expected file: $path" }
    return $f.FullName
}
function NeedDir([string]$path) {
    $d=Get-Item -LiteralPath $path
    if (-not $d.PSIsContainer) { throw "Expected directory: $path" }
    return $d.FullName
}
try {
    $exe=NeedFile (Join-Path $root 'FilmGrain_Studio.exe')
    $portable=NeedFile (Ask 'Original v1.0.2 portable ZIP')
    $dotnet=NeedFile (Ask 'Pinned .NET 10.0.404 dotnet.exe')
    $gxx=NeedFile (Ask 'MSYS2 UCRT64 g++.exe' 'D:\msys64\ucrt64\bin\g++.exe')
    $trt=NeedDir (Ask 'Existing external TensorRT 10.14.1.48 directory')
    $ff=NeedFile (Ask 'FFmpeg.exe' 'E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe')
    $inputFile=NeedFile (Ask 'One progressive SDR CFR test video (whole file; recommend 20-60s)')
    $target=Ask 'Target FPS [60]' '60'
    $qp=Ask 'CQP [22]' '22'
    $container=(Ask 'Container [MKV]' 'MKV').ToUpperInvariant()
    if ($container -notin @('MKV','MP4')) { throw 'Container must be MKV or MP4' }
    $build=Join-Path $work 'Build'
    & (Join-Path $root 'RifeWorker\Build_RifeWorker.ps1') -PortableZip $portable -DotnetExe $dotnet -GxxExe $gxx -WorkRoot $build -StartupProbe
    if (-not $?) { throw 'Worker build failed' }
    $dirs=@(Get-ChildItem -LiteralPath $build -Directory -Filter 'build-*')
    if ($dirs.Count -ne 1) { throw 'Expected exactly one fresh worker build' }
    $buildDir=$dirs[0].FullName
    $runtime=Join-Path $buildDir 'worker'
    $buildReport=Join-Path $report 'Build'
    $null=[IO.Directory]::CreateDirectory($buildReport)
    foreach ($file in @(Get-ChildItem -LiteralPath $buildDir -File | Where-Object {$_.Extension -in @('.log','.txt','.json')})) {
        Copy-Item -LiteralPath $file.FullName -Destination $buildReport
    }
    Copy-Item -LiteralPath (Join-Path $buildDir 'StartupProbe') -Destination $buildReport -Recurse
    $test=Join-Path $root 'tests\Test_RifeP04B.ps1'
    & $test -Exe $exe -Root (Join-Path $report 'Contract')
    & $test -Exe $exe -Root (Join-Path $work 'Production') -InputFile $inputFile -Ffmpeg $ff -Worker $runtime -TensorRT $trt -Target $target -QP $qp -Container $container
    if (-not $?) { throw 'Production test failed' }
    Write-Host 'PASS. Check the output picture and audio synchronization.'
    'PASS' | Set-Content -LiteralPath (Join-Path $report 'Result.txt') -Encoding ascii
} catch {
    $_ | Out-String | Set-Content -LiteralPath (Join-Path $report 'Failure.txt') -Encoding UTF8
    Write-Host $_ -ForegroundColor Red
    throw
} finally {
    $production=Join-Path $work 'Production'
    if (Test-Path -LiteralPath $production) {
        foreach ($file in @(Get-ChildItem -LiteralPath $production -File | Where-Object {$_.Extension -in @('.log','.json')})) {
            Copy-Item -LiteralPath $file.FullName -Destination $report
        }
    }
    $buildInfo=Join-Path $root 'BUILD_INFO.txt'
    if (Test-Path -LiteralPath $buildInfo) { Copy-Item -LiteralPath $buildInfo -Destination $report }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive=Join-Path $root ('Report_P04B_'+[guid]::NewGuid().ToString('N').Substring(0,8)+'.zip')
    [IO.Compression.ZipFile]::CreateFromDirectory($report,$archive)
    $env:TEMP=$oldTemp; $env:TMP=$oldTmp
    Write-Host "Report: $archive"
}
