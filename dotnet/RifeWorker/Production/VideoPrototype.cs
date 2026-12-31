// Independent SDR video proof of concept. Uses unmodified AiFrameGenerator v1.0.2 core.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading.Tasks;
using InterpolatIt.Core.Gpu;
using InterpolatIt.Core.Inference;
using InterpolatIt.Core.Util;
using Vortice.Direct3D11;
using Vortice.DXGI;

internal static partial class VideoPrototype
{
    static string E(string n) => Environment.GetEnvironmentVariable(n) ?? throw new Exception("Missing " + n);
    // Verify the actual D3D11 CUDA adapter, not a guessed GPU model name.
    static int RequireTensorArchitecture(long luid)
    {
        int cap=TensorRtInstallation.SupportedCapability(luid)??0;
        if(cap!=75&&cap!=89)throw new InvalidOperationException("RIFE TensorRT candidate supports SM75/SM89; actual SM"+cap);
        string builder=Path.Combine(E("AFG_TRT"),"nvinfer_builder_resource_sm"+cap+"_10.dll");
        string expected=cap==75?"92a1928ff0715a8eca415cba4c39dd58e82abf168761c16c88c092e521523be8":"cdfce4cdf09b3c1841df90769d75433628848eb26a4cf4737049354a3c2338a7";
        using var stream=File.OpenRead(builder);
        string hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream));
        if(!hash.Equals(expected,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("RIFE TensorRT builder SHA256 mismatch: "+builder);
        Console.WriteLine("RIFE TensorRT device: SM"+cap);
        return cap;
    }
    static string F(decimal n) => n.ToString("0.#########", CultureInfo.InvariantCulture);
    static string F(double n) => n.ToString("F3", CultureInfo.InvariantCulture);
    static double Ms(long t) => Stopwatch.GetElapsedTime(t).TotalMilliseconds;
    // The IPC bridge owns its temporary AFG_CACHE; the host supplies an independent
    // persistent root for production. Standalone historical harnesses retain their own cache.
    static string TensorCacheRoot() => Path.GetFullPath(Environment.GetEnvironmentVariable("FGS_RIFE_CACHE_ROOT") ?? E("AFG_CACHE"));
    static FileStream LockTensorCache(string root)
    {
        Directory.CreateDirectory(root);
        string path=Path.Combine(root,".fgs-tensorrt.lock");
        long start=Stopwatch.GetTimestamp();
        while(true)
        {
            try { return new FileStream(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None); }
            catch(IOException e) when ((e.HResult&0xffff)==32 || (e.HResult&0xffff)==33)
            {
                if(Stopwatch.GetElapsedTime(start)>TimeSpan.FromMinutes(10))
                    throw new IOException("Timed out waiting for the RIFE engine cache: "+path,e);
                System.Threading.Thread.Sleep(100);
            }
        }
    }
    static void TensorCacheContract()
    {
        string test=Path.Combine(E("AFG_OUTPUT"),"cache contract & ( ) ^ % ! 中文-"+Guid.NewGuid().ToString("N"));
        string root=Path.Combine(test,"persistent"),work=Path.Combine(test,"task");
        string? oldRoot=Environment.GetEnvironmentVariable("FGS_RIFE_CACHE_ROOT"),oldCache=Environment.GetEnvironmentVariable("AFG_CACHE");
        try
        {
            Directory.CreateDirectory(work);
            Environment.SetEnvironmentVariable("FGS_RIFE_CACHE_ROOT",root);
            Environment.SetEnvironmentVariable("AFG_CACHE",Path.Combine(work,"cache"));
            if(TensorCacheRoot()!=root || Directory.Exists(root))throw new InvalidOperationException("RIFE cache root contract");
            using(LockTensorCache(root))
            {
                bool blocked=false;
                try { using var other=new FileStream(Path.Combine(root,".fgs-tensorrt.lock"),FileMode.Open,FileAccess.ReadWrite,FileShare.None); }
                catch(IOException e) when((e.HResult&0xffff)==32 || (e.HResult&0xffff)==33) { blocked=true; }
                if(!blocked)throw new InvalidOperationException("RIFE cache must be exclusive");
                File.WriteAllText(Path.Combine(root,"engine.marker"),"persistent");
            }
            Directory.Delete(work,true);
            using(LockTensorCache(root))
                if(!File.Exists(Path.Combine(root,"engine.marker")))throw new InvalidOperationException("RIFE cache did not survive task cleanup");
            Stage("rife-persistent-cache-contract-pass");
        }
        finally
        {
            Environment.SetEnvironmentVariable("FGS_RIFE_CACHE_ROOT",oldRoot);
            Environment.SetEnvironmentVariable("AFG_CACHE",oldCache);
            if(Directory.Exists(test))Directory.Delete(test,true);
        }
    }
    static TensorRtSession CreateCachedTensorSession(TensorRtBackend trt,ModelInfo model,int iw,int ih,string root)
    {
        // Serialize the upstream check/load/build/atomic publication across worker processes.
        // The OS releases this handle even if the supervised worker is killed.
        long wait=Stopwatch.GetTimestamp();
        using var cacheLock=LockTensorCache(root);
        bool hit=trt.IsCompiled(model,iw,ih);
        Console.WriteLine($"[RIFE cache] {(hit?"HIT":"MISS")} {model.Id} {iw}x{ih}; root={root}; lock_wait_ms={F(Ms(wait))}");
        long start=Stopwatch.GetTimestamp();
        TensorRtSession session;
        try { session=trt.CreateSession(model,iw,ih); }
        catch(InvalidOperationException) when(hit && !trt.IsCompiled(model,iw,ih))
        {
            // Pinned upstream invalidates a failed cached engine itself. Retry only that
            // case, once, without bypassing its flow self-test or switching backends.
            Console.WriteLine("[RIFE cache] INVALIDATED; rebuilding once");
            session=trt.CreateSession(model,iw,ih);
        }
        Console.WriteLine($"[RIFE cache] READY session_ms={F(Ms(start))}; compiled={trt.IsCompiled(model,iw,ih)}");
        return session;
    }
    readonly record struct Rate(long Num,long Den)
    {
        public static Rate Parse(string value)
        {
            var p=value.Split('/');
            if(p.Length!=2 || !long.TryParse(p[0],out long n) || !long.TryParse(p[1],out long d) || n<=0 || d<=0 || n>100000000 || d>100000000 || (decimal)n/d>240 || (decimal)n/d<1) throw new ArgumentException("Invalid rate: "+value);
            return new Rate(n,d);
        }
        // In PTS mode the nominal rate is only a single-frame fallback,
        // never an admission criterion or the source interpolation lattice.
        public static Rate ParseNominal(string value)
        {
            var p=value.Split('/');
            if(p.Length!=2||!int.TryParse(p[0],out int n)||!int.TryParse(p[1],out int d)||n<0||d<0||(n>0&&d==0))
                throw new ArgumentException("Invalid nominal rate: "+value);
            return new Rate(n,d);
        }
        public decimal Value => (decimal)Num/Den;
        public override string ToString() => $"{Num}/{Den}";
    }
    // All comparisons are exact integer-valued decimal products; no accumulated floating-point time.
    static decimal Position(long k,Rate src,Rate dst) => (decimal)k*dst.Den*src.Num;
    static decimal Boundary(long i,Rate src,Rate dst) => (decimal)i*src.Den*dst.Num;
    static int ReadFrame(Stream stream,byte[] buffer)
    {
        int n=0;
        while(n<buffer.Length){int r=stream.Read(buffer,n,buffer.Length-n);if(r==0)break;n+=r;}
        if(n!=0 && n!=buffer.Length)throw new IOException($"Truncated decoded frame: {n}/{buffer.Length} bytes");
        return n;
    }
    sealed class Child : IDisposable
    {
        readonly Process p; readonly Task drain; readonly StreamWriter log;
        public Stream Output => p.StandardOutput.BaseStream;
        public Stream Input => p.StandardInput.BaseStream;
        public Child(string exe,IEnumerable<string> args,string logPath,bool read=false,bool write=false)
        {
            var si=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=read,RedirectStandardInput=write};
            if(write)si.StandardInputEncoding=new System.Text.UTF8Encoding(false);
            foreach(var a in args)si.ArgumentList.Add(a);
            log=new StreamWriter(logPath,false,new System.Text.UTF8Encoding(false)){AutoFlush=true};
            try { p=Process.Start(si)??throw new IOException("Could not start FFmpeg"); }
            catch{log.Dispose();throw;}
            drain=Task.Run(async()=>{string? line;while((line=await p.StandardError.ReadLineAsync())!=null)await log.WriteLineAsync(line);});
        }
        public void FinishInput() => p.StandardInput.Close();
        public void Abort()
        {
            try{if(!p.HasExited){p.Kill(entireProcessTree:true);p.WaitForExit();}}catch{}
        }
        public void End(string name)
        {
            p.WaitForExit();drain.GetAwaiter().GetResult();if(p.ExitCode!=0)throw new IOException($"{name} failed, exit {p.ExitCode}. See its log.");
        }
        public void Dispose()
        {
            Abort();
            try{drain.GetAwaiter().GetResult();}catch{}
            log.Dispose();p.Dispose();
        }
    }
    static void Stage(string name)
    {
        string? output=Environment.GetEnvironmentVariable("AFG_OUTPUT");
        string line=DateTime.Now.ToString("O",CultureInfo.InvariantCulture)+" "+name;
        if(!string.IsNullOrEmpty(output))
            File.AppendAllText(Path.Combine(output,"Stage.log"),line+Environment.NewLine,new System.Text.UTF8Encoding(false));
        Console.WriteLine("[stage] "+line);Console.Out.Flush();
    }
    [MTAThread]
    static int Main()
    {
        try
        {
            // Very first managed instruction, before loading any GPU model/device.
            Stage("managed-main");
            if(Environment.GetEnvironmentVariable("AFG_STARTUP_PROBE") is "1" or "2")
            {
                // Do not call Run(), enumerate devices, load models, invoke any
                // native graphics bridge, or launch FFmpeg in this diagnostic.
                if(Environment.GetEnvironmentVariable("AFG_STARTUP_PROBE")=="2")
                {
                    SignalOptions.CompileContract();
                    RifeGpuClock.Contract();
                    RifePacketClock.Contract();
                    RifeSourceCadence.Contract();
                    TensorCacheContract();
                    Stage("color-shader-contract-success-no-gpu");
                }
                Stage("startup-probe-success-no-gpu");
                return 0;
            }
            CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
            string? endpoint=Environment.GetEnvironmentVariable("AFG_GPU_IPC_PIPE");
            if(Environment.GetEnvironmentVariable("AFG_OUTPUT_MODE")=="GpuIpc")
                RunGpuIpc(endpoint??throw new InvalidOperationException("Missing GPU IPC endpoint"));
            else Run();
            Stage("completed");return 0;
        }
        catch(Exception e){Console.Error.WriteLine(e);Console.Error.Flush();return 1;}
    }
    static void Run()
    {
        string report=E("AFG_OUTPUT"), ff=E("AFG_FFMPEG"), input=E("AFG_VIDEO"), result=E("AFG_RESULT");
        string start=E("AFG_START"), duration=E("AFG_DURATION"), backend=E("AFG_BACKEND"), id=E("AFG_MODEL");
        string encoderConfig=E("AFG_ENCODER_CONFIG");
        var encoderOptions=EncoderOptions.Parse(encoderConfig);
        string signalConfig=E("AFG_SIGNAL_CONFIG");
        var signal=SignalOptions.Parse(signalConfig);
        int w=int.Parse(E("AFG_WIDTH")), h=int.Parse(E("AFG_HEIGHT")), iw=int.Parse(E("AFG_FLOW_W")), ih=int.Parse(E("AFG_FLOW_H"));
        bool cutGuard=E("AFG_CUT")=="1", audio=E("AFG_AUDIO")=="1";
        string outputMode=E("AFG_OUTPUT_MODE");
        if(outputMode!="GpuInput"||backend!="TensorRT")throw new ArgumentException("Production requires GpuInput + TensorRT; no fallback");
        int sourceDepth=int.Parse(E("AFG_SOURCE_DEPTH"));
        if(sourceDepth!=8&&sourceDepth!=10)throw new ArgumentException("Production requires an 8/10-bit decoded source.");
        if(E("AFG_SOURCE_FULL")!=(signal.Full==1?"1":"0"))throw new ArgumentException("Source/encoder range contract mismatch.");
        bool highPrecision=sourceDepth==10;
        string synthesisTexture=highPrecision?"R16G16B16A16_UNorm":"B8G8R8A8_UNorm";
        bool batchMode=outputMode=="GpuInputBatch";
        bool hardwareInput=outputMode=="GpuInput"||batchMode,direct=outputMode!="P01";
        string requestedClock=Environment.GetEnvironmentVariable("AFG_SOURCE_CLOCK")??"cfr";
        if(requestedClock!="cfr"&&requestedClock!="pts"&&requestedClock!="auto")throw new ArgumentException("Unknown RIFE source clock: "+requestedClock);
        string clockMode=requestedClock,selection="explicit-cfr";
        bool inspect=requestedClock!="cfr";
        Rate src=inspect?Rate.ParseNominal(E("AFG_SOURCE_RATE")):Rate.Parse(E("AFG_SOURCE_RATE")),dst=Rate.Parse(E("AFG_TARGET_RATE"));
        if(inspect&&(!hardwareInput||batchMode))throw new ArgumentException("PTS clock requires the production GpuInput route.");
        if(inspect&&audio)throw new ArgumentException("Exact-clock video-only worker requires caller-owned audio/timeline mux.");
        RifePacketClock? packetClock=null,manifest=null;
        long provenFirst=0,provenCfrPackets=0;
        if(inspect)
        {
            Stage("probe-exact-packet-clock");
            manifest=RifePacketClock.Probe(E("AFG_FFPROBE"),input,report);
            if(requestedClock=="auto"&&decimal.Parse(duration,CultureInfo.InvariantCulture)==0&&manifest.ProvesCfr(src.Num,src.Den,out provenFirst))
            {
                clockMode="cfr";selection="packet-cfr-lattice";provenCfrPackets=manifest.Count;
            }
            else
            {
                clockMode="pts";selection="actual-pts";packetClock=manifest;
            }
        }
        bool exact=clockMode=="pts";
        if(!exact&&dst.Value<=src.Value)throw new ArgumentException("Target must exceed proven CFR source rate.");
        long clipCount=exact?RifeGpuClock.ClipCount(decimal.Parse(duration,CultureInfo.InvariantCulture),(int)dst.Num,(int)dst.Den):long.MaxValue;
        Console.WriteLine($"[RIFE clock] requested={requestedClock} selected={clockMode} proof={selection}");
        if(hardwareInput&&!System.Text.RegularExpressions.Regex.IsMatch(start,@"^0+(?::00:00)?(?:\.0+)?$"))
            throw new ArgumentException("P03-B1 only supports zero start/CFR; use Direct explicitly for other selections.");
        if(w<2||h<2||w>16384||h>16384||(w&1)!=0||(h&1)!=0)throw new ArgumentException("D3D11 feature-level 11 texture requires even dimensions up to 16384; actual NVDEC/NVENC caps checked separately.");
        Stage("model-registry");
        var registry=ModelRegistry.Load(E("AFG_MODELS"));var model=registry.Find(id,"fp16");
        if(iw%model.Multiple!=0||ih%model.Multiple!=0)throw new InvalidOperationException("RIFE model geometry is not aligned");
        Stage("enumerate-d3d11-adapters");
        var adapters=GpuDevice.List().Where(g=>g.IsNvidia).ToArray();
        if(adapters.Length!=1)throw new Exception("This prototype requires exactly one NVIDIA adapter to match D3D11 and NVENC GPU 0.");
        var info=adapters[0];
        Stage("create-d3d11-device");
        using var gpu=GpuDevice.Create(info.Luid);long luid=GpuDevice.LuidToInt64(gpu.Adapter.Luid);
        Console.WriteLine($"GPU: {gpu.Adapter.Description}; LUID={luid}; VRAM={info.VramBytes}");
        int cap=RequireTensorArchitecture(luid);
        if(cap==75&&E("AFG_SOURCE_CODEC")=="av1")throw new NotSupportedException("SM75 has no AV1 NVDEC; direct RIFE requires hardware decode.");
        if(cap==75&&encoderOptions.Name.Equals("AV1",StringComparison.OrdinalIgnoreCase))throw new NotSupportedException("SM75 has no AV1 NVENC.");
        Console.WriteLine($"{backend} {id}, {w}x{h} via {iw}x{ih}, source {(exact?"PTS":"CFR")} {src}, target {dst}, {encoderOptions.Name} NVENC config {encoderConfig}, cut guard {cutGuard}");
        TensorRtBackend? trt=null;
        try
        {
            long init=Stopwatch.GetTimestamp();
            IFlowEstimator Create()
            {
                if(backend=="TensorRT")
                {
                    string cache=TensorCacheRoot();
                    trt=TensorRtBackend.TryCreate(E("AFG_TRT"),cache,luid,gpu.Adapter.Description,out string? why);
                    if(trt==null)throw new Exception("TensorRT unavailable: "+why+" (no fallback).");
                    return CreateCachedTensorSession(trt,model,iw,ih,cache);
                }
                if(backend!="DirectML")throw new Exception("Unknown backend.");
                var dml=EpCatalog.GetBackends().FirstOrDefault(b=>b.Kind==BackendKind.DirectML&&b.AdapterLuid==luid)??throw new Exception("DirectML adapter match failed (no fallback).");
                return FlowSession.Create(dml,model,iw,ih,new FlowSessionOptions{StrictGpu=true});
            }
            Stage("create-inference-session");
            Console.WriteLine("Creating inference session (uncached TensorRT may compile)...");
            using var s=Create();double initMs=Ms(init);
            Console.WriteLine($"Session ready: {F(initMs)} ms; actual backend: {s.BackendName}");
            Stage("configure-gpu-analyzer-synthesizer");
            using var an=new FrameAnalyzer(gpu);using var sy=new Synthesizer(gpu);using var tensor=new NativeBuffer(3L*iw*ih*2);
            an.Configure(iw,ih);sy.Configure(iw,ih);using var dest=new Image(gpu,w,h,null,highPrecision);
            Console.WriteLine("Full-resolution synthesis texture: "+synthesisTexture+"; model input remains FP16.");
            string staged=Path.Combine(Path.GetDirectoryName(result)!,"video-only.partial.mkv"), muxed=Path.Combine(Path.GetDirectoryName(result)!,"mux.partial.mkv");
            string ts=Path.Combine(Path.GetDirectoryName(result)!,encoderOptions.Av1?"video-only.partial.ivf":"video-only.partial.ts");
            var decArgs=new List<string>{"-hide_banner","-loglevel","warning","-xerror","-nostdin","-ss",start,"-noautorotate","-i",input,"-map","0:v:0","-an","-sn","-dn"};
            if(duration!="0")decArgs.AddRange(new[]{"-t",duration});
            // Normalize timestamps to explicit source CFR before interpolation; no screen refresh involvement.
            decArgs.AddRange(new[]{"-vf",$"fps=fps={src}:start_time=0,scale=in_color_matrix=bt709:out_range=full,format=bgra","-fps_mode","passthrough","-c:v","rawvideo","-threads:v","1","-pix_fmt","bgra","-f","rawvideo","pipe:1"});
            // FFmpeg only remuxes compressed video in GPU input mode. No video decoder/filter is opened.
            var compressedArgs=new List<string>{"-hide_banner","-loglevel","warning","-xerror","-nostdin","-i",input,"-map","0:v:0","-an","-sn","-dn","-c:v","copy","-avoid_negative_ts","disabled","-f","matroska","-live","1","-cluster_time_limit","100","-write_crc32","0","pipe:1"};
            if(exact){compressedArgs.Insert(compressedArgs.IndexOf("-i"),"-copyts");compressedArgs.Insert(compressedArgs.IndexOf("-c:v"),"-copyinkf");}
            var encArgs=new[]{"-hide_banner","-loglevel","warning","-nostdin","-y","-f","rawvideo","-pixel_format","bgra","-video_size",$"{w}x{h}","-framerate",dst.ToString(),"-i","pipe:0","-map","0:v:0","-an","-vf","scale=out_color_matrix=bt709:out_range=tv,format=yuv420p","-c:v","hevc_nvenc","-gpu","0","-preset","p4","-tune","hq","-rc","constqp","-qp","0","-pix_fmt","yuv420p","-color_range","tv","-colorspace","bt709","-color_primaries","bt709","-color_trc","bt709","-fps_mode","passthrough",staged};
            // NVENC uses its own adapter index; single NVIDIA GPU is required by this prototype.
            long decoded=0,k=0,generated=0,original=0,snapped=0,cutCopies=0,tail=0,cuts=0,sourceClockEnd=0,missingTicks=0;
            long sourceBytes=0,pipeBytes=0,readbackBytes=0;
            long expectedExactFrames=0,exactOrigin=0,exactLast=0,exactLastDuration=0,exactPriorDelta=0;
            string finalClock="nominal-cfr";
            double gpuMs=0,readMs=0,analysisMs=0,writeMs=0,decodeWaitMs=0,uploadMs=0,inferMs=0,maskMs=0,uploadFieldMs=0,synthSubmitMs=0,legacyFenceMs=0,encoderDrainMs=0,decodeDrainMs=0,decodeWorkerMs=0;
            double directInitMs=0,directAcquireMs=0,directConversionMs=0,directFenceMs=0,directSubmitMs=0,directFinishMs=0,tsMuxSeconds=0;
            long cpuQueueBytes=0,gpuPoolBytes=0;
            GpuNvencOutput.Stats directStats=default;
            ResolvedEncoderOptions effectiveEncoder=default;
            GpuDecodeSource.Stats inputStats=default;
            long inputConsumed=0,inputCompressedPipeBytes=0,inputPoolBytes=0;
            double inputConversionSubmitMs=0,inputConversionFenceMs=0,inputMaxPtsErrorMs=0,inputInitMs=0;
            bool inputClipStop=false;
            long directFenceCount=0,inputSharedFenceReleases=0;
            int directPeakUnsubmitted=0,inputPeakHeld=0;
            var watch=Stopwatch.StartNew();var progress=Stopwatch.StartNew();
            try
            {
                Stage("create-output-encoder-and-ffmpeg-source");
                long setup=Stopwatch.GetTimestamp();
                using(var gpuOut=direct?new GpuNvencOutput(gpu,w,h,(uint)dst.Num,(uint)dst.Den,encoderOptions,signal,ts,batchMode):null)
                using(var dec=new Child(ff,hardwareInput?compressedArgs:decArgs,Path.Combine(report,"Decode.log"),read:true))
                using(var enc=direct?null:new Child(ff,encArgs,Path.Combine(report,"Encode.log"),write:true))
                using(var prefetch=direct&&!hardwareInput?new FramePrefetch(dec.Output,checked(w*h*4),ReadFrame,dec.Abort):null)
                {
                    if(direct)directInitMs=Ms(setup);
                    Stage(hardwareInput?"create-nvdec-input":"create-reference-input");
                    long inputInit=Stopwatch.GetTimestamp();
                    using var gpuInput=hardwareInput?new GpuDecodeSource(gpu,dec.Output,dec.Abort,w,h,sourceDepth,E("AFG_SOURCE_FULL")=="1",E("AFG_SOURCE_CODEC"),src.Num,src.Den,duration,signal,batchMode,packetClock):null;
                    if(hardwareInput)inputInitMs=Ms(inputInit);
                    // Keep P01's CPU buffers and texture creation unmodified in reference mode.
                    byte[]? a=direct?null:new byte[checked(w*h*4)],b=direct?null:new byte[checked(w*h*4)];
                    Image? old=null,spare=null;
                    long lastReleaseFence=0;
                    void FinishPair()
                    {
                        if(!batchMode)return;
                        gpuOut!.Flush();
                        if(gpuInput!.HeldCount!=0)
                        {
                            // Each source pair emitted >=1 output because dst>src.
                            // A newer completed GPU fence covers both source-plane
                            // conversions and all queued synth/NV12 draws.
                            if(gpuOut.FenceCount<=lastReleaseFence)
                                throw new InvalidOperationException("No newer GPU fence for input plane release");
                            gpuInput.ReleaseAfterSharedFence();
                            lastReleaseFence=gpuOut.FenceCount;
                        }
                    }
                    byte[]? Next(byte[]? buffer)
                    {
                        long t=Stopwatch.GetTimestamp();
                        byte[]? next=prefetch!=null?prefetch.Next():(ReadFrame(dec.Output,buffer!)==0?null:buffer);
                        decodeWaitMs+=Ms(t);
                        if(next!=null)sourceBytes+=next.Length;
                        return next;
                    }
                    void Analyze(Image x){long t=Stopwatch.GetTimestamp();an.Analyze(x.View,w,h,w,h,tensor.Pointer);s.SubmitFrame(tensor.Pointer);analysisMs+=Ms(t);}
                    void Emit(Image image,byte[]? pixels)
                    {
                        if(gpuOut!=null)gpuOut.Emit(image.View,k);
                        else
                        {
                            if(pixels==null)
                            {
                                long r=Stopwatch.GetTimestamp();pixels=gpu.ReadBack(image.Texture,w,h);readMs+=Ms(r);readbackBytes+=pixels.Length;
                            }
                            long t=Stopwatch.GetTimestamp();enc!.Input.Write(pixels,0,pixels.Length);writeMs+=Ms(t);pipeBytes+=pixels.Length;
                        }
                        k++;
                    }
                    Image Upload(byte[] pixels,Image? reusable)
                    {
                        long t=Stopwatch.GetTimestamp();
                        if(reusable==null)reusable=new Image(gpu,w,h,pixels);
                        else reusable.Update(gpu,w,h,pixels);
                        uploadMs+=Ms(t);
                        prefetch?.Return(pixels);
                        return reusable;
                    }
                    Image? ReadImage(byte[]? cpu,Image? reusable)
                    {
                        if(gpuInput==null)
                        {
                            byte[]? pixels=Next(cpu);
                            return pixels==null?null:Upload(pixels,reusable);
                        }
                        bool created=reusable==null;
                        Image image=reusable??new Image(gpu,w,h,null,highPrecision);
                        try
                        {
                            if(gpuInput.ReadInto(image.Target!,decoded))return image;
                            if(created)image.Dispose();
                            return null;
                        }
                        catch{if(created)image.Dispose();throw;}
                    }
                    try
                    {
                        Stage("read-first-source-frame");
                        old=ReadImage(a,null);
                        if(old==null)throw new Exception("No decoded frames in selected interval.");
                        decoded=1;
                        long oldClock=0,oldPts=gpuInput?.PresentationPts??0,oldDuration=gpuInput?.PresentationDuration??0,lastDelta=0;
                        RifeGpuClock? ptsClock=exact?new RifeGpuClock(oldPts,packetClock!.TbNum,packetClock.TbDen,(int)dst.Num,(int)dst.Den,(int)src.Num,(int)src.Den):null;
                        exactOrigin=oldPts;bool clipped=false;
                        Stage("first-frame-analyze");
                        Analyze(old);an.AcceptAndCheckCut();
                        Stage("video-loop");
                        while(true)
                        {
                            // Both Direct modes reuse the two full-resolution source textures.
                            Image? newer=ReadImage(b,spare);
                            if(newer==null)break;
                            spare=null;
                            long newClock=gpuInput?.ClockIndex??decoded,newPts=gpuInput?.PresentationPts??0,newDuration=gpuInput?.PresentationDuration??0;decoded++;
                            try
                            {
                                Analyze(newer);bool cut=an.AcceptAndCheckCut()&&cutGuard;if(cut)cuts++;
                                decimal left=Boundary(oldClock,src,dst),right=Boundary(newClock,src,dst);bool mask=false;
                                var exactLeft=ptsClock?.At(oldPts)??default;
                                var exactRight=ptsClock?.At(newPts)??default;
                                if(exact&&exactRight<=exactLeft)throw new IOException("Non-increasing source presentation PTS");
                                while(exact?k<clipCount&&ptsClock!.OutputAt(k)<exactRight:Position(k,src,dst)<right)
                                {
                                    double t;bool endpoint;
                                    if(exact){var pos=ptsClock!.OutputAt(k);t=RifeGpuClock.Fraction(pos,exactLeft,exactRight);endpoint=pos==exactLeft;}
                                    else{decimal pos=Position(k,src,dst);if(pos<left)throw new InvalidOperationException("Timeline invariant failed.");t=(double)((pos-left)/(right-left));endpoint=pos==left;}
                                    if(endpoint){Emit(old,a);original++;}
                                    else if(cut){Emit(old,a);cutCopies++;}
                                    else if(t<model.MinTimestep || t>1-model.MinTimestep){if(t<0.5)Emit(old,a);else Emit(newer,b);snapped++;}
                                    else
                                    {
                                        long p=Stopwatch.GetTimestamp(),step=p;s.Run((float)t);inferMs+=Ms(step);
                                        if(!mask){step=Stopwatch.GetTimestamp();sy.BuildPairMask(old.View,newer.View,w,h);maskMs+=Ms(step);mask=true;}
                                        step=Stopwatch.GetTimestamp();sy.UploadField(s.Flow,s.MaskLogit);uploadFieldMs+=Ms(step);
                                        step=Stopwatch.GetTimestamp();sy.Render(old.View,newer.View,w,h,w,h,dest.Target!);synthSubmitMs+=Ms(step);
                                        if(!direct){step=Stopwatch.GetTimestamp();gpu.WaitForGpu();legacyFenceMs+=Ms(step);}
                                        gpuMs+=Ms(p);
                                        Emit(dest,null);generated++;
                                    }
                                }
                                FinishPair();
                                if(direct)spare=old;else old.Dispose();
                                old=newer;newer=null;oldClock=newClock;(a,b)=(b,a);
                                if(exact){lastDelta=checked(newPts-oldPts);oldPts=newPts;oldDuration=newDuration;}
                            }
                            finally{newer?.Dispose();}
                            if(exact&&k>=clipCount){gpuInput!.StopAtClip();clipped=true;break;}
                            if(progress.Elapsed.TotalSeconds>=2){Console.WriteLine($"Source {decoded} frames, output {k}, AI {generated}, cuts {cuts}, {k/Math.Max(0.001,watch.Elapsed.TotalSeconds):F1} output fps");Console.Out.Flush();progress.Restart();}
                        }
                        if(exact)
                        {
                            exactLast=oldPts;exactLastDuration=oldDuration;exactPriorDelta=lastDelta;
                            expectedExactFrames=clipped?clipCount:Math.Min(clipCount,ptsClock!.EndCount(oldPts,oldDuration,lastDelta));
                            finalClock=clipped?"clip":oldDuration>0?"packet-duration":lastDelta>0?"previous-display-interval":"nominal-single-frame";
                            while(k<expectedExactFrames){if(ptsClock!.OutputAt(k)==ptsClock.At(oldPts))original++;else tail++;Emit(old,a);}
                        }
                        else
                        {
                            sourceClockEnd=checked(oldClock+1);
                            missingTicks=gpuInput?.MissingSourceTicks??0;
                            if(sourceClockEnd!=decoded+missingTicks)throw new Exception("Source timeline counter mismatch.");
                            if(provenCfrPackets>0&&(decoded!=provenCfrPackets||missingTicks!=0||sourceClockEnd!=provenCfrPackets))
                                throw new IOException("Decoded CFR cadence disagrees with compressed packet proof; no fallback.");
                            decimal end=Boundary(sourceClockEnd,src,dst);
                            while(Position(k,src,dst)<end){if(Position(k,src,dst)==Boundary(oldClock,src,dst))original++;else tail++;Emit(old,a);}
                        }
                        FinishPair();
                    }
                    finally{spare?.Dispose();old?.Dispose();}
                    Stage("drain-source");
                    long drain=Stopwatch.GetTimestamp();
                    if(gpuInput!=null)
                    {
                        gpuInput.Complete();
                        inputClipStop=gpuInput.IntentionalClipStop;
                        if(!inputClipStop)dec.End("Compressed video demux");
                        inputStats=gpuInput.Result;inputConsumed=gpuInput.Frames;
                        inputCompressedPipeBytes=gpuInput.CompressedPipeBytes;inputPoolBytes=gpuInput.PoolBytes;
                        decodeWaitMs=gpuInput.WaitMs;decodeWorkerMs=gpuInput.ReadMs;
                        inputConversionSubmitMs=gpuInput.ConversionSubmitMs;inputConversionFenceMs=gpuInput.ConversionFenceMs;
                        inputMaxPtsErrorMs=gpuInput.MaxPtsErrorMs;
                        inputSharedFenceReleases=gpuInput.SharedFenceReleases;inputPeakHeld=gpuInput.PeakHeld;
                        if(batchMode&&inputSharedFenceReleases!=decoded)throw new Exception("Shared input fence release count mismatch");
                        if(inputConsumed!=decoded||sourceBytes!=0||uploadMs!=0)throw new Exception("GPU input counters mismatch");
                    }
                    else dec.End("Decode");
                    decodeDrainMs=Ms(drain);
                    if(prefetch!=null)
                    {
                        decodeWorkerMs=prefetch.WorkerReadMs;cpuQueueBytes=prefetch.PoolBytes;
                        if(prefetch.InputBytes!=sourceBytes)throw new Exception("Decoded byte counter mismatch");
                    }
                    Stage("drain-encoder");
                    drain=Stopwatch.GetTimestamp();
                    if(gpuOut!=null)
                    {
                        gpuOut.Finish(k);directStats=gpuOut.Result;gpuPoolBytes=gpuOut.PoolPixelBytes;effectiveEncoder=gpuOut.Effective;
                        directAcquireMs=gpuOut.AcquireMs;directConversionMs=gpuOut.ConversionSubmitMs;directFenceMs=gpuOut.FenceMs;
                        directSubmitMs=gpuOut.NvencSubmitMs;directFinishMs=gpuOut.FinishMs;
                        directFenceCount=gpuOut.FenceCount;directPeakUnsubmitted=gpuOut.PeakUnsubmitted;
                    }
                    else {enc!.FinishInput();enc.End("Encode");}
                    encoderDrainMs=Ms(drain);
                }
                // Include the lossless encoded-stream remux in direct-mode wall time.
                // The TS bridge carries exact presentation indices, including reordered B frames.
                if(encoderOptions.Av1)
                {
                    if(audio)throw new InvalidOperationException("AV1 worker produces video-only IVF; shared FGS owns the final mux.");
                    File.Move(ts,staged);
                }
                else if(direct)
                {
                    Stage("remux-encoded-video");
                    var m=Stopwatch.StartNew();
                    var args=new[]{"-hide_banner","-loglevel","warning","-xerror","-nostdin","-y","-i",ts,"-map","0:v:0","-c:v","copy","-r",dst.ToString(),"-fps_mode","passthrough",staged};
                    using(var remux=new Child(ff,args,Path.Combine(report,"EncodedRemux.log")))remux.End("Encoded TS remux");
                    tsMuxSeconds=m.Elapsed.TotalSeconds;
                    File.Delete(ts);
                }
                watch.Stop();double elapsed=watch.Elapsed.TotalSeconds;decimal outputSeconds=(decimal)k*dst.Den/dst.Num;
                if(k!=original+generated+snapped+cutCopies+tail)throw new Exception("Output counter mismatch.");
                if(exact?k!=expectedExactFrames:(decimal)k!=decimal.Ceiling((decimal)sourceClockEnd*src.Den*dst.Num/(src.Num*(decimal)dst.Den)))throw new Exception("Frame count mismatch.");
                if(generated==0)Console.WriteLine("WARNING: no AI-generated frames (check cut guard/source/target).");
                double muxSeconds=0;
                if(audio)
                {
                    Stage("mux-audio");
                    var muxArgs=new[]{"-hide_banner","-loglevel","warning","-nostdin","-y","-i",staged,"-ss",start,"-i",input,"-map","0:v:0","-map","1:a:0?","-c:v","copy","-c:a","aac","-b:a","320k","-t",F(outputSeconds),muxed};
                    var m=Stopwatch.StartNew();using(var mux=new Child(ff,muxArgs,Path.Combine(report,"Mux.log")))mux.End("Audio mux");muxSeconds=m.Elapsed.TotalSeconds;
                    File.Move(muxed,result);File.Delete(staged);
                }
                else File.Move(staged,result);
                using var currentProcess=Process.GetCurrentProcess();
                string[] summary={"backend="+s.BackendName,"model="+id,$"resolution={w}x{h}",$"flow={iw}x{ih}","source_rate="+src,"target_rate="+dst,"source_start="+start,"requested_duration="+duration,"output_duration_s="+F(outputSeconds),"source_frames="+decoded,"source_clock_ticks="+sourceClockEnd,"source_missing_ticks="+missingTicks,"output_frames="+k,"ai_frames="+generated,"original_frames="+original,"near_endpoint_copies="+snapped,"cut_copies="+cutCopies,"tail_copies="+tail,"scene_cuts="+cuts,"session_ms="+F(initMs),"video_wall_s="+F(elapsed),"output_fps="+F(k/Math.Max(.001,elapsed)),
                    "output_mode="+outputMode,
                    "source_clock_mode="+clockMode,"source_clock_requested="+requestedClock,"source_clock_selection="+selection,"source_cfr_proof_packets="+provenCfrPackets,
                    "source_timebase="+(manifest!=null?manifest.TbNum+"/"+manifest.TbDen:src.Den+"/"+src.Num),
                    "source_first_pts="+(provenCfrPackets>0?provenFirst:exactOrigin),"source_last_pts="+exactLast,"source_last_duration="+exactLastDuration,"source_last_delta="+exactPriorDelta,
                    "source_end_policy="+finalClock,"source_exact_expected_frames="+expectedExactFrames,
                    "direct_nv12_fence_count="+directFenceCount,
                    "direct_peak_unsubmitted="+directPeakUnsubmitted,
                    "gpu_input_shared_fence_releases="+inputSharedFenceReleases,
                    "gpu_input_peak_held="+inputPeakHeld,
                    "ai_infer_and_synthesis_mean_ms="+(generated==0?"N/A":F(gpuMs/generated)),
                    "ai_timing_includes_gpu_fence="+(!direct?"yes":"no; direct_nv12_fence_total_ms includes GPU completion"),
                    "inference_total_ms="+F(inferMs),"pair_mask_submit_total_ms="+F(maskMs),"field_upload_submit_total_ms="+F(uploadFieldMs),
                    "synthesis_submit_total_ms="+F(synthSubmitMs),"p01_synthesis_fence_total_ms="+F(legacyFenceMs),
                    "analysis_and_submit_total_ms="+F(analysisMs),"decoder_consumer_wait_total_ms="+F(decodeWaitMs),
                    "decoder_worker_read_total_ms="+F(decodeWorkerMs),"source_texture_upload_total_ms="+F(uploadMs),
                    "decoder_process_drain_ms="+F(decodeDrainMs),"encoder_drain_ms="+F(encoderDrainMs),
                    "gpu_readback_total_ms="+F(readMs),"encoder_pipe_write_total_ms="+F(writeMs),
                    "fullres_decoded_bgra_bytes="+sourceBytes,"fullres_source_upload_bytes="+sourceBytes,
                    "fullres_synthesis_readback_bytes="+readbackBytes,"fullres_encoder_cpu_pipe_bytes="+pipeBytes,
                    "analysis_tensor_readback_payload_bytes="+(decoded*3L*iw*ih*2),
                    "flow_mask_upload_payload_bytes="+(generated*5L*iw*ih*2),
                    "direct_nvenc_setup_and_decode_launch_ms="+F(directInitMs),"direct_slot_acquire_total_ms="+F(directAcquireMs),
                    "direct_nv12_conversion_submit_total_ms="+F(directConversionMs),"direct_nv12_fence_total_ms="+F(directFenceMs),
                    "direct_nvenc_submit_total_ms="+F(directSubmitMs),"direct_nvenc_finish_ms="+F(directFinishMs),
                    "direct_nvenc_worker_wait_ms="+F(directStats.WorkerWaitMs),"direct_nvenc_worker_write_ms="+F(directStats.WorkerWriteMs),
                    "direct_nvenc_completed_frames="+directStats.Frames,"direct_nvenc_peak_pending="+directStats.MaxPending,
                    "direct_hevc_bitstream_bytes="+directStats.BitstreamBytes,"direct_ts_bytes="+directStats.TsBytes,
                    "direct_encoder_pool_nominal_bytes="+gpuPoolBytes,"direct_decode_pool_bytes="+cpuQueueBytes,
                    "gpu_input_backend="+(hardwareInput?"NVDEC D3D11 interop":"disabled"),
                    "gpu_input_init_ms="+F(inputInitMs),"gpu_input_consumed_frames="+inputConsumed,
                    "gpu_input_native_packets="+inputStats.Packets,"gpu_input_native_compressed_bytes="+inputStats.CompressedBytes,
                    "gpu_input_compressed_pipe_bytes="+inputCompressedPipeBytes,"gpu_input_decoded_pictures="+inputStats.DecodedPictures,
                    "gpu_input_displayed_frames_including_prefetch="+inputStats.DisplayedFrames,"gpu_input_plane_gpu_copy_bytes="+inputStats.PlaneCopyBytes,
                    "gpu_input_pool_nominal_bytes="+inputPoolBytes,"gpu_input_peak_ready="+inputStats.PeakReady,
                    "gpu_input_parser_push_total_ms="+F(inputStats.PushMs),"gpu_input_map_frame_total_ms="+F(inputStats.MapMs),
                    "gpu_input_copy_interop_total_ms="+F(inputStats.CopyMs),"gpu_input_producer_wait_total_ms="+F(inputStats.ProducerWaitMs),
                    "gpu_input_color_conversion_submit_total_ms="+F(inputConversionSubmitMs),"gpu_input_color_conversion_fence_total_ms="+F(inputConversionFenceMs),
                    "gpu_input_max_source_pts_error_ms="+F(inputMaxPtsErrorMs),"gpu_input_intentional_clip_stop="+inputClipStop,
                    "direct_ts_remux_s="+F(tsMuxSeconds),"audio_mux_s="+F(muxSeconds),
                    "process_peak_working_set_bytes="+currentProcess.PeakWorkingSet64,
                    "process_private_bytes_at_end="+currentProcess.PrivateMemorySize64,
                    "encoder="+encoderOptions.Name+"_nvenc "+(encoderOptions.TenBit?"10-bit P010":"8-bit NV12")+" VBR/CQ, RIFE "+synthesisTexture+" internal",
                    "synthesis_texture="+synthesisTexture,
                    "signal_config="+signalConfig,"encoder_config="+encoderConfig,"encoder_bframes_effective="+effectiveEncoder.BFrames,"encoder_bref_effective="+effectiveEncoder.BRef,"encoder_lookahead_effective="+effectiveEncoder.Lookahead,"encoder_pool_slots="+effectiveEncoder.Slots,
                    "audio="+(audio?"first stream AAC if present":"disabled"),
                    "timings_note=Main-thread substeps nested where specified; decoder/NVENC worker times overlap wall time; byte counts are logical payload, not PCIe bus counters."};
                File.WriteAllLines(Path.Combine(report,"Metrics.txt"),summary);foreach(var l in summary)Console.WriteLine(l);Console.WriteLine("Output: "+result);
            }
            finally{if(File.Exists(staged))File.Delete(staged);if(File.Exists(muxed))File.Delete(muxed);if(File.Exists(ts))File.Delete(ts);}
        }
        finally{trt?.Dispose();}
    }
    sealed unsafe class Image:IDisposable
    {
        public ID3D11Texture2D Texture {get;}
        public ID3D11ShaderResourceView View {get;}
        public ID3D11RenderTargetView? Target {get;}
        public Image(GpuDevice gpu,int w,int h,byte[]? bgra,bool highPrecision=false)
        {
            if(highPrecision&&bgra!=null)throw new InvalidOperationException("High-depth GPU surfaces do not accept BGRA8 host uploads.");
            var format=highPrecision?Format.R16G16B16A16_UNorm:Format.B8G8R8A8_UNorm;
            var d=new Texture2DDescription(format,(uint)w,(uint)h,1,1,bgra==null?BindFlags.ShaderResource|BindFlags.RenderTarget:BindFlags.ShaderResource);
            if(bgra!=null){fixed(byte* p=bgra)Texture=gpu.Device.CreateTexture2D(in d,new SubresourceData((nint)p,(uint)(w*4),0));}
            else Texture=gpu.Device.CreateTexture2D(in d);
            View=gpu.Device.CreateShaderResourceView(Texture);if(bgra==null)Target=gpu.Device.CreateRenderTargetView(Texture);
        }
        public void Update(GpuDevice gpu,int w,int h,byte[] bgra)
        {
            fixed(byte* p=bgra)
            using(gpu.UseContext())
                gpu.Context.UpdateSubresource(Texture,0,null,(nint)p,(uint)(w*4),0);
        }
        public void Dispose(){Target?.Dispose();View.Dispose();Texture.Dispose();}
    }
}
