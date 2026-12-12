[CmdletBinding()]
param([switch]$SelfTest)
$ErrorActionPreference='Stop'
Set-StrictMode -Version 2.0
$root=Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'P04F_Matrix.ps1')
$inv=[Globalization.CultureInfo]::InvariantCulture
function Hash([string]$p){(Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant()}
function NeedFile([string]$p){$f=Get-Item -LiteralPath $p;if($f.PSIsContainer){throw "Expected file: $p"};$f.FullName}
function AskPath([string]$label,[string]$default='', [switch]$Optional,[switch]$Directory){
    $p=(Read-Host "$label $(if($default){'['+$default+']'})").Trim().Trim('"')
    if(!$p){$p=$default};if(!$p -and $Optional){return ''};if(!$p){throw "Required: $label"}
    if($Directory){$d=Get-Item -LiteralPath $p;if(!$d.PSIsContainer){throw "Expected directory: $p"};return $d.FullName}
    NeedFile $p
}
function WriteJson([string]$path,$data){ConvertTo-Json -InputObject $data -Depth 24 | Set-Content -LiteralPath $path -Encoding UTF8}
function Prop($o,[string]$n,[string]$d=''){$p=$o.PSObject.Properties[$n];if($null -eq $p){return $d};[string]$p.Value}
function Rate([string]$s){
    if($s -match '^([0-9]+(?:\.[0-9]+)?)/([0-9]+)$'){if([double]$Matches[2] -eq 0){throw "Invalid rate $s"};return ([double]$Matches[1]/[double]$Matches[2])}
    [double]::Parse($s,$inv)
}
if($SelfTest){
    $a=@(Get-Matrix $true 'sdr' 'pq' 'hlg' 'field' 'plate' 'table' 'hdr.cube' 'sdr.cube' 'stable.exe' $root)
    $b=@(Get-Matrix $false 'sdr' 'pq' '' '' 'plate' '' 'hdr.cube' 'sdr.cube' 'stable.exe' $root)
    if($a[0].Id -ne 'F01' -or @($a.Id | Select-Object -Unique).Count -ne $a.Count -or @($b | Where-Object {$_.Id -eq 'F04'}).Count){throw 'Matrix identity/order'}
    foreach($i in 1..10){$id='F{0:D2}' -f $i;if(!@($a | Where-Object {$_.Id.StartsWith($id)}).Count){throw "Missing $id"}}
    if([Math]::Abs((Rate '60000/1001')-59.94005994) -gt 0.00001){throw 'Rate arithmetic'}
    if(@($a | Where-Object {$_.Queue -and $_.CancelMs -gt 0 -and $_.Layout -eq 'Compact'}).Count -ne 1){throw 'Queue contract'}
    Write-Host 'PASS F01-F10 matrix and T600 exclusions; GPU NOT_RUN';return
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$drive=[IO.Path]::GetPathRoot($root)
if($drive -ieq 'Z:\' -or ([IO.DriveInfo]::new($drive)).DriveType -ne [IO.DriveType]::Fixed){throw 'Use a fixed physical disk.'}
$work=Join-Path $root ('Run-'+[guid]::NewGuid().ToString('N').Substring(0,10))
$report=Join-Path $work 'Report';$tmp=Join-Path $work 'Temp'
$null=[IO.Directory]::CreateDirectory($report);$null=[IO.Directory]::CreateDirectory($tmp)
$oldTemp=$env:TEMP;$oldTmp=$env:TMP;$env:TEMP=$tmp;$env:TMP=$tmp
$summary=[ordered]@{Schema=1;Status='FAIL';GPU='UNKNOWN';Cases=@();MissingCoverage=@();Sources=@{};Tools=@{};UI=@{};Error=''}
$rows=[System.Collections.Generic.List[object]]::new()
$sourceProof=@{};$caseById=@{};$caps=@{}
function CopyEvidence([string]$dir,[string]$dest){
    if(!(Test-Path -LiteralPath $dir -PathType Container)){return}
    $null=[IO.Directory]::CreateDirectory($dest)
    foreach($f in @(Get-ChildItem -LiteralPath $dir -File -Recurse | Where-Object {$_.Extension -in @('.log','.json','.txt','.meta','.csv')})){
        $target=Join-Path $dest $f.FullName.Substring($dir.Length+1)
        $null=[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
        Copy-Item -LiteralPath $f.FullName -Destination $target -Force
    }
}
function ToolText([string]$exe,[string[]]$arguments,[string]$file){
    $old=$ErrorActionPreference
    try{$ErrorActionPreference='Continue';$lines=@(& $exe @arguments 2>&1);$code=$LASTEXITCODE}finally{$ErrorActionPreference=$old}
    $text=($lines | ForEach-Object {$_.ToString()}) -join [Environment]::NewLine
    [IO.File]::WriteAllText($file,$text,[Text.UTF8Encoding]::new($false))
    if($code -ne 0){throw "Tool exit $code : $exe; $file"}
    $text
}
function Media([string]$file,[string]$dest,[string]$probe){
    $null=[IO.Directory]::CreateDirectory($dest)
    $p=ToolText $probe @('-v','error','-show_streams','-show_format','-show_chapters','-of','json',$file) (Join-Path $dest 'Media.json') | ConvertFrom-Json
    $v=@($p.streams | Where-Object {$_.codec_type -eq 'video'})[0]
    # AV1 may contain hidden/reused frames. Verify the actual decoded presentation
    # clock, not an assumed one-packet/one-frame correspondence.
    $frames=ToolText $probe @('-v','error','-select_streams','v:0','-show_frames','-show_entries','frame=best_effort_timestamp_time,duration_time','-of','json',$file) (Join-Path $dest 'VideoFrames.json') | ConvertFrom-Json
    $vp=ToolText $probe @('-v','error','-select_streams','v:0','-show_packets','-show_entries','packet=pts_time,duration_time,flags','-of','json',$file) (Join-Path $dest 'VideoPackets.json') | ConvertFrom-Json
    $ap=ToolText $probe @('-v','error','-select_streams','a','-show_packets','-show_data_hash','sha256','-show_entries','packet=stream_index,pts_time,duration_time,data_hash','-of','json',$file) (Join-Path $dest 'AudioPackets.json') | ConvertFrom-Json
    $pts=@($frames.frames | ForEach-Object {if(!$_.PSObject.Properties['best_effort_timestamp_time']){throw 'Decoded frame has no presentation timestamp'};[double]::Parse([string]$_.best_effort_timestamp_time,$inv)})
    if($pts.Count -lt 2){throw "Insufficient decoded video PTS: $file"}
    for($i=1;$i -lt $pts.Count;$i++){if($pts[$i] -le $pts[$i-1]){throw "Duplicate or reordered decoded video PTS: $file"}}
    $audio=@();if($ap.PSObject.Properties['packets']){$audio=@($ap.packets | Where-Object {$null -ne $_})}
    @{Info=$p;Video=$v;Pts=$pts;VideoPackets=@($vp.packets);Audio=$audio;File=$file}
}
function GetSource([string]$file,[string]$probe){
    if(!$sourceProof.ContainsKey($file)){
        $n='Source'+($sourceProof.Count+1);$s=Media $file (Join-Path $report $n) $probe
        $sourceProof[$file]=$s
        $summary.Sources[$n]=@{Path=$file;SHA256=(Hash $file);Frames=$s.Pts.Count;Codec=$s.Video.codec_name;Rate=$s.Video.avg_frame_rate;Width=$s.Video.width;Height=$s.Video.height;Transfer=(Prop $s.Video 'color_transfer' 'unknown');Field=(Prop $s.Video 'field_order' 'unknown')}
    }
    $sourceProof[$file]
}
function HeaderTrace([string]$ff,[string]$file,[string]$dest){
    ToolText $ff @('-hide_banner','-nostdin','-v','info','-i',$file,'-map','0:v:0','-c:v','copy','-bsf:v','trace_headers','-frames:v','4','-f','null','-') $dest
}
function ValidateMedia($case,$src,$dst,[string]$task,[int]$index,[string]$stable,[string]$dest){
    $sv=$src.Video;$dv=$dst.Video;$expected=if($case.Mode -eq 'SVT'){'av1'}else{$case.Mode.ToLowerInvariant()}
    if($dv.codec_name -ne $expected){throw "Unexpected codec: $($dv.codec_name)"}
    $target=0.0
    if($case.Rife){
        $m=[regex]::Match($task,('(?m)^STATE '+$index+' FG_INTERPOLATION_TARGET_FPS=([^\r\n]+)'))
        if(!$m.Success){throw 'Target rate evidence missing'};$target=Rate $m.Groups[1].Value.Trim()
    }elseif($case.Settings.ContainsKey('FG_INTERPOLATION_ENGINE') -and $case.Settings.FG_INTERPOLATION_ENGINE -eq 'FRUC'){$target=2*(Rate $sv.avg_frame_rate)}
    $worst=0.0;$p=$src.Pts;$q=$dst.Pts;$tol=[Math]::Max(0.002,2*(Rate $dv.time_base))
    if($target -gt 0){
        for($i=0;$i -lt $q.Count;$i++){$worst=[Math]::Max($worst,[Math]::Abs(($q[$i]-$q[0])-$i/$target))}
        if($worst -gt $tol){throw "Output cadence error $worst s (tolerance $tol)"}
        if(!$case.Preview){
            $duration=($p[-1]-$p[0])+1/(Rate $sv.avg_frame_rate);$durationOut=($q[-1]-$q[0])+1/$target
            if([Math]::Abs($durationOut-$duration) -gt [Math]::Max(0.10,2/(Rate $sv.avg_frame_rate))){throw 'Output duration diverges from source'}
        }
    }elseif(!$case.Preview){
        if($p.Count -ne $q.Count){throw 'Ordinary route changed frame count'}
        for($i=0;$i -lt $q.Count;$i++){$worst=[Math]::Max($worst,[Math]::Abs(($p[$i]-$p[0])-($q[$i]-$q[0])))}
        if($worst -gt [Math]::Max($tol,2*(Rate $sv.time_base))){throw "Ordinary relative PTS changed: $worst"}
    }
    $transfer=Prop $dv 'color_transfer' 'unknown'
    if($case.Signal -in @('HDR','HLG')){
        if($transfer -ne (Prop $sv 'color_transfer') -or $transfer -notin @('smpte2084','arib-std-b67') -or $dv.pix_fmt -ne 'yuv420p10le' -or (Prop $dv 'color_space') -ne (Prop $sv 'color_space') -or (Prop $dv 'color_primaries') -ne (Prop $sv 'color_primaries')){throw 'HDR signal/depth not preserved'}
        if((Prop $sv 'color_range') -in @('tv','pc') -and (Prop $dv 'color_range') -ne (Prop $sv 'color_range')){throw 'HDR range changed'}
    }elseif($case.Signal -eq 'SDR' -and $transfer -in @('smpte2084','arib-std-b67')){throw 'Expected SDR output'}
    if($case.Id -in @('F03','F07-HDRSDR')){
        if($transfer -ne 'bt709' -or (Prop $dv 'color_space') -ne 'bt709' -or (Prop $dv 'color_primaries') -ne 'bt709' -or (Prop $dv 'color_range') -ne 'tv'){throw 'HDR-to-SDR signal not BT.709 TV'}
    }
    if($case.Id -eq 'F03' -and $dv.pix_fmt -notin @('yuv420p','yuvj420p')){throw 'H.264 SDR output not 8-bit'}
    if($case.Rife -and (Prop $dv 'field_order' 'unknown') -notin @('progressive','unknown')){throw 'RIFE output not progressive'}
    if($case.Id -in @('F01','F01-BASE','F02','F03','F04','F05')){
        $metric=[regex]::Matches($task,'(?m)\boutput_frames=(\d+)')
        if(!$metric.Count -or [long]$metric[$metric.Count-1].Groups[1].Value -ne $q.Count){throw 'Worker output frame count differs from decoded output'}
    }
    $sa=@($src.Info.streams | Where-Object {$_.codec_type -eq 'audio'});$da=@($dst.Info.streams | Where-Object {$_.codec_type -eq 'audio'})
    if($sa.Count -ne $da.Count){throw 'Audio track count changed'}
    $audio=@()
    for($i=0;$i -lt $sa.Count;$i++){
        $x=@($src.Audio | Where-Object {$_.stream_index -eq $sa[$i].index});$y=@($dst.Audio | Where-Object {$_.stream_index -eq $da[$i].index})
        if(!$x.Count -or !$y.Count){throw 'Missing audio packet evidence'}
        if(!$case.Preview){
            $start=[Math]::Abs(([double]$x[0].pts_time-$p[0])-([double]$y[0].pts_time-$q[0]))
            $tail=[Math]::Abs(([double]$x[-1].pts_time-$p[0])-([double]$y[-1].pts_time-$q[0]))
            if($start -gt 0.12 -or $tail -gt 0.12){throw "Audio/video endpoint drift: $start / $tail"}
            if($sa[$i].codec_name -eq $da[$i].codec_name){
                if($x.Count -ne $y.Count){throw 'Copied audio packet count changed'}
                for($j=0;$j -lt $x.Count;$j++){if((Prop $x[$j] 'data_hash') -ne (Prop $y[$j] 'data_hash') -or !(Prop $y[$j] 'data_hash')){throw 'Copied audio payload changed'}}
                $audio+='COPY_PASS'
            }else{if($da[$i].codec_name -ne 'aac'){throw 'Unexpected audio conversion'};$audio+='AAC_ENDPOINT_PASS'}
        }else{$audio+='PREVIEW_TRACK_PRESENT'}
    }
    if($case.Id -in @('F01','F01-BASE','F03','F04','F05','F09')){
        $trace=HeaderTrace $stable $dst.File (Join-Path $dest 'OutputHeaders.txt')
        if($case.Id -eq 'F04' -and ($trace -notmatch 'film_grain_params_present.*=\s*1' -or $trace -notmatch 'apply_grain.*=\s*1')){throw 'AV1 grain header evidence missing'}
        if($case.Id -eq 'F03' -and $trace -match '(display_primaries_x\[|max_content_light_level|max_cll)\s+[01]+\s+=\s*[1-9]'){throw 'Unexpected HDR static metadata on SDR output'}
        if($case.Id -in @('F01','F01-BASE','F05','F09')){
            $before=HeaderTrace $stable $src.File (Join-Path $dest 'SourceHeaders.txt')
            if($before -notmatch '(display_primaries_x|mastering_display|mastering display|max_content_light_level|max_cll)'){throw 'Source static HDR metadata not proved by sample'}
            if($trace -notmatch '(display_primaries_x|mastering_display|mastering display|max_content_light_level|max_cll)'){throw 'Output static HDR metadata evidence missing'}
        }
    }
    @{Codec=$dv.codec_name;PixelFormat=$dv.pix_fmt;Frames=$q.Count;Width=$dv.width;Height=$dv.height;Transfer=$transfer;Rate=$dv.avg_frame_rate;Target=$target;MaxRelativePtsErrorSeconds=$worst;Audio=$audio;SHA256=(Hash $dst.File);Path=$dst.File}
}
function ConfirmVisual([string]$id,[string]$file){
    Write-Host "$id : $file"
    try{Start-Process -FilePath $file -ErrorAction Stop}catch{Write-Host 'Open the displayed path manually.'}
    $answer=(Read-Host 'Picture/flash montage, color and audio sync normal? Y/N (Enter=not reviewed)').Trim().ToUpperInvariant()
    if($answer -eq 'Y'){'PASS'}elseif($answer -eq 'N'){'FAIL'}else{'NOT_RUN'}
}
function RunCase($case,[string]$app,[string]$stable,[string]$special,[string]$worker,[string]$trt,[string]$grav,[string]$probe){
    $id=$case.Id;$row=[ordered]@{Id=$id;Status='FAIL';Visual='NOT_REQUIRED';Reason='';Outputs=@();Layout=$case.Layout;Automatic='NOT_RUN'}
    $rows.Add($row);$caseById[$id]=$row
    if($case.Skip){$row.Status='NOT_RUN';$row.Reason=$case.Skip;return}
    if($id -eq 'F01-BASE'){
        $first=$caseById['F01']
        if($first.Status -eq 'PASS'){$row.Status='NOT_APPLICABLE';$row.Reason='Full combination passed; no repeated baseline';return}
        $firstLog=Join-Path (Join-Path (Join-Path $work 'Cases') 'F01') 'Task.log'
        if(!(Test-Path -LiteralPath $firstLog) -or [IO.File]::ReadAllText($firstLog) -match '(?m)^\[Process\] args='){$row.Status='NOT_RUN';$row.Reason='Full combination reached execution or source preflight failed; no automatic repeat';return}
    }
    if($case.Depends){
        $pass=$caseById.ContainsKey($case.Depends) -and $caseById[$case.Depends].Status -eq 'PASS'
        if($case.Depends -eq 'F01' -and $caseById.ContainsKey('F01-BASE') -and $caseById['F01-BASE'].Status -eq 'PASS'){$pass=$true}
        if(!$pass){$row.Status='NOT_RUN';$row.Reason='Representative dependency did not pass: '+$case.Depends;return}
    }
    if($summary.GPU -match '\bT600\b' -and $id -in @('F07-LUTCC','F07-DIGITAL','F07-PLATE','F07-HDRSDR','F08-OVERLAY','F08-EXPAND-STATIC','F08-EXPAND-DYNAMIC') -and $caps.ContainsKey('VulkanP010CudaHevcAvailable') -and $caps.VulkanP010CudaHevcAvailable -eq 'False'){
        $row.Status='NOT_APPLICABLE';$row.Reason='Real T600 Vulkan/P010/CUDA capability probe unavailable';return
    }
    if($id -eq 'F07-FRUCPLATE' -and $caps.ContainsKey('FrucAvailable') -and $caps.FrucAvailable -eq 'False'){$row.Status='NOT_APPLICABLE';$row.Reason='Real FRUC capability absent: '+$caps.FrucReason;return}
    if($id -eq 'F10-AV1' -and $caps.ContainsKey('Av1Available') -and $caps.Av1Available -eq 'True'){$row.Status='NOT_RUN';$row.Reason='Actual GPU reports AV1 available';return}
    $dir=Join-Path (Join-Path $work 'Cases') $id;$dest=Join-Path $report $id;$null=[IO.Directory]::CreateDirectory($dest)
    try{
        Write-Host "=== $id ===" -ForegroundColor Cyan
        $exe=Join-Path $app $(if($case.Layout -eq 'Compact'){'FilmGrain_Studio_Compact.exe'}else{'FilmGrain_Studio.exe'})
        $data=[ordered]@{Exe=$exe;AppRoot=$app;Dir=$dir;SessionTemp=$tmp;Inputs=@($case.Inputs);Stable=$stable;Special=$special;Worker=$worker;TensorRT=$trt;Grav=$grav;Mode=$case.Mode;Settings=$case.Settings;Table=$case.Table;Reject=$case.Reject;CancelMs=$case.CancelMs;Queue=$case.Queue}
        $json=Join-Path $dest 'Case.json';WriteJson $json $data
        $sources=@();foreach($inputFile in $case.Inputs){$sources+=,(GetSource $inputFile $probe)}
        & (Join-Path $PSHOME 'powershell.exe') -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'Run_P04F_Case.ps1') -CaseJson $json
        $exit=$LASTEXITCODE;$log=Join-Path $dir 'Task.log'
        if(!(Test-Path -LiteralPath $log)){throw "No task log (exit $exit)"}
        $task=[IO.File]::ReadAllText($log)
        foreach($m in [regex]::Matches($task,'(?m)^CAP ([^=]+)=([^\r\n]*)')){$caps[$m.Groups[1].Value]=$m.Groups[2].Value}
        # Capture committed output even if a later oracle fails.
        $files=@()
        if(Test-Path -LiteralPath (Join-Path $dir 'Output')){$files=@(Get-ChildItem -LiteralPath (Join-Path $dir 'Output') -Recurse -File | Where-Object {$_.Extension -in @('.mkv','.mp4')} | Sort-Object FullName | ForEach-Object {$_.FullName})}
        $row.Outputs=@($files | ForEach-Object {@{Path=$_;SHA256=(Hash $_)}})
        if($exit -ne 0){throw "Production adapter failed (exit $exit); see Failure.txt and Task.log"}
        if($case.Reject){
            if($task -notmatch '(?m)^EXPECTED_REJECTION=' -or $files.Count){throw 'Negative test did not reject cleanly'}
            $row.Automatic='PASS';$row.Status='PASS';return
        }
        if($files.Count -ne $case.Inputs.Count){throw 'Committed output count differs'}
        $channels=@([regex]::Matches($task,'(?m)^\[FFmpeg\] Channel: (Main|Special) / Path: (.*?) / Version: ([^\r\n]+)') | ForEach-Object {$_.Groups[1].Value})
        if($case.Channel -and $case.Channel -notin $channels){throw "Expected FFmpeg channel $($case.Channel) not executed"}
        foreach($m in [regex]::Matches($task,'(?m)^\[FFmpeg\] Channel: (Main|Special) / Path: (.*?) / Version: ([^\r\n]+)')){
            $wanted=if($m.Groups[1].Value -eq 'Main'){$stable}else{$special}
            if($m.Groups[2].Value -ine $wanted){throw "Wrong executable for logged channel: $($m.Value)"}
        }
        if($id -in @('F07-HEVC','F07-AV1','F07-H264') -and 'Special' -in $channels){throw 'Ordinary route selected Special'}
        foreach($token in $case.Tokens){if($task.IndexOf($token,[StringComparison]::OrdinalIgnoreCase) -lt 0){throw "Missing production evidence: $token"}}
        if($id -in @('F01','F01-BASE','F02','F03','F05')){
            if($task -notmatch 'output_mode=GpuIpc' -or $task -notmatch 'fullres_host_pixel_bytes=0'){throw 'GPU IPC residency metrics missing'}
            $mixed=$task -match 'selected existing software filter boundary inside FFmpeg \(no pixel IPC\)'
            $resident=$task -match 'GPU-resident prefix and tail'
            if(!$mixed -and !$resident){throw 'Missing explicit graph boundary classification'}
            # HDR LUT/legacy digital grain and explicit ordinary resize remain software filters in-process.
            # F03 and actual field-only F02 have no selected CPU picture filter.
            $allowMixed=$id -in @('F01','F01-BASE','F05') -or ($id -eq 'F02' -and $case.Settings.ContainsKey('FG_RESIZE_MODE'))
            if($mixed -and !$allowMixed){throw 'Unexpected host picture boundary in GPU-only case'}
            $row['Residency']=if($mixed){'RIFE GPU IPC zero; existing software filter in FFmpeg'}else{'GPU-resident prefix and tail'}
            if($id -eq 'F02' -and (Prop $sources[0].Video 'field_order') -in @('tt','bb','tb','bt') -and $task -notmatch 'bwdif_vulkan='){throw 'Actual field source bypassed Vulkan BWDIF'}
            if($id -eq 'F03' -and (Prop $sources[0].Video 'field_order') -in @('tt','bb','tb','bt') -and $task -notmatch 'bwdif_cuda='){throw 'Actual field source bypassed CUDA BWDIF'}
        }
        $verified=@()
        for($i=0;$i -lt $files.Count;$i++){
            $outDir=Join-Path $dest ('Output'+($i+1));$dst=Media $files[$i] $outDir $probe
            $verified+=,(ValidateMedia $case $sources[$i] $dst $task $i $stable $outDir)
        }
        $row.Outputs=$verified;$row.Automatic='PASS'
        if($case.Visual){$row.Visual=ConfirmVisual $id $files[0]}
        $row.Status=if($row.Visual -in @('PASS','NOT_REQUIRED')){'PASS'}else{$row.Visual}
        if($row.Status -ne 'PASS'){$row.Reason='Visual confirmation missing or failed'}
    }catch{$row.Reason=$_.ToString();Write-Host $row.Reason -ForegroundColor Red}
    finally{CopyEvidence $dir $dest;WriteJson (Join-Path $dest 'Result.json') $row}
}
try{
    $prefix=[IO.Path]::GetFullPath($root).TrimEnd('\')+'\'
    foreach($line in Get-Content -LiteralPath (Join-Path $root 'Provenance\SHA256.txt')){
        if($line -notmatch '^([0-9a-fA-F]{64})  (.+)$'){throw 'Invalid package manifest'}
        $expected=$Matches[1];$file=[IO.Path]::GetFullPath((Join-Path $root $Matches[2]))
        if(!$file.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase) -or (Hash (NeedFile $file)) -ine $expected){throw "Package hash mismatch: $file"}
    }
    # The source ZIP is part of the delivery, never a returned report attachment.
    $proof=Join-Path $report 'Provenance';$null=[IO.Directory]::CreateDirectory($proof)
    foreach($name in @('BUILD_INFO.txt','SHA256.txt')){Copy-Item -LiteralPath (Join-Path (Join-Path $root 'Provenance') $name) -Destination $proof}
    Copy-Item -LiteralPath (Join-Path $root 'BuildEvidence') -Destination $report -Recurse
    $smi=Get-Command nvidia-smi.exe -ErrorAction SilentlyContinue
    if(!$smi){throw 'nvidia-smi.exe missing'}
    $gpu=ToolText $smi.Source @('--query-gpu=name,driver_version,compute_cap','--format=csv,noheader') (Join-Path $report 'GPU.txt')
    $rtx=$gpu -match 'RTX 4080';$t600=$gpu -match '\bT600\b'
    if($rtx -eq $t600){throw "Expected one RTX 4080 or T600 machine: $gpu"};$summary.GPU=$gpu
    $stable=AskPath 'Unmodified official Stable ffmpeg.exe (not old patched Stable)' 'E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe'
    $probe=NeedFile (Join-Path ([IO.Path]::GetDirectoryName($stable)) 'ffprobe.exe')
    $version=ToolText $stable @('-version') (Join-Path $report 'StableVersion.txt')
    $filters=ToolText $stable @('-hide_banner','-filters') (Join-Path $report 'StableFilters.txt')
    if($version -match '(?im)^ffmpeg version .*FGS' -or $filters -match '\b(rife_gpu|fgs_hdr_static)\b'){throw 'Stable is not the official unmodified control build'}
    $svt=ToolText $stable @('-hide_banner','-nostdin','-v','info','-f','lavfi','-i','testsrc2=size=64x64:rate=24','-frames:v','2','-an','-pix_fmt','yuv420p10le','-c:v','libsvtav1','-preset','12','-f','null','-') (Join-Path $report 'StableSvt.txt')
    if($svt -match 'SVT-AV1-HDR'){throw 'Stable contains the special SVT-AV1-HDR fork'}
    $archive=AskPath 'Original GitHub Actions artifact ZIP 16595675510 (do not extract)'
    $lockHash='fc1fb96aef5c79cafad963ee35af51c07c0eec849c85c9ea9c8da05d458edc6f'
    if((Hash $archive) -ne $lockHash){throw 'Special Actions artifact digest mismatch'}
    $outer=Join-Path $work 'SpecialArtifact';[IO.Compression.ZipFile]::ExtractToDirectory($archive,$outer)
    $inner=NeedFile (Join-Path $outer 'FGS-FFmpeg-RIFE-Candidate-Windows-x64-Static.zip')
    $line=([IO.File]::ReadAllText((NeedFile ($inner+'.sha256')))).Trim()
    if($line -notmatch '^([0-9a-fA-F]{64})\s+\*?FGS-FFmpeg-RIFE-Candidate-Windows-x64-Static\.zip$' -or (Hash $inner) -ine $Matches[1]){throw 'Inner special archive hash mismatch'}
    $specialRoot=Join-Path $work 'Special';[IO.Compression.ZipFile]::ExtractToDirectory($inner,$specialRoot)
    $ff=@(Get-ChildItem -LiteralPath $specialRoot -Recurse -File -Filter ffmpeg.exe)
    if($ff.Count -ne 1){throw 'Expected one Special ffmpeg.exe'}
    $special=$ff[0].FullName;$specialProbe=NeedFile (Join-Path $ff[0].DirectoryName 'ffprobe.exe')
    $null=ToolText $special @('-version') (Join-Path $report 'SpecialVersion.txt')
    $null=ToolText $specialProbe @('-version') (Join-Path $report 'SpecialProbeVersion.txt')
    $f=ToolText $special @('-hide_banner','-filters') (Join-Path $report 'SpecialFilters.txt')
    if($f -notmatch '\brife_gpu\b' -or $f -notmatch '\bfgs_hdr_static\b'){throw 'Special filter capability missing'}
    foreach($name in @('FGS-FFmpeg-Master-BUILD.txt','FGS-FFmpeg-Master-Applied-Patches.diff','FGS-FFmpeg-RIFE-Candidate-Windows-x64-Static.zip.sha256')){Copy-Item -LiteralPath (Join-Path $outer $name) -Destination $report}
    $summary.Tools=@{Stable=$stable;StableSHA256=(Hash $stable);StableProbeSHA256=(Hash $probe);Special=$special;SpecialSHA256=(Hash $special);SpecialProbeSHA256=(Hash $specialProbe);SpecialArtifactSHA256=$lockHash;SpecialInnerSHA256=(Hash $inner)}
    $app=Join-Path $work 'FGS';Copy-Item -LiteralPath (Join-Path $root 'Candidate') -Destination $app -Recurse
    $grav=AskPath 'grav1synth.exe' 'E:\EnCoder\FFMpeg\grav1synth\grav1synth.exe';$summary.Tools.GravSHA256=Hash $grav;$summary.Tools.Grav=$grav
    $worker=Join-Path $app '_RifeWorker';$trt=Join-Path $worker 'TensorRT'
    if($rtx){
        $portable=AskPath 'Original AiFrameGenerator v1.0.2 portable ZIP'
        $external=AskPath 'Locked TensorRT 10.14.1.48 SM89 directory' -Directory
        & (Join-Path $root 'RifeWorker\Install_RifeWorker.ps1') -PortableZip $portable -WorkerBinaries (Join-Path $root 'WorkerBinaries') -Destination $worker -TensorRTDirectory $external
        Copy-Item -LiteralPath (Join-Path $worker 'InstallEvidence') -Destination (Join-Path $report 'WorkerStartup') -Recurse
        Copy-Item -LiteralPath (Join-Path $worker 'InstalledSHA256.txt') -Destination $report
    }else{$summary.MissingCoverage+='SM75 TensorRT not qualified; RIFE GPU execution not attempted on T600.'}
    $config=@(('FFMPEG_DIR='+[IO.Path]::GetDirectoryName($stable)),'FRUC_FFMPEG_SAME_AS_MAIN=false',('FRUC_FFMPEG_PATH='+$special),('GRAV1SYNTH='+$grav),'TEMP_MODE=CUSTOM',('TEMP_CUSTOM_DIR='+$tmp),'OUTPUT_MODE=CUSTOM',('OUTPUT_CUSTOM_DIR='+(Join-Path $work 'UiOutput')),'SETUP_VERSION=2')
    [IO.File]::WriteAllLines((Join-Path $app 'FilmGrain_Config.ini'),[string[]]$config,[Text.UTF8Encoding]::new($false))
    & (Join-Path $PSScriptRoot 'Install_Bundled_FilmBorders.ps1') -SourceRoot $app -DestinationRoot $app
    $sdr=AskPath 'SDR progressive CFR source (20-60s, preferably 23.976/29.97 fps, audio)'
    $pq=AskPath 'Progressive PQ HDR10 HEVC with static metadata/audio (4K preferred, 20-60s)' -Optional:(-not $rtx)
    $hlg='';$field=''
    if($rtx){
        $hlg=AskPath 'HLG source, interlaced if available (Enter=unavailable)' -Optional
        $field=AskPath 'Optional interlaced HDR source for CUDA BWDIF (Enter=use HLG/PQ)' -Optional
    }
    $plate=AskPath 'Existing Grain Plate video (Enter=not available)' -Optional
    $table=''
    if($rtx){$table=AskPath 'Reference grain table (loop generated locally)' (Join-Path $app '_AV1_Grain_Tables\1080p\Star_Trek_TNG_medium_grain_1080p.tbl')}
    $hdrLut=NeedFile (Join-Path $PSScriptRoot 'HDR10_Curved_Reference.cube');$sdrLut=NeedFile (Join-Path $PSScriptRoot 'R28_Reference_LUT.cube')
    $sd=GetSource $sdr $probe
    if((Prop $sd.Video 'color_transfer') -in @('smpte2084','arib-std-b67') -or (Prop $sd.Video 'field_order') -in @('tt','bb','tb','bt')){throw 'SDR reference must be progressive SDR'}
    if((Prop $sd.Video 'avg_frame_rate') -notmatch '/1001$'){$summary.MissingCoverage+='F08 fractional source cadence not supplied.'}
    if($pq){$p=GetSource $pq $probe;if((Prop $p.Video 'color_transfer') -ne 'smpte2084' -or $p.Video.codec_name -ne 'hevc'){throw 'PQ reference must be HDR10 HEVC'};if($rtx -and $p.Video.width -lt 3840){$summary.MissingCoverage+='F01 input not 4K.'}}
    if($rtx -and (@($sd.Info.streams | Where-Object {$_.codec_type -eq 'audio'}).Count -eq 0 -or @($p.Info.streams | Where-Object {$_.codec_type -eq 'audio'}).Count -eq 0)){$summary.MissingCoverage+='Required SDR/PQ reference audio not supplied.'}
    if($rtx){
        if($hlg){$h=GetSource $hlg $probe;if((Prop $h.Video 'color_transfer') -ne 'arib-std-b67'){throw 'HLG reference is not HLG'};if((Prop $h.Video 'field_order') -notin @('tt','bb','tb','bt')){$summary.MissingCoverage+='F02 interlaced HLG not supplied.'}}
        if($field){$f=GetSource $field $probe;if((Prop $f.Video 'color_transfer') -notin @('smpte2084','arib-std-b67') -or (Prop $f.Video 'field_order') -notin @('tt','bb','tb','bt')){throw 'Field reference must be interlaced HDR'}}
        elseif(!$hlg -or (Prop $h.Video 'field_order') -notin @('tt','bb','tb','bt')){$summary.MissingCoverage+='F03 interlaced HDR not supplied.'}
    }
    $plan=@(Get-Matrix $rtx $sdr $pq $hlg $field $plate $table $hdrLut $sdrLut $stable $work)
    if($rtx -and $hlg -and (Prop $h.Video 'field_order') -in @('tt','bb','tb','bt')){
        $fieldCase=@($plan | Where-Object {$_.Id -eq 'F02'})[0]
        $fieldCase.Settings.Remove('FG_RESIZE_MODE');$fieldCase.Settings.Remove('FG_RESIZE_ALGORITHM')
    }
    WriteJson (Join-Path $report 'Matrix.json') $plan
    foreach($case in $plan){RunCase $case $app $stable $special $worker $trt $grav $probe;Write-Host "$($case.Id): $($caseById[$case.Id].Status)"}
    foreach($entry in $summary.Sources.Values){if((Hash $entry.Path) -ne $entry.SHA256){throw "Source changed: $($entry.Path)"}}
    foreach($name in @('FilmGrain_Studio.exe','FilmGrain_Studio_Compact.exe')){
        $exe=Join-Path $app $name
        $cli=ToolText $exe @('--startup-check','--interpolation=rife',$sdr) (Join-Path $report ($name+'.startup.txt'))
        if($cli -notmatch '"interpolation"\s*:\s*"RIFE"'){throw "RIFE CLI startup mismatch: $name"}
        if($rtx){
            Write-Host "UI $name : verify imported HDR input, RIFE selected, HDR route tooltip and target-rate display; close without encoding."
            $launch=[Diagnostics.ProcessStartInfo]::new($exe,('--interpolation=rife "'+$pq+'"'))
            $launch.UseShellExecute=$false;$launch.WorkingDirectory=$app
            $process=[Diagnostics.Process]::Start($launch)
            $process.WaitForExit();$process.Dispose()
            $yes=(Read-Host 'UI correct? Y/N (Enter=not reviewed)').Trim().ToUpperInvariant()
            $summary.UI[$name]=if($yes -eq 'Y'){'PASS'}elseif($yes -eq 'N'){'FAIL'}else{'NOT_RUN'}
        }
    }
    $missingRequired=@($summary.MissingCoverage | Where-Object {$_ -notlike 'SM75 TensorRT*'})
    if(@($rows | Where-Object {$_.Status -notin @('PASS','NOT_APPLICABLE')}).Count -eq 0 -and @($summary.UI.Values | Where-Object {$_ -ne 'PASS'}).Count -eq 0 -and $missingRequired.Count -eq 0){$summary.Status='REVIEWED_CASES_PASS'}else{$summary.Status='INCOMPLETE_OR_FAIL'}
}catch{$summary.Error=$_.ToString();Write-Host $summary.Error -ForegroundColor Red}
finally{
    $summary.Cases=@($rows.ToArray())
    WriteJson (Join-Path $report 'Summary.json') $summary
    $name='Report_P04F_'+(Get-Date -Format 'yyyyMMdd-HHmmss')+'_'+[guid]::NewGuid().ToString('N').Substring(0,6)
    $partial=Join-Path $root ($name+'.partial.zip');$zip=Join-Path $root ($name+'.zip')
    [IO.Compression.ZipFile]::CreateFromDirectory($report,$partial)
    $z=[IO.Compression.ZipFile]::OpenRead($partial)
    try{
        if(!@($z.Entries | Where-Object {$_.FullName -eq 'Summary.json'}).Count){throw 'Report missing Summary.json'}
        foreach($entry in $z.Entries){
            if(!$entry.Name){continue}
            $original=Join-Path $report $entry.FullName.Replace('/','\')
            $stream=$entry.Open();$sha=[Security.Cryptography.SHA256]::Create()
            try{$actual=[BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose();$stream.Dispose()}
            if($actual -ne (Hash $original)){throw "Report entry digest mismatch: $($entry.FullName)"}
        }
    }finally{$z.Dispose()}
    [IO.File]::Move($partial,$zip)
    $env:TEMP=$oldTemp;$env:TMP=$oldTmp
    Write-Host "Report: $zip" -ForegroundColor Cyan
    Write-Host "Status: $($summary.Status)"
    Start-Process -FilePath explorer.exe -ArgumentList ('"'+$root+'"')
}
if($summary.Status -eq 'FAIL'){exit 1}
if($summary.Status -ne 'REVIEWED_CASES_PASS'){exit 2}
