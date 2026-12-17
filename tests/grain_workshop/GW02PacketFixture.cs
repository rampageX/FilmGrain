using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Fgs.GrainWorkshop;

internal static class PacketFixture
{
    public static int Main(string[] args)
    {
        var pts = new List<long>();
        foreach(string line in File.ReadAllLines(args[0]))
            pts.Add(long.Parse(line,CultureInfo.InvariantCulture));
        var clock=GrainClock.OutputBoundaries(pts,long.Parse(args[1],CultureInfo.InvariantCulture),
            int.Parse(args[2],CultureInfo.InvariantCulture),int.Parse(args[3],CultureInfo.InvariantCulture));
        const string modelA="p 0 6 0 8 0 1 0 0 0 0 0 0\nsY 2 0 12 255 24\nsCb 0\nsCr 0\ncY\ncCb 0\ncCr 0\n";
        const string modelB="p 0 6 0 8 0 1 0 0 0 0 0 0\nsY 2 0 48 255 64\nsCb 0\nsCr 0\ncY\ncCb 0\ncCr 0\n";
        var source=GrainTable.Read(new StringReader("filmgrn1\nE 0 10 1 100 1\n"+modelA+
            "E 10 20 0 0 0\nE 30 40 1 65000 1\n"+modelB));
        var indices=new List<int>();
        // Deliberate duplicate output mapping for an inserted frame, explicit
        // disabled frame, uncovered gap and a different active model.
        for(int i=0;i<pts.Count;i++) indices.Add(new[]{0,0,1,2,3,3}[i%6]);
        var mapped=source.MapFrames(new ulong[]{0,10,20,30},clock,indices).Scale(50);
        using(var writer=new StreamWriter(args[4],false,new UTF8Encoding(false)))
            mapped.WriteForGrav1synth(writer);
        return 0;
    }
}
