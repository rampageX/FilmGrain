[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$DestinationRoot)
$ErrorActionPreference='Stop'
Set-StrictMode -Version 2.0

# Both experiment CI and the formal Windows release call this same builder.
# Never build in a caller-supplied CMD string or distribute developer artifacts.
$root=$PSScriptRoot
$dest=[IO.Path]::GetFullPath($DestinationRoot)
if (Test-Path -LiteralPath $dest) { throw "EchoFG runtime destination already exists: $dest" }
# Prefer the proven windows-2022 runner installation; discover other VS installs
# for local release builds. Validate real files instead of a stale exit code.
$candidates=@()
if ($env:ProgramFiles) { $candidates+= (Join-Path $env:ProgramFiles 'Microsoft Visual Studio\2022\Enterprise') }
$vswhere=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if (Test-Path -LiteralPath $vswhere -PathType Leaf) {
    $discovered=@(& $vswhere -latest -prerelease -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath)
    if ($LASTEXITCODE -eq 0) { $candidates+= $discovered }
}
$vs=$null
foreach ($candidate in $candidates) {
    if ($candidate -and (Test-Path -LiteralPath (Join-Path $candidate 'VC\Auxiliary\Build\vcvars64.bat') -PathType Leaf) -and (Test-Path -LiteralPath (Join-Path $candidate 'Common7\Tools\Microsoft.VisualStudio.DevShell.dll') -PathType Leaf)) {
        $vs=$candidate
        break
    }
}
if (!$vs) { throw 'EchoFG x64 MSVC toolchain not found.' }
Write-Host "[EchoFG] MSVC installation: $vs"
Import-Module (Join-Path $vs 'Common7\Tools\Microsoft.VisualStudio.DevShell.dll') -ErrorAction Stop
Enter-VsDevShell -VsInstallPath $vs -SkipAutomaticLocation -DevCmdArguments '-arch=x64 -host_arch=x64'
if (!(Get-Command cl.exe -ErrorAction SilentlyContinue)) { throw 'EchoFG MSVC compiler unavailable after initialization.' }
function Invoke-EchoTool {
    param([string]$Tool,[string[]]$Arguments)
    & $Tool @Arguments
    if ($LASTEXITCODE -ne 0) { throw "EchoFG build failed: $Tool (exit $LASTEXITCODE)" }
}
Push-Location -LiteralPath $root
try {
    Invoke-EchoTool 'python.exe' @('prepare.py')
    Invoke-EchoTool 'python.exe' @('prepare_dropin.py')
    $common=@('/nologo','/std:c++20','/EHsc','/O2','/W4','/MT','/DUNICODE','/D_UNICODE')
    Invoke-EchoTool 'cl.exe' ($common+@('CompileDropIn.cpp','ShaderLoader.cpp','/Fe:CompileDropIn.exe','/link','d3dcompiler.lib'))
    Invoke-EchoTool '.\CompileDropIn.exe' @('dropin')
    Invoke-EchoTool 'cl.exe' ($common+@('EchoDropIn.cpp','EchoFlow.cpp','EchoSynth11.cpp','ShaderLoader.cpp','/Fe:EchoDropIn.exe','/link','d3d11.lib','dxgi.lib','d3dcompiler.lib'))
    Invoke-EchoTool '.\EchoDropIn.exe' @('--compile-only')
    Invoke-EchoTool '.\EchoDropIn.exe' @('--self-test')
    Invoke-EchoTool 'cl.exe' ($common+@('EchoProducer.cpp','/Fe:EchoProducer.exe','/link','shell32.lib'))
    Invoke-EchoTool '.\EchoProducer.exe' @('--self-test')
    $shaderNames=@((0..22 | ForEach-Object { "$_.cso" }))+@('ToRgb.cso','ToYuv.cso')
    $shaderDest=Join-Path $dest 'dropin'
    [IO.Directory]::CreateDirectory($shaderDest) | Out-Null
    foreach ($name in $shaderNames) {
        $path=Join-Path $root ('dropin\'+$name)
        $bytes=[IO.File]::ReadAllBytes($path)
        if ($bytes.Length -lt 32 -or [Text.Encoding]::ASCII.GetString($bytes,0,4) -ne 'DXBC') { throw "Invalid EchoFG shader: $name" }
        Copy-Item -LiteralPath $path -Destination (Join-Path $shaderDest $name)
    }
    foreach ($name in @('EchoProducer.exe','EchoDropIn.exe','UPSTREAM.txt')) {
        Copy-Item -LiteralPath (Join-Path $root $name) -Destination (Join-Path $dest $name)
    }
    Copy-Item -LiteralPath (Join-Path $root 'upstream\EchoStorm-LICENSE.txt') -Destination (Join-Path $dest 'EchoStorm-LICENSE.txt')
    $expected=@('EchoProducer.exe','EchoDropIn.exe','UPSTREAM.txt','EchoStorm-LICENSE.txt')+@($shaderNames | ForEach-Object { 'dropin\'+$_ })
    $actual=@(Get-ChildItem -LiteralPath $dest -File -Recurse | ForEach-Object { $_.FullName.Substring($dest.TrimEnd('\').Length+1) })
    if (@(Compare-Object $expected $actual).Count -ne 0) { throw 'EchoFG runtime inventory mismatch.' }
    $expected | Sort-Object | ForEach-Object {
        "$( (Get-FileHash -LiteralPath (Join-Path $dest $_) -Algorithm SHA256).Hash )  $_"
    } | Set-Content -LiteralPath (Join-Path $dest 'SHA256.txt') -Encoding ascii
    Write-Host '[EchoFG] Runtime verified: two EXEs, 25 shaders, MIT license and provenance.'
} finally {
    Pop-Location
}
