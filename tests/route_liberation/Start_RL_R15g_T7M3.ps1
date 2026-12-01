param([string]$Ffmpeg,[string]$Hdr,[string]$Sdr,[string]$SdrPc)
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
$candidate=Join-Path $here 'FilmGrain_Studio_RL_R15g_T7M3.exe'
$proof=Join-Path $here 'RL_R15g_CI_PROOF.txt'
$expected=[string]((Get-Content -LiteralPath $proof | Where-Object {$_ -like 'ExecutableSHA256=*'}) -replace '^ExecutableSHA256=','')
if(-not (Test-Path -LiteralPath $candidate -PathType Leaf)){throw 'R15g candidate EXE missing from test package.'}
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
function Test-SignalAsset([string]$Asset,[string]$Signal){
    if(-not (Test-Path -LiteralPath $Asset -PathType Leaf)){return $false}
    & $python $runner --check-asset $Asset --signal $Signal --ffmpeg $ffmpeg | Out-Host
    return ($LASTEXITCODE -eq 0)
}
$cached=@($remember.GetEnumerator() | Where-Object {$_.Key -like 'video.*'} | ForEach-Object {$_.Value})
$hdrDefaults=@((Join-Path $benchmark '1080p HLG 50 30s HEVC.mp4'),(Join-Path 'E:\EnCoder\FilmGrain_Studio\RouteBenchmarkResults' 'R04_inputs_1830254de72b\hlg.mkv'))+$cached
$sdrDefaults=@((Join-Path 'E:\EnCoder\FilmGrain_Studio\RouteBenchmarkResults' 'R04_inputs_1830254de72b\sdr.mkv'))+$cached
$hdrAsset='';$sdrAsset=''
try{$hdrAsset=Resolve-Asset -Key 'video.hdr.bt2020.tv' -Explicit $Hdr -Defaults $hdrDefaults -Check {Test-SignalAsset $args[0] 'hdr'} -Title 'Select HDR PQ or HLG BT.2020 TV' -Filter 'Video|*.mp4;*.mkv;*.mov;*.ts;*.m2ts;*.avi;*.webm;*.vob;*.mpg|All files|*.*' -Initial $benchmark}catch{Write-Warning ('HDR group unavailable: '+$_.Exception.Message)}
try{$sdrAsset=Resolve-Asset -Key 'video.sdr.effective-bt709.tv' -Explicit $Sdr -Defaults $sdrDefaults -Check {Test-SignalAsset $args[0] 'sdr'} -Title 'Select SDR effective BT.709 TV (missing tags accepted)' -Filter 'Video|*.mp4;*.mkv;*.mov;*.ts;*.m2ts;*.avi;*.webm;*.vob;*.mpg|All files|*.*' -Initial $benchmark}catch{Write-Warning ('SDR group unavailable: '+$_.Exception.Message)}
$pcAsset=''
if($SdrPc){
    & $python $runner --check-asset $SdrPc --signal sdr --ffmpeg $ffmpeg --gpu-digital-batch --require-pc | Out-Host
    if($LASTEXITCODE -eq 0){$pcAsset=(Get-Item -LiteralPath $SdrPc).FullName}
}
if(-not $pcAsset){
    $known=Join-Path $out 'Results_RL_R15b_e2036bfe32cc\pc-sdr.mkv'
    if((Test-Path -LiteralPath $known -PathType Leaf) -and (Get-FileHash -LiteralPath $known -Algorithm SHA256).Hash -eq 'ab1844d2c0cc23867ba784a8b513a9c979577a7326dfb753b81814003c684d00'){
        $pcAsset=$known
    }
}
if(-not $pcAsset){
    foreach($asset in (@($remember['video.sdr.effective-bt709.pc-source'])+$cached)){
        if($asset -and (Test-Path -LiteralPath $asset -PathType Leaf)){
            & $python $runner --check-asset $asset --signal sdr --ffmpeg $ffmpeg --gpu-digital-batch --require-pc | Out-Host
            if($LASTEXITCODE -eq 0){$pcAsset=(Get-Item -LiteralPath $asset).FullName;break}
        }
    }
}
if($pcAsset){Save-Asset 'video.sdr.effective-bt709.pc-source' $pcAsset}
$argv=@($runner,'--candidate',$candidate,'--ffmpeg',$ffmpeg,'--out',$out,'--proof',$proof,'--gpu-digital-batch')
if($pcAsset){$argv+=@('--sdr-pc',$pcAsset)}
if($hdrAsset){$argv+=@('--hdr',$hdrAsset)}
if($sdrAsset){$argv+=@('--sdr',$sdrAsset)}
& $python @argv
$rc=$LASTEXITCODE
[void][System.Windows.Forms.MessageBox]::Show(('Exit code: '+$rc+'; return Results_RL_R15g_*.zip.'),'FGS R15g finished')
exit $rc
