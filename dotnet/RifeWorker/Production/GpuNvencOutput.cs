// Independent P03 bridge to the installed NVIDIA driver.
// The NV12 shader and D3D11 plane-view interface are supplied by the exact
// AiFrameGenerator v1.0.2 runtime, not modified/reimplemented here.
using System;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using InterpolatIt.Core.Gpu;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

internal sealed class GpuNvencOutput : IDisposable
{
    // The native ring is sized for the actual B frames and lookahead.
    const int BatchLimit = 3;
    readonly bool batch;
    readonly (uint Slot,ulong Pts)[] pending=new (uint,ulong)[BatchLimit];
    int pendingCount;
    bool conversionInFlight;
    public long FenceCount { get; private set; }
    public int PeakUnsubmitted { get; private set; }
    const string Dll = "FGS_RifeNvenc.dll";
    [StructLayout(LayoutKind.Sequential)]
    internal struct Stats
    {
        public ulong Frames, TsBytes, BitstreamBytes, MaxPending;
        public double WorkerWaitMs, WorkerWriteMs;
    }
    [DllImport(Dll, CallingConvention=CallingConvention.Cdecl, ExactSpelling=true)]
    static extern IntPtr fgs_error();
    [DllImport(Dll, CallingConvention=CallingConvention.Cdecl, ExactSpelling=true, CharSet=CharSet.Unicode)]
    static extern int fgs_create_v3(IntPtr device,uint w,uint h,uint n,uint d,in EncoderOptions options,[MarshalAs(UnmanagedType.LPWStr)] string path,out IntPtr handle,out ResolvedEncoderOptions effective);
    [DllImport(Dll, CallingConvention=CallingConvention.Cdecl, ExactSpelling=true)]
    static extern int fgs_register(IntPtr handle,uint index,IntPtr resource);
    [DllImport(Dll, CallingConvention=CallingConvention.Cdecl, ExactSpelling=true)]
    static extern int fgs_acquire(IntPtr handle,out uint index);
    [DllImport(Dll, CallingConvention=CallingConvention.Cdecl, ExactSpelling=true)]
    static extern int fgs_submit(IntPtr handle,uint index,ulong pts);
    [DllImport(Dll, CallingConvention=CallingConvention.Cdecl, ExactSpelling=true)]
    static extern int fgs_finish(IntPtr handle,out Stats stats);
    [DllImport(Dll, CallingConvention=CallingConvention.Cdecl, ExactSpelling=true)]
    static extern void fgs_destroy(IntPtr handle);

    readonly GpuDevice gpu;
    readonly int width,height;
    readonly bool tenBit;
    Slot?[] slots=Array.Empty<Slot?>();
    ID3D11VertexShader? vs;
    ID3D11PixelShader? luma,chroma;
    IntPtr handle;
    bool finished;
    public double AcquireMs { get; private set; }
    public double ConversionSubmitMs { get; private set; }
    public double FenceMs { get; private set; }
    public double NvencSubmitMs { get; private set; }
    public double FinishMs { get; private set; }
    public Stats Result { get; private set; }
    public ResolvedEncoderOptions Effective { get; private set; }
    public long PoolPixelBytes => (long)slots.Length*width*height*3/(tenBit?1:2);
    static double Ms(long t)=>Stopwatch.GetElapsedTime(t).TotalMilliseconds;
    static void Check(int code)
    {
        if(code!=0)throw new InvalidOperationException("Direct NVENC: "+(Marshal.PtrToStringUTF8(fgs_error())??"Unknown error")+" (no fallback).");
    }
    sealed class Slot:IDisposable
    {
        public readonly ID3D11Texture2D Texture;
        public readonly ID3D11RenderTargetView? Luma,Chroma;
        public Slot(GpuDevice gpu,int w,int h,bool tenBit)
        {
            Texture=gpu.Device.CreateTexture2D(new Texture2DDescription(tenBit?Format.P010:Format.NV12,(uint)w,(uint)h,1,1,BindFlags.RenderTarget|BindFlags.ShaderResource));
            try
            {
                Luma=gpu.Device.CreateRenderTargetView(Texture,new RenderTargetViewDescription(Texture,RenderTargetViewDimension.Texture2D,tenBit?Format.R16_UNorm:Format.R8_UNorm));
                Chroma=gpu.Device.CreateRenderTargetView(Texture,new RenderTargetViewDescription(Texture,RenderTargetViewDimension.Texture2D,tenBit?Format.R16G16_UNorm:Format.R8G8_UNorm));
            }
            catch{Dispose();throw;}
        }
        public void Dispose(){Chroma?.Dispose();Luma?.Dispose();Texture.Dispose();}
    }

    public GpuNvencOutput(GpuDevice device,int w,int h,uint n,uint d,EncoderOptions options,string path,bool batch=false)
    {
        gpu=device;width=w;height=h;this.batch=batch;tenBit=options.TenBit;
        try
        {
            if((gpu.Device.CheckFormatSupport(tenBit?Format.P010:Format.NV12)&FormatSupport.RenderTarget)==0)
                throw new InvalidOperationException("GPU cannot render required NV12/P010 plane views (no fallback).");
            vs=gpu.Device.CreateVertexShader(ShaderLibrary.Compile("Fullscreen.hlsl","main","vs_5_0"));
            // Reuse the accepted BT.709 matrix and centered chroma sampling.
            // Only the output quantizer changes: 10-bit legal range in the
            // high ten bits of each P010 word. RIFE synthesis is still BGRA8.
            string shader=ShaderLibrary.LoadSource("ToNv12.hlsl");
            const string l8="(16.0 + 219.0 * dot(c, float3(0.2126, 0.7152, 0.0722))) / 255.0";
            const string c8="(128.0 + 224.0 * float2(cb, cr)) / 255.0";
            if(!shader.Contains(l8)||!shader.Contains(c8))throw new InvalidOperationException("Unexpected pinned NV12 shader source");
            if(tenBit)shader=shader.Replace(l8,"round(64.0 + 876.0 * dot(c, float3(0.2126, 0.7152, 0.0722))) * (64.0 / 65535.0)")
                         .Replace(c8,"round(512.0 + 896.0 * float2(cb, cr)) * (64.0 / 65535.0)");
            luma=gpu.Device.CreatePixelShader(ShaderLibrary.CompileSource(shader,tenBit?"FgsToP010.hlsl":"FgsToNv12.hlsl","Luma","ps_5_0"));
            chroma=gpu.Device.CreatePixelShader(ShaderLibrary.CompileSource(shader,tenBit?"FgsToP010.hlsl":"FgsToNv12.hlsl","Chroma","ps_5_0"));
            Check(fgs_create_v3(gpu.Device.NativePointer,(uint)w,(uint)h,n,d,in options,path,out handle,out ResolvedEncoderOptions effective));
            options.Verify(effective);Effective=effective;uint count=effective.Slots;
            slots=new Slot?[checked((int)count)];
            for(uint i=0;i<count;i++)
            {
                slots[i]=new Slot(gpu,w,h,tenBit);
                Check(fgs_register(handle,i,slots[i]!.Texture.NativePointer));
            }
            Console.WriteLine($"Direct NVENC: {count} {(tenBit?"P010":"NV12")} textures, GPU payload {PoolPixelBytes/1048576.0:F1} MiB, P{options.Preset} {options.TuneName} VBR/CQ, B={effective.BFrames}, B-ref={effective.BRef}, lookahead requested={(options.Lookahead==EncoderOptions.Auto?"preset":options.Lookahead.ToString())} effective={effective.Lookahead}; no CPU pixel readback. RIFE internal BGRA8.");
        }
        catch{Dispose();throw;}
    }

    public void Emit(ID3D11ShaderResourceView source,long index)
    {
        if(finished)throw new InvalidOperationException("Emit after EOS");
        long t=Stopwatch.GetTimestamp();
        Check(fgs_acquire(handle,out uint i));AcquireMs+=Ms(t);
        Slot slot=slots[i]!;
        t=Stopwatch.GetTimestamp();
        // Source belongs to this same D3D11 device and is already shader-readable.
        // Unlike capture Mp4Recorder, no intermediate BGRA texture copy is needed.
        var ctx=gpu.Context;
        conversionInFlight=true;
        using(gpu.UseContext())
        {
            ctx.IASetInputLayout(null);
            ctx.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
            ctx.VSSetShader(vs!);
            ctx.PSSetShaderResource(0,source);
            ctx.OMSetRenderTargets(slot.Luma!);
            ctx.RSSetViewport(0,0,width,height);
            ctx.PSSetShader(luma!);
            ctx.Draw(3,0);
            ctx.OMSetRenderTargets(slot.Chroma!);
            ctx.RSSetViewport(0,0,width/2,height/2);
            ctx.PSSetShader(chroma!);
            ctx.Draw(3,0);
            ctx.PSUnsetShaderResources(0,1);
            ctx.OMSetRenderTargets(0,[],null!);
        }
        ConversionSubmitMs+=Ms(t);
        // Each P010 surface remains reserved until its conversion is complete
        // and the native encoder owns it. Immediate-context draws preserve
        // ordering even when the same BGRA synth target is reused.
        pending[pendingCount++]=(i,checked((ulong)index));
        PeakUnsubmitted=Math.Max(PeakUnsubmitted,pendingCount);
        if(!batch||pendingCount==BatchLimit)Flush();
    }

    public void Flush()
    {
        if(pendingCount==0)return;
        long t=Stopwatch.GetTimestamp();
        gpu.WaitForGpu();FenceMs+=Ms(t);FenceCount++;conversionInFlight=false;
        // Publish in exactly the original monotonically increasing PTS order.
        for(int j=0;j<pendingCount;j++)
        {
            t=Stopwatch.GetTimestamp();
            Check(fgs_submit(handle,pending[j].Slot,pending[j].Pts));NvencSubmitMs+=Ms(t);
        }
        pendingCount=0;
    }

    public void Finish(long expected)
    {
        Flush();
        long t=Stopwatch.GetTimestamp();
        Check(fgs_finish(handle,out Stats stats));FinishMs+=Ms(t);
        if(stats.Frames!=(ulong)expected)throw new InvalidOperationException("Direct NVENC frame counter mismatch");
        Result=stats;finished=true;
    }
    public void Dispose()
    {
        // Never unregister a P010 texture with an outstanding D3D11 draw.
        // If the fence itself failed, propagate the error; the private job is
        // the last resort rather than handing potentially live resources back.
        if(conversionInFlight){gpu.WaitForGpu();conversionInFlight=false;}
        if(handle!=IntPtr.Zero){fgs_destroy(handle);handle=IntPtr.Zero;}
        foreach(var slot in slots)slot?.Dispose();
        chroma?.Dispose();chroma=null;luma?.Dispose();luma=null;vs?.Dispose();vs=null;
    }
}
