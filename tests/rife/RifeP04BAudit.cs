// P04-B production contract and local real-GPU acceptance; never shipped in main EXEs.
using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using System.Linq.Expressions;
using System.Threading;
using System.Globalization;

public static class RifeP04BAudit
{
    const BindingFlags S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static Assembly asm;
    static string logPath;
    static readonly object gate=new object();
    static Type T(string n){return asm.GetType("FilmGrainStudioPreview."+n,true);}
    static object New(string n){return Activator.CreateInstance(T(n),true);}
    static object Read(object o,string n){
        var p=o.GetType().GetProperty(n,I);if(p!=null)return p.GetValue(o,null);
        return o.GetType().GetField(n,I).GetValue(o);
    }
    static void Set(object o,string n,object value){
        var p=o.GetType().GetProperty(n,I);if(p!=null)p.SetValue(o,value,null);
        else o.GetType().GetField(n,I).SetValue(o,value);
    }
    static object Call(string type,string method,params object[] args){return T(type).GetMethod(method,S).Invoke(null,args);}
    static object Invoke(object o,string method,params object[] args){return o.GetType().GetMethod(method,I).Invoke(o,args);}
    static void Must(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    static void Log(string s){
        lock(gate){Console.WriteLine(s);if(!string.IsNullOrEmpty(logPath))File.AppendAllText(logPath,s+Environment.NewLine,new System.Text.UTF8Encoding(false));}
    }
    static Delegate Handler(EventInfo evt,Action<object> callback){
        var pars=evt.EventHandlerType.GetMethod("Invoke").GetParameters();
        var p=new ParameterExpression[pars.Length];
        for(int i=0;i<p.Length;i++)p[i]=Expression.Parameter(pars[i].ParameterType);
        return Expression.Lambda(evt.EventHandlerType,Expression.Invoke(Expression.Constant(callback),Expression.Convert(p[p.Length-1],typeof(object))),p).Compile();
    }
    static object Wait(object core,object[] args,int seconds,int cancelMs=0){
        using(var done=new ManualResetEvent(false)){
            object result=null;var evt=core.GetType().GetEvent("Completed",I);
            var handler=Handler(evt,delegate(object v){result=v;done.Set();});evt.AddEventHandler(core,handler);
            try{
                Invoke(core,"Start",args);
                if(cancelMs>0&&!done.WaitOne(cancelMs))Invoke(core,"Cancel");
                if(!done.WaitOne(TimeSpan.FromSeconds(seconds))){
                    Invoke(core,"Cancel");
                    done.WaitOne(TimeSpan.FromSeconds(30));
                    throw new TimeoutException("Core exceeded acceptance timeout.");
                }
                return result;
            }finally{evt.RemoveEventHandler(core,handler);}
        }
    }
    static Dictionary<string,string> State(){
        return new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
            {"FG_MODE","HEVC"},{"FG_SVP_INTERPOLATE","1"},{"FG_INTERPOLATION_ENGINE","RIFE"},
            {"FG_SPEED","STANDARD"},{"FG_NVENC_RATE_CONTROL","CQ"},{"FG_NVENC_CQ","22"},{"FG_BITRATE","12000"},
            {"FG_GRAIN_ENABLED","0"},{"FG_CONTAINER","MKV"},{"FG_INTERPOLATION_TARGET_FPS","60"},
            {"FG_AUDIO_MODE","FGS"},{"FG_AUDIO_BITRATE","256"},{"FG_ENCODE_PREVIEW","0"},
            {"FG_HEVC_SPATIAL_AQ","8"},{"FG_HEVC_TEMPORAL_AQ","0"},{"FG_HEVC_MULTIPASS","FGS"},
            {"FG_HEVC_BFRAMES","FGS"},{"FG_HEVC_LOOKAHEAD","FGS"},{"FG_HIGH_MOTION","0"}
        };
    }
    static string Admit(object media,Dictionary<string,string> state,object caps,bool copy=false){
        return (string)Call("RifeHevcCore","Admission",media,state,caps,copy);
    }
    static string Value(List<string> args,string key){int at=args.IndexOf(key);return at<0?"":args[at+1];}
    public static void Contract(string exe,string root){
        asm=Assembly.LoadFrom(exe);logPath=null;
        Must((int)Call("NvencInterpolationCore","StoredIndex",5)==6&&(int)Call("NvencInterpolationCore","DisplayIndex",6)==5,"RIFE editor index");
        Must((string)Call("NvencInterpolationCore","Engine",6)=="RIFE","RIFE shared selection");
        Must((string)Call("RifeHevcCore","TensorRtDirectory",root,new Dictionary<string,string>())==Path.GetFullPath(Path.Combine(root,"_RifeWorker","TensorRT")),"portable external runtime path");
        object startup=Call("NativeStartupCore","Parse",new string[]{"--interpolation=rife"},root);
        Must((bool)Read(startup,"RifeInterpolation")&&!(bool)Read(startup,"EchoInterpolation"),"RIFE CLI startup selection");
        string main=Path.Combine(root,"Stable","ffmpeg.exe"),special=Path.Combine(root,"Master &=() 中文","ffmpeg.exe");
        Must((string)Call("FgsConfig","ResolveSpecialFfmpeg",main,"1",special)==Path.GetFullPath(main),"captured main selection");
        Must((string)Call("FgsConfig","ResolveSpecialFfmpeg",main,"0",special)==Path.GetFullPath(special),"captured special selection");
        bool missing=false;
        try{Call("FgsConfig","ResolveSpecialFfmpeg",main,"0","");}catch(TargetInvocationException ex){missing=ex.InnerException is InvalidDataException;}
        Must(missing,"empty special selection never falls back to Stable");
        Must((string)Call("FgsConfig","SpecialGraphReason",new List<string>{"-c:v","hevc_nvenc"},false,false)=="","ordinary graph remains Stable");
        Must(((string)Call("FgsConfig","SpecialGraphReason",new List<string>{"-init_hw_device","vulkan=vk:0,disable_host_image_copy=1"},false,false)).Contains("disable_host_image_copy"),"direct interop uses special");
        Must(((string)Call("FgsConfig","SpecialGraphReason",new List<string>{"-filter_complex","[a][b]overlay_vulkan=x=0:y=0[vout]"},false,false)).Contains("overlay_vulkan"),"overlay clock patch route");
        Must(((string)Call("FgsConfig","SpecialGraphReason",new List<string>(),true,false)).Contains("disable_host_image_copy"),"late HDR/FRUC graph uses special before preparation");
        var state=State();object media=New("MediaProbeInfo"),caps=New("HardwareCapabilitySnapshot");
        Set(media,"HasVideo",true);Set(media,"Width",1920);Set(media,"Height",1080);Set(media,"VideoCodec","h264");
        Set(media,"FieldOrder","progressive");Set(media,"PixelFormat","yuv420p");Set(media,"AvgFrameRate","24/1");
        object[] rateArgs={media,"60",null,""};
        Must((bool)Call("RifeHevcCore","TryTargetRate",rateArgs),"RIFE progressive target");
        rateArgs=new object[]{media,"24",null,""};
        Must(!(bool)Call("RifeHevcCore","TryTargetRate",rateArgs),"RIFE same-rate target");
        Set(media,"FieldOrder","tt");
        rateArgs=new object[]{media,"2x",null,""};
        Must(!(bool)Call("RifeHevcCore","TryTargetRate",rateArgs)&&((string)rateArgs[3]).Contains("field-rate"),"RIFE bob target must exceed field rate");
        rateArgs=new object[]{media,"60000/1001",null,""};
        Must((bool)Call("RifeHevcCore","TryTargetRate",rateArgs),"RIFE rational target above field rate");
        rateArgs=new object[]{media,"241",null,""};
        Must(!(bool)Call("RifeHevcCore","TryTargetRate",rateArgs),"RIFE target above worker limit");
        Set(media,"FieldOrder","progressive");
        Set(media,"ColorRange","tv");Set(media,"ColorSpace","bt709");Set(media,"ColorTransfer","bt709");Set(media,"ColorPrimaries","bt709");
        Set(caps,"Ready",true);Set(caps,"HevcAvailable",true);
        // Exercise the shared encoder-option resolver without enabling the
        // legacy prototype route for options it cannot yet honor.
        foreach(string key in new[]{"HevcMultipassFullres","HevcMultipassQres","HevcLookahead","HevcSpatialAq","HevcTemporalAq","HevcBFrames","HevcBReference","HevcAdaptiveB","HevcSceneCut"})Set(caps,key,true);
        var controls=new Dictionary<string,string>(state);
        controls["FG_SPEED"]="FAST";controls["FG_NVENC_RATE_CONTROL"]="VBR";controls["FG_HEVC_MULTIPASS"]="FGS";
        controls["FG_HEVC_BFRAMES"]="FGS";controls["FG_HEVC_LOOKAHEAD"]="FGS";controls["FG_HEVC_SPATIAL_AQ"]="8";
        controls["FG_HEVC_TEMPORAL_AQ"]="1";
        var opts=(List<string>)Call("NativeHevcCore","BuildRifeEncoderOptions",controls,caps,12000L);
        Must(Value(opts,"-preset")=="p5"&&Value(opts,"-rc")=="vbr"&&Value(opts,"-b:v")=="12000k"&&Value(opts,"-maxrate:v")=="36000k"&&Value(opts,"-bufsize:v")=="72000k","FAST VBR defaults");
        Must(Value(opts,"-multipass")=="qres"&&Value(opts,"-rc-lookahead")=="16"&&Value(opts,"-bf")=="4"&&Value(opts,"-b_ref_mode")=="middle"&&Value(opts,"-aq-strength")=="8"&&Value(opts,"-temporal-aq")=="1","FAST advanced defaults");
        controls["FG_SPEED"]="STANDARD";controls["FG_NVENC_RATE_CONTROL"]="CQ";controls["FG_NVENC_CQ"]="22.5";
        controls["FG_NVENC_CQ_LIMIT_ENABLED"]="TRUE";controls["FG_NVENC_CQ_MAXRATE"]="30";
        opts=(List<string>)Call("NativeHevcCore","BuildRifeEncoderOptions",controls,caps,0L);
        Must(Value(opts,"-preset")=="p7"&&Value(opts,"-rc")=="vbr"&&Value(opts,"-cq")=="22.5"&&Value(opts,"-b:v")=="0"&&Value(opts,"-maxrate")=="30M"&&Value(opts,"-bufsize")=="60M","STD CQ rate control");
        Must(Value(opts,"-multipass")=="fullres"&&Value(opts,"-rc-lookahead")=="27","STD defaults");
        string encoded=(string)Call("NativeHevcCore","SerializeRifeEncoderOptions",opts,"HEVC");
        Must(encoded=="3,7,0,30000000,0,5760,4,2,27,8,1,2,1,1,0,1,1","CQ native ABI and effective VBV semantics: "+encoded);
        controls["FG_HIGH_MOTION"]="1";controls["FG_HEVC_MULTIPASS"]="DISABLED";controls["FG_HEVC_LOOKAHEAD"]="0";controls["FG_HEVC_BFRAMES"]="0";
        opts=(List<string>)Call("NativeHevcCore","BuildRifeEncoderOptions",controls,caps,0L);
        Must(Value(opts,"-multipass")=="disabled"&&Value(opts,"-rc-lookahead")=="0"&&Value(opts,"-bf")=="0"&&!opts.Contains("-b_ref_mode")&&!opts.Contains("-b_adapt")&&!opts.Contains("-no-scenecut"),"Explicit encoder overrides");
        controls["FG_HEVC_LOOKAHEAD"]="32";Set(caps,"HevcLookahead",false);
        bool unsupported=false;try{Call("NativeHevcCore","BuildRifeEncoderOptions",controls,caps,0L);}catch(TargetInvocationException e){unsupported=e.InnerException is InvalidOperationException;}
        Must(unsupported,"Unsupported explicit lookahead accepted");Set(caps,"HevcLookahead",true);
        Must((bool)Call("RifeHevcCore","Selected",state),"RIFE selection missing");
        Must(Admit(media,state,caps)=="","valid route rejected: "+Admit(media,state,caps));
        Must(Admit(media,state,caps,true)!="","stream-copy admitted");
        foreach(var item in new Dictionary<string,string>{{"FG_MODE","AV1"},{"FG_RIFE_OUTPUT_MODE","GpuInputBatch"},{"FG_RIFE_BACKEND","DirectML"},
            {"FG_NVENC_RATE_CONTROL","CQP"},{"FG_SPEED","RIFE_P4"},{"FG_NVENC_CQ","52"},{"FG_GRAIN_ENABLED","1"},{"FG_COLOR_ENABLED","1"},
            {"FG_ENCODE_PREVIEW","1"},{"FG_SUBTITLE","1"},{"FG_FILM_BORDER_MODE","CLASSIC"},{"FG_LUT_PATH","a.cube"},{"FG_HEVC_BFRAMES","5"}}){
            var test=new Dictionary<string,string>(state);test[item.Key]=item.Value;
            Must(Admit(media,test,caps)!="","unsupported state admitted: "+item.Key);
        }
        Set(media,"ColorTransfer","smpte2084");Must(Admit(media,state,caps)!="","invalid 8-bit HDR admitted");
        Set(media,"PixelFormat","yuv420p10le");Set(media,"VideoCodec","hevc");Set(media,"ColorSpace","bt2020nc");Set(media,"ColorPrimaries","bt2020");
        state["FG_HDR_POLICY"]="PRESERVE";Must(Admit(media,state,caps)=="","PQ preserve rejected: "+Admit(media,state,caps));
        object pq=Call("RifeSignalCore","Resolve",media);
        Must(((string)Invoke(pq,"Config",new object[]{null})).StartsWith("9,9,16,0,"),"PQ TV signal config");
        Set(media,"ColorRange","pc");Set(media,"ColorTransfer","arib-std-b67");
        Must(Admit(media,state,caps)=="","HLG preserve rejected");
        object hlg=Call("RifeSignalCore","Resolve",media);
        Must(((string)Invoke(hlg,"Config",new object[]{null})).StartsWith("9,9,18,1,"),"HLG PC signal config");
        state["FG_HDR_POLICY"]="AUTO";Must(Admit(media,state,caps)=="","RIFE AUTO must preserve 10-bit HDR");
        state["FG_HDR_POLICY"]="SDR";Must(Admit(media,state,caps).Contains("tone-map"),"HDR-to-SDR silently bypassed");
        state.Remove("FG_HDR_POLICY");Set(media,"ColorRange","tv");Set(media,"ColorTransfer","bt709");Set(media,"ColorPrimaries","bt709");
        Set(media,"FieldOrder","tt");Must(Admit(media,state,caps)!="","interlaced admitted");Set(media,"FieldOrder","progressive");
        Set(media,"ColorSpace","smpte170m");Must(Admit(media,state,caps)=="","BT.601 rejected");
        Must(((string)Invoke(Call("RifeSignalCore","Resolve",media),"Config",new object[]{null})).StartsWith("6,1,1,0,"),"BT.601 matrix must not be mislabeled");
        Set(media,"ColorSpace","bt2020c");Must(Admit(media,state,caps)!="","constant luminance matrix admitted as NCL");Set(media,"ColorSpace","bt709");
        Must(Admit(media,state,caps)=="","valid 10-bit input rejected");Set(media,"PixelFormat","yuv420p");Set(media,"VideoCodec","h264");
        Set(media,"ColorSpace","unknown");Set(media,"ColorTransfer","unknown");Set(media,"ColorPrimaries","unknown");Set(media,"ColorRange","unknown");
        Must(((string)Invoke(Call("RifeSignalCore","Resolve",media),"Config",new object[]{null})).StartsWith("1,1,1,0,"),"SDR missing tags default individually");
        Set(media,"ColorSpace","bt709");Set(media,"ColorTransfer","bt709");Set(media,"ColorPrimaries","bt709");Set(media,"ColorRange","tv");
        // Shared graph insertion is verified separately from the native worker
        // direct admission. It establishes a single RIFE bridge before effects.
        var graphState=new Dictionary<string,string>(state);
        graphState["FG_COLOR_ENABLED"]="1";
        Must((bool)Call("RifeFilteredCore","Required",media,graphState),"filtered RIFE selection");
        Must((string)Call("RifeFilteredCore","Admission",media,graphState,caps,false)=="","filtered graph admitted");
        string sourceFile=@"C:\fixture.mkv";
        var argsGraph=new List<string>{"-i",sourceFile,"-filter_complex","[0:v:0]format=p010le[vout]","-map","[vout]","-c:v","hevc_nvenc","-pix_fmt","p010le","-r","24","out.mkv"};
        object[] prefixArgs={media,graphState,"60/1","ffmpeg.exe",null,false};
        string prefix=(string)Call("RifeFilteredCore","InputPrefix",prefixArgs);
        Must(prefix.Contains("scale_cuda=format=nv12")&&prefix.EndsWith("hwupload,rife_gpu=fps=60/1")&&!(bool)prefixArgs[5],"GPU source prefix");
        object[] graphArgs={argsGraph,sourceFile,prefix,(string)prefixArgs[4],"60/1","HEVC",false};
        var cmd=(List<string>)Call("RifeFilteredCore","SpliceGraph",graphArgs);
        string g=Value(cmd,"-filter_complex");
        Must(g.Contains("rife_gpu=fps=60/1,hwupload=derive_device=cuda,scale_cuda=format=p010le")&&!g.Contains("hwdownload")&&!cmd.Contains("-pix_fmt")&&!cmd.Contains("-r")&&Value(cmd,"-enc_time_base:v")=="1/60","direct filtered encode boundary");
        argsGraph[argsGraph.IndexOf("-filter_complex")+1]="[0:v:0]format=nv12,hwupload,libplacebo=w=1280:h=720,hwupload=derive_device=cuda[vout]";
        cmd=(List<string>)Call("RifeFilteredCore","SpliceGraph",graphArgs);
        Must(!Value(cmd,"-filter_complex").Contains("hwdownload")&&!(bool)graphArgs[6],"preserve existing Vulkan tail");
        argsGraph[argsGraph.IndexOf("-filter_complex")+1]="[0:v:0]format=p010le,hwupload,libplacebo=w=1280:h=720,hwupload=derive_device=cuda[vout]";
        cmd=(List<string>)Call("RifeFilteredCore","SpliceGraph",graphArgs);
        Must(!Value(cmd,"-filter_complex").Contains("hwdownload")&&Value(cmd,"-filter_complex").Contains("hwupload=derive_device=cuda,scale_cuda=format=p010le,hwupload,libplacebo"),"GPU tail depth conversion");
        argsGraph[argsGraph.IndexOf("-filter_complex")+1]="[0:v:0]format=p010le,lut3d=file='test.cube'[vout]";
        cmd=(List<string>)Call("RifeFilteredCore","SpliceGraph",graphArgs);
        Must(Value(cmd,"-filter_complex").Contains("rife_gpu=fps=60/1[fgsrife0];[fgsrife0]hwdownload,format=nv12,format=p010le,lut3d=")&&(bool)graphArgs[6],"explicit original CPU filter boundary");
        Set(media,"PixelFormat","yuv420p10le");Set(media,"ColorSpace","bt2020nc");Set(media,"ColorTransfer","smpte2084");Set(media,"ColorPrimaries","bt2020");Set(media,"FieldOrder","tt");
        graphState["FG_HDR_POLICY"]="SDR";graphState["FG_DEINT_METHOD"]="BWDIF_CUDA";graphState["FG_DEINTERLACE"]="AUTO";graphState["FG_TONEMAP_ALGO"]="hable";
        prefix=(string)Call("RifeFilteredCore","InputPrefix",prefixArgs);
        Must(prefix.IndexOf("bwdif_cuda=")<prefix.IndexOf("libplacebo=tonemapping=hable")&&prefix.IndexOf("libplacebo=tonemapping=hable")<prefix.IndexOf("rife_gpu=")&&!prefix.Contains("hwdownload"),"GPU bob -> existing tone map -> RIFE");
        Set(media,"PixelFormat","yuv420p");Set(media,"ColorSpace","bt709");Set(media,"ColorTransfer","bt709");Set(media,"ColorPrimaries","bt709");Set(media,"FieldOrder","progressive");
        string trace="";
        foreach(var pair in new Dictionary<string,int>{{"display_primaries_x[0]",8500},{"display_primaries_y[0]",39850},{"display_primaries_x[1]",6550},{"display_primaries_y[1]",2300},
            {"display_primaries_x[2]",35400},{"display_primaries_y[2]",14600},{"white_point_x",15635},{"white_point_y",16450},
            {"max_display_mastering_luminance",10000000},{"min_display_mastering_luminance",50},{"max_content_light_level",1000},{"max_pic_average_light_level",400}})
            trace+="[trace_headers @ 0]  1  "+pair.Key+"  0000 = "+pair.Value+"\n";
        var metadata=Call("RifeHdrMetadata","Read",trace,false);
        Must((string)Invoke(pq,"Config",metadata)=="9,9,16,0,1,1,8500,39850,6550,2300,35400,14600,15635,16450,10000000,50,1000,400","HEVC metadata exact native units");
        string hevcMeta=(string)Invoke(metadata,"HevcFilterConfig");
        Must(hevcMeta=="1/1/8500/39850/6550/2300/35400/14600/15635/16450/10000000/50/1000/400","exact HEVC graph side-data units");
        var hdrCmd=new List<string>{"-filter_complex","[0:v]rife_gpu,libplacebo[vout]"};
        Call("RifeFilteredCore","AttachFinalHdrMetadata",hdrCmd,metadata,false,false);
        Must(hdrCmd[1].EndsWith(",fgs_hdr_static=values="+hevcMeta+"[vout]"),"final HDR metadata after tail");
        var avHdrCmd=new List<string>{"-filter_complex","[0:v]rife_gpu,libplacebo[vout]"};
        Call("RifeFilteredCore","AttachFinalHdrMetadata",avHdrCmd,metadata,true,false);
        Must(avHdrCmd[1].EndsWith(",sidedata=mode=delete:type=MASTERING_DISPLAY_METADATA,sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL[vout]"),"AV1 static metadata only via bitstream writer");
        string avmeta=(string)Invoke(metadata,"Av1Config");
        Must(avmeta.StartsWith("1000,400,46399,19137,")&&avmeta.EndsWith(",256000,82"),"AV1 HDR unit/order conversion: "+avmeta);
        Invoke(metadata,"Verify",trace,false);
        var empty=Call("RifeHdrMetadata","Read","",false);
        Must((string)Invoke(empty,"Av1Config")=="-,-,-,-,-,-,-,-,-,-,-,-","absent HDR metadata invented");
        string container="{\"streams\":[{\"side_data_list\":[{\"side_data_type\":\"Content light level metadata\",\"max_content\":1000,\"max_average\":400}]}]}";
        Invoke(empty,"MergeContainer",container);
        Must((string)Invoke(empty,"Av1Config")=="1000,400,-,-,-,-,-,-,-,-,-,-","container-only static metadata not retained");
        Invoke(metadata,"MergeContainer",container);
        bool conflict=false;
        try{Invoke(metadata,"MergeContainer",container.Replace("1000","1001"));}catch(TargetInvocationException e){conflict=e.InnerException is InvalidDataException;}
        Must(conflict,"container and bitstream metadata conflict ignored");
        bool incomplete=false;
        try{Call("RifeHdrMetadata","Read","[trace_headers @ 0]  1  max_content_light_level  0000 = 1000\n",false);}catch(TargetInvocationException e){incomplete=e.InnerException is InvalidDataException;}
        Must(incomplete,"partial metadata group admitted");
        var h264=new Dictionary<string,string>(state);h264["FG_MODE"]="H264";
        Set(caps,"H264Available",true);Set(caps,"H264SpatialAq",true);
        Must(Admit(media,h264,caps)=="","H264 admission: "+Admit(media,h264,caps));
        opts=(List<string>)Call("NativeHevcCore","BuildRifeEncoderOptions",h264,caps,0L);
        Must(((string)Call("NativeHevcCore","SerializeRifeEncoderOptions",opts,"H264")).EndsWith(",2,1"),"H264 native ABI");
        var av1=new Dictionary<string,string>(state);av1["FG_MODE"]="AV1";av1["FG_NVENC_CQ"]="63";
        Set(caps,"Av1Available",true);Set(caps,"Av1SpatialAq",true);
        Must(Admit(media,av1,caps)=="","AV1 admission: "+Admit(media,av1,caps));
        opts=(List<string>)Call("NativeHevcCore","BuildRifeEncoderOptions",av1,caps,0L);
        Must(((string)Call("NativeHevcCore","SerializeRifeEncoderOptions",opts,"AV1")).EndsWith(",3,1"),"AV1 native ABI");
        av1["FG_SPEED"]="UHQ";Must(Admit(media,av1,caps)!="","Unavailable AV1 UHQ admitted");
        Set(caps,"Av1UhqAvailable",true);
        Must(Admit(media,av1,caps)=="","AV1 UHQ admission: "+Admit(media,av1,caps));
        opts=(List<string>)Call("NativeHevcCore","BuildRifeEncoderOptions",av1,caps,0L);
        encoded=(string)Call("NativeHevcCore","SerializeRifeEncoderOptions",opts,"AV1");
        Must(encoded.StartsWith("3,4,")&&encoded.EndsWith(",3,5")&&encoded.Contains(",4294967295,4294967295,4294967295,"),"AV1 UHQ driver defaults: "+encoded);
        Set(caps,"Av1Available",false);Must(Admit(media,av1,caps)!="","Unavailable AV1 admitted");
        Set(caps,"HevcAvailable",false);Must(Admit(media,state,caps)!="","unavailable hardware admitted");Set(caps,"HevcAvailable",true);
        string coded=@"C:\Tester & ( ) ^ % ! -=\coded.mkv",source=@"C:\Tester & ( ) ^ % ! -=\source.mkv";
        var mkv=(List<string>)Call("RifeHevcCore","BuildMux",coded,source,@"C:\out.mkv",state,media);
        Must(Value(mkv,"-c:v")=="copy"&&mkv.Contains("1:a?")&&mkv.Contains("1:s?")&&mkv.Contains("1:t?")&&Value(mkv,"-map_metadata")=="1"&&Value(mkv,"-map_chapters")=="1"&&mkv.Contains(coded)&&mkv.Contains(source),"MKV stream-copy map");
        Must(!mkv.Contains("-vf")&&!mkv.Contains("-filter_complex")&&!mkv.Contains("-shortest"),"mux altered video/length");
        state["FG_CONTAINER"]="MP4";state["FG_MP4_FASTSTART"]="1";
        var mp4=(List<string>)Call("RifeHevcCore","BuildMux",coded,source,@"C:\out.mp4",state,media);
        Must(Value(mp4,"-c:v")=="copy"&&Value(mp4,"-tag:v")=="hvc1"&&Value(mp4,"-c:a")=="aac"&&mp4.Contains("+faststart")&&!mp4.Contains("1:s?"),"MP4 policy");
        string work=Path.Combine(root,"contract-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(work);
        try{
            string ivf=Path.Combine(work,"clock.ivf");
            WriteIvf(ivf,new long[]{0,2,1,3});
            object[] clockArgs={ivf,4L,60000,1001,CancellationToken.None,null};
            var clock=Call("WorkshopTaskTable","ReadRifeIvfClock",clockArgs);
            Must(((IList<long>)Read(clock,"Pts"))[1]==1&&((List<long>)clockArgs[5])[1]==2&&(long)Read(clock,"End")==4,"IVF reordered presentation clock");
            WriteIvf(ivf,new long[]{0,2,2,3});
            bool duplicate=false;try{Call("WorkshopTaskTable","ReadRifeIvfClock",clockArgs);}catch(TargetInvocationException e){duplicate=e.InnerException is InvalidDataException;}
            Must(duplicate,"IVF duplicate presentation index accepted");
            string fake=Path.Combine(work,"coded.mkv");File.WriteAllText(fake,"contract only");
            var lines=new[]{"backend=TensorRT on test GPU","model=rife-v4.6","output_mode=GpuInput","gpu_input_backend=NVDEC D3D11 interop","output_frames=10","direct_nvenc_completed_frames=10",
                "fullres_decoded_bgra_bytes=0","fullres_source_upload_bytes=0","fullres_synthesis_readback_bytes=0","fullres_encoder_cpu_pipe_bytes=0","gpu_input_shared_fence_releases=0"};
            string metrics=Path.Combine(work,"Metrics.txt");File.WriteAllLines(metrics,lines);
            Call("RifeHevcCore","ValidateMetrics",work,fake);
            Must((long)Call("RifeHevcCore","OutputFrameCount",work)==10,"frame metric parsing");
            File.AppendAllText(metrics,"synthesis_texture=R16G16B16A16_UNorm"+Environment.NewLine);
            Call("RifeHevcCore","ValidatePrecisionMetrics",work,true);
            bool precisionRejected=false;try{Call("RifeHevcCore","ValidatePrecisionMetrics",work,false);}catch(TargetInvocationException e){precisionRejected=e.InnerException is InvalidDataException;}
            Must(precisionRejected,"incorrect synthesis texture admitted");
            File.WriteAllLines(metrics,lines);
            precisionRejected=false;try{Call("RifeHevcCore","ValidatePrecisionMetrics",work,true);}catch(TargetInvocationException e){precisionRejected=e.InnerException is InvalidDataException;}
            Must(precisionRejected,"missing synthesis texture admitted");
            File.AppendAllText(metrics,"synthesis_texture=B8G8R8A8_UNorm"+Environment.NewLine);
            Call("RifeHevcCore","ValidatePrecisionMetrics",work,false);
            lines[8]="fullres_synthesis_readback_bytes=1";File.WriteAllLines(metrics,lines);
            bool rejected=false;try{Call("RifeHevcCore","ValidateMetrics",work,fake);}catch(TargetInvocationException e){rejected=e.InnerException is InvalidDataException;}
            Must(rejected,"host transfer metrics admitted");
            // Exercise the public shared preparation entry before any GPU tool launches.
            File.WriteAllText(Path.Combine(work,"FilmGrain_Config.ini"),"FFMPEG_DIR="+work+"\n");
            string probe=Path.Combine(work,"ffprobe.exe");File.WriteAllText(probe,"contract");
            Set(media,"Identity",Call("MediaProbeIdentity","Capture",fake,probe));
            state=State();state["FG_RIFE_OUTPUT_MODE"]="GpuInputBatch";
            object[] args={work,fake,media,state,caps,false,null,""};
            Must(!(bool)Call("NativeExecutionPreparationCore","TryPrepare",args)&&args[6]==null&&((string)args[7]).Contains("GpuInput"),"shared entry bypass/fallback");
        }finally{Directory.Delete(work,true);}
        Log("PASS P04-B admission, shared entry, MKV/MP4 mapping and residency metrics contracts");
    }
    static void WriteIvf(string path,long[] pts)
    {
        using(var writer=new BinaryWriter(File.Create(path))){
            writer.Write(0x46494b44u);writer.Write((ushort)0);writer.Write((ushort)32);writer.Write(0x31305641u);
            writer.Write((ushort)1920);writer.Write((ushort)1080);writer.Write(60000u);writer.Write(1001u);writer.Write((uint)pts.Length);writer.Write(0u);
            foreach(long i in pts){writer.Write(1u);writer.Write((ulong)i);writer.Write((byte)0);}
        }
    }
    public static string Run(string exe,string root,string input,string ffmpeg,string runtime,string trt,string target,string quality,string container,int cancelMs){
        asm=Assembly.LoadFrom(exe);root=Path.GetFullPath(root);Directory.CreateDirectory(root);
        logPath=Path.Combine(root,"Task.log");
        string probePath=Path.Combine(Path.GetDirectoryName(ffmpeg),"ffprobe.exe");
        string ini=Path.Combine(root,"FilmGrain_Config.ini");
        Must(!File.Exists(ini),"Use an isolated fresh root");
        File.WriteAllText(ini,"FFMPEG_DIR="+Path.GetDirectoryName(ffmpeg)+"\n");
        object media;
        using(var probe=(IDisposable)New("MediaProbeCore")){
            var report=Wait(probe,new object[]{input,probePath},90);media=Read(report,"Info");
            Must(media!=null&&(bool)Read(media,"HasVideo"),"Production media probe failed: "+Read(report,"FailureMessage"));
        }
        object hw=New("HardwareCapabilityRequest");
        Set(hw,"AppRoot",root);Set(hw,"FfmpegPath",ffmpeg);Set(hw,"FrucFfmpegPath",ffmpeg);
        Set(hw,"SpecialFfmpegPath",ffmpeg);Set(hw,"FrucPerf","medium");Set(hw,"FrucGrid","auto");
        Set(hw,"NvencQueryPath",exe);Set(hw,"ForceDetection",false);
        object caps;
        using(var detector=(IDisposable)New("HardwareCapabilityCore")){
            caps=Read(Wait(detector,new[]{hw},240),"Snapshot");Log(Convert.ToString(Read(caps,"Diagnostics")));
            Must((bool)Read(caps,"Ready")&&(bool)Read(caps,"HevcAvailable"),"HEVC hardware unavailable");
        }
        var state=State();state["FG_RIFE_WORKER_DIR"]=runtime;state["FG_RIFE_TRT_DIR"]=trt;
        state["FG_INTERPOLATION_TARGET_FPS"]=target;state["FG_NVENC_CQ"]=quality;state["FG_CONTAINER"]=container;
        state["FG_OUTPUT_MODE"]="CUSTOM";state["FG_OUTPUT_CUSTOM_DIR"]=Path.Combine(root,"Output");
        object[] args={root,input,media,state,caps,false,null,""};
        Must((bool)Call("NativeExecutionPreparationCore","TryPrepare",args),"Production preparation: "+args[7]);
        object req=Read(args[6],"ExecutionRequest");
        string output=((IList<string>)Read(req,"OutputFiles"))[0];
        var env=(IDictionary<string,string>)Read(req,"Environment");
        string owned=env["AFG_OUTPUT"];Must(!Directory.Exists(owned),"Work was created during planning");
        Must(env["AFG_OUTPUT_MODE"]=="GpuInput"&&env["AFG_BACKEND"]=="TensorRT"&&env["AFG_AUDIO"]=="0"&&env["AFG_STARTUP_PROBE"]=="0"&&env["AFG_ENCODER_CONFIG"].StartsWith("3,7,0,"),"Worker launch contract");
        Log(Convert.ToString(Read(req,"ExecutionNotice")));Log("PLANNED_OUTPUT="+output);
        using(var core=(IDisposable)New("BridgeExecutionCore")){
            var evt=core.GetType().GetEvent("LogLine",I);
            var handler=Handler(evt,delegate(object v){Log(Convert.ToString(Read(v,"Line")));});evt.AddEventHandler(core,handler);
            try{
                object result=Read(Wait(core,new[]{req},3600,cancelMs),"Result");
                if(cancelMs>0)Must((bool)Read(result,"Cancelled")&&!File.Exists(output),"Cancellation failed");
                else Must((int)Read(result,"ExitCode")==0&&!(bool)Read(result,"Cancelled")&&Read(result,"Exception")==null,"Production execution: "+Read(result,"Exception"));
            }finally{evt.RemoveEventHandler(core,handler);}
        }
        Must(!Directory.Exists(owned),"Owned work directory not cleaned: "+owned);
        if(cancelMs>0){Log("PASS cancellation and work cleanup");return "";}
        Must(File.Exists(output)&&new FileInfo(output).Length>0,"Production output missing");
        // Verify the committed output cannot be overwritten by another preparation.
        args=new object[]{root,input,media,state,caps,false,null,""};
        Must(!(bool)Call("NativeExecutionPreparationCore","TryPrepare",args)&&args[6]==null&&((string)args[7]).Contains("already exists"),"Output collision guard");
        Log("PASS P04-B shared production route and output collision");return output;
    }
}
