param([Parameter(Mandatory=$true)][string]$Exe,[Parameter(Mandatory=$true)][string]$Root)
$ErrorActionPreference='Stop'
if(-not ('RifePersistentCacheAudit' -as [type])){
    Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using System.Threading;
public static class RifePersistentCacheAudit
{
    public static void Run(string exe,string root)
    {
        const BindingFlags S=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
        const BindingFlags I=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        var asm=Assembly.LoadFrom(Path.GetFullPath(exe));
        string test=Path.Combine(root,"cache & ( ) ^ % ! 中文-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(test);
        try
        {
            var method=asm.GetType("FilmGrainStudioPreview.RifeHevcCore",true).GetMethod("PersistentCacheDirectory",S);
            string cache=(string)method.Invoke(null,new object[]{test});
            if(cache!=Path.Combine(test,"_RifeCache") || Directory.Exists(cache))
                throw new InvalidOperationException("Cache path must be stable and preparation read-only");
            string work=Path.Combine(test,"__FGS_RIFE_WORK_"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(cache);Directory.CreateDirectory(work);
            string marker=Path.Combine(cache,"persistent.marker");
            File.WriteAllText(marker,"persistent");
            var type=asm.GetType("FilmGrainStudioPreview.BridgeExecutionRequest",true);
            object request=Activator.CreateInstance(type,true);
            type.GetProperty("RifeOwnedWorkDirectory",I).SetValue(request,work,null);
            var cleanup=asm.GetType("FilmGrainStudioPreview.BridgeExecutionCore",true).GetMethod("CleanupTemporaryFiles",S);
            cleanup.Invoke(null,new object[]{request});
            if(Directory.Exists(work)||!File.Exists(marker))
                throw new InvalidOperationException("Task cleanup damaged persistent cache");
            Console.WriteLine("RIFE persistent cache host contract PASS");
            Directory.CreateDirectory(work);
            string held=Path.Combine(work,"worker-held.log");
            FileStream handle=new FileStream(held,FileMode.Create,FileAccess.Write,FileShare.None);
            Thread release=new Thread(delegate(){Thread.Sleep(600);handle.Dispose();});
            release.Start();
            try { cleanup.Invoke(null,new object[]{request}); }
            finally { release.Join();handle.Dispose(); }
            if(Directory.Exists(work)||!File.Exists(marker))
                throw new InvalidOperationException("Locked task cleanup did not retry or damaged the cache");
            Console.WriteLine("RIFE locked task cleanup PASS");
            var mediaType=asm.GetType("FilmGrainStudioPreview.MediaProbeInfo",true);
            object media=Activator.CreateInstance(mediaType,true);
            var codecField=mediaType.GetField("VideoCodec",I);
            var required=asm.GetType("FilmGrainStudioPreview.RifeFilteredCore",true).GetMethod("Required",S);
            var state=new Dictionary<string,string>{{"FG_GRAIN_ENABLED","0"},{"FG_MODE","AV1"}};
            foreach(string codec in new[]{"h264","hevc","av1","mpeg2video","vp9"})
            {
                codecField.SetValue(media,codec);
                bool filtered=(bool)required.Invoke(null,new object[]{media,state});
                if(filtered!=(codec=="mpeg2video"||codec=="vp9"))throw new InvalidOperationException("RIFE codec routing failed: "+codec);
            }
            Console.WriteLine("RIFE codec routing PASS");
            var clip=asm.GetType("FilmGrainStudioPreview.SharedEncodePreviewCore",true).GetMethod("RifeClipArguments",S);
            string args=(string)clip.Invoke(null,new object[]{Path.Combine(test,"src.mp4"),Path.Combine(test,"clip.mp4"),-0.4004,-0.467133,3.0,2.9});
            if(!args.Contains("lt(pts*tb,-0.4014)+gte(dts*tb,2.9)")||!args.Contains("-avoid_negative_ts disabled")||!args.Contains("-c copy"))
                throw new InvalidOperationException("RIFE MP4 preroll lossless gate failed");
            args=(string)clip.Invoke(null,new object[]{Path.Combine(test,"src.mkv"),Path.Combine(test,"clip.mkv"),1.585,1.459,6.585,6.50});
            if(!args.Contains("lt(pts*tb,0.127)+gte(dts*tb,5.043)")||!args.Contains("-avoid_negative_ts make_zero"))
                throw new InvalidOperationException("RIFE existing nonzero seek changed");
            Console.WriteLine("RIFE signed preview key gate PASS");
        }
        finally { if(Directory.Exists(test))Directory.Delete(test,true); }
    }
}
'@
}
[RifePersistentCacheAudit]::Run([string]$Exe,[string]$Root)
