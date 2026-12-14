[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$BaseArchive,
    [Parameter(Mandatory=$true)][string]$EngineDirectory,
    [Parameter(Mandatory=$true)][string]$HostDirectory,
    [Parameter(Mandatory=$true)][string]$Destination
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version 2.0
$repo=Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$lockFile=Join-Path $PSScriptRoot 'rife-vfr-candidate-lock.json'
$lock=Get-Content -LiteralPath $lockFile -Raw | ConvertFrom-Json
function NeedHash([string]$path,[string]$hash){
    if(!(Test-Path -LiteralPath $path -PathType Leaf) -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ine $hash){throw "Candidate hash mismatch: $path"}
}
function ChildPath([string]$root,[string]$relative){
    $prefix=[IO.Path]::GetFullPath($root).TrimEnd('\')+'\'
    $full=[IO.Path]::GetFullPath((Join-Path $root $relative))
    if([IO.Path]::IsPathRooted($relative) -or !$full.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)){throw "Invalid candidate manifest path: $relative"}
    return $full
}
$BaseArchive=(Get-Item -LiteralPath $BaseArchive).FullName
$EngineDirectory=(Get-Item -LiteralPath $EngineDirectory).FullName
$HostDirectory=(Get-Item -LiteralPath $HostDirectory).FullName
$Destination=[IO.Path]::GetFullPath($Destination)
if(Test-Path -LiteralPath $Destination){throw 'Candidate destination exists; no overwrite.'}
NeedHash $BaseArchive $lock.baseStableSHA256
$manifestFile=Join-Path $EngineDirectory 'VFR_CANDIDATE_MANIFEST.json'
NeedHash $manifestFile $lock.engineManifestSHA256
$m=Get-Content -LiteralPath $manifestFile -Raw | ConvertFrom-Json
if($m.commit -ne $lock.engineCommit -or [string]$m.run -ne [string]$lock.engineRun -or $m.gpu -ne 'NOT_RUN'){throw 'Candidate engine provenance mismatch.'}
$files=@($m.files.PSObject.Properties)
if($files.Count -ne 43){throw 'Candidate engine manifest count mismatch.'}
foreach($p in $files){NeedHash (ChildPath $EngineDirectory $p.Name) $p.Value}
foreach($p in $lock.workerSHA256.PSObject.Properties){NeedHash (Join-Path (Join-Path $EngineDirectory 'RifeWorker') $p.Name) $p.Value}
$parent=[IO.Path]::GetDirectoryName($Destination)
$null=[IO.Directory]::CreateDirectory($parent)
$work=Join-Path $parent ('__FGS_VFR_STAGE_'+[guid]::NewGuid().ToString('N'))
try{
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory($BaseArchive,$work)
    # Never stage into an existing installation; the verified base is extracted anew.
    $kit=Join-Path $work '_RifeSetup'
    $echo=Join-Path $work '_EchoFG'
    if(!(Test-Path -LiteralPath $kit -PathType Container) -or !(Test-Path -LiteralPath $echo -PathType Container) -or (Test-Path -LiteralPath (Join-Path $work '_RifeWorker'))){throw 'Unexpected base layout.'}
    $accepted=Join-Path $kit 'rife-distribution-lock.json'
    $acceptedHash=(Get-FileHash -LiteralPath $accepted -Algorithm SHA256).Hash
    Copy-Item -LiteralPath (Join-Path $HostDirectory 'FilmGrain_Studio_NET_Preview.exe') -Destination (Join-Path $work 'FilmGrain_Studio.exe') -Force
    Copy-Item -LiteralPath (Join-Path $HostDirectory 'FilmGrain_Studio_Compact.exe') -Destination (Join-Path $work 'FilmGrain_Studio_Compact.exe') -Force
    Remove-Item -LiteralPath $echo -Recurse -Force
    Copy-Item -LiteralPath (Join-Path $EngineDirectory 'EchoFG') -Destination $echo -Recurse
    foreach($p in $files){if($p.Name.StartsWith('EchoFG/',[StringComparison]::Ordinal)){NeedHash (ChildPath $echo $p.Name.Substring(7)) $p.Value}}
    $bin=Join-Path $kit 'WorkerBinaries'
    foreach($p in $lock.workerSHA256.PSObject.Properties){
        $from=Join-Path (Join-Path $EngineDirectory 'RifeWorker') $p.Name
        $to=Join-Path $bin $p.Name
        Copy-Item -LiteralPath $from -Destination $to -Force
        NeedHash $to $p.Value
    }
    foreach($name in @('Install_RifeFromKit.ps1','Install_RifeRuntimeUI.ps1')){
        Copy-Item -LiteralPath (Join-Path (Join-Path $repo 'dotnet\RifeWorker') $name) -Destination $kit -Force
    }
    Copy-Item -LiteralPath $lockFile -Destination $kit
    NeedHash $accepted $acceptedHash
    $manifest=Join-Path $kit 'SHA256SUMS.txt'
    $entries=@(Get-ChildItem -LiteralPath $kit -Recurse -File | Where-Object {$_.FullName -ne $manifest} | Sort-Object FullName | ForEach-Object {
        (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash+'  '+$_.FullName.Substring($kit.Length+1)
    })
    $entries | Set-Content -LiteralPath $manifest -Encoding UTF8
    $evidence=Join-Path $work '_VfrCandidateEvidence'
    $null=[IO.Directory]::CreateDirectory($evidence)
    foreach($name in @('VFR_CANDIDATE_MANIFEST.json','ProductionSourceHashes.json','FrozenSourceHashes.json','Relay.log','TimedUpstream.log')){
        Copy-Item -LiteralPath (Join-Path $EngineDirectory $name) -Destination $evidence
    }
    [IO.File]::WriteAllText((Join-Path $work 'FGS_VFR_CANDIDATE.txt'),$lock.engineCommit+[Environment]::NewLine,[Text.Encoding]::ASCII)
    [ordered]@{hostCommit=$env:GITHUB_SHA;engineCommit=$lock.engineCommit;engineRun=$lock.engineRun;gpu='NOT_RUN';acceptedLockSHA256=$acceptedHash;classicSHA256=(Get-FileHash -LiteralPath (Join-Path $work 'FilmGrain_Studio.exe')).Hash;compactSHA256=(Get-FileHash -LiteralPath (Join-Path $work 'FilmGrain_Studio_Compact.exe')).Hash} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $evidence 'HostIntegration.json') -Encoding UTF8
    if(Test-Path -LiteralPath $Destination){throw 'Candidate destination appeared.'}
    [IO.Directory]::Move($work,$Destination)
    Write-Host "VFR integrated internal candidate staged: $Destination"
}finally{
    if(Test-Path -LiteralPath $work){Remove-Item -LiteralPath $work -Recurse -Force}
}
