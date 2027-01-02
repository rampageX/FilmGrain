using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
namespace FilmGrainStudioPreview
{
    // One binding point for ordinary SDR encodes; no media is rendered or remuxed here.
    internal static class SharedInputTimelineCore
    {
        [ThreadStatic] internal static TimelineProbeScope CurrentScope;
        internal static TimelineProbeScope BeginScope() { return new TimelineProbeScope(); }
        internal static void Bind(BridgeExecutionRequest request,string source,string ffprobe,MediaProbeInfo info,bool noReencode)
        {
            if(request==null || noReencode || info==null || info.IsHdr || request.Environment==null)return;
            string mode,interpolate;
            request.Environment.TryGetValue("FG_MODE",out mode);
            if(mode!="SVT" && mode!="X265" && mode!="X264" && mode!="HEVC" && mode!="H264")return;
            request.Environment.TryGetValue("FG_SVP_INTERPOLATE",out interpolate);
            if(interpolate=="1")return; // FRUC/SVP retain their established clock adapters.
            if(request.DirectStages==null || request.DirectStages.Count==0)
                throw new InvalidOperationException("普通编码缺少执行阶段，无法绑定共享时间轴；任务停止 / Missing ordinary encode stage");
            int bound=0;
            foreach(var stage in request.DirectStages)
            {
                var args=stage.OriginalArguments;
                if(args==null || stage.FrucArguments!=null || !string.IsNullOrEmpty(stage.PipeProducerPath))continue;
                int input=args.IndexOf("-i"),graph=args.IndexOf("-filter_complex");
                // Preprocess/workfile stages own their existing timeline; never attach again.
                if(input<0 || input+1>=args.Count || !string.Equals(args[input+1],source,StringComparison.OrdinalIgnoreCase) ||
                    graph<0 || graph+1>=args.Count || !args[graph+1].Contains("[vout]"))continue;
                if(stage.OrdinaryTimelineBound)continue;
                int cover=request.DirectStages.Count==1 && info.Mp4CoverStreamIndex>=0 &&
                    (mode=="X264" ? SharedOrdinaryTimelineCore.CanCopyCover(args) :
                    !info.IsInterlaced && SharedOrdinaryTimelineCore.CanCopyNvencCover(args,mode)) ? info.Mp4CoverStreamIndex : -1;
                if(cover>=0)SharedOrdinaryTimelineCore.AttachWithCover(stage,ffprobe,source,cover);
                else SharedOrdinaryTimelineCore.Attach(stage,ffprobe,source);
                bound++;
            }
            if(bound>0)request.ExecutionNotice=(request.ExecutionNotice??"")+Environment.NewLine+
                "[Input timeline] ordinary SDR stages="+bound+"; one shared binding; no added media preprocess; source="+source;
        }
    }
    internal sealed class TimelineProbeScope : IDisposable
    {
        private readonly TimelineProbeScope previous;
        private readonly Dictionary<string,SharedFrucCore.FrucTimeline> cache=new Dictionary<string,SharedFrucCore.FrucTimeline>(StringComparer.OrdinalIgnoreCase);
        private int probes,hits;
        internal TimelineProbeScope() { previous=SharedInputTimelineCore.CurrentScope;SharedInputTimelineCore.CurrentScope=this; }
        internal SharedFrucCore.FrucTimeline Probe(string ffprobe,string source)
        {
            var identity=MediaProbeIdentity.Capture(source,ffprobe);
            string key=identity.Input+"|"+identity.Value;
            SharedFrucCore.FrucTimeline result;
            if(cache.TryGetValue(key,out result)){hits++;return result;}
            result=SharedFrucCore.ProbeTimelineUncached(ffprobe,source);
            identity.RequireCurrent();
            cache.Add(key,result);probes++;return result;
        }
        internal string Summary { get { return "[Timeline probes] unique="+probes+" reused="+hits+"; task-scoped; no media preprocessing added"; } }
        public void Dispose() { cache.Clear();SharedInputTimelineCore.CurrentScope=previous; }
    }

    internal static class SharedPipeTimelineCore
    {
        // Y4M cannot retain source PTS. Restore relative video delay after filters that reset PTS.
        internal static List<string> Build(IList<string> original,string source,double common,double delay,bool stampBt709)
        {
            if(double.IsNaN(common)||double.IsInfinity(common)||double.IsNaN(delay)||double.IsInfinity(delay)||delay<0)throw new InvalidOperationException("SVP pipe 时间轴无效");
            var args=new List<string>(original);int first=args.IndexOf("-i"),second=-1,filter=args.IndexOf("-filter_complex");
            for(int i=first+2;i<args.Count;i++)if(args[i]=="-i"){second=i;break;}
            if(first<0||first+1>=args.Count||args[first+1]!="pipe:0"||second<0||second+1>=args.Count||args[second+1]!=source||filter<0||filter+1>=args.Count||!args[filter+1].Contains("[vout]"))throw new InvalidOperationException("SVP pipe 输入映射或滤镜输出已改变");
            string tail=stampBt709?",setparams=range=tv:color_primaries=bt709:color_trc=bt709:colorspace=bt709":"";
            if(delay>0.000000001)tail+=",setpts=PTS+round("+Number(delay)+"/TB)";
            args[filter+1]=args[filter+1].Replace("[vout]",tail+"[vout]");
            // Only output timing options are changed; the looping grain input keeps its own -t.
            for(int i=filter+2;i+1<args.Count;i++) {
                if(args[i]=="-r"){args.RemoveRange(i,2);i--;continue;}
                if(args[i]=="-fps_mode"||args[i]=="-fps_mode:v")args[i+1]="passthrough";
                if(args[i]=="-t"){double duration;if(double.TryParse(args[i+1],NumberStyles.Float,CultureInfo.InvariantCulture,out duration))args[i+1]=Number(duration+delay);}
            }
            args.InsertRange(second,new[]{"-itsoffset",Number(-common)});args.Insert(0,"-copyts");
            if(stampBt709)args.InsertRange(args.Count-1,new[]{"-color_range","tv","-color_primaries","bt709","-color_trc","bt709","-colorspace","bt709"});
            return args;
        }
        internal static void AttachTransportSource(BridgeExecutionStage stage,string ffprobe,string source,MediaProbeInfo info,IList<string> original)
        {
            var frozen=new List<string>(original);
            string range=info.ColorRange,primaries=info.ColorPrimaries,transfer=info.ColorTransfer,space=info.ColorSpace;
            stage.BeforeRunPreparation=delegate {
                SharedFrucCore.FrucTimeline time=VfrCandidateHostCore.ProbePipeTimeline(stage,ffprobe,source);
                var args=Build(frozen,source,time.CommonOrigin,time.VideoDelay,false);
                AddColor(args,"-color_range",range);
                AddColor(args,"-color_primaries",primaries);
                AddColor(args,"-color_trc",transfer);
                AddColor(args,"-colorspace",space);
                stage.DirectArguments=SharedFrucCore.JoinArguments(args);
                return "[Native "+(MvuBackendCore.IsProducer(stage)?"MVUtensils":EchoBackendCore.IsEchoProducer(stage.PipeProducerPath)?(Path.GetFileName(Path.GetDirectoryName(stage.PipeProducerPath))=="_OccFGv3"?"OccFGv3":"EchoFG"):"SVP")+" transport timeline] source_common="+Number(time.CommonOrigin)+" video_delay="+Number(time.VideoDelay)+"; Y4M video / original audio and subtitles; no remux required";
            };
        }
        private static void AddColor(List<string> args,string name,string value)
        {
            if(string.IsNullOrWhiteSpace(value)||value=="unknown"||value=="reserved"||value=="unspecified")return;
            args.InsertRange(args.Count-1,new[]{name,value});
        }
        private static string Number(double value){return value.ToString("0.#########",CultureInfo.InvariantCulture);}
    }
    internal static class SharedOrdinaryTimelineCore
    {
        // Ordinary encodes share one A/V clock, including grain and LUT filters.
        // No FRUC/SVP/piped input enters this adapter.
        internal static List<string> Build(IList<string> original, string source, double common, double delay)
        {
            if(double.IsNaN(common)||double.IsInfinity(common)||double.IsNaN(delay)||double.IsInfinity(delay)||delay<0)
                throw new InvalidOperationException("普通转码时间轴无效 / Invalid ordinary encode timeline");
            var args=new List<string>(original);int input=args.IndexOf("-i"),filter=args.IndexOf("-filter_complex");
            if(input<0 || input+1>=args.Count || args[input+1]!=source || filter<0 || filter+1>=args.Count || !args[filter+1].Contains("[vout]"))
                throw new InvalidOperationException("普通转码输入映射或输出滤镜已改变 / Ordinary encode input/filter changed");
            // Additional inputs are looping grain plates; only input zero owns audio.
            // Preserve relative PTS within the video, restoring its delay after LUT's local zero.
            args[filter+1]=args[filter+1].Replace("[vout]",",setpts=PTS-STARTPTS+"+Number(delay)+"/TB[vout]");
            for(int i=filter+2;i+1<args.Count;i++)
            {
                // Frame selection/field filters already establish the requested cadence.
                // -r with passthrough is contradictory and would pad the initial video gap.
                if(args[i]=="-r") {args.RemoveRange(i,2);i--;continue;}
                if(args[i]=="-fps_mode" || args[i]=="-fps_mode:v")args[i+1]="passthrough";
            }
            args.InsertRange(input,new[]{"-itsoffset",Number(-common)});
            args.Insert(0,"-copyts");
            return args;
        }
        internal static void Attach(BridgeExecutionStage stage, string ffprobe, string source)
        { AttachWithCover(stage,ffprobe,source,-1); }

        // Only one-pass, single-source MP4 X264 commands whose output options are
        // explicitly understood. Additional inputs, passes and other routes stay unchanged.
        private static readonly HashSet<string> CoverVideoOptions=new HashSet<string>{
            "-c:v","-profile:v","-pix_fmt","-preset","-tune","-b_strategy","-b:v","-maxrate","-bufsize",
            "-fps_mode:v","-r","-enc_time_base:v"
        };
        private static readonly HashSet<string> CoverSharedOptions=new HashSet<string>{
            "-map","-map_metadata","-map_chapters","-c:a","-b:a","-movflags","-c:a:0","-b:a:0",
            "-metadata:s:a:0","-disposition:a:0","-metadata","-metadata:s:a","-disposition:a"
        };
        internal static bool CanCopyCover(IList<string> args)
        {
            int graph=args.IndexOf("-filter_complex"),inputs=0,videoMaps=0;
            if(graph<0||graph+1>=args.Count||args.Count<graph+4||
                !System.IO.Path.GetExtension(args[args.Count-1]).Equals(".mp4",StringComparison.OrdinalIgnoreCase))return false;
            for(int i=0;i<graph;i++)if(args[i]=="-i")inputs++;
            if(inputs!=1 || args[graph+1]!="[0:v:0]format=p010le,format=yuv420p[vout]")return false;
            for(int i=graph+2;i<args.Count-1;i+=2)
            {
                if(i+1>=args.Count-1)return false;
                string key=args[i],value=args[i+1];
                if(!CoverVideoOptions.Contains(key)&&!CoverSharedOptions.Contains(key))return false;
                if(key=="-c:v"&&value!="libx264")return false;
                if(key=="-map"){if(value=="[vout]")videoMaps++;else if(value!="0:a?")return false;}
            }
            return videoMaps==1 && args.Contains("libx264") && args.Contains("-map_chapters");
        }
        // NVENC direct single-input SDR only. Do not widen the existing X264
        // qualification or reuse this on IVF, HDR, grain, interpolation or extra inputs.
        private static readonly HashSet<string> NvencCoverVideoOptions=new HashSet<string>{
            "-gpu","-rc","-multipass","-spatial-aq","-aq-strength","-temporal-aq","-bf","-b_ref_mode",
            "-rc-lookahead","-b_adapt","-no-scenecut","-split_encode_mode","-cq","-maxrate","-bufsize","-maxrate:v","-bufsize:v",
            "-tag:v","-highbitdepth"
        };
        internal static bool CanCopyNvencCover(IList<string> args,string codec)
        {
            string encoder,expectedGraph;
            switch(codec){
                case "H264": encoder="h264_nvenc";expectedGraph="[0:v:0]format=p010le,format=p010le,format=yuv420p[vout]";break;
                case "HEVC": encoder="hevc_nvenc";expectedGraph="[0:v:0]format=p010le,format=p010le[vout]";break;
                case "AV1": encoder="av1_nvenc";expectedGraph="[0:v:0]format=p010le,setpts=PTS-STARTPTS[vout]";break;
                default:return false;
            }
            int graph=args.IndexOf("-filter_complex"),inputs=0,videoMaps=0,encoders=0;
            if(graph<0||graph+1>=args.Count||args.Count<graph+4||
                !System.IO.Path.GetExtension(args[args.Count-1]).Equals(".mp4",StringComparison.OrdinalIgnoreCase))return false;
            for(int i=0;i<graph;i++)if(args[i]=="-i")inputs++;
            if(inputs!=1||args[graph+1]!=expectedGraph)return false;
            for(int i=graph+2;i<args.Count-1;i+=2)
            {
                if(i+1>=args.Count-1)return false;
                string key=args[i],value=args[i+1];
                if(!CoverVideoOptions.Contains(key)&&!CoverSharedOptions.Contains(key)&&!NvencCoverVideoOptions.Contains(key))return false;
                if(key=="-c:v"){if(value!=encoder)return false;encoders++;}
                if(key=="-map"){if(value=="[vout]")videoMaps++;else if(value!="0:a?")return false;}
            }
            return videoMaps==1 && encoders==1 && args.Contains("-map_chapters");
        }
        private static void CopyCover(List<string> args,int cover)
        {
            int graph=args.IndexOf("-filter_complex");
            for(int i=graph+2;i<args.Count-1;i+=2)
            {
                string key=args[i];
                if(CoverVideoOptions.Contains(key)||NvencCoverVideoOptions.Contains(key))
                    args[i]=key.EndsWith(":v",StringComparison.Ordinal)?key+":0":key+":v:0";
            }
            args.InsertRange(args.Count-1,new[]{"-map","0:"+cover.ToString(CultureInfo.InvariantCulture),
                "-c:v:1","copy","-disposition:v:1","attached_pic"});
        }
        internal static void AttachWithCover(BridgeExecutionStage stage, string ffprobe, string source, int cover)
        {
            if(stage==null || stage.OriginalArguments==null)throw new InvalidOperationException("Missing ordinary encode arguments");
            if(stage.OrdinaryTimelineBound)return;
            stage.OrdinaryTimelineBound=true;
            var frozen=new List<string>(stage.OriginalArguments);
            var previous=stage.BeforeRunPreparation;
            stage.BeforeRunPreparation=delegate {
                var time=SharedFrucCore.ProbeTimeline(ffprobe,source);
                var args=Build(frozen,source,time.CommonOrigin,time.VideoDelay);
                if(cover>=0)CopyCover(args,cover);
                stage.DirectArguments=SharedFrucCore.JoinArguments(args);
                // Device selection must patch the final timeline command, not be overwritten by it.
                string before=previous==null?"":previous();
                return before+(cover>=0?Environment.NewLine+"[MP4 cover] original attached picture stream copy; main video encoding options scoped": "")+Environment.NewLine+"[Native ordinary timeline] source_common="+Number(time.CommonOrigin)+" video_origin="+Number(time.VideoOrigin)+" video_delay="+Number(time.VideoDelay)+" audio_origins="+time.AudioOrigins+"; compensation=video_delay; audio_shift="+Number(-time.CommonOrigin)+"; source=probed input; no repair/remux";
            };
        }
        internal static void NormalizeVideoOnly(IList<string> args)
        {
            int filter=args.IndexOf("-filter_complex");
            if(filter<0 || filter+1>=args.Count || !args[filter+1].Contains("[vout]"))throw new InvalidOperationException("Missing video-only encode filter");
            args[filter+1]=args[filter+1].Replace("[vout]",",setpts=PTS-STARTPTS[vout]");
        }
        private static string Number(double value){return value.ToString("0.#########",CultureInfo.InvariantCulture);}
    }

    // The selected deinterlacer is the sole producer of progressive pixels.
    // Keep the real input at index zero for audio/subtitles/chapters; append a
    // video-only pipe input so every existing grain/border index stays valid.
    internal static class QtgmcCore
    {
        internal const string Method = "QTGMC";
        internal const string SuffixKey = "FG_QTGMC_SUFFIX";
        internal static string Get(IDictionary<string,string> s,string key)
        { string v; return s!=null&&s.TryGetValue(key,out v)?v??"":""; }
        internal static bool Selected(IDictionary<string,string> s)
        { return Get(s,"FG_DEINT_METHOD").StartsWith(Method,StringComparison.OrdinalIgnoreCase)&&Get(s,"FG_DEINTERLACE")!="OFF"; }
        internal static bool SingleRate(IDictionary<string,string> s)
        { return Get(s,"FG_DEINT_METHOD").EndsWith("_1X",StringComparison.OrdinalIgnoreCase)||Get(s,"FG_QTGMC_FPS_DIVISOR")=="2"; }
        internal static string Preset(IDictionary<string,string> s)
        { return Get(s,"FG_DEINT_METHOD").Contains("FASTER")||Get(s,"FG_QTGMC_PRESET").Equals("Faster",StringComparison.OrdinalIgnoreCase)?"Faster":"Slower"; }
        internal static string Rate(MediaProbeInfo m,IDictionary<string,string> s)
        {
            InterpolationFrameRate rate;string error;
            string factor=SingleRate(s)?"1x":"2x";
            if(!InterpolationFrameRateCore.TryParse(factor,m.AvgFrameRate,out rate,out error)&&
               !InterpolationFrameRateCore.TryParse(factor,m.NominalFrameRate,out rate,out error))
                throw new InvalidDataException("QTGMC: "+error);
            return rate.Rational;
        }
        internal static string Parity(MediaProbeInfo m,IDictionary<string,string> s)
        {
            string requested=Get(s,"FG_QTGMC_PARITY").ToUpperInvariant();
            if(requested=="TFF"||requested=="BFF")return requested;
            return m.FieldOrder=="bb"||m.FieldOrder=="bt"?"BFF":"TFF";
        }
        internal static string Executable(string root)
        { return Path.Combine(root,"_QTGMC","qtgmc.exe"); }
        internal static string Suffix(IDictionary<string,string> state){return Get(state,SuffixKey);}
        internal static MediaProbeInfo PlanningView(MediaProbeInfo source,IDictionary<string,string> s)
        {
            var m=source.InterpolationPlanningView();
            m.AvgFrameRate=m.NominalFrameRate=Rate(source,s);
            m.FieldOrder=m.ContainerFieldOrder="progressive";
            return m;
        }
        private static string Number(double value){return value.ToString("0.#########",CultureInfo.InvariantCulture);}
        private static string PixelFormat(MediaProbeInfo m)
        {
            string p=m.PixelFormat??"";
            if(p.StartsWith("yuvj",StringComparison.Ordinal))p="yuv"+p.Substring(4);
            if(System.Text.RegularExpressions.Regex.IsMatch(p,@"^yuv(420|422|444)p(9|10|12|14|16)?(le)?$"))return p;
            if(p=="nv12")return "yuv420p";
            if(p=="p010le")return "yuv420p10le";
            return "yuv420p10le";
        }
        private static string Tag(string value)
        {
            return string.IsNullOrEmpty(value)||value=="unknown"||value=="unspecified"||value=="reserved"?"bt709":value;
        }
        private static string Signal(MediaProbeInfo m)
        {
            string sar=m.SampleAspectRatio??"";
            if(!System.Text.RegularExpressions.Regex.IsMatch(sar,@"^[1-9][0-9]*:[1-9][0-9]*$"))sar="1:1";
            return "setsar="+sar.Replace(':','/')+",setparams=field_mode=prog:range="+(G04cLutCore.RangeCode(m)=="pc"?"full":"limited")+
                ":color_primaries="+Tag(m.ColorPrimaries)+":color_trc="+Tag(m.ColorTransfer)+":colorspace="+Tag(m.ColorSpace)+",";
        }
        internal static string DecoderArguments(string source,MediaProbeInfo m)
        {
            return SharedFrucCore.JoinArguments(new[]{"-hide_banner","-loglevel","warning","-nostdin","-i",source,"-map","0:v:0","-an","-sn","-dn",
                "-pix_fmt",PixelFormat(m),"-strict","-1","-fps_mode","passthrough","-f","yuv4mpegpipe","pipe:1"});
        }
        internal static string ProducerArguments(MediaProbeInfo m,IDictionary<string,string> s)
        {
            return SharedFrucCore.JoinArguments(new[]{"-","-","Preset="+Preset(s),"TFF="+(Parity(m,s)=="TFF"?"True":"False"),"FPSDivisor="+(SingleRate(s)?"2":"1")});
        }
        internal static bool IsPictureStage(IList<string> a,string input)
        {
            int i=a.IndexOf("-i"),g=a.IndexOf("-filter_complex"),c=a.IndexOf("-c:v");
            if(i<0||i+1>=a.Count||!string.Equals(a[i+1],input,StringComparison.OrdinalIgnoreCase)||c<0||c+1>=a.Count||a[c+1]=="copy")return false;
            return g>=0&&g+1<a.Count&&a[g+1].Contains("[0:v:0]");
        }
        internal static List<string> BindArguments(IList<string> original,string input,MediaProbeInfo m,double common,double delay)
        {
            var a=new List<string>(original);
            if(!IsPictureStage(a,input))throw new InvalidDataException("QTGMC: encoder picture input changed.");
            int g=a.IndexOf("-filter_complex"),index=0;
            for(int i=0;i<g;i++)if(a[i]=="-i")index++;
            bool audio=a.Contains("0:a?")||a.Exists(x=>x.StartsWith("0:a:",StringComparison.Ordinal));
            string graph=a[g+1].Replace("[0:v:0]","["+index.ToString(CultureInfo.InvariantCulture)+":v:0]"+Signal(m));
            if(audio&&delay>0&&graph.Contains("[vout]"))graph=graph.Replace("[vout]",",setpts=PTS-STARTPTS+"+Number(delay)+"/TB[vout]");
            a[g+1]=graph;
            // Input zero is unchanged, including attachments and original stream maps.
            a.InsertRange(g,new[]{"-f","yuv4mpegpipe","-i","pipe:0"});
            for(int i=a.IndexOf("-filter_complex")+2;i+1<a.Count;i++)
            {
                if(a[i]=="-r"){a.RemoveRange(i,2);i--;continue;}
                if(a[i]=="-fps_mode"||a[i]=="-fps_mode:v")a[i+1]="passthrough";
                if(audio&&delay>0&&a[i]=="-t")
                {
                    double t;if(double.TryParse(a[i+1],NumberStyles.Float,CultureInfo.InvariantCulture,out t))a[i+1]=Number(t+delay);
                }
            }
            if(!a.Contains("-enc_time_base:v"))a.InsertRange(a.Count-1,new[]{"-enc_time_base:v","filter"});
            if(audio)
            {
                if(!a.Contains("-copyts"))a.Insert(0,"-copyts");
                int first=a.IndexOf("-i");
                a.InsertRange(first,new[]{"-itsoffset",Number(-common)});
            }
            return a;
        }
        internal static void Attach(BridgeExecutionRequest request,string root,string input,MediaProbeInfo source,IDictionary<string,string> state)
        {
            string exe=Executable(root);
            int attached=0;
            foreach(var stage in request.DirectStages)
            {
                var args=stage.OriginalArguments??HardwareDecodeCore.SplitArguments(stage.DirectArguments);
                if(!IsPictureStage(args,input))continue;
                if(!string.IsNullOrEmpty(stage.PipeProducerPath)||stage.FrucArguments!=null)throw new InvalidDataException("QTGMC: incompatible existing video producer.");
                var previous=stage.BeforeRunPreparation;
                stage.PipeProducerPath=exe;
                stage.PipeProducerArguments=ProducerArguments(source,state);
                stage.PipeInputArguments=DecoderArguments(input,source);
                stage.StageText+=" / QTGMC "+Preset(state)+(SingleRate(state)?" 1x":" 2x");
                stage.BeforeRunPreparation=delegate {
                    string notice=previous==null?"":previous();
                    // Only audio-inclusive picture stages need the source offset here.
                    // Video-only intermediate/AV1 stages use their existing remux clock.
                    var a=HardwareDecodeCore.SplitArguments(stage.DirectArguments);
                    var time=SharedFrucCore.ProbeTimeline(source.Identity.Probe,input);
                    stage.DirectArguments=SharedFrucCore.JoinArguments(BindArguments(a,input,source,time.CommonOrigin,time.VideoDelay));
                    return notice+"\n[QTGMC] "+Preset(state)+"; "+Parity(source,state)+"; "+Rate(source,state)+" fps; source_common="+Number(time.CommonOrigin)+"; video_delay="+Number(time.VideoDelay);
                };
                attached++;
            }
            if(attached==0)throw new InvalidDataException("QTGMC: no source picture encoder found.");
            request.ExecutionNotice=(request.ExecutionNotice??"")+Environment.NewLine+"[QTGMC] FFmpeg -> Rust -> FFmpeg; "+attached+" stage(s); no deinterlace workfile; "+(source.IsInterlaced?"source field order "+source.FieldOrder:"field order not marked; explicit QTGMC selection, "+Parity(source,state)+" assumed/overridden");
            var history=new Dictionary<string,string>(request.HistoryEnvironment??request.Environment,StringComparer.OrdinalIgnoreCase);
            foreach(string key in new[]{"FG_DEINTERLACE","FG_DEINT_METHOD","FG_QTGMC_PARITY"})history[key]=Get(state,key);
            request.HistoryEnvironment=history;
        }
    }

}
