param([string]$Exe=(Join-Path $PSScriptRoot '..\..\FilmGrain_Studio.exe'))
$ErrorActionPreference='Stop'
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
public static class G04cAudit {
    static void Must(bool v,string msg){if(!v)throw new Exception(msg);}
    static void Set(object o,string n,object v){o.GetType().GetField(n).SetValue(o,v);}
    static void Prop(object o,string n,object v){o.GetType().GetProperty(n).SetValue(o,v,null);}
    public static void Run(string exe){
        Assembly a=Assembly.LoadFrom(exe);
        Type t=a.GetType("FilmGrainStudioPreview.G04cLutCore",true);
        BindingFlags f=BindingFlags.NonPublic|BindingFlags.Static;
        MethodInfo route=t.GetMethod("RouteEligible",f),cube=t.GetMethod("TryCanonicalCube",f),graph=t.GetMethod("NormalizedFilter",f),direct=t.GetMethod("PlateDirectGraph",f);
        object m=Activator.CreateInstance(a.GetType("FilmGrainStudioPreview.MediaProbeInfo",true),true);
        Set(m,"HasVideo",true);Set(m,"Width",3840);Set(m,"Height",2160);Set(m,"FieldOrder","progressive");
        Set(m,"ColorSpace","bt709");Set(m,"ColorRange","tv");Set(m,"ColorTransfer","bt709");Set(m,"ColorPrimaries","bt709");Set(m,"PixelFormat","yuv420p10le");
        object c=Activator.CreateInstance(a.GetType("FilmGrainStudioPreview.HardwareCapabilitySnapshot",true),true);
        Prop(c,"Ready",true);Prop(c,"HevcAvailable",true);Prop(c,"VulkanP010CudaHevcAvailable",true);Prop(c,"GpuName","NVIDIA GeForce RTX 4080");
        var s=new Dictionary<string,string>{{"FG_MODE","HEVC"},{"FG_GRAIN_ENABLED","1"},{"FG_GRAIN_ENGINE","NATIVE"},{"FG_FPS_MODE","SOURCE"}};
        Func<bool> ok=delegate{return (bool)route.Invoke(null,new object[]{m,c,s});};Must(ok(),"Valid Plate excluded");
        foreach(var kv in new Dictionary<string,string>{{"FG_MODE","H264"},{"FG_SVP_INTERPOLATE","1"},{"FG_GPU_DECODE","1"},{"FG_FPS_MODE","AUTO"},{"FG_GRAIN_ENGINE","FGSIM"},{"FG_CINEMATIC_FRAME","1"},{"FG_SUBTITLE","1"},{"FG_FILM_BORDER_MODE","ON"},{"FG_COLOR_ENABLED","1"},{"FG_PRE_BILATERAL_ENABLED","true"},{"FG_RESIZE_MODE","WIDTH"}}){
            string old;bool had=s.TryGetValue(kv.Key,out old);s[kv.Key]=kv.Value;Must(!ok(),"Protected route admitted: "+kv.Key);if(had)s[kv.Key]=old;else s.Remove(kv.Key);
        }
        Set(m,"ColorTransfer","smpte2084");Must(!ok(),"HDR admitted");Set(m,"ColorTransfer","bt709");
        Set(m,"ColorRange","pc");Must(ok(),"Full range Plate LUT excluded");Set(m,"ColorRange","tv");
        foreach(string name in new[]{"NVIDIA GeForce RTX 4080","NVIDIA T600","NVIDIA GeForce RTX 3060"}){
            Prop(c,"GpuName",name);Prop(c,"VulkanP010CudaHevcAvailable",false);Must(!ok(),"Missing interop evidence admitted: "+name);
            Prop(c,"VulkanP010CudaHevcAvailable",true);Must(ok(),"Capable device excluded: "+name);
        }
        Prop(c,"GpuName","AMD Radeon");Must(!ok(),"Non-NVIDIA adapter admitted");
        Prop(c,"GpuName","NVIDIA T600");Prop(c,"HevcAvailable",false);Must(!ok(),"Unavailable HEVC admitted");Prop(c,"HevcAvailable",true);
        Prop(c,"Ready",false);Must(!ok(),"Pending capabilities admitted");Prop(c,"Ready",true);
        Prop(c,"GpuName","NVIDIA GeForce RTX 4080");
        MethodInfo transport=t.GetMethod("PlateTransportEligible",f);
        Func<bool> plateOk=delegate{return (bool)transport.Invoke(null,new object[]{m,c,s});};
        foreach(string range in new[]{"tv","pc","","unknown"})
        foreach(string matrix in new[]{"bt709","smpte170m","","unknown"}){
            Set(m,"ColorRange",range);Set(m,"ColorSpace",matrix);
            Must(plateOk(),"Pure Plate metadata gate: "+range+"/"+matrix);
            Must(ok()==(matrix!="smpte170m"),"Default SDR / known BT.601 guard mismatch");
        }
        Set(m,"ColorRange","pc");Set(m,"ColorSpace","bt709");
        Set(m,"PixelFormat","yuvj420p");Must(plateOk(),"Full-range legacy 420 Plate excluded");Must(ok(),"Legacy full-range LUT+Plate excluded");
        s["FG_LUT_PATH"]="test.cube";Must(!plateOk(),"Missing PC LUT file must not predict direct");s.Remove("FG_LUT_PATH");
        Set(m,"PixelFormat","yuv444p");Must(!plateOk(),"Unverified 444 admitted");
        Set(m,"PixelFormat","yuv420p10le");
        s["FG_PIXEL_GRAIN_STRENGTH"]="50";Must(plateOk(),"Retired pixel-strength state must not alter route");s.Remove("FG_PIXEL_GRAIN_STRENGTH");
        Prop(c,"GpuName","NVIDIA T600");Must(plateOk(),"Capable T600 Plate excluded");Prop(c,"VulkanP010CudaHevcAvailable",false);Must(!plateOk(),"Missing Plate interop evidence admitted");Prop(c,"VulkanP010CudaHevcAvailable",true);Prop(c,"GpuName","NVIDIA GeForce RTX 4080");
        Set(m,"SampleAspectRatio","4:3");Must(plateOk(),"Pure Plate non-square SAR excluded");
        Set(m,"ColorRange","tv");Set(m,"ColorSpace","bt709");Must(ok(),"Non-square SAR excluded from LUT");
        s["FG_LUT_PATH"]="test.cube";Must(plateOk(),"TV LUT + non-square SAR excluded");s.Remove("FG_LUT_PATH");Set(m,"SampleAspectRatio","1:1");
        Set(m,"ColorTransfer","smpte2084");Must(!plateOk(),"HDR admitted");Set(m,"ColorTransfer","bt709");
        Set(m,"ColorRange","tv");Set(m,"ColorSpace","bt709");
        s["FG_GRAIN_ENABLED"]="0";Must(!plateOk(),"Disabled Plate admitted");Must(ok(),"LUT only excluded");
        MethodInfo wants=t.GetMethod("WantsGpu",f);Must((bool)wants.Invoke(null,new object[]{s}),"GPU not default");
        s["FG_LUT_PROCESSING_MODE"]="CPU";Must(!(bool)wants.Invoke(null,new object[]{s}),"CPU override ignored");
        string path=Path.Combine(Path.GetTempPath(),"G04c & (test) ^ % ! "+Guid.NewGuid().ToString("N")+".cube");
        try{
            string data="LUT_3D_SIZE 2\n0 0 0\n0 0 0\n0 0 0\n0 0 0\n0 0 0\n0 0 0\n0 0 0\n0 0 0\n";
            File.WriteAllText(path,data);object[] args={path,25,""};Must((bool)cube.Invoke(null,args),"Standard LUT rejected");
            s["FG_LUT_PATH"]=path;s["FG_GRAIN_ENABLED"]="1";Set(m,"ColorRange","pc");
            Set(m,"ColorSpace","smpte170m");Must(!plateOk(),"601 CPU LUT must not predict direct");
            s["FG_LUT_PROCESSING_MODE"]="GPU";
            foreach(string sourceRange in new[]{"tv","pc"}){
                Set(m,"ColorRange",sourceRange);Must(ok()&&plateOk(),"R16b canonical 601 LUT + Plate must predict direct");
                s["FG_GRAIN_ENGINE"]="PROCEDURAL";Must(!ok()&&!plateOk(),"R16b non-Plate admitted");s["FG_GRAIN_ENGINE"]="NATIVE";
            }
            Set(m,"ColorSpace","bt709");Set(m,"ColorRange","pc");s["FG_LUT_PROCESSING_MODE"]="CPU";
            Must(!plateOk(),"PC CPU LUT must not predict direct");s["FG_LUT_PROCESSING_MODE"]="GPU";Must(plateOk(),"PC canonical GPU LUT must predict direct");
            s.Remove("FG_LUT_PATH");s["FG_GRAIN_ENABLED"]="0";Set(m,"ColorRange","tv");s["FG_LUT_PROCESSING_MODE"]="CPU";
            Must(((string)args[2]).Contains("0.7500000000 0.7500000000 0.7500000000"),"Node strength mismatch");
            File.WriteAllText(path,data.Replace("0 0 0","1.1 0 0"));Must(!(bool)cube.Invoke(null,args),"Out-of-range nodes admitted");
            File.WriteAllText(path,"LUT_1D_SIZE 2\n"+data);Must(!(bool)cube.Invoke(null,args),"Compound LUT admitted");
            File.WriteAllText(path,"DOMAIN_MIN -1 0 0\n"+data);Must(!(bool)cube.Invoke(null,args),"Nonstandard domain admitted");
        }finally{File.Delete(path);}
        string g=(string)graph.Invoke(null,new object[]{"stage.cube",m});Must(g.Contains("lut_type=normalized:format=p010le:colorspace=bt709:range=limited")&&g.Contains("setparams=range=limited")&&g.EndsWith("peak_detect=0:dithering=none"),"TV graph changed");
        Set(m,"ColorRange","pc");Must(ok(),"Tagged PC standalone LUT excluded");
        string pc=(string)graph.Invoke(null,new object[]{"stage.cube",m});
        Must(pc==g.Replace("range=limited","range=full"),"PC graph changed more than range");
        string[] colorArgs=(string[])t.GetMethod("OutputColorArgs",f).Invoke(null,new object[]{m});
        Must(string.Join(" ",colorArgs)=="-color_range pc -color_primaries bt709 -color_trc bt709 -colorspace bt709","PC output labels");
        Must(((string)t.GetMethod("DisplayRgbFilter",f).Invoke(null,new object[]{m})).Contains("in_range=pc:out_range=pc"),"PC preview display range");
        s["FG_LUT_PROCESSING_MODE"]="GPU";
        foreach(string matrix in new[]{"smpte170m","bt470bg"})foreach(string range in new[]{"tv","pc"})foreach(string tag in new[]{matrix,"bt709","","unknown","unspecified"}){
            Set(m,"ColorSpace",matrix);Set(m,"ColorRange",range);Set(m,"ColorPrimaries",tag);Set(m,"ColorTransfer",tag);
            string effective=tag==matrix?matrix:"bt709",levels=range=="pc"?"full":"limited";
            Must(ok(),"BT.601 standalone excluded "+matrix+"/"+range+"/"+tag);
            s["FG_GRAIN_ENABLED"]="1";Must(!ok(),"Unvalidated BT.601 Plate admitted");s["FG_GRAIN_ENABLED"]="0";
            string normal=(string)graph.Invoke(null,new object[]{"stage.cube",m});
            Must(normal.Contains("setparams=range="+levels+":color_primaries="+effective+":color_trc="+effective+":colorspace="+matrix)&&
                normal.Contains("lut_type=normalized:format=p010le:colorspace="+matrix+":range="+levels+":color_primaries="+effective+":color_trc="+effective),"BT.601 source domain graph");
            Must(string.Join(" ",(string[])t.GetMethod("OutputColorArgs",f).Invoke(null,new object[]{m}))==
                "-color_range "+range+" -color_primaries "+effective+" -color_trc "+effective+" -colorspace "+matrix,"BT.601 source domain labels");
            Must(((string)t.GetMethod("DisplayRgbFilter",f).Invoke(null,new object[]{m})).Contains("matrixin="+matrix+":matrix=709:primariesin="+effective+":primaries=709:transferin="+effective+":transfer=709"),"BT.601 display conversion");
            Set(m,"FieldOrder","unknown");Must(ok(),"Unknown field order excluded");Set(m,"FieldOrder","tt");Must(!ok(),"Unvalidated interlaced admitted");Set(m,"FieldOrder","progressive");
        }
        Set(m,"ColorTransfer","smpte2084");Must(!ok(),"PQ admitted");
        Set(m,"ColorTransfer","bt709");Set(m,"ColorPrimaries","bt2020");Must(!ok(),"Unvalidated wide gamut admitted");
        Set(m,"ColorPrimaries","bt709");Set(m,"ColorSpace","bt709");Set(m,"ColorRange","tv");
        s["FG_LUT_PROCESSING_MODE"]="CPU";
        foreach(string missing in new[]{"","unknown","unspecified"}){
            Set(m,"ColorSpace",missing);Set(m,"ColorRange",missing);Set(m,"ColorPrimaries",missing);Set(m,"ColorTransfer",missing);Must(ok(),"Untagged SDR excluded");
            string unknown=(string)graph.Invoke(null,new object[]{"stage.cube",m});Must(unknown.EndsWith(g)&&unknown.StartsWith("setparams=range=limited"),"Untagged GPU interpretation differs");
            string notice=(string)t.GetMethod("DefaultsDiagnostic",f).Invoke(null,new object[]{m});Must(notice.Contains("color_range=tv")&&notice.Contains("color_space=bt709")&&notice.Contains("color_primaries=bt709")&&notice.Contains("color_transfer=bt709"),"Missing diagnostic");
            Set(m,"ColorRange","pc");Must(ok(),"PC with missing color tags excluded");
            Must(((string)graph.Invoke(null,new object[]{"stage.cube",m})).EndsWith(pc),"Untagged PC graph");
        }
        Set(m,"ColorRange","");Set(m,"PixelFormat","yuvj420p");Must((string)t.GetMethod("RangeCode",f).Invoke(null,new object[]{m})=="pc","Legacy format range interpretation");Must(ok(),"Legacy full-range standalone LUT excluded");
        Set(m,"ColorRange","tv");Must(!ok(),"Contradictory explicit TV yuvj admitted");Set(m,"ColorRange","pc");Set(m,"SampleAspectRatio","4:3");Must(ok(),"Legacy PC SAR4:3 LUT excluded");
        Must(((string)graph.Invoke(null,new object[]{"stage.cube",m})).EndsWith(pc),"Legacy PC graph differs");Set(m,"SampleAspectRatio","1:1");Set(m,"PixelFormat","yuv420p10le");
        Set(m,"ColorSpace","bt709");Set(m,"ColorRange","pc");Set(m,"ColorPrimaries","bt709");Set(m,"ColorTransfer","bt709");
        Must((string)t.GetMethod("DefaultsDiagnostic",f).Invoke(null,new object[]{m})=="","False missing diagnostic");
        string d=(string)direct.Invoke(null,new object[]{"[basevk][grainvk]blend_vulkan=all_mode=overlay,hwdownload,format=p010le,format=p010le[vout]"});
        Must(d.EndsWith(",hwupload=derive_device=cuda[vout]")&&!d.Contains("hwdownload"),"Plate direct tail changed");
        Must((string)t.GetField("DirectDeviceFlags",f).GetRawConstantValue()==",disable_multiplane=1,disable_host_image_copy=1","Vulkan flags changed");
        Type native=a.GetType("FilmGrainStudioPreview.NativeHardwareProbe",true);
        string[] probe=(string[])native.GetMethod("BuildP010CudaHevcProbe",f).Invoke(null,null);
        string probeArgs=string.Join(" ",probe);
        Must(probeArgs.Contains("testsrc2=size=1280x720:rate=30")&&probeArgs.Contains(",disable_multiplane=1,disable_host_image_copy=1")&&probeArgs.Contains("format=p010le,hwupload,scale_vulkan=w=640:h=360,hwupload=derive_device=cuda")&&probeArgs.Contains("-c:v hevc_nvenc -gpu 0 -profile:v main10")&&!probeArgs.Contains("hwdownload")&&!probeArgs.Contains("-pix_fmt"),"Capability probe is not GPU P010 -> CUDA Main10");
        Console.WriteLine("PASS G04c route, standard CUBE, strength, graph, capability and guard contracts; GPU acceptance pending.");
    }
}
'@
[G04cAudit]::Run((Resolve-Path -LiteralPath $Exe).Path)
