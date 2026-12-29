[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$DestinationRoot)
$ErrorActionPreference='Stop'
$src=$PSScriptRoot
$dest=[IO.Path]::GetFullPath($DestinationRoot)
if(Test-Path -LiteralPath $dest){throw 'Deblock destination already exists'}
$vswhere=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs=(& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath | Select-Object -First 1)
if(!$vs){throw 'MSVC not found'}
Import-Module (Join-Path $vs 'Common7\Tools\Microsoft.VisualStudio.DevShell.dll')
Enter-VsDevShell -VsInstallPath $vs -SkipAutomaticLocation -DevCmdArguments '-arch=x64 -host_arch=x64'
$fxc=(Get-Command fxc.exe -ErrorAction Stop).Source
$stage=Join-Path $env:RUNNER_TEMP ('FGS-deblock-'+[Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($stage)|Out-Null
try {
  Copy-Item -LiteralPath (Join-Path $src 'upstream') -Destination $stage -Recurse
  foreach($f in @('Worker.cpp','NutRelay.h','RelayTest.cpp','shaders.json')){Copy-Item -LiteralPath (Join-Path $src $f) -Destination $stage}
  Push-Location -LiteralPath $stage
  try {
    Copy-Item -LiteralPath (Join-Path $src "fixtures/mp2-raw420.nut") -Destination .
    & cl.exe /nologo /std:c++17 /EHsc /O2 /MT RelayTest.cpp /Fe:RelayTest.exe
    if($LASTEXITCODE -ne 0){throw "NUT relay test build failed"}
    & .\RelayTest.exe mp2-raw420.nut fixture-out.nut
    if($LASTEXITCODE -ne 0){throw "NUT relay MP2 regression failed"}
    $shaders=Get-Content -LiteralPath shaders.json -Raw | ConvertFrom-Json
    $rc=@('#include "upstream/resource.h"','IDR_DEBLOCK_NET FILE "upstream/deblock_net.bin"')
    foreach($q in $shaders){
      $args=@('/nologo','/O2','/T','cs_5_0','/Fo',($q.name+'.cso'),('upstream/'+$q.source))+@($q.defines)
      & $fxc @args
      if($LASTEXITCODE -ne 0){throw ('Shader failed: '+$q.name)}
      $rc+=($q.id+' FILE "'+$q.name+'.cso"')
    }
    $rc | Set-Content -LiteralPath Worker.rc -Encoding ascii
    & rc.exe /nologo /fo Worker.res Worker.rc
    if($LASTEXITCODE -ne 0){throw 'Resource compile failed'}
    & cl.exe /nologo /std:c++17 /EHsc /O2 /MT /DUNICODE /D_UNICODE Worker.cpp upstream/Deblock.cpp Worker.res /Fe:FgsDeblock.exe /link d3d11.lib dxgi.lib
    if($LASTEXITCODE -ne 0){throw 'Native Deblock build failed'}
    & .\FgsDeblock.exe --self-test
    if($LASTEXITCODE -ne 0){throw 'Explicit WARP reference self-test failed'}
    [IO.Directory]::CreateDirectory($dest)|Out-Null
    Copy-Item -LiteralPath FgsDeblock.exe -Destination $dest
    Copy-Item -LiteralPath (Join-Path $src 'UPSTREAM.txt') -Destination $dest
    Copy-Item -LiteralPath (Join-Path $src 'upstream/LICENSE.txt') -Destination (Join-Path $dest 'GPL-3.0.txt')
  }finally{Pop-Location}
}finally{Remove-Item -LiteralPath $stage -Recurse -Force}
