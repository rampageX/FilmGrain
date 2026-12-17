param([string]$Exe=(Join-Path $PSScriptRoot '..\..\FilmGrain_Studio.exe'))
$ErrorActionPreference='Stop'
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
public static class Av1PlateAudit {
    const BindingFlags S=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Static;
    const BindingFlags M=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
    static Assembly a;
    static Type T(string n){return a.GetType("FilmGrainStudioPreview."+n,true);}
    static object New(string n){return Activator.CreateInstance(T(n),true);}
    static void Set(object o,string n,object v){o.GetType().GetField(n,M).SetValue(o,v);}
    static void Prop(object o,string n,object v){o.GetType().GetProperty(n,M).SetValue(o,v,null);}
    static object Read(object o,string n){return o.GetType().GetProperty(n,M).GetValue(o,null);}
    static void Must(bool ok,string msg){if(!ok)throw new Exception(msg);}
    // Non-GPU planning fixture: only the exact Vulkan option probe succeeds.
    // Main FFmpeg remains unchanged; never simulate encoding or accept arbitrary arguments.
    static string ConfigureSpecialProbeFixture(string root){
        string dir=Path.Combine(root,"Special Probe Fixture");Directory.CreateDirectory(dir);
        string special=Path.Combine(dir,"ffmpeg.exe");
        using(var provider=new Microsoft.CSharp.CSharpCodeProvider()){
            var cp=new System.CodeDom.Compiler.CompilerParameters();
            cp.GenerateExecutable=true;cp.GenerateInMemory=false;cp.OutputAssembly=special;
            var result=provider.CompileAssemblyFromSource(cp,@"using System;
public static class SpecialProbeFixture {
    public static int Main(string[] a) {
        int d=Array.IndexOf(a,""-init_hw_device"");
        int i=Array.IndexOf(a,""-i"");
        int n=Array.IndexOf(a,""-frames:v"");
        return d>=0 && d+1<a.Length && a[d+1].StartsWith(""vulkan="") &&
            a[d+1].EndsWith("",disable_multiplane=1,disable_host_image_copy=1"",StringComparison.Ordinal) &&
            i>=0 && i+1<a.Length && a[i+1]==""color=c=black:s=16x16:r=1"" &&
            n>=0 && n+1<a.Length && a[n+1]==""1"" && Array.IndexOf(a,""lavfi"")>=0 &&
            a.Length>1 && a[a.Length-2]==""null"" && a[a.Length-1]==""NUL"" ? 0 : 1;
    }
}");
            if(result.Errors.HasErrors)throw new Exception("Special FFmpeg plan-only fixture compile failed: "+result.Errors[0]);
        }
        File.WriteAllText(Path.Combine(dir,"ffprobe.exe"),"plan only");
        File.AppendAllText(Path.Combine(root,"FilmGrain_Config.ini"),"\nFRUC_FFMPEG_SAME_AS_MAIN=false\nFRUC_FFMPEG_PATH="+special+"\n");
        return special;
    }
    public static void Run(string exe){
        a=Assembly.LoadFrom(exe);
        object m=New("MediaProbeInfo"),c=New("HardwareCapabilitySnapshot");
        Set(m,"HasVideo",true);Set(m,"Width",1920);Set(m,"Height",1080);Set(m,"AvgFrameRate","24000/1001");Set(m,"Duration","4");
        Set(m,"ColorRange","");Set(m,"ColorSpace","");Set(m,"ColorTransfer","");Set(m,"ColorPrimaries","");Set(m,"PixelFormat","yuv420p");
        Prop(c,"Ready",true);Prop(c,"Av1Available",true);Prop(c,"VulkanP010CudaHevcAvailable",true);Prop(c,"GpuName","NVIDIA GeForce RTX 4080");
        var s=new Dictionary<string,string>{{"FG_MODE","AV1"},{"FG_GRAIN_ENABLED","1"},{"FG_GRAIN_ENGINE","PLATE"},{"FG_SPEED","FAST"},{"FG_CONTAINER","MKV"},{"FG_FPS_MODE","SOURCE"},{"FG_HEVC_SPATIAL_AQ","8"},{"FG_BITRATE","20000"},{"FG_BITRATE_MODE","MANUAL"},{"FG_DEINTERLACE","OFF"},{"FG_HDR_POLICY","PRESERVE"},{"FG_FILM_BORDER_MODE","OFF"},{"FG_RESIZE_MODE","OFF"},{"FG_AUDIO_MODE","COPY"},{"FG_GRAIN_PLATE_STRENGTH","80"}};
        var t=T("NativeAv1Core");var gate=t.GetMethod("PlateRejection",S);
        Must((string)gate.Invoke(null,new[]{m,c,s})=="","ordinary missing labels rejected");
        Prop(c,"Av1Available",false);Must((string)gate.Invoke(null,new[]{m,c,s})!="","missing AV1 capability allowed");Prop(c,"Av1Available",true);
        s["FG_LUT_PATH"]="test.cube";Must((string)gate.Invoke(null,new[]{m,c,s})!="","unvalidated combination allowed");s.Remove("FG_LUT_PATH");
        string root=Path.Combine(Path.GetTempPath(),"FGS_AV1Plate & ( ) ^ % ! "+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try {
            var fit=T("MediaOutputPath").GetMethod("Fit",S);
            string stem="Source & ( ) ^ % ! \u591a\u8f68 "+new string('x',300);
            string fitted=(string)fit.Invoke(null,new object[]{root,stem,".mkv"});
            Must(fitted.Length<=259&&Path.GetDirectoryName(fitted)==root&&fitted.EndsWith(".mkv"),"shared output fits legacy Windows paths");
            Must(fitted==(string)fit.Invoke(null,new object[]{root,stem,".mkv"})&&
                fitted!=(string)fit.Invoke(null,new object[]{root,stem+"2",".mkv"}),"long output naming is stable and distinguishes tails");
            Must((string)fit.Invoke(null,new object[]{root,"short",".mkv"})==Path.Combine(root,"short.mkv"),"short output name stays intact");
            File.WriteAllText(fitted,"fixture");Must(File.Exists(fitted),"fitted path can be created by .NET");
            var fitWithSuffix=T("MediaOutputPath").GetMethod("FitWithSuffix",S);
            const string svtSuffix="_SVT_CRF30_LUT_Fujiflex_46_CC_564c30787ba5_C_HWD_GS_TABLE_Dune_GS86";
            string svtName=(string)fitWithSuffix.Invoke(null,new object[]{root,stem,svtSuffix,".mkv"});
            Must(svtName.Length<=259&&svtName.EndsWith(svtSuffix+".mkv",StringComparison.Ordinal),"SVT output keeps encoding, LUT, grade and grain labels");
            Must(svtName!=(string)fitWithSuffix.Invoke(null,new object[]{root,stem+"2",svtSuffix,".mkv"}),"SVT output hash includes original source name");

            var split=T("SharedFrucCore").GetMethod("SeparateMatroskaSubtitleInput",S);
            var mux=new List<string>{"-copyts","-i","video.ivf","-itsoffset","-0.125","-i","source.mkv",
                "-map","0:v:0","-map","1:a?","-map","1:s?","-map","1:t?","-map_chapters","1","-c","copy",fitted};
            Func<string,bool> hasSubtitles=delegate(string path){return path=="source.mkv";};
            var noSubs=new List<string>(mux);
            Must(!(bool)split.Invoke(null,new object[]{noSubs,new Func<string,bool>(delegate{return false;})})&&
                string.Join("|",noSubs.ToArray())==string.Join("|",mux.ToArray()),"no-subtitle mux unchanged");
            Must((bool)split.Invoke(null,new object[]{mux,hasSubtitles}),"AV1 separates sparse subtitle input");
            Must(string.Join("|",mux.ToArray()).Contains("-itsoffset|-0.125|-sn|-i|source.mkv|-vn|-an|-dn|-itsoffset|-0.125|-i|source.mkv|")&&
                mux.Contains("1:a?")&&mux.Contains("1:t?")&&mux.Contains("2:s?")&&mux[mux.IndexOf("-map_chapters")+1]=="1",
                "subtitle copy retains source timing and other stream indices");
            var encodeMux=new List<string>{"-i","source.mkv","-i","plate.mov","-filter_complex","[0:v][1:v]overlay[vout]",
                "-map","[vout]","-map","0:a?","-map","0:s?",fitted};
            Must((bool)split.Invoke(null,new object[]{encodeMux,hasSubtitles})&&encodeMux.Contains("2:s?")&&
                encodeMux.Contains("0:a?")&&encodeMux.Contains("[0:v][1:v]overlay[vout]"),"multi-input encode keeps video and plate indices");
            File.WriteAllText(Path.Combine(root,"FilmGrain_Config.ini"),"FFMPEG_DIR="+root);
            using(var provider=new Microsoft.CSharp.CSharpCodeProvider()){
                var cp=new System.CodeDom.Compiler.CompilerParameters();cp.GenerateExecutable=true;cp.GenerateInMemory=false;cp.OutputAssembly=Path.Combine(root,"ffmpeg.exe");
                var compiled=provider.CompileAssemblyFromSource(cp,"using System; public static class FakeFfmpeg { public static int Main(string[] a) { int v=Array.IndexOf(a,\"-vf\"); return v>=0 && v+1<a.Length && a[v+1].StartsWith(\"format=gbrp16le,lut3d=file=\")?0:1; } }");
                Must(!compiled.Errors.HasErrors,"plan-only LUT validator stub compile");
            }
            File.WriteAllText(Path.Combine(root,"ffprobe.exe"),"plan only");
            string special=ConfigureSpecialProbeFixture(root);
            string input=Path.Combine(root,"source & ( ) ^ % ! \u6d4b\u8bd5.mp4");File.WriteAllText(input,"plan only");
            string plate=Path.Combine(root,"grain & ( ) ^ % ! \u6d4b\u8bd5.mov");File.WriteAllText(plate,"plan only");
            s["FG_HEVC_GRAIN_PATH"]=plate;s["FG_HEVC_GRAIN_TAG"]="TestPlate";
            object[] p={root,input,m,s,c,null,""};
            // A stock-like main fixture must fail the new real admission, then the configured special must pass.
            s["FG_FRUC_USE_MAIN_FFMPEG"]="1";
            Must(!(bool)t.GetMethod("TryPrepare",S).Invoke(null,p)&&((string)p[6]).Contains("host-copy option"),"unpatched main must reject interop");
            s["FG_FRUC_USE_MAIN_FFMPEG"]="0";s["FG_FRUC_FFMPEG_PATH"]=special;
            p=new object[]{root,input,m,s,c,null,""};
            Must((bool)t.GetMethod("TryPrepare",S).Invoke(null,p),"Native prepare: "+p[6]);
            object req=Read(p[5],"ExecutionRequest");
            var firstStages=(System.Collections.IList)Read(req,"DirectStages");
            Must(String.Equals((string)Read(firstStages[0],"ToolPath"),special,StringComparison.OrdinalIgnoreCase),"interop must use selected Special FFmpeg");
            Must(String.Equals((string)Read(firstStages[firstStages.Count-1],"ToolPath"),Path.Combine(root,"ffmpeg.exe"),StringComparison.OrdinalIgnoreCase),"ordinary remux must use main FFmpeg");
            var args=(IList<string>)Read(req,"PixelGrainEncodeArguments");
            string graph=args[args.IndexOf("-filter_complex")+1];
            Must(graph.Contains("[1:v:0]fps=24000/1001")&&graph.Contains("blend_vulkan=all_mode=overlay:all_opacity=0.80")&&graph.Contains("prev_selected_pts")&&graph.Contains("hwupload=derive_device=cuda")&&!graph.Contains("hwdownload"),"production Vulkan Plate graph");
            Must(args.Contains(input)&&args.Contains(plate)&&args.Contains("av1_nvenc")&&!args.Contains("-pix_fmt"),"actual production inputs / encoder");
            Must(((string)Read(req,"PixelGrainFullFilter")).Contains("hwdownload,format=p010le"),"CPU-readable comparison graph");
            Must(((string)Read(req,"PixelGrainCleanFilter")).Contains("format=p010le"),"clean comparison graph");
            var files=(IList<string>)Read(req,"OutputFiles");Must(files[0].Contains("_FG_TestPlate_STR80"),"filename");
            T("BridgeExecutionCore").GetMethod("CleanupTemporaryFiles",S).Invoke(null,new[]{req});
            string cube=Path.Combine(root,"plate LUT & ( ) ^ % !.cube");
            File.WriteAllText(cube,"LUT_3D_SIZE 2\n0.04 0.02 0.03\n0.96 0.02 0.03\n0.04 0.96 0.03\n0.96 0.96 0.03\n0.04 0.02 0.93\n0.96 0.02 0.93\n0.04 0.96 0.93\n0.96 0.96 0.93\n");
            s["FG_LUT_PATH"]=cube;s["FG_LUT_STRENGTH"]="75";s["FG_LUT_PROCESSING_MODE"]="GPU";
            foreach(string range in new[]{"tv","pc",""}){
                Set(m,"ColorRange",range);
                Must((string)gate.Invoke(null,new[]{m,c,s})=="","normalized Plate LUT gate "+range);
                Must((bool)t.GetMethod("NormalizedLutEncodePictureEligible",S).Invoke(null,new[]{root,m,c,s}),"normalized LUT GUI hint");
                p=new object[]{root,input,m,s,c,null,""};
                Must((bool)t.GetMethod("TryPrepare",S).Invoke(null,p),"Plate LUT prepare: "+p[6]);
                req=Read(p[5],"ExecutionRequest");args=(IList<string>)Read(req,"PixelGrainEncodeArguments");graph=args[args.IndexOf("-filter_complex")+1];
                Must(graph.Contains("lut_type=normalized:format=p010le")&&graph.IndexOf("lut_type=normalized",StringComparison.Ordinal)<graph.IndexOf("blend_vulkan",StringComparison.Ordinal)&&graph.Contains("scale_vulkan=w=1920:h=1080")&&graph.Contains("prev_selected_pts")&&graph.Contains("hwupload=derive_device=cuda")&&!graph.Contains("hwdownload"),"actual Plate LUT graph and scaling "+graph);
                Must(args.Contains(plate)&&args.Contains("av1_nvenc")&&!args.Contains("-pix_fmt")&&args[args.IndexOf("-color_range")+1]==(range=="pc"?"pc":"tv"),"Plate LUT encoder/signal");
                files=(IList<string>)Read(req,"OutputFiles");Must(files[0].Contains("_FG_TestPlate_STR80")&&files[0].Contains("_75_G"),"mixed filename");
                var plateStages=(System.Collections.IList)Read(req,"DirectStages");
                Must(String.Equals((string)Read(req,"WorkingDirectory"),(string)Read(plateStages[0],"WorkingDirectory"),StringComparison.OrdinalIgnoreCase),"Plate pair and encoder must share LUT working directory");
                Must(Directory.GetFiles((string)Read(req,"WorkingDirectory"),"__FGS_LUT_*.cube").Length>0,"Staged normalized cube exists in preview working directory");
                string full=(string)Read(req,"PixelGrainFullFilter"),clean=(string)Read(req,"PixelGrainCleanFilter");
                Must(full.Contains("lut_type=normalized")&&full.Contains("blend_vulkan")&&full.Contains("hwdownload")&&clean.Contains("lut_type=normalized")&&!clean.Contains("blend_vulkan")&&clean.Contains("hwdownload"),"paired grain comparison applies same LUT");
                T("BridgeExecutionCore").GetMethod("CleanupTemporaryFiles",S).Invoke(null,new[]{req});
            }
            s["FG_LUT_PROCESSING_MODE"]="CPU";Must((string)gate.Invoke(null,new[]{m,c,s})=="","CPU LUT admitted");
            p=new object[]{root,input,m,s,c,null,""};
            Must((bool)t.GetMethod("TryPrepare",S).Invoke(null,p),"CPU Plate LUT prepare: "+p[6]);
            req=Read(p[5],"ExecutionRequest");args=(IList<string>)Read(req,"PixelGrainEncodeArguments");graph=args[args.IndexOf("-filter_complex")+1];
            Must(graph.Contains("lut3d=")&&graph.IndexOf("lut3d=",StringComparison.Ordinal)<graph.IndexOf("blend_vulkan",StringComparison.Ordinal)&&graph.Contains("hwupload=derive_device=cuda"),"CPU LUT precedes Plate");
            Must(graph.Contains("zscale=matrixin=bt709:matrix=gbr:rangein=tv:range=pc"),"CPU Plate LUT explicitly uses effective SDR source signal");
            var cpuStages=(System.Collections.IList)Read(req,"DirectStages");
            Must(String.Equals((string)Read(req,"WorkingDirectory"),(string)Read(cpuStages[0],"WorkingDirectory"),StringComparison.OrdinalIgnoreCase),"CPU LUT pair uses actual encode directory");
            Must(Directory.GetFiles((string)Read(req,"WorkingDirectory"),"__FGS_LUT_*.cube").Length>0,"Staged CPU cube exists in preview working directory");
            T("BridgeExecutionCore").GetMethod("CleanupTemporaryFiles",S).Invoke(null,new[]{req});
            s["FG_LUT_PROCESSING_MODE"]="GPU";
            Set(m,"VideoCodec","hevc");Set(m,"PixelFormat","yuv420p10le");Set(m,"FieldOrder","progressive");
            Set(m,"ColorRange","tv");Set(m,"ColorSpace","bt2020nc");Set(m,"ColorPrimaries","bt2020");
            foreach(string transfer in new[]{"smpte2084","arib-std-b67"}){
                Set(m,"ColorTransfer",transfer);
                foreach(string field in new[]{"progressive","","unknown","unspecified"}){
                Set(m,"FieldOrder",field);
                Set(m,"AvgFrameRate","19001/317");
                foreach(bool withLut in new[]{false,true}){
                    if(withLut)s["FG_LUT_PATH"]=cube;else s.Remove("FG_LUT_PATH");
                    Must((string)gate.Invoke(null,new[]{m,c,s})=="","HDR Plate admission "+transfer);
                    p=new object[]{root,input,m,s,c,null,""};
                    Must((bool)t.GetMethod("TryPrepare",S).Invoke(null,p),"HDR Plate plan: "+p[6]);
                    req=Read(p[5],"ExecutionRequest");args=(IList<string>)Read(req,"PixelGrainEncodeArguments");graph=args[args.IndexOf("-filter_complex")+1];
                    Must(graph.Contains("color_trc="+transfer)&&graph.Contains("bt2020nc")&&graph.Contains("blend_vulkan=all_mode=overlay:all_opacity=0.80")&&graph.Contains("hwupload=derive_device=cuda")&&!graph.Contains("hwdownload"),"HDR Plate graph "+graph);
                    Must(graph.IndexOf("setpts=PTS-STARTPTS",StringComparison.Ordinal)>=0&&graph.IndexOf("setpts=PTS-STARTPTS",StringComparison.Ordinal)<graph.IndexOf("blend_vulkan",StringComparison.Ordinal),"HDR Plate source PTS origin before blend");
                    Must(graph.Contains("lut_type=normalized")==withLut&&args[args.IndexOf("-color_trc")+1]==transfer&&args[args.IndexOf("-enc_time_base:v")+1]=="demux"&&args[args.IndexOf("-fps_mode:v")+1]=="passthrough","HDR Plate signal/LUT/clock");
                    var stages=(System.Collections.IList)Read(req,"DirectStages");
                    Must(stages.Count==2,"HDR Plate stage count");
                    if(transfer=="smpte2084")Must(((string)Read(stages[1],"StageText")).Contains("source-proven HDR OBU stream"),"HDR10 metadata writer");
                    T("BridgeExecutionCore").GetMethod("CleanupTemporaryFiles",S).Invoke(null,new[]{req});
                }
            }
            }
            Set(m,"ColorTransfer","bt709");Set(m,"ColorPrimaries","bt709");Set(m,"ColorSpace","bt709");Set(m,"ColorRange","tv");
            Set(m,"FieldOrder","");Set(m,"AvgFrameRate","24000/1001");
            object frame=New("CinematicFramePlan"),resize=New("ResizePlan");
            Set(frame,"ActiveWidth",1920);Set(frame,"ActiveHeight",1080);
            var hint=t.GetMethod("PlateHintRejection",S);
            string borderRoot=Path.Combine(root,"Utils","_FilmBorders");
            Directory.CreateDirectory(borderRoot);
            File.WriteAllText(Path.Combine(borderRoot,"cinema35_dark_1920x1080.png"),"plan only");
            string raw=Path.Combine(borderRoot,"cinema35_dark_1920x1080_rgba.raw");
            s["FG_FILM_BORDER_MODE"]="DARK_STATIC";s["FG_FILM_BORDER_EXPAND_PX"]="0";
            s.Remove("FG_LUT_PATH");
            foreach(bool wrongSize in new[]{false,true}){
                if(wrongSize)File.WriteAllBytes(raw,new byte[4]);
                string warning=(string)hint.Invoke(null,new[]{root,m,c,s,frame,resize});
                Must(warning.Contains("compatible GPU border texture"),"Overlay preflight must reject the missing or malformed raw texture");
                p=new object[]{root,input,m,s,c,null,""};
                Must(!(bool)t.GetMethod("TryPrepare",S).Invoke(null,p)&&warning==(string)p[6],"Overlay production rejection must match the hint");
            }
            using(var texture=File.Create(raw))texture.SetLength(1920L*1080*4);
            Must((string)hint.Invoke(null,new[]{root,m,c,s,frame,resize})=="","Overlay preflight must accept the correct texture size");
            File.Delete(raw);
            s["FG_FILM_BORDER_EXPAND_PX"]="48";
            Must((string)hint.Invoke(null,new[]{root,m,c,s,frame,resize})=="","Expand preflight must not require the Overlay raw texture");
            foreach(bool expand in new[]{false,true}){
                s["FG_FILM_BORDER_MODE"]="CLASSIC_WEAVE";s["FG_FILM_BORDER_EXPAND_PX"]=expand?"48":"0";
                if(expand){Set(m,"ColorTransfer","smpte2084");Set(m,"ColorPrimaries","bt2020");Set(m,"ColorSpace","bt2020nc");s["FG_LUT_PATH"]=cube;}else s.Remove("FG_LUT_PATH");
                p=new object[]{root,input,m,s,c,null,""};
                Must((bool)t.GetMethod("TryPrepare",S).Invoke(null,p),"Plate border prepare "+p[6]);
                req=Read(p[5],"ExecutionRequest");args=(IList<string>)Read(req,"PixelGrainEncodeArguments");graph=args[args.IndexOf("-filter_complex")+1];
                Must(graph.Contains("[1:v:0]")&&graph.Contains("[2:v:0]")&&graph.Contains("blend_vulkan")&&graph.Contains("prev_selected_pts")&&graph.Contains("[fgsfilm_gpu_video]")&&graph.Contains("hwupload=derive_device=cuda")&&!graph.Contains("hwdownload"),"Plate border GPU graph "+graph);
                Must(graph.Contains(expand?",split=2[basevk][fgsclock]":"[fgsfilm_clock_src];[fgsfilm_plate_src]hwupload[basevk]")&&graph.IndexOf("blend_vulkan",StringComparison.Ordinal)<graph.IndexOf("[fgsfilm_gpu_video]",StringComparison.Ordinal),"independent source clock");
                files=(IList<string>)Read(req,"OutputFiles");Must(files[0].Contains("_STR80")&&files[0].Contains("_FILMCLASSIC35")&&(files[0].Contains("_EXPNAT")==expand),"Plate border name");
                T("BridgeExecutionCore").GetMethod("CleanupTemporaryFiles",S).Invoke(null,new[]{req});
            }
            // Exercise the merge contract using the actual production Plate graph, not a synthetic graph.
            s["FG_HDR_POLICY"]="SDR";
            s.Remove("FG_LUT_PATH");
            foreach(bool expand in new[]{false,true}){
                s["FG_FILM_BORDER_MODE"]="CLASSIC_WEAVE";s["FG_FILM_BORDER_EXPAND_PX"]=expand?"48":"0";
                p=new object[]{root,input,m,s,c,null,""};
                Must((bool)t.GetMethod("TryPrepare",S).Invoke(null,p),"HDR-to-SDR Plate border prepare: "+p[6]);
                req=Read(p[5],"ExecutionRequest");
                var original=new List<string>((IList<string>)Read(req,"PixelGrainEncodeArguments"));
                string flags=(string)T("G04cLutCore").GetField("DirectDeviceFlags",S).GetRawConstantValue();
                string productionGraph=original[original.IndexOf("-filter_complex")+1];
                Must(productionGraph.Contains("[fgsfilm_gpu_video]")&&productionGraph.Contains(",hwupload=derive_device=cuda"),"actual Plate GPU border CUDA boundary: "+productionGraph);
                Must(original[original.IndexOf("-init_hw_device")+1].EndsWith(flags,StringComparison.Ordinal),"actual Plate device flags before merge");
                var merged=(IList<string>)T("SharedHdrPreprocessCore").GetMethod("MergeEncodeArguments",S).Invoke(null,new object[]{original,new List<string>{"-vf","null"},true,0.0,0.0,"NVIDIA GeForce RTX 4080",true});
                Must(merged[merged.IndexOf("-init_hw_device")+1].EndsWith(flags,StringComparison.Ordinal),"HDR merge preserves actual AV1 Plate border device flags: "+string.Join(" ",merged));
                T("BridgeExecutionCore").GetMethod("CleanupTemporaryFiles",S).Invoke(null,new[]{req});
            }
            s["FG_HDR_POLICY"]="PRESERVE";
            s["FG_FILM_BORDER_MODE"]="OFF";s["FG_FILM_BORDER_EXPAND_PX"]="0";
            Set(m,"ColorTransfer","arib-std-b67");
            Set(m,"FieldOrder","tt");
            Must((string)gate.Invoke(null,new[]{m,c,s})!="","explicit interlaced field order rejected");
            Set(m,"FieldOrder","progressive");
            s["FG_HDR_POLICY"]="SDR";Must((string)gate.Invoke(null,new[]{m,c,s})=="","HDR conversion admitted");s["FG_HDR_POLICY"]="PRESERVE";
            Set(m,"ColorTransfer","");Set(m,"ColorPrimaries","");Set(m,"ColorSpace","");Set(m,"PixelFormat","yuv420p");
            s.Remove("FG_LUT_PATH");
            s["FG_CINEMATIC_FRAME"]="1";s["FG_FRAME_MODE"]="CROP";s["FG_CROP_MARGINS"]="100,20,100,20";
            p=new object[]{root,input,m,s,c,null,""};
            Must((bool)t.GetMethod("TryPrepare",S).Invoke(null,p),"Crop Plate prepare: "+p[6]);
            req=Read(p[5],"ExecutionRequest");args=(IList<string>)Read(req,"PixelGrainEncodeArguments");graph=args[args.IndexOf("-filter_complex")+1];
            Must(graph.Contains("crop=w=1720:h=1040")&&graph.Contains("scale_vulkan=w=1720:h=1040")&&graph.IndexOf("crop=",StringComparison.Ordinal)<graph.IndexOf("blend_vulkan",StringComparison.Ordinal),"actual cropped geometry");
            T("BridgeExecutionCore").GetMethod("CleanupTemporaryFiles",S).Invoke(null,new[]{req});
            s.Remove("FG_CROP_MARGINS");s["FG_CINEMATIC_FRAME"]="0";
            Set(m,"Duration","");
            Must((string)gate.Invoke(null,new[]{m,c,s})!="","untimestamped input is rejected");
            Set(m,"FormatName","matroska,webm");
            Must((string)gate.Invoke(null,new[]{m,c,s})=="","unknown-duration SDR MKV Plate admission");
            p=new object[]{root,input,m,s,c,null,""};
            Must((bool)t.GetMethod("TryPrepare",S).Invoke(null,p),"unknown-duration Plate prepare: "+p[6]);
            req=Read(p[5],"ExecutionRequest");args=(IList<string>)Read(req,"PixelGrainEncodeArguments");
            graph=args[args.IndexOf("-filter_complex")+1];
            Must(!args.Contains("-t")&&!args.Contains("-shortest")&&args.Contains("-xerror")&&
                graph.Contains("overlay=x=main_w:shortest=1:format=yuv420p10")&&
                graph.IndexOf("overlay=x=main_w",StringComparison.Ordinal)<graph.IndexOf("blend_vulkan",StringComparison.Ordinal)&&
                graph.Contains("hwupload=derive_device=cuda"),"source-bounded Plate production graph");
            T("BridgeExecutionCore").GetMethod("CleanupTemporaryFiles",S).Invoke(null,new[]{req});
            foreach(string key in new[]{"FG_CINEMATIC_FRAME","FG_SVP_INTERPOLATE","FG_GPU_DECODE"}){
                s[key]="1";
                Must((string)gate.Invoke(null,new[]{m,c,s})!="","unknown-duration Plate must reject "+key);
                s.Remove(key);
            }
            s["FG_CONTAINER"]="MP4";Must((string)gate.Invoke(null,new[]{m,c,s})!="","unknown-duration MP4 remains unqualified");
            s["FG_CONTAINER"]="MKV";Set(m,"Duration","4");
        } finally {Directory.Delete(root,true);}
        Console.WriteLine("AV1 Grain Plate production contract PASS (no physical GPU)");
    }
}
'@
[Av1PlateAudit]::Run((Resolve-Path -LiteralPath $Exe).Path)
