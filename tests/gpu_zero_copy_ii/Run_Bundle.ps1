param([switch]$CpuSmoke)
$ErrorActionPreference='Stop'
$bundle=Split-Path -Parent $PSScriptRoot
$manifest=Get-Content -LiteralPath (Join-Path $bundle 'manifest.json') -Raw | ConvertFrom-Json
foreach($entry in $manifest.files){
    $path=Join-Path $bundle $entry.path
    if(-not (Test-Path -LiteralPath $path -PathType Leaf) -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $entry.sha256){throw "Hash mismatch: $($entry.path)"}
}
foreach($side in @('master','candidate')){
    Unblock-File -LiteralPath (Join-Path $bundle ($side+'\FilmGrain_Studio.exe'))
}
$stamp=(Get-Date -Format 'yyyyMMdd-HHmmss')+'-'+[Guid]::NewGuid().ToString('N').Substring(0,8)
$run=Join-Path $bundle ('Run-'+$stamp)
[void][IO.Directory]::CreateDirectory($run)
$tool=Join-Path $bundle 'stable\ffmpeg.exe'
$special=Join-Path $bundle 'special\ffmpeg.exe'
$worker=Join-Path $PSScriptRoot 'Run_Suite.ps1'
$errors=New-Object 'System.Collections.Generic.List[string]'
foreach($side in @('master','candidate')){
    $exe=Join-Path $bundle ($side+'\FilmGrain_Studio.exe')
    $argsRun=@('-NoProfile','-ExecutionPolicy','Bypass','-File',$worker,'-Exe',$exe,'-FixtureRoot',(Join-Path $bundle 'fixtures'),'-Ffmpeg',$tool,'-Special',$special,'-Root',(Join-Path $run $side))
    if($CpuSmoke){$argsRun+='-CpuSmoke'}else{$argsRun+='-Retest'}
    & (Join-Path $PSHOME 'powershell.exe') @argsRun
    if($LASTEXITCODE -ne 0){$errors.Add("$side runner exit=$LASTEXITCODE")}
}
function Read-Cases([string]$side){
    $path=Join-Path $run ($side+'\cases.json')
    if(-not (Test-Path -LiteralPath $path)){ $errors.Add("Missing $side cases");return }
    $parsed=ConvertFrom-Json -InputObject ([IO.File]::ReadAllText($path))
    foreach($row in $parsed){if($row.id -is [string]){$row}else{$errors.Add("Invalid case identity: $side")}}
}
function Key($v){ConvertTo-Json -InputObject $v -Depth 12 -Compress}
$base=@(Read-Cases 'master');$candidate=@(Read-Cases 'candidate')
$rows=New-Object 'System.Collections.Generic.List[object]'
foreach($id in @(($base+$candidate) | ForEach-Object {$_.id} | Sort-Object -Unique)){
    $aa=@($base | Where-Object {$_.id -eq $id});$bb=@($candidate | Where-Object {$_.id -eq $id})
    if($aa.Count -ne 1 -or $bb.Count -ne 1){$errors.Add("Missing/duplicate $id");continue}
    $a=$aa[0];$b=$bb[0];$checks=New-Object 'System.Collections.Generic.List[string]'
    if($a.status -eq 'NOT_RUN' -and $b.status -eq 'NOT_RUN'){$checks.Add('NOT_RUN_HARDWARE')}
    elseif($a.status -ne 'OBSERVED' -or $b.status -ne 'OBSERVED'){$checks.Add("INCOMPLETE: $($a.status) / $($b.status)")}
    else{
        if($a.source_sha256 -ne $b.source_sha256 -or -not $a.source_unchanged -or -not $b.source_unchanged){$checks.Add('FAIL_SOURCE_IDENTITY')}
        foreach($prop in @('video','audio','frames')){if((Key $a.$prop) -ne (Key $b.$prop)){$checks.Add("DIFFERENCE_$prop")}}
        if(-not $CpuSmoke){
            if((Key $a.digest) -ne (Key $b.digest)){$checks.Add('FAIL_CANONICAL_PIXELS')}
            if(-not $b.active){$checks.Add('NOT_ADMITTED')}
            elseif($b.expected -eq 'resident' -and (-not $b.resident_source -or -not $b.resident_encoder)){$checks.Add('INCOMPLETE_RESIDENCY')}
            elseif($b.expected -eq 'fused' -and -not $b.fused){$checks.Add('INCOMPLETE_FUSION')}
            elseif($b.expected -eq 'tail' -and -not $b.resident_encoder){$checks.Add('INCOMPLETE_TAIL')}
        }
    }
    if($checks.Count -eq 0){$checks.Add('PASS')}
    $rows.Add([pscustomobject]@{id=$id;checks=$checks.ToArray();master_seconds=$a.elapsed;candidate_seconds=$b.elapsed;master_encoder_speed=$a.encoder_speed;candidate_encoder_speed=$b.encoder_speed;master_encoder_fps=$a.encoder_fps;candidate_encoder_fps=$b.encoder_fps;master_encoder_seconds=$a.encoder_seconds;candidate_encoder_seconds=$b.encoder_seconds;master=$a.status;candidate=$b.status})
    Write-Host ($id+': '+($checks -join ', ')+'  '+$a.elapsed+' -> '+$b.elapsed+' s')
}
Copy-Item -LiteralPath (Join-Path $bundle 'manifest.json') -Destination $run
ConvertTo-Json -InputObject @{cases=$rows.ToArray();errors=$errors.ToArray();cpuSmoke=[bool]$CpuSmoke} -Depth 12 | Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding UTF8
$reportDir=Join-Path $run 'Report'
[void][IO.Directory]::CreateDirectory($reportDir)
# Collect report files with the same verified method used by the previous
# production media-compatibility suite. Do not package input/output videos.
foreach($file in (Get-ChildItem -LiteralPath $run -Recurse -File | Where-Object {
    $_.Extension -in @('.json','.log','.framemd5','.stderr','.txt','.ini')
})){
    $relative=$file.FullName.Substring($run.Length).TrimStart('\')
    $target=Join-Path $reportDir $relative
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $target))
    Copy-Item -LiteralPath $file.FullName -Destination $target
}
$report=Join-Path $bundle ('Report_GPU_ZeroCopyII_'+$stamp+'.zip')
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($reportDir,($report+'.tmp'))
$check=[IO.Compression.ZipFile]::OpenRead(($report+'.tmp'))
try {
    if(-not ($check.Entries | Where-Object {$_.FullName -eq 'summary.json'})){throw 'Report missing summary.json'}
    foreach($side in @('master','candidate')){
        if(-not ($check.Entries | Where-Object {$_.FullName.Replace('\','/') -eq ($side+'/cases.json')})){throw "Report missing $side case evidence"}
    }
}finally{$check.Dispose()}
Move-Item -LiteralPath ($report+'.tmp') -Destination $report
Write-Host ('Report: '+$report)
if($CpuSmoke){
    if($errors.Count -ne 0 -or $rows.Count -ne 1 -or $rows[0].checks[0] -ne 'PASS'){throw 'Bundle CPU smoke failed'}
    Write-Host 'CPU_SMOKE_PASS (not GPU evidence)'
    exit 0
}
Invoke-Item -LiteralPath $bundle
