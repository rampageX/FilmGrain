using System;
using System.Globalization;
using System.Runtime.InteropServices;

// Independent from the unchanged encoder-parameter ABI. ISO H.273 IDs.
// RGB remains transfer-encoded throughout interpolation; no EOTF/OETF is inserted.
[StructLayout(LayoutKind.Sequential)]
internal struct SignalOptions
{
    public uint Matrix,Primaries,Transfer,Full,Mastering,Light;
    public uint Gx,Gy,Bx,By,Rx,Ry,Wx,Wy,MaxLuma,MinLuma,MaxCll,MaxFall;
    public static SignalOptions Parse(string text)
    {
        string[] p=text.Split(',');
        if(p.Length!=18)throw new ArgumentException("Invalid RIFE signal config length");
        uint[] v=Array.ConvertAll(p,x=>uint.Parse(x,NumberStyles.None,CultureInfo.InvariantCulture));
        var s=new SignalOptions{Matrix=v[0],Primaries=v[1],Transfer=v[2],Full=v[3],Mastering=v[4],Light=v[5],
            Gx=v[6],Gy=v[7],Bx=v[8],By=v[9],Rx=v[10],Ry=v[11],Wx=v[12],Wy=v[13],MaxLuma=v[14],MinLuma=v[15],MaxCll=v[16],MaxFall=v[17]};
        _=s.Coefficients;
        if(s.Full>1||s.Mastering>1||s.Light>1)throw new ArgumentException("Invalid RIFE signal flags");
        return s;
    }
    (double Kr,double Kb) Coefficients => Matrix switch
    {
        1=>(0.2126,0.0722),4=>(0.30,0.11),5 or 6=>(0.299,0.114),7=>(0.212,0.087),9=>(0.2627,0.0593),
        _=>throw new ArgumentException("Unsupported non-constant-luminance matrix")
    };
    static string F(double x)=>x.ToString("0.0###########",CultureInfo.InvariantCulture);
    double Kr=>Coefficients.Kr;
    double Kb=>Coefficients.Kb;
    double Kg=>1-Kr-Kb;
    public string RedChroma=>F(2*(1-Kr));
    public string BlueChroma=>F(2*(1-Kb));
    public string GreenCb=>Matrix==1?"0.187324":F(2*Kb*(1-Kb)/Kg);
    public string GreenCr=>Matrix==1?"0.468124":F(2*Kr*(1-Kr)/Kg);
    string Weights=>Matrix==1?"0.2126, 0.7152, 0.0722":F(Kr)+", "+F(Kg)+", "+F(Kb);
    public string OutputShader(string shader,bool tenBit)
    {
        const string l8="(16.0 + 219.0 * dot(c, float3(0.2126, 0.7152, 0.0722))) / 255.0";
        const string c8="(128.0 + 224.0 * float2(cb, cr)) / 255.0";
        const string cb="dot(c, float3(-0.2126, -0.7152, 0.9278)) / 1.8556";
        const string cr="dot(c, float3(0.7874, -0.7152, -0.0722)) / 1.5748";
        if(!shader.Contains(l8)||!shader.Contains(c8)||!shader.Contains(cb)||!shader.Contains(cr))
            throw new InvalidOperationException("Unexpected pinned NV12 shader source");
        if(Matrix!=1)
            shader=shader.Replace(cb,"dot(c, float3("+F(-Kr)+", "+F(-Kg)+", "+F(1-Kb)+")) / "+BlueChroma)
                         .Replace(cr,"dot(c, float3("+F(1-Kr)+", "+F(-Kg)+", "+F(-Kb)+")) / "+RedChroma);
        string y="dot(c, float3("+Weights+"))";
        // Round P010 code before left alignment. Never use full 16-bit UNORM
        // quantization as a substitute for the top ten-bit sample layout.
        string l=tenBit?(Full==1?"round(saturate("+y+") * 1023.0)":"round(64.0 + 876.0 * "+y+")")+" * (64.0 / 65535.0)"
            :Full==1?y:l8.Replace("0.2126, 0.7152, 0.0722",Weights);
        string c=tenBit?(Full==1?"round(clamp(512.0 + 1023.0 * float2(cb, cr), 0.0, 1023.0))":"round(512.0 + 896.0 * float2(cb, cr))")+" * (64.0 / 65535.0)"
            :Full==1?"saturate((128.0 + 255.0 * float2(cb, cr)) / 255.0)":c8;
        return shader.Replace(l8,l).Replace(c8,c);
    }
}
