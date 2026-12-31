$ErrorActionPreference='Stop'
$base=Split-Path -Parent $PSScriptRoot
$payload=Join-Path $base 'Payload'
$lock=Get-Content -LiteralPath (Join-Path $base 'candidate-rife-distribution-lock.json') -Raw | ConvertFrom-Json
$target=(Read-Host '请输入已安装 RIFE、OpenSVPFlow、MVUtensils 的 FGS v5.9.2 独立测试副本目录').Trim().Trim('"')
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
foreach($line in Get-Content -LiteralPath (Join-Path $base 'CandidateHashes.txt')){
    if($line -notmatch '^([0-9A-Fa-f]{64})  (.+)$'){throw 'Invalid candidate hash manifest'}
    $f=Join-Path $base $Matches[2]
    if((Get-FileHash -LiteralPath $f -Algorithm SHA256).Hash -ine $Matches[1]){throw "Candidate file mismatch: $f"}
}
$files=@('_RifeWorker\AIVideoFrameGeneration.Capture.dll','_OpenSVPFlow\FilmGrain_OpenSVPFlow.vpy','_MVUtensils\FilmGrain_MVUtensils.vpy')
$exes=@(Get-ChildItem -LiteralPath $payload -File -Filter 'FilmGrain_Studio*.exe')
if($exes.Count -ne 2){throw 'Expected exactly two test EXEs'}
$dll=Join-Path $payload $files[0]
if((Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash -ine $lock.workerSHA256.PSObject.Properties[$managed].Value){throw 'Candidate managed worker hash mismatch'}
foreach($f in $files){
    if(!(Test-Path -LiteralPath (Join-Path $target $f) -PathType Leaf)){throw "Required installed component missing: $f"}
}
Write-Host "目标: $target"
Write-Host '退出该 FGS 副本及相关编码进程，仅替换上面三个组件并安装独立命名 EXE。'
if((Read-Host '确认仅修改该测试副本？输入 YES') -cne 'YES'){return}
$backup=Join-Path $target ('_FGS_Interpolation_Backup_'+[guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $backup
$changed=New-Object 'System.Collections.Generic.List[string]'
$created=New-Object 'System.Collections.Generic.List[string]'
try {
    foreach($f in ($files+@($exes | ForEach-Object {$_.Name}))){
        $old=Join-Path $target $f
        if(Test-Path -LiteralPath $old -PathType Leaf){
            $saved=Join-Path $backup $f
            $null=New-Item -ItemType Directory -Path (Split-Path -Parent $saved) -Force
            Copy-Item -LiteralPath $old -Destination $saved
            $changed.Add($f)
        }else{$created.Add($f)}
        Copy-Item -LiteralPath (Join-Path $payload $f) -Destination $old -Force
    }
} catch {
    foreach($f in $changed){Copy-Item -LiteralPath (Join-Path $backup $f) -Destination (Join-Path $target $f) -Force}
    foreach($f in $created){if(Test-Path -LiteralPath (Join-Path $target $f)){Remove-Item -LiteralPath (Join-Path $target $f) -Force}}
    throw
}
Write-Host "原文件备份: $backup"
Write-Host '请启动带提交后缀的 EXE。不要在测试中运行 RIFE 下载/修复。'
Write-Host '恢复：退出 FGS 后将备份目录中对应文件复制回原路径，并删除带此次提交后缀的测试 EXE。'
