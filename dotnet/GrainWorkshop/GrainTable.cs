using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text;
using System.Threading;

namespace Fgs.GrainWorkshop
{
    // Experimental GW02 core. No dependency on production encoders or UI.
    internal sealed class GrainModel
    {
        private readonly int[][] fields;
        internal GrainModel(int[][] values) { fields = values; }
        // Read-only numeric access for the reference verifier; never expose mutable rows.
        internal int Field(int row,int index) { return fields[row][index]; }
        internal GrainModel Scale(int percent)
        {
            if (percent < 1 || percent > 100) throw new ArgumentOutOfRangeException("percent");
            if (percent == 100) return this;
            int[][] copy = (int[][])fields.Clone();
            for (int row = 1; row <= 3; row++)
            {
                copy[row] = (int[])fields[row].Clone();
                for (int i = 2; i < copy[row].Length; i += 2)
                    copy[row][i] = (copy[row][i] * percent + 50) / 100;
            }
            return new GrainModel(copy);
        }
        internal bool SameParameters(GrainModel other)
        {
            if (object.ReferenceEquals(this,other)) return true;
            if (other==null) return false;
            for (int row=0;row<fields.Length;row++)
            {
                if (fields[row].Length!=other.fields[row].Length) return false;
                for (int i=0;i<fields[row].Length;i++)
                    if (fields[row][i]!=other.fields[row][i]) return false;
            }
            return true;
        }
        internal void Write(TextWriter writer)
        {
            string[] names = { "p", "sY", "sCb", "sCr", "cY", "cCb", "cCr" };
            for (int i = 0; i < names.Length; i++)
            {
                writer.Write(names[i]);
                foreach (int v in fields[i]) { writer.Write(' '); writer.Write(v.ToString(CultureInfo.InvariantCulture)); }
                writer.Write('\n');
            }
        }
    }

    internal sealed class GrainEvent
    {
        internal readonly ulong Start, End;
        internal readonly ushort Seed;
        internal readonly bool Enabled, Update;
        internal readonly GrainModel Model;
        internal GrainEvent(ulong start, ulong end, bool enabled, ushort seed, bool update, GrainModel model)
        { Start = start; End = end; Enabled = enabled; Seed = seed; Update = update; Model = model; }
        // Transformations are self-contained: no dependency on discarded earlier events.
        internal GrainEvent Move(ulong start, ulong end)
        { return new GrainEvent(start, end, Enabled, Seed, Enabled, Enabled ? Model : null); }
    }

    // Analyzer table boundaries and actual container packet clocks are distinct.
    internal static class GrainClock
    {
        internal static ulong RationalTicks(ulong units, int num, int den, bool ceiling)
        {
            if (num <= 0 || den <= 0) throw new ArgumentOutOfRangeException("timeBase");
            BigInteger n = (BigInteger)units * num * GrainTable.TicksPerSecond;
            BigInteger d = den;
            return (ulong)((n + (ceiling ? d - 1 : BigInteger.Zero)) / d);
        }

        // Matches the consumer's nonnegative PTS conversion. Do not clamp or
        // silently rebase nonzero packet origins. Last end PTS is explicit.
        internal static IList<ulong> OutputBoundaries(IList<long> presentationPts, long endPts, int tbNum, int tbDen)
        {
            if (presentationPts == null || presentationPts.Count == 0 || presentationPts[0] != 0)
                throw new ArgumentException("Output clock must have explicit zero origin.");
            var result = new List<ulong>(presentationPts.Count+1);
            for (int i=0;i<=presentationPts.Count;i++)
            {
                long pts = i==presentationPts.Count ? endPts : presentationPts[i];
                if (pts < 0 || (i>0 && pts<=presentationPts[i-1]))
                    throw new ArgumentException("Output PTS must strictly increase in presentation order.");
                ulong tick=RationalTicks((ulong)pts,tbNum,tbDen,true);
                if (i>0 && tick<=result[i-1]) throw new ArgumentException("PTS resolution collapses an interval.");
                result.Add(tick);
            }
            return result.AsReadOnly();
        }
    }

    // Exact observed presentation clocks. Equal cadence is a necessary condition,
    // not proof of frame identity. The caller must independently establish a
    // contiguous source slice and a route without dropped/inserted/reordered frames.
    internal sealed class GrainFrameClock
    {
        internal readonly IList<long> Pts;
        internal readonly long End;
        internal readonly int Num, Den;
        internal GrainFrameClock(IList<long> pts,long end,int num,int den)
        {
            if(pts==null||pts.Count==0||pts[0]!=0||num<=0||den<=0)
                throw new InvalidDataException("Workshop clock requires a proved zero origin and a valid time base.");
            // Also rejects missing/collapsed terminal intervals and non-increasing PTS.
            GrainClock.OutputBoundaries(pts,end,num,den);
            Pts=new List<long>(pts).AsReadOnly();End=end;Num=num;Den=den;
        }
        internal IList<ulong> Boundaries()
        {return GrainClock.OutputBoundaries(Pts,End,Num,Den);}
        private bool EqualsElapsed(long sourceUnits,GrainFrameClock output,long outputUnits)
        {
            return (BigInteger)sourceUnits*Num*output.Den==(BigInteger)outputUnits*output.Num*Den;
        }
        internal IList<ulong> ProveSlice(GrainFrameClock output,int first)
        {
            if(output==null||first<0||first>=Pts.Count||output.Pts.Count>Pts.Count-first)
                throw new InvalidDataException("Workshop source slice frame count is not proved.");
            long origin=Pts[first];
            var ticks=new List<ulong>(output.Pts.Count);
            for(int i=0;i<output.Pts.Count;i++)
            {
                if(!EqualsElapsed(Pts[first+i]-origin,output,output.Pts[i]))
                    throw new InvalidDataException("Workshop source/output PTS mismatch at frame "+i);
                ticks.Add(GrainClock.RationalTicks((ulong)Pts[first+i],Num,Den,true));
            }
            int next=first+output.Pts.Count;
            long end=next==Pts.Count?End:Pts[next];
            if(!EqualsElapsed(end-origin,output,output.End))
                throw new InvalidDataException("Workshop source/output terminal PTS mismatch.");
            return ticks.AsReadOnly();
        }
    }

    internal sealed class GrainTable
    {
        internal const ulong TicksPerSecond = 10000000;
        private readonly List<GrainEvent> events;
        private GrainTable(List<GrainEvent> values) { events = values; }
        internal IList<GrainEvent> Events { get { return events.AsReadOnly(); } }

        private static string[] Tokens(string line)
        { return line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries); }
        private static InvalidDataException Bad(int line, string detail)
        { return new InvalidDataException("Grain table line " + line + ": " + detail); }
        private static int Integer(string s, int lo, int hi, int line)
        {
            int v;
            if (!int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out v) || v < lo || v > hi)
                throw Bad(line, "Integer out of range: " + s);
            return v;
        }
        private static ulong Time(string s, int line)
        {
            ulong v;
            if (!ulong.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out v)) throw Bad(line, "Invalid timestamp.");
            return v;
        }
        private static string[] Next(TextReader reader, ref int line)
        {
            string s;
            while ((s = reader.ReadLine()) != null)
            {
                line++;
                if (s.Length > 8192) throw Bad(line, "Line too long.");
                string[] t = Tokens(s);
                if (t.Length != 0) return t;
            }
            return null;
        }
        private static int[] Row(TextReader reader, ref int line, string tag, int lo, int hi)
        {
            string[] t = Next(reader, ref line);
            if (t == null || t[0] != tag) throw Bad(line, "Expected " + tag);
            int[] result = new int[t.Length - 1];
            for (int i = 0; i < result.Length; i++) result[i] = Integer(t[i+1], lo, hi, line);
            return result;
        }
        private static GrainModel ReadModel(TextReader reader, ref int line)
        {
            int[][] f = new int[7][];
            f[0] = Row(reader, ref line, "p", 0, 511);
            int[] p = f[0];
            if (p.Length != 12 || p[0] > 3 || p[1] < 6 || p[1] > 9 || p[2] > 3 ||
                p[3] < 8 || p[3] > 11 || p[4] > 1 || p[5] > 1 ||
                p[6] > 255 || p[7] > 255 || p[9] > 255 || p[10] > 255)
                throw Bad(line, "Invalid model parameters.");
            string[] curves = { "sY", "sCb", "sCr" };
            for (int i = 1; i <= 3; i++)
            {
                int[] c = f[i] = Row(reader, ref line, curves[i-1], 0, 255);
                if (c.Length == 0 || c[0] > (i == 1 ? 14 : 10) || c.Length != 1 + 2*c[0])
                    throw Bad(line, "Invalid scaling point count.");
                for (int j = 3; j < c.Length; j += 2)
                    if (c[j] <= c[j-2]) throw Bad(line, "Non-increasing scaling points.");
                if (i > 1 && p[4] == 1 && c[0] != 0) throw Bad(line, "Chroma-from-luma with explicit chroma points.");
            }
            int n = 2*p[0]*(p[0]+1);
            string[] coeffs = { "cY", "cCb", "cCr" };
            for (int i = 4; i <= 6; i++)
            {
                int[] a = f[i] = Row(reader, ref line, coeffs[i-4], -128, 127);
                int expected = n + (i == 4 ? 0 : 1);
                // Compatibility with inspect's single zero for inactive chroma.
                if (i > 4 && a.Length == 1 && a[0] == 0 && p[4] == 0 && f[i-3][0] == 0)
                    f[i] = new int[expected];
                else if (a.Length != expected) throw Bad(line, "Invalid AR coefficient count.");
            }
            return new GrainModel(f);
        }
        internal static GrainTable Read(TextReader reader)
        {return ReadCancellable(reader,CancellationToken.None);}
        internal static GrainTable ReadCancellable(TextReader reader,CancellationToken token)
        {
            if (reader == null) throw new ArgumentNullException("reader");
            string header = reader.ReadLine();
            if (header == null || header.TrimStart('\ufeff').Trim() != "filmgrn1") throw Bad(1, "Unsupported header.");
            int line = 1;
            var result = new List<GrainEvent>();
            GrainModel model = null;
            ulong previousEnd = 0;
            string[] t;
            while ((t = Next(reader, ref line)) != null)
            {
                if((result.Count&1023)==0)token.ThrowIfCancellationRequested();
                if (t.Length != 6 || t[0] != "E") throw Bad(line, "Expected event.");
                ulong start = Time(t[1], line), end = Time(t[2], line);
                if (end < start || start < previousEnd) throw Bad(line, "Reversed, overlapping or unordered interval.");
                bool enabled = Integer(t[3], 0, 1, line) == 1;
                ushort seed = (ushort)Integer(t[4], 0, 65535, line);
                bool update = Integer(t[5], 0, 1, line) == 1;
                if (update) model = ReadModel(reader, ref line);
                if (enabled && model == null) throw Bad(line, "Missing inherited model.");
                result.Add(new GrainEvent(start, end, enabled, seed, update, model));
                previousEnd = end;
            }
            token.ThrowIfCancellationRequested();
            if (result.Count == 0) throw Bad(line, "Empty table.");
            return new GrainTable(result);
        }
        internal void Write(TextWriter writer)
        {
            writer.Write("filmgrn1\n");
            foreach (GrainEvent e in events)
            {
                writer.Write(string.Format(CultureInfo.InvariantCulture, "E {0} {1} {2} {3} {4}\n",
                    e.Start, e.End, e.Enabled ? 1 : 0, e.Seed, e.Update ? 1 : 0));
                if (e.Update) e.Model.Write(writer);
            }
        }
        // av1-grain 0.4.2 (grav1synth dependency) requires a full parameter
        // body for every active interval, irrespective of the update flag.
        // Its parser drops disabled events. Emit them explicitly, without a body,
        // and never widen a range or manufacture coverage to work around that.
        internal void WriteForGrav1synth(TextWriter writer)
        {
            writer.Write("filmgrn1\n");
            bool nonempty = false;
            foreach (GrainEvent e in events)
            {
                if (e.Start == e.End) continue;
                nonempty = true;
                writer.Write(string.Format(CultureInfo.InvariantCulture, "E {0} {1} {2} {3} {4}\n",
                    e.Start,e.End,e.Enabled ? 1 : 0,e.Seed,e.Enabled ? 1 : 0));
                if (e.Enabled) e.Model.Write(writer);
            }
            if (!nonempty) throw new InvalidDataException("No nonempty intervals for export.");
        }
        // Standard TBL export. Only the selected window is kept; repetition
        // writes directly to disk, without allocating an expanded event list.
        internal void WriteCreative(TextWriter writer,int kind,ulong start,ulong end,ulong duration,ulong sample,int percent,CancellationToken token)
        {
            if(percent<1||percent>100||kind<0||kind>2)throw new ArgumentOutOfRangeException();
            GrainTable clip=this;
            ulong period=0;
            if(kind==1){
                if(end<=start||duration==0)throw new ArgumentException("Invalid loop window or target duration.");
                if(end>events[events.Count-1].End)throw new ArgumentException("Loop end exceeds table coverage.");
                clip=Crop(start,end);period=end-start;
            }else if(kind==2)clip=HoldModelAt(sample,duration);
            writer.Write("filmgrn1\n");
            bool written=false;
            GrainModel previous=null,scaled=null;
            for(ulong offset=0;;){
                ulong span=kind==1?Math.Min(period,duration-offset):ulong.MaxValue;
                foreach(GrainEvent e in clip.events){
                    token.ThrowIfCancellationRequested();
                    if(e.Start>=span)break;
                    ulong stop=Math.Min(e.End,span);
                    if(stop<=e.Start)continue;
                    writer.Write(string.Format(CultureInfo.InvariantCulture,"E {0} {1} {2} {3} {4}\n",
                        offset+e.Start,offset+stop,e.Enabled?1:0,e.Seed,e.Enabled?1:0));
                    if(e.Enabled){
                        if(!object.ReferenceEquals(previous,e.Model)){previous=e.Model;scaled=e.Model.Scale(percent);}
                        scaled.Write(writer);
                    }
                    written=true;
                }
                if(kind!=1||span==duration-offset)break;
                offset+=span;
            }
            if(!written)throw new InvalidDataException("No covered intervals for export.");
            token.ThrowIfCancellationRequested();
        }
        internal GrainEvent At(ulong tick)
        {
            int low = 0, high = events.Count - 1;
            while (low <= high)
            {
                int mid = low + (high - low)/2;
                GrainEvent e = events[mid];
                if (tick < e.Start) high = mid - 1;
                else if (tick >= e.End) low = mid + 1;
                else return e;
            }
            return null;
        }
        // Automatic SvtFgEssential emits one event per decoded frame, even
        // when grain is disabled. Use its actual boundaries, never recreate
        // the analyzer's floating point accumulator to perform a lookup.
        internal IList<ulong> PerFrameAnalysisStarts(int expectedFrames, int fpsNum, int fpsDen, ulong permittedTickError)
        {
            if (expectedFrames<=0 || events.Count!=expectedFrames || fpsNum<=0 || fpsDen<=0)
                throw new InvalidDataException("Unexpected per-frame analysis count or rate.");
            var result = new List<ulong>(expectedFrames);
            ulong previousEnd=0;
            for (int i=0;i<events.Count;i++)
            {
                GrainEvent e=events[i];
                ulong expectedStart=GrainClock.RationalTicks((ulong)i,fpsDen,fpsNum,false);
                ulong expectedEnd=GrainClock.RationalTicks((ulong)i+1,fpsDen,fpsNum,false);
                ulong startError=e.Start>expectedStart?e.Start-expectedStart:expectedStart-e.Start;
                ulong endError=e.End>expectedEnd?e.End-expectedEnd:expectedEnd-e.End;
                if (e.Start!=previousEnd || e.End<=e.Start || startError>permittedTickError || endError>permittedTickError)
                    throw new InvalidDataException("Analyzer frame clock mismatch at frame "+i);
                result.Add(e.Start);
                previousEnd=e.End;
            }
            return result.AsReadOnly();
        }
        internal GrainTable Translate(ulong offset)
        {
            var result=new List<GrainEvent>(events.Count);
            foreach(GrainEvent e in events)
                result.Add(e.Move(checked(e.Start+offset),checked(e.End+offset)));
            return new GrainTable(result);
        }
        internal ulong PickActiveTick(ulong limit, double fraction)
        {
            if(limit==0 || double.IsNaN(fraction) || fraction<0 || fraction>=1)
                throw new ArgumentOutOfRangeException();
            decimal total=0;
            foreach(GrainEvent e in events)
                if(e.Enabled && e.Start<limit && e.End>e.Start)
                    total+=(decimal)Math.Min(e.End,limit)-e.Start;
            if(total==0)throw new InvalidDataException("No active grain interval in preview range.");
            decimal remaining=decimal.Floor(total*(decimal)fraction);
            if(remaining>=total)remaining=total-1;
            foreach(GrainEvent e in events)
            {
                if(!e.Enabled || e.Start>=limit || e.End<=e.Start)continue;
                ulong span=Math.Min(e.End,limit)-e.Start;
                if(remaining<span)return e.Start+(ulong)remaining;
                remaining-=span;
            }
            throw new InvalidDataException("No active preview interval.");
        }
        internal GrainTable Crop(ulong start, ulong end)
        {
            if (end <= start) throw new ArgumentOutOfRangeException("end");
            var result = new List<GrainEvent>();
            foreach (GrainEvent e in events)
            {
                if (e.Start >= end) break;
                ulong a = Math.Max(start,e.Start), b = Math.Min(end,e.End);
                if (a < b) result.Add(e.Move(a-start,b-start));
            }
            if (result.Count == 0) throw new InvalidDataException("No covered interval in crop.");
            return new GrainTable(result);
        }
        internal GrainTable Scale(int percent)
        {
            if (percent < 1 || percent > 100) throw new ArgumentOutOfRangeException("percent");
            if (percent == 100) return this;
            var result = new List<GrainEvent>(events.Count);
            var models = new Dictionary<GrainModel,GrainModel>();
            foreach (GrainEvent e in events)
            {
                GrainModel m = null;
                if (e.Model != null && !models.TryGetValue(e.Model,out m))
                { m = e.Model.Scale(percent); models.Add(e.Model,m); }
                result.Add(new GrainEvent(e.Start,e.End,e.Enabled,e.Seed,e.Update,m));
            }
            return new GrainTable(result);
        }
        internal GrainTable Repeat(ulong windowStart, ulong windowEnd, ulong outputDuration, int maxEvents)
        {
            if (outputDuration == 0 || maxEvents <= 0 || windowEnd == ulong.MaxValue) throw new ArgumentOutOfRangeException();
            GrainTable clip = Crop(windowStart,windowEnd);
            ulong period = windowEnd-windowStart;
            ulong cycles = (outputDuration-1)/period+1;
            // Conservative preflight to avoid unbounded allocations.
            if (cycles > (ulong)(maxEvents/clip.events.Count)) throw new InvalidDataException("Loop exceeds event budget.");
            var result = new List<GrainEvent>();
            for (ulong offset = 0; offset < outputDuration;)
            {
                ulong span = Math.Min(period,outputDuration-offset);
                foreach (GrainEvent e in clip.events)
                {
                    if (e.Start >= span) break;
                    result.Add(e.Move(offset+e.Start,offset+Math.Min(span,e.End)));
                }
                offset += span;
            }
            if (result.Count == 0) throw new InvalidDataException("Loop output has no covered interval.");
            return new GrainTable(result);
        }
        internal GrainTable HoldModelAt(ulong sourceTick, ulong outputDuration)
        {
            GrainEvent e = At(sourceTick);
            if (outputDuration == 0 || e == null || !e.Enabled) throw new InvalidDataException("Representative model requires an active covered sample.");
            return new GrainTable(new List<GrainEvent> { e.Move(0,outputDuration) });
        }
        // Original restoration samples the established source clock. Style mode
        // samples the exported style clock with an explicit phase; never reset
        // preview clips to phase zero unless their proved start really is zero.
        internal GrainTable MapVerifiedSourceSlice(GrainFrameClock source,GrainFrameClock output,int first)
        {
            if(source==null)throw new ArgumentNullException("source");
            var samples=source.ProveSlice(output,first);
            var indices=new List<int>(samples.Count);
            for(int i=0;i<samples.Count;i++)indices.Add(i);
            return MapFrames(samples,output.Boundaries(),indices);
        }
        internal GrainTable MapStyleClock(GrainFrameClock output,ulong phase)
        {
            if(output==null)throw new ArgumentNullException("output");
            var bounds=output.Boundaries();
            var samples=new List<ulong>(output.Pts.Count);var indices=new List<int>(output.Pts.Count);
            for(int i=0;i<output.Pts.Count;i++){samples.Add(checked(phase+bounds[i]));indices.Add(i);}
            return MapFrames(samples,bounds,indices);
        }

        // Caller must supply actual decoded analysis-frame times, actual output boundaries,
        // and an explicit output-to-analysis frame mapping (including inserted frames).
        // No inferred VFR, frame-rate rounding or interpolation policy.
        internal GrainTable MapFrames(IList<ulong> analysisTicks, IList<ulong> outputBoundaries, IList<int> sourceIndex)
        {
            if (analysisTicks == null || outputBoundaries == null || sourceIndex == null ||
                sourceIndex.Count == 0 || outputBoundaries.Count-1 != sourceIndex.Count || outputBoundaries[0] != 0)
                throw new ArgumentException("Invalid frame map.");
            for (int i=1;i<analysisTicks.Count;i++)
                if (analysisTicks[i] <= analysisTicks[i-1]) throw new ArgumentException("Analysis timestamps must increase.");
            var result = new List<GrainEvent>();
            for (int i=0;i<sourceIndex.Count;i++)
            {
                int index = sourceIndex[i];
                if (index<0 || index>=analysisTicks.Count || outputBoundaries[i+1]<=outputBoundaries[i])
                    throw new ArgumentException("Invalid source index or output interval.");
                GrainEvent e = At(analysisTicks[index]);
                if (e != null) result.Add(e.Move(outputBoundaries[i],outputBoundaries[i+1]));
            }
            if (result.Count == 0) throw new InvalidDataException("Mapped output has no covered interval.");
            return new GrainTable(result);
        }
    }
}
