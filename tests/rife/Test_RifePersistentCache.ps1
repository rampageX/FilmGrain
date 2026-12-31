param([Parameter(Mandatory=$true)][string]$Exe,[Parameter(Mandatory=$true)][string]$Root)
$ErrorActionPreference='Stop'
if(-not ('RifePersistentCacheAudit' -as [type])){
    Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Reflection;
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
        }
        finally { if(Directory.Exists(test))Directory.Delete(test,true); }
    }
}
'@
}
[RifePersistentCacheAudit]::Run([string]$Exe,[string]$Root)
