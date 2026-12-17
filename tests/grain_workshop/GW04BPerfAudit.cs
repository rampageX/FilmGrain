using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using Fgs.GrainWorkshop;

internal static class GW04BPerfAudit
{
    private static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    private static void Metric(string name,Stopwatch timer)
    {
        Console.WriteLine("METRIC "+name+" "+timer.Elapsed.TotalSeconds.ToString("F6",Inv)+" "+
            GC.GetTotalMemory(false)+" "+Process.GetCurrentProcess().PeakWorkingSet64);
    }
    private static int Main(string[] args)
    {
        try {
            if(args.Length!=3)throw new ArgumentException("mode clock table-or-dash");
            var t=Stopwatch.StartNew();
            var pts=new List<long>();
            string[] head;
            using(var reader=File.OpenText(args[1])){
                head=reader.ReadLine().Split(' ');
                string line;while((line=reader.ReadLine())!=null)pts.Add(long.Parse(line,Inv));
            }
            var clock=new GrainFrameClock(pts,long.Parse(head[2],Inv),int.Parse(head[0],Inv),int.Parse(head[1],Inv));
            Metric("clock",t);
            GrainTable table=null;
            t.Restart();
            if(args[2]!="-")using(var r=File.OpenText(args[2]))table=GrainTable.Read(r);
            Metric("parse",t);
            if(args[0]=="lookup"){
                if(table==null||table.Events.Count!=pts.Count)throw new InvalidDataException("event count");
                var bounds=clock.Boundaries();
                t.Restart();long checksum=0;
                for(int i=0;i<pts.Count;i++){
                    var e=table.At(bounds[i]);
                    if(e==null||e.Start!=bounds[i]||e.End!=bounds[i+1]||!e.Enabled||e.Seed!=((65000+i*37)&65535))
                        throw new InvalidDataException("lookup mismatch "+i);
                    checksum+=e.Seed;
                }
                Metric("lookup",t);
                Console.WriteLine("LOOKUP "+pts.Count+" "+checksum);
            }else if(args[0]=="trace"){
                t.Restart();
                using(var v=new GrainReferenceVerifier(clock,table)){
                    string line;while((line=Console.ReadLine())!=null)v.Feed(line);
                    string hash=v.Finish();
                    Metric("trace",t);
                    Console.WriteLine("PROOF "+hash+" "+v.Shown+" "+v.Hidden+" "+v.Reused+" "+v.SyntaxFields);
                }
            }else throw new ArgumentException("mode");
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
