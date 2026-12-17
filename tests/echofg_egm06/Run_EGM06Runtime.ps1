param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [switch]$SelfTest,
    [string]$Root,[string]$InputFile,[string]$Ffmpeg,
    [ValidateSet('sdr','pq','hlg','upstream')][string]$Variant,
    [switch]$GrainAware,[switch]$Bidirectional
)
$ErrorActionPreference='Stop'
$source=Join-Path $PSScriptRoot 'RouteRuntimeAdapter.cs'
if(-not (Test-Path -LiteralPath $source)){$source=Join-Path $PSScriptRoot '..\route_liberation\RouteRuntimeAdapter.cs'}
$code=[IO.File]::ReadAllText($source)
$helper=@'
    public static void EGM06SelfTest(string exe){
        asm=Assembly.LoadFrom(exe);
        HdrRequire(Static("NativeExecutionPreparationCore","TryPrepare",8)!=null,"Production preparation missing");
        Console.WriteLine("PASS EGM06 runtime harness compilation (GPU NOT_RUN)");
    }
    public static void EGM06Run(string exe,string root,string input,string ffmpeg,string variant,bool grainAware,bool bidirectional){
        Console.OutputEncoding=new System.Text.UTF8Encoding(false);
        asm=Assembly.LoadFrom(exe);
        root=Path.GetFullPath(root);
        HdrRequire(Inside(input,root),"Isolated input required");
        HdrRequire(!Directory.Exists(Path.Combine(root,"_OpenSVPFlow")),"SVP directory must be absent");
        bool upstream=variant=="upstream",sdr=variant=="sdr";
        HdrRequire(upstream||sdr||variant=="pq"||variant=="hlg","Invalid EGM06 case");
        string ffprobe=Path.Combine(Path.GetDirectoryName(ffmpeg),"ffprobe.exe");
        string output=Path.Combine(root,"output"),temp=Path.Combine(root,"temp");
        Directory.CreateDirectory(output);Directory.CreateDirectory(temp);
        string ini=Path.Combine(root,"FilmGrain_Config.ini");
        HdrRequire(!File.Exists(ini),"Fresh isolated root required");
        File.WriteAllText(ini,"FFMPEG_DIR="+Path.GetDirectoryName(ffmpeg)+"\r\n");
        object media;
        using(var probe=(IDisposable)New("MediaProbeCore")){
            object report=WaitCore(probe,new object[]{input,ffprobe},90);
            media=Read(report,"Info");
            HdrRequire(media!=null&&(bool)Read(media,"HasVideo"),"Media probe failed: "+Read(report,"FailureMessage"));
        }
        object hw=New("HardwareCapabilityRequest");
        Set(hw,"AppRoot",root);Set(hw,"FfmpegPath",ffmpeg);Set(hw,"FrucFfmpegPath",ffmpeg);
        Set(hw,"SpecialFfmpegPath",ffmpeg);Set(hw,"FrucPerf","medium");Set(hw,"FrucGrid","auto");
        Set(hw,"NvencQueryPath",exe);Set(hw,"ForceDetection",false);
        object caps;
        using(var detector=(IDisposable)New("HardwareCapabilityCore")){
            object result=WaitCore(detector,new[]{hw},240);
            caps=Read(result,"Snapshot");
            Console.WriteLine(Read(caps,"Diagnostics"));
            HdrRequire((bool)Read(caps,"Ready")&&(bool)Read(caps,upstream?"Av1Available":sdr?"H264Available":"HevcAvailable"),"NVENC unavailable: "+Read(caps,"Error"));
            Console.WriteLine("GPU="+Read(caps,"GpuName")+" DRIVER="+Read(caps,"DriverVersion"));
        }
        object snap=New("BridgeEnvironmentSnapshot");
        Set(snap,"Mode",upstream?"AV1":sdr?"H264":"HEVC");Set(snap,"Av1",upstream);
        Set(snap,"Speed","FAST");Set(snap,"Container","MKV");
        Set(snap,"BitrateMode","MANUAL");Set(snap,"Bitrate",20000L);
        Set(snap,"NvencRateControl","CQ");Set(snap,"NvencCq","21");
        Set(snap,"FpsMode","SOURCE");Set(snap,"HdrPolicy",upstream?"SDR":sdr?"AUTO":"PRESERVE");
        Set(snap,"TonemapAlgo","hable");Set(snap,"AudioMode","COPY");Set(snap,"HevcSpatialAq","8");
        Set(snap,"Deinterlace","OFF");Set(snap,"GrainEnabled",false);Set(snap,"FilmBorderMode","OFF");
        Set(snap,"TempMode","CUSTOM");Set(snap,"TempCustomDir",temp);
        Set(snap,"OutputMode","CUSTOM");Set(snap,"OutputCustomDir",output);
        Set(snap,"SvpInterpolate",true);Set(snap,"InterpolationEngine","ECHOFG");Set(snap,"InterpolationTargetFps","2x");
        Set(snap,"GpuDecode",upstream?"false":"true");Set(snap,"SvpHdrBackend","GPU16");
        ConfigureR12Svp(snap);
        Set(snap,"SvpHdrBackend","CPU10");Set(snap,"SvpSpeed","invalid-svp-option");
        Set(snap,"EchoSceneThreshold","10");Set(snap,"EchoAnalysisScale","2");
        Set(snap,"EchoGrainAware",grainAware?"true":"false");Set(snap,"EchoBidirectional",bidirectional?"true":"false");
        var state=(IDictionary<string,string>)Static("BridgeEnvironmentCore","Build",1).Invoke(null,new[]{snap});
        HdrRequire(state.ContainsKey("FG_INTERPOLATION_BACKEND")&&state["FG_INTERPOLATION_BACKEND"]=="EchoFG","Snapshot did not select EchoFG");
        HdrRequire(state["FG_ECHO_GRAIN_AWARE"]==(grainAware?"true":"false")&&state["FG_ECHO_BIDIRECTIONAL"]==(bidirectional?"true":"false"),"Snapshot motion flag mismatch");
        state["FG_ENCODE_PREVIEW"]="0";
        object[] prepare={root,input,media,state,caps,false,null,""};
        HdrRequire((bool)Static("NativeExecutionPreparationCore","TryPrepare",8).Invoke(null,prepare),"Production preparation rejected: "+prepare[7]);
        object req=Read(prepare[6],"ExecutionRequest");
        bool started=false;
        try{
            var outputs=(IList<string>)Read(req,"OutputFiles");
            HdrRequire(outputs!=null&&outputs.Count==1,"One registered output required");
            CheckOwned(outputs[0],output);
            HdrRequire(Path.GetFileName(outputs[0]).Contains("_EchoFG")&&!Path.GetFileName(outputs[0]).Contains("_SVP"),"EchoFG filename not selected");
            var producers=new List<object>();
            foreach(object stage in (IEnumerable)Read(req,"DirectStages"))
                if(!String.IsNullOrEmpty((string)Read(stage,"PipeProducerPath")))producers.Add(stage);
            HdrRequire(producers.Count==1,"Expected one producer in production graph");
            object st=producers[0];
            string expected=upstream?"EchoDropIn.exe":"EchoProducer.exe";
            HdrRequire(Path.GetFileName((string)Read(st,"PipeProducerPath")).Equals(expected,StringComparison.OrdinalIgnoreCase),"Internal backend selection did not bind EchoFG");
            Action prior=(Action)Read(st,"PreparedObserver");
            Set(st,"PreparedObserver",new Action(delegate{
                if(prior!=null)prior();
                string consumer=(string)Read(st,"DirectArguments");
                string producer=(string)Read(st,"PipeProducerArguments");
                string pipe=(string)Read(st,"PipeInputArguments")??"";
                var args=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{consumer});
                HdrRequire(args.Contains("yuv4mpegpipe")&&args.Contains("pipe:0"),"Y4M consumer missing");
                HdrRequire(Path.GetFileName((string)Read(st,"PipeProducerPath")).Equals(expected,StringComparison.OrdinalIgnoreCase),"Backend changed after preparation");
                var ep=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{producer});
                int positional=upstream?6:14;
                HdrRequire(ep.Count==positional+(grainAware?1:0)+(bidirectional?1:0),"EchoFG argument count");
                HdrRequire(upstream?ep[4]=="10"&&ep[5]=="2":ep[10]=="10"&&ep[11]=="2","EchoFG options not applied");
                var expectedFlags=new List<string>();if(grainAware)expectedFlags.Add("--grain-aware");if(bidirectional)expectedFlags.Add("--bidirectional");
                for(int j=0;j<expectedFlags.Count;j++)HdrRequire(ep[positional+j]==expectedFlags[j],"EchoFG motion flag not applied");
                HdrRequire(upstream?ep[2]=="SDR"&&ep[3]=="TV":ep[6]==(sdr?"SDR":variant=="pq"?"PQ":"HLG")&&ep[8]==(sdr?"P8":"P10"),"Signal/depth mismatch");
                if(upstream){
                    HdrRequire(pipe.Contains("libplacebo=")&&pipe.Contains("format=yuv420p")&&pipe.Contains("pipe:1"),"HDR SDR Vulkan Y4M upstream not selected");
                }else{
                    var tokens=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{producer});
                    HdrRequire(pipe.Length==0&&(tokens[12]=="cuda"||tokens[12]=="d3d11va"),"Explicit HWD source binding missing");
                }
                Console.WriteLine("[EGM06] ACTUAL_PRODUCER="+Read(st,"PipeProducerPath")+" "+producer);
                Console.WriteLine("[EGM06] ACTUAL_UPSTREAM="+pipe);
                Console.WriteLine("[EGM06] ACTUAL_CONSUMER="+consumer);
                Console.WriteLine("[EGM06] prepared production graph PASS");
            }));
            Console.WriteLine("PLAN="+Read(req,"ExecutionNotice"));
            Console.WriteLine("PLANNED_OUTPUT="+outputs[0]);
            Set(req,"SkipPreviewSpool",true);
            using(var core=(IDisposable)New("BridgeExecutionCore")){
                EventInfo evt=core.GetType().GetEvent("LogLine",I);
                Delegate handler=Handler(evt,delegate(object v){Console.WriteLine(Read(v,"Line"));});
                evt.AddEventHandler(core,handler);
                try{
                    started=true;
                    object result=Read(WaitCore(core,new[]{req},620),"Result");
                    HdrRequire((int)Read(result,"ExitCode")==0&&!(bool)Read(result,"Cancelled")&&Read(result,"Exception")==null,"Production execution failed: "+Read(result,"Exception"));
                }finally{evt.RemoveEventHandler(core,handler);}
            }
            HdrRequire(File.Exists(outputs[0])&&new FileInfo(outputs[0]).Length>0,"Output missing");
            foreach(string path in (IList<string>)(Read(req,"TemporaryFiles")??new string[0]))
                HdrRequire(!File.Exists(path),"Temporary file remains: "+path);
            HdrRequire(!Directory.Exists(Path.Combine(root,"_OpenSVPFlow")),"SVP directory unexpectedly created");
            Console.WriteLine("[EGM06] OpenSVPFlow directory absent; output name and options PASS");
            Console.WriteLine("PASS EGM06 actual production execution");
        }finally{if(!started)Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
    }

'@
$anchor='    public static void Run(string exe,string root,string input,string ffmpeg,string plate,string lut,string expectRoute){'
if(([regex]::Matches($code,[regex]::Escape($anchor))).Count -ne 1){throw 'Production adapter source changed'}
Add-Type -TypeDefinition ($code.Replace($anchor,$helper+[Environment]::NewLine+$anchor))
$resolved=(Resolve-Path -LiteralPath $Exe).Path
if($SelfTest){[RouteRuntimeAdapter]::EGM06SelfTest($resolved);exit 0}
if(Test-Path -LiteralPath (Join-Path $Root '_OpenSVPFlow')){throw 'SVP directory must be absent'}
Remove-Item Env:FGS_RL_R07_HWD_PRODUCTION -ErrorAction SilentlyContinue
Remove-Item Env:FGS_RL_R07_HWD_DIAGNOSTIC -ErrorAction SilentlyContinue
[RouteRuntimeAdapter]::EGM06Run($resolved,$Root,$InputFile,$Ffmpeg,$Variant,$GrainAware.IsPresent,$Bidirectional.IsPresent)
