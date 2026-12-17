param([Parameter(Mandatory=$true)][string]$Exe,[Parameter(Mandatory=$true)][string]$FixtureRoot,
    [Parameter(Mandatory=$true)][string]$Ffmpeg,[Parameter(Mandatory=$true)][string]$Root,
    [switch]$CpuSmoke)
$ErrorActionPreference='Stop'
Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'MediaCompatibilityAudit.cs')))
$ffprobe=Join-Path (Split-Path -Parent $Ffmpeg) 'ffprobe.exe'
[void][IO.Directory]::CreateDirectory($Root)
function Probe-Media([string]$file,[string]$name) {
    $argsMedia=@('-v','error','-show_streams','-show_chapters','-show_format','-show_data_hash','sha256','-of','json',$file)
    $old=$ErrorActionPreference
    try {
        $ErrorActionPreference='Continue'
        $raw=(& $ffprobe @argsMedia 2> ($name+'.stderr.txt') | Out-String)
        $exit=$LASTEXITCODE
    } finally {$ErrorActionPreference=$old}
    [IO.File]::WriteAllText($name+'.json',$raw)
    if($exit -ne 0){throw "ffprobe exit=$exit ($file)"}
    $raw | ConvertFrom-Json
}
function Probe-Video([string]$file,[string]$name) {
    $argsVideo=@('-v','error','-select_streams','v:0','-show_frames','-show_packets','-show_data_hash','sha256','-of','json',$file)
    $old=$ErrorActionPreference
    try {
        $ErrorActionPreference='Continue'
        $raw=(& $ffprobe @argsVideo 2> ($name+'.stderr.txt') | Out-String)
        $exit=$LASTEXITCODE
    } finally {$ErrorActionPreference=$old}
    [IO.File]::WriteAllText($name+'.json',$raw)
    if($exit -ne 0){throw "ffprobe exit=$exit ($file)"}
    $raw | ConvertFrom-Json
}
function Probe-Cover([string]$file,[string]$name) {
    $old=$ErrorActionPreference
    try {
        $ErrorActionPreference='Continue'
        $raw=(& $ffprobe -v error -select_streams v:1 -show_packets -show_data_hash sha256 -of json $file 2> ($name+'.stderr.txt') | Out-String)
        $exit=$LASTEXITCODE
    } finally {$ErrorActionPreference=$old}
    [IO.File]::WriteAllText($name+'.json',$raw)
    if($exit -ne 0){throw "Cover packet probe exit=$exit"}
    $result=ConvertFrom-Json -InputObject $raw
    foreach($packet in $result.packets){if($packet.data_hash){$packet.data_hash}}
}
$cases=New-Object 'System.Collections.Generic.List[object]'
if($CpuSmoke){
    foreach($name in @('normal.mp4','normal_hevc.mp4','normal_vfr.mp4')){
        $cases.Add([pscustomobject]@{codec='X264';name=$name;decode=$false})
    }
} else {
    # Only the newly affected cover and ordinary direct controls. Prior NAL,
    # bad-clock and stress evidence is retained; no repeated GPU matrix.
    foreach($codec in @('H264','HEVC','AV1')){
        foreach($decode in @($false,$true)){
            foreach($name in @('normal.mp4','cover_png.mp4','cover_jpg.mp4')){
                $cases.Add([pscustomobject]@{codec=$codec;name=$name;decode=$decode})
            }
            if($codec -ne 'AV1'){
                $cases.Add([pscustomobject]@{codec=$codec;name='cover_vfr_png.mp4';decode=$decode})
            }
        }
    }
}
$rows=New-Object 'System.Collections.Generic.List[object]'
foreach($c in $cases){
    $dec=if($c.decode){'hardware'}else{'software'}
    $id=$c.codec+'_'+$dec+'_'+[IO.Path]::GetFileNameWithoutExtension($c.name)
    $caseDir=Join-Path $Root $id
    [void][IO.Directory]::CreateDirectory($caseDir)
    $src=Join-Path $caseDir $c.name
    Copy-Item -LiteralPath (Join-Path $FixtureRoot $c.name) -Destination $src
    $sha=(Get-FileHash -LiteralPath $src -Algorithm SHA256).Hash
    $log=Join-Path $caseDir 'production.log'
    $container=if($c.name.EndsWith('.mkv')){'MKV'}else{'MP4'}
    Write-Host "Running $id"
    [MediaCompatibilityAudit]::RunGpuLogged($Exe,$caseDir,$src,$Ffmpeg,$container,$c.codec,[bool]$c.decode,$log,[bool]$CpuSmoke)
    $text=[IO.File]::ReadAllText($log)
    $result=[regex]::Match($text,'(?m)^RESULT=(-?\d+)\|([^|]+)\|')
    $warning=[regex]::Match($text,'(?m)^WARNING=([^\r\n]+)')
    $outMatch=[regex]::Match($text,'(?m)^OUTPUT=([^\r\n]+)')
    $row=[ordered]@{id=$id;codec=$c.codec;fixture=$c.name;request_hardware=[bool]$c.decode;
        status='OBSERVED';result=$null;warning=$warning.Groups[1].Value;actual_cuda=($text -match '(?m)^.*effective=FFmpeg/cuda verified=first-frame' -and $text -match '-hwaccel\s+cuda');
        nal=($text -match 'Invalid NAL unit size|Error splitting the input into NAL units');
        encoder_time_bases=@([regex]::Matches($text,'(?m)encoder <- type:video[^\r\n]*?time_base:(\d+/\d+)') | ForEach-Object {$_.Groups[1].Value} | Sort-Object -Unique);
        decoder_surfaces=($text -match 'No decoder surfaces left');dts_diagnostic=($text -match 'Non-monotonic DTS|non monotonically increasing dts');
        source_sha256=$sha;source_unchanged=((Get-FileHash -LiteralPath $src -Algorithm SHA256).Hash -eq $sha);
        frames=$null;source_frames=$null;source_pts=@();source_cover_hashes=@();cover_hashes=@();output_pts=@();output_dts=@();video=@();covers=@();chapters=@();audio=@();encoder_args=@();output_exists=$false}
    if($text -match '(?m)^NOT_RUN='){$row.status='NOT_RUN'}
    elseif($text -match '(?m)^HARNESS_ERROR=' -or -not $result.Success){$row.status='HARNESS_ERROR';$row.harness_error=([regex]::Match($text,'(?m)^HARNESS_ERROR=([^\r\n]+)').Groups[1].Value);if(-not $row.harness_error){$row.harness_error='No result record; inspect production.log'}}
    else{$row.result=[int]$result.Groups[1].Value}
    if(-not $row.source_unchanged){$row.status='SOURCE_CHANGED'}
    $row.encoder_args=@([regex]::Matches($text,'(?m)^\[Process\] args=([^\r\n]+)') | ForEach-Object {$_.Groups[1].Value})
    if($row.status -eq 'OBSERVED'){
        try {
            $inputVideo=Probe-Video $src (Join-Path $caseDir 'source.video')
            $inputFrames=@($inputVideo.frames)
            if($inputVideo.PSObject.Properties['packets_and_frames']){$inputFrames=@($inputVideo.packets_and_frames | Where-Object {$_.type -eq 'frame'})}
            $row.source_frames=$inputFrames.Count
            $row.source_pts=@($inputFrames | ForEach-Object {$_.pts_time})
            if($c.name.StartsWith('cover_')){$row.source_cover_hashes=@(Probe-Cover $src (Join-Path $caseDir 'source.cover'))}
            if($outMatch.Success -and (Test-Path -LiteralPath $outMatch.Groups[1].Value -PathType Leaf)){
                $out=$outMatch.Groups[1].Value
                $rootFull=[IO.Path]::GetFullPath($caseDir).TrimEnd('\')+'\'
                if(-not [IO.Path]::GetFullPath($out).StartsWith($rootFull,[StringComparison]::OrdinalIgnoreCase)){throw 'Output path escaped case'}
                $row.output_exists=$true
                $media=Probe-Media $out (Join-Path $caseDir 'output.media')
                $clock=Probe-Video $out (Join-Path $caseDir 'output.video')
                $frames=@($clock.frames);$packets=@($clock.packets)
                if($clock.PSObject.Properties['packets_and_frames']){
                    $frames=@($clock.packets_and_frames | Where-Object {$_.type -eq 'frame'})
                    $packets=@($clock.packets_and_frames | Where-Object {$_.type -eq 'packet'})
                }
                $row.frames=$frames.Count
                $row.output_pts=@($frames | ForEach-Object {$_.pts_time})
                $row.output_dts=@($packets | ForEach-Object {$_.dts_time})
                $row.video=@($media.streams | Where-Object {$_.codec_type -eq 'video' -and $_.disposition.attached_pic -ne 1} | Select-Object codec_name,width,height,pix_fmt,profile,has_b_frames,start_time,duration,avg_frame_rate,color_range,color_space,color_transfer,color_primaries)
                $row.covers=@($media.streams | Where-Object {$_.disposition.attached_pic -eq 1} | Select-Object codec_name,codec_type,disposition)
                if($c.name.StartsWith('cover_') -and $row.covers.Count -eq 1){$row.cover_hashes=@(Probe-Cover $out (Join-Path $caseDir 'output.cover'))}
                $row.chapters=@($media.chapters | Select-Object start_time,end_time,tags)
                $row.audio=@($media.streams | Where-Object {$_.codec_type -eq 'audio'} | Select-Object codec_name,start_time,duration)
            }
        } catch {$row.status='PROBE_ERROR';$row.probe_error=$_.ToString()}
    }
    $rows.Add([pscustomobject]$row)
    ConvertTo-Json -InputObject ($rows.ToArray()) -Depth 15 | Set-Content -LiteralPath (Join-Path $Root 'cases.json') -Encoding UTF8
    Write-Host ("{0}: {1}; exit={2}; frames={3}; CUDA={4}" -f $id,$row.status,$row.result,$row.frames,$row.actual_cuda)
    if($row.status -eq 'HARNESS_ERROR'){Write-Warning $row.harness_error}
}
if($CpuSmoke){
    if($rows.Count -ne 3){throw 'Expected three smoke cases'}
    foreach($r in $rows){
        $expected=if($r.fixture -eq 'normal_vfr.mp4'){70}else{150}
        if($r.status -ne 'OBSERVED' -or $r.result -ne 0 -or $r.frames -ne $expected -or -not $r.source_unchanged){throw ("CPU-only test-harness smoke failed: "+$r.id)}
    }
    [MediaCompatibilityAudit]::CoverPlanSmoke($Exe,(Join-Path $Root 'cover-plan-smoke'),$FixtureRoot,$Ffmpeg)
    [MediaCompatibilityAudit]::HardwareSmoke($Exe,(Join-Path $Root 'detector-smoke'),$Ffmpeg)
    Write-Host 'CPU_SMOKE_PASS (not GPU evidence)'
}
