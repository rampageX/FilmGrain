// Real FGS preparation and execution through the existing test-only adapter.
using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;

public static class MvuProductionAudit {
    const BindingFlags S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static object Call(string method,params object[] args) {
        return typeof(MediaCompatibilityAudit).GetMethod(method,S).Invoke(null,args);
    }
    static object Read(object o,string name){return Call("Read",o,name);}
    static void Set(object o,string name,object v){Call("Set",o,name,v);}
    static void Need(bool ok,string error){if(!ok)throw new InvalidOperationException(error);}
    public static void Run(string exe,string root,string input,string ffmpeg,string mode,string options,bool reject) {
        var state=new Dictionary<string,string>{
            {"FG_MODE",mode},{"FG_SVP_INTERPOLATE","1"},{"FG_INTERPOLATION_ENGINE","MVUTENSILS"},
            {"FG_CPU_X265_PRESET","fast"},{"FG_CPU_SVT_PRESET","10"},
            {"FG_INTERPOLATION_TARGET_FPS","2x"},{"FG_FPS_MODE","AUTO"},{"FG_MVU_OPTIONS",options},
            {"FG_SVP_SPEED","INVALID_UNUSED_SVP_OPTION"},{"FG_FRUC_USE_MAIN_FFMPEG","1"}
        };
        bool nvenc=mode=="AV1"||mode=="HEVC"||mode=="H264";
        object caps=nvenc?Call("Detect",exe,root,ffmpeg,null):null;
        if(nvenc){
            string cap=mode=="HEVC"?"HevcAvailable":mode=="AV1"?"Av1Available":"H264Available";
            if(!(bool)Read(caps,cap)){Console.WriteLine("NOT_RUN="+mode+" hardware unsupported");return;}
        }
        object req=Call("Prepare",exe,root,input,ffmpeg,"MKV",nvenc?mode:"X264",false,caps,state,null);
        bool started=false;
        try{
            int count=0;
            foreach(object stage in (System.Collections.IEnumerable)Read(req,"DirectStages")){
                string producer=Convert.ToString(Read(stage,"PipeProducerArguments"));
                if(producer.Length==0)continue;
                Need(producer.Contains("FilmGrain_MVUtensils.vpy")&&producer.Contains("verify_clock=1")&&!producer.Contains("svpflow"),"Wrong production producer");
                Need(producer.Contains("mvu_interpolate="+(options.Contains("\"interpolate\": \"false\"")?"false":"true")),"Frozen producer option missing");
                Console.WriteLine("PRODUCER="+producer);count++;
            }
            Need(count>0,"Missing real production pipe");
            using(var core=(IDisposable)Call("New","BridgeExecutionCore")){
                var evt=core.GetType().GetEvent("LogLine",I);
                var handler=(Delegate)Call("Handler",evt,(Action<object>)delegate(object v){Console.WriteLine(Read(v,"Line"));});
                evt.AddEventHandler(core,handler);
                try{
                    started=true;
                    object result=Read(Call("WaitCore",core,new object[]{req},nvenc?600:180),"Result");
                    int code=Convert.ToInt32(Read(result,"ExitCode"));
                    Console.WriteLine("RESULT="+code+"|"+Read(result,"Cancelled")+"|"+Read(result,"Exception"));
                    var files=(IList<string>)Read(req,"OutputFiles");
                    Need(reject?code!=0&&!File.Exists(files[0]):code==0&&File.Exists(files[0]),"Unexpected publication or failed production route");
                }finally{evt.RemoveEventHandler(core,handler);}
            }
        }finally{
            if(!started){
                MethodInfo cleanup=(MethodInfo)Call("Static","BridgeExecutionCore","CleanupTemporaryFiles",1);
                cleanup.Invoke(null,new[]{req});
            }
        }
    }
}
