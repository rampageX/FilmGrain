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
$candidate=Join-Path $here 'FilmGrain_Studio_RL_R04i_U6D3.exe'
$proof=Join-Path $here 'RL_R04i_CI_PROOF.txt'
$expected=(Get-Content -LiteralPath $proof | Where-Object {$_ -like 'ExecutableSHA256=*'}) -replace '^ExecutableSHA256=',''
if(-not $expected -or (Get-FileHash -LiteralPath $candidate -Algorithm SHA256).Hash -ne $expected){throw 'Candidate SHA256 mismatch'}
$ffmpeg=Locate-File 'E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe' 'Select Stable FFmpeg' 'FFmpeg|ffmpeg.exe' 'E:\EnCoder\FFMpeg\x64\bin'
$out=Join-Path $here 'RouteBenchmarkResults'
$manifest=Join-Path $out 'R04_inputs_1830254de72b\manifest.json'
if(-not (Test-Path -LiteralPath $manifest -PathType Leaf)){throw 'Prior input manifest missing; keep the original test directory.'}
if((Get-FileHash -LiteralPath $manifest -Algorithm SHA256).Hash -ne '65a073dd862a1e0725af885ad93983b85d5d34a4ca218e288a62485c2a99eba6'){throw 'Previous test manifest SHA256 mismatch'}
if((Get-FileHash -LiteralPath $candidate -Algorithm SHA256).Hash -ne '91977697363f1826f249f63d0ab2799934473faf8f28cae121b18c4fb073ad2a'){throw 'Expected original U6D3 executable'}
$previous=Join-Path $out 'Results_RL_Batch_32906c808ec3.zip'
if(-not (Test-Path -LiteralPath $previous -PathType Leaf)){throw 'Prior Results ZIP missing; restore it to RouteBenchmarkResults.'}
& $python (Join-Path $here 'tests\route_liberation\r04_resume.py') --candidate $candidate --manifest $manifest --previous $previous --ffmpeg $ffmpeg --out $out
$rc=$LASTEXITCODE
Write-Host ('Exit code: '+$rc+'; return the new Results_RL_Batch_*.zip.')
Read-Host 'Press Enter to close'
exit $rc
