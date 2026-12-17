param([switch]$CpuSmoke)
$ErrorActionPreference='Stop'
$bundle=Split-Path -Parent $PSScriptRoot
$manifest=Get-Content -LiteralPath (Join-Path $bundle 'manifest.json') -Raw | ConvertFrom-Json
foreach($entry in $manifest.files){
    $path=Join-Path $bundle $entry.path
    if(-not (Test-Path -LiteralPath $path -PathType Leaf) -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $entry.sha256){throw "Hash mismatch: $($entry.path)"}
}
# The user has explicitly started this trusted CI audit bundle. After verifying
# the manifest, remove only the Internet-zone mark on its two isolated EXEs.
# Do not change execution policy, CLR configuration, or unrelated files.
foreach($side in @('master','candidate')){
    $relative=$side+'\FilmGrain_Studio.exe'
    $entry=@($manifest.files | Where-Object {$_.path -eq $relative})
    if($entry.Count -ne 1){throw "Missing/duplicate executable manifest entry: $relative"}
    $exePath=Join-Path $bundle $relative
    Unblock-File -LiteralPath $exePath
    if((Get-FileHash -LiteralPath $exePath -Algorithm SHA256).Hash -ne $entry[0].sha256){throw "Executable hash changed: $relative"}
}
$stamp=(Get-Date -Format 'yyyyMMdd-HHmmss')+'-'+[Guid]::NewGuid().ToString('N').Substring(0,8)
$run=Join-Path $bundle ('Run-'+$stamp)
[void][IO.Directory]::CreateDirectory($run)
$tool=Join-Path $bundle 'runtime\ffmpeg.exe'
$fixtures=Join-Path $bundle 'fixtures'
$worker=Join-Path $PSScriptRoot 'Run_GpuSuite.ps1'
$ps=Join-Path $PSHOME 'powershell.exe'
$runnerErrors=New-Object 'System.Collections.Generic.List[string]'
foreach($side in @('master','candidate')){
    $exe=Join-Path $bundle ($side+'\FilmGrain_Studio.exe')
    $root=Join-Path $run $side
    $argsRun=@('-NoProfile','-ExecutionPolicy','Bypass','-File',$worker,'-Exe',$exe,'-FixtureRoot',$fixtures,'-Ffmpeg',$tool,'-Root',$root)
    if($CpuSmoke){$argsRun+='-CpuSmoke'}
    & $ps @argsRun
    if($LASTEXITCODE -ne 0){$runnerErrors.Add("$side runner exit=$LASTEXITCODE; logs retained: $root")}
}
# Windows PowerShell 5.1 emits an entire JSON array as one pipeline object.
# Assign directly, then enumerate the array, never wrap the pipeline in @().
function Read-Cases([string]$side){
    $path=Join-Path $run ($side+'\cases.json')
    if(-not (Test-Path -LiteralPath $path -PathType Leaf)){$runnerErrors.Add("Missing $side cases.json");return}
    try {
        $parsed=ConvertFrom-Json -InputObject ([IO.File]::ReadAllText($path))
        foreach($entry in $parsed){
            if($null -eq $entry -or $entry.id -isnot [string] -or [string]::IsNullOrWhiteSpace($entry.id)){
                $runnerErrors.Add("Invalid $side case identity");continue
            }
            $entry
        }
    } catch {$runnerErrors.Add("Cannot parse ${side} cases.json: "+$_.Exception.Message)}
}
$base=@(Read-Cases 'master')
$candidate=@(Read-Cases 'candidate')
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
$ids=@(($base+$candidate) | ForEach-Object {$_.id} | Sort-Object -Unique)
foreach($id in $ids){
    $aa=@($base | Where-Object {$_.id -eq $id})
    $bb=@($candidate | Where-Object {$_.id -eq $id})
    if($aa.Count -ne 1 -or $bb.Count -ne 1){
        $runnerErrors.Add("Missing/duplicate case: $id (master=$($aa.Count) candidate=$($bb.Count))")
        $results.Add([pscustomobject]@{id=$id;checks=@('INCOMPLETE: missing/duplicate case')})
        continue
    }
    $a=$aa[0];$b=$bb[0]
    $checks=New-Object 'System.Collections.Generic.List[string]'
    if($a.status -ne 'OBSERVED' -or $b.status -ne 'OBSERVED'){
        $checks.Add(('INCOMPLETE: master='+$a.status+' candidate='+$b.status))
    } else {
        if($a.source_sha256 -ne $b.source_sha256 -or -not $a.source_unchanged -or -not $b.source_unchanged){$checks.Add('FAIL source identity')}
        if($a.request_hardware -and (-not $a.actual_cuda -or -not $b.actual_cuda)){$checks.Add('NOT_RUN_CUDA: effective source decode not verified CUDA for both')}
        if($a.result -eq 0 -and ($b.result -ne 0 -or -not $b.output_exists)){$checks.Add('FAIL candidate regressed successful master')}
        if($a.result -eq 0 -and $b.result -eq 0 -and $a.output_exists -and $b.output_exists){
            foreach($k in @('frames','output_pts','output_dts','video','audio','chapters')){
                if((JsonKey $a.$k) -ne (JsonKey $b.$k)){$checks.Add("DIFFERENCE $k")}
            }
        }
        if($b.result -eq 0 -and $b.nal -and $b.warning -ne 'True'){$checks.Add('FAIL successful NAL diagnostic lacks warning')}
        if($b.result -eq 0 -and -not $b.nal -and $b.warning -eq 'True'){$checks.Add('FAIL unexpected NAL warning')}
        if($b.result -eq 0 -and $b.output_exists -and $b.source_frames -ne $b.frames){$checks.Add("SOURCE_FRAME_COUNT_DIFFERENCE $($b.source_frames) -> $($b.frames)")}
        if($b.fixture -eq 'normal_vfr.mp4' -and $b.source_pts.Count -eq $b.output_pts.Count -and $b.source_pts.Count -gt 1){
            $culture=[Globalization.CultureInfo]::InvariantCulture
            for($n=1;$n -lt $b.source_pts.Count;$n++){
                $sourceDelta=[double]::Parse($b.source_pts[$n],$culture)-[double]::Parse($b.source_pts[$n-1],$culture)
                $outputDelta=[double]::Parse($b.output_pts[$n],$culture)-[double]::Parse($b.output_pts[$n-1],$culture)
                if([Math]::Abs($sourceDelta-$outputDelta) -gt 0.000002){$checks.Add('SOURCE_VFR_INTERVAL_DIFFERENCE');break}
            }
        }
        if($a.fixture -eq 'bad_clock.mkv'){
            if($a.result -ne 0 -or $a.dts_diagnostic -or $a.source_frames -ne $a.frames -or ($a.output_pts.Count -gt 0 -and (HasDuplicateOrBackward $a.output_pts))){$checks.Add('TIMELINE_DEFECT_OBSERVED: original route')}
            else{$checks.Add('TIMELINE_DEFECT_NOT_REPRODUCED')}
        }
        if($a.fixture -eq 'hwd_stress.mkv'){
            if($a.decoder_surfaces -or $b.decoder_surfaces){$checks.Add('NVDEC_SURFACE_DEFECT_OBSERVED')}
            else{$checks.Add('NVDEC_SURFACE_DEFECT_NOT_REPRODUCED')}
        }
        if($a.fixture.StartsWith('cover_')){
            if($b.covers.Count -ne 1 -or $b.covers[0].disposition.attached_pic -ne 1 -or $b.source_cover_hashes.Count -ne 1 -or
                (JsonKey $b.source_cover_hashes) -ne (JsonKey $b.cover_hashes)){$checks.Add('FAIL GPU_COVER_NOT_PRESERVED')}
            else{$checks.Add('GPU_COVER_PACKET_HASH_MATCH')}
        } elseif((JsonKey $a.covers) -ne (JsonKey $b.covers)){$checks.Add('FAIL unexpected cover difference')}
        if($a.result -ne 0 -or $b.result -ne 0){$checks.Add("EXIT master=$($a.result) candidate=$($b.result)")}
        if($b.result -eq 0 -and $b.nal -and $b.warning -eq 'True'){$checks.Add('NAL_WARNING_OBSERVED')}
        if($checks.Count -eq 0){$checks.Add('MATCH: measured properties only')}
    }
    $results.Add([pscustomobject]@{id=$a.id;master=$a.result;candidate=$b.result;master_frames=$a.frames;candidate_frames=$b.frames;checks=@($checks.ToArray())})
}
$report=Join-Path $run 'Report'
[void][IO.Directory]::CreateDirectory($report)
$manifest | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $report 'manifest.json') -Encoding UTF8
ConvertTo-Json -InputObject ($results.ToArray()) -Depth 10 | Set-Content -LiteralPath (Join-Path $report 'comparison.json') -Encoding UTF8
ConvertTo-Json -InputObject ($runnerErrors.ToArray()) -Depth 5 | Set-Content -LiteralPath (Join-Path $report 'runner_errors.json') -Encoding UTF8
foreach($side in @('master','candidate')){
    $from=Join-Path $run $side
    $to=Join-Path $report $side
    [void][IO.Directory]::CreateDirectory($to)
    if(-not (Test-Path -LiteralPath $from -PathType Container)){continue}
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
    if($results.Count -ne 3 -or $runnerErrors.Count -ne 0 -or @($results | Where-Object {$_.checks[0] -ne 'MATCH: measured properties only'}).Count -ne 0){throw 'A/B multi-case CPU smoke failed'}
    Write-Host 'BUNDLE_CPU_SMOKE_PASS (not GPU evidence)'
}

if($runnerErrors.Count -ne 0 -or @($results | Where-Object {$_.checks[0] -like 'INCOMPLETE*'}).Count -ne 0){Write-Warning 'Incomplete audit; report retained.';exit 2}
