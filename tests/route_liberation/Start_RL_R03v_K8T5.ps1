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
    if(Test-Path -LiteralPath $Default -PathType Leaf){return $Default}
    $d=New-Object System.Windows.Forms.OpenFileDialog
    try{
        $d.Title=$Title;$d.Filter=$Filter
        if(Test-Path -LiteralPath $Initial -PathType Container){$d.InitialDirectory=$Initial}
        if($d.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK){throw 'Asset selection cancelled'}
        return $d.FileName
    }finally{$d.Dispose()}
}
$candidate=Join-Path $here 'FilmGrain_Studio_RL_R03v_K8T5.exe'
$proof=Join-Path $here 'RL_R03v_CI_PROOF.txt'
$expected=(Get-Content -LiteralPath $proof | Where-Object {$_ -like 'ExecutableSHA256=*'}) -replace '^ExecutableSHA256=',''
if(-not $expected -or (Get-FileHash -LiteralPath $candidate -Algorithm SHA256).Hash -ne $expected){throw 'Candidate SHA256 mismatch'}
$ffmpeg=Locate-File 'E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe' 'Select Stable FFmpeg' 'FFmpeg|ffmpeg.exe' 'E:\EnCoder\FFMpeg\x64\bin'
$benchmark='H:\Tester & ( ) ^ % ! -=\Benchmark'
if(-not (Test-Path -LiteralPath $benchmark -PathType Container)){$benchmark='H:\Tester\Benchmark'}
$source=Locate-File (Join-Path $benchmark '1080p HLG 50 30s HEVC.mp4') 'Select 1080p50 HLG TV' 'Video|*.mp4;*.mkv;*.mov' $benchmark
$plate=Locate-File 'D:\Film_Grain\1080p\Agfa_CT_Precisa_100_1920x1080_24fps.mov' 'Select established 1080p Agfa Plate' 'Video|*.mov;*.mkv;*.mp4' 'D:\Film_Grain\1080p'
$lut=Locate-File 'D:\LUTs\Others\VEL_Warm_Film.cube' 'Select VEL Warm Film LUT' 'LUT|*.cube' 'D:\LUTs'
& $python (Join-Path $here 'tests\route_liberation\r03_grade_batch.py') --candidate $candidate --source $source --plate $plate --lut $lut --ffmpeg $ffmpeg --out (Join-Path $here 'RouteBenchmarkResults') --run
$rc=$LASTEXITCODE
Write-Host ('Exit code: '+$rc+'; return the new Results_RL_Batch_*.zip.')
Read-Host 'Press Enter to close'
exit $rc
