using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace FilmGrainStudioPreview
{
    internal static class SharedInterpolationBypassCore
    {
        // PQ and HLG share the validated high-depth 4:2:0 path.
        internal static bool SupportsHighDepthSvpHdr(MediaProbeInfo info)
        {
            return info != null && info.IsHdr && !info.IsInterlaced &&
                (info.PixelFormat == "yuv420p10le" || (info.PixelFormat=="yuv420p12le" &&
                    (info.ColorRange=="pc" || info.ColorRange=="tv"))) && info.ColorPrimaries == "bt2020" &&
                (info.ColorTransfer == "smpte2084" || info.ColorTransfer == "arib-std-b67") &&
                info.ColorSpace == "bt2020nc";
        }
        internal static bool AutoHdrSvpReady(MediaProbeInfo info, IDictionary<string,string> state)
        {
            if (!SupportsHighDepthSvpHdr(info) || state == null) return false;
            string enabled, engine;
            state.TryGetValue("FG_SVP_INTERPOLATE", out enabled);
            state.TryGetValue("FG_INTERPOLATION_ENGINE", out engine);
            return enabled == "1" && (string.IsNullOrEmpty(engine) ||
                string.Equals(engine, "SVP", StringComparison.OrdinalIgnoreCase)||engine==MvuBackendCore.Engine);
        }

        private static string Get(IDictionary<string,string> state, string key)
        { string value; return state.TryGetValue(key, out value) ? value ?? "" : ""; }

        internal static bool BypassesInterlacedInput(MediaProbeInfo info, IDictionary<string,string> state)
        {
            return info != null && info.IsInterlaced && state != null && Get(state,"FG_SVP_INTERPOLATE") == "1" && !RifeHevcCore.Selected(state);
        }

        private static bool AutoSvpPreservesHdr(MediaProbeInfo info, IDictionary<string,string> state)
        {
            string mode = Get(state,"FG_MODE").ToUpperInvariant();
            return AutoHdrSvpReady(info,state) && mode != "H264" && mode != "X264" &&
                SharedGrainCore.Engine(state) != "FGSIM";
        }

        internal static string SdrFallbackReason(MediaProbeInfo info, IDictionary<string,string> state)
        {
            if(info == null || !info.IsHdr || state == null) return "";
            string mode=Get(state,"FG_MODE").ToUpperInvariant();
            if(mode=="H264" || mode=="X264") return "8-bit H.264/x264 输出不保留 HDR";
            if((mode=="SVT" || mode=="X265") && SharedGrainCore.IsEnabled(state) && SharedGrainCore.Engine(state)=="FGSIM")
                return "CPU FGSIM 当前使用 SDR 路线";
            if(Get(state,"FG_SVP_INTERPOLATE")!="1") return "";
            string engine=Get(state,"FG_INTERPOLATION_ENGINE").ToUpperInvariant();
            if(engine=="NVENC_AI" && NvencInterpolationCore.Hdr10Eligible(info,state)) return "";
            if(engine=="NVENC_FRUC" || engine=="NVENC_AI") return "NVEncC 插帧使用 SDR 路线";
            if((engine=="SVP" || engine==""||engine==MvuBackendCore.Engine) && !SupportsHighDepthSvpHdr(info))
                return "此 HDR 采样/传递格式未接入 "+EchoBackendCore.ProducerLabel(state)+" 高位深路线";
            return "";
        }

        // All interpolation engines bypass interlaced fields; explicit HDR preservation never silently changes to SDR.
        internal static bool TryResolve(MediaProbeInfo info, IDictionary<string,string> state,
            out IDictionary<string,string> normalized, out string notice, out string reason)
        {
            normalized = null; notice = ""; reason = "";
            if (info == null || state == null) return true;
            var echoNormalized=MvuBackendCore.NormalizeState(EchoBackendCore.NormalizeState(state));
            if(!object.ReferenceEquals(echoNormalized,state)){normalized=echoNormalized;state=echoNormalized;}
            string enabled=Get(state,"FG_SVP_INTERPOLATE"),engine=Get(state,"FG_INTERPOLATION_ENGINE");
            string policy=Get(state,"FG_HDR_POLICY");
            if(BypassesInterlacedInput(info,state))
            {
                string bypassEngine=EchoBackendCore.Enabled(state)||MvuBackendCore.Enabled(state)?EchoBackendCore.ProducerLabel(state):(engine=="SVP" || engine=="" ? "OpenSVPFlow" : engine);
                normalized=new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);
                normalized["FG_SVP_INTERPOLATE"]="0";
                normalized["FG_FPS_MODE"]="AUTO";
                normalized["FG_DEINTERLACE"]="AUTO";
                notice="[Native .NET] " + bypassEngine +
                    " 已绕过：隔行输入改用所选反交错算法的 2x 场率输出；不会向插帧器传递交错帧。";
                state=normalized;
                enabled="0";
            }
            string fallback=SdrFallbackReason(info,state);
            if(string.Equals(policy,"PRESERVE",StringComparison.OrdinalIgnoreCase) && fallback.Length>0)
            {
                normalized=null;
                reason="无法保持 HDR："+fallback+"；请选择 AUTO/转 SDR，或更改处理组合。 / Cannot preserve HDR; select AUTO/SDR or change processing.";
                return false;
            }
            if(enabled!="1" || (engine!="" && !string.Equals(engine,"SVP",StringComparison.OrdinalIgnoreCase)))return true;
            if (info.IsHdr && !info.IsInterlaced &&
                (string.Equals(policy,"PRESERVE",StringComparison.OrdinalIgnoreCase) ||
                 (string.Equals(policy,"AUTO",StringComparison.OrdinalIgnoreCase) && AutoSvpPreservesHdr(info,state))))
            {
                string backend;
                if(!state.TryGetValue("FG_SVP_HDR_BACKEND",out backend)||string.IsNullOrEmpty(backend))backend="GPU16";
                if(backend!="GPU16" && backend!="CPU10")
                {reason="OpenSVPFlow HDR10 renderer must be GPU16 or CPU10";return false;}
                bool input12=info.PixelFormat=="yuv420p12le";
                string depth=input12?"12":"";
                string range=input12?info.ColorRange:"";
                string transfer=input12?info.ColorTransfer:"";
                if(Get(state,"FG_SVP_HDR10")!="1" || Get(state,"FG_SVP_HDR_SOURCE_DEPTH")!=depth ||
                    Get(state,"FG_SVP_HDR12_RANGE")!=range || Get(state,"FG_SVP_HDR12_TRANSFER")!=transfer)
                {
                    if(normalized==null)normalized = new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);
                    normalized["FG_SVP_HDR10"]="1";
                    if(input12)
                    {
                        normalized["FG_SVP_HDR_SOURCE_DEPTH"]=depth;
                        normalized["FG_SVP_HDR12_RANGE"]=range;
                        normalized["FG_SVP_HDR12_TRANSFER"]=transfer;
                    }
                    else
                    {
                        normalized.Remove("FG_SVP_HDR_SOURCE_DEPTH");
                        normalized.Remove("FG_SVP_HDR12_RANGE");
                        normalized.Remove("FG_SVP_HDR12_TRANSFER");
                    }
                }
                bool echo=EchoBackendCore.Enabled(state);
                notice += (notice.Length>0?Environment.NewLine:"") + "[Native .NET] " + EchoBackendCore.ProducerLabel(state) + " " + (info.ColorTransfer == "arib-std-b67" ? "HLG experimental" : "HDR10") + ": " +
                    (MvuBackendCore.Enabled(state)?"native CPU motion processing + 10-bit transport; no SDR conversion.":echo ? "D3D11 GPU interpolation + 10-bit output; no SDR conversion." : "8-bit motion analysis + " + (backend == "CPU10" ? "10-bit CPU render" : "16-bit GPU render") + " + 10-bit output; no SDR conversion.");
                if(input12)notice += MvuBackendCore.Enabled(state)?" 12-bit motion processing -> P10 transport; intentional depth conversion.":echo ? " 12-bit "+range.ToUpperInvariant()+" input -> D3D11 processing -> P10 output; quantization to 10-bit is intentional." : " [RL-R02k] 12-bit "+range.ToUpperInvariant()+" input -> "+(backend=="CPU10"?"P10 before CPU10 render":"P16 GPU render without intermediate P10")+" -> P10 output; quantization to 10-bit is intentional.";
                return true;
            }
            return true;
        }
        internal static void Attach(BridgePreparedExecution prepared,string notice)
        {
            if (prepared == null || string.IsNullOrEmpty(notice)) return;
            prepared.ExecutionRequest.ExecutionNotice = (prepared.ExecutionRequest.ExecutionNotice ?? "") + Environment.NewLine + notice;
            if (prepared.ExecutionRequest.DirectStages != null && prepared.ExecutionRequest.DirectStages.Count > 0)
            {
                if (notice.IndexOf(" 已绕过：隔行输入", StringComparison.Ordinal) >= 0)
                    prepared.ExecutionRequest.DirectStages[0].StageText += " / 隔行源插帧已绕过";
                else if (notice.Contains("OccFGv3 HDR10:")||notice.Contains("OccFGv3 HLG experimental:"))
                    prepared.ExecutionRequest.DirectStages[0].StageText += notice.Contains("OccFGv3 HLG experimental:")?" / OccFGv3 HLG 已启用":" / OccFGv3 HDR10 已启用";
                else if (notice.IndexOf("EchoFG HDR10:", StringComparison.Ordinal) >= 0 ||
                         notice.IndexOf("EchoFG HLG experimental:", StringComparison.Ordinal) >= 0)
                    prepared.ExecutionRequest.DirectStages[0].StageText += notice.IndexOf("EchoFG HLG experimental:", StringComparison.Ordinal) >= 0
                        ? " / EchoFG HLG 已启用" : " / EchoFG HDR10 已启用";
                else if (notice.IndexOf("OpenSVPFlow HDR10:", StringComparison.Ordinal) >= 0 ||
                         notice.IndexOf("OpenSVPFlow HLG experimental:", StringComparison.Ordinal) >= 0)
                    prepared.ExecutionRequest.DirectStages[0].StageText += notice.IndexOf("HLG experimental", StringComparison.Ordinal) >= 0
                        ? " / OpenSVP HLG 实验已启用" : " / OpenSVP HDR10 已启用";
            }
        }
    }

    internal static class NativeRuntimeBoundaryCore
    {
        // The .NET application never delegates preparation failures to scripts.
        internal static bool MustStop(string reason) { return true; }
        internal static string FailureReason(string reason)
        { return string.IsNullOrWhiteSpace(reason)?"Native preparation failed without a diagnostic; task stopped.":reason; }
    }

    internal static class NativeExecutionPreparationCore
    {
        // Shared by single-file UI, queue and the local test harness. No compatibility backend.
        internal static bool TryPrepare(string appRoot,string input,MediaProbeInfo info,
            IDictionary<string,string> state,HardwareCapabilitySnapshot caps,bool noReencode,
            out BridgePreparedExecution prepared,out string reason)
        {
            if(state==null){prepared=null;reason="missing execution state";return false;}
            if(!noReencode&&QtgmcCore.Selected(state))
            {
                state=new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);
                state["FG_GPU_DECODE"]="0";
                if(QtgmcCore.Get(state,"FG_SVP_INTERPOLATE")=="1")state["FG_QTGMC_INTERPOLATION_BYPASS"]="1";
                state["FG_SVP_INTERPOLATE"]="0";
                state["FG_INTERPOLATION_ENGINE"]="";
            }
            if(RifeHevcCore.Selected(state))
            {
                var rifeTimer=System.Diagnostics.Stopwatch.StartNew();
                bool success=TryPrepareCore(appRoot,input,info,state,caps,noReencode,out prepared,out reason);
                if(success)prepared.ExecutionRequest.PreparationElapsed=rifeTimer.Elapsed;
                return success;
            }
            state=MvuBackendCore.NormalizeState(EchoBackendCore.NormalizeState(state));
            if(!noReencode&&info!=null&&!info.IsInterlaced&&EchoBackendCore.Enabled(state))
            {
                InterpolationFrameRate target;string rateError;
                string requestedRate;state.TryGetValue("FG_INTERPOLATION_TARGET_FPS",out requestedRate);
                if(!EchoBackendCore.TryTargetRate(info,requestedRate,out target,out rateError)){prepared=null;reason=rateError;return false;}
                // Freeze the exact rational before the shared SVP transport plan
                // resolves multipliers or a compressed preview is re-probed.
                state=new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);
                state["FG_INTERPOLATION_TARGET_FPS"]=target.Rational;
            }
            if(!noReencode&&info!=null&&!info.IsInterlaced&&SharedSvpCore.Selected(state))
            {
                // Keep the previous multiplier policy; freeze before preview re-probe.
                InterpolationFrameRate target;string requestedRate;
                state.TryGetValue("FG_INTERPOLATION_TARGET_FPS",out requestedRate);
                if(!InterpolationFrameRateCore.TryParse(requestedRate,info.AvgFrameRate,out target,out reason)){prepared=null;return false;}
                state=new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);
                state["FG_INTERPOLATION_TARGET_FPS"]=target.Rational;
            }
            var timer=System.Diagnostics.Stopwatch.StartNew();
            string previewFlag;state.TryGetValue("FG_ENCODE_PREVIEW",out previewFlag);
            if(!noReencode&&WorkshopTaskTable.Selected(state)&&previewFlag=="1"){
                prepared=null;reason="Workshop SVT full-source encoding only; preview encoding is not admitted.";return false;
            }
            string previewSeconds, previewStart;
            int seconds;
            double start;
            bool wholeSource = previewFlag == "1" && info != null &&
                state.TryGetValue("FG_PREVIEW_SECONDS", out previewSeconds) && int.TryParse(previewSeconds, out seconds) &&
                state.TryGetValue("FG_PREVIEW_START", out previewStart) && SharedEncodePreviewCore.TryParseStart(previewStart, out start) &&
                SharedEncodePreviewCore.UseWholeSource(info.Duration, seconds);
            if (wholeSource) previewFlag = "0";
            string requested;state.TryGetValue("FG_GPU_DECODE",out requested);
            bool planning=requested=="1"&&!noReencode&&previewFlag!="1"&&!NvencInterpolationCore.Enabled(state);
            var initialState=new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);
            if (wholeSource) initialState["FG_ENCODE_PREVIEW"] = "0";
            initialState.Remove("FG_HWD_PLAN");initialState.Remove("FG_HWD_BACKEND");initialState.Remove("FG_HWD_SOURCE");
            initialState.Remove("FG_S4_GPU_BORDER_ACTIVE");initialState.Remove("FG_S4_HWD_SOURCE_READY");
            if(planning)initialState["FG_HWD_PLAN"]=Guid.NewGuid().ToString("N");
            bool ok=TryPrepareCore(appRoot,input,info,initialState,caps,noReencode,out prepared,out reason);
            string decodeNotice=noReencode?"[HWD] effective=not-applicable reason=video stream copy":"";
            if(ok && !noReencode && previewFlag!="1") {
                IDictionary<string,string> selected;
                bool hardware=HardwareDecodeCore.Select(appRoot,input,prepared.ExecutionRequest,initialState,out selected,out decodeNotice);
                if(planning) {
                    BridgeExecutionCore.CleanupTemporaryFiles(prepared.ExecutionRequest);
                    if(!hardware)selected=initialState;
                    selected.Remove("FG_HWD_PLAN");
                    ok=TryPrepareCore(appRoot,input,info,selected,caps,noReencode,out prepared,out reason);
                }
            }
            if (ok && wholeSource)
                prepared.ExecutionRequest.ExecutionNotice = "[Preview] Source shorter than requested clip; encoding the whole source." +
                    Environment.NewLine + (prepared.ExecutionRequest.ExecutionNotice ?? "");
            if(ok && prepared!=null && decodeNotice.Length>0)prepared.ExecutionRequest.ExecutionNotice=(prepared.ExecutionRequest.ExecutionNotice??"")+Environment.NewLine+decodeNotice;
            if(ok && prepared!=null && prepared.ExecutionRequest!=null)
            {
                try {
                    SharedInputTimelineCore.Bind(prepared.ExecutionRequest,input,info.Identity.Probe,info,noReencode);
                    if(!noReencode && previewFlag!="1"&&!QtgmcCore.Selected(state))prepared.ExecutionRequest.ZeroCopySource=info;
                    if(!noReencode && previewFlag!="1")EchoBackendCore.AttachPrepared(prepared.ExecutionRequest,appRoot,input,info,state);
                    if(!noReencode&&previewFlag!="1"&&SharedSvpCore.Selected(state))
                        SharedSvpCore.BindDisplayedRemux(prepared.ExecutionRequest,info.Identity.Probe,input);
                }
                catch(Exception ex) {
                    BridgeExecutionCore.CleanupTemporaryFiles(prepared.ExecutionRequest);
                    prepared=null;reason="Shared input timeline binding failed: "+ex.Message;ok=false;
                }
            }
            timer.Stop();
            if(ok && prepared!=null && prepared.ExecutionRequest!=null)
                prepared.ExecutionRequest.PreparationElapsed=timer.Elapsed;
            return ok;
        }

        internal static bool TryPrepareCore(string appRoot,string input,MediaProbeInfo info,
            IDictionary<string,string> state,HardwareCapabilitySnapshot caps,bool noReencode,
            out BridgePreparedExecution prepared,out string reason)
        {
            prepared=null;reason="";
            if(string.IsNullOrWhiteSpace(input)||!File.Exists(input)){reason="input file does not exist or is inaccessible: "+input;return false;}
            if(info==null){reason="media probe cache is not ready: "+input;return false;}
            var probeConfig=new FgsConfig(appRoot,null);probeConfig.Load();
            string currentProbe=Path.Combine(probeConfig.Get("FFMPEG_DIR"),"ffprobe.exe");
            if(info.Identity==null || !info.Identity.IsCurrent(input,currentProbe)) { reason="Input or FFprobe changed; reselect and probe again: "+input;return false; }
            if(!info.HasVideo){reason="input has no usable video stream: "+input;return false;}
            if(state==null){reason="missing execution state";return false;}
            IDictionary<string,string> mvuState=state;
            if(!noReencode&&!MvuBackendCore.TryFreeze(info,state,out mvuState,out reason))return false;
            if(!noReencode&&MvuBackendCore.Enabled(state))state=mvuState;
            if(!noReencode&&NvencInterpolationCore.Enabled(state)&&NvencInterpolationCore.Get(state,"FG_INTERPOLATION_ENGINE")=="NVENC_AI"&&!info.IsInterlaced)
            {
                string sourceRate;InterpolationFrameRate targetRate;
                bool frozenPreview=String.Equals(NvencInterpolationCore.Get(state,"FG_PREVIEW_TEMP_SOURCE"),input,StringComparison.OrdinalIgnoreCase);
                if(frozenPreview)sourceRate=NvencInterpolationCore.Get(state,"FG_NVENC_SOURCE_FPS");
                else if(!NvencInterpolationCore.TryAiRate(info,NvencInterpolationCore.Get(state,"FG_INTERPOLATION_TARGET_FPS"),out sourceRate,out targetRate,out reason))return false;
                string requested=NvencInterpolationCore.Get(state,"FG_INTERPOLATION_TARGET_FPS");
                if(!InterpolationFrameRateCore.TryParse(requested,sourceRate,out targetRate,out reason))return false;
                try{NvencInterpolationCore.Multiplier(sourceRate,targetRate.Rational);}
                catch(Exception ex){reason=ex.Message;return false;}
                var frozen=new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);
                frozen["FG_NVENC_SOURCE_FPS"]=sourceRate;
                frozen["FG_INTERPOLATION_TARGET_FPS"]=targetRate.Rational;
                state=frozen;
            }
            if(RifeHevcCore.Selected(state))
            {
                bool filtered=RifeFilteredCore.Required(info,state);
                string previewFlag;
                if(state.TryGetValue("FG_ENCODE_PREVIEW",out previewFlag)&&previewFlag=="1")
                {
                    // Reuse the shared compressed keyframe clip and re-probe. No intermediate video encode.
                    // A bound Workshop table refers to the original identity/time axis; never silently rebind it.
                    if(WorkshopTaskTable.Selected(state)){reason="RIFE Workshop bound-table preview requires the original timeline; use full-source encoding.";return false;}
                    var captured=new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);
                    captured["FG_ENCODE_PREVIEW"]="0";
                    reason=filtered?RifeFilteredCore.Admission(info,captured,caps,noReencode):RifeHevcCore.Admission(info,captured,caps,noReencode);
                    if(reason.Length!=0)return false;
                    string secondsText,startText;int seconds;double start;
                    if(state.TryGetValue("FG_PREVIEW_SECONDS",out secondsText)&&int.TryParse(secondsText,out seconds)&&
                        state.TryGetValue("FG_PREVIEW_START",out startText)&&SharedEncodePreviewCore.TryParseStart(startText,out start)&&
                        SharedEncodePreviewCore.UseWholeSource(info.Duration,seconds))
                    {
                        bool whole=TryPrepareCore(appRoot,input,info,captured,caps,noReencode,out prepared,out reason);
                        if(whole)prepared.ExecutionRequest.ExecutionNotice="[Preview] Source shorter than requested clip; encoding the whole source.\n"+(prepared.ExecutionRequest.ExecutionNotice??"");
                        return whole;
                    }
                    bool previewOk=SharedEncodePreviewCore.TryPrepare(appRoot,input,info,state,caps,noReencode,out prepared,out reason);
                    if(previewOk){prepared.ExecutionRequest.SourceIdentity=info.Identity;prepared.ExecutionRequest.SourceConfigRoot=appRoot;prepared.ExecutionRequest.SkipPreviewSpool=true;}
                    return previewOk;
                }
                reason=filtered?RifeFilteredCore.Admission(info,state,caps,noReencode):RifeHevcCore.Admission(info,state,caps,noReencode);
                if(reason.Length!=0)return false;
                try
                {
                    AudioOutputCore.EstimateMissing(input,currentProbe,info,state);
                    bool success=filtered?RifeFilteredCore.TryPrepare(appRoot,input,info,state,caps,out prepared,out reason):NativeHevcCore.TryPrepare(appRoot,input,info,state,caps,out prepared,out reason);
                    if(!success)return false;
                    prepared.ExecutionRequest.SourceIdentity=info.Identity;
                    prepared.ExecutionRequest.SourceConfigRoot=appRoot;
                    info.Identity.RequireCurrent();
                    NativeProcessPolicy.ValidateRequest(prepared.ExecutionRequest);
                    return true;
                }
                catch(Exception ex){
                    if(prepared!=null&&prepared.ExecutionRequest!=null)BridgeExecutionCore.CleanupTemporaryFiles(prepared.ExecutionRequest);
                    reason="RIFE preparation failed: "+ex.Message;prepared=null;return false;
                }
            }
            if(!WorkshopTaskTable.Admit(info,state,noReencode,out reason))return false;
            if(!state.ContainsKey(G04cLutCore.StateKey)){
                state=new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);
                state[G04cLutCore.StateKey]=probeConfig.Get(G04cLutCore.ConfigKey);
            }
            try { AudioOutputCore.EstimateMissing(input,currentProbe,info,state); }
            catch(Exception ex){reason=ex.Message;return false;}

            string routeNotice="";
            IDictionary<string,string> effective=null;
            // Reject incompatible explicit HDR output before even planning a preview clip.
            // A valid clip still carries the original choices and re-resolves its own probed signal.
            if(!noReencode && !SharedInterpolationBypassCore.TryResolve(info,state,out effective,out routeNotice,out reason))return false;

            string preview;
            if (state.TryGetValue("FG_ENCODE_PREVIEW", out preview) && preview == "1")
            {
                if(!noReencode&&state.ContainsKey("FG_MODE")&&state["FG_MODE"]=="AV1"&&SharedGrainCore.Engine(state)=="PLATE") {
                    var previewState=effective??state;
                    CinematicFramePlan frame;ResizePlan resize;
                    if(!CinematicFrameCore.TryBuild(info,previewState,out frame,out reason)||
                        !ResizeCore.TryBuild(info,previewState,frame,out resize,out reason,info.IsHdr&&!HdrColorProcessingCore.NvencToSdr(info,previewState)))return false;
                    reason=NativeAv1Core.PlateHintRejection(appRoot,info,caps,previewState,frame,resize);
                    if(reason.Length!=0)return false;
                }
                bool ok=SharedEncodePreviewCore.TryPrepare(appRoot,input,info,state,caps,noReencode,out prepared,out reason);
                if(ok) { prepared.ExecutionRequest.SourceIdentity=info.Identity;prepared.ExecutionRequest.SourceConfigRoot=appRoot; }
                return ok;
            }

            if(effective!=null)state=effective;
            MediaProbeInfo qtgmcSource=null;
            IDictionary<string,string> qtgmcState=null;
            if(!noReencode&&QtgmcCore.Selected(state))
            {
                if(info.IsHdr){reason="QTGMC (Rust) first version supports SDR; select another deinterlacer for HDR.";return false;}
                if(!File.Exists(QtgmcCore.Executable(appRoot))){reason="QTGMC (Rust) dependency missing: "+QtgmcCore.Executable(appRoot);return false;}
                qtgmcSource=info;qtgmcState=state;
                try { info=QtgmcCore.PlanningView(info,state); }
                catch(Exception ex){reason=ex.Message;return false;}
                state=new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);
                state["FG_DEINTERLACE"]="OFF";state["FG_FPS_MODE"]="SOURCE";
                state[QtgmcCore.SuffixKey]="_DI_QTGMC_"+QtgmcCore.Preset(qtgmcState)+(QtgmcCore.SingleRate(qtgmcState)?"_1x":"_2x");
            }
            if(!noReencode && NvencInterpolationCore.Enabled(state)) {
                string gpu=caps==null?VulkanDevicePolicy.DeviceName:caps.GpuName;
                if(!NvencInterpolationCore.Validate(appRoot,input,info,state,gpu,out reason))return false;
                var nvState=new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);
                var nvReport=NvencInterpolationCore.Cached(appRoot,NvencInterpolationCore.Get(state,"FG_NVENC_DIR"));
                nvState["FG_NVENC_GPU_NAME"]=gpu;nvState["FG_NVENC_DEVICES"]=nvReport.Devices;
                if(NvencInterpolationCore.Get(state,"FG_INTERPOLATION_ENGINE")!="NVENC_AI")nvState["FG_NVENC_SOURCE_FPS"]=info.AvgFrameRate;
                nvState["FG_NVENC_VFG_HDR10"]=NvencInterpolationCore.UseHdr10(info,state)?"1":"0";
                nvState["FG_NVENC_VFG_TRANSFER"]=nvState["FG_NVENC_VFG_HDR10"]=="1"?info.ColorTransfer:"";
                nvState["FG_NVENC_VFG_RANGE"]=nvState["FG_NVENC_VFG_HDR10"]=="1"?info.ColorRange:"";
                state=nvState;
            }
            string svpEnabled, svpEngine;
            state.TryGetValue("FG_SVP_INTERPOLATE", out svpEnabled); state.TryGetValue("FG_INTERPOLATION_ENGINE", out svpEngine);
            if(!noReencode&&EchoBackendCore.Enabled(state)&&svpEnabled=="1")
            {
                string scene,scale;
                if(!EchoBackendCore.TryOptions(state,out scene,out scale,out reason)||(reason=EchoBackendCore.RuntimeDependencyReason(appRoot,EchoBackendCore.IsOcc(state))).Length!=0)return false;
            }
            if (!noReencode && !EchoBackendCore.Enabled(state) && !MvuBackendCore.Enabled(state) && svpEnabled == "1" && (string.IsNullOrEmpty(svpEngine) || string.Equals(svpEngine, "SVP", StringComparison.OrdinalIgnoreCase)))
            {
                string speed, tuning, block, analyse;
                if (!state.TryGetValue("FG_SVP_SPEED", out speed)) speed = "FGS";
                if (!state.TryGetValue("FG_SVP_TUNING", out tuning)) tuning = "FGS";
                if (!state.TryGetValue("FG_SVP_BLOCK_SIZE", out block)) block = "auto";
                if (!state.TryGetValue("FG_SVP_ANALYSE", out analyse)) analyse = "ENCODEGUI";
                if (!SharedSvpCore.TryValidateOptions(speed, tuning, block, analyse, out reason)) return false;
            }
            if(!noReencode&&MvuBackendCore.Enabled(state)) { reason=MvuBackendCore.DependencyReason(appRoot);if(reason.Length>0)return false; }
            string gradeCube = null;
            try
            {
                // Original source probe remains available to AttachPrepared, which
                // binds the actual color conversion. Only downstream planning sees
                // the converted P8 BT.709 TV producer domain.
                if(!noReencode&&svpEnabled=="1"&&EchoBackendCore.Enabled(state)&&EchoBackendCore.RequiresSdrNormalization(info))
                    info=EchoBackendCore.NormalizedSdrPlanningView(info);
                bool success;
                if(noReencode && (PreprocessingCore.Enabled(state)||ResizeCore.Enabled(state))){reason="前处理需要重新编码，不能用于仅替换 AV1 颗粒。";return false;}
                if(noReencode)
                {
                    var copyState=new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);copyState["FG_MODE"]="AV1";copyState["FG_GRAIN_ENABLED"]="1";
                    success=NativeAv1GrainReplaceCore.TryPrepare(appRoot,input,info,copyState,out prepared,out reason);
                }
                else
                {
                    string mode;state.TryGetValue("FG_MODE",out mode);
                    if(mode!="AV1BAKE")
                    {
                        string recipe;
                        state.TryGetValue(ColorGrade.StateKey,out recipe);
                        var grade = ColorGrade.Parse(recipe);
                        if(grade.IsActive)
                        {
                            string originalLut, strengthText;
                            state.TryGetValue("FG_LUT_PATH",out originalLut);
                            state.TryGetValue("FG_LUT_STRENGTH",out strengthText);
                            int percent;
                            if(!int.TryParse(strengthText,out percent))percent=75;
                            bool toSdr = mode=="SVT" || mode=="X265" || mode=="X264"
                                ? SharedGrainCore.CpuHdrToSdr(info,state) : HdrColorProcessingCore.NvencToSdr(info,state);
                            var signal = ColorGradeCore.Signal(toSdr ? null : info);
                            var transform = ColorGradeCore.Compose(grade,signal,originalLut,percent);
                            gradeCube = Path.Combine(Path.GetTempPath(),"FGS_grade_"+Guid.NewGuid().ToString("N")+".cube");
                            ColorGradeCore.WriteCube(gradeCube,33,signal,transform);
                            state = new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);
                            state[ColorGradeCore.OriginalLutKey] = originalLut ?? "";
                            state[ColorGradeCore.OriginalLutStrengthKey] = percent.ToString(System.Globalization.CultureInfo.InvariantCulture);
                            state[ColorGradeCore.ComposedSuffixKey] = ColorGradeCore.ComposedOutputSuffix(recipe,originalLut,percent,gradeCube);
                            state["FG_LUT_PATH"] = gradeCube;
                            state["FG_LUT_STRENGTH"] = "100";
                            state["FG_COLOR_ENABLED"] = "0";
                        }
                    }
                    if(string.Equals(mode,"AV1BAKE",StringComparison.OrdinalIgnoreCase)&&(PreprocessingCore.Enabled(state)||ResizeCore.Enabled(state))){reason="独立 AV1 颗粒烘焙不提供前处理，请使用主编码流程。";return false;}
                    if(string.Equals(mode,"AV1BAKE",StringComparison.OrdinalIgnoreCase))success=NativeAv1BakeCore.TryPrepare(appRoot,input,info,state,caps,out prepared,out reason);
                    else if(string.Equals(mode,"AV1",StringComparison.OrdinalIgnoreCase))success=NativeAv1Core.TryPrepare(appRoot,input,info,state,caps,out prepared,out reason);
                    else if((string.Equals(mode,"HEVC",StringComparison.OrdinalIgnoreCase)||string.Equals(mode,"H264",StringComparison.OrdinalIgnoreCase)))success=NativeHevcCore.TryPrepare(appRoot,input,info,state,caps,out prepared,out reason);
                    else if(string.Equals(mode,"X264",StringComparison.OrdinalIgnoreCase)||string.Equals(mode,"SVT",StringComparison.OrdinalIgnoreCase)||string.Equals(mode,"X265",StringComparison.OrdinalIgnoreCase))success=NativeX264DigitalGrainCore.TryPrepare(appRoot,input,info,state,out prepared,out reason,caps==null?"":caps.GpuName);
                    else throw new InvalidDataException("unsupported codec: "+mode);
                }
                if(success && prepared!=null && prepared.ExecutionRequest!=null)
                {
                    if(gradeCube!=null)
                    {
                        var files=new List<string>(prepared.ExecutionRequest.TemporaryFiles ?? new string[0]);
                        files.Add(gradeCube);
                        prepared.ExecutionRequest.TemporaryFiles=files;
                        prepared.ExecutionRequest.ExecutionNotice=(prepared.ExecutionRequest.ExecutionNotice??"")+Environment.NewLine+
                            "[Color grade] 33³ composed LUT; "+state[ColorGrade.StateKey]+"; "+
                            ColorGradeCore.BaseLutDiagnostic(state[ColorGradeCore.OriginalLutKey],int.Parse(state[ColorGradeCore.OriginalLutStrengthKey],System.Globalization.CultureInfo.InvariantCulture));
                    }
                    if(qtgmcSource!=null)
                    {
                        QtgmcCore.Attach(prepared.ExecutionRequest,appRoot,input,qtgmcSource,qtgmcState);
                        if(QtgmcCore.Get(qtgmcState,"FG_QTGMC_INTERPOLATION_BYPASS")=="1")
                            prepared.ExecutionRequest.ExecutionNotice+="\n[QTGMC] Frame interpolation bypassed; selected deinterlacer supplies output cadence.";
                    }
                    SharedInterpolationBypassCore.Attach(prepared,routeNotice);
                    if(NvencInterpolationCore.Enabled(state))prepared.ExecutionRequest.ExecutionNotice=(prepared.ExecutionRequest.ExecutionNotice??"")+Environment.NewLine+
                        (NvencInterpolationCore.Get(state,"FG_NVENC_VFG_HDR10")=="1"?"[NVEncC HDR PQ/HLG 10-bit "+NvencInterpolationCore.VfgRange(state).ToUpperInvariant()+" TEST] ":"[NVEncC SDR] ")+NvencInterpolationCore.Label(NvencInterpolationCore.Get(state,"FG_INTERPOLATION_ENGINE"))+"; raw NUT binary pipe; no extra lossy encode; software decode explicitly selected; no engine fallback; existing AV1/multipass/HDR workfiles retained.";
                    if(info.ColorSignalSource!="ffprobe-stream")prepared.ExecutionRequest.ExecutionNotice=(prepared.ExecutionRequest.ExecutionNotice??"")+Environment.NewLine+"[Color probe] "+info.ColorSignalSource+"; raw primaries="+info.OriginalColorPrimaries+"; raw transfer="+info.OriginalColorTransfer;
                    if(ResizeCore.Enabled(state))prepared.ExecutionRequest.ExecutionNotice=(prepared.ExecutionRequest.ExecutionNotice??"")+Environment.NewLine+"[Resize] Vulkan/libplacebo; crop and resize before added grain; output dimensions in _RS filename; original cadence retained.";
                    if(!noReencode && PreprocessingCore.Enabled(state))prepared.ExecutionRequest.ExecutionNotice=(prepared.ExecutionRequest.ExecutionNotice??"")+Environment.NewLine+"[Preprocessing] CPU bilateral / 10-bit software frames / before color, LUT and grain"; info.Identity.RequireCurrent(); string rateNotice=NvencRateControlCore.Notice(state);if(rateNotice.Length>0)prepared.ExecutionRequest.ExecutionNotice=(prepared.ExecutionRequest.ExecutionNotice??"")+Environment.NewLine+rateNotice; string audioNotice=AudioOutputCore.Notice(info,state);if(audioNotice.Length>0)prepared.ExecutionRequest.ExecutionNotice=(prepared.ExecutionRequest.ExecutionNotice??"")+Environment.NewLine+audioNotice; prepared.ExecutionRequest.SourceIdentity=info.Identity; prepared.ExecutionRequest.SourceConfigRoot=appRoot; NativeProcessPolicy.ValidateRequest(prepared.ExecutionRequest);return true; }
                if(success)reason="Native preparation returned no execution request";
            }
            catch(Exception ex){reason="Native preparation failed: "+ex.Message;}
            if(gradeCube!=null)try{File.Delete(gradeCube);}catch(IOException){}
            if(prepared!=null && prepared.ExecutionRequest!=null)BridgeExecutionCore.CleanupTemporaryFiles(prepared.ExecutionRequest);
            prepared=null;reason=NativeRuntimeBoundaryCore.FailureReason(reason);return false;
        }
    }

    // One stream-copy boundary for all native encoding paths. Disabled unless explicitly requested.
    internal static class SharedEncodePreviewCore
    {
        internal static bool TryParseStart(string text, out double seconds)
        {
            seconds = 0;
            if (text == null || !System.Text.RegularExpressions.Regex.IsMatch(text, @"^\d{2}:[0-5]\d:[0-5]\d$")) return false;
            seconds = int.Parse(text.Substring(0, 2), System.Globalization.CultureInfo.InvariantCulture) * 3600
                + int.Parse(text.Substring(3, 2), System.Globalization.CultureInfo.InvariantCulture) * 60
                + int.Parse(text.Substring(6, 2), System.Globalization.CultureInfo.InvariantCulture);
            return true;
        }
        private static string Get(IDictionary<string,string> state, string key)
        { string value; return state.TryGetValue(key, out value) ? value ?? "" : ""; }
        private static string Number(double value) { return value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture); }
        private static double ParseNumber(string value)
        { double n; return double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out n) ? n : 0; }
        internal static bool UseWholeSource(string duration, int requestedSeconds)
        {
            double sourceSeconds = ParseNumber(duration);
            return requestedSeconds >= 1 && requestedSeconds <= 86400 &&
                sourceSeconds > 0 && sourceSeconds < requestedSeconds;
        }

        internal static string Quote(string value)
        {
            // Windows CreateProcess argument quoting, never a command shell.
            System.Text.StringBuilder result = new System.Text.StringBuilder("\""); int slashes = 0;
            foreach (char c in value) {
                if (c == '\\') { slashes++; continue; }
                if (c == '"') result.Append('\\', slashes * 2 + 1);
                else result.Append('\\', slashes);
                result.Append(c); slashes = 0;
            }
            result.Append('\\', slashes * 2); return result.Append('"').ToString();
        }
        internal static bool TryPrepare(string appRoot, string input, MediaProbeInfo info, IDictionary<string,string> state,
            HardwareCapabilitySnapshot caps, bool noReencode, out BridgePreparedExecution prepared, out string reason)
        {
            prepared = null; reason = "";
            double start; int length;
            if (!TryParseStart(Get(state,"FG_PREVIEW_START"), out start) ||
                !int.TryParse(Get(state,"FG_PREVIEW_SECONDS"), out length) || length < 1 || length > 86400)
            { reason = "预览时间无效 / Invalid preview range"; return false; }
            double sourceDuration = ParseNumber(info.Duration);
            if (sourceDuration > 0 && start >= sourceDuration)
            { reason = "预览起始时间已超出视频时长 / Preview starts beyond the source duration"; return false; }
            var config = new FgsConfig(appRoot, null); config.Load();
            string ffmpeg = Path.Combine(config.Get("FFMPEG_DIR"), "ffmpeg.exe");
            string ffprobe = Path.Combine(config.Get("FFMPEG_DIR"), "ffprobe.exe");
            if (!File.Exists(ffmpeg) || !File.Exists(ffprobe)) { reason = "Preview requires ffmpeg.exe and ffprobe.exe"; return false; }
            var captured = new Dictionary<string,string>(state, StringComparer.OrdinalIgnoreCase);
            captured["FG_ENCODE_PREVIEW"] = "0";
            string tempMode = Get(state,"FG_TEMP_MODE").ToUpperInvariant();
            string tempRoot = tempMode == "SYSTEM" ? Path.Combine(Path.GetTempPath(),"FilmGrain_Studio") :
                tempMode == "CUSTOM" ? Path.Combine(Get(state,"FG_TEMP_CUSTOM_DIR"),"FilmGrain_Studio") : Path.GetDirectoryName(input);
            if (tempMode == "CUSTOM" && string.IsNullOrWhiteSpace(Get(state,"FG_TEMP_CUSTOM_DIR")))
            { reason = "Custom temporary directory is empty"; return false; }
            string directory = Path.Combine(tempRoot, "__FGPREVIEW_" + Guid.NewGuid().ToString("N"));
            string stem = Path.GetFileNameWithoutExtension(input) + "_PREVIEW_" + Get(state,"FG_PREVIEW_START").Replace(":", "") + "_" + length + "s";
            string clip = MediaOutputPath.Fit(directory, stem, Path.GetExtension(input));
            string outputDirectory = Get(state,"FG_OUTPUT_MODE") == "CUSTOM" ? Get(state,"FG_OUTPUT_CUSTOM_DIR") : Path.GetDirectoryName(input);
            captured["FG_OUTPUT_MODE"] = "CUSTOM"; captured["FG_OUTPUT_CUSTOM_DIR"] = outputDirectory;
            // Pass ownership explicitly to the producer; never infer it from a user's filename.
            captured["FG_PREVIEW_TEMP_SOURCE"] = clip;
            // Resolve sidecars against the original source before its temporary name changes.
            if (Get(captured,"FG_SUBTITLE") == "1") {
                string mode = Get(captured,"FG_SUB_MODE").ToUpperInvariant();
                string external = mode == "EXTERNAL" ? Get(captured,"FG_SUB_PATH") : "";
                if ((mode == "AUTO" || mode == "EXTERNAL") && string.IsNullOrWhiteSpace(external)) external = SubtitleCore.FindSameName(input);
                if (!string.IsNullOrWhiteSpace(external)) { captured["FG_SUB_MODE"] = "EXTERNAL"; captured["FG_SUB_PATH"] = external; }
            }
            var request = new BridgeExecutionRequest {
                IsClipPreview = true, DirectProcess = true, ToolPath = ffmpeg, WorkingDirectory = appRoot,
                InputFiles = new List<string> { input }, Environment = captured,
                TemporaryFiles = new List<string> { clip }, TemporaryDirectories = new List<string> { directory },
                ProgressDurationSeconds = length,
                ExecutionNotice = "[Preview] 关键帧无损裁剪 / keyframe stream copy: start=" + Get(state,"FG_PREVIEW_START") + " requested_seconds=" + length + "; actual start/duration may differ."
            };
            double alignedStart = start;
            double sourceOrigin = 0;
            double rifeKeyPts = 0;
            bool rifePreview=RifeHevcCore.Selected(state);
            bool signedPreroll=false;
            bool isoPreview=IsIsoPreview(clip);
            var cut = new BridgeExecutionStage {
                ToolPath = ffmpeg, WorkingDirectory = appRoot, StageCurrent = 1, StageTotal = 1,
                StageText = "预览：关键帧裁剪 / Preview: keyframe clip", ProgressDurationSeconds = length
            };
            // Resolve a real video key packet on the worker thread; no UI blocking and no exact-frame trimming.
            cut.PrepareWithCancellation = delegate(Func<bool> cancelled) {
                Directory.CreateDirectory(directory);
                // FFprobe intervals use the source timestamps. FFmpeg input -ss is relative to the format start.
                double formatStart = ParseNumber(info.FormatStartTime);
                double seekTimestamp = formatStart + start;
                // A seeked Matroska key packet often has DTS=N/A until its
                // reorder queue is warmed. RIFE probes compressed preroll and
                // selects the actual latest key at or before the requested PTS.
                bool rifeFromBeginning=rifePreview&&start==0;
                string json = RunTool(ffprobe, rifePreview
                    ? (rifeFromBeginning?RifeBeginningProbeArguments(input,false):
                        RifeKeyframeProbeArguments(input,Math.Max(formatStart,seekTimestamp-30),seekTimestamp))
                    : (isoPreview&&start==0?BeginningPreviewProbeArguments(input):KeyframeProbeArguments(input,seekTimestamp)), cancelled, 30000);
                var parser = new System.Web.Script.Serialization.JavaScriptSerializer(); parser.MaxJsonLength = 16777216;
                var root = parser.DeserializeObject(json) as Dictionary<string,object>;
                object raw; var packets = root != null && root.TryGetValue("packets",out raw) ? raw as object[] : null;
                Dictionary<string,object> packet = null;
                if(rifePreview){
                    packet=LatestRifeKey(packets,seekTimestamp);
                    if(packet==null&&rifeFromBeginning)packet=FirstRifeKey(packets);
                }
                else if (packets != null) foreach (object entry in packets) {
                    var candidate = entry as Dictionary<string,object>; object key;
                    if (candidate != null && candidate.TryGetValue("flags",out key) && Convert.ToString(key).IndexOf('K') >= 0) { packet = candidate; break; }
                }
                if(packet==null&&!rifePreview&&isoPreview&&start==0){
                    root=parser.DeserializeObject(RunTool(ffprobe,KeyframeProbeArguments(input,seekTimestamp),cancelled,30000)) as Dictionary<string,object>;
                    packets=root!=null&&root.TryGetValue("packets",out raw)?raw as object[]:null;
                    packet=FirstRifeKey(packets);
                }
                // Some TS files have no index and seeking near EOF lands after the last keyframe.
                // Search the preceding window in that case; never fall back to a non-key packet.
                if (packet == null && start > 0) {
                    string previous = RunTool(ffprobe, "-v error -select_streams v:0 -read_intervals " + Quote(Number(Math.Max(formatStart,seekTimestamp-30)) + "%" + Number(seekTimestamp+1)) +
                        " -show_packets -show_entries packet=pts_time,dts_time,flags -of json " + Quote(input), cancelled, 30000);
                    var earlier = parser.DeserializeObject(previous) as Dictionary<string,object>;
                    var previousPackets = earlier != null && earlier.TryGetValue("packets",out raw) ? raw as object[] : null;
                    if (previousPackets != null) foreach (object entry in previousPackets) {
                        var candidate = entry as Dictionary<string,object>; object key;
                        if (candidate != null && candidate.TryGetValue("flags",out key) && Convert.ToString(key).IndexOf('K') >= 0) packet = candidate;
                    }
                }
                object pts;
                if (packet == null || !packet.TryGetValue("pts_time",out pts))
                    throw new InvalidDataException("Could not locate a safe video keyframe for preview; no exact-frame fallback is used.");
                var format = root.TryGetValue("format",out raw) ? raw as Dictionary<string,object> : null;
                object begin; double origin = format != null && format.TryGetValue("start_time",out begin) ? ParseNumber(Convert.ToString(begin)) : 0;
                sourceOrigin = origin;
                rifeKeyPts = ParseNumber(Convert.ToString(pts)) - origin;
                alignedStart = Math.Max(0, rifeKeyPts);
                if(rifePreview){
                    object dts;double decodeStart;
                    if(!packet.TryGetValue("dts_time",out dts)||!double.TryParse(Convert.ToString(dts),NumberStyles.Float,CultureInfo.InvariantCulture,out decodeStart)){
                        if(rifeFromBeginning&&packets!=null&&packets.Length>0&&object.ReferenceEquals(packet,packets[0]))
                            decodeStart=origin; // No seek; the demuxer's first video packet is already a verified key.
                        else if(alignedStart>0.002){
                            // The previous GOP may exceed the first 30 s window.
                            // Probe from an earlier key without decoding pixels.
                            var priorRoot=parser.DeserializeObject(RunTool(ffprobe,
                                RifeKeyframeProbeArguments(input,Math.Max(formatStart,origin+alignedStart-120),origin+alignedStart),cancelled,30000)) as Dictionary<string,object>;
                            var priorPackets=priorRoot!=null&&priorRoot.TryGetValue("packets",out raw)?raw as object[]:null;
                            var priorKey=LatestRifeKey(priorPackets,origin+alignedStart);
                            object priorPts;
                            if(priorKey==null||!priorKey.TryGetValue("pts_time",out priorPts)||
                                Math.Abs(ParseNumber(Convert.ToString(priorPts))-origin-alignedStart)>0.002||
                                !priorKey.TryGetValue("dts_time",out dts)||!double.TryParse(Convert.ToString(dts),NumberStyles.Float,CultureInfo.InvariantCulture,out decodeStart))
                                throw new InvalidDataException("RIFE preview keyframe has no reconstructable decode timestamp.");
                        }else decodeStart=origin;
                    }
                    InterpolationFrameRate nominal;string rateReason;
                    bool actualTail=VfrCandidateHostCore.Enabled&&!info.IsInterlaced;
                    if(!RifeHevcCore.TrySourceRate(info,out nominal,out rateReason)&&!actualTail)
                        throw new InvalidDataException("RIFE preview needs a nominal video period: "+rateReason);
                    InterpolationFrameRate resolvedTarget;
                    if(!RifeHevcCore.TryTargetRate(info,Get(state,"FG_INTERPOLATION_TARGET_FPS"),out resolvedTarget,out rateReason))throw new InvalidDataException(rateReason);
                    captured["FG_INTERPOLATION_TARGET_FPS"]=resolvedTarget.Rational;
                    double desiredEnd=origin+alignedStart+length;
                    if(sourceDuration>0)desiredEnd=Math.Min(desiredEnd,origin+sourceDuration);
                    double tailFrom=Math.Max(formatStart,desiredEnd-30),tailUntil=desiredEnd+10;
                    var tailRoot=parser.DeserializeObject(RunTool(ffprobe,
                        RifeKeyframeProbeArguments(input,tailFrom,tailUntil-1),cancelled,30000)) as Dictionary<string,object>;
                    var tailPackets=tailRoot!=null&&tailRoot.TryGetValue("packets",out raw)?raw as object[]:null;
                    double presentationEnd,decodeCut;
                    bool eof=sourceDuration>0&&tailUntil>=origin+sourceDuration;
                    double nominalPeriod=nominal==null?0:1.0/nominal.Fps;
                    if(!(actualTail?TryRifeTailPts(tailPackets,desiredEnd,nominalPeriod,origin+alignedStart,eof,out presentationEnd,out decodeCut):
                        TryRifeTail(tailPackets,desiredEnd,nominalPeriod,origin+alignedStart,eof,out presentationEnd,out decodeCut)))
                        throw new InvalidDataException("RIFE preview has no complete presentation-clock packet prefix near requested end.");
                    // Keep the signed PTS of edit-list preroll keys. Clamping it to
                    // zero dropped the key while retaining dependent pictures.
                    cut.DirectArguments=RifeClipArguments(input,clip,rifeKeyPts,decodeStart-origin,presentationEnd-origin,decodeCut-origin);
                    // Do not let a damaged compressed clip reach NVDEC. The
                    // original stream-copy seek was based on PTS while MKV
                    // index/codec reorder uses DTS; can start in the prior GOP.
                    cut.RejectNonMonotonicDts=true;
                }else {
                    signedPreroll=isoPreview&&rifeKeyPts< -0.001&&alignedStart==0;
                    // A signed ISO BMFF key is decoder preroll, not a display
                    // frame. Do not seek past it or shift its PTS to zero.
                    // Regular clips and engine-specific tail gates stay unchanged.
                    cut.DirectArguments= signedPreroll
                        ? SignedPreviewClipArguments(input,clip,length)
                        : "-hide_banner -nostdin -n -noaccurate_seek -ss " + Number(alignedStart) + " -i " + Quote(input) +
                          " -t " + length + " -map 0 -map -0:d? -c copy -avoid_negative_ts make_zero " + Quote(clip);
                }
                return "[Preview] aligned_start_seconds=" + Number(alignedStart) + (rifePreview||signedPreroll?"; source_key_pts="+Number(rifeKeyPts):"") + "; video/audio stream copy; no video re-encode during clipping.";
            };
            request.DirectStages = new List<BridgeExecutionStage> { cut };
            request.ContinueAfterStages = delegate(Func<bool> cancelled) {
                MediaProbeInfo clipped = Probe(clip, ffprobe, cancelled);
                if (cancelled()) throw new OperationCanceledException();
                if (!clipped.HasVideo || ParseNumber(clipped.Duration) <= 0) throw new InvalidDataException("Preview clip has no usable duration/video.");
                string timingJson = RunTool(ffprobe, "-v error -show_entries format=start_time -of json " + Quote(clip), cancelled, 30000);
                var timingRoot = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(timingJson) as Dictionary<string,object>;
                object formatObject, startObject;
                var timingFormat = timingRoot != null && timingRoot.TryGetValue("format",out formatObject) ? formatObject as Dictionary<string,object> : null;
                double clipOrigin = timingFormat != null && timingFormat.TryGetValue("start_time",out startObject) ? ParseNumber(Convert.ToString(startObject)) : 0;
                double videoLead = ParseNumber(clipped.VideoStartTime) - clipOrigin;
                string keyMatchMethod="packet-sha256";
                bool externalSubtitle=Get(captured,"FG_SUBTITLE") == "1" && Get(captured,"FG_SUB_MODE") == "EXTERNAL";
                if (rifePreview||signedPreroll||externalSubtitle) {
                    // Demuxer cluster seeking can start earlier than the selected packet (notably MKV).
                    // Match the copied first key packet to the original instead of guessing a subtitle offset.
                    string firstJson = RunTool(ffprobe, "-v error -select_streams v:0 -read_intervals " + Quote("%+#1") +
                        " -show_packets -show_data_hash sha256 -show_entries packet=pts_time,data_hash,flags -of json " + Quote(clip), cancelled, 30000);
                    var hashes = new System.Web.Script.Serialization.JavaScriptSerializer(); hashes.MaxJsonLength = 16777216;
                    var firstRoot = hashes.DeserializeObject(firstJson) as Dictionary<string,object>; object values;
                    var firstPackets = firstRoot != null && firstRoot.TryGetValue("packets",out values) ? values as object[] : null;
                    var firstPacket = firstPackets != null && firstPackets.Length > 0 ? firstPackets[0] as Dictionary<string,object> : null;
                    object firstHash;
                    if (firstPacket == null || !firstPacket.TryGetValue("data_hash",out firstHash)) throw new InvalidDataException("Cannot resolve the preview source timeline");
                    object firstFlags=null;
                    if((rifePreview||signedPreroll)&&(!firstPacket.TryGetValue("flags",out firstFlags)||Convert.ToString(firstFlags).IndexOf('K')<0))
                        throw new InvalidDataException("Preview did not begin with a copied key packet.");
                    string originalJson = RunTool(ffprobe, (rifePreview&&start==0)||signedPreroll?RifeBeginningProbeArguments(input,true):
                        "-v error -select_streams v:0 -read_intervals " + Quote(Number(Math.Max(0,sourceOrigin+alignedStart-30)) + "%" + Number(sourceOrigin+alignedStart+30)) +
                        " -show_packets -show_data_hash sha256 -show_entries packet=pts_time,data_hash,flags -of json " + Quote(input), cancelled, 30000);
                    var originalRoot = hashes.DeserializeObject(originalJson) as Dictionary<string,object>;
                    var originalPackets = originalRoot != null && originalRoot.TryGetValue("packets",out values) ? values as object[] : null;
                    bool matched = false;
                    if (originalPackets != null) foreach (object value in originalPackets) {
                        var original = value as Dictionary<string,object>; object hash, timestamp;
                        if (original != null && original.TryGetValue("data_hash",out hash) && Convert.ToString(hash) == Convert.ToString(firstHash) && original.TryGetValue("pts_time",out timestamp)) {
                            double relativePts=ParseNumber(Convert.ToString(timestamp))-sourceOrigin;
                            double actualStart=Math.Max(0,relativePts);
                            if((rifePreview||signedPreroll)&&Math.Abs(relativePts-rifeKeyPts)>0.002)continue;
                            if((rifePreview||signedPreroll)&&rifeKeyPts< -0.001){
                                object originalFlags;
                                if(!original.TryGetValue("flags",out originalFlags)||Convert.ToString(originalFlags).IndexOf('K')<0)continue;
                                object copyPts;
                                if(!firstPacket.TryGetValue("pts_time",out copyPts)||Math.Abs(ParseNumber(Convert.ToString(copyPts))-clipOrigin-rifeKeyPts)>0.002)
                                    throw new InvalidDataException("Preview changed the signed preroll key timestamp.");
                                if((Convert.ToString(originalFlags).IndexOf('D')>=0)!=(Convert.ToString(firstFlags).IndexOf('D')>=0))
                                    throw new InvalidDataException("Preview changed edit-list preroll discard state.");
                            }
                            if(externalSubtitle)captured["FG_PREVIEW_SUB_OFFSET"] = Number(Math.Max(0,actualStart-videoLead));
                            if(rifePreview)alignedStart=actualStart;
                            matched = true; break;
                        }
                    }
                    // Matroska/MP4 muxers may remove AV1 delimiter, redundant-header and
                    // padding OBUs on lossless stream copy. Require the same timed source
                    // key and byte-identical remaining OBUs; never accept time alone.
                    if(!matched&&rifePreview&&info.VideoCodec=="av1"&&clipped.VideoCodec=="av1"){
                        var candidates=new List<Dictionary<string,object>>();
                        if(originalPackets!=null)foreach(object value in originalPackets){
                            var p=value as Dictionary<string,object>;object timestamp,flags,hash;double pts;
                            if(p!=null&&p.TryGetValue("flags",out flags)&&Convert.ToString(flags).IndexOf('K')>=0&&
                                p.TryGetValue("pts_time",out timestamp)&&double.TryParse(Convert.ToString(timestamp),NumberStyles.Float,CultureInfo.InvariantCulture,out pts)&&
                                !double.IsNaN(pts)&&!double.IsInfinity(pts)&&Math.Abs(pts-sourceOrigin-rifeKeyPts)<=0.002&&
                                p.TryGetValue("data_hash",out hash)&&!String.IsNullOrEmpty(Convert.ToString(hash)))candidates.Add(p);
                        }
                        if(candidates.Count==1){
                            var sourceKey=candidates[0];
                            string sourceHash=Convert.ToString(sourceKey["data_hash"]);
                            double sourcePts=double.Parse(Convert.ToString(sourceKey["pts_time"]),CultureInfo.InvariantCulture);
                            byte[] copyData=ReadAv1PreviewPacket(ffprobe,clip,"%+#1",Convert.ToString(firstHash),cancelled);
                            byte[] sourceData=ReadAv1PreviewPacket(ffprobe,input,(start==0?"":Number(sourcePts))+"%+#1",sourceHash,cancelled);
                            if(sourceData==null)sourceData=ReadAv1PreviewPacket(ffprobe,input,(start==0?"":Number(sourcePts))+"%+#32",sourceHash,cancelled);
                            if(Av1PreviewKeyMatches(sourceData,copyData)){
                                double actualStart=Math.Max(0,sourcePts-sourceOrigin);
                                if(externalSubtitle)captured["FG_PREVIEW_SUB_OFFSET"]=Number(Math.Max(0,actualStart-videoLead));
                                alignedStart=actualStart;matched=true;keyMatchMethod="av1-mux-obu-equivalence";
                            }
                        }
                    }
                    if (!matched) throw new InvalidDataException("Cannot match preview keyframe to original source timeline; stopped to avoid incorrect timing. codec="+info.VideoCodec+" aligned_start="+Number(alignedStart)+" clip_first_hash="+Convert.ToString(firstHash));
                }
                BridgePreparedExecution next; string error;
                if (!NativeExecutionPreparationCore.TryPrepare(appRoot, clip, clipped, captured, caps, noReencode, out next, out error))
                    throw new InvalidOperationException("Preview encoding preparation failed: " + error);
                next.ExecutionRequest.PreviewOriginal=input;
                next.ExecutionRequest.PreviewOriginalOffset=alignedStart;
                next.ExecutionRequest.ExecutionNotice = "[Preview] actual_clip_seconds=" + clipped.Duration + (rifePreview||signedPreroll?"; original_video_offset_seconds="+Number(alignedStart)+"; clip_video_lead_seconds="+Number(videoLead)+"; key_match="+keyMatchMethod:"") + Environment.NewLine + (next.ExecutionRequest.ExecutionNotice ?? "");
                return next.ExecutionRequest;
            };
            prepared = new BridgePreparedExecution(request, noReencode, ffmpeg, new List<string> { input });
            return true;
        }
        internal static MediaProbeInfo Probe(string path, string ffprobe, Func<bool> cancelled)
        {
            MediaProbeResult result = null;
            using (var probe = new MediaProbeCore()) {
                probe.Completed += delegate(MediaProbeResult value) { System.Threading.Interlocked.Exchange(ref result, value); };
                probe.Start(path, ffprobe); var watch = System.Diagnostics.Stopwatch.StartNew();
                while (System.Threading.Interlocked.CompareExchange(ref result,null,null) == null) {
                    if (cancelled()) throw new OperationCanceledException();
                    if (watch.ElapsedMilliseconds > 30000) throw new TimeoutException("Preview FFprobe timed out");
                    System.Threading.Thread.Sleep(50);
                }
                if (result.Info == null || result.ExitCode != 0) throw new InvalidDataException("Preview probe failed: " + result.FailureMessage + " " + result.StandardError);
                return result.Info;
            }
        }
        // At source time zero the first video key may have a positive PTS
        // relative to the format origin (e.g. an earlier audio track). Probing
        // without a seek and falling back to the first actual key preserves this case.
        // Nonzero starts retain the existing latest-at-or-before rule.
        internal static Dictionary<string,object> FirstRifeKey(object[] packets)
        {
            if(packets!=null)foreach(object entry in packets){
                var p=entry as Dictionary<string,object>;object flags,pts;double time;
                if(p!=null&&p.TryGetValue("flags",out flags)&&Convert.ToString(flags).IndexOf('K')>=0&&
                    p.TryGetValue("pts_time",out pts)&&double.TryParse(Convert.ToString(pts),NumberStyles.Float,CultureInfo.InvariantCulture,out time)&&
                    !double.IsNaN(time)&&!double.IsInfinity(time))return p;
            }
            return null;
        }
        internal static string RifeBeginningProbeArguments(string input,bool hash)
        {
            return "-v error -select_streams v:0 -read_intervals "+Quote("%+#4096")+
                (hash?" -show_packets -show_data_hash sha256 -show_entries packet=pts_time,data_hash,flags":
                    " -show_packets -show_entries packet=pts_time,dts_time,flags:format=start_time")+
                " -of json "+Quote(input);
        }
        private static Dictionary<string,object> LatestRifeKey(object[] packets,double timestamp)
        {
            Dictionary<string,object> best=null;double last=double.NegativeInfinity;
            if(packets!=null)foreach(object entry in packets){
                var p=entry as Dictionary<string,object>;object flags,pts;double time;
                if(p!=null&&p.TryGetValue("flags",out flags)&&Convert.ToString(flags).IndexOf('K')>=0&&
                    p.TryGetValue("pts_time",out pts)&&double.TryParse(Convert.ToString(pts),NumberStyles.Float,CultureInfo.InvariantCulture,out time)&&
                    time<=timestamp+0.001&&time>last){best=p;last=time;}
            }
            return best;
        }
        private static string RifeKeyframeProbeArguments(string input,double from,double timestamp)
        {
            return "-v error -select_streams v:0 -read_intervals "+Quote(Number(from)+"%"+Number(timestamp+1))+
                " -show_packets -show_entries packet=pts_time,dts_time,duration_time,flags:format=start_time -of json "+Quote(input);
        }
        // A stream-copy -t cuts in decode order. With B frames this can leave
        // a future reference frame but omit preceding display frames. A safe
        // prefix ends only when all remaining packet PTS are greater than the
        // maximum already included; choose the closest such presentation end.
        internal static bool TryRifeTail(object[] packets,double desiredEnd,double period,double firstPts,bool eof,out double presentationEnd,out double decodeCut)
        {
            return TryRifeTailCore(packets,desiredEnd,period,firstPts,eof,false,out presentationEnd,out decodeCut);
        }
        internal static bool TryRifeTailPts(object[] packets,double desiredEnd,double period,double firstPts,bool eof,out double presentationEnd,out double decodeCut)
        {
            return TryRifeTailCore(packets,desiredEnd,period,firstPts,eof,true,out presentationEnd,out decodeCut);
        }
        static bool TryRifeTailCore(object[] packets,double desiredEnd,double period,double firstPts,bool eof,bool actual,out double presentationEnd,out double decodeCut)
        {
            presentationEnd=0;decodeCut=double.NaN;
            if(packets==null||packets.Length<(actual?1:2)||(!actual&&period<=0))return false;
            int n=packets.Length;var pts=new double[n];var dts=new double[n];var duration=new double[n];var suffix=new double[n+1];
            var unique=new HashSet<double>();
            suffix[n]=double.PositiveInfinity;
            for(int i=n-1;i>=0;i--){
                var p=packets[i] as Dictionary<string,object>;object v;
                if(p==null||!p.TryGetValue("pts_time",out v)||!double.TryParse(Convert.ToString(v),NumberStyles.Float,CultureInfo.InvariantCulture,out pts[i])||
                    double.IsNaN(pts[i])||double.IsInfinity(pts[i]))return false;
                if(!p.TryGetValue("dts_time",out v)||!double.TryParse(Convert.ToString(v),NumberStyles.Float,CultureInfo.InvariantCulture,out dts[i]))dts[i]=double.NaN;
                if(actual&&!unique.Add(pts[i]))return false;
                if(!p.TryGetValue("duration_time",out v)||!double.TryParse(Convert.ToString(v),NumberStyles.Float,CultureInfo.InvariantCulture,out duration[i])||
                    duration[i]<=0||double.IsNaN(duration[i])||double.IsInfinity(duration[i]))duration[i]=0;
                suffix[i]=Math.Min(pts[i],suffix[i+1]);
            }
            double prefix=double.NegativeInfinity,previous=double.NegativeInfinity,prefixDuration=0,best=double.PositiveInfinity;
            for(int i=0;i<n;i++){
                if(pts[i]>prefix){previous=prefix;prefix=pts[i];prefixDuration=duration[i];}
                else if(pts[i]<prefix&&pts[i]>previous)previous=pts[i];
                if(prefix+0.000001>=suffix[i+1]||prefix<firstPts)continue;
                double tail=actual?(prefixDuration>0?prefixDuration:previous>=firstPts?prefix-previous:period):period;
                if(tail<=0||double.IsNaN(tail)||double.IsInfinity(tail))continue;
                double end=prefix+tail,stop=double.NaN;
                if(i<n-1){
                    if(double.IsNaN(dts[i])||double.IsNaN(dts[i+1])||double.IsInfinity(dts[i])||double.IsInfinity(dts[i+1])||dts[i+1]<=dts[i])continue;
                    stop=dts[i]+(dts[i+1]-dts[i])/2;
                }else if(!eof)continue;
                double error=Math.Abs(end-desiredEnd);
                if(error<best){best=error;presentationEnd=end;decodeCut=stop;}
            }
            return !double.IsInfinity(best);
        }
        internal static string BeginningPreviewProbeArguments(string input)
        {
            return "-v error -select_streams v:0 -read_intervals "+Quote("%+#1")+
                " -show_packets -show_entries packet=pts_time,dts_time,flags:format=start_time -of json "+Quote(input);
        }
        internal static bool IsIsoPreview(string path)
        {
            string ext=Path.GetExtension(path).ToLowerInvariant();
            return ext==".mp4"||ext==".mov"||ext==".m4v";
        }
        internal static string SignedPreviewClipArguments(string input,string clip,int length)
        {
            return "-hide_banner -nostdin -n -copyts -start_at_zero -i "+Quote(input)+
                " -t "+length.ToString(CultureInfo.InvariantCulture)+" -map 0 -map -0:d? -c copy -avoid_negative_ts disabled "+Quote(clip);
        }
        internal static string RifeClipArguments(string input,string clip,double alignedPts,double keyDts,double presentationEnd,double decodeCut)
        {
            if(double.IsNaN(keyDts)||double.IsInfinity(keyDts)||keyDts>alignedPts+0.002||
                double.IsNaN(presentationEnd)||double.IsInfinity(presentationEnd)||presentationEnd<=alignedPts)
                throw new InvalidDataException("RIFE preview invalid keyframe or presentation endpoint.");
            // Retain compressed preroll for demuxer DTS reconstruction; gate
            // actual output on the chosen key's decode clock, not its PTS.
            double cutAt=Math.Max(0,keyDts-0.002),readFrom=Math.Max(0,cutAt-30);
            string pre="-hide_banner -nostdin -xerror -n -copyts -start_at_zero";
            if(readFrom>0)pre+=" -noaccurate_seek -ss "+Number(readFrom);
            pre+=" -i "+Quote(input);
            if(cutAt>0)pre+=" -ss "+Number(cutAt);
            // Drop open-GOP leading packets displayed before the selected
            // random-access key (e.g. HEVC CRA/RASL). They cannot be shown
            // when decoding from this key; leaving them in the MKV makes
            // FFmpeg reconstruct invalid DTS on the worker's second remux.
            // The stock noise BSF with amount=0 does not change retained bytes.
            string drop="lt(pts*tb,"+Number(alignedPts-cutAt-0.001)+")";
            if(!double.IsNaN(decodeCut)){
                if(double.IsInfinity(decodeCut)||decodeCut<=cutAt)throw new InvalidDataException("RIFE preview invalid decode cutoff.");
                // Gate the complete decode prefix independently of audio's
                // presentation end. No orphaned future reference frame.
                drop+="+gte(dts*tb,"+Number(decodeCut-cutAt)+")";
            }
            string gate=" -bsf:v:0 "+Quote("noise=amount=0:drop='"+drop+"'");
            // ISO BMFF edit lists preserve the original negative discard
            // preroll. make_zero would expose those pictures as real content.
            string ext=Path.GetExtension(clip).ToLowerInvariant();
            bool preservePreroll=alignedPts< -0.001&&(ext==".mp4"||ext==".mov"||ext==".m4v");
            return pre+" -t "+Number(presentationEnd-cutAt)+
                " -map 0 -map -0:d? -c copy"+gate+" -avoid_negative_ts "+(preservePreroll?"disabled":"make_zero")+" "+Quote(clip);
        }
        // FFprobe emits a hex dump with offsets and a separate ASCII column.
        // The exact packet hash from the earlier timestamp probe binds this read
        // to the original candidate, not to whichever key the demuxer seeks to.
        private static byte[] ReadAv1PreviewPacket(string ffprobe,string path,string interval,string expectedHash,Func<bool> cancelled)
        {
            string json=RunTool(ffprobe,"-v error -select_streams v:0 -read_intervals "+Quote(interval)+
                " -show_packets -show_data -show_data_hash sha256 -show_entries packet=flags,size,data,data_hash -of json "+Quote(path),cancelled,30000);
            var parser=new System.Web.Script.Serialization.JavaScriptSerializer();parser.MaxJsonLength=67108864;
            var root=parser.DeserializeObject(json) as Dictionary<string,object>;object raw;
            var packets=root!=null&&root.TryGetValue("packets",out raw)?raw as object[]:null;
            if(packets!=null)foreach(object entry in packets){
                var p=entry as Dictionary<string,object>;object flags,hash,size,data;int count;
                if(p!=null&&p.TryGetValue("flags",out flags)&&Convert.ToString(flags).IndexOf('K')>=0&&
                    p.TryGetValue("data_hash",out hash)&&String.Equals(Convert.ToString(hash),expectedHash,StringComparison.OrdinalIgnoreCase)&&
                    p.TryGetValue("size",out size)&&Int32.TryParse(Convert.ToString(size),out count)&&
                    p.TryGetValue("data",out data)){
                    byte[] bytes=ParseAv1PreviewHex(Convert.ToString(data),count);
                    if(bytes==null)return null;
                    using(var sha=System.Security.Cryptography.SHA256.Create()){
                        string actual="SHA256:"+BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");
                        if(String.Equals(actual,expectedHash,StringComparison.OrdinalIgnoreCase))return bytes;
                    }
                    return null;
                }
            }
            return null;
        }
        internal static byte[] ParseAv1PreviewHex(string dump,int size)
        {
            if(size<=0||size>8*1024*1024||String.IsNullOrEmpty(dump))return null;
            var data=new byte[size];int at=0;
            foreach(string raw in dump.Split('\n')){
                string line=raw.TrimStart(' ','\t').TrimEnd('\r');
                if(line.Length==0)continue;
                int offset;
                if(line.Length<10||line[8]!=':'||line[9]!=' '||
                    !Int32.TryParse(line.Substring(0,8),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out offset)||offset!=at||at>=size)return null;
                int n=Math.Min(16,size-at),pos=10;
                for(int j=0;j<n;j++){
                    if(j>0&&(j%2)==0){if(pos>=line.Length||line[pos]!=' ')return null;pos++;}
                    byte b;if(pos+2>line.Length||!Byte.TryParse(line.Substring(pos,2),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out b))return null;
                    data[at++]=b;pos+=2;
                }
                if(pos>=line.Length||line[pos]!=' ')return null;
            }
            return at==size?data:null;
        }
        // Compare retained low-overhead AV1 OBUs exactly, including size and
        // extension fields. Ignore only the non-picture OBU types a muxer may
        // remove: temporal delimiter (2), redundant frame header (7), padding (15).
        // TILE_LIST (8), reserved types and malformed/unsized OBUs stay rejected.
        private static byte[] Av1PreviewCanonical(byte[] data)
        {
            if(data==null||data.Length==0)return null;
            using(var result=new MemoryStream()){
                int at=0;bool frame=false,tile=false,header=false;
                while(at<data.Length){
                    int begin=at,h=data[at++],type=(h>>3)&15;
                    if((h&0x81)!=0||(h&2)==0||type==0||type==8||(type>=9&&type<=14))return null;
                    if((h&4)!=0){if(at>=data.Length||(data[at++]&7)!=0)return null;}
                    long size=0;bool ended=false;
                    for(int i=0;i<8;i++){
                        if(at>=data.Length)return null;
                        int b=data[at++];size|=(long)(b&127)<<(7*i);
                        if((b&128)==0){ended=true;break;}
                    }
                    if(!ended||size>data.Length-at)return null;
                    if(type==2&&size!=0)return null;
                    if(type==7&&!header)return null; // redundant header must follow a real frame header
                    if(type==6){if(size==0)return null;frame=true;}
                    if(type==3){if(size==0)return null;header=true;}
                    if(type==4){if(size==0)return null;tile=true;}
                    at+=(int)size;
                    if(type!=2&&type!=7&&type!=15)result.Write(data,begin,at-begin);
                }
                if(!frame&&!(header&&tile))return null;
                return result.ToArray();
            }
        }
        internal static bool Av1PreviewKeyMatches(byte[] original,byte[] clipped)
        {
            byte[] a=Av1PreviewCanonical(original),b=Av1PreviewCanonical(clipped);
            if(a==null||b==null||a.Length!=b.Length)return false;
            for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;
            return true;
        }
        internal static string KeyframeProbeArguments(string input,double start)
        {
            // Explicit entries already request the format section. -show_format
            // additionally emits arbitrary metadata, which is not needed here.
            return "-v error -select_streams v:0 -read_intervals " + Quote(Number(start) + "%+#4096") +
                " -show_packets -show_entries packet=pts_time,dts_time,flags:format=start_time -of json " + Quote(input);
        }
        private static string RunTool(string tool, string arguments, Func<bool> cancelled, int timeout)
        {
            var text = new System.Text.StringBuilder(); var errors = new System.Text.StringBuilder();
            using (var process = new System.Diagnostics.Process()) {
                process.StartInfo = new System.Diagnostics.ProcessStartInfo(tool, arguments) {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = new System.Text.UTF8Encoding(false), StandardErrorEncoding = new System.Text.UTF8Encoding(false)
                };
                process.OutputDataReceived += delegate(object sender, System.Diagnostics.DataReceivedEventArgs e) { if (e.Data != null) lock(text) text.AppendLine(e.Data); };
                process.ErrorDataReceived += delegate(object sender, System.Diagnostics.DataReceivedEventArgs e) { if (e.Data != null) lock(errors) errors.AppendLine(e.Data); };
                try {
                    process.Start(); process.BeginOutputReadLine(); process.BeginErrorReadLine();
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    while (!process.WaitForExit(50)) {
                        if (cancelled()) throw new OperationCanceledException();
                        if (watch.ElapsedMilliseconds > timeout) throw new TimeoutException("Preview keyframe probe timed out");
                    }
                    process.WaitForExit();
                    if (process.ExitCode != 0) throw new InvalidDataException("Preview keyframe probe failed: " + errors.ToString());
                    return text.ToString();
                } finally { try { if (!process.HasExited) { process.Kill(); process.WaitForExit(2000); } } catch { } }
            }
        }
        internal static void ShiftExternalAss(string path, IDictionary<string,string> state)
        {
            double offset = ParseNumber(Get(state,"FG_PREVIEW_SUB_OFFSET"));
            if (offset <= 0) return;
            var lines = new List<string>();
            foreach (string line in File.ReadAllLines(path)) {
                if (!line.StartsWith("Dialogue:", StringComparison.OrdinalIgnoreCase)) { lines.Add(line); continue; }
                string[] fields = line.Split(new char[] { ',' }, 10);
                TimeSpan begin, end;
                if (fields.Length < 10 || !TimeSpan.TryParse(fields[1],System.Globalization.CultureInfo.InvariantCulture,out begin) ||
                    !TimeSpan.TryParse(fields[2],System.Globalization.CultureInfo.InvariantCulture,out end)) throw new InvalidDataException("Invalid ASS dialogue timestamp");
                double first = begin.TotalSeconds - offset, last = end.TotalSeconds - offset;
                if (last <= 0) continue;
                fields[1] = AssTime(Math.Max(0,first)); fields[2] = AssTime(last);
                lines.Add(string.Join(",",fields));
            }
            File.WriteAllLines(path,lines.ToArray(),new System.Text.UTF8Encoding(false));
        }
        private static string AssTime(double seconds)
        {
            long cs = (long)Math.Round(seconds * 100);
            return (cs/360000).ToString() + ":" + ((cs/6000)%60).ToString("00") + ":" + ((cs/100)%60).ToString("00") + "." + (cs%100).ToString("00");
        }
    }

    internal sealed class BridgePreparedExecution
    {
        public BridgeExecutionRequest ExecutionRequest { get; private set; }
        public bool NoReencode { get; private set; }
        public string ToolPath { get; private set; }
        public IList<string> InputFiles { get; private set; }

        public BridgePreparedExecution(BridgeExecutionRequest executionRequest, bool noReencode, string toolPath, IList<string> inputFiles)
        {
            ExecutionRequest = executionRequest;
            SharedGrainCore.Attach(executionRequest,noReencode);
            NoReencode = noReencode;
            ToolPath = toolPath ?? "";
            InputFiles = inputFiles;
        }
    }

    // Task construction for direct Native requests. Name retained for source/build compatibility.
    internal static class BridgeRequestPreparationCore
    {
        public static BridgeTaskRequest CreateTask(BridgePreparedExecution prepared, double recommendedOutputFps)
        {
            if (prepared == null) throw new ArgumentNullException("prepared");
            if (prepared.ExecutionRequest == null) throw new ArgumentException("ExecutionRequest is required.", "prepared");

            NativeProcessPolicy.ValidateRequest(prepared.ExecutionRequest);
            BridgeTaskRequest taskRequest = new BridgeTaskRequest();
            taskRequest.NativeBackend = true;
            taskRequest.ExecutionRequest = prepared.ExecutionRequest;
            taskRequest.NoReencode = prepared.NoReencode;
            taskRequest.RecommendedOutputFps = recommendedOutputFps;
            return taskRequest;
        }
    }
    // GPU Zero-Copy II: operate on the final production graph, after HDR/timeline
    // preparation. Only transfers and equivalent 4:2:0 storage layouts are changed.
    // Existing complex/piped/independent GPU routes are never rewritten here.
    internal static class OrdinaryGpuTransportCore
    {
        internal sealed class Plan
        {
            internal List<string> Arguments;
            internal bool ResidentSource, ResidentEncoder, VulkanInterop;
            internal int Fused;
            internal List<string> ProofFilters;
            internal bool ProofIdentity;
            internal int ProofDepth;
            internal int OutputDepth;
            internal string Description {
                get { return "source="+(ResidentSource?"NVDEC CUDA":"original")+
                    "; encoder="+(ResidentEncoder?"CUDA":"original")+
                    "; fused Vulkan boundaries="+Fused.ToString(CultureInfo.InvariantCulture); }
            }
        }

        static int Unique(List<string> a,params string[] keys)
        {
            int index=-1;
            for(int i=0;i<a.Count;i++)
                if(Array.IndexOf(keys,a[i])>=0) { if(index>=0)return -1;index=i; }
            return index>=0&&index+1<a.Count?index:-1;
        }

        static int Depth(string format)
        {
            if(format=="p010le"||format=="yuv420p10le")return 10;
            if(format=="nv12"||format=="yuv420p")return 8;
            return 0;
        }

        static string Format(string token)
        {
            if(token.StartsWith("format=pix_fmts=",StringComparison.Ordinal))return token.Substring(16);
            return token.StartsWith("format=",StringComparison.Ordinal)?token.Substring(7):"";
        }

        static bool Metadata(string token)
        {
            // These filters retain the AVFrame hardware backing; do not remove
            // or reorder them. No spatial, range conversion or pixel filter.
            return token=="null"||token.StartsWith("setparams=",StringComparison.Ordinal)||
                token.StartsWith("setpts=",StringComparison.Ordinal)||token.StartsWith("settb=",StringComparison.Ordinal)||
                token.StartsWith("setsar=",StringComparison.Ordinal)||token.StartsWith("setdar=",StringComparison.Ordinal)||
                token.StartsWith("setfield=",StringComparison.Ordinal)||token.StartsWith("sidedata=mode=delete:type=",StringComparison.Ordinal)||
                token.StartsWith("fps=",StringComparison.Ordinal);
        }

        static bool Split(string body,out List<string> filters)
        {
            filters=new List<string>(); int start=0;bool quote=false,escape=false;
            for(int i=0;i<body.Length;i++) {
                char c=body[i];
                if(escape){escape=false;continue;}
                if(c=='\\'){escape=true;continue;}
                if(c=='\''){quote=!quote;continue;}
                if(!quote&&(c=='['||c==']'||c==';'))return false;
                if(!quote&&c==','){
                    if(i==start)return false;
                    filters.Add(body.Substring(start,i-start));start=i+1;
                }
            }
            if(quote||escape||start>=body.Length)return false;
            filters.Add(body.Substring(start));return true;
        }

        // libplacebo is already doing these exact operations; don't substitute
        // a scaler/tone curve, alter explicit color parameters or admit arbitrary
        // custom shaders. The format option must describe its existing surface.
        static string VulkanFormat(string token)
        {
            if(!token.StartsWith("libplacebo=",StringComparison.Ordinal))return "";
            if(token.Contains("custom_shader")||token.Contains("lut=")||token.Contains("lut_type="))return "";
            var match=System.Text.RegularExpressions.Regex.Match(token,@"(?:^|:)format=(p010le|yuv420p10le|nv12|yuv420p)(?=:|$)");
            return match.Success?match.Groups[1].Value:"";
        }

        // A run of metadata and layout-only format filters may be removed
        // from a download/upload boundary, but a depth change is a hard stop.
        static bool LayoutRun(List<string> filters,int start,int end,int depth,out List<string> kept)
        {
            kept=new List<string>();bool layout=false;
            for(int j=start;j<end;j++){
                string format=Format(filters[j]);
                if(format.Length>0){if(Depth(format)!=depth)return false;layout=true;}
                else if(Metadata(filters[j]))kept.Add(filters[j]);
                else return false;
            }
            return layout;
        }

        internal static Plan TryPlan(IList<string> original,string sourcePixelFormat,bool cudaSource,bool allowDepthProof)
        {
            var a=new List<string>(original);
            int first=a.IndexOf("-i"),graph=Unique(a,"-filter_complex"),pixel=Unique(a,"-pix_fmt","-pix_fmt:v","-pix_fmt:v:0");
            int codec=Unique(a,"-c:v","-c:v:0","-codec:v","-codec:v:0");
            if(first<0||graph<first||pixel<graph||codec<graph||a.Contains("-hwaccel_output_format")||
                a.Contains("-vf")||a.Contains("-filter:v")||a.Contains("-filter_complex_script"))return null;
            string encoder=a[codec+1],outFormat=a[pixel+1];int outputDepth=Depth(outFormat);
            if(!(encoder=="hevc_nvenc"||encoder=="av1_nvenc"||encoder=="h264_nvenc")||
                outputDepth==0||(encoder=="h264_nvenc"?outputDepth!=8:outputDepth!=10))return null;
            int maps=0;
            for(int i=graph+2;i+1<a.Count;i++)if(a[i]=="-map"){
                if(a[i+1]=="[vout]")maps++;
                else if(a[i+1].Contains(":v")||a[i+1].StartsWith("[",StringComparison.Ordinal))return null;
            }
            if(maps!=1)return null;
            string g=a[graph+1];
            const string head="[0:v:0]",tail="[vout]";
            if(!g.StartsWith(head,StringComparison.Ordinal)||!g.EndsWith(tail,StringComparison.Ordinal))return null;
            List<string> filters;
            if(!Split(g.Substring(head.Length,g.Length-head.Length-tail.Length),out filters))return null;
            // Any pre-existing GPU direct, interpolation, or hardware derivation
            // belongs to its already qualified production route.
            foreach(string token in filters)
                if(token.Contains("hwupload=")||token.Contains("hwmap")||token.Contains("scale_cuda=")||
                    token.Contains("fruc_")||token.Contains("rife_")||token.Contains("bwdif_"))return null;
            var result=new Plan{Arguments=a};
            int sourceDepth=Depth(sourcePixelFormat),firstUpload=filters.IndexOf("hwupload");
            List<string> retained;
            // P1: same-depth NVDEC frames can enter NVENC or the first Vulkan
            // filter without a host layout conversion. Never change bit depth
            // (e.g. the existing ordinary 8 -> 10 bit swscale conversion).
            if(cudaSource&&sourceDepth>0&&a.Contains("-hwaccel")&&
                a[a.IndexOf("-hwaccel")+1]=="cuda")
            {
                if(firstUpload<0&&sourceDepth==outputDepth&&LayoutRun(filters,0,filters.Count,sourceDepth,out retained)){
                    retained.Insert(0,"scale_cuda=format="+(sourceDepth==10?"p010le":"nv12"));
                    filters=retained;result.ResidentSource=true;result.ResidentEncoder=true;
                } else if(firstUpload<0&&allowDepthProof&&sourceDepth==8){
                    // Ordinary 8-bit sources commonly feed HEVC/AV1 Main10,
                    // or FGS's existing intermediate P010 -> H.264 8-bit graph.
                    // The candidate is NOT admitted without the exhaustive
                    // code-value/phase proof on this exact CUDA tool.
                    var converted=new List<string>{"scale_cuda=format=nv12"};
                    var proof=new List<string>();int depth=sourceDepth;bool valid=true,changed=false;
                    foreach(string token in filters){
                        string format=Format(token);
                        if(format.Length>0){
                            int next=Depth(format);
                            if(next==0){valid=false;break;}
                            proof.Add(token);
                            if(next!=depth){
                                if(outputDepth!=8)converted.Add("scale_cuda=format="+(next==10?"p010le":"nv12"));
                                changed=true;depth=next;
                            }
                        } else if(Metadata(token)){
                            converted.Add(token);
                            if(token.StartsWith("setparams=",StringComparison.Ordinal))proof.Add(token);
                        } else {valid=false;break;}
                    }
                    if(valid&&changed&&depth==outputDepth){
                        result.ProofFilters=proof;result.ProofDepth=sourceDepth;result.OutputDepth=outputDepth;
                        // For an 8 -> 10 -> 8 roundtrip, prove the original
                        // output against a same-depth CUDA surface instead of
                        // introducing a different pair of rounding conversions.
                        result.ProofIdentity=outputDepth==8;
                        filters=converted;result.ResidentSource=true;result.ResidentEncoder=true;
                    }
                } else if(firstUpload>0&&firstUpload+1<filters.Count&&VulkanFormat(filters[firstUpload+1]).Length>0&&
                    LayoutRun(filters,0,firstUpload,sourceDepth,out retained)&&
                    // The reference uploader must already have the matching
                    // semiplanar layout, not a depth/chroma conversion.
                    Format(filters[firstUpload-1])==(sourceDepth==10?"p010le":"nv12")){
                    retained.Insert(0,"scale_cuda=format="+(sourceDepth==10?"p010le":"nv12"));
                    filters.RemoveRange(0,firstUpload);filters.InsertRange(0,retained);
                    result.ResidentSource=true;result.VulkanInterop=true;
                }
            }
            // P2: only fuse consecutive libplacebo segments separated by an
            // identical-depth 4:2:0 download/layout/upload. Keep any metadata
            // filters, the two algorithms and their order exactly as before.
            for(int j=0;j+2<filters.Count;j++){
                string format=VulkanFormat(filters[j]);int depth=Depth(format);
                if(depth==0||filters[j+1]!="hwdownload"||Format(filters[j+2])!=format)continue;
                int k=j+2;
                for(;k<filters.Count;k++){
                    if(filters[k]=="hwupload")break;
                    if((Format(filters[k]).Length>0&&Depth(Format(filters[k]))==depth)||Metadata(filters[k]))continue;
                    break;
                }
                if(k+1<filters.Count&&filters[k]=="hwupload"&&VulkanFormat(filters[k+1]).Length>0&&
                    LayoutRun(filters,j+2,k,depth,out retained)){
                    filters.RemoveRange(j+1,k-j);filters.InsertRange(j+1,retained);
                    result.Fused++;
                }
            }
            // Terminal P010 Vulkan surface -> NVENC. Keep existing libplacebo
            // output formats: planar resize output is NOT reinterpreted as P010.
            // HEVC/AV1 Main10 only; H.264's existing 10 -> 8 conversion remains.
            for(int j=filters.Count-3;j>=0;j--){
                if(VulkanFormat(filters[j])!="p010le"||filters[j+1]!="hwdownload"||
                    Format(filters[j+2])!="p010le"||outputDepth!=10)continue;
                if(!LayoutRun(filters,j+2,filters.Count,10,out retained))continue;
                filters.RemoveRange(j+1,filters.Count-j-1);
                filters.AddRange(retained);filters.Add("hwupload=derive_device=cuda");
                result.ResidentEncoder=true;result.VulkanInterop=true;break;
            }
            if(!result.ResidentSource&&!result.ResidentEncoder&&result.Fused==0)return null;
            if(result.VulkanInterop){
                int device=Unique(a,"-init_hw_device"),filterDevice=Unique(a,"-filter_hw_device");
                if(device<0||filterDevice<0||device>=first||filterDevice>=first||
                    !a[device+1].StartsWith("vulkan=",StringComparison.Ordinal))return null;
                string spec=a[device+1];
                if(spec.Contains(",")&&!spec.EndsWith(G04cLutCore.DirectDeviceFlags,StringComparison.Ordinal))return null;
                if(!spec.Contains(","))a[device+1]+=G04cLutCore.DirectDeviceFlags;
            }
            a[graph+1]=head+string.Join(",",filters.ToArray())+tail;
            if(result.ResidentEncoder)a.RemoveRange(pixel,2);
            if(result.ResidentSource){
                int input=a.IndexOf("-i");
                a.InsertRange(input,new[]{"-hwaccel_output_format","cuda"});
            }
            return result;
        }

        // Probe only the exact candidate graph against the actual source/tool.
        // No mux, source modification, or change of the selected HW encoder.
        // A rejected optimization restores the old hardware/CPU-filter graph;
        // failures after real encoding starts are never retried as software.
        internal static List<string> ProbeArguments(Plan plan)
        {
            var a=plan.Arguments;
            int graph=a.IndexOf("-filter_complex"),codec=Unique(a,"-c:v","-c:v:0","-codec:v","-codec:v:0");
            var probe=new List<string>{"-hide_banner","-nostdin","-loglevel","error","-nostats","-progress","pipe:1"};
            for(int i=0;i<graph;i++){
                if(a[i]=="-hide_banner"||a[i]=="-stats"||a[i]=="-nostats"||a[i]=="-n"||a[i]=="-y")continue;
                if(a[i]=="-progress"||a[i]=="-stats_period"||a[i]=="-loglevel"||a[i]=="-v"){i++;continue;}
                probe.Add(a[i]);
            }
            string encoding=a[codec+1];
            probe.AddRange(new[]{"-filter_complex",a[graph+1],"-map","[vout]","-an","-sn","-dn","-c:v",encoding,"-gpu","0","-preset","p1"});
            int pixel=Unique(a,"-pix_fmt","-pix_fmt:v","-pix_fmt:v:0");
            if(pixel>=0)probe.AddRange(new[]{"-pix_fmt",a[pixel+1]});
            if(encoding=="hevc_nvenc")probe.AddRange(new[]{"-profile:v","main10"});
            if(encoding=="av1_nvenc")probe.AddRange(new[]{"-highbitdepth","1"});
            probe.AddRange(new[]{"-frames:v","3","-fps_mode:v","passthrough","-f","null","-"});
            return probe;
        }

        // A completed null encode of the exact graph must produce a real frame.
        // The CUDA-only scale_cuda filter (and explicit hwaccel_output_format)
        // makes a CPU decode fallback impossible on every ResidentSource plan.
        // Do not depend on a version-specific debug line or a bounded trace.
        internal static bool ProbeCompleted(string evidence)
        {
            if(string.IsNullOrEmpty(evidence))return false;
            var lines=evidence.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
            int frames=0;
            foreach(string line in lines){
                string value=line.Trim();
                if(value.StartsWith("frame=",StringComparison.Ordinal)){
                    int n;
                    frames=int.TryParse(value.Substring(6).Trim(),NumberStyles.Integer,CultureInfo.InvariantCulture,out n)?n:0;
                }
                if(value=="progress=end")return frames>0&&frames<=3;
            }
            return false;
        }

        static readonly object ClockLock=new object();
        static readonly Dictionary<string,bool> ClockOptions=new Dictionary<string,bool>(StringComparer.Ordinal);
        static bool TryClockOption(string tool,out bool supported)
        {
            string key=HardwareCapabilityCore.ToolStamp(tool);
            lock(ClockLock){
                if(ClockOptions.TryGetValue(key,out supported))return true;
                string output,reason;
                supported=false;
                if(!SharedFrucCore.Run(tool,"-hide_banner -h muxer=matroska",5000,out output,out reason)||
                    output.IndexOf("Muxer matroska",StringComparison.OrdinalIgnoreCase)<0)return false;
                supported=System.Text.RegularExpressions.Regex.IsMatch(output,@"(?m)^\s*-timestamp_scale\s+");
                ClockOptions[key]=supported;return true;
            }
        }

        internal static bool MatroskaOutput(List<string> args)
        {
            int graph=args.IndexOf("-filter_complex"),format=args.LastIndexOf("-f");
            if(graph<0||args.Count<2)return false;
            if(format>graph&&format+1<args.Count-1)return args[format+1]=="matroska";
            return string.Equals(Path.GetExtension(args[args.Count-1]),".mkv",StringComparison.OrdinalIgnoreCase);
        }

        internal static bool PreserveMatroskaClock(List<string> args,bool originalOption,bool candidateOption)
        {
            if(!MatroskaOutput(args)||originalOption==candidateOption)return true;
            if(!candidateOption)return false;
            if(!args.Contains("-timestamp_scale"))args.InsertRange(args.Count-1,new[]{"-timestamp_scale","1000000"});
            return true;
        }

        static readonly object ProofLock=new object();
        static readonly Dictionary<string,bool> DepthProofs=new Dictionary<string,bool>(StringComparer.Ordinal);

        static string Digest(string tool,string source,string filter)
        {
            string output,reason;
            var args=new List<string>{"-hide_banner","-nostdin","-v","error","-f","lavfi","-i",source,
                "-vf",filter,"-frames:v","1","-an","-c:v","rawvideo","-threads:v","1","-f","framemd5","-"};
            if(!SharedFrucCore.Run(tool,SharedFrucCore.JoinArguments(args),15000,out output,out reason))return "";
            var m=System.Text.RegularExpressions.Regex.Match(output,@"(?m)^\s*0,.*?,\s*([a-fA-F0-9]{32})\s*$");
            return m.Success?m.Groups[1].Value:"";
        }

        // Exhaustively sample the 8-bit code domain at each 8x8 dither phase
        // in every plane. This uses the release FFmpeg's own swscale and
        // scale_cuda, not a substituted conversion algorithm or patched build.
        static bool ProveDepth(string tool,Plan plan)
        {
            if(plan.ProofFilters==null)return true;
            string key=HardwareCapabilityCore.ToolStamp(tool)+"|"+VulkanDevicePolicy.DeviceName+"|"+
                string.Join(",",plan.ProofFilters.ToArray())+"|"+plan.OutputDepth.ToString(CultureInfo.InvariantCulture)+"|"+plan.ProofIdentity;
            lock(ProofLock){
                bool cached;if(DepthProofs.TryGetValue(key,out cached))return cached;
                string source="nullsrc=s=512x512:r=1,format=yuv420p,geq=lum='mod(floor(X/8)+64*floor(Y/8),256)':cb='mod(floor(X/8)+32*floor(Y/8)+37,256)':cr='mod(floor(X/8)+32*floor(Y/8)+113,256)',format=nv12";
                string canonical=plan.OutputDepth==10?"yuv420p10le":"yuv420p";
                string surface=plan.OutputDepth==10?"p010le":"nv12";
                foreach(string range in new[]{"tv","pc"}){
                    string tags="setparams=range="+range+":color_primaries=bt709:color_trc=bt709:colorspace=bt709";
                    var gpu=new List<string>{tags,"hwupload_cuda=device=0","scale_cuda=format=nv12"};int depth=plan.ProofDepth;
                    foreach(string token in plan.ProofFilters){
                        string format=Format(token);
                        if(format.Length==0){gpu.Add(token);continue;}
                        int next=Depth(format);
                        if(next!=depth&&!plan.ProofIdentity){gpu.Add("scale_cuda=format="+(next==10?"p010le":"nv12"));depth=next;}
                    }
                    gpu.Add("hwdownload");gpu.Add("format="+surface);gpu.Add("format="+canonical);
                    string cpu=Digest(tool,source,tags+","+string.Join(",",plan.ProofFilters.ToArray())+",format="+canonical);
                    string cuda=Digest(tool,source,string.Join(",",gpu.ToArray()));
                    if(cpu.Length==0||cpu!=cuda){DepthProofs[key]=false;return false;}
                }
                DepthProofs[key]=true;return true;
            }
        }

        internal static bool TrySelect(string tool,string arguments,BridgeExecutionRequest request,
            out string selectedTool,out string selectedArguments,out string notice)
        {
            selectedTool=tool;selectedArguments=arguments;notice="";
            MediaProbeInfo info=request.ZeroCopySource;
            if(info==null||info.IsInterlaced||Environment.GetEnvironmentVariable("FGS_ZERO_COPY_II")=="0"||
                !Path.GetFileName(tool).Equals("ffmpeg.exe",StringComparison.OrdinalIgnoreCase))return false;
            var a=HardwareDecodeCore.SplitArguments(arguments);
            int first=a.IndexOf("-i");
            if(first<0||first+1>=a.Count||!HardwareDecodeCore.MatchesSource(a[first+1],info.PathValue))return false;
            // Keep all original input options and independently demuxed streams.
            string baseline=HardwareDecodeCore.ApplyArguments(tool,arguments,request.Environment);
            bool cuda=HardwareDecodeCore.ProducerBackend(info.PathValue,request.Environment)=="cuda";
            var original=HardwareDecodeCore.SplitArguments(baseline);
            Plan plan=TryPlan(original,info.PixelFormat,cuda,false);
            if(plan==null&&cuda)plan=TryPlan(original,info.PixelFormat,cuda,true);
            if(plan==null)return false;
            string candidateTool=tool;
            try{
                if(plan.VulkanInterop){
                    candidateTool=FgsConfig.SelectGraphFfmpeg(request.SourceConfigRoot,request.Environment,tool,
                        "Vulkan/CUDA interop (disable_host_image_copy)");
                    NativeProcessPolicy.ValidateTool(candidateTool);
                    NvencRateControlCore.RequireSupport(candidateTool,request.Environment);
                }
                // Special FFmpeg can use a newer automatically chosen MKV
                // timebase. Preserve Stable's fixed 1 ms mux clock when the
                // optimizer switches tools; never change an explicit clock.
                if(!string.Equals(tool,candidateTool,StringComparison.OrdinalIgnoreCase)&&MatroskaOutput(plan.Arguments)){
                    bool oldClock,newClock;
                    if(!TryClockOption(tool,out oldClock)||!TryClockOption(candidateTool,out newClock)||
                        !PreserveMatroskaClock(plan.Arguments,oldClock,newClock)){
                        notice="[GPU Zero-Copy II] Matroska mux clock compatibility not verified; original graph retained.";
                        return false;
                    }
                }
                if(!ProveDepth(candidateTool,plan)){
                    notice="[GPU Zero-Copy II] depth conversion equivalence not established on this FFmpeg/CUDA device; original graph retained.";
                    return false;
                }
                string evidence,reason;
                if(!SharedFrucCore.Run(candidateTool,SharedFrucCore.JoinArguments(ProbeArguments(plan)),15000,out evidence,out reason)||
                    !ProbeCompleted(evidence)){
                    notice="[GPU Zero-Copy II] candidate transport probe not admitted; original hardware encode graph retained: "+(string.IsNullOrEmpty(reason)?"candidate probe did not report a completed positive frame count":reason);
                    return false;
                }
            }catch(Exception ex){
                notice="[GPU Zero-Copy II] candidate transport unavailable; original hardware encode graph retained: "+ex.Message;
                return false;
            }
            selectedTool=candidateTool;selectedArguments=SharedFrucCore.JoinArguments(plan.Arguments);
            notice="[GPU Zero-Copy II] active; "+plan.Description+"; candidate source/encoder probe passed."+(plan.ProofFilters==null?"":"; TV/PC exhaustive 8-bit conversion proof passed.");
            return true;
        }
    }

    // The original hardware decoder returns normal CPU frames unless the final
    // ordinary transport optimizer can admit a GPU-resident path.
    internal static class HardwareDecodeCore
    {
        private static string Get(IDictionary<string,string> s,string k) {string v;return s!=null&&s.TryGetValue(k,out v)?v??"":"";}
        internal static string FileSuffix(IDictionary<string,string> s) {return Get(s,"FG_HWD_PLAN").Length>0?"_HWD_PLAN_"+Get(s,"FG_HWD_PLAN"):Get(s,"FG_HWD_BACKEND").Length>0?"_HWD":"";}
        internal static string ProducerBackend(string input,IDictionary<string,string> s)
        {return Same(input,Get(s,"FG_HWD_SOURCE"))?Get(s,"FG_HWD_BACKEND"):"";}
        internal static bool MatchesSource(string a,string b) { return Same(a,b); }
        private static bool Same(string a,string b)
        {if(string.IsNullOrEmpty(a)||string.IsNullOrEmpty(b))return false;try{return string.Equals(Path.GetFullPath(a),Path.GetFullPath(b),StringComparison.OrdinalIgnoreCase);}catch{return false;}}
        internal static string Quote(string s)
        {
            var b=new System.Text.StringBuilder("\"");int slashes=0;
            foreach(char c in s){if(c=='\\'){slashes++;continue;}if(c=='"'){b.Append('\\',slashes*2+1);b.Append(c);}else {b.Append('\\',slashes);b.Append(c);}slashes=0;}
            b.Append('\\',slashes*2);return b.Append('"').ToString();
        }
        internal static List<string> SplitArguments(string command)
        {
            var result=new List<string>();foreach(var token in Tokens(command))result.Add(token.Value);return result;
        }
        private sealed class Token {internal string Value;internal int Start;}
        private static List<Token> Tokens(string args)
        {
            var result=new List<Token>();int i=0;
            while(i<args.Length){while(i<args.Length&&char.IsWhiteSpace(args[i]))i++;if(i==args.Length)break;
                int start=i;bool quoted=false;var b=new System.Text.StringBuilder();
                while(i<args.Length&&(quoted||!char.IsWhiteSpace(args[i]))){int slashes=0;while(i<args.Length&&args[i]=='\\'){slashes++;i++;}
                    if(i<args.Length&&args[i]=='"'){b.Append('\\',slashes/2);if(slashes%2==1)b.Append('"');else quoted=!quoted;i++;}
                    else {b.Append('\\',slashes);if(i<args.Length&&(quoted||!char.IsWhiteSpace(args[i])))b.Append(args[i++]);}}
                result.Add(new Token{Value=b.ToString(),Start=start});}
            return result;
        }
        private static int SourceAt(string args,string source)
        {
            var t=Tokens(args);int inputIndex=0;
            // Source video is input zero in native FFmpeg stages. Later original inputs
            // supply audio/subtitles beside a pipe or processed workfile and must stay untouched.
            for(int i=0;i+1<t.Count;i++){
                if((t[i].Value=="-c:v"||t[i].Value=="-codec:v"||t[i].Value=="-c")&&t[i+1].Value=="copy")return -1;
            }
            for(int i=0;i+1<t.Count;i++)if(t[i].Value=="-i"){
                if(inputIndex==0&&Same(t[i+1].Value,source))return t[i].Start;inputIndex++;
            }
            return -1;
        }
        internal static string ApplyArguments(string tool,string args,IDictionary<string,string> state)
        {
            // R17 only: a qualified S4 source upload can receive downloaded decoder frames.
            if(Get(state,"FG_S4_GPU_BORDER_ACTIVE")=="1"&&Get(state,"FG_S4_HWD_SOURCE_READY")!="1")return args;
            string backend=Get(state,"FG_HWD_BACKEND");
            if(backend.Length==0||!Path.GetFileName(tool).Equals("ffmpeg.exe",StringComparison.OrdinalIgnoreCase))return args;
            if(backend!="cuda"&&backend!="d3d11va")throw new InvalidOperationException("Invalid hardware decode backend");
            int at=SourceAt(args,Get(state,"FG_HWD_SOURCE"));
            return at<0?args:args.Insert(at,"-hwaccel "+backend+" ");
        }
        private static bool Run(string tool,string args,string appdata,out string detail)
        {
            detail="";var lines=new System.Text.StringBuilder();object gate=new object();
            try {using(var p=new System.Diagnostics.Process()){
                p.StartInfo=new System.Diagnostics.ProcessStartInfo(tool,args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=Path.GetDirectoryName(tool)};
                if(!string.IsNullOrEmpty(appdata))p.StartInfo.EnvironmentVariables["APPDATA"]=appdata;
                var stdoutDone=new System.Threading.ManualResetEvent(false);var stderrDone=new System.Threading.ManualResetEvent(false);
                System.Diagnostics.DataReceivedEventHandler receive=delegate(object sender,System.Diagnostics.DataReceivedEventArgs e){if(e.Data!=null)lock(gate){if(lines.Length<262144)lines.AppendLine(e.Data);}};
                p.ErrorDataReceived+=delegate(object sender,System.Diagnostics.DataReceivedEventArgs e){if(e.Data==null)stderrDone.Set();else receive(sender,e);};
                p.OutputDataReceived+=delegate(object sender,System.Diagnostics.DataReceivedEventArgs e){if(e.Data==null)stdoutDone.Set();else receive(sender,e);};p.Start();p.BeginErrorReadLine();p.BeginOutputReadLine();
                // This probe owns no child processes. Bound indexing/driver stalls.
                if(!p.WaitForExit(20000)){try{p.Kill();}catch{}p.WaitForExit(2000);detail="probe timed out (20s)";return false;}
                // Async readers may still be draining after process exit; bounded joins only.
                stdoutDone.WaitOne(2000);stderrDone.WaitOne(2000);lock(gate)detail=lines.ToString();
                return p.ExitCode==0;
            }}catch(Exception ex){detail=ex.Message;return false;}
        }
        internal static bool Select(string root,string input,BridgeExecutionRequest request,IDictionary<string,string> state,
            out IDictionary<string,string> selected,out string notice)
        {
            selected=null;notice="[HWD] requested=off effective=software";
            if(Get(state,"FG_GPU_DECODE")!="1")return false;
            if(request!=null && request.Environment!=null && Get(request.Environment,"FG_S4_GPU_BORDER_ACTIVE")=="1"&&Get(request.Environment,"FG_S4_HWD_SOURCE_READY")!="1")
            {notice="[HWD] requested=on effective=software reason=S4 GPU border: use verified software decode before Vulkan->CUDA";return false;}
            if(NvencInterpolationCore.Enabled(state)){notice="[HWD] requested=on effective=software fallback=NVEncC interpolation uses explicit avsw; existing device-specific FFmpeg decode paths are unchanged";return false;}
            if(request.SuppressSourceAv1Grain){notice="[HWD] requested=on effective=software reason=external AV1 model replacement requires libdav1d filmgrain=0; GPU filters unchanged";return false;}
            if(Get(state,"FG_MODE")=="AV1BAKE"){notice="[HWD] requested=on effective=software reason=AV1 bake requires libdav1d software film-grain synthesis";return false;}
            bool bestSource=false;var tools=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if(request.DirectStages!=null)foreach(var stage in request.DirectStages){
                if(!string.IsNullOrEmpty(stage.PipeProducerArguments)){
                    var a=Tokens(stage.PipeProducerArguments);foreach(var token in a)if(token.Value.StartsWith("input=",StringComparison.Ordinal)&&Same(token.Value.Substring(6),input))
                    {
                        // EchoFG retains the SVP plan until final producer binding, but
                        // decodes with FFmpeg, not BestSource. Probe the actual decoder.
                        if(EchoBackendCore.Enabled(state))tools.Add(stage.ToolPath);else bestSource=true;
                    }
                }
                if(!string.IsNullOrEmpty(stage.DirectArguments)&&SourceAt(stage.DirectArguments,input)>=0&&Path.GetFileName(stage.ToolPath).Equals("ffmpeg.exe",StringComparison.OrdinalIgnoreCase))tools.Add(stage.ToolPath);
            }
            if(request.DirectStages==null||request.DirectStages.Count==0)if(SourceAt(request.DirectArguments??"",input)>=0&&Path.GetFileName(request.ToolPath).Equals("ffmpeg.exe",StringComparison.OrdinalIgnoreCase))tools.Add(request.ToolPath);
            if(!bestSource&&tools.Count==0){notice="[HWD] requested=on effective=software reason=no source-video decode stage";return false;}
            var errors=new List<string>();
            string sample="";
            try {
            if(bestSource){
                sample=Path.Combine(Path.GetTempPath(),"FGS_HWD_"+Guid.NewGuid().ToString("N")+".mkv");
                string ffmpeg=Path.Combine(new FgsConfig(root,null).Get("FFMPEG_DIR"),"ffmpeg.exe"), detail;
                if(!Run(ffmpeg,"-hide_banner -nostdin -v error -y -i "+Quote(input)+" -map 0:v:0 -t 2 -c copy -an -sn -dn "+Quote(sample),"",out detail)){
                    notice="[HWD] requested=on effective=software fallback=BestSource sample remux failed: "+detail;return false;
                }
            }
            foreach(string backend in new[]{"cuda","d3d11va"}) {
                bool ok=true;string detail="";
                foreach(string tool in tools){
                    bool decoded=Run(tool,"-hide_banner -nostdin -loglevel debug -hwaccel "+backend+" -i "+Quote(input)+" -map 0:v:0 -an -sn -dn -frames:v 1 -f null -","",out detail);
                    // Exit success alone can describe a software-only codec. Require FFmpeg's
                    // actual get_format hardware selection, not the requested command option.
                    string format=backend=="cuda"?"cuda":"d3d11";
                    if(!decoded||detail.IndexOf("Format "+format+" chosen by get_format",StringComparison.OrdinalIgnoreCase)<0){ok=false;break;}
                }
                if(ok&&bestSource){string dir=Path.Combine(root,"_OpenSVPFlow");
                    ok=Run(Path.Combine(dir,".venv","Scripts","vspipe.exe"),"--info --arg "+Quote("input="+sample)+" --arg "+Quote(MvuBackendCore.Enabled(state)?"plugin_path="+MvuBackendCore.Plugin(root):"plugin_dir="+Path.Combine(dir,"Plugins"))+" --arg hwd_probe=1 --arg hwdevice="+backend+" "+Quote(MvuBackendCore.Enabled(state)?MvuBackendCore.Script(root):Path.Combine(dir,"FilmGrain_OpenSVPFlow.vpy"))+" -",File.Exists(Path.Combine(dir,"_UserConfig","vapoursynth","vapoursynth.toml"))?Path.Combine(dir,"_UserConfig"):"",out detail);
                    ok=ok&&detail.Contains("[HWD] effective=BestSource/"+backend);
                }
                if(ok){selected=new Dictionary<string,string>(state,StringComparer.OrdinalIgnoreCase);selected["FG_HWD_BACKEND"]=backend;selected["FG_HWD_SOURCE"]=input;
                    notice="[HWD] requested=on effective="+(bestSource?"BestSource/":"FFmpeg/")+backend+" verified=first-frame; CPU-frame filter pipeline retained; output=_HWD";return true;}
                string flat=detail.Replace('\r',' ').Replace('\n',' ');if(flat.Length>1200)flat=flat.Substring(flat.Length-1200);
                errors.Add(backend+": "+flat);
            }
            notice="[HWD] requested=on effective=software fallback="+string.Join(" | ",errors.ToArray());return false;
            }catch(Exception ex){notice="[HWD] requested=on effective=software fallback=hardware probe failed: "+ex.Message;return false;}
            finally{if(sample.Length>0)try{File.Delete(sample);}catch{}}
        }
    }
}
