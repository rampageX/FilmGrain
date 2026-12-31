param([Parameter(Mandatory=$true)][string]$Exe,[Parameter(Mandatory=$true)][string]$Root)
$ErrorActionPreference='Stop'
$flags=[Reflection.BindingFlags]'Static,NonPublic,Public'
$instance=[Reflection.BindingFlags]'Instance,NonPublic,Public'
$asm=[Reflection.Assembly]::LoadFrom((Get-Item -LiteralPath $Exe).FullName)
$test=Join-Path $Root ('cache & ( ) ^ % ! 中文-'+[guid]::NewGuid().ToString('N'))
$null=[IO.Directory]::CreateDirectory($test)
try {
    $method=$asm.GetType('FilmGrainStudioPreview.RifeHevcCore',$true).GetMethod('PersistentCacheDirectory',$flags)
    $cache=[string]$method.Invoke($null,[object[]]@($test))
    if($cache -ne (Join-Path $test '_RifeCache') -or (Test-Path -LiteralPath $cache)){throw 'Cache path must be stable and preparation read-only'}
    $work=Join-Path $test ('__FGS_RIFE_WORK_'+[guid]::NewGuid().ToString('N'))
    $null=[IO.Directory]::CreateDirectory($cache)
    $null=[IO.Directory]::CreateDirectory($work)
    $marker=Join-Path $cache 'persistent.marker'
    [IO.File]::WriteAllText($marker,'persistent')
    $type=$asm.GetType('FilmGrainStudioPreview.BridgeExecutionRequest',$true)
    $request=[Activator]::CreateInstance($type,$true)
    $type.GetProperty('RifeOwnedWorkDirectory',$instance).SetValue($request,$work,$null)
    $cleanup=$asm.GetType('FilmGrainStudioPreview.BridgeExecutionCore',$true).GetMethod('CleanupTemporaryFiles',$flags)
    $cleanup.Invoke($null,[object[]]@($request))
    if((Test-Path -LiteralPath $work) -or !(Test-Path -LiteralPath $marker)){throw 'Task cleanup damaged persistent cache'}
    Write-Host 'RIFE persistent cache host contract PASS'
} finally {
    if(Test-Path -LiteralPath $test){Remove-Item -LiteralPath $test -Recurse -Force}
}
