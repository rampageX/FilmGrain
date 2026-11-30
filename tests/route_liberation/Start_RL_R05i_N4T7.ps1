$ErrorActionPreference='Stop'
$here=$PSScriptRoot
$out=Join-Path $here 'RouteBenchmarkResults'
$manifest=Join-Path $out 'R05_hdr_grade_inputs_29fae54b1283\manifest.json'
$previous=Join-Path $out 'Results_RL_Batch_a5c780994652.zip'
$exe=Join-Path $here 'FilmGrain_Studio_RL_R05h_K6R9.exe'
$python='D:\msys64\ucrt64\bin\python.exe'
function Assert-Hash([string]$Path,[string]$Sha){
    if(-not (Test-Path -LiteralPath $Path -PathType Leaf)){throw ('Required original file missing: '+$Path)}
    if((Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -ne $Sha){throw ('SHA256 mismatch: '+$Path)}
}
try{
    Assert-Hash $previous '84cb17a1f8b2e4b2d0ca67e4b3608e6ad9be1b91ec535596ec9737c56931b2fc'
    Assert-Hash $manifest '01e448a1240f4e37d63aade4c151a3b943998f00d17f27067fe0042244267fde'
    Assert-Hash $exe 'be0ebdb04f2c13f43abf93013b74c64dc4a054260b19e2d48dedcf35df67e2c3'
    $plan=Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json
    if($plan.schema -ne 1 -or $plan.cases.Count -ne 2 -or $plan.cases[0].expect_route -ne 'r04-av1-hdr-grade-gpu-fruc' -or $plan.cases[1].expect_route -ne 'r04-av1-hdr-grade-cpu'){throw 'Unexpected prior manifest'}
    foreach($row in $plan.cases){
        Assert-Hash $row.source '913d91092788fd05af03f86ffaad295c07f323254891764ef7f0a657a3b535f4'
        Assert-Hash $row.lut '4ca71fc3a3bbe7e5fa86a917596feb4fd1f7aa552be676ab52e8aca89e40b1ff'
    }
    $ffmpeg='E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe'
    $cache=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'FGS\RouteBenchmark\asset-paths.json'
    if(Test-Path -LiteralPath $cache -PathType Leaf){
        $saved=Get-Content -LiteralPath $cache -Raw | ConvertFrom-Json
        if($saved.'ffmpeg.stable'){$ffmpeg=[string]$saved.'ffmpeg.stable'}
    }
    Assert-Hash $ffmpeg '2dcfa6d24b5076ab9f92b22655d241d76d549fdbe0e3ae7805cf5af9b5d29331'
    Assert-Hash (Join-Path (Split-Path -Parent $ffmpeg) 'ffprobe.exe') '23a37632acda6290da7dcec91e24f447cd99fb61622b9f04a60eafee99260de3'
    if(-not (Test-Path -LiteralPath $python -PathType Leaf)){$python=(Get-Command python.exe -ErrorAction Stop).Source}
    $runner=Join-Path $here 'tests\route_liberation\runtime_batch.py'
    Write-Host 'Original K6R9 EXE, source clip, LUT and tools verified. No completed encodes to repeat.'
    & $python $runner --manifest $manifest --candidate $exe --ffmpeg $ffmpeg --out $out --visual-gate --run
    $rc=$LASTEXITCODE
}catch{
    Write-Host $_ -ForegroundColor Red
    $rc=1
}
Write-Host ('Exit code: '+$rc)
Read-Host 'Press Enter to close'
exit $rc
