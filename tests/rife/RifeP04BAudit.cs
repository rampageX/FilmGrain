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
    public static void Av1AdvancedContract(string exe){
        asm=Assembly.LoadFrom(exe);logPath=null;
        object caps=New("HardwareCapabilitySnapshot");
        Set(caps,"Ready",true);
        // AV1 exposes the same advanced settings in both editors. Compare the shared
        // FFmpeg argument builder and the native RIFE adapter, using synthetic caps.
        foreach(string key in new[]{"Av1Available","Av1UhqAvailable","Av1MultipassFullres","Av1MultipassQres","Av1Lookahead","Av1SpatialAq","Av1TemporalAq","Av1BFrames","Av1BReference","Av1AdaptiveB","Av1SceneCut"})Set(caps,key,true);
        var av1=new Dictionary<string,string>(State());
        av1["FG_MODE"]="AV1";av1["FG_NVENC_RATE_CONTROL"]="VBR";av1["FG_SPEED"]="STANDARD";
        var av1Opts=(List<string>)Call("NativeAv1Core","BuildRifeAv1EncoderOptions",av1,caps,12000L);
        Must(Value(av1Opts,"-bf")=="4"&&Value(av1Opts,"-b_ref_mode")=="middle"&&Value(av1Opts,"-rc-lookahead")=="27"&&Value(av1Opts,"-aq-strength")=="8"&&!av1Opts.Contains("-temporal-aq"),"AV1 STD default preserved");
        av1["FG_SPEED"]="FAST";
        av1Opts=(List<string>)Call("NativeAv1Core","BuildRifeAv1EncoderOptions",av1,caps,12000L);
        Must(Value(av1Opts,"-rc-lookahead")=="16","AV1 FAST default preserved");
        av1["FG_AV1_BFRAMES"]="2";av1["FG_AV1_BREF_MODE"]="disabled";av1["FG_AV1_LOOKAHEAD"]="8";
        av1["FG_HEVC_SPATIAL_AQ"]="12";av1["FG_HEVC_TEMPORAL_AQ"]="1";
        av1Opts=(List<string>)Call("NativeAv1Core","BuildRifeAv1EncoderOptions",av1,caps,12000L);
        Must(Value(av1Opts,"-bf")=="2"&&Value(av1Opts,"-b_ref_mode")=="disabled"&&Value(av1Opts,"-rc-lookahead")=="8"&&Value(av1Opts,"-aq-strength")=="12"&&Value(av1Opts,"-temporal-aq")=="1","AV1 manual overrides");
        var ffmpegOpts=new List<string>();
        Call("NativeAv1Core","AppendAv1NvencDefaults",ffmpegOpts,av1,caps,12000L,36000L,72000L,"12",0,"p5","hq",false);
        foreach(string key in new[]{"-bf","-b_ref_mode","-rc-lookahead","-aq-strength","-temporal-aq"})Must(Value(ffmpegOpts,key)==Value(av1Opts,key),"AV1 FFmpeg/RIFE parity "+key);
        var nativeAv1=((string)Call("NativeHevcCore","SerializeRifeEncoderOptions",av1Opts,"AV1")).Split(',');
        Must(nativeAv1[6]=="2"&&nativeAv1[7]=="0"&&nativeAv1[8]=="8"&&nativeAv1[9]=="12"&&nativeAv1[10]=="1","AV1 RIFE native ABI overrides");
        av1["FG_AV1_BFRAMES"]="0";av1["FG_AV1_BREF_MODE"]="FGS";av1["FG_AV1_LOOKAHEAD"]="0";av1["FG_HEVC_SPATIAL_AQ"]="0";av1["FG_HIGH_MOTION"]="1";
        av1Opts=(List<string>)Call("NativeAv1Core","BuildRifeAv1EncoderOptions",av1,caps,12000L);
        Must(Value(av1Opts,"-bf")=="0"&&!av1Opts.Contains("-b_ref_mode")&&Value(av1Opts,"-rc-lookahead")=="0"&&!av1Opts.Contains("-b_adapt")&&Value(av1Opts,"-spatial-aq")=="0","AV1 disable overrides");
        av1["FG_AV1_BFRAMES"]="2";av1["FG_AV1_BREF_MODE"]="middle";av1["FG_AV1_LOOKAHEAD"]="8";av1["FG_HEVC_SPATIAL_AQ"]="12";av1["FG_SPEED"]="UHQ";
        av1Opts=(List<string>)Call("NativeAv1Core","BuildRifeAv1EncoderOptions",av1,caps,12000L);
        foreach(string key in new[]{"-bf","-b_ref_mode","-rc-lookahead","-temporal-aq"})Must(!av1Opts.Contains(key),"UHQ preserves encoder automatic "+key);
        Must(Value(av1Opts,"-aq-strength")=="12"&&av1["FG_AV1_BFRAMES"]=="2","UHQ preserves SAQ and saved manual selection");
        av1["FG_SPEED"]="STANDARD";Set(caps,"Av1Lookahead",false);
        bool unsupported=false;try{Call("NativeAv1Core","BuildRifeAv1EncoderOptions",av1,caps,12000L);}catch(TargetInvocationException e){unsupported=e.InnerException is InvalidOperationException;}
        Must(unsupported,"AV1 unsupported manual lookahead rejected");Set(caps,"Av1Lookahead",true);
        Console.WriteLine("PASS AV1 default/manual/UHQ, shared FFmpeg and RIFE native ABI");
    }
    public static void Contract(string exe,string root){
        asm=Assembly.LoadFrom(exe);logPath=null;
        Must((int)Call("NvencInterpolationCore","StoredIndex",5)==6&&(int)Call("NvencInterpolationCore","DisplayIndex",6)==5,"RIFE editor index");
        Must((string)Call("NvencInterpolationCore","Engine",6)=="RIFE","RIFE shared selection");
        Must((int)Call("NvencInterpolationCore","StoredIndex",6)==3&&(int)Call("NvencInterpolationCore","DisplayIndex",3)==6,"NVEncC FRUC stored index unchanged");
        Must((string)Call("ProcessingQuickSettingsPolicy","Scope",6)=="RIFE","RIFE quick scope");
        foreach(string id in new[]{"rife-v4.6","rife-v4.7","rife-v4.9","rife-v4.10","rife-v4.22","rife-v4.22.lite","rife-v4.25","rife-v4.25.lite","rife-v4.26"}){
            var model=(string[])Call("RifeModelCore","Find",id);
            int w=int.Parse((string)Call("RifeModelCore","FlowWidth",(object)model)),h=int.Parse((string)Call("RifeModelCore","FlowHeight",(object)model));
            Must(model[0]==id&&model[3].Length==64&&w%int.Parse(model[4])==0&&h%int.Parse(model[4])==0,"RIFE model catalog: "+id);
        }
        var scoped=(Dictionary<string,string>)Call("ProcessingQuickSettingsPolicy","Select","RIFE",new Dictionary<string,string>{{"RIFE_MODEL","rife-v4.25.lite"},{"FRUC_GRID","auto"}});
        Must(scoped.Count==1&&scoped["RIFE_MODEL"]=="rife-v4.25.lite","RIFE model quick scope");
        object[] progress={"Source 120 frames, output 240, AI 118, cuts 2, 154.0 output fps","60000/1001",0.0,0.0,0.0};
        Must((bool)Call("BridgeExecutionCore","TryReadRifeProgress",progress)&&(double)progress[2]==240&&(double)progress[3]==154&&Math.Abs((double)progress[4]-60000.0/1001)<1e-9,"Direct worker output FPS protocol");
        progress[0]="Source 120 frames, output invalid";Must(!(bool)Call("BridgeExecutionCore","TryReadRifeProgress",progress),"Malformed worker progress rejected");
        Must((string)Call("RifeHevcCore","TensorRtDirectory",root,new Dictionary<string,string>())==Path.GetFullPath(Path.Combine(root,"_RifeWorker","TensorRT")),"portable external runtime path");
        object startup=Call("NativeStartupCore","Parse",new string[]{"--interpolation=rife"},root);
        Must((bool)Read(startup,"RifeInterpolation")&&!(bool)Read(startup,"EchoInterpolation"),"RIFE CLI startup selection");
        startup=Call("NativeStartupCore","Parse",new string[]{"--rife-model=rife-v4.26"},root);
        Must((bool)Read(startup,"RifeInterpolation")&&(string)Read(startup,"RifeModel")=="rife-v4.26","RIFE CLI model selection");
        string clipArgs=(string)Call("SharedEncodePreviewCore","RifeClipArguments",@"C:\Tester & ( ) ^ % ! -=\中文.mkv",@"C:\out & ( ).mkv",1.585,1.459,6.585,6.50);
        Must(clipArgs.Contains("-copyts -start_at_zero")&&clipArgs.Contains("-i ")&&clipArgs.Contains("-ss 1.457")&&clipArgs.Contains("-c copy")&&clipArgs.Contains("-xerror")&&clipArgs.Contains("noise=amount=0:drop='lt(pts*tb,0.127)+gte(dts*tb,5.043)'"),"RIFE preview DTS seek and compressed-only tail gate");
        var firstVideoKey=new Dictionary<string,object>{{"pts_time","0.120000"},{"dts_time","0.040000"},{"flags","K__"}};
        var secondVideoKey=new Dictionary<string,object>{{"pts_time","2.120000"},{"dts_time","2.040000"},{"flags","K__"}};
        object[] delayedKeys={firstVideoKey,secondVideoKey};
        Must(Call("SharedEncodePreviewCore","LatestRifeKey",delayedKeys,0.0)==null,"old zero-boundary selection reproduces delayed video start");
        Must(object.ReferenceEquals(Call("SharedEncodePreviewCore","FirstRifeKey",(object)delayedKeys),firstVideoKey),"zero preview uses first actual key with positive video PTS");
        Must(object.ReferenceEquals(Call("SharedEncodePreviewCore","LatestRifeKey",delayedKeys,2.5),secondVideoKey),"nonzero preview keeps nearest preceding key");
        var nonkey=new Dictionary<string,object>{{"pts_time","0.000000"},{"flags","___"}};
        Must(Call("SharedEncodePreviewCore","FirstRifeKey",(object)new object[]{nonkey})==null,"zero preview never invents a keyframe");
        string startProbe=(string)Call("SharedEncodePreviewCore","RifeBeginningProbeArguments",@"C:\Tester & ( ) 中文.mp4",true);
        Must(startProbe.Contains("%+#4096")&&startProbe.Contains("-show_data_hash sha256"),"zero source hash probe starts without seeking");
        byte[] av1Full={0x12,0,0x0a,2,0x11,0x22,0x32,3,0x33,0x44,0x55,0x7a,2,0,0};
        byte[] av1Mux={0x0a,2,0x11,0x22,0x32,3,0x33,0x44,0x55};
        Must((bool)Call("SharedEncodePreviewCore","Av1PreviewKeyMatches",av1Full,av1Mux),"AV1 remux removes delimiter/padding without changing coded picture");
        byte[] changed=(byte[])av1Mux.Clone();changed[changed.Length-1]^=1;
        Must(!(bool)Call("SharedEncodePreviewCore","Av1PreviewKeyMatches",av1Full,changed),"AV1 changed picture data rejected");
        Must(!(bool)Call("SharedEncodePreviewCore","Av1PreviewKeyMatches",av1Full,new byte[]{0x32,0x80}),"AV1 malformed packet rejected");
        Must(!(bool)Call("SharedEncodePreviewCore","Av1PreviewKeyMatches",new byte[]{0x12,0},new byte[]{0x12,0}),"AV1 empty picture rejected");
        byte[] parsed=(byte[])Call("SharedEncodePreviewCore","ParseAv1PreviewHex","\n00000000: 0a02 1122 3203 3344 55                   ...\n",9);
        Must(parsed!=null&&Convert.ToBase64String(parsed)==Convert.ToBase64String(av1Mux),"FFprobe packet hex exact bytes");
        Must(Call("SharedEncodePreviewCore","ParseAv1PreviewHex","\n00000001: 0a02 1122 3203 3344 55  ...\n",9)==null,"FFprobe packet offset mismatch rejected");
        Must((bool)Call("MainForm","RifeInstallPromptRequired","RIFE dependency missing: C:\\test")&&
            (bool)Call("MainForm","RifeInstallPromptRequired","RIFE external TensorRT 10.14.1.48 missing: x")&&
            !(bool)Call("MainForm","RifeInstallPromptRequired","RIFE: hardware detection pending."),"RIFE install prompt only for missing dependencies");
        double[] pp={0,.12,.04,.08,.24,.16,.20},dd={-.08,-.04,0,.04,.08,.12,.16};
        var packets=new object[pp.Length];
        for(int i=0;i<pp.Length;i++)packets[i]=new Dictionary<string,object>{{"pts_time",pp[i].ToString(CultureInfo.InvariantCulture)},{"dts_time",dd[i].ToString(CultureInfo.InvariantCulture)}};
        object[] tailArgs={packets,.16,.04,0.0,false,0.0,0.0};
        Must((bool)Call("SharedEncodePreviewCore","TryRifeTail",tailArgs)&&Math.Abs((double)tailArgs[5]-.16)<.000001&&Math.Abs((double)tailArgs[6]-.06)<.000001,"B-frame complete decode-prefix oracle");
        // The maximum display PTS belongs to an earlier decode-order packet;
        // use its own duration, not a nominal period or the last decoded packet.
        ((Dictionary<string,object>)packets[1])["duration_time"]="0.07";
        object[] exactTail={packets,.19,0.0,0.0,false,0.0,0.0};
        Must((bool)Call("SharedEncodePreviewCore","TryRifeTailPts",exactTail)&&Math.Abs((double)exactTail[5]-.19)<.000001&&Math.Abs((double)exactTail[6]-.06)<.000001,"VFR preview uses presentation duration in decode-prefix oracle");
        ((Dictionary<string,object>)packets[1]).Remove("duration_time");
        exactTail=new object[]{packets,.16,0.0,0.0,false,0.0,0.0};
        Must((bool)Call("SharedEncodePreviewCore","TryRifeTailPts",exactTail)&&Math.Abs((double)exactTail[5]-.16)<.000001,"VFR preview uses previous display delta if duration missing");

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
        // Exact metadata from the reported MP4; parse through production probe.
        object reported=Call("MediaProbeInfo","Parse","sample.mp4", "{\"format\":{\"duration\":\"68.510677\"},\"streams\":[{\"codec_type\":\"video\",\"r_frame_rate\":\"30/1\",\"avg_frame_rate\":\"7895040/263081\",\"duration\":\"68.510677\"}]}");
        var sourceArgs=new object[]{reported,null,""};
        Must((bool)Call("RifeHevcCore","TrySourceRate",sourceArgs)&&(string)Read(sourceArgs[1],"Rational")=="30/1","RIFE nominal 30 fps source selection");
        rateArgs=new object[]{reported,"2x",null,""};
        Must((bool)Call("RifeHevcCore","TryTargetRate",rateArgs)&&(string)Read(rateArgs[2],"Rational")=="60/1","RIFE exact 2x target from nominal source");
        Set(reported,"AvgFrameRate","25/1");Set(reported,"NominalFrameRate","50/1");
        sourceArgs=new object[]{reported,null,""};Must((bool)Call("RifeHevcCore","TrySourceRate",sourceArgs)&&(string)Read(sourceArgs[1],"Rational")=="25/1","RIFE VFR mean planning");
        Set(reported,"AvgFrameRate","24000/1001");Set(reported,"NominalFrameRate","24/1");Set(reported,"VideoDuration","3600");
        sourceArgs=new object[]{reported,null,""};Must((bool)Call("RifeHevcCore","TrySourceRate",sourceArgs)&&(string)Read(sourceArgs[1],"Rational")=="24000/1001","RIFE preserves distinct NTSC mean");
        Set(reported,"NominalFrameRate","0/0");
        sourceArgs=new object[]{reported,null,""};Must((bool)Call("RifeHevcCore","TrySourceRate",sourceArgs)&&(string)Read(sourceArgs[1],"Rational")=="24000/1001","RIFE missing nominal fallback");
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
        Av1AdvancedContract(exe);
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
        foreach(string signal in new[]{"smpte2084","arib-std-b67","bt709"})
        foreach(string codec in new[]{"HEVC","AV1","H264"})
        foreach(string policy in new[]{"AUTO","PRESERVE","SDR"}){
            Set(media,"ColorTransfer",signal);
            var route=new Dictionary<string,string>(state);route["FG_MODE"]=codec;route["FG_HDR_POLICY"]=policy;
            bool expected=signal!="bt709"&&policy!="PRESERVE"&&(policy=="SDR"||codec=="H264");
            Must((bool)Call("HdrColorProcessingCore","NvencToSdr",media,route)==expected&&
                 (bool)Call("RifeFilteredCore","ToSdr",media,route)==expected,"UI/production HDR divergence: "+signal+"/"+codec+"/"+policy);
            Set(media,"FieldOrder","tt");
            Must(!(bool)Call("SharedInterpolationBypassCore","BypassesInterlacedInput",media,route),"RIFE UI queue falsely bypassed fields");
            object[] resolved={media,route,null,"",""};
            bool ok=(bool)Call("SharedInterpolationBypassCore","TryResolve",resolved);
            Must(ok==(signal=="bt709"||codec!="H264"||policy!="PRESERVE")&&resolved[2]==null,"RIFE UI resolution disagrees with policy");
            Set(media,"FieldOrder","progressive");
        }
        Set(media,"ColorTransfer","arib-std-b67");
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
            var cfg=Activator.CreateInstance(T("FgsConfig"),I,null,new object[]{work,null},CultureInfo.InvariantCulture);
            Must((string)Invoke(cfg,"Get","HDR_POLICY")=="AUTO","default HDR policy changed");
            foreach(string value in new[]{"PRESERVE","SDR","AUTO"}){
                Invoke(cfg,"SaveValue","HDR_POLICY",value);
                var reopened=Activator.CreateInstance(T("FgsConfig"),I,null,new object[]{work,null},CultureInfo.InvariantCulture);
                Must((string)Invoke(reopened,"Get","HDR_POLICY")==value,"persisted HDR policy mismatch");
            }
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
                "fullres_decoded_bgra_bytes=0","fullres_source_upload_bytes=0","fullres_synthesis_readback_bytes=0","fullres_encoder_cpu_pipe_bytes=0","gpu_input_shared_fence_releases=0",
                "source_frames=3","source_clock_ticks=4","source_missing_ticks=1","source_rate=24000/1001","target_rate=60000/1001"};
            string metrics=Path.Combine(work,"Metrics.txt");File.WriteAllLines(metrics,lines);
            Call("RifeHevcCore","ValidateMetrics",work,fake);
            Must((long)Call("RifeHevcCore","OutputFrameCount",work)==10,"frame metric parsing");
            var exactMetrics=new Dictionary<string,string>{
                {"source_clock_mode","pts"},{"source_frames","4"},{"source_first_pts","-20"},{"source_last_pts","80"},
                {"source_last_duration","0"},{"source_last_delta","59"},{"source_end_policy","previous-display-interval"},
                {"source_timebase","1/1000"},{"target_rate","60/1"},{"source_rate","14987520/266267"},{"source_exact_expected_frames","10"}};
            Call("VfrCandidateHostCore","ValidateDirectClock",exactMetrics,10L);
            exactMetrics["source_exact_expected_frames"]="9";
            bool wrongCount=false;try{Call("VfrCandidateHostCore","ValidateDirectClock",exactMetrics,9L);}catch(TargetInvocationException e){wrongCount=e.InnerException is InvalidDataException;}
            Must(wrongCount,"VFR host accepted a self-consistent but incorrect worker count");
            exactMetrics["source_frames"]="1";exactMetrics["source_last_pts"]="-20";exactMetrics["source_last_delta"]="0";
            exactMetrics["source_rate"]="30/1";exactMetrics["source_end_policy"]="nominal-single-frame";exactMetrics["source_exact_expected_frames"]="2";
            Call("VfrCandidateHostCore","ValidateDirectClock",exactMetrics,2L);
            exactMetrics["source_clock_mode"]="cfr";
            bool wrongMode=false;try{Call("VfrCandidateHostCore","ValidateDirectClock",exactMetrics,2L);}catch(TargetInvocationException e){wrongMode=e.InnerException is InvalidDataException;}
            Must(wrongMode,"VFR host accepted legacy clock");
            exactMetrics["source_clock_mode"]="pts";exactMetrics["source_frames"]="4";exactMetrics["source_last_pts"]="80";
            exactMetrics["source_last_delta"]="59";exactMetrics["source_last_duration"]="50";exactMetrics["source_end_policy"]="frame-duration";
            exactMetrics["source_exact_expected_frames"]="9";
            Call("VfrCandidateHostCore","ValidateFilteredClock",exactMetrics,9L);
            var rounded=new List<long>{100,150,117,133,167,183};
            Call("VfrCandidateHostCore","ValidateOutputGrid",rounded,1,1000,6L,60L,1L);
            rounded[4]=169;
            bool gridRejected=false;try{Call("VfrCandidateHostCore","ValidateOutputGrid",rounded,1,1000,6L,60L,1L);}catch(TargetInvocationException e){gridRejected=e.InnerException is InvalidDataException;}
            Must(gridRejected,"VFR final output accepted a displaced PTS");
            rounded[4]=167;rounded[5]=167;
            gridRejected=false;try{Call("VfrCandidateHostCore","ValidateOutputGrid",rounded,1,1000,6L,60L,1L);}catch(TargetInvocationException e){gridRejected=e.InnerException is InvalidDataException;}
            Must(gridRejected,"VFR final output accepted duplicate PTS");
            object originalTimeline=New("SharedFrucCore+FrucTimeline");
            Set(originalTimeline,"VideoOrigin",0.0);Set(originalTimeline,"CommonOrigin",0.0);Set(originalTimeline,"AudioOrigins","2.1,2.3");
            object fixedTimeline=Call("VfrCandidateHostCore","WithDisplayedOrigin",originalTimeline,2.125);
            Must(Math.Abs((double)Read(fixedTimeline,"VideoDelay")-.025)<1e-8&&(double)Read(originalTimeline,"VideoOrigin")==0.0,"VFR original display origin and audio delay; no cache mutation");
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
        MatrixContract(root);
        Log("PASS P04-B admission, shared entry, MKV/MP4 mapping and residency metrics contracts");
    }
    // Real compressed CPU fixtures exercise the exact production entry on
    // both WinExe builds, including different models and disabled intervals.
    public static string WorkshopIvf(string exe,string ff,string input,string output,string table)
    {
        asm=Assembly.LoadFrom(exe);
        uint num,den,count;
        using(var r=new BinaryReader(File.OpenRead(input))){
            r.BaseStream.Position=16;num=r.ReadUInt32();den=r.ReadUInt32();count=r.ReadUInt32();
        }
        object[] before={input,(long)count,(int)num,(int)den,CancellationToken.None,null};
        object clock=Call("WorkshopTaskTable","ReadRifeIvfClock",before);
        var order=(List<long>)before[5];
        object source=Call("WorkshopCore","Read",table);
        var mapped=Invoke(Invoke(source,"MapStyleClock",clock,0UL),"Scale",65);
        string cwd=Path.GetDirectoryName(output);
        string topology=(string)Call("WorkshopTaskTable","WriteRifeReferenceIvf",ff,input,output,clock,order,mapped,cwd,CancellationToken.None);
        object[] after={output,(long)count,(int)num,(int)den,CancellationToken.None,null};
        object actual=Call("WorkshopTaskTable","ReadRifeIvfClock",after);
        var a=(List<long>)after[5];
        Must(a.Count==order.Count,"writer packet count changed");
        for(int i=0;i<a.Count;i++)Must(a[i]==order[i],"writer packet PTS changed");
        string proof=(string)Call("WorkshopTaskTable","VerifyRifeReferenceIvf",ff,output,actual,a,mapped,topology,cwd,CancellationToken.None);
        bool protectedOutput=false;
        try{Call("WorkshopTaskTable","WriteRifeReferenceIvf",ff,input,output,clock,order,mapped,cwd,CancellationToken.None);}
        catch(TargetInvocationException e){protectedOutput=e.InnerException is IOException;}
        Must(protectedOutput,"writer overwrote existing file");
        return topology+" "+proof;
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
    // F-stage adapter: all actual processing goes through the production
    // preparation/queue/execution cores. No alternate encoder or forced caps.
    static Dictionary<string,string> MatrixState(string mode,string root,string caseRoot,string special,string worker,string trt,IDictionary<string,string> settings)
    {
        object snapshot=New("BridgeEnvironmentSnapshot");
        Set(snapshot,"Mode",mode);Set(snapshot,"Av1",mode=="AV1");
        Set(snapshot,"Speed","STANDARD");Set(snapshot,"Container","MKV");
        Set(snapshot,"BitrateMode","MANUAL");Set(snapshot,"Bitrate",12000L);
        Set(snapshot,"NvencRateControl","CQ");Set(snapshot,"NvencCq","22");
        Set(snapshot,"HevcSpatialAq","8");Set(snapshot,"AudioMode","COPY");
        Set(snapshot,"FpsMode","SOURCE");Set(snapshot,"HdrPolicy","PRESERVE");
        Set(snapshot,"Deinterlace","OFF");Set(snapshot,"DeintMethod","BWDIF_CUDA");
        Set(snapshot,"TonemapAlgo","hable");Set(snapshot,"GrainEnabled",false);
        Set(snapshot,"ColorContrast",1.0);Set(snapshot,"ColorSaturation",1.0);Set(snapshot,"ColorGamma",1.0);
        Set(snapshot,"TempMode","CUSTOM");Set(snapshot,"TempCustomDir",Path.Combine(caseRoot,"Temp"));
        Set(snapshot,"OutputMode","CUSTOM");Set(snapshot,"OutputCustomDir",Path.Combine(caseRoot,"Output"));
        Set(snapshot,"FrucUseMainFfmpeg",false);Set(snapshot,"FrucFfmpegPath",special);
        var state=new Dictionary<string,string>((IDictionary<string,string>)Call("BridgeEnvironmentCore","Build",snapshot),StringComparer.OrdinalIgnoreCase);
        state["FG_KEEP_FAILED"]="0";state["FG_ENCODE_PREVIEW"]="0";
        state["FG_RIFE_WORKER_DIR"]=worker;state["FG_RIFE_TRT_DIR"]=trt;
        state["FG_LUT_PROCESSING_MODE"]="GPU";
        foreach(var kv in settings)state[kv.Key]=kv.Value;
        return state;
    }
    static object MatrixMedia(string input,string ffprobe)
    {
        using(var p=(IDisposable)New("MediaProbeCore")){
            var result=Wait(p,new object[]{input,ffprobe},90);
            object m=Read(result,"Info");
            Must(m!=null&&(bool)Read(m,"HasVideo"),"Source probe failed: "+Read(result,"FailureMessage"));
            return m;
        }
    }
    static void MatrixTable(object media,Dictionary<string,string> state,string table,string dir)
    {
        object original=Call("WorkshopCore","Read",table);
        var events=(System.Collections.IList)Read(original,"Events");
        ulong start=0,end=0;
        foreach(object e in events)if((bool)Read(e,"Enabled")){start=(ulong)Read(e,"Start");end=(ulong)Read(e,"End");break;}
        Must(end>start,"Imported table has no active grain interval");
        ulong limit=(ulong)Read(events[events.Count-1],"End");
        end=Math.Min(limit,start+20000000UL);
        double seconds=double.Parse((string)Read(media,"Duration"),CultureInfo.InvariantCulture);
        ulong duration=checked((ulong)Math.Ceiling((seconds+1.0)*10000000.0));
        Must(duration>0&&end>start,"Invalid Workshop loop range");
        string loop=Path.Combine(dir,"LoopUnscaled.tbl"),bound=Path.Combine(dir,"Loop.fgsw.tbl");
        Call("WorkshopCore","SaveCreative",original,loop,1,start,end,duration,0UL,100,CancellationToken.None);
        object resource=Call("WorkshopCore","Read",loop);
        Call("WorkshopTaskTable","Create",bound,"style-loop",resource,Read(media,"Identity"),null,CancellationToken.None);
        state["FG_GRAIN_ENABLED"]="1";state["FG_GRAIN_ENGINE"]="NATIVE";
        state["FG_AV1_GRAIN_MODE"]="TABLE";state["FG_AV1_GRAIN_TABLE"]=bound;state["FG_AV1_GRAIN_STRENGTH"]="65";
        Log("WORKSHOP_LOOP="+start+"/"+end+" target_ticks="+duration+" strength=65; donor_sha256="+Call("WorkshopCore","Hash",table));
    }
    static object MatrixPrepare(string root,string input,object media,Dictionary<string,string> state,object caps,string reject)
    {
        object[] a={root,input,media,state,caps,false,null,""};
        bool ok=(bool)Call("NativeExecutionPreparationCore","TryPrepare",a);
        if(reject.Length>0){
            if(ok&&a[6]!=null)Call("BridgeExecutionCore","CleanupTemporaryFiles",Read(a[6],"ExecutionRequest"));
            Must(!ok&&a[6]==null&&((string)a[7]).IndexOf(reject,StringComparison.OrdinalIgnoreCase)>=0,
                "Expected rejection '"+reject+"', actual: "+a[7]);
            Log("EXPECTED_REJECTION="+a[7]);return null;
        }
        Must(ok&&a[6]!=null,"Production preparation: "+a[7]);
        object request=Read(a[6],"ExecutionRequest");
        Log(Convert.ToString(Read(request,"ExecutionNotice")));
        var env=(IDictionary<string,string>)Read(request,"Environment");
        string work;if(env!=null&&env.TryGetValue("AFG_OUTPUT",out work))Must(!Directory.Exists(work),"RIFE work created during planning");
        var outputs=(IList<string>)Read(request,"OutputFiles");
        if(outputs!=null)foreach(string output in outputs)Log("PLANNED_OUTPUT="+output);
        return request;
    }
    static object MatrixExecute(IList<object> requests,int cancelMs,bool queue)
    {
        using(var core=(IDisposable)New(queue?"BridgeTaskCoordinator":"BridgeExecutionCore"))
        using(var done=new ManualResetEvent(false)){
            var e=core.GetType().GetEvent("LogLine",I);
            var h=Handler(e,delegate(object v){Log(Convert.ToString(Read(v,"Line")));});e.AddEventHandler(core,h);
            var complete=core.GetType().GetEvent("Completed",I);object result=null;
            var ch=Handler(complete,delegate(object v){result=Read(v,"Result");done.Set();});complete.AddEventHandler(core,ch);
            try{
                if(queue){
                    var tasks=(System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(T("BridgeTaskRequest")));
                    foreach(object request in requests){
                        object task=New("BridgeTaskRequest");Set(task,"ExecutionRequest",request);Set(task,"NativeBackend",true);
                        tasks.Add(task);
                    }
                    Set(core,"SkipFailedFiles",false);Invoke(core,"StartQueue",new object[]{tasks});
                }else{Must(requests.Count==1,"Single request required");Invoke(core,"Start",new[]{requests[0]});}
                if(cancelMs>0){
                    Must(!done.WaitOne(cancelMs),"Job ended before the cancellation test");
                    Invoke(core,"Cancel",new object[0]);
                }
                if(!done.WaitOne(TimeSpan.FromHours(2))){
                    Invoke(core,"Cancel",new object[0]);done.WaitOne(TimeSpan.FromSeconds(30));
                    throw new TimeoutException("Production task exceeded the test watchdog");
                }
                Must(result!=null,"Missing execution result");
                Log("RESULT exit="+Read(result,"ExitCode")+" cancelled="+Read(result,"Cancelled")+" elapsed="+Read(result,"TotalElapsed"));
                if(cancelMs>0)Must((bool)Read(result,"Cancelled"),"Cancellation not observed");
                else Must((int)Read(result,"ExitCode")==0&&!(bool)Read(result,"Cancelled")&&Read(result,"Exception")==null,
                    "Production execution: "+Read(result,"Exception"));
                return result;
            }finally{e.RemoveEventHandler(core,h);complete.RemoveEventHandler(core,ch);}
        }
    }
    static void MatrixClean(string dir)
    {
        foreach(string p in Directory.GetDirectories(dir,"*",SearchOption.AllDirectories)){
            string n=Path.GetFileName(p);
            Must(!n.StartsWith("__FGS_RIFE_WORK_",StringComparison.OrdinalIgnoreCase)&&
                !n.StartsWith("__FGPREVIEW_",StringComparison.OrdinalIgnoreCase),"Owned work remains: "+p);
        }
    }
    static string[] MatrixOutputs(string dir)
    {
        string output=Path.Combine(dir,"Output");
        if(!Directory.Exists(output))return new string[0];
        var result=new List<string>();
        foreach(string p in Directory.GetFiles(output,"*",SearchOption.AllDirectories)){
            string ext=Path.GetExtension(p).ToLowerInvariant();
            if(ext==".mkv"||ext==".mp4")result.Add(p);
        }
        return result.ToArray();
    }
    public static string[] RunF(string exe,string root,string dir,string[] inputs,string stable,string special,string worker,string trt,string grav,
        string mode,Dictionary<string,string> settings,string table,string reject,int cancelMs,bool queue)
    {
        asm=Assembly.LoadFrom(exe);root=Path.GetFullPath(root);dir=Path.GetFullPath(dir);
        Must(!Directory.Exists(dir),"Use a new case directory");Directory.CreateDirectory(dir);logPath=Path.Combine(dir,"Task.log");
        string probe=Path.Combine(Path.GetDirectoryName(stable),"ffprobe.exe");
        Must(inputs.Length>0&&(!queue||inputs.Length==2),"Invalid matrix inputs");
        object hw=New("HardwareCapabilityRequest");
        Set(hw,"AppRoot",root);Set(hw,"FfmpegPath",stable);Set(hw,"FrucFfmpegPath",special);Set(hw,"SpecialFfmpegPath",special);
        Set(hw,"Grav1synthPath",grav);Set(hw,"FrucPerf","medium");Set(hw,"FrucGrid","auto");Set(hw,"NvencQueryPath",exe);Set(hw,"ForceDetection",false);
        object caps;
        using(var detector=(IDisposable)New("HardwareCapabilityCore")){
            caps=Read(Wait(detector,new[]{hw},300),"Snapshot");
            Log(Convert.ToString(Read(caps,"Diagnostics")));Must((bool)Read(caps,"Ready"),"Hardware probe not ready: "+Read(caps,"Error"));
        }
        foreach(string key in new[]{"GpuName","DriverVersion","CacheState","HevcAvailable","H264Available","Av1Available","Av1UhqAvailable","VulkanP010CudaHevcAvailable","FrucAvailable","FrucReason","SvtHdrAvailable","SvtHdrReason"})Log("CAP "+key+"="+Read(caps,key));
        var states=new List<Dictionary<string,string>>();var media=new List<object>();
        for(int i=0;i<inputs.Length;i++){
            var m=MatrixMedia(inputs[i],probe);media.Add(m);
            var st=MatrixState(mode,root,dir,special,worker,trt,settings);
            if(queue)st["FG_OUTPUT_CUSTOM_DIR"]=Path.Combine(dir,"Output","Item"+(i+1));
            if(st["FG_SVP_INTERPOLATE"]=="1"&&st["FG_INTERPOLATION_ENGINE"]=="RIFE"&&st["FG_INTERPOLATION_TARGET_FPS"]=="AUTO_TEST"){
                object[] rate={m,"60000/1001",null,""};
                string target="60000/1001";
                if(!(bool)Call("RifeHevcCore","TryTargetRate",rate)){rate=new object[]{m,"120",null,""};target="120";}
                Must((bool)Call("RifeHevcCore","TryTargetRate",rate),"No supported target rate for this test input: "+rate[3]);
                st["FG_INTERPOLATION_TARGET_FPS"]=target;
            }
            if(table.Length>0){Must(inputs.Length==1,"Bound table needs one input");MatrixTable(m,st,table,dir);}
            foreach(var kv in st)Log("STATE "+i+" "+kv.Key+"="+kv.Value);
            states.Add(st);
        }
        var requests=new List<object>();
        try{
            for(int i=0;i<inputs.Length;i++){
                var req=MatrixPrepare(root,inputs[i],media[i],states[i],caps,reject);
                if(req!=null)requests.Add(req);
            }
            if(reject.Length>0){Must(requests.Count==0,"Negative test prepared a job");MatrixClean(dir);return new string[0];}
            MatrixExecute(requests,cancelMs,queue);
            MatrixClean(dir);
            if(cancelMs>0){
                Must(MatrixOutputs(dir).Length==0,"Cancelled queue committed an output");
                requests.Clear();
                for(int i=0;i<inputs.Length;i++)requests.Add(MatrixPrepare(root,inputs[i],media[i],states[i],caps,""));
                Log("RETRY_AFTER_CANCELLATION");
                MatrixExecute(requests,0,queue);MatrixClean(dir);
            }
            string[] outputs=MatrixOutputs(dir);
            Must(outputs.Length==inputs.Length,"Expected "+inputs.Length+" committed output(s), found "+outputs.Length);
            foreach(string output in outputs)Must(new FileInfo(output).Length>0,"Empty output: "+output);
            if(!queue&&settings.ContainsKey("FG_SVP_INTERPOLATE")&&settings["FG_SVP_INTERPOLATE"]=="1"&&
                settings.ContainsKey("FG_INTERPOLATION_ENGINE")&&settings["FG_INTERPOLATION_ENGINE"]=="RIFE"&&
                states[0]["FG_ENCODE_PREVIEW"]!="1"&&!(bool)Call("RifeFilteredCore","Required",media[0],states[0])){
                MatrixPrepare(root,inputs[0],media[0],states[0],caps,"already exists");
                Log("OUTPUT_COLLISION_PROTECTED");
            }
            return outputs;
        }finally{
            foreach(object req in requests)Call("BridgeExecutionCore","CleanupTemporaryFiles",req);
        }
    }
    static void MatrixContract(string root)
    {
        var settings=new Dictionary<string,string>{{"FG_SVP_INTERPOLATE","1"},{"FG_INTERPOLATION_ENGINE","RIFE"},{"FG_INTERPOLATION_TARGET_FPS","60000/1001"}};
        var st=MatrixState("AV1",root,root,Path.Combine(root,"Master","ffmpeg.exe"),Path.Combine(root,"Worker"),Path.Combine(root,"TRT"),settings);
        Must(st["FG_MODE"]=="AV1"&&st["FG_GRAIN_ENABLED"]=="0"&&st["FG_FRUC_USE_MAIN_FFMPEG"]=="0"&&
            st["FG_TEMP_MODE"]=="CUSTOM"&&st["FG_OUTPUT_MODE"]=="CUSTOM"&&st["FG_INTERPOLATION_ENGINE"]=="RIFE","F matrix snapshot contract");
        object m=New("MediaProbeInfo"),caps=New("HardwareCapabilitySnapshot");
        Set(m,"HasVideo",true);Set(m,"Width",1920);Set(m,"Height",1080);Set(m,"PixelFormat","yuv444p");
        Set(m,"FieldOrder","progressive");Set(m,"AvgFrameRate","24/1");Set(m,"VideoCodec","hevc");
        Set(caps,"Ready",true);Set(caps,"Av1Available",true);
        Must(((string)Call("RifeHevcCore","Admission",m,st,caps,false)).Contains("4:2:0"),"F10 unsupported source format guard");
        Must(T("BridgeTaskCoordinator").GetMethod("StartQueue",I)!=null,"F06 production queue boundary");
        Log("PASS F-stage snapshot/negative/queue contracts; GPU NOT_RUN");
    }

}
