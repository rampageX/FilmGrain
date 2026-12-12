// FGS RIFE GPU filter worker endpoint. The pipe contains fixed-width
// metadata and resource handles only; all pixel reads/writes are D3D11 draws.
using System;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using InterpolatIt.Core.Gpu;
using Vortice.Direct3D;
using Vortice.Direct3D11;

internal sealed class GpuIpcSession : IDisposable
{
    const uint Need=1,Input=2,Eof=3,Output=4,Ack=5,Done=6;
    const string Dll="FGS_RifeGpuBridge.dll";
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)]static extern IntPtr fgs_rife_ipc_error();
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)]static extern int fgs_rife_ipc_client_open(IntPtr dev,[In] ulong[] handles,[Out] IntPtr[] textures,out IntPtr result);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)]static extern int fgs_rife_ipc_client_acquire(IntPtr client,uint direction);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)]static extern int fgs_rife_ipc_client_release(IntPtr client,uint direction);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)]static extern void fgs_rife_ipc_client_close(IntPtr client);
    static void Check(int code){if(code!=0)throw new IOException("RIFE GPU bridge: "+Marshal.PtrToStringUTF8(fgs_rife_ipc_error()));}
    readonly NamedPipeClientStream pipe;
    readonly BinaryReader read;
    readonly BinaryWriter write;
    readonly ulong[] handles=new ulong[4];
    readonly ID3D11Texture2D?[] planes=new ID3D11Texture2D?[4];
    ID3D11ShaderResourceView? y,uv;
    ID3D11RenderTargetView? outY,outUv;
    ID3D11VertexShader? vs;
    ID3D11PixelShader? conversion,luma,chroma;
    IntPtr client;
    GpuDevice? gpu;
    internal readonly int Width, Height, Depth, TbNum, TbDen, SrcNum, SrcDen, DstNum, DstDen;
    internal readonly long Luid;
    internal readonly SignalOptions Signal;
    internal long Inputs {get;private set;}
    internal long Outputs {get;private set;}
    bool eof,finished;
    readonly record struct Msg(uint Type,long A,long B,long C);
    Msg Receive()
    {
        uint type=read.ReadUInt32();if(read.ReadUInt32()!=0)throw new IOException("Unknown RIFE IPC flags");
        return new Msg(type,read.ReadInt64(),read.ReadInt64(),read.ReadInt64());
    }
    void Send(uint type,long a,long b=0,long c=0)
    {
        write.Write(type);write.Write(0u);write.Write(a);write.Write(b);write.Write(c);
    }
    public GpuIpcSession(string name)
    {
        const string prefix=@"\\.\pipe\";
        if(!name.StartsWith(prefix+"FGS-RIFE-",StringComparison.Ordinal))throw new ArgumentException("Invalid private RIFE IPC name");
        pipe=new NamedPipeClientStream(".",name.Substring(prefix.Length),PipeDirection.InOut,PipeOptions.None);
        read=new BinaryReader(pipe);write=new BinaryWriter(pipe);
        try{
            pipe.Connect(180000);
            if(read.ReadUInt32()!=1||read.ReadUInt32()!=60)throw new IOException("RIFE GPU bridge ABI mismatch");
            Width=checked((int)read.ReadUInt32());Height=checked((int)read.ReadUInt32());Depth=checked((int)read.ReadUInt32());
            Signal=new SignalOptions{Matrix=read.ReadUInt32(),Primaries=read.ReadUInt32(),Transfer=read.ReadUInt32(),Full=read.ReadUInt32()};
            TbNum=checked((int)read.ReadUInt32());TbDen=checked((int)read.ReadUInt32());
            SrcNum=checked((int)read.ReadUInt32());SrcDen=checked((int)read.ReadUInt32());DstNum=checked((int)read.ReadUInt32());DstDen=checked((int)read.ReadUInt32());
            Luid=read.ReadInt64();for(int i=0;i<4;i++)handles[i]=read.ReadUInt64();
            if(Width<2||Height<2||Width>16384||Height>16384||((Width|Height)&1)!=0||(Depth!=8&&Depth!=10)||
                TbNum<=0||TbDen<=0||DstNum<=0||DstDen<=0||(decimal)DstNum/DstDen>240||
                Signal.Full>1||((Signal.Transfer==16||Signal.Transfer==18)&&Depth!=10))
                throw new IOException("Invalid IPC picture/clock/signal contract");
        }catch{Dispose();throw;}
    }
    public void Attach(GpuDevice device)
    {
        gpu=device;
        if(GpuDevice.LuidToInt64(gpu.Adapter.Luid)!=Luid)throw new IOException("D3D11/CUDA LUID mismatch");
        var textures=new IntPtr[4];
        Check(fgs_rife_ipc_client_open(gpu.Device.NativePointer,handles,textures,out client));
        for(int i=0;i<4;i++)planes[i]=new ID3D11Texture2D(textures[i]);
        y=gpu.Device.CreateShaderResourceView(planes[0]!);uv=gpu.Device.CreateShaderResourceView(planes[1]!);
        outY=gpu.Device.CreateRenderTargetView(planes[2]!);outUv=gpu.Device.CreateRenderTargetView(planes[3]!);
        vs=gpu.Device.CreateVertexShader(ShaderLibrary.Compile("Fullscreen.hlsl","main","vs_5_0"));
        conversion=gpu.Device.CreatePixelShader(ShaderLibrary.CompileSource(GpuDecodeSource.ColorSource(Depth,Signal.Full==1,Signal),"RifeIpcInput.hlsl","main","ps_5_0"));
        string shader=Signal.OutputShader(ShaderLibrary.LoadSource("ToNv12.hlsl"),Depth==10);
        luma=gpu.Device.CreatePixelShader(ShaderLibrary.CompileSource(shader,"RifeIpcOutput.hlsl","Luma","ps_5_0"));
        chroma=gpu.Device.CreatePixelShader(ShaderLibrary.CompileSource(shader,"RifeIpcOutput.hlsl","Chroma","ps_5_0"));
    }
    void Begin()
    {
        var ctx=gpu!.Context;
        ctx.IASetInputLayout(null);ctx.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);ctx.VSSetShader(vs!);
    }
    void End(int resources)
    {
        var ctx=gpu!.Context;
        ctx.PSUnsetShaderResources(0,checked((uint)resources));ctx.OMSetRenderTargets(0,[],null!);
    }
    public bool Read(ID3D11RenderTargetView target,out long pts,out long duration)
    {
        if(eof||finished||client==IntPtr.Zero)throw new InvalidOperationException("RIFE IPC input state");
        Send(Need,Inputs);Msg m=Receive();pts=duration=0;
        if(m.Type==Eof){if(m.A!=Inputs)throw new IOException("RIFE IPC EOS input count");eof=true;return false;}
        if(m.Type!=Input||m.A!=Inputs)throw new IOException("RIFE IPC input sequence");
        pts=m.B;duration=m.C;
        Check(fgs_rife_ipc_client_acquire(client,0));
        using(gpu!.UseContext())
        {
            Begin();var ctx=gpu.Context;
            ctx.PSSetShader(conversion!);ctx.PSSetShaderResource(0,y!);ctx.PSSetShaderResource(1,uv!);
            ctx.OMSetRenderTargets(target);ctx.RSSetViewport(0,0,Width,Height);ctx.Draw(3,0);End(2);
        }
        // Consumer completes GPU reads before the producer can reuse input.
        gpu.WaitForGpu();Check(fgs_rife_ipc_client_release(client,0));Inputs++;return true;
    }
    public void Emit(ID3D11ShaderResourceView image,long sourceIndex)
    {
        if(finished||client==IntPtr.Zero||sourceIndex<0||sourceIndex>=Inputs)throw new InvalidOperationException("RIFE IPC output state");
        Check(fgs_rife_ipc_client_acquire(client,1));
        using(gpu!.UseContext())
        {
            Begin();var ctx=gpu.Context;ctx.PSSetShaderResource(0,image);
            ctx.PSSetShader(luma!);ctx.OMSetRenderTargets(outY!);ctx.RSSetViewport(0,0,Width,Height);ctx.Draw(3,0);
            ctx.PSSetShader(chroma!);ctx.OMSetRenderTargets(outUv!);ctx.RSSetViewport(0,0,Width/2,Height/2);ctx.Draw(3,0);End(1);
        }
        gpu.WaitForGpu();Check(fgs_rife_ipc_client_release(client,1));
        Send(Output,Outputs,sourceIndex);Msg m=Receive();
        if(m.Type!=Ack||m.A!=Outputs)throw new IOException("Missing GPU output release acknowledgement");
        Outputs++;
    }
    public void Complete()
    {
        if(!eof||Inputs<=0||Outputs<=0||finished)throw new IOException("RIFE IPC incomplete clock");
        Send(Done,Outputs,Inputs);finished=true;
    }
    public void Dispose()
    {
        chroma?.Dispose();luma?.Dispose();conversion?.Dispose();vs?.Dispose();outUv?.Dispose();outY?.Dispose();uv?.Dispose();y?.Dispose();
        foreach(var p in planes)p?.Dispose();
        if(client!=IntPtr.Zero){fgs_rife_ipc_client_close(client);client=IntPtr.Zero;}
        // Never send an implicit EOS on failure. The host sees a broken pipe.
        pipe.Dispose();
    }
}

// Output time represented in source-tick * destination-rate units. The
// unchanged interpolator consumes actual source intervals, not guessed frame
// indices. CFR is identical to the direct worker; monotonic VFR is normalized.
internal sealed class RifeGpuClock
{
    readonly int tn,td,dn,dd,sn,sd;readonly long origin;
    internal RifeGpuClock(long origin,int tbNum,int tbDen,int dstNum,int dstDen,int srcNum,int srcDen)
    {this.origin=origin;tn=tbNum;td=tbDen;dn=dstNum;dd=dstDen;sn=srcNum;sd=srcDen;}
    internal decimal At(long pts)=>((decimal)pts-origin)*tn*dn;
    internal decimal OutputAt(long index)=>(decimal)index*dd*td;
    internal decimal End(long last,long duration,long priorDelta)
    {
        if(duration>0)return At(last)+(decimal)duration*tn*dn;
        if(priorDelta>0)return At(last)+(decimal)priorDelta*tn*dn;
        if(sn>0&&sd>0)return At(last)+(decimal)sd*dn*td/sn;
        throw new IOException("Final source duration unavailable");
    }
    internal static void Contract()
    {
        var c=new RifeGpuClock(125,1,1000,60,1,25,1);
        if(c.At(165)!=2400||c.OutputAt(2)!=2000||c.End(165,40,40)!=4800)throw new Exception("RIFE exact clock");
        // Irregular 41/59 ms pair, target clock independent of nominal rate.
        var v=new RifeGpuClock(-20,1,1000,60,1,0,0);
        if(v.At(21)!=2460||v.End(80,0,59)!=9540)throw new Exception("RIFE VFR tail clock");
    }
}
