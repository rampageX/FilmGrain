// Real production preparation, media probe and execution. Test-only adapter.
using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Threading;

public static class MediaCompatibilityAudit {
    const BindingFlags S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static Assembly asm;
    static Type T(string n){return asm.GetType("FilmGrainStudioPreview."+n,true);}
    static object New(string n){return Activator.CreateInstance(T(n),true);}
    static MethodInfo Static(string type,string method,int count){
        foreach(MethodInfo m in T(type).GetMethods(S))
            if(m.Name==method && m.GetParameters().Length==count)return m;
        throw new MissingMethodException(type,method);
    }
    static MethodInfo Instance(object o,string method,int count){
        foreach(MethodInfo m in o.GetType().GetMethods(I))
            if(m.Name==method && m.GetParameters().Length==count)return m;
        throw new MissingMethodException(o.GetType().FullName,method);
    }
    static object Read(object o,string n){
        PropertyInfo p=o.GetType().GetProperty(n,I);
        if(p!=null)return p.GetValue(o,null);
        FieldInfo f=o.GetType().GetField(n,I);
        if(f!=null)return f.GetValue(o);
        throw new MissingMemberException(o.GetType().FullName,n);
    }
    static void Set(object o,string n,object value){
        PropertyInfo p=o.GetType().GetProperty(n,I);
        if(p!=null){p.SetValue(o,value,null);return;}
        FieldInfo f=o.GetType().GetField(n,I);
        if(f!=null){f.SetValue(o,value);return;}
        throw new MissingMemberException(o.GetType().FullName,n);
    }
    static Delegate Handler(EventInfo evt,Action<object> callback){
        MethodInfo invoke=evt.EventHandlerType.GetMethod("Invoke");
        ParameterInfo[] args=invoke.GetParameters();
        var p=new ParameterExpression[args.Length];
        for(int i=0;i<args.Length;i++)p[i]=Expression.Parameter(args[i].ParameterType,"arg"+i);
        return Expression.Lambda(evt.EventHandlerType,
            Expression.Invoke(Expression.Constant(callback),Expression.Convert(p[p.Length-1],typeof(object))),p).Compile();
    }
    static object WaitCore(object core,object[] args,int seconds){
        using(var done=new ManualResetEvent(false)){
            object result=null;
            EventInfo evt=core.GetType().GetEvent("Completed",I);
            Delegate h=Handler(evt,delegate(object v){result=v;done.Set();});
            evt.AddEventHandler(core,h);
            try{
                Instance(core,"Start",args.Length).Invoke(core,args);
                if(!done.WaitOne(TimeSpan.FromSeconds(seconds))){
                    Instance(core,"Cancel",0).Invoke(core,null);
                    if(!done.WaitOne(TimeSpan.FromSeconds(30)))throw new TimeoutException("Cancellation timeout");
                    throw new TimeoutException("Production core timed out");
                }
                return result;
            }finally{evt.RemoveEventHandler(core,h);}
        }
    }
    static object Prepare(string exe,string root,string input,string ffmpeg,string container){
        Console.OutputEncoding=new System.Text.UTF8Encoding(false);
        asm=Assembly.LoadFrom(exe);
        root=Path.GetFullPath(root);
        input=Path.GetFullPath(input);
        string prefix=root.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        if(!input.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Source must be isolated");
        string ffprobe=Path.Combine(Path.GetDirectoryName(ffmpeg),"ffprobe.exe");
        string config=Path.Combine(root,"FilmGrain_Config.ini");
        if(File.Exists(config))throw new IOException("Expected fresh root");
        File.WriteAllText(config,"FFMPEG_DIR="+Path.GetDirectoryName(ffmpeg)+"\r\n");
        object media;
        using(var probe=(IDisposable)New("MediaProbeCore")){
            object result=WaitCore(probe,new object[]{input,ffprobe},90);
            media=Read(result,"Info");
            if(media==null||!(bool)Read(media,"HasVideo"))throw new InvalidOperationException("Probe failed: "+Read(result,"FailureMessage"));
        }
        Console.WriteLine("PROBE="+Read(media,"VideoCodec")+"|"+Read(media,"VideoStreamCount")+"|"+Read(media,"Width")+"|"+Read(media,"Height"));
        var state=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
            {"FG_MODE","X264"},{"FG_GRAIN_ENABLED","0"},{"FG_GRAIN_ENGINE","PROCEDURAL"},
            {"FG_SPEED","FAST"},{"FG_CONTAINER",container},{"FG_FPS_MODE","SOURCE"},
            {"FG_BITRATE","1000"},{"FG_BITRATE_MODE","MANUAL"},{"FG_DEINTERLACE","OFF"},{"FG_HDR_POLICY","AUTO"},
            {"FG_RESIZE_MODE","OFF"},{"FG_AUDIO_MODE","COPY"},{"FG_AUDIO_BITRATE","256"},
            {"FG_FILM_BORDER_MODE","OFF"},{"FG_X264_PASS_MODE","VBR1"},{"FG_X264_PRESET","faster"},
            {"FG_SVP_INTERPOLATE","0"},{"FG_GPU_DECODE","0"},{"FG_OUTPUT_MODE","CUSTOM"},
            {"FG_OUTPUT_CUSTOM_DIR",Path.Combine(root,"output")},{"FG_TEMP_MODE","CUSTOM"},{"FG_TEMP_CUSTOM_DIR",Path.Combine(root,"temp")}
        };
        object[] args={root,input,media,state,null,false,null,""};
        if(!(bool)Static("NativeExecutionPreparationCore","TryPrepare",8).Invoke(null,args))
            throw new InvalidOperationException("Production preparation failed: "+args[7]);
        object req=Read(args[6],"ExecutionRequest");
        try{
            string output=((IList<string>)Read(req,"OutputFiles"))[0];
            if(!Path.GetFullPath(output).StartsWith(prefix,StringComparison.OrdinalIgnoreCase)||File.Exists(output))
                throw new IOException("Output is not new, isolated file");
            Console.WriteLine("PLAN="+Read(req,"ExecutionNotice"));
            Console.WriteLine("OUTPUT="+output);
            Set(req,"SkipPreviewSpool",true);
            return req;
        }catch{Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});throw;}
    }
    static void PrintResult(string prefix, object result){
        Console.WriteLine(prefix+Read(result,"ExitCode")+"|"+Read(result,"Cancelled")+"|"+Read(result,"Exception"));
        Console.WriteLine(prefix+"WARNING="+Read(result,"HasMediaWarning"));
    }
    public static void Run(string exe,string root,string input,string ffmpeg,string container, bool strict, bool rejectValidation){
        object req=Prepare(exe,root,input,ffmpeg,container);
        bool started=false;
        try{
            Console.WriteLine("STAGING="+Read(req,"PreviewFinalStagingPath"));
            if(rejectValidation)Set(req,"PostRunValidation",(Func<string>)delegate{return "Synthetic post-validation failure for cleanup regression";});
            if(strict){
                // Test-only fault injection, never a production argument change.
                foreach(object stage in (System.Collections.IEnumerable)Read(req,"DirectStages")){
                    object st=stage;Action prior=(Action)Read(st,"PreparedObserver");
                    Set(st,"PreparedObserver",(Action)delegate{
                        if(prior!=null)prior();
                        Set(st,"DirectArguments","-xerror "+Read(st,"DirectArguments"));
                    });
                }
            }
            using(var core=(IDisposable)New("BridgeExecutionCore")){
                EventInfo evt=core.GetType().GetEvent("LogLine",I);
                Delegate handler=Handler(evt,delegate(object v){Console.WriteLine(Read(v,"Line"));});
                evt.AddEventHandler(core,handler);
                try{
                    started=true;
                    object result=Read(WaitCore(core,new[]{req},120),"Result");
                    Console.WriteLine("RESULT="+Read(result,"ExitCode")+"|"+Read(result,"Cancelled")+"|"+Read(result,"Exception"));
                    Console.WriteLine("WARNING="+Read(result,"HasMediaWarning"));
                }finally{evt.RemoveEventHandler(core,handler);}
            }
        }finally{if(!started)Static("BridgeExecutionCore","CleanupTemporaryFiles",1).Invoke(null,new[]{req});}
    }
    public static void RunQueue(string exe,string root,string first,string second,string ffmpeg){
        object a=Prepare(exe,Path.GetDirectoryName(first),first,ffmpeg,"MP4");
        object b=Prepare(exe,Path.GetDirectoryName(second),second,ffmpeg,"MP4");
        Type taskType=T("BridgeTaskRequest");
        System.Collections.IList tasks=(System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(taskType));
        foreach(object req in new[]{a,b}){object task=New("BridgeTaskRequest");Set(task,"ExecutionRequest",req);tasks.Add(task);}
        using(var core=(IDisposable)New("BridgeTaskCoordinator"))
        using(var done=new ManualResetEvent(false)){
            EventInfo log=core.GetType().GetEvent("LogLine",I),item=core.GetType().GetEvent("ItemCompleted",I),completed=core.GetType().GetEvent("Completed",I);
            Delegate lh=Handler(log,delegate(object v){Console.WriteLine(Read(v,"Line"));});
            Delegate ih=Handler(item,delegate(object v){PrintResult("ITEM=",Read(v,"Result"));});
            object final=null;
            Delegate ch=Handler(completed,delegate(object v){final=Read(v,"Result");done.Set();});
            log.AddEventHandler(core,lh);item.AddEventHandler(core,ih);completed.AddEventHandler(core,ch);
            try{
                Instance(core,"StartQueue",1).Invoke(core,new object[]{tasks});
                if(!done.WaitOne(TimeSpan.FromSeconds(180))){Instance(core,"Cancel",0).Invoke(core,null);done.WaitOne(TimeSpan.FromSeconds(30));throw new TimeoutException("Queue timed out");}
                PrintResult("QUEUE=",final);
            }finally{log.RemoveEventHandler(core,lh);item.RemoveEventHandler(core,ih);completed.RemoveEventHandler(core,ch);}
        }
    }
}