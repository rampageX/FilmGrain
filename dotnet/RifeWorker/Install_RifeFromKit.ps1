$ErrorActionPreference='Stop'
Set-StrictMode -Version 2.0
$kit=$PSScriptRoot
$lock=Get-Content -LiteralPath (Join-Path $kit 'rife-distribution-lock.json') -Raw | ConvertFrom-Json
$runtime=Get-Content -LiteralPath (Join-Path $kit 'rife-lock.json') -Raw | ConvertFrom-Json
function RequireHash([string]$path,[string]$expected){
    if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ine $expected){throw "RIFE digest mismatch: $path"}
}
$worker=Join-Path $kit 'WorkerBinaries'
foreach($p in $lock.workerSHA256.PSObject.Properties){RequireHash (Join-Path $worker $p.Name) $p.Value}
$dest=Join-Path (Split-Path -Parent $kit) '_RifeWorker'
if(Test-Path -LiteralPath $dest){
    # Existing runtime is never replaced or deleted automatically.
    foreach($p in $lock.workerSHA256.PSObject.Properties){RequireHash (Join-Path $dest $p.Name) $p.Value}
    RequireHash (Join-Path $dest 'InterpolatIt.Core.dll') $runtime.upstream.coreSha256
    RequireHash (Join-Path (Join-Path $dest 'models') $runtime.upstream.model) $runtime.upstream.modelSha256
    foreach($p in $runtime.upstream.tensorRTExpectedSha256.PSObject.Properties){RequireHash (Join-Path (Join-Path $dest 'TensorRT') $p.Name) $p.Value}
    Write-Host 'Existing exact RTX 4080 runtime retained. No installation needed.'
    return
}
Write-Host "Original upstream portable: $($runtime.upstream.portableUrl)"
Write-Host 'Supply the original ZIP and the already obtained TensorRT 10.14.1.48 SM89 directory.'
Write-Host 'The installer does not download, overwrite, or use AppData.'
$zip=(Read-Host 'Original portable ZIP path').Trim().Trim('"')
$trt=(Read-Host 'TensorRT directory path').Trim().Trim('"')
if(!$zip -or !$trt){throw 'Both external inputs are required'}
& (Join-Path $kit 'Install_RifeWorker.ps1') -PortableZip $zip -WorkerBinaries $worker -TensorRTDirectory $trt -Destination $dest
