$ErrorActionPreference='Stop'
Set-StrictMode -Version 2.0
$kit=$PSScriptRoot
$lock=Get-Content -LiteralPath (Join-Path $kit 'rife-distribution-lock.json') -Raw | ConvertFrom-Json
# The accepted lock remains intact. A separately staged internal candidate
# selects its own validated worker hashes; the normal installer is unchanged.
$marker=Join-Path (Split-Path -Parent $kit) 'FGS_VFR_CANDIDATE.txt'
if(Test-Path -LiteralPath $marker -PathType Leaf){
    $lock=Get-Content -LiteralPath (Join-Path $kit 'rife-vfr-candidate-lock.json') -Raw | ConvertFrom-Json
    if($lock.schema -ne 1 -or $lock.gpuQualification -ne 'NOT_RUN' -or (Get-Content -LiteralPath $marker -Raw).Trim() -ne $lock.engineCommit){throw 'VFR candidate kit identity mismatch.'}
}
$runtime=Get-Content -LiteralPath (Join-Path $kit 'rife-lock.json') -Raw | ConvertFrom-Json
function RequireHash([string]$path,[string]$expected){
    if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ine $expected){throw "RIFE digest mismatch: $path"}
}
function GetCapability {
    $smi=Get-Command nvidia-smi.exe -ErrorAction SilentlyContinue
    if(!$smi){throw 'NVIDIA compute capability detection unavailable (nvidia-smi.exe).'}
    $values=@(& $smi.Source --query-gpu=compute_cap --format=csv,noheader,nounits)
    if($LASTEXITCODE -ne 0 -or $values.Count -ne 1){throw 'RIFE requires exactly one detected NVIDIA GPU.'}
    $cap=$values[0].Trim().Replace('.','')
    if($cap -notin @('75','89')){throw "RIFE GPU architecture SM$cap is not admitted by this candidate."}
    return $cap
}
function TensorHashes([string]$cap){
    $hashes=[ordered]@{}
    foreach($p in $runtime.upstream.tensorRTExpectedSha256.PSObject.Properties){
        if($p.Name -notlike 'nvinfer_builder_resource*'){$hashes[$p.Name]=$p.Value}
    }
    if($cap -eq '75'){$hashes['nvinfer_builder_resource_sm75_10.dll']=$runtime.upstream.tensorRTSM75Sha256}
    elseif($cap -eq '89'){$hashes['nvinfer_builder_resource_sm89_10.dll']=$runtime.upstream.tensorRTExpectedSha256.'nvinfer_builder_resource_sm89_10.dll'}
    else{throw 'Unsupported RIFE compute capability.'}
    return $hashes
}
$cap=GetCapability;$tensorHashes=TensorHashes $cap
$worker=Join-Path $kit 'WorkerBinaries'
foreach($p in $lock.workerSHA256.PSObject.Properties){RequireHash (Join-Path $worker $p.Name) $p.Value}
$dest=Join-Path (Split-Path -Parent $kit) '_RifeWorker'
if(Test-Path -LiteralPath $dest){
    # Existing runtime is never replaced or deleted automatically.
    foreach($p in $lock.workerSHA256.PSObject.Properties){RequireHash (Join-Path $dest $p.Name) $p.Value}
    RequireHash (Join-Path $dest 'InterpolatIt.Core.dll') $runtime.upstream.coreSha256
    foreach($p in $runtime.upstream.fp16Models.PSObject.Properties){RequireHash (Join-Path (Join-Path $dest 'models') $p.Name) $p.Value}
    foreach($p in $tensorHashes.GetEnumerator()){RequireHash (Join-Path (Join-Path $dest 'TensorRT') $p.Key) $p.Value}
    Write-Host 'Existing exact RIFE runtime retained. No installation needed.'
    return
}
Write-Host "Original upstream portable: $($runtime.upstream.portableUrl)"
Write-Host 'Supply the original ZIP and the already obtained TensorRT 10.14.1.48 matching GPU directory.'
Write-Host 'The installer does not download, overwrite, or use AppData.'
$zip=(Read-Host 'Original portable ZIP path').Trim().Trim('"')
$trt=(Read-Host 'TensorRT directory path').Trim().Trim('"')
if(!$zip -or !$trt){throw 'Both external inputs are required'}
& (Join-Path $kit 'Install_RifeWorker.ps1') -PortableZip $zip -WorkerBinaries $worker -TensorRTDirectory $trt -Destination $dest -ComputeCapability $cap
