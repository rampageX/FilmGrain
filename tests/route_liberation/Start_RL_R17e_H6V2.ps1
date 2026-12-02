param([string]$Ffmpeg,[string]$Prior,[string]$Diag)
$ErrorActionPreference='Stop'
$here=$PSScriptRoot
$python='D:\msys64\ucrt64\bin\python.exe'
if(-not (Test-Path -LiteralPath $python -PathType Leaf)){
    $cmd=Get-Command python.exe -ErrorAction SilentlyContinue
    if(-not $cmd){throw 'Python not found'}
    $python=$cmd.Source
}
if(-not $Ffmpeg){
    $Ffmpeg='E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe'
    $cache=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'FGS\RouteBenchmark\asset-paths.json'
    if(Test-Path -LiteralPath $cache -PathType Leaf){
        try{
            $obj=Get-Content -LiteralPath $cache -Raw | ConvertFrom-Json
            $path=$obj.'ffmpeg.stable'
            if($path -and (Test-Path -LiteralPath $path -PathType Leaf)){$Ffmpeg=$path}
        }catch{}
    }
}
if(-not $Prior){$Prior=Join-Path $here 'RouteBenchmarkResults\Results_RL_R17c_c4340deac0f6'}
if(-not (Test-Path -LiteralPath (Join-Path $Prior 'summary.json') -PathType Leaf)){
    Add-Type -AssemblyName System.Windows.Forms
    $dialog=New-Object System.Windows.Forms.OpenFileDialog
    try{
        $dialog.Title='Select summary.json from the original R17c result directory (not ZIP)'
        $dialog.Filter='R17c summary|summary.json'
        if($dialog.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK){throw 'Prior result selection cancelled'}
        $Prior=Split-Path -Parent $dialog.FileName
    }finally{$dialog.Dispose()}
}
$exe=Join-Path $here 'FilmGrain_Studio_RL_R17e_H6V2.exe'
$runner=Join-Path $here 'tests\route_liberation\r17_resume_H6V2.py'
if(-not $Diag){
    $Diag=Join-Path (Split-Path -Parent $Prior) 'Results_RL_R17d_f7c67e4c6f37.zip'
    if(-not (Test-Path -LiteralPath $Diag -PathType Leaf)){$Diag=Join-Path (Split-Path -Parent $Prior) 'Results_RL_R17d_f7c67e4c6f37'}
}
$proof=Join-Path $here 'RL_R17e_CI_PROOF.txt'
& $python $runner --candidate $exe --ffmpeg $Ffmpeg --prior $Prior --diag $Diag --proof $proof --out (Join-Path $here 'RouteBenchmarkResults')
$rc=$LASTEXITCODE
Write-Host "R17e resume exit code: $rc"
Write-Host 'Return Results_RL_R17e_*.zip. Only the two failed routes are tested.'
exit $rc
