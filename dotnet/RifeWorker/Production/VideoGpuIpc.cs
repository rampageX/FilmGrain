// Production GPU-filter endpoint: use the pinned RIFE model, analyzer,
// scene cut guard, pair masks and full-resolution synthesis, without decoder
// or encoder. FFmpeg owns the existing filter graph and the single encode.
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using InterpolatIt.Core.Gpu;
using InterpolatIt.Core.Inference;
using InterpolatIt.Core.Util;

internal static partial class VideoPrototype
{
    static void RunGpuIpc(string endpoint)
    {
        Stage("gpu-ipc-connect");
        using var ipc=new GpuIpcSession(endpoint);
        int w=ipc.Width,h=ipc.Height,iw=int.Parse(E("AFG_FLOW_W")),ih=int.Parse(E("AFG_FLOW_H"));
        bool high=ipc.Depth==10,cutGuard=E("AFG_CUT")=="1";
        string id=E("AFG_MODEL");
        if(E("AFG_BACKEND")!="TensorRT")throw new InvalidOperationException("RIFE GPU graph requires the pinned TensorRT model");
        var adapter=GpuDevice.List().SingleOrDefault(x=>x.IsNvidia&&x.Luid==ipc.Luid)??throw new InvalidOperationException("No D3D11 adapter matching FFmpeg CUDA LUID");
        using var gpu=GpuDevice.Create(adapter.Luid);ipc.Attach(gpu);
        Stage("gpu-ipc-create-inference");
        RequireTensorArchitecture(GpuDevice.LuidToInt64(gpu.Adapter.Luid));
        var model=ModelRegistry.Load(E("AFG_MODELS")).Find(id,"fp16");
        if(iw%model.Multiple!=0||ih%model.Multiple!=0)throw new InvalidOperationException("RIFE model geometry is not aligned");
        string cache=TensorCacheRoot();
        long init=Stopwatch.GetTimestamp();
        using var trt=TensorRtBackend.TryCreate(E("AFG_TRT"),cache,ipc.Luid,gpu.Adapter.Description,out string? reason)
            ??throw new InvalidOperationException("TensorRT unavailable: "+reason);
        using var session=CreateCachedTensorSession(trt,model,iw,ih,cache);
        Console.WriteLine($"Session ready: {F(Ms(init))} ms; actual backend: {session.BackendName}");
        using var analyzer=new FrameAnalyzer(gpu);using var synth=new Synthesizer(gpu);using var tensor=new NativeBuffer(3L*iw*ih*2);
        analyzer.Configure(iw,ih);synth.Configure(iw,ih);
        using var a=new Image(gpu,w,h,null,high);using var b=new Image(gpu,w,h,null,high);using var dest=new Image(gpu,w,h,null,high);
        Image old=a,newer=b;
        long k=0,generated=0,original=0,cuts=0,snapped=0,tail=0,cutCopies=0,lastDelta=0;
        var timer=Stopwatch.StartNew();
        void Analyze(Image x){analyzer.Analyze(x.View,w,h,w,h,tensor.Pointer);session.SubmitFrame(tensor.Pointer);}
        void Emit(Image x,long props){ipc.Emit(x.View,props);k++;}
        Stage("gpu-ipc-read-first");
        if(!ipc.Read(old.Target!,out long oldPts,out long oldDuration))throw new IOException("No GPU input");
        long origin=oldPts;
        var clock=new RifeGpuClock(oldPts,ipc.TbNum,ipc.TbDen,ipc.DstNum,ipc.DstDen,ipc.SrcNum,ipc.SrcDen);
        Analyze(old);analyzer.AcceptAndCheckCut();
        Stage("gpu-ipc-video-loop");
        while(ipc.Read(newer.Target!,out long newPts,out long newDuration))
        {
            if(newPts<=oldPts)throw new IOException("Non-increasing source GPU timestamp");
            long i=ipc.Inputs-2;
            Analyze(newer);bool cut=analyzer.AcceptAndCheckCut()&&cutGuard;if(cut)cuts++;
            var left=clock.At(oldPts);var right=clock.At(newPts);bool mask=false;
            while(clock.OutputAt(k)<right)
            {
                var pos=clock.OutputAt(k);
                double t=RifeGpuClock.Fraction(pos,left,right);
                if(pos==left){Emit(old,i);original++;}
                else if(cut){Emit(old,i);cutCopies++;}
                else if(t<model.MinTimestep||t>1-model.MinTimestep){if(t<0.5)Emit(old,i);else Emit(newer,i+1);snapped++;}
                else{
                    session.Run((float)t);
                    if(!mask){synth.BuildPairMask(old.View,newer.View,w,h);mask=true;}
                    synth.UploadField(session.Flow,session.MaskLogit);
                    synth.Render(old.View,newer.View,w,h,w,h,dest.Target!);
                    Emit(dest,i);generated++;
                }
            }
            lastDelta=checked(newPts-oldPts);oldPts=newPts;oldDuration=newDuration;(old,newer)=(newer,old);
            if(timer.Elapsed.TotalSeconds>=2){Console.WriteLine($"GPU IPC source {ipc.Inputs}, output {k}, AI {generated}, cuts {cuts}");Console.Out.Flush();timer.Restart();}
        }
        long end=clock.EndCount(oldPts,oldDuration,lastDelta);
        while(k<end){if(clock.OutputAt(k)==clock.At(oldPts))original++;else tail++;Emit(old,ipc.Inputs-1);}
        if(k!=end||k!=ipc.Outputs||k!=generated+original+snapped+tail+cutCopies)throw new IOException("GPU IPC frame count mismatch");
        File.WriteAllLines(Path.Combine(E("AFG_OUTPUT"),"Metrics.txt"),new[]{
            "output_mode=GpuIpc","backend="+session.BackendName,"model="+id,"source_frames="+ipc.Inputs,"output_frames="+k,"ai_frames="+generated,
            "original_frames="+original,"scene_cuts="+cuts,"near_endpoint_copies="+snapped,"cut_copies="+cutCopies,"tail_copies="+tail,
            "synthesis_texture="+(high?"R16G16B16A16_UNorm":"B8G8R8A8_UNorm"),"source_depth="+ipc.Depth,
            "adapter_luid="+ipc.Luid,"fullres_host_pixel_bytes=0","transport=D3D11 shared plane handles; GPU-only; explicit release",
            "source_clock_mode=pts","source_timebase="+ipc.TbNum+"/"+ipc.TbDen,"target_rate="+ipc.DstNum+"/"+ipc.DstDen,
            "source_first_pts="+origin,"source_last_pts="+oldPts,"source_last_duration="+oldDuration,"source_last_delta="+lastDelta,
            "source_end_policy="+(oldDuration>0?"frame-duration":lastDelta>0?"previous-display-interval":"nominal-single-frame"),
            "source_exact_expected_frames="+end
        });
        Stage("gpu-ipc-complete");ipc.Complete();
    }
}
