using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using System.Web.Script.Serialization;

// Explorer VERSIONINFO and managed assembly versions follow the same product constant.
[assembly: System.Reflection.AssemblyTitle("FilmGrain Studio")]
[assembly: System.Reflection.AssemblyProduct("FilmGrain Studio")]
[assembly: System.Reflection.AssemblyDescription("FilmGrain Studio")]
[assembly: System.Reflection.AssemblyVersion(FilmGrainStudioPreview.Program.FileReleaseVersion)]
[assembly: System.Reflection.AssemblyFileVersion(FilmGrainStudioPreview.Program.FileReleaseVersion)]
[assembly: System.Reflection.AssemblyInformationalVersion(FilmGrainStudioPreview.Program.ReleaseVersion)]

namespace FilmGrainStudioPreview
{
    // A session log survives visible-log trimming/clearing and is flushed before UI updates.
    // Display policy only: process parsing and complete file logs remain unchanged.
    internal static class VisibleLogCore
    {
        internal static bool ShowProcessLine(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return false;
            string value = line.Trim();
            if (Regex.IsMatch(value, @"^(frame|fps|stream_\d+_\d+_q|bitrate|total_size|out_time_us|out_time_ms|out_time|dup_frames|drop_frames|speed|progress)=\s*(?:[-+0-9.:/]+(?:kbits/s|x)?|N/A|continue|end)\s*$", RegexOptions.IgnoreCase))
                return false;
            if (Regex.IsMatch(value, @"^frame=\s*\d+.*\bfps=\s*[0-9.]+.*\btime=\s*[0-9.:]+.*\bspeed=\s*[0-9.]+x(?:\s+elapsed=[0-9:.]+)?\s*$", RegexOptions.IgnoreCase))
                return false;
            if (Regex.IsMatch(value, @"^\[vspipe\] Frame:\s*\d+/\d+(?:\s*\([0-9.]+ fps\))?\s*$", RegexOptions.IgnoreCase)) return false;
            if (value.StartsWith("ffmpeg version ", StringComparison.OrdinalIgnoreCase) ||
                value.StartsWith("built with ", StringComparison.OrdinalIgnoreCase) ||
                value.StartsWith("configuration: ", StringComparison.OrdinalIgnoreCase) ||
                Regex.IsMatch(value, @"^lib(?:avutil|avcodec|avformat|avdevice|avfilter|swscale|swresample)\s+\d+\.", RegexOptions.IgnoreCase))
                return false;
            return true;
        }
    }

    internal sealed class FullLogFileCore : IDisposable
    {
        private readonly object sync = new object();
        private StreamWriter writer;
        public string FilePath { get; private set; }
        public string Error { get; private set; }
        public FullLogFileCore(string appRoot, string kind = "Session", int entryLimit = 100)
        {
            string name = "FGS_" + kind + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture) + "_" + Guid.NewGuid().ToString("N") + ".log";
            string[] dirs = new string[] { Path.Combine(appRoot, "Logs"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FilmGrainStudio", "Logs") };
            foreach (string dir in dirs)
            {
                try
                {
                    Directory.CreateDirectory(dir);
                    FilePath = Path.Combine(dir, name);
                    writer = new StreamWriter(new FileStream(FilePath, FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(true));
                    writer.AutoFlush = true;
                    Error = "";
                    PruneOldLogs(dir, FilePath, entryLimit);
                    return;
                }
                catch (Exception ex) { Error = ex.Message; }
            }
        }
        private static void PruneOldLogs(string dir, string currentFile, int entryLimit)
        {
            if (entryLimit <= 0) return;
            try
            {
                FileInfo[] files = new DirectoryInfo(dir).GetFiles("FGS_*.log", SearchOption.TopDirectoryOnly);
                Array.Sort(files, delegate(FileInfo a, FileInfo b)
                {
                    int byTime = b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc);
                    return byTime != 0 ? byTime : string.Compare(b.Name, a.Name, StringComparison.OrdinalIgnoreCase);
                });
                int kept = 0;
                foreach (FileInfo file in files)
                {
                    if (string.Equals(file.FullName, currentFile, StringComparison.OrdinalIgnoreCase)) { kept++; continue; }
                    if (kept < entryLimit) { kept++; continue; }
                    try { file.Delete(); } catch { }
                }
            }
            catch { }
        }

        public void Write(string text)
        {
            lock (sync)
            {
                if (writer == null) return;
                try { writer.Write(text); }
                catch (Exception ex) { Error = ex.Message; try { writer.Dispose(); } catch { } writer = null; }
            }
        }
        public string ReadText()
        {
            lock (sync)
            {
                if (string.IsNullOrEmpty(FilePath))
                    throw new IOException(string.IsNullOrEmpty(Error) ? "Log file unavailable." : Error);
                if (writer != null) writer.Flush();
                // The active writer has FileShare.Read. The reader must also
                // permit that existing write handle, including during encoding.
                using (var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(stream, Encoding.UTF8, true))
                    return reader.ReadToEnd();
            }
        }

        public void Dispose()
        {
            lock (sync) { if (writer != null) { try { writer.Dispose(); } catch { } writer = null; } }
        }
    }

    internal static class Program
    {
        internal const string ReleaseVersion = "5.9.3";
        internal const string FileReleaseVersion = "5.9.3.0";
#if FGS_COMPACT
        internal const string BuildLabel = "Compact";
#else
        internal const string BuildLabel = "Stable";
#endif
        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length > 0 && (args[0] == "--truehdr" || args[0] == "--video-enhance"))
            { Environment.ExitCode = TrueHdrCore.RunCli(args); return; }
            if(args.Length>0&&args[0]=="--av1-hdr-ivf-stream")
            { Environment.ExitCode=NvencHdr10StreamCore.Run(args);return; }
            if (args.Length == 1 && args[0] == "--hardware-gpu-identity")
            { NativeStartupCore.WriteProtocolLine(new JavaScriptSerializer().Serialize(NativeHardwareProbe.WmiGpuIdentity())); return; }
            if (args.Length == 1 && args[0] == "--hardware-nvenc-engines")
            { NativeStartupCore.WriteProtocolLine("FGS_NVENC_ENGINES=" + FilmGrainNvencCaps.GetAv1EncoderEngineCount(0)); return; }
            if(args.Length==1&&args[0]=="--hardware-hevc-engines")
            {NativeStartupCore.WriteProtocolLine("FGS_NVENC_ENGINES="+FilmGrainNvencCaps.GetHevcEncoderEngineCount(0));return;}
            StartupTiming.Mark("entry", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
            NativeStartupOptions startup = NativeStartupCore.Parse(args, Environment.CurrentDirectory);
            if (startup.CheckOnly)
            {
                try
                {
                    string root = NativeStartupCore.FindAppRoot(AppDomain.CurrentDomain.BaseDirectory);
                    NativeStartupCore.WriteProtocolLine(new JavaScriptSerializer().Serialize(new { app_root = root, inputs = startup.Inputs, notices = startup.Notices, rife_model = startup.RifeModel, interpolation = startup.MvuInterpolation?"MVUtensils":startup.RifeInterpolation?"RIFE":startup.OccInterpolation?"OccFGv3":startup.EchoInterpolation?"EchoFG":"", build = BuildLabel, version = ReleaseVersion, startup = "Native .NET" }));
                    Environment.ExitCode = startup.Notices.Count == 0 ? 0 : 2;
                }
                catch (AppRootNotFoundException ex)
                {
                    NativeStartupCore.WriteProtocolLine(new JavaScriptSerializer().Serialize(new { error = ex.Message, exe_directory = ex.StartPath }));
                    Environment.ExitCode = 1;
                }
                return;
            }
            bool ownsInstance;
            using (Mutex instance = new Mutex(true, @"Local\FilmGrainStudio.MainWindow", out ownsInstance))
            {
                if (!ownsInstance)
                {
                    FgsMessageBox.Show("Film Grain Studio 已在运行，请切换到现有窗口。 / Film Grain Studio is already running.", "Film Grain Studio", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                try
                {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                MainForm form = new MainForm(startup.SetupTest);
                form.startupInputs = startup;
                Application.Run(form);
            }
            catch (AppRootNotFoundException ex)
            {
                FgsMessageBox.Show(
                    "找不到 Film Grain Studio 的完整程序目录。\n\n" +
                    "请将 EXE 放回完整 Film Grain Studio 根目录，或原 dotnet\\build 目录。\n" +
                    "该目录还需要包含 FilmGrain_Config.default.ini 和 Lang 文件夹。\n\n" +
                    "Cannot find the complete Film Grain Studio folder. Restore the EXE to the application root or dotnet\\build.\n\n" +
                    "当前 EXE 位置 / EXE location:\n" + ex.StartPath,
                    "Film Grain Studio - 启动位置不正确 / Incorrect location",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
                FgsMessageBox.Show(ex.ToString(), "Film Grain Studio .NET", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
                }
                finally { instance.ReleaseMutex(); }
            }
        }
    }

    internal sealed class AppRootNotFoundException : Exception
    {
        public string StartPath { get; private set; }

        public AppRootNotFoundException(string startPath)
        {
            StartPath = startPath;
        }
    }

    internal sealed class LutChoice
    {
        public string Display { get; private set; }
        public string PathValue { get; private set; }

        public LutChoice(string display, string pathValue)
        {
            Display = display ?? "";
            PathValue = pathValue ?? "";
        }

        public override string ToString()
        {
            return Display;
        }
    }

    internal sealed partial class MainForm : Form
    {
        // Compose the first client frame, then restore normal independent child painting.
        private bool composeStartupFrame=true;
        protected override CreateParams CreateParams
        {
            get {var cp=base.CreateParams;if(composeStartupFrame)cp.ExStyle|=0x02000000;return cp;}
        }


#if FGS_COMPACT
        // Keep WinForms' normal window lifecycle. Only the root layout
        // rejects the native minimized/icon rectangle and retains its bounds.
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr window);
        private CompactRootPanel compactRoot;
        private bool compactRootSyncQueued;
        private bool CompactIconic { get {return IsHandleCreated&&IsIconic(Handle);} }
        private bool CompactUsableSize(int width,int height)
        {
            return width>=Math.Max(1,MinimumSize.Width/2)&&height>=Math.Max(1,MinimumSize.Height/2);
        }
        private sealed class CompactRootPanel : TableLayoutPanel
        {
            private readonly MainForm owner;
            internal bool RestorePending;
            internal CompactRootPanel(MainForm owner){this.owner=owner;}
            protected override void SetBoundsCore(int x,int y,int width,int height,BoundsSpecified specified)
            {
                if(owner!=null&&owner.IsHandleCreated&&owner.CompactUsableSize(Width,Height)&&
                    (owner.CompactIconic||!owner.CompactUsableSize(width,height))) {
                    RestorePending=true;return;
                }
                base.SetBoundsCore(x,y,width,height,specified);
            }
            protected override void OnLayout(LayoutEventArgs e)
            {
                if(owner!=null&&owner.CompactIconic){RestorePending=true;return;}
                base.OnLayout(e);
            }
        }
        private void QueueCompactRootSync()
        {
            if(compactRoot==null||!compactRoot.RestorePending||compactRootSyncQueued||
                !IsHandleCreated||IsDisposed||Disposing||CompactIconic)return;
            compactRootSyncQueued=true;
            try {
                BeginInvoke(new Action(delegate {
                    compactRootSyncQueued=false;
                    if(IsDisposed||Disposing||!IsHandleCreated||CompactIconic||
                        !CompactUsableSize(ClientSize.Width,ClientSize.Height))return;
                    if(!compactRoot.RestorePending)return;
                    compactRoot.RestorePending=false;
                    // Only a genuine client size change requires re-sizing.
                    // Same-size restore never forces a full-tree repaint.
                    if(compactRoot.Bounds!=ClientRectangle)compactRoot.Bounds=ClientRectangle;
                    else compactRoot.PerformLayout();
                    ScrollLogToEnd();
                }));
            } catch(InvalidOperationException){compactRootSyncQueued=false;}
        }
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            QueueCompactRootSync();
        }
        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            QueueCompactRootSync();
        }

#endif
        // Shell progress is a UI-only mirror of the existing coordinator progress.
        [System.Runtime.InteropServices.ComImport]
        [System.Runtime.InteropServices.Guid("EA1AFB91-9E28-4B86-90E9-9E9F8A5EEFAF")]
        [System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
        private interface ITaskbarProgress
        {
            void HrInit();
            void AddTab(IntPtr window);
            void DeleteTab(IntPtr window);
            void ActivateTab(IntPtr window);
            void SetActiveAlt(IntPtr window);
            void MarkFullscreenWindow(IntPtr window, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] bool fullscreen);
            void SetProgressValue(IntPtr window, ulong completed, ulong total);
            void SetProgressState(IntPtr window, uint state);
        }
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern uint RegisterWindowMessage(string message);
        private uint taskbarCreatedMessage;
        private ITaskbarProgress taskbarProgress;
        private bool taskbarReady;
        private uint taskbarProgressState;
        private int taskbarProgressValue;
        protected override void OnHandleCreated(EventArgs e)
        {
            taskbarCreatedMessage=RegisterWindowMessage("TaskbarButtonCreated");
            base.OnHandleCreated(e);
        }
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x0014&&m.WParam!=IntPtr.Zero) {
                using(var graphics=Graphics.FromHdc(m.WParam))
                using(var brush=new SolidBrush(BackColor))graphics.FillRectangle(brush,ClientRectangle);
                m.Result=new IntPtr(1);return;
            }
#if FGS_COMPACT
            if(m.Msg==0x0005&&m.WParam.ToInt32()==1&&compactRoot!=null)
                compactRoot.RestorePending=true;
            base.WndProc(ref m);
            if(m.Msg==0x0005||m.Msg==0x0047)QueueCompactRootSync();
#else
            base.WndProc(ref m);
#endif
            if(taskbarCreatedMessage!=0&&(uint)m.Msg==taskbarCreatedMessage) {
                ReleaseTaskbarProgress();
                taskbarReady=true;
                ApplyTaskbarProgress();
            }
        }
        protected override void OnHandleDestroyed(EventArgs e)
        {
            taskbarReady=false;
#if FGS_COMPACT
            compactRootSyncQueued=false;
#endif
            ReleaseTaskbarProgress();
            base.OnHandleDestroyed(e);
        }
        private void ReleaseTaskbarProgress()
        {
            if(taskbarProgress==null)return;
            try {System.Runtime.InteropServices.Marshal.FinalReleaseComObject(taskbarProgress);}
            catch(System.Runtime.InteropServices.COMException) { }
            finally {taskbarProgress=null;}
        }
        private void SetTaskbarProgress(uint state,int value)
        {
            if(taskbarProgressState==state&&taskbarProgressValue==Math.Max(0,Math.Min(1000,value)))return;
            taskbarProgressState=state;
            taskbarProgressValue=Math.Max(0,Math.Min(1000,value));
            ApplyTaskbarProgress();
        }
        private void ApplyTaskbarProgress()
        {
            if(!taskbarReady||!IsHandleCreated||IsDisposed||Disposing)return;
            try {
                if(taskbarProgress==null) {
                    taskbarProgress=(ITaskbarProgress)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("56FDF344-FD6D-11D0-958A-006097C9A090")));
                    taskbarProgress.HrInit();
                }
                taskbarProgress.SetProgressState(Handle,taskbarProgressState);
                if(taskbarProgressState==2)taskbarProgress.SetProgressValue(Handle,(ulong)taskbarProgressValue,1000);
            } catch(System.Runtime.InteropServices.COMException) {ReleaseTaskbarProgress();}
              catch(NotSupportedException) {ReleaseTaskbarProgress();}
            // Shell failures must never interrupt media processing.
        }

        private const string TestBuild = Program.BuildLabel;
        private readonly Color ColorHeader = Color.FromArgb(45, 57, 72);
        private readonly Color ColorAccent = Color.FromArgb(47, 111, 173);
        private readonly Color ColorSubtle = Color.FromArgb(242, 244, 247);
        private readonly Color ColorMuted = Color.FromArgb(100, 107, 116);

        private readonly string appRoot;
        private readonly FgsConfig config;
        private readonly bool setupTestMode;
        private readonly LanguagePack lang;
        private readonly List<LanguageChoice> languages;
        private readonly MediaProbeCache mediaProbeCache = new MediaProbeCache();
        private MediaProbeCore mediaProbeCore;
        private readonly Dictionary<string, Av1GrainInspectResult> av1GrainInspectCache = new Dictionary<string, Av1GrainInspectResult>(StringComparer.OrdinalIgnoreCase);
        private Av1GrainInspectCore av1GrainInspectCore;

        private ListView listFiles;
        private Label lblMediaInfo;
        private LinkLabel lblInputNote;
        private Label lblExistingOutput;
        private Label lblHdrRoute;
        private Button btnHdrShortcut;
        private Label hdrUnavailableLabel;
        private Button btnAv1Bake;
        private Label lblStatus;
        private Label lblRunStage;
        private readonly object queueClockSync = new object();
        private readonly Stopwatch queueClock = new Stopwatch();
        private string queueClockStatus = "";
        private bool preparingQueue;
        private volatile bool cancelQueuePreparation;
        private readonly Dictionary<string,string> rifePreparationHashes = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        private Label lblRunMetric;
        private ThemeTabControl mainTabs;
        private ThemeListView log;
        private FullLogFileCore fullLog;
        private FullLogFileCore taskLog;
        private bool fullLogErrorReported;
        private ComboBox cmbCodec;
        private ComboBox cmbContainer;
        private ComboBox cmbSpeed;
        private CheckBox chkSfe;
        private CheckBox chkGpuDecode;
        private ComboBox cmbBitrate;
        private CheckBox chkBitrateAuto;
        private CheckBox chkHighMotion;
        private ComboBox cmbFps;
        private int ordinaryFpsIndex = 1;
        private CheckBox chkInterpolation;
        private ComboBox cmbInterpolationMode;
        private ComboBox cmbInterpolationFps;
        private ComboBox cmbDeint;
        private ComboBox cmbDeintMethod;
        private CheckBox chkCinematic;
        private ComboBox cmbFrameMode;
        
        
        
        
        private ComboBox cmbGrainMode;
        private CheckBox chkGrainEnabled;
        private bool ordinaryGrainEnabled = true;
        private bool updatingGrainEnableUi;
        private Panel grainContent;
        private GroupBox grpGrain;
        private GroupBox grpLut;
        private Button btnSubtitle;
        private Button btnPreprocess;
        private Label lblFrameHelp;
        private Button btnStart;
        private CheckBox chkEncodePreview;
        private MaskedTextBox txtPreviewStart;
        private ThemeIntegerCombo numPreviewDuration;
        private Panel encodePreviewPanel;
        private Button btnCancelTask;
        private ProgressBar progressRun;
        private EncodingMonitorPanel encodingMonitor;
        private ToolStripStatusLabel statusHardware;
        private ToolStripStatusLabel statusFfmpeg;
        private readonly Dictionary<string, ToolStripStatusLabel> statusCapabilities = new Dictionary<string, ToolStripStatusLabel>();
        private bool updatingFrucUi;
        private bool hardwareRefreshQueued;
        private CapabilityRefresh refreshQueued, refreshInProgress;
        private string hardwareActiveKey, hardwareAppliedKey;
        private bool hardwareForceQueued;
        private BridgeTaskCoordinator bridgeTaskCoordinator;
        private HardwareCapabilityCore hardwareCapabilityCore;
        private HardwareCapabilitySnapshot hardwareCaps;
        private bool hardwareCapsReady;
        private bool hardwareDetectionInProgress;
        private string hardwareNativeAppliedKey, hardwareActiveNativeKey, hardwareFrucAppliedKey, hardwareActiveFrucKey;
        private bool changingCodecForHardware;
        private bool noReencodeUiActive;
        private bool activeRunNativeBackend;
        private string activeRunCodecName = "";
        private TrackBar trackFilmGrainStrength;
        private TrackBar av1StrengthControl;
        private int Av1GrainStrengthPercent { get { int v; return int.TryParse(config.Get("AV1_GRAIN_STRENGTH"),out v)?Math.Max(1,Math.Min(100,v)):100; } }
        private Label lblFilmGrainValue;
        private ComboBox cmbGrainFormat;
        private ComboBox cmbGrainStock;
        private NumericUpDown numGrainIso;
        private CheckBox chkGrainChroma;
        private ComboBox cmbGrainTable;
        private CheckBox chkMatchAv1TableResolution;
        private ComboBox cmbGrainPlate;
        private readonly List<string> av1GrainTableFiles = new List<string>();
        private readonly List<string> displayedAv1GrainTableFiles = new List<string>();
        private readonly List<string> grainPlateFiles = new List<string>();
        private bool updatingGrainUi;
        private int av1GrainModeIndex = 0;
        private int pixelGrainModeIndex = 1;
        // Runtime editor memories; persisted preset/queue identities remain unchanged.
        private int svtGrainModeIndex = 3; // Film Preset, same semantic default as NVENC AV1.
        private int pixelOnlyGrainModeIndex = 1;
        private int av1FormatIndex = 0;
        private int av1StockIndex = 0;
        private int av1IsoValue = 1600;
        private bool av1ChromaEnabled;
        private string selectedAv1GrainTable = "";
        private bool filterAv1TablesByResolution;
        private int proceduralStrength = 55;
        private int fgsimPresetIndex = 2;
        private string selectedGrainPlatePath = "";
        private int scannedGrainStrengthPercent = 80;
        private CheckBox chkLut;
        private Label lblLutMode;
        private ComboBox cmbRecentLut;
        private ComboBox cmbFavoriteLut;
        private TrackBar trackLutStrength;
        private LutThumbnailRenderer lutThumbnail;
        private byte[] colorOnlyThumbnail;
        private string colorOnlyThumbnailVideo, colorOnlyThumbnailSettings;
        private readonly LutSessionReference lutSessionReference=new LutSessionReference();
        private Label lblLutStrength;
        private Label lblLutCompoundHint;
        private RowStyle lutCompoundHintRow;
        private string lutTypeSignature="";
        private bool selectedLutIsCompound;
        private bool? selectedLutIsCanonical;
        private Label lblSelectedLut;
        private LinkLabel filmStockRecommendation;
        private LinkLabel filmStockHelp;
        private FilmStockCatalog filmStockCatalog;
        private bool filmStockCatalogLoaded;
        private FilmStockCatalog.Match filmStockMatch;
        private string filmStockMatchKey;
        private PictureBox picLutPreview;
        private Button btnLutGallery;
        private Button btnColorCorrection;
        private Button btnGpuAdvancedPreview;
        private Button btnFilmBorder;
        private PictureBox picCompactBorder;
        private Label lblCompactBorder;
        private string compactBorderThumbnailKey,compactBorderSnapshotKey;
        private readonly ToolTip lutToolTip = new ThemeToolTip();
        private readonly ToolTip sfeToolTip = new ThemeToolTip();
        private ComboBox cmbLanguage;
        private Button btnFgsimTextureUpdate;
        private Label lblFgsimTextureStatus;

        private bool loadingLutLists;
        private bool updatingBitrateUi;
        private int lastCodecIndex = 0;
        private CheckBox chkCq;
        private Control rateControlLabel;
        private readonly string[] bitrateChoices = new string[] { "3000", "3500", "4000", "5000", "6000", "7000", "7500", "8000", "9000", "10000", "11000", "12000", "15000", "18000", "20000", "22000", "30000" };
        private readonly string[] modeBitrate = new string[] { "5000", "6000", "7500", "7500" };
        private readonly bool[] modeBitrateAuto = new bool[] { true, true, true, true };
        
        private string selectedLutPath = "";
        private string selectedLutSource = "None";
        private FilmLutSettings activeFilmLutSettings;
        private bool colorCorrectionEnabled;
        private double colorContrast = 1.0;
        private double colorBrightness = 0.0;
        private double colorSaturation = 1.0;
        private double colorGamma = 1.0;
        private bool colorBlackWhite;

        // One atomic config value: x,y,width,height,Normal|Maximized.
#if FGS_COMPACT
        private const string WindowMemoryKey = "MAIN_WINDOW_COMPACT";
#else
        private const string WindowMemoryKey = "MAIN_WINDOW";
#endif
        private FormWindowState rememberedWindowState = FormWindowState.Normal;
        private bool windowMemoryReady;
        private bool SuppressWindowMemory {
            get { return setupTestMode || Environment.GetEnvironmentVariable("FGS_AUTOMATION") == "1"
                || Environment.GetEnvironmentVariable("FGS_NO_WINDOW_STATE") == "1"; }
        }
        internal static Rectangle FitWindowBounds(Rectangle saved, Rectangle[] areas, Size minimum)
        {
            if (areas == null || areas.Length == 0) throw new ArgumentException("No working areas");
            Rectangle target = areas[0]; long best = -1;
            foreach (Rectangle area in areas) {
                Rectangle overlap = Rectangle.Intersect(saved, area);
                long score = (long)Math.Max(0, overlap.Width) * Math.Max(0, overlap.Height);
                if (score > best) { best = score; target = area; }
            }
            int width = Math.Max(minimum.Width, Math.Min(saved.Width, target.Width));
            int height = Math.Max(minimum.Height, Math.Min(saved.Height, target.Height));
            return new Rectangle(Math.Max(target.Left, Math.Min(saved.X, target.Right - width)),
                Math.Max(target.Top, Math.Min(saved.Y, target.Bottom - height)), width, height);
        }
        private void InitializeWindowMemory()
        {
            if (SuppressWindowMemory) return;
            Load += delegate {
                try {
                    string[] parts = config.Get(WindowMemoryKey).Split(',');
                    int x,y,w,h;
                    if (parts.Length == 5 && int.TryParse(parts[0], out x) && int.TryParse(parts[1], out y)
                        && int.TryParse(parts[2], out w) && int.TryParse(parts[3], out h)
                        && Math.Abs((long)x) <= 100000 && Math.Abs((long)y) <= 100000
                        && w > 0 && h > 0 && w <= 32767 && h <= 32767
                        && (parts[4] == "Normal" || parts[4] == "Maximized")) {
                        var workingAreas = new List<Rectangle>();
                        foreach (Screen display in Screen.AllScreens) workingAreas.Add(display.WorkingArea);
                        Rectangle bounds = FitWindowBounds(new Rectangle(x,y,w,h),
                            workingAreas.ToArray(), MinimumSize);
                        StartPosition = FormStartPosition.Manual; Bounds = bounds;
                        rememberedWindowState = parts[4] == "Maximized" ? FormWindowState.Maximized : FormWindowState.Normal;
                        WindowState = rememberedWindowState;
                    }
                } catch (Exception ex) { System.Diagnostics.Trace.WriteLine("Window restore: " + ex.Message); }
                windowMemoryReady = true;
            };
            Resize += delegate {
                if (windowMemoryReady && WindowState != FormWindowState.Minimized) rememberedWindowState = WindowState;
            };
            FormClosed += delegate {
                if (!windowMemoryReady || SuppressWindowMemory) return;
                try {
                    Rectangle b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                    if (b.Width < MinimumSize.Width || b.Height < MinimumSize.Height) return;
                    config.SaveValue(WindowMemoryKey, string.Join(",", new string[] {
                        b.X.ToString(CultureInfo.InvariantCulture), b.Y.ToString(CultureInfo.InvariantCulture),
                        b.Width.ToString(CultureInfo.InvariantCulture), b.Height.ToString(CultureInfo.InvariantCulture),
                        rememberedWindowState == FormWindowState.Maximized ? "Maximized" : "Normal" }));
                } catch (Exception ex) { System.Diagnostics.Trace.WriteLine("Window save: " + ex.Message); }
            };
        }

        public MainForm(bool setupTest) : this(setupTest, null) {}

        internal MainForm(bool setupTest, HardwareCapabilityCore injectedHardware)
        {
            StartupTiming.Mark("constructor.begin");
            appRoot = FindAppRoot(AppDomain.CurrentDomain.BaseDirectory);
            setupTestMode = setupTest;
            string testConfig = setupTest ? Path.Combine(Path.GetTempPath(), "FGS_Setup_Test_" + Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture) + ".ini") : null;
            config = new FgsConfig(appRoot, testConfig);
            try { NetworkProxyCore.Apply(config.Get("NETWORK_PROXY_MODE"), config.Get("NETWORK_PROXY_URL")); }
            catch (Exception ex) { NetworkProxyCore.Apply(NetworkProxyCore.SystemMode, ""); FgsMessageBox.Show("网络代理配置无效，已改用系统代理：\r\n" + ex.Message, "Film Grain Studio", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            lang = new LanguagePack(appRoot);
            languages = lang.GetChoices();
            ordinaryGrainEnabled = config.GetBool("GRAIN_ENABLED");
            colorCorrectionEnabled = config.GetBool("COLOR_CORRECTION_ENABLED");
            colorContrast = config.GetDouble("COLOR_CONTRAST", 1.0);
            colorBrightness = config.GetDouble("COLOR_BRIGHTNESS", 0.0);
            colorSaturation = config.GetDouble("COLOR_SATURATION", 1.0);
            colorGamma = config.GetDouble("COLOR_GAMMA", 1.0);
            colorBlackWhite = config.GetBool("COLOR_BLACK_WHITE");
            StartupTiming.Mark("config.language.proxy.end");
            BuildUi();
            MigrateStartupFraming();
            StartupTiming.Mark("controls.end");
            if (setupTest) Text = "[设置测试模式] " + Text;
            UpdateSpeedChoices();
            bridgeTaskCoordinator = new BridgeTaskCoordinator();
            InitializeRunUiUpdates();
            bridgeTaskCoordinator.StateChanged += OnBridgeTaskStateChanged;
            bridgeTaskCoordinator.ItemCompleted += OnQueueItemCompleted;
            bridgeTaskCoordinator.LogLine += OnBridgeExecutionLogLine;
            bridgeTaskCoordinator.ProgressChanged += OnBridgeExecutionProgressChanged;
            bridgeTaskCoordinator.Completed += OnBridgeExecutionCompleted;
            hardwareCapabilityCore = injectedHardware ?? new HardwareCapabilityCore();
            hardwareCapabilityCore.Completed += OnHardwareCapabilityCompleted;
            mediaProbeCache.ProbePath = delegate { return Path.Combine(config.Get("FFMPEG_DIR"), "ffprobe.exe"); };
            mediaProbeCore = new MediaProbeCore();
            mediaProbeCore.Completed += OnMediaProbeCompleted;
            av1GrainInspectCore = new Av1GrainInspectCore();
            av1GrainInspectCore.Completed += OnAv1GrainInspectCompleted;
            SetLutListPlaceholder(false);
            UpdateLutUi();
            UpdateColorCorrectionUi();
            UpdateCinematicCropLabels();
            UpdateStatusCount();
            UpdateMediaDrivenUi(null);
            // Restore final capability-dependent UI before theme/first paint. No detector process here.
            bool fullStartupCache = false;
            HardwareCapabilitySnapshot startupCaps = null;
            HardwareCapabilityRequest startupRequest = null;
            try {
                if(injectedHardware == null && !setupTestMode) {
                    startupRequest = CreateHardwareRequest();
                    fullStartupCache = hardwareCapabilityCore.TryRestorePersistent(startupRequest,out startupCaps);
                }
            } catch(Exception ex) { Trace.WriteLine("Startup capability cache: " + ex.Message); }
            if(startupCaps != null && startupCaps.Ready) {
                hardwareCaps = startupCaps; hardwareCapsReady = true;
                hardwareDetectionInProgress = !fullStartupCache;
                hardwareNativeAppliedKey = hardwareCapabilityCore.LastLookupNativeKey;
                hardwareActiveNativeKey = hardwareNativeAppliedKey;
                hardwareFrucAppliedKey = startupCaps.FrucReady ? hardwareCapabilityCore.LastLookupFrucKey : null;
                hardwareActiveFrucKey = hardwareCapabilityCore.LastLookupFrucKey;
                hardwareAppliedKey = hardwareCapabilityCore.LastLookupRequestKey;
                hardwareActiveKey = hardwareAppliedKey;
                ApplyHardwareCapabilities();
                AppendLog("[Hardware] " + startupCaps.GpuName + Environment.NewLine);
                btnStart.Enabled = true;
                StartupTiming.Mark("hardware.cache.restore", "full=" + fullStartupCache + " native=0 fruc=0 children=0");
            }
            StartupTiming.Mark("initial.ui.end");
            InitializeTheme();
            StartupTiming.Mark("theme.end");
            InitializeWindowMemory();
            if(!hardwareCapsReady) {
                hardwareDetectionInProgress = true;
                btnStart.Enabled = false;
                SetCapabilityStatusPending();
                statusHardware.Text = UiText("正在初始化资源…", "Initializing resources...");
            }
            FormClosed += delegate { startupClosing = true; CloseOwnedGpuPreview(); Application.Idle -= OnStartupIdle; };
            StartupTiming.Attach(this);
            Application.Idle += OnStartupIdle;
            StartupTiming.Mark("constructor.end");
            FormClosed += delegate
            {
                if (mediaProbeCore != null)
                {
                    mediaProbeCore.Completed -= OnMediaProbeCompleted;
                    mediaProbeCore.Dispose();
                    mediaProbeCore = null;
                }
                if (av1GrainInspectCore != null)
                {
                    av1GrainInspectCore.Completed -= OnAv1GrainInspectCompleted;
                    av1GrainInspectCore.Dispose();
                    av1GrainInspectCore = null;
                }
                bool queueActive = bridgeTaskCoordinator != null && bridgeTaskCoordinator.IsActive;
                if (bridgeTaskCoordinator != null)
                {
                    bridgeTaskCoordinator.StateChanged -= OnBridgeTaskStateChanged;
                    bridgeTaskCoordinator.ItemCompleted -= OnQueueItemCompleted;
                    bridgeTaskCoordinator.LogLine -= OnBridgeExecutionLogLine;
                    bridgeTaskCoordinator.ProgressChanged -= OnBridgeExecutionProgressChanged;
                    bridgeTaskCoordinator.Completed -= OnBridgeExecutionCompleted;
                    bridgeTaskCoordinator.Dispose();
                    bridgeTaskCoordinator = null;
                }
                if (!queueActive) WorkshopTemporaryTables.CloseSession();
                if (hardwareCapabilityCore != null)
                {
                    hardwareCapabilityCore.Completed -= OnHardwareCapabilityCompleted;
                    hardwareCapabilityCore.Dispose();
                    hardwareCapabilityCore = null;
                }
                if (fullLog != null) fullLog.Dispose();
                if (taskLog != null) taskLog.Dispose();
            };
        }

        private static string FindAppRoot(string start)
        {
            return NativeStartupCore.FindAppRoot(start);
        }

        private Font UiFont(float size, FontStyle style)
        {
            return new Font("Segoe UI", size, style, GraphicsUnit.Point);
        }

        private void BuildUi()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
#if FGS_COMPACT
            Text = "Film Grain Studio - Compact";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1320, 800);
            // Keep the footer and header reachable on small displays. The central
            // viewport scrolls rather than squeezing existing parameter editors.
            MinimumSize = new Size(900, 680);
#else
            Text = "Film Grain Studio";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1320, 840);
            // The default layout is the smallest supported layout (includes window borders).
            MinimumSize = Size;
#endif
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = UiFont(9f, FontStyle.Regular);
            AllowDrop = true;
            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;

            TryLoadIcon();

#if FGS_COMPACT
            TableLayoutPanel root = compactRoot = new CompactRootPanel(this);
#else
            TableLayoutPanel root = new TableLayoutPanel();
#endif
            root.Dock = DockStyle.Fill;
            root.Margin = Padding.Empty;
            root.Padding = Padding.Empty;
            root.ColumnCount = 1;
            root.RowCount = 4;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
#if FGS_COMPACT
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
#else
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
#endif
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            Controls.Add(root);

            root.Controls.Add(BuildHeader(), 0, 0);
            root.Controls.Add(BuildMainArea(), 0, 1);
            root.Controls.Add(BuildFooter(), 0, 2);
            root.Controls.Add(BuildStatusStrip(), 0, 3);
        }

        private Control BuildHeader()
        {
            Panel header = new Panel();
            header.Dock = DockStyle.Fill;
            header.BackColor = ColorHeader;

            Label subtitle = new ThemeLabel();
            subtitle.Name = "COMPACT_TECH_HEADER";
            subtitle.Text = "AV1 / HEVC / H.264 NVENC Grain · EchoFG / OpenSVPFlow / FRUC / AI Frame Generation · LUT · Art Frame";
            subtitle.ForeColor = Color.FromArgb(205, 214, 224);
            subtitle.Font = UiFont(9f, FontStyle.Regular);
            subtitle.AutoSize = false;
            subtitle.AutoEllipsis = true;
            subtitle.TextAlign=ContentAlignment.MiddleLeft;
            header.Controls.Add(subtitle);

            Button btnConfig = HeaderButton(lang.T("button.config"), 92);
            Button btnAdvanced = HeaderButton(lang.T("button.advanced"), 92);
            Button btnProxy = HeaderButton(UiText("网络代理", "Network"), 92);
            btnConfig.Click += delegate { ShowPathConfigurationDialog(); };
            btnAdvanced.Click += delegate { ShowAdvancedSettingsDialog(); };
            btnProxy.Click += delegate { ShowNetworkProxyDialog(); };
            header.Controls.Add(btnConfig);
            header.Controls.Add(btnAdvanced);
            header.Controls.Add(btnProxy);

            cmbLanguage = new ThemeComboBox();
            cmbLanguage.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbLanguage.Size = new Size(116, 28);
            cmbLanguage.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            foreach (LanguageChoice item in languages) cmbLanguage.Items.Add(item);
            for (int i = 0; i < languages.Count; i++)
            {
                if (string.Equals(languages[i].Code, lang.Preference, StringComparison.OrdinalIgnoreCase))
                {
                    cmbLanguage.SelectedIndex = i;
                    break;
                }
            }
            cmbLanguage.Enabled = true;
            ToolTip tip = new ThemeToolTip();
            tip.SetToolTip(cmbLanguage, lang.T("language.tooltip"));
            cmbLanguage.SelectedIndexChanged += delegate
            {
                LanguageChoice selected = cmbLanguage.SelectedItem as LanguageChoice;
                if (selected == null) return;
                if (string.Equals(selected.Code, config.Get("LANGUAGE"), StringComparison.OrdinalIgnoreCase)) return;
                try
                {
                    config.SaveValue("LANGUAGE", selected.Code);
                    if (log != null) AppendLog("[Config] LANGUAGE=" + selected.Code + Environment.NewLine);
                    FgsMessageBox.Show(this, lang.T("language.restart_required"), lang.T("language.title"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    FgsMessageBox.Show(this, ex.Message, lang.T("language.title"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };
            header.Controls.Add(cmbLanguage);

            tip.SetToolTip(subtitle,subtitle.Text);

            EventHandler place = delegate
            {
                Func<int,int> px = value => (int)Math.Round(value * header.DeviceDpi / 96.0);
                int gap=px(8);
                btnConfig.Left = header.ClientSize.Width - btnConfig.Width - px(20);
                btnConfig.Top = Math.Max(0,(header.ClientSize.Height-btnConfig.Height)/2);
                btnAdvanced.Left = btnConfig.Left - btnAdvanced.Width - gap;
                btnAdvanced.Top = btnConfig.Top;
                btnProxy.Left = btnAdvanced.Left - btnProxy.Width - gap;
                btnProxy.Top = btnConfig.Top;
                cmbLanguage.Left = btnProxy.Left - cmbLanguage.Width - gap;
                cmbLanguage.Top = Math.Max(0,(header.ClientSize.Height-cmbLanguage.Height)/2);
                subtitle.Bounds=new Rectangle(px(12),0,Math.Max(1,cmbLanguage.Left-px(12)-gap),header.ClientSize.Height);
            };
            header.Resize += place;
            place(null, EventArgs.Empty);
            return header;
        }

        private Button HeaderButton(string text, int width)
        {
            Button b = new ThemeButton();
#if FGS_COMPACT
            b.Tag = "CompactHeaderButton";
#endif
            b.Text = text;
            b.Size = new Size(width, 30);
            b.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Color.FromArgb(110, 126, 145);
            b.ForeColor = Color.White;
            b.BackColor = Color.FromArgb(58, 72, 90);
            return b;
        }

        // The queue and footer are never reparented or recreated when switching tabs.
        private sealed class MainPageViewport : Panel
        {
            internal MainPageViewport()
            {
                SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
                AutoScroll = true; Dock = DockStyle.Fill; Margin = Padding.Empty;
            }
        }

        private Control BuildMainArea()
        {
            var main = new TableLayoutPanel { Name="MAIN_SHARED_LAYOUT", Dock=DockStyle.Fill,
                Margin=Padding.Empty, Padding=new Padding(8,6,8,4), ColumnCount=2, RowCount=1 };
            main.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,420));
            main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            main.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            main.Controls.Add(BuildInputGroup(),0,0);
            mainTabs=new ThemeTabControl { Name="MAIN_TABS", Dock=DockStyle.Fill, Margin=Padding.Empty,
                SizeMode=TabSizeMode.Fixed, ItemSize=new Size(150,25) };
            var settingsPage=new TabPage(UiText("编码设置","Encoding settings")) { Name="MAIN_SETTINGS_PAGE", Padding=Padding.Empty, UseVisualStyleBackColor=false };
            var monitorPage=new TabPage(UiText("运行监控","Run monitor")) { Name="MAIN_MONITOR_PAGE", Padding=Padding.Empty, UseVisualStyleBackColor=false };
#if FGS_COMPACT
            var settings=BuildMainPage("COMPACT_MAIN_VIEWPORT","COMPACT_MAIN_LAYOUT",BuildEncodeGroup(),BuildRightArea(),620,1260);
#else
            var settings=BuildMainPage("COMPACT_MAIN_VIEWPORT","COMPACT_MAIN_LAYOUT",BuildEncodeGroup(),BuildRightArea(),660,1340);
#endif
            var hardware=new ThemeGroupBox { Text=UiText("硬件监控","Hardware monitor"), Dock=DockStyle.Fill, Margin=new Padding(3) };
            var resourceViewport=new MainPageViewport { Name="MAIN_RESOURCE_VIEWPORT" };
            var resource=new ResourceMonitorPanel(UiText("内存","RAM"),UiText("显存","VRAM")) {
                Name="COMPACT_RESOURCE_MONITOR", Font=UiFont(9f,FontStyle.Regular), Dock=DockStyle.Top, Margin=Padding.Empty };
            resourceViewport.Controls.Add(resource);
            hardware.Controls.Add(resourceViewport);
            var monitor=BuildMainPage("MAIN_MONITOR_VIEWPORT","MAIN_MONITOR_LAYOUT",hardware,BuildRunStatusArea(),500,500,false,BuildLogArea(),
                delegate { return resource.Height+(int)Math.Round(34.0*resource.DeviceDpi/96.0); });
            int resourceHeight=resource.Height;
            resource.SizeChanged+=delegate { if(resource.Height!=resourceHeight){resourceHeight=resource.Height;monitor.PerformLayout();} };
            settingsPage.Controls.Add(settings); monitorPage.Controls.Add(monitor);
            mainTabs.TabPages.Add(settingsPage); mainTabs.TabPages.Add(monitorPage);
            main.Controls.Add(mainTabs,1,0);
            main.Layout+=delegate {
#if FGS_COMPACT
                if(CompactIconic)return;
#endif
                int desired=Math.Max((int)Math.Round(372.0*main.DeviceDpi/96.0),(int)(main.ClientSize.Width*0.32));
                if(Math.Abs(main.ColumnStyles[0].Width-desired)>0.5)main.ColumnStyles[0].Width=desired;
            };
            mainTabs.SelectedIndexChanged+=delegate {
                if(mainTabs.SelectedIndex==1) { monitor.PerformLayout(); ResizeTimelineColumns(); ScrollLogToEnd(); }
                else settings.PerformLayout();
            };
            return main;
        }

        private Control BuildMainPage(string viewportName,string layoutName,Control left,Control right,int wideHeight,int narrowHeight,bool stackOnNarrow=true, Control bottom=null, Func<int> topHeight=null)
        {
            var viewport=new MainPageViewport { Name=viewportName };
            var content=new TableLayoutPanel { Name=layoutName, Dock=DockStyle.None,
                Margin=Padding.Empty, Anchor=AnchorStyles.Top|AnchorStyles.Left, ColumnCount=2, RowCount=bottom==null?1:2 };
            content.Controls.Add(left,0,0); content.Controls.Add(right,1,0);
            if(bottom!=null){content.Controls.Add(bottom,0,1);content.SetColumnSpan(bottom,2);}
            viewport.Controls.Add(content);
            bool arranging=false; bool? narrowMode=null; int layoutDpi=0;
            viewport.Layout+=delegate {
                if(arranging || viewport.IsDisposed || viewport.Width<1 || viewport.Height<1)return;
#if FGS_COMPACT
                if(CompactIconic || !CompactUsableSize(ClientSize.Width,ClientSize.Height))return;
#endif
                arranging=true;
                try {
                    int dpi=viewport.DeviceDpi;
                    Func<int,int> px=value=>(int)Math.Round(value*dpi/96.0);
                    bool narrow=stackOnNarrow && viewport.Width<px(830);
                    if(narrowMode!=narrow || layoutDpi!=dpi) {
                        content.SuspendLayout();
                        try {
                            content.ColumnStyles.Clear(); content.RowStyles.Clear();
                            if(narrow) {
                                content.RowCount=2; content.SetCellPosition(right,new TableLayoutPanelCellPosition(0,1));
                                content.ColumnCount=1;
                                content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
                                content.RowStyles.Add(new RowStyle(SizeType.Absolute,px(wideHeight)));
                                content.RowStyles.Add(new RowStyle(SizeType.Percent,100));
                            } else {
                                content.ColumnCount=2; content.SetCellPosition(right,new TableLayoutPanelCellPosition(1,0));
                                content.RowCount=bottom==null?1:2;
                                content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,51));
                                content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,49));
                                if(bottom==null)content.RowStyles.Add(new RowStyle(SizeType.Percent,100));
                                else {content.RowStyles.Add(new RowStyle(SizeType.Absolute,px(340)));content.RowStyles.Add(new RowStyle(SizeType.Percent,100));}
                            }
                            narrowMode=narrow; layoutDpi=dpi;
                            viewport.AutoScrollPosition=Point.Empty;
                        } finally { content.ResumeLayout(true); }
                    }
                    Size minimum=new Size(px(narrow?420:stackOnNarrow?805:520),px(narrow?narrowHeight:wideHeight));
                    if(content.MinimumSize!=minimum)content.MinimumSize=minimum;
                    int width=viewport.Width-(viewport.Height<minimum.Height?SystemInformation.VerticalScrollBarWidth:0);
                    Size desired=new Size(Math.Max(minimum.Width,width),Math.Max(minimum.Height,viewport.ClientSize.Height));
                    if(bottom!=null){
                        int wanted=Math.Min(Math.Max(px(340),topHeight==null?px(340):topHeight()),Math.Max(px(340),desired.Height-px(160)));
                        if(Math.Abs(content.RowStyles[0].Height-wanted)>0.5)content.RowStyles[0].Height=wanted;
                    }
                    if(content.Size!=desired)content.Size=desired;
                } finally { arranging=false; }
            };
            return viewport;
        }

        private Control BuildInputGroup()
        {
            GroupBox box = new ThemeGroupBox();
            box.Text = lang.T("input.group");
            box.Dock = DockStyle.Fill;
            box.Margin = new Padding(0, 0, 6, 0);

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.Padding = new Padding(7, 6, 7, 7);
            layout.ColumnCount = 1;
            layout.RowCount = 5;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 74));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
            box.Controls.Add(layout);

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.Dock = DockStyle.Fill;
            buttons.FlowDirection = FlowDirection.LeftToRight;
            buttons.WrapContents = false;
#if FGS_COMPACT
            Button add = new ThemeButton(); add.Text = lang.T("button.add"); add.Size = new Size(86, 29);
            Button remove = new ThemeButton(); remove.Text = lang.T("button.remove"); remove.Size = new Size(76, 29);
            Button clear = new ThemeButton(); clear.Text = lang.T("button.clear"); clear.Size = new Size(56, 29);
            add.Click += delegate { ClearExistingOutputNotice(); AddFilesWithDialog(); };
            remove.Click += delegate { ClearExistingOutputNotice(); RemoveSelected(); };
            clear.Click += delegate { ClearExistingOutputNotice(); ClearInputFiles(); };
            buttons.Controls.Add(add); buttons.Controls.Add(remove); buttons.Controls.Add(clear);
            btnAv1Bake = new ThemeButton { Text = UiText("AV1 烘焙...", "AV1 Bake..."), Size = new Size(100,29), Enabled = false };
#else
            Button add = new ThemeButton(); add.Text = lang.T("button.add"); add.Size = new Size(92, 29);
            Button remove = new ThemeButton(); remove.Text = lang.T("button.remove"); remove.Size = new Size(82, 29);
            Button clear = new ThemeButton(); clear.Text = lang.T("button.clear"); clear.Size = new Size(62, 29);
            add.Click += delegate { ClearExistingOutputNotice(); AddFilesWithDialog(); };
            remove.Click += delegate { ClearExistingOutputNotice(); RemoveSelected(); };
            clear.Click += delegate { ClearExistingOutputNotice(); ClearInputFiles(); };
            buttons.Controls.Add(add); buttons.Controls.Add(remove); buttons.Controls.Add(clear);
            btnAv1Bake = new ThemeButton { Text = UiText("AV1 烘焙...", "AV1 Bake..."), Size = new Size(106,29), Enabled = false };
#endif
            btnAv1Bake.Click += delegate { ShowAv1BakeDialog(); }; buttons.Controls.Add(btnAv1Bake);
            var inputBars=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Margin=new Padding(0) };
            inputBars.RowStyles.Add(new RowStyle(SizeType.Absolute,36));inputBars.RowStyles.Add(new RowStyle(SizeType.Absolute,34));
            inputBars.Controls.Add(buttons,0,0);inputBars.Controls.Add(BuildFileSettingsBar(),0,1);
            layout.Controls.Add(inputBars, 0, 0);

            listFiles = new ThemeListView { MiddleEllipsisFirstColumn = true };
            listFiles.Dock = DockStyle.Fill;
            listFiles.View = View.Details;
            listFiles.FullRowSelect = true;
            listFiles.GridLines = true;
            listFiles.HideSelection = false;
            listFiles.AllowDrop = true;
            listFiles.ShowItemToolTips = false;
            InitializeQueueFileHints();
            listFiles.Columns.Add(lang.T("input.column.filename"), 178);
            listFiles.Columns.Add(lang.T("input.column.size"), 72);
            listFiles.Columns.Add(UiText("状态","Status"), 90);
            listFiles.ClientSizeChanged += delegate { FitFileColumns(); };
            listFiles.ColumnWidthChanged += delegate {
                int total=0;foreach(ColumnHeader column in listFiles.Columns)total+=column.Width;
                if(!fittingFileColumns && total>Math.Max(0,listFiles.ClientSize.Width-4))FitFileColumns();
            };
            listFiles.ColumnWidthChanging += delegate(object sender, ColumnWidthChangingEventArgs e) {
                int total=0; for(int i=0;i<listFiles.Columns.Count;i++) total += i==e.ColumnIndex ? e.NewWidth : listFiles.Columns[i].Width;
                if(total>Math.Max(0,listFiles.ClientSize.Width-4)) { e.Cancel=true; e.NewWidth=listFiles.Columns[e.ColumnIndex].Width; }
            };
            FitFileColumns();
            listFiles.DragEnter += OnDragEnter;
            listFiles.DragDrop += OnDragDrop;
            listFiles.SelectedIndexChanged += delegate { ClearExistingOutputNotice(); SelectFileEditor(); UpdateSelectedInfo(); UpdateNoReencodeAvailability();
                if(compactBorderSnapshotKey!=null)UpdateFilmBorderButton(); };
            listFiles.MouseDoubleClick += delegate(object sender,MouseEventArgs e) {
                if(e.Button==MouseButtons.Left && listFiles.GetItemAt(e.X,e.Y)!=null)ResetSelectedQueueStatus();
            };
            ((ThemeListView)listFiles).ColumnHeaderDoubleClick += delegate(object sender,ColumnClickEventArgs e) { SortQueueFiles(e.Column); };
            layout.Controls.Add(listFiles, 0, 1);
            chkQueueHistory = new ThemeCheckBox { Name = "QUEUE_SHOW_HISTORY", Text = UiText("队列完成后显示详细记录", "Show detailed record when queue finishes"), Dock = DockStyle.Fill, Checked = false, Margin = new Padding(3, 2, 0, 0) };
            layout.Controls.Add(chkQueueHistory, 0, 2);

            GroupBox info = new ThemeGroupBox();
            info.Text = lang.T("input.info_group");
            info.Dock = DockStyle.Fill;
            info.Margin = new Padding(0, 5, 0, 3);
            lblMediaInfo = new ThemeLabel();
            lblMediaInfo.Dock = DockStyle.Fill;
            lblMediaInfo.Padding = new Padding(7, 4, 7, 3);
            lblMediaInfo.TextAlign = ContentAlignment.TopLeft;
            lblMediaInfo.ForeColor = ColorMuted;
            lblMediaInfo.Font = UiFont(8.5f, FontStyle.Regular);
            lblMediaInfo.Text = lang.T("input.info_prompt");
            info.Controls.Add(lblMediaInfo);
            layout.Controls.Add(info, 0, 3);

            TableLayoutPanel inputStatus = new TableLayoutPanel();
            inputStatus.Dock = DockStyle.Fill;
            inputStatus.ColumnCount = 1;
            inputStatus.RowCount = 2;
            inputStatus.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
            inputStatus.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            LinkLabel note = lblInputNote = new LinkLabel();
            note.Dock = DockStyle.Fill;
            note.ForeColor = ColorMuted;
            note.LinkColor = ColorAccent;
            note.ActiveLinkColor = ColorAccent;
            note.VisitedLinkColor = ColorAccent;
            note.TextAlign = ContentAlignment.MiddleLeft;
            note.Margin = Padding.Empty;
            note.Padding = new Padding(6, 0, 4, 0);
            note.AutoEllipsis = true;
            note.LinkClicked += delegate { OpenConfiguredOutputDirectory(); };
            var outputNoticeRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            outputNoticeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            outputNoticeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
            outputNoticeRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            lblExistingOutput = new ThemeLabel { Dock = DockStyle.Fill, Margin = Padding.Empty,
                Padding = new Padding(0, 0, 4, 0), TextAlign = ContentAlignment.MiddleRight,
                ForeColor = Color.FromArgb(189, 42, 42), Font = UiFont(8.5f, FontStyle.Bold),
                Text = lang.T("input.note_conflict"), Visible = false };
            outputNoticeRow.Controls.Add(note, 0, 0);
            outputNoticeRow.Controls.Add(lblExistingOutput, 1, 0);
            UpdateOutputDirectoryNote();
            inputStatus.Controls.Add(outputNoticeRow, 0, 0);
            lblHdrRoute = new ThemeLabel();
            lblHdrRoute.Dock = DockStyle.Fill;
            lblHdrRoute.ForeColor = ColorMuted;
            lblHdrRoute.Font = UiFont(8.5f, FontStyle.Bold);
            lblHdrRoute.Padding = new Padding(6, 0, 4, 0);
            lblHdrRoute.AutoEllipsis = true;
            lblHdrRoute.Text = lang.T("input.hdr_route_pending");
            inputStatus.Controls.Add(WithAdvancedShortcut(lblHdrRoute, 2, "HDR", out btnHdrShortcut), 0, 1);
            btnHdrShortcut.Visible = false;
            layout.Controls.Add(inputStatus, 0, 4);
            return box;
        }

        private void UpdateOutputDirectoryNote()
        {
            if (lblInputNote == null) return;
            string customPath = config.Get("OUTPUT_CUSTOM_DIR");
            bool custom = string.Equals(config.Get("OUTPUT_MODE"), "CUSTOM", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(customPath);
            string destination = lang.T(custom ? "input.note_custom" : "input.note_source");
            lblInputNote.Text = LF("input.note", destination);
            lblInputNote.Links.Clear();
            if (custom)
            {
                int offset = lblInputNote.Text.IndexOf(destination, StringComparison.Ordinal);
                if (offset >= 0) lblInputNote.Links.Add(offset, destination.Length);
            }
            lutToolTip.SetToolTip(lblInputNote, custom ? LF("input.note_custom_tip", customPath) : lblInputNote.Text);
        }

        private void OpenConfiguredOutputDirectory()
        {
            if (!string.Equals(config.Get("OUTPUT_MODE"), "CUSTOM", StringComparison.OrdinalIgnoreCase)) return;
            string directory = config.Get("OUTPUT_CUSTOM_DIR");
            if (!Directory.Exists(directory))
            {
                FgsMessageBox.Show(this, LF("error.output_unavailable", directory, "Directory not found"), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try { Process.Start(new ProcessStartInfo { FileName = directory, UseShellExecute = true, Verb = "open" }); }
            catch (Exception ex) { FgsMessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        private void ClearExistingOutputNotice()
        {
            if (lblExistingOutput != null) lblExistingOutput.Visible = false;
            lock (runUiSync) pendingExistingOutput = null;
        }

        private static string FindExistingOutputPath(string reason)
        {
            if (string.IsNullOrEmpty(reason)) return null;
            string[] markers = { "native output already exists:", "native AV1 no-reencode output already exists:",
                "Output already exists:", "烘焙输出已存在，不覆盖：" };
            foreach (string marker in markers)
            {
                int index = reason.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (index < 0) continue;
                string path = reason.Substring(index + marker.Length).TrimStart();
                int lineEnd = path.IndexOfAny(new[] { '\r', '\n' });
                if (lineEnd >= 0) path = path.Substring(0, lineEnd);
                path = path.Trim();
                return path.Length == 0 ? null : path;
            }
            return null;
        }

        private void ShowExistingOutputNotice(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || lblExistingOutput == null) return;
            lblExistingOutput.Visible = true;
            lutToolTip.SetToolTip(lblExistingOutput, path);
        }

#if FGS_COMPACT
        // A native ComboBox has a fixed editor height even in a taller table
        // row. Match its actual top and height, not the row's midpoint.
        private static void AlignCompactComboButton(ComboBox combo, Button button, TableLayoutPanel row)
        {
            button.Dock=DockStyle.None;
            button.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
            EventHandler align=delegate {
                Padding margin=button.Margin;
                margin.Top=combo.Margin.Top; margin.Bottom=0;
                if(button.Margin!=margin)button.Margin=margin;
                if(button.Height!=combo.Height)button.Height=combo.Height;
            };
            row.Layout+=delegate {align(null,EventArgs.Empty);};
            combo.SizeChanged+=align;
            align(null,EventArgs.Empty);
        }

#endif
        private Control WithAdvancedShortcut(Control content, int tabIndex, string page, out Button shortcut)
        {
            TableLayoutPanel row = new TableLayoutPanel();
            row.Dock = DockStyle.Fill; row.Margin = Padding.Empty;
            row.ColumnCount = 2; row.RowCount = 1;
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28));
            content.Dock = DockStyle.Fill;
            shortcut = new ThemeButton();
#if FGS_COMPACT
            shortcut.Text = "..."; shortcut.TextAlign = ContentAlignment.MiddleCenter;
            shortcut.Dock = DockStyle.None; shortcut.Anchor=AnchorStyles.Left|AnchorStyles.Right;
            shortcut.Margin = new Padding(0,0,3,0);
            var shortcutButton=shortcut;
            if(tabIndex!=2)row.Layout+=delegate {
                int h=cmbSpeed!=null?cmbSpeed.PreferredHeight:Math.Max(1,row.Font.Height+6);
                if(shortcutButton.Height!=h)shortcutButton.Height=h;
            };
#else
            shortcut.Text = "..."; shortcut.TextAlign = ContentAlignment.MiddleCenter; shortcut.Dock = DockStyle.Fill;
            shortcut.Margin = Padding.Empty;
#endif
            shortcut.Padding = Padding.Empty;
            shortcut.FlatStyle = FlatStyle.Flat; shortcut.FlatAppearance.BorderSize = 0;
            shortcut.FlatAppearance.MouseOverBackColor = Color.FromArgb(220, 235, 250);
            shortcut.ForeColor = Color.FromArgb(45, 110, 170);
            shortcut.Cursor = Cursors.Hand;
            if(tabIndex==0)shortcut.Name="ENCODER_SPEED_SHORTCUT";
            else if(tabIndex>0)shortcut.Name=tabIndex==2?"HDR_SETTINGS_SHORTCUT":"INTERPOLATION_SETTINGS_SHORTCUT";
            shortcut.AccessibleName = UiText("打开高级设置：", "Open advanced settings: ") + page;
            lutToolTip.SetToolTip(shortcut, shortcut.AccessibleName);
            shortcut.Click += delegate { if(tabIndex==0)ShowEncoderQuickSettings();else if(tabIndex<0)OpenCinematicCrop();else if(tabIndex==2)ShowHdrSourceShortcut();else ShowProcessingQuickSettings(false); };
            row.Controls.Add(content, 0, 0);
            if(tabIndex==2)
            {
                // An enabled, non-interactive label owns the hover area over the disabled shortcut.
#if FGS_COMPACT
                shortcut.Dock=DockStyle.Fill;
                var hitArea=new Panel {Dock=DockStyle.Fill,Margin=new Padding(0,2,3,2)};
#else
                var hitArea=new Panel {Dock=DockStyle.Fill,Margin=Padding.Empty};
#endif
                hdrUnavailableLabel=new ThemeLabel {
                    Dock=DockStyle.Fill,Margin=Padding.Empty,TextAlign=ContentAlignment.MiddleCenter,
                    ForeColor=ColorMuted,Visible=false,TabStop=false
                };
                hitArea.Controls.Add(shortcut);
                hitArea.Controls.Add(hdrUnavailableLabel);
                hdrUnavailableLabel.BringToFront();
                row.Controls.Add(hitArea,1,0);
            }
            else row.Controls.Add(shortcut,1,0);
            return row;
        }

        private Control BuildEncodeGroup()
        {
            GroupBox box = new ThemeGroupBox();
            box.Text = lang.T("encode.group");
            box.Dock = DockStyle.Fill;
            box.Margin = new Padding(6, 0, 6, 0);

            TableLayoutPanel t = new TableLayoutPanel();
            t.SuspendLayout();
            try {
            t.Dock = DockStyle.Fill;
#if FGS_COMPACT
            t.Padding = new Padding(5, 7, 5, 0);
            box.Padding=new Padding(3,3,3,2);
            t.ColumnCount = 2;
            t.RowCount = 14;
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < 13; i++) t.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
#else
            t.Padding = new Padding(5, 7, 5, 5);
            t.ColumnCount = 2;
            t.RowCount = 14;
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < 13; i++) t.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
#endif
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            box.Controls.Add(t);

            cmbCodec = Combo(new string[] { lang.T("codec.av1_default"), lang.T("codec.hevc_scan"), lang.T("codec.x264_default"), UiText("H.264 · NVENC", "H.264 · NVENC") }, 0);
            cmbContainer = Combo(new string[] { lang.T("container.mp4"), lang.T("container.mkv") }, 1);
            cmbSpeed = Combo(new string[] { lang.T("speed.fast"), lang.T("speed.standard") }, 0);
            chkSfe = Check(lang.T("encode.sfe"), false); chkSfe.Enabled = false;
            sfeToolTip.SetToolTip(chkSfe, "NVENC: Split Frame Encoding (SFE)");

            TableLayoutPanel bitrate = new TableLayoutPanel();
            bitrate.Dock = DockStyle.Fill; bitrate.Margin = Padding.Empty; bitrate.ColumnCount = 3; bitrate.RowCount = 1;
            bitrate.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
            bitrate.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 62));
            bitrate.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 106));
            cmbBitrate = ComboEditable(new string[] { "3000", "3500", "4000", "5000", "6000", "7000", "7500", "8000", "9000", "10000", "11000", "12000", "15000", "18000", "20000", "22000", "30000" }, "5000");
            cmbBitrate.DropDownWidth = 330;
            chkBitrateAuto = Check(lang.T("encode.auto"), true);
            chkHighMotion = Check(lang.T("encode.high_motion"), false);
            bitrate.Controls.Add(cmbBitrate, 0, 0); bitrate.Controls.Add(chkBitrateAuto, 1, 0); bitrate.Controls.Add(chkHighMotion, 2, 0);

            cmbFps = Combo(new string[] { lang.T("fps.auto_interlaced"), lang.T("fps.keep_source") }, 1);
            TableLayoutPanel interp = new TableLayoutPanel(); interp.Dock = DockStyle.Fill; interp.Margin = Padding.Empty;
            interp.ColumnCount = 3; interp.RowCount = 1;
            interp.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            interp.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            interp.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));
            interp.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            chkInterpolation = Check(lang.T("encode.enable"), false); chkInterpolation.Dock = DockStyle.Fill;
            cmbInterpolationMode = Combo(new string[] { "OpenSVPFlow · HDR", "MVUtensils · HDR", "OccFGv3 · HDR", "EchoFG · HDR", "RIFE AI · HDR", "NVEncC AI · HDR", "FRUC Vulkan · HDR", "NVEncC FRUC" }, 0);
            cmbInterpolationMode.Dock = DockStyle.Fill;
            cmbInterpolationMode.DrawMode = DrawMode.OwnerDrawFixed;
            cmbInterpolationMode.DrawItem += delegate(object sender, DrawItemEventArgs e)
            {
                if (e.Index < 0) return;
                e.DrawBackground();
                int stored = NvencInterpolationCore.StoredIndex(e.Index);
                bool disabled = stored == 2 && ((hardwareDetectionInProgress && !hardwareCapsReady) || hardwareCaps == null || !hardwareCaps.FrucReady || !hardwareCaps.FrucAvailable);
#if FGS_COMPACT
                ThemeDrawing.DrawText(e.Graphics, Convert.ToString(cmbInterpolationMode.Items[e.Index]), e.Font,
#else
                TextRenderer.DrawText(e.Graphics, Convert.ToString(cmbInterpolationMode.Items[e.Index]), e.Font,
#endif
                    e.Bounds, (disabled || (stored>=3 && NvencOptionReason(stored).Length>0)) ? SystemColors.GrayText : e.ForeColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                e.DrawFocusRectangle();
            };
            cmbInterpolationMode.DropDown += delegate { BeginNvencInspection(); };
            cmbInterpolationFps = ComboEditable(new string[] { "60", "59.94", "60000/1001", "2x", "1.5x" }, config.Get("INTERPOLATION_TARGET_FPS"));
            cmbInterpolationFps.Dock = DockStyle.Fill; cmbInterpolationFps.DropDownWidth = 130;
            lutToolTip.SetToolTip(cmbInterpolationFps, UiText("目标帧率：绝对帧率、分数帧率或源帧率倍率；默认 60。", "Target rate: absolute FPS, a rational rate, or source-rate multiplier; default 60."));
            cmbInterpolationFps.Text = config.Get("INTERPOLATION_TARGET_FPS"); cmbInterpolationFps.Enabled = false;
            cmbInterpolationFps.TextChanged += delegate { if(restoringFileEditor)return; if (config.Get("INTERPOLATION_TARGET_FPS") != cmbInterpolationFps.Text.Trim()) try { config.Save(new Dictionary<string,string> { { "INTERPOLATION_TARGET_FPS", cmbInterpolationFps.Text.Trim() } }); } catch { } UpdateMediaDrivenUi(GetSelectedMediaInfo()); UpdateBitrateDisplays(); };
            cmbInterpolationMode.SelectedIndexChanged += delegate { if(restoringFileEditor)return;
                if (updatingFrucUi) return;
                int stored=NvencInterpolationCore.StoredIndex(cmbInterpolationMode.SelectedIndex);
                if(stored>=3) {
                    string unavailable=NvencOptionReason(stored);
                    if(unavailable.Length>0) {
                        if(stored==6&&RifeInstallPromptRequired(unavailable)){
                            if(FgsMessageBox.Show(this,UiText("RIFE AI 运行环境未安装或不完整。","RIFE AI runtime is missing or incomplete.")+"\n\n"+unavailable,
                                Text,MessageBoxButtons.OKCancel,MessageBoxIcon.Information,MessageBoxDefaultButton.Button1,UiText("现在安装","Install now"))==DialogResult.OK)
                                ShowAdvancedSettingsDialog(3,"RIFE");
                        }else if(EchoBackendCore.IsStoredIndex(stored)||stored==6||stored==8){
                            // Keep the explicit selection; never silently replace the requested engine.
                            FgsMessageBox.Show(this,unavailable,Text,MessageBoxButtons.OK,MessageBoxIcon.Information);
                        }else{BeginNvencInspection();FgsMessageBox.Show(this,unavailable,Text,MessageBoxButtons.OK,MessageBoxIcon.Information);cmbInterpolationMode.SelectedIndex=0;return;}
                    }
                }
                if (stored == 2 &&
                    ((hardwareDetectionInProgress && !hardwareCapsReady) || hardwareCaps == null || !hardwareCaps.FrucReady || !hardwareCaps.FrucAvailable))
                {
                    FgsMessageBox.Show(this, FrucUiReason(), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    cmbInterpolationMode.SelectedIndex = 0;
                    return;
                }
                if (chkInterpolation.Checked) UpdateMediaDrivenUi(GetSelectedMediaInfo());
            };
            chkInterpolation.CheckedChanged += delegate { if(restoringFileEditor)return;
                if (chkInterpolation.Checked && cmbDeint != null && cmbDeint.SelectedIndex != 0) cmbDeint.SelectedIndex = 0;
                if (chkInterpolation.Checked && cmbInterpolationMode.SelectedIndex == 0 && (setupTestMode || (!File.Exists(Path.Combine(appRoot, "_OpenSVPFlow", ".venv", "Scripts", "vspipe.exe")) && !AllInputsBypassOpenSvp())))
                {
                    chkInterpolation.Checked = false;
                    if (FgsMessageBox.Show(this,
                        UiText("OpenSVPFlow 插帧运行环境缺失。现在打开首次运行设置安装吗？", "OpenSVPFlow is not installed. Open setup now?"),
                        Text, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                        SetupPhase1.ShowForInterpolation(this, appRoot, config, setupTestMode);
                    return;
                }
                cmbInterpolationMode.Enabled = true;
                UpdateMediaDrivenUi(GetSelectedMediaInfo());
                UpdateBitrateDisplays();
            };
            interp.Controls.Add(chkInterpolation, 0, 0); interp.Controls.Add(cmbInterpolationMode, 1, 0); interp.Controls.Add(cmbInterpolationFps, 2, 0);

            cmbDeint = Combo(new string[] { lang.T("deint.auto"), lang.T("deint.off") }, 0);
            cmbDeintMethod = Combo(new string[] { lang.T("deint.vulkan"), lang.T("deint.cuda"), lang.T("deint.w3fdif"), "QTGMC (Rust) Slower 2x", "QTGMC (Rust) Faster 2x", "QTGMC (Rust) Slower 1x", "QTGMC (Rust) Faster 1x" }, 1);
            cmbDeint.SelectedIndexChanged += delegate { if(restoringFileEditor)return; UpdateMediaDrivenUi(GetSelectedMediaInfo()); UpdateBitrateDisplays(); };
            chkCinematic = Check(UiText("影院样式","Cinema Style"), config.GetBool("CINEMATIC_STYLE_ENABLED"));
            cmbFrameMode = Combo(new string[] { lang.T("cinematic.letterbox"), lang.T("cinematic.crop") }, config.Get(CinematicFrameCore.CropModeKey)=="CROP"?1:0);

            btnSubtitle = new ThemeButton(); btnSubtitle.Text = lang.T("button.subtitle"); btnSubtitle.Dock = DockStyle.Fill; btnSubtitle.Margin = new Padding(3, 4, 8, 4);
            btnSubtitle.Click += delegate { ShowSubtitleDialog(); };
            RefreshSubtitleButton();

            lblFrameHelp = new ThemeLabel(); lblFrameHelp.Dock = DockStyle.Fill; lblFrameHelp.AutoEllipsis = true; lblFrameHelp.ForeColor = ColorMuted; lblFrameHelp.TextAlign = ContentAlignment.TopLeft; lblFrameHelp.Padding = new Padding(8, 6, 8, 0); lblFrameHelp.Text = lang.T("encode.frame_help");

            AddLabeledRow(t, 1, lang.T("encode.method"), BuildCodecPicker());
            AddLabeledRow(t, 2, lang.T("encode.container"), cmbContainer);
            Button speedShortcut;
            AddLabeledRow(t, 3, lang.T("encode.speed"), WithAdvancedShortcut(cmbSpeed, 0, lang.T("advanced.tab.encode"), out speedShortcut));
            speedShortcut.Visible = cmbCodec.SelectedIndex >= 0 && cmbCodec.SelectedIndex <= 3;
            cmbCodec.SelectedIndexChanged += delegate { speedShortcut.Visible = cmbCodec.SelectedIndex >= 0 && cmbCodec.SelectedIndex <= 3; };
            var rateModes = new FlowLayoutPanel { Dock=DockStyle.Fill, Margin=Padding.Empty, Padding=new Padding(9,0,0,0), WrapContents=false };
            chkSfe.Dock=DockStyle.None;chkSfe.AutoSize=true;
            chkCq=Check(UiText("CQ 模式", "CQ mode"),false);chkCq.AutoSize=true;
            chkGpuDecode=Check(UiText("GPU 硬件解码", "GPU hardware decoding"),config.GetBool("GPU_DECODE"));chkGpuDecode.AutoSize=true;
            sfeToolTip.SetToolTip(chkGpuDecode,UiText("尝试使用 GPU 解码源视频；不支持时自动回退软解并记录原因。实际启用的输出文件带 _HWD。默认关闭，可用于速度对比。", "Try GPU source decoding; unsupported inputs fall back to software with a logged reason. Hardware outputs include _HWD. Off by default for comparison."));
            chkGpuDecode.CheckedChanged+=delegate {if(restoringFileEditor)return;try{config.SaveValue("GPU_DECODE",chkGpuDecode.Checked?"true":"false");}catch(Exception ex){FgsMessageBox.Show(this,ex.Message);}};
            foreach(CheckBox option in new[]{chkSfe,chkCq,chkGpuDecode}) {
                option.Dock=DockStyle.None;option.AutoSize=true;option.Anchor=AnchorStyles.Left;
#if FGS_COMPACT
                option.Margin=new Padding(4,4,3,2);
#else
                option.Margin=new Padding(4,7,3,3);
#endif
                rateModes.Controls.Add(option);
            }
            t.Controls.Add(rateModes,0,4);t.SetColumnSpan(rateModes,2);
            chkCq.CheckedChanged += delegate {
                if(restoringFileEditor||updatingBitrateUi)return;
                int index=cmbCodec.SelectedIndex;if(index!=0&&index!=1&&index!=3&&!NewCpuSelected())return;
                config.SaveValue(RateControlKey("RATE_CONTROL"),chkCq.Checked?"CQ":"VBR");
                LoadBitrateStateForCodec();UpdateBitrateDisplays();
            };
            AddLabeledRow(t, 5, lang.T("encode.bitrate"), bitrate);
            rateControlLabel=t.GetControlFromPosition(0,5);
            AddLabeledRow(t, 6, lang.T("encode.fps"), cmbFps);
            Button interpShortcut;
            AddLabeledRow(t, 7, lang.T("encode.interpolation"), WithAdvancedShortcut(interp, 1, lang.T("advanced.tab.interp"), out interpShortcut));
            AddLabeledRow(t, 8, lang.T("encode.deinterlace"), cmbDeint);
            var deintMenu=new ContextMenuStrip();
            foreach(string parity in new[]{"AUTO","TFF","BFF"})
            {
                var field=parity;
                var item=new ToolStripMenuItem(UiText("QTGMC 场序：","QTGMC field order: ")+field);
                item.Click+=delegate {config.SaveValue("QTGMC_PARITY",field);};
                deintMenu.Items.Add(item);
            }
            deintMenu.Opening+=delegate {foreach(ToolStripMenuItem item in deintMenu.Items)item.Checked=item.Text.EndsWith(config.Get("QTGMC_PARITY"),StringComparison.Ordinal) ;};
            cmbDeintMethod.ContextMenuStrip=deintMenu;
            lutToolTip.SetToolTip(cmbDeintMethod,UiText("QTGMC：右键选择场序 Auto / TFF / BFF","QTGMC: right-click to set field order Auto / TFF / BFF"));
            AddLabeledRow(t, 9, lang.T("encode.deinterlace_method"), cmbDeintMethod);
            Button cinematicShortcut;
            Control cinematicRow = WithAdvancedShortcut(chkCinematic, -1, UiText("可视化裁剪", "Visual crop"), out cinematicShortcut);
            cinematicShortcut.Enabled = chkCinematic.Checked;
            chkCinematic.CheckedChanged += delegate {
                cinematicShortcut.Enabled = chkCinematic.Checked;
                if(restoringFileEditor)return;
                try { config.SaveValue("CINEMATIC_STYLE_ENABLED",chkCinematic.Checked?"true":"false"); }
                catch(Exception ex) {
                    restoringFileEditor=true;
                    try { chkCinematic.Checked=config.GetBool("CINEMATIC_STYLE_ENABLED"); }
                    finally { restoringFileEditor=false; }
                    FgsMessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
                }
                RefreshPreprocessUi();
            };
            cmbFrameMode.SelectionChangeCommitted += delegate {
                if(restoringFileEditor)return;
                try {config.SaveValue(CinematicFrameCore.CropModeKey,cmbFrameMode.SelectedIndex==1?"CROP":"LETTERBOX");}
                catch(Exception ex) {
                    cmbFrameMode.SelectedIndex=config.Get(CinematicFrameCore.CropModeKey)=="CROP"?1:0;
                    FgsMessageBox.Show(this,ex.Message);
                }
                RefreshPreprocessUi();
            };
            t.Controls.Add(cinematicRow,0,10);t.SetColumnSpan(cinematicRow,2);
#if FGS_COMPACT
            btnSubtitle.Margin=new Padding(3,0,3,0);
            btnSubtitle.Dock=DockStyle.None;btnSubtitle.Anchor=AnchorStyles.Left|AnchorStyles.Right;btnSubtitle.Height=cmbFrameMode.PreferredHeight;
#else
            btnSubtitle.Margin=new Padding(3,4,3,4);
#endif
            var framingAndSubtitle = new TableLayoutPanel {Dock=DockStyle.Fill,Margin=Padding.Empty,ColumnCount=2,RowCount=1};
            framingAndSubtitle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            framingAndSubtitle.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,112));
            framingAndSubtitle.Controls.Add(cmbFrameMode,0,0);
            framingAndSubtitle.Controls.Add(btnSubtitle,1,0);
#if FGS_COMPACT
            AlignCompactComboButton(cmbFrameMode,btnSubtitle,framingAndSubtitle);
            t.Controls.Add(framingAndSubtitle,0,11);
            t.SetColumnSpan(framingAndSubtitle,2);
            lutToolTip.SetToolTip(cmbFrameMode,lang.T("encode.framing"));
            btnPreprocess=new ThemeButton {Dock=DockStyle.Fill,Margin=new Padding(3,3,3,3)};
#else
            t.Controls.Add(framingAndSubtitle,0,11);
            t.SetColumnSpan(framingAndSubtitle,2);
            lutToolTip.SetToolTip(cmbFrameMode,lang.T("encode.framing"));
            btnPreprocess=new ThemeButton {Dock=DockStyle.Fill,Margin=new Padding(3,4,8,4)};
#endif
            btnPreprocess.Click+=delegate {ShowPreprocessDialog();};
            btnPreprocess.ContextMenuStrip=BuildPreprocessMenu();
            lutToolTip.SetToolTip(btnPreprocess, UiText("右键：关闭滤镜、缩放或剪裁。", "Right-click: turn off filters, resize or crop."));
            RefreshPreprocessButton();
            t.Controls.Add(btnPreprocess,0,0);t.SetColumnSpan(btnPreprocess,2);
            // Reuse ThemeButton; the existing four-bar painter now occupies one tighter row.
            btnFilmBorder = new ThemeButton { Name = "FILM_BORDER_BUTTON",
                Text = UiText("添加边框", "Film Border"), Dock = DockStyle.Fill,
#if FGS_COMPACT
                Margin = new Padding(3,3,3,3) };
#else
                Margin = new Padding(3,4,8,4) };
#endif
            btnFilmBorder.Click += delegate { OpenFilmBorderSettings(); };
            var borderMenu = new ContextMenuStrip();
            var compositionBorder=borderMenu.Items.Add(UiText("合成模式…","Composition..."),null,delegate {OpenFilmBorderCompositionSettings();});
            var clearBorder = borderMenu.Items.Add(UiText("清空边框","Clear film border"),null,delegate {
                try {
                    config.SaveValue("FILM_BORDER_MODE",FilmBorderCatalogCore.Off);
                    borderPreviewPendingMode=null;
                    UpdateFilmBorderButton();
                    UpdateBitrateDisplays();
                    UpdateHdrRouteStatus(GetSelectedMediaInfo());
                    UpdateFileSettingsLabels();
                } catch(Exception ex) {FgsMessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
            });
            borderMenu.Opening += delegate(object sender, System.ComponentModel.CancelEventArgs e) {
                if (!btnFilmBorder.Enabled) { e.Cancel = true; return; }
                clearBorder.Enabled=!string.Equals(config.Get("FILM_BORDER_MODE"),FilmBorderCatalogCore.Off,StringComparison.OrdinalIgnoreCase);
                compositionBorder.Enabled=btnFilmBorder.Enabled && (bridgeTaskCoordinator==null || !bridgeTaskCoordinator.IsActive);
            };
            btnFilmBorder.ContextMenuStrip=borderMenu;
            lutToolTip.SetToolTip(btnFilmBorder, UiText(
                "左键：打开独立 GPU 边框预览和设置；右键：清空边框。",
                "Left-click: GPU border preview and settings; right-click: clear border."));
            t.Controls.Add(btnFilmBorder, 0, 12); t.SetColumnSpan(btnFilmBorder, 2);
            // Reuse the original in-column preview, with all remaining height available.
            var borderPreview = new Panel { Dock=DockStyle.Fill, Margin=new Padding(3,2,3,2), Name="COMPACT_BORDER_PREVIEW" };
            picCompactBorder = new PictureBox { Name="COMPACT_BORDER_THUMB", Size=new Size(128,72),
                Anchor=AnchorStyles.None, Margin=Padding.Empty, BackColor=Color.Black,
                BorderStyle=BorderStyle.None, SizeMode=PictureBoxSizeMode.Zoom, Cursor=Cursors.Hand };
            picCompactBorder.Paint+=delegate(object sender,PaintEventArgs e){
                using(var pen=new Pen(Color.FromArgb(125,125,125),1))
                    e.Graphics.DrawRectangle(pen,0,0,Math.Max(0,picCompactBorder.Width-1),Math.Max(0,picCompactBorder.Height-1));
            };
            picCompactBorder.Click+=delegate {if(btnFilmBorder.Enabled)OpenFilmBorderSettings();};
            picCompactBorder.Disposed+=delegate {var old=picCompactBorder.Image;picCompactBorder.Image=null;if(old!=null)old.Dispose();};
            lblCompactBorder = new ThemeLabel { Name="COMPACT_BORDER_CAPTION", Dock=DockStyle.Bottom, Height=18,
                AutoEllipsis=true, TextAlign=ContentAlignment.MiddleCenter, ForeColor=ColorMuted, Margin=Padding.Empty };
            borderPreview.Controls.Add(picCompactBorder);
            borderPreview.Controls.Add(lblCompactBorder);
            borderPreview.Layout+=delegate {
                int height=Math.Max(0,borderPreview.ClientSize.Height-lblCompactBorder.Height);
                int width=Math.Min(borderPreview.ClientSize.Width,height*16/9);
                bool show=width>=Math.Max(1,(int)Math.Round(24.0*borderPreview.DeviceDpi/96.0));
                if(show) {
                    int imageHeight=width*9/16;
                    var bounds=new Rectangle((borderPreview.ClientSize.Width-width)/2,(height-imageHeight)/2,width,imageHeight);
                    if(picCompactBorder.Bounds!=bounds)picCompactBorder.Bounds=bounds;
                }
                if(picCompactBorder.Visible!=show)picCompactBorder.Visible=show;
            };
            t.Controls.Add(borderPreview,0,13); t.SetColumnSpan(borderPreview,2);
            UpdateFilmBorderButton();

            cmbCodec.SelectedIndexChanged += delegate
            { if(restoringFileEditor)return;
                if (cmbCodec.SelectedIndex == 4 && !CanSelectNoReencode()) { UpdateNoReencodeAvailability(); return; }
                if (GuardUnavailableCodecSelection()) return;
                if (cmbCodec.SelectedIndex >= 0 && cmbCodec.SelectedIndex <= 3)
                    lastCodecIndex = cmbCodec.SelectedIndex;
                UpdateGrainForCodec();
                if (cmbCodec.SelectedIndex >= 0 && cmbCodec.SelectedIndex <= 3) LoadBitrateStateForCodec();
                UpdateNoReencodeUi();
                UpdateSpeedChoices();
                UpdateSfeUi();
                UpdateMediaDrivenUi(GetSelectedMediaInfo());
                UpdateBitrateDisplays();
                UpdateHardwareDependentControls();LoadBitrateStateForCodec();UpdateBitrateDisplays();
                UpdateFilmBorderButton();
            };
            cmbSpeed.SelectedIndexChanged += delegate { if(restoringFileEditor)return; UpdateSfeUi(); };
            cmbBitrate.TextChanged += delegate
            { if(restoringFileEditor)return;
                if (updatingBitrateUi || cmbCodec.SelectedIndex < 0 || cmbCodec.SelectedIndex > 3) return;
                if(IsCqSelected()) {SaveManualCq();return;}
                modeBitrate[cmbCodec.SelectedIndex] = cmbBitrate.Text.Trim();
                modeBitrateAuto[cmbCodec.SelectedIndex] = false;
                updatingBitrateUi = true;
                try { chkBitrateAuto.Checked = false; }
                finally { updatingBitrateUi = false; }
            };
            cmbBitrate.SelectionChangeCommitted += delegate { SaveManualCq(); };
            cmbBitrate.SelectedIndexChanged += delegate { SaveManualCq(); };
            chkBitrateAuto.CheckedChanged += delegate
            { if(restoringFileEditor)return;
                if (updatingBitrateUi || cmbCodec.SelectedIndex < 0 || cmbCodec.SelectedIndex > 3) return;
                if(IsCqSelected()) {config.Save(new Dictionary<string,string>{{RateControlKey("CQ_AUTO"),chkBitrateAuto.Checked?"true":"false"},{RateControlKey("CQ"),ManualCq()}});LoadBitrateStateForCodec();return;}
                modeBitrateAuto[cmbCodec.SelectedIndex] = chkBitrateAuto.Checked;
                UpdateBitrateDisplays();
            };
            chkHighMotion.CheckedChanged += delegate { if(restoringFileEditor)return; UpdateBitrateDisplays(); };
            cmbFps.SelectedIndexChanged += delegate { if(restoringFileEditor)return; UpdateBitrateDisplays(); };
            cmbFps.SelectionChangeCommitted += delegate {
                if(restoringFileEditor || !cmbFps.Enabled)return;
                ordinaryFpsIndex=FrameRateChoiceCore.Preference(cmbFps.SelectedIndex);
                UpdateBitrateDisplays();
            };
            cmbInterpolationMode.SelectedIndexChanged += delegate { if(restoringFileEditor)return; UpdateBitrateDisplays(); };
            cmbDeintMethod.SelectedIndexChanged += delegate { if(restoringFileEditor)return; UpdateMediaDrivenUi(GetSelectedMediaInfo()); UpdateBitrateDisplays(); };
            
            
            LoadBitrateStateForCodec();
            UpdateBitrateDisplays();
            }
            finally { t.ResumeLayout(true); }
            return box;
        }

        private Control BuildRightArea()
        {
            TableLayoutPanel right = new TableLayoutPanel();
            right.Dock = DockStyle.Fill;
            right.Margin = new Padding(6, 0, 0, 0);
            right.ColumnCount = 1;
            right.RowCount = 3;
#if FGS_COMPACT
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 53));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 47));
#else
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 62));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 38));
#endif
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            right.Controls.Add(BuildLutGroup(), 0, 0);
            right.Controls.Add(BuildGrainGroup(), 0, 1);
            btnGpuAdvancedPreview = new ThemeButton();
            btnGpuAdvancedPreview.Text = UiText("高级预览调整…", "Advanced GPU Preview...");
            btnGpuAdvancedPreview.Dock = DockStyle.Fill;
#if FGS_COMPACT
            btnGpuAdvancedPreview.Margin = new Padding(11, 2, 11, 8);
#else
            btnGpuAdvancedPreview.Margin = new Padding(0, 2, 0, 8);
#endif
            btnGpuAdvancedPreview.Click += delegate { OpenGpuAdvancedPreview(); };
            lutToolTip.SetToolTip(btnGpuAdvancedPreview, UiText("实验性 GPU 源帧实时预览，不渲染插帧生成帧；查看 EchoFG 实际效果请用预览编码。独立窗口，应用后才更新参数。", "Experimental GPU source-frame preview; does not render interpolated frames. Use preview encoding to inspect actual EchoFG output. Changes apply only after confirmation."));
            right.Controls.Add(btnGpuAdvancedPreview, 0, 2);
            return right;
        }

        private Control BuildGrainGroup()
        {
            grpGrain = new ThemeGroupBox();
            grpGrain.Text = lang.T("grain.av1_metadata");
            grpGrain.Dock = DockStyle.Fill;
            grpGrain.Margin = new Padding(0, 0, 0, 5);

            TableLayoutPanel shell = new GrainLayoutPanel();
#if FGS_COMPACT
            shell.Dock = DockStyle.Fill; shell.Padding = new Padding(5,5,5,5); shell.ColumnCount = 1; shell.RowCount = 3;
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 30)); shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 30)); shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            cmbGrainMode = Combo(new string[] { lang.T("grain.mode.film"), lang.T("grain.mode.iso"), lang.T("grain.mode.table"), lang.T("grain.mode.digital"), lang.T("grain.mode.fgsim") }, 0);
            grainContent = new Panel(); grainContent.Dock = DockStyle.Fill; grainContent.Margin=Padding.Empty;
#else
            shell.Dock = DockStyle.Fill; shell.Padding = new Padding(5); shell.ColumnCount = 1; shell.RowCount = 3;
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 32)); shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 34)); shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            cmbGrainMode = Combo(new string[] { lang.T("grain.mode.film"), lang.T("grain.mode.iso"), lang.T("grain.mode.table"), lang.T("grain.mode.digital"), lang.T("grain.mode.fgsim") }, 0);
            grainContent = new Panel(); grainContent.Dock = DockStyle.Fill;
#endif
            chkGrainEnabled = Check(UiText("启用颗粒", "Enable grain"), ordinaryGrainEnabled);
            chkGrainEnabled.CheckedChanged += delegate
            { if(restoringFileEditor)return;
                if (updatingGrainEnableUi) return;
                ordinaryGrainEnabled = chkGrainEnabled.Checked;
                EnsureCurrentGrainCatalog(false);
                try { config.SaveValue("GRAIN_ENABLED", ordinaryGrainEnabled ? "true" : "false"); }
                catch (Exception ex) { FgsMessageBox.Show(this, ex.Message, UiText("保存设置失败", "Could not save settings")); }
                UpdateGrainEnableUi();
                UpdateHdrRouteStatus(GetSelectedMediaInfo());
                UpdateBitrateDisplays();
                UpdateSfeUi();
            };
            var grainHeader = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
            grainHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grainHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            grainHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            grainHeader.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            chkGrainEnabled.Margin = new Padding(4, 0, 3, 0);
#if FGS_COMPACT
            var grainButtonMargin = new Padding(0,3,3,3);
#else
            var grainButtonMargin = new Padding(0,0,3,0);
#endif
            var workshopButton = new ThemeButton { Name = "GRAIN_WORKSHOP_OPEN", Text = UiText("颗粒工坊", "Grain Workshop"), Dock = DockStyle.Fill, Margin = grainButtonMargin };
            var previewButton = new ThemeButton { Name = "GRAIN_PREVIEW_OPEN", Dock = DockStyle.Fill, Margin = grainButtonMargin };
            workshopButton.Click += delegate { OpenGrainWorkshop(); };
            previewButton.Click += delegate { OpenGrainPreview(); };
            var grainMenu = new ContextMenuStrip();
            var fastCopy = fileCopyFastMenu = new ToolStripMenuItem(UiText("不重编码：自动快速路径", "No-reencode: automatic fast path")) { CheckOnClick = true, Checked = config.Get("AV1_COPY_FAST") != "false" };
            var fullVerify = fileCopyVerifyMenu = new ToolStripMenuItem(UiText("不重编码：完整颗粒检查", "No-reencode: full grain verification")) { CheckOnClick = true, Checked = config.GetBool("AV1_COPY_FULL_VERIFY") };
            // Keep both independent no-reencode switches; the caption summarizes their current selection.
            Action updatePreviewCaption = delegate { previewButton.Text = fastCopy.Checked && !fullVerify.Checked ? UiText("预览(快速)", "Preview (Fast)") : UiText("预览(完整)", "Preview (Full)"); };
            fastCopy.CheckedChanged += delegate { updatePreviewCaption();if(restoringFileEditor)return;try { config.SaveValue("AV1_COPY_FAST", fastCopy.Checked ? "true" : "false"); } catch (Exception ex) { FgsMessageBox.Show(this, ex.Message, UiText("保存设置失败", "Could not save settings")); } };
            fullVerify.CheckedChanged += delegate { updatePreviewCaption();if(restoringFileEditor)return;try { config.SaveValue("AV1_COPY_FULL_VERIFY", fullVerify.Checked ? "true" : "false"); } catch (Exception ex) { FgsMessageBox.Show(this, ex.Message, UiText("保存设置失败", "Could not save settings")); } };
            updatePreviewCaption();
            grainMenu.Items.Add(fastCopy); grainMenu.Items.Add(fullVerify); previewButton.ContextMenuStrip = grainMenu;
            lutToolTip.SetToolTip(previewButton, UiText("右键：设置不重编码的快速路径和完整颗粒检查。", "Right-click: configure the no-reencode fast path and grain verification."));
            grainHeader.Controls.Add(chkGrainEnabled, 0, 0); grainHeader.Controls.Add(workshopButton, 1, 0); grainHeader.Controls.Add(previewButton, 2, 0);
            shell.Controls.Add(grainHeader, 0, 0); shell.Controls.Add(cmbGrainMode, 0, 1); shell.Controls.Add(grainContent, 0, 2);
            grpGrain.Controls.Add(shell);
            cmbGrainMode.SelectedIndexChanged += delegate
            { if(restoringFileEditor)return;
                if (updatingGrainUi) return;
                if (cmbCodec != null && (cmbCodec.SelectedIndex == 0 || cmbCodec.SelectedIndex == 4)) {
                    av1GrainModeIndex = Math.Max(0, cmbGrainMode.SelectedIndex);
                    svtGrainModeIndex=SvtGrainOrderCore.FromAv1(av1GrainModeIndex);
                } else if(SvtSelected()) {
                    pixelGrainModeIndex=svtGrainModeIndex=CurrentGrainMode();
                    int common=SvtGrainOrderCore.ToAv1(svtGrainModeIndex);
                    if(common<=5)av1GrainModeIndex=common;
                } else pixelGrainModeIndex=pixelOnlyGrainModeIndex=CurrentGrainMode();
                EnsureCurrentGrainCatalog(false);
                BuildGrainContent();
                UpdateSfeUi();
                UpdateHdrRouteStatus(GetSelectedMediaInfo());
            };
            UpdateGrainForCodec();
            return grpGrain;
        }

        internal NativeStartupOptions startupInputs;
        private volatile bool startupClosing;
        private bool startupIdleStarted, startupCatalogReady;
        private readonly DemandCatalog<List<string>> tableCatalog = new DemandCatalog<List<string>>();
        private readonly DemandCatalog<List<string>> plateCatalog = new DemandCatalog<List<string>>();
        private readonly DemandCatalog<LutRecordPair> lutCatalog = new DemandCatalog<LutRecordPair>();
        private bool catalogRunning;
        private sealed class LutRecordPair {
            internal List<LutChoice> Recent, Favorite;
        }

        private void OnStartupIdle(object sender, EventArgs e)
        {
            if (startupClosing || startupIdleStarted || !Visible || StartupTiming.PaintPending(this)) return;
            if(composeStartupFrame) {
                composeStartupFrame=false;
                UpdateStyles();
                StartupTiming.Mark("first.frame.composition.end");
            }
            startupIdleStarted = true;
            Application.Idle -= OnStartupIdle;
            StartupTiming.Mark("deferred.begin");
            ThreadPool.QueueUserWorkItem(delegate { WorkshopTemporaryTables.RecoverAbandoned(); });
            CheckStartupDependencies();
        }

        private void CheckStartupDependencies()
        {
            if (startupClosing || IsDisposed) return;
            string version = config.Get("SETUP_VERSION"), ffmpeg = config.Get("FFMPEG_DIR"), grav = config.Get("GRAV1SYNTH");
            StartupTiming.Mark("dependencies.begin");
            ThreadPool.QueueUserWorkItem(delegate {
                bool needed = true;
                try {
                    needed = setupTestMode || version != SetupPhase1.Version || !File.Exists(Path.Combine(ffmpeg, "ffmpeg.exe"))
                        || !File.Exists(Path.Combine(ffmpeg, "ffprobe.exe")) || !File.Exists(grav);
                } catch { needed = true; }
                StartupTiming.Mark("dependencies.end", "wizard=" + needed);
                if (startupClosing) return;
                try { BeginInvoke((MethodInvoker)delegate {
                    if (startupClosing || IsDisposed) return;
                    if (version != config.Get("SETUP_VERSION") || ffmpeg != config.Get("FFMPEG_DIR") || grav != config.Get("GRAV1SYNTH")) {
                        CheckStartupDependencies(); return;
                    }
                    foreach (Form open in Application.OpenForms) {
                        if (open != this && open.Visible && open.Modal) {
                            open.FormClosed += delegate { if (!startupClosing) CheckStartupDependencies(); };
                            return;
                        }
                    }
                    // Only the dialog itself is UI work. Its startup file checks ran on the worker.
                    if (needed) SetupPhase1.ShowAfterStartupCheck(this, appRoot, config, setupTestMode);
                    if (startupClosing || IsDisposed) return;
                    if (startupInputs != null) LoadStartupInputs(startupInputs);
                    startupCatalogReady = true;
                    // This flag now means startup dependency checks, not optional catalog readiness.
                    BeginHardwareDetection();
                    EnsureCurrentGrainCatalog(false);
                    UpdateGrainEnableUi();
                    StartupTiming.Mark("startup.background.scheduled");
                }); } catch (InvalidOperationException) { }
            });
        }

        private int RequiredGrainCatalog()
        {
            if (!IsGrainEnabled() || cmbCodec == null || cmbGrainMode == null) return 0;
            bool av1 = cmbCodec.SelectedIndex == 0 || cmbCodec.SelectedIndex == 4;
            return (av1 && cmbGrainMode.SelectedIndex == 2 || SvtSelected() && CurrentGrainMode()==5) ? 1 : (PlateGrainSelected() ? 2 : 0);
        }

        private bool RequiredGrainCatalogReady()
        {
            int kind = RequiredGrainCatalog();
            return kind == 0 || (kind == 1 ? tableCatalog.Ready : plateCatalog.Ready && string.Equals(plateCatalog.Key, config.Get("GRAIN_ROOT"), StringComparison.OrdinalIgnoreCase));
        }

        private void EnsureCurrentGrainCatalog(bool force)
        {
            if (!startupCatalogReady || startupClosing) return;
            int kind = RequiredGrainCatalog();
            if (kind == 1) tableCatalog.Request(Path.Combine(appRoot, "_AV1_Grain_Tables"), force);
            else if (kind == 2) plateCatalog.Request(config.Get("GRAIN_ROOT"), force);
            ScheduleCatalogWork();
        }

        private void RefreshGrainFileCaches() { EnsureCurrentGrainCatalog(true); }

        private void InvalidateChangedCatalogPaths()
        {
            if (plateCatalog.SetKey(config.Get("GRAIN_ROOT"))) grainPlateFiles.Clear();
            if (lutCatalog.SetKey(LutRoot)) SetLutListPlaceholder(false);
            // Inactive resources stay invalid but are not scanned, except a recognized LUT's advisory plate list.
            EnsureCurrentGrainCatalog(false);
            UpdateFilmStockRecommendation();
        }

        private void EnsureLutRecords(bool force)
        {
            if (startupClosing) return;
            lutCatalog.Request(LutRoot, force);
            if (!lutCatalog.Ready) SetLutListPlaceholder(true);
            ScheduleCatalogWork();
        }

        private void ScheduleCatalogWork()
        {
            if (catalogRunning || startupClosing || !startupCatalogReady || !IsHandleCreated) return;
            string key; int version;
            if (tableCatalog.TryStart(out key, out version)) {
                RunCatalogJob<List<string>>(tableCatalog, key, version, "tables",
                    delegate { StartupTiming.Mark("catalog.tables.scan"); return GrainFileCatalogCore.ScanAv1Tables(key, true); },
                    delegate(List<string> value) {
                        bool changed = !SameCatalog(av1GrainTableFiles, value);
                        av1GrainTableFiles.Clear(); av1GrainTableFiles.AddRange(value);
                        if ((!independentFiles || string.IsNullOrEmpty(selectedAv1GrainTable)) && !value.Exists(delegate(string path) { return string.Equals(path, selectedAv1GrainTable, StringComparison.OrdinalIgnoreCase); }))
                            selectedAv1GrainTable = value.Count > 0 ? value[0] : "";
                        return changed;
                    });
            } else if (plateCatalog.TryStart(out key, out version)) {
                RunCatalogJob<List<string>>(plateCatalog, key, version, "plates",
                    delegate { StartupTiming.Mark("catalog.plates.scan"); return GrainFileCatalogCore.ScanGrainPlates(key, true); },
                    delegate(List<string> value) {
                        bool changed = !SameCatalog(grainPlateFiles, value);
                        grainPlateFiles.Clear(); grainPlateFiles.AddRange(value);
                        if (RequiredGrainCatalog()==2 && (!independentFiles || string.IsNullOrEmpty(selectedGrainPlatePath)) && !value.Exists(delegate(string path) { return string.Equals(path, selectedGrainPlatePath, StringComparison.OrdinalIgnoreCase); }))
                            selectedGrainPlatePath = value.Count > 0 ? value[0] : "";
                        return changed;
                    });
            } else if (lutCatalog.TryStart(out key, out version)) {
                RunCatalogJob<LutRecordPair>(lutCatalog, key, version, "lut.records",
                    delegate {
                        StartupTiming.Mark("catalog.lut.record.read", "recent");
                        var recent = LutCatalogCore.ReadLutRecordList(Path.Combine(key, "_LUT_PREVIEWS", "_LUT_GALLERY_RECENT.json"), key);
                        StartupTiming.Mark("catalog.lut.record.read", "favorite");
                        var favorite = LutCatalogCore.ReadLutRecordList(Path.Combine(key, "_LUT_PREVIEWS", "_LUT_GALLERY_FAVORITES.json"), key);
                        return new LutRecordPair { Recent = recent, Favorite = favorite };
                    },
                    delegate(LutRecordPair value) { ApplyLutRecords(value); return true; });
            }
        }

        private void RunCatalogJob<T>(DemandCatalog<T> cache, string key, int version, string kind,
            Func<T> load, Func<T, bool> apply)
        {
            catalogRunning = true;
            StartupTiming.Mark("catalog.scan.begin", "kind=" + kind + " run=" + cache.Runs);
            ThreadPool.QueueUserWorkItem(delegate {
                T value = default(T); Exception error = null;
                try { value = load(); } catch (Exception ex) { error = ex; }
                StartupTiming.Mark("catalog.scan.end", "kind=" + kind + " success=" + (error == null));
                if (startupClosing) return;
                try { BeginInvoke((MethodInvoker)delegate {
                    if (startupClosing || IsDisposed || Disposing) return;
                    catalogRunning = false;
                    // Configuration may have changed while a settings dialog was open.
                    if (kind == "plates") cache.SetKey(config.Get("GRAIN_ROOT"));
                    else if (kind == "lut.records") cache.SetKey(LutRoot);
                    bool wasReady = cache.Ready;
                    bool accepted = cache.Complete(key, version, value, error);
                    if (accepted) {
                        bool changed = error == null && apply(value);
                        if (error != null && log != null) AppendLog("[Catalog " + kind + "] " + error.Message + Environment.NewLine);
                        int required = RequiredGrainCatalog();
                        if ((!wasReady || changed || error != null) && ((kind == "tables" && required == 1) || (kind == "plates" && required == 2))) {
                            grainContent.SuspendLayout();
                            try { BuildGrainContent(); }
                            finally { grainContent.ResumeLayout(true); }
                        }
                        if (kind == "lut.records" && error != null) SetLutListPlaceholder(false);
                        UpdateGrainEnableUi();
                        StartupTiming.Mark("catalog.applied", "kind=" + kind + " success=" + (error == null));
                    } else StartupTiming.Mark("catalog.stale.skipped", "kind=" + kind);
                    ScheduleCatalogWork();
                }); } catch (InvalidOperationException) { }
            });
        }

        private static bool SameCatalog(List<string> a, List<string> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; ++i)
                if (!string.Equals(a[i], b[i], StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        private MediaProbeInfo GetAv1GrainSourceContext()
        {
            if (listFiles == null) return null;
            ListViewItem item = null;
            if (listFiles.SelectedItems.Count == 1) item = listFiles.SelectedItems[0];
            else if (listFiles.Items.Count > 0) item = listFiles.Items[0];
            if (item == null) return null;

            string path = item.Tag as string;
            if (string.IsNullOrEmpty(path)) return null;
            MediaProbeInfo info;
            return mediaProbeCache.TryGetValue(path, out info) ? info : null;
        }

        private List<string> GetFilteredAv1GrainTables(MediaProbeInfo source)
        {
            int w=source!=null?source.Width:0,h=source!=null?source.Height:0;
            ResizeDimensionsForUi(source,ref w,ref h);
            return Av1GrainTableSelectionCore.GetFilteredAv1GrainTables(av1GrainTableFiles,w,h,!filterAv1TablesByResolution);
        }

        private string DescribeGrainTableCoverage(string path,MediaProbeInfo source)
        {
            if(string.IsNullOrWhiteSpace(path))return "";
            var coverage=GrainTableCoverage.Read(path);
            if(coverage==null)return UiText("颗粒表覆盖未知；请核对时间轴。","Unknown table coverage; verify timeline.");
            string kind=coverage.Kind==""?UiText("原始/未标记","Original/untagged"):coverage.Kind=="FULL"?"Full":coverage.Kind=="LOOP"?"Loop":"Model";
            if(coverage.Unlimited)return kind+" · "+UiText("末端不限时长","No end-duration limit")+
                (coverage.First>0?UiText("；起点非零","; nonzero start"):"");
            string end=new TimeSpan((long)coverage.End).ToString(@"hh\:mm\:ss");
            if(coverage.EndSeconds>=86400)end=Math.Floor(coverage.EndSeconds/3600).ToString(CultureInfo.InvariantCulture)+"h "+new TimeSpan((long)coverage.End).ToString(@"mm\:ss");
            double duration=0;
            if(source!=null)double.TryParse(source.Duration,NumberStyles.Float,CultureInfo.InvariantCulture,out duration);
            string risk=duration>coverage.EndSeconds||coverage.First>0?
                UiText("⚠ 覆盖不足；超出范围可能无颗粒","⚠ Partial coverage; grain may be absent outside"):
                UiText("有限时长；勿用于更长视频","Finite; avoid longer sources");
            return kind+" · "+end+" · "+risk;
        }

        private void RefreshAv1GrainTableForMedia()
        {
            if (cmbCodec == null || cmbGrainMode == null || grainContent == null) return;
            if ((cmbCodec.SelectedIndex == 0 || cmbCodec.SelectedIndex == 4) && cmbGrainMode.SelectedIndex == 2 || SvtSelected() && CurrentGrainMode()==5) BuildGrainContent();
        }

        private void BuildGrainContent()
        {
            if (grainContent == null || cmbGrainMode == null || cmbCodec == null) return;
            grainContent.SuspendLayout();
            try { BuildGrainContentCore(); }
            finally { grainContent.ResumeLayout(true); }
        }

        private void BuildGrainContentCore()
        {
            // Assemble the replacement off-screen; the previous controls stay visible until commit.
            cmbGrainFormat = null; cmbGrainStock = null; numGrainIso = null; chkGrainChroma = null; cmbGrainTable = null; chkMatchAv1TableResolution = null; cmbGrainPlate = null;
            av1StrengthControl=null;
            trackFilmGrainStrength = null; lblFilmGrainValue = null; btnFgsimTextureUpdate = null; lblFgsimTextureStatus = null;

            TableLayoutPanel t = new GrainLayoutPanel(false);
            t.SuspendLayout();
            t.Dock = DockStyle.Fill; t.ColumnCount = 2; t.RowCount = 4;
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108)); t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < 4; i++) t.RowStyles.Add(new RowStyle(SizeType.Percent, 25));

            bool av1 = cmbCodec.SelectedIndex == 0 || cmbCodec.SelectedIndex == 4;
            int mode = CurrentGrainMode();
            if (mode < 0) mode = 0;
            if(SvtSelected() && mode>=3) { av1=true; mode-=3; }
            if(cmbCodec.SelectedIndex==0)grpGrain.Text=mode==5?UiText("AV1 · 扫描颗粒","AV1 · Scanned Grain Plate"):lang.T("grain.av1_metadata");

            if (av1 && mode == 0)
            {
                cmbGrainFormat = Combo(new string[] { "Classic35 · Super 35", "Modern35 · Full-frame", "16mm · Coarser", "Super8 · Heavy", "MaxMid · Synthetic" }, Math.Max(0, Math.Min(4, av1FormatIndex)));
                cmbGrainStock = Combo(new string[] { "Fujifilm Eterna 250D", "Fujifilm Eterna 500T", "Kodak Vision3 250D", "Kodak Vision3 200T" }, Math.Max(0, Math.Min(3, av1StockIndex)));
                cmbGrainStock.Enabled = cmbGrainFormat.SelectedIndex < 3;
                cmbGrainFormat.SelectedIndexChanged += delegate { if(restoringFileEditor)return; av1FormatIndex = cmbGrainFormat.SelectedIndex; cmbGrainStock.Enabled = av1FormatIndex < 3; };
                cmbGrainStock.SelectedIndexChanged += delegate { if(restoringFileEditor)return; av1StockIndex = cmbGrainStock.SelectedIndex; };
                AddLabeledRow(t, 0, lang.T("grain.format"), cmbGrainFormat);
                AddLabeledRow(t, 1, lang.T("grain.stock"), cmbGrainStock);
            }
            else if (av1 && mode == 1)
            {
                numGrainIso = new ThemeNumericUpDown(); numGrainIso.Minimum = 1; numGrainIso.Maximum = 1000000; numGrainIso.Value = Math.Max(1, Math.Min(1000000, av1IsoValue)); numGrainIso.Increment = 100; numGrainIso.ThousandsSeparator = true; numGrainIso.Dock = DockStyle.Fill; numGrainIso.Margin = new Padding(4, 5, 6, 5);
                chkGrainChroma = Check(lang.T("grain.chroma"), av1ChromaEnabled);
                numGrainIso.ValueChanged += delegate { if(restoringFileEditor)return; av1IsoValue = (int)numGrainIso.Value; };
                chkGrainChroma.CheckedChanged += delegate { if(restoringFileEditor)return; av1ChromaEnabled = chkGrainChroma.Checked; };
                AddLabeledRow(t, 0, lang.T("grain.iso"), numGrainIso);
                t.Controls.Add(chkGrainChroma, 1, 1);
            }
            else if (av1 && mode == 2)
            {
                MediaProbeInfo source = GetAv1GrainSourceContext();
                int rw=source!=null?source.Width:0,rh=source!=null?source.Height:0;ResizeDimensionsForUi(source,ref rw,ref rh);
                string preferredTier = Av1GrainTableSelectionCore.GetAv1GrainTierFromDimensions(rw,rh);
                displayedAv1GrainTableFiles.Clear();
                if (tableCatalog.Ready) displayedAv1GrainTableFiles.AddRange(GetFilteredAv1GrainTables(source));
                if(independentFiles && !string.IsNullOrEmpty(selectedAv1GrainTable) &&
                    !displayedAv1GrainTableFiles.Exists(path=>string.Equals(path,selectedAv1GrainTable,StringComparison.OrdinalIgnoreCase)))
                {
                    if(WorkshopTemporaryTables.IsTemporary(selectedAv1GrainTable)||WorkshopTaskTable.IsBound(selectedAv1GrainTable))
                        displayedAv1GrainTableFiles.Insert(0,selectedAv1GrainTable);
                    else displayedAv1GrainTableFiles.Add(selectedAv1GrainTable);
                }

                TableLayoutPanel tablePanel = new TableLayoutPanel();
                tablePanel.Dock = DockStyle.Fill; tablePanel.Margin = Padding.Empty; tablePanel.ColumnCount = 3; tablePanel.RowCount = 1;
                tablePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                tablePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42));
                tablePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 30));

#if FGS_COMPACT
                tablePanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                cmbGrainTable = new ThemeComboBox {
                    DropDownStyle = ComboBoxStyle.DropDownList,
                    Anchor = AnchorStyles.Left | AnchorStyles.Right,
                    Margin = new Padding(4, 0, 3, 0),
                    ThemePopupScrollbars = true
                };
#else
                cmbGrainTable = new ThemeComboBox(); cmbGrainTable.DropDownStyle = ComboBoxStyle.DropDownList; cmbGrainTable.Dock = DockStyle.Fill; cmbGrainTable.Margin = new Padding(4, 5, 3, 5); cmbGrainTable.DropDownWidth = 560;
#endif
                cmbGrainTable.DropDown += delegate { if(restoringFileEditor)return; EnsureCurrentGrainCatalog(false); };
                int selectedIndex = -1;
                for (int i = 0; i < displayedAv1GrainTableFiles.Count; i++)
                {
                    string path = displayedAv1GrainTableFiles[i];
                    cmbGrainTable.Items.Add(WorkshopTemporaryTables.IsTemporary(path)||WorkshopTaskTable.IsBound(path)?
                        UiText("工坊任务：","Workshop task: ")+Path.GetFileName(path):
                        GrainFileCatalogCore.RelativeDisplayPath(Path.Combine(appRoot, "_AV1_Grain_Tables"), path));
                    if (string.Equals(path, selectedAv1GrainTable, StringComparison.OrdinalIgnoreCase)) selectedIndex = i;
                }
                if (cmbGrainTable.Items.Count == 0)
                {
                    string emptyText;
                    if (filterAv1TablesByResolution && string.IsNullOrEmpty(preferredTier))
                        emptyText = UiText("等待视频分辨率以筛选颗粒表", "Waiting for video resolution to filter grain tables");
                    else if (filterAv1TablesByResolution)
                        emptyText = UiText(preferredTier + " 未发现可用颗粒表", "No usable " + preferredTier + " grain tables found");
                    else
                        emptyText = UiText("未发现 .tbl/.txt 颗粒表", "No .tbl/.txt grain tables found");
                    cmbGrainTable.Items.Add(!tableCatalog.Ready ? CatalogPendingText(tableCatalog.Error, tableCatalog.Running || tableCatalog.Requested) : emptyText);
                    cmbGrainTable.SelectedIndex = 0; cmbGrainTable.Enabled = !tableCatalog.Ready;
                    if (tableCatalog.Ready && !independentFiles) selectedAv1GrainTable = "";
                }
                else
                {
                    cmbGrainTable.SelectedIndex = selectedIndex >= 0 ? selectedIndex : 0;
                    if(cmbGrainTable.SelectedIndex<displayedAv1GrainTableFiles.Count)selectedAv1GrainTable = displayedAv1GrainTableFiles[cmbGrainTable.SelectedIndex];
                    cmbGrainTable.SelectedIndexChanged += delegate
                    { if(restoringFileEditor)return;
                        if (cmbGrainTable.SelectedIndex >= 0 && cmbGrainTable.SelectedIndex < displayedAv1GrainTableFiles.Count)
                        {
                            string previousTable = selectedAv1GrainTable;
                            selectedAv1GrainTable = displayedAv1GrainTableFiles[cmbGrainTable.SelectedIndex];
                            if (WorkshopTemporaryTables.IsTemporary(previousTable)) SaveEditingFile();
                        }
                    };
                }

#if FGS_COMPACT
                Button refreshTable = new ThemeButton {
                    Text = "↻", Anchor = AnchorStyles.Top | AnchorStyles.Left, Margin = new Padding(0, 0, 3, 0)
                };
#else
                Button refreshTable = new ThemeButton(); refreshTable.Text = "↻"; refreshTable.Dock = DockStyle.Fill; refreshTable.Margin = new Padding(0, 4, 0, 4);
#endif
                refreshTable.Click += delegate { bool ready = tableCatalog.Ready; RefreshGrainFileCaches(); if (!ready) BuildGrainContent(); };
                chkMatchAv1TableResolution = new ThemeCheckBox(); chkMatchAv1TableResolution.Text = ""; chkMatchAv1TableResolution.Checked = filterAv1TablesByResolution; chkMatchAv1TableResolution.Dock = DockStyle.Fill; chkMatchAv1TableResolution.Margin = new Padding(6, 4, 0, 4);
                string tableTip = string.IsNullOrEmpty(preferredTier)
                    ? UiText("默认显示全部颗粒表；勾选后按视频分辨率筛选。", "All grain tables are shown by default. Check to filter by video resolution.")
                    : UiText("勾选后筛选 " + preferredTier + "；工坊表始终显示。", "Check to filter to " + preferredTier + "; Workshop tables remain visible.");
                lutToolTip.SetToolTip(chkMatchAv1TableResolution, tableTip);
                lutToolTip.SetToolTip(refreshTable, UiText("重新扫描颗粒表", "Rescan grain tables"));
                // Use the actual path even if the display text is truncated.
                var tablePickerForTip=cmbGrainTable;
                Func<int,string> tableHint=delegate(int index){
                    if(index<0||index>=tablePickerForTip.Items.Count)return "";
                    if(index<displayedAv1GrainTableFiles.Count)return displayedAv1GrainTableFiles[index];
                    return !string.IsNullOrEmpty(selectedAv1GrainTable)?selectedAv1GrainTable:Convert.ToString(tablePickerForTip.Items[index]);
                };
                ((ThemeComboBox)tablePickerForTip).SetPopupItemHint(tableHint);
                Action updateTableTip=delegate {
                    string caption=tableHint(tablePickerForTip.SelectedIndex);
                    if(lutToolTip.GetToolTip(tablePickerForTip)!=caption)
                        lutToolTip.SetToolTip(tablePickerForTip,caption);
                };
                tablePickerForTip.SelectedIndexChanged+=delegate{lutToolTip.Hide(tablePickerForTip);updateTableTip();};
                tablePickerForTip.MouseEnter+=delegate{updateTableTip();};
                tablePickerForTip.MouseHover+=delegate{
                    if(tablePickerForTip.DroppedDown)return;
                    updateTableTip();
                    string caption=lutToolTip.GetToolTip(tablePickerForTip);
                    if(string.IsNullOrEmpty(caption))return;
                    Point point=tablePickerForTip.PointToClient(Cursor.Position);
                    if(tablePickerForTip.ClientRectangle.Contains(point))
                        lutToolTip.Show(caption,tablePickerForTip,point.X+16,point.Y+22,20000);
                };
                tablePickerForTip.MouseLeave+=delegate{lutToolTip.Hide(tablePickerForTip);};
                tablePickerForTip.DropDown+=delegate{lutToolTip.Hide(tablePickerForTip);};
                updateTableTip();
                chkMatchAv1TableResolution.CheckedChanged += delegate { filterAv1TablesByResolution = chkMatchAv1TableResolution.Checked; BuildGrainContent(); };

#if FGS_COMPACT
                refreshTable.Name="COMPACT_GRAIN_TABLE_REFRESH";
                var picker = cmbGrainTable;
                EventHandler sizeRefresh = delegate {
                    int side = picker.Height;
                    Padding margin = refreshTable.Margin;
                    margin.Top = Math.Max(0, picker.Top - tablePanel.DisplayRectangle.Top);
                    if (refreshTable.Margin != margin) refreshTable.Margin = margin;
                    Size square = new Size(side, side);
                    if (refreshTable.Size != square) refreshTable.Size = square;
                    int columnWidth = side + refreshTable.Margin.Horizontal;
                    if (tablePanel.ColumnStyles[1].Width != columnWidth)
                        tablePanel.ColumnStyles[1].Width = columnWidth;
                };
                picker.SizeChanged += sizeRefresh;
                picker.LocationChanged += sizeRefresh;
                tablePanel.Layout += delegate { sizeRefresh(null, EventArgs.Empty); };
                sizeRefresh(null, EventArgs.Empty);
                picker.DropDown += delegate {
                    picker.DropDownWidth = Math.Max(picker.Width, tablePanel.ClientSize.Width - picker.Left);
                };
#endif
                tablePanel.Controls.Add(cmbGrainTable, 0, 0); tablePanel.Controls.Add(refreshTable, 1, 0); tablePanel.Controls.Add(chkMatchAv1TableResolution, 2, 0);
                AddLabeledRow(t, 0, "Grain Table", tablePanel);
                Label note = MutedLabel("");
                note.Name="GRAIN_TABLE_COVERAGE";
                Action updateTableCoverage=delegate {
                    string filter=filterAv1TablesByResolution?UiText("分辨率筛选："+preferredTier,"Filter: "+preferredTier):UiText("全部分辨率 · 工坊优先","All resolutions · Workshop first");
                    string detail=DescribeGrainTableCoverage(selectedAv1GrainTable,source);
                    note.Text=detail.Length==0?filter:detail;
                    lutToolTip.SetToolTip(note,filter+(detail.Length==0?"":Environment.NewLine+detail));
                };
                updateTableCoverage();
                cmbGrainTable.SelectedIndexChanged+=delegate{updateTableCoverage();};
                t.Controls.Add(note, 0, 1); t.SetColumnSpan(note, 2);
            }
            else if (PlateGrainSelected())
            {
#if FGS_COMPACT
                cmbGrainPlate = new ThemeComboBox(); cmbGrainPlate.DropDownStyle = ComboBoxStyle.DropDownList; cmbGrainPlate.Dock = DockStyle.Fill; cmbGrainPlate.Margin = new Padding(4, 3, 3, 3); cmbGrainPlate.DropDownWidth = 520;
#else
                cmbGrainPlate = new ThemeComboBox(); cmbGrainPlate.DropDownStyle = ComboBoxStyle.DropDownList; cmbGrainPlate.Dock = DockStyle.Fill; cmbGrainPlate.Margin = new Padding(4, 5, 6, 5); cmbGrainPlate.DropDownWidth = 520;
#endif
                cmbGrainPlate.DropDown += delegate { if(restoringFileEditor)return; EnsureCurrentGrainCatalog(false); };
                string grainRoot = config.Get("GRAIN_ROOT");
                int selectedIndex = -1;
                for (int i = 0; plateCatalog.Ready && i < grainPlateFiles.Count; i++)
                {
                    string path = grainPlateFiles[i];
                    cmbGrainPlate.Items.Add(GrainFileCatalogCore.RelativeDisplayPath(grainRoot, path));
                    if (string.Equals(path, selectedGrainPlatePath, StringComparison.OrdinalIgnoreCase)) selectedIndex = i;
                }
                if(independentFiles && selectedIndex<0 && !string.IsNullOrEmpty(selectedGrainPlatePath)) {selectedIndex=cmbGrainPlate.Items.Count;cmbGrainPlate.Items.Add(UiText("已保存：","Saved: ")+selectedGrainPlatePath);}
                if (cmbGrainPlate.Items.Count == 0)
                {
                    cmbGrainPlate.Items.Add(!plateCatalog.Ready ? CatalogPendingText(plateCatalog.Error, plateCatalog.Running || plateCatalog.Requested) : UiText("颗粒目录中未发现 .mov", "No .mov grain plates found"));
                    cmbGrainPlate.SelectedIndex = 0; cmbGrainPlate.Enabled = !plateCatalog.Ready;
                }
                else
                {
                    cmbGrainPlate.SelectedIndex = selectedIndex >= 0 ? selectedIndex : 0;
                    if(cmbGrainPlate.SelectedIndex<grainPlateFiles.Count)selectedGrainPlatePath = grainPlateFiles[cmbGrainPlate.SelectedIndex];
                    cmbGrainPlate.SelectedIndexChanged += delegate
                    { if(restoringFileEditor)return;
                        if (cmbGrainPlate.SelectedIndex >= 0 && cmbGrainPlate.SelectedIndex < grainPlateFiles.Count)
                            selectedGrainPlatePath = grainPlateFiles[cmbGrainPlate.SelectedIndex];
                    };
                }
                var platePanel = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 2, RowCount = 1 };
                platePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                platePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42));
#if FGS_COMPACT
                var refreshPlate = new ThemeButton { Text = "↻", Anchor=AnchorStyles.Left|AnchorStyles.Right, Height=cmbGrainPlate.PreferredHeight, Margin = new Padding(0,0,3,0) };
                refreshPlate.Click += delegate { bool ready = plateCatalog.Ready; EnsureCurrentGrainCatalog(true); if (!ready) BuildGrainContent(); };
                refreshPlate.Name="COMPACT_GRAIN_PLATE_REFRESH";
                platePanel.Controls.Add(cmbGrainPlate, 0, 0); platePanel.Controls.Add(refreshPlate, 1, 0);
                AlignCompactComboButton(cmbGrainPlate,refreshPlate,platePanel);
#else
                var refreshPlate = new ThemeButton { Text = "↻", Dock = DockStyle.Fill, Margin = new Padding(0, 4, 3, 4) };
                refreshPlate.Click += delegate { bool ready = plateCatalog.Ready; EnsureCurrentGrainCatalog(true); if (!ready) BuildGrainContent(); };
                platePanel.Controls.Add(cmbGrainPlate, 0, 0); platePanel.Controls.Add(refreshPlate, 1, 0);
#endif
                AddLabeledRow(t, 0, UiText("颗粒文件", "Grain Plate"), platePanel);
                BuildUnifiedGrainSlider(t, 1, "PLATE");
                const string generatorName = "Film Grain Generator";
                string generatorText = UiText("推荐使用 Film Grain Generator 生成自己的颗粒文件", "Use Film Grain Generator to create your own grain files");
                var generatorNote = new LinkLabel { Text = generatorText, Dock = DockStyle.Fill, AutoSize = false,
                    TextAlign = ContentAlignment.TopLeft, ForeColor = ColorMuted, LinkColor = ColorMuted,
                    ActiveLinkColor = ColorMuted, VisitedLinkColor = ColorMuted, DisabledLinkColor = ColorMuted,
                    Padding = new Padding(4, 6, 4, 0), Margin = new Padding(3), Tag = "MutedInfoLink" };
                generatorNote.Links.Clear();
                generatorNote.Links.Add(generatorText.IndexOf(generatorName, StringComparison.Ordinal), generatorName.Length);
                generatorNote.LinkClicked += delegate { OpenWebLink(this, "https://github.com/rampageX/FilmGrain-Generator"); };
                var routeNote=MutedLabel("");routeNote.AutoEllipsis=true;
                t.Controls.Add(routeNote,0,2);t.SetColumnSpan(routeNote,2);
                t.Controls.Add(generatorNote, 0, 3); t.SetColumnSpan(generatorNote, 2);
                BindPlateRouteHint(routeNote);
            }
            else if ((av1 && mode == 3) || (!av1 && mode == 0))
            {
                BuildUnifiedGrainSlider(t, 0, "DIGITAL");
                Label note = MutedLabel(lang.T("digital_grain.tip"));
                if(av1 || cmbCodec.SelectedIndex==1||cmbCodec.SelectedIndex==3)
                {
                    var routeNote=MutedLabel("");routeNote.AutoEllipsis=true;
                    t.Controls.Add(routeNote,0,1);t.SetColumnSpan(routeNote,2);
                    t.Controls.Add(note,0,2);t.SetColumnSpan(note,2);t.SetRowSpan(note,2);
                    BindDigitalGrainRouteHint(routeNote);
                }
                else {t.Controls.Add(note,0,1);t.SetColumnSpan(note,2);t.SetRowSpan(note,3);}
            }
            else
            {
                BuildUnifiedGrainSlider(t, 0, "FGSIM");
                btnFgsimTextureUpdate = new ThemeButton();
                btnFgsimTextureUpdate.Text = UiText("在线更新纹理", "Update texture online");
                btnFgsimTextureUpdate.Dock = DockStyle.Fill;
#if FGS_COMPACT
                btnFgsimTextureUpdate.Margin = new Padding(4, 2, 3, 2);
#else
                btnFgsimTextureUpdate.Margin = new Padding(4, 2, 6, 2);
#endif
                btnFgsimTextureUpdate.Click += delegate { StartFgsimTextureUpdate(); };
                t.Controls.Add(btnFgsimTextureUpdate, 0, 2); t.SetColumnSpan(btnFgsimTextureUpdate, 2);
                lblFgsimTextureStatus = MutedLabel(UiText("默认使用本地纹理", "Using local texture by default"));
                lblFgsimTextureStatus.AutoEllipsis = true;
                t.Controls.Add(lblFgsimTextureStatus, 0, 3); t.SetColumnSpan(lblFgsimTextureStatus, 2);
            }
            if (av1 && mode <= 2)
            {
                av1StrengthControl=new ThemeTrackBar {Minimum=1,Maximum=100,Value=Av1GrainStrengthPercent,TickFrequency=10,SmallChange=1,LargeChange=5,AutoSize=false,Height=30,Dock=DockStyle.Fill,Margin=new Padding(0,2,6,2)};
                var strengthRow=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
                strengthRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));strengthRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,62));
                var strengthValue=new ThemeLabel {Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft};
                strengthRow.Controls.Add(av1StrengthControl,0,0);strengthRow.Controls.Add(strengthValue,1,0);
                AddLabeledRow(t,2,UiText("颗粒强度 %","Grain strength %"),strengthRow);
                var performanceNote=MutedLabel("");performanceNote.AutoEllipsis=true;
                t.Controls.Add(performanceNote,0,3);t.SetColumnSpan(performanceNote,2);
                Action updateStrength=delegate {
                    int percent=av1StrengthControl.Value;strengthValue.Text=percent+"%";
                    performanceNote.Text=percent==100?"":mode!=1?UiText("先调整颗粒表强度，再一次应用。","Table strength is adjusted before a single apply."):UiText("非100%强度需额外读取并重写颗粒元数据。","Below 100%, grain metadata requires an extra read and rewrite.");
                };
                av1StrengthControl.ValueChanged+=delegate { if(restoringFileEditor)return;updateStrength();try{config.SaveValue("AV1_GRAIN_STRENGTH",av1StrengthControl.Value.ToString(CultureInfo.InvariantCulture));}catch(Exception ex){FgsMessageBox.Show(this,ex.Message);}};
                updateStrength();
                lutToolTip.SetToolTip(av1StrengthControl,UiText("相对当前预设/ISO/颗粒表的强度；100%保持原效果。","Relative to the selected preset/ISO/table; 100% preserves the original."));
            }
            t.Size=grainContent.ClientSize;
            t.ResumeLayout(true);
            Control[] previous=new Control[grainContent.Controls.Count];
            grainContent.Controls.CopyTo(previous,0);
            grainContent.Controls.Add(t);
            foreach(Control old in previous) { grainContent.Controls.Remove(old); old.Dispose(); }
            UpdateGrainEnableUi();
        }

        private void StartFgsimTextureUpdate()
        {
            if (bridgeTaskCoordinator != null && bridgeTaskCoordinator.IsActive)
            {
                FgsMessageBox.Show(this, UiText("编码任务运行时不能更新纹理。", "Texture update is unavailable during encoding."), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string ffmpeg = Path.Combine(config.Get("FFMPEG_DIR"), "ffmpeg.exe");
            if (!File.Exists(ffmpeg))
            {
                FgsMessageBox.Show(this, UiText("找不到 ffmpeg.exe，请先在设置中配置 FFmpeg。", "ffmpeg.exe is missing. Configure FFmpeg first."), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string proxyMode = config.Get("NETWORK_PROXY_MODE");
            string proxyUrl = config.Get("NETWORK_PROXY_URL");
            Button button = btnFgsimTextureUpdate;
            Label status = lblFgsimTextureStatus;
            if (button == null || status == null) return;
            button.Enabled = false;
            status.Text = UiText("正在通过当前网络代理下载纹理…", "Downloading texture using the configured proxy...");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string detail;
                bool ok = FgsimTextureCore.TryUpdateOnline(appRoot, ffmpeg, proxyMode, proxyUrl, out detail);
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (button.IsDisposed || status.IsDisposed) return;
                        button.Enabled = true;
                        status.Text = detail;
                        status.ForeColor = ok ? Color.FromArgb(40, 135, 90) : Color.FromArgb(180, 70, 55);
                    });
                }
                catch (InvalidOperationException) { }
            });
        }

        private void BuildUnifiedGrainSlider(TableLayoutPanel t, int row, string kind)
        {
            trackFilmGrainStrength = new ThemeTrackBar(); trackFilmGrainStrength.AutoSize = false; trackFilmGrainStrength.Height = 30; trackFilmGrainStrength.Dock = DockStyle.Fill; trackFilmGrainStrength.Margin = new Padding(0, 2, 6, 2); trackFilmGrainStrength.TickStyle = TickStyle.BottomRight;
            if (kind == "DIGITAL") { proceduralStrength=GrainControlCore.SnapFive(proceduralStrength); trackFilmGrainStrength.Minimum = 3; trackFilmGrainStrength.Maximum = 20; trackFilmGrainStrength.Value = proceduralStrength/5; trackFilmGrainStrength.TickFrequency = 1; }
            else if (kind == "FGSIM") { trackFilmGrainStrength.Minimum = 0; trackFilmGrainStrength.Maximum = 3; trackFilmGrainStrength.Value = Math.Max(0, Math.Min(3, fgsimPresetIndex)); trackFilmGrainStrength.TickFrequency = 1; }
            else { trackFilmGrainStrength.Minimum = 1; trackFilmGrainStrength.Maximum = 100; trackFilmGrainStrength.Value = Math.Max(1, Math.Min(100, scannedGrainStrengthPercent)); trackFilmGrainStrength.TickFrequency = 5; }
            trackFilmGrainStrength.SmallChange=1;trackFilmGrainStrength.LargeChange=1;
            lblFilmGrainValue = new ThemeLabel(); lblFilmGrainValue.AutoSize = false; lblFilmGrainValue.Dock = DockStyle.Fill; lblFilmGrainValue.Margin = new Padding(4, 0, 0, 2); lblFilmGrainValue.TextAlign = ContentAlignment.MiddleLeft;
            TableLayoutPanel slider = new TableLayoutPanel(); slider.Dock = DockStyle.Fill; slider.Margin = Padding.Empty; slider.ColumnCount = 2; slider.RowCount = 1; slider.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); slider.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112)); slider.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            slider.Controls.Add(trackFilmGrainStrength, 0, 0); slider.Controls.Add(lblFilmGrainValue, 1, 0);
            AddLabeledRow(t, row, lang.T("grain.strength"), slider);
            trackFilmGrainStrength.ValueChanged += delegate
            { if(restoringFileEditor)return;
                if (kind == "DIGITAL") proceduralStrength = trackFilmGrainStrength.Value*5;
                else if (kind == "FGSIM") fgsimPresetIndex = trackFilmGrainStrength.Value;
                else scannedGrainStrengthPercent = trackFilmGrainStrength.Value;
                UpdateGrainStrengthLabel(kind);
            };
            UpdateGrainStrengthLabel(kind);
        }

        private void UpdateGrainStrengthLabel(string kind)
        {
            if (trackFilmGrainStrength == null || lblFilmGrainValue == null) return;
            if (kind == "DIGITAL") lblFilmGrainValue.Text = (trackFilmGrainStrength.Value*5 / 100.0).ToString("0.00", CultureInfo.InvariantCulture);
            else if (kind == "FGSIM")
            {
                string[] names = new string[] { "Light / 0.10", "Normal / 0.15", "Medium / 0.20", "Heavy / 0.30" };
                lblFilmGrainValue.Text = names[Math.Max(0, Math.Min(3, trackFilmGrainStrength.Value))];
            }
            else
            {
                lblFilmGrainValue.Text=trackFilmGrainStrength.Value.ToString(CultureInfo.InvariantCulture)+"%";
            }
        }

        private void SetGrainModeChoices(object[] items,int selected)
        {
            bool same=cmbGrainMode.Items.Count==items.Length;
            for(int i=0;same&&i<items.Length;i++)same=object.Equals(cmbGrainMode.Items[i],items[i]);
            cmbGrainMode.BeginUpdate();
            try {
                if(!same) { cmbGrainMode.Items.Clear(); cmbGrainMode.Items.AddRange(items); }
                if(cmbGrainMode.SelectedIndex!=selected)cmbGrainMode.SelectedIndex=selected;
            } finally { cmbGrainMode.EndUpdate(); }
        }

        private void UpdateGrainForCodec()
        {
            if (grpGrain == null || cmbCodec == null || cmbGrainMode == null) return;
            bool av1 = cmbCodec.SelectedIndex == 0 || cmbCodec.SelectedIndex == 4;
            updatingGrainUi = true;
            try
            {
                if (av1)
                {
                    var choices=new List<object>{lang.T("grain.mode.film"),lang.T("grain.mode.iso"),lang.T("grain.mode.table"),lang.T("grain.mode.digital"),lang.T("grain.mode.fgsim")};
                    if(cmbCodec.SelectedIndex==0)choices.Add(UiText("扫描颗粒文件","Scanned Grain Plate"));
                    SetGrainModeChoices(choices.ToArray(),av1GrainModeIndex==5&&cmbCodec.SelectedIndex==4?0:Math.Max(0,Math.Min(choices.Count-1,av1GrainModeIndex)));
                    grpGrain.Text = cmbCodec.SelectedIndex == 4 ? lang.T("grain.av1_copy") : lang.T("grain.av1_metadata");
                }
                else
                {
                    if(SvtSelected()) {
                        SetGrainModeChoices(new object[]{lang.T("grain.mode.film"),lang.T("grain.mode.iso"),UiText("扫描颗粒文件","Scanned Grain Plate"),lang.T("grain.mode.table"),lang.T("grain.mode.digital"),lang.T("grain.mode.fgsim")}, SvtGrainOrderCore.DisplayIndex(Math.Max(0,Math.Min(5,svtGrainModeIndex))));
                        pixelGrainModeIndex=svtGrainModeIndex;
                    } else {
                        SetGrainModeChoices(new object[] { UiText("扫描颗粒文件", "Scanned Grain Plate"), lang.T("grain.mode.digital"), lang.T("grain.mode.fgsim") }, SvtGrainOrderCore.PixelIndex(Math.Max(0, Math.Min(2, pixelOnlyGrainModeIndex))));
                        pixelGrainModeIndex=pixelOnlyGrainModeIndex;
                    }
                    grpGrain.Text = SvtSelected()?lang.T("grain.av1_metadata"):NewCpuSelected()?CpuCodec()+" 像素颗粒":cmbCodec.SelectedIndex == 1 ? lang.T("grain.hevc") : cmbCodec.SelectedIndex == 3 ? UiText("H.264 像素颗粒", "H.264 pixel grain") : lang.T("grain.x264");
                }
            }
            finally { updatingGrainUi = false; }
            if (!changingCodecForHardware) EnsureCurrentGrainCatalog(false);
            BuildGrainContent();
            UpdateGrainEnableUi();
        }

        private Control BuildLutGroup()
        {
            GroupBox box = new ThemeGroupBox();
            grpLut = box;
            box.Text = lang.T("lut.group");
            box.Dock = DockStyle.Fill;
            box.Margin = new Padding(0, 0, 0, 5);

            TableLayoutPanel t = new TableLayoutPanel();
#if FGS_COMPACT
            t.Dock = DockStyle.Fill; t.Padding = new Padding(5, 5, 5, 5); t.ColumnCount = 4; t.RowCount = 6;
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 106));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
#else
            t.Dock = DockStyle.Fill; t.Padding = new Padding(6, 5, 6, 5); t.ColumnCount = 4; t.RowCount = 6;
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 106));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
#endif
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            lutCompoundHintRow=new RowStyle(SizeType.Absolute,0);t.RowStyles.Add(lutCompoundHintRow);
            box.Controls.Add(t);

            chkLut = Check(lang.T("lut.enable"), false);
            var lutModeMenu=new ContextMenuStrip();
            var gpuLutItem=new ToolStripMenuItem(UiText("GPU 高速（默认）","GPU fast (default)"));
            var cpuLutItem=new ToolStripMenuItem(UiText("CPU 精确","CPU precise"));
            lutModeMenu.Items.Add(gpuLutItem);lutModeMenu.Items.Add(cpuLutItem);
            lutModeMenu.Opening+=delegate {
                gpuLutItem.Checked=config.Get(G04cLutCore.ConfigKey)=="GPU";
                cpuLutItem.Checked=!gpuLutItem.Checked;
            };
            gpuLutItem.Click+=delegate {try{config.SaveValue(G04cLutCore.ConfigKey,"GPU");UpdateLutUi();}catch(Exception ex){FgsMessageBox.Show(this,ex.Message);}};
            cpuLutItem.Click+=delegate {try{config.SaveValue(G04cLutCore.ConfigKey,"CPU");UpdateLutUi();}catch(Exception ex){FgsMessageBox.Show(this,ex.Message);}};
            chkLut.ContextMenuStrip=lutModeMenu;
            // Keep the existing checkbox and its menu. A separate theme-aware label
            // colors only the configured mode, not the LUT checkbox caption.
            var lutModeGroup=new TableLayoutPanel{Dock=DockStyle.Fill,Margin=Padding.Empty,Padding=Padding.Empty,ColumnCount=2,RowCount=1,TabStop=false};
            lutModeGroup.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            lutModeGroup.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            lutModeGroup.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            chkLut.Margin=new Padding(4,7,0,3);
            lblLutMode=new ThemeLabel{Dock=DockStyle.Fill,Margin=new Padding(0,7,0,3),TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=false};
            lblLutMode.ContextMenuStrip=lutModeMenu;
            lutModeGroup.ContextMenuStrip=lutModeMenu;
            lblLutMode.MouseClick+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left&&chkLut.Enabled)chkLut.Checked=!chkLut.Checked;};
            lutModeGroup.Controls.Add(chkLut,0,0);lutModeGroup.Controls.Add(lblLutMode,1,0);
            btnLutGallery = new ThemeButton(); btnLutGallery.Text = UiText("LUT 图库","LUT Gallery"); btnLutGallery.Dock = DockStyle.Fill; btnLutGallery.Margin = new Padding(3);
            btnColorCorrection = new ThemeButton(); btnColorCorrection.Text = UiText("LUT 工坊","LUT Studio"); btnColorCorrection.Dock = DockStyle.Fill; btnColorCorrection.Margin = new Padding(3);
            btnLutGallery.Click += delegate { OpenLutGallery(); };
            btnColorCorrection.Click += delegate { OpenColorCorrection(); };
            ContextMenuStrip colorSizeMenu = new ContextMenuStrip();
            ToolStripMenuItem largeColorItem = new ToolStripMenuItem(UiText("大界面", "Large interface"));
            colorSizeMenu.Items.Add(largeColorItem);
            colorSizeMenu.Items.Add(new ToolStripSeparator());
            var clearColorItem = colorSizeMenu.Items.Add(UiText("清除色彩纠正","Clear color correction"),null,delegate {ClearStudioEffects(true,false,false);});
            var clearFilmItem = colorSizeMenu.Items.Add(UiText("清除经典胶片","Clear classic film"),null,delegate {ClearStudioEffects(false,true,false);});
            var clearStyleItem = colorSizeMenu.Items.Add(UiText("清除风格迁移","Clear style transfer"),null,delegate {ClearStudioEffects(false,false,true);});
            var clearAllItem = colorSizeMenu.Items.Add(UiText("全部清除","Clear all"),null,delegate {ClearStudioEffects(true,true,true);});
            colorSizeMenu.Opening += delegate
            {
                largeColorItem.Checked = config.GetBool("COLOR_PREVIEW_LARGE_UI");
                var grade = ReadStudioGrade();
                clearColorItem.Enabled = colorCorrectionEnabled || grade.HasAdjustments;
                clearStyleItem.Enabled = grade.Style != null;
                clearFilmItem.Enabled = IsSelectedClassicFilm();
                clearAllItem.Enabled = clearColorItem.Enabled || clearStyleItem.Enabled || !string.IsNullOrEmpty(selectedLutPath);
            };
            largeColorItem.Click += delegate {
                try { config.Save(new Dictionary<string, string> { { "COLOR_PREVIEW_LARGE_UI", config.GetBool("COLOR_PREVIEW_LARGE_UI") ? "false" : "true" } }); }
                catch (Exception ex) { FgsMessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
            };
            btnColorCorrection.ContextMenuStrip = colorSizeMenu;
            lutToolTip.SetToolTip(btnColorCorrection, UiText("右键：切换大界面，或清除调色、经典胶片和风格迁移。", "Right-click: switch to the large interface or clear color, film and style effects."));
            t.Controls.Add(lutModeGroup, 0, 0); t.Controls.Add(btnLutGallery, 1, 0); t.Controls.Add(btnColorCorrection, 2, 0);
            t.SetColumnSpan(btnColorCorrection,2);

            Label recentLabel = MidLabel(lang.T("lut.recent"));
#if FGS_COMPACT
            cmbRecentLut = new ThemeComboBox(); cmbRecentLut.DropDownStyle = ComboBoxStyle.DropDownList; cmbRecentLut.Dock = DockStyle.Fill; cmbRecentLut.Margin = new Padding(4, 3, 3, 3); cmbRecentLut.DropDownWidth = 440; cmbRecentLut.MaxDropDownItems = 25;
#else
            cmbRecentLut = new ThemeComboBox(); cmbRecentLut.DropDownStyle = ComboBoxStyle.DropDownList; cmbRecentLut.Dock = DockStyle.Fill; cmbRecentLut.Margin = new Padding(4, 5, 6, 5); cmbRecentLut.DropDownWidth = 440; cmbRecentLut.MaxDropDownItems = 25;
#endif
            cmbRecentLut.DropDown += delegate { EnsureLutRecords(false); };
            cmbRecentLut.SelectedIndexChanged += delegate { SelectLutFromCombo(cmbRecentLut, "Recent"); };
            t.Controls.Add(recentLabel, 0, 1); t.Controls.Add(cmbRecentLut, 1, 1); t.SetColumnSpan(cmbRecentLut, 3);

            Label favoriteLabel = MidLabel(lang.T("lut.favorite"));
#if FGS_COMPACT
            cmbFavoriteLut = new ThemeComboBox(); cmbFavoriteLut.DropDownStyle = ComboBoxStyle.DropDownList; cmbFavoriteLut.Dock = DockStyle.Fill; cmbFavoriteLut.Margin = new Padding(4, 3, 3, 3); cmbFavoriteLut.DropDownWidth = 440; cmbFavoriteLut.MaxDropDownItems = 25;
#else
            cmbFavoriteLut = new ThemeComboBox(); cmbFavoriteLut.DropDownStyle = ComboBoxStyle.DropDownList; cmbFavoriteLut.Dock = DockStyle.Fill; cmbFavoriteLut.Margin = new Padding(4, 5, 6, 5); cmbFavoriteLut.DropDownWidth = 440; cmbFavoriteLut.MaxDropDownItems = 25;
#endif
            cmbFavoriteLut.DropDown += delegate { EnsureLutRecords(false); };
            cmbFavoriteLut.SelectedIndexChanged += delegate { SelectLutFromCombo(cmbFavoriteLut, "Favorite"); };
            t.Controls.Add(favoriteLabel, 0, 2); t.Controls.Add(cmbFavoriteLut, 1, 2); t.SetColumnSpan(cmbFavoriteLut, 3);
            var recordsMenu = new ContextMenuStrip();
            var refreshRecords = new ToolStripMenuItem(UiText("刷新最近／收藏列表", "Refresh recent/favorite lists"));
            refreshRecords.Click += delegate { EnsureLutRecords(true); };
            recordsMenu.Items.Add(refreshRecords);
            cmbRecentLut.ContextMenuStrip = recordsMenu; cmbFavoriteLut.ContextMenuStrip = recordsMenu;
            lutToolTip.SetToolTip(cmbRecentLut, UiText("右键：刷新最近和收藏列表。", "Right-click: refresh recent and favorite lists."));
            lutToolTip.SetToolTip(cmbFavoriteLut, UiText("右键：刷新最近和收藏列表。", "Right-click: refresh recent and favorite lists."));

            TableLayoutPanel preview = new TableLayoutPanel(); preview.Dock = DockStyle.Fill; preview.Margin = new Padding(4, 3, 4, 2); preview.ColumnCount = 1; preview.RowCount = 2;
            preview.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); preview.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
            picLutPreview = new PictureBox(); picLutPreview.Size = new Size(240, 135); picLutPreview.Anchor = AnchorStyles.None; picLutPreview.Margin = Padding.Empty; picLutPreview.BackColor = Color.Black; picLutPreview.BorderStyle = BorderStyle.None; picLutPreview.SizeMode = PictureBoxSizeMode.Zoom;
            picLutPreview.Paint+=delegate(object sender,PaintEventArgs e){using(var border=new Pen(Color.FromArgb(125,125,125),1))e.Graphics.DrawRectangle(border,0,0,picLutPreview.Width-1,picLutPreview.Height-1);};
            lutThumbnail=new LutThumbnailRenderer(picLutPreview,AppendLog);
            FormClosed+=delegate {lutThumbnail.Dispose();lutSessionReference.Dispose();};
            picLutPreview.Cursor=Cursors.Hand;picLutPreview.Click+=delegate {OpenLutStrengthPreview();};
            lblSelectedLut = new ThemeLabel(); lblSelectedLut.Text = lang.T("lut.none"); lblSelectedLut.Dock = DockStyle.Fill; lblSelectedLut.AutoEllipsis = true; lblSelectedLut.TextAlign = ContentAlignment.MiddleCenter; lblSelectedLut.ForeColor = ColorMuted; lblSelectedLut.Padding = new Padding(4, 0, 4, 0);
            var lutCaption = new TableLayoutPanel { Dock=DockStyle.Fill, Margin=Padding.Empty, ColumnCount=3, RowCount=1 };
            lutCaption.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            lutCaption.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            lutCaption.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            filmStockHelp = new LinkLabel { Name="LUT_FILM_STOCK_HELP", Text="[?]", AutoSize=true, Anchor=AnchorStyles.Right,
                Margin=new Padding(2,0,0,0), AccessibleName=UiText("FGG 胶片型号","FGG film stocks") };
            filmStockHelp.LinkClicked+=delegate { OpenFilmStockCatalogHelp(); };
            lutToolTip.SetToolTip(filmStockHelp,UiText("查看 FGG 胶片型号及类型","View FGG film stocks and types"));
            filmStockRecommendation = new LinkLabel { Name="LUT_FILM_STOCK_RECOMMEND", AutoSize=true, Anchor=AnchorStyles.Right,
                Margin=new Padding(3,0,3,0), TextAlign=ContentAlignment.MiddleRight, Visible=false };
            // Keep one menu for the owner's lifetime. Registering it on the link
            // also lets UiTheme handle current and subsequent theme changes.
            var recommendationMenu=new ContextMenuStrip();
            recommendationMenu.Opening+=delegate(object sender,System.ComponentModel.CancelEventArgs e) {
                e.Cancel=!PopulateFilmStockRecommendationMenu(recommendationMenu);
            };
            filmStockRecommendation.ContextMenuStrip=recommendationMenu;
            filmStockRecommendation.Disposed+=delegate {recommendationMenu.Dispose();};
            filmStockRecommendation.LinkClicked += delegate { OpenFilmStockRecommendation(); };
            lutCaption.Controls.Add(lblSelectedLut,0,0);
            lutCaption.Controls.Add(filmStockHelp,1,0);
            lutCaption.Controls.Add(filmStockRecommendation,2,0);
            preview.Controls.Add(picLutPreview, 0, 0); preview.Controls.Add(lutCaption, 0, 1);
#if FGS_COMPACT
            preview.Layout += delegate {
                int[] heights = preview.GetRowHeights();
                if (heights.Length == 0) return;
                int maxWidth = (int)Math.Round(240.0 * preview.DeviceDpi / 96.0);
                int width = Math.Max(1, Math.Min(maxWidth, Math.Min(preview.ClientSize.Width, heights[0] * 16 / 9)));
                Size desired = new Size(width, Math.Max(1, width * 9 / 16));
                if (picLutPreview.Size != desired) picLutPreview.Size = desired;
            };
#endif
            t.Controls.Add(preview, 0, 3); t.SetColumnSpan(preview, 4);

            trackLutStrength = new ThemeTrackBar(); trackLutStrength.Minimum = 0; trackLutStrength.Maximum = 100; trackLutStrength.Value = 75; trackLutStrength.TickFrequency = 10; trackLutStrength.SmallChange = 1; trackLutStrength.LargeChange = 5; trackLutStrength.TickStyle = TickStyle.BottomRight; trackLutStrength.Dock = DockStyle.Fill; trackLutStrength.Margin = Padding.Empty; trackLutStrength.Enabled = false;
            lblLutStrength = new ThemeLabel(); lblLutStrength.Text = "75%"; lblLutStrength.Dock = DockStyle.Fill; lblLutStrength.TextAlign = ContentAlignment.MiddleLeft; lblLutStrength.Enabled = false;
            chkLut.CheckedChanged += delegate { if(restoringFileEditor)return; UpdateLutUi(); UpdateHdrRouteStatus(GetSelectedMediaInfo()); };
            trackLutStrength.ValueChanged += delegate
            { if(restoringFileEditor)return;
                lblLutStrength.Text = GetLutStrength().ToString(CultureInfo.InvariantCulture) + "%";
                SetLutPreview(selectedLutPath);
                UpdateColorCorrectionUi();
                UpdateHdrRouteStatus(GetSelectedMediaInfo());
            };
            var strengthGroup=new TableLayoutPanel {Size=new Size(290,40),Anchor=AnchorStyles.None,Margin=Padding.Empty,ColumnCount=2,RowCount=1};
            strengthGroup.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));strengthGroup.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,50));
            strengthGroup.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            strengthGroup.Controls.Add(trackLutStrength,0,0);strengthGroup.Controls.Add(lblLutStrength,1,0);
            t.Controls.Add(strengthGroup,0,4);t.SetColumnSpan(strengthGroup,4);

            lblLutCompoundHint=new ThemeLabel {Dock=DockStyle.Fill,AutoEllipsis=true,ForeColor=ColorMuted,Padding=new Padding(4,0,4,0),Visible=false};
            lblLutCompoundHint.Text=UiText("1D＋3D 组合 LUT\r\n非100%强度仍采用原混合流程，可能影响性能。","Combined 1D + 3D LUT\r\nBelow 100%, the original blend remains and may affect performance.");
            lutToolTip.SetToolTip(lblLutCompoundHint,lblLutCompoundHint.Text);
            t.Controls.Add(lblLutCompoundHint,0,5);t.SetColumnSpan(lblLutCompoundHint,4);
            // Reuse the existing LUT hint row; no new capability probe or new control.
            var routeTimer=new System.Windows.Forms.Timer {Interval=500};
            routeTimer.Tick+=delegate {
                if(box.IsDisposed||!box.Visible||!IsHandleCreated||restoringFileEditor)return;
                UpdateLutCompoundHint(!string.IsNullOrEmpty(selectedLutPath)&&File.Exists(selectedLutPath));
            };
            box.Disposed+=delegate {routeTimer.Stop();routeTimer.Dispose();};
            routeTimer.Start();
            return box;
        }

        private Control BuildRunStatusArea()
        {
            var box=new ThemeGroupBox { Text=UiText("运行状态","Run status"), Dock=DockStyle.Fill, Margin=new Padding(3) };
            var layout=new TableLayoutPanel { Dock=DockStyle.Fill, RowCount=2, ColumnCount=1 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,184));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            box.Controls.Add(layout);
            encodingMonitor=new EncodingMonitorPanel(lang.Code=="zh" || lang.Code.StartsWith("zh",StringComparison.OrdinalIgnoreCase));
            encodingMonitor.Dock=DockStyle.Fill;
            layout.Controls.Add(encodingMonitor,0,0);
            layout.Controls.Add(encodingMonitor.BitrateChart,0,1);
            UpdateQueueElapsedLabel();
            return box;
        }

        private Control BuildLogArea()
        {
            var box=new ThemeGroupBox { Name="MAIN_TIMELINE_GROUP", Text=lang.T("log.group"), Dock=DockStyle.Fill, Margin=new Padding(3) };
            var layout=new TableLayoutPanel { Dock=DockStyle.Fill, RowCount=3, ColumnCount=1 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,26));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,32));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            box.Controls.Add(layout);
            var toolbar=new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=4, RowCount=1, Margin=Padding.Empty };
            for(int i=0;i<4;i++)toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));
            toolbar.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            lblRunStage = new ThemeLabel(); lblRunStage.Text = lang.T("log.waiting"); lblRunStage.Dock = DockStyle.Fill; lblRunStage.TextAlign = ContentAlignment.MiddleLeft; lblRunStage.AutoEllipsis = true;
            lblRunMetric = new ThemeLabel(); lblRunMetric.Text = "FPS: —   Speed: —"; lblRunMetric.AutoSize = true; lblRunMetric.MinimumSize = new Size(360, 0); lblRunMetric.Anchor = AnchorStyles.Left; lblRunMetric.TextAlign = ContentAlignment.MiddleLeft; lblRunMetric.ForeColor = ColorMuted; lblRunMetric.AutoEllipsis = false;
            Button copy = new ThemeButton(); copy.Text = lang.T("button.copy_log"); copy.Size = new Size(78, 24); copy.Anchor = AnchorStyles.Right;
            Button clear = new ThemeButton(); clear.Text = lang.T("button.clear_log"); clear.Size = new Size(78, 24); clear.Anchor = AnchorStyles.Right;
            copy.Click += delegate { CopyFullLog(); };
            clear.Click += delegate { ClearTimelineRows(); };
            toolbar.Controls.Add(copy,0,0); toolbar.Controls.Add(clear,1,0);
            Button openLog = new ThemeButton(); openLog.Text = UiText("完整日志", "Full log"); openLog.Size = new Size(88, 24);
            Button openFolder = new ThemeButton(); openFolder.Text = UiText("日志目录", "Log folder"); openFolder.Size = new Size(88, 24);
            foreach (Button button in new Button[] { copy, clear, openLog, openFolder })
            {
                button.MinimumSize = new Size(button.Width, 24);
                button.Margin = new Padding(3);
                button.Dock = DockStyle.Fill;
            }
            openLog.Click += delegate { OpenFullLog(false); };
            openFolder.Click += delegate { OpenFullLog(true); };
            ContextMenuStrip logFolderMenu = new ContextMenuStrip();
            ToolStripMenuItem clearLogFolder = new ToolStripMenuItem(UiText("清空日志目录", "Clear log folder"));
            clearLogFolder.Click += delegate { ClearLogFolder(); };
            logFolderMenu.Items.Add(clearLogFolder);
            openFolder.ContextMenuStrip = logFolderMenu;
            lutToolTip.SetToolTip(openFolder, UiText("右键：清空日志目录。", "Right-click: clear the log folder."));
            toolbar.Controls.Add(openLog,2,0); toolbar.Controls.Add(openFolder,3,0);
            layout.Controls.Add(lblRunStage,0,0);
            layout.Controls.Add(toolbar,0,1);

            log = new ThemeListView { Dock=DockStyle.Fill, View=View.Details, HeaderStyle=ColumnHeaderStyle.None, SuppressEmptyColumnLines=true,
#if FGS_COMPACT
                FullRowSelect=true, MultiSelect=false, HideSelection=false, BorderStyle=BorderStyle.None,
                BackColor=SystemColors.Control, ForeColor=SystemColors.ControlText,
                Font=new Font(LanguagePack.LogFontName(lang.Code), 9f), UseItemColors=true, SuppressItemGrid=true, ImmersiveTimeline=true, GridLines=false };
#else
                FullRowSelect=true, MultiSelect=false, HideSelection=false, BorderStyle=BorderStyle.FixedSingle,
                BackColor=SystemColors.Window, ForeColor=SystemColors.WindowText,
                Font=new Font(LanguagePack.LogFontName(lang.Code), 9f), UseItemColors=true };
#endif
            log.Columns.Add("",70);log.Columns.Add("",300);
            log.SizeChanged+=delegate { ResizeTimelineColumns(); };
            fullLog = new FullLogFileCore(appRoot, "Session", GetLogEntryLimit());
            AppendLog("Film Grain Studio v" + Program.ReleaseVersion + " · .NET · " + TestBuild + Environment.NewLine);
            AppendDiagnosticLog("Validated migration baseline: Q9AOL2 / release " + TestBuild + Environment.NewLine);
            AppendDiagnosticLog("App root: " + appRoot + Environment.NewLine);
            AppendDiagnosticLog(".NET execution modules: Native AV1 grain inspection and Native-only codecs; preparation failures stop the task." + Environment.NewLine);
            AppendLog("[Full log] " + fullLog.FilePath + Environment.NewLine);
            AddTimelineRow(UiText("等待任务 · 完整日志可通过上方按钮查看","Waiting for task · Full log is available above"),ColorMuted);
            CheckTimelineLogError();
            layout.Controls.Add(log,0,2);
            return box;
        }

        private Control BuildFooter()
        {
            Panel footer = new Panel(); footer.Dock = DockStyle.Fill; footer.BackColor = ColorSubtle;
            lblStatus = new ThemeLabel(); lblStatus.AutoSize = false; lblStatus.Size = new Size(560, 30); lblStatus.Location = new Point(14, 14); lblStatus.TextAlign = ContentAlignment.MiddleLeft; footer.Controls.Add(lblStatus);
            progressRun = new ThemeProgressBar(); progressRun.Style = ProgressBarStyle.Blocks; progressRun.Minimum = 0; progressRun.Maximum = 1000; progressRun.Value = 0; progressRun.Size = new Size(220, 20); progressRun.Anchor = AnchorStyles.Top | AnchorStyles.Right; footer.Controls.Add(progressRun);
            btnCancelTask = new ThemeButton(); btnCancelTask.Text = lang.T("button.cancel_task"); btnCancelTask.Enabled = false; btnCancelTask.Size = new Size(94, 34); btnCancelTask.Anchor = AnchorStyles.Top | AnchorStyles.Right; footer.Controls.Add(btnCancelTask);
            btnStart = new ThemeButton(); btnStart.Text = lang.T("button.start_encode"); btnStart.ForeColor = Color.White; btnStart.BackColor = ColorAccent; btnStart.FlatStyle = FlatStyle.Flat; btnStart.FlatAppearance.BorderSize = 0; btnStart.Size = new Size(126, 36); btnStart.Anchor = AnchorStyles.Top | AnchorStyles.Right; footer.Controls.Add(btnStart);
            btnOutputPreview=new ThemeButton {Text=UiText("输出预览","Output preview"),Size=new Size(112,36),Anchor=AnchorStyles.Top|AnchorStyles.Right};
            btnOutputPreview.Click+=delegate {ShowOutputPreview();};
            var previewMenu = new ContextMenuStrip();
            var autoOpen = new ToolStripMenuItem(UiText("编码时自动打开","Open automatically when encoding"));
            previewMenu.Items.Add(autoOpen);
            previewMenu.Opening += delegate { autoOpen.Checked=config.GetBool("OUTPUT_PREVIEW_AUTO_OPEN"); };
            autoOpen.Click += delegate
            {
                try { config.Save(new Dictionary<string,string> {{"OUTPUT_PREVIEW_AUTO_OPEN",autoOpen.Checked?"false":"true"}}); }
                catch(Exception ex){FgsMessageBox.Show(this,ex.Message);}
            };
            btnOutputPreview.ContextMenuStrip = previewMenu;
            lutToolTip.SetToolTip(btnOutputPreview, UiText("右键：设置编码时自动打开输出预览。", "Right-click: set output preview to open automatically during encoding."));
            btnOutputPreview.Disposed += delegate { previewMenu.Dispose(); };
            footer.Controls.Add(btnOutputPreview);
            encodePreviewPanel = new Panel(); encodePreviewPanel.Size = new Size(392, 30); footer.Controls.Add(encodePreviewPanel);
            chkEncodePreview = new ThemeCheckBox { Text = UiText("预览编码", "Preview"), AutoSize = true, Location = new Point(0, 6) };
            txtPreviewStart = new MaskedTextBox("00:00:00") { Text = "000000", Size = new Size(76, 24), Location = new Point(94, 3), Enabled = false, TextMaskFormat = MaskFormat.IncludeLiterals };
            Label previewStartLabel = new ThemeLabel { Text = UiText("起始", "Start"), AutoSize = true, Location = new Point(58, 7) };
            // Keep labels and editors aligned without covering the status area.
            chkEncodePreview.AutoSize = false; chkEncodePreview.Size = new Size(86, 24); chkEncodePreview.Location = new Point(0, 2);
            previewStartLabel.Location = new Point(88, 7); txtPreviewStart.Left = 122;
            Label durationLabel = new ThemeLabel { Text = UiText("持续", "Length"), AutoSize = true, Location = new Point(206, 7) };
            numPreviewDuration = new ThemeIntegerCombo(1,86400,30,new int[]{30,60,120},false) { Size = new Size(66,24), Location = new Point(248,3), Enabled = false };
            Label secondsLabel = new ThemeLabel { Text = UiText("秒", "s"), AutoSize = true, Location = new Point(320, 7) };
            encodePreviewPanel.Width = 350;
            encodePreviewPanel.Controls.AddRange(new Control[] { chkEncodePreview, previewStartLabel, txtPreviewStart, durationLabel, numPreviewDuration, secondsLabel });
            chkEncodePreview.CheckedChanged += delegate { txtPreviewStart.Enabled = numPreviewDuration.Enabled = chkEncodePreview.Checked; };
            lutToolTip.SetToolTip(chkEncodePreview, UiText("先按关键帧无损裁剪，再用当前设置编码预览。实际起点和时长允许偏差。", "Stream-copy a keyframe clip, then encode with current settings. Start and duration may differ."));
                        var startMenu = new ContextMenuStrip();
            var mp4Faststart = new ToolStripMenuItem(UiText("MP4 网页播放优化 (faststart)", "MP4 web playback optimization (faststart)"));
            mp4Faststart.ToolTipText = UiText("仅 MP4：将 moov 索引移至文件开头，便于网页渐进播放；大文件会增加封装读写时间。", "MP4 only: move moov to the beginning for progressive web playback; adds file I/O for large outputs.");
            startMenu.Items.Add(mp4Faststart);
            startMenu.Opening += delegate { mp4Faststart.Checked = config.GetBool("MP4_FASTSTART"); };
            mp4Faststart.Click += delegate {
                try { config.SaveValue("MP4_FASTSTART",config.GetBool("MP4_FASTSTART") ? "false" : "true"); }
                catch(Exception ex) { FgsMessageBox.Show(this,ex.Message); }
            };
            btnStart.ContextMenuStrip = startMenu;
            btnStart.Disposed += delegate { startMenu.Dispose(); };
            btnStart.Click += delegate { StartBridgeExecution(); };
            btnCancelTask.Click += delegate { CancelBridgeExecution(); };
#if FGS_COMPACT
            EventHandler placeFooter = delegate
            {
                Func<int,int> px = value => (int)Math.Round(value * footer.DeviceDpi / 96.0);
                int edge = px(8), gap = px(8);
                // Keep the full action row inside the footer, above the status strip.
                int h=px(30), top=Math.Max(0,footer.ClientSize.Height-px(5)-h);
                btnOutputPreview.Left = footer.ClientSize.Width - btnOutputPreview.Width - edge;
                btnOutputPreview.Top = top; btnOutputPreview.Height=h;
                btnStart.Left = btnOutputPreview.Left - btnStart.Width - gap; btnStart.Top = top; btnStart.Height=h;
                btnCancelTask.Left = btnStart.Left - btnCancelTask.Width - gap; btnCancelTask.Top = top; btnCancelTask.Height=h;
                encodePreviewPanel.Width=Math.Max(1,secondsLabel.Right);
                encodePreviewPanel.Top = top+Math.Max(0,(h-encodePreviewPanel.Height)/2);
                progressRun.Width=Math.Max(0,Math.Min(px(220),btnCancelTask.Left-gap-encodePreviewPanel.Width-gap-edge));
                progressRun.Left = btnCancelTask.Left-gap-progressRun.Width;
                encodePreviewPanel.Left=progressRun.Left-gap-encodePreviewPanel.Width;
                progressRun.Top = top+Math.Max(0,(h-progressRun.Height)/2);
                lblStatus.Location = new Point(edge, px(1));
                lblStatus.Size = new Size(Math.Max(0, footer.ClientSize.Width-edge*2), Math.Max(0,top-px(2)));
                lblStatus.AutoEllipsis = true;
            };
            footer.Resize += placeFooter;
            placeFooter(null, EventArgs.Empty);
#else
            footer.Resize += delegate
            {
                btnOutputPreview.Left=footer.ClientSize.Width-btnOutputPreview.Width-14; btnOutputPreview.Top=10;
                btnStart.Left = btnOutputPreview.Left - btnStart.Width - 9; btnStart.Top = 10;
                btnCancelTask.Left = btnStart.Left - btnCancelTask.Width - 9; btnCancelTask.Top = 11;
                progressRun.Left = btnCancelTask.Left - progressRun.Width - 12; progressRun.Top = 19;
                encodePreviewPanel.Left = progressRun.Left - encodePreviewPanel.Width - 10; encodePreviewPanel.Top = 14;
                lblStatus.Width = Math.Max(0, encodePreviewPanel.Left - lblStatus.Left - 8);
            };
#endif
            footer.PerformLayout();
            return footer;
        }

        private Control BuildStatusStrip()
        {
            StatusStrip strip = new StatusStrip(); strip.Dock = DockStyle.Fill; strip.SizingGrip = false; strip.BackColor = ColorSubtle; strip.Padding = new Padding(8, 1, 8, 1);
            statusHardware = new ToolStripStatusLabel(); statusHardware.AutoSize = false; statusHardware.Width = 1; statusHardware.Spring = true; statusHardware.TextAlign = ContentAlignment.MiddleLeft; statusHardware.ForeColor = ColorMuted; statusHardware.Text = lang.T("hardware.detecting");
            ToolStripStatusLabel version = CreateProjectVersionLink(this);
            strip.ShowItemToolTips = true;
            strip.Items.Add(statusHardware);
            statusFfmpeg = new ToolStripStatusLabel("FFmpeg"); statusFfmpeg.ForeColor = ColorMuted;
            strip.Items.Add(statusFfmpeg);
            BindToolStatusClicks(strip, new[] { statusFfmpeg }, point => ShowToolDetails(true,point), () => RefreshFfmpegDetails(true));
            AddCapabilityGroup(strip, "NVENC", UiText(
                "硬件编码：NVIDIA 显卡 + 驱动 + FFmpeg NVENC 编码器；以实际编码检查为准。UHQ 是 AV1 编码模式。",
                "Hardware encoding: NVIDIA GPU + driver + FFmpeg NVENC encoder; verified by an encode probe. UHQ is an AV1 mode."),
                "H.264", "HEVC", "AV1", "UHQ");
            AddCapabilityGroup(strip, UiText("GPU 插帧", "GPU interpolation"), UiText(
                "软硬件协同：FRUC 需要所选 NVIDIA 显卡的光流能力及对应驱动/FFmpeg；SVP-GPU 需要 SVP 插件、CPU 与可用 GPU。",
                "Hardware/software pipelines: FRUC needs optical-flow support on the selected NVIDIA GPU plus its driver and FFmpeg; SVP-GPU needs SVP plugins, CPU and an available GPU."),
                "FRUC", "SVP");
            AddCapabilityGroup(strip, UiText("软件编码", "Software encoding"), UiText(
                "CPU 软件编码能力，与 NVENC 支持无关；由 FFmpeg 的编码器及对应参数检查决定。",
                "CPU software encoding, independent of NVENC support; determined by the FFmpeg encoder and parameter checks."),
                "SVT-HDR");
            strip.Items.Add(new ToolStripStatusLabel("│") {ForeColor=ColorMuted,Margin=new Padding(5,0,5,0)});
            var nvencTitle=new ToolStripStatusLabel(UiText("NVEncC：","NVEncC:")) {ForeColor=ColorMuted};
            strip.Items.Add(nvencTitle);
            nvencStatusItems=new[] {nvencTitle, new ToolStripStatusLabel(), new ToolStripStatusLabel(), new ToolStripStatusLabel()};
            for(int i=1;i<nvencStatusItems.Length;i++)
            {
                nvencStatusItems[i].Margin=new Padding(2,0,2,0);
                strip.Items.Add(nvencStatusItems[i]);
            }
            BindToolStatusClicks(strip,nvencStatusItems,point => ShowToolDetails(false,point),() => BeginNvencInspection(true));
            UpdateNvencStatus();
            statusCapabilities["FRUC"].Click += delegate { BeginScopedRefresh(CapabilityRefresh.Fruc); };
            statusCapabilities["SVP"].Click += delegate { BeginSvpRefresh(); };
            statusCapabilities["SVT-HDR"].Click += delegate { BeginScopedRefresh(CapabilityRefresh.SvtHdr); };
            BuildThemeMenu(strip);
            strip.Items.Add(version); return strip;
        }

        private void BindToolStatusClicks(StatusStrip strip,ToolStripStatusLabel[] items,Action<Point> show,Action refresh)
        {
            var timer=new System.Windows.Forms.Timer {Interval=SystemInformation.DoubleClickTime+25};
            Point clickPoint=Point.Empty;
            timer.Tick+=delegate {timer.Stop();show(clickPoint);};
            foreach(var item in items)
            {
                item.DoubleClickEnabled=true;
                item.Click+=delegate {clickPoint=Cursor.Position;timer.Stop();timer.Start();};
                item.DoubleClick+=delegate {timer.Stop();refresh();};
            }
            strip.Disposed+=delegate {timer.Dispose();};
        }

        private static string CapabilityDisplayName(string name)
        {
            if (name == "UHQ") return "AV1-UHQ";
            if (name == "SVT-HDR") return "SVT-AV1";
            if (name == "SVP") return "SVP-GPU";
            return name;
        }

        private void AddCapabilityGroup(StatusStrip strip, string caption, string description, params string[] names)
        {
            // Static items preserve ordering while async capability results change only text/color.
            var separator = new ToolStripStatusLabel("│");
            separator.ForeColor = ColorMuted; separator.Margin = new Padding(5, 0, 5, 0); separator.ToolTipText = caption + " · " + description;
            strip.Items.Add(separator);
            foreach (string name in names)
            {
                var item = new ToolStripStatusLabel(CapabilityDisplayName(name) + " ?");
                item.ForeColor = ColorMuted; item.Margin = new Padding(3, 0, 3, 0);
                item.Tag = description; item.ToolTipText = description;
                statusCapabilities[name] = item; strip.Items.Add(item);
            }
        }

        private bool fittingFileColumns;
        private void FitFileColumns()
        {
            if(fittingFileColumns || listFiles==null || listFiles.Columns.Count!=3 || listFiles.ClientSize.Width<20)return;
            if(WindowState==FormWindowState.Minimized)return;
            int available=Math.Max(3,listFiles.ClientSize.Width-4);
            int expectedName=Math.Max(1,(int)(available*0.62)),expectedSize=Math.Max(1,(int)(available*0.19));
            if(listFiles.Columns[0].Width==expectedName&&listFiles.Columns[1].Width==expectedSize&&listFiles.Columns[2].Width==Math.Max(1,available-expectedName-expectedSize))return;
            fittingFileColumns=true;listFiles.BeginUpdate();
            try {
                int width=Math.Max(3,listFiles.ClientSize.Width-4);
                int name=Math.Max(1,(int)(width*0.62));
                int size=Math.Max(1,(int)(width*0.19));
                int[] targets=new int[]{name,size,Math.Max(1,width-name-size)};
                // Shrink before growing; keep the sum within the available client width.
                for(int i=0;i<3;i++)if(listFiles.Columns[i].Width>targets[i])listFiles.Columns[i].Width=targets[i];
                for(int i=0;i<3;i++)if(listFiles.Columns[i].Width!=targets[i])listFiles.Columns[i].Width=targets[i];
            } finally {listFiles.EndUpdate();fittingFileColumns=false;}
        }

        private ComboBox Combo(string[] items, int index)
        {
#if FGS_COMPACT
            ComboBox c = new ThemeComboBox(); c.DropDownStyle = ComboBoxStyle.DropDownList; c.Dock = DockStyle.Fill; c.Margin = new Padding(4, 3, 3, 3);
#else
            ComboBox c = new ThemeComboBox(); c.DropDownStyle = ComboBoxStyle.DropDownList; c.Dock = DockStyle.Fill; c.Margin = new Padding(4, 5, 6, 5);
#endif
            foreach (string item in items) c.Items.Add(item);
            if (c.Items.Count > 0) c.SelectedIndex = Math.Max(0, Math.Min(index, c.Items.Count - 1));
            return c;
        }

        private ComboBox ComboEditable(string[] items, string text)
        {
#if FGS_COMPACT
            ComboBox c = new ThemeComboBox(); c.DropDownStyle = ComboBoxStyle.DropDown; c.Dock = DockStyle.Fill; c.Margin = new Padding(4, 3, 3, 3);
#else
            ComboBox c = new ThemeComboBox(); c.DropDownStyle = ComboBoxStyle.DropDown; c.Dock = DockStyle.Fill; c.Margin = new Padding(4, 5, 3, 5);
#endif
            foreach (string item in items) c.Items.Add(item); c.Text = text; return c;
        }

        private CheckBox Check(string text, bool value)
        {
#if FGS_COMPACT
            CheckBox c = new ThemeCheckBox(); c.Text = text; c.Checked = value; c.AutoSize = true; c.Dock = DockStyle.Fill; c.Margin = new Padding(4, 4, 3, 2); return c;
#else
            CheckBox c = new ThemeCheckBox(); c.Text = text; c.Checked = value; c.AutoSize = true; c.Dock = DockStyle.Fill; c.Margin = new Padding(4, 7, 3, 3); return c;
#endif
        }

        private Label MidLabel(string text)
        {
            Label l = new ThemeLabel(); l.Text = text; l.Dock = DockStyle.Fill; l.TextAlign = ContentAlignment.MiddleLeft; l.Padding = new Padding(4, 0, 0, 0); return l;
        }

        // Probe only on a Plate/tool change, off the UI thread. The label uses the same
        // captured state and geometry builders as task preparation; no new hardware detection.
        private void BindDigitalGrainRouteHint(Label note)
        {
            var timer=new System.Windows.Forms.Timer {Interval=500};
            timer.Tick+=delegate {
                if(note.IsDisposed||!note.Visible||!IsHandleCreated||restoringFileEditor)return;
                string reason="media/geometry pending";
                try {
                    MediaProbeInfo media=GetSelectedMediaInfo();
                    string error;
                    var state=BuildBridgeEnvironment(out error);
                    CinematicFramePlan frame; ResizePlan resize;
                    if(media!=null&&state!=null&&CinematicFrameCore.TryBuild(media,state,out frame,out error)&&
                        ResizeCore.TryBuild(media,state,frame,out resize,out error,!HdrColorProcessingCore.NvencToSdr(media,state)&&media.IsHdr))
                        reason=NativeAv1Core.DigitalGpuBorderHint(appRoot,media,hardwareCaps,state,frame,resize)?"":G05dDigitalGrainCore.RouteReason(media,hardwareCaps,state,frame,resize);
                }catch(InvalidOperationException){}catch(ArgumentException){}catch(IOException){}
                string text=reason==""?UiText("Digital Grain · GPU → CUDA 直通","Digital Grain · GPU → CUDA direct"):
                    UiText("Digital Grain · 常规 CPU 路线","Digital Grain · standard CPU route")+" · "+reason;
                if(note.Text!=text){note.Text=text;lutToolTip.SetToolTip(note,text+"\n"+UiText("执行前按实际处理链判断；运行日志为准。","Predicted from current processing graph; execution log is authoritative."));}
            };
            note.Disposed+=delegate {timer.Stop();timer.Dispose();};
            timer.Start();
        }

        private void BindPlateRouteHint(Label note)
        {
            string key=null;
            int pw=0,ph=0;
            bool running=false;
            var timer=new System.Windows.Forms.Timer {Interval=500};
            timer.Tick+=delegate {
                if(note.IsDisposed||!note.Visible||!IsHandleCreated||restoringFileEditor)return;
                string plate=selectedGrainPlatePath??"",probe=Path.Combine(config.Get("FFMPEG_DIR"),"ffprobe.exe");
                string next=probe+"|"+plate;
                if(key!=next&&!running)
                {
                    key=next;pw=ph=0;running=true;
                    ThreadPool.QueueUserWorkItem(delegate {
                        int w=0,h=0;
                        if(!string.IsNullOrEmpty(plate))SharedGrainCore.TryProbePlateDimensions(probe,plate,out w,out h);
                        try {BeginInvoke((MethodInvoker)delegate {
                            if(note.IsDisposed)return;
                            running=false;
                            if(key==next){pw=w;ph=h;}
                        });}catch(InvalidOperationException){}
                    });
                }
                if(key!=next||running||pw<=0||ph<=0)
                {
                    note.Text=UiText("Plate 尺寸待确认 · 常规处理路线","Plate dimensions pending · standard route");
                    return;
                }
                string size=pw+"×"+ph;
                string route=UiText("常规处理路线","Standard route");
                try
                {
                    MediaProbeInfo media=GetSelectedMediaInfo();
                    string error;
                    var state=BuildBridgeEnvironment(out error);
                    if(media!=null&&state!=null)
                    {
                        CinematicFramePlan frame;ResizePlan resize;
                        if(CinematicFrameCore.TryBuild(media,state,out frame,out error)&&
                            ResizeCore.TryBuild(media,state,frame,out resize,out error,!HdrColorProcessingCore.NvencToSdr(media,state)&&media.IsHdr))
                        {
                            int w=resize.Enabled?resize.Width:media.Width,h=resize.Enabled?resize.Height:media.Height;
                            size+=" → "+w+"×"+h;
                            if(cmbCodec.SelectedIndex==0) {
                                w=frame.ActiveWidth;h=frame.ActiveHeight;size=pw+"×"+ph+" → "+w+"×"+h;
                                string rejected=NativeAv1Core.PlateHintRejection(appRoot,media,hardwareCaps,state,frame,resize);
                                bool ready=rejected.Length==0;
                                if(rejected==NativeAv1Core.PlateGpuBorderRequirement)
                                    rejected=UiText("所选边框缺少有效的 GPU 纹理，Overlay 需要 1920×1080 的 RGBA 纹理。",
                                        "The selected border needs a valid 1920×1080 RGBA texture for GPU Overlay.");
                                route=ready?(pw==w&&ph==h?UiText("GPU 直通 · 同尺寸","GPU direct · same size"):UiText("GPU 直通 · GPU 缩放","GPU direct · GPU scaling")):UiText("当前组合不可用","Current combination unavailable");
                                note.Text="Plate "+size+" · "+route;
                                lutToolTip.SetToolTip(note,ready?note.Text:rejected);
                                return;
                            }
                            bool gradeDirect=G04cLutCore.GradePlateLutEligible(media,hardwareCaps,state,frame,resize,false);
                            bool hdrColorTail=G06cHdrCore.ColorPlateTailEligible(media,hardwareCaps,state,frame,resize);
                            bool hdrPreserveTail=G06cHdrCore.PreservePlateTailEligible(media,hardwareCaps,state,frame,resize,pw,ph);
                            bool cpuToneTail=G06cHdrCore.CpuTonePlateTailEligible(media,hardwareCaps,state,frame,resize,pw,ph);
                            string aiPlateCube;
                            bool hdrGpuLut=G06cHdrCore.GpuLutPlateEligible(media,hardwareCaps,state,frame,resize,false)||
                                (frame.Filter.Length==0&&!resize.Enabled&&(G04cLutCore.HdrSdrAiPlateTransportEligible(media,hardwareCaps,state)||
                                 G04cLutCore.HdrSdrAiPlateExpandTransportEligible(media,hardwareCaps,state))&&
                                 G04cLutCore.TryCanonicalCube(selectedLutPath,100,out aiPlateCube));
                            bool resizeDirect=G04cLutCore.ResizePlateTransportEligible(media,hardwareCaps,state,frame,resize)||
                                G04cLutCore.ResizeGpuPlateLutHintEligible(media,hardwareCaps,state,frame,resize)||(resize.Enabled&&gradeDirect)||
                                G06cHdrCore.ResizePlateTailEligible(media,hardwareCaps,state,frame,resize)||(resize.Enabled&&hdrColorTail);
                            bool direct=IsGrainEnabled()&&SharedGrainCore.Engine(state)=="NATIVE"&&
                                (gradeDirect||G04cLutCore.PlateTransportEligible(media,hardwareCaps,state)||G04cLutCore.AutoPlateTransportEligible(media,hardwareCaps,state)||G04cLutCore.AutoGpuPlateLutHintEligible(media,hardwareCaps,state)||
                                (((pw|ph)&1)==0&&G06cHdrCore.RouteEligible(media,hardwareCaps,state)))&&
                                frame.Filter.Length==0&&!resize.Enabled;
                            string interpolation,engine;
                            bool frucSelected=state.TryGetValue("FG_SVP_INTERPOLATE",out interpolation)&&interpolation=="1"&&
                                state.TryGetValue("FG_INTERPOLATION_ENGINE",out engine)&&engine=="FRUC"&&!media.IsInterlaced;
                            bool frucCurrent=frucSelected&&G02cFrucPlateCore.HintProbeCurrent(hardwareCaps,state,Path.Combine(config.Get("FFMPEG_DIR"),"ffmpeg.exe"));
                            int frucRoute=frucCurrent&&hardwareCaps.FrucAvailable&&IsGrainEnabled()&&frame.Filter.Length==0?
                                (G02cFrucPlateCore.HdrColorRoute(media,hardwareCaps,state,pw,ph,frame,resize)!=G02cFrucPlateCore.Standard?G02cFrucPlateCore.HdrColorTail:
                                G02cFrucPlateCore.GpuLutHintEligible(media,hardwareCaps,state,pw,ph,frame,resize)?G02cFrucPlateCore.GpuLutTail:
                                G02cFrucPlateCore.LutRoute(media,hardwareCaps,state,pw,ph,frame,resize)!=G02cFrucPlateCore.Standard?G02cFrucPlateCore.LutTail:
                                resize.Enabled?G02cFrucPlateCore.ResizeRoute(media,hardwareCaps,state,pw,ph,frame,resize):
                                G02cFrucPlateCore.Route(media,hardwareCaps,state,pw,ph)):G02cFrucPlateCore.Standard;
                            if(frucSelected&&!frucCurrent)route=UiText("FRUC 能力待确认","FRUC capability pending");
                            else if(frucSelected&&!hardwareCaps.FrucAvailable)route=UiText("FRUC 不可用","FRUC unavailable");
                            else if(frucRoute!=G02cFrucPlateCore.Standard)
                            {
                                route=frucRoute==G02cFrucPlateCore.Both?UiText("FRUC + Plate 双段 GPU 直通","FRUC + Plate GPU direct"):UiText("Plate → CUDA 直通","Plate → CUDA direct");
                                if(frucRoute==G02cFrucPlateCore.ResizeTail)route+=UiText(" · FRUC/Resize 原路线"," · existing FRUC/Resize");
                                if(frucRoute==G02cFrucPlateCore.HdrResizeTail)route+=UiText(" · HDR P010 FRUC/Resize 原路线"," · existing HDR P010 FRUC/Resize");
                                if(frucRoute==G02cFrucPlateCore.LutTail){
                                    string recipe;state.TryGetValue(ColorGrade.StateKey,out recipe);
                                    if(ColorGrade.Parse(recipe).IsActive&&G02cFrucPlateCore.GpuLutSignalEligible(media,state))
                                        route+=UiText(" · FRUC/合成 LUT（GPU 待验证）"," · FRUC/composed LUT (GPU pending validation)");
                                    else route+=UiText(" · FRUC/CPU LUT 原路线"," · existing FRUC/CPU LUT");
                                }
                                if(frucRoute==G02cFrucPlateCore.GpuLutTail)route+=UiText(" · FRUC + GPU Normalized LUT"," · FRUC + GPU Normalized LUT");
                                if(frucRoute==G02cFrucPlateCore.HdrColorTail)route+=UiText(" · HDR P010 FRUC/调色/LUT 原路线"," · existing HDR P010 FRUC/color/LUT");
                                route+=pw==w&&ph==h?UiText(" · 同尺寸"," · same size"):UiText(" · GPU 缩放"," · GPU scaling");
                            }
                            else if(hdrPreserveTail)route=UiText("Plate → CUDA 直通 · HDR Preserve 原路线","Plate → CUDA direct · existing HDR Preserve")+
                                (resize.Enabled?UiText(" · Resize 原路线"," · existing Resize"):pw==w&&ph==h?UiText(" · 同尺寸"," · same size"):UiText(" · GPU 缩放"," · GPU scaling"));
                            else if(cpuToneTail)route=UiText("Plate → CUDA 直通 · CPU Tone Map 原路线","Plate → CUDA direct · existing CPU Tone Map")+
                                (resize.Enabled?UiText(" · Resize 原路线"," · existing Resize"):pw==w&&ph==h?UiText(" · 同尺寸"," · same size"):UiText(" · GPU 缩放"," · GPU scaling"));
                            else if(hdrGpuLut)route=UiText("GPU Normalized LUT + Plate → CUDA 直通","GPU Normalized LUT + Plate → CUDA direct")+
                                (resize.Enabled?UiText(" · Resize 原路线"," · existing Resize"):pw==w&&ph==h?UiText(" · 同尺寸"," · same size"):UiText(" · GPU 缩放"," · GPU scaling"));
                            else if(resizeDirect)route=UiText("Plate → CUDA 直通 · Resize 原路线","Plate → CUDA direct · existing Resize");
                            else if(hdrColorTail&&!resize.Enabled)route=UiText("Plate → CUDA 直通 · 调色/LUT 原路线","Plate → CUDA direct · existing color/LUT");
                            else if(direct)route=pw==w&&ph==h?UiText("GPU 直通 · 同尺寸","GPU direct · same size"):UiText("GPU 直通 · GPU 缩放","GPU direct · GPU scaling");
                        }
                    }
                }
                catch(InvalidOperationException){}
                catch(ArgumentException){}
                catch(IOException){}
                string text="Plate "+size+" · "+route;
                if(note.Text!=text)
                {
                    note.Text=text;
                    lutToolTip.SetToolTip(note,text+"\n"+UiText("按当前选中视频及完整处理配置预判；实际编码日志为准。Hable 保留原 GPU 探测及 CPU 回退；HDR FRUC 10-bit 仍需执行前预检。","Predicted from the selected video and processing configuration; execution log is authoritative. Hable retains its GPU check and CPU fallback; HDR FRUC 10-bit still requires runtime preflight."));
                }
            };
            note.Disposed+=delegate {timer.Stop();timer.Dispose();};
            timer.Start();
        }

        private Label MutedLabel(string text)
        {
            Label l = new ThemeLabel(); l.Text = text; l.Dock = DockStyle.Fill; l.TextAlign = ContentAlignment.TopLeft; l.ForeColor = ColorMuted; l.Padding = new Padding(4, 6, 4, 0); return l;
        }

        private void AddLabeledRow(TableLayoutPanel table, int row, string text, Control control)
        {
            Label l = MidLabel(text); table.Controls.Add(l, 0, row); table.Controls.Add(control, 1, row);
        }

        private void TryLoadIcon()
        {
            UiWindowIcon.Apply(this, appRoot);
        }

        private void AddFilesWithDialog()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Multiselect = true;
                dlg.Filter = "Video files|*.mp4;*.mkv;*.mov;*.avi;*.m2ts;*.mts;*.ts;*.webm;*.mpg;*.mpeg;*.vob|All files|*.*";
                if (dlg.ShowDialog(this) == DialogResult.OK) AddFiles(dlg.FileNames);
            }
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            if(preparingQueue){e.Effect=DragDropEffects.None;return;}
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            if (preparingQueue || e.Data == null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files != null) AddFiles(files);
        }

        internal void LoadStartupInputs(NativeStartupOptions startup)
        {
            StartupTiming.Mark("startup.inputs", "count=" + startup.Inputs.Count);
            foreach (string notice in startup.Notices) AppendLog("[Startup] " + notice + Environment.NewLine);
            if(startup.RifeInterpolation){
                if(!string.IsNullOrEmpty(startup.RifeModel))config.Save(new Dictionary<string,string>{{"RIFE_MODEL",startup.RifeModel}});
                cmbInterpolationMode.SelectedIndex=NvencInterpolationCore.DisplayIndex(6);
                chkInterpolation.Checked=true;
                AppendLog("[Startup] RIFE selected; files are imported without starting encoding."+Environment.NewLine);
            } else if(startup.MvuInterpolation){
                cmbInterpolationMode.SelectedIndex=NvencInterpolationCore.DisplayIndex(8);
                chkInterpolation.Checked=true;
                AppendLog("[Startup] MVUtensils selected; files are imported without starting encoding."+Environment.NewLine);
            } else if(startup.EchoInterpolation||startup.OccInterpolation){
                cmbInterpolationMode.SelectedIndex=NvencInterpolationCore.DisplayIndex(startup.OccInterpolation?7:5);
                chkInterpolation.Checked=true;
                AppendLog("[Startup] "+(startup.OccInterpolation?"OccFGv3":"EchoFG")+" selected; files are imported without starting encoding."+Environment.NewLine);
            }
            if (startup.Inputs.Count > 0)
            {
                AddFiles(startup.Inputs);
                AppendLog("[Startup] 已添加输入文件 / Added input files: " + startup.Inputs.Count.ToString(CultureInfo.InvariantCulture) + Environment.NewLine);
            }
        }

        private void AddFiles(IEnumerable<string> paths)
        {
            HashSet<string> existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ListViewItem item in listFiles.Items) if (item.Tag is string) existing.Add((string)item.Tag);
            foreach (string path in paths)
            {
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) || existing.Contains(path)) continue;
                FileInfo fi = new FileInfo(path);
                ListViewItem item = new ListViewItem(fi.Name);
                item.SubItems[0].Tag=nextQueueFileOrder++;
                item.SubItems.Add(FormatSize(fi.Length)).Tag=fi.Length;
                item.SubItems.Add(UiText("等待","Waiting"));
                item.Tag = fi.FullName;
                item.ToolTipText = fi.FullName;
                if(independentFiles&&sharedEditor!=null)fileSettings[fi.FullName]=sharedEditor.Copy();
                listFiles.Items.Add(item);
                existing.Add(path);
            }
            QueueMissingMediaProbes(true);
            UpdateStatusCount();
            if (listFiles.Items.Count > 0 && listFiles.SelectedItems.Count == 0) listFiles.Items[0].Selected = true;
            UpdateNoReencodeAvailability();
            UpdateAv1BakeAvailability();
            UpdateFileSettingsLabels();
        }

        private void ClearInputFiles()
        {
            editingFile=null;fileSettings.Clear();initializedFileSettings.Clear();completedQueueFiles.Clear();hdrToSdrCompletedQueueFiles.Clear();submittedQueueFiles.Clear();
            if (WorkshopTemporaryTables.IsTemporary(selectedAv1GrainTable)) selectedAv1GrainTable = "";
            listFiles.Items.Clear();UpdateSelectedInfo();UpdateStatusCount();
            PruneWorkshopTables();
        }

        private void RemoveSelected()
        {
            changingFileSelection=true;
            try {while(listFiles.SelectedItems.Count>0) {var item=listFiles.SelectedItems[0];string path=item.Tag as string;if(path!=null){fileSettings.Remove(path);initializedFileSettings.Remove(path);completedQueueFiles.Remove(path);hdrToSdrCompletedQueueFiles.Remove(path);submittedQueueFiles.Remove(path);mediaProbeFailures.Remove(path);}if(path==editingFile){
                editingFile=null;
                if (WorkshopTemporaryTables.IsTemporary(selectedAv1GrainTable)) selectedAv1GrainTable = "";
            }listFiles.Items.Remove(item);}}
            finally {changingFileSelection=false;}
            UpdateSelectedInfo();
            UpdateStatusCount();
            PruneWorkshopTables();
        }

        private void UpdateSelectedInfo()
        {
            QueueMissingMediaProbes();
            UpdateAv1BakeAvailability();
            StopAv1GrainInspect();
            RefreshAv1GrainTableForMedia();
            UpdateNoReencodeAvailability();

            if (listFiles.SelectedItems.Count == 0)
            {
                SetMediaInfoText(lang.T("input.info_prompt"), true);
                UpdateMediaDrivenUi(null);
                UpdateBitrateDisplays();
                return;
            }
            if (listFiles.SelectedItems.Count > 1)
            {
                SetMediaInfoText(LF("media.multi_selected", listFiles.SelectedItems.Count), true);
                UpdateMediaDrivenUi(null);
                UpdateBitrateDisplays();
                return;
            }

            string path = listFiles.SelectedItems[0].Tag as string;
            if (string.IsNullOrEmpty(path)) return;
            if (!File.Exists(path))
            {
                SetMediaInfoText(lang.T("media.file_missing"), true);
                UpdateMediaDrivenUi(null);
                UpdateBitrateDisplays();
                return;
            }

            MediaProbeInfo cached;
            if (mediaProbeCache.TryGetValue(path, out cached))
            {
                string summary = new MediaSummaryCore(lang).FormatMediaSummary(cached);
                SetMediaInfoText(summary, false);
                UpdateMediaDrivenUi(cached);
                RefreshAv1GrainTableForMedia();
                UpdateNoReencodeAvailability();
                UpdateBitrateDisplays();
                if (IsAv1Media(cached)) StartAv1GrainInspect(path, summary);
                return;
            }

            string ffprobe = Path.Combine(config.Get("FFMPEG_DIR"), "ffprobe.exe");
            if (!File.Exists(ffprobe))
            {
                SetMediaInfoText(LF("media.ffprobe_missing", ffprobe), true);
                UpdateMediaDrivenUi(null);
                UpdateBitrateDisplays();
                return;
            }

            SetMediaInfoText(lang.T("media.reading"), true);
            string failure;
            if(TryGetMediaProbeFailure(path,out failure))SetMediaInfoText(LF("media.read_failed",failure),true);
        }

        private readonly MediaProbeQueuePlan mediaProbeQueue=new MediaProbeQueuePlan();
        private bool waitingForQueueMedia;
        private readonly Dictionary<string,MediaProbeResult> mediaProbeFailures=new Dictionary<string,MediaProbeResult>(StringComparer.OrdinalIgnoreCase);
        private bool IsInputListed(string path)
        {
            foreach(ListViewItem item in listFiles.Items)if(string.Equals(item.Tag as string,path,StringComparison.OrdinalIgnoreCase))return true;
            return false;
        }
        private bool TryGetMediaProbeFailure(string path,out string detail)
        {
            detail="";MediaProbeResult result;
            if(!mediaProbeFailures.TryGetValue(path,out result))return false;
            string probe=Path.Combine(config.Get("FFMPEG_DIR"),"ffprobe.exe");
            if(result.Identity!=null && !result.Identity.IsCurrent(path,probe)){mediaProbeFailures.Remove(path);return false;}
            detail=result.FailureMessage;
            if(string.IsNullOrEmpty(detail))detail=FirstLine(result.StandardError);
            if(string.IsNullOrEmpty(detail))detail=LF("media.ffprobe_code",result.ExitCode);
            return true;
        }
        private void QueueMissingMediaProbes(bool allInputs = false)
        {
            if(mediaProbeCore==null || IsDisposed || Disposing)return;
            if(listFiles.Items.Count==0) {
                mediaProbeCore.Cancel();mediaProbeQueue.Reset();mediaProbeFailures.Clear();
                if(waitingForQueueMedia && lblRunStage!=null)lblRunStage.Text=UiText("队列已清空","Queue cleared");
                waitingForQueueMedia=false;return;
            }
            foreach(ListViewItem item in listFiles.Items) {
                if(!allInputs && !item.Selected)continue;
                string path=item.Tag as string;MediaProbeInfo info;string failure;
                if(!string.IsNullOrEmpty(path) && !mediaProbeCache.TryGetValue(path,out info) && !TryGetMediaProbeFailure(path,out failure))mediaProbeQueue.Enqueue(path);
            }
            PumpMediaProbeQueue();
        }
        private void PumpMediaProbeQueue()
        {
            if(mediaProbeQueue.Active!=null)return;
            string path;
            while((path=mediaProbeQueue.TakeNext())!=null) {
                MediaProbeInfo cached;string failure;
                if(!IsInputListed(path) || mediaProbeCache.TryGetValue(path,out cached) || TryGetMediaProbeFailure(path,out failure)) {mediaProbeQueue.Complete(path);continue;}
                string probe=Path.Combine(config.Get("FFMPEG_DIR"),"ffprobe.exe");
                if(!File.Exists(probe)) {mediaProbeQueue.Reset();SetMediaInfoText(LF("media.ffprobe_missing",probe),true);return;}
                AppendLog("[Media probe] start remaining="+mediaProbeQueue.Count+" input="+path+Environment.NewLine);
                mediaProbeCore.Start(path,probe);return;
            }
        }
        private bool QueueMediaReadyForStart()
        {
            QueueMissingMediaProbes(true);
            int missing=0;var failures=new List<string>();
            foreach(ListViewItem item in listFiles.Items) {
                string path=item.Tag as string;MediaProbeInfo info;string detail;
                if(!IsPendingQueueFile(path) || mediaProbeCache.TryGetValue(path,out info))continue;
                missing++;
                if(TryGetMediaProbeFailure(path,out detail))failures.Add(Path.GetFileName(path)+": "+detail);
            }
            if(missing==0){waitingForQueueMedia=false;return true;}
            if(failures.Count>0)FgsMessageBox.Show(this,UiText("以下文件的媒体信息读取失败，队列尚未启动：","Media probing failed; queue has not started:")+Environment.NewLine+string.Join(Environment.NewLine,failures.ToArray()),Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
            else {
                waitingForQueueMedia=true;
                string message=UiText("正在读取队列媒体信息，剩余 ","Reading queue metadata; remaining ")+missing+UiText(" 个。完成后请再次点击开始。",". Click Start again when ready.");
                if(lblRunStage!=null)lblRunStage.Text=message;
                SetMediaInfoText(message,true);
            }
            return false;
        }

        private void OnMediaProbeCompleted(MediaProbeResult result)
        {
            if (result == null || IsDisposed || Disposing || !IsHandleCreated) return;
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (result == null || IsDisposed || Disposing || !mediaProbeCore.IsCurrentResult(result)) return;
                    if(!mediaProbeQueue.Complete(result.PathValue))return;
                    bool listed=IsInputListed(result.PathValue);
                    bool current=result.Identity!=null && result.Identity.IsCurrent(result.PathValue,mediaProbeCache.ProbePath());
                    if(listed && (current || result.Identity==null)) {
                        if(result.Info!=null && result.Info.Identity!=null) {mediaProbeCache[result.PathValue]=result.Info;mediaProbeFailures.Remove(result.PathValue);}
                        else mediaProbeFailures[result.PathValue]=result;
                    }
                    UpdateAv1BakeAvailability();
                    AppendLog("[Media probe] complete valid="+current+" success="+(result.Info!=null)+" input="+result.PathValue+Environment.NewLine);
                    // Cache every completed input, even after selection changes or multi-selection.
                    QueueMissingMediaProbes();
                    if(waitingForQueueMedia && lblRunStage!=null) {
                        if(mediaProbeQueue.Count>0)lblRunStage.Text=UiText("正在读取队列媒体信息，剩余 ","Reading queue metadata; remaining ")+mediaProbeQueue.Count;
                        else {waitingForQueueMedia=false;lblRunStage.Text=mediaProbeFailures.Count==0?UiText("媒体信息已就绪，请点击开始。","Queue metadata ready; click Start."):UiText("部分文件读取失败，请检查文件后再开始。","Some inputs failed probing; check them before starting.");}
                    }
                    if(listFiles.SelectedItems.Count!=1)return;
                    string currentPath=listFiles.SelectedItems[0].Tag as string;
                    if(!string.Equals(currentPath,result.PathValue,StringComparison.OrdinalIgnoreCase))return;
                    if(!current && result.Identity!=null){SetMediaInfoText("Input or FFprobe changed; probing current input again.",true);return;}

                    if (result.Info != null)
                    {
                        string summary = new MediaSummaryCore(lang).FormatMediaSummary(result.Info);
                        SetMediaInfoText(summary, false);
                        UpdateMediaDrivenUi(result.Info);
                        RefreshAv1GrainTableForMedia();
                        UpdateNoReencodeAvailability();
                        UpdateBitrateDisplays();
                        if (IsAv1Media(result.Info)) StartAv1GrainInspect(result.PathValue, summary);
                        return;
                    }

                    string detail;
                    if (result.StartReturnedFalse)
                    {
                        detail = lang.T("media.ffprobe_start_failed");
                    }
                    else if (!string.IsNullOrEmpty(result.FailureMessage))
                    {
                        detail = result.FailureMessage;
                    }
                    else
                    {
                        detail = FirstLine(result.StandardError);
                        if (string.IsNullOrEmpty(detail)) detail = LF("media.ffprobe_code", result.ExitCode);
                    }
                    SetMediaInfoText(LF("media.read_failed", detail), true);
                    UpdateMediaDrivenUi(null);
                    UpdateBitrateDisplays();
                });
            }
            catch { }
        }

        private static bool IsAv1Media(MediaProbeInfo info)
        {
            return info != null && string.Equals(info.VideoCodec, "av1", StringComparison.OrdinalIgnoreCase);
        }

        private bool CanBakeQueuedAv1()
        {
            if (listFiles == null) return false;
            foreach (ListViewItem selected in listFiles.SelectedItems)
            {
                MediaProbeInfo selectedInfo;
                string selectedPath = selected.Tag as string;
                if (string.IsNullOrEmpty(selectedPath) || !mediaProbeCache.TryGetValue(selectedPath, out selectedInfo) || !IsAv1Media(selectedInfo)) return false;
            }
            bool hasPending = false;
            foreach (ListViewItem item in listFiles.Items)
            {
                string path = item.Tag as string;
                if (!IsPendingQueueFile(path)) continue;
                hasPending = true;
                MediaProbeInfo info;
                if (!mediaProbeCache.TryGetValue(path, out info) || !IsAv1Media(info)) return false;
            }
            return hasPending;
        }

        private void UpdateAv1BakeAvailability()
        {
            if (btnAv1Bake != null) btnAv1Bake.Enabled = CanBakeQueuedAv1();
        }

        private bool CanSelectNoReencode()
        {
            if (listFiles == null) return false;
            string path = captureInputPath;
            int count = 1;
            if (path == null) {
                count = independentFiles ? listFiles.SelectedItems.Count : listFiles.Items.Count;
                if (count != 1) return false;
                path = (independentFiles ? listFiles.SelectedItems[0] : listFiles.Items[0]).Tag as string;
            }
            MediaProbeInfo info;
            return path != null && mediaProbeCache.TryGetValue(path, out info) && NoReencodeEligibilityCore.CanSelect(info, count);
        }

        private void UpdateNoReencodeAvailability()
        {
            if (cmbCodec == null || listFiles == null) return;
            bool eligible = CanSelectNoReencode();

            string itemText = lang.T("codec.no_reencode");
            bool hasItem = cmbCodec.Items.Count >= 5 && string.Equals(Convert.ToString(cmbCodec.Items[4], CultureInfo.InvariantCulture), itemText, StringComparison.Ordinal);
            if (eligible && !hasItem)
            {
                cmbCodec.Items.Add(itemText);
            }
            else if (!eligible && hasItem)
            {
                if (cmbCodec.SelectedIndex == 4) cmbCodec.SelectedIndex = 0;
                cmbCodec.Items.RemoveAt(4);
            }
            SyncCodecPicker();
        }

        private bool GrainTuneSelected()
        {
            string key=CpuCodec()=="SVT"?"CPU_SVT_GRAIN_TUNE":CpuCodec()=="X265"?"CPU_X265_GRAIN_TUNE":"X264_GRAIN_TUNE";
            string value=config.Get(key);return value=="ON"||(value=="AUTO"&&IsGrainEnabled());
        }

        private string GetX264SettingsLabel()
        {
            if(NewCpuSelected()&&CpuCodec()=="SVT")return "SVT · preset "+config.Get("CPU_SVT_PRESET")+" / tune "+CpuEncoderCore.EffectiveSvtTune(config.Get("CPU_SVT_TUNE"),GrainTuneSelected());
            if(NewCpuSelected())return CpuCodec()+" · preset "+config.Get(CpuCodec()=="SVT"?"CPU_SVT_PRESET":"CPU_X265_PRESET")+(GrainTuneSelected()?(CpuCodec()=="SVT"?" / tune 6":" / tune grain"):"");
            string presetValue = config.Get("X264_PRESET");
            string presetLabel = string.Equals(presetValue, "medium", StringComparison.OrdinalIgnoreCase) ? "Medium" :
                (string.Equals(presetValue, "slow", StringComparison.OrdinalIgnoreCase) ? "Slow" : "Faster");
            string rateValue = config.Get("X264_RATE_MODE");
            string passLabel = string.Equals(rateValue, "3PASS", StringComparison.OrdinalIgnoreCase) ? lang.T("advanced.vbr3") :
                (string.Equals(rateValue, "2PASS", StringComparison.OrdinalIgnoreCase) ? lang.T("advanced.vbr2") : lang.T("speed.vbr1"));

            return "x264 · " + presetLabel + (GrainTuneSelected() ? " / tune grain / " : " / tune：关闭 / ") + passLabel;
        }

        private void UpdateSpeedChoices()
        {
            if (cmbCodec == null || cmbSpeed == null) return;
            

            if (cmbCodec.SelectedIndex == 2)
            {
                cmbSpeed.BeginUpdate();
                try
                {
                    cmbSpeed.Items.Clear();
                    cmbSpeed.Items.Add(GetX264SettingsLabel());
                    cmbSpeed.SelectedIndex = 0;
                }
                finally { cmbSpeed.EndUpdate(); }
                cmbSpeed.Enabled = false;
                return;
            }

            string currentText = Convert.ToString(cmbSpeed.SelectedItem, CultureInfo.InvariantCulture);
            int selectedIndex = independentFiles ? Math.Max(0,cmbSpeed.SelectedIndex) : currentText.StartsWith("Standard", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            bool allowUhq = cmbCodec.SelectedIndex == 0 && (independentFiles || hardwareCapsReady && hardwareCaps != null && hardwareCaps.Av1UhqAvailable);
            if (allowUhq && currentText.StartsWith("UHQ", StringComparison.OrdinalIgnoreCase)) selectedIndex = 2;

            cmbSpeed.BeginUpdate();
            try
            {
                cmbSpeed.Items.Clear();
                cmbSpeed.Items.Add(lang.T("speed.fast"));
                cmbSpeed.Items.Add(lang.T("speed.standard"));
                if (allowUhq) cmbSpeed.Items.Add(lang.T("speed.uhq"));
                cmbSpeed.SelectedIndex = Math.Max(0, Math.Min(cmbSpeed.Items.Count - 1, selectedIndex));
            }
            finally { cmbSpeed.EndUpdate(); }
            cmbSpeed.Enabled = cmbCodec.SelectedIndex != 4;
        }

        private void UpdateSfeUi()
        {
            if(chkSfe==null)return;
            bool ready=hardwareCapsReady&&hardwareCaps!=null;
            bool hevc=cmbCodec!=null&&cmbCodec.SelectedIndex==1,av1=cmbCodec!=null&&cmbCodec.SelectedIndex==0;
            int max=ready?(hevc?hardwareCaps.HevcSplitEncodeMaxEngines:av1?hardwareCaps.Av1SplitEncodeMaxEngines:1):1;
            bool grainCompatible=ready&&(!av1||!IsGrainEnabled()||hardwareCaps.Grav1synthSfeCompatible);
            bool speedCompatible=hevc||av1&&cmbSpeed!=null&&cmbSpeed.SelectedIndex>=1;
            chkSfe.Text=LF("sfe.engines",Math.Max(1,max));
            chkSfe.Enabled=ready&&(av1||hevc)&&max>=2&&grainCompatible&&speedCompatible;
            if(!chkSfe.Enabled&&!independentFiles)chkSfe.Checked=false;
            string gravVersion = ready ? (hardwareCaps.Grav1synthVersion ?? "") : lang.T("hardware.not_detected");
            sfeToolTip.SetToolTip(chkSfe,hevc?UiText("HEVC 分帧并行：需要多个 NVENC 引擎及实测支持。提高单任务速度，但可能降低压缩效率。关闭时禁用隐式 SFE。","HEVC split-frame encoding requires multiple NVENC engines and a successful capability probe. Faster single-task encoding may reduce compression efficiency. Off explicitly disables implicit SFE."):!av1?UiText("H.264 / x264 不支持 NVENC SFE。","H.264 / x264 do not support NVENC SFE."):!ready?lang.T("tooltip.sfe_unavailable"):!grainCompatible?LF("tooltip.sfe_version",gravVersion):!chkSfe.Enabled?lang.T("tooltip.sfe_unavailable"):LF("tooltip.sfe_ready",max,gravVersion));
        }

        private void UpdateNoReencodeUi()
        {
            if (cmbCodec == null) return;
            
            bool active = cmbCodec.SelectedIndex == 4;
            UpdateGrainEnableUi();
            if (active)
            {
                noReencodeUiActive = true;
                if (cmbContainer != null && cmbContainer.Items.Count >= 2)
                {
                    cmbContainer.Items[0] = lang.T("container.mp4_compat");
                    cmbContainer.Items[1] = lang.T("container.mkv_recommended");
                }
                if (grpGrain != null) grpGrain.Text = lang.T("grain.av1_copy");
                if (cmbContainer != null) cmbContainer.Enabled = true;
                if (cmbSpeed != null) cmbSpeed.Enabled = false;
                if (cmbBitrate != null) cmbBitrate.Enabled = false;
                if (chkBitrateAuto != null) chkBitrateAuto.Enabled = false;
                if (chkHighMotion != null) chkHighMotion.Enabled = false;
                if (cmbFps != null) cmbFps.Enabled = false;
                if (chkInterpolation != null) { chkInterpolation.Checked = false; chkInterpolation.Enabled = false; }
                if (cmbInterpolationMode != null) cmbInterpolationMode.Enabled = false;
                if (cmbInterpolationFps != null) cmbInterpolationFps.Enabled = false;
                if (cmbDeint != null) cmbDeint.Enabled = false;
                if (cmbDeintMethod != null) cmbDeintMethod.Enabled = false;
                if (chkCinematic != null) chkCinematic.Enabled = false;
                if (cmbFrameMode != null) cmbFrameMode.Enabled = false;
                
                
                
                if (btnSubtitle != null) btnSubtitle.Enabled = false;
                if(btnPreprocess!=null)btnPreprocess.Enabled=false;
                if (grpLut != null) grpLut.Enabled = false;
                if (lblFrameHelp != null) lblFrameHelp.Text = lang.T("cinematic.copy_help_full");
                if (btnStart != null) btnStart.Text = lang.T("button.start_process");
                return;
            }

            if (!noReencodeUiActive) return;
            noReencodeUiActive = false;
            if (cmbContainer != null && cmbContainer.Items.Count >= 2)
            {
                cmbContainer.Items[0] = lang.T("container.mp4");
                cmbContainer.Items[1] = lang.T("container.mkv");
            }
            if (cmbContainer != null) cmbContainer.Enabled = true;
            if (cmbSpeed != null) cmbSpeed.Enabled = true;
            if (cmbBitrate != null) cmbBitrate.Enabled = true;
            if (chkBitrateAuto != null) chkBitrateAuto.Enabled = true;
            if (chkHighMotion != null) chkHighMotion.Enabled = true;
            if (chkInterpolation != null) chkInterpolation.Enabled = true;
            if (cmbDeint != null) cmbDeint.Enabled = true;
            if (chkCinematic != null) chkCinematic.Enabled = true;
            if (cmbFrameMode != null) UpdateCinematicCropLabels();
            
            
            
            if (btnSubtitle != null) btnSubtitle.Enabled = true;
            if(btnPreprocess!=null)btnPreprocess.Enabled=true;
            if (grpLut != null) grpLut.Enabled = true;
            if (lblFrameHelp != null) lblFrameHelp.Text = lang.T("encode.frame_help");
            if (btnStart != null) btnStart.Text = lang.T("button.start_encode");
        }

        private void StopAv1GrainInspect()
        {
            if (av1GrainInspectCore != null) av1GrainInspectCore.Cancel();
        }

        private void StartAv1GrainInspect(string path, string baseSummary)
        {
            StopAv1GrainInspect();
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;

            string cached;
            if (TryGetAv1GrainState(path, out cached))
            {
                SetMediaInfoText(baseSummary + Environment.NewLine + FormatAv1GrainState(cached), false);
                return;
            }

            string ffmpeg = Path.Combine(config.Get("FFMPEG_DIR"), "ffmpeg.exe");
            if (!File.Exists(ffmpeg))
            {
                SetMediaInfoText(baseSummary + Environment.NewLine + LF("media.ffmpeg_missing", ffmpeg), false);
                return;
            }

            SetMediaInfoText(baseSummary + Environment.NewLine + lang.T("av1grain.detecting"), false);
            if (av1GrainInspectCore != null) av1GrainInspectCore.Start(path, ffmpeg);
        }

        private void OnAv1GrainInspectCompleted(Av1GrainInspectResult result)
        {
            if (result == null || IsDisposed || Disposing || !IsHandleCreated) return;
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (IsDisposed || Disposing || av1GrainInspectCore == null || !av1GrainInspectCore.IsCurrent(result.Serial)) return;
                    if (listFiles.SelectedItems.Count != 1) return;
                    string current = listFiles.SelectedItems[0].Tag as string;
                    if (!string.Equals(current, result.PathValue, StringComparison.OrdinalIgnoreCase)) return;

                    string ffmpeg = Path.Combine(config.Get("FFMPEG_DIR"), "ffmpeg.exe");
                    if (result.Identity != null && !result.Identity.IsCurrent(result.PathValue, ffmpeg)) return;

                    string display;
                    if (result.State == null)
                    {
                        string detail = result.FailureMessage;
                        if (string.IsNullOrEmpty(detail)) detail = Av1GrainInspectCore.GetFailureDetail(result.StandardError);
                        if (string.IsNullOrEmpty(detail)) detail = LF("media.return_code", result.ExitCode);
                        display = LF("av1grain.detect_failed_detail", detail);
                        if (log != null)
                        {
                            AppendLog("[AV1 Inspect] path=" + result.PathValue + Environment.NewLine);
                            AppendLog("[AV1 Inspect] exit_code=" + result.ExitCode.ToString(CultureInfo.InvariantCulture) + " · " + detail + Environment.NewLine);
                            if (!string.IsNullOrWhiteSpace(result.StandardError))
                                AppendDiagnosticLog(result.StandardError.TrimEnd() + Environment.NewLine);
                            ScrollLogToEnd();
                        }
                    }
                    else
                    {
                        if (result.State != Av1GrainInspectCore.TimedOut) av1GrainInspectCache[result.PathValue] = result;
                        display = FormatAv1GrainState(result.State);
                    }
                    MediaProbeInfo info;
                    string summary = mediaProbeCache.TryGetValue(result.PathValue, out info)
                        ? new MediaSummaryCore(lang).FormatMediaSummary(info)
                        : Path.GetFileName(result.PathValue);
                    SetMediaInfoText(summary + Environment.NewLine + display, false);
                });
            }
            catch { }
        }

        private string FormatAv1GrainState(string state)
        {
            string text = lang.T(state);
            if (text != state) return text;

            // Standalone test executables also run with the installed v5.2.12 language files.
            switch (state)
            {
                case Av1GrainInspectCore.Luma:
                    return UiText("AV1 胶片颗粒：抽查发现亮度颗粒", "AV1 Film Grain: Luma detected in sample");
                case Av1GrainInspectCore.Present:
                    return UiText("AV1 胶片颗粒：抽查确认存在", "AV1 Film Grain: Present in sample");
                case Av1GrainInspectCore.NotFound:
                    return UiText("AV1 胶片颗粒：片头抽查未检出", "AV1 Film Grain: Not detected in opening sample");
                case Av1GrainInspectCore.TimedOut:
                    return UiText("AV1 胶片颗粒：抽查超时", "AV1 Film Grain: Sample timed out");
                default:
                    return text;
            }
        }

        private bool TryGetAv1GrainState(string path, out string state)
        {
            state = null;
            Av1GrainInspectResult cached;
            if (!av1GrainInspectCache.TryGetValue(path, out cached)) return false;
            if (cached.Identity != null && cached.Identity.IsCurrent(path, Path.Combine(config.Get("FFMPEG_DIR"), "ffmpeg.exe")))
            {
                state = cached.State;
                return true;
            }
            av1GrainInspectCache.Remove(path);
            return false;
        }

        private MediaProbeInfo GetSelectedMediaInfo()
        {
            if (listFiles == null || listFiles.SelectedItems.Count != 1) return null;
            string path = listFiles.SelectedItems[0].Tag as string;
            if (string.IsNullOrEmpty(path)) return null;
            MediaProbeInfo info;
            return mediaProbeCache.TryGetValue(path, out info) ? info : null;
        }

        private void SetMediaInfoText(string text, bool muted)
        {
            if (lblMediaInfo == null) return;
            lblMediaInfo.Text = text ?? "";
            lblMediaInfo.ForeColor = muted ? ColorMuted : SystemColors.ControlText;
            try { lutToolTip.SetToolTip(lblMediaInfo, text ?? ""); } catch { }
        }

        private bool AllInputsBypassOpenSvp()
        {
            if (listFiles == null || listFiles.Items.Count == 0) return false;
            foreach (ListViewItem item in listFiles.Items)
            {
                MediaProbeInfo info; string path = item.Tag as string;
                if (path == null || !mediaProbeCache.TryGetValue(path,out info) || !HasNativeInterpolationBypass(info)) return false;
            }
            return true;
        }

        private bool HasNativeInterpolationBypass(MediaProbeInfo info)
        {
            return chkInterpolation != null && chkInterpolation.Checked && info != null && info.IsInterlaced &&
                NvencInterpolationCore.StoredIndex(cmbInterpolationMode==null?0:cmbInterpolationMode.SelectedIndex)!=6;
        }

        private bool BypassesQueuedInterpolation(string input, IDictionary<string,string> state)
        {
            MediaProbeInfo info;
            return mediaProbeCache.TryGetValue(input,out info) && SharedInterpolationBypassCore.BypassesInterlacedInput(info,state);
        }

        private double GetRecommendedOutputFps(MediaProbeInfo info)
        {
            bool interpolate = chkInterpolation != null && chkInterpolation.Checked;
            if(cmbDeintMethod!=null&&cmbDeintMethod.SelectedIndex>=3&&cmbDeint!=null&&cmbDeint.SelectedIndex==0)
                {
                double rate=BitrateRecommendationCore.ParseMediaFps(info);
                InterpolationFrameRate nominal;string why;
                if(rate<=0&&info!=null&&InterpolationFrameRateCore.TryParse("1x",info.NominalFrameRate,out nominal,out why))rate=nominal.Fps;
                return rate>0?rate*(cmbDeintMethod.SelectedIndex>=5?1.0:2.0):60.0;
            }
            if (interpolate)
            {
                if (HasNativeInterpolationBypass(info)) return BitrateRecommendationCore.ParseMediaFps(info) * (info.IsInterlaced ? 2.0 : 1.0);
                InterpolationFrameRate parsed; string error;
                string requested=cmbInterpolationFps == null ? config.Get("INTERPOLATION_TARGET_FPS") : cmbInterpolationFps.Text;
                int engineIndex=NvencInterpolationCore.StoredIndex(cmbInterpolationMode==null?0:cmbInterpolationMode.SelectedIndex);
                if (!(engineIndex==8?MvuBackendCore.TryTargetRate(info,requested,config.Get(MvuBackendCore.ConfigKey),out parsed,out error):engineIndex==6?RifeHevcCore.TryTargetRate(info,requested,out parsed,out error):EchoBackendCore.IsStoredIndex(engineIndex)?EchoBackendCore.TryTargetRate(info,requested,out parsed,out error):InterpolationFrameRateCore.TryParse(requested,info==null?"":info.AvgFrameRate,out parsed,out error))) return 0.0;
                return parsed.Fps;
            }
            return BitrateRecommendationCore.GetRecommendedOutputFps(info,
                cmbDeint != null && cmbDeint.SelectedIndex == 0,
                ordinaryFpsIndex == 1);
        }

        private MediaProbeInfo GetBitrateMediaContext()
        {
            if(captureInputPath!=null) {MediaProbeInfo capture;return mediaProbeCache.TryGetValue(captureInputPath,out capture)?capture:null;}
            MediaProbeInfo selected = GetSelectedMediaInfo();
            if (selected != null) return selected;
            if (listFiles == null || listFiles.Items.Count == 0) return null;
            string path = listFiles.Items[0].Tag as string;
            if (string.IsNullOrEmpty(path)) return null;
            MediaProbeInfo info;
            return mediaProbeCache.TryGetValue(path, out info) ? info : null;
        }

        private string RateControlKey(string option)
        { return NewCpuSelected()?"CPU_"+CpuCodec()+"_"+option:"NVENC_"+(cmbCodec.SelectedIndex==0?"AV1":cmbCodec.SelectedIndex==3?"H264":"HEVC")+"_"+option; }
        private bool IsCqSelected()
        { return cmbCodec!=null&&(cmbCodec.SelectedIndex==0||cmbCodec.SelectedIndex==1||cmbCodec.SelectedIndex==3||NewCpuSelected())&&config.Get(RateControlKey("RATE_CONTROL"))=="CQ"; }

        private bool IsCqAutomatic()
        {
            string saved=config.Get(RateControlKey("CQ_AUTO"));
            return saved.Length==0?config.Get(RateControlKey("CQ"))=="AUTO":saved.Equals("true",StringComparison.OrdinalIgnoreCase);
        }
        private string ManualCq()
        {double value;string text=config.Get(RateControlKey("CQ"));return NvencRateControlCore.TryQuality((cmbCodec.SelectedIndex==0||NewCpuSelected()&&CpuCodec()=="SVT")?"AV1":"HEVC",text,out value)?text:"23";}
        private string RecommendedCq()
        {if(NewCpuSelected())return CpuCodec()=="SVT"?"30":"22";return NvencRateControlCore.Recommend(cmbCodec.SelectedIndex==0?"AV1":cmbCodec.SelectedIndex==3?"H264":"HEVC",chkHighMotion.Checked,IsGrainEnabled());}
        private void SaveManualCq()
        {
            if(restoringFileEditor||updatingBitrateUi||!IsCqSelected())return;
            config.Save(new Dictionary<string,string>{{RateControlKey("CQ"),cmbBitrate.Text.Trim()},{RateControlKey("CQ_AUTO"),"false"}});
            updatingBitrateUi=true;try {chkBitrateAuto.Checked=false;}finally {updatingBitrateUi=false;}
        }
        private void LoadBitrateStateForCodec()
        {
            if (cmbCodec == null || cmbBitrate == null || chkBitrateAuto == null) return;
            int index = Math.Max(0, Math.Min(3, cmbCodec.SelectedIndex));
            updatingBitrateUi = true;
            try
            {
                bool cq=IsCqSelected();
                chkCq.Text=NewCpuSelected()?"CRF 模式":UiText("CQ 模式","CQ mode");
                chkCq.Enabled=cmbCodec.SelectedIndex==0||cmbCodec.SelectedIndex==1||cmbCodec.SelectedIndex==3||NewCpuSelected();chkCq.Checked=cq;
                cmbBitrate.Items.Clear();
                if(cq)cmbBitrate.Items.AddRange(NewCpuSelected()?(CpuCodec()=="SVT"?new object[]{"20","25","30","35","40"}:new object[]{"18","20","22","24","26"}):index==0?new object[]{"20","22","24","25","26","28","30"}:index==1?new object[]{"18","20","21","22","23","24","26"}:new object[]{"16","18","19","20","21","22","24"});
                else cmbBitrate.Items.AddRange(bitrateChoices);
                chkBitrateAuto.Enabled=cmbCodec.SelectedIndex!=4;
                chkBitrateAuto.Checked=cq?IsCqAutomatic():modeBitrateAuto[index];
                cmbBitrate.Text=cq?(IsCqAutomatic()?RecommendedCq():ManualCq()):modeBitrate[index];
                if(rateControlLabel!=null)rateControlLabel.Text=cq?(NewCpuSelected()?"目标质量 CRF":UiText("目标质量 CQ", "Target quality CQ")):lang.T("encode.bitrate");
                string help=UiText("CQ 数值越小质量越高，输出码率和体积不固定。勾选自动时使用 FGS 推荐：AV1 25 / HEVC 22 / H.264 20；高动态、启用颗粒各降低 1。手动数值不受影响。预置值由高画质到小体积，仅供起点参考，不保证视觉无损。0 是驱动自动，不能等同 FGS 自动推荐。", "Lower CQ targets higher quality; bitrate and size vary. Automatic: FGS starting targets AV1 25 / HEVC 22 / H.264 20; subtract 1 each for high motion and enabled grain. Manual values stay unchanged. Presets span quality to size, without a visual-lossless guarantee. Zero means driver automatic, not FGS AUTO.");
                if(NewCpuSelected())help="CPU CRF：数值越小质量越高，体积不固定。SVT 默认 30、x265 默认 22；数值不能与 NVENC CQ 横向比较。Grain 调优可在高级设置独立选择。";
                lutToolTip.SetToolTip(chkCq,help);lutToolTip.SetToolTip(cmbBitrate,cq?help:UiText("视频码率，单位 kbps。", "Video bitrate in kbps."));
            }
            finally { updatingBitrateUi = false; }
        }

        private void UpdateBitrateDisplays()
        {
            if (cmbCodec == null || cmbBitrate == null || chkBitrateAuto == null) return;
            if(chkCq!=null)chkCq.Text=NewCpuSelected()?"CRF 模式":UiText("CQ 模式","CQ mode");
                chkCq.Enabled=cmbCodec.SelectedIndex==0||cmbCodec.SelectedIndex==1||cmbCodec.SelectedIndex==3||NewCpuSelected();
            if (cmbCodec.SelectedIndex == 4) return;
            if(IsCqSelected()) {
                if(IsCqAutomatic()) {updatingBitrateUi=true;try {cmbBitrate.Text=RecommendedCq();chkBitrateAuto.Checked=true;}finally {updatingBitrateUi=false;}}
                return;
            }
            int codecIndex = Math.Max(0, Math.Min(3, cmbCodec.SelectedIndex));
            MediaProbeInfo info = GetBitrateMediaContext();
            int width = info != null ? info.Width : 1920;
            int height = info != null ? info.Height : 1080;
            bool expand=FilmBorderExpandPx()>0 && config.Get("FILM_BORDER_MODE")!="OFF" &&
                cmbCodec.SelectedIndex!=4 && !(NewCpuSelected() && CpuCodec()=="SVT");
            if(info!=null && (expand || config.Get("RESIZE_MODE")!="OFF"))
            {
                var state=PreprocessEnvironment();
                CinematicFramePlan frame;ResizePlan resize;string reason;
                if(CinematicFrameCore.TryBuild(info,state,out frame,out reason) &&
                    ResizeCore.TryBuild(info,state,frame,out resize,out reason))
                {width=frame.ActiveWidth;height=frame.ActiveHeight;expand=expand && !frame.CinematicBars;}
            }
            if(expand)
            {
                FilmBorderChoice choice;string choiceError;
                if(FilmBorderCatalogCore.TryResolve(appRoot,config.Get("FILM_BORDER_MODE"),out choice,out choiceError))
                {
                    var geometry=TryNaturalBorderGeometry(width,height,choice);
                    if(geometry!=null){width=geometry.CanvasWidth;height=geometry.CanvasHeight;}
                }
            }
            double fps = GetRecommendedOutputFps(info);
            bool highMotion = chkHighMotion != null && chkHighMotion.Checked;

            if (fps > 0.0 && modeBitrateAuto[codecIndex])
            {
                int recommended = BitrateRecommendationCore.GetRecommendedBitrate(NewCpuSelected()?(CpuCodec()=="SVT"?0:1):codecIndex, width, height, fps, highMotion);
                modeBitrate[codecIndex] = recommended.ToString(CultureInfo.InvariantCulture);
                updatingBitrateUi = true;
                try
                {
                    cmbBitrate.Text = modeBitrate[codecIndex];
                    chkBitrateAuto.Checked = true;
                }
                finally { updatingBitrateUi = false; }
            }

            
        }

        private bool IsGrainEnabled()
        { return (cmbCodec != null && cmbCodec.SelectedIndex == 4) || ordinaryGrainEnabled; }

        private void UpdateGrainEnableUi()
        {
            if(chkGrainEnabled==null)return;
            bool dedicated=cmbCodec!=null && cmbCodec.SelectedIndex==4;
            updatingGrainEnableUi=true;
            try { chkGrainEnabled.Checked=IsGrainEnabled(); chkGrainEnabled.Enabled=!dedicated; }
            finally { updatingGrainEnableUi=false; }
            if(cmbGrainMode!=null)cmbGrainMode.Enabled=IsGrainEnabled();
            if(grainContent!=null)grainContent.Enabled=IsGrainEnabled();
            UpdateFilmStockRecommendation();
            lutToolTip.SetToolTip(chkGrainEnabled,dedicated ? UiText("此模式用于添加/更换 AV1 颗粒元数据，颗粒必须开启。", "This mode changes AV1 grain metadata; grain must stay enabled.") : UiText("关闭后不添加 FGS 颗粒；不会消除输入已有颗粒。", "Disabling skips FGS grain addition; existing input grain is not removed."));
        }

        private bool IsNvencFgsim()
        {
            return IsGrainEnabled() && cmbCodec != null && (cmbCodec.SelectedIndex == 1 || cmbCodec.SelectedIndex == 3) && cmbGrainMode != null && cmbGrainMode.SelectedIndex == 2;
        }

        private string UiText(string zh, string en)
        {
            return string.Equals(lang.Code, "zh-CN", StringComparison.OrdinalIgnoreCase) ? zh : en;
        }

        private HardwareCapabilityRequest CreateHardwareRequest()
        {
            string ffmpeg = Path.Combine(config.Get("FFMPEG_DIR"), "ffmpeg.exe");
            HardwareCapabilityRequest request = new HardwareCapabilityRequest();
            request.AppRoot = appRoot;
            request.FfmpegPath = ffmpeg;
            request.Grav1synthPath = config.Get("GRAV1SYNTH");
            request.NvencQueryPath = Application.ExecutablePath;
            request.ForceDetection = false;
            request.FrucFfmpegPath = ffmpeg;
            request.SpecialFfmpegPath = config.FrucUsesMainFfmpeg() ? ffmpeg : config.Get("FRUC_FFMPEG_PATH");
            request.FrucPerf = config.Get("FRUC_PERF").ToLowerInvariant();
            request.FrucGrid = config.Get("FRUC_GRID").ToLowerInvariant();

            return request;
        }

        private void RefreshChangedHardware(string before)
        {
            if (before != HardwareCapabilityCore.ConfigurationKey(CreateHardwareRequest())) BeginHardwareDetection();
            else BeginNvencInspection();
            if(ffmpegDetailsWindow!=null&&!ffmpegDetailsWindow.IsDisposed)RefreshFfmpegDetails(false);
        }

        private void BeginHardwareDetection(bool force = false)
        {
            if (hardwareCapabilityCore == null) return;
            if (!startupCatalogReady) { hardwareForceQueued |= force; return; }
            BeginNvencInspection(force || hardwareForceQueued);
            StartupTiming.Mark("hardware.request.begin");
            HardwareCapabilityRequest request = CreateHardwareRequest();
            request.ForceDetection = force || hardwareForceQueued;
            string requestedNativeKey = HardwareCapabilityCore.NativeKey(request);
            string requestedFrucKey = HardwareCapabilityCore.FrucKey(request);
            string key = requestedNativeKey + "|FRUC|" + requestedFrucKey;
            if (refreshInProgress != CapabilityRefresh.None) {
                hardwareRefreshQueued = true;
                hardwareForceQueued |= force;
                return;
            }
            if (hardwareCapabilityCore.IsRunning) {
                // Identical requests join the active pass, including repeated refresh clicks.
                hardwareRefreshQueued = key != hardwareActiveKey;
                return;
            }
            if (bridgeTaskCoordinator != null && bridgeTaskCoordinator.IsActive) {
                hardwareRefreshQueued = true; hardwareForceQueued |= force; return;
            }
            hardwareRefreshQueued = false; hardwareForceQueued = false;
            if (!request.ForceDetection && key == hardwareAppliedKey && hardwareCaps != null && hardwareCaps.Ready && HardwareCapabilityCore.CanCacheFruc(hardwareCaps)) return;
            hardwareActiveKey = key;
            hardwareActiveNativeKey = requestedNativeKey;
            hardwareActiveFrucKey = requestedFrucKey;
            hardwareDetectionInProgress = true;
            // Keep previous codec choices while refreshing; task start remains blocked until detection finishes.
            hardwareCapsReady = hardwareCaps != null && hardwareCaps.Ready && hardwareNativeAppliedKey == hardwareActiveNativeKey;
            if(hardwareCaps!=null && (hardwareFrucAppliedKey!=requestedFrucKey || !HardwareCapabilityCore.CanCacheFruc(hardwareCaps))) {
                hardwareCaps=hardwareCaps.Clone();hardwareCaps.FrucReady=false;hardwareCaps.FrucAvailable=false;
                if(statusCapabilities.ContainsKey("FRUC")) {statusCapabilities["FRUC"].Text="FRUC ?";statusCapabilities["FRUC"].ForeColor=ColorMuted;}
                if(statusCapabilities.ContainsKey("SVT-HDR")) {statusCapabilities["SVT-HDR"].Text=CapabilityDisplayName("SVT-HDR")+" ?";statusCapabilities["SVT-HDR"].ForeColor=ColorMuted;}
            }
            UpdateFrucAvailabilityUi();
            if (!hardwareCapsReady) SetCapabilityStatusPending();
            UpdateSfeUi();
            if (statusHardware != null && !hardwareCapsReady) statusHardware.Text = lang.T("hardware.detecting");
            if (btnStart != null && (bridgeTaskCoordinator == null || !bridgeTaskCoordinator.IsActive)) btnStart.Enabled = hardwareCapsReady;
            try
            {
                StartupTiming.Mark("hardware.request");
                hardwareCapabilityCore.Start(request);
            }
            catch (Exception ex)
            {
                hardwareDetectionInProgress = false;
                if (btnStart != null && (bridgeTaskCoordinator == null || !bridgeTaskCoordinator.IsActive)) btnStart.Enabled = hardwareCapsReady;
                if (statusHardware != null) statusHardware.Text = "FFmpeg " + lang.T("hardware.not_detected") + " · " + lang.T("hardware.pending");
                if (log != null) AppendLog("[Hardware] detection start failed: " + ex.Message + Environment.NewLine);
            }
        }

        private void OnHardwareCapabilityCompleted(object sender, HardwareCapabilityCompletedEventArgs e)
        {
            if (IsDisposed || Disposing) return;
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (e == null || hardwareCapabilityCore == null || e.Generation != hardwareCapabilityCore.Generation) return;
                    hardwareDetectionInProgress = false;
                    if (hardwareRefreshQueued) { BeginHardwareDetection(); if (hardwareDetectionInProgress) return; }
                    HardwareCapabilitySnapshot caps = e != null ? e.Snapshot : null;
                    if (caps != null && caps.Ready) hardwareAppliedKey = hardwareActiveKey;
                    if (caps != null && caps.Ready)
                    {
                        bool nativeChanged = !hardwareCapsReady || !HardwareCapabilityCore.SameNativeCapabilities(hardwareCaps,caps);
                        hardwareCaps = caps;
                        hardwareCapsReady = true;
                        hardwareNativeAppliedKey = hardwareActiveNativeKey;
                        hardwareFrucAppliedKey = caps.FrucReady ? hardwareActiveFrucKey : null;
                        if(nativeChanged) ApplyHardwareCapabilities();
                        if (log != null)
                            AppendDiagnosticLog("[Hardware .NET] " + caps.Diagnostics + Environment.NewLine);
                        if (log != null && nativeChanged)
                            AppendLog("[Hardware] " + caps.GpuName + Environment.NewLine);
                    }
                    else
                    {
                        hardwareCaps = caps;
                        hardwareCapsReady = false;
                        ResetHardwareUiToPending();
                        if (log != null && caps != null && !string.IsNullOrWhiteSpace(caps.Error))
                            AppendLog("[Hardware] detection failed: " + caps.Error + Environment.NewLine);
                    }
                    UpdateFrucAvailabilityUi();
                    UpdateFrucStatus();
                    UpdateSvtHdrStatus();
                    if(caps!=null)AppendDiagnosticLog("[Hardware SVT-HDR] available="+caps.SvtHdrAvailable+" path="+CreateHardwareRequest().SpecialFfmpegPath+" reason="+caps.SvtHdrReason+Environment.NewLine);
                    if (caps != null) AppendDiagnosticLog("[Hardware FRUC] available=" + caps.FrucAvailable + " kind=" + caps.FrucFailureKind + " path=" + caps.FrucFfmpegPath + " reason=" + caps.FrucReason + Environment.NewLine);
                    if (btnStart != null && (bridgeTaskCoordinator == null || !bridgeTaskCoordinator.IsActive)) btnStart.Enabled = hardwareCapsReady;
                    StartupTiming.Mark("hardware.applied", "ready=" + hardwareCapsReady + " native=" + hardwareCapabilityCore.NativeRuns + " fruc=" + hardwareCapabilityCore.FrucRuns + " children=" + hardwareCapabilityCore.ChildProcesses);
                    ScrollLogToEnd();
                    StartQueuedRefresh();
                });
            }
            catch (InvalidOperationException) { }
        }

        private void BeginSvpRefresh(bool afterPluginUpdate = false)
        {
            BeginScopedRefresh(CapabilityRefresh.Svp,afterPluginUpdate);
        }

        private void BeginScopedRefresh(CapabilityRefresh scope, bool repeat = false)
        {
            if (hardwareCapabilityCore == null || startupClosing || (refreshInProgress == scope && !repeat)) return;
            refreshQueued |= scope;
            StartQueuedRefresh();
        }

        private void StartQueuedRefresh()
        {
            if (refreshQueued == CapabilityRefresh.None || startupClosing || !startupCatalogReady ||
                hardwareDetectionInProgress || refreshInProgress != CapabilityRefresh.None ||
                (bridgeTaskCoordinator != null && bridgeTaskCoordinator.IsActive)) return;
            var scope = (refreshQueued & CapabilityRefresh.Svp) != 0 ? CapabilityRefresh.Svp :
                (refreshQueued & CapabilityRefresh.Fruc) != 0 ? CapabilityRefresh.Fruc : CapabilityRefresh.SvtHdr;
            var request = CreateHardwareRequest();
            string key = HardwareCapabilityCore.RefreshKey(request,scope);
            string label = scope == CapabilityRefresh.Svp ? "SVP" : scope == CapabilityRefresh.Fruc ? "FRUC" : "SVT-HDR";
            if (!hardwareCapabilityCore.StartScopedRefresh(request,scope,delegate(HardwareCapabilitySnapshot result, string nativeKey)
            {
                try { BeginInvoke((MethodInvoker)delegate
                {
                    refreshInProgress = CapabilityRefresh.None;
                    if (startupClosing) return;
                    if (result != null && key == HardwareCapabilityCore.RefreshKey(CreateHardwareRequest(),scope))
                    {
                        hardwareCaps = hardwareCaps == null ? new HardwareCapabilitySnapshot() : hardwareCaps.Clone();
                        HardwareCapabilityCore.CopyRefresh(result,hardwareCaps,scope);
                        if (nativeKey != null)
                        {
                            hardwareNativeAppliedKey = nativeKey;
                            if (hardwareFrucAppliedKey == HardwareCapabilityCore.FrucKey(request))
                                hardwareAppliedKey = nativeKey + "|FRUC|" + hardwareFrucAppliedKey;
                        }
                        string details = scope == CapabilityRefresh.Svp ? result.Diagnostics ?? result.OpenSvpGpuReason :
                            scope == CapabilityRefresh.Fruc ? result.FrucReason : result.SvtHdrReason;
                        AppendDiagnosticLog("[Hardware " + label + "] " + details + Environment.NewLine);
                    }
                    if (hardwareCaps != null)
                    {
                        if (scope == CapabilityRefresh.Svp) UpdateSvpStatus(hardwareCaps);
                        else if (scope == CapabilityRefresh.Fruc) { UpdateFrucAvailabilityUi(); UpdateFrucStatus(); }
                        else UpdateSvtHdrStatus();
                    }
                    if (hardwareRefreshQueued) BeginHardwareDetection();
                    StartQueuedRefresh();
                }); } catch (InvalidOperationException) { }
            })) return;
            refreshQueued &= ~scope;
            refreshInProgress = scope;
            if (statusCapabilities.ContainsKey(label))
            {
                statusCapabilities[label].Text = CapabilityDisplayName(label) + " …";
                statusCapabilities[label].ForeColor = ColorMuted;
            }
        }

        private void UpdateSvtHdrStatus()
        {
            if (hardwareCaps == null || !hardwareCaps.SvtHdrReady) return;
            SetCapabilityStatus("SVT-HDR",hardwareCaps.SvtHdrAvailable);
            if (statusCapabilities.ContainsKey("SVT-HDR"))
                statusCapabilities["SVT-HDR"].ToolTipText =  "SVT-AV1-Tritium / HDR · " + CreateHardwareRequest().SpecialFfmpegPath + "\r\n" + hardwareCaps.SvtHdrReason;
        }

        private void ApplyHardwareCapabilities()
        {
            if (!hardwareCapsReady || hardwareCaps == null) return;
            string cacheText = hardwareCaps.CacheState;
            if (string.Equals(cacheText, "Detected", StringComparison.OrdinalIgnoreCase)) cacheText = lang.T("hardware.cache_detected");
            else if (string.Equals(cacheText, "Cached", StringComparison.OrdinalIgnoreCase)) cacheText = lang.T("hardware.cache_cached");

            if (statusHardware != null)
            {
                statusHardware.Text = SafeHardwareText(hardwareCaps.GpuName);
                string details = "GPU " + SafeHardwareText(hardwareCaps.GpuName) + " · Driver " + SafeHardwareText(hardwareCaps.DriverVersion) +
                    " · FFmpeg " + SafeHardwareText(hardwareCaps.FfmpegVersion) + " · " + SafeHardwareText(cacheText);
                statusHardware.ToolTipText = details;
                statusFfmpeg.ToolTipText = details;
                UpdateToolDetails(ffmpegDetailsWindow);
            }
            SetCapabilityStatus("AV1", hardwareCaps.Av1Available);
            SetCapabilityStatus("UHQ", hardwareCaps.Av1UhqAvailable);
            SetCapabilityStatus("HEVC", hardwareCaps.HevcAvailable);
            SetCapabilityStatus("H.264",hardwareCaps.H264Available);
            SetCapabilityStatus("SVT-HDR",hardwareCaps.SvtHdrAvailable);
            if(statusCapabilities.ContainsKey("SVT-HDR"))statusCapabilities["SVT-HDR"].ToolTipText= "SVT-AV1-Tritium / HDR · "+CreateHardwareRequest().SpecialFfmpegPath+"\r\n"+hardwareCaps.SvtHdrReason;
            UpdateSvpStatus(hardwareCaps);
            UpdateFrucAvailabilityUi(); UpdateFrucStatus(); UpdateNvencStatus();


            if (cmbCodec != null && cmbCodec.Items.Count >= 4)
            {
                changingCodecForHardware = true;
                try
                {
                    cmbCodec.Items[0] = hardwareCaps.Av1Available ? lang.T("codec.av1_default") : lang.T("codec.av1_unavailable");
                    cmbCodec.Items[1] = hardwareCaps.HevcAvailable ? lang.T("codec.hevc_scan") : lang.T("codec.hevc_unavailable");
                    cmbCodec.Items[2] = lang.T("codec.x264_default");
                    cmbCodec.Items[3] = hardwareCaps.H264Available ? "H.264 · NVENC" : UiText("H.264 · 不可用", "H.264 · unavailable");
                    if (!independentFiles && cmbCodec.SelectedIndex == 0 && !hardwareCaps.Av1Available)
                        {config.SaveValue("CPU_CODEC","SVT");cmbCodec.SelectedIndex=2;}
                    else if (!independentFiles && cmbCodec.SelectedIndex == 1 && !hardwareCaps.HevcAvailable)
                    {
                        if (hardwareCaps.Av1Available) cmbCodec.SelectedIndex = 0;
                        else {config.SaveValue("CPU_CODEC","X264");cmbCodec.SelectedIndex = 2;}
                    }

                }
                finally { changingCodecForHardware = false; }
            }
            SyncCodecPicker();UpdateSpeedChoices();
            UpdateSfeUi();
            UpdateHardwareDependentControls();
        }

        private void SetCapabilityStatusPending()
        {
            foreach (KeyValuePair<string,ToolStripStatusLabel> pair in statusCapabilities)
            { pair.Value.Text = CapabilityDisplayName(pair.Key) + " ?"; pair.Value.ForeColor = ColorMuted; }
            UpdateNvencStatus();
        }

        private void SetCapabilityStatus(string name, bool available)
        {
            ToolStripStatusLabel item;
            if (!statusCapabilities.TryGetValue(name, out item)) return;
            item.Text = CapabilityDisplayName(name) + (available ? " ✓" : " ✗");
            item.ForeColor = available ? Color.FromArgb(25, 135, 65) : Color.FromArgb(190, 50, 45);
            item.ToolTipText = CapabilityDisplayName(name) + " · " + lang.T(available ? "hardware.available" : "hardware.unavailable") + "\r\n" + Convert.ToString(item.Tag);
        }

        private string FrucUiSummary()
        {
            if ((hardwareDetectionInProgress && !hardwareCapsReady) || hardwareCaps == null || !hardwareCaps.FrucReady)
                return UiText("FRUC Vulkan 正在检测，请稍后重试。", "FRUC Vulkan detection is pending.");
            string kind = hardwareCaps.FrucFailureKind;
            string summary = kind == "FFMPEG" ? UiText("FFmpeg 缺少 FRUC 滤镜或路径不可用", "FFmpeg filter/path unavailable") :
                kind == "DEVICE" ? UiText("所选显卡 / 驱动不支持 FRUC", "Selected GPU / driver limitation") :
                kind == "CONFIG" ? UiText("FRUC 参数无效", "Invalid FRUC configuration") :
                kind == "UNSUPPORTED" ? UiText("当前构建或设备不支持此 FRUC 组合", "Unsupported FRUC build/device combination") :
                UiText("FRUC 运行预检失败", "FRUC runtime preflight failed");
            return summary;
        }

        private string FrucUiReason()
        {
            // Normal UI uses the concise reason. Full probe output stays in the diagnostic log.
            return FrucToolTipText();
        }

        private string FrucToolTipText()
        {
            if ((hardwareDetectionInProgress && !hardwareCapsReady) || hardwareCaps == null || !hardwareCaps.FrucReady) return FrucUiSummary();
            if (hardwareCaps.FrucAvailable)
                return UiText("FRUC Vulkan 小样本预检通过。实际输入和组合仍需验证。", "FRUC Vulkan small-sample probe passed. Actual inputs/combinations still require testing.");
            return FrucUiSummary() + Environment.NewLine + UiText("详细原因请查看任务日志。", "See the task log for details.");
        }

        private void UpdateFrucAvailabilityUi()
        {
            if (cmbInterpolationMode == null || cmbInterpolationMode.Items.Count < 3) return;
            string label = "FRUC Vulkan · HDR";
            if ((hardwareDetectionInProgress && !hardwareCapsReady) || hardwareCaps == null || !hardwareCaps.FrucReady)
                label += UiText(" · 检测中", " · pending");
            else if (!hardwareCaps.FrucAvailable)
                label += hardwareCaps.FrucFailureKind == "FFMPEG" ? UiText(" · 不可用：FFmpeg", " · unavailable: FFmpeg") :
                    hardwareCaps.FrucFailureKind == "DEVICE" ? UiText(" · 不可用：设备/驱动", " · unavailable: device/driver") :
                    hardwareCaps.FrucFailureKind == "UNSUPPORTED" ? UiText(" · 不可用：组合不支持", " · unavailable: unsupported combination") :
                    hardwareCaps.FrucFailureKind == "CONFIG" ? UiText(" · 不可用：参数无效", " · unavailable: invalid parameters") :
                    UiText(" · 不可用：预检失败", " · unavailable: preflight");
            updatingFrucUi = true;
            try { cmbInterpolationMode.Items[NvencInterpolationCore.DisplayIndex(2)] = label; }
            finally { updatingFrucUi = false; }
            cmbInterpolationMode.Invalidate();
            if (lutToolTip != null) lutToolTip.SetToolTip(cmbInterpolationMode, FrucToolTipText());
        }

        private void UpdateSvpStatus(HardwareCapabilitySnapshot caps)
        {
            SetCapabilityStatus("SVP", caps.OpenSvpGpuAvailable);
            if (statusCapabilities.ContainsKey("SVP"))
                statusCapabilities["SVP"].ToolTipText = UiText(
                    "SVP-GPU：" + (caps.OpenSvpGpuAvailable ? "插件 GPU 自检通过" : "插件 GPU 自检失败：" + caps.OpenSvpGpuReason) + "。点击只复检 SVP。",
                    "SVP-GPU: " + (caps.OpenSvpGpuAvailable ? "GPU plugin probe passed" : "GPU plugin probe failed: " + caps.OpenSvpGpuReason) + ". Click to refresh SVP only.");
        }

        private void UpdateFrucStatus()
        {
            if (hardwareCaps == null || !hardwareCaps.FrucReady || hardwareDetectionInProgress) return;
            SetCapabilityStatus("FRUC", hardwareCaps.FrucAvailable);
            if (statusCapabilities.ContainsKey("FRUC"))
                statusCapabilities["FRUC"].ToolTipText = FrucToolTipText();
        }

        private void ResetHardwareUiToPending()
        {
            SetCapabilityStatusPending();
            if (statusHardware != null)
            {
                string ffmpegVersion = hardwareCaps != null ? hardwareCaps.FfmpegVersion : "";
                if (string.IsNullOrWhiteSpace(ffmpegVersion)) ffmpegVersion = lang.T("hardware.not_detected");
                statusHardware.Text = "FFmpeg " + ffmpegVersion + " · " + lang.T("hardware.pending");
            }
            if (cmbCodec != null && cmbCodec.Items.Count >= 4)
            {
                cmbCodec.Items[0] = lang.T("codec.av1_default");
                cmbCodec.Items[1] = lang.T("codec.hevc_scan");
                cmbCodec.Items[2] = lang.T("codec.x264_default");
                cmbCodec.Items[3] = "H.264 · NVENC";
            }
            SyncCodecPicker();UpdateSpeedChoices();
            UpdateSfeUi();
            UpdateHardwareDependentControls();
        }

        private string SafeHardwareText(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? lang.T("hardware.not_detected") : value;
        }

        private bool GuardUnavailableCodecSelection()
        {
            if (changingCodecForHardware || !hardwareCapsReady || hardwareCaps == null || cmbCodec == null) return false;
            int selected = cmbCodec.SelectedIndex;
            if (selected == 0 && !hardwareCaps.Av1Available)
            {
                // AV1 remains AV1: hardware availability changes only its encoder backend.
                changingCodecForHardware=true;
                try {config.SaveValue("CPU_CODEC","SVT");cmbCodec.SelectedIndex=2;}
                finally {changingCodecForHardware=false;}
                return true;
            }
            if (selected == 1 && !hardwareCaps.HevcAvailable)
            {
                int fallback = hardwareCaps.Av1Available ? 0 : 2;
                if (fallback >= 0)
                {
                    changingCodecForHardware = true;
                    try { if(fallback==2)config.SaveValue("CPU_CODEC","X264");cmbCodec.SelectedIndex = fallback; }
                    finally { changingCodecForHardware = false; }
                }
                FgsMessageBox.Show(this, lang.T("error.hevc_unavailable"), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return true;
            }
            if(selected==3&&!hardwareCaps.H264Available) { FgsMessageBox.Show(this,UiText("当前 GPU/FFmpeg 不支持 H.264 NVENC。","H.264 NVENC is unavailable."),Text);changingCodecForHardware=true;try{cmbCodec.SelectedIndex=hardwareCaps.HevcAvailable?1:2;}finally{changingCodecForHardware=false;}return true;}

            return false;
        }

        private void UpdateHardwareDependentControls()
        {
            
        }

        private bool ValidateHardwareForSelectedCodec()
        {
            if (!hardwareCapsReady || hardwareCaps == null || cmbCodec == null) return true;
            if (cmbCodec.SelectedIndex == 0 && !hardwareCaps.Av1Available)
            {
                FgsMessageBox.Show(this, lang.T("error.av1_unavailable"), Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
            if (cmbCodec.SelectedIndex == 1 && !hardwareCaps.HevcAvailable)
            {
                FgsMessageBox.Show(this, lang.T("error.hevc_unavailable"), Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
            if(cmbCodec.SelectedIndex==3&&!hardwareCaps.H264Available){FgsMessageBox.Show(this,UiText("H.264 NVENC 不可用。","H.264 NVENC is unavailable."),Text);return false;}

            return true;
        }

        // Independent of ListView's native label-tip state and repaint lifecycle.
        private void InitializeQueueFileHints()
        {
            var tip = new ThemeToolTip { ShowAlways = true };
            var hover = new System.Windows.Forms.Timer { Interval = 500 };
            ListViewItem candidate = null;
            string shown = null;
            Action clear = delegate { hover.Stop(); tip.Hide(listFiles); tip.SetToolTip(listFiles, null); candidate = null; shown = null; };
            listFiles.MouseMove += delegate(object sender, MouseEventArgs e) {
                if (Control.MouseButtons != MouseButtons.None) { clear(); return; }
                ListViewItem item = listFiles.GetItemAt(e.X, e.Y);
                if (item == candidate) return;
                clear(); candidate = item;
                if (item != null) hover.Start();
            };
            hover.Tick += delegate {
                hover.Stop();
                Point point = listFiles.PointToClient(Cursor.Position);
                if (!ContainsFocus && Form.ActiveForm != this) { clear(); return; }
                if (candidate == null || listFiles.GetItemAt(point.X, point.Y) != candidate || Control.MouseButtons != MouseButtons.None) { clear(); return; }
                shown = candidate.ToolTipText;
                if (string.IsNullOrEmpty(shown)) shown = candidate.Tag as string;
                if (string.IsNullOrEmpty(shown)) return;
                // SetToolTip also supplies the full text to ThemeToolTip's size calculation.
                tip.SetToolTip(listFiles, shown);
                tip.Show(shown, listFiles, point.X + 16, point.Y + 22, 20000);
            };
            listFiles.MouseLeave += delegate { clear(); };
            listFiles.MouseDown += delegate { clear(); };
            listFiles.MouseWheel += delegate { clear(); };
            listFiles.KeyDown += delegate { clear(); };
            listFiles.ClientSizeChanged += delegate { clear(); };
            Deactivate += delegate { clear(); };
            listFiles.Disposed += delegate { hover.Dispose(); tip.Dispose(); };
        }

        private void UpdateQueueElapsedLabel()
        {
            if (encodingMonitor == null) return;
            TimeSpan elapsed; string status;
            lock (queueClockSync) { elapsed = queueClock.Elapsed; status = queueClockStatus; }
            string text = UiText("全队列耗时 ", "Queue elapsed ") + FormatTaskElapsed(elapsed).Split('.')[0];
            if (!string.IsNullOrEmpty(status)) text += " · " + status;
            encodingMonitor.SetQueueElapsed(text);
        }

        private async void StartBridgeExecution()
        {
            if (preparingQueue || bridgeTaskCoordinator == null || bridgeTaskCoordinator.IsActive) return;
            preparingQueue = true;
            cancelQueuePreparation=false;
            rifePreparationHashes.Clear();
            System.Threading.Interlocked.Exchange(ref fgb02RuntimeFailure, null);
            queueHistory = new QueueCompletionHistory(chkQueueHistory != null && chkQueueHistory.Checked, independentFiles);
            lock (queueClockSync) { queueClock.Restart(); queueClockStatus = ""; }
            UpdateQueueElapsedLabel();
            try { await StartBridgeExecutionCore(); }
            finally {
                preparingQueue = false;
                rifePreparationHashes.Clear();
                lock (queueClockSync) {
                    if (!bridgeTaskCoordinator.IsActive && queueClock.IsRunning) {
                        queueClock.Stop(); queueClockStatus = UiText("未启动", "Not started");
                    }
                }
                UpdateQueueElapsedLabel();
            }
        }

        private async System.Threading.Tasks.Task StartBridgeExecutionCore()
        {
            if (bridgeTaskCoordinator == null || bridgeTaskCoordinator.IsActive) return;
            ClearExistingOutputNotice();
            if (listFiles == null || listFiles.Items.Count == 0)
            {
                FgsMessageBox.Show(this, lang.T("info.add_video"), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!startupCatalogReady || (hardwareDetectionInProgress && !hardwareCapsReady))
            {
                FgsMessageBox.Show(this, lang.T("hardware.detecting"), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!RequiredGrainCatalogReady()) {
                EnsureCurrentGrainCatalog(false);
                FgsMessageBox.Show(this, UiText("颗粒列表正在加载；完成后请重试。", "Loading the grain catalog; retry when ready."));
                return;
            }
            if(PendingQueueInputs().Count==0){FgsMessageBox.Show(this,UiText("全部完成。双击文件可重做该项，点击重置可重做全部。已有输出不会被覆盖。","All items complete. Double-click a file to redo it, or Reset to redo all. Existing outputs will not be overwritten."),Text);return;}
            if(!QueueMediaReadyForStart())return;
            if(independentFiles) {await StartIndependentQueue();return;}
            if (!ValidateHardwareForSelectedCodec()) return;

            if (chkEncodePreview.Checked && !numPreviewDuration.ValidateInput()) return;
            string error;
            SortedDictionary<string, string> state = BuildBridgeEnvironment(out error);
            if (state == null)
            {
                FgsMessageBox.Show(this, error, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (chkEncodePreview != null && chkEncodePreview.Checked)
            {
                double startSeconds;
                if (!SharedEncodePreviewCore.TryParseStart(txtPreviewStart.Text, out startSeconds))
                { FgsMessageBox.Show(this, UiText("预览开始时间须为 00:00:00，分钟和秒须小于 60。", "Use HH:MM:SS; minutes and seconds must be below 60."), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                state["FG_ENCODE_PREVIEW"] = "1";
                state["FG_PREVIEW_START"] = txtPreviewStart.Text;
                state["FG_PREVIEW_SECONDS"] = numPreviewDuration.Value.ToString(CultureInfo.InvariantCulture);
            }

            bool noReencode = cmbCodec != null && cmbCodec.SelectedIndex == 4;
            if (!noReencode && chkInterpolation.Checked && NvencInterpolationCore.StoredIndex(cmbInterpolationMode.SelectedIndex) == 2 &&
                (hardwareCaps == null || !hardwareCaps.FrucReady || !hardwareCaps.FrucAvailable))
            { FgsMessageBox.Show(this, FrucUiReason(), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            List<string> inputs = new List<string>();
            foreach (ListViewItem item in listFiles.Items)
            {
                string path = item.Tag as string;
                if (IsPendingQueueFile(path)) inputs.Add(path);
            }

            if(inputs.Count==0){FgsMessageBox.Show(this,lang.T("info.add_video"),Text,MessageBoxButtons.OK,MessageBoxIcon.Information);return;}
            if (taskLog != null) taskLog.Dispose();
            taskLog = new FullLogFileCore(appRoot, "Task", GetLogEntryLimit());
            fullLogErrorReported = false;
            BeginTimelinePreparation(inputs.Count);
            AppendTaskLog("[Task log] " + taskLog.FilePath + Environment.NewLine);
            AppendTaskLog("[Task] started=" + DateTime.Now.ToString("o", CultureInfo.InvariantCulture) + " build=" + TestBuild + Environment.NewLine);
            foreach (string input in inputs) AppendTaskLog("[Task input] " + input + Environment.NewLine);
            foreach (KeyValuePair<string, string> setting in state) AppendTaskDiagnosticLog(setting.Key + "=" + setting.Value + Environment.NewLine);

            if (inputs.Count > 1)
            {
                await StartSharedQueue(inputs, state, noReencode);
                return;
            }
            BridgePreparedExecution prepared;
            MediaProbeInfo nativeInfo;mediaProbeCache.TryGetValue(inputs[0],out nativeInfo);
            string nativeReason;
            var singlePlan=await PrepareQueueItem(inputs[0],nativeInfo,state,hardwareCaps,noReencode);
            prepared=singlePlan.Item1;nativeReason=singlePlan.Item2;
            if(cancelQueuePreparation){BridgeExecutionCore.CleanupTemporaryFiles(prepared==null?null:prepared.ExecutionRequest);return;}
            if(prepared==null)
            {
                ShowExistingOutputNotice(FindExistingOutputPath(nativeReason));
                AppendTaskLog("[Native boundary] stopped: "+nativeReason+Environment.NewLine);
                FgsMessageBox.Show(this,Fgb02FriendlyReason(nativeReason),Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
                return;
            }
            if(noReencode)state["FG_MODE"]="AV1";

            foreach (string inputPath in prepared.InputFiles)
            {
                if (log != null) AppendTaskLog("[Runner] input preflight: exists=1 path=\"" + inputPath + "\"" + Environment.NewLine);
            }

            MediaProbeInfo info = GetBitrateMediaContext();
            double outputFps = GetRecommendedOutputFps(info);
            BridgeTaskRequest taskRequest = BridgeRequestPreparationCore.CreateTask(prepared, outputFps);
            WorkspacePreflightIssue workspaceIssue;
            if (!WorkspacePreflightCore.CheckPlanned(inputs, new List<BridgeTaskRequest>{taskRequest},
                mediaProbeCache, delegate(WorkspaceSpaceWarning warning)
                {
                    string message = LF(warning.IsOutput ? "warning.output_space" : "warning.temp_space",
                        warning.Path, FormatWorkspaceBytes(warning.Available), FormatWorkspaceBytes(warning.Required), FormatWorkspaceBytes(warning.Reserve));
                    return FgsMessageBox.Show(this, message, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button2) == DialogResult.Yes;
                }, out workspaceIssue))
            {
                if (workspaceIssue != null)
                    FgsMessageBox.Show(this, LF(workspaceIssue.Key, workspaceIssue.Path, workspaceIssue.Detail), Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                BridgeExecutionCore.CleanupTemporaryFiles(prepared.ExecutionRequest);
                AddTimelineRow(UiText("任务未启动 · 工作区检查未通过或已取消","Task not started · Workspace check failed or declined"),TimelineWarning);
                return;
            }
            taskRequest.NativeBackend = true;
            activeRunNativeBackend = true;
            string runCodecMode;
            if (!state.TryGetValue("FG_MODE", out runCodecMode))
                runCodecMode = noReencode ? "AV1" : "";
            activeRunCodecName = CpuEncoderCore.IsNewCpu(state)?runCodecMode:string.Equals(runCodecMode, "HEVC", StringComparison.OrdinalIgnoreCase) ? "HEVC" :
                string.Equals(runCodecMode, "AV1", StringComparison.OrdinalIgnoreCase) ? "AV1" : "x264";
            if (log != null)
            {
                AppendTaskLog(Environment.NewLine + "============================================================" + Environment.NewLine);
                AppendTaskLog((noReencode
                    ? UiText("[Native .NET AV1] AV1 不重编码原生执行", "[Native .NET AV1] Native AV1 no-reencode execution")
                    : string.Equals(state["FG_MODE"],"AV1",StringComparison.OrdinalIgnoreCase)
                    ? UiText("[Native .NET AV1] AV1 原生执行", "[Native .NET AV1] Native AV1 execution")
                    : string.Equals(state["FG_MODE"],"HEVC",StringComparison.OrdinalIgnoreCase)
                    ? UiText("[Native .NET HEVC] HEVC 原生执行", "[Native .NET HEVC] Native HEVC execution")
                    : CpuEncoderCore.IsNewCpu(state)?"[Native .NET CPU] "+state["FG_MODE"]+" CPU 原生执行": UiText("[Native .NET x264] x264 原生执行", "[Native .NET x264] Native x264 execution"))+Environment.NewLine);
                AppendTaskLog(UiText("输入文件数：", "Input files: ") + prepared.InputFiles.Count.ToString(CultureInfo.InvariantCulture) + Environment.NewLine);
                if (!noReencode) AppendTaskLog(UiText("推荐输出 FPS：", "Recommended output FPS: ") + outputFps.ToString("0.###", CultureInfo.InvariantCulture) + Environment.NewLine);
                AppendTaskLog(UiText("Native 执行工具：", "Native execution tool: ") + prepared.ToolPath + Environment.NewLine);
                foreach (KeyValuePair<string, string> pair in state)
                    AppendTaskDiagnosticLog(pair.Key + "=" + pair.Value + Environment.NewLine);
                AppendTaskLog("------------------------------------------------------------" + Environment.NewLine);
            }

            try
            {
                ScrollLogToEnd();
                submittedQueueFiles.Clear();foreach(string input in inputs)submittedQueueFiles.Add(input);
                RegisterQueueHistory(new List<BridgeTaskRequest> { taskRequest });
                bridgeTaskCoordinator.Start(taskRequest);
            }
            catch (Exception ex)
            {
                BridgeExecutionCore.CleanupTemporaryFiles(prepared.ExecutionRequest);
                if (progressRun != null)
                {
                    progressRun.MarqueeAnimationSpeed = 0;
                    progressRun.Style = ProgressBarStyle.Blocks;
                    progressRun.Value = 0;
                }
                SetTaskbarProgress(0,0);
                AppendTaskLog("[Task] start failed: " + ex.ToString() + Environment.NewLine);
                if (lblRunStage != null) lblRunStage.Text = UiText("启动失败", "Start failed");
                FgsMessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async System.Threading.Tasks.Task StartSharedQueue(List<string> inputs, SortedDictionary<string, string> capturedState, bool noReencode, IDictionary<string,SortedDictionary<string,string>> fileStates = null)
        {
            List<BridgeTaskRequest> tasks = new List<BridgeTaskRequest>();
            HashSet<string> outputs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> inputNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            BridgePreparedExecution prepared = null;
            try
            {
                WorkspacePreflightIssue issue;
                foreach (string input in inputs)
                {
                    prepared = null;
                    if(fileStates!=null) {
                        capturedState=new SortedDictionary<string,string>(fileStates[input],StringComparer.OrdinalIgnoreCase);
                        noReencode=capturedState["FG_QUEUE_NO_REENCODE"]=="1";
                    }
                    foreach(var pair in capturedState)AppendTaskDiagnosticLog("[Queue snapshot] input="+input+" "+pair.Key+"="+pair.Value+Environment.NewLine);
                    string targetDir = capturedState["FG_OUTPUT_MODE"] == "CUSTOM" ? capturedState["FG_OUTPUT_CUSTOM_DIR"] : Path.GetDirectoryName(input);
                    string collisionKey = Path.Combine(Path.GetFullPath(targetDir), Path.GetFileNameWithoutExtension(input));
                    if (!inputNames.Add(collisionKey)) throw new InvalidOperationException("Queue has duplicate output stems: " + input);
                    MediaProbeInfo info;
                    if (!File.Exists(input)) throw new FileNotFoundException("Queue input is unavailable.", input);
                    if (!mediaProbeCache.TryGetValue(input, out info)) throw new InvalidOperationException("Media probe is not ready: " + input);
                    SortedDictionary<string,string> itemState = new SortedDictionary<string,string>(capturedState, StringComparer.OrdinalIgnoreCase);
                    if (noReencode) itemState["FG_MODE"] = "AV1";
                    string reason;
                    var candidate=await PrepareQueueItem(input,info,itemState,hardwareCaps,noReencode);
                    prepared=candidate.Item1;reason=candidate.Item2;
                    if(cancelQueuePreparation)throw new OperationCanceledException("Queue preparation cancelled.");
                    if(prepared==null)
                        throw new InvalidOperationException("Native queue preparation stopped: "+input+" : "+reason);
                    if (prepared.ExecutionRequest.OutputFiles != null)
                        foreach (string output in prepared.ExecutionRequest.OutputFiles)
                            if (!outputs.Add(Path.GetFullPath(output))) throw new InvalidOperationException("Queue output collision: " + output);
                    BridgeTaskRequest task = BridgeRequestPreparationCore.CreateTask(prepared, fileStates==null?GetRecommendedOutputFps(info):double.Parse(capturedState["FG_QUEUE_OUTPUT_FPS"],CultureInfo.InvariantCulture));
                    task.NativeBackend = true;
                    task.ExecutionRequest.SkipPreviewSpool = task.ExecutionRequest.SkipPreviewSpool || (!config.GetBool("OUTPUT_PREVIEW_AUTO_OPEN") && outputPreviewWindow == null);
                    tasks.Add(task);
                    prepared = null;
                    AppendTaskLog("[Queue] prepared " + tasks.Count + "/" + inputs.Count + " backend=Native" + " input=" + input + Environment.NewLine);
                }
                // Prepared requests are frozen; one plan-aware check covers both
                // shared and independently-configured queue entries before launch.
                if (!WorkspacePreflightCore.CheckPlanned(inputs, tasks, mediaProbeCache,
                    delegate(WorkspaceSpaceWarning warning)
                    {
                        return FgsMessageBox.Show(this, LF(warning.IsOutput ? "warning.output_space" : "warning.temp_space",
                            warning.Path, FormatWorkspaceBytes(warning.Available), FormatWorkspaceBytes(warning.Required), FormatWorkspaceBytes(warning.Reserve)),
                            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
                    }, out issue))
                    throw new InvalidOperationException(issue == null ? "Queue workspace check was declined." : LF(issue.Key, issue.Path, issue.Detail));
                submittedQueueFiles.Clear();foreach(string input in inputs)submittedQueueFiles.Add(input);
                bridgeTaskCoordinator.SkipFailedFiles=config.GetBool("QUEUE_SKIP_FAILED");
                AppendTaskLog("[Queue] skip_failed="+bridgeTaskCoordinator.SkipFailedFiles+" (frozen at start)"+Environment.NewLine);
                RegisterQueueHistory(tasks);
                bridgeTaskCoordinator.StartQueue(tasks);
            }
            catch (Exception ex)
            {
                if (prepared != null) BridgeExecutionCore.CleanupTemporaryFiles(prepared.ExecutionRequest);
                foreach (BridgeTaskRequest task in tasks) BridgeExecutionCore.CleanupTemporaryFiles(task.ExecutionRequest);
                SetTaskbarProgress(0,0);
                ShowExistingOutputNotice(FindExistingOutputPath(ex.Message));
                AppendTaskLog("[Queue] preparation/start failed: " + ex + Environment.NewLine);
                if (lblRunStage != null) lblRunStage.Text = UiText("队列未启动", "Queue not started");
                if(!cancelQueuePreparation) FgsMessageBox.Show(this, Fgb02FriendlyReason(ex.Message), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // Only RIFE preparation does large pinned-file reads and synchronous external probes.
        // Freeze its inputs before leaving the UI thread; disable editors, not the window itself.
        private void SuspendPreparationControls(Control host, List<Control> suspended)
        {
            foreach(Control child in host.Controls) {
                // Native ListView paints its unused client area with the system
                // window brush when an ancestor is disabled. Keep the list/log
                // and all their ancestors enabled; lock only queue input.
                if(child==btnCancelTask||child==listFiles||child==log||child.Name=="MAIN_MONITOR_PAGE")continue;
                if(child is TabPage || child==mainTabs || child.Contains(btnCancelTask)||child.Contains(listFiles)||child.Contains(log))
                {SuspendPreparationControls(child,suspended);continue;}
                if(child.Enabled){child.Enabled=false;suspended.Add(child);}
            }
        }
        private async System.Threading.Tasks.Task<Tuple<BridgePreparedExecution,string>> PrepareQueueItem(string input,MediaProbeInfo info,IDictionary<string,string> state,HardwareCapabilitySnapshot caps,bool noReencode)
        {
            if(!RifeHevcCore.Selected(state)) {
                BridgePreparedExecution result;string reason;
                NativeExecutionPreparationCore.TryPrepare(appRoot,input,info,state,caps,noReencode,out result,out reason);
                return Tuple.Create(result,reason);
            }
            var frozen=new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);
            var media=info==null?null:info.InterpolationPlanningView();
            var hardware=caps==null?null:caps.Clone();
            string root=appRoot;
            var suspended=new List<Control>();
            var queueList=(ThemeListView)listFiles;
            queueList.PreparationInputLocked=true;
            SuspendPreparationControls(this,suspended);
            btnCancelTask.Enabled=true;
            FormClosingEventHandler closing=delegate(object sender,FormClosingEventArgs e){cancelQueuePreparation=true;e.Cancel=true;};
            FormClosing+=closing;
            try {
                return await System.Threading.Tasks.Task.Factory.StartNew(delegate {
                    BridgePreparedExecution result=null;string reason="";
                    RifeHevcCore.BeginPreparationHashScope(rifePreparationHashes,delegate{return cancelQueuePreparation;});
                    try {
                        if(!cancelQueuePreparation)
                            NativeExecutionPreparationCore.TryPrepare(root,input,media,frozen,hardware,noReencode,out result,out reason);
                        return Tuple.Create(result,reason);
                    } finally {RifeHevcCore.EndPreparationHashScope();}
                }, CancellationToken.None,System.Threading.Tasks.TaskCreationOptions.None,System.Threading.Tasks.TaskScheduler.Default);
            } finally {
                FormClosing-=closing;
                foreach(var control in suspended)if(!control.IsDisposed)control.Enabled=true;
                queueList.PreparationInputLocked=false;
                btnCancelTask.Enabled=false;
            }
        }
        private void CancelBridgeExecution()
        {
            if(preparingQueue && (bridgeTaskCoordinator==null||!bridgeTaskCoordinator.IsActive)){
                cancelQueuePreparation=true;
                if(btnCancelTask!=null)btnCancelTask.Enabled=false;
                return;
            }
            if (bridgeTaskCoordinator == null || !bridgeTaskCoordinator.IsActive) return;
            bridgeTaskCoordinator.Cancel();
        }

        private void OnBridgeTaskStateChanged(object sender, BridgeTaskStateChangedEventArgs e)
        {
            QueueCompletionHistory history = queueHistory;
            if (history != null && e != null && e.State == BridgeTaskState.Running) history.Running(e.Task);
            if(e!=null&&e.State==BridgeTaskState.Running){
                lock(runUiSync){lastQueuedTimelineStage="";}
                // Start telemetry before the worker can publish its first packet/stage.
                var task=e.Task;var request=task==null?null:task.ExecutionRequest;
                if(encodingMonitor!=null)encodingMonitor.StartTask(request==null?null:request.Environment,task!=null&&task.NoReencode,request);
            }
            if (IsDisposed || Disposing || !IsHandleCreated) return;
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (IsDisposed || Disposing) return;

                    bool idle = e == null || e.State == BridgeTaskState.Idle;
                    if (btnStart != null) btnStart.Enabled = idle && (!hardwareDetectionInProgress || hardwareCapsReady);
                    if (encodePreviewPanel != null) encodePreviewPanel.Enabled = idle;
                    if (btnCancelTask != null) btnCancelTask.Enabled = e != null && e.State == BridgeTaskState.Running;

                    if (e == null) return;
                    // The worker can publish its first stage before this UI callback runs.
                    if(e.State != BridgeTaskState.Running)ClearPendingRunProgress();
                    UpdateQueueFileState(e);
                    if (idle) PruneWorkshopTables();
                    if (e.State == BridgeTaskState.Running)
                    {
                        BridgeTaskRequest task = e.Task;
                        SelectRunMonitorForStartedTask(task,bridgeTaskCoordinator!=null&&bridgeTaskCoordinator.IsActive);
                        outputPreviewTask=task;
                        if(task!=null && task.QueueIndex<=1 && (task.ExecutionRequest == null || !task.ExecutionRequest.SkipPreviewSpool) && outputPreviewWindow==null && config.GetBool("OUTPUT_PREVIEW_AUTO_OPEN"))ShowOutputPreview();
                        bool noReencode = task != null && task.NoReencode;
                        IDictionary<string, string> state = task != null && task.ExecutionRequest != null ? task.ExecutionRequest.Environment : null;
                        activeRunNativeBackend = task != null && task.NativeBackend;
                        string codec;
                        activeRunCodecName = state != null && state.TryGetValue("FG_MODE", out codec) ? codec : "AV1";
                        if (lblRunStage != null)
                        {
                            if (noReencode)
                                lblRunStage.Text = UiText("AV1 不重编码处理中", "AV1 no-reencode running");
                            else
                            {
                                string codecName = string.IsNullOrWhiteSpace(activeRunCodecName) ? "x264" : activeRunCodecName;
                                lblRunStage.Text = UiText("Native .NET " + codecName + " 编码处理中", "Native .NET " + codecName + " encoding");
                            }
                        }
                        if (task != null && task.QueueTotal > 1 && lblRunStage != null)
                            lblRunStage.Text = "[" + task.QueueIndex + "/" + task.QueueTotal + "] " + lblRunStage.Text;
                        StartTimelineItem(task);
                        if (lblRunMetric != null)
                        {
                            string value;
                            if (noReencode)
                                lblRunMetric.Text = "grain: " + (state != null && state.TryGetValue("FG_AV1_GRAIN_MODE", out value) ? value : "—") + "   video: copy";
                            else
                                lblRunMetric.Text = (state != null && state.TryGetValue("FG_GRAIN_ENGINE", out value) ? (SharedGrainCore.IsEnabled(state) ? "grain: " + value : "颗粒：关闭") + "   " : "") +
                                    "FPS: " + (task == null ? 0.0 : task.RecommendedOutputFps).ToString("0.###", CultureInfo.InvariantCulture);
                        }
                        if (progressRun != null)
                        {
                            progressRun.Value = task != null && task.QueueTotal > 1 ? ((task.QueueIndex - 1) * 1000 / task.QueueTotal) : 0;
                            progressRun.Style = ProgressBarStyle.Marquee;
                            progressRun.MarqueeAnimationSpeed = 25;
                        }
                        SetTaskbarProgress(1,0);
                        ScrollLogToEnd();
                    }
                    else if (e.State == BridgeTaskState.Cancelling)
                    {
                        SetTaskbarProgress(0,0);
                        if (lblRunStage != null) lblRunStage.Text = UiText("正在取消任务...", "Cancelling task...");
                        if (log != null)
                        {
                            AppendTaskLog(UiText("[Runner] 正在请求终止进程树...", "[Runner] Requesting process-tree termination...") + Environment.NewLine);
                            RemoveTimelineProgress();
                            AddTimelineRow(UiText("正在取消任务…","Cancelling task…"),TimelineWarning);
                        }
                    }
                });
            }
            catch (InvalidOperationException) { }
        }

        // One warning at the end of a failed combined run. Preparation failures still use the existing modal path.
        private string fgb02RuntimeFailure;
        private static string Fgb02Option(IDictionary<string,string> state, string key)
        {
            string value;
            return state != null && state.TryGetValue(key,out value) ? (value ?? "") : "";
        }
        private static bool IsFgb02CombinedTask(BridgeTaskRequest task)
        {
            IDictionary<string,string> s = task == null || task.ExecutionRequest == null ? null : task.ExecutionRequest.Environment;
            string engine=Fgb02Option(s,"FG_INTERPOLATION_ENGINE");
            string border=Fgb02Option(s,"FG_FILM_BORDER_MODE");
            return string.Equals(Fgb02Option(s,"FG_MODE"),"HEVC",StringComparison.OrdinalIgnoreCase) &&
                Fgb02Option(s,"FG_SVP_INTERPOLATE")=="1" &&
                border.Length>0 && !string.Equals(border,"OFF",StringComparison.OrdinalIgnoreCase) &&
                (engine.Length==0 || string.Equals(engine,"SVP",StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(engine,"NVENC_AI",StringComparison.OrdinalIgnoreCase));
        }
        private void CaptureFgb02RuntimeFailure(BridgeTaskRequest task, BridgeExecutionResult result)
        {
            if (result==null || result.Cancelled || (result.Exception==null && result.ExitCode==0) ||
                !IsFgb02CombinedTask(task)) return;
            string path=task.ExecutionRequest.InputFiles!=null && task.ExecutionRequest.InputFiles.Count>0
                ? Path.GetFileName(task.ExecutionRequest.InputFiles[0]) : "";
            string detail=result.Exception!=null ? result.Exception.Message :
                "exit_code="+result.ExitCode.ToString(CultureInfo.InvariantCulture);
            string text="插帧＋胶片边框编码失败 / Interpolation + film border failed"+
                Environment.NewLine+path+Environment.NewLine+detail+Environment.NewLine+
                "请查看任务日志；不会自动改变位深、色彩范围或改走 CPU 边框。 / See task log; no automatic format or CPU fallback.";
            System.Threading.Interlocked.CompareExchange(ref fgb02RuntimeFailure,text,null);
        }
        private static string Fgb02FriendlyReason(string reason)
        {
            if (string.IsNullOrEmpty(reason)) return reason;
            string message="";
            if (reason.Contains("FGB-02 SDR GPU film border currently requires"))
                message="当前视频的 SDR 色彩标记或范围不受 FGB-02 GPU 组合支持。\n支持 BT.709 TV Limited；PC Full Range 仅开放明确 BT.709 的 8-bit NVEncC AI 普通覆盖式边框（关闭颗粒）。其他 PC 组合不自动转换范围。";
            else if (reason.Contains("HDR film border requires limited-range"))
                message="当前 HDR 视频不满足胶片边框要求的 BT.2020 PQ/HLG、TV Limited 色彩格式。\nPC Full Range 已列入 TODO，不自动转换范围；可先关闭胶片边框。";
            else if (reason.Contains("HDR VFG path requires"))
                message="当前 HDR 素材不符合 NVEncC AI 路线的 10-bit BT.2020 PQ/HLG 4:2:0 要求。\n仅接受明确标记 TV 或 PC 的素材；不自动改变色彩范围或位深。";
            else if (reason.Contains("FGB-02 requires S4 Vulkan/CUDA GPU compositing"))
                message="当前设置不能使用插帧＋GPU 胶片边框。\n请检查编码器、反交错、缩放、LUT、调色、字幕及颗粒组合；不会自动回退 CPU 边框。";
            else if (reason.Contains("S2 film border with interpolation is not yet validated"))
                message="该编码器或插帧引擎尚不支持与胶片边框同时使用。\n请选择已验证的 HEVC NVENC＋SVP／NVEncC AI 组合，或单独使用其中一项。";
            else if (reason.Contains("HDR-to-SDR border requires"))
                message="HDR 转 SDR 边框要求逐行及受支持的处理组合；外扩要求 HEVC NVENC，关闭预处理。NVEncC AI 可搭配 GPU Normalized LUT 和 Grain Plate 外扩。无颗粒、Grain Plate 和 Digital Grain 支持已验证的混合几何及 CPU 精确或 GPU Normalized LUT；GPU LUT 暂不与额外调色、字幕混用，字幕仅支持已验证的无颗粒路线。";
            return message.Length==0 ? reason : message.Replace("\n",Environment.NewLine)+
                Environment.NewLine+Environment.NewLine+"[Detail] "+reason;
        }

        private readonly object runUiSync=new object();
        private string lastQueuedTimelineStage="";
        private string pendingExistingOutput;
        private BridgeProgressEventArgs pendingRunStage,pendingRunMetrics,pendingRunProgress;
        private System.Windows.Forms.Timer runUiTimer;
        private void InitializeRunUiUpdates()
        {
            runUiTimer=new System.Windows.Forms.Timer {Interval=100};
            runUiTimer.Tick+=delegate {FlushRunUiUpdates();};runUiTimer.Start();
            FormClosed+=delegate {runUiTimer.Stop();runUiTimer.Dispose();lock(runUiSync){lastQueuedTimelineStage="";pendingRunStage=pendingRunMetrics=pendingRunProgress=null;}};
        }
        private void OnBridgeExecutionLogLine(object sender, BridgeLogLineEventArgs e)
        {
            if(e.Line.StartsWith("FGS_VIDEO_PACKET ",StringComparison.Ordinal)){
                if(encodingMonitor!=null)encodingMonitor.Feed(e);
                return;
            }
            string conflict = FindExistingOutputPath(e.Line);
            if (conflict != null) lock(runUiSync) pendingExistingOutput = conflict;
            string prefix=e.Stream==BridgeLogStream.StandardError?"[stderr] ":e.Stream==BridgeLogStream.StandardOutput?"[stdout] ":"[runner] ";
            string line=prefix+e.Line+Environment.NewLine;
            if(encodingMonitor!=null)encodingMonitor.Feed(e);
            QueueCompletionHistory history = queueHistory; if (history != null) history.Log(e.Line);
            WriteTaskLog(line);
            // Raw tool output is disk-only; existing monitor/history consumers above are unchanged.
        }
        private void OnBridgeExecutionProgressChanged(object sender, BridgeProgressEventArgs e)
        {
            if(IsDisposed||Disposing||e==null)return;
            bool recordStage=false;
            lock(runUiSync) {
                if(e.HasStage){
                    pendingRunStage=e;
                    string key=TimelineStageKey(e);
                    if(key!=lastQueuedTimelineStage){lastQueuedTimelineStage=key;recordStage=true;}
                }
                if(e.HasMetrics)pendingRunMetrics=e;
                if(e.HasProgress)pendingRunProgress=e;
            }
            // Stage changes must not be lost to the coalesced 100 ms metrics timer.
            if(recordStage&&IsHandleCreated)try{BeginInvoke((MethodInvoker)delegate {
                if(!IsDisposed&&!Disposing)RecordTimelineStage(e);
            });}catch(InvalidOperationException){}
        }
        private void ClearPendingRunProgress()
        {
            lock(runUiSync){pendingRunStage=pendingRunMetrics=pendingRunProgress=null;}
        }
        private void FlushRunUiUpdates()
        {
            if(IsDisposed||Disposing)return;
            string conflict;BridgeProgressEventArgs stage,metrics,progress;
            lock(runUiSync) {
                conflict=pendingExistingOutput;pendingExistingOutput=null;
                stage=pendingRunStage;metrics=pendingRunMetrics;progress=pendingRunProgress;
                pendingRunStage=pendingRunMetrics=pendingRunProgress=null;
            }
            if(conflict!=null)ShowExistingOutputNotice(conflict);
            CheckTimelineLogError();
            if(encodingMonitor!=null)encodingMonitor.RefreshSnapshot();
            UpdateQueueElapsedLabel();
            if(bridgeTaskCoordinator==null||bridgeTaskCoordinator.State!=BridgeTaskState.Running)return;
                    if (stage != null && stage.HasStage && lblRunStage != null)
                    {
                        string queuePrefix, stageTitle = SplitQueueStage(stage.StageText, out queuePrefix);
                        bool cpuAlert = stageTitle.StartsWith(CpuRouteStageAlertCore.Marker, StringComparison.Ordinal);
                        lblRunStage.ForeColor = cpuAlert ? Color.FromArgb(191, 99, 18) : SystemColors.ControlText;
                        string stagePrefix = UiText("阶段 ", "Stage ") + stage.StageCurrent.ToString(CultureInfo.InvariantCulture) + "/" + stage.StageTotal.ToString(CultureInfo.InvariantCulture);
                        string alertText = cpuAlert ? stageTitle.Substring(CpuRouteStageAlertCore.Marker.Length) : "";
                        int alertEnd = alertText.IndexOf(" · ", StringComparison.Ordinal);
                        string alertReason = alertEnd < 0 ? alertText : alertText.Substring(0, alertEnd);
                        string alertStage = alertEnd < 0 ? "" : alertText.Substring(alertEnd + 3);
                        lblRunStage.Text = cpuAlert
                            ? queuePrefix + "⚠ CPU · " + alertReason + " · " + stagePrefix + (alertStage.Length == 0 ? "" : " · " + alertStage)
                            : (activeRunNativeBackend ? "Native .NET " + (string.IsNullOrWhiteSpace(activeRunCodecName) ? "" : activeRunCodecName + " · ") : "") +
                              stagePrefix + " · " + stage.StageText;
                        if(encodingMonitor!=null)encodingMonitor.SetStage(stage.StageText);
                    }

                    if (metrics != null && metrics.HasMetrics && lblRunMetric != null)
                    {
                        string metricText = "FPS: " + metrics.FpsText;
                        if (!string.IsNullOrWhiteSpace(metrics.SpeedText)) metricText += "   Speed: " + metrics.SpeedText + "x";
                        if (!string.IsNullOrWhiteSpace(metrics.EtaText)) metricText += "   ETA: " + metrics.EtaText;
                        lblRunMetric.Text = metricText;
                        if(encodingMonitor!=null)encodingMonitor.SetMetrics(metricText);
                    }

                    if (progress != null && progress.HasProgress && progressRun != null)
                    {
                        progressRun.MarqueeAnimationSpeed = 0;
                        progressRun.Style = ProgressBarStyle.Continuous;
                        int value = Math.Max(progressRun.Minimum, Math.Min(progressRun.Maximum, progress.ProgressPermille));
                        progressRun.Value = value;
                        SetTaskbarProgress(2,value);
                    }
            RefreshTimelineProgress(metrics,progress);
        }

        private void AppendDiagnosticLog(string text)
        {
            if (fullLog != null) fullLog.Write(text);
        }

        // One complete transcript per application session, plus independently
        // retained task logs for targeted diagnostics. Write raw output and
        // completion events through the same disk-only path.
        private void WriteTaskLog(string text)
        {
            FullLogFileCore session=fullLog, task=taskLog;
            if(session!=null)session.Write(text);
            if(task!=null&&task!=session)task.Write(text);
        }

        private void AppendTaskDiagnosticLog(string text)
        {
            WriteTaskLog(text);
        }

        private void AppendTaskLog(string text)
        {
            WriteTaskLog(text);
            if(text.StartsWith("[Native boundary] stopped:",StringComparison.Ordinal)||
                text.StartsWith("[Task] start failed:",StringComparison.Ordinal)||
                text.StartsWith("[Queue] preparation/start failed:",StringComparison.Ordinal))
                AddTimelineRow(UiText("任务未启动 · 请查看完整日志","Task not started · See full log"),TimelineError);
            CheckTimelineLogError();
        }

        private void AppendLog(string text)
        {
            if (fullLog != null) fullLog.Write(text);
            CheckTimelineLogError();
        }

        private void CheckTimelineLogError()
        {
            FullLogFileCore failedLog = taskLog != null && !string.IsNullOrEmpty(taskLog.Error) ? taskLog : fullLog;
            if (failedLog != null && !string.IsNullOrEmpty(failedLog.Error) && !fullLogErrorReported)
            {
                fullLogErrorReported = true;
                AddTimelineRow(UiText("完整日志写入失败：","Full log write failed: ")+failedLog.Error,TimelineError);
            }
        }

        // Display-only stage history. Raw logs, execution, taskbar and monitor keep their original data.
        private static readonly Color TimelineActive=Color.FromArgb(30,100,175), TimelineSuccess=Color.FromArgb(42,137,82),
            TimelineWarning=Color.FromArgb(150,112,0), TimelineError=Color.FromArgb(189,42,42);
        private ListViewItem timelineStageRow,timelineProgressRow;
        private string timelineStageTitle="",timelineStageKey="",timelineMetricText="",timelinePercentText="";
        private long timelineUpdatedAt;
        private void ResizeTimelineColumns()
        {
            if(log==null||log.Columns.Count!=2)return;
#if FGS_COMPACT
            int width=Math.Max(1,log.ClientSize.Width-log.Columns[0].Width-2);
            if(log.Columns[1].Width!=width)log.Columns[1].Width=width;
#else
            log.Columns[1].Width=Math.Max(60,log.ClientSize.Width-log.Columns[0].Width-SystemInformation.VerticalScrollBarWidth-4);
#endif
        }
        private ListViewItem AddTimelineRow(string text,Color color)
        {
            if(log==null||log.IsDisposed||log.Disposing)return null;
            var row=new ListViewItem(new[]{DateTime.Now.ToString("HH:mm:ss",CultureInfo.InvariantCulture),text??""});
            row.ForeColor=color;row.ToolTipText=row.SubItems[1].Text;
            log.Items.Add(row);
            if(log.Items.Count>2000)log.Items.RemoveAt(0);
            ScrollLogToEnd();return row;
        }
        private string ReadFullLogText()
        {
            FullLogFileCore selected = fullLog;
            return selected == null ? "" : selected.ReadText();
        }
        private void CopyFullLog()
        {
            try
            {
                string text = ReadFullLogText();
                if (text.Length > 0) Clipboard.SetText(text, TextDataFormat.UnicodeText);
            }
            catch (Exception ex) { FgsMessageBox.Show(this, ex.Message, UiText("日志", "Log"), MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
        private void ClearTimelineRows()
        {
            if(log!=null)log.Items.Clear();
            timelineStageRow=timelineProgressRow=null;timelineUpdatedAt=0;
        }
        // Only the first accepted running item switches pages; preparation or a
        // declined launch leaves the selected tab alone, as do later queue items.
        private void SelectRunMonitorForStartedTask(BridgeTaskRequest task,bool active)
        {
            if(active&&task!=null&&task.QueueIndex<=1&&mainTabs!=null)mainTabs.SelectedIndex=1;
        }
        private void BeginTimelinePreparation(int count)
        {
            ClearTimelineRows();timelineStageTitle=timelineStageKey=timelineMetricText=timelinePercentText="";
            AddTimelineRow(UiText("准备任务 · 文件数：","Preparing task · Files: ")+count.ToString(CultureInfo.InvariantCulture),TimelineActive);
        }
        private void RemoveTimelineProgress()
        {
            if(timelineProgressRow!=null&&timelineProgressRow.ListView==log)log.Items.Remove(timelineProgressRow);
            timelineProgressRow=null;timelineMetricText=timelinePercentText="";timelineUpdatedAt=0;
        }
        private void StartTimelineItem(BridgeTaskRequest task)
        {
            RemoveTimelineProgress();timelineStageRow=null;timelineStageKey="";
            string prefix=task!=null&&task.QueueTotal>1?"["+task.QueueIndex+"/"+task.QueueTotal+"] ":"";
            string input=task!=null&&task.ExecutionRequest!=null&&task.ExecutionRequest.InputFiles!=null&&task.ExecutionRequest.InputFiles.Count>0?
                Path.GetFileName(task.ExecutionRequest.InputFiles[0]):"";
            AddTimelineRow(prefix+UiText("开始处理：","Processing: ")+input,TimelineActive);
            timelineStageTitle=prefix+UiText("执行任务","Executing task");
            timelineStageRow=AddTimelineRow(timelineStageTitle,TimelineActive);
        }
        private static string SplitQueueStage(string title,out string queue)
        {
            queue="";
            if(title.StartsWith("[Queue ",StringComparison.Ordinal)){
                int end=title.IndexOf("] ",StringComparison.Ordinal);
                if(end>=0){queue=title.Substring(0,end+2);title=title.Substring(end+2);}
            }
            return title;
        }
        private static string TimelineStageKey(BridgeProgressEventArgs e)
        {return e.StageCurrent.ToString(CultureInfo.InvariantCulture)+"/"+e.StageTotal.ToString(CultureInfo.InvariantCulture)+"|"+e.StageText;}
        private void RecordTimelineStage(BridgeProgressEventArgs stage)
        {
            string key=TimelineStageKey(stage);
            if(key==timelineStageKey)return;
            RemoveTimelineProgress();
            if(timelineStageRow!=null&&timelineStageRow.ListView==log)timelineStageRow.ForeColor=ColorMuted;
            timelineStageKey=key;
            string queue, title=SplitQueueStage(stage.StageText,out queue);
            bool warning=title.StartsWith(CpuRouteStageAlertCore.Marker,StringComparison.Ordinal);
            if(warning)title="CPU · "+title.Substring(CpuRouteStageAlertCore.Marker.Length);
            if(title=="Post-run validation")title=UiText("输出校验","Output validation");
            else if(title=="FRUC shared timestamp preparation")title=UiText("FRUC 时间轴准备","FRUC timeline preparation");
            timelineStageTitle=queue+UiText("阶段 ","Stage ")+stage.StageCurrent+"/"+stage.StageTotal+" · "+title;
            timelineStageRow=AddTimelineRow(timelineStageTitle,warning?TimelineWarning:TimelineActive);
        }
        private void RefreshTimelineProgress(BridgeProgressEventArgs metrics,BridgeProgressEventArgs progress)
        {
            if(metrics!=null&&metrics.HasMetrics){
                timelineMetricText=string.IsNullOrWhiteSpace(metrics.FpsText)?"":"FPS: "+metrics.FpsText;
                if(!string.IsNullOrWhiteSpace(metrics.SpeedText))timelineMetricText+="  Speed: "+metrics.SpeedText+"x";
                if(!string.IsNullOrWhiteSpace(metrics.EtaText))timelineMetricText+="  ETA: "+metrics.EtaText;
            }
            if(progress!=null&&progress.HasProgress)timelinePercentText=UiText("总进度 ","Overall ")+(Math.Max(0,Math.Min(1000,progress.ProgressPermille))/10.0).ToString("0.0",CultureInfo.InvariantCulture)+"%";
            string text=(timelinePercentText+"  "+timelineMetricText).Trim();
            if(text.Length==0||timelineStageTitle.Length==0)return;
            long now=Stopwatch.GetTimestamp();
            if(timelineUpdatedAt!=0&&now-timelineUpdatedAt<Stopwatch.Frequency)return;
            timelineUpdatedAt=now;
            if(timelineStageRow==null||timelineStageRow.ListView!=log)timelineStageRow=AddTimelineRow(timelineStageTitle,TimelineActive);
            if(timelineProgressRow==null||timelineProgressRow.ListView!=log)timelineProgressRow=AddTimelineRow(text,ColorMuted);
            else if(timelineProgressRow.SubItems[1].Text!=text){timelineProgressRow.SubItems[1].Text=text;timelineProgressRow.ToolTipText=text;}
        }
        private void FinishTimelineItem(BridgeTaskRequest task,BridgeExecutionResult result)
        {
            RemoveTimelineProgress();
            bool ok=!result.Cancelled&&result.Exception==null&&result.ExitCode==0;
            Color color=result.Cancelled||result.HasMediaWarning?TimelineWarning:ok?TimelineSuccess:TimelineError;
            if(timelineStageRow!=null&&timelineStageRow.ListView==log)timelineStageRow.ForeColor=color;
            string prefix=task!=null&&task.QueueTotal>1?"["+task.QueueIndex+"/"+task.QueueTotal+"] ":"";
            string status=result.Cancelled?UiText("已取消","Cancelled"):result.HasMediaWarning?UiText("文件完成 · 源码流损伤警告 · 查看完整日志","File completed with bitstream damage warning · See full log"):ok?UiText("文件处理完成","File completed"):
                UiText("文件处理失败 · 查看完整日志","File failed · See full log")+" (exit "+result.ExitCode+")";
            AddTimelineRow(prefix+status+" · "+FormatTaskElapsed(result.TotalElapsed),color);
            timelineStageRow=null;timelineStageKey=timelineStageTitle="";
        }

        private int GetLogEntryLimit()
        {
            int value = config == null ? 100 : config.GetInt("LOG_ENTRY_LIMIT", 100);
            return Math.Max(0, Math.Min(10000, value));
        }

        private void ClearLogFolder()
        {
            string dir = Path.Combine(appRoot, "Logs");
            if (!Directory.Exists(dir))
            {
                FgsMessageBox.Show(this, UiText("日志目录为空。", "The log folder is empty."), UiText("日志", "Log"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            DialogResult confirm = FgsMessageBox.Show(this,
                UiText("确定清空 FGS Logs 目录中的日志文件吗？\n\n当前正在使用的日志会保留。", "Clear log files from the FGS Logs folder?\n\nLogs currently in use will be kept."),
                UiText("清空日志目录", "Clear log folder"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (confirm != DialogResult.Yes) return;

            int deleted = 0, kept = 0;
            try
            {
                foreach (string file in Directory.GetFiles(dir, "FGS_*.log", SearchOption.TopDirectoryOnly))
                {
                    try { File.Delete(file); deleted++; }
                    catch { kept++; }
                }
                AppendLog("[Log] cleanup: deleted=" + deleted.ToString(CultureInfo.InvariantCulture) + " kept=" + kept.ToString(CultureInfo.InvariantCulture) + Environment.NewLine);
                FgsMessageBox.Show(this,
                    UiText("日志清理完成。删除：", "Log cleanup completed. Deleted: ") + deleted.ToString(CultureInfo.InvariantCulture) +
                    UiText("，保留：", ", kept: ") + kept.ToString(CultureInfo.InvariantCulture),
                    UiText("日志", "Log"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                FgsMessageBox.Show(this, ex.Message, UiText("日志", "Log"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OpenFullLog(bool folder)
        {
            FullLogFileCore selected = fullLog;
            if (selected == null) return;
            try
            {
                string target = folder ? Path.GetDirectoryName(selected.FilePath) : selected.FilePath;
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            }
            catch (Exception ex) { FgsMessageBox.Show(this, ex.Message, UiText("日志", "Log"), MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        private void ScrollLogToEnd()
        {
            if(log==null||log.IsDisposed||log.Disposing||!log.IsHandleCreated||log.Items.Count==0||
                WindowState==FormWindowState.Minimized||!log.Visible)return;
            log.Items[log.Items.Count-1].EnsureVisible();
        }

        private static string FormatTaskElapsed(TimeSpan elapsed)
        {
            long hours=elapsed.Ticks/TimeSpan.TicksPerHour;
            return hours.ToString("00",CultureInfo.InvariantCulture)+":"+
                elapsed.Minutes.ToString("00",CultureInfo.InvariantCulture)+":"+
                elapsed.Seconds.ToString("00",CultureInfo.InvariantCulture)+"."+
                elapsed.Milliseconds.ToString("000",CultureInfo.InvariantCulture);
        }

        private void OnBridgeExecutionCompleted(object sender, BridgeExecutionCompletedEventArgs e)
        {
            string fgb02Popup = System.Threading.Interlocked.Exchange(ref fgb02RuntimeFailure, null);
            TimeSpan queueElapsed;
            lock (queueClockSync) {
                queueClock.Stop(); queueElapsed = queueClock.Elapsed;
                queueClockStatus = e.Result.Cancelled ? UiText("已取消", "Cancelled") : e.Result.Exception != null || e.Result.ExitCode != 0 ? UiText("失败", "Failed") : e.Result.HasMediaWarning ? UiText("完成（有警告）", "Completed with warning") : UiText("完成", "Completed");
            }
            QueueCompletionHistory history = queueHistory;
            string detailedRecord = history == null ? "" : history.Finish(queueElapsed, e.Result);
            string completion = (e.Result.Exception == null ? "" : "[runner] exception=" + e.Result.Exception.ToString() + Environment.NewLine) +
                "[runner] exit_code=" + e.Result.ExitCode.ToString(CultureInfo.InvariantCulture) + " cancelled=" + (e.Result.Cancelled ? "1" : "0") + Environment.NewLine +
                "[Task] " + UiText("末项耗时：", "Last item elapsed: ") + FormatTaskElapsed(e.LastItemElapsed??e.Result.TotalElapsed) + Environment.NewLine +
                "[Queue] " + UiText("全队列总耗时：", "Total queue elapsed: ") + FormatTaskElapsed(queueElapsed) + Environment.NewLine +
                "============================================================" + Environment.NewLine;
            WriteTaskLog(completion);
            if (IsDisposed || Disposing || !IsHandleCreated) return;
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (IsDisposed || Disposing) return;
                    ClearPendingRunProgress();
                    if(encodingMonitor!=null)encodingMonitor.Finish(e.Result.Cancelled ? UiText("已取消", "Cancelled") : e.Result.Exception != null || e.Result.ExitCode != 0 ? UiText("失败", "Failed") : e.Result.HasMediaWarning ? UiText("完成（有警告）", "Completed with warning") : UiText("完成", "Completed"));
                    FlushRunUiUpdates();
                    SetTaskbarProgress(0,0);
                    if (progressRun != null)
                    {
                        progressRun.MarqueeAnimationSpeed = 0;
                        progressRun.Style = ProgressBarStyle.Blocks;
                        progressRun.Value = (!e.Result.Cancelled && e.Result.Exception == null && e.Result.ExitCode == 0) ? progressRun.Maximum : 0;
                    }

                    if (lblRunStage != null) lblRunStage.ForeColor = SystemColors.ControlText;
                    if (e.Result.Cancelled)
                    {
                        if (lblRunStage != null) lblRunStage.Text = UiText("任务已取消", "Task cancelled");
                    }
                    else if (e.Result.Exception != null)
                    {
                        if (lblRunStage != null) lblRunStage.Text = UiText("执行异常", "Execution error");
                    }
                    else if (e.Result.ExitCode == 0)
                    {
                        if (lblRunStage != null) lblRunStage.Text = e.Result.HasMediaWarning ? UiText("完成（源码流损伤警告）", "Completed with bitstream damage warning") : UiText("处理完成", "Completed");
                    }
                    else
                    {
                        if (lblRunStage != null) lblRunStage.Text = UiText("处理失败", "Failed") + " (exit " + e.Result.ExitCode.ToString(CultureInfo.InvariantCulture) + ")";
                    }

                    if (!e.Result.Cancelled && (e.Result.Exception != null || e.Result.ExitCode != 0) &&
                        !string.IsNullOrEmpty(fgb02Popup))
                        FgsMessageBox.Show(this, fgb02Popup,
                            UiText("插帧＋胶片边框处理失败", "Interpolation + film border failed"),
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    if (hardwareRefreshQueued) BeginHardwareDetection();
                    StartQueuedRefresh();
                    if (history != null && history.Enabled && !e.Result.Cancelled && detailedRecord.Length > 0) ShowQueueCompletionRecord(detailedRecord);
                    if (log != null)
                    {
                        RemoveTimelineProgress();
                        Color color=e.Result.Cancelled?TimelineWarning:e.Result.Exception!=null||e.Result.ExitCode!=0?TimelineError:e.Result.HasMediaWarning?TimelineWarning:TimelineSuccess;
                        AddTimelineRow(queueClockStatus+" · "+UiText("总耗时 ","Total elapsed ")+FormatTaskElapsed(queueElapsed),color);
                    }
                });
            }
            catch (InvalidOperationException) { }
        }

        private IDictionary<string,string> CaptureCpuHdrRouteState()
        {
            var snapshot=new BridgeEnvironmentSnapshot {
                Mode=CpuCodec(), GrainEnabled=IsGrainEnabled(), GrainMode=CurrentGrainMode(),
                HdrPolicy=config.Get("HDR_POLICY"), SvpHdrBackend=config.Get("SVP_HDR_BACKEND"), ColorEnabled=colorCorrectionEnabled,
                LutEnabled=IsLutEffectEnabled(), LutPath=selectedLutPath, LutStrength=GetLutStrength(),
                SvpInterpolate=chkInterpolation!=null&&chkInterpolation.Checked,
                NvencDirectory=config.Get("NVENC_DIR"),NvencAiMode=config.Get("NVENC_AI_MODE"),
                InterpolationEngine=NvencInterpolationCore.Engine(NvencInterpolationCore.StoredIndex(cmbInterpolationMode==null?0:cmbInterpolationMode.SelectedIndex))
            };
            return BridgeEnvironmentCore.Build(snapshot);
        }

        private void SetHdrRouteColor(bool passthrough, bool toSdr, bool blocked)
        {
            lblHdrRoute.ForeColor=blocked?Color.FromArgb(189,42,42):toSdr?Color.FromArgb(191,99,18):
                passthrough?Color.FromArgb(42,137,82):ColorMuted;
        }

        private IDictionary<string,string> CaptureNativeHdrRouteState()
        {
            if (NewCpuSelected())
            {
                var cpu = CaptureCpuHdrRouteState();
                cpu["FG_DEINTERLACE"] = cmbDeint==null||cmbDeint.SelectedIndex==0?"AUTO":"OFF";
                return cpu;
            }

            int codec = cmbCodec==null?0:cmbCodec.SelectedIndex;
            int interpolation = NvencInterpolationCore.StoredIndex(cmbInterpolationMode==null?0:cmbInterpolationMode.SelectedIndex);
            bool fgsim = IsGrainEnabled() && ((codec==1 && IsNvencFgsim()) ||
                (codec==0 && cmbGrainMode!=null && cmbGrainMode.SelectedIndex==4));
            return new Dictionary<string,string> {
                {"FG_MODE",codec==0?"AV1":codec==1?"HEVC":codec==3?"H264":"X264"},
                {"FG_HDR_POLICY",config.Get("HDR_POLICY").ToUpperInvariant()},
                {"FG_SVP_HDR_BACKEND",config.Get("SVP_HDR_BACKEND")},
                {"FG_SVP_INTERPOLATE",chkInterpolation!=null&&chkInterpolation.Checked?"1":"0"},
                {"FG_INTERPOLATION_ENGINE",NvencInterpolationCore.Engine(interpolation)},
                {MvuBackendCore.StateKey,config.Get(MvuBackendCore.ConfigKey)},
                {"FG_DEINTERLACE",cmbDeint==null||cmbDeint.SelectedIndex==0?"AUTO":"OFF"},
                {"FG_GRAIN_ENGINE",fgsim?"FGSIM":""},
                {"FG_LUT_PATH",IsLutEffectEnabled()?selectedLutPath:""}
            };
        }

        private bool TryGetHdrColorPreview(MediaProbeInfo info,out bool preserve,out string error)
        {
            preserve=false;error="";
            if (info==null || !info.IsHdr || (cmbCodec!=null && cmbCodec.SelectedIndex==4)) return true;
            var state = CaptureNativeHdrRouteState();
            // The editor can change or disable the LUT before applying its settings.
            state.Remove("FG_LUT_PATH");
            IDictionary<string,string> effective;
            string notice;
            if (!SharedInterpolationBypassCore.TryResolve(info,state,out effective,out notice,out error)) return false;
            state = effective ?? state;
            preserve=!(NewCpuSelected()||state["FG_MODE"]=="X264"
                ? SharedGrainCore.CpuHdrToSdr(info,state):HdrColorProcessingCore.NvencToSdr(info,state));
            return true;
        }

        private void UpdateHdrRouteStatus(MediaProbeInfo info)
        {
            if (lblHdrRoute == null) return;
            SetHdrRouteColor(false,false,false);
            bool single = listFiles == null || listFiles.SelectedItems.Count <= 1;
            bool trueHdr = single && TrueHdrCore.Eligible(info);
            if (btnHdrShortcut != null)
            {
                btnHdrShortcut.Visible = single && (info != null && info.IsHdr || trueHdr);
                btnHdrShortcut.Text = trueHdr ? UiText("视频增强", "Enhancement") : "...";
                ((TableLayoutPanel)btnHdrShortcut.Parent.Parent).ColumnStyles[1].Width = trueHdr ? 116 : 28;
                btnHdrShortcut.AccessibleName = trueHdr ? UiText("视频增强", "Video enhancement") : UiText("打开高级设置：", "Open advanced settings: ") + "HDR";
                UpdateTrueHdrShortcutAvailability(trueHdr);
            }
            if(info!=null&&info.IsHdr&&NewCpuSelected()&&(listFiles==null||listFiles.SelectedItems.Count<=1)) {
                // Route display needs processing choices only: no bitrate/file/catalog readiness validation.
                string error="";var state=CaptureNativeHdrRouteState();
                IDictionary<string,string> effective;string notice;
                if(!SharedInterpolationBypassCore.TryResolve(info,state,out effective,out notice,out error))
                {
                    lblHdrRoute.Text=UiText("HDR：处理条件错误", "HDR: processing error");
                    SetHdrRouteColor(false,false,true);
                    lutToolTip.SetToolTip(lblHdrRoute,error);
                    return;
                }
                if(effective!=null)state=effective;
                bool toSdr=SharedGrainCore.CpuHdrToSdr(info,state);
                bool allowed=toSdr||(SharedGrainCore.ValidateHdr(info,state,out error)&&SvtHdr10Core.CheckScope(info,state,SharedGrainCore.IsEnabled(state)&&SharedGrainCore.Engine(state)!="AV1_METADATA",state["FG_SVP_INTERPOLATE"]=="1",out error));
                string tone=config.Get("TONE_MAP_ALGO");if(string.IsNullOrWhiteSpace(tone))tone="hable";
                lblHdrRoute.Text=!allowed?UiText("HDR：处理条件错误", "HDR: processing error"):toSdr?LF("input.hdr_route_tosdr",tone):lang.T("input.hdr_route_passthrough");
                SetHdrRouteColor(allowed&&!toSdr,toSdr,!allowed);
                string detailCpu = !allowed ? error : toSdr
                    ? (notice.IndexOf("[HDR route]",StringComparison.Ordinal)>=0 ? notice : UiText("按明确的转SDR选择或当前SDR处理路线转换。","SDR selected or required by the chosen SDR processing."))
                    : UiText("SVT/x265保留HDR。色彩纠正和匹配源HDR的外部LUT使用高位深处理。","SVT/x265 keep HDR. Color correction and matching external HDR LUTs use high-depth processing.");
                lutToolTip.SetToolTip(lblHdrRoute,detailCpu);
                return;
            }

            string text;
            string detail;
            if (listFiles != null && listFiles.SelectedItems.Count > 1)
            {
                text = lang.T("input.hdr_route_multi");
                detail = text;
            }
            else if (info == null)
            {
                text = lang.T("input.hdr_route_pending");
                detail = text;
            }
            else if (!info.IsHdr)
            {
                text = lang.T("input.hdr_route_sdr");
                detail = text;
            }
            else
            {
                int codec = cmbCodec == null ? 0 : cmbCodec.SelectedIndex;
                bool noReencode = codec == 4;
                bool av1 = codec == 0;
                bool hevc = codec == 1;
                bool x264 = codec == 2 || codec == 3;
                bool fgsim = IsGrainEnabled() && ((hevc && IsNvencFgsim()) ||
                    (av1 && cmbGrainMode != null && cmbGrainMode.SelectedIndex == 4));
                
                bool color = StudioColorEnabled();
                bool lut = IsLutEffectEnabled() && !string.IsNullOrWhiteSpace(selectedLutPath);
                bool interpolate = chkInterpolation != null && chkInterpolation.Checked && !noReencode;
                int selectedEngine = NvencInterpolationCore.StoredIndex(cmbInterpolationMode==null?0:cmbInterpolationMode.SelectedIndex);
                bool fruc = interpolate && selectedEngine == 2;
                bool rife = interpolate && selectedEngine == 6;
                bool echoHdr = interpolate && EchoBackendCore.IsStoredIndex(selectedEngine);
                bool svpHdr = interpolate && (selectedEngine == 0||echoHdr);
                bool nvenc = interpolate && (selectedEngine == 3||selectedEngine == 4);
                string policy = config.Get("HDR_POLICY").ToUpperInvariant();
                if (policy != "PRESERVE" && policy != "SDR") policy = "AUTO";
                string routeNotice="";
                var selected=CaptureNativeHdrRouteState();
                if(!noReencode)
                {
                    selected["FG_HDR_POLICY"]=policy;
                    IDictionary<string,string> effective;string routeError;
                    if(!SharedInterpolationBypassCore.TryResolve(info,selected,out effective,out routeNotice,out routeError))
                    {
                        lblHdrRoute.Text=UiText("HDR：处理条件错误", "HDR: processing error");
                        SetHdrRouteColor(false,false,true);
                        lutToolTip.SetToolTip(lblHdrRoute,routeError);
                        return;
                    }
                    if(effective!=null)
                    {
                        selected=effective;
                        string value;
                        if(effective.TryGetValue("FG_HDR_POLICY",out value))policy=value.ToUpperInvariant();
                        if(effective.TryGetValue("FG_SVP_INTERPOLATE",out value) && value=="0")
                        {interpolate=false;fruc=false;svpHdr=false;nvenc=false;echoHdr=false;}
                    }
                }
                string tone = config.Get("TONE_MAP_ALGO").ToLowerInvariant();
                tone = HdrToneSettings.Normalize(tone);
                string toneLabel = HdrToneSettings.DisplayName(tone);
                bool preserve = false;
                bool toSdr = false;
                bool unsupported = false;

                if (noReencode)
                {
                    preserve = true;
                    detail = UiText("AV1 不重编码只更换颗粒元数据，不执行色调映射。", "AV1 no-reencode only changes grain metadata; tone mapping is not run.");
                }
                else if (policy == "PRESERVE" && x264 && (color || lut))
                {
                    unsupported = true;
                    detail = UiText("HDR 保留与当前 SDR 调色/LUT 不兼容；请关闭这些处理或选择 AUTO/转 SDR。", "HDR Preserve conflicts with SDR color/LUT processing; disable them or choose AUTO/SDR.");
                }
                else if (policy == "SDR")
                {
                    toSdr = true;
                    detail = LF("input.hdr_route_detail_sdr", toneLabel);
                }
                else if (policy == "PRESERVE")
                {
                    bool av1FgsimPreserveReady = av1;
                    if(svpHdr && !SharedInterpolationBypassCore.SupportsHighDepthSvpHdr(info))
                    {
                        unsupported=true;
                        detail=(echoHdr?EchoBackendCore.Backend(NvencInterpolationCore.Engine(selectedEngine)):"OpenSVPFlow")+" "+UiText("HDR 需要逐行 10/12-bit BT.2020 PQ 或 HLG 4:2:0 素材；12-bit 需明确 PC/TV 范围。",
                            "HDR requires progressive 10/12-bit BT.2020 PQ or HLG in 4:2:0; 12-bit requires known PC/TV range.");
                    }
                    else if (x264)
                    {
                        unsupported = true;
                        detail = x264
                            ? (codec==3?UiText("H.264 NVENC 本线输出8bit，不能保留HDR10；请选择AUTO或转SDR。","This H.264 NVENC path outputs 8-bit and cannot preserve HDR10; select AUTO or SDR."):(NewCpuSelected()?"当前 CPU 路线按实际 HDR 策略处理；SVT/x265 默认保留，x264 尚未开放。":lang.T("input.hdr_route_detail_x264")))
: lang.T("input.hdr_route_detail_fruc");
                    }
                    else if (fgsim && !hevc && !av1FgsimPreserveReady)
                    {
                        toSdr = true;
                        detail = lang.T("input.hdr_route_detail_fgsim_auto");
                    }
                    else
                    {
                        preserve = true;
                        detail = av1 && fgsim
                            ? UiText("AV1 Native 使用 10-bit FGSIM 亮度颗粒路径，保留 HDR 信号。", "AV1 Native uses the 10-bit FGSIM luma-grain path and preserves the HDR signal.")
                            : (hevc && fgsim
                                ? UiText("HEVC Native 将使用 10-bit FGSIM 亮度颗粒路径，保留 HDR 信号。", "HEVC Native will use the 10-bit FGSIM luma-grain path and preserve the HDR signal.")
                                : lang.T("input.hdr_route_detail_preserve"));

                    }
                }
                else
                {
                    bool autoToSdr = x264 || HdrColorProcessingCore.NvencToSdr(info,selected);
                    if (autoToSdr)
                    {
                        toSdr = true;
                        detail = LF("input.hdr_route_detail_auto_sdr", toneLabel);
                    }
                    else
                    {
                        preserve = true;
                        detail = lang.T("input.hdr_route_detail_auto_preserve");

                    }
                }

                if (preserve && svpHdr && SharedInterpolationBypassCore.SupportsHighDepthSvpHdr(info))
                {
                    string backend = config.Get("SVP_HDR_BACKEND")=="CPU10" ? "CPU10" : "GPU16";
                    string signal = info.ColorTransfer=="arib-std-b67" ? "HLG" : "PQ";
                    detail += (echoHdr?" "+EchoBackendCore.Backend(NvencInterpolationCore.Engine(selectedEngine))+" · D3D11":" OpenSVPFlow · "+backend) + " · " + signal + " · " + (info.PixelFormat=="yuv420p12le"?UiText("12-bit 输入 → 10-bit 输出。","12-bit input -> 10-bit output."):UiText("10-bit 输出。","10-bit output."));
                }
                if (preserve && (av1 || hevc) && (lut || color))
                    detail += " " + UiText("调色/LUT使用高位深HDR路线；外部LUT的输入和输出应匹配源HDR色域与传递函数。", "Color/LUT use the high-depth HDR route; external LUT input and output must match the source HDR color domain.");
                if(preserve && fruc)
                    detail += " " + UiText("FRUC 使用 P010 10-bit 路线；执行前验证当前工具及设备的高位深能力，不降为 8bit。", "FRUC uses the P010 10-bit path; tool/device precision is validated before execution, without 8-bit fallback.");
                if(rife && !unsupported)
                {
                    if(preserve)detail += " " + UiText("RIFE 保留 PQ/HLG 10-bit 信号；执行前验证源信号、静态 HDR 元数据、TensorRT 和实际 GPU 能力。", "RIFE preserves the 10-bit PQ/HLG signal; source signal, static HDR metadata, TensorRT and GPU capability are verified at execution.");
                    if(toSdr)detail += " " + UiText("RIFE 在现有色调映射之后插帧，需要 Special FFmpeg。", "RIFE interpolates after the existing tone map and requires Special FFmpeg.");
                    if(info.IsInterlaced)detail += " " + UiText("先反交错，目标帧率须高于场率。", "Deinterlace first; target FPS must exceed the field rate.");
                    if(info.IsInterlaced||lut||color)detail += " " + UiText("GPU 滤镜桥接需要 Special FFmpeg。", "The GPU filter bridge requires Special FFmpeg.");
                }
                text = unsupported ? UiText("HDR：处理条件错误", "HDR: processing error") :
                    (toSdr ? LF("input.hdr_route_tosdr", toneLabel) : lang.T("input.hdr_route_passthrough"));
                bool hasPreserveBypass = routeNotice.IndexOf(" 已绕过：隔行输入",StringComparison.Ordinal)>=0;
                if (!noReencode && hasPreserveBypass)
                {
                    text += " " + lang.T("input.hdr_route_bypass_short");
                    detail += " " + routeNotice;
                }
                else if(!noReencode && routeNotice.IndexOf("[HDR route]",StringComparison.Ordinal)>=0)
                    detail += " " + routeNotice;
                SetHdrRouteColor(!unsupported&&!toSdr,toSdr,unsupported);
            }
            lblHdrRoute.Text = text;
            lutToolTip.SetToolTip(lblHdrRoute, detail ?? text);
        }

        private void UpdateMediaDrivenUi(MediaProbeInfo info)
        {
            UpdateHdrRouteStatus(info);
            if (cmbFps == null || cmbDeint == null || cmbDeintMethod == null) return;
            if (cmbCodec != null && cmbCodec.SelectedIndex == 4)
            {
                cmbFps.Enabled = false;
                cmbDeint.Enabled = false;
                cmbDeintMethod.Enabled = false;
                if (cmbInterpolationMode != null) cmbInterpolationMode.Enabled = false;
                if (cmbInterpolationFps != null) cmbInterpolationFps.Enabled = false;
                return;
            }
            bool interpolating = chkInterpolation != null && chkInterpolation.Checked;
            if (cmbInterpolationFps != null) cmbInterpolationFps.Enabled = interpolating && !MvuRestoreOnly();

            if (interpolating)
            {
                if (cmbInterpolationMode != null) cmbInterpolationMode.Enabled = true;
                if (cmbDeint.SelectedIndex != 0) cmbDeint.SelectedIndex = 0;
                cmbDeint.Enabled = false;
                cmbDeintMethod.Enabled = true;
                if (cmbFps.Items.Count > 0)
                {
                    InterpolationFrameRate targetRate; string rateError;
                    string requestedRate = cmbInterpolationFps == null ? config.Get("INTERPOLATION_TARGET_FPS") : cmbInterpolationFps.Text;
                    if(cmbDeintMethod.SelectedIndex>=3)
                    {
                        cmbFps.Items[0]="QTGMC · "+GetRecommendedOutputFps(info).ToString("0.###",CultureInfo.InvariantCulture)+" fps";
                        if(cmbInterpolationFps!=null)cmbInterpolationFps.Enabled=false;
                    }
                    else if (HasNativeInterpolationBypass(info))
                    {
                        string bypassEngine = NvencInterpolationCore.Label(NvencInterpolationCore.Engine(NvencInterpolationCore.StoredIndex(cmbInterpolationMode==null?0:cmbInterpolationMode.SelectedIndex)));
                        cmbFps.Items[0] = bypassEngine + UiText(" 已绕过 · ", " bypassed · ") + GetRecommendedOutputFps(info).ToString("0.###",CultureInfo.InvariantCulture) + " fps";
                        if (cmbInterpolationFps != null) cmbInterpolationFps.Enabled = false;
                    }
                    else if (NvencInterpolationCore.StoredIndex(cmbInterpolationMode==null?0:cmbInterpolationMode.SelectedIndex)==8
                        ? MvuBackendCore.TryTargetRate(info,requestedRate,config.Get(MvuBackendCore.ConfigKey),out targetRate,out rateError)
                        : NvencInterpolationCore.StoredIndex(cmbInterpolationMode==null?0:cmbInterpolationMode.SelectedIndex)==6
                        ? RifeHevcCore.TryTargetRate(info,requestedRate,out targetRate,out rateError)
                        : EchoBackendCore.IsStoredIndex(NvencInterpolationCore.StoredIndex(cmbInterpolationMode==null?0:cmbInterpolationMode.SelectedIndex))
                        ? EchoBackendCore.TryTargetRate(info,requestedRate,out targetRate,out rateError)
                        : InterpolationFrameRateCore.TryParse(requestedRate,info==null?"":info.AvgFrameRate,out targetRate,out rateError))
                    {
                        string engineLabel = NvencInterpolationCore.Label(NvencInterpolationCore.Engine(NvencInterpolationCore.StoredIndex(cmbInterpolationMode==null?0:cmbInterpolationMode.SelectedIndex)));
                        cmbFps.Items[0] = engineLabel + " · " + targetRate.Fps.ToString("0.###", CultureInfo.InvariantCulture) + " fps";
                    }
                    else cmbFps.Items[0] = UiText("插帧目标帧率无效", "Invalid interpolation target FPS") +
                        (NvencInterpolationCore.StoredIndex(cmbInterpolationMode==null?0:cmbInterpolationMode.SelectedIndex)==6 && info!=null && info.IsInterlaced
                            ? " · > "+(BitrateRecommendationCore.ParseMediaFps(info)*2).ToString("0.###",CultureInfo.InvariantCulture)+" fps":"");
                    cmbFps.SelectedIndex = FrameRateChoiceCore.DisplayIndex(ordinaryFpsIndex,true);
                    cmbFps.Enabled = false;
                }
                return;
            }

            if (cmbInterpolationMode != null) cmbInterpolationMode.Enabled = true;
            if (cmbInterpolationFps != null) cmbInterpolationFps.Enabled = false;
            cmbDeint.Enabled = true;
            bool autoDeint = cmbDeint.SelectedIndex == 0;
            cmbDeintMethod.Enabled = autoDeint;

            if (cmbFps.Items.Count > 0)
            {
                if (autoDeint && info != null && (info.IsInterlaced||cmbDeintMethod.SelectedIndex>=3))
                {
                    string src = MediaSummaryCore.FormatMediaFps(info.AvgFrameRate);
                    string dst = cmbDeintMethod.SelectedIndex>=5?src:MediaSummaryCore.DoubleFpsDisplay(info.AvgFrameRate);
                    cmbFps.Items[0] = !string.IsNullOrEmpty(dst) && src != "—" ? LF("fps.auto_detected", src, dst) : lang.T("fps.auto_interlaced");
                    cmbFps.SelectedIndex = FrameRateChoiceCore.DisplayIndex(ordinaryFpsIndex,true);
                    cmbFps.Enabled = false;
                }
                else
                {
                    cmbFps.Items[0] = lang.T("fps.auto_film");
                    cmbFps.SelectedIndex = FrameRateChoiceCore.DisplayIndex(ordinaryFpsIndex,false);
                    cmbFps.Enabled = true;
                }
            }
        }

        private static string QuoteProcessArg(string value)
        {
            return "\"" + (value ?? "").Replace("\"", "\\\"") + "\"";
        }

        private static string FirstLine(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            string[] lines = value.Trim().Split(new string[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries);
            return lines.Length > 0 ? lines[0].Trim() : "";
        }

        private void UpdateStatusCount()
        {
            if (lblStatus == null || listFiles == null) return;
            if (listFiles.Items.Count == 0) lblStatus.Text = lang.T("log.ready");
            else lblStatus.Text = lang.T("status.ready_count").Replace("{0}", listFiles.Items.Count.ToString(CultureInfo.InvariantCulture));
        }

        private static string FormatSize(long bytes)
        {
            double value = bytes;
            string[] units = new string[] { "B", "KB", "MB", "GB", "TB" };
            int u = 0;
            while (value >= 1024.0 && u < units.Length - 1) { value /= 1024.0; u++; }
            return value.ToString(u == 0 ? "0" : "0.##", CultureInfo.InvariantCulture) + " " + units[u];
        }

        private static string FormatWorkspaceBytes(double bytes)
        {
            const double mb = 1024.0 * 1024.0;
            if (bytes >= 1024.0 * mb * 1024.0) return (bytes / (1024.0 * mb * 1024.0)).ToString("N2", CultureInfo.CurrentCulture) + " TB";
            if (bytes >= 1024.0 * mb) return (bytes / (1024.0 * mb)).ToString("N2", CultureInfo.CurrentCulture) + " GB";
            return (bytes / mb).ToString("N0", CultureInfo.CurrentCulture) + " MB";
        }


        private string LF(string key, params object[] args)
        {
            try { return string.Format(CultureInfo.CurrentCulture, lang.T(key), args); }
            catch { return lang.T(key); }
        }

        private string LutRoot
        {
            get { return config.Get("LUT_ROOT"); }
        }

        private string LutPreviewRoot
        {
            get { return Path.Combine(LutRoot, "_LUT_PREVIEWS"); }
        }

        private static string QuoteProcessArgument(string value)
        {
            return "\"" + (value ?? "").Replace("\"", "\\\"") + "\"";
        }

        private static string PsLiteral(string value)
        {
            return "'" + (value ?? "").Replace("'", "''") + "'";
        }

        private static bool JsonBool(IDictionary<string, object> row, string key, bool fallback)
        {
            object value;
            if (!row.TryGetValue(key, out value) || value == null) return fallback;
            if (value is bool) return (bool)value;
            bool parsed;
            return bool.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out parsed) ? parsed : fallback;
        }

        private static double JsonDouble(IDictionary<string, object> row, string key, double fallback)
        {
            object value;
            if (!row.TryGetValue(key, out value) || value == null) return fallback;
            try { return Convert.ToDouble(value, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        private static int JsonInt(IDictionary<string, object> row, string key, int fallback)
        {
            object value;
            if (!row.TryGetValue(key, out value) || value == null) return fallback;
            try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        private string GetLutDisplayName(string path)
        {
            return LutCatalogCore.GetLutDisplayName(path, LutRoot, lang.T("lut.none"));
        }

        private string CatalogPendingText(string error, bool pending = true)
        {
            if (!string.IsNullOrEmpty(error)) return UiText("加载失败，请刷新重试", "Load failed; refresh to retry");
            return pending ? UiText("正在加载…", "Loading...") : UiText("展开或刷新时加载", "Open or refresh to load");
        }

        private void SetLutListPlaceholder(bool loading)
        {
            if (cmbRecentLut == null || cmbFavoriteLut == null) return;
            string text = loading ? CatalogPendingText(null) : (!string.IsNullOrEmpty(lutCatalog.Error)
                ? UiText("加载失败，展开可重试", "Load failed; open to retry") : UiText("展开时加载", "Open to load"));
            loadingLutLists = true;
            try {
                foreach (ComboBox combo in new ComboBox[] { cmbRecentLut, cmbFavoriteLut }) {
                    LutChoice existing = combo.Items.Count == 1 ? combo.Items[0] as LutChoice : null;
                    if (existing != null && existing.Display == text && existing.PathValue.Length == 0) continue;
                    combo.BeginUpdate();
                    try { combo.Items.Clear(); combo.Items.Add(new LutChoice(text, "")); combo.SelectedIndex = 0; combo.Enabled = true; }
                    finally { combo.EndUpdate(); }
                }
            } finally { loadingLutLists = false; }
        }

        private void ApplyLutRecords(LutRecordPair value)
        {
            loadingLutLists = true;
            try {
                PopulateLutCombo(cmbRecentLut, value.Recent, lang.T("lut.recent_select"), lang.T("lut.recent_empty"), "Recent");
                PopulateLutCombo(cmbFavoriteLut, value.Favorite, lang.T("lut.favorite_select"), lang.T("lut.favorite_empty"), "Favorite");
            } finally { loadingLutLists = false; }
        }

        private void RefreshLutLists()
        {
            // Called after gallery/color operations: invalidate; next actual use reads once.
            lutCatalog.Invalidate();
            SetLutListPlaceholder(false);
        }

        private bool LutComboMatches(ComboBox combo, List<LutChoice> entries, string selectText, string emptyText)
        {
            if (combo.Items.Count != Math.Max(1, entries.Count + (entries.Count > 0 ? 1 : 0))) return false;
            LutChoice first = combo.Items[0] as LutChoice;
            if (first == null || first.PathValue.Length != 0 || first.Display != (entries.Count == 0 ? emptyText : selectText)) return false;
            int selected = 0;
            for (int i = 0; i < entries.Count; ++i) {
                LutChoice old = combo.Items[i + 1] as LutChoice;
                if (old == null || old.Display != entries[i].Display || old.PathValue != entries[i].PathValue) return false;
                if (string.Equals(selectedLutPath, entries[i].PathValue, StringComparison.OrdinalIgnoreCase)) selected = i + 1;
            }
            return combo.SelectedIndex == selected && combo.Enabled;
        }

        private void PopulateLutCombo(ComboBox combo, List<LutChoice> entries, string selectText, string emptyText, string source)
        {
            if (LutComboMatches(combo, entries, selectText, emptyText)) return;
            combo.BeginUpdate();
            try
            {
                combo.Items.Clear();
                if (entries.Count == 0)
                {
                    combo.Items.Add(new LutChoice(emptyText, ""));
                    combo.SelectedIndex = 0;
                    combo.Enabled = true;
                    return;
                }

                combo.Items.Add(new LutChoice(selectText, ""));
                int selectedIndex = 0;
                for (int i = 0; i < entries.Count; i++)
                {
                    combo.Items.Add(entries[i]);
                    if (string.Equals(selectedLutPath, entries[i].PathValue, StringComparison.OrdinalIgnoreCase))
                        selectedIndex = i + 1;
                }
                combo.SelectedIndex = selectedIndex;
                combo.Enabled = true;
            }
            finally { combo.EndUpdate(); }
        }

        private void SelectLutFromCombo(ComboBox combo, string source)
        {
            if (loadingLutLists || combo == null || combo.SelectedIndex <= 0) return;
            LutChoice choice = combo.SelectedItem as LutChoice;
            if (choice == null || string.IsNullOrEmpty(choice.PathValue)) return;
            selectedLutPath = choice.PathValue;
            selectedLutSource = source;
            chkLut.Checked = true;
            UpdateLutUi();
        }

        private bool StudioColorEnabled()
        { return colorCorrectionEnabled || ReadStudioGrade().IsActive; }

        private string classicFilmIdentity, classicFilmPath;
        private bool IsSelectedClassicFilm()
        {
            if (string.IsNullOrEmpty(selectedLutPath)) return false;
            if (selectedLutSource=="FilmLut") return true;
            if (classicFilmPath!=selectedLutPath)
            {
                classicFilmPath=selectedLutPath;
                classicFilmIdentity=null;
                try
                {
                    using (var reader=File.OpenText(classicFilmPath))
                        for (int i=0;i<12 && !reader.EndOfStream;i++)
                        {
                            string line=reader.ReadLine().TrimStart();
                            if (line.StartsWith("TITLE \"FGS Film LUT ",StringComparison.Ordinal))
                            {classicFilmIdentity=classicFilmPath;break;}
                            if (line.StartsWith("LUT_3D_SIZE",StringComparison.OrdinalIgnoreCase))break;
                        }
                }
                catch (IOException) {}
                catch (UnauthorizedAccessException) {}
            }
            return classicFilmIdentity==selectedLutPath;
        }

        private void ClearStudioEffects(bool clearColor,bool clearFilm,bool clearStyle)
        {
            try
            {
                if (clearColor || clearStyle)
                {
                    var grade = ReadStudioGrade();
                    if (clearStyle) grade.Style = null;
                    if (clearColor) Array.Clear(grade.Values,0,grade.Values.Length);
                    if (!clearColor) config.Save(new Dictionary<string,string> {{ColorGrade.ConfigKey,grade.Serialize()}});
                    else
                    {
                        config.Save(new Dictionary<string,string> {
                            {"COLOR_CORRECTION_ENABLED","false"},{ColorGrade.ConfigKey,grade.Serialize()},
                            {"COLOR_CONTRAST","1.00"},{"COLOR_BRIGHTNESS","0.00"},{"COLOR_SATURATION","1.00"},
                            {"COLOR_GAMMA","1.00"},{"COLOR_BLACK_WHITE","false"}
                        });
                        colorCorrectionEnabled=colorBlackWhite=false;
                        colorContrast=colorSaturation=colorGamma=1;
                        colorBrightness=0;
                    }
                }
                if (clearFilm && (clearColor || IsSelectedClassicFilm()))
                {
                    selectedLutPath="";
                    selectedLutSource="None";
                    activeFilmLutSettings=null;
                    chkLut.Checked=false;
                    if(lutCatalog.Ready)ApplyLutRecords(lutCatalog.Value);
                }
                UpdateLutUi();
                UpdateFileSettingsLabels();
            }
            catch(Exception ex){FgsMessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Error);}
        }

        // Recommendation is advisory. In particular, inspecting a LUT must never enable
        // grain or overwrite the saved/editor plate path.
        private void UpdateFilmStockRecommendation()
        {
            if(filmStockRecommendation==null||filmStockRecommendation.IsDisposed||restoringFileEditor)return;
            bool available=chkLut!=null&&chkLut.Checked&&!string.IsNullOrEmpty(selectedLutPath)&&File.Exists(selectedLutPath)&&
                cmbCodec!=null&&cmbCodec.SelectedIndex>=0&&cmbCodec.SelectedIndex!=4;
            if(!available){filmStockRecommendation.Visible=false;filmStockMatch=null;filmStockMatchKey=null;return;}
            if(!EnsureFilmStockCatalog())return;
            string profile=selectedLutSource=="FilmLut"&&activeFilmLutSettings!=null?activeFilmLutSettings.ProfileId:"";
            string key=selectedLutPath+"|"+profile;
            if(filmStockMatchKey!=key)
            {
                filmStockMatchKey=key;
                filmStockMatch=filmStockCatalog.ResolveLut(selectedLutPath,profile);
            }
            filmStockRecommendation.Visible=filmStockMatch!=null;
            if(filmStockMatch==null)return;
            string root=config.Get("GRAIN_ROOT");
            bool current=string.Equals(plateCatalog.Key,root,StringComparison.OrdinalIgnoreCase);
            bool ready=current&&plateCatalog.Ready;
            bool pending=current&&(plateCatalog.Requested||plateCatalog.Running);
            if(startupCatalogReady&&!startupClosing&&!string.IsNullOrWhiteSpace(root)&&!ready&&!pending&&(!current||plateCatalog.Error==null))
            {
                plateCatalog.Request(root,false);
                ScheduleCatalogWork();
            }
            string prefix=filmStockMatch.Approximate?UiText("近似颗粒","Approx. grain"):UiText("推荐颗粒","Match grain");
            int count=ready?filmStockCatalog.Recommend(filmStockMatch,plateCatalog.Value).Count:0;
            filmStockRecommendation.Text=prefix+(ready?" ("+count.ToString(CultureInfo.InvariantCulture)+")":"");
            lutToolTip.SetToolTip(filmStockRecommendation,filmStockMatch.Stock.name+" · "+
                (ready?UiText("点击选择匹配颗粒或刷新目录。","Choose a matching plate or refresh the folder."):
                UiText("点击刷新／查看颗粒目录。","Click to refresh/check the grain folder.")));
        }

        private bool EnsureFilmStockCatalog()
        {
            if(!filmStockCatalogLoaded)
            {
                filmStockCatalogLoaded=true;
                try {filmStockCatalog=FilmStockCatalog.Read(Path.Combine(appRoot,"_LUT_Tools","FilmLut","film_stock_map.json"));}
                catch(Exception ex){if(log!=null)AppendLog("[FilmStock] "+ex.Message+Environment.NewLine);}
            }
            return filmStockCatalog!=null;
        }

        private void OpenFilmStockCatalogHelp()
        {
            if(!EnsureFilmStockCatalog())
            {
                FgsMessageBox.Show(this,UiText("未找到有效的 FGG 胶片目录，请检查 film_stock_map.json。","FGG catalog unavailable; check film_stock_map.json."));
                return;
            }
            using(var dialog=BuildFilmStockCatalogHelp())ModalWindowGroup.Show(dialog,this);
        }

        private Form BuildFilmStockCatalogHelp()
        {
            var dialog=new SettingsDialogForm(false) {Font=Font,AutoScaleMode=AutoScaleMode.Dpi,
                Text=UiText("FGG 胶片型号","FGG film stocks"),Size=new Size(660,700),MinimumSize=new Size(550,420),
                StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false};
            var grid=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(14)};
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var list=new ThemeListView {Name="FGG_STOCK_LIST",View=View.Details,FullRowSelect=true,MultiSelect=false,
                Dock=DockStyle.Fill,HeaderStyle=ColumnHeaderStyle.Nonclickable,HideSelection=false,Margin=new Padding(0,8,0,8)};
            list.Columns.Add(UiText("胶片型号","Film stock"),330);
            list.Columns.Add(UiText("类型","Type"),90);
            list.Columns.Add(UiText("引擎","Engine"),150);
            int bw=0,color=0;
            foreach(var stock in filmStockCatalog.Stocks)
            {
                string type="?";
                switch(stock.film_type)
                {
                    case "bw_neg": type="BW / NEG";bw++;break;
                    case "color_neg": type="C / NEG";color++;break;
                    case "color_rev": type="C / REV";color++;break;
                }
                var item=new ListViewItem(stock.name);
                item.SubItems.Add(type);
                item.SubItems.Add(stock.classic?"Classic + Unified":"Unified");
                list.Items.Add(item);
            }
            var heading=new ThemeLabel {AutoSize=true,Margin=new Padding(0,0,0,2),
                Text=filmStockCatalog.Stocks.Count+UiText(" 种胶片"," film stocks")+"  ·  BW "+bw+"  ·  C "+color+
                (bw+color==filmStockCatalog.Stocks.Count?"":"  ·  ? "+(filmStockCatalog.Stocks.Count-bw-color))};
            string source=filmStockCatalog.Source??"";
            int at=source.LastIndexOf('@');
            string revision=at>=0&&source.Length>at+8?source.Substring(at+1,8):source;
            var footer=new TableLayoutPanel {AutoSize=true,Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var legend=new ThemeLabel {Name="FGG_STOCK_LEGEND",AutoSize=true,Anchor=AnchorStyles.Left,Margin=new Padding(0,0,0,2),
                Text=UiText("BW 黑白 · C 彩色 · NEG 负片 · REV 反转片","BW B&W · C Color · NEG Negative · REV Reversal")};
            var sourceLabel=new ThemeLabel {AutoSize=true,Anchor=AnchorStyles.Left,Margin=Padding.Empty,Text="FGG Fork @ "+revision};
            var close=new ThemeButton {Text=UiText("关闭","Close"),AutoSize=true,Anchor=AnchorStyles.Right,DialogResult=DialogResult.OK};
            footer.Controls.Add(sourceLabel,0,0);footer.Controls.Add(close,1,0);
            grid.Controls.Add(heading,0,0);grid.Controls.Add(list,0,1);grid.Controls.Add(legend,0,2);grid.Controls.Add(footer,0,3);
            dialog.Controls.Add(grid);dialog.AcceptButton=close;dialog.CancelButton=close;
            AttachOwnedTheme(dialog,this,list);
            list.Resize+=delegate {list.Columns[0].Width=Math.Max(160,list.ClientSize.Width-list.Columns[1].Width-list.Columns[2].Width-SystemInformation.VerticalScrollBarWidth-4);};
            return dialog;
        }

        private void OpenFilmStockRecommendation()
        {
            UpdateFilmStockRecommendation();
            if(filmStockMatch==null||filmStockCatalog==null||cmbCodec==null||cmbCodec.SelectedIndex==4)return;
            string root=config.Get("GRAIN_ROOT");
            if(!string.Equals(plateCatalog.Key,root,StringComparison.OrdinalIgnoreCase)||!plateCatalog.Ready)
            {
                if(!string.IsNullOrWhiteSpace(root)&&!plateCatalog.Running&&!plateCatalog.Requested)
                {plateCatalog.Request(root,true);ScheduleCatalogWork();}
                FgsMessageBox.Show(this,UiText("颗粒目录尚未就绪，扫描完成后可选择推荐颗粒。","Grain directory is not ready yet; choose a match after scanning."));
                return;
            }
            filmStockRecommendation.ContextMenuStrip.Show(filmStockRecommendation,new Point(0,filmStockRecommendation.Height));
        }

        private bool PopulateFilmStockRecommendationMenu(ContextMenuStrip menu)
        {
            UpdateFilmStockRecommendation();
            if(filmStockMatch==null||filmStockCatalog==null||cmbCodec==null||cmbCodec.SelectedIndex==4)return false;
            string root=config.Get("GRAIN_ROOT");
            if(!string.Equals(plateCatalog.Key,root,StringComparison.OrdinalIgnoreCase)||!plateCatalog.Ready)return false;
            // Previous click dispatch has finished before the next opening.
            // Dispose old items, never the drop-down during Closed/OnItemClicked.
            while(menu.Items.Count>0)
            {
                ToolStripItem old=menu.Items[0];
                menu.Items.RemoveAt(0);
                old.Dispose();
            }
            string matchKey=filmStockMatchKey;
            int version=plateCatalog.Version;
            var matches=filmStockCatalog.Recommend(filmStockMatch,plateCatalog.Value);
            if(matches.Count==0)menu.Items.Add(UiText("未发现匹配的 FGG 颗粒文件","No matching FGG grain plates")).Enabled=false;
            foreach(string path in matches)
            {
                string candidate=path;
                var item=new ToolStripMenuItem(GrainFileCatalogCore.RelativeDisplayPath(root,path));
                item.ToolTipText=path;
                item.Checked=string.Equals(path,selectedGrainPlatePath,StringComparison.OrdinalIgnoreCase);
                item.Click+=delegate {
                    UpdateFilmStockRecommendation();
                    if(filmStockMatchKey!=matchKey||plateCatalog.Version!=version||!plateCatalog.Ready||
                        cmbCodec.SelectedIndex==4||!File.Exists(candidate))return;
                    ApplyFilmStockPlate(candidate);
                };
                menu.Items.Add(item);
            }
            if(matches.Count>0)menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(UiText("刷新颗粒目录","Refresh grain directory"),null,delegate {
                plateCatalog.Request(root,true);ScheduleCatalogWork();UpdateFilmStockRecommendation();
            });
            return true;
        }

        private void ApplyFilmStockPlate(string candidate)
        {
            if(cmbCodec==null||cmbGrainMode==null||chkGrainEnabled==null||cmbCodec.SelectedIndex==4)return;
            // The explicit click uses the existing mode and enable handlers. Do not change strength.
            int mode=cmbCodec.SelectedIndex==0?5:SvtSelected()?SvtGrainOrderCore.DisplayIndex(1):SvtGrainOrderCore.PixelIndex(1);
            if(mode<0||mode>=cmbGrainMode.Items.Count)return;
            selectedGrainPlatePath=candidate;
            cmbGrainMode.SelectedIndex=mode;
            if(!chkGrainEnabled.Checked)chkGrainEnabled.Checked=true;
            BuildGrainContent();
            UpdateGrainEnableUi();
            UpdateHdrRouteStatus(GetSelectedMediaInfo());
        }

        private void UpdateLutUi()
        {
            if (lblSelectedLut == null || picLutPreview == null || chkLut == null) return;

            bool hasLut = !string.IsNullOrEmpty(selectedLutPath) && File.Exists(selectedLutPath);
            if (!hasLut && !string.IsNullOrEmpty(selectedLutPath) && !independentFiles)
            {
                selectedLutPath = "";
                selectedLutSource = "None";
            }

            if (hasLut)
            {
                lblSelectedLut.Text = LutStrengthCore.Caption(GetLutDisplayName(selectedLutPath));
                lblSelectedLut.ForeColor = SystemColors.ControlText;
                lutToolTip.SetToolTip(lblSelectedLut, selectedLutPath);
                SetLutPreview(selectedLutPath);
            }
            else
            {
                lblSelectedLut.Text = lang.T("lut.none");
                lblSelectedLut.ForeColor = ColorMuted;
                lutToolTip.SetToolTip(lblSelectedLut, "");
                SetLutPreview("");
            }

            UpdateLutCompoundHint(hasLut);
            UpdateColorCorrectionUi();
            bool enabled = chkLut.Checked;
            bool gpuLutSelected = config.Get(G04cLutCore.ConfigKey) == "GPU";
            lblLutMode.Text = gpuLutSelected ? "(GPU)" : "(CPU)";
            lblLutMode.ForeColor = gpuLutSelected ? Color.FromArgb(42,137,82) : Color.FromArgb(150,112,0);
            string lutModeTip=gpuLutSelected?
                UiText("右键：GPU 高速（适用路线）／CPU 精确。实际路线见编码日志。","Right-click: GPU fast (eligible routes) / CPU precise. See encoding log for effective route."):
                UiText("右键：CPU 精确／GPU 高速。","Right-click: CPU precise / GPU fast.");
            lutToolTip.SetToolTip(chkLut,lutModeTip);
            lutToolTip.SetToolTip(lblLutMode,lutModeTip);
            trackLutStrength.Enabled = enabled;
            lblLutStrength.Enabled = enabled;
            UpdateFilmStockRecommendation();
            UpdateHdrRouteStatus(GetSelectedMediaInfo());
        }

        private void UpdateLutCompoundHint(bool hasLut)
        {
            if(lblLutCompoundHint==null||lutCompoundHintRow==null)return;
            if(!hasLut){lutTypeSignature="";selectedLutIsCompound=false;selectedLutIsCanonical=null;}
            else try {
                var file=new FileInfo(selectedLutPath);
                string signature=file.FullName+"|"+file.Length+"|"+file.LastWriteTimeUtc.Ticks;
                if(signature!=lutTypeSignature) {
                    selectedLutIsCanonical=null;
                    selectedLutIsCompound=LutStrengthCore.IsCompoundFile(selectedLutPath);
                    lutTypeSignature=signature;
                }
            }catch {lutTypeSignature="";selectedLutIsCompound=false;selectedLutIsCanonical=null;}
            bool direct=false;
            if(hasLut&&!selectedLutIsCompound&&IsHandleCreated&&!restoringFileEditor&&
                IsLutEffectEnabled()&&cmbCodec!=null&&(cmbCodec.SelectedIndex==0||cmbCodec.SelectedIndex==1&&!IsGrainEnabled())&&hardwareCapsReady&&
                config.Get(G04cLutCore.ConfigKey)=="GPU"&&(listFiles==null||listFiles.SelectedItems.Count<=1))
            {
                try {
                    string error;
                    var state=BuildBridgeEnvironment(out error);
                    if(state!=null&&(cmbCodec.SelectedIndex==0?
                        NativeAv1Core.NormalizedLutEncodePictureEligible(appRoot,GetSelectedMediaInfo(),hardwareCaps,state):
                        G04cLutCore.StandaloneTransportEligible(GetSelectedMediaInfo(),hardwareCaps,state)||
                        G04cLutCore.HdrSdrAiTransportEligible(GetSelectedMediaInfo(),hardwareCaps,state))) {
                        if(!selectedLutIsCanonical.HasValue) {
                            string canonical;
                            selectedLutIsCanonical=G04cLutCore.TryCanonicalCube(selectedLutPath,100,out canonical);
                        }
                        direct=selectedLutIsCanonical==true;
                    }
                }catch(InvalidOperationException){}catch(ArgumentException){}catch(IOException){}catch(UnauthorizedAccessException){}
            }
            bool compound=hasLut&&selectedLutIsCompound;
            string hint=compound?UiText("1D＋3D 组合 LUT\r\n非100%强度仍采用原混合流程，可能影响性能。","Combined 1D + 3D LUT\r\nBelow 100%, the original blend remains and may affect performance."):
                UiText("GPU LUT · Vulkan → CUDA 直通","GPU LUT · Vulkan → CUDA direct");
            if(lblLutCompoundHint.Text!=hint){lblLutCompoundHint.Text=hint;lutToolTip.SetToolTip(lblLutCompoundHint,hint);}
            lblLutCompoundHint.Visible=compound||direct;
            float height=compound?40:direct?24:0;
            if(lutCompoundHintRow.Height!=height)lutCompoundHintRow.Height=height;
        }

        private void OpenLutStrengthPreview()
        {
            if(StudioColorEnabled() && (!IsLutEffectEnabled() ||
                (colorOnlyThumbnailVideo==GetPreviewVideoPath() && colorOnlyThumbnailSettings==ColorThumbnailSettings())))
            {OpenColorCorrection();return;}
            if(string.IsNullOrEmpty(selectedLutPath)||!File.Exists(selectedLutPath)){FgsMessageBox.Show(this,UiText("请先选择 LUT。","Select a LUT first."));return;}
            if(bridgeTaskCoordinator!=null&&bridgeTaskCoordinator.IsActive){FgsMessageBox.Show(this,UiText("请等待当前任务结束。","Wait for the active task to finish."));return;}
            string video=GetPreviewVideoPath();MediaProbeInfo media=null;
            if(!string.IsNullOrEmpty(video))mediaProbeCache.TryGetValue(video,out media);
            if(string.IsNullOrEmpty(video)||media==null){FgsMessageBox.Show(this,UiText("请选择一个已完成探测的视频。","Select one fully probed video."));return;}
            bool hdrPreview;string hdrError;
            if(!TryGetHdrColorPreview(media,out hdrPreview,out hdrError)){FgsMessageBox.Show(this,hdrError);return;}
            string previewError,canonical;
            var previewState=BuildBridgeEnvironment(out previewError);
            bool hdrNormalizedPreview=false,frucNormalizedPreview=false;
            if(previewState!=null&&!hdrPreview){
                CinematicFramePlan frame;ResizePlan resize;
                if(CinematicFrameCore.TryBuild(media,previewState,out frame,out previewError)&&
                    ResizeCore.TryBuild(media,previewState,frame,out resize,out previewError,false)){
                    if(media.IsHdr)hdrNormalizedPreview=G06cHdrCore.GpuLutPlateEligible(media,hardwareCaps,previewState,frame,resize,false);
                    string frucPlate;int pw,ph;
                    if(previewState.TryGetValue("FG_HEVC_GRAIN_PATH",out frucPlate)&&!string.IsNullOrEmpty(frucPlate)&&
                        G02cFrucPlateCore.HintProbeCurrent(hardwareCaps,previewState,Path.Combine(config.Get("FFMPEG_DIR"),"ffmpeg.exe"))&&hardwareCaps.FrucAvailable&&
                        SharedGrainCore.TryProbePlateDimensions(Path.Combine(config.Get("FFMPEG_DIR"),"ffprobe.exe"),frucPlate,out pw,out ph))
                        frucNormalizedPreview=G02cFrucPlateCore.GpuLutHintEligible(media,hardwareCaps,previewState,pw,ph,frame,resize);
                }
            }
            bool normalizedPreview=previewState!=null&&(hdrPreview?
                NativeAv1Core.NormalizedLutEncodePictureEligible(appRoot,media,hardwareCaps,previewState):
                (G04cLutCore.RouteEligible(media,hardwareCaps,previewState)||hdrNormalizedPreview||frucNormalizedPreview||
                NativeAv1Core.NormalizedLutPictureEligible(appRoot,media,hardwareCaps,previewState)))&&
                G04cLutCore.WantsGpu(previewState)&&G04cLutCore.TryCanonicalCube(selectedLutPath,100,out canonical);
            using(var window=new NativeLutStrengthPreviewForm(Path.Combine(config.Get("FFMPEG_DIR"),"ffmpeg.exe"),selectedLutPath,video,lang.Code,media,hdrPreview,config.Get("TONE_MAP_ALGO"),config.Get(HdrToneSettings.Key(config.Get("TONE_MAP_ALGO"))),normalizedPreview)) {
                AttachOwnedTheme(window,this,log);ModalWindowGroup.Show(window,this);
                if(window.SelectedStrength>0){
                    try{lutSessionReference.Set(window.SelectedReference);}
                    catch(Exception ex){FgsMessageBox.Show(this,UiText("无法保存临时参考图：","Could not save the temporary reference: ")+ex.Message);return;}
                    trackLutStrength.Value=window.SelectedStrength;chkLut.Checked=true;UpdateLutUi();
                }
            }
        }

        private int GetLutStrength(){return trackLutStrength==null?75:Math.Max(0,Math.Min(100,trackLutStrength.Value));}
        private bool IsLutEffectEnabled(){return chkLut!=null&&chkLut.Checked&&GetLutStrength()>0;}

        private string ColorThumbnailSettings()
        {
            return string.Join("|",config.Get(ColorGrade.ConfigKey),colorCorrectionEnabled.ToString(),
                colorContrast.ToString("R",CultureInfo.InvariantCulture),colorBrightness.ToString("R",CultureInfo.InvariantCulture),
                colorSaturation.ToString("R",CultureInfo.InvariantCulture),colorGamma.ToString("R",CultureInfo.InvariantCulture),
                colorBlackWhite.ToString(),IsLutEffectEnabled()?selectedLutPath:"",GetLutStrength().ToString(CultureInfo.InvariantCulture));
        }

        private void SetLutPreview(string lutPath)
        {
            if(lutThumbnail==null||picLutPreview==null)return;
            bool current=colorOnlyThumbnailVideo==GetPreviewVideoPath() &&
                colorOnlyThumbnailSettings==ColorThumbnailSettings();
            if(StudioColorEnabled() && (current || string.IsNullOrEmpty(lutPath) || !IsLutEffectEnabled()))
            {
                lutThumbnail.ShowColorThumbnail(current?colorOnlyThumbnail:null);
                lutToolTip.SetToolTip(picLutPreview,UiText("点击打开色彩纠正","Click to open color correction"));
                return;
            }
            if(string.IsNullOrEmpty(lutPath)){lutThumbnail.Queue("","","",100);lutToolTip.SetToolTip(picLutPreview,"");return;}
            string tools=Path.Combine(appRoot,"_LUT_Tools"),reference=Path.Combine(tools,"LUT_Reference_Current.jpg");
            if(!File.Exists(reference))reference=Path.Combine(tools,"LUT_Reference_Default.jpg");
            if(!string.IsNullOrEmpty(lutSessionReference.PathValue))reference=lutSessionReference.PathValue;
            int percent=GetLutStrength();
            lutThumbnail.Queue(Path.Combine(config.Get("FFMPEG_DIR"),"ffmpeg.exe"),lutPath,reference,percent);
            lutToolTip.SetToolTip(picLutPreview,UiText("点击从实际视频生成 LUT 四档对照","Click to compare four LUT strengths on a video frame")+"\n"+percent+"% · "+lutPath);
        }

        private void OpenLutGallery()
        {
            if(!Directory.Exists(LutRoot)) {FgsMessageBox.Show(this,LF("error.lut_root_missing",LutRoot));return;}
            btnLutGallery.Enabled=false;
            try {
                using(var gallery=new NativeLutGalleryForm(appRoot,Path.Combine(config.Get("FFMPEG_DIR"),"ffmpeg.exe"),LutRoot,LutPreviewRoot)) {
                    if(!gallery.ScanBeforeOpening(this,UiText("正在打开 LUT 图库","Opening LUT Gallery"),
                        UiText("[LUT] 正在扫描图库并检查 CUBE 兼容性。文件较多时可能需要一些时间。",
                            "[LUT] Scanning the gallery and checking CUBE compatibility. Large libraries may take a while.")))return;
                    gallery.PrepareTheme(this);
                    if(ModalWindowGroup.Show(gallery,this)==DialogResult.OK) {
                        if(gallery.DisabledLut){selectedLutPath="";selectedLutSource="None";chkLut.Checked=false;}
                        else {
                            selectedLutPath=gallery.SelectedLut;selectedLutSource="Gallery";
                            chkLut.Checked=true;
                        }
                    }
                }
            }catch(Exception ex){FgsMessageBox.Show(this,LF("error.lut_gallery_open_failed",ex.Message));}
            finally{btnLutGallery.Enabled=true;RefreshLutLists();UpdateLutUi();}
        }

        private ColorGrade ReadStudioGrade()
        {
            try { return ColorGrade.Parse(config.Get(ColorGrade.ConfigKey)); }
            catch (InvalidDataException) { return new ColorGrade(); }
        }

        private void UpdateColorCorrectionUi()
        {
            if (btnColorCorrection == null) return;
            var effects = new List<string>(3);
            var grade = ReadStudioGrade();
            if (colorCorrectionEnabled || grade.HasAdjustments) effects.Add("C");
            if (IsLutEffectEnabled() && IsSelectedClassicFilm()) effects.Add("L");
            if (grade.Style != null && grade.Style.IsActive) effects.Add("S");
            string suffix = effects.Count == 0 ? "" : " · " + string.Join("/",effects.ToArray());
            btnColorCorrection.Text=UiText("LUT 工坊","LUT Studio")+suffix;
            SetEffectButtonState(btnColorCorrection,effects.Count != 0);
        }

        private void SetEffectButtonState(Button button,bool enabled)
        {
            button.UseVisualStyleBackColor=!enabled;
            button.BackColor=enabled?Color.FromArgb(185,65,20):SystemColors.Control;
            button.ForeColor=enabled?Color.White:SystemColors.ControlText;
            button.FlatStyle=enabled?FlatStyle.Flat:FlatStyle.Standard;
            button.FlatAppearance.BorderColor=enabled?Color.FromArgb(135,40,10):SystemColors.ControlDark;
            if(uiTheme!=null)uiTheme.CorrectionState(button,enabled);
        }

        private string GetPreviewVideoPath()
        {
            if (listFiles.SelectedItems.Count == 1) return listFiles.SelectedItems[0].Tag as string ?? "";
            if (listFiles.Items.Count == 1) return listFiles.Items[0].Tag as string ?? "";
            return "";
        }

        private bool WorkshopTaskSelected()
        {
            return IsGrainEnabled()&&ParameterGrainSelected()&&(SvtSelected()?CurrentGrainMode()-3:CurrentGrainMode())==2&&WorkshopTaskTable.IsBound(selectedAv1GrainTable);
        }
        private MediaProbeInfo WorkshopApplyTarget(string input,out string reason)
        {
            reason="";
            try {
                if(string.IsNullOrEmpty(input)||(cmbCodec.SelectedIndex!=0&&cmbCodec.SelectedIndex!=4&&!SvtSelected()))
                    throw new InvalidOperationException(UiText("应用：请选择 AV1、AV1 不重编码或 SVT-AV1 任务。","Apply: select AV1, AV1 no-reencode or SVT-AV1."));
                MediaProbeInfo info;
                if(!mediaProbeCache.TryGetValue(input,out info)||info==null||!info.HasVideo)
                    throw new InvalidOperationException(UiText("请先完成目标视频探测。","Probe the target video first."));
                return info;
            }catch(Exception ex){reason=ex.Message;return null;}
        }
        private void ApplyWorkshopResource(string input,string resource,int percent)
        {
            string reason;var info=WorkshopApplyTarget(input,out reason);
            if(info==null||!string.Equals(input,GetPreviewVideoPath(),StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Workshop current task changed: "+reason);
            if(percent<1||percent>100)throw new ArgumentOutOfRangeException("percent");
            if(!File.Exists(resource)||!WorkshopTemporaryTables.IsReserved(resource))
                throw new InvalidDataException("Expected a temporary Workshop table.");
            bool enabledHere=!independentFiles;
            try{
                // An applied table belongs exclusively to the selected per-file editor.
                if(enabledHere)fileSettingsMode.Checked=true;
                if(!independentFiles||!string.Equals(editingFile,input,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Workshop requires the exact selected per-file editor.");
                var next=CaptureFileEditor();
                next.Fields["selectedAv1GrainTable"]=resource;
                next.Fields["av1GrainModeIndex"]=2;
                if(SvtSelected())next.Fields["pixelGrainModeIndex"]=5;
                next.Controls["chkGrainEnabled"]="1";
                next.Config["AV1_GRAIN_STRENGTH"]=percent.ToString(CultureInfo.InvariantCulture);
                CommitPresetEditor(next);
            }catch{
                if(enabledHere&&independentFiles)fileSettingsMode.Checked=false;
                throw;
            }
            WorkshopTemporaryTables.FinishCreation(resource);
        }

        private void PruneWorkshopTables()
        {
            if (preparingQueue || (bridgeTaskCoordinator != null && bridgeTaskCoordinator.IsActive)) return;
            var retained = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var editor in fileSettings.Values)
            {
                string table = (string)editor.Fields["selectedAv1GrainTable"];
                if (WorkshopTemporaryTables.IsTemporary(table)) retained.Add(table);
            }
            if (editingFile != null && WorkshopTemporaryTables.IsTemporary(selectedAv1GrainTable))
                retained.Add(selectedAv1GrainTable);
            WorkshopTemporaryTables.RemoveUnreferenced(retained);
        }

        private void ClearCompletedWorkshopTable(string input, string consumedTable)
        {
            FileEditorSettings editor;
            if (!fileSettings.TryGetValue(input, out editor)) return;
            string table = editor.Fields["selectedAv1GrainTable"] as string;
            if (!WorkshopTemporaryTables.IsTemporary(table) || !string.Equals(table, consumedTable, StringComparison.OrdinalIgnoreCase)) return;
            editor.Fields["selectedAv1GrainTable"] = "";
            if (string.Equals(input, editingFile, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(selectedAv1GrainTable, table, StringComparison.OrdinalIgnoreCase))
            {
                selectedAv1GrainTable = "";
                RefreshAv1GrainTableForMedia();
            }
        }

        private void ConfigureWorkshopInitialTable(NativeGrainWorkshopForm form)
        {
            if(ParameterGrainSelected()&&(SvtSelected()?CurrentGrainMode()-3:CurrentGrainMode())==2&&
                !string.IsNullOrEmpty(selectedAv1GrainTable)&&File.Exists(selectedAv1GrainTable)&&!WorkshopTaskTable.IsBound(selectedAv1GrainTable))
                form.ConfigureInitialTable(selectedAv1GrainTable,Av1GrainStrengthPercent);
        }
        private void OpenGrainWorkshop()
        {
            if(bridgeTaskCoordinator!=null&&bridgeTaskCoordinator.IsActive)
            {FgsMessageBox.Show(this,UiText("请等待编码任务结束。","Wait for the active encoding task to finish."));return;}
            try
            {
                string input=GetPreviewVideoPath(),reason;
                MediaProbeInfo applyTarget=WorkshopApplyTarget(input,out reason);
                using(var form=new NativeGrainWorkshopForm(appRoot,Path.Combine(config.Get("FFMPEG_DIR"),"ffmpeg.exe"),config.Get("GRAV1SYNTH"),input,lang.Code))
                {
                    double targetStart;
                    if(chkEncodePreview!=null&&chkEncodePreview.Checked&&txtPreviewStart!=null&&SharedEncodePreviewCore.TryParseStart(txtPreviewStart.Text,out targetStart))
                        form.SetCurrentTargetStart(checked((ulong)targetStart*Fgs.GrainWorkshop.GrainTable.TicksPerSecond));
                    form.ConfigureApply(applyTarget,reason);
                    ConfigureWorkshopInitialTable(form);
                    AttachOwnedTheme(form,this);
                    DialogResult result=ModalWindowGroup.Show(form,this);
                    try
                    {
                        if(result==DialogResult.OK&&!string.IsNullOrEmpty(form.AppliedTable))
                            ApplyWorkshopResource(input,form.AppliedTable,form.AppliedStrength);
                    }
                    finally
                    {
                        if (!string.IsNullOrEmpty(form.AppliedTable))
                            WorkshopTemporaryTables.AbandonCreation(form.AppliedTable);
                        if(form.SavedAny)RefreshGrainFileCaches();
                    }
                }
            }
            catch(Exception ex){FgsMessageBox.Show(this,ex.Message);}
        }

        private void OpenGrainPreview()
        {
            if(WorkshopTaskSelected()){FgsMessageBox.Show(this,UiText("工坊任务表的普通预览路线尚未验证，请使用颗粒工坊技术预览。","Workshop task table preview route is not verified; use the Workshop technical preview."));return;}
            if (!RequiredGrainCatalogReady()) {
                EnsureCurrentGrainCatalog(false);
                FgsMessageBox.Show(this, UiText("颗粒列表正在加载；完成后请重试。", "Loading the grain catalog; retry when ready."));
                return;
            }
            if (bridgeTaskCoordinator != null && bridgeTaskCoordinator.IsActive)
            { FgsMessageBox.Show(this, UiText("请等待当前任务结束后再生成颗粒预览。", "Wait for the current task to finish before rendering a grain preview.")); return; }
            string input = GetPreviewVideoPath();
            MediaProbeInfo info = null;
            if (!string.IsNullOrEmpty(input)) mediaProbeCache.TryGetValue(input, out info);
            if(!IsGrainEnabled()){FgsMessageBox.Show(this,UiText("请先启用颗粒。","Enable grain first."));return;}
            bool metadata = ParameterGrainSelected();
            if (string.IsNullOrEmpty(input) || info == null)
            { FgsMessageBox.Show(this, UiText("请选择一个已完成探测的视频。", "Select one fully probed video.")); return; }
            if (!metadata)
            {
                if (!IsGrainEnabled()) {FgsMessageBox.Show(this,UiText("请先启用颗粒。","Enable grain first."));return;}
                string error;var pixelState=BuildBridgeEnvironment(out error);
                if(pixelState==null){FgsMessageBox.Show(this,error);return;}
                using(var window=new NativeGrainPreviewForm(Path.Combine(config.Get("FFMPEG_DIR"),"ffmpeg.exe"),appRoot,input,pixelState,hardwareCaps,info,lang.Code))
                {ModalWindowGroup.Show(window,this);if(window.SelectedStrength>0 && trackFilmGrainStrength!=null) {
                    if(pixelState["FG_GRAIN_ENGINE"]=="FGSIM")trackFilmGrainStrength.Value=window.SelectedStrength-1;
                    else if(pixelState["FG_GRAIN_ENGINE"]=="NATIVE"||pixelState["FG_GRAIN_ENGINE"]=="PLATE")trackFilmGrainStrength.Value=window.SelectedStrength;
                    else trackFilmGrainStrength.Value=window.SelectedStrength/5;
                }}
                return;
            }
            if (!IsGrainEnabled())
            { FgsMessageBox.Show(this, UiText("请启用颗粒并选择 AV1 的预设、ISO 或颗粒表模式。", "Enable grain and select an AV1 preset, ISO or table mode.")); return; }
            var state = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            state["FG_AV1_FORMAT"] = (av1FormatIndex + 1).ToString(CultureInfo.InvariantCulture);
            state["FG_AV1_STOCK"] = (av1StockIndex + 1).ToString(CultureInfo.InvariantCulture);
            state["FG_AV1_ISO"] = av1IsoValue.ToString(CultureInfo.InvariantCulture);
            state["FG_AV1_CHROMA"] = av1ChromaEnabled ? "1" : "0";
            state["FG_AV1_GRAIN_TABLE"] = selectedAv1GrainTable;
            var args = new List<string>(); string tag, reason;
            string mode = new string[] { "PRESET", "ISO", "TABLE" }[SvtSelected()?CurrentGrainMode()-3:CurrentGrainMode()];
            if (!NativeAv1GrainReplaceCore.TryBuildGrainArgs(mode, state, args, out tag, out reason)) { FgsMessageBox.Show(this, reason); return; }
            using (var window = new NativeGrainPreviewForm(Path.Combine(config.Get("FFMPEG_DIR"), "ffmpeg.exe"), config.Get("GRAV1SYNTH"), input, args, info, lang.Code, SvtSelected()?null:hardwareCaps, PreprocessEnvironment()))
            {
                ModalWindowGroup.Show(window,this);
                if (window.SelectedStrength > 0 && av1StrengthControl != null) av1StrengthControl.Value = window.SelectedStrength;
            }
        }

        private void MigrateStartupFraming()
        {
            if (config.GetBool("CINEMATIC_STYLE_ENABLED") || config.Get(CinematicFrameCore.CropEnabledKey) != "" ||
                !CinematicFrameCore.HasLegacyCrop("LETTERBOX", config.Get(CinematicFrameCore.MarginsKey),
                    config.Get("CINEMATIC_CROP_PER_SIDE"), config.Get("CINEMATIC_CROP_HORIZONTAL"), config.Get("CINEMATIC_NO_CROP"))) return;
            try { config.SaveValue(CinematicFrameCore.CropEnabledKey,"true"); }
            catch (Exception ex) { System.Diagnostics.Trace.WriteLine(ex.Message); return; }
            restoringFileEditor=true;
            try { chkCinematic.Checked=false; }
            finally { restoringFileEditor=false; }
            RefreshPreprocessButton();
        }

        private void UpdateCinematicCropLabels()
        {
            if(cmbFrameMode==null)return;
            bool cinema = chkCinematic != null && chkCinematic.Checked;
            bool custom = config.GetBool(CinematicFrameCore.CropEnabledKey);
            cmbFrameMode.Enabled = !cinema && custom && (cmbCodec == null || cmbCodec.SelectedIndex != 4)
                && (bridgeTaskCoordinator == null || !bridgeTaskCoordinator.IsActive);
            if (cinema || !custom)
            {
                string description = cinema ? UiText("加黑边 · 2.39:1", "Letterbox · 2.39:1") : UiText("剪裁关闭", "Crop off");
                cmbFrameMode.Items[0] = cmbFrameMode.Items[1] = description;
                return;
            }
            int side=config.GetInt("CINEMATIC_CROP_PER_SIDE",0);
            int horizontal=config.GetInt("CINEMATIC_CROP_HORIZONTAL",0);
            int[] margins;
            bool afterResize=config.Get("RESIZE_MODE")!="OFF" && config.GetBool(ResizeCore.CropAfterKey);
            bool explicitMargins = CinematicFrameCore.TryParseMargins(config.Get(afterResize?ResizeCore.CropMarginsKey:CinematicFrameCore.MarginsKey), out margins);
            bool full = explicitMargins
                ? margins[0] == 0 && margins[1] == 0 && margins[2] == 0 && margins[3] == 0
                : config.Get("CINEMATIC_NO_CROP") == "1";
            if (full)
            {
                cmbFrameMode.Items[0] = UiText("加黑边 · 原始画幅", "Bars · Full frame");
                cmbFrameMode.Items[1] = UiText("裁剪 · 原始画幅", "Crop · Full frame");
                return;
            }
            if (explicitMargins)
            {
                string tag = UiText(" · 左", " · L") + margins[0] + UiText(" 上", " T") + margins[1]
                    + UiText(" 右", " R") + margins[2] + UiText(" 下", " B") + margins[3];
                cmbFrameMode.Items[0] = UiText("加黑边", "Bars") + tag;
                cmbFrameMode.Items[1] = UiText("裁剪", "Crop") + tag;
                return;
            }
            if(horizontal>0){cmbFrameMode.Items[0]=UiText("加黑边", "Bars")+" · V"+side+" H"+horizontal;cmbFrameMode.Items[1]=UiText("裁剪", "Crop")+" · V"+side+" H"+horizontal;return;}
            cmbFrameMode.Items[0]=side>0?UiText("加黑边 · 上下各 "+side+" px","Letterbox · "+side+" px per side"):lang.T("cinematic.letterbox");
            cmbFrameMode.Items[1]=side>0?UiText("裁剪 · 上下各 "+side+" px","Crop · "+side+" px per side"):lang.T("cinematic.crop");
        }

        private void OpenCinematicCrop()
        {
            string input=GetPreviewVideoPath();MediaProbeInfo media;
            if(string.IsNullOrEmpty(input)||!mediaProbeCache.TryGetValue(input,out media)) {FgsMessageBox.Show(this,UiText("请先选择并探测视频。","Select and probe a video first."));return;}
            if(media.Width<2||media.Height<2){FgsMessageBox.Show(this,UiText("视频尺寸无效。","Invalid video dimensions."));return;}
            if(bridgeTaskCoordinator!=null && bridgeTaskCoordinator.IsActive)return;
            var cinemaState=new Dictionary<string,string>();
            CinematicFrameCore.WriteState(cinemaState,true,false,0,"","0","0","0");
            using(var window=new NativeCinematicCropForm(Path.Combine(config.Get("FFMPEG_DIR"),"ffmpeg.exe"),input,media,
                cinemaState, string.Equals(lang.Code,"zh-CN",StringComparison.OrdinalIgnoreCase),true))
            {
                if(ModalWindowGroup.Show(window,this)!=DialogResult.OK || !window.Changed)return;
                try {config.Save(new Dictionary<string,string> {
                    {CinematicFrameCore.CropEnabledKey,"true"},
                    {CinematicFrameCore.CropModeKey,window.FrameMode==1?"CROP":"LETTERBOX"},
                    {CinematicCropGeometry.PresetKey,"0"},
                    {CinematicFrameCore.MarginsKey,window.CropMargins},
                    {ResizeCore.CropAfterKey,"false"},
                    {"CINEMATIC_CROP_PER_SIDE","0"},{"CINEMATIC_CROP_HORIZONTAL","0"},{"CINEMATIC_NO_CROP","0"}
                });}
                catch(Exception ex){FgsMessageBox.Show(this,ex.Message);return;}
                cmbFrameMode.SelectedIndex=window.FrameMode;
                chkCinematic.Checked=false;
            }
        }

        private void OpenColorCorrection()
        {
            string videoPath = GetPreviewVideoPath();
            if (string.IsNullOrEmpty(videoPath))
            {
                FgsMessageBox.Show(this, lang.T("color.select_video"), "Film Grain Studio", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            config.Load();
            string ffmpeg = Path.Combine(config.Get("FFMPEG_DIR"), "ffmpeg.exe");
            string ffprobe = Path.Combine(config.Get("FFMPEG_DIR"), "ffprobe.exe");
            string galleryRoot = appRoot;
            if (!File.Exists(ffmpeg) || !File.Exists(ffprobe))
            {
                FgsMessageBox.Show(this, "FFmpeg / FFprobe not found:\r\n" + config.Get("FFMPEG_DIR"), "Film Grain Studio", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            MediaProbeInfo previewMedia=GetSelectedMediaInfo();
            bool hdrPreview;string hdrError;
            if(!TryGetHdrColorPreview(previewMedia,out hdrPreview,out hdrError)){FgsMessageBox.Show(this,hdrError);return;}
            int lutStrength = GetLutStrength();
            btnColorCorrection.Enabled = false;
            if (log != null) AppendLog("[Preview] Opening native .NET color correction..." + Environment.NewLine);

            try
            {
                using (NativeColorCorrectionForm dlg = new NativeColorCorrectionForm(
                    videoPath,
                    ffmpeg,
                    ffprobe,
                    galleryRoot,
                    LutRoot,
                    LutPreviewRoot,
                    selectedLutPath,
                    selectedLutSource,
                    lutStrength,
                    colorCorrectionEnabled,
                    colorContrast,
                    colorBrightness,
                    colorSaturation,
                    colorGamma,
                    colorBlackWhite,
                    chkLut.Checked && !string.IsNullOrEmpty(selectedLutPath),
                    config.GetBool("COLOR_PREVIEW_LARGE_UI"),
                    lang.Code, previewMedia, hdrPreview, config.Get("TONE_MAP_ALGO"),
                    selectedLutSource=="FilmLut"?activeFilmLutSettings:null, config.Get(ColorGrade.ConfigKey), config.GetInt("COLOR_MATCH_STRENGTH",35),
                    config.Get(HdrToneSettings.Key(config.Get("TONE_MAP_ALGO")))))
                {
                    dlg.PrepareTheme(this);
                    if (ModalWindowGroup.Show(dlg,this) == DialogResult.OK && dlg.Result != null)
                    {
                        ColorCorrectionResult result = dlg.Result;
                        if(result.VideoReference!=null && result.VideoReference.Length>0)
                            lutSessionReference.Set(result.VideoReference);
                        colorCorrectionEnabled = result.Enabled;
                        colorContrast = result.Contrast;
                        colorBrightness = result.Brightness;
                        colorSaturation = result.Saturation;
                        colorGamma = result.Gamma;
                        colorBlackWhite = result.BlackWhite;
                        selectedLutPath = result.LutPath ?? "";
                        selectedLutSource = string.IsNullOrEmpty(selectedLutPath) ? "None" : (result.LutSource ?? "Gallery");
                        activeFilmLutSettings=result.FilmSettings==null?null:result.FilmSettings.Copy();
                        trackLutStrength.Value = Math.Max(0,Math.Min(100,result.LutStrength));
                        chkLut.Checked = result.UseLut && !string.IsNullOrEmpty(selectedLutPath);

                        Dictionary<string, string> updates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        updates["COLOR_CORRECTION_ENABLED"] = colorCorrectionEnabled ? "true" : "false";
                        updates["COLOR_CONTRAST"] = colorContrast.ToString("0.00", CultureInfo.InvariantCulture);
                        updates["COLOR_BRIGHTNESS"] = colorBrightness.ToString("0.00", CultureInfo.InvariantCulture);
                        updates["COLOR_SATURATION"] = colorSaturation.ToString("0.00", CultureInfo.InvariantCulture);
                        updates["COLOR_GAMMA"] = colorGamma.ToString("0.00", CultureInfo.InvariantCulture);
                        updates["COLOR_BLACK_WHITE"] = colorBlackWhite ? "true" : "false";
                        updates[ColorGrade.ConfigKey] = result.Grade;
                        updates["COLOR_MATCH_STRENGTH"] = dlg.MatchStrength.ToString(CultureInfo.InvariantCulture);
                        config.Save(updates);
                        if(result.ColorThumbnail!=null)
                        {
                            colorOnlyThumbnail=result.ColorThumbnail;
                            colorOnlyThumbnailVideo=videoPath;
                            colorOnlyThumbnailSettings=ColorThumbnailSettings();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                FgsMessageBox.Show(this, ex.Message, "Film Grain Studio", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                btnColorCorrection.Enabled = true;
                RefreshLutLists();
                UpdateLutUi();
                UpdateColorCorrectionUi();
                UpdateHdrRouteStatus(GetSelectedMediaInfo());
                if (log != null) AppendLog("[Preview] Native color correction closed." + Environment.NewLine);
            }
        }

        private void PreviewOnly(string message)
        {
            if (log != null) AppendLog("[Preview] " + message + Environment.NewLine);
            if (lblRunStage != null) lblRunStage.Text = ".NET Preview · no encoding";
            FgsMessageBox.Show(this, message, "Film Grain Studio .NET", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    // Optional diagnostics; no disk I/O on the UI thread until the window closes.
    internal static class StartupTiming
    {
        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static readonly object Sync = new object();
        private static readonly List<string> Rows = new List<string>();
        private static readonly string Output = Environment.GetEnvironmentVariable("FGS_STARTUP_TRACE");
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetUpdateRect(IntPtr window, IntPtr rect, bool erase);
        internal static void Mark(string name) { Mark(name, ""); }
        internal static void Mark(string name, string detail)
        {
            if (string.IsNullOrEmpty(Output)) return;
            lock (Sync) Rows.Add(Clock.Elapsed.TotalMilliseconds.ToString("F3", CultureInfo.InvariantCulture) + "," + name + "," + detail.Replace(',', ';').Replace('\r',' ').Replace('\n',' '));
        }
        internal static bool PaintPending(Control control)
        {
            if (!control.Visible) return false;
            if (control.IsHandleCreated && GetUpdateRect(control.Handle, IntPtr.Zero, false)) return true;
            foreach (Control child in control.Controls) if (PaintPending(child)) return true;
            return false;
        }
        internal static void Attach(Form form)
        {
            if (string.IsNullOrEmpty(Output)) return;
            bool complete = false;
            EventHandler idle = null;
            idle = delegate {
                if (complete || form.IsDisposed || !form.Visible || PaintPending(form)) return;
                complete = true; Mark("paint.queue.clear"); Application.Idle -= idle;
            };
            form.Load += delegate { Mark("load"); };
            form.Shown += delegate { Mark("shown"); };
            form.Paint += delegate { Mark("form.paint"); };
            Application.Idle += idle;
            form.FormClosed += delegate {
                Application.Idle -= idle; Mark("closed");
                try { lock (Sync) { var lines = new List<string>(); lines.Add("ms,event,detail"); lines.AddRange(Rows); File.WriteAllLines(Output, lines.ToArray(), new System.Text.UTF8Encoding(true)); } }
                catch (Exception ex) { Trace.WriteLine(ex.Message); }
            };
        }
    }
    // State is owned by the UI thread. Workers receive captured key/version and data only.
    internal sealed class DemandCatalog<T>
    {
        internal string Key, Error;
        internal T Value;
        internal bool Ready, Running, Requested;
        internal int Version, Runs, CacheHits, Joins;
        private int runningVersion;
        internal bool SetKey(string key)
        {
            key = key ?? "";
            if (string.Equals(Key, key, StringComparison.OrdinalIgnoreCase)) return false;
            Key = key; Invalidate(); return true;
        }
        internal void Invalidate()
        {
            ++Version; Ready = false; Requested = false; Value = default(T); Error = null;
        }
        internal void Request(string key, bool force)
        {
            SetKey(key);
            if (force) { ++Version; Error = null; Requested = true; return; }
            if (Ready) { ++CacheHits; StartupTiming.Mark("catalog.cache.hit"); return; }
            if (Running && runningVersion == Version) { ++Joins; return; }
            Requested = true;
        }
        internal bool TryStart(out string key, out int version)
        {
            key = Key; version = Version;
            if (!Requested || Running) return false;
            Requested = false; Running = true; runningVersion = Version; ++Runs; return true;
        }
        internal bool Complete(string key, int version, T value, Exception error)
        {
            Running = false;
            if (version != Version || !string.Equals(Key, key, StringComparison.OrdinalIgnoreCase)) return false;
            Requested = false; Error = error == null ? null : error.Message;
            Ready = error == null;
            if (Ready) Value = value;
            return true;
        }
    }
}


namespace FilmGrainStudioPreview
{
    internal sealed partial class MainForm
    {
        // Keep established preset control IDs and codec slot numbers stable.
        // Slot 2 owns the existing CPU pixel editor; CPU_CODEC selects its final encoder.
        private ComboBox cmbCodecFamily;
        private CheckBox chkCpuEncoder;
        private bool syncingCodecPicker;
        private int CurrentGrainMode()
        {
            int display=cmbGrainMode==null?0:Math.Max(0,cmbGrainMode.SelectedIndex);
            return SvtSelected()?SvtGrainOrderCore.StoredIndex(display):cmbCodec!=null&&(cmbCodec.SelectedIndex==0||cmbCodec.SelectedIndex==4)?display:SvtGrainOrderCore.PixelIndex(display);
        }
        private bool SvtSelected() { return cmbCodec!=null && cmbCodec.SelectedIndex==2 && CpuCodec()=="SVT"; }
        private bool PlateGrainSelected() {return cmbCodec!=null&&cmbGrainMode!=null&&(cmbCodec.SelectedIndex==0?CurrentGrainMode()==5:cmbCodec.SelectedIndex!=4&&CurrentGrainMode()==1);}
        private bool ParameterGrainSelected() { return cmbCodec!=null && cmbGrainMode!=null && ((cmbCodec.SelectedIndex==0 || cmbCodec.SelectedIndex==4) && cmbGrainMode.SelectedIndex<=2 || SvtSelected() && CurrentGrainMode()>=3); }
        private string CpuCodec() {string c=config.Get("CPU_CODEC");return c=="SVT"||c=="X265"?c:"X264";}
        private bool NewCpuSelected() {return cmbCodec!=null&&cmbCodec.SelectedIndex==2&&CpuCodec()!="X264";}
        private Control BuildCodecPicker()
        {
            var panel=new TableLayoutPanel{Dock=DockStyle.Fill,Margin=Padding.Empty,ColumnCount=2,RowCount=1};
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,120));
            cmbCodecFamily=Combo(new[]{"AV1","HEVC","H264"},0);chkCpuEncoder=Check("CPU · SVT",false);
            panel.Controls.Add(cmbCodecFamily,0,0);panel.Controls.Add(chkCpuEncoder,1,0);
            cmbCodecFamily.SelectionChangeCommitted+=delegate{CommitCodecPicker(true);};
            chkCpuEncoder.CheckedChanged+=delegate{if(!syncingCodecPicker)CommitCodecPicker();};
            cmbCodec.SelectedIndexChanged+=delegate{SyncCodecPicker();};SyncCodecPicker();return panel;
        }
        private void CommitCodecPicker(bool userFamilySelection = false)
        {
            if(syncingCodecPicker||restoringFileEditor)return;
            int family=Math.Max(0,cmbCodecFamily.SelectedIndex);bool copy=family==3;bool cpu=!copy&&chkCpuEncoder.Checked;
            if(copy && !CanSelectNoReencode()) { UpdateNoReencodeAvailability(); SyncCodecPicker(); return; }
            if(userFamilySelection&&!copy&&hardwareCapsReady&&hardwareCaps!=null)
            {
                if(family==0)cpu=!hardwareCaps.Av1Available;
                else if(family==1?hardwareCaps.HevcAvailable:hardwareCaps.H264Available)cpu=false;
            }
            int previousCodec=cmbCodec.SelectedIndex;
            int nextCodec=copy?4:cpu?2:family==0?0:family==1?1:3;
            string nextCpu=family==0?"SVT":family==1?"X265":"X264";
            if(previousCodec==nextCodec && (!cpu || CpuCodec()==nextCpu)) { SyncCodecPicker(); UpdateFilmBorderButton(); return; }
            if(cpu)config.SaveValue("CPU_CODEC",nextCpu);
            cmbCodec.SelectedIndex=nextCodec;
            // A changed index already refreshed grain in SelectedIndexChanged. CPU-to-CPU keeps index 2.
            SyncCodecPicker();UpdateSpeedChoices();if(cmbCodec.SelectedIndex==previousCodec)UpdateGrainForCodec();LoadBitrateStateForCodec();UpdateBitrateDisplays();UpdateSfeUi();UpdateMediaDrivenUi(GetSelectedMediaInfo());
            UpdateFilmBorderButton();
        }
        private void SyncCodecPicker()
        {
            if(cmbCodecFamily==null||chkCpuEncoder==null)return;syncingCodecPicker=true;
            try {bool cpu=cmbCodec.SelectedIndex==2;string codec=CpuCodec();
                bool available=cmbCodec.Items.Count>=5;
                if(available&&cmbCodecFamily.Items.Count==3)cmbCodecFamily.Items.Add(lang.T("codec.no_reencode"));
                else if(!available&&cmbCodecFamily.Items.Count>3)cmbCodecFamily.Items.RemoveAt(3);
                cmbCodecFamily.SelectedIndex=cmbCodec.SelectedIndex==4?3:cpu?(codec=="SVT"?0:codec=="X265"?1:2):cmbCodec.SelectedIndex==1?1:cmbCodec.SelectedIndex==3?2:0;
                chkCpuEncoder.Checked=cpu;chkCpuEncoder.Text="CPU · "+(cmbCodecFamily.SelectedIndex==0?"SVT":cmbCodecFamily.SelectedIndex==1?"x265":"x264");
                cmbCodecFamily.Enabled=true;chkCpuEncoder.Enabled=cmbCodec.SelectedIndex!=4;
            }finally{syncingCodecPicker=false;}
        }

    }

    internal sealed class RifePhaseTiming
    {
        private DateTimeOffset? warmStart, processStart, processEnd, finished;
        internal void Reset(){warmStart=processStart=processEnd=finished=null;}
        internal void Observe(string text)
        {
            foreach(string line in (text??"").Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)){
                var m=Regex.Match(line,@"(?<time>\d{4}-\d{2}-\d{2}T\S+)\s+(?<stage>[a-z-]+)\s*$");
                DateTimeOffset at;
                if(!m.Success||!DateTimeOffset.TryParse(m.Groups["time"].Value,CultureInfo.InvariantCulture,DateTimeStyles.None,out at))continue;
                string phase=m.Groups["stage"].Value;
                if(phase=="create-inference-session"||phase=="gpu-ipc-create-inference"){
                    if(!warmStart.HasValue||at<warmStart.Value)warmStart=at;
                }else if(phase=="video-loop"||phase=="gpu-ipc-video-loop"){
                    if(!processStart.HasValue||at<processStart.Value)processStart=at;
                }else if((phase=="remux-encoded-video"||phase=="mux-audio"||phase=="gpu-ipc-complete"||phase=="completed")&&processStart.HasValue&&at>=processStart.Value){
                    if(!processEnd.HasValue||at<processEnd.Value)processEnd=at;
                }
            }
        }
        internal void Finish(DateTimeOffset now){finished=now;}
        private static string Elapsed(DateTimeOffset? start,DateTimeOffset stop)
        {return !start.HasValue?"—":TimeSpan.FromSeconds(Math.Max(0,(stop-start.Value).TotalSeconds)).ToString(@"hh\:mm\:ss");}
        internal string WarmText(DateTimeOffset now){return Elapsed(warmStart,processStart??finished??now);}
        internal string ProcessText(DateTimeOffset now){return Elapsed(processStart,processEnd??finished??now);}
    }

    // Direct RIFE's pinned native writer emits a video-only TS (HEVC/H264)
    // or IVF (AV1). Observe compressed output only; never touch GPU state,
    // submitted-frame estimates, worker binaries, or final audio remux.
    internal sealed class RifeDirectBitrateSampler
    {
        private long ivfOffset=32,ivfFrames;
        private double previousTsSeconds;
        internal void Reset(){ivfOffset=32;ivfFrames=0;previousTsSeconds=0;}
        private static bool ReadExactly(Stream stream,byte[] buffer,int count)
        {
            int offset=0;while(offset<count){int n=stream.Read(buffer,offset,count-offset);if(n<=0)return false;offset+=n;}return true;
        }
        internal static bool TryReadTs(Stream stream,out double bytes,out double seconds)
        {
            bytes=seconds=0;
            const int packet=188,block=packet*348,limit=packet*11155;
            long end=stream.Length/packet*packet;
            byte[] buffer=new byte[block];
            // Newest complete PES start has the decode-clock PCR. Only count
            // bytes preceding it, so an in-flight access unit cannot bias the rate.
            long scanned=0;
            while(end>0&&scanned<limit){
                int size=(int)Math.Min(end,block);long start=end-size;
                stream.Position=start;if(!ReadExactly(stream,buffer,size))return false;
                for(int i=size-packet;i>=0;i-=packet){
                    if(buffer[i]!=0x47||(buffer[i+1]&0x5f)!=0x41||buffer[i+2]!=0||(buffer[i+3]&0x30)!=0x30||
                        buffer[i+4]<7||buffer[i+4]>179||(buffer[i+5]&0x10)==0)continue;
                    int payload=i+5+buffer[i+4];
                    if(payload+3>=i+packet||buffer[payload]!=0||buffer[payload+1]!=0||buffer[payload+2]!=1||buffer[payload+3]!=0xe0)continue;
                    long pcr=((long)buffer[i+6]<<25)|((long)buffer[i+7]<<17)|((long)buffer[i+8]<<9)|((long)buffer[i+9]<<1)|(buffer[i+10]>>7);
                    bytes=start+i;seconds=pcr/90000.0-1.0;return bytes>0;
                }
                scanned+=size;end=start;
            }
            return false;
        }
        internal bool TryReadIvf(Stream stream,double rate,out double bytes,out double seconds)
        {
            bytes=seconds=0;if(rate<=0||stream.Length<32)return false;
            if(ivfFrames==0){
                var header=new byte[32];stream.Position=0;
                if(!ReadExactly(stream,header,32)||header[0]!=68||header[1]!=75||header[2]!=73||header[3]!=70||
                    header[4]!=0||header[5]!=0||header[6]!=32||header[7]!=0||
                    header[8]!=65||header[9]!=86||header[10]!=48||header[11]!=49)return false;
            }
            long length=stream.Length;var frame=new byte[12];
            // Skip compressed payload, inspect only fully written frame headers.
            for(int i=0;i<4096&&ivfOffset<=length-12;i++){
                stream.Position=ivfOffset;if(!ReadExactly(stream,frame,12))break;
                uint size=(uint)frame[0]|((uint)frame[1]<<8)|((uint)frame[2]<<16)|((uint)frame[3]<<24);
                if(size==0||size>length-ivfOffset-12)break;
                ivfOffset+=12L+size;ivfFrames++;
            }
            if(ivfFrames==0)return false;
            bytes=ivfOffset;seconds=ivfFrames/rate;return true;
        }
        internal bool TryRead(string work,bool av1,double rate,out double bytes,out double seconds)
        {
            bytes=seconds=0;if(string.IsNullOrEmpty(work))return false;
            try{
                string path=Path.Combine(work,av1?"video-only.partial.ivf":"video-only.partial.ts");
                using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                    if(av1)return TryReadIvf(stream,rate,out bytes,out seconds);
                    if(!TryReadTs(stream,out bytes,out seconds))return false;
                    const double wrap=8589934592.0/90000.0;
                    seconds+=Math.Floor((previousTsSeconds-seconds+wrap/2)/wrap)*wrap;
                    if(seconds<=0||seconds<previousTsSeconds)return false;
                    previousTsSeconds=seconds;return true;
                }
            }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
        }
    }

    // Read-only telemetry: no encoder arguments or execution behavior are changed.
    internal sealed class EncodingMonitorPanel : Control, IThemeSurface
    {
        public bool DarkTheme { get; set; }
        private Color MonitorMuted { get { return DarkTheme ? Color.FromArgb(151,159,168) : Color.FromArgb(100,107,116); } }
        private Color MonitorAccent { get { return DarkTheme ? Color.FromArgb(91,200,132) : Color.FromArgb(0,108,72); } }
        private Color PlotBorder { get { return DarkTheme ? Color.FromArgb(57,62,68) : SystemColors.ControlDark; } }
        private readonly object gate = new object();
        private readonly List<double> history = new List<double>();
        private readonly bool chinese;
        private string config = "", stage = "", metrics = "", q = "—", position = "—";
        private double bytes = -1, seconds = -1, lastBytes = -1, lastSeconds = -1, current = -1, average = -1, peak;
        private bool running, dirty = true, videoPackets, rifeTask, rifeDirect, rifeAv1;
        private BridgeExecutionStage activeTelemetryStage;
        private double pendingBytes=-1,pendingSeconds=-1,observedBytes=-1,observedSeconds=-1,segmentBytes,segmentSeconds;
        private string pendingQ;
        private readonly RifeDirectBitrateSampler rifeBitrate=new RifeDirectBitrateSampler();
        private double rifeOutputRate,rifeCompletedFrames, enhancementOutputRate;
        private bool enhancementTask;
        private readonly RifePhaseTiming rifeTiming=new RifePhaseTiming();
        private BridgeExecutionRequest rifeRequest;
        private double videoOrigin=double.PositiveInfinity,videoEnd=double.NegativeInfinity;
        private readonly Stopwatch clock = new Stopwatch();
        private DateTime lastRefresh = DateTime.MinValue;
        private string queueElapsedText = "";
        internal Control BitrateChart { get; private set; }

        internal void SetQueueElapsed(string text)
        {
            if (queueElapsedText == text) return;
            queueElapsedText = text;
            Invalidate();
        }

        private sealed class BitrateChartSurface : Control
        {
            internal BitrateChartSurface()
            {
                DoubleBuffered = true;
                SetStyle(ControlStyles.ResizeRedraw, true);
            }
        }
        public EncodingMonitorPanel(bool zh)
        {
            chinese = zh; DoubleBuffered = true; BackColor = SystemColors.Control;
            SetStyle(ControlStyles.ResizeRedraw, true);
            BitrateChart = new BitrateChartSurface { Dock = DockStyle.Fill, Margin = new Padding(3, 0, 3, 0) };
            BitrateChart.Paint += PaintBitrateChart;
            ForeColor = SystemColors.ControlText; Font = new Font("Segoe UI", 9f);
            Margin = new Padding(6,0,0,0); stage = T("等待任务", "Waiting for task");
        }
        private string T(string zh,string en) { return chinese ? zh : en; }
        private static string Get(IDictionary<string,string> s,string key,string fallback)
        { string v; return s != null && s.TryGetValue(key,out v) && !string.IsNullOrWhiteSpace(v) ? v : fallback; }
        public void StartTask(IDictionary<string,string> s,bool copy,BridgeExecutionRequest request)
        {
            lock(gate) {
                ResetSegment();activeTelemetryStage=null;
                metrics=""; stage=T("准备中", "Preparing"); running=true; clock.Restart();
                videoPackets=false;videoOrigin=double.PositiveInfinity;videoEnd=double.NegativeInfinity;
                rifeTask=RifeHevcCore.Selected(s)||(request!=null&&RifeHevcCore.Selected(request.HistoryEnvironment));
                rifeTiming.Reset();rifeRequest=rifeTask?request:null;
                rifeDirect=rifeTask&&request!=null&&Get(s,"AFG_OUTPUT_MODE","")=="GpuInput";
                rifeAv1=Get(s,"FG_MODE","")=="AV1";rifeBitrate.Reset();rifeOutputRate=rifeCompletedFrames=0;
                if(rifeDirect){
                    string[] rate=Get(s,"AFG_TARGET_RATE","").Split('/');double n,d;
                    if(rate.Length==2&&double.TryParse(rate[0],NumberStyles.None,CultureInfo.InvariantCulture,out n)&&
                        double.TryParse(rate[1],NumberStyles.None,CultureInfo.InvariantCulture,out d)&&n>0&&d>0)rifeOutputRate=n/d;
                }
                string codec=Get(s,"FG_MODE","AV1");
                enhancementTask=request!=null&&codec.StartsWith("TrueHDR ",StringComparison.Ordinal);
                enhancementOutputRate=enhancementTask?request.TrueHdrSourceFps:0;
                config=copy ? "AV1 · "+T("不重编码", "Stream copy") : codec;
                if(!copy && (codec=="AV1" || codec=="HEVC" || codec=="H264" || enhancementTask))
                    config += Get(s,"FG_NVENC_RATE_CONTROL","VBR")=="CQ" ? " · CQ "+Get(s,"FG_NVENC_CQ","—") : " · VBR "+Get(s,"FG_BITRATE","—")+" kbps";
                if(!copy && CpuEncoderCore.IsNewCpu(s))config += CpuEncoderCore.IsCrf(s) ? " · CRF "+Get(s,"FG_NVENC_CQ","—") : " · VBR "+Get(s,"FG_BITRATE","—")+" kbps";
                dirty=true;
            }
        }
        public void SetMetrics(string text) { lock(gate) {if(running) {metrics=text;dirty=true;} } }
        public void SetStage(string text) { lock(gate) {stage=text;dirty=true;} }
        private void ClearProgressBlock() { pendingBytes=pendingSeconds=-1;pendingQ=null; }
        private void ResetSegment()
        {
            bytes=seconds=lastBytes=lastSeconds=current=average=observedBytes=observedSeconds=-1;
            segmentBytes=segmentSeconds=0;q=position="—";history.Clear();peak=0;ClearProgressBlock();
        }
        public void Finish(string text) { lock(gate) {ReadRifeStages();rifeTiming.Finish(DateTimeOffset.UtcNow);running=false;clock.Stop();stage=text;dirty=true;} }
        // Read only the worker's existing timestamped phase records. Filtered RIFE
        // writes them in its IPC directory rather than to the parent FFmpeg console.
        private void ReadRifeStages()
        {
            string work=rifeRequest==null?null:rifeRequest.RifeOwnedWorkDirectory;
            if(string.IsNullOrEmpty(work)||!Directory.Exists(work))return;
            try {
                var paths=new List<string>{work};paths.AddRange(Directory.GetDirectories(work,"ipc-*"));
                foreach(string path in paths){
                    string log=Path.Combine(path,"Stage.log");
                    if(!File.Exists(log))continue;
                    using(var file=new FileStream(log,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                    using(var reader=new StreamReader(file)){
                        if(file.Length>65536)file.Seek(-65536,SeekOrigin.End);
                        rifeTiming.Observe(reader.ReadToEnd());
                    }
                }
            } catch(IOException){} catch(UnauthorizedAccessException){}
        }
        internal static bool TryVideoPacket(string line,out double start,out double end,out double size)
        {
            start=end=size=0;
            string[] p=line.Split(' ');
            if(p.Length!=5||p[0]!="FGS_VIDEO_PACKET")return false;
            string[] tb=p[2].Split('/');long pts;double n,d,br;
            if(tb.Length!=2||!long.TryParse(p[1],NumberStyles.Integer,CultureInfo.InvariantCulture,out pts)||pts==long.MinValue||
                !double.TryParse(tb[0],NumberStyles.Integer,CultureInfo.InvariantCulture,out n)||!double.TryParse(tb[1],NumberStyles.Integer,CultureInfo.InvariantCulture,out d)||n<=0||d<=0||
                !double.TryParse(p[3],NumberStyles.Integer,CultureInfo.InvariantCulture,out size)||size<0||
                !double.TryParse(p[4],NumberStyles.Float,CultureInfo.InvariantCulture,out br)||br<=0||double.IsInfinity(br)||double.IsNaN(br))return false;
            start=pts*(n/d);end=start+size*8/br;return end>start&&Math.Abs(start)<TimeSpan.MaxValue.TotalSeconds/2&&Math.Abs(end)<TimeSpan.MaxValue.TotalSeconds/2;
        }
        private void FeedVideoPacket(string line)
        {
            double start,end,size;
            if(!TryVideoPacket(line,out start,out end,out size))return;
            videoOrigin=Math.Min(videoOrigin,start);videoEnd=Math.Max(videoEnd,end);
            bytes=Math.Max(0,bytes)+size;seconds=videoEnd-videoOrigin;
            position=TimeSpan.FromSeconds(seconds).ToString(@"hh\:mm\:ss");
            Sample();dirty=true;
        }
        private void SampleRifeDirect(double sampledBytes,double sampledSeconds)
        {
            if(sampledBytes<=0||sampledSeconds<=0||sampledBytes<bytes||sampledSeconds<seconds)return;
            bytes=sampledBytes;seconds=sampledSeconds;
            position=TimeSpan.FromSeconds(seconds).ToString(@"hh\:mm\:ss");Sample();dirty=true;
        }
        private void FeedRifeDirect(string line)
        {
            if(rifeOutputRate<=0)return;
            double frames,fps,rate,sz,duration;
            if(line.StartsWith("Source ",StringComparison.Ordinal)&&
                BridgeExecutionCore.TryReadRifeProgress(line,Get(rifeRequest.Environment,"AFG_TARGET_RATE",""),out frames,out fps,out rate)){
                if(rifeBitrate.TryRead(rifeRequest.RifeOwnedWorkDirectory,rifeAv1,rate,out sz,out duration))SampleRifeDirect(sz,duration);
            }else if(line.StartsWith("direct_nvenc_completed_frames=",StringComparison.Ordinal)){
                double.TryParse(line.Substring("direct_nvenc_completed_frames=".Length),NumberStyles.None,CultureInfo.InvariantCulture,out rifeCompletedFrames);
            }else if(line.StartsWith("direct_ts_bytes=",StringComparison.Ordinal)&&rifeCompletedFrames>0&&
                double.TryParse(line.Substring("direct_ts_bytes=".Length),NumberStyles.None,CultureInfo.InvariantCulture,out sz)){
                // Native EOS counters include the final access unit, before final audio mux.
                SampleRifeDirect(sz,rifeCompletedFrames/rifeOutputRate);
            }
        }
        public void Feed(BridgeLogLineEventArgs record)
        {
            if(record==null)return;
            string line=record.Line;
            lock(gate) {
                if(!running)return;
                if(rifeTask&&(line.StartsWith("[stage]",StringComparison.Ordinal)||line.StartsWith("[RIFE Stage.log]",StringComparison.Ordinal)))rifeTiming.Observe(line);
                if(record.StartsStage){
                    activeTelemetryStage=record.TelemetryStage;
                    ClearProgressBlock();
                    if(activeTelemetryStage!=null&&activeTelemetryStage.TelemetrySource!=BridgeTelemetrySource.None){
                        ResetSegment();
                        videoPackets=activeTelemetryStage.TelemetrySource==BridgeTelemetrySource.VideoPackets;
                        videoOrigin=double.PositiveInfinity;videoEnd=double.NegativeInfinity;
                    }
                    dirty=true;return;
                }
                if(record.Stream==BridgeLogStream.System){
                    Match stageLine=Regex.Match(line,@"(?:\b(?:AV1|x264) step |\[)(\d+)/(\d+)(?:\]|)\s*[-:]?\s*(.+)$",RegexOptions.IgnoreCase);
                    if(stageLine.Success) {stage=stageLine.Groups[1].Value+"/"+stageLine.Groups[2].Value+" · "+stageLine.Groups[3].Value;dirty=true;}
                    return;
                }
                // Producers, auxiliary processes, and late records from other stages
                // are diagnostic only. The stage instance is the process ownership token.
                if(activeTelemetryStage==null||!ReferenceEquals(record.TelemetryStage,activeTelemetryStage))return;
                var source=activeTelemetryStage.TelemetrySource;
                if(source==BridgeTelemetrySource.None)return;
                if(source==BridgeTelemetrySource.RifeDirect){if(rifeDirect)FeedRifeDirect(line);return;}
                if(source==BridgeTelemetrySource.Nvenc)
                {
                    var sample=NvencEnhancementProgress.Parse(line);
                    if(sample!=null)
                    {
                        double elapsed=sample.Position(enhancementOutputRate);
                        // NVEncC reports cumulative video kbps, not muxed bytes.
                        if(elapsed>0&&elapsed>=seconds&&elapsed<TimeSpan.MaxValue.TotalSeconds)
                        {
                            double estimatedBytes=sample.Kbps*1000/8*elapsed;
                            if(estimatedBytes>=bytes&& !double.IsInfinity(estimatedBytes))
                            {
                                bytes=estimatedBytes;seconds=elapsed;
                                position=TimeSpan.FromSeconds(seconds).ToString(@"hh\:mm\:ss");
                                Sample();dirty=true;
                            }
                        }
                    }
                    return;
                }
                if(record.Stream==BridgeLogStream.StandardOutput){
                    if(source==BridgeTelemetrySource.VideoPackets&&line.StartsWith("FGS_VIDEO_PACKET ",StringComparison.Ordinal))FeedVideoPacket(line);
                    return;
                }
                // FFmpeg -progress pipe:2 forms complete blocks. A missing/N/A
                // field must never borrow the value from the preceding block.
                int eq=line.IndexOf('='); if(eq<=0)return;
                string key=line.Substring(0,eq).Trim(), value=line.Substring(eq+1).Trim();
                double number; TimeSpan time;
                if(key=="total_size") {
                    pendingBytes=double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out number)&&number>=0&&!double.IsInfinity(number)?number:-1;
                }
                else if(key=="out_time") {
                    pendingSeconds=TimeSpan.TryParse(value,CultureInfo.InvariantCulture,out time)&&time.TotalSeconds>=0?time.TotalSeconds:-1;
                }
                else if(key.StartsWith("stream_",StringComparison.Ordinal) && key.EndsWith("_q",StringComparison.Ordinal)) {
                    if(double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out number)&&number>=0&&!double.IsInfinity(number))pendingQ=value;
                }
                else if(key=="progress"&&(value=="continue"||value=="end")) {
                    if(pendingQ!=null)q=pendingQ;
                    if(stage==T("准备中", "Preparing"))stage=T("编码中", "Encoding");
                    if(source==BridgeTelemetrySource.Muxed&&pendingBytes>=0&&pendingSeconds>0){
                        bytes=pendingBytes;seconds=pendingSeconds;
                        position=TimeSpan.FromSeconds(seconds).ToString(@"hh\:mm\:ss");
                        Sample();
                    }
                    ClearProgressBlock();dirty=true;
                }
            }
        }
        private void Sample()
        {
            if(bytes<0 || seconds<=0)return;
            // A clock/counter discontinuity is a new measurement epoch. Rebase
            // both counters together rather than dividing old bytes by a reset clock.
            if(bytes<observedBytes || seconds<observedSeconds) {
                segmentBytes=bytes;segmentSeconds=seconds;
                lastBytes=bytes;lastSeconds=seconds;current=average=-1;history.Clear();peak=0;
            }
            observedBytes=bytes;observedSeconds=seconds;
            if(seconds>segmentSeconds)average=(bytes-segmentBytes)*8/(seconds-segmentSeconds)/1000;
            // TimeSpan.TotalSeconds can round a one-second tick difference down by an ulp.
            if(lastSeconds>=0 && seconds-lastSeconds>=1-1e-7) {
                current=(bytes-lastBytes)*8/(seconds-lastSeconds)/1000;
                peak=Math.Max(peak,current); history.Add(current);if(history.Count>240)history.RemoveAt(0);
                lastBytes=bytes;lastSeconds=seconds;
            } else if(lastSeconds<0) {lastBytes=bytes;lastSeconds=seconds;}
        }
        public void RefreshSnapshot()
        {
            if((DateTime.UtcNow-lastRefresh).TotalMilliseconds<500)return;
            lock(gate) {if(!dirty && !running)return;if(running&&rifeTask)ReadRifeStages();dirty=false;}
            lastRefresh=DateTime.UtcNow;Invalidate();
            BitrateChart.Invalidate();
        }
        private static string Rate(double value) {return value<0 ? "—" : (value/1000).ToString("0.00",CultureInfo.InvariantCulture)+" Mbps";}
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            lock(gate) {
                Graphics g=e.Graphics; int w=ClientSize.Width, h=ClientSize.Height;
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                Func<int,int> px=value=>(int)Math.Round(value*g.DpiX/96.0);
                int textHeight=Math.Max(Font.Height+1,(int)Math.Ceiling(Font.GetHeight(g))+1);
                using(Brush muted=new SolidBrush(MonitorMuted))
                using(SolidBrush accent=new SolidBrush(MonitorAccent))
                using(Brush text=new SolidBrush(ForeColor))
                {
                    Action<string,int,Brush> line=delegate(string t,int y,Brush b) {
                        using(StringFormat f=new StringFormat {Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap})
                            g.DrawString(t,Font,b,new RectangleF(px(8),y,Math.Max(1,w-px(16)),textHeight),f);
                    };
                    int top = Math.Max(0, (px(32) - textHeight) / 2);
                    int gap = Math.Max(textHeight, Math.Min(px(21), (h - top - textHeight - px(4)) / 7));
                    string reportedQ = T("反馈 Q ", "Reported Q ") + q;
                    line(config.Length == 0 ? reportedQ : reportedQ + "   " + config, top, accent);
                    line(stage,top+1*gap,muted);
                    string[] metricParts=metrics.Split(new string[]{"   ETA: "},StringSplitOptions.None);
                    line(metrics=="" ? "FPS: —   Speed: —" : metricParts[0],top+2*gap,text);
                    line("ETA: "+(metricParts.Length>1?metricParts[1]:"—")+"   "+T("耗时 ", "Elapsed ")+clock.Elapsed.ToString(@"hh\:mm\:ss"),top+3*gap,muted);
                    line(T("区间 ", "Interval ")+Rate(current)+"   "+T("平均 ", "Average ")+Rate(average),top+4*gap,accent);
                    line(T("峰值 ", "Peak ")+Rate(peak>0?peak:-1)+"   "+(enhancementTask?T("视频估算 ", "Video est. "):videoPackets?T("视频 ", "Video "):rifeDirect?T("视频流 ", "Video stream "):T("封装 ", "Muxed "))+(bytes<0?"—":(bytes/1048576).ToString("0.0",CultureInfo.InvariantCulture)+" MiB"),top+5*gap,text);
                    line(rifeTask?T("预热 ", "Warm-up ")+rifeTiming.WarmText(DateTimeOffset.UtcNow)+"   "+T("处理 ", "Processing ")+rifeTiming.ProcessText(DateTimeOffset.UtcNow):T("位置 ", "Position ")+position,top+6*gap,muted);
                    line(queueElapsedText, top + 7 * gap, muted);
                }
            }
        }
        private void PaintBitrateChart(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            Func<int,int> px = value => (int)Math.Round(value * g.DpiX / 96.0);
            int titleHeight = Math.Max(Font.Height + 1, (int)Math.Ceiling(Font.GetHeight(g)) + 1);
            Size size = BitrateChart.ClientSize;
            if (size.Width <= px(16) || size.Height <= titleHeight + px(12)) return;
            var plot = Rectangle.FromLTRB(0, titleHeight + px(4), size.Width - px(6), size.Height - px(6));
            using (var muted = new SolidBrush(MonitorMuted))
            using (var accent = new SolidBrush(MonitorAccent))
            using (var border = new Pen(PlotBorder))
            using (var curve = new Pen(accent.Color, 1.5f))
            lock (gate)
            {
                TextRenderer.DrawText(g, enhancementTask?T("视频区间码率（估算）", "Video bitrate (est.)"):videoPackets?T("视频区间码率", "Video bitrate"):rifeDirect?T("视频流区间码率", "Video transport bitrate"):T("封装区间码率", "Muxed bitrate"), Font, Point.Empty, accent.Color, TextFormatFlags.NoPadding);
                DrawBitratePlot(g, plot, muted, border, curve, px(4), px(3), px(4), titleHeight);
            }
        }

        private void DrawBitratePlot(Graphics g, Rectangle plot, Brush muted, Pen border, Pen curve,
            int inset, int labelTop, int emptyTop, int emptyHeight)
        {
            g.DrawRectangle(border, plot);
            for (int i = 1; i < 4; i++)
                g.DrawLine(border, plot.Left, plot.Top + plot.Height * i / 4, plot.Right, plot.Top + plot.Height * i / 4);
            double max = 1;
            foreach (double value in history) max = Math.Max(max, value * 1.15);
            g.DrawString((max / 1000).ToString("0.#", CultureInfo.InvariantCulture), Font, muted, plot.Left + inset, plot.Top + labelTop);
            g.DrawString("Mbps", Font, muted, plot.Left + inset, plot.Bottom - Font.Height - labelTop);
            if (history.Count > 1)
            {
                var points = new PointF[history.Count];
                for (int i = 0; i < points.Length; i++)
                    points[i] = new PointF(plot.Left + (float)i / (points.Length - 1) * plot.Width,
                        plot.Bottom - (float)(history[i] / max) * plot.Height);
                g.DrawLines(curve, points);
            }
            else
            {
                using (var format = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                    g.DrawString(T("等待码率采样…", "Waiting for bitrate samples…"), Font, muted,
                        new RectangleF(plot.Left + inset, plot.Top + emptyTop, Math.Max(1, plot.Width - 2 * inset), emptyHeight), format);
            }
        }
    }
}

namespace FilmGrainStudioPreview {
    internal sealed partial class MainForm {
        private string TrueHdrUnavailableReason()
        {
            string dir=config.Get("NVENC_DIR");
            if(!File.Exists(NvencInterpolationCore.Exe(dir)))
                return UiText("未配置 NVEncC。","NVEncC is not configured.");
            var report=NvencInterpolationCore.Cached(appRoot,dir);
            if(nvencInspectRunning||report==null||report.TrueHdrError==null)
                return UiText("等待 NVEncC 能力检测完成。","Waiting for NVEncC capability detection.");
            string error=report.TrueHdrError;
            if(error.IndexOf("not supported on current hardware",StringComparison.OrdinalIgnoreCase)>=0)
                return UiText("此硬件不支持 SDR → TrueHDR。","This hardware does not support SDR → TrueHDR.");
            if(error.IndexOf("does not list --vpp-ngx-truehdr",StringComparison.OrdinalIgnoreCase)>=0)
                return UiText("当前 NVEncC 构建不支持 SDR → TrueHDR。","This NVEncC build does not support SDR → TrueHDR.");
            return error.Length==0?"":UiText("当前系统无法启动 TrueHDR。","TrueHDR could not start on this system.");
        }

        private void UpdateTrueHdrShortcutAvailability(bool trueHdr)
        {
            if(btnHdrShortcut==null)return;
            string reason=trueHdr?TrueHdrUnavailableReason():"";
            btnHdrShortcut.Enabled=reason.Length==0;
            lutToolTip.SetToolTip(btnHdrShortcut,reason.Length==0?btnHdrShortcut.AccessibleName:null);
            hdrUnavailableLabel.Text=btnHdrShortcut.Text;
            hdrUnavailableLabel.AccessibleDescription=reason;
            hdrUnavailableLabel.Visible=reason.Length!=0;
            lutToolTip.SetToolTip(hdrUnavailableLabel,reason.Length==0?null:reason);
        }

        private static readonly string[] NvencToolFeatures={"FRUC","AI","TrueHDR"};
        private ToolStripStatusLabel[] nvencStatusItems;
        private Form ffmpegDetailsWindow,nvencDetailsWindow;
        private bool ffmpegDetailsBusy;
        private string ffmpegDetailsMainPath,ffmpegDetailsSpecialPath;
        private string ffmpegDetailsMainVersion,ffmpegDetailsSpecialVersion;

        private string[] NvencToolFeatureReasons(NvencInterpolationReport report)
        {
            string exe=NvencInterpolationCore.Exe(config.Get("NVENC_DIR"));
            if(!File.Exists(exe))
            {
                string missing=UiText("未配置 NVEncC。","NVEncC is not configured.");
                return new[]{missing,missing,missing};
            }
            if(nvencInspectRunning||report==null)return new string[3];

            string gpu=hardwareCaps==null?"":hardwareCaps.GpuName;
            string device=gpu!=null&&gpu.IndexOf("T600",StringComparison.OrdinalIgnoreCase)>=0?"T600":gpu;
            if(string.IsNullOrWhiteSpace(device))device=UiText("当前硬件","Current hardware");
            string unsupported=device+" 不支持本路线所需硬件 / "+device+" unsupported.";
            string[] reasons={NvencOptionReason(3),NvencOptionReason(4),report.TrueHdrError==null?null:TrueHdrUnavailableReason()};
            if(NvencInterpolationCore.HardwareReason("NVENC_FRUC",gpu).Length!=0)reasons[0]=unsupported;
            if(NvencInterpolationCore.HardwareReason("NVENC_AI",gpu).Length!=0)reasons[1]=unsupported;
            if(report.TrueHdrError!=null&&report.TrueHdrError.IndexOf("not supported on current hardware",StringComparison.OrdinalIgnoreCase)>=0)
                reasons[2]=unsupported;
            // The status tooltip contains capability descriptions only, never the process error or executable path.
            for(int i=0;i<2;i++)
                if(!string.IsNullOrEmpty(report.Error)&&reasons[i]==report.Error)
                    reasons[i]=UiText("NVEncC 检测未通过。","NVEncC detection failed.");
            return reasons;
        }

        private void UpdateNvencStatus()
        {
            if(btnHdrShortcut!=null)UpdateTrueHdrShortcutAvailability(btnHdrShortcut.Text==UiText("视频增强", "Enhancement"));
            if(nvencStatusItems==null)return;
            var report=NvencInterpolationCore.Cached(appRoot,config.Get("NVENC_DIR"));
            string[] reasons=NvencToolFeatureReasons(report);
            var tips=new string[4];
            for(int i=0;i<reasons.Length;i++)
            {
                string reason=reasons[i],mark=reason==null?"?":reason.Length==0?"✓":"✗";
                var label=nvencStatusItems[i+1];
                label.Text=NvencToolFeatures[i]+" "+mark;
                label.ForeColor=reason==null?ColorMuted:reason.Length==0?Color.FromArgb(25,135,65):Color.FromArgb(190,50,45);
                tips[i]=NvencToolFeatures[i]+": "+(reason==null?(nvencInspectRunning?UiText("检测中","Checking"):UiText("未检测","Not checked")):reason.Length==0?UiText("支持","Supported"):reason);
            }
            tips[3]=UiText("请使用 FGS 推荐的版本，双击刷新相关信息。","Use the FGS-recommended version. Double-click to refresh.");
            foreach(var label in nvencStatusItems)label.ToolTipText=string.Join(Environment.NewLine,tips);
            UpdateToolDetails(nvencDetailsWindow);
        }

        private void UpdateToolDetails(Form window)
        {
            if(window==null||window.IsDisposed)return;
            var update=window.Tag as Action;
            if(update!=null)update();
        }

        private static Point ToolDetailsLocation(Point anchor,Size size,Rectangle area)
        {
            const int gap=8;
            int maxX=Math.Max(area.Left,area.Right-size.Width);
            int maxY=Math.Max(area.Top,area.Bottom-size.Height);
            return new Point(Math.Max(area.Left,Math.Min(anchor.X,maxX)),
                Math.Max(area.Top,Math.Min(anchor.Y-size.Height-gap,maxY)));
        }

        private void ShowToolDetails(bool ffmpeg,Point anchor)
        {
            var old=ffmpeg?ffmpegDetailsWindow:nvencDetailsWindow;
            if(old!=null&&!old.IsDisposed){old.Activate();return;}
            string tool=ffmpeg?"FFmpeg":"NVEncC";
            var window=new SettingsDialogForm {
                Text=tool+UiText(" 详情"," details"),Font=UiFont(9f,FontStyle.Regular),
                AutoScaleMode=AutoScaleMode.Dpi,ClientSize=new Size(550,ffmpeg?184:162),StartPosition=FormStartPosition.Manual,
                FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false
            };
            Rectangle anchorArea=Screen.FromPoint(anchor).WorkingArea;
            window.Location=ToolDetailsLocation(anchor,window.Size,anchorArea);
            var grid=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=2,Padding=new Padding(14,8,14,8)};
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,98));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            window.Controls.Add(grid);
            var rows=new List<Label>();
            string[] labels=ffmpeg?new[]{UiText("稳定版路径","Stable path"),UiText("稳定版版本","Stable version"),
                UiText("特殊版路径","Special path"),UiText("特殊版版本","Special version"),
                UiText("显卡型号","Graphics card"),UiText("驱动版本","Driver version")}:
                new[]{UiText("程序路径","Executable path"),UiText("版本","Version"),"FRUC","AI","TrueHDR"};
            for(int i=0;i<labels.Length;i++)
            {
                grid.RowStyles.Add(new RowStyle(SizeType.Absolute,22));
                grid.Controls.Add(new ThemeLabel {Text=labels[i],Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,
                    ForeColor=ColorMuted,Margin=Padding.Empty},0,i);
                // Use WinForms' wrapping label for FFmpeg in both UI builds.
                Label value=ffmpeg?new Label():new ThemeLabel();
                value.Dock=DockStyle.Fill;
                value.Margin=Padding.Empty;
                value.AutoEllipsis=!ffmpeg;
                value.TextAlign=ContentAlignment.MiddleLeft;
                value.UseMnemonic=false;
                value.AccessibleName=labels[i];
                value.TextChanged+=delegate {lutToolTip.SetToolTip(value,value.Text);};
                grid.Controls.Add(value,1,i);rows.Add(value);
            }
            var close=new ThemeButton {Text=UiText("关闭","Close"),Anchor=AnchorStyles.Right,Width=76,Height=24};
            close.Click+=delegate {window.Close();};
            grid.Controls.Add(close,1,labels.Length);
            window.CancelButton=close;
            Action fitDetails=delegate {
                if(ffmpeg)
                {
                    int[] columns=grid.GetColumnWidths();
                    if(columns.Length<2 || columns[1]<=0)return;
                    int height=grid.Padding.Vertical+close.Height+close.Margin.Vertical;
                    int rowMinimum=(int)Math.Round(22*window.DeviceDpi/96.0);
                    grid.SuspendLayout();
                    try {
                        for(int i=0;i<rows.Count;i++)
                        {
                            int rowHeight=Math.Max(rowMinimum,rows[i].GetPreferredSize(new Size(columns[1],0)).Height+4);
                            grid.RowStyles[i].Height=rowHeight;
                            height+=rowHeight;
                        }
                        window.ClientSize=new Size(window.ClientSize.Width,height);
                    } finally {grid.ResumeLayout(true);}
                }
                window.Location=ToolDetailsLocation(anchor,window.Size,anchorArea);
            };
            // Measure again after WinForms scales the form on its target monitor.
            window.Load+=delegate {fitDetails();};
            window.Tag=(Action)delegate {
                string unknown=UiText("未检测","Not checked");
                string missing=UiText("未配置","Not configured");
                if(ffmpeg)
                {
                    var request=CreateHardwareRequest();
                    string main=request.FfmpegPath,special=request.SpecialFfmpegPath;
                    bool shared=string.Equals(main,special,StringComparison.OrdinalIgnoreCase);
                    rows[0].Text=string.IsNullOrWhiteSpace(config.Get("FFMPEG_DIR"))?missing:main;
                    rows[1].Text=main==ffmpegDetailsMainPath?(ffmpegDetailsMainVersion??unknown):(hardwareCaps==null?unknown:SafeHardwareText(hardwareCaps.FfmpegVersion));
                    rows[2].Text=shared?rows[0].Text:string.IsNullOrWhiteSpace(special)?missing:special;
                    rows[3].Text=shared?rows[1].Text:special==ffmpegDetailsSpecialPath?(ffmpegDetailsSpecialVersion??unknown):unknown;
                    rows[4].Text=hardwareCaps==null?unknown:SafeHardwareText(hardwareCaps.GpuName);
                    rows[5].Text=hardwareCaps==null?unknown:SafeHardwareText(hardwareCaps.DriverVersion);
                    fitDetails();
                }
                else
                {
                    string dir=config.Get("NVENC_DIR");
                    var report=NvencInterpolationCore.Cached(appRoot,dir);
                    rows[0].Text=string.IsNullOrWhiteSpace(dir)?missing:NvencInterpolationCore.Exe(dir);
                    rows[1].Text=report==null||string.IsNullOrWhiteSpace(report.Version)?unknown:report.Version;
                    string[] reasons=NvencToolFeatureReasons(report);
                    for(int i=0;i<reasons.Length;i++)
                        rows[i+2].Text=reasons[i]==null?unknown:reasons[i].Length==0?UiText("✓ 支持","✓ Supported"):"✗ "+reasons[i];
                }
            };
            if(ffmpeg)ffmpegDetailsWindow=window;else nvencDetailsWindow=window;
            AttachOwnedTheme(window,this);
            UpdateToolDetails(window);
            window.Show(this);
            if(ffmpeg)RefreshFfmpegDetails(false);
        }

        private void RefreshFfmpegDetails(bool force)
        {
            if(ffmpegDetailsBusy)return;
            var request=CreateHardwareRequest();
            string main=request.FfmpegPath,special=request.SpecialFfmpegPath;
            if(!force&&main==ffmpegDetailsMainPath&&special==ffmpegDetailsSpecialPath)return;
            ffmpegDetailsBusy=true;
            ffmpegDetailsMainPath=main;ffmpegDetailsSpecialPath=special;
            string pending=UiText("正在读取版本…","Reading version…"),missing=UiText("未找到程序","Executable not found"),
                failed=UiText("无法读取版本","Version unavailable");
            ffmpegDetailsMainVersion=pending;ffmpegDetailsSpecialVersion=string.IsNullOrWhiteSpace(special)?missing:pending;
            UpdateToolDetails(ffmpegDetailsWindow);
            System.Threading.ThreadPool.QueueUserWorkItem(delegate {
                Func<string,string> probe=delegate(string path) {
                    if(!File.Exists(path))return missing;
                    string output,error;
                    if(!SharedFrucCore.Run(path,"-version",5000,out output,out error))return failed;
                    string[] lines=output.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
                    return lines.Length==0?failed:lines[0];
                };
                string mainVersion=probe(main),specialVersion=string.Equals(main,special,StringComparison.OrdinalIgnoreCase)?mainVersion:probe(special);
                try {BeginInvoke((Action)delegate {
                    ffmpegDetailsBusy=false;
                    var current=CreateHardwareRequest();
                    if(main!=current.FfmpegPath||special!=current.SpecialFfmpegPath){RefreshFfmpegDetails(false);return;}
                    ffmpegDetailsMainVersion=mainVersion;ffmpegDetailsSpecialVersion=specialVersion;
                    UpdateToolDetails(ffmpegDetailsWindow);
                });} catch(InvalidOperationException) {}
            });
        }

        private bool nvencInspectRunning;
        internal static bool RifeInstallPromptRequired(string reason) {
            return reason!=null&&(reason.StartsWith("RIFE dependency missing:",StringComparison.Ordinal)||
                reason.StartsWith("RIFE external TensorRT 10.14.1.48 missing:",StringComparison.Ordinal));
        }
        private bool MvuRestoreOnly() {
            if(cmbInterpolationMode==null||NvencInterpolationCore.StoredIndex(cmbInterpolationMode.SelectedIndex)!=8)return false;
            try{return !MvuBackendCore.Interpolates(config.Get(MvuBackendCore.ConfigKey));}catch{return false;}
        }
        private string NvencOptionReason(int index) {
            if(index==8)return MvuBackendCore.DependencyReason(appRoot);
            if(EchoBackendCore.IsStoredIndex(index))return EchoBackendCore.RuntimeDependencyReason(appRoot,index==7);
            if(index==6)return RifeHevcCore.DependencyReason(appRoot,hardwareCaps,config.Get("RIFE_MODEL"));
            return NvencInterpolationCore.Availability(appRoot,config.Get("NVENC_DIR"),NvencInterpolationCore.Engine(index),hardwareCaps==null?"":hardwareCaps.GpuName);
        }
        private void BeginNvencInspection(bool force=false) {
            string dir=config.Get("NVENC_DIR");
            if(nvencInspectRunning)return;
            var report=NvencInterpolationCore.Cached(appRoot,dir);
            if(!File.Exists(NvencInterpolationCore.Exe(dir)) || (!force&&report!=null&&report.TrueHdrError!=null)){UpdateNvencStatus();return;}
            nvencInspectRunning=true;UpdateNvencStatus();
            System.Threading.ThreadPool.QueueUserWorkItem(delegate {
                NvencInterpolationCore.Inspect(appRoot,dir,force);
                try{if(!IsDisposed && IsHandleCreated)BeginInvoke((Action)delegate {
                    nvencInspectRunning=false;
                    if(dir!=config.Get("NVENC_DIR"))BeginNvencInspection();
                    UpdateNvencStatus();
                    if(cmbInterpolationMode!=null)cmbInterpolationMode.Invalidate();
                });}catch{}
            });
        }
    }
}
