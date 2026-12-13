[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$PortableZip,
    [Parameter(Mandatory=$true)][string]$WorkerBinaries,
    [Parameter(Mandatory=$true)][string]$Destination,
    [string]$TensorRTDirectory,
    [switch]$WorkerOnly,
    [ValidateSet("75","89")][string]$ComputeCapability="89"
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version 2.0
$lock=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'rife-lock.json') -Raw | ConvertFrom-Json
$tensorHashes=[ordered]@{}
foreach($p in $lock.upstream.tensorRTExpectedSha256.PSObject.Properties){if($p.Name -notlike 'nvinfer_builder_resource*'){$tensorHashes[$p.Name]=$p.Value}}
if($ComputeCapability -eq '75'){$tensorHashes['nvinfer_builder_resource_sm75_10.dll']=$lock.upstream.tensorRTSM75Sha256}
else{$tensorHashes['nvinfer_builder_resource_sm89_10.dll']=$lock.upstream.tensorRTExpectedSha256.'nvinfer_builder_resource_sm89_10.dll'}
function RequireHash([string]$path,[string]$expected) {
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ine $expected) { throw "SHA256 mismatch: $path" }
}
$PortableZip=(Get-Item -LiteralPath $PortableZip).FullName
$WorkerBinaries=(Get-Item -LiteralPath $WorkerBinaries).FullName
$dest=[IO.Path]::GetFullPath($Destination)
$parent=[IO.Path]::GetDirectoryName($dest)
$drive=[IO.Path]::GetPathRoot($dest)
if ($drive -ieq 'Z:\' -or ([IO.DriveInfo]::new($drive)).DriveType -ne [IO.DriveType]::Fixed) { throw 'Use a fixed physical disk.' }
if (Test-Path -LiteralPath $dest) { throw "Destination exists; no overwrite: $dest" }
if ($WorkerOnly -and $TensorRTDirectory) { throw 'Choose WorkerOnly or an external TensorRT directory, not both.' }
if (-not $WorkerOnly -and [string]::IsNullOrWhiteSpace($TensorRTDirectory)) { throw 'Provide the locked external TensorRT runtime or explicitly select WorkerOnly.' }
RequireHash $PortableZip $lock.upstream.portableSha256
if (-not $WorkerOnly) {
    $TensorRTDirectory=(Get-Item -LiteralPath $TensorRTDirectory).FullName
    foreach ($entry in $tensorHashes.GetEnumerator()) {
        RequireHash (Join-Path $TensorRTDirectory $entry.Key) $entry.Value
    }
}
$null=[IO.Directory]::CreateDirectory($parent)
$work=Join-Path $parent ('__FGS_RIFE_INSTALL_'+[guid]::NewGuid().ToString('N'))
$null=[IO.Directory]::CreateDirectory($work)
$old=@{}
foreach ($key in @('TEMP','TMP','AFG_OUTPUT','AFG_STARTUP_PROBE')) { $old[$key]=[Environment]::GetEnvironmentVariable($key,'Process') }
try {
    $env:TEMP=$work; $env:TMP=$work
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $unpack=Join-Path $work 'Portable'
    [IO.Compression.ZipFile]::ExtractToDirectory($PortableZip,$unpack)
    $name='AIVideoFrameGeneration.Capture'
    $hosts=@(Get-ChildItem -LiteralPath $unpack -Filter ($name+'.exe') -File -Recurse | Where-Object {$_.Directory.Name -eq 'FrameGeneration' -and $_.Directory.Parent.Name -eq 'runtime'})
    if ($hosts.Count -ne 1) { throw 'Portable runtime layout mismatch.' }
    $source=$hosts[0].Directory.FullName
    $runtime=Join-Path $work 'Worker'
    $null=[IO.Directory]::CreateDirectory($runtime)
    foreach ($item in Get-ChildItem -LiteralPath $source -Force) { Copy-Item -LiteralPath $item.FullName -Destination $runtime -Recurse -Force }
    RequireHash (Join-Path $runtime 'InterpolatIt.Core.dll') $lock.upstream.coreSha256
    foreach($p in $lock.upstream.fp16Models.PSObject.Properties){RequireHash (Join-Path (Join-Path $runtime 'models') $p.Name) $p.Value}
    foreach ($file in @(($name+'.dll'),'FGS_RifeSupervisor.exe','FGS_RifeNvdec.dll','FGS_RifeNvenc.dll','FGS_RifeGpuBridge.dll')) {
        Copy-Item -LiteralPath (Join-Path $WorkerBinaries $file) -Destination $runtime -Force
    }
    $apphost=Join-Path $runtime ($name+'.exe')
    $pe=[IO.File]::ReadAllBytes($apphost)
    $offset=[BitConverter]::ToInt32($pe,60)+24+68
    if ([BitConverter]::ToUInt16($pe,$offset) -notin @(2,3)) { throw 'Unexpected apphost subsystem.' }
    $pe[$offset]=3; $pe[$offset+1]=0
    [IO.File]::WriteAllBytes($apphost,$pe)
    # Preserve the actual upstream package notices outside the runtime subtree as well.
    $notices=Join-Path $runtime 'UpstreamNotices'
    foreach ($file in @(Get-ChildItem -LiteralPath $unpack -Recurse -File | Where-Object {$_.Name -match '(?i)^(license|licence|copying|notice|third.party.notices|thirdpartynotices)([._-].*)?$'})) {
        $relative=$file.FullName.Substring($unpack.Length+1)
        $target=Join-Path $notices $relative
        $null=[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
        Copy-Item -LiteralPath $file.FullName -Destination $target
    }
    if (-not $WorkerOnly) {
        $trt=Join-Path $runtime 'TensorRT'
        $null=[IO.Directory]::CreateDirectory($trt)
        foreach ($entry in $tensorHashes.GetEnumerator()) {
            $target=Join-Path $trt $entry.Key
            Copy-Item -LiteralPath (Join-Path $TensorRTDirectory $entry.Key) -Destination $target
            RequireHash $target $entry.Value
        }
    }
    $startup=Join-Path $work 'StartupProbe'
    $null=[IO.Directory]::CreateDirectory($startup)
    $env:AFG_OUTPUT=$startup; $env:AFG_STARTUP_PROBE='2'
    $supervisor=Join-Path $runtime 'FGS_RifeSupervisor.exe'
    Push-Location -LiteralPath $runtime
    try { & $supervisor $apphost $runtime $startup ([string]$PID) '-'; $code=$LASTEXITCODE } finally { Pop-Location }
    $stageLog=Join-Path $startup 'Stage.log'
    if ($code -ne 0 -or -not (Select-String -LiteralPath $stageLog -Pattern 'startup-probe-success-no-gpu' -Quiet) -or
        -not (Select-String -LiteralPath $stageLog -Pattern 'color-shader-contract-success-no-gpu' -Quiet)) { throw 'Local worker startup contract failed.' }
    Copy-Item -LiteralPath $startup -Destination (Join-Path $runtime 'InstallEvidence') -Recurse
    $manifest=@(Get-ChildItem -LiteralPath $runtime -Recurse -File | Sort-Object FullName | ForEach-Object {
        (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash+'  '+$_.FullName.Substring($runtime.Length+1)
    })
    $manifest | Set-Content -LiteralPath (Join-Path $runtime 'InstalledSHA256.txt') -Encoding UTF8
    if (Test-Path -LiteralPath $dest) { throw 'Destination appeared during installation.' }
    [IO.Directory]::Move($runtime,$dest)
    Write-Host "Portable worker installed: $dest"
    if ($WorkerOnly) { Write-Host 'Worker-only startup verified; external TensorRT and real GPU acceptance still required.' }
} finally {
    foreach ($key in $old.Keys) { [Environment]::SetEnvironmentVariable($key,$old[$key],'Process') }
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
}
