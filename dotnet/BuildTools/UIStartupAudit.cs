using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Text;
using System.Windows.Forms;
using System.Drawing;
using System.Drawing.Imaging;
internal static class UIStartupSmoke {
 private static string visualDirectory;
 private static readonly List<string> metrics=new List<string>{"surface,name,type,left,top,width,height,text"};
 [STAThread] private static int Main(string[] args) {
  var lines=new List<string>();Form form=null;
  try {
   if(args.Length!=2)throw new ArgumentException("Expected application EXE and report paths");
   visualDirectory=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[1])),"Visual_R4");Directory.CreateDirectory(visualDirectory);
   lines.Add("Runner base directory: "+AppDomain.CurrentDomain.BaseDirectory);
   Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
   var asm=Assembly.LoadFrom(Path.GetFullPath(args[0]));
   var type=asm.GetType("FilmGrainStudioPreview.MainForm",true);
   var flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
   form=(Form)Activator.CreateInstance(type,flags,null,new object[]{true},null);
   // UI events legitimately save settings. Route every subsequent write to a
   // test-owned INI before exercising controls; never inject only in-memory values.
   object isolatedConfig=type.GetField("config",flags).GetValue(form);
   string isolatedDirectory=Path.Combine(Path.GetDirectoryName(visualDirectory),"UI_Config 中文 ' [],; & %");Directory.CreateDirectory(isolatedDirectory);
   isolatedConfig.GetType().GetField("configPath",flags).SetValue(isolatedConfig,Path.Combine(isolatedDirectory,"FilmGrain_Config.ini"));
   isolatedConfig.GetType().GetMethod("Load",flags).Invoke(isolatedConfig,null);
   lines.Add("UI event configuration isolated inside the project audit directory");
   lines.Add("PASS actual MainForm constructor with hardware capabilities not loaded");
   var startup=asm.GetType("FilmGrainStudioPreview.NativeStartupCore",true).GetMethod("Parse",BindingFlags.Static|BindingFlags.NonPublic);
   var cli=startup.Invoke(null,new object[]{new[]{"--interpolation=rife","--interpolation=mvutensils"},Environment.CurrentDirectory});
   if(!(bool)cli.GetType().GetField("MvuInterpolation",flags).GetValue(cli)||(bool)cli.GetType().GetField("RifeInterpolation",flags).GetValue(cli))throw new Exception("MVUtensils startup selection");
   cli=startup.Invoke(null,new object[]{new[]{"--interpolation=mvutensils","--interpolation=occfgv2"},Environment.CurrentDirectory});
   if((bool)cli.GetType().GetField("MvuInterpolation",flags).GetValue(cli)||!(bool)cli.GetType().GetField("OccInterpolation",flags).GetValue(cli))throw new Exception("MVUtensils startup precedence");
   cli=startup.Invoke(null,new object[]{new[]{"--interpolation=mvutensils","--interpolation=occfgv3"},Environment.CurrentDirectory});
   if((bool)cli.GetType().GetField("MvuInterpolation",flags).GetValue(cli)||!(bool)cli.GetType().GetField("OccInterpolation",flags).GetValue(cli))throw new Exception("OccFGv3 startup selection");
   lines.Add("PASS MVUtensils CLI selection, OccFGv3 and legacy OccFGv2 CLI aliases, last explicit engine precedence");
   var update=type.GetMethod("UpdateSfeUi",flags);
   var codec=(ComboBox)type.GetField("cmbCodec",flags).GetValue(form);
   var speed=(ComboBox)type.GetField("cmbSpeed",flags).GetValue(form);
   // Capability fixtures exercise actual MainForm transitions without detector processes.
   var grain=(ComboBox)type.GetField("cmbGrainMode",flags).GetValue(form);
   var family=(ComboBox)type.GetField("cmbCodecFamily",flags).GetValue(form);
   var cpu=(CheckBox)type.GetField("chkCpuEncoder",flags).GetValue(form);
   string av1Title=((GroupBox)type.GetField("grpGrain",flags).GetValue(form)).Text;
   if(codec.SelectedIndex!=0||family.SelectedIndex!=0||grain.SelectedIndex!=0)
    throw new Exception("Fresh AV1 / recommended Film Preset default changed");
   var capsType=asm.GetType("FilmGrainStudioPreview.HardwareCapabilitySnapshot",true);
   object fixture=Activator.CreateInstance(capsType,true);
   foreach(string key in new[]{"Ready","SvtHdrReady","SvtHdrAvailable","HevcAvailable","H264Available"})capsType.GetProperty(key).SetValue(fixture,true,null);
   capsType.GetProperty("GpuName").SetValue(fixture,"T600 UI fixture",null);
   capsType.GetProperty("Av1Available").SetValue(fixture,false,null);
   type.GetField("hardwareCaps",flags).SetValue(form,fixture);
   type.GetField("hardwareCapsReady",flags).SetValue(form,true);
   type.GetMethod("ApplyHardwareCapabilities",flags).Invoke(form,null);
   if(codec.SelectedIndex!=2||family.SelectedIndex!=0||!cpu.Checked||grain.SelectedIndex!=0)
    throw new Exception("T600 must keep AV1 family with SVT and recommended Film Preset");
   if(((GroupBox)type.GetField("grpGrain",flags).GetValue(form)).Text!=av1Title)
    throw new Exception("AV1 grain group title differs between CPU and NVENC");
   grain.SelectedIndex=1; // ISO is a shared AV1 effect; only backend is changing below.
   capsType.GetProperty("Av1Available").SetValue(fixture,true,null);
   capsType.GetProperty("GpuName").SetValue(fixture,"RTX4080 UI fixture",null);
   codec.SelectedIndex=0;
   if(family.SelectedIndex!=0||cpu.Checked||grain.SelectedIndex!=1)throw new Exception("SVT to NVENC lost shared ISO selection");
   cpu.Checked=true;
   if(codec.SelectedIndex!=2||grain.SelectedIndex!=1)throw new Exception("NVENC to SVT lost shared ISO selection");
   grain.SelectedIndex=0;
   codec.SelectedIndex=1;grain.SelectedIndex=0; // An unrelated HEVC plate choice must not become SVT's default.
   isolatedConfig.GetType().GetMethod("SaveValue",flags).Invoke(isolatedConfig,new object[]{"CPU_CODEC","SVT"});
   codec.SelectedIndex=2;
   if(grain.SelectedIndex!=0)throw new Exception("HEVC plate choice leaked into AV1 SVT");
   grain.SelectedIndex=2;
   object saved=type.GetMethod("CaptureFileEditor",flags).Invoke(form,null);
   grain.SelectedIndex=0;
   type.GetMethod("ApplyFileEditor",flags).Invoke(form,new object[]{saved,false});
   if(grain.SelectedIndex!=2)throw new Exception("Explicit saved SVT plate selection was reset to default");
   lines.Add("PASS T600/RTX4080 AV1 backend defaults, common recommended Film Preset/title, shared selection, isolated HEVC choice, saved SVT plate restoration");
   // Old presets store 3 as NVEncC FRUC and 4 as NVEncC AI.
   var interpolationMode=(ComboBox)type.GetField("cmbInterpolationMode",flags).GetValue(form);
   if(interpolationMode.Items.Count!=8 || interpolationMode.Items[0].ToString()!="OpenSVPFlow · HDR" || interpolationMode.Items[1].ToString()!="MVUtensils · HDR" || interpolationMode.Items[2].ToString()!="OccFGv3 · HDR" || interpolationMode.Items[3].ToString()!="EchoFG · HDR" || interpolationMode.Items[4].ToString()!="RIFE AI · HDR" || interpolationMode.Items[5].ToString()!="NVEncC AI · HDR" || !interpolationMode.Items[6].ToString().StartsWith("FRUC Vulkan") || interpolationMode.Items[7].ToString()!="NVEncC FRUC")throw new Exception("Interpolation display order is incorrect");
   var interpolationCore=type.Assembly.GetType("FilmGrainStudioPreview.NvencInterpolationCore",true);
   var map=interpolationCore.GetMethod("StoredIndex",BindingFlags.Static|BindingFlags.NonPublic);
   var engine=interpolationCore.GetMethod("Engine",BindingFlags.Static|BindingFlags.NonPublic);
   for(int display=1;display<=7;display++) {
    int stored=(int)map.Invoke(null,new object[]{display});
    string expected=new[]{"SVP","MVUTENSILS","OCCFGV3","ECHOFG","RIFE","NVENC_AI","FRUC","NVENC_FRUC"}[display];
    if((string)engine.Invoke(null,new object[]{stored})!=expected)throw new Exception("Display engine mapping is incorrect");
    type.GetField("restoringFileEditor",flags).SetValue(form,true);
    try{interpolationMode.SelectedIndex=display;}finally{type.GetField("restoringFileEditor",flags).SetValue(form,false);}
    object editor=type.GetMethod("CaptureFileEditor",flags).Invoke(form,null);
    var controls=(Dictionary<string,string>)editor.GetType().GetField("Controls",flags).GetValue(editor);
    if(controls["cmbInterpolationMode"]!=new[]{"0","8","7","5","6","4","2","3"}[display])throw new Exception("Stored preset index changed meaning");
    type.GetField("restoringFileEditor",flags).SetValue(form,true);
    try{interpolationMode.SelectedIndex=0;}finally{type.GetField("restoringFileEditor",flags).SetValue(form,false);}
    type.GetMethod("ApplyFileEditor",flags).Invoke(form,new object[]{editor,false});
    if(interpolationMode.SelectedIndex!=display)throw new Exception("Stored preset index restored to the wrong engine");
   }
   type.GetField("restoringFileEditor",flags).SetValue(form,true);
   try{interpolationMode.SelectedIndex=0;}finally{type.GetField("restoringFileEditor",flags).SetValue(form,false);}
   object legacy=type.GetMethod("CaptureFileEditor",flags).Invoke(form,null);
   var oldControls=(Dictionary<string,string>)legacy.GetType().GetField("Controls",flags).GetValue(legacy);
   oldControls["cmbInterpolationMode"]="1";
   type.GetMethod("ApplyFileEditor",flags).Invoke(form,new object[]{legacy,true});
   object migrated=type.GetMethod("CaptureFileEditor",flags).Invoke(form,null);
   var migratedControls=(Dictionary<string,string>)migrated.GetType().GetField("Controls",flags).GetValue(migrated);
   var migratedConfig=(Dictionary<string,string>)migrated.GetType().GetField("Config",flags).GetValue(migrated);
   if(interpolationMode.SelectedIndex!=0||migratedControls["cmbInterpolationMode"]!="1"||migratedConfig["SVP_PRESET"]!="BALANCED")
    throw new Exception("Legacy OpenSVPFlow Balanced preset changed meaning");
   oldControls["cmbInterpolationMode"]="0";
   type.GetMethod("ApplyFileEditor",flags).Invoke(form,new object[]{legacy,false});
   lines.Add("PASS consolidated OpenSVPFlow, legacy Balanced preset and NVEncC indices 3/4 and RIFE index 6 round trip");
   // Restore the original audit's capability-neutral setup.
   type.GetField("hardwareCapsReady",flags).SetValue(form,false);
   type.GetField("hardwareCaps",flags).SetValue(form,null);
   isolatedConfig.GetType().GetMethod("SaveValue",flags).Invoke(isolatedConfig,new object[]{"CPU_CODEC","X264"});
   type.GetField("av1GrainModeIndex",flags).SetValue(form,0);
   type.GetField("svtGrainModeIndex",flags).SetValue(form,3);
   type.GetField("pixelOnlyGrainModeIndex",flags).SetValue(form,1);
   for(int i=0;i<4;i++) {
    codec.SelectedIndex=i;update.Invoke(form,null);
    if(codec.SelectedIndex!=i)throw new Exception("Codec selection did not remain at "+i);
    if(speed.Items.Count>1){speed.SelectedIndex=1;update.Invoke(form,null);}
    lines.Add("PASS codec selection / speed / SFE events: index "+i);
   }
   type.GetField("startupIdleStarted",flags).SetValue(form,true);
   form.Show();form.Refresh();
   if(!form.Visible||!form.IsHandleCreated)throw new Exception("Main window did not become visible");
   lines.Add("PASS actual main window show / first paint");
   CheckQtgmcQuick(form,type,flags,isolatedConfig,lines);
   CheckIndependentWindowMemory(type,flags,isolatedConfig,lines);
   CheckFullLogCopy(form,type,flags,lines);
   CheckMainTabs(form,type,flags,lines);
   CheckGpuEngineAggregation(type.Assembly,lines);
#if FGS_COMPACT
   CheckCompactHeaderAndBorder(form,type,flags,lines);
   CheckCompactViewport(form,type,flags,lines);
   CheckCompactTooltip(type.Assembly,lines);
   CheckCompactRestore(form,type,flags,lines);
#endif
   using(var graphics=form.CreateGraphics())lines.Add("Observed DPI: "+graphics.DpiX+" x "+graphics.DpiY+"; no simulated DPI coverage claimed");
   CheckPromptThemes(form,type,flags,lines);
   foreach(string theme in new[]{"LIGHT","DARK"}){
    type.GetField("selectedThemeMode",flags).SetValue(form,theme);
    type.GetMethod("ApplySelectedTheme",flags,null,Type.EmptyTypes,null).Invoke(form,null);
    for(int i=0;i<4;i++){codec.SelectedIndex=i;form.Refresh();Application.DoEvents();Capture(form,theme+"_codec_"+i);}
    var tabs=(TabControl)type.GetField("mainTabs",flags).GetValue(form);
    tabs.SelectedIndex=1;Application.DoEvents();Capture(form,theme+"_monitor");
    if(theme=="DARK")CheckTimelineEmptyArea(form,type,flags,lines);
    tabs.SelectedIndex=0;Application.DoEvents();
    CheckAdvanced(form,type,flags,lines,true,true,theme);
    CheckAlternateHdrLanguage(form,type,flags,lines,theme);
   }
   CheckSvtEncoderQuick(form,type,flags,lines);
   CheckSvpQuick(form,type,flags,lines);
   CheckEchoQuick(form,type,flags,lines);
   CheckOccQuick(form,type,flags,lines);
   CheckMvuQuick(form,type,flags,lines);
   CheckRifeQuick(form,type,flags,lines);
   CheckRifePreparationPaint(form,type,flags,lines);
   CheckGrainTableCoverage(type.Assembly,lines);
   CheckPreviewSeek(form,type.Assembly,lines);
   CheckWorkshopSeek(form,type.Assembly,lines);
   CheckHdrSdrPreviewWithoutBorder(type.Assembly,lines);
   CheckTrueHdr(form,type,flags,lines);
   CheckToolStatusDetails(form,type,flags,lines);
   CheckAqCapabilities(form,type,flags,lines);
   CheckCapturedAq(form,type,flags,lines);
   File.WriteAllLines(Path.Combine(visualDirectory,"ControlBounds.csv"),metrics,new UTF8Encoding(true));
   // Exercise the real owner-close lifecycle with a long-running child, without a GPU.
   var launch=type.GetMethod("RunGpuAdvancedPreviewProcess",flags);
   var active=type.GetField("gpuPreviewProcess",flags);
   string shell=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),@"WindowsPowerShell\v1.0\powershell.exe");
   Exception workerError=null;
   var worker=new System.Threading.Thread(delegate() {
    try{launch.Invoke(form,new object[]{shell,new List<string>{"-NoProfile","-NonInteractive","-Command","Start-Sleep -Seconds 30"},null});}
    catch(Exception ex){workerError=ex;}
   });worker.IsBackground=true;worker.Start();
   System.Diagnostics.Process child=null;
   for(int i=0;i<100&&child==null;i++){System.Threading.Thread.Sleep(50);var started=(System.Diagnostics.Process)active.GetValue(form);if(started!=null)try{child=System.Diagnostics.Process.GetProcessById(started.Id);}catch(InvalidOperationException){}}
   if(child==null)throw new Exception("GPU preview lifecycle test child did not start",workerError);
   using(child) {
    form.Close();
    if(!child.WaitForExit(5000))throw new Exception("GPU preview child survived closing the main form");
   }
   if(!worker.Join(5000))throw new Exception("GPU preview worker did not exit");
   bool rejected=false;
   try {launch.Invoke(form,new object[]{shell,new List<string>{"-NoProfile","-Command","exit"},null});}
   catch(TargetInvocationException ex){rejected=ex.InnerException is OperationCanceledException;}
   if(!rejected)throw new Exception("Preview could start after the main form closed");
   form.Dispose();form=null;
   lines.Add("PASS main window closes active GPU preview and rejects late starts");
   File.WriteAllLines(args[1],lines,new UTF8Encoding(true));
   foreach(string line in lines)Console.WriteLine(line);
   return 0;
  }catch(Exception ex){
   lines.Add("FAIL "+ex.ToString());
   if(args.Length==2)File.WriteAllLines(args[1],lines,new UTF8Encoding(true));
   foreach(string line in lines)Console.Error.WriteLine(line);return 1;
  }finally{if(form!=null){form.Close();form.Dispose();}}
 }

 private static void CheckMainTabs(Form form,Type type,BindingFlags flags,List<string> lines){
  var tabs=(TabControl)type.GetField("mainTabs",flags).GetValue(form);
  var files=(ListView)type.GetField("listFiles",flags).GetValue(form);
  var info=(Control)type.GetField("lblMediaInfo",flags).GetValue(form);
  var start=(Control)type.GetField("btnStart",flags).GetValue(form);
  var log=(ListView)type.GetField("log",flags).GetValue(form);
  var border=(Control)type.GetField("picCompactBorder",flags).GetValue(form);
  var resource=form.Controls.Find("COMPACT_RESOURCE_MONITOR",true).Single();
  if(tabs.TabCount!=2||tabs.SelectedIndex!=0||tabs.Contains(files)||tabs.Contains(info)||tabs.Contains(start)||
     !tabs.TabPages[0].Contains(border)||!tabs.TabPages[1].Contains(resource)||!tabs.TabPages[1].Contains(log))
   throw new Exception("Main pages do not share the queue/footer or contain the correct controls");
  Rectangle queue=files.Bounds,media=info.Bounds,footer=start.Bounds;
  Size client=form.ClientSize,tabSize=tabs.Size;
  IntPtr fileHandle=files.Handle;
  type.GetMethod("BeginTimelinePreparation",flags).Invoke(form,new object[]{1});
  Application.DoEvents();
  if(tabs.SelectedIndex!=0||log.Visible||!border.Visible)
   throw new Exception("Preparation switched to the monitor before launch validation");
  var task=Activator.CreateInstance(type.Assembly.GetType("FilmGrainStudioPreview.BridgeTaskRequest",true),true);
  var index=task.GetType().GetProperty("QueueIndex");
  var select=type.GetMethod("SelectRunMonitorForStartedTask",flags);
  index.SetValue(task,1,null);
  select.Invoke(form,new object[]{task,false});Application.DoEvents();
  if(tabs.SelectedIndex!=0)throw new Exception("Declined or failed launch changed tabs");
  select.Invoke(form,new object[]{task,true});Application.DoEvents();
  if(tabs.SelectedIndex!=1||!log.Visible||!resource.Visible||border.Visible)
   throw new Exception("First accepted running task did not select monitor page");
  tabs.SelectedIndex=0;Application.DoEvents();
  index.SetValue(task,2,null);select.Invoke(form,new object[]{task,true});Application.DoEvents();
  if(tabs.SelectedIndex!=0)throw new Exception("Subsequent queue item overrode user tab selection");
  tabs.SelectedIndex=1;Application.DoEvents();
  var monitorLayout=(TableLayoutPanel)form.Controls.Find("MAIN_MONITOR_LAYOUT",true).Single();
  var timelineGroup=form.Controls.Find("MAIN_TIMELINE_GROUP",true).Single();
  if(monitorLayout.GetColumnSpan(timelineGroup)!=2||monitorLayout.GetRow(timelineGroup)!=1||
     timelineGroup.Width<monitorLayout.ClientSize.Width-12||log.Width<monitorLayout.ClientSize.Width*0.90||
     monitorLayout.Controls.Cast<Control>().Any(c=>c!=timelineGroup&&c.Bottom>timelineGroup.Top))
   throw new Exception("Timeline does not span both monitor columns below the two upper groups");
  IntPtr logHandle=log.Handle;int count=log.Items.Count;
  for(int i=0;i<8;i++){
   tabs.SelectedIndex=0;Application.DoEvents();
   if(log.Visible||resource.Visible||!border.Visible)throw new Exception("Settings page visibility incorrect");
   tabs.SelectedIndex=1;Application.DoEvents();
   if(!log.Visible||!resource.Visible||border.Visible)throw new Exception("Monitor page visibility incorrect");
   if(files.Bounds!=queue||info.Bounds!=media||start.Bounds!=footer||form.ClientSize!=client||tabs.Size!=tabSize||
      files.Handle!=fileHandle||log.Handle!=logHandle||log.Items.Count!=count)
    throw new Exception("Tab switch changed shared geometry, controls or timeline history");
  }
  Capture(form,"MAIN_monitor");tabs.SelectedIndex=0;Application.DoEvents();Capture(form,"MAIN_settings");
  lines.Add("PASS main tabs: preparation and declined launch stay put, first running item switches, later queue items respect user selection, eight round trips, fixed shared queue/footer, full-width lower timeline and HWNDs retained");
 }
 private static void CheckTimelineEmptyArea(Form form,Type type,BindingFlags flags,List<string> lines){
  var log=(ListView)type.GetField("log",flags).GetValue(form);
  if(!(bool)log.GetType().GetField("SuppressEmptyColumnLines",flags).GetValue(log))
   throw new Exception("Timeline empty-column paint policy missing");
  // Exercise native list painting during unbatched mutations. Insertion/removal
  // can synchronously notify custom draw before the managed item map is settled.
  Exception paintError=null;
  System.Threading.ThreadExceptionEventHandler watch=delegate(object sender,System.Threading.ThreadExceptionEventArgs e){paintError=e.Exception;};
  Application.ThreadException+=watch;
  try{
   type.GetMethod("ClearTimelineRows",flags).Invoke(form,null);
   for(int pass=0;pass<24;pass++){
    for(int i=0;i<12;i++){
     var row=new ListViewItem(new[]{"00:00:00","Timeline mutation "+pass+"/"+i});
     log.Items.Add(row);row.EnsureVisible();log.Refresh();
    }
    log.Items.RemoveAt(log.Items.Count-1);log.Refresh();log.Items.Clear();log.Refresh();Application.DoEvents();
    if(paintError!=null)throw new Exception("Unhandled timeline paint during native item mutation",paintError);
   }
   log.Items.Add(new ListViewItem(new[]{"00:00:00","Timeline empty area fixture"}));
   log.Refresh();Application.DoEvents();
   if(paintError!=null)throw new Exception("Unhandled timeline paint after clearing",paintError);
  }finally{Application.ThreadException-=watch;}
  lines.Add("PASS dark timeline repeated insert, scroll, remove and clear with synchronous repaint");
  if(log.Items.Count==0)throw new Exception("Missing timeline fixture row");
  log.Items[0].EnsureVisible();log.Refresh();Application.DoEvents();
  int top=Math.Max(0,log.Items[log.Items.Count-1].Bounds.Bottom)+3;
  if(log.ClientSize.Height-top<6)throw new Exception("Timeline fixture has no empty region");
  using(var bitmap=new Bitmap(log.Width,log.Height)){
   log.DrawToBitmap(bitmap,new Rectangle(Point.Empty,log.Size));
   // Test the blank area around the two real column boundaries, excluding non-client edges.
   int right=Math.Min(log.ClientSize.Width-2,log.Columns[0].Width+log.Columns[1].Width-1);
   int mid=log.Columns[0].Width;
   for(int y=top;y<Math.Min(log.ClientSize.Height-2,top+24);y++)
    foreach(int x in new[]{mid-1,mid,mid+1,right-1,right})
     if(x>1&&x<bitmap.Width-2&&bitmap.GetPixel(x,y).ToArgb()!=bitmap.GetPixel(mid+8,y).ToArgb())
      throw new Exception("Unexpected vertical stroke in the timeline empty area: "+x+","+y);
  }
  lines.Add("PASS dark timeline empty area has no column divider strokes");
 }
 private static void CheckGpuEngineAggregation(Assembly assembly,List<string> lines){
  var engine=assembly.GetType("FilmGrainStudioPreview.WindowsGpuEngines",true);
  var sample=engine.GetNestedType("Reading",BindingFlags.NonPublic);
  var flags=BindingFlags.Static|BindingFlags.NonPublic;
  var aggregate=engine.GetMethods(flags).Single(m=>m.Name=="Aggregate"&&m.GetParameters().Length==6);
  string prefix="pid_1_luid_0x00000001_0x00000002_phys_0_eng_";
  var data=Array.CreateInstance(sample,6);
  var values=new[]{new object[]{prefix+"0_engtype_3D",20.0,0u},new object[]{prefix.Replace("pid_1","pid_2")+"0_engtype_3D",30.0,0u},
   new object[]{prefix+"1_engtype_VideoDecode",10.0,0u},new object[]{prefix+"2_engtype_VideoDecode",80.0,0u},
   new object[]{prefix+"3_engtype_Copy",0.0,2u},new object[]{prefix.Replace("00000002","00000003")+"4_engtype_Other",100.0,0u}};
  for(int i=0;i<values.Length;i++)data.SetValue(Activator.CreateInstance(sample,BindingFlags.Instance|BindingFlags.NonPublic,null,values[i],null),i);
  object[] args={data,"00000001_00000002",1u,null,0,null};
  double max=(double)aggregate.Invoke(null,args);
  var result=(Array)args[5];
  if(max!=80||result.Length!=4||(int)args[4]!=4)throw new Exception("GPU engine aggregation mixed adapters or physical engines");
  var expected=new[]{50.0,10.0,80.0,-1.0};
  for(int i=0;i<expected.Length;i++){
   object reading=result.GetValue(i);
   if((double)reading.GetType().GetField("Percent",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(reading)!=expected[i])
    throw new Exception("GPU engine utilization was not aggregated individually");
  }
  lines.Add("PASS GPU engine fixture: process sum, independent duplicate engine names, invalid counter and different adapter");
 }
 private static void CheckPromptThemes(Form main,Type type,BindingFlags flags,List<string> lines){
  var staticFlags=BindingFlags.Static|BindingFlags.NonPublic;
  var promptType=type.Assembly.GetType("FilmGrainStudioPreview.FgsMessageBox",true);
  var show=promptType.GetMethod("Show",staticFlags,null,new[]{typeof(IWin32Window),typeof(string),typeof(string),typeof(MessageBoxButtons),typeof(MessageBoxIcon),typeof(MessageBoxDefaultButton),typeof(string)},null);
  var attach=type.GetMethod("AttachOwnedTheme",staticFlags);
  var mode=type.GetField("selectedThemeMode",flags);
  var apply=type.GetMethod("ApplySelectedTheme",flags,null,Type.EmptyTypes,null);
  Action<bool> select=delegate(bool dark){mode.SetValue(main,dark?"DARK":"LIGHT");apply.Invoke(main,null);};
  Action<Form,bool> verify=delegate(Form prompt,bool dark){
   if((prompt.BackColor.GetBrightness()<0.35f)!=dark || (prompt.ForeColor.GetBrightness()>0.6f)!=dark)throw new Exception("Prompt surface/text did not follow selected theme");
   foreach(Control child in prompt.Controls){
    if(child is TextBoxBase && (child.BackColor.ToArgb()!=prompt.BackColor.ToArgb() || (child.ForeColor.GetBrightness()>0.6f)!=dark))throw new Exception("Prompt body theme mismatch");
    if(child is Button && (bool)child.GetType().GetProperty("DarkTheme").GetValue(child,null)!=dark)throw new Exception("Prompt button theme mismatch");
   }
   if((bool)prompt.GetType().GetProperty("DarkTheme").GetValue(prompt,null)!=dark)throw new Exception("Prompt caption theme mismatch");
  };
  foreach(bool dark in new[]{false,true,false}){
   select(dark);
   using(var nested=new Form()){
    var button=new Button();nested.Controls.Add(button);attach.Invoke(null,new object[]{nested,main,null});nested.Show(main);
    foreach(IWin32Window owner in new IWin32Window[]{main,button,null}){
     Exception failure=null;bool observed=false;
     using(var timer=new Timer{Interval=30}){
      timer.Tick+=delegate{
       Form prompt=Application.OpenForms.Cast<Form>().FirstOrDefault(f=>f.Text=="Theme regression prompt");
       if(prompt==null)return;
       timer.Stop();
       try{
        verify(prompt,dark);
        select(!dark);verify(prompt,!dark);
        select(dark);verify(prompt,dark);
        observed=true;
       }catch(Exception ex){failure=ex;}
       finally{prompt.DialogResult=DialogResult.No;}
      };
      timer.Start();
      object result=show.Invoke(null,new object[]{owner,"Theme regression body","Theme regression prompt",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2,null});
      timer.Stop();
      if(failure!=null)throw failure;
      if(!observed || (DialogResult)result!=DialogResult.No)throw new Exception("Prompt result or live theme regression");
     }
    }
    nested.Close();
   }
  }
  lines.Add("PASS real prompt LIGHT/DARK/LIGHT, explicit/nested/control/ownerless owner, live theme switch and No result");
 }
#if !FGS_COMPACT
 private static void CheckFullLogCopy(Form form,Type type,BindingFlags flags,List<string> lines){
  var sessionField=type.GetField("fullLog",flags);
  var taskField=type.GetField("taskLog",flags);
  object oldSession=sessionField.GetValue(form),oldTask=taskField.GetValue(form);
  var logType=sessionField.FieldType;
  string fixture=Path.Combine(Path.GetDirectoryName(visualDirectory),"CopyLog 中文 & ( ) ^ % ! "+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(fixture);
  IDisposable session=null,task=null;
  try{
   session=(IDisposable)Activator.CreateInstance(logType,flags,null,new object[]{fixture,"Session",0},null);
   task=(IDisposable)Activator.CreateInstance(logType,flags,null,new object[]{fixture,"Task",0},null);
   var write=logType.GetMethod("Write",flags);
   var read=type.GetMethod("ReadFullLogText",flags);
   string sessionText="[session] 启动\r\n";
   string taskText="ffmpeg -i \"H:\\Tester & ( ) ^ % ! -=\\中文.mkv\"\r\nframe=123 fps=59.94\r\n[raw stderr] 完整日志\n";
   write.Invoke(session,new object[]{sessionText});
   sessionField.SetValue(form,session);taskField.SetValue(form,null);
   if((string)read.Invoke(form,null)!=sessionText)throw new Exception("Full log copy did not read the live session file");
   var mirror=type.GetMethod("WriteTaskLog",flags);
   taskField.SetValue(form,task);
   type.GetMethod("AppendTaskDiagnosticLog",flags).Invoke(form,new object[]{taskText});
   var timeline=(ListView)type.GetField("log",flags).GetValue(form);
   timeline.Items.Add(new ListViewItem(new[]{"00:00","summary-only fixture"}));
   if((string)read.Invoke(form,null)!=sessionText+taskText)throw new Exception("Full log lost session or first task");
   type.GetMethod("ClearTimelineRows",flags).Invoke(form,null);
   if((string)read.Invoke(form,null)!=sessionText+taskText)throw new Exception("Clearing visible timeline changed complete log copy");
   string extra="[runner] exit_code=1\r\n";
   mirror.Invoke(form,new object[]{extra});
   string firstTask=taskText+extra;
   if((string)logType.GetMethod("ReadText",flags).Invoke(task,null)!=firstTask)throw new Exception("Independent first task log lost raw content");
   task.Dispose();
   if((string)read.Invoke(form,null)!=sessionText+firstTask)throw new Exception("Full log failed after first task closed");
   using(var second=(IDisposable)Activator.CreateInstance(logType,flags,null,new object[]{fixture,"Task",0},null)){
    taskField.SetValue(form,second);
    string secondText="[Task] second\r\n[runner] exit_code=0\r\n";
    type.GetMethod("AppendTaskLog",flags).Invoke(form,new object[]{secondText});
    if((string)read.Invoke(form,null)!=sessionText+firstTask+secondText)throw new Exception("Full log lost prior task after starting second task");
    if((string)logType.GetMethod("ReadText",flags).Invoke(second,null)!=secondText)throw new Exception("Independent second task log contaminated");
    if((string)logType.GetMethod("ReadText",flags).Invoke(task,null)!=firstTask)throw new Exception("First task log modified by second task");
   }
   lines.Add("PASS full session log includes both tasks, raw diagnostics and completion; independent task files retained; clearing timeline preserves transcript");
  }finally{
   sessionField.SetValue(form,oldSession);taskField.SetValue(form,oldTask);
   if(task!=null)task.Dispose();if(session!=null)session.Dispose();
   Directory.Delete(fixture,true);
  }
 }
#endif
 private static void CheckIndependentWindowMemory(Type type,BindingFlags flags,object config,List<string> lines){
  var key=type.GetField("WindowMemoryKey",BindingFlags.Static|BindingFlags.NonPublic);
#if FGS_COMPACT
  string expected="MAIN_WINDOW_COMPACT";
#else
  string expected="MAIN_WINDOW";
#endif
  if(key==null||(string)key.GetRawConstantValue()!=expected)throw new Exception("Wrong UI window memory key");
  var t=config.GetType();var get=t.GetMethod("Get",flags,null,new[]{typeof(string)},null);var save=t.GetMethod("SaveValue",flags);
  string oldClassic=(string)get.Invoke(config,new object[]{"MAIN_WINDOW"}),oldCompact=(string)get.Invoke(config,new object[]{"MAIN_WINDOW_COMPACT"});
  try{
   save.Invoke(config,new object[]{"MAIN_WINDOW","20,30,1200,800,Normal"});
   save.Invoke(config,new object[]{"MAIN_WINDOW_COMPACT","40,50,900,700,Maximized"});
   t.GetMethod("Load",flags).Invoke(config,null);
   if((string)get.Invoke(config,new object[]{"MAIN_WINDOW"})!="20,30,1200,800,Normal"||
      (string)get.Invoke(config,new object[]{"MAIN_WINDOW_COMPACT"})!="40,50,900,700,Maximized")
    throw new Exception("UI window memory keys did not persist independently");
   lines.Add("PASS independent Classic / Compact window memory keys in shared INI");
  }finally{
   save.Invoke(config,new object[]{"MAIN_WINDOW",oldClassic});save.Invoke(config,new object[]{"MAIN_WINDOW_COMPACT",oldCompact});
  }
 }
 private static void CheckRifePreparationPaint(Form main,Type type,BindingFlags flags,List<string> lines) {
  var files=(ListView)type.GetField("listFiles",flags).GetValue(main);
  var log=(ListView)type.GetField("log",flags).GetValue(main);
  var start=(Button)type.GetField("btnStart",flags).GetValue(main);
  var suspended=new List<Control>();int enableChanges=0;
  EventHandler changed=delegate{enableChanges++;};
  Color filesColor=files.BackColor,logColor=log.BackColor;
  bool startWasEnabled=start.Enabled;
  var tabs=(TabControl)type.GetField("mainTabs",flags).GetValue(main);
  tabs.SelectedIndex=1;Application.DoEvents();
  files.EnabledChanged+=changed;log.EnabledChanged+=changed;
  try {
   type.GetMethod("SuspendPreparationControls",flags).Invoke(main,new object[]{main,suspended});
   Application.DoEvents();
   if(!files.Enabled||!log.Enabled||enableChanges!=0||files.BackColor!=filesColor||log.BackColor!=logColor||start.Enabled)
       throw new Exception("RIFE background preparation disabled a native list or left the Start button enabled");
   Capture(main,"RIFE_preparation_dark");
   tabs.SelectedIndex=0;Application.DoEvents();tabs.SelectedIndex=1;Application.DoEvents();
   if(!tabs.Enabled||tabs.SelectedIndex!=1)throw new Exception("Main tabs blocked during RIFE preparation");
   var native=files.GetType();
   var input=native.GetMethod("IsPreparationInput",BindingFlags.Static|BindingFlags.NonPublic);
   foreach(int message in new[]{0x0100,0x0201,0x0203,0x007b})
    if(!(bool)input.Invoke(null,new object[]{message}))throw new Exception("RIFE preparation input guard missing");
   foreach(int message in new[]{0x000f,0x0014,0x020a})
    if((bool)input.Invoke(null,new object[]{message}))throw new Exception("RIFE preparation blocked painting or scrolling");
  }finally {
   foreach(var c in suspended)if(!c.IsDisposed)c.Enabled=true;
   files.EnabledChanged-=changed;log.EnabledChanged-=changed;
   tabs.SelectedIndex=0;Application.DoEvents();
  }
  if(!files.Enabled||!log.Enabled||enableChanges!=0||start.Enabled!=startWasEnabled)
      throw new Exception("RIFE preparation did not restore original editor state");
  var probe=type.Assembly.GetType("FilmGrainStudioPreview.RifeFilteredCore",true).GetMethod("CandidateFilterHelpPresent",BindingFlags.Static|BindingFlags.NonPublic);
  foreach(string name in new[]{"rife_gpu","fgs_hdr_static"}) {
   if(!(bool)probe.Invoke(null,new object[]{"Filter "+name+"\r\n  description\r\n",name})||
      (bool)probe.Invoke(null,new object[]{"Unknown filter '"+name+"'.",name})||
      (bool)probe.Invoke(null,new object[]{"Filter "+name+"_other\r\n",name}))
       throw new Exception("Special FFmpeg exact filter help signature");
  }
  lines.Add("PASS RIFE preparation native list/log painting and editor restoration; exact special filter help detection");
 }
 private static void CheckQtgmcQuick(Form main,Type type,BindingFlags flags,object config,List<string> lines) {
  var picker=(ComboBox)type.GetField("cmbDeintMethod",flags).GetValue(main);
  var deint=(ComboBox)type.GetField("cmbDeint",flags).GetValue(main);
  var shortcut=(Button)type.GetField("qtgmcShortcut",flags).GetValue(main);
  var save=config.GetType().GetMethod("SaveValue",flags);
  var get=config.GetType().GetMethod("Get",flags);
  int old=picker.SelectedIndex,oldDeint=deint.SelectedIndex;
  string oldMode=(string)get.Invoke(config,new object[]{"QTGMC_MODE"}),oldParity=(string)get.Invoke(config,new object[]{"QTGMC_PARITY"});
  try {
   deint.SelectedIndex=0;picker.SelectedIndex=1;
   if(picker.Items.Count!=4||picker.Items[3].ToString()!="QTGMC (Rust)"||shortcut.Enabled)
    throw new Exception("QTGMC dropdown or default shortcut state");
   if(oldMode!="3"||oldParity!="AUTO")throw new Exception("QTGMC defaults");
   picker.SelectedIndex=3;
   if(!shortcut.Enabled)throw new Exception("QTGMC shortcut disabled");
   Exception failure=null;bool inspected=false;
   using(var timer=new Timer{Interval=100}){
    timer.Tick+=delegate{
     Form dialog=null;
     foreach(Form candidate in Application.OpenForms)if(candidate.Name=="QTGMC_QUICK_DIALOG"){dialog=candidate;break;}
     if(dialog==null)return;
     timer.Stop();
     try{
      var speed=(ComboBox)dialog.Controls.Find("QTGMC_SPEED",true)[0];
      var rate=(ComboBox)dialog.Controls.Find("QTGMC_RATE",true)[0];
      var parity=(ComboBox)dialog.Controls.Find("QTGMC_PARITY",true)[0];
      if(speed.SelectedIndex!=0||rate.SelectedIndex!=0||parity.SelectedIndex!=0)throw new Exception("QTGMC popup defaults");
      speed.SelectedIndex=1;rate.SelectedIndex=1;parity.SelectedIndex=2;
      ((Button)dialog.Controls.Find("QTGMC_QUICK_OK",true)[0]).PerformClick();
      inspected=true;
     }catch(Exception ex){failure=ex;dialog.Close();}
    };
    timer.Start();shortcut.PerformClick();
   }
   if(failure!=null||!inspected)throw new Exception("QTGMC quick dialog did not apply",failure);
   if((string)get.Invoke(config,new object[]{"QTGMC_MODE"})!="6"||(string)get.Invoke(config,new object[]{"QTGMC_PARITY"})!="BFF")throw new Exception("QTGMC settings did not persist");
   var editor=type.GetMethod("CaptureFileEditor",flags).Invoke(main,null);
   var controls=(Dictionary<string,string>)editor.GetType().GetField("Controls",flags).GetValue(editor);
   if(controls["cmbDeintMethod"]!="6")throw new Exception("QTGMC stored variant changed");
   picker.SelectedIndex=1;type.GetMethod("ApplyFileEditor",flags).Invoke(main,new object[]{editor,true});
   if(picker.SelectedIndex!=3||(int)type.GetMethod("QtgmcModeIndex",flags).Invoke(main,null)!=6)throw new Exception("QTGMC editor round trip");
   config.GetType().GetMethod("UseTaskValues",flags).Invoke(config,new object[]{null});
   deint.SelectedIndex=1;if(shortcut.Enabled)throw new Exception("QTGMC shortcut enabled while off");
   lines.Add("PASS QTGMC dropdown, quick defaults, Faster 1x BFF, stored variant and task editor round trip");
  }finally{
   config.GetType().GetMethod("UseTaskValues",flags).Invoke(config,new object[]{null});
   save.Invoke(config,new object[]{"QTGMC_MODE",oldMode});save.Invoke(config,new object[]{"QTGMC_PARITY",oldParity});
   picker.SelectedIndex=old;deint.SelectedIndex=oldDeint;
  }
 }
 private static void CheckOccQuick(Form main,Type type,BindingFlags flags,List<string> lines) {
  var picker=(ComboBox)type.GetField("cmbInterpolationMode",flags).GetValue(main);
  int old=picker.SelectedIndex;
  Exception failure=null;bool inspected=false;
  type.GetField("restoringFileEditor",flags).SetValue(main,true);
  try{picker.SelectedIndex=2;}finally{type.GetField("restoringFileEditor",flags).SetValue(main,false);}
  try {
   using(var timer=new Timer{Interval=150}){
    timer.Tick+=delegate{
     Form dialog=null;
     foreach(Form candidate in Application.OpenForms)if(candidate.Name=="PROCESSING_QUICK_DIALOG"){dialog=candidate;break;}
     if(dialog==null)return;
     timer.Stop();
     try{
      var scene=(NumericUpDown)dialog.Controls.Find("ECHO_SCENE_THRESHOLD",true)[0];
      var motion=(ComboBox)dialog.Controls.Find("ECHO_BIDIRECTIONAL",true)[0];
      var grain=(CheckBox)dialog.Controls.Find("ECHO_GRAIN_AWARE",true)[0];
      if(!dialog.Text.Contains("OccFGv3")||dialog.Controls.Find("ECHO_SYNTH_SCALE",true).Any(c=>c.Visible)||
         !scene.Visible||!motion.Visible||!grain.Visible||motion.Bottom>grain.Top||grain.Bottom>grain.Parent.ClientSize.Height)
       throw new Exception("OccFGv3 quick scope or layout incorrect");
      inspected=true;
     }catch(Exception ex){failure=ex;}
     finally{dialog.DialogResult=DialogResult.Cancel;dialog.Close();}
    };
    timer.Start();type.GetMethod("ShowProcessingQuickSettings",flags).Invoke(main,new object[]{false});
   }
  }finally{
   type.GetField("restoringFileEditor",flags).SetValue(main,true);
   try{picker.SelectedIndex=old;}finally{type.GetField("restoringFileEditor",flags).SetValue(main,false);}
  }
  if(failure!=null||!inspected)throw new Exception("OccFGv3 quick settings regression",failure);
  lines.Add("PASS OccFGv3 actual shortcut, shared motion controls and fixed synthesis scale");
 }
 private static void CheckMvuQuick(Form main,Type type,BindingFlags flags,List<string> lines) {
  var picker=(ComboBox)type.GetField("cmbInterpolationMode",flags).GetValue(main);
  int old=picker.SelectedIndex;Exception failure=null;bool inspected=false;
  type.GetField("restoringFileEditor",flags).SetValue(main,true);
  try{picker.SelectedIndex=1;}finally{type.GetField("restoringFileEditor",flags).SetValue(main,false);}
  try {
   using(var timer=new Timer{Interval=150}){
    timer.Tick+=delegate{
     Form dialog=null;
     foreach(Form candidate in Application.OpenForms)if(candidate.Name=="MVU_ADVANCED_DIALOG"){dialog=candidate;break;}
     if(dialog==null)return;
     timer.Stop();
     try{
      var tabs=dialog.Controls.OfType<TabControl>().Single();
      if(tabs.TabPages.Count!=6||!dialog.Text.Contains("MVUtensils"))throw new Exception("MVUtensils quick scope");
      foreach(string key in new[]{"INTERPOLATE","METHOD","DENOISE_RADIUS","STABILIZE","BLUR","DIAGNOSTIC"}){
       if(dialog.Controls.Find("MVU_"+key,true).Length!=1)throw new Exception("Missing MVUtensils control "+key);
      }
      foreach(TabPage page in tabs.TabPages){
       tabs.SelectedTab=page;Application.DoEvents();
       if(!page.AutoScroll||page.Controls.Cast<Control>().Any(c=>c.Right>page.ClientSize.Width||c.Bottom>Math.Max(page.ClientSize.Height,page.AutoScrollMinSize.Height)))throw new Exception("MVUtensils page layout "+page.Name);
      }
      inspected=true;Capture(dialog,"DARK_MVU_diagnostics");
     }catch(Exception ex){failure=ex;}
     finally{dialog.DialogResult=DialogResult.Cancel;dialog.Close();}
    };
    timer.Start();type.GetMethod("ShowProcessingQuickSettings",flags).Invoke(main,new object[]{false});
   }
  }finally{
   type.GetField("restoringFileEditor",flags).SetValue(main,true);
   try{picker.SelectedIndex=old;}finally{type.GetField("restoringFileEditor",flags).SetValue(main,false);}
  }
  if(failure!=null||!inspected)throw new Exception("MVUtensils quick settings regression",failure);
  lines.Add("PASS MVUtensils actual shortcut, independent 6-page modal and scroll extent");
 }
 private static void CheckRifeQuick(Form main,Type type,BindingFlags flags,List<string> lines) {
  var picker=(ComboBox)type.GetField("cmbInterpolationMode",flags).GetValue(main);
  int old=picker.SelectedIndex;
  Exception failure=null;bool inspected=false;
  type.GetField("restoringFileEditor",flags).SetValue(main,true);
  try{picker.SelectedIndex=4;}finally{type.GetField("restoringFileEditor",flags).SetValue(main,false);}
  try {
   using(var timer=new Timer{Interval=150}){
    timer.Tick+=delegate{
     Form dialog=null;
     foreach(Form candidate in Application.OpenForms)if(candidate.Name=="PROCESSING_QUICK_DIALOG"){dialog=candidate;break;}
     if(dialog==null)return;
     timer.Stop();
     try{
      if(!dialog.Text.Contains("RIFE")||dialog.Controls.Find("RIFE_QUICK_INFO",true).Length!=1||
       ((ComboBox)dialog.Controls.Find("RIFE_MODEL",true)[0]).Items.Count!=9||
       dialog.Controls.Find("RIFE_RUNTIME_INSTALL",true).Length!=1||
       dialog.Controls.Find("RIFE_RUNTIME_OFFLINE",true).Length!=1||
       dialog.Controls.Find("RIFE_RUNTIME_VERIFY",true).Length!=1||
       dialog.Controls.Find("RIFE_RUNTIME_PROGRESS",true).Length!=1||
       ((Button)dialog.Controls.Find("RIFE_RUNTIME_STOP",true)[0]).Enabled||
       ((Button)dialog.Controls.Find("PROCESSING_QUICK_DEFAULTS",false)[0]).Enabled)
       throw new Exception("RIFE quick scope or fixed settings incorrect");
      inspected=true;
      ((Button)dialog.Controls.Find("PROCESSING_QUICK_OK",false)[0]).PerformClick();
      if(dialog.DialogResult!=DialogResult.OK)throw new Exception("RIFE quick settings failed to close");
     }catch(Exception ex){failure=ex;}
     finally{if(dialog.DialogResult!=DialogResult.OK){dialog.DialogResult=DialogResult.Cancel;dialog.Close();}}
    };
    timer.Start();type.GetMethod("ShowProcessingQuickSettings",flags).Invoke(main,new object[]{false});
   }
  }finally{
   type.GetField("restoringFileEditor",flags).SetValue(main,true);
   try{picker.SelectedIndex=old;}finally{type.GetField("restoringFileEditor",flags).SetValue(main,false);}
  }
  if(failure!=null||!inspected)throw new Exception("RIFE quick settings regression",failure);
  lines.Add("PASS RIFE actual shortcut and fixed TensorRT scope");
 }
 private static void PreviewMouse(Control control,int message,int x,int y) {
  EncoderComboMessage(control.Handle,message,new IntPtr(message==0x0202?0:1),new IntPtr((y<<16)|(x&0xffff)));
 }
 private static void CheckPreviewSeek(Form owner,Assembly app,List<string> lines) {
  var flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
  var seekType=app.GetType("FilmGrainStudioPreview.NativeSeekStrip",true);
  var trackType=app.GetType("FilmGrainStudioPreview.ThemeTrackBar",true);
  using(var dialog=new Form{ClientSize=new Size(360,120),ShowInTaskbar=false}) {
   var seek=(Control)Activator.CreateInstance(seekType,true);
   seek.SetBounds(10,10,320,30);seekType.GetField("Duration",flags).SetValue(seek,100.0);
   var position=seekType.GetProperty("Position",flags);
   int commits=0;EventHandler committed=delegate{commits++;};
   seekType.GetEvent("SeekCommitted",flags).GetAddMethod(true).Invoke(seek,new object[]{committed});
   var frames=(TrackBar)Activator.CreateInstance(trackType,true);
   frames.SetBounds(10,55,320,35);frames.AutoSize=false;frames.TickStyle=TickStyle.None;frames.Maximum=100;
   trackType.GetProperty("JumpToClick",flags).SetValue(frames,true,null);
   dialog.Controls.Add(seek);dialog.Controls.Add(frames);dialog.Show(owner);dialog.Refresh();Application.DoEvents();
   foreach(bool dark in new[]{false,true}) {
    seekType.GetProperty("DarkTheme").SetValue(seek,dark,null);
    trackType.GetProperty("DarkTheme").SetValue(frames,dark,null);
    position.SetValue(seek,0.0,null);frames.Value=0;int before=commits;
    PreviewMouse(seek,0x0201,240,15);PreviewMouse(seek,0x0202,240,15);
    if(Math.Abs((double)position.GetValue(seek,null)-75)>3||commits!=before+1||seek.Capture)throw new Exception("Time strip single click did not jump and commit once");
    PreviewMouse(seek,0x0201,80,15);PreviewMouse(seek,0x0200,400,15);PreviewMouse(seek,0x0202,400,15);
    if((double)position.GetValue(seek,null)!=100||commits!=before+2||seek.Capture)throw new Exception("Time strip drag failed to clamp or commit");
    PreviewMouse(seek,0x0201,0,15);PreviewMouse(seek,0x0202,0,15);
    if((double)position.GetValue(seek,null)!=0||commits!=before+3)throw new Exception("Time strip start endpoint failed");
    // Long source: a 23.976fps single-frame interval must not disappear into a coarse slider unit.
    seekType.GetField("Duration",flags).SetValue(seek,7200.0);
    var interval=(double)seekType.GetMethod("FrameInterval",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{"24000/1001"});
    if(Math.Abs(interval-1001.0/24000)>1e-12)throw new Exception("Source FPS interval was rounded");
    seekType.GetField("FrameStep",flags).SetValue(seek,interval);
    position.SetValue(seek,3600.123456,null);
    if(!seek.Focused)throw new Exception("Time strip did not acquire focus on single click");
    int keyboardBefore=commits;
    EncoderComboMessage(seek.Handle,0x0100,new IntPtr((int)Keys.Right),IntPtr.Zero);
    if(Math.Abs((double)position.GetValue(seek,null)-3600.123456-interval)>1e-9||commits!=keyboardBefore+1)throw new Exception("Right did not step exactly one source frame interval");
    EncoderComboMessage(seek.Handle,0x0100,new IntPtr((int)Keys.Left),IntPtr.Zero);
    if(Math.Abs((double)position.GetValue(seek,null)-3600.123456)>1e-9||commits!=keyboardBefore+2)throw new Exception("Left did not reverse the frame step");
    var fmt=seekType.GetMethod("FormatPreciseTime",BindingFlags.Static|BindingFlags.NonPublic);
    var parse=seekType.GetMethod("TryParseTime",BindingFlags.Static|BindingFlags.NonPublic);
    object[] parsed={fmt.Invoke(null,new object[]{3600.123456+interval}),0.0};
    if(!(bool)parse.Invoke(null,parsed)||Math.Abs((double)parsed[1]-3600.123456-interval)>0.000001)throw new Exception("Fractional preview time was lost through the text field");
    position.SetValue(seek,0.0,null);keyboardBefore=commits;
    EncoderComboMessage(seek.Handle,0x0100,new IntPtr((int)Keys.Left),IntPtr.Zero);
    if((double)position.GetValue(seek,null)!=0||commits!=keyboardBefore)throw new Exception("Frame step crossed the start endpoint");
    seekType.GetField("Duration",flags).SetValue(seek,100.0);
    int changes=0;EventHandler changed=delegate{changes++;};frames.ValueChanged+=changed;
    try {
     PreviewMouse(frames,0x0201,240,15);PreviewMouse(frames,0x0202,240,15);
     if(Math.Abs(frames.Value-75)>5||changes!=1||frames.Capture)throw new Exception("Frame track single click did not jump once");
     PreviewMouse(frames,0x0201,80,15);PreviewMouse(frames,0x0200,400,15);PreviewMouse(frames,0x0202,400,15);
     if(frames.Value!=100||frames.Capture)throw new Exception("Frame track rail drag failed to clamp");
     PreviewMouse(frames,0x0201,0,15);PreviewMouse(frames,0x0202,0,15);
     if(frames.Value!=0)throw new Exception("Frame track start endpoint failed");
     if(!frames.Focused)throw new Exception("Frame track did not acquire keyboard focus");
     EncoderComboMessage(frames.Handle,0x0100,new IntPtr((int)Keys.Right),IntPtr.Zero);
     if(frames.Value!=1)throw new Exception("Frame track Right must select the next cached frame");
     EncoderComboMessage(frames.Handle,0x0100,new IntPtr((int)Keys.Left),IntPtr.Zero);
     if(frames.Value!=0)throw new Exception("Frame track Left must select the preceding cached frame");
    }finally{frames.ValueChanged-=changed;}
   }
   dialog.Close();
  }
  lines.Add("PASS preview single-click seek, rail drag, focused frame arrows, long fractional timeline, endpoints, light/dark");
 }
 private static void CheckWorkshopSeek(Form owner,Assembly app,List<string> lines) {
  var flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
  var stat=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
  var type=app.GetType("FilmGrainStudioPreview.NativeGrainWorkshopForm",true);
  var core=app.GetType("FilmGrainStudioPreview.WorkshopCore",true);
  var mediaType=app.GetType("FilmGrainStudioPreview.MediaProbeInfo",true);
  string root=Path.Combine(Path.GetTempPath(),"FGS Workshop seek audit "+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
  try {
   string target=Path.Combine(root,"audit.mp4"),tbl=Path.Combine(root,"audit.tbl");
   File.WriteAllText(target,"fixture");
   File.WriteAllText(tbl,"filmgrn1\nE 0 1200000000 1 100 1\np 0 6 0 8 0 1 0 0 0 0 0 0\nsY 2 0 12 255 24\nsCb 0\nsCr 0\ncY\ncCb 0\ncCr 0\n");
   object model=core.GetMethod("ReadCancellable",stat).Invoke(null,new object[]{tbl,System.Threading.CancellationToken.None});
   object sourceMedia=Activator.CreateInstance(mediaType,true),targetMedia=Activator.CreateInstance(mediaType,true);
   mediaType.GetField("AvgFrameRate",flags).SetValue(sourceMedia,"25/1");
   mediaType.GetField("AvgFrameRate",flags).SetValue(targetMedia,"60/1");
   mediaType.GetField("Duration",flags).SetValue(targetMedia,"120");
   using(var dialog=(Form)Activator.CreateInstance(type,flags,null,new object[]{root,"ffmpeg-placeholder","",""+target,"en-US"},null))
   using(var gate=new System.Threading.ManualResetEvent(false)) {
    dialog.Show(owner);dialog.Refresh();Application.DoEvents();
    type.GetMethod("SetModel",flags).Invoke(dialog,new object[]{model,sourceMedia,tbl});
    type.GetMethod("SetTargetDuration",flags).Invoke(dialog,new object[]{targetMedia});
    type.GetMethod("UpdateState",flags).Invoke(dialog,null);
    var timeline=(Control)type.GetField("targetTimeline",flags).GetValue(dialog);
    var coverage=(Control)type.GetField("coverage",flags).GetValue(dialog);
    var strength=(Control)type.GetField("strength",flags).GetValue(dialog);
    var delay=(Timer)type.GetField("previewDelay",flags).GetValue(dialog);
    var pos=timeline.GetType().GetProperty("Position",flags);
    var modelPos=coverage.GetType().GetField("position",flags);
    var busy=type.GetField("busy",flags);var pending=type.GetField("previewPending",flags);
    var clean=(PictureBox)type.GetField("clean",flags).GetValue(dialog);
    var grain=(PictureBox)type.GetField("grain",flags).GetValue(dialog);
    var alternate=grain.GetType().GetField("Alternate",flags);
    var replace=type.GetMethod("ReplacePictures",flags);
    Func<Color,byte[]> picture=delegate(Color color){
     using(var bitmap=new Bitmap(32,32))using(var stream=new MemoryStream()){
      using(var g=Graphics.FromImage(bitmap))g.Clear(color);
      bitmap.Save(stream,ImageFormat.Bmp);return stream.ToArray();
     }
    };
    replace.Invoke(dialog,new object[]{picture(Color.Red),picture(Color.Blue)});
    Image oldClean=clean.Image,oldGrain=grain.Image;
    Action retained=delegate{
     if(!Object.ReferenceEquals(clean.Image,oldClean)||!Object.ReferenceEquals(grain.Image,oldGrain)||
        !Object.ReferenceEquals(alternate.GetValue(grain),oldClean)||((Bitmap)oldClean).GetPixel(16,16).ToArgb()!=Color.Red.ToArgb()||
        ((Bitmap)oldGrain).GetPixel(16,16).ToArgb()!=Color.Blue.ToArgb())
      throw new Exception("Workshop lost the previous picture pair before a complete replacement");
    };
    // Exercise the real Render entrance with an invalid model position: it
    // must report the error without clearing the last valid pictures.
    var tick=(Control)type.GetField("tick",flags).GetValue(dialog);
    string selectedTick=tick.Text;tick.Text="9999";
    type.GetMethod("Render",flags).Invoke(dialog,null);
    retained();if((bool)busy.GetValue(dialog))throw new Exception("Invalid Workshop preview unexpectedly started");
    tick.Text=selectedTick;
    Func<System.Threading.CancellationToken,Action<string>,Action> worker=delegate(System.Threading.CancellationToken token,Action<string> log){
     if(!gate.WaitOne(5000))throw new Exception("Workshop audit worker timeout");
     token.ThrowIfCancellationRequested();return delegate{};
    };
    Action finish=delegate{
     gate.Set();var watch=System.Diagnostics.Stopwatch.StartNew();
     while((bool)busy.GetValue(dialog)&&watch.ElapsedMilliseconds<6000){Application.DoEvents();System.Threading.Thread.Sleep(5);}
     if((bool)busy.GetValue(dialog))throw new Exception("Workshop audit worker did not finish");
    };
    try {
     PreviewMouse(timeline,0x0201,timeline.Width/2,timeline.Height/2);PreviewMouse(timeline,0x0202,timeline.Width/2,timeline.Height/2);
     if(!timeline.Focused||!delay.Enabled)throw new Exception("Workshop target click did not seek and focus");
     type.GetMethod("Job",flags).Invoke(dialog,new object[]{"Preview audit",worker,null,false,true});
     if(!timeline.Focused||!timeline.Enabled||!coverage.Enabled||strength.Enabled)throw new Exception("Workshop preview disabled a seek strip or enabled non-seek controls");
     dialog.Refresh();retained();
     double before=(double)pos.GetValue(timeline,null);
     for(int n=0;n<3;n++)EncoderComboMessage(timeline.Handle,0x0100,new IntPtr((int)Keys.Right),IntPtr.Zero);
     if(Math.Abs((double)pos.GetValue(timeline,null)-before-3.0/60)>0.000001||!(bool)pending.GetValue(dialog)||!timeline.Focused)throw new Exception("Workshop busy target frame step lost focus, precision or pending preview");
     PreviewMouse(coverage,0x0201,coverage.Width/2,coverage.Height/2);PreviewMouse(coverage,0x0202,coverage.Width/2,coverage.Height/2);
     if(!coverage.Focused)throw new Exception("Workshop model coverage click did not focus");
     ulong modelBefore=(ulong)modelPos.GetValue(coverage);
     EncoderComboMessage(coverage.Handle,0x0100,new IntPtr((int)Keys.Left),IntPtr.Zero);
     if((ulong)modelPos.GetValue(coverage)!=modelBefore-400000||!coverage.Focused||!(bool)pending.GetValue(dialog))throw new Exception("Workshop model frame step lost source FPS or focus");
     finish();retained();
     if(!delay.Enabled||!coverage.Focused||(bool)pending.GetValue(dialog))throw new Exception("Workshop latest seek was not scheduled once after render");
     delay.Stop();gate.Reset();
     type.GetMethod("Job",flags).Invoke(dialog,new object[]{"Cancel preview audit",worker,null,false,true});
     EncoderComboMessage(coverage.Handle,0x0100,new IntPtr((int)Keys.Right),IntPtr.Zero);
     if(!(bool)pending.GetValue(dialog))throw new Exception("Workshop cancel fixture not pending");
     type.GetMethod("RequestCancel",flags).Invoke(dialog,null);
     if((bool)pending.GetValue(dialog)||timeline.Enabled||coverage.Enabled)throw new Exception("Workshop cancel retained pending seek");
     finish();retained();if(delay.Enabled)throw new Exception("Workshop cancelled preview restarted");
     // If only one BMP is valid, neither pane nor wipe reference may change.
     bool decodeFailed=false;
     try{replace.Invoke(dialog,new object[]{picture(Color.Green),new byte[]{0,1,2}});}
     catch(TargetInvocationException){decodeFailed=true;}
     if(!decodeFailed)throw new Exception("Workshop invalid BMP was not rejected");
     retained();
     replace.Invoke(dialog,new object[]{picture(Color.Green),picture(Color.Yellow)});
     if(Object.ReferenceEquals(clean.Image,oldClean)||Object.ReferenceEquals(grain.Image,oldGrain)||
        !Object.ReferenceEquals(alternate.GetValue(grain),clean.Image)||
        ((Bitmap)clean.Image).GetPixel(16,16).ToArgb()!=Color.Green.ToArgb()||
        ((Bitmap)grain.Image).GetPixel(16,16).ToArgb()!=Color.Yellow.ToArgb())
      throw new Exception("Workshop replacement did not switch both pictures and wipe reference together");
     gate.Reset();type.GetMethod("Job",flags).Invoke(dialog,new object[]{"Non-preview audit",worker,null,false,false});
     if(timeline.Enabled||coverage.Enabled)throw new Exception("Workshop non-preview job allowed seek");
     finish();
    }finally{if((bool)busy.GetValue(dialog))finish();delay.Stop();dialog.Close();}
   }
  }finally{Directory.Delete(root,true);}
  lines.Add("PASS Workshop target/model click focus, frame arrows during busy preview, coalesced latest seek, cancel and non-preview locking");
  lines.Add("PASS Workshop picture pair retained during seek/render/cancel and invalid decode; complete replacement and wipe reference");
 }
 private static void CheckHdrSdrPreviewWithoutBorder(Assembly app,List<string> lines) {
  var flags=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
  var inst=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
  var main=app.GetType("FilmGrainStudioPreview.MainForm",true);
  var mediaType=app.GetType("FilmGrainStudioPreview.MediaProbeInfo",true);
  var core=app.GetType("FilmGrainStudioPreview.SharedHdrPreprocessCore",true);
  var choose=main.GetMethod("UseHdrSdrPreviewPicture",flags);
  var build=core.GetMethod("BuildTunedToSdr",flags);
  var apply=main.GetMethod("ApplyHdrSdrBorderPreview",flags);
  var add=main.GetMethod("AddPicturePreviewArguments",flags);
  foreach(string transfer in new[]{"smpte2084","arib-std-b67","bt709"}) {
   var media=Activator.CreateInstance(mediaType,true);
   foreach(var kv in new Dictionary<string,object>{{"ColorTransfer",transfer},{"ColorPrimaries","bt2020"},{"ColorSpace","bt2020nc"},{"ColorRange","tv"},{"Width",1280},{"Height",720},{"PixelFormat","yuv420p10le"},{"FieldOrder","progressive"}})
    mediaType.GetField(kv.Key,inst).SetValue(media,kv.Value);
   bool hdr=transfer!="bt709";
   Func<bool,bool,bool,bool,bool,bool,bool> route=delegate(bool preserve,bool selected,bool rendered,bool supported,bool normalized,bool plate){
    return (bool)choose.Invoke(null,new object[]{media,preserve,selected,rendered,supported,normalized,plate});
   };
   if(route(false,false,false,false,false,false)!=hdr||route(true,false,false,false,false,false)||
      route(false,true,true,true,false,false)!=hdr||route(false,true,false,true,false,false)||
      route(false,true,true,false,false,false)||route(false,true,false,false,true,false)!=hdr||
      route(false,true,false,false,false,true)!=hdr)
    throw new Exception("HDR-to-SDR advanced preview admission changed: "+transfer);
   if(!hdr)continue;
   foreach(string algorithm in new[]{"hable","spline"}) foreach(bool interlaced in new[]{false,true}) {
    mediaType.GetField("FieldOrder",inst).SetValue(media,interlaced?"tt":"progressive");
    mediaType.GetField("ColorRange",inst).SetValue(media,interlaced?"pc":"tv");
    string deint=interlaced?"bwdif=mode=send_frame:parity=tff:deint=all,":"";
    // Build the real production filter, then apply the existing initial/seek
    // wrapper with NO Expand plan or border texture, without probing a GPU.
    var production=(IList<string>)build.Invoke(null,new object[]{"sample.mkv","-",media,algorithm,false,deint,""});
    var initial=new List<string>{"-i","sample.mkv","-vf","scale=1280:720","-f","rawvideo","frame.yuv"};
    object[] arguments={initial,production,1280,720,null};
    string filter=(string)apply.Invoke(null,arguments);string device=(string)arguments[4];
    var seek=new List<string>();
    add.Invoke(null,new object[]{seek,filter,device});
    if(initial[initial.IndexOf("-vf")+1]!=filter||!filter.Contains("setparams=range=tv:color_primaries=bt709:color_trc=bt709:colorspace=bt709")||
       !filter.EndsWith("format=yuv420p10le")||filter.Contains("bwdif=mode=send_frame:parity=tff:deint=all,")!=interlaced||seek.IndexOf("--picture-filter")<0||
       seek[seek.IndexOf("--picture-filter")+1]!=filter||seek.Contains("--film-border")||seek.Contains("--source-color"))
     throw new Exception("HDR-to-SDR borderless first/seek frame signal mismatch: "+algorithm);
    if(algorithm=="spline"&&(!filter.Contains("libplacebo=tonemapping=spline")||!device.StartsWith("vulkan=vk:")||
       !seek.Contains("--picture-device")||seek[seek.IndexOf("--picture-device")+1]!=device))
     throw new Exception("HDR-to-SDR borderless spline lost Vulkan tone mapper");
    if(algorithm=="hable"&&(!filter.Contains("tonemap=tonemap=hable")||device.Length!=0))
     throw new Exception("HDR-to-SDR borderless CPU tone map changed");
   }
  }
  lines.Add("PASS HDR-to-SDR advanced preview without border/LUT/plate; existing border restrictions; PQ/HLG first/seek SDR filter and spline Vulkan arguments");
 }
 private static void CheckGrainTableCoverage(Assembly app,List<string> lines) {
  var type=app.GetType("FilmGrainStudioPreview.GrainTableCoverage",true);
  var stat=BindingFlags.Static|BindingFlags.NonPublic;var inst=BindingFlags.Instance|BindingFlags.NonPublic;
  var read=type.GetMethod("Read",stat);var choose=type.GetMethod("Choose",inst);var limit=type.GetMethod("Limit",inst);
  string root=Path.Combine(Path.GetTempPath(),"FGS table audit & ( ) 中文 "+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
  try {
   string full=Path.Combine(root,"sample_Full_S100.tbl"),loop=Path.Combine(root,"sample_Loop_S65.tbl"),unlimited=Path.Combine(root,"sample_Model.tbl");
   File.WriteAllText(full,"filmgrn1\nE 0 600000000 0 0 0\n");
   File.WriteAllText(loop,"filmgrn1\nE 0 1800000000 0 0 0\n");
   File.WriteAllText(unlimited,"filmgrn1\nE 0 9223372036854775807 0 0 0\n");
   var f=read.Invoke(null,new object[]{full});var l=read.Invoke(null,new object[]{loop});var u=read.Invoke(null,new object[]{unlimited});
   if(f==null||l==null||u==null||(string)type.GetField("Kind",inst).GetValue(f)!="FULL"||
       (string)type.GetField("Kind",inst).GetValue(l)!="LOOP"||
       !(bool)type.GetProperty("Unlimited",inst).GetValue(u,null))throw new Exception("Grain table coverage classification");
   if((double)limit.Invoke(f,new object[]{3600.0})!=60.0||(double)limit.Invoke(l,new object[]{30.0})!=30.0)
       throw new Exception("Grain table finite limits");
   for(int i=0;i<=100;i++){
    double t=(double)choose.Invoke(f,new object[]{3600.0,i/100.0});
    if(t<0||t>=60)throw new Exception("Random table preview exceeds coverage");
   }
   var core=app.GetType("FilmGrainStudioPreview.Av1GrainTableSelectionCore",true);
   string[] paths={Path.Combine(root,"_AV1_Grain_Tables","2160p","z.tbl"),Path.Combine(root,"_AV1_Grain_Tables","Workshop","a.tbl"),Path.Combine(root,"_AV1_Grain_Tables","1080p","b.tbl")};
   var sorted=(List<string>)core.GetMethod("GetFilteredAv1GrainTables",stat).Invoke(null,new object[]{paths,3840,2160,true});
   if(sorted[0]!=paths[1]||sorted[1]!=paths[2])throw new Exception("Workshop and alphabetical table order");
  }finally{Directory.Delete(root,true);}
  lines.Add("PASS grain table finite Full/Loop, unlimited endpoint, bounded random seek and Workshop order");
 }
 private static void CheckEchoQuick(Form main,Type type,BindingFlags flags,List<string> lines) {
  Exception failure=null;bool inspected=false;
  using(var timer=new Timer{Interval=150}){
   timer.Tick+=delegate{
    Form dialog=null;
    foreach(Form candidate in Application.OpenForms)if(candidate.Name=="PROCESSING_QUICK_DIALOG"){dialog=candidate;break;}
    if(dialog==null)return;
    timer.Stop();
    try{
     var scene=(NumericUpDown)dialog.Controls.Find("ECHO_SCENE_THRESHOLD",true)[0];
     var scale=(ComboBox)dialog.Controls.Find("ECHO_SYNTH_SCALE",true)[0];
     var motion=(ComboBox)dialog.Controls.Find("ECHO_BIDIRECTIONAL",true)[0];
     var grain=(CheckBox)dialog.Controls.Find("ECHO_GRAIN_AWARE",true)[0];
     if(!scene.Visible||!scale.Visible||scene.Value!=10||scale.SelectedIndex!=0||scale.Items.Count!=2||!motion.Visible||!grain.Visible||motion.SelectedIndex!=0||motion.Items.Count!=2||grain.Checked)throw new Exception("EchoFG defaults or layout");
     if(motion.Bottom>grain.Top||grain.Bottom>grain.Parent.ClientSize.Height)throw new Exception("EchoFG motion controls clipped");
     motion.SelectedIndex=1;grain.Checked=true;
     ((Button)dialog.Controls.Find("PROCESSING_QUICK_DEFAULTS",false)[0]).PerformClick();
     if(motion.SelectedIndex!=0||grain.Checked)throw new Exception("EchoFG motion reset failed");
     scene.Value=12.5m;scale.SelectedIndex=1;motion.SelectedIndex=1;grain.Checked=true;inspected=true;
     ((Button)dialog.Controls.Find("PROCESSING_QUICK_OK",false)[0]).PerformClick();
     if(dialog.DialogResult!=DialogResult.OK)throw new Exception("EchoFG save failed");
    }catch(Exception ex){failure=ex;}
    finally{if(dialog.DialogResult!=DialogResult.OK){dialog.DialogResult=DialogResult.Cancel;dialog.Close();}}
   };
   timer.Start();
   type.GetMethod("ShowAdvancedSettingsDialog",flags,null,new[]{typeof(int),typeof(string)},null).Invoke(main,new object[]{3,"ECHOFG"});
  }
  if(failure!=null||!inspected)throw new Exception("EchoFG quick settings regression",failure);
  object cfg=type.GetField("config",flags).GetValue(main);
  var get=cfg.GetType().GetMethod("Get",flags);
  if(decimal.Parse((string)get.Invoke(cfg,new object[]{"ECHO_SCENE_THRESHOLD"}),System.Globalization.CultureInfo.InvariantCulture)!=12.5m||(string)get.Invoke(cfg,new object[]{"ECHO_SYNTH_SCALE"})!="4"||(string)get.Invoke(cfg,new object[]{"SVP_PRESET"})!="SMOOTH"||(string)get.Invoke(cfg,new object[]{"ECHO_GRAIN_AWARE"})!="true"||(string)get.Invoke(cfg,new object[]{"ECHO_BIDIRECTIONAL"})!="true")throw new Exception("EchoFG persistence or SVP isolation failed");
  var save=cfg.GetType().GetMethod("SaveValue",flags);
  save.Invoke(cfg,new object[]{"ECHO_SCENE_THRESHOLD","10"});save.Invoke(cfg,new object[]{"ECHO_SYNTH_SCALE","2"});save.Invoke(cfg,new object[]{"ECHO_GRAIN_AWARE","false"});save.Invoke(cfg,new object[]{"ECHO_BIDIRECTIONAL","false"});
  lines.Add("PASS EchoFG quick settings and independent persistence");
 }
 private static void CheckSvtEncoderQuick(Form main,Type type,BindingFlags flags,List<string> lines) {
  object cfg=type.GetField("config",flags).GetValue(main);
  var get=cfg.GetType().GetMethod("Get",flags);
  var save=cfg.GetType().GetMethod("SaveValue",flags);
  var codec=(ComboBox)type.GetField("cmbCodec",flags).GetValue(main);
  int oldCodec=codec.SelectedIndex;
  string oldCpu=(string)get.Invoke(cfg,new object[]{"CPU_CODEC"});
  Exception failure=null;bool inspected=false;
  try{
   codec.SelectedIndex=1;
   save.Invoke(cfg,new object[]{"CPU_CODEC","SVT"});
   codec.SelectedIndex=2;
   type.GetMethod("UpdateFilmBorderButton",flags).Invoke(main,null);
   var border=(Control)type.GetField("btnFilmBorder",flags).GetValue(main);
   if(border.Enabled||!border.Text.Contains("SVT-AV1"))throw new Exception("SVT-AV1 border availability label");
   using(var timer=new Timer{Interval=150}){
    timer.Tick+=delegate{
     Form dialog=null;
     foreach(Form candidate in Application.OpenForms)if(candidate.Name=="ENCODER_QUICK_DIALOG"){dialog=candidate;break;}
     if(dialog==null)return;
     timer.Stop();
     try{
      var surface=dialog.Controls.Find("AV1_CPU_OPTIONS",true).Single();
      var combos=surface.Controls.OfType<ComboBox>().ToArray();
      if(combos.Length!=11||combos.Single(c=>c.Name=="CPU_SVT_TUNE").Width!=260)throw new Exception("Expected wide SVT quick editor");
      foreach(var combo in combos){
       int native=EncoderComboMessage(combo.Handle,0x015f,IntPtr.Zero,IntPtr.Zero).ToInt32();
       if(combo.DropDownWidth!=combo.Width||native!=combo.Width)throw new Exception("SVT quick dropdown must match field width: "+combo.Name);
      }
      inspected=true;
     }catch(Exception ex){failure=ex;}
     finally{dialog.DialogResult=DialogResult.Cancel;dialog.Close();}
    };
    timer.Start();
    type.GetMethod("ShowEncoderQuickSettings",flags).Invoke(main,null);
   }
   if(failure!=null||!inspected)throw new Exception("SVT quick editor dropdown regression",failure);
   lines.Add("PASS all 11 SVT quick editor dropdowns: native and managed widths equal their fields, including encoder tune");
  }finally{
   save.Invoke(cfg,new object[]{"CPU_CODEC",oldCpu});
   codec.SelectedIndex=oldCodec;
  }
 }
 private static void CheckSvpQuick(Form main,Type type,BindingFlags flags,List<string> lines) {
  Exception failure=null;bool inspected=false;
  using(var timer=new Timer{Interval=150}) {
   timer.Tick+=delegate {
    Form dialog=null;
    foreach(Form candidate in Application.OpenForms)if(candidate.Name=="PROCESSING_QUICK_DIALOG"){dialog=candidate;break;}
    if(dialog==null)return;
    timer.Stop();
    try {
     var choices=dialog.Controls.Find("SVP_PRESET",true);
     if(choices.Length!=1)throw new Exception("Quick OpenSVPFlow overall preset missing");
     var preset=(ComboBox)choices[0];
     if(preset.Items.Count!=2||!preset.Visible||preset.TabIndex!=1)throw new Exception("Quick OpenSVPFlow preset layout differs");
     preset.SelectedIndex=1;
     if(!preset.AccessibleDescription.Contains("mode:3"))throw new Exception("Quick OpenSVPFlow scene description differs");
     inspected=true;
     var ok=(Button)dialog.Controls.Find("PROCESSING_QUICK_OK",false)[0];
     ok.PerformClick();
     if(dialog.DialogResult!=DialogResult.OK)throw new Exception("Quick OpenSVPFlow preset was not saved");
    }catch(Exception ex){failure=ex;}
    finally{if(dialog.DialogResult!=DialogResult.OK){dialog.DialogResult=DialogResult.Cancel;dialog.Close();}}
   };
   timer.Start();
   type.GetMethod("ShowAdvancedSettingsDialog",flags,null,new[]{typeof(int),typeof(string)},null).Invoke(main,new object[]{3,"SVP"});
  }
  if(failure!=null)throw new Exception("OpenSVPFlow quick settings regression",failure);
  if(!inspected)throw new Exception("OpenSVPFlow quick settings were not inspected");
  object config=type.GetField("config",flags).GetValue(main);
  Type configType=config.GetType();
  if((string)configType.GetMethod("Get",flags).Invoke(config,new object[]{"SVP_PRESET"})!="BALANCED")
   throw new Exception("Saved quick preset did not persist across reload");
  configType.GetMethod("SaveValue",flags).Invoke(config,new object[]{"SVP_PRESET","SMOOTH"});
  lines.Add("PASS OpenSVPFlow overall preset in advanced and quick settings, including save and reload");
 }
 private static void CheckAdvanced(Form main,Type type,BindingFlags flags,List<string> lines,bool spatial,bool temporal,string captureTag) {
  Exception failure=null;bool inspected=false;
  using(var timer=new Timer()) {
   timer.Interval=150;
   timer.Tick+=delegate {
    Form dialog=null;
    foreach(Form candidate in Application.OpenForms)if(candidate!=main&&candidate.Controls.Count>0){
     foreach(Control control in candidate.Controls)if(control is TabControl){dialog=candidate;break;}
     if(dialog!=null)break;
    }
    if(dialog==null)return;
    timer.Stop();
    try {
     TabControl tabs=null;foreach(Control control in dialog.Controls)if(control is TabControl)tabs=(TabControl)control;
     if(tabs==null)throw new Exception("Advanced tabs missing");
     if(captureTag=="DARK") {
      // The actual advanced dialog and all pages are born with dark first-paint
      // seeds. A live light transition must nevertheless restore the light palette.
      var themeMode=type.GetField("selectedThemeMode",flags);
      var themeApply=type.GetMethod("ApplySelectedTheme",flags,null,Type.EmptyTypes,null);
      foreach(string mode in new[]{"DARK","LIGHT","DARK"}){
       themeMode.SetValue(main,mode);themeApply.Invoke(main,null);
       bool expected=mode=="DARK";
       if((dialog.BackColor.GetBrightness()<0.35f)!=expected)throw new Exception("Advanced dialog seeded background did not restore");
       foreach(TabPage page in tabs.TabPages)
        if((page.BackColor.GetBrightness()<0.35f)!=expected || (page.ForeColor.GetBrightness()>0.6f)!=expected)throw new Exception("Advanced page seeded palette did not restore: "+page.Text);
      }
      lines.Add("PASS actual dark-created Advanced dialog/pages restore LIGHT and DARK without discarding the first-paint seed");
     }
     foreach(TabPage page in tabs.TabPages) {
      tabs.SelectedTab=page;dialog.Refresh();Application.DoEvents();if(captureTag!=null)Capture(dialog,captureTag+"_advanced_"+tabs.SelectedIndex);
      if(page.AutoScroll||page.HorizontalScroll.Visible||page.VerticalScroll.Visible)throw new Exception("Advanced page has scrolling: "+page.Text);
      foreach(Control control in page.Controls)if(!page.ClientRectangle.Contains(control.Bounds))throw new Exception("Advanced control clipped: "+page.Text+" / "+control.Text+" / "+control.Bounds);
     }
     if(captureTag!=null) CheckAdvancedHdrLayout(dialog,tabs,lines,captureTag);
     if(tabs.TabCount!=8||tabs.TabPages[0].Name!="ENCODER_AV1"||tabs.TabPages[1].Name!="ENCODER_SVT"||tabs.TabPages[2].Name!="ENCODER_HEVC"||tabs.TabPages[3].Name!="ENCODER_H264"||tabs.TabPages[6].Name!="AUDIO_PAGE")throw new Exception("Expected eight advanced settings pages in encoder order");
     tabs.SelectedIndex=1;TabPage enc=tabs.TabPages[1];
     using(var graphics=tabs.CreateGraphics()){
      for(int i=0;i<tabs.TabCount;i++){
       var rect=tabs.GetTabRect(i);
       if(rect.Width<Math.Ceiling(graphics.MeasureString(tabs.TabPages[i].Text,tabs.Font).Width)+6||rect.Right>tabs.ClientSize.Width)throw new Exception("Advanced tab label clipped: "+tabs.TabPages[i].Text);
      }
     }
     if(tabs.TabPages[0].Controls.Find("CPU_SVT_PRESET",true).Length!=0||enc.Controls.Find("AV1_MULTIPASS",true).Length!=0)throw new Exception("AV1 and SVT settings must be on separate pages");
     // Check both the managed width and the native combo-box popup width
     // for every encoder choice, including the resized SVT and Spatial AQ fields.
     int[] encoderComboCounts={5,11,7,8};
     for(int pageIndex=0;pageIndex<4;pageIndex++){
      tabs.SelectedIndex=pageIndex;Application.DoEvents();
      var combos=tabs.TabPages[pageIndex].Controls.Cast<Control>().SelectMany(c=>c.Controls.OfType<ComboBox>()).ToArray();
      if(combos.Length!=encoderComboCounts[pageIndex])throw new Exception("Unexpected encoder combo count: "+tabs.TabPages[pageIndex].Text);
      foreach(var combo in combos){
       int expected=combo.Name=="CPU_SVT_TUNE"?(combo.Width*3+1)/2:combo.Width;
       int nativeWidth=EncoderComboMessage(combo.Handle,0x015f,IntPtr.Zero,IntPtr.Zero).ToInt32(); // CB_GETDROPPEDWIDTH
       if(combo.DropDownWidth!=expected||nativeWidth!=expected)throw new Exception("Encoder dropdown width: "+combo.Name+" / expected "+expected+" / managed "+combo.DropDownWidth+" / native "+nativeWidth);
      }
     }
     lines.Add("PASS all 31 encoder dropdowns: native and managed widths match their fields, except SVT tune at 150 percent");
     tabs.SelectedIndex=1;
     var surface=enc.Controls[0];
     foreach(Control a in surface.Controls){
      if(!surface.ClientRectangle.Contains(a.Bounds))throw new Exception("SVT control clipped: "+a.Text);
      foreach(Control b in surface.Controls)if(!object.ReferenceEquals(a,b)&&a.Bounds.IntersectsWith(b.Bounds))throw new Exception("Overlapping SVT controls: "+a.Text+" / "+b.Text);
     }
     var svtScheme=(ComboBox)enc.Controls.Find("CPU_SVT_TUNING",true)[0];
     var svtTune=(ComboBox)enc.Controls.Find("CPU_SVT_TUNE",true)[0];
     var svtPreset=(ComboBox)enc.Controls.Find("CPU_SVT_PRESET",true)[0];
     if(svtTune.Items.Count!=7)throw new Exception("SVT tune list must contain AUTO plus six video tunes");
     var commitSelection=typeof(ComboBox).GetMethod("OnSelectionChangeCommitted",BindingFlags.Instance|BindingFlags.NonPublic);
     if(svtScheme.Items.Count!=3)throw new Exception("FGS Grain Hunter scheme missing");
     svtScheme.SelectedIndex=2;commitSelection.Invoke(svtScheme,new object[]{EventArgs.Empty});
     if(svtTune.SelectedIndex!=6||svtPreset.SelectedIndex!=6)throw new Exception("Hunter must select Grain and preset 6");
     var svtParameters=(TextBox)enc.Controls.Find("SVT_PARAMETERS_READONLY",true)[0];
     var svpReference=tabs.TabPages[4].Controls.Find("SVP_PRESET",true)[0];
     var svtFields=surface.Controls.Cast<Control>().Where(c=>c.Name.StartsWith("CPU_SVT_")).OrderBy(c=>c.Top).ToArray();
     if(svtFields.Length!=14)throw new Exception("Expected fourteen SVT fields");
     for(int i=0;i<svtFields.Length;i++){
      var field=svtFields[i];
      if(field.Left!=svpReference.Left||field.Width!=svpReference.Width||field.Top!=svpReference.Top+24*i||field.Height>24)throw new Exception("SVT row differs from OpenSVPFlow: "+field.Name);
     }
     var frame=svtParameters.Parent;
     if(svtParameters.ScrollBars!=ScrollBars.None||!svtParameters.WordWrap||!svtParameters.ReadOnly||frame.Left<=svtFields[0].Right||frame.Top!=svtFields[0].Top||frame.Bottom<svtFields[13].Bottom)throw new Exception("SVT parameters frame must wrap and occupy the right column");
     if(captureTag=="DARK"&&svtParameters.BorderStyle!=BorderStyle.None)throw new Exception("SVT native white frame must not be present");
     string hunterArgs=svtParameters.Text;
     if(hunterArgs!="hbd-mds=1:film-grain=0:tune=6:enable-daala=2:enable-daala-rd=1:enable-daala-filtering=0:scd=1:min-keyint=-1:auto-tiling=1:low-memory=0")throw new Exception("Hunter parameters differ: "+hunterArgs);
     svtScheme.SelectedIndex=1;commitSelection.Invoke(svtScheme,new object[]{EventArgs.Empty});
     if(svtTune.SelectedIndex!=1||svtPreset.SelectedIndex!=4)throw new Exception("HandBrake must select VQ and preset 4");
     if(enc.Controls.Find("SVT_PARAMETERS_READONLY",true)[0].Text.Contains("enable-daala="))throw new Exception("Hunter options leaked into HandBrake");
     svtScheme.SelectedIndex=0;commitSelection.Invoke(svtScheme,new object[]{EventArgs.Empty});
     if(svtTune.SelectedIndex!=0||svtPreset.SelectedIndex!=6)throw new Exception("FGS scheme must restore automatic tune and preset 6");
     string[] keys={"AV1_MULTIPASS","HEVC_MULTIPASS","H264_MULTIPASS","AV1_BFRAMES","AV1_BREF_MODE","AV1_LOOKAHEAD","HEVC_BFRAMES","H264_BFRAMES","HEVC_BREF_MODE","H264_BREF_MODE","HEVC_LOOKAHEAD","H264_LOOKAHEAD"};
     foreach(string key in keys){
      Control[] found=tabs.Controls.Find(key,true);
      if(found.Length!=1||string.IsNullOrWhiteSpace(found[0].AccessibleDescription))throw new Exception("Missing recommendation tooltip: "+key);
      string text=found[0].AccessibleDescription;
      string required=key.EndsWith("MULTIPASS")?"QRes":key.EndsWith("BFRAMES")?"4":key.EndsWith("BREF_MODE")?"middle":"27";
      if(!text.Contains(required))throw new Exception("Missing concrete recommendation: "+key);
     }
     object caps=type.GetField("hardwareCaps",flags).GetValue(main);bool ready=(bool)type.GetField("hardwareCapsReady",flags).GetValue(main);
     foreach(string encoder in new[]{"AV1","HEVC","H264"}) {
      string aqPrefix=encoder=="AV1"?"NVENC":encoder;
      var aq=(ComboBox)tabs.Controls.Find(aqPrefix+"_SPATIAL_AQ",true)[0];var taq=(CheckBox)tabs.Controls.Find(aqPrefix+"_TEMPORAL_AQ",true)[0];
      string prefix=encoder=="AV1"?"Av1":encoder=="HEVC"?"Hevc":"H264";
      bool available=!ready||caps==null||(bool)caps.GetType().GetProperty(prefix+"Available").GetValue(caps,null);
      bool sa=available&&(!ready||caps==null||(bool)caps.GetType().GetProperty(prefix+"SpatialAq").GetValue(caps,null));
      bool ta=available&&(!ready||caps==null||(bool)caps.GetType().GetProperty(prefix+"TemporalAq").GetValue(caps,null));
      if(aq.Enabled!=sa||taq.Enabled!=ta)throw new Exception(encoder+" AQ capability isolation failed");
      if(!aq.AccessibleDescription.Contains("Spatial AQ")||!aq.AccessibleDescription.Contains("8")||!taq.AccessibleDescription.Contains("Temporal AQ"))throw new Exception("AQ scope/default tooltip missing");
      if(aq.Top!=taq.Top||aq.Right>=taq.Left)throw new Exception("SAQ/TAQ must share a row without overlap");
     }
     TabPage audioPage=tabs.TabPages[6];
     Control audio=audioPage.Controls.Find("AUDIO_BITRATE",false)[0],note=audioPage.Controls.Find("AUDIO_INFO",false)[0];
     if(note.Top<audio.Bottom)throw new Exception("Audio note must be below AAC bitrate");
     for(int page=0;page<4;page++)foreach(Control a in tabs.TabPages[page].Controls)foreach(Control b in tabs.TabPages[page].Controls)if(!object.ReferenceEquals(a,b)&&a.Bounds.IntersectsWith(b.Bounds))throw new Exception("Overlapping encoding controls: "+a.Text+" / "+b.Text);
     var svp=(ComboBox)tabs.TabPages[4].Controls.Find("SVP_PRESET",true)[0];
     if(svp.TabIndex!=0||svp.Items.Count!=2)throw new Exception("Advanced OpenSVPFlow overall preset is missing or out of order");
     svp.SelectedIndex=1;if(!svp.AccessibleDescription.Contains("mode:3"))throw new Exception("Balanced scene description differs");
     svp.SelectedIndex=0;if(!svp.AccessibleDescription.Contains("mode:0"))throw new Exception("Smooth scene description differs");
     CheckPageDefaults(dialog,tabs);
     inspected=true;
     lines.Add("PASS advanced dialog: independent AV1 and SVT pages, all pages fit without scrolling or clipped controls; independent page defaults");
     lines.Add("PASS audio page: note below AAC bitrate; encoding controls do not overlap");
     lines.Add("PASS twelve FGS recommendation controls expose concrete values; AQ capability state and default/scope tooltips checked");
    }catch(Exception ex){failure=ex;}
    finally{dialog.DialogResult=DialogResult.Cancel;dialog.Close();}
   };
   timer.Start();
   type.GetMethod("ShowAdvancedSettingsDialog",flags,null,new Type[]{typeof(int)},null).Invoke(main,new object[]{0});
  }
  if(failure!=null)throw new Exception("Advanced settings regression failed",failure);
  if(!inspected)throw new Exception("Advanced settings were not inspected");
 }
 private static void CheckAlternateHdrLanguage(Form main,Type type,BindingFlags flags,List<string> lines,string theme){
  var lang=type.GetField("lang",flags).GetValue(main);
  var code=lang.GetType().GetProperty("Code",flags);
  string original=(string)code.GetValue(lang,null);
  string alternate=original=="zh-CN"?"en-US":"zh-CN";
  Exception failure=null;bool inspected=false;
  // The HDR help uses UiText (LanguagePack.Code), independently of INI translations.
  code.GetSetMethod(true).Invoke(lang,new object[]{alternate});
  try{
   using(var timer=new Timer{Interval=100}){
    timer.Tick+=delegate{
     foreach(Form dialog in Application.OpenForms){
      if(dialog==main)continue;
      var tabs=dialog.Controls.Find("ADVANCED_TABS",false).OfType<TabControl>().FirstOrDefault();
      if(tabs==null)continue;
      timer.Stop();
      try{CheckAdvancedHdrLayout(dialog,tabs,lines,theme+"_"+alternate);inspected=true;}
      catch(Exception ex){failure=ex;}
      finally{dialog.DialogResult=DialogResult.Cancel;dialog.Close();}
      return;
     }
    };
    timer.Start();
    type.GetMethod("ShowAdvancedSettingsDialog",flags,null,new[]{typeof(int)},null).Invoke(main,new object[]{5});
   }
  }finally{code.GetSetMethod(true).Invoke(lang,new object[]{original});}
  if(failure!=null)throw new Exception("Alternate HDR language layout failed: "+alternate,failure);
  if(!inspected)throw new Exception("Alternate HDR language dialog was not inspected");
 }
 private static void CheckAdvancedHdrLayout(Form dialog,TabControl tabs,List<string> lines,string captureTag) {
  tabs.SelectedIndex=5;var page=tabs.SelectedTab;
  var policy=(ComboBox)page.Controls.Find("HDR_POLICY",false)[0];
  var tone=(ComboBox)page.Controls.Find("TONE_MAP_ALGO",false)[0];
  var editor=page.Controls.Find("HDR_TONE_EDITOR",false)[0];
  var note=(Label)page.Controls.Find("HDR_INFO",false)[0];
  int oldPolicy=policy.SelectedIndex,oldTone=tone.SelectedIndex;
  if(policy.Items.Count!=3||tone.Items.Count!=8)throw new Exception("Unexpected HDR policy/algorithm count");
  try {
   Rectangle reserved=note.Bounds;
   for(int algorithm=0;algorithm<tone.Items.Count;algorithm++){
    policy.SelectedIndex=0;tone.SelectedIndex=algorithm;
    foreach(int mode in new[]{0,1,2}){
     policy.SelectedIndex=mode;
     dialog.Refresh();Application.DoEvents();
     if(editor.Visible!=(mode!=1)||tone.Enabled!=(mode!=1)||!note.Visible||note.Bounds!=reserved||
        note.Top<editor.Bottom||!page.ClientRectangle.Contains(note.Bounds))
      throw new Exception("HDR note overlaps sliders, clips or shifts: "+algorithm+"/"+mode);
     using(var g=note.CreateGraphics()){
      int measured=TextRenderer.MeasureText(g,note.Text,note.Font,new Size(note.Width,4096),
       TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height;
      if(note.Height<measured||note.Height<note.GetPreferredSize(new Size(note.Width,0)).Height)
       throw new Exception("HDR note text clipped: "+algorithm+"/"+mode+" height "+note.Height+" / "+measured);
     }
     if(algorithm==0&&(mode==0||mode==1))Capture(dialog,captureTag+"_advanced_HDR_"+mode);
    }
   }
  }finally{policy.SelectedIndex=0;tone.SelectedIndex=oldTone;policy.SelectedIndex=oldPolicy;}
  lines.Add("PASS HDR advanced note: all three policies and eight algorithms; stable non-overlapping bounds, text height and repeated repaint");
 }
 private static void CheckCapturedAq(Form main,Type type,BindingFlags flags,List<string> lines){
  object config=type.GetField("config",flags).GetValue(main);
  string configPath=(string)config.GetType().GetProperty("ConfigPath").GetValue(config,null);byte[] previous=File.ReadAllBytes(configPath);
  var codec=(ComboBox)type.GetField("cmbCodec",flags).GetValue(main);int oldCodec=codec.SelectedIndex;
  var grain=(CheckBox)type.GetField("chkGrainEnabled",flags).GetValue(main);var lut=(CheckBox)type.GetField("chkLut",flags).GetValue(main);bool oldGrain=grain.Checked,oldLut=lut.Checked;
  var interpolation=(CheckBox)type.GetField("chkInterpolation",flags).GetValue(main);bool oldInterpolation=interpolation.Checked;
  try {
   var updates=new Dictionary<string,string>{{"HEVC_SPATIAL_AQ","4"},{"HEVC_TEMPORAL_AQ","false"},{"H264_SPATIAL_AQ","15"},{"H264_TEMPORAL_AQ","true"},{"NVENC_SPATIAL_AQ","12"}};
   config.GetType().GetMethod("Save",flags).Invoke(config,new object[]{updates});
   foreach(int index in new[]{0,1,3}){
    codec.SelectedIndex=index;grain.Checked=false;lut.Checked=false;interpolation.Checked=false;
    object[] args={null};object snapshot=type.GetMethod("CaptureBridgeEnvironmentSnapshot",flags).Invoke(main,args);
    if(snapshot==null)throw new Exception("Actual UI capture failed: "+args[0]);
    string actual=(string)snapshot.GetType().GetField("HevcSpatialAq").GetValue(snapshot);
    bool temporal=(bool)snapshot.GetType().GetField("HevcTemporalAq").GetValue(snapshot);
    string expected=index==0?"12":index==1?"4":"15";
    if(codec.SelectedIndex!=index||actual!=expected||(index!=0&&temporal!=(index==3)))throw new Exception("Per-encoder AQ capture mismatch: requested codec="+index+", selected="+codec.SelectedIndex+", expected SAQ="+expected+", actual="+actual+", TAQ="+temporal);
    lines.Add("PASS actual capture codec="+index+" SAQ="+actual+" TAQ="+temporal+" after ordinary UI events and config reload");
   }
   lines.Add("PASS actual UI state capture: AV1 preserved; HEVC 4/off; H264 15/on");
  } finally {File.WriteAllBytes(configPath,previous);config.GetType().GetMethod("Load",flags).Invoke(config,null);codec.SelectedIndex=oldCodec;grain.Checked=oldGrain;lut.Checked=oldLut;interpolation.Checked=oldInterpolation;}
 }
 [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SendMessageW")]
 private static extern IntPtr EncoderComboMessage(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam);
 private static void CheckPageDefaults(Form dialog,TabControl tabs){
  var hevc=(ComboBox)tabs.Controls.Find("HEVC_SPATIAL_AQ",true)[0];var h264=(ComboBox)tabs.Controls.Find("H264_SPATIAL_AQ",true)[0];
  var ht=(CheckBox)tabs.Controls.Find("HEVC_TEMPORAL_AQ",true)[0];var nt=(CheckBox)tabs.Controls.Find("H264_TEMPORAL_AQ",true)[0];
  var reset=(Button)dialog.Controls.Find("PAGE_DEFAULTS",false)[0];
  var av1=(ComboBox)tabs.Controls.Find("NVENC_SPATIAL_AQ",true)[0];var svt=(ComboBox)tabs.Controls.Find("CPU_SVT_PRESET",true)[0];
  av1.SelectedIndex=5;svt.SelectedIndex=9;tabs.SelectedIndex=0;reset.PerformClick();
  if(av1.SelectedIndex!=2||svt.SelectedIndex!=9)throw new Exception("AV1 reset changed SVT settings");
  av1.SelectedIndex=5;tabs.SelectedIndex=1;reset.PerformClick();
  if(svt.SelectedIndex!=6||av1.SelectedIndex!=5)throw new Exception("SVT reset changed AV1 settings");
  hevc.SelectedIndex=5;ht.Checked=true;h264.SelectedIndex=1;nt.Checked=true;
  tabs.SelectedIndex=2;reset.PerformClick();
  if(hevc.SelectedIndex!=2||ht.Checked||h264.SelectedIndex!=1||!nt.Checked)throw new Exception("AV1/HEVC reset changed H264 settings");
  hevc.SelectedIndex=5;ht.Checked=true;tabs.SelectedIndex=3;reset.PerformClick();
  if(h264.SelectedIndex!=2||nt.Checked||hevc.SelectedIndex!=5||!ht.Checked)throw new Exception("H264/x264 reset changed HEVC settings");
 }
 private static void CheckToolStatusDetails(Form main,Type type,BindingFlags flags,List<string> lines)
 {
  var ffmpeg=(ToolStripStatusLabel)type.GetField("statusFfmpeg",flags).GetValue(main);
  var nvenc=(ToolStripStatusLabel[])type.GetField("nvencStatusItems",flags).GetValue(main);
  if(ffmpeg.Text!="FFmpeg"||nvenc.Length!=4||!nvenc[1].Text.StartsWith("FRUC ")||
      !nvenc[2].Text.StartsWith("AI ")||!nvenc[3].Text.StartsWith("TrueHDR "))
   throw new Exception("The tool status strip does not expose the expected labels");
  var click=typeof(ToolStripItem).GetMethod("OnClick",flags);
  var doubleClick=typeof(ToolStripItem).GetMethod("OnDoubleClick",flags);
  var details=type.GetField("nvencDetailsWindow",flags);
  click.Invoke(nvenc[2],new object[]{EventArgs.Empty});
  doubleClick.Invoke(nvenc[2],new object[]{EventArgs.Empty});
  WaitForToolStatusClick();
  if(details.GetValue(main)!=null)throw new Exception("A double-click opened NVEncC details");
  click.Invoke(nvenc[2],new object[]{EventArgs.Empty});
  WaitForToolStatusClick();
  var window=(Form)details.GetValue(main);
  if(window==null||!window.Visible||window.Owner!=main)throw new Exception("A single click did not open the owned NVEncC details");
  CheckCompactToolDetails(window,5);
  window.Close();
  var cfg=type.GetField("config",flags).GetValue(main);
  var get=cfg.GetType().GetMethod("Get",flags);
  var save=cfg.GetType().GetMethod("SaveValue",flags);
  const string sameKey="FRUC_FFMPEG_SAME_AS_MAIN", pathKey="FRUC_FFMPEG_PATH";
  string oldSame=(string)get.Invoke(cfg,new object[]{sameKey});
  string oldPath=(string)get.Invoke(cfg,new object[]{pathKey});
  string other=Path.Combine(Path.GetTempPath(),
   string.Join(" ",Enumerable.Repeat("long FFmpeg folder",12)),"fgs-special-fixture.exe");
  try
  {
   save.Invoke(cfg,new object[]{sameKey,"true"});
   save.Invoke(cfg,new object[]{pathKey,other});
   click.Invoke(ffmpeg,new object[]{EventArgs.Empty});
   WaitForToolStatusClick();
   window=(Form)type.GetField("ffmpegDetailsWindow",flags).GetValue(main);
   if(window==null||!window.Visible||window.Owner!=main)throw new Exception("A single click did not open the owned FFmpeg details");
   CheckCompactToolDetails(window,6);
   var grid=window.Controls.OfType<TableLayoutPanel>().Single();
   var stablePath=grid.GetControlFromPosition(1,0);
   var specialPath=grid.GetControlFromPosition(1,2);
   if(stablePath.Text!=specialPath.Text||specialPath.Text==other||
      grid.GetControlFromPosition(1,1).Text!=grid.GetControlFromPosition(1,3).Text)
    throw new Exception("Shared special FFmpeg must display the stable path and version");
   save.Invoke(cfg,new object[]{sameKey,"false"});
   ((Action)window.Tag)();
   if(specialPath.Text!=other)throw new Exception("Separate special FFmpeg must display its own path");
   var nextRow=grid.GetControlFromPosition(1,3);
   if(((Label)specialPath).AutoEllipsis||specialPath.Height<=nextRow.Height||
      specialPath.Height<specialPath.GetPreferredSize(new Size(specialPath.Width,0)).Height||
      specialPath.Bottom>nextRow.Top)
    throw new Exception("Long FFmpeg details must wrap in their own row");
   window.Close();
  }
  finally
  {
   save.Invoke(cfg,new object[]{sameKey,oldSame});
   save.Invoke(cfg,new object[]{pathKey,oldPath});
  }
  var location=type.GetMethod("ToolDetailsLocation",flags|BindingFlags.Static);
  var area=new Rectangle(-1920,0,1920,1040);
  var size=new Size(550,200);
  var inside=(Point)location.Invoke(null,new object[]{new Point(-840,1000),size,area});
  var edge=(Point)location.Invoke(null,new object[]{new Point(-10,20),size,area});
  if(inside!=new Point(-840,792)||edge!=new Point(-550,0))
   throw new Exception("Tool details must open above the click and stay inside their monitor");
  lines.Add("PASS FFmpeg and NVEncC status details, with double-click suppression and anchored placement");
 }
 private static void CheckCompactToolDetails(Form window,int rows)
 {
  var grid=window.Controls.OfType<TableLayoutPanel>().Single();
  if(grid.Controls.OfType<TextBoxBase>().Any()||grid.Controls.OfType<Label>().Count()!=rows*2)
   throw new Exception("Tool details should display only the expected label/value pairs");
 }
 private static void WaitForToolStatusClick()
 {
  var watch=System.Diagnostics.Stopwatch.StartNew();
  while(watch.ElapsedMilliseconds<SystemInformation.DoubleClickTime+250)
  {
   Application.DoEvents();
   System.Threading.Thread.Sleep(10);
  }
 }
 private static void CheckTrueHdr(Form main, Type type, BindingFlags flags, List<string> lines)
 {
  object source=Activator.CreateInstance(type.Assembly.GetType("FilmGrainStudioPreview.MediaProbeInfo",true),true);
  foreach(var pair in new Dictionary<string,object>{{"HasVideo",true},{"Width",1920},{"Height",1080},{"PixelFormat","yuv420p10le"},{"ColorTransfer","bt709"},{"PathValue","SDR fixture.mkv"}})
   source.GetType().GetField(pair.Key,flags).SetValue(source,pair.Value);
  var update=type.GetMethod("UpdateHdrRouteStatus",flags);
  var shortcut=(Button)type.GetField("btnHdrShortcut",flags).GetValue(main);
  update.Invoke(main,new[]{source});
  if(!shortcut.Visible||!(shortcut.Text.Contains("Enhancement")||shortcut.Text.Contains("视频增强")))throw new Exception("SDR video enhancement shortcut missing");
  main.PerformLayout(); shortcut.Parent.PerformLayout();
  if(shortcut.Height<24||shortcut.Top<0||shortcut.Bottom>shortcut.Parent.ClientSize.Height)
   throw new Exception("Video enhancement shortcut is vertically clipped: "+shortcut.Height);
  var monitor=(Control)type.GetField("encodingMonitor",flags).GetValue(main);
  if(monitor!=null)
  {
   var mt=monitor.GetType();
   var request=Activator.CreateInstance(type.Assembly.GetType("FilmGrainStudioPreview.BridgeExecutionRequest",true),true);
   request.GetType().GetField("TrueHdrSourceFps",flags).SetValue(request,60.0);
   var env=new Dictionary<string,string>{{"FG_MODE","TrueHDR HEVC"},{"FG_NVENC_RATE_CONTROL","CQ"},{"FG_NVENC_CQ","21"}};
   mt.GetMethod("StartTask",flags).Invoke(monitor,new object[]{env,false,request});
   var feed=mt.GetMethod("Feed",flags);
   var stageType=type.Assembly.GetType("FilmGrainStudioPreview.BridgeExecutionStage",true);
   var sourceType=type.Assembly.GetType("FilmGrainStudioPreview.BridgeTelemetrySource",true);
   var streamType=type.Assembly.GetType("FilmGrainStudioPreview.BridgeLogStream",true);
   var eventType=type.Assembly.GetType("FilmGrainStudioPreview.BridgeLogLineEventArgs",true);
   var stage=Activator.CreateInstance(stageType,true);
   stageType.GetProperty("TelemetrySource",flags).SetValue(stage,Enum.Parse(sourceType,"Nvenc"),null);
   Action<object,string,string,bool> emit=(owner,stream,line,begin)=>feed.Invoke(monitor,new[]{Activator.CreateInstance(eventType,new object[]{Enum.Parse(streamType,stream),line,owner,begin})});
   emit(stage,"System","[Monitor] source=Nvenc",true);
   emit(null,"StandardError","[pipe producer] [100.0%] 14313 frames: 54.33 fps, 1492992 kbps, remain 0:00:00",false);
   if((double)mt.GetField("bytes",flags).GetValue(monitor)!=-1)throw new Exception("Raw producer polluted bitrate");
   emit(stage,"StandardError","60 frames: 53.63 fps, 70000 kbps, GPU 76%, VE 53%",false);
   emit(stage,"StandardError","120 frames: 53.63 fps, 75000 kbps, GPU 76%, VE 53%",false);
   if((double)mt.GetField("average",flags).GetValue(monitor)!=75000||
      (double)mt.GetField("current",flags).GetValue(monitor)!=80000||
      (string)mt.GetField("position",flags).GetValue(monitor)!="00:00:02")
    throw new Exception("Video enhancement bitrate / position not connected");
   mt.GetMethod("Finish",flags).Invoke(monitor,new object[]{"Audit complete"});
  }
  var reason=(string)type.GetMethod("TrueHdrUnavailableReason",flags).Invoke(main,null);
  var tip=(ToolTip)type.GetField("lutToolTip",flags).GetValue(main);
  if(shortcut.Enabled!=(reason.Length==0))throw new Exception("The SDR shortcut did not follow NVEncC readiness");
  var hover=(Label)type.GetField("hdrUnavailableLabel",flags).GetValue(main);
  if(reason.Length!=0 && (!hover.Visible||!hover.Enabled||tip.GetToolTip(hover)!=reason||
      shortcut.Parent.GetChildAtPoint(new Point(1,1))!=hover))
   throw new Exception("The disabled SDR shortcut has no reachable hover target");
  using(var timer=new System.Windows.Forms.Timer{Interval=100})
  {
   bool appeared=false;
   timer.Tick+=delegate {
    foreach(Form window in Application.OpenForms)
    {
     if(window==main||!window.Text.Contains("TrueHDR"))continue;
     appeared=window.Visible&&window.Opacity==1&&window.Controls.Find("TRUEHDR_contrast",true).Length==1
      &&window.Controls.Find("TRUEHDR_START",true).Length==1
      &&window.Controls.Find("TRUEHDR_PREVIEW",true).Length==1
      &&window.Controls.Find("ENHANCE_SIZE",true).Length==1
      &&window.Controls.Find("ENHANCE_MODE",true).Length==1
      &&window.Controls.Find("ENHANCE_HDR",true).Length==1
      &&window.Controls.Find("ENHANCE_TRIAL",true).Length==1;
     timer.Stop();
     var deblock=(ComboBox)window.Controls.Find("ENHANCE_DEBLOCK",true)[0];
     var deblockStrength=(ComboBox)window.Controls.Find("ENHANCE_DEBLOCK_STRENGTH",true)[0];
     if(deblock.Items.Count!=4||deblockStrength.Items.Count!=5)throw new Exception("Deblock algorithm/strength choices");
     deblock.SelectedIndex=0;
     if(deblockStrength.Enabled)throw new Exception("Off must disable strength");
     deblock.SelectedIndex=2;
     if(!deblockStrength.Enabled)throw new Exception("Grid must enable strength");
     deblock.SelectedIndex=3;
     if(!deblockStrength.Enabled)throw new Exception("Neural must enable strength");
     deblock.SelectedIndex=1;
     if(deblockStrength.Enabled)throw new Exception("Standard must disable strength");
     deblock.SelectedIndex=0;
     var ai=(CheckBox)window.Controls.Find("TRUEHDR_AI",true)[0];
     var hdr=(CheckBox)window.Controls.Find("ENHANCE_HDR",true)[0];
     var mode=(ComboBox)window.Controls.Find("ENHANCE_MODE",true)[0];
     var size=(ComboBox)window.Controls.Find("ENHANCE_SIZE",true)[0];
     ((CheckBox)window.Controls.Find("TRUEHDR_LIVE",true)[0]).Checked=false;
     // The actual enhancement status label must dispatch Paint even when
     // Text is empty: that is how the TrueHDR two-line information is drawn.
     var previewStatus=(Label)window.Controls.Find("ENHANCE_PREVIEW_STATUS",true).Single();
     bool statusPainted=false;
     PaintEventHandler statusPaint=delegate(object sender,PaintEventArgs e){statusPainted=true;};
     previewStatus.Paint+=statusPaint;
     try{
      previewStatus.Text="";
      using(var bitmap=new Bitmap(previewStatus.Width,previewStatus.Height))
       previewStatus.DrawToBitmap(bitmap,new Rectangle(Point.Empty,previewStatus.Size));
      if(!statusPainted||previewStatus.BackColor.GetBrightness()>=0.35f)
       throw new Exception("TrueHDR dark preview status custom paint missing");
     }finally{previewStatus.Paint-=statusPaint;}
     lines.Add("PASS TrueHDR preview status custom Paint in dark theme with empty Text");
     hdr.Checked=false;
     mode.SelectedIndex=0;
     if(!ai.Enabled)throw new Exception("AI interpolation must be independent of VSR and HDR");
     ai.Checked=true;
     if(size.Items.Count>1)size.SelectedIndex=1;
     hdr.Checked=true;
     if(!ai.Enabled||!ai.Checked)throw new Exception("Changing size and HDR must retain selected AI interpolation");
     hdr.Checked=false;
     if(!ai.Enabled||!ai.Checked)throw new Exception("HDR is not required for AI interpolation");
     var advanced=(Panel)window.Controls.Find("ENHANCE_ADVANCED_PANEL",true)[0];
     var advancedTab=(Button)window.Controls.Find("ENHANCE_ADVANCED_TAB",true)[0];
     advancedTab.PerformClick();
     if(!advanced.Visible||advanced.AutoScroll)throw new Exception("Advanced enhancement editor unexpectedly scrolls");
     foreach(string name in new[]{"HEVC_NVENC_OPTIONS","AV1_NVENC_OPTIONS"})
     {
      var surface=window.Controls.Find(name,true).Single();
      if(surface.Right>advanced.ClientSize.Width||surface.Bottom>advanced.ClientSize.Height)
       throw new Exception("Advanced enhancement editor exceeds panel: "+name);
      foreach(Control field in surface.Controls)
      {
       if(field.Right>surface.ClientSize.Width||field.Bottom>surface.ClientSize.Height)
        throw new Exception("Advanced enhancement field exceeds compact layout: "+field.Name);
       var combo=field as ComboBox;
       if(combo!=null&&(combo.DropDownWidth<combo.Width||combo.DropDownWidth>combo.Width+36))
        throw new Exception("Advanced enhancement dropdown width: "+combo.Name);
      }
     }
     window.DialogResult=DialogResult.Cancel;
     return;
    }
   };
   timer.Start();
   type.GetMethod("ShowTrueHdrDialog",flags).Invoke(main,new object[]{source,false});
   if(!appeared)throw new Exception("TrueHDR dialog did not reveal its controls");
  }
  source.GetType().GetField("ColorTransfer",flags).SetValue(source,"smpte2084");
  update.Invoke(main,new[]{source});
  if(!shortcut.Visible||shortcut.Text!="...")throw new Exception("HDR shortcut changed");
  if(!shortcut.Enabled||hover.Visible||tip.GetToolTip(hover).Length!=0)throw new Exception("NVEncC TrueHDR readiness must not disable HDR to SDR");
  // Test the real shortcut, not a duplicate policy mapping. All writes use the
  // isolated configuration installed by Main, including the cancel case.
  var cfg=type.GetField("config",flags).GetValue(main);
  var get=cfg.GetType().GetMethod("Get",flags);
  var save=cfg.GetType().GetMethod("SaveValue",flags);
  string original=(string)get.Invoke(cfg,new object[]{"HDR_POLICY"});
  string[] policies={"AUTO","PRESERVE","SDR"};
  try{
   for(int i=0;i<3;i++){
    save.Invoke(cfg,new object[]{"HDR_POLICY",policies[i]});
    CheckHdrPolicyDialog(main,type,flags,source,i,(i+1)%3,false);
    if((string)get.Invoke(cfg,new object[]{"HDR_POLICY"})!=policies[i])throw new Exception("HDR policy changed on Cancel");
    CheckHdrPolicyDialog(main,type,flags,source,i,(i+1)%3,true);
    if((string)get.Invoke(cfg,new object[]{"HDR_POLICY"})!=policies[(i+1)%3])throw new Exception("HDR policy not saved on OK");
    using(var shared=(ComboBox)type.GetMethod("CreateHdrPolicyCombo",flags).Invoke(main,null)){
     if(shared.SelectedIndex!=(i+1)%3)throw new Exception("Main advanced policy does not reflect shortcut selection");
    }
   }
  }finally{save.Invoke(cfg,new object[]{"HDR_POLICY",original});}
  lines.Add("PASS HDR shortcut policy AUTO/PRESERVE/SDR: shared config and choices, OK/Cancel, tone and standalone controls");
  update.Invoke(main,new object[]{null});
  if(shortcut.Visible)throw new Exception("Shortcut visible without media");
  lines.Add("PASS TrueHDR dialog and SDR/HDR/no-source shortcut");
 }

 private static void CheckHdrPolicyDialog(Form main,Type type,BindingFlags flags,object source,int initial,int changed,bool confirm)
 {
  bool appeared=false;Exception failure=null;
  using(var timer=new System.Windows.Forms.Timer{Interval=100}){
   timer.Tick+=delegate{
    foreach(Form window in Application.OpenForms){
     if(window==main||!window.Text.Contains("HDR")||window.Controls.Find("HDR_TO_SDR_OK",true).Length!=1)continue;
     timer.Stop();
     try{
      var policy=(ComboBox)window.Controls.Find("HDR_POLICY",true)[0];
      var tone=(ComboBox)window.Controls.Find("TONE_MAP_ALGO",true)[0];
      using(var shared=(ComboBox)type.GetMethod("CreateHdrPolicyCombo",flags).Invoke(main,null)){
       if(policy.Items.Count!=3||policy.SelectedIndex!=initial||shared.SelectedIndex!=initial)throw new Exception("Initial HDR policy mismatch");
       for(int j=0;j<3;j++)if(policy.Items[j].ToString()!=shared.Items[j].ToString())throw new Exception("HDR policy labels differ");
      }
      if(!policy.Visible||!window.Visible||window.Opacity!=1||policy.Bounds.IntersectsWith(tone.Bounds)||policy.Bottom>tone.Top||
         !window.Controls.Find("TRUEHDR_START",true)[0].Visible)throw new Exception("HDR shortcut controls missing or overlapping");
      var live=(CheckBox)window.Controls.Find("TRUEHDR_LIVE",true)[0];live.Checked=false;
      int oldTone=tone.SelectedIndex;
      policy.SelectedIndex=changed;
      if(tone.SelectedIndex!=oldTone||!tone.Enabled)throw new Exception("HDR input policy unexpectedly changed independent tone controls");
      appeared=true;
      if(confirm)((Button)window.Controls.Find("HDR_TO_SDR_OK",true)[0]).PerformClick();
      else window.DialogResult=DialogResult.Cancel;
     }catch(Exception ex){failure=ex;window.DialogResult=DialogResult.Cancel;}
     return;
    }
   };
   timer.Start();
   type.GetMethod("ShowTrueHdrDialog",flags).Invoke(main,new object[]{source,true});
  }
  if(failure!=null)throw failure;
  if(!appeared)throw new Exception("HDR policy dialog did not reveal controls");
 }

 private static void CheckAqCapabilities(Form main,Type type,BindingFlags flags,List<string> lines){
  var field=type.GetField("hardwareCaps",flags);var ready=type.GetField("hardwareCapsReady",flags);
  object previous=field.GetValue(main);object previousReady=ready.GetValue(main);
  var capsType=type.Assembly.GetType("FilmGrainStudioPreview.HardwareCapabilitySnapshot",true);
  try{
   string[][] cases={new[]{"H264Available"},new[]{"H264Available","H264SpatialAq"},new[]{"Av1Available","Av1TemporalAq"},new[]{"HevcAvailable","HevcSpatialAq","HevcTemporalAq"},new[]{"H264SpatialAq","H264TemporalAq"}};
   bool[] spatial={false,true,false,true,false},temporal={false,false,true,true,false};
   for(int i=0;i<cases.Length;i++){
    object caps=Activator.CreateInstance(capsType,true);capsType.GetProperty("Ready").SetValue(caps,true,null);
    foreach(string key in cases[i])capsType.GetProperty(key).SetValue(caps,true,null);
    field.SetValue(main,caps);ready.SetValue(main,true);CheckAdvanced(main,type,flags,lines,spatial[i],temporal[i],null);
    lines.Add("PASS synthetic capability case "+i+": "+string.Join(",",cases[i])+" -> Spatial="+spatial[i]+" Temporal="+temporal[i]);
   }
  }finally{field.SetValue(main,previous);ready.SetValue(main,previousReady);}
 }
#if FGS_COMPACT
 [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="GetWindowLongW")]
 private static extern int CompactWindowStyle(IntPtr hwnd,int index);
 [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SetWindowLongW")]
 private static extern int CompactSetWindowStyle(IntPtr hwnd,int index,int value);
 [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SendMessageW")]
 private static extern IntPtr CompactSendMessage(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam);
 private static int TimelineTopIndex(ListView timeline){
  return CompactSendMessage(timeline.Handle,0x1027,IntPtr.Zero,IntPtr.Zero).ToInt32();
 }
 private static void CheckTimelineWheel(ListView timeline,List<string> lines){
  int bottom=TimelineTopIndex(timeline);
  if(bottom<=0)throw new Exception("Timeline wheel fixture does not overflow");
  if(SystemInformation.MouseWheelScrollLines==0)
   throw new Exception("Windows runner has mouse wheel scrolling disabled");
  CompactSendMessage(timeline.Handle,0x020A,new IntPtr(60<<16),IntPtr.Zero);
  if(TimelineTopIndex(timeline)!=bottom)throw new Exception("Partial wheel delta scrolled a full notch");
  CompactSendMessage(timeline.Handle,0x020A,new IntPtr(60<<16),IntPtr.Zero);
  int up=TimelineTopIndex(timeline);
  if(up>=bottom)throw new Exception("Immersive timeline wheel up failed: "+bottom+" -> "+up);
  CheckTimelineChrome(timeline,"wheel up");
  CompactSendMessage(timeline.Handle,0x020A,new IntPtr(-120<<16),IntPtr.Zero);
  int down=TimelineTopIndex(timeline);
  if(down!=bottom)throw new Exception("Immersive timeline wheel down failed: "+up+" -> "+down+" expected "+bottom);
  CheckTimelineChrome(timeline,"wheel down");
  lines.Add("PASS immersive timeline mouse wheel: partial delta accumulation, up/down navigation, no native scrollbar strips");
 }
 private static void CheckTimelineChrome(ListView timeline,string label){
  if((CompactWindowStyle(timeline.Handle,-16)&0x00300000)!=0||timeline.ClientSize!=timeline.Size)
   throw new Exception("Immersive timeline native chrome: "+label+" size="+timeline.Size+" client="+timeline.ClientSize);
 }
 private static void CheckFullLogCopy(Form form,Type type,BindingFlags flags,List<string> lines){
  var sessionField=type.GetField("fullLog",flags);
  var taskField=type.GetField("taskLog",flags);
  object oldSession=sessionField.GetValue(form),oldTask=taskField.GetValue(form);
  var logType=sessionField.FieldType;
  string fixture=Path.Combine(Path.GetDirectoryName(visualDirectory),"CopyLog 中文 & ( ) ^ % ! "+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(fixture);
  IDisposable session=null,task=null;
  try{
   session=(IDisposable)Activator.CreateInstance(logType,flags,null,new object[]{fixture,"Session",0},null);
   task=(IDisposable)Activator.CreateInstance(logType,flags,null,new object[]{fixture,"Task",0},null);
   var write=logType.GetMethod("Write",flags);
   var read=type.GetMethod("ReadFullLogText",flags);
   string sessionText="[session] 启动\r\n";
   string taskText="ffmpeg -i \"H:\\Tester & ( ) ^ % ! -=\\中文.mkv\"\r\nframe=123 fps=59.94\r\n[raw stderr] 完整日志\n";
   write.Invoke(session,new object[]{sessionText});
   sessionField.SetValue(form,session);taskField.SetValue(form,null);
   if((string)read.Invoke(form,null)!=sessionText)throw new Exception("Full log copy did not read the live session file");
   var mirror=type.GetMethod("WriteTaskLog",flags);
   taskField.SetValue(form,task);
   type.GetMethod("AppendTaskDiagnosticLog",flags).Invoke(form,new object[]{taskText});
   var timeline=(ListView)type.GetField("log",flags).GetValue(form);
   timeline.Items.Add(new ListViewItem(new[]{"00:00","summary-only fixture"}));
   if((string)read.Invoke(form,null)!=sessionText+taskText)throw new Exception("Full log lost session or first task");
   type.GetMethod("ClearTimelineRows",flags).Invoke(form,null);
   if((string)read.Invoke(form,null)!=sessionText+taskText)throw new Exception("Clearing visible timeline changed complete log copy");
   string extra="[runner] exit_code=1\r\n";
   mirror.Invoke(form,new object[]{extra});
   string firstTask=taskText+extra;
   if((string)logType.GetMethod("ReadText",flags).Invoke(task,null)!=firstTask)throw new Exception("Independent first task log lost raw content");
   task.Dispose();
   if((string)read.Invoke(form,null)!=sessionText+firstTask)throw new Exception("Full log failed after first task closed");
   using(var second=(IDisposable)Activator.CreateInstance(logType,flags,null,new object[]{fixture,"Task",0},null)){
    taskField.SetValue(form,second);
    string secondText="[Task] second\r\n[runner] exit_code=0\r\n";
    type.GetMethod("AppendTaskLog",flags).Invoke(form,new object[]{secondText});
    if((string)read.Invoke(form,null)!=sessionText+firstTask+secondText)throw new Exception("Full log lost prior task after starting second task");
    if((string)logType.GetMethod("ReadText",flags).Invoke(second,null)!=secondText)throw new Exception("Independent second task log contaminated");
    if((string)logType.GetMethod("ReadText",flags).Invoke(task,null)!=firstTask)throw new Exception("First task log modified by second task");
   }
   lines.Add("PASS full session log includes both tasks, raw diagnostics and completion; independent task files retained; clearing timeline preserves transcript");
  }finally{
   sessionField.SetValue(form,oldSession);taskField.SetValue(form,oldTask);
   if(task!=null)task.Dispose();if(session!=null)session.Dispose();
   Directory.Delete(fixture,true);
  }
 }
 private static void CheckCompactHeaderAndBorder(Form form,Type type,BindingFlags flags,List<string> lines){
  var header=form.Controls.Find("COMPACT_TECH_HEADER",true)[0];
  var language=(Control)type.GetField("cmbLanguage",flags).GetValue(form);
  if(header.Parent!=language.Parent||header.Right>language.Left||!header.Text.Contains("EchoFG")||
     !header.Text.Contains("Art Frame")||header.Parent.Controls.Cast<Control>().OfType<Label>().Count()!=1)
   throw new Exception("Compact header is not one nonoverlapping technology line");
  var config=type.GetField("config",flags).GetValue(form);
  var get=config.GetType().GetMethod("Get",flags,null,new[]{typeof(string)},null);
  var save=config.GetType().GetMethod("SaveValue",flags);
  var codec=(ComboBox)type.GetField("cmbCodec",flags).GetValue(form);
  var update=type.GetMethod("UpdateFilmBorderButton",flags);
  var picture=(PictureBox)type.GetField("picCompactBorder",flags).GetValue(form);
  string previous=(string)get.Invoke(config,new object[]{"FILM_BORDER_MODE"});
  int previousCodec=codec.SelectedIndex;
  try{
   codec.SelectedIndex=0;
   save.Invoke(config,new object[]{"FILM_BORDER_MODE","DARK_STATIC"});
   update.Invoke(form,null);
   if(picture.Image==null||picture.Image.Width!=128||picture.Image.Height!=72)
    throw new Exception("Compact border did not load the real gallery thumbnail");
   Image first=picture.Image;
   save.Invoke(config,new object[]{"FILM_BORDER_MODE","DARK_WEAVE"});
   update.Invoke(form,null);
   if(picture.Image!=first)throw new Exception("Static and weave did not reuse the same thumbnail");
   save.Invoke(config,new object[]{"FILM_BORDER_MODE","CLASSIC_STATIC"});
   update.Invoke(form,null);
   if(picture.Image==null||picture.Image==first)throw new Exception("Compact border thumbnail did not change with style");
   save.Invoke(config,new object[]{"FILM_BORDER_MODE","OFF"});
   update.Invoke(form,null);
   if(picture.Image!=null)throw new Exception("Compact border thumbnail did not clear");
   save.Invoke(config,new object[]{"FILM_BORDER_MODE","DARK_STATIC"});
   update.Invoke(form,null);
   if(picture.Image==null)throw new Exception("Compact border thumbnail failed to reload");
   var install=type.GetMethod("InstallCompactBorderSnapshot",flags);
   var snapshotKey=type.GetField("compactBorderSnapshotKey",flags);
   string video=(string)type.GetMethod("GetPreviewVideoPath",flags).Invoke(form,null);
   using(var fixture=new Bitmap(320,180))
   using(var stream=new MemoryStream()){
    using(var paint=Graphics.FromImage(fixture))paint.Clear(Color.CornflowerBlue);
    fixture.Save(stream,ImageFormat.Bmp);
    install.Invoke(form,new object[]{stream.ToArray(),video,"DARK_STATIC"});
   }
   if(snapshotKey.GetValue(form)==null||picture.Image.Width!=320||picture.Image.Height!=180)
    throw new Exception("Applied video snapshot was not installed");
   Image applied=picture.Image;update.Invoke(form,null);
   if(picture.Image!=applied)throw new Exception("Routine refresh replaced applied snapshot");
   save.Invoke(config,new object[]{"FILM_BORDER_MODE","DARK_WEAVE"});update.Invoke(form,null);
   if(snapshotKey.GetValue(form)!=null||picture.Image==null||picture.Image.Width!=128)
    throw new Exception("Changed mode retained a stale video snapshot");
   lines.Add("PASS single Compact technology header; stock thumbnail, applied video snapshot, refresh retention, mode invalidation and clear");
  }finally{save.Invoke(config,new object[]{"FILM_BORDER_MODE",previous});codec.SelectedIndex=previousCodec;update.Invoke(form,null);}
 }
 private static void CheckCompactTooltip(Assembly asm,List<string> lines){
  var renderer=asm.GetType("FilmGrainStudioPreview.ThemeToolTip",true);
  var render=renderer.GetMethod("Render",BindingFlags.Static|BindingFlags.NonPublic);
  var measure=renderer.GetMethod("Measure",BindingFlags.Static|BindingFlags.NonPublic);
  foreach(bool dark in new[]{false,true}){
   using(var bitmap=new Bitmap(600,140,PixelFormat.Format24bppRgb))
   using(var graphics=Graphics.FromImage(bitmap))
   using(var font=new Font("Segoe UI",9f)){
    graphics.TextRenderingHint=System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
    const string sample="Tooltip antialias / AV1 HDR 59.94 fps\nSecond line";
    Size size=(Size)measure.Invoke(null,new object[]{graphics,sample,font,800});
    Rectangle bounds=new Rectangle(Point.Empty,size);
    if(bounds.Width>bitmap.Width||bounds.Height>bitmap.Height)throw new Exception("Tooltip fixture bounds exceed bitmap");
    render.Invoke(null,new object[]{graphics,bounds,sample,font,dark});
    int bg=bitmap.GetPixel(5,5).ToArgb();
    int ink=(dark?Color.FromArgb(221,221,221):SystemColors.InfoText).ToArgb();
    int antialiased=0;
    for(int yy=9;yy<bounds.Bottom-9;yy++)for(int xx=12;xx<bounds.Right-12;xx++){
     int value=bitmap.GetPixel(xx,yy).ToArgb();if(value!=bg&&value!=ink)antialiased++;
    }
    if(antialiased<20)throw new Exception("Tooltip has no antialiased glyph edge pixels");
    if(graphics.TextRenderingHint!=System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit)
     throw new Exception("Tooltip renderer changed caller graphics state");
    bitmap.Save(Path.Combine(visualDirectory,"COMPACT_tooltip_"+(dark?"dark":"light")+".png"),ImageFormat.Png);
    lines.Add("PASS "+(dark?"dark":"light")+" tooltip antialiased text pixels="+antialiased);
   }
  }
 }
 [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="ShowWindow")]
 private static extern bool CompactShowWindow(IntPtr hwnd,int command);
 [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="IsIconic")]
 private static extern bool CompactIsIconic(IntPtr hwnd);
 private static void CheckCompactRestore(Form form,Type type,BindingFlags flags,List<string> lines){
  type.GetField("composeStartupFrame",flags).SetValue(form,false);
  typeof(Control).GetMethod("UpdateStyles",flags).Invoke(form,null);
  IntPtr mainHandle=form.Handle;
  var timeline=(ListView)type.GetField("log",flags).GetValue(form);
  var fileList=(ListView)type.GetField("listFiles",flags).GetValue(form);
  var tabs=(TabControl)type.GetField("mainTabs",flags).GetValue(form);
  tabs.SelectedIndex=1;Application.DoEvents();
  IntPtr fileHandle=fileList.Handle,timelineHandle=timeline.Handle;
  tabs.SelectedIndex=0;Application.DoEvents();
  var previous=form.WindowState;
  Size previousSize=form.Size;
  var layout=(TableLayoutPanel)form.Controls.Find("COMPACT_MAIN_LAYOUT",true)[0];
  Control root=form.Controls.Cast<Control>().First(c=>c is TableLayoutPanel);
  var pending=root.GetType().GetField("RestorePending",flags);
  try{
   for(int pass=0;pass<3;pass++){
    CompactShowWindow(mainHandle,pass==1?3:1);
    if(pass!=1)form.Size=new Size(Math.Max(form.MinimumSize.Width,(pass==0?1000:1420)*form.DeviceDpi/96),Math.Max(form.MinimumSize.Height,(pass==0?740:900)*form.DeviceDpi/96));
    Application.DoEvents();form.Update();Application.DoEvents();
    Rectangle rootBefore=root.Bounds,layoutBefore=layout.Bounds;
    Size clientBefore=form.ClientSize;
    int columns=layout.ColumnCount;
    if(pass==2)lines.Add(columns==2?"Observed wide two-column settings native restore fixture":"Runner limited actual width; wide physical restore not covered");
    // Directly exercise the same root bounds gate with an icon-sized request.
    root.SetBounds(0,0,160,30);Application.DoEvents();
    if(root.Bounds!=rootBefore||layout.Bounds!=layoutBefore||layout.ColumnCount!=columns)
     throw new Exception("Icon-size request changed retained root or responsive layout");
    int minChanges=0,restoreChanges=0;
    var transitions=new List<string>();
    EventHandler watch=delegate{
     if(layout.Bounds!=layoutBefore||layout.ColumnCount!=columns){
      if(CompactIsIconic(mainHandle))minChanges++;else restoreChanges++;
      if(transitions.Count<12)transitions.Add(layout.Bounds+" columns="+layout.ColumnCount+" client="+form.ClientSize+" iconic="+CompactIsIconic(mainHandle));
     }
    };
    layout.SizeChanged+=watch;layout.LocationChanged+=watch;
    try{
     CompactShowWindow(mainHandle,6);Application.DoEvents();
     if(!CompactIsIconic(mainHandle)||root.Bounds!=rootBefore||layout.Bounds!=layoutBefore||layout.ColumnCount!=columns||minChanges!=0)
      throw new Exception("Native minimize did not retain root/layout: pass="+pass+" iconic="+CompactIsIconic(mainHandle)+
       " root="+rootBefore+" -> "+root.Bounds+" layout="+layoutBefore+" -> "+layout.Bounds+" columns="+columns+" -> "+layout.ColumnCount+
       " transitions="+string.Join(" | ",transitions));
     CompactShowWindow(mainHandle,9);Application.DoEvents();form.Update();Application.DoEvents();
     bool sameClient=clientBefore==form.ClientSize;
     var viewport=(Panel)layout.Parent;
     int finalColumns=viewport.Width<830*viewport.DeviceDpi/96?1:2;
     if(CompactIsIconic(mainHandle)||(bool)pending.GetValue(root)||root.Bounds!=form.ClientRectangle||
       layout.ColumnCount!=finalColumns||(sameClient&&(layout.Bounds!=layoutBefore||layout.ColumnCount!=columns||restoreChanges!=0)))
      throw new Exception("Native restore did not settle at final geometry: pass="+pass+" pending="+pending.GetValue(root)+
       " client="+clientBefore+" -> "+form.ClientSize+" root="+rootBefore+" -> "+root.Bounds+" layout="+layoutBefore+" -> "+layout.Bounds+
       " columns="+columns+" -> "+layout.ColumnCount+" transitions="+string.Join(" | ",transitions));
     if((CompactWindowStyle(mainHandle,-20)&0x02000000)!=0)
      throw new Exception("Classic steady-state composition style changed");
     if(form.Handle!=mainHandle||timeline.Handle!=timelineHandle||fileList.Handle!=fileHandle)
      throw new Exception("Restore recreated native handles");
     lines.Add((sameClient?"Same-size native restore retained layout: ":"Native restore changed client size, final layout verified: ")+clientBefore+" -> "+form.ClientSize+" columns="+columns+" -> "+layout.ColumnCount);
     Capture(form,"COMPACT_restored_"+pass);
    }finally{layout.SizeChanged-=watch;layout.LocationChanged-=watch;}
   }
   tabs.SelectedIndex=1;Application.DoEvents();
   int initialCount=timeline.Items.Count;
   try{
    for(int i=0;i<30;i++)timeline.Items.Add(new ListViewItem(new[]{"00:00:00","Immersive timeline scroll fixture "+i}));
    timeline.Items[timeline.Items.Count-1].EnsureVisible();Application.DoEvents();
    if((CompactWindowStyle(timeline.Handle,-16)&0x00300000)!=0)
     throw new Exception("Immersive timeline shows a native scrollbar");
    Rectangle last=timeline.Items[timeline.Items.Count-1].Bounds;
    if(last.Top<0||last.Bottom>timeline.ClientSize.Height+2)
     throw new Exception("Immersive timeline cannot reveal latest row");
    CheckTimelineWheel(timeline,lines);
    Size timelineTestSize=form.Size;
    Point timelineTestLocation=form.Location;
    for(int pass=0;pass<12;pass++){
     int step=pass<6?pass+1:12-pass;
     form.Size=new Size(timelineTestSize.Width+step*27*form.DeviceDpi/96,
      timelineTestSize.Height+step*13*form.DeviceDpi/96);
     form.Location=new Point(timelineTestLocation.X+step*3,timelineTestLocation.Y+step*2);
     // Recreate interleaved task-progress list mutations and an attempted
     // native scrollbar style restore while the window is being dragged.
     timeline.Items.Add(new ListViewItem(new[]{"00:00:00","RIFE / TensorRT Warm Up / "+new string('X',180)+pass}));
     timeline.Items[timeline.Items.Count-1].EnsureVisible();
     CompactSetWindowStyle(timeline.Handle,-16,CompactWindowStyle(timeline.Handle,-16)|0x00300000);
     CheckTimelineChrome(timeline,"live update "+pass);
     Application.DoEvents();form.Update();Application.DoEvents();
     CheckTimelineChrome(timeline,"settled update "+pass);
    }
    form.Size=timelineTestSize;form.Location=timelineTestLocation;
    Application.DoEvents();form.Update();Application.DoEvents();
    if((CompactWindowStyle(timeline.Handle,-16)&0x00300000)!=0)
     throw new Exception("Restored timeline size shows a native scrollbar");
    timeline.Items[0].EnsureVisible();Application.DoEvents();
    if(timeline.Items[0].Bounds.Top<0||timeline.Items[0].Bounds.Bottom>timeline.ClientSize.Height+2)
     throw new Exception("Immersive timeline cannot reveal first row");
    lines.Add("PASS 12 live move/resize steps with active timeline mutations, forced scrollbar style and no non-client strips");
    timeline.Items[timeline.Items.Count-1].EnsureVisible();Application.DoEvents();
    last=timeline.Items[timeline.Items.Count-1].Bounds;
    if(last.Top<0||last.Bottom>timeline.ClientSize.Height+2)
     throw new Exception("Resized immersive timeline cannot reveal latest row");
    Capture(form,"COMPACT_immersive_timeline");
   }finally{while(timeline.Items.Count>initialCount)timeline.Items.RemoveAt(timeline.Items.Count-1);}
   lines.Add("PASS native minimize/restore retains root bounds, restores final geometry and preserves HWNDs; immersive timeline remains functional");
  }finally{tabs.SelectedIndex=0;CompactShowWindow(mainHandle,1);form.Size=previousSize;form.WindowState=previous;Application.DoEvents();}
 }
 private static void CheckCompactViewport(Form form,Type type,BindingFlags flags,List<string> lines){
  var viewport=(Panel)form.Controls.Find("COMPACT_MAIN_VIEWPORT",true)[0];
  var content=viewport.Controls.Find("COMPACT_MAIN_LAYOUT",false)[0];
  Size previous=form.Size;
  try{
   form.Size=form.MinimumSize;form.PerformLayout();Application.DoEvents();
   if(!viewport.AutoScroll||content.Width<content.MinimumSize.Width||content.Height<content.MinimumSize.Height)
    throw new Exception("Compact viewport squeezed its content");
   if(((TableLayoutPanel)content).ColumnCount!=1)
    throw new Exception("Compact minimum window did not stack settings groups");
   int x=Math.Max(0,content.Width-viewport.ClientSize.Width),y=Math.Max(0,content.Height-viewport.ClientSize.Height);
   if(x>2&&viewport.ClientSize.Width>=content.MinimumSize.Width)
    throw new Exception("Compact narrow layout introduced unnecessary horizontal scrolling");
   if((x>2&&!viewport.HorizontalScroll.Visible)||(y>2&&!viewport.VerticalScroll.Visible))
    throw new Exception("Compact viewport cannot reach overflow content");
   viewport.AutoScrollPosition=new Point(x,y);Application.DoEvents();
   if(-viewport.AutoScrollPosition.X<x-2||-viewport.AutoScrollPosition.Y<y-2)
    throw new Exception("Compact viewport did not reach far edge");
   Capture(form,"COMPACT_minimum_scrolled");
   viewport.AutoScrollPosition=Point.Empty;Application.DoEvents();
   Capture(form,"COMPACT_minimum_origin");
   var preview=(Control)type.GetField("encodePreviewPanel",flags).GetValue(form);
   var cancel=(Control)type.GetField("btnCancelTask",flags).GetValue(form);
   var status=(Control)type.GetField("lblStatus",flags).GetValue(form);
   var progress=(Control)type.GetField("progressRun",flags).GetValue(form);
   var start=(Control)type.GetField("btnStart",flags).GetValue(form);
   var output=(Control)type.GetField("btnOutputPreview",flags).GetValue(form);
   int footerGap=cancel.Left-progress.Right;
   if(Math.Abs(progress.Left-preview.Right-footerGap)>1||preview.Left<0||progress.Width<=0||progress.Right>cancel.Left||cancel.Right>start.Left||start.Right>output.Left||
       status.Width<100||status.Bottom>preview.Top||cancel.Top!=start.Top||start.Top!=output.Top||
       cancel.Bottom!=start.Bottom||start.Bottom!=output.Bottom||output.Bottom>=output.Parent.ClientSize.Height||
       progress.Top<start.Top||progress.Bottom>start.Bottom)
    throw new Exception("Compact footer alignment, progress order or bounds invalid");
   var tabs=(TabControl)type.GetField("mainTabs",flags).GetValue(form);
   tabs.SelectedIndex=1;Application.DoEvents();
   var timeline=(ListView)type.GetField("log",flags).GetValue(form);
   if(timeline.GridLines||!(bool)timeline.GetType().GetField("SuppressItemGrid",flags).GetValue(timeline))
    throw new Exception("Task timeline grid was not suppressed");
   if(timeline.BorderStyle!=BorderStyle.None||!(bool)timeline.GetType().GetField("ImmersiveTimeline",flags).GetValue(timeline))
    throw new Exception("Compact timeline immersive policy missing");
   var resource=form.Controls.Find("COMPACT_RESOURCE_MONITOR",true).Single();
   if(!tabs.TabPages[1].Contains(resource)||!tabs.TabPages[1].Contains(timeline))throw new Exception("Monitor controls misplaced");
   lines.Add("PASS Compact footer equal gaps and timeline border/grid disabled");
   var monitor=(Control)type.GetField("encodingMonitor",flags).GetValue(form);
   if(monitor.Height<7*(monitor.Font.Height+1)+4)
    throw new Exception("Compact log monitor height cannot display all seven rows");
   lines.Add("PASS Compact stacked settings viewport, scroll reach, footer and monitor geometry at actual DPI");
   tabs.SelectedIndex=0;Application.DoEvents();

   // CI may have only a 1024x768 desktop. Exercise the wide geometry in
   // the same live viewport without claiming a real wide-screen display test.
   var layout=(TableLayoutPanel)content;
   var originalControls=layout.Controls.Cast<Control>().ToArray();
   Control host=viewport.Parent;
   Size oldSize=viewport.Size; DockStyle oldDock=viewport.Dock; AnchorStyles oldAnchor=viewport.Anchor;
   host.SuspendLayout();
   try{
    viewport.AutoScrollPosition=Point.Empty;
    viewport.Dock=DockStyle.None;viewport.Anchor=AnchorStyles.Top|AnchorStyles.Left;
    int width=(int)Math.Ceiling(940.0*viewport.DeviceDpi/96.0),height=(int)Math.Ceiling(680.0*viewport.DeviceDpi/96.0);
    viewport.Size=new Size(width,height);viewport.PerformLayout();Application.DoEvents();
    if(layout.ColumnCount!=2||layout.RowCount!=1||layout.Controls.Count!=originalControls.Length||originalControls.Any(c=>c.Parent!=layout))
     throw new Exception("Compact wide logical viewport did not preserve its three original groups");
    foreach(Control group in originalControls)
     if(group.Width<=0||group.Height<=0||group.Right>layout.ClientSize.Width||group.Bottom>layout.ClientSize.Height)
      throw new Exception("Compact wide group lies outside its logical layout");
    var border=(PictureBox)type.GetField("picCompactBorder",flags).GetValue(form);
    var borderButton=(Control)type.GetField("btnFilmBorder",flags).GetValue(form);
    if(border.Height<=0||border.Width<=0||border.PointToScreen(Point.Empty).Y<borderButton.PointToScreen(new Point(0,borderButton.Height)).Y||
       border.Bottom>border.Parent.ClientSize.Height||
       Math.Abs(border.Width*9-border.Height*16)>16)
     throw new Exception("Compact border preview does not fit the reserved space: border="+border.Bounds+" parent="+border.Parent.ClientRectangle+" button="+borderButton.PointToScreen(new Point(0,borderButton.Height))+" actual="+border.PointToScreen(Point.Empty));
    var advanced=(Control)type.GetField("btnGpuAdvancedPreview",flags).GetValue(form);
    if(layout.Controls.Find("COMPACT_RESOURCE_MONITOR",true).Length!=0||advanced.Height<=0)
     throw new Exception("Resource monitor remained on the encoding settings page");
    var speed=(Control)type.GetField("cmbSpeed",flags).GetValue(form);
    var shortcut=layout.Controls.Find("ENCODER_SPEED_SHORTCUT",true)[0];
    if(Math.Abs(speed.Height-shortcut.Height)>1||Math.Abs(speed.PointToScreen(Point.Empty).Y-shortcut.PointToScreen(Point.Empty).Y)>2)
     throw new Exception("Compact shortcut and combo vertical alignment differs");
    var frame=(Control)type.GetField("cmbFrameMode",flags).GetValue(form);
    var subtitle=(Control)type.GetField("btnSubtitle",flags).GetValue(form);
    if(frame.Height!=subtitle.Height||frame.PointToScreen(Point.Empty).Y!=subtitle.PointToScreen(Point.Empty).Y)
     throw new Exception("Subtitle button is not aligned with its editor");
    var plate=(Control)type.GetField("cmbGrainPlate",flags).GetValue(form);
    var refresh=layout.Controls.Find("COMPACT_GRAIN_PLATE_REFRESH",true);
    if(plate==null||refresh.Length!=1||plate.Height!=refresh[0].Height||plate.PointToScreen(Point.Empty).Y!=refresh[0].PointToScreen(Point.Empty).Y)
     throw new Exception("Grain Plate refresh button is not aligned with its editor");
    string[][] edges={
     new[]{"cmbContainer","cmbFps","cmbDeint","qtgmcShortcut","btnPreprocess","btnFilmBorder","btnSubtitle"},
     new[]{"cmbRecentLut","cmbFavoriteLut","btnColorCorrection","cmbGrainMode","btnGpuAdvancedPreview"}
    };
    foreach(var group in edges){
     var positions=group.Select(name=>(Control)type.GetField(name,flags).GetValue(form))
       .Select(control=>control.PointToScreen(new Point(control.Width,0)).X).ToArray();
     if(positions.Max()-positions.Min()>Math.Max(2,viewport.DeviceDpi/48))
      throw new Exception("Compact right edge mismatch: "+string.Join(", ",group.Zip(positions,(name,edgeX)=>name+"="+edgeX)));
    }
    lines.Add("PASS Compact shortcut, subtitle, grain refresh geometry and common right edges");
    using(var bitmap=new Bitmap(viewport.Width,viewport.Height)){
     viewport.DrawToBitmap(bitmap,new Rectangle(Point.Empty,viewport.Size));
     bitmap.Save(Path.Combine(visualDirectory,"COMPACT_wide_logical_viewport.png"),ImageFormat.Png);
    }
    Record(viewport,"COMPACT_wide_logical_viewport");
    lines.Add("PASS logical wide viewport reflow preserves all existing groups; physical wide-screen and high DPI remain unverified");
   }finally{
    viewport.AutoScrollPosition=Point.Empty;viewport.Size=oldSize;viewport.Anchor=oldAnchor;viewport.Dock=oldDock;
    host.ResumeLayout(true);viewport.PerformLayout();Application.DoEvents();
   }
  }finally{viewport.AutoScrollPosition=Point.Empty;form.Size=previous;form.PerformLayout();Application.DoEvents();}
 }
#endif
 private static void Capture(Form form,string name){
  form.Refresh();Application.DoEvents();
  using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,form.Size));bitmap.Save(Path.Combine(visualDirectory,name+".png"),ImageFormat.Png);}
  Record(form,name);
 }
 private static void Record(Control control,string surface){
  metrics.Add(string.Join(",",new[]{Csv(surface),Csv(control.Name),Csv(control.GetType().Name),control.Left.ToString(),control.Top.ToString(),control.Width.ToString(),control.Height.ToString(),Csv(control.Text)}));
  foreach(Control child in control.Controls)Record(child,surface);
 }
 private static string Csv(string text){return "\""+(text??"").Replace("\"","\"\"").Replace("\r"," ").Replace("\n"," ")+"\"";}

}
