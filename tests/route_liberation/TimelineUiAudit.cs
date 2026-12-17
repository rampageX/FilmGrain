using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
internal static class TimelineUiAudit {
    const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static void Require(bool ok,string reason){if(!ok)throw new InvalidOperationException(reason);}
    static object Field(object o,string name){return o.GetType().GetField(name,I).GetValue(o);}
    static void Set(object o,string name,object value){o.GetType().GetField(name,I).SetValue(o,value);}
    static object Call(object o,string name,params object[] args){
        foreach(var m in o.GetType().GetMethods(I))if(m.Name==name&&m.GetParameters().Length==args.Length)return m.Invoke(o,args);
        throw new MissingMethodException(name);
    }
    static object Make(Assembly asm,string name,params object[] args){
        return Activator.CreateInstance(asm.GetType("FilmGrainStudioPreview."+name,true),I,null,args,null);
    }
    static object Event(Assembly asm,int stage,string text,bool progress,int amount,bool metrics){
        return Make(asm,"BridgeProgressEventArgs",progress,amount,metrics,metrics?"45.6":"",metrics?"1.9":"",metrics?"00:03":"",stage>0,stage,3,text);
    }
    [STAThread] static int Main(string[] args){
        try{
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            var asm=Assembly.LoadFrom(Path.GetFullPath(args[0]));
            string root=Path.Combine(Path.GetTempPath(),"FGS Timeline & ( ) ^ % ! "+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            Environment.SetEnvironmentVariable("FGS_AUTOMATION","1");
            using(var main=(Form)Make(asm,"MainForm",true)){
                var list=(ListView)Field(main,"log");
                Require(list.View==View.Details&&list.Columns.Count==2,"timeline layout");
                Require((bool)Field(list,"UseItemColors"),"semantic color drawing not enabled");
                object taskLog=Make(asm,"FullLogFileCore",root,"Task",100);
                Set(main,"taskLog",taskLog);
                Call(main,"BeginTimelinePreparation",2);
                var task=Make(asm,"BridgeTaskRequest");
                var req=Make(asm,"BridgeExecutionRequest");
                req.GetType().GetProperty("InputFiles").SetValue(req,new List<string>{Path.Combine(root,"sample.mkv")},null);
                task.GetType().GetProperty("ExecutionRequest").SetValue(task,req,null);
                task.GetType().GetProperty("QueueIndex").SetValue(task,1,null);
                task.GetType().GetProperty("QueueTotal").SetValue(task,2,null);
                Call(main,"StartTimelineItem",task);
                var stage1=Event(asm,1,"Read source",true,0,false);
                var stage2=Event(asm,2,"Encode video",true,166,false);
                var stage3=Event(asm,3,"Mux output",true,333,false);
                // Actual stage event callback posts every unique phase, independent of the metrics timer.
                IntPtr handle=main.Handle;
                Call(main,"OnBridgeExecutionProgressChanged",null,stage1);
                Call(main,"OnBridgeExecutionProgressChanged",null,stage1);
                Call(main,"OnBridgeExecutionProgressChanged",null,stage2);
                Call(main,"OnBridgeExecutionProgressChanged",null,stage3);
                Application.DoEvents();
                string visible=(string)Call(main,"TimelineText");
                Require(visible.Contains("Read source")&&visible.Contains("Encode video")&&visible.Contains("Mux output"),"short phase history missing");
                Require(visible.IndexOf("Read source")==visible.LastIndexOf("Read source"),"duplicate phase row");
                Require(visible.IndexOf("Read source")<visible.IndexOf("Encode video")&&visible.IndexOf("Encode video")<visible.IndexOf("Mux output"),"phase order");
                var metric=Event(asm,0,"",true,400,true);
                Call(main,"RefreshTimelineProgress",metric,metric);
                int count=list.Items.Count;
                Require(((string)Call(main,"TimelineText")).Contains("40.0%"),"real progress event not shown");
                var next=Event(asm,0,"",true,490,true);
                Call(main,"RefreshTimelineProgress",next,next);
                Require(list.Items.Count==count,"progress appended a row");
                Set(main,"timelineUpdatedAt",Stopwatch.GetTimestamp()-Stopwatch.Frequency*2);
                Call(main,"RefreshTimelineProgress",null,null);
                Require(list.Items.Count==count&&((string)Call(main,"TimelineText")).Contains("49.0%"),"progress not updated in place");
                Type stream=asm.GetType("FilmGrainStudioPreview.BridgeLogStream",true);
                foreach(string kind in new[]{"StandardOutput","StandardError","System"}){
                    object line=Make(asm,"BridgeLogLineEventArgs",Enum.Parse(stream,kind),"RAW_TOOL_SENTINEL_"+kind);
                    Call(main,"OnBridgeExecutionLogLine",null,line);
                }
                Require(!((string)Call(main,"TimelineText")).Contains("RAW_TOOL_SENTINEL"),"tool output visible");
                var success=Make(asm,"BridgeExecutionResult",0,false,null);
                Call(main,"FinishTimelineItem",task,success);
                Require(list.Items[list.Items.Count-1].ForeColor.ToArgb()==Color.FromArgb(42,137,82).ToArgb(),"success color");
                task.GetType().GetProperty("QueueIndex").SetValue(task,2,null);
                Call(main,"StartTimelineItem",task);
                Call(main,"RecordTimelineStage",stage1);
                Call(main,"FinishTimelineItem",task,Make(asm,"BridgeExecutionResult",7,false,null));
                Require(list.Items[list.Items.Count-1].ForeColor.ToArgb()==Color.FromArgb(189,42,42).ToArgb(),"failure color");
                Call(main,"StartTimelineItem",task);
                Call(main,"FinishTimelineItem",task,Make(asm,"BridgeExecutionResult",-1,true,null));
                Require(list.Items[list.Items.Count-1].ForeColor.ToArgb()==Color.FromArgb(150,112,0).ToArgb(),"cancel color");
                ((IDisposable)taskLog).Dispose();
                string path=(string)taskLog.GetType().GetProperty("FilePath").GetValue(taskLog,null);
                byte[] before=File.ReadAllBytes(path);
                string disk=File.ReadAllText(path);
                Require(disk.Contains("[stdout] RAW_TOOL_SENTINEL_StandardOutput")&&disk.Contains("[stderr] RAW_TOOL_SENTINEL_StandardError")&&disk.Contains("[runner] RAW_TOOL_SENTINEL_System"),"raw log lost");
                Call(main,"ClearTimelineRows");
                Require(list.Items.Count==0&&((string)Call(main,"TimelineText")).Length==0,"clear summary");
                Require(Convert.ToBase64String(before)==Convert.ToBase64String(File.ReadAllBytes(path)),"clear touched raw log");
                Set(main,"taskLog",null);
                Console.WriteLine("PASS actual event ordering, deduplication, rate-limited progress, outcome colors, raw log isolation and clear");
            }
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
