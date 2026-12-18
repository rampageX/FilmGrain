param([string]$Exe=(Join-Path $PSScriptRoot '..\..\FilmGrain_Studio.exe'))
$ErrorActionPreference='Stop'
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
public static class ZeroCopyAudit {
    const BindingFlags B=BindingFlags.NonPublic|BindingFlags.Static;
    const BindingFlags I=BindingFlags.NonPublic|BindingFlags.Instance;
    static MethodInfo plan,probe;
    static void Must(bool b,string m){if(!b)throw new Exception(m);}
    static object Field(object o,string k){return o.GetType().GetField(k,I).GetValue(o);}
    static List<string> Command(string body,string codec="hevc_nvenc",string pixel="p010le",bool hwd=true){
        var a=new List<string>{"-hide_banner","-init_hw_device","vulkan=vk:NVIDIA","-filter_hw_device","vk","-copyts","-itsoffset","-0.5"};
        if(hwd)a.AddRange(new[]{"-hwaccel","cuda"});
        a.AddRange(new[]{"-i",@"H:\QA & ( ) ^ % ! -= 中文\source.mkv","-filter_complex","[0:v:0]"+body+"[vout]","-map","[vout]","-map","0:a?","-c:v",codec,"-pix_fmt",pixel,"-gpu","0","-profile:v","main10","-preset","p7","-cq","22","-bf","3","-enc_time_base:v","demux","-fps_mode:v","passthrough","-color_range","tv","-color_primaries","bt709","-c:a","copy","-map_metadata","0","-f","matroska",@"H:\QA & ( ) ^ % ! -= 中文\out.mkv"});
        return a;
    }
    static object Plan(List<string> a,string format,bool cuda,bool depthProof=false){
        string before=string.Join("\n",a.ToArray());
        object p=plan.Invoke(null,new object[]{a,format,cuda,depthProof});
        Must(before==string.Join("\n",a.ToArray()),"Original command mutated");
        return p;
    }
    static List<string> Args(object p){return (List<string>)Field(p,"Arguments");}
    static string Graph(object p){var a=Args(p);return a[a.IndexOf("-filter_complex")+1];}
    static void OnlyTransport(List<string> original,object p){
        var a=Args(p);
        // Every unrelated argument, including special-character paths and
        // clock/NVENC/metadata/mux parameters, remains byte-for-byte identical.
        Func<List<string>,List<string>> normalized=delegate(List<string> v){
            var copy=new List<string>(v);
            for(int i=0;i+1<copy.Count;i++){
                if(copy[i]=="-filter_complex"||copy[i]=="-init_hw_device"){copy.RemoveRange(i,2);i--;}
                else if(copy[i]=="-pix_fmt"||copy[i]=="-hwaccel_output_format"){copy.RemoveRange(i,2);i--;}
            }
            return copy;
        };
        Must(normalized(original).SequenceEqual(normalized(a)),"Non-transport arguments changed");
    }
    public static void Run(string exe){
        var t=Assembly.LoadFrom(exe).GetType("FilmGrainStudioPreview.OrdinaryGpuTransportCore",true);
        plan=t.GetMethod("TryPlan",B);probe=t.GetMethod("ProbeArguments",B);
        int cases=0;
        foreach(string codec in new[]{"hevc_nvenc","av1_nvenc"})
        foreach(string source in new[]{"p010le","yuv420p10le"})
        foreach(string pts in new[]{"setpts=PTS-STARTPTS+0.32/TB","setpts='if(eq(N,0),0,PTS)'"}){
            var a=Command("format=p010le,setsar=1,"+pts+",format=p010le",codec);
            object p=Plan(a,source,true);
            Must(p!=null&&(bool)Field(p,"ResidentSource")&&(bool)Field(p,"ResidentEncoder"),"Same-depth direct rejected");
            Must(Args(p).Contains("-hwaccel_output_format")&&!Args(p).Contains("-pix_fmt"),"CUDA negotiation");
            Must(Graph(p)=="[0:v:0]scale_cuda=format=p010le,setsar=1,"+pts+"[vout]","Metadata or direct chain changed");
            OnlyTransport(a,p);cases++;
        }
        var h264=Command("format=yuv420p,setpts=PTS-STARTPTS","h264_nvenc","yuv420p");
        Must(Plan(h264,"yuv420p",true)!=null,"Same-depth H264 rejected");cases++;
        foreach(string curve in new[]{"hable","spline","bt.2390"})
        foreach(string trc in new[]{"smpte2084","arib-std-b67"})
        foreach(bool hw in new[]{false,true})
        foreach(string codec in new[]{"hevc_nvenc","av1_nvenc"}){
            string tags="setparams=range=tv:color_primaries=bt2020:color_trc="+trc+":colorspace=bt2020nc";
            string tone="libplacebo=tonemapping="+curve+":peak_detect=1:colorspace=bt709:color_primaries=bt709:color_trc=bt709:range=tv:format=p010le:gamut_mode=clip";
            string clean="sidedata=mode=delete:type=MASTERING_DISPLAY_METADATA,sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL";
            var a=Command(tags+",format=p010le,hwupload,"+tone+",hwdownload,format=p010le,"+clean+",format=yuv420p10le,setpts=PTS-STARTPTS,format=p010le,setpts=PTS-STARTPTS+0.32/TB",codec,"p010le",hw);
            object p=Plan(a,"yuv420p10le",hw);
            Must(p!=null&&(bool)Field(p,"ResidentEncoder")&&(bool)Field(p,"ResidentSource")==hw,"HDR transport failed");
            Must(!Graph(p).Contains("hwdownload")&&Graph(p).Contains(tone)&&Graph(p).Contains(clean)&&Graph(p).Contains("setpts=PTS-STARTPTS+0.32/TB"),"HDR filter or PTS changed");
            Must(Args(p).Any(v=>v.EndsWith(",disable_multiplane=1,disable_host_image_copy=1")),"Interop flags");
            OnlyTransport(a,p);cases++;
            string resize="libplacebo=w=1920:h=1080:upscaler=lanczos:downscaler=lanczos:normalize_sar=0:peak_detect=0:format=yuv420p10le";
            var b=Command(tags+",format=p010le,hwupload,"+tone+",hwdownload,format=p010le,"+clean+",format=yuv420p10le,setpts=PTS-STARTPTS,format=yuv420p10le,hwupload,"+resize+",hwdownload,format=yuv420p10le,setsar=1,format=p010le",codec,"p010le",hw);
            object q=Plan(b,"yuv420p10le",hw);
            Must(q!=null&&(int)Field(q,"Fused")==1&&!(bool)Field(q,"ResidentEncoder"),"Resize boundary fusion failed");
            Must(Graph(q).Contains(tone)&&Graph(q).Contains(resize)&&Graph(q).Contains(clean)&&Graph(q).Contains("hwdownload,format=yuv420p10le"),"Resize algorithm/layout changed");
            OnlyTransport(b,q);cases++;
            var probeArgs=(List<string>)probe.Invoke(null,new[]{p});
            Must(probeArgs.Last()=="-"&&probeArgs.Contains("-frames:v")&&!probeArgs.Contains("0:a?")&&!probeArgs.Contains(a.Last()),"Unsafe probe output");
        }
        foreach(string body in new[]{"format=p010le,crop=1280:720:0:0","format=p010le,noise=c0s=10","format=p010le,format=yuv420p,format=p010le","format=p010le,hwupload,libplacebo=tonemapping=hable:format=p010le,hwdownload,format=p010le,crop=1280:720:0:0","format=p010le,hwupload,libplacebo=tonemapping=hable:format=p010le,hwupload=derive_device=cuda","format=p010le,split=2[a][b];[a][b]blend=all_mode=overlay"}){
            // Existing CPU picture operations, complex graphs and already
            // qualified GPU tails are never promoted to a fully resident encoder.
            object p=Plan(Command(body),"yuv420p10le",true);
            if(p!=null)Must(!(bool)Field(p,"ResidentEncoder"),"Unsound terminal promotion: "+body);
            cases++;
        }
        Must(Plan(Command("format=p010le"),"yuv420p",true)==null,"Unproven depth change admitted");
        var depthA=Command("format=p010le");
        object depthPlan=Plan(depthA,"yuv420p",true,true);
        Must(depthPlan!=null&&Field(depthPlan,"ProofFilters")!=null&&Graph(depthPlan).Contains("scale_cuda=format=p010le"),"8-bit proof candidate not constructed");
        OnlyTransport(depthA,depthPlan);
        var round=Command("format=p010le,format=yuv420p","h264_nvenc","yuv420p");
        object roundPlan=Plan(round,"yuv420p",true,true);
        Must(Plan(round,"yuv420p",true)==null&&roundPlan!=null&&(bool)Field(roundPlan,"ProofIdentity"),"H264 roundtrip proof contract");
        Must(Graph(roundPlan)=="[0:v:0]scale_cuda=format=nv12[vout]","H264 must prove identity, not a new roundtrip");
        Must(!(bool)Field(depthPlan,"ProofIdentity"),"Main10 depth proof bypassed");
        OnlyTransport(round,roundPlan);cases+=2;
        var completed=t.GetMethod("ProbeCompleted",B);
        foreach(string good in new[]{"frame=3\nprogress=end\n","frame= 1\r\nprogress=end\r\n","frame=0\nprogress=continue\nframe=2\nprogress=end\n"}){
            Must((bool)completed.Invoke(null,new object[]{good}),"Valid completed probe rejected");cases++;
        }
        foreach(string bad in new[]{"","frame=0\nprogress=end","frame=3\nprogress=continue","frame=4\nprogress=end","Format cuda chosen by get_format","frame=bogus\nprogress=end"}){
            Must(!(bool)completed.Invoke(null,new object[]{bad}),"Probe without valid final frame count admitted");cases++;
        }
        var clock=t.GetMethod("PreserveMatroskaClock",B);
        Func<List<string>,bool,bool,bool> preserve=(a,oldClock,newClock)=>(bool)clock.Invoke(null,new object[]{a,oldClock,newClock});
        var mkv=Command("format=p010le");
        var oldArgs=new List<string>(mkv);
        Must(preserve(mkv,false,true)&&mkv[mkv.Count-3]=="-timestamp_scale"&&mkv[mkv.Count-2]=="1000000","Stable MKV clock not retained");
        Must(mkv.Last()==oldArgs.Last(),"MKV output moved");
        Must(preserve(mkv,false,true)&&mkv.Count==oldArgs.Count+2,"Explicit clock duplicated");cases++;
        var inferred=new List<string>(oldArgs);inferred.RemoveRange(inferred.LastIndexOf("-f"),2);
        Must(preserve(inferred,false,true)&&inferred.Contains("-timestamp_scale"),"Inferred MKV clock not retained");cases++;
        var unchanged=new List<string>(oldArgs);
        Must(preserve(unchanged,true,true)&&unchanged.SequenceEqual(oldArgs),"Native new clock changed");
        Must(preserve(unchanged,false,false)&&unchanged.SequenceEqual(oldArgs),"Native legacy clock changed");
        Must(!preserve(unchanged,true,false)&&unchanged.SequenceEqual(oldArgs),"New->old tool switch incorrectly allowed");cases+=3;
        var ivf=new List<string>(oldArgs);ivf[ivf.LastIndexOf("-f")+1]="ivf";ivf[ivf.Count-1]="out.ivf";
        Must(preserve(ivf,false,true)&&!ivf.Contains("-timestamp_scale"),"Non-MKV clock changed");cases++;
        Must(Plan(Command("format=p010le"),"yuv420p10le",false)==null,"Software decode forced");
        Console.WriteLine("PASS "+cases+" ordinary GPU transport contracts; no GPU execution claimed.");
    }
}
'@
[ZeroCopyAudit]::Run((Resolve-Path -LiteralPath $Exe).Path)
