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
                if(hdr)Need((string)Get(st,"DirectArguments")==before,"HDR consumer changed");
                else{
                    var restored=Tokens((string)Get(st,"DirectArguments"));
                    Need(restored.SequenceEqual(Tokens(before).Take(Tokens(before).Count-1).Concat(new[]{"-vf","setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709","-color_primaries","bt709","-color_trc","bt709","-colorspace","bt709","output.mkv"})),"SDR consumer CICP contract");
                }
                var a=Tokens((string)Get(st,"PipeProducerArguments"));
                Need(a[0]==ff&&a[1]==source&&a[2]=="24000"&&a[3]=="1001"&&a[4]=="60000"&&a[5]=="1001","producer clock/path");
                Need(a[6]==(hdr?(sig=="smpte2084"?"PQ":"HLG"):"SDR")&&a[7]=="TV"&&a[8]==(hdr?"P10":"P8"),"producer signal");
                Need(a[12]==(backend==""?"cpu":backend),"explicit decode mode");
                Need(backend==""?a.Count==13:a.Count==14&&a[13]==(hdr?"p010le":"nv12"),"surface binding");
            }
            var reported=Media("bt709","yuv420p");
            Set(reported,"AvgFrameRate","7895040/263081");Set(reported,"NominalFrameRate","30/1");Set(reported,"VideoDuration","68.510677");
            object[] rateArgs={reported,"2x",null,""};
            Need((bool)Call("EchoBackendCore","TryTargetRate",rateArgs)&&(string)Get(rateArgs[2],"Rational")=="60/1","EchoFG exact nominal 2x target");
            var recovered=Stage(source,ff,false,"");
            Call("EchoBackendCore","AttachStage",recovered,root,source,reported,false);
            var recoveredArgs=Tokens((string)Get(recovered,"PipeProducerArguments"));
            Need(recoveredArgs[2]=="30"&&recoveredArgs[3]=="1","EchoFG nominal native source clock");
            Set(reported,"NominalFrameRate","0/0");
            Reject(()=>Call("EchoBackendCore","AttachStage",Stage(source,ff,false,""),root,source,reported,false),"EchoFG native clock bound silently bypassed");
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
                var timed=Tokens((string)Call("EchoBackendCore","BuildTimedSdrPipe",Join(pipe)));
                Need(timed[timed.IndexOf("-vf")+1].EndsWith(",format=yuv420p,setfield=prog,showinfo=checksum=0")&&timed[timed.IndexOf("-pix_fmt")+1]=="yuv420p","timed upstream preserves color graph and emits PTS metadata");
                Need(timed.Contains("-copyts")&&!timed.Contains("-start_at_zero")&&!timed.Contains("-r")&&!timed.Contains("-progress")&&timed[timed.IndexOf("-fps_mode:v")+1]=="passthrough","timed upstream does not index or rebase PTS");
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
            var clockEvidence=new List<string>{"ECHO_CLOCK source_timebase=1/1000 first_pts=-20","ECHO_CLOCK last_pts=80 last_duration=12 previous_delta=59 tail_frames=1","ECHO_STATS={\"input_frames\":4,\"output_frames\":7}"};
            Need((long)Call("VfrCandidateHostCore","ValidateEchoClock",clockEvidence,"60/1")==7,"EchoFG independent exact frame count");
            clockEvidence[2]="ECHO_STATS={\"input_frames\":4,\"output_frames\":6}";
            Reject(()=>Call("VfrCandidateHostCore","ValidateEchoClock",clockEvidence,"60/1"),"EchoFG rejected false output count");
            var stateDefault=new Dictionary<string,string>();
            Need(!(bool)Call("EchoBackendCore","Enabled",stateDefault),"default backend changed");
            stateDefault["FG_INTERPOLATION_BACKEND"]="EchoFG";
            Need((bool)Call("EchoBackendCore","Enabled",stateDefault),"explicit internal backend not selected");
            Console.WriteLine("PASS E8 shared producer selection, hard-decode fail-closed and upstream graph (GPU NOT_RUN)");
            var echo=new Dictionary<string,string>{{"FG_INTERPOLATION_ENGINE","ECHOFG"},{"FG_SVP_INTERPOLATE","1"},{"FG_SVP_HDR_BACKEND","CPU10"},{"FG_SVP_SPEED","invalid-svp-option"},{"FG_ECHO_SCENE_THRESHOLD","12.50"},{"FG_ECHO_SYNTH_SCALE","4"}};
            var normalized=(IDictionary<string,string>)Call("EchoBackendCore","NormalizeState",echo);
            string previousCandidate=Environment.GetEnvironmentVariable("FGS_VFR_CANDIDATE");
            try{
                Environment.SetEnvironmentVariable("FGS_VFR_CANDIDATE","1");
                Need((bool)Call("EchoBackendCore","RequiresExactTransportTimeline",normalized),"candidate EchoFG must bind ordinary SDR pipe timeline, even when not MPEG-TS");
                var hdrCandidate=Media("smpte2084","yuv420p10le");
                Need((bool)Call("EchoBackendCore","RequiresTimedSdrTransport",hdrCandidate,normalized),"candidate HDR conversion uses original timed decoder, not workfile");
                Need(!(bool)Call("EchoBackendCore","RequiresTimedSdrTransport",Media("bt709","yuv420p"),normalized),"SDR does not use HDR transport");
                var hdrStage=Stage(source,ff,false,"");
                var hdrConsumer=new List<string>{"-f","yuv4mpegpipe","-i","pipe:0","-i",source,"-filter_complex","[0:v:0]null[vout]","-map","[vout]","-map","1:a?","-c:v","h264_nvenc","out.mkv"};
                Call("EchoBackendCore","AttachTimedSdrTransport",hdrStage,@"C:\Tool\ffprobe.exe",source,hdrCandidate,hdrConsumer,"hable","");
                Need(Tokens((string)Get(hdrStage,"PipeProducerArguments")).Contains("hdr_sdr_pipe=1")&&Get(hdrStage,"BeforeRunPreparation")!=null,"HDR H264/HEVC uses same timed SDR producer contract as AV1");
                var hdrAligned=(List<string>)Call("SharedHdrPreprocessCore","BuildPipeTimeline",hdrConsumer,source,0.0,0.267);
                Need(hdrAligned.Contains("-copyts")&&hdrAligned.Contains("bt709")&&hdrAligned[hdrAligned.IndexOf("-filter_complex")+1].Contains("setpts=PTS+round(0.267/TB)"),"HDR pipe original audio/video delay and SDR output tags");
                Need(!(bool)Call("EchoBackendCore","RequiresExactTransportTimeline",new Dictionary<string,string>()),"ordinary non-Echo route unchanged");
                var direct=new List<string>{"-f","yuv4mpegpipe","-i","pipe:0","-i",source,"-filter_complex","[0:v:0]settb=expr=1/60,setpts=N,fps=60/1[vout]","-map","[vout]","-map","1:a?","-r","60/1","-fps_mode:v","cfr","out.mkv"};
                var aligned=(List<string>)Call("SharedPipeTimelineCore","Build",direct,source,0.0,0.267,false);
                Need(aligned.Contains("-copyts")&&aligned.Contains("-itsoffset")&&!aligned.Contains("-r")&&aligned[aligned.IndexOf("-fps_mode:v")+1]=="passthrough"&&aligned[aligned.IndexOf("-filter_complex")+1].Contains("setpts=PTS+round(0.267/TB)"),"T600 report: preserve 267 ms source video delay after CFR normalization");
            }finally{Environment.SetEnvironmentVariable("FGS_VFR_CANDIDATE",previousCandidate);}
            Need(echo["FG_INTERPOLATION_ENGINE"]=="ECHOFG"&&normalized["FG_INTERPOLATION_ENGINE"]=="SVP"&&normalized["FG_INTERPOLATION_BACKEND"]=="EchoFG"&&normalized["FG_SVP_HDR_BACKEND"]=="GPU16","EchoFG state normalization");
            object[] opts={normalized,null,null,null};Need((bool)Call("EchoBackendCore","TryOptions",opts)&&(string)opts[1]=="12.5"&&(string)opts[2]=="4","EchoFG options");
            var invalid=new Dictionary<string,string>(normalized);invalid["FG_ECHO_SCENE_THRESHOLD"]="NaN";
            Need(!(bool)Call("EchoBackendCore","TryOptions",invalid,null,null,null),"Nonfinite threshold accepted");
            invalid=new Dictionary<string,string>(normalized);invalid["FG_ECHO_SYNTH_SCALE"]="3";
            Need(!(bool)Call("EchoBackendCore","TryOptions",invalid,null,null,null),"Invalid scale accepted");
            foreach(bool grain in new[]{false,true})foreach(bool bi in new[]{false,true}){
                 var state=new Dictionary<string,string>(normalized);
                 state["FG_ECHO_GRAIN_AWARE"]=grain?"true":"false";state["FG_ECHO_BIDIRECTIONAL"]=bi?"true":"false";
                 object[] motionOpts={state,null,null,null};
                 Need((bool)Call("EchoBackendCore","TryOptions",motionOpts),"Motion option validation");
                 var motion=(string[])Call("EchoBackendCore","MotionArguments",state);
                 Need(motion.Length==(grain?1:0)+(bi?1:0)&&motion.Contains("--grain-aware")==grain&&motion.Contains("--bidirectional")==bi,"Independent motion flags");
             }
             invalid=new Dictionary<string,string>(normalized);invalid["FG_ECHO_GRAIN_AWARE"]="bad";
             Need(!(bool)Call("EchoBackendCore","TryOptions",invalid,null,null,null),"Invalid grain option accepted");
             invalid=new Dictionary<string,string>(normalized);invalid["FG_ECHO_BIDIRECTIONAL"]="bad";
             Need(!(bool)Call("EchoBackendCore","TryOptions",invalid,null,null,null),"Invalid bidirectional option accepted");
             var dropin=Path.Combine(root,"_EchoFG","dropin");Directory.CreateDirectory(dropin);
            for(int i=0;i<23;i++)File.WriteAllBytes(Path.Combine(dropin,i+".cso"),new byte[0]);
            File.WriteAllBytes(Path.Combine(dropin,"ToRgb.cso"),new byte[0]);
            Need(((string)Call("EchoBackendCore","DependencyReason",root)).Contains("ToYuv.cso"),"Missing shader accepted");
            File.WriteAllBytes(Path.Combine(dropin,"ToYuv.cso"),new byte[0]);
            Need((string)Call("EchoBackendCore","DependencyReason",root)==""&&!Directory.Exists(Path.Combine(root,"_OpenSVPFlow")),"Independent dependency failed");
            Need((string)Call("EchoBackendCore","FilePrefix",normalized)=="_EchoFG"&&(string)Call("SharedSvpCore","BackendFileSuffix",normalized)=="","EchoFG filename");
            var stage=New("BridgeExecutionStage");Set(stage,"ToolPath",ff);
            Set(stage,"DirectArguments","-f yuv4mpegpipe -i pipe:0 -c:v hevc_nvenc output.mkv");
            string svp=Path.Combine(root,"_OpenSVPFlow","vspipe.exe");
            Call("SharedSvpCore","AttachProducer",stage,svp,Path.Combine(root,"missing.vpy"),Path.Combine(root,"missing-plugins"),source,normalized,"60000/1001");
            var tokens=Tokens((string)Get(stage,"PipeProducerArguments"));
            Need(!tokens.Any(t=>t.Contains("plugin_dir=")||t.Contains("missing.vpy")||t.Contains("speed=")),"SVP options leaked into EchoFG plan");
            var req=New("BridgeExecutionRequest");Set(req,"ToolPath",ff);Set(req,"DirectProcess",true);
            var stages=(System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(T("BridgeExecutionStage")));
            stages.Add(stage);Set(req,"DirectStages",stages);
            string consumer=(string)Get(stage,"DirectArguments");
            Call("EchoBackendCore","AttachPrepared",req,root,source,Media("bt709","yuv420p"),normalized);
            var final=Tokens((string)Get(stage,"PipeProducerArguments"));
            Need(!final.Contains("--grain-aware")&&!final.Contains("--bidirectional"),"Legacy defaults emitted motion flags");
            Need(Path.GetFileName((string)Get(stage,"PipeProducerPath"))=="EchoProducer.exe"&&final[10]=="12.5"&&final[11]=="4"&&final[12]=="cpu"&&Tokens((string)Get(stage,"DirectArguments")).Contains("setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709"),"Prepared options/consumer mismatch");
            foreach(bool grain in new[]{false,true})foreach(bool bi in new[]{false,true}){
                var state=new Dictionary<string,string>(normalized);
                state["FG_ECHO_GRAIN_AWARE"]=grain?"true":"false";state["FG_ECHO_BIDIRECTIONAL"]=bi?"true":"false";
                var motionStage=New("BridgeExecutionStage");Set(motionStage,"ToolPath",ff);Set(motionStage,"DirectArguments",consumer);
                Call("SharedSvpCore","AttachProducer",motionStage,svp,Path.Combine(root,"missing.vpy"),Path.Combine(root,"missing-plugins"),source,state,"60000/1001");
                stages.Clear();stages.Add(motionStage);
                Call("EchoBackendCore","AttachPrepared",req,root,source,Media("bt709","yuv420p"),state);
                var argv=Tokens((string)Get(motionStage,"PipeProducerArguments"));
                Need(argv.Take(13).SequenceEqual(final.Take(13))&&argv.Contains("--grain-aware")==grain&&argv.Contains("--bidirectional")==bi,"Actual producer flag forwarding");
            }
            stages.Clear();stages.Add(stage); // Restore original request for existing HDR notice assertions.
            int[] storedIndices={0,8,7,5,6,4,2,3};
            for(int display=0;display<storedIndices.Length;display++)Need((int)Call("NvencInterpolationCore","StoredIndex",display)==storedIndices[display]&&(int)Call("NvencInterpolationCore","DisplayIndex",storedIndices[display])==display,"Editor mapping");
            Need((int)Call("NvencInterpolationCore","DisplayIndex",1)==0&&(string)Call("NvencInterpolationCore","Engine",5)=="ECHOFG","Legacy/editor mapping");
            foreach(string signal in new[]{"smpte2084","arib-std-b67"}){
                var hdrState=new Dictionary<string,string>(echo);hdrState["FG_HDR_POLICY"]="PRESERVE";hdrState["FG_MODE"]="HEVC";hdrState["FG_GRAIN_ENABLED"]="0";
                object[] hdrArgs={Media(signal,"yuv420p10le"),hdrState,null,null,null};
                Need((bool)Call("SharedInterpolationBypassCore","TryResolve",hdrArgs),"Echo HDR route resolve");
                string notice=(string)hdrArgs[3];Need(notice.Contains("EchoFG")&&!notice.Contains("OpenSVP")&&!notice.Contains("8-bit motion analysis"),"Echo HDR route notice");
                var prep=Activator.CreateInstance(T("BridgePreparedExecution"),I,null,new object[]{req,false,ff,new List<string>{source}},null);Set(stage,"StageText","HEVC final encode");
                Call("SharedInterpolationBypassCore","Attach",prep,notice);
                Need(((string)Get(stage,"StageText")).Contains("EchoFG")&&!((string)Get(stage,"StageText")).Contains("OpenSVP"),"Echo HDR stage notice");
            }
            const string graph="[0:v:0]format=p010le,format=yuv420p,settb=expr=1001/48000,setpts=N,fps=fps=48000/1001:round=near:eof_action=pass[vout]";
            const string tv="setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709",pc="setparams=range=full:color_primaries=bt709:color_trc=bt709:colorspace=bt709";
            var original=new[]{"-f","yuv4mpegpipe","-i","pipe:0","-i",source,"-filter_complex",graph,"-map","[vout]","-c:v","h264_nvenc","output.mkv"};
            foreach(string range in new[]{"TV","PC"}){
                var corrected=Tokens((string)Call("EchoBackendCore","StampDirectSdrConsumerSignal",Join(original),range));
                string stamp=range=="PC"?pc:tv;
                Need(corrected[corrected.IndexOf("-filter_complex")+1]=="[0:v:0]"+stamp+","+graph.Substring(7),"SDR complex graph signal not restored");
                Need(corrected[corrected.IndexOf("-colorspace")+1]=="bt709"&&corrected[corrected.IndexOf("-color_primaries")+1]=="bt709"&&corrected[corrected.IndexOf("-color_trc")+1]=="bt709"&&!corrected.Contains("-color_range"),"SDR output CICP or range contract");
                Need(Tokens((string)Call("EchoBackendCore","StampDirectSdrConsumerSignal",Join(corrected),range)).SequenceEqual(corrected),"Repeated SDR stamp");
            }
            var explicitTags=original.Take(original.Length-1).Concat(new[]{"-color_range","tv","-color_primaries","bt2020","-color_trc","smpte2084","-colorspace","bt2020nc","output.mkv"});
            var retained=Tokens((string)Call("EchoBackendCore","StampDirectSdrConsumerSignal",Join(explicitTags),"TV"));
            Need(retained.Skip(retained.IndexOf("-color_range")).SequenceEqual(new[]{"-color_range","tv","-color_primaries","bt2020","-color_trc","smpte2084","-colorspace","bt2020nc","output.mkv"}),"Explicit downstream signal overwritten");
            Console.WriteLine("PASS E10b SDR Y4M source/output signal, explicit tags and idempotence (GPU NOT_RUN)");
            Console.WriteLine("PASS E9 independent dependencies, options, production binding and naming (GPU NOT_RUN)");
        }finally{Directory.Delete(root,true);}
    }
}
'@
[E8Contract]::Run((Resolve-Path -LiteralPath $Exe).Path)
