[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$ArtifactRoot,
    [Parameter(Mandatory=$true)][string]$Destination
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version 2.0
$lock=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'rife-distribution-lock.json') -Raw | ConvertFrom-Json
function RequireHash([string]$path,[string]$expected){
    if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ine $expected){throw "RIFE kit digest mismatch: $path"}
}
$artifact=(Get-Item -LiteralPath $ArtifactRoot).FullName
$dest=[IO.Path]::GetFullPath($Destination)
if(Test-Path -LiteralPath $dest){throw 'RIFE setup destination already exists'}
$workers=@(Get-ChildItem -LiteralPath $artifact -Recurse -Directory -Filter 'WorkerBinaries')
if($workers.Count -ne 1){throw 'Expected one exact accepted WorkerBinaries directory'}
$worker=$workers[0].FullName
foreach($p in $lock.workerSHA256.PSObject.Properties){RequireHash (Join-Path $worker $p.Name) $p.Value}
# Git stores LF notices. Do not re-encode notices while staging.
foreach($p in $lock.nativeNoticesSHA256.PSObject.Properties){RequireHash (Join-Path (Join-Path $PSScriptRoot 'Notices\NativeRuntime') $p.Name) $p.Value}
$parent=[IO.Path]::GetDirectoryName($dest)
$null=[IO.Directory]::CreateDirectory($parent)
$tmp=Join-Path $parent ('__FGS_RIFE_SETUP_'+[guid]::NewGuid().ToString('N'))
$null=[IO.Directory]::CreateDirectory($tmp)
try{
    $bin=Join-Path $tmp 'WorkerBinaries';$null=[IO.Directory]::CreateDirectory($bin)
    foreach($p in $lock.workerSHA256.PSObject.Properties){
        Copy-Item -LiteralPath (Join-Path $worker $p.Name) -Destination $bin
        RequireHash (Join-Path $bin $p.Name) $p.Value
    }
    foreach($name in @('Install_RifeWorker.ps1','Install_RifeFromKit.ps1','Install_RifeRuntimeUI.ps1','INSTALL_RIFE.cmd','rife-lock.json','rife-distribution-lock.json','RIFE_DISTRIBUTION.md')){
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $tmp
    }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Notices') -Destination $tmp -Recurse
    Copy-Item -LiteralPath (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'LICENSE') -Destination (Join-Path $tmp 'FGS-LICENSE.txt')
    $entries=@(Get-ChildItem -LiteralPath $tmp -Recurse -File | Sort-Object FullName | ForEach-Object {
        (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash+'  '+$_.FullName.Substring($tmp.Length+1)
    })
    $entries | Set-Content -LiteralPath (Join-Path $tmp 'SHA256SUMS.txt') -Encoding UTF8
    if(Test-Path -LiteralPath $dest){throw 'RIFE setup destination appeared'}
    [IO.Directory]::Move($tmp,$dest)
    Write-Host "Verified optional RIFE setup staged: $dest"
}finally{if(Test-Path -LiteralPath $tmp){Remove-Item -LiteralPath $tmp -Recurse -Force}}
