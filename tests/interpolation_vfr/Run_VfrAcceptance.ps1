[CmdletBinding()]
param([switch]$SelfTest,[switch]$HdrOnly,[string]$ExistingFGS,[string]$Fractal60,[string]$Fractal30)
$ErrorActionPreference='Stop'
Set-StrictMode -Version 2.0
. (Join-Path $PSScriptRoot 'VfrPhysicalOracle.ps1')
if($SelfTest){Test-Oracle;return}
$root=Split-Path -Parent $PSScriptRoot
$invariant=[Globalization.CultureInfo]::InvariantCulture
[Threading.Thread]::CurrentThread.CurrentCulture=$invariant
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
Add-Type -AssemblyName System.IO.Compression.FileSystem
function Hash([string]$p){(Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant()}
function NeedFile([string]$p){if(!(Test-Path -LiteralPath $p -PathType Leaf)){throw "Missing file: $p"};(Get-Item -LiteralPath $p).FullName}
function NeedDir([string]$p){if(!(Test-Path -LiteralPath $p -PathType Container)){throw "Missing directory: $p"};(Get-Item -LiteralPath $p).FullName}
function AskFile([string]$label,[string]$suggest=''){
    if($suggest -and (Test-Path -LiteralPath $suggest -PathType Leaf)){return (NeedFile $suggest)}
    Add-Type -AssemblyName System.Windows.Forms
    $dialog=New-Object Windows.Forms.OpenFileDialog
    try{$dialog.Title=$label;$dialog.Filter='All files (*.*)|*.*';if($dialog.ShowDialog() -ne 'OK'){throw "Required file not selected: $label"};return (NeedFile $dialog.FileName)}
    finally{$dialog.Dispose()}
}
function AskDir([string]$label,[string]$suggest=''){
    if($suggest -and (Test-Path -LiteralPath $suggest -PathType Container)){return (NeedDir $suggest)}
    Add-Type -AssemblyName System.Windows.Forms
    $dialog=New-Object Windows.Forms.FolderBrowserDialog
    try{$dialog.Description=$label;$dialog.ShowNewFolderButton=$false;if($dialog.ShowDialog() -ne 'OK'){throw "Required directory not selected: $label"};return (NeedDir $dialog.SelectedPath)}
    finally{$dialog.Dispose()}
}
function WriteJson([string]$path,$data){ConvertTo-Json -InputObject $data -Depth 12 | Set-Content -LiteralPath $path -Encoding UTF8}
function ManifestPath([string]$dir,[string]$relative){
    $prefix=[IO.Path]::GetFullPath($dir).TrimEnd('\')+'\'
    $file=[IO.Path]::GetFullPath((Join-Path $dir $relative))
    if([IO.Path]::IsPathRooted($relative) -or !$file.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)){throw "Invalid manifest path: $relative"}
    return $file
}
function VerifyManifest([string]$dir,[string]$manifest){
    $seen=[System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach($line in Get-Content -LiteralPath $manifest){
        if($line -notmatch '^([A-Fa-f0-9]{64})  (.+)$'){throw 'Malformed SHA256 manifest.'}
        $digest=$Matches[1];$relative=$Matches[2];$file=ManifestPath $dir $relative
        if(!$seen.Add($file) -or (Hash (NeedFile $file)) -ine $digest){throw "Manifest mismatch: $relative"}
    }
    if(!$seen.Count){throw 'Empty manifest.'}
}
function WriteManifest([string]$dir,[string]$manifest){
    @(Get-ChildItem -LiteralPath $dir -Recurse -File | Where-Object {$_.FullName -ne $manifest} | Sort-Object FullName | ForEach-Object {
        (Hash $_.FullName)+'  '+$_.FullName.Substring($dir.Length+1)
    }) | Set-Content -LiteralPath $manifest -Encoding UTF8
}
function QuoteArg([string]$arg){
    $escaped=[regex]::Replace($arg,'(\\*)"','$1$1\"')
    $escaped=[regex]::Replace($escaped,'(\\+)$','$1$1')
    return '"'+$escaped+'"'
}
function RunTool([string]$exe,[string[]]$arguments,[string]$file){
    $errorFile=$file+'.stderr.txt'
    $command=(@($arguments | ForEach-Object {QuoteArg $_}) -join ' ')
    [IO.File]::WriteAllText($file+'.command.txt',(QuoteArg $exe)+' '+$command,[Text.UTF8Encoding]::new($false))
    $psi=[Diagnostics.ProcessStartInfo]::new($exe,$command)
    $psi.UseShellExecute=$false;$psi.CreateNoWindow=$true
    $psi.RedirectStandardOutput=$true;$psi.RedirectStandardError=$true
    $psi.StandardOutputEncoding=[Text.UTF8Encoding]::new($false)
    $psi.StandardErrorEncoding=[Text.UTF8Encoding]::new($false)
    $p=[Diagnostics.Process]::Start($psi)
    try{
        $stdout=$p.StandardOutput.ReadToEndAsync();$stderr=$p.StandardError.ReadToEndAsync()
        if(!$p.WaitForExit(1200000)){$p.Kill();$p.WaitForExit();throw "Tool watchdog expired: $exe"}
        [IO.File]::WriteAllText($file,$stdout.GetAwaiter().GetResult(),[Text.UTF8Encoding]::new($false))
        [IO.File]::WriteAllText($errorFile,$stderr.GetAwaiter().GetResult(),[Text.UTF8Encoding]::new($false))
        if($p.ExitCode -ne 0){throw "Tool exit $($p.ExitCode): $exe ($errorFile)"}
    }finally{$p.Dispose()}
}
function ProbeVideo([string]$path,[string]$dest,[string]$target){
    $null=[IO.Directory]::CreateDirectory($dest)
    $json=Join-Path $dest 'Video.json'
    RunTool $probe @('-v','error','-select_streams','v:0','-show_streams','-show_frames','-show_entries','stream=index,codec_name,time_base,r_frame_rate,avg_frame_rate,color_transfer,color_space,color_primaries,color_range,pix_fmt,width,height:frame=pts,duration,pkt_duration','-of','json',$path) $json
    $p=Get-Content -LiteralPath $json -Raw | ConvertFrom-Json
    $streams=@($p.streams | ForEach-Object {$_});$frames=@($p.frames | ForEach-Object {$_})
    if($streams.Count -ne 1){throw 'Video stream not unique.'}
    return @{Stream=$streams[0];Clock=(FrameClock $streams[0] $frames $target)}
}
function ProbeTracks([string]$path,[string]$dest){
    $file=Join-Path $dest 'Tracks.json'
    RunTool $probe @('-v','error','-show_streams','-show_packets','-show_entries','stream=index,codec_type,codec_name,time_base:packet=stream_index,pts','-of','json',$path) $file
    $p=Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    $byIndex=@{};$tracks=[System.Collections.Generic.List[object]]::new()
    foreach($s in $p.streams){
        if($s.codec_type -notin @('audio','subtitle')){continue}
        $tb=Rational $s.time_base
        $v=@{Type=$s.codec_type;Codec=$s.codec_name;Tick=([decimal]$tb.N/$tb.D);Count=0;First=$null;Last=$null}
        $byIndex[[string]$s.index]=$v;$tracks.Add($v)
    }
    foreach($packet in $p.packets){
        $v=$byIndex[[string]$packet.stream_index]
        if($null -eq $v){continue}
        $stamp=[decimal](IntValue (Get-Field $packet 'pts') 'audio/subtitle packet PTS')*$v.Tick
        if($v.Count -eq 0){$v.First=$stamp;$v.Last=$stamp}
        else{$v.First=[Math]::Min([decimal]$v.First,$stamp);$v.Last=[Math]::Max([decimal]$v.Last,$stamp)}
        $v.Count++
    }
    return ,($tracks.ToArray())
}
function Media([string]$path,[string]$dest,[string]$target){
    $v=ProbeVideo $path $dest $target
    return @{Video=$v.Stream;Clock=$v.Clock;Tracks=(ProbeTracks $path $dest)}
}
function Fixture([string]$file,[string]$kind){
    $graph=if($kind -eq 'CFR'){'null'}else{"select='not(eq(mod(n,7),2)+eq(mod(n,11),4))',drawbox=x=0:y=0:w=iw:h=ih:color=white:t=fill:enable='between(t,2,2.08)+between(t,4,4.08)'"}
    $args=@('-hide_banner','-nostdin','-v','error','-n','-f','lavfi','-i','sine=frequency=1000:sample_rate=48000:duration=8','-itsoffset','0.25','-f','lavfi','-i','testsrc2=size=960x540:rate=30:duration=7.5','-map','1:v:0','-map','0:a:0','-vf',$graph,'-fps_mode:v','passthrough','-c:a','pcm_s16le')
    if($kind -eq 'HDR'){
        # Convert the synthetic BT.709 signal to real PQ samples and declare
        # both frame properties and explicit x265 VUI. Output flags alone
        # did not survive the user's FFmpeg build in round two.
        $graph+=',zscale=pin=bt709:tin=bt709:min=bt709:rin=limited:p=bt2020:t=smpte2084:m=bt2020nc:r=limited:npl=100,format=yuv420p10le,setparams=range=tv:color_primaries=bt2020:color_trc=smpte2084:colorspace=bt2020nc'
        $args[$args.IndexOf('-vf')+1]=$graph
        $args+=@('-c:v','libx265','-preset','ultrafast','-pix_fmt','yuv420p10le','-color_range','tv','-colorspace','bt2020nc','-color_primaries','bt2020','-color_trc','smpte2084','-x265-params','pools=1:frame-threads=1:colorprim=bt2020:transfer=smpte2084:colormatrix=bt2020nc:range=limited:hdr10=1:repeat-headers=1:master-display=G(13250,34500)B(7500,3000)R(34000,16000)WP(15635,16450)L(10000000,1):max-cll=1000,400')
    }elseif($kind -eq 'AV1'){
        $args+=@('-c:v','av1_nvenc','-preset','p4','-pix_fmt','yuv420p','-color_range','tv','-colorspace','bt709','-color_primaries','bt709','-color_trc','bt709')
    }else{$args+=@('-c:v','libx264','-preset','ultrafast','-bf','2','-g','60','-pix_fmt','yuv420p','-color_range','tv','-colorspace','bt709','-color_primaries','bt709','-color_trc','bt709')}
    $args+=$file;RunTool $stable $args ($file+'.build.txt')
    if($kind -eq 'HDR'){
        $evidence=Join-Path $report 'HdrFixtureSignal.json'
        RunTool $probe @('-v','error','-select_streams','v:0','-show_streams','-show_entries','stream=codec_name,pix_fmt,color_range,color_space,color_transfer,color_primaries','-of','json',$file) $evidence
        $decoded=Get-Content -LiteralPath $evidence -Raw | ConvertFrom-Json
        $streams=@($decoded.streams | ForEach-Object {$_})
        if($streams.Count -ne 1){throw 'HDR fixture stream missing.'}
        RequireHdr10Signal $streams[0] 'HDR fixture'
        $side=Join-Path $report 'HdrFixtureMetadata.json'
        RunTool $probe @('-v','error','-select_streams','v:0','-read_intervals','%+#32','-show_frames','-show_entries','frame=pts:frame_side_data=side_data_type','-of','json',$file) $side
        $metadata=Get-Content -LiteralPath $side -Raw
        if($metadata -notmatch 'Mastering display metadata' -or $metadata -notmatch 'Content light level metadata'){throw 'HDR fixture missing static HDR10 metadata; no HDR case executed.'}
    }
    return (NeedFile $file)
}
function Case([string]$id,[string]$engine,[string]$codec,[string[]]$inputs,[string]$rate,[hashtable]$extra=@{},[string]$depends='', [switch]$Preview,[switch]$Queue,[switch]$Visual,[string]$expectClock=''){
    $state=@{FG_SVP_INTERPOLATE='1';FG_INTERPOLATION_ENGINE=$engine;FG_INTERPOLATION_TARGET_FPS=$rate;FG_FPS_MODE='AUTO';FG_GPU_DECODE='0'}
    foreach($k in $extra.Keys){$state[$k]=[string]$extra[$k]}
    if($Preview){$state.FG_ENCODE_PREVIEW='1';$state.FG_PREVIEW_SECONDS='5';$state.FG_PREVIEW_START='00:00:02'}
    return @{Id=$id;Engine=$engine;Codec=$codec;Inputs=$inputs;Rate=$rate;Settings=$state;Depends=$depends;Preview=[bool]$Preview;Queue=[bool]$Queue;Visual=[bool]$Visual;Clock=$expectClock}
}
$drive=[IO.DriveInfo]::new([IO.Path]::GetPathRoot($root))
if($drive.DriveType -ne [IO.DriveType]::Fixed -or $drive.Name -ieq 'Z:\'){throw 'Extract to a fixed physical disk.'}
$work=Join-Path $root ('Run-'+[guid]::NewGuid().ToString('N').Substring(0,10))
$report=Join-Path $work 'Report';$tmp=Join-Path $work 'Temp'
$null=[IO.Directory]::CreateDirectory($report);$null=[IO.Directory]::CreateDirectory($tmp)
$rows=[System.Collections.Generic.List[object]]::new();$byId=@{};$proofCache=@{}
$summary=[ordered]@{Status='INCOMPLETE_OR_FAIL';Scope=$(if($HdrOnly){'HDR_ONLY'}else{'FULL'});GPU='';Host='';Tools=@{};Sources=@{};Cases=@();UI=@{};Error=''}
function SourceProof([string]$path,[string]$rate){
    $key=$path+'|'+$rate
    if(!$proofCache.ContainsKey($key)){
        $dir=Join-Path (Join-Path $report 'Sources') ('S'+($proofCache.Count+1))
        $m=Media $path $dir $rate
        $proofCache[$key]=$m
        $summary.Sources[$key]=@{Path=$path;SHA256=(Hash $path);Frames=$m.Clock.Count;Intervals=$m.Clock.Intervals;Duration=$m.Clock.Duration;Expected=$m.Clock.Expected;Target=$rate;Policy=$m.Clock.Policy}
    }
    return $proofCache[$key]
}
function RunCase($case){
    $row=[ordered]@{Id=$case.Id;Status='FAIL';Reason='';Outputs=@();Visual='NOT_REQUIRED'}
    $rows.Add($row);$byId[$case.Id]=$row
    if($case.Depends -and $byId[$case.Depends].Status -ne 'PASS'){$row.Status='NOT_RUN';$row.Reason='Representative case failed: '+$case.Depends;return}
    $dest=Join-Path $report $case.Id;$null=[IO.Directory]::CreateDirectory($dest)
    $dir=Join-Path (Join-Path $work 'Cases') $case.Id
    try{
        if($case.Id -in @('V07-ECHO-HDR-SDR','V08-RIFE-HDR')){
            $originalHdr=SourceProof $case.Inputs[0] $case.Rate
            RequireHdr10Signal $originalHdr.Video 'Decoded HDR source'
        }
        $exe=Join-Path $app $(if($case.Queue){'FilmGrain_Studio_Compact.exe'}else{'FilmGrain_Studio.exe'})
        $data=[ordered]@{Exe=$exe;AppRoot=$app;Dir=$dir;SessionTemp=$tmp;Inputs=@($case.Inputs);Stable=$stable;Special=$special;Worker=$worker;TensorRT=(Join-Path $worker 'TensorRT');Grav=$grav;Mode=$case.Codec;Settings=$case.Settings;Table='';Reject='';CancelMs=$(if($case.Queue){1500}else{0});Queue=$case.Queue}
        $json=Join-Path $dest 'Case.json';WriteJson $json $data
        Write-Host "=== $($case.Id) ===" -ForegroundColor Cyan
        & (Join-Path $PSHOME 'powershell.exe') -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'Run_P04F_Case.ps1') -CaseJson $json
        $exit=$LASTEXITCODE
        $log=Join-Path $dir 'Task.log';$task=[IO.File]::ReadAllText((NeedFile $log))
        $outputs=@(Get-ChildItem -LiteralPath (Join-Path $dir 'Output') -Recurse -File -ErrorAction SilentlyContinue | Where-Object {$_.Extension -in @('.mkv','.mp4')} | Sort-Object FullName)
        $row.Outputs=@($outputs | ForEach-Object {@{Path=$_.FullName;SHA256=(Hash $_.FullName)}})
        if($exit -ne 0){throw "Production adapter exit $exit"}
        if($outputs.Count -ne $case.Inputs.Count){throw 'Committed output count mismatch.'}
        $label=if($case.Engine -eq 'RIFE'){'RIFE'}else{'EchoFG'}
        if($task -notmatch ('\['+$label+' exact final clock\]')){throw 'Missing production final clock proof.'}
        if($case.Clock -and $task -notmatch ('source_clock_mode='+$case.Clock+'(?:\s|$)')){throw "Wrong source clock selection: $($case.Clock)"}
        if($case.Queue -and ($task -notmatch 'RETRY_AFTER_CANCELLATION' -or $task -notmatch '\[Queue\] item 2/2')){throw 'Queue cancellation/retry proof missing.'}
        if($case.Preview -and $task -notmatch 'actual_clip_seconds='){throw 'Compressed preview proof missing.'}
        $verified=[System.Collections.Generic.List[object]]::new()
        for($j=0;$j -lt $outputs.Count;$j++){
            $out=$outputs[$j].FullName
            $dst=Media $out (Join-Path $dest ('Output'+($j+1))) $case.Rate
            $src=SourceProof $case.Inputs[$j] $case.Rate
            $expected=if($case.Preview){0}else{$src.Clock.Expected}
            $grid=CheckGrid $dst.Clock $case.Rate $expected
            $trackProof=@()
            if(!$case.Preview){
                if($src.Tracks.Count -ne $dst.Tracks.Count){throw 'Audio/subtitle track count changed.'}
                for($k=0;$k -lt $src.Tracks.Count;$k++){
                    if($src.Tracks[$k].Type -ne $dst.Tracks[$k].Type){throw 'Audio/subtitle track order changed.'}
                    # Y4M video may restore a positive delay on a target-frame grid.
                    # Allow one target period there, plus two container ticks.
                    $rate=Rational $case.Rate
                    $tol=2*([Math]::Max([decimal]$src.Clock.Tick,[decimal]$dst.Clock.Tick))
                    if($case.Engine -eq 'ECHOFG'){$tol+=[decimal]$rate.D/$rate.N}
                    $trackProof+=,(CheckTrack $src.Tracks[$k] $dst.Tracks[$k] $src.Clock.First $dst.Clock.First $tol)
                }
            }else{
                $rate=Rational $case.Rate
                if($dst.Clock.Duration -gt (5.5+[decimal]$rate.D/$rate.N)){throw 'Preview video unexpectedly exceeds requested span.'}
            }
            $verified.Add(@{Path=$out;SHA256=(Hash $out);Frames=$dst.Clock.Count;Expected=$expected;Duration=$dst.Clock.Duration;MaxGridErrorMs=$grid;TrackEvidence=$trackProof;ColorTransfer=(Get-Field $dst.Video 'color_transfer')})
            if($case.Id -eq 'V07-ECHO-HDR-SDR'){
                if($task -notmatch 'HDR-to-SDR -> exact timed Y4M' -or $task -notmatch 'EchoFG HDR SDR transport timeline'){throw 'Missing actual HDR-to-SDR timed production route proof.'}
                RequireSdr709Signal $dst.Video 'EchoFG converted output'
            }
            if($case.Id -eq 'V08-RIFE-HDR'){RequireHdr10Signal $dst.Video 'RIFE preserved output'}
        }
        $row.Outputs=$verified.ToArray()
        if($case.Visual){
            Start-Process -FilePath $outputs[0].FullName
            $answer=(Read-Host 'Motion / flash scene / color / audio sync OK? Y/N (Enter = not reviewed)').Trim().ToUpperInvariant()
            $row.Visual=if($answer -eq 'Y'){'PASS'}elseif($answer -eq 'N'){'FAIL'}else{'NOT_RUN'}
        }
        $row.Status=if($row.Visual -in @('PASS','NOT_REQUIRED')){'PASS'}else{$row.Visual}
    }catch{$row.Reason=$_.ToString();Write-Host $row.Reason -ForegroundColor Red}
    finally{
        if(Test-Path -LiteralPath $dir){foreach($name in @('Task.log','Failure.txt','Outputs.json')){$file=Join-Path $dir $name;if(Test-Path -LiteralPath $file){Copy-Item -LiteralPath $file -Destination $dest -Force}}}
        WriteJson (Join-Path $dest 'Result.json') $row
        Write-Host "$($case.Id): $($row.Status)"
    }
}
$oldTemp=$env:TEMP;$oldTmp=$env:TMP;$env:TEMP=$tmp;$env:TMP=$tmp
try{
    VerifyManifest $root (Join-Path $root 'SHA256.txt')
    $app=Join-Path $root 'Candidate'
    $hostProof=Get-Content -LiteralPath (Join-Path $app '_VfrCandidateEvidence\HostIntegration.json') -Raw | ConvertFrom-Json
    $summary.Host=$hostProof
    $null=New-Item -ItemType Directory -Path (Join-Path $report 'Provenance')
    Copy-Item -LiteralPath (Join-Path $root 'SHA256.txt') -Destination (Join-Path $report 'Provenance')
    Copy-Item -LiteralPath (Join-Path $app '_VfrCandidateEvidence') -Destination (Join-Path $report 'Provenance') -Recurse
    $smi=(Get-Command nvidia-smi.exe).Source
    $gpu=@(& $smi --query-gpu=name,driver_version,compute_cap --format=csv,noheader,nounits)
    if($LASTEXITCODE -ne 0 -or $gpu.Count -ne 1){throw 'Expected one NVIDIA GPU.'}
    $summary.GPU=$gpu[0];$rtx=$gpu[0] -match 'RTX 4080';$t600=$gpu[0] -match '\bT600\b'
    if($rtx -eq $t600){throw 'This physical qualification targets RTX 4080 or T600.'}
    $old=AskDir 'Select existing working FGS directory (read only)' $ExistingFGS
    $cfg=@{}
    foreach($line in Get-Content -LiteralPath (NeedFile (Join-Path $old 'FilmGrain_Config.ini'))){
        if($line -match '^([^=]+)=(.*)$'){$cfg[$Matches[1].Trim()]=$Matches[2].Trim()}
    }
    $stable=AskFile 'Official Stable ffmpeg.exe' $(if($cfg['FFMPEG_DIR']){Join-Path $cfg['FFMPEG_DIR'] 'ffmpeg.exe'}else{''})
    $probe=NeedFile (Join-Path ([IO.Path]::GetDirectoryName($stable)) 'ffprobe.exe')
    $special=AskFile 'Existing Special Master/Nightly ffmpeg.exe (rife_gpu)' $cfg['FRUC_FFMPEG_PATH']
    $grav=AskFile 'Existing grav1synth.exe' $cfg['GRAV1SYNTH']
    RunTool $stable @('-version') (Join-Path $report 'StableVersion.txt')
    RunTool $special @('-filters') (Join-Path $report 'SpecialFilters.txt')
    if((Get-Content -LiteralPath (Join-Path $report 'SpecialFilters.txt') -Raw) -notmatch '\brife_gpu\b'){throw 'Special FFmpeg lacks rife_gpu.'}
    $summary.Tools=@{Stable=$stable;StableSHA256=(Hash $stable);ProbeSHA256=(Hash $probe);Special=$special;SpecialSHA256=(Hash $special);GravSHA256=(Hash $grav)}
    # Clone only the manifest-proven files from the accepted runtime. Never
    # modify the original installation or copy its mutable engine cache.
    $worker=Join-Path $app '_RifeWorker'
    $kit=Join-Path $app '_RifeSetup'
    $lock=Get-Content -LiteralPath (Join-Path $kit 'rife-vfr-candidate-lock.json') -Raw | ConvertFrom-Json
    if(!(Test-Path -LiteralPath $worker)){
        $oldWorker=NeedDir (Join-Path $old '_RifeWorker')
        $oldManifest=NeedFile (Join-Path $oldWorker 'InstalledSHA256.txt')
        VerifyManifest $oldWorker $oldManifest
        # All five FGS-owned binaries will be replaced, so a different older
        # worker hash is diagnostic only. The actual candidate installer
        # validates core, models and the architecture-specific TensorRT pins.
        $staged=Join-Path $app ('__FGS_VFR_RUNTIME_'+[guid]::NewGuid().ToString('N'))
        $null=[IO.Directory]::CreateDirectory($staged)
        try{
            foreach($line in Get-Content -LiteralPath $oldManifest){
                $null=$line -match '^([A-Fa-f0-9]{64})  (.+)$';$relative=$Matches[2]
                $from=ManifestPath $oldWorker $relative;$to=ManifestPath $staged $relative
                $null=[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to));Copy-Item -LiteralPath $from -Destination $to
            }
            foreach($p in $lock.workerSHA256.PSObject.Properties){Copy-Item -LiteralPath (Join-Path (Join-Path $kit 'WorkerBinaries') $p.Name) -Destination (Join-Path $staged $p.Name) -Force}
            WriteManifest $staged (Join-Path $staged 'InstalledSHA256.txt')
            [IO.Directory]::Move($staged,$worker)
        }finally{if(Test-Path -LiteralPath $staged){Remove-Item -LiteralPath $staged -Recurse -Force}}
    }
    $env:FGS_RIFE_UI_MODE='VERIFY'
    & (Join-Path $PSHOME 'powershell.exe') -NoProfile -ExecutionPolicy Bypass -File (Join-Path $kit 'Install_RifeRuntimeUI.ps1') | Tee-Object -FilePath (Join-Path $report 'InstallerVerify.txt')
    if($LASTEXITCODE -ne 0){throw 'Candidate runtime installer verification failed.'}
    Copy-Item -LiteralPath (Join-Path $worker 'InstalledSHA256.txt') -Destination $report
    $conf=@(('FFMPEG_DIR='+[IO.Path]::GetDirectoryName($stable)),'FRUC_FFMPEG_SAME_AS_MAIN=false',('FRUC_FFMPEG_PATH='+$special),('GRAV1SYNTH='+$grav),'HDR_POLICY=AUTO','TEMP_MODE=CUSTOM',('TEMP_CUSTOM_DIR='+$tmp),'OUTPUT_MODE=CUSTOM',('OUTPUT_CUSTOM_DIR='+(Join-Path $work 'UIOutput')),'SETUP_VERSION=2')
    [IO.File]::WriteAllLines((Join-Path $app 'FilmGrain_Config.ini'),[string[]]$conf,[Text.UTF8Encoding]::new($false))
    $fixtureDir=Join-Path $work 'Fixtures';$null=[IO.Directory]::CreateDirectory($fixtureDir)
    $hdr=Fixture (Join-Path $fixtureDir 'PQ VFR.mkv') 'HDR'
    if($HdrOnly){
        $plan=@(
            (Case 'V07-ECHO-HDR-SDR' 'ECHOFG' 'H264' @($hdr) '60/1' @{FG_HDR_POLICY='SDR'} -Visual)
            (Case 'V08-RIFE-HDR' 'RIFE' 'HEVC' @($hdr) '60/1' @{FG_HDR_POLICY='PRESERVE'} -expectClock pts -Visual)
        )
    }else{
    $fr60=AskFile 'Original Fractal Zoomer 60 FPS VFR recording' $Fractal60
    $fr30=if($rtx){AskFile 'Original Fractal Zoomer 30 FPS recording' $Fractal30}else{''}
    $irregular=Fixture (Join-Path $fixtureDir 'VFR & ( ) ^ % ! offset.mkv') 'VFR'
    $cfr=Fixture (Join-Path $fixtureDir 'CFR offset.mkv') 'CFR'
    $plan=@(
        (Case 'V01-RIFE-VFR' 'RIFE' 'HEVC' @($irregular) '60/1' -expectClock pts)
        (Case 'V02-ECHO-VFR' 'ECHOFG' 'HEVC' @($irregular) '60/1')
        (Case 'V03-RIFE-FRACTAL60' 'RIFE' 'HEVC' @($fr60) '60/1' -depends 'V01-RIFE-VFR' -Visual -expectClock pts)
        (Case 'V04-ECHO-FRACTAL60' 'ECHOFG' 'HEVC' @($fr60) '60/1' -depends 'V02-ECHO-VFR' -Visual)
        (Case 'V05-RIFE-CFR' 'RIFE' 'HEVC' @($cfr) '60/1' -depends 'V01-RIFE-VFR' -expectClock cfr)
        (Case 'V06-RIFE-FILTERED' 'RIFE' 'HEVC' @($irregular) '60000/1001' @{FG_RESIZE_MODE='720';FG_RESIZE_ALGORITHM='LANCZOS'} -depends 'V01-RIFE-VFR')
        (Case 'V07-ECHO-HDR-SDR' 'ECHOFG' 'H264' @($hdr) '60/1' @{FG_HDR_POLICY='SDR'} -depends 'V02-ECHO-VFR' -Visual)
        (Case 'V08-RIFE-HDR' 'RIFE' 'HEVC' @($hdr) '60/1' @{FG_HDR_POLICY='PRESERVE'} -depends 'V01-RIFE-VFR' -expectClock pts -Visual)
    )
    if($rtx){
        $av1=Fixture (Join-Path $fixtureDir 'AV1 VFR.mkv') 'AV1'
        $plan+=@(
            (Case 'V09-RIFE-AV1' 'RIFE' 'AV1' @($av1) '60/1' -depends 'V01-RIFE-VFR' -expectClock pts)
            (Case 'V10-ECHO-AV1' 'ECHOFG' 'AV1' @($irregular) '60/1' -depends 'V02-ECHO-VFR')
            (Case 'V11-RIFE-FRACTAL30' 'RIFE' 'HEVC' @($fr30) '60/1' -depends 'V01-RIFE-VFR')
            (Case 'V12-ECHO-FRACTAL30' 'ECHOFG' 'HEVC' @($fr30) '60/1' -depends 'V02-ECHO-VFR')
            (Case 'V13-RIFE-PREVIEW' 'RIFE' 'HEVC' @($fr60) '60/1' -depends 'V03-RIFE-FRACTAL60' -Preview)
            (Case 'V14-ECHO-PREVIEW' 'ECHOFG' 'HEVC' @($fr60) '60/1' -depends 'V04-ECHO-FRACTAL60' -Preview)
            (Case 'V15-RIFE-QUEUE' 'RIFE' 'HEVC' @($irregular,$cfr) '60/1' -depends 'V01-RIFE-VFR' -Queue)
            (Case 'V16-ECHO-QUEUE' 'ECHOFG' 'HEVC' @($irregular,$cfr) '60/1' -depends 'V02-ECHO-VFR' -Queue)
        )
    }
    }
    WriteJson (Join-Path $report 'Matrix.json') $plan
    foreach($case in $plan){RunCase $case}
    foreach($entry in $summary.Sources.Values){if((Hash $entry.Path) -ne $entry.SHA256){throw "Source changed: $($entry.Path)"}}
    if(!$HdrOnly){foreach($name in @('FilmGrain_Studio.exe','FilmGrain_Studio_Compact.exe')){
        $exe=Join-Path $app $name
        $launch=[Diagnostics.ProcessStartInfo]::new($exe,('--interpolation=rife "'+$fr60+'"'))
        $launch.WorkingDirectory=$app;$launch.UseShellExecute=$false
        Write-Host "UI $name : check source and interpolation target, preview/queue controls, no white flash. Close without overwriting any source."
        $proc=[Diagnostics.Process]::Start($launch);$proc.WaitForExit();$proc.Dispose()
        $answer=(Read-Host 'UI OK? Y/N (Enter = not reviewed)').Trim().ToUpperInvariant()
        $summary.UI[$name]=if($answer -eq 'Y'){'PASS'}elseif($answer -eq 'N'){'FAIL'}else{'NOT_RUN'}
    }}
    if($rows.Count -eq $plan.Count -and @($rows | Where-Object {$_.Status -ne 'PASS'}).Count -eq 0 -and @($summary.UI.Values | Where-Object {$_ -ne 'PASS'}).Count -eq 0){$summary.Status='REVIEWED_CASES_PASS'}
}catch{$summary.Error=$_.ToString();Write-Host $summary.Error -ForegroundColor Red}
finally{
    $summary.Cases=$rows.ToArray();WriteJson (Join-Path $report 'Summary.json') $summary
    $name='Report_VFR_'+(Get-Date -Format 'yyyyMMdd-HHmmss')+'_'+[guid]::NewGuid().ToString('N').Substring(0,6)
    $partial=Join-Path $root ($name+'.partial.zip');$zip=Join-Path $root ($name+'.zip')
    [IO.Compression.ZipFile]::CreateFromDirectory($report,$partial)
    $z=[IO.Compression.ZipFile]::OpenRead($partial)
    try{
        foreach($entry in $z.Entries){
            if(!$entry.Name){continue}
            $file=ManifestPath $report $entry.FullName;$stream=$entry.Open();$sha=[Security.Cryptography.SHA256]::Create()
            try{$digest=[BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','')}finally{$sha.Dispose();$stream.Dispose()}
            if($digest -ine (Hash $file)){throw "Report entry digest mismatch: $($entry.FullName)"}
        }
        if($null -eq $z.GetEntry('Summary.json')){throw 'Report summary missing.'}
    }finally{$z.Dispose()}
    [IO.File]::Move($partial,$zip);$env:TEMP=$oldTemp;$env:TMP=$oldTmp
    Write-Host "Report: $zip" -ForegroundColor Cyan
    Write-Host "Status: $($summary.Status)"
    Start-Process -FilePath explorer.exe -ArgumentList ('"'+$root+'"')
}
if($summary.Status -ne 'REVIEWED_CASES_PASS'){exit 2}
