param([string]$Ffmpeg,[string]$Sdr,[string]$Lut)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$here=$PSScriptRoot
$python='D:\msys64\ucrt64\bin\python.exe'
if(-not (Test-Path -LiteralPath $python -PathType Leaf)){
    $cmd=Get-Command python.exe -ErrorAction SilentlyContinue
    if(-not $cmd){throw 'Python not found; no installation attempted.'}
    $python=$cmd.Source
}
$runner=Join-Path $here 'tests\route_liberation\r06_pc_grade.py'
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
$candidate=Join-Path $here 'FilmGrain_Studio_RL_R06e_Q8F4.exe'
$proof=Join-Path $here 'RL_R06e_CI_PROOF.txt'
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
function Test-SdrAsset([string]$Asset){
    if(-not (Test-Path -LiteralPath $Asset -PathType Leaf)){return $false}
    try{
        $raw=& $probe -v error -select_streams v:0 -show_entries 'stream=codec_name,pix_fmt,width,height,color_range,color_space,color_transfer,color_primaries,field_order,avg_frame_rate:format=duration' -of json $Asset
        if($LASTEXITCODE -ne 0){return $false}
        $info=($raw -join [Environment]::NewLine) | ConvertFrom-Json
        if(-not $info.streams){return $false}
        $v=$info.streams[0]
        $tags=@('bt709','unknown','unspecified','',$null)
        return ($v.width -eq 1920 -and $v.height -eq 1080 -and $v.codec_name -in @('av1','hevc','h264') -and $v.pix_fmt -in @('yuv420p','yuv420p10le','p010le','nv12') -and $v.color_range -in @('tv','pc','unknown','unspecified','',$null) -and $v.color_space -in $tags -and $v.color_transfer -in $tags -and $v.color_primaries -in $tags -and $v.field_order -in @('progressive','unknown','',$null) -and $v.avg_frame_rate -in @('24000/1001','24/1','25/1','30000/1001','30/1'))
    }catch{return $false}
}
function Test-LutAsset([string]$Asset){
    if(-not (Test-Path -LiteralPath $Asset -PathType Leaf)){return $false}
    try{& $python $runner --check-lut $Asset;return ($LASTEXITCODE -eq 0)}catch{return $false}
}
$out=Join-Path $here 'RouteBenchmarkResults'
# Reuse the already validated SDR clip; convert values to full range in a test-only copy if necessary.
if(-not $Sdr){
    $prior=Join-Path 'E:\EnCoder\FilmGrain_Studio\RouteBenchmarkResults' 'R04_inputs_1830254de72b\sdr.mkv'
    if((Test-Path -LiteralPath $prior -PathType Leaf) -and (Get-FileHash -LiteralPath $prior -Algorithm SHA256).Hash -eq '164efb6996d64a1ada2144a2e864ca90d341148b9243d2224b2e54ba0d8e2076'){$Sdr=$prior}
}
$sdr=Resolve-Asset -Key 'video.sdr.effective-bt709.tv.1080p' -Explicit $Sdr -Defaults @((Join-Path $out 'R04_inputs_1830254de72b\sdr.mkv'),(Join-Path 'E:\EnCoder\FilmGrain_Studio\RouteBenchmarkResults' 'R04_inputs_1830254de72b\sdr.mkv')) -Check {Test-SdrAsset $args[0]} -Title 'Select progressive 1080p SDR BT.709 TV/PC or missing color tags (24-30fps)' -Filter 'Video|*.mp4;*.mkv;*.mov' -Initial $benchmark
$lut=Resolve-Asset -Key 'lut.3d.vel-warm-film' -Explicit $Lut -Defaults @('D:\LUTs\Others\VEL_Warm_Film.cube') -Check {Test-LutAsset $args[0]} -Title 'Select VEL Warm Film 3D CUBE LUT' -Filter 'LUT|*.cube' -Initial 'D:\LUTs'
Write-Host 'Two PC SDR cases: AV1 GPU LUT + FRUC, HEVC CPU LUT. Pixel and real-frame preflight before encode.'
Write-Host ('FFmpeg: '+$ffmpeg)
Write-Host ('SDR: '+$sdr)
Write-Host ('LUT: '+$lut)
& $python $runner --candidate $candidate --sdr $sdr --lut $lut --ffmpeg $ffmpeg --out $out
$rc=$LASTEXITCODE
Write-Host ('Exit code: '+$rc+'; return Results_RL_Batch_*.zip.')
Read-Host 'Press Enter to close'
exit $rc
