$ErrorActionPreference='Stop'
$here=$PSScriptRoot
$rc=1
try{
    $python='D:\msys64\ucrt64\bin\python.exe'
    if(-not (Test-Path -LiteralPath $python -PathType Leaf)){$python=(Get-Command python.exe -ErrorAction Stop).Source}
    $ffmpeg='E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe'
    $cache=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'FGS\RouteBenchmark\asset-paths.json'
    if(Test-Path -LiteralPath $cache -PathType Leaf){
        $saved=Get-Content -LiteralPath $cache -Raw | ConvertFrom-Json
        if($saved.'ffmpeg.stable'){$ffmpeg=[string]$saved.'ffmpeg.stable'}
    }
    & $python (Join-Path $here 'tests\route_liberation\r06f_resume.py') --candidate (Join-Path $here 'FilmGrain_Studio_RL_R06f_C9L5.exe') --ffmpeg $ffmpeg --out (Join-Path $here 'RouteBenchmarkResults')
    $rc=$LASTEXITCODE
}catch{Write-Host $_ -ForegroundColor Red}
Write-Host ('Exit code: '+$rc)
Read-Host 'Press Enter to close'
exit $rc
