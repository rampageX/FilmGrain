// Test-only reflection adapter. Never compiled into the shipping EXE.
using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Linq.Expressions;
using System.Threading;
using System.Globalization;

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
                    CheckHdrPolicy(media,mode,policy,"NVENC_AI","PROCEDURAL",true,preserve,true,false,false);
                    Set(media,"ColorRange","tv");Set(media,"PixelFormat","yuv420p12le");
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
    public static void SelfTest(string exe){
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
        Console.WriteLine("PASS RL-R00b production adapter binding (no GPU, no execution)");
        HdrPolicyContract();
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
        string ini=Path.Combine(root,"FilmGrain_Config.ini");
        if(File.Exists(ini))throw new IOException("Use a fresh isolated test root");
        File.WriteAllText(ini,"FFMPEG_DIR="+Path.GetDirectoryName(ffmpeg)+"\r\n");
        object media;
        using(var probe=(IDisposable)New("MediaProbeCore")){
            object report=WaitCore(probe,new object[]{input,ffprobe},90);
            media=Read(report,"Info");
            if(media==null || !(bool)Read(media,"HasVideo"))throw new InvalidOperationException("Production media probe failed: "+Read(report,"FailureMessage"));
        }
        double duration;
        if(!double.TryParse((string)Read(media,"Duration"),NumberStyles.Float,CultureInfo.InvariantCulture,out duration)||duration<=0||duration>12)
            throw new InvalidOperationException("R00b single smoke case requires an isolated short sample (<=12 s)");
        bool hdr=expectRoute=="hdr-direct"||expectRoute=="hdr-existing";
        if((bool)Read(media,"IsHdr")!=hdr)throw new InvalidOperationException("Unexpected source HDR classification; test scope only");
        if(hdr&&(!String.IsNullOrEmpty(plate)||!String.IsNullOrEmpty(lut)))throw new InvalidOperationException("R01h first smoke excludes Plate and LUT");
        object hw=New("HardwareCapabilityRequest");
        Set(hw,"AppRoot",root);Set(hw,"FfmpegPath",ffmpeg);Set(hw,"FrucFfmpegPath",ffmpeg);
        Set(hw,"SpecialFfmpegPath",ffmpeg);Set(hw,"FrucPerf","medium");Set(hw,"FrucGrid","auto");
        Set(hw,"NvencQueryPath",exe);Set(hw,"ForceDetection",false);
        object caps;
        using(var detector=(IDisposable)New("HardwareCapabilityCore")){
            object result=WaitCore(detector,new[]{hw},240);
            caps=Read(result,"Snapshot");
            Console.WriteLine(Read(caps,"Diagnostics"));
            if(!(bool)Read(caps,"Ready")||!(bool)Read(caps,"HevcAvailable"))
                throw new InvalidOperationException("HEVC hardware unavailable: "+Read(caps,"Error"));
            Console.WriteLine("GPU="+Read(caps,"GpuName")+" DRIVER="+Read(caps,"DriverVersion"));
        }
        if(hdr){
            if(!(bool)Read(caps,"VulkanP010CudaHevcAvailable"))throw new InvalidOperationException("Real Vulkan P010 CUDA HEVC probe failed; encoding NOT_RUN");
            // Reference disables only the test object's positive interop qualification,
            // never forces a capability true or changes production settings.
            if(expectRoute=="hdr-existing"){
                Set(caps,"VulkanP010CudaHevcAvailable",false);
                Console.WriteLine("TEST ONLY: reference transport; real interop probe passed, qualification suppressed");
            }
        }
        object snapshot=New("BridgeEnvironmentSnapshot");
        Set(snapshot,"Mode","HEVC");Set(snapshot,"Speed","FAST");Set(snapshot,"Container","MKV");
        Set(snapshot,"BitrateMode","MANUAL");Set(snapshot,"Bitrate",20000L);
        Set(snapshot,"NvencRateControl","CQ");Set(snapshot,"NvencCq","21");
        Set(snapshot,"FpsMode","SOURCE");Set(snapshot,"HdrPolicy",hdr?"SDR":"PRESERVE");
        if(hdr)Set(snapshot,"TonemapAlgo","spline");
        Set(snapshot,"AudioMode","COPY");Set(snapshot,"HevcSpatialAq","8");
        Set(snapshot,"Deinterlace","OFF");Set(snapshot,"GrainEnabled",!hdr&&(!expectRoute.StartsWith("lut-")||expectRoute.StartsWith("lut-plate-")));
        Set(snapshot,"GrainMode",String.IsNullOrEmpty(plate)?0:1);Set(snapshot,"ProceduralStrength",55);
        Set(snapshot,"GrainPlatePath",plate??"");Set(snapshot,"GrainRoot",String.IsNullOrEmpty(plate)?"":Path.GetDirectoryName(plate));
        Set(snapshot,"ScannedGrainStrengthPercent",80);
        Set(snapshot,"LutEnabled",!String.IsNullOrEmpty(lut));Set(snapshot,"LutPath",lut??"");Set(snapshot,"LutStrength",75);
        Set(snapshot,"TempMode","CUSTOM");Set(snapshot,"TempCustomDir",temp);
        Set(snapshot,"OutputMode","CUSTOM");Set(snapshot,"OutputCustomDir",output);
        var state=(IDictionary<string,string>)Static("BridgeEnvironmentCore","Build",1).Invoke(null,new[]{snapshot});
        // Never use the live FGS configuration. No forced capability flags.
        state["FG_ENCODE_PREVIEW"]="0";
        state["FG_KEEP_FAILED"]="0";
        state["FG_LUT_PROCESSING_MODE"]=expectRoute.EndsWith("-cpu")?"CPU":"GPU";
        object[] prepare={root,input,media,state,caps,false,null,""};
        if(!(bool)Static("NativeExecutionPreparationCore","TryPrepare",8).Invoke(null,prepare))
            throw new InvalidOperationException("Production preparation rejected: "+prepare[7]);
        object req=Read(prepare[6],"ExecutionRequest");
        bool started=false;
        try{
            var outputs=(IList<string>)Read(req,"OutputFiles");
            if(outputs==null||outputs.Count!=1)throw new InvalidOperationException("Smoke case requires one registered output");
            foreach(string path in outputs)CheckOwned(path,output);
            if(Read(req,"ContinueAfterStages")!=null)throw new InvalidOperationException("Deferred stage not supported by R00b smoke adapter");
            if(new DriveInfo(Path.GetPathRoot(root)).AvailableFreeSpace<2L*1024*1024*1024)
                throw new IOException("Insufficient isolated test workspace (2 GiB)");
            var args=(IList<string>)Read(req,"PixelGrainEncodeArguments");
            if(args==null||!args.Contains("hevc_nvenc"))throw new InvalidOperationException("Production plan is not HEVC NVENC");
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
                if((wantGpu?(!gpu||cpu):(!cpu||gpu))||direct!=(combined&&wantGpu)||graph.Contains("blend_vulkan")!=combined)
                    throw new InvalidOperationException("Expected LUT/Plate route differs from plan; encoding NOT_RUN");
                // Capture the exact prepared production graph before NVENC, with its staged LUT still present.
                if(!graph.EndsWith("[vout]"))throw new InvalidOperationException("LUT sample graph tail");
                var sampleArgs=new List<string>();for(int i=0;i<=graphIndex+1;i++)sampleArgs.Add(args[i]);
                // Sample at the last Vulkan frame, not after CUDA mapping. Only this diagnostic command downloads.
                const string cudaTail=",hwupload=derive_device=cuda[vout]";
                if(direct&&!graph.EndsWith(cudaTail,StringComparison.Ordinal))throw new InvalidOperationException("Unexpected direct sample graph tail");
                sampleArgs[graphIndex+1]=direct?graph.Substring(0,graph.Length-cudaTail.Length)+",hwdownload,format=p010le,showinfo[vout]":graph.Substring(0,graph.Length-6)+",showinfo[vout]";
                string expectedRange=(string)Read(media,"ColorRange")=="pc"?"pc":"tv";
                sampleArgs.AddRange(new[]{"-map","[vout]","-an","-sn","-dn","-frames:v","4","-c:v","ffv1","-threads:v","2","-pix_fmt","yuv420p10le","-color_range",expectedRange,"-colorspace","bt709","-color_primaries","bt709","-color_trc","bt709",Path.Combine(root,"lut_sample.mkv")});
                int tagged=0;using(var sampleCancel=new CancellationTokenSource(TimeSpan.FromSeconds(60))){
                    Action<string> sampleLog=delegate(string line){Console.WriteLine(line);if(line.Contains("color_range:"+expectedRange)&&line.Contains("color_space:bt709")&&line.Contains("color_primaries:bt709")&&line.Contains("color_trc:bt709"))Interlocked.Increment(ref tagged);};
                    int rc=(int)Static("NativeLibraryTools","RunProcess",5).Invoke(null,new object[]{ffmpeg,sampleArgs,Read(req,"WorkingDirectory"),sampleCancel.Token,sampleLog});
                    if(rc!=0||tagged<4)throw new InvalidOperationException("Pre-encode LUT sample failed or expected frame signal differs");
                }
            }
            if(hdr){
                // HDR graph is built by the existing worker preparation, not the initial plan.
                // Wrap that exact delegate once so a mismatched route stops before NVENC.
                var stages=new List<object>();foreach(object st in (IEnumerable)Read(req,"DirectStages"))stages.Add(st);
                if(stages.Count!=1)throw new InvalidOperationException("Expected single merged HDR stage");
                object stage=stages[0];var original=(Func<string>)Read(stage,"BeforeRunPreparation");
                if(original==null)throw new InvalidOperationException("Missing merged HDR preparation");
                Set(stage,"BeforeRunPreparation",new Func<string>(delegate{
                    string notice=original();string actual=(string)Read(stage,"DirectArguments");
                    bool wantDirect=expectRoute=="hdr-direct";
                    if(!actual.Contains("libplacebo=tonemapping=spline:")||
                       !actual.Contains("setparams=range=pc:color_primaries=bt2020:color_trc=smpte2084:colorspace=bt2020nc,format=p010le,hwupload")||
                       !actual.Contains("color_trc=bt709:range=tv:format=p010le:")||
                       actual.Contains("hwupload=derive_device=cuda")!=wantDirect||
                       actual.Contains("hwdownload")==wantDirect||
                       actual.Contains("disable_multiplane=1,disable_host_image_copy=1")!=wantDirect)
                        throw new InvalidOperationException("HDR pre-encode route or signal differs; encoding NOT_RUN");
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
                    object result=Read(WaitCore(core,new[]{req},120),"Result");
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
