using System;
using System.Globalization;
using System.Runtime.InteropServices;

[StructLayout(LayoutKind.Sequential)]
internal struct ResolvedEncoderOptions
{
    public uint Slots,BFrames,BRef,Lookahead;
}
[StructLayout(LayoutKind.Sequential)]
internal struct EncoderOptions
{
    public const uint Auto=uint.MaxValue;
    public uint Version,Preset,Average,Maxrate,Buffer,Cq256,BFrames,BRef,Lookahead,Aq,Temporal,Multipass,BAdapt,SceneCut,Split,Codec,Tune;
    public bool TenBit => Codec!=2;
    public bool Av1 => Codec==3;
    public string Name => Codec==1?"hevc":Codec==2?"h264":"av1";
    public string TuneName => Tune==5?"UHQ":"HQ";
    public static EncoderOptions Parse(string value)
    {
        var fields=value.Split(',');
        if(fields.Length!=17)throw new ArgumentException("Invalid FGS NVENC config field count");
        var p=new uint[17];
        for(int i=0;i<p.Length;i++)p[i]=uint.Parse(fields[i],NumberStyles.None,CultureInfo.InvariantCulture);
        var opt=new EncoderOptions{Version=p[0],Preset=p[1],Average=p[2],Maxrate=p[3],Buffer=p[4],Cq256=p[5],BFrames=p[6],BRef=p[7],Lookahead=p[8],Aq=p[9],Temporal=p[10],Multipass=p[11],BAdapt=p[12],SceneCut=p[13],Split=p[14],Codec=p[15],Tune=p[16]};
        if(opt.Version!=3||opt.Codec<1||opt.Codec>3)throw new ArgumentException("Invalid FGS NVENC config");
        return opt;
    }
    public void Verify(ResolvedEncoderOptions effective)
    {
        uint b=effective.BFrames,refMode=effective.BRef,la=effective.Lookahead;
        if(b>31||refMode>2||la>31-b||effective.Slots!=Math.Max(8u,Math.Max(4u*(b+1u),la+b+6u))||
            (BFrames!=Auto&&b!=BFrames)||(BRef!=Auto&&refMode!=BRef)||(Lookahead!=Auto&&la!=Math.Min(Lookahead,31u-b)))
            throw new InvalidOperationException("Managed/native resolved NVENC configuration mismatch");
    }
}
