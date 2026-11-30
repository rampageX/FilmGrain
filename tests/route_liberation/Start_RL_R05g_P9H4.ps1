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
$candidate=Join-Path $here 'FilmGrain_Studio_RL_R05g_P9H4.exe'
$proof=Join-Path $here 'RL_R05g_CI_PROOF.txt'
$expected=(Get-Content -LiteralPath $proof | Where-Object {$_ -like 'ExecutableSHA256=*'}) -replace '^ExecutableSHA256=',''
if(-not $expected -or (Get-FileHash -LiteralPath $candidate -Algorithm SHA256).Hash -ne $expected){throw 'Candidate SHA256 mismatch'}
$ffmpeg=Locate-File 'E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe' 'Select Stable FFmpeg' 'FFmpeg|ffmpeg.exe' 'E:\EnCoder\FFMpeg\x64\bin'
$benchmark='H:\Tester & ( ) ^ % ! -=\Benchmark'
if(-not (Test-Path -LiteralPath $benchmark -PathType Container)){$benchmark='H:\Tester\Benchmark'}
$probe=Join-Path (Split-Path -Parent $ffmpeg) 'ffprobe.exe'
if(-not (Test-Path -LiteralPath $probe -PathType Leaf)){throw 'Matching ffprobe.exe not found'}
function Test-SdrAsset([string]$Path){
    if(-not (Test-Path -LiteralPath $Path -PathType Leaf)){return $false}
    try{
        $raw=& $probe -v error -select_streams v:0 -show_entries 'stream=width,height,color_range,color_space,color_transfer,color_primaries,field_order,avg_frame_rate' -of json $Path
        if($LASTEXITCODE -ne 0){return $false}
        $info=($raw -join "`n") | ConvertFrom-Json
        if(-not $info.streams){return $false}
        $v=$info.streams[0]
        return ($v.width -eq 1920 -and $v.height -eq 1080 -and $v.color_range -eq 'tv' -and $v.color_space -eq 'bt709' -and $v.color_transfer -eq 'bt709' -and $v.color_primaries -eq 'bt709' -and $v.field_order -in @('progressive','unknown',$null) -and $v.avg_frame_rate -in @('24000/1001','24/1','25/1','30000/1001','30/1'))
    }catch{return $false}
}
$out=Join-Path $here 'RouteBenchmarkResults'
$sdr=Join-Path $out 'R04_inputs_1830254de72b\sdr.mkv'
if(-not (Test-Path -LiteralPath $sdr -PathType Leaf)){
    $sdr=Join-Path 'E:\EnCoder\FilmGrain_Studio\RouteBenchmarkResults' 'R04_inputs_1830254de72b\sdr.mkv'
}
if(-not (Test-SdrAsset $sdr) -or (Get-FileHash -LiteralPath $sdr -Algorithm SHA256).Hash -ne '164efb6996d64a1ada2144a2e864ca90d341148b9243d2224b2e54ba0d8e2076'){
    $sdr=''
    if(Test-Path -LiteralPath $benchmark -PathType Container){
        foreach($file in (Get-ChildItem -LiteralPath $benchmark -File | Where-Object {$_.Name -like '1080p SDR *' -and $_.Name -notmatch 'PC|Untagged|VFR' -and $_.Extension -in @('.mp4','.mkv','.mov')} | Sort-Object Name | Select-Object -First 16)){
            if(Test-SdrAsset $file.FullName){$sdr=$file.FullName;break}
        }
    }
    if(-not $sdr){$sdr=Locate-File '' 'Select 1080p progressive SDR BT.709 TV CFR (24-30 fps)' 'Video|*.mp4;*.mkv;*.mov' $benchmark}
    if(-not (Test-SdrAsset $sdr)){throw 'Selected SDR file does not match required signal/cadence'}
}
$lut=Locate-File 'D:\LUTs\Others\VEL_Warm_Film.cube' 'Select VEL Warm Film LUT' 'LUT|*.cube' 'D:\LUTs'
Write-Host 'Two new cases using one SDR clip: AV1 FRUC + GPU composed LUT + Digital Grain; ordinary AV1 CPU composed LUT + Digital Grain. No old route repeats.'
& $python (Join-Path $here 'tests\route_liberation\r05_av1_grade.py') --candidate $candidate --sdr $sdr --lut $lut --ffmpeg $ffmpeg --out $out
$rc=$LASTEXITCODE
Write-Host ('Exit code: '+$rc+'; return Results_RL_Batch_*.zip.')
Read-Host 'Press Enter to close'
exit $rc
