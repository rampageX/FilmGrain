// Bounded CPU-side input queue. Does not claim that FFmpeg decode is GPU resident.
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
internal sealed class FramePrefetch:IDisposable
{
    const int Depth=3;
    readonly BlockingCollection<byte[]> free=new(Depth),ready=new(Depth);
    readonly CancellationTokenSource cancel=new();
    readonly Task worker;
    readonly Action abortDecoder;
    Exception? error;
    public double WorkerReadMs {get;private set;}
    public double ConsumerWaitMs {get;private set;}
    public long InputBytes {get;private set;}
    public long PoolBytes {get;}
    public FramePrefetch(Stream stream,int size,Func<Stream,byte[],int> read,Action abort)
    {
        abortDecoder=abort;
        PoolBytes=(long)size*Depth;
        for(int i=0;i<Depth;i++)free.Add(new byte[size]);
        worker=Task.Run(()=>{
            try
            {
                while(true)
                {
                    var buf=free.Take(cancel.Token);
                    long t=Stopwatch.GetTimestamp();
                    int n=read(stream,buf);
                    WorkerReadMs+=Stopwatch.GetElapsedTime(t).TotalMilliseconds;
                    if(n==0)break;
                    InputBytes+=n;
                    ready.Add(buf,cancel.Token);
                }
            }
            catch(OperationCanceledException) when(cancel.IsCancellationRequested){}
            catch(Exception e){error=e;}
            finally{ready.CompleteAdding();}
        });
    }
    public byte[]? Next()
    {
        long t=Stopwatch.GetTimestamp();
        bool exists=ready.TryTake(out var buf,Timeout.Infinite);
        ConsumerWaitMs+=Stopwatch.GetElapsedTime(t).TotalMilliseconds;
        if(exists)return buf!;
        worker.GetAwaiter().GetResult();
        if(error!=null)throw new IOException("Decoder prefetch failed.",error);
        return null;
    }
    public void Return(byte[] buf)=>free.Add(buf,cancel.Token);
    public void Dispose()
    {
        cancel.Cancel();
        if(!worker.IsCompleted)abortDecoder(); // unblock a pipe read on early GPU failure
        worker.GetAwaiter().GetResult();
        ready.Dispose();free.Dispose();cancel.Dispose();
    }
}
