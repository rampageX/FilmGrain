// Metadata-only packet manifest for the exact Direct route. A remux to
// Matroska rounds timestamps to milliseconds; do not interpolate on that
// lossy clock. Bind each compressed packet to its original integer PTS and
// duration, and pass an opaque token through CUVID's display callback.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Numerics;

internal sealed class RifePacketClock
{
    internal readonly record struct Timing(long Pts,long Duration,bool Discard);
    readonly List<Timing> packets=new();
    readonly bool[] displayed;
    int bound;
    long previous;bool havePrevious;
    internal int TbNum {get;}
    internal int TbDen {get;}
    internal int Count=>packets.Count;
    internal int Bound=>bound;
    static long Parse(string value)=>long.Parse(value,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture);
    internal RifePacketClock(TextReader input)
    {
        string? line;int num=0,den=0;
        while((line=input.ReadLine())!=null)
        {
            if(line.Length==0)continue;
            var fields=line.Split('|');
            if(fields[0]=="packet")
            {
                long pts=long.MinValue,dur=0;bool discard=false;
                foreach(string field in fields)
                {
                    if(field.StartsWith("pts=")&&field!="pts=N/A")pts=Parse(field.Substring(4));
                    if(field.StartsWith("duration=")&&field!="duration=N/A")dur=Parse(field.Substring(9));
                    if(field.StartsWith("flags="))discard=field.Substring(6).Contains('D');
                }
                if(pts==long.MinValue||dur<0)throw new InvalidDataException("Packet clock unavailable (missing PTS or invalid duration)");
                packets.Add(new Timing(pts,dur,discard));
            }
            else if(fields[0]=="stream")
            {
                foreach(string field in fields)if(field.StartsWith("time_base="))
                {
                    var p=field.Substring(10).Split('/');
                    if(num!=0||p.Length!=2)throw new InvalidDataException("Ambiguous packet timebase");
                    num=checked((int)Parse(p[0]));den=checked((int)Parse(p[1]));
                }
            }
        }
        if(packets.Count==0||num<=0||den<=0)throw new InvalidDataException("Missing video packet clock");
        TbNum=num;TbDen=den;displayed=new bool[packets.Count];
    }
    internal static RifePacketClock Probe(string ffprobe,string source,string report)
    {
        var si=new ProcessStartInfo(ffprobe){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(var a in new[]{"-v","error","-select_streams","v:0","-show_packets","-show_streams","-show_entries","packet=pts,duration,flags:stream=time_base","-of","compact=p=1:nk=0",source})si.ArgumentList.Add(a);
        using var p=Process.Start(si)??throw new IOException("Could not start FFprobe packet clock");
        var stderr=p.StandardError.ReadToEndAsync();
        try
        {
            var clock=new RifePacketClock(p.StandardOutput);
            p.WaitForExit();
            string error=stderr.GetAwaiter().GetResult();
            File.WriteAllText(Path.Combine(report,"PacketClock.log"),error);
            if(p.ExitCode!=0)throw new IOException("FFprobe packet clock failed: "+error);
            return clock;
        }
        finally{if(!p.HasExited){p.Kill(entireProcessTree:true);p.WaitForExit();}}
    }
    internal long Bind(long transportPts)
    {
        if(bound>=Count)throw new InvalidDataException("Remux introduced unexpected compressed packets");
        var p=packets[bound];
        // Matroska transport uses 1ms resolution. Match with integer arithmetic,
        // but NEVER use the rounded transport value in interpolation.
        var difference=BigInteger.Abs(new BigInteger(transportPts)*TbDen-new BigInteger(p.Pts)*TbNum*10000000);
        if(difference>new BigInteger(TbDen)*5000)
            throw new InvalidDataException($"Remux packet {bound} PTS differs from source packet clock");
        return ++bound; // nonzero unique token, including colliding transport PTS
    }
    internal Timing Display(long token)
    {
        if(token<=0||token>Count)throw new InvalidDataException("NVDEC display token outside source packet clock");
        int i=checked((int)(token-1));var p=packets[i];
        if(displayed[i]||(!p.Discard&&havePrevious&&p.Pts<=previous))
            throw new InvalidDataException("NVDEC display PTS duplicated or non-increasing");
        displayed[i]=true;if(!p.Discard){previous=p.Pts;havePrevious=true;}return p;
    }
    internal void Complete()
    {
        if(bound!=Count)throw new InvalidDataException("Remux packet count differs from source");
        // Some discard/preroll access units may not be presented. Otherwise
        // failure is explicit rather than inventing/re-indexing timestamps.
        for(int i=0;i<Count;i++)if(!displayed[i]&&!packets[i].Discard)
            throw new InvalidDataException($"Source packet {i} has no decoded presentation");
    }
    internal static void Contract()
    {
        var p=new RifePacketClock(new StringReader("packet|pts=0|duration=4|flags=K__\npacket|pts=9|duration=2|flags=___\npacket|pts=4|duration=5|flags=___\nstream|time_base=1/1000\n"));
        if(p.Bind(0)!=1||p.Bind(90000)!=2||p.Bind(40000)!=3)throw new Exception("RIFE packet token contract");
        if(p.Display(1).Pts!=0||p.Display(3).Pts!=4||p.Display(2).Duration!=2)throw new Exception("RIFE reordered display contract");
        p.Complete();
        try{p.Display(2);throw new Exception("Duplicate display accepted");}catch(InvalidDataException){}
        var sub=new RifePacketClock(new StringReader("packet|pts=1|duration=1\npacket|pts=2|duration=1\nstream|time_base=1/100000\n"));
        if(sub.Bind(0)==sub.Bind(0)||sub.Display(1).Pts==sub.Display(2).Pts)throw new Exception("Sub-ms source clock lost");
        sub.Complete();
    }
}
