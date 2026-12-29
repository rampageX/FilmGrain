using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace FilmGrainStudioPreview
{
    public sealed class GpuAdvancedPreviewResult
    {
        public int Version { get; set; }
        public string FilmBorderMode { get; set; }
        public string Action { get; set; }
        public double MotionAmplitude { get; set; }
        public double MotionSpeed { get; set; }        public double MotionFrequency { get; set; }
        public double FocusX { get; set; }
        public double FocusY { get; set; }
        public double Zoom { get; set; }
        public string PixelMode { get; set; }
        public int PlateStrength { get; set; }
        public int FgsimPreset { get; set; }
        public int GrainStrength { get; set; }
        public bool GrainEnabled { get; set; }
        public int LutStrength { get; set; }
        public bool LutEnabled { get; set; }
    }

    internal sealed partial class MainForm
    {
        private bool gpuAdvancedPreviewBusy;
        private bool filmBorderSettingsBusy;        private double? borderPreviewAmp, borderPreviewSpeed, borderPreviewFrequency;
        private double? borderPreviewFocusX, borderPreviewFocusY, borderPreviewZoom;
        private string borderPreviewPendingMode;
        private readonly object gpuPreviewProcessLock = new object();
        private Process gpuPreviewProcess;
        private bool gpuPreviewOwnerClosed;

        private void CloseOwnedGpuPreview()
        {
            lock (gpuPreviewProcessLock) {
                gpuPreviewOwnerClosed = true;
                try { if (gpuPreviewProcess != null && !gpuPreviewProcess.HasExited) gpuPreviewProcess.Kill(); }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception ex) { System.Diagnostics.Trace.WriteLine(ex.Message); }
            }
        }
        private const string HdrGpuPreviewResource = "FGS.HdrGpuPreview.exe";

        private static bool IsGpuPlateSeekPixelFormat(string pixelFormat)
        {
            switch ((pixelFormat ?? "").ToLowerInvariant()) {
                case "yuv422p10le":
                case "yuv444p10le": case "yuva444p10le":
                case "yuv444p12le": case "yuva444p12le":
                    return true;
                default:
                    return false;
            }
        }

        // ProRes is intra-frame. A bounded seek into a short, regular plate
        // avoids decoding earlier repetitions of a ten-second grain loop.
        // Unknown timelines retain the original FFmpeg -stream_loop route.
        private static double ProbeGpuPlateSeekCycle(string ffmpeg, string platePath)
        {
            try {
                string ffprobe = Path.Combine(Path.GetDirectoryName(ffmpeg),"ffprobe.exe");
                if (!File.Exists(ffprobe)) return 0;
                string output,reason;
                if (!SharedFrucCore.Run(ffprobe,
                    "-v error -select_streams v:0 -show_entries stream=codec_name,pix_fmt,r_frame_rate,nb_frames:format=duration -of json " +
                    SharedFrucCore.Quote(platePath),15000,out output,out reason)) return 0;
                var root = new JavaScriptSerializer().DeserializeObject(output) as Dictionary<string,object>;
                if (root == null || !root.ContainsKey("streams") || !root.ContainsKey("format")) return 0;
                var streams = root["streams"] as object[];
                var format = root["format"] as Dictionary<string,object>;
                if (streams == null || streams.Length == 0 || format == null) return 0;
                var video = streams[0] as Dictionary<string,object>;
                if (video == null || !video.ContainsKey("codec_name") || !video.ContainsKey("pix_fmt") ||
                    !video.ContainsKey("nb_frames") || !video.ContainsKey("r_frame_rate") || !format.ContainsKey("duration") ||
                    !string.Equals(Convert.ToString(video["codec_name"],CultureInfo.InvariantCulture),"prores",StringComparison.OrdinalIgnoreCase) ||
                    !IsGpuPlateSeekPixelFormat(Convert.ToString(video["pix_fmt"],CultureInfo.InvariantCulture))) return 0;
                long frames;
                if (!long.TryParse(Convert.ToString(video["nb_frames"],CultureInfo.InvariantCulture),
                    NumberStyles.Integer,CultureInfo.InvariantCulture,out frames) || frames<2 || frames>3600) return 0;
                string[] rate = Convert.ToString(video["r_frame_rate"],CultureInfo.InvariantCulture).Split('/');
                double numerator,denominator,duration;
                if (rate.Length!=2 || !double.TryParse(rate[0],NumberStyles.Float,CultureInfo.InvariantCulture,out numerator) ||
                    !double.TryParse(rate[1],NumberStyles.Float,CultureInfo.InvariantCulture,out denominator) ||
                    !double.TryParse(Convert.ToString(format["duration"],CultureInfo.InvariantCulture),
                        NumberStyles.Float,CultureInfo.InvariantCulture,out duration) ||
                    numerator<=0 || denominator<=0 || duration<1 || duration>60) return 0;
                double fps=numerator/denominator;
                double cycle=(frames-1)/fps;
                // Regular CFR MOV: reported duration should be one frame beyond
                // the last packet PTS, which is FFmpeg's stream-loop boundary.
                if (fps<1 || fps>240 || cycle<0.5 || double.IsNaN(cycle) || double.IsInfinity(cycle) ||
                    Math.Abs(duration-frames/fps)>0.1) return 0;
                return cycle;
            } catch { return 0; }
        }

        // Completely separate process: the stable FFmpeg/NVEncC encoding path is untouched.
        private void OpenGpuAdvancedPreview()
        {
            if (gpuAdvancedPreviewBusy) return;
            if(WorkshopTaskSelected()){FgsMessageBox.Show(this,UiText("工坊任务表的 GPU 实时预览尚未验证，请使用颗粒工坊技术预览。","Workshop task table GPU preview is not verified; use the Workshop technical preview."));return;}
            if (bridgeTaskCoordinator != null && bridgeTaskCoordinator.IsActive) {
                FgsMessageBox.Show(this,UiText("请等待当前编码任务结束。","Wait for the encoding task to finish."));return;
            }
            string input = GetPreviewVideoPath();
            MediaProbeInfo media;
            if (string.IsNullOrEmpty(input) || !mediaProbeCache.TryGetValue(input,out media)) {
                FgsMessageBox.Show(this,UiText("请先选择并完成视频探测。","Select and probe a video first."));return;
            }
            bool fullRange = media.ColorRange=="pc" || media.ColorRange=="jpeg" || (!media.IsHdr && G04cLutCore.RangeCode(media)=="pc");
            bool pcSdrPreview=CanPcSdrPreview(media);
            bool sdr601Preview=CanSdr601OrDefaultPreview(media);
            bool supportedColor = media.IsHdr
                ? media.ColorPrimaries=="bt2020" && media.ColorSpace=="bt2020nc"
                : pcSdrPreview || sdr601Preview || (!fullRange && (string.IsNullOrEmpty(media.ColorSpace) || media.ColorSpace=="bt709"));
            if (!supportedColor) {
                FgsMessageBox.Show(this,UiText("GPU 预览支持 BT.709、BT.601 SDR（PC／TV）和 BT.2020 PQ／HLG，均可预览逐行或隔行素材；其他色彩格式可能不支持。",
                    "GPU preview supports BT.709/BT.601 SDR (PC/TV) and BT.2020 PQ/HLG, progressive or interlaced; other color formats may not be supported."));return;
            }
            if (media.Width < 2 || media.Height < 2) {
                FgsMessageBox.Show(this,UiText("视频分辨率无效。","Invalid video dimensions."));return;
            }
            if (cmbCodec.SelectedIndex == 4) {
                FgsMessageBox.Show(this,UiText("AV1 不重编码路线暂不接入独立 GPU 预览，请使用原有预览。",
                    "The AV1 copy route is not integrated with GPU preview yet."));return;
            }
            bool hdrPreview;string hdrError;
            if(!TryGetHdrColorPreview(media,out hdrPreview,out hdrError)){FgsMessageBox.Show(this,hdrError);return;}
            string parity = media.IsInterlaced
                ? SharedHdrPreprocessCore.ResolveDeinterlaceParity("parity=auto",media).Substring("parity=".Length)
                : "";
            string hdrSignal = !media.IsHdr ? "" : media.ColorTransfer=="smpte2084" ? "pq" : "hlg";
            if (media.IsHdr && fullRange) hdrSignal += "-full";
            string borderMode = config.Get("FILM_BORDER_MODE");
            bool softwareBorder = cmbCodec.SelectedIndex == 2 &&
                (CpuCodec() == "X265" || CpuCodec() == "X264");
            bool av1Plate = cmbCodec.SelectedIndex == 0 && IsGrainEnabled() && PlateGrainSelected();
            bool r28SdrPicture=media.IsHdr&&!hdrPreview&&Av1NormalizedPreviewEligible(media);
            bool sdrBorder=media.IsHdr && !hdrPreview &&
                (FilmBorderEncodingCore.CanHdrSdrOverlay(media,chkInterpolation.Checked,FilmBorderExpandPx()) ||
                (cmbCodec.SelectedIndex==0&&FilmBorderEncodingCore.CanHdrSdrOverlay(media,chkInterpolation.Checked,0)) ||
                FilmBorderEncodingCore.CanHdrSdrExpand(media,chkInterpolation.Checked,FilmBorderExpandPx(),cmbCodec.SelectedIndex==1,IsGrainEnabled()&&(ParameterGrainSelected()||(CurrentGrainMode()!=1&&CurrentGrainMode()!=0))) || HdrSdrAiPlateExpandPreviewEligible(media)||r28SdrPicture);
            bool pcHdrBorder=hdrPreview && (FilmBorderExpandPx()>0?
                FilmBorderEncodingCore.CanFullRangeHdrExpand(media,chkInterpolation.Checked,FilmBorderExpandPx(),cmbCodec.SelectedIndex==1,
                    IsGrainEnabled()&&(ParameterGrainSelected()||(CurrentGrainMode()!=0&&CurrentGrainMode()!=1))):
                FilmBorderEncodingCore.CanFullRangeHdrOverlay(media,chkInterpolation.Checked,0,cmbCodec.SelectedIndex==1,IsGrainEnabled()));
            bool borderRoute = media.IsHdr && hdrPreview ? pcHdrBorder || (!fullRange &&
                (cmbCodec.SelectedIndex == 0 || cmbCodec.SelectedIndex == 1 || (softwareBorder && CpuCodec() == "X265"))) :
                cmbCodec.SelectedIndex == 0 || cmbCodec.SelectedIndex == 1 || cmbCodec.SelectedIndex == 3 || softwareBorder;
            FilmBorderChoice previewBorderChoice;string borderResolveError;
            bool selectedBorder=FilmBorderCatalogCore.TryResolve(appRoot,borderMode,
                out previewBorderChoice,out borderResolveError) &&
                previewBorderChoice.Mode!=FilmBorderCatalogCore.Off;
            if(media.IsHdr && hdrPreview && fullRange && selectedBorder && !pcHdrBorder && !av1Plate)
            {
                FgsMessageBox.Show(this,UiText("PC HDR 边框要求逐行 HEVC NVENC，关闭插帧；Overlay 关闭颗粒，外扩支持 Grain Plate 或 Digital Grain。",
                    "PC HDR border requires progressive HEVC NVENC without interpolation; Overlay requires grain off, Expand supports Grain Plate or Digital Grain."));return;
            }
            bool filmBorder = selectedBorder && (av1Plate ||
                (borderRoute && (!chkInterpolation.Checked || FilmBorderExpandPx()>0 || r28SdrPicture)));
            bool sdrPicture=UseHdrSdrPreviewPicture(media,hdrPreview,selectedBorder,filmBorder,sdrBorder,r28SdrPicture,av1Plate);
            if(media.IsHdr && !hdrPreview && !sdrPicture) {
                FgsMessageBox.Show(this,UiText("当前边框组合不支持 HDR 转 SDR 的高级 GPU 预览；请关闭边框或使用原有预览。",
                    "The current border combination is not supported for HDR-to-SDR advanced GPU preview. Disable the border or use the original preview."));return;
            }
            string borderTone=HdrToneSettings.Normalize(config.Get("TONE_MAP_ALGO"));
            string borderToneSettings=config.Get(HdrToneSettings.Key(borderTone));
            int expandPx=filmBorder?FilmBorderExpandPx():0;
            ExpandPreviewPlan expandPreview=null;
            if(expandPx>0 && !TryExpandPreviewPlan(media,out expandPreview))return;
            if (av1Plate && expandPx == 0 && !TryAv1PlatePreviewPicture(media,hdrPreview,out expandPreview)) return;
            LogSdrPreviewColor(media,pcSdrPreview,sdr601Preview,expandPreview!=null);
            string borderAsset=filmBorder ? previewBorderChoice.PngPath : "";
            if (filmBorder && !File.Exists(borderAsset)) {
                FgsMessageBox.Show(this,UiText("找不到胶片边框素材。","Film border asset is missing."));return;
            }
            string exe = ResolveGpuAdvancedPreviewExecutable();
            bool pixelSelection = !ParameterGrainSelected();
            int selectedMode = CurrentGrainMode();
            bool fgsimMode = pixelSelection && selectedMode == (cmbCodec.SelectedIndex==0?4:2);
            bool digitalMode = pixelSelection && selectedMode == (cmbCodec.SelectedIndex==0?3:0);
            bool newPixelMode = fgsimMode || digitalMode;
            string pixelMode = fgsimMode ? "FGSIM" : digitalMode ? "DIGITAL" : "";
            bool grainInitiallyEnabled = IsGrainEnabled();
            // The stored pixel mode ID for Grain Plate is 1 (also on SVT-AV1).
            bool plateMode = IsGrainEnabled() && PlateGrainSelected();
            bool embeddedPreview = !filmBorder && (plateMode || (!newPixelMode && media.IsHdr)) && typeof(MainForm).Assembly.GetManifestResourceInfo(HdrGpuPreviewResource)!=null;
            if (exe.Length == 0 && !embeddedPreview) {
                FgsMessageBox.Show(this,UiText("未找到独立 GPU 预览程序。请将 fgs_gpu_preview.exe 放在 FGS\\GpuAdvancedPreview 目录，或设置 FGS_GPU_PREVIEW_EXE 环境变量。",
                    "GPU preview is missing. Place fgs_gpu_preview.exe in FGS\\GpuAdvancedPreview or set FGS_GPU_PREVIEW_EXE."));return;
            }
            string ffmpeg = Path.Combine(config.Get("FFMPEG_DIR"),"ffmpeg.exe");
            if (!File.Exists(ffmpeg)) { FgsMessageBox.Show(this,UiText("找不到 FFmpeg。","FFmpeg not found."));return; }

            bool hasAv1Grain = IsGrainEnabled() && ParameterGrainSelected() &&
                (SvtSelected()?CurrentGrainMode()-3:CurrentGrainMode()) != 1;
            bool hasGrain = hasAv1Grain || plateMode || newPixelMode;
            string platePath = plateMode ? selectedGrainPlatePath : "";
            if (plateMode && (string.IsNullOrEmpty(platePath) || !File.Exists(platePath))) {
                FgsMessageBox.Show(this,UiText("扫描颗粒文件不存在，请重新选择。","Grain Plate is missing. Select a valid plate."));return;
            }
            bool hasLut = !string.IsNullOrEmpty(selectedLutPath) && File.Exists(selectedLutPath);
            string hdrCanonical="";
            bool hdrNormalized=hasLut&&hdrPreview&&!filmBorder&&!hasGrain&&
                TryAv1HdrNormalizedLiveLut(media,out hdrCanonical);
            if(!hdrNormalized)hdrCanonical="";
            if(!hdrNormalized&&hasLut&&IsLutEffectEnabled()&&((cmbCodec.SelectedIndex==1&&!media.IsHdr)||av1Plate||Av1NormalizedPreviewEligible(media)||
                (cmbCodec.SelectedIndex==0&&hdrPreview))&&config.Get(G04cLutCore.ConfigKey)=="GPU")
                AppendLog("[G04c] "+UiText("高级实时预览仍使用原渲染器；精确 Normalized LUT 请使用 LUT 四档对照或输出预览。","Advanced live preview retains its renderer; use LUT strength comparison or encoded output preview for the exact Normalized route.")+Environment.NewLine);
            string gradeRecipe=config.Get(ColorGrade.ConfigKey);
            bool hasGrade=ReadStudioGrade().IsActive;
            if (!hasGrain && !hasLut && !hasGrade && !media.IsHdr && !filmBorder) {
                FgsMessageBox.Show(this,UiText("请选择 AV1 胶片预设／颗粒表、扫描颗粒、Digital Grain、FGSIM 或 3D LUT。",
                    "Select an AV1 preset/table, Grain Plate, Digital Grain, FGSIM or a 3D LUT."));return;
            }
            if (!hasGrain && IsGrainEnabled() &&
                FgsMessageBox.Show(this,UiText("当前颗粒类型尚不支持 GPU 实时合成；本次仅调整 LUT，颗粒设置保持不变。继续？",
                    "This grain mode is not supported in GPU preview. Adjust LUT only?"),Text,MessageBoxButtons.YesNo) != DialogResult.Yes) return;

            string lut = hasLut ? selectedLutPath : "";
            int grainMode = SvtSelected()?CurrentGrainMode()-3:CurrentGrainMode();
            string model = hasAv1Grain && grainMode == 2 ? selectedAv1GrainTable : "";
            if (hasAv1Grain && grainMode == 2 && string.IsNullOrEmpty(model)) {
                FgsMessageBox.Show(this,UiText("请先选中一个 AV1 颗粒表。","Select an AV1 grain table first."));return;
            }
            if (hasAv1Grain && !string.IsNullOrEmpty(model) && !File.Exists(model)) {
                FgsMessageBox.Show(this,UiText("颗粒表文件不存在。","Grain table is missing."));return;
            }
            int initialGrain = fgsimMode ? Math.Max(0,Math.Min(3,fgsimPresetIndex)) :
                digitalMode ? GrainControlCore.SnapFive(proceduralStrength) :
                plateMode ? scannedGrainStrengthPercent : Av1GrainStrengthPercent;
            int initialLut = GetLutStrength();
            bool initialLutOn = IsLutEffectEnabled();
            string[] formats = {"Classic35","Modern35","16mm","Super8","MaxMid"};
            string[] stocks = {"","-1","-2","-3"};
            int fmt = Math.Max(0,Math.Min(4,av1FormatIndex));
            int stock = Math.Max(0,Math.Min(3,av1StockIndex));
            string presetName = formats[fmt]+(fmt<3?stocks[stock]:"");
            bool originalIndependent = independentFiles;
            int originalCodec = cmbCodec.SelectedIndex;
            string originalPreset = presetName;
            int originalMode = grainMode;
            double duration;
            if (!double.TryParse(media.Duration,NumberStyles.Float,CultureInfo.InvariantCulture,out duration) ||
                double.IsNaN(duration) || double.IsInfinity(duration) || duration <= 0) duration = 0;
            if (plateMode && duration <= 0 && !av1Plate) {
                FgsMessageBox.Show(this,UiText("扫描颗粒实时预览需要视频时长信息，请重新探测。",
                    "Live Grain Plate preview requires a valid source duration. Reprobe the video."));return;
            }
            if (av1Plate) {
                var limits = new List<string>();
                if (chkInterpolation.Checked) limits.Add(UiText("仅显示源帧", "Source frames only"));
                if (subtitleState.Enabled) limits.Add(UiText("不显示烧录字幕", "Burned-in subtitles are omitted"));
                if (StudioColorEnabled()) limits.Add(UiText("不显示独立色彩纠正", "Separate color correction is omitted"));
                if (config.GetBool("PRE_BILATERAL_ENABLED"))
                    limits.Add(UiText("不显示 Bilateral", "Bilateral is omitted"));
                if (chkCinematic.Checked || (config.GetBool(CinematicFrameCore.CropEnabledKey) && cmbFrameMode.SelectedIndex!=1))
                    limits.Add(UiText("不显示后置电影黑边", "Post-grain cinematic bars are omitted"));
                if (duration<=0) limits.Add(UiText("时长未知，仅显示首帧", "Unknown duration: first frame only"));
                if (limits.Count>0) AppendLog("[GPU Preview] "+string.Join(" / ",limits)+Environment.NewLine);
            }
            // Reuse the already-tested grain-preview seek policy: a random,
            // safe timestamp for long or very short clips alike.
            double random = new Random(Guid.NewGuid().GetHashCode()).NextDouble();
            double seconds = NativeGrainPreviewForm.ChooseInitialSeconds(duration,random);
            if(hasAv1Grain && !string.IsNullOrEmpty(model))
            {
                var coverage=GrainTableCoverage.Read(model);
                if(coverage==null){FgsMessageBox.Show(this,UiText("无法读取颗粒表时间范围，请检查文件。","Cannot read grain-table coverage; check the file."));return;}
                seconds=coverage.Choose(duration,random);
                if(seconds<0){FgsMessageBox.Show(this,UiText("颗粒表与输入视频没有重叠时间范围。","The table and input video have no overlapping time range."));return;}
                // The live seek range must not offer times after the table ends.
                if(duration>0)duration=coverage.Limit(duration);
            }
            // Keep source pixels for a genuine 1:1 GPU inspection (up to the prototype limit).
            int width = expandPreview==null ? media.Width & ~1 : expandPreview.Width;
            int height = expandPreview==null ? media.Height & ~1 : expandPreview.Height;
            if (height < 2) height = 2;
            if (height > 8192 || width > 8192) {FgsMessageBox.Show(this,UiText("预览分辨率超出原型限制。","Preview dimensions exceed the prototype limit."));return;}

            string previewRoot = appRoot;
            string temporary = Path.Combine(Path.GetTempPath(),"FilmGrain_Studio","GpuPreview_"+Guid.NewGuid().ToString("N"));
            gpuAdvancedPreviewBusy = true;
            btnGpuAdvancedPreview.Enabled = false;
            btnGpuAdvancedPreview.Text = UiText("准备 GPU 预览…","Preparing GPU preview...");
            var worker = new Thread(delegate() {
                GpuAdvancedPreviewResult applied = null;
                string failure = "";
                string decodeTiming = "";
                try {
                    if (media.Identity != null) media.Identity.RequireCurrent();
                    Directory.CreateDirectory(temporary);
                    string table = model;
                    if (hasAv1Grain && table.Length == 0) {
                        table = Path.Combine(temporary,"preset.tbl");
                        File.WriteAllText(table,Av1GrainStrengthCore.PresetTable(presetName),new UTF8Encoding(false));
                    }
                    string fgsimNoise = "", fgsimShader = "";
                    if (fgsimMode) {
                        string reason;
                        if (!FgsimTextureCore.TryEnsureLocal(previewRoot,out fgsimNoise,out reason))
                            throw new InvalidOperationException(reason);
                        fgsimShader = Path.Combine(temporary,"fgsim.glsl");
                        WriteFgsimPreviewShader(previewRoot,fgsimShader);
                    }
                    string frame = Path.Combine(temporary,"frame.yuv");
                    string result = Path.Combine(temporary,"result.json");
                    string[] rateParts = (media.AvgFrameRate ?? "").Split('/');
                    int rateNum, rateDen;
                    bool validRate = rateParts.Length == 2 &&
                        int.TryParse(rateParts[0],NumberStyles.Integer,CultureInfo.InvariantCulture,out rateNum) &&
                        int.TryParse(rateParts[1],NumberStyles.Integer,CultureInfo.InvariantCulture,out rateDen) &&
                        rateNum > 0 && rateNum <= 1000000 && rateDen > 0 && rateDen <= 1000000 &&
                        (double)rateNum/rateDen >= 1 && (double)rateNum/rateDen <= 240;
                    string fps = validRate ? media.AvgFrameRate : "30/1";
                    string plateFrame = Path.Combine(temporary,"plate.yuv");
                    double plateCycle = plateMode ? ProbeGpuPlateSeekCycle(ffmpeg,platePath) : 0;
                    long bytes = (long)width*height*3;
                    var ffmpegLog = new StringBuilder();
                    var ffArgs = new List<string> {"-hide_banner","-v","error","-y"};
                    // Raw inputs without timestamps may discard every frame even at -ss 0.
                    if (seconds>0) ffArgs.AddRange(new[]{"-ss",seconds.ToString("0.######",CultureInfo.InvariantCulture)});
                    ffArgs.AddRange(new[]{"-i",input,"-map","0:v:0","-an","-sn","-dn","-frames:v","1","-vf",
                        (parity.Length==0?"":"bwdif=mode=send_frame:parity="+parity+":deint=all,")+
                        "scale="+width.ToString(CultureInfo.InvariantCulture)+":"+height.ToString(CultureInfo.InvariantCulture)+":flags=bicubic"+
                        (!media.IsHdr?"":fullRange?":in_range=full:out_range=full":":in_range=limited:out_range=limited")+",format=yuv420p10le",
                        "-f","rawvideo",frame});
                    if(!sdrPicture)ApplyExpandPreviewFilter(ffArgs,expandPreview);
                    string sdrFilter="",sdrDevice="";
                    if(sdrPicture) sdrFilter=PrepareHdrSdrBorderPreview(ffArgs,ffmpeg,input,media,borderTone,borderToneSettings,width,height,out sdrDevice,expandPreview,(av1Plate||!selectedBorder)?parity:"");
                    else if(pcSdrPreview && expandPreview==null) sdrFilter=ApplyPcSdrPreview(ffArgs,media,width,height,parity);
                    else if(sdr601Preview && expandPreview==null) sdrFilter=ApplySdr601OrDefaultPreview(ffArgs,media,width,height,parity);
                    // Start both independent FFmpeg decoders before waiting for
                    // either. Keep their own files, arguments and error buffers.
                    Thread plateWorker = null;
                    Exception plateFailure = null;
                    long plateDecodeMs = -1;
                    if (plateMode) {
                        plateWorker = new Thread(delegate() {
                            var plateWatch = Stopwatch.StartNew();
                            try {
                                var plateLog = new StringBuilder();
                                var plateArgs = new List<string> {"-hide_banner","-nostdin","-v","error","-y","-stream_loop","-1"};
                                double plateSeconds = plateCycle>0 ? seconds%plateCycle : seconds;
                                plateArgs.AddRange(new[]{"-ss",plateSeconds.ToString("0.######",CultureInfo.InvariantCulture),
                                    "-i",platePath,"-map","0:v:0","-an","-sn","-dn","-frames:v","1",
                                    "-vf","fps="+fps+","+(expandPreview!=null && expandPreview.PlateFilter.Length!=0 ?
                                        expandPreview.PlateFilter : "scale="+width.ToString(CultureInfo.InvariantCulture)+":"+
                                        height.ToString(CultureInfo.InvariantCulture)+":flags=bilinear,format=yuv420p10le"),
                                    "-f","rawvideo",plateFrame});
                                int plateRc = NativeLibraryTools.RunProcessEnvironment(ffmpeg,plateArgs,temporary,null,120000,
                                    CancellationToken.None,delegate(string line) {
                                        lock(plateLog) {if(plateLog.Length<12000) plateLog.AppendLine(line);}
                                    });
                                if (plateRc != 0 || !File.Exists(plateFrame) || new FileInfo(plateFrame).Length != bytes)
                                    throw new InvalidDataException("扫描颗粒抽帧失败："+plateLog);
                            } catch (Exception ex) {plateFailure=ex;}
                            finally {plateWatch.Stop();plateDecodeMs=plateWatch.ElapsedMilliseconds;}
                        });
                        plateWorker.IsBackground = true;
                    }
                    var pairWatch = Stopwatch.StartNew();
                    if (plateWorker != null) plateWorker.Start();
                    int rc = -1;
                    var videoWatch = Stopwatch.StartNew();
                    try {
                        rc = NativeLibraryTools.RunProcessEnvironment(ffmpeg,ffArgs,temporary,null,120000,CancellationToken.None,
                            delegate(string line) {lock(ffmpegLog) {if(ffmpegLog.Length<12000)ffmpegLog.AppendLine(line);} });
                    } finally {
                        videoWatch.Stop();
                        if (plateWorker != null) plateWorker.Join();
                        pairWatch.Stop();
                        decodeTiming = "[GPU Preview] 初次抽帧：视频 "+videoWatch.ElapsedMilliseconds+" ms，颗粒 "+
                            (plateMode?plateDecodeMs.ToString(CultureInfo.InvariantCulture)+" ms":"无")+
                            "，并行总耗时 "+pairWatch.ElapsedMilliseconds+" ms"+Environment.NewLine;
                    }
                    if (rc != 0) throw new InvalidOperationException("FFmpeg 抽帧失败："+ffmpegLog);
                    if (plateFailure != null) throw plateFailure;
                    if (!File.Exists(frame) || new FileInfo(frame).Length != bytes)
                        throw new InvalidDataException("抽帧大小不匹配，未启动 GPU 原型。");
                    if (media.Identity != null) media.Identity.RequireCurrent();

                    var args = new List<string> {frame,width.ToString(CultureInfo.InvariantCulture),height.ToString(CultureInfo.InvariantCulture),
                        hasAv1Grain?table:"-","10","0",seconds.ToString("0.######",CultureInfo.InvariantCulture)};
                    if (hasGrade)
                    {
                        var signal=ColorGradeCore.Signal(sdrPicture?null:media);
                        var transform=ColorGradeCore.Compose(ColorGrade.Parse(gradeRecipe),signal,initialLutOn?lut:"",initialLut);
                        string composed=Path.Combine(temporary,"grade.cube");
                        ColorGradeCore.WriteCube(composed,33,signal,transform);
                        args.Add(composed);
                    }
                    else if (hdrNormalized) {
                        string canonical=Path.Combine(temporary,"normalized.cube");
                        File.WriteAllText(canonical,hdrCanonical,Encoding.ASCII);
                        args.Add(canonical);
                    }
                    else if (hasLut) args.Add(lut);
                    if(hdrNormalized)args.AddRange(new[]{"--source-normalized-lut","1"});
                    args.AddRange(new[]{"--result",result,"--grain",initialGrain.ToString(CultureInfo.InvariantCulture),
                        "--lut",(hasGrade?100:initialLut).ToString(CultureInfo.InvariantCulture),"--grain-on",hasGrain && grainInitiallyEnabled?"1":"0",
                        "--lut-on",hasGrade||initialLutOn?"1":"0"});
                    if (hasGrade) args.AddRange(new[]{"--combined-grade","1"});
                    if (lang.Code!="zh-CN") args.AddRange(new[]{"--hint-en","1"});
                    if (newPixelMode) args.AddRange(new[]{"--pixel-mode",pixelMode});
                    if (fgsimMode) args.AddRange(new[]{"--fgsim-noise",fgsimNoise,"--fgsim-shader",fgsimShader});
                    if (digitalMode) args.AddRange(new[]{"--digital-noise",Path.Combine(temporary,"digital.yuv"),"--noise-ffmpeg",ffmpeg});
                    if (plateMode) args.AddRange(new[]{"--plate",platePath,"--plate-frame",plateFrame});
                    if (filmBorder) {
                        string borderRaw = Path.Combine(temporary,"film-border.rgba");
                        var geometry=expandPx>0?FilmBorderExpandCanvasCore.NaturalGeometry(width,height,
                            previewBorderChoice.ApertureWidth1080,previewBorderChoice.ApertureHeight1080):null;
                        string previewStock=geometry!=null?FilmBorderExpandCanvasCore.WriteTexture(borderAsset,
                            previewBorderChoice.ApertureWidth1080,previewBorderChoice.ApertureHeight1080,geometry,temporary):borderAsset;
                        var borderArgs = new List<string> {"-hide_banner","-nostdin","-v","error","-y",
                            "-i",previewStock,"-frames:v","1"};
                        if (media.IsHdr && hdrPreview) borderArgs.AddRange(new[]{"-vf",
                            "format=gbrap16le,zscale=matrixin=gbr:primariesin=709:transferin=iec61966-2-1:rangein=full"+
                            ":matrix=gbr:primaries=2020:transfer="+media.ColorTransfer+":range=full:npl=100:threads=1"});
                        borderArgs.AddRange(new[]{"-pix_fmt",media.IsHdr && hdrPreview?"rgba64le":"rgba","-f","rawvideo",borderRaw});
                        int borderRc = NativeLibraryTools.RunProcessEnvironment(ffmpeg,borderArgs,temporary,null,30000,CancellationToken.None,null);
                        long expectedBorderBytes=(geometry==null?1920L*1080:(long)geometry.CanvasWidth*geometry.CanvasHeight)*(media.IsHdr && hdrPreview?8:4);
                        if (borderRc != 0 || !File.Exists(borderRaw) || new FileInfo(borderRaw).Length != expectedBorderBytes)
                            throw new InvalidDataException("Film border texture decode failed.");
                        args.AddRange(new[]{"--film-border",borderRaw,"--film-border-mode",previewBorderChoice.Mode,
                            "--film-border-aperture-w",previewBorderChoice.ApertureWidth1080.ToString(CultureInfo.InvariantCulture),
                            "--film-border-aperture-h",previewBorderChoice.ApertureHeight1080.ToString(CultureInfo.InvariantCulture),
                            "--film-weave",previewBorderChoice.Weave?"1":"0",
                            "--film-motion-amp",FilmBorderMotionCore.Parse(config.Get(FilmBorderMotionCore.AmpKey),0,3).ToString("0.###",CultureInfo.InvariantCulture),
                            "--film-motion-speed",FilmBorderMotionCore.Parse(config.Get(FilmBorderMotionCore.SpeedKey),0.25,3).ToString("0.###",CultureInfo.InvariantCulture),
                            "--film-motion-frequency",FilmBorderMotionCore.Parse(config.Get(FilmBorderMotionCore.FrequencyKey),0.25,3).ToString("0.###",CultureInfo.InvariantCulture),
                            "--film-focus-x",FilmBorderFramingCore.N(FilmBorderFramingCore.Parse(config.Get(FilmBorderFramingCore.FocusXKey),0.5,0,1)),
                            "--film-focus-y",FilmBorderFramingCore.N(FilmBorderFramingCore.Parse(config.Get(FilmBorderFramingCore.FocusYKey),0.5,0,1)),
                            "--film-zoom",FilmBorderFramingCore.N(FilmBorderFramingCore.Parse(config.Get(FilmBorderFramingCore.ZoomKey),1,1,3))});
                        if (expandPx>0) AddExpandPreviewArguments(args,expandPreview,expandPx,!sdrPicture);
                    }
                    if (plateCycle>0) args.AddRange(new[]{"--plate-cycle",plateCycle.ToString("0.#########",CultureInfo.InvariantCulture)});
                    // grav1synth advances AV1 grain seeds per output frame. Use the
                    // probed nominal rate to reproduce its per-event seed sequence.
                    if (validRate || plateMode) args.AddRange(new[]{"--fps",fps});
                    if (duration>0) args.AddRange(new[]{"--video",input,"--ffmpeg",ffmpeg,
                        "--duration",Math.Min(86400,duration).ToString("0.######",CultureInfo.InvariantCulture)});
                    if (media.IsHdr && hdrPreview) args.AddRange(new[]{"--source-color",hdrSignal});
                    if (av1Plate && expandPx==0 && expandPreview!=null) {
                        if (sdrFilter.Length==0) AddPicturePreviewArguments(args,expandPreview.Filter,expandPreview.Device);
                        if (expandPreview.PlateFilter.Length!=0)
                            args.AddRange(new[]{"--picture-plate-filter",expandPreview.PlateFilter});
                    }
                    AddPicturePreviewArguments(args,sdrFilter,sdrDevice);
                    if (parity.Length>0) args.AddRange(new[]{"--deinterlace",parity});
                    string child = exe;
                    string runtime = null;
                    if (embeddedPreview) {
                        child = Path.Combine(temporary,"fgs_gpu_preview.exe");
                        runtime = exe.Length>0?Path.GetDirectoryName(exe):Path.Combine(appRoot,"GpuAdvancedPreview");
                        using (var payload = typeof(MainForm).Assembly.GetManifestResourceStream(HdrGpuPreviewResource))
                        using (var output = File.Create(child)) payload.CopyTo(output);
                    }
                    string frameTiming = RunGpuAdvancedPreviewProcess(child,args,runtime);
                    if (plateMode) decodeTiming += "[GPU Preview] Grain Plate 定位："+
                        (plateCycle>0 ? "ProRes 快速循环定位（周期 "+plateCycle.ToString("0.######",CultureInfo.InvariantCulture)+" s）" :
                            "普通循环定位（未满足快速路径条件）")+Environment.NewLine;
                    if (frameTiming.Length > 0) decodeTiming += frameTiming;
                    if (media.Identity != null) media.Identity.RequireCurrent();
                    if (File.Exists(result)) {
                        string json = File.ReadAllText(result,Encoding.UTF8);
                        applied = new JavaScriptSerializer().Deserialize<GpuAdvancedPreviewResult>(json);
                        if (applied == null || applied.Version != (newPixelMode?3:plateMode?2:1) ||
                            (newPixelMode && !string.Equals(applied.PixelMode,pixelMode,StringComparison.Ordinal)) ||
                            (fgsimMode && (applied.FgsimPreset < 0 || applied.FgsimPreset > 3)) ||
                            (digitalMode && (applied.GrainStrength < 15 || applied.GrainStrength > 100 || applied.GrainStrength%5!=0)) ||
                            (plateMode ? !string.Equals(applied.PixelMode,"PLATE",StringComparison.Ordinal) ||
                                (applied.PlateStrength < 0 || applied.PlateStrength > 100) :
                                applied.GrainStrength < 0 || applied.GrainStrength > 100) ||
                            applied.LutStrength < 0 || applied.LutStrength > 100 || (!hasGrain && applied.GrainEnabled) ||
                            (!hasLut && !hasGrade && applied.LutEnabled)) throw new InvalidDataException("GPU 回传参数无效。");
                    }
                } catch (Exception ex) {failure = ex.Message;}
                finally {
                    try {if(Directory.Exists(temporary))Directory.Delete(temporary,true);} catch {}
                    try {BeginInvoke((MethodInvoker)delegate {
                        gpuAdvancedPreviewBusy = false;
                        btnGpuAdvancedPreview.Enabled = true;
                        btnGpuAdvancedPreview.Text = UiText("高级预览调整…","Advanced GPU Preview...");
                        if (decodeTiming.Length > 0) AppendLog(decodeTiming);
                        if (failure.Length > 0) {
                            AppendLog("[GPU Preview] "+failure+Environment.NewLine);
                            FgsMessageBox.Show(this,failure,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
                        } else if (applied != null) {
                            if (independentFiles != originalIndependent || !string.Equals(GetPreviewVideoPath(),input,StringComparison.OrdinalIgnoreCase) ||
                                cmbCodec.SelectedIndex != originalCodec ||
                                config.Get(ColorGrade.ConfigKey)!=gradeRecipe ||
                                (hasGrain && (originalMode != (SvtSelected()?CurrentGrainMode()-3:CurrentGrainMode()) ||
                                    (plateMode && !string.Equals(selectedGrainPlatePath,platePath,StringComparison.OrdinalIgnoreCase)) ||
                                    (hasAv1Grain && originalMode==2 && !string.Equals(selectedAv1GrainTable,model,StringComparison.OrdinalIgnoreCase)) ||
                                    (hasAv1Grain && originalMode==0 && !string.Equals(formats[Math.Max(0,Math.Min(4,av1FormatIndex))]+
                                        (av1FormatIndex<3?stocks[Math.Max(0,Math.Min(3,av1StockIndex))]:""),originalPreset,StringComparison.Ordinal)))) ||
                                (hasLut && !string.Equals(selectedLutPath,lut,StringComparison.OrdinalIgnoreCase))) {
                                FgsMessageBox.Show(this,UiText("预览期间视频、颗粒或 LUT 已改变，本次结果未应用。","The video, grain mode or LUT changed; result discarded."));return;
                            }
                            string appliedGrain = "未更改";
                            if (newPixelMode) {
                                int value = fgsimMode ? applied.FgsimPreset : applied.GrainStrength/5;
                                if (trackFilmGrainStrength == null || value < trackFilmGrainStrength.Minimum ||
                                    value > trackFilmGrainStrength.Maximum) {
                                    FgsMessageBox.Show(this,UiText("颗粒控件已改变，本次结果未应用。",
                                        "Grain control changed; result discarded."));return;
                                }
                                trackFilmGrainStrength.Value = value;
                                chkGrainEnabled.Checked = applied.GrainEnabled;
                                appliedGrain = applied.GrainEnabled ? pixelMode+" "+lblFilmGrainValue.Text : "关闭";
                            } else if (plateMode) {
                                if (applied.GrainEnabled && applied.PlateStrength >= 1) {
                                    if (trackFilmGrainStrength == null || trackFilmGrainStrength.Minimum > applied.PlateStrength ||
                                        trackFilmGrainStrength.Maximum < applied.PlateStrength) {
                                        FgsMessageBox.Show(this,UiText("扫描颗粒控件已改变，本次结果未应用。",
                                            "Grain Plate control changed; result discarded."));return;
                                    }
                                    trackFilmGrainStrength.Value = applied.PlateStrength;
                                    chkGrainEnabled.Checked = true;
                                    appliedGrain = "Grain Plate "+applied.PlateStrength+"%";
                                } else {chkGrainEnabled.Checked = false;appliedGrain = "关闭";}
                            } else if (hasAv1Grain) {
                                if (applied.GrainEnabled && applied.GrainStrength > 0) {
                                    if (av1StrengthControl == null) {
                                        FgsMessageBox.Show(this,UiText("颗粒强度控件已改变，本次结果未应用。","Grain control changed; result discarded."));return;
                                    }
                                    av1StrengthControl.Value = applied.GrainStrength;
                                    chkGrainEnabled.Checked = true;
                                    appliedGrain = applied.GrainStrength+"%";
                                } else {chkGrainEnabled.Checked = false;appliedGrain = "关闭";}
                            }
                            if (hasLut && !hasGrade) {
                                trackLutStrength.Value = applied.LutStrength;
                                chkLut.Checked = applied.LutEnabled && applied.LutStrength > 0;
                                UpdateLutUi();
                            }
                            AppendLog("[GPU Preview] 已应用：颗粒 "+appliedGrain+
                                "，LUT "+(hasLut&&!hasGrade?(applied.LutEnabled?applied.LutStrength+"%":"关闭"):"未更改")+Environment.NewLine);
                        }
                    });} catch (InvalidOperationException) {}
                }
            });
            worker.IsBackground = true;
            worker.Start();
        }


        // Use the existing GPU preview renderer and controls in border-only mode.
        // Its own window previews HDR/PQ/HLG correctly, with 1:1 pan and frame seeking.
        private void OpenFilmBorderSettings()
        {
            if (gpuAdvancedPreviewBusy || filmBorderSettingsBusy) return;
            if (bridgeTaskCoordinator != null && bridgeTaskCoordinator.IsActive) {
                FgsMessageBox.Show(this, UiText("请等待当前编码结束。", "Wait for encoding to finish.")); return;
            }
            string input = GetPreviewVideoPath();
            MediaProbeInfo media;
            if (string.IsNullOrEmpty(input) || !mediaProbeCache.TryGetValue(input, out media)) {
                FgsMessageBox.Show(this, UiText("请先选择并探测一个视频。", "Select and probe a video first.")); return;
            }
            if (cmbCodec.SelectedIndex == 4 ||
                (cmbCodec.SelectedIndex == 2 && CpuCodec() == "SVT")) {
                FgsMessageBox.Show(this, UiText("AV1 视频边框编码尚未接入。", "AV1 video borders are not integrated.")); return;
            }
            bool borderHdrPreserved;string hdrError;
            if(!TryGetHdrColorPreview(media,out borderHdrPreserved,out hdrError)){FgsMessageBox.Show(this,hdrError);return;}
            bool sdrBorder=media.IsHdr && !borderHdrPreserved &&
                (FilmBorderEncodingCore.CanHdrSdrOverlay(media,chkInterpolation.Checked,FilmBorderExpandPx()) ||
                (cmbCodec.SelectedIndex==0&&FilmBorderEncodingCore.CanHdrSdrOverlay(media,chkInterpolation.Checked,0)) ||
                FilmBorderEncodingCore.CanHdrSdrExpand(media,chkInterpolation.Checked,FilmBorderExpandPx(),cmbCodec.SelectedIndex==1,IsGrainEnabled()&&(ParameterGrainSelected()||(CurrentGrainMode()!=1&&CurrentGrainMode()!=0))) || HdrSdrAiPlateExpandPreviewEligible(media)||Av1NormalizedPreviewEligible(media));
            if (media.IsHdr && !borderHdrPreserved && !sdrBorder) {
                FgsMessageBox.Show(this, UiText("HDR 转 SDR 边框要求逐行、不插帧及受支持的处理组合。",
                    "HDR-to-SDR requires a supported progressive border without interpolation.")); return;
            }
            string borderTone=HdrToneSettings.Normalize(config.Get("TONE_MAP_ALGO"));
            string borderToneSettings=config.Get(HdrToneSettings.Key(borderTone));
            bool full = media.ColorRange == "pc" || media.ColorRange == "jpeg" || (!media.IsHdr && G04cLutCore.RangeCode(media)=="pc");
            bool pcHdrBorder=borderHdrPreserved && (FilmBorderExpandPx()>0?
                FilmBorderEncodingCore.CanFullRangeHdrExpand(media,chkInterpolation.Checked,FilmBorderExpandPx(),cmbCodec.SelectedIndex==1,
                    IsGrainEnabled()&&(ParameterGrainSelected()||(CurrentGrainMode()!=0&&CurrentGrainMode()!=1))):
                FilmBorderEncodingCore.CanFullRangeHdrOverlay(media,chkInterpolation.Checked,0,cmbCodec.SelectedIndex==1,IsGrainEnabled()));
            bool pcSdrPreview=CanPcSdrPreview(media);
            bool sdr601Preview=CanSdr601OrDefaultPreview(media);
            bool colorOk = media.IsHdr
                ? (!full || sdrBorder || pcHdrBorder) && media.ColorPrimaries == "bt2020" && media.ColorSpace == "bt2020nc" &&
                    (media.ColorTransfer == "smpte2084" || media.ColorTransfer == "arib-std-b67")
                : FilmBorderExpandPx()>0?(FilmBorderEncodingCore.ExpandSdrColorEligible(media)||FilmBorderEncodingCore.ExpandSdr601ColorEligible(media)):
                    pcSdrPreview || sdr601Preview || (!full && (string.IsNullOrEmpty(media.ColorSpace) || media.ColorSpace == "bt709"));
            if (!colorOk || media.Width < 2 || media.Height < 2 ||
                media.Width > 8192 || media.Height > 8192) {
                FgsMessageBox.Show(this, UiText("当前素材的色彩格式或尺寸暂不支持边框 GPU 预览。",
                    "Source color format or size is not supported by this preview.")); return;
            }
            string asset = Path.Combine(appRoot, "Utils", "_FilmBorders", "cinema35_dark_1920x1080.png");
            string ffmpeg = Path.Combine(config.Get("FFMPEG_DIR"), "ffmpeg.exe");
            string exe = ResolveGpuAdvancedPreviewExecutable();
            if (!File.Exists(asset) || !File.Exists(ffmpeg) || exe.Length == 0) {
                FgsMessageBox.Show(this, UiText("胶片边框素材、FFmpeg 或 GPU 预览程序缺失。",
                    "Border asset, FFmpeg or GPU preview executable is missing.")); return;
            }
            int expandPx=FilmBorderExpandPx();
            ExpandPreviewPlan expandPreview=null;
            if(expandPx>0 && !TryExpandPreviewPlan(media,out expandPreview))return;
            LogSdrPreviewColor(media,pcSdrPreview,sdr601Preview,expandPreview!=null);
            string saved = borderPreviewPendingMode ?? config.Get("FILM_BORDER_MODE");
            FilmBorderChoice selectedChoice;string resolveError;
            string mode = FilmBorderCatalogCore.TryResolve(appRoot,saved,out selectedChoice,out resolveError) ? selectedChoice.Mode : "OFF";
            borderPreviewPendingMode=null;
            double amp=borderPreviewAmp ?? FilmBorderMotionCore.Parse(config.Get(FilmBorderMotionCore.AmpKey),0,3);
            double speed=borderPreviewSpeed ?? FilmBorderMotionCore.Parse(config.Get(FilmBorderMotionCore.SpeedKey),0.25,3);
            double frequency=borderPreviewFrequency ?? FilmBorderMotionCore.Parse(config.Get(FilmBorderMotionCore.FrequencyKey),0.25,3);
            double focusX=borderPreviewFocusX ?? FilmBorderFramingCore.Parse(config.Get(FilmBorderFramingCore.FocusXKey),0.5,0,1);
            double focusY=borderPreviewFocusY ?? FilmBorderFramingCore.Parse(config.Get(FilmBorderFramingCore.FocusYKey),0.5,0,1);
            double zoom=borderPreviewZoom ?? FilmBorderFramingCore.Parse(config.Get(FilmBorderFramingCore.ZoomKey),1,1,3);
            borderPreviewAmp=borderPreviewSpeed=borderPreviewFrequency=null;
            borderPreviewFocusX=borderPreviewFocusY=borderPreviewZoom=null;
            int codec = cmbCodec.SelectedIndex;
            bool independent = independentFiles;
            string work = Path.Combine(Path.GetTempPath(), "FilmGrain_Studio",
                "FilmBorder_" + Guid.NewGuid().ToString("N"));
            gpuAdvancedPreviewBusy = filmBorderSettingsBusy = true;
            btnFilmBorder.Enabled = false;
            btnGpuAdvancedPreview.Enabled = false;
            var worker = new Thread(delegate() {
                string error = "", selected = null, action = null;
                byte[] appliedSnapshot=null;
                double resultAmp=amp,resultSpeed=speed,resultFrequency=frequency;
                 double resultFocusX=focusX,resultFocusY=focusY,resultZoom=zoom;
                try {
                    if (media.Identity != null) media.Identity.RequireCurrent();
                    Directory.CreateDirectory(work);
                    double duration;
                    if (!double.TryParse(media.Duration, NumberStyles.Float, CultureInfo.InvariantCulture, out duration) ||
                        double.IsNaN(duration) || double.IsInfinity(duration) || duration < 0) duration = 0;
                    double seconds = duration > 0 ? NativeGrainPreviewForm.ChooseInitialSeconds(duration, 0.5) : 0;
                    int width = expandPreview==null ? media.Width & ~1 : expandPreview.Width;
                    int height = expandPreview==null ? media.Height & ~1 : expandPreview.Height;
                    string frame = Path.Combine(work, "frame.yuv");
                    string result = Path.Combine(work, "settings.json");
                    string snapshot = Path.Combine(work, "border-snapshot.bmp");
                    string parity = media.IsInterlaced
                        ? SharedHdrPreprocessCore.ResolveDeinterlaceParity("parity=auto", media).Substring("parity=".Length)
                        : "";
                    string filter = (parity.Length > 0 ? "bwdif=mode=send_frame:parity="+parity+":deint=all," : "") +
                        "scale="+width+":"+height+":flags=bicubic" +
                        (media.IsHdr?(pcHdrBorder?":in_range=full:out_range=full":":in_range=limited:out_range=limited"):"") + ",format=yuv420p10le";
                    var fargs = new List<string> { "-hide_banner", "-nostdin", "-v", "error", "-y",
                        "-ss", seconds.ToString("0.######",CultureInfo.InvariantCulture), "-i", input,
                        "-map", "0:v:0", "-an", "-sn", "-dn", "-frames:v", "1", "-vf", filter,
                        "-f", "rawvideo", frame };
                    if(!sdrBorder)ApplyExpandPreviewFilter(fargs,expandPreview);
                    string sdrFilter="",sdrDevice="";
                    if(sdrBorder) sdrFilter=PrepareHdrSdrBorderPreview(fargs,ffmpeg,input,media,borderTone,borderToneSettings,width,height,out sdrDevice,expandPreview);
                    else if(pcSdrPreview && expandPreview==null) sdrFilter=ApplyPcSdrPreview(fargs,media,width,height,parity);
                    else if(sdr601Preview && expandPreview==null) sdrFilter=ApplySdr601OrDefaultPreview(fargs,media,width,height,parity);
                    var decodeLog=new StringBuilder();
                    int rc=NativeLibraryTools.RunProcessEnvironment(ffmpeg,fargs,work,null,120000,CancellationToken.None,
                        delegate(string line) { lock(decodeLog) { if(decodeLog.Length<4000)decodeLog.AppendLine(line); } });
                    long expectedBytes=(long)width*height*3;
                    long actualBytes=File.Exists(frame)?new FileInfo(frame).Length:0;
                    if(rc!=0 || actualBytes!=expectedBytes)
                        throw new InvalidDataException("胶片边框预览抽帧失败。FFmpeg="+rc+
                            " / "+width+"x"+height+" / bytes="+actualBytes+"/"+expectedBytes+
                            (decodeLog.Length>0?Environment.NewLine+decodeLog.ToString().TrimEnd():""));
                    string choices = FilmBorderCatalogCore.CreatePreviewChoices(appRoot,ffmpeg,work,
                        media.IsHdr && borderHdrPreserved,media.ColorTransfer,CancellationToken.None,expandPx>0,width,height);
                    var args=new List<string>{frame,width.ToString(CultureInfo.InvariantCulture),
                        height.ToString(CultureInfo.InvariantCulture),"-","10","0",
                        seconds.ToString("0.######",CultureInfo.InvariantCulture),
                        "--result",result,"--border-snapshot",snapshot,"--grain","0","--grain-on","0","--lut-on","0",
                        "--film-border",asset,"--film-border-settings","1","--film-border-mode",mode,
                        "--film-motion-amp",amp.ToString("0.###",CultureInfo.InvariantCulture),
                        "--film-motion-speed",speed.ToString("0.###",CultureInfo.InvariantCulture),
                        "--film-motion-frequency",frequency.ToString("0.###",CultureInfo.InvariantCulture),
                         "--film-focus-x",FilmBorderFramingCore.N(focusX),
                         "--film-focus-y",FilmBorderFramingCore.N(focusY),
                         "--film-zoom",FilmBorderFramingCore.N(zoom),
                         "--border-choices-file",choices};
                    AddExpandPreviewArguments(args,expandPreview,expandPx,!sdrBorder);
                    if(duration>0)args.AddRange(new[]{"--video",input,"--ffmpeg",ffmpeg,"--duration",
                        Math.Min(86400,duration).ToString("0.######",CultureInfo.InvariantCulture)});
                    string[] previewRate=(media.AvgFrameRate??"").Split('/');int rateNum,rateDen;
                    if(previewRate.Length==2&&int.TryParse(previewRate[0],NumberStyles.Integer,CultureInfo.InvariantCulture,out rateNum)&&
                        int.TryParse(previewRate[1],NumberStyles.Integer,CultureInfo.InvariantCulture,out rateDen)&&
                        rateNum>0&&rateNum<=1000000&&rateDen>0&&rateDen<=1000000&&(double)rateNum/rateDen>=1&&(double)rateNum/rateDen<=240)
                        args.AddRange(new[]{"--fps",media.AvgFrameRate});
                    AddPicturePreviewArguments(args,sdrFilter,sdrDevice);
                    if(media.IsHdr && borderHdrPreserved)args.AddRange(new[]{"--source-color",
                        (media.ColorTransfer=="smpte2084"?"pq":"hlg")+(pcHdrBorder?"-full":"")});
                    if(parity.Length>0)args.AddRange(new[]{"--deinterlace",parity});
                    RunGpuAdvancedPreviewProcess(exe,args,null);
                    if(File.Exists(result)) {
                        var applied=new JavaScriptSerializer().Deserialize<GpuAdvancedPreviewResult>(
                            File.ReadAllText(result,Encoding.UTF8));
                        FilmBorderChoice resolved;string why="";
                        if(applied==null || applied.Version!=5 ||
                           !FilmBorderCatalogCore.TryResolve(appRoot,applied.FilmBorderMode,out resolved,out why))
                            throw new InvalidDataException("边框模式回传无效："+why);
                        selected=resolved.Mode;
                        action=applied.Action??"APPLY";
                        resultAmp=applied.MotionAmplitude;
                        resultSpeed=applied.MotionSpeed;
                        resultFrequency=applied.MotionFrequency;
                         resultFocusX=applied.FocusX;
                         resultFocusY=applied.FocusY;
                         resultZoom=applied.Zoom;
                         if(resultFocusX<0 || resultFocusX>1 || resultFocusY<0 || resultFocusY>1 ||
                             resultZoom<1 || resultZoom>3 ||
                             double.IsNaN(resultFocusX) || double.IsNaN(resultFocusY) || double.IsNaN(resultZoom) ||
                             double.IsInfinity(resultFocusX) || double.IsInfinity(resultFocusY) || double.IsInfinity(resultZoom))
                             throw new InvalidDataException("画面构图参数无效。");
                         if(resultAmp<0 || resultAmp>3 || resultSpeed<0.25 || resultSpeed>3 ||
                            resultFrequency<0.25 || resultFrequency>3 ||
                            double.IsNaN(resultAmp) || double.IsNaN(resultSpeed) || double.IsNaN(resultFrequency))
                            throw new InvalidDataException("投影运动参数无效。");
                        if(action=="APPLY" && selected!=FilmBorderCatalogCore.Off) {
                            try {
                                if(File.Exists(snapshot) && new FileInfo(snapshot).Length<=480L*270*4+1024)
                                    appliedSnapshot=File.ReadAllBytes(snapshot);
                            } catch(IOException) {} catch(UnauthorizedAccessException) {}
                        }
                    }
                } catch(Exception ex){error=ex.Message;}
                finally {
                    try {if(Directory.Exists(work))Directory.Delete(work,true);}catch {}
                    try {BeginInvoke((MethodInvoker)delegate {
                        gpuAdvancedPreviewBusy=filmBorderSettingsBusy=false;
                        UpdateFilmBorderButton();
                        btnGpuAdvancedPreview.Enabled=true;
                        if(error.Length>0) {
                            AppendLog("[Film Border] "+error+Environment.NewLine);
                            FgsMessageBox.Show(this,error,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
                        } else if(selected!=null) {
                            if(action=="IMPORT" || action=="DELETE" || action=="EDIT" || action=="REBUILD") {
                                borderPreviewAmp=resultAmp;
                                borderPreviewSpeed=resultSpeed;
                                borderPreviewFrequency=resultFrequency;
                                 borderPreviewFocusX=resultFocusX;
                                 borderPreviewFocusY=resultFocusY;
                                 borderPreviewZoom=resultZoom;
                             }
                             if(action=="REBUILD") {
                                try {
                                    FilmBorderCatalogCore.RebuildPreviewThumbnails(appRoot);
                                    borderPreviewPendingMode=selected;
                                    OpenFilmBorderSettings();
                                } catch(Exception ex) {
                                    FgsMessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
                                }
                                return;
                             }
                             if(action=="EDIT") {
                                borderPreviewPendingMode=selected;
                                EditClassicFilmText();
                                return;
                            }
                            if(action=="IMPORT") {
                                ImportFilmBorderFromPreview();
                                return;
                            }
                            if(action=="DELETE") {
                                DeleteFilmBorderFromPreview(selected);
                                return;
                            }
                            if(action!="APPLY")return;
                            if((bridgeTaskCoordinator!=null && bridgeTaskCoordinator.IsActive) ||
                               independentFiles!=independent || cmbCodec.SelectedIndex!=codec ||
                               !string.Equals(GetPreviewVideoPath(),input,StringComparison.OrdinalIgnoreCase)){
                                FgsMessageBox.Show(this,UiText("预览期间视频或任务已变化，未应用。",
                                    "Video or task changed during preview; no changes applied."));
                                return;
                            }
                            try {
                                config.Save(new Dictionary<string,string> {
                                    {"FILM_BORDER_MODE",selected},
                                    {FilmBorderMotionCore.AmpKey,resultAmp.ToString("0.###",CultureInfo.InvariantCulture)},
                                    {FilmBorderMotionCore.SpeedKey,resultSpeed.ToString("0.###",CultureInfo.InvariantCulture)},
                                    {FilmBorderMotionCore.FrequencyKey,resultFrequency.ToString("0.###",CultureInfo.InvariantCulture)},
                                     {FilmBorderFramingCore.FocusXKey,FilmBorderFramingCore.N(resultFocusX)},
                                     {FilmBorderFramingCore.FocusYKey,FilmBorderFramingCore.N(resultFocusY)},
                                     {FilmBorderFramingCore.ZoomKey,FilmBorderFramingCore.N(resultZoom)}
                                 });
                                compactBorderSnapshotKey=null;
                                compactBorderThumbnailKey=null;
                                UpdateFilmBorderButton();
                                InstallCompactBorderSnapshot(appliedSnapshot,input,selected);
                                AppendLog("[Film Border] "+selected+Environment.NewLine);
                                UpdateBitrateDisplays();
                                UpdateHdrRouteStatus(GetSelectedMediaInfo());
                            } catch(Exception ex){FgsMessageBox.Show(this,ex.Message);}
                        }
                    });}catch(InvalidOperationException){}
                }
            });
            worker.IsBackground=true;
            worker.Start();
        }

        private void UpdateFilmBorderButton()
        {
            if(btnFilmBorder==null)return;
            // Preserve the saved border while viewing an AV1-only encoder.
            bool nvencAv1=cmbCodec!=null&&cmbCodec.SelectedIndex==0;
            bool svtAv1=cmbCodec!=null&&cmbCodec.SelectedIndex==2&&CpuCodec()=="SVT";
            bool av1Copy=cmbCodec!=null&&cmbCodec.SelectedIndex==4;
            if(svtAv1||av1Copy)
            {
                SetEffectButtonState(btnFilmBorder,false);
                btnFilmBorder.Text=svtAv1?UiText("边框（SVT-AV1 暂时未开放）","Film Border (unavailable on SVT-AV1)"):UiText("边框（AV1 暂时未开放）","Film Border (unavailable on AV1)");
                lutToolTip.SetToolTip(btnFilmBorder,btnFilmBorder.Text);
                btnFilmBorder.Enabled=false;
                UpdateCompactBorderThumbnail(null,false);
                return;
            }
            string mode=config.Get("FILM_BORDER_MODE");
            FilmBorderChoice choice;string error;
            bool active=FilmBorderCatalogCore.TryResolve(appRoot,mode,out choice,out error) &&
                choice.Mode!=FilmBorderCatalogCore.Off;
            int expandPx=FilmBorderExpandPx();
            btnFilmBorder.Text=active
                ? (expandPx>0?UiText("自然外扩 · ","Natural expand · "):UiText("添加边框 · ","Film Border · "))+choice.Label
                : (expandPx>0?UiText("添加外扩边框","Add expanded border"):UiText("添加边框", "Film Border"));
            MediaProbeInfo expandMedia=GetSelectedMediaInfo();
            ExpandPreviewPlan preview;
            FilmBorderExpandGeometry expandGeometry=active && expandPx>0 && expandMedia!=null &&
                TryExpandPreviewPlan(expandMedia,out preview,false)?TryNaturalBorderGeometry(preview.Width,preview.Height,choice):null;
            if(expandGeometry!=null)
                lutToolTip.SetToolTip(btnFilmBorder,UiText("外扩画布：","Expanded canvas: ")+
                    expandGeometry.CanvasWidth+"×"+expandGeometry.CanvasHeight+
                    UiText("；厚度按素材比例自动决定。","; thickness follows stock proportions."));
            else
                lutToolTip.SetToolTip(btnFilmBorder,UiText("左键：打开边框预览；右键：合成模式或清空。","Left-click: border preview; right-click: composition or clear."));
            if(nvencAv1)lutToolTip.SetToolTip(btnFilmBorder,lutToolTip.GetToolTip(btnFilmBorder)+Environment.NewLine+UiText("AV1 元数据颗粒在解码时覆盖整帧（含边框）。","AV1 metadata grain covers the entire decoded canvas, including the border."));
            SetEffectButtonState(btnFilmBorder,active);
            btnFilmBorder.Enabled=!(gpuAdvancedPreviewBusy||filmBorderSettingsBusy);
            UpdateCompactBorderThumbnail(active?choice:null,true);
        }

        private string CompactBorderSnapshotIdentity(string input,string mode,string stockKey)
        {
            return string.Join("|",new[]{input??"",mode??"",stockKey??"",
                config.Get(FilmBorderExpandCanvasCore.ThicknessKey),
                config.Get(FilmBorderMotionCore.AmpKey),config.Get(FilmBorderMotionCore.SpeedKey),
                config.Get(FilmBorderMotionCore.FrequencyKey),config.Get(FilmBorderFramingCore.FocusXKey),
                config.Get(FilmBorderFramingCore.FocusYKey),config.Get(FilmBorderFramingCore.ZoomKey)});
        }

        private void InstallCompactBorderSnapshot(byte[] data,string input,string mode)
        {
            if(data==null||data.Length==0||picCompactBorder==null||picCompactBorder.IsDisposed||
               mode==FilmBorderCatalogCore.Off||!string.Equals(input,GetPreviewVideoPath(),StringComparison.OrdinalIgnoreCase))return;
            try {
                using(var stream=new MemoryStream(data,false))
                using(var source=new Bitmap(stream)) {
                    if(source.Width<1||source.Height<1||source.Width>480||source.Height>270)return;
                    Image next=new Bitmap(source),old=picCompactBorder.Image;
                    picCompactBorder.Image=next;
                    if(old!=null)old.Dispose();
                    compactBorderSnapshotKey=CompactBorderSnapshotIdentity(input,mode,compactBorderThumbnailKey);
                    lblCompactBorder.Text=UiText("实际视频边框预览","Video border preview");
                    lutToolTip.SetToolTip(picCompactBorder,UiText("上次确定的实际合成帧；点击重新预览。","Last applied video composite; click to preview again."));
                }
            } catch(ArgumentException) {} catch(IOException) {} catch(OutOfMemoryException) {}
        }

        // Fall back to the existing stock thumbnail until an actual video
        // preview is applied. Never decode another frame here.
        private void UpdateCompactBorderThumbnail(FilmBorderChoice choice,bool available)
        {
            if(picCompactBorder==null||picCompactBorder.IsDisposed||lblCompactBorder==null)return;
            string key="",thumb="";
            if(compactBorderSnapshotKey!=null) {
                string currentKey="";
                if(choice!=null&&available) {
                    try { currentKey=choice.PngPath+"|"+File.GetLastWriteTimeUtc(choice.PngPath).Ticks.ToString(CultureInfo.InvariantCulture); }
                    catch(IOException) {} catch(UnauthorizedAccessException) {} catch(ArgumentException) {}
                }
                if(choice!=null&&available&&picCompactBorder.Image!=null&&
                    compactBorderSnapshotKey==CompactBorderSnapshotIdentity(GetPreviewVideoPath(),choice.Mode,currentKey))return;
                compactBorderSnapshotKey=null;compactBorderThumbnailKey=null;
            }
            if(choice!=null&&available) {
                try {
                    key=choice.PngPath+"|"+File.GetLastWriteTimeUtc(choice.PngPath).Ticks.ToString(CultureInfo.InvariantCulture);
                    if(!string.Equals(key,compactBorderThumbnailKey,StringComparison.OrdinalIgnoreCase)||picCompactBorder.Image==null)
                        thumb=FilmBorderCatalogCore.EnsurePreviewThumbnail(appRoot,choice);
                } catch(IOException) {} catch(UnauthorizedAccessException) {} catch(ArgumentException) {}
            }
            if(!string.Equals(key,compactBorderThumbnailKey,StringComparison.OrdinalIgnoreCase)||(key.Length>0&&picCompactBorder.Image==null)) {
                Image next=null;
                if(!string.IsNullOrEmpty(thumb)) {
                    try {
                        // Clone the cache image, so native gallery refresh/import
                        // can replace its BMP without a held file lock.
                        using(var source=new Bitmap(thumb))next=new Bitmap(source);
                    } catch(IOException) {} catch(UnauthorizedAccessException) {} catch(ArgumentException) {} catch(OutOfMemoryException) {}
                }
                Image old=picCompactBorder.Image;picCompactBorder.Image=next;
                if(old!=null)old.Dispose();
                compactBorderThumbnailKey=key;
            }
            lblCompactBorder.Text=!available?UiText("当前编码不支持边框","Border unavailable for current codec"):
                choice==null?UiText("未选择边框","No border selected"):
                picCompactBorder.Image==null?UiText("边框预览不可用","Border preview unavailable"):
                UiText("边框素材预览","Border stock preview");
            lutToolTip.SetToolTip(picCompactBorder,available?
                UiText("点击打开边框设置。此图仅预览边框素材，不代表最终输出。","Click to open border settings. Stock preview only, not final output."):
                lblCompactBorder.Text);
        }

        private static FilmBorderExpandGeometry TryNaturalBorderGeometry(int width,int height,FilmBorderChoice choice)
        {
            if(choice==null || choice.Mode==FilmBorderCatalogCore.Off)return null;
            try {return FilmBorderExpandCanvasCore.NaturalGeometry(width,height,choice.ApertureWidth1080,choice.ApertureHeight1080);}
            catch(ArgumentException){return null;}
        }

        private int FilmBorderExpandPx()
        {
            int pixels;
            return FilmBorderExpandCanvasCore.TryParseThickness(config.Get(FilmBorderExpandCanvasCore.ThicknessKey),out pixels) && pixels>0?
                FilmBorderExpandCanvasCore.DefaultThickness:0;
        }

        private sealed class ExpandPreviewPlan
        {
            internal int Width,Height,SarNum,SarDen;
            internal string Filter="",Device="",PlateFilter="";
        }

        // Tone mapping is independent of border compositing. Only a selected
        // border needs its combination-specific admission; plain SDR pictures
        // use the same production tone mapper for first frame and every seek.
        private static bool UseHdrSdrPreviewPicture(MediaProbeInfo media,bool preserve,bool selectedBorder,
            bool filmBorder,bool sdrBorder,bool normalized,bool av1Plate)
        {
            return media!=null && media.IsHdr && !preserve &&
                (!selectedBorder || (filmBorder&&sdrBorder) || normalized || av1Plate);
        }

        // Reuse the production tone mapper, including its existing capability decision.
        // The native viewer already accepts these same picture arguments for every seek.
        private static string PrepareHdrSdrBorderPreview(List<string> args,string ffmpeg,string input,MediaProbeInfo media,
            string tone,string settings,int width,int height,out string device,ExpandPreviewPlan expand=null,string parity="")
        {
            var hdr=SharedHdrPreprocessCore.BuildTunedToSdr(input,"-",media,tone,false,parity.Length==0?"":"bwdif=mode=send_frame:parity="+parity+":deint=all,",settings);
            string notice;
            var selected=SharedHdrPreprocessCore.SelectTunedAutomatic(ffmpeg,hdr,tone,out notice,settings:settings);
            return ApplyHdrSdrBorderPreviewPicture(args,selected,width,height,out device,expand);
        }

        private static string ApplyHdrSdrBorderPreview(List<string> args,IList<string> selected,int width,int height,out string device)
        {return ApplyHdrSdrBorderPreviewPicture(args,selected,width,height,out device,null);}

        private static string ApplyHdrSdrBorderPreviewPicture(List<string> args,IList<string> selected,int width,int height,out string device,ExpandPreviewPlan expand)
        {
            int vf=-1,init=-1;
            for(int i=0;i<selected.Count-1;i++) {
                if(selected[i]=="-vf")vf=i;
                if(selected[i]=="-init_hw_device")init=i;
            }
            if(vf<0 || !selected[vf+1].Contains("setparams=range=tv:color_primaries=bt709:color_trc=bt709:colorspace=bt709"))
                throw new InvalidOperationException("HDR to SDR preview filter is missing the production SDR output signal.");
            string filter=expand!=null && expand.Filter.Length!=0?selected[vf+1]+","+expand.Filter:
                selected[vf+1]+",scale="+width.ToString(CultureInfo.InvariantCulture)+":"+
                height.ToString(CultureInfo.InvariantCulture)+":flags=bicubic:in_range=tv:out_range=tv,format=yuv420p10le";
            device="";
            if(init>=0) {
                string spec=selected[init+1];
                if(!spec.StartsWith("vulkan=hdrvk:",StringComparison.Ordinal))
                    throw new InvalidOperationException("Unexpected HDR preview Vulkan device.");
                device="vulkan=vk:"+spec.Substring("vulkan=hdrvk:".Length);
            }
            else if(expand!=null)device=expand.Device;
            if(device.Length!=0)args.InsertRange(0,new[]{"-init_hw_device",device,"-filter_hw_device","vk"});
            int at=args.IndexOf("-vf");
            if(at<0||at+1>=args.Count)throw new InvalidOperationException("Preview filter argument missing.");
            args[at+1]=filter;
            return filter;
        }

        // Like Expand Canvas and HDR->SDR preview, feed the existing native SDR
        // viewer actual limited-range samples. This is display-only and never
        // changes the encoding graph or the selected border/AI configuration.
        private static bool CanPcSdrPreview(MediaProbeInfo media)
        {
            return media!=null && FilmBorderEncodingCore.ExpandSdrColorEligible(media) &&
                G04cLutCore.RangeCode(media)=="pc" &&
                (media.PixelFormat=="yuv420p" || media.PixelFormat=="yuvj420p" || media.PixelFormat=="yuv420p10le");
        }

        private static string ApplyPcSdrPreview(List<string> args,MediaProbeInfo media,int width,int height,string parity)
        {
            if(!CanPcSdrPreview(media))throw new ArgumentException("Unsupported PC SDR preview source.");
            string filter=G04cLutCore.SignalFor(media)+","+
                (String.IsNullOrEmpty(parity)?"":"bwdif=mode=send_frame:parity="+parity+":deint=all,")+
                "zscale=w="+width.ToString(CultureInfo.InvariantCulture)+":h="+height.ToString(CultureInfo.InvariantCulture)+
                ":filter=bicubic:rangein=full:range=limited:matrixin=709:matrix=709,format=yuv420p10le,setparams=range=tv:color_primaries=bt709:color_trc=bt709:colorspace=bt709";
            int at=args.IndexOf("-vf");
            if(at<0||at+1>=args.Count)throw new InvalidOperationException("Preview filter argument missing.");
            args[at+1]=filter;
            return filter;
        }

        // E02: independently interpret actual source tags; never infer from dimensions.
        private static bool MissingSdrPreviewTag(string value)
        {
            return String.IsNullOrEmpty(value)||value=="unknown"||value=="unspecified";
        }

        private static string SdrPreviewTag(string value)
        {
            return MissingSdrPreviewTag(value)?"bt709":value;
        }

        private static bool CanSdr601OrDefaultPreview(MediaProbeInfo media)
        {
            if(media==null || media.IsHdr)return false;
            string matrix=SdrPreviewTag(media.ColorSpace),primaries=SdrPreviewTag(media.ColorPrimaries),
                transfer=SdrPreviewTag(media.ColorTransfer);
            if((matrix!="bt709" && matrix!="bt470bg" && matrix!="smpte170m") ||
               (primaries!="bt709" && primaries!="bt470bg" && primaries!="smpte170m" && primaries!="bt470m") ||
               (transfer!="bt709" && transfer!="bt470bg" && transfer!="smpte170m" && transfer!="bt470m"))return false;
            if(!G04cLutCore.HasDefaults(media) && matrix=="bt709" && primaries=="bt709" && transfer=="bt709")return false;
            if(!MissingSdrPreviewTag(media.ColorRange) && media.ColorRange!="pc" && media.ColorRange!="tv")return false;
            string pix=media.PixelFormat??"";
            if(pix.StartsWith("yuvj",StringComparison.Ordinal) && G04cLutCore.RangeCode(media)!="pc")return false;
            switch(pix)
            {
                case "yuv420p": case "yuvj420p": case "yuv420p10le": case "yuv420p12le":
                case "yuv422p": case "yuvj422p": case "yuv422p10le": case "yuv422p12le":
                case "yuv444p": case "yuvj444p": case "yuv444p10le": case "yuv444p12le":
                case "nv12": case "p010le": case "yuyv422": return true;
                default: return false;
            }
        }

        private static string ApplySdr601OrDefaultPreview(List<string> args,MediaProbeInfo media,int width,int height,string parity)
        {
            if(!CanSdr601OrDefaultPreview(media))throw new ArgumentException("Unsupported SDR preview signal.");
            string matrix=SdrPreviewTag(media.ColorSpace),primaries=SdrPreviewTag(media.ColorPrimaries),
                transfer=SdrPreviewTag(media.ColorTransfer),levels=G04cLutCore.RangeCode(media)=="pc"?"full":"limited";
            string filter="setparams=range="+levels+":color_primaries="+primaries+":color_trc="+transfer+":colorspace="+matrix+","+
                (String.IsNullOrEmpty(parity)?"":"bwdif=mode=send_frame:parity="+parity+":deint=all,")+
                "zscale=w="+width.ToString(CultureInfo.InvariantCulture)+":h="+height.ToString(CultureInfo.InvariantCulture)+
                ":filter=bicubic:rangein="+levels+":range=limited:matrixin="+matrix+":matrix=709:primariesin="+primaries+
                ":primaries=709:transferin="+transfer+":transfer=709,format=yuv420p10le,setparams=range=tv:color_primaries=bt709:color_trc=bt709:colorspace=bt709";
            int at=args.IndexOf("-vf");
            if(at<0||at+1>=args.Count)throw new InvalidOperationException("Preview filter argument missing.");
            args[at+1]=filter;
            return filter;
        }

        private void LogSdrPreviewColor(MediaProbeInfo media,bool pcSdrPreview,bool sdr601Preview,bool expand)
        {
            if(media==null || media.IsHdr)return;
            if(pcSdrPreview || sdr601Preview || expand)
            {
                string defaults=G04cLutCore.DefaultsDiagnostic(media);
                if(defaults.Length>0)AppendLog(defaults+Environment.NewLine);
            }
            if(sdr601Preview && !pcSdrPreview && !expand)
                AppendLog("[RL-R02l] SDR preview "+G04cLutCore.RangeCode(media)+" "+SdrPreviewTag(media.ColorSpace)+"/"+
                    SdrPreviewTag(media.ColorPrimaries)+"/"+SdrPreviewTag(media.ColorTransfer)+" -> BT.709 TV P10 (initial/seek; preview only)."+Environment.NewLine);
        }

        private static void AddPicturePreviewArguments(List<string> args,string filter,string device)
        {
            if(filter.Length!=0)args.AddRange(new[]{"--picture-filter",filter});
            if(device.Length!=0)args.AddRange(new[]{"--picture-device",device});
        }

        private static void ApplyExpandPreviewFilter(List<string> args,ExpandPreviewPlan plan)
        {
            if(plan==null || plan.Filter.Length==0)return;
            args[args.IndexOf("-vf")+1]=plan.Filter;
            if(plan.Device.Length!=0)
                args.InsertRange(0,new[]{"-init_hw_device",plan.Device,"-filter_hw_device","vk"});
        }

        private static void AddExpandPreviewArguments(List<string> args,ExpandPreviewPlan plan,int pixels,bool picture=true)
        {
            if(plan==null)return;
            args.AddRange(new[]{"--film-expand-px",pixels.ToString(CultureInfo.InvariantCulture),
                "--film-expand-sar",(plan.SarNum/(double)plan.SarDen).ToString("0.########",CultureInfo.InvariantCulture)});
            if(picture&&plan.Filter.Length!=0)args.AddRange(new[]{"--picture-filter",plan.Filter});
            if(picture&&plan.Device.Length!=0)args.AddRange(new[]{"--picture-device",plan.Device});
            if(plan.PlateFilter.Length!=0)args.AddRange(new[]{"--picture-plate-filter",plan.PlateFilter});
        }

        // Standalone HDR LUT: keep the native display renderer and bind the same
        // canonical LUT to the source frame, before display conversion.
        private bool TryAv1HdrNormalizedLiveLut(MediaProbeInfo media,out string cube)
        {
            cube="";
            if(media==null||!media.IsHdr||cmbCodec==null||cmbCodec.SelectedIndex!=0||
                !hardwareCapsReady||!IsLutEffectEnabled()||IsGrainEnabled())return false;
            string error;
            var state=BuildBridgeEnvironment(out error);
            if(state==null||ResizeCore.Enabled(state)||state.ContainsKey(ColorGradeCore.OriginalLutKey)||
                !NativeAv1Core.NormalizedLutEncodePictureEligible(appRoot,media,hardwareCaps,state))return false;
            return G04cLutCore.TryCanonicalCube(selectedLutPath,100,out cube);
        }

        private bool Av1NormalizedPreviewEligible(MediaProbeInfo media)
        {
            if(cmbCodec==null||cmbCodec.SelectedIndex!=0||!hardwareCapsReady||!IsLutEffectEnabled())return false;
            string error,cube;
            var state=BuildBridgeEnvironment(out error);
            return state!=null&&NativeAv1Core.NormalizedLutPictureEligible(appRoot,media,hardwareCaps,state)&&
                G04cLutCore.TryCanonicalCube(selectedLutPath,100,out cube);
        }

        // Still-frame/seek preview uses the completed SDR picture as before; no claim of temporal playback.
        private bool HdrSdrAiPlateExpandPreviewEligible(MediaProbeInfo media)
        {
            if(media==null||!media.IsHdr||!chkInterpolation.Checked||FilmBorderExpandPx()<=0)return false;
            string error,cube;
            var state=BuildBridgeEnvironment(out error);
            return state!=null&&G04cLutCore.HdrSdrAiPlateExpandTransportEligible(media,hardwareCaps,state)&&
                G04cLutCore.TryCanonicalCube(selectedLutPath,100,out cube);
        }

        private bool TryAv1PlatePreviewPicture(MediaProbeInfo media,bool preserve,out ExpandPreviewPlan preview)
        {
            preview=null;
            var state=PreprocessEnvironment();
            CinematicFramePlan frame;
            ResizePlan resize;
            string reason;
            if (!CinematicFrameCore.TryBuild(media,state,out frame,out reason) ||
                !ResizeCore.TryBuild(media,state,frame,out resize,out reason,preserve)) {
                FgsMessageBox.Show(this,reason);
                return false;
            }
            if (!resize.Enabled && frame.Filter.Length==0) return true;
            preview=new ExpandPreviewPlan {Width=frame.ActiveWidth,Height=frame.ActiveHeight};
            SetPreviewGeometryFilter(preview,media,frame,resize,media.IsHdr&&!preserve);
            return true;
        }

        private static void SetPreviewGeometryFilter(ExpandPreviewPlan plan,MediaProbeInfo media,
            CinematicFramePlan frame,ResizePlan resize,bool toneMapped)
        {
            bool pc=media.ColorRange=="pc" || media.ColorRange=="jpeg";
            string p10=toneMapped || !media.IsHdr
                ? "format=yuv420p10le"
                : "scale=in_range="+(pc?"full":"limited")+":out_range="+(pc?"full":"limited")+",format=yuv420p10le";
            plan.Filter=resize.Prefix+p10+(frame.Filter.StartsWith(",crop=",StringComparison.Ordinal)?frame.Filter:"");
            if (resize.Enabled) plan.Device=VulkanDevicePolicy.Spec("vk");
            if (media.IsInterlaced && !toneMapped)
                plan.Filter=SharedHdrPreprocessCore.ResolveDeinterlaceParity("bwdif=mode=send_frame:parity=auto:deint=all,",media)+plan.Filter;
            if (!media.IsHdr && CanSdr601OrDefaultPreview(media)) {
                var displayArgs=new List<string>{"-vf",""};
                plan.Filter+=","+ApplySdr601OrDefaultPreview(displayArgs,media,frame.ActiveWidth,frame.ActiveHeight,"");
            } else if (!media.IsHdr && CanPcSdrPreview(media))
                plan.Filter+=",scale=in_range=pc:out_range=tv,format=yuv420p10le,setparams=range=tv:color_primaries=bt709:color_trc=bt709:colorspace=bt709";
        }

        private bool TryExpandPreviewPlan(MediaProbeInfo media,out ExpandPreviewPlan preview,bool showError=true)
        {
            preview=null;
            try
            {
                bool sdr601=FilmBorderEncodingCore.ExpandSdr601ColorEligible(media);
                if(!media.IsHdr && !FilmBorderEncodingCore.ExpandSdrColorEligible(media) && !sdr601)
                    throw new ArgumentException(UiText("外扩目前支持 BT.709/BT.601 SDR 或有限范围 PQ/HLG。","Expand Canvas requires supported BT.709/BT.601 SDR or limited PQ/HLG."));
                var state=PreprocessEnvironment();
                string codec=cmbCodec.SelectedIndex==3?"H264":cmbCodec.SelectedIndex==1?"HEVC":
                    cmbCodec.SelectedIndex==2?CpuCodec():"AV1";
                state["FG_MODE"]=codec;
                state["FG_GRAIN_ENABLED"]=IsGrainEnabled()?"1":"0";
                state["FG_DEINTERLACE"]=cmbDeint==null||cmbDeint.SelectedIndex==0||chkInterpolation.Checked?"AUTO":"OFF";
                bool interpolating=chkInterpolation.Checked&&!media.IsInterlaced;
                int producer=NvencInterpolationCore.StoredIndex(cmbInterpolationMode.SelectedIndex);
                bool supportedProducer=interpolating && (producer==0 || producer==4 || EchoBackendCore.IsStoredIndex(producer));
                if(IsGrainEnabled()){
                    state["FG_GRAIN_ENGINE"]=PlateGrainSelected()?(codec=="AV1"?"PLATE":"NATIVE"):"PROCEDURAL";
                    state["FG_INTERPOLATION_ENGINE"]=EchoBackendCore.IsStoredIndex(producer)?"SVP":NvencInterpolationCore.Engine(producer);
                    if(EchoBackendCore.IsStoredIndex(producer))state[EchoBackendCore.StateKey]=EchoBackendCore.Backend(NvencInterpolationCore.Engine(producer));
                    state["FG_LUT_PATH"]=IsLutEffectEnabled()?selectedLutPath:"";
                    state["FG_LUT_STRENGTH"]=GetLutStrength().ToString(CultureInfo.InvariantCulture);
                    state["FG_COLOR_ENABLED"]=StudioColorEnabled()?"1":"0";
                    state[ColorGrade.StateKey]=config.Get(ColorGrade.ConfigKey);
                    state["FG_SUBTITLE"]=subtitleState.Enabled?"1":"0";
                }
                bool preserve;string policyError;
                if(!TryGetHdrColorPreview(media,out preserve,out policyError))throw new ArgumentException(policyError);
                bool av1Plate=codec=="AV1"&&IsGrainEnabled()&&PlateGrainSelected();
                if(!av1Plate&&(media.IsInterlaced || interpolating) && !FilmBorderEncodingCore.ExpandTemporalEligible(media,state,interpolating,supportedProducer,preserve)&&
                    (preserve||!HdrSdrAiPlateExpandPreviewEligible(media)))
                    throw new ArgumentException(UiText("HEVC NVENC 外扩：BT.709 TV SDR 支持无颗粒插帧或自动反交错，以及纯扫描颗粒搭配 SVP、NVEncC AI 或自动反交错。BT.601 TV SDR 支持无颗粒自动反交错。保留 PQ／HLG HDR（TV 范围）时，支持高位深 OpenSVPFlow 搭配纯扫描颗粒。",FilmBorderEncodingCore.TemporalExpandRequirement));
                CinematicFramePlan frame;
                ResizePlan resize;
                string reason;
                if(!CinematicFrameCore.TryBuild(media,state,out frame,out reason) ||
                    !ResizeCore.TryBuild(media,state,frame,out resize,out reason,media.IsHdr&&preserve))
                    throw new ArgumentException(reason);
                FilmBorderChoice choice;
                string choiceError;
                var border=new FilmBorderEncodingCore.Plan { ExpandThickness=FilmBorderExpandCanvasCore.DefaultThickness, Av1Plate=av1Plate };
                if(FilmBorderCatalogCore.TryResolve(appRoot,borderPreviewPendingMode ?? config.Get("FILM_BORDER_MODE"),out choice,out choiceError) &&
                    choice.Mode!=FilmBorderCatalogCore.Off)
                {
                    border.ApertureWidth1080=choice.ApertureWidth1080;
                    border.ApertureHeight1080=choice.ApertureHeight1080;
                }
                if(!FilmBorderEncodingCore.ConfigureExpand(border,frame,resize,media,codec,out reason))
                    throw new ArgumentException(reason);
                if(frame.ActiveWidth>8192 || frame.ActiveHeight>8192)
                    throw new ArgumentException(UiText("处理后的画面超出 GPU 预览尺寸限制。","Processed picture exceeds GPU preview dimensions."));
                preview=new ExpandPreviewPlan { Width=frame.ActiveWidth,Height=frame.ActiveHeight,
                    SarNum=border.ExpandSarNum,SarDen=border.ExpandSarDen };
                if (av1Plate) {
                    SetPreviewGeometryFilter(preview,media,frame,resize,media.IsHdr&&!preserve);
                    return true;
                }
                if(resize.Enabled || frame.Filter.Length!=0)
                    preview.Filter=resize.Prefix+"format=yuv420p10le"+frame.Filter;
                if(sdr601)
                {
                    // Reuse the established source-domain conversion to the SDR viewer.
                    var displayArgs=new List<string>{"-vf",""};
                    string display=ApplySdr601OrDefaultPreview(displayArgs,media,frame.ActiveWidth,frame.ActiveHeight,"");
                    // Geometry is already applied; only its samples need color conversion.
                    if(preview.Filter.Length==0)preview.Filter=display;
                    else preview.Filter+=","+display;
                }
                else if(!media.IsHdr && (G04cLutCore.RangeCode(media)=="pc" || G04cLutCore.HasDefaults(media)))
                {
                    // The border viewer expects limited SDR. Convert display samples,
                    // not just their label; the production graph retains the PC signal.
                    if(preview.Filter.Length==0)preview.Filter="format=yuv420p10le";
                    preview.Filter=G04cLutCore.SignalFor(media)+","+preview.Filter;
                    if(G04cLutCore.RangeCode(media)=="pc")
                        preview.Filter+=",scale=in_range=pc:out_range=tv,format=yuv420p10le,setparams=range=tv:color_primaries=bt709:color_trc=bt709:colorspace=bt709";
                }
                if(media.IsInterlaced && !(av1Plate&&media.IsHdr&&!preserve))
                {
                    // Still-frame preview and seek share the same existing single-frame BWDIF.
                    if(preview.Filter.Length==0)preview.Filter="format=yuv420p10le";
                    preview.Filter=SharedHdrPreprocessCore.ResolveDeinterlaceParity("bwdif=mode=send_frame:parity=auto:deint=all,",media)+preview.Filter;
                }
                if(resize.Enabled)preview.Device=VulkanDevicePolicy.Spec("vk");
                else if(frame.Filter.StartsWith(",crop=",StringComparison.Ordinal))
                    preview.PlateFilter="scale="+media.Width+":"+media.Height+":flags=bilinear,format=yuv420p10le"+frame.Filter;
                return true;
            }
            catch(ArgumentException ex)
            {
                if(showError)FgsMessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
                return false;
            }
        }

        private void OpenFilmBorderCompositionSettings()
        {
            if(gpuAdvancedPreviewBusy || filmBorderSettingsBusy || (bridgeTaskCoordinator!=null && bridgeTaskCoordinator.IsActive))return;
            int previous=FilmBorderExpandPx();
            using(var dlg=new SettingsDialogForm())
            {
                dlg.Text=UiText("胶片边框 · 合成模式","Film Border · Composition");
                dlg.StartPosition=FormStartPosition.CenterParent;
                dlg.FormBorderStyle=FormBorderStyle.FixedDialog;
                dlg.MaximizeBox=false;dlg.MinimizeBox=false;dlg.ShowInTaskbar=false;
                dlg.ClientSize=new System.Drawing.Size(480,220);
                UiTheme.SeedDialogColors(dlg,selectedDarkTheme);
                var mode=new ThemeComboBox {DropDownStyle=ComboBoxStyle.DropDownList,
                    Location=new System.Drawing.Point(134,24),Size=new System.Drawing.Size(320,27)};
                mode.Items.AddRange(new object[]{UiText("覆盖式（默认）","Overlay (default)"),UiText("外扩式 · 原画面完整保留","Expand Canvas · keep picture")});
                var description=new ThemeLabel {Location=new System.Drawing.Point(18,78),
                    Size=new System.Drawing.Size(436,78)};
                UiTheme.SeedMutedText(description,selectedDarkTheme);
                var apply=new ThemeButton {Text=UiText("应用并预览","Apply and preview"),Location=new System.Drawing.Point(238,172),Size=new System.Drawing.Size(122,32)};
                var cancel=new ThemeButton {Text=UiText("取消","Cancel"),Location=new System.Drawing.Point(370,172),Size=new System.Drawing.Size(84,32),DialogResult=DialogResult.Cancel};
                Action refresh=delegate {
                    description.Text=mode.SelectedIndex==1?
                        UiText("完整保留裁剪和缩放后的画面，按胶片素材比例外扩画布。",
                            "Expand the canvas around the processed picture using the film stock proportions."):
                        UiText("沿用现有覆盖式边框及画面构图。","Keep existing overlay and framing.");
                };
                mode.SelectedIndexChanged+=delegate{refresh();};
                mode.SelectedIndex=previous>0?1:0;
                dlg.Controls.AddRange(new Control[]{
                    new ThemeLabel{Text=UiText("合成模式","Composition"),Location=new System.Drawing.Point(18,30),AutoSize=true},
                    mode,description,apply,cancel});
                dlg.AcceptButton=apply;dlg.CancelButton=cancel;
                apply.Click+=delegate{
                    int p=mode.SelectedIndex==1?FilmBorderExpandCanvasCore.DefaultThickness:0;
                    MediaProbeInfo m=GetSelectedMediaInfo();
                    ExpandPreviewPlan preview;
                    if(p>0 && m!=null && !TryExpandPreviewPlan(m,out preview))return;
                    config.SaveValue(FilmBorderExpandCanvasCore.ThicknessKey,p.ToString(CultureInfo.InvariantCulture));
                    dlg.DialogResult=DialogResult.OK;dlg.Close();
                };
                AttachThemeWindow(dlg);
                if(dlg.ShowDialog(this)!=DialogResult.OK)return;
            }
            UpdateFilmBorderButton();UpdateBitrateDisplays();UpdateHdrRouteStatus(GetSelectedMediaInfo());
            OpenFilmBorderSettings();
        }

        private void ImportFilmBorderFromPreview()
        {
            using(var picker=new OpenFileDialog()) {
                picker.Title=UiText("导入胶片边框（1920×1080 RGBA PNG）", "Import film border (1920×1080 RGBA PNG)");
                picker.Filter="PNG (*.png)|*.png";
                picker.CheckFileExists=true;
                if(picker.ShowDialog(this)!=DialogResult.OK){OpenFilmBorderSettings();return;}
                string displayName;
                int apertureWidth,apertureHeight;
                string apertureLayout;
                if(!PromptImportedFilmBorderName(picker.FileName,out displayName,out apertureWidth,out apertureHeight,out apertureLayout)) {
                    OpenFilmBorderSettings();return;
                }
                try {
                    string mode=FilmBorderCatalogCore.ImportWithLayout(appRoot,picker.FileName,displayName,apertureWidth,apertureHeight,apertureLayout);
                    borderPreviewPendingMode=mode;
                    // Only a successful PNG import updates the remembered aperture.
                    config.Save(new Dictionary<string,string> {
                        {FilmBorderCatalogCore.ImportLastWidthKey,apertureWidth.ToString(CultureInfo.InvariantCulture)},
                        {FilmBorderCatalogCore.ImportLastHeightKey,apertureHeight.ToString(CultureInfo.InvariantCulture)},
                        {FilmBorderCatalogCore.ImportLastLayoutKey,apertureLayout},
                        {apertureLayout==FilmBorderCatalogCore.ImportLayoutSide?
                            FilmBorderCatalogCore.ImportSideLastWidthKey:FilmBorderCatalogCore.ImportTopBottomLastWidthKey,
                            apertureWidth.ToString(CultureInfo.InvariantCulture)},
                        {apertureLayout==FilmBorderCatalogCore.ImportLayoutSide?
                            FilmBorderCatalogCore.ImportSideLastHeightKey:FilmBorderCatalogCore.ImportTopBottomLastHeightKey,
                            apertureHeight.ToString(CultureInfo.InvariantCulture)}
                    });
                    OpenFilmBorderSettings();
                } catch(Exception ex) {FgsMessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);OpenFilmBorderSettings();}
            }
        }

        private static int ValidImportDialogAperture(int value,int nominal,int fallback)
        {
            return value>=nominal-FilmBorderCatalogCore.ImportApertureTolerance &&
                   value<=nominal+FilmBorderCatalogCore.ImportApertureTolerance ? value : fallback;
        }

        private bool PromptImportedFilmBorderName(string source,out string displayName,out int apertureWidth,out int apertureHeight,out string layout)
        {
            displayName=null;
            layout=config.Get(FilmBorderCatalogCore.ImportLastLayoutKey);
            if(layout!=FilmBorderCatalogCore.ImportLayoutTopBottom)layout=FilmBorderCatalogCore.ImportLayoutSide;
            apertureWidth=layout==FilmBorderCatalogCore.ImportLayoutSide?
                FilmBorderCatalogCore.ImportSideDefaultWidth:FilmBorderCatalogCore.ImportTopBottomDefaultWidth;
            apertureHeight=layout==FilmBorderCatalogCore.ImportLayoutSide?
                FilmBorderCatalogCore.ImportSideDefaultHeight:FilmBorderCatalogCore.ImportTopBottomDefaultHeight;
            string suggested=Path.GetFileNameWithoutExtension(source);
            if(suggested.Length>40)suggested=suggested.Substring(0,40);
            string acceptedName=null;
            int acceptedWidth=apertureWidth,acceptedHeight=apertureHeight;
            string acceptedLayout=layout;
            using(var dlg=new SettingsDialogForm()) {
                dlg.Text=UiText("导入胶片边框 · 名称与画窗","Import film border · Name and aperture");
                dlg.StartPosition=FormStartPosition.CenterParent;
                dlg.FormBorderStyle=FormBorderStyle.FixedDialog;
                dlg.MaximizeBox=false;dlg.MinimizeBox=false;dlg.ShowInTaskbar=false;
                dlg.ClientSize=new System.Drawing.Size(540,296);
                UiTheme.SeedDialogColors(dlg,selectedDarkTheme);
                var name=new ThemeTextBox {Text=suggested,
                    Location=new System.Drawing.Point(126,31),Width=380,MaxLength=40};
                var hint=new ThemeLabel {Text=UiText(
                    "显示在边框样式下拉菜单中（最多40个字符）",
                    "Shown in the border style list (max 40 characters)"),
                    Location=new System.Drawing.Point(126,68),
                    Size=new System.Drawing.Size(380,30)};
                UiTheme.SeedMutedText(hint,selectedDarkTheme);
                var direction=new ThemeComboBox { Name="FILM_IMPORT_LAYOUT",
                    DropDownStyle=ComboBoxStyle.DropDownList,
                    Location=new System.Drawing.Point(126,114),Size=new System.Drawing.Size(380,27)};
                direction.Items.AddRange(new object[]{
                    UiText("左右齿孔","Sprockets left / right"),
                    UiText("上下齿孔","Sprockets top / bottom")});
                var width=new ThemeNumericUpDown {
                    Name="FILM_IMPORT_APERTURE_WIDTH",Location=new System.Drawing.Point(126,163),
                    Size=new System.Drawing.Size(100,27),Minimum=1600,Maximum=1910,
                    Value=apertureWidth,Increment=2};
                var height=new ThemeNumericUpDown {
                    Name="FILM_IMPORT_APERTURE_HEIGHT",Location=new System.Drawing.Point(379,163),
                    Size=new System.Drawing.Size(127,27),Minimum=700,Maximum=1020,
                    Value=apertureHeight,Increment=2};
                var geometryHint=new ThemeLabel {
                    Location=new System.Drawing.Point(18,204),
                    Size=new System.Drawing.Size(488,34)};
                UiTheme.SeedMutedText(geometryHint,selectedDarkTheme);
                Action reloadGeometry=delegate {
                    bool side=direction.SelectedIndex==0;
                    width.Minimum=1600;
                    width.Maximum=side?1780:1910;
                    height.Minimum=side?900:700;
                    height.Maximum=side?1020:860;
                    int defaultW=side?FilmBorderCatalogCore.ImportSideDefaultWidth:
                        FilmBorderCatalogCore.ImportTopBottomDefaultWidth;
                    int defaultH=side?FilmBorderCatalogCore.ImportSideDefaultHeight:
                        FilmBorderCatalogCore.ImportTopBottomDefaultHeight;
                    int storedW=config.GetInt(side?FilmBorderCatalogCore.ImportSideLastWidthKey:
                        FilmBorderCatalogCore.ImportTopBottomLastWidthKey,defaultW);
                    int storedH=config.GetInt(side?FilmBorderCatalogCore.ImportSideLastHeightKey:
                        FilmBorderCatalogCore.ImportTopBottomLastHeightKey,defaultH);
                    width.Value=Math.Max((int)width.Minimum,Math.Min((int)width.Maximum,storedW));
                    height.Value=Math.Max((int)height.Minimum,Math.Min((int)height.Maximum,storedH));
                    geometryHint.Text=side?
                        UiText("左右齿孔：宽1600-1780px，高900-1020px；中心透明，画窗居中。",
                            "Side sprockets: W 1600-1780, H 900-1020; centered window."):
                        UiText("上下齿孔：宽1600-1910px，高700-860px；中心透明，画窗居中。",
                            "Top/bottom sprockets: W 1600-1910, H 700-860; centered window.");
                };
                direction.SelectedIndexChanged+=delegate {reloadGeometry();};
                direction.SelectedIndex=layout==FilmBorderCatalogCore.ImportLayoutSide?0:1;
                var apply=new ThemeButton {Text=UiText("导入","Import"),
                    Location=new System.Drawing.Point(304,248),Size=new System.Drawing.Size(99,32)};
                var cancel=new ThemeButton {Text=UiText("取消","Cancel"),
                    Location=new System.Drawing.Point(416,248),Size=new System.Drawing.Size(90,32),
                    DialogResult=DialogResult.Cancel};
                dlg.Controls.AddRange(new Control[]{
                    new ThemeLabel{Text=UiText("边框名称","Border name"),
                        Location=new System.Drawing.Point(18,37),AutoSize=true},
                    name,hint,
                    new ThemeLabel{Text=UiText("齿孔方向","Sprocket layout"),
                        Location=new System.Drawing.Point(18,120),AutoSize=true},
                    direction,
                    new ThemeLabel{Text=UiText("画窗宽度","Aperture width"),
                        Location=new System.Drawing.Point(18,168),AutoSize=true},
                    width,
                    new ThemeLabel{Text=UiText("画窗高度","Aperture height"),
                        Location=new System.Drawing.Point(262,168),AutoSize=true},
                    height,geometryHint,apply,cancel});
                dlg.AcceptButton=apply;dlg.CancelButton=cancel;
                apply.Click+=delegate {
                    try {
                        acceptedName=FilmBorderCatalogCore.ValidateUniqueDisplayName(appRoot,name.Text);
                        acceptedWidth=(int)width.Value;acceptedHeight=(int)height.Value;
                        acceptedLayout=direction.SelectedIndex==0?
                            FilmBorderCatalogCore.ImportLayoutSide:FilmBorderCatalogCore.ImportLayoutTopBottom;
                        FilmBorderCatalogCore.ValidateApertureForLayout(acceptedWidth,acceptedHeight,acceptedLayout);
                        dlg.DialogResult=DialogResult.OK;dlg.Close();
                    } catch(Exception ex) {
                        FgsMessageBox.Show(dlg,ex.Message,dlg.Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
                        name.Focus();
                    }
                };
                AttachThemeWindow(dlg);
                dlg.Shown+=delegate {name.Focus();name.SelectAll();};
                if(dlg.ShowDialog(this)!=DialogResult.OK)return false;
            }
            displayName=acceptedName;
            apertureWidth=acceptedWidth;apertureHeight=acceptedHeight;layout=acceptedLayout;
            return !string.IsNullOrEmpty(displayName);
        }

        private void DeleteFilmBorderFromPreview(string mode)
        {
            FilmBorderChoice choice;string error;
            if(!FilmBorderCatalogCore.TryResolve(appRoot,mode,out choice,out error) || !choice.User) {
                FgsMessageBox.Show(this,UiText("内置边框不能删除。","Built-in borders cannot be deleted."));
                OpenFilmBorderSettings();return;
            }
            if(FgsMessageBox.Show(this,UiText("删除用户边框：","Delete custom film border: ")+choice.Label+"?",
                Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes) {
                try {
                    FilmBorderCatalogCore.Delete(appRoot,mode);
                    string saved=config.Get("FILM_BORDER_MODE");
                    if(saved.StartsWith(choice.StyleId+"_",StringComparison.OrdinalIgnoreCase))
                        config.SaveValue("FILM_BORDER_MODE","OFF");
                    UpdateFilmBorderButton();
                } catch(Exception ex) {FgsMessageBox.Show(this,ex.Message);}
                borderPreviewPendingMode="OFF";
            } else borderPreviewPendingMode=mode;
            OpenFilmBorderSettings();
        }

        private void EditClassicFilmText()
        {
            string brand,serial;
            FilmBorderCatalogCore.ReadClassicText(appRoot,out brand,out serial);
            using(var dlg=new SettingsDialogForm()) {
                dlg.Text=UiText("经典纯黑 · 胶片边印文字","Classic Black · film edge markings");
                dlg.StartPosition=FormStartPosition.CenterParent;
                dlg.FormBorderStyle=FormBorderStyle.FixedDialog;
                dlg.MaximizeBox=false;dlg.MinimizeBox=false;
                dlg.ShowInTaskbar=false;dlg.ClientSize=new System.Drawing.Size(540,210);
                UiTheme.SeedDialogColors(dlg,selectedDarkTheme);
                var name=new ThemeTextBox{Text=brand,Location=new System.Drawing.Point(140,37),Width=366,MaxLength=36};
                var code=new ThemeTextBox{Text=serial,Location=new System.Drawing.Point(140,95),Width=366,MaxLength=62};
                var save=new ThemeButton{Text=UiText("应用文字","Apply text"),Location=new System.Drawing.Point(298,160),Size=new System.Drawing.Size(110,32)};
                var cancel=new ThemeButton{Text=UiText("取消","Cancel"),Location=new System.Drawing.Point(419,160),Size=new System.Drawing.Size(87,32),DialogResult=DialogResult.Cancel};
                dlg.Controls.AddRange(new Control[]{
                    new ThemeLabel{Text=UiText("左上品牌","Upper-left brand"),Location=new System.Drawing.Point(18,43),AutoSize=true},name,
                    new ThemeLabel{Text=UiText("下方编号","Bottom inscription"),Location=new System.Drawing.Point(18,101),AutoSize=true},code,save,cancel});
                dlg.CancelButton=cancel;
                save.Click+=delegate {
                    try {FilmBorderCatalogCore.SaveClassicText(appRoot,name.Text,code.Text);dlg.DialogResult=DialogResult.OK;dlg.Close();}
                    catch(Exception ex){FgsMessageBox.Show(dlg,ex.Message,dlg.Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
                };
                AttachThemeWindow(dlg);
                dlg.ShowDialog(this);
            }
            OpenFilmBorderSettings();
        }

        private string ResolveGpuAdvancedPreviewExecutable()
        {
            string env = Environment.GetEnvironmentVariable("FGS_GPU_PREVIEW_EXE");
            string[] candidates = {env,Path.Combine(appRoot,"GpuAdvancedPreview","fgs_gpu_preview.exe"),
                Path.Combine(appRoot,"experiments","GpuSingleFrame","fgs_gpu_preview.exe")};
            foreach (string path in candidates) if (!string.IsNullOrEmpty(path) && File.Exists(path)) return Path.GetFullPath(path);
            return "";
        }

        private static void WriteFgsimPreviewShader(string root,string path)
        {
            string template = File.ReadAllText(Path.Combine(root,"Utils","_FilmGrainSimplified","FilmGrainSimplified.hook.template"));
            int start = template.IndexOf("const int FG_TILE",StringComparison.Ordinal);
            if (start < 0) throw new InvalidDataException("FGSIM shader template is invalid.");
            string shader = template.Substring(start)
                .Replace("@@TILE_SIZE@@","2").Replace("@@HL_START@@","0.55")
                .Replace("@@HL_END@@","0.85").Replace("@@HL_REDUCE@@","0.50")
                .Replace("const float FG_STRENGTH = @@STRENGTH@@;","")
                .Replace("vec4 hook()","vec4 fgsim_apply(vec4 src, ivec2 px, int frame, float strength)")
                .Replace("    vec4 src = HOOKED_tex(HOOKED_pos);","")
                .Replace("    ivec2 px = ivec2(floor(HOOKED_pos * HOOKED_size));","")
                .Replace("FG_STRENGTH","strength");
            if (shader.Contains("@@") || shader.Contains("HOOKED") || !shader.Contains("vec4 fgsim_apply("))
                throw new InvalidDataException("FGSIM shader template is incompatible with GPU preview.");
            File.WriteAllText(path,shader,new UTF8Encoding(false));
        }

        private string RunGpuAdvancedPreviewProcess(string executable,IList<string> arguments,string runtime)
        {
            var log = new StringBuilder();
            var frameTimings = new StringBuilder();
            using (var process = new Process()) {
                process.StartInfo = new ProcessStartInfo(executable,SharedFrucCore.JoinArguments(arguments)) {
                    UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
                    WorkingDirectory=Path.GetDirectoryName(executable),StandardOutputEncoding=new UTF8Encoding(false),
                    StandardErrorEncoding=new UTF8Encoding(false)
                };
                string msys = Environment.GetEnvironmentVariable("MSYS2_UCRT64_BIN");
                if (string.IsNullOrEmpty(msys)) {
                    foreach (string candidate in new[]{@"D:\msys64\ucrt64\bin",@"C:\msys64\ucrt64\bin"})
                        if (Directory.Exists(candidate)) {msys=candidate;break;}
                }
                if (!string.IsNullOrEmpty(msys) && Directory.Exists(msys))
                    process.StartInfo.EnvironmentVariables["PATH"] = msys+Path.PathSeparator+process.StartInfo.EnvironmentVariables["PATH"];
                if (!string.IsNullOrEmpty(runtime) && Directory.Exists(runtime))
                    process.StartInfo.EnvironmentVariables["PATH"] = runtime+Path.PathSeparator+process.StartInfo.EnvironmentVariables["PATH"];
                DataReceivedEventHandler record = delegate(object sender,DataReceivedEventArgs e) {
                    if (e.Data == null) return;
                    lock(log) {if(log.Length<14000)log.AppendLine(e.Data);}
                    if (e.Data.StartsWith("LUT_DOMAIN,",StringComparison.Ordinal)) {
                        lock(frameTimings) {frameTimings.AppendLine("[GPU Preview] "+e.Data);}
                    }
                    if (e.Data.StartsWith("FRAME_DECODE,",StringComparison.Ordinal)) {
                        lock(frameTimings) {
                            if (frameTimings.Length < 6000)
                                frameTimings.AppendLine("[GPU Preview] 切换帧抽取（视频/颗粒/总计 ms）："+e.Data.Substring(13));
                        }
                    }
                };
                process.OutputDataReceived += record;
                process.ErrorDataReceived += record;
                lock (gpuPreviewProcessLock) {
                    if (gpuPreviewOwnerClosed) throw new OperationCanceledException("FGS 已关闭。");
                    if (!process.Start()) throw new IOException("无法启动 GPU 预览程序。");
                    gpuPreviewProcess = process;
                }
                try {
                    process.BeginOutputReadLine();process.BeginErrorReadLine();
                    process.WaitForExit();
                    if (process.ExitCode != 0) throw new InvalidOperationException("GPU 预览退出代码 "+process.ExitCode+"："+
                        (log.Length>0?log.ToString():
                            process.ExitCode==2?
                                "原生预览参数校验失败（退出码 2）。请检查样式名称与输入参数。":
                                "原生进程未输出诊断日志；请检查退出码及预览运行时依赖。"));
                } finally {
                    lock (gpuPreviewProcessLock) { if (gpuPreviewProcess == process) gpuPreviewProcess = null; }
                }
            }
            return frameTimings.ToString();
        }
    }
}
