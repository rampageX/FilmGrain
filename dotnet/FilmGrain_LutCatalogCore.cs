using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace FilmGrainStudioPreview
{
    // Main-window lifetime only; never changes the gallery reference or configuration.
    internal sealed class LutSessionReference : IDisposable
    {
        private readonly string directory=Path.Combine(Path.GetTempPath(),"FilmGrain_Studio","LutReference_"+Guid.NewGuid().ToString("N"));
        internal string PathValue {get;private set;}
        internal void Set(byte[] png)
        {
            if(png==null||png.Length==0)throw new ArgumentException("Missing LUT reference frame.");
            Directory.CreateDirectory(directory);
            string next=Path.Combine(directory,Guid.NewGuid().ToString("N")+".png");
            File.WriteAllBytes(next,png);PathValue=next;
        }
        public void Dispose(){PathValue=null;try{if(Directory.Exists(directory))Directory.Delete(directory,true);}catch{}}
    }

    internal static class LutStrengthCore
    {
        internal static string Caption(string relative)
        {
            string text=(relative??"").Replace('\\','-').Replace('/','-');
            string extension=Path.GetExtension(text);return extension.Length>0?text.Substring(0,text.Length-extension.Length):text;
        }
        internal static bool IsCompoundFile(string path)
        {
            bool one=false,three=false;
            foreach(string line in File.ReadLines(path)) {
                string[] parts=line.Split('#')[0].Trim().Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                if(parts.Length==0)continue;
                if(parts[0].Equals("LUT_1D_SIZE",StringComparison.OrdinalIgnoreCase))one=true;
                if(parts[0].Equals("LUT_3D_SIZE",StringComparison.OrdinalIgnoreCase))three=true;
                if(one&&three)return true;
            }
            return false;
        }
        internal static string Normalize(string text)
        {
            var lines=new List<string>();
            foreach(string line in text.Replace("\r\n","\n").Split('\n')) {
                string[] p=line.Trim().Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                if(p.Length==3 && p[0].Equals("LUT_3D_INPUT_RANGE",StringComparison.OrdinalIgnoreCase)) {
                    lines.Add("DOMAIN_MIN "+p[1]+" "+p[1]+" "+p[1]);lines.Add("DOMAIN_MAX "+p[2]+" "+p[2]+" "+p[2]);
                }else lines.Add(line);
            }
            return string.Join("\n",lines.ToArray());
        }
        internal static string Bake(string text,int percent,out bool baked)
        {
            if(percent<1||percent>100)throw new ArgumentOutOfRangeException("percent");
            baked=true;if(percent==100)return text;
            string[] lines=text.Replace("\r\n","\n").Split('\n');int size=0;
            double[] min={0,0,0},max={1,1,1};
            foreach(string line in lines) {
                string raw=line.Split('#')[0].Trim();string[] p=raw.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                if(p.Length==0)continue;
                if(p[0].Equals("LUT_1D_SIZE",StringComparison.OrdinalIgnoreCase)) {baked=false;return text;}
                if(p[0].Equals("LUT_3D_SIZE",StringComparison.OrdinalIgnoreCase)) {if(p.Length!=2||!int.TryParse(p[1],out size)||size<2||size>256)throw new InvalidDataException("Invalid CUBE size");}
                if(p[0].Equals("DOMAIN_MIN",StringComparison.OrdinalIgnoreCase)||p[0].Equals("DOMAIN_MAX",StringComparison.OrdinalIgnoreCase)) {
                    if(p.Length!=4)throw new InvalidDataException("Invalid CUBE domain");
                    var target=p[0].Equals("DOMAIN_MIN",StringComparison.OrdinalIgnoreCase)?min:max;
                    for(int c=0;c<3;c++)target[c]=Number(p[c+1]);
                }
            }
            if(size==0)throw new InvalidDataException("Missing LUT_3D_SIZE");
            for(int c=0;c<3;c++)if(max[c]<=min[c])throw new InvalidDataException("Invalid CUBE domain range");
            int index=0;double amount=percent/100.0;
            for(int i=0;i<lines.Length;i++) {
                string raw=lines[i].Split('#')[0].Trim();string[] p=raw.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);double first;
                if(p.Length!=3||!double.TryParse(p[0],NumberStyles.Float,CultureInfo.InvariantCulture,out first))continue;
                if(index>=size*size*size)throw new InvalidDataException("Too many CUBE rows");
                int[] cell={index%size,(index/size)%size,index/(size*size)};var row=new string[3];
                for(int c=0;c<3;c++) {
                    double identity=min[c]+(max[c]-min[c])*cell[c]/(size-1.0);
                    row[c]=(identity*(1-amount)+Number(p[c])*amount).ToString("G17",CultureInfo.InvariantCulture);
                }
                lines[i]=string.Join(" ",row);index++;
            }
            if(index!=size*size*size)throw new InvalidDataException("Incomplete CUBE rows");
            return string.Join("\n",lines);
        }
        private static double Number(string text) {double v;if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out v)||double.IsNaN(v)||double.IsInfinity(v))throw new InvalidDataException("Invalid CUBE value");return v;}
        internal static bool BakeFile(string path,int percent)
        {
            bool baked;string output=Bake(File.ReadAllText(path),percent,out baked);
            if(baked&&percent!=100)File.WriteAllText(path,output,new UTF8Encoding(false));return baked;
        }
        internal static string CreateFile(string source,string target,int percent)
        {
            bool baked;string output=Bake(Normalize(File.ReadAllText(source)),percent,out baked);File.WriteAllText(target,output,new UTF8Encoding(false));
            return baked?"1.00":(percent/100.0).ToString("0.00",CultureInfo.InvariantCulture);
        }
        internal static string OptimizeGraph(string graph)
        {
            if(string.IsNullOrEmpty(graph))return graph;
            return System.Text.RegularExpressions.Regex.Replace(graph,
                @"split=2\[lutorig\]\[lutsrc\];\[lutsrc\](?<lut>lut3d=.*?)\[lutgraded\];\[lutgraded\]\[lutorig\]blend=all_mode=normal:all_opacity=1(?:\.0+)?(?=,|\[|;|$)",
                delegate(System.Text.RegularExpressions.Match m){return m.Groups["lut"].Value;});
        }
    }

    // G04c: ordinary HEVC Main10 with measured P010 CUDA interop. Never alter global Vulkan policy.
    internal static class G04cLutCore
    {
        internal const string ConfigKey="LUT_PROCESSING_MODE", StateKey="FG_LUT_PROCESSING_MODE";
        internal const string Signal="setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709";
        internal const string Download=",hwdownload,format=p010le", Direct=",hwupload=derive_device=cuda";
        // disable_host_image_copy is the FGS Master Vulkan interop patch.
        // Keep it until an upstream equivalent passes the CUDA/Vulkan handoff audit.
        internal const string DirectDeviceFlags=",disable_multiplane=1,disable_host_image_copy=1";
        private static string Get(IDictionary<string,string> s,string k)
        {string v;return s!=null&&s.TryGetValue(k,out v)?v??"":"";}
        internal static bool WantsGpu(IDictionary<string,string> s)
        {string v=Get(s,StateKey);return v==""||v.Equals("GPU",StringComparison.OrdinalIgnoreCase);}
        private static bool Missing(string v)
        {return string.IsNullOrEmpty(v)||v=="unknown"||v=="unspecified";}
        private static bool Known(string v,string expected)
        {return Missing(v)||v==expected;}
        internal static bool HasDefaults(MediaProbeInfo m)
        {return m!=null&&!m.IsHdr&&(Missing(m.ColorRange)||Missing(m.ColorSpace)||Missing(m.ColorPrimaries)||Missing(m.ColorTransfer));}
        internal static string DefaultsDiagnostic(MediaProbeInfo m)
        {
            if(!HasDefaults(m))return "";
            var missing=new List<string>();
            if(Missing(m.ColorRange))missing.Add("color_range="+RangeCode(m));
            if(Missing(m.ColorSpace))missing.Add("color_space=bt709");
            if(Missing(m.ColorPrimaries))missing.Add("color_primaries=bt709");
            if(Missing(m.ColorTransfer))missing.Add("color_transfer=bt709");
            return "[SDR defaults] missing/unknown: "+string.Join(", ",missing.ToArray());
        }
        internal static bool MediaEligible(MediaProbeInfo m)
        {
            return PictureEligible(m)&&Known(m.ColorSpace,"bt709")&&Known(m.ColorPrimaries,"bt709")&&Known(m.ColorTransfer,"bt709");
        }
        // R16a: only the standalone LUT consumes this additional source domain.
        // Keep MediaEligible (Plate/FRUC/Digital/Grade callers) unchanged.
        internal static bool Standalone601MediaEligible(MediaProbeInfo m)
        {return PictureEligible(m)&&FilmBorderEncodingCore.ExpandSdr601ColorEligible(m);}
        // R16b: independent ordinary Plate + normalized LUT, not a shared FRUC/Grade gate.
        private static bool Source601PlateLutEligible(MediaProbeInfo m,IDictionary<string,string> s)
        {return Standalone601MediaEligible(m)&&SharedGrainCore.IsEnabled(s)&&SharedGrainCore.Engine(s)=="NATIVE"&&
            WantsGpu(s)&&Get(s,"FG_LUT_PATH")!=""&&Get(s,"FG_LUT_STRENGTH")!="0";}
        private static bool PictureEligible(MediaProbeInfo m)
        {
            return m!=null&&m.HasVideo&&!m.IsHdr&&!m.IsInterlaced&&Known(m.FieldOrder,"progressive")&&
                (Known(m.ColorRange,"tv")||m.ColorRange=="pc")&&
                // RL-R01f: P010 conversion preserves full-range legacy 420 and SAR.
                // A contradictory explicit TV tag on yuvj420p keeps the original LUT path.
                (m.PixelFormat=="yuv420p"||m.PixelFormat=="yuv420p10le"||m.PixelFormat=="nv12"||m.PixelFormat=="p010le"||
                 (m.PixelFormat=="yuvj420p"&&RangeCode(m)=="pc"))&&
                m.Width>=8&&m.Height>=8&&((m.Width|m.Height)&1)==0;
        }
        internal static bool RouteEligible(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s)
        {
            // RL-R01g: the Plate blend consumes P010 from either validated LUT range.
            return (MediaEligible(m)||(!SharedGrainCore.IsEnabled(s)&&Standalone601MediaEligible(m))||Source601PlateLutEligible(m,s))&&OrdinaryRouteEligible(c,s);
        }
        // A13: only the existing standalone GPU Normalized route receives the CUDA tail.
        internal static bool StandaloneTransportEligible(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s)
        {
            return !SharedGrainCore.IsEnabled(s)&&WantsGpu(s)&&RouteEligible(m,c,s);
        }
        // R25: the verified HDR->SDR workfile and SDR AI NUT define the picture domain.
        // Do not qualify the LUT using the original HDR CICP or original bit depth.
        internal static bool HdrSdrAiTransportEligible(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s)
        {
            return m!=null&&m.HasVideo&&m.IsHdr&&!m.IsInterlaced&&m.Width>=8&&m.Height>=8&&((m.Width|m.Height)&1)==0&&
                HdrColorProcessingCore.NvencToSdr(m,s)&&NvencInterpolationCore.Enabled(s)&&Get(s,"FG_INTERPOLATION_ENGINE")=="NVENC_AI"&&
                !SharedGrainCore.IsEnabled(s)&&WantsGpu(s)&&Get(s,"FG_LUT_PATH")!=""&&Get(s,"FG_LUT_STRENGTH")!="0"&&
                OrdinaryBaseEligibleCore(c,s,false,false,false,true);
        }
        // R26: same SDR AI picture domain, with the existing native Plate blend before CUDA.
        internal static bool HdrSdrAiPlateTransportEligible(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s)
        {
            return m!=null&&m.HasVideo&&m.IsHdr&&!m.IsInterlaced&&m.Width>=8&&m.Height>=8&&((m.Width|m.Height)&1)==0&&
                HdrColorProcessingCore.NvencToSdr(m,s)&&NvencInterpolationCore.Enabled(s)&&Get(s,"FG_INTERPOLATION_ENGINE")=="NVENC_AI"&&
                SharedGrainCore.IsEnabled(s)&&SharedGrainCore.Engine(s)=="NATIVE"&&PixelGrainStrengthCore.Read(s)==100&&
                File.Exists(Get(s,"FG_HEVC_GRAIN_PATH"))&&WantsGpu(s)&&Get(s,"FG_LUT_PATH")!=""&&Get(s,"FG_LUT_STRENGTH")!="0"&&
                OrdinaryBaseEligibleCore(c,s,false,false,false,true);
        }
        // R27: the only added effect is the qualified S4 region compositor.
        internal static bool HdrSdrAiPlateExpandTransportEligible(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s)
        {
            int thickness;
            if(!FilmBorderExpandCanvasCore.TryParseThickness(Get(s,"FG_FILM_BORDER_EXPAND_PX"),out thickness)||thickness<=0||
                Get(s,"FG_FILM_BORDER_MODE")==""||Get(s,"FG_FILM_BORDER_MODE")=="OFF"||
                !FilmBorderEncodingCore.HdrSdrAiPlateExpandPicture(m,s,true,true))return false;
            var picture=new Dictionary<string,string>(s,StringComparer.OrdinalIgnoreCase);
            picture["FG_FILM_BORDER_MODE"]="OFF";
            return HdrSdrAiPlateTransportEligible(m,c,picture);
        }
        // RL-R01a: without LUT, the existing Plate blend already supplies P010.
        // Transport changes only the final GPU->CPU boundary, not color conversion.
        // RL-R01b: SAR is carried by the existing graph, not a transport prerequisite.
        // Retain the measured transport capability and source format constraints.
        internal static bool PlateTransportEligible(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s)
        {
            if(!SharedGrainCore.IsEnabled(s)||SharedGrainCore.Engine(s)!="NATIVE"||
                !OrdinaryRouteEligible(c,s))return false;
            if(!string.IsNullOrEmpty(Get(s,"FG_LUT_PATH"))){
                if(!MediaEligible(m)){
                    string sourceCube;
                    return Source601PlateLutEligible(m,s)&&TryCanonicalCube(Get(s,"FG_LUT_PATH"),100,out sourceCube);
                }
                if(RangeCode(m)=="tv")return true;
                // PC combined route only claims direct when the GPU LUT can actually be used.
                string canonical;
                return WantsGpu(s)&&TryCanonicalCube(Get(s,"FG_LUT_PATH"),100,out canonical);
            }
            return m!=null&&m.HasVideo&&!m.IsHdr&&!m.IsInterlaced&&Known(m.FieldOrder,"progressive")&&
                (m.PixelFormat=="yuv420p"||m.PixelFormat=="yuvj420p"||m.PixelFormat=="yuv420p10le"||m.PixelFormat=="nv12"||m.PixelFormat=="p010le")&&
                m.Width>=8&&m.Height>=8&&((m.Width|m.Height)&1)==0;
        }
        // A08d: preserve the existing ordinary AUTO cadence before the Plate upload.
        private static bool AutoPlateCadenceEligible(MediaProbeInfo m,IDictionary<string,string> s)
        {
            string target,filter,suffix;
            return m!=null&&Get(s,"FG_FPS_MODE")=="AUTO"&&NativeHevcCore.TryResolveAutoFps(m.AvgFrameRate,out target,out filter,out suffix);
        }
        internal static bool AutoPlateTransportEligible(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s)
        {
            return MediaEligible(m)&&AutoPlateCadenceEligible(m,s)&&SharedGrainCore.IsEnabled(s)&&
                SharedGrainCore.Engine(s)=="NATIVE"&&Get(s,"FG_LUT_PATH")==""&&Get(s,"FG_SVP_INTERPOLATE")!="1"&&
                OrdinaryBaseEligibleCore(c,s,false,false,false,true);
        }
        // A08e: AUTO cadence must be applied before the existing normalized GPU LUT.
        internal static bool AutoGpuPlateLutEligible(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s)
        {
            return MediaEligible(m)&&AutoPlateCadenceEligible(m,s)&&SharedGrainCore.IsEnabled(s)&&
                SharedGrainCore.Engine(s)=="NATIVE"&&Get(s,"FG_LUT_PATH")!=""&&Get(s,"FG_LUT_STRENGTH")!="0"&&
                WantsGpu(s)&&Get(s,"FG_SVP_INTERPOLATE")!="1"&&OrdinaryBaseEligibleCore(c,s,false,false,false,true);
        }
        internal static bool AutoGpuPlateLutHintEligible(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s)
        {
            string canonical;
            return AutoGpuPlateLutEligible(m,c,s)&&TryCanonicalCube(Get(s,"FG_LUT_PATH"),100,out canonical);
        }
        // A08a/b/c: keep existing Resize/Crop algorithms; optimize only the Plate output boundary.
        internal static bool ResizePlateTransportEligible(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s,CinematicFramePlan frame,ResizePlan resize,bool gpuLut=false,bool composedGrade=false,bool hdrToSdr=false,bool hdrColorTail=false)
        {
            // Only allow a real crop already consumed by Resize before the Plate blend.
            // Never admit a remaining frame filter or cinematic bars.
            bool preparedCrop=frame!=null&&resize!=null&&resize.Enabled&&
                Get(s,"FG_CINEMATIC_FRAME")=="1"&&Get(s,"FG_FRAME_MODE")=="CROP"&&
                Get(s,"FG_CINEMATIC_BARS")!="1"&&!frame.CinematicBars&&frame.Filter.Length==0&&
                (resize.Prefix.StartsWith("crop=",StringComparison.Ordinal)||resize.Prefix.IndexOf(",crop=",StringComparison.Ordinal)>=0);
            return (hdrToSdr?m!=null&&m.IsHdr:MediaEligible(m))&&frame!=null&&resize!=null&&resize.Enabled&&(resize.Algorithm=="LANCZOS"||resize.Algorithm=="EWA_SHARP"||resize.Algorithm=="EWA_SHARP_HQ")&&
                resize.Width>=8&&resize.Height>=8&&((resize.Width|resize.Height)&1)==0&&
                frame.Filter.Length==0&&
                SharedGrainCore.IsEnabled(s)&&SharedGrainCore.Engine(s)=="NATIVE"&&
                ((hdrToSdr&&hdrColorTail)||composedGrade||(gpuLut?Get(s,"FG_LUT_PATH")!=""&&Get(s,"FG_LUT_STRENGTH")!="0"&&WantsGpu(s):Get(s,"FG_LUT_PATH")==""))&&Get(s,"FG_SVP_INTERPOLATE")!="1"&&
                OrdinaryBaseEligibleCore(c,s,false,true,preparedCrop,AutoPlateCadenceEligible(m,s),composedGrade||(hdrToSdr&&hdrColorTail));
        }
        internal static bool ResizeGpuPlateLutHintEligible(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s,CinematicFramePlan frame,ResizePlan resize)
        {
            string canonical;
            return ResizePlateTransportEligible(m,c,s,frame,resize,true)&&TryCanonicalCube(Get(s,"FG_LUT_PATH"),100,out canonical);
        }
        // A08g: the bridge composes active grade and base LUT into a single SDR cube.
        // GUI predicts from the recipe; production also requires the composed cube and canonical validation.
        internal static bool GradePlateLutEligible(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s,CinematicFramePlan frame,ResizePlan resize,bool prepared)
        {
            if(!MediaEligible(m)||frame==null||resize==null||frame.Filter.Length!=0||
                !SharedGrainCore.IsEnabled(s)||SharedGrainCore.Engine(s)!="NATIVE"||!WantsGpu(s)||
                Get(s,"FG_SVP_INTERPOLATE")=="1"||!ColorGrade.Parse(Get(s,ColorGrade.StateKey)).IsActive)return false;
            if(prepared!=s.ContainsKey(ColorGradeCore.OriginalLutKey))return false;
            if(prepared&&(Get(s,"FG_LUT_PATH")==""||Get(s,"FG_LUT_STRENGTH")!="100"||Get(s,"FG_COLOR_ENABLED")=="1"))return false;
            if(!prepared&&Get(s,"FG_LUT_PATH")!=""&&Get(s,"FG_LUT_STRENGTH")!="0"&&!File.Exists(Get(s,"FG_LUT_PATH")))return false;
            return resize.Enabled?ResizePlateTransportEligible(m,c,s,frame,resize,true,true):
                OrdinaryBaseEligibleCore(c,s,false,false,false,AutoPlateCadenceEligible(m,s),true);
        }
        // A14a: the CPU tone mapper has already produced P010 BT.709 TV.
        // Preserve all preceding filters and allow only the ordinary Plate transport.
        internal static bool HdrPlainPlateTailEligible(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s,CinematicFramePlan frame,ResizePlan resize)
        {
            if(m==null||!m.HasVideo||!m.IsHdr||m.IsInterlaced||m.Width<8||m.Height<8||((m.Width|m.Height)&1)!=0||
                frame==null||resize==null||frame.Filter.Length!=0||
                !SharedGrainCore.IsEnabled(s)||SharedGrainCore.Engine(s)!="NATIVE"||
                Get(s,"FG_LUT_PATH")!=""||Get(s,"FG_SVP_INTERPOLATE")=="1")return false;
            return resize.Enabled?ResizePlateTransportEligible(m,c,s,frame,resize,hdrToSdr:true):
                OrdinaryBaseEligibleCore(c,s,false,false,false,AutoPlateCadenceEligible(m,s));
        }
        // A08i: color processing stays on its existing software-frame route.
        // CPU/GPU LUT preference does not change the independent Plate transport.
        internal static bool HdrColorPlateTailEligible(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s,CinematicFramePlan frame,ResizePlan resize)
        {
            if(m==null||!m.IsHdr||frame==null||resize==null||frame.Filter.Length!=0||
                !SharedGrainCore.IsEnabled(s)||SharedGrainCore.Engine(s)!="NATIVE"||
                Get(s,"FG_SVP_INTERPOLATE")=="1")return false;
            bool lut=Get(s,"FG_LUT_PATH")!=""&&Get(s,"FG_LUT_STRENGTH")!="0";
            if(lut&&!File.Exists(Get(s,"FG_LUT_PATH")))return false;
            if(!lut&&Get(s,"FG_COLOR_ENABLED")!="1"&&!ColorGrade.Parse(Get(s,ColorGrade.StateKey)).IsActive)return false;
            return resize.Enabled?ResizePlateTransportEligible(m,c,s,frame,resize,hdrToSdr:true,hdrColorTail:true):
                OrdinaryBaseEligibleCore(c,s,false,false,false,AutoPlateCadenceEligible(m,s),true);
        }
        // A08j: tone mapping already produced canonical BT.709 TV, regardless of HDR source range.
        internal static MediaProbeInfo HdrSdrLutMedia()
        {
            return new MediaProbeInfo {HasVideo=true,ColorRange="tv",ColorSpace="bt709",ColorPrimaries="bt709",
                ColorTransfer="bt709",PixelFormat="yuv420p10le",FieldOrder="progressive"};
        }
        internal static bool HdrGpuPlateLutEligible(MediaProbeInfo m,HardwareCapabilitySnapshot c,IDictionary<string,string> s,CinematicFramePlan frame,ResizePlan resize,bool prepared)
        {
            if(!HdrColorPlateTailEligible(m,c,s,frame,resize)||!WantsGpu(s))return false;
            bool grade=ColorGrade.Parse(Get(s,ColorGrade.StateKey)).IsActive;
            bool composed=s.ContainsKey(ColorGradeCore.OriginalLutKey);
            string path=Get(s,"FG_LUT_PATH"),strength=Get(s,"FG_LUT_STRENGTH");
            if(grade){
                if(prepared!=composed)return false;
                if(prepared&&(path==""||strength!="100"||Get(s,"FG_COLOR_ENABLED")=="1"))return false;
                // The real bridge produces the cube; the production graph still validates it.
                return true;
            }
            if(composed||Get(s,"FG_COLOR_ENABLED")=="1"||path==""||strength=="0")return false;
            string canonical;
            return prepared||TryCanonicalCube(path,100,out canonical);
        }
        internal static bool OrdinaryRouteEligible(HardwareCapabilitySnapshot c,IDictionary<string,string> s)
        {
            return Get(s,"FG_SVP_INTERPOLATE")!="1"&&OrdinaryBaseEligible(c,s);
        }
        internal static bool OrdinaryBaseEligible(HardwareCapabilitySnapshot c,IDictionary<string,string> s)
        { return OrdinaryBaseEligibleCore(c,s,false); }
        internal static bool FrucBaseEligible(HardwareCapabilitySnapshot c,IDictionary<string,string> s)
        { return OrdinaryBaseEligibleCore(c,s,true); }
        // A09a: FRUC keeps its own cadence and existing Resize/Crop software boundaries.
        internal static bool FrucResizeBaseEligible(HardwareCapabilitySnapshot c,IDictionary<string,string> s,CinematicFramePlan frame,ResizePlan resize)
        { return FrucResizeBaseEligibleCore(c,s,frame,resize,false); }
        internal static bool FrucHdrColorBaseEligible(HardwareCapabilitySnapshot c,IDictionary<string,string> s,CinematicFramePlan frame,ResizePlan resize)
        {
            return c!=null&&c.VulkanP010CudaHevcAvailable&&frame!=null&&resize!=null&&frame.Filter.Length==0&&
                (resize.Enabled?FrucResizeBaseEligibleCore(c,s,frame,resize,true):OrdinaryBaseEligibleCore(c,s,true,false,false,false,true));
        }
        private static bool FrucResizeBaseEligibleCore(HardwareCapabilitySnapshot c,IDictionary<string,string> s,CinematicFramePlan frame,ResizePlan resize,bool allowColor)
        {
            bool preparedCrop=frame!=null&&resize!=null&&resize.Enabled&&
                Get(s,"FG_CINEMATIC_FRAME")=="1"&&Get(s,"FG_FRAME_MODE")=="CROP"&&
                Get(s,"FG_CINEMATIC_BARS")!="1"&&!frame.CinematicBars&&frame.Filter.Length==0&&
                (resize.Prefix.StartsWith("crop=",StringComparison.Ordinal)||resize.Prefix.IndexOf(",crop=",StringComparison.Ordinal)>=0);
            return c!=null&&c.VulkanP010CudaHevcAvailable&&frame!=null&&resize!=null&&resize.Enabled&&
                (resize.Algorithm=="LANCZOS"||resize.Algorithm=="EWA_SHARP"||resize.Algorithm=="EWA_SHARP_HQ")&&
                resize.Width>=8&&resize.Height>=8&&((resize.Width|resize.Height)&1)==0&&frame.Filter.Length==0&&
                OrdinaryBaseEligibleCore(c,s,true,true,preparedCrop,false,allowColor);
        }
        private static bool OrdinaryBaseEligibleCore(HardwareCapabilitySnapshot c,IDictionary<string,string> s,bool frucOwnsFps,bool allowResize=false,bool allowPreparedCrop=false,bool allowAutoPlate=false,bool allowComposedGrade=false)
        {
            if(c==null||!c.Ready||!c.HevcAvailable||
                string.IsNullOrEmpty(c.GpuName)||!c.GpuName.StartsWith("NVIDIA ",StringComparison.OrdinalIgnoreCase)||
                (!frucOwnsFps&&!c.VulkanP010CudaHevcAvailable)||Get(s,"FG_MODE")!="HEVC")return false;
            string fps=Get(s,"FG_FPS_MODE"),border=Get(s,"FG_FILM_BORDER_MODE");
            return Get(s,"FG_GPU_DECODE")!="1"&&Get(s,"FG_HWD_BACKEND")==""&&
                (fps=="SOURCE"||fps=="KEEP"||((frucOwnsFps||allowAutoPlate)&&fps=="AUTO"))&&
                (!SharedGrainCore.IsEnabled(s)||SharedGrainCore.Engine(s)=="NATIVE")&&
                !PreprocessingCore.Enabled(s)&&(allowResize||!ResizeCore.Enabled(s))&&(allowPreparedCrop||Get(s,"FG_CINEMATIC_FRAME")!="1")&&
                Get(s,"FG_SUBTITLE")!="1"&&(border==""||border=="OFF")&&
                (allowComposedGrade||(Get(s,"FG_COLOR_ENABLED")!="1"&&Get(s,ColorGradeCore.OriginalLutKey)==""&&!ColorGrade.Parse(Get(s,ColorGrade.StateKey)).IsActive));
        }
        private static bool ValueIs(string text,double expected)
        {double n;return double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out n)&&n==expected;}
        // Canonical [0,1] standalone 3D table; same node mixing as M9K4. Do not clip unsupported LUTs.
        internal static bool TryCanonicalCube(string path,int percent,out string text)
        {
            return ReadCanonicalCube(path,percent,true,out text);
        }
        internal static bool IsCanonicalCube(string path)
        {
            string unused;
            return ReadCanonicalCube(path,100,false,out unused);
        }
        private static bool ReadCanonicalCube(string path,int percent,bool writeNodes,out string text)
        {
            text="";if(percent<1||percent>100||string.IsNullOrEmpty(path)||!File.Exists(path)||new FileInfo(path).Length>32L*1024*1024)return false;
            int size=0,index=0;var headers=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var nodes=writeNodes?new StringBuilder():null;double a=percent/100.0;
            foreach(string line in File.ReadLines(path)){
                string[] p=line.Split('#')[0].Trim().Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                if(p.Length==0)continue;string key=p[0].ToUpperInvariant();
                if(key=="TITLE")continue;
                if(key=="LUT_3D_SIZE"||key=="DOMAIN_MIN"||key=="DOMAIN_MAX"||key=="LUT_3D_INPUT_RANGE"){
                    if(index!=0||!headers.Add(key))return false;
                    if(key=="LUT_3D_SIZE"){
                        if(p.Length!=2||!int.TryParse(p[1],NumberStyles.None,CultureInfo.InvariantCulture,out size)||size<2||size>65)return false;
                    }else if(key=="LUT_3D_INPUT_RANGE"){
                        if(p.Length!=3||!ValueIs(p[1],0)||!ValueIs(p[2],1)||headers.Contains("DOMAIN_MIN")||headers.Contains("DOMAIN_MAX"))return false;
                    }else{
                        if(p.Length!=4||headers.Contains("LUT_3D_INPUT_RANGE"))return false;
                        for(int c=1;c<4;c++)if(!ValueIs(p[c],key=="DOMAIN_MIN"?0:1))return false;
                    }
                    continue;
                }
                if(size==0||p.Length!=3||index>=size*size*size)return false;
                int[] cell=writeNodes?new[]{index%size,index/size%size,index/(size*size)}:null;
                for(int c=0;c<3;c++){
                    double v;if(!double.TryParse(p[c],NumberStyles.Float,CultureInfo.InvariantCulture,out v)||double.IsNaN(v)||double.IsInfinity(v)||v<0||v>1)return false;
                    if(writeNodes) {
                        if(c>0)nodes.Append(' ');
                        nodes.Append(((1-a)*cell[c]/(size-1)+a*v).ToString("F10",CultureInfo.InvariantCulture));
                    }
                }
                if(writeNodes)nodes.Append('\n');
                index++;
            }
            if(size==0||index!=size*size*size)return false;
            if(writeNodes)text="LUT_3D_SIZE "+size.ToString(CultureInfo.InvariantCulture)+"\n"+nodes.ToString();
            return true;
        }
        internal static string RangeCode(MediaProbeInfo m) { return m!=null&&(m.ColorRange=="pc"||(Missing(m.ColorRange)&&(m.PixelFormat??"").StartsWith("yuvj",StringComparison.Ordinal)))?"pc":"tv"; }
        private static MediaProbeInfo LutSignal(MediaProbeInfo m)
        {
            if(FilmBorderEncodingCore.ExpandSdr601ColorEligible(m))return FilmBorderEncodingCore.ExpandSourceSignal(m);
            return new MediaProbeInfo{ColorRange=RangeCode(m),ColorSpace="bt709",ColorPrimaries="bt709",ColorTransfer="bt709"};
        }
        internal static string SignalFor(MediaProbeInfo m)
        {
            var signal=LutSignal(m);
            return "setparams=range="+(signal.ColorRange=="pc"?"full":"limited")+":color_primaries="+signal.ColorPrimaries+
                ":color_trc="+signal.ColorTransfer+":colorspace="+signal.ColorSpace;
        }
        internal static string DisplayRgbFilter(MediaProbeInfo m)
        {
            if(FilmBorderEncodingCore.ExpandSdr601ColorEligible(m)){
                // Same source-to-BT.709 display conversion as the existing SDR preview;
                // do not convert or relabel the encoded picture.
                var signal=LutSignal(m);
                return "zscale=rangein="+signal.ColorRange+":range=limited:matrixin="+signal.ColorSpace+
                    ":matrix=709:primariesin="+signal.ColorPrimaries+":primaries=709:transferin="+signal.ColorTransfer+
                    ":transfer=709,format=yuv420p10le,scale=in_color_matrix=bt709:in_range=tv:out_range=pc,format=rgb24";
            }
            return "scale=in_color_matrix=bt709:in_range="+RangeCode(m)+":out_range=pc,format=rgb24";
        }
        internal static string[] OutputColorArgs(MediaProbeInfo m)
        {
            var signal=LutSignal(m);
            return new[]{"-color_range",signal.ColorRange,"-color_primaries",signal.ColorPrimaries,"-color_trc",signal.ColorTransfer,"-colorspace",signal.ColorSpace};
        }
        internal static string NormalizedFilter(string simpleName,MediaProbeInfo m)
        {
            string signal=SignalFor(m);
            return NormalizedFilterForSignal(simpleName,LutSignal(m),
                (HasDefaults(m)||FilmBorderEncodingCore.ExpandSdr601ColorEligible(m))?signal+",":"",","+signal+",setpts=PTS-STARTPTS");
        }
        internal static string NormalizedHdrFilter(string simpleName,string transfer,string range)
        {
            if(transfer!="smpte2084"&&transfer!="arib-std-b67")
                throw new ArgumentException("HDR LUT requires PQ or HLG.","transfer");
            if(range!="tv"&&range!="pc")throw new ArgumentException("HDR LUT requires an explicit range.","range");
            string signal="setparams=range="+(range=="pc"?"full":"limited")+":color_primaries=bt2020:color_trc="+transfer+":colorspace=bt2020nc";
            return NormalizedFilterForSignal(simpleName,new MediaProbeInfo {ColorRange=range,ColorSpace="bt2020nc",
                ColorPrimaries="bt2020",ColorTransfer=transfer},signal+",","");
        }
        private static string NormalizedFilterForSignal(string simpleName,MediaProbeInfo signal,string prefix,string pictureSuffix)
        {
            if(string.IsNullOrEmpty(simpleName)||simpleName.IndexOfAny(new[]{'\\','/',':','\'','[',']',',',';','\r','\n'})>=0)
                throw new ArgumentException("G04c requires a staged relative CUBE name.");
            return prefix+"format=p010le"+pictureSuffix+",hwupload,libplacebo=lut="+simpleName+
                ":lut_type=normalized:format=p010le:colorspace="+signal.ColorSpace+":range="+(signal.ColorRange=="pc"?"full":"limited")+
                ":color_primaries="+signal.ColorPrimaries+":color_trc="+signal.ColorTransfer+":peak_detect=0:dithering=none";
        }
        internal static string PlateDirectGraph(string graph)
        {
            const string tail=",hwdownload,format=p010le,format=p010le[vout]";
            if(!graph.EndsWith(tail,StringComparison.Ordinal))throw new InvalidOperationException("G04c unexpected Plate graph tail.");
            return graph.Substring(0,graph.Length-tail.Length)+Direct+"[vout]";
        }
    }

    // Phase 3.7.4: existing LUT record and preview path rules without WinForms.
    internal static class LutCatalogCore
    {
        private static string JsonString(IDictionary<string, object> row, string key)
        {
            object value;
            if (!row.TryGetValue(key, out value) || value == null) return "";
            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        }

        private static IEnumerable<object> EnumerateJsonRows(object parsed)
        {
            if (parsed == null) yield break;
            object[] array = parsed as object[];
            if (array != null)
            {
                foreach (object item in array) yield return item;
                yield break;
            }
            ArrayList list = parsed as ArrayList;
            if (list != null)
            {
                foreach (object item in list) yield return item;
                yield break;
            }
            if (parsed is IDictionary<string, object> || parsed is string)
            {
                yield return parsed;
            }
        }

        internal static List<LutChoice> ReadLutRecordList(string jsonPath, string lutRoot)
        {
            List<LutChoice> result = new List<LutChoice>();
            if (!File.Exists(jsonPath)) return result;
            {
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                object parsed = serializer.DeserializeObject(File.ReadAllText(jsonPath, Encoding.UTF8));
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (object item in EnumerateJsonRows(parsed))
                {
                    string path = item as string;
                    IDictionary<string, object> row = item as IDictionary<string, object>;
                    if (path == null && row != null) path = JsonString(row, "LutPath");
                    if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) continue;
                    if (!string.Equals(Path.GetExtension(path), ".cube", StringComparison.OrdinalIgnoreCase)) continue;
                    string full = Path.GetFullPath(path);
                    if (!seen.Add(full)) continue;
                    result.Add(new LutChoice(GetLutDisplayName(full, lutRoot, ""), full));
                    if (result.Count >= 25) break;
                }
            }
            return result;
        }

        internal static string GetLutDisplayName(string path, string lutRoot, string emptyText)
        {
            if (string.IsNullOrEmpty(path)) return emptyText;
            try
            {
                string rootFull = Path.GetFullPath(lutRoot).TrimEnd('\\') + "\\";
                string pathFull = Path.GetFullPath(path);
                if (pathFull.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
                    return pathFull.Substring(rootFull.Length);
            }
            catch { }
            return Path.GetFileName(path);
        }

        internal static string GetLutPreviewPath(string lutPath, string lutRoot, string lutPreviewRoot)
        {
            string expected = GetExpectedLutPreview(lutPath, lutRoot, lutPreviewRoot);
            if (!string.IsNullOrEmpty(expected) && File.Exists(expected)) return expected;

            string indexPath = Path.Combine(lutPreviewRoot, "_LUT_GALLERY_INDEX.json");
            if (!File.Exists(indexPath)) return "";
            try
            {
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                object parsed = serializer.DeserializeObject(File.ReadAllText(indexPath, Encoding.UTF8));
                string targetFull = Path.GetFullPath(lutPath);
                foreach (object item in EnumerateJsonRows(parsed))
                {
                    IDictionary<string, object> row = item as IDictionary<string, object>;
                    if (row == null) continue;
                    string indexedLut = JsonString(row, "LutPath");
                    string relative = JsonString(row, "Relative");
                    string candidate = indexedLut;
                    if ((!string.IsNullOrEmpty(candidate) && !File.Exists(candidate)) && !string.IsNullOrEmpty(relative) && !relative.StartsWith("..\\", StringComparison.Ordinal))
                        candidate = Path.Combine(lutRoot, relative);
                    bool match = false;
                    try { match = !string.IsNullOrEmpty(candidate) && string.Equals(Path.GetFullPath(candidate), targetFull, StringComparison.OrdinalIgnoreCase); }
                    catch { }
                    if (!match) continue;
                    string preview = JsonString(row, "PreviewPath");
                    if (!string.IsNullOrEmpty(preview) && File.Exists(preview)) return preview;
                }
            }
            catch { }
            return "";
        }

        private static string GetExpectedLutPreview(string lutPath, string lutRoot, string lutPreviewRoot)
        {
            if (string.IsNullOrEmpty(lutPath)) return "";
            try
            {
                string rootFull = Path.GetFullPath(lutRoot);
                string childFull = Path.GetFullPath(lutPath);
                Uri rootUri = new Uri(rootFull.TrimEnd('\\') + "\\");
                Uri childUri = new Uri(childFull);
                string relative = Uri.UnescapeDataString(rootUri.MakeRelativeUri(childUri).ToString()).Replace('/', '\\');
                string relativeDirectory;
                if (relative.StartsWith("..\\", StringComparison.Ordinal))
                    relativeDirectory = Path.Combine("_JUNCTIONS", new FileInfo(childFull).Directory.Name);
                else
                    relativeDirectory = Path.GetDirectoryName(relative);
                string outputDir = string.IsNullOrEmpty(relativeDirectory) || relativeDirectory == "." ? lutPreviewRoot : Path.Combine(lutPreviewRoot, relativeDirectory);
                return Path.Combine(outputDir, Path.GetFileNameWithoutExtension(childFull) + "_preview.jpg");
            }
            catch { return ""; }
        }

    }
}
