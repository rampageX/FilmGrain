param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [switch]$SelfTest,
    [string]$Root,[string]$InputFile,[string]$Ffmpeg,
    [ValidateSet('pq-av1','sdr-h264','pq-p12')][string]$Variant
)
$ErrorActionPreference='Stop'
$source=Join-Path $PSScriptRoot 'RouteRuntimeAdapter.cs'
if(-not (Test-Path -LiteralPath $source)){$source=Join-Path $PSScriptRoot '..\route_liberation\RouteRuntimeAdapter.cs'}
$code=[IO.File]::ReadAllText($source)
$helper=@'
    static int E10ProducerIndex(IList<string> paths,IList<string> arguments,string exe,bool av1){
        HdrRequire(paths.Count==arguments.Count,"Producer inventory mismatch");
        int index=-1,mux=0;
        for(int i=0;i<paths.Count;i++){
            string path=paths[i];
            if(Path.GetFileName(path).Equals("EchoProducer.exe",StringComparison.OrdinalIgnoreCase)){
                HdrRequire(index<0,"Duplicate EchoFG producer");
                index=i;
            }else{
                var flags=(List<string>)Static("HardwareDecodeCore","SplitArguments",1).Invoke(null,new object[]{arguments[i]??""});
                HdrRequire(av1&&Path.GetFullPath(path).Equals(Path.GetFullPath(exe),StringComparison.OrdinalIgnoreCase)
                    &&flags.Count==3&&flags[0]=="--av1-hdr-ivf-stream","Unexpected producer: "+path);
                HdrRequire(index>=0&&++mux==1,"Unexpected AV1 HDR mux sequence");
            }
        }
        HdrRequire(index>=0,"EchoFG producer missing");
        HdrRequire(mux==(av1?1:0),"AV1 HDR mux producer inventory differs");
        return index;
    }
    public static void E10SelfTest(string exe){
        asm=Assembly.LoadFrom(exe);
        HdrRequire(Static("NativeExecutionPreparationCore","TryPrepare",8)!=null,"Production preparation missing");
        string echo=Path.Combine(Path.GetDirectoryName(exe),"EchoProducer.exe");
        HdrRequire(E10ProducerIndex(new[]{echo},new[]{"args"},exe,false)==0,"HEVC/H264 producer selection");
        HdrRequire(E10ProducerIndex(new[]{echo,exe},new[]{"args","\"--av1-hdr-ivf-stream\" \"clip.ivf\" \"tags\""},exe,true)==0,"AV1 HDR producer selection");
        bool rejected=false;
        try{E10ProducerIndex(new[]{echo,exe},new[]{"args","--unexpected"},exe,true);}catch{rejected=true;}
        HdrRequire(rejected,"Unrelated producer accepted");
        rejected=false;
        try{E10ProducerIndex(new[]{echo,echo},new[]{"args","args"},exe,true);}catch{rejected=true;}
        HdrRequire(rejected,"Duplicate EchoFG producer accepted");
        Console.WriteLine("PASS E10 runtime harness compilation and producer inventory (GPU NOT_RUN)");
    }
    public static void E10Run(string exe,string root,string input,string ffmpeg,string variant){
        Console.OutputEncoding=new System.Text.UTF8Encoding(false);
        asm=Assembly.LoadFrom(exe);
        root=Path.GetFullPath(root);
        HdrRequire(Inside(input,root),"Isolated input required");
        HdrRequire(!Directory.Exists(Path.Combine(root,"_OpenSVPFlow")),"SVP directory must be absent");
        bool av1=variant=="pq-av1", h264=variant=="sdr-h264", hwd=variant!="pq-p12";
        HdrRequire(av1||h264||variant=="pq-p12","Invalid E10 case");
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
            HdrRequire((bool)Read(caps,"Ready")&&(bool)Read(caps,av1?"Av1Available":h264?"H264Available":"HevcAvailable"),"NVENC unavailable: "+Read(caps,"Error"));
            Console.WriteLine("GPU="+Read(caps,"GpuName")+" DRIVER="+Read(caps,"DriverVersion"));
        }
        object snap=New("BridgeEnvironmentSnapshot");
        Set(snap,"Mode",av1?"AV1":h264?"H264":"HEVC");Set(snap,"Av1",av1);
        Set(snap,"Speed","FAST");Set(snap,"Container","MKV");
        Set(snap,"BitrateMode","MANUAL");Set(snap,"Bitrate",20000L);
        Set(snap,"NvencRateControl","CQ");Set(snap,"NvencCq","21");
        Set(snap,"FpsMode","SOURCE");Set(snap,"HdrPolicy",h264?"AUTO":"PRESERVE");
        Set(snap,"TonemapAlgo","hable");Set(snap,"AudioMode","COPY");Set(snap,"HevcSpatialAq","8");
        Set(snap,"Deinterlace","OFF");Set(snap,"GrainEnabled",false);Set(snap,"FilmBorderMode","OFF");
        Set(snap,"TempMode","CUSTOM");Set(snap,"TempCustomDir",temp);
        Set(snap,"OutputMode","CUSTOM");Set(snap,"OutputCustomDir",output);
        Set(snap,"SvpInterpolate",true);Set(snap,"InterpolationEngine","ECHOFG");Set(snap,"InterpolationTargetFps","2x");
        Set(snap,"GpuDecode",hwd?"true":"false");Set(snap,"SvpHdrBackend","GPU16");
        ConfigureR12Svp(snap);
        Set(snap,"SvpHdrBackend","CPU10");Set(snap,"SvpSpeed","invalid-svp-option");
        Set(snap,"EchoSceneThreshold","10");Set(snap,"EchoAnalysisScale","2");
        var state=(IDictionary<string,string>)Static("BridgeEnvironmentCore","Build",1).Invoke(null,new[]{snap});
        HdrRequire(state.ContainsKey("FG_INTERPOLATION_BACKEND")&&state["FG_INTERPOLATION_BACKEND"]=="EchoFG","Snapshot did not select EchoFG");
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
            var producerPaths=new List<string>();
            var producerArguments=new List<string>();
            foreach(object stage in producers){
                producerPaths.Add((string)Read(stage,"PipeProducerPath"));
                producerArguments.Add((string)Read(stage,"PipeProducerArguments"));
            }
            object st=producers[E10ProducerIndex(producerPaths,producerArguments,exe,av1)];
            string expected="EchoProducer.exe";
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
                HdrRequire(ep.Count==(hwd?14:13)&&ep[10]=="10"&&ep[11]=="2","EchoFG options not applied");
                HdrRequire(pipe.Length==0,"Unexpected upstream pipe");
                HdrRequire(hwd?(ep[12]=="cuda"||ep[12]=="d3d11va"):ep[12]=="cpu","Unexpected decoder selection");
                HdrRequire(av1?ep[6]=="PQ"&&ep[8]=="P10":h264?ep[6]=="SDR"&&ep[8]=="P8":ep[6]=="PQ"&&ep[7]=="PC"&&ep[8]=="P12","Unexpected native producer signal/depth");
                Console.WriteLine("[E10] ACTUAL_PRODUCER="+Read(st,"PipeProducerPath")+" "+producer);
                Console.WriteLine("[E10] ACTUAL_UPSTREAM="+pipe);
                Console.WriteLine("[E10] ACTUAL_CONSUMER="+consumer);
                Console.WriteLine("[E10] prepared production graph PASS");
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
            Console.WriteLine("[E10] OpenSVPFlow directory absent; output name and options PASS");
            Console.WriteLine("PASS E10 actual production execution");
        }finally{if(!started)Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
    }

'@
$anchor='    public static void Run(string exe,string root,string input,string ffmpeg,string plate,string lut,string expectRoute){'
if(([regex]::Matches($code,[regex]::Escape($anchor))).Count -ne 1){throw 'Production adapter source changed'}
Add-Type -TypeDefinition ($code.Replace($anchor,$helper+[Environment]::NewLine+$anchor))
$resolved=(Resolve-Path -LiteralPath $Exe).Path
if($SelfTest){[RouteRuntimeAdapter]::E10SelfTest($resolved);exit 0}
if(Test-Path -LiteralPath (Join-Path $Root '_OpenSVPFlow')){throw 'SVP directory must be absent'}
Remove-Item Env:FGS_RL_R07_HWD_PRODUCTION -ErrorAction SilentlyContinue
Remove-Item Env:FGS_RL_R07_HWD_DIAGNOSTIC -ErrorAction SilentlyContinue
[RouteRuntimeAdapter]::E10Run($resolved,$Root,$InputFile,$Ffmpeg,$Variant)
