using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;

internal static class CommandAudit
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
    private static void Set(object value, string name, object item) { value.GetType().GetProperty(name, Flags).SetValue(value, item, null); }
    private static void Field(object value, string name, object item) { value.GetType().GetField(name, Flags).SetValue(value, item); }
    private static string Option(IList<string> args, string name) { return args[args.IndexOf(name) + 1]; }

    private static int Main(string[] args)
    {
        if (args.Length == 1 && args[0].StartsWith("--pipe-audit-", StringComparison.Ordinal))
        {
            switch (args[0])
            {
                case "--pipe-audit-fail": return 17;
                case "--pipe-audit-block": System.Threading.Thread.Sleep(30000); return 0;
                case "--pipe-audit-source":
                    byte[] fixture = new byte[] { 0, 1, 2, 255, 128, 13, 10 };
                    Console.OpenStandardOutput().Write(fixture, 0, fixture.Length); return 0;
                case "--pipe-audit-worker": Console.OpenStandardInput().CopyTo(Console.OpenStandardOutput()); return 0;
                case "--pipe-audit-sink":
                    using (var data = new MemoryStream())
                    {
                        Console.OpenStandardInput().CopyTo(data);
                        File.WriteAllBytes("pipe-capture.bin", data.ToArray());
                        return data.ToArray().SequenceEqual(new byte[] { 0, 1, 2, 255, 128, 13, 10 }) ? 0 : 18;
                    }
            }
        }
        var assembly = Assembly.LoadFrom(args[0]);
        var nvenc = assembly.GetType("FilmGrainStudioPreview.NvencEnhancementProgress", true);
        var parseNvenc = nvenc.GetMethod("Parse", Flags);
        object sample = parseNvenc.Invoke(null, new object[]{"5640 frames: 53.63 fps, 77531 kbps, GPU 76%, VE 53%"});
        Require(sample != null && (double)nvenc.GetField("Kbps", Flags).GetValue(sample) == 77531, "Consumer NVEncC bitrate");
        object progress = nvenc.GetMethod("Progress", Flags).Invoke(sample, new object[]{238.585,60.0});
        var pt = progress.GetType();
        Require((bool)pt.GetProperty("HasProgress").GetValue(progress,null) &&
            (int)pt.GetProperty("ProgressPermille").GetValue(progress,null)==394 &&
            (string)pt.GetProperty("EtaText").GetValue(progress,null)=="00:02:41" &&
            (string)pt.GetProperty("SpeedText").GetValue(progress,null)=="0.89", "Piped consumer progress, ETA and output FPS");
        Require(parseNvenc.Invoke(null,new object[]{"[pipe producer] [100.0%] 14313 frames: 54.33 fps, 1492992 kbps, remain 0:00:00"})==null, "Reject raw producer progress");
        sample = parseNvenc.Invoke(null,new object[]{"[50.0%] 300/600 frames: 60.0 fps, 20000 kbps, remain 0:00:05, GPU 50%"});
        progress = nvenc.GetMethod("Progress", Flags).Invoke(sample,new object[]{10.0,60.0});
        Require((int)pt.GetProperty("ProgressPermille").GetValue(progress,null)==500 &&
            (string)pt.GetProperty("EtaText").GetValue(progress,null)=="0:00:05", "Native percentage and ETA retained");
        Require(parseNvenc.Invoke(null,new object[]{"encoded 14313 frames, 53.57 fps, 74655.30 kbps, 2123.00 MB"})!=null, "Final encoder counters");
        var core = assembly.GetType("FilmGrainStudioPreview.TrueHdrCore", true);
        var options = Activator.CreateInstance(assembly.GetType("FilmGrainStudioPreview.TrueHdrOptions", true));
        var source = Activator.CreateInstance(assembly.GetType("FilmGrainStudioPreview.MediaProbeInfo", true));
        if (args.Length >= 5)
        {
            var probe = core.GetMethod("Probe", Flags);
            foreach (string path in args.Skip(4))
            {
                var media = probe.Invoke(null, new object[] { args[3], path });
                var type = media.GetType();
                Require((string)type.GetField("VideoCodec", Flags).GetValue(media) == "hevc" &&
                    (string)type.GetField("PixelFormat", Flags).GetValue(media) == "yuv420p10le" &&
                    (string)type.GetField("ColorSpace", Flags).GetValue(media) == "bt2020nc" &&
                    (string)type.GetField("ColorTransfer", Flags).GetValue(media) == "smpte2084" &&
                    (string)type.GetField("ColorPrimaries", Flags).GetValue(media) == "bt2020" &&
                    ((System.Collections.IList)type.GetField("AudioTracks", Flags).GetValue(media)).Count == 2,
                    "TrueHDR probe must read HDR10 tags and both audio tracks: " + path);
            }
        }
        var build = core.GetMethod("Arguments", Flags);
        var rangePolicy = assembly.GetType("FilmGrainStudioPreview.SharedEncodePreviewCore").GetMethod("UseWholeSource", Flags);
        Require((bool)rangePolicy.Invoke(null, new object[] { "19.5", 30 }), "Short source encodes whole");
        Require(!(bool)rangePolicy.Invoke(null, new object[] { "30", 30 }) &&
            !(bool)rangePolicy.Invoke(null, new object[] { "N/A", 30 }) &&
            !(bool)rangePolicy.Invoke(null, new object[] { "19.5", 0 }), "Only valid, strictly shorter clips bypass cutting");
        var retry = core.GetMethod("LiveFrameRetryBudget", Flags);
        Require((int)retry.Invoke(null, new object[] { "avsw: all frames in the trim range are before the first keyframe and cannot be decoded (offset 119).", 1 }) == 120, "NVEncC keyframe retry");
        Require((int)retry.Invoke(null, new object[] { "failed to initialize file reader(s).", 1 }) == 0, "Unrelated NVEncC errors are not retried");
        var frames = assembly.GetType("FilmGrainStudioPreview.TrueHdrPreviewFrames", true);
        double white = (double)frames.GetMethod("PqToNits", Flags).Invoke(null, new object[] { 1.0 });
        Require(Math.Abs(white - 10000) < 0.001, "ST 2084 white level");
        Require((string)core.GetMethod("Speed", Flags).Invoke(null, new object[] { "60", 24000.0 / 1001 }) == "2.5", "TrueHDR speed multiplier");
        var live = (IList<string>)core.GetMethod("LiveFrameArguments", Flags).Invoke(null, new object[] {
            "test.mkv", "frame.y4m", 2.5, new[] { 125, 75, 44, 1000 }, false });
        Require(Option(live, "--codec") == "raw" && Option(live, "--frames") == "1" &&
            Option(live, "--seek") == "2.5" && !live.Contains("--output-depth") && Option(live, "--output-format") == "y4m" &&
            Option(live, "--vpp-ngx-truehdr") == "contrast=125,saturation=75,middlegray=44,maxluminance=1000", "Live TrueHDR frame");
        var interlacedLive = (IList<string>)core.GetMethod("LiveFrameArguments", Flags).Invoke(null, new object[] {
            "test.mkv", "frame.y4m", 2.5, new[] { 125, 75, 44, 1000 }, true });
        Require(Option(interlacedLive, "--frames") == "2" && Option(interlacedLive, "--vpp-yadif") == "mode=bob", "YADIF preview and lookahead");
        Require((int)retry.Invoke(null, new object[] { "all frames in the trim range are before the first keyframe and cannot be decoded (offset 119)", 2 }) == 121, "YADIF preview retry keeps lookahead");
        if (args.Length > 2) core.GetMethod("RequireTrueHdr", Flags).Invoke(null, new object[] { args[2] });
        var help = core.GetMethod("AdvertisesTrueHdr", Flags);
        Require((bool)help.Invoke(null, new object[] { "  --vpp-ngx-truehdr [<param1>=<value>]" }), "Optional help syntax");
        Require(!(bool)help.Invoke(null, new object[] { "  --vpp-ngx-truehdr-experimental" }), "Help option boundary");
        if (args.Length > 1) Require((bool)help.Invoke(null, new object[] { File.ReadAllText(args[1]) }), "Release help syntax");
        Field(source, "HasVideo", true);
        Field(source, "Width", 1920);
        Field(source, "Height", 1080);
        Field(source, "AvgFrameRate", "24000/1001");
        Field(source, "ColorTransfer", "bt709");
        Field(source, "ColorSpace", "smpte170m");
        Field(source, "ColorRange", "pc");
        Field(source, "HasAudio", true);
        Field(source, "AudioCodec", "aac");
        string input = @"I:\-=Converter=-\素材 & (1).mkv";
        string output = @"I:\-=Converter=-\成片.mkv";
        Field(source, "Width", 2);
        Field(source, "Height", 2);
        var read = frames.GetMethods(Flags).Single(m => m.Name == "Read" && m.GetParameters()[0].ParameterType == typeof(Stream));
        foreach (bool hdr in new[] { false, true })
        foreach (bool tenBit in new[] { false, true })
        {
            string header = "YUV4MPEG2 W2 H2 F24:1 Ip A1:1 C" + (tenBit ? "420p10" : "420mpeg2") + " XCOLORRANGE=LIMITED\nFRAME\n";
            byte[] raw = System.Text.Encoding.ASCII.GetBytes(header).Concat(tenBit ? new byte[] { 64, 0, 64, 0, 172, 3, 172, 3, 0, 2, 0, 2 } : new byte[] { 16, 16, 235, 235, 128, 128 }).ToArray();
            using (var stream = new MemoryStream(raw))
            using (var bmp = (IDisposable)read.Invoke(null, new object[] { stream, source, hdr, 1000, System.Threading.CancellationToken.None }))
            {
                var getPixel = bmp.GetType().GetMethod("GetPixel");
                object black = getPixel.Invoke(bmp, new object[] { 0, 0 });
                object whitePixel = getPixel.Invoke(bmp, new object[] { 0, 1 });
                var red = black.GetType().GetProperty("R");
                Require((byte)red.GetValue(black, null) == 0 && (byte)red.GetValue(whitePixel, null) == 255, "Y4M preview black and white");
            }
        }
        // Missing SD matrix must match the corresponding BT.709 signal,
        // not BT.601 inferred from a small frame. Explicit BT.601 survives.
        int matrix709 = ReadMatrixPixel(read, source, "bt709", "");
        int matrix601 = ReadMatrixPixel(read, source, "smpte170m", "");
        Require(matrix709 != matrix601, "Matrix test requires distinguishable chroma");
        foreach (string missing in new[] { "", "unknown", "unspecified" })
        {
            Require(ReadMatrixPixel(read, source, missing, "") == matrix709 &&
                ReadMatrixPixel(read, source, missing, "unknown") == matrix709,
                "Untagged SD preview defaults to BT.709");
        }
        Require(ReadMatrixPixel(read, source, "smpte170m", "unspecified") == matrix601 &&
            ReadMatrixPixel(read, source, "bt470bg", "") == matrix601 &&
            ReadMatrixPixel(read, source, "bt709", "smpte170m") == matrix601,
            "Explicit BT.601 matrix survives absent/unknown header and header precedence");
        Console.WriteLine("PASS SD preview matrix defaults and explicit BT.601");
        // Native VSR raw output: planar 4:4:4 16-bit, distinct chroma for every pixel.
        Field(source, "ColorSpace", "bt709");
        string header444 = "YUV4MPEG2 W2 H2 F24:1 Ip A1:1 C444p16 XCOLORRANGE=LIMITED\nFRAME\n";
        ushort[] samples444 = { 4096, 60160, 32768, 32768, 32768, 32768, 32768, 32768, 32768, 32768, 61440, 4096 };
        byte[] raw444 = System.Text.Encoding.ASCII.GetBytes(header444).Concat(samples444.SelectMany(v => BitConverter.GetBytes(v))).ToArray();
        using (var stream444 = new MemoryStream(raw444))
        using (var bitmap444 = (IDisposable)read.Invoke(null, new object[] { stream444, source, false, 1000, System.Threading.CancellationToken.None }))
        {
            var getPixel = bitmap444.GetType().GetMethod("GetPixel");
            var black = getPixel.Invoke(bitmap444, new object[] { 0, 0 });
            var white444 = getPixel.Invoke(bitmap444, new object[] { 1, 0 });
            var red444 = getPixel.Invoke(bitmap444, new object[] { 0, 1 });
            var cyan444 = getPixel.Invoke(bitmap444, new object[] { 1, 1 });
            var red = black.GetType().GetProperty("R");
            var green = black.GetType().GetProperty("G");
            var blue = black.GetType().GetProperty("B");
            Require((byte)red.GetValue(black, null) == 0 && (byte)green.GetValue(black, null) == 0 && (byte)blue.GetValue(black, null) == 0 &&
                (byte)red.GetValue(white444, null) == 255 && (byte)green.GetValue(white444, null) == 255 && (byte)blue.GetValue(white444, null) == 255 &&
                (byte)red.GetValue(red444, null) > (byte)green.GetValue(red444, null) &&
                (byte)red.GetValue(cyan444, null) < (byte)green.GetValue(cyan444, null), "444p16 native preview RGB channels and per-pixel chroma");
        }
        Field(source, "ColorSpace", "smpte170m");
        var failure = core.GetMethod("EnhancementPreviewConversionFailed", Flags);
        Require((bool)failure.Invoke(null, new object[] { "cspconv: unsupported csp conversion: yuv444(16bit) -> yv12(10bit)." }) &&
            !(bool)failure.Invoke(null, new object[] { "resolution change: normalization resize falls back from ngx-vsr to bicubic." }),
            "Fail on corrupt raw output even when exit=0, not on normalization warning");
        var decode = core.GetMethod("EnhancementDecodeArguments", Flags);
        Field(source, "PathValue", input);
        Field(source, "PixelFormat", "yuv420p10le");
        var decode10 = (IList<string>)decode.Invoke(null, new object[] { "original.y4m", 2.76, source });
        Require(Option(decode10, "-i") == input && Option(decode10, "-ss") == "2.76" && Option(decode10, "-pix_fmt") == "yuv420p10le" &&
            Option(decode10, "-frames:v") == "1" && Option(decode10, "-f") == "yuv4mpegpipe", "Quick original decode preserves 10-bit and exact path");
        Field(source, "PixelFormat", "yuv420p");
        var decode8 = (IList<string>)decode.Invoke(null, new object[] { "original.y4m", 0.0, source });
        Require(Option(decode8, "-pix_fmt") == "yuv420p", "8-bit original remains 8-bit");
        Field(source, "Width", 1920);
        Field(source, "Height", 1080);
        var invoke = new object[] { input, output, options, source, new Dictionary<string, string>() };
        var command = (IList<string>)build.Invoke(null, invoke);
        Require(Option(command, "--vpp-ngx-truehdr") == "contrast=125,saturation=75,middlegray=44,maxluminance=1000", "Picture defaults");
        Require(command.Count(v => v.StartsWith("--vpp", StringComparison.Ordinal)) == 1, "Only TrueHDR effect");
        Require(command.Count(v => v == "--max-cll") == 1 && Option(command, "--max-cll") == "1000,300", "HEVC default HDR10 content light metadata");
        Require(Option(command, "--colormatrix") == "bt2020nc" && Option(command, "--colorprim") == "bt2020" &&
            Option(command, "--transfer") == "smpte2084" && Option(command, "--output-depth") == "10", "HDR10 output");
        Require(Option(command, "-i") == input && Option(command, "-o") == output && Option(command, "--audio-copy") == "1", "Paths and audio");
        Require((string)source.GetType().GetField("ColorTransfer").GetValue(source) == "bt709" &&
            (string)source.GetType().GetField("ColorSpace").GetValue(source) == "smpte170m", "SDR source unchanged");
        Require(!command.Contains("--vpp-yadif"), "Progressive SDR has no deinterlacer");
        Require(!command.Contains("--seek") && !command.Contains("--seekto"), "Full encode timeline");
        Field(source, "FieldOrder", "tt");
        Field(source, "AvgFrameRate", "30000/1001");
        double outputFps = (double)core.GetMethod("OutputFps", Flags).Invoke(null, new object[] { source, false });
        Require(Math.Abs(outputFps - 60000.0 / 1001) < 0.000001, "Interlaced SDR Bob doubles frame rate");
        var interlaced = (IList<string>)build.Invoke(null, invoke);
        Require(Option(interlaced, "--vpp-yadif") == "mode=bob" &&
            interlaced.IndexOf("--vpp-yadif") < interlaced.IndexOf("--vpp-ngx-truehdr"), "Interlaced SDR YADIF before TrueHDR");
        Field(source, "FieldOrder", "progressive");
        Field(source, "AvgFrameRate", "24000/1001");
        Set(options, "PreviewStart", "00:01:05");
        Set(options, "PreviewSeconds", 30);
        command = (IList<string>)build.Invoke(null, invoke);
        Require(Option(command, "--seek") == "65" && Option(command, "--seekto") == "95", "Preview timeline");
        var producer = core.GetMethod("InterpolationArguments", Flags);
        var producerArgs = new object[] { input, options, source };
        Set(options, "AiInterpolation", true);
        Field(source, "PixelFormat", "yuv420p");
        var pipe = (IList<string>)producer.Invoke(null, producerArgs);
        command = (IList<string>)build.Invoke(null, invoke);
        Require(Option(pipe, "--output-format") == "nut" && Option(pipe, "-o") == "-" &&
            Option(pipe, "-i") == input && pipe.Contains("--audio-copy") &&
            Option(pipe, "--vpp-nvvfx-framegen").Contains("multiplier=2") && !pipe.Contains("--vpp-ngx-truehdr") &&
            Option(pipe, "--seek") == "65" && Option(pipe, "--seekto") == "95", "SDR AI pipe producer");
        Require(Option(command, "-i") == "-" && !command.Contains("--seek") &&
            command.Contains("--vpp-ngx-truehdr") && !command.Contains("--vpp-nvvfx-framegen") &&
            Option(command, "--output-depth") == "10" && Option(command, "--max-cll") == "1000,300" && !pipe.Contains("--max-cll"), "TrueHDR pipe consumer");
        Require(Math.Abs((double)core.GetMethod("OutputFps", Flags).Invoke(null, new object[] { source, true }) -
            48000.0 / 1001) < 0.000001, "AI doubles output rate");
        Field(source, "FieldOrder", "tt");
        RequireRejected(producer, producerArgs, "AI producer excludes Bob");
        Field(source, "FieldOrder", "progressive");
        Field(source, "PixelFormat", "yuv420p10le");
        var downconverted = (IList<string>)producer.Invoke(null, producerArgs);
        Require(Option(downconverted, "--output-depth") == "8" &&
            Option(downconverted, "--vpp-nvvfx-framegen").Contains("multiplier=2"), "10-bit SDR produces 8-bit AI 2x stream");
        Set(options, "AiInterpolation", false);
        var queueItem = options.GetType().GetMethod("ForQueueItem", Flags);
        Field(source, "PixelFormat", "yuv420p");
        var noAiTask = queueItem.Invoke(options, new[] { source });
        Require(noAiTask != null && !(bool)options.GetType().GetProperty("AiInterpolation").GetValue(noAiTask, null), "Queue keeps AI off when unchecked");
        Set(options, "AiInterpolation", true);
        var progressiveTask = queueItem.Invoke(options, new[] { source });
        Require(progressiveTask != null && (bool)options.GetType().GetProperty("AiInterpolation").GetValue(progressiveTask, null), "Queue picks AI for progressive SDR");
        Field(source, "FieldOrder", "tt");
        var bobTask = queueItem.Invoke(options, new[] { source });
        Require(bobTask != null && !(bool)options.GetType().GetProperty("AiInterpolation").GetValue(bobTask, null), "Queue picks Bob for interlaced SDR");
        var bobClip = (IList<string>)build.Invoke(null, new[] { input, output, bobTask, source, invoke[4] });
        Require(Option(bobClip, "--seek") == "65" && Option(bobClip, "--seekto") == "95" &&
            Option(bobClip, "--vpp-yadif") == "mode=bob", "Queue Bob clip uses shared range");
        Field(source, "FieldOrder", "progressive");
        var aiClip = (IList<string>)producer.Invoke(null, new[] { input, progressiveTask, source });
        Require(Option(aiClip, "--seek") == "65" && Option(aiClip, "--seekto") == "95" &&
            aiClip.Contains("--vpp-nvvfx-framegen"), "Queue AI clip uses shared range");
        Field(source, "ColorTransfer", "smpte2084");
        Require(queueItem.Invoke(options, new[] { source }) == null, "Queue skips HDR");
        Field(source, "ColorTransfer", "bt709");
        Field(source, "FieldOrder", "progressive");
        Field(source, "PixelFormat", "yuv420p10le");
        var tenBitTask = queueItem.Invoke(options, new[] { source });
        Require(tenBitTask != null && (bool)options.GetType().GetProperty("AiInterpolation").GetValue(tenBitTask, null),
            "Queue picks AI for 10-bit progressive SDR");
        Field(source, "PixelFormat", "yuv420p12le");
        var directTask = queueItem.Invoke(options, new[] { source });
        Require(directTask != null && !(bool)options.GetType().GetProperty("AiInterpolation").GetValue(directTask, null),
            "Queue converts 12-bit progressive SDR directly");
        Set(options, "AiInterpolation", false);
        Set(options, "PreviewStart", "bad");
        RequireRejected(build, invoke, "Invalid preview timestamp");
        Set(options, "PreviewSeconds", 0);
        Set(options, "Codec", "AV1");
        Set(options, "Cq", true);
        Set(options, "Auto", false);
        Set(options, "Target", "25.5");
        Set(options, "Picture", new[] { 0, 200, 10, 2000 });
        command = (IList<string>)build.Invoke(null, invoke);
        Require(Option(command, "--codec") == "av1" && Option(command, "--profile") == "main" &&
            Option(command, "--vbr") == "0" && Option(command, "--vbr-quality") == "25.5", "AV1 CQ output");
        Require(Option(command, "--master-display").Contains("L(20000000,1)"), "Mastering luminance follows target");
        Require(command.Count(v => v == "--max-cll") == 1 && Option(command, "--max-cll") == "1000,300", "AV1 default HDR10 content light metadata");
        Set(options, "Mp4", true);
        foreach (string codec in new[] { "HEVC", "AV1" })
        {
            Set(options, "Codec", codec);
            var mp4 = (IList<string>)build.Invoke(null, invoke);
            Require(mp4.Count(v => v == "--max-cll") == 1 && Option(mp4, "--max-cll") == "1000,300", "MP4 default HDR10 content light metadata: " + codec);
        }
        Set(options, "Mp4", false);
        Set(options, "Picture", new[] { -1, 200, 10, 2000 });
        RequireRejected(build, invoke, "Picture range");
        Set(options, "Picture", new[] { 0, 200, 10, 2000 });
        Field(source, "ColorTransfer", "smpte2084");
        RequireRejected(build, invoke, "HDR input rejected");
        Field(source, "ColorTransfer", "bt709");
        Field(source, "VideoStreamCount", 2);
        RequireRejected(build, invoke, "NVEncC track selection ambiguity rejected");
        Field(source, "VideoStreamCount", 1);
        Field(source, "Width", 1280); Field(source, "Height", 720);
        Field(source, "PixelFormat", "yuv420p");
        Field(source, "ColorSpace", "bt709"); Field(source, "ColorPrimaries", "bt709");
        Field(source, "ColorRange", "tv");
        Set(options, "ConvertHdr", false);
        Set(options, "EnhanceMode", "Auto");
        Set(options, "TargetHeight", 0);
        Set(options, "VsrStrength", 100);
        var native = (IList<string>)build.Invoke(null, invoke);
        Require(Option(native, "--output-res") == "1280x720" && Option(native, "--vpp-resize").Contains("vsr-quality=23") &&
            native.Contains("--avhw") && !native.Contains("--vpp-ngx-truehdr") && !native.Contains("--master-display") &&
            !native.Contains("--max-cll") && Option(native, "--transfer") == "bt709", "Native default SDR VSR 23 and no HDR tagging");
        Set(options, "TargetHeight", 2160);
        var upscale = (IList<string>)build.Invoke(null, invoke);
        Require(Option(upscale, "--output-res") == "3840x2160" && Option(upscale, "--vpp-resize").Contains("vsr-quality=4"),
            "Upscale default VSR 4");
        Field(source, "FieldOrder", "tt");
        var bobEnhanced = (IList<string>)build.Invoke(null, invoke);
        Require(bobEnhanced.Contains("--avsw") && Option(bobEnhanced, "--vpp-yadif") == "mode=bob" &&
            bobEnhanced.IndexOf("--vpp-yadif") < bobEnhanced.IndexOf("--vpp-resize") &&
            Option(bobEnhanced, "--vpp-resize").Contains("vsr-quality=4") &&
            !bobEnhanced.Contains("--vpp-nvvfx-framegen"), "Interlaced enhancement: CUDA Bob before VSR, no additional AI interpolation");
        Field(source, "FieldOrder", "progressive");
        Set(options, "Deband", true); Set(options, "Cas", true); Set(options, "Deblock", true); Set(options, "ConvertHdr", true);
        var stacked = (IList<string>)build.Invoke(null, invoke);
        Require(stacked.IndexOf("--vpp-resize") < stacked.IndexOf("--vpp-deblock") &&
            stacked.IndexOf("--vpp-deblock") < stacked.IndexOf("--vpp-cas") &&
            stacked.IndexOf("--vpp-cas") < stacked.IndexOf("--vpp-libplacebo-deband") &&
            stacked.IndexOf("--vpp-libplacebo-deband") < stacked.IndexOf("--vpp-ngx-truehdr") &&
            Option(stacked, "--vpp-libplacebo-deband").Contains("grain_y=0,grain_c=0") && Option(stacked, "--max-cll") == "1000,300",
            "Enhancement stack and legacy HDR metadata");
        var previewArgs = core.GetMethod("EnhancementFrameArguments", Flags);
        var still = (IList<string>)previewArgs.Invoke(null, new object[] { "same-frame.y4m", "enhanced.y4m", options, source });
        foreach(string filter in new[] {"--vpp-resize","--vpp-deblock","--vpp-cas","--vpp-libplacebo-deband","--vpp-ngx-truehdr"})
            Require(Option(still, filter) == Option(stacked, filter), "Live preview filter parity: " + filter);
        // Both new algorithms use a single native NUT producer before the original filters.
        var deblockProducer = core.GetMethod("DeblockDecodeArguments", Flags);
        foreach (string algorithm in new[] { "Grid", "Neural" })
        {
            Set(options, "DeblockMode", algorithm); Set(options, "DeblockStrength", 3);
            foreach (string format in new[] { "yuv420p", "yuv420p10le" })
            foreach (string range in new[] { "pc", "tv" })
            {
                Field(source, "PixelFormat", format); Field(source, "ColorRange", range);
                var consumer = (IList<string>)build.Invoke(null, invoke);
                var deblockDecode = (IList<string>)deblockProducer.Invoke(null, new object[]{ input, options, source });
                var nativeStill = (IList<string>)previewArgs.Invoke(null, new object[] { "deblocked.y4m", "enhanced.y4m", options, source });
                string restore = Option(consumer, "--vpp-colorspace");
                Require(restore.Contains("range=" + (range=="pc" ? "full:full" : "limited:limited")) &&
                    restore == Option(nativeStill, "--vpp-colorspace") &&
                    consumer.IndexOf("--vpp-colorspace") < consumer.IndexOf("--vpp-resize"), "Native preview/encode input VUI restoration");
                Require(Option(consumer,"-i")=="-" && consumer.Contains("--avsw") && !consumer.Contains("--vpp-deblock") &&
                    Option(deblockDecode,"--output-format")=="nut" && Option(deblockDecode,"--output-depth")==(format=="yuv420p"? "8":"10") &&
                    Option(deblockDecode,"--colorrange")==(range=="pc"?"full":"limited") &&
                    !deblockDecode.Contains("--vpp-resize") && !deblockDecode.Contains("--vpp-ngx-truehdr") &&
                    !deblockDecode.Contains("--chapter-copy") && !deblockDecode.Contains("--chapter") &&
                    !consumer.Contains("--chapter-copy"), "Native deblock transport, color and raw chapter contract");
            }
        }
        // Native Deblock is an SDR enhancement only, not an HDR-input feature.
        Set(options, "ConvertHdr", false);
        Field(source, "PixelFormat", "yuv420p10le");
        Field(source, "ColorSpace", "bt2020nc");
        Field(source, "ColorPrimaries", "bt2020");
        Field(source, "ColorRange", "tv");
        foreach (string transfer in new[] { "smpte2084", "arib-std-b67" })
        foreach (string algorithm in new[] { "Grid", "Neural" })
        {
            Field(source, "ColorTransfer", transfer);
            Set(options, "DeblockMode", algorithm);
            RequireRejected(build, invoke, "Native Deblock encode rejects HDR source");
            RequireRejected(deblockProducer, new object[] { input, options, source }, "Native Deblock producer rejects HDR source");
            RequireRejected(previewArgs, new object[] { "deblocked.y4m", "enhanced.y4m", options, source }, "Native Deblock preview rejects HDR source");
            Require(queueItem.Invoke(options, new object[] { source }) == null, "Enhancement queue skips HDR source");
        }
        Field(source, "ColorSpace", "bt709");
        Field(source, "ColorPrimaries", "bt709");
        Field(source, "ColorTransfer", "bt709");
        Set(options, "ConvertHdr", true);
        Console.WriteLine("PASS Grid/Neural SDR-only: HDR10/HLG rejected by encode, producer, preview and queue");
        var chapterText = core.GetMethod("DeblockChapterText", Flags);
        string chapterJson = "{\"chapters\":[{\"start_time\":\"0\",\"end_time\":\"8\",\"tags\":{\"title\":\"Intro\"}},{\"start_time\":\"8\",\"end_time\":\"20\",\"tags\":{\"title\":\"Scene 2\"}},{\"start_time\":\"20\",\"end_time\":\"30\"}]}";
        string chapters = (string)chapterText.Invoke(null, new object[] { chapterJson, 5.0, 10.0 });
        Require(chapters.Contains("CHAPTER01=00:00:00.000") && chapters.Contains("CHAPTER01NAME=Intro") &&
            chapters.Contains("CHAPTER02=00:00:03.000") && chapters.Contains("CHAPTER02NAME=Scene 2") && !chapters.Contains("CHAPTER03"),
            "Native deblock chapter remapping for clip");
        Require((string)chapterText.Invoke(null, new object[] { "{\"chapters\":[]}", 0.0, 0.0 }) == "", "No chapter file for chapterless source");
        Field(source,"PixelFormat","yuv420p"); Field(source,"ColorRange","tv");
        Set(options,"DeblockMode",null);
        Require(still.Contains("--y4m") && !still.Contains("--avsw") && !still.Contains("--max-cll") && Option(still,"--frames")=="1" && Option(still,"--output-depth")=="16" && Option(still,"--output-csp")=="yuv444", "Native Y4M input and 444p16 VSR preview output without unsupported 420 conversion");
        Require(Option(still,"--colorrange")=="limited" && Option(stacked,"--colorrange")=="auto",
            "Native Y4M HDR preview explicitly declares range, while AVSW/AVHW encoder retains auto");
        foreach (string range in new[] { "pc", "tv", "unknown" })
        {
            Field(source, "ColorRange", range);
            foreach (string mode in new[] { "Off", "Auto" })
            {
                Set(options, "EnhanceMode", mode);
                var hdrStill = (IList<string>)previewArgs.Invoke(null, new object[] { "same-frame.y4m", "enhanced.y4m", options, source });
                Require(Option(hdrStill,"--colorrange")==(range=="pc"?"full":"limited") &&
                    Option(hdrStill,"--output-depth")=="16" && Option(hdrStill,"--output-csp")=="yuv444" &&
                    Option(hdrStill,"--transfer")=="smpte2084", "HDR preview uses explicit Y4M range and native 444p16 with or without VSR");
            }
        }
        Field(source, "ColorRange", "tv");
        Set(options, "EnhanceMode", "Denoise");
        RequireRejected(build, invoke, "Denoise cannot upscale");
        Set(options, "TargetHeight", 0);
        var denoise = (IList<string>)build.Invoke(null, invoke);
        Require(Option(denoise,"--vpp-resize").Contains("vsr-quality=8"), "Native denoise + HDR");
        Set(options, "EnhanceMode", "Deblur");
        var deblur = (IList<string>)build.Invoke(null, invoke);
        Require(Option(deblur,"--vpp-resize").Contains("vsr-quality=12"), "Native deblur + HDR");
        Set(options, "EnhanceMode", "Q21");
        RequireRejected(build, invoke, "Streaming Medium requires resize");
        Set(options, "EnhanceMode", "Off"); Set(options, "TargetHeight", 2160); Set(options, "ConvertHdr", false);
        var lanczos = (IList<string>)build.Invoke(null, invoke);
        Require(Option(lanczos, "--vpp-resize") == "algo=lanczos3", "Non-AI explicit resize");
        var nonAiPreview = (IList<string>)previewArgs.Invoke(null, new object[] { "same-frame.y4m", "enhanced.y4m", options, source });
        Require(!nonAiPreview.Contains("--output-depth") && !nonAiPreview.Contains("--output-csp"), "Non-VSR preview keeps legacy raw output selection");
        Set(options, "AiInterpolation", true);
        Set(options, "PreviewStart", "00:00:02");
        Set(options, "PreviewSeconds", 10);
        var token = core.GetMethod("EnhancementToken", Flags);
        // AI independently combines with every spatial mode and optional HDR.
        foreach (bool hdrOn in new[] { false, true })
        foreach (string mode in new[] { "Off", "Auto", "Q4", "Q23", "Q21", "Q19", "Denoise", "Deblur" })
        foreach (bool extras in new[] { false, true })
        {
            int height = mode == "Denoise" || mode == "Deblur" || mode == "Off" && !extras ? 0 : 2160;
            Set(options, "TargetHeight", height);
            Set(options, "EnhanceMode", mode);
            Set(options, "ConvertHdr", hdrOn);
            Set(options, "Deband", extras);
            Set(options, "Deblock", extras);
            Set(options, "Cas", extras);
            var aiConsumer = (IList<string>)build.Invoke(null, invoke);
            var aiProducer = (IList<string>)producer.Invoke(null, new object[] { input, options, source });
            Require(Option(aiProducer,"--vpp-nvvfx-framegen").Contains("multiplier=2") && Option(aiProducer,"--output-format")=="nut" &&
                Option(aiProducer,"-i")==input && Option(aiProducer,"-o")=="-" && Option(aiProducer,"--seek")=="2" && Option(aiProducer,"--seekto")=="12" &&
                !aiProducer.Contains("--vpp-resize") && !aiProducer.Contains("--vpp-ngx-truehdr") &&
                !aiProducer.Contains("--chapter-copy") && !aiProducer.Contains("--chapter"), "VFG raw producer owns interpolation and trial range without chapters");
            Require(Option(aiConsumer,"-i")=="-" && aiConsumer.Contains("--avsw") && !aiConsumer.Contains("--vpp-nvvfx-framegen") &&
                !aiConsumer.Contains("--seek") && !aiConsumer.Contains("--seekto") && aiConsumer.Contains("--vpp-ngx-truehdr")==hdrOn &&
                aiConsumer.Contains("--vpp-libplacebo-deband")==extras && aiConsumer.Contains("--vpp-deblock")==extras &&
                aiConsumer.Contains("--vpp-cas")==extras && aiConsumer.Contains("--vpp-resize")==(mode!="Off"||height!=0) &&
                ((string)token.Invoke(null,new object[]{options,source})).Contains("_AI2X"), "Independent VFG consumer, output naming and enhancement choices");
        }
        Field(source, "FieldOrder", "tt");
        RequireRejected(build, invoke, "Do not double Bob and VFG on interlaced input");
        Field(source, "FieldOrder", "progressive");
        CheckBinaryPipeFailures(assembly);
        Console.WriteLine("PASS Video enhancement defaults, mode exclusivity, SDR/HDR tags, output size and preview filter parity");
        Console.WriteLine("PASS TrueHDR command, input/output state, codec, rate, bounds and effect isolation");
        return 0;
    }

    private static int ReadMatrixPixel(MethodInfo read, object source, string sourceMatrix, string headerMatrix)
    {
        Field(source, "ColorSpace", sourceMatrix);
        string header = "YUV4MPEG2 W2 H2 F24:1 Ip A1:1 C420mpeg2 XCOLORRANGE=LIMITED" +
            (headerMatrix.Length == 0 ? "" : " XCOLORMATRIX=" + headerMatrix) + "\nFRAME\n";
        byte[] raw = System.Text.Encoding.ASCII.GetBytes(header).Concat(new byte[] { 128, 128, 128, 128, 90, 190 }).ToArray();
        using (var stream = new MemoryStream(raw))
        using (var bmp = (IDisposable)read.Invoke(null, new object[] { stream, source, false, 1000, System.Threading.CancellationToken.None }))
        {
            object pixel = bmp.GetType().GetMethod("GetPixel").Invoke(bmp, new object[] { 0, 0 });
            return (int)pixel.GetType().GetMethod("ToArgb", Type.EmptyTypes).Invoke(pixel, null);
        }
    }

    private static void CheckBinaryPipeFailures(Assembly assembly)
    {
        string audit = Assembly.GetExecutingAssembly().Location;
        string directory = Path.Combine(Path.GetTempPath(), "FGS pipe audit " + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var originalEncoding = Console.InputEncoding;
        try
        {
            string deblock = Path.Combine(directory, "FgsDeblock.exe");
            string ordinary = Path.Combine(directory, "GenericPipeProducer.exe");
            File.Copy(audit, deblock);
            File.Copy(audit, ordinary);
            var bridgeType = assembly.GetType("FilmGrainStudioPreview.BridgeExecutionCore", true);
            var stageType = assembly.GetType("FilmGrainStudioPreview.BridgeExecutionStage", true);
            var requestType = assembly.GetType("FilmGrainStudioPreview.BridgeExecutionRequest", true);
            var run = bridgeType.GetMethod("RunPipedProcess", Flags);
            foreach (string graph in new[] { "Deblock", "Native pipe 3", "Native pipe 2" })
            {
                bool threeNodes = graph != "Native pipe 2";
                string producerRole = graph == "Deblock" ? "worker" : "producer";
                string prefix = graph == "Deblock" ? "Deblock" : "Native pipe";
                foreach (string role in threeNodes ? new[] { "decoder", producerRole, "encoder", "success" } : new[] { producerRole, "encoder", "success" })
                {
                    using (var bridge = (IDisposable)Activator.CreateInstance(bridgeType, true))
                    {
                        var stage = Activator.CreateInstance(stageType, true);
                        var request = Activator.CreateInstance(requestType, true);
                        Set(request, "ToolPath", audit); Set(request, "DirectProcess", true);
                        Set(request, "Environment", new Dictionary<string, string>());
                        Set(stage, "ToolPath", audit); Set(stage, "WorkingDirectory", directory);
                        Set(stage, "PipeProducerPath", graph == "Deblock" ? deblock : ordinary);
                        if (threeNodes)
                            Set(stage, "PipeInputArguments", role == "success" ? "--pipe-audit-source" : role == "decoder" ? "--pipe-audit-fail" : "--pipe-audit-block");
                        Set(stage, "PipeProducerArguments", role == "success" ? (threeNodes ? "--pipe-audit-worker" : "--pipe-audit-source") :
                            role == producerRole ? "--pipe-audit-fail" : "--pipe-audit-block");
                        Set(stage, "DirectArguments", role == "success" ? "--pipe-audit-sink" : role == "encoder" ? "--pipe-audit-fail" : "--pipe-audit-block");
                        string capture = Path.Combine(directory, "pipe-capture.bin");
                        if (File.Exists(capture)) File.Delete(capture);
                        if (role == "success") Console.InputEncoding = new System.Text.UTF8Encoding(true);
                        var timer = System.Diagnostics.Stopwatch.StartNew();
                        object[] invocation = { request, stage, null };
                        int exit = (int)run.Invoke(bridge, invocation);
                        if (role == "success")
                        {
                            string bytes = File.Exists(capture) ? BitConverter.ToString(File.ReadAllBytes(capture)) : "missing";
                            Require(exit == 0 && invocation[2] == null && bytes == "00-01-02-FF-80-0D-0A" && Console.InputEncoding.GetPreamble().Length == 0,
                                graph + " healthy binary stream: exit=" + exit + ", bytes=" + bytes + ", failure=" + invocation[2]);
                        }
                        else
                            Require(exit != 0 && invocation[2] is IOException &&
                                ((IOException)invocation[2]).Message.Contains(prefix + " " + role + " failed, exit code 17") &&
                                timer.Elapsed.TotalSeconds < 15, graph + " fail-fast for " + role + ": " + invocation[2]);
                    }
                }
                Console.WriteLine("PASS " + graph + " binary stream, BOM and fail-fast");
            }
        }
        finally { Console.InputEncoding = originalEncoding; Directory.Delete(directory, true); }
    }

    private static void RequireRejected(MethodInfo method, object[] args, string reason)
    {
        try { method.Invoke(null, args); }
        catch (TargetInvocationException error) { if (error.InnerException is InvalidDataException) return; throw; }
        throw new InvalidDataException(reason);
    }
}
