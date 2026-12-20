using System;
using System.Collections.Generic;
using System.Reflection;
using System.IO;
internal static class SvtTritiumAudit {
 static BindingFlags S=BindingFlags.Static|BindingFlags.NonPublic;
 static Type core;
 static object Call(string name,params object[] a){return core.GetMethod(name,S).Invoke(null,a);}
 static void Need(bool ok,string message){if(!ok)throw new Exception(message);Console.WriteLine("PASS "+message);}
 static string Params(Dictionary<string,string> s,bool grain=false,string scheme="FGS"){return (string)Call("SvtParametersWithOptions",scheme,grain,s);}
 static bool Reject(Action a){try{a();return false;}catch(TargetInvocationException e){return e.InnerException is InvalidDataException;}}
 static int Main(string[] a){
  try {
   var app=Assembly.LoadFrom(Path.GetFullPath(a[0]));core=app.GetType("FilmGrainStudioPreview.CpuEncoderCore",true);
   var s=new Dictionary<string,string>();
   Need(Params(s)=="hbd-mds=1:film-grain=0:tune=0","old VQ defaults");
   Need(Params(s,true)=="hbd-mds=1:film-grain=0:tune=6","old grain defaults");
   Need(Params(s,false,"HANDBRAKE")==(string)Call("SvtParameters","HANDBRAKE",false),"old HandBrake params unchanged");
   s["FG_CPU_SVT_TUNE"]="0";Need(Params(s,true).EndsWith("tune=0"),"explicit VQ overrides grain tune");
   s["FG_CPU_SVT_TUNE"]="5";s["FG_CPU_SVT_DAALA"]="4";s["FG_CPU_SVT_DAALA_RD"]="1";s["FG_CPU_SVT_DAALA_FILTERING"]="3";s["FG_CPU_SVT_FILM_GRAIN"]="-1";s["FG_CPU_SVT_FGS_SEED"]="-1";s["FG_CPU_SVT_FGS_MULTIPLIER"]="1.25";s["FG_CPU_SVT_SCD"]="1";s["FG_CPU_SVT_MIN_KEYINT"]="24";s["FG_CPU_SVT_AUTO_TILING"]="0";s["FG_CPU_SVT_LOW_MEMORY"]="2";
   Need(Params(s)=="hbd-mds=1:film-grain=-1:tune=5:enable-daala=4:enable-daala-rd=1:enable-daala-filtering=3:fgs-seed=-1:fgs-multiplier=1.25:scd=1:min-keyint=24:auto-tiling=0:low-memory=2","all advanced options compiled in shared production builder");
   s["FG_CPU_SVT_FILM_GRAIN"]="0";Need(!Params(s).Contains("fgs-seed")&&!Params(s).Contains("fgs-multiplier"),"auto-grain parameters omitted while disabled");
   Need(Reject(()=>Call("ValidateSvtOption","CPU_SVT_FGS_SEED","1,0")),"invalid seed rejected");
   Need(Reject(()=>Call("ValidateSvtOption","CPU_SVT_MIN_KEYINT","1s")),"keyint must be frames");
   Need(Reject(()=>Call("ValidateSvtOption","CPU_SVT_FGS_MULTIPLIER","0:mc-denoise=1")),"parameter injection refused");
   Need((string)Call("SvtFlavor","SVT-AV1-Tritium Encoder Lib")=="SVT-AV1-Tritium"&&(string)Call("SvtFlavor","SVT-AV1-HDR Encoder Lib")=="SVT-AV1-HDR"&&(string)Call("SvtFlavor","SVT-AV1 Encoder Lib")=="","special fork fingerprints");
   s["FG_MODE"]="SVT";s["FG_NVENC_RATE_CONTROL"]="CQ";s["FG_NVENC_CQ"]="30";s["FG_CPU_SVT_FILM_GRAIN"]="-1";s["FG_GRAIN_ENABLED"]="1";
   Need(Reject(()=>Call("AddEncoderArgs",new List<string>(),s,true,1000L,1500L,3000L,true,"24")),"auto grain cannot replace existing FGS grain");
   s["FG_GRAIN_ENABLED"]="0";var args=new List<string>();Call("AddEncoderArgs",args,s,false,1000L,1500L,3000L,true,"24");Need(args.Contains("libsvtav1")&&args.Contains(Params(s)),"actual encoder args use advanced options");
   s["FG_NVENC_RATE_CONTROL"]="VBR";Need(Reject(()=>Call("AddEncoderArgs",new List<string>(),s,false,1000L,1500L,3000L,true,"24")),"VMAF requires CRF");
   return 0;
  }catch(Exception e){Console.Error.WriteLine(e);return 1;}
 }
}
