[CmdletBinding()]
param([string]$Ffmpeg,[string]$Battle,[string]$Python,[string]$Target='60/1')
$ErrorActionPreference='Stop'
Set-StrictMode -Version 2.0
. (Join-Path $PSScriptRoot 'VfrPhysicalOracle.ps1')
$root=Split-Path -Parent $PSScriptRoot
$invariant=[Globalization.CultureInfo]::InvariantCulture
[Threading.Thread]::CurrentThread.CurrentCulture=$invariant
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
Add-Type -AssemblyName System.IO.Compression.FileSystem
function Hash([string]$file){(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash}
function Pick([string]$title,[string]$path=''){
    if($path -and (Test-Path -LiteralPath $path -PathType Leaf)){return (Get-Item -LiteralPath $path).FullName}
    Add-Type -AssemblyName System.Windows.Forms
    $d=New-Object Windows.Forms.OpenFileDialog
    try{$d.Title=$title;if($d.ShowDialog() -ne 'OK'){throw 'Required file not selected.'};return $d.FileName}finally{$d.Dispose()}
}
function VerifyManifest {
    $seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $prefix=[IO.Path]::GetFullPath($root).TrimEnd('\')+'\'
    foreach($line in Get-Content -LiteralPath (Join-Path $root 'SHA256.txt')){
        if($line -notmatch '^([A-Fa-f0-9]{64})  (.+)$'){throw 'Invalid package manifest line'}
        $digest=$Matches[1];$rel=$Matches[2]
        $file=[IO.Path]::GetFullPath((Join-Path $root $rel))
        if([IO.Path]::IsPathRooted($rel) -or !$file.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase) -or !$seen.Add($file) -or (Hash $file) -ine $digest){throw "Package verification failed: $rel"}
    }
    if(!$seen.Count){throw 'Empty manifest'}
}
function Tool([string]$exe,[string[]]$arguments,[string]$file){
    & $exe @arguments 2> ($file+'.stderr.txt') | Set-Content -LiteralPath $file -Encoding UTF8
    if($LASTEXITCODE -ne 0){throw "Tool failure ($LASTEXITCODE): $exe"}
}
function Probe([string]$file,[string]$dest,[string]$rate){
    Tool $probe @('-v','error','-show_streams','-show_packets','-show_frames','-show_entries','stream=index,codec_name,codec_type,time_base,r_frame_rate,avg_frame_rate,color_transfer,color_space,color_primaries,color_range,pix_fmt,width,height:frame=media_type,pts,duration,pkt_duration:packet=stream_index,pts','-of','json',$file) $dest
    $m=Get-Content -LiteralPath $dest -Raw | ConvertFrom-Json
    $vs=@($m.streams | Where-Object {$_.codec_type -eq 'video' -and $_.codec_name -notin @('mjpeg','png')});if($vs.Count -ne 1){throw 'Expected one video stream'}
    # FFprobe combines frame/packet streams in packets_and_frames when both requested.
    $both=Get-Field $m 'packets_and_frames'
    $frames=if($null -ne $both){@($both | Where-Object {$_.type -eq 'frame' -and (Get-Field $_ 'media_type') -eq 'video'})}else{@($m.frames | Where-Object {$_.media_type -eq 'video'})}
    $packets=if($null -ne $both){@($both | Where-Object {$_.type -eq 'packet'})}else{@($m.packets)}
    $clock=FrameClock $vs[0] @($frames) $rate
    $tracks=[Collections.Generic.List[object]]::new()
    foreach($s in $m.streams){
        if($s.codec_type -notin @('audio','subtitle')){continue}
        $tb=Rational $s.time_base;$ps=@($packets | Where-Object {(Get-Field $_ 'stream_index') -eq $s.index})
        $stamps=@($ps | ForEach-Object {[decimal](IntValue (Get-Field $_ 'pts') 'track packet PTS')*$tb.N/$tb.D})
        $first=$null;$last=$null;if($stamps.Count){$first=($stamps | Measure-Object -Minimum).Minimum;$last=($stamps | Measure-Object -Maximum).Maximum}
        $tracks.Add(@{Type=$s.codec_type;Codec=$s.codec_name;Count=$ps.Count;First=$first;Last=$last})
    }
    return @{Video=$vs[0];Clock=$clock;Tracks=$tracks.ToArray()}
}
function Fixture([string]$file,[string]$kind){
    $size=if($kind -eq '4K'){'3840x2160'}else{'1920x1080'}
    $graph=if($kind -eq 'VFR'){"select='not(eq(mod(n,7),2)+eq(mod(n,11),4))',drawbox=x=0:y=0:w=iw:h=ih:color=white:t=fill:enable='between(t,2,2.08)'"}else{'noise=alls=12:allf=t+u'}
    $transfer='bt709';$prim='bt709';$matrix='bt709';$pix='yuv420p';$encoder='h264_nvenc'
    if($kind -in @('PQ','HLG')){
        $transfer=if($kind -eq 'PQ'){'smpte2084'}else{'arib-std-b67'};$prim='bt2020';$matrix='bt2020nc';$pix='yuv420p10le';$encoder='hevc_nvenc'
        $graph+=",zscale=pin=bt709:tin=bt709:min=bt709:rin=limited:p=bt2020:t=$transfer`:m=bt2020nc:r=limited:npl=100,format=yuv420p10le"
    }
    $args=@('-hide_banner','-nostdin','-v','error','-n','-f','lavfi','-i',"testsrc2=size=$size`:rate=30:duration=5",'-f','lavfi','-i','sine=frequency=440:sample_rate=48000:duration=5','-map','0:v','-map','1:a','-vf',$graph,'-fps_mode:v','passthrough','-c:v',$encoder,'-preset','p4','-rc','constqp','-qp','18','-pix_fmt',$pix,'-color_trc',$transfer,'-color_primaries',$prim,'-colorspace',$matrix,'-color_range','tv','-c:a','pcm_s16le',$file)
    Tool $Ffmpeg $args ($file+'.build.txt')
}
$work=Join-Path $root ('Run-'+[Guid]::NewGuid().ToString('N').Substring(0,10))
$report=Join-Path $work 'Report';$tmp=Join-Path $work 'Temp'
[void][IO.Directory]::CreateDirectory($report);[void][IO.Directory]::CreateDirectory($tmp)
$rows=[Collections.Generic.List[object]]::new();$summary=[ordered]@{Status='FAIL_OR_INCOMPLETE';Cases=@();Error='';Visual='NOT_REVIEWED';ReviewTimes=''}
function RunPair([string]$id,[string]$src,[string]$rate){
    $proof=Probe $src (Join-Path $report ($id+'-source.json')) $rate
    $video=$proof.Video
    $codec=if((Get-Field $video 'color_transfer') -in @('smpte2084','arib-std-b67')){'HEVC'}else{'H264'}
    $ok=$true
    foreach($mode in @('EchoFGProfile','OccFGv2')){
        $caseId=$id+'-'+$mode;$dir=Join-Path $work $caseId
        $row=[ordered]@{Case=$caseId;Source=$src;SourceSHA256=(Hash $src);Target=$rate;Status='FAIL';Output='';Error=''};$rows.Add($row)
        try{
            $settings=@{FG_SVP_INTERPOLATE='1';FG_INTERPOLATION_ENGINE='ECHOFG';FG_INTERPOLATION_TARGET_FPS=$rate;FG_GPU_DECODE='1';FG_ECHO_GRAIN_AWARE='true';FG_ECHO_BIDIRECTIONAL='true';FG_ECHO_SCENE_THRESHOLD='10';FG_ECHO_SYNTH_SCALE='2';FG_HDR_POLICY='PRESERVE';FG_KEEP_FAILED='1'}
            $data=[ordered]@{Exe=(Join-Path $root 'FilmGrain_Studio.exe');AppRoot=$root;Dir=$dir;SessionTemp=$tmp;Inputs=@($src);Stable=$Ffmpeg;Special=$Ffmpeg;Worker='';TensorRT='';Grav='';Mode=$codec;Settings=$settings;Table='';Reject='';CancelMs=0;Queue=$false}
            $json=Join-Path $report ($caseId+'.json');ConvertTo-Json -InputObject $data -Depth 8 | Set-Content -LiteralPath $json -Encoding UTF8
            $env:FGS_ECHO_EXPERIMENT=$mode
            Write-Host "=== $caseId ===" -ForegroundColor Cyan
            $sw=[Diagnostics.Stopwatch]::StartNew()
            & (Join-Path $PSHOME 'powershell.exe') -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'Run_P04F_Case.ps1') -CaseJson $json | Out-Host
            $exit=$LASTEXITCODE;$sw.Stop();$row.CaseWallSeconds=$sw.Elapsed.TotalSeconds
            $log=Join-Path $dir 'Task.log';if(Test-Path -LiteralPath $log){Copy-Item -LiteralPath $log -Destination (Join-Path $report ($caseId+'.log'))}
            if($exit -ne 0){throw "Production task failed ($exit)"}
            $outputs=@(Get-ChildItem -LiteralPath (Join-Path $dir 'Output') -File -Recurse | Where-Object {$_.Extension -in @('.mkv','.mp4')});if($outputs.Count -ne 1){throw 'Expected one encoded file'}
            $out=$outputs[0].FullName;$row.Output=$out;$row.SHA256=Hash $out
            $task=[IO.File]::ReadAllText($log)
            if($task -notmatch ('mode='+$mode+';') -or $task -notmatch '\[EchoFG exact final clock\]'){throw 'Mode or production timestamp verification missing'}
            if($mode -eq 'OccFGv2' -and $task -notmatch 'OCCFGV2 upstream=e92fae0f'){throw 'OccFGv2 native execution proof missing'}
            $stat=[regex]::Matches($task,'ECHO_STATS=(\{[^\r\n]+\})');if($stat.Count -ne 1){throw 'Missing/duplicate producer stats'}
            $row.Producer=$stat[0].Groups[1].Value | ConvertFrom-Json
            $gpu=[regex]::Matches($task,'ECHO_GPU_TIMING valid=(\d+) invalid=(\d+) motion_ms_total=([\d.eE+-]+) synth_ms_total=([\d.eE+-]+)')
            if($gpu.Count -ne 1 -or [long]$gpu[0].Groups[1].Value -eq 0){throw 'GPU timestamp proof missing'}
            $g=$gpu[0].Groups;$n=[long]$g[1].Value;$row.Gpu=@{Samples=$n;Invalid=[long]$g[2].Value;MotionMsPerGenerated=[double]::Parse($g[3].Value,$invariant)/$n;SynthMsPerGenerated=[double]::Parse($g[4].Value,$invariant)/$n}
            $dst=Probe $out (Join-Path $report ($caseId+'-output.json')) $rate
            $row.FrameCount=$dst.Clock.Count;$row.MaxGridErrorMs=CheckGrid $dst.Clock $rate $proof.Clock.Expected
            $row.CaseOutputFps=$dst.Clock.Count/$sw.Elapsed.TotalSeconds
            $result=[regex]::Matches($task,'RESULT exit=0 cancelled=False elapsed=([^\r\n]+)')
            if($result.Count -ne 1){throw 'Production elapsed time missing'}
            $seconds=[TimeSpan]::Parse($result[0].Groups[1].Value.Trim(),$invariant).TotalSeconds
            if($seconds -le 0){throw 'Invalid production elapsed time'}
            $row.FgsElapsedSeconds=$seconds;$row.FgsOutputFps=$dst.Clock.Count/$seconds
            if($dst.Tracks.Count -ne $proof.Tracks.Count){throw 'Track count changed'}
            $r=Rational $rate;$tol=[decimal]$r.D/$r.N+2*[Math]::Max([decimal]$proof.Clock.Tick,[decimal]$dst.Clock.Tick)
            for($i=0;$i -lt $dst.Tracks.Count;$i++){
                if($dst.Tracks[$i].Type -ne $proof.Tracks[$i].Type){throw 'Track order changed'}
                $null=CheckTrack $proof.Tracks[$i] $dst.Tracks[$i] $proof.Clock.First $dst.Clock.First $tol
            }
            foreach($key in @('color_transfer','color_primaries','color_space','color_range')){
                $v=Get-Field $video $key;if($v -and $v -notin @('unknown','unspecified') -and $v -ne (Get-Field $dst.Video $key)){throw "Color tag changed: $key"}
            }
            $row.Status='PASS'
        } catch {$row.Error=$_.Exception.Message;$ok=$false;Write-Host $row.Error -ForegroundColor Red}
        finally{Remove-Item Env:FGS_ECHO_EXPERIMENT -ErrorAction SilentlyContinue;if(Test-Path -LiteralPath (Join-Path $dir 'Failure.txt')){Copy-Item -LiteralPath (Join-Path $dir 'Failure.txt') -Destination (Join-Path $report ($caseId+'-failure.txt'))}}
    }
    return $ok
}
try{
    VerifyManifest
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'BUILD_INFO.txt'),(Join-Path $root 'SHA256.txt') -Destination $report
    $Ffmpeg=Pick 'Select working FGS Stable ffmpeg.exe' $(if($Ffmpeg){$Ffmpeg}else{'E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe'})
    $probe=Join-Path ([IO.Path]::GetDirectoryName($Ffmpeg)) 'ffprobe.exe';if(!(Test-Path -LiteralPath $probe)){throw 'Matched ffprobe.exe missing'}
    $Battle=Pick 'Select the short Battle clip containing the audience camera pan' $Battle
    $summary.GPU=@(& nvidia-smi.exe --query-gpu=name,driver_version --format=csv,noheader,nounits)
    $summary.Tools=@{FFmpeg=$Ffmpeg;FFmpegSHA256=(Hash $Ffmpeg);FFprobeSHA256=(Hash $probe)}
    # Only the isolated test installation is configured. Never write the user's working FGS.
    [IO.File]::WriteAllText((Join-Path $root 'FilmGrain_Config.ini'),('FFMPEG_DIR='+[IO.Path]::GetDirectoryName($Ffmpeg)+"`r`n"),[Text.UTF8Encoding]::new($false))
    if(!(RunPair 'Battle' $Battle $Target)){throw 'Representative A/B failed; expanded cases not run'}
    if(!$Python){$Python='D:\msys64\ucrt64\bin\python.exe';if(!(Test-Path -LiteralPath $Python)){$cmd=Get-Command python.exe -ErrorAction SilentlyContinue;$Python=if($cmd){$cmd.Source}else{''}}}
    $Python=Pick 'Select Python 3 executable for native exact-frame checks' $Python
    & $Python (Join-Path $PSScriptRoot 'Run_Native.py') --root $root --report (Join-Path $report 'Native')
    if($LASTEXITCODE -ne 0){throw 'Native original/cut/tail regression failed'}
    foreach($kind in @('1080p','4K','VFR','PQ','HLG')){
        try{$file=Join-Path $work ($kind+'.mkv');Fixture $file $kind;$null=RunPair $kind $file '60/1'}catch{$rows.Add(@{Case=$kind;Status='FAIL';Error=$_.Exception.Message})}
    }
    $battleRows=@($rows | Where-Object {$_.Case -like 'Battle-*'})
    foreach($row in $battleRows){Write-Host ($row.Case+': '+$row.Output)}
    Write-Host 'Compare identical clip times: audience heads/hands, background occlusion, logos/subtitles, ghosting and grain.'
    $summary.ReviewTimes=Read-Host 'Enter the source-relative time range of the pan (e.g. 00:08-00:14)'
    $summary.Visual=Read-Host 'Which looks better? OccFGv2 / EchoFG / same / pending; add comments if useful'
    $summary.Status=if(@($rows | Where-Object {$_.Status -ne 'PASS'}).Count){'FAIL'}else{'GPU_AUTOMATED_PASS_VISUAL_REVIEW_RECORDED'}
}catch{$summary.Error=$_.Exception.Message;Write-Host $summary.Error -ForegroundColor Red}
finally{
    $summary.Cases=$rows.ToArray();ConvertTo-Json -InputObject $summary -Depth 12 | Set-Content -LiteralPath (Join-Path $report 'Summary.json') -Encoding UTF8
    $archive=Join-Path $root ('Report_OccFGv2_'+(Get-Date -Format 'yyyyMMdd-HHmmss')+'_'+[Guid]::NewGuid().ToString('N').Substring(0,6)+'.zip')
    [IO.Compression.ZipFile]::CreateFromDirectory($report,$archive)
    $zip=[IO.Compression.ZipFile]::OpenRead($archive)
    try{
        $files=@(Get-ChildItem -LiteralPath $report -File -Recurse)
        foreach($file in $files){
            $rel=$file.FullName.Substring($report.Length+1).Replace('\','/')
            $entry=$zip.GetEntry($rel);if($null -eq $entry){throw "Report archive missing: $rel"}
            $stream=$entry.Open();$sha=[Security.Cryptography.SHA256]::Create()
            try{$digest=[BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','');if($digest -ine (Hash $file.FullName)){throw "Report archive content differs: $rel"}}finally{$sha.Dispose();$stream.Dispose()}
        }
    }finally{$zip.Dispose()}
    Write-Host "Report: $archive";Write-Host "Encoded outputs: $work"
    Start-Process explorer.exe -ArgumentList @('/select,',('"'+$archive+'"'))
}
if($summary.Status -ne 'GPU_AUTOMATED_PASS_VISUAL_REVIEW_RECORDED'){exit 1}
