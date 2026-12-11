using System;
using System.Globalization;
using System.Runtime.InteropServices;

// All fields are unsigned 32-bit values in the versioned native ABI order.
[StructLayout(LayoutKind.Sequential)]
internal struct EncoderOptions
{
    public uint Version,Preset,Average,Maxrate,Buffer,Cq256,BFrames,BRef,Lookahead,Aq,Temporal,Multipass,BAdapt,SceneCut,Split;
    public uint EffectiveLookahead => Math.Min(Lookahead,31u-BFrames);
    public uint PoolSize => Math.Max(8u,Math.Max(4u*(BFrames+1u),EffectiveLookahead+BFrames+6u));
    public static EncoderOptions Parse(string value)
    {
        var fields=value.Split(',');
        if(fields.Length!=15)throw new ArgumentException("Invalid FGS NVENC config field count");
        var p=new uint[15];
        for(int i=0;i<p.Length;i++)p[i]=uint.Parse(fields[i],NumberStyles.None,CultureInfo.InvariantCulture);
        var opt=new EncoderOptions{Version=p[0],Preset=p[1],Average=p[2],Maxrate=p[3],Buffer=p[4],Cq256=p[5],BFrames=p[6],BRef=p[7],Lookahead=p[8],Aq=p[9],Temporal=p[10],Multipass=p[11],BAdapt=p[12],SceneCut=p[13],Split=p[14]};
        if(opt.Version!=1||opt.BFrames>4||opt.Lookahead>32)throw new ArgumentException("Invalid FGS NVENC config");
        return opt;
    }
}
