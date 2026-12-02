param([string]$Ffmpeg,[string]$Plate,[string]$Sdr,[string]$Nvenc,[switch]$UntaggedStatic)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$here=$PSScriptRoot
$python='D:\msys64\ucrt64\bin\python.exe'
if(-not (Test-Path -LiteralPath $python -PathType Leaf)){
    $cmd=Get-Command python.exe -ErrorAction SilentlyContinue
    if(-not $cmd){throw 'Python not found; no installation attempted.'}
    $python=$cmd.Source
}
$runner=Join-Path $here 'tests\route_liberation\r20_ai_plate_M5N8.py'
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
$candidate=Join-Path $here 'FilmGrain_Studio_RL_R20_M5N8.exe'
$proof=Join-Path $here 'RL_R20_CI_PROOF.txt'
$expected=[string]((Get-Content -LiteralPath $proof | Where-Object {$_ -like 'ExecutableSHA256=*'}) -replace '^ExecutableSHA256=','')
if(-not (Test-Path -LiteralPath $candidate -PathType Leaf)){throw 'R20 candidate EXE missing from test package.'}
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
function Test-PlateAsset([string]$Asset){
    if(-not (Test-Path -LiteralPath $Asset -PathType Leaf)){return $false}
    try{
        $probe=Join-Path (Split-Path -Parent $ffmpeg) 'ffprobe.exe'
        $v=& $probe -v error -select_streams v:0 -show_entries stream=width,height -of json $Asset
        if($LASTEXITCODE -ne 0){return $false}
        $stream=($v -join "`n" | ConvertFrom-Json).streams[0]
        return ($stream.width -gt 0 -and $stream.height -gt 0)
    }catch{return $false}
}
$plateDefaults=@($remember.GetEnumerator() | Where-Object {$_.Key -like 'plate.*'} | ForEach-Object {$_.Value})+@('D:\Film_Grain\1080p\Ilford_Delta_3200_1920x1080_24fps_Soft.mov','D:\Film_Grain\1080p\Kodak_Vision3_250D_1920x1080_24fps.mov')
$plateAsset=Resolve-Asset -Key 'plate.expand' -Explicit $Plate -Defaults $plateDefaults -Check {Test-PlateAsset $args[0]} -Title 'Select Grain Plate' -Filter 'Video|*.mov;*.mkv;*.mp4;*.avi;*.webm;*.ts|All files|*.*' -Initial 'D:\Film_Grain\1080p'
$out=Join-Path $here 'RouteBenchmarkResults'
$probe=Join-Path (Split-Path -Parent $ffmpeg) 'ffprobe.exe'
$benchmark='H:\Tester & ( ) ^ % ! -=\Benchmark'
if(-not (Test-Path -LiteralPath $benchmark -PathType Container)){$benchmark='H:\Tester\Benchmark'}
function Test-Signal([string]$Asset,[bool]$FieldRequired){
    if(-not (Test-Path -LiteralPath $Asset -PathType Leaf)){return $false}
    try{
        $raw=& $probe -v error -select_streams v:0 -show_entries 'stream=color_range,color_space,color_primaries,color_transfer,pix_fmt,field_order,codec_name' -of json $Asset
        if($LASTEXITCODE -ne 0){return $false}
        $v=($raw -join "`n" | ConvertFrom-Json).streams[0]
        foreach($tag in @($v.color_space,$v.color_primaries,$v.color_transfer)){if($tag -notin @('bt709','unknown','unspecified','',$null)){return $false}}
        if($v.color_range -notin @('tv','unknown','unspecified','',$null) -or $v.pix_fmt -like 'yuvj*'){return $false}
        if($v.pix_fmt -match '(p(10|12|14|16)|p0(10|12|16)|48|64|f32|f16)'){return $false}
        if($UntaggedStatic){
            $missingTag=$false
            foreach($tag in @($v.color_space,$v.color_primaries,$v.color_transfer)){if($tag -in @('unknown','unspecified','',$null)){$missingTag=$true}}
            if(-not $missingTag){return $false}
        }
        $isField=$v.field_order -in @('tt','tb','bt','bb')
        return ($isField -eq $FieldRequired)
    }catch{return $false}
}
$defaults=@()
if(Test-Path -LiteralPath $benchmark -PathType Container){
    $defaults=@(Get-ChildItem -LiteralPath $benchmark -File | Where-Object {$_.Extension -in @('.mp4','.mkv','.mov','.ts','.vob','.avi')} | Sort-Object Name | ForEach-Object {$_.FullName})
}
$videoCache=@($remember.GetEnumerator() | Where-Object {$_.Key -like 'video.sdr*'} | ForEach-Object {$_.Value})
$sdrAsset=''
$videoKey=if($UntaggedStatic){'video.sdr.r20.untagged'}else{'video.sdr.r20'}
$sdrAsset=Resolve-Asset -Key $videoKey -Explicit $Sdr -Defaults ($videoCache+$defaults) -Check {Test-Signal $args[0] $false} -Title $(if($UntaggedStatic){'Select untagged SDR 8-bit video'}else{'Select BT.709 TV SDR 8-bit video'}) -Filter 'Video|*.mp4;*.mkv;*.mov;*.ts;*.avi|All files|*.*' -Initial $benchmark
$nvencAsset=Resolve-Asset -Key 'nvenc.executable' -Explicit $Nvenc -Defaults @('E:\EnCoder\FFMpeg\NVEncC\NVEncC64.exe') -Check {Test-Path -LiteralPath $args[0] -PathType Leaf} -Title 'Select NVEncC64.exe' -Filter 'NVEncC|NVEncC64.exe' -Initial 'E:\EnCoder\FFMpeg\NVEncC'
$env:FGS_R20_STATIC=if($UntaggedStatic){'1'}else{'0'}
$env:FGS_R20_SDR=$sdrAsset
$env:FGS_R20_FFMPEG=$ffmpeg
$env:FGS_R20_PLATE=$plateAsset
$env:FGS_R20_NVENC=$nvencAsset
$env:FGS_R20_PACKAGE=$here
& $python $runner
$rc=$LASTEXITCODE
[void][System.Windows.Forms.MessageBox]::Show(('Exit code: '+$rc+'; return Results_RL_R20_*.zip.'),'FGS R20 finished')
exit $rc
