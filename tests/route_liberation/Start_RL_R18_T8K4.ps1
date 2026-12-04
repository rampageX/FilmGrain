param([string]$Ffmpeg,[string]$Sdr,[string]$Pq,[string]$Hlg,[string]$Grav,[switch]$ArgumentSelfTest,[switch]$S4GpuOnly,[switch]$S4PqOverlayOnly,[switch]$Av1DigitalExpand,[switch]$Av1DigitalOverlay,[switch]$Av1Plate,[switch]$Av1PlateLut,[switch]$Av1PlateHdr,[switch]$Av1PlatePqRetry,[switch]$Av1PlateBorder,[switch]$Av1PlateOverlayRetry,[string]$Plate)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$here=$PSScriptRoot
$python='D:\msys64\ucrt64\bin\python.exe'
if(-not (Test-Path -LiteralPath $python -PathType Leaf)){
    $cmd=Get-Command python.exe -ErrorAction SilentlyContinue
    if(-not $cmd){throw 'Python not found; no installation attempted.'}
    $python=$cmd.Source
}
$runner=Join-Path $here 'tests\route_liberation\r18_accept_T8K4.py'
if($ArgumentSelfTest){
    $runner=Join-Path $here 'r18_accept_T8K4.py'
    $sampleMap=@{
        FGS_R18_SDR='H:\Tester & ( ) ^ % ! -=\Benchmark\1080p SDR 25 20s H264.mp4'
        FGS_R18_PQ='H:\Tester & ( ) ^ % ! -=\Benchmark\1080p HDR 59.94 30s HEVC.mkv'
        FGS_R18_HLG='H:\Tester & ( ) ^ % ! -=\Benchmark\1080p HLG 50 30s HEVC.mp4'
    }
    $saved=@{}
    try{
        foreach($name in $sampleMap.Keys){
            $saved[$name]=[Environment]::GetEnvironmentVariable($name,'Process')
            [Environment]::SetEnvironmentVariable($name,$sampleMap[$name],'Process')
        }
        & $python $runner --self-test
        $selfExit=$LASTEXITCODE
    }finally{
        foreach($name in $sampleMap.Keys){[Environment]::SetEnvironmentVariable($name,$saved[$name],'Process')}
    }
    if($selfExit -ne 0){throw 'Python environment handoff regression failed'}
    Write-Host 'PASS R18 PowerShell-to-Python environment handoff with CMD metacharacters'
    exit 0
}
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
if($S4PqOverlayOnly){$S4GpuOnly=$true}
if($Av1PlatePqRetry){$Av1PlateHdr=$true}
if($Av1PlateOverlayRetry){$Av1PlateBorder=$true}
if($Av1PlateBorder){$Av1Plate=$true;$Av1PlateHdr=$true}
if($Av1PlateLut -or $Av1PlateHdr){$Av1Plate=$true}
$candidateName=if($Av1PlateBorder){'FilmGrain_Studio_AV1_GrainPlate_Border_K2R9.exe'}elseif($Av1PlateHdr){'FilmGrain_Studio_AV1_GrainPlate_HDR_J4Q7.exe'}elseif($Av1PlateLut){'FilmGrain_Studio_AV1_GrainPlate_LUT_M6K8.exe'}elseif($Av1Plate){'FilmGrain_Studio_AV1_GrainPlate_C7N4.exe'}elseif($Av1DigitalOverlay){'FilmGrain_Studio_AV1_Digital_Overlay_Q7M4.exe'}elseif($Av1DigitalExpand){'FilmGrain_Studio_AV1_Digital_Expand_W4M8.exe'}elseif($S4GpuOnly){'FilmGrain_Studio_RL_R18_S4_T8K4.exe'}else{'FilmGrain_Studio_RL_R18_T8K4.exe'}
$proofName=if($Av1PlateBorder){'AV1_GrainPlate_Border_K2R9_CI_PROOF.txt'}elseif($Av1PlateHdr){'AV1_GrainPlate_HDR_J4Q7_CI_PROOF.txt'}elseif($Av1PlateLut){'AV1_GrainPlate_LUT_M6K8_CI_PROOF.txt'}elseif($Av1Plate){'AV1_GrainPlate_CI_PROOF.txt'}elseif($Av1DigitalOverlay){'AV1_Digital_Overlay_CI_PROOF.txt'}elseif($Av1DigitalExpand){'AV1_Digital_Expand_CI_PROOF.txt'}elseif($S4GpuOnly){'RL_R18_S4_CI_PROOF.txt'}else{'RL_R18_CI_PROOF.txt'}
$candidate=Join-Path $here $candidateName
$proof=Join-Path $here $proofName
$expected=[string]((Get-Content -LiteralPath $proof | Where-Object {$_ -like 'ExecutableSHA256=*'}) -replace '^ExecutableSHA256=','')
if(-not (Test-Path -LiteralPath $candidate -PathType Leaf)){throw 'R18 candidate EXE missing from test package.'}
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
$out=Join-Path $here 'RouteBenchmarkResults'
$probe=Join-Path (Split-Path -Parent $ffmpeg) 'ffprobe.exe'
$benchmark='H:\Tester & ( ) ^ % ! -=\Benchmark'
if(-not (Test-Path -LiteralPath $benchmark -PathType Container)){$benchmark='H:\Tester\Benchmark'}
function Test-Signal([string]$Asset,[string]$Kind){
    if(-not (Test-Path -LiteralPath $Asset -PathType Leaf)){return $false}
    try{
        $raw=& $probe -v error -select_streams v:0 -show_entries 'stream=color_range,color_space,color_primaries,color_transfer,pix_fmt,field_order,width,height:format=duration' -of json $Asset
        if($LASTEXITCODE -ne 0){return $false}
        $v=($raw -join "`n" | ConvertFrom-Json).streams[0]
        if($v.field_order -in @('tt','tb','bt','bb')){return $false}
        if($Kind -eq 'sdr'){
            if($Av1Plate){
                if($Av1PlateBorder){foreach($tag in @($v.color_space,$v.color_primaries,$v.color_transfer)){if($tag -notin @('bt709','unknown','unspecified','',$null)){return $false}};if($v.color_range -eq 'pc' -or $v.pix_fmt -like 'yuvj*'){return $false}}
                $duration=0.0
                return ($v.color_transfer -notin @('smpte2084','arib-std-b67') -and [double]::TryParse(($raw -join "`n" | ConvertFrom-Json).format.duration,[Globalization.NumberStyles]::Float,[Globalization.CultureInfo]::InvariantCulture,[ref]$duration) -and $duration -gt 0 -and $duration -le 60 -and $v.width -gt 0 -and $v.height -gt 0 -and ($v.width % 2) -eq 0 -and ($v.height % 2) -eq 0)
            }
            foreach($tag in @($v.color_space,$v.color_primaries,$v.color_transfer)){if($tag -notin @('bt709','unknown','unspecified','',$null)){return $false}}
            if($S4GpuOnly -and $v.color_range -eq 'pc'){return $false}
            return ($v.color_range -in @('tv','pc','unknown','unspecified','',$null))
        }
        $tr=if($Kind -eq 'pq'){'smpte2084'}else{'arib-std-b67'}
        if($Av1PlateHdr){
            $duration=0.0
            return ((-not $Av1PlateBorder -or $v.color_range -eq 'tv') -and $v.color_range -in @('tv','pc') -and $v.color_space -eq 'bt2020nc' -and $v.color_primaries -eq 'bt2020' -and $v.color_transfer -eq $tr -and [double]::TryParse(($raw -join "`n" | ConvertFrom-Json).format.duration,[Globalization.NumberStyles]::Float,[Globalization.CultureInfo]::InvariantCulture,[ref]$duration) -and $duration -gt 0 -and $duration -le 60 -and $v.width -ge 8 -and $v.height -ge 8 -and ($v.width % 2) -eq 0 -and ($v.height % 2) -eq 0)
        }
        return ($v.color_range -eq 'tv' -and $v.color_space -eq 'bt2020nc' -and $v.color_primaries -eq 'bt2020' -and $v.color_transfer -eq $tr)
    }catch{return $false}
}
$defaults=@()
if(Test-Path -LiteralPath $benchmark -PathType Container){
    $defaults=@(Get-ChildItem -LiteralPath $benchmark -File | Where-Object {$_.Extension -in @('.mp4','.mkv','.mov','.ts','.vob','.avi')} | Sort-Object Name | ForEach-Object {$_.FullName})
}
$videoCache=@($remember.GetEnumerator() | Where-Object {$_.Key -like 'video.*'} | ForEach-Object {$_.Value})
$argv=@($runner,'--candidate',$candidate,'--ffmpeg',$ffmpeg,'--out',$out,'--proof',$proof)
if($S4GpuOnly){$argv+=@('--s4-gpu-only')}
if($S4PqOverlayOnly){$argv+=@('--s4-pq-overlay-only')}
if($Av1DigitalExpand){$argv+=@('--av1-digital-expand')}
if($Av1DigitalOverlay){$argv+=@('--av1-digital-overlay')}
if($Av1Plate){
    if($Av1PlateBorder){if($Av1PlateOverlayRetry){$argv+=@('--av1-plate-overlay-retry')};$argv+=@('--av1-plate-border','--lut',(Join-Path $here 'tests\route_liberation\R28_Reference_LUT.cube'))}elseif($Av1PlateHdr){if($Av1PlatePqRetry){$argv+=@('--av1-plate-pq-retry')};$argv+=@('--av1-plate-hdr','--lut',(Join-Path $here 'tests\route_liberation\R28_Reference_LUT.cube'))}elseif($Av1PlateLut){$argv+=@('--av1-plate-lut','--lut',(Join-Path $here 'tests\route_liberation\R28_Reference_LUT.cube'))}else{$argv+=@('--av1-plate')}
    $plateAsset=Resolve-Asset -Key 'plate.1080p' -Explicit $Plate -Defaults @('D:\Film_Grain\1080p\Kodak_Vision3_250D_1920x1080_24fps.mov','D:\Film_Grain\4K\Kodak_Vision3_250D.mov') -Check {Test-Path -LiteralPath $args[0] -PathType Leaf} -Title 'Select scanned Grain Plate MOV' -Filter 'Grain Plate|*.mov' -Initial 'D:\Film_Grain\1080p'
    $argv+=@('--plate',$plateAsset)
    $defaults=@((Join-Path $benchmark '1080p SDR 25 20s H264.mp4'))+$defaults
}
$videoEnv=@{}
$requiredKinds=@('sdr','pq','hlg')
if($S4PqOverlayOnly){$requiredKinds=@('pq')}
if($Av1DigitalExpand -or $Av1DigitalOverlay){$requiredKinds=@()}
if($Av1Plate){$requiredKinds=@('sdr')}
if($Av1PlateHdr){$requiredKinds=@('pq','hlg')}
if($Av1PlatePqRetry){$requiredKinds=@('pq')}
if($Av1PlateBorder){$requiredKinds=@('sdr','pq')}
if($Av1PlateOverlayRetry){$requiredKinds=@('sdr')}
foreach($kind in $requiredKinds){
    $varName='FGS_R18_'+$kind.ToUpperInvariant()
    $videoEnv[$varName]=[Environment]::GetEnvironmentVariable($varName,'Process')
    [Environment]::SetEnvironmentVariable($varName,$null,'Process')
    try{
        $explicit=Get-Variable -Name $kind -ValueOnly
        $selected=Resolve-Asset -Key ('video.r18.'+$kind) -Explicit $explicit -Defaults ($videoCache+$defaults) -Check {Test-Signal $args[0] $kind} -Title ('Select R18 '+$kind.ToUpperInvariant()+' source') -Filter 'Video|*.mp4;*.mkv;*.mov;*.ts;*.vob;*.avi|All files|*.*' -Initial $benchmark
        [Environment]::SetEnvironmentVariable($varName,$selected,'Process')
    }catch{Write-Warning ($kind+' source unavailable; independent groups continue.')}
}
if(-not $S4PqOverlayOnly -and -not $Av1DigitalExpand -and -not $Av1DigitalOverlay -and -not $Av1Plate){
    try{
        $gravAsset=Resolve-Asset -Key 'grav1synth.exe' -Explicit $Grav -Defaults @('E:\EnCoder\FFMpeg\grav1synth\grav1synth.exe') -Check {Test-Path -LiteralPath $args[0] -PathType Leaf} -Title 'Select grav1synth.exe' -Filter 'grav1synth|grav1synth.exe' -Initial 'E:\EnCoder\FFMpeg\grav1synth'
        $argv+=@('--grav',$gravAsset)
    }catch{Write-Warning 'Metadata-grain groups will be marked NOT_RUN.'}
}
$fgsim=Join-Path $here 'Utils\_FilmGrainSimplified'
if(Test-Path -LiteralPath (Join-Path $fgsim 'NoiseFallback_512x512_RGBA8.rgba') -PathType Leaf){$argv+=@('--fgsim',$fgsim)}
try{
    & $python @argv
    $runExit=$LASTEXITCODE
}finally{
    foreach($name in $videoEnv.Keys){[Environment]::SetEnvironmentVariable($name,$videoEnv[$name],'Process')}
}
exit $runExit
