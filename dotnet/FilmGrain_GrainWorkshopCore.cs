using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Fgs.GrainWorkshop;

namespace FilmGrainStudioPreview
{
    // Streamed analysis and experimental task-bound parameter-grain resource.
    internal sealed class WorkshopResult
    {
        internal GrainTable Table;
        internal MediaProbeInfo Media;
        internal string Source;
        internal ulong Start, End;
    }
    // A progress snapshot reports streamed input, not completed analyzer output.
    internal sealed class WorkshopAnalysisProgress
    {
        internal readonly int Stage,Frames;
        internal readonly bool Draining;
        internal readonly double Fraction,Fps,Remaining;
        internal WorkshopAnalysisProgress(int stage,int frames,bool draining,double fraction,double fps,double remaining)
        {Stage=stage;Frames=frames;Draining=draining;Fraction=fraction;Fps=fps;Remaining=remaining;}
    }
    internal sealed class WorkshopAnalysisRate
    {
        private readonly double begin,finish;
        private double lastTime,lastPosition=double.NaN,rate,fps;
        private int lastFrames;
        internal WorkshopAnalysisRate(double begin,double finish){this.begin=begin;this.finish=finish;}
        internal WorkshopAnalysisProgress Sample(int stage,int frames,double pos,double elapsed)
        {
            double dt=elapsed-lastTime;
            if(dt>0)
            {
                double alpha=1-Math.Exp(-dt/8.0),instantFps=(frames-lastFrames)/dt;
                fps=fps>0?fps+alpha*(instantFps-fps):instantFps;
                if(!double.IsNaN(pos)&&!double.IsNaN(lastPosition)&&pos>=lastPosition)
                {
                    double instant=(pos-lastPosition)/dt;
                    rate=rate>0?rate+alpha*(instant-rate):instant;
                }
                lastTime=elapsed;lastPosition=pos;lastFrames=frames;
            }
            double fraction=double.NaN,remaining=double.NaN;
            if(!double.IsNaN(pos)&&finish>begin&&pos<finish)
            {
                fraction=Math.Min(0.999,Math.Max(0,(pos-begin)/(finish-begin)));
                if(elapsed>=3&&rate>0)remaining=(finish-pos)/rate;
            }
            return new WorkshopAnalysisProgress(stage,frames,false,fraction,fps,remaining);
        }
    }
    // Task resources use a reserved suffix. Missing/corrupt metadata is a hard
    // error, never a reason to run the ordinary TABLE/IVF compatibility path.
    // The table is unscaled; the task strength is applied exactly once.
    internal sealed class WorkshopTaskTable
    {
        internal const string Suffix=".fgsw.tbl";
        private static readonly Encoding Utf8=new UTF8Encoding(false,true);
        internal readonly string Mode;
        internal readonly GrainTable Table;
        private WorkshopTaskTable(string mode,GrainTable table){Mode=mode;Table=table;}
        internal static bool IsBound(string path){return !string.IsNullOrEmpty(path)&&path.EndsWith(Suffix,StringComparison.OrdinalIgnoreCase);}
        private static string Get(IDictionary<string,string> s,string k){string v;return s!=null&&s.TryGetValue(k,out v)?v??"":"";}
        internal static bool Selected(IDictionary<string,string> s)
        {return SharedGrainCore.IsEnabled(s)&&Get(s,"FG_AV1_GRAIN_MODE")=="TABLE"&&IsBound(Get(s,"FG_AV1_GRAIN_TABLE"));}
        private static string Encode(string s){return Convert.ToBase64String(Utf8.GetBytes(s));}
        private static string Decode(string s){return Utf8.GetString(Convert.FromBase64String(s));}
        internal static bool CanRestore(MediaProbeIdentity a,MediaProbeIdentity b)
        {return a!=null&&b!=null&&string.Equals(a.Input,b.Input,StringComparison.OrdinalIgnoreCase)&&a.Value==b.Value;}
        private static bool ValidMode(string mode){return mode=="restore"||mode=="style"||mode=="style-loop"||mode=="style-model";}
        internal static void Create(string path,string mode,GrainTable table,MediaProbeIdentity target,MediaProbeIdentity analysis,CancellationToken token)
        {
            if(!IsBound(path)||target==null||!ValidMode(mode))throw new ArgumentException("Invalid Workshop task resource.");
            target.RequireCurrent();
            if(mode=="restore"&&!CanRestore(target,analysis))throw new InvalidDataException("Workshop restoration requires the actual analyzed target; imported tables have no verified source identity.");
            if(File.Exists(path)||File.Exists(path+".meta"))throw new IOException("Existing Workshop resource is protected.");
            string meta=path+".meta",temp=meta+".tmp_"+Guid.NewGuid().ToString("N");
            bool ownsTable=false;
            try {
                WorkshopCore.SaveNew(table,path,token);ownsTable=true;
                string digest=WorkshopCore.Hash(path);
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var writer=new StreamWriter(stream,Utf8))
                    writer.Write("FGS-WORKSHOP-1\n"+mode+"\n"+Encode(target.Input)+"\n"+Encode(target.Value)+"\n"+digest+"\n");
                token.ThrowIfCancellationRequested();target.RequireCurrent();
                File.Move(temp,meta);
            }catch{if(ownsTable)NativeLibraryTools.DeleteTemp(path);throw;}
            finally{NativeLibraryTools.DeleteTemp(temp);}
        }
        internal static WorkshopTaskTable Load(string path,MediaProbeIdentity target)
        {
            if(!IsBound(path)||target==null)throw new InvalidDataException("Missing Workshop target identity.");
            target.RequireCurrent();
            if(!File.Exists(path+".meta")||new FileInfo(path+".meta").Length>65536)throw new InvalidDataException("Workshop resource metadata missing or invalid.");
            string[] lines=File.ReadAllLines(path+".meta",Utf8);
            if(lines.Length!=5||lines[0]!="FGS-WORKSHOP-1"||!ValidMode(lines[1])||
                !string.Equals(Decode(lines[2]),target.Input,StringComparison.OrdinalIgnoreCase)||Decode(lines[3])!=target.Value)
                throw new InvalidDataException("Workshop task resource belongs to a different or changed target.");
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                string digest;
                using(var sha=SHA256.Create())digest=BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
                if(digest!=lines[4])throw new InvalidDataException("Workshop task resource hash mismatch.");
                stream.Position=0;
                using(var reader=new StreamReader(stream,Utf8,true,65536))return new WorkshopTaskTable(lines[1],GrainTable.Read(reader));
            }
        }
        internal static void RequireCopyTarget(MediaProbeInfo info,IDictionary<string,string> s)
        {
            if(info==null||info.Identity==null||info.IsHdr||info.IsInterlaced||info.VideoStreamCount!=1||
                info.VideoCodec!="av1"||!string.Equals(Path.GetExtension(info.PathValue),".mkv",StringComparison.OrdinalIgnoreCase)||
                (info.FormatName??"").IndexOf("matroska",StringComparison.OrdinalIgnoreCase)<0||
                (info.PixelFormat!="yuv420p"&&info.PixelFormat!="yuv420p10le")||Get(s,"FG_CONTAINER")!="MKV"||
                Get(s,"FG_ENCODE_PREVIEW")=="1"||Get(s,"FG_AV1_COPY_FAST")=="false")
                throw new InvalidDataException("Workshop experimental copy requires a full SDR progressive single-video AV1 MKV -> MKV direct route; other routes are not admitted.");
            decimal start;
            if(!decimal.TryParse(info.VideoStartTime,NumberStyles.Float,CultureInfo.InvariantCulture,out start)||start!=0)
                throw new InvalidDataException("Workshop requires a proved zero video origin.");
            info.Identity.RequireCurrent();
        }
        internal static void RequireCopyAdmission(MediaProbeInfo info,IDictionary<string,string> s)
        {
            RequireCopyTarget(info,s);
            Load(Get(s,"FG_AV1_GRAIN_TABLE"),info.Identity);
        }
        internal static bool Admit(MediaProbeInfo info,IDictionary<string,string> s,bool copy,out string reason)
        {
            reason="";if(!Selected(s))return true;
            try {
                if(copy)RequireCopyAdmission(info,s);
                else WorkshopSvtCore.RequireAdmission(info,s);
                return true;
            }catch(Exception ex){reason=ex.Message;return false;}
        }
        private static string Cancellable(Func<bool> cancelled,Func<CancellationToken,string> action)
        {
            using(var cts=new CancellationTokenSource())
            using(var timer=new Timer(delegate(object unused){try{if(cancelled())cts.Cancel();}catch(ObjectDisposedException){}},null,0,100))
            {
                if(cancelled())cts.Cancel();
                string result=action(cts.Token);
                if(cancelled())throw new OperationCanceledException();
                return result;
            }
        }
        // Count actual frame headers per packet, not just decoded PTS. Hidden
        // frames and show_existing_frame are not covered by the current writer
        // proof and are explicitly rejected, including when packet counts agree.
        internal static void TraceVisible(string ffmpeg,string path,GrainFrameClock clock,GrainTable expected,string cwd,CancellationToken token)
        {TraceVisibleOrdered(ffmpeg,path,clock,expected,cwd,token,null);}
        private static void TraceVisibleOrdered(string ffmpeg,string path,GrainFrameClock clock,GrainTable expected,string cwd,CancellationToken token,IList<long> packetOrder)
        {
            var boundaries=clock.Boundaries();
            int count=0,headers=0,show=-1,existing=-1,grain=-1,seed=-1;
            Exception failure=null;var sync=new object();
            Action finish=delegate {
                if(count==0)return;
                if(count>clock.Pts.Count||headers!=1||show!=1||existing!=0)
                    throw new InvalidDataException("Workshop hidden/reused/multiple AV1 frame headers at packet "+(count-1));
                if(expected!=null)
                {
                    int display=packetOrder==null?count-1:checked((int)packetOrder[count-1]);
                    GrainEvent e=expected.At(boundaries[display]);bool enabled=e!=null&&e.Enabled;
                    if((enabled&&grain!=1)||(!enabled&&grain==1)||(enabled&&seed!=((e.Seed+10956)&65535)))
                        throw new InvalidDataException("Workshop grain enable/seed mismatch at packet "+(count-1));
                }
            };
            int code=NativeLibraryTools.RunProcess(ffmpeg,new[]{"-hide_banner","-nostdin","-nostats","-loglevel","info","-copyts","-i",path,"-map","0:v:0","-c","copy","-bsf:v","trace_headers","-f","null","-"},cwd,token,line=>{
                lock(sync)
                {
                    if(failure!=null)return;
                    int tag=line.IndexOf("[trace_headers @",StringComparison.Ordinal);
                    if(tag<0)return;
                    try{
                        string body=line.Substring(line.IndexOf(']',tag)+1).Trim();
                        if(body.StartsWith("Packet:",StringComparison.Ordinal)){finish();count++;headers=0;show=existing=grain=seed=-1;return;}
                        if(count==0)return;
                        if(body=="Frame Header"){headers++;return;}
                        if(body.IndexOf("show_frame",StringComparison.Ordinal)<0&&body.IndexOf("show_existing_frame",StringComparison.Ordinal)<0&&
                           body.IndexOf("apply_grain",StringComparison.Ordinal)<0&&body.IndexOf("grain_seed",StringComparison.Ordinal)<0)return;
                        var m=Regex.Match(body,@"^\d+\s+(show_frame|show_existing_frame|apply_grain|grain_seed)\s+[01]+\s+=\s+(\d+)\s*$");
                        if(!m.Success)return;
                        int value=int.Parse(m.Groups[2].Value,CultureInfo.InvariantCulture);
                        switch(m.Groups[1].Value){
                            case "show_frame":show=value;break;
                            case "show_existing_frame":existing=value;break;
                            case "apply_grain":grain=value;break;
                            case "grain_seed":seed=value;break;
                        }
                    }catch(Exception ex){failure=ex;}
                }
            });
            if(failure!=null)throw failure;
            if(code!=0)throw new IOException("Workshop trace_headers failed: "+code);
            finish();
            if(count!=clock.Pts.Count)throw new InvalidDataException("Workshop trace packet/frame count mismatch.");
        }
        // Native RIFE IVF has an exact rational frame clock and a presentation
        // index per temporal unit. Read packet headers (not decoded pixels);
        // do not treat coded order as presentation order when NVENC reorders.
        internal static GrainFrameClock ReadRifeIvfClock(string path, long expectedFrames,
            int expectedNum,int expectedDen, CancellationToken token,out List<long> packetOrder)
        {
            using(var fs=File.OpenRead(path))
            using(var reader=new BinaryReader(fs))
            {
                if(reader.ReadUInt32()!=0x46494b44||reader.ReadUInt16()!=0||reader.ReadUInt16()!=32||reader.ReadUInt32()!=0x31305641)
                    throw new InvalidDataException("RIFE AV1 IVF header mismatch.");
                if(reader.ReadUInt16()==0||reader.ReadUInt16()==0)throw new InvalidDataException("RIFE AV1 IVF geometry missing.");
                uint num=reader.ReadUInt32(),den=reader.ReadUInt32(),count=reader.ReadUInt32();reader.ReadUInt32();
                if(num==0||den==0||num>int.MaxValue||den>int.MaxValue||
                   (long)num*expectedDen!=(long)den*expectedNum||count!=expectedFrames||count==0||count>int.MaxValue)
                    throw new InvalidDataException("RIFE AV1 IVF count/rate mismatch.");
                packetOrder=new List<long>();
                var seen=new HashSet<long>();
                while(fs.Position<fs.Length)
                {
                    token.ThrowIfCancellationRequested();
                    if(fs.Length-fs.Position<12)throw new InvalidDataException("Truncated RIFE IVF packet header.");
                    uint size=reader.ReadUInt32();ulong pts=reader.ReadUInt64();
                    if(size==0||size>fs.Length-fs.Position||pts>=count||!seen.Add((long)pts))
                        throw new InvalidDataException("RIFE IVF invalid/repeated presentation index or truncated packet.");
                    packetOrder.Add((long)pts);
                    fs.Seek(size,SeekOrigin.Current);
                }
                if(packetOrder.Count!=count)throw new InvalidDataException("RIFE IVF packet count mismatch.");
                var ordered=new List<long>(packetOrder);ordered.Sort();
                return new GrainFrameClock(ordered,count,(int)den,(int)num);
            }
        }

        // Native RIFE bound tables use an explicit in-process IVF writer.
        // Ordinary grav1synth and the legacy copy/SVT contracts are unchanged.
        // The pre-pass validates the raw packet/OBU bit boundaries, and maps
        // hidden coded headers to the later actual presentation via slots.
        internal static string WriteRifeReferenceIvf(string ffmpeg,string raw,string output,GrainFrameClock clock,
            IList<long> order,GrainTable mapped,string cwd,CancellationToken token)
        {
            using(var writer=new RifeIvfReferenceWriter(raw,clock,order,mapped,token))
            using(var before=new GrainReferenceVerifier(clock,null,order))
            {
                RunRifeReferenceTrace(ffmpeg,raw,cwd,token,line=>{writer.Feed(line);before.Feed(line);});
                writer.Complete();string topology=before.Finish();
                writer.Write(output);
                return topology;
            }
        }
        private static void RunRifeReferenceTrace(string ffmpeg,string path,string cwd,CancellationToken token,Action<string> feed)
        {
            Exception failure=null;var sync=new object();var diagnostic=new Queue<string>();
            int code=NativeLibraryTools.RunProcess(ffmpeg,new[]{"-hide_banner","-nostdin","-nostats","-loglevel","info","-copyts","-i",path,
                "-map","0:v:0","-c","copy","-bsf:v","trace_headers","-f","null","-"},cwd,token,line=>{
                lock(sync){
                    if(failure!=null)return;
                    if(line.IndexOf("[trace_headers @",StringComparison.Ordinal)>=0 &&
                        (line.Contains("Packet:")||line.Contains("Frame Header")||line.Contains("show_frame")||line.Contains("show_existing_frame")||
                         line.Contains("frame_to_show_map_idx")||line.Contains("refresh_frame_flags")||line.Contains("order_hint")||line.Contains("apply_grain"))){
                        if(diagnostic.Count==32)diagnostic.Dequeue();diagnostic.Enqueue(line.Substring(0,Math.Min(line.Length,256)));
                    }
                    try{feed(line);}catch(Exception ex){failure=ex;}
                }
            });
            if(failure!=null)throw new InvalidDataException(failure.Message+"\n[RIFE Workshop bounded trace] "+string.Join(" | ",diagnostic.ToArray()),failure);
            if(code!=0)throw new IOException("RIFE Workshop trace_headers failed: "+code+"\n[RIFE Workshop bounded trace] "+string.Join(" | ",diagnostic.ToArray()));
            token.ThrowIfCancellationRequested();
        }
        internal static string VerifyRifeReferenceIvf(string ffmpeg,string path,GrainFrameClock clock,IList<long> order,
            GrainTable mapped,string topology,string cwd,CancellationToken token)
        {
            using(var after=new GrainReferenceVerifier(clock,mapped,order)){
                RunRifeReferenceTrace(ffmpeg,path,cwd,token,after.Feed);
                if(after.Finish()!=topology)throw new InvalidDataException("RIFE Workshop reference topology changed.");
                return "displayed="+after.Shown+" hidden="+after.Hidden+" reused="+after.Reused+" full_grain_fields="+after.SyntaxFields;
            }
        }
        internal static void AttachRife(BridgeExecutionStage apply,IList<string> args,
            string ffmpeg,string resource,string rawIvf,string grainIvf,string work,MediaProbeInfo info,
            int numerator,int denominator,int percent,BridgeExecutionStage mux)
        {
            GrainFrameClock clock=null;GrainTable mapped=null;List<long> originalOrder=null;long frames=0;
            string topology=null;
            // This is a deliberate, narrowly scoped writer selection, not an
            // implicit fallback after grav1synth has failed.
            apply.ToolPath=ffmpeg;apply.StageText="RIFE / AV1 Workshop reference-slot metadata";
            apply.ShouldRun=delegate{return false;};
            var validateEncode=apply.BeforeRunPreparation;apply.BeforeRunPreparation=null;
            apply.PrepareWithCancellation=delegate(Func<bool> cancelled){return Cancellable(cancelled,token=>{
                string notice=validateEncode==null?"":validateEncode();
                var bound=Load(resource,info.Identity);
                frames=RifeHevcCore.OutputFrameCount(work);
                clock=ReadRifeIvfClock(rawIvf,frames,numerator,denominator,token,out originalOrder);
                mapped=bound.Table.MapStyleClock(clock,0).Scale(percent);
                bool active=false;foreach(GrainEvent e in mapped.Events)if(e.Enabled){active=true;break;}
                if(!active)throw new InvalidDataException("RIFE Workshop output contains no active grain models.");
                int at=args.IndexOf("--grain");
                if(at<0||at+1>=args.Count||args[at+1]!=resource)throw new InvalidDataException("RIFE Workshop table argument boundary changed.");
                topology=WriteRifeReferenceIvf(ffmpeg,rawIvf,grainIvf,clock,originalOrder,mapped,work,token);
                return notice+"\n[RIFE Workshop] FGS reference-slot IVF metadata writer (not grav1synth); "+bound.Mode+" mapped on "+frames+
                    " actual output presentation indices; strength "+percent+"% once; no pixel re-encode.";
            });};
            mux.PrepareWithCancellation=delegate(Func<bool> cancelled){return Cancellable(cancelled,token=>{
                List<long> order;
                var actual=ReadRifeIvfClock(grainIvf,frames,numerator,denominator,token,out order);
                EqualFullClock(clock,actual);
                if(order.Count!=originalOrder.Count)throw new InvalidDataException("RIFE Workshop packet order changed.");
                for(int i=0;i<order.Count;i++)if(order[i]!=originalOrder[i])throw new InvalidDataException("RIFE Workshop packet PTS changed.");
                string proof=VerifyRifeReferenceIvf(ffmpeg,grainIvf,actual,order,mapped,topology,work,token);
                info.Identity.RequireCurrent();
                return "[RIFE Workshop] exact encoded clock, reference topology and full effective displayed grain model/seed verified; "+proof;
            });};
        }
        internal static void AttachRifeClockVerification(BridgeExecutionStage mux,string rawIvf,string grainIvf,string work,int numerator,int denominator)
        {
            mux.PrepareWithCancellation=delegate(Func<bool> cancelled){return Cancellable(cancelled,token=>{
                long frames=RifeHevcCore.OutputFrameCount(work);List<long> sourceOrder,outputOrder;
                var source=ReadRifeIvfClock(rawIvf,frames,numerator,denominator,token,out sourceOrder);
                if(string.Equals(rawIvf,grainIvf,StringComparison.OrdinalIgnoreCase))
                    return "[RIFE AV1] exact encoded frame count, presentation indices and rational clock verified.";
                var output=ReadRifeIvfClock(grainIvf,frames,numerator,denominator,token,out outputOrder);
                EqualFullClock(source,output);
                for(int i=0;i<sourceOrder.Count;i++)if(sourceOrder[i]!=outputOrder[i])
                    throw new InvalidDataException("RIFE AV1 grain writer changed coded packet PTS/order.");
                return "[RIFE AV1] grain writer retained every encoded frame index and the rational clock.";
            });};
        }
        private static void EqualFullClock(GrainFrameClock source,GrainFrameClock output)
        {
            if(source.Pts.Count!=output.Pts.Count)throw new InvalidDataException("Workshop full frame count mismatch.");
            source.ProveSlice(output,0);
        }
        internal static void AttachCopy(BridgeExecutionRequest request,BridgeExecutionStage apply,BridgeExecutionStage verify,
            IList<string> args,string input,string stageOutput,MediaProbeInfo info,IDictionary<string,string> s)
        {
            string resource=Get(s,"FG_AV1_GRAIN_TABLE"),mappedPath=Path.Combine(request.WorkingDirectory,"__FGS_GW_MAP_"+Guid.NewGuid().ToString("N")+".tbl");
            request.TemporaryFiles.Add(mappedPath);
            GrainFrameClock clock=null;GrainTable mapped=null;
            int percent=Av1GrainStrengthCore.Read(s);
            var previous=apply.PrepareWithCancellation;
            apply.PrepareWithCancellation=delegate(Func<bool> cancelled){
                string notice=previous==null?"":previous(cancelled);
                return notice+Cancellable(cancelled,token=>{
                    var bound=Load(resource,info.Identity);
                    clock=WorkshopCore.ProbeFrameClock(request.ToolPath,input,true,request.WorkingDirectory,token);
                    TraceVisible(request.ToolPath,input,clock,null,request.WorkingDirectory,token);
                    mapped=(bound.Mode=="restore"?bound.Table.MapVerifiedSourceSlice(clock,clock,0):bound.Table.MapStyleClock(clock,0)).Scale(percent);
                    bool active=false;foreach(GrainEvent e in mapped.Events)if(e.Enabled){active=true;break;}
                    if(!active)throw new InvalidDataException("Workshop mapped table has no active model in the target.");
                    WorkshopCore.SaveNew(mapped,mappedPath,token);
                    int index=args.IndexOf("--grain");if(index<0||args[index+1]!=resource)throw new InvalidDataException("Workshop grain argument boundary changed.");
                    args[index+1]=mappedPath;
                    apply.OriginalArguments=new List<string>(args);apply.DirectArguments=SharedFrucCore.JoinArguments(args);
                    return "[Workshop] "+bound.Mode+"; actual packet/frame clock and visible headers proved; "+clock.Pts.Count+" frames; strength "+percent+"% applied once.";
                });
            };
            verify.PrepareWithCancellation=delegate(Func<bool> cancelled){return Cancellable(cancelled,token=>{
                if(clock==null||mapped==null)throw new InvalidDataException("Workshop mapped table is not prepared.");
                var actual=WorkshopCore.ProbeFrameClock(request.ToolPath,stageOutput,true,request.WorkingDirectory,token);
                EqualFullClock(clock,actual);
                TraceVisible(request.ToolPath,stageOutput,actual,mapped,request.WorkingDirectory,token);
                var output=WorkshopCore.Probe(request.ToolPath,stageOutput,request.WorkingDirectory,token);
                if(output.Width!=info.Width||output.Height!=info.Height||output.PixelFormat!=info.PixelFormat||
                   output.ColorRange!=info.ColorRange||output.ColorSpace!=info.ColorSpace||output.ColorPrimaries!=info.ColorPrimaries||output.ColorTransfer!=info.ColorTransfer)
                    throw new InvalidDataException("Workshop output format or color signal changed.");
                info.Identity.RequireCurrent();
                return "[Workshop] final staged MKV exact PTS, terminal duration, visible headers, grain enable/seed and format verified before publication.";
            });};
        }
    }

    // Applied tables are ordinary TBLs owned by the live per-file queue.
    // The lease lets another FGS process distinguish live and abandoned sessions.
    internal static class WorkshopTemporaryTables
    {
        private static readonly object Sync = new object();
        private static readonly Regex TableName = new Regex(
            @"_[0-9a-f]{12}\.tbl(?:\.tmp_[0-9a-f]{32})?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly HashSet<string> Reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static FileStream lease;
        private static string session;
        private static string Root { get { return Path.Combine(Path.GetTempPath(), "FGS-Workshop-Tasks"); } }

        internal static bool IsInTemporaryStorage(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            return Path.GetFullPath(path).StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsTemporary(string path)
        {
            if (!IsInTemporaryStorage(path)) return false;
            string directory = Path.GetDirectoryName(Path.GetFullPath(path));
            Guid id;
            return Guid.TryParseExact(Path.GetFileName(directory), "N", out id)
                && string.Equals(Path.GetDirectoryName(directory), Root, StringComparison.OrdinalIgnoreCase)
                && TableName.IsMatch(Path.GetFileName(path));
        }

        internal static string Allocate(string stem)
        {
            lock (Sync)
            {
                if (lease == null)
                {
                    Directory.CreateDirectory(Root);
                    RequireRealDirectory(Root);
                    string directory = Path.Combine(Root, Guid.NewGuid().ToString("N"));
                    var handle = new FileStream(directory + ".lease", FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
                    try { Directory.CreateDirectory(directory); }
                    catch { handle.Dispose(); NativeLibraryTools.DeleteTemp(directory + ".lease"); throw; }
                    session = directory;
                    lease = handle;
                }
                string path = Path.Combine(session, stem + "_" + Guid.NewGuid().ToString("N").Substring(0, 12) + ".tbl");
                Reserved.Add(path);
                return path;
            }
        }

        internal static bool IsReserved(string path)
        {
            lock (Sync) return Reserved.Contains(path);
        }

        internal static void FinishCreation(string path)
        {
            lock (Sync) Reserved.Remove(path);
        }

        internal static void AbandonCreation(string path)
        {
            lock (Sync)
            {
                if (Reserved.Remove(path)) NativeLibraryTools.DeleteTemp(path);
            }
        }

        internal static void RemoveUnreferenced(HashSet<string> retained)
        {
            lock (Sync)
            {
                if (lease == null) return;
                retained.UnionWith(Reserved);
                CleanTables(session, retained);
            }
        }

        internal static void RecoverAbandoned()
        {
            try
            {
                if (!Directory.Exists(Root)) return;
                RequireRealDirectory(Root);
                foreach (string path in Directory.EnumerateFiles(Root, "*.lease"))
                {
                    Guid id;
                    if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out id)) continue;
                    string directory = Path.Combine(Root, id.ToString("N"));
                    lock (Sync)
                    {
                        if (string.Equals(directory, session, StringComparison.OrdinalIgnoreCase)) continue;
                        try
                        {
                            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) continue;
                            // Opening an existing lease is exclusive, including across Classic and Compact.
                            bool removed;
                            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                                removed = RemoveSession(directory);
                            if (removed) NativeLibraryTools.DeleteTemp(path);
                        }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal static void CloseSession()
        {
            lock (Sync)
            {
                if (lease == null) return;
                bool removed = RemoveSession(session);
                lease.Dispose();
                if (removed) NativeLibraryTools.DeleteTemp(session + ".lease");
                session = null;
                lease = null;
                Reserved.Clear();
            }
        }

        private static void CleanTables(string directory, ISet<string> retained)
        {
            try
            {
                if (!Directory.Exists(directory)) return;
                RequireRealDirectory(Root);
                RequireRealDirectory(directory);
                foreach (string path in Directory.EnumerateFiles(directory))
                {
                    if (!TableName.IsMatch(Path.GetFileName(path))) continue;
                    int stage = path.LastIndexOf(".tbl.tmp_", StringComparison.OrdinalIgnoreCase);
                    string table = stage < 0 ? path : path.Substring(0, stage + 4);
                    if (retained == null || !retained.Contains(table)) NativeLibraryTools.DeleteTemp(path);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static bool RemoveSession(string directory)
        {
            CleanTables(directory, null);
            try
            {
                if (Directory.Exists(directory))
                {
                    RequireRealDirectory(Root);
                    RequireRealDirectory(directory);
                    Directory.Delete(directory, false);
                }
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private static void RequireRealDirectory(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Workshop temporary storage cannot be a directory link: " + path);
        }
    }

    internal static class WorkshopCore
    {
        internal const string FgHash="56df534a0be76994e31322dc7f20389b369245418f237064b155f36500f032bc";
        internal const string ScdHash="11135ef5a34bc0f3d30f9f87b2a85e2d72bccc3c2201f588992afc886f726806";
        private static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
        private static readonly Encoding Utf8=new UTF8Encoding(false,true);
        internal static string Seconds(ulong ticks) {return ((decimal)ticks/GrainTable.TicksPerSecond).ToString("0.#######",Inv);}
        internal static ulong ParseSeconds(string text)
        {
            decimal sec;
            string[] parts=(text??"").Trim().Split(':');
            if(parts.Length==1){
                if(!decimal.TryParse(parts[0],NumberStyles.AllowDecimalPoint,Inv,out sec)||sec<0)
                    throw new ArgumentException("Enter seconds or HH:MM:SS.");
            }else{
                ulong hours=0,minutes;
                if((parts.Length!=2&&parts.Length!=3)||
                    (parts.Length==3&&!ulong.TryParse(parts[0],NumberStyles.None,Inv,out hours))||
                    !ulong.TryParse(parts[parts.Length-2],NumberStyles.None,Inv,out minutes)||
                    (parts.Length==3&&minutes>=60)||
                    !decimal.TryParse(parts[parts.Length-1],NumberStyles.AllowDecimalPoint,Inv,out sec)||sec<0||sec>=60)
                    throw new ArgumentException("Enter seconds or HH:MM:SS.");
                sec=hours*3600m+minutes*60m+sec;
            }
            decimal ticks=sec*GrainTable.TicksPerSecond;
            if(ticks!=decimal.Truncate(ticks))throw new ArgumentException("Time precision exceeds 100 ns.");
            return checked((ulong)ticks);
        }
        internal static GrainTable Read(string path)
        {
            using(var reader=new StreamReader(path,Utf8,true,65536))return GrainTable.Read(reader);
        }
        internal static GrainTable ReadCancellable(string path,CancellationToken token)
        {
            using(var reader=new StreamReader(path,Utf8,true,65536))return GrainTable.ReadCancellable(reader,token);
        }
        internal static void SaveCreative(GrainTable table,string path,int kind,ulong start,ulong end,ulong duration,ulong sample,int percent,CancellationToken token)
        {
            path=Path.GetFullPath(path);
            if(File.Exists(path))throw new IOException("Existing table is protected: "+path);
            string temp=path+".tmp_"+Guid.NewGuid().ToString("N");
            try{
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var writer=new StreamWriter(stream,Utf8,65536))table.WriteCreative(writer,kind,start,end,duration,sample,percent,token);
                token.ThrowIfCancellationRequested();
                File.Move(temp,path);
            }finally{NativeLibraryTools.DeleteTemp(temp);}
        }
        internal static void SaveNew(GrainTable table,string path,CancellationToken token)
        {
            path=Path.GetFullPath(path);
            if(File.Exists(path))throw new IOException("Existing table is protected: "+path);
            string temp=path+".tmp_"+Guid.NewGuid().ToString("N");
            try
            {
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var writer=new StreamWriter(stream,Utf8,65536))table.WriteForGrav1synth(writer);
                token.ThrowIfCancellationRequested();
                File.Move(temp,path);
            }
            finally { NativeLibraryTools.DeleteTemp(temp); }
        }
        internal static string Hash(string path)
        {
            using(var file=File.OpenRead(path))
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","").ToLowerInvariant();
        }
        private const string AnalyzerDevDirectory = "FGS_GRAIN_WORKSHOP_DEV_DIR";

        internal static string ResolveAnalyzerDirectory(string root, out bool useLocalHashes)
        {
            string stable = Path.Combine(root, "_GrainWorkshop");
            string developer = Path.Combine(root, "experiments", "GrainWorkshop", "runtime");
            string legacy = Path.Combine(root, "GrainWorkshop_TestTools");
            string local = Environment.GetEnvironmentVariable(AnalyzerDevDirectory);
            if (!string.IsNullOrWhiteSpace(local))
            {
                if (!Path.IsPathRooted(local)) throw new InvalidDataException(AnalyzerDevDirectory + " requires an absolute path.");
                local = Path.GetFullPath(local).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (string.Equals(local, stable, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(local, legacy, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(AnalyzerDevDirectory + " requires a separate developer build directory.");
                useLocalHashes = true;
                return local;
            }

            useLocalHashes = false;
            if (File.Exists(Path.Combine(stable, "SvtFgEssential.exe"))) return stable;
            if (Directory.Exists(developer))
            {
                useLocalHashes = true;
                return developer;
            }
            return Directory.Exists(legacy) ? legacy : stable;
        }

        private static string LocalAnalyzerHash(string directory, string name)
        {
            string value = null;
            foreach (string line in File.ReadLines(Path.Combine(directory, "SHA256SUMS.txt")))
            {
                if (!line.EndsWith("  " + name, StringComparison.Ordinal)) continue;
                if (value != null || !Regex.IsMatch(line, @"^[0-9a-fA-F]{64}  "))
                    throw new InvalidDataException("Invalid SHA256SUMS.txt entry for " + name);
                value = line.Substring(0, 64).ToLowerInvariant();
            }
            if (value == null) throw new InvalidDataException("SHA256SUMS.txt is missing an entry for " + name);
            return value;
        }

        private static void VerifyTool(string path,string hash)
        {
            if(!File.Exists(path))throw new FileNotFoundException("Grain Workshop analyzer missing. Extract the complete Stable package or build the developer runtime with experiments/GrainWorkshop/build_ucrt64.sh.",path);
            if(Hash(path)!=hash)throw new InvalidDataException("Analyzer SHA-256 mismatch: "+path);
        }
        internal static string NewWork()
        {
            string path=Path.Combine(Path.GetTempPath(),"FGS_GW_"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);return path;
        }
        // Match the encoder workspace policy. VIDEO refers to the analysis
        // source, which may differ from the main window's current input.
        internal static string AnalysisWorkRoot(string source,string mode,string custom)
        {
            if(string.Equals(mode,"SYSTEM",StringComparison.OrdinalIgnoreCase))
                return Path.Combine(Path.GetTempPath(),"FilmGrain_Studio");
            if(string.Equals(mode,"CUSTOM",StringComparison.OrdinalIgnoreCase))
            {
                if(string.IsNullOrWhiteSpace(custom))throw new ArgumentException("Custom temporary directory is not configured.");
                return Path.Combine(Path.GetFullPath(custom),"FilmGrain_Studio");
            }
            return Path.GetDirectoryName(Path.GetFullPath(source));
        }
        private static string NewAnalysisWork(string root)
        {
            string path=Path.Combine(root,"FGS_GW_"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);return path;
        }
        internal static void Clean(string path)
        {
            try{Directory.Delete(path,true);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        internal static MediaProbeInfo Probe(string ffmpeg,string path,string cwd,CancellationToken token)
        {
            string probe=Path.Combine(Path.GetDirectoryName(ffmpeg),"ffprobe.exe");
            var identity=MediaProbeIdentity.Capture(path,probe);
            var json=new StringBuilder();
            int code=NativeLibraryTools.RunProcess(probe,new[]{"-v","error","-show_entries",MediaProbeInfo.ProbeEntries,"-of","json",path},cwd,token,
                line=>{lock(json)json.AppendLine(line);});
            if(code!=0)throw new IOException("FFprobe exit "+code+": "+json);
            var info=MediaProbeInfo.Parse(path,json.ToString());info.Identity=identity;
            if(!info.HasVideo || info.Width<=0 || info.Height<=0)throw new InvalidDataException("No video stream.");
            identity.RequireCurrent();return info;
        }
        // Read actual integer timestamps and the last decoded duration. For a
        // consumer AV1 stream also prove one strictly ordered packet per decoded
        // frame. This is a clock gate, not a hidden-OBU or pixel-identity proof.
        internal static GrainFrameClock ProbeFrameClock(string ffmpeg,string path,bool consumer,string cwd,CancellationToken token)
        {
            string probe=Path.Combine(Path.GetDirectoryName(ffmpeg),"ffprobe.exe");
            var identity=MediaProbeIdentity.Capture(path,probe);
            var frames=new List<long>();var packets=new List<long>();
            long frameDuration=0,packetDuration=0;int num=0,den=0;
            Exception error=null;var sync=new object();
            var args=new List<string>{"-v","error","-select_streams","v:0","-show_frames"};
            if(consumer)args.Add("-show_packets");
            args.AddRange(new[]{"-show_entries",consumer?"stream=time_base:frame=pts,duration:packet=pts,duration":"stream=time_base:frame=pts,duration","-of","compact=p=1:nk=0",path});
            int code=NativeLibraryTools.RunProcess(probe,args,cwd,token,delegate(string line){
                lock(sync)
                {
                    if(error!=null||string.IsNullOrWhiteSpace(line))return;
                    try
                    {
                        var fields=line.Split('|');var values=new Dictionary<string,string>(StringComparer.Ordinal);
                        for(int i=1;i<fields.Length;i++){int k=fields[i].IndexOf('=');if(k>0)values[fields[i].Substring(0,k)]=fields[i].Substring(k+1);}
                        if(fields[0]=="stream")
                        {
                            var tb=values["time_base"].Split('/');
                            if(num!=0||tb.Length!=2)throw new InvalidDataException("Unexpected clock stream.");
                            num=int.Parse(tb[0],Inv);den=int.Parse(tb[1],Inv);
                        }
                        else if(fields[0]=="frame"||fields[0]=="packet")
                        {
                            long pts=long.Parse(values["pts"],Inv),duration=long.Parse(values["duration"],Inv);
                            var list=fields[0]=="frame"?frames:packets;
                            if(pts<0||duration<0||(list.Count>0&&pts<=list[list.Count-1]))
                                throw new InvalidDataException("Missing, negative, repeated or reordered media timestamp.");
                            list.Add(pts);
                            if(fields[0]=="frame")frameDuration=duration;else packetDuration=duration;
                        }
                        else if(fields[0]!="side_data")
                            throw new InvalidDataException("Unexpected FFprobe clock output: "+line);
                    }
                    catch(Exception ex){error=ex;}
                }
            });
            if(code!=0)throw new IOException("FFprobe clock exit "+code,error);
            if(error!=null)throw new InvalidDataException("Workshop clock probe failed: "+error.Message,error);
            if(frames.Count==0||frameDuration<=0)throw new InvalidDataException("Missing actual terminal decoded frame duration.");
            if(consumer)
            {
                if(packets.Count!=frames.Count||packetDuration<=0||packetDuration!=frameDuration)
                    throw new InvalidDataException("Workshop consumer packet/frame counts or terminal duration differ.");
                for(int i=0;i<frames.Count;i++)if(frames[i]!=packets[i])
                    throw new InvalidDataException("Workshop consumer packet/frame PTS differ at "+i);
            }
            identity.RequireCurrent();token.ThrowIfCancellationRequested();
            return new GrainFrameClock(frames,checked(frames[frames.Count-1]+frameDuration),num,den);
        }
        private static bool Unknown(string s){return string.IsNullOrEmpty(s)||s=="unknown"||s=="reserved"||s=="unspecified";}
        private static string Range(MediaProbeInfo m){return m.ColorRange=="pc"||m.PixelFormat.StartsWith("yuvj",StringComparison.Ordinal)?"pc":"tv";}
        private static void Check420(MediaProbeInfo m)
        {
            if((m.Width&1)!=0||(m.Height&1)!=0||Array.IndexOf(new[]{"yuv420p","yuvj420p","yuv420p10le","yuv420p10be"},m.PixelFormat)<0)
                throw new InvalidDataException("Workshop requires even-sized 8/10-bit 4:2:0. No implicit chroma or bit-depth reduction: "+m.PixelFormat);
        }
        // Match the existing advanced/LUT still-frame preview route. Analysis
        // also keeps one progressive frame per input frame and source time.
        private static string DeinterlacePrefix(MediaProbeInfo media)
        {
            return media.IsInterlaced?SharedHdrPreprocessCore.ResolveDeinterlaceParity("bwdif=mode=send_frame:parity=auto:deint=all,",media):"";
        }
        private static void Run(string exe,IList<string> args,string cwd,CancellationToken token,Action<string> log)
        {
            int code=NativeLibraryTools.RunProcess(exe,args,cwd,token,log);
            if(code!=0)throw new IOException(Path.GetFileName(exe)+" exit "+code);
        }
        private sealed class Clock
        {
            internal int Num,Den,FpsNum,FpsDen,Frames;
            internal readonly List<long> Pts=new List<long>();
            internal long LastDuration;
            internal volatile Exception Error;
            internal void Line(string line)
            {
                if(Error!=null)return;
                try
                {
                    if(line.IndexOf("showinfo",StringComparison.Ordinal)<0)return;
                    Match tb=Regex.Match(line,@"config in time_base:\s*(\d+)/(\d+)");
                    if(tb.Success)
                    {
                        int n=int.Parse(tb.Groups[1].Value,Inv),d=int.Parse(tb.Groups[2].Value,Inv);
                        if(n<=0||d<=0||(Num!=0&&(Num!=n||Den!=d)))throw new InvalidDataException("Changing analysis time base.");
                        Num=n;Den=d;return;
                    }
                    Match m=Regex.Match(line,@"\bn:\s*(\d+)\s+pts:\s*(-?\d+).*?\bduration:\s*(-?\d+).*?\bfmt:(\S+).*?\bi:(\S+)");
                    if(!m.Success)
                    {
                        if(Regex.IsMatch(line,@"\bn:\s*\d+\s+pts:"))throw new InvalidDataException("Missing decoded frame timestamp or duration: "+line);
                        return;
                    }
                    int i=int.Parse(m.Groups[1].Value,Inv);
                    long p=long.Parse(m.Groups[2].Value,Inv),duration=long.Parse(m.Groups[3].Value,Inv);
                    if(i!=Pts.Count||p<0||(i>0&&p<=Pts[i-1])||duration<0||m.Groups[4].Value!="yuv420p10le"||m.Groups[5].Value!="P")
                        throw new InvalidDataException("Unsupported or discontinuous decoded frame: "+line);
                    lock(Pts){Pts.Add(p);LastDuration=duration;}
                }
                catch(Exception ex){Error=ex;}
            }
            internal ulong Tick(long pts){return GrainClock.RationalTicks(checked((ulong)pts),Num,Den,true);}
            internal double StreamedSeconds()
            {
                lock(Pts){int n=Math.Min(Frames,Pts.Count);return n>0&&Num>0&&Den>0?(double)Pts[n-1]*Num/Den:double.NaN;}
            }
        }
        private static Process Make(string exe,IList<string> args,string cwd,bool stdin)
        {
            return new Process{StartInfo=new ProcessStartInfo(exe,SharedFrucCore.JoinArguments(args)){
                WorkingDirectory=cwd,UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardInput=stdin,RedirectStandardOutput=true,RedirectStandardError=true,
                StandardErrorEncoding=new UTF8Encoding(false),StandardOutputEncoding=new UTF8Encoding(false)}};
        }
        private static void Kill(Process p)
        {
            if(p==null)return;
            try{if(!p.HasExited)p.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        }
        private static byte[] ReadLine(Stream stream)
        {
            var result=new List<byte>(128);
            for(int i=0;i<8192;i++)
            {
                int b=stream.ReadByte();
                if(b<0){if(result.Count==0)return null;throw new EndOfStreamException("Truncated Y4M line.");}
                result.Add((byte)b);
                if(b==10)return result.ToArray();
            }
            throw new InvalidDataException("Y4M header too long.");
        }
        private static void Pump(Stream from,Stream to,Clock clock,MediaProbeInfo media,CancellationToken token,Action<string> log,
            ulong start,ulong? end,int stage,Action<WorkshopAnalysisProgress> progress)
        {
            byte[] header=ReadLine(from);
            if(header==null)throw new EndOfStreamException("No Y4M header.");
            string text=Encoding.ASCII.GetString(header);
            Match size=Regex.Match(text,@"^YUV4MPEG2\b.*?\bW(\d+)\s+H(\d+)\s+F(\d+):(\d+)\b");
            if(!size.Success || !Regex.IsMatch(text,@"\bC420p10(?:\s|$)") ||
                int.Parse(size.Groups[1].Value,Inv)!=media.Width||int.Parse(size.Groups[2].Value,Inv)!=media.Height)
                throw new InvalidDataException("Unexpected Y4M layout: "+text);
            clock.FpsNum=int.Parse(size.Groups[3].Value,Inv);clock.FpsDen=int.Parse(size.Groups[4].Value,Inv);
            if(clock.FpsNum<=0||clock.FpsDen<=0)throw new InvalidDataException("Invalid Y4M rate.");
            to.Write(header,0,header.Length);
            long bytes=checked((long)media.Width*media.Height*3);
            byte[] buffer=new byte[131072];
            var watch=Stopwatch.StartNew();
            double begin=(double)start/GrainTable.TicksPerSecond,finish=double.NaN,mediaDuration;
            if(double.TryParse(media.Duration,NumberStyles.Float,Inv,out mediaDuration)&&mediaDuration>begin&&!double.IsInfinity(mediaDuration))finish=mediaDuration;
            if(end.HasValue){double requested=(double)end.Value/GrainTable.TicksPerSecond;finish=double.IsNaN(finish)?requested:Math.Min(finish,requested);}
            var rate=new WorkshopAnalysisRate(begin,finish);
            double lastSample=0;
            while(true)
            {
                token.ThrowIfCancellationRequested();
                byte[] line=ReadLine(from);
                if(line==null)break;
                if(!Regex.IsMatch(Encoding.ASCII.GetString(line),@"^FRAME(?:\s|$)"))
                    throw new InvalidDataException("Invalid Y4M frame header.");
                to.Write(line,0,line.Length);
                long remaining=bytes;
                while(remaining>0)
                {
                    token.ThrowIfCancellationRequested();
                    int n=from.Read(buffer,0,(int)Math.Min(remaining,buffer.Length));
                    if(n<=0)throw new EndOfStreamException("Truncated Y4M frame.");
                    to.Write(buffer,0,n);remaining-=n;
                }
                clock.Frames++;
                double now=watch.Elapsed.TotalSeconds;
                if(now-lastSample>=0.7)
                {
                    log("[GW] "+clock.Frames+" frames streamed");
                    if(progress!=null)progress(rate.Sample(stage,clock.Frames,clock.StreamedSeconds(),now));
                    lastSample=now;
                }
            }
            to.Flush();
            if(progress!=null)progress(new WorkshopAnalysisProgress(stage,clock.Frames,true,double.NaN,0,double.NaN));
        }
        private static Clock StreamPass(string ffmpeg,string analyzer,IList<string> args,string source,MediaProbeInfo media,
            ulong start,ulong? end,string cwd,CancellationToken token,Action<string> log,int stage,Action<WorkshopAnalysisProgress> progress)
        {
            if(progress!=null)progress(new WorkshopAnalysisProgress(stage,0,false,double.NaN,0,double.NaN));
            var ff=new List<string>{"-hide_banner","-nostats","-loglevel","info","-nostdin","-copyts","-start_at_zero"};
            if(start>0)ff.AddRange(new[]{"-ss",Seconds(start)});
            if(end.HasValue)ff.AddRange(new[]{"-t",Seconds(checked(end.Value-start+5*GrainTable.TicksPerSecond))});
            ff.AddRange(new[]{"-noautorotate","-i",source,"-map","0:v:0","-an","-sn","-dn"});
            string range=Range(media)=="pc"?"full":"limited";
            string filter=DeinterlacePrefix(media)+"trim=start="+Seconds(start)+(end.HasValue?":end="+Seconds(end.Value):"")+
                ",scale=in_range="+range+":out_range="+range+",format=yuv420p10le,showinfo=checksum=0";
            ff.AddRange(new[]{"-vf",filter,"-pix_fmt","yuv420p10le","-color_range",Range(media),"-fps_mode","passthrough","-strict","-1","-f","yuv4mpegpipe","pipe:1"});
            var clock=new Clock();Exception pumpError=null;Thread pump=null;
            // Framework Process.Start creates a StreamWriter for redirected stdin
            // using Console.InputEncoding and AutoFlush, which can emit a BOM
            // before BaseStream is used. The pinned analyzers natively support
            // Windows named pipes. Keep the Y4M bytes entirely binary instead.
            string pipeName="FGS_GW_"+Guid.NewGuid().ToString("N");
            var binaryArgs=new List<string>(args);
            int input=binaryArgs.IndexOf("-");
            if(input<0)throw new InvalidDataException("Missing analyzer input placeholder.");
            binaryArgs[input]=@"\\.\pipe\"+pipeName;
            var security=new PipeSecurity();
            using(var identity=WindowsIdentity.GetCurrent())
                security.AddAccessRule(new PipeAccessRule(identity.User,PipeAccessRights.FullControl,AccessControlType.Allow));
            using(var pipe=new NamedPipeServerStream(pipeName,PipeDirection.Out,1,PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous,0,131072,security))
            using(var fg=Make(analyzer,binaryArgs,cwd,false))
            using(var decode=Make(ffmpeg,ff,cwd,false))
            {
                bool fgStarted=false,decodeStarted=false;
                var tail=new Queue<string>();
                Action<string> keep=delegate(string line){lock(tail){if(tail.Count>=20)tail.Dequeue();tail.Enqueue(line);}};
                try
                {
                    token.ThrowIfCancellationRequested();
                    fg.ErrorDataReceived+=delegate(object sender,DataReceivedEventArgs e){if(e.Data!=null){keep(e.Data);log(e.Data);}};
                    fg.OutputDataReceived+=delegate(object sender,DataReceivedEventArgs e){if(e.Data!=null){keep(e.Data);log(e.Data);}};
                    IAsyncResult connected=pipe.BeginWaitForConnection(null,null);
                    fgStarted=fg.Start();if(!fgStarted)throw new IOException("Analyzer start failed.");
                    fg.BeginErrorReadLine();fg.BeginOutputReadLine();
                    var connecting=Stopwatch.StartNew();
                    using(WaitHandle waiting=connected.AsyncWaitHandle)
                    {
                        while(!waiting.WaitOne(50))
                        {
                            token.ThrowIfCancellationRequested();
                            if(fg.HasExited) {fg.WaitForExit();lock(tail)throw new IOException("Analyzer failed to open the binary pipe: "+fg.ExitCode+"\n"+string.Join("\n",tail.ToArray()));}
                            if(connecting.ElapsedMilliseconds>15000)throw new TimeoutException("Analyzer did not connect to binary Y4M pipe.");
                        }
                        pipe.EndWaitForConnection(connected);
                    }
                    decode.ErrorDataReceived+=delegate(object sender,DataReceivedEventArgs e){
                        if(e.Data==null)return;clock.Line(e.Data);
                        if(e.Data.IndexOf("showinfo",StringComparison.Ordinal)<0)keep(e.Data);
                    };
                    decodeStarted=decode.Start();if(!decodeStarted)throw new IOException("FFmpeg start failed.");
                    decode.BeginErrorReadLine();
                    pump=new Thread(delegate(){
                        try{using(Stream sourceStream=decode.StandardOutput.BaseStream)
                            using(Stream output=pipe)Pump(sourceStream,output,clock,media,token,log,start,end,stage,progress);}
                        catch(Exception ex){pumpError=ex;Kill(decode);Kill(fg);}
                    });pump.IsBackground=true;pump.Start();
                    while(pump.IsAlive||!decode.HasExited||!fg.HasExited)
                    {
                        token.ThrowIfCancellationRequested();
                        if(fg.HasExited&&fg.ExitCode!=0){Kill(decode);break;}
                        if(decode.HasExited&&decode.ExitCode!=0){Kill(fg);break;}
                        if(clock.Error!=null){Kill(decode);Kill(fg);break;}
                        Thread.Sleep(60);
                    }
                    if(pump!=null)pump.Join();
                    decode.WaitForExit();fg.WaitForExit();
                    token.ThrowIfCancellationRequested();
                    if(clock.Error!=null)throw clock.Error;
                    if(decode.ExitCode!=0||fg.ExitCode!=0)
                    {
                        lock(tail)throw new IOException("FFmpeg exit "+decode.ExitCode+"; analyzer exit "+fg.ExitCode+"\n"+string.Join("\n",tail.ToArray()),pumpError);
                    }
                    if(pumpError!=null)throw pumpError;
                    if(clock.Frames==0||clock.Frames!=clock.Pts.Count||clock.Num<=0||clock.Den<=0||clock.LastDuration<=0)
                        throw new InvalidDataException("Decoded PTS / Y4M frame count / terminal duration mismatch.");
                    if(clock.Tick(clock.Pts[0])<start||(end.HasValue&&clock.Tick(clock.Pts[clock.Pts.Count-1])>=end.Value))
                        throw new InvalidDataException("Actual decoded interval is outside the requested range.");
                    media.Identity.RequireCurrent();
                    return clock;
                }
                finally
                {
                    if(decodeStarted)Kill(decode);
                    if(fgStarted)Kill(fg);
                    if(pump!=null&&pump.IsAlive)pump.Join();
                    if(decodeStarted)decode.WaitForExit();
                    if(fgStarted)fg.WaitForExit();
                }
            }
        }
        internal static WorkshopResult Analyze(string ffmpeg,string tools,bool useLocalHashes,string source,ulong start,ulong? end,
            bool scenes,bool optimized,CancellationToken token,Action<string> log)
        {
            return AnalyzeWithProgress(ffmpeg,tools,useLocalHashes,source,start,end,scenes,optimized,token,log,Path.GetTempPath(),null);
        }
        internal static WorkshopResult AnalyzeWithProgress(string ffmpeg,string tools,bool useLocalHashes,string source,ulong start,ulong? end,
            bool scenes,bool optimized,CancellationToken token,Action<string> log,string workRoot,Action<WorkshopAnalysisProgress> progress)
        {
            if(end.HasValue&&end.Value<=start)throw new ArgumentException("End must be later than start.");
            string fg=Path.Combine(tools,"SvtFgEssential.exe"),scd=Path.Combine(tools,"SvtScdEssential.exe");
            if (useLocalHashes) log("[GW] Local analyzer build: " + tools);
            VerifyTool(fg, useLocalHashes ? LocalAnalyzerHash(tools, "SvtFgEssential.exe") : FgHash);
            if(scenes)VerifyTool(scd, useLocalHashes ? LocalAnalyzerHash(tools, "SvtScdEssential.exe") : ScdHash);
            source=Path.GetFullPath(source);
            string work=NewAnalysisWork(workRoot);
            try
            {
                log("[GW] Work directory: "+work);
                var media=Probe(ffmpeg,source,work,token);Check420(media);
                if(media.IsInterlaced)log("[GW] Analysis: "+DeinterlacePrefix(media).TrimEnd(',')+"; source frame rate retained.");
                Clock first=null;
                if(scenes)
                {
                    log("[GW] Scene detection (first streaming pass)");
                    first=StreamPass(ffmpeg,scd,new[]{"-","scenes.cfg","--keyint","0"},source,media,start,end,work,token,log,1,progress);
                }
                log("[GW] Automatic analysis (10-bit 4:2:0 streaming, no intermediate video)");
                var args=new List<string>{"--source","-","--table","grain.tbl","--strength","-1"};
                if(optimized)args.AddRange(new[]{"--seed","-1"});
                if(scenes)args.AddRange(new[]{"--keyframes","scenes.cfg"});
                Clock clock=StreamPass(ffmpeg,fg,args,source,media,start,end,work,token,log,2,progress);
                if(progress!=null)progress(new WorkshopAnalysisProgress(3,clock.Frames,true,double.NaN,0,double.NaN));
                if(first!=null)
                {
                    if(first.Num!=clock.Num||first.Den!=clock.Den||first.FpsNum!=clock.FpsNum||first.FpsDen!=clock.FpsDen||first.Pts.Count!=clock.Pts.Count||first.LastDuration!=clock.LastDuration)
                        throw new InvalidDataException("Scene and analysis clocks differ.");
                    for(int i=0;i<clock.Pts.Count;i++)if(first.Pts[i]!=clock.Pts[i])throw new InvalidDataException("Scene and analysis frame timestamps differ.");
                }
                var raw=Read(Path.Combine(work,"grain.tbl"));
                var starts=raw.PerFrameAnalysisStarts(clock.Frames,clock.FpsNum,clock.FpsDen,2);
                ulong origin=clock.Tick(clock.Pts[0]);
                ulong finish=clock.Tick(checked(clock.Pts[clock.Pts.Count-1]+clock.LastDuration));
                if(end.HasValue)finish=Math.Min(finish,end.Value);
                if(finish<=clock.Tick(clock.Pts[clock.Pts.Count-1]))throw new InvalidDataException("Invalid terminal frame interval.");
                var bounds=new List<ulong>(clock.Frames+1);var map=new List<int>(clock.Frames);
                for(int i=0;i<clock.Frames;i++){bounds.Add(clock.Tick(clock.Pts[i])-origin);map.Add(i);}
                bounds.Add(finish-origin);
                var result=raw.MapFrames(starts,bounds,map).Translate(origin);
                media.Identity.RequireCurrent();token.ThrowIfCancellationRequested();
                log("[GW] PASS "+clock.Frames+" frames; source time "+Seconds(origin)+" - "+Seconds(finish)+" s");
                return new WorkshopResult{Table=result,Media=media,Source=source,Start=origin,End=finish};
            }
            finally{Clean(work);}
        }
        private static void ColorArgs(List<string> args,MediaProbeInfo media)
        {
            foreach(var pair in new[]{new[]{"-color_primaries",media.ColorPrimaries},new[]{"-color_trc",media.ColorTransfer},new[]{"-colorspace",media.ColorSpace}})
                if(!Unknown(pair[1]))args.AddRange(pair);
                else if(!media.IsHdr)args.AddRange(new[]{pair[0],"bt709"});
            args.AddRange(new[]{"-color_range",Range(media)});
        }
        // Cache only the last decoded base frame, not an encoded video. Model
        // seeks and strength changes reuse it. All temporary files belong to
        // this one Workshop window; the normal encoder is untouched.
        internal sealed class GpuFrameCache : IDisposable
        {
            internal string Work,Raw,Target,Signal;
            internal ulong Tick;
            internal int Depth;
            internal MediaProbeInfo Info,RampSource;
            public void Dispose(){if(Work!=null)Clean(Work);Work=Raw=null;Info=null;}
        }
        private static string PreviewExecutable(string root)
        {
            foreach(string p in new[]{Environment.GetEnvironmentVariable("FGS_GPU_PREVIEW_EXE"),
                Path.Combine(root,"GpuAdvancedPreview","fgs_gpu_preview.exe"),
                Path.Combine(root,"experiments","GpuSingleFrame","fgs_gpu_preview.exe")})
                if(!string.IsNullOrEmpty(p)&&File.Exists(p))return Path.GetFullPath(p);
            throw new FileNotFoundException("GPU preview missing: rebuild GpuAdvancedPreview/fgs_gpu_preview.exe.");
        }
        private static string PreviewSignalTag(string value){return Unknown(value)?"bt709":value;}
        private static void PrepareGpuFrame(string ffmpeg,GpuFrameCache cache,MediaProbeInfo modelMedia,string target,ulong targetTick,CancellationToken token,Action<string> log)
        {
            bool ramp=string.IsNullOrEmpty(target);
            if(cache.Work==null)cache.Work=NewWork();
            if(cache.Info!=null&&cache.Target==target&&cache.Tick==targetTick&&(!ramp||object.ReferenceEquals(cache.RampSource,modelMedia))&&File.Exists(cache.Raw)){
                if(cache.Info.Identity!=null)cache.Info.Identity.RequireCurrent();
                return;
            }
            MediaProbeInfo info;
            var args=new List<string>{"-hide_banner","-v","error","-nostdin","-y"};
            if(ramp){
                info=new MediaProbeInfo{Width=modelMedia==null?1920:modelMedia.Width,Height=modelMedia==null?1080:modelMedia.Height,
                    PixelFormat="yuv420p10le",ColorRange=modelMedia==null?"tv":Range(modelMedia),
                    ColorPrimaries=modelMedia==null?"bt709":modelMedia.ColorPrimaries,
                    ColorTransfer=modelMedia==null?"bt709":modelMedia.ColorTransfer,ColorSpace=modelMedia==null?"bt709":modelMedia.ColorSpace};
                int low=Range(info)=="pc"?0:64,span=Range(info)=="pc"?1023:876;
                args.AddRange(new[]{"-f","lavfi","-i","nullsrc=s="+info.Width+"x"+info.Height+":r=24,format=yuv420p10le,geq=lum="+low+"+"+span+"*X/(W-1):cb=512:cr=512"});
            }else{
                info=Probe(ffmpeg,target,cache.Work,token);Check420(info);
                if(targetTick>0)args.AddRange(new[]{"-ss",Seconds(targetTick)});
                args.Add("-noautorotate");
                if(info.VideoCodec=="av1")args.AddRange(new[]{"-c:v","libdav1d","-filmgrain","0"});
                args.AddRange(new[]{"-i",target});
            }
            if(info.Width<2||info.Height<2||info.Width>8192||info.Height>8192||(info.Width&1)!=0||(info.Height&1)!=0)
                throw new InvalidDataException("GPU preview requires even dimensions up to 8192.");
            if(info.IsHdr&&(info.ColorPrimaries!="bt2020"||info.ColorSpace!="bt2020nc"))
                throw new InvalidDataException("HDR preview requires explicit BT.2020 nonconstant-luminance signal.");
            int depth=info.IsHdr||info.PixelFormat.IndexOf("10",StringComparison.Ordinal)>=0?10:8;
            string range=Range(info)=="pc"?"full":"limited",pixel=depth==10?"yuv420p10le":"yuv420p";
            string filter="scale=in_range="+range+":out_range="+range+",format="+pixel;
            if(!info.IsHdr){
                string matrix=PreviewSignalTag(info.ColorSpace),primaries=PreviewSignalTag(info.ColorPrimaries),transfer=PreviewSignalTag(info.ColorTransfer);
                if(matrix!="bt709"||primaries!="bt709"||transfer!="bt709"){
                    // Same SDR normalization policy as the advanced preview.
                    depth=10;pixel="yuv420p10le";
                    filter="setparams=range="+range+":colorspace="+matrix+":color_primaries="+primaries+":color_trc="+transfer+
                        ",zscale=rangein="+range+":range=limited:matrixin="+matrix+":matrix=709:primariesin="+primaries+
                        ":primaries=709:transferin="+transfer+":transfer=709,format="+pixel;
                    range="limited";
                }
            }
            if(!ramp&&info.IsInterlaced){filter=DeinterlacePrefix(info)+filter;log("[GW GPU] "+DeinterlacePrefix(info).TrimEnd(','));}
            string signal=info.IsHdr?(info.ColorTransfer=="smpte2084"?"pq":"hlg"):"sdr";
            if(range=="full")signal+="-full";
            string raw=Path.Combine(cache.Work,"frame_"+Guid.NewGuid().ToString("N")+".yuv");
            try{
                args.AddRange(new[]{"-map","0:v:0","-an","-sn","-dn","-frames:v","1","-vf",filter,"-pix_fmt",pixel,"-f","rawvideo",raw});
                Run(ffmpeg,args,cache.Work,token,log);
                long expected=(long)info.Width*info.Height*3/2*(depth==10?2:1);
                if(!File.Exists(raw)||new FileInfo(raw).Length!=expected)throw new IOException("GPU preview frame missing or incomplete.");
                if(info.Identity!=null)info.Identity.RequireCurrent();
                NativeLibraryTools.DeleteTemp(cache.Raw);
                cache.Raw=raw;cache.Info=info;cache.Target=target;cache.Tick=targetTick;cache.Depth=depth;cache.Signal=signal;cache.RampSource=modelMedia;
            }catch{NativeLibraryTools.DeleteTemp(raw);throw;}
        }
        internal static void PreviewGpu(string root,string ffmpeg,GpuFrameCache cache,GrainTable table,ulong tick,int strength,
            MediaProbeInfo modelMedia,string target,ulong targetTick,string work,CancellationToken token,Action<string> log)
        {
            string exe=PreviewExecutable(root);
            PrepareGpuFrame(ffmpeg,cache,modelMedia,target,targetTick,token,log);
            string tbl=Path.Combine(work,"preview.tbl");
            SaveNew(table.HoldModelAt(tick,GrainTable.TicksPerSecond),tbl,token);
            string path=Environment.GetEnvironmentVariable("PATH")??"";
            string msys=Environment.GetEnvironmentVariable("MSYS2_UCRT64_BIN");
            if(string.IsNullOrEmpty(msys))foreach(string p in new[]{@"D:\msys64\ucrt64\bin",@"C:\msys64\ucrt64\bin"})
                if(Directory.Exists(p)){msys=p;break;}
            if(!string.IsNullOrEmpty(msys)&&Directory.Exists(msys))path=msys+Path.PathSeparator+path;
            path=Path.GetDirectoryName(exe)+Path.PathSeparator+path;
            var args=new[]{"--workshop-pair",cache.Raw,cache.Info.Width.ToString(Inv),cache.Info.Height.ToString(Inv),cache.Depth.ToString(Inv),
                cache.Signal,tbl,strength.ToString(Inv),Path.Combine(work,"clean.bmp"),Path.Combine(work,"grain.bmp")};
            log("[GW GPU] same decoded base, selected AV1 model, native pixels; HDR mapped for display only.");
            int code=NativeLibraryTools.RunProcessEnvironment(exe,args,work,new Dictionary<string,string>{{"PATH",path}},30000,token,log);
            if(code!=0)throw new IOException("GPU preview exit "+code+"; verify the current fgs_gpu_preview.exe build and D3D11 support.");
            if(cache.Info.Identity!=null)cache.Info.Identity.RequireCurrent();
        }
        // Render the same target base exactly once; compare identical frame with decoder grain off/on.
        // Existing synthesized AV1 grain is disabled; baked pixel grain is not removed.
        // This is an explicit CPU preview, not an encoder fallback or production rendering path.
        internal static void Preview(string ffmpeg,string grav,GrainTable table,ulong tick,int strength,
            MediaProbeInfo modelMedia,string target,ulong targetTick,string work,CancellationToken token,Action<string> log)
        {
            var held=table.HoldModelAt(tick,GrainTable.TicksPerSecond).Scale(strength);
            string tbl=Path.Combine(work,"preview.tbl");
            SaveNew(held,tbl,token);
            var args=new List<string>{"-hide_banner","-v","error","-nostdin","-y"};
            MediaProbeInfo media;
            if(string.IsNullOrEmpty(target))
            {
                media=new MediaProbeInfo{Width=modelMedia==null?1920:modelMedia.Width,Height=modelMedia==null?1080:modelMedia.Height,
                    PixelFormat="yuv420p10le",ColorRange=modelMedia==null?"tv":Range(modelMedia),
                    ColorPrimaries=modelMedia==null?"bt709":modelMedia.ColorPrimaries,ColorTransfer=modelMedia==null?"bt709":modelMedia.ColorTransfer,
                    ColorSpace=modelMedia==null?"bt709":modelMedia.ColorSpace};
                int low=Range(media)=="pc"?0:64,span=Range(media)=="pc"?1023:876;
                string filter="nullsrc=s="+media.Width+"x"+media.Height+":r=24,format=yuv420p10le,geq=lum="+low+"+"+span+"*X/(W-1):cb=512:cr=512";
                args.AddRange(new[]{"-f","lavfi","-i",filter});
            }
            else
            {
                media=Probe(ffmpeg,target,work,token);Check420(media);
                args.AddRange(new[]{"-ss",Seconds(targetTick),"-noautorotate"});
                if(string.Equals(media.VideoCodec,"av1",StringComparison.OrdinalIgnoreCase))
                {
                    args.AddRange(new[]{"-c:v","libdav1d","-filmgrain","0"});
                    log("[GW] Target AV1: original parameter grain synthesis disabled; baked pixel grain retained.");
                }
                else log("[GW] Target video: existing pixel grain retained; no denoise.");
                log("[GW] Target position="+Seconds(targetTick)+" s; independent model position="+Seconds(tick)+" s.");
                args.AddRange(new[]{"-i",target});
            }
            if(media.IsHdr&&(!string.Equals(media.ColorPrimaries,"bt2020",StringComparison.Ordinal)||!string.Equals(media.ColorSpace,"bt2020nc",StringComparison.Ordinal)))
                throw new InvalidDataException("HDR preview requires an explicit BT.2020 nonconstant-luminance signal; no guessed HDR transform.");
            string baseIvf=Path.Combine(work,"base.ivf"),grain=Path.Combine(work,"grain.ivf");
            string pixel=media.PixelFormat.IndexOf("10",StringComparison.Ordinal)>=0?"yuv420p10le":"yuv420p";
            string range=Range(media)=="pc"?"full":"limited";
            args.AddRange(new[]{"-map","0:v:0","-an","-sn","-dn","-frames:v","1","-vf",
                DeinterlacePrefix(media)+"scale=in_range="+range+":out_range="+range+",format="+pixel+",setpts=PTS-STARTPTS",
                "-c:v","libaom-av1","-cpu-used","8","-g","1","-lag-in-frames","0","-crf","0","-b:v","0","-pix_fmt",pixel});
            ColorArgs(args,media);args.AddRange(new[]{"-f","ivf",baseIvf});
            log("[GW] Render one shared AV1 preview frame (CPU)");
            Run(ffmpeg,args,work,token,log);
            Run(grav,new[]{"apply",baseIvf,"-o",grain,"-g",tbl,"--replace","-y"},work,token,log);
            foreach(var item in new[]{new[]{"0",baseIvf,"clean.png"},new[]{"1",grain,"grain.png"}})
            {
                var render=NativeGrainPreviewForm.BuildFrameRenderArguments(item[1],item[0],Path.Combine(work,item[2]),media);
                render[render.IndexOf("-frames:v")+1]="1";
                render.InsertRange(render.Count-1,new[]{"-update","1"});
                Run(ffmpeg,render,work,token,log);
                if(!File.Exists(Path.Combine(work,item[2])))throw new IOException("Preview image missing.");
            }
            if(media.Identity!=null)media.Identity.RequireCurrent();
        }
    }
}
