param([string]$Ffmpeg,[string]$Sdr,[string]$Source601,[string]$Plate)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$here=$PSScriptRoot
$python='D:\msys64\ucrt64\bin\python.exe'
if(-not (Test-Path -LiteralPath $python -PathType Leaf)){
    $cmd=Get-Command python.exe -ErrorAction SilentlyContinue
    if(-not $cmd){throw 'Python not found; no installation attempted.'}
    $python=$cmd.Source
}
$runner=Join-Path $here 'tests\route_liberation\r15_expand.py'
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
$candidate=Join-Path $here 'FilmGrain_Studio_RL_R15i_Q6T9.exe'
$proof=Join-Path $here 'RL_R15i_CI_PROOF.txt'
$expected=[string]((Get-Content -LiteralPath $proof | Where-Object {$_ -like 'ExecutableSHA256=*'}) -replace '^ExecutableSHA256=','')
if(-not (Test-Path -LiteralPath $candidate -PathType Leaf)){throw 'R15i candidate EXE missing from test package.'}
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
function Test-SignalAsset([string]$Asset,[string]$Signal,[bool]$RequirePc=$false){
    if(-not (Test-Path -LiteralPath $Asset -PathType Leaf)){return $false}
    $p=@($runner,'--check-asset',$Asset,'--signal',$Signal,'--ffmpeg',$ffmpeg,'--source-lut-batch')
    if($RequirePc){$p+=@('--require-pc')}
    & $python @p | Out-Host
    return ($LASTEXITCODE -eq 0)
}
function Verified-Asset([string]$Path,[string]$Hash){
    if((Test-Path -LiteralPath $Path -PathType Leaf) -and (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -eq $Hash){return $Path}
    return ''
}
$cached=@($remember.GetEnumerator() | Where-Object {$_.Key -like 'video.*'} | ForEach-Object {$_.Value})
$priorPc=Verified-Asset (Join-Path $out 'Results_RL_R15b_e2036bfe32cc\pc-sdr.mkv') 'ab1844d2c0cc23867ba784a8b513a9c979577a7326dfb753b81814003c684d00'
$prior601=Verified-Asset (Join-Path $out 'Results_RL_R14c_f7d7e8e420f7\r14-pal-bob\short.mkv') '2865cbc976d096b1498d3240851135a6038a85eba23778a20f4e879187203c2b'
$sdrAsset='';$asset601='';$plateAsset=''
try{
    if(-not $Sdr){
        foreach($asset in (@($remember['video.sdr.effective-bt709.pc-source'],$priorPc)+$cached)){
            if($asset -and (Test-SignalAsset $asset 'sdr' $true)){
                $sdrAsset=(Get-Item -LiteralPath $asset).FullName
                Save-Asset 'video.sdr.effective-bt709.pc-source' $sdrAsset
                break
            }
        }
    }
    if(-not $sdrAsset){
        $sdrAsset=Resolve-Asset -Key 'video.sdr.effective-bt709.pc-source' -Explicit $Sdr -Defaults (@($remember['video.sdr.effective-bt709.tv'],(Join-Path $benchmark '1080p SDR 25 20s H264.mp4'))+$cached) -Check {Test-SignalAsset $args[0] 'sdr'} -Title 'Select effective BT.709; PC preferred, TV converted only if needed' -Filter 'Video|*.mp4;*.mkv;*.mov;*.ts;*.m2ts;*.avi;*.webm;*.vob;*.mpg|All files|*.*' -Initial $benchmark
    }
}catch{Write-Warning ('PC BT.709 group unavailable: '+$_.Exception.Message)}
try{
    $asset601=Resolve-Asset -Key 'video.sdr.601-geometry' -Explicit $Source601 -Defaults (@($prior601)+$cached+@((Join-Path $benchmark 'BT.601 bt470m VTS_01_1.VOB'),(Join-Path $benchmark 'BT.601 VTS_01_1.VOB'))) -Check {Test-SignalAsset $args[0] '601'} -Title 'Select explicit BT.601 source (PC/TV, progressive or automatic Bob)' -Filter 'Video|*.mp4;*.mkv;*.mov;*.ts;*.m2ts;*.avi;*.webm;*.vob;*.mpg|All files|*.*' -Initial $benchmark
}catch{Write-Warning ('BT.601 group unavailable: '+$_.Exception.Message)}
$plateDefaults=@($remember.GetEnumerator() | Where-Object {$_.Key -like 'plate.*'} | ForEach-Object {$_.Value})+@('D:\Film_Grain\1080p\Kodak_Vision3_250D_1920x1080_24fps.mov','D:\Film_Grain\1080p\Ilford_Delta_3200_1920x1080_24fps_Soft.mov')
if($sdrAsset){
    try{$plateAsset=Resolve-Asset -Key 'plate.expand' -Explicit $Plate -Defaults $plateDefaults -Check {Test-SignalAsset $args[0] 'plate'} -Title 'Select Grain Plate' -Filter 'Video|*.mov;*.mkv;*.mp4;*.avi;*.webm;*.ts|All files|*.*' -Initial 'D:\Film_Grain\1080p'}catch{Write-Warning ('Plate unavailable: '+$_.Exception.Message)}
}
$argv=@($runner,'--candidate',$candidate,'--ffmpeg',$ffmpeg,'--out',$out,'--proof',$proof,'--source-lut-batch')
if($sdrAsset){$argv+=@('--sdr',$sdrAsset)}
if($asset601){$argv+=@('--source601',$asset601)}
if($plateAsset){$argv+=@('--plate',$plateAsset)}
& $python @argv
$rc=$LASTEXITCODE
[void][System.Windows.Forms.MessageBox]::Show(('Exit code: '+$rc+'; return Results_RL_R15i_*.zip.'),'FGS R15i finished')
exit $rc
