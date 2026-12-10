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
    static string updateArchive, publishedPlugins;
    static bool failPublished;
    static void Require(bool ok,string message){if(!ok)throw new Exception(message);}
    static void Download(string url,string path,long limit,CancellationToken token,Action<string> log){
        downloads++;
        Require(url=="https://example.invalid/svp-fixture.zip" && !String.IsNullOrEmpty(updateArchive),"Unexpected network request: "+url);
        File.Copy(updateArchive,path);
    }
    static int Run(string exe,IList<string> args,string cwd,IDictionary<string,string> env,CancellationToken token,Action<string> log){
        runs++;
        Require(exe.EndsWith(@"\Runtime\Lib\site-packages\vapoursynth\vspipe.exe",StringComparison.OrdinalIgnoreCase),"Maintenance invoked non-portable executable");
        Require(!args.Contains("pip")&&!args.Contains("venv"),"Maintenance invoked pip/venv");
        if(failPublished && args.Contains("plugin_dir="+publishedPlugins) &&
           File.ReadAllText(Path.Combine(publishedPlugins,"svpflow1_vs.dll"))=="new-pair1") return 1;
        return 0; // Hosted runner: maintenance routing contract, not GPU verification.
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
    public static void RunAudit(string exe,string runtime,string archive){
        updateArchive=archive;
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
            InvokeInstall(type,core,false,true);
            Require(runs==0&&downloads==0,"Missing production script accepted");
            File.WriteAllText(Path.Combine(svp,"FilmGrain_OpenSVPFlow.vpy"),"placeholder");
            File.WriteAllText(Path.Combine(plugins,"open-svpflow-version.txt"),"old-test-tag");
            publishedPlugins=plugins;
            string manifest=Path.Combine(portable,"runtime.json"), originalHash=Hash(manifest);
            InvokeInstall(type,core,true,false);
            Require(runs==5&&downloads==0&&Hash(manifest)==originalHash,"Portable verification mutated runtime or skipped probes");
            Require(!Directory.Exists(Path.Combine(temp,"_Dependencies")),"Offline verification created installation workspace");
            var release=new Dictionary<string,object>{
                {"tag_name","new-test-tag"},
                {"assets",new object[]{new Dictionary<string,object>{
                    {"name","x86_64-pc-windows-msvc.zip"},{"size",new FileInfo(archive).Length},
                    {"digest","sha256:"+Hash(archive).ToLowerInvariant()},{"browser_download_url","https://example.invalid/svp-fixture.zip"}
                }}}
            };
            var update=type.GetMethod("UpdateSvp",BindingFlags.Instance|BindingFlags.NonPublic);
            failPublished=true;
            bool failed=false;
            try{update.Invoke(core,new object[]{release,"old-test-tag"});}
            catch(TargetInvocationException e){failed=e.InnerException is IOException;if(!failed)throw;}
            Require(failed,"Injected post-publication failure was not reported");
            foreach(string name in new[]{"svpflow1_vs.dll","svpflow2_vs.dll"})Require(File.ReadAllText(Path.Combine(plugins,name))=="placeholder","Pair rollback failed: "+name);
            Require(File.ReadAllText(Path.Combine(plugins,"open-svpflow-version.txt")).Trim()=="old-test-tag","Tag rollback failed");
            failPublished=false;
            update.Invoke(core,new object[]{release,"old-test-tag"});
            Require(File.ReadAllText(Path.Combine(plugins,"svpflow1_vs.dll"))=="new-pair1"&&File.ReadAllText(Path.Combine(plugins,"svpflow2_vs.dll"))=="new-pair2","Plugin pair not updated");
            Require(File.ReadAllText(Path.Combine(plugins,"open-svpflow-version.txt")).Trim()=="new-test-tag","Tag not updated");
            Require(downloads==1&&Hash(manifest)==originalHash,"Update did not reuse verified archive or altered runtime");
            int previousRuns=runs;
            File.AppendAllText(Path.Combine(portable,"python314._pth"),"tamper");
            InvokeInstall(type,core,false,true);
            Require(runs==previousRuns&&downloads==1,"Tampered runtime executed a process or downloaded files");
            Require(!Directory.Exists(Path.Combine(svp,".venv")),"Unexpected legacy runtime created");
            Console.WriteLine("PASS portable offline verification, corruption rejection, pinned runtime, plugin pair update and rollback, no venv/pip");
            Console.WriteLine("NOTE maintenance GPU process results mocked; real CPU runtime probes run separately");
        } finally {if(Directory.Exists(temp))Directory.Delete(temp,true);}
    }
}
'@
$fixture = Join-Path ([IO.Path]::GetTempPath()) ('FGS-SVP-P04-fixture-' + [Guid]::NewGuid().ToString('N'))
try {
    [void][IO.Directory]::CreateDirectory($fixture)
    $first = Join-Path $fixture 'svpflow1_vs.dll'
    $second = Join-Path $fixture 'svpflow2_vs.dll'
    $zip = Join-Path $fixture 'pair.zip'
    [IO.File]::WriteAllText($first,'new-pair1')
    [IO.File]::WriteAllText($second,'new-pair2')
    Compress-Archive -LiteralPath @($first,$second) -DestinationPath $zip
    [PortableMaintenanceAudit]::RunAudit((Resolve-Path -LiteralPath $Exe).Path,(Resolve-Path -LiteralPath $Runtime).Path,$zip)
} finally {
    if ([IO.Directory]::Exists($fixture)) { [IO.Directory]::Delete($fixture,$true) }
}
