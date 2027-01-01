using System;
using System.Globalization;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace FilmGrainStudioPreview
{
    internal sealed class InterpolationFrameRate
    {
        internal long Numerator;
        internal long Denominator;
        internal double Fps { get { return (double)Numerator / Denominator; } }
        internal string Rational { get { return Numerator.ToString(CultureInfo.InvariantCulture) + "/" + Denominator.ToString(CultureInfo.InvariantCulture); } }
        internal string Label { get { return Fps.ToString("0.###", CultureInfo.InvariantCulture).Replace('.', '_'); } }
    }

    internal static class InterpolationFrameRateCore
    {
        internal static bool TryParse(string text, string sourceRate, out InterpolationFrameRate result, out string error)
        {
            result = null; error = "";
            string value = (text ?? "").Trim().ToLowerInvariant().Replace(" ", "");
            if (value.Length == 0) { error = "Enter an output frame rate, for example 60, 60000/1001, 2x, or 1.5x."; return false; }
            bool multiplier = value.EndsWith("x", StringComparison.Ordinal);
            long n, d;
            if (multiplier)
            {
                long factorN, factorD, sourceN, sourceD;
                if (!TryRational(value.Substring(0, value.Length - 1), out factorN, out factorD) || factorN <= 0 ||
                    !TryRational(sourceRate, out sourceN, out sourceD) || sourceN <= 0)
                { error = "A frame-rate multiplier needs a valid source frame rate and a positive multiplier (for example 2x)."; return false; }
                try { checked { n = factorN * sourceN; d = factorD * sourceD; } }
                catch (OverflowException) { error = "The requested frame rate is too large."; return false; }
            }
            else if (!TryRational(value, out n, out d))
            { error = "Invalid frame rate. Use a positive number, a fraction such as 60000/1001, or a source multiplier such as 1.5x."; return false; }
            if (n <= 0 || d <= 0 || (double)n / d < 1.0 || (double)n / d > 1000.0)
            { error = "Output frame rate must be between 1 and 1000 fps."; return false; }
            long gcd = Gcd(n, d); n /= gcd; d /= gcd;
            result = new InterpolationFrameRate(); result.Numerator = n; result.Denominator = d;
            return true;
        }

        // r_frame_rate is a nominal candidate, not proof of CFR. Prefer it
        // when the mean differs by at most one picture over the source span
        // (e.g. a shortened last sample). Otherwise retain the mean for VFR
        // planning. Direct NVDEC still validates every actual PTS on its
        // unchanged CFR lattice; the filtered worker uses actual timestamps.
        internal static bool TryNominalSourceRate(MediaProbeInfo info,double maxFps,out InterpolationFrameRate rate,out string error)
        {
            rate=null;error="Source frame rate unavailable.";
            if(info==null)return false;
            InterpolationFrameRate mean,nominal;string ignored;
            bool hasMean=InterpolationFrameRateCore.TryParse(info.AvgFrameRate,"",out mean,out ignored)&&mean.Fps<=maxFps;
            bool hasNominal=InterpolationFrameRateCore.TryParse(info.NominalFrameRate,"",out nominal,out ignored)&&nominal.Fps<=maxFps;
            if(hasNominal&&(!hasMean||mean.Rational==nominal.Rational)){rate=nominal;error="";return true;}
            if(hasNominal&&hasMean)
            {
                double duration;
                if(!double.TryParse(info.VideoDuration,NumberStyles.Float,CultureInfo.InvariantCulture,out duration)||duration<=0||double.IsInfinity(duration)||double.IsNaN(duration))
                    double.TryParse(info.Duration,NumberStyles.Float,CultureInfo.InvariantCulture,out duration);
                if(duration>0&&!double.IsInfinity(duration)&&!double.IsNaN(duration)&&Math.Abs(nominal.Fps-mean.Fps)*duration<=1.0)
                {rate=nominal;error="";return true;}
            }
            if(hasMean){rate=mean;error="";return true;}
            return false;
        }
        private static bool TryRational(string value, out long numerator, out long denominator)
        {
            numerator = 0; denominator = 1;
            string[] parts = (value ?? "").Split('/');
            if (parts.Length == 2)
            {
                return long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out numerator) &&
                    long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out denominator) && denominator != 0;
            }
            if (parts.Length != 1 || string.IsNullOrWhiteSpace(value)) return false;
            decimal parsed;
            if (!decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out parsed)) return false;
            if (parsed > long.MaxValue / 1000000m || parsed < long.MinValue / 1000000m) return false;
            decimal scaled = parsed * 1000000m;
            if (scaled > long.MaxValue || scaled < long.MinValue) return false;
            numerator = (long)decimal.Round(scaled, 0, MidpointRounding.AwayFromZero);
            denominator = 1000000;
            long gcd = Gcd(numerator, denominator); numerator /= gcd; denominator /= gcd;
            return true;
        }

        private static long Gcd(long a, long b)
        {
            if (a == long.MinValue) return 1;
            a = Math.Abs(a); b = Math.Abs(b);
            while (b != 0) { long t = a % b; a = b; b = t; }
            return a == 0 ? 1 : a;
        }
    }
}

namespace FilmGrainStudioPreview
{
    // G02/G03c: opt in only for the measured ordinary HEVC Main10 / FRUC / Plate family.
    internal static class FrameRateChoiceCore
    {
        // AUTO forced by interpolation or bob is a display/effective state, not a saved preference.
        internal static int Preference(int index) { return index==0?0:1; }
        internal static int DisplayIndex(int preference,bool forced) { return forced?0:Preference(preference); }
        internal static string ExecutionMode(int preference,bool interpolating)
        { return DisplayIndex(preference,interpolating)==0?"AUTO":"SOURCE"; }
    }

    internal static class G02cFrucPlateCore
    {
        internal const int Standard=0, Tail=1, Both=2, ResizeTail=3, HdrResizeTail=4, LutTail=5, GpuLutTail=6, HdrColorTail=7;
        private static string Get(IDictionary<string,string> s,string k)
        {string v;return s!=null&&s.TryGetValue(k,out v)?v??"":"";}
        internal static int Route(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s,int pw,int ph)
        {
            string reason;
            return RouteWithReason(m,c,s,pw,ph,out reason);
        }
        // UI prediction only: a stale or pending FRUC probe is not evidence of readiness.
        // Production still performs its actual preflight, including the HDR 10-bit check.
        internal static bool HintProbeCurrent(HardwareCapabilitySnapshot c,IDictionary<string,string> s,string ffmpeg)
        {
            return c!=null&&c.Ready&&c.FrucReady&&!string.IsNullOrEmpty(ffmpeg)&&
                string.Equals(c.FrucFfmpegPath,ffmpeg,StringComparison.OrdinalIgnoreCase)&&
                string.Equals(c.FrucPerf,Get(s,"FG_FRUC_PERF"),StringComparison.OrdinalIgnoreCase)&&
                string.Equals(c.FrucGrid,Get(s,"FG_FRUC_GRID"),StringComparison.OrdinalIgnoreCase);
        }
        internal static int RouteWithReason(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s,int pw,int ph,out string reason)
        {
            reason="";
            if(m==null||!m.HasVideo){reason="missing video probe";return Standard;}
            if(m.IsInterlaced){reason="interlaced input (existing FRUC restriction)";return Standard;}
            if(m.Width<=0||m.Height<=0||((m.Width|m.Height)&1)!=0||pw<=0||ph<=0||((pw|ph)&1)!=0){reason="P010 4:2:0 source/Plate dimensions";return Standard;}
            if(!G04cLutCore.FrucBaseEligible(c,s)){reason="ordinary GPU graph requirements; fps_mode="+Get(s,"FG_FPS_MODE")+"; gpu_decode="+Get(s,"FG_GPU_DECODE")+"; hwd_backend="+Get(s,"FG_HWD_BACKEND");return Standard;}
            if(!SharedGrainCore.IsEnabled(s)||SharedGrainCore.Engine(s)!="NATIVE"||Get(s,"FG_LUT_PATH")!=""||Get(s,"FG_SVP_INTERPOLATE")!="1"||Get(s,"FG_INTERPOLATION_ENGINE")!="FRUC"){reason="grain, LUT or interpolation settings";return Standard;}
            // The existing graph converts input to NV12/P010; source metadata, SAR, bit depth,
            // FRUC speed/grid and cadence do not decide whether its P010 transport can be removed.
            return m.IsHdr&&!HdrColorProcessingCore.NvencToSdr(m,s)?Both:Tail;
        }
        internal static int ResizeRouteWithReason(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s,int pw,int ph,CinematicFramePlan frame,ResizePlan resize,out string reason)
        {
            reason="";
            if(m==null||!m.HasVideo||m.IsInterlaced){reason="missing progressive FRUC source";return Standard;}
            if(m.Width<=0||m.Height<=0||((m.Width|m.Height)&1)!=0||pw<=0||ph<=0||((pw|ph)&1)!=0){reason="P010 4:2:0 source/Plate dimensions";return Standard;}
            // HDR preservation retains the P010 FRUC and Resize boundaries.
            if(!G04cLutCore.FrucResizeBaseEligible(c,s,frame,resize)){reason="FRUC Resize/Crop or CUDA capability requirements";return Standard;}
            if(!SharedGrainCore.IsEnabled(s)||SharedGrainCore.Engine(s)!="NATIVE"||Get(s,"FG_LUT_PATH")!=""||
                Get(s,"FG_SVP_INTERPOLATE")!="1"||Get(s,"FG_INTERPOLATION_ENGINE")!="FRUC"){reason="grain, LUT or interpolation settings";return Standard;}
            return m.IsHdr&&!HdrColorProcessingCore.NvencToSdr(m,s)?HdrResizeTail:ResizeTail;
        }
        internal static int ResizeRoute(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s,int pw,int ph,CinematicFramePlan frame,ResizePlan resize)
        {string reason;return ResizeRouteWithReason(m,c,s,pw,ph,frame,resize,out reason);}
        // A09c: the existing CPU tetrahedral LUT is not changed into a different algorithm.
        internal static int LutRouteWithReason(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s,int pw,int ph,CinematicFramePlan frame,ResizePlan resize,out string reason,bool prepared=true)
        {
            reason="";
            if(m==null||!m.HasVideo||m.IsInterlaced||m.Width<=0||m.Height<=0||((m.Width|m.Height)&1)!=0||
                pw<=0||ph<=0||((pw|ph)&1)!=0||frame==null||resize==null||frame.Filter.Length!=0||
                (m.IsHdr&&!HdrColorProcessingCore.NvencToSdr(m,s))){reason="FRUC SDR LUT geometry or HDR preserve";return Standard;}
            bool grade=ColorGrade.Parse(Get(s,ColorGrade.StateKey)).IsActive;
            bool composed=s.ContainsKey(ColorGradeCore.OriginalLutKey);
            string path=Get(s,"FG_LUT_PATH"),strength=Get(s,"FG_LUT_STRENGTH");
            if(c==null||!c.VulkanP010CudaHevcAvailable||
                !(grade?G04cLutCore.FrucHdrColorBaseEligible(c,s,frame,resize):
                  resize.Enabled?G04cLutCore.FrucResizeBaseEligible(c,s,frame,resize):G04cLutCore.FrucBaseEligible(c,s))||
                !SharedGrainCore.IsEnabled(s)||SharedGrainCore.Engine(s)!="NATIVE"||
                Get(s,"FG_SVP_INTERPOLATE")!="1"||Get(s,"FG_INTERPOLATION_ENGINE")!="FRUC"){reason="FRUC LUT/Plate transport requirements";return Standard;}
            // A09f: GUI predicts the grade recipe; production requires the actual bridge-composed cube.
            if(grade){
                if(prepared!=composed||prepared&&(strength!="100"||!File.Exists(path)||Get(s,"FG_COLOR_ENABLED")=="1")||
                    !prepared&&path!=""&&strength!="0"&&!File.Exists(path)){reason="FRUC grade composition not ready";return Standard;}
            }else if(composed||strength=="0"||!File.Exists(path)){reason="FRUC LUT missing";return Standard;}
            return LutTail;
        }
        internal static int LutRoute(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s,int pw,int ph,CinematicFramePlan frame,ResizePlan resize)
        {string reason;return LutRouteWithReason(m,c,s,pw,ph,frame,resize,out reason,false);}
        // A09d: the existing FRUC NV12 boundary stays; LUT uses the measured SDR signal.
        // Explicit full range and unknown SDR signal are not promoted without a matching FRUC color contract.
        internal static bool GpuLutSignalEligible(MediaProbeInfo m,IDictionary<string,string> s)
        {
            return G04cLutCore.WantsGpu(s)&&m!=null&&
                (m.IsHdr?HdrColorProcessingCore.NvencToSdr(m,s):
                 G04cLutCore.MediaEligible(m)&&m.ColorRange=="tv"&&m.ColorSpace=="bt709"&&
                 m.ColorPrimaries=="bt709"&&m.ColorTransfer=="bt709");
        }
        internal static bool GpuLutHintEligible(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s,int pw,int ph,CinematicFramePlan frame,ResizePlan resize)
        {
            string canonical;
            return LutRoute(m,c,s,pw,ph,frame,resize)==LutTail&&GpuLutSignalEligible(m,s)&&
                !ColorGrade.Parse(Get(s,ColorGrade.StateKey)).IsActive&&
                G04cLutCore.TryCanonicalCube(Get(s,"FG_LUT_PATH"),100,out canonical);
        }
        // A09e: HDR code-value color processing stays exactly on the established CPU graph.
        internal static int HdrColorRouteWithReason(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s,int pw,int ph,CinematicFramePlan frame,ResizePlan resize,bool prepared,out string reason)
        {
            reason="";
            if(m==null||!m.HasVideo||!m.IsHdr||HdrColorProcessingCore.NvencToSdr(m,s)||m.IsInterlaced||
                m.Width<8||m.Height<8||((m.Width|m.Height)&1)!=0||pw<=0||ph<=0||((pw|ph)&1)!=0||
                !G04cLutCore.FrucHdrColorBaseEligible(c,s,frame,resize)||
                !SharedGrainCore.IsEnabled(s)||SharedGrainCore.Engine(s)!="NATIVE"||
                Get(s,"FG_SVP_INTERPOLATE")!="1"||Get(s,"FG_INTERPOLATION_ENGINE")!="FRUC"){reason="HDR color FRUC/Plate transport requirements";return Standard;}
            bool grade=ColorGrade.Parse(Get(s,ColorGrade.StateKey)).IsActive;
            bool composed=s.ContainsKey(ColorGradeCore.OriginalLutKey);
            string path=Get(s,"FG_LUT_PATH"),strength=Get(s,"FG_LUT_STRENGTH");
            bool lut=path!=""&&strength!="0";
            if(lut&&!File.Exists(path)){reason="HDR LUT missing";return Standard;}
            if(grade){
                if(prepared!=composed||prepared&&(!lut||strength!="100"||Get(s,"FG_COLOR_ENABLED")=="1")){reason="HDR grade composition not ready";return Standard;}
            }else if(composed||(!lut&&HdrColorProcessingCore.Cc(s,m).Length==0)){reason="no active HDR color processing";return Standard;}
            return HdrColorTail;
        }
        internal static int HdrColorRoute(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s,int pw,int ph,CinematicFramePlan frame,ResizePlan resize)
        {string reason;return HdrColorRouteWithReason(m,c,s,pw,ph,frame,resize,false,out reason);}
        internal static string SourceDiagnostic(MediaProbeInfo m)
        {
            if(m==null)return "";
            return "[G02c source] pix_fmt="+m.PixelFormat+"; range="+m.ColorRange+"; primaries="+m.ColorPrimaries+
                "; transfer="+m.ColorTransfer+"; matrix="+m.ColorSpace+"; field_order="+m.FieldOrder+
                "; SAR="+m.SampleAspectRatio+"; source metadata is diagnostic only; existing color/field policy retained.";
        }
        // Apply only after merged HDR preparation and auto-grid resolution, before the
        // existing FRUC timeline adapter. This keeps the HDR tone/clock prefix untouched.
        internal static string Apply(List<string> args,int route)
        {
            if(route==Standard)return "";
            // All validation and graph rewrites precede mutation of the original arguments.
            try { return ApplyVerifiedGraph(args,route); }
            catch(InvalidOperationException ex) { return "[G02c] Existing transport retained: "+ex.Message+"\n"; }
        }
        private static string ApplyVerifiedGraph(List<string> args,int route)
        {
            int fi=args.IndexOf("-filter_complex"),di=args.IndexOf("-init_hw_device"),pi=args.IndexOf("-pix_fmt");
            if(fi<0||fi+1>=args.Count||di<0||di+1>=args.Count||pi<=fi||pi+1>=args.Count||di>=fi||
                args[pi+1]!="p010le"||!args[di+1].StartsWith("vulkan=",StringComparison.Ordinal)||args[di+1].Contains(",")||
                !args.Contains("hevc_nvenc")||!args.Contains("main10"))
                throw new InvalidOperationException("G02c unexpected device or encoder format.");
            string graph=args[fi+1];
            if(!System.Text.RegularExpressions.Regex.IsMatch(graph,@"fruc_vulkan=fps=[^,:;]+:perf=(slow|medium|fast):grid=(1|2|4|8),"))
                throw new InvalidOperationException("FRUC graph or resolved grid does not match the supported filter contract.");
            string baseEnd=",hwdownload,format=p010le,format=p010le,setpts=PTS-STARTPTS,hwupload[basevk]";
            string blend="[basevk][grainvk]blend_vulkan=all_mode=overlay:all_opacity=";
            int blendIndex=graph.IndexOf(blend,StringComparison.Ordinal);
            if(blendIndex<0||blendIndex!=graph.LastIndexOf(blend,StringComparison.Ordinal)||!graph.EndsWith("[vout]",StringComparison.Ordinal))
                throw new InvalidOperationException("G02c unexpected Plate graph.");
            string head=graph.Substring(0,blendIndex),tail=graph.Substring(blendIndex);
            if(route==Both)
            {
                head=ReplaceOnce(head,baseEnd,",setpts=PTS-STARTPTS[basevk]");
                int signal=tail.IndexOf(",setparams=range=",StringComparison.Ordinal);
                if(signal<0||!tail.EndsWith(",format=p010le[vout]",StringComparison.Ordinal))
                    throw new InvalidOperationException("G02c HDR signal missing.");
                tail=ReplaceOnce(tail,G04cLutCore.Download,"");
                tail=ReplaceOnce(tail,",format=p010le[vout]",G04cLutCore.Direct+"[vout]");
            }
            else if(route==Tail)
            {
                // Retain NV12 FRUC and the original CPU NV12 -> P010 conversion.
                if(!head.Contains(",hwdownload,format=nv12,format=p010le,setpts=PTS-STARTPTS,hwupload[basevk]"))
                    throw new InvalidOperationException("G02c NV12 FRUC boundary changed.");
                tail=ReplaceOnce(tail,",hwdownload,format=p010le,format=p010le",G04cLutCore.Direct);
            }
            else if(route==ResizeTail)
            {
                // Keep FRUC NV12 download, original Resize/Crop and software P010 conversion.
                // The only mutation is the verified terminal Plate boundary, after HDR merge if any.
                if(!System.Text.RegularExpressions.Regex.IsMatch(head,@"fruc_vulkan=fps=[^,:;]+:perf=(slow|medium|fast):grid=(1|2|4|8),hwdownload,format=nv12,")||
                    !head.Contains("libplacebo=w=")||!head.Contains("format=p010le,setpts=PTS-STARTPTS,hwupload[basevk]")||
                    tail.Contains(",setparams="))
                    throw new InvalidOperationException("A09a FRUC Resize graph boundary changed.");
                tail=ReplaceOnce(tail,",hwdownload,format=p010le,format=p010le",G04cLutCore.Direct);
            }
            else if(route==HdrResizeTail||route==HdrColorTail)
            {
                bool hdrPrefix=route==HdrResizeTail?head.Contains("libplacebo=w="):
                    !head.Contains("lut_type=normalized")&&
                    ((head.Contains("zscale=matrixin=")&&head.Contains("lut3d=")&&head.Contains("interp=tetrahedral")&&head.Contains("zscale=matrixin=gbr:matrix="))||
                     head.Contains("format=yuv444p16le,lutyuv="));
                // A09b: preserve the P010 FRUC download and original HDR Resize/Crop.
                // Move only the terminal Plate transport to the proven G02c HDR path.
                if(!System.Text.RegularExpressions.Regex.IsMatch(head,@"fruc_vulkan=fps=[^,:;]+:perf=(slow|medium|fast):grid=(1|2|4|8),hwdownload,format=p010le,")||
                    !hdrPrefix||!head.Contains("format=p010le,setpts=PTS-STARTPTS,hwupload[basevk]")||
                    !System.Text.RegularExpressions.Regex.IsMatch(tail,@",hwdownload,format=p010le,setparams=range=(tv|pc):color_primaries=[^,:;]+:color_trc=(smpte2084|arib-std-b67):colorspace=[^,:;]+,format=p010le\[vout\]$"))
                    throw new InvalidOperationException("HDR FRUC Resize/color graph boundary changed.");
                tail=ReplaceOnce(tail,G04cLutCore.Download,"");
                tail=ReplaceOnce(tail,",format=p010le[vout]",G04cLutCore.Direct+"[vout]");
            }
            else if(route==LutTail||route==GpuLutTail)
            {
                bool lutBoundary=route==GpuLutTail?
                    System.Text.RegularExpressions.Regex.IsMatch(head,@"libplacebo=lut=__FGS_G04C_[a-f0-9]+\.cube:lut_type=normalized:format=p010le:colorspace=bt709:range=limited:color_primaries=bt709:color_trc=bt709:peak_detect=0:dithering=none\[basevk\]")&&!head.Contains("lut3d="):
                    head.Contains("lut3d=")&&head.Contains("interp=tetrahedral")&&head.Contains("format=p010le,hwupload[basevk]");
                if(!System.Text.RegularExpressions.Regex.IsMatch(head,@"fruc_vulkan=fps=[^,:;]+:perf=(slow|medium|fast):grid=(1|2|4|8),hwdownload,format=nv12,")||
                    !lutBoundary||
                    !(tail.EndsWith(",hwdownload,format=p010le,format=p010le[vout]",StringComparison.Ordinal)||
                    tail.EndsWith(",hwdownload,format=p010le,format=p010le,select='isnan(prev_selected_pts)+gt(pts,prev_selected_pts)',setpts=PTS-STARTPTS[vout]",StringComparison.Ordinal)))
                    throw new InvalidOperationException("FRUC LUT graph boundary changed.");
                tail=ReplaceOnce(tail,",hwdownload,format=p010le,format=p010le",G04cLutCore.Direct);
            }
            else throw new InvalidOperationException("G02c unknown route.");
            args[fi+1]=head+tail;
            args[di+1]+=G04cLutCore.DirectDeviceFlags;
            args.RemoveRange(pi,2);
            return "[G02c] "+(route==Both?"FRUC -> Plate -> CUDA":route==ResizeTail?"A09a Plate -> CUDA; FRUC and existing Resize/Crop retained":route==HdrResizeTail?"A09b HDR Plate -> CUDA; P010 FRUC and existing Resize/Crop retained":route==LutTail?"A09c Plate -> CUDA; FRUC and CPU tetrahedral LUT retained":route==GpuLutTail?"A09d Plate -> CUDA; FRUC then GPU Normalized LUT":route==HdrColorTail?"A09e HDR Plate -> CUDA; P010 FRUC and existing HDR color/LUT retained":"Plate -> CUDA; FRUC CPU conversion retained")+
                "; "+(head.Contains("scale_vulkan=")?"GPU scaling":"same size")+"; disable_multiplane=1; disable_host_image_copy=1.\n";
        }
        private static string ReplaceOnce(string graph,string oldValue,string replacement)
        {
            int i=graph.IndexOf(oldValue,StringComparison.Ordinal);
            if(i<0||i!=graph.LastIndexOf(oldValue,StringComparison.Ordinal))
                throw new InvalidOperationException("G02c unexpected graph boundary: "+oldValue);
            return graph.Substring(0,i)+replacement+graph.Substring(i+oldValue.Length);
        }
    }

    // Shared FRUC preflight and timestamp policy; encoder-specific filters stay in their cores.
    internal static class SharedFrucCore
    {
        internal sealed class CapabilityReport
        {
            internal string Version = "unknown";
            internal string RuntimeOutput = "";
            internal string HelpOutput = "";
            internal string Evidence = "device/grid not reported by this FFmpeg build";
            internal string Summary(string perf, string grid)
            {
                return "Vulkan device index=0; perf=" + perf + "; requested_grid=" + grid + "; " + Evidence +
                    "; " + Version + "; probe=128x128 NV12 30->60 fps (not an input/encoder compatibility guarantee)";
            }
        }
        // FGS auto is speed-oriented. Never pass upstream auto (finest grid) to the filter.
        internal static string SupportedGrids(string evidence)
        {
            var match=System.Text.RegularExpressions.Regex.Match(evidence??"",@"grid_supported=([1248,]+)");
            return match.Success?match.Groups[1].Value:"";
        }
        internal static string LargestGrid(string evidence)
        {
            string supported=SupportedGrids(evidence);
            foreach(string value in new[]{"8","4","2","1"})
                if(Array.IndexOf(supported.Split(','),value)>=0)return value;
            return "";
        }
        private static readonly Dictionary<string,string> gridCache=new Dictionary<string,string>();
        private static string DeviceGridKey(string ffmpeg,string perf)
        {
            return Path.GetFullPath(ffmpeg)+"|"+VulkanDevicePolicy.DeviceName+"|"+(File.Exists(ffmpeg)?new FileInfo(ffmpeg).Length:0)+"|"+File.GetLastWriteTimeUtc(ffmpeg).Ticks+"|"+perf;
        }
        private static bool DiscoverGrids(string ffmpeg,string perf,ProbeRunner runner,out string supported,out string reason)
        {
            string key=DeviceGridKey(ffmpeg,perf);supported="";reason="";
            lock(gridCache)if(gridCache.TryGetValue(key,out supported))return true;
            var values=new List<string>();
            foreach(string grid in new[]{"8","4","2","1"})
            {
                string output,error;
                bool ok=runner(ffmpeg,GridProbeArguments(perf,grid),15000,out output,out error);
                if(ok)values.Add(grid);
                else {
                    var mask=System.Text.RegularExpressions.Regex.Match((output??"")+" "+error,@"supported mask 0x([0-9a-fA-F]+)");
                    if(mask.Success) {
                        uint bits=uint.Parse(mask.Groups[1].Value,NumberStyles.HexNumber,CultureInfo.InvariantCulture);
                        values.Clear();foreach(int size in new[]{1,2,4,8})if((bits&(uint)size)!=0)values.Add(size.ToString(CultureInfo.InvariantCulture));
                        break;
                    }
                    // Only an explicit unsupported-grid response allows continuing discovery.
                    string detail=(output??"")+" "+error;
                    if(detail.IndexOf("requested optical flow grid",StringComparison.OrdinalIgnoreCase)<0) {
                        reason="[program/runtime error] FRUC grid discovery failed: "+detail;return false;
                    }
                }
            }
            values.Sort();supported=string.Join(",",values.ToArray());
            if(values.Count==0){reason="[unsupported device] No supported FRUC grid";return false;}
            lock(gridCache)gridCache[key]=supported;return true;
        }
        private static string GridProbeArguments(string perf,string grid)
        {
            return "-hide_banner -v verbose -nostdin -init_hw_device "+Quote(VulkanDevicePolicy.Spec("vk"))+" -filter_hw_device vk "+
                "-f lavfi -i testsrc2=size=128x128:rate=30:duration=0.2 "+
                "-vf format=nv12,hwupload,fruc_vulkan=fps=60:perf="+perf+":grid="+grid+
                ",hwdownload,format=nv12 -frames:v 4 -f null -";
        }
        private static readonly Dictionary<string, CapabilityReport> runtimeCache = new Dictionary<string, CapabilityReport>();

        // Seed only after the caller has validated persisted environment and tool signatures.
        internal static void RestoreVerifiedPreflight(string ffmpeg,string perf,string grid,string version,string evidence)
        {
            if(string.IsNullOrWhiteSpace(ffmpeg) || !File.Exists(ffmpeg))return;
            string key=Path.GetFullPath(ffmpeg)+"|"+VulkanDevicePolicy.DeviceName+"|"+new FileInfo(ffmpeg).Length.ToString(System.Globalization.CultureInfo.InvariantCulture)+"|"+File.GetLastWriteTimeUtc(ffmpeg).Ticks+"|"+perf+"|"+grid;
            if(SupportedGrids(evidence).Length==0)return;
            lock(gridCache)gridCache[DeviceGridKey(ffmpeg,perf)]=SupportedGrids(evidence);
            lock(runtimeCache)runtimeCache[key]=new CapabilityReport {Version=version??"",Evidence=evidence??"Persisted verified FRUC preflight"};
        }

        internal static void InvalidatePreflightCache()
        { lock (runtimeCache) { runtimeCache.Clear(); } lock(gridCache)gridCache.Clear(); }

        internal delegate bool ProbeRunner(string tool, string args, int timeout, out string output, out string reason);
        internal static bool TryPreflight(string ffmpeg, string perf, string grid, out string reason, ProbeRunner runner = null)
        {
            CapabilityReport report;
            return TryInspect(ffmpeg, perf, grid, out report, out reason, runner);
        }

        internal static bool HasOption(string help, string option)
        {
            return System.Text.RegularExpressions.Regex.IsMatch(help ?? "",
                @"(?m)^\s*" + System.Text.RegularExpressions.Regex.Escape(option) + @"\s+<[^>]+>");
        }

        internal static string FailureKind(string reason)
        {
            string text = (reason ?? "").ToLowerInvariant();
            if (text.StartsWith("[input error]")) return "CONFIG";
            if (text.StartsWith("[dependency missing]")) return "FFMPEG";
            if (text.StartsWith("[unsupported combination]")) return "UNSUPPORTED";
            if (text.StartsWith("[unsupported device]") || text.Contains("vk_nv_optical_flow") || text.Contains("does not support") ||
                text.Contains("no device") || text.Contains("failed to create vulkan") || text.Contains("cannot load vulkan") ||
                text.Contains("no optical flow queues") || text.Contains("no compute queues") || text.Contains("created without the") ||
                text.Contains("families cannot exchange") || text.Contains("vector format unavailable") || text.Contains("r8 input format unavailable")) return "DEVICE";
            return "RUNTIME";
        }

        internal static bool TryInspect(string ffmpeg, string perf, string grid, out CapabilityReport report,
            out string reason, ProbeRunner runner = null)
        {
            report = new CapabilityReport(); reason = "";
            if (perf != "slow" && perf != "medium" && perf != "fast")
            { reason = "[input error] invalid FRUC performance level: " + perf; return false; }
            if (grid != "auto" && grid != "1" && grid != "2" && grid != "4" && grid != "8")
            { reason = "[input error] invalid FRUC grid: " + grid; return false; }
            if (runner == null)
            {
                if (!File.Exists(ffmpeg)) { reason = "[dependency missing] FRUC FFmpeg executable: " + ffmpeg; return false; }
                runner = Run;
            }
            string key = Path.GetFullPath(ffmpeg) + "|" + VulkanDevicePolicy.DeviceName + "|" + (File.Exists(ffmpeg) ? new FileInfo(ffmpeg).Length.ToString(System.Globalization.CultureInfo.InvariantCulture) : "missing") + "|" + File.GetLastWriteTimeUtc(ffmpeg).Ticks + "|" + perf + "|" + grid;
            CapabilityReport cached;
            lock (runtimeCache) { if (runtimeCache.TryGetValue(key, out cached)) { report = cached; return true; } }
            string output;
            if (!runner(ffmpeg, "-hide_banner -h filter=fruc_vulkan", 5000, out output, out reason))
            { reason = "[program/runtime error] FRUC help probe failed: " + reason; return false; }
            report.HelpOutput = output;
            if (!output.Contains("Filter fruc_vulkan") || output.IndexOf("Unknown filter", StringComparison.OrdinalIgnoreCase) >= 0)
            { reason = "[dependency missing] FFmpeg does not expose the fruc_vulkan filter"; return false; }
            foreach (string option in new string[] { "fps", "perf", "grid" })
                if (!HasOption(output, option))
                { reason = "[unsupported combination] Selected fruc_vulkan build does not advertise option: " + option; return false; }
            // The help must advertise the selected enum as well, not merely a matching substring.
            if (!System.Text.RegularExpressions.Regex.IsMatch(output,
                @"(?m)^\s*" + perf + @"\s+-?\d+\s+"))
            { reason = "[unsupported combination] Selected fruc_vulkan build does not advertise perf=" + perf; return false; }

            report = new CapabilityReport { HelpOutput = output };
            string versionReason;
            if (runner(ffmpeg, "-hide_banner -version", 5000, out output, out versionReason))
                foreach (string line in output.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    if (line.StartsWith("ffmpeg version", StringComparison.OrdinalIgnoreCase)) { report.Version = line.Trim(); break; }
            string supported;
            if(!DiscoverGrids(ffmpeg,perf,runner,out supported,out reason))return false;
            report.Evidence="grid_supported="+supported;
            string resolved=grid=="auto"?LargestGrid(report.Evidence):grid;
            report.Evidence+="; resolved_grid="+resolved+"; auto_policy=largest";
            if(Array.IndexOf(supported.Split(','),resolved)<0) {
                reason="[unsupported combination] FRUC grid="+grid+"; supported grids="+supported;return false;
            }
            string args=GridProbeArguments(perf,resolved);
            bool ok = runner(ffmpeg, args, 15000, out output, out reason);
            report.RuntimeOutput = output;
            StringBuilder evidence = new StringBuilder();
            foreach (string raw in output.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = raw.Trim();
                if (line.IndexOf("optical flow: perf", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    line.IndexOf("Using device", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    line.IndexOf("Device name:", StringComparison.OrdinalIgnoreCase) >= 0)
                { if (evidence.Length > 0) evidence.Append(" | "); evidence.Append(line); }
            }
            if (evidence.Length > 0) report.Evidence += " | " + evidence.ToString();
            if (!ok)
            {
                string detail = string.IsNullOrEmpty(reason) ? output.Trim() : reason;
                string lower = detail.ToLowerInvariant();
                bool unsupported = lower.Contains("requested optical flow grid") || lower.Contains("outside the range") ||
                    lower.Contains("unsupported pixel format") || lower.Contains("not supported by the device");
                reason = (unsupported ? "[unsupported combination] " : FailureKind(detail) == "DEVICE" ? "[unsupported device] " : "[program/runtime error] ") +
                    "FRUC Vulkan device 0 preflight failed: " + detail;
                return false;
            }
            // Only explicit refresh invalidates a success; never cache failures or infer other input formats.
            lock (runtimeCache) { runtimeCache[key] = report; }
            return true;
        }

        internal static bool Run(string tool, string args, int timeout, out string output, out string reason)
        { return RunWithLimit(tool,args,timeout,out output,out reason,65536); }
        internal static bool RunWithLimit(string tool, string args, int timeout, out string output, out string reason,int maxCharacters)
        {
            output = ""; reason = "";
            StringBuilder text = new StringBuilder();
            try
            {
                using (Process p = new Process())
                {
                    p.StartInfo = new ProcessStartInfo(tool, args) { UseShellExecute = false, CreateNoWindow = true,
                        RedirectStandardOutput = true, RedirectStandardError = true };
                    DataReceivedEventHandler capture = delegate(object sender, DataReceivedEventArgs e)
                    { if (e.Data != null) lock (text) { if (text.Length < maxCharacters) text.AppendLine(e.Data); } };
                    p.OutputDataReceived += capture; p.ErrorDataReceived += capture;
                    p.Start(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
                    if (!p.WaitForExit(timeout))
                    {
                        try { p.Kill(); p.WaitForExit(); } catch { }
                        output = text.ToString(); reason = "Timed out: " + Path.GetFileName(tool) + " " + output.Trim(); return false;
                    }
                    p.WaitForExit(); output = text.ToString();
                    if (p.ExitCode != 0) { reason = "exit=" + p.ExitCode + " " + output.Trim(); return false; }
                    return true;
                }
            }
            catch (Exception ex) { reason = ex.Message; return false; }
        }

        internal static string PrepareStage(BridgeExecutionStage stage)
        {
            List<string> args = new List<string>(stage.FrucArguments);
            int inputIndex = args.IndexOf("-i");
            if (inputIndex < 0 || inputIndex + 1 >= args.Count) throw new InvalidOperationException("FRUC source is missing.");
            string gridNotice="";
            int gridFilter=args.IndexOf("-filter_complex");
            if(gridFilter>=0 && args[gridFilter+1].Contains(":grid=auto")) {
                var perfMatch=System.Text.RegularExpressions.Regex.Match(args[gridFilter+1],@":perf=(slow|medium|fast)");
                if(!perfMatch.Success)throw new InvalidOperationException("FRUC performance setting missing");
                CapabilityReport report;string error;
                if(!TryInspect(stage.ToolPath,perfMatch.Groups[1].Value,"auto",out report,out error))throw new InvalidOperationException(error);
                string resolved=LargestGrid(report.Evidence);
                if(resolved.Length==0)throw new InvalidOperationException("FRUC supported grids unavailable");
                args[gridFilter+1]=args[gridFilter+1].Replace(":grid=auto",":grid="+resolved);
                gridNotice="[FRUC grid] requested=auto policy=largest supported="+SupportedGrids(report.Evidence)+" resolved="+resolved+"\n";
            }
            string routeNotice=G02cFrucPlateCore.Apply(args,stage.FrucPlateDirectRoute);
            // G02c must finish its exact graph-tail rewrite first.
            int plateGraph=args.IndexOf("-filter_complex");
            if(plateGraph>=0)args[plateGraph+1]=SharedGrainCore.ProtectPlatePts(args[plateGraph+1]);
            string source = args[inputIndex + 1];
            FrucTimeline timeline = ProbeTimeline(stage.FrucProbePath, source);
            double videoOrigin = timeline.VideoOrigin, commonOrigin = timeline.CommonOrigin;
            double videoDelay = videoOrigin - commonOrigin;
            if (!string.IsNullOrEmpty(stage.FrucTimelineReferenceInput) && !string.Equals(stage.FrucTimelineReferenceInput, source, StringComparison.OrdinalIgnoreCase))
                videoDelay = ProbeTimeline(stage.FrucProbePath, stage.FrucTimelineReferenceInput).VideoDelay;
            // Move every input stream by the same amount. Restore video delay after FRUC's local zero-based clock.
            args.InsertRange(inputIndex, new string[]{"-copyts", "-itsoffset", (-commonOrigin).ToString("0.#########", CultureInfo.InvariantCulture)});
            int filterIndex = args.IndexOf("-filter_complex");
            if (filterIndex < 0 || !args[filterIndex + 1].Contains("[vout]")) throw new InvalidOperationException("FRUC output filter is missing.");
            if (videoDelay > 0.000000001)
                args[filterIndex + 1] = args[filterIndex + 1].Replace("[vout]", ",setpts=PTS+" + videoDelay.ToString("0.#########", CultureInfo.InvariantCulture) + "/TB[vout]");
            // Output duration limits are on the common timeline, including any initial video delay.
            for (int i = filterIndex + 2; i + 1 < args.Count; i++)
                if (args[i] == "-t")
                {
                    double length;
                    if (double.TryParse(args[i+1], NumberStyles.Float, CultureInfo.InvariantCulture, out length))
                        args[i+1] = (length + videoDelay).ToString("0.#########", CultureInfo.InvariantCulture);
                }
            StringBuilder command = new StringBuilder();
            foreach (string arg in args) { if (command.Length > 0) command.Append(' '); command.Append(Quote(arg)); }
            stage.DirectArguments = command.ToString();
            return gridNotice+routeNotice+"[FRUC timeline] video_origin=" + videoOrigin.ToString("0.#########", CultureInfo.InvariantCulture) +
                " common_origin=" + commonOrigin.ToString("0.#########", CultureInfo.InvariantCulture) +
                " video_delay=" + videoDelay.ToString("0.#########", CultureInfo.InvariantCulture) + " input=" + source;
        }

        internal sealed class FrucTimeline
        {
            internal double VideoOrigin;
            internal double CommonOrigin;
            internal string AudioOrigins = "";
            internal bool HasSubtitles;
            internal bool VideoOriginFromFrame;
            internal double VideoDelay { get { return VideoOrigin - CommonOrigin; } }
        }

        internal static FrucTimeline ProbeTimeline(string ffprobe, string source)
        {
            var scope=SharedInputTimelineCore.CurrentScope;
            return scope==null?ProbeTimelineUncached(ffprobe,source):scope.Probe(ffprobe,source);
        }
        internal static FrucTimeline ProbeTimelineUncached(string ffprobe, string source)
        { return ProbeTimelineWithRunner(ffprobe, source, Run); }

        internal static FrucTimeline ProbeTimelineWithRunner(string ffprobe, string source, ProbeRunner runner)
        {
            string output, reason;
            if (!runner(ffprobe, "-v error -show_entries stream=codec_type,start_time -of default=noprint_wrappers=0 " + Quote(source),
                15000, out output, out reason)) throw new InvalidOperationException("Interpolation timestamp probe failed: " + reason);
            double videoOrigin = double.NaN, commonOrigin = double.PositiveInfinity;
            var audioOrigins = new List<string>();
            bool hasSubtitles = false;
            string type = "";
            foreach (string raw in output.Split(new char[]{'\r','\n'}, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = raw.Trim();
                if (line.StartsWith("codec_type=", StringComparison.Ordinal))
                {
                    type = line.Substring(11);
                    if (type == "subtitle") hasSubtitles = true;
                }
                else if (line.StartsWith("start_time=", StringComparison.Ordinal))
                {
                    double time;
                    if (!double.TryParse(line.Substring(11), NumberStyles.Float, CultureInfo.InvariantCulture, out time) || double.IsNaN(time) || double.IsInfinity(time)) continue;
                    if (type == "video" && double.IsNaN(videoOrigin)) videoOrigin = time;
                    if (type == "audio") { string stamp=time.ToString("0.#########",CultureInfo.InvariantCulture); if(!audioOrigins.Contains(stamp))audioOrigins.Add(stamp); }
                    if (type == "video" || type == "audio") commonOrigin = Math.Min(commonOrigin, time);
                }
            }
            bool fromFrame = false;
            if (double.IsNaN(videoOrigin))
            {
                // Matroska workfiles can lack stream start_time despite valid decoded PTS.
                // Read only the initial video packets; use the first displayed frame, not DTS,
                // the container origin, or an assumed zero (which can lose A/V delay).
                if (!runner(ffprobe, "-v error -select_streams v:0 -read_intervals \"%+#64\" -show_frames -show_entries frame=best_effort_timestamp_time -of default=noprint_wrappers=0 " + Quote(source),
                    15000, out output, out reason)) throw new InvalidOperationException("Interpolation first video frame probe failed: " + reason);
                if (!TryFirstFrameOrigin(output, out videoOrigin))
                    throw new InvalidOperationException("Interpolation requires a known video start_time or first decoded frame timestamp: " + source);
                commonOrigin = Math.Min(commonOrigin, videoOrigin);
                fromFrame = true;
            }
            if (double.IsInfinity(commonOrigin))
                throw new InvalidOperationException("Interpolation requires a known video start_time: " + source);
            return new FrucTimeline { VideoOrigin = videoOrigin, CommonOrigin = commonOrigin, AudioOrigins = string.Join(",",audioOrigins.ToArray()), VideoOriginFromFrame = fromFrame, HasSubtitles = hasSubtitles };
        }

        internal static bool TryFirstFrameOrigin(string output, out double origin)
        {
            origin = double.NaN;
            bool frame = false;
            foreach (string raw in output.Split(new char[]{'\r','\n'}, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = raw.Trim();
                if (line == "[FRAME]") { if (frame) return false; frame = true; }
                else if (frame && line == "[/FRAME]") return false;
                else if (frame && line.StartsWith("best_effort_timestamp_time=", StringComparison.Ordinal))
                {
                    double time;
                    if (!double.TryParse(line.Substring("best_effort_timestamp_time=".Length), NumberStyles.Float, CultureInfo.InvariantCulture, out time) || double.IsNaN(time) || double.IsInfinity(time)) return false;
                    origin = time;
                    return true;
                }
            }
            return false;
        }

        internal static string JoinArguments(IEnumerable<string> args)
        {
            StringBuilder command = new StringBuilder();
            foreach (string arg in args) { if (command.Length > 0) command.Append(' '); command.Append(Quote(arg)); }
            return command.ToString();
        }

        internal const string HdrNotice = "[FRUC HDR] P010 10-bit interpolation; no SDR conversion. HDR color signaling retained. Static mastering/CLL and dynamic HDR metadata preservation is not guaranteed by this encoding route.";
        internal static string InputFilter(string fps,string perf,string grid,bool highDepth)
        {
            string format=highDepth?"p010le":"nv12";
            return "setpts=PTS-STARTPTS,format="+format+",hwupload,fruc_vulkan=fps="+fps+":perf="+perf+":grid="+grid+",hwdownload,format="+format+",";
        }
        private static readonly HashSet<string> depthCache = new HashSet<string>();
        internal static bool Validate10BitSamples(byte[] bytes,out string reason)
        {
            reason=""; const int width=1024,height=128,frameBytes=width*height*3;
            if(bytes==null || bytes.Length!=frameBytes*3){reason="P010 probe did not produce three complete 10-bit frames";return false;}
            // A smooth ramp is not a pixel-identity oracle: small optical-flow displacements
            // legitimately change its code values. Wide constant plateaus isolate precision.
            // Inspect originals everywhere; inspect the generated frame only in tile interiors.
            // Each tile is 64 pixels wide. A 24-pixel margin isolates the shader's <=20px
            // static-guard transition. Test low two-bit residues as well as the coarse level.
            for(int f=0;f<3;f++)for(int y=0;y<height;y++)for(int x=0;x<width;x++) {
                if(f==1 && (x%64<24 || x%64>=40))continue;
                int tile=x/64,expected=64+52*tile+tile%4;
                int offset=f*frameBytes+(y*width+x)*2,value=bytes[offset]|bytes[offset+1]<<8;
                if(Math.Abs(value-expected)>1){reason="P010 plateau precision mismatch at frame="+f+" x="+x+" y="+y+" expected="+expected+" actual="+value;return false;}
            }
            for(int f=0;f<3;f++)for(int i=width*height*2;i<frameBytes;i+=2){
                int offset=f*frameBytes+i,value=bytes[offset]|bytes[offset+1]<<8;
                if(Math.Abs(value-512)>1){reason="P010 neutral chroma precision mismatch at frame="+f;return false;}
            }
            return true;
        }
        internal static bool TryPreflight10(string ffmpeg,string perf,string grid,out string reason,string diagnosticDirectory = null)
        {
            reason="";CapabilityReport report;
            if(!TryInspect(ffmpeg,perf,grid,out report,out reason))return false;
            string resolved=grid=="auto"?LargestGrid(report.Evidence):grid;
            string key=Path.GetFullPath(ffmpeg)+"|"+VulkanDevicePolicy.DeviceName+"|"+new FileInfo(ffmpeg).Length+"|"+File.GetLastWriteTimeUtc(ffmpeg).Ticks+"|"+perf+"|"+resolved;
            lock(depthCache)if(depthCache.Contains(key))return true;
            string path=Path.Combine(Path.GetTempPath(),"FGS_P010_"+Guid.NewGuid().ToString("N")+".yuv");
            try {
                var args=new List<string>{"-hide_banner","-v","error","-nostdin","-y","-init_hw_device",VulkanDevicePolicy.Spec("vk"),"-filter_hw_device","vk",
                    "-f","lavfi","-i","nullsrc=size=1024x128:rate=24:duration=0.125,format=yuv420p10le,geq=lum='64+52*floor(X/64)+mod(floor(X/64),4)':cb=512:cr=512",
                    "-vf",InputFilter("48",perf,resolved,true)+"format=yuv420p10le","-frames:v","3","-an","-c:v","rawvideo","-pix_fmt","yuv420p10le","-f","rawvideo",path};
                string output,error;
                bool completed=Run(ffmpeg,JoinArguments(args),30000,out output,out error);
                if(!string.IsNullOrEmpty(diagnosticDirectory)) {
                    Directory.CreateDirectory(diagnosticDirectory);
                    File.WriteAllText(Path.Combine(diagnosticDirectory,"P010_probe.txt"),report.Version+Environment.NewLine+JoinArguments(args)+Environment.NewLine+output+Environment.NewLine+error);
                    if(File.Exists(path))File.Copy(path,Path.Combine(diagnosticDirectory,"P010_precision.yuv"),true);
                }
                if(!completed) {reason="FRUC P010/HDR validation failed; no 8-bit fallback. "+error+" "+output;return false;}
                if(!Validate10BitSamples(File.ReadAllBytes(path),out reason)){reason="FRUC P010/HDR validation failed; "+reason;return false;}
                lock(depthCache)depthCache.Add(key);return true;
            } catch(Exception ex){reason="FRUC P010/HDR validation failed: "+ex.Message;return false;}
            finally {try{File.Delete(path);}catch{}}
        }

        internal static BridgeExecutionStage CreateVideoPreprocess(string ffmpeg, string ffprobe, string source,
            string output, string cwd, string fps, string perf, string grid, double duration, int index, int total, bool highDepth = false)
        {
            List<string> args = new List<string>{"-hide_banner", "-stats", "-progress", "pipe:2", "-stats_period", "0.5", "-y",
                "-init_hw_device", VulkanDevicePolicy.Spec("vk"), "-filter_hw_device", "vk", "-i", source,
                "-filter_complex", "[0:v:0]" + InputFilter(fps,perf,grid,highDepth) + "format=" + (highDepth ? "yuv420p10le" : "yuv420p") + "[vout]",
                "-map", "[vout]", "-an", "-sn", "-dn", "-map_metadata", "0", "-c:v", "ffv1", "-level", "3",
                "-pix_fmt", highDepth ? "yuv420p10le" : "yuv420p", "-fps_mode", "passthrough", output};
            return new BridgeExecutionStage { ToolPath = ffmpeg, WorkingDirectory = cwd, DirectArguments = JoinArguments(args),
                FrucArguments = args, FrucProbePath = ffprobe, ProgressDurationSeconds = duration,
                StageCurrent = index, StageTotal = total, StageText = "FRUC Vulkan shared video preprocessing" };
        }

        internal static void AttachAv1RemuxTimeline(BridgeExecutionStage stage, string ffprobe,
            string video, string original, IList<string> originalArguments, string engine = "FRUC")
        {
            AttachEncodedRemuxTimeline(stage,ffprobe,video,original,originalArguments,"AV1 "+engine);
        }

        internal static void AttachEncodedRemuxTimeline(BridgeExecutionStage stage,string ffprobe,
            string video,string original,IList<string> originalArguments,string label)
        {
            AttachExactRemuxTimeline(stage,ffprobe,video,original,originalArguments,label,null);
        }

        internal static void AttachExactRemuxTimeline(BridgeExecutionStage stage,string ffprobe,
            string video,string original,IList<string> originalArguments,string label,Func<double> displayedOrigin)
        {
            stage.SharedEncodedRemuxTimeline=true;
            // Encoded workfiles may rebase timestamps. Probe the actual video immediately before mux.
            stage.BeforeRunPreparation = delegate
            {
                FrucTimeline source = ProbeTimeline(ffprobe, original);
                FrucTimeline coded = ProbeTimeline(ffprobe, video);
                var exactOrigin=displayedOrigin??stage.ExactRemuxDisplayedOrigin;
                if(exactOrigin!=null)source=VfrCandidateHostCore.WithDisplayedOrigin(source,exactOrigin());
                List<string> args = new List<string>(originalArguments);
                int first = args.IndexOf("-i"), second = -1;
                for (int i = first + 2; i < args.Count; i++) if (args[i] == "-i") { second = i; break; }
                if (first < 0 || second < 0) throw new InvalidOperationException(label+" mux inputs are missing.");
                string sourceShift = (-source.CommonOrigin).ToString("0.#########", CultureInfo.InvariantCulture);
                args.InsertRange(second, new string[]{"-itsoffset", sourceShift});
                args.InsertRange(first, new string[]{"-itsoffset", (source.VideoDelay - coded.VideoOrigin).ToString("0.#########", CultureInfo.InvariantCulture)});
                args.Insert(0, "-copyts");
                stage.DirectArguments = JoinArguments(args);
                return "[" + label + " remux timeline] source_common=" + source.CommonOrigin.ToString("0.#########", CultureInfo.InvariantCulture) +
                    " source_video_delay=" + source.VideoDelay.ToString("0.#########", CultureInfo.InvariantCulture) +
                    " source_audio_origins=" + source.AudioOrigins + " audio_shift=" + sourceShift + " coded_video_origin=" + coded.VideoOrigin.ToString("0.#########", CultureInfo.InvariantCulture);
            };
        }

        // Appending an input leaves all existing audio, attachment and filter indices intact.
        // A separate demuxer prevents sparse copied subtitles from pacing the audio input.
        internal static bool SeparateMatroskaSubtitleInput(List<string> args, Func<string, bool> hasSubtitles)
        {
            if (args.Count == 0 || !args[args.Count - 1].EndsWith(".mkv", StringComparison.OrdinalIgnoreCase))
                return false;

            var inputs = new List<int>();
            int subtitleMap = -1, sourceIndex = -1;
            for (int i = 0; i < args.Count - 1; i++)
            {
                if (args[i] == "-i") inputs.Add(i++);
                else if (args[i] == "-map")
                {
                    string spec = args[++i];
                    if (spec.EndsWith(":s?", StringComparison.Ordinal) &&
                        int.TryParse(spec.Substring(0, spec.Length - 3), NumberStyles.None, CultureInfo.InvariantCulture, out sourceIndex))
                    {
                        subtitleMap = i;
                        break;
                    }
                }
            }
            if (subtitleMap < 0 || sourceIndex >= inputs.Count) return false;
            int source = inputs[sourceIndex];
            string path = args[source + 1];
            if (!hasSubtitles(path)) return false;

            var subtitleInput = new List<string> { "-vn", "-an", "-dn" };
            int sourceOptionsStart = sourceIndex == 0 ? 0 : inputs[sourceIndex - 1] + 2;
            for (int i = sourceOptionsStart; i < source; i++)
            {
                string option = args[i];
                switch (option)
                {
                    case "-ss": case "-sseof": case "-t": case "-to": case "-itsoffset": case "-seek_timestamp":
                        if (i + 1 >= source) throw new InvalidOperationException("Incomplete FFmpeg input timing option: " + option);
                        subtitleInput.Add(option);
                        subtitleInput.Add(args[++i]);
                        break;
                    case "-accurate_seek": case "-noaccurate_seek":
                        subtitleInput.Add(option);
                        break;
                }
            }
            subtitleInput.Add("-i");
            subtitleInput.Add(path);
            args[subtitleMap] = inputs.Count.ToString(CultureInfo.InvariantCulture) + ":s?";
            args.InsertRange(inputs[inputs.Count - 1] + 2, subtitleInput);
            args.Insert(source, "-sn");
            return true;
        }

        internal static string Quote(string value)
        {
            // ProcessStartInfo arguments use Windows command-line quoting, never CMD escaping.
            StringBuilder b = new StringBuilder(); b.Append('"'); int slash = 0;
            foreach (char c in value)
            {
                if (c == '\\') { slash++; continue; }
                if (c == '"') { b.Append('\\', slash * 2 + 1); b.Append('"'); slash = 0; continue; }
                if (slash > 0) { b.Append('\\', slash); slash = 0; } b.Append(c);
            }
            if (slash > 0) b.Append('\\', slash * 2); b.Append('"'); return b.ToString();
        }
    }

    internal static class SharedInterpolationEncodeCore
    {
        internal static void NormalizeRenderedCadence(List<string> args,string fps)
        {
            int graph=args.IndexOf("-filter_complex");
            if(graph<0||!args[graph+1].Contains("[vout]"))throw new InvalidOperationException("Rendered cadence graph missing");
            string[] rate=fps.Split('/');
            string clock=(rate.Length==2?rate[1]:"1")+"/"+rate[0];
            string tail=args[graph+1].Contains("blend_vulkan=")&&!args[graph+1].Contains(SharedGrainCore.PlatePtsGuard)?SharedGrainCore.PlatePtsGuard:"";
            tail+=",settb=expr="+clock+",setpts=N,fps=fps="+fps+":round=near:eof_action=pass";
            args[graph+1]=args[graph+1].Replace("[vout]",tail+"[vout]");
        }
        internal static List<string> BuildRenderCache(IList<string> original,string output,string pixelFormat)
        {
            var args=new List<string>(original);int graph=args.IndexOf("-filter_complex");
            if(graph<0||!args[graph+1].Contains("[vout]"))throw new InvalidOperationException("Shared render graph missing");
            args.RemoveRange(graph+2,args.Count-graph-2);
            if(args[graph+1].Contains("blend_vulkan=")&&!args[graph+1].Contains(SharedGrainCore.PlatePtsGuard))args[graph+1]=args[graph+1].Replace("[vout]",SharedGrainCore.PlatePtsGuard+"[vout]");
            args.AddRange(new[]{"-map","[vout]","-an","-sn","-dn","-c:v","ffv1","-level","3","-pix_fmt",pixelFormat,"-fps_mode:v","passthrough","-enc_time_base:v","1/1000000",output});
            return args;
        }
        internal static bool CanShare(bool interpolate,bool interlaced,string passMode)
        {return interpolate&&!interlaced&&(passMode=="2PASS"||passMode=="3PASS");}
        internal static List<string> BuildConsumer(IList<string> original,string cached,string audioSource,string fps,
            bool fruc,bool stampBt709,double common,double delay,bool preserveAiPts=false)
        {
            var args=new List<string>(original);int input=args.IndexOf("-i"),graph=args.IndexOf("-filter_complex");
            if(input<0||args[input+1]!=cached||graph<0||!args[graph+1].StartsWith("[0:v:0]",StringComparison.Ordinal))
                throw new InvalidOperationException("Shared interpolation consumer layout changed");
            if(double.IsNaN(common)||double.IsInfinity(common)||double.IsNaN(delay)||double.IsInfinity(delay)||delay<0)
                throw new InvalidOperationException("Shared interpolation timeline invalid");
            string[] rate=fps.Split('/');
            if(!System.Text.RegularExpressions.Regex.IsMatch(fps,@"^[1-9][0-9]*(/[1-9][0-9]*)?$"))throw new InvalidOperationException("Shared interpolation rate invalid");
            string clock=(rate.Length==2?rate[1]:"1")+"/"+rate[0];
            if(args[graph+1]!="[0:v:0]null[vout]")throw new InvalidOperationException("Shared render consumer must not repeat effects");
            if(preserveAiPts)clock="1/1000000";
            string filter=preserveAiPts
                ? "[0:v:0]settb=expr="+clock+",setpts=PTS-STARTPTS+round("+Number(delay)+"/TB),null"
                : "[0:v:0]settb=expr="+clock+",setpts=N,fps=fps="+fps+":round=near:eof_action=pass,setpts=PTS+round("+Number(delay)+"/TB),null";
            if(stampBt709)filter+=",setparams=range=tv:color_primaries=bt709:color_trc=bt709:colorspace=bt709";
            args[graph+1]=filter+"[vout]";
            for(int j=graph+2;j+1<args.Count;j++) {
                if(args[j]=="-r"){args.RemoveRange(j,2);j--;continue;}
                if(args[j]=="-fps_mode"||args[j]=="-fps_mode:v")args[j+1]="passthrough";
                if(args[j]=="-t"){double length;if(double.TryParse(args[j+1],NumberStyles.Float,CultureInfo.InvariantCulture,out length))args[j+1]=Number(length+delay);}
                if(args[j]=="-map"&&(args[j+1].StartsWith("0:a",StringComparison.Ordinal)||args[j+1].StartsWith("0:s",StringComparison.Ordinal)||args[j+1].StartsWith("0:t",StringComparison.Ordinal)))args[j+1]="1"+args[j+1].Substring(1);
                if((args[j]=="-map_metadata"||args[j]=="-map_chapters")&&args[j+1]=="0")args[j+1]="1";
            }
            args.InsertRange(input+2,new[]{"-itsoffset",Number(-common),"-i",audioSource});
            args.Insert(0,"-copyts");
            // The clock filter advertises the same rational cadence as its one-frame-per-tick input.
            args.InsertRange(args.Count-1,new[]{"-enc_time_base:v",clock});
            if(!args.Contains("-fps_mode")&&!args.Contains("-fps_mode:v"))args.InsertRange(args.Count-1,new[]{"-fps_mode:v","passthrough"});
            for(int j=0;j+1<args.Count;j++)if(args[j]=="-init_hw_device"||args[j]=="-filter_hw_device"){args.RemoveRange(j,2);j--;}
            if(stampBt709)args.InsertRange(args.Count-1,new[]{"-color_range","tv","-color_primaries","bt709","-color_trc","bt709","-colorspace","bt709"});
            return args;
        }
        internal static void AttachConsumer(BridgeExecutionStage stage,string ffprobe,string cached,string audioSource,
            string fps,bool fruc,bool stampBt709,bool preserveAiPts=false)
        {
            if(stage.BeforeRunPreparation!=null)throw new InvalidOperationException("Shared interpolation consumer already prepared");
            var frozen=new List<string>(stage.OriginalArguments);
            stage.BeforeRunPreparation=delegate {
                var timeline=SharedFrucCore.ProbeTimeline(ffprobe,audioSource);
                stage.DirectArguments=SharedFrucCore.JoinArguments(BuildConsumer(frozen,cached,audioSource,fps,fruc,stampBt709,timeline.CommonOrigin,timeline.VideoDelay,preserveAiPts));
                return "[Shared interpolation encode] reuse fully rendered frames; interpolation/LUT/grain/subtitles run once; delay="+Number(timeline.VideoDelay);
            };
        }
        static string Number(double value){return value.ToString("0.#########",CultureInfo.InvariantCulture);}
    }

    // E8 internal backend selector. Existing SVP graph planning, dependencies and
    // shared clocks remain intact; only the prepared Y4M producer is exchanged.
    // No UI/config exposure until actual GPU validation. Workfile and preview
    // producer contracts not yet qualified here must fail explicitly.
    // Internal host-integration switch only. The accepted release and CFR
    // routes do not depend on the candidate runtime or its PTS contract.
    internal static class VfrCandidateHostCore
    {
        internal const string EngineCommit="d58330f38e45606f13b4437c9d7bb939a2825537";
        // v5.5.0: the qualified presentation-clock engine is the normal shared
        // production path. An explicit zero is reserved for historical CI
        // contracts; no file marker or global user environment setup is needed.
        internal static bool Enabled { get { return System.Environment.GetEnvironmentVariable("FGS_VFR_CANDIDATE")!="0"; } }
        internal static string SourceNominal(MediaProbeInfo info,bool allowUnknown)
        {
            foreach(string value in new[]{info==null?"":info.NominalFrameRate,info==null?"":info.AvgFrameRate})
            {
                string[] p=(value??"").Split('/');int n,d;
                if(p.Length==2&&int.TryParse(p[0],NumberStyles.None,CultureInfo.InvariantCulture,out n)&&
                    int.TryParse(p[1],NumberStyles.None,CultureInfo.InvariantCulture,out d)&&n>0&&d>0)
                    return n.ToString(CultureInfo.InvariantCulture)+"/"+d.ToString(CultureInfo.InvariantCulture);
            }
            if(allowUnknown)return "0/0";
            throw new InvalidDataException("EchoFG VFR transport requires a positive nominal rational.");
        }
        internal static bool TryTarget(MediaProbeInfo info,string requested,long componentLimit,out InterpolationFrameRate target,out string error)
        {
            target=null;InterpolationFrameRate planning;string ignored;
            string source=InterpolationFrameRateCore.TryNominalSourceRate(info,1000,out planning,out ignored)?planning.Rational:"";
            if(!InterpolationFrameRateCore.TryParse(requested,source,out target,out error))return false;
            if(target.Fps>240||target.Numerator>componentLimit||target.Denominator>componentLimit)
            {error="VFR target exceeds the worker target-rate contract.";return false;}
            return true;
        }
        // These pins identify the frozen *test* candidate, not an accepted
        // distribution lock. Old installed worker binaries must not ignore pts.
        internal static void RequireRifeRuntime(string root)
        {
            foreach(var pin in new[]{
                new[]{"AIVideoFrameGeneration.Capture.dll","5db308ed8d8dc9988883522a307d8f6e713c1e82c5313052967ef376c9665b86"},
                new[]{"FGS_RifeNvdec.dll","9fb36ecd9a7826fe648f9fbcf0c34e3a7dcf1e4072b5059dace3b5f05f98e691"},
                new[]{"FGS_RifeNvenc.dll","72e98671097ac3319631374e241505a913831007c64f60471ae97e4bb5f4c9ff"},
                new[]{"FGS_RifeGpuBridge.dll","1fe7382fadfaf2c3c845af915ef664fc238aa0a124e43e168578529c6ed23cdc"},
                new[]{"FGS_RifeSupervisor.exe","4e82a21c38c099eef37bbb01dbd1f303a30d59d304e34a3301dc33e6773eda67"}})
                RifeHevcCore.RequireSha(Path.Combine(root,pin[0]),pin[1]);
        }
        internal static void RequireEchoRuntime(string root)
        {
            RifeHevcCore.RequireSha(Path.Combine(root,"EchoProducer.exe"),"8c4e0cabe2d2ed2995a9380a96adedec923737eb6899438fcfc101a5cf94981a");
            RifeHevcCore.RequireSha(Path.Combine(root,"EchoDropIn.exe"),"3b994ecc3917b0f568490300d85aca661a1af88387ccdf253bd5365640fe0eaf");
        }
        static string Value(IDictionary<string,string> m,string k)
        {string v;if(!m.TryGetValue(k,out v)||string.IsNullOrEmpty(v))throw new InvalidDataException("Missing exact-clock metric: "+k);return v;}
        static long Integer(IDictionary<string,string> m,string k)
        {long v;if(!long.TryParse(Value(m,k),NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out v))throw new InvalidDataException("Invalid exact-clock metric: "+k);return v;}
        static int[] Rational(string value,bool unknown)
        {
            string[] p=value.Split('/');int n,d;
            if(p.Length!=2||!int.TryParse(p[0],NumberStyles.None,CultureInfo.InvariantCulture,out n)||
                !int.TryParse(p[1],NumberStyles.None,CultureInfo.InvariantCulture,out d)||n<0||d<0||
                (!unknown&&(n==0||d==0))||(n>0&&d==0))
                throw new InvalidDataException("Invalid exact-clock rational: "+value);
            return new[]{n,d};
        }
        internal static IDictionary<string,string> ReadClockMetrics(string work)
        {
            var result=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(string line in File.ReadAllLines(RifeFilteredCore.MetricsPath(work)))
            {
                int p=line.IndexOf('=');
                if(p<=0)continue;
                string key=line.Substring(0,p);
                if(result.ContainsKey(key))throw new InvalidDataException("Ambiguous worker metric: "+key);
                result.Add(key,line.Substring(p+1));
            }
            return result;
        }
        internal static double DisplayedOrigin(string work)
        {
            var m=ReadClockMetrics(work);
            int[] tb=Rational(Value(m,"source_timebase"),false);
            return (double)((decimal)Integer(m,"source_first_pts")*tb[0]/tb[1]);
        }
        internal static SharedFrucCore.FrucTimeline WithDisplayedOrigin(SharedFrucCore.FrucTimeline original,double video)
        {
            if(double.IsNaN(video)||double.IsInfinity(video))throw new InvalidDataException("Invalid displayed video origin.");
            double common=video;
            foreach(string raw in (original.AudioOrigins??"").Split(new[]{','},StringSplitOptions.RemoveEmptyEntries))
            {
                double stamp;
                if(!double.TryParse(raw,NumberStyles.Float,CultureInfo.InvariantCulture,out stamp)||double.IsNaN(stamp)||double.IsInfinity(stamp))
                    throw new InvalidDataException("Invalid source audio origin.");
                common=Math.Min(common,stamp);
            }
            // Do not mutate the shared timeline-probe cache.
            return new SharedFrucCore.FrucTimeline{VideoOrigin=video,CommonOrigin=common,AudioOrigins=original.AudioOrigins,
                HasSubtitles=original.HasSubtitles,VideoOriginFromFrame=true};
        }
        // A direct Y4M consumer must establish its audio shift before the producer starts.
        // Inspect a bounded decoded prefix, then compare its first display PTS to the
        // actual producer evidence before publishing the result. Never use stream start_time as a substitute.
        internal static SharedFrucCore.FrucTimeline ProbePipeTimeline(BridgeExecutionStage stage,string probe,string source)
        {
            var original=SharedFrucCore.ProbeTimeline(probe,source);
            if(stage.PipeClockEvidence==null&&!MvuBackendCore.IsProducer(stage)&&!SharedSvpCore.IsProducer(stage))return original;
            string output,reason;
            if(!SharedFrucCore.Run(probe,"-v error -select_streams v:0 -read_intervals \"%+#64\" -show_frames -show_streams -show_entries frame=pts:stream=time_base -of compact=p=1:nk=0 "+SharedFrucCore.Quote(source),30000,out output,out reason))
                throw new InvalidDataException("EchoFG first displayed PTS probe failed: "+reason);
            long? first=null;int[] tb=null;
            foreach(string line in output.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries))
            {
                var fields=line.Split('|');
                if(fields[0]=="frame"&&!first.HasValue)
                {
                    long pts;string value=null;
                    foreach(string field in fields)if(field.StartsWith("pts=",StringComparison.Ordinal))value=field.Substring(4);
                    if(!long.TryParse(value,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out pts))throw new InvalidDataException("EchoFG first decoded frame has no original PTS.");
                    first=pts;
                }
                if(fields[0]=="stream")foreach(string field in fields)if(field.StartsWith("time_base=",StringComparison.Ordinal))tb=Rational(field.Substring(10),false);
            }
            if(!first.HasValue||tb==null)throw new InvalidDataException("EchoFG first display clock could not be established.");
            double origin=(double)first.Value*tb[0]/tb[1];stage.PipeDisplayedOrigin=origin;
            return WithDisplayedOrigin(original,origin);
        }
        // Compressed output PTS only. Decode-order packets can be reordered;
        // validate sorted presentation order without decoding any pictures.
        internal static void ValidateOutputGrid(IList<long> pts,int tbNum,int tbDen,long frames,long targetNum,long targetDen)
        {
            if(pts==null||pts.Count==0||pts.Count!=frames||tbNum<=0||tbDen<=0||targetNum<=0||targetDen<=0)
                throw new InvalidDataException("RIFE final video packet count/timebase mismatch.");
            var ordered=new List<long>(pts);ordered.Sort();
            var step=new System.Numerics.BigInteger(targetDen)*tbDen;
            var scale=new System.Numerics.BigInteger(tbNum)*targetNum;
            for(int j=0;j<ordered.Count;j++)
            {
                if(ordered[j]==long.MinValue||(j>0&&ordered[j]<=ordered[j-1]))
                    throw new InvalidDataException("RIFE final video has duplicate or missing PTS.");
                // Each endpoint can be rounded by half a container clock tick;
                // their difference may deviate by one tick, but never accumulate.
                var error=System.Numerics.BigInteger.Abs((new System.Numerics.BigInteger(ordered[j])-ordered[0])*scale-j*step);
                if(error>scale)throw new InvalidDataException("RIFE final video is not on the requested CFR grid at frame "+j);
            }
        }
        internal static string VerifyOutputGrid(string ffprobe,string path,long frames,InterpolationFrameRate target,Func<bool> cancelled,string label="RIFE")
        {
            var args=new[]{"-v","error","-select_streams","v:0","-show_packets","-show_streams","-show_entries",
                "packet=pts:stream=time_base","-of","compact=p=1:nk=0",path};
            var si=new ProcessStartInfo(ffprobe,SharedFrucCore.JoinArguments(args)){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
            var pts=new List<long>();int[] tb=null;
            using(var p=Process.Start(si))
            {
                if(p==null)throw new IOException("Could not start final video packet probe.");
                var stderr=p.StandardError.ReadToEndAsync();
                try
                {
                    while(true)
                    {
                        var read=p.StandardOutput.ReadLineAsync();
                        var idle=Stopwatch.StartNew();
                        while(!read.Wait(100))
                        {
                            if(cancelled!=null&&cancelled())throw new OperationCanceledException();
                            if(idle.ElapsedMilliseconds>60000)throw new IOException("Final packet probe produced no output for 60 seconds.");
                        }
                        if(cancelled!=null&&cancelled())throw new OperationCanceledException();
                        string line=read.Result;if(line==null)break;
                        var fields=line.Split('|');
                        if(fields[0]=="packet")
                        {
                            long stamp=long.MinValue;bool found=false;
                            foreach(string field in fields)if(field.StartsWith("pts=",StringComparison.Ordinal))
                            {
                                if(found||!long.TryParse(field.Substring(4),NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out stamp)||stamp==long.MinValue)
                                    throw new InvalidDataException("Invalid final video packet PTS.");
                                found=true;
                            }
                            if(!found||pts.Count>=frames)throw new InvalidDataException("Final video has missing or extra packets.");
                            pts.Add(stamp);
                        }
                        else if(fields[0]=="stream")
                            foreach(string field in fields)if(field.StartsWith("time_base=",StringComparison.Ordinal))
                            {
                                if(tb!=null)throw new InvalidDataException("Ambiguous final video timebase.");
                                tb=Rational(field.Substring(10),false);
                            }
                    }
                    var exit=Stopwatch.StartNew();
                    while(!p.WaitForExit(100))
                    {
                        if(cancelled!=null&&cancelled())throw new OperationCanceledException();
                        if(exit.ElapsedMilliseconds>60000)throw new IOException("Final packet probe did not exit.");
                    }
                    string detail=stderr.GetAwaiter().GetResult();
                    if(p.ExitCode!=0||!string.IsNullOrWhiteSpace(detail))throw new IOException("Final video packet probe failed: "+detail);
                }
                finally{if(!p.HasExited){try{p.Kill();p.WaitForExit();}catch{}}}
            }
            if(tb==null)throw new InvalidDataException("Final video packet timebase missing.");
            ValidateOutputGrid(pts,tb[0],tb[1],frames,target.Numerator,target.Denominator);
            return "["+label+" exact final clock] video_packets="+pts.Count+" target="+target.Rational+" timebase="+tb[0]+"/"+tb[1]+"; compressed PTS grid verified";
        }
        internal static long ValidateEchoClock(IList<string> lines,string targetRate)
        { return Integer(ReadEchoClock(lines,targetRate),"source_exact_expected_frames"); }
        internal static double EchoDisplayedOrigin(IList<string> lines,string targetRate)
        {
            var m=ReadEchoClock(lines,targetRate);int[] tb=Rational(Value(m,"source_timebase"),false);
            return (double)Integer(m,"source_first_pts")*tb[0]/tb[1];
        }
        static IDictionary<string,string> ReadEchoClock(IList<string> lines,string targetRate)
        {
            var m=new Dictionary<string,string>(StringComparer.Ordinal);
            string stats=null;int clocks=0;
            var allowed=new Dictionary<string,string>{{"source_timebase","source_timebase"},{"first_pts","source_first_pts"},
                {"last_pts","source_last_pts"},{"last_duration","source_last_duration"},{"previous_delta","source_last_delta"}};
            foreach(string line in lines)
            {
                if(line.StartsWith("ECHO_CLOCK ",StringComparison.Ordinal))
                {
                    clocks++;
                    foreach(string field in line.Substring(11).Split(' '))
                    {
                        int at=field.IndexOf('=');string key;
                        if(at>0&&allowed.TryGetValue(field.Substring(0,at),out key))
                        {
                            if(m.ContainsKey(key))throw new InvalidDataException("EchoFG ambiguous clock evidence.");
                            m.Add(key,field.Substring(at+1));
                        }
                    }
                }
                else if(line.StartsWith("ECHO_STATS=",StringComparison.Ordinal))
                {
                    if(stats!=null)throw new InvalidDataException("EchoFG duplicate statistics.");
                    stats=line.Substring(11);
                }
            }
            if(clocks!=2||stats==null)throw new InvalidDataException("EchoFG exact presentation evidence missing.");
            var json=new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(stats) as Dictionary<string,object>;
            if(json==null||!json.ContainsKey("input_frames")||!json.ContainsKey("output_frames"))throw new InvalidDataException("EchoFG exact frame count missing.");
            m["source_frames"]=Convert.ToString(json["input_frames"],CultureInfo.InvariantCulture);
            m["source_exact_expected_frames"]=Convert.ToString(json["output_frames"],CultureInfo.InvariantCulture);
            m["source_clock_mode"]="pts";m["target_rate"]=targetRate;
            m["source_end_policy"]=Integer(m,"source_last_duration")>0?"frame-duration":Integer(m,"source_last_delta")>0?"previous-display-interval":"nominal-single-frame";
            long frames=Integer(m,"source_exact_expected_frames");
            ValidateClock(m,frames,true,int.MaxValue);
            return m;
        }

        // Independent host recomputation. No source average or CFR tick count
        // participates in the PTS count. A full-source host run never accepts clip.
        internal static void ValidateDirectClock(IDictionary<string,string> m,long outputFrames)
        {
            ValidateClock(m,outputFrames,false);
        }
        internal static void ValidateFilteredClock(IDictionary<string,string> m,long outputFrames)
        {
            ValidateClock(m,outputFrames,true);
        }
        static void ValidateClock(IDictionary<string,string> m,long outputFrames,bool filtered,int componentLimit=100000000)
        {
            if(Value(m,"source_clock_mode")!="pts")throw new InvalidDataException("RIFE exact-clock mode was not used.");
            long count=Integer(m,"source_frames"),first=Integer(m,"source_first_pts"),last=Integer(m,"source_last_pts"),
                duration=Integer(m,"source_last_duration"),delta=Integer(m,"source_last_delta");
            var span=new System.Numerics.BigInteger(last)-first;
            if(count<=0||outputFrames<=0||first==long.MinValue||last==long.MinValue||span<0||duration<0||delta<0||
                (count==1&&(span!=0||delta!=0))||(count>1&&(span<=0||delta<=0||delta>span)))
                throw new InvalidDataException("Invalid RIFE presentation-clock evidence.");
            int[] tb=Rational(Value(m,"source_timebase"),false),dst=Rational(Value(m,"target_rate"),false);
            if(dst[0]>componentLimit||dst[1]>componentLimit||(long)dst[0]>240L*dst[1]||dst[0]<dst[1])
                throw new InvalidDataException("Invalid RIFE exact target rate.");
            var numerator=span*tb[0]*dst[0];
            var denominator=new System.Numerics.BigInteger(tb[1])*dst[1];
            string policy=Value(m,"source_end_policy");
            if(duration>0&&policy==(filtered?"frame-duration":"packet-duration"))numerator+=new System.Numerics.BigInteger(duration)*tb[0]*dst[0];
            else if(duration==0&&delta>0&&policy=="previous-display-interval")numerator+=new System.Numerics.BigInteger(delta)*tb[0]*dst[0];
            else if(count==1&&duration==0&&delta==0&&policy=="nominal-single-frame")
            {
                // Old IPC metrics do not publish the graph's nominal source rate.
                // A single no-duration picture is still checked against the worker's
                // explicit count and the final encoded PTS grid; no guessed rate.
                if(filtered&&!m.ContainsKey("source_rate"))
                {
                    if(Integer(m,"source_exact_expected_frames")!=outputFrames)
                        throw new InvalidDataException("Filtered single-frame count mismatch.");
                    return;
                }
                int[] src=Rational(Value(m,"source_rate"),false);
                numerator=numerator*src[0]+new System.Numerics.BigInteger(src[1])*dst[0]*tb[1];
                denominator*=src[0];
            }
            else throw new InvalidDataException("RIFE exact-clock EOF policy mismatch.");
            if(numerator<=0||(numerator+denominator-1)/denominator!=outputFrames||Integer(m,"source_exact_expected_frames")!=outputFrames)
                throw new InvalidDataException("RIFE exact presentation-clock frame-count proof failed.");
        }
    }

    internal static class EchoBackendCore
    {
        internal const string StateKey="FG_INTERPOLATION_BACKEND";
        internal const string EngineName="ECHOFG", OccEngineName="OCCFGV3";
        internal static bool IsOccEngine(string engine){return string.Equals(engine,OccEngineName,StringComparison.OrdinalIgnoreCase)||string.Equals(engine,"OCCFGV2",StringComparison.OrdinalIgnoreCase);}
        internal static bool IsEngine(string engine){return engine==EngineName||IsOccEngine(engine);}
        internal static bool IsStoredIndex(int index){return index==5||index==7;}
        internal static string Backend(string engine){return IsOccEngine(engine)?"OccFGv3":"EchoFG";}
        internal static bool IsOcc(IDictionary<string,string> state){return IsOccEngine(Value(state,"FG_INTERPOLATION_ENGINE"))||string.Equals(Value(state,StateKey),"OccFGv3",StringComparison.OrdinalIgnoreCase)||string.Equals(Value(state,StateKey),"OccFGv2",StringComparison.OrdinalIgnoreCase);}
        internal const string SceneKey="FG_ECHO_SCENE_THRESHOLD",ScaleKey="FG_ECHO_SYNTH_SCALE";
        internal const string GrainAwareKey="FG_ECHO_GRAIN_AWARE",BidirectionalKey="FG_ECHO_BIDIRECTIONAL";
        static string Value(IDictionary<string,string> state,string key)
        {string v;return state!=null&&state.TryGetValue(key,out v)?v??"":"";}
        internal static bool Enabled(IDictionary<string,string> state)
        {
            return state!=null&&Value(state,"FG_SVP_INTERPOLATE")!="0"&&
                (Value(state,StateKey)=="EchoFG"||IsOcc(state)||Value(state,"FG_INTERPOLATION_ENGINE")==EngineName);
        }
        // The existing SVP consumer plan describes Y4M transport, not the engine
        // implementation. Normalize at the common request boundary, never persist
        // SVP-specific renderer settings as EchoFG settings.
        internal static IDictionary<string,string> NormalizeState(IDictionary<string,string> state)
        {
            if(state==null)return state;
            bool selected=IsEngine(Value(state,"FG_INTERPOLATION_ENGINE"));
            if(!selected&&!Enabled(state))return state;
            if(!selected&&Value(state,"FG_SVP_HDR_BACKEND")=="GPU16"&&(!IsOcc(state)||Value(state,StateKey)=="OccFGv3"))return state;
            var copy=new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);
            copy["FG_INTERPOLATION_ENGINE"]="SVP";copy[StateKey]=IsOcc(state)?"OccFGv3":"EchoFG";
            copy["FG_SVP_HDR_BACKEND"]="GPU16";
            return copy;
        }
        internal static bool RequiresExactTransportTimeline(IDictionary<string,string> state)
        {return VfrCandidateHostCore.Enabled&&Enabled(state);}
        internal static bool RequiresTimedSdrTransport(MediaProbeInfo info,IDictionary<string,string> state)
        {return info!=null&&info.IsHdr&&!info.IsInterlaced&&RequiresExactTransportTimeline(state);}
        // Reuse the existing R08b producer graph; unlike the AV1 IVF route,
        // the HEVC/H264 consumer also owns original audio/subtitle muxing.
        internal static void AttachTimedSdrTransport(BridgeExecutionStage stage,string probe,string source,MediaProbeInfo info,IList<string> original,string tonemap,string settings)
        {
            Require(stage.BeforeRunPreparation==null,"unexpected pre-existing HDR transport preparation");
            var frozen=new List<string>(original);
            stage.PipeProducerArguments="--requests 1 --arg hdr_sdr_pipe=1 "+stage.PipeProducerArguments;
            SharedHdrPreprocessCore.AttachSdrPipeInput(stage,source,info,tonemap,true,settings:settings);
            var upstream=stage.BeforeRunPreparation;
            stage.BeforeRunPreparation=delegate {
                string notice=upstream();
                var timeline=VfrCandidateHostCore.ProbePipeTimeline(stage,probe,source);
                stage.DirectArguments=SharedFrucCore.JoinArguments(SharedHdrPreprocessCore.BuildPipeTimeline(frozen,source,timeline.CommonOrigin,timeline.VideoDelay));
                return notice+"\n[EchoFG HDR SDR transport timeline] original video delay="+timeline.VideoDelay.ToString("0.#########",CultureInfo.InvariantCulture)+"; original audio/subtitles; no HDR workfile";
            };
        }
        // Runtime choice belongs to the frozen task, never to the process environment.
        static string RuntimeDir(string root,bool occ)
        {return Path.Combine(root,occ?"_OccFGv3":"_EchoFG");}
        static IEnumerable<string> RuntimeFiles(bool occ)
        {
            yield return "EchoProducer.exe";yield return "EchoDropIn.exe";
            int count=occ?62:23;
            for(int i=0;i<count;i++)yield return "dropin\\"+i.ToString(CultureInfo.InvariantCulture)+".cso";
            yield return "dropin\\ToRgb.cso";yield return "dropin\\ToYuv.cso";
        }
        static void VerifyOccRuntime(string root)
        {
            string dir=RuntimeDir(root,true);
            var hashes=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(string line in File.ReadAllLines(Path.Combine(dir,"SHA256.txt")))
            {
                int split=line.IndexOf("  ",StringComparison.Ordinal);
                if(split!=64)throw new InvalidDataException("Invalid experiment SHA256 manifest");
                string name=line.Substring(split+2),hash=line.Substring(0,split);
                if(!System.Text.RegularExpressions.Regex.IsMatch(hash,"^[0-9a-fA-F]{64}$")||hashes.ContainsKey(name))
                    throw new InvalidDataException("Invalid experiment SHA256 manifest entry: "+name);
                hashes.Add(name,hash);
            }
            foreach(string name in RuntimeFiles(true))
            {
                string hash;if(!hashes.TryGetValue(name,out hash))throw new InvalidDataException("Missing experiment SHA256: "+name);
                RifeHevcCore.RequireSha(Path.Combine(dir,name),hash);
            }
        }
        internal static string DependencyReason(string root){return RuntimeDependencyReason(root,false);}
        internal static string RuntimeDependencyReason(string root,bool occ)
        {
            string dir=RuntimeDir(root,occ);
            string label=occ?"OccFGv3":"EchoFG";
            foreach(string file in RuntimeFiles(occ))
                if(!File.Exists(Path.Combine(dir,file)))return file.StartsWith("dropin\\",StringComparison.Ordinal)?label+" shader missing: "+Path.GetFileName(file):label+" dependency missing: "+file;
            if(occ&&!File.Exists(Path.Combine(dir,"SHA256.txt")))return "OccFGv3 manifest missing";
            return "";
        }
        internal static bool TryOptions(IDictionary<string,string> state,out string scene,out string scale,out string reason)
        {
            scene=Value(state,SceneKey);scale=Value(state,ScaleKey);reason="";
            if(scene.Length==0)scene="10";if(scale.Length==0)scale="2";
            double n;
            if(!double.TryParse(scene,NumberStyles.Float,CultureInfo.InvariantCulture,out n)||double.IsNaN(n)||double.IsInfinity(n)||n<0||n>100)
            {reason="EchoFG scene threshold must be 0..100";return false;}
            if(IsOcc(state))scale="2"; // OccFGv3 chooses its own synthesis scale.
            if(scale!="2"&&scale!="4"){reason="EchoFG analysis scale must be 2 or 4";return false;}
            foreach(string key in new[]{GrainAwareKey,BidirectionalKey}) {
                string v=Value(state,key);bool flag;
                if(v.Length!=0&&!bool.TryParse(v,out flag)){reason="EchoFG invalid motion option: "+key;return false;}
            }
            scene=n.ToString("0.################",CultureInfo.InvariantCulture);return true;
        }
        internal static string[] MotionArguments(IDictionary<string,string> state)
        {
            var args=new List<string>();bool enabled;
            if(bool.TryParse(Value(state,GrainAwareKey),out enabled)&&enabled)args.Add("--grain-aware");
            if(bool.TryParse(Value(state,BidirectionalKey),out enabled)&&enabled)args.Add("--bidirectional");
            return args.ToArray();
        }
        internal static bool TryDependencies(string root,out string reason)
        {reason=DependencyReason(root);return reason.Length==0;}
        internal static bool IsEchoProducer(string path)
        {string name=Path.GetFileName(path??"");return name.Equals("EchoProducer.exe",StringComparison.OrdinalIgnoreCase)||name.Equals("EchoDropIn.exe",StringComparison.OrdinalIgnoreCase);}
        internal static string ProducerLabel(IDictionary<string,string> state)
        {return MvuBackendCore.Enabled(state)?"MVUtensils":Enabled(state)?(IsOcc(state)?"OccFGv3":"EchoFG"): "OpenSVPFlow";}
        internal static string FilePrefix(IDictionary<string,string> state)
        {
            if(MvuBackendCore.Enabled(state)){
                string diagnostic=MvuBackendCore.Diagnostic(state);return "_MVUtensils"+(diagnostic=="off"?"":"_Diag_"+diagnostic);
            }
            return Enabled(state)?"_"+ProducerLabel(state):"_SVP";
        }
        static string Option(IList<string> args,string key,bool optional=false)
        {
            string found=null;
            string prefix=key+"=";
            foreach(string value in args)if(value.StartsWith(prefix,StringComparison.Ordinal))
            {
                if(found!=null)throw new InvalidOperationException("EchoFG duplicate producer argument: "+key);
                found=value.Substring(prefix.Length);
            }
            if(found==null&&!optional)throw new InvalidOperationException("EchoFG missing producer argument: "+key);
            return found??"";
        }
        static bool Missing(string s){return string.IsNullOrEmpty(s)||s=="unknown"||s=="unspecified";}
        // Renderer remains P8 BT.709. Convert pixels in the existing timed
        // FFmpeg decoder, before D3D11 synthesis, not by changing signal labels.
        internal static bool RequiresSdrNormalization(MediaProbeInfo info)
        {
            if(info==null||info.IsHdr||info.IsInterlaced)return false;
            foreach(string x in new[]{info.ColorSpace,info.ColorPrimaries,info.ColorTransfer})
                if(!Missing(x)&&x!="reserved"&&x!="bt709")return true;
            return false;
        }
        static string SdrColor(string value,string[] allowed)
        {
            if(Missing(value)||value=="reserved")return "bt709";
            Require(Array.IndexOf(allowed,value)>=0,"SDR color characteristic not supported by zscale: "+value);
            return value;
        }
        internal static string SdrNormalizationGraph(MediaProbeInfo info)
        {
            Require(RequiresSdrNormalization(info),"expected explicitly tagged non-BT.709 SDR");
            Require(info.PixelFormat=="yuv420p"||info.PixelFormat=="yuvj420p","SDR source requires the validated P8 consumer contract");
            Require(info.ColorRange=="pc"||info.ColorRange=="tv"||Missing(info.ColorRange),"unsupported color range");
            string matrix=SdrColor(info.ColorSpace,new[]{"bt709","fcc","bt470bg","smpte170m","smpte240m","bt2020nc","bt2020c"});
            string prim=SdrColor(info.ColorPrimaries,new[]{"bt709","bt470m","bt470bg","smpte170m","smpte240m","film","bt2020","smpte431","smpte432","ebu3213"});
            string trc=SdrColor(info.ColorTransfer,new[]{"bt709","bt470m","bt470bg","smpte170m","smpte240m","linear","iec61966-2-1","iec61966-2-4","bt2020-10","bt2020-12"});
            string range=info.ColorRange=="pc"||info.PixelFormat=="yuvj420p"?"full":"limited";
            return "zscale=matrixin="+matrix+":primariesin="+prim+":transferin="+trc+":rangein="+range+
                ":matrix=bt709:primaries=bt709:transfer=bt709:range=limited";
        }
        internal static List<string> BuildNormalizedSdrDecoder(string source,MediaProbeInfo info,string backend)
        {
            string graph=SdrNormalizationGraph(info);
            var args=new List<string>{"-hide_banner","-nostdin","-nostats","-xerror","-v","info","-copyts"};
            if(backend.Length>0)
            {
                Require(backend=="cuda"||backend=="d3d11va","unsupported verified hardware decoder");
                args.AddRange(new[]{"-hwaccel",backend,"-hwaccel_output_format",backend=="cuda"?"cuda":"d3d11"});
                // NV12 download is lossless; zscale takes planar input.
                graph="hwdownload,format=nv12,format=yuv420p,"+graph;
            }
            args.AddRange(new[]{"-i",source,"-map","0:v:0","-an","-sn","-dn","-vf",
                graph+",format=yuv420p,setfield=prog,showinfo=checksum=0",
                "-fps_mode:v","passthrough","-pix_fmt","yuv420p","-color_range","tv","-colorspace","bt709",
                "-color_primaries","bt709","-color_trc","bt709","-f","yuv4mpegpipe","pipe:1"});
            return args;
        }
        internal static MediaProbeInfo NormalizedSdrPlanningView(MediaProbeInfo info)
        {
            // Only the color-domain interpretation of future producer pixels is
            // changed here. Identity, original timing and all stream metadata stay.
            SdrNormalizationGraph(info);
            var view=info.InterpolationPlanningView();
            view.PixelFormat="yuv420p";view.ColorRange="tv";view.ColorSpace="bt709";
            view.ColorPrimaries="bt709";view.ColorTransfer="bt709";return view;
        }
        internal static bool TrySourceRate(MediaProbeInfo info,out InterpolationFrameRate rate,out string error)
        {
            if(!InterpolationFrameRateCore.TryNominalSourceRate(info,1000,out rate,out error))return false;
            if(rate.Numerator>1000000||rate.Denominator>1000000){error="EchoFG clock exceeds native rational contract";return false;}
            return true;
        }
        internal static bool TryTargetRate(MediaProbeInfo info,string requested,out InterpolationFrameRate rate,out string error)
        {
            if(VfrCandidateHostCore.Enabled)return VfrCandidateHostCore.TryTarget(info,requested,int.MaxValue,out rate,out error);
            rate=null;InterpolationFrameRate source=null;
            if(info!=null&&!TrySourceRate(info,out source,out error))return false;
            if(!InterpolationFrameRateCore.TryParse(requested,source==null?"":source.Rational,out rate,out error))return false;
            if(rate.Numerator>1000000||rate.Denominator>1000000){error="EchoFG clock exceeds native rational contract";return false;}
            return true;
        }
        static string[] Rate(string s,long componentLimit=1000000)
        {
            InterpolationFrameRate rate;string reason;
            if(!InterpolationFrameRateCore.TryParse(s,"",out rate,out reason))
                throw new InvalidOperationException("EchoFG invalid clock: "+s);
            if(rate.Numerator>componentLimit||rate.Denominator>componentLimit)
                throw new InvalidOperationException("EchoFG clock exceeds native rational contract");
            return new[]{rate.Numerator.ToString(CultureInfo.InvariantCulture),rate.Denominator.ToString(CultureInfo.InvariantCulture)};
        }
        static void Require(bool ok,string message){if(!ok)throw new InvalidOperationException("EchoFG: "+message);}
        // Y4M does not carry SDR matrix, primaries and transfer reliably.
        // Restore the verified P8 BT.709 source domain before any consumer filters.
        // Do not force the output range: existing grade/resize graphs may normalize it.
        internal static string StampDirectSdrConsumerSignal(string command,string range)
        {
            var args=HardwareDecodeCore.SplitArguments(command);
            var signal=new MediaProbeInfo{ColorRange=range=="PC"?"pc":"tv",ColorSpace="bt709",ColorPrimaries="bt709",ColorTransfer="bt709"};
            string stamp=G04cLutCore.SignalFor(signal);
            int complex=args.IndexOf("-filter_complex"),simple=args.IndexOf("-vf");
            if(simple<0)simple=args.IndexOf("-filter:v");
            if(complex>=0)
            {
                string graph=args[complex+1];
                const string source="[0:v:0]";
                if(graph.Contains(source))
                    args[complex+1]=graph.Replace(source+stamp+",",source).Replace(source,source+stamp+",");
            }
            else if(simple>=0)
            {
                if(!args[simple+1].StartsWith(stamp+",",StringComparison.Ordinal))args[simple+1]=stamp+","+args[simple+1];
            }
            else args.InsertRange(args.Count-1,new[]{"-vf",stamp});
            // Ordinary output otherwise loses CICP at the Y4M boundary. If a
            // downstream graph already sets explicit output CICP, leave it intact.
            int input=args.LastIndexOf("-i");
            if(args.FindIndex(input+1,x=>x=="-colorspace"||x=="-color_primaries"||x=="-color_trc")<0)
            {
                var tags=G04cLutCore.OutputColorArgs(signal);
                args.InsertRange(args.Count-1,new[]{tags[2],tags[3],tags[4],tags[5],tags[6],tags[7]});
            }
            return SharedFrucCore.JoinArguments(args);
        }
        internal static void AttachStage(BridgeExecutionStage stage,string root,string source,MediaProbeInfo info,bool hardware)
        {AttachStageWithOptions(stage,root,source,info,hardware,"10","2",new string[0],false);}
        internal static void AttachStageWithOptions(BridgeExecutionStage stage,string root,string source,MediaProbeInfo info,bool hardware,string scene,string scale,string[] motion,bool occ)
        {
            var old=HardwareDecodeCore.SplitArguments(stage.PipeProducerArguments);
            Require(Path.GetFileName(stage.PipeProducerPath).Equals("vspipe.exe",StringComparison.OrdinalIgnoreCase)&&old.Contains("y4m"),"expected SVP Y4M plan");
            Require(string.Equals(Path.GetFullPath(Option(old,"input")),Path.GetFullPath(source),StringComparison.OrdinalIgnoreCase),"workfile input requires a separate verified contract");
            Require(info!=null&&!info.IsInterlaced,"progressive source required");
            bool exact=VfrCandidateHostCore.Enabled;
            string[] sr;
            if(exact)sr=VfrCandidateHostCore.SourceNominal(info,false).Split('/');
            else
            {
                InterpolationFrameRate sourceRate;string rateError;
                Require(TrySourceRate(info,out sourceRate,out rateError),rateError);
                sr=Rate(sourceRate.Rational);
            }
            var tr=Rate(Option(old,"target_num")+"/"+Option(old,"target_den"),exact?int.MaxValue:1000000);
            string sig=info.ColorTransfer=="smpte2084"?"PQ":info.ColorTransfer=="arib-std-b67"?"HLG":"SDR";
            string pix=info.PixelFormat??"",depth=pix=="yuv420p"||pix=="yuvj420p"?"P8":pix=="yuv420p10le"?"P10":pix=="yuv420p12le"?"P12":"";
            string range=info.ColorRange=="pc"||pix.StartsWith("yuvj",StringComparison.Ordinal)?"PC":"TV";
            string backend=Option(old,"hwdevice",true);
            bool upstream=Option(old,"hdr_sdr_pipe",true)=="1";
            bool hdr=Option(old,"hdr10",true)=="1";
            var consumer=HardwareDecodeCore.SplitArguments(stage.DirectArguments);
            Require(consumer.Contains("yuv4mpegpipe")&&consumer.Contains("pipe:0"),"expected Y4M consumer");
            string dir=RuntimeDir(root,occ);
            string core=Path.Combine(dir,"EchoDropIn.exe"),producer=Path.Combine(dir,"EchoProducer.exe");
            Require(File.Exists(core),"missing "+core);
            if(upstream)
            {
                Require(info.IsHdr&&!hdr,"upstream must supply converted SDR");
                Require(!hardware&&backend.Length==0,"combined upstream hardware decode needs separate qualification");
                var previous=stage.BeforeRunPreparation;
                Require(previous!=null,"missing existing HDR-to-SDR pipe preparation");
                if(exact)
                {
                    Require(File.Exists(producer),"missing "+producer);
                    var args=new List<string>{stage.ToolPath,source,sr[0],sr[1],tr[0],tr[1],"SDR","TV","P8","vfr",scene,scale,"cpu"};
                    args.AddRange(motion);
                    stage.PipeProducerPath=producer;
                    stage.PipeProducerArguments=SharedFrucCore.JoinArguments(args);
                    stage.BeforeRunPreparation=delegate {
                        string notice=previous();
                        var selected=new List<string>(args);
                        selected.Add("--decoder-args");
                        selected.AddRange(HardwareDecodeCore.SplitArguments(BuildTimedSdrPipe(stage.PipeInputArguments)));
                        stage.PipeProducerArguments=SharedFrucCore.JoinArguments(selected);
                        stage.PipeInputArguments=null; // The timed producer supervises the same single decoder itself.
                        return notice+"\n[EchoFG] HDR-to-SDR -> exact timed Y4M P8 BT.709 TV; original display PTS; no second decode or tone mapping";
                    };
                }
                else
                {
                    stage.BeforeRunPreparation=delegate {
                        string notice=previous();
                        stage.PipeInputArguments=BuildSdrPipe(stage.PipeInputArguments,sr);
                        return notice+"\n[EchoFG] HDR-to-SDR upstream Y4M P8 BT.709 TV; no second decode or tone mapping";
                    };
                    stage.PipeProducerPath=core;
                    var args=new List<string>{tr[0],tr[1],"SDR","TV",scene,scale};args.AddRange(motion);
                    stage.PipeProducerArguments=SharedFrucCore.JoinArguments(args);
                }
            }
            else
            {
                Require(File.Exists(producer),"missing "+producer);
                Require(depth.Length>0,"unsupported source pixel format: "+pix);
                Require(info.ColorRange=="pc"||info.ColorRange=="tv"||Missing(info.ColorRange),"unsupported color range");
                bool normalize=sig=="SDR"&&RequiresSdrNormalization(info);
                if(sig=="SDR"){
                    Require(!hdr&&depth=="P8","SDR source requires the validated P8 consumer contract");
                    if(!normalize)Require((info.ColorSpace=="bt709"||Missing(info.ColorSpace)||info.ColorSpace=="reserved")&&
                        (info.ColorPrimaries=="bt709"||Missing(info.ColorPrimaries)||info.ColorPrimaries=="reserved")&&
                        (info.ColorTransfer=="bt709"||Missing(info.ColorTransfer)||info.ColorTransfer=="reserved"),"invalid SDR signal");
                }else{
                    Require(hdr&&depth!="P8"&&info.ColorSpace=="bt2020nc"&&info.ColorPrimaries=="bt2020","HDR producer signal differs from consumer plan");
                }
                Require(Path.GetFileName(stage.ToolPath).Equals("ffmpeg.exe",StringComparison.OrdinalIgnoreCase),"expected FFmpeg consumer tool");
                var args=new List<string>{stage.ToolPath,source,sr[0],sr[1],tr[0],tr[1],sig,range,depth,exact?"vfr":"indexed",scene,scale};
                if(normalize)
                {
                    Require(exact,"non-BT.709 SDR requires the exact timed decoder");
                    Require(hardware?(backend=="cuda"||backend=="d3d11va"):backend.Length==0,"verified decode backend required");
                    // The prepared decoder replaces the relay's own CPU decoder.
                    // Explicit HW download above keeps the selected decoder and
                    // fails if a hardware surface is not actually available.
                    range="TV";args[7]="TV";args.Add("cpu");args.AddRange(motion);
                    args.Add("--decoder-args");args.AddRange(BuildNormalizedSdrDecoder(source,info,backend));
                    stage.PipeProducerPath=producer;
                    stage.PipeProducerArguments=SharedFrucCore.JoinArguments(args);
                    stage.DirectArguments=StampDirectSdrConsumerSignal(stage.DirectArguments,range);
                    var previous=stage.PreparedObserver;
                    stage.PreparedObserver=delegate {
                        if(previous!=null)previous();
                        stage.DirectArguments=StampDirectSdrConsumerSignal(stage.DirectArguments,"TV");
                    };
                    var prepare=stage.BeforeRunPreparation;
                    stage.BeforeRunPreparation=delegate {
                        string notice=prepare==null?"":prepare();
                        return notice+"\n[SDR normalization] "+SdrNormalizationGraph(info)+
                            "; actual pixel conversion before interpolation; timed prepared FFmpeg decoder="+(backend.Length>0?backend:"cpu");
                    };
                }
                else if(hardware)
                {
                    Require(backend=="cuda"||backend=="d3d11va","hardware decode requested but no verified backend; no software fallback");
                    Require(depth=="P8"||depth=="P10","hardware decode surface not qualified for "+depth);
                    args.Add(backend);args.Add(depth=="P8"?"nv12":"p010le");
                }
                else
                {
                    Require(backend.Length==0,"unexpected hardware backend in software plan");
                    args.Add("cpu");
                }
                if(!normalize)
                {
                    args.AddRange(motion);
                    stage.PipeProducerPath=producer;
                    stage.PipeProducerArguments=SharedFrucCore.JoinArguments(args);
                    if(sig=="SDR")stage.DirectArguments=StampDirectSdrConsumerSignal(stage.DirectArguments,range);
                }
            }
            string label=occ?"OccFGv3":"EchoFG";
            stage.StageText=(stage.StageText??"").Replace("OpenSVPFlow",label)+" / "+label+" Y4M";
        }

        // Reuse the prepared R08b Vulkan/CPU tone mapping graph. Normalize the
        // producer-local frame index, and select P8 at the existing output boundary.
        // The AV1 remux clock still restores the original audio/video offset.
        internal static string BuildSdrPipe(string command,string[] sourceRate)
        {
            var p=HardwareDecodeCore.SplitArguments(command);
            int vf=p.IndexOf("-vf"),pix=p.IndexOf("-pix_fmt"),fmt=p.IndexOf("-f"),mode=p.IndexOf("-fps_mode:v");
            Require(vf>=0&&vf+1<p.Count&&pix>=0&&pix+1<p.Count&&p[pix+1]=="yuv420p10le"&&fmt>=0&&fmt+1<p.Count&&p[fmt+1]=="yuv4mpegpipe"&&
                mode>=0&&mode+1<p.Count&&p[mode+1]=="passthrough"&&p[p.Count-1]=="pipe:1","unexpected existing SDR pipe command");
            Require(p[vf+1].Contains("color_primaries=bt709")&&p[vf+1].Contains("color_trc=bt709")&&p[vf+1].Contains("colorspace=bt709"),"upstream does not establish BT.709");
            p[vf+1]+=",format=yuv420p,settb=expr="+sourceRate[1]+"/"+sourceRate[0]+",setpts=N,setfield=prog";
            p[pix+1]="yuv420p";p[mode+1]="cfr";
            p.InsertRange(mode,new[]{"-r",sourceRate[0]+"/"+sourceRate[1]});
            p.InsertRange(0,new[]{"-nostdin","-xerror"});
            return SharedFrucCore.JoinArguments(p);
        }

        internal static string BuildTimedSdrPipe(string command)
        {
            var p=HardwareDecodeCore.SplitArguments(command);
            int vf=p.IndexOf("-vf"),pix=p.IndexOf("-pix_fmt"),fmt=p.IndexOf("-f"),mode=p.IndexOf("-fps_mode:v");
            Require(vf>=0&&vf+1<p.Count&&pix>=0&&pix+1<p.Count&&p[pix+1]=="yuv420p10le"&&fmt>=0&&fmt+1<p.Count&&p[fmt+1]=="yuv4mpegpipe"&&
                mode>=0&&mode+1<p.Count&&p[mode+1]=="passthrough"&&p[p.Count-1]=="pipe:1"&&p.Contains("-copyts"),"unexpected timed SDR pipe command");
            string graph=p[vf+1];
            Require(graph.Contains("color_primaries=bt709")&&graph.Contains("color_trc=bt709")&&graph.Contains("colorspace=bt709"),"upstream does not establish BT.709");
            Require(!graph.Contains("setpts=")&&!graph.Contains("settb=")&&!graph.Contains("fps=")&&!graph.Contains("showinfo")&&!p.Contains("-r"),"upstream rewrites the exact source clock");
            p[vf+1]+=",format=yuv420p,setfield=prog,showinfo=checksum=0";
            p[pix+1]="yuv420p";
            foreach(string key in new[]{"-progress","-stats_period"})
            {
                int at=p.IndexOf(key);
                if(at>=0){Require(at+1<p.Count,"missing pipe option value");p.RemoveRange(at,2);}
            }
            p.RemoveAll(x=>x=="-stats"||x=="-start_at_zero"||x=="-y"||x=="-nostats"||x=="-nostdin"||x=="-xerror");
            Require(!p.Contains("-v")&&!p.Contains("-loglevel")&&!p.Contains("-ss")&&!p.Contains("-t"),"unexpected timed pipe clock/log option");
            p.InsertRange(0,new[]{"-nostdin","-nostats","-xerror","-v","info"});
            return SharedFrucCore.JoinArguments(p);
        }

        internal static void AttachPrepared(BridgeExecutionRequest request,string root,string source,MediaProbeInfo info,IDictionary<string,string> state)
        {
            if(!Enabled(state)||info.IsInterlaced)return;
            string scene,scale,reason;
            Require(TryOptions(state,out scene,out scale,out reason),reason);
            var motion=MotionArguments(state);
            bool occ=IsOcc(state);string label=ProducerLabel(state);
            reason=RuntimeDependencyReason(root,occ);Require(reason.Length==0,reason);
            if(occ)VerifyOccRuntime(root);
            else if(VfrCandidateHostCore.Enabled)VfrCandidateHostCore.RequireEchoRuntime(Path.Combine(root,"_EchoFG"));
            string hwd;bool hardware=state.TryGetValue("FG_GPU_DECODE",out hwd)&&hwd=="1";
            int count=0;bool exact=VfrCandidateHostCore.Enabled;
            var evidence=new List<BridgeExecutionStage>();
            if(request.DirectStages!=null)foreach(var stage in request.DirectStages)
                if(!string.IsNullOrEmpty(stage.PipeProducerPath)&&Path.GetFileName(stage.PipeProducerPath).Equals("vspipe.exe",StringComparison.OrdinalIgnoreCase))
                {
                    AttachStageWithOptions(stage,root,source,info,hardware,scene,scale,motion,occ);count++;
                    if(exact){stage.PipeClockEvidence=new List<string>();evidence.Add(stage);}
                }
            Require(count>0,"no compatible EchoFG Y4M producer in the selected production graph");
            if(exact)
            {
                InterpolationFrameRate target;string rateError;
                Require(TryTargetRate(info,Value(state,"FG_INTERPOLATION_TARGET_FPS"),out target,out rateError),rateError);
                string probe=info.Identity==null?"":info.Identity.Probe;
                Require(File.Exists(probe),"exact output verification requires FFprobe");
                Func<double> actualOrigin=delegate {
                    double? origin=null;
                    foreach(var producer in evidence)
                    {
                        double value=VfrCandidateHostCore.EchoDisplayedOrigin(producer.PipeClockEvidence,target.Rational);
                        if(producer.PipeDisplayedOrigin.HasValue&&Math.Abs(producer.PipeDisplayedOrigin.Value-value)>0.000001)
                            throw new InvalidDataException("EchoFG first displayed PTS changed between preparation and producer.");
                        if(origin.HasValue&&Math.Abs(origin.Value-value)>0.000001)throw new InvalidDataException("EchoFG producers disagree on displayed origin.");
                        origin=value;
                    }
                    return origin.Value;
                };
                foreach(var stage in request.DirectStages)if(stage.SharedEncodedRemuxTimeline)stage.ExactRemuxDisplayedOrigin=actualOrigin;
                var prior=request.PostRunClockValidation;
                request.PostRunClockValidation=delegate(Func<bool> cancelled){
                    actualOrigin();
                    long frames=0;
                    foreach(var producer in evidence)
                    {
                        long n=VfrCandidateHostCore.ValidateEchoClock(producer.PipeClockEvidence,target.Rational);
                        if(frames!=0&&frames!=n)throw new InvalidDataException("EchoFG producer counts differ.");
                        frames=n;
                    }
                    string notice=prior==null?"":prior(cancelled)+"\n";
                    return notice+VfrCandidateHostCore.VerifyOutputGrid(probe,request.PreviewFinalStagingPath??request.OutputFiles[0],frames,target,cancelled,label);
                };
            }
            request.ExecutionNotice=(request.ExecutionNotice??"")+"\n["+label+"] mode="+label+"; D3D11; shared Y4M consumer; scene="+scene+" analysis_scale="+(occ?"auto":scale)+"; grain_aware="+(Array.IndexOf(motion,"--grain-aware")>=0?"1":"0")+" bidirectional="+(Array.IndexOf(motion,"--bidirectional")>=0?"1":"0")+"; producers="+count;
            NativeProcessPolicy.ValidateRequest(request);
        }
    }

    // Shared .NET process preparation; VapourSynth remains the interpolation engine.

    // MVUtensils is a separate CPU motion engine. Only the existing Y4M
    // consumer transport is reused; its settings and plugin never use SVP.
    internal static class MvuBackendCore
    {
        internal const string Engine="MVUTENSILS", StateKey="FG_MVU_OPTIONS", ConfigKey="MVU_OPTIONS";
        internal const string Default="{}";
        internal sealed class Field
        {
            internal string Key, Group, Zh, En, Value, Choices;
            internal decimal Min, Max, Step;
            internal Field(string key,string group,string zh,string en,string value,string choices)
            {Key=key;Group=group;Zh=zh;En=en;Value=value;Choices=choices;}
            internal Field(string key,string group,string zh,string en,string value,decimal min,decimal max,decimal step)
            {Key=key;Group=group;Zh=zh;En=en;Value=value;Min=min;Max=max;Step=step;}
        }
        internal static readonly Field[] Fields={
            new Field("interpolate","fps","启用插帧","Interpolate","true","true false"),
            new Field("method","fps","合成算法","Synthesis method","flowfps","flowfps flowinter"),
            new Field("extra_mask","fps","额外遮挡保护","Extra occlusion mask","true","true false"),
            new Field("scene_blend","fps","切镜混合","Blend on scene cut","false","true false"),
            new Field("scene_sad","fps","场景 SAD 阈值","Scene SAD threshold","400",0,1000000,1),
            new Field("scene_percent","fps","场景变化比例 (%)","Scene change (%)","51",0,100,.1m),
            new Field("mask_scale","fps","遮挡遮罩尺度","Mask scale","100",.01m,1000000,.1m),
            new Field("block","motion","块大小","Block size","8","4 8 16 32 64"),
            new Field("overlap","motion","块重叠","Overlap","4",0,32,2),
            new Field("pel","motion","亚像素精度","Subpixel precision","2","1 2 4"),
            new Field("search","motion","搜索算法","Search method","2","0 1 2 3 4 5"),
            new Field("searchparam","motion","搜索范围","Search parameter","2",1,64,1),
            new Field("mvlambda","motion","运动矢量平滑","Motion regularization","1000",0,1000000,1),
            new Field("chroma","motion","分析色度","Analyze chroma","true","true false"),
            new Field("satd","motion","SATD 匹配代价","SATD cost","false","true false"),
            new Field("analysis8","motion","高位深素材使用 8-bit 分析","8-bit analysis for high-depth input","false","true false"),
            new Field("refine","motion","矢量精炼","Refine vectors","false","true false"),
            new Field("refine_sad","motion","精炼 SAD 阈值","Refinement SAD","200",0,1000000,1),
            new Field("denoise_radius","denoise","参考帧半径 (0=关闭)","Temporal radius (0=off)","0",0,25,1),
            new Field("denoise_luma","denoise","近帧亮度强度","Near luma strength","400",0,1000000,1),
            new Field("denoise_chroma","denoise","近帧色度强度","Near chroma strength","400",0,1000000,1),
            new Field("denoise_far_luma","denoise","远帧亮度强度","Far luma strength","400",0,1000000,1),
            new Field("denoise_far_chroma","denoise","远帧色度强度","Far chroma strength","400",0,1000000,1),
            new Field("denoise_limit","denoise","变化上限 (0=不限)","Change limit (0=unlimited)","0",0,255,.1m),
            new Field("stabilize","stab","防抖模式","Stabilization","off","off estimate vectors"),
            new Field("stab_cutoff","stab","截止频率","Cutoff","1",.01m,100,.1m),
            new Field("stab_damping","stab","阻尼","Damping","0.9",.01m,10,.1m),
            new Field("stab_zoom","stab","自动缩放补边","Automatic border zoom","true","true false"),
            new Field("stab_zoommax","stab","最大缩放","Maximum zoom","1.05",1,2,.01m),
            new Field("stab_rotation","stab","最大旋转角度","Maximum rotation","1",0,180,.1m),
            new Field("stab_dx","stab","水平位移上限","Horizontal displacement limit","60",0,10000,.1m),
            new Field("stab_dy","stab","垂直位移上限","Vertical displacement limit","30",0,10000,.1m),
            new Field("blur","blur","运动模糊 (0=关闭)","Motion blur (0=off)","0",0,200,.1m),
            new Field("blur_precision","blur","模糊精度","Blur precision","1",1,64,1),
            new Field("diagnostic","diagnostic","诊断输出（替换视频）","Diagnostic output (replaces video)","off","off motion sad occlusion compensate flow scene global"),
            new Field("diagnostic_time","diagnostic","运动补偿相位 (%)","Compensation phase (%)","100",0,100,.1m),
            new Field("diagnostic_offset","diagnostic","全局运动偏移 (帧)","Global motion offset (frames)","1",-10,10,.1m)
        };
        static string Get(IDictionary<string,string> state,string key)
        {return NvencInterpolationCore.Get(state,key);}
        internal static bool Enabled(IDictionary<string,string> state)
        {return Get(state,"FG_SVP_INTERPOLATE")=="1"&&(Get(state,"FG_INTERPOLATION_ENGINE")==Engine||Get(state,EchoBackendCore.StateKey)==Engine);}
        internal static IDictionary<string,string> NormalizeState(IDictionary<string,string> state)
        {
            if(!Enabled(state)||Get(state,"FG_INTERPOLATION_ENGINE")!=Engine)return state;
            var copy=new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);
            copy["FG_INTERPOLATION_ENGINE"]="SVP";copy[EchoBackendCore.StateKey]=Engine;copy["FG_SVP_HDR_BACKEND"]="GPU16";
            return copy;
        }
        internal static Dictionary<string,string> Read(string json)
        {
            if(string.IsNullOrEmpty(json))json=Default;
            if(json.Length>8192||json.IndexOfAny(new[]{'\r','\n','\0'})>=0)throw new InvalidDataException("MVUtensils options invalid");
            var parsed=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string,string>>(json);
            if(parsed==null)throw new InvalidDataException("MVUtensils options must be an object");
            var result=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(var field in Fields) {
                string value; if(!parsed.TryGetValue(field.Key,out value))value=field.Value;
                if(field.Choices!=null) {
                    if(Array.IndexOf(field.Choices.Split(' '),value)<0)throw new InvalidDataException("MVUtensils invalid option: "+field.Key);
                } else {
                    decimal number;
                    if(!decimal.TryParse(value,NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out number)||number<field.Min||number>field.Max||(field.Step>=1&&decimal.Truncate(number)!=number))
                        throw new InvalidDataException("MVUtensils invalid number: "+field.Key);
                    value=number.ToString("0.########",CultureInfo.InvariantCulture);
                }
                result.Add(field.Key,value);
            }
            foreach(var pair in parsed)if(!result.ContainsKey(pair.Key))throw new InvalidDataException("MVUtensils unknown option: "+pair.Key);
            int block=int.Parse(result["block"],CultureInfo.InvariantCulture),overlap=int.Parse(result["overlap"],CultureInfo.InvariantCulture);
            if(overlap>block/2||overlap%2!=0)throw new InvalidDataException("MVUtensils overlap must be even and <= block/2");
            return result;
        }
        internal static string Serialize(IDictionary<string,string> values)
        {return new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(values);}
        internal static bool Interpolates(string options){return Interpolates(Read(options));}
        static bool Interpolates(IDictionary<string,string> options){return options["interpolate"]=="true"&&options["diagnostic"]=="off";}
        internal static string Diagnostic(IDictionary<string,string> state){return Read(Get(state,StateKey))["diagnostic"];}
        internal static bool TryTargetRate(MediaProbeInfo info,string requested,string options,out InterpolationFrameRate target,out string error)
        {
            target=null;error="";
            try {
                var values=Read(options);bool interp=Interpolates(values);InterpolationFrameRate source;
                if(!InterpolationFrameRateCore.TryNominalSourceRate(info,1000,out source,out error))return false;
                if(!interp){target=source;return true;}
                if(!InterpolationFrameRateCore.TryParse(requested,source.Rational,out target,out error))return false;
                if(values["method"]=="flowinter"){
                    long n=checked(target.Numerator*source.Denominator),d=checked(target.Denominator*source.Numerator);
                    if(n<d||n%d!=0||n/d>8){error="MVUtensils FlowInter requires an integer 1x-8x target / FlowInter 仅支持 1~8 倍整数帧率";return false;}
                }
                return true;
            }catch(Exception ex){error=ex.Message;return false;}
        }
        internal static string Plugin(string root){return Path.Combine(root,"_MVUtensils","Plugins","mvutensils.dll");}
        internal static string Script(string root){return Path.Combine(root,"_MVUtensils","FilmGrain_MVUtensils.vpy");}
        internal static string DependencyReason(string root)
        {
            foreach(string path in new[]{Path.Combine(root,"_OpenSVPFlow",".venv","Scripts","vspipe.exe"),Script(root),Path.Combine(root,"_MVUtensils","FGS_MVUtensils.py"),Plugin(root)})
                if(!File.Exists(path))return "MVUtensils dependency missing: "+path;
            return "";
        }
        internal static bool TryFreeze(MediaProbeInfo info,IDictionary<string,string> state,out IDictionary<string,string> result,out string error)
        {
            result=state;error="";
            if(!Enabled(state)||info==null||info.IsInterlaced)return true;
            try {
                var values=Read(Get(state,StateKey));
                if(info.IsHdr&&values["diagnostic"]!="off"){error="MVUtensils diagnostic video requires SDR input / 诊断视频仅支持 SDR 素材";return false;}
                InterpolationFrameRate source,target;
                if(!InterpolationFrameRateCore.TryNominalSourceRate(info,1000,out source,out error)||
                   !TryTargetRate(info,Get(state,"FG_INTERPOLATION_TARGET_FPS"),Serialize(values),out target,out error))return false;
                var copy=new Dictionary<string,string>(NormalizeState(state),StringComparer.OrdinalIgnoreCase);
                copy[StateKey]=Serialize(values);copy["FG_INTERPOLATION_TARGET_FPS"]=target.Rational;
                copy["FG_MVU_SOURCE_RATE"]=source.Rational;
                var depth=System.Text.RegularExpressions.Regex.Match(info.PixelFormat??"","p(9|10|12|14|16)(le|be)?$");
                copy["FG_MVU_DEPTH"]=info.IsHdr||depth.Success||info.PixelFormat=="p010le"||info.PixelFormat=="p016le"?"10":"8";
                copy["FG_MVU_RANGE"]=G04cLutCore.RangeCode(info);
                copy["FG_MVU_PRIMARIES"]=info.ColorPrimaries;
                copy["FG_MVU_TRANSFER"]=info.ColorTransfer;
                copy["FG_MVU_MATRIX"]=info.ColorSpace;
                result=copy;return true;
            }catch(Exception ex){error=ex.Message;return false;}
        }
        // Called before the consumer starts. The source script validates decoded
        // PTS and checks the original rate using BestSource's exact integer clock.
        internal static void AttachProducer(BridgeExecutionStage stage,string vspipe,string input,IDictionary<string,string> state,string fps)
        {
            string root=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(vspipe),"..","..",".."));
            string rate=Get(state,"FG_MVU_SOURCE_RATE");
            if(rate.Length==0)throw new InvalidOperationException("MVUtensils source clock not frozen");
            var src=rate.Split('/');var dst=fps.Split('/');
            var args=new List<string>{"--progress","-c","y4m","--arg","input="+input,"--arg","plugin_path="+Plugin(root),
                "--arg","source_num="+src[0],"--arg","source_den="+src[1],"--arg","source_progressive=1",
                "--arg","target_num="+dst[0],"--arg","target_den="+(dst.Length==2?dst[1]:"1"),
                "--arg","transport_depth="+Get(state,"FG_MVU_DEPTH"),"--arg","verify_clock=1"};
            if(SharedSvpCore.IsTransientPreview(input,state))args.AddRange(new[]{"--arg","transient_source=1"});
            string hw=HardwareDecodeCore.ProducerBackend(input,state);
            if(hw.Length>0)args.AddRange(new[]{"--arg","hwdevice="+hw});
            foreach(var pair in Read(Get(state,StateKey)))args.AddRange(new[]{"--arg","mvu_"+pair.Key+"="+pair.Value});
            args.Add(Script(root));args.Add("-");
            stage.PipeProducerPath=vspipe;stage.PipeProducerArguments=SharedFrucCore.JoinArguments(args);
        }
        internal static string InputSignal(MediaProbeInfo info,IDictionary<string,string> state,bool hdrToSdr)
        {
            if(!Enabled(state))return "";
            string diagnostic=Diagnostic(state);
            if(diagnostic=="motion"||diagnostic=="sad"||diagnostic=="occlusion")return "setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709,";
            if(hdrToSdr)return "setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709,";
            if(info.IsHdr)return SharedSvpCore.Hdr12InputSignal(state);
            return "setparams=range="+(G04cLutCore.RangeCode(info)=="pc"?"full":"limited")+
                ":color_primaries="+SignalToken(info.ColorPrimaries)+":color_trc="+SignalToken(info.ColorTransfer)+":colorspace="+SignalToken(info.ColorSpace)+",";
        }
        static string SignalToken(string value)
        {
            if(string.IsNullOrEmpty(value)||value=="unknown"||value=="reserved"||value=="unspecified")return "bt709";
            if(!System.Text.RegularExpressions.Regex.IsMatch(value,"^[-a-zA-Z0-9_]+$"))throw new InvalidDataException("MVUtensils invalid color signal");
            return value;
        }
        internal static bool IsProducer(BridgeExecutionStage stage)
        {return stage!=null&&!string.IsNullOrEmpty(stage.PipeProducerArguments)&&stage.PipeProducerArguments.IndexOf("FilmGrain_MVUtensils.vpy",StringComparison.OrdinalIgnoreCase)>=0;}
    }

    internal static class SharedSvpCore
    {
        internal static bool Selected(IDictionary<string,string> state)
        {
            string engine=Get(state,"FG_INTERPOLATION_ENGINE");
            return Get(state,"FG_SVP_INTERPOLATE")=="1"&&(engine==""||String.Equals(engine,"SVP",StringComparison.OrdinalIgnoreCase))&&
                !EchoBackendCore.Enabled(state)&&!MvuBackendCore.Enabled(state)&&!NvencInterpolationCore.Enabled(state);
        }
        internal static bool IsProducer(BridgeExecutionStage stage)
        {
            return stage!=null&&!String.IsNullOrEmpty(stage.PipeProducerPath)&&
                Path.GetFileName(stage.PipeProducerPath).Equals("vspipe.exe",StringComparison.OrdinalIgnoreCase)&&
                (stage.PipeProducerArguments??"").IndexOf("FilmGrain_OpenSVPFlow.vpy",StringComparison.OrdinalIgnoreCase)>=0;
        }
        // Only the 10-bit HDR producer has a selectable CPU10/GPU16 renderer.
        // Distinguish both output files without changing legacy SDR names.
        internal static string BackendFileSuffix(IDictionary<string,string> state)
        {
            if (MvuBackendCore.Enabled(state)||EchoBackendCore.Enabled(state)||Get(state, "FG_SVP_HDR10") != "1") return "";
            return string.Equals(Get(state, "FG_SVP_HDR_BACKEND"), "CPU10", StringComparison.OrdinalIgnoreCase) ? "C" : "G";
        }

        internal static void BindDisplayedRemux(BridgeExecutionRequest request,string probe,string input)
        {
            if(request.DirectStages==null)return;
            BridgeExecutionStage producer=null;
            foreach(var stage in request.DirectStages)
                if(IsProducer(stage)&&HardwareDecodeCore.SplitArguments(stage.PipeProducerArguments).Contains("input="+input))
                {producer=stage;break;}
            if(producer==null)return;
            foreach(var stage in request.DirectStages)
                if(stage.SharedEncodedRemuxTimeline)
                    stage.ExactRemuxDisplayedOrigin=delegate {
                        return VfrCandidateHostCore.ProbePipeTimeline(producer,probe,input).VideoOrigin;
                    };
        }

        internal static bool TryValidateOptions(string speed, string tuning, string block, string analyse, out string reason)
        {
            reason = "";
            if (Array.IndexOf(new string[] { "FGS", "medium", "fast", "faster", "fastest" }, speed) < 0)
            { reason = "OpenSVPFlow input error: invalid Speed: " + speed; return false; }
            if (Array.IndexOf(new string[] { "FGS", "weak", "film", "smooth", "animation" }, tuning) < 0)
            { reason = "OpenSVPFlow input error: invalid Tuning: " + tuning; return false; }
            if (Array.IndexOf(new string[] { "auto", "8", "16", "32" }, block) < 0)
            { reason = "OpenSVPFlow input error: invalid Block Size: " + block; return false; }
            if (analyse != "BASE" && analyse != "ENCODEGUI")
            { reason = "OpenSVPFlow input error: invalid Analyse Profile: " + analyse; return false; }
            if (analyse == "BASE" && (speed != "FGS" || tuning != "FGS" || block != "auto"))
            { reason = "OpenSVPFlow unsupported combination: BASE requires Speed=FGS, Tuning=FGS, Block Size=auto."; return false; }
            return true;
        }

        internal static string[] ExtraArguments(IDictionary<string,string> state, bool cpu10=false)
        {
            string dedup = ExtraNumber(state,"FG_SVP_DEDUP","0",10);
            string still = ExtraSwitch(state,"FG_SVP_STILL");
            string peel = ExtraSwitch(state,"FG_SVP_PEEL");
            string limit = ExtraNumber(state,"FG_SVP_STILL_LIMIT","4.5",100);
            string edge = ExtraNumber(state,"FG_SVP_STILL_EDGE","5",100);
            string tolerance = ExtraNumber(state,"FG_SVP_STILL_TOLERANCE","30",100);
            string peelLimit = ExtraNumber(state,"FG_SVP_PEEL_LIMIT","6",100);
            string exact = ExtraSwitch(state,"FG_SVP_EXACT","true");
            string lean = ExtraSwitch(state,"FG_SVP_LEAN");
            // Existing presets/queue snapshots may predate the CPU10 UI mutex.
            // Enforce the same effective settings at the shared producer boundary.
            if(cpu10){exact="1";lean="0";}
            if(exact=="1" && lean=="1")
                throw new ArgumentException("OpenSVPFlow: lean=true requires exact=false / 精简 Super 必须启用实验性高速分析");
            string[] experimental = exact=="0" ? new string[]{"--arg","exact=0","--arg","lean="+lean} : new string[0];
            if(dedup=="0" && still=="0" && peel=="0") return experimental;
            var result = new List<string>(experimental);
            result.AddRange(new string[]{"--arg","dedup="+dedup,"--arg","still="+still,
                "--arg","still_limit="+limit,"--arg","still_edge="+edge,
                "--arg","still_tolerance="+tolerance,"--arg","peel="+peel,"--arg","peel_limit="+peelLimit});
            return result.ToArray();
        }

        private static string ExtraNumber(IDictionary<string,string> state,string key,string fallback,double maximum)
        {
            string text=Option(state,key,fallback);double value;
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out value) ||
                double.IsNaN(value)||double.IsInfinity(value)||value<0||value>maximum)
                throw new ArgumentException("OpenSVPFlow input error: "+key+" must be finite and within 0.."+maximum.ToString(CultureInfo.InvariantCulture));
            return value.ToString("0.#########",CultureInfo.InvariantCulture);
        }

        private static string ExtraSwitch(IDictionary<string,string> state,string key,string fallback="false")
        {
            string value=Option(state,key,fallback);
            if(value=="1" || string.Equals(value,"true",StringComparison.OrdinalIgnoreCase))return "1";
            if(value=="0" || string.Equals(value,"false",StringComparison.OrdinalIgnoreCase))return "0";
            throw new ArgumentException("OpenSVPFlow input error: "+key+" must be true/false or 1/0");
        }

        internal static void ValidateExtraPlugins(string plugins)
        {
            string[] files={"svpflow1_vs.dll","svpflow2_vs.dll"};
            foreach(string file in files) {
                string path=Path.Combine(plugins,file);
                if(!File.Exists(path))throw new IOException("OpenSVPFlow 插件文件不存在 / Plugin not found: "+path);
            }
        }

        private static string Option(IDictionary<string,string> state, string key, string defaultValue)
        { string value; return state.TryGetValue(key, out value) ? value ?? "" : defaultValue; }

        // A Y4M transport does not reliably carry all HDR color tags. Stamp the
        // actual range and BT.2020 signal of the new P12 -> P10 producer before
        // any downstream format/resize/grade operation. Original P10 graph unchanged.
        internal static string Hdr12InputSignal(IDictionary<string,string> state)
        {
            if(MvuBackendCore.Enabled(state)&&Get(state,"FG_SVP_HDR10")=="1") {
                string r=Get(state,"FG_MVU_RANGE"),t=Get(state,"FG_MVU_TRANSFER");
                if(t!="smpte2084"&&t!="arib-std-b67")throw new InvalidOperationException("MVUtensils HDR transfer missing");
                return "setparams=range="+(r=="pc"?"full":"limited")+":color_primaries=bt2020:color_trc="+t+":colorspace=bt2020nc,";
            }
            if(Get(state,"FG_SVP_HDR10")!="1" || Get(state,"FG_SVP_HDR_SOURCE_DEPTH")!="12")return "";
            string range=Get(state,"FG_SVP_HDR12_RANGE"),trc=Get(state,"FG_SVP_HDR12_TRANSFER");
            if((range!="pc" && range!="tv") || (trc!="smpte2084" && trc!="arib-std-b67"))
                throw new InvalidOperationException("OpenSVPFlow P12 HDR signal missing.");
            return "setparams=range="+(range=="pc"?"full":"limited")+":color_primaries=bt2020:color_trc="+trc+":colorspace=bt2020nc,";
        }

        internal static void AttachProducer(BridgeExecutionStage stage, string vspipe, string vpy, string plugins, string input, IDictionary<string,string> state, string outputFps)
        {
            if(MvuBackendCore.Enabled(state)){MvuBackendCore.AttachProducer(stage,vspipe,input,state,outputFps);return;}
            if(NvencInterpolationCore.Enabled(state)){NvencInterpolationCore.AttachProducer(stage,input,state,outputFps);return;}
            if(EchoBackendCore.Enabled(state))
            {
                // Reference transport plan only. The common preparation boundary
                // binds EchoProducer/EchoDropIn before any process starts.
                // No VapourSynth script, plugin or SVP option is inspected.
                var echoPlan=new List<string>{"-c","y4m","--arg","input="+input,
                    "--arg","target_num="+outputFps.Split('/')[0],"--arg","target_den="+(outputFps.Contains("/")?outputFps.Split('/')[1]:"1")};
                if(Get(state,"FG_SVP_HDR10")=="1")echoPlan.AddRange(new[]{"--arg","hdr10=1"});
                string echoHw=HardwareDecodeCore.ProducerBackend(input,state);
                if(echoHw.Length>0)echoPlan.AddRange(new[]{"--arg","hwdevice="+echoHw});
                stage.PipeProducerPath=vspipe;
                stage.PipeProducerArguments=JoinArgs(echoPlan);return;
            }
            string algo = Get(state, "FG_SVP_ALGO"), analyse = Get(state, "FG_SVP_ANALYSE");
            string scene = Get(state, "FG_SVP_SCENE_MODE"), mask = Get(state, "FG_SVP_MASK_AREA");
            int n;
            if (!int.TryParse(algo, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ||
                (n != 1 && n != 2 && n != 11 && n != 13 && n != 21 && n != 22 && n != 23)) algo = "13";
            if (analyse != "BASE" && analyse != "ENCODEGUI") analyse = "ENCODEGUI";
            if (scene != "0" && scene != "3") scene = "0";
            if (!int.TryParse(mask, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) || n < 0 || n > 100) mask = "100";
            string speed = Option(state, "FG_SVP_SPEED", "FGS"), tuning = Option(state, "FG_SVP_TUNING", "FGS"), block = Option(state, "FG_SVP_BLOCK_SIZE", "auto");
            string optionError;
            if (!TryValidateOptions(speed, tuning, block, analyse, out optionError)) throw new ArgumentException(optionError);
            bool hdr10 = Get(state,"FG_SVP_HDR10")=="1";
            string hdrBackend=hdr10?Option(state,"FG_SVP_HDR_BACKEND","GPU16"):"GPU16";
            if(hdrBackend.Length==0)hdrBackend="GPU16";
            string[] extra = ExtraArguments(state,hdr10&&hdrBackend=="CPU10");
            if(extra.Length>0) ValidateExtraPlugins(plugins);
            stage.PipeProducerPath = vspipe;
            var producerArgs = new List<string>(new string[]{"--progress", "-c", "y4m", "--arg", "input=" + input,
                "--arg", "plugin_dir=" + plugins, "--arg", "target_num=" + outputFps.Split('/')[0], "--arg", "target_den=" + (outputFps.Contains("/") ? outputFps.Split('/')[1] : "1"),
                "--arg", "algo=" + algo, "--arg", "analyse_profile=" + analyse,
                "--arg", "scene_mode=" + scene, "--arg", "mask_area=" + mask,
                "--arg", "speed=" + speed, "--arg", "tuning=" + tuning, "--arg", "block_size=" + block});
            if(hdr10){producerArgs.Add("--arg");producerArgs.Add("hdr10=1");producerArgs.Add("--arg");producerArgs.Add("hdr_backend="+hdrBackend);}
            if(Hdr12InputSignal(state).Length>0)
            {
                producerArgs.AddRange(new[]{"--arg","hdr_source_depth=12","--arg","hdr_source_range="+Get(state,"FG_SVP_HDR12_RANGE"),
                    "--arg","hdr_source_transfer="+Get(state,"FG_SVP_HDR12_TRANSFER")});
            }
            string hw=HardwareDecodeCore.ProducerBackend(input,state);
            if(hw.Length>0){producerArgs.Add("--arg");producerArgs.Add("hwdevice="+hw);}
            if(IsTransientPreview(input,state))producerArgs.AddRange(new[]{"--arg","transient_source=1"});
            producerArgs.AddRange(extra);producerArgs.Add(vpy);producerArgs.Add("-");
            stage.PipeProducerArguments = JoinArgs(producerArgs);
        }


        internal static bool IsTransientPreview(string input,IDictionary<string,string> state)
        { return !String.IsNullOrEmpty(input)&&String.Equals(input,Get(state,"FG_PREVIEW_TEMP_SOURCE"),StringComparison.OrdinalIgnoreCase); }
        private static string JoinArgs(IEnumerable<string> args) { StringBuilder b = new StringBuilder(); foreach (string x in args) { if (b.Length > 0) b.Append(' '); b.Append(Quote(x ?? "")); } return b.ToString(); }
        private static string Quote(string s)
        {
            if (s.Length > 0 && s.IndexOfAny(new char[]{' ','\t','\n','\v','"'}) < 0) return s;
            StringBuilder b = new StringBuilder(); b.Append('"'); int bs = 0;
            foreach (char c in s) { if (c == '\\') { bs++; continue; } if (c == '"') { b.Append('\\', bs * 2 + 1); b.Append('"'); bs = 0; continue; } if (bs > 0) { b.Append('\\', bs); bs = 0; } b.Append(c); }
            if (bs > 0) b.Append('\\', bs * 2); b.Append('"'); return b.ToString();
        }

        private static string Get(IDictionary<string,string> state, string key)
        { string value; return state.TryGetValue(key, out value) ? value ?? "" : ""; }

        internal static bool TryDependencies(string root, out string reason)
        {
            string dir = Path.Combine(root, "_OpenSVPFlow");
            foreach (string file in new string[]{Path.Combine(dir, ".venv", "Scripts", "vspipe.exe"),
                Path.Combine(dir, "FilmGrain_OpenSVPFlow.vpy"), Path.Combine(dir, "Plugins", "svpflow1_vs.dll"),
                Path.Combine(dir, "Plugins", "svpflow2_vs.dll")})
                if (!File.Exists(file)) { reason = "OpenSVPFlow dependency is missing: " + file; return false; }
            reason = ""; return true;
        }

        internal static BridgeExecutionStage CreateVideoPreprocess(string root, string ffmpeg, string ffprobe,
            string input, string output, string cwd, string fps, IDictionary<string,string> state, double duration, int index, int total)
        {
            var originalArgs = new List<string>{"-hide_banner", "-stats", "-progress", "pipe:2", "-stats_period", "0.5", "-y",
                "-f", "yuv4mpegpipe", "-i", "pipe:0", "-map", "0:v:0", "-an", "-sn", "-dn",
                "-c:v", "ffv1", "-level", "3", "-pix_fmt", (Get(state,"FG_SVP_HDR10")=="1" || Get(state,"FG_NVENC_VFG_HDR10")=="1" || (MvuBackendCore.Enabled(state)&&Get(state,"FG_MVU_DEPTH")=="10"))?"yuv420p10le":"yuv420p", "-enc_time_base:v",fps.Contains("/")?fps.Split('/')[1]+"/"+fps.Split('/')[0]:"1/"+fps,"-fps_mode", "passthrough", output};
            // Preserve the actual new OpenSVPFlow P12 -> P10 signal even if a caller
            // needs the existing FFV1 intermediate rather than direct Y4M.
            string hdr12Signal=Hdr12InputSignal(state);
            if(hdr12Signal.Length>0)originalArgs.InsertRange(originalArgs.IndexOf("-c:v"),new[]{"-vf",hdr12Signal.TrimEnd(','),
                "-color_range",Get(state,MvuBackendCore.Enabled(state)?"FG_MVU_RANGE":"FG_SVP_HDR12_RANGE"),"-color_primaries","bt2020","-color_trc",Get(state,MvuBackendCore.Enabled(state)?"FG_MVU_TRANSFER":"FG_SVP_HDR12_TRANSFER"),"-colorspace","bt2020nc"});
            // NUT -> FFV1 has no named filter graph; stamp BT.2020/PQ-or-HLG here.
            if(Get(state,"FG_NVENC_VFG_HDR10")=="1") {
                string transfer=Get(state,"FG_NVENC_VFG_TRANSFER");
                if(transfer!="smpte2084" && transfer!="arib-std-b67")throw new InvalidOperationException("VFG HDR intermediate transfer missing");
                originalArgs.InsertRange(originalArgs.IndexOf("-c:v"),new[]{"-vf",NvencInterpolationCore.VfgSignal(state),"-color_range",NvencInterpolationCore.VfgRange(state),"-color_primaries","bt2020","-color_trc",transfer,"-colorspace","bt2020nc"});
            }
            var stage = new BridgeExecutionStage{ToolPath=ffmpeg, WorkingDirectory=cwd,
                DirectArguments=JoinArgs(originalArgs), ProgressDurationSeconds=duration,
                StageCurrent=index, StageTotal=total, StageText=EchoBackendCore.ProducerLabel(state)+" shared video preprocessing"};
            string dir = Path.Combine(root, "_OpenSVPFlow");
            AttachProducer(stage, Path.Combine(dir, ".venv", "Scripts", "vspipe.exe"),
                Path.Combine(dir, "FilmGrain_OpenSVPFlow.vpy"), Path.Combine(dir, "Plugins"), input, state, fps);
            stage.BeforeRunPreparation = delegate {
                SharedFrucCore.FrucTimeline timeline = VfrCandidateHostCore.ProbePipeTimeline(stage,ffprobe,input);
                var args = new List<string>(originalArgs);
                int at = args.IndexOf("-i");
                args.InsertRange(at, new string[]{"-copyts", "-itsoffset", timeline.VideoDelay.ToString("0.#########", CultureInfo.InvariantCulture)});
                stage.DirectArguments=JoinArgs(args);
                return "["+EchoBackendCore.ProducerLabel(state)+" timeline] source_common=" + timeline.CommonOrigin.ToString("0.#########", CultureInfo.InvariantCulture) +
                    " video_delay=" + timeline.VideoDelay.ToString("0.#########", CultureInfo.InvariantCulture) +
                    (timeline.VideoOriginFromFrame ? " video_origin_evidence=first_decoded_frame" : "");
            };
            return stage;
        }
    }
}

namespace FilmGrainStudioPreview
{
    // Optional interpolation producer. Tool metadata is inspected only on demand.
    internal sealed class NvencInterpolationReport
    {
        public string Stamp {get;set;} public string Version {get;set;} public string Error {get;set;}
        public bool Fruc {get;set;} public bool Ai {get;set;} public string Devices {get;set;}
        [System.Web.Script.Serialization.ScriptIgnore]
        public string TrueHdrError {get;set;}
    }
    internal static class NvencInterpolationCore
    {
        static readonly object gate=new object(),inspectGate=new object();
        static readonly Dictionary<string,NvencInterpolationReport> reports=new Dictionary<string,NvencInterpolationReport>();
        // Preset/editor indices 0 and 1 both select OpenSVPFlow; their scene presets remain distinct.
        internal static int DisplayIndex(int storedIndex)
        {
            switch(storedIndex) { case 0: case 1:return 0; case 8:return 1; case 7:return 2; case 5:return 3; case 6:return 4; case 4:return 5; case 2:return 6; case 3:return 7; default:return -1; }
        }
        internal static int StoredIndex(int displayIndex)
        {
            switch(displayIndex) { case 1:return 8; case 2:return 7; case 3:return 5; case 4:return 6; case 5:return 4; case 6:return 2; case 7:return 3; default:return 0; }
        }
        internal static string Engine(int index) { return index==8?MvuBackendCore.Engine:index==7?EchoBackendCore.OccEngineName:index==6?RifeHevcCore.Engine:index==5?EchoBackendCore.EngineName:index==2?"FRUC":index==3?"NVENC_FRUC":index==4?"NVENC_AI":"SVP"; }
        internal static bool IsEngine(string engine) { return engine=="NVENC_FRUC" || engine=="NVENC_AI"; }
        internal static bool Enabled(IDictionary<string,string> s) { return Get(s,"FG_SVP_INTERPOLATE")=="1" && IsEngine(Get(s,"FG_INTERPOLATION_ENGINE")); }
        // NVEnc 9.42 uses the input VUI range in both P010 <-> RGB10A2 kernels.
        // PC candidate keeps source range end-to-end; unknown/444/>10bit remain gated.
        internal static bool Hdr10Eligible(MediaProbeInfo info,IDictionary<string,string> state) {
            if(info==null || state==null || !info.IsHdr || info.IsInterlaced || !Enabled(state))return false;
            string mode=Get(state,"FG_MODE");
            if(mode!="AV1" && mode!="HEVC")return false;
            return Get(state,"FG_INTERPOLATION_ENGINE")=="NVENC_AI" &&
                info.PixelFormat=="yuv420p10le" && info.ColorPrimaries=="bt2020" &&
                (info.ColorTransfer=="smpte2084" || info.ColorTransfer=="arib-std-b67") &&
                info.ColorSpace=="bt2020nc" && (info.ColorRange=="tv"||info.ColorRange=="pc") &&
                SharedGrainCore.Engine(state)!="FGSIM";
        }
        // R02h: NVEncC 9.42 8-bit RGB32 FrameGen uses limited-range
        // conversion while original frames pass through. Normalize before AI.
        internal static bool SdrPcBorderEligible(MediaProbeInfo info,IDictionary<string,string> state)
        {
            return info!=null && !info.IsHdr && !info.IsInterlaced && Enabled(state) &&
                Get(state,"FG_INTERPOLATION_ENGINE")=="NVENC_AI" && Get(state,"FG_MODE")=="HEVC" &&
                !SharedGrainCore.IsEnabled(state) && info.ColorRange=="pc" &&
                (info.PixelFormat=="yuv420p" || info.PixelFormat=="yuvj420p") &&
                info.ColorPrimaries=="bt709" && info.ColorTransfer=="bt709" && info.ColorSpace=="bt709";
        }
        internal const string SdrPcBorderKey="FG_NVENC_VFG_SDR_PC_BORDER";
        internal static string VfgRange(IDictionary<string,string> state)
        {return Get(state,"FG_NVENC_VFG_RANGE")=="pc"?"pc":"tv";}
        internal static string VfgSignal(IDictionary<string,string> state)
        {
            string trc=Get(state,"FG_NVENC_VFG_TRANSFER");
            if(trc!="smpte2084" && trc!="arib-std-b67")throw new InvalidOperationException("VFG HDR transfer metadata missing");
            return "setparams=range="+(VfgRange(state)=="pc"?"full":"limited")+
                ":color_primaries=bt2020:color_trc="+trc+":colorspace=bt2020nc";
        }
        internal static bool UseHdr10(MediaProbeInfo info,IDictionary<string,string> state) {
            return Hdr10Eligible(info,state) && !HdrColorProcessingCore.NvencToSdr(info,state);
        }
        internal static string Label(string engine) { return engine==MvuBackendCore.Engine?"MVUtensils · HDR":EchoBackendCore.IsOccEngine(engine)?"OccFGv3 · HDR":engine==RifeHevcCore.Engine?"RIFE AI · HDR":engine==EchoBackendCore.EngineName?"EchoFG · HDR":engine=="NVENC_AI"?"NVEncC AI":engine=="NVENC_FRUC"?"NVEncC FRUC":engine=="FRUC"?"FRUC Vulkan · HDR":"OpenSVPFlow"; }
        internal static string Get(IDictionary<string,string> s,string key) { string v;return s!=null&&s.TryGetValue(key,out v)?v??"":""; }
        internal static string Exe(string directory) { return string.IsNullOrWhiteSpace(directory)?"":Path.Combine(directory,"NVEncC64.exe"); }
        static string Stamp(string directory) {
            string path=Exe(directory);if(!File.Exists(path))return "";
            var f=new FileInfo(path);return "v4-hdr-vfg-feature|"+f.FullName+"|"+f.Length+"|"+f.LastWriteTimeUtc.Ticks;
        }
        private const string CacheFileName = "NVEncC_Interpolation.cache.json";
        private static string CachePath(string root) { return Path.Combine(root,"Utils",CacheFileName); }

        private static NvencInterpolationReport ReadCache(string path, string stamp)
        {
            try
            {
                var report = new System.Web.Script.Serialization.JavaScriptSerializer()
                    .Deserialize<NvencInterpolationReport>(File.ReadAllText(path));
                return report != null && report.Stamp == stamp ? report : null;
            }
            catch { return null; }
        }

        private static void WriteCache(string root, NvencInterpolationReport report)
        {
            string path = CachePath(root), temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(temp,new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(report),new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp,path,null); else File.Move(temp,path);
                File.Delete(Path.Combine(root,CacheFileName));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            finally { try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
        internal static NvencInterpolationReport Cached(string root,string directory) {
            string stamp;try{stamp=Stamp(directory);}catch{return null;}if(stamp.Length==0)return null;
            lock(gate) {
                NvencInterpolationReport r;if(reports.TryGetValue(stamp,out r))return r;
                r = ReadCache(CachePath(root),stamp);
                if (r == null)
                {
                    r = ReadCache(Path.Combine(root,CacheFileName),stamp);
                    if (r != null) WriteCache(root,r);
                }
                if (r != null) reports[stamp] = r;
                return r;
            }
        }
        internal static NvencInterpolationReport Inspect(string root,string directory,bool force) {
            lock(inspectGate) {
                var cached=force?null:Cached(root,directory);if(cached!=null&&cached.TrueHdrError!=null)return cached;
                var r=new NvencInterpolationReport {Error="",Version="",Devices=""};
                try {
                    r.Stamp=Stamp(directory);if(r.Stamp.Length==0)throw new FileNotFoundException("未找到 NVEncC64.exe，请在配置中选择 NVEncC 目录 / NVEncC64.exe not found");
                    string version,help,error,devices;
                    if(!SharedFrucCore.Run(Exe(directory),"--version",8000,out version,out error))throw new InvalidOperationException(error);
                    var m=System.Text.RegularExpressions.Regex.Match(version,@"NVEncC.*?\b(\d+)\.(\d+)");
                    if(!m.Success)throw new InvalidOperationException("无法识别 NVEncC 版本 / Unknown NVEncC version");
                    r.Version=m.Value.Split('\r','\n')[0];
                    if(!SharedFrucCore.RunWithLimit(Exe(directory),"--help",8000,out help,out error,1048576))throw new InvalidOperationException(error);
                    bool raw=help.Contains("--output-format") && help.Contains("--output-depth");
                    r.Fruc=raw&&HasFruc(version,help);
                    r.Ai=HasAi(version,help);
                    if(!SharedFrucCore.Run(Exe(directory),"--check-device",8000,out devices,out error))throw new InvalidOperationException("NVEncC device enumeration failed: "+error);
                    r.Devices=devices;
                    r.TrueHdrError=TrueHdrCore.AdvertisesTrueHdr(help)
                        ? TrueHdrCore.ProbeNgx(Exe(directory))
                        : "NVEncC does not list --vpp-ngx-truehdr.";
                } catch(Exception ex){r.Error=ex.Message;r.TrueHdrError=r.Error;r.Fruc=false;r.Ai=false;}
                if(!string.IsNullOrEmpty(r.Stamp)) {
                    lock(gate)
                    {
                        reports[r.Stamp]=r;
                        WriteCache(root,r);
                    }
                }
                return r;
            }
        }
        internal static bool HasAi(string version,string help) {
            var flag=System.Text.RegularExpressions.Regex.Match(version??"",@"(?im)^\s*nvvfx\s*:\s*(yes|no)\b");
            // NVEncC advertises the VFX build flag and the actual FrameGen option.
            // A general VFX build flag alone does not prove FrameGen or raw transport.
            if(flag.Success&&flag.Groups[1].Value.Equals("no",StringComparison.OrdinalIgnoreCase))return false;
            return System.Text.RegularExpressions.Regex.IsMatch(help??"",@"(?m)(?:^|\s)--vpp-nvvfx-framegen(?:\s|$)")&&
                System.Text.RegularExpressions.Regex.IsMatch(help??"",@"(?m)(?:^|[\s,])--output-format(?:\s|$)")&&
                System.Text.RegularExpressions.Regex.IsMatch(help??"",@"(?m)(?:^|[\s,])--output-depth(?:\s|$)");
        }
        internal static bool HasFruc(string version,string help) {
            var flag=System.Text.RegularExpressions.Regex.Match(version??"",@"(?im)^\s*nvof\s+fruc\s*:\s*(yes|no)\b");
            // The build's explicit flag wins over generic help text. No version-number guess.
            return flag.Success?flag.Groups[1].Value.Equals("yes",StringComparison.OrdinalIgnoreCase):
                System.Text.RegularExpressions.Regex.IsMatch(help??"",@"(?m)(?:^|\s)--vpp-fruc(?:\s|$)");
        }
        internal static string Availability(string root,string directory,string engine,string gpu) {
            if(!File.Exists(Exe(directory)))return "未找到 NVEncC64.exe，请配置 NVEncC 目录 / NVEncC64.exe not found";
            string hardware=HardwareReason(engine,gpu);if(hardware.Length>0)return hardware;
            var r=Cached(root,directory);if(r==null)return "NVEncC 尚未检查；打开配置检查目录 / NVEncC metadata check pending";
            if(!string.IsNullOrEmpty(r.Error))return r.Error;
            if(engine=="NVENC_AI"?!r.Ai:!r.Fruc)return "当前 NVEncC 版本/构建缺少所选功能 / Selected feature not available in this NVEncC build";
            return "";
        }
        internal static string HardwareReason(string engine,string gpu) {
            gpu=gpu??"";
            if(gpu.IndexOf("T600",StringComparison.OrdinalIgnoreCase)>=0)return "T600 不支持本路线所需硬件 / T600 unsupported";
            if(engine=="NVENC_AI" && (System.Text.RegularExpressions.Regex.IsMatch(gpu,@"(?i)RTX\s*[23]\d{3}\b") || gpu.IndexOf("GTX",StringComparison.OrdinalIgnoreCase)>=0))
                return "AI 插帧要求 Ada / RTX40 或更新硬件 / AI framegen requires Ada or later";
            return ""; // Unknown models are decided by the actual runtime, never advertised as runtime-tested.
        }
        internal static int Device(string devices,string name) {
            int found=-1;int matches=0;
            foreach(System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(devices??"",@"DeviceId\s*#(\d+):\s*(.*?)\s*\(PCI Bus ID:",System.Text.RegularExpressions.RegexOptions.IgnoreCase)) {
                if(string.Equals(m.Groups[2].Value.Trim(),name,StringComparison.OrdinalIgnoreCase)){found=int.Parse(m.Groups[1].Value);matches++;}
            }
            if(matches!=1)throw new InvalidOperationException("NVEncC 无法唯一匹配所选 NVIDIA 显卡，不使用自动设备回退 / Cannot uniquely bind NVEncC GPU: "+name);
            return found;
        }
        // The reported mean varies with edited clips and missing/short final
        // samples. Resolve exact integer multiplication against a stable source
        // planning rate, not by widening the multiplier tolerance.
        internal static bool TryAiRate(MediaProbeInfo info,string requested,out string source,out InterpolationFrameRate target,out string error)
        {
            source="";target=null;InterpolationFrameRate planning;
            if(!InterpolationFrameRateCore.TryNominalSourceRate(info,1000,out planning,out error))return false;
            source=planning.Rational;
            if(!InterpolationFrameRateCore.TryParse(requested,source,out target,out error))return false;
            try{Multiplier(source,target.Rational);return true;}
            catch(InvalidOperationException ex){error=ex.Message;}
            // On genuine VFR a user may explicitly select an integer multiple
            // of the nominal cadence even if the observed mean differs.
            InterpolationFrameRate nominal;
            if(!(requested??"").Trim().EndsWith("x",StringComparison.OrdinalIgnoreCase)&&
                InterpolationFrameRateCore.TryParse(info.NominalFrameRate,"",out nominal,out error))
            {
                try{Multiplier(nominal.Rational,target.Rational);source=nominal.Rational;error="";return true;}
                catch(InvalidOperationException ex){error=ex.Message;}
            }
            InterpolationFrameRate mean;
            if(!(requested??"").Trim().EndsWith("x",StringComparison.OrdinalIgnoreCase)&&
                InterpolationFrameRateCore.TryParse(info.AvgFrameRate,"",out mean,out error))
            {
                try{Multiplier(mean.Rational,target.Rational);source=mean.Rational;error="";return true;}
                catch(InvalidOperationException ex){error=ex.Message;}
            }
            if(String.IsNullOrEmpty(error))error="AI requires integer 2-8x";
            return false;
        }
        internal static int Multiplier(string source,string target) {
            InterpolationFrameRate a,b;string reason;
            if(!InterpolationFrameRateCore.TryParse(source,source,out a,out reason)||!InterpolationFrameRateCore.TryParse(target,source,out b,out reason))throw new InvalidOperationException(reason);
            decimal ratio=(decimal)b.Numerator*a.Denominator/((decimal)b.Denominator*a.Numerator);
            int n=(int)decimal.Round(ratio,0);
            if(n<2||n>8||Math.Abs(ratio-n)>0.0000001m)throw new InvalidOperationException("AI 插帧仅支持整数 2-8 倍；请将目标帧率设为 2x、3x 等。不自动重复/丢帧 / AI requires integer 2-8x");
            return n;
        }
        internal static bool Validate(string root,string input,MediaProbeInfo info,IDictionary<string,string> state,string gpu,out string reason) {
            reason="";if(!Enabled(state))return true;
            try {
                if(info.IsInterlaced)throw new InvalidOperationException("NVEncC 插帧仅支持逐行输入 / Progressive input required");
                int sourceBits;int.TryParse(info.BitsPerRawSample,out sourceBits);
                if(!info.IsHdr && (sourceBits>8 || System.Text.RegularExpressions.Regex.IsMatch(info.PixelFormat??"",@"(p(10|12|14|16)|p0(10|12|16)|48|64|f32|f16)")))throw new InvalidOperationException("NVEncC 插帧当前为 8-bit SDR；高位深 SDR 暂不接入，不自动降位深 / High-bit-depth SDR is not enabled");
                if(info.IsHdr&&Get(state,"FG_HDR_POLICY").Equals("PRESERVE",StringComparison.OrdinalIgnoreCase)&&!Hdr10Eligible(info,state))throw new InvalidOperationException("HDR VFG path requires 10-bit YUV420 BT.2020 PQ/HLG with known TV or PC range.");
                if(Get(state,"FG_MODE")=="SVT" && SharedGrainCore.IsEnabled(state) && SharedGrainCore.Engine(state)=="NATIVE" && string.Equals(info.VideoCodec,"av1",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("源 AV1 参数颗粒替换暂不与 NVEncC 插帧组合：尚未验证其软件解码关闭源颗粒合成 / Source AV1 grain suppression is not verified for this producer");
                string engine=Get(state,"FG_INTERPOLATION_ENGINE");string dir=Get(state,"FG_NVENC_DIR");
                var r=Inspect(root,dir,false);
                string unavailable=Availability(root,dir,engine,gpu);if(unavailable.Length>0)throw new InvalidOperationException(unavailable);
                try{Device(r.Devices,gpu);}catch{r=Inspect(root,dir,true);if(!string.IsNullOrEmpty(r.Error))throw new InvalidOperationException(r.Error);Device(r.Devices,gpu);}
                if(engine=="NVENC_AI") {
                    if(Math.Min(info.Width,info.Height)<360||Math.Max(info.Width,info.Height)<640)throw new InvalidOperationException("AI 插帧要求至少 640x360 / Minimum 640x360");
                    string source=Get(state,"FG_NVENC_SOURCE_FPS");
                    if(source.Length==0){
                        InterpolationFrameRate target;string rateError;
                        if(!TryAiRate(info,Get(state,"FG_INTERPOLATION_TARGET_FPS"),out source,out target,out rateError))throw new InvalidOperationException(rateError);
                    }
                    Multiplier(source,Get(state,"FG_INTERPOLATION_TARGET_FPS"));
                }
                string mode=Get(state,"FG_NVENC_AI_MODE");if(mode!=""&&mode!="low"&&mode!="medium"&&mode!="high")throw new InvalidOperationException("Invalid NVEncC AI mode");
                return true;
            }catch(Exception ex){reason=ex.Message;return false;}
        }
        internal static List<string> PreserveAiOutputClock(List<string> args)
        {
            // The raw NUT producer emits real timestamps. A target-FPS timebase
            // would quantize irregular source intervals and can merge pictures.
            // Change only output options, never a separate looping input's rate.
            int lastInput=args.LastIndexOf("-i");
            for(int i=lastInput+2;i+1<args.Count;i++){
                if(args[i]=="-r"||args[i]=="-enc_time_base"||args[i]=="-enc_time_base:v"){
                    args.RemoveRange(i,2);i--;continue;
                }
                if(args[i]=="-fps_mode"||args[i]=="-fps_mode:v")args[i+1]="passthrough";
            }
            args.InsertRange(args.Count-1,new[]{"-enc_time_base:v","1/1000000"});
            if(!args.Contains("-fps_mode")&&!args.Contains("-fps_mode:v"))args.InsertRange(args.Count-1,new[]{"-fps_mode:v","passthrough"});
            return args;
        }
        internal static void AttachProducer(BridgeExecutionStage stage,string input,IDictionary<string,string> state,string target) {
            string directory=Get(state,"FG_NVENC_DIR"),engine=Get(state,"FG_INTERPOLATION_ENGINE");
            string gpu=Get(state,"FG_NVENC_GPU_NAME"),devices=Get(state,"FG_NVENC_DEVICES");
            int device=Device(devices,gpu);
            string mode=Get(state,"FG_NVENC_AI_MODE");if(mode.Length==0)mode="medium";
            string option=engine=="NVENC_AI"?"--vpp-nvvfx-framegen":"--vpp-fruc";
            string value=engine=="NVENC_AI"?"mode="+mode+",multiplier="+Multiplier(Get(state,"FG_NVENC_SOURCE_FPS"),target)+",autoshotchange=true":"fps="+target;
            // Software decode is explicit until NVEncC hardware decode can join FGS's verified device-specific plan.
            bool hdr=engine=="NVENC_AI" && Get(state,"FG_NVENC_VFG_HDR10")=="1";
            string trc=Get(state,"FG_NVENC_VFG_TRANSFER");
            if(hdr && trc!="smpte2084" && trc!="arib-std-b67")throw new InvalidOperationException("VFG HDR transfer metadata missing");
            var args=new List<string>{"--avsw","-i",input,"--device",device.ToString(CultureInfo.InvariantCulture),"--avsync","vfr",option,value,"-c","raw","--output-depth",hdr?"10":"8","--output-csp","yuv420","--colormatrix",hdr?"bt2020nc":"auto","--colorprim",hdr?"bt2020":"auto","--transfer",hdr?trc:"auto","--output-format","nut","-o","-"};
            bool normalizeSdr=!hdr && engine=="NVENC_AI" && Get(state,SdrPcBorderKey)=="1";
            if(normalizeSdr)
            {
                args.InsertRange(args.IndexOf(option),new[]{"--vpp-colorspace","range=full:limited"});
                args[args.IndexOf("--colormatrix")+1]="bt709";
                args[args.IndexOf("--colorprim")+1]="bt709";
                args[args.IndexOf("--transfer")+1]="bt709";
                args.InsertRange(args.Count-4,new[]{"--colorrange","limited"});
            }
            if(hdr)args.InsertRange(args.Count-4,new[]{"--colorrange",VfgRange(state)=="pc"?"full":"limited"});
            stage.PipeProducerPath=Exe(directory);stage.PipeProducerArguments=SharedFrucCore.JoinArguments(args);
            var previous=stage.PreparedObserver;
            stage.PreparedObserver=delegate {
                if(previous!=null)previous();
                stage.DirectArguments=stage.DirectArguments.Replace("yuv4mpegpipe","nut");
                // NUT carries timestamps; map producer's local video origin once before the established clock adapter.
                string prefix="setpts=PTS-STARTPTS,";
                if(hdr)prefix+=VfgSignal(state)+",";
                if(normalizeSdr)prefix+="setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709,";
                stage.DirectArguments=stage.DirectArguments.Replace("[0:v:0]","[0:v:0]"+prefix);
                if(engine=="NVENC_AI")stage.DirectArguments=SharedFrucCore.JoinArguments(PreserveAiOutputClock(HardwareDecodeCore.SplitArguments(stage.DirectArguments)));
            };
            stage.StageText=(stage.StageText??"").Replace("OpenSVPFlow",Label(engine));
            if(stage.BeforeRunPreparation!=null)throw new InvalidOperationException("NVEncC producer must bind before timeline preparation");
        }
    }
}
