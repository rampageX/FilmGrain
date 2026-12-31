param([Parameter(Mandatory=$true)][string]$Exe,[Parameter(Mandatory=$true)][string]$Root)
$ErrorActionPreference='Stop'
$asm=[Reflection.Assembly]::LoadFrom($Exe)
$type=@($asm.GetTypes() | Where-Object {$_.Name -eq 'EchoBackendCore'})
if($type.Count -ne 1){throw 'EchoBackendCore type missing'}
$flags=[Reflection.BindingFlags]'Static,NonPublic,Public'
$dep=$type[0].GetMethod('RuntimeDependencyReason',$flags)
$verify=$type[0].GetMethod('VerifyOccRuntime',$flags)
$dir=$type[0].GetMethod('RuntimeDir',$flags)
$prefix=$type[0].GetMethod('FilePrefix',$flags)
$normalize=$type[0].GetMethod('NormalizeState',$flags)
$state=[Collections.Generic.Dictionary[string,string]]::new()
$state.Add('FG_INTERPOLATION_ENGINE','OCCFGV3');$state.Add('FG_SVP_INTERPOLATE','1')
$stateArgs=[object[]]::new(1);$stateArgs[0]=$state
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
public static class OccRouteAudit {
    const BindingFlags S=BindingFlags.Static|BindingFlags.NonPublic;
    const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static Type T(Assembly a,string name){return a.GetType("FilmGrainStudioPreview."+name,true);}
    static void Set(object o,string n,object v){var p=o.GetType().GetProperty(n,I);if(p!=null)p.SetValue(o,v,null);else o.GetType().GetField(n,I).SetValue(o,v);}
    static object Get(object o,string n){var p=o.GetType().GetProperty(n,I);return p!=null?p.GetValue(o,null):o.GetType().GetField(n,I).GetValue(o);}
    public static void CheckMissing(Assembly a,string root){
        string missing=Path.Combine(root,"missing-"+Guid.NewGuid().ToString("N"));
        var dep=T(a,"EchoBackendCore").GetMethod("RuntimeDependencyReason",S);
        foreach(bool occ in new[]{false,true})
            if((string)dep.Invoke(null,new object[]{missing,occ})=="")throw new InvalidOperationException("Missing runtime silently substituted");
    }
    public static void CheckAliases(Assembly a){
        var type=T(a,"EchoBackendCore");
        var prefix=type.GetMethod("FilePrefix",S);
        var normalize=type.GetMethod("NormalizeState",S);
        var legacy=new Dictionary<string,string>{{"FG_INTERPOLATION_ENGINE","OCCFGV2"},{"FG_SVP_INTERPOLATE","1"}};
        if((string)prefix.Invoke(null,new object[]{legacy})!="_OccFGv3")throw new InvalidOperationException("Legacy engine did not migrate");
        var normalized=(IDictionary<string,string>)normalize.Invoke(null,new object[]{legacy});
        if(normalized["FG_INTERPOLATION_BACKEND"]!="OccFGv3")throw new InvalidOperationException("Legacy engine not canonicalized");
        normalized["FG_INTERPOLATION_BACKEND"]="OccFGv2";
        if((string)prefix.Invoke(null,new object[]{normalized})!="_OccFGv3")throw new InvalidOperationException("Legacy normalized backend did not migrate");
        var next=(IDictionary<string,string>)normalize.Invoke(null,new object[]{normalized});
        if(next["FG_INTERPOLATION_BACKEND"]!="OccFGv3")throw new InvalidOperationException("Legacy normalized backend not canonicalized");
    }
    public static void Run(Assembly a,string root,string mode){
        foreach(string signal in new[]{"bt709","smpte2084","arib-std-b67"}){
            var m=Activator.CreateInstance(T(a,"MediaProbeInfo"),true);
            bool hdr=signal!="bt709";
            Set(m,"AvgFrameRate","7895040/263081");Set(m,"NominalFrameRate","0/0");Set(m,"FieldOrder","progressive");
            Set(m,"PixelFormat",hdr?"yuv420p10le":"yuv420p");Set(m,"ColorRange","tv");Set(m,"ColorTransfer",signal);Set(m,"ColorSpace",hdr?"bt2020nc":"bt709");Set(m,"ColorPrimaries",hdr?"bt2020":"bt709");
            var stage=Activator.CreateInstance(T(a,"BridgeExecutionStage"),true);
            string source=Path.Combine(root,"source & ( ) ^ % !.mkv");
            Set(stage,"ToolPath",@"C:\Tool & ( )\ffmpeg.exe");Set(stage,"DirectArguments","-f yuv4mpegpipe -i pipe:0 -c:v hevc_nvenc output.mkv");
            var state=new Dictionary<string,string>{{"FG_INTERPOLATION_ENGINE","SVP"},{"FG_SVP_HDR10",hdr?"1":"0"},{"FG_HWD_SOURCE",source},{"FG_HWD_BACKEND","cuda"}};
            T(a,"SharedSvpCore").GetMethod("AttachProducer",S).Invoke(null,new object[]{stage,@"C:\svp\vspipe.exe",@"C:\svp\script.vpy",@"C:\svp\Plugins",source,state,"60000/1001"});
            T(a,"EchoBackendCore").GetMethod("AttachStageWithOptions",S).Invoke(null,new object[]{stage,root,source,m,true,"10","2",new string[0],mode=="OccFGv3"});
            var args=(List<string>)T(a,"HardwareDecodeCore").GetMethod("SplitArguments",S).Invoke(null,new[]{Get(stage,"PipeProducerArguments")});
            if((string)Get(stage,"PipeProducerPath")!=Path.Combine(root,"_"+mode,"EchoProducer.exe")||args[2]!="7895040"||args[3]!="263081"||args[9]!="vfr"||args[12]!="cuda"||args[13]!=(hdr?"p010le":"nv12"))throw new InvalidOperationException("Experimental VFR producer route mismatch: "+signal);
        }
    }
}
'@
# Test explicit independent selection, including a legacy environment override.
$env:FGS_ECHO_EXPERIMENT='EchoFGProfile'
try {
    if($dep.Invoke($null,@($Root,$true)) -ne ''){throw 'OccFGv3 runtime dependency check failed'}
    $verify.Invoke($null,@($Root))
    [OccRouteAudit]::Run($asm,$Root,'OccFGv3')
    if($dir.Invoke($null,@($Root,$true)) -ne (Join-Path $Root '_OccFGv3')){throw 'Incorrect runtime route'}
    if($prefix.Invoke($null,$stateArgs) -ne '_OccFGv3'){throw 'Incorrect output suffix'}
    $normalized=$normalize.Invoke($null,$stateArgs)
    if($normalized['FG_INTERPOLATION_ENGINE'] -ne 'SVP' -or $normalized['FG_INTERPOLATION_BACKEND'] -ne 'OccFGv3'){throw 'OccFGv3 state normalization failed'}
    [OccRouteAudit]::CheckAliases($asm)
    $shader=Join-Path $Root '_OccFGv3\dropin\0.cso'
    $bytes=[IO.File]::ReadAllBytes($shader)
    try {
        [IO.File]::WriteAllBytes($shader,[byte[]]@(0,1,2,3))
        $rejected=$false;try{$verify.Invoke($null,@($Root))}catch{$rejected=$true}
        if(!$rejected){throw 'Corrupt shader was accepted'}
    } finally {[IO.File]::WriteAllBytes($shader,$bytes)}
    $verify.Invoke($null,@($Root))
    if($dir.Invoke($null,@($Root,$false)) -ne (Join-Path $Root '_EchoFG')){throw 'Stable EchoFG route changed'}
    $state['FG_INTERPOLATION_ENGINE']='ECHOFG'
    if($prefix.Invoke($null,$stateArgs) -ne '_EchoFG'){throw 'Stable suffix changed'}
    if($dep.Invoke($null,@($Root,$false)) -ne ''){throw 'Packaged EchoFG runtime dependency check failed'}
    [OccRouteAudit]::Run($asm,$Root,'EchoFG')
    [OccRouteAudit]::CheckMissing($asm,$Root)
    $state['FG_INTERPOLATION_ENGINE']='OCCFGV3'
    if($prefix.Invoke($null,$stateArgs) -ne '_OccFGv3'){throw 'Switch back failed'}
    Write-Host 'PASS independent task selection, VFR routes, SHA256, corrupt shader rejection, EchoFG isolation (GPU NOT_RUN)'
} finally {Remove-Item Env:FGS_ECHO_EXPERIMENT -ErrorAction SilentlyContinue}
