// Exact presentation-time clock shared by Direct PTS and Filtered IPC.
// Integer products determine inclusion and frame count; floating point is used
// only for the model timestep inside an already-selected adjacent pair.
using System;
using System.IO;
using System.Numerics;

internal sealed class RifeGpuClock
{
    readonly int tn,td,dn,dd,sn,sd;
    readonly long origin;
    internal RifeGpuClock(long origin,int tbNum,int tbDen,int dstNum,int dstDen,int srcNum,int srcDen)
    {
        sn=srcNum;sd=srcDen;
        if(tbNum<=0||tbDen<=0||dstNum<=0||dstDen<=0||sn<0||sd<0||(sn>0&&sd==0))throw new ArgumentException("Invalid source/target clock");
        this.origin=origin;tn=tbNum;td=tbDen;dn=dstNum;dd=dstDen;
    }
    internal BigInteger At(long pts)=>(new BigInteger(pts)-origin)*tn*dn;
    internal BigInteger OutputAt(long index)=>new BigInteger(index)*dd*td;
    internal static double Fraction(BigInteger pos,BigInteger left,BigInteger right)
    {
        if(right<=left||pos<left||pos>=right)throw new IOException("Invalid presentation interval");
        return (double)(pos-left)/(double)(right-left);
    }
    static long Ceil(BigInteger n,BigInteger d)
    {
        if(n<=0||d<=0)throw new IOException("Empty source timeline");
        return checked((long)((n+d-1)/d));
    }
    internal long EndCount(long last,long duration,long priorDelta)
    {
        if(duration<0||priorDelta<0)throw new IOException("Invalid source duration");
        var end=At(last);
        if(duration>0||priorDelta>0)
            return Ceil(end+new BigInteger(duration>0?duration:priorDelta)*tn*dn,OutputAt(1));
        if(sn>0&&sd>0)
            return Ceil(end*sn+new BigInteger(sd)*dn*td,OutputAt(1)*sn);
        throw new IOException("Final source duration unavailable");
    }
    internal static long ClipCount(decimal seconds,int dstNum,int dstDen)
    {
        if(seconds==0)return long.MaxValue;
        if(seconds<0)throw new ArgumentException("Negative clip duration");
        int[] b=decimal.GetBits(seconds);
        BigInteger n=(uint)b[0]+(new BigInteger((uint)b[1])<<32)+(new BigInteger((uint)b[2])<<64);
        return Ceil(n*dstNum,BigInteger.Pow(10,(b[3]>>16)&255)*dstDen);
    }
    internal static void Contract()
    {
        var c=new RifeGpuClock(125,1,1000,60,1,25,1);
        if(c.At(165)!=2400||c.OutputAt(2)!=2000||c.EndCount(165,40,40)!=5)throw new Exception("RIFE exact clock");
        var v=new RifeGpuClock(-20,1,1000,60,1,0,0);
        if(v.At(21)!=2460||v.EndCount(80,0,59)!=10||Math.Abs(Fraction(v.OutputAt(2),v.At(-20),v.At(21))-2000.0/2460)>1e-12)
            throw new Exception("RIFE VFR tail clock");
        var single=new RifeGpuClock(-123,1,15360,60,1,30,1);
        if(single.EndCount(-123,0,0)!=2||ClipCount(69.340365m,60,1)!=4161||ClipCount(0.01m,60,1)!=1)
            throw new Exception("RIFE clip/single-frame clock");
        var huge=new RifeGpuClock(long.MinValue,1,1000000000,239999999,1000000,0,0);
        if(huge.At(long.MaxValue)<=huge.At(0))throw new Exception("RIFE wide clock");
        try{Fraction(1,2,2);throw new Exception("Nonincreasing interval accepted");}catch(IOException){}
    }
}
