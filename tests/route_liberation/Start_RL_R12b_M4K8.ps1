param([string]$Ffmpeg,[string]$Sdr,[string]$Vspipe,[string]$Nvenc,[switch]$OnlyAi)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$here=$PSScriptRoot
$python='D:\msys64\ucrt64\bin\python.exe'
if(-not (Test-Path -LiteralPath $python -PathType Leaf)){
    $cmd=Get-Command python.exe -ErrorAction SilentlyContinue
    if(-not $cmd){throw 'Python not found; no installation attempted.'}
    $python=$cmd.Source
}
$runner=Join-Path $here 'tests\route_liberation\r12_temporal_expand.py'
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
$candidate=Join-Path $here 'FilmGrain_Studio_RL_R12b_M4K8.exe'
$proof=Join-Path $here 'RL_R12b_CI_PROOF.txt'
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
        return ($v.width -eq 1920 -and $v.height -eq 1080 -and $v.pix_fmt -eq 'yuv420p' -and $v.sample_aspect_ratio -eq '1:1' -and $v.color_range -eq 'tv' -and $v.color_space -eq 'bt709' -and $v.color_transfer -eq 'bt709' -and $v.color_primaries -eq 'bt709' -and $v.field_order -in @('progressive','unknown',$null) -and $v.avg_frame_rate -eq '25/1')
    }catch{return $false}
}
$sdrDefaults=@((Join-Path $out 'R04_inputs_1830254de72b\sdr.mkv'),(Join-Path 'E:\EnCoder\FilmGrain_Studio\RouteBenchmarkResults' 'R04_inputs_1830254de72b\sdr.mkv'))
if(Test-Path -LiteralPath $benchmark -PathType Container){
    $sdrDefaults+=@(Get-ChildItem -LiteralPath $benchmark -File | Where-Object {$_.Name -like '1080p SDR *' -and $_.Name -notmatch 'PC|Untagged|VFR' -and $_.Extension -in @('.mp4','.mkv','.mov')} | Sort-Object Name | Select-Object -First 16 | ForEach-Object {$_.FullName})
}
if($remember['video.sdr.bt709.tv.1080p25']){$sdrDefaults=@($remember['video.sdr.bt709.tv.1080p25'])+$sdrDefaults}
if($remember['video.sdr.effective-bt709.tv.1080p']){$sdrDefaults=@($remember['video.sdr.effective-bt709.tv.1080p'])+$sdrDefaults}
$sdr=Resolve-Asset -Key 'video.sdr.bt709.tv.1080p25.8bit' -Explicit $Sdr -Defaults $sdrDefaults -Check {Test-SdrAsset $args[0]} -Title 'Select 1080p25 8-bit progressive SDR BT.709 TV SAR1:1' -Filter 'Video|*.mp4;*.mkv;*.mov' -Initial $benchmark
function Test-SvpAsset([string]$Asset){
    if(-not (Test-Path -LiteralPath $Asset -PathType Leaf)){return $false}
    $base=Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $Asset))
    foreach($rel in @('FilmGrain_OpenSVPFlow.vpy','Plugins\svpflow1_vs.dll','Plugins\svpflow2_vs.dll')){
        if(-not (Test-Path -LiteralPath (Join-Path $base $rel) -PathType Leaf)){return $false}
    }
    return $true
}
$svpRoot=''
if(-not $OnlyAi){
    try{
    $vsp=Resolve-Asset -Key 'svp.vspipe' -Explicit $Vspipe -Defaults @('E:\EnCoder\FilmGrain_Studio\_OpenSVPFlow\.venv\Scripts\vspipe.exe') -Check {Test-SvpAsset $args[0]} -Title 'Select installed OpenSVPFlow vspipe.exe' -Filter 'vspipe|vspipe.exe' -Initial 'E:\EnCoder\FilmGrain_Studio\_OpenSVPFlow\.venv\Scripts'
    $svpRoot=Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $vsp))
    }catch{Write-Warning ('OpenSVPFlow unavailable; continuing Bob tests: '+$_.Exception.Message)}
}
function Test-NvencAsset([string]$Asset){
    return ($Asset -and (Test-Path -LiteralPath $Asset -PathType Leaf) -and [IO.Path]::GetFileName($Asset) -eq 'NVEncC64.exe')
}
$nv=''
if($OnlyAi){
    $nv=Resolve-Asset -Key 'nvenc.exe' -Explicit $Nvenc -Defaults @('E:\EnCoder\FFMpeg\NVEncC\NVEncC64.exe') -Check {Test-NvencAsset $args[0]} -Title 'Select NVEncC64.exe' -Filter 'NVEncC|NVEncC64.exe' -Initial 'E:\EnCoder\FFMpeg\NVEncC'
}else{
    foreach($asset in @($Nvenc,$remember['nvenc.exe'],'E:\EnCoder\FFMpeg\NVEncC\NVEncC64.exe')){
        if(Test-NvencAsset $asset){$nv=(Get-Item -LiteralPath $asset).FullName;Save-Asset 'nvenc.exe' $nv;break}
    }
}
Write-Host 'R12b: no-grain temporal Expand Canvas. Bob, OpenSVP and supported NVEncC AI. Review each output using Yes/No.'
$argv=@($runner,'--candidate',$candidate,'--sdr',$sdr,'--ffmpeg',$ffmpeg,'--out',$out,'--proof',$proof)
if($svpRoot){$argv+=@('--svp-root',$svpRoot)}
if($nv){$argv+=@('--nvenc-directory',(Split-Path -Parent $nv))}
if($OnlyAi){$argv+='--only-ai'}
& $python @argv
$rc=$LASTEXITCODE
Write-Host ('Exit code: '+$rc+'; return Results_RL_R12b_*.zip.')
Read-Host 'Press Enter to close'
exit $rc
