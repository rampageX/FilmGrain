// Test-only reflection adapter. Never compiled into the shipping EXE.
using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Linq.Expressions;
using System.Linq;
using System.Threading;
using System.Globalization;
using System.Text.RegularExpressions;

public static class RouteRuntimeAdapter {
    const BindingFlags S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static Assembly asm;
    static Type T(string n){return asm.GetType("FilmGrainStudioPreview."+n,true);}
    static object New(string n){return Activator.CreateInstance(T(n),true);}
    static MethodInfo Static(string type,string method,int count){
        foreach(MethodInfo m in T(type).GetMethods(S))
            if(m.Name==method && m.GetParameters().Length==count)return m;
        throw new MissingMethodException(type,method);
    }
    static MethodInfo Instance(object o,string method,int count){
        foreach(MethodInfo m in o.GetType().GetMethods(I))
            if(m.Name==method && m.GetParameters().Length==count)return m;
        throw new MissingMethodException(o.GetType().FullName,method);
    }
    static object Read(object o,string n){
        PropertyInfo p=o.GetType().GetProperty(n,I);
        if(p!=null)return p.GetValue(o,null);
        FieldInfo f=o.GetType().GetField(n,I);
        if(f!=null)return f.GetValue(o);
        throw new MissingMemberException(o.GetType().FullName,n);
    }
    static void Set(object o,string n,object value){
        PropertyInfo p=o.GetType().GetProperty(n,I);
        if(p!=null){p.SetValue(o,value,null);return;}
        FieldInfo f=o.GetType().GetField(n,I);
        if(f!=null){f.SetValue(o,value);return;}
        throw new MissingMemberException(o.GetType().FullName,n);
    }
    static Delegate Handler(EventInfo evt,Action<object> callback){
        MethodInfo invoke=evt.EventHandlerType.GetMethod("Invoke");
        ParameterInfo[] args=invoke.GetParameters();
        if(args.Length<1 || args.Length>2)throw new InvalidOperationException("Unexpected event signature");
        ParameterExpression[] p=new ParameterExpression[args.Length];
        for(int i=0;i<args.Length;i++)p[i]=Expression.Parameter(args[i].ParameterType,"arg"+i);
        return Expression.Lambda(evt.EventHandlerType,
            Expression.Invoke(Expression.Constant(callback),Expression.Convert(p[p.Length-1],typeof(object))),p).Compile();
    }
    static object WaitCore(object core,object[] args,int seconds){
        using(var done=new ManualResetEvent(false)){
            object result=null;
            EventInfo evt=core.GetType().GetEvent("Completed",I);
            Delegate h=Handler(evt,delegate(object v){result=v;done.Set();});
            evt.AddEventHandler(core,h);
            try{
                Instance(core,"Start",args.Length).Invoke(core,args);
                if(!done.WaitOne(TimeSpan.FromSeconds(seconds))){
                    Instance(core,"Cancel",0).Invoke(core,null);
                    if(!done.WaitOne(TimeSpan.FromSeconds(30)))throw new TimeoutException("Core cancellation did not complete; stop process tree");
                    throw new TimeoutException("Production core timed out and was cancelled");
                }
                return result;
            }finally{evt.RemoveEventHandler(core,h);}
        }
    }
    static bool Inside(string path,string root){
        string r=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(r,StringComparison.OrdinalIgnoreCase);
    }
    static void CheckOwned(string path,string root){
        if(!Inside(path,root))throw new InvalidOperationException("Output escaped isolated directory: "+path);
        if(File.Exists(path))throw new IOException("Output already exists: "+path);
    }
    static void HdrRequire(bool ok,string message){if(!ok)throw new Exception("RL-R02b "+message);}
    static void CheckHdrPolicy(object media,string mode,string policy,string engine,string grain,bool enabled,bool reject,bool toSdr,bool bypass,bool hdrSvp){
        var state=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
            {"FG_MODE",mode},{"FG_HDR_POLICY",policy},{"FG_SVP_INTERPOLATE",engine==""?"0":"1"},
            {"FG_INTERPOLATION_ENGINE",engine},{"FG_GRAIN_ENGINE",grain},{"FG_GRAIN_ENABLED",enabled?"1":"0"},
            {"FG_FPS_MODE","SOURCE"},{"FG_DEINTERLACE","OFF"},{"FG_SVP_HDR_BACKEND","GPU16"}
        };
        var before=new Dictionary<string,string>(state);
        object[] args={media,state,null,"",""};
        bool ok=(bool)Static("SharedInterpolationBypassCore","TryResolve",5).Invoke(null,args);
        string label=mode+"/"+policy+"/"+engine+"/"+grain+"/"+Read(media,"ColorTransfer")+"/"+Read(media,"PixelFormat")+"/"+Read(media,"ColorRange")+"/"+Read(media,"FieldOrder");
        HdrRequire(state.Count==before.Count,label+" state count changed");
        foreach(var kv in before)HdrRequire(state.ContainsKey(kv.Key)&&state[kv.Key]==kv.Value,label+" input state changed: "+kv.Key);
        HdrRequire(ok!=reject,label+" acceptance mismatch: "+args[4]);
        if(reject){HdrRequire(args[2]==null&&((string)args[4]).Contains("Cannot preserve HDR"),label+" missing policy error");return;}
        var effective=(IDictionary<string,string>)args[2]??state;
        HdrRequire(effective["FG_HDR_POLICY"]==policy,label+" policy rewritten");
        if(bypass)HdrRequire(effective["FG_SVP_INTERPOLATE"]=="0"&&effective["FG_FPS_MODE"]=="AUTO"&&effective["FG_DEINTERLACE"]=="AUTO",label+" interlaced bypass changed");
        string flag;HdrRequire((effective.TryGetValue("FG_SVP_HDR10",out flag)&&flag=="1")==hdrSvp,label+" SVP HDR flag mismatch");
        string type=mode=="X264"||mode=="X265"||mode=="SVT"?"SharedGrainCore":"HdrColorProcessingCore";
        string method=type=="SharedGrainCore"?"CpuHdrToSdr":"NvencToSdr";
        HdrRequire((bool)Static(type,method,2).Invoke(null,new object[]{media,effective})==toSdr,label+" output signal mismatch");
    }
    static void HdrPolicyContract(){
        object media=New("MediaProbeInfo");
        Set(media,"HasVideo",true);Set(media,"Width",1920);Set(media,"Height",1080);
        Set(media,"Duration","8");Set(media,"AvgFrameRate","24/1");Set(media,"FieldOrder","progressive");
        Set(media,"ColorPrimaries","bt2020");Set(media,"ColorSpace","bt2020nc");
        Set(media,"ColorRange","tv");Set(media,"PixelFormat","yuv420p10le");
        foreach(string signal in new[]{"smpte2084","arib-std-b67"}){
            Set(media,"ColorTransfer",signal);
            foreach(string policy in new[]{"AUTO","PRESERVE","SDR"}){
                bool preserve=policy=="PRESERVE",sdr=policy=="SDR";
                foreach(string mode in new[]{"H264","X264"})
                    CheckHdrPolicy(media,mode,policy,"","PROCEDURAL",true,preserve,true,false,false);
                foreach(string mode in new[]{"SVT","X265"}){
                    CheckHdrPolicy(media,mode,policy,"","FGSIM",true,preserve,true,false,false);
                    CheckHdrPolicy(media,mode,policy,"","FGSIM",false,false,sdr,false,false);
                }
                foreach(string mode in new[]{"HEVC","AV1"}){
                    CheckHdrPolicy(media,mode,policy,"","FGSIM",true,false,!preserve,false,false);
                    CheckHdrPolicy(media,mode,policy,"NVENC_FRUC","PROCEDURAL",true,preserve,true,false,false);
                    CheckHdrPolicy(media,mode,policy,"NVENC_AI","PROCEDURAL",true,false,sdr,false,false);
                    CheckHdrPolicy(media,mode,policy,"SVP","PROCEDURAL",true,false,sdr,false,!sdr);
                    CheckHdrPolicy(media,mode,policy,"FRUC","PROCEDURAL",true,false,sdr,false,false);
                    Set(media,"ColorRange","pc");
                    CheckHdrPolicy(media,mode,policy,"NVENC_AI","PROCEDURAL",true,false,sdr,false,false);
                    Set(media,"ColorRange","unknown");
                    CheckHdrPolicy(media,mode,policy,"NVENC_AI","PROCEDURAL",true,preserve,true,false,false);
                    Set(media,"ColorRange","tv");Set(media,"PixelFormat","yuv420p12le");
                    CheckHdrPolicy(media,mode,policy,"SVP","PROCEDURAL",true,false,sdr,false,!sdr);
                    Set(media,"ColorRange","pc");
                    CheckHdrPolicy(media,mode,policy,"SVP","PROCEDURAL",true,false,sdr,false,!sdr);
                    Set(media,"ColorRange","unknown");
                    CheckHdrPolicy(media,mode,policy,"SVP","PROCEDURAL",true,preserve,true,false,false);
                    Set(media,"ColorRange","tv");Set(media,"PixelFormat","yuv420p16le");
                    CheckHdrPolicy(media,mode,policy,"SVP","PROCEDURAL",true,preserve,true,false,false);
                    Set(media,"PixelFormat","yuv420p10le");Set(media,"FieldOrder","tt");
                    CheckHdrPolicy(media,mode,policy,"NVENC_FRUC","PROCEDURAL",true,false,sdr,true,false);
                    Set(media,"FieldOrder","progressive");
                }
            }
        }
        Set(media,"ColorTransfer","bt709");
        CheckHdrPolicy(media,"H264","PRESERVE","NVENC_FRUC","PROCEDURAL",true,false,false,false,false);
        Set(media,"ColorTransfer","smpte2084");
        string root=Path.Combine(Path.GetTempPath(),"FGS_R02b & ( ) ^ % ! "+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try{
            File.WriteAllText(Path.Combine(root,"FilmGrain_Config.ini"),"FFMPEG_DIR="+root);
            string input=Path.Combine(root,"input.mp4"),probe=Path.Combine(root,"ffprobe.exe");
            File.WriteAllText(input,"contract only");File.WriteAllText(probe,"contract only");File.WriteAllText(Path.Combine(root,"ffmpeg.exe"),"contract only");
            Set(media,"Identity",Static("MediaProbeIdentity","Capture",2).Invoke(null,new object[]{input,probe}));
            var state=new Dictionary<string,string>{{"FG_MODE","HEVC"},{"FG_HDR_POLICY","PRESERVE"},{"FG_GRAIN_ENABLED","0"},
                {"FG_SVP_INTERPOLATE","1"},{"FG_INTERPOLATION_ENGINE","NVENC_FRUC"},{"FG_AUDIO_MODE","COPY"},
                {"FG_ENCODE_PREVIEW","0"},{"FG_PREVIEW_START","00:00:00"},{"FG_PREVIEW_SECONDS","5"}};
            object[] resolve={media,state,null,"",""};
            HdrRequire(!(bool)Static("SharedInterpolationBypassCore","TryResolve",5).Invoke(null,resolve),"expected preserve failure");
            foreach(string preview in new[]{"0","1"}){
                state["FG_ENCODE_PREVIEW"]=preview;
                object[] args={root,input,media,state,null,false,null,""};
                HdrRequire(!(bool)Static("NativeExecutionPreparationCore","TryPrepare",8).Invoke(null,args)&&args[6]==null&&
                    (string)args[7]==(string)resolve[4],"real preparation error differs for preview="+preview+": "+args[7]);
                HdrRequire(state["FG_HDR_POLICY"]=="PRESERVE"&&state["FG_SVP_INTERPOLATE"]=="1","production request overwritten");
            }
            // AV1 stream-copy preview planning must bypass encoding-only HDR checks.
            state["FG_MODE"]="AV1";state["FG_ENCODE_PREVIEW"]="1";
            object[] copy={root,input,media,state,null,true,null,""};
            HdrRequire((bool)Static("NativeExecutionPreparationCore","TryPrepareCore",8).Invoke(null,copy)&&copy[6]!=null&&
                (bool)Read(copy[6],"NoReencode"),"AV1 stream-copy preview policy changed: "+copy[7]);
        }finally{Directory.Delete(root,true);}
        Console.WriteLine("PASS RL-R02b shared HDR policy, real preparation rejection, preview and AV1 copy planning (no GPU)");
    }
    static void BorderSdrContract(string exe){
        string root=Path.Combine(Path.GetTempPath(),"FGS_R02d & ( ) ^ % ! "+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try{
            string asset=Path.Combine("Utils","_FilmBorders","cinema35_dark_1920x1080.png");
            Directory.CreateDirectory(Path.Combine(root,"Utils","_FilmBorders"));
            File.Copy(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(exe)),asset),Path.Combine(root,asset));
            File.WriteAllText(Path.Combine(root,"FilmGrain_Config.ini"),"FFMPEG_DIR="+root);
            string input=Path.Combine(root,"input.mp4");
            File.WriteAllText(input,"contract only");File.WriteAllText(Path.Combine(root,"ffmpeg.exe"),"contract only");
            File.WriteAllText(Path.Combine(root,"ffprobe.exe"),"contract only");
            object m=New("MediaProbeInfo"),caps=New("HardwareCapabilitySnapshot");
            Set(m,"HasVideo",true);Set(m,"Width",1920);Set(m,"Height",1080);Set(m,"AvgFrameRate","24/1");Set(m,"Duration","8");
            Set(m,"PixelFormat","yuv420p10le");Set(m,"FieldOrder","progressive");Set(m,"SampleAspectRatio","1:1");
            Set(m,"ColorPrimaries","bt2020");Set(m,"ColorSpace","bt2020nc");
            Set(caps,"Ready",true);Set(caps,"HevcAvailable",true);Set(caps,"H264Available",true);
            Set(caps,"GpuName","NVIDIA GeForce RTX 4080");
            var state=new Dictionary<string,string>{{"FG_MODE","HEVC"},{"FG_GRAIN_ENABLED","0"},{"FG_GRAIN_ENGINE","PROCEDURAL"},
                {"FG_SPEED","FAST"},{"FG_CONTAINER","MKV"},{"FG_FPS_MODE","SOURCE"},{"FG_HEVC_SPATIAL_AQ","8"},
                {"FG_BITRATE","20000"},{"FG_BITRATE_MODE","MANUAL"},{"FG_DEINTERLACE","OFF"},{"FG_HDR_POLICY","SDR"},
                {"FG_TONEMAP_ALGO","hable"},{"FG_RESIZE_MODE","OFF"},{"FG_AUDIO_MODE","COPY"},{"FG_FILM_BORDER_EXPAND_PX","0"}};
            const string tag="setparams=range=tv:color_primaries=bt709:color_trc=bt709:colorspace=bt709";
            foreach(string transfer in new[]{"smpte2084","arib-std-b67"})foreach(string range in new[]{"tv","pc"}){
                Set(m,"ColorTransfer",transfer);Set(m,"ColorRange",range);
                var hdr=(List<string>)Static("SharedHdrPreprocessCore","BuildTunedToSdr",7).Invoke(null,
                    new object[]{input,"-",m,"hable",false,"",""});
                var vulkan=(List<string>)Static("SharedHdrPreprocessCore","BuildTunedGpuArguments",3).Invoke(null,new object[]{hdr,"","hable"});
                foreach(var toneArgs in new[]{hdr,vulkan}){
                    var frameArgs=new List<string>{"-i",input,"-vf","old","-f","rawvideo","frame.yuv"};
                    object[] pp={frameArgs,toneArgs,1920,1080,""};
                    string filter=(string)Static("MainForm","ApplyHdrSdrBorderPreview",5).Invoke(null,pp);
                    HdrRequire(filter.StartsWith(toneArgs[toneArgs.IndexOf("-vf")+1]+",scale=")&&
                        filter.EndsWith("format=yuv420p10le")&&frameArgs[frameArgs.IndexOf("-vf")+1]==filter,
                        "R02d preview tone mapper differs");
                    HdrRequire((toneArgs==vulkan)==((string)pp[4]).StartsWith("vulkan=vk:"),"R02d preview device alias mismatch");
                }
                foreach(string border in new[]{"DARK_STATIC","DARK_WEAVE"}){
                    state["FG_FILM_BORDER_MODE"]=border;
                    object[] create={root,m,state,false,false,null,"",false};
                    HdrRequire((bool)Static("FilmBorderEncodingCore","TryCreate",8).Invoke(null,create),"R02d create "+create[6]);
                    object plan=create[5];
                    HdrRequire((bool)Read(plan,"SdrFromHdr")&&Read(plan,"GpuRaw")==null,"R02d software Overlay plan");
                    foreach(string format in new[]{"p010le","yuv420p10le","yuv420p"}){
                        string graph=(string)Static("FilmBorderEncodingCore","AppendFilter",8).Invoke(null,
                            new object[]{"[0:v:0]null[vout]",plan,1920,1080,1,"24/1",m,format});
                        HdrRequire(graph.EndsWith(tag+"[vout]")&&!graph.Contains(transfer)&&!graph.Contains("bt2020")&&
                            graph.Contains("out_color_matrix=bt709:out_range=tv"),"R02d actual Overlay graph signal");
                        HdrRequire(graph.Contains("format="+(format=="yuv420p"?"yuva420p":"yuva420p10le")),"R02d alpha pixel format");
                    }
                    foreach(string mode in new[]{"HEVC","H264"}){
                        state["FG_MODE"]=mode;
                        object[] p={root,input,m,state,caps,null,""};
                        HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,p),"R02d production prepare "+p[6]);
                        object req=Read(p[5],"ExecutionRequest");
                        try{
                            var args=new List<string>((IList<string>)Read(req,"PixelGrainEncodeArguments"));
                            HdrRequire(args.Contains(Path.Combine(root,asset))&&args.Contains("-pix_fmt")&&!args.Contains("rawvideo"),"R02d PNG software input");
                            var merged=(List<string>)Static("SharedHdrPreprocessCore","MergeHevcArguments",2).Invoke(null,new object[]{args,vulkan});
                            string graph=merged[merged.IndexOf("-filter_complex")+1];
                            HdrRequire(graph.IndexOf("libplacebo=tonemapping=")<graph.IndexOf("[fgsfilm_src]")&&graph.Contains(tag)&&
                                !graph.Substring(graph.IndexOf("[fgsfilm_src]")).Contains(transfer)&&merged[merged.LastIndexOf("-color_trc")+1]=="bt709"&&
                                merged[merged.LastIndexOf("-color_range")+1]=="tv","R02d merged output and order");
                        }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
                    }
                }
                state["FG_MODE"]="HEVC";state["FG_FILM_BORDER_MODE"]="DARK_STATIC";state["FG_FILM_BORDER_EXPAND_PX"]="48";
                object[] expand={root,m,state,false,false,null,"",false};
                HdrRequire((bool)Static("FilmBorderEncodingCore","TryCreate",8).Invoke(null,expand),"R13 HDR SDR Expand create: "+expand[6]);
                object[] expPrepare={root,input,m,state,caps,null,""};
                HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,expPrepare),"R13 HDR SDR Expand prepare: "+expPrepare[6]);
                object expReq=Read(expPrepare[5],"ExecutionRequest");
                try{
                    var av=new List<string>((IList<string>)Read(expReq,"PixelGrainEncodeArguments"));
                    HdrRequire(av[av.IndexOf("-init_hw_device")+1].Contains(",disable_multiplane=1"),"R13 Expand interop qualification");
                    foreach(var tone in new[]{hdr,vulkan})foreach(bool host in new[]{false,true}){
                        var args=new List<string>(av);int init=args.IndexOf("-init_hw_device");
                        args[init+1]=args[init+1].Replace(",disable_host_image_copy=1","")+(host?",disable_host_image_copy=1":"");
                        var merged=(List<string>)Static("SharedHdrPreprocessCore","MergeEncodeArguments",7).Invoke(null,new object[]{args,tone,false,0.08,0.32,"",true});
                        string graph=merged[merged.IndexOf("-filter_complex")+1];
                        if(transfer=="arib-std-b67")CheckR12Graph(merged,"r13-hlg-tv-sdr");
                        HdrRequire(graph.Contains(tag)&&graph.Contains("[fgsfilm_gpu_video]settb=AVTB")&&graph.Contains("hwupload=derive_device=cuda,setpts=PTS-STARTPTS+0.32/TB[vout]")&&
                            graph.Contains(":matrix=709:primaries=709:transfer=bt709:range=limited")&&graph.IndexOf(tag)<graph.IndexOf("[fgsfilm_gpu_video]")&&
                            merged[merged.LastIndexOf("-colorspace")+1]=="bt709"&&merged[merged.LastIndexOf("-color_range")+1]=="tv"&&
                            merged[merged.IndexOf("-init_hw_device")+1].Contains(",disable_multiplane=1")&&
                            (merged[merged.IndexOf("-init_hw_device")+1].Contains(",disable_host_image_copy=1")==host)&&
                            !merged.Contains("-r")&&merged[merged.IndexOf("-enc_time_base:v")+1]=="filter"&&merged.Contains("0:a?"),"R13 HDR SDR merged picture / clock / device flags");
                    }
                }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{expReq});}
                state["FG_GRAIN_ENABLED"]="1";object[] noGrain={root,m,state,false,false,null,"",false};
                HdrRequire((bool)Static("FilmBorderEncodingCore","TryCreate",8).Invoke(null,noGrain),"R15 ordinary HDR SDR digital admission");
                state["FG_GRAIN_ENGINE"]="FGSIM";
                HdrRequire(!(bool)Static("FilmBorderEncodingCore","TryCreate",8).Invoke(null,noGrain),"R15 FGSIM guard retained");
                string testPlate=Path.Combine(root,"r13d_plate.mov");File.WriteAllText(testPlate,"contract only");
                state["FG_GRAIN_ENGINE"]="NATIVE";state["FG_HEVC_GRAIN_PATH"]=testPlate;
                foreach(string plateBorder in new[]{"DARK_STATIC","DARK_WEAVE"}){
                state["FG_FILM_BORDER_MODE"]=plateBorder;
                object[] platePlan={root,input,m,state,caps,null,""};
                HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,platePlan),"R13f HDR SDR Plate Expand prepare: "+platePlan[6]);
                object plateReq=Read(platePlan[5],"ExecutionRequest");
                try{
                    var av=new List<string>((IList<string>)Read(plateReq,"PixelGrainEncodeArguments"));
                    CheckR13PlateGraph(av,false);
                    string planned=av[av.IndexOf("-filter_complex")+1];
                    HdrRequire(planned.Contains(",hwupload,split=2[basevk][fgsclock]")==(plateBorder=="DARK_WEAVE"),"R13f dynamic-only independent clock");
                    foreach(var tone in new[]{hdr,vulkan}){
                        var merged=(List<string>)Static("SharedHdrPreprocessCore","MergeEncodeArguments",7).Invoke(null,new object[]{av,tone,false,0.08,0.32,"",true});
                        CheckR13PlateGraph(merged,true);
                        string graph=merged[merged.IndexOf("-filter_complex")+1];
                        HdrRequire(graph.IndexOf(tone[tone.IndexOf("-vf")+1],StringComparison.Ordinal)<graph.IndexOf("[basevk]",StringComparison.Ordinal)&&graph.Contains("setpts=PTS-STARTPTS+0.32/TB[vout]"),"R13d output-domain blend and delayed picture clock");
                        var early=R11TraceArguments(merged,true,false,true);var final=R11TraceArguments(merged,false,false,true);
                        HdrRequire(early.FindAll(x=>x=="-t").Count==1&&final.FindAll(x=>x=="-t").Count==1&&
                            early[early.IndexOf("-filter_complex")+1].Contains(R11Guard)&&final[final.IndexOf("-filter_complex")+1].Contains(R11Guard)&&
                            !early[early.IndexOf("-filter_complex")+1].Contains("[fgsclock]"),"R13f uncapped diagnostic keeps only Plate input bound and consumes every label");
                    }
                }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{plateReq});}
                }
                state["FG_COLOR_ENABLED"]="1";
                HdrRequire((bool)Static("FilmBorderEncodingCore","TryCreate",8).Invoke(null,noGrain),"R14 mixed Plate grade admission");
                state["FG_COLOR_ENABLED"]="0";state["FG_GRAIN_ENGINE"]="PROCEDURAL";state.Remove("FG_HEVC_GRAIN_PATH");state["FG_GRAIN_ENABLED"]="0";
                state["FG_FILM_BORDER_EXPAND_PX"]="0";
                object[] interpolated={root,m,state,true,false,null,"",true};
                HdrRequire(!(bool)Static("FilmBorderEncodingCore","TryCreate",8).Invoke(null,interpolated),"R02d interpolation guard");
                Set(m,"FieldOrder","tt");object[] fields={root,m,state,false,false,null,"",false};
                HdrRequire(!(bool)Static("FilmBorderEncodingCore","TryCreate",8).Invoke(null,fields),"R02d fields guard");
                Set(m,"FieldOrder","progressive");
            }
        }finally{Directory.Delete(root,true);}
        Console.WriteLine("PASS RL-R02d HDR-to-SDR Overlay production graph, preview tone mapper and guards (no GPU)");
    }
    static void ExpandSdrContract(string exe){
        string root=Path.Combine(Path.GetTempPath(),"FGS_R02e & ( ) ^ % ! "+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try{
            string asset=Path.Combine("Utils","_FilmBorders","cinema35_dark_1920x1080.png");
            Directory.CreateDirectory(Path.Combine(root,"Utils","_FilmBorders"));
            File.Copy(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(exe)),asset),Path.Combine(root,asset));
            File.WriteAllText(Path.Combine(root,"FilmGrain_Config.ini"),"FFMPEG_DIR="+root);
            string input=Path.Combine(root,"input.mp4");
            File.WriteAllText(input,"contract only");
            // Contract fixture only: exercise actual Resize/LUT preflight invocations, never encoding.
            using(var provider=new Microsoft.CSharp.CSharpCodeProvider()){
                var cp=new System.CodeDom.Compiler.CompilerParameters();
                cp.GenerateExecutable=true;cp.GenerateInMemory=false;cp.OutputAssembly=Path.Combine(root,"ffmpeg.exe");
                var result=provider.CompileAssemblyFromSource(cp,"using System; public static class FakeFfmpeg { public static int Main(string[] a) { if(Array.IndexOf(a,\"filter=zscale\")>=0){Console.WriteLine(\"Filter zscale\");return 0;}  if(Array.IndexOf(a,\"filter=subtitles\")>=0){Console.WriteLine(\"Filter subtitles\");return 0;} int sub=Array.IndexOf(a,\"-c:s\"); if(sub>=0&&sub+2<a.Length&&a[sub+1]==\"ass\"){System.IO.File.WriteAllText(a[a.Length-1],\"[Script Info]\\nScriptType: v4.00+\\nPlayResX: 1920\\nPlayResY: 1080\\n\\n[V4+ Styles]\\nFormat: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV\\nStyle: Default,Arial,48,&H00FFFFFF,&H00FFFFFF,&H00000000,&H00000000,1,1,1,2,10,10,10\\n\\n[Events]\\nFormat: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text\\nDialogue: 0,0:00:01.00,0:00:03.00,Default,,0,0,0,,R15e\\n\");return 0;} int v=Array.IndexOf(a,\"-vf\"), n=Array.IndexOf(a,\"-frames:v\"); if(v<0||v+1>=a.Length||n<0||n+1>=a.Length||a[n+1]!=\"1\"||Array.IndexOf(a,\"lavfi\")<0||Array.IndexOf(a,\"null\")<0)return 1; string f=a[v+1]; return (f.Contains(\"libplacebo=w=128:h=128\")&&Array.IndexOf(a,\"testsrc2=s=64x64:d=0.04\")>=0)||(f.StartsWith(\"format=gbrp16le,lut3d=file=\")&&Array.IndexOf(a,\"color=c=gray:s=32x32:d=0.04\")>=0)?0:1; } }");
                HdrRequire(!result.Errors.HasErrors,"R12d isolated plan-only FFmpeg fixture compile");
            }
            File.WriteAllText(Path.Combine(root,"ffprobe.exe"),"contract only");
            object m=New("MediaProbeInfo"),caps=New("HardwareCapabilitySnapshot");
            Set(m,"HasVideo",true);Set(m,"Width",1920);Set(m,"Height",1080);Set(m,"AvgFrameRate","24/1");Set(m,"Duration","8");
            Set(m,"FieldOrder","progressive");Set(m,"SampleAspectRatio","1:1");
            Set(caps,"Ready",true);Set(caps,"HevcAvailable",true);Set(caps,"H264Available",true);Set(caps,"GpuName","NVIDIA GeForce RTX 4080");
            var state=new Dictionary<string,string>{{"FG_MODE","HEVC"},{"FG_GRAIN_ENABLED","0"},{"FG_GRAIN_ENGINE","PROCEDURAL"},
                {"FG_SPEED","FAST"},{"FG_CONTAINER","MKV"},{"FG_FPS_MODE","SOURCE"},{"FG_HEVC_SPATIAL_AQ","8"},
                {"FG_BITRATE","20000"},{"FG_BITRATE_MODE","MANUAL"},{"FG_DEINTERLACE","OFF"},{"FG_HDR_POLICY","AUTO"},
                {"FG_RESIZE_MODE","OFF"},{"FG_AUDIO_MODE","COPY"},{"FG_FILM_BORDER_EXPAND_PX","48"},{"FG_FILM_BORDER_MODE","DARK_WEAVE"},{"FG_X264_PASS_MODE","VBR1"}};
            foreach(string range in new[]{"pc","unknown","tv"}){
                bool full=range!="tv";
                Set(m,"ColorRange",range);Set(m,"PixelFormat",range=="unknown"?"yuvj420p":"yuv420p10le");
                foreach(string tag in new[]{"ColorPrimaries","ColorTransfer","ColorSpace"})Set(m,tag,range=="unknown"?"unknown":"bt709");
                string signal="range="+(full?"full":"limited");
                foreach(string mode in new[]{"HEVC","H264","X264"}){
                    state["FG_MODE"]=mode;
                    object[] args=mode=="X264"?new object[]{root,input,m,state,null,"","NVIDIA GeForce RTX 4080"}:
                        new object[]{root,input,m,state,caps,null,""};
                    bool ok=(bool)Static(mode=="X264"?"NativeX264DigitalGrainCore":"NativeHevcCore","TryPrepare",7).Invoke(null,args);
                    HdrRequire(ok,"R02e prepare "+mode+": "+args[mode=="X264"?5:6]);
                    object req=Read(args[mode=="X264"?4:5],"ExecutionRequest");
                    try{
                        var av=new List<string>((IList<string>)Read(req,"PixelGrainEncodeArguments"));
                        string graph=av[av.IndexOf("-filter_complex")+1];
                        HdrRequire(graph.Contains(signal)&&graph.Contains("overlay")&&graph.Contains(mode=="X264"?"xstack=inputs=5":"hwupload=derive_device=cuda"),"R02e graph range/region "+mode);
                        HdrRequire(graph.Contains(":range="+(full?"full":"limited")+":npl=100"),"R02e texture range "+mode);
                        if(full||mode!="X264")HdrRequire(av[av.LastIndexOf("-color_range")+1]==(full?"pc":"tv"),"R02e encoder range "+mode);
                    }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
                }
            }
            // R12a: actual field and OpenSVP production plan, no GPU execution here.
            state["FG_MODE"]="HEVC";state["FG_DEINTERLACE"]="AUTO";
            Set(m,"ColorRange","tv");Set(m,"ColorSpace","bt709");Set(m,"ColorPrimaries","bt709");Set(m,"ColorTransfer","bt709");
            Set(m,"PixelFormat","yuv420p");Set(m,"FieldOrder","tt");
            string oldGpu=Environment.GetEnvironmentVariable("FGS_S4_GPU_BORDER"),oldFfmpeg=Environment.GetEnvironmentVariable("FGS_S4_GPU_FFMPEG");
            try{
                Environment.SetEnvironmentVariable("FGS_S4_GPU_BORDER","1");Environment.SetEnvironmentVariable("FGS_S4_GPU_FFMPEG",null);
                foreach(string method in new[]{"W3FDIF","BWDIF_CUDA","BWDIF_VULKAN"}){
                    state["FG_DEINT_METHOD"]=method;
                    object[] field={root,input,m,state,caps,null,""};
                    HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,field),"R12a actual bob prepare "+method+": "+field[6]);
                    object req=Read(field[5],"ExecutionRequest");
                    try{
                        var av=new List<string>((IList<string>)Read(req,"PixelGrainEncodeArguments"));
                        string graph=av[av.IndexOf("-filter_complex")+1];
                        string bob=method=="W3FDIF"?"w3fdif=":method=="BWDIF_CUDA"?"bwdif_cuda=":"bwdif_vulkan=";
                        HdrRequire(graph.IndexOf(bob)>=0&&graph.IndexOf(bob)<graph.IndexOf("[fgsfilm_gpu_video]")&&graph.Contains("[fgsfilm_gpu_video]settb=AVTB")&&graph.Contains("hwupload=derive_device=cuda"),"R12a processed bob picture "+method);
                        HdrRequire(!av.Contains("-r")&&av[av.IndexOf("-fps_mode:v")+1]=="passthrough"&&av[av.IndexOf("-enc_time_base:v")+1]=="filter","R12a bob cadence "+method);
                    }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
                }
                state["FG_DEINTERLACE"]="OFF";
                object[] off={root,m,state,false,false,null,"",false};
                HdrRequire(!(bool)Static("FilmBorderEncodingCore","TryCreate",8).Invoke(null,off),"R12a fields OFF guard");
                state["FG_DEINTERLACE"]="AUTO";Environment.SetEnvironmentVariable("FGS_S4_GPU_BORDER","0");
                object[] disabled={root,input,m,state,caps,null,""};
                HdrRequire(!(bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,disabled)&&((string)disabled[6]).Contains("Temporal Expand Canvas"),"R12a no CPU fallback");
                Environment.SetEnvironmentVariable("FGS_S4_GPU_BORDER","1");
                Set(m,"FieldOrder","progressive");
                string svp=Path.Combine(root,"_OpenSVPFlow"),plugins=Path.Combine(svp,"Plugins"),scripts=Path.Combine(svp,".venv","Scripts");
                Directory.CreateDirectory(plugins);Directory.CreateDirectory(scripts);
                foreach(string name in new[]{"svpflow1_vs.dll","svpflow2_vs.dll"})File.WriteAllText(Path.Combine(plugins,name),"contract only");
                File.WriteAllText(Path.Combine(scripts,"vspipe.exe"),"contract only");
                File.Copy(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(exe)),"_OpenSVPFlow","FilmGrain_OpenSVPFlow.vpy"),Path.Combine(svp,"FilmGrain_OpenSVPFlow.vpy"));
                state["FG_SVP_INTERPOLATE"]="1";state["FG_INTERPOLATION_ENGINE"]="SVP";state["FG_INTERPOLATION_TARGET_FPS"]="48/1";
                object[] piped={root,input,m,state,caps,null,""};
                HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,piped),"R12a OpenSVP production prepare: "+piped[6]);
                object pipeReq=Read(piped[5],"ExecutionRequest");
                try{
                    var av=new List<string>((IList<string>)Read(pipeReq,"PixelGrainEncodeArguments"));
                    string graph=av[av.IndexOf("-filter_complex")+1];
                    HdrRequire(av.Contains("pipe:0")&&av.Contains("1:a?")&&graph.Contains("[2:v:0]")&&graph.Contains("[fgsfilm_gpu_video]settb=AVTB")&&graph.Contains("hwupload=derive_device=cuda"),"R12a pipe/texture/audio mapping");
                    HdrRequire(!av.Contains("-r")&&av[av.IndexOf("-fps_mode:v")+1]=="passthrough"&&av.IndexOf("-enc_time_base:v")==av.LastIndexOf("-enc_time_base:v")&&av[av.IndexOf("-enc_time_base:v")+1]=="filter","R12a pipe filter time base");
                    object stage=null;foreach(object st in (IEnumerable)Read(pipeReq,"DirectStages"))if(!String.IsNullOrEmpty((string)Read(st,"PipeProducerArguments")))stage=st;
                    HdrRequire(stage!=null&&Read(stage,"BeforeRunPreparation")!=null,"R12a actual producer and timeline adapter");
                    var clock=(List<string>)Static("SharedPipeTimelineCore","Build",5).Invoke(null,new object[]{av,input,0.08,0.32,false});
                    HdrRequire(clock.Contains("-copyts")&&clock[clock.IndexOf("-enc_time_base:v")+1]=="filter"&&clock[clock.IndexOf("-filter_complex")+1].Contains("setpts=PTS+round(0.32/TB)[vout]"),"R12a nonzero source delay restoration");
                }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{pipeReq});}
                // R17: real production plans for the shared clock and source-decode boundaries.
                var r17=new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);
                string r17plate=Path.Combine(root,"r17_plate.mov");File.WriteAllText(r17plate,"contract only");
                r17["FG_GRAIN_ENABLED"]="1";r17["FG_GRAIN_ENGINE"]="NATIVE";r17["FG_HEVC_GRAIN_PATH"]=r17plate;
                r17["FG_FILM_BORDER_MODE"]="CLASSIC_WEAVE";r17["FG_FILM_BORDER_AMP"]="1";r17["FG_FILM_BORDER_SPEED"]="1";r17["FG_FILM_BORDER_FREQUENCY"]="1";
                r17["FG_DEINT_METHOD"]="BWDIF_CUDA";
                Set(caps,"VulkanP010CudaHevcAvailable",true);
                foreach(bool producer in new[]{true,false}){
                    Set(m,"FieldOrder",producer?"progressive":"tt");
                    r17["FG_SVP_INTERPOLATE"]=producer?"1":"0";r17["FG_DEINTERLACE"]=producer?"OFF":"AUTO";
                    object[] p17={root,input,m,r17,caps,null,""};
                    HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,p17),"R17 Plate temporal prepare: "+p17[6]);
                    object req17=Read(p17[5],"ExecutionRequest");
                    try{
                        var av17=(IList<string>)Read(req17,"PixelGrainEncodeArguments");
                        string g17=av17[av17.IndexOf("-filter_complex")+1];
                        HdrRequire(g17.Contains("blend_vulkan=")&&g17.Contains("[fgsclock]")&&g17.Contains("hwupload=derive_device=cuda")&&
                            g17.Contains(producer?"[3:v:0]":"[2:v:0]")&&av17.Contains(producer?"1:a?":"0:a?"),"R17 Plate clock / input mapping");
                        CheckR17Graph(av17,producer?"r17-svp-plate":"r17-bob-plate");
                    }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req17});}
                }
                Set(m,"FieldOrder","progressive");
                CheckHdrSvpPlateExpandPlan(root,input,m,r17,caps);
                CheckHdrAiPlatePlans(root,input,m,r17,caps);
                r17["FG_GRAIN_ENABLED"]="0";r17["FG_SVP_INTERPOLATE"]="0";r17["FG_DEINTERLACE"]="OFF";r17["FG_GPU_DECODE"]="1";
                object[] hwd17={root,input,m,r17,caps,null,""};
                HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,hwd17),"R17 source decode prepare: "+hwd17[6]);
                object hwdReq17=Read(hwd17[5],"ExecutionRequest");
                try{
                    var env17=(IDictionary<string,string>)Read(hwdReq17,"Environment");
                    HdrRequire(env17.ContainsKey("FG_S4_HWD_SOURCE_READY")&&env17["FG_S4_HWD_SOURCE_READY"]=="1","R17 actual production source gate");
                    CheckR17Graph((IList<string>)Read(hwdReq17,"PixelGrainEncodeArguments"),"r17-s4-hwd");
                }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{hwdReq17});}
                Set(caps,"VulkanP010CudaHevcAvailable",false);
                Console.WriteLine("PASS R17 temporal Plate and source decode production plans (GPU NOT_RUN)");
                // B04 temporal picture uses the same CPU LUT + color + geometry before upload.
                string cube=Path.Combine(root,"r12d.cube");
                File.WriteAllText(cube,"LUT_3D_SIZE 2\n0 0 0\n1 0 0\n0 1 0\n1 1 0\n0 0 1\n1 0 1\n0 1 1\n1 1 1\n");
                // R17 Classic retains the original LUT/grade before the GPU compositor.
                using(var raw17=File.Create(Path.Combine(root,"Utils","_FilmBorders","cinema35_dark_1920x1080_rgba.raw")))raw17.SetLength(1920L*1080*4);
                r17["FG_FILM_BORDER_EXPAND_PX"]="0";r17["FG_LUT_PATH"]=cube;r17["FG_LUT_STRENGTH"]="75";r17["FG_LUT_PROCESSING_MODE"]="CPU";
                r17["FG_COLOR_ENABLED"]="1";r17["FG_COLOR_CONTRAST"]="1.08";r17["FG_COLOR_BRIGHTNESS"]="0";r17["FG_COLOR_SATURATION"]="1.1";r17["FG_COLOR_GAMMA"]="1";
                Set(caps,"VulkanP010CudaHevcAvailable",true);
                object[] classic17={root,input,m,r17,caps,null,""};
                HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,classic17),"R17 Classic prepare: "+classic17[6]);
                object classicReq17=Read(classic17[5],"ExecutionRequest");
                try{
                    var av17=(IList<string>)Read(classicReq17,"PixelGrainEncodeArguments");
                    string g17=av17[av17.IndexOf("-filter_complex")+1];
                    HdrRequire(g17.IndexOf("eq=contrast=")>=0&&g17.IndexOf("eq=contrast=")<g17.IndexOf("lut3d=")&&
                        g17.IndexOf("lut3d=")<g17.IndexOf("[fgsfilm_gpu_src]")&&g17.Contains("hwupload=derive_device=cuda"),"R17 Classic retains mixed effects");
                    CheckR17Graph(av17,"r17-classic-cpu");
                }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{classicReq17});}
                Set(caps,"VulkanP010CudaHevcAvailable",false);
                Console.WriteLine("PASS R17 Classic mixed production plan (GPU NOT_RUN)");
                state["FG_LUT_PATH"]=cube;state["FG_LUT_STRENGTH"]="75";state["FG_LUT_PROCESSING_MODE"]="CPU";
                state["FG_COLOR_ENABLED"]="1";state["FG_COLOR_CONTRAST"]="1.08";state["FG_COLOR_BRIGHTNESS"]="0";state["FG_COLOR_SATURATION"]="1.1";state["FG_COLOR_GAMMA"]="1";
                state["FG_RESIZE_MODE"]="720";state["FG_RESIZE_ALGORITHM"]="LANCZOS";
                state["FG_CINEMATIC_FRAME"]="1";state["FG_FRAME_MODE"]="CROP";state["FG_CINEMATIC_BARS"]="0";
                state["FG_RESIZE_CROP_AFTER"]="true";state["FG_RESIZE_CROP_MARGINS"]="8,12,8,12";
                object[] mixed={root,input,m,state,caps,null,""};
                HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,mixed),"R12d SVP mixed Expand prepare: "+mixed[6]);
                object mixedReq=Read(mixed[5],"ExecutionRequest");
                try{
                    var av=new List<string>((IList<string>)Read(mixedReq,"PixelGrainEncodeArguments"));string g=av[av.IndexOf("-filter_complex")+1];
                    HdrRequire(g.IndexOf("eq=contrast=")>=0&&g.IndexOf("eq=contrast=")<g.IndexOf("lut3d=")&&g.IndexOf("lut3d=")<g.IndexOf("[fgsfilm_gpu_video]")&&
                        g.Contains("1280")&&g.Contains("720")&&g.Contains("hwupload=derive_device=cuda")&&!g.Contains("setpts=PTS-STARTPTS,lut3d=")&&
                        !g.Contains("setpts=PTS-STARTPTS,split=2[lutorig]"),"R12d real mixed picture order/clock");
                    CheckR12Graph(av,"r12-mixed-svp");
                }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{mixedReq});}
                Set(m,"FieldOrder","tt");state["FG_DEINT_METHOD"]="BWDIF_CUDA";state["FG_SVP_INTERPOLATE"]="0";
                object[] bobMixed={root,input,m,state,caps,null,""};
                HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,bobMixed),"R12g mixed Bob production prepare: "+bobMixed[6]);
                object bobMixedReq=Read(bobMixed[5],"ExecutionRequest");
                try{
                    var av=new List<string>((IList<string>)Read(bobMixedReq,"PixelGrainEncodeArguments"));
                    CheckR12Graph(av,"r12-mixed-bob");
                }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{bobMixedReq});}
                // Real output-domain HDR tone conversion, geometry, correction and CPU LUT graph.
                Set(m,"FieldOrder","progressive");Set(m,"ColorSpace","bt2020nc");Set(m,"ColorPrimaries","bt2020");Set(m,"ColorTransfer","arib-std-b67");Set(m,"ColorRange","tv");
                state["FG_SVP_INTERPOLATE"]="0";state["FG_HDR_POLICY"]="SDR";state["FG_TONEMAP_ALGO"]="hable";
                object[] hdrMixed={root,input,m,state,caps,null,""};
                HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,hdrMixed),"R13c HDR mixed Expand prepare: "+hdrMixed[6]);
                object hdrMixedReq=Read(hdrMixed[5],"ExecutionRequest");
                try{
                    var av=new List<string>((IList<string>)Read(hdrMixedReq,"PixelGrainEncodeArguments"));
                    CheckR12Graph(av,"r13-hlg-mixed-sdr");
                    var cpu=(List<string>)Static("SharedHdrPreprocessCore","BuildTunedToSdr",7).Invoke(null,new object[]{input,"-",m,"hable",false,"",""});
                    var gpu=(List<string>)Static("SharedHdrPreprocessCore","BuildTunedGpuArguments",3).Invoke(null,new object[]{cpu,"","hable"});
                    object frame=New("MainForm+ExpandPreviewPlan");
                    Set(frame,"Filter","format=yuv420p10le,hwupload,libplacebo=w=1280:h=720:format=yuv420p10le,hwdownload,format=yuv420p10le,crop=w=1264:h=696:x=8:y=12:exact=1");
                    Set(frame,"Device","vulkan=vk:");
                    foreach(var tone in new[]{cpu,gpu}){
                        var merged=(List<string>)Static("SharedHdrPreprocessCore","MergeEncodeArguments",7).Invoke(null,new object[]{av,tone,false,0.08,0.32,"",true});
                        CheckR12Graph(merged,"r13-hlg-mixed-sdr");
                        string graph=merged[merged.IndexOf("-filter_complex")+1];
                        HdrRequire(graph.IndexOf(tone[tone.IndexOf("-vf")+1],StringComparison.Ordinal)<graph.IndexOf("libplacebo=w=1280:h=720",StringComparison.Ordinal)&&graph.Contains("setpts=PTS-STARTPTS+0.32/TB[vout]"),"R13c tone before resize and preserved delay");
                        var fargs=new List<string>{"-i",input,"-vf","old","-f","rawvideo","frame.yuv"};
                        object[] pp={fargs,tone,1264,696,"",frame};
                        string picture=(string)Static("MainForm","ApplyHdrSdrBorderPreviewPicture",6).Invoke(null,pp);
                        HdrRequire(picture==tone[tone.IndexOf("-vf")+1]+","+Read(frame,"Filter")&&fargs.FindAll(x=>x=="-init_hw_device").Count==1&&fargs[fargs.IndexOf("-vf")+1]==picture,"R13c preview tone + exact crop and one device");
                    }
                }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{hdrMixedReq});}
                // R15 real production plans; no GPU execution in Windows CI.
                var r15State=new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);
                r15State["FG_HDR_POLICY"]="PRESERVE";
                Set(caps,"VulkanP010CudaHevcAvailable",true);
                foreach(string transfer in new[]{"smpte2084","arib-std-b67"})foreach(string border in new[]{"DARK_STATIC","DARK_WEAVE"}){
                    Set(m,"ColorTransfer",transfer);r15State["FG_FILM_BORDER_MODE"]=border;
                    object[] r15Mixed={root,input,m,r15State,caps,null,""};
                    HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,r15Mixed),"R15 mixed Preserve: "+r15Mixed[6]);
                    object r15Req=Read(r15Mixed[5],"ExecutionRequest");
                    try{CheckR15Graph((IList<string>)Read(r15Req,"PixelGrainEncodeArguments"),"r15-hdr-mixed-preserve",transfer,false);}
                    finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{r15Req});}
                }
                Set(m,"ColorRange","pc");
                foreach(string transfer in new[]{"smpte2084","arib-std-b67"})foreach(string border in new[]{"DARK_STATIC","DARK_WEAVE"}){
                    Set(m,"ColorTransfer",transfer);r15State["FG_FILM_BORDER_MODE"]=border;
                    object[] pcMixed={root,input,m,r15State,caps,null,""};
                    HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,pcMixed),"R15b PC mixed Preserve: "+pcMixed[6]);
                    object pcReq=Read(pcMixed[5],"ExecutionRequest");
                    try{CheckR15Graph((IList<string>)Read(pcReq,"PixelGrainEncodeArguments"),"r15-hdr-pc-mixed-preserve",transfer,false);}
                    finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{pcReq});}
                }
                Set(m,"ColorRange","tv");
                r15State.Remove("FG_LUT_PATH");r15State["FG_COLOR_ENABLED"]="0";r15State["FG_RESIZE_MODE"]="OFF";
                r15State.Remove("FG_CINEMATIC_FRAME");r15State.Remove("FG_FRAME_MODE");r15State.Remove("FG_RESIZE_CROP_AFTER");r15State.Remove("FG_RESIZE_CROP_MARGINS");
                r15State["FG_GRAIN_ENABLED"]="1";r15State["FG_GRAIN_ENGINE"]="PROCEDURAL";
                foreach(string transfer in new[]{"smpte2084","arib-std-b67"})foreach(string policy in new[]{"PRESERVE","SDR"}){
                    Set(m,"ColorTransfer",transfer);r15State["FG_HDR_POLICY"]=policy;
                    string route=policy=="PRESERVE"?"r15-hdr-digital-preserve":"r15-hdr-digital-sdr";
                    object[] digital={root,input,m,r15State,caps,null,""};
                    HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,digital),"R15 Digital: "+digital[6]);
                    object r15Req=Read(digital[5],"ExecutionRequest");
                    try{
                        var av=(IList<string>)Read(r15Req,"PixelGrainEncodeArguments");CheckR15Graph(av,route,transfer,false);
                        if(policy=="SDR"){
                            var cpu=(List<string>)Static("SharedHdrPreprocessCore","BuildTunedToSdr",7).Invoke(null,new object[]{input,"-",m,"hable",false,"",""});
                            var gpu=(List<string>)Static("SharedHdrPreprocessCore","BuildTunedGpuArguments",3).Invoke(null,new object[]{cpu,"","hable"});
                            foreach(var tone in new[]{cpu,gpu}){
                                var merged=(List<string>)Static("SharedHdrPreprocessCore","MergeEncodeArguments",7).Invoke(null,new object[]{av,tone,false,0.08,0.32,"",true});
                                CheckR15Graph(merged,route,transfer,true);
                            }
                        }
                    }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{r15Req});}
                }
                Set(m,"ColorRange","pc");r15State["FG_HDR_POLICY"]="PRESERVE";
                foreach(string transfer in new[]{"smpte2084","arib-std-b67"})foreach(string border in new[]{"DARK_STATIC","DARK_WEAVE"}){
                    Set(m,"ColorTransfer",transfer);r15State["FG_FILM_BORDER_MODE"]=border;
                    object[] pcDigital={root,input,m,r15State,caps,null,""};
                    HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,pcDigital),"R15b PC HDR Digital: "+pcDigital[6]);
                    object pcReq=Read(pcDigital[5],"ExecutionRequest");
                    try{CheckR15Graph((IList<string>)Read(pcReq,"PixelGrainEncodeArguments"),"r15-hdr-pc-digital-preserve",transfer,false);}
                    finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{pcReq});}
                }
                Set(m,"ColorTransfer","bt709");Set(m,"ColorPrimaries","bt709");Set(m,"ColorSpace","bt709");Set(m,"ColorRange","pc");
                r15State["FG_HDR_POLICY"]="AUTO";
                object[] pcSdr={root,input,m,r15State,caps,null,""};
                HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,pcSdr),"R15b PC SDR Digital: "+pcSdr[6]);
                object pcSdrReq=Read(pcSdr[5],"ExecutionRequest");
                try{CheckR15Graph((IList<string>)Read(pcSdrReq,"PixelGrainEncodeArguments"),"r15-sdr-pc-digital","bt709",false);}
                finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{pcSdrReq});}
                Set(m,"ColorTransfer","unknown");Set(m,"ColorPrimaries","bt709");Set(m,"ColorSpace","unknown");Set(m,"ColorRange","unknown");
                r15State["FG_HDR_POLICY"]="AUTO";
                object[] sdrDigital={root,input,m,r15State,caps,null,""};
                HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,sdrDigital),"R15 default-tag SDR Digital: "+sdrDigital[6]);
                object sdrDigitalReq=Read(sdrDigital[5],"ExecutionRequest");
                try{CheckR15Graph((IList<string>)Read(sdrDigitalReq,"PixelGrainEncodeArguments"),"r15-sdr-digital","bt709",false);}
                finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{sdrDigitalReq});}
                Set(m,"ColorTransfer","arib-std-b67");Set(m,"ColorPrimaries","bt2020");Set(m,"ColorSpace","bt2020nc");Set(m,"ColorRange","tv");
                Set(caps,"VulkanP010CudaHevcAvailable",false);
                Console.WriteLine("PASS R15 actual mixed HDR and Digital Grain Expand graph contracts (GPU NOT_RUN)");
                // R14 CPU LUT and grade in the output SDR domain, before the Plate blend and independent border clock.
                state["FG_RESIZE_MODE"]="OFF";state.Remove("FG_CINEMATIC_FRAME");state.Remove("FG_FRAME_MODE");state.Remove("FG_CINEMATIC_BARS");state.Remove("FG_RESIZE_CROP_AFTER");state.Remove("FG_RESIZE_CROP_MARGINS");
                string plate=Path.Combine(root,"r14_plate.mov");File.WriteAllText(plate,"contract only");
                state["FG_GRAIN_ENABLED"]="1";state["FG_GRAIN_ENGINE"]="NATIVE";state["FG_HEVC_GRAIN_PATH"]=plate;
                object[] hdrPlate={root,input,m,state,caps,null,""};
                HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,hdrPlate),"R14 mixed CPU LUT Plate: "+hdrPlate[6]);
                object hdrPlateReq=Read(hdrPlate[5],"ExecutionRequest");
                try{
                    var av=new List<string>((IList<string>)Read(hdrPlateReq,"PixelGrainEncodeArguments"));
                    CheckR13PlateGraph(av,false);
                    var cpu=(List<string>)Static("SharedHdrPreprocessCore","BuildTunedToSdr",7).Invoke(null,new object[]{input,"-",m,"hable",false,"",""});
                    var gpu=(List<string>)Static("SharedHdrPreprocessCore","BuildTunedGpuArguments",3).Invoke(null,new object[]{cpu,"","hable"});
                    foreach(var tone in new[]{cpu,gpu}){
                        var merged=(List<string>)Static("SharedHdrPreprocessCore","MergeEncodeArguments",7).Invoke(null,new object[]{av,tone,false,0.08,0.32,"",true});
                        CheckR13PlateGraph(merged,true);
                        string g=merged[merged.IndexOf("-filter_complex")+1];
                        int eq=g.IndexOf("eq=contrast="),lut=g.IndexOf("lut3d="),clock=g.IndexOf(",hwupload,split=2[basevk][fgsclock]");
                        HdrRequire(eq>g.IndexOf(tone[tone.IndexOf("-vf")+1],StringComparison.Ordinal)&&eq<lut&&lut<clock&&
                            g.Contains("format=p010le,setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709,hwupload,split=2"),"R14 mixed output-domain order and tags");
                    }
                }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{hdrPlateReq});}
                state["FG_LUT_PROCESSING_MODE"]="GPU";object[] plateGpu={root,m,state,false,false,null,"",false};
                HdrRequire(!(bool)Static("FilmBorderEncodingCore","TryCreate",8).Invoke(null,plateGpu),"R14 GPU LUT Plate guard");
                state["FG_GRAIN_ENABLED"]="0";state["FG_GRAIN_ENGINE"]="PROCEDURAL";state.Remove("FG_HEVC_GRAIN_PATH");
                state["FG_RESIZE_MODE"]="720";state["FG_CINEMATIC_FRAME"]="1";state["FG_FRAME_MODE"]="CROP";state["FG_CINEMATIC_BARS"]="0";state["FG_RESIZE_CROP_AFTER"]="true";state["FG_RESIZE_CROP_MARGINS"]="8,12,8,12";
                object[] hdrGpu={root,m,state,false,false,null,"",false};
                HdrRequire(!(bool)Static("FilmBorderEncodingCore","TryCreate",8).Invoke(null,hdrGpu),"R13c unsupported GPU LUT guard");
                Set(m,"ColorSpace","bt709");Set(m,"ColorPrimaries","bt709");Set(m,"ColorTransfer","bt709");Set(m,"ColorRange","tv");
                state["FG_HDR_POLICY"]="AUTO";state["FG_SVP_INTERPOLATE"]="1";
                state["FG_LUT_PROCESSING_MODE"]="GPU";object[] gpuLut={root,input,m,state,caps,null,""};
                HdrRequire(!(bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,gpuLut),"R12d unsupported GPU LUT must not silently fall back");
                state["FG_SVP_INTERPOLATE"]="0";state["FG_COLOR_ENABLED"]="0";
                Set(m,"PixelFormat","yuv420p");Set(caps,"VulkanP010CudaHevcAvailable",true);
                object[] r14Gpu={root,input,m,state,caps,null,""};
                HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,r14Gpu),"R14 GPU LUT Resize Expand: "+r14Gpu[6]);
                object r14GpuReq=Read(r14Gpu[5],"ExecutionRequest");
                try{CheckR14GpuLutGraph((IList<string>)Read(r14GpuReq,"PixelGrainEncodeArguments"));}
                finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{r14GpuReq});}
                var r15c=new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);
                r15c["FG_GRAIN_ENABLED"]="1";r15c["FG_GRAIN_ENGINE"]="NATIVE";r15c["FG_HEVC_GRAIN_PATH"]=plate;
                r15c["FG_FILM_BORDER_MODE"]="CLASSIC_WEAVE";
                foreach(string route in new[]{"r15c-sdr-plate-gpu","r15c-hdr-plate-preserve","r15c-hdr-plate-sdr"}){
                    bool hdrRoute=!route.StartsWith("r15c-sdr");
                    Set(m,"ColorSpace",hdrRoute?"bt2020nc":"bt709");Set(m,"ColorPrimaries",hdrRoute?"bt2020":"bt709");Set(m,"ColorTransfer",hdrRoute?"arib-std-b67":"bt709");
                    Set(m,"PixelFormat",hdrRoute?"yuv420p10le":"yuv420p");
                    r15c["FG_HDR_POLICY"]=route.EndsWith("-preserve")?"PRESERVE":hdrRoute?"SDR":"AUTO";
                    r15c["FG_LUT_PROCESSING_MODE"]=hdrRoute?"CPU":"GPU";
                    r15c["FG_COLOR_ENABLED"]=hdrRoute?"1":"0";
                    object[] plan={root,input,m,r15c,caps,null,""};
                    HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,plan),"R15c prepare "+route+": "+plan[6]);
                    object req=Read(plan[5],"ExecutionRequest");
                    try{
                        var av=(IList<string>)Read(req,"PixelGrainEncodeArguments");
                        CheckR15cGraph(av,route,hdrRoute?"arib-std-b67":"bt709",false);
                        if(route.EndsWith("-sdr")){
                            var cpu=(List<string>)Static("SharedHdrPreprocessCore","BuildTunedToSdr",7).Invoke(null,new object[]{input,"-",m,"hable",false,"",""});
                            var gpu=(List<string>)Static("SharedHdrPreprocessCore","BuildTunedGpuArguments",3).Invoke(null,new object[]{cpu,"","hable"});
                            foreach(var tone in new[]{cpu,gpu}){
                                var merged=(List<string>)Static("SharedHdrPreprocessCore","MergeEncodeArguments",7).Invoke(null,new object[]{av,tone,false,0.08,0.32,"",true});
                                CheckR15cGraph(merged,route,"arib-std-b67",true);
                            }
                        }
                    }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
                }
                Set(m,"ColorSpace","bt709");Set(m,"ColorPrimaries","bt709");Set(m,"ColorTransfer","bt709");Set(m,"PixelFormat","yuv420p");
                Console.WriteLine("PASS R15c three actual production Plate geometry and independent clock contracts (GPU NOT_RUN)");
                var r15d=new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);
                r15d["FG_HDR_POLICY"]="AUTO";r15d["FG_FILM_BORDER_MODE"]="CLASSIC_WEAVE";r15d["FG_COLOR_ENABLED"]="0";
                r15d["FG_LUT_PROCESSING_MODE"]="GPU";r15d["FG_HEVC_GRAIN_PATH"]=plate;r15d["FG_GRAIN_ENGINE"]="NATIVE";
                Set(m,"ColorRange","pc");Set(m,"PixelFormat","yuv420p10le");
                foreach(string route in new[]{"r15d-pc-lut","r15d-pc-plate"}){
                    r15d["FG_GRAIN_ENABLED"]=route.EndsWith("-plate")?"1":"0";
                    object[] plan={root,input,m,r15d,caps,null,""};
                    HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,plan),"R15d PC prepare "+route+": "+plan[6]);
                    object req=Read(plan[5],"ExecutionRequest");
                    try{CheckR15dGraph((IList<string>)Read(req,"PixelGrainEncodeArguments"),route,m);}
                    finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
                }
                foreach(string matrix in new[]{"smpte170m","bt470bg"})foreach(string range in new[]{"tv","pc"})foreach(string route in new[]{"r16b-601-plate","r16b-601-lut-expand","r16b-601-plate-expand"}.Concat(R16cRoutes)){
                    var s16=new Dictionary<string,string>(r15d,StringComparer.OrdinalIgnoreCase);
                    ConfigureR16b(s16,route);if(R16cSubtitle(route))SetupR16cSubtitles(root,s16);
                    Set(m,"ColorSpace",matrix);Set(m,"ColorRange",range);Set(m,"ColorPrimaries",range=="pc"?"unknown":matrix);Set(m,"ColorTransfer",range=="pc"?"bt709":matrix);
                    Set(m,"FieldOrder",range=="pc"?"unknown":"progressive");Set(m,"PixelFormat",range=="pc"?"yuv420p10le":"yuv420p");
                    object[] plan={root,input,m,s16,caps,null,""};
                    HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,plan),"R16b prepare "+route+"/"+matrix+"/"+range+": "+plan[6]);
                    object req=Read(plan[5],"ExecutionRequest");
                    try{
                        var av=(IList<string>)Read(req,"PixelGrainEncodeArguments");CheckR16bGraph(av,route,m,false);
                        var registered=(IList<string>)Read(req,"OutputFiles");
                        HdrRequire(registered.Count==1,"R16b/c registered output count");
                        string stem=Path.GetFileNameWithoutExtension(registered[0]);
                        HdrRequire(R16NameMatches(stem,route),"R16b/c actual production output name: "+stem);
                        if(R16cSubtitle(route)){
                            HdrRequire(!R16NameMatches(stem.Replace("_SUB","_SUBTITLE"),route)&&
                                !R16NameMatches(stem.Replace("_SUB",""),route),"R16c subtitle token negative");
                            if(!R16bExpand(route))HdrRequire(stem.EndsWith("_SUB",StringComparison.Ordinal),"R16c ordinary production terminal subtitle token");
                        }else HdrRequire(!R16NameMatches(stem+"_SUB",route),"R16b/c unexpected subtitle negative");
                        // Match the actual outer production preparation binding, including ordinary non-Expand Plate.
                        Static("SharedInputTimelineCore","Bind",5).Invoke(null,new object[]{req,input,Path.Combine(root,"ffprobe.exe"),m,false});
                        var stages=(IList)Read(req,"DirectStages");HdrRequire(stages.Count==1&&(bool)Read(stages[0],"OrdinaryTimelineBound"),"R16b bound timeline");
                        foreach(double delay in new[]{0.0,0.32}){
                            var actual=(List<string>)Static("SharedOrdinaryTimelineCore","Build",4).Invoke(null,new object[]{av,input,0.08,delay});
                            CheckR16bGraph(actual,route,m,true);
                            var bad=new List<string>(actual);
                            int graphAt=bad.IndexOf("-filter_complex")+1;
                            bad[graphAt]=bad[graphAt].Replace(",hwupload=derive_device=cuda,setpts=",",hwdownload,format=p010le,setpts=");
                            bool rejected=false;try{CheckR16bGraph(bad,route,m,true);}catch(Exception){rejected=true;}
                            HdrRequire(rejected,"R16b missing direct CUDA tail must be rejected");
                        }
                        if(R16bExpand(route)){
                            s16["FG_COLOR_ENABLED"]="1";
                            object[] reject={root,m,s16,false,false,null,"",false};
                            HdrRequire(!(bool)Static("FilmBorderEncodingCore","TryCreate",8).Invoke(null,reject),"R16b/c unsupported Color Grade not admitted");
                        }
                    }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
                }
                Console.WriteLine("PASS R16b/c real BT.601 LUT Plate Digital Grain subtitle Expand contracts (GPU NOT_RUN)");
                r15d["FG_GRAIN_ENABLED"]="0";r15d.Remove("FG_LUT_PATH");r15d.Remove("FG_LUT_STRENGTH");
                foreach(string range in new[]{"tv","pc"})foreach(string matrix in new[]{"smpte170m","bt470bg"}){
                    Set(m,"ColorRange",range);Set(m,"ColorSpace",matrix);Set(m,"ColorPrimaries",matrix=="bt470bg"?"bt470m":"smpte170m");Set(m,"ColorTransfer",matrix=="bt470bg"?"bt470m":"bt709");
                    foreach(string field in (range=="tv"?new[]{"progressive","bb"}:new[]{"progressive"})){
                        Set(m,"FieldOrder",field);r15d["FG_DEINTERLACE"]=field=="bb"?"AUTO":"OFF";r15d["FG_DEINT_METHOD"]="BWDIF_CUDA";
                        object[] plan={root,input,m,r15d,caps,null,""};
                        HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,plan),"R15d 601 geometry prepare: "+plan[6]);
                        object req=Read(plan[5],"ExecutionRequest");
                        try{CheckR15dGraph((IList<string>)Read(req,"PixelGrainEncodeArguments"),"r15d-601-geometry",m);}
                        finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
                    }
                }
                Set(m,"ColorRange","tv");Set(m,"ColorSpace","bt709");Set(m,"ColorPrimaries","bt709");Set(m,"ColorTransfer","bt709");Set(m,"FieldOrder","progressive");Set(m,"PixelFormat","yuv420p");
                Console.WriteLine("PASS R15d full-range normalized LUT/Plate and explicit 601 geometry actual production graph contracts (GPU NOT_RUN)");
                var r15e=new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);
                r15e["FG_GRAIN_ENABLED"]="0";r15e["FG_FILM_BORDER_MODE"]="CLASSIC_WEAVE";r15e["FG_LUT_PROCESSING_MODE"]="CPU";
                SetupR15eSubtitles(root,r15e);
                foreach(string route in new[]{"r15e-sdr-sub","r15e-hdr-sub-preserve","r15e-hdr-sub-sdr"}){
                    bool hdrRoute=route!="r15e-sdr-sub";
                    Set(m,"ColorSpace",hdrRoute?"bt2020nc":"bt709");Set(m,"ColorPrimaries",hdrRoute?"bt2020":"bt709");
                    Set(m,"ColorTransfer",hdrRoute?"arib-std-b67":"bt709");Set(m,"PixelFormat",hdrRoute?"yuv420p10le":"yuv420p");
                    r15e["FG_HDR_POLICY"]=route.EndsWith("-preserve")?"PRESERVE":hdrRoute?"SDR":"AUTO";
                    object[] plan={root,input,m,r15e,caps,null,""};
                    HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,plan),"R15e actual preparation "+route+": "+plan[6]);
                    object req=Read(plan[5],"ExecutionRequest");
                    try{
                        var av=(IList<string>)Read(req,"PixelGrainEncodeArguments");CheckR15eGraph(av,route,(string)Read(m,"ColorTransfer"),false);
                        if(route.EndsWith("-sdr")){
                            var cpu=(List<string>)Static("SharedHdrPreprocessCore","BuildTunedToSdr",7).Invoke(null,new object[]{input,"-",m,"hable",false,"",""});
                            var gpu=(List<string>)Static("SharedHdrPreprocessCore","BuildTunedGpuArguments",3).Invoke(null,new object[]{cpu,"","hable"});
                            foreach(var tone in new[]{cpu,gpu}){
                                var merged=(List<string>)Static("SharedHdrPreprocessCore","MergeEncodeArguments",7).Invoke(null,new object[]{av,tone,false,0.08,0.32,"",true});
                                CheckR15eGraph(merged,route,"arib-std-b67",true);
                            }
                        }
                    }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
                }
                Set(m,"ColorSpace","bt709");Set(m,"ColorPrimaries","bt709");Set(m,"ColorTransfer","bt709");Set(m,"PixelFormat","yuv420p");
                Console.WriteLine("PASS R15e actual subtitle preparation/geometry/region graph contracts (GPU NOT_RUN)");
                var r15f=new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);
                r15f["FG_GRAIN_ENABLED"]="1";r15f["FG_GRAIN_ENGINE"]="PROCEDURAL";r15f["FG_FILM_BORDER_MODE"]="CLASSIC_WEAVE";
                r15f["FG_LUT_PROCESSING_MODE"]="CPU";r15f["FG_SUBTITLE"]="0";
                foreach(string route in new[]{"r15f-sdr-digital-lut","r15f-hdr-digital-sdr","r15f-hdr-pc-digital-preserve"}){
                    bool hdrRoute=route!="r15f-sdr-digital-lut",preserve=route.EndsWith("-preserve");
                    Set(m,"ColorSpace",hdrRoute?"bt2020nc":"bt709");Set(m,"ColorPrimaries",hdrRoute?"bt2020":"bt709");
                    Set(m,"ColorTransfer",hdrRoute?"arib-std-b67":"bt709");Set(m,"PixelFormat",hdrRoute?"yuv420p10le":"yuv420p");
                    r15f["FG_HDR_POLICY"]=preserve?"PRESERVE":hdrRoute?"SDR":"AUTO";r15f["FG_COLOR_ENABLED"]=preserve?"1":"0";
                    foreach(string range in preserve?new[]{"tv","pc"}:new[]{"tv"}){
                        Set(m,"ColorRange",range);
                        object[] plan={root,input,m,r15f,caps,null,""};
                        HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,plan),"R15f prepare "+route+": "+plan[6]);
                        object req=Read(plan[5],"ExecutionRequest");
                        try{
                            var av=(IList<string>)Read(req,"PixelGrainEncodeArguments");
                            CheckR15fGraph(av,route,(string)Read(m,"ColorTransfer"),false,range=="pc");
                            if(hdrRoute&&!preserve){
                                var cpu=(List<string>)Static("SharedHdrPreprocessCore","BuildTunedToSdr",7).Invoke(null,new object[]{input,"-",m,"hable",false,"",""});
                                var gpu=(List<string>)Static("SharedHdrPreprocessCore","BuildTunedGpuArguments",3).Invoke(null,new object[]{cpu,"","hable"});
                                foreach(var tone in new[]{cpu,gpu}){
                                    var merged=(List<string>)Static("SharedHdrPreprocessCore","MergeEncodeArguments",7).Invoke(null,new object[]{av,tone,false,0.08,0.32,"",true});
                                    CheckR15fGraph(merged,route,"arib-std-b67",true,false);
                                }
                            }
                        }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
                    }
                }
                Set(m,"ColorRange","tv");Set(m,"ColorSpace","bt709");Set(m,"ColorPrimaries","bt709");Set(m,"ColorTransfer","bt709");Set(m,"PixelFormat","yuv420p");
                Console.WriteLine("PASS R15f mixed Digital Grain actual production graph contracts (GPU NOT_RUN)");
                var r15g=new Dictionary<string,string>(r15f,StringComparer.OrdinalIgnoreCase);
                r15g["FG_LUT_PROCESSING_MODE"]="GPU";r15g["FG_COLOR_ENABLED"]="0";
                foreach(string route in new[]{"r15g-sdr-tv-digital-gpu","r15g-sdr-pc-digital-gpu","r15g-hdr-digital-sdr"}){
                    bool hdr=route=="r15g-hdr-digital-sdr",full=route=="r15g-sdr-pc-digital-gpu";
                    Set(m,"ColorSpace",hdr?"bt2020nc":"bt709");Set(m,"ColorPrimaries",hdr?"bt2020":"bt709");
                    Set(m,"ColorTransfer",hdr?"arib-std-b67":"bt709");Set(m,"PixelFormat",hdr||full?"yuv420p10le":"yuv420p");
                    Set(m,"ColorRange",full?"pc":"tv");r15g["FG_HDR_POLICY"]=hdr?"SDR":"AUTO";
                    object[] plan={root,input,m,r15g,caps,null,""};
                    HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,plan),"R15g prepare "+route+": "+plan[6]);
                    object req=Read(plan[5],"ExecutionRequest");
                    try{
                        var av=(IList<string>)Read(req,"PixelGrainEncodeArguments");
                        CheckR15gGraph(av,route,(string)Read(m,"ColorTransfer"),false);
                        if(hdr){
                            var cpu=(List<string>)Static("SharedHdrPreprocessCore","BuildTunedToSdr",7).Invoke(null,new object[]{input,"-",m,"hable",false,"",""});
                            var gpu=(List<string>)Static("SharedHdrPreprocessCore","BuildTunedGpuArguments",3).Invoke(null,new object[]{cpu,"","hable"});
                            foreach(var tone in new[]{cpu,gpu}){
                                var merged=(List<string>)Static("SharedHdrPreprocessCore","MergeEncodeArguments",7).Invoke(null,new object[]{av,tone,false,0.08,0.32,"",true});
                                CheckR15gGraph(merged,route,"arib-std-b67",true);
                            }
                        }
                    }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
                }
                Set(m,"ColorRange","unknown");Set(m,"ColorSpace","unknown");Set(m,"ColorPrimaries","unknown");Set(m,"ColorTransfer","unknown");Set(m,"FieldOrder","unknown");Set(m,"PixelFormat","yuv420p");
                r15g["FG_HDR_POLICY"]="AUTO";
                object[] untagged={root,input,m,r15g,caps,null,""};
                HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,untagged),"R15g missing SDR tags: "+untagged[6]);
                object ureq=Read(untagged[5],"ExecutionRequest");
                try{CheckR15gGraph((IList<string>)Read(ureq,"PixelGrainEncodeArguments"),"r15g-sdr-tv-digital-gpu","bt709",false);}
                finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{ureq});}
                Set(m,"ColorRange","tv");Set(m,"ColorSpace","bt709");Set(m,"ColorPrimaries","bt709");Set(m,"ColorTransfer","bt709");Set(m,"FieldOrder","progressive");
                Console.WriteLine("PASS R15g normalized GPU LUT/Digital Grain/region and SDR defaults production contracts (GPU NOT_RUN)");
                var r15h=new Dictionary<string,string>(r15c,StringComparer.OrdinalIgnoreCase);
                foreach(string route in new[]{"r15h-hdr-lut-gpu","r15h-hdr-plate-gpu","r15h-hdr-pc-plate-preserve"}){
                    bool preserve=route.EndsWith("-preserve");
                    Set(m,"ColorSpace","bt2020nc");Set(m,"ColorPrimaries","bt2020");Set(m,"PixelFormat","yuv420p10le");
                    r15h["FG_HDR_POLICY"]=preserve?"PRESERVE":"SDR";
                    r15h["FG_GRAIN_ENABLED"]=R15hPlate(route)?"1":"0";
                    r15h["FG_LUT_PROCESSING_MODE"]=preserve?"CPU":"GPU";
                    r15h["FG_COLOR_ENABLED"]=preserve?"1":"0";
                    foreach(string transfer in new[]{"arib-std-b67","smpte2084"})foreach(string range in preserve?new[]{"pc"}:new[]{"tv","pc"}){
                        Set(m,"ColorTransfer",transfer);Set(m,"ColorRange",range);
                        object[] plan={root,input,m,r15h,caps,null,""};
                        HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,plan),"R15h prepare "+route+": "+plan[6]);
                        object req=Read(plan[5],"ExecutionRequest");
                        try{
                            var av=(IList<string>)Read(req,"PixelGrainEncodeArguments");CheckR15hGraph(av,route,transfer,false);
                            if(!preserve){
                                var cpu=(List<string>)Static("SharedHdrPreprocessCore","BuildTunedToSdr",7).Invoke(null,new object[]{input,"-",m,"hable",false,"",""});
                                var gpu=(List<string>)Static("SharedHdrPreprocessCore","BuildTunedGpuArguments",3).Invoke(null,new object[]{cpu,"","hable"});
                                foreach(var tone in new[]{cpu,gpu}){
                                    var merged=(List<string>)Static("SharedHdrPreprocessCore","MergeEncodeArguments",7).Invoke(null,new object[]{av,tone,false,0.08,0.32,"",true});
                                    CheckR15hGraph(merged,route,transfer,true);
                                }
                            }
                        }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
                    }
                }
                Set(m,"ColorRange","tv");Set(m,"ColorSpace","bt709");Set(m,"ColorPrimaries","bt709");Set(m,"ColorTransfer","bt709");Set(m,"PixelFormat","yuv420p");
                Console.WriteLine("PASS R15h HDR converted normalized LUT and PC HDR Preserve Plate actual production contracts (GPU NOT_RUN)");
                var r15i=new Dictionary<string,string>(r15c,StringComparer.OrdinalIgnoreCase);
                r15i["FG_HDR_POLICY"]="AUTO";r15i["FG_COLOR_ENABLED"]="0";r15i["FG_SUBTITLE"]="0";
                string baseCube=r15i["FG_LUT_PATH"];
                string recipe="4,0,0,0,0,0,0,0,0,0,0,0";
                Set(m,"ColorRange","pc");Set(m,"PixelFormat","yuv420p10le");
                object grade=Static("ColorGrade","Parse",1).Invoke(null,new object[]{recipe});
                object gradeSignal=Static("ColorGradeCore","Signal",1).Invoke(null,new[]{m});
                object transform=Static("ColorGradeCore","Compose",4).Invoke(null,new object[]{grade,gradeSignal,baseCube,75});
                string composed=Path.Combine(root,"r15i-composed.cube");
                Static("ColorGradeCore","WriteCube",5).Invoke(null,new object[]{composed,33,gradeSignal,transform,false});
                r15i["FG_COLOR_GRADE"]=recipe;r15i["FG_COLOR_GRADE_BASE_LUT"]=baseCube;
                r15i["FG_LUT_PATH"]=composed;r15i["FG_LUT_STRENGTH"]="100";
                foreach(string route in new[]{"r15i-pc-grade-cpu","r15i-pc-grade-plate-gpu"}){
                    r15i["FG_GRAIN_ENABLED"]=R15iPlate(route)?"1":"0";
                    r15i["FG_LUT_PROCESSING_MODE"]=R15iPlate(route)?"GPU":"CPU";
                    object[] plan={root,input,m,r15i,caps,null,""};
                    HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,plan),"R15i prepare "+route+": "+plan[6]);
                    object req=Read(plan[5],"ExecutionRequest");
                    try{CheckR15iGraph((IList<string>)Read(req,"PixelGrainEncodeArguments"),route,m);}
                    finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
                }
                foreach(string route in new[]{"r15j-pc-grade-plate-cpu","r15j-pc-grade-digital-gpu","r15j-tv-grade-digital-cpu"}){
                    bool plateJ=R15jPlate(route);
                    Set(m,"ColorRange",route.Contains("-pc-")?"pc":"tv");
                    r15i["FG_GRAIN_ENABLED"]="1";r15i["FG_GRAIN_ENGINE"]=plateJ?"NATIVE":"PROCEDURAL";
                    r15i["FG_LUT_PROCESSING_MODE"]=route.EndsWith("-gpu")?"GPU":"CPU";
                    object[] plan={root,input,m,r15i,caps,null,""};
                    HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,plan),"R15j prepare "+route+": "+plan[6]);
                    object req=Read(plan[5],"ExecutionRequest");
                    try{CheckR15jGraph((IList<string>)Read(req,"PixelGrainEncodeArguments"),route);}
                    finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
                }
                foreach(string route in new[]{"r15k-pc-grade-digital-cpu","r15k-hdr-grade-digital-cpu","r15k-hdr-grade-digital-gpu"}){
                    bool converted=route.Contains("-hdr-");
                    Set(m,"ColorRange",converted?"tv":"pc");Set(m,"ColorSpace",converted?"bt2020nc":"bt709");Set(m,"ColorPrimaries",converted?"bt2020":"bt709");
                    Set(m,"ColorTransfer",converted?"arib-std-b67":"bt709");Set(m,"PixelFormat","yuv420p10le");
                    r15i["FG_HDR_POLICY"]=converted?"SDR":"AUTO";r15i["FG_GRAIN_ENABLED"]="1";r15i["FG_GRAIN_ENGINE"]="PROCEDURAL";
                    r15i["FG_LUT_PROCESSING_MODE"]=route.EndsWith("-gpu")?"GPU":"CPU";
                    object[] plan={root,input,m,r15i,caps,null,""};
                    HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,plan),"R15k prepare "+route+": "+plan[6]);
                    object req=Read(plan[5],"ExecutionRequest");
                    try{CheckR15kGraph((IList<string>)Read(req,"PixelGrainEncodeArguments"),route,(string)Read(m,"ColorTransfer"),false);}
                    finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
                }
                r15i["FG_HDR_POLICY"]="SDR";r15i["FG_GRAIN_ENGINE"]="NATIVE";r15i["FG_LUT_PROCESSING_MODE"]="GPU";
                Set(m,"ColorSpace","bt2020nc");Set(m,"ColorPrimaries","bt2020");Set(m,"PixelFormat","yuv420p10le");
                foreach(string route in new[]{"r15l-hdr-grade-lut-gpu","r15l-hdr-grade-plate-gpu"}){
                    r15i["FG_GRAIN_ENABLED"]=R15hPlate(route)?"1":"0";
                    foreach(string transfer in new[]{"arib-std-b67","smpte2084"})foreach(string range in new[]{"tv","pc"}){
                        Set(m,"ColorTransfer",transfer);Set(m,"ColorRange",range);
                        object[] plan={root,input,m,r15i,caps,null,""};
                        HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,plan),"R15l prepare "+route+": "+plan[6]);
                        object req=Read(plan[5],"ExecutionRequest");
                        try{
                            var av=(IList<string>)Read(req,"PixelGrainEncodeArguments");CheckR15hGraph(av,route,transfer,false);
                            var cpu=(List<string>)Static("SharedHdrPreprocessCore","BuildTunedToSdr",7).Invoke(null,new object[]{input,"-",m,"hable",false,"",""});
                            var gpu=(List<string>)Static("SharedHdrPreprocessCore","BuildTunedGpuArguments",3).Invoke(null,new object[]{cpu,"","hable"});
                            foreach(var tone in new[]{cpu,gpu}){
                                var merged=(List<string>)Static("SharedHdrPreprocessCore","MergeEncodeArguments",7).Invoke(null,new object[]{av,tone,false,0.08,0.32,"",true});
                                CheckR15hGraph(merged,route,transfer,true);
                            }
                        }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
                        var rawGrade=new Dictionary<string,string>(r15i,StringComparer.OrdinalIgnoreCase);
                        rawGrade.Remove("FG_COLOR_GRADE_BASE_LUT");
                        object[] rejected={root,m,rawGrade,false,false,null,"",false};
                        HdrRequire(!(bool)Static("FilmBorderEncodingCore","TryCreate",8).Invoke(null,rejected),"R15l unprepared Grade must be rejected");
                    }
                }
                // R15m: exercise the real producer, not only its observer classification.
                var r15mState=new Dictionary<string,string>(r15i,StringComparer.OrdinalIgnoreCase);
                r15mState["FG_GRAIN_ENABLED"]="0";r15mState["FG_HDR_POLICY"]="SDR";
                SetupR15mSubtitles(root,r15mState);
                Set(m,"ColorTransfer","arib-std-b67");Set(m,"ColorRange","tv");
                object[] r15mPlan={root,input,m,r15mState,caps,null,""};
                HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,r15mPlan),"R15m prepare: "+r15mPlan[6]);
                object r15mReq=Read(r15mPlan[5],"ExecutionRequest");
                try{
                    var av=(IList<string>)Read(r15mReq,"PixelGrainEncodeArguments");
                    CheckR15mGraph(av,"r15m-hdr-grade-gpu-sub",false);
                    var cpu=(List<string>)Static("SharedHdrPreprocessCore","BuildTunedToSdr",7).Invoke(null,new object[]{input,"-",m,"hable",false,"",""});
                    var gpu=(List<string>)Static("SharedHdrPreprocessCore","BuildTunedGpuArguments",3).Invoke(null,new object[]{cpu,"","hable"});
                    foreach(var tone in new[]{cpu,gpu}){
                        var merged=(List<string>)Static("SharedHdrPreprocessCore","MergeEncodeArguments",7).Invoke(null,new object[]{av,tone,false,0.08,0.32,"",true});
                        CheckR15mGraph(merged,"r15m-hdr-grade-gpu-sub",true);
                    }
                }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{r15mReq});}
                Console.WriteLine("PASS R15m real production graph contract (GPU NOT_RUN)");
                // R15n: use the production graph for each effect family, not an invented filter.
                var r15nState=new Dictionary<string,string>(r15c,StringComparer.OrdinalIgnoreCase);
                r15nState["FG_HDR_POLICY"]="AUTO";r15nState["FG_LUT_PROCESSING_MODE"]="GPU";r15nState["FG_COLOR_ENABLED"]="0";
                r15nState.Remove("FG_COLOR_GRADE");r15nState.Remove("FG_COLOR_GRADE_BASE_LUT");
                SetupR15mSubtitles(root,r15nState);
                foreach(string signal in new[]{"bt709","unknown","unspecified"})foreach(string route in new[]{"r15n-sdr-lut-sub","r15n-sdr-plate-sub","r15n-sdr-digital-sub"}){
                    Set(m,"ColorRange",signal=="bt709"?"tv":signal);Set(m,"ColorSpace",signal);Set(m,"ColorPrimaries",signal);Set(m,"ColorTransfer",signal);
                    Set(m,"PixelFormat",signal=="unknown"?"yuv420p10le":"yuv420p");
                    Set(m,"FieldOrder",signal=="bt709"?"progressive":signal);
                    r15nState["FG_GRAIN_ENABLED"]=route=="r15n-sdr-lut-sub"?"0":"1";
                    r15nState["FG_GRAIN_ENGINE"]=route=="r15n-sdr-digital-sub"?"PROCEDURAL":"NATIVE";
                    object[] plan={root,input,m,r15nState,caps,null,""};
                    HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,plan),"R15n prepare "+route+"/"+signal+": "+plan[6]);
                    object req=Read(plan[5],"ExecutionRequest");
                    try{
                        var av=(IList<string>)Read(req,"PixelGrainEncodeArguments");CheckR15nGraph(av,route,false);
                        var args=(List<string>)Static("SharedOrdinaryTimelineCore","Build",4).Invoke(null,new object[]{av,input,0.08,0.32});
                        CheckR15nGraph(args,route,true);
                        var stages=(IList)Read(req,"DirectStages");
                        HdrRequire(stages.Count==1&&(bool)Read(stages[0],"OrdinaryTimelineBound"),"R15n actual ordinary timeline bound");
                    }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
                }
                // Explicit Full Range remains outside this newly admitted subtitle route.
                Set(m,"ColorRange","pc");Set(m,"ColorSpace","bt709");Set(m,"ColorPrimaries","bt709");Set(m,"ColorTransfer","bt709");Set(m,"FieldOrder","progressive");
                object[] rejectR15n={root,input,m,r15nState,caps,null,""};
                bool rejectedR15n=!(bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,rejectR15n);
                if(!rejectedR15n)Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{Read(rejectR15n[5],"ExecutionRequest")});
                HdrRequire(rejectedR15n,"R15n PC SDR mixed subtitle route must remain excluded");
                Console.WriteLine("PASS R15n real SDR LUT/Plate/Digital Grain subtitle graph and timeline contracts (GPU NOT_RUN)");
                Set(m,"ColorRange","pc");Set(m,"ColorSpace","bt709");Set(m,"ColorPrimaries","bt709");Set(m,"ColorTransfer","bt709");r15i["FG_HDR_POLICY"]="AUTO";r15i["FG_GRAIN_ENGINE"]="NATIVE";
                r15i.Remove("FG_COLOR_GRADE");r15i.Remove("FG_COLOR_GRADE_BASE_LUT");
                r15i["FG_LUT_PATH"]=baseCube;r15i["FG_LUT_STRENGTH"]="75";r15i["FG_LUT_PROCESSING_MODE"]="CPU";r15i["FG_GRAIN_ENABLED"]="0";
                foreach(string matrix in new[]{"smpte170m","bt470bg"})foreach(string range in new[]{"tv","pc"}){
                    Set(m,"ColorSpace",matrix);Set(m,"ColorPrimaries",matrix=="bt470bg"?"bt470m":"smpte170m");Set(m,"ColorTransfer",matrix=="bt470bg"?"bt470m":"bt709");Set(m,"ColorRange",range);
                    foreach(string field in range=="tv"?new[]{"progressive","bb"}:new[]{"progressive"}){
                        Set(m,"FieldOrder",field);r15i["FG_DEINTERLACE"]=field=="bb"?"AUTO":"OFF";r15i["FG_DEINT_METHOD"]="BWDIF_CUDA";
                        object[] plan={root,input,m,r15i,caps,null,""};
                        HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,plan),"R15i 601 prepare: "+plan[6]);
                        object req=Read(plan[5],"ExecutionRequest");
                        try{CheckR15iGraph((IList<string>)Read(req,"PixelGrainEncodeArguments"),"r15i-601-lut-cpu",m);}
                        finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
                    }
                    r15i["FG_COLOR_GRADE"]=recipe;
                    object[] badGrade={root,m,r15i,false,false,null,"",false};
                    HdrRequire(!(bool)Static("FilmBorderEncodingCore","TryCreate",8).Invoke(null,badGrade),"R15i 601 BT.709 grade guard");
                    r15i.Remove("FG_COLOR_GRADE");
                }
                Set(m,"ColorRange","tv");Set(m,"ColorSpace","bt709");Set(m,"ColorPrimaries","bt709");Set(m,"ColorTransfer","bt709");Set(m,"FieldOrder","progressive");Set(m,"PixelFormat","yuv420p");
                Console.WriteLine("PASS R15i source-domain CPU LUT and prepared PC normalized grade Plate contracts (GPU NOT_RUN)");
                Set(caps,"VulkanP010CudaHevcAvailable",false);
                object[] r14NoCap={root,input,m,state,caps,null,""};
                HdrRequire(!(bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,r14NoCap),"R14 no silent CPU downgrade");
                state["FG_SVP_INTERPOLATE"]="1";
                state.Remove("FG_LUT_PATH");state.Remove("FG_LUT_STRENGTH");state.Remove("FG_LUT_PROCESSING_MODE");state["FG_COLOR_ENABLED"]="0";state["FG_RESIZE_MODE"]="OFF";
                state.Remove("FG_CINEMATIC_FRAME");state.Remove("FG_FRAME_MODE");state.Remove("FG_CINEMATIC_BARS");state.Remove("FG_RESIZE_CROP_AFTER");state.Remove("FG_RESIZE_CROP_MARGINS");
                Set(m,"ColorRange","pc");object[] pc={root,m,state,true,false,null,"",true};
                HdrRequire(!(bool)Static("FilmBorderEncodingCore","TryCreate",8).Invoke(null,pc),"R12a PC producer guard");
                Set(m,"ColorRange","tv");object[] unsupported={root,m,state,true,false,null,"",false};
                HdrRequire(!(bool)Static("FilmBorderEncodingCore","TryCreate",8).Invoke(null,unsupported),"R12a unsupported producer guard");
                state["FG_GRAIN_ENABLED"]="1";state["FG_GRAIN_ENGINE"]="PROCEDURAL";object[] grain={root,m,state,true,false,null,"",true};
                HdrRequire(!(bool)Static("FilmBorderEncodingCore","TryCreate",8).Invoke(null,grain),"R12a interpolated grain guard");
                state["FG_GRAIN_ENABLED"]="0";state["FG_SVP_INTERPOLATE"]="0";state["FG_DEINTERLACE"]="OFF";
            }finally{Environment.SetEnvironmentVariable("FGS_S4_GPU_BORDER",oldGpu);Environment.SetEnvironmentVariable("FGS_S4_GPU_FFMPEG",oldFfmpeg);}
            // R12d actual BT.601 source-domain artwork, region-copy and NVENC VUI.
            state["FG_MODE"]="HEVC";state["FG_SVP_INTERPOLATE"]="0";state["FG_DEINTERLACE"]="OFF";
            string savedGpu=Environment.GetEnvironmentVariable("FGS_S4_GPU_BORDER");
            try{
                Environment.SetEnvironmentVariable("FGS_S4_GPU_BORDER","1");
                foreach(string matrix in new[]{"smpte170m","bt470bg"})foreach(string range in new[]{"tv","pc"}){
                    Set(m,"ColorSpace",matrix);Set(m,"ColorPrimaries",matrix);Set(m,"ColorTransfer","bt709");Set(m,"ColorRange",range);
                    object[] plan={root,input,m,state,caps,null,""};
                    HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,plan),"R12d 601 plan "+matrix+"/"+range+": "+plan[6]);
                    object req=Read(plan[5],"ExecutionRequest");
                    try{
                        var av=new List<string>((IList<string>)Read(req,"PixelGrainEncodeArguments"));
                        string g=av[av.IndexOf("-filter_complex")+1],levels=range=="pc"?"full":"limited";
                        HdrRequire(g.Contains("setparams=range="+levels+":color_primaries="+matrix+":color_trc=bt709:colorspace="+matrix)&&
                            g.Contains(":matrix="+matrix+":primaries="+matrix+":transfer=bt709:range="+levels)&&
                            g.Contains(":color_primaries="+matrix+":colorspace="+matrix+":color_trc=bt709")&&
                            g.Contains("[fgsfilm_gpu_video]settb=AVTB,split=2[fgsexact][fgsclock]")&&g.Contains("hwupload=derive_device=cuda"),"R12d actual 601 picture/art/motion");
                        HdrRequire(av[av.LastIndexOf("-colorspace")+1]==matrix&&av[av.LastIndexOf("-color_primaries")+1]==matrix&&
                            av[av.LastIndexOf("-color_trc")+1]=="bt709"&&av[av.LastIndexOf("-color_range")+1]==range,"R12d 601 encoder VUI");
                    }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
                }
                // R14 explicit PAL signal and automatic Bob; real production filter and VUI, not GPU execution.
                Set(m,"Width",720);Set(m,"Height",576);Set(m,"SampleAspectRatio","16:15");Set(m,"AvgFrameRate","25/1");
                Set(m,"PixelFormat","yuv420p");Set(m,"ColorSpace","bt470bg");Set(m,"ColorPrimaries","bt470m");Set(m,"ColorTransfer","bt470m");Set(m,"ColorRange","tv");
                foreach(string field in new[]{"progressive","tt"}){
                    Set(m,"FieldOrder",field);state["FG_DEINTERLACE"]=field=="tt"?"AUTO":"OFF";state["FG_DEINT_METHOD"]="BWDIF_CUDA";
                    object[] pal={root,input,m,state,caps,null,""};
                    HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,pal),"R14 actual PAL "+field+": "+pal[6]);
                    object req=Read(pal[5],"ExecutionRequest");
                    try{
                        var av=new List<string>((IList<string>)Read(req,"PixelGrainEncodeArguments"));
                        string g=av[av.IndexOf("-filter_complex")+1];
                        HdrRequire(g.Contains("setparams=range=limited:color_primaries=bt470m:color_trc=bt470m:colorspace=bt470bg")&&
                            g.Contains(":matrix=bt470bg:primaries=bt470m:transfer=bt470m:range=limited")&&
                            g.Contains(":color_primaries=bt470m:colorspace=bt470bg:color_trc=bt470m")&&
                            av[av.LastIndexOf("-colorspace")+1]=="bt470bg"&&av[av.LastIndexOf("-color_primaries")+1]=="bt470m"&&av[av.LastIndexOf("-color_trc")+1]=="bt470m","R14 PAL actual output signal");
                        if(field=="tt")CheckR12Graph(av,"r12-bob-cuda");
                    }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
                }
                Set(m,"FieldOrder","progressive");state["FG_DEINTERLACE"]="OFF";
                state["FG_GRAIN_ENABLED"]="1";object[] reject={root,m,state,false,false,null,"",false};
                HdrRequire(!(bool)Static("FilmBorderEncodingCore","TryCreate",8).Invoke(null,reject),"R12d 601 grain guard");
                state["FG_GRAIN_ENABLED"]="0";Set(m,"ColorRange","tv");Environment.SetEnvironmentVariable("FGS_S4_GPU_BORDER","0");
                object[] noGpu={root,input,m,state,caps,null,""};
                HdrRequire(!(bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,noGpu),"R12d 601 no CPU fallback");
                Set(m,"ColorSpace","bt2020nc");object[] bad={root,m,state,false,false,null,"",false};
                HdrRequire(!(bool)Static("FilmBorderEncodingCore","TryCreate",8).Invoke(null,bad),"R12d unsupported SDR matrix guard");
            }finally{Environment.SetEnvironmentVariable("FGS_S4_GPU_BORDER",savedGpu);}
        }finally{Directory.Delete(root,true);}
        Console.WriteLine("PASS RL-R02e/R12a Expand Canvas range, GPU/CPU, bob and OpenSVP production clocks (no GPU)");
    }
    static void BorderHdrRangeContract(string exe){
        string root=Path.Combine(Path.GetTempPath(),"FGS_R02g & ( ) ^ % ! "+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string old=Environment.GetEnvironmentVariable("FGS_S4_GPU_BORDER");
        string oldFfmpeg=Environment.GetEnvironmentVariable("FGS_S4_GPU_FFMPEG");
        try{
            Environment.SetEnvironmentVariable("FGS_S4_GPU_BORDER","1");
            Environment.SetEnvironmentVariable("FGS_S4_GPU_FFMPEG",null);
            string asset=Path.Combine("Utils","_FilmBorders","cinema35_dark_1920x1080.png");
            Directory.CreateDirectory(Path.Combine(root,"Utils","_FilmBorders"));
            File.Copy(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(exe)),asset),Path.Combine(root,asset));
            using(var f=File.Create(Path.Combine(root,"Utils","_FilmBorders","cinema35_dark_1920x1080_rgba.raw")))f.SetLength(1920L*1080*4);
            File.WriteAllText(Path.Combine(root,"FilmGrain_Config.ini"),"FFMPEG_DIR="+root);
            string input=Path.Combine(root,"input.mp4");
            File.WriteAllText(input,"contract only");
            // Only simulate zscale capability discovery; never simulate encoding or GPU execution.
            using(var provider=new Microsoft.CSharp.CSharpCodeProvider()){
                var cp=new System.CodeDom.Compiler.CompilerParameters();
                cp.GenerateExecutable=true;
                cp.GenerateInMemory=false;
                cp.OutputAssembly=Path.Combine(root,"ffmpeg.exe");
                var result=provider.CompileAssemblyFromSource(cp,"using System; public static class FakeFfmpeg { public static int Main(string[] args) { if(Array.IndexOf(args,\"filter=zscale\")>=0){Console.WriteLine(\"Filter zscale\");return 0;} return 1; } }");
                HdrRequire(!result.Errors.HasErrors,"R02g zscale probe fixture compile");
            }
            File.WriteAllText(Path.Combine(root,"ffprobe.exe"),"contract only");
            object m=New("MediaProbeInfo"),caps=New("HardwareCapabilitySnapshot");
            Set(m,"HasVideo",true);Set(m,"Width",1920);Set(m,"Height",1080);Set(m,"AvgFrameRate","24/1");Set(m,"Duration","8");
            Set(m,"PixelFormat","yuv420p10le");Set(m,"FieldOrder","progressive");Set(m,"SampleAspectRatio","1:1");
            Set(m,"ColorPrimaries","bt2020");Set(m,"ColorSpace","bt2020nc");
            Set(caps,"Ready",true);Set(caps,"HevcAvailable",true);Set(caps,"GpuName","NVIDIA GeForce RTX 4080");
            var state=new Dictionary<string,string>{{"FG_MODE","HEVC"},{"FG_GRAIN_ENABLED","0"},{"FG_GRAIN_ENGINE","PROCEDURAL"},
                {"FG_SPEED","FAST"},{"FG_CONTAINER","MKV"},{"FG_FPS_MODE","SOURCE"},{"FG_HEVC_SPATIAL_AQ","8"},
                {"FG_BITRATE","20000"},{"FG_BITRATE_MODE","MANUAL"},{"FG_DEINTERLACE","OFF"},{"FG_HDR_POLICY","PRESERVE"},
                {"FG_RESIZE_MODE","OFF"},{"FG_AUDIO_MODE","COPY"},{"FG_FILM_BORDER_EXPAND_PX","0"}};
            foreach(string trc in new[]{"smpte2084","arib-std-b67"})foreach(string range in new[]{"tv","pc"})foreach(string mode in new[]{"DARK_STATIC","DARK_WEAVE"}){
                Set(m,"ColorTransfer",trc);Set(m,"ColorRange",range);state["FG_FILM_BORDER_MODE"]=mode;
                string levels=range=="pc"?"full":"limited";
                object[] args={root,input,m,state,caps,null,""};
                HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,args),"R02g prepare "+trc+"/"+range+": "+args[6]);
                object req=Read(args[5],"ExecutionRequest");
                try{
                    var av=new List<string>((IList<string>)Read(req,"PixelGrainEncodeArguments"));
                    string graph=av[av.IndexOf("-filter_complex")+1];
                    HdrRequire(graph.Contains("libplacebo=inputs=2:")&&graph.Contains(":color_trc=smpte2084:range="+levels)&&
                        graph.Contains("hwupload=derive_device=cuda,setparams=range="+levels+":color_primaries=bt2020:color_trc="+trc)&&
                        av[av.LastIndexOf("-color_range")+1]==range&&av[av.LastIndexOf("-color_trc")+1]==trc,
                        "R02g composition and encoder signal: "+graph);
                    if(trc=="arib-std-b67")HdrRequire(graph.Contains("color_trc=arib-std-b67:range="+levels+":tonemapping=clip"),"R02g HLG finish");
                    if(range=="pc")HdrRequire(graph.Contains("scale=in_range=full:out_range=full,format=p010le,setparams=range=full:")&&!graph.Contains("range=limited"),"R02g PC input and output");
                }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
            }
            // R11: actual prepared HLG Plate graphs, separate GPU Classic, Expand
            // and CPU Classic. The zscale-only probe fixture never runs a GPU encode.
            Set(m,"ColorRange","tv");Set(m,"ColorTransfer","arib-std-b67");Set(m,"AvgFrameRate","50/1");
            string r11Plate=Path.Combine(root,"plate.mov");File.WriteAllText(r11Plate,"contract only");
            state["FG_GRAIN_ENABLED"]="1";state["FG_GRAIN_ENGINE"]="NATIVE";state["FG_HEVC_GRAIN_PATH"]=r11Plate;
            state["FG_FILM_BORDER_MODE"]="DARK_STATIC";
            foreach(string route in new[]{"classic","expand","cpu"}){
                bool cpu=route=="cpu",expand=route=="expand";
                Environment.SetEnvironmentVariable("FGS_S4_GPU_BORDER",cpu?"0":"1");
                state["FG_FILM_BORDER_EXPAND_PX"]=expand?"48":"0";
                object[] p={root,input,m,state,caps,null,""};
                HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,p),"R11 production prepare "+route+": "+p[6]);
                object req=Read(p[5],"ExecutionRequest");
                try{
                    var av=new List<string>((IList<string>)Read(req,"PixelGrainEncodeArguments"));
                    string graph=av[av.IndexOf("-filter_complex")+1];
                    CheckR11FixedGraph(graph,cpu,expand);
                    HdrRequire(av.Contains("hevc_nvenc")&&av.Contains("main10")&&av.Contains("0:a?")&&av.Contains("copy")&&
                        av[av.LastIndexOf("-color_trc")+1]=="arib-std-b67"&&av[av.LastIndexOf("-color_range")+1]=="tv",
                        "R11 production media/codec contract "+route);
                }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
            }
            Environment.SetEnvironmentVariable("FGS_S4_GPU_BORDER","1");
            state["FG_FILM_BORDER_EXPAND_PX"]="0";state["FG_GRAIN_ENABLED"]="0";state["FG_GRAIN_ENGINE"]="PROCEDURAL";
            state.Remove("FG_HEVC_GRAIN_PATH");
            Set(m,"AvgFrameRate","24/1");
            Console.WriteLine("PASS R11 actual HLG Plate Classic/Expand/CPU source clock and guard (no GPU)");
            Set(m,"ColorRange","pc");
            object[] forbidden={root,m,state,true,true,null,"",true};
            HdrRequire(!(bool)Static("FilmBorderEncodingCore","TryCreate",8).Invoke(null,forbidden),"R02g interpolation guard");
            state["FG_FILM_BORDER_EXPAND_PX"]="48";forbidden[3]=false;
            foreach(string trc in new[]{"smpte2084","arib-std-b67"})foreach(string mode in new[]{"DARK_STATIC","DARK_WEAVE"}){
                Set(m,"ColorTransfer",trc);state["FG_FILM_BORDER_MODE"]=mode;
                object[] fullExpand={root,input,m,state,caps,null,""};
                HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,fullExpand),"R13 PC HDR Expand prepare: "+fullExpand[6]);
                object req=Read(fullExpand[5],"ExecutionRequest");
                try{
                    var av=new List<string>((IList<string>)Read(req,"PixelGrainEncodeArguments"));string graph=av[av.IndexOf("-filter_complex")+1];
                    if(trc=="arib-std-b67")CheckR12Graph(av,"r13-hlg-pc-preserve");
                    var stages=(System.Collections.IList)Read(req,"DirectStages");
                    HdrRequire(stages.Count==1 && (bool)Read(stages[0],"OrdinaryTimelineBound") && Read(stages[0],"BeforeRunPreparation")!=null,"R13 PC HDR Expand actual stage timeline binding");
                    var clock=(List<string>)Static("SharedOrdinaryTimelineCore","Build",4).Invoke(null,new object[]{av,input,0.1,0.04});
                    HdrRequire(clock.Contains("-copyts")&&clock[clock.IndexOf("-itsoffset")+1]=="-0.1"&&clock[clock.IndexOf("-filter_complex")+1].Contains("setpts=PTS-STARTPTS+0.04/TB[vout]")&&clock[clock.IndexOf("-enc_time_base:v")+1]=="filter","R13 PC HDR Expand delayed video timeline");
                    HdrRequire(graph.Contains("setparams=range=full:color_primaries=bt2020:color_trc="+trc+":colorspace=bt2020nc")&&
                        graph.Contains(":matrix=2020_ncl:primaries=2020:transfer="+trc+":range=full")&&
                        graph.Contains("[fgsfilm_gpu_video]settb=AVTB")&&graph.Contains("hwupload=derive_device=cuda")&&!graph.Contains("range=limited")&&
                        (mode=="DARK_STATIC"||graph.Contains(":color_trc="+trc+":range=full"))&&av[av.LastIndexOf("-color_range")+1]=="pc"&&
                        av[av.LastIndexOf("-color_trc")+1]==trc&&!av.Contains("-r")&&av[av.IndexOf("-enc_time_base:v")+1]=="filter","R13 PC HDR Expand actual graph / range / clock");
                }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
            }
            state["FG_COLOR_ENABLED"]="1";object[] mixedPC={root,m,state,false,true,null,"",false};
            HdrRequire((bool)Static("FilmBorderEncodingCore","TryCreate",8).Invoke(null,mixedPC),"R15b PC HDR Expand color admission");state["FG_COLOR_ENABLED"]="0";
            state["FG_SUBTITLE"]="1";
            HdrRequire(!(bool)Static("FilmBorderEncodingCore","TryCreate",8).Invoke(null,mixedPC),"R15b PC HDR Expand subtitle guard");state["FG_SUBTITLE"]="0";
            state["FG_FILM_BORDER_EXPAND_PX"]="0";state["FG_GRAIN_ENABLED"]="1";
            HdrRequire(!(bool)Static("FilmBorderEncodingCore","TryCreate",8).Invoke(null,forbidden),"R02g grain guard");
            state["FG_GRAIN_ENABLED"]="0";
            Environment.SetEnvironmentVariable("FGS_S4_GPU_BORDER","0");
            object[] disabled={root,input,m,state,caps,null,""};
            HdrRequire(!(bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,disabled)&&((string)disabled[6]).Contains("no CPU border fallback"),"R02g no fallback");
        }finally{
            Environment.SetEnvironmentVariable("FGS_S4_GPU_BORDER",old);
            Environment.SetEnvironmentVariable("FGS_S4_GPU_FFMPEG",oldFfmpeg);
            Directory.Delete(root,true);
        }
        Console.WriteLine("PASS RL-R02g PC/TV HDR Overlay source, composition, HLG finish, VUI and guards (no GPU)");
    }
    static void Svp12Contract(string exe){
        string root=Path.Combine(Path.GetTempPath(),"FGS_R02k & ( ) ^ % ! "+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try{
            string svp=Path.Combine(root,"_OpenSVPFlow"),plugins=Path.Combine(svp,"Plugins"),scripts=Path.Combine(svp,".venv","Scripts");
            Directory.CreateDirectory(plugins);Directory.CreateDirectory(scripts);
            foreach(string name in new[]{"svpflow1_vs.dll","svpflow2_vs.dll"})File.WriteAllText(Path.Combine(plugins,name),"contract only");
            File.WriteAllText(Path.Combine(scripts,"vspipe.exe"),"contract only");
            File.Copy(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(exe)),"_OpenSVPFlow","FilmGrain_OpenSVPFlow.vpy"),Path.Combine(svp,"FilmGrain_OpenSVPFlow.vpy"));
            File.WriteAllText(Path.Combine(root,"FilmGrain_Config.ini"),"FFMPEG_DIR="+root);
            string input=Path.Combine(root,"input.mp4");
            File.WriteAllText(input,"contract only");File.WriteAllText(Path.Combine(root,"ffmpeg.exe"),"contract only");File.WriteAllText(Path.Combine(root,"ffprobe.exe"),"contract only");
            object m=New("MediaProbeInfo"),caps=New("HardwareCapabilitySnapshot");
            Set(m,"HasVideo",true);Set(m,"Width",1920);Set(m,"Height",1080);Set(m,"AvgFrameRate","24/1");Set(m,"Duration","8");
            Set(m,"PixelFormat","yuv420p12le");Set(m,"FieldOrder","progressive");Set(m,"SampleAspectRatio","1:1");
            Set(m,"ColorPrimaries","bt2020");Set(m,"ColorSpace","bt2020nc");
            Set(caps,"Ready",true);Set(caps,"HevcAvailable",true);Set(caps,"GpuName","NVIDIA GeForce RTX 4080");
            var state=new Dictionary<string,string>{{"FG_MODE","HEVC"},{"FG_GRAIN_ENABLED","0"},{"FG_GRAIN_ENGINE","PROCEDURAL"},
                {"FG_SPEED","FAST"},{"FG_CONTAINER","MKV"},{"FG_FPS_MODE","SOURCE"},{"FG_HEVC_SPATIAL_AQ","8"},
                {"FG_BITRATE","20000"},{"FG_BITRATE_MODE","MANUAL"},{"FG_DEINTERLACE","OFF"},{"FG_HDR_POLICY","PRESERVE"},
                {"FG_RESIZE_MODE","OFF"},{"FG_AUDIO_MODE","COPY"},{"FG_FILM_BORDER_MODE","OFF"},
                {"FG_SVP_INTERPOLATE","1"},{"FG_INTERPOLATION_ENGINE","SVP"},{"FG_INTERPOLATION_TARGET_FPS","48/1"}};
            foreach(string trc in new[]{"smpte2084","arib-std-b67"})foreach(string range in new[]{"pc","tv"})foreach(string backend in new[]{"GPU16","CPU10"}){
                Set(m,"ColorTransfer",trc);Set(m,"ColorRange",range);state["FG_SVP_HDR_BACKEND"]=backend;
                object[] resolved={m,state,null,"",""};
                HdrRequire((bool)Static("SharedInterpolationBypassCore","TryResolve",5).Invoke(null,resolved),"R02k shared HDR policy");
                var normalized=(IDictionary<string,string>)resolved[2];
                HdrRequire(normalized["FG_SVP_HDR_SOURCE_DEPTH"]=="12"&&normalized["FG_SVP_HDR12_RANGE"]==range&&normalized["FG_SVP_HDR12_TRANSFER"]==trc,"R02k real source signal");
                object[] again={m,normalized,null,"",""};
                HdrRequire((bool)Static("SharedInterpolationBypassCore","TryResolve",5).Invoke(null,again)&&again[2]==null,"R02k policy recursion converges");
                string signal=(string)Static("SharedSvpCore","Hdr12InputSignal",1).Invoke(null,new object[]{normalized});
                object[] args={root,input,m,state,caps,null,""};
                HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,args),"R02k prepare: "+args[6]);
                object req=Read(args[5],"ExecutionRequest");
                try{
                    var av=new List<string>((IList<string>)Read(req,"PixelGrainEncodeArguments"));
                    string graph=av[av.IndexOf("-filter_complex")+1];
                    HdrRequire(graph.StartsWith("[0:v:0]"+signal)&&graph.Contains("format=p010le")&&
                        av[av.LastIndexOf("-color_range")+1]==range&&av[av.LastIndexOf("-color_trc")+1]==trc,"R02k consumer and VUI: "+graph);
                    object stage=null;foreach(object st in (IEnumerable)Read(req,"DirectStages"))if(!String.IsNullOrEmpty((string)Read(st,"PipeProducerArguments")))stage=st;
                    HdrRequire(stage!=null,"R02k producer missing");
                    var tok=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{Read(stage,"PipeProducerArguments")});
                    HdrRequire(tok.Contains("hdr_source_depth=12")&&tok.Contains("hdr_source_range="+range)&&tok.Contains("hdr_source_transfer="+trc)&&tok.Contains("hdr_backend="+backend),"R02k actual producer contract");
                    Set(m,"PixelFormat","yuv420p10le");
                    object[] p10={m,normalized,null,"",""};
                    HdrRequire((bool)Static("SharedInterpolationBypassCore","TryResolve",5).Invoke(null,p10)&&!((IDictionary<string,string>)p10[2]).ContainsKey("FG_SVP_HDR_SOURCE_DEPTH"),"R02k stale P12 state reset");
                    Set(m,"PixelFormat","yuv420p12le");
                }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
            }
        }finally{Directory.Delete(root,true);}
        Console.WriteLine("PASS RL-R02k P12 HDR source, actual OpenSVPFlow producer, Main10 consumer, guards (no GPU)");
    }
    static void Sdr601PreviewContract(){
        object m=New("MediaProbeInfo");
        Set(m,"HasVideo",true);Set(m,"Width",720);Set(m,"Height",576);
        Set(m,"FieldOrder","tt");Set(m,"PixelFormat","yuv420p");
        var can=Static("MainForm","CanSdr601OrDefaultPreview",1);
        var apply=Static("MainForm","ApplySdr601OrDefaultPreview",5);
        var seek=Static("MainForm","AddPicturePreviewArguments",3);
        foreach(string[] tags in new[]{
            new[]{"bt470bg","bt470bg","bt470bg","bt470bg","bt470bg","bt470bg"},
            new[]{"bt470bg","bt470m","bt470m","bt470bg","bt470m","bt470m"},
            new[]{"smpte170m","bt470m","bt470m","smpte170m","bt470m","bt470m"},
            new[]{"smpte170m","smpte170m","smpte170m","smpte170m","smpte170m","smpte170m"},
            new[]{"bt470bg","unknown","unspecified","bt470bg","bt709","bt709"},
            new[]{"unknown","","unspecified","bt709","bt709","bt709"},
            new[]{"bt709","smpte170m","bt709","bt709","smpte170m","bt709"}}){
            Set(m,"ColorSpace",tags[0]);Set(m,"ColorPrimaries",tags[1]);Set(m,"ColorTransfer",tags[2]);
            foreach(string range in new[]{"pc","tv","unknown"}){
                Set(m,"ColorRange",range);
                HdrRequire((bool)can.Invoke(null,new[]{m}),"R02l valid SDR signal");
                foreach(string parity in new[]{"","tff","bff"}){
                    string levels=range=="pc"?"full":"limited";
                    var initial=new List<string>{"-i","input.mpg","-vf","old","-f","rawvideo","frame.yuv"};
                    string filter=(string)apply.Invoke(null,new object[]{initial,m,720,576,parity});
                    var child=new List<string>();seek.Invoke(null,new object[]{child,filter,""});
                    HdrRequire(initial[initial.IndexOf("-vf")+1]==filter && child.Count==2 && child[0]=="--picture-filter"&&child[1]==filter &&
                        filter.StartsWith("setparams=range="+levels+":color_primaries="+tags[4]+":color_trc="+tags[5]+":colorspace="+tags[3]+",") &&
                        filter.Contains(":rangein="+levels+":range=limited:matrixin="+tags[3]+":matrix=709:primariesin="+tags[4]+":primaries=709:transferin="+tags[5]+":transfer=709") &&
                        filter.EndsWith(",format=yuv420p10le,setparams=range=tv:color_primaries=bt709:color_trc=bt709:colorspace=bt709") &&
                        filter.Contains("bwdif=")==(parity.Length>0),"R02l actual source signal, conversion and same seek");
                }
            }
        }
        Set(m,"ColorRange","tv");Set(m,"ColorSpace","bt709");Set(m,"ColorPrimaries","bt709");Set(m,"ColorTransfer","bt709");
        HdrRequire(!(bool)can.Invoke(null,new[]{m}),"R02l existing fully tagged TV 709 unchanged");
        Set(m,"ColorSpace","bt470bg");
        foreach(string pix in new[]{"yuv420p","yuv420p10le","yuv420p12le","yuv422p","yuv422p10le","yuv422p12le",
            "yuv444p","yuv444p10le","yuv444p12le","nv12","p010le","yuyv422"}){
            Set(m,"PixelFormat",pix);HdrRequire((bool)can.Invoke(null,new[]{m}),"R02l actual convertible format "+pix);
        }
        Set(m,"PixelFormat","yuvj420p");HdrRequire(!(bool)can.Invoke(null,new[]{m}),"R02l contradictory TV yuvj");
        Set(m,"ColorRange","unknown");HdrRequire((bool)can.Invoke(null,new[]{m}),"R02l yuvj inferred PC");
        var legacy=new List<string>{"-vf","old"};
        HdrRequire(((string)apply.Invoke(null,new object[]{legacy,m,720,576,""})).Contains("rangein=full"),"R02l yuvj actual full conversion");
        Set(m,"PixelFormat","yuv420p");Set(m,"ColorSpace","bt2020nc");
        HdrRequire(!(bool)can.Invoke(null,new[]{m}),"R02l unsupported matrix not relabelled");
        Set(m,"ColorSpace","bt470bg");Set(m,"ColorTransfer","smpte2084");
        HdrRequire(!(bool)can.Invoke(null,new[]{m}),"R02l HDR not relabelled");
        Console.WriteLine("PASS RL-R02l BT.601/unknown SDR preview real conversion, initial/seek, defaults and guards (no GPU)");
    }
    static void PcSdrPreviewContract(){
        object m=New("MediaProbeInfo");
        Set(m,"HasVideo",true);Set(m,"Width",1920);Set(m,"Height",1080);
        Set(m,"ColorSpace","bt709");Set(m,"ColorTransfer","bt709");Set(m,"ColorPrimaries","bt709");
        Set(m,"FieldOrder","progressive");Set(m,"ColorRange","pc");
        var can=Static("MainForm","CanPcSdrPreview",1);
        var apply=Static("MainForm","ApplyPcSdrPreview",5);
        var seek=Static("MainForm","AddPicturePreviewArguments",3);
        foreach(string pix in new[]{"yuv420p","yuvj420p","yuv420p10le"}){
            Set(m,"PixelFormat",pix);
            HdrRequire((bool)can.Invoke(null,new[]{m}),"R02j PC SDR admission "+pix);
            foreach(string parity in new[]{"","tff"}){
                var initial=new List<string>{"-i","input.mp4","-vf","old","-f","rawvideo","frame.yuv"};
                string filter=(string)apply.Invoke(null,new object[]{initial,m,1920,1080,parity});
                var child=new List<string>();seek.Invoke(null,new object[]{child,filter,""});
                HdrRequire(initial[initial.IndexOf("-vf")+1]==filter&&child.Count==2&&
                    child[0]=="--picture-filter"&&child[1]==filter&&
                    filter.StartsWith("setparams=range=full:")&&
                    filter.Contains("zscale=w=1920:h=1080:filter=bicubic:rangein=full:range=limited:matrixin=709:matrix=709,format=yuv420p10le,setparams=range=tv:")&&
                    filter.Contains("bwdif=")==(parity.Length>0),"R02j initial and seek range contract");
            }
        }
        Set(m,"ColorRange","tv");HdrRequire(!(bool)can.Invoke(null,new[]{m}),"R02j TV route unchanged");
        Set(m,"ColorRange","pc");Set(m,"ColorSpace","smpte170m");HdrRequire(!(bool)can.Invoke(null,new[]{m}),"R02j BT.601 guard");
        Set(m,"ColorSpace","bt709");Set(m,"PixelFormat","yuv420p12le");HdrRequire(!(bool)can.Invoke(null,new[]{m}),"R02j 12-bit guard");
        Set(m,"PixelFormat","yuv420p");Set(m,"ColorTransfer","smpte2084");HdrRequire(!(bool)can.Invoke(null,new[]{m}),"R02j HDR guard");
        Set(m,"ColorTransfer","unknown");Set(m,"ColorPrimaries","unknown");Set(m,"ColorSpace","unknown");
        HdrRequire((bool)can.Invoke(null,new[]{m}),"R02j missing SDR tag interpretation");
        Set(m,"ColorRange","unknown");Set(m,"PixelFormat","yuvj420p");
        HdrRequire((bool)can.Invoke(null,new[]{m}),"R02j legacy yuvj full range");
        Console.WriteLine("PASS RL-R02j PC SDR preview initial/seek actual conversion and guards (no GPU)");
    }
    static void BorderSdrAiRangeContract(string exe){
        string root=Path.Combine(Path.GetTempPath(),"FGS_R02i & ( ) ^ % ! "+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string old=Environment.GetEnvironmentVariable("FGS_S4_GPU_BORDER"),oldFfmpeg=Environment.GetEnvironmentVariable("FGS_S4_GPU_FFMPEG");
        try{
            Environment.SetEnvironmentVariable("FGS_S4_GPU_BORDER","1");
            Environment.SetEnvironmentVariable("FGS_S4_GPU_FFMPEG",null);
            string asset=Path.Combine("Utils","_FilmBorders","cinema35_dark_1920x1080.png");
            Directory.CreateDirectory(Path.Combine(root,"Utils","_FilmBorders"));
            File.Copy(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(exe)),asset),Path.Combine(root,asset));
            using(var f=File.Create(Path.Combine(root,"Utils","_FilmBorders","cinema35_dark_1920x1080_rgba.raw")))f.SetLength(1920L*1080*4);
            File.WriteAllText(Path.Combine(root,"FilmGrain_Config.ini"),"FFMPEG_DIR="+root);
            string input=Path.Combine(root,"input.mp4");
            File.WriteAllText(input,"contract only");File.WriteAllText(Path.Combine(root,"ffmpeg.exe"),"contract only");File.WriteAllText(Path.Combine(root,"ffprobe.exe"),"contract only");
            object m=New("MediaProbeInfo"),caps=New("HardwareCapabilitySnapshot");
            Set(m,"HasVideo",true);Set(m,"Width",1920);Set(m,"Height",1080);Set(m,"AvgFrameRate","24/1");Set(m,"Duration","8");
            Set(m,"PixelFormat","yuv420p");Set(m,"FieldOrder","progressive");Set(m,"SampleAspectRatio","1:1");
            Set(m,"ColorPrimaries","bt709");Set(m,"ColorSpace","bt709");Set(m,"ColorTransfer","bt709");
            Set(caps,"Ready",true);Set(caps,"HevcAvailable",true);Set(caps,"GpuName","NVIDIA GeForce RTX 4080");
            var state=new Dictionary<string,string>{{"FG_MODE","HEVC"},{"FG_GRAIN_ENABLED","0"},{"FG_GRAIN_ENGINE","PROCEDURAL"},
                {"FG_SPEED","FAST"},{"FG_CONTAINER","MKV"},{"FG_FPS_MODE","SOURCE"},{"FG_HEVC_SPATIAL_AQ","8"},
                {"FG_BITRATE","20000"},{"FG_BITRATE_MODE","MANUAL"},{"FG_DEINTERLACE","OFF"},{"FG_HDR_POLICY","AUTO"},
                {"FG_RESIZE_MODE","OFF"},{"FG_AUDIO_MODE","COPY"},{"FG_FILM_BORDER_EXPAND_PX","0"},{"FG_FILM_BORDER_MODE","DARK_WEAVE"},
                {"FG_SVP_INTERPOLATE","1"},{"FG_INTERPOLATION_ENGINE","NVENC_AI"},{"FG_INTERPOLATION_TARGET_FPS","48/1"},
                {"FG_NVENC_DIR",root},{"FG_NVENC_GPU_NAME","NVIDIA GeForce RTX 4080"},{"FG_NVENC_DEVICES","DeviceId #0: NVIDIA GeForce RTX 4080 (PCI Bus ID: 01:00.0)"},
                {"FG_NVENC_SOURCE_FPS","24/1"},{"FG_NVENC_VFG_HDR10","0"}};
            foreach(string range in new[]{"tv","pc"}){
                Set(m,"ColorRange",range);bool pc=range=="pc";
                object[] args={root,input,m,state,caps,null,""};
                HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,args),"R02i prepare "+range+": "+args[6]);
                object req=Read(args[5],"ExecutionRequest");
                try{
                    var av=new List<string>((IList<string>)Read(req,"PixelGrainEncodeArguments"));
                    string graph=av[av.IndexOf("-filter_complex")+1];
                    string levels=pc?"full":"limited";
                    HdrRequire(graph.Contains("format=p010le,setparams=range=limited:color_primaries=bt709")&&
                        graph.Contains(":color_trc=bt709:range="+levels)&&
                        graph.Contains("hwupload=derive_device=cuda,setparams=range="+levels+":color_primaries=bt709")&&
                        av[av.LastIndexOf("-color_range")+1]==range,"R02i consumer and VUI: "+graph);
                    object stage=null;foreach(object st in (IEnumerable)Read(req,"DirectStages"))if(!String.IsNullOrEmpty((string)Read(st,"PipeProducerArguments")))stage=st;
                    HdrRequire(stage!=null,"R02i producer missing");
                    var tok=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{Read(stage,"PipeProducerArguments")});
                    CheckR21AiProducerArguments(tok,range);
                    HdrRequire(tok.Contains("--vpp-colorspace")==pc,"R02i TV regression");
                    if(pc){
                        int c=tok.IndexOf("--vpp-colorspace");
                        HdrRequire(c<tok.IndexOf("--vpp-nvvfx-framegen")&&tok[c+1]=="range=full:limited"&&
                            tok[tok.IndexOf("--colorrange")+1]=="limited"&&tok[tok.IndexOf("--output-depth")+1]=="8"&&
                            graph.Contains("scale=in_range=limited:out_range=limited,format=p010le"),"R02i normalize before AI and format conversion");
                        ((Delegate)Read(stage,"PreparedObserver")).DynamicInvoke();
                        HdrRequire(((string)Read(stage,"DirectArguments")).Contains("setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709,"),"R02i raw NUT signal");
                    }
                }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
            }
            // R12b TV AI Expand uses the actual existing producer, its NUT clock and no PC relabel.
            Set(m,"ColorRange","tv");state["FG_FILM_BORDER_EXPAND_PX"]="48";
            object[] aiExpand={root,input,m,state,caps,null,""};
            HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,aiExpand),"R12b AI Expand prepare: "+aiExpand[6]);
            object aiReq=Read(aiExpand[5],"ExecutionRequest");
            try{
                var av=new List<string>((IList<string>)Read(aiReq,"PixelGrainEncodeArguments"));
                CheckR12Graph(av,"r12-ai");
                object stage=null;foreach(object st in (IEnumerable)Read(aiReq,"DirectStages"))if(!String.IsNullOrEmpty((string)Read(st,"PipeProducerArguments")))stage=st;
                HdrRequire(stage!=null&&Read(stage,"BeforeRunPreparation")!=null,"R12b AI producer and timeline adapter");
                var tok=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{Read(stage,"PipeProducerArguments")});
                HdrRequire(tok.Contains("--vpp-nvvfx-framegen")&&!tok.Contains("--vpp-colorspace")&&tok[tok.IndexOf("--output-format")+1]=="nut","R12b TV AI producer");
                ((Delegate)Read(stage,"PreparedObserver")).DynamicInvoke();
                var actual=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{Read(stage,"DirectArguments")});
                HdrRequire(actual[actual.IndexOf("-f")+1]=="nut"&&actual[actual.IndexOf("-filter_complex")+1].StartsWith("[0:v:0]setpts=PTS-STARTPTS,"),"R12b actual NUT consumer clock");
                CheckR12Graph(actual,"r12-ai");
            }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{aiReq});}
            // AI producer + Plate uses the same GPU compositor and source clock as R17.
            string aiPlate=Path.Combine(root,"r20_plate.mov");File.WriteAllText(aiPlate,"contract only");
            state["FG_GRAIN_ENABLED"]="1";state["FG_GRAIN_ENGINE"]="NATIVE";state["FG_HEVC_GRAIN_PATH"]=aiPlate;
            Set(caps,"VulkanP010CudaHevcAvailable",true);
            foreach(string tag in new[]{"bt709","unknown","unspecified"}){
                Set(m,"ColorSpace",tag);Set(m,"ColorPrimaries",tag);Set(m,"ColorTransfer",tag);
                object[] plan={root,input,m,state,caps,null,""};
                HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,plan),"AI Plate Expand plan: "+plan[6]);
                object request=Read(plan[5],"ExecutionRequest");
                try{
                    var a=new List<string>((IList<string>)Read(request,"PixelGrainEncodeArguments"));
                    string graph=a[a.IndexOf("-filter_complex")+1];
                    HdrRequire(graph.Contains("[2:v:0]fps=")&&graph.Contains("[3:v:0]trim=end_frame=1")&&
                        graph.Contains("[basevk][grainvk]blend_vulkan=")&&graph.Contains(",hwupload,split=2[basevk][fgsclock]")&&
                        graph.Contains("hwupload=derive_device=cuda")&&a.Contains("1:a?")&&
                        a[a.IndexOf("-enc_time_base:v")+1]=="filter","AI Plate Expand production graph");
                    object stage=null;foreach(object x in (IEnumerable)Read(request,"DirectStages"))if(!String.IsNullOrEmpty((string)Read(x,"PipeProducerArguments")))stage=x;
                    HdrRequire(stage!=null&&((string)Read(stage,"PipeProducerArguments")).Contains("--vpp-nvvfx-framegen")&&Read(stage,"BeforeRunPreparation")!=null,"AI producer binding");
                    ((Delegate)Read(stage,"PreparedObserver")).DynamicInvoke();
                    var actual=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{Read(stage,"DirectArguments")});
                    HdrRequire(actual[actual.IndexOf("-f")+1]=="nut"&&actual[actual.IndexOf("-filter_complex")+1].StartsWith("[0:v:0]setpts=PTS-STARTPTS,"),"AI NUT binding");
                }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{request});}
            }
            state["FG_FILM_BORDER_MODE"]="CLASSIC_STATIC";
            Set(m,"ColorSpace","unknown");Set(m,"ColorPrimaries","unknown");Set(m,"ColorTransfer","unknown");
            object[] staticPlan={root,input,m,state,caps,null,""};
            HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,staticPlan),"AI static untagged plan: "+staticPlan[6]);
            object staticReq=Read(staticPlan[5],"ExecutionRequest");
            try{
                Environment.SetEnvironmentVariable("FGS_R20_STATIC","1");
                CheckR17Graph((IList<string>)Read(staticReq,"PixelGrainEncodeArguments"),"r20-ai-plate");
                HdrRequire(R17NameMatches("input_HEVC_NVAI48_FG_TEST_STR80_FILMCLASSIC35S_EXPNAT.mkv","r20-ai-plate"),"AI static name");
                object stage=null;foreach(object x in (IEnumerable)Read(staticReq,"DirectStages"))if(!String.IsNullOrEmpty((string)Read(x,"PipeProducerArguments")))stage=x;
                HdrRequire(stage!=null,"AI static producer");
                ((Delegate)Read(stage,"PreparedObserver")).DynamicInvoke();
                var staticActual=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{Read(stage,"DirectArguments")});
                CheckR17Graph(staticActual,"r20-ai-plate");
                R17ObservePlate(staticActual,"r20-ai-plate");
                string observed=staticActual[staticActual.IndexOf("-filter_complex")+1];
                HdrRequire(observed.Contains(",showinfo@r12in=checksum=0,hwupload[basevk]")&&observed.IndexOf("showinfo@r12in",StringComparison.Ordinal)==observed.LastIndexOf("showinfo@r12in",StringComparison.Ordinal),"AI static actual graph observation");
            }finally{Environment.SetEnvironmentVariable("FGS_R20_STATIC",null);Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{staticReq});}
            state["FG_FILM_BORDER_MODE"]="CLASSIC_WEAVE";
            Set(m,"ColorSpace","bt709");Set(m,"ColorPrimaries","bt709");Set(m,"ColorTransfer","bt709");
            state["FG_GRAIN_ENABLED"]="0";state["FG_GRAIN_ENGINE"]="PROCEDURAL";
            Set(m,"ColorRange","pc");object[] aiPc={root,input,m,state,caps,null,""};
            HdrRequire(!(bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,aiPc),"R12b AI PC Expand guard");
            state["FG_FILM_BORDER_EXPAND_PX"]="0";
            var eligible=Static("NvencInterpolationCore","SdrPcBorderEligible",2);
            Set(m,"ColorSpace","smpte170m");HdrRequire(!(bool)eligible.Invoke(null,new object[]{m,state}),"R02i BT.601 guard");
            Set(m,"ColorSpace","bt709");Set(m,"PixelFormat","yuv420p10le");HdrRequire(!(bool)eligible.Invoke(null,new object[]{m,state}),"R02i 10-bit guard");
            Set(m,"PixelFormat","yuv420p");state["FG_GRAIN_ENABLED"]="1";HdrRequire(!(bool)eligible.Invoke(null,new object[]{m,state}),"R02i grain guard");
            state["FG_GRAIN_ENABLED"]="0";state["FG_INTERPOLATION_ENGINE"]="SVP";HdrRequire(!(bool)eligible.Invoke(null,new object[]{m,state}),"R02i SVP guard");
            state["FG_INTERPOLATION_ENGINE"]="NVENC_AI";Environment.SetEnvironmentVariable("FGS_S4_GPU_BORDER","0");
            object[] disabled={root,input,m,state,caps,null,""};
            HdrRequire(!(bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,disabled)&&((string)disabled[6]).Contains("requires S4 Vulkan/CUDA"),"R02i no CPU fallback");
        }finally{
            Environment.SetEnvironmentVariable("FGS_S4_GPU_BORDER",old);Environment.SetEnvironmentVariable("FGS_S4_GPU_FFMPEG",oldFfmpeg);Directory.Delete(root,true);
        }
        Console.WriteLine("PASS RL-R02i PC SDR AI normalization, TV regression, real S4 graph and guards (no GPU)");
    }
    static void VfgRangeContract(){
        var state=new Dictionary<string,string>{{"FG_MODE","HEVC"},{"FG_HDR_POLICY","PRESERVE"},{"FG_GRAIN_ENABLED","0"},
            {"FG_SVP_INTERPOLATE","1"},{"FG_INTERPOLATION_ENGINE","NVENC_AI"},{"FG_NVENC_DIR","C:\\NVEnc & ( )"},
            {"FG_NVENC_GPU_NAME","NVIDIA GeForce RTX 4080"},{"FG_NVENC_DEVICES","DeviceId #0: NVIDIA GeForce RTX 4080 (PCI Bus ID: 01:00.0)"},
            {"FG_NVENC_SOURCE_FPS","24/1"},{"FG_NVENC_VFG_HDR10","1"}};
        foreach(string range in new[]{"tv","pc"})foreach(string trc in new[]{"smpte2084","arib-std-b67"}){
            state["FG_NVENC_VFG_RANGE"]=range;state["FG_NVENC_VFG_TRANSFER"]=trc;
            string signal="setparams=range="+(range=="pc"?"full":"limited")+":color_primaries=bt2020:color_trc="+trc+":colorspace=bt2020nc";
            object stage=New("BridgeExecutionStage");
            Set(stage,"DirectArguments","-f yuv4mpegpipe -i pipe:0 -filter_complex [0:v:0]null[vout]");
            Static("NvencInterpolationCore","AttachProducer",4).Invoke(null,new object[]{stage,"C:\\input & ( ).mkv",state,"48/1"});
            string producer=(string)Read(stage,"PipeProducerArguments");
            var tokens=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{producer});
            HdrRequire(tokens[tokens.IndexOf("--colorrange")+1]==(range=="pc"?"full":"limited")&&
                tokens[tokens.IndexOf("--output-depth")+1]=="10"&&tokens[tokens.IndexOf("--output-format")+1]=="nut","R02f VFG producer output: "+producer);
            ((Delegate)Read(stage,"PreparedObserver")).DynamicInvoke();
            string consumer=(string)Read(stage,"DirectArguments");
            HdrRequire(consumer.Contains("-f nut")&&consumer.Contains("[0:v:0]setpts=PTS-STARTPTS,"+signal+","),"R02f VFG pipe input");
            object intermediate=Static("SharedSvpCore","CreateVideoPreprocess",11).Invoke(null,
                new object[]{"C:\\FGS","ffmpeg.exe","ffprobe.exe","input.mkv","cache.mkv","C:\\FGS","48/1",state,8.0,1,2});
            string args=(string)Read(intermediate,"DirectArguments");
            var intermediateTokens=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{args});
            HdrRequire(intermediateTokens[intermediateTokens.IndexOf("-vf")+1]==signal&&
                intermediateTokens[intermediateTokens.IndexOf("-color_range")+1]==range&&
                intermediateTokens[intermediateTokens.IndexOf("-pix_fmt")+1]=="yuv420p10le","R02f VFG FFV1 signal: "+args);
        }
        Console.WriteLine("PASS RL-R02f NVEncC 10-bit range propagation (no GPU)");
    }
    // The DVD retry already has a verified complete 30-second lossless remux.
    // A resource budget, not a production input qualification.
    static bool RuntimeSampleDurationAllowed(string route,double seconds){
        return !double.IsNaN(seconds)&&!double.IsInfinity(seconds)&&seconds>0&&
            ((route==HdrSvpPlateExpandRoute||route=="r20-ai-plate"||R23HdrAi(route)||route==HdrSdrAiRoute||route==HdrSdrAiLutRoute||route==HdrSdrAiGpuLutRoute||route==HdrSdrAiGpuPlateRoute||route==HdrSdrAiGpuExpandRoute||route.StartsWith("r28-",StringComparison.Ordinal))||seconds<=((route=="r14-pal-bob"||route.StartsWith("r18-av1-plate",StringComparison.Ordinal))?60.0:12.0));
    }
    static bool R22HlgOverlay(string route){return route=="hdr-hlg-pc-overlay"||route=="hdr-hlg-tv-overlay";}
    static bool R21HdrOverlay(string route){return route=="hdr-pc-overlay"||route=="hdr-tv-overlay"||R22HlgOverlay(route);}
    static bool R21AiOverlay(string route){return route=="r21-ai-pc-overlay"||route=="r21-ai-tv-overlay";}
    static bool UsesR01HdrConvertObserver(string route)
    { return route=="hdr-direct"||route=="hdr-existing"||R21HdrOverlay(route); }

    // Use the actual production CUBE parser; no duplicate parser in PowerShell.
    public static bool R28CanonicalLut(string exe,string path){
        asm=Assembly.LoadFrom(exe);
        object[] args={path,75,""};
        return (bool)Static("G04cLutCore","TryCanonicalCube",3).Invoke(null,args);
    }
    static void ConfigureR28Snapshot(object snapshot,string route){
        bool hdr=route.StartsWith("r28-pq-")||route.StartsWith("r28-hlg-");
        bool expand=route.Contains("-expand"),overlay=route.Contains("-overlay");
        Set(snapshot,"Mode","AV1");Set(snapshot,"Av1",true);
        bool digital=route.EndsWith("-digital",StringComparison.Ordinal);
        Set(snapshot,"GrainEnabled",route.EndsWith("-native")||digital);Set(snapshot,"GrainMode",digital?3:0);
        if(digital)Set(snapshot,"ProceduralStrength",75);
        Set(snapshot,"FilmBorderMode",overlay||expand?"CLASSIC_WEAVE":"OFF");
        Set(snapshot,"FilmBorderExpandPx",expand?Convert.ToString(T("FilmBorderExpandCanvasCore").GetField("DefaultThickness",BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public).GetRawConstantValue(),CultureInfo.InvariantCulture):"0");
        Set(snapshot,"Container",expand?"MP4":"MKV");Set(snapshot,"NvencRateControl","VBR");
        // Q6F8 L3: the VP9 SDR source has Opus audio. MP4 SMART retains
        // compatible tracks and converts Opus to AAC via the production policy.
        if(route=="r28-sdr-lut-expand-native")Set(snapshot,"AudioMode","SMART");
        Set(snapshot,"HdrPolicy",hdr&&!route.Contains("-preserve-lut")?"SDR":"PRESERVE");Set(snapshot,"TonemapAlgo","spline");
        Set(snapshot,"SvpInterpolate",route.Contains("-ai-"));
        Set(snapshot,"InterpolationEngine",route.Contains("-ai-")?"NVENC_AI":"SVP");
        Set(snapshot,"InterpolationTargetFps","2x");
    }
    static void ConfigureR28State(IDictionary<string,string> state,string route,string nvencDir){
        state["FG_LUT_PROCESSING_MODE"]="GPU";
        if(route.Contains("-resize")){state["FG_RESIZE_MODE"]="720";state["FG_RESIZE_ALGORITHM"]="LANCZOS";}
        if(route.Contains("-ai-")){
            state["FG_NVENC_DIR"]=nvencDir??"";
            state["FG_NVENC_VFG_HDR10"]="0";
        }
    }
    static void LogR28Admission(object media,object caps,IDictionary<string,string> state,string lut){
        Console.WriteLine("[RL R28] LUT="+lut);
        foreach(string k in new[]{"Width","Height","AvgFrameRate","Duration","PixelFormat","FieldOrder","ColorRange","ColorSpace","ColorPrimaries","ColorTransfer","SampleAspectRatio"})
            Console.WriteLine("[RL R28] media "+k+"="+Read(media,k));
        foreach(var kv in state)if(kv.Key.StartsWith("FG_")&&!kv.Key.Contains("PROXY")&&!kv.Key.Contains("TOKEN")&&!kv.Key.Contains("PASSWORD"))
            Console.WriteLine("[RL R28] state "+kv.Key+"="+kv.Value);
        Console.WriteLine("[RL R28] normalized LUT admission="+Static("NativeAv1Core","NormalizedLutRejection",3).Invoke(null,new object[]{media,caps,state}));
    }

    static void R28Av1LutContract(){
        string root=Path.Combine(Path.GetTempPath(),"FGS R28 & ( ) ^ % ! "+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try{
            string input=Path.Combine(root,"input.mp4"),lut=Path.Combine(root,"identity.cube");
            File.WriteAllText(input,"contract only");
            File.WriteAllText(lut,"LUT_3D_SIZE 2\n0 0 0\n1 0 0\n0 1 0\n1 1 0\n0 0 1\n1 0 1\n0 1 1\n1 1 1\n");
            File.WriteAllText(Path.Combine(root,"FilmGrain_Config.ini"),"FFMPEG_DIR="+root+"\r\nGRAV1SYNTH="+Path.Combine(root,"grav1synth.exe")+"\r\n");
            File.WriteAllText(Path.Combine(root,"ffprobe.exe"),"contract only");
            File.WriteAllText(Path.Combine(root,"grav1synth.exe"),"contract only");
            using(var provider=new Microsoft.CSharp.CSharpCodeProvider()){
                var cp=new System.CodeDom.Compiler.CompilerParameters();
                cp.GenerateExecutable=true;cp.GenerateInMemory=false;cp.OutputAssembly=Path.Combine(root,"ffmpeg.exe");
                var result=provider.CompileAssemblyFromSource(cp,"using System; public static class FakeFfmpeg { public static int Main(string[] a) { int v=Array.IndexOf(a,\"-vf\"); if(v<0||v+1>=a.Length||Array.IndexOf(a,\"lavfi\")<0||Array.IndexOf(a,\"null\")<0)return 1; return a[v+1].StartsWith(\"format=gbrp16le,lut3d=file=\")||a[v+1].Contains(\"libplacebo=w=128:h=128\")?0:1; } }");
                HdrRequire(!result.Errors.HasErrors,"R28 isolated plan-only FFmpeg fixture compile");
            }
            object m=New("MediaProbeInfo"),caps=New("HardwareCapabilitySnapshot");
            Set(m,"HasVideo",true);Set(m,"Width",1920);Set(m,"Height",1080);Set(m,"AvgFrameRate","24000/1001");Set(m,"Duration","8");Set(m,"SampleAspectRatio","1:1");Set(m,"FieldOrder","");
            Set(caps,"Ready",true);Set(caps,"Av1Available",true);Set(caps,"VulkanP010CudaHevcAvailable",true);Set(caps,"GpuName","NVIDIA GeForce RTX 4080");
            var s=new Dictionary<string,string>{{"FG_MODE","AV1"},{"FG_GRAIN_ENABLED","0"},{"FG_GRAIN_ENGINE","NATIVE"},{"FG_AV1_GRAIN_MODE","PRESET"},{"FG_SPEED","FAST"},{"FG_CONTAINER","MKV"},{"FG_FPS_MODE","SOURCE"},{"FG_HEVC_SPATIAL_AQ","8"},{"FG_BITRATE","20000"},{"FG_BITRATE_MODE","MANUAL"},{"FG_DEINTERLACE","OFF"},{"FG_HDR_POLICY","PRESERVE"},{"FG_RESIZE_MODE","OFF"},{"FG_AUDIO_MODE","COPY"},{"FG_LUT_PATH",lut},{"FG_LUT_STRENGTH","75"},{"FG_LUT_PROCESSING_MODE","GPU"}};
            foreach(string route in new[]{"tv","pc","unknown","overlay","expand","pc-expand","native","resize","cpu","no-interop"}){
                bool full=route.StartsWith("pc"),unknown=route=="unknown",overlay=route=="overlay",expand=route.EndsWith("expand"),native=route=="native";
                Set(m,"ColorRange",unknown?"unknown":full?"pc":"tv");
                foreach(string tag in new[]{"ColorSpace","ColorPrimaries","ColorTransfer"})Set(m,tag,unknown?"unknown":"bt709");
                Set(m,"PixelFormat",full?"yuv420p10le":"yuv420p");
                Set(caps,"VulkanP010CudaHevcAvailable",route!="no-interop");
                s["FG_LUT_PROCESSING_MODE"]=route=="cpu"?"CPU":"GPU";
                s["FG_FILM_BORDER_MODE"]=overlay||expand?"CLASSIC_WEAVE":"OFF";
                s["FG_FILM_BORDER_EXPAND_PX"]=expand?"48":"0";
                s["FG_GRAIN_ENABLED"]=native?"1":"0";
                s["FG_RESIZE_MODE"]=route=="resize"?"720":"OFF";
                object[] p={root,input,m,s,caps,null,""};
                HdrRequire((bool)Static("NativeAv1Core","TryPrepare",7).Invoke(null,p),"R28 "+route+" prepare: "+p[6]);
                object req=Read(p[5],"ExecutionRequest");
                try{
                    var av=(IList<string>)Read(req,"PixelGrainEncodeArguments");
                    string graph=av[av.IndexOf("-filter_complex")+1];
                    string name=Path.GetFileName(((IList<string>)Read(req,"OutputFiles"))[0]);
                    bool gpu=route!="cpu"&&route!="no-interop";
                    HdrRequire(av.Contains("av1_nvenc")&&av.Contains("ivf"),"R28 AV1 IVF boundary");
                    HdrRequire(graph.Contains("lut_type=normalized")==gpu&&graph.Contains("hwupload=derive_device=cuda")==gpu&&av.Contains("-pix_fmt")!=gpu,"R28 actual LUT transport "+route+": "+graph);
                    HdrRequire(name.Contains("_75_G")==gpu,"R28 actual LUT naming "+name);
                    if(gpu){
                        HdrRequire(graph.Contains(full?"range=full":"range=limited")&&av[av.IndexOf("-color_range")+1]==(full?"pc":"tv"),"R28 signal "+route);
                        if(route!="resize")HdrRequire(!graph.Contains("hwdownload"),"R28 unexpected readback "+route);
                        if(overlay)HdrRequire(graph.Contains("[fgsfilm_clock_src]")&&graph.Contains("[fgsfilm_gpu_video]"),"R28 source-clocked overlay");
                        if(expand)HdrRequire(graph.Contains("[fgsfilm_gpu_video]")&&!graph.Contains("[fgs_expand_input]"),"R28 GPU expand");
                        if(route=="resize")HdrRequire(graph.IndexOf("libplacebo=w=",StringComparison.Ordinal)<graph.IndexOf("lut_type=normalized",StringComparison.Ordinal),"R28 resize before LUT");
                    }
                    HdrRequire(((IList)Read(req,"DirectStages")).Count==(native?3:2),"R28 IVF/grain/remux stage count "+route);
                }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
            }
            Set(caps,"VulkanP010CudaHevcAvailable",true);
            Set(m,"FieldOrder","progressive");
            foreach(string mode in new[]{"tv","unknown","pc","cpu"}){
                Set(m,"ColorRange",mode=="unknown"?"unknown":mode=="pc"?"pc":"tv");
                Set(m,"PixelFormat","yuv420p10le");
                foreach(string tag in new[]{"ColorSpace","ColorPrimaries","ColorTransfer"})Set(m,tag,"bt709");
                s["FG_GRAIN_ENABLED"]="1";s["FG_GRAIN_ENGINE"]="PROCEDURAL";s["FG_PROC_STRENGTH"]="75";
                s["FG_LUT_PROCESSING_MODE"]=mode=="cpu"?"CPU":"GPU";
                s["FG_RESIZE_MODE"]="OFF";s["FG_FILM_BORDER_MODE"]="OFF";s["FG_FILM_BORDER_EXPAND_PX"]="0";
                object[] dp={root,input,m,s,caps,null,""};
                HdrRequire((bool)Static("NativeAv1Core","TryPrepare",7).Invoke(null,dp),"D7M3 digital LUT plan "+mode+": "+dp[6]);
                object dr=Read(dp[5],"ExecutionRequest");
                try {
                    var av=(IList<string>)Read(dr,"PixelGrainEncodeArguments");
                    string g=av[av.IndexOf("-filter_complex")+1];
                    bool quant=mode=="tv"||mode=="unknown";
                    HdrRequire(g.Contains("upscaler=nearest:downscaler=nearest:skip_aa=1:disable_linear=1")==quant&&
                        g.Contains("custom_shader_path=__FGS_G05D_")&&g.Contains("hwupload=derive_device=cuda"),"D7M3 actual grain transport "+mode+": "+g);
                    if(quant)HdrRequire(!g.Contains("hwdownload")&&g.IndexOf("lut_type=normalized",StringComparison.Ordinal)<g.IndexOf("libplacebo=format=nv12:",StringComparison.Ordinal),"D7M3 no LUT readback "+mode);
                    else if(mode=="pc")HdrRequire(g.Contains("hwdownload,format=p010le,format=yuv420p,hwupload"),"D7M3 retains PC quantization");
                    else HdrRequire(g.Contains("lut3d="),"D7M3 retains explicit CPU LUT");
                    HdrRequire(((IList)Read(dr,"DirectStages")).Count==2,"D7M3 IVF/remux only");
                } finally {Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{dr});}
            }
            s["FG_GRAIN_ENGINE"]="NATIVE";s["FG_GRAIN_ENABLED"]="0";
            Set(m,"VideoCodec","hevc");Set(m,"FieldOrder","progressive");Set(m,"ColorPrimaries","bt2020");
            Set(m,"ColorSpace","bt2020nc");Set(m,"ColorTransfer","smpte2084");Set(m,"PixelFormat","yuv420p10le");
            s["FG_HDR_POLICY"]="PRESERVE";s["FG_FILM_BORDER_MODE"]="OFF";s["FG_FILM_BORDER_EXPAND_PX"]="0";
            s["FG_GRAIN_ENABLED"]="0";s["FG_RESIZE_MODE"]="OFF";
            foreach(string route in new[]{"pq-gpu","pq-explicit-cpu","pq-pc","pq-pc-resize","pq-resize","pq-overlay","pq-expand","hlg-gpu","hlg-pc","hlg-explicit-cpu","hlg-resize","hlg-overlay","hlg-expand"}) {
                bool hlg=route.StartsWith("hlg",StringComparison.Ordinal),resize=route.EndsWith("-resize"),overlay=route.EndsWith("-overlay"),expand=route.EndsWith("-expand");
                bool full=route.Contains("-pc");
                bool gpu=route.EndsWith("-gpu",StringComparison.Ordinal)||route.EndsWith("-pc",StringComparison.Ordinal)||(!full&&(resize||overlay||expand));
                Set(m,"ColorRange",full?"pc":"tv");
                Set(m,"ColorTransfer",hlg?"arib-std-b67":"smpte2084");
                s["FG_LUT_PROCESSING_MODE"]=route.EndsWith("-cpu",StringComparison.Ordinal)?"CPU":"GPU";
                s["FG_RESIZE_MODE"]=resize?"720":"OFF";
                s["FG_FILM_BORDER_MODE"]=overlay||expand?"CLASSIC_WEAVE":"OFF";
                s["FG_FILM_BORDER_EXPAND_PX"]=expand?"48":"0";
                HdrRequire((bool)Static("NativeAv1Core","NormalizedLutEncodePictureEligible",4).Invoke(null,new object[]{root,m,caps,s})==gpu,"HDR Encode hint "+route);
                HdrRequire(!(bool)Static("NativeAv1Core","NormalizedLutPictureEligible",4).Invoke(null,new object[]{root,m,caps,s}),"HDR display preview remains gated "+route);
                object[] hdrPlan={root,input,m,s,caps,null,""};
                HdrRequire((bool)Static("NativeAv1Core","TryPrepare",7).Invoke(null,hdrPlan),"HDR Preserve LUT plan "+route+": "+hdrPlan[6]);
                object hdrRequest=Read(hdrPlan[5],"ExecutionRequest");
                try {
                    var av=(IList<string>)Read(hdrRequest,"PixelGrainEncodeArguments");
                    string g=av[av.IndexOf("-filter_complex")+1];
                    HdrRequire(g.Contains("lut_type=normalized")==gpu&&g.Contains("lut3d=")!=gpu,"HDR Preserve GPU LUT scope "+route);
                    if(gpu) {
                        var stages=(IList)Read(hdrRequest,"DirectStages");
                        string transfer=hlg?"arib-std-b67":"smpte2084";
                        HdrRequire(stages.Count==2&&((string)Read(stages[1],"StageText")).Contains("source-proven HDR OBU")==!hlg,"HDR IVF and matching mux");
                        HdrRequire(g.Contains("colorspace=bt2020nc:range="+(full?"full":"limited")+":color_primaries=bt2020:color_trc="+transfer)&&
                            av[av.IndexOf("-color_range")+1]==(full?"pc":"tv")&&g.Contains("hwupload=derive_device=cuda")&&!g.Substring(g.IndexOf("lut_type=normalized",StringComparison.Ordinal)).Contains("hwdownload")&&!av.Contains("-pix_fmt")&&
                            av[av.IndexOf("-fps_mode:v")+1]==(hlg||resize?"cfr":"passthrough"),"HDR LUT keeps existing cadence and direct GPU signal");
                        if(resize)HdrRequire(g.IndexOf("libplacebo=w=",StringComparison.Ordinal)>=0&&g.IndexOf("libplacebo=w=",StringComparison.Ordinal)<g.IndexOf("lut_type=normalized",StringComparison.Ordinal),"HDR resize before LUT");
                        if(overlay)HdrRequire(g.Contains("[fgsfilm_clock_src]")&&g.Contains("[fgsfilm_gpu_video]"),"HDR LUT source-clocked Classic");
                        if(expand)HdrRequire(g.Contains("[fgsfilm_gpu_video]")&&!g.Contains("[fgs_expand_input]"),"HDR LUT GPU Expand");
                    }
                } finally {Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{hdrRequest});}
            }
            s["FG_FILM_BORDER_MODE"]="OFF";s["FG_FILM_BORDER_EXPAND_PX"]="0";
            Set(m,"VideoCodec","");Set(m,"FieldOrder","");
            // R28b uses the very same production planner and fixture. Test ordinary
            // merged conversion and the actual NVEncC producer binding separately.
            Set(caps,"VulkanP010CudaHevcAvailable",true);
            Set(m,"ColorSpace","bt2020nc");Set(m,"ColorPrimaries","bt2020");
            Set(m,"PixelFormat","yuv420p10le");
            s["FG_HDR_POLICY"]="SDR";s["FG_TONEMAP_ALGO"]="spline";s["FG_LUT_PROCESSING_MODE"]="GPU";
            s["FG_RESIZE_MODE"]="OFF";s["FG_GRAIN_ENABLED"]="0";
            s["FG_NVENC_DIR"]=root;s["FG_NVENC_GPU_NAME"]="NVIDIA GeForce RTX 4080";
            s["FG_NVENC_DEVICES"]="DeviceId #0: NVIDIA GeForce RTX 4080 (PCI Bus ID: 01:00.0)";
            s["FG_NVENC_SOURCE_FPS"]="24000/1001";s["FG_NVENC_VFG_HDR10"]="0";
            foreach(string transfer in new[]{"smpte2084","arib-std-b67"}){
                Set(m,"ColorTransfer",transfer);
                foreach(string range in new[]{"tv","pc"}){
                    Set(m,"ColorRange",range);
                    foreach(string route in new[]{"ordinary","overlay","expand","ai","ai-overlay","ai-overlay-native"}){
                        bool ai=route.StartsWith("ai"),overlay=route.Contains("overlay"),expand=route=="expand",native=route.EndsWith("-native");
                        s["FG_GRAIN_ENABLED"]=native?"1":"0";s["FG_SVP_INTERPOLATE"]=ai?"1":"0";
                        s["FG_INTERPOLATION_ENGINE"]=ai?"NVENC_AI":"";s["FG_INTERPOLATION_TARGET_FPS"]="2x";
                        s["FG_FILM_BORDER_MODE"]=overlay||expand?"CLASSIC_WEAVE":"OFF";s["FG_FILM_BORDER_EXPAND_PX"]=expand?"48":"0";
                        object[] p={root,input,m,s,caps,null,""};
                        HdrRequire((bool)Static("NativeAv1Core","TryPrepare",7).Invoke(null,p),"R28b "+transfer+" "+range+" "+route+": "+p[6]);
                        object req=Read(p[5],"ExecutionRequest");
                        try{
                            var av=(IList<string>)Read(req,"PixelGrainEncodeArguments");
                            string graph=av[av.IndexOf("-filter_complex")+1];
                            HdrRequire(av.Contains("av1_nvenc")&&av.Contains("ivf")&&graph.Contains("lut_type=normalized")&&
                                graph.Contains("hwupload=derive_device=cuda")&&!graph.Contains("hwdownload")&&!av.Contains("-pix_fmt")&&
                                av[av.IndexOf("-color_trc")+1]=="bt709"&&av[av.IndexOf("-color_range")+1]=="tv","R28b SDR GPU picture boundary "+route);
                            var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                            HdrRequire(stages.Count==(ai?3:2)+(native?1:0),"R28b AV1 stages "+route);
                            HdrRequire(((string)Read(stages[stages.Count-1],"StageText")).StartsWith("AV1 container remux"),"R28b original source mux");
                            if(ai){
                                var tone=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new[]{Read(stages[0],"DirectArguments")});
                                var prod=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new[]{Read(stages[1],"PipeProducerArguments")});
                                HdrRequire(tone[tone.Count-1]==prod[prod.IndexOf("-i")+1]&&prod.Contains("--vpp-nvvfx-framegen")&&
                                    prod[prod.IndexOf("--output-depth")+1]=="8"&&prod[prod.IndexOf("--output-format")+1]=="nut","R28b verified seekable SDR workfile and AI NUT");
                                ((Delegate)Read(stages[1],"PreparedObserver")).DynamicInvoke();
                                var actual=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new[]{Read(stages[1],"DirectArguments")});
                                HdrRequire(actual[actual.IndexOf("-f")+1]=="nut"&&actual[actual.IndexOf("-i")+1]=="pipe:0"&&!actual.Contains(input),"R28b actual AV1 NUT-only video encode");
                            }else{
                                var merged=(List<string>)Static("SharedHdrPreprocessCore","MergeEncodeArguments",7).Invoke(null,new object[]{av,new[]{"-vf","null"},true,0.0,0.0,"NVIDIA GeForce RTX 4080",true});
                                HdrRequire(merged[merged.IndexOf("-init_hw_device")+1].Contains("disable_multiplane=1"),"R28b merged AV1 device flags");
                            }
                            if(overlay)HdrRequire(graph.Contains("[fgsfilm_clock_src]")&&graph.Contains("[fgsfilm_gpu_video]"),"R28b picture PTS driven overlay");
                            if(native)HdrRequire(((string)Read(stages[stages.Count-2],"StageText")).Contains("AV1 Film Grain metadata"),"R28b post-encode metadata grain");
                        }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
                    }
                }
            }
            // Reproduce the actual runtime adapter state, including missing field order
            // and the same measured-source rates. A handwritten dictionary alone
            // cannot prove that the WinForms/CLI environment snapshot reaches R28.
            string nonIdentity=Path.Combine(root,"R28_reference.cube");
            File.WriteAllText(nonIdentity,"LUT_3D_SIZE 2\n0.04 0.02 0.03\n0.96 0.02 0.03\n0.04 0.96 0.03\n0.96 0.96 0.03\n0.04 0.02 0.93\n0.96 0.02 0.93\n0.04 0.96 0.93\n0.96 0.96 0.93\n");
            string invalid=Path.Combine(root,"unsupported.cube");
            File.WriteAllText(invalid,File.ReadAllText(nonIdentity).Replace("0.96 0.02 0.03","1.01 0.02 0.03"));
            object[] lutProbe={nonIdentity,75,""};
            HdrRequire((bool)Static("G04cLutCore","TryCanonicalCube",3).Invoke(null,lutProbe),"R28 non-identity reference LUT must qualify");
            lutProbe=new object[]{invalid,75,""};
            HdrRequire(!(bool)Static("G04cLutCore","TryCanonicalCube",3).Invoke(null,lutProbe),"R28 out-of-domain LUT must not qualify");
            foreach(string route in new[]{"r28-sdr-lut","r28-sdr-lut-overlay","r28-sdr-lut-resize","r28-sdr-lut-expand-native","r28-pq-lut","r28-pq-lut-expand","r28-hlg-lut-overlay","r28-pq-ai-lut-overlay","r28-pq-ai-lut-overlay-native","r28-hlg-ai-lut"}){
                bool isHdr=!route.StartsWith("r28-sdr-"),pq=route.StartsWith("r28-pq-");
                Set(m,"ColorSpace",isHdr?"bt2020nc":"bt709");Set(m,"ColorPrimaries",isHdr?"bt2020":"bt709");
                Set(m,"ColorTransfer",isHdr?(pq?"smpte2084":"arib-std-b67"):"bt709");Set(m,"ColorRange","tv");
                Set(m,"PixelFormat",isHdr?"yuv420p10le":"yuv420p");
                Set(m,"FieldOrder",pq?"":"progressive");Set(m,"AvgFrameRate",pq?"19001/317":isHdr?"50/1":"24000/1001");
                object snap=New("BridgeEnvironmentSnapshot");
                Set(snap,"Speed","FAST");Set(snap,"BitrateMode","MANUAL");Set(snap,"Bitrate",20000L);
                Set(snap,"FpsMode","SOURCE");Set(snap,"AudioMode","COPY");Set(snap,"Deinterlace","OFF");Set(snap,"HevcSpatialAq","8");
                Set(snap,"LutEnabled",true);Set(snap,"LutPath",nonIdentity);Set(snap,"LutStrength",75);
                ConfigureR28Snapshot(snap,route);
                var actualState=(IDictionary<string,string>)Static("BridgeEnvironmentCore","Build",1).Invoke(null,new[]{snap});
                ConfigureR28State(actualState,route,root);
                bool opusRetry=route=="r28-sdr-lut-expand-native";
                if(opusRetry){
                    Set(m,"HasAudio",true);Set(m,"AudioCodec","opus");Set(m,"AudioBitRate","128000");Set(m,"Channels",2);Set(m,"SampleRate","48000");
                    HdrRequire(actualState["FG_AUDIO_MODE"]=="SMART","R28 Opus MP4 must use SMART");
                }
                actualState["FG_NVENC_GPU_NAME"]="NVIDIA GeForce RTX 4080";
                actualState["FG_NVENC_DEVICES"]="DeviceId #0: NVIDIA GeForce RTX 4080 (PCI Bus ID: 01:00.0)";
                actualState["FG_NVENC_SOURCE_FPS"]=(string)Read(m,"AvgFrameRate");
                HdrRequire((string)Static("NativeAv1Core","NormalizedLutRejection",3).Invoke(null,new object[]{m,caps,actualState})=="","R28 actual snapshot admission "+route);
                HdrRequire((bool)Static("NativeAv1Core","NormalizedLutPictureEligible",4).Invoke(null,new object[]{root,m,caps,actualState}),"R28 read-only GUI route admission "+route);
                object[] actualPlan={root,input,m,actualState,caps,null,""};
                HdrRequire((bool)Static("NativeAv1Core","TryPrepare",7).Invoke(null,actualPlan),"R28 actual snapshot prepare "+route+": "+actualPlan[6]);
                object actualRequest=Read(actualPlan[5],"ExecutionRequest");
                try{
                    var av=(IList<string>)Read(actualRequest,"PixelGrainEncodeArguments");
                    string graph=av[av.IndexOf("-filter_complex")+1];
                    HdrRequire(graph.Contains("lut_type=normalized")&&graph.Contains("hwupload=derive_device=cuda")&&!av.Contains("-pix_fmt"),"R28 actual snapshot graph "+route+": "+graph);
                    HdrRequire(Path.GetFileName(((IList<string>)Read(actualRequest,"OutputFiles"))[0]).Contains("_75_G"),"R28 actual snapshot GPU naming");
                    if(opusRetry){
                        var stages=new List<object>();foreach(object st in (IEnumerable)Read(actualRequest,"DirectStages"))stages.Add(st);
                        var mux=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new[]{Read(stages[stages.Count-1],"DirectArguments")});
                        int ac=mux.IndexOf("-c:a:0");
                        HdrRequire(ac>=0&&ac+1<mux.Count&&mux[ac+1]=="aac","R28 actual MP4 SMART Opus -> AAC remux");
                    }
                }finally{
                    Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{actualRequest});
                    if(opusRetry){Set(m,"HasAudio",false);Set(m,"AudioCodec","");Set(m,"AudioBitRate","");Set(m,"Channels",0);Set(m,"SampleRate","");}
                }
            }
            // Restore the previous HDR AI case before testing unsupported routes.
            Set(m,"ColorSpace","bt2020nc");Set(m,"ColorPrimaries","bt2020");Set(m,"ColorTransfer","arib-std-b67");Set(m,"ColorRange","pc");Set(m,"PixelFormat","yuv420p10le");Set(m,"AvgFrameRate","24000/1001");
            s["FG_FILM_BORDER_EXPAND_PX"]="48";s["FG_FILM_BORDER_MODE"]="CLASSIC_WEAVE";
            object[] reject={root,input,m,s,caps,null,""};
            HdrRequire(!(bool)Static("NativeAv1Core","TryPrepare",7).Invoke(null,reject),"R28b unqualified temporal Expand must stay closed");
            s["FG_FILM_BORDER_EXPAND_PX"]="0";s["FG_LUT_PROCESSING_MODE"]="CPU";
            reject=new object[]{root,input,m,s,caps,null,""};
            HdrRequire(!(bool)Static("NativeAv1Core","TryPrepare",7).Invoke(null,reject),"R28b explicit CPU AI border must stay closed");
        }finally{Directory.Delete(root,true);}
        Console.WriteLine("PASS R28 AV1 SDR and HDR-to-SDR normalized LUT production plans (GPU NOT_RUN)");
    }

    public static void SelfTest(string exe){
        HdrRequire(UsesR01HdrConvertObserver("hdr-direct")&&UsesR01HdrConvertObserver("hdr-existing")&&
            R21HdrOverlay("hdr-pc-overlay")&&R21HdrOverlay("hdr-tv-overlay")&&
            R21HdrOverlay("hdr-hlg-pc-overlay")&&R21HdrOverlay("hdr-hlg-tv-overlay")&&
            !UsesR01HdrConvertObserver(HdrSvpPlateExpandRoute),"HDR conversion observer route dispatch");
        R17NameSelfTest();
        R17ClockDiagContract();
        R17TraceSelfTest();
        foreach(string route in new[]{"r12-bob-cuda","r12-bob-vulkan","r12-bob-w3fdif","r12-svp","r12-ai","r12-mixed-bob","r12-mixed-svp","r12-601-tv","r12-601-pc","r13-hlg-pc-preserve","r13-hlg-tv-sdr","r13-hlg-mixed-sdr","r14-pal-bob","r14-gpu-expand","r21-ai-pc-overlay","r21-ai-tv-overlay"})
            HdrRequire(UsesR12Observer(route),"Legacy observer must still accept "+route);
        foreach(string route in new[]{"r15n-sdr-lut-sub","r15n-sdr-plate-sub","r15n-sdr-digital-sub","r15m-hdr-grade-gpu-sub","r15l-hdr-grade-lut-gpu","r15l-hdr-grade-plate-gpu","r15e-hdr-sub-sdr","r15k-hdr-grade-digital-gpu","r15-sdr-digital","r14-hlg-plate-cpu","unknown"})
            HdrRequire(!UsesR12Observer(route),"Dedicated/unknown route must not enter R12 observer: "+route);
        foreach(string route in new[]{"r16b-601-plate","r16b-601-lut-expand","r16b-601-plate-expand"})HdrRequire(R16bRoute(route)&&!UsesR12Observer(route),"R16b dedicated dispatch");
        HdrRequire(!R16bRoute("r16b-unknown")&&!R16bRoute("lut-gpu"),"R16b negative dispatch");
        HdrRequire(R15mRoute("r15m-hdr-grade-gpu-sub")&&!R15mRoute("r15l-hdr-grade-lut-gpu"),"R15m dedicated dispatch");
        HdrRequire(R15nRoute("r15n-sdr-lut-sub")&&R15nRoute("r15n-sdr-plate-sub")&&R15nRoute("r15n-sdr-digital-sub")&&!R15nRoute("r15m-hdr-grade-gpu-sub")&&!R15nRoute("r15n-invalid"),"R15n dedicated dispatch");
        Console.WriteLine("PASS R15m/R15n/R12 observer dispatch positive and negative contracts");
        HdrRequire(RuntimeSampleDurationAllowed("r14-pal-bob",30.096)&&RuntimeSampleDurationAllowed("r14-pal-bob",12)&&
            !RuntimeSampleDurationAllowed("r14-pal-bob",61)&&!RuntimeSampleDurationAllowed("r14-pal-bob",double.NaN)&&
            !RuntimeSampleDurationAllowed("r14-pal-bob",0)&&!RuntimeSampleDurationAllowed("r12-bob-cuda",30.096)&&
            RuntimeSampleDurationAllowed("r12-bob-cuda",12),"R14 verified DVD retry duration budget");
        asm=Assembly.LoadFrom(exe);
        Static("NativeExecutionPreparationCore","TryPrepare",8);
        Static("BridgeEnvironmentCore","Build",1);
        Static("BridgeExecutionCore","CleanupTemporaryFiles",1);
        foreach(string name in new[]{"MediaProbeCore","HardwareCapabilityCore","BridgeExecutionCore"}){
            using(var core=(IDisposable)New(name)){
                object o=core;
                Instance(o,"Start",name=="MediaProbeCore"?2:1);
                Instance(o,"Cancel",0);
                EventInfo evt=o.GetType().GetEvent("Completed",I);
                int seen=0;Delegate d=Handler(evt,delegate(object v){seen++;});
                evt.AddEventHandler(o,d);evt.RemoveEventHandler(o,d);
                object[] args=new object[evt.EventHandlerType.GetMethod("Invoke").GetParameters().Length];
                d.DynamicInvoke(args);
                if(seen!=1)throw new Exception("Event adapter failed");
            }
        }
        object snapshot=New("BridgeEnvironmentSnapshot");
        Set(snapshot,"Mode","HEVC");
        Set(snapshot,"Speed","FAST");
        Set(snapshot,"GrainEnabled",false);
        var state=(IDictionary<string,string>)Static("BridgeEnvironmentCore","Build",1).Invoke(null,new[]{snapshot});
        if(state["FG_MODE"]!="HEVC"||state["FG_GRAIN_ENABLED"]!="0")throw new Exception("Production environment adapter failed");
        ConfigureR12Svp(snapshot);
        var svpState=(IDictionary<string,string>)Static("BridgeEnvironmentCore","Build",1).Invoke(null,new[]{snapshot});
        object[] options={svpState["FG_SVP_SPEED"],svpState["FG_SVP_TUNING"],svpState["FG_SVP_BLOCK_SIZE"],svpState["FG_SVP_ANALYSE"],""};
        HdrRequire((bool)Static("SharedSvpCore","TryValidateOptions",5).Invoke(null,options),"R12c actual snapshot SVP options: "+options[4]);
        Console.WriteLine("PASS RL-R00b production adapter binding (no GPU, no execution)");
        // Fail CI if the real post-preparation observer binding changes.
        if(T("BridgeExecutionStage").GetProperty("PreparedObserver",I).PropertyType!=typeof(Action))throw new Exception("R03 prepared observer binding changed");
        HdrPolicyContract();
        BorderSdrContract(exe);
        ExpandSdrContract(exe);
        R28Av1LutContract();
        VfgRangeContract();
        BorderHdrRangeContract(exe);
        BorderSdrAiRangeContract(exe);
        PcSdrPreviewContract();
        Sdr601PreviewContract();
        Svp12Contract(exe);
        R04ReplayContract();
        R05Av1FrucObserverContract();
        R07HardwareBindingContract();
        R10ObserverContract();
    }
    static void R07HardwareBindingContract(){
        var apply=Static("HardwareDecodeCore","ApplyArguments",3);
        Static("HardwareDecodeCore","Select",6);
        var bound=Static("HardwareDecodeCore","ProducerBackend",2);
        string source=Path.Combine(Path.GetTempPath(),"R07 & ( ) ^ % ! source.mkv");
        string other=Path.Combine(Path.GetTempPath(),"R07 other.ivf");
        var state=new Dictionary<string,string>{{"FG_HWD_BACKEND","cuda"},{"FG_HWD_SOURCE",source}};
        string input="-i "+(string)Static("HardwareDecodeCore","Quote",1).Invoke(null,new object[]{source});
        string intermediate="-i "+(string)Static("HardwareDecodeCore","Quote",1).Invoke(null,new object[]{other});
        if((string)bound.Invoke(null,new object[]{source,state})!="cuda"||(string)bound.Invoke(null,new object[]{other,state})!="")throw new Exception("R07 source binding");
        if((string)apply.Invoke(null,new object[]{"ffmpeg.exe",input,state})!="-hwaccel cuda "+input)throw new Exception("R07 source injection");
        string remux=intermediate+" "+input+" -c:v copy";
        if((string)apply.Invoke(null,new object[]{"ffmpeg.exe",remux,state})!=remux)throw new Exception("R07 remux injection");
        string later=intermediate+" "+input;
        if((string)apply.Invoke(null,new object[]{"ffmpeg.exe",later,state})!=later)throw new Exception("R07 nonzero input injection");
        state["FG_S4_GPU_BORDER_ACTIVE"]="1";
        if((string)apply.Invoke(null,new object[]{"ffmpeg.exe",input,state})!=input)throw new Exception("R07 S4 guard");
        state["FG_S4_HWD_SOURCE_READY"]="1";
        if((string)apply.Invoke(null,new object[]{"ffmpeg.exe",input,state})!="-hwaccel cuda "+input)throw new Exception("R17 S4 qualified source injection");
        if((string)apply.Invoke(null,new object[]{"ffmpeg.exe",remux,state})!=remux)throw new Exception("R17 S4 remux guard");
        state.Remove("FG_S4_HWD_SOURCE_READY");
        var eligible=Static("G05dDigitalGrainCore","HardwareDecodeEligible",3);
        var media=New("MediaProbeInfo");
        state.Remove("FG_S4_GPU_BORDER_ACTIVE");state["FG_GPU_DECODE"]="1";
        foreach(string mode in new[]{"AV1","HEVC","H264"}){
            state["FG_MODE"]=mode;
            if(!(bool)eligible.Invoke(null,new object[]{media,state,source}))throw new Exception("R07 selected CUDA gate");
            if((bool)eligible.Invoke(null,new object[]{media,state,other}))throw new Exception("R07 wrong source gate");
        }
        state["FG_MODE"]="AV1BAKE";
        if((bool)eligible.Invoke(null,new object[]{media,state,source}))throw new Exception("R07 unsupported encoder gate");
        state["FG_MODE"]="AV1";state["FG_HWD_BACKEND"]="d3d11va";
        if(!(bool)eligible.Invoke(null,new object[]{media,state,source})||(bool)eligible.Invoke(null,new object[]{media,state,other}))throw new Exception("R07 verified D3D11VA source gate");
        if((string)apply.Invoke(null,new object[]{"ffmpeg.exe",input,state})!="-hwaccel d3d11va "+input||(string)apply.Invoke(null,new object[]{"ffmpeg.exe",remux,state})!=remux||(string)apply.Invoke(null,new object[]{"ffmpeg.exe",later,state})!=later)throw new Exception("R07 D3D11VA injection/remux source contract");
        state["FG_HWD_BACKEND"]="unsupported";
        if((bool)eligible.Invoke(null,new object[]{media,state,source}))throw new Exception("R07 unsupported backend gate");
        foreach(string backend in new[]{"cuda","d3d11va"}){
        state["FG_HWD_BACKEND"]=backend;state["FG_SVP_INTERPOLATE"]="1";
        state.Remove("FG_INTERPOLATION_ENGINE");
        if((bool)eligible.Invoke(null,new object[]{media,state,source}))throw new Exception("R07 interpolation gate");
        state["FG_INTERPOLATION_ENGINE"]="FRUC";
        foreach(string mode in new[]{"AV1","HEVC","H264"}){
            state["FG_MODE"]=mode;
            if(!(bool)eligible.Invoke(null,new object[]{media,state,source}))throw new Exception("R07 selected CUDA FRUC gate");
            if((bool)eligible.Invoke(null,new object[]{media,state,other}))throw new Exception("R07 FRUC wrong source gate");
        }
        foreach(string signal in new[]{"smpte2084","arib-std-b67"}){
            Set(media,"ColorTransfer",signal);
            foreach(string mode in new[]{"AV1","HEVC","H264"}){
                state["FG_MODE"]=mode;state["FG_HDR_POLICY"]="SDR";
                if(!(bool)eligible.Invoke(null,new object[]{media,state,source}))throw new Exception("R07 converted HDR CUDA gate");
                if((bool)eligible.Invoke(null,new object[]{media,state,other}))throw new Exception("R07 converted HDR source gate");
                state["FG_HDR_POLICY"]="PRESERVE";
                if((bool)eligible.Invoke(null,new object[]{media,state,source}))throw new Exception("R07 HDR Preserve gate");
            }
        }
        Set(media,"ColorTransfer","bt709");state.Remove("FG_HDR_POLICY");
        state["FG_INTERPOLATION_ENGINE"]="NVENC_FRUC";
        if((bool)eligible.Invoke(null,new object[]{media,state,source}))throw new Exception("R07 NVEncC FRUC gate");
        state.Remove("FG_INTERPOLATION_ENGINE");state.Remove("FG_SVP_INTERPOLATE");
        }
        state["FG_HWD_PLAN"]="pending";
        if((bool)eligible.Invoke(null,new object[]{media,state,source}))throw new Exception("R07 planning gate");
        state.Remove("FG_HWD_PLAN");state.Remove("FG_HWD_BACKEND");
        if((bool)eligible.Invoke(null,new object[]{media,state,source}))throw new Exception("R07 unselected gate");
        Console.WriteLine("PASS R07 hardware binding, input zero, remux, S4 and selected CUDA/D3D11VA admission contracts (no GPU)");
    }
    static bool R03Grade(string route){return route=="r03-fruc-grade"||route=="r03-cpu-tone-grade";}
    static void CheckR03GradeCommand(string command,string route){
        bool fruc=route=="r03-fruc-grade";
        if(!command.Contains("hevc_nvenc")||!command.Contains("lut_type=normalized")||command.Contains("lut3d=")||
           !command.Contains("blend_vulkan=all_mode=overlay:all_opacity=0.80")||
           !command.Contains("hwupload=derive_device=cuda")||!command.Contains("disable_multiplane=1,disable_host_image_copy=1")||
           command.Contains("fruc_vulkan=")!=fruc||!command.Contains("libplacebo=w=1280:h=720")||
           !command.Contains("lut_type=normalized:format=p010le:colorspace=bt709:range=limited")||
           (fruc?(!command.Contains("format=nv12")||!(command.Contains("tonemapping=hable")||command.Contains("tonemap=tonemap=hable"))):
             !command.Contains("tonemap=tonemap=mobius")))
            throw new InvalidOperationException("R03 actual prepared grade route differs; encoding NOT_RUN");
    }
    static bool R04Digital(string route){return route=="r04-hevc"||route=="r04-h264"||route=="r04-hevc-fruc"||route=="r04-h264-fruc"||route=="r04-hevc-grade"||route=="r04-hdr-grade-fruc"||route=="r04-av1"||route=="r04-av1-fruc"||route=="r04-av1-hdr"||route=="r04-av1-hdr-fruc"||route=="r04-av1-grade-cpu"||route=="r04-av1-grade-gpu-fruc"||route=="r04-av1-hdr-grade-cpu"||route=="r04-av1-hdr-grade-gpu-fruc"||route=="r04-av1-hdr-resize-grade-cpu"||route=="r04-av1-hdr-resize-grade-gpu-fruc"||route=="r04-av1-hdr-resize-grade-crop-gpu-fruc"||route=="r04-av1-hdr-grade-standalone-crop-gpu-fruc"||route=="r04-av1-hdr-grade-bars-sub-gpu-fruc";}
    static string SdrGradeRange(object media){
        string range=(string)Read(media,"ColorRange");
        bool legacy=((string)Read(media,"PixelFormat")??"").StartsWith("yuvj",StringComparison.Ordinal);
        if(String.IsNullOrEmpty(range)||range=="unknown"||range=="unspecified")return legacy?"pc":"tv";
        if(range=="pc"||range=="tv"&&!legacy)return range;
        throw new InvalidOperationException("R04 grade range/format incompatible; encoding NOT_RUN");
    }
    static string SdrGradeDefaults(object media){
        string range=SdrGradeRange(media);
        var fields=new List<string>();
        foreach(var pair in new[]{new[]{"ColorRange","range",range,range=="pc"?"full":"limited"},new[]{"ColorPrimaries","color_primaries","bt709","bt709"},new[]{"ColorTransfer","color_trc","bt709","bt709"},new[]{"ColorSpace","colorspace","bt709","bt709"}}){
            string value=(string)Read(media,pair[0]);
            if(String.IsNullOrEmpty(value)||value=="unknown"||value=="unspecified")fields.Add(pair[1]+"="+pair[3]);
            else if(value!=pair[2])throw new InvalidOperationException("R04 grade requires effective BT.709; encoding NOT_RUN");
        }
        return fields.Count==0?"":"setparams="+String.Join(":",fields.ToArray())+",";
    }
    static void CheckR04DigitalCommand(string command,string route,string expectedDefaults="",string expectedRange="tv"){
        bool h264=route.StartsWith("r04-h264"),fruc=route.EndsWith("-fruc"),grade=route=="r04-hevc-grade"||route=="r04-av1-grade-cpu"||route=="r04-av1-hdr-grade-cpu"||route=="r04-av1-hdr-resize-grade-cpu",hdrGrade=route=="r04-hdr-grade-fruc",av1=route.StartsWith("r04-av1");
        bool hdrAv1=route.StartsWith("r04-av1-hdr"),gpuAv1Grade=route=="r04-av1-grade-gpu-fruc"||route=="r04-av1-hdr-grade-gpu-fruc"||route=="r04-av1-hdr-resize-grade-gpu-fruc"||route=="r04-av1-hdr-resize-grade-crop-gpu-fruc"||route=="r04-av1-hdr-grade-standalone-crop-gpu-fruc"||route=="r04-av1-hdr-grade-bars-sub-gpu-fruc";
        bool resized=route.Contains("-resize-");
        bool standaloneCrop=route=="r04-av1-hdr-grade-standalone-crop-gpu-fruc";
        string cropFilter=standaloneCrop?",crop=w=1904:h=1056:x=8:y=12:exact=1":"";
        bool barsSub=route=="r04-av1-hdr-grade-bars-sub-gpu-fruc";
        string grainTail="format=yuv420p"+cropFilter+",hwupload,libplacebo=format=p010le:";
        var tokens=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{command});
        int fi=tokens.IndexOf("-filter_complex"),ci=tokens.IndexOf("-c:v");
        if(fi<0||fi+1>=tokens.Count||ci<0||ci+1>=tokens.Count||tokens[ci+1]!=(av1?"av1_nvenc":h264?"h264_nvenc":"hevc_nvenc")||tokens.Contains("-pix_fmt"))
            throw new InvalidOperationException("R04 encoder format contract differs; encoding NOT_RUN");
        string g=tokens[fi+1];
        if(expectedDefaults.Length>0&&!g.StartsWith("[0:v:0]"+expectedDefaults,StringComparison.Ordinal))throw new InvalidOperationException("Missing SDR defaults before first conversion");
        if(expectedDefaults.Length>0||expectedRange=="pc"){
            foreach(string tag in new[]{"-color_range","-color_primaries","-color_trc","-colorspace"}){
                int ti=tokens.LastIndexOf(tag);
                if(ti<0||ti+1>=tokens.Count||tokens[ti+1]!=(tag=="-color_range"?expectedRange:"bt709"))throw new InvalidOperationException("Missing SDR output color "+tag);
            }
        }
        string gpuEntry="format=yuv420p,settb=expr=1/1000,"+(expectedDefaults.Length>0?"setparams=range="+(expectedRange=="pc"?"full":"limited")+":color_primaries=bt709:color_trc=bt709:colorspace=bt709,":"")+"format=p010le,";
        if(expectedRange=="pc"&&gpuAv1Grade&&!g.Contains("lut_type=normalized:format=p010le:colorspace=bt709:range=full"))throw new InvalidOperationException("PC normalized LUT output range differs");
        int hook=g.IndexOf("custom_shader_path=__FGS_G05D_",StringComparison.Ordinal);
        int cuda=g.IndexOf("hwupload=derive_device=cuda",StringComparison.Ordinal);
        string outputName=Path.GetFileName(tokens[tokens.Count-1]);
        int lut=g.IndexOf("lut3d=",StringComparison.Ordinal);
        int gpuLut=g.IndexOf("lut_type=normalized",StringComparison.Ordinal),tone=g.IndexOf("libplacebo=tonemapping=hable:",StringComparison.Ordinal),interp=g.IndexOf("fruc_vulkan=",StringComparison.Ordinal);
        if(barsSub){
            const string bars="format=yuv420p,drawbox=x=0:y=0:w=iw:h=80:color=black:t=fill,drawbox=x=0:y=1000:w=iw:h=80:color=black:t=fill";
            var match=System.Text.RegularExpressions.Regex.Match(g,System.Text.RegularExpressions.Regex.Escape(bars)+@",format=yuv420p10le,subtitles=filename='(?:__FGSUB_|__FGS_SUB_)[0-9a-f]{32}\.ass',format=p010le,format=yuv420p,hwupload,libplacebo=format=p010le:");
            if(!match.Success||match.Index<=gpuLut||match.Index>=hook||g.IndexOf("drawbox=",hook,StringComparison.Ordinal)>=0)throw new InvalidOperationException("AV1 pre-grain bars/subtitle boundary differs; encoding NOT_RUN: "+g);
            grainTail=match.Value;
        }
        int hdrTone=fruc?tone:g.IndexOf("tonemap=tonemap=mobius",StringComparison.Ordinal);
        int delete=g.IndexOf("sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL",StringComparison.Ordinal);
        int scale=g.IndexOf("libplacebo=w=1280:h=720",StringComparison.Ordinal);
        if(resized&&(scale<=delete||scale>=(grade?lut:gpuLut)||(fruc&&scale<=interp)||!g.Contains("setsar=1")))throw new InvalidOperationException("AV1 resized grade geometry/order differs; encoding NOT_RUN: "+g);
        if(route=="r04-av1-hdr-resize-grade-crop-gpu-fruc"){
            const string exact="format=yuv444p10le,crop=w=1264:h=696:x=7:y=11:exact=1,format=yuv420p10le";
            int cropAt=g.IndexOf(exact,StringComparison.Ordinal);
            if(cropAt<=scale||cropAt>=gpuLut||g.Contains("drawbox="))throw new InvalidOperationException("AV1 post-resize crop/chroma order differs; encoding NOT_RUN: "+g);
        }
        if(standaloneCrop&&(g.IndexOf(cropFilter,StringComparison.Ordinal)<=gpuLut||g.IndexOf(cropFilter,StringComparison.Ordinal)>=hook||scale>=0||g.Contains("drawbox=")))throw new InvalidOperationException("AV1 standalone crop must follow LUT and 8-bit conversion; encoding NOT_RUN: "+g);
        if(hdrAv1&&(hdrTone<0||delete<=hdrTone||hook<=delete||(grade&&lut<=delete)||(fruc&&(interp<=delete||hook<=interp))||!g.EndsWith(",hwupload=derive_device=cuda,setpts=PTS-STARTPTS"+(fruc?"":",setpts=PTS-STARTPTS")+"[vout]",StringComparison.Ordinal)))
            throw new InvalidOperationException("AV1 converted HDR actual tone/clock graph differs; encoding NOT_RUN: "+g);
        if((grade?(lut<0||lut>=hook||!g.Contains("interp=tetrahedral")||gpuLut>=0||(!av1&&!command.Contains("_CC_"))):lut>=0)||
           (hdrGrade?(tone<0||interp<=tone||gpuLut<=interp||hook<=gpuLut||!g.Contains("sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL")||!g.Contains("hwdownload,format=p010le,format=yuv420p,hwupload,libplacebo=format=p010le:")||!outputName.Contains("_CC_")||!outputName.EndsWith("_G_SDR_Hable.mkv",StringComparison.Ordinal)):gpuAv1Grade?(interp<0||gpuLut<=interp||hook<=gpuLut||!g.Contains("hwdownload,format=p010le,"+grainTail)):gpuLut>=0)||
           (av1&&(!tokens.Contains("ivf")||!tokens.Contains("-highbitdepth")||(fruc?(!tokens.Contains("-enc_time_base:v")||!tokens.Contains("passthrough")||tokens.Contains("-r")||!g.Contains(resized?"format=yuv420p,settb=expr=1/1000,format=yuv420p10le,":gpuAv1Grade?gpuEntry:"format=yuv420p,settb=expr=1/1000,format=yuv420p,hwupload,libplacebo=format=p010le:")||!g.EndsWith(hdrAv1?",hwupload=derive_device=cuda,setpts=PTS-STARTPTS[vout]":",hwupload=derive_device=cuda[vout]")):!g.EndsWith(",setpts=PTS-STARTPTS[vout]"))))||
           hook<0||cuda<=hook||!g.Contains(grainTail)||
           g.Contains("fruc_vulkan=")!=fruc||g.Contains("scale_cuda=format=nv12")!=h264||
           (fruc?g.IndexOf("fruc_vulkan=",StringComparison.Ordinal)>hook||!g.Contains("hwdownload,format=nv12,"):!hdrAv1&&g.Contains("hwdownload"))||
           g.IndexOf("hwdownload",hook,StringComparison.Ordinal)>=0||!command.Contains("disable_multiplane=1,disable_host_image_copy=1"))
            throw new InvalidOperationException("R04 actual prepared Digital Grain graph differs; encoding NOT_RUN: "+g);
    }
    // Diagnostic only: inspect four real frames at the quantized grain input and
    // the final Vulkan output. Never stamp frame range or substitute a sample for NVENC.
    static void CheckPcDigitalFrames(string command,string ffmpeg,string workingDirectory,bool fruc){
        var tokens=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{command});
        int fi=tokens.IndexOf("-filter_complex");
        if(fi<0||fi+1>=tokens.Count)throw new InvalidOperationException("PC sample graph absent");
        string g=tokens[fi+1];
        const string grainEntry="format=yuv420p,hwupload,libplacebo=format=p010le:";
        int entry=g.LastIndexOf(grainEntry,StringComparison.Ordinal);
        if(entry<0||!g.Contains("hwupload=derive_device=cuda"))throw new InvalidOperationException("PC sample boundary differs");
        g=g.Substring(0,entry)+g.Substring(entry).Replace(grainEntry,"format=yuv420p,showinfo,hwupload,libplacebo=format=p010le:");
        g=g.Replace("hwupload=derive_device=cuda","hwdownload,format=p010le,showinfo");
        if(fruc){
            const string frucBoundary="hwdownload,format=nv12,format=yuv420p,settb=expr=1/1000,";
            if(!g.Contains(frucBoundary))throw new InvalidOperationException("PC FRUC sample boundary differs");
            g=g.Replace(frucBoundary,"hwdownload,format=nv12,format=yuv420p,showinfo,settb=expr=1/1000,");
        }
        var sample=new List<string>();for(int i=0;i<=fi+1;i++)sample.Add(tokens[i]);
        sample[fi+1]=g;
        sample.AddRange(new[]{"-map","[vout]","-an","-sn","-dn","-frames:v","4","-f","null","NUL"});
        var counts=new Dictionary<string,int>();bool wrong=false;
        using(var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(60))){
            Action<string> log=delegate(string line){
                if(!line.Contains("color_range:")||!line.Contains("Parsed_showinfo_"))return;
                Console.WriteLine(line);
                var match=System.Text.RegularExpressions.Regex.Match(line,@"Parsed_showinfo_\d+");
                if(!match.Success)return;
                lock(counts){
                    if(!line.Contains("color_range:pc")||!line.Contains("color_space:bt709")||!line.Contains("color_primaries:bt709")||!line.Contains("color_trc:bt709"))wrong=true;
                    int n;counts.TryGetValue(match.Value,out n);counts[match.Value]=n+1;
                }
            };
            int rc=(int)Static("NativeLibraryTools","RunProcess",5).Invoke(null,new object[]{ffmpeg,sample,workingDirectory,timeout.Token,log});
            if(rc!=0||wrong||counts.Count!=(fruc?3:2))throw new InvalidOperationException("PC actual frame signal sample failed");
            foreach(int n in counts.Values)if(n<4)throw new InvalidOperationException("PC actual frame signal sample incomplete");
        }
        Console.WriteLine("[RL R06e] PC actual frame signal PASS: "+counts.Count+" boundaries, >=4 frames each");
    }
    // Regression for U6D3 uploaded result: replay the observed initial plan through
    // the real HDR merge. The observer must accept the actual output suffix.
    static void R04ReplayContract(){
        string g="[0:v:0]setpts=PTS-STARTPTS,format=nv12,hwupload,fruc_vulkan=fps=100/1:perf=medium:grid=auto,hwdownload,format=nv12,format=p010le,setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709,setpts=PTS-STARTPTS,hwupload,libplacebo=lut=__FGS_G04C_fixture.cube:lut_type=normalized:format=p010le:colorspace=bt709:range=limited:color_primaries=bt709:color_trc=bt709:peak_detect=0:dithering=none,hwdownload,format=p010le,format=yuv420p,hwupload,libplacebo=format=p010le:peak_detect=0:dithering=none:custom_shader_path=__FGS_G05D_fixture.hook,hwupload=derive_device=cuda[vout]";
        string output=@"C:\R04 & ( ) ^ % !\hlg_HEVC_FAST_CQ21_FRUC100_FG_DG55_LUT_VEL_Warm_Film_75_CC_87ab19ae5aba_G_SDR_Hable.mkv";
        var args=new List<string>{"-init_hw_device","vulkan=vk:NVIDIA GeForce RTX 4080,disable_multiplane=1,disable_host_image_copy=1","-filter_hw_device","vk","-i",@"C:\R04 & ( ) ^ % !\hlg.mkv","-filter_complex",g,"-map","[vout]","-c:v","hevc_nvenc","-fps_mode:v","passthrough",output};
        object media=New("MediaProbeInfo");
        Set(media,"ColorRange","tv");Set(media,"ColorPrimaries","bt2020");Set(media,"ColorSpace","bt2020nc");Set(media,"ColorTransfer","arib-std-b67");Set(media,"FieldOrder","progressive");
        var cpu=(IList<string>)Static("SharedHdrPreprocessCore","BuildTunedToSdr",7).Invoke(null,new object[]{args[5],"unused.mkv",media,"hable",false,"",""});
        var gpu=(IList<string>)Static("SharedHdrPreprocessCore","BuildTunedGpuArguments",3).Invoke(null,new object[]{cpu,"","hable"});
        var merged=(IList<string>)Static("SharedHdrPreprocessCore","MergeFrucArguments",4).Invoke(null,new object[]{args,gpu,"NVIDIA GeForce RTX 4080","50/1"});
        string command=(string)Static("SharedFrucCore","JoinArguments",1).Invoke(null,new object[]{merged});
        CheckR04DigitalCommand(command,"r04-hdr-grade-fruc");
        foreach(string invalid in new[]{command.Replace("_G_SDR_Hable.mkv","_G.mkv"),command.Replace("_G_SDR_Hable.mkv","_C_SDR_Hable.mkv"),command.Replace("hwupload=derive_device=cuda","hwdownload"),command.Replace("lut_type=normalized","lut_type=invalid")}){
            bool rejected=false;
            try{CheckR04DigitalCommand(invalid,"r04-hdr-grade-fruc");}catch(InvalidOperationException){rejected=true;}
            if(!rejected)throw new Exception("R04 replay negative fixture accepted");
        }
        Console.WriteLine("PASS R04 U6D3 observed plan / real HDR FRUC merge / observer naming regression (no GPU)");
    }
    static void R05Av1FrucObserverContract(){
        string hook="__FGS_G05D_0123456789abcdef0123456789abcdef.hook";
        string graph="[0:v:0]"+(string)Static("SharedFrucCore","InputFilter",4).Invoke(null,new object[]{"60000/1001","medium","4",false})+"format=yuv420p,settb=expr=1/1000,"+
            ((string)Static("G05dDigitalGrainCore","EncoderGraph",3).Invoke(null,new object[]{"",hook,false})).Substring(7);
        var args=new List<string>{"-init_hw_device","vulkan=vk:NVIDIA GeForce RTX 4080,disable_multiplane=1,disable_host_image_copy=1","-filter_hw_device","vk","-i",@"C:\R05 & ( ) ^ % !\sdr.mkv","-filter_complex",graph,"-map","[vout]","-c:v","av1_nvenc","-highbitdepth","1","-enc_time_base:v","1001/60000","-fps_mode:v","passthrough","-f","ivf",@"C:\R05 & ( ) ^ % !\clean.ivf"};
        string command=(string)Static("SharedFrucCore","JoinArguments",1).Invoke(null,new object[]{args});
        CheckR04DigitalCommand(command,"r04-av1-fruc");
        foreach(string invalid in new[]{command.Replace("settb=expr=1/1000","settb=expr=1/30"),command.Replace("-enc_time_base:v","-time_base"),command.Replace("hwupload=derive_device=cuda","hwdownload")}){
            bool rejected=false;
            try{CheckR04DigitalCommand(invalid,"r04-av1-fruc");}catch(InvalidOperationException){rejected=true;}
            if(!rejected)throw new Exception("AV1 FRUC observer negative accepted");
        }
        object media=New("MediaProbeInfo");
        Set(media,"ColorRange","tv");Set(media,"ColorPrimaries","bt2020");Set(media,"ColorSpace","bt2020nc");Set(media,"ColorTransfer","arib-std-b67");Set(media,"FieldOrder","progressive");
        var tone=(IList<string>)Static("SharedHdrPreprocessCore","BuildTunedToSdr",7).Invoke(null,new object[]{args[5],"unused.mkv",media,"hable",false,"",""});
        var gpu=(IList<string>)Static("SharedHdrPreprocessCore","BuildTunedGpuArguments",3).Invoke(null,new object[]{tone,"","hable"});
        var merged=(IList<string>)Static("SharedHdrPreprocessCore","MergeFrucArguments",4).Invoke(null,new object[]{args,gpu,"NVIDIA GeForce RTX 4080","50/1"});
        string hdrCommand=(string)Static("SharedFrucCore","JoinArguments",1).Invoke(null,new object[]{merged});
        CheckR04DigitalCommand(hdrCommand,"r04-av1-hdr-fruc");
        var ordinary=new List<string>(args);
        ordinary[ordinary.IndexOf("-filter_complex")+1]=((string)Static("G05dDigitalGrainCore","EncoderGraph",3).Invoke(null,new object[]{"",hook,false})).Replace("[vout]",",setpts=PTS-STARTPTS[vout]");
        var mobius=(IList<string>)Static("SharedHdrPreprocessCore","BuildTunedToSdr",7).Invoke(null,new object[]{args[5],"unused.mkv",media,"mobius",false,"",""});
        merged=(IList<string>)Static("SharedHdrPreprocessCore","MergeEncodeArguments",7).Invoke(null,new object[]{ordinary,mobius,true,0.0,0.0,"NVIDIA GeForce RTX 4080",true});
        string cpuCommand=(string)Static("SharedFrucCore","JoinArguments",1).Invoke(null,new object[]{merged});
        CheckR04DigitalCommand(cpuCommand,"r04-av1-hdr");
        foreach(var pair in new[]{new[]{hdrCommand,"r04-av1-hdr-fruc"},new[]{cpuCommand,"r04-av1-hdr"}}){
            bool rejected=false;try{CheckR04DigitalCommand(pair[0].Replace("sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL","null"),pair[1]);}catch(InvalidOperationException){rejected=true;}
            if(!rejected)throw new Exception("HDR metadata negative fixture accepted");
        }
        Set(media,"ColorPrimaries","bt709");Set(media,"ColorSpace","bt709");Set(media,"ColorTransfer","bt709");
        var lutPrefix=(string)Static("G04cLutCore","NormalizedFilter",2).Invoke(null,new object[]{"__FGS_G04C_fixture.cube",media});
        var gradeGpu=new List<string>(args);
        gradeGpu[gradeGpu.IndexOf("-filter_complex")+1]="[0:v:0]"+(string)Static("SharedFrucCore","InputFilter",4).Invoke(null,new object[]{"60000/1001","medium","4",false})+"format=yuv420p,settb=expr=1/1000,"+
            ((string)Static("G05dDigitalGrainCore","EncoderGraph",3).Invoke(null,new object[]{lutPrefix+",hwdownload,format=p010le,",hook,false})).Substring(7);
        var gradeCpu=new List<string>(args);
        gradeCpu[gradeCpu.IndexOf("-filter_complex")+1]=((string)Static("G05dDigitalGrainCore","Av1LutGraph",3).Invoke(null,new object[]{"[0:v:0]format=gbrp16le,lut3d=file='test.cube':interp=tetrahedral,format=yuv420p[baseout];[baseout]split=4[seed][masksrc][base][blacksrc];",hook,true})).Replace("[vout]",",setpts=PTS-STARTPTS[vout]");
        string gpuGradeCommand=(string)Static("SharedFrucCore","JoinArguments",1).Invoke(null,new object[]{gradeGpu});
        string cpuGradeCommand=(string)Static("SharedFrucCore","JoinArguments",1).Invoke(null,new object[]{gradeCpu});
        CheckR04DigitalCommand(gpuGradeCommand,"r04-av1-grade-gpu-fruc");CheckR04DigitalCommand(cpuGradeCommand,"r04-av1-grade-cpu");
        foreach(var pair in new[]{new[]{gpuGradeCommand.Replace("lut_type=normalized","lut_type=invalid"),"r04-av1-grade-gpu-fruc"},new[]{gpuGradeCommand.Replace("settb=expr=1/1000","settb=expr=1/30"),"r04-av1-grade-gpu-fruc"},new[]{cpuGradeCommand.Replace("interp=tetrahedral","interp=trilinear"),"r04-av1-grade-cpu"}}){
            bool rejected=false;try{CheckR04DigitalCommand(pair[0],pair[1]);}catch(InvalidOperationException){rejected=true;}
            if(!rejected)throw new Exception("AV1 grade negative fixture accepted");
        }
        // Defaults observer requires pre-FRUC tagging and explicit encoder color.
        const string missing="setparams=color_primaries=bt709:color_trc=bt709:colorspace=bt709,";
        const string fullDefaults="setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709,";
        var missingArgs=new List<string>(gradeGpu);
        int missingGraph=missingArgs.IndexOf("-filter_complex")+1;
        missingArgs[missingGraph]=missingArgs[missingGraph].Replace("[0:v:0]","[0:v:0]"+missing).Replace("settb=expr=1/1000,format=p010le,","settb=expr=1/1000,"+fullDefaults+"format=p010le,");
        missingArgs.InsertRange(missingArgs.Count-1,new[]{"-color_range","tv","-color_primaries","bt709","-color_trc","bt709","-colorspace","bt709"});
        string missingCommand=(string)Static("SharedFrucCore","JoinArguments",1).Invoke(null,new object[]{missingArgs});
        CheckR04DigitalCommand(missingCommand,"r04-av1-grade-gpu-fruc",missing);
        foreach(string bad in new[]{missingCommand.Replace("[0:v:0]"+missing,"[0:v:0]"),missingCommand.Replace(fullDefaults,"")}){
            bool rejected=false;try{CheckR04DigitalCommand(bad,"r04-av1-grade-gpu-fruc",missing);}catch(InvalidOperationException){rejected=true;}
            if(!rejected)throw new Exception("Missing source defaults negative fixture accepted");
        }
        // R05h combines the two previously validated production graph builders.
        var hdrGradeGpu=(IList<string>)Static("SharedHdrPreprocessCore","MergeFrucArguments",4).Invoke(null,new object[]{gradeGpu,gpu,"NVIDIA GeForce RTX 4080","50/1"});
        var hdrGradeCpu=(IList<string>)Static("SharedHdrPreprocessCore","MergeEncodeArguments",7).Invoke(null,new object[]{gradeCpu,mobius,true,0.0,0.0,"NVIDIA GeForce RTX 4080",true});
        string hdrGpuCommand=(string)Static("SharedFrucCore","JoinArguments",1).Invoke(null,new object[]{hdrGradeGpu});
        string hdrCpuCommand=(string)Static("SharedFrucCore","JoinArguments",1).Invoke(null,new object[]{hdrGradeCpu});
        CheckR04DigitalCommand(hdrGpuCommand,"r04-av1-hdr-grade-gpu-fruc");CheckR04DigitalCommand(hdrCpuCommand,"r04-av1-hdr-grade-cpu");
        foreach(var pair in new[]{new[]{hdrGpuCommand.Replace("lut_type=normalized","lut_type=invalid"),"r04-av1-hdr-grade-gpu-fruc"},new[]{hdrCpuCommand.Replace("interp=tetrahedral","interp=invalid"),"r04-av1-hdr-grade-cpu"},new[]{hdrGpuCommand.Replace("sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL","null"),"r04-av1-hdr-grade-gpu-fruc"},new[]{hdrCpuCommand.Replace("sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL","null"),"r04-av1-hdr-grade-cpu"}}){
            bool rejected=false;try{CheckR04DigitalCommand(pair[0],pair[1]);}catch(InvalidOperationException){rejected=true;}
            if(!rejected)throw new Exception("AV1 HDR grade negative fixture accepted");
        }
        const string resizeFixture="format=yuv420p10le,hwupload,libplacebo=w=1280:h=720:upscaler=lanczos:downscaler=lanczos:normalize_sar=0:peak_detect=0:format=yuv420p10le,hwdownload,format=yuv420p10le,setsar=1,";
        string resizeGpuCommand=hdrGpuCommand.Replace("format=yuv420p,settb=expr=1/1000,format=p010le,","format=yuv420p,settb=expr=1/1000,"+resizeFixture+"format=p010le,");
        string resizeCpuCommand=hdrCpuCommand.Replace("format=gbrp16le,lut3d=",resizeFixture+"format=gbrp16le,lut3d=");
        CheckR04DigitalCommand(resizeGpuCommand,"r04-av1-hdr-resize-grade-gpu-fruc");CheckR04DigitalCommand(resizeCpuCommand,"r04-av1-hdr-resize-grade-cpu");
        foreach(var pair in new[]{new[]{resizeGpuCommand.Replace("w=1280:h=720","w=1920:h=1080"),"r04-av1-hdr-resize-grade-gpu-fruc"},new[]{resizeCpuCommand.Replace("setsar=1,",""),"r04-av1-hdr-resize-grade-cpu"}}){
            bool rejected=false;try{CheckR04DigitalCommand(pair[0],pair[1]);}catch(InvalidOperationException){rejected=true;}
            if(!rejected)throw new Exception("AV1 Resize negative fixture accepted");
        }
        string croppedCommand=resizeGpuCommand.Replace(resizeFixture,resizeFixture.Replace("format=yuv420p10le,setsar=1,","format=yuv420p10le,format=yuv444p10le,crop=w=1264:h=696:x=7:y=11:exact=1,format=yuv420p10le,setsar=1,"));
        CheckR04DigitalCommand(croppedCommand,"r04-av1-hdr-resize-grade-crop-gpu-fruc");
        foreach(string bad in new[]{resizeGpuCommand,croppedCommand.Replace("format=yuv444p10le,crop=","crop="),croppedCommand.Replace("x=7:y=11","x=8:y=12")}){
            bool rejected=false;try{CheckR04DigitalCommand(bad,"r04-av1-hdr-resize-grade-crop-gpu-fruc");}catch(InvalidOperationException){rejected=true;}
            if(!rejected)throw new Exception("AV1 Crop negative fixture accepted");
        }
        string standaloneCommand=hdrGpuCommand.Replace("hwdownload,format=p010le,format=yuv420p,hwupload,libplacebo=format=p010le:","hwdownload,format=p010le,format=yuv420p,crop=w=1904:h=1056:x=8:y=12:exact=1,hwupload,libplacebo=format=p010le:");
        CheckR04DigitalCommand(standaloneCommand,"r04-av1-hdr-grade-standalone-crop-gpu-fruc");
        foreach(string bad in new[]{hdrGpuCommand,standaloneCommand.Replace("x=8:y=12","x=9:y=12"),standaloneCommand.Replace("format=yuv420p,crop=w=1904:h=1056:x=8:y=12:exact=1","crop=w=1904:h=1056:x=8:y=12:exact=1,format=yuv420p")}){
            bool rejected=false;try{CheckR04DigitalCommand(bad,"r04-av1-hdr-grade-standalone-crop-gpu-fruc");}catch(InvalidOperationException){rejected=true;}
            if(!rejected)throw new Exception("AV1 standalone Crop negative fixture accepted");
        }
        const string barsSubTail="format=yuv420p,drawbox=x=0:y=0:w=iw:h=80:color=black:t=fill,drawbox=x=0:y=1000:w=iw:h=80:color=black:t=fill,format=yuv420p10le,subtitles=filename='__FGS_SUB_0123456789abcdef0123456789abcdef.ass',format=p010le,format=yuv420p,hwupload,libplacebo=format=p010le:";
        string barsSubCommand=hdrGpuCommand.Replace("hwdownload,format=p010le,format=yuv420p,hwupload,libplacebo=format=p010le:","hwdownload,format=p010le,"+barsSubTail);
        CheckR04DigitalCommand(barsSubCommand,"r04-av1-hdr-grade-bars-sub-gpu-fruc");
        foreach(string bad in new[]{hdrGpuCommand,barsSubCommand.Replace("h=80","h=40"),barsSubCommand.Replace(",format=p010le,format=yuv420p,hwupload,libplacebo=",",format=p010le,hwupload,libplacebo=")}){
            bool rejected=false;try{CheckR04DigitalCommand(bad,"r04-av1-hdr-grade-bars-sub-gpu-fruc");}catch(InvalidOperationException){rejected=true;}
            if(!rejected)throw new Exception("AV1 pre-grain bars/subtitle negative fixture accepted");
        }
        Console.WriteLine("PASS R05/R06 AV1 FRUC, merged HDR, Resize/Crop, bars/subtitles and grade observers (no GPU)");
    }
    static void CheckR09Graph(IList<string> args,string route,string range,string trc){
        int i=args.IndexOf("-filter_complex");
        if(i<0||i+1>=args.Count)throw new InvalidOperationException("R09 missing actual graph");
        string graph=args[i+1];
        bool plate=route.Contains("-plate"),lut=route.EndsWith("-lut"),av1=route.StartsWith("r09-av1");
        if(!args.Contains(av1?"av1_nvenc":"hevc_nvenc")||args.IndexOf("-color_range")<0||args[args.IndexOf("-color_range")+1]!=range||
            args.IndexOf("-color_trc")<0||args[args.IndexOf("-color_trc")+1]!=trc||graph.Contains("tonemap=")||graph.Contains("lut_type=normalized")||graph.Contains("__FGS_G05D_"))
            throw new InvalidOperationException("R09 HDR signal or encoder changed");
        if(plate){
            string stamp=",select='isnan(prev_selected_pts)+gt(pts,prev_selected_pts)',setparams=range="+range+":color_primaries=bt2020:color_trc="+trc+":colorspace=bt2020nc,hwupload=derive_device=cuda";
            int dev=args.IndexOf("-init_hw_device");
            if(!graph.Contains("blend_vulkan=all_mode=overlay")||!graph.Contains(stamp)||args.Contains("-pix_fmt")||dev<0||
                !args[dev+1].EndsWith(",disable_multiplane=1,disable_host_image_copy=1",StringComparison.Ordinal)||
                graph.Contains("lut3d=")!=lut||(lut&&!graph.Contains("w=1280:h=720")))
                throw new InvalidOperationException("R09 HDR Plate direct route differs; encoding NOT_RUN");
        }else{
            string seed="[seedsrc]scale=2560:1440:flags=neighbor,format=yuv420p,lutyuv=y=128:u=128:v=128,noise=c0s=100:c0f=t+u";
            string black=range=="pc"?"0":"64";
            int pix=args.IndexOf("-pix_fmt");
            if(!graph.Contains(seed)||!graph.Contains("[masksrc]scale=in_range="+range+":out_range=tv")||
                !graph.Contains("[yb][alpha10]lut2=c0='"+black+"+(x-"+black+")*y/1023':d=10[yout]")||
                !graph.Contains("[yout][ub][vb]mergeplanes=")||graph.Contains("hwupload=derive_device=cuda")||pix<0||args[pix+1]!="p010le")
                throw new InvalidOperationException("R09 exact HDR seed path differs; encoding NOT_RUN");
        }
    }
    static string R10Encoder(string route){
        return route.StartsWith("r10-x264")?"libx264":route.StartsWith("r10-h264")?"h264_nvenc":"hevc_nvenc";
    }
    static void CheckR10Graph(IList<string> args,string route){
        const string guard=",select='isnan(prev_selected_pts)+gt(pts,prev_selected_pts)'";
        const string blend="[basevk][grainvk]blend_vulkan=all_mode=overlay:all_opacity=";
        int i=args.IndexOf("-filter_complex");
        if(i<0||i+1>=args.Count||!args.Contains(R10Encoder(route)))throw new InvalidOperationException("R10 graph or encoder absent");
        string graph=args[i+1];
        int b=graph.IndexOf(blend,StringComparison.Ordinal),g=graph.IndexOf(guard,StringComparison.Ordinal);
        bool direct=route=="r10-hevc-plate"||route.EndsWith("-lut")||route=="r10-hevc-plate-fruc"||route.EndsWith("-vfr");
        if(b<0||g<0||g!=graph.IndexOf(',',b)||g!=graph.LastIndexOf(guard,StringComparison.Ordinal)||
            graph.Contains("hwupload=derive_device=cuda")!=direct||
            graph.Contains("fruc_vulkan=")!=route.EndsWith("-fruc")||
            graph.Contains("lut_type=normalized")!=route.EndsWith("-lut")||
            graph.Contains("bwdif_cuda=")!=route.EndsWith("-field")||
            (!direct&&!graph.Substring(g).StartsWith(guard+",hwdownload,format=p010le",StringComparison.Ordinal)))
            throw new InvalidOperationException("R10 actual Plate boundary/transport differs: "+route);
        if(route.EndsWith("-hdr")&&(graph.Contains("tonemap=")||!args.Contains("arib-std-b67")||!args.Contains("bt2020nc")))
            throw new InvalidOperationException("R10 HDR Preserve signal differs");
    }
    static void CheckR10Name(string path,string route){
        string name=Path.GetFileName(path);
        string encoder=route.StartsWith("r10-x264")?"_X264_":route.StartsWith("r10-h264")?"_H264_NVENC_":"_HEVC_";
        if(!name.Contains(encoder)||!name.Contains("_FG_")||!name.Contains("_STR80")||
            (route.EndsWith("-lut")&&!name.EndsWith("_G.mkv",StringComparison.Ordinal))||
            (route.EndsWith("-fruc")&&!name.Contains("_FRUC"))||(route.EndsWith("-field")&&!name.Contains("_DI_BWC"))||name.Contains("_SDR_")||!name.EndsWith(".mkv",StringComparison.Ordinal))
            throw new InvalidOperationException("R10 output naming differs: "+name);
    }
    static void R10ObserverContract(){
        const string guard=",select='isnan(prev_selected_pts)+gt(pts,prev_selected_pts)'";
        string graph="[basevk][grainvk]blend_vulkan=all_mode=overlay:all_opacity=0.8"+guard+",hwdownload,format=p010le,format=yuv420p[vout]";
        var args=new List<string>{"-filter_complex",graph,"-c:v","h264_nvenc"};
        CheckR10Graph(args,"r10-h264-plate");
        foreach(string bad in new[]{graph.Replace(guard,""),graph.Replace(guard,guard+guard),graph.Replace(",hwdownload,format=p010le",",hwupload=derive_device=cuda")}){
            args[1]=bad;bool rejected=false;try{CheckR10Graph(args,"r10-h264-plate");}catch(InvalidOperationException){rejected=true;}
            if(!rejected)throw new Exception("R10 invalid graph accepted");
        }
        CheckR10Name("source_HEVC_FAST_FG_Kodak_STR80_G.mkv","r10-hevc-plate-lut");
        bool badName=false;try{CheckR10Name("source_HEVC_FAST_FG_Kodak_STR80_C.mkv","r10-hevc-plate-lut");}catch(InvalidOperationException){badName=true;}
        if(!badName)throw new Exception("R10 invalid name accepted");
        Console.WriteLine("PASS R10 actual observer and naming contracts (no GPU)");
        R11TraceContract();
    }

    // R11 diagnostic only: derive raw probes from the actual final production command.
    // Never change the command passed to the production encoder.
    const string R11Guard=",select='isnan(prev_selected_pts)+gt(pts,prev_selected_pts)'";
    const string R11ClockSplit=",split=2[fgsfilm_plate_src][fgsfilm_clock_src];[fgsfilm_plate_src]hwupload[basevk]";
    static void CheckR11FixedGraph(string graph,bool cpu,bool expand){
        const string blend="[basevk][grainvk]blend_vulkan=all_mode=overlay:all_opacity=";
        int b=graph.IndexOf(blend,StringComparison.Ordinal),g=graph.IndexOf(R11Guard,StringComparison.Ordinal);
        if(b<0||g<0||g!=graph.IndexOf(',',b)||g!=graph.LastIndexOf(R11Guard,StringComparison.Ordinal))
            throw new InvalidOperationException("R11 post-blend PTS guard absent, misplaced or duplicated");
        if(cpu){
            if(!graph.Substring(g).StartsWith(R11Guard+",hwdownload,format=p010le",StringComparison.Ordinal)||
               !graph.Contains("overlay=eof_action=repeat:shortest=1:format=yuv420p10")||graph.Contains("hwupload=derive_device=cuda"))
                throw new InvalidOperationException("R11 CPU Overlay guard/EOF differs");
        }else{
            if(!graph.Contains("hwupload=derive_device=cuda")||graph.Contains("hwdownload"))
                throw new InvalidOperationException("R11 GPU border transport changed");
            if(expand){
                if(!graph.Substring(g).StartsWith(R11Guard+"[fgsfilm_gpu_video]",StringComparison.Ordinal)||
                    graph.Contains("[fgsfilm_clock_src]")||!graph.Contains("[fgsfilm_gpu_video]settb=AVTB,split=2[fgsexact][fgsclock]")||
                    !graph.Contains("[fgsart][fgsexact]overlay_vulkan="))
                    throw new InvalidOperationException("R11 Expand clock differs");
            }else{
                if(!graph.Substring(g).StartsWith(R11Guard+"[fgsfilm_gpu_video]",StringComparison.Ordinal)||
                    !graph.Contains(R11ClockSplit)||!graph.Contains("[fgsfilm_clock_src]scale=2:2,format=rgba[fgsfilm_clock]")||
                    !graph.Contains("[fgsfilm_texture][fgsfilm_clock]overlay=x=main_w:shortest=1:format=rgb,format=rgba"))
                    throw new InvalidOperationException("R11 Classic source-clock gate differs");
            }
        }
    }

    static List<string> R11TraceArguments(List<string> actual,bool early,bool cpu,bool uncapped=false){
        int f=actual.IndexOf("-filter_complex");
        if(f<0||f+1>=actual.Count)throw new InvalidOperationException("R11 missing production graph");
        string graph=actual[f+1];
        var inputs=new List<int>();
        for(int i=0;i<f;i++)if(actual[i]=="-i")inputs.Add(i);
        List<string> prefix;
        if(early){
            string label=cpu?"[fgsfilm_src]":"[fgsfilm_gpu_video]";
            int stop=graph.IndexOf(label,StringComparison.Ordinal);
            if(inputs.Count!=3||stop<0||!graph.Substring(0,stop).Contains("blend_vulkan="))
                throw new InvalidOperationException("R11 unrecognized Plate output boundary");
            prefix=actual.GetRange(0,inputs[1]+2);
            // The early Plate diagnostic does not consume texture or its clock branch.
            // Remove the exact pre-upload split only from this diagnostic copy.
            graph=graph.Substring(0,stop).Replace(R11ClockSplit,",hwupload[basevk]")
                .Replace(",hwupload,split=2[basevk][fgsclock]",",hwupload[basevk]")+
                (cpu?"":",hwdownload,format=p010le")+",showinfo[vout]";
        }else{
            prefix=actual.GetRange(0,f);
            const string cuda=",hwupload=derive_device=cuda";
            if(!cpu){
                if(graph.IndexOf(cuda,StringComparison.Ordinal)<0||graph.IndexOf(cuda,StringComparison.Ordinal)!=graph.LastIndexOf(cuda,StringComparison.Ordinal))
                    throw new InvalidOperationException("R11 expected exactly one CUDA boundary");
                graph=graph.Replace(cuda,",hwdownload,format=p010le");
            }
            if(!graph.EndsWith("[vout]",StringComparison.Ordinal))throw new InvalidOperationException("R11 graph output boundary");
            graph=graph.Substring(0,graph.Length-6)+",showinfo[vout]";
        }
        // Do not replace the Plate input duration, and do not impose a new frame cap.
        prefix.InsertRange(0,new[]{"-nostdin","-loglevel","info"});
        prefix.AddRange(new[]{"-filter_complex",graph,"-map","[vout]","-an","-sn","-dn","-fps_mode:v","passthrough"});
        if(!early&&!uncapped){
            for(int i=f+2;i+1<actual.Count;i++)if(actual[i]=="-t"){
                prefix.Add("-t");prefix.Add(actual[i+1]);break;
            }
        }
        prefix.AddRange(new[]{"-f","null","-"});
        return prefix;
    }
    static void R11Trace(string ffmpeg,string cwd,string root,List<string> args,string name){
        string log=Path.Combine(root,name+".log");
        File.WriteAllLines(Path.Combine(root,name+".args.txt"),args.ToArray());
        string status;
        try{
            using(var writer=new StreamWriter(log,false,new System.Text.UTF8Encoding(false)))
            using(var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(200))){
                writer.AutoFlush=true;
                Action<string> sink=delegate(string line){lock(writer){writer.WriteLine(line);}};
                int rc=(int)Static("NativeLibraryTools","RunProcess",5).Invoke(null,new object[]{ffmpeg,args,cwd,timeout.Token,sink});
                status=rc==0?"PASS":"EXIT_"+rc.ToString(CultureInfo.InvariantCulture);
            }
        }catch(Exception e){status="FAIL "+e.GetBaseException().Message;}
        File.WriteAllText(Path.Combine(root,name+".status.txt"),status);
        Console.WriteLine("R11 "+name+" "+status);
    }
    static void R11TraceContract(){
        var args=new List<string>{"-i","video","-stream_loop","-1","-t","8.12","-i","plate","-stream_loop","-1","-i","texture","-filter_complex",
            "[0:v]hwupload[basevk];[1:v]hwupload[grainvk];[basevk][grainvk]blend_vulkan=all_mode=overlay[fgsfilm_gpu_video];[fgsfilm_gpu_video][2:v]libplacebo=inputs=2,hwupload=derive_device=cuda[vout]",
            "-map","[vout]","-c:v","hevc_nvenc","-r","50","-fps_mode:v","cfr","-t","8.12","out.mkv"};
        string frozen=String.Join("|",args.ToArray());
        var early=R11TraceArguments(args,true,false);
        var final=R11TraceArguments(args,false,false);
        if(early.Contains("texture")||!early.Contains("plate")||early.FindAll(x=>x=="-t").Count!=1||
            final.FindAll(x=>x=="-t").Count!=2||final.Contains("cfr")||final.Contains("-r")||final.Contains("hevc_nvenc")||
            !early[early.IndexOf("-filter_complex")+1].EndsWith("hwdownload,format=p010le,showinfo[vout]")||
            !final[final.IndexOf("-filter_complex")+1].EndsWith("hwdownload,format=p010le,showinfo[vout]")||
            frozen!=String.Join("|",args.ToArray()))
            throw new Exception("R11 raw trace argument contract");
        var cpu=new List<string>(args);
        cpu[cpu.IndexOf("-filter_complex")+1]="[0:v]hwupload[basevk];[1:v]hwupload[grainvk];[basevk][grainvk]blend_vulkan=all_mode=overlay,hwdownload,format=p010le[fgsfilm_src];[fgsfilm_src][2:v]overlay[vout]";
        var cpuTrace=R11TraceArguments(cpu,true,true);
        if(!cpuTrace[cpuTrace.IndexOf("-filter_complex")+1].EndsWith("hwdownload,format=p010le,showinfo[vout]"))throw new Exception("R11 CPU trace contract");
        var gated=new List<string>(args);
        gated[gated.IndexOf("-filter_complex")+1]="[0:v]format=p010le"+R11ClockSplit+
            ";[1:v]hwupload[grainvk];[basevk][grainvk]blend_vulkan=all_mode=overlay:all_opacity=0.80"+R11Guard+
            "[fgsfilm_gpu_video];[fgsfilm_clock_src]scale=2:2,format=rgba[fgsfilm_clock];[2:v]format=rgba[fgsfilm_texture];"+
            "[fgsfilm_texture][fgsfilm_clock]overlay=x=main_w:shortest=1:format=rgb,format=rgba,hwupload[fgsfilm_gpu_png];"+
            "[fgsfilm_gpu_video][fgsfilm_gpu_png]libplacebo=inputs=2,hwupload=derive_device=cuda[vout]";
        string fixedGraph=gated[gated.IndexOf("-filter_complex")+1];
        CheckR11FixedGraph(fixedGraph,false,false);
        var earlyFixed=R11TraceArguments(gated,true,false,true);
        var fullFixed=R11TraceArguments(gated,false,false,true);
        if(earlyFixed[earlyFixed.IndexOf("-filter_complex")+1].Contains("[fgsfilm_clock_src]")||
            !earlyFixed[earlyFixed.IndexOf("-filter_complex")+1].Contains(R11Guard)||
            !fullFixed[fullFixed.IndexOf("-filter_complex")+1].Contains(R11ClockSplit)||
            fullFixed.FindAll(x=>x=="-t").Count!=1||
            gated.FindAll(x=>x=="-t").Count!=2)
            throw new Exception("R11 fixed raw probe clock/uncapped duration contract");
        foreach(string bad in new[]{fixedGraph.Replace(R11Guard,""),fixedGraph.Replace(R11Guard,R11Guard+R11Guard),
                                    fixedGraph.Replace(R11ClockSplit,",hwupload[basevk]")}){
            bool rejected=false;try{CheckR11FixedGraph(bad,false,false);}catch(InvalidOperationException){rejected=true;}
            if(!rejected)throw new Exception("R11 malformed fixed graph accepted");
        }
        Console.WriteLine("PASS R11 raw boundary, source clock, original command immutability and uncapped probe contract (no GPU)");
    }

    static void ConfigureR12Svp(object snapshot){
        // Match shipping SDR defaults; Build includes empty snapshot values instead of omitting keys.
        Set(snapshot,"SvpAnalyse","ENCODEGUI");Set(snapshot,"SvpAlgo","13");
        Set(snapshot,"SvpSceneMode","0");Set(snapshot,"SvpMaskArea","100");
    }
    static void CheckR13PlateGraph(IList<string> a,bool merged){
        var av=new List<string>(a);int f=av.IndexOf("-filter_complex");string g=av[f+1];
        const string blend="[basevk][grainvk]blend_vulkan=all_mode=overlay:all_opacity=";
        int b=g.IndexOf(blend,StringComparison.Ordinal),guard=g.IndexOf(R11Guard,StringComparison.Ordinal);
        bool moving=g.Contains("[fgsart]libplacebo=inputs=1:");
        bool clock=moving?g.IndexOf(",hwupload,split=2[basevk][fgsclock]",StringComparison.Ordinal)>=0&&
            g.IndexOf(",hwupload,split=2[basevk][fgsclock]",StringComparison.Ordinal)<b&&
            g.Contains("[fgsfilm_gpu_video]settb=AVTB[fgsexact];[fgsclock]settb=AVTB,scale_vulkan=")&&
            !g.Contains("[fgsfilm_gpu_video]settb=AVTB,split=2[fgsexact][fgsclock]"):
            !g.Contains(",hwupload,split=2[basevk][fgsclock]")&&g.Contains("[fgsfilm_gpu_video]settb=AVTB,split=2[fgsexact][fgsclock]");
        HdrRequire(clock&&b>=0&&guard==g.IndexOf(',',b)&&guard==g.LastIndexOf(R11Guard,StringComparison.Ordinal)&&
            g.Substring(guard).StartsWith(R11Guard+"[fgsfilm_gpu_video]",StringComparison.Ordinal)&&
            g.Contains("setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709")&&
            g.Contains("[2:v:0]trim=end_frame=1")&&g.Contains(":matrix=709:primaries=709:transfer=bt709:range=limited")&&
            g.Split(new[]{"overlay_vulkan="},StringSplitOptions.None).Length==3&&
            g.Contains("hwupload=derive_device=cuda")&&!g.Substring(guard).Contains("hwdownload")&&
            av[av.IndexOf("-init_hw_device")+1].Contains(",disable_multiplane=1")&&av.Contains("hevc_nvenc")&&av.Contains("0:a?")&&
            av[av.LastIndexOf("-color_range")+1]=="tv"&&av[av.LastIndexOf("-colorspace")+1]=="bt709"&&
            av[av.LastIndexOf("-color_trc")+1]=="bt709"&&av[av.LastIndexOf("-color_primaries")+1]=="bt709"&&
            !av.Contains("-r")&&av[av.IndexOf("-fps_mode:v")+1]=="passthrough"&&av[av.IndexOf("-enc_time_base:v")+1]=="filter"&&
            (!merged||av.Contains("-copyts")),"R13d actual Plate / immediate guard / exact region / SDR output / clock: "+g);
    }
    static void CheckR14GpuLutGraph(IList<string> a){
        var av=new List<string>(a);string g=av[av.IndexOf("-filter_complex")+1];
        int scale=g.IndexOf("libplacebo=w=1280:h=720",StringComparison.Ordinal),crop=g.IndexOf("crop=w=1264:h=696:x=8:y=12:exact=1",StringComparison.Ordinal);
        int lut=g.IndexOf(":lut_type=normalized:",StringComparison.Ordinal),border=g.IndexOf("[fgsfilm_gpu_video]",StringComparison.Ordinal);
        HdrRequire(scale>=0&&scale<crop&&crop<lut&&lut<border&&!g.Contains("lut3d=")&&!g.Contains("setpts=PTS-STARTPTS,hwupload,libplacebo=lut=")&&
            !g.Substring(lut).Contains("hwdownload")&&g.Contains("[fgsfilm_gpu_video]settb=AVTB,split=2[fgsexact][fgsclock]")&&
            g.Split(new[]{"overlay_vulkan="},StringSplitOptions.None).Length==3&&g.Contains("hwupload=derive_device=cuda")&&
            av.Contains("hevc_nvenc")&&av.Contains("0:a?")&&!av.Contains("-r")&&av[av.IndexOf("-enc_time_base:v")+1]=="filter"&&
            av[av.LastIndexOf("-color_range")+1]=="tv"&&av[av.LastIndexOf("-colorspace")+1]=="bt709"&&
            av[av.LastIndexOf("-color_primaries")+1]=="bt709"&&av[av.LastIndexOf("-color_trc")+1]=="bt709","R14 actual normalized LUT and exact region clock: "+g);
    }
    static bool R15kRoute(string route){return route=="r15k-pc-grade-digital-cpu"||route=="r15k-hdr-grade-digital-cpu"||route=="r15k-hdr-grade-digital-gpu";}
    static void SetupR15mSubtitles(string root,IDictionary<string,string> state){
        string subtitle=Path.Combine(root,"R15m test & ( ) ^ % !.srt");
        File.WriteAllText(subtitle,"1\r\n00:00:00,500 --> 00:00:02,500\r\nFGS R15m - FIRST\r\n\r\n2\r\n00:00:03,500 --> 00:00:06,500\r\nFGS R15m - SECOND\r\n",new System.Text.UTF8Encoding(false));
        state["FG_SUBTITLE"]="1";state["FG_SUB_MODE"]="EXTERNAL";state["FG_SUB_PATH"]=subtitle;
        state["FG_SUB_FONT"]="Arial";state["FG_SUB_FONT_SIZE"]="58";state["FG_SUB_MARGINV"]="60";
    }
    static void CheckR15mGraph(IList<string> args,string route,bool merged){
        var av=new List<string>(args);int at=av.IndexOf("-filter_complex");HdrRequire(at>=0,"R15m missing filter graph");string g=av[at+1];
        int tone=g.IndexOf("libplacebo=tonemapping=",StringComparison.Ordinal);if(tone<0)tone=g.IndexOf("tonemap=tonemap=",StringComparison.Ordinal);
        int crop=g.IndexOf("crop=",StringComparison.Ordinal),lut=g.IndexOf(":lut_type=normalized:",StringComparison.Ordinal),
            down=g.IndexOf("hwdownload,format=p010le,format=yuv420p10le",StringComparison.Ordinal),sub=g.IndexOf("subtitles=filename=",StringComparison.Ordinal),
            upload=g.IndexOf(",format=p010le,hwupload[fgsfilm_gpu_video]",StringComparison.Ordinal),
            clock=g.IndexOf("[fgsfilm_gpu_video]settb=AVTB,split=2[fgsexact][fgsclock]",StringComparison.Ordinal);
        HdrRequire(crop>=0&&lut>crop&&down>lut&&sub>down&&upload>sub&&clock>upload&&g.Split(new[]{"subtitles=filename="},StringSplitOptions.None).Length==2&&
            !g.Substring(sub,upload-sub).Contains("setpts=")&&!g.Substring(upload).Contains("hwdownload")&&
            g.Contains("libplacebo=lut=")&&!g.Contains("lut3d=")&&g.Split(new[]{"overlay_vulkan="},StringSplitOptions.None).Length==3&&
            g.Contains("hwupload=derive_device=cuda")&&av.Contains("hevc_nvenc")&&av.Contains("main10")&&av.Contains("0:a?")&&
            av[av.IndexOf("-fps_mode:v")+1]=="passthrough"&&av[av.IndexOf("-enc_time_base:v")+1]=="filter",
            "R15m HDR tone -> geometry -> GPU Normalized LUT -> 10-bit libass -> Expand: "+g);
        if(merged)HdrRequire(tone>=0&&tone<crop&&av.Contains("-copyts"),"R15m merged tone map/source timeline before subtitle graph");
        HdrRequire(av[av.LastIndexOf("-color_range")+1]=="tv"&&av[av.LastIndexOf("-color_primaries")+1]=="bt709"&&
            av[av.LastIndexOf("-color_trc")+1]=="bt709"&&av[av.LastIndexOf("-colorspace")+1]=="bt709","R15m BT.709 TV output signal");
    }
    static void CheckR15kGraph(IList<string> args,string route,string transfer,bool merged){
        if(route.Contains("-hdr-")){
            if(route.EndsWith("-gpu"))CheckR15gGraph(args,"r15g-hdr-digital-sdr",transfer,merged);
            else CheckR15fGraph(args,"r15f-hdr-digital-sdr",transfer,merged,false);
            return;
        }
        CheckR15Graph(args,"r15-sdr-pc-digital",transfer,merged);
        string g=args[args.IndexOf("-filter_complex")+1];
        int crop=g.IndexOf("crop=",StringComparison.Ordinal),rgb=g.IndexOf("zscale=matrixin=bt709:matrix=gbr:rangein=pc:range=pc",StringComparison.Ordinal),
            lut=g.IndexOf("lut3d=",StringComparison.Ordinal),yuv=g.IndexOf("zscale=matrixin=gbr:matrix=bt709:rangein=pc:range=pc",StringComparison.Ordinal),
            grain=g.IndexOf(":custom_shader_path=__FGS_G05D_",StringComparison.Ordinal);
        HdrRequire(crop>=0&&crop<rgb&&rgb<lut&&lut<yuv&&yuv<grain&&g.Substring(yuv,grain-yuv).Contains("format=yuv420p,hwupload,libplacebo=")&&
            !g.Substring(crop,grain-crop).Contains("setpts=")&&!g.Contains(":lut_type=normalized:"),"R15k explicit PC CPU LUT / G05d 8-bit boundary: "+g);
    }
    static bool R15jRoute(string route){return route=="r15j-pc-grade-plate-cpu"||route=="r15j-pc-grade-digital-gpu"||route=="r15j-tv-grade-digital-cpu";}
    static bool R15jPlate(string route){return route=="r15j-pc-grade-plate-cpu";}
    static void CheckR15jGraph(IList<string> args,string route){
        if(!R15jPlate(route)){
            if(route.EndsWith("-gpu"))CheckR15gGraph(args,"r15g-sdr-pc-digital-gpu","bt709",false);
            else CheckR15fGraph(args,"r15f-sdr-digital-lut","bt709",false,false);
            return;
        }
        CheckR15cGraph(args,"r15j-pc-grade-plate-cpu","bt709",false,true,true);
        string g=args[args.IndexOf("-filter_complex")+1];
        int crop=g.IndexOf("crop=",StringComparison.Ordinal),rgb=g.IndexOf("zscale=matrixin=bt709:matrix=gbr:rangein=pc:range=pc",StringComparison.Ordinal),
            lut=g.IndexOf("lut3d=",StringComparison.Ordinal),yuv=g.IndexOf("zscale=matrixin=gbr:matrix=bt709:rangein=pc:range=pc",StringComparison.Ordinal);
        HdrRequire(crop>=0&&crop<rgb&&rgb<lut&&lut<yuv&&!g.Substring(rgb,yuv-rgb).Contains("setpts=")&&!g.Contains(":lut_type=normalized:"),"R15j explicit PC CPU LUT before Plate: "+g);
    }
    static bool R15iRoute(string route){return route=="r15i-pc-grade-cpu"||route=="r15i-pc-grade-plate-gpu"||route=="r15i-601-lut-cpu";}
    static bool R15iPlate(string route){return route=="r15i-pc-grade-plate-gpu";}
    static void CheckR15iGraph(IList<string> args,string route,object m){
        if(R15iPlate(route)){CheckR15cGraph(args,"r15c-sdr-plate-gpu","bt709",false,true);return;}
        var av=new List<string>(args);int at=av.IndexOf("-filter_complex");HdrRequire(at>=0,"R15i missing graph");string g=av[at+1];
        string range=(string)Static("G04cLutCore","RangeCode",1).Invoke(null,new[]{m}),matrix=R15dTag(m,"ColorSpace"),prim=R15dTag(m,"ColorPrimaries"),trc=R15dTag(m,"ColorTransfer");
        int crop=g.IndexOf("crop=",StringComparison.Ordinal),rgb=g.IndexOf("zscale=matrixin="+matrix+":matrix=gbr:rangein="+range+":range=pc",StringComparison.Ordinal),lut=g.IndexOf("lut3d=",StringComparison.Ordinal),
            yuv=g.IndexOf("zscale=matrixin=gbr:matrix="+matrix+":rangein=pc:range="+range,StringComparison.Ordinal),picture=g.IndexOf("[fgsfilm_gpu_video]",StringComparison.Ordinal);
        HdrRequire(crop>=0&&crop<rgb&&rgb<lut&&lut<yuv&&yuv<picture&&!g.Substring(rgb,picture-rgb).Contains("setpts=")&&
            g.Contains("[fgsfilm_gpu_video]settb=AVTB,split=2[fgsexact][fgsclock]")&&g.Split(new[]{"overlay_vulkan="},StringSplitOptions.None).Length==3&&
            g.Contains("hwupload=derive_device=cuda")&&!g.Substring(picture).Contains("hwdownload")&&!g.Contains(":lut_type=normalized:")&&
            av.Contains("hevc_nvenc")&&av.Contains("main10")&&av.Contains("0:a?")&&!av.Contains("-r")&&av[av.IndexOf("-fps_mode:v")+1]=="passthrough"&&av[av.IndexOf("-enc_time_base:v")+1]=="filter",
            "R15i explicit matrix/range LUT and region graph: "+g);
        HdrRequire(av[av.LastIndexOf("-color_range")+1]==range&&av[av.LastIndexOf("-color_primaries")+1]==prim&&av[av.LastIndexOf("-color_trc")+1]==trc&&av[av.LastIndexOf("-colorspace")+1]==matrix,"R15i actual output signal");
        if((bool)Read(m,"IsInterlaced"))HdrRequire(g.IndexOf("bwdif_cuda=",StringComparison.Ordinal)>=0&&g.IndexOf("bwdif_cuda=",StringComparison.Ordinal)<crop,"R15i Bob before geometry/LUT");
    }
    static readonly string[] R16cRoutes=new[]{"r16c-601-digital","r16c-601-digital-expand","r16c-601-lut-sub","r16c-601-plate-sub","r16c-601-digital-sub","r16c-601-lut-sub-expand","r16c-601-plate-sub-expand","r16c-601-digital-sub-expand"};
    static bool R16cRoute(string route){return Array.IndexOf(R16cRoutes,route)>=0;}
    static bool R16cDigital(string route){return R16cRoute(route)&&route.Contains("-digital");}
    static bool R16cSubtitle(string route){return R16cRoute(route)&&route.Contains("-sub");}
    static bool R16bRoute(string route){return route=="r16b-601-plate"||route=="r16b-601-lut-expand"||route=="r16b-601-plate-expand"||R16cRoute(route);}
    static bool R16bPlate(string route){return route=="r16b-601-plate"||route=="r16b-601-plate-expand"||R16cRoute(route)&&route.Contains("-plate");}
    static bool R16bExpand(string route){return route=="r16b-601-lut-expand"||route=="r16b-601-plate-expand"||R16cRoute(route)&&route.EndsWith("-expand",StringComparison.Ordinal);}
    static void ConfigureR16b(IDictionary<string,string> s,string route){
        s["FG_HDR_POLICY"]="AUTO";s["FG_GRAIN_ENABLED"]=R16bPlate(route)||R16cDigital(route)?"1":"0";s["FG_GRAIN_ENGINE"]=R16cDigital(route)?"PROCEDURAL":"NATIVE";
        s["FG_LUT_PROCESSING_MODE"]="GPU";s["FG_COLOR_ENABLED"]="0";s["FG_SUBTITLE"]="0";s["FG_SVP_INTERPOLATE"]="0";s["FG_FPS_MODE"]="SOURCE";s["FG_DEINTERLACE"]="OFF";
        // Use identical naming/strength inputs in L1 and the real runtime adapter.
        s["FG_GRAIN_PLATE_STRENGTH"]="80";s["FG_PROC_STRENGTH"]="55";
        s.Remove("FG_COLOR_GRADE");s.Remove("FG_COLOR_GRADE_BASE_LUT");
        s["FG_FILM_BORDER_MODE"]=R16bExpand(route)?"CLASSIC_WEAVE":"OFF";s["FG_FILM_BORDER_EXPAND_PX"]=R16bExpand(route)?"48":"0";
        s["FG_FILM_BORDER_AMP"]="1";s["FG_FILM_BORDER_SPEED"]="1";s["FG_FILM_BORDER_FREQUENCY"]="1";
        s["FG_RESIZE_MODE"]=R16bExpand(route)?"720":"OFF";s["FG_RESIZE_ALGORITHM"]="LANCZOS";
        s["FG_CINEMATIC_FRAME"]=R16bExpand(route)?"1":"0";s["FG_FRAME_MODE"]="CROP";s["FG_CINEMATIC_BARS"]="0";
        s["FG_RESIZE_CROP_AFTER"]="true";s["FG_RESIZE_CROP_MARGINS"]="8,12,8,12";
    }
    static void SetupR16cSubtitles(string root,IDictionary<string,string> s){
        SetupR15mSubtitles(root,s);
        File.WriteAllText(s["FG_SUB_PATH"],"1\r\n00:00:00,500 --> 00:00:01,500\r\nFGS 601 FIRST\r\n\r\n2\r\n00:00:02,000 --> 00:00:03,500\r\nFGS 601 SECOND\r\n",new System.Text.UTF8Encoding(false));
        s["FG_SUB_PRIMARY_HEX"]="FFD040";s["FG_SUB_BORDER_HEX"]="000000";
    }
    static bool R16NameMatches(string stem,string route){
        bool expand=R16bExpand(route),subtitle=R16cSubtitle(route),plate=R16bPlate(route),digital=R16cDigital(route);
        bool subToken=stem.EndsWith("_SUB",StringComparison.Ordinal)||stem.Contains("_SUB_");
        return stem.Contains("_LUT_")&&stem.Contains("_EXPNAT")==expand&&
            ((expand||subtitle)?stem.Contains("_G_"):stem.EndsWith("_G",StringComparison.Ordinal))&&
            stem.Contains("_STR80")==plate&&stem.Contains("_FG_")==(plate||digital)&&
            stem.Contains("_FG_DG55")==digital&&!stem.Contains("_CC_")&&subToken==subtitle;
    }
    static void CheckR16bGraph(IList<string> args,string route,object m,bool actual){
        var av=new List<string>(args);int at=av.IndexOf("-filter_complex");HdrRequire(at>=0,"R16b missing graph");string g=av[at+1];
        string range=(string)Static("G04cLutCore","RangeCode",1).Invoke(null,new[]{m}),levels=range=="pc"?"full":"limited";
        string matrix=R15dTag(m,"ColorSpace"),prim=R15dTag(m,"ColorPrimaries"),trc=R15dTag(m,"ColorTransfer");
        string signal="setparams=range="+levels+":color_primaries="+prim+":color_trc="+trc+":colorspace="+matrix;
        int lut=g.IndexOf(":lut_type=normalized:",StringComparison.Ordinal),blend=g.IndexOf("blend_vulkan=all_mode=overlay:",StringComparison.Ordinal);
        bool plate=R16bPlate(route),expand=R16bExpand(route),digital=R16cDigital(route),subtitle=R16cSubtitle(route);
        int dg=g.IndexOf(":custom_shader_path=__FGS_G05D_",StringComparison.Ordinal),sub=g.IndexOf("subtitles=filename=",StringComparison.Ordinal);
        int effect=digital?dg:plate?blend:lut;
        HdrRequire((dg>=0)==digital&&(!digital||dg>lut&&g.Substring(lut,dg-lut).Contains("hwdownload,format=p010le,format=yuv420p,hwupload,libplacebo=format=p010le")),"R16c grain quantization: "+g);
        HdrRequire((sub>=0)==subtitle&&(!subtitle||sub>effect&&g.Split(new[]{"subtitles=filename="},StringSplitOptions.None).Length==2&&g.Substring(effect,sub-effect).Contains("hwdownload,format=p010le")&&g.Substring(sub).Contains(",format=p010le,hwupload")),"R16c subtitle ordering: "+g);
        HdrRequire((matrix=="smpte170m"||matrix=="bt470bg")&&lut>0&&g.IndexOf(signal,StringComparison.Ordinal)<lut&&g.Contains(signal)&&
            g.Contains(":lut_type=normalized:format=p010le:colorspace="+matrix+":range="+levels+":color_primaries="+prim+":color_trc="+trc)&&
            !g.Contains("lut3d=")&&(digital||subtitle||!g.Substring(lut).Contains("hwdownload"))&&(!actual?g.EndsWith(",hwupload=derive_device=cuda[vout]",StringComparison.Ordinal):System.Text.RegularExpressions.Regex.IsMatch(g,@",hwupload=derive_device=cuda,setpts=PTS-STARTPTS\+[0-9]+(?:\.[0-9]+)?/TB\[vout\]$"))&&
            (blend>=0)==plate&&(!plate||blend>lut)&&av.Contains("hevc_nvenc")&&av.Contains("main10")&&av.Contains("0:a?")&&!av.Contains("-pix_fmt"),
            "R16b source domain LUT, Plate and CUDA transport: "+g);
        HdrRequire(av[av.LastIndexOf("-color_range")+1]==range&&av[av.LastIndexOf("-colorspace")+1]==matrix&&av[av.LastIndexOf("-color_primaries")+1]==prim&&av[av.LastIndexOf("-color_trc")+1]==trc,"R16b output tags");
        if(actual)HdrRequire(av.Contains("-copyts")&&av.Contains("-itsoffset")&&!av.Contains("-r")&&av[av.IndexOf("-fps_mode:v")+1]=="passthrough","R16b actual ordinary source timeline");
        if(expand){
            int scale=g.IndexOf("libplacebo=w=",StringComparison.Ordinal),crop=g.IndexOf("crop=",StringComparison.Ordinal),picture=g.IndexOf("[fgsfilm_gpu_video]",StringComparison.Ordinal);
            string clock=plate?"[fgsfilm_gpu_video]settb=AVTB[fgsexact];[fgsclock]settb=AVTB":"[fgsfilm_gpu_video]settb=AVTB,split=2[fgsexact][fgsclock]";
            HdrRequire(scale>=0&&crop>scale&&lut>crop&&picture>(subtitle?sub:effect)&&!g.Substring(picture).Contains("hwdownload")&&g.IndexOf(signal,StringComparison.Ordinal)<scale&&
                g.Contains(clock)&&g.Split(new[]{"overlay_vulkan="},StringSplitOptions.None).Length==3&&
                g.Contains(":matrix="+matrix+":primaries="+prim+":transfer="+trc+":range="+levels)&&
                g.Contains(":color_primaries="+prim+":colorspace="+matrix+":color_trc="+trc+":range="+levels)&&
                !av.Contains("-r")&&av[av.IndexOf("-fps_mode:v")+1]=="passthrough"&&av[av.IndexOf("-enc_time_base:v")+1]=="filter",
                "R16b actual source-domain texture/geometry/clock: "+g);
            if(plate)HdrRequire(g.Contains(",split=2[basevk][fgsclock]")&&g.Contains("isnan(prev_selected_pts)+gt(pts,prev_selected_pts)"),"R16b independent artwork clock");
            if(actual)HdrRequire(av.Contains("-copyts")&&av.Contains("-itsoffset"),"R16b actual source timeline");
        }else HdrRequire(!g.Contains("overlay_vulkan=")&&!g.Contains("[fgsfilm_gpu_video]"),"R16b ordinary Plate must not add border");
    }
    static bool R15mRoute(string route){return route=="r15m-hdr-grade-gpu-sub";}
    static bool R15nRoute(string route){return route=="r15n-sdr-lut-sub"||route=="r15n-sdr-plate-sub"||route=="r15n-sdr-digital-sub";}
    static bool R15nPlate(string route){return route=="r15n-sdr-plate-sub";}
    static bool R15nDigital(string route){return route=="r15n-sdr-digital-sub";}
    static void CheckR15nGraph(IList<string> args,string route,bool actual){
        var av=new List<string>(args);int at=av.IndexOf("-filter_complex");HdrRequire(at>=0,"R15n missing graph");string g=av[at+1];
        int crop=g.IndexOf("crop=",StringComparison.Ordinal),lut=g.IndexOf(":lut_type=normalized:",StringComparison.Ordinal),
            plate=g.IndexOf("blend_vulkan=all_mode=overlay:",StringComparison.Ordinal),dg=g.IndexOf(":custom_shader_path=__FGS_G05D_",StringComparison.Ordinal),
            down=g.IndexOf("hwdownload,format=p010le,format=yuv420p10le",StringComparison.Ordinal),sub=g.IndexOf("subtitles=filename=",StringComparison.Ordinal),
            upload=g.IndexOf(",format=p010le,hwupload[fgsfilm_gpu_video]",StringComparison.Ordinal);
        int effect=R15nPlate(route)?plate:R15nDigital(route)?dg:lut;
        string pictureClock=R15nPlate(route)?"[fgsfilm_gpu_video]settb=AVTB[fgsexact];[fgsclock]settb=AVTB":"[fgsfilm_gpu_video]settb=AVTB,split=2[fgsexact][fgsclock]";
        int clock=g.IndexOf(pictureClock,StringComparison.Ordinal);
        HdrRequire(crop>=0&&lut>crop&&effect>=lut&&down>effect&&sub>down&&upload>sub&&clock>upload&&
            (plate>=0)==R15nPlate(route)&&(dg>=0)==R15nDigital(route)&&g.Split(new[]{"subtitles=filename="},StringSplitOptions.None).Length==2&&
            !g.Contains("lut3d=")&&!g.Substring(upload).Contains("hwdownload")&&g.Split(new[]{"overlay_vulkan="},StringSplitOptions.None).Length==3&&
            g.Contains("hwupload=derive_device=cuda")&&av.Contains("hevc_nvenc")&&av.Contains("main10")&&av.Contains("0:a?")&&
            av[av.IndexOf("-fps_mode:v")+1]=="passthrough"&&av[av.IndexOf("-enc_time_base:v")+1]=="filter",
            "R15n completed LUT/effect -> 10-bit libass -> exact Expand: "+g);
        if(R15nPlate(route))HdrRequire(g.Contains(",split=2[basevk][fgsclock]")&&g.Contains("isnan(prev_selected_pts)+gt(pts,prev_selected_pts)")&&
            g.IndexOf(",split=2[basevk][fgsclock]",StringComparison.Ordinal)<plate,"R15n independent Plate/artwork clock");
        if(R15nDigital(route))HdrRequire(g.Substring(lut,dg-lut).Contains(",hwdownload,format=p010le,format=yuv420p,hwupload,libplacebo=format=p010le:"),"R15n G05d existing quantization boundary");
        if(actual)HdrRequire(av.Contains("-copyts")&&av.Contains("-itsoffset")&&!av.Contains("-r"),"R15n source A/V timeline");
        HdrRequire(av[av.LastIndexOf("-color_range")+1]=="tv"&&av[av.LastIndexOf("-color_primaries")+1]=="bt709"&&av[av.LastIndexOf("-color_trc")+1]=="bt709"&&av[av.LastIndexOf("-colorspace")+1]=="bt709","R15n BT.709 TV output");
    }
    static bool R15lRoute(string route){return route=="r15l-hdr-grade-lut-gpu"||route=="r15l-hdr-grade-plate-gpu";}
    static bool R15hRoute(string route){return route=="r15h-hdr-lut-gpu"||route=="r15h-hdr-plate-gpu"||route=="r15h-hdr-pc-plate-preserve"||R15lRoute(route);}
    static bool R15hPlate(string route){return R15hRoute(route)&&route!="r15h-hdr-lut-gpu"&&route!="r15l-hdr-grade-lut-gpu";}
    static void CheckR15hGraph(IList<string> args,string route,string transfer,bool merged){
        bool preserve=route.EndsWith("-preserve");
        if(R15hPlate(route))CheckR15cGraph(args,preserve?"r15c-hdr-plate-preserve":"r15c-sdr-plate-gpu",transfer,merged,preserve);
        else {
            var av=new List<string>(args);string graph=av[av.IndexOf("-filter_complex")+1];
            int scale=graph.IndexOf("libplacebo=w=",StringComparison.Ordinal),cut=graph.IndexOf("crop=",StringComparison.Ordinal);
            int normalized=graph.IndexOf(":lut_type=normalized:",StringComparison.Ordinal),picture=graph.IndexOf("[fgsfilm_gpu_video]",StringComparison.Ordinal);
            HdrRequire(scale>=0&&scale<cut&&cut<normalized&&normalized<picture&&!graph.Contains("lut3d=")&&
                !graph.Substring(cut,picture-cut).Contains("setpts=PTS-STARTPTS")&&!graph.Substring(normalized).Contains("hwdownload")&&
                graph.Contains("[fgsfilm_gpu_video]settb=AVTB,split=2[fgsexact][fgsclock]")&&
                graph.Split(new[]{"overlay_vulkan="},StringSplitOptions.None).Length==3&&graph.Contains("hwupload=derive_device=cuda")&&
                av.Contains("hevc_nvenc")&&av.Contains("main10")&&av.Contains("0:a?")&&!av.Contains("-pix_fmt")&&!av.Contains("-r")&&
                av[av.IndexOf("-fps_mode:v")+1]=="passthrough"&&av[av.IndexOf("-enc_time_base:v")+1]=="filter"&&
                av[av.LastIndexOf("-color_range")+1]=="tv"&&av[av.LastIndexOf("-colorspace")+1]=="bt709"&&
                av[av.LastIndexOf("-color_primaries")+1]=="bt709"&&av[av.LastIndexOf("-color_trc")+1]=="bt709","R15h normalized LUT and region clock: "+graph);
        }
        string g=args[args.IndexOf("-filter_complex")+1];
        int crop=g.IndexOf("crop=",StringComparison.Ordinal),lut=g.IndexOf(preserve?"lut3d=":":lut_type=normalized:",StringComparison.Ordinal);
        HdrRequire(crop>=0&&lut>crop,"R15h geometry before LUT");
        if(preserve){
            int clock=g.IndexOf(",split=2[basevk][fgsclock]",StringComparison.Ordinal);
            HdrRequire(clock>lut&&g.Substring(lut,clock-lut).Contains("range=full")&&
                g.Contains("range=full:color_primaries=bt2020:color_trc="+transfer+":colorspace=bt2020nc"),"R15h Preserve full-range code-domain Plate: "+g);
        }else{
            HdrRequire(g.Contains(":lut_type=normalized:format=p010le:colorspace=bt709:range=limited")&&
                !g.Substring(lut).Contains("hwdownload"),"R15h normalized LUT direct picture");
            if(merged){
                int tone=g.IndexOf("libplacebo=tonemapping=",StringComparison.Ordinal);if(tone<0)tone=g.IndexOf("tonemap=tonemap=",StringComparison.Ordinal);
                HdrRequire(tone>=0&&tone<crop&&args.Contains("-copyts"),"R15h tone before geometry");
            }
        }
    }
    static bool R15gRoute(string route){return route=="r15g-sdr-tv-digital-gpu"||route=="r15g-sdr-pc-digital-gpu"||route=="r15g-hdr-digital-sdr";}
    static void CheckR15gGraph(IList<string> args,string route,string transfer,bool merged){
        bool hdr=route=="r15g-hdr-digital-sdr",full=route=="r15g-sdr-pc-digital-gpu";
        CheckR15Graph(args,hdr?"r15-hdr-digital-sdr":full?"r15-sdr-pc-digital":"r15-sdr-digital",transfer,merged);
        string g=args[args.IndexOf("-filter_complex")+1];
        int crop=g.IndexOf("crop=",StringComparison.Ordinal),lut=g.IndexOf(":lut_type=normalized:",StringComparison.Ordinal),
            grain=g.IndexOf(":custom_shader_path=__FGS_G05D_",StringComparison.Ordinal);
        string signal="setparams=range="+(full?"full":"limited")+":color_primaries=bt709:color_trc=bt709:colorspace=bt709";
        HdrRequire(crop>=0&&lut>crop&&grain>lut&&g.IndexOf(signal,StringComparison.Ordinal)>=0&&g.IndexOf(signal,StringComparison.Ordinal)<crop&&
            g.Substring(lut,grain-lut).Contains(",hwdownload,format=p010le,format=yuv420p,hwupload,libplacebo=format=p010le:")&&
            !g.Substring(crop,grain-crop).Contains("setpts=PTS-STARTPTS")&&!g.Contains("lut3d=")&&
            g.Contains(":lut_type=normalized:format=p010le:colorspace=bt709:range="+(full?"full":"limited")),
            "R15g normalized LUT -> original quantization -> G05d and source clock: "+g);
        if(hdr&&merged){
            int tone=g.IndexOf("libplacebo=tonemapping=",StringComparison.Ordinal);if(tone<0)tone=g.IndexOf("tonemap=tonemap=",StringComparison.Ordinal);
            HdrRequire(tone>=0&&tone<crop,"R15g tone before geometry");
        }
    }
    static bool R15fRoute(string route){return route=="r15f-sdr-digital-lut"||route=="r15f-hdr-digital-sdr"||route=="r15f-hdr-pc-digital-preserve";}
    static void CheckR15fGraph(IList<string> args,string route,string transfer,bool merged,bool full=true){
        bool preserve=route.EndsWith("-preserve");
        string prior=preserve?(full?"r15-hdr-pc-digital-preserve":"r15-hdr-digital-preserve"):route.EndsWith("-sdr")?"r15-hdr-digital-sdr":"r15-sdr-digital";
        CheckR15Graph(args,prior,transfer,merged);
        string g=args[args.IndexOf("-filter_complex")+1];
        int crop=g.IndexOf("crop=",StringComparison.Ordinal),lut=g.IndexOf("lut3d=",StringComparison.Ordinal),
            grain=g.IndexOf(preserve?"[procbase];[procbase]split=3":":custom_shader_path=__FGS_G05D_",StringComparison.Ordinal);
        HdrRequire(crop>=0&&lut>crop&&grain>lut&&!g.Substring(crop,grain-crop).Contains("setpts=PTS-STARTPTS")&&(merged||!g.Contains("setpts=PTS-STARTPTS,"))&&!g.Contains(":lut_type=normalized:"),
            "R15f pre-grain geometry/CPU LUT/source clock: "+g);
        if(preserve)HdrRequire(g.IndexOf("lutyuv=y=",StringComparison.Ordinal)>crop&&g.IndexOf("lutyuv=y=",StringComparison.Ordinal)<lut,"R15f HDR CC before LUT");
        else if(merged&&route.EndsWith("-sdr")){
            int tone=g.IndexOf("libplacebo=tonemapping=",StringComparison.Ordinal);if(tone<0)tone=g.IndexOf("tonemap=tonemap=",StringComparison.Ordinal);
            HdrRequire(tone>=0&&tone<crop,"R15f HDR tone before geometry");
        }
    }
    static bool R15eRoute(string route){return route=="r15e-sdr-sub"||route=="r15e-hdr-sub-preserve"||route=="r15e-hdr-sub-sdr";}
    static void SetupR15eSubtitles(string root,IDictionary<string,string> state){
        string subtitle=Path.Combine(root,"R15e test & ( ) ^ % !.srt");
        File.WriteAllText(subtitle,"1\r\n00:00:00,000 --> 00:00:03,000\r\nFGS R15e - FIRST\r\n\r\n2\r\n00:00:03,500 --> 00:00:06,500\r\nFGS R15e - SECOND\r\n",new System.Text.UTF8Encoding(false));
        state["FG_SUBTITLE"]="1";state["FG_SUB_MODE"]="EXTERNAL";state["FG_SUB_PATH"]=subtitle;
        state["FG_SUB_FONT"]="Arial";state["FG_SUB_FONT_SIZE"]="58";state["FG_SUB_MARGINV"]="60";
    }
    static void CheckR15eGraph(IList<string> args,string route,string transfer,bool merged){
        var av=new List<string>(args);string g=av[av.IndexOf("-filter_complex")+1];
        bool preserve=route.EndsWith("-preserve");
        int crop=g.IndexOf("crop=",StringComparison.Ordinal),lut=g.IndexOf("lut3d=",StringComparison.Ordinal),sub=g.IndexOf("subtitles=filename=",StringComparison.Ordinal),picture=g.IndexOf("[fgsfilm_gpu_video]",StringComparison.Ordinal);
        HdrRequire(crop>=0&&lut>crop&&sub>lut&&sub<picture&&g.Split(new[]{"subtitles=filename="},StringSplitOptions.None).Length==2&&
            g.Substring(sub-21,21).EndsWith("format=yuv420p10le,",StringComparison.Ordinal)&&
            g.Contains("[fgsfilm_gpu_video]settb=AVTB,split=2[fgsexact][fgsclock]")&&g.Split(new[]{"overlay_vulkan="},StringSplitOptions.None).Length==3&&
            g.Contains("hwupload=derive_device=cuda")&&!g.Substring(picture).Contains("hwdownload")&&!g.Contains("fps=")&&!g.Contains("select=")&&
            av.Contains("hevc_nvenc")&&av.Contains("main10")&&av.Contains("0:a?")&&!av.Contains("-r")&&av[av.IndexOf("-fps_mode:v")+1]=="passthrough"&&av[av.IndexOf("-enc_time_base:v")+1]=="filter","R15e subtitle before Expand: "+g);
        string trc=preserve?transfer:"bt709";
        HdrRequire(av[av.LastIndexOf("-color_range")+1]=="tv"&&av[av.LastIndexOf("-color_trc")+1]==trc&&
            av[av.LastIndexOf("-color_primaries")+1]==(preserve?"bt2020":"bt709")&&av[av.LastIndexOf("-colorspace")+1]==(preserve?"bt2020nc":"bt709"),"R15e output signal");
        if(merged&&route.EndsWith("-sdr")){
            int gpu=g.IndexOf("libplacebo=tonemapping=",StringComparison.Ordinal),cpu=g.IndexOf("tonemap=tonemap=",StringComparison.Ordinal);
            int tone=gpu<0?cpu:cpu<0?gpu:Math.Min(gpu,cpu);
            HdrRequire(tone>=0&&tone<crop&&av.Contains("-copyts"),"R15e tone before subtitles: "+g);
        }
    }
    static bool R15dRoute(string route){return route=="r15d-pc-lut"||route=="r15d-pc-plate"||route=="r15d-601-geometry";}
    static string R15dTag(object m,string name){
        string v=(string)Read(m,name);
        return String.IsNullOrEmpty(v)||v=="unknown"||v=="unspecified"?"bt709":v;
    }
    static void CheckR15dGraph(IList<string> args,string route,object m){
        if(route=="r15d-pc-plate"){CheckR15cGraph(args,"r15c-sdr-plate-gpu","bt709",false,true);return;}
        var av=new List<string>(args);
        int at=av.IndexOf("-filter_complex");HdrRequire(at>=0,"R15d missing graph");string g=av[at+1];
        bool pcLut=route=="r15d-pc-lut",bob=(bool)Read(m,"IsInterlaced");
        string range=(string)Static("G04cLutCore","RangeCode",1).Invoke(null,new[]{m}),levels=range=="pc"?"full":"limited";
        string matrix=R15dTag(m,"ColorSpace"),prim=R15dTag(m,"ColorPrimaries"),trc=R15dTag(m,"ColorTransfer");
        int scale=g.IndexOf("libplacebo=w=",StringComparison.Ordinal),crop=g.IndexOf("crop=",StringComparison.Ordinal),picture=g.IndexOf("[fgsfilm_gpu_video]",StringComparison.Ordinal);
        string signal="setparams=range="+levels+":color_primaries="+prim+":color_trc="+trc+":colorspace="+matrix;
        HdrRequire(scale>=0&&crop>scale&&picture>crop&&g.IndexOf(signal,StringComparison.Ordinal)>=0&&g.IndexOf(signal,StringComparison.Ordinal)<scale&&
            g.Contains("[fgsfilm_gpu_video]settb=AVTB,split=2[fgsexact][fgsclock]")&&g.Split(new[]{"overlay_vulkan="},StringSplitOptions.None).Length==3&&
            g.Contains("hwupload=derive_device=cuda")&&!g.Substring(picture).Contains("hwdownload")&&!g.Contains("blend_vulkan")&&!g.Contains("lut3d=")&&
            av.Contains("hevc_nvenc")&&av.Contains("main10")&&av.Contains("0:a?")&&!av.Contains("-pix_fmt")&&!av.Contains("-r")&&
            av[av.IndexOf("-fps_mode:v")+1]=="passthrough"&&av[av.IndexOf("-enc_time_base:v")+1]=="filter","R15d geometry and region contract: "+g);
        HdrRequire(av[av.LastIndexOf("-color_range")+1]==range&&av[av.LastIndexOf("-color_primaries")+1]==prim&&av[av.LastIndexOf("-color_trc")+1]==trc&&av[av.LastIndexOf("-colorspace")+1]==matrix&&
            g.Contains(":matrix="+(pcLut?"709":matrix)+":primaries="+(pcLut?"709":prim)+":transfer="+trc+":range="+levels),"R15d output/source/artwork signal");
        if(pcLut){
            int lut=g.IndexOf(":lut_type=normalized:",StringComparison.Ordinal);
            HdrRequire(range=="pc"&&matrix=="bt709"&&lut>crop&&lut<picture&&!g.Substring(lut).Contains("hwdownload")&&
                g.Contains(":lut_type=normalized:format=p010le:colorspace=bt709:range=full")&&
                !g.Contains("setpts=PTS-STARTPTS,hwupload,libplacebo=lut="),"R15d PC normalized LUT");
        }else{
            HdrRequire((matrix=="smpte170m"||matrix=="bt470bg")&&!g.Contains(":lut_type=normalized:")&&
                (!bob||g.IndexOf("bwdif_cuda=",StringComparison.Ordinal)>=0&&g.IndexOf("bwdif_cuda=",StringComparison.Ordinal)<scale),"R15d explicit 601 geometry and Bob");
        }
    }
    static bool R15cRoute(string route){return route=="r15c-sdr-plate-gpu"||route=="r15c-hdr-plate-preserve"||route=="r15c-hdr-plate-sdr";}
    static void CheckR15cGraph(IList<string> a,string route,string transfer,bool merged,bool full=false,bool cpuFull=false){
        var av=new List<string>(a);string g=av[av.IndexOf("-filter_complex")+1];
        bool gpu=route.EndsWith("-gpu"),preserve=route.EndsWith("-preserve");
        int resize=g.IndexOf("libplacebo=w=",StringComparison.Ordinal),crop=g.IndexOf("crop=",StringComparison.Ordinal);
        int lut=g.IndexOf(gpu?":lut_type=normalized:":"lut3d=",StringComparison.Ordinal),
            clock=g.IndexOf(",split=2[basevk][fgsclock]",StringComparison.Ordinal),
            blend=g.IndexOf("[basevk][grainvk]blend_vulkan=",StringComparison.Ordinal);
        int guard=g.IndexOf(R11Guard,StringComparison.Ordinal);
        HdrRequire(resize>=0&&resize<crop&&crop<lut&&lut<clock&&clock<blend&&guard==g.IndexOf(',',blend)&&
            g.Substring(guard).StartsWith(R11Guard+"[fgsfilm_gpu_video]",StringComparison.Ordinal)&&
            g.Contains("[fgsfilm_gpu_video]settb=AVTB[fgsexact];[fgsclock]settb=AVTB,scale_vulkan=")&&
            !g.Contains("[fgsfilm_gpu_video]settb=AVTB,split=2[fgsexact][fgsclock]")&&
            g.Split(new[]{"overlay_vulkan="},StringSplitOptions.None).Length==3&&
            g.Contains("hwupload=derive_device=cuda")&&!g.Substring(clock).Contains("hwdownload")&&
            (!gpu||(!g.Contains("lut3d=")&&!g.Substring(lut).Contains("hwdownload")))&&
            av.Contains("hevc_nvenc")&&av.Contains("main10")&&av.Contains("0:a?")&&!av.Contains("-pix_fmt")&&!av.Contains("-r")&&
            av[av.IndexOf("-fps_mode:v")+1]=="passthrough"&&av[av.IndexOf("-enc_time_base:v")+1]=="filter"&&
            (!merged||av.Contains("-copyts")),"R15c geometry/LUT/Plate/independent clock/region: "+g);
        string trc=preserve?transfer:"bt709",prim=preserve?"bt2020":"bt709",matrix=preserve?"bt2020nc":"bt709";
        HdrRequire(av[av.LastIndexOf("-color_range")+1]==(full?"pc":"tv")&&av[av.LastIndexOf("-color_trc")+1]==trc&&
            av[av.LastIndexOf("-color_primaries")+1]==prim&&av[av.LastIndexOf("-colorspace")+1]==matrix&&
            g.Contains(":matrix="+(preserve?"2020_ncl":"709")+":primaries="+(preserve?"2020":"709")+":transfer="+trc+":range="+(full?"full":"limited"))&&
            (!full||preserve||cpuFull||g.Contains(":lut_type=normalized:format=p010le:colorspace=bt709:range=full")),"R15c/d signal/art/VUI");
    }
    static bool R15Mixed(string route){return route=="r15-hdr-mixed-preserve"||route=="r15-hdr-pc-mixed-preserve";}
    static bool R15HdrDigital(string route){return route=="r15-hdr-digital-preserve"||route=="r15-hdr-pc-digital-preserve";}
    static bool R15Route(string route){return R15Mixed(route)||R15HdrDigital(route)||route=="r15-hdr-digital-sdr"||route=="r15-sdr-digital"||route=="r15-sdr-pc-digital";}
    static void CheckR15Graph(IList<string> a,string route,string transfer,bool merged){
        var av=new List<string>(a);
        int at=av.IndexOf("-filter_complex");HdrRequire(at>=0&&at+1<av.Count,"R15 missing graph");
        string g=av[at+1];int picture=g.IndexOf("[fgsfilm_gpu_video]settb=AVTB,split=2[fgsexact][fgsclock]",StringComparison.Ordinal);
        HdrRequire(picture>0&&g.Split(new[]{"overlay_vulkan="},StringSplitOptions.None).Length==3&&
            g.Contains("hwupload=derive_device=cuda")&&!g.Substring(picture).Contains("hwdownload")&&!g.Contains("blend_vulkan")&&
            !g.Contains("fps=")&&!g.Contains("select=")&&av.Contains("hevc_nvenc")&&av.Contains("main10")&&av.Contains("0:a?")&&
            !av.Contains("-pix_fmt")&&!av.Contains("-r")&&av[av.IndexOf("-fps_mode:v")+1]=="passthrough"&&av[av.IndexOf("-enc_time_base:v")+1]=="filter","R15 exact region / encoder clock: "+g);
        bool preserve=route.EndsWith("-preserve"),full=route.Contains("-pc-");
        string range=full?"pc":"tv",levels=full?"full":"limited";
        string trc=preserve?transfer:"bt709",prim=preserve?"bt2020":"bt709",matrix=preserve?"bt2020nc":"bt709";
        HdrRequire(av[av.LastIndexOf("-color_range")+1]==range&&av[av.LastIndexOf("-color_trc")+1]==trc&&
            av[av.LastIndexOf("-color_primaries")+1]==prim&&av[av.LastIndexOf("-colorspace")+1]==matrix&&
            g.Contains(":matrix="+(preserve?"2020_ncl":"709")+":primaries="+(preserve?"2020":"709")+":transfer="+trc+":range="+levels),"R15 signal/art/VUI");
        string prefix=g.Substring(0,g.IndexOf("[fgsfilm_gpu_video]",StringComparison.Ordinal));
        if(preserve)HdrRequire(!prefix.Contains("libplacebo=tonemapping=")&&!prefix.Contains("tonemap=tonemap="),"R15 Preserve tone mapper prohibited");
        if(R15Mixed(route)){
            int crop=prefix.IndexOf("crop=",StringComparison.Ordinal),cc=prefix.IndexOf("lutyuv=y=",StringComparison.Ordinal),lut=prefix.IndexOf("lut3d=",StringComparison.Ordinal);
            HdrRequire(crop>=0&&cc>crop&&lut>cc&&prefix.Contains("matrixin=bt2020nc:matrix=gbr:rangein="+range+":range=pc")&&
                prefix.Contains("matrixin=gbr:matrix=bt2020nc:rangein=pc:range="+range)&&prefix.EndsWith("hwupload",StringComparison.Ordinal),"R15 HDR mixed geometry/color/LUT order: "+prefix);
        }else if(R15HdrDigital(route)){
            string black=full?"0":"64";
            HdrRequire(prefix.Contains("format=yuv420p10le[procbase]")&&prefix.Contains("[yb][alpha10]lut2=c0='"+black+"+(x-"+black+")*y/1023':d=10")&&
                prefix.Contains("[yout][ub][vb]mergeplanes=")&&prefix.EndsWith(",format=p010le,hwupload",StringComparison.Ordinal)&&!prefix.Contains("__FGS_G05D_")&&
                (!full||(prefix.Contains("scale=in_range=pc:out_range=tv")&&prefix.Substring(prefix.IndexOf("[yout][ub][vb]mergeplanes=",StringComparison.Ordinal)).Contains("setparams=range=pc:color_primaries=bt2020"))),"R15 original HDR luma and chroma: "+prefix);
        }else{
            int shader=prefix.IndexOf(":custom_shader_path=__FGS_G05D_",StringComparison.Ordinal);
            string device=av[av.IndexOf("-init_hw_device")+1];
            HdrRequire(shader>=0&&!prefix.Substring(shader).Contains("hwdownload")&&
                device.Split(new[]{"disable_multiplane=1"},StringSplitOptions.None).Length==2&&
                device.Split(new[]{"disable_host_image_copy=1"},StringSplitOptions.None).Length==2,"R15 G05d direct Vulkan shader and unique interop flags: "+prefix+" DEVICE="+device);
            if(full)HdrRequire(prefix.Contains("setparams=range=full:color_primaries=bt709:color_trc=bt709:colorspace=bt709"),"R15b PC G05d input signal");
            if(route=="r15-hdr-digital-sdr"&&merged)
                HdrRequire((prefix.Contains("libplacebo=tonemapping=")||prefix.Contains("tonemap=tonemap="))&&av.Contains("-copyts"),"R15 actual merged tone and source clock");
        }
    }
    static void CheckR21AiProducerArguments(IList<string> producer,string inputRange){
        HdrRequire(producer!=null&&producer.Contains("--vpp-nvvfx-framegen"),
            "R21 NVEncC AI frame generation producer");
        int colorRangeAt=producer.IndexOf("--colorrange");
        if(inputRange=="pc"){
            int colorSpaceAt=producer.IndexOf("--vpp-colorspace");
            HdrRequire(colorSpaceAt>=0&&colorSpaceAt+1<producer.Count&&producer[colorSpaceAt+1]=="range=full:limited"&&
                colorRangeAt>=0&&colorRangeAt+1<producer.Count&&producer[colorRangeAt+1]=="limited",
                "R21 PC full-to-limited normalization before AI");
        }else{
            HdrRequire(!producer.Contains("--vpp-colorspace")&&
                (colorRangeAt<0||(colorRangeAt+1<producer.Count&&producer[colorRangeAt+1]!="full")),
                "R21 TV source must remain limited without PC normalization");
        }
    }
    static void CheckR21AiGraph(IList<string> args,string route,object media,object stage){
        string inputRange=(string)Read(media,"ColorRange"),outputRange=inputRange;
        string levels=inputRange=="pc"?"full":"limited";
        int at=args.IndexOf("-filter_complex");
        HdrRequire(at>=0&&at+1<args.Count,"R21 AI graph missing");
        string graph=args[at+1];
        var av=new List<string>(args);
        HdrRequire(graph.Contains("setparams=range="+levels+":color_primaries=bt709:color_trc=bt709:colorspace=bt709"),
            "R21 AI Overlay final pixel range tag");
        HdrRequire(graph.Contains("libplacebo=inputs=2:")&&
            graph.Contains("hwupload=derive_device=cuda")&&!graph.Contains("overlay_vulkan="),
            "R21 AI Overlay requires the two-input Vulkan Classic Overlay -> CUDA graph, not Expand Canvas");
        int rangeAt=av.LastIndexOf("-color_range"),trcAt=av.LastIndexOf("-color_trc");
        int primariesAt=av.LastIndexOf("-color_primaries"),matrixAt=av.LastIndexOf("-colorspace");
        HdrRequire(rangeAt>=0&&rangeAt+1<av.Count&&av[rangeAt+1]==outputRange&&
            trcAt>=0&&trcAt+1<av.Count&&av[trcAt+1]=="bt709"&&
            primariesAt>=0&&primariesAt+1<av.Count&&av[primariesAt+1]=="bt709"&&
            matrixAt>=0&&matrixAt+1<av.Count&&av[matrixAt+1]=="bt709",
            "R21 AI Overlay encoder VUI");
        if(stage!=null){
            var producer=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{Read(stage,"PipeProducerArguments")});
            CheckR21AiProducerArguments(producer,inputRange);
        }
    }

    static bool R13Hdr(string route){return route=="r13-hlg-pc-preserve"||route=="r13-hlg-tv-sdr"||route=="r13-hlg-mixed-sdr";}
    static bool R12Mixed(string route){return route=="r12-mixed-bob"||route=="r12-mixed-svp"||route=="r13-hlg-mixed-sdr";}
    static bool R12601(string route){return route=="r12-601-tv"||route=="r12-601-pc"||route=="r14-pal-bob";}
    static bool R12Field(string route){return route=="r12-bob-cuda"||route=="r12-bob-vulkan"||route=="r12-bob-w3fdif"||route=="r12-mixed-bob"||route=="r14-pal-bob";}
    static bool R12Temporal(string route){return R12Field(route)||route=="r12-svp"||route=="r12-ai"||route=="r12-mixed-svp";}
    // Only routes which actually share the R12 observer may enter its graph checks.
    static bool UsesR12Observer(string route){return R12Temporal(route)||R12601(route)||R13Hdr(route)||route=="r14-gpu-expand"||R21AiOverlay(route);}
    const string R12PictureBoundary=",hwupload[fgsfilm_gpu_video]";
    static void CheckR12Graph(IList<string> a,string route){
        int at=a.IndexOf("-filter_complex");
        if(at<0||at+1>=a.Count)throw new InvalidOperationException("R12 missing graph");
        string g=a[at+1];int upload=g.IndexOf(R12PictureBoundary,StringComparison.Ordinal);
        string bob=route=="r12-bob-cuda"||route=="r12-mixed-bob"||route=="r14-pal-bob"?"bwdif_cuda=":route=="r12-bob-vulkan"?"bwdif_vulkan=":"w3fdif=";
        HdrRequire(upload>=0&&upload==g.LastIndexOf(R12PictureBoundary,StringComparison.Ordinal)&&
            g.Contains("[fgsfilm_gpu_video]settb=AVTB,split=2[fgsexact][fgsclock]")&&
            g.Split(new[]{"overlay_vulkan="},StringSplitOptions.None).Length==3&&
            g.Contains("hwupload=derive_device=cuda")&&!g.Substring(upload).Contains("hwdownload")&&
            !g.Contains("blend_vulkan")&&!g.Contains("fps=")&&!g.Contains("select="),"R12 processed picture, exact region and clock graph");
        HdrRequire(a.Contains("hevc_nvenc")&&a.IndexOf("-r")<0&&a.IndexOf("-fps_mode:v")>=0&&a[a.IndexOf("-fps_mode:v")+1]=="passthrough"&&
            a.IndexOf("-enc_time_base:v")>=0&&a.IndexOf("-enc_time_base:v")==new List<string>(a).LastIndexOf("-enc_time_base:v")&&
            a[a.IndexOf("-enc_time_base:v")+1]=="filter","R12 encoder clock contract");
        if(R12Field(route))HdrRequire(g.IndexOf(bob,StringComparison.Ordinal)>=0&&g.IndexOf(bob,StringComparison.Ordinal)<upload&&g.Contains("[1:v:0]")&&a.Contains("0:a?"),"R12 Bob and original audio mapping");
        else if(R12601(route)){
            string matrix=route=="r12-601-tv"?"smpte170m":"bt470bg",range=route.EndsWith("-tv")?"tv":"pc",levels=range=="tv"?"limited":"full";
            HdrRequire(g.Contains("[1:v:0]")&&a.Contains("0:a?")&&
                g.Contains("setparams=range="+levels+":color_primaries="+matrix+":color_trc=bt709:colorspace="+matrix)&&
                g.Contains(":matrix="+matrix+":primaries="+matrix+":transfer=bt709:range="+levels)&&
                a[new List<string>(a).LastIndexOf("-colorspace")+1]==matrix&&a[new List<string>(a).LastIndexOf("-color_primaries")+1]==matrix&&
                a[new List<string>(a).LastIndexOf("-color_trc")+1]=="bt709"&&a[new List<string>(a).LastIndexOf("-color_range")+1]==range,"R12 BT.601 artwork, original picture signal and encoder VUI");
        }
        else if(R13Hdr(route)){
            bool preserve=route.EndsWith("-preserve");
            string range=preserve?"pc":"tv",levels=preserve?"full":"limited",matrix=preserve?"bt2020nc":"bt709",prim=preserve?"bt2020":"bt709",trc=preserve?"arib-std-b67":"bt709";
            var av=new List<string>(a);
            HdrRequire(g.Contains("[1:v:0]")&&a.Contains("0:a?")&&
                g.Contains("setparams=range="+levels+":color_primaries="+prim+":color_trc="+trc+":colorspace="+matrix)&&
                g.Contains(":matrix="+(preserve?"2020_ncl":"709")+":primaries="+(preserve?"2020":"709")+":transfer="+trc+":range="+levels)&&
                av[av.LastIndexOf("-color_range")+1]==range&&av[av.LastIndexOf("-color_trc")+1]==trc&&
                av[av.LastIndexOf("-color_primaries")+1]==prim&&av[av.LastIndexOf("-colorspace")+1]==matrix&&
                av[av.IndexOf("-init_hw_device")+1].Contains(",disable_multiplane=1"),"R13 HDR output-domain picture/art/VUI and S4 interop");
        }
        else HdrRequire(a.Contains("pipe:0")&&a.Contains("1:a?")&&g.Contains("[2:v:0]"),"R12 producer, texture and original audio mapping");
        if(route=="r14-pal-bob"){
            var av=new List<string>(a);
            HdrRequire(g.Contains("setparams=range=limited:color_primaries=bt470m:color_trc=bt470m:colorspace=bt470bg")&&
                g.Contains(":matrix=bt470bg:primaries=bt470m:transfer=bt470m:range=limited")&&
                av[av.LastIndexOf("-color_range")+1]=="tv"&&av[av.LastIndexOf("-colorspace")+1]=="bt470bg"&&
                av[av.LastIndexOf("-color_primaries")+1]=="bt470m"&&av[av.LastIndexOf("-color_trc")+1]=="bt470m","R14 PAL actual graph and VUI");
        }
        if(R12Mixed(route)){
            int scale=g.IndexOf("libplacebo=w=1280:h=720",StringComparison.Ordinal),crop=g.IndexOf("crop=w=1264:h=696:x=8:y=12:exact=1",StringComparison.Ordinal),lut=g.IndexOf("lut3d=",StringComparison.Ordinal);
            HdrRequire(scale>=0&&scale<crop&&crop<lut&&lut<upload&&
                !g.Contains("setpts=PTS-STARTPTS,lut3d=")&&!g.Contains("setpts=PTS-STARTPTS,split=2[lutorig]"),"R12 actual Resize/Crop/LUT order and preserved picture clock; scale="+scale+" crop="+crop+" lut="+lut+" upload="+upload+" graph="+g);
        }
    }
    // R17d diagnostics use the actual prepared production graph; never encode or replace the EXE.
    static List<string> R17ClockCandidate(List<string> actual,bool bob){
        var av=new List<string>(actual);int f=av.IndexOf("-filter_complex");
        HdrRequire(f>=0&&f+1<av.Count,"R17d graph missing");
        string g=av[f+1];
        if(bob){
            const string a="setpts=PTS-STARTPTS,hwupload,split=2[basevk][fgsclock]";
            const string b="setpts=PTS-STARTPTS,hwupload";
            HdrRequire(g.Contains(a)&&g.Contains(b+"[grainvk]"),"R17d Bob clock boundaries");
            g=g.Replace(a,"setpts=PTS-STARTPTS,settb=AVTB,hwupload,split=2[basevk][fgsclock]")
               .Replace(b+"[grainvk]","setpts=PTS-STARTPTS,settb=AVTB,hwupload[grainvk]");
            const string move="[fgsmoved];[fgsmoved][fgsexact]overlay_vulkan=";
            HdrRequire(g.Contains(move),"R17d Bob artwork boundary");
            g=g.Replace(move,",settb=AVTB"+move);
        }else{
            const string gate="[fgsfilm_clock_src]scale=2:2,format=rgba[fgsfilm_clock];[1:v:0]format=rgba[fgsfilm_texture];[fgsfilm_texture][fgsfilm_clock]overlay=x=main_w:shortest=1:format=rgb,format=rgba";
            int size=av.IndexOf("-video_size");
            HdrRequire(size>=0&&size+1<f&&g.Contains(gate),"R17d Classic clock boundary");
            string[] wh=av[size+1].Split('x');int w,h;
            HdrRequire(wh.Length==2&&Int32.TryParse(wh[0],out w)&&Int32.TryParse(wh[1],out h),"R17d texture dimensions");
            g=g.Replace(gate,"[fgsfilm_clock_src]scale=2:2,format=rgba,scale="+wh[0]+":"+wh[1]+":flags=neighbor,colorchannelmixer=aa=0[fgsfilm_clock];"+
                "[1:v:0]trim=end_frame=1,setpts=PTS-STARTPTS,format=rgba[fgsfilm_texture];"+
                "[fgsfilm_clock][fgsfilm_texture]overlay=x=0:y=0:shortest=0:eof_action=repeat:repeatlast=1:format=rgb,format=rgba");
        }
        av[f+1]=g;return av;
    }
    static void R17ClockDiagContract(){
        var c=new List<string>{"-i","src","-stream_loop","-1","-video_size","1920x1080","-i","art","-filter_complex",
            "[0:v]split[fgsfilm_gpu_src][fgsfilm_clock_src];[fgsfilm_gpu_src]hwupload[fgsfilm_gpu_video];[fgsfilm_clock_src]scale=2:2,format=rgba[fgsfilm_clock];[1:v:0]format=rgba[fgsfilm_texture];[fgsfilm_texture][fgsfilm_clock]overlay=x=main_w:shortest=1:format=rgb,format=rgba,hwupload[fgsfilm_gpu_png];[fgsfilm_gpu_video][fgsfilm_gpu_png]libplacebo=inputs=2,hwupload=derive_device=cuda[vout]","-map","[vout]","-c:v","hevc_nvenc","-t","8.2","out"};
        int f=c.IndexOf("-filter_complex");string old=c[f+1];var next=R17ClockCandidate(c,false);
        HdrRequire(c[f+1]==old&&next[f+1].Contains("colorchannelmixer=aa=0")&&next[f+1].Contains("[fgsfilm_clock][fgsfilm_texture]overlay="),"R17d Classic diagnostic clock");
        var raw=R11TraceArguments(next,false,false,true);
        HdrRequire(!raw.Contains("hevc_nvenc")&&!raw.Contains("-t")&&raw[raw.IndexOf("-filter_complex")+1].EndsWith(",showinfo[vout]"),"R17d uncapped raw-only Classic");
        var b=new List<string>{"-i","src","-stream_loop","-1","-t","7.407","-i","plate","-i","art","-filter_complex",
            "[0:v]setpts=PTS-STARTPTS,hwupload,split=2[basevk][fgsclock];[1:v]fps=60000/1001,setpts=PTS-STARTPTS,hwupload[grainvk];[basevk][grainvk]blend_vulkan=all_mode=overlay"+R11Guard+"[fgsfilm_gpu_video];[fgsfilm_gpu_video]settb=AVTB[fgsexact];[fgsclock]settb=AVTB,scale_vulkan=w=2196:h=1460[fgsart];[fgsart]libplacebo=inputs=1:w=2196:h=1460[fgsmoved];[fgsmoved][fgsexact]overlay_vulkan=x=138:y=190,hwupload=derive_device=cuda[vout]","-map","[vout]","-c:v","hevc_nvenc","-t","7.407","out"};
        int bi=b.IndexOf("-filter_complex");string original=b[bi+1];var v=R17ClockCandidate(b,true);
        HdrRequire(b[bi+1]==original&&v[bi+1].Contains("settb=AVTB,hwupload,split=2")&&v[bi+1].Contains("settb=AVTB,hwupload[grainvk]")&&v[bi+1].Contains(",settb=AVTB[fgsmoved]"),"R17d Bob diagnostic clock");
        var early=R11TraceArguments(b,true,false,true);var end=R11TraceArguments(v,false,false,true);
        HdrRequire(!early.Contains("art")&&!end.Contains("hevc_nvenc")&&end.FindAll(x=>x=="-t").Count==1,"R17d raw-only Bob input duration");
        Console.WriteLine("PASS R17d diagnostic-only clock variants");
    }
    sealed class R17TraceFrame {
        internal decimal Pts;
        internal string Size,Planes;
    }
    static List<R17TraceFrame> R17ReadTrace(string log){
        var bases=Regex.Matches(log,@"config in time_base:\s*(\d+)/(\d+)");
        HdrRequire(bases.Count>0,"R17e raw clock missing");
        decimal scale=Decimal.Parse(bases[0].Groups[1].Value,CultureInfo.InvariantCulture)/Decimal.Parse(bases[0].Groups[2].Value,CultureInfo.InvariantCulture);
        foreach(Match b in bases)HdrRequire(b.Groups[1].Value==bases[0].Groups[1].Value&&b.Groups[2].Value==bases[0].Groups[2].Value,"R17e changing time base");
        var frames=new List<R17TraceFrame>();
        foreach(Match m in Regex.Matches(log,@"\bn:\s*(\d+)\s+pts:\s*(-?\d+)[^\r\n]*?\bfmt:p010le[^\r\n]*?\bs:(\d+x\d+)[^\r\n]*?\bplane_checksum:\[([0-9A-F ]+)\]")){
            HdrRequire(Int32.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture)==frames.Count,"R17e nonconsecutive raw frames");
            frames.Add(new R17TraceFrame{Pts=Decimal.Parse(m.Groups[2].Value,CultureInfo.InvariantCulture)*scale,Size=m.Groups[3].Value,Planes=m.Groups[4].Value});
        }
        HdrRequire(frames.Count>0,"R17e raw frames missing");return frames;
    }
    static bool R17TraceMatches(List<R17TraceFrame> reference,List<R17TraceFrame> output){
        if(reference.Count==0||reference.Count!=output.Count)return false;
        for(int i=0;i<reference.Count;i++){
            if(reference[i].Size!=output[i].Size||reference[i].Planes!=output[i].Planes||
                Math.Abs((reference[i].Pts-reference[0].Pts)-(output[i].Pts-output[0].Pts))>0.000001m||
                (i>0&&(reference[i].Pts<=reference[i-1].Pts||output[i].Pts<=output[i-1].Pts)))return false;
        }
        return true;
    }
    static void R17TraceSelfTest(){
        string a="config in time_base: 1/1000\nn: 0 pts: 0 fmt:p010le s:4x4 plane_checksum:[AAAA BBBB]\nn: 1 pts: 17 fmt:p010le s:4x4 plane_checksum:[CCCC DDDD]\nn: 2 pts: 50 fmt:p010le s:4x4 plane_checksum:[EEEE FFFF]";
        string b=a.Replace("pts: 0 ","pts: 61 ").Replace("pts: 17 ","pts: 78 ").Replace("pts: 50 ","pts: 111 ");
        var reference=R17ReadTrace(a);
        HdrRequire(R17TraceMatches(reference,R17ReadTrace(b)),"R17e shifted exact picture rejected");
        HdrRequire(!R17TraceMatches(reference,R17ReadTrace(b.Replace("pts: 111 ","pts: 78 "))),"R17e duplicate accepted");
        HdrRequire(!R17TraceMatches(reference,R17ReadTrace(b.Replace("EEEE FFFF","EEEE FF00"))),"R17e wrong center pixels accepted");
        HdrRequire(!R17TraceMatches(reference,R17ReadTrace(b.Substring(0,b.LastIndexOf("\n",StringComparison.Ordinal)))),"R17e missing frame accepted");
    }
    static void R17BobRawGate(string tool,string cwd,string root,List<string> actual,string referencePath){
        HdrRequire(File.Exists(referencePath),"R17e verified prior Plate trace required");
        var reference=R17ReadTrace(File.ReadAllText(referencePath));
        HdrRequire(reference.TrueForAll(x=>x.Size==reference[0].Size),"R17e reference dimensions changed");
        string[] wh=reference[0].Size.Split('x');
        var args=R11TraceArguments(actual,false,false,true);
        int f=args.IndexOf("-filter_complex");string graph=args[f+1];
        var offset=Regex.Match(graph,@"\[fgsreclock\]\[fgsexact\]overlay_vulkan=x=(\d+):y=(\d+),");
        HdrRequire(offset.Success&&graph.EndsWith(",showinfo[vout]",StringComparison.Ordinal),"R17e final center binding");
        args[f+1]=graph.Substring(0,graph.Length-",showinfo[vout]".Length)+
            ",crop="+wh[0]+":"+wh[1]+":"+offset.Groups[1].Value+":"+offset.Groups[2].Value+":exact=1,showinfo[vout]";
        R11Trace(tool,cwd,root,args,"raw_center");
        HdrRequire(File.ReadAllText(Path.Combine(root,"raw_center.status.txt")).Trim()=="PASS","R17e raw center trace failed");
        var got=R17ReadTrace(File.ReadAllText(Path.Combine(root,"raw_center.log")));
        HdrRequire(R17TraceMatches(reference,got),"R17e raw center/PTS mismatch; encoding blocked");
        Console.WriteLine("[RL R17e] raw center and source clock PASS: "+got.Count.ToString(CultureInfo.InvariantCulture)+" frames");
    }
    const string HdrSvpPlateExpandRoute="r19-hdr-svp-plate";
    static void CheckHdrSvpPlateExpandPlan(string root,string input,object media,Dictionary<string,string> baseline,object caps)
    {
        var state=new Dictionary<string,string>(baseline);
        state["FG_SVP_INTERPOLATE"]="1";state["FG_INTERPOLATION_ENGINE"]="SVP";
        state["FG_HDR_POLICY"]="PRESERVE";state["FG_DEINTERLACE"]="OFF";
        Set(media,"ColorSpace","bt2020nc");Set(media,"ColorPrimaries","bt2020");Set(media,"ColorRange","tv");
        foreach(string transfer in new[]{"smpte2084","arib-std-b67"})
        {
            Set(media,"ColorTransfer",transfer);
            Set(media,"PixelFormat",transfer=="smpte2084"?"yuv420p10le":"yuv420p12le");
            object[] normalize={media,state,null,"",""};
            HdrRequire((bool)Static("SharedInterpolationBypassCore","TryResolve",5).Invoke(null,normalize),"HDR SVP producer policy: "+normalize[4]);
            var effective=(IDictionary<string,string>)normalize[2];
            HdrRequire(effective!=null&&effective["FG_SVP_HDR10"]=="1","High-depth HDR producer not selected");
            object[] plan={root,input,media,effective,caps,null,""};
            HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,plan),"HDR SVP Plate Expand prepare: "+plan[6]);
            object request=Read(plan[5],"ExecutionRequest");
            try{
                var args=(IList<string>)Read(request,"PixelGrainEncodeArguments");
                CheckR17Graph(args,HdrSvpPlateExpandRoute,transfer);
                foreach(object stage in (IEnumerable)Read(request,"DirectStages"))
                    HdrRequire(((string)Read(stage,"PipeProducerArguments")).Contains("hdr10=1")&&Read(stage,"BeforeRunPreparation")!=null,
                        "HDR SVP producer and source timeline binding");
                var bound=(List<string>)Static("SharedPipeTimelineCore","Build",5).Invoke(null,new object[]{args,input,0.08,0.32,false});
                CheckR17Graph(bound,HdrSvpPlateExpandRoute,transfer);
                HdrRequire(bound.Contains("-copyts")&&bound[bound.IndexOf("-filter_complex")+1].Contains("setpts=PTS+round(0.32/TB)[vout]"),"HDR SVP nonzero video lead");
            }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{request});}
        }
        var eligible=Static("FilmBorderEncodingCore","ExpandTemporalEligible",5);
        HdrRequire(!(bool)eligible.Invoke(null,new object[]{media,state,true,true,false}),"HDR to SDR temporal route remains excluded");
        state["FG_INTERPOLATION_ENGINE"]="NVENC_AI";
        HdrRequire(!(bool)eligible.Invoke(null,new object[]{media,state,true,true,true}),"Unsupported HDR producer admitted");
        state["FG_INTERPOLATION_ENGINE"]="SVP";
        Set(media,"ColorRange","pc");
        HdrRequire(!(bool)eligible.Invoke(null,new object[]{media,state,true,true,true}),"PC HDR temporal route admitted");
        Set(media,"ColorRange","tv");Set(media,"FieldOrder","tt");
        HdrRequire(!(bool)eligible.Invoke(null,new object[]{media,state,true,true,true}),"Interlaced HDR SVP route admitted");
        Set(media,"FieldOrder","progressive");
        state["FG_SUBTITLE"]="1";
        HdrRequire(!(bool)eligible.Invoke(null,new object[]{media,state,true,true,true}),"HDR temporal Plate with burn-in admitted");
        Set(media,"ColorSpace","bt709");Set(media,"ColorPrimaries","bt709");Set(media,"ColorTransfer","bt709");Set(media,"PixelFormat","yuv420p");
        Console.WriteLine("PASS HDR SVP Plate + Expand production preparation and guard checks (GPU NOT_RUN)");
    }
    const string HdrAiOverlayRoute="r23-hdr-ai-overlay";
    const string HdrAiExpandRoute="r23-hdr-ai-expand";
    const string HdrAiGradeRoute="r23-hdr-ai-overlay-grade";
    const string HdrSdrAiRoute="r23-hdr-sdr-ai-overlay";
    const string HdrSdrAiLutRoute="r24-hdr-sdr-ai-cpu-lut";
    const string HdrSdrAiGpuLutRoute="r25-hdr-sdr-ai-gpu-lut";
    const string HdrSdrAiGpuPlateRoute="r26-hdr-sdr-ai-gpu-lut-plate";
    const string HdrSdrAiGpuExpandRoute="r27-hdr-sdr-ai-gpu-lut-plate-expand";
    static bool R23Overlay(string route){return route==HdrAiOverlayRoute||route==HdrAiGradeRoute;}
    static bool R23HdrAi(string route){return R23Overlay(route)||route==HdrAiExpandRoute;}
    static void CheckHdrAiPlatePlans(string root,string input,object media,Dictionary<string,string> baseline,object caps)
    {
        var state=new Dictionary<string,string>(baseline);
        state["FG_HDR_POLICY"]="PRESERVE";
        state["FG_SVP_INTERPOLATE"]="1";
        state["FG_INTERPOLATION_ENGINE"]="NVENC_AI";
        state["FG_INTERPOLATION_TARGET_FPS"]="2x";
        state["FG_DEINTERLACE"]="OFF";
        state["FG_NVENC_DIR"]=root;
        state["FG_NVENC_GPU_NAME"]="NVIDIA GeForce RTX 4080";
        state["FG_NVENC_DEVICES"]="DeviceId #0: NVIDIA GeForce RTX 4080 (PCI Bus ID: 01:00.0)";
        state["FG_NVENC_SOURCE_FPS"]=(string)Read(media,"AvgFrameRate");
        state["FG_NVENC_VFG_HDR10"]="1";
        state["FG_NVENC_VFG_RANGE"]="tv";
        Set(media,"ColorPrimaries","bt2020");Set(media,"ColorSpace","bt2020nc");Set(media,"ColorRange","tv");Set(media,"PixelFormat","yuv420p10le");
        foreach(string transfer in new[]{"smpte2084","arib-std-b67"}){
            Set(media,"ColorTransfer",transfer);
            state["FG_NVENC_VFG_TRANSFER"]=transfer;
            foreach(string route in new[]{HdrAiOverlayRoute,HdrAiExpandRoute,HdrAiGradeRoute}){
                state["FG_FILM_BORDER_EXPAND_PX"]=R23Overlay(route)?"0":"48";
                if(route==HdrAiGradeRoute){
                    // Fixture for the LUT prepared by the shared HDR grade builder.
                    string cube=Path.Combine(root,"r23_grade.cube");
                    File.WriteAllText(cube,"LUT_3D_SIZE 2\n0 0 0\n1 0 0\n0 1 0\n1 1 0\n0 0 1\n1 0 1\n0 1 1\n1 1 1\n");
                    state["FG_LUT_PATH"]=cube;state["FG_LUT_STRENGTH"]="100";
                }else state.Remove("FG_LUT_PATH");
                object[] plan={root,input,media,state,caps,null,""};
                HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,plan),"HDR AI Plate prepare: "+plan[6]);
                object request=Read(plan[5],"ExecutionRequest");
                try{
                    var args=(IList<string>)Read(request,"PixelGrainEncodeArguments");
                    CheckR17Graph(args,route,transfer);
                    object stage=null;
                    foreach(object candidate in (IEnumerable)Read(request,"DirectStages"))
                        if(!String.IsNullOrEmpty((string)Read(candidate,"PipeProducerArguments")))stage=candidate;
                    HdrRequire(stage!=null&&Read(stage,"BeforeRunPreparation")!=null,"HDR AI producer and audio clock");
                    var producer=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{Read(stage,"PipeProducerArguments")});
                    HdrRequire(producer.Contains("--vpp-nvvfx-framegen")&&producer[producer.IndexOf("--output-depth")+1]=="10"&&
                        producer[producer.IndexOf("--transfer")+1]==transfer&&producer[producer.IndexOf("--colorrange")+1]=="limited","HDR AI producer signal");
                    ((Delegate)Read(stage,"PreparedObserver")).DynamicInvoke();
                    var actual=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{Read(stage,"DirectArguments")});
                    HdrRequire(actual[actual.IndexOf("-f")+1]=="nut","HDR AI NUT consumer");
                    CheckR17Graph(actual,route,transfer);
                    R17ObservePlate(actual,route);
                }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{request});}
            }
        }
        state.Remove("FG_LUT_PATH");state["FG_GRAIN_ENABLED"]="0";state["FG_FILM_BORDER_EXPAND_PX"]="0";
        state["FG_HDR_POLICY"]="SDR";state["FG_TONEMAP_ALGO"]="spline";state["FG_NVENC_VFG_HDR10"]="0";
        foreach(string transfer in new[]{"smpte2084","arib-std-b67"}){
            Set(media,"ColorTransfer",transfer);
            object[] plan={root,input,media,state,caps,null,""};
            HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,plan),"HDR SDR AI Overlay prepare: "+plan[6]);
            object request=Read(plan[5],"ExecutionRequest");
            try{
                var stages=new List<object>();
                foreach(object stage in (IEnumerable)Read(request,"DirectStages"))stages.Add(stage);
                HdrRequire(stages.Count==2,"HDR SDR AI Overlay requires two stages");
                var tone=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new[]{Read(stages[0],"DirectArguments")});
                var producer=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new[]{Read(stages[1],"PipeProducerArguments")});
                HdrRequire(tone.Contains("hevc_nvenc")&&tone.Contains("p010le")&&tone[tone.IndexOf("-vf")+1].Contains("tonemapping=spline")&&
                    tone[tone.Count-1]==producer[producer.IndexOf("-i")+1]&&producer[producer.IndexOf("--output-depth")+1]=="8",
                    "Vulkan 10-bit SDR workfile must feed 8-bit AI");
                var args=(IList<string>)Read(request,"PixelGrainEncodeArguments");
                CheckR17Graph(args,HdrSdrAiRoute);
                var audio=(List<string>)Static("SharedHdrPreprocessCore","UseOriginalPipeAudio",3).Invoke(null,new object[]{args,tone[tone.Count-1],input});
                var bound=(List<string>)Static("SharedHdrPreprocessCore","BuildPipeTimeline",4).Invoke(null,new object[]{audio,input,0.08,0.32});
                CheckR17Graph(bound,HdrSdrAiRoute);
                HdrRequire(bound.Contains(input)&&bound[bound.IndexOf("-filter_complex")+1].Contains("round(0.32/TB)"),"Original audio and nonzero video lead");
            }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{request});}
        }
        // Start with the ordinary CPU LUT tail, without a border or grain.
        state["FG_FILM_BORDER_MODE"]="OFF";
        state["FG_LUT_PROCESSING_MODE"]="CPU";
        string cpuCube=Path.Combine(root,"hdr_sdr_ai_cpu.cube");
        File.WriteAllText(cpuCube,"LUT_3D_SIZE 2\n0.5 0 0\n1 0 0\n0 1 0\n1 1 0\n0 0 1\n1 0 1\n0 1 1\n1 1 1\n");
        state["FG_LUT_PATH"]=cpuCube;
        state["FG_LUT_STRENGTH"]="75";
        foreach(string transfer in new[]{"smpte2084","arib-std-b67"}){
            Set(media,"ColorTransfer",transfer);
            object[] plan={root,input,media,state,caps,null,""};
            HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,plan),"HDR SDR AI CPU LUT prepare: "+plan[6]);
            object request=Read(plan[5],"ExecutionRequest");
            try{
                var stages=new List<object>();
                foreach(object stage in (IEnumerable)Read(request,"DirectStages"))stages.Add(stage);
                HdrRequire(stages.Count==2,"HDR SDR AI CPU LUT requires two stages");
                var tone=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new[]{Read(stages[0],"DirectArguments")});
                var producer=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new[]{Read(stages[1],"PipeProducerArguments")});
                HdrRequire(tone[tone.IndexOf("-vf")+1].Contains("tonemapping=spline")&&
                    tone[tone.Count-1]==producer[producer.IndexOf("-i")+1]&&
                    producer.Contains("--vpp-nvvfx-framegen")&&producer[producer.IndexOf("--output-depth")+1]=="8"&&
                    producer[producer.IndexOf("--output-format")+1]=="nut","Tone-mapped SDR workfile must feed 8-bit AI NUT");
                var args=(IList<string>)Read(request,"PixelGrainEncodeArguments");
                var audio=(List<string>)Static("SharedHdrPreprocessCore","UseOriginalPipeAudio",3).Invoke(null,new object[]{args,tone[tone.Count-1],input});
                var bound=(List<string>)Static("SharedHdrPreprocessCore","BuildPipeTimeline",4).Invoke(null,new object[]{audio,input,0.08,0.32});
                string graph=bound[bound.IndexOf("-filter_complex")+1];
                int toRgb=graph.IndexOf("zscale=matrixin=bt709:matrix=gbr:rangein=tv:range=pc",StringComparison.Ordinal);
                int lut=graph.IndexOf("lut3d=file=",StringComparison.Ordinal);
                int toYuv=graph.IndexOf("zscale=matrixin=gbr:matrix=bt709:rangein=pc:range=tv",StringComparison.Ordinal);
                HdrRequire(toRgb>=0&&toRgb<lut&&lut<toYuv,"Explicit BT.709 limited range on both sides of SDR AI LUT");
                HdrRequire(bound.Contains(input)&&bound.Contains("1:a?")&&bound.Contains("pipe:0")&&
                    bound.Contains("hevc_nvenc")&&bound[bound.IndexOf("-color_trc")+1]=="bt709"&&
                    graph.Contains("lut3d=file=")&&graph.Contains("interp=tetrahedral")&&
                    !graph.Contains("all_opacity=")&&graph.Contains("round(0.32/TB)")&&
                    !graph.Contains("libplacebo=")&&!graph.Contains("bt2020nc"),"CPU LUT must grade the SDR AI output before final HEVC, with original audio");
                string stagedCube=null;
                foreach(string file in (IEnumerable)Read(request,"TemporaryFiles"))
                    if(file.EndsWith(".cube",StringComparison.OrdinalIgnoreCase))stagedCube=file;
                HdrRequire(stagedCube!=null&&File.ReadAllText(stagedCube).Contains("0.375 0 0"),"75% CPU LUT strength must be baked into the staged cube");
            }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{request});}
        }
        HdrRequire(RuntimeSampleDurationAllowed(HdrSdrAiLutRoute,30.03)&&
            !RuntimeSampleDurationAllowed(HdrSdrAiLutRoute,double.PositiveInfinity)&&
            !RuntimeSampleDurationAllowed(HdrSdrAiLutRoute,0),"HDR SDR AI CPU LUT sample duration");
        Console.WriteLine("PASS HDR SDR AI CPU LUT production contracts (GPU NOT_RUN)");
        state["FG_LUT_PROCESSING_MODE"]="GPU";
        foreach(string transfer in new[]{"smpte2084","arib-std-b67"}){
            Set(media,"ColorTransfer",transfer);
            HdrRequire((bool)Static("G04cLutCore","HdrSdrAiTransportEligible",3).Invoke(null,new object[]{media,caps,state}),"R25 shared UI/production eligibility");
            object[] plan={root,input,media,state,caps,null,""};
            HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,plan),"HDR SDR AI GPU LUT prepare: "+plan[6]);
            object request=Read(plan[5],"ExecutionRequest");
            try{
                var stages=new List<object>();
                foreach(object stage in (IEnumerable)Read(request,"DirectStages"))stages.Add(stage);
                HdrRequire(stages.Count==2,"R25 must retain the two-stage tone/AI workflow");
                var tone=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new[]{Read(stages[0],"DirectArguments")});
                var producer=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new[]{Read(stages[1],"PipeProducerArguments")});
                HdrRequire(tone[tone.IndexOf("-vf")+1].Contains("tonemapping=spline")&&tone[tone.Count-1]==producer[producer.IndexOf("-i")+1]&&
                    producer.Contains("--vpp-nvvfx-framegen")&&producer[producer.IndexOf("--output-depth")+1]=="8"&&producer[producer.IndexOf("--output-format")+1]=="nut","R25 AI producer");
                var args=(IList<string>)Read(request,"PixelGrainEncodeArguments");
                CheckR17Graph(args,HdrSdrAiGpuLutRoute);
                var audio=(List<string>)Static("SharedHdrPreprocessCore","UseOriginalPipeAudio",3).Invoke(null,new object[]{args,tone[tone.Count-1],input});
                var bound=(List<string>)Static("SharedHdrPreprocessCore","BuildPipeTimeline",4).Invoke(null,new object[]{audio,input,0.08,0.32});
                CheckR17Graph(bound,HdrSdrAiGpuLutRoute);
                HdrRequire(bound.Contains(input)&&bound.Contains("-copyts")&&bound[bound.IndexOf("-filter_complex")+1].Contains("round(0.32/TB)"),"R25 original audio / video delay");
                var files=(IEnumerable)Read(request,"OutputFiles");
                foreach(string file in files)CheckR17Name(Path.GetFileName(file),HdrSdrAiGpuLutRoute);
                string stagedGpuCube=null;
                foreach(string file in (IEnumerable)Read(request,"TemporaryFiles"))
                    if(Path.GetFileName(file).StartsWith("__FGS_G04C_",StringComparison.Ordinal))stagedGpuCube=file;
                HdrRequire(stagedGpuCube!=null&&File.ReadAllText(stagedGpuCube).Contains("0.375"),"R25 75% normalized LUT node mix");
            }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{request});}
        }
        Set(caps,"VulkanP010CudaHevcAvailable",false);
        HdrRequire(!(bool)Static("G04cLutCore","HdrSdrAiTransportEligible",3).Invoke(null,new object[]{media,caps,state}),"R25 negative CUDA capability");
        Set(caps,"VulkanP010CudaHevcAvailable",true);
        state["FG_LUT_PROCESSING_MODE"]="CPU";
        HdrRequire(!(bool)Static("G04cLutCore","HdrSdrAiTransportEligible",3).Invoke(null,new object[]{media,caps,state}),"R25 explicit CPU selection");
        HdrRequire(RuntimeSampleDurationAllowed(HdrSdrAiGpuLutRoute,30.03)&&!RuntimeSampleDurationAllowed(HdrSdrAiGpuLutRoute,0)&&
            !R17NameMatches("input_HEVC_NVAI48_LUT_test_75_C_SDR_Spline.mkv",HdrSdrAiGpuLutRoute),"R25 duration and CPU naming negative");
        Console.WriteLine("PASS R25 HDR SDR AI GPU LUT production contracts (GPU NOT_RUN)");
        state["FG_GRAIN_ENABLED"]="1";state["FG_LUT_PROCESSING_MODE"]="GPU";state["FG_GRAIN_PLATE_STRENGTH"]="80";
        foreach(string transfer in new[]{"smpte2084","arib-std-b67"}){
            Set(media,"ColorTransfer",transfer);
            HdrRequire((bool)Static("G04cLutCore","HdrSdrAiPlateTransportEligible",3).Invoke(null,new object[]{media,caps,state}),"R26 shared eligibility");
            object[] plan={root,input,media,state,caps,null,""};
            HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,plan),"R26 production prepare: "+plan[6]);
            object request=Read(plan[5],"ExecutionRequest");
            try{
                var stages=new List<object>();
                foreach(object stage in (IEnumerable)Read(request,"DirectStages"))stages.Add(stage);
                HdrRequire(stages.Count==2,"R26 two stages");
                var tone=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new[]{Read(stages[0],"DirectArguments")});
                var producer=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new[]{Read(stages[1],"PipeProducerArguments")});
                HdrRequire(tone[tone.IndexOf("-vf")+1].Contains("tonemapping=spline")&&tone[tone.Count-1]==producer[producer.IndexOf("-i")+1]&&producer[producer.IndexOf("--output-depth")+1]=="8","R26 AI NUT");
                var args=(IList<string>)Read(request,"PixelGrainEncodeArguments");
                CheckR17Graph(args,HdrSdrAiGpuPlateRoute);
                var audio=(List<string>)Static("SharedHdrPreprocessCore","UseOriginalPipeAudio",3).Invoke(null,new object[]{args,tone[tone.Count-1],input});
                var bound=(List<string>)Static("SharedHdrPreprocessCore","BuildPipeTimeline",4).Invoke(null,new object[]{audio,input,0.08,0.32});
                CheckR17Graph(bound,HdrSdrAiGpuPlateRoute);
                HdrRequire(bound.Contains(input)&&bound.Contains(state["FG_HEVC_GRAIN_PATH"])&&bound.Contains("-copyts")&&bound[bound.IndexOf("-filter_complex")+1].Contains("round(0.32/TB)"),"R26 original audio and Plate inputs / source delay");
                foreach(string file in (IEnumerable)Read(request,"OutputFiles"))CheckR17Name(Path.GetFileName(file),HdrSdrAiGpuPlateRoute);
            }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{request});}
        }
        state["FG_GRAIN_ENABLED"]="0";
        HdrRequire(!(bool)Static("G04cLutCore","HdrSdrAiPlateTransportEligible",3).Invoke(null,new object[]{media,caps,state}),"R26 grain-off negative");
        HdrRequire(RuntimeSampleDurationAllowed(HdrSdrAiGpuPlateRoute,30.03)&&!R17NameMatches("input_HEVC_NVAI48_FG_TEST_STR80_LUT_test_75_C_SDR_Spline.mkv",HdrSdrAiGpuPlateRoute),"R26 duration/name negative");
        Console.WriteLine("PASS R26 HDR SDR AI GPU LUT Plate production contracts (GPU NOT_RUN)");
        state["FG_GRAIN_ENABLED"]="1";state["FG_FILM_BORDER_EXPAND_PX"]="48";
        foreach(string transfer in new[]{"smpte2084","arib-std-b67"}){
            Set(media,"ColorTransfer",transfer);
            foreach(string border in new[]{"CLASSIC_WEAVE","CLASSIC_STATIC"}){
                state["FG_FILM_BORDER_MODE"]=border;
                HdrRequire((bool)Static("G04cLutCore","HdrSdrAiPlateExpandTransportEligible",3).Invoke(null,new object[]{media,caps,state}),"R27 shared eligibility");
                object[] plan={root,input,media,state,caps,null,""};
                HdrRequire((bool)Static("NativeHevcCore","TryPrepare",7).Invoke(null,plan),"R27 production prepare: "+plan[6]);
                object request=Read(plan[5],"ExecutionRequest");
                try{
                    var stages=new List<object>();
                    foreach(object stage in (IEnumerable)Read(request,"DirectStages"))stages.Add(stage);
                    HdrRequire(stages.Count==2,"R27 two stages");
                    HdrRequire(!(bool)Read(stages[1],"OrdinaryTimelineBound")&&Read(stages[1],"BeforeRunPreparation")!=null&&
                        !String.IsNullOrEmpty((string)Read(stages[1],"PipeProducerPath")),"R27 actual stage owns only the HDR pipe timeline; ordinary adapter must not bind");
                    var tone=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new[]{Read(stages[0],"DirectArguments")});
                    var producer=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new[]{Read(stages[1],"PipeProducerArguments")});
                    HdrRequire(tone[tone.IndexOf("-vf")+1].Contains("tonemapping=spline")&&tone[tone.Count-1]==producer[producer.IndexOf("-i")+1]&&producer[producer.IndexOf("--output-depth")+1]=="8","R27 AI NUT");
                    var args=(IList<string>)Read(request,"PixelGrainEncodeArguments");
                    CheckR17Graph(args,HdrSdrAiGpuExpandRoute);
                    string graph=args[args.IndexOf("-filter_complex")+1];
                    HdrRequire(graph.Contains(",split=2[basevk][fgsclock]")== (border=="CLASSIC_WEAVE"),"R27 dynamic/static clock contract");
                    var audio=(List<string>)Static("SharedHdrPreprocessCore","UseOriginalPipeAudio",3).Invoke(null,new object[]{args,tone[tone.Count-1],input});
                    var bound=(List<string>)Static("SharedHdrPreprocessCore","BuildPipeTimeline",4).Invoke(null,new object[]{audio,input,0.08,0.32});
                    CheckR17Graph(bound,HdrSdrAiGpuExpandRoute);
                    HdrRequire(bound.Contains(input)&&bound.Contains(state["FG_HEVC_GRAIN_PATH"])&&bound.Contains("-copyts")&&bound[bound.IndexOf("-filter_complex")+1].Contains("round(0.32/TB)"),"R27 original audio and texture/Plate inputs / source delay");
                    foreach(string file in (IEnumerable)Read(request,"OutputFiles"))CheckR17Name(Path.GetFileName(file),HdrSdrAiGpuExpandRoute);
                }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{request});}
            }
        }
        state["FG_LUT_PROCESSING_MODE"]="CPU";
        HdrRequire(!(bool)Static("G04cLutCore","HdrSdrAiPlateExpandTransportEligible",3).Invoke(null,new object[]{media,caps,state}),"R27 CPU LUT negative");
        state["FG_LUT_PROCESSING_MODE"]="GPU";state["FG_FILM_BORDER_EXPAND_PX"]="0";
        HdrRequire(!(bool)Static("G04cLutCore","HdrSdrAiPlateExpandTransportEligible",3).Invoke(null,new object[]{media,caps,state}),"R27 Overlay negative");
        HdrRequire(RuntimeSampleDurationAllowed(HdrSdrAiGpuExpandRoute,30.03)&&!R17NameMatches("input_HEVC_NVAI48_FG_TEST_STR80_LUT_test_75_G_SDR_Spline.mkv",HdrSdrAiGpuExpandRoute),"R27 duration and no-border naming negative");
        Console.WriteLine("PASS R27 HDR SDR AI GPU LUT Plate Expand production contracts (GPU NOT_RUN)");
        Set(media,"ColorPrimaries","bt709");Set(media,"ColorSpace","bt709");Set(media,"ColorTransfer","bt709");Set(media,"PixelFormat","yuv420p");
        Console.WriteLine("PASS R23 HDR AI Plate Overlay and Expand contracts (GPU NOT_RUN)");
    }
    static bool R20Static(string r){return r=="r20-ai-plate"&&Environment.GetEnvironmentVariable("FGS_R20_STATIC")=="1";}
    static void R17ObservePlate(List<string> actual,string route){
        int gi=actual.IndexOf("-filter_complex");
        HdrRequire(gi>=0&&gi+1<actual.Count,"R17 observation graph missing");
        string boundary=R23Overlay(route)?",split=2[fgsfilm_plate_src][fgsfilm_clock_src]":
            R20Static(route)?",hwupload[basevk]":",hwupload,split=2[basevk][fgsclock]";
        HdrRequire(actual[gi+1].Split(new[]{boundary},StringSplitOptions.None).Length==2,"R17 unique picture observation boundary");
        actual[gi+1]=actual[gi+1].Replace(boundary,",showinfo@r12in=checksum=0"+boundary);
    }
    static bool R17Route(string r){return r=="r17-classic-cpu"||r=="r17-bob-plate"||r=="r17-svp-plate"||r=="r17-s4-hwd"||r==HdrSvpPlateExpandRoute||r=="r20-ai-plate"||R23HdrAi(r)||r==HdrSdrAiRoute||r==HdrSdrAiLutRoute||r==HdrSdrAiGpuLutRoute||r==HdrSdrAiGpuPlateRoute||r==HdrSdrAiGpuExpandRoute;}
    static bool R17Plate(string r){return r=="r17-bob-plate"||R17Svp(r)||r=="r20-ai-plate"||R23HdrAi(r)||r==HdrSdrAiGpuPlateRoute||r==HdrSdrAiGpuExpandRoute;}
    static bool R17Svp(string r){return r=="r17-svp-plate"||r==HdrSvpPlateExpandRoute;}
    static bool R17NameMatches(string name,string route){
        bool classic=route=="r17-classic-cpu",plate=R17Plate(route),hwd=route=="r17-s4-hwd";
        if(route==HdrSdrAiGpuExpandRoute)return Regex.IsMatch(name,@"_NVAI[0-9_]+_FG_.+_STR80_LUT_.+_75_G_SDR_Spline_FILMCLASSIC35[DS]_EXPNAT\.mkv$");
        if(route==HdrSdrAiGpuPlateRoute)return Regex.IsMatch(name,@"_NVAI[0-9_]+_FG_.+_STR80_LUT_.+_75_G_SDR_Spline\.mkv$")&&!name.Contains("_FILM");
        if(route==HdrSdrAiLutRoute||route==HdrSdrAiGpuLutRoute)return Regex.IsMatch(name,@"_NVAI[0-9_]+_LUT_.+_75_"+(route==HdrSdrAiGpuLutRoute?"G":"C")+@"_SDR_Spline\.mkv$")&&!name.Contains("_FG_")&&!name.Contains("_FILM");
        if(route==HdrSdrAiRoute)return name.Contains("_NVAI")&&name.Contains("_SDR_")&&
            !name.Contains("_FG_")&&name.EndsWith("_FILMCLASSIC35D.mkv",StringComparison.Ordinal);
        return R17Route(route)&&name.Contains(R20Static(route)?"_FILMCLASSIC35S":"_FILMCLASSIC35D")&&name.Contains("_EXPNAT")==(!classic&&!R23Overlay(route))&&name.Contains("_STR80")==plate&&
            name.Contains("_FG_")==plate&&(route==HdrAiGradeRoute||name.Contains("_LUT_")==classic)&&(route!=HdrAiGradeRoute||name.Contains("_CC_"))&&name.Contains("_DI_BWC")== (route=="r17-bob-plate")&&
            name.Contains("_SVP")==R17Svp(route)&&name.Contains("_NVAI")== (route=="r20-ai-plate"||R23HdrAi(route))&&(!R23HdrAi(route)||!name.Contains("_SDR_"))&&
            (route!=HdrSvpPlateExpandRoute||Regex.IsMatch(name,@"_SVP[0-9]+(?:_[0-9]{1,3})?G_FG_")&&!name.Contains("_SDR_"))&&name.EndsWith("_HWD.mkv",StringComparison.Ordinal)==hwd&&
            !name.Contains("_HWD_PLAN_");
    }
    static void CheckR17Name(string name,string route){HdrRequire(R17NameMatches(name,route),"R17 output naming: "+name);}
    static void CheckR17Graph(IList<string> av,string route,string hdrTransfer=""){
        int f=av.IndexOf("-filter_complex");HdrRequire(f>=0&&f+1<av.Count,"R17 graph missing");
        string g=av[f+1];bool classic=route=="r17-classic-cpu",plate=R17Plate(route),svp=R17Svp(route)||route=="r20-ai-plate"||R23HdrAi(route);
        string signal=hdrTransfer.Length==0?"color_primaries=bt709:color_trc=bt709:colorspace=bt709":
            "color_primaries=bt2020:color_trc="+hdrTransfer+":colorspace=bt2020nc";
        if(route==HdrSdrAiGpuLutRoute||route==HdrSdrAiGpuPlateRoute||route==HdrSdrAiGpuExpandRoute){
            int signalAt=g.IndexOf("setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709,format=p010le",StringComparison.Ordinal);
            int lutAt=g.IndexOf("libplacebo=lut=",StringComparison.Ordinal);
            int cudaAt=g.IndexOf("hwupload=derive_device=cuda",StringComparison.Ordinal);
            int dev=av.IndexOf("-init_hw_device");
            HdrRequire(signalAt>=0&&signalAt<lutAt&&lutAt<cudaAt&&g.Contains(":lut_type=normalized:format=p010le:colorspace=bt709:range=limited")&&
                av.Contains("hevc_nvenc")&&av.Contains("pipe:0")&&av.Contains("1:a?")&&!av.Contains("-pix_fmt")&&av.Contains("main10")&&
                dev>=0&&av[dev+1].Contains("disable_host_image_copy=1")&&!g.Contains("hwdownload")&&!g.Contains("lut3d=")&&!g.Contains("bt2020nc")&&
                av[new List<string>(av).LastIndexOf("-color_range")+1]=="tv"&&av[new List<string>(av).LastIndexOf("-colorspace")+1]=="bt709","SDR AI GPU LUT graph / explicit NUT signal / CUDA");
            if(route==HdrSdrAiGpuPlateRoute||route==HdrSdrAiGpuExpandRoute){
                int blend=g.IndexOf("[basevk][grainvk]blend_vulkan=all_mode=overlay:all_opacity=0.80",StringComparison.Ordinal);
                int guard=g.IndexOf(",select='isnan(prev_selected_pts)+gt(pts,prev_selected_pts)'",StringComparison.Ordinal);
                HdrRequire(lutAt<blend&&blend<guard&&guard<cudaAt&&g.Contains("[2:v:0]fps=")&&
                    g.Contains("[grainvk]")&&g.Contains("[basevk]"),"R26/R27 Plate input, ordered LUT/blend/PTS guard/CUDA: "+g);
                if(route==HdrSdrAiGpuExpandRoute){
                    int exact=g.IndexOf("[fgsfilm_gpu_video]settb=AVTB",StringComparison.Ordinal);
                    int overlay=g.LastIndexOf("[fgsexact]overlay_vulkan=",StringComparison.Ordinal);
                    bool dynamicClock=g.Contains(",split=2[basevk][fgsclock]")&&g.Contains("[fgsfilm_gpu_video]settb=AVTB[fgsexact];[fgsclock]settb=AVTB");
                    bool staticClock=g.Contains("[fgsfilm_gpu_video]settb=AVTB,split=2[fgsexact][fgsclock]");
                    HdrRequire(guard<exact&&exact<overlay&&overlay<cudaAt&&(dynamicClock||staticClock)&&g.Contains("[3:v:0]trim=end_frame=1")&&
                        !av.Contains("-r")&&av[av.IndexOf("-fps_mode:v")+1]=="passthrough"&&av[av.IndexOf("-enc_time_base:v")+1]=="filter","R27 exact picture, independent artwork clock, inputs and passthrough: "+g);
                }else HdrRequire(!g.Contains("[fgsfilm_"),"R26 no-border graph unchanged");
            }else HdrRequire(!g.Contains("blend_vulkan="),"R25 no-grain graph unchanged");
            return;
        }
        if(route==HdrSdrAiLutRoute){
            int rgb=g.IndexOf("zscale=matrixin=bt709:matrix=gbr:rangein=tv:range=pc",StringComparison.Ordinal);
            int lut=g.IndexOf("lut3d=file=",StringComparison.Ordinal);
            int yuv=g.IndexOf("zscale=matrixin=gbr:matrix=bt709:rangein=pc:range=tv",StringComparison.Ordinal);
            HdrRequire(rgb>=0&&rgb<lut&&lut<yuv&&av.Contains("hevc_nvenc")&&av.Contains("pipe:0")&&
                av.Contains("1:a?")&&!g.Contains("libplacebo=")&&!g.Contains("bt2020nc"),"SDR AI CPU LUT graph");
            return;
        }
        HdrRequire(av.Contains("hevc_nvenc")&&g.Contains("hwupload=derive_device=cuda")&&
            g.Contains("setparams=range=limited:"+signal),"CUDA and actual output signal graph");
        if(route==HdrSdrAiRoute)
        {
            HdrRequire(g.Contains("[2:v:0]trim=end_frame=1,setpts=PTS-STARTPTS,format=rgba[fgsfilm_texture]")&&
                g.Contains("[fgsfilm_clock][fgsfilm_texture]overlay=x=0:y=0:shortest=0:eof_action=repeat:repeatlast=1")&&
                g.Contains("libplacebo=inputs=2")&&av.Contains("pipe:0")&&av.Contains("1:a?")&&
                !g.Contains("bt2020nc")&&!g.Contains("blend_vulkan"),"SDR AI S4 Overlay and original-audio mapping");
            return;
        }
        if(R23Overlay(route))
        {
            HdrRequire(g.Contains("[2:v:0]fps=")&&g.Contains("[3:v:0]trim=end_frame=1,setpts=PTS-STARTPTS,format=rgba[fgsfilm_texture]")&&
                g.Contains("[fgsfilm_clock][fgsfilm_texture]overlay=x=0:y=0:shortest=0:eof_action=repeat:repeatlast=1")&&
                g.Contains("[basevk][grainvk]blend_vulkan=")&&g.Contains(R11Guard)&&g.Contains("libplacebo=inputs=2")&&
                av.Contains("pipe:0")&&av.Contains("1:a?")&&!g.Contains("color_trc=bt709"),"HDR AI Plate + S4 Overlay graph");
            if(route==HdrAiGradeRoute){
                int rgb=g.IndexOf("zscale=matrixin=bt2020nc:matrix=gbr:",StringComparison.Ordinal);
                int lut=g.IndexOf("lut3d=",StringComparison.Ordinal);
                int restore=g.IndexOf("zscale=matrixin=gbr:matrix=bt2020nc:",StringComparison.Ordinal);
                int split=g.IndexOf("[fgsfilm_plate_src]",StringComparison.Ordinal);
                HdrRequire(rgb>=0&&rgb<lut&&lut<restore&&restore<split,"HDR code-domain LUT must run before the Plate and texture clock split");
            }
            return;
        }
        if(route==HdrSvpPlateExpandRoute||route==HdrAiExpandRoute)
        {
            var a=new List<string>(av);
            HdrRequire((hdrTransfer=="smpte2084"||hdrTransfer=="arib-std-b67")&&av[a.LastIndexOf("-color_range")+1]=="tv"&&
                av[a.LastIndexOf("-color_primaries")+1]=="bt2020"&&av[a.LastIndexOf("-color_trc")+1]==hdrTransfer&&av[a.LastIndexOf("-colorspace")+1]=="bt2020nc"&&
                g.Contains("[2:v:0]fps=")&&g.Contains("[3:v:0]trim=end_frame=1")&&!g.Contains("color_trc=bt709")&&
                !g.Contains("hwdownload"),"HDR preserved through texture, Plate and CUDA");
        }
        if(classic){
            int cc=g.IndexOf("eq=contrast=",StringComparison.Ordinal),lut=g.IndexOf("lut3d=",StringComparison.Ordinal),clock=g.IndexOf("[fgsfilm_gpu_src]",StringComparison.Ordinal);
            HdrRequire(cc>=0&&lut>cc&&clock>lut&&g.Contains("[fgsfilm_clock_src]")&&!g.Contains("[fgsexact]")&&av.Contains("0:a?")&&
                g.Contains("colorchannelmixer=aa=0[fgsfilm_clock]")&&g.Contains("[fgsfilm_clock][fgsfilm_texture]overlay=x=0:y=0:shortest=0:eof_action=repeat:repeatlast=1")&&
                g.Contains("[1:v:0]trim=end_frame=1,setpts=PTS-STARTPTS,format=rgba[fgsfilm_texture]"),"R17e Classic source-clock graph");
        }else if(plate){
            int b=g.IndexOf("[basevk][grainvk]blend_vulkan=",StringComparison.Ordinal),guard=g.IndexOf(R11Guard,StringComparison.Ordinal);
            bool clock=R20Static(route)?g.Contains(",hwupload[basevk]")&&g.Contains("[fgsfilm_gpu_video]settb=AVTB,split=2[fgsexact][fgsclock]"):g.IndexOf(",hwupload,split=2[basevk][fgsclock]",StringComparison.Ordinal)<b&&g.Contains(",hwupload,split=2[basevk][fgsclock]")&&g.Contains("[fgsfilm_gpu_video]settb=AVTB[fgsexact]");
            HdrRequire(b>=0&&guard==g.IndexOf(',',b)&&clock&&
                g.Contains(svp?"[3:v:0]":"[2:v:0]")&&av.Contains(svp?"1:a?":"0:a?")&&
                (svp?av.Contains("pipe:0"):g.Contains("bwdif_cuda="))&&
                !av.Contains("-r")&&av[av.IndexOf("-fps_mode:v")+1]=="passthrough"&&av[av.IndexOf("-enc_time_base:v")+1]=="filter","R17 temporal Plate/outer clock/input binding");
            if(svp)HdrRequire(!g.Contains("[fgsclockcanvas]")&&!g.Contains("[fgsreclock]"),"R17e accepted SVP graph changed");
            else HdrRequire(g.Contains("[fgsbase]split=2[fgsartbase][fgsclockcanvas]")&&
                g.Contains("[fgsclockcanvas][fgsmoved]overlay_vulkan=x=0:y=0[fgsreclock];[fgsreclock][fgsexact]overlay_vulkan=")&&
                g.LastIndexOf(R11Guard,StringComparison.Ordinal)>g.IndexOf("[fgsreclock][fgsexact]",StringComparison.Ordinal),
                "R17e Bob primary clock/outer duplicate guard");
        }else{
            HdrRequire(g.Contains(R12PictureBoundary)&&g.Contains("[fgsfilm_gpu_video]settb=AVTB,split=2[fgsexact][fgsclock]")&&g.Contains("[1:v:0]")&&av.Contains("0:a?")&&!g.Contains("blend_vulkan="),"R17 HWD source/texture graph");
        }
    }
    static void R17NameSelfTest(){
        string[] routes={"r17-classic-cpu","r17-bob-plate","r17-svp-plate","r17-s4-hwd"};
        string[] names={"input_HEVC_LUT_test_75_FILMCLASSIC35D.mkv","input_HEVC_DI_BWC_FG_TEST_STR80_FILMCLASSIC35D_EXPNAT.mkv","input_HEVC_SVP2x_FG_TEST_STR80_FILMCLASSIC35D_EXPNAT.mkv","input_HEVC_FILMCLASSIC35D_EXPNAT_HWD.mkv"};
        HdrRequire(R17NameMatches("input_HEVC_SVP47_952G_FG_TEST_STR80_FILMCLASSIC35D_EXPNAT.mkv",HdrSvpPlateExpandRoute)&&
            !R17NameMatches("input_HEVC_SVP47_952_FG_TEST_STR80_FILMCLASSIC35D_EXPNAT.mkv",HdrSvpPlateExpandRoute)&&
            !R17NameMatches("input_HEVC_SVP47_952G_FG_TEST_STR80_SDR_Hable_FILMCLASSIC35D_EXPNAT.mkv",HdrSvpPlateExpandRoute),"HDR SVP Expand output name guards");
        HdrRequire(R17NameMatches("input_HEVC_NVAI48_FG_TEST_STR80_FILMCLASSIC35D_EXPNAT.mkv","r20-ai-plate")&&
            !R17NameMatches("input_HEVC_SVP48_FG_TEST_STR80_FILMCLASSIC35D_EXPNAT.mkv","r20-ai-plate"),"AI Plate Expand filename");
        for(int i=0;i<routes.Length;i++){
            CheckR17Name(names[i],routes[i]);
            for(int j=0;j<routes.Length;j++)if(i!=j)HdrRequire(!R17NameMatches(names[j],routes[i]),"R17 invalid naming accepted");
            HdrRequire(!R17NameMatches(names[i].Replace(".mkv","_HWD_PLAN_X.mkv"),routes[i]),"R17 planning token accepted");
        }
    }
    // R22c uses the same preparation/execute core as the GUI, without any GPU.
    public static void RunAv1Copy(string exe,string root,string input,string ffmpeg,string grav,string mode,string table,string strength,string action,string container,string audioMode){
        Console.OutputEncoding=new System.Text.UTF8Encoding(false);
        asm=Assembly.LoadFrom(exe);
        root=Path.GetFullPath(root);
        HdrRequire(Inside(input,root),"R22c isolated source");
        string probePath=Path.Combine(Path.GetDirectoryName(ffmpeg),"ffprobe.exe");
        string ini=Path.Combine(root,"FilmGrain_Config.ini");
        if(File.Exists(ini))throw new IOException("R22c fresh root required");
        File.WriteAllText(ini,"FFMPEG_DIR="+Path.GetDirectoryName(ffmpeg)+"\r\nGRAV1SYNTH="+grav+"\r\n");
        object media;
        using(var probe=(IDisposable)New("MediaProbeCore")){
            object report=WaitCore(probe,new object[]{input,probePath},90);
            media=Read(report,"Info");
            HdrRequire(media!=null&&(bool)Read(media,"HasVideo"),"R22c media probe");
        }
        var state=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
            {"FG_MODE","AV1"},{"FG_GRAIN_ENABLED","1"},{"FG_AV1_SOURCE_GRAIN_ACTION",action},
            {"FG_AV1_GRAIN_MODE",mode},{"FG_AV1_FORMAT","1"},{"FG_AV1_STOCK","1"},
            {"FG_AV1_ISO","400"},{"FG_AV1_CHROMA","1"},{"FG_AV1_GRAIN_TABLE",table},
            {"FG_AV1_GRAIN_STRENGTH",strength},{"FG_CONTAINER",container},
            {"FG_AV1_COPY_FAST","true"},{"FG_AV1_COPY_FULL_VERIFY","false"},
            {"FG_AUDIO_MODE",audioMode},{"FG_AUDIO_BITRATE","256"},
            {"FG_OUTPUT_MODE","CUSTOM"},{"FG_OUTPUT_CUSTOM_DIR",Path.Combine(root,"output")},
            {"FG_TEMP_MODE","CUSTOM"},{"FG_TEMP_CUSTOM_DIR",Path.Combine(root,"temp")}
        };
        object[] args={root,input,media,state,null,true,null,""};
        if(!(bool)Static("NativeExecutionPreparationCore","TryPrepare",8).Invoke(null,args))
            throw new InvalidOperationException("R22c production preparation: "+args[7]);
        object req=Read(args[6],"ExecutionRequest");
        bool started=false;
        try{
            // Single-stream, origin and output-container guards must remain in the production gate.
            string originalStart=(string)Read(media,"VideoStartTime");
            int originalCount=(int)Read(media,"VideoStreamCount");
            var eligible=Static("NativeAv1GrainReplaceCore","CanUseDirectInput",3);
            HdrRequire((bool)eligible.Invoke(null,new object[]{mode,media,state}),"R22c MKV direct admission");
            try{
                foreach(string bad in new[]{"","0.1"}){
                    Set(media,"VideoStartTime",bad);
                    HdrRequire(!(bool)eligible.Invoke(null,new object[]{mode,media,state}),"R22c unknown/nonzero origin accepted");
                }
                Set(media,"VideoStartTime",originalStart);Set(media,"VideoStreamCount",2);
                HdrRequire(!(bool)eligible.Invoke(null,new object[]{mode,media,state}),"R22c ambiguous video selection accepted");
                Set(media,"VideoStreamCount",originalCount);state["FG_CONTAINER"]="AVI";
                HdrRequire(!(bool)eligible.Invoke(null,new object[]{mode,media,state}),"R22e unsupported output container accepted");
            }finally{
                Set(media,"VideoStartTime",originalStart);Set(media,"VideoStreamCount",originalCount);state["FG_CONTAINER"]=container;
            }
            string output=((IList<string>)Read(req,"OutputFiles"))[0];
            CheckOwned(output,root);
            HdrRequire(Path.GetFileName(output).EndsWith("_"+action+"."+container.ToLowerInvariant(),StringComparison.OrdinalIgnoreCase),"R22c output naming");
            Console.WriteLine("PLAN="+Read(req,"ExecutionNotice"));
            Console.WriteLine("PLANNED_OUTPUT="+output);
            Set(req,"SkipPreviewSpool",true);
            using(var core=(IDisposable)New("BridgeExecutionCore")){
                EventInfo evt=core.GetType().GetEvent("LogLine",I);
                Delegate handler=Handler(evt,delegate(object v){Console.WriteLine(Read(v,"Line"));});
                evt.AddEventHandler(core,handler);
                try{
                    started=true;
                    object result=Read(WaitCore(core,new[]{req},120),"Result");
                    if((int)Read(result,"ExitCode")!=0||(bool)Read(result,"Cancelled")||Read(result,"Exception")!=null)
                        throw new InvalidOperationException("R22c production execution: "+Read(result,"Exception"));
                }finally{evt.RemoveEventHandler(core,handler);}
            }
            HdrRequire(File.Exists(output)&&new FileInfo(output).Length>0,"R22c output missing");
            foreach(string path in (IList<string>)(Read(req,"TemporaryFiles")??new string[0]))
                HdrRequire(!File.Exists(path),"R22c leftover temporary file "+path);
            Console.WriteLine("PASS R22c production no-reencode execution");
        }finally{if(!started)Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
    }

    public static void Run(string exe,string root,string input,string ffmpeg,string plate,string lut,string expectRoute){
        Console.OutputEncoding=new System.Text.UTF8Encoding(false);
        asm=Assembly.LoadFrom(exe);
        root=Path.GetFullPath(root);
        if(!Inside(input,root))throw new ArgumentException("Input must be an isolated copy");
        string ffprobe=Path.Combine(Path.GetDirectoryName(ffmpeg),"ffprobe.exe");
        if(!File.Exists(input)||!File.Exists(ffmpeg)||!File.Exists(ffprobe))throw new FileNotFoundException("Input/FFmpeg/FFprobe missing");
        if(!String.IsNullOrEmpty(plate)&&!File.Exists(plate))throw new FileNotFoundException(plate);
        if(!String.IsNullOrEmpty(lut)&&!File.Exists(lut))throw new FileNotFoundException(lut);
        string output=Path.Combine(root,"output"), temp=Path.Combine(root,"temp");
        Directory.CreateDirectory(output);Directory.CreateDirectory(temp);
        bool av1DigitalGpuBorder=expectRoute=="r18-s4-sdr-expand-digital"||expectRoute=="r18-s4-sdr-overlay-digital";
        bool av1PlateLib=expectRoute.StartsWith("r18-av1-plate-lib-",StringComparison.Ordinal);
        bool libHdr=av1PlateLib&&(expectRoute.Contains("-pq-")||expectRoute.Contains("-hlg-"));
        bool libExpand=av1PlateLib&&expectRoute.Contains("-expand"),libOverlay=av1PlateLib&&expectRoute.Contains("-overlay"),libLut=av1PlateLib&&expectRoute.Contains("-lut");
        bool libSvp=av1PlateLib&&expectRoute.Contains("-svp"),libEcho=av1PlateLib&&expectRoute.Contains("-echo"),libFruc=av1PlateLib&&expectRoute.Contains("-fruc"),libAi=av1PlateLib&&expectRoute.Contains("-nvai"),libNvFruc=av1PlateLib&&expectRoute.Contains("-nvfruc"),libField=av1PlateLib&&expectRoute.Contains("-bob-");
        bool av1PlateExpand=libExpand||expectRoute=="r18-av1-plate-pq-expand-lut",av1PlateBorder=libOverlay||av1PlateExpand||expectRoute=="r18-av1-plate-overlay",av1PlateHdr=av1PlateLib?libHdr:expectRoute=="r18-av1-plate-pq-lut"||expectRoute=="r18-av1-plate-hlg"||av1PlateExpand,av1PlateLut=av1PlateLib?libLut:expectRoute=="r18-av1-plate-lut"||expectRoute=="r18-av1-plate-pq-lut"||av1PlateExpand,av1Plate=av1PlateLib||expectRoute=="r18-av1-plate"||av1PlateHdr||av1PlateLut||av1PlateBorder;
        if(av1Plate&&(String.IsNullOrEmpty(plate)||av1PlateLut==String.IsNullOrEmpty(lut)))throw new ArgumentException("AV1 Plate asset mismatch");
        bool r18=!av1Plate&&expectRoute.StartsWith("r18-",StringComparison.Ordinal),r18Gpu=av1DigitalGpuBorder||r18&&!expectRoute.EndsWith("-digital")&&!expectRoute.EndsWith("-fgsim")&&!expectRoute.Contains("-convert-");
        bool r28=expectRoute.StartsWith("r28-",StringComparison.Ordinal),r28Ai=r28&&expectRoute.Contains("-ai-"),r28Hdr=r28&&(expectRoute.StartsWith("r28-pq-")||expectRoute.StartsWith("r28-hlg-")),r28Overlay=r28&&expectRoute.Contains("-overlay"),r28Expand=r28&&expectRoute.Contains("-expand"),r28Native=r28&&expectRoute.EndsWith("-native"),r28Resize=r28&&expectRoute.Contains("-resize");
        if(r28&&(String.IsNullOrEmpty(lut)||!String.IsNullOrEmpty(plate)))throw new ArgumentException("R28 requires LUT, no Grain Plate");
        string ini=Path.Combine(root,"FilmGrain_Config.ini");
        if(File.Exists(ini))throw new IOException("Use a fresh isolated test root");
        string grav=(r18||r28)?(Environment.GetEnvironmentVariable("FGS_RL_R18_GRAV")??""):"";
        File.WriteAllText(ini,"FFMPEG_DIR="+Path.GetDirectoryName(ffmpeg)+"\r\n"+((r18||r28)?"GRAV1SYNTH="+grav+"\r\n":""));
        object media;
        using(var probe=(IDisposable)New("MediaProbeCore")){
            object report=WaitCore(probe,new object[]{input,ffprobe},90);
            media=Read(report,"Info");
            if(media==null || !(bool)Read(media,"HasVideo"))throw new InvalidOperationException("Production media probe failed: "+Read(report,"FailureMessage"));
        }
        double duration;
        if(!R15Route(expectRoute)&&!R15cRoute(expectRoute)&&!R15dRoute(expectRoute)&&!R15eRoute(expectRoute)&&!R15fRoute(expectRoute)&&!R15gRoute(expectRoute)&&!R15hRoute(expectRoute)&&!R15iRoute(expectRoute)&&!R15jRoute(expectRoute)&&!R15kRoute(expectRoute)&&!R15mRoute(expectRoute)&&!R15nRoute(expectRoute)&&!R16bRoute(expectRoute)&&(!double.TryParse((string)Read(media,"Duration"),NumberStyles.Float,CultureInfo.InvariantCulture,out duration)||!RuntimeSampleDurationAllowed(expectRoute,duration)))
            throw new InvalidOperationException("Runtime test sample duration outside resource budget: "+expectRoute+" ("+(expectRoute=="r14-pal-bob"?"<=60 s":"<=12 s")+")");
        bool hwdDiagnostic=Environment.GetEnvironmentVariable("FGS_RL_R07_HWD_DIAGNOSTIC")=="1";
        bool hwdD3dDiagnostic=Environment.GetEnvironmentVariable("FGS_RL_R07_HWD_DIAGNOSTIC")=="d3d11va";
        bool hwdD3dSelected=Environment.GetEnvironmentVariable("FGS_RL_R07_HWD_PRODUCTION")=="d3d11va";
        bool hwdProduction=Environment.GetEnvironmentVariable("FGS_RL_R07_HWD_PRODUCTION")=="1"||hwdD3dSelected;
        if(hwdDiagnostic&&(expectRoute!="r04-av1"||!String.IsNullOrEmpty(plate)||!String.IsNullOrEmpty(lut)))throw new InvalidOperationException("R07 diagnostic requires ordinary AV1 Digital Grain");
        if(hwdProduction&&((expectRoute!="r04-av1"&&expectRoute!="r04-hevc"&&expectRoute!="r04-av1-fruc"&&expectRoute!="r04-hevc-fruc"&&expectRoute!="r04-h264"&&expectRoute!="r04-h264-fruc"&&expectRoute!="r04-av1-hdr-fruc")||!String.IsNullOrEmpty(plate)||!String.IsNullOrEmpty(lut)))throw new InvalidOperationException("R07 requires SDR or HDR-to-SDR AV1/HEVC/H264 Digital Grain");
        if(hwdD3dDiagnostic&&(expectRoute!="r04-av1-hdr-fruc"||!String.IsNullOrEmpty(plate)||!String.IsNullOrEmpty(lut)))throw new InvalidOperationException("R07 D3D11VA diagnostic requires HDR-to-SDR AV1 FRUC Digital Grain");
        if((hwdDiagnostic||hwdD3dDiagnostic)&&hwdProduction)throw new InvalidOperationException("R07 modes are mutually exclusive");
        bool r17=R17Route(expectRoute),r17Plate=R17Plate(expectRoute),r17Svp=R17Svp(expectRoute),r17Bob=expectRoute=="r17-bob-plate",r17Hwd=expectRoute=="r17-s4-hwd";
        bool r27Expand=expectRoute==HdrSdrAiGpuExpandRoute;
        bool hdrSdrAiGpuLut=expectRoute==HdrSdrAiGpuLutRoute||expectRoute==HdrSdrAiGpuPlateRoute||r27Expand;
        bool hdrSdrAiLut=expectRoute==HdrSdrAiLutRoute||hdrSdrAiGpuLut;
        bool hdrSdrAi=expectRoute==HdrSdrAiRoute||hdrSdrAiLut,hdrAiPlate=R23HdrAi(expectRoute),aiPlate=expectRoute=="r20-ai-plate"||hdrAiPlate||hdrSdrAi;
        bool hdrSvpPlate=expectRoute==HdrSvpPlateExpandRoute;
        string hdrSvpTransfer=(hdrSvpPlate||hdrAiPlate)?(string)Read(media,"ColorTransfer"):"";
        if(r17&&(r17Plate==String.IsNullOrEmpty(plate)||expectRoute!=HdrAiGradeRoute&&(expectRoute=="r17-classic-cpu"||hdrSdrAiLut)==String.IsNullOrEmpty(lut)))throw new ArgumentException("R17 asset mismatch");
        bool r03=R03Grade(expectRoute),frucGrade=expectRoute=="r03-fruc-grade";
        bool r04=R04Digital(expectRoute),h264Digital=r04&&expectRoute.StartsWith("r04-h264"),frucDigital=r04&&expectRoute.EndsWith("-fruc");
        bool r14Plate=expectRoute=="r14-hlg-plate-cpu",r14Gpu=expectRoute=="r14-gpu-expand";
        bool r13Plate=r14Plate||expectRoute=="r13-hlg-plate-sdr"||expectRoute=="r13-hlg-plate-pc-sdr";
        bool r15=R15Route(expectRoute),r15Mixed=R15Mixed(expectRoute),r15Digital=r15&&!r15Mixed,r15c=R15cRoute(expectRoute),r15d=R15dRoute(expectRoute),r15e=R15eRoute(expectRoute),r15f=R15fRoute(expectRoute),r15g=R15gRoute(expectRoute),r15h=R15hRoute(expectRoute),r15i=R15iRoute(expectRoute),r15j=R15jRoute(expectRoute),r15k=R15kRoute(expectRoute),r15m=R15mRoute(expectRoute),r15n=R15nRoute(expectRoute),r16b=R16bRoute(expectRoute);
        bool r15iBob=expectRoute=="r15i-601-lut-cpu"&&(bool)Read(media,"IsInterlaced");
        bool r15dPlate=expectRoute=="r15d-pc-plate",r15d601=expectRoute=="r15d-601-geometry",r15dBob=r15d601&&(bool)Read(media,"IsInterlaced");
        bool r13Hdr=R13Hdr(expectRoute)||r13Plate||(r15&&!expectRoute.StartsWith("r15-sdr-"))||(r15c&&expectRoute.StartsWith("r15c-hdr-"))||(r15e&&expectRoute.StartsWith("r15e-hdr-"))||(r15f&&expectRoute.StartsWith("r15f-hdr-"))||(r15g&&expectRoute.StartsWith("r15g-hdr-"))||r15h||(r15k&&expectRoute.Contains("-hdr-"))||r15m;
        bool r21Hdr=R21HdrOverlay(expectRoute),r21Ai=R21AiOverlay(expectRoute);
        bool r12=r15||r15c||r15d||r15e||r15f||r15g||r15h||r15i||r15j||r15k||r15m||r15n||r16b||r14Gpu||R12Temporal(expectRoute)||R12601(expectRoute)||R13Hdr(expectRoute)||r21Ai,r12Field=R12Field(expectRoute),r12Ai=expectRoute=="r12-ai"||r21Ai,r12Mixed=R12Mixed(expectRoute),r12601=R12601(expectRoute);
        if(r13Plate&&(String.IsNullOrEmpty(plate)||r14Plate==String.IsNullOrEmpty(lut)))throw new ArgumentException("R13d Plate asset mismatch");
        if(r15c&&(String.IsNullOrEmpty(plate)||String.IsNullOrEmpty(lut)))throw new ArgumentException("R15c Plate and LUT required");
        if(r15d&&(r15dPlate==String.IsNullOrEmpty(plate)||r15d601!=String.IsNullOrEmpty(lut)))throw new ArgumentException("R15d asset mismatch");
        if(r15e&&(!String.IsNullOrEmpty(plate)||String.IsNullOrEmpty(lut)))throw new ArgumentException("R15e LUT required");
        if(r15f&&(!String.IsNullOrEmpty(plate)||String.IsNullOrEmpty(lut)))throw new ArgumentException("R15f LUT required");
        if(r15g&&(!String.IsNullOrEmpty(plate)||String.IsNullOrEmpty(lut)))throw new ArgumentException("R15g LUT required");
        if(r15h&&(R15hPlate(expectRoute)==String.IsNullOrEmpty(plate)||String.IsNullOrEmpty(lut)))throw new ArgumentException("R15h assets differ");
        if(r15k&&(!String.IsNullOrEmpty(plate)||String.IsNullOrEmpty(lut)))throw new ArgumentException("R15k assets differ");
        if(r15m&&(!String.IsNullOrEmpty(plate)||String.IsNullOrEmpty(lut)))throw new ArgumentException("R15m LUT required; Plate forbidden");
        if(r16b&&(R16bPlate(expectRoute)==String.IsNullOrEmpty(plate)||String.IsNullOrEmpty(lut)))throw new ArgumentException("R16b asset mismatch");
        if(r15n&&(R15nPlate(expectRoute)==String.IsNullOrEmpty(plate)||String.IsNullOrEmpty(lut)))throw new ArgumentException("R15n LUT/Plate assets differ");
        if(r15j&&(R15jPlate(expectRoute)==String.IsNullOrEmpty(plate)||String.IsNullOrEmpty(lut)))throw new ArgumentException("R15j assets differ");
        if(r15i&&(R15iPlate(expectRoute)==String.IsNullOrEmpty(plate)||String.IsNullOrEmpty(lut)))throw new ArgumentException("R15i assets differ");
        if(r12&&!r15c&&!r15d&&!r15e&&!r15f&&!r15g&&!r15h&&!r15i&&!r15j&&!r15k&&!r15m&&!r15n&&!r16b&&(!String.IsNullOrEmpty(plate)||((r12Mixed||r14Gpu||r15Mixed)==String.IsNullOrEmpty(lut))))throw new ArgumentException("R12 no-grain asset mismatch");
        bool r11=expectRoute.StartsWith("r11-"),r11Cpu=expectRoute=="r11-hlg-overlay-cpu",r11Expand=expectRoute=="r11-hlg-expand-plate",r11Grain=r11&&expectRoute!="r11-hlg-overlay-control";
        if(r11&&(r11Grain==String.IsNullOrEmpty(plate)||!String.IsNullOrEmpty(lut)))throw new ArgumentException("R11 diagnostic asset mismatch");
        bool r10=expectRoute.StartsWith("r10-"),r10Hdr=r10&&expectRoute.EndsWith("-hdr"),r10Fruc=r10&&expectRoute.EndsWith("-fruc"),r10Field=r10&&expectRoute.EndsWith("-field"),r10X264=r10&&expectRoute.StartsWith("r10-x264"),r10H264=r10&&expectRoute.StartsWith("r10-h264");
        if(r10&&(String.IsNullOrEmpty(plate)||(expectRoute.EndsWith("-lut")!=!String.IsNullOrEmpty(lut))))throw new ArgumentException("R10 asset mismatch");
        bool r09=expectRoute.StartsWith("r09-"),r09Plate=r09&&expectRoute.Contains("-plate");
        if(r09&&((r09Plate!=!String.IsNullOrEmpty(plate))||(expectRoute.EndsWith("-lut")!=!String.IsNullOrEmpty(lut))))throw new ArgumentException("R09 asset mismatch");
        bool hdrAv1=expectRoute.StartsWith("r04-av1-hdr");
        bool hdrDigital=expectRoute=="r04-hdr-grade-fruc"||hdrAv1,av1Digital=expectRoute.StartsWith("r04-av1")||expectRoute.StartsWith("r09-av1");
        bool av1Grade=expectRoute.StartsWith("r04-av1-grade-")||expectRoute.StartsWith("r04-av1-hdr-grade-")||expectRoute.StartsWith("r04-av1-hdr-resize-grade-");
        bool gradeDigital=expectRoute=="r04-hevc-grade"||expectRoute=="r04-hdr-grade-fruc"||av1Grade;
        if(r04&&(!String.IsNullOrEmpty(plate)||gradeDigital==String.IsNullOrEmpty(lut)))throw new ArgumentException("R04 digital asset mismatch");
        bool hdr=av1PlateHdr||r28Hdr||hdrSdrAi||hdrAiPlate||hdrSvpPlate||r13Hdr||r11||r10Hdr||r09||r03||hdrDigital||UsesR01HdrConvertObserver(expectRoute)||r18&&(expectRoute.Contains("-hdr-")||expectRoute.StartsWith("r18-hdr-"));
        if((bool)Read(media,"IsHdr")!=hdr)throw new InvalidOperationException("Unexpected source HDR classification; test scope only");
        string gradeDefaults=gradeDigital&&!hdrDigital?SdrGradeDefaults(media):"";
        string gradeRange=gradeDigital&&!hdrDigital?SdrGradeRange(media):"tv";
        if(hdr&&!av1PlateHdr&&!r28&&!hdrSdrAiLut&&!hdrAiPlate&&!hdrSvpPlate&&!r03&&!hdrDigital&&!r09&&!r10&&!r11&&!r12Mixed&&!r13Plate&&!r15Mixed&&!r15c&&!r15e&&!r15f&&!r15g&&!r15h&&!r15i&&!r15j&&!r15k&&!r15m&&(!String.IsNullOrEmpty(plate)||!String.IsNullOrEmpty(lut)))throw new InvalidOperationException("R01h first smoke excludes Plate and LUT");
        if(r03&&(String.IsNullOrEmpty(plate)||String.IsNullOrEmpty(lut)))throw new ArgumentException("R03 grade requires both assets");
        object hw=New("HardwareCapabilityRequest");
        Set(hw,"AppRoot",root);Set(hw,"FfmpegPath",ffmpeg);Set(hw,"FrucFfmpegPath",ffmpeg);
        Set(hw,"SpecialFfmpegPath",ffmpeg);Set(hw,"FrucPerf","medium");Set(hw,"FrucGrid","auto");
        Set(hw,"NvencQueryPath",exe);Set(hw,"ForceDetection",false);
        object caps;
        using(var detector=(IDisposable)New("HardwareCapabilityCore")){
            object result=WaitCore(detector,new[]{hw},240);
            caps=Read(result,"Snapshot");
            Console.WriteLine(Read(caps,"Diagnostics"));
            if(!(bool)Read(caps,"Ready")||!(bool)Read(caps,(r18||r28||av1Plate)?"Av1Available":"HevcAvailable"))
                throw new InvalidOperationException(((r18||r28||av1Plate)?"AV1":"HEVC")+" hardware unavailable: "+Read(caps,"Error"));
            Console.WriteLine("GPU="+Read(caps,"GpuName")+" DRIVER="+Read(caps,"DriverVersion"));
        }
        // Legacy R18 SDR Digital Grain routes now use GPU borders when the actual signal and interop qualify.
        if((expectRoute=="r18-sdr-overlay-digital"||expectRoute=="r18-sdr-expand-digital")&&
            (bool)Read(caps,"VulkanP010CudaHevcAvailable")&&
            (bool)Static("G04cLutCore","MediaEligible",1).Invoke(null,new[]{media})&&
            (string)Static("G04cLutCore","RangeCode",1).Invoke(null,new[]{media})=="tv")
        {av1DigitalGpuBorder=true;r18Gpu=true;}
        if((r12||r17&&!hdrSdrAiLut||hdrSdrAiGpuLut||r18Gpu||r28)&&!(bool)Read(caps,"VulkanP010CudaHevcAvailable"))throw new InvalidOperationException("S4 Vulkan P010 CUDA interop probe failed; AV1 GPU border NOT_RUN");
        if(libAi||libNvFruc){
            string dir=Environment.GetEnvironmentVariable("FGS_RL_R12_NVENC_DIR")??"";
            string engine=libAi?"NVENC_AI":"NVENC_FRUC";
            string why=(string)Static("NvencInterpolationCore","HardwareReason",2).Invoke(null,new object[]{engine,Read(caps,"GpuName")});
            if(why.Length!=0||!File.Exists(Path.Combine(dir,"NVEncC64.exe")))throw new InvalidOperationException("PLATE_CAPABILITY_NOT_RUN: "+why+" NVEncC path="+dir);
            Static("NvencInterpolationCore","Inspect",3).Invoke(null,new object[]{root,dir,false});
            why=(string)Static("NvencInterpolationCore","Availability",4).Invoke(null,new object[]{root,dir,engine,Read(caps,"GpuName")});
            if(why.Length!=0)throw new InvalidOperationException("PLATE_CAPABILITY_NOT_RUN: "+why);
        }
        if(r12Ai||aiPlate||r28Ai){
            string dir=Environment.GetEnvironmentVariable("FGS_RL_R12_NVENC_DIR")??"";
            string unavailable=(string)Static("NvencInterpolationCore","HardwareReason",2).Invoke(null,new object[]{"NVENC_AI",Read(caps,"GpuName")});
            if(unavailable.Length!=0)throw new InvalidOperationException("R12_CAPABILITY_NOT_RUN: "+unavailable);
            if(!File.Exists(Path.Combine(dir,"NVEncC64.exe")))throw new InvalidOperationException("R12_CAPABILITY_NOT_RUN: NVEncC64.exe missing");
            Static("NvencInterpolationCore","Inspect",3).Invoke(null,new object[]{root,dir,false});
            unavailable=(string)Static("NvencInterpolationCore","Availability",4).Invoke(null,new object[]{root,dir,"NVENC_AI",Read(caps,"GpuName")});
            if(unavailable.Length!=0)throw new InvalidOperationException("R12_CAPABILITY_NOT_RUN: "+unavailable);
        }
        if(av1Digital&&!(bool)Read(caps,"Av1Available"))throw new InvalidOperationException("AV1 hardware capability absent; encoding NOT_RUN");
        if((h264Digital||r10H264)&&!(bool)Read(caps,"H264Available"))throw new InvalidOperationException("H264 capability absent; encoding NOT_RUN");
        if(!r18&&!r28&&(hdr||r04)&&(!r09||r09Plate)&&!r11Cpu){
            if(!(bool)Read(caps,"VulkanP010CudaHevcAvailable"))throw new InvalidOperationException("Real Vulkan P010 CUDA HEVC probe failed; encoding NOT_RUN");
            // Reference disables only the test object's positive interop qualification,
            // never forces a capability true or changes production settings.
            if(expectRoute=="hdr-existing"){
                Set(caps,"VulkanP010CudaHevcAvailable",false);
                Console.WriteLine("TEST ONLY: reference transport; real interop probe passed, qualification suppressed");
            }
        }
        if(r10Hdr){Set(caps,"VulkanP010CudaHevcAvailable",false);Console.WriteLine("R10 TEST ONLY: positive CUDA qualification suppressed for HDR fallback");}
        object snapshot=New("BridgeEnvironmentSnapshot");
        Set(snapshot,"Mode",r10X264?"X264":av1Digital?"AV1":h264Digital||r10H264?"H264":"HEVC");Set(snapshot,"Speed","FAST");Set(snapshot,"Container","MKV");
        Set(snapshot,"BitrateMode","MANUAL");Set(snapshot,"Bitrate",r21Hdr||r21Ai?50000L:20000L);
        Set(snapshot,"NvencRateControl","CQ");Set(snapshot,"NvencCq",r21Hdr||r21Ai?"12":"21");
        Set(snapshot,"FpsMode","SOURCE");Set(snapshot,"HdrPolicy",(hdrSvpPlate||hdrAiPlate)?"PRESERVE":r13Hdr?(expectRoute.EndsWith("-preserve")?"PRESERVE":"SDR"):hdr&&!r09&&!r10Hdr&&!r11?"SDR":"PRESERVE");
        if(hdr)Set(snapshot,"TonemapAlgo",r13Hdr?"hable":hdrDigital?(hdrAv1&&!frucDigital?"mobius":"hable"):r03?(frucGrade?"hable":"mobius"):"spline");
        Set(snapshot,"AudioMode","COPY");Set(snapshot,"HevcSpatialAq","8");
        Set(snapshot,"Deinterlace",r17Bob||r10Field||r12Field||r15dBob||r15iBob?"AUTO":"OFF");if(r17Bob||r15iBob||r15dBob||r10Field||expectRoute=="r12-bob-cuda"||expectRoute=="r12-mixed-bob"||expectRoute=="r14-pal-bob")Set(snapshot,"DeintMethod","BWDIF_CUDA");
        if(expectRoute=="r12-bob-vulkan")Set(snapshot,"DeintMethod","BWDIF_VULKAN");
        if(expectRoute=="r12-bob-w3fdif")Set(snapshot,"DeintMethod","W3FDIF");
        if(r10X264){Set(snapshot,"X264PassMode","VBR1");Set(snapshot,"X264Preset","faster");}
        Set(snapshot,"GrainEnabled",r17?r17Plate:R16bPlate(expectRoute)||R16cDigital(expectRoute)||R15nPlate(expectRoute)||R15nDigital(expectRoute)||r15k||r15j||R15iPlate(expectRoute)||R15hPlate(expectRoute)||r15g||r15f||r15dPlate||r15c||r15Digital||r13Plate||!r12&&(r11?r11Grain:r10||r09||r03||r04||!hdr&&(!expectRoute.StartsWith("lut-")||expectRoute.StartsWith("lut-plate-"))));
        Set(snapshot,"GrainMode",String.IsNullOrEmpty(plate)?0:1);Set(snapshot,"ProceduralStrength",55);
        Set(snapshot,"GrainPlatePath",plate??"");Set(snapshot,"GrainRoot",String.IsNullOrEmpty(plate)?"":Path.GetDirectoryName(plate));
        Set(snapshot,"ScannedGrainStrengthPercent",80);
        Set(snapshot,"LutEnabled",!String.IsNullOrEmpty(lut));Set(snapshot,"LutPath",lut??"");Set(snapshot,"LutStrength",75);
        Set(snapshot,"TempMode","CUSTOM");Set(snapshot,"TempCustomDir",temp);
        Set(snapshot,"OutputMode","CUSTOM");Set(snapshot,"OutputCustomDir",output);
        if(expectRoute=="r12-svp"||expectRoute=="r12-mixed-svp"||r17Svp)ConfigureR12Svp(snapshot);
        if(r18){
            Set(snapshot,"Mode","AV1");Set(snapshot,"Av1",true);
            Set(snapshot,"GrainEnabled",expectRoute.EndsWith("-native")||expectRoute.EndsWith("-digital")||expectRoute.EndsWith("-fgsim"));
            Set(snapshot,"GrainMode",expectRoute.EndsWith("-digital")?3:expectRoute.EndsWith("-fgsim")?4:0);
            Set(snapshot,"FilmBorderMode","CLASSIC_WEAVE");
            Set(snapshot,"FilmBorderExpandPx",expectRoute.Contains("-expand-")?"48":"0");
            Set(snapshot,"Container",expectRoute.Contains("-expand-")?"MP4":"MKV");
            Set(snapshot,"NvencRateControl","VBR");Set(snapshot,"Bitrate",20000L);
            Set(snapshot,"HdrPolicy",expectRoute.Contains("-convert-")?"SDR":"PRESERVE");
            Set(snapshot,"TonemapAlgo","hable");
        }
        if(av1Plate){
            Set(snapshot,"Mode","AV1");Set(snapshot,"Av1",true);Set(snapshot,"GrainEnabled",true);Set(snapshot,"GrainMode",5);
            Set(snapshot,"FilmBorderMode",av1PlateBorder?"CLASSIC_WEAVE":"OFF");Set(snapshot,"FilmBorderExpandPx",av1PlateExpand?"48":"0");Set(snapshot,"NvencRateControl","VBR");Set(snapshot,"HdrPolicy","PRESERVE");
            if(!av1PlateLib){
                string rejected=(string)Static("NativeAv1Core","PlateRejection",3).Invoke(null,new[]{media,caps,Static("BridgeEnvironmentCore","Build",1).Invoke(null,new[]{snapshot})});
                HdrRequire(rejected.Length==0,"AV1 Plate preflight: "+rejected);
            }else{
                Set(snapshot,"HdrPolicy",expectRoute.Contains("-convert")?"SDR":"PRESERVE");Set(snapshot,"TonemapAlgo","hable");
                Set(snapshot,"Deinterlace",libField?"AUTO":"OFF");
                if(libField)Set(snapshot,"DeintMethod",expectRoute.EndsWith("-cuda")?"BWDIF_CUDA":expectRoute.EndsWith("-vulkan")?"BWDIF_VULKAN":"W3FDIF");
                if(libSvp||libEcho||libAi||libNvFruc||libFruc){
                    Set(snapshot,"SvpInterpolate",true);
                    Set(snapshot,"InterpolationEngine",libEcho?"ECHOFG":libSvp?"SVP":libAi?"NVENC_AI":libNvFruc?"NVENC_FRUC":"FRUC");
                    Set(snapshot,"InterpolationTargetFps","2x");
                    ConfigureR12Svp(snapshot);
                    Set(snapshot,"SvpHdrBackend","GPU16");
                    if(libEcho){Set(snapshot,"EchoSceneThreshold","10");Set(snapshot,"EchoAnalysisScale","2");}
                }
            }
        }
        if(r28)ConfigureR28Snapshot(snapshot,expectRoute);
        var state=(IDictionary<string,string>)Static("BridgeEnvironmentCore","Build",1).Invoke(null,new[]{snapshot});
        // Never use the live FGS configuration. No forced capability flags.
        if(r11){state["FG_FILM_BORDER_MODE"]="CLASSIC_STATIC";state["FG_FILM_BORDER_EXPAND_PX"]=r11Expand?"48":"0";}
        if(r12||r13Plate){
            state["FG_FILM_BORDER_MODE"]="CLASSIC_STATIC";state["FG_FILM_BORDER_EXPAND_PX"]="48";
            if(!r15&&!r15c&&!r15d&&!r15e&&!r15f&&!r15g&&!r15h&&!r15i&&!r15j&&!r15k&&!r15m&&!r15n&&!r16b&&!r14Gpu&&!r12Field&&!r12601&&!r13Hdr){state["FG_SVP_INTERPOLATE"]="1";state["FG_INTERPOLATION_ENGINE"]=r12Ai?"NVENC_AI":"SVP";state["FG_INTERPOLATION_TARGET_FPS"]="2x";}
            if(r12Ai)state["FG_NVENC_DIR"]=Environment.GetEnvironmentVariable("FGS_RL_R12_NVENC_DIR");
        }
        if(r21Hdr||r21Ai){state["FG_FILM_BORDER_MODE"]="DARK_STATIC";state["FG_FILM_BORDER_EXPAND_PX"]="0";}
        state["FG_ENCODE_PREVIEW"]="0";
        state["FG_KEEP_FAILED"]="0";
        state["FG_LUT_PROCESSING_MODE"]=expectRoute.EndsWith("-cpu")||r12Mixed||r15Mixed||r15c&&r13Hdr||r15e||r15f||r15h&&expectRoute.EndsWith("-preserve")?"CPU":"GPU";
        if(r15e)SetupR15eSubtitles(root,state);
        if(r15m){state["FG_GRAIN_ENABLED"]="0";state["FG_HDR_POLICY"]="SDR";state["FG_LUT_PROCESSING_MODE"]="GPU";SetupR15mSubtitles(root,state);}
        if(r16b){ConfigureR16b(state,expectRoute);if(R16cSubtitle(expectRoute))SetupR16cSubtitles(root,state);}
        if(r15n){state["FG_HDR_POLICY"]="AUTO";state["FG_LUT_PROCESSING_MODE"]="GPU";SetupR15mSubtitles(root,state);}
        if(R15lRoute(expectRoute)||r15k||r15j||r15m||(r15i&&expectRoute!="r15i-601-lut-cpu")){state["FG_COLOR_GRADE"]="4,0,0,0,0,0,0,0,0,0,0,0";state["FG_COLOR_ENABLED"]="1";}
        if(r15Mixed||r15c&&r13Hdr||(r15f||r15h)&&expectRoute.EndsWith("-preserve")){state["FG_COLOR_ENABLED"]="1";state["FG_COLOR_CONTRAST"]="1.08";state["FG_COLOR_BRIGHTNESS"]="0";state["FG_COLOR_SATURATION"]="1.10";state["FG_COLOR_GAMMA"]="1";}
        if(r14Plate||r12Mixed){
            state["FG_COLOR_GRADE"]="4,0,0,0,0,0,0,0,0,0,0,0";state["FG_COLOR_ENABLED"]="1";
        }
        if(r12Mixed||r14Gpu||r15Mixed||r15c||r15d||r15e||r15f||r15g||r15h||r15i||r15j||r15k||r15m||r15n){
            state["FG_RESIZE_MODE"]="720";state["FG_RESIZE_ALGORITHM"]="LANCZOS";
            state["FG_CINEMATIC_FRAME"]="1";state["FG_FRAME_MODE"]="CROP";state["FG_CINEMATIC_BARS"]="0";
            state["FG_RESIZE_CROP_AFTER"]="true";state["FG_RESIZE_CROP_MARGINS"]="8,12,8,12";
        }
        if(r12601||r13Hdr||r14Gpu||r15||r15c||r15d||r15e||r15f||r15g||r15h||r15i||r15j||r15k||r15n){
            state["FG_FILM_BORDER_MODE"]="CLASSIC_WEAVE";state["FG_FILM_BORDER_AMP"]="1";
            state["FG_FILM_BORDER_SPEED"]="1";state["FG_FILM_BORDER_FREQUENCY"]="1";
        }
        if(r03){
            state["FG_COLOR_GRADE"]="4,0,0,0,0,0,0,0,0,0,0,0";state["FG_COLOR_ENABLED"]="1";
            state["FG_RESIZE_MODE"]="720";state["FG_RESIZE_ALGORITHM"]="LANCZOS";
            if(frucGrade){
                state["FG_FPS_MODE"]="AUTO";state["FG_SVP_INTERPOLATE"]="1";state["FG_INTERPOLATION_ENGINE"]="FRUC";
                state["FG_INTERPOLATION_TARGET_FPS"]="2x";state["FG_FRUC_PERF"]="medium";state["FG_FRUC_GRID"]="auto";
            }
        }
        if(gradeDigital){
            state["FG_LUT_PROCESSING_MODE"]=expectRoute.EndsWith("-cpu")||expectRoute=="r04-hevc-grade"?"CPU":"GPU";state["FG_COLOR_GRADE"]="4,0,0,0,0,0,0,0,0,0,0,0";state["FG_COLOR_ENABLED"]="1";
        }
        if(expectRoute.Contains("-resize-")){state["FG_RESIZE_MODE"]="720";state["FG_RESIZE_ALGORITHM"]="LANCZOS";}
        if(expectRoute=="r04-av1-hdr-resize-grade-crop-gpu-fruc"){
            state["FG_CINEMATIC_FRAME"]="1";state["FG_FRAME_MODE"]="CROP";state["FG_CINEMATIC_BARS"]="0";
            state["FG_RESIZE_CROP_AFTER"]="true";state["FG_RESIZE_CROP_MARGINS"]="7,11,9,13";
        }
        if(expectRoute=="r04-av1-hdr-grade-standalone-crop-gpu-fruc"){
            state["FG_CINEMATIC_FRAME"]="1";state["FG_FRAME_MODE"]="CROP";state["FG_CINEMATIC_BARS"]="0";
            state["FG_CROP_MARGINS"]="8,12,8,12";state["FG_RESIZE_CROP_AFTER"]="false";
        }
        if(expectRoute=="r04-av1-hdr-grade-bars-sub-gpu-fruc"){
            state["FG_CINEMATIC_FRAME"]="1";state["FG_FRAME_MODE"]="LETTERBOX";state["FG_CINEMATIC_BARS"]="0";state["FG_CROP_MARGINS"]="0,80,0,80";
            string subtitle=Path.Combine(root,"RL06f test & ( ) ^ % !.srt");
            File.WriteAllText(subtitle,"1\r\n00:00:00,500 --> 00:00:02,500\r\nFGS R06f - FIRST\r\n\r\n2\r\n00:00:03,500 --> 00:00:06,500\r\nFGS R06f - SECOND\r\n",new System.Text.UTF8Encoding(false));
            state["FG_SUBTITLE"]="1";state["FG_SUB_MODE"]="EXTERNAL";state["FG_SUB_PATH"]=subtitle;state["FG_SUB_FONT"]="Arial";state["FG_SUB_FONT_SIZE"]="58";state["FG_SUB_MARGINV"]="100";
        }
        if(frucDigital||r10Fruc){
            state["FG_SVP_INTERPOLATE"]="1";state["FG_INTERPOLATION_ENGINE"]="FRUC";state["FG_INTERPOLATION_TARGET_FPS"]="2x";state["FG_FRUC_PERF"]="medium";state["FG_FRUC_GRID"]="auto";
        }
        if(r17){
            state["FG_FILM_BORDER_MODE"]=hdrSdrAiLut&&!r27Expand?"OFF":R20Static(expectRoute)?"CLASSIC_STATIC":"CLASSIC_WEAVE";state["FG_FILM_BORDER_AMP"]="1";state["FG_FILM_BORDER_SPEED"]="1";state["FG_FILM_BORDER_FREQUENCY"]="1";
            state["FG_FILM_BORDER_EXPAND_PX"]=(expectRoute=="r17-classic-cpu"||R23Overlay(expectRoute)||(hdrSdrAi&&!r27Expand))?"0":"48";
            state["FG_GRAIN_ENABLED"]=r17Plate?"1":"0";state["FG_DEINTERLACE"]=r17Bob?"AUTO":"OFF";
            state["FG_DEINT_METHOD"]="BWDIF_CUDA";
            state["FG_LUT_PROCESSING_MODE"]=hdrSdrAiGpuLut?"GPU":"CPU";
            if(expectRoute=="r17-classic-cpu"){
                state["FG_COLOR_ENABLED"]="1";state["FG_COLOR_CONTRAST"]="1.08";state["FG_COLOR_BRIGHTNESS"]="0";state["FG_COLOR_SATURATION"]="1.10";state["FG_COLOR_GAMMA"]="1";
            }
            if(r17Svp||aiPlate){state["FG_SVP_INTERPOLATE"]="1";state["FG_INTERPOLATION_ENGINE"]=aiPlate?"NVENC_AI":"SVP";state["FG_INTERPOLATION_TARGET_FPS"]="2x";}
            if(expectRoute==HdrAiGradeRoute)state["FG_COLOR_GRADE"]="4,0,0,0,0,0,0,0,0,0,0,0";
            if(aiPlate)state["FG_NVENC_DIR"]=Environment.GetEnvironmentVariable("FGS_RL_R12_NVENC_DIR");
            if(hdrSvpPlate)state["FG_SVP_HDR_BACKEND"]="GPU16";
            if(r17Hwd)state["FG_GPU_DECODE"]="1";
        }
        if(r28){
            ConfigureR28State(state,expectRoute,Environment.GetEnvironmentVariable("FGS_RL_R12_NVENC_DIR"));
            LogR28Admission(media,caps,state,lut);
            HdrRequire(R28CanonicalLut(exe,lut),"R28 selected CUBE failed the actual production normalized LUT parser");
        }
        if(av1PlateLib){
            state["FG_LUT_PROCESSING_MODE"]=expectRoute.Contains("-cpu")?"CPU":"GPU";
            if(libAi||libNvFruc)state["FG_NVENC_DIR"]=Environment.GetEnvironmentVariable("FGS_RL_R12_NVENC_DIR");
            if(libFruc){state["FG_FRUC_PERF"]="medium";state["FG_FRUC_GRID"]="auto";}
            if(expectRoute.Contains("-bars")){
                state["FG_CINEMATIC_FRAME"]="1";state["FG_FRAME_MODE"]="LETTERBOX";state["FG_CINEMATIC_BARS"]="1";state["FG_CROP_MARGINS"]="0,80,0,80";
            }
            if(expectRoute.Contains("-crop")){
                state["FG_CINEMATIC_FRAME"]="1";state["FG_FRAME_MODE"]="CROP";state["FG_CINEMATIC_BARS"]="0";
                state["FG_CROP_MARGINS"]="8,12,8,12";
                if(expectRoute.Contains("-resize")){
                    state["FG_RESIZE_MODE"]="720";state["FG_RESIZE_ALGORITHM"]="LANCZOS";
                    state["FG_RESIZE_CROP_AFTER"]="true";state["FG_RESIZE_CROP_MARGINS"]="8,12,8,12";
                }
            }
            if(expectRoute.Contains("-bilateral")){
                state["FG_PRE_BILATERAL_ENABLED"]="true";state["FG_PRE_BILATERAL_SIGMA_S"]="3";state["FG_PRE_BILATERAL_SIGMA_R"]="0.05";state["FG_PRE_BILATERAL_PLANES"]="1";
            }
            if(expectRoute.Contains("-cc")){
                state["FG_COLOR_ENABLED"]="1";state["FG_COLOR_CONTRAST"]="1.08";state["FG_COLOR_BRIGHTNESS"]="0";state["FG_COLOR_SATURATION"]="1.10";state["FG_COLOR_GAMMA"]="1";
            }
            if(expectRoute.Contains("-grade")){state["FG_COLOR_ENABLED"]="1";state["FG_COLOR_GRADE"]="4,0,0,0,0,0,0,0,0,0,0,0";}
            if(expectRoute.Contains("-sub"))SetupR15eSubtitles(root,state);
            HdrRequire((bool)Read(caps,"VulkanP010CudaHevcAvailable"),"PLATE_CAPABILITY_NOT_RUN: Vulkan P010 CUDA qualification");
            HdrRequire((bool)Read(media,"IsInterlaced")==libField,"Unexpected source field order");
        }
        if(hwdProduction)state["FG_GPU_DECODE"]="1";
        if(hwdD3dSelected){
            // Only the backend-selection result is supplied by the test harness.
            // The shipping second preparation, binding and execution are unchanged.
            state["FG_HWD_BACKEND"]="d3d11va";state["FG_HWD_SOURCE"]=input;
            state.Remove("FG_HWD_PLAN");
        }
        bool libPreview=av1PlateLib&&expectRoute.EndsWith("-preview",StringComparison.Ordinal);
        if(libPreview){
            int seconds=Math.Min(5,(int)Math.Floor(double.Parse((string)Read(media,"Duration"),CultureInfo.InvariantCulture)-0.1));
            HdrRequire(seconds>=1,"PLATE_CAPABILITY_NOT_RUN: source too short for a real preview cut");
            state["FG_ENCODE_PREVIEW"]="1";state["FG_PREVIEW_START"]="00:00:00";state["FG_PREVIEW_SECONDS"]=seconds.ToString(CultureInfo.InvariantCulture);
        }
        object[] prepare={root,input,media,state,caps,false,null,""};
        if(!(bool)Static("NativeExecutionPreparationCore",hwdD3dSelected?"TryPrepareCore":"TryPrepare",8).Invoke(null,prepare))
            throw new InvalidOperationException("Production preparation rejected: "+prepare[7]);
        object req=Read(prepare[6],"ExecutionRequest");
        if(libPreview){
            HdrRequire(Read(req,"ContinueAfterStages")!=null,"Actual preview must use deferred preparation");
            var clips=(IList<string>)Read(req,"TemporaryFiles");
            HdrRequire(clips.Count==1&&Inside(clips[0],root),"Preview clip isolation");
            string captured=Path.Combine(root,"preview_source"+Path.GetExtension(clips[0]));
            string captureError="";
            Set(req,"SkipPreviewSpool",true);
            using(var core=(IDisposable)New("BridgeExecutionCore")){
                EventInfo evt=core.GetType().GetEvent("LogLine",I);
                Delegate handler=Handler(evt,delegate(object v){
                    string line=(string)Read(v,"Line");Console.WriteLine(line);
                    if(line.Contains("[Preview] actual_clip_seconds=")){
                        try{if(!File.Exists(captured))File.Copy(clips[0],captured);}
                        catch(Exception ex){captureError=ex.ToString();}
                    }
                });
                evt.AddEventHandler(core,handler);
                try{
                    object result=Read(WaitCore(core,new[]{req},620),"Result");
                    HdrRequire((int)Read(result,"ExitCode")==0&&!(bool)Read(result,"Cancelled")&&Read(result,"Exception")==null,"Real preview execution: "+Read(result,"Exception"));
                }finally{evt.RemoveEventHandler(core,handler);}
            }
            HdrRequire(File.Exists(captured)&&captureError.Length==0,"Actual cut evidence missing: "+captureError);
            string[] outputs=Directory.GetFiles(output,"*.mkv");HdrRequire(outputs.Length==1,"One preview result required");
            HdrRequire(Inside(outputs[0],output)&&File.Exists(outputs[0]),"Completed preview output isolation");
            Console.WriteLine("[RL PlateLib] actual preview execution PASS: "+expectRoute);
            return;
        }
        bool started=false;
        try{
            if(hwdD3dSelected){
                Static("SharedInputTimelineCore","Bind",5).Invoke(null,new object[]{req,input,ffprobe,media,false});
                Console.WriteLine("[RL R07] TEST-selected D3D11VA; real second preparation and timeline binding");
            }
            var outputs=(IList<string>)Read(req,"OutputFiles");
            if(outputs==null||outputs.Count!=1)throw new InvalidOperationException("Smoke case requires one registered output");
            foreach(string path in outputs)CheckOwned(path,output);
            if(Read(req,"ContinueAfterStages")!=null)throw new InvalidOperationException("Deferred stage not supported by R00b smoke adapter");
            if(new DriveInfo(Path.GetPathRoot(root)).AvailableFreeSpace<2L*1024*1024*1024)
                throw new IOException("Insufficient isolated test workspace (2 GiB)");
            var args=(IList<string>)Read(req,"PixelGrainEncodeArguments");
            if(hwdDiagnostic){
                // Test-only: select on the already prepared G05d graph, leaving production admission unchanged.
                // The real execution core will inject the source-bound backend at ProcessStart.
                var requested=new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);
                requested["FG_GPU_DECODE"]="1";
                object[] selection={root,input,req,requested,null,""};
                bool selected=(bool)Static("HardwareDecodeCore","Select",6).Invoke(null,selection);
                Console.WriteLine("[RL R07] selection: "+selection[5]);
                if(!selected)throw new InvalidOperationException("R07 hardware backend not selected; encoding NOT_RUN");
                var selectedState=(IDictionary<string,string>)selection[4];
                string backend=(string)Static("HardwareDecodeCore","ProducerBackend",2).Invoke(null,new object[]{input,selectedState});
                if(backend!="cuda"&&backend!="d3d11va")throw new InvalidOperationException("R07 source/backend not bound; encoding NOT_RUN");
                var env=(IDictionary<string,string>)Read(req,"Environment");
                env["FG_HWD_BACKEND"]=backend;env["FG_HWD_SOURCE"]=selectedState["FG_HWD_SOURCE"];
                Console.WriteLine("[RL R07] bound backend="+backend+"; TEST ONLY; original G05d graph retained");
            }
            if(hwdD3dDiagnostic){
                // Test adapter only: exercise the otherwise unreachable fallback backend.
                // No independent probe or simulated capability is counted as proof.
                var env=(IDictionary<string,string>)Read(req,"Environment");
                if(env.ContainsKey("FG_S4_GPU_BORDER_ACTIVE")&&env["FG_S4_GPU_BORDER_ACTIVE"]=="1")
                    throw new InvalidOperationException("R07 D3D11VA S4 exclusion; encoding NOT_RUN");
                env["FG_HWD_BACKEND"]="d3d11va";env["FG_HWD_SOURCE"]=input;
                if((string)Static("HardwareDecodeCore","ProducerBackend",2).Invoke(null,new object[]{input,env})!="d3d11va")
                    throw new InvalidOperationException("R07 D3D11VA source binding failed; encoding NOT_RUN");
                Console.WriteLine("[RL R07] bound backend=d3d11va; TEST ONLY; original G05d graph retained");
            }
            if(hwdProduction){
                var env=(IDictionary<string,string>)Read(req,"Environment");
                string backend=(string)Static("HardwareDecodeCore","ProducerBackend",2).Invoke(null,new object[]{input,env});
                if(backend!=(hwdD3dSelected?"d3d11va":"cuda")||!Path.GetFileNameWithoutExtension(outputs[0]).EndsWith("_HWD",StringComparison.Ordinal))
                    throw new InvalidOperationException("R07 production backend binding/output suffix absent; encoding NOT_RUN");
                Console.WriteLine("[RL R07] bound backend="+backend+"; PRODUCTION preparation");
            }
            if(r03){
                var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                if(stages.Count!=1)throw new InvalidOperationException("Expected single merged R03 stage");
                object stage=stages[0];
                if(frucGrade){
                    args=(IList<string>)Read(stage,"FrucArguments");
                    if((int)Read(stage,"FrucPlateDirectRoute")!=6)throw new InvalidOperationException("A09f normalized FRUC transport not planned; encoding NOT_RUN");
                }
                if(!((string)Read(req,"ExecutionNotice")).Contains("[Color grade] 33³ composed LUT")||!Path.GetFileName(outputs[0]).Contains("_CC_"))
                    throw new InvalidOperationException("R03 composed grade missing; encoding NOT_RUN");
                Action observer=(Action)Read(stage,"PreparedObserver");
                Set(stage,"PreparedObserver",new Action(delegate{
                    if(observer!=null)observer();
                    CheckR03GradeCommand((string)Read(stage,"DirectArguments"),expectRoute);
                    Console.WriteLine("[RL R03] pre-encode actual prepared graph PASS: "+expectRoute);
                }));
            }
            if(r04){
                var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                if(stages.Count!=(av1Digital?2:1))throw new InvalidOperationException("Unexpected R04 stage count");
                if(av1Digital&&!((string)Read(stages[1],"StageText")).StartsWith("AV1 container remux",StringComparison.Ordinal))throw new InvalidOperationException("Expected AV1 remux stage");
                object stage=stages[0];
                if(frucDigital)args=(IList<string>)Read(stage,"FrucArguments");
                if(gradeDigital&&(!((string)Read(req,"ExecutionNotice")).Contains("[Color grade] 33³ composed LUT")||!Path.GetFileName(outputs[0]).Contains("_CC_")))throw new InvalidOperationException("R04 composed grade missing; encoding NOT_RUN");
                if(av1Grade&&!outputs[0].EndsWith(hdrAv1?(frucDigital?(expectRoute=="r04-av1-hdr-grade-bars-sub-gpu-fruc"?"_G_SDR_Hable_SUB.mkv":"_G_SDR_Hable.mkv"):"_C_SDR_Mobius.mkv"):(expectRoute.EndsWith("-cpu")?"_C.mkv":"_G.mkv"),StringComparison.Ordinal))throw new InvalidOperationException("AV1 final LUT route name differs");
                Action observer=(Action)Read(stage,"PreparedObserver");
                Set(stage,"PreparedObserver",new Action(delegate{
                    if(observer!=null)observer();
                    string finalCommand=(string)Read(stage,"DirectArguments");
                    Console.WriteLine("[RL R04] actual prepared command: "+finalCommand);
                    CheckR04DigitalCommand(finalCommand,expectRoute,gradeDefaults,gradeRange);
                    if(hwdDiagnostic||hwdD3dDiagnostic||hwdProduction){
                        var env=(IDictionary<string,string>)Read(req,"Environment");
                        var apply=Static("HardwareDecodeCore","ApplyArguments",3);
                        string tool=(string)Read(stage,"ToolPath");
                        string actual=(string)apply.Invoke(null,new object[]{tool,finalCommand,env});
                        var tokens=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{actual});
                        int i=tokens.IndexOf("-i"), h=tokens.IndexOf("-hwaccel");
                        if(i<2||i+1>=tokens.Count||h!=i-2||tokens[h+1]!=env["FG_HWD_BACKEND"]||
                           !String.Equals(Path.GetFullPath(tokens[i+1]),Path.GetFullPath(input),StringComparison.OrdinalIgnoreCase))
                            throw new InvalidOperationException("R07 actual source injection missing; encoding NOT_RUN");
                        if(av1Digital){
                            string mux=(string)Read(stages[1],"DirectArguments");
                            if((string)apply.Invoke(null,new object[]{Read(stages[1],"ToolPath"),mux,env})!=mux)
                                throw new InvalidOperationException("R07 remux would receive HWD; encoding NOT_RUN");
                        }
                        if(tokens.Contains("-loglevel")||tokens.Contains("-v")||tokens.Contains("-hwaccel_output_format"))
                            throw new InvalidOperationException("R07 diagnostic command has unexpected decode/log options");
                        Set(stage,"DirectArguments","-loglevel debug "+finalCommand);
                        Console.WriteLine("[RL R07] actual source injection/remux isolation PASS");
                    }
                    if(gradeRange=="pc")CheckPcDigitalFrames(finalCommand,ffmpeg,(string)Read(req,"WorkingDirectory"),frucDigital);
                    Console.WriteLine("[RL R04] pre-encode actual prepared graph PASS: "+expectRoute);
                }));
            }
            if(r11){
                string outputName=Path.GetFileNameWithoutExtension(outputs[0]);
                if(!outputName.Contains("_FILMCLASSIC35S")||outputName.Contains("_EXPNAT")!=r11Expand)
                    throw new InvalidOperationException("R11 unexpected production border output name");
                var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                if(stages.Count!=1)throw new InvalidOperationException("R11 requires one ordinary encode stage");
                object stage=stages[0];Action observer=(Action)Read(stage,"PreparedObserver");
                Set(stage,"PreparedObserver",new Action(delegate{
                    if(observer!=null)observer();
                    string command=(string)Read(stage,"DirectArguments");
                    var actual=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{command});
                    int f=actual.IndexOf("-filter_complex");
                    if(f<0||f+1>=actual.Count||!actual.Contains("hevc_nvenc"))throw new InvalidOperationException("R11 actual encode graph missing");
                    string r11Graph=actual[f+1];
                    bool cuda=r11Graph.Contains("hwupload=derive_device=cuda");
                    if(cuda==r11Cpu||r11Graph.Contains("blend_vulkan=")!=r11Grain||
                       (r11Expand?!r11Graph.Contains("overlay_vulkan="):r11Cpu?!r11Graph.Contains("overlay=eof_action=repeat"):!r11Graph.Contains("libplacebo=inputs=2"))||
                       (!r11Grain&&!r11Graph.Contains("[fgsfilm_clock_src]")))
                        throw new InvalidOperationException("R11 actual border graph differs; encoding NOT_RUN");
                    if(r11Grain)CheckR11FixedGraph(r11Graph,r11Cpu,r11Expand);
                    File.WriteAllText(Path.Combine(root,"r11_actual_command.txt"),command);
                    Console.WriteLine("[RL R11] pre-encode production graph PASS: "+expectRoute);
                    string cwd=(string)Read(req,"WorkingDirectory"),tool=(string)Read(stage,"ToolPath");
                    if(r11Grain)R11Trace(tool,cwd,root,R11TraceArguments(actual,true,r11Cpu),"raw_plate");
                    R11Trace(tool,cwd,root,R11TraceArguments(actual,false,r11Cpu,r11Grain),"raw_border");
                }));
            }
            if(r09){
                string range=(string)Read(media,"ColorRange"),trc=(string)Read(media,"ColorTransfer");
                if(!(bool)Read(req,"PixelGrainHdr"))throw new InvalidOperationException("R09 HDR preservation flag missing");
                CheckR09Graph(args,expectRoute,range,trc);
                var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                if(stages.Count!=(av1Digital?2:1))throw new InvalidOperationException("R09 unexpected stage count");
                if(av1Digital&&!((string)Read(stages[1],"StageText")).StartsWith("AV1 container remux",StringComparison.Ordinal))throw new InvalidOperationException("R09 AV1 remux stage missing");
                object stage=stages[0];Action observer=(Action)Read(stage,"PreparedObserver");
                Set(stage,"PreparedObserver",new Action(delegate{
                    if(observer!=null)observer();
                    string actual=(string)Read(stage,"DirectArguments");
                    var tokens=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{actual});
                    CheckR09Graph(tokens,expectRoute,range,trc);
                    Console.WriteLine("[RL R09] pre-encode actual prepared graph PASS: "+expectRoute);
                }));
            }
            if(r10){
                CheckR10Name(outputs[0],expectRoute);
                if(args==null||!args.Contains(R10Encoder(expectRoute)))throw new InvalidOperationException("R10 plan encoder absent");
                if(!r10Fruc)CheckR10Graph(args,expectRoute);
                var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                int observed=0;
                foreach(object stage in stages){
                    var original=(IList<string>)Read(stage,"OriginalArguments");
                    if(original==null||!original.Contains(R10Encoder(expectRoute)))continue;
                    observed++;object current=stage;Action previous=(Action)Read(current,"PreparedObserver");
                    Set(current,"PreparedObserver",new Action(delegate{
                        if(previous!=null)previous();
                        var actual=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{(string)Read(current,"DirectArguments")});
                        CheckR10Graph(actual,expectRoute);
                        Console.WriteLine("[RL R10] pre-encode actual prepared graph PASS: "+expectRoute);
                    }));
                }
                if(observed!=1)throw new InvalidOperationException("R10 expected one actual encode stage");
            }
            if(r13Plate){
                CheckR13PlateGraph(args,false);
                HdrRequire(Path.GetFileName(outputs[0]).Contains("_EXPNAT")&&Path.GetFileName(outputs[0]).Contains("_FG_"),"R13d actual Plate name");
                var plateStages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))plateStages.Add(st);
                HdrRequire(plateStages.Count==1,"R13d one actual merged stage");
                object plateStage=plateStages[0];Action plateObserver=(Action)Read(plateStage,"PreparedObserver");
                Set(plateStage,"PreparedObserver",new Action(delegate{
                    if(plateObserver!=null)plateObserver();
                    string command=(string)Read(plateStage,"DirectArguments");
                    var actual=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{command});
                    CheckR13PlateGraph(actual,true);
                    string plateGraph=actual[actual.IndexOf("-filter_complex")+1];
                    int tone=plateGraph.IndexOf("libplacebo=tonemapping=hable:",StringComparison.Ordinal);
                    HdrRequire(plateGraph.Contains(",hwupload,split=2[basevk][fgsclock]")&&tone>=0&&tone<plateGraph.IndexOf("[basevk]",StringComparison.Ordinal)&&
                        plateGraph.Split(new[]{"libplacebo=tonemapping=hable:"},StringSplitOptions.None).Length==2&&plateGraph.Contains("[fgsart]libplacebo=inputs=1:"),"R13d Vulkan tone before Plate and dynamic art");
                    File.WriteAllText(Path.Combine(root,"r13_actual_command.txt"),command);
                    if(r14Plate)HdrRequire(plateGraph.IndexOf("lut3d=",StringComparison.Ordinal)>tone&&plateGraph.IndexOf("lut3d=",StringComparison.Ordinal)<plateGraph.IndexOf(",hwupload,split=2[basevk][fgsclock]",StringComparison.Ordinal)&&
                        Path.GetFileName(outputs[0]).Contains("_CC_")&&Path.GetFileName(outputs[0]).Contains("_C_"),"R14 actual composed CPU LUT before Plate and naming");
                    Console.WriteLine("[RL R13d] actual prepared graph PASS: "+expectRoute);
                    string tool=(string)Read(plateStage,"ToolPath"),cwd=(string)Read(req,"WorkingDirectory");
                    R11Trace(tool,cwd,root,R11TraceArguments(actual,true,false,true),"raw_plate");
                    R11Trace(tool,cwd,root,R11TraceArguments(actual,false,false,true),"raw_border");
                    HdrRequire(File.ReadAllText(Path.Combine(root,"raw_plate.status.txt"))=="PASS"&&File.ReadAllText(Path.Combine(root,"raw_border.status.txt"))=="PASS","R13d raw diagnostic process failure");
                }));
            }
            if(r15){
                string transfer=(string)Read(media,"ColorTransfer");
                Console.WriteLine("[RL R15] initial plan: "+String.Join(" ",args));
                CheckR15Graph(args,expectRoute,transfer,false);
                string name=Path.GetFileName(outputs[0]);
                HdrRequire(name.Contains("_EXPNAT")&&(name.Contains("_FG_DG55")==r15Digital),"R15 output naming: "+name);
                var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                HdrRequire(stages.Count==1,"R15 one actual encode stage");
                object stage=stages[0];Action previous=(Action)Read(stage,"PreparedObserver");
                Set(stage,"PreparedObserver",new Action(delegate{
                    if(previous!=null)previous();
                    string command=(string)Read(stage,"DirectArguments");
                    Console.WriteLine("[RL R15] actual command: "+command);
                    var actual=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{command});
                    CheckR15Graph(actual,expectRoute,transfer,true);
                    Console.WriteLine("[RL R15] actual prepared graph PASS: "+expectRoute);
                }));
            }
            if(r15c){
                string transfer=(string)Read(media,"ColorTransfer");
                CheckR15cGraph(args,expectRoute,transfer,false);
                string name=Path.GetFileName(outputs[0]);
                HdrRequire(name.Contains("_EXPNAT")&&name.Contains("_FG_")&&name.Contains("_STR80")&&
                    (expectRoute.EndsWith("-preserve")||name.Contains(expectRoute.EndsWith("-gpu")?"_G_":"_C_")),"R15c output naming: "+name);
                var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                HdrRequire(stages.Count==1,"R15c one actual stage");
                object stage=stages[0];Action previous=(Action)Read(stage,"PreparedObserver");
                Set(stage,"PreparedObserver",new Action(delegate{
                    if(previous!=null)previous();
                    string command=(string)Read(stage,"DirectArguments");
                    Console.WriteLine("[RL R15c] actual command: "+command);
                    var actual=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{command});
                    CheckR15cGraph(actual,expectRoute,transfer,true);
                    Console.WriteLine("[RL R15c] actual prepared graph PASS: "+expectRoute);
                }));
            }
            if(r15d){
                CheckR15dGraph(args,expectRoute,media);
                string name=Path.GetFileName(outputs[0]);
                HdrRequire(name.Contains("_EXPNAT")&&(name.Contains("_STR80")==r15dPlate)&&(!r15d601?name.Contains("_G_"):!name.Contains("_LUT_")),"R15d output naming: "+name);
                var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                HdrRequire(stages.Count==1,"R15d actual encode stage");
                object stage=stages[0];Action previous=(Action)Read(stage,"PreparedObserver");
                Set(stage,"PreparedObserver",new Action(delegate{
                    if(previous!=null)previous();
                    string command=(string)Read(stage,"DirectArguments");
                    var actual=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{command});
                    CheckR15dGraph(actual,expectRoute,media);
                    Console.WriteLine("[RL R15d] actual command: "+command);
                    Console.WriteLine("[RL R15d] actual prepared graph PASS: "+expectRoute);
                    if(r15dBob){
                        int g=actual.IndexOf("-filter_complex");
                        HdrRequire(actual[g+1].Contains(R12PictureBoundary),"R15d Bob observation boundary");
                        actual[g+1]=actual[g+1].Replace(R12PictureBoundary,",showinfo@r12in=checksum=0"+R12PictureBoundary);
                        Set(stage,"DirectArguments",Static("SharedFrucCore","JoinArguments",1).Invoke(null,new object[]{actual}));
                    }
                }));
            }
            if(r15e){
                string transfer=(string)Read(media,"ColorTransfer");
                CheckR15eGraph(args,expectRoute,transfer,false);
                HdrRequire(Path.GetFileName(outputs[0]).Contains("_SUB_")&&Path.GetFileName(outputs[0]).Contains("_EXPNAT"),"R15e subtitle output naming");
                var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                HdrRequire(stages.Count==1,"R15e one actual encode stage");
                object stage=stages[0];Action previous=(Action)Read(stage,"PreparedObserver");
                Set(stage,"PreparedObserver",new Action(delegate{
                    if(previous!=null)previous();
                    string command=(string)Read(stage,"DirectArguments");
                    var actual=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{command});
                    CheckR15eGraph(actual,expectRoute,transfer,true);
                    Console.WriteLine("[RL R15e] actual command: "+command);
                    Console.WriteLine("[RL R15e] actual prepared graph PASS: "+expectRoute);
                }));
            }
            if(r15f){
                string transfer=(string)Read(media,"ColorTransfer");bool full=(string)Read(media,"ColorRange")=="pc";
                CheckR15fGraph(args,expectRoute,transfer,false,full);
                string name=Path.GetFileName(outputs[0]);
                HdrRequire(name.Contains("_FG_DG55")&&name.Contains("_EXPNAT")&&name.Contains("_LUT_")&&!name.Contains("_SUB_"),"R15f output naming: "+name);
                var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                HdrRequire(stages.Count==1,"R15f one actual encode stage");
                object stage=stages[0];Action previous=(Action)Read(stage,"PreparedObserver");
                Set(stage,"PreparedObserver",new Action(delegate{
                    if(previous!=null)previous();
                    string command=(string)Read(stage,"DirectArguments");
                    var actual=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{command});
                    CheckR15fGraph(actual,expectRoute,transfer,true,full);
                    Console.WriteLine("[RL R15f] actual command: "+command);
                    Console.WriteLine("[RL R15f] actual prepared graph PASS: "+expectRoute);
                }));
            }
            if(r15g){
                string transfer=(string)Read(media,"ColorTransfer");
                CheckR15gGraph(args,expectRoute,transfer,false);
                string name=Path.GetFileName(outputs[0]);
                HdrRequire(name.Contains("_FG_DG55")&&name.Contains("_EXPNAT")&&name.Contains("_LUT_")&&name.Contains("_G_")&&!name.Contains("_SUB_"),"R15g output naming: "+name);
                var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                HdrRequire(stages.Count==1,"R15g one actual encode stage");
                object stage=stages[0];Action previous=(Action)Read(stage,"PreparedObserver");
                Set(stage,"PreparedObserver",new Action(delegate{
                    if(previous!=null)previous();
                    string command=(string)Read(stage,"DirectArguments");
                    var actual=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{command});
                    CheckR15gGraph(actual,expectRoute,transfer,true);
                    Console.WriteLine("[RL R15g] actual command: "+command);
                    Console.WriteLine("[RL R15g] actual prepared graph PASS: "+expectRoute);
                }));
            }
            if(r15h){
                string transfer=(string)Read(media,"ColorTransfer");
                CheckR15hGraph(args,expectRoute,transfer,false);
                string name=Path.GetFileName(outputs[0]);
                HdrRequire(name.Contains("_EXPNAT")&&name.Contains("_LUT_")&&name.Contains("_STR80")==R15hPlate(expectRoute)&&
                    (expectRoute.EndsWith("-preserve")||name.Contains("_G_")),"R15h output naming: "+name);
                if(R15lRoute(expectRoute)){
                    HdrRequire(name.Contains("_CC_")&&((string)Read(req,"ExecutionNotice")).Contains("[Color grade] 33³ composed LUT"),"R15l composed LUT naming/notice");
                }
                var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                HdrRequire(stages.Count==1,"R15h one actual encode stage");
                object stage=stages[0];Action previous=(Action)Read(stage,"PreparedObserver");
                Set(stage,"PreparedObserver",new Action(delegate{
                    if(previous!=null)previous();
                    string command=(string)Read(stage,"DirectArguments");
                    var actual=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{command});
                    CheckR15hGraph(actual,expectRoute,transfer,true);
                    string marker=R15lRoute(expectRoute)?"[RL R15l] ":"[RL R15h] ";
                    Console.WriteLine(marker+"actual command: "+command);
                    Console.WriteLine(marker+"actual prepared graph PASS: "+expectRoute);
                }));
            }
            if(r16b){
                CheckR16bGraph(args,expectRoute,media,false);
                string stem=Path.GetFileNameWithoutExtension(outputs[0]);
                HdrRequire(R16NameMatches(stem,expectRoute),"R16b/c actual output name: "+stem);
                var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                HdrRequire(stages.Count==1&&(bool)Read(stages[0],"OrdinaryTimelineBound"),"R16b actual stage/timeline");
                object stage=stages[0];Action previous=(Action)Read(stage,"PreparedObserver");
                Set(stage,"PreparedObserver",new Action(delegate{
                    if(previous!=null)previous();
                    string command=(string)Read(stage,"DirectArguments");
                    var actual=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{command});
                    CheckR16bGraph(actual,expectRoute,media,true);
                    Console.WriteLine("[RL R16b] actual command: "+command);
                    Console.WriteLine("[RL R16b] actual prepared graph PASS: "+expectRoute);
                }));
            }
            if(r15n){
                CheckR15nGraph(args,expectRoute,false);
                string name=Path.GetFileName(outputs[0]);
                HdrRequire(name.Contains("_EXPNAT")&&name.Contains("_SUB_")&&name.Contains("_LUT_")&&name.Contains("_G_")&&
                    name.Contains("_STR80")==R15nPlate(expectRoute)&&name.Contains("_FG_DG55")==R15nDigital(expectRoute)&&
                    name.Contains("_FG_")== (R15nPlate(expectRoute)||R15nDigital(expectRoute)),"R15n output naming: "+name);
                var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                HdrRequire(stages.Count==1&&(bool)Read(stages[0],"OrdinaryTimelineBound"),"R15n ordinary timeline bound");
                object stage=stages[0];Action previous=(Action)Read(stage,"PreparedObserver");
                Set(stage,"PreparedObserver",new Action(delegate{
                    if(previous!=null)previous();
                    string command=(string)Read(stage,"DirectArguments");
                    var actual=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{command});
                    CheckR15nGraph(actual,expectRoute,true);
                    Console.WriteLine("[RL R15n] actual command: "+command);
                    Console.WriteLine("[RL R15n] actual prepared graph PASS: "+expectRoute);
                }));
            }
            if(r15m){
                CheckR15mGraph(args,expectRoute,false);
                string name=Path.GetFileName(outputs[0]);
                HdrRequire(name.Contains("_EXPNAT")&&name.Contains("_SUB_")&&name.Contains("_LUT_")&&name.Contains("_CC_")&&name.Contains("_G_")&&!name.Contains("_FG_"),"R15m subtitle/grade/GPU LUT naming: "+name);
                HdrRequire(((string)Read(req,"ExecutionNotice")).Contains("[Color grade] 33³ composed LUT"),"R15m actual composed Color Grade");
                var cpu=(List<string>)Static("SharedHdrPreprocessCore","BuildTunedToSdr",7).Invoke(null,new object[]{input,"-",media,"hable",false,"",""});
                var gpu=(List<string>)Static("SharedHdrPreprocessCore","BuildTunedGpuArguments",3).Invoke(null,new object[]{cpu,"","hable"});
                foreach(var tone in new[]{cpu,gpu}){
                    var merged=(List<string>)Static("SharedHdrPreprocessCore","MergeEncodeArguments",7).Invoke(null,new object[]{args,tone,false,0.08,0.32,"",true});
                    CheckR15mGraph(merged,expectRoute,true);
                }
                var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                HdrRequire(stages.Count==1,"R15m one actual encode stage");
                object stage=stages[0];Action previous=(Action)Read(stage,"PreparedObserver");
                Set(stage,"PreparedObserver",new Action(delegate{
                    if(previous!=null)previous();
                    string command=(string)Read(stage,"DirectArguments");
                    var actual=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{command});
                    CheckR15mGraph(actual,expectRoute,true);
                    Console.WriteLine("[RL R15m] actual command: "+command);
                    Console.WriteLine("[RL R15m] actual prepared graph PASS: "+expectRoute);
                }));
            }
            if(r15k){
                string transfer=(string)Read(media,"ColorTransfer");
                CheckR15kGraph(args,expectRoute,transfer,false);
                string name=Path.GetFileName(outputs[0]);
                HdrRequire(name.Contains("_EXPNAT")&&name.Contains("_FG_DG55")&&name.Contains("_LUT_")&&name.Contains("_CC_")&&
                    name.Contains(expectRoute.EndsWith("-gpu")?"_G_":"_C_"),"R15k naming "+name);
                HdrRequire(((string)Read(req,"ExecutionNotice")).Contains("[Color grade] 33³ composed LUT"),"R15k actual composed Color Grade");
                var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                HdrRequire(stages.Count==1,"R15k one actual encode stage");
                object stage=stages[0];Action previous=(Action)Read(stage,"PreparedObserver");
                Set(stage,"PreparedObserver",new Action(delegate{
                    if(previous!=null)previous();
                    string command=(string)Read(stage,"DirectArguments");
                    var actual=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{command});
                    CheckR15kGraph(actual,expectRoute,transfer,true);
                    Console.WriteLine("[RL R15k] actual command: "+command);
                    Console.WriteLine("[RL R15k] actual prepared graph PASS: "+expectRoute);
                }));
            }
            if(r15j){
                CheckR15jGraph(args,expectRoute);
                string name=Path.GetFileName(outputs[0]);
                HdrRequire(name.Contains("_EXPNAT")&&name.Contains("_LUT_")&&name.Contains("_CC_")&&name.Contains("_STR80")==R15jPlate(expectRoute)&&
                    name.Contains("_FG_DG55")==!R15jPlate(expectRoute)&&name.Contains(expectRoute.EndsWith("-gpu")?"_G_":"_C_"),"R15j naming "+name);
                HdrRequire(((string)Read(req,"ExecutionNotice")).Contains("[Color grade] 33³ composed LUT"),"R15j actual composed Color Grade");
                var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                HdrRequire(stages.Count==1,"R15j one actual encode stage");
                object stage=stages[0];Action previous=(Action)Read(stage,"PreparedObserver");
                Set(stage,"PreparedObserver",new Action(delegate{
                    if(previous!=null)previous();
                    string command=(string)Read(stage,"DirectArguments");
                    var actual=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{command});
                    CheckR15jGraph(actual,expectRoute);
                    Console.WriteLine("[RL R15j] actual command: "+command);
                    Console.WriteLine("[RL R15j] actual prepared graph PASS: "+expectRoute);
                }));
            }
            if(r15i){
                CheckR15iGraph(args,expectRoute,media);
                string name=Path.GetFileName(outputs[0]);
                HdrRequire(name.Contains("_EXPNAT")&&name.Contains("_LUT_")&&name.Contains("_STR80")==R15iPlate(expectRoute)&&
                    name.Contains(R15iPlate(expectRoute)?"_G_":"_C_")&&name.Contains("_CC_")==(expectRoute!="r15i-601-lut-cpu"),"R15i output naming: "+name);
                if(expectRoute!="r15i-601-lut-cpu")HdrRequire(((string)Read(req,"ExecutionNotice")).Contains("[Color grade] 33³ composed LUT"),"R15i actual composed Color Grade");
                var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                HdrRequire(stages.Count==1,"R15i one actual encode stage");
                object stage=stages[0];Action previous=(Action)Read(stage,"PreparedObserver");
                Set(stage,"PreparedObserver",new Action(delegate{
                    if(previous!=null)previous();
                    string command=(string)Read(stage,"DirectArguments");
                    var actual=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{command});
                    CheckR15iGraph(actual,expectRoute,media);
                    Console.WriteLine("[RL R15i] actual command: "+command);
                    Console.WriteLine("[RL R15i] actual prepared graph PASS: "+expectRoute);
                    if(r15iBob){
                        int g=actual.IndexOf("-filter_complex");
                        HdrRequire(actual[g+1].Contains(R12PictureBoundary),"R15i Bob observation boundary");
                        actual[g+1]=actual[g+1].Replace(R12PictureBoundary,",showinfo@r12in=checksum=0"+R12PictureBoundary);
                        Set(stage,"DirectArguments",Static("SharedFrucCore","JoinArguments",1).Invoke(null,new object[]{actual}));
                    }
                }));
            }
            if(r28){
                Console.WriteLine("[RL R28] PLAN="+Read(req,"ExecutionNotice"));
                foreach(object st in (IEnumerable)Read(req,"DirectStages"))
                    Console.WriteLine("[RL R28] planned stage="+Read(st,"StageText")+" "+Read(st,"DirectArguments"));
                Action<IList<string>> check=delegate(IList<string> av){
                    HdrRequire(av!=null,"R28 video argument list missing");
                    Console.WriteLine("[RL R28] observed arguments: "+Static("SharedFrucCore","JoinArguments",1).Invoke(null,new object[]{av}));
                    int gi=av.IndexOf("-filter_complex");
                    HdrRequire(gi>=0&&gi+1<av.Count,"R28 graph missing");
                    string g=av[gi+1];int lutAt=g.IndexOf("lut_type=normalized",StringComparison.Ordinal);
                    HdrRequire(av.Contains("av1_nvenc")&&av.Contains("ivf")&&lutAt>=0&&!av.Contains("-pix_fmt")&&
                        g.IndexOf("hwupload=derive_device=cuda",lutAt,StringComparison.Ordinal)>lutAt&&
                        !g.Substring(lutAt).Contains("hwdownload"),"R28 AV1 normalized LUT to CUDA");
                    HdrRequire(g.Contains("[fgsfilm_gpu_video]")== (r28Overlay||r28Expand),"R28 GPU border scope");
                    if(r28Overlay)HdrRequire(g.Contains("[fgsfilm_clock_src]"),"R28 source clocked overlay");
                    if(r28Expand)HdrRequire(!g.Contains("[fgs_expand_input]"),"R28 no CPU Expand");
                    if(expectRoute.Contains("-preserve-lut")) {
                        string transfer=expectRoute.StartsWith("r28-hlg-",StringComparison.Ordinal)?"arib-std-b67":"smpte2084";
                        bool full=expectRoute.EndsWith("-pc",StringComparison.Ordinal);
                        HdrRequire(av[av.IndexOf("-color_trc")+1]==transfer&&av[av.IndexOf("-color_range")+1]==(full?"pc":"tv")&&
                            g.Contains("colorspace=bt2020nc:range="+(full?"full":"limited")+":color_primaries=bt2020:color_trc="+transfer)&&
                            !g.Contains("color_trc=bt709")&&(!g.Contains("tonemapping=")||r28Overlay||r28Expand),"HDR Preserve LUT signal (existing HDR border composition allowed)");
                    }
                    else if(r28Hdr)HdrRequire(av[av.IndexOf("-color_trc")+1]=="bt709"&&av[av.IndexOf("-color_range")+1]=="tv","R28 converted SDR signal");
                    if(r28Resize)HdrRequire(g.Contains("libplacebo=w="),"R28 resize stage");
                    if(expectRoute.EndsWith("-digital",StringComparison.Ordinal)){
                        int quant=g.IndexOf("libplacebo=format=nv12:",StringComparison.Ordinal),grain=g.IndexOf("custom_shader_path=__FGS_G05D_",StringComparison.Ordinal);
                        HdrRequire(quant>lutAt&&grain>quant&&g.Contains("upscaler=nearest:downscaler=nearest:skip_aa=1:disable_linear=1"),"D7M3 Vulkan LUT -> NV12 -> Grain");
                    }
                };
                check(args);
                string name=Path.GetFileNameWithoutExtension(outputs[0]);
                HdrRequire(name.Contains("_AV1_")&&name.Contains("_75_G")&&name.Contains("_GS_")== (r28Native||expectRoute.EndsWith("-digital",StringComparison.Ordinal))&&
                    name.Contains("_FILMCLASSIC35")== (r28Overlay||r28Expand)&&name.Contains("_EXPNAT")==r28Expand,"R28 output name "+name);
                var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                HdrRequire(stages.Count==(r28Ai?3:2)+(r28Native?1:0),"R28 actual stage topology");
                if(r28Native)HdrRequire(((string)Read(stages[stages.Count-2],"StageText")).Contains("AV1 Film Grain metadata"),"R28 metadata stage");
                HdrRequire(((string)Read(stages[stages.Count-1],"StageText")).StartsWith("AV1 container remux"),"R28 original source remux");
                object stage=stages[r28Ai?1:0];Action previous=(Action)Read(stage,"PreparedObserver");
                Set(stage,"PreparedObserver",new Action(delegate{
                    if(previous!=null)previous();
                    string command=(string)Read(stage,"DirectArguments");
                    Console.WriteLine("[RL R28] actual command: "+command);
                    var actual=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{command});
                    check(actual);
                    if(r28Ai){
                        HdrRequire(actual[actual.IndexOf("-f")+1]=="nut"&&actual[actual.IndexOf("-i")+1]=="pipe:0"&&!actual.Contains(input),"R28 AI NUT input");
                        Console.WriteLine("[RL R28] actual producer: "+Read(stage,"PipeProducerArguments"));
                    }
                    Console.WriteLine("[RL R28] actual prepared graph PASS: "+expectRoute);
                }));
            }
            if(av1PlateLib){
                Action<IList<string>> check=delegate(IList<string> command){
                    int gi=command.IndexOf("-filter_complex");
                    HdrRequire(gi>=0&&command.Contains("av1_nvenc")&&command.Contains(plate),"AV1 Plate input/encoder");
                    string g=command[gi+1];int blend=g.IndexOf("blend_vulkan=all_mode=overlay:all_opacity=0.80",StringComparison.Ordinal);
                    HdrRequire(blend>=0&&g.Contains("[1:v:0]")&&g.Contains("prev_selected_pts")&&g.Contains("hwupload=derive_device=cuda"),"AV1 Plate Vulkan/CUDA actual graph: "+g);
                    if(libLut){string key=expectRoute.Contains("-cpu")?"lut3d=":"lut_type=normalized";int i=g.IndexOf(key,StringComparison.Ordinal);HdrRequire(i>=0&&i<blend,"LUT must precede Plate: "+g);}
                    if(expectRoute.Contains("-crop"))HdrRequire(g.Contains("crop="),"Crop absent: "+g);
                    if(expectRoute.Contains("-bars"))HdrRequire(g.IndexOf("drawbox=",StringComparison.Ordinal)>blend,"Bars must follow Plate: "+g);
                    if(expectRoute.Contains("-sub"))HdrRequire(g.IndexOf("subtitles=",StringComparison.Ordinal)>blend,"Subtitle must follow Plate: "+g);
                    if(expectRoute.Contains("-bilateral"))HdrRequire(g.IndexOf("bilateral=",StringComparison.Ordinal)>=0&&g.IndexOf("bilateral=",StringComparison.Ordinal)<blend,"Bilateral must precede Plate: "+g);
                    if(libOverlay||libExpand)HdrRequire(g.Contains("[2:v:0]")&&g.Contains("[fgsfilm_gpu_video]"),"GPU border graph missing: "+g);
                };
                check(args);
                if(expectRoute=="r18-av1-plate-lib-pq-crop-lut"||expectRoute=="r18-av1-plate-lib-sdr-crop-resize-lut-cpu-bilateral-cc-sub"){
                    string full=(string)Read(req,"PixelGrainFullFilter"),clean=(string)Read(req,"PixelGrainCleanFilter");
                    HdrRequire(!String.IsNullOrEmpty(full)&&!String.IsNullOrEmpty(clean)&&full.Contains("blend_vulkan")&&!clean.Contains("blend_vulkan"),"Production A/B filters");
                    foreach(string effect in new[]{"crop=","lut3d=","lut_type=normalized","bilateral=","subtitles="})
                        HdrRequire(full.Contains(effect)==clean.Contains(effect),"A/B effect symmetry "+effect);
                    string pairPath=Path.Combine(root,"plate_pair.mkv");
                    var pair=(List<string>)Static("PixelGrainStrengthCore","PreviewArguments",4).Invoke(null,new object[]{args,full,clean,pairPath});
                    pair[pair.IndexOf("-frames:v:0")+1]="4";pair[pair.IndexOf("-frames:v:1")+1]="4";pair[pair.IndexOf("-t")+1]="2";
                    Static("PixelGrainStrengthCore","StampPreviewColor",3).Invoke(null,new object[]{pair,Read(req,"PixelGrainHdr"),media});
                    string pairCwd=null;
                    foreach(object st in (IEnumerable)Read(req,"DirectStages")){
                        var tokens=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{Read(st,"DirectArguments")});
                        if(tokens.Contains("av1_nvenc")){HdrRequire(pairCwd==null,"Duplicate AV1 pair directory");pairCwd=(string)Read(st,"WorkingDirectory");}
                    }
                    HdrRequire(!String.IsNullOrEmpty(pairCwd)&&Directory.Exists(pairCwd)&&String.Equals(pairCwd,(string)Read(req,"WorkingDirectory"),StringComparison.OrdinalIgnoreCase),"Pair must use actual encoder working directory");
                    HdrRequire(Directory.GetFiles(pairCwd,"__FGS_LUT_*.cube").Length>0,"Staged Plate LUT unavailable in actual encoder working directory");
                    using(var sampleCancel=new CancellationTokenSource(TimeSpan.FromSeconds(90))){
                        Action<string> sampleLog=delegate(string line){Console.WriteLine(line);};
                        int rc=(int)Static("NativeLibraryTools","RunProcess",5).Invoke(null,new object[]{ffmpeg,pair,pairCwd,sampleCancel.Token,sampleLog});
                        HdrRequire(rc==0&&File.Exists(pairPath),"Actual production paired preview graph failed");
                    }
                    Console.WriteLine("[RL PlateLib] actual four-frame A/B rendered");
                }
                string name=Path.GetFileNameWithoutExtension(outputs[0]);
                HdrRequire(name.Contains("_AV1_")&&name.Contains("_FG_")&&name.Contains("_STR80")&&!name.Contains("_GS_")&&name.Contains("_EXPNAT")==libExpand,"Plate naming: "+name);
                var stages=new List<object>();object encStage=null;
                foreach(object st in (IEnumerable)Read(req,"DirectStages")){
                    stages.Add(st);var tokens=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{Read(st,"DirectArguments")});
                    if(tokens.Contains("av1_nvenc")){HdrRequire(encStage==null,"Duplicate AV1 encode stage");encStage=st;}
                }
                HdrRequire(encStage!=null&&stages.Count>=2&&((string)Read(stages[stages.Count-1],"StageText")).StartsWith("AV1 container remux"),"AV1 encode/remux topology");
                Action previous=(Action)Read(encStage,"PreparedObserver");
                Set(encStage,"PreparedObserver",new Action(delegate{
                    if(previous!=null)previous();
                    string command=(string)Read(encStage,"DirectArguments");
                    check((List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{command}));
                    Console.WriteLine("[RL PlateLib] actual prepared graph PASS: "+expectRoute);
                    Console.WriteLine("[RL PlateLib] actual command: "+command);
                }));
            }else if(av1Plate){
                Action<IList<string>> check=delegate(IList<string> command){
                    int g=command.IndexOf("-filter_complex");
                    HdrRequire(g>=0&&command.Contains("av1_nvenc")&&command.Contains(plate)&&command.Contains(input),"AV1 Plate inputs/encoder");
                    string graphText=command[g+1];
                    HdrRequire(graphText.Contains("[1:v:0]")&&graphText.Contains("blend_vulkan=all_mode=overlay:all_opacity=0.80")&&graphText.Contains("prev_selected_pts")&&graphText.Contains("hwupload=derive_device=cuda")&&!graphText.Contains("hwdownload")&&!command.Contains("-pix_fmt"),"AV1 Plate GPU graph");
                    if(av1PlateBorder)HdrRequire(graphText.Contains("[2:v:0]")&&graphText.Contains("[fgsfilm_gpu_video]")&&graphText.Contains(av1PlateExpand?",split=2[basevk][fgsclock]":"[fgsfilm_clock_src];[fgsfilm_plate_src]hwupload[basevk]"),"AV1 Plate border and independent clock");
                    if(av1PlateHdr)HdrRequire(command.Contains(expectRoute=="r18-av1-plate-hlg"?"arib-std-b67":"smpte2084")&&command.Contains("bt2020nc")&&graphText.Contains("bt2020"),"AV1 Plate HDR Preserve signal");
                    if(av1PlateLut)HdrRequire(graphText.Contains("lut_type=normalized:format=p010le")&&graphText.IndexOf("lut_type=normalized",StringComparison.Ordinal)<graphText.IndexOf("blend_vulkan",StringComparison.Ordinal),"AV1 LUT precedes Plate");
                };
                check(args);
                string name=Path.GetFileNameWithoutExtension(outputs[0]);
                HdrRequire(name.Contains("_AV1_")&&name.Contains("_FG_")&&name.Contains("_STR80")&&!name.Contains("_GS_")&&(!av1PlateLut||name.Contains("_75_G"))&&(!av1PlateBorder||name.Contains("_FILMCLASSIC35"))&&(name.Contains("_EXPNAT")==av1PlateExpand),"AV1 Plate output name");
                var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                HdrRequire(stages.Count==2&&((string)Read(stages[1],"StageText")).StartsWith("AV1 container remux"),"AV1 Plate encode/remux topology");
                if((expectRoute=="r18-av1-plate-pq-lut"||av1PlateExpand)&&(string)Read(media,"VideoCodec")=="hevc")HdrRequire(((string)Read(stages[1],"StageText")).Contains("source-proven HDR OBU stream"),"AV1 Plate HDR10 stream proof");
                object stage=stages[0];Action previous=(Action)Read(stage,"PreparedObserver");
                Set(stage,"PreparedObserver",new Action(delegate{
                    if(previous!=null)previous();
                    string command=(string)Read(stage,"DirectArguments");
                    check((List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{command}));
                    Console.WriteLine("[RL R18] actual prepared graph PASS: "+expectRoute);
                    Console.WriteLine("[AV1 Plate] actual command: "+command);
                }));
            }
            if(r18){
                bool expand=expectRoute.Contains("-expand-"),native=expectRoute.EndsWith("-native");
                Action<IList<string>> check=delegate(IList<string> command){
                    int r18GraphIndex=command.IndexOf("-filter_complex");
                    HdrRequire(command.Contains("av1_nvenc")&&command.Contains("ivf")&&r18GraphIndex>=0&&r18GraphIndex+1<command.Count&&
                        command[r18GraphIndex+1].Contains("p010le"),"R18 AV1 Main10 IVF / P010 filter-graph format");
                    string g=command[r18GraphIndex+1];
                    HdrRequire(g.Contains("[1:v:0]")&&!g.Contains("[fgsfilm_black]"),"R18 source-clocked border");
                    if(r18Gpu){
                        HdrRequire(g.Contains("[fgsfilm_gpu_video]")&&g.Contains("hwupload=derive_device=cuda")&&!g.Contains("hwdownload")&&!command.Contains("-pix_fmt"),"R18 AV1 S4 Vulkan P010 -> CUDA without CPU readback");
                        HdrRequire(g.Contains("[fgs_expand_input]")==false,"R18 S4 GPU path must not enter CPU Expand compositor");
                        if(av1DigitalGpuBorder){
                            int grainAt=g.IndexOf("custom_shader_path=__FGS_G05D_",StringComparison.Ordinal);
                            int borderAt=g.IndexOf("[fgsfilm_gpu_video]",StringComparison.Ordinal);
                            HdrRequire(grainAt>=0&&borderAt>grainAt&&
                                g.IndexOf("hwupload=derive_device=cuda",borderAt,StringComparison.Ordinal)>borderAt,
                                "AV1 Digital Grain must precede GPU border and CUDA");
                            if(!expand)HdrRequire(g.IndexOf("[fgsfilm_clock_src]",StringComparison.Ordinal)<grainAt&&
                                g.Contains("[fgsfilm_gpu_video][fgsfilm_gpu_png]libplacebo=inputs=2"),"AV1 Digital Grain must affect only the source picture before Classic Overlay");
                        }
                        if(!expand){
                            double sourceFps=(double)Static("BitrateRecommendationCore","ParseMediaFps",1).Invoke(null,new object[]{media});
                            if(Math.Abs(sourceFps-Math.Round(sourceFps))>0.001)
                                HdrRequire(g.Contains("[fgsfilm_clock][fgsfilm_texture]overlay=x=0:y=0:shortest=0:eof_action=repeat:repeatlast=1:format=rgb")&&
                                    !g.Contains("overlay=x=main_w:shortest=1"),"R18 fractional FPS source-PTS clocked texture");
                        }
                    }else{
                        HdrRequire(g.Contains("[fgsfilm_src]"),"R18 CPU picture boundary");
                        HdrRequire(g.Contains("[fgs_expand_input]")==expand,"R18 CPU natural Expand dispatch");
                    }
                    if(expectRoute.EndsWith("-digital"))HdrRequire(g.Contains("__FGS_G05D_")||g.Contains("noise="),"R18 Digital Grain picture missing");
                    if(expectRoute.EndsWith("-fgsim"))HdrRequire(g.Contains("FilmGrainSimplified_"),"R18 FGSIM picture missing");
                };
                check(args);
                string name=Path.GetFileNameWithoutExtension(outputs[0]);
                HdrRequire(name.Contains("_FILMCLASSIC35")&&name.Contains("_EXPNAT")==expand,"R18 output name");
                var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                HdrRequire(stages.Count==(native?3:2),"R18 encode/metadata/remux stage count");
                if(native)HdrRequire(((string)Read(stages[1],"StageText")).Contains("AV1 Film Grain metadata"),"R18 metadata stage");
                string notice=(string)Read(req,"ExecutionNotice");
                HdrRequire(notice.Contains(r18Gpu?"Vulkan P010 film border -> CUDA":"P010 software compositor"),"R18 execution path notice");
                object stage=stages[0];Action previous=(Action)Read(stage,"PreparedObserver");
                Set(stage,"PreparedObserver",new Action(delegate{
                    if(previous!=null)previous();
                    string command=(string)Read(stage,"DirectArguments");
                    var actual=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{command});
                    check(actual);
                    Console.WriteLine("[RL R18] actual prepared graph PASS: "+expectRoute);
                    Console.WriteLine("[RL R18] actual command: "+command);
                }));
            }
            if(r17){
                CheckR17Graph(args,expectRoute,hdrSvpTransfer);CheckR17Name(Path.GetFileName(outputs[0]),expectRoute);
                var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                HdrRequire(stages.Count==(hdrSdrAi?2:1),"R17 actual encode stages");
                object stage=stages[stages.Count-1];
                if(hdrSdrAi){
                    string tone=(string)Read(stages[0],"DirectArguments");
                    HdrRequire(tone.Contains("tonemapping=spline")&&tone.Contains("hevc_nvenc")&&
                        tone.Contains("bt709")&&tone.Contains("__FGS_HDR2SDR_"),"Vulkan tone mapping must precede AI");
                    var producer=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{Read(stage,"PipeProducerArguments")});
                    HdrRequire(producer[producer.IndexOf("-i")+1].Contains("__FGS_HDR2SDR_")&&
                        producer[producer.IndexOf("--output-depth")+1]=="8"&&producer[producer.IndexOf("--output-format")+1]=="nut","Tone map workfile feeds 8-bit AI NUT");
                    Console.WriteLine("[RL R23] tone map command: "+tone);
                    Console.WriteLine("[RL R23] preflight PASS: "+expectRoute);
                }
                Action previous=(Action)Read(stage,"PreparedObserver");
                if(aiPlate){
                    HdrRequire(((string)Read(stage,"PipeProducerArguments")).Contains("--vpp-nvvfx-framegen"),"AI producer unavailable");
                    if(hdrAiPlate){
                        if(expectRoute==HdrAiGradeRoute)
                            HdrRequire(((string)Read(req,"ExecutionNotice")).Contains(String.IsNullOrEmpty(lut)?"base LUT=none":"base LUT="+lut+"; strength=75%"),"Actual HDR Color Grade LUT composition");
                        var producer=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{Read(stage,"PipeProducerArguments")});
                        HdrRequire(producer[producer.IndexOf("--output-depth")+1]=="10"&&producer[producer.IndexOf("--transfer")+1]==hdrSvpTransfer&&
                            producer[producer.IndexOf("--colorrange")+1]=="limited","10-bit HDR AI producer signal");
                        Console.WriteLine("[RL R23] preflight PASS: "+expectRoute);
                    }else if(!hdrSdrAi)Console.WriteLine("[RL R20] preflight PASS: NVEncC AI -> Grain Plate -> GPU Expand");
                }
                if(hdrSvpPlate)
                {
                    HdrRequire(((string)Read(stage,"PipeProducerArguments")).Contains("hdr_backend=GPU16")&&
                        ((string)Read(req,"ExecutionNotice")).Contains("GPU Expand Canvas -> HEVC NVENC / HDR preserved"),"HDR SVP Plate preflight");
                    Console.WriteLine("[RL R19] preflight PASS: HDR OpenSVPFlow -> Grain Plate -> GPU Expand Canvas");
                }
                Set(stage,"PreparedObserver",new Action(delegate{
                    if(previous!=null)previous();
                    string command=(string)Read(stage,"DirectArguments");
                    var actual=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{command});
                    CheckR17Graph(actual,expectRoute,hdrSvpTransfer);
                    if(hdrAiPlate||hdrSdrAi)HdrRequire(actual[actual.IndexOf("-f")+1]=="nut","HDR AI consumer must read NUT");
                    if(hdrSdrAi){
                        int first=actual.IndexOf("-i"),audio=actual.IndexOf("-i",first+2);
                        HdrRequire(audio>=0&&actual[audio+1]==input&&actual.Contains("-copyts"),"SDR AI original-audio timeline");
                        int at=actual.IndexOf("-filter_complex")+1;
                        if(hdrSdrAiGpuLut){
                            const string boundary=",hwupload,libplacebo=lut=";
                            HdrRequire(actual[at].Split(new[]{boundary},StringSplitOptions.None).Length==2,"R25 unique software observation before upload");
                            actual[at]=actual[at].Replace(boundary,",showinfo@r12in=checksum=0"+boundary);
                        }else actual[at]=hdrSdrAiLut
                            ? actual[at].Replace("[vout]",",showinfo@r12in=checksum=0[vout]")
                            : actual[at].Replace(",split[fgsfilm_gpu_src]",",showinfo@r12in=checksum=0,split[fgsfilm_gpu_src]");
                        Set(stage,"DirectArguments",Static("SharedFrucCore","JoinArguments",1).Invoke(null,new object[]{actual}));
                    }
                    Console.WriteLine("[RL R17] actual prepared graph PASS: "+expectRoute);
                    Console.WriteLine("[RL R17] original command: "+command);
                    if(Environment.GetEnvironmentVariable("FGS_RL_R17_CLOCK_DIAG")=="1"){
                        HdrRequire(expectRoute=="r17-classic-cpu"||r17Bob,"R17d failed routes only");
                        string tool=(string)Read(stage,"ToolPath"),cwd=(string)Read(req,"WorkingDirectory");
                        File.WriteAllText(Path.Combine(root,"r17d_actual_command.txt"),command);
                        if(r17Bob)R11Trace(tool,cwd,root,R11TraceArguments(actual,true,false,true),"raw_plate");
                        R11Trace(tool,cwd,root,R11TraceArguments(actual,false,false,true),"raw_original");
                        var variant=R17ClockCandidate(actual,r17Bob);
                        R11Trace(tool,cwd,root,R11TraceArguments(variant,false,false,true),"raw_candidate");
                        File.WriteAllText(Path.Combine(root,"r17d_complete.txt"),"RAW_ONLY; PRODUCTION NOT_RUN");
                        // Stop before the encoder starts; the runner explicitly recognizes this sentinel.
                        throw new InvalidOperationException("R17_CLOCK_DIAGNOSTIC_ONLY");
                    }
                    if(r17Bob){
                        string reference=Environment.GetEnvironmentVariable("FGS_RL_R17E_REFERENCE")??"";
                        R17BobRawGate((string)Read(stage,"ToolPath"),(string)Read(req,"WorkingDirectory"),root,actual,reference);
                    }
                    if(r17Plate&&expectRoute!=HdrSdrAiGpuPlateRoute&&!r27Expand){
                        R17ObservePlate(actual,expectRoute);
                        Set(stage,"DirectArguments",Static("SharedFrucCore","JoinArguments",1).Invoke(null,new object[]{actual}));
                    }
                    if(r17Hwd){
                        var env=(IDictionary<string,string>)Read(req,"Environment");
                        string backend=(string)Static("HardwareDecodeCore","ProducerBackend",2).Invoke(null,new object[]{input,env});
                        HdrRequire(backend=="cuda"||backend=="d3d11va","R17 HWD source binding");
                        string injected=(string)Static("HardwareDecodeCore","ApplyArguments",3).Invoke(null,new object[]{Read(stage,"ToolPath"),command,env});
                        var tokens=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{injected});
                        int at=tokens.IndexOf("-i"),h=tokens.IndexOf("-hwaccel");
                        HdrRequire(at>=2&&h==at-2&&tokens[h+1]==backend&&String.Equals(Path.GetFullPath(tokens[at+1]),Path.GetFullPath(input),StringComparison.OrdinalIgnoreCase)&&!tokens.Contains("-hwaccel_output_format")&&!tokens.Contains("-v")&&!tokens.Contains("-loglevel"),"R17 source-only HWD injection");
                        Console.WriteLine("[RL R07] bound backend="+backend+"; PRODUCTION preparation");
                        Console.WriteLine("[RL R07] actual source injection/remux isolation PASS");
                        Set(stage,"DirectArguments","-loglevel debug "+command);
                    }
                }));
            }
            if(UsesR12Observer(expectRoute)){
                if(r14Gpu)CheckR14GpuLutGraph(args);else if(!r21Ai)CheckR12Graph(args,expectRoute);
                if(r21Ai)CheckR21AiGraph(args,expectRoute,media,null);
                if(r21Ai)HdrRequire(!Path.GetFileName(outputs[0]).Contains("_EXPNAT"),"R21 AI route must remain Overlay, not Expand Canvas");
                else HdrRequire(Path.GetFileName(outputs[0]).Contains("_EXPNAT")&&(!r14Gpu||Path.GetFileName(outputs[0]).Contains("_G_")),"R12/R14 output naming");
                if(r12Mixed)HdrRequire(((string)Read(req,"ExecutionNotice")).Contains("[Color grade] 33³ composed LUT")&&Path.GetFileName(outputs[0]).Contains("_CC_"),"R12 composed color grade and LUT naming");
                var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                HdrRequire(stages.Count==1,"R12 one actual encode stage");
                object stage=stages[0];Action previous=(Action)Read(stage,"PreparedObserver");
                Set(stage,"PreparedObserver",new Action(delegate{
                    if(previous!=null)previous();
                    var actual=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{Read(stage,"DirectArguments")});
                    if(r14Gpu)CheckR14GpuLutGraph(actual);else if(!r21Ai)CheckR12Graph(actual,expectRoute);
                    if(r21Ai)CheckR21AiGraph(actual,expectRoute,media,stage);
                    if(r13Hdr){
                        string hdrGraph=actual[actual.IndexOf("-filter_complex")+1];
                        HdrRequire(hdrGraph.Contains("[fgsart]libplacebo=inputs=1:")&&actual.Contains("-copyts"),"R13 dynamic artwork and actual common clock");
                        if(expectRoute.EndsWith("-sdr")){
                            int tone=hdrGraph.IndexOf("libplacebo=tonemapping=hable:",StringComparison.Ordinal);
                            HdrRequire(tone>=0&&tone<hdrGraph.IndexOf(R12PictureBoundary,StringComparison.Ordinal)&&
                                (!r12Mixed||tone<hdrGraph.IndexOf("libplacebo=w=1280:h=720",StringComparison.Ordinal))&&
                                hdrGraph.Split(new[]{"libplacebo=tonemapping=hable:"},StringSplitOptions.None).Length==2,
                                "R13 actual Vulkan Hable conversion exactly once before Expand");
                        }else HdrRequire(!hdrGraph.Contains("libplacebo=tonemapping=")&&!hdrGraph.Contains("tonemap=tonemap="),"R13 Preserve has no tone mapper");
                    }
                    Console.WriteLine(r21Ai?"[RL R21] actual NVEncC AI + S4 Overlay graph PASS: "+expectRoute:"[RL R12] actual prepared graph PASS: "+expectRoute);
                    Console.WriteLine("[RL R12] original command: "+Read(stage,"DirectArguments"));
                    // Test-only observation on the existing software picture boundary, before Vulkan upload.
                    // No separate decode/encode, no new device transfer, no cadence conversion.
                    if(r14Gpu)return; // GPU picture stays resident; packets are independently verified.
                    int g=actual.IndexOf("-filter_complex");
                    actual[g+1]=actual[g+1].Replace(R12PictureBoundary,",showinfo@r12in=checksum=0"+R12PictureBoundary);
                    Set(stage,"DirectArguments",Static("SharedFrucCore","JoinArguments",1).Invoke(null,new object[]{actual}));
                }));
            }
            if(args==null||!args.Contains(r10?R10Encoder(expectRoute):av1Digital||r18||r28||av1Plate?"av1_nvenc":h264Digital?"h264_nvenc":"hevc_nvenc"))throw new InvalidOperationException("Production plan encoder differs");
            int graphIndex=args.IndexOf("-filter_complex");
            string graph=graphIndex>=0&&graphIndex+1<args.Count?args[graphIndex+1]:"";
            bool direct=graph.Contains("hwupload=derive_device=cuda");
            if(expectRoute.StartsWith("plate-")&&!graph.Contains("blend_vulkan"))
                throw new InvalidOperationException("Expected Plate graph is absent; encoding NOT_RUN");
            if(expectRoute=="plate-direct"&&!direct || expectRoute=="plate-existing"&&direct)
                throw new InvalidOperationException("Expected Plate route differs from plan; encoding NOT_RUN");
            if(expectRoute.StartsWith("lut-")){
                bool combined=expectRoute.StartsWith("lut-plate-"),wantGpu=expectRoute.EndsWith("-gpu");
                if(String.IsNullOrEmpty(lut)||combined==String.IsNullOrEmpty(plate))throw new ArgumentException("LUT test asset combination differs");
                bool gpu=graph.Contains("lut_type=normalized"),cpu=graph.Contains("lut3d=");
                if((wantGpu?(!gpu||cpu):(!cpu||gpu))||direct!=wantGpu||graph.Contains("blend_vulkan")!=combined)
                    throw new InvalidOperationException("Expected LUT/Plate route differs from plan; encoding NOT_RUN");
                if(!combined&&wantGpu&&(graph.Contains("hwdownload")||args.Contains("-pix_fmt")||!args[args.IndexOf("-init_hw_device")+1].EndsWith(",disable_multiplane=1,disable_host_image_copy=1")))
                    throw new InvalidOperationException("A13 standalone GPU LUT transport contract differs; encoding NOT_RUN");
                // Capture the exact prepared production graph before NVENC, with its staged LUT still present.
                if(!graph.EndsWith("[vout]"))throw new InvalidOperationException("LUT sample graph tail");
                var sampleArgs=new List<string>();for(int i=0;i<=graphIndex+1;i++)sampleArgs.Add(args[i]);
                // Sample at the last Vulkan frame, not after CUDA mapping. Only this diagnostic command downloads.
                const string cudaTail=",hwupload=derive_device=cuda[vout]";
                if(direct&&!graph.EndsWith(cudaTail,StringComparison.Ordinal))throw new InvalidOperationException("Unexpected direct sample graph tail");
                sampleArgs[graphIndex+1]=direct?graph.Substring(0,graph.Length-cudaTail.Length)+",hwdownload,format=p010le,showinfo[vout]":graph.Substring(0,graph.Length-6)+",showinfo[vout]";
                string matrix=(string)Read(media,"ColorSpace");
                bool source601=!combined&&wantGpu&&(matrix=="smpte170m"||matrix=="bt470bg");
                string expectedRange=source601?(string)Static("G04cLutCore","RangeCode",1).Invoke(null,new[]{media}):(string)Read(media,"ColorRange")=="pc"?"pc":"tv";
                string expectedMatrix=source601?matrix:"bt709",expectedPrim=source601?R15dTag(media,"ColorPrimaries"):"bt709",expectedTrc=source601?R15dTag(media,"ColorTransfer"):"bt709";
                string[] sampleTail={"-map","[vout]","-an","-sn","-dn","-frames:v","4","-c:v","ffv1","-threads:v","2","-pix_fmt","yuv420p10le","-color_range",expectedRange,"-colorspace",expectedMatrix,"-color_primaries",expectedPrim,"-color_trc",expectedTrc};
                if(source601){
                    string levels=expectedRange=="pc"?"full":"limited";
                    HdrRequire(graph.Contains("lut_type=normalized:format=p010le:colorspace="+expectedMatrix+":range="+levels+":color_primaries="+expectedPrim+":color_trc="+expectedTrc)&&
                        args[new List<string>(args).LastIndexOf("-color_range")+1]==expectedRange&&args[new List<string>(args).LastIndexOf("-colorspace")+1]==expectedMatrix&&args[new List<string>(args).LastIndexOf("-color_primaries")+1]==expectedPrim&&args[new List<string>(args).LastIndexOf("-color_trc")+1]==expectedTrc,"R16a real source-domain graph and labels");
                }
                sampleArgs.AddRange(sampleTail);sampleArgs.Add(Path.Combine(root,"lut_sample.mkv"));
                int tagged=0;
                Action<string> sampleLog=delegate(string line){Console.WriteLine(line);if(line.Contains("color_range:"+expectedRange)&&line.Contains("color_space:"+expectedMatrix)&&line.Contains("color_primaries:"+expectedPrim)&&line.Contains("color_trc:"+expectedTrc))Interlocked.Increment(ref tagged);};
                using(var sampleCancel=new CancellationTokenSource(TimeSpan.FromSeconds(60))){
                    int rc=(int)Static("NativeLibraryTools","RunProcess",5).Invoke(null,new object[]{ffmpeg,sampleArgs,Read(req,"WorkingDirectory"),sampleCancel.Token,sampleLog});
                    if(rc!=0||tagged<4)throw new InvalidOperationException("Pre-encode LUT sample failed or expected frame signal differs");
                }
                if(source601){
                    // Four lossless reference frames only, using the validated source-domain CPU LUT core.
                    // The actual encode remains the unmodified production GPU command.
                    string name="__R16_REFERENCE_"+Guid.NewGuid().ToString("N")+".cube",cwd=(string)Read(req,"WorkingDirectory");
                    string staged=Path.Combine(cwd,name);
                    try{
                        File.Copy(lut,staged);
                        object signal=Static("FilmBorderEncodingCore","ExpandSourceSignal",1).Invoke(null,new[]{media});
                        string cpuFilter=(string)Static("HdrColorProcessingCore","Lut",3).Invoke(null,new object[]{signal,name,"0.75"});
                        string tag=(string)Static("G04cLutCore","SignalFor",1).Invoke(null,new[]{media});
                        var cpuArgs=new List<string>{"-hide_banner","-y","-i",input,"-filter_complex","[0:v:0]"+tag+","+cpuFilter+"format=yuv420p10le,showinfo[vout]"};
                        cpuArgs.AddRange(sampleTail);cpuArgs.Add(Path.Combine(root,"lut_cpu_reference.mkv"));
                        tagged=0;
                        using(var sampleCancel=new CancellationTokenSource(TimeSpan.FromSeconds(60))){
                            int rc=(int)Static("NativeLibraryTools","RunProcess",5).Invoke(null,new object[]{ffmpeg,cpuArgs,cwd,sampleCancel.Token,sampleLog});
                            HdrRequire(rc==0&&tagged>=4,"R16a real source-domain CPU reference");
                        }
                    }finally{File.Delete(staged);}
                    Console.WriteLine("[RL R16a] source-domain GPU graph and four-frame CPU reference PASS");
                }
            }
            if(UsesR01HdrConvertObserver(expectRoute)){
                // HDR graph is built by the existing worker preparation, not the initial plan.
                // Wrap that exact delegate once so a mismatched route stops before NVENC.
                var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                if(stages.Count!=1)throw new InvalidOperationException("Expected single merged HDR stage");
                object stage=stages[0];var original=(Func<string>)Read(stage,"BeforeRunPreparation");
                if(original==null)throw new InvalidOperationException("Missing merged HDR preparation");
                Set(stage,"BeforeRunPreparation",new Func<string>(delegate{
                    string notice=original();string actual=(string)Read(stage,"DirectArguments");
                    bool wantDirect=expectRoute=="hdr-direct";
                    string inputRange=(string)Read(media,"ColorRange");
                    string inputTransfer=R22HlgOverlay(expectRoute)?"arib-std-b67":"smpte2084";
                    if(R22HlgOverlay(expectRoute)&&((string)Read(media,"ColorTransfer")!=inputTransfer||inputRange!=(expectRoute.EndsWith("-pc-overlay")?"pc":"tv")))
                        throw new InvalidOperationException("R22 HLG input signal differs; encoding NOT_RUN");
                    string sourceTag="setparams=range="+inputRange+":color_primaries=bt2020:color_trc="+inputTransfer+":colorspace=bt2020nc,format=p010le,hwupload";
                    var actualArgs=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{Read(stage,"DirectArguments")});
                    bool wantOverlay=R21HdrOverlay(expectRoute);
                    if(!actual.Contains("libplacebo=tonemapping=spline:")||
                       !actual.Contains(sourceTag)||
                       !actual.Contains("color_trc=bt709:range=tv:format=p010le:")||
                       actual.Contains("hwupload=derive_device=cuda")!=wantDirect||
                       actual.Contains("hwdownload")==wantDirect||
                       actual.Contains("disable_multiplane=1,disable_host_image_copy=1")!=wantDirect||
                       (wantOverlay&&!actual.Contains("overlay="))||
                       (wantOverlay&&(actualArgs[actualArgs.LastIndexOf("-color_range")+1]!="tv"||actualArgs[actualArgs.LastIndexOf("-color_trc")+1]!="bt709"||actualArgs[actualArgs.LastIndexOf("-colorspace")+1]!="bt709")))
                        throw new InvalidOperationException("HDR pre-encode route or signal differs; encoding NOT_RUN");
                    if(wantOverlay)Console.WriteLine("[RL R01h] pre-encode HDR graph PASS: "+expectRoute);
                    return notice+"\n[RL R01h] pre-encode HDR graph PASS: "+expectRoute;
                }));
            }
            Console.WriteLine("PLAN="+Read(req,"ExecutionNotice"));
            Console.WriteLine("PLANNED_OUTPUT="+outputs[0]);
            foreach(object stage in (IEnumerable)(Read(req,"DirectStages")??new object[0]))
                Console.WriteLine("STAGE="+Read(stage,"StageText")+" "+Read(stage,"DirectArguments"));
            // This is a test-only request, no live preview UI.
            Set(req,"SkipPreviewSpool",true);
            using(var core=(IDisposable)New("BridgeExecutionCore")){
                EventInfo evt=core.GetType().GetEvent("LogLine",I);
                Delegate handler=Handler(evt,delegate(object v){Console.WriteLine(Read(v,"Line"));});
                evt.AddEventHandler(core,handler);
                try{
                    started=true;
                    object result=Read(WaitCore(core,new[]{req},r28||r18||r17||r11||r12||r13Plate||av1Plate?620:120),"Result");
                    if((int)Read(result,"ExitCode")!=0||(bool)Read(result,"Cancelled")||Read(result,"Exception")!=null)
                        throw new InvalidOperationException("Production execution failed: "+Read(result,"Exception"));
                }finally{evt.RemoveEventHandler(core,handler);}
            }
            if(!File.Exists(outputs[0])||new FileInfo(outputs[0]).Length<=0)throw new IOException("Output missing");
            foreach(string path in (IList<string>)(Read(req,"TemporaryFiles")??new string[0]))
                if(File.Exists(path))throw new IOException("Temporary file remains: "+path);
            Console.WriteLine("PASS RL-R00b production execution; independent media verification still required");
        }finally{
            if(!started)Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});
        }
    }
}
