$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$here=$PSScriptRoot
$python='D:\msys64\ucrt64\bin\python.exe'
if(-not (Test-Path -LiteralPath $python -PathType Leaf)){
    $cmd=Get-Command python.exe -ErrorAction SilentlyContinue
    if(-not $cmd){throw 'Python not found; no installation attempted.'}
    $python=$cmd.Source
}
$candidate=Join-Path $here 'FilmGrain_Studio_RL_R01a_F8P3.exe'
$ffmpeg='E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe'
if(-not (Test-Path -LiteralPath $candidate -PathType Leaf)){throw 'Candidate EXE missing; extract the smoke ZIP.'}
$d=New-Object System.Windows.Forms.OpenFileDialog
try{
    $d.Title='Select the previous Results_RL_Batch ZIP'
    $d.Filter='Results ZIP|Results_RL_Batch_*.zip'
    if($d.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK){return}
    $prior=$d.FileName
}finally{$d.Dispose()}
& $python (Join-Path $here 'retry_plate.py') --prior $prior --exe $candidate --ffmpeg $ffmpeg --out (Join-Path $here 'RouteBenchmarkResults')
$rc=$LASTEXITCODE
Write-Host ('Exit code: '+$rc+'; return the new Results_RL_Batch ZIP.')
Read-Host 'Press Enter to close'
exit $rc
