using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace FilmGrainStudioPreview {
    // No UI handles or callbacks are held by the sampler. Latest-only mailbox.
    internal sealed class GpuEngineSample {
        internal readonly string Key, Name;
        internal readonly double Percent;
        internal GpuEngineSample(string key,string name,double percent){Key=key;Name=name;Percent=percent;}
    }
    internal sealed class ResourceSample {
        internal double Cpu=-1, Gpu=-1, MemoryUsed=-1, MemoryTotal=-1, VramUsed=-1, VramTotal=-1;
        internal string GpuName="Unavailable", Error="", Bus="";
        internal long Milliseconds;
        internal double NvmlGpu=-1;
        internal string GpuSource="Unavailable", BusiestEngine="", Luid="";
        internal int EngineInstances;
        internal GpuEngineSample[] Engines=new GpuEngineSample[0];
    }
    // Windows engine counters are per process. Sum processes on the SAME physical
    // engine first, then take the busiest engine; never sum independent engines.
    internal sealed class WindowsGpuEngines : IDisposable {
        IntPtr query,counter;
        bool primed;
        DateTime retryAfter;
        internal bool Priming;
        internal string Error="",Engine="";
        internal int MatchedInstances;
        internal GpuEngineSample[] Engines=new GpuEngineSample[0];
        readonly SortedDictionary<string,string> knownEngines=new SortedDictionary<string,string>();
        string knownLuid="";
        [StructLayout(LayoutKind.Sequential)] struct Value {internal uint Status;internal double Number;}
        [StructLayout(LayoutKind.Sequential)] struct Item {internal IntPtr Name;internal Value Data;}
        [DllImport("pdh.dll",CharSet=CharSet.Unicode)] static extern uint PdhOpenQueryW(string source,UIntPtr data,out IntPtr query);
        [DllImport("pdh.dll",CharSet=CharSet.Unicode)] static extern uint PdhAddEnglishCounterW(IntPtr query,string path,UIntPtr data,out IntPtr counter);
        [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll",CharSet=CharSet.Unicode)] static extern uint PdhGetFormattedCounterArrayW(IntPtr counter,uint format,ref uint size,out uint count,IntPtr buffer);
        [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr query);
        internal sealed class Reading {
            internal string Name;internal double Number;internal uint Status;
            internal Reading(string name,double number,uint status){Name=name;Number=number;Status=status;}
        }
        static readonly System.Text.RegularExpressions.Regex Instance=new System.Text.RegularExpressions.Regex(
            @"(?:^|_)luid_0x([0-9a-f]+)_0x([0-9a-f]+)_phys_(\d+)_eng_(\d+)_engtype_(.+?)(?:#\d+)?$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        internal static double Aggregate(IEnumerable<Reading> readings,string luid,uint nodeMask,out string engine,out int matched) {
            GpuEngineSample[] engines;
            return Aggregate(readings,luid,nodeMask,out engine,out matched,out engines);
        }
        internal static double Aggregate(IEnumerable<Reading> readings,string luid,uint nodeMask,out string engine,out int matched,out GpuEngineSample[] engines) {
            var totals=new SortedDictionary<string,double>();
            var names=new SortedDictionary<string,string>(); matched=0;engine="";
            foreach(var reading in readings){
                var m=Instance.Match(reading.Name??"");if(!m.Success)continue;
                uint high,low;int node,physicalEngine;
                if(!uint.TryParse(m.Groups[1].Value,System.Globalization.NumberStyles.HexNumber,System.Globalization.CultureInfo.InvariantCulture,out high)
                    ||!uint.TryParse(m.Groups[2].Value,System.Globalization.NumberStyles.HexNumber,System.Globalization.CultureInfo.InvariantCulture,out low)
                    ||!int.TryParse(m.Groups[3].Value,out node)||node<0||node>=32||(nodeMask&(1u<<node))==0
                    ||!int.TryParse(m.Groups[4].Value,out physicalEngine)||physicalEngine<0)continue;
                string id=high.ToString("x8")+"_"+low.ToString("x8");if(!string.Equals(id,luid,StringComparison.OrdinalIgnoreCase))continue;
                string key=node.ToString("D2")+":"+physicalEngine.ToString("D10");
                names[key]=m.Groups[5].Value;
                if(reading.Status>1||reading.Number<0||double.IsNaN(reading.Number)||double.IsInfinity(reading.Number))continue;
                double prior;totals.TryGetValue(key,out prior);totals[key]=prior+reading.Number;matched++;
            }
            double maximum=-1;var result=new List<GpuEngineSample>();
            foreach(var pair in names){
                double total; bool valid=totals.TryGetValue(pair.Key,out total);
                result.Add(new GpuEngineSample(pair.Key,pair.Value,valid?Math.Min(100,total):-1));
                if(valid&&total>maximum){maximum=total;engine=pair.Value+" (node "+int.Parse(pair.Key.Split(':')[0])+", engine "+int.Parse(pair.Key.Split(':')[1])+")";}
            }
            engines=result.ToArray();
            return maximum<0?-1:Math.Min(100,maximum);
        }
        // Preserve discovered identities when a process disappears; a missing
        // counter is unavailable, not evidence that the engine is idle.
        private void UpdateEngineSnapshot(GpuEngineSample[] current){
            var values=new Dictionary<string,double>();
            foreach(var item in current){knownEngines[item.Key]=item.Name;values[item.Key]=item.Percent;}
            var result=new List<GpuEngineSample>();
            foreach(var item in knownEngines){
                double value;result.Add(new GpuEngineSample(item.Key,item.Value,values.TryGetValue(item.Key,out value)?value:-1));
            }
            Engines=result.ToArray();
        }
        internal double Sample(string luid,uint nodeMask){
            Priming=false;Engine="";MatchedInstances=0;Error="";
            if(!string.Equals(knownLuid,luid,StringComparison.OrdinalIgnoreCase)){knownEngines.Clear();knownLuid=luid;}
            UpdateEngineSnapshot(new GpuEngineSample[0]);
            if(string.IsNullOrEmpty(luid)||nodeMask==0){Error="CUDA/WDDM LUID mapping unavailable";return -1;}
            try {
                if(query==IntPtr.Zero){
                    if(DateTime.UtcNow<retryAfter){Error="PDH retry pending";return -1;}
                    uint rc=PdhOpenQueryW(null,UIntPtr.Zero,out query);if(rc!=0)throw new InvalidOperationException("PdhOpenQuery=0x"+rc.ToString("x"));
                    rc=PdhAddEnglishCounterW(query,@"\GPU Engine(*)\Utilization Percentage",UIntPtr.Zero,out counter);
                    if(rc!=0)throw new InvalidOperationException("PdhAddEnglishCounter=0x"+rc.ToString("x"));
                }
                uint status=PdhCollectQueryData(query);if(status!=0)throw new InvalidOperationException("PdhCollect=0x"+status.ToString("x"));
                if(!primed){primed=true;Priming=true;return -1;}
                for(int attempt=0;attempt<3;attempt++){
                    uint size=0,count;status=PdhGetFormattedCounterArrayW(counter,0x200|0x8000,ref size,out count,IntPtr.Zero);
                    if(status!=0x800007d2||size==0||size>32*1024*1024)throw new InvalidOperationException("PdhArray size=0x"+status.ToString("x")+", bytes="+size);
                    IntPtr buffer=Marshal.AllocHGlobal((int)size);
                    try {
                        uint capacity=size;status=PdhGetFormattedCounterArrayW(counter,0x200|0x8000,ref size,out count,buffer);
                        if(status==0x800007d2)continue;
                        if(status!=0)throw new InvalidOperationException("PdhArray=0x"+status.ToString("x"));
                        int stride=Marshal.SizeOf(typeof(Item));if((ulong)count*(uint)stride>capacity)throw new InvalidOperationException("Invalid PDH item count");
                        var readings=new System.Collections.Generic.List<Reading>();
                        for(int i=0;i<count;i++){
                            Item item=(Item)Marshal.PtrToStructure(IntPtr.Add(buffer,i*stride),typeof(Item));
                            readings.Add(new Reading(Marshal.PtrToStringUni(item.Name),item.Data.Number,item.Data.Status));
                        }
                        GpuEngineSample[] current;
                        double result=Aggregate(readings,luid,nodeMask,out Engine,out MatchedInstances,out current);
                        UpdateEngineSnapshot(current);
                        if(result<0)Error="No valid GPU Engine instances for LUID "+luid;
                        return result;
                    }finally{Marshal.FreeHGlobal(buffer);}
                }
                throw new InvalidOperationException("PDH instances changed repeatedly");
            }catch(Exception ex){Error=ex.GetType().Name+": "+ex.Message;Dispose();retryAfter=DateTime.UtcNow.AddSeconds(30);return -1;}
        }
        internal string ReleaseStatus="not opened";
        public void Dispose(){if(query!=IntPtr.Zero){try{ReleaseStatus="GPU PdhCloseQuery="+PdhCloseQuery(query);}catch(Exception ex){ReleaseStatus=ex.Message;}query=counter=IntPtr.Zero;}primed=false;}
    }
    internal sealed class ResourceSampler : IDisposable {
        readonly object gate=new object();
        readonly WindowsGpuEngines windowsGpu=new WindowsGpuEngines();
        string luid="",luidError="";uint nodeMask;
        System.Threading.Timer timer;
        volatile bool stopped;
        internal volatile bool Slow;
        internal ResourceSample Latest;
        bool nvml, initialized;
        DateTime retryAfter=DateTime.MinValue;
        IntPtr device, module, cpuQuery, cpuCounter;
        bool cpuQueryTried, cpuQueryPrimed;
        DateTime cpuRetryAfter=DateTime.MinValue;
        ulong previousIdle, previousKernel, previousUser;
        internal volatile string ReleaseStatus="pending";
        [StructLayout(LayoutKind.Sequential)] struct Times { internal uint Low,High; internal ulong Value {get{return ((ulong)High<<32)|Low;}} }
        [StructLayout(LayoutKind.Sequential)] struct Memory { internal uint Length,Load; internal ulong Total,Available,PageTotal,PageAvailable,VirtualTotal,VirtualAvailable,Extended; }
        [StructLayout(LayoutKind.Sequential)] struct Util {internal uint Gpu,Memory;}
        [StructLayout(LayoutKind.Sequential)] struct VideoMemory {internal ulong Total,Free,Used;}
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out Times idle,out Times kernel,out Times user);
        [DllImport("kernel32.dll")] static extern uint GetActiveProcessorCount(ushort group);
        [DllImport("kernel32.dll",SetLastError=true)] static extern bool GlobalMemoryStatusEx(ref Memory memory);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr LoadLibraryW(string path);
        [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr module);
        [DllImport("nvcuda.dll",CallingConvention=CallingConvention.Winapi)] static extern int cuInit(uint flags);
        [DllImport("nvcuda.dll",CallingConvention=CallingConvention.Winapi)] static extern int cuDeviceGet(out int device,int ordinal);
        [DllImport("nvcuda.dll",CallingConvention=CallingConvention.Winapi)] static extern int cuDeviceGetPCIBusId(StringBuilder id,int length,int device);
        [DllImport("nvcuda.dll",CallingConvention=CallingConvention.Winapi)] static extern int cuDeviceGetLuid([Out] byte[] luid,out uint mask,int device);
        [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl)] static extern int nvmlInit_v2();
        [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl)] static extern int nvmlShutdown();
        [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl)] static extern int nvmlDeviceGetHandleByPciBusId_v2(string id,out IntPtr device);
        [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl)] static extern int nvmlDeviceGetName(IntPtr device,StringBuilder name,uint length);
        [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl)] static extern int nvmlDeviceGetUtilizationRates(IntPtr device,out Util value);
        [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl)] static extern int nvmlDeviceGetMemoryInfo(IntPtr device,out VideoMemory value);
        [StructLayout(LayoutKind.Sequential)] struct CounterValue { internal uint Status; internal double Value; }
        [DllImport("pdh.dll",CharSet=CharSet.Unicode)] static extern uint PdhOpenQueryW(string source,UIntPtr data,out IntPtr query);
        [DllImport("pdh.dll",CharSet=CharSet.Unicode)] static extern uint PdhAddEnglishCounterW(IntPtr query,string path,UIntPtr data,out IntPtr counter);
        [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")] static extern uint PdhGetFormattedCounterValue(IntPtr counter,uint format,out uint type,out CounterValue value);
        [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr query);
        double GroupCpu() {
            if(cpuQueryTried && cpuCounter==IntPtr.Zero && DateTime.UtcNow>=cpuRetryAfter)cpuQueryTried=false;
            if(!cpuQueryTried){
                cpuQueryTried=true;cpuRetryAfter=DateTime.UtcNow.AddSeconds(30);
                if(PdhOpenQueryW(null,UIntPtr.Zero,out cpuQuery)!=0)return -1;
                if(PdhAddEnglishCounterW(cpuQuery,@"\Processor Information(_Total)\% Processor Utility",UIntPtr.Zero,out cpuCounter)!=0){
                    PdhCloseQuery(cpuQuery);cpuQuery=IntPtr.Zero;cpuCounter=IntPtr.Zero;return -1;
                }
            }
            if(cpuCounter==IntPtr.Zero||PdhCollectQueryData(cpuQuery)!=0)return -1;
            if(!cpuQueryPrimed){cpuQueryPrimed=true;return -1;}
            uint type;CounterValue value;
            if(PdhGetFormattedCounterValue(cpuCounter,0x200,out type,out value)!=0 || value.Status>1 || double.IsNaN(value.Value) || double.IsInfinity(value.Value))return -1;
            return Math.Max(0,Math.Min(100,value.Value));
        }
        string gpuName="Unavailable",bus="",initError="";
        internal ResourceSampler(){timer=new System.Threading.Timer(Tick,null,1000,Timeout.Infinite);}
        void InitializeGpu() {
            initialized=true;initError="";retryAfter=DateTime.UtcNow.AddSeconds(30);
            try {
                int cuda; var pci=new StringBuilder(80);
                if(cuInit(0)!=0||cuDeviceGet(out cuda,0)!=0||cuDeviceGetPCIBusId(pci,pci.Capacity,cuda)!=0) throw new InvalidOperationException("CUDA ordinal 0 PCI mapping unavailable");
                bus=pci.ToString();luid="";nodeMask=0;luidError="";
                try {
                    byte[] bytes=new byte[8];int code=cuDeviceGetLuid(bytes,out nodeMask,cuda);
                    if(code==0 && nodeMask!=0)luid=BitConverter.ToUInt32(bytes,4).ToString("x8")+"_"+BitConverter.ToUInt32(bytes,0).ToString("x8");
                    else luidError="cuDeviceGetLuid="+code;
                }catch(Exception ex){luidError=ex.Message;}
                // Load only a known driver path, never the working directory.
                string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"nvml.dll");
                if(!File.Exists(path)) path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"NVIDIA Corporation\NVSMI\nvml.dll");
                if(!File.Exists(path)||(module=LoadLibraryW(path))==IntPtr.Zero) throw new InvalidOperationException("NVML driver library unavailable");
                int rc=nvmlInit_v2(); if(rc!=0) throw new InvalidOperationException("nvmlInit_v2="+rc);
                nvml=true;
                rc=nvmlDeviceGetHandleByPciBusId_v2(bus,out device); if(rc!=0) throw new InvalidOperationException("NVML PCI lookup="+rc);
                var name=new StringBuilder(128);rc=nvmlDeviceGetName(device,name,128);if(rc==0)gpuName=name.ToString();
            } catch(Exception ex){device=IntPtr.Zero;initError=ex.GetType().Name+": "+ex.Message;}
        }
        void Tick(object ignored) {
            if(!Monitor.TryEnter(gate))return;
            try {
                if(stopped)return;
                var watch=Stopwatch.StartNew();var s=new ResourceSample();
                try {
                    // Utility matches modern Task Manager; do not divide _Total by core count.
                    s.Cpu=GroupCpu();
                    // Keep the time-based fallback warm so a failed utility sample can recover immediately.
                    Times idle,kernel,user;
                    if(GetActiveProcessorCount(0xffff)<=64 && GetSystemTimes(out idle,out kernel,out user)) {
                        ulong k=kernel.Value,u=user.Value,i=idle.Value;
                        if(s.Cpu<0 && previousKernel>0 && k>=previousKernel && u>=previousUser && i>=previousIdle) {
                            ulong total=(k-previousKernel)+(u-previousUser), inactive=i-previousIdle;
                            if(total>0 && inactive<=total)s.Cpu=100.0*(total-inactive)/total;
                        }
                        previousIdle=i;previousKernel=k;previousUser=u;
                    }
                    if(s.Cpu<0)s.Error+="CPU counter unavailable/priming; ";
                }catch(Exception ex){s.Error+="CPU: "+ex.Message+"; ";}
                try {
                    Memory m=new Memory();m.Length=(uint)Marshal.SizeOf(typeof(Memory));
                    if(GlobalMemoryStatusEx(ref m)){s.MemoryTotal=m.Total;s.MemoryUsed=m.Total-m.Available;}else s.Error+="GlobalMemoryStatusEx failed; ";
                }catch(Exception ex){s.Error+="RAM: "+ex.Message+"; ";}
                try {
                    if(initialized && device==IntPtr.Zero && DateTime.UtcNow>=retryAfter){ReleaseGpu();initialized=false;}
                    if(!initialized)InitializeGpu();s.GpuName=gpuName;s.Bus=bus;s.Error+=initError;
                    if(device!=IntPtr.Zero){
                        Util util;int rc=nvmlDeviceGetUtilizationRates(device,out util);
                        if(rc==0 && util.Gpu<=100)s.NvmlGpu=util.Gpu;else {s.Error+=" GPU util="+rc;}
                        VideoMemory v;rc=nvmlDeviceGetMemoryInfo(device,out v);
                        if(rc==0 && v.Total>0 && v.Used<=v.Total){s.VramTotal=v.Total;s.VramUsed=v.Used;}else s.Error+=" VRAM="+rc;
                        if(rc==15){device=IntPtr.Zero;retryAfter=DateTime.UtcNow.AddSeconds(30);}
                    }
                }catch(Exception ex){s.Error+=ex.ToString();}
                try {
                    s.Luid=luid;s.Gpu=windowsGpu.Sample(luid,nodeMask);s.BusiestEngine=windowsGpu.Engine;s.EngineInstances=windowsGpu.MatchedInstances;s.Engines=windowsGpu.Engines;
                    if(s.Gpu>=0)s.GpuSource="Windows busiest engine";
                    else if(windowsGpu.Priming)s.GpuSource="Windows priming";
                    else if(s.NvmlGpu>=0){s.Gpu=s.NvmlGpu;s.GpuSource="NVML fallback";}
                    s.Error+=(string.IsNullOrEmpty(luidError)?"":"; "+luidError)+(string.IsNullOrEmpty(windowsGpu.Error)?"":"; "+windowsGpu.Error);
                }catch(Exception ex){s.Error+="; Windows GPU: "+ex.Message;if(s.NvmlGpu>=0){s.Gpu=s.NvmlGpu;s.GpuSource="NVML fallback";}}
                s.Milliseconds=watch.ElapsedMilliseconds;Interlocked.Exchange(ref Latest,s);
            }finally {
                if(!stopped)try{timer.Change(Slow?5000:1000,Timeout.Infinite);}catch(ObjectDisposedException){}
                Monitor.Exit(gate);
            }
        }
        string ReleaseGpu(){
            string status;
            try{status=nvml?"nvmlShutdown="+nvmlShutdown():"no NVML session";}catch(Exception ex){status=ex.Message;}
            device=IntPtr.Zero;nvml=false;
            if(module!=IntPtr.Zero){status+="; FreeLibrary="+FreeLibrary(module);module=IntPtr.Zero;}
            return status;
        }
        public void Dispose(){
            stopped=true;timer.Dispose();ReleaseStatus="pending";
            ThreadPool.QueueUserWorkItem(delegate {lock(gate){
                windowsGpu.Dispose();string status=ReleaseGpu()+"; "+windowsGpu.ReleaseStatus;
                if(cpuQuery!=IntPtr.Zero){try{status+="; PdhCloseQuery="+PdhCloseQuery(cpuQuery);}catch(Exception ex){status+="; PDH release: "+ex.Message;}cpuQuery=IntPtr.Zero;}
                ReleaseStatus=status;
            }});
        }
    }

    internal sealed class ResourceBarTransition
    {
        internal const int DurationMs = 360;
        private double startValue = -1, target = -1;
        private long startMs;

        internal void SetTarget(double value, long now)
        {
            if (value == target) return;
            double current = ValueAt(now);
            startValue = current < 0 || value < 0 ? value : current;
            target = value;
            startMs = now;
        }

        internal bool IsMoving(long now) { return startValue != target && now - startMs < DurationMs; }

        internal double ValueAt(long now)
        {
            if (!IsMoving(now)) return target;
            double remaining = 1 - Math.Max(0, now - startMs) / (double)DurationMs;
            return target + (startValue - target) * remaining * remaining * remaining;
        }
    }

    internal sealed class ResourceMonitorPanel : Control,IThemeSurface {
        readonly ToolTip tip=new ThemeToolTip();
        readonly string memoryLabel, videoLabel;
        readonly System.Windows.Forms.Timer pulse=new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer animation = new System.Windows.Forms.Timer { Interval = 16 };
        readonly Stopwatch animationClock = Stopwatch.StartNew();
        readonly ResourceBarTransition cpuBar = new ResourceBarTransition(), gpuBar = new ResourceBarTransition();
        ResourceSampler sampler;ResourceSample sample;Form owner;
        readonly Rectangle[] titleHitRegions=new Rectangle[4];
        int activeTitle=-1;
        public bool DarkTheme {get;set;}
        internal ResourceMonitorPanel(string memoryLabel,string videoLabel){
            this.memoryLabel=memoryLabel;this.videoLabel=videoLabel;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            Dock=DockStyle.Fill;Margin=new Padding(8,0,8,0);
            UpdateMonitorHeight(0);
            animation.Tick += delegate
            {
                long now = animationClock.ElapsedMilliseconds;
                if (!Visible || owner==null || owner.WindowState == FormWindowState.Minimized || (!cpuBar.IsMoving(now) && !gpuBar.IsMoving(now))) animation.Stop();
                Invalidate();
            };
            pulse.Interval=250;pulse.Tick+=delegate{
                if(sampler==null)return;sampler.Slow=owner!=null&&owner.WindowState==FormWindowState.Minimized;
                var latest=Interlocked.Exchange(ref sampler.Latest,null);if(latest==null)return;
                long now = animationClock.ElapsedMilliseconds;
                cpuBar.SetTarget(latest.Cpu,now);
                gpuBar.SetTarget(latest.Gpu,now);
                if (Visible && !sampler.Slow && (cpuBar.IsMoving(now) || gpuBar.IsMoving(now))) animation.Start();
                sample=latest;
                UpdateMonitorHeight(latest.Engines.Length);
                if(Visible)Invalidate();
            };
        }
        private string HintForTitle(int index)
        {
            bool zh=memoryLabel=="内存";
            var reading=sample??new ResourceSample();
            switch(index) {
                case 0: return zh?
                    "CPU：系统总占用，优先采用任务管理器 Utility 口径。约每秒采样，最小化后约 5 秒。":
                    "CPU: system-wide utilization (Task Manager Utility preferred). ~1s sampling; ~5s minimized.";
                case 1:
                    string device="GPU: "+reading.GpuName+" | CUDA 0 | PCI "+reading.Bus+" | LUID "+reading.Luid;
                    string source=zh?"\n来源：":"\nSource: ";
                    string engine=zh?"；最忙引擎：":"; busiest engine: ";
                    string explanation=zh?
                        "\nWindows：按物理引擎合计进程用量，取最忙引擎；GPU* 为 NVML 回退值，类似 nvidia-smi。":
                        "\nWindows: per-engine total, taking the busiest engine; GPU* means NVML fallback (like nvidia-smi).";
                    return device+source+reading.GpuSource+engine+reading.BusiestEngine+explanation+
                        (string.IsNullOrEmpty(reading.Error)?"":"\n"+reading.Error);
                case 2: return zh?
                    "内存：系统物理内存已用 / 总量，不是 FGS 单独占用。":
                    "RAM: physical memory used / total, not FGS process usage.";
                case 3: return zh?
                    "显存：NVML 专用显存已用 / 总量，不含共享内存；WDDM 保留量可能造成偏差。":
                    "VRAM: NVML dedicated video memory used / total; excludes shared RAM. WDDM reservations may differ.";
                default: return "";
            }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int hit=-1;
            for(int i=0;i<titleHitRegions.Length;i++)if(titleHitRegions[i].Contains(e.Location)){hit=i;break;}
            if(hit==activeTitle)return;
            tip.Hide(this);
            activeTitle=hit;
            if(hit>=0)tip.Show(HintForTitle(hit),this,e.X+12,e.Y+14,8000);
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            tip.Hide(this);activeTitle=-1;
            base.OnMouseLeave(e);
        }
        private void UpdateMonitorHeight(int engineCount){
            // Keep every engine reachable in the enclosing themed scroll panel.
            int wanted=(int)Math.Ceiling((5+Math.Max(1,engineCount))*28.0*DeviceDpi/96.0);
            if(Height!=wanted)Height=wanted;
        }
        protected override void OnHandleCreated(EventArgs e){
            base.OnHandleCreated(e);
            if(owner==null){owner=FindForm();if(owner!=null){owner.Shown+=Start;if(owner.Visible)Start(owner,EventArgs.Empty);}}
            UpdateMonitorHeight(sample==null?0:sample.Engines.Length);
        }
        void Start(object sender,EventArgs e){if(sampler==null){sampler=new ResourceSampler();pulse.Start();}}
        protected override void OnDpiChangedAfterParent(EventArgs e){base.OnDpiChangedAfterParent(e);UpdateMonitorHeight(sample==null?0:sample.Engines.Length);}
        protected override void Dispose(bool disposing){if(disposing){if(owner!=null)owner.Shown-=Start;pulse.Stop();pulse.Dispose();animation.Stop();animation.Dispose();if(sampler!=null)sampler.Dispose();tip.Dispose();}base.Dispose(disposing);}
        protected override void OnPaint(PaintEventArgs e){
            long now = animationClock.ElapsedMilliseconds;
            ResourceMonitorPainter.Draw(e.Graphics,ClientRectangle,Font,DarkTheme,BackColor,DarkTheme?UiTheme.TextColor:ForeColor,sample,memoryLabel,videoLabel,cpuBar.ValueAt(now),gpuBar.ValueAt(now),titleHitRegions);
        }
    }
    internal static class ResourceMonitorPainter {
        internal static void Draw(Graphics graphics,Rectangle bounds,Font font,bool dark,Color background,Color foreground,ResourceSample sample,string memoryLabel,string videoLabel,double cpuFill,double gpuFill,Rectangle[] titleHitRegions=null){
            graphics.Clear(background);float scale=graphics.DpiX/96f;
            int row=Math.Max(1,(int)Math.Round(28*scale));
            var s=sample??new ResourceSample();
            var labels=new List<string>{"CPU",s.GpuSource=="NVML fallback"?"GPU*":"GPU",memoryLabel,videoLabel};
            var values=new List<double>{cpuFill,gpuFill,s.MemoryTotal>0?100*s.MemoryUsed/s.MemoryTotal:-1,s.VramTotal>0?100*s.VramUsed/s.VramTotal:-1};
            var texts=new List<string>{s.Cpu<0?"—":s.Cpu.ToString("0")+"%",s.Gpu<0?"—":s.Gpu.ToString("0")+"%",Capacity(s.MemoryUsed,s.MemoryTotal),Capacity(s.VramUsed,s.VramTotal)};
            var duplicates=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            foreach(var item in s.Engines){int count;duplicates.TryGetValue(item.Name,out count);duplicates[item.Name]=count+1;}
            foreach(var item in s.Engines){
                string name=item.Name.Replace("VideoDecode","Video Decode").Replace("VideoEncode","Video Encode");
                if(duplicates[item.Name]>1)name+=" ("+int.Parse(item.Key.Split(':')[0])+":"+int.Parse(item.Key.Split(':')[1])+")";
                labels.Add(name);values.Add(item.Percent);texts.Add(item.Percent<0?"—":item.Percent.ToString("0")+"%");
            }
            var previousHint=graphics.TextRenderingHint;graphics.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using(var labelFormat=new StringFormat(StringFormat.GenericTypographic))
            using(var numberFormat=new StringFormat(StringFormat.GenericTypographic))
            using(var ink=new SolidBrush(foreground))
            using(var track=new SolidBrush(dark?Color.FromArgb(49,53,56):Color.FromArgb(226,234,230)))
            using(var fill=new SolidBrush(dark?Color.FromArgb(37,116,91):Color.FromArgb(163,212,190))) {
                labelFormat.LineAlignment=numberFormat.LineAlignment=StringAlignment.Center;
                labelFormat.FormatFlags=numberFormat.FormatFlags=StringFormatFlags.NoWrap;
                labelFormat.Trimming=StringTrimming.EllipsisCharacter;
                numberFormat.Alignment=StringAlignment.Center;numberFormat.Trimming=StringTrimming.EllipsisCharacter;
                int left=Math.Min(bounds.Width/2,(int)Math.Round(145*scale)),gap=Math.Max(2,(int)Math.Round(3*scale));
                int height=Math.Min(row-gap,(int)Math.Ceiling(font.GetHeight(graphics)+4*scale));
                if(height<1)return;
                for(int i=0;i<labels.Count;i++){
                    int y=bounds.Top+(i+(i>=4?1:0))*row+(row-height)/2;int width=Math.Max(0,bounds.Width-left);
                    if(titleHitRegions!=null && i<4 && titleHitRegions.Length>=4)
                        titleHitRegions[i]=new Rectangle(bounds.Left,y,Math.Max(0,left-gap),height);
                    Rectangle bar=new Rectangle(bounds.Left+left,y,width,height);
                    graphics.FillRectangle(track,bar);
                    if(values[i]>=0)graphics.FillRectangle(fill,bar.X,bar.Y,(int)Math.Round(width*Math.Min(100,Math.Max(0,values[i]))/100),bar.Height);
                    graphics.DrawString(labels[i],font,ink,new RectangleF(bounds.Left,y,left-gap,height),labelFormat);
                    int inset=Math.Max(3,(int)Math.Round(5*scale));
                    graphics.DrawString(texts[i],font,ink,new RectangleF(bar.X+inset,bar.Y,Math.Max(0,bar.Width-inset*2),bar.Height),numberFormat);
                }
                labelFormat.Trimming=StringTrimming.EllipsisCharacter;
                string engineTitle=(memoryLabel=="内存"?"GPU 引擎":"GPU engines")+" ("+s.Engines.Length+")";
                if(s.Engines.Length==0)engineTitle+=memoryLabel=="内存"?" · 等待计数器":" · waiting for counters";
                graphics.DrawString(engineTitle,font,ink,new RectangleF(bounds.Left,4*row,bounds.Width,row),labelFormat);
            }
            graphics.TextRenderingHint=previousHint;
        }
        static string Capacity(double used,double total){if(used<0||total<=0)return "—";double unit=total>=1073741824?1073741824:1048576;return (used/unit).ToString("0.0")+" / "+(total/unit).ToString("0.0")+(unit>1048576?" GB":" MB");}
    }

}
