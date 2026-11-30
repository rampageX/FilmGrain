param([string]$Exe=(Join-Path $PSScriptRoot '..\..\FilmGrain_Studio.exe'))
$ErrorActionPreference='Stop'
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
public static class G05dAudit {
    const BindingFlags S=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Static;
    const BindingFlags M=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
    static Assembly a;
    static Type T(string n){return a.GetType("FilmGrainStudioPreview."+n,true);}
    static object New(string n){return Activator.CreateInstance(T(n),true);}
    static void Set(object o,string n,object v){o.GetType().GetField(n,M).SetValue(o,v);}
    static void Prop(object o,string n,object v){o.GetType().GetProperty(n,M).SetValue(o,v,null);}
    static object Read(object o,string n){return o.GetType().GetProperty(n,M).GetValue(o,null);}
    static void Must(bool ok,string msg){if(!ok)throw new Exception(msg);}
    public static void Run(string exe){
        a=Assembly.LoadFrom(exe);
        var t=T("G05dDigitalGrainCore");var route=t.GetMethod("RouteReason",S);var shader=t.GetMethod("Shader",S);
        object m=New("MediaProbeInfo"),c=New("HardwareCapabilitySnapshot"),frame=New("CinematicFramePlan"),resize=New("ResizePlan");
        Set(m,"HasVideo",true);Set(m,"Width",3840);Set(m,"Height",2160);Set(m,"AvgFrameRate","24/1");Set(m,"Duration","145");Set(m,"ColorSpace","bt709");Set(m,"ColorRange","tv");Set(m,"PixelFormat","yuv420p");Set(m,"ColorTransfer","bt709");
        Prop(c,"Ready",true);Prop(c,"HevcAvailable",true);Prop(c,"GpuName","NVIDIA GeForce RTX 4080");
        var s=new Dictionary<string,string>{{"FG_MODE","HEVC"},{"FG_GRAIN_ENABLED","1"},{"FG_GRAIN_ENGINE","PROCEDURAL"},{"FG_SPEED","FAST"},{"FG_CONTAINER","MKV"},{"FG_FPS_MODE","SOURCE"},{"FG_HEVC_SPATIAL_AQ","8"},{"FG_BITRATE","25000"},{"FG_BITRATE_MODE","MANUAL"},{"FG_DEINTERLACE","OFF"},{"FG_HDR_POLICY","PRESERVE"},{"FG_PROC_STRENGTH","55"},{"FG_FILM_BORDER_MODE","OFF"},{"FG_RESIZE_MODE","OFF"},{"FG_AUDIO_MODE","COPY"}};
        Func<string> why=delegate{return (string)route.Invoke(null,new[]{m,c,s,frame,resize});};
        Must(why()=="","Ordinary SDR excluded: "+why());
        foreach(string range in new[]{"tv","pc",""})foreach(string matrix in new[]{"bt709","smpte170m",""})foreach(string depth in new[]{"yuv420p","yuv420p10le","yuvj420p"}){
            Set(m,"ColorRange",range);Set(m,"ColorSpace",matrix);Set(m,"PixelFormat",depth);Set(m,"FieldOrder","");Set(m,"ColorTransfer","");Set(m,"SampleAspectRatio","4:3");Set(m,"AvgFrameRate","30000/1001");
            Prop(c,"GpuName","NVIDIA T600");Must(why()=="","Metadata/model gate: "+why());
        }
        Set(m,"ColorRange","pc");Set(m,"ColorSpace","bt709");Set(m,"PixelFormat","yuv420p");
        string full=(string)shader.Invoke(null,new object[]{m,3840,2160,30});
        Must(full.Contains("0.30*(182.0")&&full.Contains("(alpha8-0.0)*255.0/255.0")&&full.Contains("//!WIDTH 5120")&&!full.Contains("@"),"PC shader parameters");
        Set(m,"ColorRange","tv");string tv=(string)shader.Invoke(null,new object[]{m,1920,1080,55});
        Must(tv.Contains("0.55*(182.0")&&tv.Contains("(alpha8-16.0)*255.0/219.0")&&tv.Contains("//!WIDTH 2560")&&!tv.Contains("@"),"TV shader parameters");
        var defaults=t.GetMethod("DefaultSignal",S);
        Set(m,"ColorSpace","");Set(m,"ColorPrimaries","smpte170m");Set(m,"ColorTransfer","unknown");
        string sd=(string)shader.Invoke(null,new object[]{m,720,480,55});
        Must(sd.Contains("vec3(0.2126,0.7152,0.0722)"),"Unknown SD matrix must be BT.709");
        string missing=(string)defaults.Invoke(null,new[]{m});
        Must(missing=="setparams=color_trc=bt709:colorspace=bt709,","Only missing SDR fields may be defaulted: "+missing);
        Set(m,"ColorSpace","smpte170m");
        Must(((string)shader.Invoke(null,new object[]{m,720,480,55})).Contains("vec3(0.299,0.587,0.114)"),"Explicit BT.601 changed");
        Set(m,"ColorRange","");Set(m,"PixelFormat","yuvj420p");
        Must(((string)defaults.Invoke(null,new[]{m})).StartsWith("setparams=range=full:"),"Legacy JPEG full range default");
        Set(m,"ColorRange","tv");Set(m,"PixelFormat","yuv420p");Set(m,"ColorSpace","bt709");
        foreach(var kv in new Dictionary<string,string>{{"FG_MODE","H264"},{"FG_GRAIN_ENABLED","0"},{"FG_GRAIN_ENGINE","FGSIM"},{"FG_SVP_INTERPOLATE","1"},{"FG_GPU_DECODE","1"},{"FG_SUBTITLE","1"},{"FG_FILM_BORDER_MODE","DARK_STATIC"},{"FG_LUT_PATH","a.cube"}}){
            string old;bool had=s.TryGetValue(kv.Key,out old);s[kv.Key]=kv.Value;Must(why()!="","Protected graph admitted: "+kv.Key);if(had)s[kv.Key]=old;else s.Remove(kv.Key);
        }
        Set(m,"ColorTransfer","smpte2084");Must(why()!="","HDR admitted");Set(m,"ColorTransfer","");Set(m,"FieldOrder","tt");Must(why()!="","Interlaced graph admitted");Set(m,"FieldOrder","");
        // Real NativeHevcCore.TryPrepare call; fake tool files only to construct the plan, no GPU execution.
        string root=Path.Combine(Path.GetTempPath(),"FGS_G05d & ( ) ^ % ! "+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try {
            File.WriteAllText(Path.Combine(root,"FilmGrain_Config.ini"),"FFMPEG_DIR="+root);
            File.WriteAllText(Path.Combine(root,"ffmpeg.exe"),"plan only");
            File.WriteAllText(Path.Combine(root,"ffprobe.exe"),"plan only");
            string input=Path.Combine(root,"source & ( ) ^ % ! \u6d4b\u8bd5.mp4");File.WriteAllText(input,"plan only");
            Set(m,"ColorSpace","");Set(m,"ColorRange","");Set(m,"ColorTransfer","");Set(m,"ColorPrimaries","");
            object[] p={root,input,m,s,c,null,""};
            Must((bool)T("NativeHevcCore").GetMethod("TryPrepare",S).Invoke(null,p),"Native prepare: "+p[6]);
            object req=Read(p[5],"ExecutionRequest");
            var args=(IList<string>)Read(req,"PixelGrainEncodeArguments");
            string graph=args[args.IndexOf("-filter_complex")+1];
            Must(graph.Contains("libplacebo=format=p010le:peak_detect=0:dithering=none:custom_shader_path=__FGS_G05D_")&&graph.EndsWith(",hwupload=derive_device=cuda[vout]")&&!graph.Contains("hwdownload")&&!args.Contains("-pix_fmt"),"Actual production GPU graph/encoder contract");
            Must(args[args.IndexOf("-init_hw_device")+1].EndsWith(",disable_multiplane=1,disable_host_image_copy=1"),"Vulkan flags");
            Must(args.Contains(input)&&args.Contains("0:a?")&&args.Contains("copy")&&args.Contains("main10"),"Source/audio/encoder semantics");
            var tmp=(IList<string>)Read(req,"TemporaryFiles");Must(tmp.Count==1&&File.Exists(tmp[0]),"Hook staging/ownership");
            Must(((string)Read(req,"PixelGrainFullFilter")).Contains("hwdownload,format=p010le"),"Grain preview must retain CPU-readable output");
            T("BridgeExecutionCore").GetMethod("CleanupTemporaryFiles",S).Invoke(null,new[]{req});
            Must(!File.Exists(tmp[0]),"Hook cleanup");
            // A10/A11: reuse the same P010 shader, H.264 NV12 encoder tail and
            // existing FRUC NV12 input boundary. Simulated flags are L1 only.
            Must(graph.Contains("setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709,"),"SDR defaults missing from real graph");
            Must(((string)Read(req,"PixelGrainCleanFilter")).Contains("setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709,"),"Clean preview signal must match grain preview");
            Prop(c,"H264Available",true);s["FG_MODE"]="H264";
            Must(why()!="","H.264 must require measured interop");
            Prop(c,"VulkanP010CudaHevcAvailable",true);
            Must(why()=="","H.264 eligibility: "+why());
            p=new object[]{root,input,m,s,c,null,""};
            Must((bool)T("NativeHevcCore").GetMethod("TryPrepare",S).Invoke(null,p),"H.264 prepare: "+p[6]);
            req=Read(p[5],"ExecutionRequest");args=(IList<string>)Read(req,"PixelGrainEncodeArguments");graph=args[args.IndexOf("-filter_complex")+1];
            Must(args.Contains("h264_nvenc")&&args.Contains("high")&&!args.Contains("-pix_fmt")&&graph.EndsWith(",hwupload=derive_device=cuda,scale_cuda=format=nv12[vout]")&&!graph.Contains("hwdownload"),"H.264 actual NV12 GPU encoder boundary");
            Must(((string)Read(req,"PixelGrainFullFilter")).EndsWith(",hwdownload,format=p010le[vout]"),"H.264 preview must remain CPU readable");
            T("BridgeExecutionCore").GetMethod("CleanupTemporaryFiles",S).Invoke(null,new[]{req});
            s["FG_MODE"]="HEVC";s["FG_SVP_INTERPOLATE"]="1";s["FG_INTERPOLATION_ENGINE"]="FRUC";
            s["FG_INTERPOLATION_TARGET_FPS"]="2x";s["FG_FRUC_PERF"]="medium";s["FG_FRUC_GRID"]="4";
            T("SharedFrucCore").GetMethod("RestoreVerifiedPreflight",S).Invoke(null,new object[]{Path.Combine(root,"ffmpeg.exe"),"medium","4","plan-only","grid_supported=1,2,4"});
            Must(why()=="","FRUC eligibility: "+why());
            p=new object[]{root,input,m,s,c,null,""};
            Must((bool)T("NativeHevcCore").GetMethod("TryPrepare",S).Invoke(null,p),"FRUC prepare: "+p[6]);
            req=Read(p[5],"ExecutionRequest");args=(IList<string>)Read(req,"PixelGrainEncodeArguments");graph=args[args.IndexOf("-filter_complex")+1];
            Must(graph.IndexOf("setparams=range=limited")<graph.IndexOf("fruc_vulkan=")&&graph.Contains(",hwdownload,format=nv12,format=yuv420p,hwupload,libplacebo=format=p010le:")&&graph.EndsWith(",hwupload=derive_device=cuda[vout]")&&!args.Contains("-pix_fmt")&&!args.Contains("-r"),"FRUC input/clock/G05d tail contract");
            Must(args[args.IndexOf("-init_hw_device")+1].EndsWith(",disable_multiplane=1,disable_host_image_copy=1"),"FRUC interop flags");
            T("BridgeExecutionCore").GetMethod("CleanupTemporaryFiles",S).Invoke(null,new[]{req});
            Prop(c,"VulkanP010CudaHevcAvailable",false);Must(why()!="","FRUC must require measured interop");
            s.Remove("FG_SVP_INTERPOLATE");s.Remove("FG_INTERPOLATION_ENGINE");s.Remove("FG_INTERPOLATION_TARGET_FPS");s.Remove("FG_FRUC_PERF");s.Remove("FG_FRUC_GRID");
            // A10 AV1: keep IVF/remux timeline and original 10-bit output.
            s["FG_MODE"]="AV1";Prop(c,"Av1Available",true);Prop(c,"VulkanP010CudaHevcAvailable",true);
            Must(why()=="","AV1 SDR eligibility: "+why());
            p=new object[]{root,input,m,s,c,null,""};
            Must((bool)T("NativeAv1Core").GetMethod("TryPrepare",S).Invoke(null,p),"AV1 prepare: "+p[6]);
            req=Read(p[5],"ExecutionRequest");args=(IList<string>)Read(req,"PixelGrainEncodeArguments");graph=args[args.IndexOf("-filter_complex")+1];
            Must(args.Contains("av1_nvenc")&&args.Contains("ivf")&&args.Contains("-highbitdepth")&&!args.Contains("-pix_fmt")&&graph.EndsWith(",hwupload=derive_device=cuda,setpts=PTS-STARTPTS[vout]"),"AV1 P010 CUDA + IVF clock");
            Must(args[args.IndexOf("-init_hw_device")+1].EndsWith(",disable_multiplane=1,disable_host_image_copy=1"),"AV1 verified interop");
            Must(((string)Read(req,"PixelGrainFullFilter")).EndsWith(",hwdownload,format=p010le[vout]"),"AV1 CPU readable preview");
            var av1Files=(IList<string>)Read(req,"TemporaryFiles");Must(av1Files.Count==2&&File.Exists(av1Files[1]),"AV1 IVF and hook ownership");
            T("BridgeExecutionCore").GetMethod("CleanupTemporaryFiles",S).Invoke(null,new[]{req});
            Must(!File.Exists(av1Files[1]),"AV1 hook cleanup");
            // Same direct FRUC clock adapter as the existing AV1 no-pixel-effects route.
            s["FG_SVP_INTERPOLATE"]="1";s["FG_INTERPOLATION_ENGINE"]="FRUC";s["FG_INTERPOLATION_TARGET_FPS"]="2x";s["FG_FRUC_PERF"]="medium";s["FG_FRUC_GRID"]="4";
            Must(why()=="","AV1 FRUC eligibility: "+why());
            p=new object[]{root,input,m,s,c,null,""};Must((bool)T("NativeAv1Core").GetMethod("TryPrepare",S).Invoke(null,p),"AV1 FRUC prepare: "+p[6]);
            req=Read(p[5],"ExecutionRequest");args=(IList<string>)Read(req,"PixelGrainEncodeArguments");graph=args[args.IndexOf("-filter_complex")+1];
            Must(graph.IndexOf("setparams=range=limited",StringComparison.Ordinal)>=0&&graph.IndexOf("setparams=range=limited",StringComparison.Ordinal)<graph.IndexOf("fruc_vulkan=",StringComparison.Ordinal)&&graph.Contains("hwdownload,format=nv12,format=yuv420p,settb=expr=1/1000,format=yuv420p,hwupload,libplacebo=format=p010le:")&&graph.EndsWith(",hwupload=derive_device=cuda[vout]"),"AV1 FRUC original SDR format and workfile clock");
            Must(args.Contains("av1_nvenc")&&args.Contains("ivf")&&args.Contains("-enc_time_base:v")&&!args.Contains("-pix_fmt")&&!args.Contains("-r")&&args[args.IndexOf("-i")+1]==input,"AV1 FRUC direct encode argument contract");
            var frucStages=(System.Collections.IList)Read(req,"DirectStages");Must(frucStages.Count==2&&((string)Read(frucStages[1],"StageText")).StartsWith("AV1 container remux"),"AV1 FRUC retains IVF/remux only");
            Must(((IList<string>)Read(frucStages[0],"FrucArguments")).Contains(graph)&&((IList<string>)Read(req,"TemporaryFiles")).Count==2,"AV1 FRUC real stage and hook ownership");
            T("BridgeExecutionCore").GetMethod("CleanupTemporaryFiles",S).Invoke(null,new[]{req});
            s["FG_SUBTITLE"]="1";Must(why()=="","AV1 pre-grain subtitle eligibility");s.Remove("FG_SUBTITLE");
            Prop(c,"VulkanP010CudaHevcAvailable",false);Must(why()!="","AV1 FRUC capability guard");
            s.Remove("FG_SVP_INTERPOLATE");s.Remove("FG_INTERPOLATION_ENGINE");s.Remove("FG_INTERPOLATION_TARGET_FPS");s.Remove("FG_FRUC_PERF");s.Remove("FG_FRUC_GRID");
            Prop(c,"VulkanP010CudaHevcAvailable",false);Must(why()!="","AV1 capability guard");
            p=new object[]{root,input,m,s,c,null,""};Must((bool)T("NativeAv1Core").GetMethod("TryPrepare",S).Invoke(null,p),"AV1 reference prepare: "+p[6]);
            req=Read(p[5],"ExecutionRequest");args=(IList<string>)Read(req,"PixelGrainEncodeArguments");graph=args[args.IndexOf("-filter_complex")+1];Must(graph.Contains("noise=c0s=100")&&args.Contains("-pix_fmt"),"AV1 reference CPU grain retained");
            T("BridgeExecutionCore").GetMethod("CleanupTemporaryFiles",S).Invoke(null,new[]{req});
            // HDR converted Digital Grain uses the calibrated SDR basis only.
            Prop(c,"VulkanP010CudaHevcAvailable",true);
            Set(m,"ColorRange","tv");Set(m,"ColorSpace","bt2020nc");Set(m,"ColorPrimaries","bt2020");Set(m,"PixelFormat","yuv420p10le");Set(m,"FieldOrder","progressive");
            s["FG_HDR_POLICY"]="SDR";s["FG_TONEMAP_ALGO"]="hable";
            foreach(string transfer in new[]{"smpte2084","arib-std-b67"}){
                Set(m,"ColorTransfer",transfer);
                foreach(bool frucHdr in new[]{false,true}){
                    if(frucHdr){s["FG_SVP_INTERPOLATE"]="1";s["FG_INTERPOLATION_ENGINE"]="FRUC";s["FG_INTERPOLATION_TARGET_FPS"]="2x";s["FG_FRUC_PERF"]="medium";s["FG_FRUC_GRID"]="4";}
                    Must(why()=="","AV1 converted HDR eligibility: "+why());
                    p=new object[]{root,input,m,s,c,null,""};Must((bool)T("NativeAv1Core").GetMethod("TryPrepare",S).Invoke(null,p),"AV1 converted HDR prepare: "+p[6]);
                    req=Read(p[5],"ExecutionRequest");args=(IList<string>)Read(req,"PixelGrainEncodeArguments");
                    var hdrStages=(System.Collections.IList)Read(req,"DirectStages");
                    Must(hdrStages.Count==2&&Read(hdrStages[0],"BeforeRunPreparation")!=null&&((string)Read(hdrStages[1],"StageText")).StartsWith("AV1 container remux")&&((IList<string>)Read(req,"TemporaryFiles")).Count==2,"AV1 merged HDR real stage / IVF ownership");
                    string hook=File.ReadAllText(((IList<string>)Read(req,"TemporaryFiles"))[1]);
                    Must(hook.Contains("vec3(0.2126,0.7152,0.0722)")&&hook.Contains("(alpha8-16.0)*255.0/219.0"),"AV1 HDR converted shader must use BT.709 TV");
                    var hc=T("SharedHdrPreprocessCore");
                    var tone=(List<string>)hc.GetMethod("BuildTunedToSdr",S).Invoke(null,new object[]{input,"unused.mkv",m,"hable",false,"",""});
                    var gpuTone=(List<string>)hc.GetMethod("BuildTunedGpuArguments",S).Invoke(null,new object[]{tone,"","hable"});
                    foreach(var selected in new[]{tone,gpuTone}){
                        var merged=(IList<string>)(frucHdr?hc.GetMethod("MergeFrucArguments",S).Invoke(null,new object[]{args,selected,"NVIDIA GeForce RTX 4080","30000/1001"}):hc.GetMethod("MergeEncodeArguments",S).Invoke(null,new object[]{args,selected,true,0.0,0.0,"NVIDIA GeForce RTX 4080",true}));
                        string mg=merged[merged.IndexOf("-filter_complex")+1];
                        int deletion=mg.IndexOf("sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL",StringComparison.Ordinal),shaderAt=mg.IndexOf("custom_shader_path=__FGS_G05D_",StringComparison.Ordinal);
                        Must(deletion>=0&&shaderAt>deletion&&(!frucHdr||(mg.IndexOf("fruc_vulkan=",StringComparison.Ordinal)>deletion&&mg.IndexOf("fruc_vulkan=",StringComparison.Ordinal)<shaderAt))&&mg.Contains("hwupload=derive_device=cuda")&&mg.IndexOf("hwdownload",shaderAt,StringComparison.Ordinal)<0&&merged[merged.IndexOf("-init_hw_device")+1].EndsWith(",disable_multiplane=1,disable_host_image_copy=1")&&!merged.Contains("-pix_fmt")&&merged.Contains("ivf")&&merged.Contains("bt709"),"AV1 merged HDR tone -> grain -> CUDA contract");
                    }
                    T("BridgeExecutionCore").GetMethod("CleanupTemporaryFiles",S).Invoke(null,new[]{req});
                    s.Remove("FG_SVP_INTERPOLATE");s.Remove("FG_INTERPOLATION_ENGINE");s.Remove("FG_INTERPOLATION_TARGET_FPS");s.Remove("FG_FRUC_PERF");s.Remove("FG_FRUC_GRID");
                }
                s["FG_HDR_POLICY"]="PRESERVE";Must(why()!="","AV1 HDR Preserve must retain original luma grain");s["FG_HDR_POLICY"]="SDR";
            }
            s["FG_HDR_POLICY"]="PRESERVE";s.Remove("FG_TONEMAP_ALGO");Set(m,"ColorTransfer","");Set(m,"ColorPrimaries","");Set(m,"ColorSpace","");Set(m,"ColorRange","");Set(m,"FieldOrder","");Set(m,"PixelFormat","yuv420p");
            s["FG_MODE"]="HEVC";
            // Protected path: different output configuration, existing CPU grain graph.
            s["FG_GPU_DECODE"]="1";p=new object[]{root,input,m,s,c,null,""};
            Must((bool)T("NativeHevcCore").GetMethod("TryPrepare",S).Invoke(null,p),"Protected prepare: "+p[6]);
            req=Read(p[5],"ExecutionRequest");args=(IList<string>)Read(req,"PixelGrainEncodeArguments");graph=args[args.IndexOf("-filter_complex")+1];
            Must(graph.Contains("noise=c0s=100:c0f=t+u")&&args.Contains("-pix_fmt")&&!graph.Contains("__FGS_G05D_"),"Original CPU path changed");
            // R08f: actual shipping HDR Preserve graphs, not a copied graph fixture.
            s.Remove("FG_GPU_DECODE");s["FG_HDR_POLICY"]="PRESERVE";s["FG_PROC_STRENGTH"]="55";
            Set(m,"ColorPrimaries","bt2020");Set(m,"ColorSpace","bt2020nc");Set(m,"PixelFormat","yuv420p10le");
            Set(m,"FieldOrder","progressive");Set(m,"SampleAspectRatio","1:1");
            foreach(string mode in new[]{"HEVC","AV1"})
            foreach(string trc in new[]{"smpte2084","arib-std-b67"})
            foreach(string range in new[]{"tv","pc"}){
                s["FG_MODE"]=mode;Set(m,"ColorTransfer",trc);Set(m,"ColorRange",range);
                p=new object[]{root,input,m,s,c,null,""};
                Must((bool)T(mode=="HEVC"?"NativeHevcCore":"NativeAv1Core").GetMethod("TryPrepare",S).Invoke(null,p),"R08f HDR prepare "+mode+" "+p[6]);
                req=Read(p[5],"ExecutionRequest");args=(IList<string>)Read(req,"PixelGrainEncodeArguments");graph=args[args.IndexOf("-filter_complex")+1];
                string black=range=="pc"?"0":"64";
                Must(graph.Contains("[seedsrc]scale=5120:2880:flags=neighbor,format=yuv420p,lutyuv=y=128:u=128:v=128,noise=c0s=100:c0f=t+u,deflate=threshold0=15,dilation=threshold0=10,eq=contrast=3,scale=3840:2160[n8]")&&
                    !graph.Contains("[seedsrc]format=yuv420p,scale=")&&graph.Contains("[masksrc]scale=in_range="+range+":out_range=tv,format=yuv420p,lutyuv=y='0.55*(182-abs(75-val))'")&&
                    graph.Contains("[base]extractplanes=planes=y+u+v[yb][ub][vb]")&&graph.Contains("[yb][alpha10]lut2=c0='"+black+"+(x-"+black+")*y/1023':d=10[yout]")&&
                    graph.Contains("[yout][ub][vb]mergeplanes=")&&!graph.Contains("__FGS_G05D_")&&args[args.IndexOf("-pix_fmt")+1]=="p010le"&&args[args.LastIndexOf("-color_range")+1]==range&&args[args.LastIndexOf("-color_trc")+1]==trc,"R08f HDR seed/mask/chroma/format/metadata "+mode+" "+trc+" "+range);
                Must(((string)Read(req,"PixelGrainFullFilter")).Contains("[seedsrc]scale=5120:2880:flags=neighbor,format=yuv420p"),"R08f preview graph");
                T("BridgeExecutionCore").GetMethod("CleanupTemporaryFiles",S).Invoke(null,new[]{req});
            }
        } finally {Directory.Delete(root,true);}
        Console.WriteLine("PASS G05d route, shader parameters, actual NativeHevcCore graph, special paths and cleanup. GPU execution pending.");
    }
}
'@
[G05dAudit]::Run((Resolve-Path -LiteralPath $Exe).Path)
