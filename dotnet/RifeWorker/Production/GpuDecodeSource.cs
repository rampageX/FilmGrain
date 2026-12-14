// P03-B1: compressed FFmpeg Matroska pipe -> native NVDEC worker -> CUDA/D3D11
// planar textures -> transfer-encoded RGB in the requested synthesis precision.
// No full-resolution source pixels cross CPU memory.
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using InterpolatIt.Core.Gpu;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

// The compressed Matroska pipe rounds display PTS to milliseconds. Preserve
// a nominal rational cadence, including isolated missing source ticks, instead
// of shrinking the whole output timeline or admitting arbitrary VFR.
internal sealed class RifeSourceCadence
{
    readonly long num,den;
    long origin,lastPts,lastGap=-1;
    internal long Index {get;private set;}
    internal long MissingTicks {get;private set;}
    internal double MaxErrorMs {get;private set;}
    internal RifeSourceCadence(long num,long den){this.num=num;this.den=den;}
    internal void Accept(long pts,long frame)
    {
        if(frame==0){origin=lastPts=pts;return;}
        decimal elapsed=((decimal)pts-origin)/10000000;
        long tick=checked((long)decimal.Round(elapsed*num/den,0,MidpointRounding.AwayFromZero));
        double error=Math.Abs((double)((elapsed-(decimal)tick*den/num)*1000));
        long step=tick-Index;
        // A one-tick hole on an otherwise exact CFR lattice is distinct from
        // unconstrained VFR. Limit gaps to isolated single ticks (at least
        // one second of nominal cadence between holes).
        if(pts<=lastPts||error>1.01||step<1||step>2||
           (step==2&&lastGap>=0&&(decimal)(tick-lastGap)*den<num))
            throw new InvalidOperationException($"NVDEC source PTS mismatch at {frame}: tick {tick}, step {step}, {error:F3} ms from CFR; only isolated one-tick gaps are supported.");
        if(step==2){MissingTicks++;lastGap=tick;
            Console.WriteLine($"[RIFE clock] isolated missing source tick {tick-1}; preserving source duration.");}
        Index=tick;lastPts=pts;MaxErrorMs=Math.Max(MaxErrorMs,error);
    }
    internal static void Contract()
    {
        var c=new RifeSourceCadence(24000,1001);
        for(long i=0;i<1450;i++)c.Accept((long)decimal.Round(i*1001m/24000*1000)*10000,i);
        c.Accept(605190000,1450);
        if(c.Index!=1451||c.MissingTicks!=1||c.MaxErrorMs>1.01)throw new Exception("RIFE report tail clock");
        var d=new RifeSourceCadence(24,1);d.Accept(1000000,0);d.Accept(1420000,1);
        void Reject(long pts,long i){try{d.Accept(pts,i);}catch(InvalidOperationException){return;}throw new Exception("Invalid VFR admitted");}
        Reject(1420000,2);Reject(1500000,2);Reject(2670000,2);
        d.Accept(2250000,2);Reject(3080000,3);
        if(d.Index!=3||d.MissingTicks!=1)throw new Exception("RIFE gap contract");
    }
}

internal sealed class GpuDecodeSource:IDisposable
{
    const string Dll="FGS_RifeNvdec.dll";
    const int Depth=6;
    [StructLayout(LayoutKind.Sequential)]
    internal struct Stats
    {
        public ulong Packets,CompressedBytes,DecodedPictures,DisplayedFrames,PlaneCopyBytes,PeakReady;
        public double PushMs,MapMs,CopyMs,ProducerWaitMs;
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int ReadFn(IntPtr context,IntPtr buffer,uint bytes);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int ClockPacketFn(IntPtr context,long transportPts,out long token);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern IntPtr fgs_dec_error();
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern int fgs_dec_create(IntPtr device,uint width,uint height,uint bitDepth,uint codec,out IntPtr handle);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern int fgs_dec_register(IntPtr handle,uint index,IntPtr y,IntPtr uv);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern int fgs_dec_feed(IntPtr handle,ReadFn reader,IntPtr context);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern int fgs_dec_feed_clocked(IntPtr handle,ReadFn reader,IntPtr context,ClockPacketFn clock);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern int fgs_dec_pop(IntPtr handle,out uint index,out long pts);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern int fgs_dec_release(IntPtr handle,uint index);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern void fgs_dec_abort(IntPtr handle);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern void fgs_dec_fail(IntPtr handle,[MarshalAs(UnmanagedType.LPUTF8Str)]string reason);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern void fgs_dec_stats(IntPtr handle,out Stats stats);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern void fgs_dec_destroy(IntPtr handle);

    readonly GpuDevice gpu;
    readonly bool deferRelease;
    // First pair holds two source planes; subsequent pairs hold one.
    readonly uint[] held=new uint[2];
    int heldCount;
    public int HeldCount=>heldCount;
    public int PeakHeld {get;private set;}
    public long SharedFenceReleases {get;private set;}
    readonly int width,height,bitDepth;
    readonly long rateNum,rateDen,limit;
    readonly RifeSourceCadence cadence;
    readonly RifePacketClock? packetClock;
    internal long PresentationPts {get;private set;}
    internal long PresentationDuration {get;private set;}
    bool clipRequested;
    internal void StopAtClip(){clipRequested=true;}
    public long ClockIndex=>cadence.Index;
    public long MissingSourceTicks=>cadence.MissingTicks;
    readonly Stream input;
    readonly Action abortRemux;
    readonly Slot?[] slots=new Slot?[Depth];
    ID3D11VertexShader? vs;
    ID3D11PixelShader? ps;
    IntPtr handle;
    Task? worker;
    volatile bool stopping;
    Exception? workerError,readerError;
    bool completed,eof,disposed;
    public long Frames {get;private set;}
    public long CompressedPipeBytes {get;private set;}
    public long PoolBytes => (long)Depth*width*height*3/2*(bitDepth>8?2:1);
    public double ReadMs {get;private set;}
    public double WaitMs {get;private set;}
    public double ConversionSubmitMs {get;private set;}
    public double ConversionFenceMs {get;private set;}
    public double MaxPtsErrorMs=>cadence.MaxErrorMs;
    public Stats Result {get;private set;}
    public bool IntentionalClipStop {get;private set;}
    static double Ms(long t)=>Stopwatch.GetElapsedTime(t).TotalMilliseconds;
    static string NativeError()=>Marshal.PtrToStringUTF8(fgs_dec_error())??"Unknown native error";
    static void Check(int code)
    {
        if(code!=0)throw new InvalidOperationException("NVDEC input: "+NativeError()+" (no fallback).");
    }
    sealed class Slot:IDisposable
    {
        public ID3D11Texture2D? Y,UV;
        public ID3D11ShaderResourceView? YView,UVView;
        public Slot(GpuDevice gpu,int w,int h,int depth)
        {
            try
            {
                var y=depth==8?Format.R8_UNorm:Format.R16_UNorm;
                var uv=depth==8?Format.R8G8_UNorm:Format.R16G16_UNorm;
                Y=gpu.Device.CreateTexture2D(new Texture2DDescription(y,(uint)w,(uint)h,1,1,BindFlags.ShaderResource));
                UV=gpu.Device.CreateTexture2D(new Texture2DDescription(uv,(uint)(w/2),(uint)(h/2),1,1,BindFlags.ShaderResource));
                YView=gpu.Device.CreateShaderResourceView(Y);
                UVView=gpu.Device.CreateShaderResourceView(UV);
            }catch{Dispose();throw;}
        }
        public void Dispose(){UVView?.Dispose();YView?.Dispose();UV?.Dispose();Y?.Dispose();}
    }
    // Match prior swscale BT.709 matrix. At 8-bit, swscale uses point chroma
    // expansion; at high depth it uses horizontal point + vertical bicubic.
    // NVDEC P016 carries the 10-bit code in the top ten bits. Full-res output
    // uses BGRA8 for 8-bit and RGBA16 UNORM for 10-bit.
    // Different rounding/dither from swscale is unavoidable; A/B acceptance checks it.
    internal static string ColorSource(int depth,bool full,SignalOptions signal)
    {
        string scale=depth==8?"255.0":"(65535.0 / 64.0)";
        string yMin=full?"0.0":(depth==8?"16.0":"64.0");
        string ySpan=full?(depth==8?"255.0":"1023.0"):(depth==8?"219.0":"876.0");
        string cMid=depth==8?"128.0":"512.0";
        string cSpan=full?(depth==8?"255.0":"1023.0"):(depth==8?"224.0":"896.0");
        string chroma=depth==8?@"float2 uv = UVPlane.Load(int3(p/2,0));":@"
    uint cw, ch; UVPlane.GetDimensions(cw,ch);
    int2 q = p/2;
    int last = int(ch)-1;
    // libswscale default bicubic B=0 C=0.6 with center-sited vertical chroma.
    // Vertical positions are j-0.25 (even) and j+0.25 (odd). Fold borders.
    int r = q.y;
    float2 c0 = UVPlane.Load(int3(q.x,clamp(r-2,0,last),0));
    float2 c1 = UVPlane.Load(int3(q.x,clamp(r-1,0,last),0));
    float2 c2 = UVPlane.Load(int3(q.x,r,0));
    float2 c3 = UVPlane.Load(int3(q.x,clamp(r+1,0,last),0));
    float2 c4 = UVPlane.Load(int3(q.x,clamp(r+2,0,last),0));
    float2 uv = (p.y & 1) == 0 ?
        -0.028125*c0 + 0.240625*c1 + 0.871875*c2 - 0.084375*c3 :
        -0.084375*c1 + 0.871875*c2 + 0.240625*c3 - 0.028125*c4;";
        return $@"
Texture2D<float> YPlane : register(t0);
Texture2D<float2> UVPlane : register(t1);
float4 main(float4 pos : SV_Position) : SV_Target {{
    int2 p = int2(pos.xy);
    float y = (YPlane.Load(int3(p,0)) * {scale} - {yMin}) / {ySpan};
    {chroma}
    float2 c = (uv * {scale} - {cMid}) / {cSpan};
    float3 rgb = float3(y + {signal.RedChroma} * c.y,
                        y - {signal.GreenCb} * c.x - {signal.GreenCr} * c.y,
                        y + {signal.BlueChroma} * c.x);
    return float4(saturate(rgb), 1.0);
}}";
    }
    public GpuDecodeSource(GpuDevice device,Stream compressed,Action abort,int w,int h,
        int sourceDepth,bool fullRange,string codec,long n,long d,string duration,SignalOptions signal,bool deferRelease=false,RifePacketClock? packetClock=null)
    {
        gpu=device;input=compressed;abortRemux=abort;width=w;height=h;bitDepth=sourceDepth;rateNum=n;rateDen=d;this.deferRelease=deferRelease;
        cadence=new RifeSourceCadence(n,d);this.packetClock=packetClock;
        decimal seconds=decimal.Parse(duration,CultureInfo.InvariantCulture);
        limit=packetClock!=null||seconds==0?long.MaxValue:checked((long)decimal.Ceiling(seconds*n/d));
        if(limit<1)throw new ArgumentException("Empty GPU decode selection");
        uint codecId=codec switch {"h264"=>4u,"hevc"=>8u,"av1"=>11u,_=>throw new ArgumentException("Unsupported NVDEC source codec")};
        try
        {
            vs=gpu.Device.CreateVertexShader(ShaderLibrary.Compile("Fullscreen.hlsl","main","vs_5_0"));
            ps=gpu.Device.CreatePixelShader(ShaderLibrary.CompileSource(ColorSource(bitDepth,fullRange,signal),"FGS_NVDEC_YUV.hlsl","main","ps_5_0"));
            Check(fgs_dec_create(gpu.Device.NativePointer,(uint)w,(uint)h,(uint)bitDepth,codecId,out handle));
            for(uint i=0;i<Depth;i++)
            {
                slots[i]=new Slot(gpu,w,h,sourceDepth);
                Check(fgs_dec_register(handle,i,slots[i]!.Y!.NativePointer,slots[i]!.UV!.NativePointer));
            }
            Console.WriteLine($"NVDEC input: {codec}, {w}x{h}, {sourceDepth}-bit {(fullRange?"full":"limited")} matrix {signal.Matrix}, {Depth} planar texture pairs, nominal {PoolBytes/1048576.0:F1} MiB");
            worker=Task.Run(Feed);
        }
        catch{Dispose();throw;}
    }
    unsafe int ReadCompressed(IntPtr unused,IntPtr dst,uint requested)
    {
        if(stopping)return -1;
        try
        {
            long t=Stopwatch.GetTimestamp();
            int n=input.Read(new Span<byte>((void*)dst,checked((int)requested)));
            ReadMs+=Ms(t);CompressedPipeBytes+=n;return n;
        }
        catch(Exception e){readerError=e;return -1;}
    }
    int BindPacket(IntPtr unused,long pts,out long token)
    {
        token=0;
        try{token=packetClock!.Bind(pts);return 0;}
        catch(Exception e){readerError=e;return -1;}
    }
    void Feed()
    {
        try
        {
            ReadFn reader=ReadCompressed;
            ClockPacketFn clock=BindPacket;
            int code=packetClock==null?fgs_dec_feed(handle,reader,IntPtr.Zero):fgs_dec_feed_clocked(handle,reader,IntPtr.Zero,clock);
            GC.KeepAlive(clock);
            GC.KeepAlive(reader);
            if(!stopping&&code!=0)throw new IOException("NVDEC packet worker: "+NativeError(),readerError);
        }
        catch(Exception e)
        {
            if(!stopping)
            {
                workerError=e;
                Console.Error.WriteLine(e);
                fgs_dec_fail(handle,e.Message);
            }
        }
    }
    public bool ReadInto(ID3D11RenderTargetView target,long expectedIndex)
    {
        if(expectedIndex!=Frames)throw new InvalidOperationException("GPU source frame order mismatch");
        if(Frames>=limit)return false;
        if(eof)return false;
        if(deferRelease&&heldCount==held.Length)throw new InvalidOperationException("GPU input lease window exhausted");
        long t;uint i;long pts;
        while(true)
        {
            t=Stopwatch.GetTimestamp();
            int result=fgs_dec_pop(handle,out i,out pts);
            WaitMs+=Ms(t);
            if(result==1){eof=true;return false;}
            Check(result);
            if(i>=Depth)throw new InvalidOperationException("Invalid GPU input slot");
            if(packetClock==null)break;
            RifePacketClock.Timing timing;
            try{timing=packetClock.Display(pts);}catch{Check(fgs_dec_release(handle,i));throw;}
            if(timing.Discard){Check(fgs_dec_release(handle,i));continue;}
            PresentationPts=timing.Pts;PresentationDuration=timing.Duration;break;
        }
        if(deferRelease)
        {
            held[heldCount++]=i;
            PeakHeld=Math.Max(PeakHeld,heldCount);
        }
        try
        {
            // Real display PTS retain source holes and never use decode order
            // as a substitute for timestamps.
            if(packetClock==null)cadence.Accept(pts,expectedIndex);

            var slot=slots[i]!;
            var ctx=gpu.Context;
            t=Stopwatch.GetTimestamp();
            using(gpu.UseContext())
            {
                ctx.IASetInputLayout(null);
                ctx.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
                ctx.VSSetShader(vs!);
                ctx.PSSetShader(ps!);
                ctx.PSSetShaderResource(0,slot.YView!);
                ctx.PSSetShaderResource(1,slot.UVView!);
                ctx.OMSetRenderTargets(target);
                ctx.RSSetViewport(0,0,width,height);
                ctx.Draw(3,0);
                ctx.PSUnsetShaderResources(0,2);
                ctx.OMSetRenderTargets(0,[],null!);
            }
            ConversionSubmitMs+=Ms(t);
            // CUDA worker must not remap a plane slot while D3D11 still reads it.
            // B1 preserves its standalone fence. B2 keeps this CUDA slot
            // leased until the source pair's explicit output fence, which
            // follows this conversion on the same immediate-context queue.
            if(!deferRelease){t=Stopwatch.GetTimestamp();gpu.WaitForGpu();ConversionFenceMs+=Ms(t);}
            Frames++;return true;
        }
        finally{if(!deferRelease)Check(fgs_dec_release(handle,i));}
    }
    // Only called by the main thread after a newly completed output fence.
    // Do not call on a failed render / fence.
    public void ReleaseAfterSharedFence()
    {
        if(!deferRelease)throw new InvalidOperationException("Unexpected shared fence release");
        for(int j=0;j<heldCount;j++){Check(fgs_dec_release(handle,held[j]));SharedFenceReleases++;}
        heldCount=0;
    }
    public void Complete()
    {
        if(completed)return;
        if(heldCount!=0)throw new InvalidOperationException("GPU source leases not drained");
        if((Frames>=limit||clipRequested)&&worker!=null&&!worker.IsCompleted)
        {
            // Cut after the requested CFR frame count, not at a compressed packet
            // boundary (could truncate B-frame/AV1 lookahead).
            IntentionalClipStop=true;
            stopping=true;fgs_dec_abort(handle);abortRemux();
        }
        worker?.GetAwaiter().GetResult();
        if(workerError!=null)throw new IOException("GPU input worker failed",workerError);
        fgs_dec_stats(handle,out Stats stats);
        if(stats.DisplayedFrames<(ulong)Frames)throw new InvalidOperationException("NVDEC source counter mismatch");
        if(packetClock!=null&&!clipRequested)packetClock.Complete();
        Result=stats;completed=true;
    }
    public void Dispose()
    {
        if(disposed)return;
        disposed=true;
        if(handle!=IntPtr.Zero)
        {
            if(worker!=null&&!worker.IsCompleted)
            {
                stopping=true;fgs_dec_abort(handle);abortRemux();
                worker.GetAwaiter().GetResult();
            }
            // Exceptional exit only: stop CUDA producer first, then wait for
            // all queued D3D11 reads before unregistering its plane textures.
            if(heldCount!=0){gpu.WaitForGpu();heldCount=0;}
            fgs_dec_destroy(handle);handle=IntPtr.Zero;
        }
        foreach(var slot in slots)slot?.Dispose();
        ps?.Dispose();ps=null;vs?.Dispose();vs=null;
    }
}
