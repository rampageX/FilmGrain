using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using Fgs.GrainWorkshop;

namespace FilmGrainStudioPreview
{
    // First restricted SVT Workshop increment. Only this bound task route uses
    // the isolated pinned native writer; ordinary grav1synth and encoders stay
    // unchanged. No implicit GOP changes, fallback, clipping or resampling.
    internal static class WorkshopSvtCore
    {
        private static string Get(IDictionary<string,string> s,string k)
        {string v;return s!=null&&s.TryGetValue(k,out v)?v??"":"";}
        private static void Need(bool ok,string message)
        {if(!ok)throw new InvalidDataException("Workshop SVT: "+message);}
        internal static string WriterPath(string root)
        {return Path.Combine(root,"GrainWorkshop_TestTools","ReferenceWriter","grav1synth.exe");}
        private static readonly string[,] Runtime={
            {"grav1synth.exe","8e4f7504a45256bd190f6c2ff084a917a05d81d465092cc739b2651f0be8e0f5"},
            {"avcodec-63.dll","5b360b2dcf22d4370fda6fd8f3b9552ff8ea8e70846ecc7d106245c089f7a9d2"},
            {"avdevice-63.dll","cb53e00b4225a8c489f015f8c8ad68d6be587115763b7407e87a67a0b6aec4b3"},
            {"avfilter-12.dll","e58937fc8c269d1581ac01fc9638225facea4fc4ee3ba444b2ab252a71536328"},
            {"avformat-63.dll","d08a33553b504149cc16a9969f1bedd9173cd57e253d13c0ad51c46f3bb70df1"},
            {"avutil-61.dll","d87f31a4e5ae28a4187e25450c8f20cf84af6144e493f133b7ee3ff89fcf91bb"},
            {"pkgconf-8.dll","0590908be814c07a7fa2ed6011c701650812c21d271a6d6f9e03408d4cec28fe"},
            {"swresample-7.dll","a16ee559756373c4363bbd885f7da5debf6331bc53d217b9418794953878ef04"},
            {"swscale-10.dll","5d3f632927077f5426f945f6f613e9af55bb091a3e8b6c68a2003da2f9d9fff5"}
        };
        internal static string VerifiedWriter(string root)
        {
            string exe=WriterPath(root),dir=Path.GetDirectoryName(exe);
            for(int i=0;i<Runtime.GetLength(0);i++){
                string p=Path.Combine(dir,Runtime[i,0]);
                Need(File.Exists(p)&&WorkshopCore.Hash(p)==Runtime[i,1],"missing or changed experimental writer dependency: "+Runtime[i,0]);
            }
            return exe;
        }
        internal static void RequireTarget(MediaProbeInfo info,IDictionary<string,string> s)
        {
            Need(info!=null&&info.HasVideo&&info.Identity!=null&&!info.IsHdr&&!info.IsInterlaced&&info.VideoStreamCount==1&&
                (info.PixelFormat=="yuv420p"||info.PixelFormat=="yuv420p10le")&&
                string.Equals(Path.GetExtension(info.PathValue),".mkv",StringComparison.OrdinalIgnoreCase)&&
                (info.FormatName??"").IndexOf("matroska",StringComparison.OrdinalIgnoreCase)>=0&&Get(s,"FG_CONTAINER")=="MKV",
                "requires SDR progressive single-video 8/10-bit 4:2:0 MKV input and MKV output");
            Need(Get(s,"FG_ENCODE_PREVIEW")!="1"&&Get(s,"FG_SVP_INTERPOLATE")!="1"&&
                (Get(s,"FG_FPS_MODE")=="SOURCE"||Get(s,"FG_FPS_MODE")=="KEEP"),
                "requires a full encode, no interpolation, keep source frame rate");
            decimal start;
            Need(decimal.TryParse(info.VideoStartTime,NumberStyles.Float,CultureInfo.InvariantCulture,out start)&&start==0,
                "requires zero video origin");
            info.Identity.RequireCurrent();
        }
        internal static void RequireAdmission(MediaProbeInfo info,IDictionary<string,string> s)
        {
            Need(Get(s,"FG_MODE")=="SVT"&&SharedGrainCore.Engine(s)=="AV1_METADATA","only bound SVT metadata is admitted (NVENC remains closed)");
            RequireTarget(info,s);
            Need(!PreprocessingCore.Enabled(s)&&Get(s,"FG_COLOR_ENABLED")!="1"&&
                Get(s,"FG_LUT_PATH").Length==0&&!ColorGrade.Parse(Get(s,ColorGrade.StateKey)).IsActive&&
                Get(s,"FG_SUBTITLE")!="1"&&
                (Get(s,"FG_FILM_BORDER_MODE")==""||Get(s,"FG_FILM_BORDER_MODE")=="OFF"),
                "SVT route requires no color/subtitle or other unproved effects");
            var bound=WorkshopTaskTable.Load(Get(s,"FG_AV1_GRAIN_TABLE"),info.Identity);
            ProveFraming(info,s,bound.Mode);
        }
        // A style model describes the output pixel grid, not the source grain
        // realization. Source-coordinate crop and standalone Resize are admitted
        // separately; restoration and combined spatial routes remain closed.
        private static CinematicFramePlan ProveFraming(MediaProbeInfo info,IDictionary<string,string> s,string mode)
        {
            CinematicFramePlan frame;string why;
            Need(CinematicFrameCore.TryBuild(info,s,out frame,out why),"invalid framing: "+why);
            if(Get(s,"FG_CINEMATIC_FRAME")=="1"){
                Need(mode!="restore"&&Get(s,"FG_FRAME_MODE")=="CROP"&&!ResizeCore.CropAfter(s)&&
                    Get(s,CinematicFrameCore.CinematicBarsEnvironment)!="1"&&
                    (string.IsNullOrEmpty(frame.Filter)||frame.Filter.StartsWith(",crop=",StringComparison.Ordinal))&&
                    (string.IsNullOrEmpty(frame.Filter)||frame.Filter.IndexOf(',',1)<0),
                    "only source-coordinate crop for style transfer is admitted; restore and bars remain closed");
            }else Need(string.IsNullOrEmpty(frame.Filter),"unexpected framing");
            if(ResizeCore.Enabled(s)){
                Need(mode!="restore"&&Get(s,"FG_CINEMATIC_FRAME")!="1"&&!ResizeCore.CropAfter(s)&&
                    Get(s,CinematicFrameCore.CinematicBarsEnvironment)!="1"&&string.IsNullOrEmpty(frame.Filter),
                    "only standalone Resize for style transfer is admitted; restore and combined framing remain closed");
                ResizePlan resize;
                Need(ResizeCore.TryBuild(info,s,frame,out resize,out why,false),"invalid Resize: "+why);
                Need(resize.Enabled&&resize.Width==frame.ActiveWidth&&resize.Height==frame.ActiveHeight&&
                    string.IsNullOrEmpty(frame.Filter)&&resize.Prefix.Contains("libplacebo="),"unexpected Resize geometry or graph");
            }
            Need(frame.ActiveWidth>0&&frame.ActiveHeight>0,"invalid active dimensions");
            return frame;
        }
        private static string WithCancellation(Func<bool> cancelled,Func<CancellationToken,string> action)
        {
            using(var cts=new CancellationTokenSource())
            using(var timer=new Timer(delegate(object unused){try{if(cancelled())cts.Cancel();}catch(ObjectDisposedException){}},null,0,100)){
                if(cancelled())cts.Cancel();
                string notice=action(cts.Token);
                cts.Token.ThrowIfCancellationRequested();
                return notice;
            }
        }
        private static void EqualClock(GrainFrameClock a,GrainFrameClock b)
        {Need(a.Pts.Count==b.Pts.Count,"frame count changed");try{a.ProveSlice(b,0);}catch(InvalidDataException ex){throw new InvalidDataException(ex.Message+" Source end="+a.End+" * "+a.Num+"/"+a.Den+"; output end="+b.End+" * "+b.Num+"/"+b.Den,ex);}}
        private static string VerifyTrace(string ff,string file,GrainFrameClock clock,GrainTable expected,string cwd,CancellationToken token)
        {
            Need(clock.Num>0&&clock.Den>0,"invalid consumer time base");
            using(var verifier=new GrainReferenceVerifier(clock,expected)){
                Exception failure=null;var sync=new object();
                int code=NativeLibraryTools.RunProcess(ff,new[]{"-hide_banner","-nostdin","-nostats","-loglevel","info","-copyts","-i",file,
                    "-map","0:v:0","-c","copy","-bsf:v","trace_headers","-f","null","-"},cwd,token,line=>{
                    lock(sync){
                        if(failure!=null)return;
                        try{verifier.Feed(line);}catch(Exception ex){failure=ex;}
                    }
                });
                if(failure!=null)throw failure;
                Need(code==0,"trace_headers failed: "+code);
                token.ThrowIfCancellationRequested();
                return verifier.Finish();
            }
        }
        // FFmpeg's Matroska muxer may choose a finer clock when audio is present,
        // and substitute nominal frame duration at EOF. Preserve the actual source
        // terminal duration explicitly, without touching any packet PTS or DTS.
        private static void BindTerminalDuration(BridgeExecutionStage stage,GrainFrameClock source)
        {
            Need(source!=null&&source.Pts.Count>0,"source terminal clock missing");
            long ns=checked(1000000000L*source.Num);
            Need(ns%source.Den==0,"MKV source tick not representable in whole nanoseconds");
            long scale=ns/source.Den,last=source.Pts[source.Pts.Count-1],duration=source.End-last;
            Need(scale>0&&scale<=1000000000L&&duration>0&&source.End<=9007199254740991L,
                "unrepresentable source terminal clock");
            var args=HardwareDecodeCore.SplitArguments(stage.DirectArguments);
            Need(args.Count>0&&!args.Contains("-bsf:v")&&!args.Contains("-timestamp_scale"),"unexpected terminal duration argument owner");
            string tb=source.Num.ToString(CultureInfo.InvariantCulture)+"/"+source.Den.ToString(CultureInfo.InvariantCulture);
            string expression="setts=pts=PTS:dts=DTS:time_base="+tb+":prescale=1:duration='if(eq(PTS,"+
                last.ToString(CultureInfo.InvariantCulture)+"),"+duration.ToString(CultureInfo.InvariantCulture)+",DURATION)'";
            args.InsertRange(args.Count-1,new[]{"-bsf:v",expression,"-timestamp_scale",scale.ToString(CultureInfo.InvariantCulture)});
            stage.DirectArguments=SharedFrucCore.JoinArguments(args);
        }
        internal static void Attach(BridgeExecutionRequest request,BridgeExecutionStage encode,BridgeExecutionStage apply,BridgeExecutionStage finalize,BridgeExecutionStage verify,
            IList<string> args,string input,string clean,string staged,string output,MediaProbeInfo info,IDictionary<string,string> state,string root)
        {
            Need(encode!=null&&request.PostRunCommit==null&&string.IsNullOrEmpty(request.PreviewFinalStagingPath),"unexpected output owner");
            string resource=Get(state,"FG_AV1_GRAIN_TABLE");
            string mappedPath=Path.Combine(apply.WorkingDirectory,"__FGS_GW_MAP_"+Guid.NewGuid().ToString("N")+".tbl");
            request.TemporaryFiles.Add(mappedPath);request.TemporaryFiles.Add(staged);
            request.PreviewFinalStagingPath=staged;
            request.PostRunCommit=delegate{File.Move(staged,output);};
            var percent=Av1GrainStrengthCore.Read(state);
            GrainFrameClock sourceClock=null,cleanClock=null;
            GrainTable mapped=null;string topology=null;MediaProbeInfo cleanInfo=null;
            var beforeEncode=encode.PrepareWithCancellation;
            encode.PrepareWithCancellation=cancelled=>{
                string notice=beforeEncode==null?"":beforeEncode(cancelled);
                return notice+WithCancellation(cancelled,token=>{
                    RequireAdmission(info,state);VerifiedWriter(root);
                    sourceClock=WorkshopCore.ProbeFrameClock(request.ToolPath,input,false,encode.WorkingDirectory,token);
                    return "[Workshop SVT] full actual source clock, "+sourceClock.Pts.Count+" frames; normal GOP unchanged.";
                });
            };
            var encodeObserver=encode.PreparedObserver;
            encode.PreparedObserver=delegate{
                if(encodeObserver!=null)encodeObserver();
                BindTerminalDuration(encode,sourceClock);
            };
            var finalizeObserver=finalize.PreparedObserver;
            finalize.PreparedObserver=delegate{
                if(finalizeObserver!=null)finalizeObserver();
                BindTerminalDuration(finalize,sourceClock);
            };
            var beforeApply=apply.PrepareWithCancellation;
            apply.PrepareWithCancellation=cancelled=>{
                string notice=beforeApply==null?"":beforeApply(cancelled);
                return notice+WithCancellation(cancelled,token=>{
                    Need(sourceClock!=null,"source clock not prepared");
                    cleanClock=WorkshopCore.ProbeFrameClock(request.ToolPath,clean,true,apply.WorkingDirectory,token);
                    EqualClock(sourceClock,cleanClock);
                    cleanInfo=WorkshopCore.Probe(request.ToolPath,clean,apply.WorkingDirectory,token);
                    var bound=WorkshopTaskTable.Load(resource,info.Identity);
                    var frame=ProveFraming(info,state,bound.Mode);
                    Need(cleanInfo.VideoCodec=="av1"&&cleanInfo.Width==frame.ActiveWidth&&cleanInfo.Height==frame.ActiveHeight&&
                        cleanInfo.PixelFormat=="yuv420p10le","unexpected clean encode format");
                    topology=VerifyTrace(request.ToolPath,clean,cleanClock,null,apply.WorkingDirectory,token);
                    mapped=(bound.Mode=="restore"?bound.Table.MapVerifiedSourceSlice(sourceClock,cleanClock,0):bound.Table.MapStyleClock(cleanClock,0)).Scale(percent);
                    bool active=false;foreach(var e in mapped.Events)if(e.Enabled){active=true;break;}
                    Need(active,"no active model in target");
                    WorkshopCore.SaveNew(mapped,mappedPath,token);
                    int index=args.IndexOf("--grain");Need(index>=0&&args[index+1]==resource,"grain argument boundary changed");
                    args[index+1]=mappedPath;apply.OriginalArguments=new List<string>(args);apply.DirectArguments=SharedFrucCore.JoinArguments(args);
                    Need(VerifiedWriter(root)==apply.ToolPath,"writer path changed");
                    return "[Workshop SVT] "+bound.Mode+"; exact full source/clean clock, "+cleanClock.Pts.Count+" frames; strength "+percent+"% applied once; native reference-clock write.";
                });
            };
            verify.ShouldRun=delegate{return false;};
            verify.PrepareWithCancellation=cancelled=>WithCancellation(cancelled,token=>{
                Need(cleanClock!=null&&mapped!=null&&topology!=null&&cleanInfo!=null,"verification state missing");
                var actual=WorkshopCore.ProbeFrameClock(request.ToolPath,staged,true,verify.WorkingDirectory,token);
                EqualClock(cleanClock,actual);
                Need(VerifyTrace(request.ToolPath,staged,actual,mapped,verify.WorkingDirectory,token)==topology,"reference topology changed");
                var final=WorkshopCore.Probe(request.ToolPath,staged,verify.WorkingDirectory,token);
                Need(final.VideoCodec==cleanInfo.VideoCodec&&final.Width==cleanInfo.Width&&final.Height==cleanInfo.Height&&
                    final.PixelFormat==cleanInfo.PixelFormat&&final.ColorRange==cleanInfo.ColorRange&&final.ColorSpace==cleanInfo.ColorSpace&&
                    final.ColorPrimaries==cleanInfo.ColorPrimaries&&final.ColorTransfer==cleanInfo.ColorTransfer,"output format/color changed");
                info.Identity.RequireCurrent();
                return "[Workshop SVT] final staged MKV: exact decoded PTS, end, reference topology, grain enable/seed/full signalled model and format verified.";
            });
        }
    }
}
