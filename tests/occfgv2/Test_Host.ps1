param([Parameter(Mandatory=$true)][string]$Exe,[Parameter(Mandatory=$true)][string]$Root)
$ErrorActionPreference='Stop'
$asm=[Reflection.Assembly]::LoadFrom($Exe)
$type=@($asm.GetTypes() | Where-Object {$_.Name -eq 'EchoBackendCore'})
if($type.Count -ne 1){throw 'EchoBackendCore type missing'}
$flags=[Reflection.BindingFlags]'Static,NonPublic,Public'
$dep=$type[0].GetMethod('DependencyReason',$flags)
$verify=$type[0].GetMethod('VerifyExperimentalRuntime',$flags)
$dir=$type[0].GetMethod('RuntimeDir',$flags)
$prefix=$type[0].GetMethod('FilePrefix',$flags)
$state=[Collections.Generic.Dictionary[string,string]]::new()
$state.Add('FG_INTERPOLATION_ENGINE','ECHOFG');$state.Add('FG_SVP_INTERPOLATE','1')
$stateArgs=[object[]]::new(1);$stateArgs[0]=$state
try {
    foreach($mode in @('EchoFGProfile','OccFGv2')) {
        $env:FGS_ECHO_EXPERIMENT=$mode
        if($dep.Invoke($null,@($Root)) -ne ''){throw 'Runtime dependency check failed'}
        $verify.Invoke($null,@($Root))
        if($dir.Invoke($null,@($Root)) -ne (Join-Path $Root ('_'+$mode))){throw 'Incorrect runtime route'}
        if($prefix.Invoke($null,$stateArgs) -ne ('_'+$mode)){throw 'Incorrect output suffix'}
        $shader=Join-Path $Root ('_'+$mode+'\dropin\0.cso')
        $bytes=[IO.File]::ReadAllBytes($shader)
        try {
            [IO.File]::WriteAllBytes($shader,[byte[]]@(0,1,2,3))
            $rejected=$false;try{$verify.Invoke($null,@($Root))}catch{$rejected=$true}
            if(!$rejected){throw 'Corrupt shader was accepted'}
        } finally {[IO.File]::WriteAllBytes($shader,$bytes)}
        $verify.Invoke($null,@($Root))
    }
    Remove-Item Env:FGS_ECHO_EXPERIMENT -ErrorAction SilentlyContinue
    if($dir.Invoke($null,@($Root)) -ne (Join-Path $Root '_EchoFG')){throw 'Stable EchoFG route changed'}
    if($prefix.Invoke($null,$stateArgs) -ne '_EchoFG'){throw 'Stable suffix changed'}
    $env:FGS_ECHO_EXPERIMENT='unrecognized'
    $rejected=$false;try{$dir.Invoke($null,@($Root))}catch{$rejected=$true}
    if(!$rejected){throw 'Unknown experimental mode accepted'}
    Write-Host 'PASS experimental route, complete runtime SHA256, corrupt shader rejection, default EchoFG unchanged (GPU NOT_RUN)'
} finally {Remove-Item Env:FGS_ECHO_EXPERIMENT -ErrorAction SilentlyContinue}
