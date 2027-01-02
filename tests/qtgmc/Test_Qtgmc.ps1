param([Parameter(Mandatory=$true)][string]$Exe,
      [Parameter(Mandatory=$true)][string]$Root,
      [Parameter(Mandatory=$true)][string]$FFmpeg,
      [Parameter(Mandatory=$true)][string]$Qtgmc)
$ErrorActionPreference='Stop'
Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\media_compatibility\MediaCompatibilityAudit.cs')))
$ffprobe=Join-Path (Split-Path -Parent $FFmpeg) 'ffprobe.exe'
$cases=@(
    @{Name='PAL_TFF_50'; Mode='interleave_top'; Top='1'; Method='QTGMC_SLOWER_2X'; Parity='AUTO'; Count=200; FPS='50/1'},
    @{Name='PAL_BFF_25'; Mode='interleave_bottom'; Top='0'; Method='QTGMC_FASTER_1X'; Parity='BFF'; Count=100; FPS='25/1'}
)
foreach($case in $cases) {
    $dir=Join-Path $Root $case.Name
    $runtime=Join-Path $dir '_QTGMC'
    [void](New-Item -ItemType Directory -Path $runtime -Force)
    Copy-Item -LiteralPath $Qtgmc -Destination (Join-Path $runtime 'qtgmc.exe')
    $src=Join-Path $dir 'PAL & ( ) ^ % ! 中文.mkv'
    & $FFmpeg -hide_banner -loglevel error -y -f lavfi -i 'testsrc2=size=704x576:rate=50:duration=4' -f lavfi -i 'sine=frequency=440:sample_rate=48000:duration=4' -vf ('tinterlace=mode='+$case.Mode+',setsar=12/11') -c:v mpeg2video -flags +ildct+ilme -pix_fmt yuv420p -colorspace bt470bg -color_primaries bt470bg -color_trc bt470bg -c:a ac3 -b:a 192k $src
    if($LASTEXITCODE -ne 0){throw 'Fixture generation failed'}
    $out=[MediaCompatibilityAudit]::RunQtgmc($Exe,$dir,$src,$FFmpeg,$case.Method,$case.Parity,$false,$false)
    $probe=(& $ffprobe -v error -count_frames -show_streams -show_format -of json $out | Out-String | ConvertFrom-Json)
    if($LASTEXITCODE -ne 0){throw 'Output probe failed'}
    $video=@($probe.streams | Where-Object {$_.codec_type -eq 'video'})[0]
    if([int]$video.nb_read_frames -ne $case.Count -or $video.avg_frame_rate -ne $case.FPS -or $video.field_order -ne 'progressive'){throw ('Frame count / cadence / field order failed: '+($video | ConvertTo-Json -Compress))}
    if($video.sample_aspect_ratio -ne '12:11' -or $video.color_space -ne 'bt470bg'){throw ('SAR or source color tag mismatch: '+($video | ConvertTo-Json -Compress))}
    $srcHash=(& $FFmpeg -v error -i $src -map 0:a:0 -c copy -f hash -hash sha256 - | Out-String).Trim()
    if($LASTEXITCODE -ne 0){throw 'Source audio hash failed'}
    $outHash=(& $FFmpeg -v error -i $out -map 0:a:0 -c copy -f hash -hash sha256 - | Out-String).Trim()
    if($LASTEXITCODE -ne 0 -or $srcHash -ne $outHash){throw 'AC-3 copy hash mismatch'}
    Write-Host ('PASS '+$case.Name+' frames='+$video.nb_read_frames+' hash='+$outHash)
}

foreach($phase in @('preview','cancel')) {
    $dir=Join-Path $Root $phase
    $runtime=Join-Path $dir '_QTGMC'
    [void](New-Item -ItemType Directory -Path $runtime -Force)
    Copy-Item -LiteralPath $Qtgmc -Destination (Join-Path $runtime 'qtgmc.exe')
    $src=Join-Path $dir 'PAL preview & ( ) ^ % ! 中文.mkv'
    & $FFmpeg -hide_banner -loglevel error -y -f lavfi -i 'testsrc2=size=704x576:rate=50:duration=8' -f lavfi -i 'sine=frequency=440:sample_rate=48000:duration=8' -vf 'tinterlace=mode=interleave_top,setsar=12/11' -c:v mpeg2video -flags +ildct+ilme -g 12 -bf 0 -pix_fmt yuv420p -c:a ac3 -b:a 192k $src
    if($LASTEXITCODE -ne 0){throw 'Preview/cancel fixture generation failed'}
    if($phase -eq 'cancel'){
        [MediaCompatibilityAudit]::CancelQtgmc($Exe,$dir,$src,$FFmpeg)
    } else {
        $out=[MediaCompatibilityAudit]::RunQtgmc($Exe,$dir,$src,$FFmpeg,'QTGMC_FASTER_2X','AUTO',$true,$false)
        $probe=(& $ffprobe -v error -count_frames -show_streams -show_format -of json $out | Out-String | ConvertFrom-Json)
        if($LASTEXITCODE -ne 0){throw 'Preview output probe failed'}
        $video=@($probe.streams | Where-Object {$_.codec_type -eq 'video'})[0]
        $audio=@($probe.streams | Where-Object {$_.codec_type -eq 'audio'})[0]
        if($video.avg_frame_rate -ne '50/1' -or [int]$video.nb_read_frames -lt 50 -or [int]$video.nb_read_frames -gt 160 -or $audio.codec_name -ne 'ac3'){throw 'Preview rate/duration/audio mismatch'}
        if([Math]::Abs([double]$video.start_time-[double]$audio.start_time) -gt 0.08){throw 'Preview A/V offset mismatch'}
        Write-Host ('PASS nonzero preview frames='+$video.nb_read_frames+' fps='+$video.avg_frame_rate)
    }
}

$dir=Join-Path $Root 'P10_BFF'
$runtime=Join-Path $dir '_QTGMC'
[void](New-Item -ItemType Directory -Path $runtime -Force)
Copy-Item -LiteralPath $Qtgmc -Destination (Join-Path $runtime 'qtgmc.exe')
$src=Join-Path $dir 'p10 bff.mkv'
& $FFmpeg -hide_banner -loglevel error -y -copyts -itsoffset 0.12 -f lavfi -i 'testsrc2=size=704x576:rate=50:duration=4' -f lavfi -i 'sine=frequency=440:sample_rate=48000:duration=4' -vf 'tinterlace=mode=interleave_bottom,format=yuv422p10le,setsar=12/11' -c:v ffv1 -c:a ac3 $src
if($LASTEXITCODE -ne 0){throw 'P10 fixture generation failed'}
$out=[MediaCompatibilityAudit]::RunQtgmc($Exe,$dir,$src,$FFmpeg,'QTGMC_FASTER_2X','BFF',$false,$true)
$probe=(& $ffprobe -v error -count_frames -show_streams -of json $out | Out-String | ConvertFrom-Json)
if($LASTEXITCODE -ne 0){throw 'P10 output probe failed'}
$video=@($probe.streams | Where-Object {$_.codec_type -eq 'video'})[0]
$audio=@($probe.streams | Where-Object {$_.codec_type -eq 'audio'})[0]
$delay=[double]$video.start_time-[double]$audio.start_time
if($video.pix_fmt -ne 'yuv420p10le' -or $video.avg_frame_rate -ne '50/1' -or [int]$video.nb_read_frames -ne 200 -or $video.sample_aspect_ratio -ne '12:11' -or [Math]::Abs($delay-0.125) -gt 0.025){throw ('P10 output/clock mismatch: '+($video | ConvertTo-Json -Compress))}
Write-Host ('PASS P10 BFF 4:2:2 input -> 4:2:0 Main10 output; A/V delay='+$delay)
