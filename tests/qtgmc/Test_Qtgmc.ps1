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
    $src=Join-Path $dir 'PAL & ( ) ^ % ! source.mkv'
    & $FFmpeg -hide_banner -loglevel error -y -f lavfi -i 'testsrc2=size=704x576:rate=50:duration=4' -f lavfi -i 'sine=frequency=440:sample_rate=48000:duration=4' -vf ('tinterlace=mode='+$case.Mode+',setsar=12/11') -c:v mpeg2video -flags +ildct+ilme -top $case.Top -pix_fmt yuv420p -colorspace bt470bg -color_primaries bt470bg -color_trc gamma28 -c:a ac3 -b:a 192k $src
    if($LASTEXITCODE -ne 0){throw 'Fixture generation failed'}
    $out=[MediaCompatibilityAudit]::RunQtgmc($Exe,$dir,$src,$FFmpeg,$case.Method,$case.Parity,$false)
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
