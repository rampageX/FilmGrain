param([string]$Exe=(Join-Path $PSScriptRoot '..\..\FilmGrain_Studio.exe'))
$ErrorActionPreference='Stop'
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
public static class RlPlateAudit {
 const BindingFlags S=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Static;
 const BindingFlags I=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
 static Assembly a;
 static Type T(string n){return a.GetType("FilmGrainStudioPreview."+n,true);}
 static object New(string n){return Activator.CreateInstance(T(n),true);}
 static void Set(object o,string n,object v){o.GetType().GetField(n,I).SetValue(o,v);}
 static void Prop(object o,string n,object v){o.GetType().GetProperty(n,I).SetValue(o,v,null);}
 static object Read(object o,string n){return o.GetType().GetProperty(n,I).GetValue(o,null);}
 static void Must(bool ok,string msg){if(!ok)throw new Exception(msg);}
 static List<string> Plan(string root,string input,object media,object caps,Dictionary<string,string> state){
  object[] p={root,input,media,state,caps,null,""};
  Must((bool)T("NativeHevcCore").GetMethod("TryPrepare",S).Invoke(null,p),"Production prepare: "+p[6]);
  object req=Read(p[5],"ExecutionRequest");
  try{return new List<string>((IList<string>)Read(req,"PixelGrainEncodeArguments"));}
  finally{T("BridgeExecutionCore").GetMethod("CleanupTemporaryFiles",S).Invoke(null,new[]{req});}
 }
 static List<string> GradePlan(string root,string input,object media,object caps,Dictionary<string,string> state){
  object[] p={root,input,media,state,caps,false,null,""};
  Must((bool)T("NativeExecutionPreparationCore").GetMethod("TryPrepareCore",S).Invoke(null,p),"Production grade preparation: "+p[7]);
  object req=Read(p[6],"ExecutionRequest");
  try{return new List<string>((IList<string>)Read(req,"PixelGrainEncodeArguments"));}
  finally{T("BridgeExecutionCore").GetMethod("CleanupTemporaryFiles",S).Invoke(null,new[]{req});}
 }
 static string Graph(List<string> args){return args[args.IndexOf("-filter_complex")+1];}
 const string PtsGuard=",select='isnan(prev_selected_pts)+gt(pts,prev_selected_pts)'";
 static bool GuardedPlate(string g){
  int at=g.IndexOf(PtsGuard,StringComparison.Ordinal),blend=g.IndexOf("[basevk][grainvk]blend_vulkan=all_mode=overlay:all_opacity=",StringComparison.Ordinal);
  return at>=0&&blend>=0&&at==g.IndexOf(',',blend)&&at==g.LastIndexOf(PtsGuard,StringComparison.Ordinal);
 }
 static List<string> FrucPlan(string root,string input,object media,object caps,Dictionary<string,string> state,out int route,bool grade=false){
  object[] p=grade?new object[]{root,input,media,state,caps,false,null,""}:new object[]{root,input,media,state,caps,null,""};
  Must((bool)(grade?T("NativeExecutionPreparationCore").GetMethod("TryPrepareCore",S):T("NativeHevcCore").GetMethod("TryPrepare",S)).Invoke(null,p),"FRUC production prepare: "+p[p.Length-1]);
  object req=Read(p[p.Length-2],"ExecutionRequest");
  try{
   foreach(object stage in (System.Collections.IEnumerable)Read(req,"DirectStages")){
    var args=Read(stage,"FrucArguments") as IList<string>;
    if(args!=null){route=(int)Read(stage,"FrucPlateDirectRoute");return new List<string>(args);}
   }
   throw new Exception("Missing production FRUC stage");
  }finally{T("BridgeExecutionCore").GetMethod("CleanupTemporaryFiles",S).Invoke(null,new[]{req});}
 }
 public static void Run(string exe,string shim){
  a=Assembly.LoadFrom(exe);
  string root=Path.Combine(Path.GetTempPath(),"FGS_RL_Plate & ( ) ^ % ! "+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
  try{
   File.WriteAllText(Path.Combine(root,"FilmGrain_Config.ini"),"FFMPEG_DIR="+root);
   File.WriteAllText(Path.Combine(root,"ffmpeg.exe"),"plan only");
   File.WriteAllText(Path.Combine(root,"ffprobe.exe"),"plan only");
   string input=Path.Combine(root,"input & ( ) ^ % ! \u6d4b\u8bd5.mp4");
   string plate=Path.Combine(root,"plate.mkv");
   File.WriteAllText(input,"plan only");File.WriteAllText(plate,"plan only");
   object m=New("MediaProbeInfo"),c=New("HardwareCapabilitySnapshot");
   Set(m,"HasVideo",true);Set(m,"Width",1920);Set(m,"Height",1080);Set(m,"AvgFrameRate","24/1");Set(m,"Duration","8");
   Set(m,"PixelFormat","yuv420p");Set(m,"FieldOrder","progressive");Set(m,"SampleAspectRatio","1:1");
   Prop(c,"Ready",true);Prop(c,"HevcAvailable",true);Prop(c,"GpuName","NVIDIA GeForce RTX 4080");
   var s=new Dictionary<string,string>{{"FG_MODE","HEVC"},{"FG_GRAIN_ENABLED","1"},{"FG_GRAIN_ENGINE","NATIVE"},{"FG_SPEED","FAST"},{"FG_CONTAINER","MKV"},{"FG_FPS_MODE","SOURCE"},{"FG_HEVC_SPATIAL_AQ","8"},{"FG_BITRATE","20000"},{"FG_BITRATE_MODE","MANUAL"},{"FG_DEINTERLACE","OFF"},{"FG_HDR_POLICY","PRESERVE"},{"FG_HEVC_GRAIN_PATH",plate},{"FG_FILM_BORDER_MODE","OFF"},{"FG_RESIZE_MODE","OFF"},{"FG_AUDIO_MODE","COPY"}};
   foreach(string format in new[]{"yuv420p","yuvj420p"})foreach(string range in new[]{"pc",""})foreach(string sar in new[]{"1:1","4:3"}){
    Set(m,"SampleAspectRatio",sar);
    Set(m,"PixelFormat",format);
    Set(m,"ColorRange",range);Set(m,"ColorSpace",range=="pc"?"bt709":"");Set(m,"ColorPrimaries",range=="pc"?"bt709":"");Set(m,"ColorTransfer",range=="pc"?"bt709":"");
    // Hold device identity constant; only transport evidence controls admission.
    Prop(c,"GpuName","NVIDIA T600");Prop(c,"VulkanP010CudaHevcAvailable",false);List<string> old=Plan(root,input,m,c,s);
    Prop(c,"VulkanP010CudaHevcAvailable",true);List<string> now=Plan(root,input,m,c,s);
    Prop(c,"GpuName","NVIDIA GeForce RTX 4080");Must(Graph(Plan(root,input,m,c,s))==Graph(now),"4080 and capable T600 graph differs");
    Prop(c,"GpuName","NVIDIA GeForce RTX 3060");Must(Graph(Plan(root,input,m,c,s))==Graph(now),"Other capable NVIDIA graph differs");
    Prop(c,"VulkanP010CudaHevcAvailable",false);Must(Graph(Plan(root,input,m,c,s))==Graph(old),"Failed probe did not retain original graph");
    Prop(c,"VulkanP010CudaHevcAvailable",true);
    const string tail=",hwdownload,format=p010le,format=p010le[vout]";
    string g=Graph(old);Must(g.EndsWith(tail,StringComparison.Ordinal)&&GuardedPlate(g)&&GuardedPlate(Graph(now)),"R10 ordinary Plate EOF guard/transport");
    Must(Graph(now)==g.Substring(0,g.Length-tail.Length)+",hwupload=derive_device=cuda[vout]","Plate pixels or graph before transport changed");
    Must(old.Contains("-pix_fmt")&&!now.Contains("-pix_fmt")&&now.Contains("hevc_nvenc")&&now.Contains("main10")&&now.Contains("0:a?")&&now.Contains("copy"),"Encoder contract");
    Must(now[now.IndexOf("-init_hw_device")+1].EndsWith(",disable_multiplane=1,disable_host_image_copy=1"),"Device flags");
    s["FG_PIXEL_GRAIN_STRENGTH"]="50";Must(Graph(Plan(root,input,m,c,s))==Graph(now),"Retired strength changed production graph");s.Remove("FG_PIXEL_GRAIN_STRENGTH");
   }
   // R10: actual native plans and ordinary A/V clock, no GPU execution.
   Set(m,"PixelFormat","yuv420p");Set(m,"SampleAspectRatio","1:1");Set(m,"ColorRange","tv");Set(m,"ColorSpace","bt709");Set(m,"ColorPrimaries","bt709");Set(m,"ColorTransfer","bt709");
   Prop(c,"H264Available",true);
   var r10Clock=T("SharedOrdinaryTimelineCore").GetMethod("Build",S);
   foreach(string codec in new[]{"HEVC","H264"}){
    s["FG_MODE"]=codec;var r10Plan=Plan(root,input,m,c,s);
    Must(GuardedPlate(Graph(r10Plan)),"R10 ordinary "+codec+" guard");
    var r10Actual=(List<string>)r10Clock.Invoke(null,new object[]{r10Plan,input,1.25d,0.32d});
    Must(GuardedPlate(Graph(r10Actual))&&Graph(r10Actual).Contains("setpts=PTS-STARTPTS+0.32/TB")&&!r10Actual.Contains("-r")&&r10Actual[r10Actual.IndexOf("-fps_mode:v")+1]=="passthrough"&&r10Actual.Contains("copy"),"R10 ordinary "+codec+" clock/EOF");
   }
   s["FG_MODE"]="HEVC";
   // Plan-only shim exits successfully for LUT initialization; no claimed FFmpeg or GPU execution.
   File.Copy(shim,Path.Combine(root,"ffmpeg.exe"),true);
   // A08a: actual Resize + Plate production graph, with only the terminal download replaced.
   Set(m,"PixelFormat","yuv420p");Set(m,"SampleAspectRatio","1:1");Set(m,"ColorRange","tv");Set(m,"ColorSpace","bt709");Set(m,"ColorPrimaries","bt709");Set(m,"ColorTransfer","bt709");
   s["FG_RESIZE_MODE"]="720";s["FG_RESIZE_ALGORITHM"]="LANCZOS";
   Prop(c,"VulkanP010CudaHevcAvailable",false);List<string> resizeOld=Plan(root,input,m,c,s);
   Prop(c,"VulkanP010CudaHevcAvailable",true);List<string> resizeNew=Plan(root,input,m,c,s);
   const string resizeTail=",hwdownload,format=p010le,format=p010le[vout]";
   string resizeGraph=Graph(resizeOld);
   Must(resizeGraph.Contains("libplacebo=w=1280:h=720:upscaler=lanczos:downscaler=lanczos")&&resizeGraph.Contains("setsar=1")&&resizeGraph.EndsWith(resizeTail),"A08a existing Resize graph");
   Must(Graph(resizeNew)==resizeGraph.Substring(0,resizeGraph.Length-resizeTail.Length)+",hwupload=derive_device=cuda[vout]","A08a Resize or Plate order changed");
   Must(resizeOld.Contains("-pix_fmt")&&!resizeNew.Contains("-pix_fmt")&&resizeNew.Contains("main10")&&resizeNew[resizeNew.IndexOf("-init_hw_device")+1].EndsWith(",disable_multiplane=1,disable_host_image_copy=1"),"A08a CUDA contract");
   foreach(string algorithm in new[]{"EWA_SHARP","EWA_SHARP_HQ"}){
    s["FG_RESIZE_ALGORITHM"]=algorithm;
    Prop(c,"VulkanP010CudaHevcAvailable",false);List<string> ewaOld=Plan(root,input,m,c,s);
    Prop(c,"VulkanP010CudaHevcAvailable",true);List<string> ewaNew=Plan(root,input,m,c,s);
    string ewaGraph=Graph(ewaOld);
    Must(ewaGraph.Contains("libplacebo=w=1280:h=720:upscaler=ewa_lanczossharp:downscaler=ewa_lanczos")&&ewaGraph.Contains("setsar=1")&&ewaGraph.EndsWith(resizeTail),"A08b existing EWA graph "+algorithm);
    Must(ewaGraph.Contains("antiringing=0.6:dithering=blue")== (algorithm=="EWA_SHARP_HQ"),"A08b HQ algorithm changed");
    Must(Graph(ewaNew)==ewaGraph.Substring(0,ewaGraph.Length-resizeTail.Length)+",hwupload=derive_device=cuda[vout]","A08b EWA graph changed "+algorithm);
    Must(ewaOld.Contains("-pix_fmt")&&!ewaNew.Contains("-pix_fmt")&&ewaNew.Contains("main10")&&ewaNew[ewaNew.IndexOf("-init_hw_device")+1].EndsWith(",disable_multiplane=1,disable_host_image_copy=1"),"A08b CUDA contract "+algorithm);
   }
   s["FG_RESIZE_ALGORITHM"]="LANCZOS";s["FG_RESIZE_CROP_AFTER"]="true";
   s["FG_CINEMATIC_FRAME"]="0";s["FG_FRAME_MODE"]="CROP";s["FG_RESIZE_CROP_MARGINS"]="8,12,8,12";
   Must(Graph(Plan(root,input,m,c,s))==Graph(resizeNew),"A08a disabled Crop preference changes transport or geometry");
   s["FG_CINEMATIC_FRAME"]="1";
   foreach(string order in new[]{"true","false"}) {
    s["FG_RESIZE_CROP_AFTER"]=order;
    s["FG_CROP_MARGINS"]="8,12,8,12";
    foreach(string margins in new[]{"8,12,8,12","7,11,9,13"}) {
     if(order=="false"&&margins!="8,12,8,12")continue;
     s["FG_RESIZE_CROP_MARGINS"]=margins;
     Prop(c,"VulkanP010CudaHevcAvailable",false);List<string> cropOld=Plan(root,input,m,c,s);
     Prop(c,"VulkanP010CudaHevcAvailable",true);List<string> cropNew=Plan(root,input,m,c,s);
     string cropGraph=Graph(cropOld);
     string expectedCrop=order=="true"?"crop=w=1264:h=696":"crop=w=1904:h=1056";
     Must(cropGraph.Contains(expectedCrop)&&cropGraph.IndexOf(expectedCrop,StringComparison.Ordinal)<cropGraph.IndexOf("[basevk]",StringComparison.Ordinal)&&cropGraph.EndsWith(resizeTail),"A08c prepared crop "+order+" "+margins);
     Must((cropGraph.IndexOf(expectedCrop,StringComparison.Ordinal)>cropGraph.IndexOf("libplacebo=",StringComparison.Ordinal))==(order=="true"),"A08c crop order");
     if(order=="true"&&margins=="7,11,9,13")Must(cropGraph.Contains("format=yuv444p10le,"+expectedCrop),"A08c odd crop chroma");
     Must(Graph(cropNew)==cropGraph.Substring(0,cropGraph.Length-resizeTail.Length)+",hwupload=derive_device=cuda[vout]","A08c crop/Resize/Plate graph changed");
     Must(cropOld.Contains("-pix_fmt")&&!cropNew.Contains("-pix_fmt")&&cropNew.Contains("main10"),"A08c CUDA contract");
    }
   }
   s["FG_FRAME_MODE"]="LETTERBOX";Must(!Graph(Plan(root,input,m,c,s)).Contains("hwupload=derive_device=cuda"),"A08c bars protection");
   s["FG_FRAME_MODE"]="CROP";s["FG_RESIZE_MODE"]="OFF";Must(!Graph(Plan(root,input,m,c,s)).Contains("hwupload=derive_device=cuda"),"A08c crop-only protection");s["FG_RESIZE_MODE"]="720";
   s.Remove("FG_CINEMATIC_FRAME");s.Remove("FG_FRAME_MODE");s.Remove("FG_CROP_MARGINS");s.Remove("FG_RESIZE_CROP_MARGINS");s.Remove("FG_RESIZE_CROP_AFTER");
   s["FG_FPS_MODE"]="AUTO";
   foreach(string geometry in new[]{"OFF","720"}) {
    s["FG_RESIZE_MODE"]=geometry;
    foreach(string rate in new[]{"60000/1001","25/1","24000/1001"}) {
     Set(m,"AvgFrameRate",rate);
     Prop(c,"VulkanP010CudaHevcAvailable",false);List<string> autoOld=Plan(root,input,m,c,s);
     Prop(c,"VulkanP010CudaHevcAvailable",true);List<string> autoNew=Plan(root,input,m,c,s);
     string autoGraph=Graph(autoOld), target=rate=="25/1"?"24":"24000/1001";
     Must(autoGraph.EndsWith(resizeTail)&&autoGraph.Contains("[1:v:0]fps="+target+","),"A08d Plate cadence");
     Must(autoGraph.StartsWith("[0:v:0]fps="+target+",",StringComparison.Ordinal)==(rate!="24000/1001"),"A08d source cadence");
     Must(Graph(autoNew)==autoGraph.Substring(0,autoGraph.Length-resizeTail.Length)+",hwupload=derive_device=cuda[vout]","A08d changed graph");
     Must(autoOld.Contains("-pix_fmt")&&!autoNew.Contains("-pix_fmt")&&autoNew.Contains("main10"),"A08d CUDA contract");
    }
   }
   Set(m,"AvgFrameRate","24000/1001");s["FG_FPS_MODE"]="SOURCE";
   s["FG_RESIZE_MODE"]="OFF";s.Remove("FG_RESIZE_ALGORITHM");
   string lut=Path.Combine(root,"test.cube");File.WriteAllText(lut,"LUT_3D_SIZE 2\n0 0 0\n1 0 0\n0 1 0\n1 1 0\n0 0 1\n1 0 1\n0 1 1\n1 1 1\n");
   s["FG_GRAIN_ENABLED"]="0";s["FG_LUT_PATH"]=lut;s["FG_LUT_STRENGTH"]="75";s["FG_LUT_PROCESSING_MODE"]="GPU";
   Set(m,"PixelFormat","yuv420p10le");Set(m,"SampleAspectRatio","1:1");Set(m,"ColorSpace","bt709");Set(m,"ColorPrimaries","bt709");Set(m,"ColorTransfer","bt709");
   foreach(string range in new[]{"tv","pc"}){
    Set(m,"ColorRange",range);List<string> gpu=Plan(root,input,m,c,s);string graph=Graph(gpu);string code=range=="pc"?"full":"limited";
    Must(graph.Contains("setparams=range="+code)&&graph.Contains("lut_type=normalized:format=p010le:colorspace=bt709:range="+code)&&graph.EndsWith(",hwupload=derive_device=cuda[vout]")&&!graph.Contains("hwdownload"),"A13 GPU LUT production graph/range");
    Must(gpu[gpu.LastIndexOf("-color_range")+1]==range&&gpu[gpu.LastIndexOf("-colorspace")+1]=="bt709"&&gpu.Contains("hevc_nvenc"),"GPU LUT output labels");
    Must(!gpu.Contains("-pix_fmt")&&gpu.Contains("main10")&&gpu.Contains("0:a?")&&gpu.Contains("copy")&&gpu[gpu.IndexOf("-init_hw_device")+1].EndsWith(",disable_multiplane=1,disable_host_image_copy=1"),"A13 CUDA encoder contract");
    Prop(c,"VulkanP010CudaHevcAvailable",false);List<string> noInterop=Plan(root,input,m,c,s);Must(Graph(noInterop).Contains("lut3d=")&&!Graph(noInterop).Contains("hwupload=derive_device=cuda")&&noInterop.Contains("-pix_fmt"),"A13 missing capability changed fallback");Prop(c,"VulkanP010CudaHevcAvailable",true);
    s["FG_LUT_PROCESSING_MODE"]="CPU";string cpuGraph=Graph(Plan(root,input,m,c,s));Must(cpuGraph.Contains("lut3d=")&&!cpuGraph.Contains("hwupload=derive_device=cuda"),"Explicit CPU LUT changed");s["FG_LUT_PROCESSING_MODE"]="GPU";
   }
   s["FG_LUT_STRENGTH"]="0";string bypass=Graph(Plan(root,input,m,c,s));Must(!bypass.Contains("lut_type=normalized")&&!bypass.Contains("lut3d=")&&!bypass.Contains("hwupload=derive_device=cuda"),"A13 zero strength bypass changed");s["FG_LUT_STRENGTH"]="75";
   // R16a: real standalone HEVC graph, source matrix and independently effective tags.
   foreach(string matrix in new[]{"smpte170m","bt470bg"})foreach(string range in new[]{"tv","pc"})
   foreach(string pix in new[]{"yuv420p","yuv420p10le"})foreach(string tag in new[]{matrix,"unknown"}){
    Set(m,"ColorSpace",matrix);Set(m,"ColorRange",range);Set(m,"ColorPrimaries",tag);Set(m,"ColorTransfer",tag);
    Set(m,"FieldOrder",tag=="unknown"?"unknown":"progressive");Set(m,"PixelFormat",pix);Set(m,"SampleAspectRatio","8:9");
    string eff=tag=="unknown"?"bt709":tag,levels=range=="pc"?"full":"limited";
    List<string> r16=Plan(root,input,m,c,s);string g=Graph(r16);
    Must(g.Contains("setparams=range="+levels+":color_primaries="+eff+":color_trc="+eff+":colorspace="+matrix)&&
        g.Contains("lut_type=normalized:format=p010le:colorspace="+matrix+":range="+levels+":color_primaries="+eff+":color_trc="+eff)&&
        g.EndsWith(",hwupload=derive_device=cuda[vout]")&&!g.Contains("hwdownload")&&!g.Contains("lut3d=")&&!r16.Contains("-pix_fmt")&&r16.Contains("main10")&&r16.Contains("0:a?"),"R16a actual GPU source domain");
    Must(r16[r16.LastIndexOf("-color_range")+1]==range&&r16[r16.LastIndexOf("-colorspace")+1]==matrix&&r16[r16.LastIndexOf("-color_primaries")+1]==eff&&r16[r16.LastIndexOf("-color_trc")+1]==eff,"R16a actual labels");
   }
   Prop(c,"VulkanP010CudaHevcAvailable",false);Must(Graph(Plan(root,input,m,c,s)).Contains("lut3d="),"R16a missing interop fallback");Prop(c,"VulkanP010CudaHevcAvailable",true);
   s["FG_LUT_PROCESSING_MODE"]="CPU";Must(Graph(Plan(root,input,m,c,s)).Contains("lut3d="),"R16a CPU selection unchanged");s["FG_LUT_PROCESSING_MODE"]="GPU";
   Set(m,"ColorSpace","smpte170m");Set(m,"ColorPrimaries","bt2020");Set(m,"ColorTransfer","bt709");Must(!Graph(Plan(root,input,m,c,s)).Contains("lut_type=normalized"),"R16a incompatible primaries admitted");
   Set(m,"FieldOrder","progressive");Set(m,"SampleAspectRatio","1:1");Set(m,"PixelFormat","yuv420p10le");
   Console.WriteLine("PASS R16a real HEVC BT.601 standalone GPU LUT production contracts (GPU NOT_RUN)");
   Set(m,"ColorRange","");Set(m,"ColorSpace","");Set(m,"ColorPrimaries","");Set(m,"ColorTransfer","");
   List<string> unknown=Plan(root,input,m,c,s);Must(Graph(unknown).StartsWith("[0:v:0]setparams=range=limited")&&Graph(unknown).Contains("lut_type=normalized:format=p010le:colorspace=bt709:range=limited")&&Graph(unknown).EndsWith(",hwupload=derive_device=cuda[vout]"),"Unknown SDR GPU plan");
   Must(unknown[unknown.LastIndexOf("-color_range")+1]=="tv"&&unknown[unknown.LastIndexOf("-colorspace")+1]=="bt709","Unknown SDR output labels");
   s["FG_LUT_PROCESSING_MODE"]="CPU";List<string> cpu=Plan(root,input,m,c,s);Must(Graph(cpu).StartsWith("[0:v:0]setparams=range=limited")&&Graph(cpu).Contains("lut3d="),"Unknown SDR CPU interpretation");s["FG_LUT_PROCESSING_MODE"]="GPU";
   Set(m,"ColorRange","pc");Set(m,"ColorPrimaries","bt709");Set(m,"ColorTransfer","bt709");
   Set(m,"ColorSpace","bt709");
   List<string> taggedPc=Plan(root,input,m,c,s);Set(m,"PixelFormat","yuvj420p");Set(m,"SampleAspectRatio","4:3");
   List<string> legacy=Plan(root,input,m,c,s);string legacyGraph=Graph(legacy),pcGraph=Graph(taggedPc);
   // The staged filename is unique per plan; compare the invariant filter sequence instead.
   Must(System.Text.RegularExpressions.Regex.Replace(legacyGraph,@"__FGS_G04C_[a-f0-9]+\.cube","stage.cube")==System.Text.RegularExpressions.Regex.Replace(pcGraph,@"__FGS_G04C_[a-f0-9]+\.cube","stage.cube"),"Legacy SAR graph differs from validated PC graph");
   Must(legacy[legacy.LastIndexOf("-color_range")+1]=="pc"&&legacy[legacy.LastIndexOf("-colorspace")+1]=="bt709"&&!legacyGraph.Contains("setsar="),"Legacy PC tags/SAR graph");
   Set(m,"ColorRange","tv");Must(Graph(Plan(root,input,m,c,s)).Contains("lut3d="),"Conflicting yuvj TV guard");
   Set(m,"PixelFormat","yuv420p10le");Set(m,"ColorRange","tv");s["FG_GRAIN_ENABLED"]="1";Must(Graph(Plan(root,input,m,c,s)).Contains("lut_type=normalized")&&Graph(Plan(root,input,m,c,s)).Contains("hwupload=derive_device=cuda"),"TV non-square Plate+LUT excluded");
   Set(m,"ColorRange","pc");List<string> combo=Plan(root,input,m,c,s);string cg=Graph(combo);
   Must(cg.Contains("lut_type=normalized:format=p010le:colorspace=bt709:range=full")&&cg.Contains("[basevk][grainvk]blend_vulkan=all_mode=overlay")&&cg.EndsWith(",hwupload=derive_device=cuda[vout]")&&!cg.Contains("hwdownload"),"PC GPU LUT+Plate graph");
   Must(combo[combo.LastIndexOf("-color_range")+1]=="pc"&&combo[combo.LastIndexOf("-colorspace")+1]=="bt709","PC combined output tags");
   s["FG_LUT_PROCESSING_MODE"]="CPU";string refGraph=Graph(Plan(root,input,m,c,s));Must(refGraph.Contains("lut3d=")&&refGraph.Contains("blend_vulkan")&&!refGraph.Contains("hwupload=derive_device=cuda"),"PC CPU reference route changed");
   s["FG_LUT_PROCESSING_MODE"]="GPU";
   // A08e: actual AUTO + GPU Normalized + Plate graph keeps LUT semantics and cadence.
   Set(m,"SampleAspectRatio","1:1");
   foreach(string range in new[]{"tv","pc"}){
    Set(m,"ColorRange",range);Set(m,"AvgFrameRate","24000/1001");s["FG_FPS_MODE"]="SOURCE";
    string sourceGraph=Graph(Plan(root,input,m,c,s));
    Set(m,"AvgFrameRate","30000/1001");s["FG_FPS_MODE"]="AUTO";
    List<string> autoLut=Plan(root,input,m,c,s);string autoLutGraph=Graph(autoLut);
    Func<string,string> stableCube=x=>System.Text.RegularExpressions.Regex.Replace(x,@"__FGS_G04C_[a-f0-9]+\.cube","stage.cube");
    Must(stableCube(autoLutGraph)==stableCube(sourceGraph.Replace("[0:v:0]","[0:v:0]fps=24000/1001,")),"A08e AUTO changed normalized LUT/Plate graph");
    Must(autoLutGraph.EndsWith(",hwupload=derive_device=cuda[vout]")&&!autoLutGraph.Contains("hwdownload")&&autoLut[autoLut.LastIndexOf("-color_range")+1]==range&&!autoLut.Contains("-pix_fmt"),"A08e output CUDA/range");
    s["FG_LUT_PROCESSING_MODE"]="CPU";string cpuAuto=Graph(Plan(root,input,m,c,s));Must(cpuAuto.Contains("lut3d=")&&!cpuAuto.Contains("hwupload=derive_device=cuda"),"A08e explicit CPU changed");
    s["FG_LUT_PROCESSING_MODE"]="GPU";Prop(c,"VulkanP010CudaHevcAvailable",false);Must(!Graph(Plan(root,input,m,c,s)).Contains("hwupload=derive_device=cuda"),"A08e capability guard");Prop(c,"VulkanP010CudaHevcAvailable",true);
   }
   // A08f: original Resize (and prepared Crop) precedes normalized LUT; no algorithm substitution.
   foreach(string range in new[]{"tv","pc"}) {
    Set(m,"ColorRange",range);
    foreach(string algorithm in new[]{"LANCZOS","EWA_SHARP","EWA_SHARP_HQ"}) {
     s["FG_RESIZE_MODE"]="720";s["FG_RESIZE_ALGORITHM"]=algorithm;
     s.Remove("FG_LUT_PATH");string noLut=Graph(Plan(root,input,m,c,s));s["FG_LUT_PATH"]=lut;
     List<string> resizeLut=Plan(root,input,m,c,s);string rg=Graph(resizeLut);
     int boundary=noLut.IndexOf("format=p010le",StringComparison.Ordinal);
     Must(boundary>0&&rg.StartsWith(noLut.Substring(0,boundary),StringComparison.Ordinal),"A08f original Resize prefix "+algorithm);
     Must(rg.IndexOf("libplacebo=w=1280:h=720",StringComparison.Ordinal)<rg.IndexOf("libplacebo=lut=",StringComparison.Ordinal)&&rg.Contains("lut_type=normalized:format=p010le:colorspace=bt709:range="+(range=="pc"?"full":"limited"))&&rg.Contains("scale_vulkan=w=1280:h=720")&&rg.EndsWith(",hwupload=derive_device=cuda[vout]"),"A08f graph "+algorithm);
     Must(resizeLut[resizeLut.LastIndexOf("-color_range")+1]==range&&!resizeLut.Contains("-pix_fmt"),"A08f CUDA/range");
     s["FG_LUT_PROCESSING_MODE"]="CPU";string cpuResize=Graph(Plan(root,input,m,c,s));Must(cpuResize.Contains("lut3d=")&&!cpuResize.Contains("hwupload=derive_device=cuda"),"A08f explicit CPU protected");s["FG_LUT_PROCESSING_MODE"]="GPU";
    }
   }
   s["FG_RESIZE_ALGORITHM"]="LANCZOS";s["FG_RESIZE_CROP_AFTER"]="true";s["FG_CINEMATIC_FRAME"]="1";s["FG_FRAME_MODE"]="CROP";s["FG_RESIZE_CROP_MARGINS"]="8,12,8,12";
   string cropLut=Graph(Plan(root,input,m,c,s));
   Must(cropLut.Contains("crop=w=1264:h=696")&&cropLut.IndexOf("crop=w=1264:h=696",StringComparison.Ordinal)<cropLut.IndexOf("libplacebo=lut=",StringComparison.Ordinal)&&cropLut.Contains("scale_vulkan=w=1264:h=696")&&cropLut.EndsWith(",hwupload=derive_device=cuda[vout]"),"A08f prepared Crop LUT");
   s["FG_FRAME_MODE"]="LETTERBOX";Must(!Graph(Plan(root,input,m,c,s)).Contains("lut_type=normalized"),"A08f bars protected");
   s.Remove("FG_CINEMATIC_FRAME");s.Remove("FG_FRAME_MODE");s.Remove("FG_RESIZE_CROP_MARGINS");s.Remove("FG_RESIZE_CROP_AFTER");
   Prop(c,"VulkanP010CudaHevcAvailable",false);Must(!Graph(Plan(root,input,m,c,s)).Contains("hwupload=derive_device=cuda"),"A08f capability protected");Prop(c,"VulkanP010CudaHevcAvailable",true);
   Set(m,"ColorRange","");Set(m,"ColorSpace","");Set(m,"ColorPrimaries","");Set(m,"ColorTransfer","");
   Must(Graph(Plan(root,input,m,c,s)).StartsWith("[0:v:0]fps=24000/1001,setparams=range=limited",StringComparison.Ordinal),"A08f default signal before Resize");
   Set(m,"ColorRange","pc");Set(m,"ColorSpace","bt709");Set(m,"ColorPrimaries","bt709");Set(m,"ColorTransfer","bt709");
   s["FG_RESIZE_MODE"]="OFF";s.Remove("FG_RESIZE_ALGORITHM");
   Set(m,"AvgFrameRate","24000/1001");s["FG_FPS_MODE"]="SOURCE";
   s["FG_LUT_PROCESSING_MODE"]="GPU";Set(m,"ColorSpace","bt470bg");
   // R16b replaces only the ordinary, non-Grade BT.601 LUT + Plate exclusion.
   List<string> r16b=Plan(root,input,m,c,s);string r16bGraph=Graph(r16b);
   Must(r16bGraph.Contains("lut_type=normalized:format=p010le:colorspace=bt470bg:range=full")&&r16bGraph.Contains("blend_vulkan=")&&
        r16bGraph.EndsWith(",hwupload=derive_device=cuda[vout]")&&r16b[r16b.LastIndexOf("-colorspace")+1]=="bt470bg","R16b ordinary BT.601 combination");
   s["FG_LUT_PROCESSING_MODE"]="CPU";Must(!Graph(Plan(root,input,m,c,s)).Contains("lut_type=normalized"),"R16b explicit CPU selection changed");
   s["FG_LUT_PROCESSING_MODE"]="GPU";s["FG_FPS_MODE"]="AUTO";Set(m,"AvgFrameRate","25/1");
   Must(!Graph(Plan(root,input,m,c,s)).Contains("lut_type=normalized"),"R16b must not widen unverified AUTO Plate");
   s["FG_FPS_MODE"]="SOURCE";Set(m,"AvgFrameRate","24000/1001");
   // A08g uses the real bridge to compose the active recipe (not a synthetic prepared cube).
   Set(m,"ColorSpace","bt709");Set(m,"PathValue",input);Set(m,"VideoCodec","h264");Set(m,"VideoStreamCount",1);
   Set(m,"FormatName","mov,mp4,m4a,3gp,3g2,mj2");
   Set(m,"Identity",T("MediaProbeIdentity").GetMethod("Capture",S).Invoke(null,new object[]{input,Path.Combine(root,"ffprobe.exe")}));
   s["FG_COLOR_GRADE"]="0,10,0,0,0,0,0,0,0,0,0,0";
   s["FG_COLOR_ENABLED"]="1";
   foreach(string range in new[]{"tv","pc"}){
    Set(m,"ColorRange",range);
    if(range=="tv")s.Remove("FG_LUT_PATH");else s["FG_LUT_PATH"]=lut;
    foreach(string geometry in new[]{"OFF","720"}){
     s["FG_RESIZE_MODE"]=geometry;Set(m,"AvgFrameRate",geometry=="OFF"?"24000/1001":"30000/1001");s["FG_FPS_MODE"]=geometry=="OFF"?"SOURCE":"AUTO";
     List<string> grade=GradePlan(root,input,m,c,s);string gg=Graph(grade);
     Must(gg.Contains("lut_type=normalized:format=p010le:colorspace=bt709:range="+(range=="pc"?"full":"limited"))&&gg.EndsWith(",hwupload=derive_device=cuda[vout]")&&!grade.Contains("-pix_fmt"),"A08g grade GPU/CUDA/range");
     Must(grade[grade.LastIndexOf("-color_range")+1]==range&&grade[grade.Count-1].Contains("_CC_")&&grade[grade.Count-1].Contains("_G"),"A08g tags and grade naming");
     Must(gg.Contains("libplacebo=w=1280:h=720")== (geometry=="720"),"A08g geometry");
     if(geometry=="720")Must(gg.StartsWith("[0:v:0]fps=24000/1001,")&&gg.IndexOf("libplacebo=w=1280:h=720",StringComparison.Ordinal)<gg.IndexOf("libplacebo=lut=",StringComparison.Ordinal),"A08g cadence/geometry order");
     s["FG_LUT_PROCESSING_MODE"]="CPU";string cpuGrade=Graph(GradePlan(root,input,m,c,s));Must(cpuGrade.Contains("lut3d=")&&!cpuGrade.Contains("hwupload=derive_device=cuda"),"A08g CPU grade protected");s["FG_LUT_PROCESSING_MODE"]="GPU";
    }
   }
   Prop(c,"VulkanP010CudaHevcAvailable",false);Must(!Graph(GradePlan(root,input,m,c,s)).Contains("hwupload=derive_device=cuda"),"A08g capability protected");Prop(c,"VulkanP010CudaHevcAvailable",true);
   // Composed LUT naming: bridge must preserve original base name/strength, not random temp name.
   s["FG_RESIZE_MODE"]="OFF";s["FG_FPS_MODE"]="SOURCE";Set(m,"AvgFrameRate","24000/1001");
   s["FG_LUT_PATH"]=lut;s["FG_LUT_STRENGTH"]="75";
   var plan75=GradePlan(root,input,m,c,s);string name75=Path.GetFileName(plan75[plan75.Count-1]);
   var same75=GradePlan(root,input,m,c,s);Must(name75==Path.GetFileName(same75[same75.Count-1])&&name75.Contains("_LUT_test_75_CC_"),"Stable combined LUT naming "+name75);
   s["FG_LUT_STRENGTH"]="50";var plan50=GradePlan(root,input,m,c,s);string name50=Path.GetFileName(plan50[plan50.Count-1]);Must(name50.Contains("_LUT_test_50_CC_")&&name75!=name50,"Original LUT strength naming");
   string other=Path.Combine(root,"different");Directory.CreateDirectory(other);string otherLut=Path.Combine(other,"test.cube");
   File.WriteAllText(otherLut,File.ReadAllText(lut).Replace("1 0 0","0.7 0 0"));s["FG_LUT_PATH"]=otherLut;s["FG_LUT_STRENGTH"]="75";
   var otherPlan=GradePlan(root,input,m,c,s);Must(Path.GetFileName(otherPlan[otherPlan.Count-1])!=name75,"Same basename distinct LUT content collision");
   s["FG_LUT_STRENGTH"]="0";var zeroGrade=GradePlan(root,input,m,c,s);s.Remove("FG_LUT_PATH");var noBaseGrade=GradePlan(root,input,m,c,s);
   Must(Path.GetFileName(zeroGrade[zeroGrade.Count-1])==Path.GetFileName(noBaseGrade[noBaseGrade.Count-1])&&!zeroGrade[zeroGrade.Count-1].Contains("_LUT_"),"Inactive base grade-only naming");
   // A11: only change the Digital Grain tail, not the existing CPU LUT or composed recipe.
   var digital=new Dictionary<string,string>(s);
   digital["FG_GRAIN_ENGINE"]="PROCEDURAL";digital["FG_GRAIN_ENABLED"]="1";digital["FG_LUT_PATH"]=lut;digital["FG_LUT_STRENGTH"]="75";
   digital["FG_LUT_PROCESSING_MODE"]="CPU";digital["FG_COLOR_ENABLED"]="1";
   Set(m,"ColorRange","tv");Set(m,"ColorSpace","bt709");Set(m,"ColorPrimaries","bt709");Set(m,"ColorTransfer","bt709");
   Prop(c,"VulkanP010CudaHevcAvailable",false);var dgOld=GradePlan(root,input,m,c,digital);
   Prop(c,"VulkanP010CudaHevcAvailable",true);var dgNew=GradePlan(root,input,m,c,digital);
   Func<string,string> stableDg=x=>System.Text.RegularExpressions.Regex.Replace(x,@"__FGS_LUT_[a-f0-9]+\.cube","stage.cube");
   string dgBefore=Graph(dgOld),dgAfter=Graph(dgNew);
   int dgOldBoundary=dgBefore.IndexOf("[procbase];[procbase]split=4",StringComparison.Ordinal),dgNewBoundary=dgAfter.IndexOf(",hwupload,libplacebo=format=p010le:peak_detect=0:dithering=none:custom_shader_path=__FGS_G05D_",StringComparison.Ordinal);
   Must(dgOldBoundary>0&&dgNewBoundary>0&&stableDg(dgBefore.Substring(0,dgOldBoundary))==stableDg(dgAfter.Substring(0,dgNewBoundary)),"A11 composed CPU LUT prefix changed");
   Must(dgAfter.EndsWith(",hwupload=derive_device=cuda[vout]")&&!dgNew.Contains("-pix_fmt")&&!dgAfter.Contains("noise=c0s=100")&&dgNew[dgNew.Count-1].Contains("_CC_"),"A11 composed LUT Digital Grain tail/name");
   digital.Remove("FG_COLOR_GRADE");digital["FG_COLOR_ENABLED"]="0";
   var dgPlain=Plan(root,input,m,c,digital);Must(Graph(dgPlain).Contains("lut3d=")&&Graph(dgPlain).Contains("custom_shader_path=__FGS_G05D_"),"A11 plain CPU LUT");
   Set(m,"ColorRange","pc");var pcPlain=Plan(root,input,m,c,digital);Must(Graph(pcPlain).Contains("lut3d=")&&Graph(pcPlain).Contains("custom_shader_path=__FGS_G05D_")&&pcPlain[pcPlain.LastIndexOf("-color_range")+1]=="pc","A11 PC CPU LUT");
   Set(m,"ColorRange","tv");
   Prop(c,"H264Available",true);digital["FG_MODE"]="H264";
   var dgH264=Plan(root,input,m,c,digital);Must(Graph(dgH264).Contains("lut3d=")&&Graph(dgH264).EndsWith(",hwupload=derive_device=cuda,scale_cuda=format=nv12[vout]")&&!dgH264.Contains("-pix_fmt"),"A11 H264 CPU LUT");
   digital["FG_MODE"]="HEVC";digital["FG_SVP_INTERPOLATE"]="1";digital["FG_INTERPOLATION_ENGINE"]="FRUC";digital["FG_INTERPOLATION_TARGET_FPS"]="2x";digital["FG_FRUC_PERF"]="medium";digital["FG_FRUC_GRID"]="4";
   T("SharedFrucCore").GetMethod("RestoreVerifiedPreflight",S).Invoke(null,new object[]{Path.Combine(root,"ffmpeg.exe"),"medium","4","plan-only","grid_supported=1,2,4"});
   int dgFrucRoute;var dgFruc=FrucPlan(root,input,m,c,digital,out dgFrucRoute);string dgFrucGraph=Graph(dgFruc);
   Must(dgFrucGraph.IndexOf("fruc_vulkan=",StringComparison.Ordinal)>=0&&dgFrucGraph.IndexOf("fruc_vulkan=",StringComparison.Ordinal)<dgFrucGraph.IndexOf("lut3d=",StringComparison.Ordinal)&&dgFrucGraph.IndexOf("lut3d=",StringComparison.Ordinal)<dgFrucGraph.IndexOf("custom_shader_path=__FGS_G05D_",StringComparison.Ordinal)&&dgFrucGraph.EndsWith(",hwupload=derive_device=cuda[vout]"),"A11 FRUC -> CPU LUT -> GPU grain order");
   digital["FG_LUT_PROCESSING_MODE"]="GPU";
   var dgGpuFruc=FrucPlan(root,input,m,c,digital,out dgFrucRoute);string dgGpuFrucGraph=Graph(dgGpuFruc);
   Must(dgGpuFrucGraph.IndexOf("fruc_vulkan=",StringComparison.Ordinal)<dgGpuFrucGraph.IndexOf("lut_type=normalized",StringComparison.Ordinal)&&dgGpuFrucGraph.Contains("hwdownload,format=p010le,format=yuv420p,hwupload,libplacebo=format=p010le:peak_detect=0:dithering=none:custom_shader_path=__FGS_G05D_")&&dgGpuFrucGraph.EndsWith(",hwupload=derive_device=cuda[vout]"),"A11 GPU LUT/FRUC quantization and CUDA boundary");
   digital.Remove("FG_SVP_INTERPOLATE");digital.Remove("FG_INTERPOLATION_ENGINE");digital.Remove("FG_INTERPOLATION_TARGET_FPS");
   // AV1 uses its own original tetrahedral prefix and IVF clock; verify through production grade composition.
   var avGrade=new Dictionary<string,string>(digital);
   avGrade["FG_MODE"]="AV1";avGrade["FG_COLOR_ENABLED"]="1";avGrade["FG_COLOR_GRADE"]="4,0,0,0,0,0,0,0,0,0,0,0";avGrade["FG_LUT_PROCESSING_MODE"]="CPU";
   Prop(c,"Av1Available",true);
   Prop(c,"VulkanP010CudaHevcAvailable",false);var avOld=GradePlan(root,input,m,c,avGrade);
   Prop(c,"VulkanP010CudaHevcAvailable",true);var avNew=GradePlan(root,input,m,c,avGrade);
   string avBefore=Graph(avOld),avAfter=Graph(avNew);
   int avOldBoundary=avBefore.IndexOf("[baseout];[baseout]split=4",StringComparison.Ordinal),avNewBoundary=avAfter.IndexOf(",hwupload,libplacebo=format=p010le:peak_detect=0:dithering=none:custom_shader_path=__FGS_G05D_",StringComparison.Ordinal);
   Must(avOldBoundary>0&&avNewBoundary>0&&stableDg(avBefore.Substring(0,avOldBoundary))==stableDg(avAfter.Substring(0,avNewBoundary)),"AV1 composed CPU LUT prefix changed");
   Must(avAfter.EndsWith(",hwupload=derive_device=cuda,setpts=PTS-STARTPTS[vout]")&&!avNew.Contains("-pix_fmt")&&avNew.Contains("ivf"),"AV1 CPU grade grain tail");
   avGrade["FG_LUT_PROCESSING_MODE"]="GPU";
   avGrade["FG_SVP_INTERPOLATE"]="1";avGrade["FG_INTERPOLATION_ENGINE"]="FRUC";avGrade["FG_INTERPOLATION_TARGET_FPS"]="2x";avGrade["FG_FRUC_PERF"]="medium";avGrade["FG_FRUC_GRID"]="4";
   object[] avP={root,input,m,avGrade,c,false,null,""};
   Must((bool)T("NativeExecutionPreparationCore").GetMethod("TryPrepareCore",S).Invoke(null,avP),"AV1 FRUC grade prepare: "+avP[7]);
   object avReq=Read(avP[6],"ExecutionRequest");
   try{
    var avStages=(System.Collections.IList)Read(avReq,"DirectStages");
    var avArgs=(IList<string>)Read(avStages[0],"FrucArguments");string avGraph=avArgs[avArgs.IndexOf("-filter_complex")+1];
    Must(avStages.Count==2&&((string)Read(avStages[1],"StageText")).StartsWith("AV1 container remux"),"AV1 FRUC grade must retain IVF/remux only");
    Must(avGraph.IndexOf("fruc_vulkan=",StringComparison.Ordinal)>=0&&avGraph.IndexOf("fruc_vulkan=",StringComparison.Ordinal)<avGraph.IndexOf("lut_type=normalized",StringComparison.Ordinal)&&avGraph.Contains("hwdownload,format=p010le,format=yuv420p,hwupload,libplacebo=format=p010le:peak_detect=0:dithering=none:custom_shader_path=__FGS_G05D_")&&avGraph.EndsWith(",hwupload=derive_device=cuda[vout]")&&!avArgs.Contains("-pix_fmt")&&avArgs.Contains("ivf")&&avArgs.Contains("-enc_time_base:v"),"AV1 GPU grade FRUC graph");
    var avFiles=(IList<string>)Read(avReq,"TemporaryFiles");
    Must(avFiles.Count==5&&File.Exists(avFiles[1])&&File.Exists(avFiles[2])&&Path.GetDirectoryName(avFiles[1])==(string)Read(avReq,"WorkingDirectory")&&Path.GetDirectoryName(avFiles[2])==(string)Read(avReq,"WorkingDirectory"),"AV1 LUT/hook staging and ownership");
    Must(((IList<string>)Read(avReq,"OutputFiles"))[0].EndsWith("_G.mkv")&&((string)Read(avReq,"PixelGrainCleanFilter")).Contains("lut_type=normalized"),"AV1 GPU grade name and clean sample");
   }finally{T("BridgeExecutionCore").GetMethod("CleanupTemporaryFiles",S).Invoke(null,new[]{avReq});}
   avGrade["FG_LUT_PROCESSING_MODE"]="CPU";var avCpuFruc=GradePlan(root,input,m,c,avGrade);Must(Graph(avCpuFruc).IndexOf("fruc_vulkan=",StringComparison.Ordinal)<Graph(avCpuFruc).IndexOf("lut3d=",StringComparison.Ordinal)&&Graph(avCpuFruc).Contains("custom_shader_path=__FGS_G05D_"),"AV1 CPU grade FRUC");
   Set(m,"ColorRange","pc");var avPc=GradePlan(root,input,m,c,avGrade);Must(Graph(avPc).Contains("custom_shader_path=__FGS_G05D_")&&!avPc.Contains("-pix_fmt")&&avPc[avPc.LastIndexOf("-color_range")+1]=="pc"&&Graph(avPc).Contains("fruc_vulkan="),"AV1 PC CPU grade FRUC");Set(m,"ColorRange","tv");
   digital["FG_COLOR_ENABLED"]="1";digital["FG_COLOR_GRADE"]="4,0,0,0,0,0,0,0,0,0,0,0";
   var dgGpuGrade=GradePlan(root,input,m,c,digital);string dgGpuGradeGraph=Graph(dgGpuGrade);
   Must(dgGpuGradeGraph.Contains("lut_type=normalized:format=p010le:colorspace=bt709:range=limited")&&dgGpuGradeGraph.Contains("hwdownload,format=p010le,format=yuv420p,hwupload,libplacebo=format=p010le:peak_detect=0:dithering=none:custom_shader_path=__FGS_G05D_")&&dgGpuGradeGraph.EndsWith(",hwupload=derive_device=cuda[vout]")&&dgGpuGrade[dgGpuGrade.Count-1].Contains("_CC_")&&dgGpuGrade[dgGpuGrade.Count-1].Contains("_G.")&&!dgGpuGrade.Contains("-pix_fmt"),"A11 composed GPU LUT/8-bit grain boundary/name");
   Prop(c,"VulkanP010CudaHevcAvailable",false);Must(!Graph(GradePlan(root,input,m,c,digital)).Contains("custom_shader_path=__FGS_G05D_"),"A11 GPU grade capability guard");Prop(c,"VulkanP010CudaHevcAvailable",true);
   // Missing source labels are interpreted before FRUC, Resize and CPU RGB conversion.
   foreach(string defaultCodec in new[]{"HEVC","AV1"})
   foreach(string defaultMode in new[]{"CPU","GPU"})
   foreach(bool defaultFruc in new[]{false,true})
   foreach(string defaultRange in new[]{"tv",""}){
    Set(m,"ColorRange",defaultRange);Set(m,"ColorSpace","");Set(m,"ColorPrimaries","unknown");Set(m,"ColorTransfer","unspecified");
    var defaultGrade=new Dictionary<string,string>(avGrade);
    defaultGrade["FG_MODE"]=defaultCodec;defaultGrade["FG_LUT_PROCESSING_MODE"]=defaultMode;defaultGrade["FG_SVP_INTERPOLATE"]=defaultFruc?"1":"0";
    string missingPrefix="[0:v:0]setparams="+(defaultRange==""?"range=limited:":"")+"color_primaries=bt709:color_trc=bt709:colorspace=bt709,";
    var defaultArgs=GradePlan(root,input,m,c,defaultGrade);string defaultGraph=Graph(defaultArgs);
    int defaultLut=defaultGraph.IndexOf(defaultMode=="GPU"?"lut_type=normalized":"lut3d=",StringComparison.Ordinal);
    Must(defaultGraph.StartsWith(missingPrefix,StringComparison.Ordinal)&&defaultLut>0&&defaultGraph.IndexOf("custom_shader_path=__FGS_G05D_",StringComparison.Ordinal)>defaultLut&&!defaultArgs.Contains("-pix_fmt"),"A11 missing SDR LUT defaults: "+defaultGraph);
    foreach(string tag in new[]{"-color_range","-color_primaries","-color_trc","-colorspace"})Must(defaultArgs.Contains(tag)&&defaultArgs[defaultArgs.LastIndexOf(tag)+1]==(tag=="-color_range"?"tv":"bt709"),"Missing SDR output color "+tag);
    if(defaultFruc){
     int defaultRoute;
     var frucDefaults=FrucPlan(root,input,m,c,defaultGrade,out defaultRoute,true);
     string frucDefaultsGraph=Graph(frucDefaults);
     Must(frucDefaultsGraph.StartsWith(missingPrefix,StringComparison.Ordinal)&&frucDefaultsGraph.IndexOf("fruc_vulkan=",StringComparison.Ordinal)>=missingPrefix.Length&&frucDefaultsGraph.IndexOf("fruc_vulkan=",StringComparison.Ordinal)<frucDefaultsGraph.IndexOf(defaultMode=="GPU"?"lut_type=normalized":"lut3d=",StringComparison.Ordinal),"Missing SDR defaults before FRUC");
    }
   }
   Set(m,"ColorRange","tv");Set(m,"ColorSpace","smpte170m");Set(m,"ColorPrimaries","smpte170m");Set(m,"ColorTransfer","bt709");
   Must(!Graph(GradePlan(root,input,m,c,digital)).Contains("custom_shader_path=__FGS_G05D_"),"Explicit non-709 LUT guard");
   Set(m,"ColorSpace","bt709");Set(m,"ColorPrimaries","bt709");Set(m,"ColorTransfer","bt709");
   // Full-range PC LUT uses the original quantization and full-range shader.
   foreach(string rl06e_pcCodec in new[]{"HEVC","AV1","H264"})
   foreach(string rl06e_pcMode in new[]{"CPU","GPU"})
   foreach(bool rl06e_pcFruc in new[]{false,true}){
    Set(m,"ColorRange","pc");Set(m,"ColorSpace","bt709");Set(m,"ColorPrimaries","bt709");Set(m,"ColorTransfer","bt709");
    var rl06e_pcGrade=new Dictionary<string,string>(avGrade);
    rl06e_pcGrade["FG_MODE"]=rl06e_pcCodec;rl06e_pcGrade["FG_LUT_PROCESSING_MODE"]=rl06e_pcMode;rl06e_pcGrade["FG_SVP_INTERPOLATE"]=rl06e_pcFruc?"1":"0";
    var rl06e_pcArgs=GradePlan(root,input,m,c,rl06e_pcGrade);string rl06e_pcGraph=Graph(rl06e_pcArgs);
    int rl06e_pcLut=rl06e_pcGraph.IndexOf(rl06e_pcMode=="GPU"?"lut_type=normalized":"lut3d=",StringComparison.Ordinal);
    Must(rl06e_pcLut>=0&&rl06e_pcGraph.IndexOf("custom_shader_path=__FGS_G05D_",StringComparison.Ordinal)>rl06e_pcLut&&!rl06e_pcArgs.Contains("-pix_fmt")&&rl06e_pcArgs[rl06e_pcArgs.LastIndexOf("-color_range")+1]=="pc","A11 full-range LUT/encoder "+rl06e_pcCodec+" "+rl06e_pcMode+": "+rl06e_pcGraph);
    if(rl06e_pcMode=="GPU")Must(rl06e_pcGraph.Contains("lut_type=normalized:format=p010le:colorspace=bt709:range=full"),"PC GPU LUT full signal");
    if(rl06e_pcFruc)Must(rl06e_pcGraph.IndexOf("fruc_vulkan=",StringComparison.Ordinal)>=0&&rl06e_pcGraph.IndexOf("fruc_vulkan=",StringComparison.Ordinal)<rl06e_pcLut,"PC FRUC order");
   }
   Set(m,"ColorRange","pc");
   var rl06e_fullShader=(string)T("G05dDigitalGrainCore").GetMethod("Shader",S).Invoke(null,new object[]{m,1920,1080,55});
   Must(rl06e_fullShader.Contains("*255.0+0.0")&&rl06e_fullShader.Contains("(alpha8-0.0)*255.0/255.0"),"PC full-range shader coefficients");
   // Contradictory TV legacy yuvj must not enter this LUT path.
   Set(m,"ColorRange","tv");Set(m,"PixelFormat","yuvj420p");
   Must(!Graph(GradePlan(root,input,m,c,digital)).Contains("custom_shader_path=__FGS_G05D_"),"Contradictory TV yuvj guard");
   Set(m,"PixelFormat","yuv420p");Set(m,"ColorRange","pc");
   // A10: HDR-to-SDR retains the actual tone map, clock and SDR shader basis.
   digital["FG_HDR_POLICY"]="SDR";digital["FG_TONEMAP_ALGO"]="hable";digital["FG_LUT_PROCESSING_MODE"]="GPU";
   Set(m,"ColorSpace","bt2020nc");Set(m,"ColorPrimaries","bt2020");Set(m,"ColorTransfer","smpte2084");
   var dgHdrPlan=GradePlan(root,input,m,c,digital);
   string dgHdrGraph=Graph(dgHdrPlan);
   Must(dgHdrGraph.Contains("lut_type=normalized:format=p010le:colorspace=bt709:range=limited")&&dgHdrGraph.EndsWith(",hwupload=derive_device=cuda[vout]"),"A10 HDR converted LUT must use SDR TV");
   var dgHdrCore=T("SharedHdrPreprocessCore");var dgMerge=dgHdrCore.GetMethod("MergeEncodeArguments",S);
   foreach(string transfer in new[]{"smpte2084","arib-std-b67"}){
    Set(m,"ColorTransfer",transfer);
    var dgTone=(List<string>)dgHdrCore.GetMethod("BuildTunedToSdr",S).Invoke(null,new object[]{input,"unused.mkv",m,"hable",false,"",""});
    var dgGpuTone=(List<string>)dgHdrCore.GetMethod("BuildTunedGpuArguments",S).Invoke(null,new object[]{dgTone,"","hable"});
    foreach(var dgSelected in new[]{dgTone,dgGpuTone}){
     var dgMerged=(List<string>)dgMerge.Invoke(null,new object[]{dgHdrPlan,dgSelected,false,0.0,0.007,"NVIDIA GeForce RTX 4080",true});
     string dgMergedGraph=Graph(dgMerged);
     Must(dgMergedGraph.IndexOf("sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL",StringComparison.Ordinal)<dgMergedGraph.IndexOf("lut_type=normalized",StringComparison.Ordinal)&&dgMergedGraph.IndexOf("lut_type=normalized",StringComparison.Ordinal)<dgMergedGraph.IndexOf("custom_shader_path=__FGS_G05D_",StringComparison.Ordinal)&&dgMergedGraph.EndsWith(",hwupload=derive_device=cuda,setpts=PTS-STARTPTS+0.007/TB[vout]")&&dgMerged[dgMerged.IndexOf("-init_hw_device")+1].EndsWith(",disable_multiplane=1,disable_host_image_copy=1")&&dgMerged[dgMerged.LastIndexOf("-color_trc")+1]=="bt709"&&!dgMerged.Contains("-pix_fmt"),"A10 merged HDR SDR grain transport");
     var dgPreview=(List<string>)T("NativeGrainPreviewForm").GetMethod("BuildSdrPixelSampleArguments",S).Invoke(null,new object[]{dgSelected,"preview.mkv"});
     Must(dgPreview[dgPreview.IndexOf("-vf")+1]==dgSelected[dgSelected.IndexOf("-vf")+1]&&dgPreview.Contains("ffv1")&&dgPreview.Contains("yuv420p10le")&&dgPreview[dgPreview.LastIndexOf("-color_trc")+1]=="bt709"&&!dgPreview.Contains("hevc_nvenc"),"A10 preview uses production tone map losslessly");
    }
   }
   digital["FG_HDR_POLICY"]="PRESERVE";Must(!Graph(GradePlan(root,input,m,c,digital)).Contains("custom_shader_path=__FGS_G05D_"),"HDR Preserve must not use SDR grain");
   // R05h: actual AV1 grade preparation reuses R05c HDR merge and R05f LUT tail.
   var avHdrGrade=new Dictionary<string,string>(avGrade);
   avHdrGrade["FG_HDR_POLICY"]="SDR";
   Set(m,"ColorRange","tv");Set(m,"ColorSpace","bt2020nc");Set(m,"ColorPrimaries","bt2020");
   foreach(string avTransfer in new[]{"smpte2084","arib-std-b67"})
   foreach(bool avHdrFruc in new[]{false,true})
   foreach(bool avHdrResize in new[]{false,true})
   foreach(string avCrop in avHdrResize?(avHdrFruc?new[]{"OFF","PRE","POST"}:new[]{"OFF"}):new[]{"OFF","STANDALONE"}){
    Set(m,"ColorTransfer",avTransfer);
    avHdrGrade["FG_RESIZE_MODE"]=avHdrResize?"720":"OFF";avHdrGrade["FG_RESIZE_ALGORITHM"]="LANCZOS";
    avHdrGrade["FG_CINEMATIC_FRAME"]=avCrop=="OFF"?"0":"1";avHdrGrade["FG_FRAME_MODE"]="CROP";avHdrGrade["FG_RESIZE_CROP_AFTER"]=avCrop=="POST"?"true":"false";
    avHdrGrade["FG_CROP_MARGINS"]="8,12,8,12";avHdrGrade["FG_RESIZE_CROP_MARGINS"]="7,11,9,13";
    avHdrGrade["FG_SVP_INTERPOLATE"]=avHdrFruc?"1":"0";
    avHdrGrade["FG_TONEMAP_ALGO"]=avHdrFruc?"hable":"mobius";
    avHdrGrade["FG_LUT_PROCESSING_MODE"]=avHdrFruc?"GPU":"CPU";
    object[] ah={root,input,m,avHdrGrade,c,false,null,""};
    Must((bool)T("NativeExecutionPreparationCore").GetMethod("TryPrepareCore",S).Invoke(null,ah),"AV1 HDR grade prepare: "+ah[7]);
    object ahReq=Read(ah[6],"ExecutionRequest");
    try{
     var ahStages=(System.Collections.IList)Read(ahReq,"DirectStages");
     Must(ahStages.Count==2&&Read(ahStages[0],"BeforeRunPreparation")!=null&&((string)Read(ahStages[1],"StageText")).StartsWith("AV1 container remux",StringComparison.Ordinal),"AV1 HDR grade stage ownership");
     var ahArgs=new List<string>((IList<string>)Read(ahReq,"PixelGrainEncodeArguments"));
     var ahTone=(List<string>)dgHdrCore.GetMethod("BuildTunedToSdr",S).Invoke(null,new object[]{input,"unused.mkv",m,avHdrGrade["FG_TONEMAP_ALGO"],false,"",""});
     if(avHdrFruc)ahTone=(List<string>)dgHdrCore.GetMethod("BuildTunedGpuArguments",S).Invoke(null,new object[]{ahTone,"","hable"});
     var ahMerged=avHdrFruc?(List<string>)dgHdrCore.GetMethod("MergeFrucArguments",S).Invoke(null,new object[]{ahArgs,ahTone,"NVIDIA GeForce RTX 4080","24000/1001"}):(List<string>)dgMerge.Invoke(null,new object[]{ahArgs,ahTone,true,0.0,0.0,"NVIDIA GeForce RTX 4080",true});
     string ahGraph=Graph(ahMerged);
     int ahDelete=ahGraph.IndexOf("sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL",StringComparison.Ordinal),ahLut=ahGraph.IndexOf(avHdrFruc?"lut_type=normalized":"lut3d=",StringComparison.Ordinal),ahHook=ahGraph.IndexOf("custom_shader_path=__FGS_G05D_",StringComparison.Ordinal);
     Must(ahDelete>=0&&ahLut>ahDelete&&ahHook>ahLut,"AV1 HDR grade processing order "+ahGraph);
     Must(ahGraph.EndsWith(",hwupload=derive_device=cuda,setpts=PTS-STARTPTS"+(avHdrFruc?"":",setpts=PTS-STARTPTS")+"[vout]",StringComparison.Ordinal)&&ahMerged[ahMerged.IndexOf("-init_hw_device")+1].EndsWith(",disable_multiplane=1,disable_host_image_copy=1")&&!ahMerged.Contains("-pix_fmt")&&ahMerged.Contains("ivf")&&ahMerged.Contains("-highbitdepth")&&ahMerged[ahMerged.LastIndexOf("-color_trc")+1]=="bt709"&&ahMerged[ahMerged.LastIndexOf("-color_range")+1]=="tv","AV1 HDR grade IVF/SDR transport");
     Must(avHdrFruc?ahGraph.IndexOf("fruc_vulkan=",StringComparison.Ordinal)>ahDelete&&ahGraph.IndexOf("fruc_vulkan=",StringComparison.Ordinal)<ahLut&&ahGraph.Contains("hwdownload,format=p010le,format=yuv420p"+(avCrop=="STANDALONE"?",crop=w=1904:h=1056:x=8:y=12:exact=1":"")+",hwupload,libplacebo=format=p010le:")&&ahMerged.Contains("-enc_time_base:v"):ahGraph.Contains("interp=tetrahedral")&&!ahGraph.Contains("fruc_vulkan="),"AV1 HDR grade cadence and 8-bit boundary");
     Must(((IList<string>)Read(ahReq,"OutputFiles"))[0].EndsWith(avHdrFruc?"_G_SDR_Hable.mkv":"_C_SDR_Mobius.mkv",StringComparison.Ordinal),"AV1 HDR grade output naming");
     int ahScale=ahGraph.IndexOf(avCrop=="PRE"?"libplacebo=w=1280:h=710":"libplacebo=w=1280:h=720",StringComparison.Ordinal);
     int ahCrop=ahGraph.IndexOf(avCrop=="PRE"||avCrop=="STANDALONE"?"crop=w=1904:h=1056:x=8:y=12:exact=1":"crop=w=1264:h=696:x=7:y=11:exact=1",StringComparison.Ordinal);
     if(avCrop=="STANDALONE")Must(ahCrop>ahLut&&ahCrop<ahHook&&ahGraph.Contains("format=yuv420p,crop=w=1904:h=1056:x=8:y=12:exact=1,hwupload,libplacebo=format=p010le:"),"AV1 standalone crop retains post-LUT 8-bit order");
     if(avCrop=="PRE"||avCrop=="POST")Must(ahCrop>ahGraph.IndexOf("fruc_vulkan=",StringComparison.Ordinal)&&ahCrop<ahLut&&(avCrop=="PRE"?ahCrop<ahScale:ahCrop>ahScale&&ahGraph.Contains("format=yuv444p10le,crop=w=1264:h=696:x=7:y=11:exact=1,format=yuv420p10le")),"AV1 consumed crop geometry and chroma order");
     Must(avHdrResize?(ahScale>ahDelete&&ahScale<ahLut&&(!avHdrFruc||ahScale>ahGraph.IndexOf("fruc_vulkan=",StringComparison.Ordinal))&&ahGraph.Contains("setsar=1")):ahScale<0,"AV1 HDR grade Resize order");
     bool ahHookFile=false;
     foreach(string tempFile in (IList<string>)Read(ahReq,"TemporaryFiles")){
      Must(!tempFile.EndsWith("_fruc.mkv")&&!tempFile.EndsWith("_hdr2sdr.mkv"),"Unexpected HDR/FRUC workfile");
      if(Path.GetFileName(tempFile).StartsWith("__FGS_G05D_",StringComparison.Ordinal)){
       ahHookFile=true;string shader=File.ReadAllText(tempFile);
       Must(shader.Contains(avCrop=="POST"?"//!WIDTH 1264":avCrop=="STANDALONE"?"//!WIDTH 1904":avHdrResize?"//!WIDTH 1280":"//!WIDTH 1920")&&shader.Contains(avCrop=="POST"?"//!HEIGHT 928":avCrop=="PRE"?"//!HEIGHT 948":avCrop=="STANDALONE"?"//!HEIGHT 1408":avHdrResize?"//!HEIGHT 960":"//!HEIGHT 1440"),"AV1 Digital Grain actual geometry shader");
      }
     }
     Must(ahHookFile,"AV1 Digital Grain staged shader missing");
    }finally{T("BridgeExecutionCore").GetMethod("CleanupTemporaryFiles",S).Invoke(null,new[]{ahReq});}
   }
   // Resize-owned bars retain their post-grain position. Standalone AV1 bars
   // and text subtitles are pre-grain and can reuse the calibrated tail.
   avHdrGrade["FG_CINEMATIC_FRAME"]="1";avHdrGrade["FG_FRAME_MODE"]="LETTERBOX";avHdrGrade["FG_RESIZE_CROP_AFTER"]="true";avHdrGrade["FG_RESIZE_MODE"]="720";
   Must(!Graph(GradePlan(root,input,m,c,avHdrGrade)).Contains("custom_shader_path=__FGS_G05D_"),"AV1 Resize bars retain previous graph");
   avHdrGrade["FG_RESIZE_CROP_AFTER"]="false";avHdrGrade["FG_RESIZE_MODE"]="OFF";
   string rl06fAss=Path.Combine(root,"RL06f subtitle & ( ).ass");
   File.WriteAllText(rl06fAss,"[Script Info]\nScriptType: v4.00+\nPlayResX: 1920\nPlayResY: 1080\n\n[V4+ Styles]\nFormat: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV\nStyle: Default,Arial,48,&H00FFFFFF,&H00FFFFFF,&H00000000,&H00000000,1,1,1,2,10,10,10\n\n[Events]\nFormat: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text\nDialogue: 0,0:00:01.00,0:00:03.00,Default,,0,0,0,,RL06f\n");
   foreach(bool rl06fFruc in new[]{false,true})
   foreach(bool rl06fBars in new[]{false,true})
   foreach(bool rl06fSub in new[]{false,true}){
    if(!rl06fBars&&!rl06fSub)continue;
    var rl06fState=new Dictionary<string,string>(avHdrGrade);
    rl06fState["FG_CINEMATIC_FRAME"]=rl06fBars?"1":"0";rl06fState["FG_CROP_MARGINS"]="0,80,0,80";
    rl06fState["FG_SVP_INTERPOLATE"]=rl06fFruc?"1":"0";rl06fState["FG_TONEMAP_ALGO"]=rl06fFruc?"hable":"mobius";rl06fState["FG_LUT_PROCESSING_MODE"]=rl06fFruc?"GPU":"CPU";
    rl06fState["FG_SUBTITLE"]=rl06fSub?"1":"0";rl06fState["FG_SUB_MODE"]="EXTERNAL";rl06fState["FG_SUB_PATH"]=rl06fAss;rl06fState["FG_SUB_FONT"]="Arial";
    var rl06fArgs=GradePlan(root,input,m,c,rl06fState);string rl06fGraph=Graph(rl06fArgs);
    int rl06fLut=rl06fGraph.IndexOf(rl06fFruc?"lut_type=normalized":"lut3d=",StringComparison.Ordinal),rl06fHook=rl06fGraph.IndexOf("custom_shader_path=__FGS_G05D_",StringComparison.Ordinal),rl06fBar=rl06fGraph.IndexOf("drawbox=",StringComparison.Ordinal),rl06fBurn=rl06fGraph.IndexOf("subtitles=filename=",StringComparison.Ordinal);
    Must(rl06fLut>=0&&rl06fHook>rl06fLut&&!rl06fArgs.Contains("-pix_fmt")&&rl06fArgs.Contains("ivf"),"AV1 bars/subtitle calibrated GPU tail: "+rl06fGraph);
    Must(rl06fBars?(rl06fBar>rl06fLut&&rl06fBar<rl06fHook&&rl06fGraph.Contains("drawbox=x=0:y=0:w=iw:h=80:color=black:t=fill")):rl06fBar<0,"AV1 standalone bars order");
    Must(rl06fSub?(rl06fBurn>Math.Max(rl06fLut,rl06fBar)&&rl06fBurn<rl06fHook&&rl06fGraph.Contains(",format=p010le,format=yuv420p,hwupload,libplacebo=format=p010le:")):rl06fBurn<0,"AV1 subtitle original quantization/order");
    Must(rl06fFruc?(rl06fGraph.IndexOf("fruc_vulkan=",StringComparison.Ordinal)<rl06fLut&&rl06fGraph.Contains("fruc_vulkan=")):!rl06fGraph.Contains("fruc_vulkan="),"AV1 FRUC direct order");
   }
   var rl06fMissing=new Dictionary<string,string>(avHdrGrade);rl06fMissing["FG_CINEMATIC_FRAME"]="0";rl06fMissing["FG_SUBTITLE"]="1";rl06fMissing["FG_SUB_MODE"]="EXTERNAL";rl06fMissing["FG_SUB_PATH"]=Path.Combine(root,"missing.ass");
   object[] rl06fMissingPlan={root,input,m,rl06fMissing,c,false,null,""};
   Must(!(bool)T("NativeExecutionPreparationCore").GetMethod("TryPrepareCore",S).Invoke(null,rl06fMissingPlan),"AV1 missing subtitle must fail preparation");

   avHdrGrade["FG_CINEMATIC_FRAME"]="0";avHdrGrade.Remove("FG_FRAME_MODE");avHdrGrade.Remove("FG_CROP_MARGINS");avHdrGrade.Remove("FG_RESIZE_CROP_AFTER");avHdrGrade.Remove("FG_RESIZE_CROP_MARGINS");
   avHdrGrade["FG_SVP_INTERPOLATE"]="0";avHdrGrade["FG_LUT_PROCESSING_MODE"]="CPU";avHdrGrade["FG_RESIZE_MODE"]="OFF";
   Prop(c,"VulkanP010CudaHevcAvailable",false);Must(!Graph(GradePlan(root,input,m,c,avHdrGrade)).Contains("custom_shader_path=__FGS_G05D_"),"AV1 HDR grade capability guard");Prop(c,"VulkanP010CudaHevcAvailable",true);
   avHdrGrade["FG_HDR_POLICY"]="PRESERVE";Must(!Graph(GradePlan(root,input,m,c,avHdrGrade)).Contains("custom_shader_path=__FGS_G05D_"),"AV1 HDR Preserve grade retains original grain algorithm");
   Set(m,"ColorRange","tv");Set(m,"ColorPrimaries","bt709");Set(m,"ColorSpace","bt709");Set(m,"ColorTransfer","bt709");
   var avResizePlain=new Dictionary<string,string>(avGrade);
   avResizePlain.Remove("FG_LUT_PATH");avResizePlain.Remove("FG_COLOR_GRADE");avResizePlain["FG_COLOR_ENABLED"]="0";avResizePlain["FG_RESIZE_MODE"]="720";avResizePlain["FG_RESIZE_ALGORITHM"]="LANCZOS";
   foreach(bool avResizeFruc in new[]{false,true}){
    avResizePlain["FG_SVP_INTERPOLATE"]=avResizeFruc?"1":"0";
    var avResizeArgs=GradePlan(root,input,m,c,avResizePlain);string avResizeGraph=Graph(avResizeArgs);
    int avResizeAt=avResizeGraph.IndexOf("libplacebo=w=1280:h=720",StringComparison.Ordinal);
    Must(avResizeAt>=0&&avResizeAt<avResizeGraph.IndexOf("custom_shader_path=__FGS_G05D_",StringComparison.Ordinal)&&avResizeGraph.Contains("setsar=1")&&!avResizeArgs.Contains("-pix_fmt")&&avResizeArgs.Contains("ivf"),"AV1 ordinary resized Digital Grain");
    Must(avResizeFruc?avResizeGraph.IndexOf("fruc_vulkan=",StringComparison.Ordinal)>=0&&avResizeGraph.IndexOf("fruc_vulkan=",StringComparison.Ordinal)<avResizeAt:!avResizeGraph.Contains("fruc_vulkan="),"AV1 ordinary Resize/FRUC order");
   }
   Set(m,"ColorRange","pc");
   var gradeCore=T("ColorGradeCore");
   var preparedState=new Dictionary<string,string>{{"FG_COLOR_GRADE_BASE_LUT",lut},{"FG_COLOR_GRADE_OUTPUT_SUFFIX","_LUT_test_75_CC_proof"},{"FG_COLOR_GRADE",s["FG_COLOR_GRADE"]}};
   foreach(string encoder in new[]{"NativeHevcCore","NativeAv1Core","NativeX264DigitalGrainCore"})
    Must((string)T(encoder).GetMethod("BuildLutNamingSuffix",S).Invoke(null,new object[]{preparedState})=="_LUT_test_75_CC_proof","Shared naming "+encoder);
   Must(((string)gradeCore.GetMethod("BaseLutDiagnostic",S).Invoke(null,new object[]{lut,75})).Contains("strength=75%"),"Original strength diagnostic");
   s["FG_LUT_PATH"]=lut;s["FG_LUT_STRENGTH"]="75";
   // An unprepared grade must not be mistaken for a composed LUT.
   s["FG_COLOR_ENABLED"]="0";Must(!Graph(Plan(root,input,m,c,s)).Contains("lut_type=normalized"),"A08g unprepared grade guard");
   // A08h: compare the actual NativeHevcCore plans and the real HDR merge with the same tone map.
   s.Remove("FG_COLOR_GRADE");s.Remove("FG_LUT_PATH");s["FG_HDR_POLICY"]="SDR";s["FG_TONEMAP_ALGO"]="hable";
   s["FG_RESIZE_MODE"]="720";s["FG_RESIZE_ALGORITHM"]="LANCZOS";
   Set(m,"ColorPrimaries","bt2020");Set(m,"ColorSpace","bt2020nc");Set(m,"PixelFormat","yuv420p10le");
   var hdrCore=T("SharedHdrPreprocessCore");
   foreach(string transfer in new[]{"smpte2084","arib-std-b67"})
   foreach(string range in new[]{"tv","pc"})
   foreach(string rate in new[]{"24000/1001","30000/1001"}){
    Set(m,"ColorTransfer",transfer);Set(m,"ColorRange",range);Set(m,"AvgFrameRate",rate);s["FG_FPS_MODE"]=rate=="24000/1001"?"SOURCE":"AUTO";
    Prop(c,"VulkanP010CudaHevcAvailable",false);List<string> oldHdr=Plan(root,input,m,c,s);
    Prop(c,"VulkanP010CudaHevcAvailable",true);List<string> newHdr=Plan(root,input,m,c,s);
    string oldGraph=Graph(oldHdr);Must(oldGraph.Contains("libplacebo=w=1280:h=720")&&oldGraph.EndsWith(resizeTail),"A08h original HDR Resize plan");
    Must(Graph(newHdr)==oldGraph.Substring(0,oldGraph.Length-resizeTail.Length)+",hwupload=derive_device=cuda[vout]","A08h changed original plan");
    var tone=(List<string>)hdrCore.GetMethod("BuildTunedToSdr",S).Invoke(null,new object[]{input,"unused.mkv",m,"hable",false,"",""});
    foreach(bool gpuTone in new[]{false,true}){
     var selected=gpuTone?(List<string>)hdrCore.GetMethod("BuildTunedGpuArguments",S).Invoke(null,new object[]{tone,"","hable"}):tone;
     var aold=(List<string>)hdrCore.GetMethod("MergeEncodeArguments",S).Invoke(null,new object[]{oldHdr,selected,false,0.5d,0.32d,"NVIDIA",true});
     var anew=(List<string>)hdrCore.GetMethod("MergeEncodeArguments",S).Invoke(null,new object[]{newHdr,selected,false,0.5d,0.32d,"NVIDIA",true});
     string expected=Graph(aold).Replace(",hwdownload,format=p010le,format=p010le,select=",",hwupload=derive_device=cuda,select=");
     Must(Graph(anew)==expected&&expected.Contains("hwupload=derive_device=cuda")&&expected.Contains("0.32/TB")&&expected.Contains("MASTERING_DISPLAY_METADATA")&&expected.Contains("CONTENT_LIGHT_LEVEL"),"A08h merged prefix/clock changed");
     Must(!anew.Contains("-pix_fmt")&&aold.Contains("-pix_fmt")&&anew[anew.IndexOf("-init_hw_device")+1].EndsWith(",disable_multiplane=1,disable_host_image_copy=1")&&anew[anew.LastIndexOf("-color_range")+1]=="tv"&&!anew.Contains("-r"),"A08h merged CUDA/device/tag/clock");
    }
   }
   s["FG_RESIZE_ALGORITHM"]="EWA_SHARP_HQ";s["FG_CINEMATIC_FRAME"]="1";s["FG_FRAME_MODE"]="CROP";s["FG_RESIZE_CROP_AFTER"]="true";s["FG_RESIZE_CROP_MARGINS"]="8,12,8,12";
   string hdrCrop=Graph(Plan(root,input,m,c,s));Must(hdrCrop.Contains("crop=w=1264:h=696")&&hdrCrop.Contains("scale_vulkan=w=1264:h=696")&&hdrCrop.EndsWith(",hwupload=derive_device=cuda[vout]"),"A08h prepared crop");
   s["FG_FRAME_MODE"]="LETTERBOX";Must(!Graph(Plan(root,input,m,c,s)).Contains("hwupload=derive_device=cuda"),"A08h bars protected");
   s.Remove("FG_CINEMATIC_FRAME");s.Remove("FG_FRAME_MODE");s.Remove("FG_RESIZE_CROP_AFTER");s.Remove("FG_RESIZE_CROP_MARGINS");
   // A14a: keep the exact CPU algorithm and parameters, only the terminal Plate transport changes.
   File.Copy(shim,Path.Combine(root,"ffprobe.exe"),true);
   Set(m,"Identity",T("MediaProbeIdentity").GetMethod("Capture",S).Invoke(null,new object[]{input,Path.Combine(root,"ffprobe.exe")}));
   s["FG_RESIZE_ALGORITHM"]="LANCZOS";
   foreach(string curve in new[]{"mobius","reinhard","gamma","linear","clip"})
   foreach(string transfer in new[]{"smpte2084","arib-std-b67"})
   foreach(string geometry in new[]{"OFF","720"})
   foreach(string cadence in new[]{"SOURCE","AUTO"}){
    s["FG_TONEMAP_ALGO"]=curve;s["FG_RESIZE_MODE"]=geometry;s["FG_FPS_MODE"]=cadence;
    Set(m,"ColorTransfer",transfer);Set(m,"ColorRange","tv");Set(m,"AvgFrameRate","30000/1001");
    Prop(c,"VulkanP010CudaHevcAvailable",false);var oldTone=Plan(root,input,m,c,s);
    Prop(c,"VulkanP010CudaHevcAvailable",true);var newTone=Plan(root,input,m,c,s);
    string expected=Graph(oldTone).Replace(",hwdownload,format=p010le,format=p010le[vout]",",hwupload=derive_device=cuda[vout]");
    Must(expected!=Graph(oldTone)&&Graph(newTone)==expected,"A14a unchanged original plan "+curve+" "+geometry+" "+cadence+"\nOLD "+Graph(oldTone)+"\nNEW "+Graph(newTone));
    string settings=curve=="clip"?"150:250:3:80":"40:250:0:3:80";
    var cpuToneArgs=(List<string>)hdrCore.GetMethod("BuildTunedToSdr",S).Invoke(null,new object[]{input,"unused.mkv",m,curve,false,"",settings});
    object[] selectArgs={Path.Combine(root,"ffmpeg.exe"),cpuToneArgs,curve,"","NVIDIA",null,settings};
    var chosen=(List<string>)hdrCore.GetMethod("SelectTunedAutomatic",S).Invoke(null,selectArgs);
    Must(chosen[chosen.IndexOf("-vf")+1]==cpuToneArgs[cpuToneArgs.IndexOf("-vf")+1]&&chosen[chosen.IndexOf("-vf")+1].Contains("tonemap=tonemap="+curve)&&!chosen[chosen.IndexOf("-vf")+1].Contains("libplacebo="),"A14a selected CPU algorithm preserved");
    var mergedOld=(List<string>)hdrCore.GetMethod("MergeEncodeArguments",S).Invoke(null,new object[]{oldTone,chosen,false,0.5d,0.32d,"NVIDIA",true});
    var mergedNew=(List<string>)hdrCore.GetMethod("MergeEncodeArguments",S).Invoke(null,new object[]{newTone,chosen,false,0.5d,0.32d,"NVIDIA",true});
    Must(Graph(mergedNew)==Graph(mergedOld).Replace(",hwdownload,format=p010le,format=p010le,select=",",hwupload=derive_device=cuda,select=")&&!mergedNew.Contains("-pix_fmt")&&mergedNew[mergedNew.IndexOf("-init_hw_device")+1].EndsWith(",disable_multiplane=1,disable_host_image_copy=1")&&mergedNew[mergedNew.LastIndexOf("-color_range")+1]=="tv"&&Graph(mergedNew).Contains("0.32/TB"),"A14a merged CPU curve/clock/flags/tags "+curve);
   }
   s["FG_TONEMAP_ALGO"]="mobius";s["FG_HDR_POLICY"]="PRESERVE";
   string preservedPlain=Graph(Plan(root,input,m,c,s));
   Must(!preservedPlain.Contains("tonemap=")&&preservedPlain.EndsWith(",hwupload=derive_device=cuda[vout]"),"R09 HDR Preserve plain tail");
   s["FG_HDR_POLICY"]="SDR";s["FG_LUT_PATH"]=lut;Must(Graph(Plan(root,input,m,c,s)).Contains("hwupload=derive_device=cuda"),"A14b CPU tone plus LUT tail");s.Remove("FG_LUT_PATH");
   s["FG_TONEMAP_ALGO"]="hable";s["FG_RESIZE_ALGORITHM"]="EWA_SHARP_HQ";
   // A08i/j: preserve explicit CPU/legacy routes and admit GPU LUT only after HDR -> SDR.
   Func<string,string> stableHdrCube=x=>System.Text.RegularExpressions.Regex.Replace(x,@"__FGS_(LUT|G04C)_[a-f0-9]+\.cube","stage.cube");
   foreach(string transfer in new[]{"smpte2084","arib-std-b67"})
   foreach(string hdrRange in new[]{"tv","pc"})
   foreach(string kind in new[]{"LUT","GRADE","LEGACY"}){
    Set(m,"ColorTransfer",transfer);Set(m,"ColorRange",hdrRange);
    s.Remove("FG_COLOR_GRADE");s.Remove("FG_LUT_PATH");s["FG_COLOR_ENABLED"]="0";
    s["FG_RESIZE_MODE"]=kind=="GRADE"?"720":"OFF";s["FG_FPS_MODE"]=kind=="GRADE"?"AUTO":"SOURCE";
    if(kind!="LEGACY"){s["FG_LUT_PATH"]=lut;s["FG_LUT_STRENGTH"]="75";}
    if(kind=="GRADE"){s["FG_COLOR_GRADE"]="0,10,0,0,0,0,0,0,0,0,0,0";s["FG_COLOR_ENABLED"]="1";}
    if(kind=="LEGACY"){s["FG_COLOR_ENABLED"]="1";s["FG_COLOR_CONTRAST"]="1.1";s["FG_COLOR_BRIGHTNESS"]="0";s["FG_COLOR_SATURATION"]="1";s["FG_COLOR_GAMMA"]="1";s["FG_COLOR_BLACK_WHITE"]="1";}
    foreach(string lutMode in new[]{"CPU","GPU"}){
     s["FG_LUT_PROCESSING_MODE"]=lutMode;
     Func<List<string>> planColor=()=>kind=="GRADE"?GradePlan(root,input,m,c,s):Plan(root,input,m,c,s);
     Prop(c,"VulkanP010CudaHevcAvailable",false);var oldColor=planColor();
     Prop(c,"VulkanP010CudaHevcAvailable",true);var newColor=planColor();
     string oldGraph=stableHdrCube(Graph(oldColor)),newGraph=stableHdrCube(Graph(newColor));
     bool normalized=kind!="LEGACY"&&lutMode=="GPU";
     Must(oldGraph.EndsWith(resizeTail),"A08i/j no-capability graph");
     if(normalized){
      int lutBoundary=oldGraph.IndexOf("format=gbrp16le,setpts=PTS-STARTPTS,",StringComparison.Ordinal);
      int oldPlate=oldGraph.IndexOf("[basevk];",StringComparison.Ordinal),newPlate=newGraph.IndexOf("[basevk];",StringComparison.Ordinal);
      Must(lutBoundary>0&&oldPlate>0&&newPlate>0&&newGraph.StartsWith(oldGraph.Substring(0,lutBoundary),StringComparison.Ordinal),"A08j cadence/Resize prefix "+kind+" "+hdrRange+" "+transfer+" / boundary="+lutBoundary+" oldPlate="+oldPlate+" newPlate="+newPlate+"\nOLD: "+oldGraph+"\nNEW: "+newGraph);
      Must(newGraph.Substring(newPlate)==oldGraph.Substring(oldPlate,oldGraph.Length-oldPlate-resizeTail.Length)+",hwupload=derive_device=cuda[vout]","A08j Plate graph "+kind+"\nOLD: "+oldGraph+"\nNEW: "+newGraph);
      Must(oldGraph.Contains("lut3d=")&&!newGraph.Contains("lut3d=")&&newGraph.Contains("lut_type=normalized:format=p010le:colorspace=bt709:range=limited")&&newGraph.Contains("setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709")&&newColor[newColor.LastIndexOf("-color_range")+1]=="tv"&&!newColor.Contains("-pix_fmt")&&newColor[newColor.Count-1].Contains("_G"),"A08j HDR post-conversion signal/GPU/naming "+kind+" "+hdrRange+"\nNEW: "+newGraph+"\nARGS: "+string.Join(" ",newColor.ToArray()));
     }else{
      Must(newGraph==oldGraph.Substring(0,oldGraph.Length-resizeTail.Length)+",hwupload=derive_device=cuda[vout]","A08i color algorithm/order changed "+kind+" "+lutMode);
      Must(kind=="LEGACY"?newGraph.Contains("eq=contrast=")&&newGraph.Contains("hue=s=0"):newGraph.Contains("lut3d=")&&newGraph.Contains("interp=tetrahedral")&&!newGraph.Contains("lut_type=normalized"),"A08i software color route changed "+kind);
     }
     var tone=(List<string>)hdrCore.GetMethod("BuildTunedToSdr",S).Invoke(null,new object[]{input,"unused.mkv",m,"hable",false,"",""});
     foreach(bool gpuTone in new[]{false,true}){
      var selected=gpuTone?(List<string>)hdrCore.GetMethod("BuildTunedGpuArguments",S).Invoke(null,new object[]{tone,"","hable"}):tone;
      var aold=(List<string>)hdrCore.GetMethod("MergeEncodeArguments",S).Invoke(null,new object[]{oldColor,selected,false,0.5d,0.32d,"NVIDIA",true});
      var anew=(List<string>)hdrCore.GetMethod("MergeEncodeArguments",S).Invoke(null,new object[]{newColor,selected,false,0.5d,0.32d,"NVIDIA",true});
      string expected=normalized?("[0:v:0]"+selected[selected.IndexOf("-vf")+1]+",format=yuv420p10le,setpts=PTS-STARTPTS,"+newGraph.Substring(7)).Replace("[vout]",",select='isnan(prev_selected_pts)+gt(pts,prev_selected_pts)',setpts=PTS-STARTPTS+0.32/TB[vout]"):
       stableHdrCube(Graph(aold)).Replace(",hwdownload,format=p010le,format=p010le,select=",",hwupload=derive_device=cuda,select=");
      Must(stableHdrCube(Graph(anew))==expected&&!anew.Contains("-pix_fmt")&&anew[anew.IndexOf("-init_hw_device")+1].EndsWith(",disable_multiplane=1,disable_host_image_copy=1")&&anew[anew.LastIndexOf("-color_range")+1]=="tv"&&!anew.Contains("-r"),"A08i/j merged color tail/flags/tags\nEXPECTED: "+expected+"\nACTUAL: "+stableHdrCube(Graph(anew))+"\nARGS: "+string.Join(" ",anew.ToArray()));
      if(normalized){
       var sample=(List<string>)T("NativeLutStrengthPreviewForm").GetMethod("NormalizedHdrSampleArguments",S).Invoke(null,new object[]{selected,input,1.25d,"unused-sample.mkv"});
       Must(sample[sample.IndexOf("-vf")+1]==selected[selected.IndexOf("-vf")+1]+",format=yuv420p10le"&&sample[sample.IndexOf("-ss")+1]=="1.25"&&sample[sample.IndexOf("-color_range")+1]=="tv"&&sample.Contains("-init_hw_device")==gpuTone&&sample.Contains("ffv1"),"A08j four-strength preview shared HDR sample");
      }
     }
    }
   }
   // A14b: directed CPU tone/color pairs instead of another Cartesian product.
   string[] toneCurves={"mobius","reinhard","gamma","linear","clip"};
   string[] toneKinds={"GRADE","LUT","LEGACY","LUT","GRADE"};
   for(int tc=0;tc<toneCurves.Length;tc++){
    string toneCurve=toneCurves[tc],toneKind=toneKinds[tc],toneMode=tc%2==0?"GPU":"CPU";
    Set(m,"ColorTransfer",tc%2==0?"arib-std-b67":"smpte2084");Set(m,"ColorRange",tc%2==0?"tv":"pc");
    s["FG_TONEMAP_ALGO"]=toneCurve;s["FG_HDR_POLICY"]="SDR";s["FG_RESIZE_MODE"]=tc%2==0?"720":"OFF";s["FG_FPS_MODE"]=tc%2==0?"AUTO":"SOURCE";
    s["FG_LUT_PROCESSING_MODE"]=toneMode;s["FG_LUT_STRENGTH"]="75";s.Remove("FG_COLOR_GRADE");s.Remove("FG_LUT_PATH");s["FG_COLOR_ENABLED"]="0";
    if(toneKind!="LEGACY")s["FG_LUT_PATH"]=lut;
    if(toneKind=="GRADE"){s["FG_COLOR_GRADE"]="0,10,0,0,0,0,0,0,0,0,0,0";s["FG_COLOR_ENABLED"]="1";}
    if(toneKind=="LEGACY"){s["FG_COLOR_ENABLED"]="1";s["FG_COLOR_CONTRAST"]="1.1";s["FG_COLOR_BRIGHTNESS"]="0";s["FG_COLOR_SATURATION"]="1";s["FG_COLOR_GAMMA"]="1";s["FG_COLOR_BLACK_WHITE"]="1";}
    Func<List<string>> toneColorPlan=()=>toneKind=="GRADE"?GradePlan(root,input,m,c,s):Plan(root,input,m,c,s);
    Prop(c,"VulkanP010CudaHevcAvailable",false);var toneColorOld=toneColorPlan();
    Prop(c,"VulkanP010CudaHevcAvailable",true);var toneColorNew=toneColorPlan();
    string toneColorGraph=stableHdrCube(Graph(toneColorNew));
    bool toneGpu=toneKind!="LEGACY"&&toneMode=="GPU";
    Must(toneColorGraph.EndsWith(",hwupload=derive_device=cuda[vout]")&&!toneColorNew.Contains("-pix_fmt")&&toneColorGraph.Contains("lut_type=normalized")==toneGpu,"A14b selected color/Plate graph "+toneCurve);
    if(!toneGpu)Must(toneColorGraph==stableHdrCube(Graph(toneColorOld)).Replace(resizeTail,",hwupload=derive_device=cuda[vout]"),"A14b original CPU color graph "+toneCurve);
    var selectedTone=(List<string>)hdrCore.GetMethod("BuildTunedToSdr",S).Invoke(null,new object[]{input,"unused.mkv",m,toneCurve,false,"",""});
    object[] toneSelect={Path.Combine(root,"ffmpeg.exe"),selectedTone,toneCurve,"","NVIDIA",null,""};
    var cpuSelected=(List<string>)hdrCore.GetMethod("SelectTunedAutomatic",S).Invoke(null,toneSelect);
    Must(cpuSelected[cpuSelected.IndexOf("-vf")+1]==selectedTone[selectedTone.IndexOf("-vf")+1]&&cpuSelected[cpuSelected.IndexOf("-vf")+1].Contains("tonemap=tonemap="+toneCurve),"A14b CPU curve unchanged");
    var mergedToneColor=(List<string>)hdrCore.GetMethod("MergeEncodeArguments",S).Invoke(null,new object[]{toneColorNew,cpuSelected,false,0.5d,0.32d,"NVIDIA",true});
    string expectedToneColor=("[0:v:0]"+cpuSelected[cpuSelected.IndexOf("-vf")+1]+",format=yuv420p10le,setpts=PTS-STARTPTS,"+toneColorGraph.Substring(7)).Replace("[vout]",",select='isnan(prev_selected_pts)+gt(pts,prev_selected_pts)',setpts=PTS-STARTPTS+0.32/TB[vout]");
    Must(stableHdrCube(Graph(mergedToneColor))==expectedToneColor&&mergedToneColor[mergedToneColor.LastIndexOf("-color_range")+1]=="tv"&&mergedToneColor[mergedToneColor.LastIndexOf("-color_trc")+1]=="bt709"&&!mergedToneColor.Contains("-pix_fmt")&&mergedToneColor.Contains("copy"),"A14b merged curve/clock/tags "+toneCurve);
   }
   s["FG_TONEMAP_ALGO"]="hable";
   s.Remove("FG_COLOR_GRADE");s.Remove("FG_LUT_PATH");s["FG_COLOR_ENABLED"]="0";s.Remove("FG_COLOR_BLACK_WHITE");
   s["FG_RESIZE_MODE"]="OFF";s["FG_FPS_MODE"]="SOURCE";s["FG_LUT_PROCESSING_MODE"]="GPU";s["FG_LUT_STRENGTH"]="75";
   string noncanonical=Path.Combine(root,"noncanonical.cube");File.WriteAllText(noncanonical,File.ReadAllText(lut).Replace("LUT_3D_SIZE 2","LUT_3D_SIZE 2\nDOMAIN_MIN -0.1 -0.1 -0.1\nDOMAIN_MAX 1 1 1"));
   s["FG_LUT_PATH"]=noncanonical;string originalLut=Graph(Plan(root,input,m,c,s));
   Must(originalLut.Contains("lut3d=")&&!originalLut.Contains("lut_type=normalized")&&originalLut.EndsWith(",hwupload=derive_device=cuda[vout]"),"A08j noncanonical LUT retains A08i");
   s["FG_LUT_PATH"]=lut;s["FG_HDR_POLICY"]="PRESERVE";
   var preserveState=new Dictionary<string,string>(s);
   foreach(string preserveTrc in new[]{"smpte2084","arib-std-b67"})
   foreach(string preserveRange in new[]{"tv","pc"})
   foreach(bool preserveLut in new[]{false,true}){
    Set(m,"ColorTransfer",preserveTrc);Set(m,"ColorRange",preserveRange);
    preserveState["FG_RESIZE_MODE"]=preserveLut?"720":"OFF";preserveState["FG_LUT_PROCESSING_MODE"]="GPU";
    if(preserveLut)preserveState["FG_LUT_PATH"]=lut;else preserveState.Remove("FG_LUT_PATH");
    Prop(c,"VulkanP010CudaHevcAvailable",false);var preserveOld=Plan(root,input,m,c,preserveState);
    Prop(c,"VulkanP010CudaHevcAvailable",true);var preserveNew=Plan(root,input,m,c,preserveState);
    string oldPreserve=stableHdrCube(Graph(preserveOld)),newPreserve=stableHdrCube(Graph(preserveNew));
    string stamp=",setparams=range="+preserveRange+":color_primaries=bt2020:color_trc="+preserveTrc+":colorspace=bt2020nc";
    string oldTail=",hwdownload,format=p010le"+stamp+",format=p010le[vout]";
    Must(oldPreserve.EndsWith(oldTail,StringComparison.Ordinal)&&GuardedPlate(oldPreserve)&&GuardedPlate(newPreserve)&&newPreserve==oldPreserve.Substring(0,oldPreserve.Length-oldTail.Length)+stamp+",hwupload=derive_device=cuda[vout]","R09/R10 HDR Preserve tail "+preserveTrc+" "+preserveRange+" LUT="+preserveLut+"\nOLD "+oldPreserve+"\nNEW "+newPreserve);
    Must(!newPreserve.Contains("lut_type=normalized")&&!newPreserve.Contains("tonemap=")&&newPreserve.Contains("lut3d=")==preserveLut&&preserveOld.Contains("-pix_fmt")&&!preserveNew.Contains("-pix_fmt")&&
      preserveNew[preserveNew.IndexOf("-init_hw_device")+1].EndsWith(",disable_multiplane=1,disable_host_image_copy=1")&&preserveNew[preserveNew.LastIndexOf("-color_range")+1]==preserveRange&&preserveNew[preserveNew.LastIndexOf("-color_trc")+1]==preserveTrc&&preserveNew.Contains("copy"),"R09 original HDR VUI, color and encoding");
   }
   var preserveTail=T("G06cHdrCore").GetMethod("TryPreservePlateTail",S);
   object[] badTail={"[basevk][grainvk]blend_vulkan=all_mode=overlay:all_opacity=0.2,hwdownload,format=p010le,format=p010le[vout]",",setparams=range=tv:color_primaries=bt2020:color_trc=smpte2084:colorspace=bt2020nc",null};
   Must(!(bool)preserveTail.Invoke(null,badTail)&&(string)badTail[2]==(string)badTail[0],"R09 malformed graph retains original");
   // R10: exact insertion, idempotence, unknown boundary and S4 no-change checks.
   var r10Protect=T("SharedGrainCore").GetMethod("ProtectPlatePts",S);
   string r10Raw="[0:v:0]format=p010le,hwupload[basevk];[1:v:0]format=p010le,hwupload[grainvk];[basevk][grainvk]blend_vulkan=all_mode=overlay:all_opacity=0.8,hwdownload,format=p010le,format=p010le[vout]";
   string r10Guarded=(string)r10Protect.Invoke(null,new object[]{r10Raw});
   Must(GuardedPlate(r10Guarded)&&r10Guarded.Replace(PtsGuard,"")==r10Raw&&(string)r10Protect.Invoke(null,new object[]{r10Guarded})==r10Guarded,"R10 Plate guard idempotence");
   foreach(string r10Untouched in new[]{"[0:v:0]format=p010le[vout]",r10Raw.Replace("0.8","invalid"),r10Raw.Replace("[vout]","[fgsfilm_src]")})
    Must((string)r10Protect.Invoke(null,new object[]{r10Untouched})==r10Untouched,"R10 unrelated graph changed");
   var r10Cadence=T("SharedInterpolationEncodeCore");
   var r10Args=new List<string>{"-i",input,"-filter_complex",r10Guarded,"-map","[vout]","output.mkv"};
   var r10Cache=(List<string>)r10Cadence.GetMethod("BuildRenderCache",S).Invoke(null,new object[]{r10Args,"cache.mkv","p010le"});
   Must(Graph(r10Cache)==r10Guarded,"R10 render cache duplicated existing guard");
   r10Cadence.GetMethod("NormalizeRenderedCadence",S).Invoke(null,new object[]{r10Args,"50/1"});
   Must(GuardedPlate(Graph(r10Args))&&Graph(r10Args).Contains("settb=expr=1/50,setpts=N,fps=fps=50/1"),"R10 cadence guard duplication");
   var r10Merged=(List<string>)hdrCore.GetMethod("MergeEncodeArguments",S).Invoke(null,new object[]{r10Cache,new List<string>{"-vf","null"},true,0d,0d,"NVIDIA",true});
   Must(GuardedPlate(Graph(r10Merged))&&Graph(r10Merged).Contains("setpts=PTS-STARTPTS[vout]"),"R10 merge/cache duplicate guard");
   // A09a: actual NativeHevcCore stage; shim provides metadata only, no GPU execution.
   File.Copy(shim,Path.Combine(root,"ffprobe.exe"),true);
   Set(m,"Identity",T("MediaProbeIdentity").GetMethod("Capture",S).Invoke(null,new object[]{input,Path.Combine(root,"ffprobe.exe")}));
   T("SharedFrucCore").GetMethod("RestoreVerifiedPreflight",S).Invoke(null,new object[]{Path.Combine(root,"ffmpeg.exe"),"medium","4","plan-only","grid_supported=1,2,4"});
   s.Remove("FG_LUT_PATH");s["FG_HDR_POLICY"]="SDR";s["FG_FPS_MODE"]="AUTO";s["FG_SVP_INTERPOLATE"]="1";s["FG_INTERPOLATION_ENGINE"]="FRUC";
   s["FG_INTERPOLATION_TARGET_FPS"]="2x";s["FG_FRUC_PERF"]="medium";s["FG_FRUC_GRID"]="4";s["FG_RESIZE_MODE"]="720";
   Set(m,"AvgFrameRate","24000/1001");Set(m,"ColorRange","tv");Set(m,"SampleAspectRatio","1:1");
   var applyFruc=T("G02cFrucPlateCore").GetMethod("Apply",S);
   foreach(string transfer in new[]{"bt709","smpte2084","arib-std-b67"}){
    Set(m,"ColorTransfer",transfer);Set(m,"ColorPrimaries",transfer=="bt709"?"bt709":"bt2020");Set(m,"ColorSpace",transfer=="bt709"?"bt709":"bt2020nc");
    foreach(string algorithm in new[]{"LANCZOS","EWA_SHARP","EWA_SHARP_HQ"}){
     s["FG_RESIZE_ALGORITHM"]=algorithm;
     foreach(string crop in new[]{"OFF","PRE","POST"}){
      s["FG_CINEMATIC_FRAME"]=crop=="OFF"?"0":"1";s["FG_FRAME_MODE"]="CROP";s["FG_RESIZE_CROP_AFTER"]=crop=="POST"?"true":"false";
      s["FG_CROP_MARGINS"]="8,12,8,12";s["FG_RESIZE_CROP_MARGINS"]="8,12,8,12";
      int oldRoute,newRoute;
      Prop(c,"VulkanP010CudaHevcAvailable",false);var oldFruc=FrucPlan(root,input,m,c,s,out oldRoute);
      Prop(c,"VulkanP010CudaHevcAvailable",true);var newFruc=FrucPlan(root,input,m,c,s,out newRoute);
      Must(oldRoute==0&&newRoute==3&&Graph(oldFruc)==Graph(newFruc),"A09a production eligibility/unchanged initial graph "+transfer+" "+algorithm+" "+crop+" routes="+oldRoute+"/"+newRoute);
      string initial=Graph(newFruc);Must(initial.Contains("fruc_vulkan=fps=48000/1001:perf=medium:grid=4,hwdownload,format=nv12,")&&initial.Contains("libplacebo=w=1280:h=")&&initial.Contains("crop=")==(crop!="OFF"),"A09a existing FRUC/Resize/Crop "+initial);
      if(transfer!="bt709"){
       var tone=(List<string>)hdrCore.GetMethod("BuildTunedToSdr",S).Invoke(null,new object[]{input,"unused.mkv",m,"hable",false,"",""});
       tone=(List<string>)hdrCore.GetMethod("BuildTunedGpuArguments",S).Invoke(null,new object[]{tone,"","hable"});
       newFruc=(List<string>)hdrCore.GetMethod("MergeFrucArguments",S).Invoke(null,new object[]{newFruc,tone,"NVIDIA","24000/1001"});
      }
      string oldMerged=Graph(newFruc);var saved=newFruc.ToArray();
      string notice=(string)applyFruc.Invoke(null,new object[]{newFruc,newRoute});
      Must(notice.Contains("A09a Plate -> CUDA")&&Graph(newFruc)==oldMerged.Replace(",hwdownload,format=p010le,format=p010le",",hwupload=derive_device=cuda")&&!newFruc.Contains("-pix_fmt")&&newFruc[newFruc.IndexOf("-init_hw_device")+1].EndsWith(",disable_multiplane=1,disable_host_image_copy=1")&&newFruc.Contains("0:a?")&&newFruc.Contains("copy"),"A09a actual tail only "+notice+"\nOLD "+oldMerged+"\nNEW "+Graph(newFruc));
      if(transfer!="bt709")Must(Graph(newFruc).Contains("settb=expr=1001/24000,settb=expr=1/1000")&&Graph(newFruc).Contains("select='isnan(prev_selected_pts)+gt(pts,prev_selected_pts)'")&&newFruc[newFruc.LastIndexOf("-color_range")+1]=="tv","A09a HDR merged clock/tags");
      // R10: invoke the actual final FRUC preparation after G02c, with metadata-only probe shim.
      foreach(int r10Route in new[]{0,newRoute}){
       object r10Stage=New("BridgeExecutionStage");
       Prop(r10Stage,"FrucArguments",new List<string>(saved));Prop(r10Stage,"FrucPlateDirectRoute",r10Route);
       Prop(r10Stage,"ToolPath",Path.Combine(root,"ffmpeg.exe"));Prop(r10Stage,"FrucProbePath",Path.Combine(root,"ffprobe.exe"));
       T("SharedFrucCore").GetMethod("PrepareStage",S).Invoke(null,new object[]{r10Stage});
       string r10Command=(string)Read(r10Stage,"DirectArguments");
       int r10First=r10Command.IndexOf(PtsGuard,StringComparison.Ordinal);
       Must(r10First>=0&&r10First==r10Command.LastIndexOf(PtsGuard,StringComparison.Ordinal)&&r10Command.Contains("setpts=PTS+0.32/TB")&&r10Command.Contains("-copyts"),"R10 final FRUC EOF/clock");
       if(transfer=="bt709")Must(GuardedPlate(r10Command),"R10 ordinary FRUC guard boundary");
       Must(r10Command.Contains("hwupload=derive_device=cuda")== (r10Route!=0),"R10 final FRUC transport");
      }
      var changed=new List<string>(saved);changed[changed.IndexOf("-filter_complex")+1]=oldMerged.Replace(":grid=4,",":grid=auto,");string before=Graph(changed);
      Must(((string)applyFruc.Invoke(null,new object[]{changed,newRoute})).Contains("Existing transport")&&Graph(changed)==before&&changed.Contains("-pix_fmt"),"A09a unexpected graph fallback");
     }
    }
   }
   s["FG_FRAME_MODE"]="LETTERBOX";s["FG_RESIZE_CROP_AFTER"]="false";int protectedRoute;FrucPlan(root,input,m,c,s,out protectedRoute);Must(protectedRoute==0,"A09a bars protected");
   s["FG_CINEMATIC_FRAME"]="0";s["FG_LUT_PATH"]=lut;
   // A09c/d: preserve explicit CPU and unsupported GPU LUT graphs, promote eligible GPU LUT only.
   foreach(string lutTransfer in new[]{"bt709","smpte2084","arib-std-b67"})
   foreach(string lutGeometry in new[]{"OFF","720"})
   foreach(string lutModeFruc in new[]{"CPU","GPU"})
   foreach(string lutStrengthFruc in new[]{"75","100"}){
    Set(m,"ColorTransfer",lutTransfer);Set(m,"ColorPrimaries",lutTransfer=="bt709"?"bt709":"bt2020");Set(m,"ColorSpace",lutTransfer=="bt709"?"bt709":"bt2020nc");
    s["FG_RESIZE_MODE"]=lutGeometry;s["FG_LUT_PROCESSING_MODE"]=lutModeFruc;s["FG_LUT_STRENGTH"]=lutStrengthFruc;
    int oldLutRoute,newLutRoute;
    Prop(c,"VulkanP010CudaHevcAvailable",false);var oldFrucLut=FrucPlan(root,input,m,c,s,out oldLutRoute);
    Prop(c,"VulkanP010CudaHevcAvailable",true);var newFrucLut=FrucPlan(root,input,m,c,s,out newLutRoute);
    bool gpuFrucLut=lutModeFruc=="GPU";
    string lutInitial=stableHdrCube(Graph(newFrucLut)),oldLutInitial=stableHdrCube(Graph(oldFrucLut));
    Must(oldLutRoute==0&&newLutRoute==(gpuFrucLut?6:5),"A09c/d actual initial route "+oldLutRoute+"/"+newLutRoute);
    if(gpuFrucLut){
     int oldBoundary=oldLutInitial.IndexOf("format=gbrp16le,setpts=PTS-STARTPTS,",StringComparison.Ordinal);
     int oldBlend=oldLutInitial.IndexOf("[basevk];",StringComparison.Ordinal),newBlend=lutInitial.IndexOf("[basevk];",StringComparison.Ordinal);
     Must(oldBoundary>0&&oldBlend>0&&newBlend>0&&lutInitial.StartsWith(oldLutInitial.Substring(0,oldBoundary),StringComparison.Ordinal)&&
       lutInitial.Substring(newBlend)==oldLutInitial.Substring(oldBlend)&&lutInitial.Contains("lut_type=normalized:format=p010le:colorspace=bt709:range=limited")&&
       !lutInitial.Contains("lut3d=")&&newFrucLut[newFrucLut.Count-1].Contains("_G")&&newFrucLut[newFrucLut.LastIndexOf("-color_range")+1]=="tv","A09d initial prefix/Plate/signal "+lutInitial);
    }else Must(lutInitial==oldLutInitial&&lutInitial.Contains("lut3d=")&&lutInitial.Contains("interp=tetrahedral")&&!lutInitial.Contains("lut_type=normalized"),"A09c CPU graph unchanged");
    Must(lutInitial.Contains("libplacebo=w=1280:h=")==(lutGeometry=="720"),"A09c/d geometry unchanged");
    if(lutTransfer!="bt709"){
     var lutTone=(List<string>)hdrCore.GetMethod("BuildTunedToSdr",S).Invoke(null,new object[]{input,"unused.mkv",m,"hable",false,"",""});
     lutTone=(List<string>)hdrCore.GetMethod("BuildTunedGpuArguments",S).Invoke(null,new object[]{lutTone,"","hable"});
     newFrucLut=(List<string>)hdrCore.GetMethod("MergeFrucArguments",S).Invoke(null,new object[]{newFrucLut,lutTone,"NVIDIA","24000/1001"});
    }
    string lutPrior=Graph(newFrucLut);var lutPriorArgs=new List<string>(newFrucLut);
    string lutNotice=(string)applyFruc.Invoke(null,new object[]{newFrucLut,newLutRoute});
    Must(lutNotice.Contains(gpuFrucLut?"A09d Plate -> CUDA":"A09c Plate -> CUDA")&&Graph(newFrucLut)==lutPrior.Replace(",hwdownload,format=p010le,format=p010le",",hwupload=derive_device=cuda")&&!newFrucLut.Contains("-pix_fmt")&&newFrucLut.Contains("copy"),"A09c/d tail only "+lutNotice+"\nOLD "+lutPrior+"\nNEW "+Graph(newFrucLut));
    var badLut=new List<string>(lutPriorArgs);badLut[badLut.IndexOf("-filter_complex")+1]=gpuFrucLut?lutPrior.Replace("lut_type=normalized","lut_type=native"):lutPrior.Replace("interp=tetrahedral","interp=trilinear");string badBefore=Graph(badLut);
    Must(((string)applyFruc.Invoke(null,new object[]{badLut,newLutRoute})).Contains("Existing transport")&&Graph(badLut)==badBefore&&badLut.Contains("-pix_fmt"),"A09c/d unexpected LUT graph fallback");
   }
   s["FG_RESIZE_MODE"]="720";s["FG_LUT_STRENGTH"]="75";s["FG_LUT_PROCESSING_MODE"]="GPU";
   Set(m,"ColorTransfer","bt709");Set(m,"ColorPrimaries","bt709");Set(m,"ColorSpace","bt709");
   foreach(string protectedRange in new[]{"pc",""}){
    Set(m,"ColorRange",protectedRange);var protectedLut=FrucPlan(root,input,m,c,s,out protectedRoute);
    Must(protectedRoute==5&&Graph(protectedLut).Contains("lut3d=")&&!Graph(protectedLut).Contains("lut_type=normalized"),"A09d unverified SDR range retains CPU");
   }
   Set(m,"ColorRange","tv");s["FG_LUT_PATH"]=noncanonical;
   var noncanonicalFruc=FrucPlan(root,input,m,c,s,out protectedRoute);
   Must(protectedRoute==5&&Graph(noncanonicalFruc).Contains("lut3d=")&&!Graph(noncanonicalFruc).Contains("lut_type=normalized"),"A09d noncanonical retains CPU");
   s["FG_LUT_PATH"]=lut;
   // A09f: actual bridge-produced grade, with/without a base LUT, CPU/GPU preference.
   s["FG_COLOR_GRADE"]="0,10,0,0,0,0,0,0,0,0,0,0";s["FG_COLOR_ENABLED"]="1";s["FG_HDR_POLICY"]="SDR";
   foreach(string frucGradeTransfer in new[]{"bt709","smpte2084","arib-std-b67"})
   foreach(string frucGradeMode in new[]{"CPU","GPU"})
   foreach(bool frucGradeBase in new[]{false,true}){
    Set(m,"ColorTransfer",frucGradeTransfer);Set(m,"ColorPrimaries",frucGradeTransfer=="bt709"?"bt709":"bt2020");Set(m,"ColorSpace",frucGradeTransfer=="bt709"?"bt709":"bt2020nc");
    s["FG_RESIZE_MODE"]=frucGradeBase?"720":"OFF";s["FG_LUT_PROCESSING_MODE"]=frucGradeMode;
    if(frucGradeBase)s["FG_LUT_PATH"]=lut;else s.Remove("FG_LUT_PATH");
    int oldGradeRoute,newGradeRoute;
    Prop(c,"VulkanP010CudaHevcAvailable",false);var oldFrucGrade=FrucPlan(root,input,m,c,s,out oldGradeRoute,true);
    Prop(c,"VulkanP010CudaHevcAvailable",true);var newFrucGrade=FrucPlan(root,input,m,c,s,out newGradeRoute,true);
    string oldFrucGradeGraph=stableHdrCube(Graph(oldFrucGrade)),newFrucGradeGraph=stableHdrCube(Graph(newFrucGrade));
    bool actualGpuGrade=newFrucGradeGraph.Contains("lut_type=normalized");
    Must(oldGradeRoute==0&&newGradeRoute==(actualGpuGrade?6:5)&&(!actualGpuGrade||frucGradeMode=="GPU")&&newFrucGrade[newFrucGrade.Count-1].Contains("_CC_")&&
      newFrucGrade[newFrucGrade.Count-1].Contains(actualGpuGrade?"_G":"_C"),"A09f actual bridge grade route/naming "+oldGradeRoute+"/"+newGradeRoute);
    if(actualGpuGrade){
     int oldGradeBoundary=oldFrucGradeGraph.IndexOf("format=gbrp16le,setpts=PTS-STARTPTS,",StringComparison.Ordinal),oldGradeBlend=oldFrucGradeGraph.IndexOf("[basevk];",StringComparison.Ordinal),newGradeBlend=newFrucGradeGraph.IndexOf("[basevk];",StringComparison.Ordinal);
     Must(oldGradeBoundary>0&&oldGradeBlend>0&&newGradeBlend>0&&newFrucGradeGraph.StartsWith(oldFrucGradeGraph.Substring(0,oldGradeBoundary),StringComparison.Ordinal)&&newFrucGradeGraph.Substring(newGradeBlend)==oldFrucGradeGraph.Substring(oldGradeBlend)&&newFrucGradeGraph.Contains("lut_type=normalized:format=p010le:colorspace=bt709:range=limited"),"A09f GPU grade prefix/Plate/signal");
    }else Must(oldFrucGradeGraph==newFrucGradeGraph&&newFrucGradeGraph.Contains("lut3d=")&&newFrucGradeGraph.Contains("interp=tetrahedral"),"A09f CPU grade unchanged");
    // The canonical fixture from A08g/j must reach GPU when requested.
    Must(actualGpuGrade==(frucGradeMode=="GPU"),"A09f canonical grade GPU selection");
    if(frucGradeTransfer!="bt709"){
     var gradeTone=(List<string>)hdrCore.GetMethod("BuildTunedToSdr",S).Invoke(null,new object[]{input,"unused.mkv",m,"hable",false,"",""});
     gradeTone=(List<string>)hdrCore.GetMethod("BuildTunedGpuArguments",S).Invoke(null,new object[]{gradeTone,"","hable"});
     newFrucGrade=(List<string>)hdrCore.GetMethod("MergeFrucArguments",S).Invoke(null,new object[]{newFrucGrade,gradeTone,"NVIDIA","24000/1001"});
    }
    string priorGradeGraph=Graph(newFrucGrade);
    string frucGradeNotice=(string)applyFruc.Invoke(null,new object[]{newFrucGrade,newGradeRoute});
    Must(frucGradeNotice.Contains(actualGpuGrade?"A09d Plate -> CUDA":"A09c Plate -> CUDA")&&Graph(newFrucGrade)==priorGradeGraph.Replace(",hwdownload,format=p010le,format=p010le",",hwupload=derive_device=cuda")&&!newFrucGrade.Contains("-pix_fmt")&&newFrucGrade.Contains("copy"),"A09f grade tail only "+frucGradeNotice);
   }
   s.Remove("FG_COLOR_GRADE");s["FG_COLOR_ENABLED"]="0";s["FG_LUT_PATH"]=lut;s["FG_LUT_STRENGTH"]="75";s["FG_RESIZE_MODE"]="720";s["FG_LUT_PROCESSING_MODE"]="GPU";
   // A09b: isolate the already verified 10-bit preflight cache for graph planning only.
   // No production bypass and no claim of actual GPU execution.
   string frucTool=Path.Combine(root,"ffmpeg.exe");
   string frucDevice=(string)T("VulkanDevicePolicy").GetProperty("DeviceName",S).GetValue(null,null);
   string frucDepthKey=Path.GetFullPath(frucTool)+"|"+frucDevice+"|"+new FileInfo(frucTool).Length+"|"+File.GetLastWriteTimeUtc(frucTool).Ticks+"|medium|4";
   var frucDepthCache=(HashSet<string>)T("SharedFrucCore").GetField("depthCache",S).GetValue(null);
   frucDepthCache.Add(frucDepthKey);
   try{
    s.Remove("FG_LUT_PATH");s["FG_HDR_POLICY"]="PRESERVE";
    foreach(string hdrTransfer in new[]{"smpte2084","arib-std-b67"})
    foreach(string hdrRange in new[]{"tv","pc"})
    foreach(string resizeAlgorithm in new[]{"LANCZOS","EWA_SHARP","EWA_SHARP_HQ"})
    foreach(string cropOrder in new[]{"OFF","PRE","POST"}){
     Set(m,"ColorTransfer",hdrTransfer);Set(m,"ColorRange",hdrRange);Set(m,"ColorPrimaries","bt2020");Set(m,"ColorSpace","bt2020nc");Set(m,"PixelFormat","yuv420p10le");
     s["FG_RESIZE_ALGORITHM"]=resizeAlgorithm;s["FG_CINEMATIC_FRAME"]=cropOrder=="OFF"?"0":"1";s["FG_FRAME_MODE"]="CROP";s["FG_RESIZE_CROP_AFTER"]=cropOrder=="POST"?"true":"false";
     int priorHdrRoute,nextHdrRoute;
     Prop(c,"VulkanP010CudaHevcAvailable",false);var priorHdrFruc=FrucPlan(root,input,m,c,s,out priorHdrRoute);
     Prop(c,"VulkanP010CudaHevcAvailable",true);var nextHdrFruc=FrucPlan(root,input,m,c,s,out nextHdrRoute);
     string priorHdrGraph=Graph(priorHdrFruc);
     Must(priorHdrRoute==0&&nextHdrRoute==4&&priorHdrGraph==Graph(nextHdrFruc),"A09b actual stage route "+priorHdrRoute+"/"+nextHdrRoute);
     Must(priorHdrGraph.Contains("fruc_vulkan=fps=48000/1001:perf=medium:grid=4,hwdownload,format=p010le,")&&priorHdrGraph.Contains("libplacebo=w=1280:h=")&&priorHdrGraph.Contains("crop=")==(cropOrder!="OFF"),"A09b original P010 FRUC/geometry");
     string hdrSignal=",setparams=range="+hdrRange+":color_primaries=bt2020:color_trc="+hdrTransfer+":colorspace=bt2020nc";
     string hdrOldTail=",hwdownload,format=p010le"+hdrSignal+",format=p010le[vout]";
     Must(priorHdrGraph.EndsWith(hdrOldTail),"A09b original HDR signal "+priorHdrGraph);
     string hdrNotice=(string)applyFruc.Invoke(null,new object[]{nextHdrFruc,nextHdrRoute});
     Must(hdrNotice.Contains("A09b HDR Plate -> CUDA")&&Graph(nextHdrFruc)==priorHdrGraph.Substring(0,priorHdrGraph.Length-hdrOldTail.Length)+hdrSignal+",hwupload=derive_device=cuda[vout]"&&!nextHdrFruc.Contains("-pix_fmt")&&nextHdrFruc[nextHdrFruc.IndexOf("-init_hw_device")+1].EndsWith(",disable_multiplane=1,disable_host_image_copy=1")&&nextHdrFruc[nextHdrFruc.LastIndexOf("-color_range")+1]==hdrRange&&nextHdrFruc[nextHdrFruc.LastIndexOf("-color_trc")+1]==hdrTransfer&&nextHdrFruc.Contains("copy"),"A09b HDR tail only "+hdrNotice+"\nOLD "+priorHdrGraph+"\nNEW "+Graph(nextHdrFruc));
     var badHdrGraph=new List<string>(priorHdrFruc);badHdrGraph[badHdrGraph.IndexOf("-filter_complex")+1]=priorHdrGraph.Replace(hdrSignal,"");string badHdrBefore=Graph(badHdrGraph);
     Must(((string)applyFruc.Invoke(null,new object[]{badHdrGraph,nextHdrRoute})).Contains("Existing transport")&&Graph(badHdrGraph)==badHdrBefore&&badHdrGraph.Contains("-pix_fmt"),"A09b missing HDR signal fallback");
    }
    s["FG_FRAME_MODE"]="LETTERBOX";s["FG_RESIZE_CROP_AFTER"]="false";FrucPlan(root,input,m,c,s,out protectedRoute);Must(protectedRoute==0,"A09b bars protected");
    s["FG_CINEMATIC_FRAME"]="0";s["FG_LUT_PATH"]=lut;
    // A09e actual HDR color graph, including bridge-composed HDR-domain cube.
    foreach(string colorTransfer in new[]{"smpte2084","arib-std-b67"})
    foreach(string colorRange in new[]{"tv","pc"})
    foreach(string colorGeometry in new[]{"OFF","720"})
    foreach(string colorKind in new[]{"LUT","GRADE","LEGACY"}){
     Set(m,"ColorTransfer",colorTransfer);Set(m,"ColorRange",colorRange);
     s["FG_RESIZE_MODE"]=colorGeometry;s["FG_RESIZE_ALGORITHM"]="EWA_SHARP_HQ";
     s["FG_CINEMATIC_FRAME"]="0";s["FG_COLOR_ENABLED"]="0";s.Remove("FG_COLOR_GRADE");s.Remove("FG_LUT_PATH");
     if(colorKind!="LEGACY"){s["FG_LUT_PATH"]=lut;s["FG_LUT_STRENGTH"]="75";}
     if(colorKind=="GRADE"){s["FG_COLOR_GRADE"]="0,10,0,0,0,0,0,0,0,0,0,0";s["FG_COLOR_ENABLED"]="1";}
     if(colorKind=="LEGACY"){s["FG_COLOR_ENABLED"]="1";s["FG_COLOR_CONTRAST"]="1.1";s["FG_COLOR_BRIGHTNESS"]="0";s["FG_COLOR_SATURATION"]="1";s["FG_COLOR_GAMMA"]="1";s["FG_COLOR_BLACK_WHITE"]="1";}
     int oldColorRoute,newColorRoute;
     Prop(c,"VulkanP010CudaHevcAvailable",false);var oldHdrColor=FrucPlan(root,input,m,c,s,out oldColorRoute,colorKind=="GRADE");
     Prop(c,"VulkanP010CudaHevcAvailable",true);var newHdrColor=FrucPlan(root,input,m,c,s,out newColorRoute,colorKind=="GRADE");
     string oldHdrColorGraph=stableHdrCube(Graph(oldHdrColor)),newHdrColorGraph=stableHdrCube(Graph(newHdrColor));
     Must(oldColorRoute==0&&newColorRoute==7&&oldHdrColorGraph==newHdrColorGraph,"A09e actual color route "+colorKind+" "+oldColorRoute+"/"+newColorRoute+"\n"+newHdrColorGraph);
     Must(newHdrColorGraph.Contains("fruc_vulkan=fps=48000/1001:perf=medium:grid=4,hwdownload,format=p010le,")&&!newHdrColorGraph.Contains("lut_type=normalized")&&
       newHdrColorGraph.Contains("libplacebo=w=1280:h=")==(colorGeometry=="720")&&
       (colorKind=="LEGACY"?newHdrColorGraph.Contains("format=yuv444p16le,lutyuv="):newHdrColorGraph.Contains("lut3d=")&&newHdrColorGraph.Contains("zscale=matrixin=gbr:matrix=bt2020nc")),"A09e HDR-domain processing");
     string hdrColorSignal=",setparams=range="+colorRange+":color_primaries=bt2020:color_trc="+colorTransfer+":colorspace=bt2020nc";
     string oldHdrColorTail=",hwdownload,format=p010le"+hdrColorSignal+",format=p010le[vout]";
     string hdrColorNotice=(string)applyFruc.Invoke(null,new object[]{newHdrColor,newColorRoute});
     Must(oldHdrColorGraph.EndsWith(oldHdrColorTail)&&hdrColorNotice.Contains("A09e HDR Plate -> CUDA")&&stableHdrCube(Graph(newHdrColor))==oldHdrColorGraph.Substring(0,oldHdrColorGraph.Length-oldHdrColorTail.Length)+hdrColorSignal+",hwupload=derive_device=cuda[vout]"&&!newHdrColor.Contains("-pix_fmt")&&newHdrColor[newHdrColor.LastIndexOf("-color_range")+1]==colorRange&&newHdrColor[newHdrColor.LastIndexOf("-color_trc")+1]==colorTransfer&&newHdrColor.Contains("copy"),"A09e tail only "+hdrColorNotice+"\n"+oldHdrColorGraph+"\n"+Graph(newHdrColor));
     var badColor=new List<string>(oldHdrColor);badColor[badColor.IndexOf("-filter_complex")+1]=Graph(oldHdrColor).Replace(oldHdrColorTail,",hwdownload,format=p010le,format=p010le[vout]");string beforeColor=Graph(badColor);
     Must(((string)applyFruc.Invoke(null,new object[]{badColor,newColorRoute})).Contains("Existing transport")&&Graph(badColor)==beforeColor&&badColor.Contains("-pix_fmt"),"A09e invalid HDR signal fallback");
    }
    s["FG_COLOR_ENABLED"]="0";s.Remove("FG_COLOR_GRADE");s["FG_LUT_PATH"]=lut;s["FG_CINEMATIC_FRAME"]="1";s["FG_FRAME_MODE"]="LETTERBOX";FrucPlan(root,input,m,c,s,out protectedRoute);Must(protectedRoute==0,"A09e bars protected");
   }finally{frucDepthCache.Remove(frucDepthKey);}
  }finally{Directory.Delete(root,true);}
  Console.WriteLine("PASS RL-R01a, A13, A08a-j, A09a/b/c/d/e/f, A14a/b and composed LUT naming production graph contracts; actual GPU acceptance pending.");
 }
}
'@
$shim=Join-Path ([IO.Path]::GetTempPath()) ('FGS_RL_LutPlan_'+[Guid]::NewGuid().ToString('N')+'.exe')
try{
    Add-Type -TypeDefinition 'public static class RlLutPlanShim { public static int Main(string[] args) { if(System.Array.IndexOf(args,"stream=width,height")>=0){System.Console.WriteLine("width=1920");System.Console.WriteLine("height=1080");} if(System.Array.IndexOf(args,"stream=codec_type,start_time")>=0){System.Console.WriteLine("codec_type=video");System.Console.WriteLine("start_time=1.57");System.Console.WriteLine("codec_type=audio");System.Console.WriteLine("start_time=1.25");} if(System.Array.IndexOf(args,"encoder=ffv1")>=0)System.Console.WriteLine("Encoder ffv1 [plan-only]"); if(System.Array.IndexOf(args,"-c:s")>=0 && System.Array.IndexOf(args,"ass")>=0){int i=System.Array.IndexOf(args,"-i");if(i>=0&&i+1<args.Length)System.IO.File.Copy(args[i+1],args[args.Length-1],true);} return 0; } }' -OutputAssembly $shim -OutputType ConsoleApplication
    [RlPlateAudit]::Run((Resolve-Path -LiteralPath $Exe).Path,$shim)
}catch{
    Write-Host $_.Exception.ToString()
    throw
}finally{Remove-Item -LiteralPath $shim -Force -ErrorAction SilentlyContinue}
