param([Parameter(Mandatory=$true)][string]$Exe,[Parameter(Mandatory=$true)][string]$Root,[Parameter(Mandatory=$true)][string]$FFmpeg)
$ErrorActionPreference='Stop'
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using System.Threading;
using System.Diagnostics;
public static class InterpolationCompatibilityAudit {
    const BindingFlags S=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
    const BindingFlags I=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
    static void Require(bool value,string why){if(!value)throw new InvalidOperationException(why);}
    public static void Run(string exe,string root,string ffmpeg){
        var a=Assembly.LoadFrom(Path.GetFullPath(exe));
        var media=a.GetType("FilmGrainStudioPreview.MediaProbeInfo",true);
        var ai=a.GetType("FilmGrainStudioPreview.NvencInterpolationCore",true);
        object info=Activator.CreateInstance(media,true);
        media.GetField("AvgFrameRate",I).SetValue(info,"83115000/2773273");
        media.GetField("NominalFrameRate",I).SetValue(info,"30000/1001");
        media.GetField("Duration",I).SetValue(info,"3600");
        var rate=ai.GetMethod("TryAiRate",S);
        foreach(string request in new[]{"2x","60000/1001"}){
            object[] p={info,request,null,null,null};
            Require((bool)rate.Invoke(null,p),"AI rational rejected: "+p[4]);
            Require((string)p[2]=="30000/1001","wrong nominal source");
            Require((string)p[3].GetType().GetProperty("Rational",I).GetValue(p[3],null)=="60000/1001","target not frozen");
        }
        object[] bad={info,"50",null,null,null};
        Require(!(bool)rate.Invoke(null,bad),"noninteger multiplier admitted");
        media.GetField("AvgFrameRate",I).SetValue(info,"20/1");
        object[] vfr={info,"60000/1001",null,null,null};
        Require((bool)rate.Invoke(null,vfr)&&(string)vfr[2]=="30000/1001","explicit VFR nominal request rejected");
        var clock=(List<string>)ai.GetMethod("PreserveAiOutputClock",S).Invoke(null,new object[]{new List<string>{
            "-f","nut","-i","pipe:0","-r","24","-i","plate.mov","-filter_complex","[0:v:0]null[vout]",
            "-r","60","-fps_mode:v","cfr","-enc_time_base:v","1/60","out.mkv"}});
        Require(clock.Contains("24")&&!clock.Contains("60")&&clock.Contains("passthrough")&&clock.Contains("1/1000000"),"AI clock rewrite damaged input or retained CFR output");
        var consumer=a.GetType("FilmGrainStudioPreview.SharedInterpolationEncodeCore",true).GetMethod("BuildConsumer",S);
        var ca=(List<string>)consumer.Invoke(null,new object[]{new List<string>{"-i","cache.mkv","-filter_complex","[0:v:0]null[vout]","-r","60","-fps_mode:v","cfr","-map","[vout]","-map","0:a?","out.mkv"},"cache.mkv","audio.mkv","60/1",false,false,0.0,0.04,true});
        Require(ca.Contains("1/1000000")&&ca[ca.IndexOf("-filter_complex")+1].Contains("PTS-STARTPTS")&&!ca[ca.IndexOf("-filter_complex")+1].Contains("setpts=N"),"AI shared render cache rewrites timestamps");
        Console.WriteLine("PASS AI integer-rate, direct and shared timestamp contracts");
        var echo=a.GetType("FilmGrainStudioPreview.EchoBackendCore",true);
        var decoder=echo.GetMethod("BuildNormalizedSdrDecoder",S);
        var needs=echo.GetMethod("RequiresSdrNormalization",S);
        var view=echo.GetMethod("NormalizedSdrPlanningView",S);
        foreach(var row in new[]{
            new[]{"pal","bt470bg","bt470bg","bt470bg","tv"},
            new[]{"ntsc","smpte170m","smpte170m","smpte170m","tv"},
            new[]{"full","smpte170m","smpte170m","smpte170m","pc"},
            new[]{"partial","bt470bg","","unknown","tv"}})
        {
            var ci=Activator.CreateInstance(media,true);
            media.GetField("PixelFormat",I).SetValue(ci,"yuv420p");
            media.GetField("ColorSpace",I).SetValue(ci,row[1]);
            media.GetField("ColorPrimaries",I).SetValue(ci,row[2]);
            media.GetField("ColorTransfer",I).SetValue(ci,row[3]);
            media.GetField("ColorRange",I).SetValue(ci,row[4]);
            Require((bool)needs.Invoke(null,new object[]{ci}),"explicit SDR normalization not selected");
            var plan=view.Invoke(null,new object[]{ci});
            Require((string)media.GetField("ColorSpace",I).GetValue(plan)=="bt709"&&
                (string)media.GetField("ColorRange",I).GetValue(plan)=="tv"&&
                (string)media.GetField("ColorSpace",I).GetValue(ci)==row[1],"planning view changes original source or wrong signal");
            string prefix=Path.GetFileNameWithoutExtension(exe)+"-"+row[0];
            string srcColor=Path.Combine(root,prefix+" & ( ) ^ % ! \u4e2d\u6587.mkv");
            var da=(List<string>)decoder.Invoke(null,new object[]{srcColor,ci,""});
            Require(da.Contains("-copyts")&&da.Contains("passthrough")&&!da.Contains("-r")&&
                da[da.IndexOf("-vf")+1].EndsWith(",format=yuv420p,setfield=prog,showinfo=checksum=0"),"decoder changes exact clock or P8 boundary");
            File.WriteAllLines(Path.Combine(root,prefix+"-color-args.txt"),da.ToArray(),new System.Text.UTF8Encoding(false));
            var hw=(List<string>)decoder.Invoke(null,new object[]{srcColor,ci,"cuda"});
            Require(hw[hw.IndexOf("-vf")+1].StartsWith("hwdownload,format=nv12,format=yuv420p,zscale=")&&hw.Contains("cuda"),"hardware decoder conversion missing");
            media.GetField("PixelFormat",I).SetValue(ci,"yuv420p10le");
            bool rejected=false;
            try{decoder.Invoke(null,new object[]{srcColor,ci,""});}catch(TargetInvocationException){rejected=true;}
            Require(rejected,"P10 incorrectly admitted to SDR P8 renderer");
        }
        var bt709=Activator.CreateInstance(media,true);
        media.GetField("ColorSpace",I).SetValue(bt709,"bt709");
        Require(!(bool)needs.Invoke(null,new object[]{bt709}),"BT709/unknown defaults must retain fast path");
        Console.WriteLine("PASS non-BT709 SDR decoded pixel-conversion contract and original planning identity");
        var audio=a.GetType("FilmGrainStudioPreview.AudioOutputCore",true);
        var trackType=a.GetType("FilmGrainStudioPreview.AudioTrackInfo",true);
        var apply=audio.GetMethod("Apply",S);
        var copy=audio.GetMethod("Copy",S);
        var join=a.GetType("FilmGrainStudioPreview.SharedFrucCore",true).GetMethod("JoinArguments",S);
        foreach(string codec in new[]{"pcm_dvd","pcm_bluray","pcm_s16le","aac","flac","dts","truehd"})
        {
            var tr=Activator.CreateInstance(trackType,true);
            trackType.GetField("Codec",I).SetValue(tr,codec);
            trackType.GetField("Channels",I).SetValue(tr,2);
            bool disc=codec=="pcm_dvd"||codec=="pcm_bluray";
            Require((bool)copy.Invoke(null,new object[]{tr,"SMART",true,false})==!disc,"MKV Smart policy "+codec);
            Require((bool)copy.Invoke(null,new object[]{tr,"FGS",true,false})==!disc,"MKV default policy "+codec);
            bool rejected=false;
            try{copy.Invoke(null,new object[]{tr,"COPY",true,false});}catch(TargetInvocationException e){rejected=e.InnerException is InvalidOperationException;}
            Require(rejected==disc,"explicit MKV copy policy "+codec);
            Require((bool)copy.Invoke(null,new object[]{tr,"SMART",false,false})==(codec=="aac"),"MP4 policy changed "+codec);
            if(!disc)continue;
            var aiInfo=Activator.CreateInstance(media,true);
            media.GetField("HasAudio",I).SetValue(aiInfo,true);
            var tracks=(System.Collections.IList)media.GetField("AudioTracks",I).GetValue(aiInfo);
            trackType.GetField("BitRate",I).SetValue(tr,1536000L);
            tracks.Add(tr);
            var flac=Activator.CreateInstance(trackType,true);
            trackType.GetField("Codec",I).SetValue(flac,"flac");
            trackType.GetField("Channels",I).SetValue(flac,2);
            tracks.Add(flac);
            foreach(string audioMode in new[]{"SMART","FGS"}){
                string result=Path.Combine(root,Path.GetFileNameWithoutExtension(exe)+"-"+codec+"-"+audioMode+".mkv");
                var args=new List<string>{"-v","error","-nostdin","-y","-i",Path.Combine(root,codec+(codec=="pcm_dvd"?".vob":".m2ts")),
                    "-i",Path.Combine(root,"compatible.flac"),"-map","0:a:0","-map","1:a:0","-c:a","copy",result};
                var astate=new Dictionary<string,string>{{"FG_AUDIO_MODE",audioMode},{"FG_AUDIO_BITRATE",audioMode=="SMART"?"SOURCE":"256"}};
                apply.Invoke(null,new object[]{args,astate,aiInfo,true,false,false});
                Require(args[args.IndexOf("-c:a:0")+1]=="aac"&&args[args.IndexOf("-b:a:0")+1]==(audioMode=="SMART"?"512k":"256k")&&
                    args[args.IndexOf("-c:a:1")+1]=="copy","wrong actual optical-disc PCM audio arguments");
                using(var proc=Process.Start(new ProcessStartInfo(ffmpeg,(string)join.Invoke(null,new object[]{args})){UseShellExecute=false,CreateNoWindow=true})){
                    proc.WaitForExit();Require(proc.ExitCode==0,"actual optical-disc PCM Matroska mux failed");
                }
            }
        }
        Console.WriteLine("PASS actual DVD/Blu-ray PCM MKV output with SMART/default AAC conversion, FLAC copy, strict COPY rejection");


        string test=Path.Combine(root,"interpolation & ( ) ^ % ! \u4e2d\u6587-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(test);
        try{
            string tmp=Path.Combine(test,"owned"),file=Path.Combine(tmp,"preview.tmp"),persistent=Path.Combine(test,"persistent.cache");
            Directory.CreateDirectory(tmp);File.WriteAllText(persistent,"keep");
            var req=a.GetType("FilmGrainStudioPreview.BridgeExecutionRequest",true);
            object requestObj=Activator.CreateInstance(req,true);
            req.GetProperty("TemporaryFiles",I).SetValue(requestObj,new List<string>{file},null);
            req.GetProperty("TemporaryDirectories",I).SetValue(requestObj,new List<string>{tmp},null);
            var cleanup=a.GetType("FilmGrainStudioPreview.BridgeExecutionCore",true).GetMethod("CleanupTemporaryFilesWithLog",S);
            var reports=new List<string>();
            FileStream handle=new FileStream(file,FileMode.Create,FileAccess.Write,FileShare.None);
            var release=new Thread(delegate(){Thread.Sleep(600);handle.Dispose();});release.Start();
            try{cleanup.Invoke(null,new object[]{requestObj,new Action<string>(reports.Add)});}
            finally{release.Join();handle.Dispose();}
            Require(!Directory.Exists(tmp)&&File.Exists(persistent)&&reports.Count==0,"registered locked file not removed or persistent data damaged");
            Directory.CreateDirectory(tmp);string unowned=Path.Combine(tmp,"unknown");File.WriteAllText(unowned,"keep");
            cleanup.Invoke(null,new object[]{requestObj,new Action<string>(reports.Add)});
            Require(File.Exists(unowned)&&File.Exists(persistent)&&reports.Count==1&&reports[0].Contains("cleanup warning"),"unknown child must survive and be logged");
            Console.WriteLine("PASS cleanup ownership, retry, and nonrecursive residual warning");
            var svp=a.GetType("FilmGrainStudioPreview.SharedSvpCore",true).GetMethod("IsTransientPreview",S);
            var state=new Dictionary<string,string>{{"FG_PREVIEW_TEMP_SOURCE",file}};
            Require((bool)svp.Invoke(null,new object[]{file,state})&&!(bool)svp.Invoke(null,new object[]{persistent,state}),"preview source ownership lost");
            string src=Path.Combine(root,"edited.mp4"),dst=Path.Combine(test,"clip.mp4");
            var clip=a.GetType("FilmGrainStudioPreview.SharedEncodePreviewCore",true).GetMethod("SignedPreviewClipArguments",S);
            string cmd=(string)clip.Invoke(null,new object[]{src,dst,3});
            Require(cmd.Contains("-copyts -start_at_zero")&&cmd.Contains("-avoid_negative_ts disabled")&&!cmd.Contains("-ss "),"signed preview command changed");
            var process=new ProcessStartInfo(ffmpeg,cmd){UseShellExecute=false,CreateNoWindow=true};
            using(var p=Process.Start(process)){p.WaitForExit();Require(p.ExitCode==0,"FFmpeg signed preview failure");}
            File.Copy(dst,Path.Combine(root,Path.GetFileNameWithoutExtension(exe)+"-signed.mp4"),true);
            Console.WriteLine("PASS production signed clip command and exact owned index marker");
        }finally{Directory.Delete(test,true);}
    }
}
'@
[InterpolationCompatibilityAudit]::Run($Exe,$Root,$FFmpeg)
