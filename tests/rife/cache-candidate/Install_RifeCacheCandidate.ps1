$ErrorActionPreference='Stop'
$base=Split-Path -Parent $PSScriptRoot
$payload=Join-Path $base 'Payload'
$lock=Get-Content -LiteralPath (Join-Path $base 'candidate-rife-distribution-lock.json') -Raw | ConvertFrom-Json
$target=(Read-Host '请输入已安装并配置好 RIFE 的 FGS v5.9.2 独立测试副本目录').Trim().Trim('"')
if([string]::IsNullOrWhiteSpace($target)){throw 'No target directory'}
$target=(Get-Item -LiteralPath $target).FullName
if(!(Test-Path -LiteralPath (Join-Path $target 'FilmGrain_Studio_Compact.exe')) -and !(Test-Path -LiteralPath (Join-Path $target 'FilmGrain_Studio.exe'))){throw 'FGS installation not found'}
$runtime=Join-Path $target '_RifeWorker'
$managed='AIVideoFrameGeneration.Capture.dll'
foreach($p in $lock.workerSHA256.PSObject.Properties){
    if($p.Name -eq $managed){continue}
    $f=Join-Path $runtime $p.Name
    if((Get-FileHash -LiteralPath $f -Algorithm SHA256).Hash -ine $p.Value){throw "Accepted native runtime mismatch: $($p.Name)"}
}
foreach($line in Get-Content -LiteralPath (Join-Path $base 'RifeCacheHashes.txt')){
    if($line -notmatch '^([0-9A-Fa-f]{64})  (.+)$'){throw 'Invalid candidate hash manifest'}
    $f=Join-Path $base $Matches[2]
    if((Get-FileHash -LiteralPath $f -Algorithm SHA256).Hash -ine $Matches[1]){throw "Candidate file mismatch: $f"}
}
$dll=Join-Path (Join-Path $payload '_RifeWorker') $managed
if((Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash -ine $lock.workerSHA256.PSObject.Properties[$managed].Value){throw 'Candidate managed worker hash mismatch'}
$installed=Join-Path $runtime $managed
if(!(Test-Path -LiteralPath $installed)){throw 'Installed managed worker not found'}
Write-Host "目标: $target"
Write-Host '请先退出该 FGS 副本及相关编码进程。候选 Worker 将替换测试副本 DLL，并备份当前文件。'
if((Read-Host '确认仅修改该测试副本？输入 YES') -cne 'YES'){return}
$backup=$installed+'.before-cache-test-'+[guid]::NewGuid().ToString('N')
Copy-Item -LiteralPath $installed -Destination $backup
try {
    Copy-Item -LiteralPath $dll -Destination $installed -Force
    $exes=@(Get-ChildItem -LiteralPath $payload -File -Filter 'FilmGrain_Studio*.exe')
    if($exes.Count -ne 2){throw 'Expected two candidate EXEs'}
    foreach($exe in $exes){Copy-Item -LiteralPath $exe.FullName -Destination $target -Force}
} catch {
    Copy-Item -LiteralPath $backup -Destination $installed -Force
    throw
}
Write-Host "Worker backup: $backup"
Write-Host '请启动带提交后缀的 EXE。首次运行 MISS，重复运行 HIT；重启 FGS 后仍应 HIT。'
Write-Host '恢复正式版：退出 FGS 后将备份 DLL 复制回原名即可。不要在测试中运行 RIFE 下载/修复。'
