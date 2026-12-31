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
        Run(exe,root,input,ffmpeg,mode,options,reject,null,false);
    }
    public static void Run(string exe,string root,string input,string ffmpeg,string mode,string options,bool reject,string special,bool planOnly) {
        Run(exe,root,input,ffmpeg,mode,options,reject,special,planOnly,null,null);
    }
    public static void Run(string exe,string root,string input,string ffmpeg,string mode,string options,bool reject,string special,bool planOnly,string grainMode,string grainTable) {
        var state=new Dictionary<string,string>{
            {"FG_MODE",mode},{"FG_SVP_INTERPOLATE","1"},{"FG_INTERPOLATION_ENGINE","MVUTENSILS"},
            {"FG_CPU_X265_PRESET","fast"},{"FG_CPU_SVT_PRESET","10"},
            {"FG_INTERPOLATION_TARGET_FPS","2x"},{"FG_FPS_MODE","AUTO"},{"FG_MVU_OPTIONS",options},
            {"FG_SVP_SPEED","INVALID_UNUSED_SVP_OPTION"},{"FG_FRUC_USE_MAIN_FFMPEG","1"}
        };
        if(!string.IsNullOrEmpty(special)){state["FG_FRUC_USE_MAIN_FFMPEG"]="0";state["FG_FRUC_FFMPEG_PATH"]=special;}
        if(!string.IsNullOrEmpty(grainMode)){
            Need(mode=="SVT","External grain requires SVT");
            state["FG_GRAIN_ENABLED"]="1";state["FG_GRAIN_ENGINE"]="AV1_METADATA";
            state["FG_AV1_GRAIN_MODE"]=grainMode;state["FG_AV1_GRAIN_STRENGTH"]="100";
            state["FG_AV1_FORMAT"]="1";state["FG_AV1_STOCK"]="1";
            state["FG_AV1_ISO"]="1600";state["FG_AV1_CHROMA"]="0";
            if(grainMode=="TABLE")state["FG_AV1_GRAIN_TABLE"]=grainTable;
        }
        bool nvenc=mode=="AV1"||mode=="HEVC"||mode=="H264";
        object caps=null;
        if(nvenc&&planOnly){
            typeof(MediaCompatibilityAudit).GetField("asm",S).SetValue(null,Assembly.LoadFrom(exe));
            caps=Call("New","HardwareCapabilitySnapshot");
            Set(caps,"Ready",true);Set(caps,"GpuName","NVIDIA GPU");
            Set(caps,"Av1SplitEncodeMaxEngines",1);Set(caps,"HevcSplitEncodeMaxEngines",1);
            foreach(string prefix in new[]{"H264","Hevc","Av1"})
                foreach(string suffix in new[]{"Available","BFrames","BReference","Lookahead","SpatialAq","TemporalAq","MultipassQres"})
                    Set(caps,prefix+suffix,true);
        }else if(nvenc)caps=Call("Detect",exe,root,ffmpeg,null);
        if(nvenc){
            string cap=mode=="HEVC"?"HevcAvailable":mode=="AV1"?"Av1Available":"H264Available";
            if(!(bool)Read(caps,cap)){Console.WriteLine("NOT_RUN="+mode+" hardware unsupported");return;}
        }
        object req=Call("Prepare",exe,root,input,ffmpeg,"MKV",nvenc?mode:"X264",false,caps,state,string.IsNullOrEmpty(special)?null:special);
        bool started=false;
        try{
            int count=0;
            var read=(MethodInfo)Call("Static","MvuBackendCore","Read",1);
            var parsed=(Dictionary<string,string>)read.Invoke(null,new object[]{options});
            foreach(object stage in (System.Collections.IEnumerable)Read(req,"DirectStages")){
                string producer=Convert.ToString(Read(stage,"PipeProducerArguments"));
                if(producer.Length==0)continue;
                Need(producer.Contains("FilmGrain_MVUtensils.vpy")&&producer.Contains("verify_clock=1")&&!producer.Contains("svpflow"),"Wrong production producer");
                Need(producer.Contains("mvu_interpolate="+parsed["interpolate"]),"Frozen producer option missing");
                Console.WriteLine("PRODUCER="+producer);count++;
            }
            Need(count>0,"Missing real production pipe");
            var environment=(IDictionary<string,string>)Read(req,"Environment");
            string privateProfile;
            Need(environment.TryGetValue("APPDATA",out privateProfile)&&
                 string.Equals(privateProfile,Path.Combine(root,"_OpenSVPFlow","_UserConfig"),StringComparison.OrdinalIgnoreCase),
                 "Prepared MVUtensils producer lost private APPDATA");
            if(!string.IsNullOrEmpty(grainMode)){
                Need(count==1,"SVT parameter grain must encode the MVUtensils stream exactly once");
                Need(Convert.ToString(Read(req,"ExecutionNotice")).Contains("external "+grainMode+" /"),"Wrong SVT grain route");
                Console.WriteLine("PRIVATE_APPDATA_PRESERVED="+privateProfile);
            }
            if(planOnly){Console.WriteLine("PLAN_ONLY_PASS="+mode);return;}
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
