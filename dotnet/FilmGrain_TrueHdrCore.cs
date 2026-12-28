using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace FilmGrainStudioPreview
{
    internal sealed class TrueHdrOptions
    {
        internal static readonly string[] Names = { "contrast", "saturation", "middlegray", "maxluminance" };
        internal static readonly int[] Defaults = { 125, 75, 44, 1000 };
        internal static readonly int[] Minimums = { 0, 0, 10, 400 };
        internal static readonly int[] Maximums = { 200, 200, 100, 2000 };
        public int[] Picture { get; set; }
        // Legacy --truehdr JSON remains HDR-only when these fields are omitted.
        public bool ConvertHdr { get; set; }
        public string EnhanceMode { get; set; }
        public int TargetHeight { get; set; }
        public int VsrStrength { get; set; }
        public bool Deband { get; set; }
        public bool Cas { get; set; }
        public bool Deblock { get; set; }
        public string DeblockMode { get; set; }
        public int DeblockStrength { get; set; }
        public int CasStrength { get; set; }
        public string Codec { get; set; }
        public string Preset { get; set; }
        public bool Cq { get; set; }
        public bool Auto { get; set; }
        public bool HighMotion { get; set; }
        public bool AiInterpolation { get; set; }
        public string Target { get; set; }
        public string PreviewStart { get; set; }
        public int PreviewSeconds { get; set; }
        public bool Mp4 { get; set; }
        public Dictionary<string, string> Advanced { get; set; }

        internal TrueHdrOptions WithoutClip()
        {
            var full = (TrueHdrOptions)MemberwiseClone();
            full.PreviewStart = null;
            full.PreviewSeconds = 0;
            return full;
        }

        internal TrueHdrOptions ForQueueItem(MediaProbeInfo source)
        {
            if (!TrueHdrCore.Eligible(source) && !(TrueHdrCore.HdrDeblockEligible(source) && TrueHdrCore.NativeDeblock(this) && !ConvertHdr)) return null;
            var item = (TrueHdrOptions)MemberwiseClone();
            item.AiInterpolation = AiInterpolation && TrueHdrCore.CanInterpolate(source);
            return item;
        }

        public TrueHdrOptions()
        {
            ConvertHdr = true;
            EnhanceMode = "Off";
            VsrStrength = 100;
            CasStrength = 25;
            DeblockStrength = 3;
            Picture = (int[])Defaults.Clone();
            Codec = "HEVC";
            Preset = "p6";
            Auto = true;
            Target = "12000";
            Advanced = new Dictionary<string, string>();
        }
    }

    // A single decoded original frame per dialog; sequential worker access only.
    // No disk cache is retained after a preview request.
    internal sealed class EnhancementOriginalCache
    {
        internal double Position = -1;
        internal byte[] Y4m;
    }

    internal static class TrueHdrCore
    {
        internal static bool Eligible(MediaProbeInfo source)
        {
            return source != null && source.HasVideo && source.VideoStreamCount <= 1 && !source.IsHdr &&
                source.ColorTransfer != "smpte428" &&
                source.Width > 0 && source.Height > 0 && source.Width % 2 == 0 && source.Height % 2 == 0;
        }

        internal static bool HdrDeblockEligible(MediaProbeInfo source)
        {
            return source != null && source.HasVideo && source.VideoStreamCount <= 1 && source.IsHdr &&
                (source.ColorTransfer == "smpte2084" || source.ColorTransfer == "arib-std-b67") &&
                source.ColorPrimaries == "bt2020" && source.ColorSpace == "bt2020nc" &&
                (source.ColorRange == "tv" || source.ColorRange == "pc") && DownconvertsForAi(source) &&
                source.Width > 0 && source.Height > 0 && source.Width % 2 == 0 && source.Height % 2 == 0;
        }

        internal static bool AdvertisesTrueHdr(string help)
        {
            return Regex.IsMatch(help ?? "", @"(?m)^\s*--vpp-ngx-truehdr(?:\s|$)");
        }

        internal static string ProbeNgx(string executable)
        {
            const int width=640,height=360;
            string directory=Path.Combine(Path.GetTempPath(),"FGS-TrueHDR-Probe-"+Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(directory);
                string input=Path.Combine(directory,"sdr.y4m"),output=Path.Combine(directory,"hdr.y4m");
                byte[] header=System.Text.Encoding.ASCII.GetBytes("YUV4MPEG2 W640 H360 F24:1 Ip A1:1 C420mpeg2 XCOLORRANGE=LIMITED\n");
                byte[] marker=System.Text.Encoding.ASCII.GetBytes("FRAME\n");
                var frame=new byte[width*height*3/2];
                for(int i=0;i<frame.Length;i++)frame[i]=(byte)(i<width*height?96:128);
                using(var stream=File.Create(input))
                {
                    stream.Write(header,0,header.Length);
                    for(int i=0;i<2;i++)
                    {
                        stream.Write(marker,0,marker.Length);
                        stream.Write(frame,0,frame.Length);
                    }
                }
                var args=LiveFrameArguments(input,output,0,TrueHdrOptions.Defaults,false);
                args.RemoveRange(args.IndexOf("--seek"),2);
                RunLiveFrameTool(executable,args,CancellationToken.None);
                using(var image=TrueHdrPreviewFrames.Read(output,new MediaProbeInfo {Width=width,Height=height,
                    ColorTransfer="smpte2084",ColorSpace="bt2020nc",ColorPrimaries="bt2020",ColorRange="tv"},
                    true,TrueHdrOptions.Defaults[3],CancellationToken.None)) { }
                return "";
            }
            catch(Exception ex) { return ex.Message; }
            finally { try { Directory.Delete(directory,true); } catch(IOException) { } catch(UnauthorizedAccessException) { } }
        }

        internal static void RequireTrueHdr(string executable)
        {
            RequireFilters(executable, true, false);
        }

        private static void RequireFilters(string executable, bool convertHdr, bool aiInterpolation)
        {
            string help, error;
            if (!SharedFrucCore.RunWithLimit(executable, "--help", 10000, out help, out error, 1048576))
                throw new InvalidOperationException("TrueHDR could not read NVEncC help: " + executable + ". " + error);
            if (convertHdr && !AdvertisesTrueHdr(help))
                throw new InvalidOperationException("NVEncC does not list --vpp-ngx-truehdr: " + executable);
            if (aiInterpolation && !Regex.IsMatch(help, @"(?m)^\s*--vpp-nvvfx-framegen(?:\s|$)"))
                throw new InvalidOperationException("NVEncC does not list --vpp-nvvfx-framegen: " + executable);
        }

        internal static System.Drawing.Size OutputSize(TrueHdrOptions options, MediaProbeInfo source)
        {
            if (options.TargetHeight == 0) return new System.Drawing.Size(source.Width, source.Height);
            if (options.TargetHeight < source.Height || options.TargetHeight % 2 != 0 || options.TargetHeight > 4320)
                throw new InvalidDataException("Choose the original resolution or a larger even output height.");
            double width = source.Width * (double)options.TargetHeight / source.Height;
            if (width > 8192) throw new InvalidDataException("Output width exceeds 8192.");
            return new System.Drawing.Size(Math.Max(2, (int)Math.Round(width / 2.0) * 2), options.TargetHeight);
        }

        internal static int VsrQuality(TrueHdrOptions options, MediaProbeInfo source)
        {
            var size = OutputSize(options, source);
            bool native = size.Width == source.Width && size.Height == source.Height;
            switch (options.EnhanceMode ?? "Off")
            {
                case "Off": return -1;
                case "Auto": return native ? 23 : 4;
                case "Q4": return 4;
                case "Q23": return 23;
                case "Q21": if (!native) return 21; break;
                case "Q19": if (!native) return 19; break;
                case "Denoise": if (native) return 8; break;
                case "Deblur": if (native) return 12; break;
            }
            throw new InvalidDataException("Selected AI mode is incompatible with the output size.");
        }

        internal static bool HasEnhancement(TrueHdrOptions options)
        {
            return (options.EnhanceMode ?? "Off") != "Off" || options.TargetHeight != 0 ||
                options.Deband || options.Cas || DeblockAlgorithm(options) != "Off";
        }

        // Null mode means legacy JSON/CLI: the old checkbox maps to Standard.
        internal static string DeblockAlgorithm(TrueHdrOptions options)
        {
            string mode = options.DeblockMode ?? (options.Deblock ? "Standard" : "Off");
            if (Array.IndexOf(new[] { "Off", "Standard", "Grid", "Neural" }, mode) < 0)
                throw new InvalidDataException("Invalid deblock algorithm: " + mode);
            return mode;
        }

        internal static bool NativeDeblock(TrueHdrOptions options)
        {
            string mode = DeblockAlgorithm(options);
            return mode == "Grid" || mode == "Neural";
        }

        private static void ValidateNativeDeblock(TrueHdrOptions options, MediaProbeInfo source)
        {
            if (!NativeDeblock(options)) return;
            if (source.IsHdr && (!HdrDeblockEligible(source) || options.ConvertHdr || options.AiInterpolation || VsrQuality(options, source) >= 0))
                throw new InvalidDataException("HDR Deblock requires explicit PQ/HLG 10-bit BT.2020 signal, no TrueHDR conversion, AI interpolation or NGX VSR.");
            if (options.DeblockStrength < 1 || options.DeblockStrength > 5)
                throw new InvalidDataException("Grid/Neural strength must be 1–5.");
            if (source.PixelFormat != "yuv420p" && source.PixelFormat != "yuvj420p" && !DownconvertsForAi(source))
                throw new InvalidDataException("Grid/Neural Deblock requires 8/10-bit 4:2:0 input; no automatic format conversion.");
        }

        private static string NativeDeblockWorker(string directory)
        {
            string name = Path.Combine(directory, "FgsDeblock.exe");
            using (var resource = typeof(TrueHdrCore).Assembly.GetManifestResourceStream("FGS.Deblock.Native"))
            {
                if (resource != null)
                {
                    Directory.CreateDirectory(directory);
                    using (var file = File.Create(name)) resource.CopyTo(file);
                    return name;
                }
            }
            string root = NativeStartupCore.FindAppRoot(AppDomain.CurrentDomain.BaseDirectory);
            name = Path.Combine(root, "_Deblock", "FgsDeblock.exe");
            if (!File.Exists(name)) throw new FileNotFoundException("Grid/Neural Deblock runtime is missing.", name);
            return name;
        }

        internal static List<string> DeblockDecodeArguments(string input, TrueHdrOptions options, MediaProbeInfo source)
        {
            ValidateNativeDeblock(options, source);
            if (options.AiInterpolation) return InterpolationArguments(input, options, source);
            var args = new List<string> { source.IsInterlaced ? "--avsw" : "--avhw", "--video-track", "1", "--avsync", "vfr",
                "--log-opt", "color=off", "-i", input, "--codec", "raw", "--output-csp", "yuv420",
                "--output-depth", DownconvertsForAi(source) ? "10" : "8", "--output-format", "nut",
                "--colormatrix", SdrTag(source.ColorSpace), "--colorprim", SdrTag(source.ColorPrimaries),
                "--transfer", SdrTag(source.ColorTransfer), "--colorrange",
                source.ColorRange == "pc" || source.PixelFormat == "yuvj420p" ? "full" : "limited" };
            if (source.IsInterlaced) args.AddRange(new[] { "--vpp-yadif", "mode=bob" });
            if (AudioOutputCore.Tracks(source).Count > 0) args.Add("--audio-copy");
            // NVEncC rejects chapter-copy (and chapter files) on raw output.
            args.AddRange(new[] { "-o", "-" });
            AddPreviewRange(args, options);
            return args;
        }

        internal static void AppendEnhancement(List<string> args, TrueHdrOptions options, MediaProbeInfo source)
        {
            var size = OutputSize(options, source);
            int quality = VsrQuality(options, source);
            // NUT/rawvideo and Y4M do not carry the complete input VUI. Explicitly
            // restore it before filters that consume color information (not merely
            // the encoder output tags). Same source/destination values: no color
            // space or range change; NVEncC may internally upsample to 4:4:4.
            if (NativeDeblock(options) && (quality >= 0 || options.ConvertHdr || options.Deband))
            {
                string matrix = SdrTag(source.ColorSpace), prim = SdrTag(source.ColorPrimaries), trc = SdrTag(source.ColorTransfer);
                string range = source.ColorRange == "pc" || source.PixelFormat == "yuvj420p" ? "full" : "limited";
                args.AddRange(new[] { "--vpp-colorspace", "matrix=" + matrix + ":" + matrix + ",colorprim=" + prim + ":" + prim +
                    ",transfer=" + trc + ":" + trc + ",range=" + range + ":" + range });
            }
            if (options.VsrStrength < 1 || options.VsrStrength > 100 || options.CasStrength < 1 || options.CasStrength > 100)
                throw new InvalidDataException("Enhancement strength out of range.");
            if (quality >= 0 || size.Width != source.Width || size.Height != source.Height)
            {
                args.AddRange(new[] { "--output-res", Number(size.Width) + "x" + Number(size.Height),
                    "--vpp-resize", quality < 0 ? "algo=lanczos3" : "algo=ngx-vsr,vsr-quality=" + Number(quality) +
                        ",vsr-strength=" + (options.VsrStrength / 100.0).ToString("0.00", CultureInfo.InvariantCulture) });
            }
            if (DeblockAlgorithm(options) == "Standard") args.AddRange(new[] { "--vpp-deblock", "qp=24,alpha=0,beta=0,chroma=false" });
            if (options.Cas) args.AddRange(new[] { "--vpp-cas", "sharpness=" + (options.CasStrength / 100.0).ToString("0.00", CultureInfo.InvariantCulture) });
            if (options.Deband) args.AddRange(new[] { "--vpp-libplacebo-deband", "iterations=1,threshold=4,radius=16,grain_y=0,grain_c=0" });
        }

        private static string SdrTag(string value)
        {
            return string.IsNullOrWhiteSpace(value) || value == "unknown" || value == "unspecified" ? "bt709" : value;
        }

        private static void AppendColor(List<string> args, TrueHdrOptions options, MediaProbeInfo source, bool metadata)
        {
            string range = source.ColorRange == "pc" || (source.PixelFormat ?? "").StartsWith("yuvj", StringComparison.Ordinal) ? "full" : "limited";
            if (options.ConvertHdr)
            {
                args.AddRange(new[] { "--vpp-ngx-truehdr", PictureArgument(options.Picture), "--colorprim", "bt2020",
                    "--transfer", "smpte2084", "--colormatrix", "bt2020nc", "--colorrange", metadata ? "auto" : range });
                if (metadata) args.AddRange(new[] { "--master-display",
                    "G(8500,39850)B(6550,2300)R(35400,14600)WP(15635,16450)L(" + Number(options.Picture[3] * 10000) + ",1)",
                    "--max-cll", "1000,300" });
            }
            else args.AddRange(new[] { "--colorprim", SdrTag(source.ColorPrimaries), "--transfer", SdrTag(source.ColorTransfer),
                "--colormatrix", SdrTag(source.ColorSpace), "--colorrange", range });
        }

        internal static List<string> EnhancementFrameArguments(string input, string output, TrueHdrOptions options, MediaProbeInfo source)
        {
            var args = new List<string> { "--y4m", "--frames", "1", "-i", input, "--codec", "raw",
                "--output-format", "y4m" };
            // NGX VSR and TrueHDR end in planar YUV444 16-bit. Keep that native surface for raw preview output:
            // NVEncC cannot convert it directly to planar YV12 10-bit (unlike encoder P010).
            if (VsrQuality(options, source) >= 0 || options.ConvertHdr)
                args.AddRange(new[] { "--output-depth", "16", "--output-csp", "yuv444" });
            AppendEnhancement(args, options, source);
            AppendColor(args, options, source, false);
            // One already decoded original frame; no second seek, no AI interpolation in still preview.
            args.AddRange(new[] { "-o", output });
            return args;
        }

        internal static List<string> EnhancementDecodeArguments(string output, double seconds, MediaProbeInfo source)
        {
            int bits;
            bool highDepth = (int.TryParse(source.BitsPerRawSample, out bits) && bits > 8) ||
                Regex.IsMatch(source.PixelFormat ?? "", @"(?:p0?10|p0?12|p14|p16|p9)(?:le|be)?$");
            bool full = source.ColorRange == "pc" || (source.PixelFormat ?? "").StartsWith("yuvj", StringComparison.Ordinal);
            return new List<string> { "-hide_banner", "-loglevel", "error", "-nostdin", "-ss",
                seconds.ToString("0.######", CultureInfo.InvariantCulture), "-i", source.PathValue, "-map", "0:v:0",
                "-an", "-sn", "-dn", "-frames:v", "1", "-pix_fmt", highDepth ? "yuv420p10le" : "yuv420p",
                "-color_range", full ? "pc" : "tv", "-strict", "-1", "-f", "yuv4mpegpipe", output };
        }

        internal static Tuple<System.Drawing.Bitmap, System.Drawing.Bitmap> RenderEnhancementFrame(string nvenc, string ffmpeg, MediaProbeInfo source,
            double seconds, TrueHdrOptions options, EnhancementOriginalCache cache, CancellationToken token, Action<string> diagnostic)
        {
            string directory = Path.Combine(Path.GetTempPath(), "FGS-Enhance-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                string originalPath = Path.Combine(directory, "original.y4m");
                string filteredPath = Path.Combine(directory, "enhanced.y4m");
                var original = LiveFrameArguments(source.PathValue, originalPath, seconds, TrueHdrOptions.Defaults, source.IsInterlaced);
                original.RemoveRange(original.IndexOf("--vpp-ngx-truehdr"), 2);
                // NVEncC native Y4M reader accepts its own extended stream header.
                // The one-frame handoff needs no timestamp extension.
                original.Remove("--y4m-timestamp");
                if (NativeDeblock(options) && source.IsInterlaced)
                    original.AddRange(new[] { "--output-depth", DownconvertsForAi(source) ? "10" : "8", "--output-csp", "yuv420" });
                original[original.IndexOf("--colormatrix") + 1] = SdrTag(source.ColorSpace);
                original[original.IndexOf("--colorprim") + 1] = SdrTag(source.ColorPrimaries);
                original[original.IndexOf("--transfer") + 1] = SdrTag(source.ColorTransfer);
                if (cache.Y4m != null && cache.Position == seconds)
                {
                    File.WriteAllBytes(originalPath, cache.Y4m);
                    if (diagnostic != null) diagnostic("[VideoEnhancement preview decode-original] cached frame");
                }
                else
                {
                    // Progressive single-frame decode needs no CUDA context initialization.
                    // Preserve the existing native Bob path for interlaced material.
                    if (!source.IsInterlaced && File.Exists(ffmpeg))
                        RunLiveFrameTool(ffmpeg, EnhancementDecodeArguments(originalPath, seconds, source), token, diagnostic, "decode-original");
                    else
                        RunLiveFrameTool(nvenc, original, token, diagnostic, "decode-original");
                    token.ThrowIfCancellationRequested();
                    cache.Y4m = File.ReadAllBytes(originalPath);
                    cache.Position = seconds;
                }
                token.ThrowIfCancellationRequested();
                var previewOptions = (TrueHdrOptions)options.WithoutClip();
                previewOptions.AiInterpolation = false;
                string enhancementInput = originalPath;
                if (NativeDeblock(previewOptions))
                {
                    ValidateNativeDeblock(previewOptions, source);
                    enhancementInput = Path.Combine(directory, "deblocked.y4m");
                    string worker = NativeDeblockWorker(directory);
                    RunLiveFrameTool(worker, new[] { DeblockAlgorithm(previewOptions).ToLowerInvariant(), Number(previewOptions.DeblockStrength), "--y4m", originalPath, enhancementInput }, token, diagnostic, "native-deblock");
                }
                RunLiveFrameTool(nvenc, EnhancementFrameArguments(enhancementInput, filteredPath, previewOptions, source), token, diagnostic, "enhance-frame");
                var originalDisplay = source.InterpolationPlanningView();
                originalDisplay.ColorSpace = SdrTag(source.ColorSpace);
                var before = TrueHdrPreviewFrames.Read(originalPath, originalDisplay, source.IsHdr, TrueHdrOptions.Defaults[3], token);
                try
                {
                    var display = source.InterpolationPlanningView();
                    var size = OutputSize(options, source);
                    display.Width = size.Width;
                    display.Height = size.Height;
                    if (!options.ConvertHdr) display.ColorSpace = SdrTag(source.ColorSpace);
                    return Tuple.Create(before, TrueHdrPreviewFrames.Read(filteredPath, display, options.ConvertHdr || source.IsHdr, options.Picture[3], token));
                }
                catch { before.Dispose(); throw; }
            }
            finally { try { Directory.Delete(directory, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }

        internal static string EnhancementToken(TrueHdrOptions options, MediaProbeInfo source)
        {
            var size = OutputSize(options, source);
            int quality = VsrQuality(options, source);
            return (options.ConvertHdr ? "TrueHDR" : "Enhance") + (HasEnhancement(options) ?
                "_" + Number(size.Width) + "x" + Number(size.Height) + (quality < 0 ? "" : "_VSR" + Number(quality) + "S" + Number(options.VsrStrength)) +
                (DeblockAlgorithm(options) == "Standard" ? "_Deblock" : NativeDeblock(options) ? "_" + DeblockAlgorithm(options) + "Deblock" + Number(options.DeblockStrength) : "") + (options.Cas ? "_CAS" + Number(options.CasStrength) : "") +
                (options.Deband ? "_Deband" : "") : "") + (options.AiInterpolation ? "_AI2X" : "");
        }

        internal static string Number(int value) { return value.ToString(CultureInfo.InvariantCulture); }

        internal static Dictionary<string, string> RateState(TrueHdrOptions options)
        {
            string prefix = "NVENC_" + options.Codec;
            return new Dictionary<string, string> {
                { "FG_MODE", options.Codec }, { "FG_NVENC_RATE_CONTROL", options.Cq ? "CQ" : "VBR" },
                { "FG_NVENC_CQ", options.Auto ? NvencRateControlCore.Recommend(options.Codec, options.HighMotion, false) : options.Target },
                { "FG_NVENC_CQ_LIMIT_ENABLED", Setting(options, prefix + "_CQ_LIMIT_ENABLED", "false") },
                { "FG_NVENC_CQ_MAXRATE", Setting(options, prefix + "_CQ_MAXRATE", "100") }
            };
        }

        private static string Setting(TrueHdrOptions options, string key, string fallback)
        {
            string value;
            return options.Advanced != null && options.Advanced.TryGetValue(key, out value) ? value : fallback;
        }

        internal static double OutputFps(MediaProbeInfo source, bool aiInterpolation = false)
        {
            return BitrateRecommendationCore.ParseMediaFps(source) * (source.IsInterlaced || aiInterpolation ? 2.0 : 1.0);
        }

        internal static int Bitrate(TrueHdrOptions options, MediaProbeInfo source)
        {
            if (options.Cq) return 0;
            if (options.Auto)
            {
                var size = OutputSize(options, source);
                return BitrateRecommendationCore.GetRecommendedBitrate(options.Codec == "AV1" ? 0 : 1,
                    size.Width, size.Height, OutputFps(source, options.AiInterpolation), options.HighMotion);
            }
            int bitrate;
            if (!int.TryParse(options.Target, NumberStyles.None, CultureInfo.InvariantCulture, out bitrate) || bitrate < 100 || bitrate > 500000)
                throw new InvalidDataException("TrueHDR: target bitrate must be 100–500000 kbps.");
            return bitrate;
        }

        internal static string Speed(string measured, double sourceFps)
        {
            double fps;
            return sourceFps > 0 && !double.IsInfinity(sourceFps) &&
                double.TryParse(measured, NumberStyles.Float, CultureInfo.InvariantCulture, out fps)
                ? (fps / sourceFps).ToString("0.##", CultureInfo.InvariantCulture) : "";
        }

        private static string PictureArgument(int[] values)
        {
            var picture = new string[TrueHdrOptions.Names.Length];
            if (values == null || values.Length != picture.Length) throw new InvalidDataException("Invalid TrueHDR parameters.");
            for (int i = 0; i < picture.Length; i++)
            {
                int value = values[i];
                if (value < TrueHdrOptions.Minimums[i] || value > TrueHdrOptions.Maximums[i])
                    throw new InvalidDataException("TrueHDR: " + TrueHdrOptions.Names[i] + " out of range.");
                picture[i] = TrueHdrOptions.Names[i] + "=" + Number(value);
            }
            return string.Join(",", picture);
        }

        internal static List<string> LiveFrameArguments(string input, string output, double seconds, int[] values, bool interlaced)
        {
            var args = new List<string> { "--avsw", "--video-track", "1", "--seek",
                seconds.ToString("0.###", CultureInfo.InvariantCulture), "--frames", interlaced ? "2" : "1", "-i", input,
                "--codec", "raw", "--output-format", "y4m", "--y4m-timestamp",
                "--vpp-ngx-truehdr", PictureArgument(values), "--colormatrix", "bt2020nc",
                "--colorprim", "bt2020", "--transfer", "smpte2084", "--colorrange", "auto", "-o", output };
            AddDeinterlace(args, interlaced);
            return args;
        }

        private static void AddDeinterlace(List<string> args, bool interlaced)
        {
            if (interlaced) args.InsertRange(args.IndexOf("--vpp-ngx-truehdr"), new[] { "--vpp-yadif", "mode=bob" });
        }

        internal static Tuple<System.Drawing.Bitmap, System.Drawing.Bitmap> RenderLiveFrame(string nvenc, MediaProbeInfo source,
            double seconds, int[] values, CancellationToken token, Action<string> diagnostic = null)
        {
            string directory = Path.Combine(Path.GetTempPath(), "FGS-TrueHDR-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                string originalPath = Path.Combine(directory, "source.y4m");
                string filteredPath = Path.Combine(directory, "truehdr.y4m");
                var filtered = LiveFrameArguments(source.PathValue, filteredPath, seconds, values, source.IsInterlaced);
                var original = new List<string>(filtered);
                original[original.Count - 1] = originalPath;
                original.RemoveRange(original.IndexOf("--vpp-ngx-truehdr"), 2);
                original[original.IndexOf("--colormatrix") + 1] = "auto";
                original[original.IndexOf("--colorprim") + 1] = "auto";
                original[original.IndexOf("--transfer") + 1] = "auto";
                RunLiveFrameTool(nvenc, filtered, token, diagnostic, "truehdr-frame");
                RunLiveFrameTool(nvenc, original, token, diagnostic, "decode-original");
                var before = TrueHdrPreviewFrames.Read(originalPath, source, false, values[3], token);
                try { return Tuple.Create(before, TrueHdrPreviewFrames.Read(filteredPath, source, true, values[3], token)); }
                catch { before.Dispose(); throw; }
            }
            finally { try { Directory.Delete(directory, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }

        internal static int LiveFrameRetryBudget(string log, int frames)
        {
            var match = Regex.Match(log, @"all frames in the trim range are before the first keyframe and cannot be decoded \(offset (\d+)\)");
            int offset;
            return match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out offset)
                && offset > 0 && offset < 1000000 ? offset + frames : 0;
        }

        internal static bool EnhancementPreviewConversionFailed(string log)
        {
            return (log ?? "").IndexOf("unsupported csp conversion", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal static void RunLiveFrameTool(string executable, IList<string> args, CancellationToken token, Action<string> diagnostic = null, string stage = null)
        {
            if (!File.Exists(executable)) throw new FileNotFoundException("Preview tool missing", executable);
            var log = new System.Text.StringBuilder();
            var attempt = new List<string>(args);
            for (int n = 0; ; n++)
            {
                log.Clear();
                if (diagnostic != null) diagnostic("[VideoEnhancement preview " + stage + "] " + SharedFrucCore.JoinArguments(new[] { executable }) + " " + SharedFrucCore.JoinArguments(attempt));
                var elapsed = System.Diagnostics.Stopwatch.StartNew();
                int exit = NativeLibraryTools.RunProcessEnvironment(executable, attempt, Path.GetDirectoryName(executable),
                    null, 20000, token, delegate(string line) { lock (log) if (log.Length < 16384) log.AppendLine(line); });
                if (diagnostic != null) diagnostic("[VideoEnhancement preview " + stage + "] exit=" + Number(exit) + " elapsed_ms=" + elapsed.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture) + Environment.NewLine + log);
                // NVEncC raw output can return zero even when its CUDA colorspace conversion failed.
                if (stage == "enhance-frame" && EnhancementPreviewConversionFailed(log.ToString()))
                    throw new IOException("NVEncC unsupported preview colorspace conversion.\n" + log);
                if (exit == 0) return;
                int frameOption = attempt.IndexOf("--frames");
                int budget = n == 0 && frameOption >= 0
                    ? LiveFrameRetryBudget(log.ToString(), int.Parse(attempt[frameOption + 1], CultureInfo.InvariantCulture)) : 0;
                if (budget == 0 || frameOption < 0)
                    throw new IOException(Path.GetFileName(executable) + " exit=" + Number(exit) + "\n" + log);
                // The avsw reader subtracts this offset from the trim range after finding the keyframe.
                attempt[frameOption + 1] = Number(budget);
            }
        }

        internal static bool CanInterpolate(MediaProbeInfo source)
        {
            return Eligible(source) && !source.IsInterlaced && Math.Min(source.Width, source.Height) >= 360 &&
                Math.Max(source.Width, source.Height) >= 640 &&
                (source.PixelFormat == "yuv420p" || source.PixelFormat == "yuvj420p" || DownconvertsForAi(source));
        }

        internal static bool DownconvertsForAi(MediaProbeInfo source)
        {
            return source.PixelFormat == "yuv420p10le" || source.PixelFormat == "p010le";
        }

        private static void AddPreviewRange(List<string> args, TrueHdrOptions options)
        {
            if (options.PreviewSeconds == 0) return;
            double start;
            if (options.PreviewSeconds < 1 || options.PreviewSeconds > 86400 ||
                !SharedEncodePreviewCore.TryParseStart(options.PreviewStart, out start))
                throw new InvalidDataException("TrueHDR preview requires HH:MM:SS and a duration of 1–86400 seconds.");
            args.InsertRange(args.IndexOf("-i"), new[] {
                "--seek", start.ToString(CultureInfo.InvariantCulture),
                "--seekto", (start + options.PreviewSeconds).ToString(CultureInfo.InvariantCulture) });
        }

        internal static List<string> InterpolationArguments(string input, TrueHdrOptions options, MediaProbeInfo source)
        {
            if (!CanInterpolate(source))
                throw new InvalidDataException("AI 插帧需要至少 640×360 的逐行 8/10-bit 4:2:0 SDR。 / AI interpolation requires progressive 8/10-bit 4:2:0 SDR, at least 640×360.");
            var args = new List<string> { "--avsw", "--video-track", "1", "--avsync", "vfr", "--log-opt", "color=off",
                "-i", input, "--vpp-nvvfx-framegen", "mode=medium,multiplier=2,autoshotchange=true",
                "--codec", "raw", "--output-depth", "8", "--output-csp", "yuv420",
                "--colormatrix", "auto", "--colorprim", "auto", "--transfer", "auto", "--colorrange", "auto",
                "--output-format", "nut" };
            if (AudioOutputCore.Tracks(source).Count > 0) args.Add("--audio-copy");
            args.AddRange(new[] { "-o", "-" });
            AddPreviewRange(args, options);
            return args;
        }

        internal static List<string> Arguments(string input, string output, TrueHdrOptions options,
            MediaProbeInfo source, IDictionary<string, string> audio)
        {
            if (!Eligible(source) && !(HdrDeblockEligible(source) && NativeDeblock(options) && !options.ConvertHdr)) throw new InvalidDataException("Unsupported video enhancement input; HDR requires Grid or Neural Deblock with Keep HDR.");
            ValidateNativeDeblock(options, source);
            bool hevc = options.Codec == "HEVC";
            if (!hevc && options.Codec != "AV1") throw new InvalidDataException("TrueHDR requires HEVC or AV1 NVENC.");
            if (Array.IndexOf(new[] { "p1", "p2", "p3", "p4", "p5", "p6", "p7" }, options.Preset) < 0)
                throw new InvalidDataException("Invalid NVEncC preset.");
            // Preserve the legacy HDR-only route; use the validated NVDEC path for new progressive enhancement work.
            var args = new List<string> { HasEnhancement(options) && !source.IsInterlaced && !options.AiInterpolation && !NativeDeblock(options) ? "--avhw" : "--avsw",
                "--video-track", "1", "--avsync", "vfr", "--log-opt", "color=off", "-i", input,
                "--codec", hevc ? "hevc" : "av1", "--profile", hevc ? "main10" : "main",
                "--preset", options.Preset, "--output-depth", "10", "--output-csp", "yuv420" };
            if (source.IsInterlaced && !NativeDeblock(options)) args.AddRange(new[] { "--vpp-yadif", "mode=bob" });
            AppendEnhancement(args, options, source);
            AppendColor(args, options, source, true);
            args.AddRange(new[] { "--vbr", Number(Bitrate(options, source)) });
            if (options.AiInterpolation)
            {
                if (!CanInterpolate(source)) throw new InvalidDataException("This source cannot be used with AI interpolation.");
                args[args.IndexOf("-i") + 1] = "-";
            }
            else if (NativeDeblock(options)) args[args.IndexOf("-i") + 1] = "-";
            else AddPreviewRange(args, options);
            if (options.Cq)
            {
                var rate = RateState(options);
                args.AddRange(new[] { "--vbr-quality", NvencRateControlCore.Quality(rate) });
                int limit = NvencRateControlCore.Limit(rate);
                if (limit > 0) args.AddRange(new[] { "--max-bitrate", Number(limit * 1000), "--vbv-bufsize", Number(limit * 2000) });
            }
            string multipass = Setting(options, options.Codec + "_MULTIPASS", "FGS");
            if (multipass != "FGS")
            {
                PresetCore.ValidateConfig(options.Codec + "_MULTIPASS", multipass);
                args.AddRange(new[] { "--multipass", multipass == "QRES" ? "2pass-quarter" : multipass == "FULLRES" ? "2pass-full" : "none" });
            }
            if (hevc)
            {
                foreach (var control in new[] { "BFRAMES", "BREF_MODE", "LOOKAHEAD", "SPATIAL_AQ", "TEMPORAL_AQ" })
                {
                    string key = "HEVC_" + control;
                    string value = Setting(options, key, "FGS");
                    if (value == "FGS") continue;
                    PresetCore.ValidateConfig(key, value);
                    switch (control)
                    {
                        case "BFRAMES": args.AddRange(new[] { "--bframes", value }); break;
                        case "BREF_MODE": args.AddRange(new[] { "--bref-mode", value }); break;
                        case "LOOKAHEAD": args.AddRange(new[] { "--lookahead", value }); break;
                        case "SPATIAL_AQ": args.AddRange(value == "0" ? new[] { "--no-aq" } : new[] { "--aq", "--aq-strength", value }); break;
                        case "TEMPORAL_AQ": args.Add(value == "true" ? "--aq-temporal" : "--no-aq-temporal"); break;
                    }
                }
            }
            AudioOutputCore.Validate(audio);
            string mode = AudioOutputCore.Get(audio, "FG_AUDIO_MODE", "FGS");
            var tracks = AudioOutputCore.Tracks(source);
            var copies = new List<string>();
            for (int i = 0; i < tracks.Count; i++)
            {
                string track = Number(i + 1);
                if (AudioOutputCore.Copy(tracks[i], mode, !options.Mp4, false)) copies.Add(track);
                else args.AddRange(new[] { "--audio-codec", track + "?aac", "--audio-bitrate", track + "?" + Number(AudioOutputCore.Rate(tracks[i], audio)) });
            }
            if (copies.Count != 0) args.AddRange(new[] { "--audio-copy", string.Join(",", copies.ToArray()) });
            if (!NativeDeblock(options)) args.Add("--chapter-copy");
            args.AddRange(new[] { "-o", output });
            return args;
        }

        // Chapter metadata is not supported by the NVEncC raw/NUT producer.
        // Feed original chapter starts/titles directly to the final muxer instead.
        internal static string DeblockChapterText(string json, double start, double duration)
        {
            var root = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(json);
            object entries;
            if (!root.TryGetValue("chapters", out entries)) return "";
            var chapters = new SortedDictionary<long, string>();
            foreach (object item in (System.Collections.IEnumerable)entries)
            {
                var row = (Dictionary<string, object>)item;
                double a, b;
                if (!row.ContainsKey("start_time") || !row.ContainsKey("end_time") ||
                    !double.TryParse(Convert.ToString(row["start_time"], CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out a) ||
                    !double.TryParse(Convert.ToString(row["end_time"], CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out b))
                    throw new InvalidDataException("Invalid source chapter timestamps.");
                if (b <= start || (duration > 0 && a >= start + duration)) continue;
                long ms = checked((long)Math.Round(Math.Max(0, a - start) * 1000));
                object tags, title;
                var name = "Chapter";
                if (row.TryGetValue("tags", out tags) && tags is Dictionary<string, object> &&
                    ((Dictionary<string, object>)tags).TryGetValue("title", out title))
                    name = Convert.ToString(title, CultureInfo.InvariantCulture);
                chapters[ms] = (name ?? "").Replace('\r', ' ').Replace('\n', ' ').Replace('\0', ' ');
            }
            var output = new System.Text.StringBuilder();
            int n = 0;
            foreach (var chapter in chapters)
            {
                long ms = chapter.Key;
                string key = "CHAPTER" + (++n).ToString("00", CultureInfo.InvariantCulture);
                output.AppendLine(key + "=" + string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}.{3:000}", ms / 3600000, (ms / 60000) % 60, (ms / 1000) % 60, ms % 1000));
                output.AppendLine(key + "NAME=" + chapter.Value);
            }
            return output.ToString();
        }

        internal static MediaProbeInfo Probe(string executable, string path)
        {
            string json, error;
            if (!SharedFrucCore.Run(executable, SharedFrucCore.JoinArguments(new[] {
                "-v", "error", "-show_entries", MediaProbeInfo.ProbeEntries, "-of", "json", path }), 30000, out json, out error))
                throw new InvalidDataException("Media probe failed: " + error);
            return MediaProbeInfo.Parse(path, json);
        }

        private static string HdrMetadataNumber(object value, int scale)
        {
            string text = Convert.ToString(value, CultureInfo.InvariantCulture);
            string[] parts = text.Split('/');
            decimal a, b = 1;
            if (parts.Length > 2 || !decimal.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out a) ||
                (parts.Length == 2 && (!decimal.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out b) || b == 0)))
                throw new InvalidDataException("Invalid HDR static metadata value: " + text);
            return Math.Round(a / b * scale, 0, MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture);
        }

        private static IDictionary<string,string> ReadEnhancementHdrMetadata(string probe, string path)
        {
            string json, error;
            var args = new[] { "-v", "error", "-select_streams", "v:0", "-read_intervals", "%+#32",
                "-show_streams", "-show_frames", "-show_entries", "stream_side_data:frame_side_data", "-of", "json", path };
            if (!SharedFrucCore.Run(probe, SharedFrucCore.JoinArguments(args), 30000, out json, out error))
                throw new IOException("HDR metadata probe failed: " + error);
            var root = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string,object>>(json);
            var result = new Dictionary<string,string>();
            foreach (string group in new[] { "streams", "frames" })
            {
                object entries;
                if (!root.TryGetValue(group, out entries)) continue;
                foreach (object item in (System.Collections.IEnumerable)entries)
                {
                    var entry = item as Dictionary<string,object>;
                    object side;
                    if (entry == null || !entry.TryGetValue("side_data_list", out side)) continue;
                    foreach (object value in (System.Collections.IEnumerable)side)
                    {
                        var data = value as Dictionary<string,object>;
                        if (data == null || !data.ContainsKey("side_data_type")) continue;
                        string type = Convert.ToString(data["side_data_type"], CultureInfo.InvariantCulture);
                        if (type.IndexOf("Dolby Vision", StringComparison.OrdinalIgnoreCase) >= 0 || type.IndexOf("DOVI", StringComparison.OrdinalIgnoreCase) >= 0 || type.IndexOf("HDR10+", StringComparison.OrdinalIgnoreCase) >= 0 || type.IndexOf("Dynamic HDR", StringComparison.OrdinalIgnoreCase) >= 0)
                            throw new InvalidDataException("Dynamic HDR metadata is outside the Deblock preserve path.");
                        string name = null, signal = null;
                        if (type == "Mastering display metadata")
                        {
                            Func<string,string> pt = delegate(string k) { return "(" + HdrMetadataNumber(data[k + "_x"], 50000) + "," + HdrMetadataNumber(data[k + "_y"], 50000) + ")"; };
                            name = "--master-display";
                            signal = "G" + pt("green") + "B" + pt("blue") + "R" + pt("red") + "WP" + pt("white_point") + "L(" +
                                HdrMetadataNumber(data["max_luminance"], 10000) + "," + HdrMetadataNumber(data["min_luminance"], 10000) + ")";
                        }
                        else if (type == "Content light level metadata")
                        {
                            name = "--max-cll";
                            signal = HdrMetadataNumber(data["max_content"], 1) + "," + HdrMetadataNumber(data["max_average"], 1);
                        }
                        if (name != null)
                        {
                            string previous;
                            if (result.TryGetValue(name, out previous) && previous != signal)
                                throw new InvalidDataException("Conflicting HDR static metadata: " + name);
                            result[name] = signal;
                        }
                    }
                }
            }
            return result;
        }

        internal static BridgeExecutionRequest Prepare(FgsConfig config, string input, MediaProbeInfo source, TrueHdrOptions options)
        {
            string output;
            return Prepare(config, input, source, options, out output);
        }

        internal static BridgeExecutionRequest Prepare(FgsConfig config, string input, MediaProbeInfo source, TrueHdrOptions options, out string finalOutput)
        {
            input = Path.GetFullPath(input);
            string exe = NvencInterpolationCore.Exe(config.Get("NVENC_DIR"));
            string probe = Path.Combine(config.Get("FFMPEG_DIR"), "ffprobe.exe");
            if (!File.Exists(exe)) throw new FileNotFoundException("Configure NVEncC64.exe in FGS settings.", exe);
            if (!File.Exists(probe)) throw new FileNotFoundException("Configure ffprobe.exe in FGS settings.", probe);
            if (source == null)
            {
                source = Probe(probe, input);
                HevcVuiFallbackCore.TryRecover(source, input, probe);
            }
            if (source.Identity != null && !source.Identity.IsCurrent(input, probe))
                throw new IOException("TrueHDR source changed; reselect and probe it again: " + input);
            double parsedStart;
            bool wholeSource = SharedEncodePreviewCore.TryParseStart(options.PreviewStart, out parsedStart) &&
                SharedEncodePreviewCore.UseWholeSource(source.Duration, options.PreviewSeconds);
            if (wholeSource) options = options.WithoutClip();
            if (options.PreviewSeconds != 0)
            {
                double start, lengthSeconds;
                if (!SharedEncodePreviewCore.TryParseStart(options.PreviewStart, out start) ||
                    options.PreviewSeconds < 1 || options.PreviewSeconds > 86400 ||
                    (double.TryParse(source.Duration, NumberStyles.Float, CultureInfo.InvariantCulture, out lengthSeconds) &&
                        lengthSeconds > 0 && start >= lengthSeconds))
                    throw new InvalidDataException("Invalid TrueHDR preview start or duration: " + input);
            }
            string directory = string.Equals(config.Get("OUTPUT_MODE"), "CUSTOM", StringComparison.OrdinalIgnoreCase) ? config.Get("OUTPUT_CUSTOM_DIR") : Path.GetDirectoryName(input);
            if (!Directory.Exists(directory)) throw new DirectoryNotFoundException(directory);
            var audio = new Dictionary<string, string> {
                { "FG_AUDIO_MODE", config.Get("AUDIO_MODE") }, { "FG_AUDIO_BITRATE", config.Get("AUDIO_BITRATE") }
            };
            string ext = options.Mp4 ? ".mp4" : ".mkv";
            string output = MediaOutputPath.FromFileName(directory, Path.GetFileNameWithoutExtension(input) + "_" + EnhancementToken(options, source) + "_" + options.Codec + "_" +
                NvencRateControlCore.FileToken(RateState(options), Bitrate(options, source)) + (options.PreviewSeconds > 0 ? "_Preview_" + (options.PreviewStart ?? "").Replace(":", "") +
                    "_" + Number(options.PreviewSeconds) + "s" : "") + ext);
            finalOutput = output;
            if (File.Exists(output)) throw new IOException("Output already exists: " + output);
            string staging = MediaOutputPath.Temporary(directory, ".fgs-truehdr-", ext);
            var args = Arguments(input, staging, options, source, audio);
            bool faststart = options.Mp4 && config.GetBool("MP4_FASTSTART");
            double duration;
            double.TryParse(source.Duration, NumberStyles.Float, CultureInfo.InvariantCulture, out duration);
            if (options.PreviewSeconds > 0) duration = options.PreviewSeconds;
            var stage = new BridgeExecutionStage {
                ToolPath = exe, WorkingDirectory = Path.GetDirectoryName(exe),
                DirectArguments = SharedFrucCore.JoinArguments(args), ProgressDurationSeconds = duration,
                TelemetrySource = BridgeTelemetrySource.Nvenc, StageCurrent = 1, StageTotal = 1, StageText = (source.IsInterlaced ? "SDR → CUDA YADIF Bob 2× → " : options.AiInterpolation ? "SDR → NVEncC AI VFG 2× → " : "SDR → ") +
                    EnhancementToken(options, source) + " → " + options.Codec + (options.ConvertHdr ? " HDR10" : source.IsHdr ? " HDR preserved" : " SDR"),
                BeforeRunPreparation = delegate {
                    if (options.ConvertHdr || options.AiInterpolation) RequireFilters(exe, options.ConvertHdr, options.AiInterpolation);
                    // NVEncC initialization validates the actual installed NGX/libplacebo features. No software fallback.

                    AudioOutputCore.EstimateMissing(input, probe, source, audio);
                    return (options.AiInterpolation && DownconvertsForAi(source) ? "[VideoEnhancement] AI VFG: 10-bit SDR → 8-bit SDR before interpolation." + Environment.NewLine : "") +
                        (options.AiInterpolation ? "[VideoEnhancement] AI VFG 2× → selected enhancement filters → NVENC. Static preview does not synthesize intermediate frames." + Environment.NewLine : "") +
                        "[VideoEnhancement] NVEncC initialization validates the selected filter and codec capabilities.";
                }
            };
            string deblockDirectory = null;
            if (NativeDeblock(options))
            {
                deblockDirectory = Path.Combine(Path.GetTempPath(), "FGS-Deblock-" + Guid.NewGuid().ToString("N"));
                stage.PipeProducerPath = Path.Combine(deblockDirectory, "FgsDeblock.exe");
                stage.PipeProducerArguments = DeblockAlgorithm(options).ToLowerInvariant() + " " + Number(options.DeblockStrength);
                stage.PipeInputArguments = SharedFrucCore.JoinArguments(DeblockDecodeArguments(input, options, source));
            }
            else if (options.AiInterpolation)
            {
                stage.PipeProducerPath = exe;
                stage.PipeProducerArguments = SharedFrucCore.JoinArguments(InterpolationArguments(input, options, source));
            }
            var request = new BridgeExecutionRequest {
                ToolPath = exe, WorkingDirectory = stage.WorkingDirectory, DirectProcess = true,
                InputFiles = new[] { input }, DirectStages = new[] { stage }, SkipPreviewSpool = true,
                Environment = new Dictionary<string, string> {
                    { "FG_MODE", "TrueHDR " + options.Codec },
                    { "FG_GRAIN_ENABLED", "0" }, { "FG_NVENC_RATE_CONTROL", options.Cq?"CQ":"VBR" },
                    { "FG_NVENC_CQ", RateState(options)["FG_NVENC_CQ"] }, { "FG_BITRATE", Number(Bitrate(options,source)) },
                    { "FG_TRUEHDR_CLIP", options.PreviewSeconds > 0 ? "1" : "0" }
                },
                OutputFiles = new List<string> { staging }, TemporaryFiles = deblockDirectory == null ? new[] { staging } : new[] { staging, Path.Combine(deblockDirectory, "FgsDeblock.exe"), Path.Combine(deblockDirectory, "chapters.txt") },
                TemporaryDirectories = deblockDirectory == null ? null : new[] { deblockDirectory },
                TrueHdrSourceFps = OutputFps(source, options.AiInterpolation),
                ProgressDurationSeconds = duration, ExecutionNotice = (wholeSource ? "[Preview] Source shorter than requested clip; encoding the whole source." + Environment.NewLine : "") + "[VideoEnhancement] Output: " + output
            };
            var original = new FileInfo(input);
            long length = original.Length;
            DateTime modified = original.LastWriteTimeUtc;
            var preflight = stage.BeforeRunPreparation;
            IDictionary<string,string> hdrMetadata = null;
            stage.BeforeRunPreparation = delegate {
                var current = new FileInfo(input);
                if (!current.Exists || current.Length != length || current.LastWriteTimeUtc != modified)
                    throw new IOException("TrueHDR source changed: " + input);
                if (File.Exists(output)) throw new IOException("Output already exists: " + output);
                string notice = preflight();
                if (deblockDirectory != null)
                {
                    stage.PipeProducerPath = NativeDeblockWorker(deblockDirectory);
                    notice += Environment.NewLine + "[VideoEnhancement] " + DeblockAlgorithm(options) + " Deblock strength=" + Number(options.DeblockStrength) + " · NVEncC decode NUT → D3D11 → NVEncC; no intermediate file.";
                }
                var prepared = Arguments(input, staging, options, source, audio);
                if (deblockDirectory != null)
                {
                    string chapterJson, chapterError;
                    if (!SharedFrucCore.RunWithLimit(probe, SharedFrucCore.JoinArguments(new[] { "-v", "error", "-show_chapters", "-of", "json", input }), 30000, out chapterJson, out chapterError, 1048576))
                        throw new IOException("Source chapter probe failed: " + chapterError);
                    double chapterStart = 0;
                    if (options.PreviewSeconds > 0) SharedEncodePreviewCore.TryParseStart(options.PreviewStart, out chapterStart);
                    string chapterText = DeblockChapterText(chapterJson, chapterStart, options.PreviewSeconds);
                    if (chapterText.Length != 0)
                    {
                        string chapterFile = Path.Combine(deblockDirectory, "chapters.txt");
                        File.WriteAllText(chapterFile, chapterText, new System.Text.UTF8Encoding(true));
                        prepared.InsertRange(prepared.Count - 2, new[] { "--chapter", chapterFile });
                        notice += Environment.NewLine + "[VideoEnhancement] Source chapters supplied directly to final muxer.";
                    }
                }
                if (source.IsHdr)
                {
                    hdrMetadata = ReadEnhancementHdrMetadata(probe, input);
                    foreach (var item in hdrMetadata) prepared.InsertRange(prepared.Count - 2, new[] { item.Key, item.Value });
                    notice += Environment.NewLine + "[VideoEnhancement] original HDR static metadata fields: " + hdrMetadata.Count;
                }
                if (faststart) prepared.InsertRange(prepared.Count - 2, new[] { "--mux-option", "movflags:+faststart" });
                stage.DirectArguments = SharedFrucCore.JoinArguments(prepared);
                return notice;
            };
            request.PostRunValidation = delegate {
                var actual = Probe(probe, staging);
                if ((source.IsInterlaced || options.AiInterpolation) && options.PreviewSeconds == 0)
                {
                    double expected = OutputFps(source, options.AiInterpolation);
                    double measured = BitrateRecommendationCore.ParseMediaFps(actual);
                    if (expected > 0 && measured > 0 && Math.Abs(expected - measured) > Math.Max(expected * 0.01, 2 / Math.Max(1, duration)))
                        return "TrueHDR 2× output frame rate mismatch: " + measured.ToString("0.###", CultureInfo.InvariantCulture) +
                            " fps; expected " + expected.ToString("0.###", CultureInfo.InvariantCulture) + " fps.";
                }
                if (actual.IsInterlaced) return "TrueHDR output validation failed: interlaced video.";
                if (source.IsHdr)
                {
                    var actualMetadata = ReadEnhancementHdrMetadata(probe, staging);
                    if (hdrMetadata == null || actualMetadata.Count != hdrMetadata.Count) return "HDR static metadata fields changed.";
                    foreach (var pair in hdrMetadata)
                    {
                        string value;
                        if (!actualMetadata.TryGetValue(pair.Key, out value) || value != pair.Value)
                            return "HDR static metadata changed: " + pair.Key;
                    }
                }
                var size = OutputSize(options, source);
                bool signal = options.ConvertHdr ? actual.ColorSpace == "bt2020nc" && actual.ColorTransfer == "smpte2084" && actual.ColorPrimaries == "bt2020" :
                    actual.IsHdr == source.IsHdr && actual.ColorSpace == SdrTag(source.ColorSpace) && actual.ColorTransfer == SdrTag(source.ColorTransfer) && actual.ColorPrimaries == SdrTag(source.ColorPrimaries) &&
                    actual.ColorRange == (source.ColorRange == "pc" || (source.PixelFormat ?? "").StartsWith("yuvj", StringComparison.Ordinal) ? "pc" : "tv");
                if (actual.VideoCodec != options.Codec.ToLowerInvariant() || actual.PixelFormat != "yuv420p10le" ||
                    !signal || actual.Width != size.Width || actual.Height != size.Height ||
                    AudioOutputCore.Tracks(actual).Count != AudioOutputCore.Tracks(source).Count)
                    return "Video enhancement output validation failed: video codec, size, color tags, or audio track count.";
                return null;
            };
            request.PostRunCommit = delegate { File.Move(staging, output); request.OutputFiles[0] = output; };
            return request;
        }

        internal static int RunCli(string[] args)
        {
            try
            {
                if (args.Length != 2 && args.Length != 3) throw new ArgumentException("Usage: --truehdr|--video-enhance <input> [options.json]");
                bool enhance = args[0] == "--video-enhance";
                var options = new TrueHdrOptions();
                if (enhance) { options.ConvertHdr=false; options.EnhanceMode="Auto"; }
                if (args.Length == 3)
                {
                    var serializer = new JavaScriptSerializer();
                    string json = File.ReadAllText(args[2]);
                    options = serializer.Deserialize<TrueHdrOptions>(json);
                    if (options == null) throw new InvalidDataException("Invalid enhancement options.");
                    if (enhance)
                    {
                        var fields=serializer.Deserialize<Dictionary<string,object>>(json);
                        var keys=new HashSet<string>(fields.Keys,StringComparer.OrdinalIgnoreCase);
                        if(!keys.Contains("ConvertHdr"))options.ConvertHdr=false;
                        if(!keys.Contains("EnhanceMode"))options.EnhanceMode="Auto";
                    }
                }
                var config = new FgsConfig(NativeStartupCore.FindAppRoot(AppDomain.CurrentDomain.BaseDirectory), null);
                config.Load();
                var request = Prepare(config, args[1], null, options);
                using (var task = new BridgeTaskCoordinator())
                using (var done = new ManualResetEvent(false))
                {
                    int code = 1;
                    task.LogLine += delegate(object sender, BridgeLogLineEventArgs e) { NativeStartupCore.WriteProtocolLine(e.Line); };
                    task.Completed += delegate(object sender, BridgeExecutionCompletedEventArgs e) {
                        if (e.Result.Exception != null) NativeStartupCore.WriteProtocolLine(e.Result.Exception.Message);
                        code = e.Result.Cancelled ? 2 : e.Result.ExitCode == 0 && e.Result.Exception == null ? 0 : 1;
                        done.Set();
                    };
                    ConsoleCancelEventHandler cancel = delegate(object sender, ConsoleCancelEventArgs e) { e.Cancel = true; task.Cancel(); };
                    Console.CancelKeyPress += cancel;
                    try { task.Start(new BridgeTaskRequest { ExecutionRequest = request }); done.WaitOne(); }
                    finally { Console.CancelKeyPress -= cancel; }
                    return code;
                }
            }
            catch (Exception error) { NativeStartupCore.WriteProtocolLine(error.Message); return 1; }
        }
    }
}

namespace FilmGrainStudioPreview
{
    internal static class HdrToSdrCore
    {
        internal static bool Eligible(MediaProbeInfo source)
        {
            return source != null && source.HasVideo && source.IsHdr &&
                source.Width > 0 && source.Height > 0 && source.Width % 2 == 0 && source.Height % 2 == 0;
        }

        private static List<string> Conversion(MediaProbeInfo source, string output, string algorithm, string settings)
        {
            string deinterlace = source.IsInterlaced ? SharedHdrPreprocessCore.DeinterlaceFilter("BWDIF_CUDA") : "";
            return SharedHdrPreprocessCore.BuildTunedToSdr(source.PathValue, output, source, algorithm, false, deinterlace, settings);
        }

        internal static Tuple<System.Drawing.Bitmap, System.Drawing.Bitmap> RenderLiveFrame(string ffmpeg, MediaProbeInfo source,
            double position, string algorithm, string settings, bool cpuReference, string nvencReference, CancellationToken token)
        {
            if (!File.Exists(ffmpeg)) throw new FileNotFoundException("Configure ffmpeg.exe in FGS settings.", ffmpeg);
            if (HdrToneSettings.RequiresVulkan(algorithm) || (algorithm == "hable" && !string.IsNullOrEmpty(nvencReference)))
                return RenderSharedFrameComparison(ffmpeg, nvencReference, source, position, algorithm, settings, cpuReference, token);
            var tuned = Conversion(source, "-", algorithm, settings);
            string notice;
            var selected = SharedHdrPreprocessCore.SelectTunedAutomatic(ffmpeg, tuned, algorithm, out notice, settings: settings);
            token.ThrowIfCancellationRequested();
            bool vulkan = selected[selected.IndexOf("-vf") + 1].Contains("libplacebo=");
            bool vulkanReference = vulkan && !cpuReference;
            var reference = Conversion(source, "-", "hable", "");
            if (vulkanReference) reference = SharedHdrPreprocessCore.BuildTunedGpuArguments(reference, "");
            var original = RenderStill(ffmpeg, reference, position, token);
            try
            {
                var output = algorithm == "hable" && string.IsNullOrEmpty(settings) && vulkan == vulkanReference
                    ? new System.Drawing.Bitmap(original) :
                    RenderStill(ffmpeg, selected, position, token);
                original.Tag = vulkanReference ? "Vulkan Hable" : "CPU Hable";
                output.Tag = (vulkan ? "Vulkan " : "CPU ") + algorithm;
                return Tuple.Create(original, output);
            }
            catch { original.Dispose(); throw; }
        }

        internal static List<string> NvencReferenceArguments(MediaProbeInfo source, string frame, string output)
        {
            string matrix = KnownColor(source.ColorSpace, "bt2020nc");
            string primaries = KnownColor(source.ColorPrimaries, "bt2020");
            string range = source.ColorRange == "pc" || source.ColorRange == "full" || source.ColorRange == "jpeg" ? "full" : "limited";
            string colorspace = "hdr2sdr=hable,matrix=" + matrix + ":bt709,colorprim=" + primaries +
                ":bt709,transfer=" + source.ColorTransfer + ":bt709,range=" + range + ":limited";
            return new List<string> { "--avsw", "--video-track", "1", "--frames", "1", "-i", frame,
                "--codec", "raw", "--output-csp", "yuv420", "--output-depth", "8", "--output-format", "y4m",
                "--y4m-timestamp", "--vpp-colorspace", colorspace, "--colormatrix", "bt709", "--colorprim", "bt709",
                "--transfer", "bt709", "--colorrange", "limited", "-o", output };
        }

        private static string KnownColor(string value, string fallback)
        {
            return string.IsNullOrWhiteSpace(value) || value == "unknown" || value == "reserved" ? fallback : value;
        }

        internal static List<string> SharedReferenceFrameArguments(MediaProbeInfo source, string frame, double position)
        {
            var args = new List<string> { "-hide_banner", "-loglevel", "error", "-y", "-ss",
                position.ToString("0.######", CultureInfo.InvariantCulture), "-i", source.PathValue, "-map", "0:v:0",
                "-an", "-sn", "-dn" };
            if (source.IsInterlaced)
            {
                string bob = SharedHdrPreprocessCore.DeinterlaceFilter("BWDIF_CUDA", source);
                args.AddRange(new[] { "-vf", bob + "format=yuv420p10le" });
            }
            args.AddRange(new[] { "-frames:v", "1", "-c:v", "ffv1", "-threads:v", "1", "-f", "matroska", frame });
            return args;
        }

        private static Tuple<System.Drawing.Bitmap, System.Drawing.Bitmap> RenderSharedFrameComparison(string ffmpeg, string nvenc,
            MediaProbeInfo source, double position, string algorithm, string settings, bool cpuReference, CancellationToken token)
        {
            string directory = Path.Combine(Path.GetTempPath(), "fgs-hdr-compare-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                // Decode and, if needed, Bob once upstream of both tone mappers.
                string frame = Path.Combine(directory, "frame.mkv");
                string referencePath = Path.Combine(directory, "reference.y4m");
                RunFfmpegPreview(ffmpeg, SharedReferenceFrameArguments(source, frame, position), frame, token);
                var tuned = SharedHdrPreprocessCore.BuildTunedToSdr(frame, "-", source, algorithm, false, "", settings);
                string notice;
                var selected = SharedHdrPreprocessCore.SelectTunedAutomatic(ffmpeg, tuned, algorithm, out notice, settings: settings);
                token.ThrowIfCancellationRequested();
                System.Drawing.Bitmap original;
                string referenceLabel;
                if (!string.IsNullOrEmpty(nvenc))
                {
                    TrueHdrCore.RunLiveFrameTool(nvenc, NvencReferenceArguments(source, frame, referencePath), token);
                    var sdr = new MediaProbeInfo { Width = source.Width, Height = source.Height, ColorRange = "tv", ColorSpace = "bt709" };
                    original = TrueHdrPreviewFrames.Read(referencePath, sdr, false, TrueHdrPreviewFrames.ReferenceWhite, token);
                    referenceLabel = "NVEncC Hable";
                }
                else
                {
                    var reference = SharedHdrPreprocessCore.BuildTunedToSdr(frame, "-", source, "hable", false, "", "");
                    if (!cpuReference) reference = SharedHdrPreprocessCore.BuildTunedGpuArguments(reference, "");
                    original = RenderStill(ffmpeg, reference, null, token);
                    referenceLabel = cpuReference ? "CPU Hable" : "Vulkan Hable";
                }
                try
                {
                    var output = RenderStill(ffmpeg, selected, null, token);
                    original.Tag = referenceLabel;
                    string curveLabel = algorithm == "spline" ? "Spline" : algorithm == "bt.2390" ? "BT.2390" : "Hable";
                    output.Tag = (selected[selected.IndexOf("-vf") + 1].Contains("libplacebo=") ? "Vulkan " : "CPU ") + curveLabel;
                    return Tuple.Create(original, output);
                }
                catch { original.Dispose(); throw; }
            }
            finally { try { Directory.Delete(directory, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }

        private static System.Drawing.Bitmap RenderStill(string ffmpeg, List<string> args, double? position, CancellationToken token)
        {
            string png = Path.Combine(Path.GetTempPath(), "fgs-sdr-" + Guid.NewGuid().ToString("N") + ".png");
            try
            {
                args.RemoveRange(args.IndexOf("-c:v"), args.Count - args.IndexOf("-c:v"));
                args.Remove("-copyts");
                args.Remove("-start_at_zero");
                if (position.HasValue)
                    args.InsertRange(args.IndexOf("-i"), new[] { "-ss", position.Value.ToString("0.######", CultureInfo.InvariantCulture) });
                int filter = args.IndexOf("-vf") + 1;
                args[filter] += ",scale=in_range=tv:out_range=pc:in_color_matrix=bt709,format=rgb24";
                args.AddRange(new[] { "-frames:v", "1", "-threads:v", "1", "-c:v", "png", "-f", "image2", "-update", "1", png });
                RunFfmpegPreview(ffmpeg, args, png, token);
                using (var image = System.Drawing.Image.FromFile(png)) return new System.Drawing.Bitmap(image);
            }
            finally { File.Delete(png); }
        }

        private static void RunFfmpegPreview(string ffmpeg, List<string> args, string output, CancellationToken token)
        {
            var log = new System.Text.StringBuilder();
            int exit = NativeLibraryTools.RunProcessEnvironment(ffmpeg, args, Path.GetDirectoryName(ffmpeg), null,
                30000, token, line => { lock (log) if (log.Length < 16384) log.AppendLine(line); });
            token.ThrowIfCancellationRequested();
            if (exit != 0 || !File.Exists(output)) throw new IOException("HDR → SDR preview failed.\n" + log);
        }

        internal static BridgeExecutionRequest Prepare(FgsConfig config, string input, MediaProbeInfo source, TrueHdrOptions options,
            string algorithm, string settings, out string finalOutput)
        {
            if (!Eligible(source)) throw new InvalidDataException("HDR → SDR requires HDR10 PQ or HLG video with even dimensions.");
            input = Path.GetFullPath(input);
            string ffmpeg = Path.Combine(config.Get("FFMPEG_DIR"), "ffmpeg.exe");
            string probe = Path.Combine(config.Get("FFMPEG_DIR"), "ffprobe.exe");
            if (!File.Exists(ffmpeg)) throw new FileNotFoundException("Configure ffmpeg.exe in FGS settings.", ffmpeg);
            if (!File.Exists(probe)) throw new FileNotFoundException("Configure ffprobe.exe in FGS settings.", probe);
            if (source.Identity != null && !source.Identity.IsCurrent(input, probe))
                throw new IOException("Source changed; reselect and probe it again: " + input);
            var original = new FileInfo(input);
            long length = original.Length;
            DateTime modified = original.LastWriteTimeUtc;

            double duration, start = 0;
            double.TryParse(source.Duration, NumberStyles.Float, CultureInfo.InvariantCulture, out duration);
            int seconds = options.PreviewSeconds;
            bool wholeSource = false, resetStart = false;
            if (seconds != 0)
            {
                if (seconds < 1 || seconds > 86400 || !SharedEncodePreviewCore.TryParseStart(options.PreviewStart, out start))
                    throw new InvalidDataException("Invalid HDR → SDR preview start or duration: " + input);
                wholeSource = SharedEncodePreviewCore.UseWholeSource(source.Duration, seconds);
                if (wholeSource) seconds = 0;
                else if (duration > 0 && start >= duration)
                {
                    resetStart = true;
                    start = 0;
                }
            }

            var audio = new Dictionary<string, string> {
                { "FG_AUDIO_MODE", config.Get("AUDIO_MODE") }, { "FG_AUDIO_BITRATE", config.Get("AUDIO_BITRATE") }
            };
            string directory = string.Equals(config.Get("OUTPUT_MODE"), "CUSTOM", StringComparison.OrdinalIgnoreCase)
                ? config.Get("OUTPUT_CUSTOM_DIR") : Path.GetDirectoryName(input);
            if (!Directory.Exists(directory)) throw new DirectoryNotFoundException(directory);
            string ext = options.Mp4 ? ".mp4" : ".mkv";
            string codec = options.Codec;
            if (codec != "HEVC" && codec != "AV1") throw new InvalidDataException("Invalid HDR → SDR codec.");
            string preset = options.Preset;
            if (Array.IndexOf(new[] { "p1", "p2", "p3", "p4", "p5", "p6", "p7" }, preset) < 0)
                throw new InvalidDataException("Invalid NVENC preset.");
            bool mp4 = options.Mp4;
            bool faststart = mp4 && config.GetBool("MP4_FASTSTART");
            var rate = TrueHdrCore.RateState(options);
            int bitrate = TrueHdrCore.Bitrate(options, source);
            string curveSuffix = HdrToneSettings.RequiresVulkan(algorithm) ? algorithm + "_" : "";
            string output = MediaOutputPath.FromFileName(directory, Path.GetFileNameWithoutExtension(input) + "_HDRtoSDR_" + curveSuffix + codec + "_" +
                NvencRateControlCore.FileToken(rate, bitrate) + (seconds > 0 ? "_Preview_" + (resetStart ? "000000" : options.PreviewStart.Replace(":", "")) +
                "_" + TrueHdrCore.Number(seconds) + "s" : "") + ext);
            finalOutput = output;
            if (File.Exists(output)) throw new IOException("Output already exists: " + output);
            string staging = MediaOutputPath.Temporary(directory, ".fgs-hdr-sdr-", ext);
            var conversion = Conversion(source, staging, algorithm, settings);
            conversion[conversion.IndexOf("-i") + 1] = input;
            var stage = new BridgeExecutionStage {
                ToolPath = ffmpeg, WorkingDirectory = Path.GetDirectoryName(ffmpeg),
                ProgressDurationSeconds = seconds > 0 ? seconds : duration, StageCurrent = 1, StageTotal = 1,
                TelemetrySource = BridgeTelemetrySource.Muxed, StageText = "HDR → SDR → " + codec + " NVENC"
            };
            stage.BeforeRunPreparation = delegate {
                var current = new FileInfo(input);
                if (!current.Exists || current.Length != length || current.LastWriteTimeUtc != modified ||
                    (source.Identity != null && !source.Identity.IsCurrent(input, probe)))
                    throw new IOException("Source changed: " + input);
                if (File.Exists(output)) throw new IOException("Output already exists: " + output);
                if (AudioOutputCore.Get(audio, "FG_AUDIO_BITRATE", "256") == "SOURCE")
                    AudioOutputCore.EstimateMissing(input, probe, source, audio);
                string notice;
                var args = SharedHdrPreprocessCore.SelectTunedAutomatic(ffmpeg, conversion, algorithm, out notice, settings: settings);
                if (seconds > 0)
                {
                    args.Remove("-copyts");
                    args.Remove("-start_at_zero");
                    args.InsertRange(args.IndexOf("-i"), new[] { "-ss", start.ToString(CultureInfo.InvariantCulture) });
                    // Stream-copied audio can include packets from the previous video keyframe.
                    args.InsertRange(args.Count - 1, new[] { "-t", TrueHdrCore.Number(seconds), "-copypriorss", "0" });
                }
                args.InsertRange(args.IndexOf("-map") + 2, new[] { "-map", "0:a?", "-map_chapters", seconds > 0 ? "-1" : "0" });
                args[args.IndexOf("-c:v") + 1] = codec.ToLowerInvariant() + "_nvenc";
                args[args.IndexOf("-profile:v") + 1] = codec == "HEVC" ? "main10" : "main";
                args[args.IndexOf("-preset") + 1] = preset;
                args.RemoveRange(args.IndexOf("-tune"), 2);
                args.Remove("-an");
                args.InsertRange(args.Count - 1, new[] { "-rc", "vbr", "-b:v", TrueHdrCore.Number(bitrate) + "k" });
                NvencRateControlCore.RequireSupport(ffmpeg, rate);
                string destination = args[args.Count - 1];
                args.RemoveAt(args.Count - 1);
                NvencRateControlCore.Apply(args, rate);
                args.Add(destination);
                args.InsertRange(args.Count - 1, mp4 ? new[] { "-c:a", "aac", "-b:a", "256k" } : new[] { "-c:a", "copy" });
                AudioOutputCore.Apply(args, audio, source, !mp4, false, false);
                if (faststart) args.InsertRange(args.Count - 1, new[] { "-movflags", "+faststart" });
                stage.DirectArguments = SharedFrucCore.JoinArguments(args);
                return notice;
            };
            var request = new BridgeExecutionRequest {
                ToolPath = ffmpeg, WorkingDirectory = stage.WorkingDirectory, DirectProcess = true,
                InputFiles = new[] { input }, DirectStages = new[] { stage }, SkipPreviewSpool = true,
                Environment = new Dictionary<string, string> {
                    { "FG_MODE", "HDR-to-SDR " + codec }, { "FG_HDR_TO_SDR", "1" },
                    { "FG_GRAIN_ENABLED", "0" }, { "FG_NVENC_RATE_CONTROL", rate["FG_NVENC_RATE_CONTROL"] },
                    { "FG_NVENC_CQ", rate["FG_NVENC_CQ"] }, { "FG_BITRATE", TrueHdrCore.Number(bitrate) },
                    { "FG_TRUEHDR_CLIP", seconds > 0 ? "1" : "0" }
                },
                OutputFiles = new List<string> { staging }, TemporaryFiles = new[] { staging },
                ProgressDurationSeconds = stage.ProgressDurationSeconds,
                ExecutionNotice = (wholeSource ? "[Preview] Source shorter than requested clip; encoding the whole source.\n" : "") +
                    (resetStart ? "[Preview] Requested start is outside this source; encoding the requested duration from 00:00:00.\n" : "") +
                    "[HDR-to-SDR] Output: " + output
            };
            request.PostRunValidation = delegate {
                var actual = TrueHdrCore.Probe(probe, staging);
                if (actual.IsInterlaced || actual.VideoCodec != codec.ToLowerInvariant() || actual.PixelFormat != "yuv420p10le" ||
                    actual.ColorRange != "tv" || actual.ColorSpace != "bt709" || actual.ColorTransfer != "bt709" ||
                    actual.ColorPrimaries != "bt709" || actual.Width != source.Width || actual.Height != source.Height ||
                    AudioOutputCore.Tracks(actual).Count != AudioOutputCore.Tracks(source).Count)
                    return "HDR → SDR output validation failed: codec, resolution, BT.709 tags, or audio track count.";
                return null;
            };
            request.PostRunCommit = delegate { File.Move(staging, output); request.OutputFiles[0] = output; };
            return request;
        }
    }
}
