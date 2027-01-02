// Real production preparation, media probe and execution. Test-only adapter.
using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Threading;

public static class MediaCompatibilityAudit {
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
        var p=new ParameterExpression[args.Length];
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
                    if(!done.WaitOne(TimeSpan.FromSeconds(30)))throw new TimeoutException("Cancellation timeout");
                    throw new TimeoutException("Production core timed out");
                }
                return result;
            }finally{evt.RemoveEventHandler(core,h);}
        }
    }
    static object Prepare(string exe,string root,string input,string ffmpeg,string container,string codec="X264",bool gpuDecode=false,object caps=null,IDictionary<string,string> overrides=null,string special=null){
        asm=Assembly.LoadFrom(exe);
        root=Path.GetFullPath(root);
        input=Path.GetFullPath(input);
        string prefix=root.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        if(!input.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Source must be isolated");
        string ffprobe=Path.Combine(Path.GetDirectoryName(ffmpeg),"ffprobe.exe");
        string config=Path.Combine(root,"FilmGrain_Config.ini");
        if(File.Exists(config))throw new IOException("Expected fresh root");
        string grainRuntime="",grainEngine;
        if(overrides!=null&&overrides.TryGetValue("FG_GRAIN_ENGINE",out grainEngine)&&grainEngine=="AV1_METADATA"){
            string grav=Environment.GetEnvironmentVariable("FGS_TEST_GRAV1SYNTH");
            if(string.IsNullOrEmpty(grav)||!File.Exists(grav))throw new IOException("Missing verified grav1synth test runtime");
            grainRuntime="GRAV1SYNTH="+grav+"\r\n";
        }
        File.WriteAllText(config,"FFMPEG_DIR="+Path.GetDirectoryName(ffmpeg)+"\r\n"+(special==null?"":"FRUC_FFMPEG_SAME_AS_MAIN=0\r\nFRUC_FFMPEG_PATH="+special+"\r\n")+grainRuntime);
        object media;
        using(var probe=(IDisposable)New("MediaProbeCore")){
            object result=WaitCore(probe,new object[]{input,ffprobe},90);
            media=Read(result,"Info");
            if(media==null||!(bool)Read(media,"HasVideo"))throw new InvalidOperationException("Probe failed: "+Read(result,"FailureMessage"));
        }
        if(Path.GetFileName(input)=="interlaced_cover_png.mp4"&&!(bool)Read(media,"IsInterlaced"))throw new InvalidOperationException("Interlaced fixture was not detected by production probe");
        Console.WriteLine("PROBE="+Read(media,"VideoCodec")+"|"+Read(media,"VideoStreamCount")+"|"+Read(media,"Width")+"|"+Read(media,"Height"));
        var state=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
            {"FG_MODE",codec},{"FG_GRAIN_ENABLED","0"},{"FG_GRAIN_ENGINE","PROCEDURAL"},
            {"FG_SPEED","FAST"},{"FG_CONTAINER",container},{"FG_FPS_MODE","SOURCE"},
            {"FG_BITRATE","1000"},{"FG_BITRATE_MODE","MANUAL"},{"FG_DEINTERLACE","OFF"},{"FG_HDR_POLICY","AUTO"},
            {"FG_RESIZE_MODE","OFF"},{"FG_AUDIO_MODE","COPY"},{"FG_AUDIO_BITRATE","256"},
            {"FG_FILM_BORDER_MODE","OFF"},{"FG_X264_PASS_MODE","VBR1"},{"FG_X264_PRESET","faster"},
            {"FG_SVP_INTERPOLATE","0"},{"FG_GPU_DECODE",gpuDecode?"1":"0"},{"FG_OUTPUT_MODE","CUSTOM"},
            {"FG_OUTPUT_CUSTOM_DIR",Path.Combine(root,"output")},{"FG_TEMP_MODE","CUSTOM"},{"FG_TEMP_CUSTOM_DIR",Path.Combine(root,"temp")}
        };
        if(codec!="X264"){
            state["FG_NVENC_RATE_CONTROL"]="VBR";
            state["FG_HEVC_SPATIAL_AQ"]="8";
            state["FG_HEVC_TEMPORAL_AQ"]="1";
            state["FG_HEVC_BFRAMES"]="3";state["FG_H264_BFRAMES"]="3";state["FG_AV1_BFRAMES"]="3";
            state["FG_HEVC_BREF_MODE"]="MIDDLE";state["FG_H264_BREF_MODE"]="MIDDLE";state["FG_AV1_BREF_MODE"]="MIDDLE";
            state["FG_HEVC_LOOKAHEAD"]="16";state["FG_H264_LOOKAHEAD"]="16";state["FG_AV1_LOOKAHEAD"]="16";
            // A missing hardware capability is not grounds for claiming this test passed.
            string prefixCodec=codec.Substring(0,1)+codec.Substring(1).ToLowerInvariant();
            if(codec=="H264")prefixCodec="H264";
            if(!(bool)Read(caps,prefixCodec+"BFrames"))state["FG_"+codec+"_BFRAMES"]="FGS";
            if(!(bool)Read(caps,prefixCodec+"BFrames")||!(bool)Read(caps,prefixCodec+"BReference"))state["FG_"+codec+"_BREF_MODE"]="FGS";
            if(!(bool)Read(caps,prefixCodec+"Lookahead"))state["FG_"+codec+"_LOOKAHEAD"]="FGS";
            if(!(bool)Read(caps,prefixCodec+"TemporalAq"))state["FG_HEVC_TEMPORAL_AQ"]="0";
            if(!(bool)Read(caps,prefixCodec+"SpatialAq"))state["FG_HEVC_SPATIAL_AQ"]="0";
        }
        if(overrides!=null)foreach(var pair in overrides)state[pair.Key]=pair.Value;
        object[] args={root,input,media,state,caps,false,null,""};
        if(!(bool)Static("NativeExecutionPreparationCore","TryPrepare",8).Invoke(null,args))
            throw new InvalidOperationException("Production preparation failed: "+args[7]);
        object req=Read(args[6],"ExecutionRequest");
        try{
            if((bool)Read(req,"IsClipPreview")){Set(req,"SkipPreviewSpool",true);return req;}
            string output=((IList<string>)Read(req,"OutputFiles"))[0];
            if(!Path.GetFullPath(output).StartsWith(prefix,StringComparison.OrdinalIgnoreCase)||File.Exists(output))
                throw new IOException("Output is not new, isolated file");
            Console.WriteLine("PLAN="+Read(req,"ExecutionNotice"));
            Console.WriteLine("OUTPUT="+output);
            Set(req,"SkipPreviewSpool",true);
            return req;
        }catch{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});throw;}
    }
    public static string RunQtgmc(string exe,string root,string input,string ffmpeg,string method,string parity,bool preview,bool high10)
    {
        var options=new Dictionary<string,string>{{"FG_DEINTERLACE","AUTO"},{"FG_DEINT_METHOD",method},{"FG_QTGMC_PARITY",parity}};
        if(high10)options["FG_H264_HIGH10"]="1";
        if(preview){options["FG_ENCODE_PREVIEW"]="1";options["FG_PREVIEW_SECONDS"]="2";options["FG_PREVIEW_START"]="00:00:01";}
        object req=Prepare(exe,root,input,ffmpeg,"MKV","X264",false,null,options);
        bool started=false;
        try{
            string output=preview?null:((IList<string>)Read(req,"OutputFiles"))[0];
            using(var core=(IDisposable)New("BridgeExecutionCore")){
                EventInfo evt=core.GetType().GetEvent("LogLine",I);
                Delegate handler=Handler(evt,delegate(object v){Console.WriteLine(Read(v,"Line"));});
                evt.AddEventHandler(core,handler);
                try{
                    started=true;
                    object result=Read(WaitCore(core,new[]{req},180),"Result");
                    if(Convert.ToInt32(Read(result,"ExitCode"))!=0||Convert.ToBoolean(Read(result,"Cancelled")))throw new InvalidOperationException("QTGMC production execution failed: "+Read(result,"Exception"));
                }finally{evt.RemoveEventHandler(core,handler);}
            }
            if(preview){
                string[] files=Directory.GetFiles(Path.Combine(root,"output"),"*.mkv");
                if(files.Length!=1)throw new IOException("Expected exactly one preview output");
                output=files[0];
            }
            if(!File.Exists(output))throw new IOException("Missing QTGMC output: "+output);
            return output;
        }finally{if(!started)Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
    }
    public static void CancelQtgmc(string exe,string root,string input,string ffmpeg)
    {
        var options=new Dictionary<string,string>{{"FG_DEINTERLACE","AUTO"},{"FG_DEINT_METHOD","QTGMC_SLOWER_2X"},{"FG_QTGMC_PARITY","AUTO"}};
        object req=Prepare(exe,root,input,ffmpeg,"MKV","X264",false,null,options);
        string output=((IList<string>)Read(req,"OutputFiles"))[0];
        using(var core=(IDisposable)New("BridgeExecutionCore"))
        using(var launch=new ManualResetEvent(false)){
            EventInfo evt=core.GetType().GetEvent("LogLine",I);
            Delegate handler=Handler(evt,delegate(object v){
                string line=Convert.ToString(Read(v,"Line"));
                Console.WriteLine(line);if(line.Contains("[QTGMC] FFmpeg decode Y4M ->"))launch.Set();
            });
            evt.AddEventHandler(core,handler);
            var cancel=new Thread(delegate(){if(launch.WaitOne(60000)){Thread.Sleep(250);Instance(core,"Cancel",0).Invoke(core,null);}});
            cancel.IsBackground=true;cancel.Start();
            try{
                object result=Read(WaitCore(core,new[]{req},120),"Result");
                if(!cancel.Join(65000)||!launch.WaitOne(0)||!Convert.ToBoolean(Read(result,"Cancelled")))throw new InvalidOperationException("QTGMC cancel was not observed");
                if(File.Exists(output)||System.Diagnostics.Process.GetProcessesByName("qtgmc").Length!=0)throw new IOException("Cancelled output or QTGMC child remains");
                Console.WriteLine("PASS QTGMC cancellation and process/output cleanup");
            }finally{evt.RemoveEventHandler(core,handler);}
        }
    }
    static string Warning(object result){try{return Convert.ToString(Read(result,"HasMediaWarning"));}catch(MissingMemberException){return "UNAVAILABLE";}}
    static void PrintResult(string prefix, object result){
        Console.WriteLine(prefix+Read(result,"ExitCode")+"|"+Read(result,"Cancelled")+"|"+Read(result,"Exception"));
        Console.WriteLine(prefix+"WARNING="+Warning(result));
    }
    public static void Run(string exe,string root,string input,string ffmpeg,string container, bool strict, bool rejectValidation){
        object req=Prepare(exe,root,input,ffmpeg,container);
        bool started=false;
        try{
            Console.WriteLine("STAGING="+Read(req,"PreviewFinalStagingPath"));
            if(rejectValidation)Set(req,"PostRunValidation",(Func<string>)delegate{return "Synthetic post-validation failure for cleanup regression";});
            if(strict){
                // Test-only fault injection, never a production argument change.
                foreach(object stage in (System.Collections.IEnumerable)Read(req,"DirectStages")){
                    object st=stage;Action prior=(Action)Read(st,"PreparedObserver");
                    Set(st,"PreparedObserver",(Action)delegate{
                        if(prior!=null)prior();
                        Set(st,"DirectArguments","-xerror "+Read(st,"DirectArguments"));
                    });
                }
            }
            using(var core=(IDisposable)New("BridgeExecutionCore")){
                EventInfo evt=core.GetType().GetEvent("LogLine",I);
                Delegate handler=Handler(evt,delegate(object v){Console.WriteLine(Read(v,"Line"));});
                evt.AddEventHandler(core,handler);
                try{
                    started=true;
                    object result=Read(WaitCore(core,new[]{req},120),"Result");
                    Console.WriteLine("RESULT="+Read(result,"ExitCode")+"|"+Read(result,"Cancelled")+"|"+Read(result,"Exception"));
                    Console.WriteLine("WARNING="+Warning(result));
                }finally{evt.RemoveEventHandler(core,handler);}
            }
        }finally{if(!started)Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
    }
    // Hardware is measured by the real production detector. Never set a positive
    // capability or turn on an unsupported quality setting to manufacture a result.
    static object cachedGpuCaps;
    static string cachedGpuExe;
    static object Detect(string exe,string root,string ffmpeg,string special=null){
        if(cachedGpuCaps!=null){if(cachedGpuExe!=exe)throw new InvalidOperationException("Run each EXE in a separate test process");return cachedGpuCaps;}
        asm=Assembly.LoadFrom(exe);
        object hw=New("HardwareCapabilityRequest");
        Set(hw,"AppRoot",root);Set(hw,"FfmpegPath",ffmpeg);Set(hw,"FrucFfmpegPath",ffmpeg);
        Set(hw,"SpecialFfmpegPath",special??ffmpeg);Set(hw,"FrucPerf","medium");Set(hw,"FrucGrid","auto");
        Set(hw,"NvencQueryPath",exe);Set(hw,"ForceDetection",false);
        using(var detector=(IDisposable)New("HardwareCapabilityCore")){
            object caps=Read(WaitCore(detector,new[]{hw},240),"Snapshot");
            Console.WriteLine(Read(caps,"Diagnostics"));
            Console.WriteLine("GPU="+Read(caps,"GpuName")+" DRIVER="+Read(caps,"DriverVersion"));
            if(!(bool)Read(caps,"Ready"))throw new InvalidOperationException("Hardware detector: "+Read(caps,"Error"));
            cachedGpuCaps=caps;cachedGpuExe=exe;return caps;
        }
    }
    // Command-planning contract only: synthetic positive capabilities allow the
    // actual production planner to be tested without NVIDIA hardware. Never encode
    // or claim GPU acceptance from this smoke. Both real EXEs are checked.
    public static void CoverPlanSmoke(string exe,string root,string fixtureRoot,string ffmpeg){
        asm=Assembly.LoadFrom(exe);
        bool candidate=T("SharedOrdinaryTimelineCore").GetMethod("CanCopyNvencCover",S)!=null;
        object caps=New("HardwareCapabilitySnapshot");
        Set(caps,"Ready",true);Set(caps,"GpuName","NVIDIA GPU");
        Set(caps,"Av1SplitEncodeMaxEngines",1);Set(caps,"HevcSplitEncodeMaxEngines",1);
        foreach(string prefix in new[]{"H264","Hevc","Av1"})
            foreach(string suffix in new[]{"Available","BFrames","BReference","Lookahead","SpatialAq","TemporalAq","MultipassQres"})
                Set(caps,prefix+suffix,true);
        foreach(string codec in new[]{"H264","HEVC","AV1"})foreach(string file in (codec=="AV1"?new[]{"normal.mp4","cover_png.mp4","cover_jpg.mp4"}:new[]{"normal.mp4","cover_png.mp4","cover_jpg.mp4","interlaced_cover_png.mp4"})){
            string dir=Path.Combine(root,codec+"_"+Path.GetFileNameWithoutExtension(file));
            Directory.CreateDirectory(dir);string input=Path.Combine(dir,file);File.Copy(Path.Combine(fixtureRoot,file),input);
            object req=Prepare(exe,dir,input,ffmpeg,"MP4",codec,false,caps);
            try{
                var stages=(System.Collections.IList)Read(req,"DirectStages");
                if(stages.Count!=1)throw new InvalidOperationException("Expected ordinary direct stage: "+codec+" "+file);
                var stage=stages[0];var original=(IList<string>)Read(stage,"OriginalArguments");
                var before=(Func<string>)Read(stage,"BeforeRunPreparation");
                if(before!=null)before();
                var args=(IList<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new[]{Read(stage,"DirectArguments")});
                bool expect=candidate&&file.StartsWith("cover_");
                int pic=args.IndexOf("-c:v:1");
                if(expect!=(pic>=0))throw new InvalidOperationException("Production cover mapping mismatch: "+codec+" "+file+" original="+string.Join(" | ",original)+" final="+Read(stage,"DirectArguments"));
                if(expect){
                    if(args[pic+1]!="copy"||args.IndexOf("-disposition:v:1")<0||args[args.IndexOf("-disposition:v:1")+1]!="attached_pic")
                        throw new InvalidOperationException("Cover stream is not copied as attached_pic");
                    foreach(string key in new[]{"-c:v","-gpu","-preset","-tune","-rc","-multipass","-b:v","-maxrate:v","-bufsize:v","-maxrate","-bufsize","-bf","-b_ref_mode","-rc-lookahead","-spatial-aq","-aq-strength","-temporal-aq","-tag:v","-highbitdepth","-enc_time_base:v"}){
                        int old=original.IndexOf(key);if(old<0)continue;
                        string scoped=key.EndsWith(":v",StringComparison.Ordinal)?key+":0":key+":v:0";
                        int now=args.IndexOf(scoped);
                        if(now<0||args[now+1]!=original[old+1]||args.Contains(key))throw new InvalidOperationException("NVENC option scope/value mismatch: "+codec+" "+key);
                    }
                }
                Console.WriteLine("COVER_PLAN_SMOKE="+codec+" "+file+" candidate="+candidate+" copy="+expect);
            }finally{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
        }
    }
    public static void HardwareSmoke(string exe,string root,string ffmpeg){
        // Real detector and reflection contract on the Windows runner. Hardware availability
        // is not expected on hosted CI, and this is not GPU encode acceptance.
        Directory.CreateDirectory(root);
        object caps=Detect(exe,root,ffmpeg);
        foreach(string prefix in new[]{"H264","Hevc","Av1"}){
            foreach(string suffix in new[]{"Available","BFrames","BReference","Lookahead","SpatialAq","TemporalAq"})
                if(!(Read(caps,prefix+suffix) is bool))throw new InvalidOperationException("Capability contract: "+prefix+suffix);
            Console.WriteLine("DETECTOR_SMOKE="+prefix+" available="+Read(caps,prefix+"Available"));
        }
    }
    public static void RunGpu(string exe,string root,string input,string ffmpeg,string container,string codec,bool gpuDecode){
        object caps=Detect(exe,root,ffmpeg);
        string capability=codec=="HEVC"?"HevcAvailable":codec=="AV1"?"Av1Available":"H264Available";
        if(!(bool)Read(caps,capability)){Console.WriteLine("NOT_RUN="+codec+" hardware unsupported");return;}
        object req=Prepare(exe,root,input,ffmpeg,container,codec,gpuDecode,caps);
        // Test-only logging: capture the real encoder's input time base, not the muxer's.
        if(Path.GetFileName(input)=="bad_clock.mkv"||Path.GetFileName(input)=="normal_vfr.mp4")
            foreach(object stage in (System.Collections.IEnumerable)Read(req,"DirectStages")){
                object st=stage;Action prior=(Action)Read(st,"PreparedObserver");
                Set(st,"PreparedObserver",(Action)delegate{
                    if(prior!=null)prior();
                    Set(st,"DirectArguments","-debug_ts "+Read(st,"DirectArguments"));
                });
            }
        using(var core=(IDisposable)New("BridgeExecutionCore")){
            EventInfo evt=core.GetType().GetEvent("LogLine",I);
            Delegate handler=Handler(evt,delegate(object v){Console.WriteLine(Read(v,"Line"));});
            evt.AddEventHandler(core,handler);
            try{
                object result=Read(WaitCore(core,new[]{req},180),"Result");
                Console.WriteLine("RESULT="+Read(result,"ExitCode")+"|"+Read(result,"Cancelled")+"|"+Read(result,"Exception"));
                Console.WriteLine("WARNING="+Warning(result));
            }finally{evt.RemoveEventHandler(core,handler);}
        }
    }
    // GPU Zero-Copy II: production entry, per-case settings and tool provenance.
    public static void RunZeroCopyLogged(string exe,string root,string input,string ffmpeg,string special,
        string codec,bool gpuDecode,string hdrPolicy,string resize,string log,bool cpuSmoke){
        TextWriter original=Console.Out,err=Console.Error;
        using(var writer=new StreamWriter(log,false,new System.Text.UTF8Encoding(false))){
            writer.AutoFlush=true;var synced=TextWriter.Synchronized(writer);
            try{
                Console.SetOut(synced);Console.SetError(synced);
                if(cpuSmoke){Run(exe,root,input,ffmpeg,"MKV",false,false);return;}
                object caps=Detect(exe,root,ffmpeg,special);
                string capability=codec=="HEVC"?"HevcAvailable":codec=="AV1"?"Av1Available":"H264Available";
                if(!(bool)Read(caps,capability)){Console.WriteLine("NOT_RUN="+codec+" hardware unsupported");return;}
                var options=new Dictionary<string,string>{{"FG_HDR_POLICY",hdrPolicy},{"FG_TONEMAP_ALGO","hable"},{"FG_RESIZE_MODE",resize},
                    {"FG_FRUC_USE_MAIN_FFMPEG","0"},{"FG_FRUC_FFMPEG_PATH",special},{"FG_GRAIN_ENABLED","0"}};
                object req=Prepare(exe,root,input,ffmpeg,"MKV",codec,gpuDecode,caps,options,special);
                using(var core=(IDisposable)New("BridgeExecutionCore")){
                    EventInfo evt=core.GetType().GetEvent("LogLine",I);
                    Delegate handler=Handler(evt,delegate(object v){Console.WriteLine(Read(v,"Line"));});
                    evt.AddEventHandler(core,handler);
                    try{
                        var timer=System.Diagnostics.Stopwatch.StartNew();
                        object result=Read(WaitCore(core,new[]{req},240),"Result");
                        timer.Stop();
                        Console.WriteLine("ELAPSED_SECONDS="+timer.Elapsed.TotalSeconds.ToString("0.000",System.Globalization.CultureInfo.InvariantCulture));
                        Console.WriteLine("RESULT="+Read(result,"ExitCode")+"|"+Read(result,"Cancelled")+"|"+Read(result,"Exception"));
                        Console.WriteLine("WARNING="+Warning(result));
                    }finally{evt.RemoveEventHandler(core,handler);}
                }
            }catch(Exception ex){Console.WriteLine("HARNESS_ERROR="+ex.ToString());}
            finally{Console.SetOut(original);Console.SetError(err);}
        }
    }
    public static void ZeroCopyGraphDigest(string exe,string ffmpeg,string command,string output,string log){
        asm=Assembly.LoadFrom(exe);
        var a=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{command});
        int g=a.IndexOf("-filter_complex");
        if(g<0||g+1>=a.Count)throw new InvalidOperationException("No actual picture graph");
        string graph=a[g+1];
        if(!graph.EndsWith("[vout]",StringComparison.Ordinal))throw new InvalidOperationException("Unexpected picture output");
        bool h264=a.Contains("h264_nvenc"),gpu=!a.Contains("-pix_fmt")&&!a.Contains("-pix_fmt:v:0")&&
            (graph.Contains("hwupload=derive_device=cuda")||graph.Contains("scale_cuda=format="));
        string canonical=h264?"yuv420p":"yuv420p10le";
        graph=graph.Substring(0,graph.Length-6)+(gpu?",hwdownload,format="+(h264?"nv12":"p010le"):"")+",format="+canonical+"[vout]";
        var b=new List<string>{"-hide_banner","-nostdin","-loglevel","error","-y"};
        for(int j=0;j<g;j++){
            if(a[j]=="-hide_banner"||a[j]=="-stats"||a[j]=="-n"||a[j]=="-y")continue;
            if(a[j]=="-progress"||a[j]=="-stats_period"||a[j]=="-loglevel"||a[j]=="-v"){j++;continue;}
            b.Add(a[j]);
        }
        b.AddRange(new[]{"-filter_complex",graph,"-map","[vout]","-an","-sn","-dn","-frames:v","12","-c:v","rawvideo","-threads:v","1","-pix_fmt",canonical,"-fps_mode:v","passthrough","-f","framemd5",output});
        string args=(string)Static("SharedFrucCore","JoinArguments",1).Invoke(null,new object[]{b});
        using(var proc=new System.Diagnostics.Process()){
            proc.StartInfo=new System.Diagnostics.ProcessStartInfo(ffmpeg,args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true,WorkingDirectory=Path.GetDirectoryName(ffmpeg)};
            var sb=new System.Text.StringBuilder();
            proc.ErrorDataReceived+=delegate(object sender,System.Diagnostics.DataReceivedEventArgs e){if(e.Data!=null)lock(sb)sb.AppendLine(e.Data);};
            proc.OutputDataReceived+=delegate(object sender,System.Diagnostics.DataReceivedEventArgs e){if(e.Data!=null)lock(sb)sb.AppendLine(e.Data);};
            proc.Start();proc.BeginErrorReadLine();proc.BeginOutputReadLine();
            if(!proc.WaitForExit(120000)){try{proc.Kill();}catch{}throw new TimeoutException("Graph digest timed out");}
            proc.WaitForExit();
            File.WriteAllText(log,args+"\n"+sb.ToString());
            if(proc.ExitCode!=0||!File.Exists(output))throw new InvalidOperationException("Graph digest exit="+proc.ExitCode);
        }
    }
    public static void RunGpuLogged(string exe,string root,string input,string ffmpeg,string container,string codec,bool gpuDecode,string log,bool cpuSmoke){
        Console.OutputEncoding=new System.Text.UTF8Encoding(false);
        TextWriter original=Console.Out,err=Console.Error;
        using(var writer=new StreamWriter(log,false,new System.Text.UTF8Encoding(false))){
            writer.AutoFlush=true;
            var synced=TextWriter.Synchronized(writer);
            try{
                Console.SetOut(synced);Console.SetError(synced);
                if(cpuSmoke)Run(exe,root,input,ffmpeg,container,false,false);
                else RunGpu(exe,root,input,ffmpeg,container,codec,gpuDecode);
            }catch(Exception ex){Console.WriteLine("HARNESS_ERROR="+ex.ToString());}
            finally{Console.SetOut(original);Console.SetError(err);}
        }
    }
    public static void RunQueue(string exe,string root,string first,string second,string ffmpeg){
        object a=Prepare(exe,Path.GetDirectoryName(first),first,ffmpeg,"MP4");
        object b=Prepare(exe,Path.GetDirectoryName(second),second,ffmpeg,"MP4");
        Type taskType=T("BridgeTaskRequest");
        System.Collections.IList tasks=(System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(taskType));
        foreach(object req in new[]{a,b}){object task=New("BridgeTaskRequest");Set(task,"ExecutionRequest",req);tasks.Add(task);}
        using(var core=(IDisposable)New("BridgeTaskCoordinator"))
        using(var done=new ManualResetEvent(false)){
            EventInfo log=core.GetType().GetEvent("LogLine",I),item=core.GetType().GetEvent("ItemCompleted",I),completed=core.GetType().GetEvent("Completed",I);
            Delegate lh=Handler(log,delegate(object v){Console.WriteLine(Read(v,"Line"));});
            Delegate ih=Handler(item,delegate(object v){PrintResult("ITEM=",Read(v,"Result"));});
            object final=null;
            Delegate ch=Handler(completed,delegate(object v){final=Read(v,"Result");done.Set();});
            log.AddEventHandler(core,lh);item.AddEventHandler(core,ih);completed.AddEventHandler(core,ch);
            try{
                Instance(core,"StartQueue",1).Invoke(core,new object[]{tasks});
                if(!done.WaitOne(TimeSpan.FromSeconds(180))){Instance(core,"Cancel",0).Invoke(core,null);done.WaitOne(TimeSpan.FromSeconds(30));throw new TimeoutException("Queue timed out");}
                PrintResult("QUEUE=",final);
            }finally{log.RemoveEventHandler(core,lh);item.RemoveEventHandler(core,ih);completed.RemoveEventHandler(core,ch);}
        }
    }
}