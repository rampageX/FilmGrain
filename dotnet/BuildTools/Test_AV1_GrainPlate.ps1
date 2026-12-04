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
            File.WriteAllText(Path.Combine(root,"FilmGrain_Config.ini"),"FFMPEG_DIR="+root);
            File.WriteAllText(Path.Combine(root,"ffmpeg.exe"),"plan only");
            File.WriteAllText(Path.Combine(root,"ffprobe.exe"),"plan only");
            string input=Path.Combine(root,"source & ( ) ^ % ! \u6d4b\u8bd5.mp4");File.WriteAllText(input,"plan only");
            string plate=Path.Combine(root,"grain & ( ) ^ % ! \u6d4b\u8bd5.mov");File.WriteAllText(plate,"plan only");
            s["FG_HEVC_GRAIN_PATH"]=plate;s["FG_HEVC_GRAIN_TAG"]="TestPlate";
            object[] p={root,input,m,s,c,null,""};
            Must((bool)t.GetMethod("TryPrepare",S).Invoke(null,p),"Native prepare: "+p[6]);
            object req=Read(p[5],"ExecutionRequest");
            var args=(IList<string>)Read(req,"PixelGrainEncodeArguments");
            string graph=args[args.IndexOf("-filter_complex")+1];
            Must(graph.Contains("[1:v:0]fps=24000/1001")&&graph.Contains("blend_vulkan=all_mode=overlay:all_opacity=0.80")&&graph.Contains("prev_selected_pts")&&graph.Contains("hwupload=derive_device=cuda")&&!graph.Contains("hwdownload"),"production Vulkan Plate graph");
            Must(args.Contains(input)&&args.Contains(plate)&&args.Contains("av1_nvenc")&&!args.Contains("-pix_fmt"),"actual production inputs / encoder");
            Must(((string)Read(req,"PixelGrainFullFilter")).Contains("hwdownload,format=p010le"),"CPU-readable comparison graph");
            Must(((string)Read(req,"PixelGrainCleanFilter")).Contains("format=p010le"),"clean comparison graph");
            var files=(IList<string>)Read(req,"OutputFiles");Must(files[0].Contains("_FG_TestPlate_STR80"),"filename");
            T("BridgeExecutionCore").GetMethod("CleanupTemporaryFiles",S).Invoke(null,new[]{req});
        } finally {Directory.Delete(root,true);}
        Console.WriteLine("AV1 Grain Plate production contract PASS (no physical GPU)");
    }
}
'@
[Av1PlateAudit]::Run((Resolve-Path -LiteralPath $Exe).Path)
