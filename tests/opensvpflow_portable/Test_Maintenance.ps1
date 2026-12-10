param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [Parameter(Mandatory=$true)][string]$Runtime
)
$ErrorActionPreference = 'Stop'
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using System.Threading;
using System.Security.Cryptography;
public static class PortableMaintenanceAudit
{
    static int downloads, runs;
    static void Require(bool ok,string message){if(!ok)throw new Exception(message);}
    static void Download(string url,string path,long limit,CancellationToken token,Action<string> log){
        downloads++;throw new Exception("Unexpected network request: "+url);
    }
    static int Run(string exe,IList<string> args,string cwd,IDictionary<string,string> env,CancellationToken token,Action<string> log){
        runs++;
        Require(exe.EndsWith(@"\Runtime\Lib\site-packages\vapoursynth\vspipe.exe",StringComparison.OrdinalIgnoreCase),"Maintenance invoked non-portable executable");
        Require(!args.Contains("pip")&&!args.Contains("venv"),"Maintenance invoked pip/venv");
        return 0; // GPU is not available on hosted runner; this is the maintenance routing contract.
    }
    static string Hash(string file){using(var sha=SHA256.Create())using(var stream=File.OpenRead(file))return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");}
    static void InvokeInstall(Type type,object core,bool rebuild,bool expectFailure){
        try{
            type.GetMethod("Install",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(core,new object[]{"OpenSVPFlow",rebuild});
            Require(!expectFailure,"Missing/corrupt runtime accepted");
        }catch(TargetInvocationException e){
            if(!expectFailure)throw;
            Require(e.InnerException is IOException || e.InnerException is InvalidDataException,"Wrong failure: "+e.InnerException);
        }
    }
    public static void RunAudit(string exe,string runtime){
        var a=Assembly.LoadFrom(exe);
        var type=a.GetType("FilmGrainStudioPreview.NativeSetupCore",true);
        var dl=a.GetType("FilmGrainStudioPreview.SetupDownload",true);
        var proc=a.GetType("FilmGrainStudioPreview.SetupProcess",true);
        var flags=BindingFlags.Static|BindingFlags.NonPublic;
        var downloader=Delegate.CreateDelegate(dl,typeof(PortableMaintenanceAudit).GetMethod("Download",flags));
        var runner=Delegate.CreateDelegate(proc,typeof(PortableMaintenanceAudit).GetMethod("Run",flags));
        string temp=Path.Combine(Path.GetTempPath(),"FGS-PortableMaintenance-"+Guid.NewGuid().ToString("N"));
        string svp=Path.Combine(temp,"_OpenSVPFlow"), portable=Path.Combine(svp,"Runtime");
        try {
            Directory.CreateDirectory(svp);
            object core=Activator.CreateInstance(type,BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{temp,false,CancellationToken.None,new Action<string>(Console.WriteLine),downloader,runner},null);
            InvokeInstall(type,core,false,true);
            Require(runs==0&&downloads==0&&!Directory.Exists(Path.Combine(svp,".venv")),"Missing portable runtime triggered legacy install");
            Directory.CreateDirectory(portable);
            foreach(string d in Directory.GetDirectories(runtime,"*",SearchOption.AllDirectories)) Directory.CreateDirectory(Path.Combine(portable,d.Substring(runtime.Length+1)));
            foreach(string f in Directory.GetFiles(runtime,"*",SearchOption.AllDirectories)) File.Copy(f,Path.Combine(portable,f.Substring(runtime.Length+1)));
            string plugins=Path.Combine(svp,"Plugins");Directory.CreateDirectory(plugins);
            foreach(string name in new[]{"svpflow1_vs.dll","svpflow2_vs.dll"}) File.WriteAllText(Path.Combine(plugins,name),"placeholder");
            File.WriteAllText(Path.Combine(svp,"Check_OpenSVPFlow.vpy"),"placeholder");
            string manifest=Path.Combine(portable,"runtime.json"), originalHash=Hash(manifest);
            InvokeInstall(type,core,true,false);
            Require(runs==5&&downloads==0&&Hash(manifest)==originalHash,"Portable verification mutated runtime or skipped probes");
            File.AppendAllText(Path.Combine(portable,"python314._pth"),"tamper");
            InvokeInstall(type,core,false,true);
            Require(runs==5&&downloads==0,"Tampered runtime executed a process");
            Require(!Directory.Exists(Path.Combine(svp,".venv")),"Unexpected legacy runtime created");
            Console.WriteLine("PASS portable maintenance offline-only, corruption rejection, no venv/pip, existing runtime preserved");
            Console.WriteLine("NOTE maintenance GPU process results mocked; real CPU runtime probes run separately");
        } finally {if(Directory.Exists(temp))Directory.Delete(temp,true);}
    }
}
'@
[PortableMaintenanceAudit]::RunAudit((Resolve-Path -LiteralPath $Exe).Path,(Resolve-Path -LiteralPath $Runtime).Path)
