param([string]$Ffmpeg,[string]$Sdr,[string]$Pq,[string]$Hlg,[string]$Grav ,[string]$Lut,[string]$Nvenc,[switch]$ArgumentSelfTest)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$here=$PSScriptRoot
$python='D:\msys64\ucrt64\bin\python.exe'
if(-not (Test-Path -LiteralPath $python -PathType Leaf)){
    $cmd=Get-Command python.exe -ErrorAction SilentlyContinue
    if(-not $cmd){throw 'Python not found; no installation attempted.'}
    $python=$cmd.Source
}
$runner=Join-Path $here 'tests\route_liberation\r28_retry_K4N7.py'
if($ArgumentSelfTest){
    $runner=Join-Path $here 'tests\route_liberation\r28_retry_K4N7.py'
    if(-not (Test-Path -LiteralPath $runner -PathType Leaf)){$runner=Join-Path $here 'r28_retry_K4N7.py'}
    & $python $runner --self-test
    exit $LASTEXITCODE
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
$candidateName='FilmGrain_Studio_RL_R28_Q6F8.exe'
$proofName='RL_R28_CI_PROOF.txt'
$candidate=Join-Path $here $candidateName
$proof=Join-Path $here $proofName
$expected=[string]((Get-Content -LiteralPath $proof | Where-Object {$_ -like 'ExecutableSHA256=*'}) -replace '^ExecutableSHA256=','')
if(-not (Test-Path -LiteralPath $candidate -PathType Leaf)){throw 'R28 candidate EXE missing from test package.'}
if($expected -ne '0CF2F6B490BAABD5427841C798685B32B7CC8095316C7A2A0EFAE78166E6EE6D' -or (Get-FileHash -LiteralPath $candidate -Algorithm SHA256).Hash -ne $expected){throw 'Original Q6F8 candidate SHA256 mismatch'}
Write-Host 'R28 K4N7: retry only SDR LUT + Expand + AV1 Metadata Grain (SMART audio)'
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
        $raw=& $probe -v error -select_streams v:0 -show_entries 'stream=color_range,color_space,color_primaries,color_transfer,pix_fmt,field_order' -of json $Asset
        if($LASTEXITCODE -ne 0){return $false}
        $v=($raw -join "`n" | ConvertFrom-Json).streams[0]
        if($v.field_order -in @('tt','tb','bt','bb')){return $false}
        if($Kind -eq 'sdr'){
            foreach($tag in @($v.color_space,$v.color_primaries,$v.color_transfer)){if($tag -notin @('bt709','unknown','unspecified','',$null)){return $false}}
            if($v.color_range -eq 'pc' -or $v.pix_fmt -like 'yuvj*'){return $false}
            return ($v.color_range -in @('tv','pc','unknown','unspecified','',$null))
        }
        $tr=if($Kind -eq 'pq'){'smpte2084'}else{'arib-std-b67'}
        return ($v.color_range -eq 'tv' -and $v.color_space -eq 'bt2020nc' -and $v.color_primaries -eq 'bt2020' -and $v.color_transfer -eq $tr)
    }catch{return $false}
}
$defaults=@()
if(Test-Path -LiteralPath $benchmark -PathType Container){
    $defaults=@(Get-ChildItem -LiteralPath $benchmark -File | Where-Object {$_.Extension -in @('.mp4','.mkv','.mov','.ts','.vob','.avi')} | Sort-Object Length | ForEach-Object {$_.FullName})
}
$videoCache=@($remember.GetEnumerator() | Where-Object {$_.Key -like 'video.*'} | ForEach-Object {$_.Value})
$argv=@($runner,'--candidate',$candidate,'--ffmpeg',$ffmpeg,'--out',$out,'--proof',$proof)
$videoEnv=@{}
$requiredKinds=@('sdr')
foreach($kind in $requiredKinds){
    $varName='FGS_R28_'+$kind.ToUpperInvariant()
    $videoEnv[$varName]=[Environment]::GetEnvironmentVariable($varName,'Process')
    [Environment]::SetEnvironmentVariable($varName,$null,'Process')
    try{
        $explicit=Get-Variable -Name $kind -ValueOnly
        if(-not $explicit){$explicit='H:\Tester & ( ) ^ % ! -=\Benchmark\2160p SDR-Untagged 23.98 110s VP9.mkv'}
        $selected=Resolve-Asset -Key ('video.r28.'+$kind) -Explicit $explicit -Defaults ($videoCache+$defaults) -Check {Test-Signal $args[0] $kind} -Title ('Select R28 '+$kind.ToUpperInvariant()+' source') -Filter 'Video|*.mp4;*.mkv;*.mov;*.ts;*.vob;*.avi|All files|*.*' -Initial $benchmark
        [Environment]::SetEnvironmentVariable($varName,$selected,'Process')
    }catch{Write-Warning ($kind+' source unavailable; independent groups continue.')}
}
try{
        $gravAsset=Resolve-Asset -Key 'grav1synth.exe' -Explicit $Grav -Defaults @('E:\EnCoder\FFMpeg\grav1synth\grav1synth.exe') -Check {Test-Path -LiteralPath $args[0] -PathType Leaf} -Title 'Select grav1synth.exe' -Filter 'grav1synth|grav1synth.exe' -Initial 'E:\EnCoder\FFMpeg\grav1synth'
        $argv+=@('--grav',$gravAsset)
    }catch{Write-Warning 'Metadata-grain groups will be marked NOT_RUN.'}
$adapter=Join-Path $here 'tests\route_liberation\RouteRuntimeAdapter.cs'
Add-Type -TypeDefinition ([IO.File]::ReadAllText($adapter))
function Test-R28Lut([string]$Asset){
    if(-not (Test-Path -LiteralPath $Asset -PathType Leaf)){return $false}
    try{
        $ok=[RouteRuntimeAdapter]::R28CanonicalLut($candidate,$Asset)
        if(-not $ok){Write-Warning ('GPU Normalized LUT parser rejected: '+$Asset)}
        return $ok
    }catch{Write-Warning ('LUT qualification failed: '+$Asset+' : '+$_.Exception.Message);return $false}
}
$reference=Join-Path $here 'tests\route_liberation\R28_Reference_LUT.cube'
$lutAsset=$reference
if(-not (Test-R28Lut $lutAsset)){throw 'Original bundled R28 reference LUT missing or rejected'}
if((Get-FileHash -LiteralPath $lutAsset -Algorithm SHA256).Hash -ne 'A9C9EBEF6DEC3C95E6AA4C86ABBf1028BAD5D48131F83CE19D5F567457B92327'){throw 'Original reference LUT SHA256 mismatch'}
Write-Host ('Qualified GPU LUT: '+$lutAsset)
$argv+=@('--lut',$lutAsset)
try{
    & $python @argv
    $runExit=$LASTEXITCODE
}finally{
    foreach($name in $videoEnv.Keys){[Environment]::SetEnvironmentVariable($name,$videoEnv[$name],'Process')}
}
exit $runExit
