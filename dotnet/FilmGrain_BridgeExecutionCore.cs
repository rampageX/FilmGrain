using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace FilmGrainStudioPreview
{
    internal enum BridgeLogStream
    {
        StandardOutput,
        StandardError,
        System
    }

    // Assigned by the production plan, never inferred from log text or bitrate.
    internal enum BridgeTelemetrySource { None, Muxed, VideoPackets, Nvenc, RifeDirect }

    internal sealed class BridgeLogLineEventArgs : EventArgs
    {
        public BridgeLogStream Stream { get; private set; }
        public string Line { get; private set; }

        internal BridgeExecutionStage TelemetryStage { get; private set; }
        internal bool StartsStage { get; private set; }

        public BridgeLogLineEventArgs(BridgeLogStream stream, string line) : this(stream, line, null, false) { }

        public BridgeLogLineEventArgs(BridgeLogStream stream, string line, BridgeExecutionStage telemetryStage, bool startsStage)
        {
            Stream = stream;
            Line = line ?? "";
            TelemetryStage = telemetryStage;
            StartsStage = startsStage;
        }
    }

    internal sealed class BridgeProgressEventArgs : EventArgs
    {
        public bool HasProgress { get; private set; }
        public int ProgressPermille { get; private set; }
        public bool HasMetrics { get; private set; }
        public string FpsText { get; private set; }
        public string SpeedText { get; private set; }
        public string EtaText { get; private set; }
        public bool HasStage { get; private set; }
        public int StageCurrent { get; private set; }
        public int StageTotal { get; private set; }
        public string StageText { get; private set; }

        public BridgeProgressEventArgs(bool hasProgress, int progressPermille, bool hasMetrics, string fpsText, string speedText, string etaText, bool hasStage, int stageCurrent, int stageTotal, string stageText)
        {
            HasProgress = hasProgress;
            ProgressPermille = progressPermille;
            HasMetrics = hasMetrics;
            FpsText = fpsText ?? "";
            SpeedText = speedText ?? "";
            EtaText = etaText ?? "";
            HasStage = hasStage;
            StageCurrent = stageCurrent;
            StageTotal = stageTotal;
            StageText = stageText ?? "";
        }
    }

    // NVEncC on a pipe has no input frame total, so its consumer omits % and ETA.
    // Both progress and the monitor use only encoder records, never raw VFG producer records.
    internal sealed class NvencEnhancementProgress
    {
        internal double Frames, Fps, Kbps, Percent;
        internal string FpsText, Eta;
        internal bool Finished;
        internal static NvencEnhancementProgress Parse(string line)
        {
            if (string.IsNullOrEmpty(line)) return null;
            var m = Regex.Match(line, @"^\s*(?:(?<done>encoded)\s+|\[(?<percent>\d+(?:\.\d+)?)%\]\s*)?(?<frames>\d+)(?:/\d+)? frames[:,]\s*(?<fps>\d+(?:\.\d+)?) fps,\s*(?<kbps>\d+(?:\.\d+)?) kbps(?:.*?, remain (?<eta>\d+:\d{2}:\d{2}))?");
            if (!m.Success) return null;
            double percent;
            return new NvencEnhancementProgress {
                Frames = double.Parse(m.Groups["frames"].Value, CultureInfo.InvariantCulture),
                Fps = double.Parse(m.Groups["fps"].Value, CultureInfo.InvariantCulture),
                FpsText = m.Groups["fps"].Value,
                Kbps = double.Parse(m.Groups["kbps"].Value, CultureInfo.InvariantCulture),
                Percent = double.TryParse(m.Groups["percent"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out percent) ? percent : -1,
                Eta = m.Groups["eta"].Value, Finished = m.Groups["done"].Success
            };
        }
        internal double Position(double outputFps)
        {
            return outputFps > 0 && !double.IsInfinity(outputFps) ? Frames / outputFps : -1;
        }
        internal BridgeProgressEventArgs Progress(double duration, double outputFps)
        {
            double position = Position(outputFps);
            bool hasProgress = Finished || Percent >= 0 || (duration > 0 && position >= 0);
            double percent = Finished ? 100 : Percent >= 0 ? Percent :
                hasProgress ? Math.Min(99.9, position / duration * 100) : 0;
            string eta = Finished ? "00:00:00" : Eta;
            if (eta.Length == 0 && duration > 0 && position >= 0 && Fps > 0)
            {
                double remaining = Math.Max(0, duration - position) * outputFps / Fps;
                if (remaining < TimeSpan.MaxValue.TotalSeconds)
                {
                    var time = TimeSpan.FromSeconds(remaining);
                    eta = ((long)time.TotalHours).ToString("00", CultureInfo.InvariantCulture) + time.ToString(@"\:mm\:ss");
                }
            }
            return new BridgeProgressEventArgs(hasProgress, (int)Math.Min(1000, Math.Round(percent * 10)),
                true, FpsText, TrueHdrCore.Speed(FpsText, outputFps), eta, false, 0, 0, "");
        }
    }

    // Only flag high-cost paths that the selected runtime graph actually executes.
    // A single software film border, a normal hwdownload, or optional software decode
    // alone do not predict a significant FPS regression.
    internal static class CpuRouteStageAlertCore
    {
        internal const string Marker = "[CPU警示] ";

        internal static string Describe(BridgeExecutionRequest request, BridgeExecutionStage stage, string preparationNotice)
        {
            if (stage == null) return "";
            string arguments = stage.DirectArguments ?? "";
            string producer = stage.PipeProducerArguments ?? "";
            string filter = "";
            var tokens = HardwareDecodeCore.SplitArguments(arguments);
            for (int i = 0; i + 1 < tokens.Count; i++)
            {
                if (tokens[i] == "-filter_complex" || tokens[i] == "-vf" || tokens[i] == "-filter:v" || tokens[i] == "-filter:v:0")
                    filter += ";" + tokens[i + 1];
            }

            var warnings = new List<string>();
            bool cpuBorder = filter.IndexOf("[fgsfilm_canvas]", StringComparison.Ordinal) >= 0;
            bool gpuToCpu = filter.IndexOf("hwdownload", StringComparison.Ordinal) >= 0;
            bool gpuGrain = filter.IndexOf("blend_vulkan=", StringComparison.Ordinal) >= 0 ||
                filter.IndexOf("custom_shader_path=", StringComparison.Ordinal) >= 0;
            bool digitalGrain = filter.IndexOf("noise=c0s=100", StringComparison.Ordinal) >= 0 &&
                filter.IndexOf("deflate=", StringComparison.Ordinal) >= 0;

            // Proven severe regression: Vulkan grain + software border used to drop 160+ to 15 FPS.
            if (cpuBorder && gpuToCpu && gpuGrain)
                warnings.Add("GPU 颗粒→CPU 边框（高开销）");
            else if (cpuBorder && digitalGrain)
                warnings.Add("数字颗粒＋CPU 边框（高开销）");

            // CPU full-frame operations are independently expensive on HD/4K video.
            // Match the actual filter, not a stale fallback notice or requested option.
            if (filter.IndexOf("bilateral=sigmaS=", StringComparison.Ordinal) >= 0)
                warnings.Add("CPU Bilateral 滤波（高开销）");
            if (filter.IndexOf("tonemap=tonemap=", StringComparison.Ordinal) >= 0 &&
                filter.IndexOf("format=gbrpf32le", StringComparison.Ordinal) >= 0)
                warnings.Add("HDR CPU 色调映射（高开销）");

            // OpenSVPFlow CPU10 is a deliberate renderer selection, not a silent fallback.
            // Warn about its CPU frame-render cost without claiming GPU failed.
            if (producer.IndexOf("hdr10=1", StringComparison.OrdinalIgnoreCase) >= 0 &&
                producer.IndexOf("hdr_backend=CPU10", StringComparison.OrdinalIgnoreCase) >= 0)
                warnings.Add("OpenSVP HDR CPU10（高开销）");

            return string.Join(" / ", warnings.ToArray());
        }
    }

    internal sealed class BridgeExecutionStage
    {
        internal BridgeTelemetrySource TelemetrySource { get; set; }
        internal string SpecialFfmpegReason { get; set; }
        internal bool RejectMatroskaTimestampJump { get; set; }
        internal bool RejectNonMonotonicDts { get; set; }
        public Func<string> BeforeRunPreparation { get; set; }
        internal Action PreparedObserver { get; set; }
        internal Func<Func<bool>, string> PrepareWithCancellation { get; set; }
        public Func<bool> ShouldRun { get; set; }
        public IList<string> FrucArguments { get; set; }
        internal int FrucPlateDirectRoute { get; set; }
        public string FrucProbePath { get; set; }
        public string FrucTimelineReferenceInput { get; set; }
        public string PipeProducerPath { get; set; }
        public string PipeProducerArguments { get; set; }
        internal string PipeInputArguments { get; set; }
        internal List<string> PipeClockEvidence { get; set; }
        internal double? PipeDisplayedOrigin { get; set; }
        internal Func<double> ExactRemuxDisplayedOrigin { get; set; }
        internal bool SharedEncodedRemuxTimeline { get; set; }
        internal IList<string> OriginalArguments { get; set; }
        internal bool OrdinaryTimelineBound { get; set; }
        public string ToolPath { get; set; }
        public string WorkingDirectory { get; set; }
        public string DirectArguments { get; set; }
        public double ProgressDurationSeconds { get; set; }
        public int StageCurrent { get; set; }
        public int StageTotal { get; set; }
        public string StageText { get; set; }
    }

    internal sealed class BridgeExecutionRequest
    {
        internal volatile OutputPreviewSample PreviewSample;
        internal volatile OutputPreviewStage PreviewStage;
        internal bool SkipPreviewSpool;
        internal bool IsClipPreview;
        internal IDictionary<string,string> HistoryEnvironment;
        internal double TrueHdrSourceFps;
        internal volatile BridgeExecutionResult PreviewResult;
        internal BridgeExecutionRequest PreviewOwner;
        internal string PreviewOriginal;
        internal string PreviewFinalStagingPath;
        internal readonly object OutputPreviewReadSync = new object();
        internal double PreviewOriginalOffset;
        internal MediaProbeIdentity SourceIdentity;
        internal MediaProbeInfo ZeroCopySource;
        internal string SourceConfigRoot;
        internal TimeSpan PreparationElapsed;
        internal void ValidateSource()
        {
            if(SourceIdentity==null)return;
            var cfg=new FgsConfig(SourceConfigRoot,null);cfg.Load();
            if(!SourceIdentity.IsCurrent(SourceIdentity.Input,Path.Combine(cfg.Get("FFMPEG_DIR"),"ffprobe.exe")))
                throw new InvalidOperationException("Input or FFprobe changed; reselect and probe again: "+SourceIdentity.Input);
        }
        internal bool SuppressSourceAv1Grain { get; set; }
        internal bool PixelGrainHdr { get; set; }
        internal SvtHdr10Proof Hdr10Proof { get; set; }
        internal IList<string> PixelGrainEncodeArguments { get; set; }
        internal string PixelGrainFullFilter { get; set; }
        internal string PixelGrainCleanFilter { get; set; }
        public string ExecutionNotice { get; set; }
        internal Func<Func<bool>, BridgeExecutionRequest> ContinueAfterStages { get; set; }
        internal IList<string> TemporaryDirectories { get; set; }
        internal string RifeOwnedWorkDirectory { get; set; }
        public bool LogStageTimings { get; set; }
        public string ToolPath { get; set; }
        public string WorkingDirectory { get; set; }
        public IList<string> InputFiles { get; set; }
        public IDictionary<string, string> Environment { get; set; }
        public bool DirectProcess { get; set; }
        public string DirectArguments { get; set; }
        public IList<BridgeExecutionStage> DirectStages { get; set; }
        public IList<string> OutputFiles { get; set; }
        public IList<string> TemporaryFiles { get; set; }
        public Func<string> PostRunValidation { get; set; }
        internal Func<Func<bool>,string> PostRunClockValidation { get; set; }
        public Action PostRunCommit { get; set; }
        public double ProgressDurationSeconds { get; set; }
    }

    internal sealed class BridgeExecutionResult
    {
        public int ExitCode { get; private set; }
        public bool Cancelled { get; private set; }
        public TimeSpan TotalElapsed { get; internal set; }
        public Exception Exception { get; private set; }
        public string MediaWarning { get; internal set; }
        public bool HasMediaWarning { get { return !Cancelled && Exception == null && ExitCode == 0 && !string.IsNullOrEmpty(MediaWarning); } }

        public BridgeExecutionResult(int exitCode, bool cancelled, Exception exception)
        {
            ExitCode = exitCode;
            Cancelled = cancelled;
            Exception = exception;
        }
    }

    internal sealed class BridgeExecutionCompletedEventArgs : EventArgs
    {
        public BridgeExecutionResult Result { get; private set; }
        internal TimeSpan? LastItemElapsed;

        public BridgeExecutionCompletedEventArgs(BridgeExecutionResult result)
        {
            Result = result;
        }
    }

    internal static class NativeProcessPolicy
    {
        internal static void ValidateTool(string path)
        {
            if(string.IsNullOrWhiteSpace(path))throw new InvalidOperationException("Native execution tool path is empty.");
            string name=Path.GetFileName(path.Replace('\\','/'));
            if(!string.Equals(Path.GetExtension(name),".exe",StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(".NET execution requires a Native executable; script tool rejected: "+path);
            foreach(string host in new[]{"cmd.exe","powershell.exe","powershell_ise.exe","pwsh.exe","wscript.exe","cscript.exe"})
                if(string.Equals(name,host,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException(".NET execution does not start a script host: "+path);
        }
        internal static void ValidateRequest(BridgeExecutionRequest request)
        {
            if(request==null)throw new ArgumentNullException("request");
            if(!request.DirectProcess)throw new InvalidOperationException(".NET execution requires DirectProcess; Legacy requests are disabled.");
            ValidateTool(request.ToolPath);
            if(request.DirectStages!=null)foreach(var stage in request.DirectStages)
            {
                if(stage==null)throw new InvalidOperationException("Native stage is missing.");
                ValidateTool(stage.ToolPath);
                if(!string.IsNullOrWhiteSpace(stage.PipeProducerPath))ValidateTool(stage.PipeProducerPath);
                if(!string.IsNullOrWhiteSpace(stage.FrucProbePath))ValidateTool(stage.FrucProbePath);
            }
        }
    }

    internal sealed class BridgeExecutionCore : IDisposable
    {
        private readonly object sync = new object();
        private readonly object progressSync = new object();
        private Process activeProcess;
        private Process activePipeProducer;
        private BridgeExecutionRequest activeRequest;
        private Thread workerThread;
        private volatile bool cancelRequested;
        private bool disposed;
        private double currentDurationSeconds;
        private bool currentDurationLocked;
        private string progressFpsText = "";
        private string progressOutTimeText = "";
        private string progressSpeedText = "";
        private int currentStage;
        private int currentStageTotal;
        private string currentStageText = "";
        private bool rifeWarming;
        private string previewStageOutput;
        private string previewSpoolDirectory;

        public event EventHandler<BridgeLogLineEventArgs> LogLine;
        public event EventHandler<BridgeProgressEventArgs> ProgressChanged;
        public event EventHandler<BridgeExecutionCompletedEventArgs> Completed;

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

        public void Start(BridgeExecutionRequest request)
        {
            NativeProcessPolicy.ValidateRequest(request);
            request.ValidateSource();
            if (request.DirectStages != null && request.DirectStages.Count > 0)
            {
                foreach (BridgeExecutionStage stage in request.DirectStages)
                {
                    if (stage == null || string.IsNullOrWhiteSpace(stage.ToolPath)) throw new ArgumentException("Direct stage ToolPath is required.", "request");
                    if (!File.Exists(stage.ToolPath)) throw new FileNotFoundException("Direct stage execution tool was not found.", stage.ToolPath);
                }
            }
            else
            {
                if (string.IsNullOrWhiteSpace(request.ToolPath)) throw new ArgumentException("ToolPath is required.", "request");
                if (!File.Exists(request.ToolPath)) throw new FileNotFoundException("Bridge execution tool was not found.", request.ToolPath);
            }
            if (request.InputFiles == null || request.InputFiles.Count == 0) throw new ArgumentException("At least one input file is required.", "request");

            lock (sync)
            {
                if (disposed) throw new ObjectDisposedException("BridgeExecutionCore");
                if (activeProcess != null || (workerThread != null && workerThread.IsAlive)) throw new InvalidOperationException("A Bridge process is already running.");
                cancelRequested = false;
                activeRequest = request;
                ResetProgressState(request.ProgressDurationSeconds);
                workerThread = new Thread(new ThreadStart(delegate { RunWorker(request); }));
                workerThread.IsBackground = true;
                workerThread.Name = "FGS Bridge Execution";
                workerThread.Start();
            }
        }

        public void Cancel()
        {
            cancelRequested = true;
            // The execution worker observes this flag while polling process exit.
            // Never wait for a GPU process or process-tree termination on the UI thread.
        }

        private void StopProcessTree(Process process)
        {
            if (process == null) return;
            try
            {
                if (process.HasExited) return;
                int pid = process.Id;
                RaiseLog(BridgeLogStream.System, "[Cancel] stopping process tree PID " + pid);
                if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                {
                    // vspipe.exe in a Python environment may be a launcher. Killing only
                    // the launcher leaves its child holding the redirected pipe open.
                    using (var killer = new Process())
                    {
                        killer.StartInfo = new ProcessStartInfo {
                            FileName=Path.Combine(Environment.SystemDirectory,"taskkill.exe"),
                            Arguments="/PID " + pid.ToString(CultureInfo.InvariantCulture) + " /T /F",
                            UseShellExecute=false, CreateNoWindow=true
                        };
                        if (killer.Start() && !killer.WaitForExit(5000))
                            try { killer.Kill(); } catch { }
                    }
                }
                if (!process.HasExited) process.Kill();
            }
            catch (Exception ex)
            {
                try { if (!process.HasExited) process.Kill(); } catch { }
                RaiseLog(BridgeLogStream.System, "[Cancel] process stop: " + ex.Message);
            }
        }

        private void WaitForNativeExit(Process process, Process producer)
        {
            while (!process.WaitForExit(100))
            {
                if (!cancelRequested) continue;
                StopProcessTree(producer);
                StopProcessTree(process);
                if (!process.WaitForExit(5000))
                    throw new IOException("Cancelled process did not exit within 5 seconds.");
                return;
            }
        }

        // Every binary streaming graph needs concurrent failure observation.
        // A blocking downstream read does not prove that upstream is alive.
        // Keep the existing Deblock diagnostics and apply the same fail-fast
        // supervision to two- and three-process production routes.
        private void WaitForPipelineExit(Process encoder, Process producer, Process input, bool deblockPipeline, Func<Exception> pipeFailure)
        {
            var processes = new[] { input, producer, encoder };
            string pipeline = deblockPipeline ? "Deblock" : "Native pipe";
            var labels = new[] { "decoder", deblockPipeline ? "worker" : "producer", "encoder" };
            for (;;)
            {
                if (cancelRequested)
                {
                    foreach (var p in processes) StopProcessTree(p);
                    foreach (var p in processes)
                        if (p != null && !p.WaitForExit(5000)) throw new IOException("Cancelled " + pipeline + " process did not exit within 5 seconds.");
                    return;
                }
                bool complete = true;
                for (int i = 0; i < processes.Length; i++)
                {
                    var p = processes[i];
                    if (p == null) continue;
                    if (!p.HasExited) { complete = false; continue; }
                    if (p.ExitCode != 0)
                        throw new IOException(pipeline + " " + labels[i] + " failed, exit code " + p.ExitCode.ToString(CultureInfo.InvariantCulture));
                }
                var failure = pipeFailure();
                if (failure != null) throw new IOException(pipeline + " stream failed.", failure);
                if (complete) return;
                Thread.Sleep(50);
            }
        }

        private void DrainProcessOutput(Func<bool> closed)
        {
            var timer=Stopwatch.StartNew();
            while (!closed())
            {
                if (cancelRequested) return;
                if (timer.ElapsedMilliseconds > 5000)
                    throw new IOException("Process exited but redirected log streams did not close within 5 seconds.");
                Thread.Sleep(25);
            }
        }

        private void RunWorker(BridgeExecutionRequest request)
        {
            var totalTimer=Stopwatch.StartNew();
            TimeSpan preparationElapsed=request.PreparationElapsed;
            int exitCode = -1;
            Exception failure = null;
            bool outputCommitted = false;
            var mediaDiagnostic = new MediaDecodeDiagnostic();
            double livePreviewSeconds = 0;
            List<BridgeExecutionRequest> previewOwners = new List<BridgeExecutionRequest>();
            var timelineScope=SharedInputTimelineCore.BeginScope();
            try
            {
            runPreparedRequest:
                request.ValidateSource();
                if (!string.IsNullOrEmpty(request.ExecutionNotice)) RaiseLog(BridgeLogStream.System,request.ExecutionNotice);
                if (request.DirectStages != null && request.DirectStages.Count > 0)
                {
                    foreach (BridgeExecutionStage stage in request.DirectStages)
                    {
                        if (cancelRequested) break;
                        request.ValidateSource();
                        if(!string.IsNullOrWhiteSpace(stage.SpecialFfmpegReason)||Path.GetFileName(stage.ToolPath).Equals("ffmpeg.exe",StringComparison.OrdinalIgnoreCase))
                            RaiseLog(BridgeLogStream.System,DescribeFfmpeg(stage.ToolPath,stage.SpecialFfmpegReason));
                        if (stage.PrepareWithCancellation != null)
                        {
                            RaiseLog(BridgeLogStream.System, stage.PrepareWithCancellation(delegate { return cancelRequested; }));
                            if (cancelRequested) break;
                        }
                        string preparationNotice = "";
                        if (stage.BeforeRunPreparation != null)
                        {
                            RaiseProgress(new BridgeProgressEventArgs(false, 0, false, "", "", "", true,
                                stage.StageCurrent, stage.StageTotal, stage.StageText + " / shared timeline preparation"));
                            preparationNotice = stage.BeforeRunPreparation();
                            RaiseLog(BridgeLogStream.System, preparationNotice);
                            if (cancelRequested) break;
                        }
                        if (stage.ShouldRun != null && !stage.ShouldRun()) continue;
                        Stopwatch stageTimer = request.LogStageTimings ? Stopwatch.StartNew() : null;
                        if (stage.FrucArguments != null)
                        {
                            RaiseProgress(new BridgeProgressEventArgs(false, 0, false, "", "", "", true,
                                stage.StageCurrent, stage.StageTotal, "FRUC shared timestamp preparation"));
                            RaiseLog(BridgeLogStream.System, "[FRUC] preparing shared input timeline");
                            RaiseLog(BridgeLogStream.System, SharedFrucCore.PrepareStage(stage));
                            if (cancelRequested) break;
                        }
                        if(stage.PreparedObserver!=null)stage.PreparedObserver();
                        if(cancelRequested)break;
                        string cpuRouteWarning = CpuRouteStageAlertCore.Describe(request, stage, preparationNotice);
                        if (cpuRouteWarning.Length > 0 && !stage.StageText.StartsWith(CpuRouteStageAlertCore.Marker, StringComparison.Ordinal))
                            stage.StageText = CpuRouteStageAlertCore.Marker + cpuRouteWarning + " · " + stage.StageText;
                        PrepareStageProgress(stage);
                        string stageMode;
                        string stagePrefix = request.Environment != null && request.Environment.TryGetValue("FG_MODE", out stageMode) ? stageMode + " step " : "Native step ";
                        RaiseLog(BridgeLogStream.System, stagePrefix + stage.StageCurrent.ToString(CultureInfo.InvariantCulture) + "/" + stage.StageTotal.ToString(CultureInfo.InvariantCulture) + " - " + (stage.StageText ?? ""));
                        request.ValidateSource();
                        exitCode = string.IsNullOrEmpty(stage.PipeProducerPath)
                            ? RunProcess(BuildStartInfo(request, stage), stage.ToolPath, out failure, mediaDiagnostic, stage.RejectMatroskaTimestampJump, stage.RejectNonMonotonicDts, stage)
                            : RunPipedProcess(request, stage, out failure);
                        if (stageTimer != null) RaiseLog(BridgeLogStream.System, (request.Environment != null && request.Environment.ContainsKey("FG_MODE") && request.Environment["FG_MODE"] == "AV1BAKE" ? "[AV1 Bake]" : "[AV1 Copy]") + " stage_seconds=" + stageTimer.Elapsed.TotalSeconds.ToString("0.000", CultureInfo.InvariantCulture) + " stage=" + stage.StageText);
                        if (failure != null || exitCode != 0 || cancelRequested) break;
                    }
                    if (cancelRequested && exitCode == 0) exitCode = -1;
                }
                else
                {
                    if(Path.GetFileName(request.ToolPath).Equals("ffmpeg.exe",StringComparison.OrdinalIgnoreCase))
                        RaiseLog(BridgeLogStream.System,DescribeFfmpeg(request.ToolPath,null));
                    exitCode = RunProcess(BuildStartInfo(request, null), request.ToolPath, out failure, mediaDiagnostic);
                }
                if (!cancelRequested && exitCode == 0 && failure == null && request.ContinueAfterStages != null)
                {
                    request.ValidateSource();
                    previewOwners.Add(request);
                    BridgeExecutionRequest next = request.ContinueAfterStages(delegate { return cancelRequested; });
                    if (next == null) throw new InvalidOperationException("Preview preparation returned no request");
                    request = next;
                    request.PreviewOwner=previewOwners[0];
                    request.SkipPreviewSpool=request.SkipPreviewSpool||request.PreviewOwner.SkipPreviewSpool;
                    NativeProcessPolicy.ValidateRequest(request);
                    lock (sync) { activeRequest = request; }
                    ResetProgressState(request.ProgressDurationSeconds);
                    if (!cancelRequested) goto runPreparedRequest;
                }
                if (!cancelRequested && exitCode == 0 && failure == null)
                    ValidateOutputFiles(string.IsNullOrEmpty(request.PreviewFinalStagingPath)
                        ? request.OutputFiles : new[] { request.PreviewFinalStagingPath });
                if (!cancelRequested && exitCode == 0 && failure == null && request.PostRunValidation != null)
                {
                    RaiseProgress(new BridgeProgressEventArgs(false, 0, false, "", "", "", true,
                        currentStage > 0 ? currentStage : 1, currentStageTotal > 0 ? currentStageTotal : 1, "Post-run validation"));
                    string validationError = request.PostRunValidation();
                    if (!string.IsNullOrEmpty(validationError)) throw new InvalidDataException(validationError);
                    RaiseLog(BridgeLogStream.System, "Post-run validation passed");
                }
                if(!cancelRequested&&exitCode==0&&failure==null&&request.PostRunClockValidation!=null)
                {
                    RaiseProgress(new BridgeProgressEventArgs(false,0,false,"","","",true,
                        currentStage>0?currentStage:1,currentStageTotal>0?currentStageTotal:1,"Final compressed video clock validation"));
                    string proof=request.PostRunClockValidation(delegate{return cancelRequested;});
                    if(!cancelRequested)RaiseLog(BridgeLogStream.System,proof);
                }
                if (!cancelRequested && exitCode == 0 && failure == null && request.PostRunCommit != null)
                {
                    var owner = request.PreviewOwner ?? request;
                    var liveSample = owner.PreviewSample;
                    if (liveSample != null) livePreviewSeconds = liveSample.Seconds;
                    owner.PreviewSample = null;
                    lock (request.OutputPreviewReadSync)
                    {
                        if (!cancelRequested)
                        {
                            request.PostRunCommit();
                            outputCommitted = true;
                            ValidateOutputFiles(request.OutputFiles);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                failure = ex;
                if(exitCode==0)exitCode=-1;
                RaiseLog(BridgeLogStream.System, "exception: " + ex.Message);
            }
            finally
            {
                RaiseLog(BridgeLogStream.System,timelineScope.Summary);
                timelineScope.Dispose();
                bool cancelled = !outputCommitted && cancelRequested;
                bool failedRun = cancelled || exitCode != 0 || failure != null;
                var failedOutputs = string.IsNullOrEmpty(request.PreviewFinalStagingPath)
                    ? request.OutputFiles : new[] { request.PreviewFinalStagingPath };
                bool keepFailedOutputs = failedRun && !cancelled &&
                    string.Equals(Environment.GetEnvironmentVariable("FGS_KEEP_FAILED_OUTPUTS"), "1", StringComparison.OrdinalIgnoreCase);
                if (failedRun && !outputCommitted && failedOutputs != null)
                {
                    if (keepFailedOutputs)
                    {
                        foreach (string outputFile in failedOutputs)
                        {
                            if (!string.IsNullOrWhiteSpace(outputFile) && File.Exists(outputFile))
                                RaiseLog(BridgeLogStream.System, "diagnostic output retention enabled; preserved failed output: " + outputFile);
                        }
                    }
                    else foreach (string outputFile in failedOutputs)
                    {
                        if (string.IsNullOrWhiteSpace(outputFile)) continue;
                        for (int attempt = 0; attempt < 20 && File.Exists(outputFile); attempt++)
                        {
                            try { File.Delete(outputFile); }
                            catch (IOException) { if (attempt < 19) Thread.Sleep(100); }
                            catch (UnauthorizedAccessException) { break; }
                            catch (Exception ex) { RaiseLog(BridgeLogStream.System, "output cleanup error: " + ex.Message); break; }
                        }
                        if (File.Exists(outputFile)) RaiseLog(BridgeLogStream.System, "output cleanup warning: could not remove " + outputFile);
                    }
                }
                var previewOwner=previewOwners.Count==0?request:previewOwners[0];
                string previewOutput=request.OutputFiles==null?null:request.OutputFiles.FirstOrDefault();
                if(!failedRun && !string.IsNullOrEmpty(previewOutput))
                {
                    double seconds=request.PreviewSample==null?livePreviewSeconds:request.PreviewSample.Seconds;
                    if(seconds<=0 && request.ProgressDurationSeconds>0)seconds=Math.Min(10,request.ProgressDurationSeconds/2);
                    previewOwner.PreviewSample=new OutputPreviewSample(request,previewOutput,seconds,true);
                }
                DeletePreviewSpool();
                if(!string.IsNullOrEmpty(request.RifeOwnedWorkDirectory))
                {
                    var rifeReports=new List<string>{request.RifeOwnedWorkDirectory};
                    try {if(Directory.Exists(request.RifeOwnedWorkDirectory))rifeReports.AddRange(Directory.GetDirectories(request.RifeOwnedWorkDirectory,"ipc-*"));}
                    catch(Exception ex){RaiseLog(BridgeLogStream.System,"[RIFE diagnostic] "+ex.Message);}
                    foreach(string report in rifeReports)
                    foreach(string name in new[]{"Decode.log","EncodedRemux.log","Launcher.log","Stage.log","Metrics.txt","GPU.log"})
                    {
                        try
                        {
                            string path=Path.Combine(report,name);
                            if(!File.Exists(path))continue;
                            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                            {
                                if(file.Length>65536)file.Seek(-65536,SeekOrigin.End);
                                using(var reader=new StreamReader(file))RaiseLog(BridgeLogStream.System,"[RIFE "+name+"] "+reader.ReadToEnd());
                            }
                        }
                        catch(Exception ex){RaiseLog(BridgeLogStream.System,"[RIFE diagnostic] "+ex.Message);}
                    }
                }
                CleanupTemporaryFilesWithLog(request,delegate(string line){RaiseLog(BridgeLogStream.System,line);});
                foreach (BridgeExecutionRequest owner in previewOwners) CleanupTemporaryFilesWithLog(owner,delegate(string line){RaiseLog(BridgeLogStream.System,line);});

                lock (sync)
                {
                    activeProcess = null;
                    activeRequest = null;
                    workerThread = null;
                }
                totalTimer.Stop();
                var result=new BridgeExecutionResult(exitCode, cancelled, failure) { TotalElapsed=preparationElapsed+totalTimer.Elapsed, MediaWarning=mediaDiagnostic.First };
                if(result.HasMediaWarning) RaiseLog(BridgeLogStream.System,"[Media warning] FFmpeg reported damaged NAL units; output retained, not a clean success. First diagnostic: "+result.MediaWarning);
                previewOwner.PreviewResult=result;
                RaiseCompleted(result);
            }
        }

        // Restrict classification to verified FFmpeg H.264/HEVC decoder diagnostics.
        private sealed class MediaDecodeDiagnostic
        {
            internal string First;
            internal void Observe(string line)
            {
                if (Regex.IsMatch(line, @"^\s*\[(h264|hevc) @ [^\]]+\]\s*(Invalid NAL unit size\b|Error splitting the input into NAL units\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    Interlocked.CompareExchange(ref First,line,null);
            }
        }

        private const string MatroskaTimestampJump = "Starting new cluster due to backward timestamp jump";

        private int RunProcess(ProcessStartInfo psi, string toolPath, out Exception failure, MediaDecodeDiagnostic mediaDiagnostic, bool rejectMatroskaTimestampJump = false, bool rejectNonMonotonicDts = false, BridgeExecutionStage telemetryStage = null)
        {
            failure = null;
            Process process = null;
            int exitCode = -1;
            int outputClosed=0, errorClosed=0;
            string timestampJump = null;
            bool isFfmpeg=Path.GetFileName(toolPath).Equals("ffmpeg.exe",StringComparison.OrdinalIgnoreCase);
            try
            {
                process = new Process();
                process.StartInfo = psi;
                process.EnableRaisingEvents = false;
                process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data == null) Interlocked.Exchange(ref outputClosed,1);
                    else
                    {
                        RaiseLog(BridgeLogStream.StandardOutput, e.Data, telemetryStage);
                        HandleProcessLine(e.Data);
                    }
                };
                process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data == null) Interlocked.Exchange(ref errorClosed,1);
                    else
                    {
                        RaiseLog(BridgeLogStream.StandardError, e.Data, telemetryStage);
                        if(isFfmpeg)mediaDiagnostic.Observe(e.Data);
                        if ((rejectMatroskaTimestampJump &&
                            e.Data.IndexOf(MatroskaTimestampJump, StringComparison.OrdinalIgnoreCase) >= 0) ||
                            (rejectNonMonotonicDts && e.Data.IndexOf("Non-monotonic DTS",StringComparison.OrdinalIgnoreCase)>=0))
                            Interlocked.CompareExchange(ref timestampJump, e.Data, null);
                        HandleProcessLine(e.Data);
                    }
                };

                lock (sync)
                {
                    if (disposed) throw new ObjectDisposedException("BridgeExecutionCore");
                    activeProcess = process;
                }

                if (psi.Arguments.IndexOf("vulkan=", StringComparison.OrdinalIgnoreCase) >= 0)
                    RaiseLog(BridgeLogStream.System, "[GPU] requested Vulkan adapter=" + VulkanDevicePolicy.DeviceName + "; no implicit adapter-zero fallback");
                RaiseLog(BridgeLogStream.System, "[Process] cwd=" + psi.WorkingDirectory);
                RaiseLog(BridgeLogStream.System, "[Process] args=" + psi.Arguments);
                RaiseLog(BridgeLogStream.System, "starting: " + psi.FileName);
                if (!process.Start()) throw new InvalidOperationException("Process.Start returned false.");
                RaiseLog(BridgeLogStream.System, "PID " + process.Id.ToString(CultureInfo.InvariantCulture));
                RaiseTelemetryStageStart(telemetryStage);
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                WaitForNativeExit(process,null);
                DrainProcessOutput(delegate { return Thread.VolatileRead(ref outputClosed)!=0 && Thread.VolatileRead(ref errorClosed)!=0; });
                exitCode = process.ExitCode;
                RaiseLog(BridgeLogStream.System, "[Process] exit=" + exitCode.ToString(CultureInfo.InvariantCulture));
                if (exitCode == 0 && !cancelRequested && timestampJump != null)
                {
                    exitCode = -1;
                    throw new InvalidDataException((rejectNonMonotonicDts?"Preview stream-copy DTS rejected: ":"MKV mux rejected: ") + timestampJump);
                }
            }
            catch (Exception ex)
            {
                failure = ex;
                RaiseLog(BridgeLogStream.System, "exception: " + ex.Message);
            }
            finally
            {
                if (process != null)
                {
                    StopProcessTree(process);
                    try { process.WaitForExit(5000); } catch { }
                    try { process.CancelOutputRead(); } catch { }
                    try { process.CancelErrorRead(); } catch { }
                    lock (sync)
                    {
                        if (object.ReferenceEquals(activeProcess, process)) activeProcess = null;
                    }
                    process.Dispose();
                }
            }
            return exitCode;
        }

        // Binary producer stream: never use cmd.exe or line-based stdout reading here.
        private int RunPipedProcess(BridgeExecutionRequest request, BridgeExecutionStage stage, out Exception failure)
        {
            failure = null;
            Process producer = null, encoder = null, input = null;
            Exception copyFailure = null;
            Thread copyThread = null, inputThread = null;
            Exception inputFailure = null;
            int producerErrorClosed=0,encoderOutputClosed=0,encoderErrorClosed=0;
            string timestampJump = null;
            try
            {
                NativeProcessPolicy.ValidateTool(stage.PipeProducerPath);
                ProcessStartInfo sourceInfo = new ProcessStartInfo();
                sourceInfo.FileName = stage.PipeProducerPath;
                sourceInfo.Arguments = stage.PipeProducerArguments;
                sourceInfo.WorkingDirectory = stage.WorkingDirectory;
                sourceInfo.UseShellExecute = false;
                sourceInfo.CreateNoWindow = true;
                sourceInfo.RedirectStandardOutput = true;
                sourceInfo.RedirectStandardError = true;
                if (request.Environment != null)
                    foreach (KeyValuePair<string,string> pair in request.Environment)
                        SetEnvironmentVariable(sourceInfo.EnvironmentVariables, pair.Key, pair.Value ?? "");
                sourceInfo.RedirectStandardInput = !string.IsNullOrEmpty(stage.PipeInputArguments);
                bool deblockPipeline = Path.GetFileName(sourceInfo.FileName).Equals("FgsDeblock.exe", StringComparison.OrdinalIgnoreCase);
                // On .NET Framework Process.Start constructs an autoflushed
                // StreamWriter using Console.InputEncoding. A UTF-8 BOM can
                // already be sent before the binary BaseStream is accessed.
                // Normalize BOM-emitting UTF-8 for every binary pipe, before
                // starting any subprocess. Preserve the console code page.
                if (Console.InputEncoding.GetPreamble().Length != 0)
                {
                    if (Console.InputEncoding.CodePage != 65001)
                        throw new IOException("Native binary pipe cannot use a BOM-emitting console input encoding.");
                    Console.InputEncoding = new System.Text.UTF8Encoding(false);
                    if (Console.InputEncoding.GetPreamble().Length != 0)
                        throw new IOException("Native binary pipe could not disable the console input BOM.");
                }
                producer = new Process(); producer.StartInfo = sourceInfo;
                encoder = new Process(); encoder.StartInfo = BuildStartInfo(request, stage);
                encoder.StartInfo.RedirectStandardInput = true;
                var clockLines=stage.PipeClockEvidence;
                if(clockLines!=null)clockLines.Clear();
                producer.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    if(e.Data==null)Interlocked.Exchange(ref producerErrorClosed,1);
                    else
                    {
                        if(clockLines!=null&&(e.Data.StartsWith("ECHO_CLOCK ",StringComparison.Ordinal)||e.Data.StartsWith("ECHO_STATS=",StringComparison.Ordinal)))
                            lock(clockLines){if(clockLines.Count<4)clockLines.Add(e.Data);}
                        RaiseLog(BridgeLogStream.StandardError,"[pipe producer] "+e.Data);
                    }
                };
                encoder.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                { if (e.Data == null) Interlocked.Exchange(ref encoderOutputClosed,1); else { RaiseLog(BridgeLogStream.StandardOutput, e.Data, stage); HandleProcessLine(e.Data); } };
                encoder.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data == null) Interlocked.Exchange(ref encoderErrorClosed,1);
                    else
                    {
                        RaiseLog(BridgeLogStream.StandardError, e.Data, stage);
                        if (stage.RejectMatroskaTimestampJump &&
                            e.Data.IndexOf(MatroskaTimestampJump, StringComparison.OrdinalIgnoreCase) >= 0)
                            Interlocked.CompareExchange(ref timestampJump, e.Data, null);
                        HandleProcessLine(e.Data);
                    }
                };
                lock (sync) { activePipeProducer = producer; activeProcess = encoder; }
                RaiseLog(BridgeLogStream.System, "[Process] producer_cwd=" + sourceInfo.WorkingDirectory + " args=" + sourceInfo.Arguments);
                RaiseLog(BridgeLogStream.System, "[Process] encoder_cwd=" + encoder.StartInfo.WorkingDirectory + " args=" + encoder.StartInfo.Arguments);
                RaiseTelemetryStageStart(stage);
                RaiseLog(BridgeLogStream.System, "starting pipe: " + sourceInfo.FileName + " -> " + encoder.StartInfo.FileName);
                if (!encoder.Start()) throw new InvalidOperationException("FFmpeg did not start");
                encoder.BeginOutputReadLine(); encoder.BeginErrorReadLine();
                if (!producer.Start()) throw new InvalidOperationException("Native pipe producer did not start");
                producer.BeginErrorReadLine();
                if (sourceInfo.RedirectStandardInput)
                {
                    var inputInfo = BuildStartInfo(request, stage, stage.PipeInputArguments);
                    input = new Process { StartInfo = inputInfo };
                    input.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    { if (e.Data != null) RaiseLog(BridgeLogStream.StandardError, "[HDR pipe input] " + e.Data); };
                    bool qtgmcPipeline=Path.GetFileName(sourceInfo.FileName).Equals("qtgmc.exe",StringComparison.OrdinalIgnoreCase);
                    string pipeRoute = qtgmcPipeline ? "FFmpeg decode Y4M -> QTGMC (Rust) -> FFmpeg encode" : Path.GetFileName(sourceInfo.FileName).Equals("FgsDeblock.exe",StringComparison.OrdinalIgnoreCase)
                        ? "NVEncC decode NUT -> D3D11 Deblock -> NVEncC"
                        : Path.GetFileName(sourceInfo.FileName).Equals("EchoDropIn.exe",StringComparison.OrdinalIgnoreCase)
                        ? "HDR to SDR Y4M -> EchoFG -> AV1"
                        : sourceInfo.Arguments.Contains("hdr_sdr_pipe=1")
                            ? "HDR to SDR Y4M -> OpenSVPFlow -> AV1" : "HDR to SDR NUT -> NVEncC AI -> AV1";
                    RaiseLog(BridgeLogStream.System, qtgmcPipeline ? "[QTGMC] "+pipeRoute+"; no intermediate workfile. args="+inputInfo.Arguments : deblockPipeline ? "[VideoEnhancement] " + pipeRoute + "; no intermediate workfile. args=" + inputInfo.Arguments : "[R08b] " + pipeRoute + "; no HDR workfile. args=" + inputInfo.Arguments);
                    if (!input.Start()) throw new InvalidOperationException("HDR pipe input did not start");
                    input.BeginErrorReadLine();
                    Process upstream = input, receiver = producer;
                    inputThread = new Thread(delegate()
                    {
                        try { upstream.StandardOutput.BaseStream.CopyTo(receiver.StandardInput.BaseStream); }
                        catch (Exception ex) { Interlocked.CompareExchange(ref inputFailure, ex, null); }
                        finally { try { upstream.StandardOutput.Close(); } catch { } try { receiver.StandardInput.BaseStream.Close(); } catch { } }
                    });
                    inputThread.IsBackground = true;
                    inputThread.Start();
                }
                Process pipeSource = producer, pipeTarget = encoder;
                copyThread = new Thread(delegate()
                {
                    try { pipeSource.StandardOutput.BaseStream.CopyTo(pipeTarget.StandardInput.BaseStream); }
                    catch (Exception ex) { Interlocked.CompareExchange(ref copyFailure, ex, null); }
                    finally { if (pipeSource.StartInfo.RedirectStandardInput) { try { pipeSource.StandardOutput.Close(); } catch { } } try { pipeTarget.StandardInput.BaseStream.Close(); } catch { } }
                });
                copyThread.IsBackground = true; copyThread.Start();
                WaitForPipelineExit(encoder, producer, input, deblockPipeline, delegate {
                    return Interlocked.CompareExchange(ref inputFailure, null, null) ?? Interlocked.CompareExchange(ref copyFailure, null, null);
                });
                if (input != null)
                {
                    if (!inputThread.Join(5000)) throw new IOException("Native pipe input copy thread did not stop.");
                    if (!cancelRequested && inputFailure != null)
                        throw new IOException("Native pipe input stream failed.", inputFailure);
                }
                if (!copyThread.Join(5000)) throw new IOException("Native pipe copy thread did not stop within 5 seconds.");
                DrainProcessOutput(delegate { return Thread.VolatileRead(ref producerErrorClosed)!=0 && Thread.VolatileRead(ref encoderOutputClosed)!=0 && Thread.VolatileRead(ref encoderErrorClosed)!=0; });
                if (!cancelRequested && encoder.ExitCode == 0 && producer.ExitCode != 0)
                    throw new InvalidDataException("Native pipe producer exited with code " + producer.ExitCode.ToString(CultureInfo.InvariantCulture));
                if (!cancelRequested && encoder.ExitCode == 0 && copyFailure != null)
                    throw new IOException("Native pipe stream failed", copyFailure);
                RaiseLog(BridgeLogStream.System, "[Process] encoder_exit=" + encoder.ExitCode + " producer_exit=" + producer.ExitCode);
                if (!cancelRequested && encoder.ExitCode == 0 && timestampJump != null)
                    throw new InvalidDataException("MKV mux rejected: " + timestampJump);
                return encoder.ExitCode;
            }
            catch (Exception ex)
            {
                failure = ex;
                RaiseLog(BridgeLogStream.System, "pipe exception: " + ex.Message);
                // Retain the actual encoder exit status when it already failed.
                // Other upstream/copy failures remain failed execution (-1).
                if (encoder != null)
                    try { if (encoder.HasExited && encoder.ExitCode != 0) return encoder.ExitCode; } catch { }
                return -1;
            }
            finally
            {
                StopProcessTree(input);
                StopProcessTree(producer);
                StopProcessTree(encoder);
                if (input != null) { try { input.WaitForExit(5000); } catch { } try { input.CancelErrorRead(); } catch { } }
                if (inputThread != null && inputThread.IsAlive) inputThread.Join(5000);
                if (input != null) input.Dispose();
                if (producer != null) { try { producer.WaitForExit(5000); } catch { } try { producer.CancelErrorRead(); } catch { } }
                if (encoder != null) { try { encoder.WaitForExit(5000); } catch { } try { encoder.CancelOutputRead(); } catch { } try { encoder.CancelErrorRead(); } catch { } }
                if (copyThread != null && copyThread.IsAlive && !copyThread.Join(5000))
                    RaiseLog(BridgeLogStream.System,"[Cancel] pipe copy still blocked after process termination");
                lock (sync) { if (ReferenceEquals(activePipeProducer, producer)) activePipeProducer = null; if (ReferenceEquals(activeProcess, encoder)) activeProcess = null; }
                if (producer != null) producer.Dispose();
                if (encoder != null) encoder.Dispose();
            }
        }

        private void PrepareStageProgress(BridgeExecutionStage stage)
        {
            int stageCurrent = stage == null ? 0 : stage.StageCurrent;
            int stageTotal = stage == null ? 0 : stage.StageTotal;
            double duration = stage == null ? 0.0 : stage.ProgressDurationSeconds;
            lock (progressSync)
            {
                currentDurationSeconds = duration > 0.0 ? duration : 0.0;
                currentDurationLocked = duration > 0.0;
                progressFpsText = "";
                progressOutTimeText = "";
                progressSpeedText = "";
                currentStage = stageCurrent;
                currentStageTotal = stageTotal;
                currentStageText = stage == null ? "" : (stage.StageText ?? "");
                rifeWarming = false;
            }
            if (stageTotal > 0 && stageCurrent > 0)
            {
                int stagePermille = Math.Max(0, Math.Min(1000, ((stageCurrent - 1) * 1000) / stageTotal));
                RaiseProgress(new BridgeProgressEventArgs(true, stagePermille, false, "", "", "", true, stageCurrent, stageTotal, stage == null ? "" : (stage.StageText ?? "")));
            }
        }

        private void ResetProgressState(double requestedDurationSeconds)
        {
            lock (progressSync)
            {
                currentDurationSeconds = requestedDurationSeconds > 0.0 ? requestedDurationSeconds : 0.0;
                currentDurationLocked = requestedDurationSeconds > 0.0;
                progressFpsText = "";
                progressOutTimeText = "";
                progressSpeedText = "";
                currentStage = 0;
                currentStageTotal = 0;
                currentStageText = ""; rifeWarming = false;
                previewStageOutput=null;
            }
        }

        private void HandleProcessLine(string line)
        {
            if (string.IsNullOrEmpty(line)||line.StartsWith("FGS_VIDEO_PACKET ",StringComparison.Ordinal)) return;

            BridgeProgressEventArgs eventArgs = null;
            lock (progressSync)
            {
                var active = activeRequest;
                string activeMode;
                bool enhancement = active != null && active.Environment != null &&
                    active.Environment.TryGetValue("FG_MODE", out activeMode) && activeMode.StartsWith("TrueHDR ", StringComparison.Ordinal);
                Match inputMatch = Regex.Match(line, @"Input\s*:\s*""([^""]+)""");
                if (!inputMatch.Success)
                    inputMatch = Regex.Match(line, @"^\s*\[\d+\]\s*""([^""]+)""\s*$");
                if (inputMatch.Success && !enhancement)
                {
                    currentDurationSeconds = 0.0;
                    currentDurationLocked = false;
                    progressFpsText = "";
                    progressOutTimeText = "";
                    progressSpeedText = "";
                    currentStage = 0;
                    currentStageTotal = 0;
                }

                Match durationMatch = Regex.Match(line, @"Duration\s*:\s*([0-9.]+)\s*sec", RegexOptions.IgnoreCase);
                if (durationMatch.Success && !enhancement)
                {
                    double durationValue;
                    if (double.TryParse(durationMatch.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out durationValue) && durationValue > 0.0)
                    {
                        currentDurationSeconds = durationValue;
                        currentDurationLocked = true;
                    }
                }
                else if (!currentDurationLocked && !enhancement)
                {
                    Match ffmpegDuration = Regex.Match(line, @"Duration:\s*([0-9]{2}):([0-9]{2}):([0-9]{2}(?:\.[0-9]+)?)", RegexOptions.IgnoreCase);
                    if (ffmpegDuration.Success)
                    {
                        double durationValue;
                        if (TryParseClock(ffmpegDuration.Groups[1].Value, ffmpegDuration.Groups[2].Value, ffmpegDuration.Groups[3].Value, out durationValue) && durationValue > 0.0)
                            currentDurationSeconds = durationValue;
                    }
                }

                Match stageMatch = Regex.Match(line, @"\[(\d+)/(\d+)\]\s*(.+)$");
                if (!stageMatch.Success)
                    stageMatch = Regex.Match(line, @"x264\s+step\s+(\d+)/(\d+)\s*[-:]\s*(.+)$", RegexOptions.IgnoreCase);
                if (stageMatch.Success)
                {
                    int stageCurrent;
                    int stageTotal;
                    if (int.TryParse(stageMatch.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out stageCurrent) &&
                        int.TryParse(stageMatch.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out stageTotal) && stageTotal > 0)
                    {
                        currentStage = Math.Max(1, Math.Min(stageTotal, stageCurrent));
                        currentStageTotal = stageTotal;
                        int stagePermille = Math.Max(0, Math.Min(1000, ((currentStage - 1) * 1000) / currentStageTotal));
                        eventArgs = new BridgeProgressEventArgs(true, stagePermille, false, "", "", "", true, currentStage, currentStageTotal, stageMatch.Groups[3].Value.Trim());
                    }
                }

                int equalsIndex = line.IndexOf('=');
                if (equalsIndex > 0)
                {
                    string key = line.Substring(0, equalsIndex).Trim();
                    string value = line.Substring(equalsIndex + 1).Trim();
                    if (string.Equals(key, "fps", StringComparison.OrdinalIgnoreCase)) progressFpsText = value;
                    else if (string.Equals(key, "out_time", StringComparison.OrdinalIgnoreCase)) progressOutTimeText = value;
                    else if (string.Equals(key, "speed", StringComparison.OrdinalIgnoreCase)) progressSpeedText = value.EndsWith("x", StringComparison.OrdinalIgnoreCase) ? value.Substring(0, value.Length - 1).Trim() : value;
                    else if (string.Equals(key, "progress", StringComparison.OrdinalIgnoreCase))
                    {
                        BridgeProgressEventArgs metricEvent = BuildMetricProgressEventNoLock();
                        if (metricEvent != null) eventArgs = metricEvent;
                    }
                }

                var request = activeRequest;
                if (enhancement)
                {
                    var nvenc = NvencEnhancementProgress.Parse(line);
                    if (nvenc != null)
                        eventArgs = nvenc.Progress(currentDurationSeconds, request.TrueHdrSourceFps);
                }

                // The frozen RIFE Direct worker reports human-readable frame counts,
                // not FFmpeg key/value progress. Filtered still uses FFmpeg statistics.
                bool rife = request != null && (RifeHevcCore.Selected(request.Environment) ||
                    RifeHevcCore.Selected(request.HistoryEnvironment));
                if (rife && currentStage > 0 && currentStageTotal > 0)
                {
                    string targetRate;
                    bool direct = request.Environment != null &&
                        request.Environment.TryGetValue("AFG_TARGET_RATE", out targetRate) && currentStage == 1;
                    bool warm = line.IndexOf("create-inference-session",StringComparison.OrdinalIgnoreCase)>=0 ||
                        line.IndexOf("Creating inference session",StringComparison.OrdinalIgnoreCase)>=0 ||
                        Regex.IsMatch(line,@"\bwarm[ -]?up\b",RegexOptions.IgnoreCase);
                    bool ready = line.IndexOf("Session ready:",StringComparison.OrdinalIgnoreCase)>=0 ||
                        (line.StartsWith("[stage]",StringComparison.Ordinal) && line.EndsWith("video-loop",StringComparison.Ordinal)) ||
                        Regex.IsMatch(line,@"\bwarm[ -]?up\b.*\b(done|complete[d]?|finished|ready)\b",RegexOptions.IgnoreCase);
                    if(warm && !ready && !rifeWarming)
                    {
                        rifeWarming=true;
                        eventArgs=new BridgeProgressEventArgs(false,0,false,"","","",true,currentStage,currentStageTotal,
                            currentStageText+" · Warm Up / TensorRT");
                    }
                    else if(ready && rifeWarming)
                    {
                        rifeWarming=false;
                        eventArgs=new BridgeProgressEventArgs(false,0,false,"","","",true,currentStage,currentStageTotal,currentStageText);
                    }
                    if(direct)
                    {
                        double frames,fps,outputRate;
                        if(TryReadRifeProgress(line,request.Environment["AFG_TARGET_RATE"],out frames,out fps,out outputRate))
                        {
                            var metrics=BuildMetricProgressEventNoLock(fps.ToString("0.0",CultureInfo.InvariantCulture),
                                (fps/outputRate).ToString("0.00",CultureInfo.InvariantCulture),frames/outputRate);
                            if(metrics!=null)
                            {
                                eventArgs=rifeWarming?new BridgeProgressEventArgs(metrics.HasProgress,metrics.ProgressPermille,
                                    metrics.HasMetrics,metrics.FpsText,metrics.SpeedText,metrics.EtaText,true,currentStage,currentStageTotal,currentStageText):metrics;
                                rifeWarming=false;
                            }
                        }
                    }
                    else if(rifeWarming && (line.StartsWith("fps=",StringComparison.OrdinalIgnoreCase) ||
                        Regex.IsMatch(line,@"^frame=\s*[1-9]\d*.*fps=",RegexOptions.IgnoreCase)))
                    {
                        rifeWarming=false;
                        eventArgs=new BridgeProgressEventArgs(false,0,false,"","","",true,currentStage,currentStageTotal,currentStageText);
                    }
                }

                Match statsMatch = Regex.Match(line, @"fps=\s*([0-9.]+).*?time=\s*([0-9]{2}):([0-9]{2}):([0-9]{2}(?:\.[0-9]+)?).*?speed=\s*([0-9.]+)x", RegexOptions.IgnoreCase);
                if (statsMatch.Success)
                {
                    double elapsed;
                    if (TryParseClock(statsMatch.Groups[2].Value, statsMatch.Groups[3].Value, statsMatch.Groups[4].Value, out elapsed))
                        {
                        var data=BuildMetricProgressEventNoLock(statsMatch.Groups[1].Value, statsMatch.Groups[5].Value, elapsed);
                        if(data!=null && eventArgs!=null && eventArgs.HasStage)
                            data=new BridgeProgressEventArgs(data.HasProgress,data.ProgressPermille,data.HasMetrics,data.FpsText,data.SpeedText,data.EtaText,true,eventArgs.StageCurrent,eventArgs.StageTotal,eventArgs.StageText);
                        eventArgs=data;
                    }
                }
            }

            if (eventArgs != null) RaiseProgress(eventArgs);
        }

        internal static bool TryReadRifeProgress(string line,string targetRate,out double frames,out double fps,out double rate)
        {
            frames=fps=rate=0;
            var match=Regex.Match(line??"",@"^\s*Source \d+ frames, output (\d+), AI \d+, cuts \d+, (\d+(?:\.\d+)?) output fps\s*$",RegexOptions.IgnoreCase);
            if(!match.Success)return false;
            string[] parts=(targetRate??"").Split('/');
            double n,d=1;
            return (parts.Length==1||parts.Length==2) &&
                double.TryParse(parts[0],NumberStyles.Float,CultureInfo.InvariantCulture,out n) &&
                (parts.Length==1||double.TryParse(parts[1],NumberStyles.Float,CultureInfo.InvariantCulture,out d)) &&
                n>0&&d>0&&!double.IsInfinity(rate=n/d)&&rate>0 &&
                double.TryParse(match.Groups[1].Value,NumberStyles.None,CultureInfo.InvariantCulture,out frames) &&
                double.TryParse(match.Groups[2].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out fps) &&
                !double.IsInfinity(frames)&&!double.IsInfinity(fps)&&fps>=0;
        }

        private BridgeProgressEventArgs BuildMetricProgressEventNoLock()
        {
            double elapsed;
            if (string.IsNullOrWhiteSpace(progressFpsText) || string.IsNullOrWhiteSpace(progressOutTimeText) || string.IsNullOrWhiteSpace(progressSpeedText)) return null;
            if (!TryParseClock(progressOutTimeText, out elapsed)) return null;
            return BuildMetricProgressEventNoLock(progressFpsText, progressSpeedText, elapsed);
        }

        private BridgeProgressEventArgs BuildMetricProgressEventNoLock(string fpsText, string speedText, double elapsedSeconds)
        {
            double speedValue;
            if (!double.TryParse(speedText, NumberStyles.Float, CultureInfo.InvariantCulture, out speedValue)) return null;

            bool hasProgress = currentDurationSeconds > 0.0;
            int permille = 0;
            string etaText = "";
            if (hasProgress)
            {
                double ratio = Math.Max(0.0, Math.Min(1.0, elapsedSeconds / currentDurationSeconds));
                double overallRatio = ratio;
                if (currentStageTotal > 0 && currentStage > 0)
                    overallRatio = ((currentStage - 1) + ratio) / currentStageTotal;
                permille = (int)Math.Round(Math.Max(0.0, Math.Min(1.0, overallRatio)) * 1000.0, MidpointRounding.AwayFromZero);
                if (speedValue > 0.0)
                {
                    double etaSeconds = Math.Max(0.0, (currentDurationSeconds - elapsedSeconds) / speedValue);
                    etaText = FormatElapsed(etaSeconds);
                }
            }
            var previewRequest=activeRequest;
            if(previewRequest!=null && previewStageOutput!=null && elapsedSeconds>0 && !cancelRequested && !double.IsInfinity(elapsedSeconds))
            {
                double seconds=Math.Max(0,elapsedSeconds-1.5);
                var last=previewRequest.PreviewSample;
                if(last==null || Math.Abs(last.Seconds-seconds)>=1)
                {
                    var sample=new OutputPreviewSample(previewRequest,previewStageOutput,seconds,false);
                    previewRequest.PreviewSample=sample;
                    if(previewRequest.PreviewOwner!=null)previewRequest.PreviewOwner.PreviewSample=sample;
                }
            }
            return new BridgeProgressEventArgs(hasProgress, permille, true, fpsText, speedText, etaText, false, 0, 0, "");
        }

        private static bool TryParseClock(string value, out double seconds)
        {
            seconds = 0.0;
            if (string.IsNullOrWhiteSpace(value)) return false;
            string[] parts = value.Trim().Split(':');
            if (parts.Length != 3) return false;
            return TryParseClock(parts[0], parts[1], parts[2], out seconds);
        }

        private static bool TryParseClock(string hoursText, string minutesText, string secondsText, out double seconds)
        {
            seconds = 0.0;
            int hours;
            int minutes;
            double secondsPart;
            if (!int.TryParse(hoursText, NumberStyles.Integer, CultureInfo.InvariantCulture, out hours)) return false;
            if (!int.TryParse(minutesText, NumberStyles.Integer, CultureInfo.InvariantCulture, out minutes)) return false;
            if (!double.TryParse(secondsText, NumberStyles.Float, CultureInfo.InvariantCulture, out secondsPart)) return false;
            seconds = (hours * 3600.0) + (minutes * 60.0) + secondsPart;
            return true;
        }

        private static string FormatElapsed(double totalSeconds)
        {
            if (totalSeconds < 0.0) totalSeconds = 0.0;
            long wholeSeconds = (long)Math.Floor(totalSeconds);
            long hours = wholeSeconds / 3600;
            long minutes = (wholeSeconds % 3600) / 60;
            long seconds = wholeSeconds % 60;
            return hours.ToString("00", CultureInfo.InvariantCulture) + ":" + minutes.ToString("00", CultureInfo.InvariantCulture) + ":" + seconds.ToString("00", CultureInfo.InvariantCulture);
        }

        private static void ValidateOutputFiles(IList<string> outputs)
        {
            foreach (string output in outputs ?? new string[0])
                if (string.IsNullOrWhiteSpace(output) || !File.Exists(output) || new FileInfo(output).Length == 0)
                    throw new InvalidDataException("Native output is missing or empty: " + output);
        }

        internal static void CleanupTemporaryFiles(BridgeExecutionRequest request)
        { CleanupTemporaryFilesWithLog(request,delegate(string line){System.Diagnostics.Trace.TraceWarning(line);}); }

        internal static void CleanupTemporaryFilesWithLog(BridgeExecutionRequest request,Action<string> log)
        {
            if (request == null) return;
            // These lists are registered by the creating request. Never sweep
            // sibling paths, source directories, or persistent decoder caches.
            foreach (string tempFile in request.TemporaryFiles ?? new string[0])
                if(!string.IsNullOrWhiteSpace(tempFile))
                    RetryOwnedCleanup(tempFile,delegate{File.Delete(tempFile);},log);
            // Only the unique directory created by the RIFE stage is owned recursively.
            if(!string.IsNullOrEmpty(request.RifeOwnedWorkDirectory))
            {
                string work=request.RifeOwnedWorkDirectory;
                Exception last=null;
                // The worker/supervisor can exit before the last child or
                // filesystem scanner releases a handle. Retry only this owned
                // directory, never sweep siblings or the persistent cache.
                for(int attempt=0;attempt<20;attempt++)
                {
                    try { Directory.Delete(work,true);last=null;break; }
                    catch(DirectoryNotFoundException ex) { if(!Directory.Exists(work)){last=null;break;}last=ex; }
                    catch(IOException ex) { last=ex; }
                    catch(UnauthorizedAccessException ex) { last=ex; }
                    catch(Exception ex) { last=ex;break; }
                    if(attempt<19)Thread.Sleep(150);
                }
                if(last!=null&&log!=null)log("[RIFE cleanup warning] "+work+": "+last.Message);
                else if(log!=null)log("[RIFE cleanup] removed task work: "+work);
            }
            if (request.TemporaryDirectories != null) foreach (string directory in request.TemporaryDirectories)
                if(!string.IsNullOrWhiteSpace(directory))
                    RetryOwnedCleanup(directory,delegate{Directory.Delete(directory,false);},log);
        }
        private static void RetryOwnedCleanup(string path,Action remove,Action<string> log)
        {
            Exception last=null;
            for(int attempt=0;attempt<20;attempt++)
            {
                try{remove();return;}
                catch(FileNotFoundException){return;}
                catch(DirectoryNotFoundException){return;}
                catch(IOException ex){last=ex;}
                catch(UnauthorizedAccessException ex){last=ex;}
                catch(Exception ex){last=ex;break;}
                if(attempt<19)Thread.Sleep(150);
            }
            if(log!=null&&last!=null)log("[Temporary cleanup warning] "+path+": "+last.Message);
        }

        private ProcessStartInfo BuildStartInfo(BridgeExecutionRequest request, BridgeExecutionStage stage, string pipeInputArguments = null)
        {
            // Recheck late-prepared stages immediately before Process.Start.
            NativeProcessPolicy.ValidateRequest(request);
            string toolPath = stage == null ? request.ToolPath : stage.ToolPath;
            string arguments = stage == null ? request.DirectArguments : stage.DirectArguments;
            string workingDirectory = stage == null ? request.WorkingDirectory : stage.WorkingDirectory;
            NativeProcessPolicy.ValidateTool(toolPath);
            ProcessStartInfo direct = new ProcessStartInfo();
            direct.FileName = toolPath;
            if (pipeInputArguments == null)
            {
                if (stage != null && !string.IsNullOrEmpty(arguments) &&
                    Path.GetFileName(toolPath).Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase))
                {
                    var args = HardwareDecodeCore.SplitArguments(arguments);
                    string probe = Path.Combine(Path.GetDirectoryName(toolPath), "ffprobe.exe");
                    if (SharedFrucCore.SeparateMatroskaSubtitleInput(args, delegate(string source) {
                        return File.Exists(source) && SharedFrucCore.ProbeTimeline(probe, source).HasSubtitles;
                    }))
                    {
                        stage.RejectMatroskaTimestampJump = true;
                        arguments = SharedFrucCore.JoinArguments(args);
                        RaiseLog(BridgeLogStream.System, "[MKV] subtitles=independent_demux");
                    }
                }
                string selectedTool,selectedArguments,transportNotice;
                bool optimized=OrdinaryGpuTransportCore.TrySelect(toolPath,arguments??"",request,
                    out selectedTool,out selectedArguments,out transportNotice);
                if(!string.IsNullOrEmpty(transportNotice))RaiseLog(BridgeLogStream.System,transportNotice);
                if(optimized){
                    if(cancelRequested)throw new OperationCanceledException();
                    if(!string.Equals(toolPath,selectedTool,StringComparison.OrdinalIgnoreCase)){
                        RaiseLog(BridgeLogStream.System,DescribeFfmpeg(selectedTool,"GPU Zero-Copy II Vulkan/CUDA interop"));
                        toolPath=selectedTool;direct.FileName=selectedTool;
                    }
                    direct.Arguments=PreparePreviewOutput(request,toolPath,selectedArguments);
                }else{
                    arguments=PreparePreviewOutput(request,toolPath,arguments);
                    direct.Arguments = HardwareDecodeCore.ApplyArguments(toolPath,arguments ?? "",request.Environment);
                }
            }
            else direct.Arguments = pipeInputArguments;
            direct.UseShellExecute = false;
            direct.CreateNoWindow = true;
            direct.RedirectStandardOutput = true;
            direct.RedirectStandardError = true;
            direct.RedirectStandardInput = false;
            direct.WorkingDirectory = string.IsNullOrWhiteSpace(workingDirectory) ? Path.GetDirectoryName(toolPath) : workingDirectory;
            if (request.Environment != null)
                foreach (KeyValuePair<string, string> pair in request.Environment)
                    SetEnvironmentVariable(direct.EnvironmentVariables, pair.Key, pair.Value ?? "");
            return direct;
        }

        private string PreparePreviewOutput(BridgeExecutionRequest request,string tool,string command)
        {
            lock(progressSync)previewStageOutput=null;
            var owner = request.PreviewOwner ?? request;
            owner.PreviewStage = OutputPreviewStage.Preparing;
            if(string.IsNullOrEmpty(command) || !Path.GetFileName(tool).Equals("ffmpeg.exe",StringComparison.OrdinalIgnoreCase))
                return command;
            var args=HardwareDecodeCore.SplitArguments(command);
            if(args.Count==0)return command;
            string output=args[args.Count-1];
            if(!string.Equals(output,request.PreviewFinalStagingPath,StringComparison.OrdinalIgnoreCase) &&
                (request.OutputFiles==null || !request.OutputFiles.Contains(output,StringComparer.OrdinalIgnoreCase)))
                return command;

            if(string.Equals(Path.GetExtension(output),".mkv",StringComparison.OrdinalIgnoreCase))
            {
                lock(progressSync)previewStageOutput=output;
                owner.PreviewStage = OutputPreviewStage.Live;
                return command;
            }
            if(!string.Equals(Path.GetExtension(output),".mp4",StringComparison.OrdinalIgnoreCase))
                return command;

            owner.PreviewStage = OutputPreviewStage.AfterMux;
            if (request.SkipPreviewSpool) return command;

            // Tee requires explicit maps. Only wrap the ordinary MP4 routes
            // with the known faststart mux option and no alternate output format.
            int mov=args.LastIndexOf("-movflags");
            if(mov<0 || mov+1>=args.Count-1 || args[mov+1]!="+faststart" ||
                !args.Contains("-map"))return command;
            bool outputFormat=false;
            int lastInput=args.LastIndexOf("-i");
            for(int i=lastInput+2;i<args.Count-1;i++)
                if(args[i]=="-f")outputFormat=true;
            if(outputFormat)return command;

            try
            {
                string directory=Path.Combine(Path.GetDirectoryName(output),".fgs-preview-"+Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(directory);
                previewSpoolDirectory=directory;
                string spool=Path.Combine(directory,"video.mkv");
                args.RemoveAt(args.Count-1);
                args.RemoveRange(mov,2);
                if(!args.Contains("-progress"))args.InsertRange(0,new[]{"-progress","pipe:2","-stats_period","0.5"});
                args.AddRange(new[]{"-flags:v","+global_header","-flags:a","+global_header","-f","tee",
                    "[f=mp4:movflags=+faststart]"+QuoteTeePath(output)+
                    "|[f=matroska:select=v:onfail=ignore:cluster_time_limit=500:flush_packets=1]"+QuoteTeePath(spool)});
                lock(progressSync)previewStageOutput=spool;
                owner.PreviewStage = OutputPreviewStage.Live;
                return SharedFrucCore.JoinArguments(args);
            }
            catch(IOException ex){RaiseLog(BridgeLogStream.System,"[Output preview] "+ex.Message);}
            catch(UnauthorizedAccessException ex){RaiseLog(BridgeLogStream.System,"[Output preview] "+ex.Message);}
            return command;
        }

        private static string QuoteTeePath(string path)
        {
            // First-level quoting for av_get_token's slave separator.
            return "'"+path.Replace("'","'\\''")+"'";
        }

        private void DeletePreviewSpool()
        {
            string directory=previewSpoolDirectory;
            previewSpoolDirectory=null;
            if(directory==null)return;
            for(int attempt=0;attempt<20;attempt++)
            {
                try {Directory.Delete(directory,true);return;}
                catch(DirectoryNotFoundException){return;}
                catch(IOException){if(attempt<19)Thread.Sleep(100);}
                catch(UnauthorizedAccessException){break;}
            }
            RaiseLog(BridgeLogStream.System,"[Output preview] Could not remove "+directory);
        }

        private static void SetEnvironmentVariable(StringDictionary environment, string key, string value)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (environment.ContainsKey(key)) environment[key] = value;
            else environment.Add(key, value);
        }

        // Version inspection is cached by executable identity, not by task/preview.
        // "Main" identifies the configured role, not an unverified claim of upstream provenance.
        private static readonly Dictionary<string,string> ffmpegVersions=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        internal static string DescribeFfmpeg(string path,string specialReason)
        {
            string stamp=HardwareCapabilityCore.ToolBundleStamp(path),version;
            lock(ffmpegVersions)
            {
                if(!ffmpegVersions.TryGetValue(stamp,out version))
                {
                    string output,error;
                    if(SharedFrucCore.Run(path,"-version",5000,out output,out error))
                    {
                        version="";
                        foreach(string line in output.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries))
                            if(line.StartsWith("ffmpeg version ",StringComparison.OrdinalIgnoreCase)){version=line;break;}
                        if(version.Length>0)ffmpegVersions[stamp]=version;
                        else version="version unavailable";
                    }
                    else version="version unavailable: "+error;
                }
            }
            return "[FFmpeg] Channel: "+(string.IsNullOrWhiteSpace(specialReason)?"Main":"Special")+
                " / Path: "+path+" / Version: "+version+" / Reason: "+(string.IsNullOrWhiteSpace(specialReason)?"ordinary stage":specialReason);
        }

        private void RaiseTelemetryStageStart(BridgeExecutionStage stage)
        {
            RaiseLog(BridgeLogStream.System, "[Monitor] source=" + (stage == null ? BridgeTelemetrySource.None : stage.TelemetrySource), stage, true);
        }

        private void RaiseLog(BridgeLogStream stream, string line, BridgeExecutionStage telemetryStage = null, bool startsStage = false)
        {
            EventHandler<BridgeLogLineEventArgs> handler = LogLine;
            if (handler != null) handler(this, new BridgeLogLineEventArgs(stream, line, telemetryStage, startsStage));
        }

        private void RaiseProgress(BridgeProgressEventArgs e)
        {
            EventHandler<BridgeProgressEventArgs> handler = ProgressChanged;
            if (handler != null) handler(this, e);
        }

        private void RaiseCompleted(BridgeExecutionResult result)
        {
            EventHandler<BridgeExecutionCompletedEventArgs> handler = Completed;
            if (handler != null) handler(this, new BridgeExecutionCompletedEventArgs(result));
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Cancel();
        }
    }
}
