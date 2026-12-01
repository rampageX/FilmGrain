param([string]$Ffmpeg,[string]$Hdr,[string]$Sdr)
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
$candidate=Join-Path $here 'FilmGrain_Studio_RL_R15b_Q9V4.exe'
$proof=Join-Path $here 'RL_R15b_CI_PROOF.txt'
$expected=[string]((Get-Content -LiteralPath $proof | Where-Object {$_ -like 'ExecutableSHA256=*'}) -replace '^ExecutableSHA256=','')
if(-not (Test-Path -LiteralPath $candidate -PathType Leaf)){throw 'R15b candidate EXE missing from test package.'}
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
    $p=@($runner,'--check-asset',$Asset,'--signal',$Signal,'--ffmpeg',$ffmpeg,'--pc-batch')
    if($RequirePc){$p+=@('--require-pc')}
    & $python @p | Out-Host
    return ($LASTEXITCODE -eq 0)
}
$cached=@($remember.GetEnumerator() | Where-Object {$_.Key -like 'video.*'} | ForEach-Object {$_.Value})
$knownHdr=@();$knownSdr=@()
if(Test-Path -LiteralPath $out -PathType Container){
    foreach($old in @(Get-ChildItem -LiteralPath $out -Directory -Filter 'Results_RL_R13b_*' -ErrorAction SilentlyContinue)){
        $pc=Join-Path $old.FullName 'hlg_pc.mkv'
        $meta=Join-Path $old.FullName 'summary.json'
        if((Test-Path -LiteralPath $pc -PathType Leaf) -and (Test-Path -LiteralPath $meta -PathType Leaf)){
            try{
                $savedResult=Get-Content -LiteralPath $meta -Raw | ConvertFrom-Json
                $accepted=@($savedResult.cases | Where-Object {$_.route -eq 'r13-hlg-pc-preserve' -and $_.status -eq 'PASS'})
                if($accepted.Count -eq 1 -and $accepted[0].fixture_sha256 -eq (Get-FileHash -LiteralPath $pc -Algorithm SHA256).Hash){$knownHdr+=@($pc)}
            }catch{Write-Warning 'Historical PC fixture proof unreadable; continuing.'}
        }
    }
    foreach($old in @(Get-ChildItem -LiteralPath $out -Directory -Filter 'Results_RL_R15b_*' -ErrorAction SilentlyContinue)){
        foreach($kind in @('hdr','sdr')){
            $pc=Join-Path $old.FullName ('pc-'+$kind+'.mkv')
            $meta=Join-Path $old.FullName ('pc-'+$kind+'-verified.json')
            if((Test-Path -LiteralPath $pc -PathType Leaf) -and (Test-Path -LiteralPath $meta -PathType Leaf)){
                try{
                    $m=Get-Content -LiteralPath $meta -Raw | ConvertFrom-Json
                    if($m.sha256 -eq (Get-FileHash -LiteralPath $pc -Algorithm SHA256).Hash){
                        if($kind -eq 'hdr'){$knownHdr+=@($pc)}else{$knownSdr+=@($pc)}
                    }
                }catch{Write-Warning 'Prior PC fixture proof unreadable; continuing.'}
            }
        }
    }
}
function Resolve-PCAsset([string]$Kind,[string]$Key,[string]$Explicit,[string[]]$Known,[string[]]$Defaults,[string]$Title){
    if($Explicit -and (Test-SignalAsset $Explicit $Kind)){
        $selected=(Get-Item -LiteralPath $Explicit).FullName
        Save-Asset $Key $selected
        return $selected
    }
    foreach($asset in (@($remember[$Key])+$Known+$cached)){
        if($asset -and (Test-SignalAsset $asset $Kind $true)){
            $selected=(Get-Item -LiteralPath $asset).FullName
            Save-Asset $Key $selected
            return $selected
        }
    }
    return Resolve-Asset -Key $Key -Explicit $Explicit -Defaults $Defaults -Check {Test-SignalAsset $args[0] $Kind} -Title $Title -Filter 'Video|*.mp4;*.mkv;*.mov;*.ts;*.m2ts;*.avi;*.webm;*.vob;*.mpg|All files|*.*' -Initial $benchmark
}
$hdrDefaults=@($remember['video.hdr.bt2020.tv'],(Join-Path $benchmark '1080p HLG 50 30s HEVC.mp4'))+$cached
$sdrDefaults=@($remember['video.sdr.effective-bt709.tv'],(Join-Path $benchmark '1080p SDR 25 20s H264.mp4'))+$cached
$hdrAsset='';$sdrAsset=''
try{$hdrAsset=Resolve-PCAsset -Kind 'hdr' -Key 'video.hdr.bt2020.pc-source' -Explicit $Hdr -Known $knownHdr -Defaults $hdrDefaults -Title 'Select BT.2020 PQ or HLG; PC preferred, TV converted if needed'}catch{Write-Warning ('HDR group unavailable: '+$_.Exception.Message)}
try{$sdrAsset=Resolve-PCAsset -Kind 'sdr' -Key 'video.sdr.effective-bt709.pc-source' -Explicit $Sdr -Known $knownSdr -Defaults $sdrDefaults -Title 'Select effective BT.709; PC preferred, TV converted if needed'}catch{Write-Warning ('SDR group unavailable: '+$_.Exception.Message)}
$argv=@($runner,'--candidate',$candidate,'--ffmpeg',$ffmpeg,'--out',$out,'--proof',$proof,'--pc-batch')
if($hdrAsset){$argv+=@('--hdr',$hdrAsset)}
if($sdrAsset){$argv+=@('--sdr',$sdrAsset)}
& $python @argv
$rc=$LASTEXITCODE
[void][System.Windows.Forms.MessageBox]::Show(('Exit code: '+$rc+'; return Results_RL_R15b_*.zip.'),'FGS R15b finished')
exit $rc
