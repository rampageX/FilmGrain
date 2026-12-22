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
 // Native TsWriter uses video PID 0x100, a PCR on each access-unit start
 // and a one-second origin. Reproduce its exact packet boundary contract.
 static byte[] TsPacket(long pcr){
  var p=new byte[188];p[0]=0x47;p[1]=0x41;p[2]=0;p[3]=0x30;p[4]=7;p[5]=0x10;
  p[6]=(byte)(pcr>>25);p[7]=(byte)(pcr>>17);p[8]=(byte)(pcr>>9);p[9]=(byte)(pcr>>1);p[10]=(byte)(((pcr&1)<<7)|0x7e);
  p[12]=0;p[13]=0;p[14]=1;p[15]=0xe0;return p;
 }
 static void RifeBitrateAudit(Assembly app,Type monitor){
  const BindingFlags I=BindingFlags.Instance|BindingFlags.NonPublic;
  var sampler=app.GetType("FilmGrainStudioPreview.RifeDirectBitrateSampler",true);
  var sample=Activator.CreateInstance(sampler,true);
  var packet=new List<byte>();packet.AddRange(TsPacket(90000));packet.AddRange(TsPacket(270000));packet.AddRange(new byte[30]);
  using(var ts=new MemoryStream(packet.ToArray())){
   object[] args={ts,0d,0d};
   Need((bool)sampler.GetMethod("TryReadTs",S).Invoke(null,args)&&(double)args[1]==188&&(double)args[2]==2,"RIFE TS uses completed video bytes and native PCR, ignoring incomplete packet");
  }
  var ivf=new byte[32+12+10+12+20+12+1];
  ivf[0]=68;ivf[1]=75;ivf[2]=73;ivf[3]=70;ivf[6]=32;ivf[8]=65;ivf[9]=86;ivf[10]=48;ivf[11]=49;
  ivf[32]=10;ivf[54]=20;ivf[86]=40;
  using(var stream=new MemoryStream(ivf)){
   object[] args={stream,60d,0d,0d};
   Need((bool)sampler.GetMethod("TryReadIvf",I).Invoke(sample,args)&&(double)args[2]==86&&Math.Abs((double)args[3]-2d/60)<1e-9,"RIFE AV1 IVF counts only fully written temporal units");
  }
  string work=Path.Combine(Path.GetTempPath(),"FGS-RifeTelemetry-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(work);
  try{
   var env=new Dictionary<string,string>{{"FG_MODE","HEVC"},{"FG_SVP_INTERPOLATE","1"},{"FG_INTERPOLATION_ENGINE","RIFE"},{"AFG_OUTPUT_MODE","GpuInput"},{"AFG_TARGET_RATE","60/1"}};
   var reqType=app.GetType("FilmGrainStudioPreview.BridgeExecutionRequest",true);var req=Activator.CreateInstance(reqType,true);
   reqType.GetProperty("Environment").SetValue(req,env,null);
   reqType.GetProperty("RifeOwnedWorkDirectory",I).SetValue(req,work,null);
   string path=Path.Combine(work,"video-only.partial.ts");File.WriteAllBytes(path,packet.ToArray());
   object panel=Activator.CreateInstance(monitor,new object[]{true});
   try{
    var start=monitor.GetMethod("StartTask");var feed=monitor.GetMethod("Feed");var bytes=monitor.GetField("bytes",I);var seconds=monitor.GetField("seconds",I);var average=monitor.GetField("average",I);
    var stageType=app.GetType("FilmGrainStudioPreview.BridgeExecutionStage",true);
    var sourceType=app.GetType("FilmGrainStudioPreview.BridgeTelemetrySource",true);
    var streamType=app.GetType("FilmGrainStudioPreview.BridgeLogStream",true);
    var logType=app.GetType("FilmGrainStudioPreview.BridgeLogLineEventArgs",true);
    var stage=Activator.CreateInstance(stageType,true);
    var copy=Activator.CreateInstance(stageType,true);
    var role=stageType.GetProperty("TelemetrySource",I);
    role.SetValue(stage,Enum.Parse(sourceType,"RifeDirect"),null);
    Action<object,string,string,bool> emit=(owner,stream,line,begin)=>feed.Invoke(panel,new[]{Activator.CreateInstance(logType,new object[]{Enum.Parse(streamType,stream),line,owner,begin})});
    start.Invoke(panel,new[]{(object)env,false,req});
    emit(stage,"System","[Monitor] source=RifeDirect",true);
    emit(stage,"StandardOutput","Source 120 frames, output 300, AI 180, cuts 0, 213.5 output fps",false);
    Need((double)bytes.GetValue(panel)==188&&(double)seconds.GetValue(panel)==2&&(double)average.GetValue(panel)>0,"RIFE Direct production monitor receives bitrate during processing");
    File.Delete(path);
    emit(stage,"StandardOutput","direct_nvenc_completed_frames=360",false);
    emit(stage,"StandardOutput","direct_ts_bytes=1000",false);
    emit(copy,"System","[Monitor] source=None",true);
    emit(copy,"StandardError","total_size=5000",false);emit(copy,"StandardError","out_time=00:00:06.000",false);emit(copy,"StandardError","progress=end",false);
    Need((double)bytes.GetValue(panel)==1000&&(double)seconds.GetValue(panel)==6,"RIFE final native counters retained through audio remux");
    env["AFG_OUTPUT_MODE"]="GpuIpc";start.Invoke(panel,new[]{(object)env,false,req});
    role.SetValue(stage,Enum.Parse(sourceType,"Muxed"),null);
    emit(stage,"System","[Monitor] source=Muxed",true);
    emit(stage,"StandardError","total_size=5000",false);emit(stage,"StandardError","out_time=00:00:02.000",false);emit(stage,"StandardError","progress=continue",false);
    Need((double)bytes.GetValue(panel)==5000&&(double)seconds.GetValue(panel)==2,"RIFE Filtered FFmpeg bitrate path unchanged");
   }finally{((IDisposable)panel).Dispose();}
  }finally{Directory.Delete(work,true);}
 }
 [STAThread]
 static int Main(string[] a){
  try {
   var app=Assembly.LoadFrom(Path.GetFullPath(a[0]));core=app.GetType("FilmGrainStudioPreview.CpuEncoderCore",true);
   var s=new Dictionary<string,string>();
   Need(Params(s)=="hbd-mds=1:film-grain=0:tune=0","old VQ defaults");
   Need(Params(s,true)=="hbd-mds=1:film-grain=0:tune=6","old grain defaults");
   Need(Params(s,false,"HANDBRAKE")==(string)Call("SvtParameters","HANDBRAKE",false),"old HandBrake params unchanged");
   const string hunter="hbd-mds=1:film-grain=0:tune=6:enable-daala=2:enable-daala-rd=1:enable-daala-filtering=0:scd=1:min-keyint=-1:auto-tiling=1:low-memory=0";
   Need(Params(s,false,"HUNTER")==hunter,"Hunter matches tested HandBrake parameters");
   var hs=new Dictionary<string,string>{{"FG_MODE","SVT"},{"FG_CPU_SVT_TUNING","HUNTER"},{"FG_NVENC_RATE_CONTROL","CQ"},{"FG_NVENC_CQ","30.5"},{"FG_GRAIN_ENABLED","0"}};
   var ha=new List<string>();Call("AddEncoderArgs",ha,hs,false,1000L,1500L,3000L,true,"24000/1001");
   Need(ha.Contains(hunter+":crf=30.5")&&!ha.Contains("-crf")&&ha.Contains("6"),"Hunter uses native fractional CRF in actual production encoder args");
   Need((bool)Call("MatchesFractionalSvtCrf","30.5","SVT [config]: BRC mode / rate factor : CRF / 30.50")&&!(bool)Call("MatchesFractionalSvtCrf","30.5","SVT [config]: BRC mode / rate factor : CRF / 30.00"),"preflight refuses silently truncated fractional CRF");
   hs["FG_NVENC_CQ"]="30.25";ha.Clear();Call("AddEncoderArgs",ha,hs,false,1000L,1500L,3000L,true,"24000/1001");Need(ha.Contains(hunter+":crf=30.25"),"quarter CRF");
   hs["FG_NVENC_CQ"]="30.1";Need(Reject(()=>Call("AddEncoderArgs",new List<string>(),hs,false,1000L,1500L,3000L,true,"24000/1001")),"unsupported fractional step rejected");
   hs["FG_NVENC_CQ"]="30";ha.Clear();Call("AddEncoderArgs",ha,hs,false,1000L,1500L,3000L,true,"24000/1001");Need(ha.Contains(hunter)&&ha.Contains("-crf")&&ha.Contains("30"),"integer CRF path unchanged");
   var monitor=app.GetType("FilmGrainStudioPreview.EncodingMonitorPanel",true);
   RifeBitrateAudit(app,monitor);
   var packet=monitor.GetMethod("TryVideoPacket",S);object[] pa={"FGS_VIDEO_PACKET 1440 1001/24000 100000 19180819.18",0d,0d,0d};
   Need((bool)packet.Invoke(null,pa)&&Math.Abs((double)pa[1]-60.06)<0.00001&&Math.Abs((double)pa[2]-60.1017083)<0.0001&&(double)pa[3]==100000d,"video statistics use real packet PTS, duration and bytes");
   var phases=app.GetType("FilmGrainStudioPreview.RifePhaseTiming",true);var timer=Activator.CreateInstance(phases,true);
   const BindingFlags I=BindingFlags.Instance|BindingFlags.NonPublic;
   var observed=phases.GetMethod("Observe",I);var warm=phases.GetMethod("WarmText",I);var process=phases.GetMethod("ProcessText",I);
   var now=DateTimeOffset.Parse("2026-12-20T12:00:30+00:00");
   foreach(string mode in new[]{"direct","filtered"}){
    phases.GetMethod("Reset",I).Invoke(timer,null);
    observed.Invoke(timer,new object[]{"2026-12-20T12:00:00+00:00 "+(mode=="direct"?"create-inference-session":"gpu-ipc-create-inference")+"\n2026-12-20T12:00:05+00:00 "+(mode=="direct"?"video-loop":"gpu-ipc-video-loop")+"\n2026-12-20T12:00:20+00:00 "+(mode=="direct"?"remux-encoded-video":"gpu-ipc-complete")});
    Need((string)warm.Invoke(timer,new object[]{now})=="00:00:05"&&(string)process.Invoke(timer,new object[]{now})=="00:00:15","RIFE "+mode+" phase clocks exclude mux and warm-up");
   }
   hs["FG_CPU_SVT_DAALA"]="3";Need(Params(hs,false,"HUNTER").Contains("enable-daala=3:"),"Hunter allows explicit advanced overrides");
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
