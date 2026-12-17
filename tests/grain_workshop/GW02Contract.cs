using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using Fgs.GrainWorkshop;

internal static class Contract
{
    private const string Model = "p 0 6 0 8 0 1 128 128 256 128 128 256\nsY 2 0 11 255 255\nsCb 0\nsCr 0\ncY\ncCb 0\ncCr 0\n";
    private static GrainTable Parse(string s) { return GrainTable.Read(new StringReader(s)); }
    private static string Print(GrainTable t) { var w = new StringWriter(CultureInfo.InvariantCulture); t.Write(w); return w.ToString(); }
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Reject(Action action)
    {
        try { action(); } catch (InvalidDataException) { return; } catch (ArgumentException) { return; }
        throw new Exception("Expected rejection.");
    }
    public static int Main(string[] args)
    {
        var t = Parse("filmgrn1\nE 0 0 1 10 1\n"+Model+"E 0 10 1 11 0\nE 10 15 0 0 0\nE 20 30 1 12 0\n");
        Check(t.At(0).Seed==11 && t.At(10)!=null && !t.At(10).Enabled && t.At(15)==null && t.At(30)==null,"half-open coverage");
        var c=t.Crop(5,25);
        Check(c.At(0).Seed==11 && c.At(0).Update && c.At(5)!=null && !c.At(5).Enabled && c.At(10)==null && c.At(15).Seed==12 && c.At(20)==null,"crop / inherit / gap");
        Check(Print(Parse(Print(c)))==Print(c),"round trip");
        Check(Print(t.Scale(50)).Contains("sY 2 0 6 255 128"),"production strength arithmetic");
        Check(Print(t.Scale(100))==Print(t),"100 percent");
        var loop=t.Repeat(0,30,65,100);
        Check(loop.At(29).Seed==12 && loop.At(30).Seed==11 && loop.At(45)==null && loop.At(64).Seed==11 && loop.At(65)==null,"loop boundary");
        Check(t.HoldModelAt(21,100).At(99).Seed==12,"representative");
        var map=t.MapFrames(new ulong[]{0,10,15,20},new ulong[]{0,4,9,16,25,40},new int[]{0,0,1,2,3});
        Check(map.At(8).Seed==11 && !map.At(9).Enabled && map.At(16)==null && map.At(39).Seed==12 && map.At(40)==null,"explicit VFR/interpolation map");
        Reject(()=>t.Crop(15,20)); Reject(()=>t.HoldModelAt(10,100)); Reject(()=>t.Repeat(0,30,1000,3));
        Reject(()=>t.MapFrames(new ulong[]{1,1},new ulong[]{0,2},new int[]{0}));
        Reject(()=>t.MapFrames(new ulong[]{0},new ulong[]{0,0},new int[]{0}));
        Reject(()=>Parse("filmgrn1\nE 0 1 1 1 0\n"));
        Reject(()=>Parse("filmgrn1\nE 0 5 1 1 1\n"+Model+"E 4 6 0 0 0\n"));
        Reject(()=>Parse("filmgrn1\nE 0 1 1 65536 1\n"+Model));
        Reject(()=>Parse("filmgrn1\nE 0 1 1 1 1\n"+Model.Replace("sY 2 0 11 255 255","sY 2 255 11 0 255")));
        Reject(()=>Parse("filmgrn1\nE 0 1 1 1 1\n"+Model.Replace("cCb 0","cCb 128")));
        Reject(()=>Parse("filmgrn1\nE 0 1 1 1 1\n"+Model.Replace("cCr 0\n","")));
        var forever=Parse("filmgrn1\nE 0 18446744073709551615 1 1 1\n"+Model);
        Check(forever.At(ulong.MaxValue-1)!=null && forever.At(ulong.MaxValue)==null,"unsigned sentinel");
        // Independently verify the exact consumer parser in the Rust CI step.
        using (var writer = new StreamWriter(Path.Combine(args[1],"consumer.tbl"),false,new System.Text.UTF8Encoding(false)))
            t.Scale(50).WriteForGrav1synth(writer);
        using (var writer = new StreamWriter(Path.Combine(args[1],"consumer-loop.tbl"),false,new System.Text.UTF8Encoding(false)))
            loop.WriteForGrav1synth(writer);
        using (var writer = new StreamWriter(Path.Combine(args[1],"consumer-static.tbl"),false,new System.Text.UTF8Encoding(false)))
            forever.WriteForGrav1synth(writer);
        Check(GrainClock.RationalTicks(1,1001,24000,false)==417083,"24000/1001 floor");
        Check(GrainClock.RationalTicks(1,1001,24000,true)==417084,"24000/1001 ceil");
        var packet=GrainClock.OutputBoundaries(new long[]{0,1,3003,7507},12012,1,90000);
        Check(packet[1]==112 && packet[2]==333667 && packet[4]==1334667,"exact container PTS clock");
        Reject(()=>GrainClock.OutputBoundaries(new long[]{1,2},3,1,90000));
        Reject(()=>GrainClock.OutputBoundaries(new long[]{0,2,1},3,1,90000));
        Reject(()=>GrainClock.OutputBoundaries(new long[]{0,1},2,1,int.MaxValue));
        Reject(()=>t.Repeat(15,30,1,100));
        Reject(()=>forever.Repeat(0,ulong.MaxValue,1,100));
        // Exact cross-time-base slice (including preview at nonzero source time).
        var sourceClock=new GrainFrameClock(new long[]{0,10,20,30,40},50,1,10000000);
        var clipClock=new GrainFrameClock(new long[]{0,20,40},60,1,20000000);
        var restore=t.MapVerifiedSourceSlice(sourceClock,clipClock,1);
        Check(!restore.At(0).Enabled&&restore.At(10).Seed==12&&restore.At(20)==null,"restoration source slice");
        var style=t.MapStyleClock(clipClock,0);
        Check(style.At(0).Seed==11&&!style.At(10).Enabled&&style.At(20).Seed==12,"style phase independent of source slice");
        Check(Print(t.MapStyleClock(clipClock,10))==Print(restore),"style explicit phase");
        Reject(()=>sourceClock.ProveSlice(new GrainFrameClock(new long[]{0,21,40},60,1,20000000),1));
        Reject(()=>sourceClock.ProveSlice(new GrainFrameClock(new long[]{0,20,40},61,1,20000000),1));
        Reject(()=>sourceClock.ProveSlice(clipClock,3));
        Reject(()=>new GrainFrameClock(new long[]{1,2},3,1,1000));
        // Even if two different times round to the same 100ns tick, exact proof must fail.
        var precise=new GrainFrameClock(new long[]{0,101,200},300,1,100000000);
        Reject(()=>precise.ProveSlice(new GrainFrameClock(new long[]{0,102,200},300,1,100000000),0));
        Console.WriteLine("PASS synthetic contracts and exact source/style clock proof");
        // Archived GW01 producer outputs, not a rerun or recompile of GW01.
        foreach (int depth in new[]{8,10})
        {
            GrainTable actual;
            using(var r=File.OpenText(Path.Combine(args[2],"grain"+depth+".tbl"))) actual=GrainTable.Read(r);
            var starts=actual.PerFrameAnalysisStarts(96,24,1,2);
            Reject(()=>actual.PerFrameAnalysisStarts(95,24,1,2));
            Reject(()=>actual.PerFrameAnalysisStarts(96,25,1,2));
            Check(!actual.At(starts[0]).Enabled && actual.At(starts[95]).Enabled,"archived active/disabled");
            var outClock=GrainClock.OutputBoundaries(new long[]{0,1501,3753,9000},12750,1,90000);
            var mapped=actual.MapFrames(starts,outClock,new int[]{0,48,48,95});
            Check(!mapped.At(outClock[0]).Enabled && mapped.At(outClock[1]).Enabled && mapped.At(outClock[2]).Seed==actual.At(starts[48]).Seed && mapped.At(outClock[4])==null,"archived retiming");
            using(var writer=new StreamWriter(Path.Combine(args[1],"archived-"+depth+".tbl"),false,new System.Text.UTF8Encoding(false)))
                actual.WriteForGrav1synth(writer);
            using(var writer=new StreamWriter(Path.Combine(args[1],"archived-map-"+depth+".tbl"),false,new System.Text.UTF8Encoding(false)))
                mapped.WriteForGrav1synth(writer);
            Console.WriteLine("PASS archived GW01 {0}-bit: {1} events",depth,starts.Count);
        }
        int count=0;
        foreach(string path in Directory.GetFiles(args[0],"*.txt",SearchOption.AllDirectories))
        {
            if(Path.GetFileName(path).Equals("README.txt",StringComparison.OrdinalIgnoreCase)) continue;
            GrainTable actual;
            using(var r=File.OpenText(path)) actual=GrainTable.Read(r);
            Check(Print(Parse(Print(actual)))==Print(actual),"library round trip: "+path);
            count++;
        }
        Check(count>0,"missing library fixtures"); Console.WriteLine("PASS library tables="+count);
        GrainModel realisticModel;
        using(var r=File.OpenText(Path.Combine(args[0],"2160p","00_3840x2160_Netflix_FGS_Dune2_MOD_E3.txt")))
            realisticModel=GrainTable.Read(r).At(0).Model;
        string folder=Path.Combine(Path.GetTempPath(),"GW02 & ( ) ^ % ! "+Guid.NewGuid().ToString("N")+" "+(char)0x4e2d+(char)0x6587);
        Directory.CreateDirectory(folder);
        try
        {
            string path=Path.Combine(folder,"large.tbl");
            const int n=205232;
            var watch=Stopwatch.StartNew();
            using(var w=new StreamWriter(path,false,new System.Text.UTF8Encoding(false)))
            {
                w.Write("filmgrn1\n");
                for(int i=0;i<n;i++)
                {
                    w.Write(string.Format(CultureInfo.InvariantCulture,"E {0} {1} 1 {2} 1\n",i*417083L,(i+1)*417083L,i%65535+1));
                    realisticModel.Write(w);
                }
            }
            long writeElapsed=watch.ElapsedMilliseconds;
            watch.Restart();
            GrainTable large;
            using(var r=File.OpenText(path)) large=GrainTable.Read(r);
            long elapsed=watch.ElapsedMilliseconds;
            Check(large.Events.Count==n && large.At((ulong)(n-1)*417083).Seed==(n-1)%65535+1,"large seek");
            watch.Restart();
            for(int i=0;i<100000;i++) Check(large.At((ulong)((i*7919L)%n)*417083)!=null,"random seek");
            Console.WriteLine("PASS large events={0}, bytes={1}, write_ms={2}, parse_ms={3}, 100k_seek_ms={4}",n,new FileInfo(path).Length,writeElapsed,elapsed,watch.ElapsedMilliseconds);
        }
        finally { Directory.Delete(folder,true); }
        return 0;
    }
}
