$ErrorActionPreference='Stop'
Set-StrictMode -Version 2.0
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$stage=Join-Path $env:RUNNER_TEMP 'MVUtensilsAcceptance'
$name='FGS_MVUtensils_'+$env:GITHUB_SHA.Substring(0,8).ToUpperInvariant()+'_'+[Guid]::NewGuid().ToString('N').Substring(0,8).ToUpperInvariant()
$package=Join-Path $stage $name
$dest=Join-Path $package 'Candidate';$tools=Join-Path $package 'Tools';$source=Join-Path $package 'Source'
[void][IO.Directory]::CreateDirectory($tools);[void][IO.Directory]::CreateDirectory($source)
$base=Join-Path $env:RUNNER_TEMP 'FilmGrain_Studio_v5.8.1_Stable.zip'
gh release download v5.8.1 --repo rampageX/FilmGrain --pattern 'FilmGrain_Studio_v5.8.1_Stable.zip' --dir $env:RUNNER_TEMP
if($LASTEXITCODE -ne 0){throw 'Base Stable download failed'}
if((Get-FileHash -LiteralPath $base -Algorithm SHA256).Hash -ine '4668121606595be648a12f092f53d1a799e1c6408c15dffecbcca2c216e609d4'){throw 'Base Stable hash mismatch'}
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::ExtractToDirectory($base,$dest)
if(!(Test-Path -LiteralPath (Join-Path $dest 'FilmGrain_Config.default.ini')) -or !(Test-Path -LiteralPath (Join-Path $dest 'Lang'))){throw 'Unexpected base Stable layout'}
foreach($stem in @('FilmGrain_Studio','FilmGrain_Studio_Compact')){
    Remove-Item -LiteralPath (Join-Path $dest ($stem+'.exe'))
    Copy-Item -LiteralPath (Join-Path $repo ($stem+'.exe')) -Destination (Join-Path $dest ($stem+'_'+$env:GITHUB_SHA.Substring(0,8).ToUpperInvariant()+'.exe'))
}
Copy-Item -LiteralPath (Join-Path $repo 'FilmGrain_Config.default.ini') -Destination $dest -Force
if(Test-Path -LiteralPath (Join-Path $dest 'FilmGrain_Config.ini')){Remove-Item -LiteralPath (Join-Path $dest 'FilmGrain_Config.ini')}
$module=Join-Path $dest '_MVUtensils';[void][IO.Directory]::CreateDirectory($module)
foreach($file in @('Check_MVUtensils.vpy','FilmGrain_MVUtensils.vpy','FGS_MVUtensils.py','UPSTREAM.txt')){Copy-Item -LiteralPath (Join-Path $repo ('_MVUtensils/'+$file)) -Destination $module}
Copy-Item -LiteralPath (Join-Path $repo '_MVUtensils/Plugins') -Destination $module -Recurse
foreach($file in @('Start_MvuAcceptance.ps1','MvuProductionAudit.cs')){Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $tools}
Copy-Item -LiteralPath (Join-Path $repo 'tests/media_compatibility/MediaCompatibilityAudit.cs') -Destination $tools
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'START.cmd') -Destination $package
git -C $repo archive --format=zip ("--output="+(Join-Path $source 'FGS_Source.zip')) HEAD
if($LASTEXITCODE -ne 0){throw 'FGS source export failed'}
$third=Join-Path $repo '_Tests_Local/MVU_ThirdPartySource'
if(!(Test-Path -LiteralPath (Join-Path $third 'MVUtensils_Source.tar')) -or !(Test-Path -LiteralPath (Join-Path $third 'mingw-w64-fftw-3.3.11-2.src.tar.zst'))){throw 'Missing corresponding sources'}
$thirdZip=Join-Path $source 'MVUtensils_CorrespondingSource.zip'
[IO.Compression.ZipFile]::CreateFromDirectory($third,$thirdZip)
$thirdHash=(Get-FileHash -LiteralPath $thirdZip -Algorithm SHA256).Hash
@("Source: Source/MVUtensils_CorrespondingSource.zip","SHA256: $thirdHash","Existing base runtime components: https://github.com/rampageX/FilmGrain/releases/download/v5.8.1/ThirdParty_CorrespondingSource.zip","Base source SHA256: 0d205b42c0d64769377bc077adb55a59db9006defb942ea59a55afddfde2dcd1")|Set-Content -LiteralPath (Join-Path $module 'SOURCE_AND_LICENSES.txt') -Encoding ascii
@("commit=$env:GITHUB_SHA","run=$env:GITHUB_RUN_ID","CI=PASS","GPU=NVIDIA_NOT_RUN","base=v5.8.1","upstream=09c4fb0d835cf1f6c4678f39b6b2d8a57ec73523","fftw=3.3.11-2","published=false")|Set-Content -LiteralPath (Join-Path $package 'CI_PROOF.txt') -Encoding ascii
Get-ChildItem -LiteralPath $package -Recurse -File | Sort-Object FullName | ForEach-Object {
    (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash+'  '+$_.FullName.Substring($package.Length+1)
} | Set-Content -LiteralPath (Join-Path $package 'SHA256.txt') -Encoding utf8
& (Join-Path $tools 'Start_MvuAcceptance.ps1') -VerifyOnly
Write-Host "Verified candidate package $package"
