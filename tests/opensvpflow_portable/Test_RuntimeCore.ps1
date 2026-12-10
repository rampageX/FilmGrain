param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [Parameter(Mandatory=$true)][string]$Runtime
)
$ErrorActionPreference = 'Stop'
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Diagnostics;
using System.Reflection;
using System.Collections.Generic;
public static class PortableRuntimeAudit
{
    static void Require(bool result, string message) { if (!result) throw new Exception(message); }
    public static void Run(string exe, string runtime)
    {
        var a = Assembly.LoadFrom(exe);
        var t = a.GetType("FilmGrainStudioPreview.OpenSvpRuntimeCore", true);
        var f = BindingFlags.Static | BindingFlags.NonPublic;
        var pipe = t.GetMethod("Pipe", f);
        var configure = t.GetMethod("ConfigureProcess", f);
        var stamps = t.GetMethod("StampPaths", f);
        var profile = t.GetMethod("LegacyAppData", f);
        string temp = Path.Combine(Path.GetTempPath(), "FGS " + (char)0x9897 + (char)0x7c92 + " & ( ) ^ % ! -= " + Guid.NewGuid().ToString("N"));
        string root = Path.Combine(temp, "_OpenSVPFlow");
        string portable = Path.Combine(root, "Runtime");
        string legacy = Path.Combine(root, ".venv", "Scripts", "vspipe.exe");
        string expected = Path.Combine(portable, "Lib", "site-packages", "vapoursynth", "vspipe.exe");
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(legacy));
            File.WriteAllText(legacy, "legacy placeholder");
            Require((string)pipe.Invoke(null,new object[]{root})==legacy,"Legacy selection failed");
            string cfg=Path.Combine(root,"_UserConfig","vapoursynth","vapoursynth.toml");
            Directory.CreateDirectory(Path.GetDirectoryName(cfg)); File.WriteAllText(cfg,"old configuration");
            Require((string)profile.Invoke(null,new object[]{root})==Path.Combine(root,"_UserConfig"),"Legacy config not selected");
            Directory.CreateDirectory(portable);
            Require((string)pipe.Invoke(null,new object[]{root})==expected,"Incomplete portable runtime silently fell back");
            Require(profile.Invoke(null,new object[]{root})==null,"Portable runtime uses old absolute config");
            foreach(string directory in Directory.GetDirectories(runtime,"*",SearchOption.AllDirectories))
                Directory.CreateDirectory(Path.Combine(portable,directory.Substring(runtime.Length+1)));
            foreach(string file in Directory.GetFiles(runtime,"*",SearchOption.AllDirectories))
                File.Copy(file,Path.Combine(portable,file.Substring(runtime.Length+1)));
            Require(File.Exists(expected),"Native portable vspipe missing");
            var inventory=new List<string>((IEnumerable<string>)stamps.Invoke(null,new object[]{root}));
            Require(inventory.Contains(Path.Combine(portable,"runtime.json"))&&inventory.Contains(expected)&&!inventory.Contains(legacy),"Capability signature uses wrong runtime");
            var info=new ProcessStartInfo(expected,"--version"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=temp};
            info.EnvironmentVariables["PYTHONHOME"]="C:\\nonexistent";
            info.EnvironmentVariables["VSSCRIPT_PATH"]="C:\\nonexistent";
            info.EnvironmentVariables["PATH"]="C:\\nonexistent";
            configure.Invoke(null,new object[]{info});
            Require(!info.EnvironmentVariables.ContainsKey("PYTHONHOME")&&!info.EnvironmentVariables.ContainsKey("VSSCRIPT_PATH"),"External Python/VS environment leaked");
            Require(info.EnvironmentVariables["APPDATA"]==Path.Combine(root,"_UserConfig"),"Private profile missing");
            using(var process=Process.Start(info)){
                Require(process.WaitForExit(20000),"VSPipe timed out");
                Require(process.ExitCode==0,"Native portable vspipe failed: "+process.StandardError.ReadToEnd());
                Console.WriteLine(process.StandardOutput.ReadToEnd());
            }
            var other=new ProcessStartInfo("ffmpeg.exe");
            other.EnvironmentVariables["PATH"]="keep";
            configure.Invoke(null,new object[]{other});
            Require(other.EnvironmentVariables["PATH"]=="keep","Non-SVP process environment changed");
            Console.WriteLine("PASS portable resolver, legacy isolation, capability stamps, actual native VSPipe, non-SVP environment");
        } finally { if(Directory.Exists(temp)) Directory.Delete(temp,true); }
    }
}
'@
[PortableRuntimeAudit]::Run((Resolve-Path -LiteralPath $Exe).Path,(Resolve-Path -LiteralPath $Runtime).Path)
