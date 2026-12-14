using System;
using System.IO;
using System.Numerics;

internal static class ManagedClockTests
{
    static void Require(bool value,string error){if(!value)throw new Exception(error);}
    static int Main(string[] args)
    {
        RifeGpuClock.Contract();RifePacketClock.Contract();
        var c=new RifeGpuClock(100,1,15360,60000,1001,60,1);
        long[] pts={100,356,868,1124,1125,2000};long k=0;
        for(int i=1;i<pts.Length;i++)
        {
            BigInteger a=c.At(pts[i-1]),b=c.At(pts[i]);
            while(c.OutputAt(k)<b)
            {
                double f=RifeGpuClock.Fraction(c.OutputAt(k),a,b);
                Require(f>=0&&f<1,"Invalid interpolation position");k++;
            }
        }
        long end=c.EndCount(2000,256,875);
        Require(end==9&&k<=end,"Exact rational end count");
        // Decoding order differs from display order; two transport blocks may
        // round to the same millisecond but each token remains unique.
        var manifest=new RifePacketClock(new StringReader("packet|pts=100|duration=8|flags=K__\npacket|pts=108|duration=4|flags=___\npacket|pts=101|duration=7|flags=___\nstream|time_base=1/100000\n"));
        Require(manifest.Bind(10000)==1&&manifest.Bind(10000)==2&&manifest.Bind(10000)==3,"Sub-ms packet identity");
        Require(manifest.Display(1).Pts==100&&manifest.Display(3).Pts==101&&manifest.Display(2).Pts==108,"Presentation ordering");
        manifest.Complete();
        if(args.Length==1)
        {
            using var file=File.OpenText(args[0]);
            var source=new RifePacketClock(file);
            Console.WriteLine($"Real input packet metadata count={source.Count} time_base={source.TbNum}/{source.TbDen}");
        }
        Console.WriteLine("RIFE exact clock / packet protocol PASS");return 0;
    }
}
