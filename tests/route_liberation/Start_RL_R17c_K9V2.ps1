param([string]$Ffmpeg,[string]$Plate,[string]$Sdr,[string]$Field,[string]$Vspipe)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$here=$PSScriptRoot
$python='D:\msys64\ucrt64\bin\python.exe'
if(-not (Test-Path -LiteralPath $python -PathType Leaf)){
    $cmd=Get-Command python.exe -ErrorAction SilentlyContinue
    if(-not $cmd){throw 'Python not found; no installation attempted.'}
    $python=$cmd.Source
}
$runner=Join-Path $here 'tests\route_liberation\r17_accept.py'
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
$candidate=Join-Path $here 'FilmGrain_Studio_RL_R17c_K9V2.exe'
$proof=Join-Path $here 'RL_R17c_CI_PROOF.txt'
$expected=[string]((Get-Content -LiteralPath $proof | Where-Object {$_ -like 'ExecutableSHA256=*'}) -replace '^ExecutableSHA256=','')
if(-not (Test-Path -LiteralPath $candidate -PathType Leaf)){throw 'R17c candidate EXE missing from test package.'}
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
$fieldAsset=''
$svpRoot=''
try{
    $sdrAsset=Resolve-Asset -Key 'video.sdr.r17.progressive' -Explicit $Sdr -Defaults ($videoCache+$defaults) -Check {Test-Signal $args[0] $false} -Title 'Select effective BT.709 TV SDR (not explicitly interlaced)' -Filter 'Video|*.mp4;*.mkv;*.mov;*.ts;*.vob;*.avi|All files|*.*' -Initial $benchmark
}catch{Write-Warning 'Ordinary SDR selection unavailable; independent Bob group will continue.'}
foreach($asset in (@($Field,$remember['video.sdr.r17.field'])+$videoCache+$defaults)){
    if($asset -and (Test-Signal $asset $true)){
        $fieldAsset=(Get-Item -LiteralPath $asset).FullName
        Save-Asset 'video.sdr.r17.field' $fieldAsset
        break
    }
}
if(-not $fieldAsset){Write-Host 'No existing BT.709 field asset; the runner will derive one short Bob fixture from SDR if available.'}
function Test-SvpAsset([string]$Asset){
    if(-not (Test-Path -LiteralPath $Asset -PathType Leaf)){return $false}
    $base=Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $Asset))
    foreach($rel in @('FilmGrain_OpenSVPFlow.vpy','Plugins\svpflow1_vs.dll','Plugins\svpflow2_vs.dll')){
        if(-not (Test-Path -LiteralPath (Join-Path $base $rel) -PathType Leaf)){return $false}
    }
    return $true
}
try{
    $vsp=Resolve-Asset -Key 'svp.vspipe' -Explicit $Vspipe -Defaults @('E:\EnCoder\FilmGrain_Studio\_OpenSVPFlow\.venv\Scripts\vspipe.exe') -Check {Test-SvpAsset $args[0]} -Title 'Select installed OpenSVPFlow vspipe.exe' -Filter 'vspipe|vspipe.exe' -Initial 'E:\EnCoder\FilmGrain_Studio\_OpenSVPFlow\.venv\Scripts'
    $svpRoot=Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $vsp))
}catch{Write-Warning 'OpenSVPFlow unavailable; other groups will continue.'}
$argv=@($runner,'--candidate',$candidate,'--ffmpeg',$ffmpeg,'--out',$out,'--proof',$proof,'--plate',$plateAsset)
if($sdrAsset){$argv+=@('--sdr',$sdrAsset)}
if($fieldAsset){$argv+=@('--field',$fieldAsset)}
if($svpRoot){$argv+=@('--svp-root',$svpRoot)}
& $python @argv
$rc=$LASTEXITCODE
[void][System.Windows.Forms.MessageBox]::Show(('Exit code: '+$rc+'; return Results_RL_R17c_*.zip.'),'FGS R17c finished')
exit $rc
