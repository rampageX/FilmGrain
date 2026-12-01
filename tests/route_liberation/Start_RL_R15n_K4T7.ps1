param([string]$Ffmpeg,[string]$Sdr,[string]$Plate)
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
$candidate=Join-Path $here 'FilmGrain_Studio_RL_R15n_K4T7.exe'
$proof=Join-Path $here 'RL_R15n_CI_PROOF.txt'
$expected=[string]((Get-Content -LiteralPath $proof | Where-Object {$_ -like 'ExecutableSHA256=*'}) -replace '^ExecutableSHA256=','')
if(-not (Test-Path -LiteralPath $candidate -PathType Leaf)){throw 'R15n candidate EXE missing from test package.'}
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
    & $python $runner --check-asset $Asset --signal $Signal --ffmpeg $ffmpeg --sdr-sub-batch | Out-Host
    return ($LASTEXITCODE -eq 0)
}
$cached=@($remember.GetEnumerator() | Where-Object {$_.Key -like 'video.*'} | ForEach-Object {$_.Value})
$sdrDefaults=@((Join-Path 'E:\EnCoder\FilmGrain_Studio\RouteBenchmarkResults' 'R04_inputs_1830254de72b\sdr.mkv'),(Join-Path $benchmark '1080p SDR 24 30s HEVC.mp4'),(Join-Path $benchmark '1080p SDR 24 10s HEVC.mp4'),(Join-Path $benchmark '1080p SDR 29.97 30s HEVC.mp4'))+$cached
$sdrAsset=''
try{$sdrAsset=Resolve-Asset -Key 'video.sdr.effective-bt709.tv' -Explicit $Sdr -Defaults $sdrDefaults -Check {Test-SignalAsset $args[0] 'sdr'} -Title 'Select SDR effective BT.709 TV (missing tags accepted)' -Filter 'Video|*.mp4;*.mkv;*.mov;*.ts;*.m2ts;*.avi;*.webm;*.vob;*.mpg|All files|*.*' -Initial $benchmark}catch{Write-Warning ('SDR group unavailable: '+$_.Exception.Message)}
$plateAsset=''
$plateDefaults=@($remember.GetEnumerator() | Where-Object {$_.Key -like 'plate.*'} | ForEach-Object {$_.Value})+@('D:\Film_Grain\1080p\Kodak_Vision3_250D_1920x1080_24fps.mov','D:\Film_Grain\1080p\Ilford_Delta_3200_1920x1080_24fps_Soft.mov')
if($sdrAsset){
    try{$plateAsset=Resolve-Asset -Key 'plate.expand' -Explicit $Plate -Defaults $plateDefaults -Check {Test-SignalAsset $args[0] 'plate'} -Title 'Select Grain Plate' -Filter 'Video|*.mov;*.mkv;*.mp4;*.avi;*.webm;*.ts|All files|*.*' -Initial 'D:\Film_Grain\1080p'}catch{Write-Warning ('Plate unavailable: '+$_.Exception.Message)}
}
$argv=@($runner,'--candidate',$candidate,'--ffmpeg',$ffmpeg,'--out',$out,'--proof',$proof,'--sdr-sub-batch')
if($plateAsset){$argv+=@('--plate',$plateAsset)}
if($sdrAsset){$argv+=@('--sdr',$sdrAsset)}
& $python @argv
$rc=$LASTEXITCODE
[void][System.Windows.Forms.MessageBox]::Show(('Exit code: '+$rc+'; return Results_RL_R15n_*.zip.'),'FGS R15n finished')
exit $rc
