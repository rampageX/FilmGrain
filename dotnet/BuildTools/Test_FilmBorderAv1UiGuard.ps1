param([string]$Exe=(Join-Path $PSScriptRoot '..\..\FilmGrain_Studio.exe'))
$ErrorActionPreference='Stop'
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Reflection;
using System.Collections;
using System.Collections.Generic;
public static class R18Audit {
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
        var m=New("MediaProbeInfo");var c=New("HardwareCapabilitySnapshot");
        Set(m,"HasVideo",true);Set(m,"Width",1920);Set(m,"Height",1080);Set(m,"AvgFrameRate","24000/1001");Set(m,"Duration","8");Set(m,"SampleAspectRatio","1:1");Set(m,"FieldOrder","");
        Prop(c,"Ready",true);Prop(c,"Av1Available",true);Prop(c,"GpuName","NVIDIA GeForce RTX 4080");Prop(c,"VulkanP010CudaHevcAvailable",true);
        var s=new Dictionary<string,string>{{"FG_MODE","AV1"},{"FG_GRAIN_ENABLED","0"},{"FG_GRAIN_ENGINE","PROCEDURAL"},{"FG_AV1_GRAIN_MODE","PRESET"},{"FG_SPEED","FAST"},{"FG_CONTAINER","MKV"},{"FG_FPS_MODE","SOURCE"},{"FG_HEVC_SPATIAL_AQ","8"},{"FG_BITRATE","20000"},{"FG_BITRATE_MODE","MANUAL"},{"FG_DEINTERLACE","OFF"},{"FG_HDR_POLICY","PRESERVE"},{"FG_PROC_STRENGTH","55"},{"FG_FILM_BORDER_MODE","CLASSIC_WEAVE"},{"FG_FILM_BORDER_EXPAND_PX","0"},{"FG_RESIZE_MODE","OFF"},{"FG_AUDIO_MODE","COPY"}};
        string root=Path.Combine(Path.GetTempPath(),"FGS R18 & ( ) ^ % ! "+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try {
            string grav=Path.Combine(root,"grav1synth.exe");
            File.WriteAllText(Path.Combine(root,"FilmGrain_Config.ini"),"FFMPEG_DIR="+root+"\r\nGRAV1SYNTH="+grav+"\r\n");
            foreach(string tool in new[]{"ffmpeg.exe","ffprobe.exe","grav1synth.exe"})File.WriteAllText(Path.Combine(root,tool),"plan only");
            string input=Path.Combine(root,"source & ( ) ^ % ! \u6d4b\u8bd5.mp4");File.WriteAllText(input,"plan only");
            foreach(string signal in new[]{"unknown","tv","pc","pq","hlg","pq-sdr"}){
                bool hdr=signal=="pq"||signal=="hlg"||signal=="pq-sdr";
                Set(m,"ColorRange",signal=="unknown"?"":signal=="pc"?"pc":"tv");
                Set(m,"ColorSpace",hdr?"bt2020nc":signal=="unknown"?"":"bt709");
                Set(m,"ColorPrimaries",hdr?"bt2020":signal=="unknown"?"":"bt709");
                Set(m,"ColorTransfer",hdr?(signal=="hlg"?"arib-std-b67":"smpte2084"):signal=="unknown"?"":"bt709");
                Set(m,"PixelFormat",hdr?"yuv420p10le":"yuv420p");
                s["FG_HDR_POLICY"]=signal=="pq-sdr"?"SDR":"PRESERVE";s["FG_TONEMAP_ALGO"]="hable";
                foreach(string mode in new[]{"off","native","digital"}){
                    if(hdr&&signal!="pq-sdr"&&mode=="digital")continue;
                    s["FG_GRAIN_ENABLED"]=mode=="off"?"0":"1";s["FG_GRAIN_ENGINE"]=mode=="native"?"NATIVE":"PROCEDURAL";
                    foreach(bool expand in new[]{false,true}){
                        s["FG_FILM_BORDER_EXPAND_PX"]=expand?"48":"0";s["FG_CONTAINER"]=expand?"MP4":"MKV";
                        object[] p={root,input,m,s,c,null,""};
                        Must((bool)T("NativeAv1Core").GetMethod("TryPrepare",S).Invoke(null,p),signal+" "+mode+" expand="+expand+": "+p[6]);
                        object req=Read(p[5],"ExecutionRequest");
                        try{
                            var args=(IList<string>)Read(req,"PixelGrainEncodeArguments");
                            string g=args[args.IndexOf("-filter_complex")+1];
                            bool digitalBorder=mode=="digital"&&(signal=="unknown"||signal=="tv");
                            bool gpu=digitalBorder||(signal=="unknown"||signal=="tv"||signal=="pq"||signal=="hlg")&&(mode=="off"||mode=="native");
                            Must(args.Contains("av1_nvenc")&&g.Contains("p010le")&&args.Contains("ivf"),"AV1 hardware Main10 + IVF");
                            Must(g.Contains("[1:v:0]")&&!g.Contains("[fgsfilm_black]"),"source-clocked border");
                            if(gpu){
                                Must(g.Contains("[fgsfilm_gpu_video]")&&g.Contains("hwupload=derive_device=cuda")&&!g.Contains("hwdownload"),"AV1 S4 Vulkan P010 -> CUDA without CPU readback");
                                bool devicePolicy=false;foreach(string arg in args)if(arg.Contains("disable_multiplane=1"))devicePolicy=true;
                                Must(!args.Contains("-pix_fmt")&&devicePolicy,"AV1 CUDA encoder input/device policy");
                                Must(((string)Read(req,"ExecutionNotice")).Contains("Vulkan P010 film border -> CUDA"),"AV1 S4 notice");
                                if(digitalBorder){
                                    int shader=g.IndexOf("custom_shader_path=__FGS_G05D_",StringComparison.Ordinal);
                                    int picture=g.IndexOf("[fgsfilm_gpu_video]",StringComparison.Ordinal);
                                    Must(shader>=0&&picture>shader&&g.IndexOf("hwupload=derive_device=cuda",picture,StringComparison.Ordinal)>picture&&
                                        !g.Contains("[fgs_expand_input]"),"AV1 Digital Grain stays on Vulkan through border");
                                    if(!expand)Must(g.IndexOf("[fgsfilm_clock_src]",StringComparison.Ordinal)<shader&&
                                        g.Contains("[fgsfilm_gpu_video][fgsfilm_gpu_png]libplacebo=inputs=2"),"AV1 grain applies before Classic Overlay, independent source clock");
                                }
                                if(!expand){
                                    Must(args.Contains("rawvideo")&&args.Contains("rgba"),"AV1 raw Vulkan border texture input");
                                    Must(g.Contains("[fgsfilm_clock_src]scale=2:2,format=rgba,scale=1920:1080:flags=neighbor,colorchannelmixer=aa=0[fgsfilm_clock]")&&
                                        g.Contains("[fgsfilm_clock][fgsfilm_texture]overlay=x=0:y=0:shortest=0:eof_action=repeat:repeatlast=1:format=rgb")&&
                                        !g.Contains("overlay=x=main_w:shortest=1"),"AV1 fractional source-PTS clocked texture");
                                }
                            }else{
                                Must(g.Contains("[fgsfilm_src]"),"AV1 CPU picture boundary");
                                Must(g.Contains("[fgs_expand_input]")==expand,"AV1 CPU natural expand dispatch");
                                Must(args.Contains("-pix_fmt"),"AV1 CPU P010 encoder boundary");
                                Must(((string)Read(req,"ExecutionNotice")).Contains("P010 software compositor"),"AV1 CPU compositor notice");
                            }
                            var stages=(IList)Read(req,"DirectStages");
                            Must(stages.Count==(mode=="native"?3:2),"AV1 grain/remux stages");
                            string output=((IList<string>)Read(req,"OutputFiles"))[0];
                            Must(output.Contains("_FILMCLASSIC35")&&output.Contains("_EXPNAT")==expand,"output naming");
                            Must(((string)Read(req,"ExecutionNotice")).Contains("[R18 AV1"),"production notice");
                            if(mode=="digital")Must(g.Contains("__FGS_G05D_")||g.Contains("noise="),"pixel grain absent");
                            if(expand){bool found=false;foreach(string f in (IList<string>)Read(req,"TemporaryFiles"))if(f.EndsWith(".png")&&File.Exists(f))found=true;Must(found,"owned expand texture");}
                            Console.WriteLine("PASS L1 "+signal+" "+mode+" expand="+expand);
                        }finally{T("BridgeExecutionCore").GetMethod("CleanupTemporaryFiles",S).Invoke(null,new[]{req});}
                    }
                }
            }
            var snapshot=New("BridgeEnvironmentSnapshot");
            Set(snapshot,"Mode","AV1");Set(snapshot,"FilmBorderMode","CLASSIC_STATIC");Set(snapshot,"FilmBorderExpandPx","48");
            var projected=(IDictionary<string,string>)T("BridgeEnvironmentCore").GetMethod("Build",S).Invoke(null,new[]{snapshot});
            Must(projected["FG_FILM_BORDER_MODE"]=="CLASSIC_STATIC"&&projected["FG_FILM_BORDER_EXPAND_PX"]=="48","AV1 GUI/CLI projection");
            Set(snapshot,"Mode","SVT");bool blocked=false;
            try{T("BridgeEnvironmentCore").GetMethod("Build",S).Invoke(null,new[]{snapshot});}catch(TargetInvocationException e){blocked=e.InnerException is NotSupportedException;}
            Must(blocked,"SVT must remain guarded");
            Set(snapshot,"Mode","AV1");Set(snapshot,"NoReencode",true);blocked=false;
            try{T("BridgeEnvironmentCore").GetMethod("Build",S).Invoke(null,new[]{snapshot});}catch(TargetInvocationException e){blocked=e.InnerException is NotSupportedException;}
            Must(blocked,"AV1 copy must remain guarded");
        }finally{Directory.Delete(root,true);}
    }
}
'@
[R18Audit]::Run((Resolve-Path -LiteralPath $Exe).Path)
Write-Host 'PASS R18 AV1 production plans and S4 Vulkan-to-CUDA graph contracts; physical GPU NOT_RUN'
