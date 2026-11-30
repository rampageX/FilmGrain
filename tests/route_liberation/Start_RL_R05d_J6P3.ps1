$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$here=$PSScriptRoot
$python='D:\msys64\ucrt64\bin\python.exe'
if(-not (Test-Path -LiteralPath $python -PathType Leaf)){
    $cmd=Get-Command python.exe -ErrorAction SilentlyContinue
    if(-not $cmd){throw 'Python not found; no installation attempted.'}
    $python=$cmd.Source
}
function Locate-File([string]$Default,[string]$Title,[string]$Filter,[string]$Initial){
    if($Default -and (Test-Path -LiteralPath $Default -PathType Leaf)){return $Default}
    $d=New-Object System.Windows.Forms.OpenFileDialog
    try{
        $d.Title=$Title;$d.Filter=$Filter
        if(Test-Path -LiteralPath $Initial -PathType Container){$d.InitialDirectory=$Initial}
        if($d.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK){throw 'Asset selection cancelled'}
        return $d.FileName
    }finally{$d.Dispose()}
}
$candidate=Join-Path $here 'FilmGrain_Studio_RL_R05d_J6P3.exe'
$proof=Join-Path $here 'RL_R05d_CI_PROOF.txt'
$expected=(Get-Content -LiteralPath $proof | Where-Object {$_ -like 'ExecutableSHA256=*'}) -replace '^ExecutableSHA256=',''
if(-not $expected -or (Get-FileHash -LiteralPath $candidate -Algorithm SHA256).Hash -ne $expected){throw 'Candidate SHA256 mismatch'}
$ffmpeg=Locate-File 'E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe' 'Select Stable FFmpeg' 'FFmpeg|ffmpeg.exe' 'E:\EnCoder\FFMpeg\x64\bin'
$benchmark='H:\Tester & ( ) ^ % ! -=\Benchmark'
if(-not (Test-Path -LiteralPath $benchmark -PathType Container)){$benchmark='H:\Tester\Benchmark'}
$probe=Join-Path (Split-Path -Parent $ffmpeg) 'ffprobe.exe'
if(-not (Test-Path -LiteralPath $probe -PathType Leaf)){throw 'Matching ffprobe.exe not found'}
function Test-HlgAsset([string]$Path){
    if(-not (Test-Path -LiteralPath $Path -PathType Leaf)){return $false}
    try{
        $raw=& $probe -v error -select_streams v:0 -show_entries 'stream=width,height,color_range,color_space,color_transfer,color_primaries,field_order,avg_frame_rate:format=duration' -of json $Path
        if($LASTEXITCODE -ne 0){return $false}
        $info=($raw -join "`n") | ConvertFrom-Json
        if(-not $info.streams){return $false}
        $v=$info.streams[0]
        return ($v.width -eq 1920 -and $v.height -eq 1080 -and $v.color_range -eq 'tv' -and $v.color_space -eq 'bt2020nc' -and $v.color_transfer -eq 'arib-std-b67' -and $v.color_primaries -eq 'bt2020' -and $v.field_order -in @('progressive','unknown',$null) -and $v.avg_frame_rate -eq '50/1')
    }catch{return $false}
}
$out=Join-Path $here 'RouteBenchmarkResults'
$hlg=Join-Path $out 'R04_inputs_1830254de72b\hlg.mkv'
if(-not (Test-HlgAsset $hlg)){
    $hlg=Join-Path 'E:\EnCoder\FilmGrain_Studio\RouteBenchmarkResults' 'R04_inputs_1830254de72b\hlg.mkv'
}
if(-not (Test-HlgAsset $hlg)){
    $hlg=Locate-File (Join-Path $benchmark '1080p HLG 50 30s HEVC.mp4') 'Select 1080p50 HLG BT.2020 TV' 'Video|*.mp4;*.mkv;*.mov' $benchmark
}
if(-not (Test-HlgAsset $hlg)){throw 'Selected HLG file does not match required signal/cadence'}
Write-Host 'Two new AV1 HDR-to-SDR cases: Hable Vulkan FRUC, then ordinary CPU Mobius. Reuse the previous HLG clip.'
& $python (Join-Path $here 'tests\route_liberation\r05_av1_hdr.py') --candidate $candidate --hlg $hlg --ffmpeg $ffmpeg --out $out
$rc=$LASTEXITCODE
Write-Host ('Exit code: '+$rc+'; return Results_RL_Batch_*.zip.')
Read-Host 'Press Enter to close'
exit $rc
