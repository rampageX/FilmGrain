$ErrorActionPreference='Stop'
Set-StrictMode -Version 2.0
$root=$PSScriptRoot
$work=Join-Path $root ('Run-'+[guid]::NewGuid().ToString('N').Substring(0,10))
$report=Join-Path $work 'Report'
$null=[IO.Directory]::CreateDirectory($report)
$old=@{}
foreach ($key in @('TEMP','TMP','AFG_OUTPUT','AFG_STARTUP_PROBE')) { $old[$key]=[Environment]::GetEnvironmentVariable($key,'Process') }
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
function RequireHash([string]$path,[string]$hash) {
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ine $hash) { throw "SHA256 mismatch: $path" }
}
try {
    $drive=[IO.Path]::GetPathRoot($root)
    if ($drive -ieq 'Z:\' -or ([IO.DriveInfo]::new($drive)).DriveType -ne [IO.DriveType]::Fixed) { throw 'Use a fixed physical disk.' }
    $prefix=[IO.Path]::GetFullPath($root).TrimEnd('\')+'\'
    foreach ($line in Get-Content -LiteralPath (Join-Path $root 'SHA256.txt')) {
        if ($line -notmatch '^([0-9a-fA-F]{64})  (.+)$') { throw 'Invalid package hash manifest' }
        $expected=$Matches[1]
        $file=[IO.Path]::GetFullPath((Join-Path $root $Matches[2]))
        if (-not $file.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)) { throw 'Invalid package-relative path' }
        RequireHash (NeedFile $file) $expected
    }
    Copy-Item -LiteralPath (Join-Path $root 'BUILD_INFO.txt'),(Join-Path $root 'SHA256.txt') -Destination $report
    Copy-Item -LiteralPath (Join-Path $root 'BuildEvidence') -Destination (Join-Path $report 'Build') -Recurse
    $lock=Get-Content -LiteralPath (Join-Path $root 'RifeWorker\rife-lock.json') -Raw | ConvertFrom-Json
    $exe=NeedFile (Join-Path $root 'FilmGrain_Studio.exe')
    $portable=NeedFile (Ask 'Original v1.0.2 portable ZIP')
    RequireHash $portable $lock.upstream.portableSha256
    $trt=NeedDir (Ask 'Existing external TensorRT 10.14.1.48 directory')
    $ff=NeedFile (Ask 'FFmpeg.exe' 'E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe')
    $inputFile=NeedFile (Ask 'One progressive SDR CFR test video (whole file; recommend 20-60s)')
    $target=Ask 'Target FPS [60]' '60'
    $quality=Ask 'CQ quality [22]' '22'
    $container=(Ask 'Container [MKV]' 'MKV').ToUpperInvariant()
    if ($container -notin @('MKV','MP4')) { throw 'Container must be MKV or MP4' }
    # Reuse the CI-built FGS worker. Stage the user's exact original runtime locally.
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $unpack=Join-Path $work 'Portable'
    [IO.Compression.ZipFile]::ExtractToDirectory($portable,$unpack)
    $name='AIVideoFrameGeneration.Capture'
    $hosts=@(Get-ChildItem -LiteralPath $unpack -Filter ($name+'.exe') -File -Recurse | Where-Object {$_.Directory.Name -eq 'FrameGeneration' -and $_.Directory.Parent.Name -eq 'runtime'})
    if ($hosts.Count -ne 1) { throw 'Portable runtime layout mismatch' }
    $runtime=Join-Path $work 'Worker'
    Move-Item -LiteralPath $hosts[0].Directory.FullName -Destination $runtime
    Remove-Item -LiteralPath $unpack -Recurse -Force
    RequireHash (Join-Path $runtime 'InterpolatIt.Core.dll') $lock.upstream.coreSha256
    RequireHash (Join-Path (Join-Path $runtime 'models') $lock.upstream.model) $lock.upstream.modelSha256
    foreach ($file in @(($name+'.dll'),'FGS_RifeSupervisor.exe','FGS_RifeNvdec.dll','FGS_RifeNvenc.dll','FGS_RifeGpuBridge.dll')) {
        Copy-Item -LiteralPath (Join-Path (Join-Path $root 'WorkerBinaries') $file) -Destination $runtime -Force
    }
    # Convert the original WinGUI apphost to the already validated console subsystem.
    $apphost=Join-Path $runtime ($name+'.exe')
    $pe=[IO.File]::ReadAllBytes($apphost)
    $offset=[BitConverter]::ToInt32($pe,60)+24+68
    if ([BitConverter]::ToUInt16($pe,$offset) -notin @(2,3)) { throw 'Unexpected apphost subsystem' }
    $pe[$offset]=3; $pe[$offset+1]=0
    [IO.File]::WriteAllBytes($apphost,$pe)
    $startup=Join-Path $report 'LocalStartup'
    $null=[IO.Directory]::CreateDirectory($startup)
    $env:AFG_OUTPUT=$startup
    $env:AFG_STARTUP_PROBE='1'
    $supervisor=Join-Path $runtime 'FGS_RifeSupervisor.exe'
    Push-Location -LiteralPath $runtime
    try { & $supervisor $apphost $runtime $startup ([string]$PID) '-'; $code=$LASTEXITCODE } finally { Pop-Location }
    if ($code -ne 0 -or -not (Select-String -LiteralPath (Join-Path $startup 'Stage.log') -Pattern 'startup-probe-success-no-gpu' -Quiet)) { throw 'Local worker startup failed' }
    foreach ($key in @('AFG_OUTPUT','AFG_STARTUP_PROBE')) { [Environment]::SetEnvironmentVariable($key,$old[$key],'Process') }
    $test=Join-Path $root 'tests\Test_RifeP04B.ps1'
    & $test -Exe $exe -Root (Join-Path $report 'Contract')
    & $test -Exe $exe -Root (Join-Path $work 'Production') -InputFile $inputFile -Ffmpeg $ff -Worker $runtime -TensorRT $trt -Target $target -Quality $quality -Container $container
    if (-not $?) { throw 'Production test failed' }
    Write-Host 'PASS. Check the output picture and audio synchronization.'
    'PASS' | Set-Content -LiteralPath (Join-Path $report 'Result.txt') -Encoding ascii
} catch {
    $_ | Out-String | Set-Content -LiteralPath (Join-Path $report 'Failure.txt') -Encoding UTF8
    Write-Host $_ -ForegroundColor Red
    throw
} finally {
    try {
        $production=Join-Path $work 'Production'
        if (Test-Path -LiteralPath $production) {
            foreach ($file in @(Get-ChildItem -LiteralPath $production -File | Where-Object {$_.Extension -in @('.log','.json')})) {
                Copy-Item -LiteralPath $file.FullName -Destination $report
            }
        }
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $archive=Join-Path $root ('Report_P04B_'+[guid]::NewGuid().ToString('N').Substring(0,8)+'.zip')
        [IO.Compression.ZipFile]::CreateFromDirectory($report,$archive)
        Write-Host "Report: $archive"
    } finally {
        foreach ($key in $old.Keys) { [Environment]::SetEnvironmentVariable($key,$old[$key],'Process') }
    }
}
