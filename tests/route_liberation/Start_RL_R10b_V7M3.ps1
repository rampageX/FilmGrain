param([string]$Ffmpeg,[string]$Sdr,[string]$Hlg,[string]$Lut,[string]$Plate)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$here=$PSScriptRoot
$python='D:\msys64\ucrt64\bin\python.exe'
if(-not (Test-Path -LiteralPath $python -PathType Leaf)){
    $cmd=Get-Command python.exe -ErrorAction SilentlyContinue
    if(-not $cmd){throw 'Python not found; no installation attempted.'}
    $python=$cmd.Source
}
$runner=Join-Path $here 'tests\route_liberation\r10_plate_eof.py'
$stateDir=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'FGS\RouteBenchmark'
$statePath=Join-Path $stateDir 'asset-paths.json'
$remember=@{}
if(Test-Path -LiteralPath $statePath -PathType Leaf){
    try{
        $saved=Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json
        foreach($prop in $saved.PSObject.Properties){if($prop.Value -is [string]){$remember[$prop.Name]=$prop.Value}}
    }catch{Write-Warning 'Asset path cache is unreadable; validated defaults will be used.'}
}
function Save-Asset([string]$Key,[string]$Asset){
    $remember[$Key]=$Asset
    [void][IO.Directory]::CreateDirectory($stateDir)
    [IO.File]::WriteAllText($statePath,($remember | ConvertTo-Json -Depth 3),[Text.UTF8Encoding]::new($false))
}
function Resolve-Asset([string]$Key,[string]$Explicit,[string[]]$Defaults,[scriptblock]$Check,[string]$Title,[string]$Filter,[string]$Initial){
    foreach($asset in (@($Explicit,$remember[$Key]) + $Defaults)){
        if($asset -and (& $Check $asset)){
            $resolved=(Get-Item -LiteralPath $asset).FullName
            Save-Asset $Key $resolved
            return $resolved
        }
    }
    $d=New-Object System.Windows.Forms.OpenFileDialog
    try{
        $d.Title=$Title;$d.Filter=$Filter
        if(Test-Path -LiteralPath $Initial -PathType Container){$d.InitialDirectory=$Initial}
        while($true){
            if($d.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK){throw 'Asset selection cancelled'}
            if(& $Check $d.FileName){
                $resolved=(Get-Item -LiteralPath $d.FileName).FullName
                Save-Asset $Key $resolved
                return $resolved
            }
            [void][System.Windows.Forms.MessageBox]::Show('The selected file does not satisfy the requested tool or signal format. Select a valid file.',$Title)
        }
    }finally{$d.Dispose()}
}
$candidate=Join-Path $here 'FilmGrain_Studio_RL_R10b_V7M3.exe'
$proof=Join-Path $here 'RL_R10b_CI_PROOF.txt'
$expected=[string]((Get-Content -LiteralPath $proof | Where-Object {$_ -like 'ExecutableSHA256=*'}) -replace '^ExecutableSHA256=','')
if($expected -notmatch '^[0-9a-fA-F]{64}$' -or (Get-FileHash -LiteralPath $candidate -Algorithm SHA256).Hash -ne $expected){throw 'Candidate SHA256 mismatch'}
function Test-StableAsset([string]$Asset){
    if(-not (Test-Path -LiteralPath $Asset -PathType Leaf)){return $false}
    try{
        $p=Join-Path (Split-Path -Parent $Asset) 'ffprobe.exe'
        if(-not (Test-Path -LiteralPath $p -PathType Leaf)){return $false}
        $v=& $Asset -version
        if($LASTEXITCODE -ne 0 -or ($v -join ' ') -notmatch 'ffmpeg version'){return $false}
        $v=& $p -version
        return ($LASTEXITCODE -eq 0 -and ($v -join ' ') -match 'ffprobe version')
    }catch{return $false}
}
$ffmpeg=Resolve-Asset -Key 'ffmpeg.stable' -Explicit $Ffmpeg -Defaults @('E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe') -Check {Test-StableAsset $args[0]} -Title 'Select Stable FFmpeg with matching ffprobe' -Filter 'FFmpeg|ffmpeg.exe' -Initial 'E:\EnCoder\FFMpeg\x64\bin'
$probe=Join-Path (Split-Path -Parent $ffmpeg) 'ffprobe.exe'
$benchmark='H:\Tester & ( ) ^ % ! -=\Benchmark'
if(-not (Test-Path -LiteralPath $benchmark -PathType Container)){$benchmark='H:\Tester\Benchmark'}
function Test-HlgAsset([string]$Asset){
    if(-not (Test-Path -LiteralPath $Asset -PathType Leaf)){return $false}
    try{
        $raw=& $probe -v error -select_streams v:0 -show_entries 'stream=width,height,pix_fmt,sample_aspect_ratio,color_range,color_space,color_transfer,color_primaries,field_order,avg_frame_rate:format=duration' -of json $Asset
        if($LASTEXITCODE -ne 0){return $false}
        $info=($raw -join [Environment]::NewLine) | ConvertFrom-Json
        if(-not $info.streams){return $false}
        $v=$info.streams[0]
        return ($v.width -eq 1920 -and $v.height -eq 1080 -and $v.pix_fmt -in @('yuv420p10le','p010le') -and $v.sample_aspect_ratio -eq '1:1' -and $v.color_range -eq 'tv' -and $v.color_space -eq 'bt2020nc' -and $v.color_transfer -eq 'arib-std-b67' -and $v.color_primaries -eq 'bt2020' -and $v.field_order -in @('progressive','unknown',$null) -and $v.avg_frame_rate -eq '50/1')
    }catch{return $false}
}
function Test-LutAsset([string]$Asset){
    if(-not (Test-Path -LiteralPath $Asset -PathType Leaf)){return $false}
    try{& $python $runner --check-lut $Asset;return ($LASTEXITCODE -eq 0)}catch{return $false}
}
$out=Join-Path $here 'RouteBenchmarkResults'
function Test-SdrAsset([string]$Asset){
    if(-not (Test-Path -LiteralPath $Asset -PathType Leaf)){return $false}
    try{
        $raw=& $probe -v error -select_streams v:0 -show_entries 'stream=width,height,pix_fmt,sample_aspect_ratio,color_range,color_space,color_transfer,color_primaries,field_order,avg_frame_rate' -of json $Asset
        if($LASTEXITCODE -ne 0){return $false}
        $info=($raw -join [Environment]::NewLine) | ConvertFrom-Json
        if(-not $info.streams){return $false}
        $v=$info.streams[0]
        $audio=& $probe -v error -select_streams a:0 -show_entries 'stream=index' -of csv=p=0 $Asset
        if($LASTEXITCODE -ne 0 -or -not ($audio -join '')){return $false}
        return ($v.width -eq 1920 -and $v.height -eq 1080 -and $v.sample_aspect_ratio -eq '1:1' -and $v.color_range -eq 'tv' -and $v.color_space -eq 'bt709' -and $v.color_transfer -eq 'bt709' -and $v.color_primaries -eq 'bt709' -and $v.field_order -in @('progressive','unknown',$null) -and $v.avg_frame_rate -eq '25/1')
    }catch{return $false}
}
$sdrDefaults=@((Join-Path $out 'R04_inputs_1830254de72b\sdr.mkv'),(Join-Path 'E:\EnCoder\FilmGrain_Studio\RouteBenchmarkResults' 'R04_inputs_1830254de72b\sdr.mkv'))
if(Test-Path -LiteralPath $benchmark -PathType Container){
    $sdrDefaults+=@(Get-ChildItem -LiteralPath $benchmark -File | Where-Object {$_.Name -like '1080p SDR *' -and $_.Name -notmatch 'PC|Untagged|VFR' -and $_.Extension -in @('.mp4','.mkv','.mov')} | Sort-Object Name | Select-Object -First 16 | ForEach-Object {$_.FullName})
}
if($remember['video.sdr.effective-bt709.tv.1080p']){$sdrDefaults=@($remember['video.sdr.effective-bt709.tv.1080p'])+$sdrDefaults}
$sdr=Resolve-Asset -Key 'video.sdr.bt709.tv.1080p25' -Explicit $Sdr -Defaults $sdrDefaults -Check {Test-SdrAsset $args[0]} -Title 'Select 1080p25 progressive SDR BT.709 TV SAR1:1' -Filter 'Video|*.mp4;*.mkv;*.mov' -Initial $benchmark
$hlg=Resolve-Asset -Key 'video.hlg.bt2020.tv.1080p50' -Explicit $Hlg -Defaults @((Join-Path $out 'R04_inputs_1830254de72b\hlg.mkv'),(Join-Path 'E:\EnCoder\FilmGrain_Studio\RouteBenchmarkResults' 'R04_inputs_1830254de72b\hlg.mkv'),(Join-Path $benchmark '1080p HLG 50 30s HEVC.mp4')) -Check {Test-HlgAsset $args[0]} -Title 'Select 1080p50 progressive HLG BT.2020 TV' -Filter 'Video|*.mp4;*.mkv;*.mov' -Initial $benchmark
$lut=Resolve-Asset -Key 'lut.3d.vel-warm-film' -Explicit $Lut -Defaults @('D:\LUTs\Others\VEL_Warm_Film.cube') -Check {Test-LutAsset $args[0]} -Title 'Select VEL Warm Film 3D CUBE LUT' -Filter 'LUT|*.cube' -Initial 'D:\LUTs'
function Test-PlateAsset([string]$Asset){
    if(-not (Test-Path -LiteralPath $Asset -PathType Leaf)){return $false}
    try{
        $raw=& $probe -v error -select_streams v:0 -show_entries 'stream=width,height' -of json $Asset
        if($LASTEXITCODE -ne 0){return $false}
        $info=($raw -join [Environment]::NewLine) | ConvertFrom-Json
        return ($info.streams -and $info.streams[0].width -eq 1920 -and $info.streams[0].height -eq 1080)
    }catch{return $false}
}
$plate=Resolve-Asset -Key 'plate.1080p' -Explicit $Plate -Defaults @('D:\Film_Grain\1080p\Kodak_Vision3_250D_1920x1080_24fps.mov') -Check {Test-PlateAsset $args[0]} -Title 'Select 1920x1080 Grain Plate' -Filter 'Video|*.mov;*.mkv;*.mp4' -Initial 'D:\Film_Grain\1080p'
Write-Host 'R10b: ordinary, LUT, H264, x264, HDR fallback, FRUC, fields and VFR Plate EOF. No R09 retest.'
Write-Host ('FFmpeg: '+$ffmpeg)
Write-Host ('SDR: '+$sdr)
Write-Host ('HLG: '+$hlg)
Write-Host ('Plate: '+$plate)
Write-Host ('LUT: '+$lut)
& $python $runner --candidate $candidate --sdr $sdr --hlg $hlg --lut $lut --plate $plate --ffmpeg $ffmpeg --out $out
$rc=$LASTEXITCODE
Write-Host ('Exit code: '+$rc+'; return Results_RL_Batch_*.zip.')
Read-Host 'Press Enter to close'
exit $rc
