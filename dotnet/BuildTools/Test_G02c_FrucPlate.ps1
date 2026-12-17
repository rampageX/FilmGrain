param([string]$Exe=(Join-Path $PSScriptRoot '..\..\FilmGrain_Studio.exe'))
$ErrorActionPreference='Stop'
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
public static class G02cAudit {
    const BindingFlags F=BindingFlags.NonPublic|BindingFlags.Static;
    const BindingFlags M=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
    const string Flags=",disable_multiplane=1,disable_host_image_copy=1";
    const string Cuda=",hwupload=derive_device=cuda";
    static void Must(bool b,string msg){if(!b)throw new Exception(msg);}
    static void Set(object o,string n,object v){o.GetType().GetField(n,M).SetValue(o,v);}
    static void Prop(object o,string n,object v){o.GetType().GetProperty(n,M).SetValue(o,v,null);}
    static string Graph(List<string> a){return a[a.IndexOf("-filter_complex")+1];}
    static List<string> Args(string input,string graph){return new List<string>{"-init_hw_device","vulkan=vk:NVIDIA","-filter_hw_device","vk","-i",input,"-stream_loop","-1","-t","6","-i",@"D:\Film_Grain\颗粒 & ( ) ^ % !.mov","-filter_complex",graph,"-map","[vout]","-map","0:a?","-c:v","hevc_nvenc","-pix_fmt","p010le","-profile:v","main10","-fps_mode:v","passthrough","-t","6","-c:a","copy","out.mkv"};}
    static void Signal(object m,string transfer){Set(m,"ColorTransfer",transfer);Set(m,"ColorPrimaries",transfer=="bt709"?"bt709":"bt2020");Set(m,"ColorSpace",transfer=="bt709"?"bt709":"bt2020nc");}
    public static void Run(string exe){
        var a=Assembly.LoadFrom(exe);const string ns="FilmGrainStudioPreview.";
        var t=a.GetType(ns+"G02cFrucPlateCore",true);var fruc=a.GetType(ns+"SharedFrucCore",true);var h=a.GetType(ns+"SharedHdrPreprocessCore",true);var hevc=a.GetType(ns+"NativeHevcCore",true);
        var select=t.GetMethod("Route",F);var apply=t.GetMethod("Apply",F);
        object m=Activator.CreateInstance(a.GetType(ns+"MediaProbeInfo",true),true);
        Set(m,"HasVideo",true);Set(m,"Width",3840);Set(m,"Height",2160);Set(m,"FieldOrder","progressive");Set(m,"AvgFrameRate","24000/1001");Set(m,"ColorRange","tv");Set(m,"PixelFormat","yuv420p10le");Signal(m,"bt709");
        object c=Activator.CreateInstance(a.GetType(ns+"HardwareCapabilitySnapshot",true),true);
        Prop(c,"Ready",true);Prop(c,"HevcAvailable",true);Prop(c,"GpuName","NVIDIA GeForce RTX 4080");Prop(c,"FrucReady",true);Prop(c,"FrucAvailable",true);Prop(c,"FrucPerf","medium");Prop(c,"FrucGrid","auto");Prop(c,"FrucEvidence","grid_supported=1,2,4");
        var s=new Dictionary<string,string>{{"FG_MODE","HEVC"},{"FG_GRAIN_ENABLED","1"},{"FG_GRAIN_ENGINE","NATIVE"},{"FG_FPS_MODE","SOURCE"},{"FG_HDR_POLICY","PRESERVE"},{"FG_SVP_INTERPOLATE","1"},{"FG_INTERPOLATION_ENGINE","FRUC"},{"FG_FRUC_PERF","medium"},{"FG_FRUC_GRID","auto"},{"FG_INTERPOLATION_TARGET_FPS","2x"}};
        Func<int> route=delegate{return (int)select.Invoke(null,new object[]{m,c,s,3840,2160});};
        var fpsChoice=a.GetType(ns+"FrameRateChoiceCore",true);
        var preference=fpsChoice.GetMethod("Preference",F);
        var display=fpsChoice.GetMethod("DisplayIndex",F);
        var execution=fpsChoice.GetMethod("ExecutionMode",F);
        foreach(int chosen in new[]{0,1}){
            int saved=(int)preference.Invoke(null,new object[]{chosen});
            Must((int)display.Invoke(null,new object[]{saved,true})==0,"Forced FPS display");
            Must((int)display.Invoke(null,new object[]{saved,false})==chosen,"Ordinary FPS choice lost");
            Must((string)execution.Invoke(null,new object[]{saved,true})=="AUTO","Interpolation effective FPS changed");
            Must((string)execution.Invoke(null,new object[]{saved,false})==(chosen==1?"SOURCE":"AUTO"),"Queue ordinary FPS choice lost");
        }
        Must((int)preference.Invoke(null,new object[]{-1})==1,"Invalid preference default");
        var hint=t.GetMethod("HintProbeCurrent",F);
        string ffmpeg=@"E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe";
        Prop(c,"FrucFfmpegPath",ffmpeg);
        Func<bool> current=delegate{return (bool)hint.Invoke(null,new object[]{c,s,ffmpeg});};
        Must(current(),"Current FRUC probe ignored");
        Prop(c,"FrucReady",false);Must(!current(),"Pending FRUC probe shown as current");Prop(c,"FrucReady",true);
        Prop(c,"FrucFfmpegPath",@"E:\Other\ffmpeg.exe");Must(!current(),"Stale FRUC tool shown as current");Prop(c,"FrucFfmpegPath",ffmpeg);
        s["FG_FRUC_PERF"]="slow";Must(!current(),"Stale FRUC perf shown as current");s["FG_FRUC_PERF"]="medium";
        s["FG_FRUC_GRID"]="4";Must(!current(),"Stale FRUC grid shown as current");s["FG_FRUC_GRID"]="auto";
        Prop(c,"FrucAvailable",false);Must(current(),"Unavailable current probe should retain its identity");Prop(c,"FrucAvailable",true);
        var nv=a.GetType(ns+"NvencInterpolationCore",true);
        var ai=nv.GetMethod("HasAi",F);
        var frucFlag=nv.GetMethod("HasFruc",F);
        string raw="  -f,--output-format <string>\n   --output-depth <int>\n";
        string option="   --vpp-nvvfx-framegen [<params>]\n";
        Func<string,string,bool> hasAi=delegate(string version,string help){return (bool)ai.Invoke(null,new object[]{version,help});};
        Must(hasAi("NVEncC 9.42\n  nvvfx : yes\n",raw+option),"Advertised FrameGen rejected");
        Must(hasAi("NVEncC 9.35\n  nvvfx : yes\n",raw+option),"Numeric version overrides reported feature");
        Must(hasAi("NVEncC 10.00",raw+option),"Feature without explicit flag rejected");
        Must(!hasAi("NVEncC 10.00\n nvvfx : no\n",raw+option),"Disabled VFX build admitted");
        Must(!hasAi("NVEncC 10.00\n nvvfx : yes\n",raw),"VFX flag without FrameGen admitted");
        Must(!hasAi("NVEncC 10.00",raw+" --vpp-nvvfx-framegen-other\n"),"Substring mistaken for FrameGen");
        Must(!hasAi("NVEncC 10.00",option+" --output-depth <int>\n"),"Missing raw output format admitted");
        Must(!hasAi("NVEncC 10.00",option+" -f,--output-format <string>\n"),"Missing output depth admitted");
        Must(!(bool)frucFlag.Invoke(null,new object[]{"nvof fruc : no"," --vpp-fruc "}),"Existing FRUC build flag protection changed");
        Must(route()==1,"SDR route rejected");s["FG_FPS_MODE"]="AUTO";Must(route()==1,"FRUC owns FPS; GUI AUTO must remain eligible");s["FG_FPS_MODE"]="INVALID";Must(route()==0,"Invalid FPS mode admitted");s["FG_FPS_MODE"]="AUTO";Must((int)select.Invoke(null,new object[]{m,c,s,1920,1080})==1,"Scaling route rejected");
        foreach(var kv in new Dictionary<string,string>{{"FG_MODE","H264"},{"FG_GRAIN_ENABLED","0"},{"FG_SVP_INTERPOLATE","0"},{"FG_INTERPOLATION_ENGINE","SVP"},{"FG_GPU_DECODE","1"},{"FG_HWD_BACKEND","cuda"},{"FG_GRAIN_ENGINE","FGSIM"},{"FG_CINEMATIC_FRAME","1"},{"FG_SUBTITLE","1"},{"FG_FILM_BORDER_MODE","ON"},{"FG_COLOR_ENABLED","1"},{"FG_PRE_BILATERAL_ENABLED","true"},{"FG_RESIZE_MODE","1080"},{"FG_LUT_PATH","a.cube"}}){
            string old;bool had=s.TryGetValue(kv.Key,out old);s[kv.Key]=kv.Value;Must(route()==0,"Protected route admitted: "+kv.Key);if(had)s[kv.Key]=old;else s.Remove(kv.Key);
        }
        Prop(c,"GpuName","NVIDIA T600");Must(route()==1,"GPU model alone must not block eligible NVIDIA graph");Prop(c,"GpuName","AMD Radeon");Must(route()==0,"Non-NVIDIA NVENC adapter admitted");Prop(c,"GpuName","NVIDIA GeForce RTX 4080");
        Prop(c,"FrucEvidence","grid_supported=1,2,4,8");Must(route()==1,"AUTO grid must be resolved by FRUC, not experiment settings");Prop(c,"FrucEvidence","grid_supported=1,2,4");
        Set(m,"FieldOrder","");Must(route()==1,"Missing field order blocked");Set(m,"FieldOrder","unknown");Must(route()==1,"Unknown field order blocked");Set(m,"FieldOrder","tt");Must(route()==0,"Interlace admitted");Set(m,"FieldOrder","progressive");
        Set(m,"PixelFormat","yuv420p");Must(route()==1,"8-bit input blocked");Set(m,"PixelFormat","yuv420p10le");
        Set(m,"ColorRange","pc");Must(route()==1,"Full range blocked");Set(m,"ColorRange","");Must(route()==1,"Missing range blocked");Set(m,"ColorRange","tv");
        Set(m,"ColorPrimaries","");Set(m,"ColorTransfer","");Set(m,"ColorSpace","unknown");Must(route()==1,"Incomplete SDR labels blocked");
        Set(m,"SampleAspectRatio","4:3");Must(route()==1,"Non-square SAR blocked");Set(m,"SampleAspectRatio","1:1");Signal(m,"bt709");
        foreach(string perf in new[]{"fast","medium","slow"})foreach(string grid in new[]{"auto","1","2","4","8"}){s["FG_FRUC_PERF"]=perf;s["FG_FRUC_GRID"]=grid;Must(route()==1,"Experiment perf/grid gate retained");}
        s["FG_FRUC_PERF"]="medium";s["FG_FRUC_GRID"]="auto";
        s["FG_INTERPOLATION_TARGET_FPS"]="60";Must(route()==1,"Explicit target blocked");s["FG_INTERPOLATION_TARGET_FPS"]="2x";
        Must((int)select.Invoke(null,new object[]{m,c,s,1920,0})==0,"Unknown Plate size admitted");Must((int)select.Invoke(null,new object[]{m,c,s,1921,1080})==0,"Odd Plate admitted");
        string input=@"H:\Tester & ( ) ^ % ! -=\源文件.mkv";int cases=0;
        foreach(string transfer in new[]{"bt709","smpte2084","arib-std-b67"})
        foreach(bool toSdr in new[]{false,true}){
            if(transfer=="bt709"&&toSdr)continue;
            Signal(m,transfer);s["FG_HDR_POLICY"]=toSdr?"SDR":"PRESERVE";
            bool hdr=transfer!="bt709"&&!toSdr;int r=route();Must(r==(hdr?2:1),"HDR policy route wrong");
            foreach(bool scale in new[]{false,true})
            foreach(string tone in toSdr?new[]{"cpu-hable","gpu-hable","spline","bt.2390"}:new[]{"none"}){
                string prefix=(string)fruc.GetMethod("InputFilter",F).Invoke(null,new object[]{"48000/1001","medium","4",hdr});
                string signal=hdr?(string)hevc.GetMethod("BuildHdrFrameFilter",F).Invoke(null,new[]{m}):"";
                string graph="[0:v:0]"+prefix+"format=p010le,setpts=PTS-STARTPTS,hwupload[basevk];[1:v:0]fps=48000/1001,format=p010le,setpts=PTS-STARTPTS,hwupload"+
                    (scale?",scale_vulkan=w=3840:h=2160:scaler=bilinear":"")+"[grainvk];[basevk][grainvk]blend_vulkan=all_mode=overlay:all_opacity=0.35,hwdownload,format=p010le"+signal+",format=p010le[vout]";
                var args=Args(input,graph);
                if(toSdr){
                    string algo=tone.EndsWith("hable")?"hable":tone;
                    var hdrArgs=(List<string>)h.GetMethod("BuildTunedToSdr",F).Invoke(null,new object[]{input,"unused.mkv",m,algo,false,"",""});
                    if(tone=="gpu-hable")hdrArgs=(List<string>)h.GetMethod("BuildTunedGpuArguments",F).Invoke(null,new object[]{hdrArgs,"","hable"});
                    args=(List<string>)h.GetMethod("MergeFrucArguments",F).Invoke(null,new object[]{args,hdrArgs,"NVIDIA","24000/1001"});
                }
                string original=Graph(args);var before=new List<string>(args);string notice=(string)apply.Invoke(null,new object[]{args,r});string actual=Graph(args);
                Must(notice.Contains(scale?"GPU scaling":"same size"),"Route notice wrong");
                Must(args[args.IndexOf("-init_hw_device")+1].EndsWith(Flags)&&!args.Contains("-pix_fmt")&&args.Count==before.Count-2,"Device/encoder args wrong");
                Must(args.Contains("passthrough")&&args.Contains("-map")&&args.Contains("0:a?")&&args.Contains(input)&&args.Contains("copy")&&!args.Contains("-r"),"Audio/PTS args changed");
                Must(actual.Contains("fruc_vulkan=fps=48000/1001:perf=medium:grid=4")&&actual.Contains("all_opacity=0.35")&&actual.Contains("scale_vulkan=")==scale&&actual.Contains(Cuda),"FRUC/Plate settings changed");
                if(hdr){Must(!actual.Contains("hwdownload")&&actual.Contains("setparams=range=tv:color_primaries=bt2020:color_trc="+transfer)&&actual.Contains(":grid=4,setpts=PTS-STARTPTS[basevk]"),"HDR P010 chain changed");}
                else {
                    string marker="[basevk][grainvk]blend_vulkan=";int cut=original.IndexOf(marker);Must(actual.StartsWith(original.Substring(0,cut),StringComparison.Ordinal),"SDR front changed");
                    Must(actual.Contains("hwdownload,format=nv12,format=p010le,setpts=PTS-STARTPTS,hwupload[basevk]"),"NV12 CPU boundary lost");
                    if(toSdr)Must(actual.Contains("settb=expr=1001/24000,settb=expr=1/1000")&&actual.Contains("MASTERING_DISPLAY_METADATA")&&actual.Contains("select='isnan(prev_selected_pts)+gt(pts,prev_selected_pts)'")&&actual.EndsWith(",setpts=PTS-STARTPTS[vout]"),"HDR merge timeline/metadata changed");
                }
                foreach(string perf in new[]{"fast","slow"})foreach(string grid in new[]{"1","2","8"}){
                    var variant=new List<string>(before);variant[variant.IndexOf("-filter_complex")+1]=original.Replace(":perf=medium:grid=4,",":perf="+perf+":grid="+grid+",");
                    Must(((string)apply.Invoke(null,new object[]{variant,r})).Contains(" -> CUDA")&&Graph(variant).Contains(Cuda),"Experiment perf/grid graph blocked");
                }
                var rejected=new List<string>(before);rejected[rejected.IndexOf("-filter_complex")+1]=original.Replace(":grid=4,",":grid=auto,");var saved=rejected.ToArray();
                Must(((string)apply.Invoke(null,new object[]{rejected,r})).Contains("Existing transport")&&saved.SequenceEqual(rejected),"Unresolved grid fallback mutated graph");
                var changed=new List<string>(before);changed[changed.IndexOf("-filter_complex")+1]=original.Replace("blend_vulkan=all_mode=overlay","blend_vulkan=all_mode=addition");var changedSaved=changed.ToArray();
                Must(((string)apply.Invoke(null,new object[]{changed,r})).Contains("Existing transport")&&changedSaved.SequenceEqual(changed),"Incompatible graph fallback mutated arguments");
                var protectedArgs=new List<string>(before);Must((string)apply.Invoke(null,new object[]{protectedArgs,0})==""&&before.SequenceEqual(protectedArgs),"Protected route mutated graph");
                cases++;
            }
        }
        object stage=Activator.CreateInstance(a.GetType(ns+"BridgeExecutionStage",true),true);
        Must((int)stage.GetType().GetProperty("FrucPlateDirectRoute",M).GetValue(stage,null)==0,"Other stages not default protected");
        Console.WriteLine("PASS G02c "+cases+" graph combinations, metadata-agnostic eligibility, parameter variants, graph fallback, protected routes, timing and metadata contracts.");
    }
}
'@
[G02cAudit]::Run((Resolve-Path -LiteralPath $Exe).Path)
