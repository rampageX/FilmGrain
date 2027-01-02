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

namespace FilmGrainStudioPreview
{
    internal sealed class FgsConfig
    {
        private readonly string configPath;
        private readonly string defaultPath;
        private readonly Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> defaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private static readonly KeyValuePair<string, string[]>[] Sections = new KeyValuePair<string, string[]>[]
        {
            new KeyValuePair<string, string[]>("Preprocessing", new[] { "RESIZE_MODE", "RESIZE_WIDTH", "RESIZE_HEIGHT", "RESIZE_KEEP_ASPECT", "RESIZE_ALGORITHM", "RESIZE_FACTOR", ResizeCore.CropAfterKey, ResizeCore.CropMarginsKey, "PRE_BILATERAL_ENABLED", "PRE_BILATERAL_SIGMA_S", "PRE_BILATERAL_SIGMA_R", "PRE_BILATERAL_PLANES" }),
            new KeyValuePair<string, string[]>("Advanced.EncoderAQ", new[] { "HEVC_SPATIAL_AQ", "HEVC_TEMPORAL_AQ", "H264_SPATIAL_AQ", "H264_TEMPORAL_AQ" }),
            new KeyValuePair<string, string[]>("AV1Bake", new[] { "BAKE_ENCODER", "BAKE_GPU_DECODE", "BAKE_AUTO_BITRATE", "BAKE_BITRATE", "BAKE_HEVC_PRESET", "BAKE_H264_PRESET", "BAKE_HEVC_SFE", "BAKE_HEVC_RATE_CONTROL", "BAKE_HEVC_CQ", "BAKE_H264_RATE_CONTROL", "BAKE_H264_CQ", "BAKE_X265_RATE_CONTROL", "BAKE_X265_CRF", "BAKE_X264_RATE_CONTROL", "BAKE_X264_CRF" }),
            new KeyValuePair<string, string[]>("Paths", new string[] { "NVENC_DIR", "FFMPEG_DIR", "FRUC_FFMPEG_SAME_AS_MAIN", "FRUC_FFMPEG_PATH", "GRAV1SYNTH", "GRAIN_ROOT", "LUT_ROOT", "TEMP_MODE", "TEMP_CUSTOM_DIR", "OUTPUT_MODE", "OUTPUT_CUSTOM_DIR" }),
            new KeyValuePair<string, string[]>("General", new string[] { "LANGUAGE", "UI_THEME", "MAIN_WINDOW", "MAIN_WINDOW_COMPACT", "PREPROCESS_WINDOW", "GRAIN_WORKSHOP_SIZE", "SETUP_VERSION", "NETWORK_PROXY_MODE", "NETWORK_PROXY_URL", "LOG_ENTRY_LIMIT", "CINEMATIC_STYLE_ENABLED", FilmBorderCatalogCore.ImportLastWidthKey, FilmBorderCatalogCore.ImportLastHeightKey, "GRAIN_ENABLED", "AV1_GRAIN_STRENGTH", "AV1_COPY_FAST", "AV1_COPY_FULL_VERIFY", "OUTPUT_PREVIEW_AUTO_OPEN", "MP4_FASTSTART" }),
            new KeyValuePair<string, string[]>("LUTGallery", new string[] { "SMART_FILTER_ENABLED", "LUT_GALLERY_SIZE", "LUT_GALLERY_CLIENT_SIZE", "LUT_GALLERY_FIXED", G04cLutCore.ConfigKey }),
            new KeyValuePair<string, string[]>("Advanced.RateControl", new[] { "NVENC_AV1_RATE_CONTROL", "NVENC_AV1_CQ", "NVENC_HEVC_RATE_CONTROL", "NVENC_HEVC_CQ", "NVENC_H264_RATE_CONTROL", "NVENC_H264_CQ", "NVENC_AV1_CQ_LIMIT_ENABLED", "NVENC_AV1_CQ_MAXRATE", "NVENC_HEVC_CQ_LIMIT_ENABLED", "NVENC_HEVC_CQ_MAXRATE", "NVENC_H264_CQ_LIMIT_ENABLED", "NVENC_H264_CQ_MAXRATE", "NVENC_AV1_CQ_AUTO", "NVENC_HEVC_CQ_AUTO", "NVENC_H264_CQ_AUTO" }),
            new KeyValuePair<string, string[]>("Advanced.Encoding", new string[] { "QTGMC_PARITY", "QTGMC_MODE", "GPU_DECODE", "CPU_CODEC", "CPU_SVT_TUNING", "CPU_SVT_GRAIN_TUNE", "CPU_SVT_TUNE", "CPU_SVT_DAALA", "CPU_SVT_DAALA_RD", "CPU_SVT_DAALA_FILTERING", "CPU_SVT_FILM_GRAIN", "CPU_SVT_FGS_SEED", "CPU_SVT_FGS_MULTIPLIER", "CPU_SVT_SCD", "CPU_SVT_MIN_KEYINT", "CPU_SVT_AUTO_TILING", "CPU_SVT_LOW_MEMORY", "CPU_X265_GRAIN_TUNE", "X264_GRAIN_TUNE", "CPU_SVT_PRESET", "CPU_X265_PRESET", "CPU_X265_THREADED_ME", "CPU_SVT_RATE_CONTROL", "CPU_SVT_CQ", "CPU_SVT_CQ_AUTO", "CPU_X265_RATE_CONTROL", "CPU_X265_CQ", "CPU_X265_CQ_AUTO", "H264_HIGH10", "X264_RATE_MODE", "X264_PRESET", "NVENC_SPATIAL_AQ", "NVENC_TEMPORAL_AQ", "AUDIO_MODE", "AUDIO_BITRATE", "AV1_MULTIPASS", "HEVC_MULTIPASS", "H264_MULTIPASS", "AV1_BFRAMES", "HEVC_BFRAMES", "H264_BFRAMES", "AV1_BREF_MODE", "HEVC_BREF_MODE", "H264_BREF_MODE", "AV1_LOOKAHEAD", "HEVC_LOOKAHEAD", "H264_LOOKAHEAD" }),
            new KeyValuePair<string, string[]>("Advanced.Interpolation", new string[] { "SVP_PRESET", "SVP_ALGO", "SVP_ANALYSE", "SVP_MASK_AREA", "SVP_SPEED", "SVP_TUNING", "SVP_BLOCK_SIZE", "SVP_HDR_BACKEND", "SVP_EXACT", "SVP_LEAN", "SVP_DEDUP", "SVP_STILL", "SVP_STILL_LIMIT", "SVP_STILL_EDGE", "SVP_STILL_TOLERANCE", "SVP_PEEL", "SVP_PEEL_LIMIT", "NVENC_AI_MODE", "RIFE_MODEL", "ECHO_SCENE_THRESHOLD", "ECHO_SYNTH_SCALE", "ECHO_GRAIN_AWARE", "ECHO_BIDIRECTIONAL", MvuBackendCore.ConfigKey, "FRUC_PERF", "FRUC_GRID", "INTERPOLATION_TARGET_FPS" }),
            new KeyValuePair<string, string[]>("Advanced.HDR", new string[] { "HDR_POLICY", "TONE_MAP_ALGO", HdrToneSettings.Key("hable"), HdrToneSettings.Key("mobius"),
                HdrToneSettings.Key("reinhard"), HdrToneSettings.Key("gamma"), HdrToneSettings.Key("linear"), HdrToneSettings.Key("clip"), HdrToneSettings.Key("spline"), HdrToneSettings.Key("bt.2390") }),
            new KeyValuePair<string, string[]>("Advanced.Other", new string[] { "QUEUE_SKIP_FAILED", "CINEMATIC_CROP_PER_SIDE", "CINEMATIC_CROP_HORIZONTAL", CinematicFrameCore.MarginsKey, CinematicFrameCore.CropEnabledKey, CinematicFrameCore.CropModeKey, CinematicCropGeometry.PresetKey, "CINEMATIC_NO_CROP", "COLOR_PREVIEW_LARGE_UI", "FILM_BORDER_MODE", FilmBorderExpandCanvasCore.ThicknessKey, "FILM_BORDER_AMP", "FILM_BORDER_SPEED", "FILM_BORDER_FREQUENCY" }),
            new KeyValuePair<string, string[]>("ColorCorrection", new string[] { "COLOR_CORRECTION_ENABLED", "COLOR_CONTRAST", "COLOR_BRIGHTNESS", "COLOR_SATURATION", "COLOR_GAMMA", "COLOR_BLACK_WHITE", ColorGrade.ConfigKey, "COLOR_MATCH_STRENGTH" })
        };

        // Task editor overlay: Load/Save keep application settings on disk and task settings in memory.
        private Dictionary<string,string> taskValues;
        internal static bool IsTaskKey(string key)
        {
            if(key=="COLOR_PREVIEW_LARGE_UI"||key=="COLOR_MATCH_STRENGTH"||key=="QUEUE_SKIP_FAILED")return false;
            foreach (var section in Sections)
                if (section.Key.StartsWith("Advanced.") || section.Key == "ColorCorrection" || section.Key == "Preprocessing")
                    foreach (string name in section.Value) if (name.Equals(key,StringComparison.OrdinalIgnoreCase)) return true;
            return key == "GRAIN_ENABLED" || key == "AV1_GRAIN_STRENGTH" || key == "AV1_COPY_FAST" || key == "AV1_COPY_FULL_VERIFY";
        }
        internal Dictionary<string,string> CaptureTaskValues()
        {
            var result=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(string key in defaults.Keys) if(IsTaskKey(key)) result[key]=Get(key);
            return result;
        }
        internal void UseTaskValues(IDictionary<string,string> source)
        { taskValues=source==null?null:new Dictionary<string,string>(source,StringComparer.OrdinalIgnoreCase); }

        public string ConfigPath { get { return configPath; } }

        public FgsConfig(string appRoot, string overridePath)
        {
            configPath = overridePath ?? Path.Combine(appRoot, "FilmGrain_Config.ini");
            defaultPath = Path.Combine(appRoot, "FilmGrain_Config.default.ini");
            BuildDefaults();
            Load();
        }

        private void BuildDefaults()
        {
            defaults["FFMPEG_DIR"] = @"E:\EnCoder\FFMpeg\x64\bin";
            defaults["GRAV1SYNTH"] = @"E:\EnCoder\FFMpeg\grav1synth\grav1synth.exe";
            defaults["MAIN_WINDOW"] = "";
            defaults["MAIN_WINDOW_COMPACT"] = "";
            defaults["PREPROCESS_WINDOW"] = "";
            defaults["GRAIN_WORKSHOP_SIZE"] = "";
            defaults["RESIZE_MODE"] = "OFF";
            defaults["RESIZE_ALGORITHM"] = "LANCZOS";
            defaults["RESIZE_FACTOR"] = "";
            defaults[ResizeCore.CropAfterKey] = "false";
            defaults[ResizeCore.CropMarginsKey] = "0,0,0,0";
defaults["RESIZE_WIDTH"] = "1920";
defaults["RESIZE_HEIGHT"] = "1080";
defaults["RESIZE_KEEP_ASPECT"] = "true";
            defaults["PRE_BILATERAL_ENABLED"] = "false";
            defaults["PRE_BILATERAL_SIGMA_S"] = "3";
            defaults["PRE_BILATERAL_SIGMA_R"] = "0.05";
            defaults["PRE_BILATERAL_PLANES"] = "1";

            defaults["LUT_GALLERY_SIZE"] = "";
            defaults["LUT_GALLERY_CLIENT_SIZE"] = "";
            defaults["LUT_GALLERY_FIXED"] = "false";
            defaults[G04cLutCore.ConfigKey] = "GPU";
            defaults["GRAIN_ENABLED"] = "true";
            defaults["AV1_GRAIN_STRENGTH"] = "100";
            defaults["AV1_COPY_FAST"] = "true";
            defaults["AV1_COPY_FULL_VERIFY"] = "false";
            defaults["GRAIN_ROOT"] = @"D:\Film_Grain";
            defaults["LUT_ROOT"] = @"E:\Adobe Portable\LUTs";
            defaults["TEMP_MODE"] = "VIDEO";
            defaults["TEMP_CUSTOM_DIR"] = "";
            defaults["OUTPUT_PREVIEW_AUTO_OPEN"] = "true";
            defaults["MP4_FASTSTART"] = "false";
            defaults["OUTPUT_MODE"] = "VIDEO";
            defaults["OUTPUT_CUSTOM_DIR"] = "";
            defaults["LANGUAGE"] = "AUTO";
            defaults["UI_THEME"] = "SYSTEM";
            defaults["SETUP_VERSION"] = "0";
            defaults["NETWORK_PROXY_MODE"] = "SYSTEM";
            defaults["NETWORK_PROXY_URL"] = "";
            defaults["LOG_ENTRY_LIMIT"] = "100";
            defaults["QUEUE_SKIP_FAILED"]="false";
            defaults["FRUC_FFMPEG_PATH"] = "";
            defaults["NVENC_DIR"]=""; defaults["NVENC_AI_MODE"]="medium";
            defaults["RIFE_MODEL"]=RifeModelCore.Default;
            defaults["ECHO_SCENE_THRESHOLD"]="10";defaults["ECHO_SYNTH_SCALE"]="2";
            defaults["ECHO_GRAIN_AWARE"]="false";defaults["ECHO_BIDIRECTIONAL"]="false";
            defaults[MvuBackendCore.ConfigKey]=MvuBackendCore.Default;
            // Empty means infer from an older configuration: a saved FRUC path implies custom mode.
            defaults["FRUC_FFMPEG_SAME_AS_MAIN"] = "";
            defaults["SMART_FILTER_ENABLED"] = "false";
            defaults["H264_HIGH10"] = "false";
            defaults["CPU_CODEC"] = "X264";
            defaults["GPU_DECODE"] = "false";
            defaults["BAKE_ENCODER"] = "X264";
            defaults["BAKE_GPU_DECODE"] = "false";
            defaults["BAKE_AUTO_BITRATE"] = "true";
            defaults["BAKE_BITRATE"] = "16000";
            defaults["BAKE_HEVC_PRESET"] = "p7";
            defaults["BAKE_H264_PRESET"] = "p7";
            defaults["BAKE_HEVC_SFE"] = "0";
            defaults["BAKE_HEVC_RATE_CONTROL"] = "VBR";
            defaults["BAKE_HEVC_CQ"] = "22";
            defaults["BAKE_H264_RATE_CONTROL"] = "VBR";
            defaults["BAKE_H264_CQ"] = "20";
            defaults["BAKE_X265_RATE_CONTROL"] = "CQ";
            defaults["BAKE_X265_CRF"] = "22";
            defaults["BAKE_X264_RATE_CONTROL"] = "VBR";
            defaults["BAKE_X264_CRF"] = "20";
defaults["CPU_SVT_GRAIN_TUNE"] = "AUTO";
defaults["CPU_X265_GRAIN_TUNE"] = "AUTO";
defaults["X264_GRAIN_TUNE"] = "AUTO";
defaults["CPU_SVT_TUNING"] = "FGS";
            defaults["CPU_SVT_TUNE"] = "AUTO";
            defaults["CPU_SVT_DAALA"] = "DEFAULT";
            defaults["CPU_SVT_DAALA_RD"] = "DEFAULT";
            defaults["CPU_SVT_DAALA_FILTERING"] = "DEFAULT";
            defaults["CPU_SVT_FILM_GRAIN"] = "0";
            defaults["CPU_SVT_FGS_SEED"] = "";
            defaults["CPU_SVT_FGS_MULTIPLIER"] = "DEFAULT";
            defaults["CPU_SVT_SCD"] = "DEFAULT";
            defaults["CPU_SVT_MIN_KEYINT"] = "DEFAULT";
            defaults["CPU_SVT_AUTO_TILING"] = "DEFAULT";
            defaults["CPU_SVT_LOW_MEMORY"] = "DEFAULT";
defaults["CPU_SVT_PRESET"] = "6";
defaults["CPU_X265_PRESET"] = "medium";
defaults["CPU_X265_THREADED_ME"] = "false";
defaults["CPU_SVT_RATE_CONTROL"] = "CQ";
defaults["CPU_SVT_CQ"] = "30";
defaults["CPU_SVT_CQ_AUTO"] = "false";
defaults["CPU_X265_RATE_CONTROL"] = "CQ";
defaults["CPU_X265_CQ"] = "22";
defaults["CPU_X265_CQ_AUTO"] = "false";
            defaults["X264_RATE_MODE"] = "VBR1";
            defaults["X264_PRESET"] = "faster";
            defaults["AUDIO_MODE"] = "FGS";
            defaults["AUDIO_BITRATE"] = "256";
            defaults["AV1_MULTIPASS"] = "FGS";
            defaults["HEVC_MULTIPASS"] = "FGS";
            defaults["NVENC_AV1_RATE_CONTROL"] = "VBR";
            defaults["NVENC_AV1_CQ"] = "AUTO";
            defaults["NVENC_HEVC_RATE_CONTROL"] = "VBR";
            defaults["NVENC_HEVC_CQ"] = "AUTO";
            defaults["NVENC_H264_RATE_CONTROL"] = "VBR";
            defaults["NVENC_H264_CQ"] = "AUTO";
            defaults["NVENC_AV1_CQ_LIMIT_ENABLED"] = "true";
            defaults["NVENC_AV1_CQ_MAXRATE"] = "80";
            defaults["NVENC_HEVC_CQ_LIMIT_ENABLED"] = "true";
            defaults["NVENC_HEVC_CQ_MAXRATE"] = "100";
            defaults["NVENC_H264_CQ_LIMIT_ENABLED"] = "true";
            defaults["NVENC_H264_CQ_MAXRATE"] = "120";
            defaults["NVENC_AV1_CQ_AUTO"] = "";
            defaults["NVENC_HEVC_CQ_AUTO"] = "";
            defaults["NVENC_H264_CQ_AUTO"] = "";
            defaults["H264_MULTIPASS"] = "FGS";
            defaults["AV1_BFRAMES"] = "FGS";
            defaults["AV1_BREF_MODE"] = "FGS";
            defaults["AV1_LOOKAHEAD"] = "FGS";
            defaults["HEVC_BFRAMES"] = "FGS";
            defaults["H264_BFRAMES"] = "FGS";
            defaults["HEVC_BREF_MODE"] = "FGS";
            defaults["H264_BREF_MODE"] = "FGS";
            defaults["HEVC_LOOKAHEAD"] = "FGS";
            defaults["H264_LOOKAHEAD"] = "FGS";

            defaults["HEVC_SPATIAL_AQ"] = "8";
            defaults["HEVC_TEMPORAL_AQ"] = "false";
            defaults["H264_SPATIAL_AQ"] = "8";
            defaults["H264_TEMPORAL_AQ"] = "false";
            defaults["NVENC_SPATIAL_AQ"] = "8";
            defaults["NVENC_TEMPORAL_AQ"] = "false";
            defaults["SVP_PRESET"] = "SMOOTH";
            defaults["SVP_ALGO"] = "13";
            defaults["SVP_ANALYSE"] = "ENCODEGUI";
            defaults["SVP_MASK_AREA"] = "100";
            defaults["QTGMC_PARITY"] = "AUTO";
            defaults["QTGMC_MODE"] = "3";
            defaults["SVP_SPEED"] = "FGS";
            defaults["SVP_TUNING"] = "FGS";
            defaults["SVP_BLOCK_SIZE"] = "auto";
            defaults["SVP_HDR_BACKEND"] = "GPU16";
            defaults["SVP_EXACT"] = "true";
            defaults["SVP_LEAN"] = "false";
            defaults["SVP_DEDUP"] = "0";
            defaults["SVP_STILL"] = "false";
            defaults["SVP_STILL_LIMIT"] = "4.5";
            defaults["SVP_STILL_EDGE"] = "5";
            defaults["SVP_STILL_TOLERANCE"] = "30";
            defaults["SVP_PEEL"] = "false";
            defaults["SVP_PEEL_LIMIT"] = "6";

            defaults["FRUC_PERF"] = "medium";
            defaults["FRUC_GRID"] = "auto";
            defaults["INTERPOLATION_TARGET_FPS"] = "60";
            defaults["HDR_POLICY"] = "AUTO";
            defaults["TONE_MAP_ALGO"] = "hable";
            foreach (string algorithm in HdrToneSettings.Algorithms) defaults[HdrToneSettings.Key(algorithm)] = "";
            defaults["CINEMATIC_STYLE_ENABLED"] = "false";
            defaults["CINEMATIC_CROP_PER_SIDE"] = "0";
            defaults[CinematicFrameCore.MarginsKey] = "";
            defaults[CinematicFrameCore.CropEnabledKey] = "";
            defaults[CinematicFrameCore.CropModeKey] = "LETTERBOX";
            defaults[CinematicCropGeometry.PresetKey] = "0";
            defaults["CINEMATIC_CROP_HORIZONTAL"] = "0";
            defaults["CINEMATIC_NO_CROP"] = "0";
            defaults["COLOR_PREVIEW_LARGE_UI"] = "false";
            defaults["FILM_BORDER_MODE"] = "OFF";
            defaults[FilmBorderExpandCanvasCore.ThicknessKey] = "0";
            defaults[FilmBorderCatalogCore.ImportLastWidthKey] = FilmBorderCatalogCore.ImportDialogDefaultWidth.ToString(CultureInfo.InvariantCulture);
            defaults[FilmBorderCatalogCore.ImportLastHeightKey] = FilmBorderCatalogCore.ImportDialogDefaultHeight.ToString(CultureInfo.InvariantCulture);
            defaults[FilmBorderMotionCore.AmpKey] = "1";
            defaults[FilmBorderMotionCore.SpeedKey] = "1";
            defaults[FilmBorderMotionCore.FrequencyKey] = "1";
            defaults[FilmBorderFramingCore.FocusXKey] = "0.5";
            defaults[FilmBorderFramingCore.FocusYKey] = "0.5";
            defaults[FilmBorderFramingCore.ZoomKey] = "1";
            defaults["COLOR_CORRECTION_ENABLED"] = "false";
            defaults["COLOR_CONTRAST"] = "1.00";
            defaults["COLOR_BRIGHTNESS"] = "0.00";
            defaults["COLOR_SATURATION"] = "1.00";
            defaults["COLOR_GAMMA"] = "1.00";
            defaults["COLOR_BLACK_WHITE"] = "false";
            defaults["COLOR_MATCH_STRENGTH"] = "35";
            defaults[ColorGrade.ConfigKey] = ColorGrade.Neutral;
        }

        public void Load()
        {
            values.Clear();
            foreach (KeyValuePair<string, string> pair in defaults) values[pair.Key] = pair.Value;

            if (!File.Exists(configPath) && File.Exists(defaultPath))
            {
                try { File.Copy(defaultPath, configPath, false); } catch { }
            }
            if (!File.Exists(configPath)) return;

            string legacyFfmpeg = "";
            string legacyFfprobe = "";
            bool hasFfmpegDir = false;
            var explicitKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string[] lines = File.ReadAllLines(configPath, new UTF8Encoding(false, true));
            foreach (string raw in lines)
            {
                string trimmed = raw.Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith("#") || trimmed.StartsWith(";") || (trimmed.StartsWith("[") && trimmed.EndsWith("]"))) continue;
                int p = raw.IndexOf('=');
                if (p <= 0) continue;
                string key = raw.Substring(0, p).Trim().ToUpperInvariant();
                string value = raw.Substring(p + 1).Trim().Trim('"');

                if (key == "FFMPEG") { legacyFfmpeg = value; continue; }
                if (key == "FFPROBE") { legacyFfprobe = value; continue; }
                if (!defaults.ContainsKey(key)) continue;

                explicitKeys.Add(key);
                values[key] = value;
                if (key == "FFMPEG_DIR") hasFfmpegDir = true;
            }

            // Seed missing per-encoder settings from the previous shared value.
            // Explicit settings win regardless of INI ordering; Load never writes the user's file.
            foreach (string encoder in new[] { "HEVC", "H264" })
                foreach (string suffix in new[] { "SPATIAL_AQ", "TEMPORAL_AQ" })
                    if (!explicitKeys.Contains(encoder + "_" + suffix))
                        values[encoder + "_" + suffix] = Get("NVENC_" + suffix);

            if (!hasFfmpegDir)
            {
                string legacyExe = legacyFfmpeg.Length > 0 ? legacyFfmpeg : legacyFfprobe;
                if (legacyExe.Length > 0)
                {
                    try
                    {
                        string dir = Path.GetDirectoryName(legacyExe);
                        if (!string.IsNullOrEmpty(dir)) values["FFMPEG_DIR"] = dir.TrimEnd('\\');
                    }
                    catch { }
                }
            }
        }

        internal string EncoderAq(string mode, bool temporal)
        {
            string prefix = mode == "HEVC" ? "HEVC" : mode == "H264" ? "H264" : "NVENC";
            return Get(prefix + (temporal ? "_TEMPORAL_AQ" : "_SPATIAL_AQ"));
        }

        public string Get(string key)
        {
            string value;
            if (taskValues != null && taskValues.TryGetValue(key,out value)) return value;
            if (values.TryGetValue(key, out value)) return value;
            if (defaults.TryGetValue(key, out value)) return value;
            return "";
        }

        public bool FrucUsesMainFfmpeg()
        {
            string setting = Get("FRUC_FFMPEG_SAME_AS_MAIN");
            if (setting.Equals("true", StringComparison.OrdinalIgnoreCase) || setting == "1") return true;
            if (setting.Equals("false", StringComparison.OrdinalIgnoreCase) || setting == "0") return false;
            return string.IsNullOrWhiteSpace(Get("FRUC_FFMPEG_PATH"));
        }

        // The historical FRUC settings are also the shared special FFmpeg selector.
        // Keep the selected executable explicit; never silently fall back to Stable.
        internal static string ResolveSpecialFfmpeg(string main, string useMain, string selected)
        {
            if (useMain != "0" && useMain != "1")
                throw new InvalidDataException("Invalid captured special FFmpeg selection.");
            string path = useMain == "1" ? main : selected;
            if (string.IsNullOrWhiteSpace(path))
                throw new InvalidDataException("Selected special FFmpeg path is empty.");
            return Path.GetFullPath(path);
        }

        // Shared graph dispatch: only patched features select the configured special build.
        // Development RIFE/S4 overrides remain explicit; ordinary routes do not consult them.
        internal static string SpecialGraphReason(IList<string> args, bool plannedInterop, bool gpuBorder)
        {
            bool host=plannedInterop||gpuBorder, overlay=false;
            for(int i=0;args!=null&&i+1<args.Count;i++)
            {
                if(args[i]=="-init_hw_device"&&args[i+1].Contains("disable_host_image_copy=1"))host=true;
                if((args[i]=="-filter_complex"||args[i]=="-vf"||args[i]=="-filter:v")&&args[i+1].Contains("overlay_vulkan="))overlay=true;
            }
            return (host?"Vulkan/CUDA interop (disable_host_image_copy)": "")+
                (overlay?(host?"; ":"")+"overlay_vulkan timestamp fix":"");
        }

        internal static string SelectGraphFfmpeg(string root,IDictionary<string,string> state,string main,string requirement,string developmentOverride="")
        {
            if(requirement.Length==0)return main;
            string useMain,selected;
            if(!state.TryGetValue("FG_FRUC_USE_MAIN_FFMPEG",out useMain)||string.IsNullOrEmpty(useMain))
            {
                var cfg=new FgsConfig(root,null);cfg.Load();
                useMain=cfg.FrucUsesMainFfmpeg()?"1":"0";selected=cfg.Get("FRUC_FFMPEG_PATH");
            }
            else state.TryGetValue("FG_FRUC_FFMPEG_PATH",out selected);
            string path=string.IsNullOrWhiteSpace(developmentOverride)?ResolveSpecialFfmpeg(main,useMain,selected):Path.GetFullPath(developmentOverride);
            if(!File.Exists(path))throw new FileNotFoundException("Special FFmpeg required: "+requirement,path);
            if(!File.Exists(Path.Combine(Path.GetDirectoryName(path),"ffprobe.exe")))
                throw new FileNotFoundException("Special FFmpeg requires its matching ffprobe.exe: "+path);
            // Device initialization tests the actual option; do not identify support by version name.
            if(requirement.Contains("disable_host_image_copy")&&!NativeHevcCore.SupportsHostImageCopyOption(path))
                throw new InvalidOperationException("Special FFmpeg lacks working Vulkan/CUDA host-copy option: "+path);
            return path;
        }

        public string GetDefault(string key)
        {
            string value;
            return defaults.TryGetValue(key, out value) ? value : "";
        }

        public bool GetBool(string key)
        {
            bool value;
            return bool.TryParse(Get(key), out value) && value;
        }

        public int GetInt(string key, int fallback)
        {
            int value;
            return int.TryParse(Get(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ? value : fallback;
        }

        public double GetDouble(string key, double fallback)
        {
            double value;
            return double.TryParse(Get(key), NumberStyles.Float, CultureInfo.InvariantCulture, out value) ? value : fallback;
        }

        public void SaveValue(string key, string value)
        {
            Dictionary<string, string> updates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            updates[key] = value;
            Save(updates);
        }

        public void Save(IDictionary<string, string> updates)
        {
            if(taskValues!=null) {
                var global=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                foreach(var pair in updates) {
                    string key=(pair.Key??"").Trim().ToUpperInvariant();
                    if(IsTaskKey(key)) taskValues[key]=Normalize(key,pair.Value??"");
                    else global[key]=pair.Value;
                }
                if(global.Count==0)return;
                updates=global;
            }
            Load();
            foreach (KeyValuePair<string, string> pair in updates)
            {
                string key = (pair.Key ?? "").Trim().ToUpperInvariant();
                if (!defaults.ContainsKey(key)) continue;
                values[key] = Normalize(key, pair.Value ?? "");
            }

            List<string> lines = new List<string>();
            foreach (KeyValuePair<string, string[]> section in Sections)
            {
                lines.Add("[" + section.Key + "]");
                foreach (string key in section.Value) lines.Add(key + "=" + (taskValues!=null && IsTaskKey(key) ? values[key] : Get(key)));
                lines.Add("");
            }

            string dir = Path.GetDirectoryName(configPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string temporaryPath = configPath + ".tmp." + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(temporaryPath, string.Join(Environment.NewLine, lines.ToArray()) + Environment.NewLine, new UTF8Encoding(false));
                if (File.Exists(configPath)) File.Replace(temporaryPath, configPath, null);
                else File.Move(temporaryPath, configPath);
            }
            finally
            {
                try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); }
                catch { /* Preserve the original write error; the old config remains in place. */ }
            }
        }

        private static string Normalize(string key, string value)
        {
            string text = value ?? "";
            if (key == "NETWORK_PROXY_URL") text = text.Trim().Trim('"');
            else if (key == "NVENC_DIR" || key == "FFMPEG_DIR" || key == "GRAV1SYNTH" || key == "GRAIN_ROOT" || key == "LUT_ROOT" || key == "TEMP_CUSTOM_DIR" || key == "OUTPUT_CUSTOM_DIR")
            {
                text = text.Trim().Trim('"');
                if (key == "FFMPEG_DIR") text = text.TrimEnd('\\');
            }
            else text = text.Trim();

            if (text.IndexOf('\r') >= 0 || text.IndexOf('\n') >= 0) throw new InvalidDataException("Invalid FilmGrain_Config value for " + key + ".");
            return text;
        }
    }

}
