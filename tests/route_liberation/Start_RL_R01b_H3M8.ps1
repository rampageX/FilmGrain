$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$here=$PSScriptRoot
$python='D:\msys64\ucrt64\bin\python.exe'
if(-not (Test-Path -LiteralPath $python -PathType Leaf)){
    $cmd=Get-Command python.exe -ErrorAction SilentlyContinue
    if(-not $cmd){throw 'Python not found; no installation attempted.'}
    $python=$cmd.Source
}
function Select-File([string]$Title,[string]$Filter,[string]$Initial){
    $d=New-Object System.Windows.Forms.OpenFileDialog
    try{
        $d.Title=$Title;$d.Filter=$Filter
        if(Test-Path -LiteralPath $Initial -PathType Container){$d.InitialDirectory=$Initial}
        if($d.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK){return $null}
        return $d.FileName
    }finally{$d.Dispose()}
}
$baseline='E:\EnCoder\FilmGrain_Studio\FilmGrain_Studio.exe'
if(-not (Test-Path -LiteralPath $baseline -PathType Leaf)){
    $baseline=Select-File 'Select verified v5.1.11 baseline EXE' 'EXE|*.exe' 'E:\EnCoder\FilmGrain_Studio'
    if(-not $baseline){return}
}
$candidate=Join-Path $here 'FilmGrain_Studio_RL_R01b_H3M8.exe'
if(-not (Test-Path -LiteralPath $candidate -PathType Leaf)){throw 'Candidate missing; extract the smoke ZIP.'}
$ffmpeg='E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe'
if(-not (Test-Path -LiteralPath $ffmpeg -PathType Leaf)){
    $ffmpeg=Select-File 'Select Stable FFmpeg' 'FFmpeg|ffmpeg.exe' 'E:\EnCoder\FFMpeg\x64\bin'
    if(-not $ffmpeg){return}
}
$plate='D:\Film_Grain\1080p\Kodak_Vision3_250D_1920x1080_24fps.mov'
if(-not (Test-Path -LiteralPath $plate -PathType Leaf)){
    $plate=Select-File 'Select 1920x1080 Grain Plate' 'Media|*.mov;*.mkv;*.mp4' 'D:\Film_Grain\1080p'
    if(-not $plate){return}
}
& $python (Join-Path $here 'sar_plate_smoke.py') --baseline $baseline --candidate $candidate --ffmpeg $ffmpeg --plate $plate --out (Join-Path $here 'RouteBenchmarkResults')
$rc=$LASTEXITCODE
Write-Host ('Exit code: '+$rc+'; return the new Results ZIP.')
Read-Host 'Press Enter to close'
exit $rc
