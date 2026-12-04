param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
public static class E8Contract
{
    static Assembly asm;
    const BindingFlags S=BindingFlags.Static|BindingFlags.NonPublic;
    const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static Type T(string name){return asm.GetType("FilmGrainStudioPreview."+name,true);}
    static object New(string name){return Activator.CreateInstance(T(name),true);}
    static object Call(string type,string method,params object[] args){return T(type).GetMethod(method,S).Invoke(null,args);}
    static void Set(object o,string n,object v){var p=o.GetType().GetProperty(n,I);if(p!=null)p.SetValue(o,v,null);else o.GetType().GetField(n,I).SetValue(o,v);}
    static object Get(object o,string n){var p=o.GetType().GetProperty(n,I);return p!=null?p.GetValue(o,null):o.GetType().GetField(n,I).GetValue(o);}
    static void Need(bool ok,string msg){if(!ok)throw new InvalidOperationException(msg);}
    static List<string> Tokens(string s){return (List<string>)Call("HardwareDecodeCore","SplitArguments",s);}
    static string Join(IEnumerable<string> x){return (string)Call("SharedFrucCore","JoinArguments",x);}
    static object Media(string sig,string depth)
    {
        var m=New("MediaProbeInfo");
        Set(m,"AvgFrameRate","24000/1001");Set(m,"PixelFormat",depth);Set(m,"FieldOrder","progressive");
        Set(m,"ColorRange","tv");Set(m,"ColorTransfer",sig);Set(m,"ColorSpace",sig=="bt709"?"bt709":"bt2020nc");
        Set(m,"ColorPrimaries",sig=="bt709"?"bt709":"bt2020");return m;
    }
    static object Stage(string source,string ff,bool hdr,string backend)
    {
        var st=New("BridgeExecutionStage");Set(st,"ToolPath",ff);
        Set(st,"DirectArguments","-f yuv4mpegpipe -i pipe:0 -c:v hevc_nvenc output.mkv");
        var state=new Dictionary<string,string>{{"FG_INTERPOLATION_ENGINE","SVP"},{"FG_SVP_HDR10",hdr?"1":"0"}};
        if(backend!=""){state["FG_HWD_SOURCE"]=source;state["FG_HWD_BACKEND"]=backend;}
        Call("SharedSvpCore","AttachProducer",st,@"C:\svp\vspipe.exe",@"C:\svp\script.vpy",@"C:\svp\Plugins",source,state,"60000/1001");
        return st;
    }
    static void Reject(Action a,string label){bool bad=false;try{a();}catch(TargetInvocationException){bad=true;}Need(bad,label);}
    public static void Run(string exe)
    {
        asm=Assembly.LoadFrom(exe);
        string root=Path.Combine(Path.GetTempPath(),"Echo E8 & ( ) ^ % ! "+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root,"_EchoFG"));
        try{
            // Files are existence fixtures only; CI never executes these placeholders.
            foreach(string name in new[]{"EchoProducer.exe","EchoDropIn.exe"})File.WriteAllBytes(Path.Combine(root,"_EchoFG",name),new byte[0]);
            string source=Path.Combine(root,"source & ( ) ^ % !.mkv"),ff=@"C:\Tool & ( )\ffmpeg.exe";
            foreach(string sig in new[]{"bt709","smpte2084","arib-std-b67"})
            foreach(string backend in new[]{"","cuda","d3d11va"}){
                bool hdr=sig!="bt709";var m=Media(sig,hdr?"yuv420p10le":"yuv420p");
                var st=Stage(source,ff,hdr,backend);
                string before=(string)Get(st,"DirectArguments");
                Call("EchoBackendCore","AttachStage",st,root,source,m,backend!="");
                Need((string)Get(st,"DirectArguments")==before,"consumer changed");
                var a=Tokens((string)Get(st,"PipeProducerArguments"));
                Need(a[0]==ff&&a[1]==source&&a[2]=="24000"&&a[3]=="1001"&&a[4]=="60000"&&a[5]=="1001","producer clock/path");
                Need(a[6]==(hdr?(sig=="smpte2084"?"PQ":"HLG"):"SDR")&&a[7]=="TV"&&a[8]==(hdr?"P10":"P8"),"producer signal");
                Need(a[12]==(backend==""?"cpu":backend),"explicit decode mode");
                Need(backend==""?a.Count==13:a.Count==14&&a[13]==(hdr?"p010le":"nv12"),"surface binding");
            }
            var fail=Stage(source,ff,false,"");
            Reject(()=>Call("EchoBackendCore","AttachStage",fail,root,source,Media("bt709","yuv420p"),true),"requested HWD silently fell back");
            var hdrMedia=Media("smpte2084","yuv420p10le");
            var upstream=Stage(source,ff,false,"");
            Set(upstream,"PipeProducerArguments","--requests 1 --arg hdr_sdr_pipe=1 "+Get(upstream,"PipeProducerArguments"));
            var cpu=(List<string>)Call("SharedHdrPreprocessCore","BuildToSdr",source,"pipe:1",hdrMedia,"hable",false,"");
            var gpu=(List<string>)Call("SharedHdrPreprocessCore","BuildGpuArguments",cpu,null);
            foreach(var hdr in new[]{cpu,gpu}){
                var pipe=(List<string>)Call("SharedHdrPreprocessCore","BuildSdrNutArguments",hdr);
                int c=pipe.IndexOf("-c:v");pipe.RemoveRange(c,pipe.Count-c);
                pipe.AddRange(new[]{"-pix_fmt","yuv420p10le","-strict","-1","-fps_mode:v","passthrough","-f","yuv4mpegpipe","pipe:1"});
                var adapted=Tokens((string)Call("EchoBackendCore","BuildSdrPipe",Join(pipe),new[]{"24000","1001"}));
                Need(adapted[adapted.IndexOf("-vf")+1].StartsWith(pipe[pipe.IndexOf("-vf")+1]+",format=yuv420p,")&&adapted[adapted.IndexOf("-pix_fmt")+1]=="yuv420p","upstream filter retained");
                Need(adapted[adapted.IndexOf("-r")+1]=="24000/1001"&&adapted[adapted.IndexOf("-fps_mode:v")+1]=="cfr"&&adapted.Last()=="pipe:1"&&!adapted.Contains("hevc_nvenc"),"upstream clock/no workfile");
                if(hdr==gpu){
                    Set(upstream,"BeforeRunPreparation",new Func<string>(delegate{Set(upstream,"PipeInputArguments",Join(pipe));return "existing Vulkan tone map";}));
                    string before=(string)Get(upstream,"DirectArguments");
                    Call("EchoBackendCore","AttachStage",upstream,root,source,hdrMedia,false);
                    var args=Tokens((string)Get(upstream,"PipeProducerArguments"));
                    Need(Path.GetFileName((string)Get(upstream,"PipeProducerPath"))=="EchoDropIn.exe"&&args.SequenceEqual(new[]{"60000","1001","SDR","TV","10","2"}),"direct upstream stdin");
                    ((Func<string>)Get(upstream,"BeforeRunPreparation"))();
                    Need((string)Get(upstream,"DirectArguments")==before&&Tokens((string)Get(upstream,"PipeInputArguments")).SequenceEqual(adapted),"actual stage upstream adapter");
                }
            }
            var stateDefault=new Dictionary<string,string>();
            Need(!(bool)Call("EchoBackendCore","Enabled",stateDefault),"default backend changed");
            stateDefault["FG_INTERPOLATION_BACKEND"]="EchoFG";
            Need((bool)Call("EchoBackendCore","Enabled",stateDefault),"explicit internal backend not selected");
            Console.WriteLine("PASS E8 shared producer selection, hard-decode fail-closed and upstream graph (GPU NOT_RUN)");
        }finally{Directory.Delete(root,true);}
    }
}
'@
[E8Contract]::Run((Resolve-Path -LiteralPath $Exe).Path)
