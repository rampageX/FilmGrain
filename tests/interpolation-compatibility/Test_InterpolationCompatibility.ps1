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
