using System;

using System.Collections.Generic;

using System.Diagnostics;

using System.Globalization;

using System.IO;
using System.Text;

namespace FilmGrainStudioPreview

{

    internal static class NativeHevcCore

    {

        internal static bool TryPrepare(string appRoot, string input, MediaProbeInfo info, IDictionary<string,string> state, HardwareCapabilitySnapshot caps, out BridgePreparedExecution prepared, out string reason)

        {

            prepared = null;

            reason = "";

            if (state == null || info == null) { reason = "missing state/media probe"; return false; }
            if (RifeHevcCore.Selected(state)) return RifeFilteredCore.Required(info,state)
                ?RifeFilteredCore.TryPrepare(appRoot,input,info,state,caps,out prepared,out reason)
                :RifeHevcCore.TryPrepare(appRoot,input,info,state,caps,out prepared,out reason);

            if (!Eq(state, "FG_MODE", "HEVC") && !Eq(state,"FG_MODE","H264")) { reason = "codec is not HEVC"; return false; }
            IDictionary<string,string> normalized; string bypassNotice;
            if (!SharedInterpolationBypassCore.TryResolve(info,state,out normalized,out bypassNotice,out reason)) return false;
            if (normalized != null)
            {
                bool success = TryPrepare(appRoot,input,info,normalized,caps,out prepared,out reason);
                if (success) SharedInterpolationBypassCore.Attach(prepared,bypassNotice);
                return success;
            }

            if (caps == null || !caps.Ready || !(Eq(state,"FG_MODE","H264")?caps.H264Available:caps.HevcAvailable)) { reason = "HEVC hardware capability cache is unavailable"; return false; }

            if (!SharedGrainCore.IsEnabled(state)) return TryPrepareEngine(appRoot, input, info, state, caps, false, out prepared, out reason);
            if (SharedGrainCore.Engine(state) == "PROCEDURAL") return TryPrepareEngine(appRoot, input, info, state, caps, false, out prepared, out reason);

            if (SharedGrainCore.Engine(state) == "NATIVE") return TryPrepareEngine(appRoot, input, info, state, caps, true, out prepared, out reason);

            if (SharedGrainCore.Engine(state) == "FGSIM") return TryPrepareEngine(appRoot, input, info, state, caps, false, out prepared, out reason);

            reason = "unsupported HEVC grain engine";

            return false;

        }

        private static bool TryPrepareEngine(string appRoot, string input, MediaProbeInfo info, IDictionary<string,string> state, HardwareCapabilitySnapshot caps, bool plateMode, out BridgePreparedExecution prepared, out string reason)

        {

            prepared = null;

            reason = "";

            bool grainEnabled = SharedGrainCore.IsEnabled(state);
            if (!SharedGrainCore.ValidateHdr(info,state,out reason)) return false;
            bool h264 = Eq(state,"FG_MODE","H264");
            bool fgsimMode = SharedGrainCore.Engine(state) == "FGSIM";

            bool interpolate = Get(state, "FG_SVP_INTERPOLATE") == "1";

            bool fruc = interpolate && Eq(state, "FG_INTERPOLATION_ENGINE", "FRUC");

            bool svp = interpolate && !fruc;

            if (interpolate && !fruc && !NvencInterpolationCore.Enabled(state) && !Eq(state, "FG_INTERPOLATION_ENGINE", "SVP") && !string.IsNullOrEmpty(Get(state, "FG_INTERPOLATION_ENGINE")))

            { reason = "unsupported interpolation engine"; return false; }

            string speed = Get(state, "FG_SPEED").ToUpperInvariant();

            if (speed != "FAST" && speed != "STANDARD") { reason = "unsupported HEVC speed"; return false; }

            bool hdrToSdr = HdrColorProcessingCore.NvencToSdr(info,state);
            bool hdrPreserve = info.IsHdr && !hdrToSdr;
            FilmBorderEncodingCore.Plan filmBorder;
            // FGB-02 opt-in is confined to HEVC NVENC SVP/NVEncC; all other encoder routes keep their guard.
            if (!FilmBorderEncodingCore.TryCreate(appRoot,info,state,interpolate,hdrPreserve,out filmBorder,out reason,interpolate && svp && !h264 &&
                (!NvencInterpolationCore.Enabled(state) || Eq(state,"FG_INTERPOLATION_ENGINE","NVENC_AI")))) return false;
            if(h264&&hdrPreserve){reason="H.264 NVENC 本线输出 8bit；HDR 源请选 HDR→SDR，不能保留 HDR10。 / H.264 8-bit output requires HDR to SDR.";return false;}

            string tonemap = Get(state, "FG_TONEMAP_ALGO").ToLowerInvariant();

            tonemap = HdrToneSettings.Normalize(tonemap);

            string toneSettings = Get(state, "FG_TONEMAP_OPTIONS");
            string tonemapLabel = HdrToneSettings.DisplayName(tonemap);

            bool mkv = Eq(state, "FG_CONTAINER", "MKV");

            if (!mkv && !Eq(state, "FG_CONTAINER", "MP4")) { reason = "unsupported HEVC container"; return false; }

            bool autoFps = Eq(state, "FG_FPS_MODE", "AUTO");

            if (!autoFps && !Eq(state, "FG_FPS_MODE", "SOURCE") && !Eq(state, "FG_FPS_MODE", "KEEP")) { reason = "unsupported HEVC FPS mode"; return false; }

            if (fruc && info.IsInterlaced) { reason = "interlaced FRUC is not supported"; return false; }

            if (svp && hdrPreserve && !NvencInterpolationCore.Enabled(state) && Get(state,"FG_SVP_HDR10")!="1") { reason = "OpenSVPFlow HDR preservation requires the validated HDR10 high-depth path."; return false; }

            bool mpegTsSvp = svp && !hdrToSdr && IsMpegTsInput(input);
            // All TS SVP routes keep the original audio lead on the shared common clock.
            bool preserveSvpTransportTimeline = mpegTsSvp;

            string mpegTsVideoOffset = "";



            string aqSetting = Get(state, "FG_HEVC_SPATIAL_AQ");

            if (aqSetting != "0" && aqSetting != "4" && aqSetting != "8" && aqSetting != "10" && aqSetting != "12" && aqSetting != "15") { reason = "unsupported spatial AQ strength"; return false; }

            // Match Legacy Bridge and Native x264: Off applies no bob filter or interlaced-encoding flags.

            bool deinterlace = info.IsInterlaced && Eq(state, "FG_DEINTERLACE", "AUTO");

            // OFF follows Legacy: no field filter or bob; it does not enable interlaced encoding.
            if(info.IsInterlaced && !deinterlace && !Eq(state,"FG_DEINTERLACE","OFF")) { reason="unsupported deinterlace policy"; return false; }
            bool hdrOffSdr=hdrToSdr && info.IsInterlaced && !deinterlace;

            bool bwdifVulkan = deinterlace && Eq(state, "FG_DEINT_METHOD", "BWDIF_VULKAN");

            bool bwdifCuda = deinterlace && Eq(state, "FG_DEINT_METHOD", "BWDIF_CUDA");

            if (deinterlace && (!Eq(state, "FG_DEINT_METHOD", "W3FDIF") && !bwdifVulkan && !bwdifCuda))

            { reason = "unsupported HEVC deinterlace method"; return false; }

            // R01: Plate can run after Vulkan field bob in the same encode graph.
            // FGSIM and interpolated Plate keep their original intermediate-file protection.

            if (info.Width <= 0 || info.Height <= 0) { reason = "invalid dimensions"; return false; }

            long bitrate = 0;

            if (!NvencRateControlCore.IsCq(state) && (!long.TryParse(Get(state, "FG_BITRATE"), NumberStyles.Integer, CultureInfo.InvariantCulture, out bitrate) || bitrate <= 0)) { reason = "invalid bitrate"; return false; }

            string fps = info.AvgFrameRate;

            if (string.IsNullOrWhiteSpace(fps) || fps == "0/0") { reason = "invalid source FPS"; return false; }

            string fpsFilter = "", fpsSuffix = "";

            if (deinterlace)

            {

                if (!TryDoubleSourceFps(fps, out fps)) { reason = "invalid field-rate FPS"; return false; }

            }

            else if (interpolate)

            {

                InterpolationFrameRate targetRate; string rateError;

                if (!InterpolationFrameRateCore.TryParse(Get(state, "FG_INTERPOLATION_TARGET_FPS"), info.AvgFrameRate, out targetRate, out rateError))

                { reason = "invalid interpolation target FPS: " + rateError; return false; }

                fps = targetRate.Rational;

                fpsSuffix = (NvencInterpolationCore.Enabled(state) ? (Eq(state,"FG_INTERPOLATION_ENGINE","NVENC_AI")?"_NVAI":"_NVFRUC") : fruc ? "_FRUC" : EchoBackendCore.FilePrefix(state)) + targetRate.Label + (svp && !fruc && !NvencInterpolationCore.Enabled(state) ? SharedSvpCore.BackendFileSuffix(state) : "");

            }

            else if (autoFps && !TryResolveAutoFps(fps, out fps, out fpsFilter, out fpsSuffix)) { reason = "invalid automatic FPS"; return false; }
            if(RifeFilteredCore.Planning(state))fpsSuffix=Get(state,RifeFilteredCore.PlanKey);

            string deinterlaceFilter = deinterlace ? SharedHdrPreprocessCore.DeinterlaceFilter(Get(state,"FG_DEINT_METHOD"),info) : "";

            string fieldFilter=deinterlaceFilter;

            bool fieldWorkfile=deinterlace && hdrToSdr;

            bool inlineVulkanPlate=deinterlace && !hdrToSdr && bwdifVulkan && plateMode && !interpolate;
            bool separateDeint=deinterlace && !hdrToSdr && bwdifVulkan && (fgsimMode || (plateMode && interpolate));

            if(fieldWorkfile || separateDeint || hdrOffSdr)deinterlaceFilter="";
            else if(inlineVulkanPlate)deinterlaceFilter=SharedHdrPreprocessCore.InlineVulkanPlateSoftwareFilter(info,fps);
            if(svp && MvuBackendCore.Enabled(state))deinterlaceFilter=MvuBackendCore.InputSignal(info,state,hdrToSdr)+deinterlaceFilter;
            else if(svp && hdrPreserve && !NvencInterpolationCore.Enabled(state))deinterlaceFilter=SharedSvpCore.Hdr12InputSignal(state)+deinterlaceFilter;

            string deinterlaceSuffix = bwdifVulkan ? "_DI_BWV" : bwdifCuda ? "_DI_BWC" : deinterlace ? "_DI_W3F" : "";
            deinterlaceSuffix+=QtgmcCore.Suffix(state);

            double durationSeconds = 0.0;

            double.TryParse(info.Duration, NumberStyles.Float, CultureInfo.InvariantCulture, out durationSeconds);

            if (plateMode && durationSeconds <= 0.0) { reason = "invalid source duration for Grain Plate loop bound"; return false; }

            string duration = durationSeconds > 0.0 ? durationSeconds.ToString("0.######", CultureInfo.InvariantCulture) : "";

            string ffmpeg = Path.Combine(GetFfmpegDir(appRoot), "ffmpeg.exe");

            string ffprobe = Path.Combine(GetFfmpegDir(appRoot), "ffprobe.exe");

            NvencRateControlCore.RequireSupport(ffmpeg,state);
            if (!File.Exists(ffmpeg)) { reason = "ffmpeg.exe not found: " + ffmpeg; return false; }
            string zscaleHelp;
            if (filmBorder != null && filmBorder.HdrTransfer != "" &&
                (!SharedFrucCore.Run(ffmpeg, "-hide_banner -h filter=zscale", 5000, out zscaleHelp, out reason) ||
                 !zscaleHelp.Contains("Filter zscale")))
            { reason = "HDR film border requires FFmpeg with the zscale filter."; return false; }

            string vspipe = Path.Combine(appRoot, "_OpenSVPFlow", ".venv", "Scripts", "vspipe.exe");

            string vpy = Path.Combine(appRoot, "_OpenSVPFlow", "FilmGrain_OpenSVPFlow.vpy");

            string svpPlugins = Path.Combine(appRoot, "_OpenSVPFlow", "Plugins");

            string fgsimHook = "", fgsimTag = "";

            if (fgsimMode)

            {

                string fgsimPreset = Get(state, "FG_FGSIM_PRESET").ToUpperInvariant();

                if (!GrainControlCore.IsFgsimPreset(fgsimPreset)) { reason = "unsupported FGSIM preset"; return false; }

                fgsimTag = GrainControlCore.FgsimTag(fgsimPreset);

                fgsimHook = Path.Combine(appRoot, "Utils", "_FilmGrainSimplified", "Generated", "FilmGrainSimplified_" + fgsimPreset + ".hook");

            }

            CinematicFramePlan frame;

            if (!CinematicFrameCore.TryBuild(info, state, out frame, out reason)) return false;
            ResizePlan resize;
            if(!ResizeCore.TryBuild(info,state,frame,out resize,out reason,hdrPreserve))return false;
            if(!FilmBorderEncodingCore.ConfigureExpand(filmBorder,frame,resize,info,h264?"H264":"HEVC",out reason))return false;
            int processingWidth=resize.Enabled?resize.Width:info.Width, processingHeight=resize.Enabled?resize.Height:info.Height;

            bool highMotion = Get(state, "FG_HIGH_MOTION") == "1";

            if (!NvencRateControlCore.IsCq(state) && Eq(state, "FG_BITRATE_MODE", "AUTO"))

            {

                double rateFps = ParseFps(fps);

                bitrate = BitrateRecommendationCore.GetRecommendedBitrate(h264?2:1, FilmBorderEncodingCore.FinalWidth(filmBorder,frame.ActiveWidth), FilmBorderEncodingCore.FinalHeight(filmBorder,frame.ActiveHeight), rateFps, highMotion);

            }

            string colorFilter, colorSuffix;

            if (!TryBuildColorFilter(state, out colorFilter, out colorSuffix, out reason)) return false;
            if(hdrPreserve)colorFilter=HdrColorProcessingCore.Cc(state,info);
            string preprocessing;
            if(!PreprocessingCore.TryBuild(state,out preprocessing,out reason))return false;
            if(preprocessing.Length>0 && !PreprocessingCore.TryCheckTool(ffmpeg,out reason))return false;
            if(resize.Enabled && !ResizeCore.TryCheckTool(ffmpeg,resize,out reason))return false;
            colorFilter=preprocessing+resize.Prefix+colorFilter;
            if(preprocessing.Length>0)colorSuffix="_BIL"+colorSuffix;

            string lutNamingSuffix = BuildLutNamingSuffix(state);

            string preset = speed == "STANDARD" ? "p7" : "p5";

            string speedSuffix = speed == "STANDARD" ? "STD" : "FAST";


            string grainInput = "";

            bool grainScale = false;
            int plateWidth=0,plateHeight=0;
            bool plateDimensionsKnown=false;

            string grainTag = "";

            string grainOpacity = "";
            int plateStrengthPercent = 85;

            int procStrength = 55;

            string procMask = "0.55";

            if (plateMode)

            {

                string plate = Get(state, "FG_HEVC_GRAIN_PATH");

                if (string.IsNullOrWhiteSpace(plate) || !File.Exists(plate)) { reason = "selected Grain Plate is missing: " + plate; return false; }

                grainInput = plate;

                plateDimensionsKnown=SharedGrainCore.TryProbePlateDimensions(ffprobe,plate,out plateWidth,out plateHeight);
                grainScale=!plateDimensionsKnown||plateWidth!=processingWidth||plateHeight!=processingHeight;

                int strengthSel;

                if (!int.TryParse(Get(state, "FG_HEVC_STRENGTH_SEL"), NumberStyles.Integer, CultureInfo.InvariantCulture, out strengthSel)) strengthSel = 3;
                plateStrengthPercent = GrainControlCore.PlatePercent(state);

                grainOpacity = (GrainControlCore.PlatePercent(state)/100.0).ToString("0.00",CultureInfo.InvariantCulture);

                grainTag = ResolvePlateTag(plate, Get(state, "FG_HEVC_GRAIN_TAG"));

            }

            else

            {

                if (!int.TryParse(Get(state, "FG_PROC_STRENGTH"), NumberStyles.Integer, CultureInfo.InvariantCulture, out procStrength)) procStrength = 55;

                procStrength = Math.Max(10, Math.Min(100, procStrength));

                procMask = procStrength == 100 ? "1.00" : "0." + procStrength.ToString("00", CultureInfo.InvariantCulture);

            }

            string outDir = ResolveOutputDirectory(input, state);

            try { Directory.CreateDirectory(outDir); }

            catch (Exception ex) { reason = "cannot create output directory: " + ex.Message; return false; }

            string subSuffix = Get(state, "FG_SUBTITLE") == "1" ? "_SUB" : "";

            int pixelPercent = grainEnabled ? PixelGrainStrengthCore.Read(state) : 100;
            string grainFileName = !grainEnabled ? "" : plateMode ? "_FG_" + grainTag + "_STR" + plateStrengthPercent.ToString(CultureInfo.InvariantCulture) : fgsimMode ? "_FG_FGSIM_" + fgsimTag : "_FG_DG" + procStrength.ToString(CultureInfo.InvariantCulture);

            if (grainEnabled && pixelPercent != 100) grainFileName += "_GS" + pixelPercent.ToString(CultureInfo.InvariantCulture);
            string borderSuffix = filmBorder == null ? "" : filmBorder.FileSuffix;
                            if (plateMode && !File.Exists(Get(state,"FG_HEVC_GRAIN_PATH"))) { reason="selected Grain Plate is missing";return false; }
                if (fruc && !SharedFrucCore.TryPreflight(ffmpeg,Get(state,"FG_FRUC_PERF").ToLowerInvariant(),Get(state,"FG_FRUC_GRID").ToLowerInvariant(),out reason))return false;
                if(fruc && hdrPreserve && !SharedFrucCore.TryPreflight10(ffmpeg,Get(state,"FG_FRUC_PERF").ToLowerInvariant(),Get(state,"FG_FRUC_GRID").ToLowerInvariant(),out reason))return false;
                if (svp && !MvuBackendCore.Enabled(state) && !EchoBackendCore.Enabled(state) && !NvencInterpolationCore.Enabled(state) && (!File.Exists(vspipe)||!File.Exists(vpy)||!File.Exists(Path.Combine(svpPlugins,"svpflow1_vs.dll"))||!File.Exists(Path.Combine(svpPlugins,"svpflow2_vs.dll")))) { reason="OpenSVPFlow dependencies are missing";return false; }
                if (mpegTsSvp && !preserveSvpTransportTimeline && !TryGetMpegTsVideoOffset(ffprobe,input,out mpegTsVideoOffset,out reason))return false;
                if(fgsimMode) {
                    if(!TryPrepareFgsimHook(appRoot,ffmpeg,fgsimHook,Get(state,"FG_FGSIM_PRESET").ToUpperInvariant(),out reason))return false;
                }

            string lutCompatPath = "", lutCompatName = "", lutOpacity = "";

            if (!TryPrepareLut(ffmpeg, state, false, out lutCompatPath, out lutCompatName, out lutOpacity, out reason)) return false;
            if(hdrPreserve && !string.IsNullOrEmpty(lutCompatName)) {
                colorFilter+=HdrColorProcessingCore.Lut(info,EscapeFilterPath(lutCompatName),lutOpacity);
                lutCompatName=""; // Already applied in the shared HDR prefix; keep the LUT file for execution.
            }

            string subtitleAss = "";

            if (!NativeSubtitlePrepareCore.TryPrepare(ffmpeg, ffprobe, input, state, frame.ActiveWidth, frame.ActiveHeight, out subtitleAss, out reason))

            {

                TryDelete(lutCompatPath);

                return false;

            }

            string workingDirectory=string.IsNullOrEmpty(lutCompatPath)?Path.GetDirectoryName(input):Path.GetDirectoryName(lutCompatPath);
            string subtitleFilterPath;
            if(!NativeSubtitlePrepareCore.TryStageForFilter(subtitleAss,workingDirectory,out subtitleFilterPath,out reason))
            {TryDelete(lutCompatPath);TryDelete(subtitleAss);return false;}
            List<string> temporaryFiles = new List<string>();
            string gpuCubePath="", gpuGrainPath="";

            if (!string.IsNullOrEmpty(lutCompatPath)) temporaryFiles.Add(lutCompatPath);

            if (!string.IsNullOrEmpty(subtitleAss)) temporaryFiles.Add(subtitleAss);
            if(!string.IsNullOrEmpty(subtitleFilterPath)&&subtitleFilterPath!=subtitleAss)temporaryFiles.Add(subtitleFilterPath);

            try

            {

                string subtitleFilter=NativeSubtitlePrepareCore.BurnInFilter(subtitleFilterPath);
                bool expand=filmBorder!=null && filmBorder.ExpandGeometry!=null;
                // R11: only ordinary progressive, full-strength Plate border graphs.
                // HDR-to-SDR Expand also uses the immediate guard before the compositor; other merged/field and interpolation clocks remain scoped.
                // Qualify the completed bob/SVP picture before handing its clock to Expand.
                // R27: qualified R26 output-domain picture, then existing S4 Expand.
                bool r27AiPlateExpand=expand&&hdrToSdr&&svp&&plateMode&&!deinterlace&&!resize.Enabled&&
                    frame.Filter.Length==0&&colorFilter.Length==0&&fpsFilter.Length==0&&deinterlaceFilter.Length==0&&
                    !string.IsNullOrEmpty(lutCompatName)&&subtitleFilter.Length==0&&pixelPercent==100&&
                    G04cLutCore.HdrSdrAiPlateExpandTransportEligible(info,caps,state);
                bool temporalPlate=r27AiPlateExpand||(expand && plateMode && (interpolate||deinterlace) &&
                    FilmBorderEncodingCore.ExpandTemporalPlateEligible(info,state,interpolate,svp&&(!NvencInterpolationCore.Enabled(state)||Eq(state,"FG_INTERPOLATION_ENGINE","NVENC_AI")),hdrPreserve) &&
                    !resize.Enabled && frame.Filter.Length==0 && string.IsNullOrEmpty(colorFilter) &&
                    string.IsNullOrEmpty(lutCompatName) && string.IsNullOrEmpty(subtitleFilter) && pixelPercent==100 &&
                    caps.VulkanP010CudaHevcAvailable);
                bool hdrAiPlateOverlay=filmBorder!=null && !expand && plateMode && hdrPreserve && svp &&
                    Eq(state,"FG_INTERPOLATION_ENGINE","NVENC_AI") && Get(state,"FG_NVENC_VFG_HDR10")=="1" && pixelPercent==100;
                bool r11PlateClock=temporalPlate || hdrAiPlateOverlay || (filmBorder!=null && plateMode && !interpolate &&
                    !deinterlace && !info.IsInterlaced && (!hdrToSdr || (expand && filmBorder.SdrFromHdr)) && pixelPercent==100);
                if(expand)
                {
                    string root;if(!TryResolveTempRoot(input,state,out root,out reason))return false;
                    FilmBorderEncodingCore.StageExpandTexture(filmBorder,root,temporaryFiles);
                }

                // Experimental route is deliberately narrower than the UI's general border mode.
                // No match means the validated CPU graph is used unchanged.
                bool s4GpuRequested = Environment.GetEnvironmentVariable("FGS_S4_GPU_BORDER") != "0";
                bool fgb02 = interpolate && svp && !h264 && filmBorder != null &&
                    (!NvencInterpolationCore.Enabled(state) || Eq(state,"FG_INTERPOLATION_ENGINE","NVENC_AI"));
                bool sdrPcAiBorder=fgb02 && NvencInterpolationCore.SdrPcBorderEligible(info,state);
                // Only the measured PC SDR AI producer contract may enter this route.
                // Never relabel explicit BT.601, high-depth SDR or other PC producers.
                if (fgb02 && !info.IsHdr &&
                    ((!string.IsNullOrEmpty(info.ColorPrimaries) && info.ColorPrimaries != "bt709" && info.ColorPrimaries != "unknown" && info.ColorPrimaries != "unspecified") ||
                     (!string.IsNullOrEmpty(info.ColorTransfer) && info.ColorTransfer != "bt709" && info.ColorTransfer != "unknown" && info.ColorTransfer != "unspecified") ||
                     (!string.IsNullOrEmpty(info.ColorSpace) && info.ColorSpace != "bt709" && info.ColorSpace != "unknown" && info.ColorSpace != "unspecified") ||
                     (G04cLutCore.RangeCode(info) == "pc" && !sdrPcAiBorder)))
                { reason = "FGB-02 SDR GPU film border currently requires BT.709 TV or supported 8-bit PC NVEncC AI Overlay without grain."; return false; }
                bool s4Gpu4k30 = info.Width == 3840 && info.Height == 2160 &&
                    frame.ActiveWidth == 3840 && frame.ActiveHeight == 2160 &&
                    frame.ContentX == 0 && frame.ContentY == 276 && frame.ContentWidth == 3840 && frame.ContentHeight == 1608 &&
                    Math.Abs(ParseFps(fps) - 30.0) < 0.001;
                bool s4SdrPlate = plateMode && !interpolate && !info.IsHdr && !hdrToSdr &&
                    (string.IsNullOrEmpty(info.ColorPrimaries) || info.ColorPrimaries == "bt709" || info.ColorPrimaries == "unknown") &&
                    (string.IsNullOrEmpty(info.ColorTransfer) || info.ColorTransfer == "bt709" || info.ColorTransfer == "unknown") &&
                    (string.IsNullOrEmpty(info.ColorSpace) || info.ColorSpace == "bt709" || info.ColorSpace == "unknown") &&
                    (string.IsNullOrEmpty(info.ColorRange) || info.ColorRange == "tv" || info.ColorRange == "unknown");
                // Resize applies its crop before grain. With crop alone, the plate is
                // still blended at source size and the border compositor applies the crop.
                bool cropAfterGrain = frame.Filter.StartsWith(",crop=", StringComparison.Ordinal);
                bool s4PlateGeometry = s4SdrPlate &&
                    (resize.Enabled || (cropAfterGrain && ((frame.ContentX | frame.ContentY) & 1) == 0)) &&
                    FilmBorderEncodingCore.ValidDimensions(frame.ActiveWidth, frame.ActiveHeight);
                bool s4HdrGrade = hdrPreserve && (plateMode || (expand && !grainEnabled)) &&
                    (!interpolate || hdrAiPlateOverlay) && !string.IsNullOrEmpty(colorFilter);
                bool expandGeometryChanged=expand && (resize.Enabled || frame.Filter.Length!=0);
                bool expandPlainSdr=expand && !info.IsHdr && !grainEnabled;
                bool expandHdrSdr=expand && filmBorder.SdrFromHdr;
                // After tone mapping, reuse the accepted SDR processed-picture geometry and CPU LUT.
                bool expandTemporal=expand && (interpolate || info.IsInterlaced) &&
                    FilmBorderEncodingCore.ExpandTemporalEligible(info,state,interpolate,fgb02,hdrPreserve);
                // Extend only the processed-picture Expand route; existing Classic aperture mapping stays unchanged.
                bool s4TemporalExpandEffects=expandTemporal && !grainEnabled && !info.IsHdr &&
                    G04cLutCore.RangeCode(info)=="tv" && string.IsNullOrEmpty(preprocessing) &&
                    (string.IsNullOrEmpty(lutCompatName) || Eq(state,"FG_LUT_PROCESSING_MODE","CPU"));
                // R15c: only geometry completed before the Plate blend enters the new mixed route.
                bool r15cPlateGeometry=expand && r11PlateClock && resize.Enabled && frame.Filter.Length==0 && !h264 && caps.VulkanP010CudaHevcAvailable;
                bool s4HdrSdrPlateEffects=expandHdrSdr && plateMode && (!expandGeometryChanged || r15cPlateGeometry) &&
                    string.IsNullOrEmpty(preprocessing) && (string.IsNullOrEmpty(lutCompatName) || Eq(state,"FG_LUT_PROCESSING_MODE","CPU"));
                // R14: a prepared SDR picture can feed the existing normalized LUT and exact region compositor.
                // Keep the source clock; no extra fps conversion or software readback after the LUT.
                bool s4ExpandGpuLutRequested=r27AiPlateExpand||((expandPlainSdr || (expand && !info.IsHdr && plateMode) || (expandHdrSdr && (!grainEnabled||plateMode))) && !h264 && !interpolate && !info.IsInterlaced &&
                    !string.IsNullOrEmpty(lutCompatName) && G04cLutCore.WantsGpu(state));
                string s4ExpandCube="";
                // R15h: HDR-to-SDR LUT consumes the actual converted BT.709 picture.
                MediaProbeInfo expandLutMedia=expandHdrSdr?G05dDigitalGrainCore.SdrMedia(info):info;
                // R15m: keep the normalized LUT on Vulkan; download only after LUT for 10-bit libass,
                // then upload P010 again before the exact Expand region copy. No CPU LUT fallback or grain.
                bool s4ExpandGpuLutEligible=s4ExpandGpuLutRequested && caps!=null && caps.Ready && caps.HevcAvailable &&
                    caps.VulkanP010CudaHevcAvailable && (G04cLutCore.MediaEligible(expandLutMedia)||FilmBorderEncodingCore.ExpandSourceGpu601Eligible(info,state,interpolate)) &&
                    (!expandHdrSdr||G06cHdrCore.SourceEligible(info)) &&
                    string.IsNullOrEmpty(deinterlaceFilter) && string.IsNullOrEmpty(fpsFilter) &&
                    string.IsNullOrEmpty(preprocessing) && frame.Filter.Length==0 &&
                    colorFilter==resize.Prefix && G04cLutCore.TryCanonicalCube(Get(state,"FG_LUT_PATH"),NormalizeLutStrength(Get(state,"FG_LUT_STRENGTH")),out s4ExpandCube);
                // R15n: native SDR subtitles consume the same prepared BT.709 TV picture.
                // Keep original HDR/PC/601 boundaries, and only use pre-grain geometry here.
                bool s4SdrSubtitlePicture=expand && !h264 && !info.IsHdr && !interpolate && !info.IsInterlaced &&
                    (FilmBorderEncodingCore.SdrSubtitleSignal(info)||FilmBorderEncodingCore.ExpandSourceGpu601Eligible(info,state,interpolate)) &&
                    string.IsNullOrEmpty(preprocessing) && string.IsNullOrEmpty(deinterlaceFilter) &&
                    string.IsNullOrEmpty(fpsFilter) && frame.Filter.Length==0 && colorFilter==resize.Prefix &&
                    !string.IsNullOrEmpty(subtitleFilter);
                bool s4PlateSubtitle=s4SdrSubtitlePicture && plateMode && r11PlateClock &&
                    (string.IsNullOrEmpty(lutCompatName)||s4ExpandGpuLutEligible);
                bool s4ExpandGpuLut=s4ExpandGpuLutEligible && string.IsNullOrEmpty(subtitleFilter);
                bool s4ExpandGpuLutSubtitle=s4ExpandGpuLutEligible && !string.IsNullOrEmpty(subtitleFilter) &&
                    ((expandHdrSdr||s4SdrSubtitlePicture)&&!grainEnabled||s4PlateSubtitle);
                // R15e: burn existing libass subtitles on the completed picture before region copy.
                // No GPU LUT readback, no Plate reordering, no extra time-base conversion.
                bool s4ExpandSubtitle=expand && !h264 && !grainEnabled && !interpolate && !info.IsInterlaced &&
                    !filmBorder.ExpandSdr601 && !filmBorder.HdrFullRange && !filmBorder.ExpandFullRange &&
                    string.IsNullOrEmpty(preprocessing) && !string.IsNullOrEmpty(subtitleFilter) &&
                    (string.IsNullOrEmpty(lutCompatName) || Eq(state,"FG_LUT_PROCESSING_MODE","CPU"));
                // PC CPU LUT + Plate: explicit source range conversion, independent artwork clock.
                bool s4SourceCpuPlate=expand && plateMode && r11PlateClock && frame.Filter.Length==0 &&
                    string.IsNullOrEmpty(preprocessing) && string.IsNullOrEmpty(subtitleFilter) && colorFilter==resize.Prefix &&
                    !string.IsNullOrEmpty(lutCompatName) && FilmBorderEncodingCore.ExpandSourceCpuPlateEligible(info,state,interpolate);
                bool s4SourceCpuLut=expand && !string.IsNullOrEmpty(lutCompatName) && FilmBorderEncodingCore.ExpandSourceCpuLutEligible(info,state,interpolate);
                bool s4SdrExpandEffects=s4PlateSubtitle || s4SourceCpuPlate || s4SourceCpuLut || s4ExpandSubtitle || s4ExpandGpuLut || s4ExpandGpuLutSubtitle || s4TemporalExpandEffects || s4HdrSdrPlateEffects || (expandHdrSdr && !grainEnabled &&
                    string.IsNullOrEmpty(preprocessing) && (string.IsNullOrEmpty(lutCompatName) || Eq(state,"FG_LUT_PROCESSING_MODE","CPU")));
                // R15: reuse the completed 10-bit HDR Digital Grain picture or the calibrated SDR shader.
                // The region compositor consumes the processed picture, never the unprocessed source.
                bool s4DigitalCandidate=expand && !h264 && grainEnabled && !plateMode && !fgsimMode && !interpolate &&
                    !info.IsInterlaced && pixelPercent==100 && caps.VulkanP010CudaHevcAvailable &&
                    string.IsNullOrEmpty(preprocessing) && (string.IsNullOrEmpty(subtitleFilter)||s4SdrSubtitlePicture);
                // R15f: HDR color/LUT is already in the code-domain prefix before
                // 10-bit grain. SDR reuses the existing CPU LUT -> 8-bit shader boundary.
                bool s4HdrDigitalExpand=s4DigitalCandidate && hdrPreserve && string.IsNullOrEmpty(lutCompatName) && (info.ColorRange=="tv"||info.ColorRange=="pc");
                // R15g: reuse G05d's existing normalized-LUT / 8-bit quantization boundary.
                bool s4DigitalGpuRequested=s4DigitalCandidate && !hdrPreserve && !string.IsNullOrEmpty(lutCompatName) && G04cLutCore.WantsGpu(state);
                string s4DigitalCube;
                bool s4DigitalGpuLut=s4DigitalGpuRequested && G04cLutCore.TryCanonicalCube(Get(state,"FG_LUT_PATH"),NormalizeLutStrength(Get(state,"FG_LUT_STRENGTH")),out s4DigitalCube);
                bool s4SdrDigitalExpand=s4DigitalCandidate && !hdrPreserve && colorFilter==resize.Prefix &&
                    (string.IsNullOrEmpty(lutCompatName)||Eq(state,"FG_LUT_PROCESSING_MODE","CPU")||s4DigitalGpuLut) &&
                    G05dDigitalGrainCore.CanExpandPicture(info,caps,state,frame,resize,input);
                bool s4DigitalExpand=s4HdrDigitalExpand||s4SdrDigitalExpand;
                // R17: retain the existing Classic aperture and CPU color/LUT picture.
                bool r17ClassicPicture=filmBorder!=null && !expand && !grainEnabled && !h264 &&
                    !interpolate && !deinterlace && !info.IsInterlaced && !hdrToSdr &&
                    !info.IsHdr && FilmBorderEncodingCore.SdrSubtitleSignal(info) &&
                    !resize.Enabled && frame.Filter.Length==0 && string.IsNullOrEmpty(preprocessing) &&
                    string.IsNullOrEmpty(subtitleFilter) && caps.VulkanP010CudaHevcAvailable &&
                    (!string.IsNullOrEmpty(colorFilter)||!string.IsNullOrEmpty(lutCompatName)) &&
                    (string.IsNullOrEmpty(lutCompatName)||Eq(state,"FG_LUT_PROCESSING_MODE","CPU"));
                // SDR subtitle completion before the existing S4 compositor. Keep the
                // already-qualified Expand routes and their exact graphs unchanged.
                bool s4SubtitleBorder = filmBorder!=null && !string.IsNullOrEmpty(subtitleFilter) &&
                    !s4PlateSubtitle && !s4ExpandSubtitle && !s4ExpandGpuLutSubtitle && !s4ExpandGpuLutRequested &&
                    !info.IsHdr && !hdrToSdr && !info.IsInterlaced && !deinterlace && !interpolate &&
                    FilmBorderEncodingCore.SdrSubtitleSignal(info) && caps.VulkanP010CudaHevcAvailable &&
                    (!grainEnabled || s4SdrPlate) && string.IsNullOrEmpty(preprocessing) &&
                    (plateMode || string.IsNullOrEmpty(lutCompatName) || Eq(state,"FG_LUT_PROCESSING_MODE","CPU")) &&
                    FilmBorderEncodingCore.ValidDimensions(frame.ActiveWidth,frame.ActiveHeight);
                bool s4GpuBorder = s4GpuRequested && filmBorder != null &&
                     (!r27AiPlateExpand||s4ExpandGpuLut) &&
                    ((hdrPreserve || (fgb02 && (!info.IsHdr || filmBorder.SdrAiOverlay && caps.VulkanP010CudaHevcAvailable)) || s4SdrPlate) || expandPlainSdr || expandHdrSdr || s4SdrDigitalExpand || s4ExpandGpuLut || s4SourceCpuPlate || s4PlateSubtitle || r17ClassicPicture || temporalPlate || s4SubtitleBorder) &&
                    (!expandTemporal || !plateMode || temporalPlate) &&
                    ((!h264 || s4SdrPlate) || expandPlainSdr || s4SubtitleBorder) && (!interpolate || fgb02) &&
                    (!grainEnabled || plateMode || s4DigitalExpand) && durationSeconds > 0.0 && (!info.IsInterlaced || (expandTemporal && deinterlace)) &&
                    (expandGeometryChanged || s4PlateGeometry || s4SubtitleBorder || (!resize.Enabled && !cropAfterGrain &&
                        frame.ActiveWidth == info.Width && frame.ActiveHeight == info.Height)) &&
                    (expand && !grainEnabled || FilmBorderEncodingCore.ValidDimensions(info.Width, info.Height)) && ParseFps(fps) > 0 &&
                    (string.IsNullOrEmpty(preprocessing) || (s4SdrPlate && PreprocessingCore.IsOnlyBilateral(state,preprocessing))) &&
                    ((string.IsNullOrEmpty(colorFilter) || s4SdrPlate || s4HdrGrade || s4SdrExpandEffects || s4HdrDigitalExpand || r17ClassicPicture) || (expand && colorFilter==resize.Prefix) || s4SubtitleBorder) &&
                    ((string.IsNullOrEmpty(lutCompatName) || s4SdrPlate || s4SdrExpandEffects || s4SdrDigitalExpand || r17ClassicPicture) || s4SubtitleBorder) && ((string.IsNullOrEmpty(subtitleFilter)||s4ExpandSubtitle||s4ExpandGpuLutSubtitle||s4PlateSubtitle||(s4SdrDigitalExpand&&s4SdrSubtitlePicture)) || s4SubtitleBorder) &&
                    pixelPercent == 100;
                // Decode still delivers software frames to the existing Vulkan upload.
                bool r17S4SourceDecode=s4GpuBorder && expandPlainSdr && !h264 &&
                    !interpolate && !deinterlace && !info.IsInterlaced && !resize.Enabled &&
                    frame.Filter.Length==0 && string.IsNullOrEmpty(colorFilter) &&
                    string.IsNullOrEmpty(lutCompatName) && string.IsNullOrEmpty(subtitleFilter) &&
                    FilmBorderEncodingCore.SdrSubtitleSignal(info) && caps.VulkanP010CudaHevcAvailable;
                if(s4DigitalGpuRequested && !(s4GpuBorder && s4SdrDigitalExpand && s4DigitalGpuLut))
                {reason="GPU Normalized LUT + Digital Grain Expand requires a canonical LUT and the qualified G05d Vulkan/CUDA picture; no CPU LUT fallback.";return false;}
                if(s4ExpandGpuLutRequested && !(s4GpuBorder && (s4ExpandGpuLut||s4ExpandGpuLutSubtitle)))
                { reason="GPU Normalized LUT with SDR Expand requires the qualified HEVC picture, canonical LUT and Vulkan/CUDA capability; subtitles require a qualified completed SDR picture before Expand.";return false; }
                if(filmBorder!=null && filmBorder.HdrFullRange && !s4GpuBorder)
                {reason="PC HDR Overlay requires the existing S4 Vulkan/CUDA route; no CPU border fallback.";return false;}
                if(expand && filmBorder.ExpandFullRange && !hdrPreserve && grainEnabled && !s4GpuBorder)
                {reason="PC SDR grain Expand requires a qualified Vulkan/CUDA region path; no CPU fallback.";return false;}
                if(expand && filmBorder.ExpandSdr601 && !s4GpuBorder)
                { reason="BT.601 Expand Canvas requires S4 Vulkan/CUDA region copy.";return false; }
                if(expandTemporal && !s4GpuBorder)
                { reason="Temporal Expand Canvas requires the S4 Vulkan/CUDA processed-picture route; no CPU fallback.";return false; }
                if(expand && (hdrPreserve || expandGeometryChanged || expandHdrSdr || s4ExpandSubtitle || s4SourceCpuLut || s4PlateSubtitle || s4SubtitleBorder || (s4SdrSubtitlePicture&&s4DigitalCandidate)) && !s4GpuBorder)
                { reason="Expand Canvas with HDR or Crop/Resize on NVENC requires S4 Vulkan/CUDA, supported color and dimensions, supported subtitle and grain combinations, and full pixel-grain strength.";return false; }
                if(expand)filmBorder.ExpandGpu=s4GpuBorder;
                // Never silently use the CPU border when the explicitly requested combined GPU path is unavailable.
                if (fgb02 && !s4GpuBorder)
                { reason = "FGB-02 requires S4 Vulkan/CUDA GPU compositing: progressive HEVC, no resize/LUT/CC/subtitles/preprocess/FGSIM, and no grain or Grain Plate only."; return false; }
                // Internal producer state is derived from the selected production graph,
                // never accepted from a saved configuration or CLI environment.
                if(NvencInterpolationCore.Enabled(state))
                {
                    state=new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);
                    state[NvencInterpolationCore.SdrPcBorderKey]=sdrPcAiBorder?"1":"0";
                }
                int filmInputIndex = plateMode ? (svp ? 3 : 2) : (svp ? 2 : 1);
                string s4Signal = (fgb02 || s4SdrPlate || (s4GpuBorder && (s4HdrGrade || expand || filmBorder.HdrFullRange || r17ClassicPicture || s4SubtitleBorder))) ? "setparams=range=" + (filmBorder!=null&&filmBorder.HdrFullRange?"full":"limited") + ":color_primaries=" + (hdrPreserve ? "bt2020" : "bt709") +
                    ":color_trc=" + (hdrPreserve ? info.ColorTransfer : "bt709") +
                    ":colorspace=" + (hdrPreserve ? "bt2020nc" : "bt709") + "," : "";
                if(expand && filmBorder.ExpandSdrSignal.Length>0)
                {
                    s4Signal=filmBorder.ExpandSdrSignal+",";
                    colorFilter=s4Signal+colorFilter;
                }
                if (s4GpuBorder)
                {
                    if(!expand)
                    {
                        string raw = filmBorder.GpuRaw;
                        if (!File.Exists(raw) || new FileInfo(raw).Length != 1920L*1080*4)
                        { reason = "S4 GPU film border requires verified 1920x1080 RGBA texture: " + raw; return false; }
                        filmBorder.GpuRaw = raw;
                    }
                    filmBorder.GpuInputIndex = filmInputIndex;
                    filmBorder.GpuClockGated = !expand && (!grainEnabled || r11PlateClock);
                    filmBorder.GpuSourceClockTexture = r17ClassicPicture || hdrAiPlateOverlay || filmBorder.SdrAiOverlay || (s4SubtitleBorder && !expand);
                    // R17e candidate: only the previously unaccepted Bob+Plate dynamic route.
                    filmBorder.ExpandBobReclock = temporalPlate && deinterlace && !interpolate && filmBorder.Dynamic;
                    // R13e: dynamic artwork must not inherit the blend EOF status.
                    filmBorder.ExpandIndependentClock = r11PlateClock && filmBorder.Dynamic && (expandHdrSdr || temporalPlate || (expand && (s4ExpandGpuLut || s4PlateSubtitle || s4SubtitleBorder || s4SourceCpuPlate || (hdrPreserve && r15cPlateGeometry))));
                    filmBorder.GpuSdr = (fgb02 && !hdrPreserve) || s4SdrPlate || expandPlainSdr || expandHdrSdr || s4SdrDigitalExpand || s4ExpandGpuLut || s4ExpandGpuLutSubtitle || s4SourceCpuPlate || s4PlateSubtitle || r17ClassicPicture || s4SubtitleBorder || (temporalPlate && !hdrPreserve);
                    filmBorder.SdrAiFullRangeOutput=sdrPcAiBorder;
                    filmBorder.GpuH264 = (s4SdrPlate || expandPlainSdr || s4SubtitleBorder) && h264;
                    filmBorder.GpuUseLegacy4k = !r17ClassicPicture && !expand && hdrPreserve && s4Gpu4k30 && !interpolate && !filmBorder.User &&
                        FilmBorderFramingCore.Neutral(filmBorder.FocusX,filmBorder.FocusY,filmBorder.Zoom);
                    FilmBorderEncodingCore.ConfigureGpuGeometry(filmBorder, frame, s4PlateGeometry || (s4SubtitleBorder && (resize.Enabled || cropAfterGrain)), cropAfterGrain && !s4SubtitleBorder);
                }
                // Explicit S4 development override only; production shares the special setting.
                string s4Override = s4GpuBorder ? (Environment.GetEnvironmentVariable("FGS_S4_GPU_FFMPEG") ?? "").Trim().Trim('"') : "";
                if(RifeFilteredCore.Planning(state))s4Override=Get(state,"FG_RIFE_FFMPEG");

                // Ordinary BT.601 subtitles use the same completed-picture libass boundary as Expand.
                bool r16cOrdinarySubtitle=filmBorder==null&&FilmBorderEncodingCore.OrdinarySourceGpu601SubtitleEligible(info,caps,state,frame,resize)&&
                    !interpolate&&!deinterlace&&pixelPercent==100&&colorFilter.Length==0&&fpsFilter.Length==0&&deinterlaceFilter.Length==0&&
                    string.IsNullOrEmpty(preprocessing)&&subtitleFilter.Length!=0;
                bool g05dExpand=s4GpuBorder&&s4SdrDigitalExpand;
                string g05dReason=G05dDigitalGrainCore.RouteReasonForSource(info,caps,state,frame,resize,input,g05dExpand);
                bool g05dLut=!string.IsNullOrEmpty(lutCompatName);
                MediaProbeInfo g05dMedia=hdrToSdr?G05dDigitalGrainCore.SdrMedia(info):info;
                if(g05dReason==""&&(plateMode||fgsimMode||hdrPreserve||deinterlace||(interpolate&&!fruc)||(filmBorder!=null&&!g05dExpand)||(!string.IsNullOrEmpty(subtitleFilter)&&!(g05dExpand&&s4SdrSubtitlePicture)&&!r16cOrdinarySubtitle)||pixelPercent!=100||
                    (g05dLut&&(!G05dDigitalGrainCore.LutEligibleForState(g05dMedia,caps,state)||(colorFilter!=resize.Prefix&&!(g05dExpand&&colorFilter==s4Signal+resize.Prefix))))||
                    (!g05dLut&&ColorGrade.Parse(Get(state,ColorGrade.StateKey)).IsActive)))
                    g05dReason="existing combined graph retained";
                bool g05dDirect=g05dReason=="";
                if(g05dExpand&&!g05dDirect){reason="Digital Grain Expand: "+g05dReason;return false;}
                string g05dDefaults=g05dDirect?G05dDigitalGrainCore.DefaultSignal(g05dMedia):"";
                string gpuGrainName="";
                bool g04cGraphEligible=!h264&&!interpolate&&!hdrToSdr&&!hdrPreserve&&
                    !deinterlace&&!s4GpuBorder&&filmBorder==null&&!resize.Enabled&&pixelPercent==100&&
                    string.IsNullOrEmpty(deinterlaceFilter)&&string.IsNullOrEmpty(fpsFilter)&&string.IsNullOrEmpty(colorFilter)&&
                    string.IsNullOrEmpty(frame.Filter)&&string.IsNullOrEmpty(subtitleFilter);
                bool a08AutoLut=plateMode&&!h264&&!interpolate&&!hdrToSdr&&!hdrPreserve&&!deinterlace&&
                    !s4GpuBorder&&filmBorder==null&&!resize.Enabled&&pixelPercent==100&&
                    string.IsNullOrEmpty(deinterlaceFilter)&&string.IsNullOrEmpty(colorFilter)&&
                    string.IsNullOrEmpty(frame.Filter)&&string.IsNullOrEmpty(subtitleFilter)&&
                    G04cLutCore.AutoGpuPlateLutEligible(info,caps,state);
                bool a08ResizeLut=plateMode&&!h264&&!interpolate&&!hdrToSdr&&!hdrPreserve&&!deinterlace&&
                    !s4GpuBorder&&filmBorder==null&&resize.Enabled&&pixelPercent==100&&
                    string.IsNullOrEmpty(deinterlaceFilter)&&colorFilter==resize.Prefix&&
                    string.IsNullOrEmpty(frame.Filter)&&string.IsNullOrEmpty(subtitleFilter)&&
                    G04cLutCore.ResizePlateTransportEligible(info,caps,state,frame,resize,true);
                bool a08GradeLut=plateMode&&!h264&&!interpolate&&!hdrToSdr&&!hdrPreserve&&!deinterlace&&
                    !s4GpuBorder&&filmBorder==null&&pixelPercent==100&&
                    string.IsNullOrEmpty(deinterlaceFilter)&&colorFilter==resize.Prefix&&
                    (string.IsNullOrEmpty(fpsFilter)||autoFps)&&string.IsNullOrEmpty(frame.Filter)&&string.IsNullOrEmpty(subtitleFilter)&&
                    G04cLutCore.GradePlateLutEligible(info,caps,state,frame,resize,true);
                bool a08HdrGpuLut=plateMode&&hdrToSdr&&!h264&&!interpolate&&!hdrPreserve&&!deinterlace&&
                    !s4GpuBorder&&filmBorder==null&&pixelPercent==100&&!string.IsNullOrEmpty(lutCompatName)&&
                    string.IsNullOrEmpty(deinterlaceFilter)&&colorFilter==resize.Prefix&&
                    (string.IsNullOrEmpty(fpsFilter)||autoFps)&&string.IsNullOrEmpty(frame.Filter)&&string.IsNullOrEmpty(subtitleFilter)&&
                    G06cHdrCore.GpuLutPlateEligible(info,caps,state,frame,resize,true);
                // R25: reuse the standalone GPU LUT on the completed 8-bit SDR AI picture only.
                bool r25AiGpuLut=hdrToSdr&&svp&&!grainEnabled&&!deinterlace&&filmBorder==null&&!resize.Enabled&&
                    deinterlaceFilter.Length==0&&fpsFilter.Length==0&&colorFilter.Length==0&&frame.Filter.Length==0&&subtitleFilter.Length==0&&
                    G04cLutCore.HdrSdrAiTransportEligible(info,caps,state);
                bool r26AiPlateLut=hdrToSdr&&svp&&plateMode&&!deinterlace&&filmBorder==null&&!resize.Enabled&&
                    deinterlaceFilter.Length==0&&fpsFilter.Length==0&&colorFilter.Length==0&&frame.Filter.Length==0&&subtitleFilter.Length==0&&
                    G04cLutCore.HdrSdrAiPlateTransportEligible(info,caps,state);
                bool g04cEligible=r25AiGpuLut||r26AiPlateLut||(r16cOrdinarySubtitle&&(!grainEnabled||plateMode))||(s4GpuBorder&&(s4ExpandGpuLut||s4ExpandGpuLutSubtitle))||(g04cGraphEligible&&G04cLutCore.RouteEligible(info,caps,state))||a08AutoLut||a08ResizeLut||a08GradeLut||a08HdrGpuLut;
                // The original Resize prefix returns software frames. Keep it intact before GPU LUT.
                string a08LutPrefix=(a08ResizeLut||((a08GradeLut||a08HdrGpuLut)&&resize.Enabled))?(G04cLutCore.HasDefaults(info)?G04cLutCore.SignalFor(info)+",":"")+resize.Prefix:"";
                MediaProbeInfo lutMedia=(s4ExpandGpuLut||s4ExpandGpuLutSubtitle)?expandLutMedia:(a08HdrGpuLut||r25AiGpuLut||r26AiPlateLut)?G04cLutCore.HdrSdrLutMedia():info;
                bool g06cDirect=G06cHdrCore.RouteEligible(info,caps,state)&&hdrToSdr&&!h264&&!interpolate&&
                    !deinterlace&&!s4GpuBorder&&filmBorder==null&&!resize.Enabled&&pixelPercent==100&&
                    (!grainEnabled||plateMode&&plateDimensionsKnown&&((plateWidth|plateHeight)&1)==0)&&
                    string.IsNullOrEmpty(lutCompatName)&&string.IsNullOrEmpty(deinterlaceFilter)&&
                    string.IsNullOrEmpty(fpsFilter)&&string.IsNullOrEmpty(colorFilter)&&
                    string.IsNullOrEmpty(frame.Filter)&&string.IsNullOrEmpty(subtitleFilter);
                string g02cReason="other processing enabled or Plate dimensions not established";
                int g02cRoute=fruc&&plateMode&&grainEnabled&&!h264&&!deinterlace&&!s4GpuBorder&&filmBorder==null&&
                    pixelPercent==100&&plateDimensionsKnown&&
                    string.IsNullOrEmpty(deinterlaceFilter)&&string.IsNullOrEmpty(fpsFilter)&&(colorFilter==resize.Prefix||hdrPreserve)&&
                    string.IsNullOrEmpty(frame.Filter)&&string.IsNullOrEmpty(subtitleFilter)?
                    (hdrPreserve&&colorFilter!=resize.Prefix?G02cFrucPlateCore.HdrColorRouteWithReason(info,caps,state,plateWidth,plateHeight,frame,resize,true,out g02cReason):
                    !string.IsNullOrEmpty(lutCompatName)?G02cFrucPlateCore.LutRouteWithReason(info,caps,state,plateWidth,plateHeight,frame,resize,out g02cReason):
                    resize.Enabled?G02cFrucPlateCore.ResizeRouteWithReason(info,caps,state,plateWidth,plateHeight,frame,resize,out g02cReason):
                    G02cFrucPlateCore.RouteWithReason(info,caps,state,plateWidth,plateHeight,out g02cReason)):G02cFrucPlateCore.Standard;
                bool a09GpuLut=g02cRoute==G02cFrucPlateCore.LutTail&&G02cFrucPlateCore.GpuLutSignalEligible(info,state);
                if(a09GpuLut||g05dDirect&&g05dLut)g04cEligible=true;
                string gpuCubeName="",gpuCubeText=s4ExpandCube;
                bool g04cGpu=(s4GpuBorder&&(s4ExpandGpuLut||s4ExpandGpuLutSubtitle))||(g04cEligible&&G04cLutCore.WantsGpu(state)&&!string.IsNullOrEmpty(lutCompatName)&&
                    G04cLutCore.TryCanonicalCube(Get(state,"FG_LUT_PATH"),NormalizeLutStrength(Get(state,"FG_LUT_STRENGTH")),out gpuCubeText));
                bool g05dGpuLut=g05dDirect&&g05dLut&&g04cGpu;
                if(g05dExpand&&s4DigitalGpuRequested&&!g05dGpuLut){reason="Digital Grain Expand: GPU Normalized LUT staging failed.";return false;}
                if(g05dGpuLut){a08LutPrefix=resize.Prefix;lutMedia=g05dMedia;}
                if(a09GpuLut&&g04cGpu){
                    g02cRoute=G02cFrucPlateCore.GpuLutTail;
                    a08LutPrefix=resize.Prefix;
                    if(hdrToSdr)lutMedia=G04cLutCore.HdrSdrLutMedia();
                }
                bool g04cLutDirect=g04cGpu&&(r25AiGpuLut||G04cLutCore.StandaloneTransportEligible(info,caps,state)||r16cOrdinarySubtitle&&!grainEnabled);
                // PC LUT+Plate GPU route retains the existing blend and CUDA tail;
                // explicit CPU/noncanonical PC LUT retains its previously validated transport.
                bool a08PlateDirect=plateMode&&!h264&&!interpolate&&!hdrToSdr&&!hdrPreserve&&!deinterlace&&
                    !s4GpuBorder&&filmBorder==null&&pixelPercent==100&&
                    string.IsNullOrEmpty(lutCompatName)&&string.IsNullOrEmpty(deinterlaceFilter)&&
                    (string.IsNullOrEmpty(fpsFilter)||autoFps)&&string.IsNullOrEmpty(subtitleFilter)&&colorFilter==resize.Prefix&&
                    (G04cLutCore.ResizePlateTransportEligible(info,caps,state,frame,resize)||
                     (!resize.Enabled&&frame.Filter.Length==0&&G04cLutCore.AutoPlateTransportEligible(info,caps,state)));
                bool a08HdrTail=plateMode&&hdrToSdr&&!h264&&!interpolate&&!hdrPreserve&&!deinterlace&&
                    !s4GpuBorder&&filmBorder==null&&pixelPercent==100&&
                    string.IsNullOrEmpty(lutCompatName)&&string.IsNullOrEmpty(deinterlaceFilter)&&
                    (string.IsNullOrEmpty(fpsFilter)||autoFps)&&colorFilter==resize.Prefix&&
                    string.IsNullOrEmpty(frame.Filter)&&string.IsNullOrEmpty(subtitleFilter)&&
                    G06cHdrCore.ResizePlateTailEligible(info,caps,state,frame,resize);
                bool a08HdrColorTail=plateMode&&hdrToSdr&&!h264&&!interpolate&&!hdrPreserve&&!deinterlace&&
                    !s4GpuBorder&&filmBorder==null&&pixelPercent==100&&
                    (!string.IsNullOrEmpty(lutCompatName)||colorFilter!=resize.Prefix)&&string.IsNullOrEmpty(deinterlaceFilter)&&
                    (string.IsNullOrEmpty(fpsFilter)||autoFps)&&string.IsNullOrEmpty(frame.Filter)&&string.IsNullOrEmpty(subtitleFilter)&&
                    G06cHdrCore.ColorPlateTailEligible(info,caps,state,frame,resize);
                bool a14CpuToneTail=plateMode&&hdrToSdr&&!h264&&!interpolate&&!hdrPreserve&&!deinterlace&&
                    !s4GpuBorder&&filmBorder==null&&pixelPercent==100&&plateDimensionsKnown&&
                    string.IsNullOrEmpty(lutCompatName)&&string.IsNullOrEmpty(deinterlaceFilter)&&
                    (string.IsNullOrEmpty(fpsFilter)||autoFps)&&colorFilter==resize.Prefix&&
                    string.IsNullOrEmpty(frame.Filter)&&string.IsNullOrEmpty(subtitleFilter)&&
                    G06cHdrCore.CpuTonePlateTailEligible(info,caps,state,frame,resize,plateWidth,plateHeight);
                bool hdrPreservePlateCandidate=plateMode&&hdrPreserve&&!h264&&!interpolate&&!deinterlace&&
                    !s4GpuBorder&&filmBorder==null&&pixelPercent==100&&plateDimensionsKnown&&
                    string.IsNullOrEmpty(lutCompatName)&&string.IsNullOrEmpty(deinterlaceFilter)&&
                    string.IsNullOrEmpty(subtitleFilter)&&(string.IsNullOrEmpty(fpsFilter)||autoFps)&&
                    G06cHdrCore.PreservePlateTailEligible(info,caps,state,frame,resize,plateWidth,plateHeight);
                bool hdrPreservePlateDirect=false;
                bool g04cDirect=(r26AiPlateLut&&g04cGpu)||(r16cOrdinarySubtitle&&g04cGpu&&plateMode)||a14CpuToneTail||a08HdrColorTail||a08HdrTail||a08PlateDirect||((a08AutoLut||a08ResizeLut||a08GradeLut)&&g04cGpu)||(g04cGraphEligible&&plateMode&&
                    (string.IsNullOrEmpty(lutCompatName)?G04cLutCore.PlateTransportEligible(info,caps,state):
                     g04cEligible&&(G04cLutCore.MediaEligible(info)&&G04cLutCore.RangeCode(info)=="tv"||g04cGpu)));
                // Missing SDR tags use the same interpretation before CPU RGB conversion and GPU upload.
                // Leave known non-BT.709 and unrelated existing processing graphs unchanged.
                bool g04cDefaultColor=g04cGraphEligible&&G04cLutCore.MediaEligible(info)&&G04cLutCore.HasDefaults(info)&&!string.IsNullOrEmpty(lutCompatName);
                if(g04cDefaultColor&&!g04cGpu&&!g05dDirect)colorFilter=G04cLutCore.SignalFor(info)+","+colorFilter;
                if ((!h264||g05dGpuLut) && !string.IsNullOrEmpty(lutCompatPath) && !string.IsNullOrEmpty(lutNamingSuffix))
                    lutNamingSuffix += g04cGpu ? "_G" : "_C";

                string output = MediaOutputPath.FromFileName(outDir, Path.GetFileNameWithoutExtension(input) + (h264?"_H264_NVENC_":"_HEVC_") + speedSuffix + "_" + NvencRateControlCore.FileToken(state,bitrate) + fpsSuffix + deinterlaceSuffix + frame.FileSuffix + grainFileName + colorSuffix + lutNamingSuffix + (hdrToSdr ? "_SDR_" + tonemapLabel : "") + subSuffix + borderSuffix + HardwareDecodeCore.FileSuffix(state) + (mkv ? ".mkv" : ".mp4"));
                if (File.Exists(output)) { reason = "native output already exists: " + output; return false; }

                if(g04cGpu){
                    gpuCubeName="__FGS_G04C_"+Guid.NewGuid().ToString("N")+".cube";
                    gpuCubePath=Path.Combine(workingDirectory,gpuCubeName);
                    temporaryFiles.Add(gpuCubePath);
                    File.WriteAllText(gpuCubePath,gpuCubeText,Encoding.ASCII);
                }

                string filter;

                if (!grainEnabled)
                {
                    if (s4GpuBorder)
                        filter = FilmBorderEncodingCore.AppendGpuFilter(
                            s4SubtitleBorder ? FilmBorderEncodingCore.SdrSubtitleBorderPicture(deinterlaceFilter+fpsFilter+colorFilter,frame,s4Signal,EscapeFilterPath(lutCompatName),lutOpacity,subtitleFilter,expand) :
                            expand ? (s4ExpandGpuLutSubtitle ?
                                "[0:v:0]"+((expandHdrSdr||filmBorder.ExpandSdr601||G04cLutCore.HasDefaults(info)||G04cLutCore.RangeCode(info)=="pc")?G04cLutCore.SignalFor(lutMedia)+",":"")+resize.Prefix+
                                (filmBorder.ExpandSdr601?G04cLutCore.NormalizedFilter(gpuCubeName,lutMedia).Replace(",setpts=PTS-STARTPTS,hwupload",",hwupload"):G04cLutCore.NormalizedFilter(gpuCubeName,lutMedia))+",hwdownload,format=p010le,format=yuv420p10le"+subtitleFilter+",format=p010le,hwupload[fgsfilm_gpu_video]" :
                                s4ExpandGpuLut ?
                                "[0:v:0]"+((expandHdrSdr||filmBorder.ExpandSdr601||G04cLutCore.HasDefaults(info)||G04cLutCore.RangeCode(info)=="pc")?G04cLutCore.SignalFor(lutMedia)+",":"")+resize.Prefix+
                                G04cLutCore.NormalizedFilter(gpuCubeName,lutMedia).Replace(",setpts=PTS-STARTPTS,hwupload",",hwupload")+"[fgsfilm_gpu_video]" :
                                s4SourceCpuLut ?
                                FilmBorderEncodingCore.ExpandGpuPicture(deinterlaceFilter+fpsFilter+colorFilter+HdrColorProcessingCore.Lut(FilmBorderEncodingCore.ExpandSourceSignal(info),EscapeFilterPath(lutCompatName),lutOpacity),frame,s4Signal) :
                                s4SdrExpandEffects && !string.IsNullOrEmpty(lutCompatName) ?
                                FilmBorderEncodingCore.ExpandGpuLutPicture(deinterlaceFilter+fpsFilter+colorFilter,frame,s4Signal,EscapeFilterPath(lutCompatName),lutOpacity,subtitleFilter) :
                                FilmBorderEncodingCore.ExpandGpuPicture(deinterlaceFilter+fpsFilter+colorFilter,frame,s4Signal,subtitleFilter)) :
                            r17ClassicPicture ?
                                SharedGrainCore.BuildWithoutGrain(deinterlaceFilter+fpsFilter+colorFilter,
                                    EscapeFilterPath(lutCompatName),lutOpacity,","+s4Signal+"setpts=PTS-STARTPTS,split[fgsfilm_gpu_src][fgsfilm_clock_src];[fgsfilm_gpu_src]hwupload").Replace("[vout]","[fgsfilm_gpu_video]") :
                            "[0:v:0]" + deinterlaceFilter + fpsFilter + (s4Gpu4k30 ? "fps=30," : "fps=" + fps + ",") +
                            (filmBorder.HdrFullRange ? "scale=in_range=full:out_range=full," : filmBorder.SdrAiFullRangeOutput ? "scale=in_range=limited:out_range=limited," : "") +
                            "format=p010le," + s4Signal + "setpts=PTS-STARTPTS,split[fgsfilm_gpu_src][fgsfilm_clock_src];" +
                            "[fgsfilm_gpu_src]hwupload[fgsfilm_gpu_video]", filmBorder);
                    else if(g04cGpu&&r25AiGpuLut)
                        // NUT can omit VUI; establish the actual limited SDR signal before P010 conversion.
                        filter="[0:v:0]"+G04cLutCore.Signal+","+G04cLutCore.NormalizedFilter(gpuCubeName,lutMedia)+G04cLutCore.Direct+"[vout]";
                    else if(g04cGpu)
                        filter="[0:v:0]"+G04cLutCore.NormalizedFilter(gpuCubeName,info)+(r16cOrdinarySubtitle?G04cLutCore.Download+subtitleFilter+",hwupload"+G04cLutCore.Direct:g04cLutDirect?G04cLutCore.Direct:G04cLutCore.Download)+"[vout]";
                    else if (filmBorder == null && hdrToSdr && svp && Eq(state,"FG_INTERPOLATION_ENGINE","NVENC_AI") &&
                        !string.IsNullOrEmpty(lutCompatName) && !G04cLutCore.WantsGpu(state))
                        // NUT can omit color metadata. Use the known SDR workfile signal for both LUT conversions.
                        filter = "[0:v:0]" + deinterlaceFilter + fpsFilter + colorFilter +
                            HdrColorProcessingCore.Lut(G04cLutCore.HdrSdrLutMedia(),EscapeFilterPath(lutCompatName),lutOpacity) +
                            "format=p010le" + frame.Filter + subtitleFilter + "[vout]";
                    else
                        filter = SharedGrainCore.BuildWithoutGrain(deinterlaceFilter + fpsFilter + colorFilter,
                            EscapeFilterPath(lutCompatName), lutOpacity,
                            frame.Filter + subtitleFilter + (hdrPreserve ? BuildHdrFrameFilter(info) : "") + ",format=" + "p010le");
                }
                else if (plateMode)

                {

                    string grain = "[" + (fgb02 ? "2" : "1") + ":v:0]fps=" + fps + ",format=p010le,setpts=PTS-STARTPTS,hwupload" + (grainScale ? ",scale_vulkan=w=" + processingWidth.ToString(CultureInfo.InvariantCulture) + ":h=" + processingHeight.ToString(CultureInfo.InvariantCulture) + ":scaler=bilinear" : "") + "[grainvk]";

                    string baseFilter;

                    if(g04cGpu&&r26AiPlateLut)
                        baseFilter="[0:v:0]"+G04cLutCore.Signal+","+G04cLutCore.NormalizedFilter(gpuCubeName,lutMedia)+"[basevk]";
                    else if(g04cGpu)
                        baseFilter="[0:v:0]"+fpsFilter+(s4GpuBorder&&(s4ExpandGpuLut||s4ExpandGpuLutSubtitle)?((expandHdrSdr||filmBorder.ExpandSdr601||G04cLutCore.HasDefaults(info)||G04cLutCore.RangeCode(info)=="pc")?G04cLutCore.SignalFor(lutMedia)+",":"")+resize.Prefix:a08LutPrefix)+G04cLutCore.NormalizedFilter(gpuCubeName,lutMedia)+"[basevk]";
                    else if (!string.IsNullOrEmpty(lutCompatName))

                        baseFilter = s4GpuBorder && s4SourceCpuPlate
                            ? "[0:v:0]"+deinterlaceFilter+fpsFilter+colorFilter+HdrColorProcessingCore.Lut(FilmBorderEncodingCore.ExpandSourceSignal(info),EscapeFilterPath(lutCompatName),lutOpacity)+"format=p010le,"+s4Signal+"setpts=PTS-STARTPTS,hwupload[basevk]"
                            : s4GpuBorder && s4SdrPlate
                            ? BuildSdrPlateLutGpuBaseFilter(deinterlaceFilter, fpsFilter, colorFilter, lutCompatName, lutOpacity, fps, s4Signal)
                            : "[0:v:0]" + deinterlaceFilter + fpsFilter + colorFilter + "format=gbrp16le,setpts=PTS-STARTPTS,split=2[lutorig][lutsrc];[lutsrc]lut3d=file='" + EscapeFilterPath(lutCompatName) + "':interp=tetrahedral[lutgraded];[lutgraded][lutorig]blend=all_mode=normal:all_opacity=" + lutOpacity + ",format=p010le," + (s4GpuBorder && s4HdrSdrPlateEffects ? s4Signal : "") + "hwupload[basevk]";

                    else if (inlineVulkanPlate && string.IsNullOrEmpty(colorFilter) && !temporalPlate)
                        baseFilter = "[0:v:0]" + SharedHdrPreprocessCore.InlineVulkanPlateFilter(info,fps) + "[basevk]";
                    else
                        baseFilter = "[0:v:0]" + deinterlaceFilter + fpsFilter + (s4GpuBorder && !expand ? (s4Gpu4k30 && !interpolate ? "fps=30," : "fps=" + fps + ",") : "") + colorFilter + "format=p010le," + s4Signal + "setpts=PTS-STARTPTS,hwupload[basevk]";

                    if (s4GpuBorder)
                    {
                        if(filmBorder.ExpandIndependentClock)
                            baseFilter=FilmBorderExpandCanvasCore.SplitIndependentClock(baseFilter,(s4ExpandGpuLut||s4ExpandGpuLutSubtitle)&&g04cGpu);
                        else if(r11PlateClock && filmBorder.GpuClockGated)
                            baseFilter=FilmBorderEncodingCore.SplitPlateClock(baseFilter);
                        string platePicture=baseFilter + ";" + grain + ";[basevk][grainvk]blend_vulkan=all_mode=overlay:all_opacity=" + grainOpacity +
                            (r11PlateClock ? SharedGrainCore.PlatePtsGuard : "");
                        filter = FilmBorderEncodingCore.AppendGpuFilter(s4SubtitleBorder
                            ? FilmBorderEncodingCore.BurnSdrBorderSubtitle(platePicture+"[fgsfilm_gpu_video]",frame.Filter,subtitleFilter)
                            : FilmBorderEncodingCore.BurnGpuPictureSubtitle(platePicture +
                            (expand && frame.Filter.Length!=0 ? ",hwdownload,format=p010le" + frame.Filter + ",hwupload" : "") +
                            "[fgsfilm_gpu_video]",s4PlateSubtitle?subtitleFilter:""),filmBorder);
                    }
                    else
                        filter = baseFilter + ";" + grain + ";[basevk][grainvk]blend_vulkan=all_mode=overlay:all_opacity=" + grainOpacity +
                            (r11PlateClock ? SharedGrainCore.PlatePtsGuard : "") + ",hwdownload,format=p010le" + frame.Filter + subtitleFilter + (hdrPreserve ? BuildHdrFrameFilter(info) : "") + ",format=p010le[vout]";

                }

                else if (fgsimMode)

                {

                    if (hdrPreserve)

                    {

                        // Keep the validated FGSIM shader unchanged. Run it on a 10-bit copy,

                        // then apply its luma delta to the original 10-bit Y plane only.

                        filter = "[0:v:0]" + deinterlaceFilter + fpsFilter + colorFilter + "format=yuv420p10le,setpts=PTS-STARTPTS,split=2[hdrbase][fgsrc];" +

                            "[hdrbase]extractplanes=planes=y+u+v[basey][baseu][basev];" +

                            "[fgsrc]split=2[fgbase10][fgshader10];" +

                            "[fgshader10]hwupload,libplacebo=format=yuv420p10le:custom_shader_path=" + EscapeFgsimShaderPath(fgsimHook) + ",hwdownload,format=yuv420p10le[fgout10];" +

                            "[fgbase10]extractplanes=planes=y[fgbasey];[fgout10]extractplanes=planes=y[fgouty];" +

                            "[fgbasey][fgouty]lut2=c0='512+x-y':d=10[fgdelta];" +

                            "[basey][fgdelta]lut2=c0='x+y-512':d=10[yout];" +

                            "[yout][baseu][basev]mergeplanes=map0s=0:map0p=0:map1s=1:map1p=0:map2s=2:map2p=0:format=yuv420p10le" +

                            frame.Filter + subtitleFilter + BuildHdrFrameFilter(info) + ",format=p010le[vout]";

                    }

                    else

                    {

                        string baseFilter;

                        if (!string.IsNullOrEmpty(lutCompatName))

                            baseFilter = "[0:v:0]" + deinterlaceFilter + fpsFilter + colorFilter + "format=gbrp16le,setpts=PTS-STARTPTS,split=2[lutorig][lutsrc];[lutsrc]lut3d=file='" + EscapeFilterPath(lutCompatName) + "':interp=tetrahedral[lutgraded];[lutgraded][lutorig]blend=all_mode=normal:all_opacity=" + lutOpacity + ",format=yuv420p[fgsimbase]";

                        else

                            baseFilter = "[0:v:0]" + deinterlaceFilter + fpsFilter + colorFilter + "format=yuv420p[fgsimbase]";

                        filter = baseFilter + ";[fgsimbase]hwupload,libplacebo=format=yuv420p:custom_shader_path=" + EscapeFgsimShaderPath(fgsimHook) + ",hwdownload,format=yuv420p" + frame.Filter + subtitleFilter + ",format=p010le[vout]";

                    }

                }

                else

                {

                    int pw = Even((processingWidth * 4 + 2) / 3);

                    int ph = Even((processingHeight * 4 + 2) / 3);

                    string baseFilter;

                    if (!string.IsNullOrEmpty(lutCompatName))

                        baseFilter = "[0:v:0]" + deinterlaceFilter + fpsFilter + colorFilter + "format=gbrp16le,setpts=PTS-STARTPTS,split=2[lutorig][lutsrc];[lutsrc]lut3d=file='" + EscapeFilterPath(lutCompatName) + "':interp=tetrahedral[lutgraded];[lutgraded][lutorig]blend=all_mode=normal:all_opacity=" + lutOpacity + ",format=yuv420p[procbase]";

                    else

                        baseFilter = "[0:v:0]" + deinterlaceFilter + fpsFilter + colorFilter + "format=yuv420p[procbase]";

                    filter = baseFilter + ";[procbase]split=4[seed][masksrc][base][blacksrc];[seed]scale=" + pw.ToString(CultureInfo.InvariantCulture) + ":" + ph.ToString(CultureInfo.InvariantCulture) + ",lutyuv=y=128:u=128:v=128,noise=c0s=100:c0f=t+u,deflate=threshold0=15,dilation=threshold0=10,eq=contrast=3,scale=" + processingWidth.ToString(CultureInfo.InvariantCulture) + ":" + processingHeight.ToString(CultureInfo.InvariantCulture) + "[n];[masksrc]lutyuv=y='" + procMask + "*(182-abs(75-val))':u=128:v=128[o];[n][o]blend=c0_mode=multiply,negate[a];[base][a]alphamerge[c];[blacksrc]drawbox=color=black:t=fill[black];[black][c]overlay=shortest=1" + frame.Filter + subtitleFilter + ",format=p010le[vout]";

                    if (hdrPreserve)

                    {

                        string range = HdrRange(info);

                        int black = range == "pc" ? 0 : 64;

                        string blackValue = black.ToString(CultureInfo.InvariantCulture);

                        string hdrBase = "[0:v:0]" + deinterlaceFilter + fpsFilter + colorFilter + "format=yuv420p10le[procbase]";

                        filter = hdrBase + ";[procbase]split=3[seedsrc][masksrc][base];[seedsrc]scale=" + pw.ToString(CultureInfo.InvariantCulture) + ":" + ph.ToString(CultureInfo.InvariantCulture) + ":flags=neighbor,format=yuv420p,lutyuv=y=128:u=128:v=128,noise=c0s=100:c0f=t+u,deflate=threshold0=15,dilation=threshold0=10,eq=contrast=3,scale=" + processingWidth.ToString(CultureInfo.InvariantCulture) + ":" + processingHeight.ToString(CultureInfo.InvariantCulture) + "[n8];[masksrc]scale=in_range=" + range + ":out_range=tv,format=yuv420p,lutyuv=y='" + procMask + "*(182-abs(75-val))':u=128:v=128[o8];[n8][o8]blend=c0_mode=multiply,negate,format=gray,format=gray10le[alpha10];[base]extractplanes=planes=y+u+v[yb][ub][vb];[yb][alpha10]lut2=c0='" + blackValue + "+(x-" + blackValue + ")*y/1023':d=10[yout];[yout][ub][vb]mergeplanes=map0s=0:map0p=0:map1s=1:map1p=0:map2s=2:map2p=0:format=yuv420p10le" + frame.Filter + subtitleFilter + BuildHdrFrameFilter(info) + ",format=p010le[vout]";

                    }

                }

                filter=LutStrengthCore.OptimizeGraph(filter);
                if(g05dDirect&&g05dLut&&!g05dGpuLut&&g05dDefaults.Length>0)
                    filter=filter.Replace("[0:v:0]","[0:v:0]"+g05dDefaults);
                string pixelFull = grainEnabled ? filter : null;
                string pixelClean = grainEnabled ? SharedGrainCore.BuildWithoutGrain(deinterlaceFilter + fpsFilter + colorFilter,
                    EscapeFilterPath(lutCompatName), lutOpacity, frame.Filter + subtitleFilter + (hdrPreserve ? BuildHdrFrameFilter(info) : "") + ",format=p010le") : null;
                if(g04cGpu&&grainEnabled)
                    pixelClean="[0:v:0]"+fpsFilter+a08LutPrefix+G04cLutCore.NormalizedFilter(gpuCubeName,info)+G04cLutCore.Download+"[vout]";
                else if (grainEnabled && (plateMode || (fgsimMode && hdrPreserve))) pixelClean=pixelClean.Replace("[0:v:0]","[0:v:0]setpts=PTS-STARTPTS,");
                pixelClean=LutStrengthCore.OptimizeGraph(pixelClean);
                if (grainEnabled) filter = PixelGrainStrengthCore.Wrap(filter,pixelClean,pixelPercent);
                if(s4GpuBorder&&s4HdrDigitalExpand)
                {
                    // R08/R09 high-depth luma and original chroma are already complete in P010.
                    // Keep the sampling graph intact; only the encoder graph receives the border.
                    const string tail=",format=p010le[vout]";
                    if(!filter.EndsWith(tail,StringComparison.Ordinal))throw new InvalidOperationException("HDR Digital Grain P010 boundary changed.");
                    filter=FilmBorderEncodingCore.AppendGpuFilter(filter.Substring(0,filter.Length-6)+",hwupload[fgsfilm_gpu_video]",filmBorder);
                }
                // The calibrated hook is staged in the existing working directory with a safe relative name.
                // The CPU graph remains intact if staging is not possible; actual GPU execution failures are not retried.
                if(g05dDirect)
                {
                    gpuGrainName="__FGS_G05D_"+Guid.NewGuid().ToString("N")+".hook";
                    gpuGrainPath=Path.Combine(workingDirectory,gpuGrainName);
                    try
                    {
                        File.WriteAllText(gpuGrainPath,G05dDigitalGrainCore.Shader(g05dMedia,processingWidth,processingHeight,procStrength),Encoding.ASCII);
                        temporaryFiles.Add(gpuGrainPath);
                        if(g05dGpuLut){
                            string normalized=G04cLutCore.NormalizedFilter(gpuCubeName,g05dMedia);
                            if(g05dExpand)normalized=normalized.Replace(",setpts=PTS-STARTPTS,hwupload",",hwupload");
                            string gpuPrefix=(g05dExpand||G04cLutCore.Standalone601MediaEligible(g05dMedia)?G04cLutCore.SignalFor(g05dMedia)+",":g05dDefaults)+fpsFilter+a08LutPrefix+normalized+G04cLutCore.Download+",";
                            pixelFull=G05dDigitalGrainCore.Graph(gpuPrefix,gpuGrainName,false);
                            filter=g05dExpand?FilmBorderEncodingCore.AppendGpuFilter(FilmBorderEncodingCore.BurnGpuPictureSubtitle(G05dDigitalGrainCore.ExpandPicture(gpuPrefix,gpuGrainName),s4SdrSubtitlePicture?subtitleFilter:""),filmBorder):r16cOrdinarySubtitle?FilmBorderEncodingCore.BurnGpuPictureSubtitle(G05dDigitalGrainCore.ExpandPicture(gpuPrefix,gpuGrainName),subtitleFilter).Replace("[fgsfilm_gpu_video]",G04cLutCore.Direct+"[vout]"):G05dDigitalGrainCore.EncoderGraph(gpuPrefix,gpuGrainName,h264);
                            // Strength preview compares the same quantized LUT output as the shader.
                            pixelClean="[0:v:0]"+gpuPrefix+"format=yuv420p,format=p010le[vout]";
                        }else if(g05dLut){
                            // Full-range SDR uses the verified explicit RGB matrix/range round-trip
                            // before the existing G05d 8-bit input boundary.
                            if(g05dExpand&&FilmBorderEncodingCore.ExpandPcCpuDigitalEligible(info,state,interpolate)){
                                string prefix=deinterlaceFilter+fpsFilter+colorFilter+HdrColorProcessingCore.Lut(FilmBorderEncodingCore.ExpandSourceSignal(info),EscapeFilterPath(lutCompatName),lutOpacity);
                                pixelFull=G05dDigitalGrainCore.Graph(prefix,gpuGrainName,false);
                                filter=FilmBorderEncodingCore.AppendGpuFilter(FilmBorderEncodingCore.BurnGpuPictureSubtitle(G05dDigitalGrainCore.ExpandPicture(prefix,gpuGrainName),s4SdrSubtitlePicture?subtitleFilter:""),filmBorder);
                                pixelClean="[0:v:0]"+prefix+"format=yuv420p,format=p010le[vout]";
                            }else{
                                // Keep the existing optimized CPU tetrahedral/opacity and 8-bit boundary.
                                pixelFull=G05dDigitalGrainCore.LutGraph(filter,gpuGrainName,false,false);
                                filter=g05dExpand?FilmBorderEncodingCore.AppendGpuFilter(FilmBorderEncodingCore.BurnGpuPictureSubtitle(G05dDigitalGrainCore.ExpandLutPicture(filter,gpuGrainName),s4SdrSubtitlePicture?subtitleFilter:""),filmBorder):G05dDigitalGrainCore.LutGraph(filter,gpuGrainName,true,h264);
                            }
                        }else{
                            pixelFull=G05dDigitalGrainCore.Graph(g05dDefaults+fpsFilter+colorFilter,gpuGrainName,false);
                            filter=g05dExpand ? FilmBorderEncodingCore.AppendGpuFilter(FilmBorderEncodingCore.BurnGpuPictureSubtitle(G05dDigitalGrainCore.ExpandPicture(g05dDefaults+fpsFilter+colorFilter,gpuGrainName),s4SdrSubtitlePicture?subtitleFilter:""),filmBorder) :
                                G05dDigitalGrainCore.EncoderGraph(g05dDefaults+fpsFilter+colorFilter,gpuGrainName,h264);
                        }
                        if(g05dExpand&&s4SdrSubtitlePicture||r16cOrdinarySubtitle&&g05dGpuLut){
                            pixelFull=FilmBorderEncodingCore.BurnCpuPictureSubtitle(pixelFull,subtitleFilter);
                            if(g05dGpuLut)pixelClean=FilmBorderEncodingCore.BurnCpuPictureSubtitle(pixelClean,subtitleFilter);
                        }
                        if(g05dDefaults.Length>0&&!g05dGpuLut)pixelClean=pixelClean.Replace("[0:v:0]","[0:v:0]"+g05dDefaults);
                    }
                    catch(IOException ex){if(g05dGpuLut||g05dExpand){reason="cannot stage GPU Digital Grain hook: "+ex.Message;return false;}TryDelete(gpuGrainPath);gpuGrainPath="";g05dDirect=false;g05dReason="cannot stage hook: "+ex.Message;}
                    catch(UnauthorizedAccessException ex){if(g05dGpuLut||g05dExpand){reason="cannot stage GPU Digital Grain hook: "+ex.Message;return false;}TryDelete(gpuGrainPath);gpuGrainPath="";g05dDirect=false;g05dReason="cannot stage hook: "+ex.Message;}
                }
                // The sampling graph remains CPU-frame output; only the encoder receives CUDA frames.
                if(g04cDirect)filter=r16cOrdinarySubtitle?filter.Substring(0,filter.Length-6)+",hwupload"+G04cLutCore.Direct+"[vout]":G04cLutCore.PlateDirectGraph(filter);
                if(hdrPreservePlateCandidate){
                    string directGraph;
                    if(G06cHdrCore.TryPreservePlateTail(filter,BuildHdrFrameFilter(info),out directGraph)){
                        filter=directGraph;hdrPreservePlateDirect=true;g04cDirect=true;
                    }
                }

                if (fruc )

                {

                    string perf = Get(state, "FG_FRUC_PERF").ToLowerInvariant();

                    if (perf != "slow" && perf != "medium" && perf != "fast") { reason = "unsupported FRUC perf setting"; return false; }

                    string grid = Get(state, "FG_FRUC_GRID").ToLowerInvariant();

                    if (grid != "auto" && grid != "1" && grid != "2" && grid != "4" && grid != "8") { reason = "unsupported FRUC grid setting"; return false; }

                    // SDR defaults must be established before FRUC's NV12 conversion.
                    string sourcePrefix="[0:v:0]"+(g05dDirect?g05dDefaults:"");
                    filter = filter.Replace(sourcePrefix, sourcePrefix + SharedFrucCore.InputFilter(fps,perf,grid,hdrPreserve));


                }

                if (svp && plateMode) filter = filter.Replace("[1:v:0]", "[2:v:0]");

                long max = bitrate * 3L;

                long buf = bitrate * 6L;



                List<string> requestInputs = new List<string>(); requestInputs.Add(input); if (plateMode) requestInputs.Add(grainInput);

                BridgeExecutionRequest request = new BridgeExecutionRequest();
                if(fruc && hdrPreserve) request.ExecutionNotice = SharedFrucCore.HdrNotice;

                request.PixelGrainHdr = hdrPreserve;
                request.PixelGrainFullFilter = pixelFull;
                request.PixelGrainCleanFilter = pixelClean;
                request.ToolPath = ffmpeg;

                request.WorkingDirectory = workingDirectory;

                request.InputFiles = requestInputs;

                request.Environment = new Dictionary<string,string>(state, StringComparer.OrdinalIgnoreCase);
                if(!NvencRateControlCore.IsCq(state))request.Environment["FG_BITRATE"]=bitrate.ToString(CultureInfo.InvariantCulture);
                request.Environment.Remove("FG_S4_GPU_BORDER_ACTIVE");
                request.Environment.Remove("FG_S4_HWD_SOURCE_READY");
                if (s4GpuBorder) request.Environment["FG_S4_GPU_BORDER_ACTIVE"] = "1";
                if (r17S4SourceDecode) request.Environment["FG_S4_HWD_SOURCE_READY"] = "1";
                if(expand) request.ExecutionNotice=FilmBorderEncodingCore.ExpandNotice(filmBorder)+
                    (G04cLutCore.HasDefaults(info)?Environment.NewLine+G04cLutCore.DefaultsDiagnostic(info):"");

                if (svp && !EchoBackendCore.Enabled(state) && File.Exists(Path.Combine(appRoot, "_OpenSVPFlow", "_UserConfig", "vapoursynth", "vapoursynth.toml")))

                    request.Environment["APPDATA"] = Path.Combine(appRoot, "_OpenSVPFlow", "_UserConfig");

                request.DirectProcess = true;

                request.OutputFiles = new List<string>();

                request.OutputFiles.Add(output);

                request.ProgressDurationSeconds = durationSeconds > 0.0 ? durationSeconds : 0.0;

                string staging = MediaOutputPath.Temporary(outDir, "__FGS_NVENC_", Path.GetExtension(output));
                request.PreviewFinalStagingPath = staging;
                request.PostRunCommit = delegate { File.Move(staging, output); };
                if (hdrPreserve) request.PostRunValidation = delegate { return VerifyHdrOutput(ffprobe, staging, info); };

                string encodeInput = input;

                bool mergedFields = SharedHdrPreprocessCore.CanMergeFieldEncode(fieldWorkfile,interpolate,grainEnabled,filmBorder!=null);
                bool mergedHdr = mergedFields || SharedHdrPreprocessCore.CanMergeEncode(hdrToSdr,interpolate,info.IsInterlaced);
                bool mergedFrucHdr=hdrToSdr&&fruc&&!info.IsInterlaced;
                // Candidate EchoFG must see the original presentation clock,
                // not a tone-mapped Matroska workfile rounded to a new timebase.
                bool streamEchoSdr = hdrToSdr && svp && EchoBackendCore.RequiresTimedSdrTransport(info,state);
                bool needsHdrWorkfile = hdrToSdr && !mergedHdr && !mergedFrucHdr && !streamEchoSdr;

                bool needsFieldWorkfile = separateDeint ;

                // Preserve the established merged HDR/SVP adapters and the S4 clock.
                // FRUC applies its guard after the verified runtime graph rewrite.
                if(plateMode&&filmBorder==null&&!mergedHdr&&
                    ((!interpolate&&!(needsHdrWorkfile&&!info.IsInterlaced))||NvencInterpolationCore.Enabled(state)))
                    filter=SharedGrainCore.ProtectPlatePts(filter);

                int totalStages = (needsHdrWorkfile || needsFieldWorkfile ? 1 : 0) + 1;

                List<BridgeExecutionStage> stages = new List<BridgeExecutionStage>();

                if (needsHdrWorkfile || needsFieldWorkfile)

                {

                    string tempRoot;

                    if (!TryResolveTempRoot(input, state, out tempRoot, out reason)) return false;

                    encodeInput = Path.Combine(tempRoot, (hdrToSdr ? "__FGS_HDR2SDR_" : "__FGS_FIELDS_") + Guid.NewGuid().ToString("N") + ".mkv");

                    temporaryFiles.Add(encodeInput);

                    stages.Add(MakeStage(ffmpeg, workingDirectory, hdrToSdr ? SharedHdrPreprocessCore.BuildTunedToSdr(input,encodeInput,info,tonemap,true,fieldWorkfile?fieldFilter:"",toneSettings) : SharedHdrPreprocessCore.BuildDeinterlaced(input,encodeInput,info,fieldFilter), durationSeconds, 1, totalStages, hdrToSdr ? "HDR to SDR / " + tonemapLabel : "Shared field deinterlace / separate Vulkan device"));
                    if(hdrToSdr)SharedHdrPreprocessCore.AttachTunedAutomatic(stages[stages.Count-1],tonemap,settings:toneSettings);

                }

                    if (filmBorder != null && !s4GpuBorder)
                        filter = FilmBorderEncodingCore.AppendFilter(filter,filmBorder,frame.ActiveWidth,frame.ActiveHeight,filmInputIndex,fps,info);
                    List<string> hevcArgs = BuildHevcArgs(encodeInput, grainInput, filter, staging, preset, highMotion, bitrate, max, buf, fps, duration, plateMode, mkv, caps, state, hdrPreserve ? info : null, fruc, info, filmBorder);
                    if(g04cDirect||g04cLutDirect){
                        int device=hevcArgs.IndexOf("-init_hw_device");
                        if(device<0||device+1>=hevcArgs.Count)throw new InvalidOperationException("G04c Vulkan device missing.");
                        hevcArgs[device+1]+=G04cLutCore.DirectDeviceFlags;
                    }
                    if(g05dDirect&&!g05dExpand){
                        int device=hevcArgs.IndexOf("-init_hw_device");
                        if(device<0||device+1>=hevcArgs.Count)throw new InvalidOperationException("G05d Vulkan device missing.");
                        hevcArgs[device+1]+=G04cLutCore.DirectDeviceFlags;
                    }
                    if(g04cGpu||g04cDefaultColor||(g05dDirect&&g05dLut&&(g05dDefaults.Length>0||G04cLutCore.RangeCode(g05dMedia)=="pc")))
                        hevcArgs.InsertRange(hevcArgs.Count-1,G04cLutCore.OutputColorArgs(g05dDirect&&g05dLut?g05dMedia:lutMedia));
                    // FGS special build: GPU border uses the host-copy workaround.
                    // Keep the existing graph/time-base guards until upstream equivalence is verified.
                    if (s4GpuBorder)
                    {
                        int device = hevcArgs.IndexOf("-init_hw_device");
                        if (device < 0 || device + 1 >= hevcArgs.Count)
                            throw new InvalidOperationException("S4 GPU Vulkan device argument is missing.");
                        hevcArgs[device + 1] += ",disable_host_image_copy=1";
                    }

                    if (svp) {
                        ConvertToPipeInput(hevcArgs, encodeInput, mpegTsSvp && !preserveSvpTransportTimeline ? mpegTsVideoOffset : null);
                        // FGB-02 clocks the interpolated frames before Vulkan upload; do not append software fps after CUDA.
                        if(!NvencInterpolationCore.Enabled(state) && !s4GpuBorder)SharedInterpolationEncodeCore.NormalizeRenderedCadence(hevcArgs,fps);
                        // Expand uses the actual processed-picture AVTB; keep the filter time base.
                        if(!expand)hevcArgs.InsertRange(hevcArgs.Count-1,new[]{"-enc_time_base:v",fps.Contains("/")?fps.Split('/')[1]+"/"+fps.Split('/')[0]:"1/"+fps});
                    }

                        string mainStageText = h264?"H.264 NVENC final encode":"HEVC final encode";

                        string specialReason=FgsConfig.SpecialGraphReason(hevcArgs,g06cDirect||g02cRoute!=G02cFrucPlateCore.Standard,s4GpuBorder);
                        string encodeTool=FgsConfig.SelectGraphFfmpeg(appRoot,state,ffmpeg,specialReason,s4Override);
                        if(specialReason.Length>0){
                            NvencRateControlCore.RequireSupport(encodeTool,state);
                            if(fruc&&!SharedFrucCore.TryPreflight(encodeTool,Get(state,"FG_FRUC_PERF").ToLowerInvariant(),Get(state,"FG_FRUC_GRID").ToLowerInvariant(),out reason))return false;
                            if(fruc&&hdrPreserve&&!SharedFrucCore.TryPreflight10(encodeTool,Get(state,"FG_FRUC_PERF").ToLowerInvariant(),Get(state,"FG_FRUC_GRID").ToLowerInvariant(),out reason))return false;
                        }
                        BridgeExecutionStage mainStage = MakeStage(encodeTool, workingDirectory, hevcArgs, durationSeconds, (needsHdrWorkfile || needsFieldWorkfile ? 2 : 1), totalStages, mainStageText);
                        mainStage.TelemetrySource=BridgeTelemetrySource.Muxed;
                        mainStage.SpecialFfmpegReason=specialReason;
                        mainStage.FrucPlateDirectRoute=g02cRoute;
                        if(g05dDirect)mainStage.StageText+=" / G05d Digital Grain GPU -> CUDA";
                        if (s4GpuBorder) mainStage.StageText += (fgb02 ? " / FGB-02 interpolation then " : " / ") + (expand?"S4 Expand Canvas Vulkan-overlay-CUDA":"S4 Vulkan-libplacebo-CUDA GPU film border") + (r17S4SourceDecode && HardwareDecodeCore.ProducerBackend(input,state).Length>0?" / source hardware decode -> software frames":" / software decode");

                        if (svp) SharedSvpCore.AttachProducer(mainStage, vspipe, vpy, svpPlugins, encodeInput, state, fps);
                        if(streamEchoSdr)EchoBackendCore.AttachTimedSdrTransport(mainStage,ffprobe,input,info,hevcArgs,tonemap,toneSettings);
                        else if (svp && hdrToSdr) SharedHdrPreprocessCore.AttachPipeTimeline(mainStage,ffprobe,encodeInput,info,hevcArgs,input);
                        else if (preserveSvpTransportTimeline || NvencInterpolationCore.Enabled(state) || (svp && (expandTemporal || SharedSvpCore.Selected(state) || MvuBackendCore.Enabled(state) || EchoBackendCore.RequiresExactTransportTimeline(state)))) SharedPipeTimelineCore.AttachTransportSource(mainStage,ffprobe,encodeInput,info,hevcArgs);

                        if((fieldWorkfile && !mergedFields) || separateDeint || hdrOffSdr)SharedHdrPreprocessCore.AttachFieldTimeline(mainStage,ffprobe,encodeInput,info,hdrToSdr,!hdrOffSdr);
                        if(inlineVulkanPlate) {
                            SharedHdrPreprocessCore.AttachInlineFieldTimeline(mainStage,ffprobe,input,fps);
                            mainStage.StageText += " / inline Vulkan BWDIF + Plate (no FFV1)";
                        }

                        if(mergedFrucHdr)
                            SharedHdrPreprocessCore.AttachMergedFruc(mainStage,input,info,tonemap,caps.GpuName,settings:toneSettings);
                        else if (mergedHdr)
                        {
                            mainStage.StageText = (h264?"H.264":"HEVC")+"：HDR 合并 / 调色 / LUT / 颗粒 / 编码";
                            if(mergedFields)SharedHdrPreprocessCore.AttachMergedEncode(mainStage,ffprobe,input,info,tonemap,caps.GpuName,fieldFilter:fieldFilter,settings:toneSettings);
                            else if(!grainEnabled && !resize.Enabled && !expandHdrSdr)SharedHdrPreprocessCore.AttachMergedHevc(mainStage,ffprobe,input,info,tonemap,caps.GpuName,settings:toneSettings,gpuDirect:g06cDirect);
                            else SharedHdrPreprocessCore.AttachMergedEncode(mainStage,ffprobe,input,info,tonemap,caps.GpuName,settings:toneSettings,gpuDirect:g06cDirect);
                        }
                        else if(needsHdrWorkfile && !interpolate && !info.IsInterlaced)
                            SharedHdrPreprocessCore.AttachSharedWorkfileEncode(mainStage,ffprobe,encodeInput,caps.GpuName);
                        // R27: the HDR pipe already owns original-audio/timestamp binding.
                        // Ordinary binding must never capture its pipe:0 video input.
                        else if(!r27AiPlateExpand && expand && (hdrPreserve && filmBorder.HdrFullRange || s4GpuBorder && (s4ExpandSubtitle || s4ExpandGpuLutSubtitle || s4PlateSubtitle || s4SubtitleBorder || s4DigitalExpand || (s4HdrGrade&&!grainEnabled) || (plateMode && (s4ExpandGpuLut || s4SourceCpuPlate || (hdrPreserve && r15cPlateGeometry))) || (!grainEnabled && !info.IsInterlaced && (s4SourceCpuLut || s4ExpandGpuLut&&(filmBorder.ExpandFullRange||filmBorder.ExpandSdr601) || filmBorder.ExpandSdr601&&expandGeometryChanged)))))
                            SharedOrdinaryTimelineCore.Attach(mainStage,ffprobe,input);

                        stages.Add(mainStage);

                    request.PixelGrainEncodeArguments = hevcArgs;

                request.DirectStages = stages;

                request.TemporaryFiles = temporaryFiles.Count == 0 ? null : temporaryFiles;

                if (fruc && request.DirectStages != null)
                    foreach (BridgeExecutionStage stage in request.DirectStages)
                        if (stage.FrucArguments != null) stage.FrucProbePath = ffprobe;
                if(info.IsHdr && info.IsInterlaced && !deinterlace)request.ExecutionNotice="[Native .NET] 反交错 OFF：沿用不反交错的逐帧处理，不启用 bob/光流或双倍场率；不保证隔行编码标记。 / Deinterlace OFF: frame processing without bob/interpolation; no interlaced-encoding flags are added.";
            if (fgsimMode) FgsimTextureCore.AttachVerifiedDevice(request, fgsimHook, hdrPreserve);
            HdrColorProcessingCore.Notice(request,info,state,hdrPreserve);
            if (filmBorder != null && filmBorder.SdrAiOverlay)
                request.ExecutionNotice=(request.ExecutionNotice??"")+" [HDR -> SDR] BT.709 TV 10-bit tone map -> NVEncC AI SDR 8-bit -> S4 Overlay -> HEVC NVENC Main10.";
            else if (filmBorder != null && filmBorder.SdrFromHdr)
                request.ExecutionNotice = (request.ExecutionNotice ?? "") +
                    (expand?" [RL-R13] HDR -> BT.709 TV SDR -> S4 Expand Canvas / Vulkan -> CUDA.":" [RL-R02d] HDR -> BT.709 TV SDR -> software Overlay border; HDR GPU border is not selected.");
            else if (temporalPlate && hdrPreserve && s4GpuBorder)
                request.ExecutionNotice=(request.ExecutionNotice??"")+" [HDR] "+(NvencInterpolationCore.Enabled(state)?"NVEncC AI":EchoBackendCore.ProducerLabel(state))+" -> Grain Plate -> GPU Expand Canvas -> HEVC NVENC / HDR preserved.";
            else if (filmBorder!=null && filmBorder.SdrAiFullRangeOutput)
                request.ExecutionNotice=(request.ExecutionNotice??"")+" [RL-R02i] PC SDR -> TV normalization before NVEncC AI -> S4 Full Range Overlay -> CUDA.";
            else if (filmBorder!=null && filmBorder.HdrFullRange)
                request.ExecutionNotice=(request.ExecutionNotice??"")+(expand?" [RL-R13] PC HDR Expand Canvas / Full Range / S4 Vulkan -> CUDA.":" [RL-R02g] PC HDR Overlay / Full Range / S4 Vulkan -> CUDA.");
            else if (s4GpuRequested && filmBorder != null && !s4GpuBorder && !expand)
                request.ExecutionNotice = (request.ExecutionNotice ?? "") +
                    " [S4 GPU border unavailable for this configuration: validated CPU border retained.]";
            if(s4GpuBorder && s4SubtitleBorder)
                request.ExecutionNotice=(request.ExecutionNotice??"")+Environment.NewLine+
                    (plateMode?"[S4 Subtitle] GPU Grain -> CPU Subtitle -> GPU Border -> NVENC.":"[S4 Subtitle] CPU Subtitle -> GPU Border -> NVENC.");
            if((!h264||g05dGpuLut)&&(g04cDirect||!string.IsNullOrEmpty(lutCompatName))){
                string route=hdrPreservePlateDirect&&!string.IsNullOrEmpty(Get(state,"FG_LUT_PATH"))?"HDR existing":string.IsNullOrEmpty(lutCompatName)?"off":g04cGpu?"GPU Normalized":"CPU tetrahedral";
                request.ExecutionNotice=(request.ExecutionNotice??"")+Environment.NewLine+"[G04c] LUT="+route+
                    (g05dGpuLut?"; LUT output -> 8-bit SDR grain boundary":s4GpuBorder&&s4ExpandGpuLut?"; LUT -> Vulkan region copy -> CUDA -> NVENC":g04cLutDirect?"; LUT transport=Vulkan -> CUDA -> NVENC":"; Plate transport="+(g04cDirect?"Vulkan -> CUDA":g02cRoute==G02cFrucPlateCore.LutTail||g02cRoute==G02cFrucPlateCore.GpuLutTail?"pending FRUC graph validation":"existing"))+
                    (!g04cGpu&&!string.IsNullOrEmpty(lutCompatName)&&G04cLutCore.WantsGpu(state)?"; GPU not eligible, original LUT route retained":"")+
                    (hdrPreservePlateDirect?"; R09 HDR Preserve/color/geometry unchanged; Plate CUDA tail":"")+
                    (a08PlateDirect?(autoFps?"; A08d AUTO cadence unchanged; Plate tail only":"; A08a Resize unchanged; Plate tail only"):"")+
                    (a08AutoLut&&g04cGpu?"; A08e AUTO before GPU Normalized LUT":"")+
                    (a08ResizeLut&&g04cGpu?"; A08f original Resize/Crop before GPU Normalized LUT":"")+
                    (a08GradeLut&&g04cGpu?"; A08g composed color grade GPU Normalized LUT":"")+
                    (a08HdrTail?"; A08h HDR -> SDR/Resize/Crop unchanged; Plate tail only":"")+
                    (a14CpuToneTail?"; A14a selected CPU tone map unchanged; Plate tail only":"")+
                    (a08HdrGpuLut&&g04cGpu?"; A08j HDR -> SDR BT.709 TV -> GPU Normalized LUT; Plate CUDA tail":"")+
                    (a08HdrColorTail&&!(a08HdrGpuLut&&g04cGpu)?"; A08i HDR -> SDR/color/LUT unchanged; Plate tail only":"")+
                    (a09GpuLut&&g04cGpu?"; A09d original FRUC/Resize then GPU Normalized LUT":"")+
                    (r25AiGpuLut&&g04cGpu?"; R25 HDR -> SDR -> 8-bit NVEncC AI NUT -> BT.709 TV GPU Normalized LUT":"")+
                    (r26AiPlateLut&&g04cGpu?"; R26 HDR -> SDR -> 8-bit NVEncC AI NUT -> BT.709 TV GPU Normalized LUT -> Grain Plate":"")+
                    (r27AiPlateExpand&&g04cGpu?"; R27 HDR -> SDR -> 8-bit NVEncC AI NUT -> BT.709 TV GPU Normalized LUT -> Grain Plate -> GPU Expand Canvas":"");
            }
            if(hdrPreservePlateCandidate&&!hdrPreservePlateDirect)
                request.ExecutionNotice=(request.ExecutionNotice??"")+Environment.NewLine+"[R09] HDR Preserve Plate boundary not recognized; existing transport retained.";
            if(g04cDefaultColor||g04cGpu&&G04cLutCore.HasDefaults(info))
                request.ExecutionNotice=(request.ExecutionNotice??"")+Environment.NewLine+G04cLutCore.DefaultsDiagnostic(info);
            if(fruc&&plateMode&&!h264)
                request.ExecutionNotice=(request.ExecutionNotice??"")+Environment.NewLine+G02cFrucPlateCore.SourceDiagnostic(info)+
                    (g02cRoute==G02cFrucPlateCore.Standard?Environment.NewLine+"[G02c eligibility] existing transport: "+g02cReason:"");
            if(grainEnabled&&!plateMode&&!fgsimMode)
                request.ExecutionNotice=(request.ExecutionNotice??"")+Environment.NewLine+"[G05d] Digital Grain="+
                    (g05dDirect?(hdrToSdr?"HDR -> SDR / ":"")+"GPU / P010 / Vulkan -> CUDA"+(h264?" -> NV12":"")+"; strength="+procStrength.ToString(CultureInfo.InvariantCulture)+(fruc?"; FRUC NV12 original cadence":"")+(g05dGpuLut?"; GPU Normalized LUT -> CPU 8-bit quantization -> GPU grain":g05dLut?"; existing CPU tetrahedral LUT before grain":""):"CPU / "+g05dReason);
            if(s4GpuBorder&&s4HdrDigitalExpand)
                request.ExecutionNotice+=Environment.NewLine+"[R15] HDR 10-bit Digital Grain luma -> P010 -> Vulkan exact region -> CUDA; source chroma retained.";
            if(g05dExpand)
                request.ExecutionNotice+=Environment.NewLine+"[R15] G05d shader -> Vulkan exact region -> CUDA; no intermediate readback.";
            if(g05dDirect&&g05dDefaults.Length>0)
                request.ExecutionNotice+=Environment.NewLine+G04cLutCore.DefaultsDiagnostic(info);
            prepared = new BridgePreparedExecution(request, false, ffmpeg, requestInputs);

                lutCompatPath = "";
                gpuCubePath=""; // ownership transferred to request.TemporaryFiles
                gpuGrainPath="";

                subtitleAss = "";
                subtitleFilterPath="";
                if(filmBorder!=null)filmBorder.ExpandTexture=null;

                return true;

            }

            finally

            {

                if (!string.IsNullOrEmpty(lutCompatPath)) TryDelete(lutCompatPath);
                if (!string.IsNullOrEmpty(gpuCubePath)) TryDelete(gpuCubePath);
                if (!string.IsNullOrEmpty(gpuGrainPath)) TryDelete(gpuGrainPath);

                if (!string.IsNullOrEmpty(subtitleAss)) TryDelete(subtitleAss);
                if(!string.IsNullOrEmpty(subtitleFilterPath))TryDelete(subtitleFilterPath);
                if(filmBorder!=null)TryDelete(filmBorder.ExpandTexture);

            }

        }

        // StudioBridge :DOUBLE_SOURCE_FPS: preserve the ffprobe denominator.

        private static bool TryDoubleSourceFps(string source, out string doubled)

        {

            doubled = "";

            string[] parts = source.Split('/');

            if (parts.Length < 1 || parts.Length > 2) return false;

            long numerator, denominator = 1;

            if (!long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out numerator) || numerator <= 0 || numerator > long.MaxValue / 2) return false;

            if (parts.Length == 2 && (!long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out denominator) || denominator <= 0)) return false;

            doubled = (numerator * 2).ToString(CultureInfo.InvariantCulture);

            if (denominator != 1) doubled += "/" + denominator.ToString(CultureInfo.InvariantCulture);

            return true;

        }

        private static double ParseFps(string value)

        {

            string[] parts = value.Split('/');

            double n, d = 1.0;

            if (parts.Length < 1 || parts.Length > 2 || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out n)) return 0.0;

            if (parts.Length == 2 && !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return 0.0;

            return d > 0.0 && n > 0.0 ? n / d : 0.0;

        }

        // Matches StudioBridge :AUTO_CINEMA_FPS, including its exact-rate cases and 0.25 tolerance.

        internal static bool TryResolveAutoFps(string source, out string target, out string filter, out string suffix)

        {

            target = source; filter = ""; suffix = "";

            double rate = ParseFps(source);

            if (rate <= 0.0 || double.IsNaN(rate) || double.IsInfinity(rate)) return false;

            bool same23976 = source == "24000/1001";

            bool same24 = source == "24/1" || source == "24";

            bool family23976 = same23976 || source == "30000/1001" || source == "48000/1001" || source == "60000/1001" || source == "120000/1001";

            bool family24 = same24 || source == "25/1" || source == "25" || source == "30/1" || source == "30" || source == "48/1" || source == "48" || source == "50/1" || source == "50" || source == "60/1" || source == "60" || source == "100/1" || source == "100" || source == "120/1" || source == "120";

            if (!family23976 && !family24)

            {

                double best = double.MaxValue;

                foreach (double known in new double[]{23.976023976,29.970029970,47.952047952,59.940059940,119.880119880})

                { double distance = Math.Abs(rate - known); if (distance < best) { best = distance; family23976 = true; family24 = false; } }

                foreach (double known in new double[]{24,25,30,48,50,60,100,120})

                { double distance = Math.Abs(rate - known); if (distance < best) { best = distance; family23976 = false; family24 = true; } }

                if (best > 0.25) { family23976 = false; family24 = false; }

            }

            if (family23976) { target = "24000/1001"; suffix = "_23976p"; if (!same23976) filter = "fps=24000/1001,"; }

            else if (family24) { target = "24"; suffix = "_24p"; if (!same24) filter = "fps=24,"; }

            return true;

        }

        private static string HdrRange(MediaProbeInfo info)

        {

            return string.Equals(info.ColorRange, "pc", StringComparison.OrdinalIgnoreCase) ? "pc" : "tv";

        }

        private static string HdrPrimaries(MediaProbeInfo info)

        {

            string value = info.ColorPrimaries ?? "";

            return value.Length == 0 || value == "unknown" || value == "reserved" ? "bt2020" : value;

        }

        private static string HdrSpace(MediaProbeInfo info)

        {

            string value = info.ColorSpace ?? "";

            return value.Length == 0 || value == "unknown" || value == "reserved" ? "bt2020nc" : value;

        }

        private static string BuildHdrFrameFilter(MediaProbeInfo info)

        {

            return ",setparams=range=" + HdrRange(info) + ":color_primaries=" + HdrPrimaries(info) +

                ":color_trc=" + info.ColorTransfer + ":colorspace=" + HdrSpace(info);

        }

        private static string VerifyHdrOutput(string ffprobe, string output, MediaProbeInfo info)

        {

            try

            {

                ProcessStartInfo psi = new ProcessStartInfo(ffprobe, "-v error -select_streams v:0 -show_entries stream=pix_fmt,color_range,color_primaries,color_transfer,color_space -of default=noprint_wrappers=1 " + Quote(output));

                psi.UseShellExecute = false;

                psi.CreateNoWindow = true;

                psi.RedirectStandardOutput = true;

                using (Process process = new Process())

                {

                    process.StartInfo = psi;

                    process.Start();

                    string data = process.StandardOutput.ReadToEnd();

                    if (!process.WaitForExit(8000)) { try { process.Kill(); } catch { } return "HDR signaling verification timed out"; }

                    if (process.ExitCode != 0) return "HDR signaling probe failed";

                    Dictionary<string, string> actual = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                    foreach (string line in data.Split(new char[]{'\r','\n'}, StringSplitOptions.RemoveEmptyEntries))

                    {

                        int pos = line.IndexOf('=');

                        if (pos > 0) actual[line.Substring(0, pos)] = line.Substring(pos + 1).Trim();

                    }

                    string value;

                    if (!actual.TryGetValue("pix_fmt", out value) || (value != "yuv420p10le" && value != "p010le") || !actual.TryGetValue("color_range", out value) || value != HdrRange(info) ||

                        !actual.TryGetValue("color_primaries", out value) || value != HdrPrimaries(info) ||

                        !actual.TryGetValue("color_transfer", out value) || value != info.ColorTransfer ||

                        !actual.TryGetValue("color_space", out value) || value != HdrSpace(info))

                        return "HDR signaling mismatch: " + data.Trim().Replace(Environment.NewLine, " / ");

                    return "";

                }

            }

            catch (Exception ex) { return "HDR signaling probe failed: " + ex.Message; }

        }

        // The existing CPU LUT applies before Vulkan Grain Plate blending. Keep the
        // same LUT algorithm/opacity but normalize cadence and SDR tags before upload
        // so S4 can complete the film border without downloading the blended frame.
        internal static string BuildSdrPlateLutGpuBaseFilter(string deinterlaceFilter, string fpsFilter,
            string colorFilter, string lutName, string opacity, string fps, string colorSignal)
        {
            return "[0:v:0]" + deinterlaceFilter + fpsFilter + "fps=" + fps + "," + colorFilter +
                "format=gbrp16le,setpts=PTS-STARTPTS,split=2[lutorig][lutsrc];[lutsrc]lut3d=file='" +
                EscapeFilterPath(lutName) + "':interp=tetrahedral[lutgraded];[lutgraded][lutorig]" +
                "blend=all_mode=normal:all_opacity=" + opacity + ",format=p010le," +
                colorSignal + "hwupload[basevk]";
        }

        // Keep the existing FFmpeg route's option order and defaults; the RIFE
        // production encoder consumes the same resolved controls rather than
        // reimplementing FGS presets in the worker.
        private static void AppendNvencDefaults(List<string> a,string preset,bool highMotion,long bitrate,long max,long buf,bool h264,HardwareCapabilitySnapshot caps,IDictionary<string,string> state)
        {
            a.Add("-preset"); a.Add(preset); a.Add("-tune"); a.Add("hq"); a.Add("-rc"); a.Add("vbr");



            a.Add("-b:v"); a.Add(bitrate.ToString(CultureInfo.InvariantCulture) + "k");

            a.Add("-maxrate:v"); a.Add(max.ToString(CultureInfo.InvariantCulture) + "k");

            a.Add("-bufsize:v"); a.Add(buf.ToString(CultureInfo.InvariantCulture) + "k");

            bool standard = preset == "p7";

            if ((h264?caps.H264MultipassFullres:caps.HevcMultipassFullres) && (standard || highMotion)) { a.Add("-multipass"); a.Add("fullres"); }

            else if ((h264?caps.H264MultipassQres:caps.HevcMultipassQres)) { a.Add("-multipass"); a.Add("qres"); }

            int lookahead = highMotion ? 32 : standard ? 27 : 16;

            if ((h264?caps.H264Lookahead:caps.HevcLookahead)) { a.Add("-rc-lookahead"); a.Add(lookahead.ToString(CultureInfo.InvariantCulture)); }

            if (highMotion && (h264?caps.H264Lookahead:caps.HevcLookahead) && (h264?caps.H264AdaptiveB:caps.HevcAdaptiveB)) { a.Add("-b_adapt"); a.Add("1"); }

            if (highMotion && (h264?caps.H264Lookahead:caps.HevcLookahead) && (h264?caps.H264SceneCut:caps.HevcSceneCut)) { a.Add("-no-scenecut"); a.Add("0"); }

            int aq;

            if (!int.TryParse(Get(state,"FG_HEVC_SPATIAL_AQ"), NumberStyles.Integer, CultureInfo.InvariantCulture, out aq)) aq = 8;

            if (aq != 0 && (h264?caps.H264SpatialAq:caps.HevcSpatialAq)) { a.Add("-spatial-aq"); a.Add("1"); a.Add("-aq-strength"); a.Add(aq.ToString(CultureInfo.InvariantCulture)); }

            if (Get(state,"FG_HEVC_TEMPORAL_AQ") == "1" && (h264?caps.H264TemporalAq:caps.HevcTemporalAq)) { a.Add("-temporal-aq"); a.Add("1"); }

            if ((h264?caps.H264BFrames:caps.HevcBFrames)) { a.Add("-bf"); a.Add("4"); if ((h264?caps.H264BReference:caps.HevcBReference)) { a.Add("-b_ref_mode"); a.Add("middle"); } }

        }

        internal static List<string> BuildRifeEncoderOptions(IDictionary<string,string> state,HardwareCapabilitySnapshot caps,long bitrate)
        {
            string codec=Get(state,"FG_MODE");
            if(codec=="AV1")return NativeAv1Core.BuildRifeAv1EncoderOptions(state,caps,bitrate);
            bool h264=codec=="H264";
            if(caps==null || !caps.Ready || !(h264?caps.H264Available:caps.HevcAvailable))throw new InvalidOperationException(codec+" NVENC unavailable.");
            string speed=Get(state,"FG_SPEED").ToUpperInvariant();
            if(speed!="FAST" && speed!="STANDARD")throw new InvalidDataException("Unsupported HEVC speed: "+speed);
            string aq=Get(state,"FG_HEVC_SPATIAL_AQ");
            if(aq!="0" && aq!="4" && aq!="8" && aq!="10" && aq!="12" && aq!="15")throw new InvalidDataException("Unsupported spatial AQ strength.");
            if(aq!="0" && !(h264?caps.H264SpatialAq:caps.HevcSpatialAq))throw new InvalidOperationException("HEVC spatial AQ unavailable.");
            if(Get(state,"FG_HEVC_TEMPORAL_AQ")=="1" && !(h264?caps.H264TemporalAq:caps.HevcTemporalAq))throw new InvalidOperationException("HEVC temporal AQ unavailable.");
            if(!NvencRateControlCore.IsCq(state) && bitrate<=0)throw new InvalidDataException("Invalid HEVC bitrate.");
            var args=new List<string>();
            AppendNvencDefaults(args,speed=="STANDARD"?"p7":"p5",Get(state,"FG_HIGH_MOTION")=="1",bitrate,checked(bitrate*3L),checked(bitrate*6L),h264,caps,state);
            NvencRateControlCore.Apply(args,state);
            NvencMultipassCore.Apply(args,state,codec,caps);
            NvencMainOptionsCore.Apply(args,state,codec,caps);
            return args;
        }

        internal static string SerializeRifeEncoderOptions(List<string> args,string codec)
        {
            var values=new Dictionary<string,string>(StringComparer.Ordinal);
            if(args.Count%2!=0)throw new InvalidDataException("Invalid encoder argument list.");
            for(int i=0;i<args.Count;i+=2)values.Add(args[i],args[i+1]);
            // Reject any future shared encoder option until it is mapped, rather than
            // silently dropping it at the native boundary.
            foreach(string key in values.Keys)
                if(!new HashSet<string>(new[]{"-preset","-tune","-rc","-b:v","-maxrate:v","-maxrate","-bufsize:v","-bufsize","-cq","-multipass","-rc-lookahead","-b_adapt","-no-scenecut","-spatial-aq","-aq-strength","-temporal-aq","-bf","-b_ref_mode","-split_encode_mode"}).Contains(key))
                    throw new InvalidDataException("Unmapped RIFE NVENC option: "+key);
            Func<string,string,string> get=(key,def)=>{string value;return values.TryGetValue(key,out value)?value:def;};
            Func<string,uint> number=value=>uint.Parse(value,NumberStyles.None,CultureInfo.InvariantCulture);
            Func<string,uint> rate=value=>{
                if(value=="0")return 0;
                char suffix=value[value.Length-1];
                uint factor=suffix=='k'?1000u:suffix=='M'?1000000u:0u;
                if(factor==0)throw new InvalidDataException("Invalid NVENC bitrate unit: "+value);
                return checked(number(value.Substring(0,value.Length-1))*factor);
            };
            string preset=get("-preset",""),rc=get("-rc",""),tune=get("-tune","");
            bool uhq=codec=="AV1"&&preset=="p4"&&tune=="uhq";
            if((!uhq&&((preset!="p5"&&preset!="p7")||tune!="hq"))||rc!="vbr")throw new InvalidDataException("Unsupported RIFE NVENC preset/tune/RC.");
            string cq=get("-cq","0");
            uint quality=(uint)(float.Parse(cq,CultureInfo.InvariantCulture)*256.0f);
            uint average=rate(get("-b:v","0")),maximum=rate(get("-maxrate",get("-maxrate:v","0"))),buffer=rate(get("-bufsize",get("-bufsize:v","0")));
            // FFmpeg NVENC's CQ mode honors maximum bitrate but discards the
            // average bitrate and explicit VBV buffer size.
            if(quality!=0){average=0;buffer=0;}
            string mp=get("-multipass","disabled"),br=get("-b_ref_mode","disabled"),split=get("-split_encode_mode","0");
            if(mp!="disabled"&&mp!="qres"&&mp!="fullres")throw new InvalidDataException("Unmapped multipass.");
            if(br!="disabled"&&br!="middle")throw new InvalidDataException("Unmapped B reference.");
            if(split!="0"&&split!="2"&&split!="3"&&split!="4"&&split!="disabled")throw new InvalidDataException("Requested split encoding exceeds the worker SDK 13.0 ABI.");
            uint codecId=codec=="HEVC"?1u:codec=="H264"?2u:codec=="AV1"?3u:0u;
            if(codecId==0)throw new InvalidDataException("Invalid RIFE encoder codec.");
            uint[] config={3,preset=="p7"?7u:preset=="p4"?4u:5u,average,maximum,buffer,quality,
                uhq&&!values.ContainsKey("-bf")?uint.MaxValue:number(get("-bf","0")),
                uhq&&!values.ContainsKey("-b_ref_mode")?uint.MaxValue:br=="middle"?2u:0u,
                uhq&&!values.ContainsKey("-rc-lookahead")?uint.MaxValue:number(get("-rc-lookahead","0")),get("-spatial-aq","0")=="1"?number(get("-aq-strength","8")):0u,
                uhq&&!values.ContainsKey("-temporal-aq")?uint.MaxValue:number(get("-temporal-aq","0")),
                mp=="fullres"?2u:mp=="qres"?1u:0u,number(get("-b_adapt","1")),get("-no-scenecut","0")=="1"?0u:1u,split=="disabled"?15u:number(split),codecId,uhq?5u:1u};
            var tokens=new List<string>();foreach(uint n in config)tokens.Add(n.ToString(CultureInfo.InvariantCulture));
            return string.Join(",",tokens.ToArray());
        }

        private static List<string> BuildHevcArgs(string input, string grainInput, string filter, string output, string preset, bool highMotion, long bitrate, long max, long buf, string fps, string duration, bool plateMode, bool mkv, HardwareCapabilitySnapshot caps, IDictionary<string,string> state, MediaProbeInfo hdrInfo, bool fruc, MediaProbeInfo audioInfo, FilmBorderEncodingCore.Plan filmBorder)

        {

            bool h264=Eq(state,"FG_MODE","H264");
            bool expand=filmBorder!=null && filmBorder.ExpandGeometry!=null;
            bool digitalDirect=G05dDigitalGrainCore.IsEncoderGraph(filter);
            if(h264 && !digitalDirect && (filmBorder == null || !filmBorder.GpuH264))filter=filter.Replace("[vout]",",format=yuv420p[vout]");
            List<string> a = new List<string>{"-hide_banner","-stats","-progress","pipe:2","-stats_period","0.5","-n"};

            if (plateMode || filter.Contains("libplacebo=") || filter.Contains("fruc_vulkan=") || (expand && filmBorder.ExpandGpu)) { a.Add("-init_hw_device"); a.Add(VulkanDevicePolicy.Spec("vk") + (filmBorder != null && (filmBorder.GpuRaw != null || filmBorder.ExpandGpu) ? ",disable_multiplane=1" : "")); a.Add("-filter_hw_device"); a.Add("vk"); }

            else if (filter.Contains("bwdif_vulkan=")) { a.Add("-init_hw_device"); a.Add(VulkanDevicePolicy.Spec("deintvk")); a.Add("-filter_hw_device"); a.Add("deintvk"); }

            a.Add("-i"); a.Add(input);

            if (plateMode) { a.Add("-stream_loop"); a.Add("-1"); a.Add("-t"); a.Add(duration); a.Add("-i"); a.Add(grainInput); }

            if (filmBorder != null)
            {
                if(expand)
                {
                    a.Add("-framerate"); a.Add(fps); a.Add("-i"); a.Add(filmBorder.ExpandTexture);
                }
                else if (filmBorder.GpuRaw != null)
                {
                    a.Add("-stream_loop"); a.Add("-1"); a.Add("-f"); a.Add("rawvideo");
                    a.Add("-pixel_format"); a.Add("rgba"); a.Add("-video_size"); a.Add("1920x1080");
                    a.Add("-framerate"); a.Add(fps); a.Add("-i"); a.Add(filmBorder.GpuRaw);
                }
                else
                {
                    if (filmBorder.HdrTransfer == "") { a.Add("-loop"); a.Add("1"); }
                    a.Add("-framerate"); a.Add(fps); a.Add("-i"); a.Add(filmBorder.Path);
                }
            }

            a.Add("-filter_complex"); a.Add(filter);

            a.Add("-map"); a.Add("[vout]"); a.Add("-map"); a.Add("0:a?");

            if (mkv) { a.Add("-map"); a.Add("0:s?"); a.Add("-map"); a.Add("0:t?"); }

            a.Add("-map_metadata"); a.Add("0"); a.Add("-map_chapters"); a.Add("0");

            a.Add("-c:v"); a.Add(h264?"h264_nvenc":"hevc_nvenc");
            // CUDA hardware frames preserve the verified Vulkan->CUDA path; no CPU pix_fmt conversion.
            if ((filmBorder == null || (filmBorder.GpuRaw == null && !filmBorder.ExpandGpu)) &&
                !digitalDirect && !filter.EndsWith(G04cLutCore.Direct+"[vout]",StringComparison.Ordinal))
            { a.Add("-pix_fmt"); a.Add(h264?"yuv420p":"p010le"); }
            a.Add("-gpu"); a.Add("0"); a.Add("-profile:v"); a.Add(h264?"high":"main10");

            AppendNvencDefaults(a,preset,highMotion,bitrate,max,buf,h264,caps,state);

            if (hdrInfo != null)

            {

                a.Add("-color_range"); a.Add(HdrRange(hdrInfo));

                a.Add("-color_primaries"); a.Add(HdrPrimaries(hdrInfo));

                a.Add("-color_trc"); a.Add(hdrInfo.ColorTransfer);

                a.Add("-colorspace"); a.Add(HdrSpace(hdrInfo));

            }

            // FGB-02 SDR frames leave Vulkan as P010 Main10; signal BT.709 explicitly.
            if (filmBorder != null && (filmBorder.GpuSdr || (expand && filmBorder.ExpandSdrSignal.Length>0)))
            { a.Add("-color_range"); a.Add((expand && filmBorder.ExpandFullRange)||filmBorder.SdrAiFullRangeOutput?"pc":"tv"); a.Add("-color_primaries"); a.Add(filmBorder.ExpandSdr601?filmBorder.ExpandPrimaries:"bt709");
              a.Add("-color_trc"); a.Add(filmBorder.ExpandSdr601?filmBorder.ExpandTransfer:"bt709"); a.Add("-colorspace"); a.Add(filmBorder.ExpandSdr601?filmBorder.ExpandMatrix:"bt709"); }

            // fruc_vulkan already emits frames with the requested target rate and timestamps.

            // Match Native x264: do not apply a second output-rate conversion after FRUC.

            if (!fruc && !expand) { a.Add("-r"); a.Add(fps); }

            a.Add("-fps_mode:v"); a.Add(fruc || expand ? "passthrough" : "cfr");
            if(expand)a.AddRange(new[]{"-enc_time_base:v","filter"});

            if (plateMode || (filmBorder != null && filmBorder.GpuRaw != null)) { a.Add("-t"); a.Add(duration); }

            if (mkv) { a.Add("-c:a"); a.Add("copy"); a.Add("-c:s"); a.Add("copy"); a.Add("-c:t"); a.Add("copy"); }

            else { a.Add("-c:a"); a.Add("aac"); a.Add("-b:a"); a.Add("256k"); if(!h264){a.Add("-tag:v"); a.Add("hvc1");} Mp4FaststartCore.Add(a,state); }

            NvencRateControlCore.Apply(a,state);
            NvencMultipassCore.Apply(a,state,h264?"H264":"HEVC",caps);
            NvencMainOptionsCore.Apply(a,state,h264?"H264":"HEVC",caps);
            a.Add(output);

            AudioOutputCore.Apply(a,state,audioInfo,mkv,false,false);
            return a;

        }



        private static readonly Dictionary<string,bool> hostImageCopyOptionCache =
            new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);

        internal static bool SupportsHostImageCopyOption(string ffmpeg)
        {
            // Run only for S4 GPU borders; cache by executable stamp and selected GPU.
            string key = HardwareCapabilityCore.ToolStamp(ffmpeg) + "|" + VulkanDevicePolicy.DeviceName;
            bool supported;
            lock (hostImageCopyOptionCache)
                if (hostImageCopyOptionCache.TryGetValue(key, out supported)) return supported;

            string output, reason;
            string device = VulkanDevicePolicy.Spec("vk") + ",disable_multiplane=1,disable_host_image_copy=1";
            supported = SharedFrucCore.Run(ffmpeg,
                "-hide_banner -nostdin -loglevel error -init_hw_device " + Quote(device) +
                " -f lavfi -i color=c=black:s=16x16:r=1 -frames:v 1 -f null NUL",
                10000, out output, out reason);
            lock (hostImageCopyOptionCache) hostImageCopyOptionCache[key] = supported;
            return supported;
        }

        internal static bool HasFrucFilter(string ffmpeg)
        {
            string output, reason;
            return SharedFrucCore.Run(ffmpeg, "-hide_banner -h filter=fruc_vulkan", 5000, out output, out reason) &&
                output.Contains("Filter fruc_vulkan") && output.IndexOf("Unknown filter", StringComparison.OrdinalIgnoreCase) < 0;
        }

        private static bool IsMpegTsInput(string input)

        {

            string extension = Path.GetExtension(input);

            return extension.Equals(".ts", StringComparison.OrdinalIgnoreCase) ||

                extension.Equals(".mts", StringComparison.OrdinalIgnoreCase) ||

                extension.Equals(".m2ts", StringComparison.OrdinalIgnoreCase);

        }

        private static bool TryGetMpegTsVideoOffset(string ffprobe, string input, out string sourceOffset, out string reason)

        {

            sourceOffset = "";

            reason = "";

            try

            {

                ProcessStartInfo psi = new ProcessStartInfo();

                psi.FileName = ffprobe;

                psi.Arguments = "-v error -select_streams v:0 -show_entries stream=start_time -of default=nokey=1:noprint_wrappers=1 " + Quote(input);

                psi.UseShellExecute = false;

                psi.CreateNoWindow = true;

                psi.RedirectStandardOutput = true;

                StringBuilder output = new StringBuilder();

                using (Process process = new Process())

                {

                    process.StartInfo = psi;

                    process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)

                    {

                        if (e.Data != null) output.AppendLine(e.Data);

                    };

                    process.Start();

                    process.BeginOutputReadLine();

                    if (!process.WaitForExit(15000))

                    {

                        try { process.Kill(); } catch { }

                        reason = "MPEG-TS OpenSVPFlow video timestamp probe timed out";

                        return false;

                    }

                    process.WaitForExit();

                    if (process.ExitCode != 0)

                    {

                        reason = "Could not read MPEG-TS video start timestamp for OpenSVPFlow sync";

                        return false;

                    }

                }

                string timestamp = FirstLine(output.ToString()).Trim();

                double seconds;

                if (string.IsNullOrWhiteSpace(timestamp) || timestamp.Equals("N/A", StringComparison.OrdinalIgnoreCase) ||

                    !double.TryParse(timestamp, NumberStyles.Float, CultureInfo.InvariantCulture, out seconds) ||

                    double.IsNaN(seconds) || double.IsInfinity(seconds))

                {

                    reason = "MPEG-TS OpenSVPFlow video start timestamp is unavailable";

                    return false;

                }

                sourceOffset = seconds == 0.0 ? "0" : seconds < 0.0 ? timestamp.Substring(1) : "-" + timestamp.TrimStart('+');

                return true;

            }

            catch (Exception ex)

            {

                reason = "MPEG-TS OpenSVPFlow timestamp probe failed: " + ex.Message;

                return false;

            }

        }

        private static void ConvertToPipeInput(List<string> args, string input, string sourceOffset)

        {

            int index = args.IndexOf("-i");

            if (index < 0 || index + 1 >= args.Count || args[index + 1] != input)

                throw new InvalidOperationException("OpenSVPFlow HEVC input mapping changed");

            if (!string.IsNullOrEmpty(sourceOffset))

                args.InsertRange(index, new string[]{"-copyts", "-f", "yuv4mpegpipe"});

            else

                args.InsertRange(index, new string[]{"-f", "yuv4mpegpipe"});

            int pipeInputIndex = index + (string.IsNullOrEmpty(sourceOffset) ? 3 : 4);

            args[pipeInputIndex] = "pipe:0";

            if (!string.IsNullOrEmpty(sourceOffset))

                args.InsertRange(pipeInputIndex + 1, new string[]{"-itsoffset", sourceOffset, "-i", input});

            else

                args.InsertRange(pipeInputIndex + 1, new string[]{"-i", input});

            for (int i = 0; i < args.Count; i++)

            {

                if (args[i] == "0:a?") args[i] = "1:a?";

                if (args[i] == "0:s?") args[i] = "1:s?";

                if (args[i] == "0:t?") args[i] = "1:t?";

                if (args[i] == "-map_metadata" || args[i] == "-map_chapters")

                    if (i + 1 < args.Count && args[i + 1] == "0") args[i + 1] = "1";

            }

        }

        private static BridgeExecutionStage MakeStage(string ffmpeg, string workingDirectory, IList<string> args, double duration, int current, int total, string text)

        {

            BridgeExecutionStage stage = new BridgeExecutionStage();

            stage.ToolPath = ffmpeg;

            stage.WorkingDirectory = workingDirectory;

            stage.DirectArguments = JoinArgs(args);

            stage.OriginalArguments = new List<string>(args);
            int frucFilterIndex = args.IndexOf("-filter_complex");
            if (frucFilterIndex >= 0 && frucFilterIndex + 1 < args.Count && args[frucFilterIndex + 1].Contains("fruc_vulkan="))
                stage.FrucArguments = new List<string>(args);

            stage.ProgressDurationSeconds = duration > 0.0 ? duration : 0.0;

            stage.StageCurrent = current;

            stage.StageTotal = total;

            stage.StageText = text;

            return stage;

        }

        private static bool TryResolveTempRoot(string input, IDictionary<string,string> state, out string root, out string reason)

        {

            root = "";

            reason = "";

            string mode = Get(state, "FG_TEMP_MODE").ToUpperInvariant();

            if (mode == "SYSTEM") root = Path.Combine(Path.GetTempPath(), "FilmGrain_Studio");

            else if (mode == "CUSTOM")

            {

                string custom = Get(state, "FG_TEMP_CUSTOM_DIR");

                if (string.IsNullOrWhiteSpace(custom)) { reason = "custom temporary directory is not configured"; return false; }

                root = Path.Combine(custom, "FilmGrain_Studio");

            }

            else root = Path.GetDirectoryName(input);

            try { Directory.CreateDirectory(root); }

            catch (Exception ex) { reason = "could not create temporary directory: " + ex.Message; return false; }

            return true;

        }

        private static bool TryBuildColorFilter(IDictionary<string,string> state, out string filter, out string suffix, out string reason)

        {

            filter = ""; suffix = ""; reason = "";

            if (Get(state, "FG_COLOR_ENABLED") != "1") return true;

            double contrast, brightness, saturation, gamma;

            if (!TryReadDouble(state, "FG_COLOR_CONTRAST", out contrast) || !TryReadDouble(state, "FG_COLOR_BRIGHTNESS", out brightness) || !TryReadDouble(state, "FG_COLOR_SATURATION", out saturation) || !TryReadDouble(state, "FG_COLOR_GAMMA", out gamma))

            { reason = "invalid color correction value"; return false; }

            filter = "eq=contrast=" + F2(contrast) + ":brightness=" + F2(brightness) + ":saturation=" + F2(saturation) + ":gamma=" + F2(gamma) + ",";

            if (Get(state, "FG_COLOR_BLACK_WHITE") == "1") filter += "hue=s=0,";

            suffix = "_CC";

            return true;

        }

        private static string BuildLutNamingSuffix(IDictionary<string,string> state)

        {

            if (state.ContainsKey(ColorGradeCore.OriginalLutKey)) return ColorGradeCore.PreparedOutputSuffix(state);
            string path = Get(state, "FG_LUT_PATH");

            if (string.IsNullOrWhiteSpace(path)) return "";

            int strength = NormalizeLutStrength(Get(state, "FG_LUT_STRENGTH"));
            if(Eq(state,"FG_MODE","HEVC")&&strength==0)return "";

            return "_LUT_" + Path.GetFileNameWithoutExtension(path) + "_" + strength.ToString(CultureInfo.InvariantCulture);

        }

        private static bool TryPrepareLut(string ffmpeg, IDictionary<string,string> state, bool bypassLut, out string compatPath, out string compatName, out string opacity, out string reason)

        {

            compatPath = ""; compatName = ""; opacity = ""; reason = "";

            if (bypassLut||(Eq(state,"FG_MODE","HEVC")&&NormalizeLutStrength(Get(state,"FG_LUT_STRENGTH"))==0)) return true;

            string path = Get(state, "FG_LUT_PATH");

            if (string.IsNullOrWhiteSpace(path)) return true;

            if (!File.Exists(path)) { reason = "selected LUT is missing: " + path; return false; }

            string[] lines;

            try { lines = File.ReadAllLines(path); }

            catch (Exception ex) { reason = "cannot read selected LUT: " + ex.Message; return false; }

            bool has3d = false;

            List<string> output = new List<string>(lines.Length + 2);

            foreach (string line in lines)

            {

                if (line.TrimStart().StartsWith("LUT_3D_SIZE", StringComparison.OrdinalIgnoreCase)) has3d = true;

                string trimmed = line.Trim();

                string[] parts = trimmed.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);

                if (parts.Length == 3 && string.Equals(parts[0], "LUT_3D_INPUT_RANGE", StringComparison.OrdinalIgnoreCase))

                {

                    output.Add("DOMAIN_MIN " + parts[1] + " " + parts[1] + " " + parts[1]);

                    output.Add("DOMAIN_MAX " + parts[2] + " " + parts[2] + " " + parts[2]);

                }

                else output.Add(line);

            }

            if (!has3d) { reason = "selected CUBE does not contain LUT_3D_SIZE"; return false; }

            string tempDir = Path.Combine(Path.GetTempPath(), "FilmGrain_Studio", "NativeLut");

            try

            {

                Directory.CreateDirectory(tempDir);

                compatName = "__FGS_LUT_" + Guid.NewGuid().ToString("N") + ".cube";

                compatPath = Path.Combine(tempDir, compatName);

                File.WriteAllLines(compatPath, output.ToArray(), Encoding.ASCII);
                int lutPercent=NormalizeLutStrength(Get(state,"FG_LUT_STRENGTH"));
                opacity=LutStrengthCore.BakeFile(compatPath,lutPercent)?"1.00":(lutPercent/100.0).ToString("0.00",CultureInfo.InvariantCulture);

            }

            catch (Exception ex)

            {

                TryDelete(compatPath); compatPath = ""; compatName = "";

                reason = "could not prepare FFmpeg-compatible LUT: " + ex.Message;

                return false;

            }

            string validationError;

            if (!ValidateLut(ffmpeg, tempDir, compatName, out validationError))

            {

                TryDelete(compatPath); compatPath = ""; compatName = "";

                reason = "FFmpeg cannot initialize selected LUT" + (string.IsNullOrWhiteSpace(validationError) ? "" : ": " + validationError);

                return false;

            }

            // Opacity was resolved when preparing the LUT; baked tables use full strength.

            return true;

        }

        private static bool ValidateLut(string ffmpeg, string workingDirectory, string compatName, out string error)

        {

            error = "";

            try

            {

                string filter = "format=gbrp16le,lut3d=file='" + EscapeFilterPath(compatName) + "':interp=tetrahedral";

                List<string> a = new List<string>{"-hide_banner","-v","error","-f","lavfi","-i","color=c=gray:s=32x32:d=0.04","-vf",filter,"-frames:v","1","-f","null","NUL"};

                ProcessStartInfo psi = new ProcessStartInfo();

                psi.FileName = ffmpeg; psi.Arguments = JoinArgs(a); psi.WorkingDirectory = workingDirectory;

                psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.RedirectStandardError = true; psi.RedirectStandardOutput = true;

                using (Process p = new Process())

                {

                    p.StartInfo = psi; p.Start();

                    if (!p.WaitForExit(5000)) { try { p.Kill(); } catch { } error = "validation timed out"; return false; }

                    string stdOut = p.StandardOutput.ReadToEnd(); string stdErr = p.StandardError.ReadToEnd();

                    if (p.ExitCode != 0) { error = FirstLine(string.IsNullOrWhiteSpace(stdErr) ? stdOut : stdErr); return false; }

                }

                return true;

            }

            catch (Exception ex) { error = ex.Message; return false; }

        }

        internal static string ResolvePlateTag(string plate, string fallback)

        {

            string n = Path.GetFileName(plate);

            if (string.Equals(n, "CT 35mm Grain 4K DCI.mov", StringComparison.OrdinalIgnoreCase)) return "CT35";

            if (string.Equals(n, "Filmgrain_4KDCI_35mm_24fps.mov", StringComparison.OrdinalIgnoreCase)) return "35L";

            if (string.Equals(n, "Filmgrain_4KDCI_Super_35mm_24fps.mov", StringComparison.OrdinalIgnoreCase)) return "S35L";

            if (string.Equals(n, "Filmgrain_4KDCI_16mm_24fps.mov", StringComparison.OrdinalIgnoreCase)) return "16L";

            if (string.Equals(n, "Filmgrain_4KDCI_Super_16mm_24fps.mov", StringComparison.OrdinalIgnoreCase)) return "S16L";

            if (string.Equals(n, "Filmgrain_4KDCI_8mm_24fps.mov", StringComparison.OrdinalIgnoreCase)) return "8L";

            if (string.Equals(n, "Filmgrain_4KDCI_35mm_24fps_Heavy.mov", StringComparison.OrdinalIgnoreCase)) return "35H";

            if (string.Equals(n, "Filmgrain_4KDCI_Super_35mm_24fps_Heavy.mov", StringComparison.OrdinalIgnoreCase)) return "S35H";

            if (string.Equals(n, "Filmgrain_4KDCI_16mm_24fps_Heavy.mov", StringComparison.OrdinalIgnoreCase)) return "16H";

            if (string.Equals(n, "Filmgrain_4KDCI_Super_16mm_24fps_Heavy.mov", StringComparison.OrdinalIgnoreCase)) return "S16H";

            if (string.Equals(n, "Filmgrain_4KDCI_8mm_24fps_Heavy.mov", StringComparison.OrdinalIgnoreCase)) return "8H";

            return string.IsNullOrWhiteSpace(fallback) ? "SCAN" : fallback;

        }

        private static int NormalizeLutStrength(string value) { int v; if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) return 75; return Math.Max(0,Math.Min(100,v)); }

        private static bool TryReadDouble(IDictionary<string,string> s, string k, out double v) { return double.TryParse(Get(s, k), NumberStyles.Float, CultureInfo.InvariantCulture, out v); }

        private static string F2(double v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }

        private static string EscapeFilterPath(string value) { return (value ?? "").Replace("\\", "/").Replace(":", "\\:").Replace("'", "\\'"); }

        // Match StudioBridge's two-level escaping for libplacebo custom_shader_path.

        private static bool TryPrepareFgsimHook(string appRoot, string ffmpeg, string hook, string preset, out string reason)
        {
            string prepared; return FgsimTextureCore.TryPrepareHook(appRoot, preset, out prepared, out reason);
        }

        private static string EscapeFgsimShaderPath(string value)

        {

            string path = (value ?? "").Replace("\\", "/").Replace(":", "\\:").Replace(",", "\\,").Replace(";", "\\;").Replace("[", "\\[").Replace("]", "\\]");

            return "'" + path.Replace("'", "'" + new string('\\', 3) + "''") + "'";

        }

        private static int Even(int v) { return ((v + 1) / 2) * 2; }

        private static string Get(IDictionary<string,string> s, string k) { string v; return s.TryGetValue(k, out v) ? (v ?? "") : ""; }

        private static bool Eq(IDictionary<string,string> s, string k, string v) { return string.Equals(Get(s, k), v, StringComparison.OrdinalIgnoreCase); }

        // Relative strength produces its own final blend; convert that completed result once.
        // Keep the established 100% subtitle/conversion order unchanged.

        private static string GetFfmpegDir(string root)

        {

            string cfg = Path.Combine(root, "FilmGrain_Config.ini"); if (!File.Exists(cfg)) cfg = Path.Combine(root, "FilmGrain_Config.default.ini");

            foreach (string line in File.ReadAllLines(cfg)) { int p = line.IndexOf('='); if (p > 0 && line.Substring(0, p).Trim().Equals("FFMPEG_DIR", StringComparison.OrdinalIgnoreCase)) return line.Substring(p + 1).Trim().Trim('"'); }

            return "";

        }

        private static string ResolveOutputDirectory(string input, IDictionary<string,string> s) { if (Eq(s, "FG_OUTPUT_MODE", "CUSTOM") && !string.IsNullOrWhiteSpace(Get(s, "FG_OUTPUT_CUSTOM_DIR"))) return Get(s, "FG_OUTPUT_CUSTOM_DIR"); return Path.GetDirectoryName(input); }

        private static string JoinArgs(IEnumerable<string> args) { StringBuilder b = new StringBuilder(); foreach (string x in args) { if (b.Length > 0) b.Append(' '); b.Append(Quote(x ?? "")); } return b.ToString(); }

        private static string Quote(string s)

        {

            if (s.Length > 0 && s.IndexOfAny(new char[]{' ','\t','\n','\v','"'}) < 0) return s;

            StringBuilder b = new StringBuilder(); b.Append('"'); int bs = 0;

            foreach (char c in s) { if (c == '\\') { bs++; continue; } if (c == '"') { b.Append('\\', bs * 2 + 1); b.Append('"'); bs = 0; continue; } if (bs > 0) { b.Append('\\', bs); bs = 0; } b.Append(c); }

            if (bs > 0) b.Append('\\', bs * 2); b.Append('"'); return b.ToString();

        }

        private static void TryDelete(string path) { try { if (!string.IsNullOrWhiteSpace(path) && File.Exists(path)) File.Delete(path); } catch { } }

        private static string FirstLine(string value) { if (string.IsNullOrWhiteSpace(value)) return ""; using (StringReader r = new StringReader(value.Trim())) return r.ReadLine() ?? ""; }

    }

}



namespace FilmGrainStudioPreview
{
    // S2: common FFmpeg filter-graph integration for all native HEVC/H264 invocations.
    // No UI rendering or separate video baking. OFF leaves the existing graph unchanged.
    // Normalized focus/zoom shared by the GUI, CLI and all FFmpeg encoding routes.
    internal static class FilmBorderFramingCore
    {
        internal const string FocusXKey="FILM_BORDER_FOCUS_X",FocusYKey="FILM_BORDER_FOCUS_Y",ZoomKey="FILM_BORDER_ZOOM";
        internal static double Parse(string input,double fallback,double min,double max)
        {
            double value;
            if(!double.TryParse(input,NumberStyles.Float,CultureInfo.InvariantCulture,out value) ||
               double.IsNaN(value) || double.IsInfinity(value)) return fallback;
            return Math.Max(min,Math.Min(max,value));
        }
        internal static string N(double value) {return value.ToString("0.##########",CultureInfo.InvariantCulture);}
        internal static bool Neutral(double x,double y,double zoom)
        {return Math.Abs(x-0.5)<1e-9 && Math.Abs(y-0.5)<1e-9 && Math.Abs(zoom-1)<1e-9;}
        internal static string CpuScaleCrop(int apertureW,int apertureH,double x,double y,double zoom)
        {
            string w=apertureW.ToString(CultureInfo.InvariantCulture),h=apertureH.ToString(CultureInfo.InvariantCulture);
            // The original S4 filter graph is preserved verbatim for neutral framing.
            if(Neutral(x,y,zoom))
                return "scale="+w+":"+h+":force_original_aspect_ratio=increase:flags=lanczos,crop="+w+":"+h;
            int scaledW=(int)Math.Ceiling(apertureW*zoom/2.0)*2;
            int scaledH=(int)Math.Ceiling(apertureH*zoom/2.0)*2;
            return "scale="+scaledW+":"+scaledH+":force_original_aspect_ratio=increase:flags=lanczos"+
                ",crop="+w+":"+h+":x='max(0,min(iw-ow,"+N(x)+"*iw-ow/2))'"+
                ":y='max(0,min(ih-oh,"+N(y)+"*ih-oh/2))'";
        }
    }


    // G05d: G05b calibrated temporal Digital Grain, G05c P010 -> CUDA.
    // Keep the existing SDR CPU graph for configurations that require a different graph.
    internal static class G05dDigitalGrainCore
    {
        private static string Get(IDictionary<string,string> s,string k)
        { string v; return s!=null&&s.TryGetValue(k,out v)?v??"":""; }
        // AV1's existing standalone crop follows its 8-bit base/LUT conversion.
        // Do not consume bars, Resize-owned crop, or any other post-processing filter.
        internal static bool StandaloneAv1Crop(IDictionary<string,string> s,CinematicFramePlan frame,ResizePlan resize)
        {
            return Get(s,"FG_MODE")=="AV1"&&frame!=null&&resize!=null&&!resize.Enabled&&!frame.CinematicBars&&
                Get(s,"FG_CINEMATIC_FRAME")=="1"&&Get(s,"FG_CINEMATIC_BARS")!="1"&&string.Equals(Get(s,"FG_FRAME_MODE"),"CROP",StringComparison.OrdinalIgnoreCase)&&
                frame.Filter.StartsWith(",crop=",StringComparison.Ordinal)&&frame.Filter.IndexOf(',',1)<0;
        }
        // AV1 standalone bars are applied before procedural grain; Resize bars
        // are applied after it and must not be moved across the grain boundary.
        internal static bool StandaloneAv1Bars(IDictionary<string,string> s,CinematicFramePlan frame,ResizePlan resize)
        {
            return Get(s,"FG_MODE")=="AV1"&&frame!=null&&resize!=null&&!resize.Enabled&&
                Get(s,"FG_CINEMATIC_FRAME")=="1"&&frame.Filter.StartsWith(",drawbox=",StringComparison.Ordinal);
        }
        internal static string RouteReason(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s,CinematicFramePlan frame,ResizePlan resize)
        {
            return RouteReasonForSource(m,c,s,frame,resize,null,CanExpandPicture(m,c,s,frame,resize,null));
        }
        // Qualify the selected backend only for the actual source-bound preparation.
        internal static bool HardwareDecodeEligible(MediaProbeInfo m,IDictionary<string,string> s,string input)
        {
            string mode=Get(s,"FG_MODE");
            return m!=null&&(!m.IsHdr||HdrColorProcessingCore.NvencToSdr(m,s))&&!m.IsInterlaced&&(mode=="AV1"||mode=="HEVC"||mode=="H264")&&
                (Get(s,"FG_SVP_INTERPOLATE")!="1"||Get(s,"FG_INTERPOLATION_ENGINE")=="FRUC")&&Get(s,"FG_GPU_DECODE")=="1"&&
                Get(s,"FG_HWD_PLAN")==""&&SelectedDecodeBackend(input,s);
        }
        private static bool SelectedDecodeBackend(string input,IDictionary<string,string> s)
        {
            string backend=HardwareDecodeCore.ProducerBackend(input,s);
            return backend=="cuda"||backend=="d3d11va";
        }
        // Shared prediction/admission for the ordinary SDR-output Expand picture. Other effects keep their existing guards.
        internal static bool CanExpandPicture(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s,CinematicFramePlan frame,ResizePlan resize,string input)
        {
            int thickness;
            if(m==null||c==null||!c.VulkanP010CudaHevcAvailable||frame==null||resize==null||Get(s,"FG_MODE")!="HEVC"||
                Environment.GetEnvironmentVariable("FGS_S4_GPU_BORDER")=="0"||!SharedGrainCore.IsEnabled(s)||
                Get(s,"FG_FILM_BORDER_MODE")==""||Get(s,"FG_FILM_BORDER_MODE")=="OFF"||
                !FilmBorderExpandCanvasCore.TryParseThickness(Get(s,"FG_FILM_BORDER_EXPAND_PX"),out thickness)||thickness<=0||
                m.IsInterlaced||Get(s,"FG_SVP_INTERPOLATE")=="1"||frame.CinematicBars||frame.Filter.Length!=0||
                PreprocessingCore.Enabled(s)||(Get(s,"FG_SUBTITLE")=="1"&&!FilmBorderEncodingCore.SdrSubtitleSignal(m)&&!FilmBorderEncodingCore.ExpandSourceGpu601Eligible(m,s,false))||Get(s,"FG_COLOR_ENABLED")=="1"||
                (ColorGrade.Parse(Get(s,ColorGrade.StateKey)).IsActive&&!FilmBorderEncodingCore.ExpandPreparedGrade(s))||
                (!String.IsNullOrWhiteSpace(Get(s,"FG_LUT_PATH"))&&Get(s,"FG_LUT_STRENGTH")!="0"&&
                    (!G04cLutCore.WantsGpu(s)&&(Get(s,"FG_LUT_PROCESSING_MODE")!="CPU"||(!m.IsHdr&&G04cLutCore.RangeCode(m)!="tv"&&!FilmBorderEncodingCore.ExpandPcCpuDigitalEligible(m,s,false)))))||
                !FilmBorderEncodingCore.ValidDimensions(frame.ActiveWidth,frame.ActiveHeight))return false;
            if(m.IsHdr){if(!HdrColorProcessingCore.NvencToSdr(m,s)||!FilmBorderEncodingCore.CanHdrSdrExpand(m,false,thickness,true,false))return false;}
            else if(!FilmBorderEncodingCore.ExpandSdrColorEligible(m)&&!FilmBorderEncodingCore.ExpandSourceGpu601Eligible(m,s,false))return false;
            return RouteReasonForSource(m,c,s,frame,resize,input,true)=="";
        }
        internal static string RouteReasonForSource(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s,CinematicFramePlan frame,ResizePlan resize,string input,bool expandPicture=false)
        {
            if(m==null||!m.HasVideo||frame==null||resize==null)return "media/geometry pending";
            string mode=Get(s,"FG_MODE");bool h264=mode=="H264",av1=mode=="AV1";
            if((mode!="HEVC"&&!h264&&!av1)||SharedGrainCore.Engine(s)!="PROCEDURAL")return "existing encoder/grain route";
            if(PixelGrainStrengthCore.Read(s)!=100)return "partial pixel-grain blend graph retained";
            if(c==null||!c.Ready||!(av1?c.Av1Available:h264?c.H264Available:c.HevcAvailable)||string.IsNullOrEmpty(c.GpuName)||c.GpuName.IndexOf("NVIDIA",StringComparison.OrdinalIgnoreCase)<0)
                return "NVENC capability pending/unavailable";
            bool av1Grade=ColorGrade.Parse(Get(s,ColorGrade.StateKey)).IsActive;
            // HDR-to-SDR qualifies the LUT against the converted SDR signal below.
            // HDR Preserve still retains its original 10-bit grain graph.
            if(av1&&((Get(s,"FG_COLOR_ENABLED")=="1"&&!av1Grade)||PreprocessingCore.Enabled(s)||(Get(s,"FG_FPS_MODE")=="AUTO"&&Get(s,"FG_SVP_INTERPOLATE")!="1")||(Get(s,"FG_SFE_ENGINES")!=""&&Get(s,"FG_SFE_ENGINES")!="0")))return "existing AV1 IVF processing graph retained";
            bool converted=m.IsHdr&&HdrColorProcessingCore.NvencToSdr(m,s);
            if(m.IsHdr&&(!converted||!G06cHdrCore.SourceEligible(m)||!c.VulkanP010CudaHevcAvailable))return "HDR grain/HDR-to-SDR graph retained";
            bool interpolate=Get(s,"FG_SVP_INTERPOLATE")=="1";
            bool fruc=interpolate&&Get(s,"FG_INTERPOLATION_ENGINE")=="FRUC";
            if(m.IsInterlaced||(interpolate&&!fruc))return "field/interpolation graph retained";
            if(av1&&fruc&&!Av1RouteOptimizationCore.DigitalFrucEncodeSource(m,s,0,frame,resize))return "existing AV1 FRUC workfile route retained";
            // New routes reuse the measured P010 Vulkan/CUDA capability and the
            // existing S4 P010->NV12 H.264 encoder boundary. Preserve old G05d admission.
            if((av1||h264||fruc)&&!c.VulkanP010CudaHevcAvailable)return "Vulkan P010/CUDA capability pending/unavailable";
            if((Get(s,"FG_GPU_DECODE")=="1"||Get(s,"FG_HWD_BACKEND")!="")&&(!c.VulkanP010CudaHevcAvailable||!HardwareDecodeEligible(m,s,input)))return "hardware decode graph retained";
            string border=Get(s,"FG_FILM_BORDER_MODE");
            bool standaloneCrop=av1&&StandaloneAv1Crop(s,frame,resize);
            if((border!=""&&border!="OFF"&&!expandPicture)||(!av1&&Get(s,"FG_SUBTITLE")=="1"&&!(expandPicture&&(FilmBorderEncodingCore.SdrSubtitleSignal(m)||FilmBorderEncodingCore.ExpandSourceGpu601Eligible(m,s,false)))&&!FilmBorderEncodingCore.OrdinarySourceGpu601SubtitleEligible(m,c,s,frame,resize))||(!string.IsNullOrEmpty(frame.Filter)&&!standaloneCrop&&!StandaloneAv1Bars(s,frame,resize)))
                return "post-grain processing graph retained";
            int lutStrength;bool lutOff=int.TryParse(Get(s,"FG_LUT_STRENGTH"),out lutStrength)&&lutStrength==0;
            string lut=Get(s,"FG_LUT_PATH");
            bool grade=ColorGrade.Parse(Get(s,ColorGrade.StateKey)).IsActive;
            if((!lutOff&&!string.IsNullOrWhiteSpace(lut))||grade){
                if(!LutEligibleForState(converted?SdrMedia(m):m,c,s)||(!lutOff&&lut!=""&&!File.Exists(lut))||Get(s,"FG_COLOR_ENABLED")=="1"&&!grade)
                    return "LUT/color-grade graph retained";
            }
            int w=resize.Enabled?resize.Width:standaloneCrop?frame.ActiveWidth:m.Width,h=resize.Enabled?resize.Height:standaloneCrop?frame.ActiveHeight:m.Height;
            if(w<4||h<4||((w|h)&1)!=0)return "P010 plane dimensions incompatible";
            // No gate on source codec/depth, SAR, fps, range, matrix or missing tags.
            return "";
        }
        internal static MediaProbeInfo SdrMedia(MediaProbeInfo source)
        {
            var m=G04cLutCore.HdrSdrLutMedia();m.Width=source.Width;m.Height=source.Height;return m;
        }
        // Missing tags have the same BT.709 TV interpretation as the validated LUT
        // path. DefaultSignal is applied before any conversion or interpolation.
        // Full-range BT.709 uses the same existing 8-bit quantization, with
        // the full-range shader coefficients and explicit output range. Non-709
        // and contradictory legacy range/format remain on the existing graph.
        internal static bool LutEligible(MediaProbeInfo m,HardwareCapabilitySnapshot c)
        {
            return c!=null&&c.VulkanP010CudaHevcAvailable&&G04cLutCore.MediaEligible(m);
        }
        // R16c: only HEVC ordinary/Expand GPU LUT + Digital Grain uses this source-domain extension.
        // Do not widen AV1/H264/FRUC/Grade or explicit CPU LUT paths.
        internal static bool LutEligibleForState(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s)
        {
            string canonical;
            return LutEligible(m,c)||(c!=null&&c.VulkanP010CudaHevcAvailable&&
                G04cLutCore.Standalone601MediaEligible(m)&&Get(s,"FG_MODE")=="HEVC"&&
                Get(s,"FG_SVP_INTERPOLATE")!="1"&&Get(s,"FG_COLOR_ENABLED")!="1"&&
                !ColorGrade.Parse(Get(s,ColorGrade.StateKey)).IsActive&&Get(s,ColorGradeCore.OriginalLutKey)==""&&
                G04cLutCore.WantsGpu(s)&&!String.IsNullOrWhiteSpace(Get(s,"FG_LUT_PATH"))&&Get(s,"FG_LUT_STRENGTH")!="0"&&
                G04cLutCore.TryCanonicalCube(Get(s,"FG_LUT_PATH"),100,out canonical));
        }
        private static bool Missing(string v){return string.IsNullOrEmpty(v)||v=="unknown"||v=="unspecified";}
        private static bool FullRange(MediaProbeInfo m)
        {return m.ColorRange=="pc"||m.ColorRange=="jpeg"||(Missing(m.ColorRange)&&(m.PixelFormat??"").StartsWith("yuvj",StringComparison.Ordinal));}
        // Default only absent fields, never rewrite a valid BT.601/BT.2020/etc. tag.
        internal static string DefaultSignal(MediaProbeInfo m)
        {
            if(m==null||m.IsHdr)return "";
            var fields=new List<string>();
            if(Missing(m.ColorRange))fields.Add("range="+(FullRange(m)?"full":"limited"));
            if(Missing(m.ColorPrimaries))fields.Add("color_primaries=bt709");
            if(Missing(m.ColorTransfer))fields.Add("color_trc=bt709");
            if(Missing(m.ColorSpace))fields.Add("colorspace=bt709");
            return fields.Count==0?"":"setparams="+string.Join(":",fields.ToArray())+",";
        }
        internal static string Shader(MediaProbeInfo m,int w,int h,int strength)
        {
            bool full=FullRange(m);
            string weights;
            switch(m.ColorSpace)
            {
                case "smpte170m": case "bt470bg": weights="0.299,0.587,0.114";break;
                case "bt2020nc": case "bt2020c": weights="0.2627,0.6780,0.0593";break;
                case "smpte240m": weights="0.212,0.701,0.087";break;
                case "fcc": weights="0.30,0.59,0.11";break;
                case "bt709": weights="0.2126,0.7152,0.0722";break;
                default: weights="0.2126,0.7152,0.0722";break;
            }
            int pw=(((w*4+2)/3)+1)&~1,ph=(((h*4+2)/3)+1)&~1;
            return Template.Replace("@PW@",pw.ToString(CultureInfo.InvariantCulture)).Replace("@PH@",ph.ToString(CultureInfo.InvariantCulture))
                .Replace("@W@",w.ToString(CultureInfo.InvariantCulture)).Replace("@H@",h.ToString(CultureInfo.InvariantCulture))
                .Replace("@SPAN@",full?"255.0":"219.0").Replace("@BLACK@",full?"0.0":"16.0")
                .Replace("@WEIGHTS@",weights).Replace("@STRENGTH@",(Math.Max(10,Math.Min(100,strength))/100.0).ToString("0.00",CultureInfo.InvariantCulture));
        }
        internal static string Graph(string prefix,string simpleName,bool direct)
        {
            if(string.IsNullOrEmpty(simpleName)||!System.Text.RegularExpressions.Regex.IsMatch(simpleName,@"^__FGS_G05D_[0-9a-f]{32}\.hook$"))
                throw new ArgumentException("G05d requires staged relative hook filename.");
            return "[0:v:0]"+prefix+"format=yuv420p,hwupload,libplacebo=format=p010le:peak_detect=0:dithering=none:custom_shader_path="+simpleName+
                (direct?G04cLutCore.Direct:G04cLutCore.Download)+"[vout]";
        }
        internal static string ExpandPicture(string prefix,string simpleName)
        {
            string graph=Graph(prefix,simpleName,true),tail=G04cLutCore.Direct+"[vout]";
            if(!graph.EndsWith(tail,StringComparison.Ordinal))throw new InvalidOperationException("G05d Vulkan picture boundary changed.");
            return graph.Substring(0,graph.Length-tail.Length)+"[fgsfilm_gpu_video]";
        }
        internal static string ExpandLutPicture(string existing,string simpleName)
        {
            string graph=LutGraph(existing,simpleName,true,false);
            string tail=G04cLutCore.Direct+"[vout]";
            if(!graph.EndsWith(tail,StringComparison.Ordinal))throw new InvalidOperationException("G05d LUT Vulkan picture boundary changed.");
            // Preserve the original source clock, exactly as the existing no-grain Expand LUT graph.
            graph=graph.Substring(0,graph.Length-tail.Length).Replace(",setpts=PTS-STARTPTS,",",");
            return graph+"[fgsfilm_gpu_video]";
        }
        internal static string EncoderGraph(string prefix,string simpleName,bool h264)
        {
            string graph=Graph(prefix,simpleName,true);
            return h264?graph.Substring(0,graph.Length-6)+",scale_cuda=format=nv12[vout]":graph;
        }
        internal static string LutGraph(string existing,string simpleName,bool direct,bool h264)
        {
            const string boundary="[procbase];[procbase]split=4[seed][masksrc][base][blacksrc];";
            int at=existing.IndexOf(boundary,StringComparison.Ordinal);
            if(at<0||at!=existing.LastIndexOf(boundary,StringComparison.Ordinal))
                throw new InvalidOperationException("G05d LUT grain boundary changed");
            string prefix=existing.Substring(0,at);
            if(!prefix.StartsWith("[0:v:0]",StringComparison.Ordinal)||!prefix.Contains("lut3d=")||!prefix.EndsWith(",format=yuv420p",StringComparison.Ordinal))
                throw new InvalidOperationException("G05d expected existing CPU LUT/8-bit boundary");
            string graph=Graph("",simpleName,direct);
            const string start="[0:v:0]format=yuv420p";
            graph=prefix+graph.Substring(start.Length);
            return direct&&h264?graph.Substring(0,graph.Length-6)+",scale_cuda=format=nv12[vout]":graph;
        }
        internal static string Av1Graph(string prefix,string simpleName,bool direct,string crop)
        {
            string graph=Graph(prefix,simpleName,direct);
            return string.IsNullOrEmpty(crop)?graph:graph.Insert("[0:v:0]".Length+prefix.Length+"format=yuv420p".Length,crop);
        }
        internal static string Av1LutGraph(string existing,string simpleName,bool direct)
        {return Av1LutGraphWithCrop(existing,simpleName,direct,"");}
        internal static string Av1LutGraphWithCrop(string existing,string simpleName,bool direct,string crop)
        {
            const string boundary="[baseout];[baseout]split=4[seed][masksrc][base][blacksrc];";
            int at=existing.IndexOf(boundary,StringComparison.Ordinal);
            if(at<0||at!=existing.LastIndexOf(boundary,StringComparison.Ordinal))throw new InvalidOperationException("AV1 Digital Grain LUT boundary changed");
            string prefix=existing.Substring(0,at);
            if(!prefix.StartsWith("[0:v:0]",StringComparison.Ordinal)||!prefix.Contains("lut3d=")||!prefix.EndsWith(",format=yuv420p"+crop,StringComparison.Ordinal))throw new InvalidOperationException("AV1 Digital Grain expected existing CPU LUT/8-bit/crop boundary");
            return prefix+Graph("",simpleName,direct).Substring("[0:v:0]format=yuv420p".Length);
        }
        internal static bool IsEncoderGraph(string graph)
        {
            return graph.Contains(":custom_shader_path=__FGS_G05D_")&&
                (graph.EndsWith(G04cLutCore.Direct+"[vout]",StringComparison.Ordinal)||
                 graph.EndsWith(G04cLutCore.Direct+",setpts=PTS-STARTPTS[vout]",StringComparison.Ordinal)||
                 graph.EndsWith(G04cLutCore.Direct+",scale_cuda=format=nv12[vout]",StringComparison.Ordinal));
        }
        private const string Template=@"//!HOOK MAIN
//!BIND HOOKED
//!SAVE DG_SEED
//!WIDTH @PW@
//!HEIGHT @PH@
//!COMPONENTS 1
//!DESC G05a uniform temporal noise
uint dg_hash(uint x) {
    x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; x ^= x >> 16;
    return x;
}
vec4 hook() {
    uvec2 p = uvec2(gl_FragCoord.xy);
    uint r = dg_hash(p.x + p.y * uint(@PW@) + uint(frame) * 0x9e3779b9u);
    return vec4(float(78u + r % 100u)/255.0, 0.0, 0.0, 1.0);
}

//!HOOK MAIN
//!BIND DG_SEED
//!SAVE DG_DEFLATE
//!WIDTH @PW@
//!HEIGHT @PH@
//!COMPONENTS 1
//!DESC G05a deflate threshold 15
float dg_read(ivec2 p) {
    ivec2 s = ivec2(DG_SEED_size);
    if (p.x < 0) p.x = 1;
    if (p.x >= s.x) p.x = s.x-2;
    p.y = clamp(p.y, 0, s.y-1);
    return floor(texelFetch(DG_SEED_raw,p,0).r*DG_SEED_mul*255.0+0.5);
}
vec4 hook() {
    ivec2 p=ivec2(gl_FragCoord.xy); float c=dg_read(p), sum=0.0;
    for(int j=-1;j<=1;j++) for(int i=-1;i<=1;i++) if(i!=0 || j!=0) sum+=dg_read(p+ivec2(i,j));
    float v=max(min(floor(sum/8.0),c),max(c-15.0,0.0));
    return vec4(v/255.0,0.0,0.0,1.0);
}

//!HOOK MAIN
//!BIND DG_DEFLATE
//!SAVE DG_CONTRAST
//!WIDTH @PW@
//!HEIGHT @PH@
//!COMPONENTS 1
//!DESC G05a dilation threshold 10 and contrast 3
float dg_read(ivec2 p) {
    ivec2 s = ivec2(DG_DEFLATE_size);
    if(p.x<0) p.x=1;
    if(p.x>=s.x) p.x=s.x-2;
    p.y=clamp(p.y,0,s.y-1);
    return floor(texelFetch(DG_DEFLATE_raw,p,0).r*DG_DEFLATE_mul*255.0+0.5);
}
vec4 hook() {
    ivec2 p=ivec2(gl_FragCoord.xy); float c=dg_read(p),v=c;
    for(int j=-1;j<=1;j++) for(int i=-1;i<=1;i++) v=max(v,dg_read(p+ivec2(i,j)));
    v=min(v,min(c+10.0,255.0));
    v=clamp(floor(3.0*(v-127.5)+127.5),0.0,255.0);
    return vec4(v/255.0,0.0,0.0,1.0);
}

//!HOOK MAIN
//!BIND DG_CONTRAST
//!SAVE DG_HORIZ
//!WIDTH @W@
//!HEIGHT @PH@
//!COMPONENTS 1
//!DESC G05a horizontal cubic downsample
float dg_cubic(float x) {
    x=abs(x); const float c=0.6;
    if(x<1.0) return (2.0-c)*x*x*x+(c-3.0)*x*x+1.0;
    if(x<2.0) return -c*x*x*x+5.0*c*x*x-8.0*c*x+4.0*c;
    return 0.0;
}
vec4 hook() {
    ivec2 p=ivec2(gl_FragCoord.xy); float scale=float(@PW@)/float(@W@);
    float sx=(float(p.x)+0.5)*scale-0.5; int base=int(floor(sx));
    float sum=0.0, weight=0.0;
    for(int i=-3;i<=3;i++) {int x=base+i; float k=dg_cubic((float(x)-sx)/scale); sum+=k*texelFetch(DG_CONTRAST_raw,ivec2(clamp(x,0,@PW@-1),clamp(p.y,0,@PH@-1)),0).r*DG_CONTRAST_mul; weight+=k;}
    // Keep intermediate in range; exact swscale fixed-point coefficients are not reproduced.
    return vec4(clamp(sum/max(weight,0.0001),0.0,1.0),0.0,0.0,1.0);
}

//!HOOK MAIN
//!BIND HOOKED
//!BIND DG_HORIZ
//!DESC G05a vertical cubic and FGS preview strength mask
float dg_cubic(float x) {
    x=abs(x); const float c=0.6;
    if(x<1.0) return (2.0-c)*x*x*x+(c-3.0)*x*x+1.0;
    if(x<2.0) return -c*x*x*x+5.0*c*x*x-8.0*c*x+4.0*c;
    return 0.0;
}
vec4 hook() {
    ivec2 p=ivec2(floor(HOOKED_pos*HOOKED_size)); p=clamp(p,ivec2(0),ivec2(@W@-1,@H@-1));
    float scale=float(@PH@)/float(@H@); float sy=(float(p.y)+0.5)*scale-0.5; int base=int(floor(sy));
    float sum=0.0, weight=0.0;
    for(int i=-3;i<=3;i++) {int y=base+i; float k=dg_cubic((float(y)-sy)/scale); sum+=k*texelFetch(DG_HORIZ_raw,ivec2(p.x,clamp(y,0,@PH@-1)),0).r*DG_HORIZ_mul; weight+=k;}
    float n=floor(clamp(sum/max(weight,0.0001),0.0,1.0)*255.0+0.5);
    vec4 color=HOOKED_tex(HOOKED_pos);
    float maskY=clamp(floor(dot(color.rgb,vec3(@WEIGHTS@))*@SPAN@+@BLACK@+0.5),0.0,255.0);
    float mask=clamp(floor(@STRENGTH@*(182.0-abs(75.0-maskY))+0.0001),0.0,255.0);
    float alpha8=255.0-floor(n*mask/255.0);
    // CPU alphamerge auto_scale converts limited-range YUV into full-range gray.
    // Preserve the existing full-range case; apply the verified TV mapping otherwise.
    alpha8 = floor(clamp((alpha8-@BLACK@)*255.0/@SPAN@,0.0,255.0)+0.5);
    color.rgb*=alpha8/255.0;
    return color;
}
";
    }

    internal static class FilmBorderEncodingCore
    {
        internal sealed class Plan
        {
            internal string Path;
            internal double FocusX=0.5,FocusY=0.5,Zoom=1;
            internal bool Dynamic;
            internal bool Classic;
            internal bool User;
            internal int ApertureWidth1080=1680,ApertureHeight1080;
            internal string FileSuffix = "";
            internal string MoveX=FilmBorderMotionCore.MoveX,MoveY=FilmBorderMotionCore.MoveY;
            internal string HdrTransfer = "";
            internal bool SdrFromHdr,SdrAiOverlay;
            internal bool R18Av1;
            internal bool Av1Plate;
            internal bool HdrFullRange;
            internal bool SdrAiFullRangeOutput;
            internal bool GpuSdr;
            internal bool GpuH264;
            internal string GpuRaw;
            internal bool GpuUseLegacy4k;
            internal bool GpuClockGated,GpuSourceClockTexture;
            internal int GpuInputIndex;
            internal int GpuWidth, GpuHeight, GpuContentX, GpuContentY, GpuContentWidth, GpuContentHeight;
            internal int GpuCropX, GpuCropY;
            internal bool GpuSquareOutput;
            internal int ExpandThickness,ExpandSarNum=1,ExpandSarDen=1;
            internal bool ExpandFullRange;
            internal string ExpandSdrSignal="";
            internal bool ExpandSdr601;
            internal string ExpandPrimaries="bt709",ExpandTransfer="bt709",ExpandMatrix="bt709";
            internal FilmBorderExpandGeometry ExpandGeometry;
            internal bool ExpandGpu,ExpandIndependentClock,ExpandBobReclock;
            internal string ExpandTexture;
        }

        private static string Read(IDictionary<string,string> state,string key)
        {
            string value;
            return state != null && state.TryGetValue(key,out value) ? (value ?? "") : "";
        }

        // Imported names are readable; GUIDs remain internal identifiers.
        internal static string OutputFileSuffix(string styleId,bool dynamic,string userName)
        {
            if (string.IsNullOrEmpty(styleId) || styleId=="OFF") return "";
            string motion=dynamic?"D":"S";
            if (styleId=="DARK") return "_FILM35"+motion;
            if (styleId=="CLASSIC") return "_FILMCLASSIC35"+motion;
            if (styleId.StartsWith("USER_",StringComparison.Ordinal) && styleId.Length==37 &&
                System.Text.RegularExpressions.Regex.IsMatch(styleId.Substring(5),@"\A[0-9A-F]{32}\z"))
            {
                string token=FilmBorderCatalogCore.SafeUserFileToken(userName);
                if(token.Length==0)
                    throw new InvalidDataException("自定义边框缺少有效名称，请重新导入。");
                return "_FILMUSER_"+token+"_"+motion;
            }
            throw new InvalidDataException("Unknown film border filename style: "+styleId);
        }

        // Only the ordinary Overlay route is opened here. Interpolation, fields and
        // expanded HDR-to-SDR composition retain their independent validation gates.
        internal static bool CanHdrSdrOverlay(MediaProbeInfo media,bool interpolating,int thickness)
        {return media!=null && media.IsHdr && !media.IsInterlaced && !interpolating && thickness==0;}

        internal static bool CanHdrSdrExpand(MediaProbeInfo media,bool interpolating,int thickness,bool hevc,bool unsupportedGrain)
        {return thickness>0 && hevc && !unsupportedGrain && CanHdrSdrOverlay(media,interpolating,0) &&
            media.ColorPrimaries=="bt2020" && media.ColorSpace=="bt2020nc" &&
            (media.ColorRange=="tv"||media.ColorRange=="pc") &&
            (media.ColorTransfer=="smpte2084"||media.ColorTransfer=="arib-std-b67");}

        // Full-range Classic Overlay retains its independently qualified no-grain contract.
        // Expand has a separate processed-picture admission (R15b).
        internal static bool CanFullRangeHdrOverlay(MediaProbeInfo media,bool interpolating,int thickness,bool hevc,bool grain)
        {return media!=null && media.IsHdr && media.ColorRange=="pc" &&
            media.ColorPrimaries=="bt2020" && media.ColorSpace=="bt2020nc" &&
            (media.ColorTransfer=="smpte2084" || media.ColorTransfer=="arib-std-b67") &&
            !media.IsInterlaced && !interpolating && thickness==0 && hevc && !grain;}

        private static bool ExpandTag(string value,string expected)
        {return string.IsNullOrEmpty(value)||value=="unknown"||value=="unspecified"||value==expected;}
        internal static bool ExpandSdrColorEligible(MediaProbeInfo media)
        {
            return media!=null&&!media.IsHdr&&ExpandTag(media.ColorSpace,"bt709")&&
                ExpandTag(media.ColorTransfer,"bt709")&&ExpandTag(media.ColorPrimaries,"bt709")&&
                (ExpandTag(media.ColorRange,"tv")||media.ColorRange=="pc")&&
                (!(media.PixelFormat??"").StartsWith("yuvj",StringComparison.Ordinal)||G04cLutCore.RangeCode(media)=="pc");
        }

        internal static bool SdrSubtitleSignal(MediaProbeInfo media)
        {return ExpandSdrColorEligible(media)&&G04cLutCore.RangeCode(media)=="tv";}

        // BT.601 artwork is converted to the actual source signal, not a BT.709 relabel.
        internal static bool ExpandSdr601ColorEligible(MediaProbeInfo media)
        {
            if(media==null || media.IsHdr || (media.ColorSpace!="smpte170m" && media.ColorSpace!="bt470bg"))return false;
            string p=EffectiveExpandTag(media.ColorPrimaries),t=EffectiveExpandTag(media.ColorTransfer);
            return (p=="bt709"||p=="smpte170m"||p=="bt470bg"||p=="bt470m") && (t=="bt709"||t=="smpte170m"||t=="bt470bg"||t=="bt470m") &&
                (ExpandTag(media.ColorRange,"tv")||media.ColorRange=="pc") &&
                (!(media.PixelFormat??"").StartsWith("yuvj",StringComparison.Ordinal)||G04cLutCore.RangeCode(media)=="pc");
        }
        private static string EffectiveExpandTag(string tag)
        {return ExpandTag(tag,"bt709")?"bt709":tag;}
        private static bool ExpandGeometryPicture(IDictionary<string,string> state)
        {return !SharedGrainCore.IsEnabled(state)&&!PreprocessingCore.Enabled(state)&&
            Read(state,"FG_COLOR_ENABLED")!="1"&&!ColorGrade.Parse(Read(state,ColorGrade.StateKey)).IsActive&&
            (String.IsNullOrWhiteSpace(Read(state,"FG_LUT_PATH"))||Read(state,"FG_LUT_STRENGTH")=="0")&&Read(state,"FG_SUBTITLE")!="1";}

        // CPU LUT operates on full-range RGB in the actual source matrix, not a retagged BT.709 picture.
        internal static MediaProbeInfo ExpandSourceSignal(MediaProbeInfo media)
        {return new MediaProbeInfo{ColorSpace=EffectiveExpandTag(media.ColorSpace),
            ColorPrimaries=EffectiveExpandTag(media.ColorPrimaries),ColorTransfer=EffectiveExpandTag(media.ColorTransfer),
            ColorRange=G04cLutCore.RangeCode(media)};}

        internal static bool ExpandPreparedGrade(IDictionary<string,string> state)
        {return !ColorGrade.Parse(Read(state,ColorGrade.StateKey)).IsActive ||
            (state.ContainsKey(ColorGradeCore.OriginalLutKey)&&Read(state,"FG_LUT_STRENGTH")=="100");}

        internal static bool ExpandPcCpuDigitalEligible(MediaProbeInfo media,IDictionary<string,string> state,bool interpolating)
        {
            return media!=null&&!media.IsHdr&&!media.IsInterlaced&&!interpolating&&Read(state,"FG_MODE")=="HEVC"&&
                ExpandSdrColorEligible(media)&&G04cLutCore.RangeCode(media)=="pc"&&SharedGrainCore.IsEnabled(state)&&
                SharedGrainCore.Engine(state)=="PROCEDURAL"&&PixelGrainStrengthCore.Read(state)==100&&
                !PreprocessingCore.Enabled(state)&&Read(state,"FG_COLOR_ENABLED")!="1"&&ExpandPreparedGrade(state)&&
                Read(state,"FG_SUBTITLE")!="1"&&Read(state,"FG_LUT_PROCESSING_MODE")=="CPU"&&
                !String.IsNullOrWhiteSpace(Read(state,"FG_LUT_PATH"))&&Read(state,"FG_LUT_STRENGTH")!="0";
        }

        internal static bool ExpandSourceCpuPlateEligible(MediaProbeInfo media,IDictionary<string,string> state,bool interpolating)
        {
            return media!=null&&!media.IsHdr&&!media.IsInterlaced&&!interpolating&&Read(state,"FG_MODE")=="HEVC"&&
                ExpandSdrColorEligible(media)&&G04cLutCore.RangeCode(media)=="pc"&&SharedGrainCore.IsEnabled(state)&&
                SharedGrainCore.Engine(state)=="NATIVE"&&PixelGrainStrengthCore.Read(state)==100&&
                !PreprocessingCore.Enabled(state)&&Read(state,"FG_COLOR_ENABLED")!="1"&&ExpandPreparedGrade(state)&&
                Read(state,"FG_SUBTITLE")!="1"&&Read(state,"FG_LUT_PROCESSING_MODE")=="CPU"&&
                !String.IsNullOrWhiteSpace(Read(state,"FG_LUT_PATH"))&&Read(state,"FG_LUT_STRENGTH")!="0";
        }

        // R16b: the accepted source-domain GPU LUT feeds the existing P010
        // region compositor, optionally after the ordinary code-domain Plate blend.
        internal static bool ExpandSourceGpu601Eligible(MediaProbeInfo media,IDictionary<string,string> state,bool interpolating)
        {
            return G04cLutCore.Standalone601MediaEligible(media)&&!interpolating&&Read(state,"FG_MODE")=="HEVC"&&
                (!SharedGrainCore.IsEnabled(state)||(SharedGrainCore.Engine(state)=="NATIVE"||SharedGrainCore.Engine(state)=="PROCEDURAL")&&PixelGrainStrengthCore.Read(state)==100)&&
                !PreprocessingCore.Enabled(state)&&Read(state,"FG_COLOR_ENABLED")!="1"&&
                !ColorGrade.Parse(Read(state,ColorGrade.StateKey)).IsActive&&Read(state,ColorGradeCore.OriginalLutKey)==""&&
                G04cLutCore.WantsGpu(state)&&
                !String.IsNullOrWhiteSpace(Read(state,"FG_LUT_PATH"))&&Read(state,"FG_LUT_STRENGTH")!="0";
        }

        internal static bool OrdinarySourceGpu601SubtitleEligible(MediaProbeInfo media,HardwareCapabilitySnapshot caps,IDictionary<string,string> state,CinematicFramePlan frame,ResizePlan resize)
        {
            if(caps==null||!caps.Ready||!caps.HevcAvailable||!caps.VulkanP010CudaHevcAvailable||string.IsNullOrEmpty(caps.GpuName)||!caps.GpuName.StartsWith("NVIDIA ",StringComparison.OrdinalIgnoreCase)||frame==null||resize==null||resize.Enabled||
                frame.Filter.Length!=0||frame.CinematicBars||!ExpandSourceGpu601Eligible(media,state,Read(state,"FG_SVP_INTERPOLATE")=="1")||
                Read(state,"FG_SUBTITLE")!="1"||Read(state,"FG_GPU_DECODE")=="1"||Read(state,"FG_HWD_BACKEND")!=""||
                (Read(state,"FG_FILM_BORDER_MODE")!=""&&Read(state,"FG_FILM_BORDER_MODE")!="OFF")||
                (Read(state,"FG_FPS_MODE")!="SOURCE"&&Read(state,"FG_FPS_MODE")!="KEEP"))return false;
            string canonical;
            return G04cLutCore.TryCanonicalCube(Read(state,"FG_LUT_PATH"),100,out canonical);
        }

        internal static bool ExpandSourceCpuLutEligible(MediaProbeInfo media,IDictionary<string,string> state,bool interpolating)
        {
            if(media==null||media.IsHdr||interpolating||Read(state,"FG_MODE")!="HEVC"||
                SharedGrainCore.IsEnabled(state)||PreprocessingCore.Enabled(state)||Read(state,"FG_COLOR_ENABLED")=="1"||
                Read(state,"FG_SUBTITLE")=="1"||Read(state,"FG_LUT_PROCESSING_MODE")!="CPU"||
                String.IsNullOrWhiteSpace(Read(state,"FG_LUT_PATH"))||Read(state,"FG_LUT_STRENGTH")=="0")return false;
            bool sdr601=ExpandSdr601ColorEligible(media);
            // A composed Color Grade cube currently assumes BT.709 for SDR. Do not apply it to 601.
            if(sdr601)return !ColorGrade.Parse(Read(state,ColorGrade.StateKey)).IsActive;
            return ExpandSdrColorEligible(media)&&G04cLutCore.RangeCode(media)=="pc"&&!media.IsInterlaced&&ExpandPreparedGrade(state);
        }

        internal static bool CanFullRangeHdrExpand(MediaProbeInfo media,bool interpolating,int thickness,bool hevc,bool unsupportedGrain)
        {return thickness>0&&!unsupportedGrain&&CanFullRangeHdrOverlay(media,interpolating,0,hevc,false);}

        private static bool ExpandDigitalPlainEffects(IDictionary<string,string> state)
        {return SharedGrainCore.Engine(state)=="PROCEDURAL"&&PixelGrainStrengthCore.Read(state)==100&&
            !PreprocessingCore.Enabled(state)&&Read(state,"FG_COLOR_ENABLED")!="1"&&!ColorGrade.Parse(Read(state,ColorGrade.StateKey)).IsActive&&
            (String.IsNullOrWhiteSpace(Read(state,"FG_LUT_PATH"))||Read(state,"FG_LUT_STRENGTH")=="0")&&Read(state,"FG_SUBTITLE")!="1";}

        private static bool ExpandHdrPreservePcPicture(IDictionary<string,string> state)
        {return !PreprocessingCore.Enabled(state)&&Read(state,"FG_SUBTITLE")!="1"&&
            (!SharedGrainCore.IsEnabled(state)||((SharedGrainCore.Engine(state)=="PROCEDURAL"||SharedGrainCore.Engine(state)=="NATIVE")&&PixelGrainStrengthCore.Read(state)==100));}

        private static bool ExpandHdrSdrPicture(IDictionary<string,string> state)
        {
            if(PreprocessingCore.Enabled(state)||(SharedGrainCore.IsEnabled(state)&&Read(state,"FG_SUBTITLE")=="1"))return false;
            bool lut=!(String.IsNullOrWhiteSpace(Read(state,"FG_LUT_PATH"))||Read(state,"FG_LUT_STRENGTH")=="0");
            if(!SharedGrainCore.IsEnabled(state))return !lut||Read(state,"FG_LUT_PROCESSING_MODE")=="CPU"||ExpandHdrSdrNormalizedLut(state);
            bool mixed=lut||Read(state,"FG_COLOR_ENABLED")=="1"||ColorGrade.Parse(Read(state,ColorGrade.StateKey)).IsActive;
            if(SharedGrainCore.Engine(state)=="PROCEDURAL")return PixelGrainStrengthCore.Read(state)==100&&
                Read(state,"FG_COLOR_ENABLED")!="1"&&ExpandPreparedGrade(state)&&(!lut||Read(state,"FG_LUT_PROCESSING_MODE")=="CPU"||G04cLutCore.WantsGpu(state));
            if(SharedGrainCore.Engine(state)!="NATIVE")return false;
            if(!mixed)return true; // Keep the previously admitted geometry path intact.
            // CPU LUT or a qualified output-domain normalized LUT, including the prepared BT.709 grade.
            return !lut||Read(state,"FG_LUT_PROCESSING_MODE")=="CPU"||ExpandHdrSdrNormalizedLut(state);
        }

        private static bool ExpandHdrSdrNormalizedLut(IDictionary<string,string> state)
        {return G04cLutCore.WantsGpu(state)&&Read(state,"FG_COLOR_ENABLED")!="1"&&
            ExpandPreparedGrade(state)&&(Read(state,"FG_SUBTITLE")!="1"||
                (!SharedGrainCore.IsEnabled(state)&&Read(state,"FG_MODE")=="HEVC"));}

        // R27 uses the already converted SDR picture, not the original HDR code domain.
        // Keep the no-resize/no-extra-effects contract of R26 and the existing Expand geometry rules.
        internal static bool HdrSdrAiPlateExpandPicture(MediaProbeInfo media,IDictionary<string,string> state,bool interpolating,bool allowInterpolatedGpu)
        {
            return interpolating&&allowInterpolatedGpu&&G06cHdrCore.SourceEligible(media)&&
                CanHdrSdrExpand(media,false,1,Read(state,"FG_MODE")=="HEVC",false)&&
                HdrColorProcessingCore.NvencToSdr(media,state)&&NvencInterpolationCore.Enabled(state)&&
                Read(state,"FG_INTERPOLATION_ENGINE")=="NVENC_AI"&&SharedGrainCore.IsEnabled(state)&&
                SharedGrainCore.Engine(state)=="NATIVE"&&PixelGrainStrengthCore.Read(state)==100&&
                !ResizeCore.Enabled(state)&&Read(state,"FG_CINEMATIC_FRAME")!="1"&&!PreprocessingCore.Enabled(state)&&
                Read(state,"FG_COLOR_ENABLED")!="1"&&!ColorGrade.Parse(Read(state,ColorGrade.StateKey)).IsActive&&
                !String.IsNullOrWhiteSpace(Read(state,"FG_LUT_PATH"))&&Read(state,"FG_LUT_STRENGTH")!="0"&&
                G04cLutCore.WantsGpu(state)&&Read(state,"FG_SUBTITLE")!="1";
        }

        internal const string TemporalExpandRequirement =
            "Temporal Expand Canvas requires HEVC NVENC: BT.709 TV SDR no-grain supported producers or plain Grain Plate with SVP/NVEncC AI/automatic bob; BT.601 TV SDR no-grain automatic bob and supported effects; or limited-range PQ/HLG HDR Preserve with high-depth OpenSVPFlow or 10-bit NVEncC AI and plain Grain Plate; or HDR-to-SDR NVEncC AI with GPU Normalized LUT and Grain Plate.";

        // Reuse the SDR bob/SVP picture and the HDR high-depth SVP picture with the same Plate and Expand clock.
        internal static bool ExpandTemporalPlateEligible(MediaProbeInfo media,IDictionary<string,string> state,bool interpolating,bool allowInterpolatedGpu,bool hdrPreserve)
        {
            if(!hdrPreserve&&HdrSdrAiPlateExpandPicture(media,state,interpolating,allowInterpolatedGpu))return true;
            if(media==null||Read(state,"FG_MODE")!="HEVC"||!SharedGrainCore.IsEnabled(state)||
                SharedGrainCore.Engine(state)!="NATIVE"||PixelGrainStrengthCore.Read(state)!=100||
                ResizeCore.Enabled(state)||Read(state,"FG_CINEMATIC_FRAME")=="1"||
                PreprocessingCore.Enabled(state)||Read(state,"FG_COLOR_ENABLED")=="1"||
                ColorGrade.Parse(Read(state,ColorGrade.StateKey)).IsActive||
                (!String.IsNullOrWhiteSpace(Read(state,"FG_LUT_PATH"))&&Read(state,"FG_LUT_STRENGTH")!="0")||
                Read(state,"FG_SUBTITLE")=="1")return false;
            string engine=Read(state,"FG_INTERPOLATION_ENGINE");
            if(media.IsHdr)
            {
                if(!hdrPreserve||media.ColorRange!="tv"||!interpolating||!allowInterpolatedGpu)return false;
                if(engine=="NVENC_AI")return NvencInterpolationCore.Hdr10Eligible(media,state);
                return (engine.Length==0||engine=="SVP")&&SharedInterpolationBypassCore.SupportsHighDepthSvpHdr(media);
            }
            if(!SdrSubtitleSignal(media))return false;
            if(media.IsInterlaced)return !interpolating&&Read(state,"FG_DEINTERLACE")=="AUTO";
            return interpolating&&allowInterpolatedGpu&&(engine.Length==0||engine=="SVP"||engine=="NVENC_AI");
        }

        // Admit the existing no-grain HEVC SDR producer/bob picture contract or a qualified Plate picture.
        // Color/effects/geometry and actual device checks remain in the production graph.
        internal static bool ExpandTemporalEligible(MediaProbeInfo media,IDictionary<string,string> state,bool interpolating,bool allowInterpolatedGpu,bool hdrPreserve)
        {
            if(SharedGrainCore.IsEnabled(state))return ExpandTemporalPlateEligible(media,state,interpolating,allowInterpolatedGpu,hdrPreserve);
            if(media==null || media.IsHdr || Read(state,"FG_MODE")!="HEVC" ||
                G04cLutCore.RangeCode(media)!="tv")return false;
            // R14: explicit 601 is qualified only for ordinary automatic bob, not the external interpolation producer.
            if(media.IsInterlaced)return !interpolating && Read(state,"FG_DEINTERLACE")=="AUTO" &&
                (ExpandSdrColorEligible(media)||(ExpandSdr601ColorEligible(media)&&(ExpandGeometryPicture(state)||ExpandSourceCpuLutEligible(media,state,false))));
            return ExpandSdrColorEligible(media) && interpolating && allowInterpolatedGpu;
        }

        internal static bool TryCreate(string appRoot,MediaProbeInfo media,IDictionary<string,string> state,
            bool interpolating,bool hdrPreserve,out Plan plan,out string reason,bool allowInterpolatedGpu=false)
        {
            plan=null;reason="";
            string value=Read(state,"FG_FILM_BORDER_MODE").Trim().ToUpperInvariant();
            if(value.Length==0 || value=="OFF") return true;
            FilmBorderChoice chosen;
            if(!FilmBorderCatalogCore.TryResolve(appRoot,value,out chosen,out reason))return false;
            if(chosen.User)
            {
                try {FilmBorderCatalogCore.ValidateUniqueDisplayName(appRoot,chosen.UserName,chosen.StyleId);}
                catch(InvalidDataException ex) {reason=ex.Message;return false;}
            }
            if (hdrPreserve &&
                ((media.ColorTransfer!="smpte2084" && media.ColorTransfer!="arib-std-b67") ||
                 media.ColorPrimaries!="bt2020" || media.ColorSpace!="bt2020nc" || (media.ColorRange!="tv" && media.ColorRange!="pc")))
            { reason="HDR film border requires explicitly tagged PC or TV BT.2020 PQ or HLG."; return false; }
            if(interpolating && !allowInterpolatedGpu)
            {reason="S2 film border with interpolation is not yet validated (S3/S4).";return false;}
            double amp=FilmBorderMotionCore.Parse(Read(state,"FG_FILM_BORDER_AMP"),0,3);
            double speed=FilmBorderMotionCore.Parse(Read(state,"FG_FILM_BORDER_SPEED"),0.25,3);
            double frequency=FilmBorderMotionCore.Parse(Read(state,"FG_FILM_BORDER_FREQUENCY"),0.25,3);
            plan=new Plan{Path=chosen.PngPath,Dynamic=chosen.Weave,Classic=chosen.StyleId=="CLASSIC" || chosen.User,User=chosen.User,
                ApertureWidth1080=chosen.ApertureWidth1080,ApertureHeight1080=chosen.ApertureHeight1080,
                FileSuffix=OutputFileSuffix(chosen.StyleId,chosen.Weave,chosen.UserName),HdrTransfer=hdrPreserve?media.ColorTransfer:"",
                FocusX=FilmBorderFramingCore.Parse(Read(state,"FG_"+FilmBorderFramingCore.FocusXKey),0.5,0,1),
                FocusY=FilmBorderFramingCore.Parse(Read(state,"FG_"+FilmBorderFramingCore.FocusYKey),0.5,0,1),
                Zoom=FilmBorderFramingCore.Parse(Read(state,"FG_"+FilmBorderFramingCore.ZoomKey),1,1,3),
                GpuRaw=chosen.RawPath,
                MoveX=FilmBorderMotionCore.Expression(true,amp,speed,frequency),
                MoveY=FilmBorderMotionCore.Expression(false,amp,speed,frequency)};
            int thickness;
            if(!FilmBorderExpandCanvasCore.TryParseThickness(Read(state,"FG_"+FilmBorderExpandCanvasCore.ThicknessKey),out thickness))
            { plan=null;reason="Expand Canvas border thickness must be an even number from 2 to 512 px (0 = Overlay).";return false; }
            plan.ExpandThickness=thickness;
            if(Read(state,"FG_MODE")=="AV1")
            {
                plan.R18Av1=true;
                plan.Av1Plate=SharedGrainCore.Engine(state)=="PLATE";
                if(hdrPreserve && media.ColorRange=="pc" && !plan.Av1Plate)
                {plan=null;reason="AV1 PC HDR border requires a separate full-range HDR compositor.";return false;}
                if(!hdrPreserve&&!media.IsHdr&&!ExpandSdrColorEligible(media)&&!(plan.Av1Plate&&thickness>0&&ExpandSdr601ColorEligible(media)))
                {plan=null;reason="AV1 border requires effective BT.709 SDR or supported HDR; BT.601 needs its source-domain compositor.";return false;}
                // The AV1 caller qualifies the actual normalized LUT picture before
                // opting in; only Classic Overlay is admitted for this temporal route.
                bool av1SdrAiOverlay=allowInterpolatedGpu&&interpolating&&thickness==0&&
                    media.IsHdr&&!hdrPreserve&&G06cHdrCore.SourceEligible(media)&&
                    Read(state,"FG_INTERPOLATION_ENGINE")=="NVENC_AI";
                if(interpolating&&!av1SdrAiOverlay&&!plan.Av1Plate)
                {plan=null;reason="AV1 temporal border requires a qualified HDR-to-SDR NVEncC AI + GPU LUT Classic Overlay.";return false;}
                if(media.IsHdr&&!hdrPreserve&&!CanHdrSdrOverlay(media,interpolating,0)&&!av1SdrAiOverlay&&!plan.Av1Plate)
                {plan=null;reason="AV1 HDR-to-SDR border requires progressive video or qualified AI + GPU LUT Overlay.";return false;}
                plan.SdrAiOverlay=av1SdrAiOverlay;
                if(thickness>0&&media.IsInterlaced&&!plan.Av1Plate)
                {plan=null;reason="AV1 temporal Expand requires separate validation.";return false;}
                plan.SdrFromHdr=media.IsHdr&&!hdrPreserve;
                if(plan.Av1Plate&&hdrPreserve&&media.ColorRange=="pc"){plan.HdrFullRange=true;plan.ExpandFullRange=true;}
                if(!hdrPreserve)
                {
                    plan.ExpandFullRange=!media.IsHdr&&G04cLutCore.RangeCode(media)=="pc";
                    plan.ExpandSdrSignal=plan.SdrFromHdr?"setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709":G04cLutCore.SignalFor(media);
                    if(plan.Av1Plate){plan.SdrAiFullRangeOutput=plan.ExpandFullRange;plan.ExpandSdr601=thickness>0&&ExpandSdr601ColorEligible(media);if(plan.ExpandSdr601){plan.ExpandPrimaries=EffectiveExpandTag(media.ColorPrimaries);plan.ExpandTransfer=EffectiveExpandTag(media.ColorTransfer);plan.ExpandMatrix=media.ColorSpace;}}
                }
                if(thickness>0)plan.FileSuffix+="_EXPNAT";
                return true;
            }
            if(hdrPreserve && media.ColorRange=="pc")
            {
                bool hevc=Read(state,"FG_MODE")=="HEVC",grain=SharedGrainCore.IsEnabled(state);
                bool eligible=thickness==0?CanFullRangeHdrOverlay(media,interpolating,0,hevc,grain):
                    CanFullRangeHdrExpand(media,interpolating,thickness,hevc,grain&&SharedGrainCore.Engine(state)!="PROCEDURAL"&&SharedGrainCore.Engine(state)!="NATIVE")&&ExpandHdrPreservePcPicture(state);
                if(!eligible)
                {plan=null;reason="PC HDR border requires progressive HEVC NVENC without interpolation. Classic Overlay requires grain off; Expand supports HDR color/geometry with no grain, Grain Plate or Digital Grain, without preprocessing or subtitles.";return false;}
                plan.HdrFullRange=true;
                if(thickness>0)plan.ExpandFullRange=true;
            }
            if(media.IsHdr && !hdrPreserve)
            {
                plan.SdrAiOverlay=allowInterpolatedGpu && interpolating && thickness==0 &&
                    Read(state,"FG_MODE")=="HEVC" && Read(state,"FG_INTERPOLATION_ENGINE")=="NVENC_AI" &&
                    !SharedGrainCore.IsEnabled(state) && NvencInterpolationCore.Hdr10Eligible(media,state);
                bool r27Expand=thickness>0&&HdrSdrAiPlateExpandPicture(media,state,interpolating,allowInterpolatedGpu);
                if(!r27Expand && !plan.SdrAiOverlay && !CanHdrSdrOverlay(media,interpolating,thickness) &&
                    !(CanHdrSdrExpand(media,interpolating,thickness,Read(state,"FG_MODE")=="HEVC",SharedGrainCore.IsEnabled(state)&&SharedGrainCore.Engine(state)!="NATIVE"&&SharedGrainCore.Engine(state)!="PROCEDURAL") && ExpandHdrSdrPicture(state)))
                {plan=null;reason="HDR-to-SDR border requires progressive video without interpolation; Expand requires HEVC NVENC, no preprocessing, subtitles only on the qualified no-grain route, no grain, Grain Plate or ordinary Digital Grain; mixed Plate effects require supported pre-grain geometry and CPU or qualified GPU Normalized LUT; Digital Grain supports pre-grain geometry and CPU or qualified GPU Normalized LUT without additional color correction.";return false;}
                plan.SdrFromHdr=true;
                // The ordinary SDR compositor uses the PNG; the AI route needs the S4 texture.
                if(!plan.SdrAiOverlay)plan.GpuRaw=null;
            }
            if(thickness>0)
            {
                // Temporal admission is limited to the processed-picture S4 route.
                if((interpolating || media.IsInterlaced) && !ExpandTemporalEligible(media,state,interpolating,allowInterpolatedGpu,hdrPreserve))
                { plan=null;reason=TemporalExpandRequirement;return false; }
                if(!hdrPreserve && !plan.SdrFromHdr)
                {
                    bool sdr601=ExpandSdr601ColorEligible(media);
                    if(!ExpandSdrColorEligible(media) && !sdr601)
                    { plan=null;reason="Expand Canvas requires supported BT.709/BT.601 SDR or existing limited PQ/HLG HDR preserve.";return false; }
                    bool sourceCpuLut=ExpandSourceCpuLutEligible(media,state,interpolating);
                    bool sourceGpu601=ExpandSourceGpu601Eligible(media,state,interpolating);
                    if(sdr601 && (Read(state,"FG_MODE")!="HEVC" || interpolating || (!ExpandGeometryPicture(state)&&!sourceCpuLut&&!sourceGpu601)))
                    {plan=null;reason="BT.601 Expand Canvas requires HEVC NVENC; geometry/CPU LUT supports ordinary progressive or automatic bob without grain. Qualified progressive GPU Normalized LUT supports optional Grain Plate or Digital Grain and subtitles before Expand; source-domain Color Grade remains unavailable.";return false;}
                    plan.ExpandSdr601=sdr601;
                    plan.ExpandFullRange=G04cLutCore.RangeCode(media)=="pc";
                    // R15d: full-range BT.709 normalized LUT already preserves PC samples.
                    // Reuse its qualified picture with or without Plate, and permit geometry-only SDR.
                    bool pcGeometry=Read(state,"FG_MODE")=="HEVC"&&!interpolating&&!media.IsInterlaced&&ExpandGeometryPicture(state);
                    bool pcGpuLut=!sdr601&&Read(state,"FG_MODE")=="HEVC"&&!interpolating&&!media.IsInterlaced&&
                        (!SharedGrainCore.IsEnabled(state)||SharedGrainCore.Engine(state)=="NATIVE"||
                         SharedGrainCore.Engine(state)=="PROCEDURAL"&&PixelGrainStrengthCore.Read(state)==100)&&
                        !PreprocessingCore.Enabled(state)&&Read(state,"FG_COLOR_ENABLED")!="1"&&ExpandPreparedGrade(state)&&
                        !String.IsNullOrWhiteSpace(Read(state,"FG_LUT_PATH"))&&Read(state,"FG_LUT_STRENGTH")!="0"&&G04cLutCore.WantsGpu(state)&&Read(state,"FG_SUBTITLE")!="1";
                    bool pcDigital=!sdr601&&Read(state,"FG_MODE")=="HEVC"&&!interpolating&&!media.IsInterlaced&&
                        SharedGrainCore.IsEnabled(state)&&ExpandDigitalPlainEffects(state)&&!ResizeCore.Enabled(state)&&Read(state,"FG_CINEMATIC_FRAME")!="1";
                    if(plan.ExpandFullRange&&!pcDigital&&!pcGeometry&&!pcGpuLut&&!sourceCpuLut&&!sourceGpu601&&!ExpandPcCpuDigitalEligible(media,state,interpolating)&&!ExpandSourceCpuPlateEligible(media,state,interpolating)&&(SharedGrainCore.IsEnabled(state)||ResizeCore.Enabled(state)||
                        PreprocessingCore.Enabled(state)||Read(state,"FG_COLOR_ENABLED")=="1"||
                        ColorGrade.Parse(Read(state,ColorGrade.StateKey)).IsActive||
                        (!String.IsNullOrWhiteSpace(Read(state,"FG_LUT_PATH"))&&Read(state,"FG_LUT_STRENGTH")!="0")||
                        Read(state,"FG_SUBTITLE")=="1"))
                    {plan=null;reason="Full-range SDR Expand supports HEVC geometry, ordinary BT.709 Digital Grain or qualified GPU Normalized LUT with optional Grain Plate or Digital Grain. Source-domain CPU LUT with optional Grain Plate or Digital Grain is supported; other color processing, subtitles and grain combinations remain unavailable.";return false;}
                    if(sdr601)
                    {
                        plan.ExpandPrimaries=EffectiveExpandTag(media.ColorPrimaries);plan.ExpandTransfer=EffectiveExpandTag(media.ColorTransfer);plan.ExpandMatrix=media.ColorSpace;
                        plan.ExpandSdrSignal="setparams=range="+(plan.ExpandFullRange?"full":"limited")+":color_primaries="+plan.ExpandPrimaries+":color_trc="+plan.ExpandTransfer+":colorspace="+plan.ExpandMatrix;
                    }
                    else if(plan.ExpandFullRange||G04cLutCore.HasDefaults(media))
                        plan.ExpandSdrSignal=G04cLutCore.SignalFor(media);
                }
                plan.FileSuffix+="_EXPNAT";
                plan.GpuRaw=null;
            }
            return true;
        }

        internal static bool ConfigureExpand(Plan plan,CinematicFramePlan frame,ResizePlan resize,MediaProbeInfo media,string codec,out string reason)
        {
            reason="";
            if(plan==null || plan.ExpandThickness==0)return true;
            if(frame.CinematicBars&&!plan.Av1Plate)
            { reason="Expand Canvas does not support the separate Cinematic bars option.";return false; }
            if(!ValidDimensions(frame.ActiveWidth,frame.ActiveHeight))
            { reason="Expand Canvas requires even picture dimensions in the range 32..16384.";return false; }
            try
            {
                plan.ExpandGeometry=FilmBorderExpandCanvasCore.NaturalGeometry(frame.ActiveWidth,frame.ActiveHeight,
                    ApertureWidth(plan),ApertureHeight(plan));
                int max=codec=="H264"?4096:(codec=="HEVC"||codec=="AV1")?8192:16384;
                if(plan.ExpandGeometry.CanvasWidth>max || plan.ExpandGeometry.CanvasHeight>max)
                { reason="Expand Canvas exceeds codec dimension limit "+N(max)+".";return false; }
                ExpandPictureSar(media,resize,out plan.ExpandSarNum,out plan.ExpandSarDen);
                return true;
            }
            catch(ArgumentException e){reason=e.Message;return false;}
        }

        internal static void ExpandPictureSar(MediaProbeInfo media,ResizePlan resize,out int numerator,out int denominator)
        {
            numerator=denominator=1;
            if(resize.Enabled)return; // ResizeCore explicitly outputs square pixels.
            string[] sar=(media.SampleAspectRatio??"").Split(':');
            int a,b;
            if(sar.Length==2 && Int32.TryParse(sar[0],out a) && Int32.TryParse(sar[1],out b) && a>0 && b>0)
            { numerator=a;denominator=b; }
        }

        internal static string ExpandNotice(Plan plan)
        {
            var geometry=plan.ExpandGeometry;
            return "[Expand Canvas] "+geometry.Width+"x"+geometry.Height+
                " -> "+geometry.CanvasWidth+"x"+geometry.CanvasHeight+
                " SAR="+plan.ExpandSarNum+":"+plan.ExpandSarDen+
                " offset="+geometry.Left+","+geometry.Top+
                (plan.ExpandGpu?" / Vulkan region copy -> CUDA":" / CPU region copy")+
                (plan.ExpandSdr601?" / "+plan.ExpandMatrix+"/"+plan.ExpandPrimaries+"/"+plan.ExpandTransfer+(plan.ExpandFullRange?" PC":" TV"):
                plan.ExpandSdrSignal.Length==0?"":plan.ExpandFullRange?" / BT.709 PC":" / BT.709 TV defaults");
        }

        internal static void StageExpandTexture(Plan plan,string directory,List<string> temporaryFiles)
        {
            if(plan==null || plan.ExpandGeometry==null)return;
            plan.ExpandTexture=FilmBorderExpandCanvasCore.WriteTexture(plan.Path,ApertureWidth(plan),ApertureHeight(plan),plan.ExpandGeometry,directory);
            temporaryFiles.Add(plan.ExpandTexture);
        }

        internal static int FinalWidth(Plan plan,int width)
        {return plan!=null && plan.ExpandGeometry!=null?plan.ExpandGeometry.CanvasWidth:width;}
        internal static int FinalHeight(Plan plan,int height)
        {return plan!=null && plan.ExpandGeometry!=null?plan.ExpandGeometry.CanvasHeight:height;}

        internal static string ExpandSignal(Plan plan)
        {return String.IsNullOrEmpty(plan.HdrTransfer)?"bt709":plan.HdrTransfer;}

        // The generated black canvas is the main overlay input and has no source color tags.
        private static string RestoreColorTags(MediaProbeInfo media)
        {
            var tags = new List<string>();
            AddColorTag(tags, "color_primaries", media.ColorPrimaries);
            AddColorTag(tags, "color_trc", media.ColorTransfer);
            AddColorTag(tags, "colorspace", media.ColorSpace);
            return tags.Count == 0 ? "" : ",setparams=" + string.Join(":", tags);
        }

        private static void AddColorTag(List<string> tags, string key, string value)
        {
            if (string.IsNullOrEmpty(value) || value == "unknown" || value == "unspecified") return;
            if (System.Text.RegularExpressions.Regex.IsMatch(value, @"\A[a-z0-9-]+\z"))
                tags.Add(key + "=" + value);
        }

        private static int EvenDimension(long value)
        {
            if(value<2)value=2;
            if(value>32766)value=32766;
            return (int)(value/2*2);
        }
        private static string N(int n) {return n.ToString(CultureInfo.InvariantCulture);}

        // R3 accepted discrete gate registration: hash changes at integer time slots,
        // not smooth sinusoids. The sin() calls are deterministic hash functions only.
        private const string MoveX = FilmBorderMotionCore.MoveX;
        private const string MoveY = FilmBorderMotionCore.MoveY;

        private static int ApertureWidth(Plan plan)
        {return plan.ApertureWidth1080>0?plan.ApertureWidth1080:1680;}
        private static int ApertureHeight(Plan plan)
        {return plan.ApertureHeight1080>0?plan.ApertureHeight1080:
            (plan.Classic?FilmBorderCatalogCore.ClassicApertureHeight1080:990);}

        internal static bool ValidDimensions(int width,int height)
        {
            return width>=32 && height>=32 && width<=16384 && height<=16384 && ((width|height)&1)==0;
        }

        internal static void ConfigureGpuGeometry(Plan plan,CinematicFramePlan frame,bool geometryChanged,bool cropAfterGrain)
        {
            plan.GpuWidth=frame.ActiveWidth;
            plan.GpuHeight=frame.ActiveHeight;
            plan.GpuSquareOutput=geometryChanged;
            if (geometryChanged && !frame.Filter.StartsWith(",drawbox=",StringComparison.Ordinal))
            {
                plan.GpuCropX=cropAfterGrain?frame.ContentX:0;
                plan.GpuCropY=cropAfterGrain?frame.ContentY:0;
                plan.GpuContentX=plan.GpuContentY=0;
                plan.GpuContentWidth=frame.ActiveWidth;
                plan.GpuContentHeight=frame.ActiveHeight;
                return;
            }
            plan.GpuContentX=frame.ContentX;
            plan.GpuContentY=frame.ContentY;
            plan.GpuContentWidth=frame.ContentWidth;
            plan.GpuContentHeight=frame.ContentHeight;
        }

        // Final filter stage: existing color, frame, LUT, subtitles and grain complete first.
        // Dimensions are normalized from the R3 1920x1080 aperture; SAR remains square.
        // Split the already cadence-normalized software base before its existing Vulkan upload.
        // Reuse the no-grain texture clock; do not download Plate or compositor frames.
        internal const string PlateClockSplit=",split=2[fgsfilm_plate_src][fgsfilm_clock_src];[fgsfilm_plate_src]hwupload[basevk]";
        internal static string SplitPlateClock(string baseFilter)
        {
            const string upload=",hwupload[basevk]";
            if(!baseFilter.EndsWith(upload,StringComparison.Ordinal) || baseFilter.Contains("[fgsfilm_clock_src]"))
                throw new InvalidOperationException("R11 S4 Plate source clock boundary differs.");
            return baseFilter.Substring(0,baseFilter.Length-upload.Length)+PlateClockSplit;
        }

        internal static string AppendFilter(string original,Plan plan,int width,int height,int filmInputIndex,string fps,MediaProbeInfo media,string outputFormat="p010le")
        {
            if(plan==null) return original;
            if(plan.HdrFullRange)throw new InvalidOperationException("PC HDR Overlay cannot use the limited-range CPU border.");
            if(!ValidDimensions(width,height))
                throw new InvalidOperationException("Film border requires even output dimensions in the range 32..16384.");
            int at=original.LastIndexOf("[vout]",StringComparison.Ordinal);
            if(at<0) throw new InvalidOperationException("Existing filter graph has no final [vout] label.");
            if(plan.ExpandGeometry!=null)
            {
                if(plan.ExpandSdr601)throw new InvalidOperationException("BT.601 Expand requires S4 region copy.");
                string expandGraph=original.Substring(0,at)+"[fgs_expand_input]"+original.Substring(at+6);
                bool eight=outputFormat=="yuv420p";
                string pixel=eight?"yuv420p":"yuv420p10le";
                string transfer=ExpandSignal(plan);
                string texture=FilmBorderExpandCanvasCore.TextureFilter(transfer,plan.ExpandFullRange,false);
                string cpu=FilmBorderExpandCanvasCore.CpuGraph(plan.ExpandGeometry,plan.ExpandSarNum,plan.ExpandSarDen,transfer,plan.ExpandFullRange,
                    plan.Dynamic?plan.MoveX:"",plan.Dynamic?plan.MoveY:"");
                if(eight){texture=texture.Replace("yuv420p10le","yuv420p");
                    cpu=cpu.Replace("yuv420p10le","yuv420p").Replace("format=yuv420p10,","format=yuv420,");}
                return expandGraph+";[fgs_expand_input]"+(plan.ExpandSdrSignal.Length>0?plan.ExpandSdrSignal+",":"")+"format="+pixel+"[fgsfilm_src];["+N(filmInputIndex)+":v:0]"+
                    texture+"[fgstexture];"+cpu.Replace("[vout]",",format="+outputFormat+"[vout]");
            }
            int apertureWidth=EvenDimension(((long)width*ApertureWidth(plan)+960)/1920);
            int apertureHeight=EvenDimension(((long)height*ApertureHeight(plan)+540)/1080);
            if(apertureWidth>width)apertureWidth=width;
            if(apertureHeight>height)apertureHeight=height;
            int x=(width-apertureWidth)/2,y=(height-apertureHeight)/2;
            string graph=original.Substring(0,at)+"[fgsfilm_src]"+original.Substring(at+6);
            string sdrSignal=",setparams=range=tv:color_primaries=bt709:color_trc=bt709:colorspace=bt709";
            bool eightBit=outputFormat=="yuv420p";
            string sdrPixel=eightBit?"yuv420p":"yuv420p10le";
            string overlayFormat=plan.SdrFromHdr?(eightBit?"yuv420":"yuv420p10"):"auto";
            string sourcePrep=plan.R18Av1&&plan.HdrTransfer==""?"format="+sdrPixel+","+plan.ExpandSdrSignal+",":plan.SdrFromHdr?"format="+sdrPixel+sdrSignal+",":"";
            graph+=";[fgsfilm_src]"+sourcePrep+FilmBorderFramingCore.CpuScaleCrop(apertureWidth,apertureHeight,
                 plan.FocusX,plan.FocusY,plan.Zoom)+
                   ",setsar=1,pad="+N(width)+":"+N(height)+":"+N(x)+":"+N(y)+":color=black[fgsfilm_canvas]";
            if (plan.HdrTransfer != "")
                return AppendHdrTexture(graph,plan,filmInputIndex,width,height,outputFormat);
            if(plan.R18Av1)
            {
                // The video is the sole clock; the still border is held to its EOF.
                graph+=";["+N(filmInputIndex)+":v:0]trim=end_frame=1,setpts=0,format=rgba,scale="+N(width)+":"+N(height)+
                    ":flags=lanczos:out_color_matrix=bt709:out_range="+(plan.ExpandFullRange?"pc":"tv")+",format=yuva420p10le[fgsfilm_png]";
                graph+=";[fgsfilm_canvas][fgsfilm_png]overlay=eof_action=repeat:shortest=0:format=yuv420p10";
                if(plan.Dynamic)graph+=",pad="+N(width+8)+":"+N(height+8)+":4:4:black,crop="+N(width)+":"+N(height)+
                    ":x='4-("+plan.MoveX+")':y='4-("+plan.MoveY+")'";
                return graph+",setsar=1,format="+outputFormat+","+plan.ExpandSdrSignal+"[vout]";
            }
            graph+=";["+N(filmInputIndex)+":v:0]format=rgba,scale="+N(width)+":"+N(height)+
                   ":flags=lanczos"+(plan.SdrFromHdr?":out_color_matrix=bt709:out_range=tv,format="+
                       (eightBit?"yuva420p":"yuva420p10le"):"")+"[fgsfilm_png]";
            graph+=";[fgsfilm_canvas][fgsfilm_png]overlay=x=0:y=0:shortest=1:format="+overlayFormat+"[fgsfilm_joined]";
            if(plan.Dynamic)
            {
                // R3 moved the entire composed frame over a black projection gate.
                // The overlay on generated black must end when the actual clip ends.
                graph+=";color=c=black:s="+N(width)+"x"+N(height)+":r="+fps+
                    (plan.SdrFromHdr?",format="+sdrPixel+sdrSignal:"")+"[fgsfilm_black]";
                graph+=";[fgsfilm_black][fgsfilm_joined]overlay=x='"+plan.MoveX+"':y='"+plan.MoveY+
                       "':shortest=1:eval=frame:format="+overlayFormat+",setsar=1,format="+outputFormat +
                       (plan.SdrFromHdr?sdrSignal:RestoreColorTags(media)) + "[vout]";
            }
            else graph+=";[fgsfilm_joined]setsar=1,format="+outputFormat+(plan.SdrFromHdr?sdrSignal:"")+"[vout]";
            return graph;
        }

        // libass needs software planar pixels; insert the single boundary only
        // after the completed GPU picture, before the exact region compositor.
        internal static string BurnGpuPictureSubtitle(string picture,string subtitle)
        {
            if(string.IsNullOrEmpty(subtitle))return picture;
            const string tail="[fgsfilm_gpu_video]";
            if(!picture.EndsWith(tail,StringComparison.Ordinal))throw new InvalidOperationException("GPU subtitle picture boundary changed.");
            return picture.Substring(0,picture.Length-tail.Length)+",hwdownload,format=p010le"+subtitle+",hwupload"+tail;
        }
        // Complete crop/bars and libass on the downloaded picture, then restore
        // the P010 surface required by the existing S4 Vulkan/CUDA compositor.
        internal static string BurnSdrBorderSubtitle(string picture,string frameFilter,string subtitle)
        {
            const string tail="[fgsfilm_gpu_video]";
            if(!picture.EndsWith(tail,StringComparison.Ordinal)||string.IsNullOrEmpty(subtitle))
                throw new InvalidOperationException("S4 subtitle picture boundary changed.");
            return picture.Substring(0,picture.Length-tail.Length)+",hwdownload,format=p010le"+frameFilter+
                ",format=yuv420p10le"+subtitle+",format=p010le,hwupload"+tail;
        }
        internal static string SdrSubtitleBorderPicture(string prefix,CinematicFramePlan frame,string signal,string lut,string opacity,string subtitle,bool expand)
        {
            string tail=frame.Filter+",format=yuv420p10le"+subtitle+",format=p010le,"+signal+
                (expand?"hwupload": "setpts=PTS-STARTPTS,split[fgsfilm_gpu_src][fgsfilm_clock_src];[fgsfilm_gpu_src]hwupload");
            return SharedGrainCore.BuildWithoutGrain(prefix,lut,opacity,tail).Replace("[vout]","[fgsfilm_gpu_video]");
        }
        internal static string BurnCpuPictureSubtitle(string picture,string subtitle)
        {
            if(string.IsNullOrEmpty(subtitle))return picture;
            const string tail="[vout]";
            if(!picture.EndsWith(tail,StringComparison.Ordinal))throw new InvalidOperationException("CPU subtitle preview boundary changed.");
            return picture.Substring(0,picture.Length-tail.Length)+subtitle+tail;
        }

        internal static string ExpandGpuPicture(string prefix,CinematicFramePlan frame,string signal,string subtitle="")
        {
            return "[0:v:0]"+prefix+"format=p010le"+frame.Filter+subtitle+","+signal+"hwupload[fgsfilm_gpu_video]";
        }

        internal static string ExpandGpuLutPicture(string prefix,CinematicFramePlan frame,string signal,string lutEscaped,string opacity,string subtitle="")
        {
            // Reuse the ordinary software LUT algorithm, preserving the processed-picture clock.
            // Both blend inputs derive from the same split; no extra frame-rate conversion.
            string picture=SharedGrainCore.BuildWithoutGrain(prefix,lutEscaped,opacity,frame.Filter+subtitle+","+signal+"hwupload");
            return picture.Replace("format=gbrp16le,setpts=PTS-STARTPTS,split=2[lutorig]","format=gbrp16le,split=2[lutorig]")
                .Replace("format=gbrp16le,setpts=PTS-STARTPTS,lut3d=","format=gbrp16le,lut3d=")
                .Replace("[vout]","[fgsfilm_gpu_video]");
        }

        internal static string AppendGpuFilter(string graph,Plan plan)
        {
            if(plan!=null && plan.ExpandGeometry!=null)
            {
                string transfer=ExpandSignal(plan);
                string expandTexture=plan.ExpandSdr601?FilmBorderExpandCanvasCore.TextureFilter601(plan.ExpandTransfer,plan.ExpandPrimaries,plan.ExpandMatrix,plan.ExpandFullRange):
                    FilmBorderExpandCanvasCore.TextureFilter(transfer,plan.ExpandFullRange,true);
                string expandKernel=plan.ExpandSdr601?FilmBorderExpandCanvasCore.GpuGraph601(plan.ExpandGeometry,plan.ExpandSarNum,plan.ExpandSarDen,plan.ExpandTransfer,plan.ExpandPrimaries,plan.ExpandMatrix,plan.ExpandFullRange,
                    plan.Dynamic?plan.MoveX:"",plan.Dynamic?plan.MoveY:""):
                    FilmBorderExpandCanvasCore.GpuGraph(plan.ExpandGeometry,plan.ExpandSarNum,plan.ExpandSarDen,transfer,plan.ExpandFullRange,
                    plan.Dynamic?plan.MoveX:"",plan.Dynamic?plan.MoveY:"",true);
                if(plan.ExpandIndependentClock)expandKernel=FilmBorderExpandCanvasCore.UseIndependentClock(graph,expandKernel);
                if(plan.ExpandBobReclock)expandKernel=FilmBorderExpandCanvasCore.UseBobClock(expandKernel);
                if(plan.GpuH264)expandKernel=expandKernel.Replace("[vout]",",scale_cuda=format=nv12[vout]");
                return graph+";["+N(plan.GpuInputIndex)+":v:0]"+expandTexture+"[fgstexture];"+expandKernel;
            }
            if (plan == null || plan.GpuRaw == null || (plan.HdrTransfer == "" && !plan.GpuSdr))
                throw new InvalidOperationException("S4 GPU border called outside its validated route.");
            string moveX = plan.Dynamic ? plan.MoveX : "0", moveY = plan.Dynamic ? plan.MoveY : "0";
            // HLG GPU output: compose into PQ first, then let a second GPU libplacebo
            // convert the actual pixels back to HLG before CUDA/NVENC. PQ is unchanged.
            bool splitHlg = plan.HdrTransfer == "arib-std-b67";
            string gpuComposeTransfer = plan.GpuSdr ? "bt709" : splitHlg ? "smpte2084" : plan.HdrTransfer;
            string gpuOutputTransfer = plan.GpuSdr ? "bt709" : plan.HdrTransfer;
            string gpuColorSpace = plan.GpuSdr ? "bt709" : "bt2020nc";
            string gpuPrimaries = plan.GpuSdr ? "bt709" : "bt2020";
            string gpuRange = (plan.HdrFullRange || plan.SdrAiFullRangeOutput) ? "full" : "limited";
            string gpuCudaFormat = plan.GpuH264 ? ",scale_cuda=format=nv12" : "";
            string gpuHlgFinish = splitHlg
                ? ",libplacebo=inputs=1:w="+N(plan.GpuWidth)+":h="+N(plan.GpuHeight)+
                  ":format=p010le:colorspace=bt2020nc:color_primaries=bt2020:"+
                  "color_trc=arib-std-b67:range="+gpuRange+":tonemapping=clip:peak_detect=false:dithering=none"
                : "";
            // Clock the still texture with the original video, not extended Plate EOF. The
            // off-screen overlay keeps every RGBA pixel intact and ends at video EOF.
            string texture = "["+N(plan.GpuInputIndex)+":v:0]format=rgba";
            // R17d raw proof: source PTS drive the still texture, not the looping CFR stream.
            // Verified raw texture is 1920x1080 RGBA; keep alpha and all subsequent color processing.
            string input = plan.GpuSourceClockTexture
                ? "[fgsfilm_clock_src]scale=2:2,format=rgba,scale=1920:1080:flags=neighbor,colorchannelmixer=aa=0[fgsfilm_clock];"+
                  "["+N(plan.GpuInputIndex)+":v:0]trim=end_frame=1,setpts=PTS-STARTPTS,format=rgba[fgsfilm_texture];"+
                  "[fgsfilm_clock][fgsfilm_texture]overlay=x=0:y=0:shortest=0:eof_action=repeat:repeatlast=1:format=rgb,format=rgba"
                : plan.GpuClockGated
                ? "[fgsfilm_clock_src]scale=2:2,format=rgba[fgsfilm_clock];"+texture+
                  "[fgsfilm_texture];[fgsfilm_texture][fgsfilm_clock]overlay=x=main_w:shortest=1:format=rgb,format=rgba"
                : texture;
            input += ",setparams=range=full:color_primaries=bt709:"+
                     "color_trc=iec61966-2-1:colorspace=gbr,hwupload[fgsfilm_gpu_png]";
            if (!plan.GpuUseLegacy4k)
            {
                int w=plan.GpuWidth, h=plan.GpuHeight;
                int apertureW=EvenDimension(((long)w*ApertureWidth(plan)+960)/1920);
                int apertureH=EvenDimension(((long)h*ApertureHeight(plan)+540)/1080);
                apertureW=Math.Min(apertureW,w); apertureH=Math.Min(apertureH,h);
                double scale=Math.Max((double)apertureW/w,(double)apertureH/h)*plan.Zoom;
                 double cropWidth=apertureW/scale,cropHeight=apertureH/scale;
                 double cropLeft=Math.Max(0,Math.Min(w-cropWidth,plan.FocusX*w-cropWidth/2.0));
                 double cropTop=Math.Max(0,Math.Min(h-cropHeight,plan.FocusY*h-cropHeight/2.0));
                double left=Math.Max(cropLeft,plan.GpuContentX), top=Math.Max(cropTop,plan.GpuContentY);
                double right=Math.Min(cropLeft+apertureW/scale,plan.GpuContentX+plan.GpuContentWidth);
                double bottom=Math.Min(cropTop+apertureH/scale,plan.GpuContentY+plan.GpuContentHeight);
                if (right<=left || bottom<=top) throw new InvalidOperationException("GPU film border has no visible picture area.");
                Func<double,string> f=delegate(double value) { return value.ToString("0.##########",CultureInfo.InvariantCulture); };
                string kernelDynamic = "libplacebo=inputs=2:w="+N(w)+":h="+N(h)+":format=p010le:"+
                    "colorspace="+gpuColorSpace+":color_primaries="+gpuPrimaries+":color_trc="+gpuComposeTransfer+":range="+gpuRange+
                    ":crop_x='if(eq(idx,0),"+f(left+plan.GpuCropX)+",0)'"+
                    ":crop_y='if(eq(idx,0),"+f(top+plan.GpuCropY)+",0)'"+
                    ":crop_w='if(eq(idx,0),"+f(right-left)+",iw)'"+
                    ":crop_h='if(eq(idx,0),"+f(bottom-top)+",ih)'"+
                    ":pos_w='if(eq(idx,0),"+f((right-left)*scale)+","+N(w)+")'"+
                    ":pos_h='if(eq(idx,0),"+f((bottom-top)*scale)+","+N(h)+")'"+
                    ":pos_x='if(eq(idx,0),"+f((w-apertureW)/2+(left-cropLeft)*scale)+",0)+("+moveX+")'"+
                    ":pos_y='if(eq(idx,0),"+f((h-apertureH)/2+(top-cropTop)*scale)+",0)+("+moveY+")'"+
                    ":upscaler=ewa_lanczos:downscaler=ewa_lanczos:tonemapping=clip:peak_detect=false:dithering=none:fillcolor=black";
                return graph+";"+input+";[fgsfilm_gpu_video][fgsfilm_gpu_png]"+kernelDynamic+gpuHlgFinish+
                    (plan.GpuSquareOutput?",setsar=1":"")+
                    ",hwupload=derive_device=cuda"+gpuCudaFormat+",setparams=range="+gpuRange+":color_primaries="+gpuPrimaries+":"+
                    "color_trc="+gpuOutputTransfer+":colorspace="+gpuColorSpace+"[vout]";
            }
            string kernel = "libplacebo=inputs=2:w=3840:h=2160:format=p010le:"+
                            "colorspace=bt2020nc:color_primaries=bt2020:color_trc=" + gpuComposeTransfer + ":range=" + gpuRange;
            kernel += ":crop_x='if(eq(idx,0),87.2727272727,0)'"+
                      ":crop_y='if(eq(idx,0),276,0)'"+
                      ":crop_w='if(eq(idx,0),3665.4545454545,iw)'"+
                      ":crop_h='if(eq(idx,0),1608,ih)'"+
                      ":pos_w='if(eq(idx,0),3360,3840)'"+
                      ":pos_h='if(eq(idx,0),1474,2160)'"+
                      ":pos_x='if(eq(idx,0),240,0)+(" + moveX + ")'"+
                      ":pos_y='if(eq(idx,0),343,0)+(" + moveY + ")'"+
                      ":upscaler=ewa_lanczos:downscaler=ewa_lanczos:"+
                      "tonemapping=clip:peak_detect=false:dithering=none:fillcolor=black";
            return graph + ";" + input + ";[fgsfilm_gpu_video][fgsfilm_gpu_png]" + kernel + gpuHlgFinish +
                ",hwupload=derive_device=cuda,setparams=range="+gpuRange+":color_primaries=bt2020:"+
                "color_trc=" + plan.HdrTransfer + ":colorspace=bt2020nc[vout]";
        }

        private static string AppendHdrTexture(string graph,Plan plan,int input,int width,int height,string outputFormat)
        {
            // Resize and convert the PNG once. Framesync holds it until the source ends.
            graph+=";["+N(input)+":v:0]format=gbrap16le,zscale=w="+N(width)+":h="+N(height)+
                   ":matrixin=gbr:primariesin=709:transferin=iec61966-2-1:rangein=full"+
                   ":matrix=2020_ncl:primaries=2020:transfer="+plan.HdrTransfer+
                   ":range=limited:npl=100:threads=1,format=yuva420p10le[fgsfilm_png]";
            // Only the independently guarded ordinary Plate path gets this EOF change.
            graph+=";[fgsfilm_canvas][fgsfilm_png]overlay=eof_action=repeat"+
                (graph.Contains(SharedGrainCore.PlatePtsGuard)?":shortest=1":"")+":format=yuv420p10";
            if (plan.Dynamic)
            {
                // Keep the source-derived frame as the main frame so HDR10 side data survives.
                graph+=",pad="+N(width+8)+":"+N(height+8)+":4:4:black,crop="+N(width)+":"+N(height)+
                       ":x='4-("+plan.MoveX+")':y='4-("+plan.MoveY+")'";
            }
            return graph+",setsar=1,format="+outputFormat+",setparams=range=limited:color_primaries=bt2020"+
                   ":color_trc="+plan.HdrTransfer+":colorspace=bt2020nc[vout]";
        }
    }
}


namespace FilmGrainStudioPreview
{
    // The filtered route reuses the ordinary encode graph with a virtual
    // post-interpolation media view (cadence/field/color only). The actual
    // source remains the sole video input. At execution splice the qualified
    // GPU bridge ahead of that graph, never run a lossless video workfile or
    // a second encoder. Direct RIFE remains unchanged for the simple route.
    internal static class RifeFilteredCore
    {
        internal const string PlanKey="FG_RIFE_GRAPH_SUFFIX";
        static string Get(IDictionary<string,string> s,string k){string v;return s!=null&&s.TryGetValue(k,out v)?(v??""):"";}
        internal static bool Planning(IDictionary<string,string> s){return Get(s,PlanKey).Length!=0;}
        internal static bool ToSdr(MediaProbeInfo m,IDictionary<string,string> s)
        {
            if(m==null||!m.IsHdr)return false;
            string policy=Get(s,"FG_HDR_POLICY").ToUpperInvariant();
            return policy!="PRESERVE"&&(policy=="SDR"||Get(s,"FG_MODE").ToUpperInvariant()=="H264"||SharedGrainCore.Engine(s)=="FGSIM");
        }
        internal static bool Required(MediaProbeInfo m,IDictionary<string,string> s)
        {
            if(m==null)return false;
            bool pixel=SharedGrainCore.IsEnabled(s)&&!(Get(s,"FG_MODE")=="AV1"&&SharedGrainCore.Engine(s)=="NATIVE");
            return !RifeHevcCore.DirectSourceCodec(m.VideoCodec)||m.IsInterlaced||ToSdr(m,s)||pixel||PreprocessingCore.Enabled(s)||ResizeCore.Enabled(s)||
                Get(s,"FG_CINEMATIC_FRAME")=="1"||Get(s,CinematicFrameCore.CinematicBarsEnvironment)=="1"||
                (Get(s,"FG_FILM_BORDER_MODE")!=""&&Get(s,"FG_FILM_BORDER_MODE")!="OFF")||Get(s,"FG_SUBTITLE")=="1"||
                Get(s,"FG_COLOR_ENABLED")=="1"||ColorGrade.Parse(Get(s,ColorGrade.StateKey)).IsActive||Get(s,"FG_LUT_PATH")!="";
        }
        internal static string Admission(MediaProbeInfo info,IDictionary<string,string> s,HardwareCapabilitySnapshot caps,bool copy)
        {
            string codec=Get(s,"FG_MODE");
            if(copy||(codec!="HEVC"&&codec!="H264"&&codec!="AV1"))return "RIFE filtered route requires one hardware video encode.";
            if(info==null||!info.HasVideo||info.Width<2||info.Height<2||info.Width>16384||info.Height>16384||((info.Width|info.Height)&1)!=0)
                return "RIFE GPU bridge requires even valid frame geometry.";
            if(info.PixelFormat!="yuv420p"&&info.PixelFormat!="yuvj420p"&&info.PixelFormat!="yuv420p10le")
                return "RIFE GPU bridge currently supports native 8/10-bit 4:2:0 CUDA frames.";
            if(info.IsInterlaced&&Get(s,"FG_DEINTERLACE")!="AUTO")return "RIFE needs progressive pictures; enable the selected deinterlacer.";
            if(Get(s,"FG_ENCODE_PREVIEW")=="1")return "RIFE graph requires the shared compressed preview preparation first.";
            if(info.IsHdr&&codec=="H264"&&!ToSdr(info,s))return "H.264 8-bit cannot preserve HDR.";
            if(caps==null||!caps.Ready||!(codec=="HEVC"?caps.HevcAvailable:codec=="H264"?caps.H264Available:caps.Av1Available))return "Requested hardware encoder unavailable.";
            if((Get(s,"FG_RIFE_BACKEND")!=""&&Get(s,"FG_RIFE_BACKEND")!="TensorRT")||
               (Get(s,"FG_RIFE_OUTPUT_MODE")!=""&&Get(s,"FG_RIFE_OUTPUT_MODE")!="GpuInput"))return "RIFE graph requires TensorRT; no experimental fallback.";
            try{RifeSignalCore.Resolve(info);RifeModelCore.Resolve(s);}catch(Exception ex){return ex.Message;}
            InterpolationFrameRate target;string error;
            if(!RifeHevcCore.TryTargetRate(info,Get(s,"FG_INTERPOLATION_TARGET_FPS"),out target,out error))return error;
            if(Get(s,"FG_CONTAINER")!="MKV"&&Get(s,"FG_CONTAINER")!="MP4")return "RIFE requires MKV/MP4.";
            return "";
        }
        static readonly object supportLock=new object();
        static readonly HashSet<string> support=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Config refresh and production admission must use the same positive
        // filter-help signature; list-table flag layout varies between builds.
        internal static bool CandidateFilterHelpPresent(string output,string name)
        {return System.Text.RegularExpressions.Regex.IsMatch(output??"", @"(?m)^\s*Filter\s+"+
            System.Text.RegularExpressions.Regex.Escape(name)+@"\s*$");}
        internal static bool ProbeCandidateFilter(string ff,string name,int timeout,out string output,out string error)
        {
            return SharedFrucCore.Run(ff,"-hide_banner -h filter="+name,timeout,out output,out error)&&
                CandidateFilterHelpPresent(output,name);
        }
        static void RequireCandidate(string ff)
        {
            var f=new FileInfo(ff);if(!f.Exists)throw new FileNotFoundException("RIFE FFmpeg candidate missing",ff);
            string key=f.FullName+"|"+f.Length+"|"+f.LastWriteTimeUtc.Ticks;
            lock(supportLock){
                if(support.Contains(key))return;
                string output,error;
                if(!ProbeCandidateFilter(ff,"rife_gpu",10000,out output,out error))
                    throw new InvalidDataException("Configured RIFE FFmpeg lacks the independent rife_gpu filter: "+error+" / "+output);
                if(!ProbeCandidateFilter(ff,"fgs_hdr_static",10000,out output,out error))
                    throw new InvalidDataException("Configured RIFE FFmpeg lacks the source-proven HDR metadata filter: "+error+" / "+output);
                support.Add(key);
            }
        }
        static string Tags(RifeSignalCore s)
        {return "setparams=range="+(s.Full?"full":"limited")+":color_primaries="+s.Primaries+":color_trc="+s.Transfer+":colorspace="+s.Matrix;}
        static string FieldToken(string method,MediaProbeInfo info)
        {
            string filter=SharedHdrPreprocessCore.DeinterlaceFilter(method,info);
            if(method=="W3FDIF")return filter.TrimEnd(',');
            int start=filter.IndexOf(method=="BWDIF_CUDA"?"bwdif_cuda=":"bwdif_vulkan=",StringComparison.Ordinal);
            int end=filter.IndexOf(",hwdownload",StringComparison.Ordinal);
            if(start<0||end<=start)throw new InvalidDataException("Existing GPU field filter boundary changed.");
            return filter.Substring(start,end-start)+",setfield=prog";
        }
        // Prefix always finishes in Vulkan NV12/P010; GPU bob and GPU HDR
        // mapping never round-trip through host memory. W3FDIF/CPU curves
        // explicitly retain their selected existing software algorithms.
        internal static string InputPrefix(MediaProbeInfo info,IDictionary<string,string> s,string target,string ff,out string format,out bool cpu)
        {
            var signal=RifeSignalCore.Resolve(info);
            string sourceFmt=info.PixelFormat=="yuv420p10le"?"p010le":"nv12";
            bool deint=info.IsInterlaced,hdrSdr=ToSdr(info,s);string method=Get(s,"FG_DEINT_METHOD");
            bool gpuBob=deint&&(method=="BWDIF_CUDA"||method=="BWDIF_VULKAN");
            format=gpuBob||hdrSdr?"p010le":sourceFmt;
            // scale_cuda is also the hardware-input guard: a software
            // decoder fallback cannot feed this filter.
            var a=new List<string>{"scale_cuda=format="+(gpuBob||hdrSdr?"p010le":sourceFmt),Tags(signal)};
            string domain="cuda";cpu=false;
            if(deint)
            {
                if(method=="BWDIF_CUDA")a.Add(FieldToken(method,info));
                else if(method=="BWDIF_VULKAN"){a.Add("hwupload");domain="vulkan";a.Add(FieldToken(method,info));}
                else if(method=="W3FDIF")
                {
                    a.Add("hwdownload");a.Add("format="+(hdrSdr?"p010le":sourceFmt));domain="cpu";cpu=true;a.Add(FieldToken(method,info));
                }
                else throw new InvalidDataException("Unsupported selected deinterlacer.");
            }
            if(hdrSdr)
            {
                string curve=HdrToneSettings.Normalize(Get(s,"FG_TONEMAP_ALGO")),settings=Get(s,"FG_TONEMAP_OPTIONS");
                bool gpu=curve=="hable"||HdrToneSettings.RequiresVulkan(curve);
                var tone=SharedHdrPreprocessCore.BuildTunedToSdr(info.PathValue,"unused-rife.mkv",info,curve,false,"",settings);
                if(gpu&&!HdrToneSettings.RequiresVulkan(curve))tone=SharedHdrPreprocessCore.BuildTunedGpuArguments(tone,settings,curve);
                int at=tone.IndexOf("-vf");if(at<0)throw new InvalidDataException("HDR tone-map filter missing.");
                string graph=tone[at+1];
                if(gpu)
                {
                    if(HdrToneSettings.RequiresVulkan(curve)&&graph.Contains(":tonemapping_"))
                    {
                        string help,error;
                        if(!SharedFrucCore.Run(ff,"-hide_banner -h filter=libplacebo",5000,out help,out error))throw new InvalidDataException(error);
                        graph=SharedHdrPreprocessCore.ResolveCurveParameters(graph,help);
                    }
                    const string head="format=p010le,hwupload,libplacebo=",tail=",hwdownload,format=p010le,";
                    int start=graph.IndexOf(head,StringComparison.Ordinal),end=graph.IndexOf(tail,StringComparison.Ordinal);
                    if(start<0||end<start)throw new InvalidDataException("Existing Vulkan tone-map layout changed.");
                    if(domain=="cpu")a.Add("format=p010le");
                    if(domain!="vulkan")a.Add("hwupload");
                    a.Add("libplacebo="+graph.Substring(start+head.Length,end-start-head.Length));
                    a.Add(graph.Substring(end+tail.Length));domain="vulkan";
                }
                else
                {
                    if(domain!="cpu"){a.Add("hwdownload");a.Add("format=p010le");}
                    a.Add(graph);domain="cpu";cpu=true;
                }
            }
            if(hdrSdr)
                foreach(string type in new[]{"DYNAMIC_HDR_PLUS","DOVI_RPU_BUFFER","DOVI_METADATA","DYNAMIC_HDR_VIVID"})
                    a.Add("sidedata=mode=delete:type="+type);
            if(domain=="cpu")a.Add("format="+format);
            if(domain!="vulkan")a.Add("hwupload");
            a.Add("rife_gpu=fps="+target);
            return string.Join(",",a.ToArray());
        }
        // Keep metadata-only filters in hardware and remove a matching
        // upload boundary. For software picture filters, the existing graph
        // receives the same semiplanar samples in-process, never a CPU pipe.
        static string AdaptTail(string tail,string fmt,out bool host)
        {
            host=false;var tokens=new List<string>();string desired=fmt;int at=0;
            while(at<tail.Length)
            {
                var m=System.Text.RegularExpressions.Regex.Match(tail.Substring(at),@"^([^,;\[]+)(,|(?=\[))");
                if(!m.Success)break;
                string token=m.Groups[1].Value;string upload=token=="hwupload"?"vulkan":token=="hwupload=derive_device=cuda"?"cuda":"";
                if(upload.Length>0)
                {
                    string rest=tail.Substring(at+m.Length);
                    if(upload=="cuda"||desired!=fmt)
                    {
                        tokens.Add("hwupload=derive_device=cuda");
                        if(desired!=fmt)tokens.Add("scale_cuda=format="+desired);
                        if(upload=="vulkan")tokens.Add("hwupload");
                    }
                    if(rest.StartsWith("[",StringComparison.Ordinal)&&tokens.Count==0)tokens.Add("null");
                    return (tokens.Count==0?"":string.Join(",",tokens.ToArray())+(rest.StartsWith("[",StringComparison.Ordinal)?"":","))+rest;
                }
                if(token.StartsWith("format=",StringComparison.Ordinal))
                {
                    desired=token.Substring(7);if(desired.StartsWith("pix_fmts=",StringComparison.Ordinal))desired=desired.Substring(9);
                    if(desired!="nv12"&&desired!="p010le"&&desired!="yuv420p"&&desired!="yuv420p10le")break;
                }
                else if(token.StartsWith("setparams=",StringComparison.Ordinal)||token.StartsWith("setpts=",StringComparison.Ordinal)||
                    token.StartsWith("settb=",StringComparison.Ordinal)||token.StartsWith("setfield=",StringComparison.Ordinal)||
                    token.StartsWith("setsar=",StringComparison.Ordinal)||token.StartsWith("setdar=",StringComparison.Ordinal))tokens.Add(token);
                else break;
                at+=m.Length;
            }
            host=true;return "hwdownload,format="+fmt+","+tail;
        }
        static bool SimpleTail(string tail)
        {
            if(!tail.EndsWith("[vout]",StringComparison.Ordinal))return false;
            string body=tail.Substring(0,tail.Length-6).TrimEnd(',');
            foreach(string token in body.Split(','))
                if(token!="null"&&!token.StartsWith("format=",StringComparison.Ordinal)&&
                    !token.StartsWith("setparams=",StringComparison.Ordinal)&&!token.StartsWith("setpts=",StringComparison.Ordinal)&&
                    !token.StartsWith("settb=",StringComparison.Ordinal)&&!token.StartsWith("setsar=",StringComparison.Ordinal)&&!token.StartsWith("setdar=",StringComparison.Ordinal))return false;
            return true;
        }
        internal static List<string> SpliceGraph(IList<string> command,string input,string prefix,string format,string target,string codec,out bool hostTail)
        {
            var a=new List<string>(command);
            int graph=a.IndexOf("-filter_complex"),first=a.IndexOf("-i");
            if(first<0||first+1>=a.Count||a[first+1]!=input||graph<0||graph+1>=a.Count)throw new InvalidDataException("Existing FGS graph/source changed.");
            string original=a[graph+1];
            const string marker="[0:v:0]";
            var parts=original.Split(new[]{marker},StringSplitOptions.None);
            if(parts.Length<2)throw new InvalidDataException("FGS graph does not have a source picture boundary.");
            hostTail=false;bool finalCuda=false;
            if(parts.Length==2&&parts[0]==""&&SimpleTail(parts[1]))
            {
                string body=parts[1].Substring(0,parts[1].Length-6);
                var filters=new List<string>();
                foreach(string f in body.Split(','))if(f.Length>0&&f!="null"&&!f.StartsWith("format=",StringComparison.Ordinal))filters.Add(f);
                filters.Add("hwupload=derive_device=cuda");filters.Add("scale_cuda=format="+(codec=="H264"?"nv12":"p010le"));
                a[graph+1]=marker+prefix+","+string.Join(",",filters.ToArray())+"[vout]";finalCuda=true;
            }
            else
            {
                var builder=new StringBuilder(marker+prefix);
                int count=parts.Length-1;if(count>1)builder.Append(",split="+count.ToString(CultureInfo.InvariantCulture));
                for(int i=0;i<count;i++)builder.Append("[fgsrife"+i+"]");
                builder.Append(";").Append(parts[0]);
                for(int i=1;i<parts.Length;i++)
                {
                    bool host;string tail=AdaptTail(parts[i],format,out host);hostTail|=host;
                    builder.Append("[fgsrife"+(i-1)+"]").Append(tail);
                }
                a[graph+1]=builder.ToString();
            }
            // Preserve the original negotiated graph, except for its source
            // hardware contract and exact interpolated output clock.
            for(int i=graph+2;i<a.Count-1;i++)
            {
                if(a[i]=="-r"||a[i]=="-fps_mode"||a[i]=="-fps_mode:v"||a[i]=="-enc_time_base"||a[i]=="-enc_time_base:v"||
                   (finalCuda&&a[i]=="-pix_fmt")){a.RemoveRange(i,2);i--;}
            }
            string[] fps=target.Split('/');string clock=(fps.Length==2?fps[1]:"1")+"/"+fps[0];
            int end=a.LastIndexOf("-f");if(end<graph)end=a.Count-1;
            a.InsertRange(end,new[]{"-fps_mode:v","passthrough","-enc_time_base:v",clock});
            bool vk=false;first=a.IndexOf("-i");
            for(int i=0;i<first;i++)
            {
                if(a[i]=="-init_hw_device"&&i+1<first&&a[i+1].StartsWith("vulkan=vk:",StringComparison.Ordinal))
                {
                    if(vk)throw new InvalidDataException("Multiple Vulkan filter contexts.");
                    vk=true;if(!a[i+1].Contains("disable_multiplane="))a[i+1]+=",disable_multiplane=1";
                    if(!a[i+1].Contains("disable_host_image_copy="))a[i+1]+=",disable_host_image_copy=1";
                }
                else if(a[i]=="-filter_hw_device"||a[i]=="-hwaccel"||a[i]=="-hwaccel_output_format"||a[i]=="-hwaccel_device")
                {a.RemoveRange(i,2);first-=2;i--;}
            }
            if(!vk){a.InsertRange(first,new[]{"-init_hw_device",VulkanDevicePolicy.Spec("vk")+G04cLutCore.DirectDeviceFlags});first+=2;}
            a.InsertRange(first,new[]{"-filter_hw_device","vk","-hwaccel","cuda","-hwaccel_output_format","cuda"});
            return a;
        }
        internal static void AttachFinalHdrMetadata(List<string> args,RifeHdrMetadata hdr,bool av1,bool hdrSdr)
        {
            if(hdr==null&&!hdrSdr)return;
            int i=args.IndexOf("-filter_complex");
            if(i<0||i+1>=args.Count)throw new InvalidDataException("RIFE final HDR graph missing.");
            string g=args[i+1];const string output="[vout]";
            int at=g.LastIndexOf(output,StringComparison.Ordinal);
            if(at<0||g.IndexOf(output,StringComparison.Ordinal)!=at)throw new InvalidDataException("RIFE final HDR graph output ambiguous.");
            // fgs_hdr_static is an FGS Master patch; replace only after upstream
            // can attach the same source-proven static metadata at the final boundary.
            // AV1 uses its exact compressed metadata writer after grain application;
            // SDR must never retain source HDR global or per-frame side data.
            string filter=hdr!=null&&!av1?",fgs_hdr_static=values="+hdr.HevcFilterConfig():
                ",sidedata=mode=delete:type=MASTERING_DISPLAY_METADATA,sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL";
            args[i+1]=g.Insert(at,filter);
        }
        internal static string MetricsPath(string work)
        {
            string direct=Path.Combine(work,"Metrics.txt");if(File.Exists(direct))return direct;
            string[] dirs=Directory.GetDirectories(work,"ipc-*");if(dirs.Length!=1)throw new InvalidDataException("RIFE GPU graph expected one supervised worker.");
            return Path.Combine(dirs[0],"Metrics.txt");
        }
        static void ValidateWorker(string work,string modelId)
        {
            var values=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(string line in File.ReadAllLines(MetricsPath(work))){int i=line.IndexOf('=');if(i>0)values[line.Substring(0,i)]=line.Substring(i+1);}
            long n;
            if(Get(values,"output_mode")!="GpuIpc"||Get(values,"fullres_host_pixel_bytes")!="0"||
               !Get(values,"backend").StartsWith("TensorRT on ",StringComparison.Ordinal)||Get(values,"model")!=modelId||
               !long.TryParse(Get(values,"output_frames"),out n)||n<=0)
                throw new InvalidDataException("RIFE GPU graph worker residency/frame proof missing.");
            if(VfrCandidateHostCore.Enabled)VfrCandidateHostCore.ValidateFilteredClock(values,n);
        }
        internal static bool TryPrepare(string root,string input,MediaProbeInfo info,IDictionary<string,string> s,HardwareCapabilitySnapshot caps,out BridgePreparedExecution prepared,out string reason)
        {
            prepared=null;reason=Admission(info,s,caps,false);if(reason.Length!=0)return false;
            BridgePreparedExecution tail=null;
            try
            {
                InterpolationFrameRate dst;
                if(!RifeHevcCore.TryTargetRate(info,Get(s,"FG_INTERPOLATION_TARGET_FPS"),out dst,out reason))return false;
                string codec=Get(s,"FG_MODE");bool av1=codec=="AV1",hdrSdr=ToSdr(info,s),workshop=av1&&WorkshopTaskTable.Selected(s);
                var cfg=new FgsConfig(root,null);cfg.Load();
                string normal=Path.GetFullPath(Path.Combine(cfg.Get("FFMPEG_DIR"),"ffmpeg.exe")),probe=Path.Combine(Path.GetDirectoryName(normal),"ffprobe.exe");
                // Master/Nightly carries rife_gpu and fgs_hdr_static until upstream
                // provides equivalent GPU interpolation and source-proven metadata.
                // Use the existing captured special FFmpeg option, not a third UI path.
                // Explicit development-candidate override for the P04 audit only.
                string candidate=Get(s,"FG_RIFE_FFMPEG");
                string ff=FgsConfig.SelectGraphFfmpeg(root,s,normal,"RIFE GPU bridge / HDR static metadata",candidate);
                RequireCandidate(ff);
                var model=RifeModelCore.Resolve(s);
                string runtime=RifeHevcCore.WorkerDirectory(root,s);
                string trt=RifeHevcCore.TensorRtDirectory(root,s);
                string models=Path.Combine(runtime,"models"),bridge=Path.Combine(runtime,"FGS_RifeGpuBridge.dll");
                foreach(string p in new[]{bridge,Path.Combine(runtime,"FGS_RifeSupervisor.exe"),Path.Combine(runtime,"AIVideoFrameGeneration.Capture.exe"),Path.Combine(runtime,"AIVideoFrameGeneration.Capture.dll")})
                    if(!File.Exists(p))throw new FileNotFoundException("RIFE GPU bridge dependency missing",p);
                RifeHevcCore.RequireSha(Path.Combine(runtime,"InterpolatIt.Core.dll"),"7bad7065cb24daed6938c002b21826125260cfaf31b8886ceb88d702a5c0f429");
                RifeHevcCore.RequireSha(Path.Combine(models,model[2]),model[3]);
                RifeHevcCore.RequireSha(Path.Combine(trt,"nvinfer_10.dll"),"19add82021f3e5e84eb4c85bf3fc56137bc8fc4932ba1baa694285a7ee27bf80");
                RifeHevcCore.RequireSha(Path.Combine(trt,"nvonnxparser_10.dll"),"702a9de2a4282a4e08875a31f6e08256c2dbb11ed7f054f38cbdd746e52a14d8");
                if(VfrCandidateHostCore.Enabled)VfrCandidateHostCore.RequireRifeRuntime(runtime);
                string fmt;bool cpu;string prefix=InputPrefix(info,s,dst.Rational,ff,out fmt,out cpu);
                var view=info.InterpolationPlanningView();view.AvgFrameRate=dst.Rational;view.NominalFrameRate=dst.Rational;view.FieldOrder="progressive";view.ContainerFieldOrder="progressive";
                view.PixelFormat=fmt=="p010le"?"yuv420p10le":"yuv420p";
                if(hdrSdr){view.ColorRange="tv";view.ColorSpace=view.ColorTransfer=view.ColorPrimaries="bt709";}
                var plan=new Dictionary<string,string>(s,StringComparer.OrdinalIgnoreCase);
                plan["FG_SVP_INTERPOLATE"]="0";plan["FG_INTERPOLATION_ENGINE"]="";plan["FG_FPS_MODE"]="SOURCE";plan["FG_DEINTERLACE"]="OFF";
                plan["FG_GPU_DECODE"]="0";plan.Remove("FG_HWD_PLAN");plan.Remove("FG_HWD_BACKEND");plan.Remove("FG_HWD_SOURCE");
                plan[PlanKey]="_RIFE"+dst.Label+"p"+RifeModelCore.FileTag(model)+(info.IsInterlaced?"_DI_"+Get(s,"FG_DEINT_METHOD"):"")+(hdrSdr?"_SDR_"+HdrToneSettings.DisplayName(HdrToneSettings.Normalize(Get(s,"FG_TONEMAP_ALGO"))):"");
                plan["FG_RIFE_FFMPEG"]=ff; // All special tail preparation uses the same candidate as the final RIFE graph.
                if(workshop)plan["FG_AV1_GRAIN_STRENGTH"]="100";
                bool ok=av1?NativeAv1Core.TryPrepare(root,input,view,plan,caps,out tail,out reason):NativeHevcCore.TryPrepare(root,input,view,plan,caps,out tail,out reason);
                if(!ok)return false;
                var req=tail.ExecutionRequest;
                req.HistoryEnvironment=new Dictionary<string,string>(s,StringComparer.OrdinalIgnoreCase);
                string effectiveBitrate;
                if(req.Environment.TryGetValue("FG_BITRATE",out effectiveBitrate))req.HistoryEnvironment["FG_BITRATE"]=effectiveBitrate;
                BridgeExecutionStage enc=null;
                foreach(var stage in req.DirectStages)
                {
                    var args=stage.OriginalArguments??HardwareDecodeCore.SplitArguments(stage.DirectArguments);
                    int at=args.IndexOf("-c:v");
                    if(at>=0&&at+1<args.Count&&args[at+1]==(av1?"av1_nvenc":codec=="H264"?"h264_nvenc":"hevc_nvenc"))
                    {if(enc!=null)throw new InvalidDataException("Multiple video encoders in RIFE graph.");enc=stage;}
                    else if(args.Contains("-c:v")&&at>=0&&args[at+1]!="copy")throw new InvalidDataException("RIFE graph cannot use a separate video preprocess encode.");
                }
                if(enc==null||req.DirectStages[0]!=enc||!string.IsNullOrEmpty(enc.PipeProducerPath))throw new InvalidDataException("RIFE graph requires existing single-stage picture encoder.");
                string raw=enc.OriginalArguments[enc.OriginalArguments.Count-1];
                if(!av1)SharedOrdinaryTimelineCore.Attach(enc,probe,input);
                string work=Path.Combine(Path.GetDirectoryName(req.OutputFiles[0]),"__FGS_RIFE_WORK_"+Guid.NewGuid().ToString("N"));
                if(new DriveInfo(Path.GetPathRoot(work)).DriveType!=DriveType.Fixed||Path.GetPathRoot(work).Equals(@"Z:\",StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("RIFE graph work requires a fixed physical disk.");
                req.Environment["FGS_RIFE_GPU_BRIDGE"]=bridge;req.Environment["AFG_GPU_IPC_RUNTIME"]=runtime;req.Environment["AFG_OUTPUT"]=work;
                req.Environment["FGS_RIFE_CACHE_ROOT"]=RifeHevcCore.PersistentCacheDirectory(root);
                req.Environment["AFG_BACKEND"]="TensorRT";req.Environment["AFG_MODEL"]=model[0];req.Environment["AFG_MODELS"]=models;req.Environment["AFG_TRT"]=trt;
                req.Environment["AFG_FLOW_W"]=RifeModelCore.FlowWidth(model);req.Environment["AFG_FLOW_H"]=RifeModelCore.FlowHeight(model);req.Environment["AFG_CUT"]="1";
                req.Environment["AFG_STARTUP_PROBE"]="0";req.Environment["AFG_GPU_IPC_PIPE"]="";req.Environment["AFG_OUTPUT_MODE"]="GpuIpc";
                req.Environment["TEMP"]=work;req.Environment["TMP"]=work;
                enc.ToolPath=ff;enc.SpecialFfmpegReason="RIFE GPU bridge / HDR static metadata"+(string.IsNullOrEmpty(enc.SpecialFfmpegReason)?"":"; "+enc.SpecialFfmpegReason);req.SkipPreviewSpool=true;
                RifeHdrMetadata hdr=null;
                if(info.IsHdr&&!hdrSdr)
                {
                    if(info.VideoCodec!="hevc"&&info.VideoCodec!="av1")throw new InvalidDataException("RIFE HDR static prefix supports HEVC/AV1 source.");
                    hdr=RifeHdrMetadata.Read(SvtHdr10Core.Trace(normal,input),info.VideoCodec=="av1");
                    string side,error;if(!SharedFrucCore.Run(probe,SharedFrucCore.JoinArguments(new[]{"-v","error","-select_streams","v:0","-show_entries","stream_side_data","-of","json",input}),15000,out side,out error))throw new InvalidDataException(error);
                    hdr.MergeContainer(side);
                }
                var prior=enc.BeforeRunPreparation;
                enc.BeforeRunPreparation=delegate{
                    string notice=prior==null?"":prior();
                    if(Directory.Exists(work)||File.Exists(req.OutputFiles[0]))throw new IOException("RIFE graph work/output collision.");
                    Directory.CreateDirectory(work);req.RifeOwnedWorkDirectory=work;
                    bool host;var args=SpliceGraph(HardwareDecodeCore.SplitArguments(enc.DirectArguments),input,prefix,fmt,dst.Rational,codec,out host);
                    AttachFinalHdrMetadata(args,hdr,av1,hdrSdr);
                    enc.DirectArguments=SharedFrucCore.JoinArguments(args);
                    return notice+"\n[RIFE GPU graph] "+(cpu||host?"selected existing software filter boundary inside FFmpeg (no pixel IPC)":"GPU-resident prefix and tail")+"; "+work;
                };
                if(av1)
                {
                    var mux=req.DirectStages[req.DirectStages.Count-1];
                    var muxOriginal=HardwareDecodeCore.SplitArguments(mux.DirectArguments);
                    int m=muxOriginal.IndexOf("-i");if(m<0)throw new InvalidDataException("AV1 mux boundary missing.");
                    string coded=muxOriginal[m+1];
                    if(workshop)
                    {
                        BridgeExecutionStage apply=null;
                        foreach(var stage in req.DirectStages)if(stage.StageText.StartsWith("AV1 Film Grain metadata",StringComparison.Ordinal)){apply=stage;break;}
                        if(apply==null)throw new InvalidDataException("RIFE Workshop metadata stage missing.");
                        var args=HardwareDecodeCore.SplitArguments(apply.DirectArguments);
                        WorkshopTaskTable.AttachRife(apply,args,normal,Get(s,"FG_AV1_GRAIN_TABLE"),raw,coded,work,info,checked((int)dst.Numerator),checked((int)dst.Denominator),Av1GrainStrengthCore.Read(s),mux);
                    }
                    else WorkshopTaskTable.AttachRifeClockVerification(mux,raw,coded,work,checked((int)dst.Numerator),checked((int)dst.Denominator));
                    var oldMux=mux.BeforeRunPreparation;
                    mux.BeforeRunPreparation=delegate{
                        ValidateWorker(work,model[0]);string notice=oldMux==null?"":oldMux();
                        if(hdr!=null&&hdr.Present)
                        {
                            var a=HardwareDecodeCore.SplitArguments(mux.DirectArguments);
                            int index=a.IndexOf("-i");if(index<0||a[index+1]!=coded)throw new InvalidDataException("RIFE HDR IVF mux input changed.");
                            a[index+1]="pipe:0";mux.DirectArguments=SharedFrucCore.JoinArguments(a);mux.PipeProducerPath=typeof(Program).Assembly.Location;
                            mux.PipeProducerArguments=SharedFrucCore.JoinArguments(new[]{"--av1-hdr-ivf-stream",coded,hdr.Av1Config()});
                        }
                        return notice;
                    };
                }
                var validation=req.PostRunValidation;
                req.PostRunValidation=delegate{
                    ValidateWorker(work,model[0]);
                    string error=validation==null?"":validation();if(!string.IsNullOrEmpty(error))return error;
                    string final=req.PreviewFinalStagingPath??req.OutputFiles[0],json,detail;
                    if(!SharedFrucCore.Run(probe,SharedFrucCore.JoinArguments(new[]{"-v","error","-show_entries",MediaProbeInfo.ProbeEntries,"-of","json",final}),15000,out json,out detail))
                        return "RIFE filtered final probe failed: "+detail;
                    var actual=MediaProbeInfo.Parse(final,json);
                    if(actual.VideoCodec!=codec.ToLowerInvariant()||AudioOutputCore.Tracks(actual).Count!=AudioOutputCore.Tracks(info).Count)
                        return "RIFE filtered final codec/audio-track mismatch.";
                    if(codec=="H264"?(actual.PixelFormat!="yuv420p"&&actual.PixelFormat!="yuvj420p"):actual.PixelFormat!="yuv420p10le")
                        return "RIFE filtered final bit depth mismatch.";
                    if(hdrSdr&&(actual.ColorTransfer!="bt709"||actual.ColorPrimaries!="bt709"||actual.ColorSpace!="bt709"||actual.ColorRange!="tv"))
                        return "RIFE filtered HDR-to-SDR output color signal mismatch.";
                    if(hdr!=null)hdr.Verify(SvtHdr10Core.Trace(normal,final),av1);
                    if(hdrSdr&&RifeHdrMetadata.Read(SvtHdr10Core.Trace(normal,final),av1).Present)
                        return "RIFE HDR-to-SDR output retained stale HDR static metadata.";
                    return "";
                };
                if(VfrCandidateHostCore.Enabled)req.PostRunClockValidation=delegate(Func<bool> cancelled){
                    string final=req.PreviewFinalStagingPath??req.OutputFiles[0];
                    return VfrCandidateHostCore.VerifyOutputGrid(probe,final,RifeHevcCore.OutputFrameCount(work),dst,cancelled);
                };
                req.ExecutionNotice=(req.ExecutionNotice??"")+"\n[RIFE] "+model[1]+" existing filter graph; D3D11/CUDA/Vulkan bridge; one video encode; no raw frame pipe or intermediate video encode."+(RifeHevcCore.DirectSourceCodec(info.VideoCodec)?"":" Source "+info.VideoCodec+" uses FFmpeg CUDA hardware decoding.")+"\n[RIFE] Special FFmpeg: "+ff;
                prepared=tail;return true;
            }
            catch(Exception ex){if(tail!=null)BridgeExecutionCore.CleanupTemporaryFiles(tail.ExecutionRequest);reason="RIFE filtered graph: "+ex.Message;return false;}
        }
    }

    // H.273 non-constant luminance color matrices. Keep transfer-encoded RGB
    // for the accepted RIFE model; no implicit conversion to BT.709 or linear light.
    internal sealed class RifeSignalCore
    {
        internal string Matrix, Primaries, Transfer, Range;
        internal uint MatrixId, PrimariesId, TransferId;
        internal bool Full { get { return Range=="pc"; } }
        internal bool Hdr { get { return TransferId==16||TransferId==18; } }
        static string Known(string value)
        {return string.IsNullOrEmpty(value)||value=="unknown"||value=="unspecified"||value=="reserved"?"bt709":value;}
        static uint Code(string name,string[] names,uint[] ids)
        {
            int i=Array.IndexOf(names,name);
            if(i<0)throw new InvalidDataException("Unsupported RIFE color signal: "+name);
            return ids[i];
        }
        internal static RifeSignalCore Resolve(MediaProbeInfo info)
        {
            var s=new RifeSignalCore{Matrix=Known(info.ColorSpace),Primaries=Known(info.ColorPrimaries),
                Transfer=Known(info.ColorTransfer),Range=G04cLutCore.RangeCode(info)};
            s.MatrixId=Code(s.Matrix,new[]{"bt709","fcc","bt470bg","smpte170m","smpte240m","bt2020nc"},new uint[]{1,4,5,6,7,9});
            s.PrimariesId=Code(s.Primaries,new[]{"bt709","bt470m","bt470bg","smpte170m","smpte240m","film","bt2020","smpte428","smpte431","smpte432","jedec-p22"},new uint[]{1,4,5,6,7,8,9,10,11,12,22});
            s.TransferId=Code(s.Transfer,new[]{"bt709","gamma22","gamma28","smpte170m","smpte240m","linear","log100","log316","iec61966-2-4","bt1361e","iec61966-2-1","bt2020-10","bt2020-12","smpte2084","smpte428","arib-std-b67"},new uint[]{1,4,5,6,7,8,9,10,11,12,13,14,15,16,17,18});
            if(info.PixelFormat=="yuvj420p")s.Range="pc";
            if(s.Hdr&&(info.PixelFormat!="yuv420p10le"||s.MatrixId!=9||s.PrimariesId!=9))
                throw new InvalidDataException("RIFE HDR preserve needs 10-bit BT.2020 non-constant-luminance PQ/HLG.");
            return s;
        }
        internal string Config(RifeHdrMetadata hdr)
        {
            uint[] v=new uint[18];v[0]=MatrixId;v[1]=PrimariesId;v[2]=TransferId;v[3]=Full?1u:0u;
            if(hdr!=null)hdr.FillHevc(v);
            return string.Join(",",Array.ConvertAll(v,n=>n.ToString(CultureInfo.InvariantCulture)));
        }
        internal bool Matches(MediaProbeInfo i)
        {return i.ColorRange==Range&&i.ColorSpace==Matrix&&i.ColorPrimaries==Primaries&&i.ColorTransfer==Transfer;}
        public override string ToString(){return Matrix+"/"+Primaries+"/"+Transfer+" "+Range.ToUpperInvariant();}
    }

    // Source prefix proof from the existing compressed trace_headers path.
    // Store native units in both codecs, converting only when the codecs differ.
    internal sealed class RifeHdrMetadata
    {
        static readonly string[] Av1Keys={"max_cll","max_fall","primary_chromaticity_x[0]","primary_chromaticity_y[0]","primary_chromaticity_x[1]","primary_chromaticity_y[1]","primary_chromaticity_x[2]","primary_chromaticity_y[2]","white_point_chromaticity_x","white_point_chromaticity_y","luminance_max","luminance_min"};
        static readonly string[] HevcKeys={"max_content_light_level","max_pic_average_light_level","display_primaries_x[2]","display_primaries_y[2]","display_primaries_x[0]","display_primaries_y[0]","display_primaries_x[1]","display_primaries_y[1]","white_point_x","white_point_y","max_display_mastering_luminance","min_display_mastering_luminance"};
        readonly long?[] values;readonly bool av1;
        readonly decimal?[] container=new decimal?[12];
        RifeHdrMetadata(long?[] v,bool a){values=v;av1=a;}
        static bool Has(string trace,string key)
        {return System.Text.RegularExpressions.Regex.IsMatch(trace,@"(?m)^.*?\]\s+\d+\s+"+System.Text.RegularExpressions.Regex.Escape(key)+@"\s+[01]+\s*=\s*\d+\s*$");}
        internal static RifeHdrMetadata Read(string trace,bool av1)
        {
            string[] keys=av1?Av1Keys:HevcKeys;var v=new long?[12];
            // No invented defaults. Partial groups and conflicting repetitions fail.
            foreach(var group in new[]{new[]{0,2},new[]{2,12}})
            {
                bool present=false;for(int n=group[0];n<group[1];n++)present|=Has(trace,keys[n]);
                if(!present)continue;
                for(int n=group[0];n<group[1];n++)
                {
                    long x=SvtHdr10Core.Field(trace,keys[n]);
                    if(x<0||x>(n>=10?(long)uint.MaxValue:n>=2&&!av1?50000:65535))
                        throw new InvalidDataException("RIFE HDR static field out of range: "+keys[n]);
                    v[n]=x;
                }
            }
            return new RifeHdrMetadata(v,av1);
        }
        static decimal Units(int n,bool av1)
        {return n<2?1m:n<10?(av1?65536m:50000m):av1?(n==10?256m:16384m):10000m;}
        static decimal Rational(object value)
        {
            string[] p=Convert.ToString(value,CultureInfo.InvariantCulture).Split('/');
            decimal a,b=1;
            if(p.Length>2||!decimal.TryParse(p[0],NumberStyles.Number,CultureInfo.InvariantCulture,out a)||
                (p.Length==2&&(!decimal.TryParse(p[1],NumberStyles.Number,CultureInfo.InvariantCulture,out b)||b<=0))||a<0)
                throw new InvalidDataException("Invalid HDR static metadata rational.");
            return a/b;
        }
        // FFprobe exposes container-level MDCV/CLLI as stream side data.
        // Reconcile both sources. Missing complete groups can be taken from
        // the container, but contradictory fields must not be silently chosen.
        internal void MergeContainer(string json)
        {
            var doc=new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(json) as Dictionary<string,object>;
            if(doc==null||!doc.ContainsKey("streams"))throw new InvalidDataException("Invalid HDR stream side-data report.");
            var streams=doc["streams"] as object[];
            if(streams==null||streams.Length!=1)throw new InvalidDataException("Missing HDR stream side-data report.");
            var stream=streams[0] as Dictionary<string,object>;
            object list;
            if(stream==null||!stream.TryGetValue("side_data_list",out list))return;
            var sides=list as object[];
            if(sides==null)throw new InvalidDataException("Invalid HDR stream side-data list.");
            foreach(object item in sides)
            {
                var side=item as Dictionary<string,object>;object type;
                if(side==null||!side.TryGetValue("side_data_type",out type))continue;
                string name=Convert.ToString(type,CultureInfo.InvariantCulture);
                int first;string[] fields;
                if(name=="Content light level metadata"){first=0;fields=new[]{"max_content","max_average"};}
                else if(name=="Mastering display metadata"){first=2;fields=new[]{"red_x","red_y","green_x","green_y","blue_x","blue_y","white_point_x","white_point_y","max_luminance","min_luminance"};}
                else continue;
                for(int k=0;k<fields.Length;k++)
                {
                    int n=first+k;object raw;
                    if(!side.TryGetValue(fields[k],out raw))throw new InvalidDataException("Incomplete container HDR metadata: "+fields[k]);
                    decimal actual=Rational(raw);
                    if(n>=2&&n<10&&actual>1)throw new InvalidDataException("Container HDR chromaticity out of range.");
                    if(container[n].HasValue&&container[n].Value!=actual)throw new InvalidDataException("Conflicting container HDR metadata.");
                    if(values[n].HasValue&&Math.Abs(actual*Units(n,av1)-values[n].Value)>0.5m)
                        throw new InvalidDataException("Container/bitstream HDR metadata conflict: "+fields[k]);
                    container[n]=actual;
                }
            }
        }
        long? Value(int n,bool toAv1)
        {
            if(!values[n].HasValue&&!container[n].HasValue)return null;
            decimal converted=values[n].HasValue?(decimal)values[n].Value*Units(n,toAv1)/Units(n,av1):container[n].Value*Units(n,toAv1);
            long x=checked((long)Math.Round(converted,0,MidpointRounding.AwayFromZero));
            if(x>(n>=10?(long)uint.MaxValue:n<2||toAv1?65535:50000))throw new InvalidDataException("RIFE HDR field cannot be represented in output codec.");
            return x;
        }
        internal void FillHevc(uint[] v)
        {
            v[4]=Value(2,false).HasValue?1u:0u;v[5]=Value(0,false).HasValue?1u:0u;
            int[] map={4,5,6,7,2,3,8,9,10,11,0,1};
            for(int i=0;i<map.Length;i++)v[i+6]=checked((uint)(Value(map[i],false)??0));
        }
        internal string HevcFilterConfig()
        {
            var v=new uint[18];FillHevc(v);var values=new List<string>();
            for(int i=4;i<v.Length;i++)values.Add(v[i].ToString(CultureInfo.InvariantCulture));
            return string.Join("/",values.ToArray());
        }
        internal string Av1Config()
        {return string.Join(",",Array.ConvertAll(new[]{0,1,2,3,4,5,6,7,8,9,10,11},n=>Value(n,true).HasValue?Value(n,true).Value.ToString(CultureInfo.InvariantCulture):"-"));}
        internal bool Present {get{return Value(0,av1).HasValue||Value(2,av1).HasValue;}}
        internal void Verify(string trace,bool outputAv1)
        {
            var actual=Read(trace,outputAv1);
            for(int n=0;n<values.Length;n++)if(actual.values[n]!=Value(n,outputAv1))
                throw new InvalidDataException("RIFE output HDR static metadata mismatch: "+Av1Keys[n]);
        }
    }

    // P04-B: explicit development production contract. UI/CLI selection is P04-E.
    // The frozen worker consumes compressed packets and returns encoded HEVC only.
    // FP16 catalog pinned to AiFrameGenerator v1.0.2 ModelRegistry.
    internal static class RifeModelCore
    {
        internal const string Default="rife-v4.6";
        internal const string Key="FG_RIFE_MODEL";
        internal static readonly string[][] Models={
            new[]{"rife-v4.6","RIFE 4.6","rife-v4.6-flow-fp16.onnx","bc043280edee97eb5075221b8508e81daad363b6791c213def8a334b44868fe9","64"},
            new[]{"rife-v4.7","RIFE 4.7","rife-v4.7-flow-fp16.onnx","15856a1e119db4f7182578cf01a578dbfacc6db60accbfabf0226551c6be8eae","64"},
            new[]{"rife-v4.9","RIFE 4.9","rife-v4.9-flow-fp16.onnx","68ce7e2dda3e210df8da14922bd00a18c2f1352c227fb7985e0c5191986e530e","64"},
            new[]{"rife-v4.10","RIFE 4.10","rife-v4.10-flow-fp16.onnx","d2d954e585987cbaa12ef2624b3136b420c72fa943e1fe03bf0b2a42dc133738","64"},
            new[]{"rife-v4.22","RIFE 4.22","rife-v4.22-flow-fp16.onnx","8c956a00f23687d2d210d3f91b5e85a91d584fd97c08a00624b82f9c3cd76d08","64"},
            new[]{"rife-v4.22.lite","RIFE 4.22 lite","rife-v4.22.lite-flow-fp16.onnx","191eddb16285a72f9c6a03fd4c8453272060d8c7bc649347ccd5d3d6f002be79","64"},
            new[]{"rife-v4.25","RIFE 4.25","rife-v4.25-flow-fp16.onnx","d3230c9a44e296fc48eee80fbc5a2919586bd938a67736d8e5aa4ad78bcb2359","64"},
            new[]{"rife-v4.25.lite","RIFE 4.25 lite","rife-v4.25.lite-flow-fp16.onnx","d15034ae4418b77fcee22d631da18e79c921b987ef06ba853dc749edee37b1bf","128"},
            new[]{"rife-v4.26","RIFE 4.26","rife-v4.26-flow-fp16.onnx","e25a4cad9d91987de159de988391ecdae1aa314468c9aa721530d029b779ab6b","64"}
        };
        internal static string[] Find(string id)
        {
            if(string.IsNullOrEmpty(id))id=Default;
            foreach(var model in Models)if(model[0]==id)return model;
            throw new InvalidDataException("Unknown RIFE FP16 model: "+id);
        }
        internal static string[] Resolve(IDictionary<string,string> state)
        {string id;return Find(state!=null&&state.TryGetValue(Key,out id)?id:Default);}
        internal static string FileTag(string[] model){return model[0]==Default?"":"_"+model[0].Substring(5);}
        internal static string FlowWidth(string[] model){return model[4]=="128"?"896":"832";}
        internal static string FlowHeight(string[] model){return model[4]=="128"?"512":"448";}
    }

    internal static class RifeHevcCore
    {
        internal const string Engine = "RIFE";
        private static string Get(IDictionary<string,string> s,string k)
        { string v; return s!=null && s.TryGetValue(k,out v) ? (v??"") : ""; }
        internal static bool Selected(IDictionary<string,string> s)
        { return Get(s,"FG_SVP_INTERPOLATE")=="1" && string.Equals(Get(s,"FG_INTERPOLATION_ENGINE"),Engine,StringComparison.OrdinalIgnoreCase); }
        internal static string WorkerDirectory(string root,IDictionary<string,string> state)
        { string v=Get(state,"FG_RIFE_WORKER_DIR");return Path.GetFullPath(v.Length==0?Path.Combine(root,"_RifeWorker"):v); }
        // Only the standalone compressed worker has a fixed codec boundary.
        // Other codecs use the existing FFmpeg CUDA graph; scale_cuda rejects software frames.
        internal static bool DirectSourceCodec(string codec)
        { return codec=="h264"||codec=="hevc"||codec=="av1"; }
        internal static string PersistentCacheDirectory(string root)
        { return Path.GetFullPath(Path.Combine(root,"_RifeCache")); }
        internal static string TensorRtDirectory(string root,IDictionary<string,string> state)
        { string v=Get(state,"FG_RIFE_TRT_DIR");return Path.GetFullPath(v.Length==0?Path.Combine(WorkerDirectory(root,state),"TensorRT"):v); }
        // UI readiness is a cheap presence check, not a claim of GPU/TensorRT support.
        // Actual worker startup and pinned hashes remain mandatory for execution.
        internal static string DependencyReason(string root,HardwareCapabilitySnapshot caps,string modelId)
        {
            if(caps==null||!caps.Ready)return "RIFE: hardware detection pending.";
            if(!caps.HevcAvailable&&!caps.H264Available&&!caps.Av1Available)return "RIFE: no supported hardware encoder.";
            string[] model;try{model=RifeModelCore.Find(modelId);}catch(Exception ex){return ex.Message;}
            string worker=WorkerDirectory(root,null),trt=TensorRtDirectory(root,null);
            foreach(string name in new[]{"FGS_RifeSupervisor.exe","AIVideoFrameGeneration.Capture.exe","AIVideoFrameGeneration.Capture.dll","FGS_RifeNvdec.dll","FGS_RifeNvenc.dll","FGS_RifeGpuBridge.dll","InterpolatIt.Core.dll","models/"+model[2]})
                if(!File.Exists(Path.Combine(worker,name)))return "RIFE dependency missing: "+Path.Combine(worker,name);
            foreach(string name in new[]{"nvinfer_10.dll","nvonnxparser_10.dll"})
                if(!File.Exists(Path.Combine(trt,name)))return "RIFE external TensorRT 10.14.1.48 missing: "+Path.Combine(trt,name);
            return "";
        }
        internal static bool TrySourceRate(MediaProbeInfo info,out InterpolationFrameRate rate,out string error)
        {return InterpolationFrameRateCore.TryNominalSourceRate(info,240,out rate,out error);}
        // UI and execution use the same source/field-rate boundary. Multipliers
        // are still relative to the source stream rate, not the doubled bob rate.
        internal static bool TryTargetRate(MediaProbeInfo info,string requested,out InterpolationFrameRate target,out string error)
        {
            if(VfrCandidateHostCore.Enabled&&(info==null||!info.IsInterlaced))
                return VfrCandidateHostCore.TryTarget(info,requested,100000000,out target,out error);
            InterpolationFrameRate sourceRate=null;target=null;
            if(info!=null&&!TrySourceRate(info,out sourceRate,out error))return false;
            if(!InterpolationFrameRateCore.TryParse(requested,sourceRate==null?"":sourceRate.Rational,out target,out error))return false;
            if(target.Fps>240){error="Invalid RIFE target FPS (maximum 240).";return false;}
            double source=sourceRate==null?0:sourceRate.Fps*(info.IsInterlaced?2:1);
            if(source>0&&target.Fps<=source){error="RIFE target FPS must exceed the progressive/field-rate source.";return false;}
            return true;
        }
        private static bool OffOrDefault(string s,string expected)
        { return s.Length==0 || string.Equals(s,expected,StringComparison.OrdinalIgnoreCase); }
        private static string Number(double value) { return value.ToString("0.#########",CultureInfo.InvariantCulture); }
        internal static string Admission(MediaProbeInfo info,IDictionary<string,string> state,HardwareCapabilitySnapshot caps,bool noReencode)
        {
            string codec=Get(state,"FG_MODE");
            if(noReencode || (codec!="HEVC"&&codec!="H264"&&codec!="AV1"))return "RIFE requires hardware H.264/HEVC/AV1 re-encoding.";
            bool metadataGrain=codec=="AV1"&&SharedGrainCore.IsEnabled(state)&&SharedGrainCore.Engine(state)=="NATIVE";
            if(metadataGrain)
            {
                if(WorkshopTaskTable.Selected(state)&&info!=null&&info.Identity==null)return "Workshop target identity missing.";
                string tag,error;var grain=new List<string>();
                if(!NativeAv1GrainReplaceCore.TryBuildGrainArgs(Get(state,"FG_AV1_GRAIN_MODE"),state,grain,out tag,out error))return error;
            }
            if(Get(state,"FG_ENCODE_PREVIEW")=="1")return "RIFE direct worker requires the shared compressed preview preparation first.";
            if(info==null || !info.HasVideo || info.IsInterlaced ||
                (info.FieldOrder!="" && info.FieldOrder!="unknown" && info.FieldOrder!="progressive"))
                return "RIFE NVDEC route requires progressive input; deinterlace graph interop is not connected.";
            if(!DirectSourceCodec(info.VideoCodec))return "RIFE direct NVDEC requires H.264, HEVC or AV1.";
            if(info.PixelFormat!="yuv420p" && info.PixelFormat!="yuvj420p" && info.PixelFormat!="yuv420p10le")return "RIFE P04-B requires 8/10-bit 4:2:0 source.";
            if(info.Width<2 || info.Height<2 || info.Width>16384 || info.Height>16384 || (info.Width&1)!=0 || (info.Height&1)!=0)
                return "RIFE D3D11 feature-level 11 requires even dimensions within 16384x16384; NVDEC/NVENC enforce actual GPU caps.";
            if(!OffOrDefault(info.SampleAspectRatio,"1:1") && info.SampleAspectRatio!="N/A" && info.SampleAspectRatio!="0:1")
                return "RIFE P04-B does not yet preserve non-square pixel aspect ratio.";
            try { RifeSignalCore.Resolve(info); RifeModelCore.Resolve(state); } catch(Exception ex){return ex.Message;}
            if(info.IsHdr&&(Get(state,"FG_HDR_POLICY")=="SDR"||(codec=="H264"&&Get(state,"FG_HDR_POLICY")!="PRESERVE")))
                return "RIFE HDR-to-SDR requires the existing Vulkan tone-map graph interop (not connected).";
            if(info.IsHdr&&codec=="H264")return "HDR preserve requires HEVC/AV1 Main10.";
            if(info.ColorRange!="" && info.ColorRange!="unknown" && info.ColorRange!="unspecified" && info.ColorRange!="tv" && info.ColorRange!="pc")
                return "Unsupported RIFE source range.";
            if((SharedGrainCore.IsEnabled(state)&&!metadataGrain) || PreprocessingCore.Enabled(state) || ResizeCore.Enabled(state) ||
                Get(state,"FG_CINEMATIC_FRAME")=="1" || Get(state,CinematicFrameCore.CinematicBarsEnvironment)=="1" ||
                !OffOrDefault(Get(state,"FG_FILM_BORDER_MODE"),"OFF") || Get(state,"FG_SUBTITLE")=="1" ||
                Get(state,"FG_COLOR_ENABLED")=="1" || ColorGrade.Parse(Get(state,ColorGrade.StateKey)).IsActive ||
                !string.IsNullOrEmpty(Get(state,"FG_LUT_PATH")))
                return "RIFE does not yet admit pixel filters, pixel grain or subtitle burn-in; copied MKV subtitles are supported.";
            if(caps==null || !caps.Ready || !(codec=="AV1"?caps.Av1Available:codec=="H264"?caps.H264Available:caps.HevcAvailable))
                return "RIFE requires a ready "+codec+" hardware capability result.";
            try
            {
                InterpolationFrameRate target;
                string error;
                if(!TryTargetRate(info,Get(state,"FG_INTERPOLATION_TARGET_FPS"),out target,out error))return error;
                long bitrate=ResolveBitrate(info,state,target);
                NativeHevcCore.SerializeRifeEncoderOptions(NativeHevcCore.BuildRifeEncoderOptions(state,caps,bitrate),codec);
            }
            catch(Exception ex){return ex.Message;}
            if(!OffOrDefault(Get(state,"FG_RIFE_OUTPUT_MODE"),"GpuInput") || !OffOrDefault(Get(state,"FG_RIFE_BACKEND"),"TensorRT"))
                return "RIFE P04-B only permits GpuInput + TensorRT; no batch or fallback.";
            if(Get(state,"FG_CONTAINER")!="MKV" && Get(state,"FG_CONTAINER")!="MP4")return "RIFE requires MKV or MP4 output.";
            return "";
        }
        private static long ResolveBitrate(MediaProbeInfo info,IDictionary<string,string> state,InterpolationFrameRate target)
        {
            if(NvencRateControlCore.IsCq(state))return 0;
            long bitrate;
            if(!long.TryParse(Get(state,"FG_BITRATE"),NumberStyles.Integer,CultureInfo.InvariantCulture,out bitrate)||bitrate<=0)
                throw new InvalidDataException("Invalid HEVC bitrate.");
            if(Get(state,"FG_BITRATE_MODE")=="AUTO")
                bitrate=BitrateRecommendationCore.GetRecommendedBitrate(Get(state,"FG_MODE")=="AV1"?0:Get(state,"FG_MODE")=="H264"?2:1,info.Width,info.Height,target.Fps,Get(state,"FG_HIGH_MOTION")=="1");
            return bitrate;
        }
        internal static List<string> BuildMux(string coded,string source,string output,IDictionary<string,string> state,MediaProbeInfo info)
        {
            bool mkv=Get(state,"FG_CONTAINER")=="MKV";
            var args=new List<string>{"-hide_banner","-nostdin","-xerror","-stats","-progress","pipe:2","-stats_period","0.5","-n",
                "-i",coded,"-i",source,"-map","0:v:0","-map","1:a?","-map_metadata","1","-map_chapters","1","-c:v","copy"};
            if(mkv)args.AddRange(new[]{"-map","1:s?","-map","1:t?","-c:a","copy","-c:s","copy","-c:t","copy"});
            else {args.AddRange(new[]{"-c:a","aac","-b:a","256k"});if(Get(state,"FG_MODE")=="HEVC")args.AddRange(new[]{"-tag:v","hvc1"});Mp4FaststartCore.Add(args,state);}
            args.Add(output);
            AudioOutputCore.Apply(args,state,info,mkv,false,false);
            return args;
        }
        internal static bool TryPrepare(string root,string source,MediaProbeInfo info,IDictionary<string,string> state,
            HardwareCapabilitySnapshot caps,out BridgePreparedExecution prepared,out string reason)
        {
            prepared=null;reason=Admission(info,state,caps,false);
            if(reason.Length!=0)return false;
            try
            {
                bool exact=VfrCandidateHostCore.Enabled;
                InterpolationFrameRate src=null,dst;
                if((!exact&&!TrySourceRate(info,out src,out reason)) ||
                   !TryTargetRate(info,Get(state,"FG_INTERPOLATION_TARGET_FPS"),out dst,out reason))return false;
                if((!exact&&(dst.Fps<=src.Fps || src.Fps>240 || src.Numerator>100000000 || src.Denominator>100000000)) ||
                    dst.Fps>240 || dst.Numerator>100000000 || dst.Denominator>100000000)
                    throw new InvalidDataException("RIFE target exceeds the selected worker clock contract.");
                string sourceRate=exact?VfrCandidateHostCore.SourceNominal(info,true):src.Rational;
                double duration;
                if(!double.TryParse(info.Duration,NumberStyles.Float,CultureInfo.InvariantCulture,out duration) || double.IsNaN(duration) || double.IsInfinity(duration) || duration<=0)
                    throw new InvalidDataException("RIFE requires a known positive source duration.");
                var cfg=new FgsConfig(root,null);cfg.Load();
                string ff=Path.GetFullPath(Path.Combine(cfg.Get("FFMPEG_DIR"),"ffmpeg.exe")),probe=Path.Combine(Path.GetDirectoryName(ff),"ffprobe.exe");
                var model=RifeModelCore.Resolve(state);
                string runtime=WorkerDirectory(root,state);
                string trt=TensorRtDirectory(root,state);
                string supervisor=Path.Combine(runtime,"FGS_RifeSupervisor.exe"),worker=Path.Combine(runtime,"AIVideoFrameGeneration.Capture.exe"),models=Path.Combine(runtime,"models");
                foreach(string p in new[]{ff,probe,supervisor,worker,Path.ChangeExtension(worker,".dll"),Path.Combine(runtime,"FGS_RifeNvenc.dll"),
                    Path.Combine(runtime,"FGS_RifeNvdec.dll"),Path.Combine(runtime,"InterpolatIt.Core.dll"),Path.Combine(models,model[2]),
                    Path.Combine(trt,"nvinfer_10.dll"),Path.Combine(trt,"nvonnxparser_10.dll")})
                    if(!File.Exists(p))throw new FileNotFoundException("RIFE dependency missing (no fallback): "+p);
                RequireSha(Path.Combine(runtime,"InterpolatIt.Core.dll"),"7bad7065cb24daed6938c002b21826125260cfaf31b8886ceb88d702a5c0f429");
                RequireSha(Path.Combine(models,model[2]),model[3]);
                RequireSha(Path.Combine(trt,"nvinfer_10.dll"),"19add82021f3e5e84eb4c85bf3fc56137bc8fc4932ba1baa694285a7ee27bf80");
                RequireSha(Path.Combine(trt,"nvonnxparser_10.dll"),"702a9de2a4282a4e08875a31f6e08256c2dbb11ed7f054f38cbdd746e52a14d8");
                if(exact)VfrCandidateHostCore.RequireRifeRuntime(runtime);
                // Rotation metadata would otherwise be dropped by the frozen -noautorotate worker.
                string rotation,probeError;
                if(!SharedFrucCore.Run(probe,SharedFrucCore.JoinArguments(new[]{"-v","error","-select_streams","v:0","-show_entries","stream_side_data=rotation:stream_tags=rotate","-of","default=noprint_wrappers=1",source}),15000,out rotation,out probeError))
                    throw new InvalidDataException("RIFE rotation probe failed: "+probeError);
                foreach(string line in rotation.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries))
                {
                    int eq=line.IndexOf('=');double angle;
                    if(eq<0 || !double.TryParse(line.Substring(eq+1),NumberStyles.Float,CultureInfo.InvariantCulture,out angle) || angle!=0)
                        throw new InvalidDataException("RIFE P04-B cannot preserve source rotation metadata: "+line);
                }
                string outDir=Get(state,"FG_OUTPUT_MODE")=="CUSTOM"?Get(state,"FG_OUTPUT_CUSTOM_DIR"):Path.GetDirectoryName(source);
                if(string.IsNullOrWhiteSpace(outDir))throw new InvalidDataException("RIFE output directory missing.");
                outDir=Path.GetFullPath(outDir);Directory.CreateDirectory(outDir);
                string drive=Path.GetPathRoot(outDir);
                if(string.Equals(drive,@"Z:\",StringComparison.OrdinalIgnoreCase) || new DriveInfo(drive).DriveType!=DriveType.Fixed)
                    throw new InvalidDataException("RIFE temporary work requires a fixed physical disk.");
                string ext=Get(state,"FG_CONTAINER")=="MKV"?".mkv":".mp4";
                string codec=Get(state,"FG_MODE");
                bool isAv1=codec=="AV1",isH264=codec=="H264";
                var signal=RifeSignalCore.Resolve(info);
                RifeHdrMetadata hdr=null;
                if(signal.Hdr)
                {
                    if(info.VideoCodec!="hevc"&&info.VideoCodec!="av1")throw new InvalidDataException("RIFE HDR static prefix supports HEVC and AV1 source bitstreams.");
                    hdr=RifeHdrMetadata.Read(SvtHdr10Core.Trace(ff,source),info.VideoCodec=="av1");
                    string sideData,sideError;
                    if(!SharedFrucCore.Run(probe,SharedFrucCore.JoinArguments(new[]{"-v","error","-select_streams","v:0","-show_entries","stream_side_data","-of","json",source}),15000,out sideData,out sideError))
                        throw new InvalidDataException("RIFE HDR stream side data probe failed: "+sideError);
                    hdr.MergeContainer(sideData);
                }
                string signalConfig=signal.Config(isAv1?null:hdr);
                var grainArgs=new List<string>();string grainTag="",grainMode=Get(state,"FG_AV1_GRAIN_MODE");
                bool metadataGrain=isAv1&&SharedGrainCore.IsEnabled(state),workshop=metadataGrain&&WorkshopTaskTable.Selected(state);
                if(workshop&&!File.Exists(Get(state,"FG_AV1_GRAIN_TABLE")+".meta"))throw new InvalidDataException("Workshop target metadata missing.");
                BridgeExecutionStage workshopApply=null;List<string> workshopArgs=null;
                string grav="";
                int grainPercent=100;
                if(metadataGrain)
                {
                    if(!NativeAv1GrainReplaceCore.TryBuildGrainArgs(grainMode,state,grainArgs,out grainTag,out reason))return false;
                    grainPercent=Av1GrainStrengthCore.Read(state);
                    if(grainPercent!=100)grainTag+="_GS"+grainPercent.ToString(CultureInfo.InvariantCulture);
                    grav=Path.GetFullPath(cfg.Get("GRAV1SYNTH"));
                    if(!File.Exists(grav))throw new FileNotFoundException("RIFE AV1 grain tool missing: "+grav);
                }
                long bitrate=ResolveBitrate(info,state,dst);
                var encoderArgs=NativeHevcCore.BuildRifeEncoderOptions(state,caps,bitrate);
                string encoderConfig=NativeHevcCore.SerializeRifeEncoderOptions(encoderArgs,codec);
                string selection=Get(state,"FG_SPEED").ToUpperInvariant();
                string speed=selection=="STANDARD"?"STD":selection=="UHQ"?"UHQ":"FAST";
                string output=MediaOutputPath.FromFileName(outDir,Path.GetFileNameWithoutExtension(source)+"_"+(isH264?"H264_NVENC":codec)+"_"+speed+"_"+NvencRateControlCore.FileToken(state,bitrate)+"_RIFE"+dst.Label+"p"+RifeModelCore.FileTag(model)+(metadataGrain?"_GS_"+grainTag:"")+ext);
                if(File.Exists(output))throw new IOException("Native output already exists: "+output);
                string staging=MediaOutputPath.Temporary(outDir,"__FGS_RIFE_",ext);
                string work=Path.Combine(outDir,"__FGS_RIFE_WORK_"+Guid.NewGuid().ToString("N"));
                string coded=Path.Combine(work,isAv1?"coded.ivf":"coded.mkv"),cache=PersistentCacheDirectory(root);
                var environment=new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);
                if(!NvencRateControlCore.IsCq(state))environment["FG_BITRATE"]=bitrate.ToString(CultureInfo.InvariantCulture);
                // Never inherit prototype mode or startup-probe settings from the parent.
                var fixedEnv=new Dictionary<string,string>{
                    {"AFG_OUTPUT",work},{"AFG_FFMPEG",ff},{"AFG_VIDEO",source},{"AFG_RESULT",coded},
                    {"AFG_START","0"},{"AFG_DURATION","0"},{"AFG_BACKEND","TensorRT"},{"AFG_MODEL",model[0]},
                    {"AFG_SIGNAL_CONFIG",signalConfig},{"AFG_ENCODER_CONFIG",encoderConfig},{"AFG_QP",""},{"AFG_WIDTH",info.Width.ToString(CultureInfo.InvariantCulture)},{"AFG_HEIGHT",info.Height.ToString(CultureInfo.InvariantCulture)},
                    {"AFG_FLOW_W",RifeModelCore.FlowWidth(model)},{"AFG_FLOW_H",RifeModelCore.FlowHeight(model)},{"AFG_CUT","1"},{"AFG_AUDIO","0"},{"AFG_OUTPUT_MODE","GpuInput"},
                    {"AFG_SOURCE_RATE",sourceRate},{"AFG_TARGET_RATE",dst.Rational},{"AFG_SOURCE_CLOCK",exact?"auto":"cfr"},{"AFG_FFPROBE",exact?probe:""},{"AFG_MODELS",models},{"AFG_TRT",trt},{"AFG_CACHE",cache},{"FGS_RIFE_CACHE_ROOT",cache},
                    {"AFG_SOURCE_DEPTH",info.PixelFormat=="yuv420p10le"?"10":"8"},{"AFG_SOURCE_FULL",signal.Full?"1":"0"},
                    {"AFG_SOURCE_CODEC",info.VideoCodec},{"AFG_STARTUP_PROBE","0"},{"TEMP",work},{"TMP",work}};
                foreach(var pair in fixedEnv)environment[pair.Key]=pair.Value;
                var request=new BridgeExecutionRequest{
                    ToolPath=supervisor,WorkingDirectory=runtime,InputFiles=new List<string>{source},OutputFiles=new List<string>{output},
                    Environment=environment,DirectProcess=true,ProgressDurationSeconds=duration,PreviewFinalStagingPath=staging,SkipPreviewSpool=true,
                    ExecutionNotice="[RIFE] NVDEC -> "+model[1]+" TensorRT ("+(info.PixelFormat=="yuv420p10le"?"RGBA16 UNORM full-resolution synthesis":"BGRA8 full-resolution synthesis")+") -> NVENC "+codec+(isH264?" High NV12":" Main10 P010")+" "+signal+"; "+SharedFrucCore.JoinArguments(encoderArgs)+
                        "; source "+sourceRate+" (nominal="+info.NominalFrameRate+", average="+info.AvgFrameRate+", clock="+(exact?"auto (packet proof)":"cfr")+") -> "+dst.Rational+"; no fallback or full-resolution host frames; compressed video-only workfile then stream-copy mux."
                };
                var first=new BridgeExecutionStage{ToolPath=supervisor,WorkingDirectory=runtime,
                    DirectArguments=SharedFrucCore.JoinArguments(new[]{worker,runtime,work,Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture),"-"}),
                    ProgressDurationSeconds=duration,StageCurrent=1,StageTotal=2,StageText="RIFE / NVDEC -> TensorRT -> NVENC",TelemetrySource=BridgeTelemetrySource.RifeDirect};
                first.BeforeRunPreparation=delegate{
                    if(File.Exists(output)||File.Exists(staging)||Directory.Exists(work))throw new IOException("RIFE output/work collision.");
                    Directory.CreateDirectory(work);
                    request.RifeOwnedWorkDirectory=work;
                    return "[RIFE] task-local work: "+work+"; persistent engine cache: "+cache;
                };
                var stages=new List<BridgeExecutionStage>{first};
                string muxVideo=coded;
                if(metadataGrain)
                {
                    string grainFile=Path.Combine(work,"grain.ivf"),strengthFile=Path.Combine(work,"grain-strength.ivf");
                    var applyArgs=new List<string>{"apply",coded,"-o",grainFile};
                    applyArgs.AddRange(grainArgs);applyArgs.AddRange(new[]{"--replace","-y"});
                    var apply=new BridgeExecutionStage{ToolPath=grav,WorkingDirectory=work,DirectArguments=SharedFrucCore.JoinArguments(applyArgs),ProgressDurationSeconds=duration,StageText="RIFE / AV1 Film Grain metadata"};
                    request.TemporaryFiles=new List<string>();
                    bool tableScale=!workshop&&grainPercent!=100&&grainMode=="TABLE",presetScale=grainPercent!=100&&grainMode=="PRESET";
                    if(tableScale)Av1GrainStrengthCore.AttachTableScale(apply,applyArgs,Get(state,"FG_AV1_GRAIN_TABLE"),Path.Combine(work,"scaled.tbl"),grainPercent,request.TemporaryFiles);
                    if(presetScale)Av1GrainStrengthCore.AttachPresetScale(apply,applyArgs,Path.Combine(work,"preset-scaled.tbl"),grainPercent,request.TemporaryFiles);
                    var prior=apply.BeforeRunPreparation;
                    apply.BeforeRunPreparation=delegate {
                        ValidateModelMetrics(work,coded,model[0]);ValidateEncoderMetrics(work,encoderConfig);ValidateSignalMetrics(work,signalConfig);ValidatePrecisionMetrics(work,info.PixelFormat=="yuv420p10le");
                        return prior==null?"":prior();
                    };
                    stages.Add(apply);muxVideo=grainFile;
                    if(workshop){workshopApply=apply;workshopArgs=applyArgs;}
                    if(!workshop&&grainPercent!=100&&!tableScale&&!presetScale)
                    {
                        stages.AddRange(Av1GrainStrengthCore.Stages(grav,work,delegate{return grainFile;},strengthFile,grainPercent,request.TemporaryFiles));
                        muxVideo=strengthFile;
                    }
                }
                var muxArgs=BuildMux(muxVideo,source,staging,state,info);
                var second=new BridgeExecutionStage{ToolPath=ff,WorkingDirectory=outDir,DirectArguments=SharedFrucCore.JoinArguments(muxArgs),
                    ProgressDurationSeconds=duration,StageCurrent=2,StageTotal=2,StageText="RIFE / "+codec+" stream-copy mux",RejectMatroskaTimestampJump=ext==".mkv"};
                if(workshop)
                    WorkshopTaskTable.AttachRife(workshopApply,workshopArgs,ff,Get(state,"FG_AV1_GRAIN_TABLE"),
                        coded,muxVideo,work,info,checked((int)dst.Numerator),checked((int)dst.Denominator),grainPercent,second);
                if(isAv1&&metadataGrain&&!workshop)
                    WorkshopTaskTable.AttachRifeClockVerification(second,coded,muxVideo,work,checked((int)dst.Numerator),checked((int)dst.Denominator));
                if(exact)SharedFrucCore.AttachExactRemuxTimeline(second,probe,muxVideo,source,muxArgs,"RIFE PTS",
                    delegate{return VfrCandidateHostCore.DisplayedOrigin(work);});
                else SharedFrucCore.AttachEncodedRemuxTimeline(second,probe,muxVideo,source,muxArgs,"RIFE");
                var timeline=second.BeforeRunPreparation;
                second.BeforeRunPreparation=delegate{
                    ValidateModelMetrics(work,coded,model[0]);
                    ValidateEncoderMetrics(work,encoderConfig);
                    ValidateSignalMetrics(work,signalConfig);
                    ValidatePrecisionMetrics(work,info.PixelFormat=="yuv420p10le");
                    string notice=timeline();
                    if(isAv1&&hdr!=null&&hdr.Present)
                    {
                        var args=HardwareDecodeCore.SplitArguments(second.DirectArguments);
                        int at=args.IndexOf("-i");if(at<0||args[at+1]!=muxVideo)throw new InvalidDataException("RIFE HDR mux input boundary changed.");
                        args[at+1]="pipe:0";
                        second.DirectArguments=SharedFrucCore.JoinArguments(args);
                        second.PipeProducerPath=typeof(Program).Assembly.Location;
                        second.PipeProducerArguments=SharedFrucCore.JoinArguments(new[]{"--av1-hdr-ivf-stream",muxVideo,hdr.Av1Config()});
                        notice+=" / source-proven HDR static OBUs";
                    }
                    return notice;
                };
                stages.Add(second);
                for(int i=0;i<stages.Count;i++){stages[i].StageCurrent=i+1;stages[i].StageTotal=stages.Count;}
                request.DirectStages=stages;
                request.PostRunValidation=delegate{
                    string data,error;
                    if(!SharedFrucCore.Run(probe,SharedFrucCore.JoinArguments(new[]{"-v","error","-show_entries",MediaProbeInfo.ProbeEntries,"-of","json",staging}),15000,out data,out error))
                        return "RIFE final output probe failed: "+error;
                    var actual=MediaProbeInfo.Parse(staging,data);
                    if(!actual.HasVideo || actual.VideoCodec!=codec.ToLowerInvariant() || actual.Width!=info.Width || actual.Height!=info.Height ||
                        (isH264?(actual.PixelFormat!="yuv420p"&&!(signal.Full&&actual.PixelFormat=="yuvj420p")):actual.PixelFormat!="yuv420p10le") || !signal.Matches(actual) ||
                        AudioOutputCore.Tracks(actual).Count!=AudioOutputCore.Tracks(info).Count)
                        return "RIFE final codec, signal, dimensions or audio-track count mismatch.";
                    if(hdr!=null)hdr.Verify(SvtHdr10Core.Trace(ff,staging),isAv1);
                    return "";
                };
                if(exact)request.PostRunClockValidation=delegate(Func<bool> cancelled){
                    return VfrCandidateHostCore.VerifyOutputGrid(probe,staging,OutputFrameCount(work),dst,cancelled);
                };
                request.PostRunCommit=delegate{File.Move(staging,output);};
                prepared=new BridgePreparedExecution(request,false,supervisor,request.InputFiles);
                return true;
            }
            catch(Exception ex){reason="RIFE P04-B: "+ex.Message;return false;}
        }
        [ThreadStatic] private static Dictionary<string,string> preparationHashes;
        [ThreadStatic] private static Func<bool> preparationCancelled;
        internal static void BeginPreparationHashScope(Dictionary<string,string> cache,Func<bool> cancelled)
        {preparationHashes=cache;preparationCancelled=cancelled;}
        internal static void EndPreparationHashScope()
        {preparationHashes=null;preparationCancelled=null;}
        internal static void RequireSha(string path,string expected)
        {
            if(preparationCancelled!=null && preparationCancelled())throw new OperationCanceledException();
            var file=new FileInfo(path);
            string identity=file.Length.ToString(CultureInfo.InvariantCulture)+":"+file.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture)+":"+expected;
            string cached;
            if(preparationHashes!=null&&preparationHashes.TryGetValue(file.FullName,out cached)&&cached==identity)return;
            using(var sha=System.Security.Cryptography.SHA256.Create())
            using(var stream=File.OpenRead(path))
                if(!string.Equals(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-",""),expected,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("RIFE pinned dependency SHA256 mismatch: "+path);
            file.Refresh();
            if(identity!=file.Length.ToString(CultureInfo.InvariantCulture)+":"+file.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture)+":"+expected)
                throw new IOException("RIFE dependency changed during verification: "+path);
            if(preparationCancelled!=null && preparationCancelled())throw new OperationCanceledException();
            if(preparationHashes!=null)preparationHashes[file.FullName]=identity;
        }
        internal static void ValidateSignalMetrics(string work,string expected)
        {
            int count=0;
            foreach(string line in File.ReadAllLines(Path.Combine(work,"Metrics.txt")))
                if(line.StartsWith("signal_config=",StringComparison.Ordinal))
                {if(line!="signal_config="+expected)throw new InvalidDataException("RIFE signal config mismatch.");count++;}
            if(count!=1)throw new InvalidDataException("RIFE signal config evidence missing or ambiguous.");
        }
        internal static void ValidatePrecisionMetrics(string work,bool highPrecision)
        {
            string expected="synthesis_texture="+(highPrecision?"R16G16B16A16_UNorm":"B8G8R8A8_UNorm");
            int count=0;
            foreach(string line in File.ReadAllLines(Path.Combine(work,"Metrics.txt")))
                if(line.StartsWith("synthesis_texture=",StringComparison.Ordinal))
                {if(line!=expected)throw new InvalidDataException("RIFE synthesis texture precision mismatch.");count++;}
            if(count!=1)throw new InvalidDataException("RIFE synthesis texture evidence missing or ambiguous.");
        }
        internal static void ValidateEncoderMetrics(string work,string expected)
        {
            var values=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(string line in File.ReadAllLines(Path.Combine(work,"Metrics.txt")))
            {int eq=line.IndexOf('=');if(eq>0)values[line.Substring(0,eq)]=line.Substring(eq+1);}
            if(Get(values,"encoder_config")!=expected)throw new InvalidDataException("RIFE encoder config mismatch.");
            string[] config=expected.Split(',');
            uint requestedB=uint.Parse(config[6],CultureInfo.InvariantCulture),requestedRef=uint.Parse(config[7],CultureInfo.InvariantCulture),requestedLa=uint.Parse(config[8],CultureInfo.InvariantCulture);
            uint b,refMode,la,slots;
            if(!uint.TryParse(Get(values,"encoder_bframes_effective"),out b)||!uint.TryParse(Get(values,"encoder_bref_effective"),out refMode)||
                !uint.TryParse(Get(values,"encoder_lookahead_effective"),out la)||!uint.TryParse(Get(values,"encoder_pool_slots"),out slots)||
                b>31||refMode>2||la>31-b||slots!=Math.Max(8u,Math.Max(4u*(b+1u),la+b+6u))||
                (requestedB!=uint.MaxValue&&b!=requestedB)||(requestedRef!=uint.MaxValue&&refMode!=requestedRef)||
                (requestedLa!=uint.MaxValue&&la!=Math.Min(requestedLa,31u-b)))
                throw new InvalidDataException("RIFE encoder pool/reorder/lookahead metrics mismatch.");
        }
        internal static long OutputFrameCount(string work)
        {
            long frames=0;int count=0;
            foreach(string line in File.ReadAllLines(RifeFilteredCore.MetricsPath(work)))
                if(line.StartsWith("output_frames=",StringComparison.Ordinal))
                {if(!long.TryParse(line.Substring(14),NumberStyles.None,CultureInfo.InvariantCulture,out frames)||frames<=0)throw new InvalidDataException("RIFE output frame count invalid.");count++;}
            if(count!=1)throw new InvalidDataException("RIFE output frame count missing or ambiguous.");
            return frames;
        }
        internal static void ValidateMetrics(string work,string coded)
        {ValidateModelMetrics(work,coded,RifeModelCore.Default);}
        internal static void ValidateModelMetrics(string work,string coded,string modelId)
        {
            if(!File.Exists(coded)||new FileInfo(coded).Length==0)throw new InvalidDataException("RIFE video-only output missing.");
            var metrics=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(string line in File.ReadAllLines(Path.Combine(work,"Metrics.txt")))
            {int eq=line.IndexOf('=');if(eq>0)metrics[line.Substring(0,eq)]=line.Substring(eq+1);}
            foreach(string key in new[]{"fullres_decoded_bgra_bytes","fullres_source_upload_bytes","fullres_synthesis_readback_bytes","fullres_encoder_cpu_pipe_bytes","gpu_input_shared_fence_releases"})
                if(Get(metrics,key)!="0")throw new InvalidDataException("RIFE GPU residency invariant failed: "+key);
            long frames,encoded;
            if(!Get(metrics,"backend").StartsWith("TensorRT on ",StringComparison.Ordinal) || Get(metrics,"model")!=modelId ||
                Get(metrics,"output_mode")!="GpuInput" || Get(metrics,"gpu_input_backend")!="NVDEC D3D11 interop" ||
                !long.TryParse(Get(metrics,"output_frames"),out frames) || frames<=0 ||
                !long.TryParse(Get(metrics,"direct_nvenc_completed_frames"),out encoded)||encoded!=frames)
                throw new InvalidDataException("RIFE worker route/frame-count invariant failed.");
            string clockMode=Get(metrics,"source_clock_mode");
            bool candidate=VfrCandidateHostCore.Enabled;
            if(candidate)
            {
                if(Get(metrics,"source_clock_requested")!="auto")throw new InvalidDataException("RIFE automatic clock proof missing.");
                if(clockMode=="pts")
                {
                    if(Get(metrics,"source_clock_selection")!="actual-pts")throw new InvalidDataException("Unexpected RIFE PTS selection.");
                    VfrCandidateHostCore.ValidateDirectClock(metrics,frames);
                    return;
                }
                if(clockMode!="cfr"||Get(metrics,"source_clock_selection")!="packet-cfr-lattice")
                    throw new InvalidDataException("Unexpected RIFE automatic clock selection.");
            }
            if(clockMode!=""&&clockMode!="cfr")throw new InvalidDataException("Unexpected RIFE source clock mode.");
            long sourceFrames,clockTicks,missingTicks;string clockReason;
            InterpolationFrameRate src,dst;
            if(!long.TryParse(Get(metrics,"source_frames"),out sourceFrames)||sourceFrames<=0||
                !long.TryParse(Get(metrics,"source_clock_ticks"),out clockTicks)||
                !long.TryParse(Get(metrics,"source_missing_ticks"),out missingTicks)||missingTicks<0||
                clockTicks!=sourceFrames+missingTicks||
                !InterpolationFrameRateCore.TryParse(Get(metrics,"source_rate"),Get(metrics,"source_rate"),out src,out clockReason)||
                !InterpolationFrameRateCore.TryParse(Get(metrics,"target_rate"),Get(metrics,"source_rate"),out dst,out clockReason)||
                (decimal)frames!=decimal.Ceiling((decimal)clockTicks*src.Denominator*dst.Numerator/(src.Numerator*(decimal)dst.Denominator)))
                throw new InvalidDataException("RIFE worker source/target clock proof failed.");
            long proof;
            if(candidate&&(!long.TryParse(Get(metrics,"source_cfr_proof_packets"),out proof)||proof!=sourceFrames||missingTicks!=0||clockTicks!=proof))
                throw new InvalidDataException("RIFE compressed CFR proof differs from actual decoded cadence.");
        }
    }
}
