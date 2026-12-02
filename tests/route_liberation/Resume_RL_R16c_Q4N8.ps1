param([string]$Ffmpeg,[string]$Plate)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$here=$PSScriptRoot
$python='D:\msys64\ucrt64\bin\python.exe'
if(-not (Test-Path -LiteralPath $python -PathType Leaf)){
    $cmd=Get-Command python.exe -ErrorAction SilentlyContinue
    if(-not $cmd){throw 'Python not found; no installation attempted.'}
    $python=$cmd.Source
}
$runner=Join-Path $here 'tests\route_liberation\r16c_mixed_601.py'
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
$candidate=Join-Path $here 'FilmGrain_Studio_RL_R16c_T9K6.exe'
$proof=Join-Path $here 'RL_R16c_CI_PROOF.txt'
$expected=[string]((Get-Content -LiteralPath $proof | Where-Object {$_ -like 'ExecutableSHA256=*'}) -replace '^ExecutableSHA256=','')
if(-not (Test-Path -LiteralPath $candidate -PathType Leaf)){throw 'R16c candidate EXE missing from test package.'}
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
$prior=Join-Path $out 'Results_RL_R16c_25f49d653f08.zip'
if(-not (Test-Path -LiteralPath $prior -PathType Leaf)){throw 'Original Results_RL_R16c_25f49d653f08.zip is required in RouteBenchmarkResults; no encode started.'}
& $python $runner --candidate $candidate --ffmpeg $ffmpeg --out $out --proof $proof --plate $plateAsset --ui-driver (Join-Path $here 'R16cLutUiAudit_Q4N8.exe') --ui-proof (Join-Path $here 'RL_R16c_UI_RESUME_Q4N8_PROOF.txt') --resume $prior
$rc=$LASTEXITCODE
[void][System.Windows.Forms.MessageBox]::Show(('Exit code: '+$rc+'; return Results_RL_R16c_*.zip.'),'FGS R16c finished')
exit $rc
