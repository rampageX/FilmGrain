using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Fgs.GrainWorkshop;
internal static class GW04ReferenceVerifyAudit
{
    private static int Main(string[] args)
    {
        try {
            if(args.Length!=3)throw new ArgumentException("trace clock table-or-dash");
            var lines=File.ReadAllLines(args[1]);var head=lines[0].Split(' ');
            var pts=new List<long>();for(int i=1;i<lines.Length;i++)pts.Add(long.Parse(lines[i],CultureInfo.InvariantCulture));
            var clock=new GrainFrameClock(pts,long.Parse(head[2],CultureInfo.InvariantCulture),
                int.Parse(head[0],CultureInfo.InvariantCulture),int.Parse(head[1],CultureInfo.InvariantCulture));
            GrainTable table=null;if(args[2]!="-")using(var r=File.OpenText(args[2]))table=GrainTable.Read(r);
            using(var v=new GrainReferenceVerifier(clock,table)){
                foreach(string line in File.ReadLines(args[0]))v.Feed(line);
                string hash=v.Finish();
                Console.WriteLine(hash+" "+v.Shown+" "+v.Hidden+" "+v.Reused+" "+v.SyntaxFields);
            }
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e.ToString());return 1;}
    }
}
