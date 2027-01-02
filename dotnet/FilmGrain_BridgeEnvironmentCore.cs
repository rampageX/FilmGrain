using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace FilmGrainStudioPreview
{
    // Phase 3.5.3 boundary:
    // This snapshot contains only normalized state needed to build the Bridge environment.
    // It intentionally has no WinForms, language-pack, config, or media-probe dependencies.
    internal sealed class BridgeEnvironmentSnapshot
    {
        public bool NoReencode;
        public bool GrainEnabled = true;
        public int Av1GrainStrength = 100;
        public int PixelGrainStrength = 100;

        public string TempMode = "";
        public string TempCustomDir = "";
        public string OutputMode = "";
        public string OutputCustomDir = "";
        public string Container = "MP4";
        public bool Mp4Faststart;

        public string Mode = "";
        public string GpuDecode="false";
        public Dictionary<string,string> ResizeSettings=new Dictionary<string,string>();
        public string BilateralEnabled="false", BilateralSigmaS="3", BilateralSigmaR="0.05", BilateralPlanes="1";
        public string CpuSvtTuning="FGS";
        public Dictionary<string,string> SvtOptions=new Dictionary<string,string>();
        public string CpuSvtGrainTune="AUTO",CpuX265GrainTune="AUTO",X264GrainTune="AUTO";
        public string CpuSvtPreset="6",CpuX265Preset="medium",CpuX265ThreadedMe="false";
        public string Speed = "";
        public int SfeEngines;
        public string BitrateMode = "";
        public bool NvencCqLimitEnabled;
        public string NvencCqMaxrate="", NvencCqUser="";
        public string NvencRateControl = "VBR", NvencCq = "23";
        public long Bitrate;
        public bool HighMotion;
        public string FpsMode = "";
        public bool SvpInterpolate;
        public string InterpolationEngine = "SVP";
        public string InterpolationTargetFps = "60";
        public string RifeModel=RifeModelCore.Default;
        public string FrucPerf = "medium";
        public string FrucGrid = "auto";
        public string FrucFfmpegPath = "";
        public string NvencDirectory="", NvencAiMode="medium";
        public string EchoSceneThreshold="10", EchoAnalysisScale="2";
        public string MvuOptions=MvuBackendCore.Default;
        public string EchoGrainAware="false", EchoBidirectional="false";
        public bool FrucUseMainFfmpeg = true;
        public string SvpAlgo = "";
        public string SvpAnalyse = "";
        public string SvpSceneMode = "";
        public string SvpMaskArea = "";
        public string SvpSpeed = "FGS";
        public string SvpTuning = "FGS";
        public string SvpBlockSize = "auto";
        public string SvpHdrBackend = "GPU16";
        public string SvpExact = "true";
        public string SvpLean = "false";
        public string SvpDedup = "0";
        public string SvpStill = "false";
        public string SvpStillLimit = "4.5";
        public string SvpStillEdge = "5";
        public string SvpStillTolerance = "30";
        public string SvpPeel = "false";
        public string SvpPeelLimit = "6";

        public string Deinterlace = "";
        public string DeintMethod = "";
        public string QtgmcParity = "AUTO";
        public bool CinematicFrame;
        public bool CinematicBars;
        public string FrameMode = "";
        public string CropPerSide = "";
        public string CropHorizontal = "";
        public string CropMargins = "";
        public string NoCrop = "";
        public bool H264High10;
        public string X264Preset = "";
        public string X264PassMode = "";
        public string AudioMode = "FGS", AudioBitrate = "256", Av1Multipass = "FGS", HevcMultipass = "FGS", H264Multipass = "FGS";
        public string Av1BFrames="FGS",Av1BReference="FGS",Av1Lookahead="FGS";
        public string HevcBFrames="FGS",H264BFrames="FGS",HevcBReference="FGS",H264BReference="FGS",HevcLookahead="FGS",H264Lookahead="FGS";
        public string HevcSpatialAq = "";
        public bool HevcTemporalAq;
        public string HdrPolicy = "";
        public string TonemapAlgo = "";
        public string TonemapOptions = "";
        public string FilmBorderMode = "OFF";
        public string FilmBorderExpandPx = "0";
        public string FilmBorderAmplitude="1",FilmBorderSpeed="1",FilmBorderFrequency="1";
        public string FilmBorderFocusX="0.5",FilmBorderFocusY="0.5",FilmBorderZoom="1";

        
        
        

        public bool ColorEnabled;
        public string ColorGrade;
        public double ColorContrast;
        public double ColorBrightness;
        public double ColorSaturation;
        public double ColorGamma;
        public bool ColorBlackWhite;
        public bool LutEnabled;
        public string LutPath = "";
        public int LutStrength;

        public bool Av1;
        public int GrainMode;
        public int Av1FormatIndex;
        public int Av1StockIndex;
        public int Av1IsoValue;
        public bool Av1ChromaEnabled;
        public string Av1GrainTable = "";
        public int ProceduralStrength;
        public int FgsimPresetIndex;
        public string GrainRoot = "";
        public string GrainPlatePath = "";
        public int ScannedGrainStrengthIndex;
        public int ScannedGrainStrengthPercent=80;

        public SubtitleState Subtitle = new SubtitleState();
        public string SourceGrainAction = "";
    }

    internal static class BridgeEnvironmentCore
    {
        internal static SortedDictionary<string, string> Build(BridgeEnvironmentSnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException("snapshot");
            // S2 does not silently ignore this enabled effect on unsupported routes.
            if (!string.IsNullOrEmpty(snapshot.FilmBorderMode) &&
                !string.Equals(snapshot.FilmBorderMode,"OFF",StringComparison.OrdinalIgnoreCase) &&
                (snapshot.NoReencode || (snapshot.Mode!="HEVC" && snapshot.Mode!="H264" &&
                    snapshot.Mode!="X265" && snapshot.Mode!="X264" && snapshot.Mode!="AV1")))
                throw new NotSupportedException("Film Border is available on AV1/HEVC/H264 NVENC and x265/x264 video re-encoding.");
            return snapshot.NoReencode ? BuildNoReencode(snapshot) : BuildEncode(snapshot);
        }

        private static SortedDictionary<string, string> BuildEncode(BridgeEnvironmentSnapshot snapshot)
        {
            long bitrate = snapshot.Bitrate;
            
            int grainMode = snapshot.GrainMode;
            bool av1 = snapshot.Av1;

            SortedDictionary<string, string> state = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            state["FG_STUDIO_MODE"] = "1";
            state["FG_AV1_GRAIN_STRENGTH"] = snapshot.Av1GrainStrength.ToString(CultureInfo.InvariantCulture);
            state["FG_PIXEL_GRAIN_STRENGTH"] = "100";
            state["FG_GRAIN_ENABLED"] = snapshot.NoReencode || snapshot.GrainEnabled ? "1" : "0";
            state["FG_TOOL_NO_PAUSE"] = "1";
            state["FG_TEMP_MODE"] = snapshot.TempMode;
            state["FG_TEMP_CUSTOM_DIR"] = snapshot.TempCustomDir;
            state["FG_TEMP_SPACE_CONFIRMED"] = "1";
            state["FG_OUTPUT_MODE"] = snapshot.OutputMode;
            state["FG_OUTPUT_CUSTOM_DIR"] = snapshot.OutputCustomDir;
            state["FG_OUTPUT_SPACE_CONFIRMED"] = "1";
            state["FG_KEEP_FAILED"] = "1";
            state["FG_MODE"] = snapshot.Mode;
            state["FG_GPU_DECODE"]=snapshot.GpuDecode=="true"?"1":"0";
            foreach(var pair in snapshot.ResizeSettings)state["FG_"+pair.Key]=pair.Value;
            state["FG_PRE_BILATERAL_ENABLED"]=snapshot.BilateralEnabled;
            state["FG_PRE_BILATERAL_SIGMA_S"]=snapshot.BilateralSigmaS;
            state["FG_PRE_BILATERAL_SIGMA_R"]=snapshot.BilateralSigmaR;
            state["FG_PRE_BILATERAL_PLANES"]=snapshot.BilateralPlanes;
            state["FG_CPU_SVT_TUNING"]=snapshot.CpuSvtTuning;
            foreach(var pair in snapshot.SvtOptions)state["FG_"+pair.Key]=pair.Value;
            state["FG_CPU_SVT_GRAIN_TUNE"]=snapshot.CpuSvtGrainTune;state["FG_CPU_X265_GRAIN_TUNE"]=snapshot.CpuX265GrainTune;state["FG_X264_GRAIN_TUNE"]=snapshot.X264GrainTune;
            state["FG_CPU_SVT_PRESET"]=snapshot.CpuSvtPreset;state["FG_CPU_X265_PRESET"]=snapshot.CpuX265Preset;state["FG_CPU_X265_THREADED_ME"]=snapshot.CpuX265ThreadedMe;
            state["FG_CONTAINER"] = snapshot.Container;
            state["FG_MP4_FASTSTART"] = snapshot.Mp4Faststart ? "1" : "0";
            state["FG_AUDIO_MODE"] = snapshot.AudioMode;
            state["FG_AUDIO_BITRATE"] = snapshot.AudioBitrate;
            state["FG_AV1_MULTIPASS"] = snapshot.Av1Multipass;
            state["FG_HEVC_MULTIPASS"] = snapshot.HevcMultipass;
            state["FG_H264_MULTIPASS"]=snapshot.H264Multipass;
            state["FG_AV1_BFRAMES"]=snapshot.Av1BFrames;state["FG_AV1_BREF_MODE"]=snapshot.Av1BReference;state["FG_AV1_LOOKAHEAD"]=snapshot.Av1Lookahead;
            state["FG_HEVC_BFRAMES"]=snapshot.HevcBFrames;state["FG_H264_BFRAMES"]=snapshot.H264BFrames;
            state["FG_HEVC_BREF_MODE"]=snapshot.HevcBReference;state["FG_H264_BREF_MODE"]=snapshot.H264BReference;
            state["FG_HEVC_LOOKAHEAD"]=snapshot.HevcLookahead;state["FG_H264_LOOKAHEAD"]=snapshot.H264Lookahead;
            state["FG_SPEED"] = snapshot.Speed;
            state["FG_SFE_ENGINES"] = Math.Max(0, snapshot.SfeEngines).ToString(CultureInfo.InvariantCulture);
            state["FG_NVENC_RATE_CONTROL"] = snapshot.Mode == "X264" || snapshot.NoReencode ? "VBR" : snapshot.NvencRateControl;
            state["FG_NVENC_CQ"] = snapshot.NvencCq;
            state["FG_NVENC_CQ_USER"]=snapshot.NvencCqUser;
            state["FG_NVENC_CQ_LIMIT_ENABLED"]=snapshot.NvencCqLimitEnabled?"true":"false";
            state["FG_NVENC_CQ_MAXRATE"]=snapshot.NvencCqMaxrate;
            state["FG_BITRATE_MODE"] = NvencRateControlCore.IsCq(state) ? "MANUAL" : snapshot.BitrateMode;
            if(NvencRateControlCore.IsCq(state))bitrate=0;
            state["FG_BITRATE"] = bitrate.ToString(CultureInfo.InvariantCulture);
            state["FG_MAXRATE"] = (bitrate * 3L).ToString(CultureInfo.InvariantCulture);
            state["FG_BUFSIZE"] = (bitrate * 6L).ToString(CultureInfo.InvariantCulture);
            state["FG_HIGH_MOTION"] = snapshot.HighMotion ? "1" : "0";
            state["FG_FPS_MODE"] = snapshot.FpsMode;
            state["FG_SVP_INTERPOLATE"] = snapshot.SvpInterpolate ? "1" : "0";
            bool echo=EchoBackendCore.IsEngine(snapshot.InterpolationEngine);
            state["FG_INTERPOLATION_ENGINE"] = echo?"SVP":snapshot.InterpolationEngine;
            if(echo)state[EchoBackendCore.StateKey]=EchoBackendCore.Backend(snapshot.InterpolationEngine);
            state[MvuBackendCore.StateKey]=snapshot.MvuOptions;
            state[EchoBackendCore.SceneKey]=snapshot.EchoSceneThreshold;
            state[EchoBackendCore.ScaleKey]=snapshot.EchoAnalysisScale;
            state[EchoBackendCore.GrainAwareKey]=snapshot.EchoGrainAware;
            state[EchoBackendCore.BidirectionalKey]=snapshot.EchoBidirectional;
            state["FG_INTERPOLATION_TARGET_FPS"] = snapshot.InterpolationTargetFps;
            state[RifeModelCore.Key]=snapshot.RifeModel;
            state["FG_FRUC_PERF"] = snapshot.FrucPerf;
            state["FG_FRUC_GRID"] = snapshot.FrucGrid;
            state["FG_FRUC_FFMPEG_PATH"] = snapshot.FrucFfmpegPath;
            state["FG_NVENC_DIR"]=snapshot.NvencDirectory;state["FG_NVENC_AI_MODE"]=snapshot.NvencAiMode;
            state["FG_FRUC_USE_MAIN_FFMPEG"] = snapshot.FrucUseMainFfmpeg ? "1" : "0";
            state["FG_SVP_ALGO"] = snapshot.SvpAlgo;
            state["FG_SVP_ANALYSE"] = snapshot.SvpAnalyse;
            state["FG_SVP_SCENE_MODE"] = snapshot.SvpSceneMode;
            state["FG_SVP_MASK_AREA"] = snapshot.SvpMaskArea;
            state["FG_SVP_SPEED"] = snapshot.SvpSpeed;
            state["FG_SVP_TUNING"] = snapshot.SvpTuning;
            state["FG_SVP_BLOCK_SIZE"] = snapshot.SvpBlockSize;
            state["FG_SVP_HDR_BACKEND"] = snapshot.SvpHdrBackend;
            state["FG_SVP_EXACT"] = snapshot.SvpExact;
            state["FG_SVP_LEAN"] = snapshot.SvpLean;
            state["FG_SVP_DEDUP"] = snapshot.SvpDedup;
            state["FG_SVP_STILL"] = snapshot.SvpStill;
            state["FG_SVP_STILL_LIMIT"] = snapshot.SvpStillLimit;
            state["FG_SVP_STILL_EDGE"] = snapshot.SvpStillEdge;
            state["FG_SVP_STILL_TOLERANCE"] = snapshot.SvpStillTolerance;
            state["FG_SVP_PEEL"] = snapshot.SvpPeel;
            state["FG_SVP_PEEL_LIMIT"] = snapshot.SvpPeelLimit;

            state["FG_DEINTERLACE"] = snapshot.Deinterlace;
            state["FG_DEINT_METHOD"] = snapshot.DeintMethod;
            state["FG_QTGMC_PARITY"] = snapshot.QtgmcParity;
            state["FG_CINEMATIC_FRAME"] = snapshot.CinematicFrame ? "1" : "0";
            state[CinematicFrameCore.CinematicBarsEnvironment] = snapshot.CinematicBars ? "1" : "0";
            state["FG_FRAME_MODE"] = snapshot.FrameMode;
            state["FG_CROP_PER_SIDE"] = snapshot.CropPerSide;
            state["FG_CROP_HORIZONTAL"] = snapshot.CropHorizontal;
            state[CinematicFrameCore.MarginsEnvironment] = snapshot.CropMargins;
            state["FG_NO_CROP"] = snapshot.NoCrop;
            state["FG_H264_HIGH10"] = snapshot.H264High10 ? "1" : "0";
            state["FG_X264_PRESET"] = snapshot.X264Preset;
            state["FG_X264_PASS_MODE"] = snapshot.X264PassMode;
            state["FG_HEVC_SPATIAL_AQ"] = snapshot.HevcSpatialAq;
            state["FG_HEVC_TEMPORAL_AQ"] = snapshot.HevcTemporalAq ? "1" : "0";
            state["FG_HDR_POLICY"] = snapshot.HdrPolicy;
            state["FG_TONEMAP_ALGO"] = snapshot.TonemapAlgo;
            state["FG_TONEMAP_OPTIONS"] = snapshot.TonemapOptions;
            state["FG_FILM_BORDER_MODE"] = snapshot.FilmBorderMode;
            state["FG_"+FilmBorderExpandCanvasCore.ThicknessKey] = snapshot.FilmBorderExpandPx;
            state["FG_FILM_BORDER_AMP"] = snapshot.FilmBorderAmplitude;
            state["FG_FILM_BORDER_SPEED"] = snapshot.FilmBorderSpeed;
            state["FG_FILM_BORDER_FREQUENCY"] = snapshot.FilmBorderFrequency;
            state["FG_"+FilmBorderFramingCore.FocusXKey] = snapshot.FilmBorderFocusX;
            state["FG_"+FilmBorderFramingCore.FocusYKey] = snapshot.FilmBorderFocusY;
            state["FG_"+FilmBorderFramingCore.ZoomKey] = snapshot.FilmBorderZoom;
            
            
            
            
            
            
            

            snapshot.Subtitle.WriteEnvironment(state);

            state["FG_COLOR_ENABLED"] = snapshot.ColorEnabled ? "1" : "0";
            if (!string.IsNullOrEmpty(snapshot.ColorGrade)) state[ColorGrade.StateKey] = snapshot.ColorGrade;
            state["FG_COLOR_CONTRAST"] = snapshot.ColorContrast.ToString("0.00", CultureInfo.InvariantCulture);
            state["FG_COLOR_BRIGHTNESS"] = snapshot.ColorBrightness.ToString("0.00", CultureInfo.InvariantCulture);
            state["FG_COLOR_SATURATION"] = snapshot.ColorSaturation.ToString("0.00", CultureInfo.InvariantCulture);
            state["FG_COLOR_GAMMA"] = snapshot.ColorGamma.ToString("0.00", CultureInfo.InvariantCulture);
            state["FG_COLOR_BLACK_WHITE"] = snapshot.ColorBlackWhite ? "1" : "0";
            if (snapshot.LutEnabled && snapshot.LutStrength>0)
            {
                state["FG_LUT_PATH"] = snapshot.LutPath;
                state["FG_LUT_STRENGTH"] = snapshot.LutStrength.ToString(CultureInfo.InvariantCulture);
            }

            string[] fgsimPresets = GrainControlCore.FgsimPresets;
            if(snapshot.Mode=="SVT" && grainMode>=3)
            {
                if(grainMode>5)throw new InvalidDataException("Invalid SVT grain mode");
                state["FG_GRAIN_ENGINE"]="AV1_METADATA";
                state["FG_AV1_GRAIN_MODE"]=new[]{"PRESET","ISO","TABLE"}[grainMode-3];
                state["FG_AV1_FORMAT"]=(snapshot.Av1FormatIndex+1).ToString(CultureInfo.InvariantCulture);
                state["FG_AV1_STOCK"]=(snapshot.Av1StockIndex+1).ToString(CultureInfo.InvariantCulture);
                state["FG_AV1_ISO"]=snapshot.Av1IsoValue.ToString(CultureInfo.InvariantCulture);
                state["FG_AV1_CHROMA"]=snapshot.Av1ChromaEnabled?"1":"0";
                if(grainMode==5)state["FG_AV1_GRAIN_TABLE"]=snapshot.Av1GrainTable;
            }
            else if (av1)
            {
                if (grainMode == 5)
                {
                    state["FG_GRAIN_ENGINE"]="PLATE";
                    state["FG_GRAIN_ROOT"]=snapshot.GrainRoot;
                    state["FG_HEVC_GRAIN_PATH"]=snapshot.GrainPlatePath;
                    state["FG_HEVC_GRAIN_TAG"]=MakeGrainTag(snapshot.GrainPlatePath);
                    state["FG_HEVC_STRENGTH_SEL"]=(snapshot.ScannedGrainStrengthIndex+1).ToString(CultureInfo.InvariantCulture);
                    state["FG_GRAIN_PLATE_STRENGTH"]=snapshot.ScannedGrainStrengthPercent.ToString(CultureInfo.InvariantCulture);
                }
                else if (grainMode == 3)
                {
                    state["FG_GRAIN_ENGINE"] = "PROCEDURAL";
                    state["FG_PROC_STRENGTH"] = snapshot.ProceduralStrength.ToString(CultureInfo.InvariantCulture);
                }
                else if (grainMode == 4)
                {
                    state["FG_GRAIN_ENGINE"] = "FGSIM";
                    state["FG_FGSIM_PRESET"] = fgsimPresets[Math.Max(0, Math.Min(3, snapshot.FgsimPresetIndex))];
                }
                else
                {
                    string[] av1Modes = new string[] { "PRESET", "ISO", "TABLE" };
                    state["FG_GRAIN_ENGINE"] = "NATIVE";
                    state["FG_AV1_GRAIN_MODE"] = av1Modes[Math.Max(0, Math.Min(2, grainMode))];
                    state["FG_AV1_FORMAT"] = (snapshot.Av1FormatIndex + 1).ToString(CultureInfo.InvariantCulture);
                    state["FG_AV1_STOCK"] = (snapshot.Av1StockIndex + 1).ToString(CultureInfo.InvariantCulture);
                    state["FG_AV1_ISO"] = snapshot.Av1IsoValue.ToString(CultureInfo.InvariantCulture);
                    state["FG_AV1_CHROMA"] = snapshot.Av1ChromaEnabled ? "1" : "0";
                    if (grainMode == 2) state["FG_AV1_GRAIN_TABLE"] = snapshot.Av1GrainTable;
                }
            }
            else
            {
                if (grainMode == 0)
                {
                    state["FG_GRAIN_ENGINE"] = "PROCEDURAL";
                    state["FG_PROC_STRENGTH"] = snapshot.ProceduralStrength.ToString(CultureInfo.InvariantCulture);
                }
                else if (grainMode == 2)
                {
                    state["FG_GRAIN_ENGINE"] = "FGSIM";
                    state["FG_FGSIM_PRESET"] = fgsimPresets[Math.Max(0, Math.Min(3, snapshot.FgsimPresetIndex))];
                }
                else
                {
                    state["FG_GRAIN_ENGINE"] = "NATIVE";
                    state["FG_GRAIN_ROOT"] = snapshot.GrainRoot;
                    state["FG_HEVC_GRAIN_PATH"] = snapshot.GrainPlatePath;
                    state["FG_HEVC_GRAIN_TAG"] = MakeGrainTag(snapshot.GrainPlatePath);
                    state["FG_HEVC_STRENGTH_SEL"] = (snapshot.ScannedGrainStrengthIndex + 1).ToString(CultureInfo.InvariantCulture);
                    state["FG_GRAIN_PLATE_STRENGTH"] = snapshot.ScannedGrainStrengthPercent.ToString(CultureInfo.InvariantCulture);
                }
            }
            return state;
        }

        private static SortedDictionary<string, string> BuildNoReencode(BridgeEnvironmentSnapshot snapshot)
        {
            int grainMode = snapshot.GrainMode;
            SortedDictionary<string, string> state = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            state["FG_STUDIO_MODE"] = "1";
            state["FG_AV1_GRAIN_STRENGTH"] = snapshot.Av1GrainStrength.ToString(CultureInfo.InvariantCulture);
            state["FG_PIXEL_GRAIN_STRENGTH"] = "100";
            state["FG_GRAIN_ENABLED"] = snapshot.NoReencode || snapshot.GrainEnabled ? "1" : "0";
            state["FG_TOOL_NO_PAUSE"] = "1";
            state["FG_TEMP_MODE"] = snapshot.TempMode;
            state["FG_TEMP_CUSTOM_DIR"] = snapshot.TempCustomDir;
            state["FG_TEMP_SPACE_CONFIRMED"] = "1";
            state["FG_OUTPUT_MODE"] = snapshot.OutputMode;
            state["FG_OUTPUT_CUSTOM_DIR"] = snapshot.OutputCustomDir;
            state["FG_OUTPUT_SPACE_CONFIRMED"] = "1";
            state["FG_CONTAINER"] = snapshot.Container;
            state["FG_MP4_FASTSTART"] = snapshot.Mp4Faststart ? "1" : "0";
            state["FG_AUDIO_MODE"] = snapshot.AudioMode;
            state["FG_AUDIO_BITRATE"] = snapshot.AudioBitrate;
            state["FG_AV1_MULTIPASS"] = snapshot.Av1Multipass;
            state["FG_HEVC_MULTIPASS"] = snapshot.HevcMultipass;
            state["FG_H264_MULTIPASS"]=snapshot.H264Multipass;
            state["FG_AV1_BFRAMES"]=snapshot.Av1BFrames;state["FG_AV1_BREF_MODE"]=snapshot.Av1BReference;state["FG_AV1_LOOKAHEAD"]=snapshot.Av1Lookahead;
            state["FG_HEVC_BFRAMES"]=snapshot.HevcBFrames;state["FG_H264_BFRAMES"]=snapshot.H264BFrames;
            state["FG_HEVC_BREF_MODE"]=snapshot.HevcBReference;state["FG_H264_BREF_MODE"]=snapshot.H264BReference;
            state["FG_HEVC_LOOKAHEAD"]=snapshot.HevcLookahead;state["FG_H264_LOOKAHEAD"]=snapshot.H264Lookahead;
            string[] av1Modes = new string[] { "PRESET", "ISO", "TABLE" };
            state["FG_AV1_GRAIN_MODE"] = av1Modes[Math.Max(0, Math.Min(2, grainMode))];
            state["FG_AV1_FORMAT"] = (snapshot.Av1FormatIndex + 1).ToString(CultureInfo.InvariantCulture);
            state["FG_AV1_STOCK"] = (snapshot.Av1StockIndex + 1).ToString(CultureInfo.InvariantCulture);
            state["FG_AV1_ISO"] = snapshot.Av1IsoValue.ToString(CultureInfo.InvariantCulture);
            state["FG_AV1_CHROMA"] = snapshot.Av1ChromaEnabled ? "1" : "0";
            if (grainMode == 2) state["FG_AV1_GRAIN_TABLE"] = snapshot.Av1GrainTable;
            if (!string.IsNullOrEmpty(snapshot.SourceGrainAction)) state["FG_AV1_SOURCE_GRAIN_ACTION"] = snapshot.SourceGrainAction;
            return state;
        }

        private static string MakeGrainTag(string path)
        {
            string stem = Path.GetFileNameWithoutExtension(path) ?? "SCAN";
            StringBuilder sb = new StringBuilder(stem.Length);
            bool underscore = false;
            foreach (char c in stem)
            {
                if (char.IsLetterOrDigit(c)) { sb.Append(c); underscore = false; }
                else if (!underscore && sb.Length > 0) { sb.Append('_'); underscore = true; }
            }
            string tag = sb.ToString().Trim('_');
            if (tag.Length == 0) tag = "SCAN";
            if (tag.Length > 48) tag = tag.Substring(0, 48).TrimEnd('_');
            return tag;
        }
    }

    // Global MP4 mux option, copied into the execution snapshot before each task.
    // Only call on MP4 output paths; MKV and intermediate files must not be modified.
    internal static class Mp4FaststartCore
    {
        internal static bool Enabled(IDictionary<string,string> state)
        {
            string value;
            return state != null && state.TryGetValue("FG_MP4_FASTSTART",out value) &&
                (value == "1" || string.Equals(value,"true",StringComparison.OrdinalIgnoreCase));
        }
        internal static void Add(ICollection<string> arguments,IDictionary<string,string> state)
        {
            if (!Enabled(state)) return;
            arguments.Add("-movflags");
            arguments.Add("+faststart");
        }
    }
    internal static class SharedGrainCore
    {
        internal const string PlatePtsGuard=",select='isnan(prev_selected_pts)+gt(pts,prev_selected_pts)'";
        // R09c: blend_vulkan can extend the main video's last frame at the same PTS.
        // Only the ordinary Plate boundary is covered; leave other composition clocks intact.
        internal static string ProtectPlatePts(string graph)
        {
            const string blend="[basevk][grainvk]blend_vulkan=all_mode=overlay:all_opacity=";
            int at=graph.IndexOf(blend,StringComparison.Ordinal);
            if(at<0||graph.Contains(PlatePtsGuard)||graph.Contains("[fgsfilm_"))return graph;
            int start=at+blend.Length,end=graph.IndexOf(',',start);
            double opacity;
            if(at!=graph.LastIndexOf(blend,StringComparison.Ordinal)||end<0||
                !double.TryParse(graph.Substring(start,end-start),NumberStyles.Float,CultureInfo.InvariantCulture,out opacity)||
                double.IsNaN(opacity)||opacity<0||opacity>1)return graph;
            string tail=graph.Substring(end);
            if(!tail.StartsWith(",hwdownload,format=p010le",StringComparison.Ordinal)&&
                !tail.StartsWith(",hwupload=derive_device=cuda",StringComparison.Ordinal)&&
                !tail.StartsWith(",setparams=range=",StringComparison.Ordinal))return graph;
            return graph.Insert(end,PlatePtsGuard);
        }
        // This is a metadata probe only; no encoded grain cache is created or selected.
        // Keep scaling when the dimensions cannot be established, preserving MOV compatibility.
        internal static bool NeedsPlateScaling(string ffprobe, string plate, int width, int height)
        {
            int plateWidth,plateHeight;
            return width<=0||height<=0||!TryProbePlateDimensions(ffprobe,plate,out plateWidth,out plateHeight)||
                plateWidth!=width||plateHeight!=height;
        }
        internal static bool TryProbePlateDimensions(string ffprobe,string plate,out int plateWidth,out int plateHeight)
        {
            plateWidth=0;plateHeight=0;
            try
            {
                string output, reason;
                if (!SharedFrucCore.Run(ffprobe, "-v error -select_streams v:0 -show_entries stream=width,height -of default=noprint_wrappers=1 " + SharedFrucCore.Quote(plate),
                    5000, out output, out reason)) return false;
                foreach (string raw in output.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string line = raw.Trim();
                    if (line.StartsWith("width=", StringComparison.Ordinal))
                        int.TryParse(line.Substring(6), NumberStyles.Integer, CultureInfo.InvariantCulture, out plateWidth);
                    else if (line.StartsWith("height=", StringComparison.Ordinal))
                        int.TryParse(line.Substring(7), NumberStyles.Integer, CultureInfo.InvariantCulture, out plateHeight);
                }
                return plateWidth>0&&plateHeight>0;
            }
            catch { return false; }
        }
        // Missing setting means enabled, including state produced before this option existed.
        internal static bool IsEnabled(IDictionary<string,string> state)
        { string value; return state == null || !state.TryGetValue("FG_GRAIN_ENABLED",out value) || value != "0"; }
        internal static string Engine(IDictionary<string,string> state)
        { string value; return !IsEnabled(state) ? "NONE" : state != null && state.TryGetValue("FG_GRAIN_ENGINE",out value) ? value.ToUpperInvariant() : ""; }
        internal static bool GrainTune(IDictionary<string,string> state,string key,bool addingGrain)
        {
            string value;if(state==null||!state.TryGetValue(key,out value))value="AUTO";
            if(value=="AUTO")return addingGrain;if(value=="ON")return true;if(value=="OFF")return false;
            throw new InvalidDataException("Invalid grain tune: "+key+" = "+value);
        }
        internal static void AddX264Tune(IList<string> args, bool enabled)
        { if(enabled) { args.Add("-tune"); args.Add("grain"); } }
        internal static string BuildWithoutGrain(string before, string lutEscaped, string opacity, string after)
        {
            if(string.IsNullOrEmpty(lutEscaped))return "[0:v:0]" + before + "format=p010le" + after + "[vout]";
            return LutStrengthCore.OptimizeGraph("[0:v:0]" + before + "format=gbrp16le,setpts=PTS-STARTPTS,split=2[lutorig][lutsrc];[lutsrc]lut3d=file='" +
                lutEscaped + "':interp=tetrahedral[lutgraded];[lutgraded][lutorig]blend=all_mode=normal:all_opacity=" +
                opacity + ",format=p010le" + after + "[vout]");
        }
        // AUTO preserves HDR for SVT/x265 unless the selected processing actually uses an SDR path.
        internal static bool CpuHdrToSdr(MediaProbeInfo info,IDictionary<string,string> state)
        {
            if(info==null||!info.IsHdr)return false;
            string policy,mode,interpolate,engine;
            state.TryGetValue("FG_HDR_POLICY",out policy);state.TryGetValue("FG_MODE",out mode);
            if(string.Equals(policy,"SDR",StringComparison.OrdinalIgnoreCase))return true;
            if(string.Equals(policy,"PRESERVE",StringComparison.OrdinalIgnoreCase))return false;
            if(mode!="SVT"&&mode!="X265")return true; // x264 keeps its established policy.
            state.TryGetValue("FG_SVP_INTERPOLATE",out interpolate);state.TryGetValue("FG_INTERPOLATION_ENGINE",out engine);
            return Engine(state)=="FGSIM"||
                (interpolate=="1"&&!string.Equals(engine,"FRUC",StringComparison.OrdinalIgnoreCase) &&
                 !(info.IsInterlaced && (string.IsNullOrEmpty(engine) || string.Equals(engine,"SVP",StringComparison.OrdinalIgnoreCase))) &&
                 !SharedInterpolationBypassCore.AutoHdrSvpReady(info,state));
        }
        internal static bool ValidateHdr(MediaProbeInfo info, IDictionary<string,string> state, out string reason)
        {
            reason=""; string policy, color, lut;
            if(info==null || !info.IsHdr)return true;
            state.TryGetValue("FG_HDR_POLICY",out policy); state.TryGetValue("FG_COLOR_ENABLED",out color); state.TryGetValue("FG_LUT_PATH",out lut);
            string originalLut; if(state.TryGetValue(ColorGradeCore.OriginalLutKey,out originalLut))lut=originalLut;
            string mode;state.TryGetValue("FG_MODE",out mode);
            if(string.Equals(policy,"PRESERVE",StringComparison.OrdinalIgnoreCase) && (mode=="X264" || mode=="H264") && (color=="1" || !string.IsNullOrWhiteSpace(lut)))
            { reason="HDR 保留与当前 SDR 调色/LUT 不兼容；请选择 AUTO/转 SDR，或关闭调色/LUT。 / HDR Preserve conflicts with SDR color/LUT processing."; return false; }
            return true;
        }
        internal static void Attach(BridgeExecutionRequest request, bool noReencode)
        {
            if(request==null)return;
            bool enabled=noReencode || IsEnabled(request.Environment);
            request.ExecutionNotice=(request.ExecutionNotice ?? "") + Environment.NewLine + (enabled ? "颗粒：开启 / Grain: enabled" : "颗粒：关闭 / Grain: disabled (no grain removal)");
        }
    }

}

namespace FilmGrainStudioPreview
{
    internal sealed class AudioTrackInfo
    {
        public int StreamIndex;
        public string Codec = "";
        public long BitRate;
        public int Channels;
        public string SampleRate = "";
        public bool Estimated;
    }

    // Output audio policy is independent of the video encoder and container selector.
    internal static class AudioOutputCore
    {
        internal static string Get(IDictionary<string,string> state,string key,string fallback)
        { string v;return state!=null && state.TryGetValue(key,out v)&&!string.IsNullOrWhiteSpace(v)?v.ToUpperInvariant():fallback; }
        internal static List<AudioTrackInfo> Tracks(MediaProbeInfo info)
        {
            if(info==null)throw new InvalidOperationException("Audio source metadata is missing.");
            if(info.AudioTracks.Count>0)return info.AudioTracks;
            if(!info.HasAudio)return new List<AudioTrackInfo>();
            long rate;long.TryParse(info.AudioBitRate,out rate);
            return new List<AudioTrackInfo>{new AudioTrackInfo{Codec=info.AudioCodec,BitRate=rate,Channels=info.Channels,SampleRate=info.SampleRate}};
        }
        internal static bool Mp4Copy(string codec)
        {return codec=="aac"||codec=="mp3"||codec=="ac3"||codec=="eac3";}
        // Packetized optical-disc LPCM is not native Matroska PCM.
        // Keep the existing MKV policy except for these reproduced mux failures.
        internal static bool MkvCopy(string codec)
        {return codec!="pcm_dvd"&&codec!="pcm_bluray";}
        internal static void Validate(IDictionary<string,string> state)
        {
            string mode=Get(state,"FG_AUDIO_MODE","FGS"),rate=Get(state,"FG_AUDIO_BITRATE","256");
            if(mode!="FGS"&&mode!="SMART"&&mode!="COPY"&&mode!="AAC")throw new InvalidOperationException("Invalid audio mode: "+mode);
            if(rate!="SOURCE"&&rate!="128"&&rate!="160"&&rate!="192"&&rate!="256"&&rate!="320")throw new InvalidOperationException("Invalid AAC bitrate: "+rate);
        }
        internal static bool Copy(AudioTrackInfo track,string mode,bool mkv,bool stereo)
        {
            bool compatible=mkv?MkvCopy(track.Codec):Mp4Copy(track.Codec);
            if(mode=="COPY") {
                if(!compatible)throw new InvalidOperationException((mkv?"MKV":"MP4")+" 音频兼容策略不允许复制 "+track.Codec+"；请选择智能保留或 AAC。 / Copy policy rejects this codec; choose Smart or AAC.");
                if(stereo&&track.Channels>2)throw new InvalidOperationException("独立烘焙输出要求双声道，不能直接复制多声道音轨；请选择智能或 AAC。 / Stereo output requires audio conversion.");
                return true;
            }
            if(mode=="FGS")return mkv&&compatible;
            return mode=="SMART"&&compatible&&(!stereo||track.Channels<=2);
        }
        internal static int Rate(AudioTrackInfo track,IDictionary<string,string> state)
        {
            string value=Get(state,"FG_AUDIO_BITRATE","256");if(value!="SOURCE")return int.Parse(value,CultureInfo.InvariantCulture);
            if(track.BitRate<=0)return track.Channels>2?384:track.Channels==1?64:128;
            int[] rates={32,40,48,56,64,80,96,112,128,160,192,224,256,320,384,448,512};
            double kb=track.BitRate/1000.0;int result=rates[0];foreach(int r in rates)if(Math.Abs(kb-r)<Math.Abs(kb-result))result=r;return result;
        }
        internal static void Apply(List<string> args,IDictionary<string,string> state,MediaProbeInfo source,bool mkv,bool stereo,bool firstOnly)
        {
            Validate(state);string mode=Get(state,"FG_AUDIO_MODE","FGS");
            if(args.Contains("-an"))return;
            var tracks=Tracks(source);if(tracks.Count==0)return;
            if(mode=="FGS"&&Get(state,"FG_AUDIO_BITRATE","256")=="256")
            {
                bool needsConversion=false;
                if(mkv)for(int i=0;i<(firstOnly?1:tracks.Count);i++)
                    if(!MkvCopy(tracks[i].Codec)){needsConversion=true;break;}
                if(!needsConversion)return; // Preserve old arguments for all unaffected default routes.
            }
            for(int i=0;i<args.Count-1;i++)if(args[i]=="-c:a"||args[i]=="-b:a"||args[i]=="-ac"||args[i]=="-ar"){args.RemoveRange(i,2);i--;}
            var extra=new List<string>();int count=firstOnly?1:tracks.Count;
            for(int i=0;i<count;i++){
                var track=tracks[i];string spec=":a:"+i.ToString(CultureInfo.InvariantCulture);
                if(Copy(track,mode,mkv,stereo))extra.AddRange(new[]{"-c"+spec,"copy"});
                else {
                    extra.AddRange(new[]{"-c"+spec,"aac","-b"+spec,Rate(track,state).ToString(CultureInfo.InvariantCulture)+"k"});
                    if(stereo)extra.AddRange(new[]{"-ac"+spec,"2","-ar"+spec,"48000"});
                }
            }
            args.InsertRange(args.Count-1,extra);
        }
        internal static MediaProbeInfo Derived(MediaProbeInfo source,IDictionary<string,string> state,bool mkv)
        {
            var result=new MediaProbeInfo{HasAudio=source.HasAudio};string mode=Get(state,"FG_AUDIO_MODE","FGS");
            foreach(var t in Tracks(source))result.AudioTracks.Add(new AudioTrackInfo{StreamIndex=t.StreamIndex,Codec=Copy(t,mode,mkv,false)?t.Codec:"aac",BitRate=Copy(t,mode,mkv,false)?t.BitRate:Rate(t,state)*1000L,Channels=t.Channels,SampleRate=t.SampleRate,Estimated=t.Estimated});
            return result;
        }
        internal static void EstimateMissing(string path,string probe,MediaProbeInfo source,IDictionary<string,string> state)
        {
            Validate(state);if(Get(state,"FG_AUDIO_BITRATE","256")!="SOURCE"||Get(state,"FG_AUDIO_MODE","FGS")=="COPY")return;
            bool needed=false;foreach(var t in Tracks(source))if(t.BitRate<=0)needed=true;if(!needed)return;
            string output,error;var args=new List<string>{"-v","error","-select_streams","a","-read_intervals","%+#128","-show_packets","-show_entries","packet=stream_index,size,duration_time","-of","json",path};
            if(!SharedFrucCore.Run(probe,SharedFrucCore.JoinArguments(args),15000,out output,out error))return;
            try {
                var json=new System.Web.Script.Serialization.JavaScriptSerializer{MaxJsonLength=4194304};var data=json.DeserializeObject(output) as Dictionary<string,object>;object raw;
                if(data==null||!data.TryGetValue("packets",out raw))return;
                var bytes=new Dictionary<int,double>();var seconds=new Dictionary<int,double>();
                foreach(object item in (System.Collections.IEnumerable)raw){var packet=item as Dictionary<string,object>;object index,size,duration;int n;double b,d;
                    if(packet==null||!packet.TryGetValue("stream_index",out index)||!packet.TryGetValue("size",out size)||!packet.TryGetValue("duration_time",out duration)||!int.TryParse(Convert.ToString(index),out n)||!double.TryParse(Convert.ToString(size),NumberStyles.Float,CultureInfo.InvariantCulture,out b)||!double.TryParse(Convert.ToString(duration),NumberStyles.Float,CultureInfo.InvariantCulture,out d)||d<=0)continue;
                    if(!bytes.ContainsKey(n)){bytes[n]=0;seconds[n]=0;}bytes[n]+=b;seconds[n]+=d;
                }
                foreach(var t in source.AudioTracks)if(t.BitRate<=0&&seconds.ContainsKey(t.StreamIndex)&&seconds[t.StreamIndex]>0){t.BitRate=(long)(bytes[t.StreamIndex]*8/seconds[t.StreamIndex]);t.Estimated=true;}
            }catch { } // Unknown rates use the documented channel-based fallback, never total file bitrate.
        }
        internal static string Notice(MediaProbeInfo source,IDictionary<string,string> state)
        {
            string mode=Get(state,"FG_AUDIO_MODE","FGS"),rate=Get(state,"FG_AUDIO_BITRATE","256");
            bool mkv=Get(state,"FG_CONTAINER","")=="MKV"&&Get(state,"FG_MODE","")!="AV1BAKE";
            var tracks=Tracks(source);
            if(mode=="FGS"&&rate=="256")
            {
                bool needsConversion=false;
                if(mkv)foreach(var t in tracks)if(!MkvCopy(t.Codec)){needsConversion=true;break;}
                if(!needsConversion)return "";
            }
            var text=new StringBuilder("[Audio] mode="+mode+" AAC="+rate+"; copy keeps original bitrate; conservative MP4 copy codecs: AAC/MP3/AC3/EAC3.");int i=0;
            foreach(var t in tracks){
                text.Append(" a:"+(i++)+" "+t.Codec+" "+t.BitRate+"bps");
                if(mkv&&!MkvCopy(t.Codec)&&mode!="COPY")text.Append(" -> AAC "+Rate(t,state)+"k (MKV optical-disc PCM incompatible)");
                else if(rate=="SOURCE")text.Append("; AAC target if transcoded="+Rate(t,state)+"k ("+(t.Estimated?"estimated from <=128 packets":t.BitRate>0?"source metadata":"unknown; channel-based fallback")+")");
            }
            return text.ToString();
        }
    }

    internal static class NvencMultipassCore
    {
        internal static void Apply(List<string> args,IDictionary<string,string> state,string codec,HardwareCapabilitySnapshot caps)
        {
            string choice=AudioOutputCore.Get(state,"FG_"+codec+"_MULTIPASS","FGS");if(choice=="FGS")return;
            if(choice!="DISABLED"&&choice!="QRES"&&choice!="FULLRES")throw new InvalidOperationException("Invalid NVENC multipass: "+choice);
            bool supported=choice=="DISABLED"||(caps!=null&&(codec=="AV1"?(choice=="QRES"?caps.Av1MultipassQres:caps.Av1MultipassFullres):(codec=="H264"?(choice=="QRES"?caps.H264MultipassQres:caps.H264MultipassFullres):(choice=="QRES"?caps.HevcMultipassQres:caps.HevcMultipassFullres))));
            if(!supported)throw new InvalidOperationException(codec+" NVENC 不支持所选 Multipass；请使用 FGS 推荐或支持的选项。 / Requested multipass unsupported.");
            for(int i=0;i<args.Count-1;i++)if(args[i]=="-multipass"){args.RemoveRange(i,2);i--;}
            args.AddRange(new[]{"-multipass",choice.ToLowerInvariant()});
        }
    }
    internal static class NvencMainOptionsCore
    {
        internal static void Set(List<string> args,string name,string value)
        {
            for(int i=0;i<args.Count-1;i++)if(args[i]==name){args.RemoveRange(i,2);i--;}
            if(value!=null)args.AddRange(new[]{name,value});
        }
        internal static void Apply(List<string> args,IDictionary<string,string> state,string codec,HardwareCapabilitySnapshot caps)
        {
            bool h264=codec=="H264",av1=codec=="AV1";
            if(av1&&AudioOutputCore.Get(state,"FG_SPEED","")=="UHQ")return;
            string prefix="FG_"+codec+"_";
            string frames=AudioOutputCore.Get(state,prefix+"BFRAMES","FGS"),reference=AudioOutputCore.Get(state,prefix+"BREF_MODE","FGS"),lookahead=AudioOutputCore.Get(state,prefix+"LOOKAHEAD","FGS");
            int count;
            if(frames!="FGS")
            {
                if(!int.TryParse(frames,out count)||count<0||count>4)throw new InvalidOperationException("Invalid B-frame count: "+frames);
                if(count>0&&(caps==null||!(av1?caps.Av1BFrames:h264?caps.H264BFrames:caps.HevcBFrames)))throw new InvalidOperationException(codec+" does not support requested B frames.");
                Set(args,"-bf",frames);
                if(count<2)Set(args,"-b_ref_mode",null);
            }
            if(reference!="FGS")
            {
                reference=reference.ToLowerInvariant();
                if(reference!="disabled"&&reference!="middle")throw new InvalidOperationException("Invalid B reference: "+reference);
                if(reference!="disabled"&&((frames=="0"||frames=="1")||caps==null||!(av1?caps.Av1BReference:h264?caps.H264BReference:caps.HevcBReference)))throw new InvalidOperationException(codec+" B reference requires supported B frames.");
                Set(args,"-b_ref_mode",reference);
            }
            if(lookahead!="FGS")
            {
                if(!int.TryParse(lookahead,out count)||count<0||count>32)throw new InvalidOperationException("Invalid lookahead: "+lookahead);
                if(count>0&&(caps==null||!(av1?caps.Av1Lookahead:h264?caps.H264Lookahead:caps.HevcLookahead)))throw new InvalidOperationException(codec+" does not support lookahead.");
                Set(args,"-rc-lookahead",lookahead);
                if(count==0){Set(args,"-b_adapt",null);Set(args,"-no-scenecut",null);}
            }
            // AV1 SFE is already set by its existing encoder builder.
            if(av1)return;
            int engines;int.TryParse(AudioOutputCore.Get(state,"FG_SFE_ENGINES","0"),out engines);
            if(engines>0&&(h264||caps==null||engines<2||engines>caps.HevcSplitEncodeMaxEngines))throw new InvalidOperationException(codec+" split-frame encoding is unavailable.");
            // Explicitly disable HEVC implicit SFE when the checkbox is off.
            if(!h264&&caps!=null&&caps.HevcSplitEncodeMaxEngines>=2)Set(args,"-split_encode_mode",engines>0?engines.ToString(CultureInfo.InvariantCulture):"disabled");
        }
    }
    // Common final rate-control boundary. Does not alter grain, filters or advanced options.
    internal static class NvencRateControlCore
    {
        private static readonly Dictionary<string,string> helpCache=new Dictionary<string,string>();
        internal static bool IsCq(IDictionary<string,string> state)
        {
            string codec=AudioOutputCore.Get(state,"FG_MODE","");
            return (codec=="AV1"||codec=="HEVC"||codec=="H264") && AudioOutputCore.Get(state,"FG_NVENC_RATE_CONTROL","VBR")=="CQ";
        }
        internal static string Recommend(string codec,bool highMotion,bool grain)
        {
            // A conservative starting point; never infer scene complexity from resolution or bitrate.
            int value=codec=="AV1"?25:codec=="HEVC"?22:20;
            return (value-(highMotion?1:0)-(grain?1:0)).ToString(CultureInfo.InvariantCulture);
        }
        internal static int Limit(IDictionary<string,string> state)
        {
            if(AudioOutputCore.Get(state,"FG_NVENC_CQ_LIMIT_ENABLED","FALSE")!="TRUE")return 0;
            int value;
            if(!int.TryParse(AudioOutputCore.Get(state,"FG_NVENC_CQ_MAXRATE",""),NumberStyles.Integer,CultureInfo.InvariantCulture,out value)||value<1||value>2000)
                throw new InvalidDataException("CQ maximum bitrate must be 1..2000 Mbps.");
            return value;
        }
        internal static bool TryQuality(string codec,string text,out double quality)
        {
            return double.TryParse(text,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out quality)
                && !double.IsNaN(quality)&&!double.IsInfinity(quality)&&quality>=1&&quality<=(codec=="AV1"?63:51);
        }
        internal static string Quality(IDictionary<string,string> state)
        {
            double quality;
            if(!TryQuality(AudioOutputCore.Get(state,"FG_MODE",""),AudioOutputCore.Get(state,"FG_NVENC_CQ",""),out quality))
                throw new InvalidDataException("Invalid NVENC CQ target (0 is automatic, not a numeric quality target).");
            return quality.ToString("R",CultureInfo.InvariantCulture);
        }
        internal static string FileToken(IDictionary<string,string> state,long bitrate)
        {return IsCq(state)?"CQ"+Quality(state):bitrate.ToString(CultureInfo.InvariantCulture)+"k";}
        internal static string Notice(IDictionary<string,string> state)
        {
            string codec=AudioOutputCore.Get(state,"FG_MODE","");
            if(codec!="AV1"&&codec!="HEVC"&&codec!="H264")return "";
            return IsCq(state)?"[NVENC rate control] codec="+codec+" mode=CQ user_target="+Quality(state)+" user_selection="+AudioOutputCore.Get(state,"FG_NVENC_CQ_USER",Quality(state))+" maxrate_Mbps="+Limit(state)+" rc=vbr b:v=0; bitrate/size variable; manual CQ unchanged; AUTO applies documented motion/grain adjustment.":
                "[NVENC rate control] codec="+codec+" mode=VBR bitrate_policy="+AudioOutputCore.Get(state,"FG_BITRATE_MODE","MANUAL")+"; see final command for resolved bitrate.";
        }
        internal static void Apply(List<string> args,IDictionary<string,string> state)
        {
            string mode=AudioOutputCore.Get(state,"FG_NVENC_RATE_CONTROL","VBR");
            if(mode!="CQ"&&mode!="VBR")throw new InvalidDataException("Invalid NVENC rate-control mode: "+mode);
            if(!IsCq(state))return; // preserve the exact verified VBR argument order and defaults
            string quality=Quality(state);
            foreach(string key in new[]{"-rc","-b:v","-maxrate","-maxrate:v","-bufsize","-bufsize:v","-cq"})
                NvencMainOptionsCore.Set(args,key,null);
            args.AddRange(new[]{"-rc","vbr","-cq",quality,"-b:v","0"});
            int limit=Limit(state);if(limit>0)args.AddRange(new[]{"-maxrate",limit+"M","-bufsize",(limit*2)+"M"});
        }
        internal static void RequireSupport(string ffmpeg,IDictionary<string,string> state)
        {
            if(!IsCq(state))return;
            string encoder=AudioOutputCore.Get(state,"FG_MODE","").ToLowerInvariant()+"_nvenc";
            var file=new FileInfo(ffmpeg);
            string key=Path.GetFullPath(ffmpeg)+"|"+file.Length+"|"+file.LastWriteTimeUtc.Ticks+"|"+encoder;
            string help;
            lock(helpCache) {
                if(!helpCache.TryGetValue(key,out help)) {
                    string reason;
                    if(!SharedFrucCore.Run(ffmpeg,"-hide_banner -h encoder="+encoder,10000,out help,out reason))
                        throw new InvalidDataException("Cannot inspect CQ support for "+encoder+": "+reason);
                    helpCache[key]=help;
                }
            }
            var match=System.Text.RegularExpressions.Regex.Match(help,@"(?m)^\s*-cq\s+<[^>]+>[^\r\n]*\(from 0 to ([0-9]+)\)");
            double maximum,quality=double.Parse(Quality(state),CultureInfo.InvariantCulture);
            if(!match.Success||!double.TryParse(match.Groups[1].Value,NumberStyles.Integer,CultureInfo.InvariantCulture,out maximum)||quality>maximum||!SharedFrucCore.HasOption(help,"-rc"))
                throw new InvalidDataException(encoder+" / "+ffmpeg+": installed FFmpeg does not advertise the requested CQ "+quality+"; inspect -h encoder="+encoder+". No VBR fallback.");
        }
    }

}

namespace FilmGrainStudioPreview
{
    // Presentation order only. Stored indexes remain compatible with existing presets/queues.
    internal static class SvtGrainOrderCore
    {
        private static readonly int[] DisplayToStored={3,4,1,5,0,2};
        // Cross-backend conversion uses semantic IDs, never presentation positions.
        internal static int FromAv1(int stored) { return new[]{3,4,5,0,2,1}[stored]; }
        internal static int ToAv1(int stored) { return new[]{3,5,4,0,1,2}[stored]; }
        // The pixel-only menu swaps Scan and Digital; applying twice restores the stored ID.
        internal static int PixelIndex(int index) { return new[]{1,0,2}[index]; }
        internal static int StoredIndex(int display)
        {
            if(display<0||display>=DisplayToStored.Length)throw new System.ArgumentOutOfRangeException("display");
            return DisplayToStored[display];
        }
        internal static int DisplayIndex(int stored)
        {
            int result=System.Array.IndexOf(DisplayToStored,stored);
            if(result<0)throw new System.ArgumentOutOfRangeException("stored");
            return result;
        }
    }
}

namespace FilmGrainStudioPreview
{
    // Shared by native encoders and the color preview. HDR controls operate on
    // normalized, transfer-encoded signal values; no implicit tone mapping.
    internal static class HdrColorProcessingCore
    {
        private static string Get(System.Collections.Generic.IDictionary<string,string> s,string key)
        {string v;return s!=null&&s.TryGetValue(key,out v)?v??"":"";}
        // The caller resolves mandatory SDR fallbacks before evaluating the native route.
        internal static bool NvencToSdr(MediaProbeInfo info, IDictionary<string,string> state)
        {
            if (info == null || !info.IsHdr) return false;
            if (RifeHevcCore.Selected(state)) return RifeFilteredCore.ToSdr(info,state);
            string policy = Get(state,"FG_HDR_POLICY");
            if (string.Equals(policy,"PRESERVE",StringComparison.OrdinalIgnoreCase)) return false;
            return string.Equals(policy,"SDR",StringComparison.OrdinalIgnoreCase) ||
                string.Equals(Get(state,"FG_MODE"),"H264",StringComparison.OrdinalIgnoreCase) ||
                SharedGrainCore.Engine(state)=="FGSIM" ||
                (string.Equals(policy,"AUTO",StringComparison.OrdinalIgnoreCase) &&
                 Get(state,"FG_SVP_INTERPOLATE")=="1" &&
                 !string.Equals(Get(state,"FG_INTERPOLATION_ENGINE"),"FRUC",StringComparison.OrdinalIgnoreCase) &&
                 !SharedInterpolationBypassCore.AutoHdrSvpReady(info,state) &&
                 !NvencInterpolationCore.Hdr10Eligible(info,state));
        }

        private static string F(double n){return n.ToString("0.################",System.Globalization.CultureInfo.InvariantCulture);}
        private static double Number(System.Collections.Generic.IDictionary<string,string> s,string key)
        {
            double n;if(!double.TryParse(Get(s,key),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out n)||double.IsNaN(n)||double.IsInfinity(n))
                throw new System.IO.InvalidDataException("Invalid HDR color value: "+key);
            return n;
        }
        internal static string Cc(System.Collections.Generic.IDictionary<string,string> s,MediaProbeInfo info)
        {
            if(Get(s,"FG_COLOR_ENABLED")!="1")return "";
            double c=Number(s,"FG_COLOR_CONTRAST"),b=Number(s,"FG_COLOR_BRIGHTNESS"),sat=Number(s,"FG_COLOR_SATURATION"),g=Number(s,"FG_COLOR_GAMMA");
            if(g<=0)throw new System.IO.InvalidDataException("HDR gamma must be greater than zero");
            bool bw=Get(s,"FG_COLOR_BLACK_WHITE")=="1";
            if(c==1&&b==0&&sat==1&&g==1&&!bw)return "";
            bool full=info!=null&&(info.ColorRange=="pc"||info.ColorRange=="jpeg");
            string black=full?"0":"4096",span=full?"65535":"56064";
            string y="val";
            if(c!=1||b!=0||g!=1) {
                y="clip(((val-"+black+")/"+span+"-0.5)*("+F(c)+")+0.5+("+F(b)+"),0,1)";
                if(g!=1)y="pow("+y+",1/"+F(g)+")";
                y=black+"+"+span+"*("+y+")";
            }
            string uv=bw?"32768":sat==1?"val":"clip((val-32768)*("+F(sat)+")+32768,0,65535)";
            return "format=yuv444p16le,lutyuv=y='"+y+"':u='"+uv+"':v='"+uv+"',";
        }
        internal static string Lut(MediaProbeInfo info,string escapedPath,string opacity)
        {
            string prefix=RgbInput(info)+",";
            string lut="lut3d=file='"+escapedPath+"':interp=tetrahedral";
            if(opacity!="1.00"&&opacity!="1")lut="split=2[fgshdrlutorig][fgshdrlutsrc];[fgshdrlutsrc]"+lut+"[fgshdrlutgraded];[fgshdrlutgraded][fgshdrlutorig]blend=all_mode=normal:all_opacity="+opacity;
            return prefix+lut+","+RgbOutput(info)+",";
        }
        private static string Matrix(MediaProbeInfo info)
        {
            string matrix=info.ColorSpace;
            return string.IsNullOrEmpty(matrix)||matrix=="unknown"||matrix=="reserved"?"bt2020nc":matrix;
        }
        private static string Range(MediaProbeInfo info)
        {return info.ColorRange=="pc"||info.ColorRange=="jpeg"?"pc":"tv";}
        internal static string RgbInput(MediaProbeInfo info)
        {
            // Preserve PQ/HLG code values while changing only matrix and range.
            return "zscale=matrixin="+Matrix(info)+":matrix=gbr:rangein="+Range(info)+":range=pc,format=gbrp16le";
        }
        internal static string RgbOutput(MediaProbeInfo info)
        {
            return "zscale=matrixin=gbr:matrix="+Matrix(info)+":rangein=pc:range="+Range(info)+
                ",format=yuv420p10le"+SvtHdr10Core.ColorFilter(info);
        }
        internal static string DisplayToSdr(MediaProbeInfo info,string tone,string settings = "")
        {
            if(tone!="mobius"&&tone!="reinhard"&&tone!="gamma"&&tone!="linear"&&tone!="clip")tone="hable";
            var args=SharedHdrPreprocessCore.BuildTunedToSdr("preview-input","preview-output",info,tone,false,"",settings);
            return args[args.IndexOf("-vf")+1];
        }
        internal static void Notice(BridgeExecutionRequest request,MediaProbeInfo info,System.Collections.Generic.IDictionary<string,string> state,bool preserve)
        {
            if(!preserve||(Get(state,"FG_COLOR_ENABLED")!="1"&&string.IsNullOrWhiteSpace(Get(state,"FG_LUT_PATH"))))return;
            request.ExecutionNotice=(request.ExecutionNotice??"")+System.Environment.NewLine+
                "[HDR color/LUT] high-depth encoded-signal processing; no tone mapping. LUT assumes source HDR input/output color domain. Source static metadata follows existing retention rules and is not remeasured after grading. Color-window JPEG is an SDR display conversion, not an HDR luminance reference.";
        }
    }
}
