using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace FilmGrainStudioPreview
{
    // Vulkan indices are unrelated to NVENC/CUDA indices on hybrid-GPU systems.
    // Reuse the existing GPU identity; choosing a device never launches a probe.
    internal static class VulkanDevicePolicy
    {
        private static volatile string selectedName = "NVIDIA";
        internal static string DeviceName { get { return selectedName; } }
        internal static void Select(string gpuName)
        {
            string name = (gpuName ?? "").Trim();
            // An unknown identity must never restore the old implicit adapter-zero fallback.
            if (name.Length == 0 || name == "NVIDIA GPU") name = "NVIDIA";
            if (name.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) < 0)
                throw new InvalidOperationException("Selected NVIDIA GPU identity is invalid: " + name);
            if (name.IndexOfAny(new char[] { '\r', '\n', '"', ',', ':', '@', '=' }) >= 0)
                throw new InvalidOperationException("Invalid Vulkan adapter name.");
            selectedName = name;
        }
        internal static string Spec(string alias) { return "vulkan=" + alias + ":" + DeviceName; }
    }

    internal sealed class HardwareCapabilityRequest
    {
        public string AppRoot { get; set; }
        public string FfmpegPath { get; set; }
        public string Grav1synthPath { get; set; }
        public string FrucFfmpegPath { get; set; }
        public string SpecialFfmpegPath { get; set; }
        public string FrucPerf { get; set; }
        public string FrucGrid { get; set; }
        public bool ForceDetection { get; set; }
        public string NvidiaSmiPath { get; set; }
        public string NvencQueryPath { get; set; }
    }

    internal sealed class HardwareCapabilitySnapshot
    {
        internal HardwareCapabilitySnapshot Clone() { return (HardwareCapabilitySnapshot)MemberwiseClone(); }
        public bool SvtHdrReady { get; set; }
        public bool SvtHdrAvailable { get; set; }
        public string SvtHdrFlavor { get; set; }
        public bool SvtAutoGrainAvailable { get; set; }
        public string SvtHdrReason { get; set; }
        public string SvtHdrStamp { get; set; }
        public bool FrucReady { get; set; }
        public bool FrucAvailable { get; set; }
        public string FrucFailureKind { get; set; }
        public string FrucReason { get; set; }
        public string FrucFfmpegPath { get; set; }
        public string FrucPerf { get; set; }
        public string FrucGrid { get; set; }
        public string FrucVersion { get; set; }
        public string FrucEvidence { get; set; }
        public string Diagnostics { get; set; }
        public bool Ready { get; set; }
        public string Error { get; set; }
        public string CacheState { get; set; }
        public string FfmpegVersion { get; set; }
        public string GpuName { get; set; }
        public string DriverVersion { get; set; }
        public bool Av1Available { get; set; }
        public bool Av1UhqAvailable { get; set; }
        public bool Av1BFrames { get; set; }
        public bool Av1BReference { get; set; }
        public bool Av1SpatialAq { get; set; }
        public bool Av1TemporalAq { get; set; }
        public bool Av1Lookahead { get; set; }
        public bool Av1AdaptiveB { get; set; }
        public bool Av1SceneCut { get; set; }
        public bool Av1MultipassQres { get; set; }
        public bool Av1MultipassFullres { get; set; }
        public int Av1SplitEncodeMaxEngines { get; set; }
        public bool Grav1synthSfeCompatible { get; set; }
        public string Grav1synthVersion { get; set; }
        public int CapabilitiesRevision { get; set; }
        public int HevcSplitEncodeMaxEngines { get; set; }
        public bool H264Available { get; set; }
        public bool H264BFrames { get; set; }
        public bool H264BReference { get; set; }
        public bool H264SpatialAq { get; set; }
        public bool H264TemporalAq { get; set; }
        public bool H264Lookahead { get; set; }
        public bool H264AdaptiveB { get; set; }
        public bool H264SceneCut { get; set; }
        public bool H264MultipassQres { get; set; }
        public bool H264MultipassFullres { get; set; }
        public bool HevcAvailable { get; set; }
        public bool VulkanP010CudaHevcAvailable { get; set; }
        public bool HevcBFrames { get; set; }
        public bool HevcBReference { get; set; }
        public bool HevcSpatialAq { get; set; }
        public bool HevcTemporalAq { get; set; }
        public bool HevcLookahead { get; set; }
        public bool HevcAdaptiveB { get; set; }
        public bool HevcSceneCut { get; set; }
        public bool HevcMultipassQres { get; set; }
        public bool HevcMultipassFullres { get; set; }
        public bool OpenSvpGpuAvailable { get; set; }
        public string OpenSvpGpuReason { get; set; }
    }

    internal sealed class HardwareCapabilityCompletedEventArgs : EventArgs
    {
        public HardwareCapabilitySnapshot Snapshot { get; private set; }
        internal long Generation { get; set; }

        public HardwareCapabilityCompletedEventArgs(HardwareCapabilitySnapshot snapshot)
        {
            Snapshot = snapshot;
        }
    }

    [Flags]
    internal enum CapabilityRefresh { None = 0, Svp = 1, Fruc = 2, SvtHdr = 4 }

    internal sealed class HardwareCapabilityCore : IDisposable
    {
        private readonly object sync = new object();
        private Process activeProcess;
        private Thread workerThread;
        private bool disposed;
        private volatile bool cancelRequested;

        private HardwareCapabilitySnapshot nativeCached;
        private HardwareCapabilitySnapshot frucCached;
        private string nativeKey, frucKey, cachedEnvironment;
        internal int DiskCacheReads, DiskCacheWrites, DiskCacheHits;
        internal string PersistentCacheStatus="not-loaded";
        internal string LastLookupNativeKey, LastLookupFrucKey, LastLookupRequestKey;
        internal int NativeRuns, FrucRuns, ChildProcesses;
        internal long Generation;
        internal bool IsolatedPersistentCacheTest;
        internal Func<string> EnvironmentStampTest;
        internal Func<HardwareCapabilityRequest, HardwareCapabilitySnapshot> NativeTest;
        internal Action<HardwareCapabilityRequest, HardwareCapabilitySnapshot> FrucTest;
        internal static string ToolStamp(string path)
        {
            try { var f = new FileInfo(Path.GetFullPath(path)); return f.FullName.ToUpperInvariant() + ":" + (f.Exists ? f.Length + ":" + f.LastWriteTimeUtc.Ticks : "missing"); }
            catch { return path ?? ""; }
        }
        internal static string ToolBundleStamp(string path)
        {
            var b = new StringBuilder(ToolStamp(path));
            try {
                string dir = Path.GetDirectoryName(Path.GetFullPath(path));
                if (Directory.Exists(dir)) {
                    string[] dlls = Directory.GetFiles(dir, "*.dll"); Array.Sort(dlls, StringComparer.OrdinalIgnoreCase);
                    foreach (string dll in dlls) b.Append('|').Append(ToolStamp(dll));
                }
            } catch { }
            return b.ToString();
        }
        // Change only when native probe semantics/required capabilities change, not on product releases.
        // A successful cache write acknowledges the contract; ordinary EXE replacement is irrelevant.
        internal const string NativeProbeContract = "native-probe-contract-v5-special-p010-cuda-hevc-640x360";
        private static string NativeBaseKey(HardwareCapabilityRequest r)
        {
            return "full-version-v1|vulkan-selected-gpu-v1|no-x264-startup-probes-v1|" +
                ToolBundleStamp(r.FfmpegPath) + "|" + ToolBundleStamp(r.SpecialFfmpegPath) + "|" + ToolStamp(r.Grav1synthPath) + "|" + NativeProbeContract;
        }
        internal static string ConfigurationKey(HardwareCapabilityRequest r)
        { return NativeBaseKey(r) + "|FRUC|" + FrucKey(r); }

        internal static string NativeKey(HardwareCapabilityRequest r)
        {
            var b = new StringBuilder(NativeBaseKey(r));
            foreach (string p in new string[] {".venv/Scripts/vspipe.exe", "Plugins/svpflow1_vs.dll", "Plugins/svpflow2_vs.dll", "Check_OpenSVPFlow.vpy", ".venv/pyvenv.cfg", "_UserConfig/vapoursynth/vapoursynth.toml"})
                b.Append('|').Append(ToolStamp(Path.Combine(r.AppRoot, "_OpenSVPFlow", p)));
            return b.ToString();
        }
        internal static string FrucKey(HardwareCapabilityRequest r)
        { return ToolBundleStamp(r.FrucFfmpegPath) + "|" + r.FrucPerf + "|" + r.FrucGrid + "|vulkan-selected-gpu-v1|grid-policy-largest-v1|svt-hdr-probe-v3|" + ToolBundleStamp(r.SpecialFfmpegPath); }
        internal static string RequestKey(HardwareCapabilityRequest r) { return NativeKey(r) + "|FRUC|" + FrucKey(r); }
        private static HardwareCapabilitySnapshot Copy(HardwareCapabilitySnapshot s)
        { return s.Clone(); }
        private static void CopyFruc(HardwareCapabilitySnapshot a, HardwareCapabilitySnapshot b)
        {
            CopyRefresh(a,b,CapabilityRefresh.Fruc);
            CopyRefresh(a,b,CapabilityRefresh.SvtHdr);
            SvtHdrCapabilityDetection.Restore(b);
        }

        internal static void CopyRefresh(HardwareCapabilitySnapshot source, HardwareCapabilitySnapshot target, CapabilityRefresh scope)
        {
            switch (scope)
            {
                case CapabilityRefresh.Svp:
                    target.OpenSvpGpuAvailable = source.OpenSvpGpuAvailable;
                    target.OpenSvpGpuReason = source.OpenSvpGpuReason;
                    break;
                case CapabilityRefresh.Fruc:
                    target.FrucReady=source.FrucReady; target.FrucAvailable=source.FrucAvailable; target.FrucFailureKind=source.FrucFailureKind;
                    target.FrucReason=source.FrucReason; target.FrucFfmpegPath=source.FrucFfmpegPath; target.FrucPerf=source.FrucPerf; target.FrucGrid=source.FrucGrid;
                    target.FrucVersion=source.FrucVersion; target.FrucEvidence=source.FrucEvidence;
                    break;
                case CapabilityRefresh.SvtHdr:
                    target.SvtHdrReady=source.SvtHdrReady; target.SvtHdrAvailable=source.SvtHdrAvailable;
                    target.SvtHdrFlavor=source.SvtHdrFlavor; target.SvtAutoGrainAvailable=source.SvtAutoGrainAvailable;
                    target.SvtHdrReason=source.SvtHdrReason; target.SvtHdrStamp=source.SvtHdrStamp;
                    break;
            }
        }

        private bool PersistentEnabled { get { return IsolatedPersistentCacheTest || (NativeTest == null && FrucTest == null); } }
        internal sealed class StartupCacheRecord {
            public int Schema { get; set; }
            public string Environment { get; set; }
            public string NativeSignature { get; set; }
            public string FrucSignature { get; set; }
            public HardwareCapabilitySnapshot Native { get; set; }
            public HardwareCapabilitySnapshot Fruc { get; set; }
        }
        internal static bool CanCacheFruc(HardwareCapabilitySnapshot caps) {
            if(caps==null || !caps.FrucReady)return false;
            if(caps.FrucAvailable)return true;
            if(caps.FrucFailureKind=="FFMPEG" || caps.FrucFailureKind=="UNSUPPORTED")return true;
            if(caps.FrucFailureKind!="DEVICE")return false;
            string reason=(caps.FrucReason??"").ToLowerInvariant();
            // Persist explicit device limitations, not arbitrary Vulkan creation failures.
            return reason.Contains("vk_nv_optical_flow") || reason.Contains("does not support") || reason.Contains("not supported by the device")
                || reason.Contains("no optical flow queues") || reason.Contains("no compute queues") || reason.Contains("vector format unavailable") || reason.Contains("r8 input format unavailable");
        }
        private static bool ValidStoredNative(HardwareCapabilitySnapshot caps) {
            return caps!=null && caps.Ready && string.IsNullOrEmpty(caps.Error) && !string.IsNullOrWhiteSpace(caps.GpuName)
                && caps.CapabilitiesRevision == 10 && !string.IsNullOrWhiteSpace(caps.FfmpegVersion) && caps.Av1SplitEncodeMaxEngines>=1 && caps.Av1SplitEncodeMaxEngines<=32;
        }
        private static bool ValidStoredFruc(HardwareCapabilitySnapshot caps,HardwareCapabilityRequest request) {
            return CanCacheFruc(caps) && string.Equals(caps.FrucFfmpegPath,request.FrucFfmpegPath,StringComparison.OrdinalIgnoreCase)
                && caps.FrucPerf==request.FrucPerf && caps.FrucGrid==request.FrucGrid && (!caps.FrucAvailable || !string.IsNullOrWhiteSpace(caps.FrucEvidence));
        }
        private static string StartupCachePath(HardwareCapabilityRequest request) { return Path.Combine(request.AppRoot,"Utils","_HardwareCaps_Startup.json"); }
        private string ReadEnvironmentStamp() {
            try {
                if(EnvironmentStampTest!=null)return EnvironmentStampTest();
                if(Environment.OSVersion.Platform!=PlatformID.Win32NT)return null;
                var text=new StringBuilder("FGS.StartupCaps.1|").Append(Environment.OSVersion.VersionString);
                int devices=0,drivers=0;
                using(RegistryKey map=Registry.LocalMachine.OpenSubKey(@"HARDWARE\DEVICEMAP\VIDEO")) {
                    if(map==null)return null;
                    string[] names=map.GetValueNames();Array.Sort(names,StringComparer.OrdinalIgnoreCase);
                    foreach(string name in names) {
                        if(!name.StartsWith(@"\Device\Video",StringComparison.OrdinalIgnoreCase))continue;
                        string path=Convert.ToString(map.GetValue(name),CultureInfo.InvariantCulture);
                        if(!path.StartsWith(@"\Registry\Machine\",StringComparison.OrdinalIgnoreCase))continue;
                        text.Append('|').Append(name).Append('=').Append(path);devices++;
                        using(RegistryKey device=Registry.LocalMachine.OpenSubKey(path.Substring(@"\Registry\Machine\".Length))) {
                            if(device==null)return null;
                            foreach(string key in new string[]{"DriverDesc","MatchingDeviceId","DriverVersion","InfPath","InstalledDisplayDrivers","HardwareInformation.AdapterString"})
                                text.Append('|').Append(key).Append('=').Append(RegistryValue(device.GetValue(key)));
                        }
                    }
                }
                using(RegistryKey display=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}")) {
                    if(display==null)return null;
                    string[] names=display.GetSubKeyNames();Array.Sort(names,StringComparer.OrdinalIgnoreCase);
                    foreach(string name in names) {
                        int number;if(!int.TryParse(name,out number))continue;
                        using(RegistryKey driver=display.OpenSubKey(name)) {
                            if(driver==null)continue;
                            string version=Convert.ToString(driver.GetValue("DriverVersion"),CultureInfo.InvariantCulture);
                            string device=Convert.ToString(driver.GetValue("MatchingDeviceId"),CultureInfo.InvariantCulture);
                            if(string.IsNullOrWhiteSpace(version)||string.IsNullOrWhiteSpace(device))continue;
                            drivers++;text.Append('|').Append(name).Append('|').Append(device).Append('|').Append(version);
                            foreach(string key in new string[]{"DriverDate","DriverDesc","InfPath","InfSection","ProviderName"})text.Append('|').Append(RegistryValue(driver.GetValue(key)));
                        }
                    }
                }
                if(devices==0 || drivers==0)return null;
                foreach(string file in new string[]{"nvEncodeAPI64.dll","nvEncodeAPI.dll","nvcuda.dll","vulkan-1.dll"})text.Append('|').Append(ToolStamp(Path.Combine(Environment.SystemDirectory,file)));
                return text.ToString();
            } catch(Exception ex) { Trace.WriteLine("Hardware cache identity unavailable: "+ex.Message);return null; }
        }
        private static string RegistryValue(object value) {
            var bytes=value as byte[];if(bytes!=null)return Convert.ToBase64String(bytes);
            var strings=value as string[];if(strings!=null)return string.Join(";",strings);
            return Convert.ToString(value,CultureInfo.InvariantCulture)??"";
        }
        internal static bool NativeSignatureMatches(string saved,HardwareCapabilityRequest request)
        {
            string current=NativeKey(request);if(saved==current)return true;
            // Schema-1 legacy ordering ends with: grav, self-EXE stamp, six SVP file stamps.
            // Ignore ONLY that old self-EXE field; every actual tool/policy field must still match.
            // Do not allow this migration after a future probe-contract revision.
            if(!string.Equals(NativeProbeContract,"native-probe-contract-v1",StringComparison.Ordinal) || string.IsNullOrEmpty(saved))return false;
            string[] fields=saved.Split('|');int at=fields.Length-7;
            if(at<2)return false;
            string self=fields[at];int ticks=self.LastIndexOf(':'),size=ticks>0?self.LastIndexOf(':',ticks-1):-1;long length,time;
            if(size<1 || !self.Substring(0,size).EndsWith(".exe",StringComparison.OrdinalIgnoreCase) ||
                !long.TryParse(self.Substring(size+1,ticks-size-1),NumberStyles.None,CultureInfo.InvariantCulture,out length) ||
                !long.TryParse(self.Substring(ticks+1),NumberStyles.None,CultureInfo.InvariantCulture,out time) || time>DateTime.MaxValue.Ticks)return false;
            fields[at]=NativeProbeContract;return string.Join("|",fields)==current;
        }
        internal bool TryRestorePersistent(HardwareCapabilityRequest request,out HardwareCapabilitySnapshot snapshot) {
            snapshot=null;
            if(!PersistentEnabled || request==null || request.ForceDetection)return false;
            try {
                string environment=ReadEnvironmentStamp();if(string.IsNullOrWhiteSpace(environment)){PersistentCacheStatus="identity-unavailable";return false;}
                string path=StartupCachePath(request);var info=new FileInfo(path);
                if(!info.Exists || info.Length>1048576){PersistentCacheStatus=info.Exists?"oversized":"missing";return false;}
                var serializer=new JavaScriptSerializer();serializer.MaxJsonLength=1048576;
                DiskCacheReads++;
                StartupCacheRecord saved=serializer.Deserialize<StartupCacheRecord>(File.ReadAllText(path,Encoding.UTF8));
                if(saved==null || saved.Schema!=1 || saved.Environment!=environment){PersistentCacheStatus="schema-or-environment-mismatch";return false;}
                cachedEnvironment=environment;
                string nk=NativeKey(request),fk=FrucKey(request);
                LastLookupNativeKey=nk;LastLookupFrucKey=fk;LastLookupRequestKey=nk+"|FRUC|"+fk;
                bool native=ValidStoredNative(saved.Native) && NativeSignatureMatches(saved.NativeSignature,request) && File.Exists(request.FfmpegPath);
                bool fruc=ValidStoredFruc(saved.Fruc,request) && saved.FrucSignature==fk;
                if(native) {VulkanDevicePolicy.Select(saved.Native.GpuName);nativeCached=Copy(saved.Native);nativeKey=nk;snapshot=Copy(nativeCached);snapshot.CacheState="Cached";snapshot.FrucReady=false;}
                if(fruc) {frucCached=Copy(saved.Fruc);frucKey=fk;if(snapshot==null)snapshot=new HardwareCapabilitySnapshot();CopyFruc(frucCached,snapshot);}
                if(fruc && snapshot.FrucAvailable)SharedFrucCore.RestoreVerifiedPreflight(request.FrucFfmpegPath,request.FrucPerf,request.FrucGrid,snapshot.FrucVersion,snapshot.FrucEvidence);
                if(snapshot!=null)snapshot.Diagnostics="Startup disk cache restored; no hardware probe subprocesses.";
                PersistentCacheStatus=native && fruc?"full-hit":native?"partial-native":fruc?"partial-fruc":"tool-signature-miss";
                if(native && fruc)DiskCacheHits++;
                return native && fruc;
            } catch(Exception ex) { PersistentCacheStatus="invalid-cache: "+ex.Message;Trace.WriteLine("Hardware startup cache ignored: "+ex.Message);snapshot=null;return false; }
        }
        private void SavePersistent(HardwareCapabilityRequest request,string environment) {
            if(!PersistentEnabled || string.IsNullOrWhiteSpace(environment))return;
            string temp=null;
            try {
                if(environment!=ReadEnvironmentStamp())return;
                string nk=NativeKey(request),fk=FrucKey(request);
                var saved=new StartupCacheRecord {Schema=1,Environment=environment,NativeSignature=nk,FrucSignature=fk};
                if(ValidStoredNative(nativeCached) && nativeKey==nk) {saved.Native=Copy(nativeCached);saved.Native.Diagnostics=null;}
                if(ValidStoredFruc(frucCached,request) && frucKey==fk) {saved.Fruc=Copy(frucCached);saved.Fruc.Diagnostics=null;}
                string path=StartupCachePath(request);Directory.CreateDirectory(Path.GetDirectoryName(path));temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                var serializer=new JavaScriptSerializer();serializer.MaxJsonLength=1048576;
                File.WriteAllText(temp,serializer.Serialize(saved),new UTF8Encoding(false));
                if(cancelRequested || disposed)return;
                if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);temp=null;DiskCacheWrites++;PersistentCacheStatus=saved.Native!=null && saved.Fruc!=null?"saved-complete":"saved-partial";
            } catch(Exception ex) {PersistentCacheStatus="write-failed: "+ex.Message;Trace.WriteLine("Hardware startup cache not saved: "+ex.Message);}
            finally {if(temp!=null)try{File.Delete(temp);}catch{}}
        }
        internal static bool SameNativeCapabilities(HardwareCapabilitySnapshot a,HardwareCapabilitySnapshot b) {
            if(a==null || b==null)return false;
            return NativeUiSignature(a)==NativeUiSignature(b);
        }
        private static string NativeUiSignature(HardwareCapabilitySnapshot value) {
            var copy=value.Clone();copy.CacheState=null;copy.Diagnostics=null;copy.Error=null;
            copy.SvtHdrReady=false;copy.SvtHdrAvailable=false;copy.SvtHdrReason=null;copy.SvtHdrStamp=null;
            copy.FrucReady=false;copy.FrucAvailable=false;copy.FrucFailureKind=null;copy.FrucReason=null;copy.FrucFfmpegPath=null;copy.FrucPerf=null;copy.FrucGrid=null;copy.FrucVersion=null;copy.FrucEvidence=null;
            return new JavaScriptSerializer().Serialize(copy);
        }
        public event EventHandler<HardwareCapabilityCompletedEventArgs> Completed;

        public bool IsRunning
        {
            get
            {
                lock (sync)
                {
                    return activeProcess != null || (workerThread != null && workerThread.IsAlive);
                }
            }
        }

        public void Start(HardwareCapabilityRequest request)
        {
            if (request == null) throw new ArgumentNullException("request");
            if (string.IsNullOrWhiteSpace(request.AppRoot)) throw new ArgumentException("AppRoot is required.", "request");
            if (string.IsNullOrWhiteSpace(request.FfmpegPath)) throw new ArgumentException("FfmpegPath is required.", "request");

            lock (sync)
            {
                if (disposed) throw new ObjectDisposedException("HardwareCapabilityCore");
                if (activeProcess != null || (workerThread != null && workerThread.IsAlive)) return;
                cancelRequested = false;
                long generation = ++Generation;
                workerThread = new Thread(new ThreadStart(delegate { RunWorker(request, generation); }));
                workerThread.IsBackground = true;
                workerThread.Name = "FGS Hardware Capability Detection";
                workerThread.Start();
            }
        }

        internal bool StartScopedRefresh(HardwareCapabilityRequest request, CapabilityRefresh scope, Action<HardwareCapabilitySnapshot, string> completed)
        {
            lock (sync)
            {
                if (disposed || activeProcess != null || (workerThread != null && workerThread.IsAlive)) return false;
                cancelRequested = false;
                workerThread = new Thread(new ThreadStart(delegate
                {
                    HardwareCapabilitySnapshot result = null;
                    string refreshedNativeKey = null;
                    try
                    {
                        string key = RefreshKey(request,scope);
                        if (scope == CapabilityRefresh.Svp)
                            result = NativeHardwareProbe.DetectSvp(request,CaptureProbe);
                        else
                        {
                            result = new HardwareCapabilitySnapshot { FrucFfmpegPath = request.FrucFfmpegPath };
                            if (scope == CapabilityRefresh.Fruc)
                                FrucCapabilityDetection.DetectFruc(request,result,CaptureRawProbe);
                            else
                                SvtHdrCapabilityDetection.Detect(request.SpecialFfmpegPath,result,CaptureRawProbe,true);
                        }
                        if (cancelRequested || key != RefreshKey(request,scope)) result = null;
                        else if (scope == CapabilityRefresh.Svp && nativeCached != null && nativeKey != null &&
                            nativeKey.StartsWith(NativeBaseKey(request) + "|", StringComparison.Ordinal))
                        {
                            CopyRefresh(result,nativeCached,scope);
                            nativeKey = refreshedNativeKey = key;
                            if (!string.IsNullOrWhiteSpace(cachedEnvironment)) SavePersistent(request,cachedEnvironment);
                        }
                        else if (scope != CapabilityRefresh.Svp && frucCached != null && frucKey == FrucKey(request))
                        {
                            CopyRefresh(result,frucCached,scope);
                            if (!CanCacheFruc(frucCached)) frucCached = null;
                            if (!string.IsNullOrWhiteSpace(cachedEnvironment)) SavePersistent(request,cachedEnvironment);
                        }
                    }
                    catch (OperationCanceledException) { result = null; }
                    catch (Exception ex)
                    {
                        result = new HardwareCapabilitySnapshot {
                            OpenSvpGpuReason = ex.Message, FrucReady = true, FrucReason = ex.Message,
                            SvtHdrReady = true, SvtHdrReason = ex.Message, FrucFfmpegPath = request.FrucFfmpegPath
                        };
                    }
                    finally
                    {
                        lock (sync) { activeProcess = null; workerThread = null; }
                        if (!disposed && !cancelRequested) completed(result, refreshedNativeKey);
                    }
                }));
                workerThread.IsBackground = true;
                workerThread.Name = "FGS " + scope + " Capability Refresh";
                workerThread.Start();
                return true;
            }
        }

        internal static string RefreshKey(HardwareCapabilityRequest request, CapabilityRefresh scope)
        {
            if (scope == CapabilityRefresh.Svp) return NativeKey(request);
            if (scope == CapabilityRefresh.Fruc) return FrucKey(request);
            return ToolBundleStamp(request.SpecialFfmpegPath);
        }

        public void Cancel()
        {
            cancelRequested = true;
            Process process = null;
            lock (sync) { process = activeProcess; }
            if (process == null) return;
            int pid = 0;
            try { pid = process.Id; } catch { }
            if (pid > 0) TryTaskKillTree(pid);
            try
            {
                if (!process.HasExited) process.Kill();
            }
            catch { }
        }

        private void RunWorker(HardwareCapabilityRequest request, long generation)
        {
            var timing = Stopwatch.StartNew();
            int childrenBefore = ChildProcesses, nativeBefore = NativeRuns, frucBefore = FrucRuns;
            string environment = PersistentEnabled ? ReadEnvironmentStamp() : null;
            if(PersistentEnabled && !string.IsNullOrWhiteSpace(environment)) {
                if(cachedEnvironment!=null && cachedEnvironment!=environment) {nativeCached=null;frucCached=null;}
                cachedEnvironment=environment;
                HardwareCapabilitySnapshot disk;
                if(!request.ForceDetection)TryRestorePersistent(request,out disk);
            }
            HardwareCapabilitySnapshot snapshot = new HardwareCapabilitySnapshot { Av1SplitEncodeMaxEngines = 1 };
            try
            {
                try {
                    string key = NativeKey(request);
                    if (request.ForceDetection) nativeCached = null;
                    if (!request.ForceDetection && nativeCached != null && nativeKey == key) snapshot = Copy(nativeCached);
                    else {
                        NativeRuns++;
                        snapshot = NativeTest != null ? NativeTest(request) : NativeHardwareProbe.Detect(request, CaptureProbe);
                        if (snapshot.Ready && !cancelRequested && key == NativeKey(request)) { nativeCached=Copy(snapshot); nativeKey=key; }
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { snapshot.Ready=false; snapshot.Error=ex.Message; }
                if (cancelRequested) throw new OperationCanceledException();
                if (snapshot.Ready) VulkanDevicePolicy.Select(snapshot.GpuName);
                if (!cancelRequested) {
                    string key = FrucKey(request);
                    if (request.ForceDetection) frucCached = null;
                    if (!request.ForceDetection && frucCached != null && frucKey == key) CopyFruc(frucCached, snapshot);
                    else {
                        FrucRuns++;
                        if (FrucTest != null) FrucTest(request, snapshot); else FrucCapabilityDetection.Detect(request, snapshot, CaptureRawProbe);
                        if (CanCacheFruc(snapshot) && !cancelRequested && key == FrucKey(request)) { frucCached=Copy(snapshot); frucKey=key; }
                    }
                }
            }
            catch (OperationCanceledException) { snapshot.Ready = false; snapshot.Error = "Hardware capability detection was cancelled."; }
            catch (Exception ex) { snapshot.Ready = false; snapshot.Error = ex.Message; }
            finally
            {
                if (cancelRequested) { snapshot.Ready=false; snapshot.Error="Hardware capability detection was cancelled."; }
                if (!cancelRequested && !disposed) SavePersistent(request, environment);
                lock (sync) { activeProcess = null; workerThread = null; }
                snapshot.Diagnostics += "\r\n[Hardware counters] native=" + (NativeRuns-nativeBefore) + " fruc=" + (FrucRuns-frucBefore) + " children=" + (ChildProcesses-childrenBefore) + " elapsed_ms=" + timing.ElapsedMilliseconds;
                if (!disposed) RaiseCompleted(snapshot, generation);
            }
        }

        private NativeProbeResult CaptureProbe(string tool, IList<string> args, int timeout, string appData)
        { return Capture(tool, SharedFrucCore.JoinArguments(args), timeout, appData); }

        private bool CaptureRawProbe(string tool, string args, int timeout, out string output, out string reason)
        {
            NativeProbeResult result = Capture(tool, args, timeout, null);
            output = result.Output;
            reason = result.Success ? "" : result.Reason;
            return result.Success;
        }

        private NativeProbeResult Capture(string tool, string args, int timeout, string appData)
        {
            if (cancelRequested || disposed) throw new OperationCanceledException();
            if (!File.Exists(tool)) return new NativeProbeResult { Reason = "Executable is missing: " + tool };
            var text = new StringBuilder(); object textLock = new object();
            using (var process = new Process())
            {
                process.StartInfo = new ProcessStartInfo { FileName=tool, Arguments=args, WorkingDirectory=Path.GetDirectoryName(tool),
                    UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true, RedirectStandardError=true };
                if (!string.IsNullOrEmpty(appData)) process.StartInfo.EnvironmentVariables["APPDATA"] = appData;
                DataReceivedEventHandler capture = delegate(object sender, DataReceivedEventArgs e) {
                    if (e.Data != null) lock(textLock) { if (text.Length < 64000) text.AppendLine(e.Data); }
                };
                process.OutputDataReceived += capture; process.ErrorDataReceived += capture;
                try
                {
                    lock(sync) { if (cancelRequested || disposed) throw new OperationCanceledException(); process.Start(); Interlocked.Increment(ref ChildProcesses); activeProcess=process; }
                    process.BeginOutputReadLine(); process.BeginErrorReadLine();
                    var clock = Stopwatch.StartNew();
                    while (!process.WaitForExit(100))
                    {
                        if (cancelRequested || disposed) { try { process.Kill(); } catch { } throw new OperationCanceledException(); }
                        if (clock.ElapsedMilliseconds >= timeout)
                        { try { process.Kill(); process.WaitForExit(); } catch { } return new NativeProbeResult { Reason="Probe timed out: " + Path.GetFileName(tool) }; }
                    }
                    process.WaitForExit();
                    if (cancelRequested || disposed) throw new OperationCanceledException();
                    string output; lock(textLock) { output=text.ToString(); }
                    return new NativeProbeResult { Success=process.ExitCode==0, Output=output,
                        Reason=process.ExitCode==0 ? "" : "exit=" + process.ExitCode + " " + output.Trim() };
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { return new NativeProbeResult { Reason=ex.Message }; }
                finally { lock(sync) { if (object.ReferenceEquals(activeProcess,process)) activeProcess=null; } }
            }
        }

        internal static HardwareCapabilitySnapshot ParseCache(string path)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("Hardware capability cache was not generated.", path);
            string json = File.ReadAllText(path, Encoding.UTF8);
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            object rootObject = serializer.DeserializeObject(json);
            return ParseProfile(AsMap(rootObject));
        }

        internal static HardwareCapabilitySnapshot ParseProfile(Dictionary<string,object> root)
        {
            Dictionary<string, object> ffmpeg = Child(root, "ffmpeg");
            Dictionary<string, object> gpu = Child(root, "gpu");
            Dictionary<string, object> grav = Child(root, "grav1synth");
            Dictionary<string, object> caps = Child(root, "caps");
            Dictionary<string, object> av1 = Child(caps, "av1");
            Dictionary<string, object> hevc = Child(caps, "hevc");
            Dictionary<string,object> h264 = Child(caps,"h264");
            Dictionary<string, object> svp = Child(caps, "openSvp");

            HardwareCapabilitySnapshot result = new HardwareCapabilitySnapshot();
            result.CacheState = GetString(root, "cacheState");
            result.FfmpegVersion = ParseFfmpegVersion(GetString(ffmpeg, "version"));
            result.GpuName = GetString(gpu, "name");
            result.DriverVersion = GetString(gpu, "driverVersion");
            result.Av1Available = GetBool(av1, "available");
            result.Av1UhqAvailable = GetBool(av1, "uhq");
            result.Av1BFrames = GetBool(av1, "bFrames");
            result.Av1BReference = GetBool(av1, "bReference");
            result.Av1SpatialAq = GetBool(av1, "spatialAQ");
            result.Av1TemporalAq = GetBool(av1, "temporalAQ");
            result.Av1Lookahead = GetBool(av1, "lookahead");
            result.Av1AdaptiveB = GetBool(av1, "adaptiveB");
            result.Av1SceneCut = GetBool(av1, "sceneCut");
            result.Av1MultipassQres = GetBool(av1, "multipassQres");
            result.Av1MultipassFullres = GetBool(av1, "multipassFullres");
            result.Av1SplitEncodeMaxEngines = Math.Max(1, GetInt(av1, "splitEncodeMaxEngines", 1));
            result.Grav1synthSfeCompatible = GetBool(grav, "sfeCompatible");
            result.Grav1synthVersion = GetString(grav, "version");
            result.CapabilitiesRevision = GetInt(root,"schemaVersion",0);
            result.HevcSplitEncodeMaxEngines=Math.Max(1,GetInt(hevc,"splitEncodeMaxEngines",1));
            result.H264Available=GetBool(h264,"available");
            result.H264BFrames=GetBool(h264,"bFrames");
            result.H264BReference=GetBool(h264,"bReference");
            result.H264SpatialAq=GetBool(h264,"spatialAQ");
            result.H264TemporalAq=GetBool(h264,"temporalAQ");
            result.H264Lookahead=GetBool(h264,"lookahead");
            result.H264AdaptiveB=GetBool(h264,"adaptiveB");
            result.H264SceneCut=GetBool(h264,"sceneCut");
            result.H264MultipassQres=GetBool(h264,"multipassQres");
            result.H264MultipassFullres=GetBool(h264,"multipassFullres");
            result.HevcAvailable = GetBool(caps, "hevcPipeline");
            result.VulkanP010CudaHevcAvailable = GetBool(caps, "vulkanP010CudaHevc");
            result.HevcBFrames = GetBool(hevc, "bFrames");
            result.HevcBReference = GetBool(hevc, "bReference");
            result.HevcSpatialAq = GetBool(hevc, "spatialAQ");
            result.HevcTemporalAq = GetBool(hevc, "temporalAQ");
            result.HevcLookahead = GetBool(hevc, "lookahead");
            result.HevcAdaptiveB = GetBool(hevc, "adaptiveB");
            result.HevcSceneCut = GetBool(hevc, "sceneCut");
            result.HevcMultipassQres = GetBool(hevc, "multipassQres");
            result.HevcMultipassFullres = GetBool(hevc, "multipassFullres");
            result.OpenSvpGpuAvailable = GetBool(svp, "gpu");
            result.OpenSvpGpuReason = GetString(svp, "gpuReason");
            return result;
        }

        private static Dictionary<string, object> AsMap(object value)
        {
            Dictionary<string, object> map = value as Dictionary<string, object>;
            if (map == null) throw new InvalidDataException("Hardware capability JSON has an unexpected structure.");
            return map;
        }

        private static Dictionary<string, object> Child(Dictionary<string, object> map, string key)
        {
            object value;
            if (!map.TryGetValue(key, out value)) throw new InvalidDataException("Hardware capability JSON is missing: " + key);
            return AsMap(value);
        }

        private static string GetString(Dictionary<string, object> map, string key)
        {
            object value;
            if (!map.TryGetValue(key, out value) || value == null) return "";
            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        }

        private static bool GetBool(Dictionary<string, object> map, string key)
        {
            object value;
            if (!map.TryGetValue(key, out value) || value == null) return false;
            if (value is bool) return (bool)value;
            bool parsed;
            if (bool.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out parsed)) return parsed;
            int number;
            return int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out number) && number != 0;
        }

        private static int GetInt(Dictionary<string, object> map, string key, int fallback)
        {
            object value;
            if (!map.TryGetValue(key, out value) || value == null) return fallback;
            int parsed;
            return int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) ? parsed : fallback;
        }

        private static string ParseFfmpegVersion(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return "";
            Match token = Regex.Match(line, @"^ffmpeg version\s+([^\s]+)", RegexOptions.IgnoreCase);
            if (token.Success) return token.Groups[1].Value;
            return FirstToken(line);
        }

        internal static string ShortFfmpegVersionToken(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            return value;
        }

        internal static string ShortFfmpegVersionLine(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return line;
            Match match = Regex.Match(line, @"^(ff(?:mpeg|probe) version\s+)([^\s]+)", RegexOptions.IgnoreCase);
            return match.Success ? match.Groups[1].Value + ShortFfmpegVersionToken(match.Groups[2].Value) : line.Trim();
        }

        private static string FirstToken(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            string trimmed = value.Trim();
            int space = trimmed.IndexOfAny(new char[] { ' ', '\t', '\r', '\n' });
            return space > 0 ? trimmed.Substring(0, space) : trimmed;
        }

        private static void TryTaskKillTree(int pid)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "taskkill.exe";
                psi.Arguments = "/PID " + pid.ToString(CultureInfo.InvariantCulture) + " /T /F";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                using (Process killer = Process.Start(psi))
                {
                    if (killer != null) killer.WaitForExit(5000);
                }
            }
            catch { }
        }

        private void RaiseCompleted(HardwareCapabilitySnapshot snapshot, long generation)
        {
            EventHandler<HardwareCapabilityCompletedEventArgs> handler = Completed;
            if (handler != null) handler(this, new HardwareCapabilityCompletedEventArgs(snapshot) { Generation = generation });
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Cancel();
        }
    }
}

namespace FilmGrainStudioPreview
{
    internal static class FrucCapabilityDetection
    {
        internal static string Classify(string reason)
        {
            return SharedFrucCore.FailureKind(reason);
        }

        internal static void Detect(HardwareCapabilityRequest request, HardwareCapabilitySnapshot snapshot, SharedFrucCore.ProbeRunner runner = null)
        {
            SvtHdrCapabilityDetection.Detect(request.SpecialFfmpegPath,snapshot,runner,request.ForceDetection);
            DetectFruc(request,snapshot,runner);
        }

        internal static void DetectFruc(HardwareCapabilityRequest request, HardwareCapabilitySnapshot snapshot, SharedFrucCore.ProbeRunner runner)
        {
            if (runner == null) runner = SharedFrucCore.Run;
            SharedFrucCore.InvalidatePreflightCache();
            snapshot.FrucFfmpegPath = request.FrucFfmpegPath ?? "";
            snapshot.FrucPerf = request.FrucPerf ?? "medium";
            snapshot.FrucGrid = request.FrucGrid ?? "auto";
            snapshot.FrucReady = true;
            snapshot.FrucAvailable = false;
            snapshot.FrucFailureKind = "FFMPEG";
            string reason;
            try
            {
                if (!File.Exists(snapshot.FrucFfmpegPath)) { snapshot.FrucReason = "[dependency missing] FRUC FFmpeg executable: " + snapshot.FrucFfmpegPath; return; }
                SharedFrucCore.CapabilityReport report;
                snapshot.FrucAvailable = SharedFrucCore.TryInspect(snapshot.FrucFfmpegPath, snapshot.FrucPerf, snapshot.FrucGrid, out report, out reason, runner);
                snapshot.FrucFailureKind = snapshot.FrucAvailable ? "" : Classify(reason);
                if(report!=null) { snapshot.FrucVersion=report.Version; snapshot.FrucEvidence=report.Evidence; }
                snapshot.FrucReason = snapshot.FrucAvailable ? report.Summary(snapshot.FrucPerf, snapshot.FrucGrid) : reason;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { snapshot.FrucFailureKind = "RUNTIME"; snapshot.FrucReason = ex.Message; }
        }
    }
}

namespace FilmGrainStudioPreview
{
internal static class FilmGrainNvencCaps
{
    // NVENC API 13.0 is sufficient for Split Frame Encoding capability queries.
    private const uint NvencApiVersion = 13u;
    private const uint FunctionListVersion = 0x7002000Du;
    private const uint OpenSessionVersion = 0x7001000Du;
    private const uint CapsParamVersion = 0x7001000Du;

    // NV_ENC_CAPS_NUM_ENCODER_ENGINES
    private const int NumEncoderEnginesCap = 49;

    private static readonly Guid Av1Guid =
        new Guid("0a352289-0aa7-4759-862d-5d15cd16d254");

    [System.Runtime.InteropServices.DllImport("nvcuda.dll", EntryPoint = "cuInit",
        CallingConvention = System.Runtime.InteropServices.CallingConvention.Winapi)]
    private static extern int CuInit(uint flags);

    [System.Runtime.InteropServices.DllImport("nvcuda.dll", EntryPoint = "cuDeviceGet",
        CallingConvention = System.Runtime.InteropServices.CallingConvention.Winapi)]
    private static extern int CuDeviceGet(out int device, int ordinal);

    [System.Runtime.InteropServices.DllImport("nvcuda.dll", EntryPoint = "cuCtxCreate_v2",
        CallingConvention = System.Runtime.InteropServices.CallingConvention.Winapi)]
    private static extern int CuCtxCreate(out IntPtr context, uint flags, int device);

    [System.Runtime.InteropServices.DllImport("nvcuda.dll", EntryPoint = "cuCtxDestroy_v2",
        CallingConvention = System.Runtime.InteropServices.CallingConvention.Winapi)]
    private static extern int CuCtxDestroy(IntPtr context);

    [System.Runtime.InteropServices.DllImport("nvEncodeAPI64.dll", EntryPoint = "NvEncodeAPIGetMaxSupportedVersion",
        CallingConvention = System.Runtime.InteropServices.CallingConvention.StdCall)]
    private static extern int NvEncodeAPIGetMaxSupportedVersion(out uint version);

    [System.Runtime.InteropServices.DllImport("nvEncodeAPI64.dll", EntryPoint = "NvEncodeAPICreateInstance",
        CallingConvention = System.Runtime.InteropServices.CallingConvention.StdCall)]
    private static extern int NvEncodeAPICreateInstance(IntPtr functionList);

    [System.Runtime.InteropServices.UnmanagedFunctionPointer(System.Runtime.InteropServices.CallingConvention.StdCall)]
    private delegate int GetEncodeCapsDelegate(
        IntPtr encoder, Guid encodeGuid, IntPtr capsParam, out int capsValue);

    [System.Runtime.InteropServices.UnmanagedFunctionPointer(System.Runtime.InteropServices.CallingConvention.StdCall)]
    private delegate int DestroyEncoderDelegate(IntPtr encoder);

    [System.Runtime.InteropServices.UnmanagedFunctionPointer(System.Runtime.InteropServices.CallingConvention.StdCall)]
    private delegate int OpenEncodeSessionExDelegate(
        IntPtr openParams, out IntPtr encoder);

    private static void ZeroMemory(IntPtr ptr, int size)
    {
        byte[] zero = new byte[size];
        System.Runtime.InteropServices.Marshal.Copy(zero, 0, ptr, size);
    }

    public static int GetAv1EncoderEngineCount(int gpuIndex) { return GetEncoderEngineCount(gpuIndex,Av1Guid); }
    public static int GetHevcEncoderEngineCount(int gpuIndex) { return GetEncoderEngineCount(gpuIndex,new Guid("790CDC88-4522-4D7B-9425-BDA9975F7603")); }
    private static int GetEncoderEngineCount(int gpuIndex,Guid codecGuid)
    {
        if (IntPtr.Size != 8) return 1;
        IntPtr functionList = IntPtr.Zero;
        IntPtr openParams = IntPtr.Zero;
        IntPtr capsParam = IntPtr.Zero;
        IntPtr cudaContext = IntPtr.Zero;
        IntPtr encoder = IntPtr.Zero;
        DestroyEncoderDelegate destroyEncoder = null;

        try
        {
            uint maxSupported;
            if (NvEncodeAPIGetMaxSupportedVersion(out maxSupported) != 0)
                return 1;

            // NvEncodeAPIGetMaxSupportedVersion encodes major in the upper
            // bits and minor in the low 4 bits: 13.0 == 0xD0.
            if (maxSupported < (13u << 4))
                return 1;

            if (CuInit(0) != 0)
                return 1;

            int cudaDevice;
            if (CuDeviceGet(out cudaDevice, gpuIndex) != 0)
                return 1;

            if (CuCtxCreate(out cudaContext, 0, cudaDevice) != 0 ||
                cudaContext == IntPtr.Zero)
                return 1;

            // NV_ENCODE_API_FUNCTION_LIST starts with two uint32 values,
            // followed by function pointers. We only read three known ABI
            // positions from the official API 13.x function list.
            functionList = System.Runtime.InteropServices.Marshal.AllocHGlobal(4096);
            ZeroMemory(functionList, 4096);
            System.Runtime.InteropServices.Marshal.WriteInt32(functionList, 0, unchecked((int)FunctionListVersion));

            if (NvEncodeAPICreateInstance(functionList) != 0)
                return 1;

            int pointerSize = IntPtr.Size;
            IntPtr getCapsPtr = System.Runtime.InteropServices.Marshal.ReadIntPtr(functionList, 8 + (7 * pointerSize));
            IntPtr destroyPtr = System.Runtime.InteropServices.Marshal.ReadIntPtr(functionList, 8 + (27 * pointerSize));
            IntPtr openSessionPtr = System.Runtime.InteropServices.Marshal.ReadIntPtr(functionList, 8 + (29 * pointerSize));

            if (getCapsPtr == IntPtr.Zero ||
                destroyPtr == IntPtr.Zero ||
                openSessionPtr == IntPtr.Zero)
                return 1;

            GetEncodeCapsDelegate getCaps =
                (GetEncodeCapsDelegate)System.Runtime.InteropServices.Marshal.GetDelegateForFunctionPointer(
                    getCapsPtr, typeof(GetEncodeCapsDelegate));
            destroyEncoder =
                (DestroyEncoderDelegate)System.Runtime.InteropServices.Marshal.GetDelegateForFunctionPointer(
                    destroyPtr, typeof(DestroyEncoderDelegate));
            OpenEncodeSessionExDelegate openSession =
                (OpenEncodeSessionExDelegate)System.Runtime.InteropServices.Marshal.GetDelegateForFunctionPointer(
                    openSessionPtr, typeof(OpenEncodeSessionExDelegate));

            // NV_ENC_OPEN_ENCODE_SESSION_EX_PARAMS on Win64:
            // version, deviceType, device, reserved, apiVersion,
            // reserved1[253], reserved2[64] = 1552 bytes.
            openParams = System.Runtime.InteropServices.Marshal.AllocHGlobal(1552);
            ZeroMemory(openParams, 1552);
            System.Runtime.InteropServices.Marshal.WriteInt32(openParams, 0, unchecked((int)OpenSessionVersion));
            System.Runtime.InteropServices.Marshal.WriteInt32(openParams, 4, 1); // NV_ENC_DEVICE_TYPE_CUDA
            System.Runtime.InteropServices.Marshal.WriteIntPtr(openParams, 8, cudaContext);
            System.Runtime.InteropServices.Marshal.WriteInt32(openParams, 24, unchecked((int)NvencApiVersion));

            if (openSession(openParams, out encoder) != 0 ||
                encoder == IntPtr.Zero)
                return 1;

            // NV_ENC_CAPS_PARAM = version + capsToQuery + reserved[62].
            capsParam = System.Runtime.InteropServices.Marshal.AllocHGlobal(256);
            ZeroMemory(capsParam, 256);
            System.Runtime.InteropServices.Marshal.WriteInt32(capsParam, 0, unchecked((int)CapsParamVersion));
            System.Runtime.InteropServices.Marshal.WriteInt32(capsParam, 4, NumEncoderEnginesCap);

            int engines;
            if (getCaps(encoder, codecGuid, capsParam, out engines) != 0)
                return 1;

            if (engines < 1)
                return 1;

            // Current FFmpeg exposes explicit split modes up to four engines.
            if (engines > 4)
                engines = 4;

            return engines;
        }
        catch
        {
            return 1;
        }
        finally
        {
            if (encoder != IntPtr.Zero && destroyEncoder != null)
            {
                try { destroyEncoder(encoder); } catch {}
            }

            if (capsParam != IntPtr.Zero)
                System.Runtime.InteropServices.Marshal.FreeHGlobal(capsParam);
            if (openParams != IntPtr.Zero)
                System.Runtime.InteropServices.Marshal.FreeHGlobal(openParams);
            if (functionList != IntPtr.Zero)
                System.Runtime.InteropServices.Marshal.FreeHGlobal(functionList);

            if (cudaContext != IntPtr.Zero)
            {
                try { CuCtxDestroy(cudaContext); } catch {}
            }
        }
    }
}
}

namespace FilmGrainStudioPreview
{
    internal sealed class NativeProbeResult
    {
        internal bool Success;
        internal string Output = "";
        internal string Reason = "";
    }
    internal delegate NativeProbeResult NativeProbeRunner(string tool, IList<string> args, int timeout, string appData);

    internal sealed class NativeHardwareProbe
    {
        private readonly HardwareCapabilityRequest request;
        private readonly NativeProbeRunner runner;
        private readonly StringBuilder trace = new StringBuilder("Native .NET capability detection");
        private NativeHardwareProbe(HardwareCapabilityRequest request, NativeProbeRunner runner) { this.request=request; this.runner=runner; }
        private NativeProbeResult Run(string tool, IList<string> args, string appData = null, int timeout = 20000)
        {
            NativeProbeResult result = runner(tool,args,timeout,appData);
            trace.Append("\r\n").Append(Path.GetFileName(tool)).Append(' ').Append(SharedFrucCore.JoinArguments(args))
                .Append(" => ").Append(result.Success ? "PASS" : "FAIL " + Short(result.Reason));
            return result;
        }
        private static string Short(string s) { s=s??""; return s.Length>400?s.Substring(0,400):s; }
        private static Dictionary<string,object> Map(params object[] pairs)
        { var m=new Dictionary<string,object>();for(int i=0;i<pairs.Length;i+=2)m[(string)pairs[i]]=pairs[i+1];return m; }
        private static string Tag(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return "missing";
            var f=new FileInfo(path); return f.Exists ? f.FullName+"|"+f.Length+"|"+f.LastWriteTimeUtc.Ticks : path+"|missing";
        }
        private static string Hash(string text)
        { using(var sha=System.Security.Cryptography.SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "").ToLowerInvariant(); }
        private static string NullOutput { get { return Environment.OSVersion.Platform == PlatformID.Win32NT ? "NUL" : "/dev/null"; } }
        private List<string> EncoderBase(string encoder, string tune = "hq")
        {
            var a=new List<string>{"-hide_banner","-loglevel","error","-f","lavfi","-i","testsrc2=size=640x360:rate=30",
                "-frames:v","8","-an","-c:v",encoder,"-gpu","0","-preset","p5","-tune",tune,"-rc","vbr","-b:v","1M","-maxrate:v","2M","-bufsize:v","4M"};
            if(encoder=="av1_nvenc")a.AddRange(new string[]{"-pix_fmt","p010le","-highbitdepth","1"});
            else if(encoder=="hevc_nvenc")a.AddRange(new string[]{"-pix_fmt","p010le","-profile:v","main10"});
            else a.AddRange(new string[]{"-pix_fmt","yuv420p","-profile:v","high"});return a;
        }
        private bool FF(IList<string> a) { return Run(request.FfmpegPath,a).Success; }
        private bool EncoderTest(string encoder, string tune, params string[] extra)
        { var a=EncoderBase(encoder,tune);a.AddRange(extra);a.AddRange(new string[]{"-f","null",NullOutput});return FF(a); }
        private bool Option(string encoder, params string[] extra) { return EncoderTest(encoder,"hq",extra); }
        private Dictionary<string,object> Encoder(string encoder)
        {
            var caps=Map("available",false,"uhq",false,"bFrames",false,"bReference",false,"spatialAQ",false,"temporalAQ",false,
                "lookahead",false,"adaptiveB",false,"sceneCut",false,"multipassQres",false,"multipassFullres",false,"splitEncodeMaxEngines",1);
            bool available=Option(encoder);caps["available"]=available;if(!available)return caps;
            if(encoder=="av1_nvenc"||encoder=="hevc_nvenc")
            {
                if(encoder=="av1_nvenc")caps["uhq"]=EncoderTest(encoder,"uhq","-preset","p4","-multipass","fullres","-spatial-aq","1","-aq-strength","8");
                int engines=1;
                if(File.Exists(request.NvencQueryPath))
                {
                    var query=Run(request.NvencQueryPath,new string[]{encoder=="hevc_nvenc"?"--hardware-hevc-engines":"--hardware-nvenc-engines"},null,15000);
                    Match m=Regex.Match(query.Output??"",@"FGS_NVENC_ENGINES=([1-4])(?:\s|$)");
                    if(query.Success&&m.Success)engines=int.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture);
                }
                if(engines>=2&&FF(new string[]{"-hide_banner","-loglevel","error","-f","lavfi","-i","testsrc2=size=3840x2160:rate=30",
                    "-frames:v","4","-an","-c:v",encoder,"-gpu","0","-pix_fmt","p010le","-preset","p7",
                    "-tune","hq","-rc","vbr","-b:v","12M","-maxrate:v","36M","-bufsize:v","72M","-multipass","fullres",
                    "-split_encode_mode",engines.ToString(CultureInfo.InvariantCulture),"-f","null",NullOutput}))caps["splitEncodeMaxEngines"]=engines;
            }
            if(Option(encoder,"-bf","4","-b_ref_mode","middle","-spatial-aq","1","-aq-strength","8","-temporal-aq","1","-rc-lookahead","32","-multipass","fullres"))
            {
                foreach(string key in new string[]{"bFrames","bReference","spatialAQ","temporalAQ","lookahead","multipassQres","multipassFullres"})caps[key]=true;
            }
            else
            {
                caps["bFrames"]=Option(encoder,"-bf","4");
                if((bool)caps["bFrames"])caps["bReference"]=Option(encoder,"-bf","4","-b_ref_mode","middle");
                caps["spatialAQ"]=Option(encoder,"-spatial-aq","1","-aq-strength","8");
                caps["temporalAQ"]=Option(encoder,"-temporal-aq","1");caps["lookahead"]=Option(encoder,"-rc-lookahead","32");
                caps["multipassQres"]=Option(encoder,"-multipass","qres");caps["multipassFullres"]=Option(encoder,"-multipass","fullres");
            }
            if((bool)caps["lookahead"]){caps["adaptiveB"]=Option(encoder,"-rc-lookahead","32","-b_adapt","1");caps["sceneCut"]=Option(encoder,"-rc-lookahead","32","-no-scenecut","0");}
            return caps;
        }
        private static string FindSmi()
        {
            var paths=new List<string>();foreach(string dir in (Environment.GetEnvironmentVariable("PATH")??"").Split(Path.PathSeparator))
                if(!string.IsNullOrWhiteSpace(dir))try{paths.Add(Path.Combine(dir.Trim('"'),"nvidia-smi.exe"));}catch{}
            paths.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"nvidia-smi.exe"));
            paths.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"NVIDIA Corporation","NVSMI","nvidia-smi.exe"));
            foreach(string path in paths)if(File.Exists(path))return path;return "";
        }
        private Dictionary<string,object> Gpu()
        {
            var gpu=Map("index",0,"name","NVIDIA GPU","pciBusId","","driverVersion","","identity","unknown");
            string smi=string.IsNullOrEmpty(request.NvidiaSmiPath)?FindSmi():request.NvidiaSmiPath;
            if(File.Exists(smi))
            {
                var result=Run(smi,new string[]{"--query-gpu=index,name,pci.bus_id,driver_version","--format=csv,noheader,nounits"});
                if(result.Success)foreach(string line in result.Output.Split(new char[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries))
                {string[] parts=Regex.Split(line.Trim(),@"\s*,\s*");if(parts.Length>=4&&parts[0]=="0")
                    {gpu["name"]=parts[1];gpu["pciBusId"]=parts[2];gpu["driverVersion"]=parts[3];gpu["identity"]=string.Join("|",parts);return gpu;}}
            }
            // Isolate WMI as well: a stopped provider must not block the detector indefinitely.
            if(File.Exists(request.NvencQueryPath))
            {
                var identity=Run(request.NvencQueryPath,new string[]{"--hardware-gpu-identity"},null,15000);
                if(identity.Success)try {
                    var map=new JavaScriptSerializer().DeserializeObject(identity.Output.Trim()) as Dictionary<string,object>;
                    if(map!=null&&map.ContainsKey("name")&&map.ContainsKey("driverVersion")&&map.ContainsKey("identity"))return map;
                }catch { }
            }
            trace.Append("\r\nGPU identity unavailable; persistent cache reuse disabled.");
            return gpu;
        }
        internal static Dictionary<string,object> WmiGpuIdentity()
        {
            var gpu=Map("index",0,"name","NVIDIA GPU","pciBusId","","driverVersion","","identity","unknown");
            try
            {
                Type type=Type.GetType("System.Management.ManagementObjectSearcher, System.Management, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a",true);
                using(IDisposable search=(IDisposable)Activator.CreateInstance(type,new object[]{"SELECT Name, DriverVersion FROM Win32_VideoController"}))
                using(IDisposable collection=(IDisposable)type.GetMethod("Get",Type.EmptyTypes).Invoke(search,null))
                foreach(object row in (System.Collections.IEnumerable)collection)
                {
                    using(IDisposable item=(IDisposable)row)
                    {
                        var property=row.GetType().GetProperty("Item",new Type[]{typeof(string)});
                        string name=Convert.ToString(property.GetValue(row,new object[]{"Name"}),CultureInfo.InvariantCulture);
                        if(name.IndexOf("NVIDIA",StringComparison.OrdinalIgnoreCase)<0)continue;
                        string driver=Convert.ToString(property.GetValue(row,new object[]{"DriverVersion"}),CultureInfo.InvariantCulture);
                        gpu["name"]=name;gpu["driverVersion"]=driver;gpu["identity"]="0|"+name+"|"+driver;return gpu;
                    }
                }
            }catch{ }
            return gpu;
        }
        private Dictionary<string,object> Grav()
        {
            var grav=Map("path",request.Grav1synthPath??"","available",false,"version","未检测","sfeCompatible",false);
            if(string.IsNullOrWhiteSpace(request.Grav1synthPath))return grav;
            if(!File.Exists(request.Grav1synthPath)){grav["version"]="未找到";return grav;}
            var result=Run(request.Grav1synthPath,new string[]{"--version"},null,15000);
            if(!result.Success){grav["version"]="检测失败";return grav;}grav["available"]=true;
            Match m=Regex.Match(result.Output,@"(\d+)\.(\d+)\.(\d+)");if(!m.Success){grav["version"]="未知";return grav;}
            grav["version"]=m.Value;Version version;if(Version.TryParse(m.Value,out version))grav["sfeCompatible"]=version>=new Version(0,2,2);return grav;
        }
        private Dictionary<string,object> Svp(string root)
        {
            var caps=Map("runtimeReady",false,"cpu",false,"gpu",false,"gpuReason","");
            string pipe=Path.Combine(root,".venv","Scripts","vspipe.exe"),check=Path.Combine(root,"Check_OpenSVPFlow.vpy"),plugins=Path.Combine(root,"Plugins");
            foreach (string dependency in new[] { pipe, check, Path.Combine(plugins,"svpflow1_vs.dll"), Path.Combine(plugins,"svpflow2_vs.dll") })
                if (!File.Exists(dependency)) { caps["gpuReason"] = "Missing: " + dependency; return caps; }
            caps["runtimeReady"]=true;string config=Path.Combine(root,"_UserConfig");
            string appData=File.Exists(Path.Combine(config,"vapoursynth","vapoursynth.toml"))?config:null;
            // Match the successful installer smoke test: vspipe uses "--" as its
            // output-discard sentinel, not the FFmpeg "NUL" sink.
            caps["cpu"]=Run(pipe,new string[]{"--arg","plugin_dir="+plugins,"--arg","gpu=0","--arg","algo=13","--start","0","--end","0",check,"--"},appData).Success;
            NativeProbeResult gpu=Run(pipe,new string[]{"--arg","plugin_dir="+plugins,"--arg","gpu=1","--arg","algo=13","--start","0","--end","0",check,"--"},appData);
            caps["gpu"]=gpu.Success;
            caps["gpuReason"]=gpu.Success?"":Short(gpu.Reason);
            return caps;
        }
        // Same selected Vulkan device, flags and CUDA/NVENC boundary as G04/G06.
        // A short real GPU-produced P010 graph, not a model/driver-name inference.
        internal static string[] BuildP010CudaHevcProbe()
        {
            return new string[]{"-hide_banner","-loglevel","error","-init_hw_device",VulkanDevicePolicy.Spec("vk")+G04cLutCore.DirectDeviceFlags,
                "-filter_hw_device","vk","-f","lavfi","-i","testsrc2=size=1280x720:rate=30",
                "-vf","format=p010le,hwupload,scale_vulkan=w=640:h=360"+G04cLutCore.Direct,
                "-frames:v","2","-an","-c:v","hevc_nvenc","-gpu","0","-profile:v","main10","-f","null",NullOutput};
        }
        private Dictionary<string,object> DetectProfile(string version, Dictionary<string,object> gpu, Dictionary<string,object> grav, string signature, string svpRoot)
        {
            var av1=Encoder("av1_nvenc");var hevc=Encoder("hevc_nvenc");var h264=Encoder("h264_nvenc");
            bool vulkan=FF(new string[]{"-hide_banner","-loglevel","error","-init_hw_device",VulkanDevicePolicy.Spec("vk"),"-filter_hw_device","vk",
                "-f","lavfi","-i","color=c=black:s=128x128:r=30","-vf","format=p010le,hwupload,scale_vulkan=w=64:h=64,hwdownload,format=p010le",
                "-frames:v","1","-f","null",NullOutput});
            bool grain=FF(new string[]{"-hide_banner","-loglevel","error","-init_hw_device",VulkanDevicePolicy.Spec("vk"),"-filter_hw_device","vk",
                "-f","lavfi","-i","color=c=black:s=128x128:r=30","-f","lavfi","-i","color=c=gray:s=128x128:r=30",
                "-filter_complex","[0:v]format=p010le,hwupload[a];[1:v]format=p010le,hwupload[b];[a][b]blend_vulkan=all_mode=overlay:all_opacity=0.5,hwdownload,format=p010le",
                "-frames:v","1","-f","null",NullOutput});
            // The FGS-specific Vulkan/CUDA probe must use the selected special build.
            // Main FFmpeg continues to own ordinary codec and Vulkan probes.
            string special=request.SpecialFfmpegPath;
            bool p010CudaHevc=(bool)hevc["available"]&&vulkan&&!string.IsNullOrWhiteSpace(special)&&File.Exists(special)&&
                Run(special,BuildP010CudaHevcProbe()).Success;
            trace.Append("\r\n[Vulkan P010 -> CUDA HEVC / Special FFmpeg] ").Append(p010CudaHevc?"PASS":"UNAVAILABLE").Append(" path=").Append(special);
            bool nvdec=false;string file=Path.Combine(Path.GetTempPath(),"FilmGrain_NVDEC_NET_"+Guid.NewGuid().ToString("N")+".mp4");
            try{if((bool)h264["available"]){var args=EncoderBase("h264_nvenc");args.AddRange(new string[]{"-movflags","+faststart","-y",file});
                if(FF(args))nvdec=FF(new string[]{"-hide_banner","-loglevel","error","-hwaccel","cuda","-hwaccel_device","0","-i",file,"-map","0:v:0","-frames:v","1","-f","null",NullOutput});}}
            finally{try{if(File.Exists(file))File.Delete(file);}catch{}}
            var info=new FileInfo(request.FfmpegPath);
            return Map("schemaVersion",10,"detector","Native.NET.Q7H4NV","signature",signature,"generatedAt",DateTime.UtcNow.ToString("o"),"cacheState","Detected",
                "ffmpeg",Map("path",info.FullName,"version",version,"size",info.Length,"lastWriteTimeUtc",info.LastWriteTimeUtc.ToString("o")),"gpu",gpu,"grav1synth",grav,
                "caps",Map("av1",av1,"hevc",hevc,"h264",h264,"nvdec",nvdec,"vulkan",vulkan,"vulkanGrain",grain,
                    "hevcPipeline",(bool)hevc["available"]&&vulkan,"vulkanP010CudaHevc",p010CudaHevc,"openSvp",Svp(svpRoot)));
        }
        internal static string ProfileSignature(HardwareCapabilityRequest request,string version,string gpuIdentity,string gravVersion)
        {
            var signature=new StringBuilder("schema=10|Native.NET.Q7H4NV|gpu=0|cuda=0|vulkan-selected-gpu-v1|no-x264-startup-probes-v1|").Append(HardwareCapabilityCore.ToolBundleStamp(request.FfmpegPath)).Append('|').Append(HardwareCapabilityCore.ToolBundleStamp(request.SpecialFfmpegPath)).Append('|').Append(version)
                .Append('|').Append(gpuIdentity).Append('|').Append(Tag(request.Grav1synthPath)).Append('|').Append(gravVersion).Append('|').Append(HardwareCapabilityCore.NativeProbeContract);
            foreach(string rel in new string[]{".venv/Scripts/vspipe.exe","Plugins/svpflow1_vs.dll","Plugins/svpflow2_vs.dll","Check_OpenSVPFlow.vpy",".venv/pyvenv.cfg","_UserConfig/vapoursynth/vapoursynth.toml"})signature.Append('|').Append(Tag(Path.Combine(request.AppRoot,"_OpenSVPFlow",rel)));
            return Hash(signature.ToString());
        }
        private HardwareCapabilitySnapshot Detect()
        {
            if(!File.Exists(request.FfmpegPath))throw new FileNotFoundException("FFmpeg was not found.",request.FfmpegPath);
            var versionProbe=Run(request.FfmpegPath,new string[]{"-version"});if(!versionProbe.Success)throw new InvalidOperationException("FFmpeg version probe failed: "+versionProbe.Reason);
            string version="";
            foreach(string line in (versionProbe.Output??"").Split(new char[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries))
                if(line.StartsWith("ffmpeg version ",StringComparison.OrdinalIgnoreCase)){version=line;break;}
            if(version.Length==0)throw new InvalidOperationException("FFmpeg version probe returned no version line.");
            var gpu=Gpu();VulkanDevicePolicy.Select(Convert.ToString(gpu["name"],CultureInfo.InvariantCulture));var grav=Grav();string svp=Path.Combine(request.AppRoot,"_OpenSVPFlow");
            string hash=ProfileSignature(request,version,Convert.ToString(gpu["identity"],CultureInfo.InvariantCulture),Convert.ToString(grav["version"],CultureInfo.InvariantCulture)),cache=Path.Combine(request.AppRoot,"Utils","_HardwareCaps_NET.json");
            var serializer=new JavaScriptSerializer();Dictionary<string,object> profile=null;
            if(!request.ForceDetection && (string)gpu["identity"]!="unknown" && File.Exists(cache))
            {
                try{var saved=serializer.DeserializeObject(File.ReadAllText(cache,Encoding.UTF8)) as Dictionary<string,object>;
                    if(saved!=null&&Convert.ToInt32(saved["schemaVersion"],CultureInfo.InvariantCulture)==10&&(string)saved["signature"]==hash)
                    {HardwareCapabilityCore.ParseProfile(saved);profile=saved;profile["cacheState"]="Cached";trace.Append("\r\nNative cache signature matched; FRUC remains independently rechecked.");}}
                catch(Exception ex){trace.Append("\r\nIgnoring invalid native cache: ").Append(Short(ex.Message));}
            }
            if(profile==null)profile=DetectProfile(version,gpu,grav,hash,svp);
            HardwareCapabilitySnapshot result=HardwareCapabilityCore.ParseProfile(profile);result.Ready=true;
            string temp=cache+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{Directory.CreateDirectory(Path.GetDirectoryName(cache));File.WriteAllText(temp,serializer.Serialize(profile)+"\r\n",new UTF8Encoding(false));
                if(File.Exists(cache))File.Replace(temp,cache,null);else File.Move(temp,cache);}
            catch(Exception ex){trace.Append("\r\nNative cache write skipped: ").Append(Short(ex.Message));}
            finally{try{if(File.Exists(temp))File.Delete(temp);}catch{}}
            result.Diagnostics=trace.ToString();return result;
        }
        internal static HardwareCapabilitySnapshot DetectSvp(HardwareCapabilityRequest request, NativeProbeRunner runner)
        {
            var probe = new NativeHardwareProbe(request, runner);
            var svp = probe.Svp(Path.Combine(request.AppRoot, "_OpenSVPFlow"));
            return new HardwareCapabilitySnapshot {
                OpenSvpGpuAvailable = (bool)svp["gpu"],
                OpenSvpGpuReason = (string)svp["gpuReason"],
                Diagnostics = probe.trace.ToString()
            };
        }

        internal static HardwareCapabilitySnapshot Detect(HardwareCapabilityRequest request, NativeProbeRunner runner)
        { return new NativeHardwareProbe(request,runner).Detect(); }
    }
}

namespace FilmGrainStudioPreview
{
    // Shared by capability refresh and the special-FFmpeg path check. No media inputs/files.
    internal static class SvtHdrCapabilityDetection
    {
        private static readonly Dictionary<string,HardwareCapabilitySnapshot> cache=new Dictionary<string,HardwareCapabilitySnapshot>();
        internal static void Restore(HardwareCapabilitySnapshot value)
        {
            if(value.SvtHdrReady&&!string.IsNullOrEmpty(value.SvtHdrStamp))lock(cache)cache[value.SvtHdrStamp]=value.Clone();
        }
        internal static void Detect(string tool,HardwareCapabilitySnapshot target,SharedFrucCore.ProbeRunner runner=null,bool force=false)
        {
            if(runner==null)runner=SharedFrucCore.Run;
            string stamp=HardwareCapabilityCore.ToolBundleStamp(tool)+"|svt-tritium-probe-v3";
            lock(cache){
                HardwareCapabilitySnapshot saved;
                if(!force&&cache.TryGetValue(stamp,out saved)){
                    target.SvtHdrReady=saved.SvtHdrReady;target.SvtHdrAvailable=saved.SvtHdrAvailable;target.SvtHdrFlavor=saved.SvtHdrFlavor;target.SvtAutoGrainAvailable=saved.SvtAutoGrainAvailable;target.SvtHdrReason=saved.SvtHdrReason;target.SvtHdrStamp=stamp;return;
                }
                target.SvtHdrReady=true;target.SvtHdrAvailable=false;target.SvtHdrFlavor="";target.SvtAutoGrainAvailable=false;target.SvtHdrStamp=stamp;
                if(!File.Exists(tool)){target.SvtHdrReason="Special FFmpeg executable is missing: "+tool;return;}
                string output,reason;
                // The HDR fork's tune=6 and hbd-mds are required by FGS's grain tuning.
                string args="-hide_banner -nostdin -v info -f lavfi -i color=size=64x64:rate=1:duration=1 -frames:v 1 -an -pix_fmt yuv420p10le -c:v libsvtav1 -preset 12 -svtav1-params hbd-mds=1:film-grain=0:tune=6 -f null -";
                bool ok;
                try {ok=runner(tool,args,30000,out output,out reason);}
                catch(OperationCanceledException){throw;}
                catch(Exception ex){target.SvtHdrReason="SVT probe execution failed: "+ex.Message;return;}
                bool rejected=Regex.IsMatch(output??"",@"(?i)(error parsing|failed to set|unrecognized|unknown)\s+(?:option|parameter)|(?:invalid|unsupported)\s+(?:parameter|tune)");
                string flavor=CpuEncoderCore.SvtFlavor(output);
                target.SvtHdrFlavor=flavor;
                target.SvtHdrAvailable=ok&&!rejected&&flavor.Length>0;
                target.SvtHdrReason=target.SvtHdrAvailable?flavor+": 10-bit SVT encode with hbd-mds=1, film-grain=0 and tune=6 passed; HDR metadata preservation is not tested.":"SVT-AV1-Tritium / HDR probe failed: "+(reason??"")+"\r\n"+(output??"");
                if(target.SvtHdrAvailable&&flavor=="SVT-AV1-Tritium"){
                    string grainOutput,grainReason;
                    try {
                        bool grainOk=runner(tool,args.Replace("film-grain=0","film-grain=-1"),30000,out grainOutput,out grainReason);
                        bool grainRejected=Regex.IsMatch(grainOutput??"",@"(?i)(error parsing|failed to set|error setting|unrecognized|unknown)\s+(?:option|parameter)|(?:invalid|unsupported)\s+(?:parameter|tune)");
                        target.SvtAutoGrainAvailable=grainOk&&!grainRejected&&CpuEncoderCore.SvtFlavor(grainOutput)=="SVT-AV1-Tritium";
                        target.SvtHdrReason+="\r\nAutomatic film grain (-1): "+(target.SvtAutoGrainAvailable?"probe passed":"probe failed: "+(grainReason??"")+"\r\n"+(grainOutput??""));
                    } catch(OperationCanceledException){throw;} catch(Exception ex){target.SvtHdrReason+="\r\nAutomatic film grain probe failed: "+ex.Message;}
                }
                // Do not cache transient timeouts or execution failures; capability snapshots
                // retain the report under the existing hardware cache lifetime.
                if(ok)cache[stamp]=target.Clone();
            }
        }
    }
}
