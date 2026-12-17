param([switch]$CpuSmoke)
$ErrorActionPreference='Stop'
$bundle=Split-Path -Parent $PSScriptRoot
$manifest=Get-Content -LiteralPath (Join-Path $bundle 'manifest.json') -Raw | ConvertFrom-Json
foreach($entry in $manifest.files){
    $path=Join-Path $bundle $entry.path
    if(-not (Test-Path -LiteralPath $path -PathType Leaf) -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $entry.sha256){throw "Hash mismatch: $($entry.path)"}
}
$stamp=(Get-Date -Format 'yyyyMMdd-HHmmss')+'-'+[Guid]::NewGuid().ToString('N').Substring(0,8)
$run=Join-Path $bundle ('Run-'+$stamp)
[void][IO.Directory]::CreateDirectory($run)
$tool=Join-Path $bundle 'runtime\ffmpeg.exe'
$fixtures=Join-Path $bundle 'fixtures'
$worker=Join-Path $PSScriptRoot 'Run_GpuSuite.ps1'
$ps=Join-Path $PSHOME 'powershell.exe'
foreach($side in @('master','candidate')){
    $exe=Join-Path $bundle ($side+'\FilmGrain_Studio.exe')
    $root=Join-Path $run $side
    $argsRun=@('-NoProfile','-ExecutionPolicy','Bypass','-File',$worker,'-Exe',$exe,'-FixtureRoot',$fixtures,'-Ffmpeg',$tool,'-Root',$root)
    if($CpuSmoke){$argsRun+='-CpuSmoke'}
    & $ps @argsRun
    if($LASTEXITCODE -ne 0){throw "$side runner exit=$LASTEXITCODE; logs retained: $root"}
}
$base=@(Get-Content -LiteralPath (Join-Path $run 'master\cases.json') -Raw | ConvertFrom-Json)
$candidate=@(Get-Content -LiteralPath (Join-Path $run 'candidate\cases.json') -Raw | ConvertFrom-Json)
function JsonKey($v){ConvertTo-Json -InputObject $v -Depth 15 -Compress}
function HasDuplicateOrBackward($values){
    $prev=$null
    foreach($v in $values){
        if($null -eq $v -or $v -eq ''){return $true}
        $n=[double]::Parse([string]$v,[Globalization.CultureInfo]::InvariantCulture)
        if($null -ne $prev -and $n -le $prev){return $true}
        $prev=$n
    }
    return $false
}
$results=New-Object 'System.Collections.Generic.List[object]'
foreach($a in $base){
    $b=@($candidate | Where-Object {$_.id -eq $a.id})
    if($b.Count -ne 1){throw "Candidate result missing/duplicate: $($a.id)"}
    $b=$b[0]
    $checks=New-Object 'System.Collections.Generic.List[string]'
    if($a.status -ne 'OBSERVED' -or $b.status -ne 'OBSERVED'){
        $checks.Add(('INCOMPLETE: master='+$a.status+' candidate='+$b.status))
    } else {
        if($a.source_sha256 -ne $b.source_sha256 -or -not $a.source_unchanged -or -not $b.source_unchanged){$checks.Add('FAIL source identity')}
        if($a.request_hardware -and (-not $a.actual_cuda -or -not $b.actual_cuda)){$checks.Add('NOT_RUN_CUDA: effective source decode not verified CUDA for both')}
        if($a.result -eq 0 -and ($b.result -ne 0 -or -not $b.output_exists)){$checks.Add('FAIL candidate regressed successful master')}
        if($a.result -eq 0 -and $b.result -eq 0 -and $a.output_exists -and $b.output_exists){
            foreach($k in @('frames','output_pts','output_dts','video','audio','chapters','covers')){
                if((JsonKey $a.$k) -ne (JsonKey $b.$k)){$checks.Add("DIFFERENCE $k")}
            }
        }
        if($b.result -eq 0 -and $b.nal -and $b.warning -ne 'True'){$checks.Add('FAIL successful NAL diagnostic lacks warning')}
        if($b.result -eq 0 -and -not $b.nal -and $b.warning -eq 'True'){$checks.Add('FAIL unexpected NAL warning')}
        if($a.fixture -eq 'bad_clock.mkv'){
            if($a.result -ne 0 -or $a.dts_diagnostic -or ($a.output_pts.Count -gt 0 -and (HasDuplicateOrBackward $a.output_pts))){$checks.Add('TIMELINE_DEFECT_OBSERVED: original route')}
            else{$checks.Add('TIMELINE_DEFECT_NOT_REPRODUCED')}
        }
        if($a.fixture -eq 'hwd_stress.mkv'){
            if($a.decoder_surfaces -or $b.decoder_surfaces){$checks.Add('NVDEC_SURFACE_DEFECT_OBSERVED')}
            else{$checks.Add('NVDEC_SURFACE_DEFECT_NOT_REPRODUCED')}
        }
        if($a.fixture.StartsWith('cover_') -and $b.covers.Count -eq 0){$checks.Add('GPU_COVER_NOT_FIXED')}
        if($a.result -ne 0 -or $b.result -ne 0){$checks.Add("EXIT master=$($a.result) candidate=$($b.result)")}
        if($b.result -eq 0 -and $b.nal -and $b.warning -eq 'True'){$checks.Add('NAL_WARNING_OBSERVED')}
        if($checks.Count -eq 0){$checks.Add('MATCH: measured properties only')}
    }
    $results.Add([pscustomobject]@{id=$a.id;master=$a.result;candidate=$b.result;master_frames=$a.frames;candidate_frames=$b.frames;checks=@($checks.ToArray())})
}
$report=Join-Path $run 'Report'
[void][IO.Directory]::CreateDirectory($report)
$manifest | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $report 'manifest.json') -Encoding UTF8
$results | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $report 'comparison.json') -Encoding UTF8
foreach($side in @('master','candidate')){
    $from=Join-Path $run $side
    $to=Join-Path $report $side
    [void][IO.Directory]::CreateDirectory($to)
    foreach($file in (Get-ChildItem -LiteralPath $from -Recurse -File | Where-Object {$_.Extension -in @('.json','.log','.txt','.ini')})){
        $rel=$file.FullName.Substring($from.Length).TrimStart('\')
        $target=Join-Path $to $rel
        [void][IO.Directory]::CreateDirectory((Split-Path -Parent $target))
        Copy-Item -LiteralPath $file.FullName -Destination $target
    }
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip=Join-Path $bundle ('Report_MediaCompatibility_'+$stamp+'.zip')
[IO.Compression.ZipFile]::CreateFromDirectory($report,$zip)
$archive=[IO.Compression.ZipFile]::OpenRead($zip)
try {if(-not ($archive.Entries | Where-Object {$_.FullName -eq 'comparison.json'})){throw 'Incomplete report ZIP'}} finally {$archive.Dispose()}
Write-Host "Report: $zip"
if($CpuSmoke){
    if($results.Count -ne 1 -or $results[0].checks[0] -ne 'MATCH: measured properties only'){throw 'A/B CPU smoke failed'}
    Write-Host 'BUNDLE_CPU_SMOKE_PASS (not GPU evidence)'
}
