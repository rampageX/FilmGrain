param([string]$Exe,[string]$FixtureRoot,[string]$Ffmpeg,[string]$Special,[string]$Root,[switch]$CpuSmoke,[switch]$Retest)
$ErrorActionPreference='Stop'
Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'MediaCompatibilityAudit.cs')))
[void][IO.Directory]::CreateDirectory($Root)
$ffprobe=Join-Path (Split-Path -Parent $Ffmpeg) 'ffprobe.exe'
$cases=@(
    @{id='P1_HEVC_SDR10';f='sdr10';c='HEVC';h=$true;hdr='AUTO';r='OFF';expect='resident'},
    @{id='P2_HEVC_PQ4K';f='pq4k';c='HEVC';h=$true;hdr='SDR';r='OFF';expect='resident'},
    @{id='P2_AV1_PQ4K';f='pq4k';c='AV1';h=$true;hdr='SDR';r='OFF';expect='resident'},
    @{id='P2_HEVC_PQ4K_resize';f='pq4k';c='HEVC';h=$true;hdr='SDR';r='1080';expect='fused'},
    @{id='P2_HEVC_HLG';f='hlg10';c='HEVC';h=$true;hdr='SDR';r='OFF';expect='resident'},
    @{id='P1_AV1_SDR10';f='sdr10';c='AV1';h=$true;hdr='AUTO';r='OFF';expect='resident'},
    @{id='P1_HEVC_SDR8';f='sdr8';c='HEVC';h=$true;hdr='AUTO';r='OFF';expect='resident'},
    @{id='P1_H264_SDR8';f='sdr8';c='H264';h=$true;hdr='AUTO';r='OFF';expect='resident'},
    @{id='P2_AV1_PQ4K_software_decode';f='pq4k';c='AV1';h=$false;hdr='SDR';r='OFF';expect='tail'}
)
if($Retest -and -not $CpuSmoke){
    $ids=@('P1_HEVC_SDR10','P2_HEVC_PQ4K','P2_HEVC_HLG','P2_HEVC_PQ4K_resize','P1_H264_SDR8','P2_AV1_PQ4K')
    $cases=@($cases | Where-Object {$_.id -in $ids})
}
if($CpuSmoke){$cases=@(@{id='CPU_CONTROL';f='sdr8';c='X264';h=$false;hdr='AUTO';r='OFF';expect='none'})}
$rows=New-Object 'System.Collections.Generic.List[object]'
function Probe([string]$file,[string]$out){
    $old=$ErrorActionPreference
    try{
        $ErrorActionPreference='Continue'
        $raw=(& $ffprobe -v error -show_streams -show_frames -show_chapters -of json $file 2> ($out+'.stderr') | Out-String)
        $exit=$LASTEXITCODE
    }finally{$ErrorActionPreference=$old}
    [IO.File]::WriteAllText(($out+'.json'),$raw)
    if($exit -ne 0){throw "ffprobe exit=$exit"}
    $raw | ConvertFrom-Json
}
foreach($case in $cases){
    $dir=Join-Path $Root $case.id
    [void][IO.Directory]::CreateDirectory($dir)
    $src=Join-Path $dir ($case.f+'.mkv')
    Copy-Item -LiteralPath (Join-Path $FixtureRoot ($case.f+'.mkv')) -Destination $src
    $hash=(Get-FileHash -LiteralPath $src -Algorithm SHA256).Hash
    $log=Join-Path $dir 'production.log'
    Write-Host ('Running '+$case.id)
    [MediaCompatibilityAudit]::RunZeroCopyLogged($Exe,$dir,$src,$Ffmpeg,$Special,$case.c,[bool]$case.h,$case.hdr,$case.r,$log,[bool]$CpuSmoke)
    $text=[IO.File]::ReadAllText($log)
    $result=[regex]::Match($text,'(?m)^RESULT=(-?\d+)\|([^|]+)\|')
    $path=[regex]::Match($text,'(?m)^OUTPUT=([^\r\n]+)').Groups[1].Value
    $elapsed=[regex]::Match($text,'(?m)^ELAPSED_SECONDS=([0-9.]+)').Groups[1].Value
    $row=[ordered]@{id=$case.id;expected=$case.expect;status='FAIL';exit=$null;elapsed=$elapsed;
        source_sha256=$hash;source_unchanged=((Get-FileHash -LiteralPath $src -Algorithm SHA256).Hash -eq $hash);
        active=($text -match '\[GPU Zero-Copy II\] active;');resident_source=($text -match 'source=NVDEC CUDA');
        encoder_speed='';encoder_fps=$null;encoder_seconds=$null;resident_encoder=($text -match 'encoder=CUDA');fused=($text -match 'fused Vulkan boundaries=[1-9]');
        actual_cuda=($text -match '-hwaccel\s+cuda');output=$path;digest=@();frames=@();video=$null;audio=@()}
    if($text -match '(?m)^NOT_RUN='){$row.status='NOT_RUN'}
    elseif($text -match '(?m)^HARNESS_ERROR='){$row.status='HARNESS_ERROR'}
    elseif($result.Success){
        $row.exit=[int]$result.Groups[1].Value
        if($row.exit -eq 0 -and $row.source_unchanged -and (Test-Path -LiteralPath $path -PathType Leaf)){
            try{
                $row.output_sha256=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
                $media=Probe $path (Join-Path $dir 'output')
                $row.video=@($media.streams | Where-Object {$_.codec_type -eq 'video'} | Select-Object codec_name,width,height,pix_fmt,color_range,color_space,color_transfer,color_primaries,sample_aspect_ratio,avg_frame_rate)
                $row.audio=@($media.streams | Where-Object {$_.codec_type -eq 'audio'} | Select-Object codec_name,start_time,duration,sample_rate,channels)
                $row.frames=@($media.frames | Where-Object {$_.media_type -eq 'video'} | ForEach-Object {$_.best_effort_timestamp_time})
                if($row.video.Count -ne 1 -or $row.frames.Count -lt 1){throw 'Output video/frame evidence missing'}
                if(-not $CpuSmoke){
                    $m=[regex]::Matches($text,'(?m)^\[Process\] args=([^\r\n]+)\r?\n(?:[^\r\n]*\r?\n)*?^starting: ([^\r\n]+)')
                    $encode=$null
                    foreach($match in $m){if($match.Groups[1].Value -match '(hevc|av1|h264)_nvenc' -and $match.Groups[1].Value -match '\[vout\]'){$encode=$match;break}}
                    if($null -eq $encode){throw 'Actual encoder graph not found'}
                    $end=$encode.Index+$encode.Length
                    $part=$text.Substring($end)
                    $next=$part.IndexOf('[Process] args=')
                    if($next -ge 0){$part=$part.Substring(0,$next)}
                    $speeds=[regex]::Matches($part,'(?m)(?:^|\s)speed=\s*([0-9.]+)x')
                    if($speeds.Count -gt 0){$row.encoder_speed=$speeds[$speeds.Count-1].Groups[1].Value}
                    $final=[regex]::Matches($part,'(?m)^frame=\s*(\d+)\s+fps=[^\r\n]*?Lsize=[^\r\n]*?elapsed=(\d+):(\d+):([0-9.]+)')
                    if($final.Count -gt 0){
                        $finish=$final[$final.Count-1]
                        $seconds=3600*[int]$finish.Groups[2].Value+60*[int]$finish.Groups[3].Value+[double]::Parse($finish.Groups[4].Value,[Globalization.CultureInfo]::InvariantCulture)
                        if($seconds -gt 0){$row.encoder_seconds=$seconds;$row.encoder_fps=[Math]::Round(([int]$finish.Groups[1].Value/$seconds),2)}
                    }
                    $digest=Join-Path $dir 'graph.framemd5'
                    [MediaCompatibilityAudit]::ZeroCopyGraphDigest($Exe,$encode.Groups[2].Value,$encode.Groups[1].Value,$digest,(Join-Path $dir 'graph.log'))
                    $row.digest=@(Get-Content -LiteralPath $digest | Where-Object {$_ -and -not $_.StartsWith('#')} | ForEach-Object {($_ -split ',')[-1].Trim()})
                    if($row.digest.Count -lt 12){throw 'Incomplete canonical plane hashes'}
                }
                $row.status='OBSERVED'
            }catch{$row.status='PROBE_ERROR';$row.error=$_.ToString()}
        }
    }
    $rows.Add([pscustomobject]$row)
    ConvertTo-Json -InputObject ($rows.ToArray()) -Depth 12 | Set-Content -LiteralPath (Join-Path $Root 'cases.json') -Encoding UTF8
    Write-Host ($case.id+': '+$row.status+'; '+$row.elapsed+' s; active='+$row.active)
}
if($CpuSmoke -and ($rows.Count -ne 1 -or $rows[0].status -ne 'OBSERVED')){throw 'CPU smoke failure'}
