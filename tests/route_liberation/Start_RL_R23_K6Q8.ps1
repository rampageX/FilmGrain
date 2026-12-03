param([string]$Ffmpeg,[string]$Pq,[string]$Nvenc,[switch]$SelectHlg,[switch]$HlgExpand,[switch]$SdrAiLut,[switch]$SdrAiGpuLut,[switch]$SdrAiGpuPlate,[switch]$SdrAiGpuExpand,[string]$Hlg,[string]$Plate)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$here=$PSScriptRoot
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
if($SelectHlg){$Ffmpeg=$env:FGS_R23_FFMPEG}
$ffmpeg=Resolve-Asset -Key 'ffmpeg.stable' -Explicit $Ffmpeg -Defaults @('E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe') -Check {Test-StableAsset $args[0]} -Title 'Select Stable FFmpeg with matching ffprobe' -Filter 'FFmpeg|ffmpeg.exe' -Initial 'E:\EnCoder\FFMpeg\x64\bin'
$probe=Join-Path (Split-Path -Parent $ffmpeg) 'ffprobe.exe'
$benchmark='H:\Tester & ( ) ^ % ! -=\Benchmark'
if(-not (Test-Path -LiteralPath $benchmark -PathType Container)){$benchmark='H:\Tester\Benchmark'}
function Test-HdrSource([string]$Asset,[string]$Transfer){
    if(-not (Test-Path -LiteralPath $Asset -PathType Leaf)){return $false}
    try{
        $raw=& $probe -v error -select_streams v:0 -show_entries stream=color_range,color_space,color_primaries,color_transfer,pix_fmt,field_order -of json $Asset
        if($LASTEXITCODE -ne 0){return $false}
        $v=($raw -join "`n" | ConvertFrom-Json).streams[0]
        if($SdrAiGpuLut -or $SdrAiGpuPlate -or $SdrAiGpuExpand){return ($v.color_transfer -eq $Transfer -and $v.field_order -notin @('tt','tb','bt','bb'))}
        return ($v.color_range -eq 'tv' -and $v.color_space -eq 'bt2020nc' -and $v.color_primaries -eq 'bt2020' -and
            $v.color_transfer -eq $Transfer -and $v.pix_fmt -in @('yuv420p10le') -and
            $v.field_order -notin @('tt','tb','bt','bb'))
    }catch{return $false}
}
function Resolve-Video([string]$Kind,[string]$Explicit){
    $transfer=if($Kind -eq 'HLG'){'arib-std-b67'}else{'smpte2084'}
    $defaults=@($remember.GetEnumerator() | Where-Object {$_.Key -like 'video.*'} | ForEach-Object {$_.Value})
    if(Test-Path -LiteralPath $benchmark -PathType Container){
        $defaults+=@(Get-ChildItem -LiteralPath $benchmark -File | Where-Object {$_.Extension -in @('.mp4','.mkv','.mov','.ts','.avi')} |
            Sort-Object Length | ForEach-Object {$_.FullName})
    }
    Resolve-Asset -Key ('video.hdr.ai.'+$Kind.ToLowerInvariant()) -Explicit $Explicit -Defaults $defaults -Check {Test-HdrSource $args[0] $transfer} -Title $(if($SdrAiGpuLut -or $SdrAiGpuPlate -or $SdrAiGpuExpand){'Select a progressive '+$Kind+' video'}else{'Select a progressive 10-bit BT.2020 TV '+$Kind+' video'}) -Filter 'Video|*.mp4;*.mkv;*.mov;*.ts;*.avi|All files|*.*' -Initial $benchmark
}
if($SelectHlg){
    [Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
    Resolve-Video 'HLG' ''
    exit 0
}
$nvencAsset=Resolve-Asset -Key 'nvenc.executable' -Explicit $Nvenc -Defaults @('E:\EnCoder\FFMpeg\NVEncC\NVEncC64.exe') -Check {Test-Path -LiteralPath $args[0] -PathType Leaf} -Title 'Select NVEncC64.exe (9.42)' -Filter 'NVEncC|NVEncC64.exe' -Initial 'E:\EnCoder\FFMpeg\NVEncC'
$python='D:\msys64\ucrt64\bin\python.exe'
if(-not (Test-Path -LiteralPath $python -PathType Leaf)){
    $cmd=Get-Command python.exe -ErrorAction SilentlyContinue
    if(-not $cmd){throw 'Python not found'}
    $python=$cmd.Source
}
$runner=Join-Path $here 'tests\route_liberation\r23_hdr_ai_plate_K6Q8.py'
$env:FGS_R23_FFMPEG=$ffmpeg
if($HlgExpand){$env:FGS_R23_HLG=Resolve-Video 'HLG' $Hlg}else{$env:FGS_R23_PQ=Resolve-Video 'PQ' $Pq}
if($HlgExpand -or $SdrAiGpuPlate -or $SdrAiGpuExpand){
    $plateDefaults=@('D:\Film_Grain\1080p\Ilford_Delta_3200_1920x1080_24fps_Soft.mov','D:\Film_Grain\1080p\Kodak_Vision3_250D_1920x1080_24fps.mov')
    $env:FGS_R23_PLATE=Resolve-Asset -Key 'plate.expand' -Explicit $Plate -Defaults $plateDefaults -Check {
        if(-not (Test-Path -LiteralPath $args[0] -PathType Leaf)){return $false}
        $raw=& $probe -v error -select_streams v:0 -show_entries stream=width,height -of json $args[0]
        if($LASTEXITCODE -ne 0){return $false}
        $v=($raw -join "`n" | ConvertFrom-Json).streams[0]
        return ($v.width -gt 0 -and $v.height -gt 0)
    } -Title 'Select Grain Plate' -Filter 'Video|*.mov;*.mkv;*.mp4;*.webm|All files|*.*' -Initial 'D:\Film_Grain\1080p'
}
$env:FGS_R23_NVENC=$nvencAsset
$env:FGS_R23_PACKAGE=$here
$runnerArgs=@($runner)
if($HlgExpand){$runnerArgs+='--hlg-expand'}
if($SdrAiLut){$runnerArgs+='--sdr-ai-lut'}
if($SdrAiGpuLut){$runnerArgs+='--sdr-ai-gpu-lut'}
if($SdrAiGpuPlate){$runnerArgs+='--sdr-ai-gpu-plate'}
if($SdrAiGpuExpand){$runnerArgs+='--sdr-ai-gpu-expand'}
& $python @runnerArgs
$rc=$LASTEXITCODE
$resultPattern=if($SdrAiGpuExpand){'Results_RL_R27_*.zip'}elseif($SdrAiGpuPlate){'Results_RL_R26_*.zip'}else{'Results_RL_R23_*.zip'}
[void][System.Windows.Forms.MessageBox]::Show(('Exit code: '+$rc+'. Return '+$resultPattern+'.'),'FGS HDR AI Route Benchmark')
exit $rc
