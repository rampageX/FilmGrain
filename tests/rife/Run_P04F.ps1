[CmdletBinding()]
param([switch]$SelfTest,[string]$StartupExe="")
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
# Actual WinExe stdout is not reliably captured by Windows PowerShell's
# direct GUI application invocation. Explicit pipes and a wait are required.
function StartupText([string]$exe,[string]$inputFile,[string]$file){
    $psi=[Diagnostics.ProcessStartInfo]::new($exe,('--startup-check --interpolation=rife "'+$inputFile+'"'))
    $psi.UseShellExecute=$false;$psi.CreateNoWindow=$true
    $psi.WorkingDirectory=[IO.Path]::GetDirectoryName($exe)
    $psi.RedirectStandardOutput=$true;$psi.RedirectStandardError=$true
    $psi.StandardOutputEncoding=[Text.UTF8Encoding]::new($false)
    $psi.StandardErrorEncoding=[Text.UTF8Encoding]::new($false)
    $process=[Diagnostics.Process]::Start($psi)
    try{
        $stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
        if(!$process.WaitForExit(30000)){$process.Kill();$process.WaitForExit();throw 'RIFE startup check timeout'}
        $cli=$stdout.GetAwaiter().GetResult();$err=$stderr.GetAwaiter().GetResult()
        [IO.File]::WriteAllText($file,$cli,[Text.UTF8Encoding]::new($false))
        if($process.ExitCode -ne 0){throw "RIFE CLI startup exit $($process.ExitCode): $err"}
        $data=$cli | ConvertFrom-Json
        # Expand JSON arrays through the pipeline; Windows PowerShell can
        # wrap arrays in PSObject, including an empty notices collection.
        $inputs=@($data.inputs | Where-Object {$null -ne $_} | ForEach-Object {[string]$_})
        $notices=@($data.notices | Where-Object {$null -ne $_} | ForEach-Object {[string]$_})
        $actual=if($inputs.Count -eq 1){[IO.Path]::GetFullPath($inputs[0])}else{''}
        if($data.interpolation -ne 'RIFE' -or $inputs.Count -ne 1 -or $actual -ine [IO.Path]::GetFullPath($inputFile) -or $notices.Count -ne 0){
            throw "RIFE CLI startup JSON mismatch: mode=$($data.interpolation), inputs=$($inputs.Count), notices=$($notices.Count), actual=$actual; expected=$inputFile; json=$cli"
        }
        $cli
    }finally{$process.Dispose()}
}
# The nominal lattice, not an arbitrary extra-frame tolerance, proves CFR
# insertion across isolated missing ticks. Unexplained changes still fail.
function CfrSpan($p,[double]$rate,[double]$tol){
    $last=-1;$lastGap=-1;$gaps=0
    foreach($v in $p){
        $relative=$v-$p[0];$tick=[long][Math]::Round($relative*$rate,0,[MidpointRounding]::AwayFromZero)
        if([Math]::Abs($relative-$tick/$rate) -gt $tol -or $tick -le $last -or $tick-$last -gt 2){throw 'Source not an isolated-gap CFR clock'}
        if($tick-$last -eq 2){
            if($lastGap -ge 0 -and ($tick-$lastGap)/$rate -lt 1){throw 'Source clock has repeated gaps'}
            $gaps++;$lastGap=$tick
        }
        $last=$tick
    }
    @{Count=($last+1);Gaps=$gaps}
}
function IsPatchedGraph([string]$command){
    $command -match '(?i)disable_host_image_copy=1|rife_gpu=|fgs_hdr_static=|overlay_vulkan=|hbd-mds=1'
}
function ValidateChannels($case,[string]$task,[string]$stable,[string]$special){
    $channels=@();$role='';$graphs=0
    foreach($line in ($task -split '\r?\n')){
        if($line -match '^\[FFmpeg\] Channel: (Main|Special) / Path: (.*?) / Version: '){
            $role=$Matches[1];$executable=$Matches[2];$channels+=$role
            $wanted=if($role -eq 'Main'){$stable}else{$special}
            if($executable -ine $wanted){throw "Wrong executable for channel $role : $executable"}
        }elseif($line -match '^\[Process\] args=(.*)$'){
            $command=$Matches[1]
            if(IsPatchedGraph $command){
                $graphs++
                if($role -ne 'Special'){throw 'FGS-patched graph did not execute on Special'}
            }
        }
    }
    if($case.Channel -and $case.Channel -notin $channels){throw "Expected FFmpeg channel $($case.Channel) not executed"}
    if($case.Channel -eq 'Special' -and !$graphs){throw 'Special expected but no executed patched filter/encoder arguments'}
    if($case.Id -in @('F07-HEVC','F07-AV1','F07-H264') -and 'Special' -in $channels){throw 'Ordinary route selected Special'}
    foreach($token in $case.Tokens){if($task.IndexOf($token,[StringComparison]::OrdinalIgnoreCase) -lt 0){throw "Missing production evidence: $token"}}
}
if($SelfTest){
    $a=@(Get-Matrix $true 'sdr' 'pq' 'hlg' 'field' 'plate' 'table' 'hdr.cube' 'sdr.cube' 'stable.exe' $root)
    $b=@(Get-Matrix $false 'sdr' 'pq' '' '' 'plate' '' 'hdr.cube' 'sdr.cube' 'stable.exe' $root)
    if($a[0].Id -ne 'F01' -or @($a.Id | Select-Object -Unique).Count -ne $a.Count -or @($b | Where-Object {$_.Id -eq 'F04'}).Count){throw 'Matrix identity/order'}
    foreach($i in 1..10){$id='F{0:D2}' -f $i;if(!@($a | Where-Object {$_.Id.StartsWith($id)}).Count){throw "Missing $id"}}
    if([Math]::Abs((Rate '60000/1001')-59.94005994) -gt 0.00001){throw 'Rate arithmetic'}
    if(@($a | Where-Object {$_.Queue -and $_.CancelMs -gt 0 -and $_.Layout -eq 'Compact'}).Count -ne 1){throw 'Queue contract'}
    $p=@(0.0,0.042,0.083,0.167)
    $c=CfrSpan $p (24000.0/1001) 0.00101
    if($c.Count -ne 5 -or $c.Gaps -ne 1){throw 'Isolated CFR gap contract'}
    if(!(IsPatchedGraph '[v]overlay_vulkan=x=0:y=0') -or (IsPatchedGraph 'libplacebo=inputs=2:format=p010le,hwdownload')){throw 'Actual graph channel contract'}
    if($StartupExe){
        $fixture=Join-Path $env:TEMP ('FGS startup & ( ) ^ % ! 中文 '+[guid]::NewGuid().ToString('N')+'.mkv')
        $proof=$fixture+'.json'
        try{[IO.File]::WriteAllBytes($fixture,[byte[]]@(0));$null=StartupText ([IO.Path]::GetFullPath($StartupExe)) $fixture $proof}
        finally{Remove-Item -LiteralPath $fixture,$proof -ErrorAction SilentlyContinue}
    }
    Write-Host 'PASS F01-F10 matrix, CFR/channel/CLI contracts; GPU NOT_RUN';return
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
$sourceProof=@{};$caseById=@{};$caps=@{};$prior=$null;$previousReport='';$priorLock=$null
function CopyEvidence([string]$dir,[string]$dest){
    if(!(Test-Path -LiteralPath $dir -PathType Container)){return}
    $null=[IO.Directory]::CreateDirectory($dest)
    foreach($f in @(Get-ChildItem -LiteralPath $dir -File -Recurse | Where-Object {$_.Extension -in @('.log','.json','.txt','.meta','.csv')})){
        $target=Join-Path $dest $f.FullName.Substring($dir.Length+1)
        $null=[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
        Copy-Item -LiteralPath $f.FullName -Destination $target -Force
    }
}
function VerifyManifest([string]$manifest,[string]$base,[string]$prefix=''){
    $basePrefix=[IO.Path]::GetFullPath($base).TrimEnd('\')+'\'
    $count=0
    foreach($line in Get-Content -LiteralPath $manifest){
        if($line -notmatch '^([0-9a-fA-F]{64})  (.+)$'){throw 'Invalid SHA256 manifest'}
        $expected=$Matches[1];$relative=$Matches[2]
        if($prefix){
            if(!$relative.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)){continue}
            $relative=$relative.Substring($prefix.Length)
        }
        $file=[IO.Path]::GetFullPath((Join-Path $base $relative))
        if(!$file.StartsWith($basePrefix,[StringComparison]::OrdinalIgnoreCase) -or (Hash (NeedFile $file)) -ine $expected){throw "Hash mismatch: $file"}
        $count++
    }
    if(!$count){throw 'Empty manifest selection'}
}
function ReusePath([string]$label,[string]$path,[string]$expected=''){
    $resolved=if(Test-Path -LiteralPath $path -PathType Leaf){NeedFile $path}else{AskPath $label $path}
    if($expected -and (Hash $resolved) -ine $expected){throw "Prior source/tool changed: $resolved"}
    $resolved
}
function PriorEvidence([string]$relative){
    $record=$priorLock.Files.PSObject.Properties[$relative]
    if(!$record){throw "Prior evidence not pinned: $relative"}
    $file=NeedFile (Join-Path $previousReport $relative.Replace('/','\'))
    if((Hash $file) -ine [string]$record.Value){throw "Prior report evidence digest changed: $relative"}
    $file
}
function CopyPriorEvidence([string]$id,[string]$dest){
    $from=Join-Path $dest 'PriorEvidence';$null=[IO.Directory]::CreateDirectory($from)
    foreach($name in @('Case.json','Task.log','Result.json')){
        $relative=$id+'/'+$name
        if($priorLock.Files.PSObject.Properties[$relative]){
            Copy-Item -LiteralPath (PriorEvidence $relative) -Destination (Join-Path $from $name)
        }
    }
}
function VerifyPriorBorderAssets([string]$app){
    $manifest=Join-Path $app 'Utils\_FilmBorders\FGS_Bundled_15.manifest.txt'
    $borderRoot=Join-Path $app 'Utils\_FilmBorders\User'
    foreach($line in [IO.File]::ReadAllLines($manifest)){
        if(!$line.Trim() -or $line.StartsWith('#')){continue}
        if($line -notmatch '^([0-9a-fA-F]{64})  ([A-F0-9]{32}\.(?:png|raw|label|aperture))$'){throw 'Invalid prior border manifest'}
        $expected=$Matches[1];$file=Join-Path $borderRoot $Matches[2]
        if((Hash (NeedFile $file)) -ine $expected){throw "Prior border asset hash changed: $file"}
    }
}
function InstallIncrement([string]$oldApp,[string]$app,[string]$worker){
    # Verify exact previously delivered assets and runtime BEFORE copying. No
    # changes to old Run directory; no portable download or AppData access.
    VerifyManifest (PriorEvidence 'Provenance/SHA256.txt') $oldApp 'Candidate\'
    VerifyManifest (PriorEvidence 'InstalledSHA256.txt') (Join-Path $oldApp '_RifeWorker')
    VerifyPriorBorderAssets $oldApp
    Copy-Item -LiteralPath $oldApp -Destination $app -Recurse -Force
    foreach($name in @('FilmGrain_Studio.exe','FilmGrain_Studio_Compact.exe')){
        Copy-Item -LiteralPath (NeedFile (Join-Path (Join-Path $root 'Candidate') $name)) -Destination (Join-Path $app $name) -Force
    }
    foreach($name in @('AIVideoFrameGeneration.Capture.dll','FGS_RifeSupervisor.exe','FGS_RifeNvdec.dll','FGS_RifeNvenc.dll','FGS_RifeGpuBridge.dll')){
        Copy-Item -LiteralPath (NeedFile (Join-Path (Join-Path $root 'WorkerBinaries') $name)) -Destination (Join-Path $worker $name) -Force
    }
    $startup=Join-Path $report 'WorkerStartup';$null=[IO.Directory]::CreateDirectory($startup)
    $oldOutput=$env:AFG_OUTPUT;$oldProbe=$env:AFG_STARTUP_PROBE
    try{
        $env:AFG_OUTPUT=$startup;$env:AFG_STARTUP_PROBE='2'
        $supervisor=Join-Path $worker 'FGS_RifeSupervisor.exe'
        $apphost=Join-Path $worker 'AIVideoFrameGeneration.Capture.exe'
        Push-Location -LiteralPath $worker
        try{& $supervisor $apphost $worker $startup ([string]$PID) '-';$code=$LASTEXITCODE}finally{Pop-Location}
        $log=Join-Path $startup 'Stage.log'
        if($code -ne 0 -or !(Select-String -LiteralPath $log -Pattern 'color-shader-contract-success-no-gpu' -Quiet) -or !(Select-String -LiteralPath $log -Pattern 'startup-probe-success-no-gpu' -Quiet)){throw 'Incremental worker startup contract failed'}
    }finally{$env:AFG_OUTPUT=$oldOutput;$env:AFG_STARTUP_PROBE=$oldProbe}
    $manifest=Join-Path $worker 'InstalledSHA256.txt'
    $lines=@(Get-ChildItem -LiteralPath $worker -Recurse -File -Force | Where-Object {$_.FullName -ine $manifest} | Sort-Object FullName | ForEach-Object {
        (Hash $_.FullName)+'  '+$_.FullName.Substring($worker.Length+1)
    })
    $lines | Set-Content -LiteralPath $manifest -Encoding UTF8
    Copy-Item -LiteralPath $manifest -Destination (Join-Path $report 'InstalledSHA256.txt')
}
function ToolText([string]$exe,[string[]]$arguments,[string]$file){
    $old=$ErrorActionPreference
    try{$ErrorActionPreference='Continue';$lines=@(& $exe @arguments 2>&1);$code=$LASTEXITCODE}finally{$ErrorActionPreference=$old}
    $text=($lines | ForEach-Object {$_.ToString()}) -join [Environment]::NewLine
    [IO.File]::WriteAllText($file,$text,[Text.UTF8Encoding]::new($false))
    if($code -ne 0){throw "Tool exit $code : $exe; $file"}
    $text
}
function TestFieldCuda([string]$path,[string]$stable,[string]$dest){
    # A software decoder cannot feed scale_cuda. Probe the actual source and
    # GPU rather than assuming the H.264 High10 input has NVDEC support.
    try{
        $null=ToolText $stable @('-hide_banner','-nostdin','-v','warning','-xerror','-hwaccel','cuda','-hwaccel_output_format','cuda','-i',$path,'-map','0:v:0','-vf','scale_cuda=format=p010le','-frames:v','4','-an','-f','null','NUL') $dest
        return $true
    }catch{
        Write-Host "Field sample CUDA qualification failed: $path ($_)"
        return $false
    }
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
        if($p.Count -eq $q.Count){
            for($i=0;$i -lt $q.Count;$i++){$worst=[Math]::Max($worst,[Math]::Abs(($p[$i]-$p[0])-($q[$i]-$q[0])))}
            if($worst -gt [Math]::Max($tol,2*(Rate $sv.time_base))){throw "Ordinary relative PTS changed: $worst"}
        }elseif(($case.Id -eq 'F07-AV1' -and $task -match 'dup=([0-9]+) drop=0' -and $task -match '-fps_mode:v" "cfr') -or
                 ($case.Id -eq 'F08-OVERLAY' -and $task -match 'fps=[0-9]+/[0-9]+')){
            $nominal=Rate $sv.avg_frame_rate;$span=CfrSpan $p $nominal ([Math]::Max(0.00101,(Rate $sv.time_base)*1.01))
            if($q.Count -ne $span.Count -or $q.Count-$p.Count -ne $span.Gaps){throw 'Unexpected CFR fill count'}
            if($case.Id -eq 'F07-AV1' -and $task -notmatch ('dup='+$span.Gaps+' drop=0')){throw 'AV1 CFR fill counters missing'}
            for($i=0;$i -lt $q.Count;$i++){$worst=[Math]::Max($worst,[Math]::Abs(($q[$i]-$q[0])-$i/$nominal))}
            if($worst -gt $tol){throw 'CFR filled output is not on the source lattice'}
        }else{throw 'Ordinary route unexpectedly changed frame count'}
    }
    $previewOffset=0.0
    if($case.Preview){
        $m=[regex]::Match($task,'original_video_offset_seconds=([0-9.]+); clip_video_lead_seconds=([-0-9.]+)')
        if(!$m.Success){throw 'Missing verified preview source offset'}
        $previewOffset=[double]::Parse($m.Groups[1].Value,$inv)
        if($task -match 'Non-monotonic DTS' -or $previewOffset -ge $p[-1]+1/(Rate $sv.avg_frame_rate)){throw 'Preview source timing invalid'}
        $expectedPreview=[Math]::Min([double]$case.Settings.FG_PREVIEW_SECONDS,($p[-1]-$p[0])+1/(Rate $sv.avg_frame_rate)-$previewOffset)
        $actualPreview=$q[-1]-$q[0]+1/$target
        if([Math]::Abs($actualPreview-$expectedPreview) -gt 0.35){throw "Preview duration mismatch: $actualPreview vs $expectedPreview"}
    }
    $transfer=Prop $dv 'color_transfer' 'unknown'
    if($case.Signal -in @('HDR','HLG')){
        if($transfer -ne (Prop $sv 'color_transfer') -or $transfer -notin @('smpte2084','arib-std-b67') -or $dv.pix_fmt -ne 'yuv420p10le' -or (Prop $dv 'color_space') -ne (Prop $sv 'color_space') -or (Prop $dv 'color_primaries') -ne (Prop $sv 'color_primaries')){throw 'HDR signal/depth not preserved'}
        if((Prop $sv 'color_range') -in @('tv','pc') -and (Prop $dv 'color_range') -ne (Prop $sv 'color_range')){throw 'HDR range changed'}
    }elseif($case.Signal -eq 'SDR' -and $transfer -in @('smpte2084','arib-std-b67')){throw 'Expected SDR output'}
    if($case.Id -in @('F03','F07-HDRSDR','F07-HDRSDR-DIRECT')){
        if($transfer -ne 'bt709' -or (Prop $dv 'color_space') -ne 'bt709' -or (Prop $dv 'color_primaries') -ne 'bt709' -or (Prop $dv 'color_range') -ne 'tv'){throw 'HDR-to-SDR signal not BT.709 TV'}
    }
    if($case.Id -eq 'F03' -and $dv.pix_fmt -notin @('yuv420p','yuvj420p')){throw 'H.264 SDR output not 8-bit'}
    if($case.Rife -and (Prop $dv 'field_order' 'unknown') -notin @('progressive','unknown')){throw 'RIFE output not progressive'}
    if($case.Id -in @('F01','F01-BASE','F02','F03','F04','F05','F06-PREVIEW')){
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
        }else{
            if($sa[$i].codec_name -ne $da[$i].codec_name){throw 'Preview unexpectedly transcoded audio'}
            $first=[double]$y[0].pts_time-$q[0]+$previewOffset+$p[0]
            $match=-1
            for($j=0;$j -lt $x.Count;$j++){
                if([Math]::Abs([double]$x[$j].pts_time-$first) -le 0.12 -and (Prop $x[$j] 'data_hash') -eq (Prop $y[0] 'data_hash')){$match=$j;break}
            }
            if($match -lt 0 -or $match+$y.Count -gt $x.Count){throw 'Preview audio start cannot be matched to source'}
            for($j=0;$j -lt $y.Count;$j++){
                if((Prop $x[$match+$j] 'data_hash') -ne (Prop $y[$j] 'data_hash')){throw 'Preview copied audio payload changed'}
            }
            $tail=[Math]::Abs(([double]$x[$match+$y.Count-1].pts_time-$p[0]-$previewOffset)-([double]$y[-1].pts_time-$q[0]))
            if($tail -gt 0.12){throw "Preview audio endpoint drift: $tail"}
            $audio+='PREVIEW_COPY_PASS'
        }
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
function TryPriorCase($case,$row,[string]$probe,[string]$stable,[string]$dest){
    if(!$prior){return $false}
    $id=$case.Id;$previous=@($prior.Cases | Where-Object {$_.Id -eq $id})
    if($previous.Count -ne 1){return $false}
    $previous=$previous[0]
    $frozen=$id -in @('F07-HEVC','F07-DIGITAL','F08-EXPAND-STATIC','F08-EXPAND-DYNAMIC','F09','F10-MISSING-SPECIAL','F10-WRONG-SPECIAL','F10-MISSING-WORKER','F10-MISSING-TRT','F10-BAD-CODEC','F10-BAD-FPS')
    if($frozen -and $previous.Status -eq 'PASS'){
        $null=[IO.Directory]::CreateDirectory($dest)
        CopyPriorEvidence $id $dest
        foreach($property in $previous.PSObject.Properties){$row[$property.Name]=$property.Value}
        $row['ReusedFrom']=$priorLock.PriorFGSCommit
        $row['EvidenceKind']='FROZEN_PASS'
        WriteJson (Join-Path $dest 'Result.json') $row
        Write-Host "Prior PASS retained: $id"
        return $true
    }
    if($id -notin @('F07-AV1','F07-PLATE','F07-HDRSDR','F07-FRUCPLATE','F08-OVERLAY') -or @($previous.Outputs).Count -ne @($case.Inputs).Count){return $false}
    try{
        $null=[IO.Directory]::CreateDirectory($dest)
        CopyPriorEvidence $id $dest
        $task=[IO.File]::ReadAllText((PriorEvidence ($id+'/Task.log')))
        ValidateChannels $case $task ([string]$prior.Tools.Stable) ([string]$prior.Tools.Special)
        $verified=@()
        for($i=0;$i -lt @($previous.Outputs).Count;$i++){
            $output=$previous.Outputs[$i]
            $file=NeedFile $output.Path
            if((Hash $file) -ine $output.SHA256){throw 'Prior result media digest mismatch'}
            $outDir=Join-Path $dest ('Output'+($i+1))
            $dst=Media $file $outDir $probe;$src=GetSource $case.Inputs[$i] $probe
            $verified+=,(ValidateMedia $case $src $dst $task $i $stable $outDir)
        }
        $row.Outputs=$verified;$row.Automatic='PASS';$row['ReusedFrom']=$priorLock.PriorFGSCommit;$row['EvidenceKind']='REVALIDATED_OUTPUT'
        if($case.Visual){$row.Visual=ConfirmVisual $id $verified[0].Path}
        $row.Status=if($row.Visual -in @('PASS','NOT_REQUIRED')){'PASS'}else{$row.Visual}
        if($row.Status -ne 'PASS'){$row.Reason='Visual confirmation missing or failed'}
        WriteJson (Join-Path $dest 'Result.json') $row
        Write-Host "Prior output revalidated without encoding: $id"
        return $true
    }catch{
        $row['PriorRevalidationFailure']=$_.ToString()
        Write-Host "Prior result not reusable; execute once: $id ($_)"
        return $false
    }
}
function RunCase($case,[string]$app,[string]$stable,[string]$special,[string]$worker,[string]$trt,[string]$grav,[string]$probe){
    $id=$case.Id;$row=[ordered]@{Id=$id;Status='FAIL';Visual='NOT_REQUIRED';Reason='';Outputs=@();Layout=$case.Layout;Automatic='NOT_RUN'}
    $rows.Add($row);$caseById[$id]=$row
    $dir=Join-Path (Join-Path $work 'Cases') $id;$dest=Join-Path $report $id
    if(TryPriorCase $case $row $probe $stable $dest){return}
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
    if($summary.GPU -match '\bT600\b' -and $id -in @('F07-LUTCC','F07-DIGITAL','F07-PLATE','F07-HDRSDR','F07-PLATE-DIRECT','F07-HDRSDR-DIRECT','F07-FRUCPLATE-DIRECT','F08-OVERLAY','F08-EXPAND-STATIC','F08-EXPAND-DYNAMIC') -and $caps.ContainsKey('VulkanP010CudaHevcAvailable') -and $caps.VulkanP010CudaHevcAvailable -eq 'False'){
        $row.Status='NOT_APPLICABLE';$row.Reason='Real T600 Vulkan/P010/CUDA capability probe unavailable';return
    }
    if($id -like 'F07-FRUCPLATE*' -and $caps.ContainsKey('FrucAvailable') -and $caps.FrucAvailable -eq 'False'){$row.Status='NOT_APPLICABLE';$row.Reason='Real FRUC capability absent: '+$caps.FrucReason;return}
    if($id -eq 'F10-AV1' -and $caps.ContainsKey('Av1Available') -and $caps.Av1Available -eq 'True'){$row.Status='NOT_RUN';$row.Reason='Actual GPU reports AV1 available';return}
    $null=[IO.Directory]::CreateDirectory($dest)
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
        ValidateChannels $case $task $stable $special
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
    if(!$rtx){throw 'This incremental package is for the original RTX 4080 report; SM75 qualification is separate.'}
    $previousRun=AskPath 'Previous P04-F Run-* directory (contains FGS and Report)' -Directory
    $previousReport=Join-Path $previousRun 'Report'
    $priorLock=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'P04F_PreviousLock.json') -Raw | ConvertFrom-Json
    $prior=Get-Content -LiteralPath (PriorEvidence 'Summary.json') -Raw | ConvertFrom-Json
    $priorMatrix=Get-Content -LiteralPath (PriorEvidence 'Matrix.json') -Raw | ConvertFrom-Json
    $priorRecord=Join-Path $report 'PriorReport';$null=[IO.Directory]::CreateDirectory($priorRecord)
    foreach($name in @('Summary.json','Matrix.json','InstalledSHA256.txt')){
        Copy-Item -LiteralPath (PriorEvidence $name) -Destination $priorRecord
    }
    $null=[IO.Directory]::CreateDirectory((Join-Path $priorRecord 'Provenance'))
    foreach($name in @('BUILD_INFO.txt','SHA256.txt')){
        Copy-Item -LiteralPath (PriorEvidence ('Provenance/'+$name)) -Destination (Join-Path $priorRecord 'Provenance')
    }
    $summary['PriorFGSCommit']=$priorLock.PriorFGSCommit
    $summary['PriorSpecialCommit']=$priorLock.PriorSpecialCommit
    $summary['PriorReportSHA256']=Hash (PriorEvidence 'Summary.json')
    $stable=ReusePath 'Original official Stable ffmpeg.exe' ([string]$prior.Tools.Stable) ([string]$prior.Tools.StableSHA256)
    $probe=NeedFile (Join-Path ([IO.Path]::GetDirectoryName($stable)) 'ffprobe.exe')
    if((Hash $probe) -ine $prior.Tools.StableProbeSHA256){throw 'Original Stable probe hash changed'}
    $version=ToolText $stable @('-version') (Join-Path $report 'StableVersion.txt')
    $filters=ToolText $stable @('-hide_banner','-filters') (Join-Path $report 'StableFilters.txt')
    if($version -match '(?im)^ffmpeg version .*FGS' -or $filters -match '\b(rife_gpu|fgs_hdr_static)\b'){throw 'Stable is not the official unmodified control build'}
    $svt=ToolText $stable @('-hide_banner','-nostdin','-v','info','-f','lavfi','-i','testsrc2=size=64x64:rate=24','-frames:v','2','-an','-pix_fmt','yuv420p10le','-c:v','libsvtav1','-preset','12','-f','null','-') (Join-Path $report 'StableSvt.txt')
    if($svt -match 'SVT-AV1-HDR'){throw 'Stable contains the special SVT-AV1-HDR fork'}
    $buildInfo=@{}
    foreach($line in Get-Content -LiteralPath (Join-Path $proof 'BUILD_INFO.txt')){
        if($line -match '^([A-Za-z0-9]+)=(.+)$'){$buildInfo[$Matches[1]]=$Matches[2]}
    }
    $artifactId=[string]$buildInfo.SpecialFFmpegArtifact
    $lockHash=[string]$buildInfo.SpecialFFmpegArtifactSHA256
    if($artifactId -notmatch '^\d+$' -or $lockHash -notmatch '^[a-fA-F0-9]{64}$'){throw 'Missing verified new Special provenance'}
    $bundledSpecial=Join-Path $root 'Special\SpecialFFmpegCandidate.zip'
    $archive=if(Test-Path -LiteralPath $bundledSpecial -PathType Leaf){NeedFile $bundledSpecial}else{AskPath "New Special FFmpeg Actions artifact ZIP $artifactId (do not extract)"}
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
    $app=Join-Path $work 'FGS';$worker=Join-Path $app '_RifeWorker';$trt=Join-Path $worker 'TensorRT'
    $grav=ReusePath 'Previous grav1synth.exe' ([string]$prior.Tools.Grav) ([string]$prior.Tools.GravSHA256)
    $summary.Tools.GravSHA256=Hash $grav;$summary.Tools.Grav=$grav
    InstallIncrement (Join-Path $previousRun 'FGS') $app $worker
    $config=@(('FFMPEG_DIR='+[IO.Path]::GetDirectoryName($stable)),'FRUC_FFMPEG_SAME_AS_MAIN=false',('FRUC_FFMPEG_PATH='+$special),('GRAV1SYNTH='+$grav),'TEMP_MODE=CUSTOM',('TEMP_CUSTOM_DIR='+$tmp),'OUTPUT_MODE=CUSTOM',('OUTPUT_CUSTOM_DIR='+(Join-Path $work 'UiOutput')),'SETUP_VERSION=2')
    [IO.File]::WriteAllLines((Join-Path $app 'FilmGrain_Config.ini'),[string[]]$config,[Text.UTF8Encoding]::new($false))
    $sdr=ReusePath 'Original SDR reference' ([string]$prior.Sources.Source1.Path) ([string]$prior.Sources.Source1.SHA256)
    $pq=ReusePath 'Original PQ reference' ([string]$prior.Sources.Source2.Path) ([string]$prior.Sources.Source2.SHA256)
    $hlg=ReusePath 'Original HLG field reference' ([string]$prior.Sources.Source3.Path) ([string]$prior.Sources.Source3.SHA256)
    $field=ReusePath 'Original PQ field reference' ([string]$prior.Sources.Source4.Path) ([string]$prior.Sources.Source4.SHA256)
    $plateCase=@($priorMatrix | Where-Object {$_.Id -eq 'F07-PLATE'})[0]
    $plate=ReusePath 'Original grain plate' ([string]$plateCase.Settings.FG_HEVC_GRAIN_PATH)
    $tableCase=@($priorMatrix | Where-Object {$_.Id -eq 'F04'})[0]
    $table=ReusePath 'Original reference grain table' ([string]$tableCase.Table)
    $oldF04=[IO.File]::ReadAllText((PriorEvidence 'F04/Task.log'))
    if($oldF04 -match 'donor_sha256=([a-fA-F0-9]{64})' -and (Hash $table) -ine $Matches[1]){throw 'Original Workshop donor table changed'}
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
    # F03 needs actual GPU decode + CUDA bob. The first report's PQ field
    # sample is H.264 High10, which may be unsupported by NVDEC; re-use
    # the supplied HLG field sample if its measured decode capability passes.
    $fieldForF03='';$fieldEvidence=@()
    $fieldCandidates=@(@($field,$hlg) | Where-Object {$_} | Select-Object -Unique)
    foreach($candidate in $fieldCandidates){
        $proofFile='F03-CudaDecode-'+($fieldEvidence.Count+1)+'.txt'
        $supported=TestFieldCuda $candidate $stable (Join-Path $report $proofFile)
        $fieldEvidence+=@{Path=$candidate;GpuDecode=$supported;Log=$proofFile}
        if($supported){$fieldForF03=$candidate;break}
    }
    $summary['F03FieldQualification']=@{Selected=$fieldForF03;Candidates=$fieldEvidence}
    $plan=@(Get-Matrix $rtx $sdr $pq $hlg $fieldForF03 $plate $table $hdrLut $sdrLut $stable $work)
    if(!$fieldForF03){
        $summary.MissingCoverage+='No CUDA-decode-qualified HDR field sample for F03.'
        $f03=@($plan | Where-Object {$_.Id -eq 'F03'})[0]
        $f03.Skip='No CUDA-decode-qualified HDR field sample; no CPU fallback.'
    }
    if($rtx -and $hlg -and (Prop $h.Video 'field_order') -in @('tt','bb','tb','bt')){
        $fieldCase=@($plan | Where-Object {$_.Id -eq 'F02'})[0]
        $fieldCase.Settings.Remove('FG_RESIZE_MODE');$fieldCase.Settings.Remove('FG_RESIZE_ALGORITHM')
    }
    WriteJson (Join-Path $report 'Matrix.json') $plan
    foreach($case in $plan){RunCase $case $app $stable $special $worker $trt $grav $probe;Write-Host "$($case.Id): $($caseById[$case.Id].Status)"}
    foreach($entry in $summary.Sources.Values){if((Hash $entry.Path) -ne $entry.SHA256){throw "Source changed: $($entry.Path)"}}
    foreach($name in @('FilmGrain_Studio.exe','FilmGrain_Studio_Compact.exe')){
        $exe=Join-Path $app $name
        $cli=StartupText $exe $sdr (Join-Path $report ($name+'.startup.txt'))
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
