param([string]$Exe=(Join-Path $PSScriptRoot '..\..\FilmGrain_Studio.exe'))
$ErrorActionPreference='Stop'
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
public static class G06cAudit {
    const BindingFlags F=BindingFlags.NonPublic|BindingFlags.Static;
    static void Must(bool b,string s){if(!b)throw new Exception(s);}
    static void Set(object o,string n,object v){o.GetType().GetField(n).SetValue(o,v);}
    static void Prop(object o,string n,object v){o.GetType().GetProperty(n).SetValue(o,v,null);}
    public static void Run(string exe){
        var a=Assembly.LoadFrom(exe);const string ns="FilmGrainStudioPreview.";
        var t=a.GetType(ns+"G06cHdrCore",true);var h=a.GetType(ns+"SharedHdrPreprocessCore",true);
        var clock=a.GetType(ns+"SharedOrdinaryTimelineCore",true);
        object m=Activator.CreateInstance(a.GetType(ns+"MediaProbeInfo",true),true);
        Set(m,"HasVideo",true);Set(m,"Width",3840);Set(m,"Height",1608);Set(m,"FieldOrder","progressive");
        Set(m,"ColorSpace","bt2020nc");Set(m,"ColorRange","tv");Set(m,"ColorTransfer","smpte2084");Set(m,"ColorPrimaries","bt2020");Set(m,"PixelFormat","yuv420p10le");
        object c=Activator.CreateInstance(a.GetType(ns+"HardwareCapabilitySnapshot",true),true);
        Prop(c,"Ready",true);Prop(c,"HevcAvailable",true);Prop(c,"VulkanP010CudaHevcAvailable",true);Prop(c,"GpuName","NVIDIA GeForce RTX 4080");
        var s=new Dictionary<string,string>{{"FG_MODE","HEVC"},{"FG_GRAIN_ENABLED","1"},{"FG_GRAIN_ENGINE","NATIVE"},{"FG_FPS_MODE","SOURCE"},{"FG_HDR_POLICY","SDR"}};
        Func<bool> ok=delegate{return (bool)t.GetMethod("RouteEligible",F).Invoke(null,new object[]{m,c,s});};
        Must(ok(),"HDR Plate route rejected");
        foreach(var kv in new Dictionary<string,string>{{"FG_MODE","H264"},{"FG_HDR_POLICY","PRESERVE"},{"FG_SVP_INTERPOLATE","1"},{"FG_GPU_DECODE","1"},{"FG_HWD_BACKEND","cuda"},{"FG_FPS_MODE","AUTO"},{"FG_GRAIN_ENGINE","FGSIM"},{"FG_CINEMATIC_FRAME","1"},{"FG_SUBTITLE","1"},{"FG_FILM_BORDER_MODE","ON"},{"FG_COLOR_ENABLED","1"},{"FG_PRE_BILATERAL_ENABLED","true"},{"FG_RESIZE_MODE","1080"},{"FG_LUT_PATH","a.cube"},{"FG_TONEMAP_ALGO","mobius"}}){
            string old;bool had=s.TryGetValue(kv.Key,out old);s[kv.Key]=kv.Value;Must(!ok(),"Unverified route admitted: "+kv.Key);if(had)s[kv.Key]=old;else s.Remove(kv.Key);
        }
        foreach(string name in new[]{"NVIDIA GeForce RTX 4080","NVIDIA T600","NVIDIA GeForce RTX 3060"}){
            Prop(c,"GpuName",name);Prop(c,"VulkanP010CudaHevcAvailable",false);Must(!ok(),"Missing interop evidence admitted: "+name);
            Prop(c,"VulkanP010CudaHevcAvailable",true);Must(ok(),"Capable device excluded: "+name);
        }
        Prop(c,"GpuName","AMD Radeon");Must(!ok(),"Non-NVIDIA adapter admitted");
        Prop(c,"GpuName","NVIDIA T600");Prop(c,"HevcAvailable",false);Must(!ok(),"Unavailable HEVC admitted");Prop(c,"HevcAvailable",true);
        Prop(c,"Ready",false);Must(!ok(),"Pending capabilities admitted");Prop(c,"Ready",true);
        Prop(c,"GpuName","NVIDIA GeForce RTX 4080");
        Set(m,"FieldOrder","tt");Must(!ok(),"Interlaced admitted");Set(m,"FieldOrder","progressive");
        s["FG_GRAIN_ENABLED"]="0";Must(ok(),"No Plate rejected");
        // R01h: cover newly admitted source formats, signal and geometry before upload.
        foreach(string range in new[]{"tv","pc"})
        foreach(string format in new[]{"yuv420p","yuv420p10le","p010le","yuv420p12le"})
        foreach(string sar in new[]{"1:1","4:3"}){
            Set(m,"ColorRange",range);Set(m,"PixelFormat",format);Set(m,"SampleAspectRatio",sar);
            Must(ok(),"HDR source gate: "+range+"/"+format+"/"+sar);
        }
        Set(m,"ColorRange","unknown");Must(!ok(),"Unknown HDR range admitted");
        Set(m,"ColorRange","pc");
        foreach(string format in new[]{"yuv422p10le","yuv444p10le","yuv420p16le"}){
            Set(m,"PixelFormat",format);Must(!ok(),"Unverified HDR format admitted: "+format);
        }
        Set(m,"PixelFormat","yuv420p10le");
        Set(m,"ColorSpace","bt709");Must(!ok(),"Non-BT.2020 matrix admitted");
        Set(m,"ColorSpace","bt2020nc");Set(m,"ColorPrimaries","bt709");Must(!ok(),"Non-BT.2020 primaries admitted");
        Set(m,"ColorPrimaries","bt2020");Set(m,"ColorRange","tv");Set(m,"SampleAspectRatio","1:1");
        string source=@"H:\Tester & ( ) ^ % ! -=\source.mkv";
        foreach(string range in new[]{"tv","pc"})
        foreach(string transfer in new[]{"smpte2084","arib-std-b67"})
        foreach(string curve in new[]{"hable","spline","bt.2390"})
        foreach(bool tuned in new[]{false,true})
        foreach(int plate in new[]{0,1,2}){
            Set(m,"ColorTransfer",transfer);Set(m,"ColorRange",range);
            Set(m,"SampleAspectRatio",range=="pc"?"4:3":"1:1");Set(m,"PixelFormat",range=="pc"?"yuv420p":"yuv420p10le");
            string options=!tuned?"":curve=="hable"?"100:200:0:8:120":curve=="spline"?"150:80:100:8:120":"150:100:8:120";
            var tone=(List<string>)h.GetMethod("BuildTunedToSdr",F).Invoke(null,new object[]{source,"unused.mkv",m,curve,false,"",options});
            if(curve=="hable")tone=(List<string>)h.GetMethod("BuildTunedGpuArguments",F).Invoke(null,new object[]{tone,options,curve});
            string hdr=tone[tone.IndexOf("-vf")+1];
            string g=plate==0?"[0:v:0]format=p010le,format=p010le[vout]":
                "[0:v:0]format=p010le,setpts=PTS-STARTPTS,hwupload[basevk];[1:v:0]fps=24000/1001,format=p010le,setpts=PTS-STARTPTS,hwupload"+
                (plate==2?",scale_vulkan=w=3840:h=1608:scaler=bilinear":"")+"[grainvk];[basevk][grainvk]blend_vulkan=all_mode=overlay:all_opacity=0.35,hwdownload,format=p010le,format=p010le[vout]";
            var args=new List<string>();if(plate!=0)args.AddRange(new[]{"-init_hw_device","vulkan=vk:NVIDIA","-filter_hw_device","vk"});
            args.AddRange(new[]{"-i",source,"-filter_complex",g,"-map","[vout]","-c:v","hevc_nvenc","-pix_fmt","p010le","-r","24000/1001","-fps_mode:v","cfr","output.mkv"});
            List<string> merged;
            if(plate==0){
                merged=(List<string>)h.GetMethod("MergeHevcArguments",F).Invoke(null,new object[]{args,tone});
                merged=(List<string>)clock.GetMethod("Build",F).Invoke(null,new object[]{merged,source,0.5d,0.32d});
            }else merged=(List<string>)h.GetMethod("MergeEncodeArguments",F).Invoke(null,new object[]{args,tone,false,0.5d,0.32d,"NVIDIA",true});
            Must((bool)t.GetMethod("TryApply",F).Invoke(null,new object[]{merged,plate!=0}),"Direct graph not applied");
            string actual=merged[merged.IndexOf("-filter_complex")+1];
            Must(!actual.Contains("hwdownload")&&!merged.Contains("-pix_fmt")&&!merged.Contains("-r"),"CPU format / clock boundary");
            Must(actual.Contains("hwupload=derive_device=cuda")&&actual.Contains("0.32/TB")&&merged.Contains("-0.5"),"CUDA or timeline missing");
            Must(actual.Contains("MASTERING_DISPLAY_METADATA")&&actual.Contains("CONTENT_LIGHT_LEVEL")&&actual.Contains("color_trc=bt709"),"SDR metadata cleanup missing");
            string expected=hdr.Substring(hdr.IndexOf("libplacebo="),hdr.IndexOf(",hwdownload",StringComparison.Ordinal)-hdr.IndexOf("libplacebo="));
            Must(actual.Contains(expected),"Tone options changed");
            Must(actual.StartsWith("[0:v:0]setparams=range="+range+":color_primaries=bt2020:color_trc="+transfer+":colorspace=bt2020nc,format=p010le,hwupload,libplacebo="),"HDR input signal/P010 conversion changed");
            Must(actual.Contains(":color_trc=bt709:range=tv:format=p010le:")&&!actual.Contains("setsar=")&&!actual.Contains("normalize_sar=1"),"SDR output signal or SAR changed");
            Must(merged[merged.LastIndexOf("-color_range")+1]=="tv"&&merged[merged.LastIndexOf("-colorspace")+1]=="bt709","Output SDR tags changed");
            Must(actual.Contains("scale_vulkan=")==(plate==2)&&actual.Contains("select='isnan(prev_selected_pts)+gt(pts,prev_selected_pts)'")==(plate!=0),"Scale/EOF selection changed");
            Must(merged.Count(x=>x=="-init_hw_device")==1&&merged[merged.IndexOf("-init_hw_device")+1].EndsWith(",disable_multiplane=1,disable_host_image_copy=1"),"Device flags missing");
        }
        var cpu=new List<string>{"-filter_complex","[0:v:0]format=p010le[vout]","-pix_fmt","p010le"};
        var before=string.Join(" ",cpu);Must(!(bool)t.GetMethod("TryApply",F).Invoke(null,new object[]{cpu,false})&&before==string.Join(" ",cpu),"CPU fallback modified");
        Console.WriteLine("PASS G06c 72 direct graph combinations, route guards, CUDA format, HDR metadata, shared clock, fallback.");
    }
}
'@
[G06cAudit]::Run((Resolve-Path -LiteralPath $Exe).Path)
