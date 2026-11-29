$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$here=$PSScriptRoot
$python='D:\msys64\ucrt64\bin\python.exe'
if(-not (Test-Path -LiteralPath $python -PathType Leaf)){
    $cmd=Get-Command python.exe -ErrorAction SilentlyContinue
    if(-not $cmd){throw 'Python not found; no installation attempted.'}
    $python=$cmd.Source
}
$baseline='E:\EnCoder\FilmGrain_Studio\FilmGrain_Studio.exe'
$candidate=Join-Path $here 'FilmGrain_Studio_RL_R01a_K6T9.exe'
$ffmpeg='E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe'
function Select-File([string]$Title,[string]$Filter,[string]$Initial){
    $d=New-Object System.Windows.Forms.OpenFileDialog
    try{
        $d.Title=$Title;$d.Filter=$Filter
        if(Test-Path -LiteralPath $Initial -PathType Container){$d.InitialDirectory=$Initial}
        if($d.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK){return $null}
        return $d.FileName
    }finally{$d.Dispose()}
}
if(-not (Test-Path -LiteralPath $baseline -PathType Leaf)){
    $baseline=Select-File 'Select verified v5.1.11 baseline EXE' 'EXE|*.exe' 'E:\EnCoder\FilmGrain_Studio'
    if(-not $baseline){return}
}
if(-not (Test-Path -LiteralPath $candidate -PathType Leaf)){throw 'Candidate EXE missing; extract the whole CI test bundle.'}
if(-not (Test-Path -LiteralPath $ffmpeg -PathType Leaf)){
    $ffmpeg=Select-File 'Select verified Stable FFmpeg' 'FFmpeg|ffmpeg.exe' 'E:\EnCoder\FFMpeg\x64\bin'
    if(-not $ffmpeg){return}
}
$source=Select-File 'Select one <=12s 1080p SDR PC or untagged clip (not TV BT.709)' 'Media|*.mp4;*.mkv;*.mov;*.avi;*.m2ts;*.webm|All|*.*' 'H:\Tester & ( ) ^ % ! -='
if(-not $source){return}
$plate=Select-File 'Select your 1080p Grain Plate' 'Media|*.mov;*.mkv;*.mp4|All|*.*' 'D:\Film_Grain'
if(-not $plate){return}
$manifest=Join-Path $here ('RL_R01a_'+[Guid]::NewGuid().ToString('N')+'.json')
$out=Join-Path $here 'RouteBenchmarkResults'
$cases=@(
    @{id='BASE';label='baseline';source=$source;plate=$plate;expect_route='plate-existing'},
    @{id='CANDIDATE';label='candidate';source=$source;plate=$plate;expect_route='plate-direct'}
)
@{schema=1;cases=$cases} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $manifest -Encoding UTF8
& $python (Join-Path $here 'runtime_batch.py') --manifest $manifest --baseline $baseline --candidate $candidate --ffmpeg $ffmpeg --out $out --run
$rc=$LASTEXITCODE
Write-Host ('Exit code: '+$rc+'; return the Results_RL_Batch ZIP from '+$out)
Read-Host 'Press Enter to close'
exit $rc
