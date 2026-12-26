$ErrorActionPreference='Stop'
Set-StrictMode -Version 2.0
$package=Split-Path -Parent $PSScriptRoot
$manifest=Join-Path $package 'SHA256.txt'
foreach($line in [IO.File]::ReadAllLines($manifest)){
    if($line -notmatch '^([0-9A-Fa-f]{64})  (.+)$'){throw 'Invalid package manifest'}
    $expected=$Matches[1];$name=$Matches[2]
    $path=Join-Path $package $name
    if(!(Test-Path -LiteralPath $path -PathType Leaf) -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ine $expected){throw "Package hash mismatch: $name"}
}
$info=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'BUILD_INFO.txt')
$commit=($info | Where-Object {$_ -match '^Commit=[0-9a-f]{40}$'})
if(@($commit).Count -ne 1){throw 'Invalid build identity'}
$short=$commit.Substring(7,8)
$root='E:\EnCoder\FilmGrain_Studio'
if(!(Test-Path -LiteralPath (Join-Path $root 'FilmGrain_Studio.exe') -PathType Leaf)){
    $root=(Read-Host 'Enter your existing FGS v5.6.3 directory').Trim().Trim('"')
}
$root=[IO.Path]::GetFullPath($root)
if(!(Test-Path -LiteralPath (Join-Path $root 'FilmGrain_Studio.exe') -PathType Leaf)){throw 'Existing FGS directory not found'}
if(!(Test-Path -LiteralPath (Join-Path $root '_EchoFG\EchoProducer.exe') -PathType Leaf)){throw 'Existing EchoFG runtime missing; use the complete FGS installation'}
Write-Host "FGS test root: $root"
Write-Host 'Close the normal FGS application first. Candidate EXEs have unique names; existing EXEs are not replaced. Settings are shared.'
if((Read-Host 'Continue? Y/N') -ine 'Y'){return}
$runtime=Join-Path $root '_OccFGv2'
$sourceRuntime=Join-Path $package '_OccFGv2'
if(Test-Path -LiteralPath $runtime){
    foreach($file in Get-ChildItem -LiteralPath $sourceRuntime -File -Recurse){
        $rel=$file.FullName.Substring($sourceRuntime.Length+1)
        $target=Join-Path $runtime $rel
        if(!(Test-Path -LiteralPath $target -PathType Leaf) -or (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ine (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash){throw 'Existing _OccFGv2 differs. Rename it before retrying; nothing was overwritten.'}
    }
}else{Copy-Item -LiteralPath $sourceRuntime -Destination $runtime -Recurse}
foreach($edition in @('FilmGrain_Studio','FilmGrain_Studio_Compact')){
    $name=$edition+'_OccFGv2_'+$short+'.exe'
    $source=Join-Path $package ($edition+'.exe')
    $target=Join-Path $root $name
    if(Test-Path -LiteralPath $target){
        if((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ine (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash){throw "Existing candidate differs: $target"}
    }else{Copy-Item -LiteralPath $source -Destination $target}
}
$choice=Read-Host 'Classic (1) or Compact (2, default)'
$edition=if($choice -eq '1'){'FilmGrain_Studio'}else{'FilmGrain_Studio_Compact'}
$exe=Join-Path $root ($edition+'_OccFGv2_'+$short+'.exe')
Write-Host "Launching $exe"
Start-Process -FilePath $exe -WorkingDirectory $root -ArgumentList '--interpolation=occfgv2'
