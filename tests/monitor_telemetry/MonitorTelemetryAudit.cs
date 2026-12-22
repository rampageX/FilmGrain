using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.IO;

internal static class MonitorTelemetryAudit
{
    const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static Type panelType,stageType,sourceType,streamType,eventType,requestType;
    static object panel;
    static int passed;
    static void Need(bool ok,string what)
    {
        if(!ok)throw new Exception(what);
        passed++;Console.WriteLine("PASS "+what);
    }
    static double Value(string name){return (double)panelType.GetField(name,I).GetValue(panel);}
    static IList History(){return (IList)panelType.GetField("history",I).GetValue(panel);}
    static bool Near(string field,double value){return Math.Abs(Value(field)-value)<0.000001;}
    static object Stage(string source)
    {
        var obj=Activator.CreateInstance(stageType,true);
        stageType.GetProperty("TelemetrySource",I).SetValue(obj,Enum.Parse(sourceType,source),null);
        return obj;
    }
    static void Emit(object stage,string text,string stream="StandardError",bool begin=false)
    {
        var data=Activator.CreateInstance(eventType,new object[]{Enum.Parse(streamType,stream),text,stage,begin});
        panelType.GetMethod("Feed").Invoke(panel,new[]{data});
    }
    static void Begin(object stage){Emit(stage,"[Monitor] source", "System",true);}
    static void Block(object stage,string bytes,string clock,string end="continue")
    {
        Emit(stage,"frame=100");Emit(stage,"fps=50.00");Emit(stage,"stream_0_0_q=22.0");
        if(bytes!=null)Emit(stage,"total_size="+bytes);
        if(clock!=null)Emit(stage,"out_time="+clock);
        Emit(stage,"speed=2.0x");Emit(stage,"progress="+end);
    }
    static void Start(string mode="HEVC",bool copy=false,double fps=0)
    {
        var dict=new Dictionary<string,string>{{"FG_MODE",mode}};
        var req=Activator.CreateInstance(requestType,true);
        requestType.GetProperty("Environment",I).SetValue(req,dict,null);
        requestType.GetField("TrueHdrSourceFps",I).SetValue(req,fps);
        panelType.GetMethod("StartTask").Invoke(panel,new[]{(object)dict,copy,req});
    }
    [STAThread]
    static int Main(string[] args)
    {
        try {
            var app=Assembly.LoadFrom(Path.GetFullPath(args[0]));
            Func<string,Type> t=n=>app.GetType("FilmGrainStudioPreview."+n,true);
            panelType=t("EncodingMonitorPanel");stageType=t("BridgeExecutionStage");
            sourceType=t("BridgeTelemetrySource");streamType=t("BridgeLogStream");eventType=t("BridgeLogLineEventArgs");requestType=t("BridgeExecutionRequest");
            panel=Activator.CreateInstance(panelType,new object[]{true});
            var render=Stage("None");var encode=Stage("Muxed");var mux=Stage("None");var packets=Stage("VideoPackets");var nvenc=Stage("Nvenc");
            Start();Begin(render);
            Block(render,"1000000000","00:00:02.000","end");
            Need(Near("average",-1)&&History().Count==0,"FFV1 4000 Mbps preprocess and early completion excluded");
            Begin(encode);
            Emit(encode,"total_size=1250000");
            Emit(null,"total_size=999999999");Emit(null,"out_time=00:00:00.010");Emit(null,"progress=end");
            Emit(render,"out_time=00:00:00.010");Emit(render,"progress=end");
            Emit(encode,"out_time=00:00:01.000");Emit(encode,"progress=continue");
            Need(Near("average",10000)&&Near("bytes",1250000),"interleaved producer and prior-stage logs cannot complete encoder block");
            Block(encode,"2500000","00:00:02.000");
            Need(Near("average",10000)&&Near("current",10000)&&Near("peak",10000)&&History().Count==1&&(double)History()[0]==10000,"average/interval/peak/curve share encoder timeline");
            Block(encode,"N/A","00:00:03.000");Block(encode,"3750000",null);
            Need(Near("bytes",2500000)&&Near("seconds",2)&&History().Count==1,"incomplete or unavailable progress blocks do not borrow stale data");
            Begin(mux);
            Block(mux,"2000000000","00:00:00.100","end");
            Block(encode,"3000000000","00:00:03.000","end");
            Need(Near("average",10000)&&Near("peak",10000)&&History().Count==1,"grain injection/remux and late encoder log preserve final snapshot");
            Start();Begin(encode);Block(encode,"1000000000","00:00:02.000");Block(encode,"2000000000","00:00:04.000");
            Need(Near("average",4000000)&&Near("peak",4000000),"legitimate high bitrate is not clipped");
            Block(encode,"2100000000","00:00:00.100");
            Need(Near("average",-1)&&Near("current",-1)&&History().Count==0,"clock rollback rebases both counters");
            Block(encode,"2101250000","00:00:01.100");
            Need(Near("average",10000)&&Near("peak",10000),"rollback interval resumes using new epoch");
            Block(encode,"100000","00:00:00.200");
            Need(Near("average",-1)&&History().Count==0,"counter reset starts a clean epoch");
            Block(encode,"1350000","00:00:01.200");
            Need(Near("average",10000)&&Near("current",10000),"counter reset recovers");
            var second=Stage("Muxed");Begin(second);
            Need(Near("average",-1)&&History().Count==0,"new final encoder starts fresh");
            Block(second,"N/A","N/A");
            Need(Near("average",-1)&&Near("current",-1),"unavailable bitrate remains unset");
            Start("SVT");Begin(packets);Block(packets,"999999999","00:00:01.000");
            Emit(null,"FGS_VIDEO_PACKET 0 1/1 1000000 8000000","StandardOutput");
            Emit(packets,"FGS_VIDEO_PACKET 0 1/1 1000000 8000000","StandardOutput");
            Emit(packets,"FGS_VIDEO_PACKET 1 1/1 1000000 8000000","StandardOutput");
            Need(Near("bytes",2000000)&&Near("average",8000)&&Near("peak",8000),"SVT video packets exclusively own bitrate");
            Begin(mux);Block(mux,"999999999","00:00:00.010");
            Need(Near("average",8000),"SVT metadata stages retain video-only snapshot");
            Start("TrueHDR AV1",false,60);Begin(nvenc);
            Emit(null,"60 frames: 120.0 fps, 4000000.0 kbps");
            Block(nvenc,"999999999","00:00:01.000");
            Need(Near("average",-1),"enhancement rejects raw producer and FFmpeg counters");
            Emit(nvenc,"60 frames: 120.0 fps, 8000.0 kbps");
            Emit(nvenc,"120 frames: 120.0 fps, 8000.0 kbps");
            Need(Near("average",8000)&&Near("peak",8000)&&Near("seconds",2),"enhancement NVEncC consumer estimate preserved");
            Start("AV1",true);Begin(mux);Block(mux,"999999999","00:00:00.010");
            Need(Near("average",-1)&&History().Count==0,"stream copy without encoding has no encoder bitrate");
            Console.WriteLine("PASS total="+passed);
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
        finally {if(panel!=null)((IDisposable)panel).Dispose();}
    }
}
