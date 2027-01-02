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
    internal static class NvencAqUiPolicy
    {
        internal static bool IsEnabled(bool ready, HardwareCapabilitySnapshot caps, bool temporal)
        {
            if (!ready || caps == null) return true;
            return (caps.Av1Available && (temporal ? caps.Av1TemporalAq : caps.Av1SpatialAq)) ||
                (caps.HevcAvailable && (temporal ? caps.HevcTemporalAq : caps.HevcSpatialAq)) ||
                (caps.H264Available && (temporal ? caps.H264TemporalAq : caps.H264SpatialAq));
        }
        internal static bool IsEnabled(bool ready, HardwareCapabilitySnapshot caps, bool temporal, bool h264)
        {
            if (!ready || caps == null) return true;
            return h264 ? caps.H264Available && (temporal ? caps.H264TemporalAq : caps.H264SpatialAq) :
                caps.HevcAvailable && (temporal ? caps.HevcTemporalAq : caps.HevcSpatialAq);
        }
    }

    internal sealed partial class MainForm
    {
        

        

        private void ShowAv1BakeDialog()
        {
            if(bridgeTaskCoordinator==null||bridgeTaskCoordinator.IsActive)return;
            if(!CanBakeQueuedAv1())return;
            var inputs=new List<string>();
            foreach(ListViewItem item in listFiles.Items){string path=item.Tag as string;if(IsPendingQueueFile(path))inputs.Add(path);}
            if(inputs.Count==0){FgsMessageBox.Show(this,lang.T("info.add_video"),Text);return;}
            foreach(string input in inputs){MediaProbeInfo info;if(!mediaProbeCache.TryGetValue(input,out info)){FgsMessageBox.Show(this,UiText("请等待输入媒体探测完成。", "Wait for input media probing."),Text);return;}}
            config.Load();
            using(var dlg=new SettingsDialogForm())using(var tips=new ThemeToolTip())
            {
                dlg.Text=UiText("AV1 颗粒烘焙 / 快捷转码", "AV1 grain bake / quick transcode");dlg.StartPosition=FormStartPosition.CenterParent;
                dlg.FormBorderStyle=FormBorderStyle.FixedDialog;dlg.MaximizeBox=false;dlg.MinimizeBox=false;dlg.ShowInTaskbar=false;
                dlg.ClientSize=new Size(780,590);UiTheme.SeedDialogColors(dlg,selectedDarkTheme);
                dlg.SuspendLayout();
                var description=new ThemeLabel{Text=UiText("将 AV1 成片转为 HEVC / H.264；源内 Film Grain 合成进输出像素。保留原文件。\n不额外加颗粒，不应用主界面的插帧、调色或字幕。HDR10 请选 HEVC Main10。", "Convert AV1 to HEVC / H.264 with existing film grain baked into pixels. Original is untouched.\nNo extra grain, interpolation, grading or subtitles. For HDR10 choose HEVC Main10."),Location=new Point(16,12),Size=new Size(745,55)};
                string[] codes={"X264","H264_NVENC","HEVC_NVENC","X265"};
                var encoder=new ThemeComboBox{Name="BAKE_ENCODER",DropDownStyle=ComboBoxStyle.DropDownList,Location=new Point(156,77),Size=new Size(604,26)};
                encoder.Items.AddRange(new object[]{"CPU x264 · H.264 8-bit","H.264 NVENC · 8-bit","HEVC NVENC · Main10","CPU x265 · HEVC Main10"});
                var rateMode=new ThemeComboBox{Name="BAKE_RATE_CONTROL",DropDownStyle=ComboBoxStyle.DropDownList,Location=new Point(156,113),Size=new Size(155,26)};
                rateMode.Items.AddRange(new object[]{"VBR","CQ / CRF"});
                var quality=new ThemeNumericUpDown{Name="BAKE_CQ",Minimum=1,Maximum=51,DecimalPlaces=1,Increment=1,Location=new Point(322,113),Size=new Size(90,26)};
                var auto=new ThemeCheckBox{Text=UiText("自动码率", "Auto bitrate"),Checked=config.GetBool("BAKE_AUTO_BITRATE"),Location=new Point(435,113),Size=new Size(115,26)};
                var bitrate=new ThemeNumericUpDown{Name="BAKE_BITRATE",Minimum=100,Maximum=500000,Value=Math.Max(100,Math.Min(500000,config.GetInt("BAKE_BITRATE",16000))),Increment=1000,Location=new Point(590,113),Size=new Size(170,26)};
                var rateSummary=new ThemeLabel{Location=new Point(16,151),Size=new Size(746,26),ForeColor=ColorMuted};
                var preset=new ThemeComboBox{Name="BAKE_NVENC_PRESET",DropDownStyle=ComboBoxStyle.DropDownList,Location=new Point(156,183),Size=new Size(155,26)};
                preset.Items.AddRange(new object[]{"p1","p2","p3","p4","p5","p6","p7"});
                var presetLabel=new ThemeLabel{Text="NVENC Preset",Location=new Point(16,187),Size=new Size(135,25)};
                var sfe=new ThemeCheckBox{Text=UiText("HEVC 多引擎", "HEVC split encode"),Location=new Point(347,183),Size=new Size(150,26)};
                var engines=new ThemeNumericUpDown{Name="BAKE_SFE",Minimum=2,Maximum=Math.Max(2,hardwareCaps==null?2:hardwareCaps.HevcSplitEncodeMaxEngines),Value=2,Location=new Point(516,183),Size=new Size(62,26)};
                var gpuDecode=new ThemeCheckBox{Name="BAKE_GPU_DECODE",Text=UiText("NVDEC 硬解（实验，需验证颗粒效果）", "NVDEC hardware decode (experimental; verify grain)"),Location=new Point(16,221),Size=new Size(545,28)};
                bool requestedGpu=config.GetBool("BAKE_GPU_DECODE");
                var routeNote=new ThemeLabel{Location=new Point(16,254),Size=new Size(746,32),ForeColor=ColorMuted};
                var editors=new EncoderOptionsEditor[4];
                for(int i=0;i<4;i++){
                    editors[i]=BuildEncoderOptions(i==2||i==3?"HEVC":"H264",i==0||i==3,tips);
                    editors[i].Surface.Location=new Point(16,314);editors[i].Surface.Width=724;
                    editors[i].Surface.Visible=false;dlg.Controls.Add(editors[i].Surface);
                }
                // Multi-pass x264/High10 require a different execution pipeline; keep the
                // current one-pass baked-grain contract and show those options disabled.
                ((ComboBox)editors[0].Fields["X264_RATE_MODE"]).Enabled=false;
                ((CheckBox)editors[0].Fields["H264_HIGH10"]).Enabled=false;
                var begin=new ThemeButton{Name="BAKE_START",Text=UiText("开始烘焙", "Start baking"),Location=new Point(538,541),Size=new Size(112,32)};
                var cancel=new ThemeButton{Text=lang.T("config.cancel"),Location=new Point(663,541),Size=new Size(96,32),DialogResult=DialogResult.Cancel};
                var advancedLabel=new ThemeLabel{Text=UiText("当前编码器高级参数（与普通编码设置共用）", "Advanced encoder settings (shared with normal encoding)"),Location=new Point(16,288),Size=new Size(738,22),ForeColor=ColorMuted};
                var memory=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                int oldIndex=-1;bool switching=false;
                Action saveCurrent=delegate{
                    if(oldIndex<0)return;string old=codes[oldIndex];
                    memory[old+"_RC"]=rateMode.SelectedIndex==1?"CQ":"VBR";
                    memory[old+"_CQ"]=quality.Value.ToString("0.0",CultureInfo.InvariantCulture);
                    if(old=="HEVC_NVENC"||old=="H264_NVENC")memory[old+"_PRESET"]=(string)preset.SelectedItem;
                    if(old=="HEVC_NVENC")memory[old+"_SFE"]=sfe.Checked?engines.Value.ToString(CultureInfo.InvariantCulture):"0";
                };
                Action refreshRate=delegate{
                    bool cq=rateMode.SelectedIndex==1;quality.Enabled=cq;auto.Enabled=!cq;bitrate.Enabled=!cq&&!auto.Checked;
                    if(cq){rateSummary.Text=UiText("固定质量模式：画质目标优先，输出大小随画面和颗粒而变化。", "Quality targeting; size varies with content and grain.");return;}
                    if(!auto.Checked){rateSummary.Text=UiText("手动目标码率（kbps），实际平均码率允许浮动。", "Manual target bitrate (kbps); actual average may vary.");return;}
                    int min=int.MaxValue,max=0;
                    foreach(string input in inputs){MediaProbeInfo info=mediaProbeCache[input];int rec=BitrateRecommendationCore.GetRecommendedBitrate((encoder.SelectedIndex==2||encoder.SelectedIndex==3)?1:2,info.Width,info.Height,BitrateRecommendationCore.ParseMediaFps(info),false);min=Math.Min(min,rec);max=Math.Max(max,rec);}
                    rateSummary.Text=min==max?UiText("逐文件自动目标码率：", "Auto target: ")+min+" kbps":UiText("逐文件自动目标范围：", "Per-file auto targets: ")+min+"–"+max+" kbps";
                };
                Action refreshEncoder=delegate{
                    if(switching)return;switching=true;
                    try{
                        saveCurrent();int index=encoder.SelectedIndex;string codec=codes[index];
                        string rcKey=codec=="X264"?"BAKE_X264_RATE_CONTROL":codec=="X265"?"BAKE_X265_RATE_CONTROL":codec=="HEVC_NVENC"?"BAKE_HEVC_RATE_CONTROL":"BAKE_H264_RATE_CONTROL";
                        string cqKey=codec=="X264"?"BAKE_X264_CRF":codec=="X265"?"BAKE_X265_CRF":codec=="HEVC_NVENC"?"BAKE_HEVC_CQ":"BAKE_H264_CQ";
                        string rc,cq;
                        if(!memory.TryGetValue(codec+"_RC",out rc))rc=config.Get(rcKey);
                        if(!memory.TryGetValue(codec+"_CQ",out cq))cq=config.Get(cqKey);
                        decimal numeric;if(!decimal.TryParse(cq,NumberStyles.Float,CultureInfo.InvariantCulture,out numeric))numeric=codec=="X264"?20:codec=="H264_NVENC"?20:22;
                        rateMode.SelectedIndex=rc=="CQ"?1:0;quality.Value=Math.Max(quality.Minimum,Math.Min(quality.Maximum,numeric));
                        foreach(var editor in editors)editor.Surface.Visible=false;
                        editors[index].Surface.Visible=true;
                        bool hasPreset=codec=="HEVC_NVENC"||codec=="H264_NVENC";preset.Visible=presetLabel.Visible=hasPreset;
                        if(hasPreset){string selected;if(!memory.TryGetValue(codec+"_PRESET",out selected))selected=config.Get(codec=="HEVC_NVENC"?"BAKE_HEVC_PRESET":"BAKE_H264_PRESET");int pi=preset.Items.IndexOf(selected);preset.SelectedIndex=pi>=0?pi:6;}
                        bool hevcNvenc=codec=="HEVC_NVENC";sfe.Visible=engines.Visible=hevcNvenc;
                        if(hevcNvenc){string saved;if(!memory.TryGetValue(codec+"_SFE",out saved))saved=config.Get("BAKE_HEVC_SFE");int count;if(!int.TryParse(saved,out count))count=0;
                            sfe.Enabled=hardwareCaps!=null&&hardwareCaps.HevcSplitEncodeMaxEngines>=2;
                            sfe.Checked=count>=2&&sfe.Enabled;engines.Value=Math.Max(engines.Minimum,Math.Min(engines.Maximum,count>=2?count:2));engines.Enabled=sfe.Checked;}
                        bool compatible=true,hdrUnsupported=false,gpuBitDepthConversion=false;
                        foreach(string input in inputs){MediaProbeInfo info=mediaProbeCache[input];compatible&=NativeAv1BakeCore.GpuDecodeCompatible(codec,info);if(info.IsHdr&&(codec=="X264"||codec=="H264_NVENC"))hdrUnsupported=true;if(codec=="HEVC_NVENC"&&info.PixelFormat=="yuv420p")gpuBitDepthConversion=true;}
                        gpuDecode.Enabled=compatible&&hardwareCapsReady;gpuDecode.Checked=gpuDecode.Enabled&&requestedGpu;
                        routeNote.Text=hdrUnsupported?UiText("队列中含 HDR：H.264 8-bit 不支持 HDR 直通，请改选 HEVC Main10。", "HDR inputs require HEVC Main10, not H.264 8-bit."):
                            codec=="X264"?UiText("x264 烘焙固定单遍 8-bit；多遍和 High10 控件已禁用。", "x264 bake is one-pass 8-bit; multi-pass and High10 are disabled."):
                            !compatible?UiText("此输入/输出存在位深转换：NVDEC 暂禁用，使用 libdav1d 合成颗粒。", "Bit-depth conversion: NVDEC disabled; libdav1d will synthesize grain."):
                            gpuBitDepthConversion?UiText("8-bit AV1 → HEVC Main10：勾选 NVDEC 后由 GPU 执行 NV12→P010 转换，并逐文件预检。", "8-bit AV1 → HEVC Main10: NVDEC uses GPU NV12-to-P010 conversion with per-file preflight."):
                            UiText("NVDEC 需逐文件硬解预检；无论软硬解，输出都会检查编码及 HDR 标记。", "NVDEC requires per-file preflight. Output codec and HDR tags are checked.");
                        begin.Enabled=!hdrUnsupported;
                        oldIndex=index;refreshRate();
                    }finally{switching=false;}
                };
                rateMode.SelectedIndexChanged+=delegate{if(!switching)refreshRate();};
                auto.CheckedChanged+=delegate{refreshRate();};
                sfe.CheckedChanged+=delegate{engines.Enabled=sfe.Checked;};
                gpuDecode.CheckedChanged+=delegate{if(!switching&&gpuDecode.Enabled)requestedGpu=gpuDecode.Checked;};
                encoder.SelectedIndexChanged+=delegate{refreshEncoder();};
                int initial=Array.IndexOf(codes,config.Get("BAKE_ENCODER"));encoder.SelectedIndex=initial>=0?initial:0;
                dlg.Controls.AddRange(new Control[]{description,new ThemeLabel{Text=UiText("视频编码器", "Video encoder"),Location=new Point(16,80),Size=new Size(135,25)},encoder,
                    new ThemeLabel{Text=UiText("码率控制", "Rate control"),Location=new Point(16,117),Size=new Size(135,25)},rateMode,quality,auto,bitrate,rateSummary,
                    presetLabel,preset,sfe,engines,gpuDecode,routeNote,advancedLabel,begin,cancel});
                tips.SetToolTip(gpuDecode,UiText("NVDEC 可在硬件中执行 AV1 颗粒合成，但仍需 RTX 4080 对比 libdav1d 验证；预检失败不静默回退。", "NVDEC supports AV1 film-grain synthesis; compare with libdav1d on RTX 4080. Failed preflight never falls back silently."));
                tips.SetToolTip(sfe,UiText("仅 HEVC NVENC、驱动和编码器支持分割并行时生效。", "Only available when HEVC NVENC split-frame encoding is supported."));
                dlg.CancelButton=cancel;
                AttachThemeWindow(dlg);
                dlg.ResumeLayout(true);
                begin.Click+=delegate{
                var tasks=new List<BridgeTaskRequest>();var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                bool trackingStarted=false;
                try
                {
                    queueHistory=new QueueCompletionHistory(chkQueueHistory!=null&&chkQueueHistory.Checked,false);
                    lock(queueClockSync){queueClock.Restart();queueClockStatus="";}
                    trackingStarted=true;
                    UpdateQueueElapsedLabel();
                    saveCurrent();int index=encoder.SelectedIndex;string codec=codes[index];
                    var advanced=editors[index].ReadValues();
                    if(codec=="X264"){advanced.Remove("X264_RATE_MODE");advanced.Remove("H264_HIGH10");}
                    foreach(string input in inputs)
                    {
                        var info=mediaProbeCache[input];double fps=BitrateRecommendationCore.ParseMediaFps(info);
                        long rate=auto.Checked?BitrateRecommendationCore.GetRecommendedBitrate((index==2||index==3)?1:2,info.Width,info.Height,fps,false):(long)bitrate.Value;
                        var state=new SortedDictionary<string,string>(StringComparer.OrdinalIgnoreCase){
                            {"FG_MODE","AV1BAKE"},{"FG_GRAIN_ENABLED","1"},{"FG_BAKE_ENCODER",codec},
                            {"FG_BAKE_BITRATE",rate.ToString(CultureInfo.InvariantCulture)},{"FG_BAKE_RATE_CONTROL",rateMode.SelectedIndex==1?"CQ":"VBR"},
                            {"FG_BAKE_CQ",quality.Value.ToString("0.0",CultureInfo.InvariantCulture)},
                            {"FG_BAKE_GPU_DECODE",gpuDecode.Checked?"1":"0"},{"FG_BAKE_SFE",codec=="HEVC_NVENC"&&sfe.Checked?engines.Value.ToString(CultureInfo.InvariantCulture):"0"},
                            {"FG_BAKE_PRESET",codec=="HEVC_NVENC"||codec=="H264_NVENC"?(string)preset.SelectedItem:""},
                            {"FG_AUDIO_MODE",config.Get("AUDIO_MODE")},{"FG_AUDIO_BITRATE",config.Get("AUDIO_BITRATE")},
                            {"FG_OUTPUT_MODE",config.Get("OUTPUT_MODE")},{"FG_OUTPUT_CUSTOM_DIR",config.Get("OUTPUT_CUSTOM_DIR")}};
                        string prefix=codec=="HEVC_NVENC"?"NVENC_HEVC":codec=="H264_NVENC"?"NVENC_H264":"";
                        if(prefix.Length>0){state["FG_BAKE_CQ_LIMIT_ENABLED"]=advanced[prefix+"_CQ_LIMIT_ENABLED"];state["FG_BAKE_CQ_MAXRATE"]=advanced[prefix+"_CQ_MAXRATE"];}
                        foreach(string key in new[]{"HEVC_MULTIPASS","H264_MULTIPASS","HEVC_BFRAMES","H264_BFRAMES","HEVC_BREF_MODE","H264_BREF_MODE","HEVC_LOOKAHEAD","H264_LOOKAHEAD","HEVC_SPATIAL_AQ","HEVC_TEMPORAL_AQ","H264_SPATIAL_AQ","H264_TEMPORAL_AQ","CPU_X265_PRESET","CPU_X265_THREADED_ME","CPU_X265_GRAIN_TUNE","X264_PRESET","X264_GRAIN_TUNE"})
                            state["FG_"+key]=advanced.ContainsKey(key)?advanced[key]:config.Get(key);
                        string output=Path.GetFullPath(NativeAv1BakeCore.OutputPath(input,state,rate,index==1));
                        if(!paths.Add(output))throw new IOException("Bake queue output collision: "+output);
                        BridgePreparedExecution prepared;string reason;
                        if(!NativeExecutionPreparationCore.TryPrepare(appRoot,input,info,state,hardwareCaps,false,out prepared,out reason))throw new InvalidOperationException(reason);
                        tasks.Add(BridgeRequestPreparationCore.CreateTask(prepared,fps));
                    }
                    var settings=new Dictionary<string,string>(advanced,StringComparer.OrdinalIgnoreCase);
                    settings["BAKE_ENCODER"]=codec;settings["BAKE_GPU_DECODE"]=requestedGpu?"true":"false";
                    settings["BAKE_AUTO_BITRATE"]=auto.Checked?"true":"false";settings["BAKE_BITRATE"]=bitrate.Value.ToString(CultureInfo.InvariantCulture);
                    foreach(string savedCodec in codes){string rc,cq;
                        if(memory.TryGetValue(savedCodec+"_RC",out rc))settings[savedCodec=="X264"?"BAKE_X264_RATE_CONTROL":savedCodec=="X265"?"BAKE_X265_RATE_CONTROL":savedCodec=="HEVC_NVENC"?"BAKE_HEVC_RATE_CONTROL":"BAKE_H264_RATE_CONTROL"]=rc;
                        if(memory.TryGetValue(savedCodec+"_CQ",out cq))settings[savedCodec=="X264"?"BAKE_X264_CRF":savedCodec=="X265"?"BAKE_X265_CRF":savedCodec=="HEVC_NVENC"?"BAKE_HEVC_CQ":"BAKE_H264_CQ"]=cq;
                        string p;if(memory.TryGetValue(savedCodec+"_PRESET",out p))settings[savedCodec=="HEVC_NVENC"?"BAKE_HEVC_PRESET":"BAKE_H264_PRESET"]=p;
                    }
                    string savedSfe;if(memory.TryGetValue("HEVC_NVENC_SFE",out savedSfe))settings["BAKE_HEVC_SFE"]=savedSfe;
                    config.Save(settings);
                    if(taskLog!=null)taskLog.Dispose();taskLog=new FullLogFileCore(appRoot,"Task",GetLogEntryLimit());fullLogErrorReported=false;
                    BeginTimelinePreparation(inputs.Count);
                    AppendTaskLog("[Task log] "+taskLog.FilePath+Environment.NewLine+"[AV1 Bake] build="+TestBuild+Environment.NewLine);
                    foreach(string input in inputs)AppendTaskLog("[AV1 Bake input] "+input+Environment.NewLine);
                    activeRunNativeBackend=true;activeRunCodecName="AV1 Bake";
                    submittedQueueFiles.Clear();foreach(string input in inputs)submittedQueueFiles.Add(input);
                    bridgeTaskCoordinator.SkipFailedFiles=config.GetBool("QUEUE_SKIP_FAILED");
                    RegisterQueueHistory(tasks);
                    bridgeTaskCoordinator.StartQueue(tasks);
                    dlg.DialogResult=DialogResult.OK;dlg.Close();
                }
                catch(Exception ex){
                    if(trackingStarted&&!bridgeTaskCoordinator.IsActive){
                        lock(queueClockSync){queueClock.Stop();queueClockStatus=UiText("未启动","Not started");}
                        UpdateQueueElapsedLabel();queueHistory=null;
                    }
                    foreach(var task in tasks)BridgeExecutionCore.CleanupTemporaryFiles(task.ExecutionRequest);
                    FgsMessageBox.Show(this,ex.Message,dlg.Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
                }
                };
                dlg.ShowDialog(this);
            }
        }

        private void ShowNetworkProxyDialog()
        {
            config.Load();
            using (Form dlg = new SettingsDialogForm())
            {
                dlg.Text = UiText("网络代理设置", "Network proxy settings");
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false; dlg.MinimizeBox = false; dlg.ShowInTaskbar = false;
                dlg.ClientSize = new Size(540, 245); dlg.Font = UiFont(9f, FontStyle.Regular);
                Label modeLabel = new ThemeLabel { Text = UiText("代理方式", "Proxy mode"), Left = 22, Top = 22, Width = 110, Height = 26, TextAlign = ContentAlignment.MiddleLeft };
                ComboBox mode = new ThemeComboBox { Left = 140, Top = 20, Width = 370, DropDownStyle = ComboBoxStyle.DropDownList };
                mode.Items.Add(new ProxyModeItem("SYSTEM", UiText("系统代理 / 环境变量", "System proxy / environment")));
                mode.Items.Add(new ProxyModeItem("CUSTOM", UiText("自定义 HTTP(S) 代理", "Custom HTTP(S) proxy")));
                mode.Items.Add(new ProxyModeItem("DIRECT", UiText("直连", "Direct connection")));
                string savedMode = config.Get("NETWORK_PROXY_MODE").ToUpperInvariant();
                int selected = savedMode == "CUSTOM" ? 1 : (savedMode == "DIRECT" ? 2 : 0); mode.SelectedIndex = selected;
                Label urlLabel = new ThemeLabel { Text = UiText("代理地址", "Proxy URL"), Left = 22, Top = 66, Width = 110, Height = 26, TextAlign = ContentAlignment.MiddleLeft };
                TextBox url = new ThemeTextBox { Left = 140, Top = 64, Width = 370, Text = config.Get("NETWORK_PROXY_URL") };
                Label help = new ThemeLabel { Left = 140, Top = 96, Width = 370, Height = 48, ForeColor = ColorMuted, Text = UiText("例如 http://127.0.0.1:7890。设置会用于 FGS 下载、安装向导及其子进程。", "Example: http://127.0.0.1:7890. Applies to FGS downloads, setup, and child processes.") };
                Label status = new ThemeLabel { Left = 140, Top = 144, Width = 370, Height = 24, ForeColor = ColorMuted, Text = "" };
                Button test = new ThemeButton { Left = 140, Top = 179, Width = 112, Height = 30, Text = UiText("测试代理", "Test proxy") };
                Button save = new ThemeButton { Left = 310, Top = 179, Width = 92, Height = 30, Text = UiText("保存", "Save"), DialogResult = DialogResult.None };
                Button cancel = new ThemeButton { Left = 410, Top = 179, Width = 100, Height = 30, Text = UiText("取消", "Cancel"), DialogResult = DialogResult.Cancel };
                dlg.Controls.Add(modeLabel); dlg.Controls.Add(mode); dlg.Controls.Add(urlLabel); dlg.Controls.Add(url); dlg.Controls.Add(help); dlg.Controls.Add(status); dlg.Controls.Add(test); dlg.Controls.Add(save); dlg.Controls.Add(cancel);
                dlg.CancelButton = cancel;
                EventHandler enabled = delegate { ProxyModeItem item = mode.SelectedItem as ProxyModeItem; url.Enabled = item != null && item.Value == NetworkProxyCore.CustomMode; test.Enabled = item != null; };
                mode.SelectedIndexChanged += enabled; enabled(null, EventArgs.Empty);
                test.Click += delegate {
                    ProxyModeItem item = mode.SelectedItem as ProxyModeItem;
                    string proxy = url.Text.Trim(), error = "";
                    if (item == null) return;
                    if (item.Value == NetworkProxyCore.CustomMode && !NetworkProxyCore.TryValidateProxy(proxy, out proxy, out error)) { FgsMessageBox.Show(dlg, error, "Film Grain Studio"); return; }
                    test.Enabled = false; status.Text = UiText("正在测试…", "Testing...");
                    ThreadPool.QueueUserWorkItem(delegate {
                        string result; bool ok = NetworkProxyCore.TestProxy(item.Value, proxy, out result);
                        if (dlg.IsDisposed || !dlg.IsHandleCreated) return;
                        try { dlg.BeginInvoke((MethodInvoker)delegate { test.Enabled = true; status.Text = (ok ? "✓ " : "✗ ") + result; status.ForeColor = ok ? Color.DarkGreen : Color.Firebrick; }); } catch (InvalidOperationException) { }
                    });
                };
                save.Click += delegate {
                    ProxyModeItem item = mode.SelectedItem as ProxyModeItem;
                    if (item == null) return;
                    string proxy = url.Text.Trim(), error = "";
                    if (item.Value == NetworkProxyCore.CustomMode && !NetworkProxyCore.TryValidateProxy(proxy, out proxy, out error)) { FgsMessageBox.Show(dlg, error, "Film Grain Studio"); return; }
                    try { config.Save(new Dictionary<string, string> { { "NETWORK_PROXY_MODE", item.Value }, { "NETWORK_PROXY_URL", item.Value == NetworkProxyCore.CustomMode ? proxy : "" } }); NetworkProxyCore.Apply(item.Value, proxy); dlg.DialogResult = DialogResult.OK; dlg.Close(); }
                    catch (Exception ex) { FgsMessageBox.Show(dlg, ex.Message, "Film Grain Studio", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                };
                AttachThemeWindow(dlg);
                dlg.ShowDialog(this);
            }
        }

        private sealed class ProxyModeItem
        {
            internal readonly string Value; private readonly string label;
            internal ProxyModeItem(string value, string text) { Value = value; label = text; }
            public override string ToString() { return label; }
        }

        private Label ConfigLabel(string text)
        {
            Label l = new ThemeLabel();
            l.Text = text;
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.MiddleLeft;
            l.Margin = new Padding(4);
            return l;
        }

        internal const string ProjectHomeUrl="https://github.com/rampageX/FilmGrain";
        internal const string StableFfmpegDownloadUrl="https://www.gyan.dev/ffmpeg/builds/";
        internal const string SpecialFfmpegDownloadUrl="https://github.com/rampageX/FFmpeg/releases";
        private Control ConfigLabelWithReadme(string text,string fragment,Form owner)
        {return ConfigLabelWithWebLink(text,ProjectHomeUrl+"/blob/master/README.md#"+fragment,"README",owner);}
        private Control ConfigLabelWithWebLink(string text,string url,string description,Form owner)
        {
            var panel=new TableLayoutPanel {Dock=DockStyle.Fill,Margin=Padding.Empty,ColumnCount=2};
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,32));
            panel.Controls.Add(ConfigLabel(text),0,0);panel.Controls.Add(CreateWebHelpLink(url,description,owner),1,0);return panel;
        }
        internal static LinkLabel CreateWebHelpLink(string url,string description,Form owner)
        {
            var help=new LinkLabel {Text="[?]",AutoSize=false,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,Tag=url,AccessibleName=description};
            var tip=new ThemeToolTip();tip.SetToolTip(help,description+Environment.NewLine+url);
            help.Disposed+=delegate{tip.Dispose();};help.LinkClicked+=delegate{OpenWebLink(owner,url);};return help;
        }
        private static void OpenWebLink(IWin32Window owner,string url)
        {
            try {Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}
            catch(Exception ex){FgsMessageBox.Show(owner,ex.Message,"Film Grain Studio",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
        }
        internal static ToolStripStatusLabel CreateProjectVersionLink(Form owner)
        {
            var version=new ToolStripStatusLabel {Name="PROJECT_HOME_LINK",Text="v"+Program.ReleaseVersion,Spring=false,TextAlign=ContentAlignment.MiddleRight,
                Margin=new Padding(12,0,0,0),IsLink=true,LinkBehavior=LinkBehavior.HoverUnderline,LinkColor=Color.FromArgb(0,170,126),ActiveLinkColor=Color.FromArgb(0,195,145),Tag=ProjectHomeUrl,ToolTipText=ProjectHomeUrl};
            version.Click+=delegate{OpenWebLink(owner,ProjectHomeUrl);};return version;
        }

        private TextBox ConfigTextBox(string value)
        {
            TextBox t = new ThemeTextBox();
            t.Text = value;
            t.Dock = DockStyle.Fill;
            t.Margin = new Padding(4, 8, 4, 6);
            return t;
        }

        private Button ConfigButton(string text)
        {
            Button b = new ThemeButton();
            b.Text = text;
            b.Dock = DockStyle.Fill;
            b.Margin = new Padding(4, 5, 4, 5);
            return b;
        }

        private Button RefreshButton()
        {
            Button b = new ThemeButton();
            b.Text = "↻";
            b.Dock = DockStyle.Fill;
            b.Margin = new Padding(2, 5, 2, 5);
            return b;
        }

        private Label ConfigStatusLabel(string text)
        {
            Label l = new ThemeLabel();
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.TopLeft;
            l.ForeColor = ColorMuted;
            l.Margin = new Padding(4, 0, 4, 2);
            l.Text = text;
            return l;
        }

        private bool PickFolder(IWin32Window owner, TextBox target, string description, bool allowNewFolder)
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = description;
                dlg.ShowNewFolderButton = allowNewFolder;
                try { if (Directory.Exists(target.Text)) dlg.SelectedPath = target.Text; } catch { }
                if (dlg.ShowDialog(owner) != DialogResult.OK) return false;
                target.Text = dlg.SelectedPath;
                return true;
            }
        }

        private bool PickExe(IWin32Window owner, TextBox target, string title, string fileName)
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = title;
                dlg.Filter = lang.T("dialog.exe_filter");
                dlg.FileName = fileName;
                try { if (File.Exists(target.Text)) dlg.InitialDirectory = Path.GetDirectoryName(target.Text); } catch { }
                if (dlg.ShowDialog(owner) != DialogResult.OK) return false;
                target.Text = dlg.FileName;
                return true;
            }
        }

        private string GetToolVersion(string exePath, string arguments, out bool ok)
        {
            ok = false;
            if (!File.Exists(exePath)) return lang.T("config.version_not_found");
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exePath;
                psi.Arguments = arguments;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    string stdout = p.StandardOutput.ReadToEnd();
                    string stderr = p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(5000))
                    {
                        try { p.Kill(); } catch { }
                        return lang.T("config.version_cannot_run");
                    }
                    ok = p.ExitCode == 0;
                    string text = stdout.Length > 0 ? stdout : stderr;
                    using (StringReader reader = new StringReader(text))
                    {
                        string first = reader.ReadLine();
                        if (!string.IsNullOrWhiteSpace(first))
                        {
                            string line = first.Trim();
                            string name = Path.GetFileName(exePath);
                            if (string.Equals(name, "ffmpeg.exe", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "ffprobe.exe", StringComparison.OrdinalIgnoreCase))
                                return HardwareCapabilityCore.ShortFfmpegVersionLine(line);
                            return line;
                        }
                    }
                    return ok ? lang.T("config.version_unknown") : lang.T("config.version_cannot_run");
                }
            }
            catch { return lang.T("config.version_cannot_run"); }
        }

        private bool TestWritableDirectory(string path, out string error)
        {
            error = "";
            try
            {
                Directory.CreateDirectory(path);
                string test = Path.Combine(path, ".fgs_write_test_" + Guid.NewGuid().ToString("N") + ".tmp");
                File.WriteAllText(test, "FGS");
                File.Delete(test);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private void ShowPathConfigurationDialog()
        {
            config.Load();
            string hardwareBefore = HardwareCapabilityCore.ConfigurationKey(CreateHardwareRequest());
            using (Form dlg = new SettingsDialogForm())
            {
                dlg.Text = lang.T("config.title");
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.ShowInTaskbar = false;
                dlg.ClientSize = new Size(850, 664);
                dlg.Font = UiFont(9f, FontStyle.Regular);

                TableLayoutPanel table = new TableLayoutPanel();
                table.Dock = DockStyle.Fill;
                table.Padding = new Padding(12, 12, 12, 10);
                table.ColumnCount = 4;
                table.RowCount = 15;
                table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
                table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104));
                table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 38));
                float[] rowHeights = new float[] { 36, 42, 36, 54, 36, 30, 36, 30, 36, 36, 46, 46, 46 };
                foreach (float h in rowHeights) table.RowStyles.Add(new RowStyle(SizeType.Absolute, h));
                table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                table.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
                dlg.Controls.Add(table);

                TextBox txtFfmpeg = ConfigTextBox(config.Get("FFMPEG_DIR"));
                string savedFrucExe = config.Get("FRUC_FFMPEG_PATH");
                string customFrucDir = "";
                try { if (!string.IsNullOrWhiteSpace(savedFrucExe)) customFrucDir = Path.GetDirectoryName(savedFrucExe) ?? ""; } catch { }
                CheckBox chkFrucSame = new ThemeCheckBox(); chkFrucSame.Text = UiText("与正式版使用相同 FFmpeg", "Use main FFmpeg");
                chkFrucSame.Checked = config.FrucUsesMainFfmpeg(); chkFrucSame.Dock = DockStyle.Fill; chkFrucSame.AutoSize = true;
                chkFrucSame.Margin = new Padding(4, 7, 3, 3);
                TextBox txtFruc = ConfigTextBox(chkFrucSame.Checked ? config.Get("FFMPEG_DIR") : customFrucDir);
                TableLayoutPanel frucPanel = new TableLayoutPanel(); frucPanel.Dock = DockStyle.Fill;
                frucPanel.Margin = Padding.Empty; frucPanel.ColumnCount = 2;
                frucPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                frucPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                frucPanel.Controls.Add(chkFrucSame, 0, 0); frucPanel.Controls.Add(txtFruc, 1, 0);
                TextBox txtGrav = ConfigTextBox(config.Get("GRAV1SYNTH"));
                TextBox txtGrain = ConfigTextBox(config.Get("GRAIN_ROOT"));
                TextBox txtLut = ConfigTextBox(config.Get("LUT_ROOT"));
                Button btnFfmpeg = ConfigButton(lang.T("config.browse"));
                Button btnFruc = ConfigButton(lang.T("config.browse"));
                Button btnGrav = ConfigButton(lang.T("config.browse"));
                Button btnGrain = ConfigButton(lang.T("config.browse"));
                Button btnLut = ConfigButton(lang.T("config.browse"));
                Button refreshFfmpeg = RefreshButton();
                Button refreshFruc = RefreshButton();
                Button refreshGrav = RefreshButton();
                Button refreshGrain = RefreshButton();
                Button refreshLut = RefreshButton();
                Label statusFfmpeg = ConfigStatusLabel(lang.T("config.not_checked"));
                Label statusFruc = ConfigStatusLabel(lang.T("config.not_checked"));
                Label statusGrav = ConfigStatusLabel(lang.T("config.not_checked"));
                Label statusGrain = ConfigStatusLabel(lang.T("config.not_checked"));
                Label statusLut = ConfigStatusLabel(lang.T("config.not_checked"));
                Button buildThumbs = ConfigButton(lang.T("config.build_thumbs"));
                ToolTip configTip = new ThemeToolTip();
                configTip.SetToolTip(buildThumbs, lang.T("config.tip.thumbs"));

                table.Controls.Add(ConfigLabelWithWebLink(lang.T("config.ffmpeg_dir"),StableFfmpegDownloadUrl,UiText("推荐下载：Windows 稳定版","Recommended download: Windows Stable"),dlg), 0, 0);
                table.Controls.Add(txtFfmpeg, 1, 0); table.Controls.Add(btnFfmpeg, 2, 0); table.Controls.Add(refreshFfmpeg, 3, 0);
                table.Controls.Add(statusFfmpeg, 1, 1); table.SetColumnSpan(statusFfmpeg, 3);
                table.Controls.Add(ConfigLabelWithWebLink(UiText("特殊版 FFmpeg","Special FFmpeg"),SpecialFfmpegDownloadUrl,UiText("可选：SVT-AV1-Tritium 与实验性功能","Optional: SVT-AV1-Tritium and experiments"),dlg), 0, 2);
                table.Controls.Add(frucPanel, 1, 2); table.Controls.Add(btnFruc, 2, 2); table.Controls.Add(refreshFruc, 3, 2);
                table.Controls.Add(statusFruc, 1, 3); table.SetColumnSpan(statusFruc, 3);
                table.Controls.Add(ConfigLabelWithWebLink("grav1synth","https://github.com/rampageX/grav1synth",UiText("grav1synth 项目主页","grav1synth project homepage"),dlg), 0, 4);
                table.Controls.Add(txtGrav, 1, 4); table.Controls.Add(btnGrav, 2, 4); table.Controls.Add(refreshGrav, 3, 4);
                table.Controls.Add(statusGrav, 1, 5); table.SetColumnSpan(statusGrav, 3);
                table.Controls.Add(ConfigLabelWithReadme(lang.T("config.grain_root"), "hevc真实扫描-grain-plate", dlg), 0, 6);
                table.Controls.Add(txtGrain, 1, 6); table.Controls.Add(btnGrain, 2, 6); table.Controls.Add(refreshGrain, 3, 6);
                table.Controls.Add(statusGrain, 1, 7); table.SetColumnSpan(statusGrain, 3);
                table.Controls.Add(ConfigLabelWithReadme(lang.T("config.lut_root"), "lut-gallery-与-film-look", dlg), 0, 8);
                table.Controls.Add(txtLut, 1, 8); table.Controls.Add(btnLut, 2, 8); table.Controls.Add(refreshLut, 3, 8);
                table.Controls.Add(statusLut, 1, 9); table.Controls.Add(buildThumbs, 2, 9); table.SetColumnSpan(buildThumbs, 2);

                TableLayoutPanel tempPanel = new TableLayoutPanel();
                tempPanel.Dock = DockStyle.Fill; tempPanel.ColumnCount = 2; tempPanel.Margin = Padding.Empty;
                tempPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190)); tempPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                ComboBox cmbTemp = new ThemeComboBox(); cmbTemp.DropDownStyle = ComboBoxStyle.DropDownList; cmbTemp.Dock = DockStyle.Fill; cmbTemp.Margin = new Padding(4, 8, 4, 6);
                cmbTemp.Items.Add(lang.T("config.temp_video")); cmbTemp.Items.Add(lang.T("config.temp_system")); cmbTemp.Items.Add(lang.T("config.temp_custom"));
                cmbTemp.SelectedIndex = string.Equals(config.Get("TEMP_MODE"), "SYSTEM", StringComparison.OrdinalIgnoreCase) ? 1 : (string.Equals(config.Get("TEMP_MODE"), "CUSTOM", StringComparison.OrdinalIgnoreCase) ? 2 : 0);
                TextBox txtTemp = ConfigTextBox(config.Get("TEMP_CUSTOM_DIR"));
                tempPanel.Controls.Add(cmbTemp, 0, 0); tempPanel.Controls.Add(txtTemp, 1, 0);
                Button btnTemp = ConfigButton(lang.T("config.browse"));
                table.Controls.Add(ConfigLabel(lang.T("config.temp_dir")), 0, 10); table.Controls.Add(tempPanel, 1, 10); table.Controls.Add(btnTemp, 2, 10);

                TableLayoutPanel outputPanel = new TableLayoutPanel();
                outputPanel.Dock = DockStyle.Fill; outputPanel.ColumnCount = 2; outputPanel.Margin = Padding.Empty;
                outputPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190)); outputPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                ComboBox cmbOutput = new ThemeComboBox(); cmbOutput.DropDownStyle = ComboBoxStyle.DropDownList; cmbOutput.Dock = DockStyle.Fill; cmbOutput.Margin = new Padding(4, 8, 4, 6);
                cmbOutput.Items.Add(lang.T("config.output_video")); cmbOutput.Items.Add(lang.T("config.output_custom"));
                cmbOutput.SelectedIndex = string.Equals(config.Get("OUTPUT_MODE"), "CUSTOM", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                TextBox txtOutput = ConfigTextBox(config.Get("OUTPUT_CUSTOM_DIR"));
                outputPanel.Controls.Add(cmbOutput, 0, 0); outputPanel.Controls.Add(txtOutput, 1, 0);
                Button btnOutput = ConfigButton(lang.T("config.browse"));
                table.Controls.Add(ConfigLabel(lang.T("config.output_dir")), 0, 11); table.Controls.Add(outputPanel, 1, 11); table.Controls.Add(btnOutput, 2, 11);

                NumericUpDown logEntryLimit = new ThemeNumericUpDown(); logEntryLimit.Minimum = 0; logEntryLimit.Maximum = 10000; logEntryLimit.Increment = 10; logEntryLimit.Dock = DockStyle.Left; logEntryLimit.Width = 120; logEntryLimit.Margin = new Padding(4, 8, 4, 6);
                logEntryLimit.Value = Math.Max(logEntryLimit.Minimum, Math.Min(logEntryLimit.Maximum, config.GetInt("LOG_ENTRY_LIMIT", 100)));
                Label logLimitInfo = new ThemeLabel(); logLimitInfo.Text = UiText("0 = 不限制", "0 = unlimited"); logLimitInfo.Dock = DockStyle.Fill; logLimitInfo.TextAlign = ContentAlignment.MiddleLeft; logLimitInfo.ForeColor = ColorMuted;
                table.Controls.Add(ConfigLabel(UiText("日志条目限制", "Log entry limit")), 0, 12); table.Controls.Add(logEntryLimit, 1, 12); table.Controls.Add(logLimitInfo, 2, 12); table.SetColumnSpan(logLimitInfo, 2);

                Label note = new ThemeLabel();
                note.Dock = DockStyle.Fill; note.ForeColor = ColorMuted; note.TextAlign = ContentAlignment.TopLeft; note.Padding = new Padding(4, 8, 4, 0);
                note.Text = LF("config.note", config.ConfigPath);
                table.Controls.Add(note, 0, 13); table.SetColumnSpan(note, 4);

                FlowLayoutPanel buttons = new FlowLayoutPanel();
                buttons.Dock = DockStyle.Fill; buttons.FlowDirection = FlowDirection.RightToLeft; buttons.WrapContents = false;
                Button save = new ThemeButton(); save.Text = lang.T("config.save"); save.Width = 82;
                Button cancel = new ThemeButton(); cancel.Text = lang.T("config.cancel"); cancel.Width = 82; cancel.DialogResult = DialogResult.Cancel;
                Button restore = new ThemeButton(); restore.Text = lang.T("config.defaults"); restore.Width = 104;
                buttons.Controls.Add(save); buttons.Controls.Add(cancel); buttons.Controls.Add(restore);
                table.Controls.Add(buttons, 0, 14); table.SetColumnSpan(buttons, 4);
                dlg.CancelButton = cancel;

                dlg.ClientSize=new Size(850,742);
                table.RowCount+=2;table.RowStyles.Insert(4,new RowStyle(SizeType.Absolute,36));table.RowStyles.Insert(5,new RowStyle(SizeType.Absolute,30));
                var moveRows=new List<Control>();foreach(Control c in table.Controls)moveRows.Add(c);moveRows.Sort(delegate(Control a,Control b){return table.GetRow(b).CompareTo(table.GetRow(a));});
                foreach(Control c in moveRows) {int row=table.GetRow(c);if(row>=4)table.SetRow(c,row+2);}
                TextBox txtNvenc=ConfigTextBox(config.Get("NVENC_DIR"));
                Button browseNvenc=ConfigButton(lang.T("config.browse")),refreshNvenc=RefreshButton();
                Func<NvencInterpolationReport,string> nvencStatusText=delegate(NvencInterpolationReport r) {
                    if(r==null)return UiText("NVEncC：未检测（点击刷新）","NVEncC: not checked (click refresh)");
                    if(!string.IsNullOrEmpty(r.Error))return r.Error;
                    string trueHdr=r.TrueHdrError==null?"?":r.TrueHdrError.Length==0?"✓":"✗";
                    return r.Version+" | FRUC="+r.Fruc+" | AI="+r.Ai+" | TrueHDR="+trueHdr;
                };
                Label statusNvenc=ConfigStatusLabel(nvencStatusText(NvencInterpolationCore.Cached(appRoot,txtNvenc.Text.Trim())));
                table.Controls.Add(ConfigLabelWithWebLink("NVEncC", "https://github.com/rigaya/NVEnc/releases", "NVEncC",dlg),0,4);
                table.Controls.Add(txtNvenc,1,4);table.Controls.Add(browseNvenc,2,4);table.Controls.Add(refreshNvenc,3,4);table.Controls.Add(statusNvenc,1,5);table.SetColumnSpan(statusNvenc,3);
                Action inspectNvenc=delegate {
                    string dir=txtNvenc.Text.Trim();statusNvenc.Text=UiText("正在检查 NVEncC...","Checking NVEncC...");refreshNvenc.Enabled=false;
                    System.Threading.ThreadPool.QueueUserWorkItem(delegate {
                        var report=NvencInterpolationCore.Inspect(appRoot,dir,true);
                        try {if(!dlg.IsDisposed&&dlg.IsHandleCreated)dlg.BeginInvoke((Action)delegate {refreshNvenc.Enabled=true;if(txtNvenc.Text.Trim()==dir)statusNvenc.Text=nvencStatusText(report);});}catch{}
                    });
                };
                refreshNvenc.Click+=delegate {inspectNvenc();};
                browseNvenc.Click+=delegate {using(var picker=new FolderBrowserDialog()){picker.Description=UiText("选择包含 NVEncC64.exe 的目录","Select the directory containing NVEncC64.exe");if(picker.ShowDialog(dlg)==DialogResult.OK){txtNvenc.Text=picker.SelectedPath;inspectNvenc();}}};
                txtNvenc.TextChanged+=delegate {statusNvenc.Text=UiText("路径已改变；NVEncC 未检测。","Path changed; NVEncC not checked.");};

                EventHandler updateStorage = delegate
                {
                    bool tempCustom = cmbTemp.SelectedIndex == 2;
                    txtTemp.Enabled = tempCustom; btnTemp.Enabled = tempCustom;
                    bool outputCustom = cmbOutput.SelectedIndex == 1;
                    txtOutput.Enabled = outputCustom; btnOutput.Enabled = outputCustom;
                };
                cmbTemp.SelectedIndexChanged += updateStorage;
                cmbOutput.SelectedIndexChanged += updateStorage;
                updateStorage(null, EventArgs.Empty);

                txtFruc.Enabled = !chkFrucSame.Checked; btnFruc.Enabled = !chkFrucSame.Checked;
                chkFrucSame.CheckedChanged += delegate
                {
                    if (chkFrucSame.Checked)
                    {
                        customFrucDir = txtFruc.Text.Trim();
                        txtFruc.Text = txtFfmpeg.Text;
                    }
                    else txtFruc.Text = customFrucDir;
                    txtFruc.Enabled = !chkFrucSame.Checked;
                    btnFruc.Enabled = !chkFrucSame.Checked;
                    statusFruc.Text = lang.T("config.path_changed");
                };
                txtFfmpeg.TextChanged += delegate { if (chkFrucSame.Checked) txtFruc.Text = txtFfmpeg.Text; };
                txtFruc.TextChanged += delegate
                {
                    if (!chkFrucSame.Checked) customFrucDir = txtFruc.Text;
                    statusFruc.Text = lang.T("config.path_changed");
                };

                EventHandler markFfmpeg = delegate { statusFfmpeg.Text = lang.T("config.path_changed"); };
                EventHandler markGrav = delegate { statusGrav.Text = lang.T("config.path_changed"); };
                EventHandler markGrain = delegate { statusGrain.Text = lang.T("config.path_changed"); };
                EventHandler markLut = delegate { statusLut.Text = lang.T("config.path_changed"); buildThumbs.Enabled = false; };
                txtFfmpeg.TextChanged += markFfmpeg; txtGrav.TextChanged += markGrav; txtGrain.TextChanged += markGrain; txtLut.TextChanged += markLut;

                Action updateFfmpeg = delegate
                {
                    string dir = txtFfmpeg.Text.Trim().TrimEnd('\\');
                    statusFfmpeg.Text = lang.T("config.detect.ffmpeg"); Application.DoEvents();
                    bool ffOk, fpOk;
                    string ff = GetToolVersion(Path.Combine(dir, "ffmpeg.exe"), "-version", out ffOk);
                    string fp = GetToolVersion(Path.Combine(dir, "ffprobe.exe"), "-version", out fpOk);
                    bool frucFilter = ffOk && NativeHevcCore.HasFrucFilter(Path.Combine(dir, "ffmpeg.exe"));
                    statusFfmpeg.Text = "ffmpeg.exe   " + (ffOk ? "✔ " : "✘ ") + ff + Environment.NewLine +
                        "ffprobe.exe  " + (fpOk ? "✔ " : "✘ ") + fp + "    fruc_vulkan " + (frucFilter ? "✔" : "✘");
                };
                Action<bool> updateFruc = delegate(bool force)
                {
                    string ff = Path.Combine(txtFruc.Text.Trim().TrimEnd('\\'), "ffmpeg.exe");
                    statusFruc.Text = lang.T("config.detect.ffmpeg"); Application.DoEvents();
                    bool ok;
                    string version = GetToolVersion(ff, "-version", out ok);
                    var svt=new HardwareCapabilitySnapshot();SvtHdrCapabilityDetection.Detect(ff,svt,null,force);
                    string help,probeError;
                    bool rife=ok&&RifeFilteredCore.ProbeCandidateFilter(ff,"rife_gpu",5000,out help,out probeError);
                    bool hdr=ok&&RifeFilteredCore.ProbeCandidateFilter(ff,"fgs_hdr_static",5000,out help,out probeError);
                    bool host=ok&&NativeHevcCore.SupportsHostImageCopyOption(ff);
                    configTip.SetToolTip(statusFruc,svt.SvtHdrReason+Environment.NewLine+
                        UiText("RIFE / HDR 静态滤镜：仅确认存在。Host Copy：微型设备初始化；overlay_vulkan 时间戳修复不能通过滤镜存在证明，暂不实测。",
                        "RIFE / HDR static filters: presence only. Host Copy: tiny device-init probe; overlay_vulkan timestamp fix requires a separate runtime test and is not claimed."));
                    statusFruc.Text = "ffmpeg.exe  " + (ok ? "✔ " : "✘ ") + version +
                        Environment.NewLine+(string.IsNullOrEmpty(svt.SvtHdrFlavor)?"SVT-AV1-Tritium / HDR":svt.SvtHdrFlavor)+" "+(svt.SvtHdrAvailable?"✔":"✘")+
                        "   "+UiText("自动颗粒","Auto grain")+" "+(svt.SvtAutoGrainAvailable?"✔":"✘")+"   Host Copy "+(host?"✔":"✘")+
                        "   RIFE GPU "+(rife?"✔":"✘")+"   HDR Static "+(hdr?"✔":"✘")+
                        Environment.NewLine+"overlay_vulkan PTS · "+UiText("未实测","not tested");
                };
                Action updateGrav = delegate
                {
                    statusGrav.Text = lang.T("config.detect.grav"); Application.DoEvents();
                    bool ok; string version = GetToolVersion(txtGrav.Text.Trim(), "--version", out ok);
                    statusGrav.Text = "grav1synth.exe  " + (ok ? "✔ " : "✘ ") + version;
                };
                Action updateGrain = delegate
                {
                    string root = txtGrain.Text.Trim();
                    if (!Directory.Exists(root)) { statusGrain.Text = lang.T("config.detect.grain_missing"); return; }
                    statusGrain.Text = lang.T("config.detect.grain_scan"); Application.DoEvents();
                    try
                    {
                        string[] movs = Directory.GetFiles(root, "*.mov", SearchOption.AllDirectories);
                        statusGrain.Text = movs.Length == 0 ? lang.T("config.detect.grain_zero") : LF("config.detect.grain_count", movs.Length);
                    }
                    catch (Exception ex) { statusGrain.Text = LF("config.detect.grain_fail", ex.Message); }
                };
                Action updateLut = delegate
                {
                    string root = txtLut.Text.Trim(); buildThumbs.Enabled = false;
                    if (!Directory.Exists(root)) { statusLut.Text = lang.T("config.detect.lut_missing"); return; }
                    statusLut.Text = lang.T("config.detect.lut_scan"); Application.DoEvents();
                    try
                    {
                        string rootFull = Path.GetFullPath(root).TrimEnd('\\');
                        string previewRoot = Path.Combine(rootFull, "_LUT_PREVIEWS");
                        string prefix = rootFull + Path.DirectorySeparatorChar;
                        List<string> luts = new List<string>();
                        foreach (string file in Directory.GetFiles(rootFull, "*.cube", SearchOption.AllDirectories))
                        {
                            if (file.StartsWith(previewRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                            luts.Add(file);
                        }
                        int previews = 0;
                        foreach (string lut in luts)
                        {
                            string relative = lut.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? lut.Substring(prefix.Length) : Path.GetFileName(lut);
                            string relDir = Path.GetDirectoryName(relative) ?? "";
                            string dst = relDir.Length == 0 ? previewRoot : Path.Combine(previewRoot, relDir);
                            string jpg = Path.Combine(dst, Path.GetFileNameWithoutExtension(lut) + "_preview.jpg");
                            if (File.Exists(jpg)) previews++;
                        }
                        statusLut.Text = luts.Count == 0 ? lang.T("config.detect.lut_zero") : LF("config.detect.lut_count", luts.Count, previews);
                        buildThumbs.Enabled = luts.Count > previews;
                    }
                    catch (Exception ex) { statusLut.Text = LF("config.detect.lut_fail", ex.Message); }
                };

                refreshFfmpeg.Click += delegate { updateFfmpeg(); };
                refreshFruc.Click += delegate { updateFruc(true); };
                refreshGrav.Click += delegate { updateGrav(); };
                refreshGrain.Click += delegate { updateGrain(); };
                refreshLut.Click += delegate { updateLut(); };
                btnFfmpeg.Click += delegate { if (PickFolder(dlg, txtFfmpeg, lang.T("dialog.ffmpeg_folder"), false)) updateFfmpeg(); };
                btnFruc.Click += delegate { if (PickFolder(dlg, txtFruc, lang.T("dialog.ffmpeg_folder"), false)) updateFruc(false); };
                btnGrav.Click += delegate { if (PickExe(dlg, txtGrav, lang.T("dialog.grav_exe"), "grav1synth.exe")) updateGrav(); };
                btnGrain.Click += delegate { if (PickFolder(dlg, txtGrain, lang.T("dialog.grain_root"), false)) updateGrain(); };
                btnLut.Click += delegate { if (PickFolder(dlg, txtLut, lang.T("dialog.lut_root"), false)) updateLut(); };
                btnTemp.Click += delegate { PickFolder(dlg, txtTemp, lang.T("config.temp_browse"), true); };
                btnOutput.Click += delegate { PickFolder(dlg, txtOutput, lang.T("config.output_browse"), true); };

                buildThumbs.Click += delegate { RunLutPreviewUtility(dlg, txtLut.Text.Trim(), txtFfmpeg.Text.Trim(), updateLut); };

                restore.Click += delegate
                {
                    txtNvenc.Text="";
                    txtFfmpeg.Text = config.GetDefault("FFMPEG_DIR");
                    chkFrucSame.Checked = true; customFrucDir = ""; savedFrucExe = ""; txtFruc.Text = txtFfmpeg.Text;
                    txtGrav.Text = config.GetDefault("GRAV1SYNTH");
                    txtGrain.Text = config.GetDefault("GRAIN_ROOT");
                    txtLut.Text = config.GetDefault("LUT_ROOT");
                    cmbTemp.SelectedIndex = 0; txtTemp.Text = "";
                    cmbOutput.SelectedIndex = 0; txtOutput.Text = "";
                    logEntryLimit.Value = 100;
                };

                save.Click += delegate
                {
                    string ffdir = txtFfmpeg.Text.Trim().TrimEnd('\\');
                    if (!Directory.Exists(ffdir)) { FgsMessageBox.Show(dlg, LF("config.ffmpeg_dir_missing", ffdir), lang.T("config.path_title"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                    foreach (string exe in new string[] { "ffmpeg.exe", "ffprobe.exe" })
                    {
                        if (!File.Exists(Path.Combine(ffdir, exe))) { FgsMessageBox.Show(dlg, LF("config.ffmpeg_exe_missing", exe, ffdir), lang.T("config.path_title"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                    }
                    string frucExe = "";
                    if (!chkFrucSame.Checked)
                    {
                        string frucDir = txtFruc.Text.Trim().TrimEnd('\\');
                        frucExe = Path.Combine(frucDir, "ffmpeg.exe");
                        if (!Directory.Exists(frucDir) || !File.Exists(frucExe))
                        {
                            FgsMessageBox.Show(dlg, LF("config.ffmpeg_exe_missing", "ffmpeg.exe", frucDir), lang.T("config.path_title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                    }
                    if (!File.Exists(txtGrav.Text.Trim())) { FgsMessageBox.Show(dlg, LF("config.grav_missing", txtGrav.Text.Trim()), lang.T("config.path_title"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                    if (!Directory.Exists(txtGrain.Text.Trim())) { FgsMessageBox.Show(dlg, LF("config.item_missing", lang.T("config.item_grain_root"), txtGrain.Text.Trim()), lang.T("config.path_title"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                    if (!Directory.Exists(txtLut.Text.Trim())) { FgsMessageBox.Show(dlg, LF("config.item_missing", lang.T("config.item_lut_root"), txtLut.Text.Trim()), lang.T("config.path_title"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }

                    string tempMode = cmbTemp.SelectedIndex == 1 ? "SYSTEM" : (cmbTemp.SelectedIndex == 2 ? "CUSTOM" : "VIDEO");
                    string tempCustom = txtTemp.Text.Trim().TrimEnd('\\');
                    string outputMode = cmbOutput.SelectedIndex == 1 ? "CUSTOM" : "VIDEO";
                    string outputCustom = txtOutput.Text.Trim().TrimEnd('\\');
                    if (tempMode == "CUSTOM")
                    {
                        if (tempCustom.Length == 0) { FgsMessageBox.Show(dlg, LF("config.custom_empty", lang.T("config.temp_dir")), lang.T("config.path_title"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                        string err; if (!TestWritableDirectory(tempCustom, out err)) { FgsMessageBox.Show(dlg, LF("error.temp_unavailable", tempCustom, err), lang.T("config.path_title"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                    }
                    if (outputMode == "CUSTOM")
                    {
                        if (outputCustom.Length == 0) { FgsMessageBox.Show(dlg, LF("config.custom_empty", lang.T("config.output_dir")), lang.T("config.path_title"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                        string err; if (!TestWritableDirectory(outputCustom, out err)) { FgsMessageBox.Show(dlg, LF("error.output_unavailable", outputCustom, err), lang.T("config.path_title"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                    }
                    try
                    {
                        Dictionary<string, string> updates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        updates["NVENC_DIR"]=txtNvenc.Text.Trim();
                        updates["FFMPEG_DIR"] = ffdir; updates["GRAV1SYNTH"] = txtGrav.Text.Trim(); updates["GRAIN_ROOT"] = txtGrain.Text.Trim(); updates["LUT_ROOT"] = txtLut.Text.Trim();
                        updates["FRUC_FFMPEG_SAME_AS_MAIN"] = chkFrucSame.Checked ? "true" : "false";
                        updates["FRUC_FFMPEG_PATH"] = chkFrucSame.Checked ?
                            (customFrucDir.Length > 0 ? Path.Combine(customFrucDir, "ffmpeg.exe") : savedFrucExe) : frucExe;
                        updates["TEMP_MODE"] = tempMode; updates["TEMP_CUSTOM_DIR"] = tempCustom; updates["OUTPUT_MODE"] = outputMode; updates["OUTPUT_CUSTOM_DIR"] = outputCustom;
                        updates["LOG_ENTRY_LIMIT"] = ((int)logEntryLimit.Value).ToString(CultureInfo.InvariantCulture);
                        config.Save(updates);
                        dlg.DialogResult = DialogResult.OK;
                        dlg.Close();
                    }
                    catch (Exception ex) { FgsMessageBox.Show(dlg, LF("config.save_failed", ex.Message), lang.T("config.path_title"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
                };

                AttachThemeWindow(dlg);
                DialogResult result = dlg.ShowDialog(this);
                configTip.Dispose();
                if (result == DialogResult.OK)
                {
                    config.Load();
                    ClearExistingOutputNotice();
                    UpdateOutputDirectoryNote();
                    if (!string.IsNullOrEmpty(selectedLutPath) && !File.Exists(selectedLutPath))
                    {
                        selectedLutPath = "";
                        selectedLutSource = "None";
                        chkLut.Checked = false;
                    }
                    InvalidateChangedCatalogPaths();
                    UpdateLutUi();
                    UpdateGrainForCodec();
                    RefreshChangedHardware(hardwareBefore);
                    BeginNvencInspection();
                    AddTimelineRow(UiText("路径配置已保存","Path configuration saved"),ColorMuted);
                    FgsMessageBox.Show(this, lang.T("config.saved"), lang.T("config.path_title"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
        }

        private void StartNativeSvpMaintenance(Form owner, bool rebuild)
        {
            if (setupTestMode) { FgsMessageBox.Show(owner, UiText("设置测试模式禁止维护 OpenSVPFlow。", "Setup test mode disables OpenSVPFlow maintenance.")); return; }
            if (bridgeTaskCoordinator != null && bridgeTaskCoordinator.IsActive) {
                FgsMessageBox.Show(owner, UiText("请等待编码队列结束后维护 OpenSVPFlow。", "Wait for the encoding queue to finish before servicing OpenSVPFlow."));
                return;
            }

            string mode = config.Get("NETWORK_PROXY_MODE"), proxy = config.Get("NETWORK_PROXY_URL");
            Func<CancellationToken, Action<string>, NativeSetupCore> createCore = (token, log) =>
                new NativeSetupCore(appRoot, false, token, log,
                    (url, path, limit, ct, write) => NativeSetupCore.Download(url, path, limit, mode, proxy, ct, write),
                    (exe, args, cwd, env, ct, write) => {
                        var childEnv = env == null ? new Dictionary<string,string>() : new Dictionary<string,string>(env);
                        childEnv["PYTHONUTF8"] = "1";
                        childEnv["PYTHONIOENCODING"] = "utf-8";
                        return NativeLibraryTools.RunProcessEnvironment(exe, args, cwd, childEnv, rebuild ? 1200000 : 120000, ct, write);
                    });

            string title = "OpenSVPFlow · " + (rebuild ? UiText("重建运行环境", "Rebuild runtime") : UiText("检查更新", "Check for updates"));
            Dictionary<string,object> release = null;
            string local = "", remote = "";
            if (rebuild) {
                if (FgsMessageBox.Show(owner,
                    UiText("使用 FGS 自带的独立 Python 重建虚拟环境和私有配置。现有环境会先备份。继续？",
                           "Recreate the virtual environment and private configuration using the standalone FGS Python. The current runtime will be backed up. Continue?"),
                    title, MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2,
                    UiText("重建", "Rebuild")) != DialogResult.OK) return;
            } else {
                LibraryToolResult check = NativeLibraryToolDialog.Show(owner, title, (token, log) => {
                    log(UiText("[1/1] 读取当前版本并查询远程发布", "[1/1] Reading installed version and querying the release"));
                    release = createCore(token, log).CheckSvpVersion(out local, out remote);
                    token.ThrowIfCancellationRequested();
                    return new LibraryToolResult { Success = 1 };
                }, true);
                if (check.Success != 1 || check.Cancelled) return;

                string versions = UiText("当前版本：", "Installed: ") + (local.Length == 0 ? UiText("无法识别", "Unknown") : local) +
                    Environment.NewLine + UiText("远程版本：", "Remote: ") + remote + Environment.NewLine + Environment.NewLine;
                if (string.Equals(local, remote, StringComparison.OrdinalIgnoreCase)) {
                    FgsMessageBox.Show(owner, versions + UiText("版本相同。", "The versions match."), title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                string comparison = local.Length == 0
                    ? UiText("无法比较版本。是否安装显示的远程版本？", "The versions cannot be compared. Install the displayed remote version?")
                    : UiText("版本不同。是否更新到显示的远程版本？", "The versions differ. Update to the displayed remote version?");
                if (FgsMessageBox.Show(owner, versions + comparison, title, MessageBoxButtons.OKCancel,
                    MessageBoxIcon.Question, MessageBoxDefaultButton.Button2, UiText("更新", "Update")) != DialogResult.OK) return;
                title = "OpenSVPFlow · " + UiText("更新插件", "Update plugins");
            }

            LibraryToolResult result = NativeLibraryToolDialog.Show(owner, title, (token, log) => {
                var core = createCore(token, log);
                return rebuild ? core.Install("OpenSVPFlow", true) : core.UpdateSvp(release, local);
            });
            if (result.Success > 0 && !result.Cancelled && result.Failed == 0) {
                BeginSvpRefresh(true);
                FgsMessageBox.Show(owner, rebuild
                    ? UiText("运行环境重建并通过自检，已安排刷新 SVP 能力。", "The rebuilt runtime passed verification. An SVP capability refresh is queued.")
                    : UiText("插件更新并通过自检，已安排刷新 SVP 能力。", "The updated plugins passed verification. An SVP capability refresh is queued."), title);
            }
        }

        private string NvencRecommendationTip(string key)
        {
            if (key.EndsWith("MULTIPASS", StringComparison.Ordinal))
                return UiText("FGS 推荐：快速用 QRes（四分之一分辨率两遍）；标准 / AV1 UHQ / 高动态优先 FullRes（完整分辨率两遍）。不支持 FullRes 时用 QRes；对应档位不可用时不强制 multipass。手动值仅覆盖所选编码线主输出；不支持则停止。这是逐帧分析，不是整片编码两遍。", "FGS recommended: Fast uses QRes (quarter-resolution 2-pass); Standard / AV1 UHQ / high motion prefer FullRes (full-resolution 2-pass), then QRes if unavailable. If the selected recommendation is unsupported, no multipass override is added. Manual overrides affect this main encoder only and stop if unsupported. This is per-frame analysis, not two whole-file encodes.");
            if (key.EndsWith("BFRAMES", StringComparison.Ordinal))
                return UiText("FGS 推荐：4 个 B 帧；编码器不支持时不强制设置 B 帧。手动设为 0 或 1 时不启用 B 参考帧；不支持的手动值会停止任务。", "FGS recommended: 4 B frames; no B-frame override if unsupported. Manual 0 or 1 disables B references; unsupported manual values stop the task.");
            if (key.EndsWith("BREF_MODE", StringComparison.Ordinal))
                return UiText("FGS 推荐：middle（中间 B 帧作参考），需要该编码器同时支持 B 帧和 B 参考。B 帧少于 2 时不启用 B 参考；不支持的手动值会停止任务。", "FGS recommended: middle (middle B frame as reference), when both B frames and B references are supported. Fewer than 2 B frames disable B references; unsupported manual values stop the task.");
            return UiText("FGS 推荐 Lookahead：快速 16 帧、标准 27 帧、高动态 32 帧（高动态优先）。编码器不支持时不强制设置。手动 0 表示关闭；数值是请求深度，不代表硬件已完整生效。NVIDIA SDK 13.1 普通 Lookahead 文档限制为 31 减 B 帧数（4 个 B 帧时为 27）；FFmpeg 还可能按缓冲/延迟裁剪。32 必须结合具体编码器、B 帧与实际日志验证，不是已确认的 4080 上限。x264 不使用这些 NVENC 设置。", "FGS recommended Lookahead: Fast 16 frames, Standard 27 frames, high motion 32 frames (takes priority). No override if unsupported. Manual 0 disables it. Values are requested depths, not guaranteed effective depths. NVIDIA SDK 13.1 documents ordinary lookahead as 31 minus B-frame count (27 with 4 B frames). FFmpeg may also clip for surfaces/delay. Validate 32 per encoder/B-frame combination and logs; it is not a verified RTX 4080 maximum. x264 does not use these NVENC controls.");
        }

        // Both HDR settings surfaces share the same localized options and persisted policy.
        private ComboBox CreateHdrPolicyCombo()
        {
            var policy = new ThemeComboBox { Name = "HDR_POLICY", DropDownStyle = ComboBoxStyle.DropDownList };
            policy.Items.Add(lang.T("advanced.hdr_auto"));
            policy.Items.Add(lang.T("advanced.hdr_preserve"));
            policy.Items.Add(lang.T("advanced.hdr_force_sdr"));
            policy.SelectedIndex = string.Equals(config.Get("HDR_POLICY"), "PRESERVE", StringComparison.OrdinalIgnoreCase) ? 1 :
                (string.Equals(config.Get("HDR_POLICY"), "SDR", StringComparison.OrdinalIgnoreCase) ? 2 : 0);
            return policy;
        }

        private static string HdrPolicyValue(ComboBox policy)
        {
            return policy.SelectedIndex == 1 ? "PRESERVE" : (policy.SelectedIndex == 2 ? "SDR" : "AUTO");
        }

        private void ShowAdvancedSettingsDialog()
        {
            int family=CurrentEncoderFamilyIndex();
            ShowAdvancedSettingsDialog(family==0?(cmbCodec.SelectedIndex==2?1:0):family+1);
        }

        // Shared Classic/Compact UI; the accepted worker and original installer remain unchanged.
        private void AddRifeRuntimeInstaller(Form dlg,Panel surface,Button ok,Button close,ComboBox modelPicker)
        {
            string kit=Path.Combine(appRoot,"_RifeSetup"), runtime=Path.Combine(appRoot,"_RifeWorker");
            string script=Path.Combine(kit,"Install_RifeRuntimeUI.ps1");
            var info=new ThemeLabel{Name="RIFE_QUICK_INFO",Text=UiText("RIFE AI FP16 / TensorRT 10.14.1.48\n目标帧率在主界面设置；首次运行可能需要预热。","RIFE AI FP16 / TensorRT 10.14.1.48\nSet target FPS in the main window; first run may need warm-up."),Location=new Point(20,12),Size=new Size(316,45)};
            var status=new ThemeLabel{Name="RIFE_RUNTIME_STATUS",Location=new Point(20,62),Size=new Size(316,50)};
            var progress=new ThemeProgressBar{Name="RIFE_RUNTIME_PROGRESS",Location=new Point(20,114),Size=new Size(316,17),Minimum=0,Maximum=100};
            var online=new ThemeButton{Name="RIFE_RUNTIME_INSTALL",Text=UiText("下载并安装 / 修复","Download / Repair"),Location=new Point(20,141),Size=new Size(154,30)};
            var offline=new ThemeButton{Name="RIFE_RUNTIME_OFFLINE",Text=UiText("本地安装","Local install"),Location=new Point(182,141),Size=new Size(154,30)};
            var verify=new ThemeButton{Name="RIFE_RUNTIME_VERIFY",Text=UiText("校验运行环境","Verify runtime"),Location=new Point(20,179),Size=new Size(154,30)};
            var stop=new ThemeButton{Name="RIFE_RUNTIME_STOP",Text=UiText("取消安装","Cancel install"),Location=new Point(182,179),Size=new Size(154,30)};
            modelPicker.Location=new Point(20,60);modelPicker.Size=new Size(316,28);
            foreach(Control control in new Control[]{status,progress,online,offline,verify,stop})control.Top+=32;
            surface.Controls.AddRange(new Control[]{info,modelPicker,status,progress,online,offline,verify,stop});
            bool busy=false;string marker=null;
            Action refresh=delegate{
                bool hasKit=File.Exists(script)&&File.Exists(Path.Combine(kit,"Install_RifeWorker.ps1"))&&File.Exists(Path.Combine(kit,"rife-lock.json"))&&File.Exists(Path.Combine(kit,"rife-distribution-lock.json"))&&Directory.Exists(Path.Combine(kit,"WorkerBinaries"));
                bool present=Directory.Exists(runtime);
                online.Enabled=offline.Enabled=!busy&&hasKit;
                verify.Enabled=!busy&&hasKit&&present;
                stop.Enabled=busy;
                ok.Enabled=close.Enabled=!busy;
                if(!busy)status.Text=!hasKit?UiText("安装组件缺失，请使用完整 FGS 发行包。","Setup kit missing. Use the complete FGS release package."):
                    present?UiText("已发现 _RifeWorker，点击校验确认完整性。","_RifeWorker found. Verify to check integrity."):
                    UiText("未安装 · 下载约 580 MB，安装至 _RifeWorker。","Not installed · about 580 MB download to _RifeWorker.");
            };
            Action requestCancel=delegate{
                if(!busy||String.IsNullOrEmpty(marker))return;
                try{File.WriteAllText(marker,"cancel");stop.Enabled=false;status.Text=UiText("正在取消；等待当前安全操作结束。","Cancelling; waiting for the current safe operation.");}
                catch(Exception ex){FgsMessageBox.Show(dlg,ex.Message);}
            };
            dlg.FormClosing+=delegate(object sender,FormClosingEventArgs args){if(busy){args.Cancel=true;requestCancel();}};
            stop.Click+=delegate{requestCancel();};
            Action<string,string,string> run=delegate(string mode,string portable,string trt){
                if(busy)return;
                if(preparingQueue||(bridgeTaskCoordinator!=null&&bridgeTaskCoordinator.IsActive)){
                    FgsMessageBox.Show(dlg,UiText("请先结束当前任务。","Finish the active task first."));return;
                }
                bool repair=mode!="VERIFY"&&Directory.Exists(runtime);
                if(mode!="VERIFY"){
                    string prompt=UiText("将从原作者和 NVIDIA 获取锁定版本的运行库。TensorRT 适用 NVIDIA 自身的许可条款，安装后保留 LICENSE.txt。继续？","Install pinned runtime files from the original author and NVIDIA. TensorRT is subject to NVIDIA's license; LICENSE.txt is retained. Continue?");
                    if(mode=="OFFLINE")prompt=UiText("将校验并安装所选本地文件。TensorRT 适用 NVIDIA 自身的许可条款。继续？","Verify and install the selected local files. TensorRT is subject to NVIDIA's license. Continue?");
                    if(repair)prompt+="\n\n"+UiText("如现有环境完整，将直接保留；否则重新安装，并保留旧目录作为备份。","A valid existing runtime is retained; otherwise reinstall and keep the old directory as a backup.");
                    if(FgsMessageBox.Show(dlg,prompt,"RIFE",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
                }
                string session=Path.Combine(appRoot,"__FGS_RIFE_UI_CONTROL_"+Guid.NewGuid().ToString("N"));
                try{Directory.CreateDirectory(session);}catch(Exception ex){FgsMessageBox.Show(dlg,ex.Message);return;}
                string flag=Path.Combine(session,"cancel");marker=flag;
                var psi=new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"WindowsPowerShell","v1.0","powershell.exe"),"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \""+script+"\"");
                psi.WorkingDirectory=kit;psi.UseShellExecute=false;psi.CreateNoWindow=true;
                psi.RedirectStandardOutput=true;psi.RedirectStandardError=true;psi.StandardOutputEncoding=Encoding.UTF8;psi.StandardErrorEncoding=Encoding.UTF8;
                psi.EnvironmentVariables["FGS_RIFE_UI_MODE"]=mode;
                psi.EnvironmentVariables["FGS_RIFE_UI_CANCEL"]=flag;
                psi.EnvironmentVariables["FGS_RIFE_UI_PORTABLE"]=portable??"";
                psi.EnvironmentVariables["FGS_RIFE_UI_TRT"]=trt??"";
                psi.EnvironmentVariables["FGS_RIFE_UI_REPAIR"]=repair?"1":"0";
                psi.EnvironmentVariables["FGS_RIFE_UI_OWNER"]=Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture);
                busy=true;refresh();progress.Value=0;status.Text=UiText("正在校验…","Verifying...");
                ThreadPool.QueueUserWorkItem(delegate{
                    int code=1;var output=new StringBuilder();string log=Path.Combine(kit,"RifeInstall_"+DateTime.Now.ToString("yyyyMMdd_HHmmss",CultureInfo.InvariantCulture)+"_"+Guid.NewGuid().ToString("N").Substring(0,6)+".log");
                    DataReceivedEventHandler record=delegate(object sender,DataReceivedEventArgs args){
                        string line=args.Data;if(line==null)return;
                        lock(output){if(output.Length<262144)output.AppendLine(line);}
                        const string prefix="FGS_RIFE_PROGRESS:";
                        if(!line.StartsWith(prefix,StringComparison.Ordinal))return;
                        string[] parts=line.Substring(prefix.Length).Split(':');int value;
                        if(parts.Length!=2||!Int32.TryParse(parts[0],out value))return;
                        try{dlg.BeginInvoke((Action)delegate{
                            if(!busy||File.Exists(flag))return;
                            progress.Value=Math.Max(0,Math.Min(100,value));
                            string stage=parts[1];
                            status.Text=stage=="PORTABLE"?UiText("下载 RIFE 模型及运行库…","Downloading RIFE model and runtime..."):
                                stage=="TENSORRT"?UiText("下载 TensorRT GPU 运行库…","Downloading TensorRT GPU runtime..."):
                                stage=="INSTALL"?UiText("安装及启动检查…","Installing and checking startup..."):
                                stage=="READY"?UiText("校验通过","Verified"):UiText("正在校验文件 SHA256…","Verifying file SHA256...");
                        });}catch(InvalidOperationException){}
                    };
                    try{using(var p=new Process{StartInfo=psi}){
                        p.OutputDataReceived+=record;p.ErrorDataReceived+=record;
                        if(!p.Start())throw new InvalidOperationException("PowerShell startup failed.");
                        p.BeginOutputReadLine();p.BeginErrorReadLine();p.WaitForExit();code=p.ExitCode;
                    }}catch(Exception ex){lock(output)output.AppendLine(ex.ToString());}
                    string detail;lock(output)detail=output.ToString();
                    try{File.WriteAllText(log,detail,Encoding.UTF8);}catch{}
                    try{Directory.Delete(session,true);}catch{}
                    try{dlg.BeginInvoke((Action)delegate{
                        busy=false;marker=null;refresh();
                        if(code==0){progress.Value=100;status.Text=UiText("已安装 · SHA256 校验通过","Installed · SHA256 verified");}
                        else if(code==2){progress.Value=0;status.Text=UiText("已取消，原运行环境未改动。","Cancelled; previous runtime unchanged.");}
                        else{progress.Value=0;status.Text=UiText("失败，请查看安装日志。","Failed. See the installation log.");FgsMessageBox.Show(dlg,detail.Length>1200?detail.Substring(detail.Length-1200)+"\n"+log:detail+"\n"+log,"RIFE",MessageBoxButtons.OK,MessageBoxIcon.Error);}
                        if(cmbInterpolationMode!=null)cmbInterpolationMode.Invalidate();
                        UpdateMediaDrivenUi(GetSelectedMediaInfo());UpdateBitrateDisplays();
                    });}catch(InvalidOperationException){}
                });
            };
            online.Click+=delegate{run("ONLINE",null,null);};
            offline.Click+=delegate{
                using(var zip=new OpenFileDialog{Title=UiText("选择原始 v1.0.2 portable ZIP","Select original v1.0.2 portable ZIP"),Filter="ZIP (*.zip)|*.zip",CheckFileExists=true})
                using(var trt=new FolderBrowserDialog{Description=UiText("选择 TensorRT 10.14.1.48 对应显卡目录","Select TensorRT 10.14.1.48 GPU directory")}){
                    if(zip.ShowDialog(dlg)==DialogResult.OK&&trt.ShowDialog(dlg)==DialogResult.OK)run("OFFLINE",zip.FileName,trt.SelectedPath);
                }
            };
            verify.Click+=delegate{run("VERIFY",null,null);};
            refresh();
        }

        private void ShowMvuSettings()
        {
            string updated;
            if(!EditMvuSettings(this,config.Get(MvuBackendCore.ConfigKey),out updated))return;
            try {
                config.Save(new Dictionary<string,string>{{MvuBackendCore.ConfigKey,updated}});
                config.Load();UpdateMediaDrivenUi(GetSelectedMediaInfo());UpdateBitrateDisplays();
                AddTimelineRow(UiText("MVUtensils 高级参数已保存","MVUtensils settings saved"),ColorMuted);
            }catch(Exception ex){FgsMessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Error);}
        }
        private void StartMvuRuntime(Form owner)
        {
            if(setupTestMode||(bridgeTaskCoordinator!=null&&bridgeTaskCoordinator.IsActive)){
                FgsMessageBox.Show(owner,UiText("设置测试或编码运行时不能维护运行环境。","Runtime maintenance is unavailable during setup tests or active encoding."));return;
            }
            string mode=config.Get("NETWORK_PROXY_MODE"),proxy=config.Get("NETWORK_PROXY_URL");
            if(FgsMessageBox.Show(owner,UiText("验证共享 VapourSynth 环境；若不存在则安装 R82 / BestSource R21。不修改已有环境或 OpenSVPFlow 插件。继续？","Verify the shared VapourSynth runtime, or install R82 / BestSource R21 if missing. Existing environments and SVP plugins are left unchanged. Continue?"),
                "MVUtensils",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
            LibraryToolResult result=NativeLibraryToolDialog.Show(owner,"MVUtensils",delegate(CancellationToken token,Action<string> log){
                var core=new NativeSetupCore(appRoot,false,token,log,
                    (url,path,limit,ct,write)=>NativeSetupCore.Download(url,path,limit,mode,proxy,ct,write),
                    (exe,args,cwd,env,ct,write)=>NativeLibraryTools.RunProcessEnvironment(exe,args,cwd,env,1200000,ct,write));
                return core.Install("MVUtensils");
            });
            if(result.Success==1&&!result.Cancelled&&result.Failed==0)FgsMessageBox.Show(owner,UiText("MVUtensils CPU 自检通过。","MVUtensils CPU self-test passed."));
            else if(!result.Cancelled)FgsMessageBox.Show(owner,UiText("验证/安装失败，请查看工具日志。","Verification/installation failed. See the tool log."));
        }

        private bool EditMvuSettings(IWin32Window owner,string existing,out string updated)
        {
            updated=existing;string accepted=null;
            Dictionary<string,string> initial;
            try{initial=MvuBackendCore.Read(existing);}
            catch(Exception ex){FgsMessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Error);initial=MvuBackendCore.Read(MvuBackendCore.Default);}
            using(var dlg=new SettingsDialogForm())
            using(var tips=new ThemeToolTip())
            {
                UiTheme.SeedDialogColors(dlg,selectedDarkTheme);
                dlg.Name="MVU_ADVANCED_DIALOG";dlg.Text="MVUtensils · "+UiText("高级参数","Advanced settings");
                dlg.StartPosition=FormStartPosition.CenterParent;dlg.FormBorderStyle=FormBorderStyle.FixedDialog;
                dlg.MaximizeBox=false;dlg.MinimizeBox=false;dlg.ShowInTaskbar=false;dlg.ClientSize=new Size(600,446);
                dlg.Font=UiFont(9f,FontStyle.Regular);dlg.SuspendLayout();
                var tabs=new ThemeTabControl{DarkTheme=selectedDarkTheme,Location=new Point(10,10),Size=new Size(580,380),Padding=new Point(10,3)};
                var controls=new Dictionary<string,Control>(StringComparer.Ordinal);
                string[] groups={"fps","motion","denoise","stab","blur","diagnostic"};
                string[] titles={UiText("插帧","Interpolation"),UiText("运动分析","Motion analysis"),UiText("时域降噪","Temporal denoise"),UiText("防抖","Stabilization"),UiText("运动模糊","Motion blur"),UiText("诊断输出","Diagnostics")};
                for(int i=0;i<groups.Length;i++){
                    var page=new AdvancedSettingsPage(selectedDarkTheme,titles[i]);page.AutoScroll=true;page.Name="MVU_PAGE_"+groups[i];
                    int y=12;
                    foreach(var field in MvuBackendCore.Fields) {
                        if(field.Group!=groups[i])continue;
                        var label=new ThemeLabel{Text=UiText(field.Zh,field.En),Location=new Point(18,y),Size=new Size(290,28),TextAlign=ContentAlignment.MiddleLeft};
                        Control editor;
                        if(field.Choices=="true false")editor=new ThemeCheckBox{Checked=initial[field.Key]=="true",Location=new Point(326,y+3),Size=new Size(130,24)};
                        else if(field.Choices!=null){
                            var combo=new ThemeComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Location=new Point(326,y),Size=new Size(210,26)};
                            string[] values=field.Choices.Split(' ');
                            foreach(string value in values) {
                                if(field.Key=="search")combo.Items.Add(new[]{"0 · Logarithmic","1 · Exhaustive","2 · Hexagon","3 · Uneven multi-hexagon","4 · Horizontal","5 · Vertical"}[int.Parse(value)]);
                                else if(field.Key=="diagnostic")combo.Items.Add(new[]{UiText("关闭","Off"),UiText("运动矢量长度","Vector length"),"SAD",UiText("遮挡遮罩","Occlusion mask"),UiText("块运动补偿","Compensate"),UiText("像素运动补偿","Flow"),UiText("切镜检测","Scene detection"),UiText("全局运动补偿","Global compensation")}[Array.IndexOf(values,value)]);
                                else if(field.Key=="method")combo.Items.Add(value=="flowfps"?UiText("FlowFPS（任意帧率）","FlowFPS (arbitrary FPS)"):UiText("FlowInter（整数倍）","FlowInter (integer multiple)"));
                                else if(field.Key=="stabilize")combo.Items.Add(value=="off"?UiText("关闭","Off"):value=="estimate"?UiText("FFT 全局运动估算","FFT global motion"):UiText("运动矢量分析","Motion vectors"));
                                else combo.Items.Add(value);
                            }
                            combo.SelectedIndex=Array.IndexOf(values,initial[field.Key]);editor=combo;
                        }else{
                            var number=new ThemeNumericUpDown{Location=new Point(326,y),Size=new Size(140,26),Minimum=field.Min,Maximum=field.Max,Increment=field.Step,DecimalPlaces=field.Min%1!=0||field.Step<1?2:0};
                            number.Value=decimal.Parse(initial[field.Key],CultureInfo.InvariantCulture);editor=number;
                        }
                        editor.Name="MVU_"+field.Key.ToUpperInvariant();page.Controls.Add(label);page.Controls.Add(editor);controls.Add(field.Key,editor);
                        string hint=field.Key=="interpolate"?UiText("关闭后仍可使用降噪、防抖和运动模糊；CFR 保持源帧率，VFR 按真实时间轴输出标称 CFR。主界面插帧总开关启用整个模块。","Off retains source CFR; VFR is mapped to the nominal CFR using its presentation timestamps. Other restoration filters remain active. The main interpolation checkbox enables the entire module."):field.Key=="diagnostic"?UiText("诊断画面将替换正常输出，不插帧，仅限 SDR；文件名含 Diag。","Replaces normal video with a diagnostic view, source FPS, SDR only; filename includes Diag."):field.Key=="method"?UiText("FlowInter 支持 1~8 倍整数倍率，额外遮挡遮罩仅用于 FlowFPS。","FlowInter supports integer 1–8x ratios; extra occlusion mask is FlowFPS-only."):field.Key=="analysis8"?UiText("仅降低分析位深，合成和降噪仍使用原始高位深样本。","Reduces analysis depth only; synthesis and denoise still use original high-depth samples."):field.Key+" · "+UiText("默认值：","Default: ")+field.Value;
                        tips.SetToolTip(label,hint);tips.SetToolTip(editor,hint);y+=30;
                    }
                    page.AutoScrollMinSize=new Size(0,y+8);tabs.TabPages.Add(page);
                }
                dlg.Controls.Add(tabs);
                var defaults=new ThemeButton{Text=lang.T("config.defaults"),Location=new Point(18,402),Size=new Size(112,30)};
                var runtime=new ThemeButton{Name="MVU_RUNTIME",Text=UiText("验证 / 安装运行环境","Verify / install runtime"),Location=new Point(140,402),Size=new Size(220,30)};
                runtime.Click+=delegate{StartMvuRuntime(dlg);};
                var ok=new ThemeButton{Name="MVU_OK",Text=lang.T("advanced.ok"),Location=new Point(394,402),Size=new Size(88,30)};
                var cancel=new ThemeButton{Text=lang.T("advanced.cancel"),DialogResult=DialogResult.Cancel,Location=new Point(490,402),Size=new Size(88,30)};
                defaults.Click+=delegate{
                    foreach(var field in MvuBackendCore.Fields){
                        var c=controls[field.Key];var check=c as CheckBox;var combo=c as ComboBox;var number=c as NumericUpDown;
                        if(check!=null)check.Checked=field.Value=="true";else if(combo!=null)combo.SelectedIndex=Array.IndexOf(field.Choices.Split(' '),field.Value);
                        else number.Value=decimal.Parse(field.Value,CultureInfo.InvariantCulture);
                    }
                };
                ok.Click+=delegate{
                    try{
                        var values=new Dictionary<string,string>();
                        foreach(var field in MvuBackendCore.Fields) {
                            var c=controls[field.Key];var check=c as CheckBox;var combo=c as ComboBox;var number=c as NumericUpDown;
                            values[field.Key]=check!=null?(check.Checked?"true":"false"):combo!=null?field.Choices.Split(' ')[combo.SelectedIndex]:number.Value.ToString(CultureInfo.InvariantCulture);
                        }
                        accepted=MvuBackendCore.Serialize(MvuBackendCore.Read(MvuBackendCore.Serialize(values)));
                        dlg.DialogResult=DialogResult.OK;dlg.Close();
                    }catch(Exception ex){FgsMessageBox.Show(dlg,ex.Message,dlg.Text,MessageBoxButtons.OK,MessageBoxIcon.Error);}
                };
                dlg.Controls.AddRange(new Control[]{defaults,runtime,ok,cancel});dlg.AcceptButton=ok;dlg.CancelButton=cancel;
                AttachThemeWindow(dlg);dlg.ResumeLayout(true);
                if(dlg.ShowDialog(owner)!=DialogResult.OK)return false;
            }
            updated=accepted;return true;
        }

        private int QtgmcModeIndex()
        {
            int mode=config.GetInt("QTGMC_MODE",3);
            return mode>=3&&mode<=6?mode:3;
        }

        private void RefreshQtgmcShortcut()
        {
            if(qtgmcShortcut==null)return;
            qtgmcShortcut.Enabled=cmbDeintMethod.Enabled&&cmbDeintMethod.SelectedIndex==3;
            int mode=QtgmcModeIndex();
            string text=(mode==4||mode==6?"Faster":"Slower")+" / "+(mode>=5?"1x":"2x")+" / "+config.Get("QTGMC_PARITY");
            lutToolTip.SetToolTip(qtgmcShortcut,"QTGMC (Rust) · "+text);
        }

        private void ShowQtgmcQuickSettings()
        {
            if(cmbDeintMethod.SelectedIndex!=3||!cmbDeintMethod.Enabled)return;
            int mode=QtgmcModeIndex();
            using(var dlg=new SettingsDialogForm())
            {
                UiTheme.SeedDialogColors(dlg,selectedDarkTheme);
                dlg.Name="QTGMC_QUICK_DIALOG";dlg.Text="QTGMC (Rust)";
                dlg.Font=UiFont(9f,FontStyle.Regular);dlg.StartPosition=FormStartPosition.CenterParent;
                dlg.FormBorderStyle=FormBorderStyle.FixedDialog;dlg.MinimizeBox=dlg.MaximizeBox=false;dlg.ShowInTaskbar=false;
                dlg.ClientSize=new Size(356,168);
                var speed=Combo(new[]{"Slower","Faster"},(mode-3)%2);
                var rate=Combo(new[]{"2x","1x"},mode>=5?1:0);
                int field=Array.IndexOf(new[]{"AUTO","TFF","BFF"},config.Get("QTGMC_PARITY"));
                var parity=Combo(new[]{UiText("自动 (Auto)","Auto"),"TFF","BFF"},Math.Max(0,field));
                speed.Name="QTGMC_SPEED";rate.Name="QTGMC_RATE";parity.Name="QTGMC_PARITY";
                var rows=new TableLayoutPanel{Location=new Point(12,12),Size=new Size(332,108),ColumnCount=2,RowCount=3,Margin=Padding.Empty};
                rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,35));
                rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,65));
                for(int i=0;i<3;i++)rows.RowStyles.Add(new RowStyle(SizeType.Percent,100f/3));
                var names=new[]{UiText("速度","Speed"),UiText("倍率","Multiplier"),UiText("场序","Field order")};
                var combos=new[]{speed,rate,parity};
                for(int i=0;i<3;i++){
                    rows.Controls.Add(new ThemeLabel{Text=names[i],Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft},0,i);
                    rows.Controls.Add(combos[i],1,i);
                }
                var defaults=new ThemeButton{Name="QTGMC_QUICK_DEFAULTS",Text=lang.T("config.defaults"),Location=new Point(12,126),Size=new Size(104,30)};
                var ok=new ThemeButton{Name="QTGMC_QUICK_OK",Text=lang.T("advanced.ok"),Location=new Point(168,126),Size=new Size(84,30)};
                var cancel=new ThemeButton{Name="QTGMC_QUICK_CANCEL",Text=lang.T("advanced.cancel"),Location=new Point(260,126),Size=new Size(84,30),DialogResult=DialogResult.Cancel};
                defaults.Click+=delegate{speed.SelectedIndex=rate.SelectedIndex=parity.SelectedIndex=0;};
                ok.Click+=delegate{
                    try{
                        config.Save(new Dictionary<string,string>{{"QTGMC_MODE",(3+speed.SelectedIndex+2*rate.SelectedIndex).ToString(CultureInfo.InvariantCulture)},{"QTGMC_PARITY",new[]{"AUTO","TFF","BFF"}[parity.SelectedIndex]}});
                        dlg.DialogResult=DialogResult.OK;dlg.Close();
                    }catch(Exception ex){FgsMessageBox.Show(dlg,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
                };
                dlg.Controls.AddRange(new Control[]{rows,defaults,ok,cancel});dlg.AcceptButton=ok;dlg.CancelButton=cancel;AttachThemeWindow(dlg);
                if(dlg.ShowDialog(this)==DialogResult.OK){UpdateMediaDrivenUi(GetSelectedMediaInfo());UpdateBitrateDisplays();}
            }
        }

        private void ShowProcessingQuickSettings(bool hdrOnly)
        {
            string scope=hdrOnly?"HDR":ProcessingQuickSettingsPolicy.Scope(NvencInterpolationCore.StoredIndex(cmbInterpolationMode.SelectedIndex));
            if(scope=="MVU"){ShowMvuSettings();return;}
            ShowAdvancedSettingsDialog(hdrOnly?4:3,scope);
        }

        private void ShowAdvancedSettingsDialog(int initialTab)
        {
            ShowAdvancedSettingsDialog(initialTab,null);
        }

        private void ShowAdvancedSettingsDialog(int initialTab,string quickScope)
        {
            config.Load();
            string hardwareBefore = quickScope==null?HardwareCapabilityCore.ConfigurationKey(CreateHardwareRequest()):null;
            using (Form dlg = new SettingsDialogForm())
            using (ToolTip interpTips = new ThemeToolTip())
            {
                // Seed the initial paint before font/layout can create native handles.
                UiTheme.SeedDialogColors(dlg,selectedDarkTheme);
                dlg.SuspendLayout();
                dlg.Text = lang.T("advanced.title");
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.ShowInTaskbar = false;
                dlg.ClientSize = new Size(760, 568);
                dlg.Font = UiFont(9f, FontStyle.Regular);

                TabControl tabs = new ThemeTabControl {DarkTheme=selectedDarkTheme,Padding=new Point(14,3)}; tabs.SuspendLayout(); tabs.Location = new Point(10, 10); tabs.Size = new Size(740, 490);
                TabPage enc = new AdvancedSettingsPage(selectedDarkTheme,"AV1");
                TabPage svtPage = new AdvancedSettingsPage(selectedDarkTheme,"SVT-AV1");
                TabPage hevcPage = new AdvancedSettingsPage(selectedDarkTheme,"HEVC");
                TabPage h264Page = new AdvancedSettingsPage(selectedDarkTheme,"H264");
                TabPage audioPage = new AdvancedSettingsPage(selectedDarkTheme,UiText("音频", "Audio"));
                TabPage interp = new AdvancedSettingsPage(selectedDarkTheme,lang.T("advanced.tab.interp"));
                TabPage otherPage=new AdvancedSettingsPage(selectedDarkTheme,UiText("其它","Other"));otherPage.Name="OTHER_PAGE";
                var skipQueueFailed=new ThemeCheckBox {Name="QUEUE_SKIP_FAILED",Text=UiText("跳过队列中失败的文件","Skip failed files in queue"),Checked=config.GetBool("QUEUE_SKIP_FAILED"),AutoSize=true,Location=new Point(24,28)};
                otherPage.Controls.Add(skipQueueFailed);
                otherPage.Controls.Add(new ThemeLabel {Text=UiText("勾选后，处理失败会保留失败状态并继续下一项。\n取消任务仍会停止整个队列；队列结束会报告失败。\n再次开始仅处理未完成项；右键重置状态可重做已完成文件。","Continue after processing failures; retain failed status.\nCancellation stops the queue. Final result still reports failures.\nStart retries unfinished items; right-click Reset status to rerun completed files."),Location=new Point(24,70),Size=new Size(670,95),ForeColor=ColorMuted});
                var otherFaststart = new ThemeCheckBox {
                    Name = "MP4_FASTSTART", Text = UiText("MP4 网页播放优化 (faststart)", "MP4 web playback optimization (faststart)"),
                    Checked = config.GetBool("MP4_FASTSTART"), AutoSize = true, Location = new Point(24, 180)
                };
                var otherAutoPreview = new ThemeCheckBox {
                    Name = "OUTPUT_PREVIEW_AUTO_OPEN", Text = UiText("编码时自动打开输出预览", "Open output preview automatically when encoding"),
                    Checked = config.GetBool("OUTPUT_PREVIEW_AUTO_OPEN"), AutoSize = true, Location = new Point(24, 216)
                };
                otherPage.Controls.AddRange(new Control[] { otherFaststart, otherAutoPreview });
                TabPage hdr = new AdvancedSettingsPage(selectedDarkTheme,"HDR");
                tabs.Name="ADVANCED_TABS";enc.Name="ENCODER_AV1";svtPage.Name="ENCODER_SVT";hevcPage.Name="ENCODER_HEVC";h264Page.Name="ENCODER_H264";audioPage.Name="AUDIO_PAGE";
                tabs.TabPages.Add(enc); tabs.TabPages.Add(svtPage); tabs.TabPages.Add(hevcPage); tabs.TabPages.Add(h264Page); tabs.TabPages.Add(interp); tabs.TabPages.Add(hdr);tabs.TabPages.Add(audioPage);tabs.TabPages.Add(otherPage); dlg.Controls.Add(tabs);
                foreach(TabPage page in tabs.TabPages)page.SuspendLayout();

                var encodingTip=new ThemeToolTip();dlg.Disposed+=delegate{encodingTip.Dispose();};
                encodingTip.InitialDelay=400;encodingTip.ReshowDelay=100;encodingTip.AutoPopDelay=25000;encodingTip.ShowAlways=true;
                var encoderEditors=new Dictionary<string,EncoderOptionsEditor>();
                string[] families={"AV1","HEVC","H264"};TabPage[] encoderPages={enc,hevcPage,h264Page};
                for(int i=0;i<families.Length;i++) {
                    var hardware=BuildEncoderOptions(families[i],false,encodingTip);
                    var software=BuildEncoderOptions(families[i],true,encodingTip);
                    encoderEditors[families[i]+"_HW"]=hardware;encoderEditors[families[i]+"_CPU"]=software;
                    hardware.Surface.Location=new Point(0,0);encoderPages[i].Controls.Add(hardware.Surface);
                    if(i==0){
                        LayoutSvtPage(software);
                        svtPage.Controls.Add(software.Surface);
                    }else{
                        software.Surface.Location=new Point(0,hardware.Surface.Height+4);
                        encoderPages[i].Controls.Add(software.Surface);
                    }
                }
                var audioModes=new[]{"FGS","SMART","COPY","AAC"};var audioRates=new[]{"SOURCE","128","160","192","256","320"};
                var audioMode=new ThemeComboBox{Name="AUDIO_MODE",DropDownStyle=ComboBoxStyle.DropDownList,Location=new Point(190,42),Size=new Size(490,26)};
                audioMode.Items.AddRange(new object[]{UiText("跟随容器（原有行为）","Follow container (existing behavior)"),UiText("智能保留：兼容音轨复制，否则 AAC","Smart: copy compatible tracks, otherwise AAC"),UiText("全部复制（不兼容则停止）","Copy all (stop if incompatible)"),UiText("全部转 AAC","Encode all to AAC")});
                audioMode.SelectedIndex=Math.Max(0,Array.IndexOf(audioModes,config.Get("AUDIO_MODE").ToUpperInvariant()));
                var audioRate=new ThemeComboBox{Name="AUDIO_BITRATE",DropDownStyle=ComboBoxStyle.DropDownList,Location=new Point(190,80),Size=new Size(260,26)};
                audioRate.Items.AddRange(new object[]{UiText("接近源音轨（估算/回退）","Near source (estimate/fallback)"),"128 kbps","160 kbps","192 kbps","256 kbps","320 kbps"});
                int rateIndex=Array.IndexOf(audioRates,config.Get("AUDIO_BITRATE").ToUpperInvariant());audioRate.SelectedIndex=rateIndex<0?4:rateIndex;
                audioMode.SelectedIndexChanged+=delegate{audioRate.Enabled=audioMode.SelectedIndex!=2;};audioRate.Enabled=audioMode.SelectedIndex!=2;
                audioPage.Controls.AddRange(new Control[]{new ThemeLabel{Text=UiText("所有编码方式共用","Shared by all encoders"),Location=new Point(28,12),Size=new Size(650,24),Font=UiFont(9f,FontStyle.Bold)},new ThemeLabel{Text=UiText("音频处理","Audio policy"),Location=new Point(28,46),Size=new Size(155,24)},audioMode,new ThemeLabel{Text=UiText("AAC 音频码率","AAC bitrate"),Location=new Point(28,84),Size=new Size(155,24)},audioRate,new ThemeLabel{Name="AUDIO_INFO",Text=UiText("复制音轨不使用 AAC 码率设置。","Copied tracks ignore AAC bitrate."),Location=new Point(28,120),Size=new Size(650,36),ForeColor=ColorMuted}});
                encodingTip.SetToolTip(audioMode,UiText("FGS 推荐：跟随容器；MP4 按原有兼容策略处理，MKV 保留音轨。智能模式复制兼容音轨，否则转 AAC。全部复制遇到不兼容时停止。","FGS default: follow container. Smart copies compatible tracks, otherwise AAC. Copy-all stops on incompatibility."));
                encodingTip.SetToolTip(audioRate,UiText("默认 256 kbps。仅对转 AAC 的音轨生效，复制不升码率。接近源：先用音轨码率，缺失时最多读取128个音频包估算；仍未知按声道回退（单声道64、双声道128、多声道384k）。不代表跨编码器同等音质。","Default 256 kbps; encoded AAC tracks only. Near-source uses track metadata or up to 128 audio packets, then channel fallback: mono64/stereo128/multichannel384k."));
                Label svpPresetLabel = new ThemeLabel { Text=UiText("总体预设","Overall preset") };
                ComboBox svpPreset = new ThemeComboBox { Name="SVP_PRESET", DropDownStyle=ComboBoxStyle.DropDownList };
                svpPreset.Items.AddRange(new object[]{UiText("平滑","Smooth"),UiText("平衡","Balanced")});
                svpPreset.SelectedIndex=config.Get("SVP_PRESET")=="BALANCED"?1:0;
                interp.Controls.AddRange(new Control[]{svpPresetLabel,svpPreset});
                Label algoLabel = new ThemeLabel(); algoLabel.Text = UiText("插帧算法", "SmoothFps Algo"); algoLabel.Location = new Point(18, 18); algoLabel.Size = new Size(150, 24); interp.Controls.Add(algoLabel);
                ComboBox algo = new ThemeComboBox(); algo.DropDownStyle = ComboBoxStyle.DropDownList; algo.Location = new Point(180, 14); algo.Size = new Size(150, 26);
                foreach (string item in new string[] { "1", "2", "11", "13", "21", "22", "23" }) algo.Items.Add(item);
                int ai = algo.Items.IndexOf(config.Get("SVP_ALGO")); algo.SelectedIndex = ai >= 0 ? ai : 3; interp.Controls.Add(algo);
                Label analyseLabel = new ThemeLabel(); analyseLabel.Text = UiText("分析方案", "Analyse Profile"); analyseLabel.Location = new Point(18, 54); analyseLabel.Size = new Size(150, 24); interp.Controls.Add(analyseLabel);
                ComboBox analyse = new ThemeComboBox(); analyse.DropDownStyle = ComboBoxStyle.DropDownList; analyse.Location = new Point(180, 50); analyse.Size = new Size(150, 26);
                analyse.Items.Add(lang.T("advanced.analyse_recommended")); analyse.Items.Add(lang.T("advanced.analyse_baseline")); analyse.SelectedIndex = string.Equals(config.Get("SVP_ANALYSE"), "BASE", StringComparison.OrdinalIgnoreCase) ? 1 : 0; interp.Controls.Add(analyse);
                Label maskLabel = new ThemeLabel(); maskLabel.Text = UiText("伪影遮罩范围", "Artifact Mask Area"); maskLabel.Location = new Point(18, 90); maskLabel.Size = new Size(150, 24); interp.Controls.Add(maskLabel);
                NumericUpDown mask = new ThemeNumericUpDown(); mask.Location = new Point(180, 86); mask.Size = new Size(120, 26); mask.Minimum = 0; mask.Maximum = 100; mask.Increment = 5; mask.Value = Math.Max(mask.Minimum, Math.Min(mask.Maximum, config.GetInt("SVP_MASK_AREA", 100))); interp.Controls.Add(mask);
                Label speedLabel = new ThemeLabel { Text = UiText("速度档位", "Speed"), Location = new Point(18, 126), Size = new Size(155, 24) }; interp.Controls.Add(speedLabel);
                ComboBox svpSpeed = new ThemeComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(180, 122), Size = new Size(150, 26) };
                svpSpeed.Items.AddRange(new object[] { "FGS", "medium", "fast", "faster", "fastest" });
                svpSpeed.SelectedItem = config.Get("SVP_SPEED"); if (svpSpeed.SelectedIndex < 0) svpSpeed.SelectedIndex = 0; interp.Controls.Add(svpSpeed);
                Label tuningLabel = new ThemeLabel { Text = UiText("调校预设", "Tuning"), Location = new Point(18, 162), Size = new Size(155, 24) }; interp.Controls.Add(tuningLabel);
                ComboBox svpTuning = new ThemeComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(180, 158), Size = new Size(150, 26) };
                svpTuning.Items.AddRange(new object[] { "FGS", "weak", "film", "smooth", "animation" });
                svpTuning.SelectedItem = config.Get("SVP_TUNING"); if (svpTuning.SelectedIndex < 0) svpTuning.SelectedIndex = 0; interp.Controls.Add(svpTuning);
                EventHandler updateSvpPresetTip=delegate {
                    string scene=svpPreset.SelectedIndex==1?"scene:{blend:false,mode:3}":
                        (string)svpTuning.SelectedItem=="weak"?"scene:{blend:true,mode:0,limits:{blocks:50}}":"scene:{blend:false,mode:0}";
                    string tip=UiText("选择场景处理模式，其余高级设置两档共用。","Selects scene handling. Both presets share the other advanced settings.")+
                        Environment.NewLine+"SmoothFps: algo="+algo.SelectedItem+", "+scene;
                    svpPreset.AccessibleDescription=tip;
                    interpTips.SetToolTip(svpPreset,tip);interpTips.SetToolTip(svpPresetLabel,tip);
                };
                svpPreset.SelectedIndexChanged+=updateSvpPresetTip;
                svpTuning.SelectedIndexChanged+=updateSvpPresetTip;
                algo.SelectedIndexChanged+=updateSvpPresetTip;
                updateSvpPresetTip(null,EventArgs.Empty);
                Label blockLabel = new ThemeLabel { Text = UiText("分块大小", "Block size"), Location = new Point(18, 198), Size = new Size(160, 24) }; interp.Controls.Add(blockLabel);
                ComboBox svpBlock = new ThemeComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(180, 194), Size = new Size(150, 26) };
                svpBlock.Items.AddRange(new object[] { "auto", "8", "16", "32" });
                svpBlock.SelectedItem = config.Get("SVP_BLOCK_SIZE"); if (svpBlock.SelectedIndex < 0) svpBlock.SelectedIndex = 0; interp.Controls.Add(svpBlock);
                EventHandler updateSvpProfile = delegate {
                    bool baseline = svpSpeed.SelectedIndex == 0 && svpTuning.SelectedIndex == 0 && svpBlock.SelectedIndex == 0;
                    analyse.Enabled = baseline; if (!baseline) analyse.SelectedIndex = 0;
                };
                svpSpeed.SelectedIndexChanged += updateSvpProfile; svpTuning.SelectedIndexChanged += updateSvpProfile; svpBlock.SelectedIndexChanged += updateSvpProfile;
                updateSvpProfile(null, EventArgs.Empty);
                Label frucPerfLabel = new ThemeLabel(); frucPerfLabel.Text = UiText("性能档位", "Performance"); frucPerfLabel.Location = new Point(18, 238); frucPerfLabel.Size = new Size(150, 24); interp.Controls.Add(frucPerfLabel);
                ComboBox frucPerf = new ThemeComboBox(); frucPerf.DropDownStyle = ComboBoxStyle.DropDownList; frucPerf.Location = new Point(180, 234); frucPerf.Size = new Size(150, 26);
                frucPerf.Items.Add("slow"); frucPerf.Items.Add("medium"); frucPerf.Items.Add("fast"); string savedPerf = config.Get("FRUC_PERF").ToLowerInvariant(); frucPerf.SelectedIndex = savedPerf == "slow" ? 0 : (savedPerf == "fast" ? 2 : 1); interp.Controls.Add(frucPerf);
                Label frucGridLabel = new ThemeLabel(); frucGridLabel.Text = UiText("光流网格", "Optical flow grid"); frucGridLabel.Location = new Point(18, 274); frucGridLabel.Size = new Size(150, 24); interp.Controls.Add(frucGridLabel);
                ComboBox frucGrid = new ThemeComboBox(); frucGrid.DropDownStyle = ComboBoxStyle.DropDownList; frucGrid.Location = new Point(180, 270); frucGrid.Size = new Size(150, 26);
                string supportedFrucGrids=SharedFrucCore.SupportedGrids(hardwareCaps==null?"":hardwareCaps.FrucEvidence);
                frucGrid.Items.Add("auto");
                foreach(string size in new[]{"1","2","4","8"})
                    if(supportedFrucGrids.Length==0 || Array.IndexOf(supportedFrucGrids.Split(','),size)>=0 || config.Get("FRUC_GRID")==size)frucGrid.Items.Add(size);
                 int gridIndex = frucGrid.Items.IndexOf(config.Get("FRUC_GRID").ToLowerInvariant()); frucGrid.SelectedIndex = gridIndex >= 0 ? gridIndex : 0; interp.Controls.Add(frucGrid);
                // Localize only the displayed text. SelectedItem remains the original
                // upstream token, so config/GUI/CLI parameters never receive translations.
                var interpolationNames = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
                    {"weak","低伪影优先"},{"auto","自动"},{"slow","慢速"},{"medium","中等"},{"fast","快速"},
                    {"faster","更快"},{"fastest","最快"},{"film","电影"},{"smooth","流畅"},{"animation","动画"}
                };
                foreach(ComboBox choice in new ComboBox[]{svpSpeed,svpTuning,svpBlock,frucPerf,frucGrid}) {
                    choice.Format+=delegate(object sender,ListControlConvertEventArgs e) {
                        string translated;
                        if(object.ReferenceEquals(sender,frucGrid)) {
                            string token=Convert.ToString(e.ListItem,CultureInfo.InvariantCulture);
                            if(token=="auto")e.Value=UiText("自动：最大可用", "Auto: largest supported")+(supportedFrucGrids.Length==0?"":" ("+SharedFrucCore.LargestGrid("grid_supported="+supportedFrucGrids)+")");
                            else if(supportedFrucGrids.Length>0 && Array.IndexOf(supportedFrucGrids.Split(','),token)<0)e.Value=token+UiText("（不支持）"," (unsupported)");
                            return;
                        }
                        if(string.Equals(lang.Code,"zh-CN",StringComparison.OrdinalIgnoreCase) && interpolationNames.TryGetValue(Convert.ToString(e.ListItem,CultureInfo.InvariantCulture),out translated))e.Value=translated;
                    };
                    choice.FormattingEnabled=true;
                }
                Button updateSvp = new ThemeButton { Text = UiText("检查更新", "Check for updates"), Location = new Point(22, 514), Size = new Size(150, 30) };
                Button rebuildSvp = new ThemeButton { Text = UiText("重建运行环境", "Rebuild runtime"), Location = new Point(188, 514), Size = new Size(150, 30) };
                updateSvp.Click += delegate { StartNativeSvpMaintenance(dlg, false); };
                rebuildSvp.Click += delegate { StartNativeSvpMaintenance(dlg, true); };
                dlg.Controls.Add(updateSvp);
                dlg.Controls.Add(rebuildSvp);

                Func<string,decimal,decimal,int,NumericUpDown> extraNumber = delegate(string key,decimal fallback,decimal maximum,int y) {
                    NumericUpDown field = new ThemeNumericUpDown { Location=new Point(560,y),Size=new Size(110,26),Minimum=0,Maximum=maximum,DecimalPlaces=2,Increment=0.1m };
                    decimal value; if(!decimal.TryParse(config.Get(key),NumberStyles.Float,CultureInfo.InvariantCulture,out value))value=fallback;
                    field.Value=Math.Max(0,Math.Min(maximum,value));interp.Controls.Add(field);return field;
                };
                Func<string,int,Label> extraLabel = delegate(string text,int y) { var label=new ThemeLabel { Text=text,Location=new Point(360,y+4),Size=new Size(195,24) };interp.Controls.Add(label);return label; };
                Label dedupLabel=extraLabel(UiText("重复帧阈值","Dedup threshold"),18);
                NumericUpDown dedup=extraNumber("SVP_DEDUP",0,10,18);
                CheckBox still = new ThemeCheckBox { Text=UiText("保护静止文字 / 标识","Protect still text / logos"),Checked=config.GetBool("SVP_STILL"),Location=new Point(360,58),Size=new Size(310,26) };interp.Controls.Add(still);
                Label stillLimitLabel=extraLabel("Still limit",90);NumericUpDown stillLimit=extraNumber("SVP_STILL_LIMIT",4.5m,100,90);
                Label stillEdgeLabel=extraLabel("Still edge",122);NumericUpDown stillEdge=extraNumber("SVP_STILL_EDGE",5,100,122);
                Label stillToleranceLabel=extraLabel("Still tolerance",154);NumericUpDown stillTolerance=extraNumber("SVP_STILL_TOLERANCE",30,100,154);
                CheckBox peel = new ThemeCheckBox { Text=UiText("剥离 HUD 后重合成（Peel）","Peel HUD, then restore"),Checked=config.GetBool("SVP_PEEL"),Location=new Point(360,194),Size=new Size(310,26) };interp.Controls.Add(peel);
                Label peelLimitLabel=extraLabel("Peel limit",226);NumericUpDown peelLimit=extraNumber("SVP_PEEL_LIMIT",6,100,226);
                EventHandler refreshExtra = delegate { stillLimit.Enabled=stillEdge.Enabled=stillTolerance.Enabled=still.Checked;peelLimit.Enabled=peel.Checked; };
                still.CheckedChanged+=refreshExtra;peel.CheckedChanged+=refreshExtra;refreshExtra(null,EventArgs.Empty);
                Label aiModeLabel=new ThemeLabel {Text=UiText("质量档位","Quality"),Location=new Point(360,352),Size=new Size(150,24)};interp.Controls.Add(aiModeLabel);
                ComboBox aiMode=new ThemeComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Location=new Point(515,350),Size=new Size(150,26)};
                aiMode.Items.AddRange(new object[]{"low","medium","high"});int aiIndex=aiMode.Items.IndexOf(config.Get("NVENC_AI_MODE"));aiMode.SelectedIndex=aiIndex<0?1:aiIndex;interp.Controls.Add(aiMode);
                Label echoSceneLabel=new ThemeLabel {Text=UiText("切镜阈值","Scene cut threshold")};
                var rifePicker=new ThemeComboBox{Name="RIFE_MODEL",DropDownStyle=ComboBoxStyle.DropDownList};
                foreach(var model in RifeModelCore.Models)rifePicker.Items.Add(model[1]);
                rifePicker.SelectedIndex=Array.FindIndex(RifeModelCore.Models,m=>m[0]==config.Get("RIFE_MODEL"));
                if(rifePicker.SelectedIndex<0)rifePicker.SelectedIndex=0;
                NumericUpDown echoScene=extraNumber("ECHO_SCENE_THRESHOLD",10,100,342);echoScene.Name="ECHO_SCENE_THRESHOLD";
                ComboBox echoScale=new ThemeComboBox {Name="ECHO_SYNTH_SCALE",DropDownStyle=ComboBoxStyle.DropDownList};
                Label echoScaleLabel=new ThemeLabel {Text=UiText("分析缩放","Analysis scale")};
                echoScale.Items.AddRange(new object[]{"2","4"});echoScale.SelectedIndex=config.Get("ECHO_SYNTH_SCALE")=="4"?1:0;
                interp.Controls.AddRange(new Control[]{echoSceneLabel,echoScaleLabel,echoScale});
                Label echoMotionLabel=new ThemeLabel {Text=UiText("运动估计","Motion estimation")};
                ComboBox echoMotion=new ThemeComboBox {Name="ECHO_BIDIRECTIONAL",DropDownStyle=ComboBoxStyle.DropDownList};
                echoMotion.Items.AddRange(new object[]{UiText("单向","Single"),UiText("双向","Bidirectional")});
                echoMotion.SelectedIndex=config.GetBool("ECHO_BIDIRECTIONAL")?1:0;
                CheckBox echoGrain=new ThemeCheckBox {Name="ECHO_GRAIN_AWARE",Text=UiText("抗颗粒运动分析","Grain-aware motion analysis"),Checked=config.GetBool("ECHO_GRAIN_AWARE")};
                interp.Controls.AddRange(new Control[]{echoMotionLabel,echoMotion,echoGrain});
                Label svpHdrBackendLabel=new ThemeLabel {Text=UiText("HDR10 渲染","HDR10 renderer"),Size=new Size(158,24)};interp.Controls.Add(svpHdrBackendLabel);
                ComboBox svpHdrBackend=new ThemeComboBox {Name="SVP_HDR_BACKEND",DropDownStyle=ComboBoxStyle.DropDownList,Size=new Size(150,26)};
                svpHdrBackend.Items.AddRange(new object[]{"GPU16","CPU10"});
                svpHdrBackend.SelectedIndex=config.Get("SVP_HDR_BACKEND")=="CPU10"?1:0;interp.Controls.Add(svpHdrBackend);
                interpTips.SetToolTip(dedup,UiText("仅处理孤立重复帧；亮度采样平均差低于阈值才算重复，不是VFR或音画同步修复。", "Handles isolated repeats using sampled mean luma difference; not a VFR or audio sync repair."));
                interpTips.SetToolTip(still,UiText("上游 GPU 静止遮罩，帮助减少固定文字和标识的拖影。", "Upstream GPU still mask for stationary text and logos."));
                interpTips.SetToolTip(peel,UiText("上游 GPU HUD 剥离/重合成；先单独测试，再测试与Still的组合。", "Upstream GPU HUD peeling; test separately before combining with Still."));

                CheckBox svpFast = new ThemeCheckBox { Name="SVP_FAST_ANALYSIS",Text=UiText("实验性高速分析","Experimental fast analysis"),Checked=!config.GetBool("SVP_EXACT"),Location=new Point(18,314),Size=new Size(325,26) };interp.Controls.Add(svpFast);
                CheckBox svpLean = new ThemeCheckBox { Name="SVP_LEAN",Text=UiText("精简 Super","Lean Super"),Checked=config.GetBool("SVP_LEAN"),Location=new Point(18,346),Size=new Size(325,26) };interp.Controls.Add(svpLean);
                EventHandler refreshSvpFast = delegate {
                    bool cpu10=svpHdrBackend.SelectedIndex==1;
                    if(cpu10) { svpFast.Checked=false;svpLean.Checked=false; }
                    svpFast.Enabled=!cpu10;
                    svpLean.Enabled=!cpu10&&svpFast.Checked;
                    if(!svpFast.Checked)svpLean.Checked=false;
                };
                svpFast.CheckedChanged+=refreshSvpFast;
                svpHdrBackend.SelectedIndexChanged+=refreshSvpFast;
                refreshSvpFast(null,EventArgs.Empty);
                interpTips.SetToolTip(svpFast,UiText("默认关闭：保留精确分析。开启后向 Analyse 传入 gpu:1,exact:false，允许 GPU 快速路径，可能改变运动矢量并增加显存；不保证所有素材都提速。需要同时支持 exact / lean 的新版成对 DLL，旧插件会提示更新；不绑定固定版本。","Off by default: preserve exact analysis. Enables Analyse gpu:1,exact:false; GPU shortcuts may change vectors and increase VRAM. Speed gains depend on the clip. Requires a matched plugin pair supporting exact / lean; no version pin."));
                interpTips.SetToolTip(svpLean,UiText("默认关闭；必须先开启高速分析。向 Super 传入 lean:true，省略由分析链生成的子像素及缩小层；保留速度档位决定的 pel=1/2、gpu=1 和 full=true。仅限新版 OpenSVPFlow Analyse / SmoothFps；HDR10 CPU10 模式及隔行旁路不使用此项。","Off by default; requires fast analysis. Sets Super lean:true, skipping subpel / reduced levels generated by the analysis chain. Only for compatible OpenSVPFlow Analyse / SmoothFps; HDR10 CPU10 and interlaced bypass do not use it."));

                Label hdrLabel = new ThemeLabel(); hdrLabel.Text = lang.T("advanced.hdr_policy"); hdrLabel.Location = new Point(28, 34); hdrLabel.Size = new Size(150, 24); hdr.Controls.Add(hdrLabel);
                ComboBox hdrPolicy = CreateHdrPolicyCombo(); hdrPolicy.Location = new Point(190, 30); hdrPolicy.Size = new Size(330, 26); hdr.Controls.Add(hdrPolicy);
                Label toneLabel = new ThemeLabel(); toneLabel.Text = UiText("色调映射", "Tone mapping"); toneLabel.Location = new Point(28, 82); toneLabel.Size = new Size(150, 24); hdr.Controls.Add(toneLabel);
                ComboBox tone = new ThemeComboBox(); tone.Name="TONE_MAP_ALGO"; tone.DropDownStyle = ComboBoxStyle.DropDownList; tone.Location = new Point(190, 78); tone.Size = new Size(220, 26);
                tone.Items.Add(lang.T("advanced.hable")); tone.Items.Add("Mobius"); tone.Items.Add("Reinhard"); tone.Items.Add("Gamma"); tone.Items.Add("Linear"); tone.Items.Add("Clip"); tone.Items.Add("Vulkan Spline"); tone.Items.Add("Vulkan BT.2390");
                string[] toneValues = HdrToneSettings.Algorithms;
                int selectedTone = Array.IndexOf(toneValues, config.Get("TONE_MAP_ALGO").ToLowerInvariant());
                tone.SelectedIndex = Math.Max(0, selectedTone);
                hdr.Controls.Add(tone);

                var toneEditor = new Panel { Name = "HDR_TONE_EDITOR", Location = new Point(28, 124), Size = new Size(518, HdrToneSettings.For("hable").Length * 34) };
                var toneRows = new Panel[toneValues.Length];
                var toneSliders = new TrackBar[toneValues.Length][];
                TrackBar splineSlope = null;
                ThemeNumericUpDown splineSlopeValue = null;
                ThemeLabel splineSlopeLabel = null;
                string slopeUnavailable = UiText("当前 FFmpeg 不支持斜率调节", "Spline slope unavailable in this FFmpeg");
                for (int i = 0; i < toneValues.Length; i++) {
                    string algorithm = toneValues[i];
                    var definitions = HdrToneSettings.For(algorithm);
                    var initial = HdrToneSettings.Read(algorithm, config.Get(HdrToneSettings.Key(algorithm)));
                    var rows = new Panel { Dock = DockStyle.Fill, Visible = false };
                    var sliders = new TrackBar[definitions.Length];
                    toneRows[i] = rows;
                    toneSliders[i] = sliders;
                    toneEditor.Controls.Add(rows);
                    for (int row = 0; row < definitions.Length; row++) {
                        var field = definitions[row];
                        int firstColorRow = definitions.Length - 2;
                        int displayRow = row < firstColorRow ? row + 2 : row - firstColorRow;
                        int y = displayRow * 34;
                        string caption = UiText(field.Chinese, field.English);
                        var label = new ThemeLabel { Text = caption, Location = new Point(0, y), Size = new Size(180, 26), TextAlign = ContentAlignment.MiddleLeft };
                        var slider = new ThemeTrackBar { TabIndex = displayRow * 3, AutoSize = false, TickStyle = TickStyle.None,
                            Minimum = field.Minimum, Maximum = field.Maximum, Value = initial[row], SmallChange = 1,
                            LargeChange = Math.Max(1, (field.Maximum - field.Minimum) / 20),
                            Location = new Point(182, y), Size = new Size(226, 26), AccessibleName = caption };
                        decimal step = 1m / field.Scale;
                        var number = new ThemeNumericUpDown { TabIndex = displayRow * 3 + 1, DecimalPlaces = field.Scale == 10 ? 1 : 2, Increment = step,
                            Minimum = field.Minimum * step, Maximum = field.Maximum * step, Value = initial[row] * step,
                            Location = new Point(414, y), Size = new Size(66, 26), TextAlign = HorizontalAlignment.Right, AccessibleName = caption };
                        var reset = new ThemeButton { TabIndex = displayRow * 3 + 2, Text = "↺", Location = new Point(486, y), Size = new Size(26, 26),
                            AccessibleName = UiText("重置 ", "Reset ") + caption };
                        string tip = field.Option == "peak"
                            ? UiText("0 = 自动读取信号峰值。", "0 = automatic signal peak.")
                            : field.Option == "desat" ? UiText("0 = 关闭高光去饱和。", "0 = disable highlight desaturation.") : caption;
                        if (field.Option == "contrast_recovery") tip = UiText("补回局部纹理，整体亮度变化通常很小。", "Restores local detail with little change to overall brightness.");
                        if (field.Option == "saturation") tip = UiText("0 = 灰度，1 = 默认饱和度。", "0 = grayscale, 1 = default saturation.");
                        if (field.Option == "brightness") tip = UiText("负值压暗，正值提亮，0 = 默认。", "Negative darkens, positive brightens, 0 = default.");
                        interpTips.SetToolTip(slider, tip);
                        interpTips.SetToolTip(number, tip);
                        interpTips.SetToolTip(reset, reset.AccessibleName + " (" + field.Format(field.Default) + ")");
                        slider.ValueChanged += delegate { number.Value = slider.Value * step; };
                        number.ValueChanged += delegate {
                            slider.Value = (int)Math.Round(number.Value / step, MidpointRounding.AwayFromZero);
                        };
                        reset.Click += delegate { slider.Value = field.Default; number.Value = field.Default * step; };
                        if (field.Option == SharedHdrPreprocessCore.SplineSlopeOption)
                        {
                            splineSlope = slider;
                            splineSlopeValue = number;
                            splineSlopeLabel = label;
                        }
                        sliders[row] = slider;
                        rows.Controls.AddRange(new Control[] { label, slider, number, reset });
                    }
                }
                hdr.Controls.Add(toneEditor);
                var hdrInfo = new ThemeLabel {
                    Name = "HDR_INFO", ForeColor = ColorMuted, UseMnemonic = false,
                    TextAlign = ContentAlignment.TopLeft,
                    Text = UiText(
                        "自动优先保留 PQ / HLG。编码、颗粒或插帧组合需要 SDR 时会转换。显式保留遇到不兼容组合可能报错，实际路线见主界面 HDR 状态。\n" +
                        "三种反交错可保留 HDR。OpenSVPFlow 支持符合条件的逐行 10/12-bit PQ / HLG，输出 10-bit；FRUC Vulkan 和 NVEncC AI 须通过高位深能力检测。\n" +
                        "转 SDR 时才使用此处滑条。Hable 优先走 Vulkan。Spline 和 BT.2390 需要 Vulkan。兼容的调色和 LUT 可保留 HDR；LUT 工坊和四档对照仍以 SDR 显示。",
                        "Auto keeps PQ / HLG where possible and converts when the encode, grain or interpolation route requires SDR. Explicit Preserve can reject incompatible combinations. See the main HDR status.\n" +
                        "All three deinterlacers can retain HDR. OpenSVPFlow supports eligible progressive 10/12-bit PQ / HLG with 10-bit output. FRUC Vulkan and NVEncC AI require high-bit-depth support.\n" +
                        "The sliders apply to HDR-to-SDR. Hable prefers Vulkan. Spline and BT.2390 require Vulkan. Compatible grading and LUTs can retain HDR. LUT still previews display SDR.")
                };
                hdr.Controls.Add(hdrInfo);
                EventHandler placeHdrInfo = delegate {
                    if (quickScope != null) return;
                    // Reserve one non-overlapping region below the entire slider panel.
                    // Give the label all available height, rather than relying on a
                    // tight GDI measurement that can differ from its themed paint.
                    int gap = Math.Max(8, tone.Height / 2);
                    int left = toneEditor.Left;
                    int top = toneEditor.Bottom + gap;
                    int width = Math.Max(1, hdr.ClientSize.Width - 2 * left);
                    int height = Math.Max(0, hdr.ClientSize.Height - top - gap);
                    hdrInfo.SetBounds(left, top, width, height);
                    hdrInfo.Invalidate();
                };
                hdr.ClientSizeChanged += placeHdrInfo;
                hdr.VisibleChanged += placeHdrInfo;
                hdrInfo.FontChanged += placeHdrInfo;
                EventHandler updateHdr = delegate {
                    bool enabled = hdrPolicy.SelectedIndex != 1;
                    tone.Enabled = toneLabel.Enabled = enabled;
                    toneEditor.Visible = enabled;
                    for (int i = 0; i < toneRows.Length; i++) toneRows[i].Visible = enabled && i == tone.SelectedIndex;
                    if (enabled && tone.SelectedIndex >= 0 && toneValues[tone.SelectedIndex] == "spline" && splineSlope != null)
                    {
                        bool supported = SharedHdrPreprocessCore.SupportsSplineSlope(Path.Combine(config.Get("FFMPEG_DIR"), "ffmpeg.exe"));
                        splineSlope.Enabled = splineSlopeValue.Enabled = supported;
                        splineSlopeLabel.Text = supported ? UiText("曲线斜率", "Spline slope tuning") : slopeUnavailable;
                        if (!supported) interpTips.SetToolTip(splineSlopeLabel, slopeUnavailable);
                    }
                    placeHdrInfo(null, EventArgs.Empty);
                    if (quickScope == null) hdr.Invalidate(true);
                };
                hdrPolicy.SelectedIndexChanged += updateHdr;
                tone.SelectedIndexChanged += updateHdr;
                updateHdr(null, EventArgs.Empty);

                Button ok = new ThemeButton(); ok.Name="ADVANCED_OK";ok.Text = lang.T("advanced.ok"); ok.Location = new Point(554, 514); ok.Size = new Size(88, 30); dlg.Controls.Add(ok);
                Button cancel = new ThemeButton(); cancel.Text = lang.T("advanced.cancel"); cancel.Location = new Point(650, 514); cancel.Size = new Size(88, 30); cancel.DialogResult = DialogResult.Cancel; dlg.Controls.Add(cancel);
                dlg.CancelButton = cancel;

                Button pageDefaults = new ThemeButton { Name="PAGE_DEFAULTS",Text = lang.T("config.defaults"), Location = new Point(434, 514), Size = new Size(112, 30) }; dlg.Controls.Add(pageDefaults);
                EventHandler updateAdvancedActions = delegate {
                    updateSvp.Visible = rebuildSvp.Visible = quickScope == null && tabs.SelectedTab == interp;
                };
                tabs.SelectedIndexChanged += updateAdvancedActions; updateAdvancedActions(null, EventArgs.Empty);
                string mvuPending=config.Get(MvuBackendCore.ConfigKey);
                Action resetSvp=delegate { svpPreset.SelectedIndex=0;svpSpeed.SelectedIndex=0;svpTuning.SelectedIndex=0;svpBlock.SelectedIndex=0;svpHdrBackend.SelectedIndex=0;algo.SelectedItem="13";analyse.SelectedIndex=0;mask.Value=100;svpFast.Checked=false;svpLean.Checked=false;dedup.Value=0;still.Checked=false;stillLimit.Value=4.5m;stillEdge.Value=5;stillTolerance.Value=30;peel.Checked=false;peelLimit.Value=6; };
                Action resetFruc=delegate {frucPerf.SelectedIndex=1;frucGrid.SelectedIndex=0;};
                Action resetAi=delegate {aiMode.SelectedIndex=1;};
                Action resetEcho=delegate {echoScene.Value=10;echoScale.SelectedIndex=0;echoMotion.SelectedIndex=0;echoGrain.Checked=false;};
                Action resetHdr=delegate {
                    hdrPolicy.SelectedIndex = 0; tone.SelectedIndex = 0;
                    for (int i = 0; i < toneValues.Length; i++) {
                        var fields = HdrToneSettings.For(toneValues[i]);
                        for (int j = 0; j < fields.Length; j++) toneSliders[i][j].Value = fields[j].Default;
                    }
                };
                pageDefaults.Click += delegate {
                    if(quickScope!=null) {
                        if(quickScope=="SVP")resetSvp();else if(quickScope=="FRUC")resetFruc();else if(quickScope=="NVENC_AI")resetAi();else if(quickScope=="ECHOFG"||quickScope=="OCCFGV3")resetEcho();else if(quickScope=="HDR")resetHdr();
                        return;
                    }
                    if(tabs.SelectedTab==enc)encoderEditors["AV1_HW"].RestoreDefaults(config);
                    else if(tabs.SelectedTab==svtPage)encoderEditors["AV1_CPU"].RestoreDefaults(config);
                    else if(tabs.SelectedTab==hevcPage||tabs.SelectedTab==h264Page) {
                        string family=tabs.SelectedTab==hevcPage?"HEVC":"H264";
                        encoderEditors[family+"_HW"].RestoreDefaults(config);encoderEditors[family+"_CPU"].RestoreDefaults(config);
                    }
                    else if(tabs.SelectedTab==audioPage){audioMode.SelectedIndex=0;audioRate.SelectedIndex=4;}
                    else if (tabs.SelectedTab == interp) { resetAi();resetSvp();resetFruc();resetEcho();mvuPending=MvuBackendCore.Default; }
                    else if (tabs.SelectedTab == hdr) { resetHdr(); }
                    else if (tabs.SelectedTab == otherPage) {
                        otherFaststart.Checked = config.GetDefault("MP4_FASTSTART") == "true";
                        otherAutoPreview.Checked = config.GetDefault("OUTPUT_PREVIEW_AUTO_OPEN") == "true";
                    }
                };

                interpTips.InitialDelay = 500; interpTips.ReshowDelay = 100; interpTips.AutoPopDelay = 15000; interpTips.ShowAlways = true;
                Action<Control, Control, string> setInterpTip = delegate(Control field, Control label, string text) {
                    field.AccessibleDescription=text;interpTips.SetToolTip(field, text); interpTips.SetToolTip(label, text);
                };
                setInterpTip(algo, algoLabel, UiText("SmoothFps 插帧算法，默认 13。算法与 Speed/Tuning 独立生效。", "SmoothFps interpolation algorithm; default 13. Independent of Speed/Tuning."));
                setInterpTip(analyse, analyseLabel, UiText("EncodeGUI 为推荐分析配置。BASE 仅支持 Speed=FGS、Tuning=FGS、Block Size=auto；选择新预设时使用 EncodeGUI。", "EncodeGUI is the recommended analysis profile. BASE requires Speed=FGS, Tuning=FGS and Block Size=auto; new presets use EncodeGUI."));
                setInterpTip(mask, maskLabel, UiText("伪影遮罩面积，范围 0–100，默认 100。控制 SmoothFps 的 mask.area。", "Artifact mask area: 0–100, default 100. Sets SmoothFps mask.area."));
                setInterpTip(svpSpeed, speedLabel, UiText("FGS 推荐速度：pel=1；配合 FGS 调校和自动分块时为 16×16、overlap=2、coarse distance=-10、thsad=250。它是独立组合，不等同于中等档。中等、快速、更快、最快调整精度、重叠与细化。", "FGS recommended speed: pel=1; with FGS tuning and auto blocks: 16x16, overlap=2, coarse distance=-10, thsad=250. A distinct combination, not the medium preset. Other speeds adjust precision, overlap and refinement."));
                setInterpTip(svpTuning, tuningLabel, UiText("FGS 推荐调校：coarse distance=-10、bad sad=2000、refine thsad=250，场景 blend=false；与速度/分块选项共同生效。低伪影优先（weak）采用更保守的插帧调校，偏向减少运动补偿伪影；部分场景可能增加融合感或降低流畅度，实际效果取决于素材。动画使用动画搜索配置；电影与流畅当前同义。", "FGS recommended tuning: coarse distance=-10, bad sad=2000, refine thsad=250, scene blend=false; combined with Speed/Block choices. weak changes motion search and enables scene blending in normal scene mode; animation uses animation search; film/smooth are aliases."));
                setInterpTip(svpBlock, blockLabel, UiText("FGS 推荐 auto：FGS 速度/调校为 16×16；中等为 8×8，快速/更快为 16×16，最快或动画为 32×32。手动 8/16/32 固定块尺寸。", "FGS recommended auto: FGS speed/tuning 16x16; medium 8x8; fast/faster 16x16; fastest or animation 32x32. Manual 8/16/32 fixes the block size."));
                setInterpTip(frucPerf, frucPerfLabel, UiText("性能档位控制光流估计：慢速优先质量，中等平衡，快速优先速度。FGS 默认中等；上游默认可能不同。效果与耗时须用同一视频比较。", "perf trades motion-estimation quality for speed: slow / medium / fast. FGS defaults to medium; upstream defaults can differ. Compare using the same video."));
                setInterpTip(frucGrid, frucGridLabel, UiText("FGS 自动选择最大可用网格（速度优先），不是 FFmpeg 原生 auto 的最细网格。支持项：", "FGS Auto selects the largest supported grid (speed priority), unlike FFmpeg's finest-grid auto. Supported: ")+(supportedFrucGrids.Length==0?UiText("待硬件检测；执行前验证", "pending detection; checked before execution"):supportedFrucGrids));

                // Two engine columns, with one shared row size and no inline help paragraphs.
                interp.Name="INTERPOLATION_PAGE";
                Action<int,int,int,int> interpLine=delegate(int x,int y,int width,int height) {
                    var line=new Panel {Name="INTERPOLATION_SEPARATOR",Location=new Point(x,y),Size=new Size(width,height)};
                    line.Paint+=delegate(object sender,PaintEventArgs e){using(var brush=new SolidBrush(line.BackColor.GetBrightness()<0.5f?UiTheme.Border:SystemColors.ControlDark))e.Graphics.FillRectangle(brush,line.ClientRectangle);};
                    interp.Controls.Add(line);
                };
                Action<string,int,int> interpSection=delegate(string title,int x,int y) {
                    interp.Controls.Add(new ThemeLabel {Text=title,Location=new Point(x,y),Size=new Size(326,22),Font=UiFont(9f,FontStyle.Bold)});
                    interpLine(x,y+23,326,1);
                };
                interpSection("OpenSVPFlow",18,6);
                interpSection("FRUC Vulkan",386,6);
                interpSection("NVEncC AI",386,90);
                interpSection("OpenSVPFlow HDR10",386,146);
                interpSection("EchoFG / OccFGv3",386,252);
                interpLine(365,8,1,390);
                var mvuButton=new ThemeButton {Name="MVU_ADVANCED",Text="MVUtensils · "+UiText("高级参数","Advanced"),Location=new Point(386,394),Size=new Size(326,28)};
                mvuButton.Click+=delegate{string selected;if(EditMvuSettings(dlg,mvuPending,out selected))mvuPending=selected;};interp.Controls.Add(mvuButton);
                Action<Control,Control,int,int> interpRow=delegate(Control label,Control field,int x,int y) {
                    label.Location=new Point(x,y);label.Size=new Size(158,22);
                    field.Location=new Point(x+166,y);field.Size=new Size(150,24);
                    label.TabStop=false;((Label)label).TextAlign=ContentAlignment.MiddleLeft;
                };
                interpRow(svpPresetLabel,svpPreset,18,38);
                interpRow(algoLabel,algo,18,38);
                interpRow(analyseLabel,analyse,18,62);
                interpRow(maskLabel,mask,18,86);
                interpRow(speedLabel,svpSpeed,18,110);
                interpRow(tuningLabel,svpTuning,18,134);
                interpRow(blockLabel,svpBlock,18,158);
                svpFast.Location=new Point(18,182);svpFast.Size=new Size(326,24);
                svpLean.Location=new Point(18,206);svpLean.Size=new Size(326,24);
                interpRow(dedupLabel,dedup,18,230);
                still.Location=new Point(18,254);still.Size=new Size(326,24);
                interpRow(stillLimitLabel,stillLimit,18,278);
                interpRow(stillEdgeLabel,stillEdge,18,302);
                interpRow(stillToleranceLabel,stillTolerance,18,326);
                peel.Location=new Point(386,198);peel.Size=new Size(326,24);
                interpRow(peelLimitLabel,peelLimit,386,222);
                interpRow(frucPerfLabel,frucPerf,386,38);
                interpRow(frucGridLabel,frucGrid,386,62);
                interpRow(aiModeLabel,aiMode,386,118);
                interpRow(svpHdrBackendLabel,svpHdrBackend,386,174);
                interpRow(echoSceneLabel,echoScene,386,280);
                interpRow(echoScaleLabel,echoScale,386,306);
                interpRow(echoMotionLabel,echoMotion,386,332);
                echoGrain.Location=new Point(386,358);echoGrain.Size=new Size(326,24);
                setInterpTip(echoMotion,echoMotionLabel,UiText("单向为原版默认。双向独立估计反向运动，可能改善遮挡与细线条，增加 GPU 开销。","Single is the original default. Bidirectional estimates reverse motion independently; may improve occlusions and thin detail at additional GPU cost."));
                setInterpTip(echoGrain,echoGrain,UiText("仅对运动分析亮度使用 Fixed5 低通；不模糊原始合成画面，也不移除原片颗粒。默认关闭。","Fixed5 low-pass only on motion-analysis luma; no filtering of synthesis inputs or source grain removal. Off by default."));
                setInterpTip(echoScene,echoSceneLabel,UiText("切镜保护阈值 0–100，默认 10。越小越敏感；0 关闭保护。触发时使用最近原始帧，避免跨镜头合成。","Scene-cut guard, 0–100; default 10. Lower is more sensitive; 0 disables the guard. On a cut, use the nearest original frame."));
                setInterpTip(echoScale,echoScaleLabel,UiText("仅 EchoFG：帧合成分析网格缩放 2（默认，更细）或 4（更快、更粗）。不改变光流分析分辨率及输出尺寸。","EchoFG only: synthesis analysis grid 2 (default, finer) or 4 (coarser, faster). Does not change optical-flow resolution or output dimensions."));
                foreach(Control field in new Control[]{algoLabel,algo,analyseLabel,analyse,maskLabel,mask,speedLabel,svpSpeed,tuningLabel,svpTuning,blockLabel,svpBlock,svpFast,svpLean,dedupLabel,dedup,still,stillLimitLabel,stillLimit,stillEdgeLabel,stillEdge,stillToleranceLabel,stillTolerance})
                    field.Top+=24;
                Control[] interpOrder={svpPreset,algo,analyse,mask,svpSpeed,svpTuning,svpBlock,svpFast,svpLean,dedup,still,stillLimit,stillEdge,stillTolerance,peel,peelLimit,frucPerf,frucGrid,aiMode,svpHdrBackend,echoScene,echoScale,echoMotion,echoGrain};
                for(int i=0;i<interpOrder.Length;i++){interpOrder[i].TabIndex=i;if(interpOrder[i].Name.Length==0)interpOrder[i].Name="INTERP_"+i.ToString(CultureInfo.InvariantCulture);}
                string extraHelp=UiText("默认关闭。仅 OpenSVPFlow 生效；Still / Peel 需要 GPU 和支持这些选项的插件。隔行旁路及其它插帧引擎不使用这些选项。","Off by default. OpenSVPFlow only; Still / Peel require GPU and compatible plugins. Not used by interlaced bypass or other engines.");
                setInterpTip(dedup,dedupLabel,interpTips.GetToolTip(dedup)+"\n"+UiText("0 = 关闭，建议从 0.5 开始。","0 = off; start at 0.5.")+"\n"+extraHelp);
                interpTips.SetToolTip(still,interpTips.GetToolTip(still)+"\n"+extraHelp);
                interpTips.SetToolTip(peel,interpTips.GetToolTip(peel)+"\n"+extraHelp);
                setInterpTip(stillLimit,stillLimitLabel,UiText("Still limit：静止保护阈值，默认 4.50。","Still limit: still-protection threshold; default 4.50.")+"\n"+extraHelp);
                setInterpTip(stillEdge,stillEdgeLabel,UiText("Still edge：静止保护边缘参数，默认 5.00。","Still edge: edge parameter; default 5.00.")+"\n"+extraHelp);
                setInterpTip(stillTolerance,stillToleranceLabel,UiText("Still tolerance：静止保护容差，默认 30.00。","Still tolerance: still-protection tolerance; default 30.00.")+"\n"+extraHelp);
                setInterpTip(peelLimit,peelLimitLabel,UiText("Peel limit：HUD 剥离阈值，默认 6.00。","Peel limit: HUD peeling threshold; default 6.00.")+"\n"+extraHelp);
                setInterpTip(aiMode,aiModeLabel,UiText("仅 NVEncC AI 插帧生效，默认 medium。low / medium / high 为上游质量档位；不影响其它插帧引擎。","NVEncC AI interpolation only; default medium. low / medium / high are upstream quality modes; other engines are unaffected."));
                setInterpTip(svpHdrBackend,svpHdrBackendLabel,UiText("HDR10 自动/保留及实验性 HLG + OpenSVPFlow 使用。默认 GPU16：8-bit 运动分析、16-bit GPU 渲染、10-bit 输出；12-bit 源在 GPU16 渲染前不降为 P10，CPU10 则先转 P10。CPU10 自动禁用实验性高速分析和精简 Super。HLG 输出需实测核验。", "OpenSVPFlow HDR10 Auto/Preserve and experimental HLG. GPU16 defaults to P8 motion analysis, P16 GPU render and P10 output; P12 sources go directly to P16 for GPU16, or to P10 before CPU10. CPU10 disables experimental fast analysis and Lean Super. Verify HLG output experimentally."));
                interpTips.SetToolTip(svpFast,interpTips.GetToolTip(svpFast)+"\n"+UiText("精简 Super 可减少 CPU / 内存开销。","Lean Super can reduce CPU / RAM work."));
                interpTips.SetToolTip(svpLean,interpTips.GetToolTip(svpLean)+"\n"+UiText("高速分析可能增加显存并改变运动矢量。","Fast analysis may increase VRAM use and change motion vectors."));

                ok.Click += delegate
                {
                    Dictionary<string, string> updates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    try { if(quickScope==null)foreach(var editor in encoderEditors.Values)foreach(var pair in editor.ReadValues())updates.Add(pair.Key,pair.Value); }
                    catch(Exception ex){FgsMessageBox.Show(dlg,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);return;}
                    updates["AUDIO_MODE"]=audioModes[audioMode.SelectedIndex];updates["AUDIO_BITRATE"]=audioRates[audioRate.SelectedIndex];

                    updates["QUEUE_SKIP_FAILED"]=skipQueueFailed.Checked?"true":"false";
                    if (quickScope == null) {
                        updates["MP4_FASTSTART"] = otherFaststart.Checked ? "true" : "false";
                        updates["OUTPUT_PREVIEW_AUTO_OPEN"] = otherAutoPreview.Checked ? "true" : "false";
                    }
                    updates["SVP_PRESET"] = svpPreset.SelectedIndex==1?"BALANCED":"SMOOTH";
                    updates["SVP_ALGO"] = Convert.ToString(algo.SelectedItem, CultureInfo.InvariantCulture);
                    updates["SVP_ANALYSE"] = analyse.SelectedIndex == 1 ? "BASE" : "ENCODEGUI";
                    updates["SVP_MASK_AREA"] = ((int)mask.Value).ToString(CultureInfo.InvariantCulture);
                    updates["SVP_SPEED"] = Convert.ToString(svpSpeed.SelectedItem, CultureInfo.InvariantCulture);
                    updates["SVP_TUNING"] = Convert.ToString(svpTuning.SelectedItem, CultureInfo.InvariantCulture);
                    updates["SVP_BLOCK_SIZE"] = Convert.ToString(svpBlock.SelectedItem, CultureInfo.InvariantCulture);
                    updates["SVP_HDR_BACKEND"] = svpHdrBackend.SelectedIndex==1?"CPU10":"GPU16";
                    updates["SVP_EXACT"] = svpHdrBackend.SelectedIndex==1 || !svpFast.Checked ? "true" : "false";
                    updates["SVP_LEAN"] = svpHdrBackend.SelectedIndex!=1 && svpLean.Checked ? "true" : "false";
                    updates["SVP_DEDUP"] = dedup.Value.ToString(CultureInfo.InvariantCulture);
                    updates["SVP_STILL"] = still.Checked ? "true" : "false";
                    updates["SVP_STILL_LIMIT"] = stillLimit.Value.ToString(CultureInfo.InvariantCulture);
                    updates["SVP_STILL_EDGE"] = stillEdge.Value.ToString(CultureInfo.InvariantCulture);
                    updates["SVP_STILL_TOLERANCE"] = stillTolerance.Value.ToString(CultureInfo.InvariantCulture);
                    updates["SVP_PEEL"] = peel.Checked ? "true" : "false";
                    updates["SVP_PEEL_LIMIT"] = peelLimit.Value.ToString(CultureInfo.InvariantCulture);

                    updates["NVENC_AI_MODE"]=Convert.ToString(aiMode.SelectedItem,CultureInfo.InvariantCulture);
                    if(quickScope==null)updates[MvuBackendCore.ConfigKey]=mvuPending;
                    updates["RIFE_MODEL"]=RifeModelCore.Models[Math.Max(0,rifePicker.SelectedIndex)][0];
                    updates["ECHO_SCENE_THRESHOLD"]=echoScene.Value.ToString(CultureInfo.InvariantCulture);
                    updates["ECHO_SYNTH_SCALE"]=Convert.ToString(echoScale.SelectedItem,CultureInfo.InvariantCulture);
                    updates["ECHO_GRAIN_AWARE"]=echoGrain.Checked?"true":"false";
                    updates["ECHO_BIDIRECTIONAL"]=echoMotion.SelectedIndex==1?"true":"false";
                    updates["FRUC_PERF"] = Convert.ToString(frucPerf.SelectedItem, CultureInfo.InvariantCulture);
                    string selectedGrid=Convert.ToString(frucGrid.SelectedItem,CultureInfo.InvariantCulture);
                    if((quickScope==null||quickScope=="FRUC") && supportedFrucGrids.Length>0 && selectedGrid!="auto" && Array.IndexOf(supportedFrucGrids.Split(','),selectedGrid)<0) {
                        FgsMessageBox.Show(dlg,UiText("所选 FRUC 网格不受支持，请选择自动或支持项：", "Unsupported FRUC grid. Choose Auto or a supported size: ")+supportedFrucGrids);return;
                    }
                    updates["FRUC_GRID"] = Convert.ToString(frucGrid.SelectedItem, CultureInfo.InvariantCulture);
                    updates["HDR_POLICY"] = HdrPolicyValue(hdrPolicy);
                    updates["TONE_MAP_ALGO"] = toneValues[Math.Max(0, tone.SelectedIndex)];
                    if (quickScope == null || quickScope == "HDR") {
                        // Commit pending numeric edits before freezing the values in settings.
                        dlg.ValidateChildren();
                        for (int i = 0; i < toneValues.Length; i++) {
                            var sliders = toneSliders[i];
                            var values = Array.ConvertAll(sliders, slider => slider.Value);
                            updates[HdrToneSettings.Key(toneValues[i])] = HdrToneSettings.Serialize(toneValues[i], values);
                        }
                    }
                    if(quickScope!=null)updates=ProcessingQuickSettingsPolicy.Select(quickScope,updates);
                    try
                    {
                        if(updates.Count>0)config.Save(updates);
                        dlg.DialogResult = DialogResult.OK;
                        dlg.Close();
                    }
                    catch (Exception ex) { FgsMessageBox.Show(dlg, ex.Message, "Film Grain Studio", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                };


                Panel quickSurface=null;
                if(quickScope!=null) {
                    int width=quickScope=="HDR"?558:356;
                    int bodyHeight=quickScope=="SVP"?454:quickScope=="ECHOFG"?152:quickScope=="OCCFGV3"?122:quickScope=="FRUC"?92:quickScope=="HDR"?98+toneEditor.Height:quickScope=="NVENC_AI"?64:quickScope=="RIFE"?272:82;
                    quickSurface=new Panel {Name="PROCESSING_QUICK_SURFACE",Location=Point.Empty,Size=new Size(width,bodyHeight)};
                    quickSurface.SuspendLayout();
                    dlg.Name="PROCESSING_QUICK_DIALOG";
                    string title=quickScope=="HDR"?"HDR":quickScope=="SVP"?"OpenSVPFlow":quickScope=="FRUC"?"FRUC Vulkan":quickScope=="NVENC_AI"?"NVEncC AI":quickScope=="ECHOFG"?"EchoFG":quickScope=="OCCFGV3"?"OccFGv3":quickScope=="RIFE"?"RIFE AI":"NVEncC FRUC";
                    dlg.Text=title+UiText(" 高级设置"," advanced settings");
                    Control[] fields;
                    if(quickScope=="SVP")fields=new Control[]{svpPresetLabel,svpPreset,algoLabel,algo,analyseLabel,analyse,maskLabel,mask,speedLabel,svpSpeed,tuningLabel,svpTuning,blockLabel,svpBlock,svpFast,svpLean,dedupLabel,dedup,still,stillLimitLabel,stillLimit,stillEdgeLabel,stillEdge,stillToleranceLabel,stillTolerance,peel,peelLimitLabel,peelLimit,svpHdrBackendLabel,svpHdrBackend};
                    else if(quickScope=="FRUC")fields=new Control[]{frucPerfLabel,frucPerf,frucGridLabel,frucGrid};
                    else if(quickScope=="NVENC_AI")fields=new Control[]{aiModeLabel,aiMode};
                    else if(quickScope=="OCCFGV3")fields=new Control[]{echoSceneLabel,echoScene,echoMotionLabel,echoMotion,echoGrain};
                    else if(quickScope=="ECHOFG")fields=new Control[]{echoSceneLabel,echoScene,echoScaleLabel,echoScale,echoMotionLabel,echoMotion,echoGrain};
                    else if(quickScope=="HDR")fields=new Control[]{hdrLabel,hdrPolicy,toneLabel,tone,toneEditor};
                    else fields=new Control[0];
                    foreach(Control field in fields) {
                        if(quickScope=="SVP")field.Location=new Point(field.Left+2,field.Top-22);
                        quickSurface.Controls.Add(field);
                    }
                    if(quickScope=="SVP") {
                        peel.Location=new Point(20,352);
                        interpRow(peelLimitLabel,peelLimit,20,376);
                        interpRow(svpHdrBackendLabel,svpHdrBackend,20,414);
                    }
                    if(quickScope=="FRUC") {interpRow(frucPerfLabel,frucPerf,20,16);interpRow(frucGridLabel,frucGrid,20,46);}
                    if(quickScope=="NVENC_AI")interpRow(aiModeLabel,aiMode,20,16);
                    if(quickScope=="OCCFGV3"){interpRow(echoSceneLabel,echoScene,20,16);interpRow(echoMotionLabel,echoMotion,20,46);echoGrain.Location=new Point(20,76);echoGrain.Size=new Size(316,24);}
                    if(quickScope=="ECHOFG"){interpRow(echoSceneLabel,echoScene,20,16);interpRow(echoScaleLabel,echoScale,20,46);interpRow(echoMotionLabel,echoMotion,20,76);echoGrain.Location=new Point(20,106);echoGrain.Size=new Size(316,24);}
                    if(quickScope=="HDR") {
                        interpRow(hdrLabel,hdrPolicy,20,16);interpRow(toneLabel,tone,20,52);
                        hdrPolicy.Width=tone.Width=224;
                        toneEditor.Location = new Point(20, 90);
                        setInterpTip(hdrPolicy,hdrLabel,hdrInfo.Text);
                        setInterpTip(tone,toneLabel,hdrInfo.Text);
                    }
                    if(quickScope=="RIFE") AddRifeRuntimeInstaller(dlg,quickSurface,ok,cancel,rifePicker);
                    if(quickScope=="NVENC_FRUC") {
                        quickSurface.Controls.Add(new ThemeLabel {Text=UiText("此插帧方式没有独立高级参数。\n目标帧率在主界面设置。","This engine has no separate advanced parameters.\nSet the target frame rate in the main window."),Location=new Point(20,16),Size=new Size(316,50)});
                    }
                    foreach(Control field in fields)if(field.TabStop)field.TabIndex=Array.IndexOf(fields,field);
                    tabs.Visible=false;
                    dlg.Controls.Add(quickSurface);
                    dlg.ClientSize=new Size(width,bodyHeight+56);
                    ok.Name="PROCESSING_QUICK_OK";cancel.Name="PROCESSING_QUICK_CANCEL";pageDefaults.Name="PROCESSING_QUICK_DEFAULTS";
                    ok.Location=new Point(width-202,bodyHeight+10);cancel.Location=new Point(width-106,bodyHeight+10);pageDefaults.Location=new Point(20,bodyHeight+10);
                    pageDefaults.Enabled=quickScope!="NVENC_FRUC"&&quickScope!="RIFE";
                    updateSvp.Visible=false;
                    if(quickScope=="SVP") {
                        quickSurface.Controls.Add(updateSvp);
                        quickSurface.Controls.Add(rebuildSvp);
                        updateSvp.Location = new Point(20, bodyHeight);
                        rebuildSvp.Location = new Point(186, bodyHeight);
                        updateSvp.Visible = rebuildSvp.Visible = true;
                        quickSurface.Height+=40;bodyHeight+=40;dlg.ClientSize=new Size(width,bodyHeight+56);
                        ok.Top=cancel.Top=pageDefaults.Top=bodyHeight+10;
                    }
                    dlg.AcceptButton=ok;
                    quickSurface.ResumeLayout(false);
                }
                AttachThemeWindow(dlg);
                if(quickScope==null)tabs.SelectedIndex = Math.Max(0, Math.Min(tabs.TabCount - 1, initialTab));
                foreach(TabPage page in tabs.TabPages)page.ResumeLayout(false);
                tabs.ResumeLayout(true);
                dlg.ResumeLayout(true);
                // Initialize only the requested page's native editors while hidden.
                // Their HandleCreated theme hooks finish before the modal first show.
                Action<Control> preparePage=null;
                preparePage=delegate(Control control) {
                    IntPtr preparedHandle=control.Handle;
                    foreach(Control child in control.Controls)preparePage(child);
                };
                preparePage(quickSurface==null?(Control)tabs.SelectedTab:quickSurface);
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    config.Load();
                    if(quickScope==null) {RefreshChangedHardware(hardwareBefore);BeginNvencInspection();}
                    UpdateSpeedChoices();LoadBitrateStateForCodec();UpdateBitrateDisplays();
                    UpdateMediaDrivenUi(GetSelectedMediaInfo());
                    AddTimelineRow(UiText("高级设置已保存","Advanced settings saved"),ColorMuted);
                }
            }
        }

    }
}

namespace FilmGrainStudioPreview
{
    internal sealed partial class MainForm
    {
        // Both surfaces use these same controls, keys, defaults and validation.
        // ReadValues never writes config: callers commit only after all validation succeeds.
        internal sealed class EncoderOptionsEditor
        {
            internal readonly Panel Surface=new Panel {Width=724,Margin=Padding.Empty};
            internal readonly Dictionary<string,string> StoredValues=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            internal readonly Dictionary<string,Control> Fields=new Dictionary<string,Control>(StringComparer.OrdinalIgnoreCase);
            internal readonly Dictionary<string,Label> FieldLabels=new Dictionary<string,Label>(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<string,string[]> tokens=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
            internal Action<IDictionary<string,string>> ValidateHardware;
            internal void AddChoice(string key,string text,string[] values,string[] labels,int y,FgsConfig config,ToolTip tips,string help)
            {
                var label=new ThemeLabel{Text=text,Location=new Point(28,y+4),Size=new Size(155,24)};
                var combo=new ThemeComboBox{Name=key,DropDownStyle=ComboBoxStyle.DropDownList,Location=new Point(190,y),Size=new Size(260,26)};
                // Match the actual editor width, including later page layout and DPI changes.
                combo.SizeChanged+=MatchPopupWidth;
                MatchPopupWidth(combo,EventArgs.Empty);
                foreach(string item in labels)combo.Items.Add(item);tokens[key]=values;Fields.Add(key,combo);FieldLabels.Add(key,label);Surface.Controls.Add(label);Surface.Controls.Add(combo);SetValue(key,config.Get(key));
                label.AccessibleDescription=combo.AccessibleDescription=help;tips.SetToolTip(label,help);tips.SetToolTip(combo,help);
            }
            private static void MatchPopupWidth(object sender,EventArgs e)
            {
                var combo=(ComboBox)sender;
                if(combo.Width>0)combo.DropDownWidth=combo.Width;
            }
            private static void MatchWiderPopupWidth(object sender,EventArgs e)
            {
                var combo=(ComboBox)sender;
                if(combo.Width>0)combo.DropDownWidth=(combo.Width*3+1)/2;
            }
            internal void WidenPopup(string key)
            {
                var combo=(ComboBox)Fields[key];
                combo.SizeChanged-=MatchPopupWidth;
                combo.SizeChanged+=MatchWiderPopupWidth;
                MatchWiderPopupWidth(combo,EventArgs.Empty);
            }
            internal void AddText(string key,string text,int y,FgsConfig config,ToolTip tips,string help)
            {
                var label=new ThemeLabel{Text=text,Location=new Point(28,y+4),Size=new Size(155,24)};
                var field=new ThemeTextBox{Name=key,AutoSize=false,Location=new Point(190,y),Size=new Size(260,26),Text=config.Get(key)};
                Fields.Add(key,field);FieldLabels.Add(key,label);Surface.Controls.Add(label);Surface.Controls.Add(field);
                label.AccessibleDescription=field.AccessibleDescription=help;tips.SetToolTip(label,help);tips.SetToolTip(field,help);
            }
            internal string GetValue(string key)
            {
                var combo=Fields[key] as ComboBox;
                return combo!=null?(combo.SelectedIndex<0?"":tokens[key][combo.SelectedIndex]):Fields[key].Text.Trim();
            }
            internal CheckBox AddCheck(string key,string text,int x,int y,int width,FgsConfig config,ToolTip tips,string help)
            {
                var field=new ThemeCheckBox{Name=key,Text=text,Location=new Point(x,y),Size=new Size(width,26),Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right};
                Fields.Add(key,field);Surface.Controls.Add(field);SetValue(key,config.Get(key));field.AccessibleDescription=help;tips.SetToolTip(field,help);return field;
            }
            internal void SetValue(string key,string value)
            {
                if(StoredValues.ContainsKey(key)){StoredValues[key]=value;return;}
                var check=Fields[key] as CheckBox;if(check!=null){check.Checked=value=="true";return;}
                var combo=Fields[key] as ComboBox;
                if(combo!=null){int index=Array.FindIndex(tokens[key],delegate(string item){return string.Equals(item,value,StringComparison.OrdinalIgnoreCase);});
                    // Preserve an unknown stored value visibly; never silently select a different setting.
                    if(index<0){var old=tokens[key];var extra=new string[old.Length+1];Array.Copy(old,extra,old.Length);extra[old.Length]=value;tokens[key]=extra;combo.Items.Add(value+" (?)");index=old.Length;}
                    combo.SelectedIndex=index;return;
                }
                Fields[key].Text=value;
            }
            internal Dictionary<string,string> ReadValues()
            {
                var values=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                foreach(var pair in Fields){string key=pair.Key;var check=pair.Value as CheckBox;var combo=pair.Value as ComboBox;
                    string value=check!=null?(check.Checked?"true":"false"):combo!=null?(combo.DropDownStyle==ComboBoxStyle.DropDown?combo.Text:(combo.SelectedIndex<0?"":tokens[key][combo.SelectedIndex])):pair.Value.Text.Trim();
                    try {
                        if(key.EndsWith("_CQ_MAXRATE",StringComparison.Ordinal)){int limit;if(!int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out limit)||limit<1||limit>2000)throw new InvalidDataException(key+": 请输入 1–2000 Mbps 的整数。");}
                        else PresetCore.ValidateConfig(key,value);
                    }catch{pair.Value.Focus();throw;}
                    values.Add(key,value);
                }
                foreach(var pair in StoredValues)values[pair.Key]=pair.Value;
                if(ValidateHardware!=null)ValidateHardware(values);return values;
            }
            internal void RestoreDefaults(FgsConfig config){foreach(string key in Fields.Keys)SetValue(key,config.GetDefault(key));foreach(string key in new List<string>(StoredValues.Keys))SetValue(key,config.GetDefault(key));}
        }

        private void AddGrainTuneChoice(EncoderOptionsEditor editor,string key,int y,FgsConfig cfg,ToolTip tips)
        {
            editor.AddChoice(key,UiText("Grain 调优","Grain tuning"),new[]{"AUTO","ON","OFF"},new[]{UiText("自动（随添加颗粒）","Auto (follow added grain)"),UiText("开启（含源视频颗粒）","On (including source grain)"),UiText("关闭","Off")},y,cfg,tips,UiText("自动：添加颗粒时启用。开启：不添加颗粒也保留源视频颗粒的编码调优。关闭：明确禁用调优，不关闭添加颗粒。","Auto follows added grain. On also tunes for grain already in the source. Off disables tuning without disabling added grain."));
        }

        private int CurrentEncoderFamilyIndex()
        {return cmbCodec.SelectedIndex==2?(CpuCodec()=="SVT"?0:CpuCodec()=="X265"?1:2):cmbCodec.SelectedIndex==1?1:cmbCodec.SelectedIndex==3?2:0;}

        private EncoderOptionsEditor BuildEncoderOptions(string family,bool software,ToolTip tips)
        {
            if(family!="AV1"&&family!="HEVC"&&family!="H264")throw new ArgumentException("Unknown encoder family: "+family);
            var editor=new EncoderOptionsEditor();string implementation=software?(family=="AV1"?"SVT-AV1-Tritium":family=="HEVC"?"x265":"x264"):"NVENC";
            editor.Surface.Name=family+(software?"_CPU_OPTIONS":"_NVENC_OPTIONS");
            editor.Surface.Controls.Add(new ThemeLabel{Text=family+" · "+implementation,Location=new Point(28,8),Size=new Size(410,24),Font=UiFont(9f,FontStyle.Bold)});
            if(software){
                if(family=="AV1"){
                    editor.AddChoice("CPU_SVT_TUNING",UiText("调校方案","Tuning scheme"),new[]{"FGS","HANDBRAKE","HUNTER"},new[]{UiText("FGS 推荐","FGS recommended"),UiText("HandBrake 调教","HandBrake tuning"),"FGS Grain Hunter"},42,config,tips,UiText("主动切换方案填入整套初始值，之后可独立修改；Grain Hunter 偏重源颗粒保留，速度和码率可能有代价。","Changing the scheme initializes the full set; values remain editable. Grain Hunter prioritizes source grain at potential speed and bitrate cost."));
                    string[] values=new string[14];for(int i=0;i<values.Length;i++)values[i]=i.ToString(CultureInfo.InvariantCulture);
                    editor.AddChoice("CPU_SVT_PRESET","SVT Preset",values,values,76,config,tips,UiText("FGS 参考6；HandBrake 截图参考4。可以自由修改。","FGS starts at 6; HandBrake screenshot starts at 4. Freely editable."));
                    AddGrainTuneChoice(editor,"CPU_SVT_GRAIN_TUNE",110,config,tips);
                    editor.AddChoice("CPU_SVT_TUNE",UiText("编码器微调","Encoder tune"),new[]{"AUTO","0","1","2","4","5","6"},new[]{UiText("自动（随 Grain 调优）","Auto (follow Grain tuning)"),"Visual Quality (VQ)","Peak Signal-to-Noise Ratio (PSNR)","Structural Similarity Index (SSIM)","Multi-Scale Structural Similarity Index","Video Multi-Method Assessment Fusion","Grain"},144,config,tips,UiText("明确选择时覆盖 Grain 调优；SSIM/MS-SSIM/VMAF 仅支持 CQ。","Explicit selection overrides Grain tuning; SSIM/MS-SSIM/VMAF require CQ."));
                    string nativeDefault=UiText("编码器默认","Encoder default");
                    Action<string,string,int,int,string> choice=delegate(string key,string label,int y,int max,string help){
                        var v=new List<string>{"DEFAULT"};var l=new List<string>{nativeDefault};
                        for(int n=0;n<=max;n++){v.Add(n.ToString(CultureInfo.InvariantCulture));l.Add(n.ToString(CultureInfo.InvariantCulture));}
                        editor.AddChoice("CPU_SVT_"+key,label,v.ToArray(),l.ToArray(),y,config,tips,help);
                    };
                    choice("DAALA","Daala",178,4,UiText("感知失真度量：0关闭，1 CDEF，2 增加变换搜索/MDS3，3 增加 DCT TX，4 增加 MDS0/IFS RD。","Perceptual distortion metric: 0 off; 1 CDEF; 2 adds TX search/MDS3; 3 adds DCT TX; 4 adds MDS0/IFS RD."));
                    choice("DAALA_RD","Daala RD",212,1,UiText("独立的模型 RD 感知度量。","Independent perceptual metric for model RD."));
                    choice("DAALA_FILTERING","Daala Filtering",246,3,UiText("0关闭；1 环路恢复；2 增加时域滤镜；3 增加去块。","0 off; 1 loop restoration; 2 adds temporal filtering; 3 adds deblocking."));
                    editor.AddChoice("CPU_SVT_FILM_GRAIN",UiText("内部 Film Grain","Internal Film Grain"),new[]{"0","-1"},new[]{UiText("关闭（原有行为）","Off (existing behavior)"),UiText("自动分析 (-1)","Automatic analysis (-1)")},280,config,tips,UiText("自动分析需要 Tritium。启用时须关闭主界面 FGS 添加颗粒，避免重复合成或覆盖颗粒表。","Automatic analysis requires Tritium. Turn off FGS added grain to avoid duplicate synthesis or table replacement."));
                    editor.AddText("CPU_SVT_FGS_SEED","FGS Seed",314,config,tips,UiText("仅自动分析时生效；留空沿用默认，-1 内置种子池，或逗号分隔 1–65535。","Automatic analysis only: blank for default, -1 built-in seed pool, or comma-separated 1–65535."));
                    editor.AddText("CPU_SVT_FGS_MULTIPLIER","FGS Multiplier",348,config,tips,UiText("仅自动分析时生效；DEFAULT 或 0–2，小数点使用英文句点。","Automatic analysis only: DEFAULT or 0–2, decimal point."));
                    choice("SCD","Scene Change Detection",382,1,UiText("场景变化检测，0关闭，1开启。","Scene change detection: 0 off, 1 on."));
                    editor.AddText("CPU_SVT_MIN_KEYINT","Min Keyint",416,config,tips,UiText("DEFAULT、-1 自动、0 无最小限制或帧数整数；不接受秒后缀。","DEFAULT, -1 automatic, 0 no minimum, or integer frames; no seconds suffix."));
                    choice("AUTO_TILING","Auto Tiling",450,1,UiText("0 手动，1 按分辨率自动。","0 manual; 1 automatic by resolution."));
                    choice("LOW_MEMORY","Low Memory",484,2,UiText("0关闭；1/2 减少内存，可能影响速度及画质。","0 off; 1/2 reduce memory with potential speed and quality trade-offs."));
                    editor.StoredValues["CPU_SVT_CQ"]=config.Get("CPU_SVT_CQ");
                    editor.StoredValues["CPU_SVT_RATE_CONTROL"]=config.Get("CPU_SVT_RATE_CONTROL");
                    editor.StoredValues["CPU_SVT_CQ_AUTO"]=config.Get("CPU_SVT_CQ_AUTO");
                    editor.Surface.Controls.Add(new ThemeLabel{Name="SVT_PARAMETERS_TITLE",Text=UiText("实际编码参数","Effective encoding parameters"),Location=new Point(28,518),Size=new Size(668,24),ForeColor=ColorMuted,Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right});
                    var parameters=new ThemeTextBox{Name="SVT_PARAMETERS_READONLY",AutoSize=false,Multiline=true,ReadOnly=true,WordWrap=true,ScrollBars=ScrollBars.None,ForeColor=ColorMuted,Dock=DockStyle.Fill};
                    var parametersFrame=new ThemeLogFrame(parameters){Dock=DockStyle.None,Location=new Point(28,544),Size=new Size(422,150),Anchor=AnchorStyles.Top|AnchorStyles.Left};
                    editor.Surface.Controls.Add(parametersFrame);editor.Surface.Height=702;
                    Action refresh=delegate{
                        string scheme=editor.GetValue("CPU_SVT_TUNING"),grainOption=editor.GetValue("CPU_SVT_GRAIN_TUNE");
                        bool grain=grainOption=="ON"||(grainOption=="AUTO"&&IsGrainEnabled());
                        var state=new Dictionary<string,string>();
                        foreach(string key in CpuEncoderCore.SvtOptionKeys)state["FG_"+key]=editor.GetValue(key);
                        bool auto=state["FG_CPU_SVT_FILM_GRAIN"]=="-1";
                        editor.Fields["CPU_SVT_FGS_SEED"].Enabled=editor.Fields["CPU_SVT_FGS_MULTIPLIER"].Enabled=auto;
                        editor.Fields["CPU_SVT_GRAIN_TUNE"].Enabled=state["FG_CPU_SVT_TUNE"]=="AUTO";
                        try{
                            parameters.Text=CpuEncoderCore.SvtParametersWithOptions(scheme,grain,state)+(scheme=="HANDBRAKE"?"\r\nkeyint=10s → -g = round(实际输出帧率 × 10)":"")+
                            (scheme=="HANDBRAKE"&&CpuEncoderCore.EffectiveSvtTune(state["FG_CPU_SVT_TUNE"],grain)!="0"?"\r\n已修改：微调不再是 VQ / Modified: tune differs from VQ":"")+
                            (auto&&IsGrainEnabled()?"\r\n"+UiText("自动分析：请关闭主界面 FGS 添加颗粒。","Automatic analysis: turn off FGS added grain."):"");
                        }catch(Exception ex){parameters.Text=ex.Message;}
                    };
                    ((ComboBox)editor.Fields["CPU_SVT_TUNING"]).SelectionChangeCommitted+=delegate{
                        string scheme=editor.GetValue("CPU_SVT_TUNING");
                        bool hb=scheme=="HANDBRAKE",hunter=scheme=="HUNTER";
                        foreach(var pair in CpuEncoderCore.SvtSchemeOptions(scheme))editor.SetValue(pair.Key,pair.Value);
                        editor.SetValue("CPU_SVT_PRESET",hb?"4":"6");editor.SetValue("CPU_SVT_CQ",(hb||hunter)?"30.5":"30");editor.SetValue("CPU_SVT_CQ_AUTO","false");editor.SetValue("CPU_SVT_RATE_CONTROL","CQ");editor.SetValue("CPU_SVT_GRAIN_TUNE",hb?"OFF":"AUTO");
                        if(hb)editor.SetValue("CPU_SVT_TUNE","0");refresh();
                    };
                    foreach(Control field in editor.Fields.Values){
                        var combo=field as ComboBox;if(combo!=null)combo.SelectedIndexChanged+=delegate{refresh();};
                        else field.TextChanged+=delegate{refresh();};
                    }
                    refresh();
                } else if(family=="HEVC"){
                    string[] presets="ultrafast superfast veryfast faster fast medium slow slower veryslow placebo".Split(' ');
                    editor.AddChoice("CPU_X265_PRESET","x265 Preset",presets,presets,42,config,tips,UiText("FGS 默认 medium。越慢通常压缩效率越高，耗时增加。","FGS default medium. Slower usually improves compression at greater encoding cost."));
                    editor.AddCheck("CPU_X265_THREADED_ME",UiText("Threaded ME（实验，默认关闭）","Threaded ME (experimental; default off)"),28,76,668,config,tips,UiText("要求 CRF、至少32个逻辑处理器；条件不满足时执行前停止。高频 CPU / 4K 可能更慢。","Requires CRF and at least 32 logical CPUs; incompatible selections stop before execution. May be slower on high-frequency CPUs / 4K."));
                    AddGrainTuneChoice(editor,"CPU_X265_GRAIN_TUNE",110,config,tips);editor.Surface.Height=172;
                } else {
                    editor.AddCheck("H264_HIGH10",lang.T("advanced.high10"),28,42,668,config,tips,UiText("FGS 默认关闭。需要当前 libx264 支持 High10；不是 HDR 保留开关。不支持时保留你的选择，由执行前校验明确提示。","FGS default off. Requires libx264 High10 support; not an HDR-preservation switch. Unsupported choices remain explicit and are checked before execution."));
                    editor.AddChoice("X264_RATE_MODE",lang.T("advanced.x264_rate"),new[]{"VBR1","2PASS","3PASS"},new[]{lang.T("advanced.vbr1"),lang.T("advanced.vbr2"),lang.T("advanced.vbr3")},76,config,tips,UiText("FGS 默认单遍 VBR。两遍／三遍是整片分析后编码，耗时与临时文件增加。","FGS default single-pass VBR. Two/three passes analyze the whole video, increasing time and temporary files."));
                    // Use the validated application's three selectable presets; retain other existing tokens visibly.
                    editor.AddChoice("X264_PRESET","x264 Preset",new[]{"faster","medium","slow"},new[]{lang.T("advanced.preset_faster"),"Medium","Slow"},110,config,tips,UiText("FGS 默认 faster；Grain 调优可独立选择。","FGS default faster; grain tuning is independently selectable."));
                    AddGrainTuneChoice(editor,"X264_GRAIN_TUNE",144,config,tips);editor.Surface.Height=192;
                }
#if FGS_COMPACT
                return CompactEncoderLayout(editor);
#else
                return editor;
#endif
            }
            var mp=new[]{"FGS","DISABLED","QRES","FULLRES"};
            editor.AddChoice(family+"_MULTIPASS","Multipass",mp,new[]{UiText("FGS 推荐","FGS recommended"),UiText("关闭","Disabled"),UiText("两遍 · 四分之一分辨率","2-pass: Quarter res"),UiText("两遍 · 完整分辨率","2-pass: Full res")},42,config,tips,NvencRecommendationTip(family+"_MULTIPASS"));
            {
                editor.AddChoice(family+"_BFRAMES","B-frames",new[]{"FGS","0","1","2","3","4"},new[]{UiText("FGS 推荐","FGS recommended"),"0","1","2","3","4"},76,config,tips,NvencRecommendationTip(family+"_BFRAMES"));
                editor.AddChoice(family+"_BREF_MODE","B-reference",new[]{"FGS","disabled","middle"},new[]{UiText("FGS 推荐","FGS recommended"),"disabled","middle"},110,config,tips,NvencRecommendationTip(family+"_BREF_MODE"));
                editor.AddChoice(family+"_LOOKAHEAD","Lookahead",new[]{"FGS","0","8","16","24","27","32"},new[]{UiText("FGS 推荐","FGS recommended"),"0","8","16","24","27","32"},144,config,tips,NvencRecommendationTip(family+"_LOOKAHEAD"));
                string aqTip=family+UiText(" NVENC：Spatial AQ 默认8，0关闭；Temporal AQ 默认关闭。两项仅影响本编码器，按缓存能力启用。"," NVENC: Spatial AQ defaults to 8 (0 disables it); Temporal AQ defaults off. Separate per-encoder values; capability cache controls availability.");
                string aqPrefix=family=="AV1"?"NVENC":family;
                editor.AddChoice(aqPrefix+"_SPATIAL_AQ","Spatial AQ",new[]{"0","4","8","10","12","15"},new[]{UiText("关闭","Off"),"4","8","10","12","15"},178,config,tips,aqTip);
                editor.Fields[aqPrefix+"_SPATIAL_AQ"].Width=180;editor.Fields[aqPrefix+"_SPATIAL_AQ"].Enabled=family=="AV1"?(!hardwareCapsReady||hardwareCaps==null||hardwareCaps.Av1Available&&hardwareCaps.Av1SpatialAq):NvencAqUiPolicy.IsEnabled(hardwareCapsReady,hardwareCaps,false,family=="H264");
                var temporal=editor.AddCheck(aqPrefix+"_TEMPORAL_AQ","Temporal AQ",470,178,235,config,tips,aqTip);
                temporal.Enabled=family=="AV1"?(!hardwareCapsReady||hardwareCaps==null||hardwareCaps.Av1Available&&hardwareCaps.Av1TemporalAq):NvencAqUiPolicy.IsEnabled(hardwareCapsReady,hardwareCaps,true,family=="H264");
                if(family=="AV1"){
                    bool uhq=cmbCodec!=null&&cmbCodec.SelectedIndex==0&&cmbSpeed!=null&&cmbSpeed.SelectedIndex==2;
                    bool known=hardwareCapsReady&&hardwareCaps!=null;
                    editor.Fields["AV1_BFRAMES"].Enabled=!uhq&&(!known||hardwareCaps.Av1Available&&hardwareCaps.Av1BFrames);
                    editor.Fields["AV1_BREF_MODE"].Enabled=!uhq&&(!known||hardwareCaps.Av1Available&&hardwareCaps.Av1BReference);
                    editor.Fields["AV1_LOOKAHEAD"].Enabled=!uhq&&(!known||hardwareCaps.Av1Available&&hardwareCaps.Av1Lookahead);
                    temporal.Enabled=temporal.Enabled&&!uhq;
                    if(uhq)foreach(string key in new[]{"AV1_BFRAMES","AV1_BREF_MODE","AV1_LOOKAHEAD","NVENC_TEMPORAL_AQ"})
                        tips.SetToolTip(editor.Fields[key],UiText("UHQ 由编码器自动决定；FAST / STD 的手动设置保留。","UHQ lets the encoder decide; FAST / STD choices are retained."));
                }
            }
            string prefix="NVENC_"+family+"_";string capHelp=UiText("仅 CQ 生效；默认 AV1 80 / HEVC 100 / H264 120 Mbps。VBV 缓冲为上限的2秒，可取消限制；VBR 不使用此设置。达到上限可能降低画质，不保证文件体积。","CQ only. Defaults: AV1 80 / HEVC 100 / H264 120 Mbps; a two-second VBV buffer. Optional. VBR ignores this cap. The cap may reduce quality and does not guarantee file size.");
            var cap=editor.AddCheck(prefix+"CQ_LIMIT_ENABLED",UiText("CQ 码率上限","CQ bitrate limit"),470,8,235,config,tips,capHelp);
            var limit=new ThemeTextBox{Name=prefix+"CQ_MAXRATE",Text=config.Get(prefix+"CQ_MAXRATE"),AutoSize=false,Location=new Point(470,42),Size=new Size(110,26)};
            editor.Fields.Add(prefix+"CQ_MAXRATE",limit);editor.Surface.Controls.Add(limit);editor.Surface.Controls.Add(new ThemeLabel{Text="Mbps",Location=new Point(590,46),Size=new Size(60,24)});
            limit.Enabled=cap.Checked;cap.CheckedChanged+=delegate{limit.Enabled=cap.Checked;};limit.AccessibleDescription=capHelp;tips.SetToolTip(limit,capHelp);
            editor.ValidateHardware=delegate(IDictionary<string,string> values){
                if(!hardwareCapsReady||hardwareCaps==null)return;string value=values[family+"_MULTIPASS"];
                bool qres=family=="AV1"?hardwareCaps.Av1MultipassQres:family=="HEVC"?hardwareCaps.HevcMultipassQres:hardwareCaps.H264MultipassQres;
                bool full=family=="AV1"?hardwareCaps.Av1MultipassFullres:family=="HEVC"?hardwareCaps.HevcMultipassFullres:hardwareCaps.H264MultipassFullres;
                if(value=="QRES"&&!qres||value=="FULLRES"&&!full)throw new InvalidDataException(family+UiText(" 不支持所选 Multipass；请选择 FGS 推荐或支持项。"," does not support the selected Multipass; choose FGS or a supported option."));
            };
#if FGS_COMPACT
            editor.Surface.Height=212;return CompactEncoderLayout(editor);
        }

        // Only move existing editors and labels. The shared quick/advanced
        // surfaces keep their field instances, bindings, validation and tab order.
        private static EncoderOptionsEditor CompactEncoderLayout(EncoderOptionsEditor editor)
        {
            editor.Surface.SuspendLayout();
            try {
                int bottom=0;
                foreach(Control child in editor.Surface.Controls) {
                    int y=child.Top;
                    if(y>=42)child.Top=y-8-4*((y-42)/34);
                    bottom=Math.Max(bottom,child.Bottom);
                }
                editor.Surface.Height=bottom+8;
            } finally {editor.Surface.ResumeLayout(false);}
            return editor;
        }

#else
            editor.Surface.Height=212;return editor;
        }
#endif
        // Reuse the same SVT controls and bindings, but fit all fourteen fields
        // and the effective parameter preview into the dedicated advanced page.
        private static void LayoutSvtPage(EncoderOptionsEditor editor)
        {
            var keys=new List<string>(editor.Fields.Keys);
            keys.Sort(delegate(string a,string b){return editor.Fields[a].Top.CompareTo(editor.Fields[b].Top);});
            editor.Surface.SuspendLayout();
            try {
                // Match the OpenSVPFlow advanced page: the left column
                // contains every editor, and the right column is read-only.
                var heading=editor.Surface.Controls[0];
                heading.SetBounds(18,6,326,22);
                for(int i=0;i<keys.Count;i++){
                    int y=38+i*24;
                    var label=editor.FieldLabels[keys[i]];
                    var field=editor.Fields[keys[i]];
                    label.SetBounds(18,y,158,22);
                    label.TextAlign=ContentAlignment.MiddleLeft;
                    label.TabStop=false;
                    field.SetBounds(184,y,150,24);
                }
                // Only this narrow advanced page needs a wider encoder-tune list.
                editor.WidenPopup("CPU_SVT_TUNE");
                var title=editor.Surface.Controls.Find("SVT_PARAMETERS_TITLE",false)[0];
                title.SetBounds(386,6,326,22);
                title.Font=heading.Font;
                title.ForeColor=heading.ForeColor;
                var frame=editor.Surface.Controls.Find("SVT_PARAMETERS_READONLY",true)[0].Parent;
                frame.SetBounds(386,38,326,336);
                Action<int,int,int,int> lineAt=delegate(int x,int y,int width,int height){
                    var line=new Panel{Location=new Point(x,y),Size=new Size(width,height)};
                    line.Paint+=delegate(object sender,PaintEventArgs e){using(var brush=new SolidBrush(line.BackColor.GetBrightness()<0.5f?UiTheme.Border:SystemColors.ControlDark))e.Graphics.FillRectangle(brush,line.ClientRectangle);};
                    editor.Surface.Controls.Add(line);
                };
                lineAt(18,29,326,1);lineAt(386,29,326,1);lineAt(365,8,1,390);
                editor.Surface.Size=new Size(724,406);
            } finally {editor.Surface.ResumeLayout(false);}
        }

        private Label EncoderHelp(string text,int top,int height)
        {return new ThemeLabel{Text=text,Location=new Point(28,top),Size=new Size(668,height),ForeColor=ColorMuted,Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right};}

        private void ShowEncoderQuickSettings()
        {
            config.Load();string family=new[]{"AV1","HEVC","H264"}[CurrentEncoderFamilyIndex()];bool software=cmbCodec.SelectedIndex==2;
            using(var dlg=new SettingsDialogForm())using(var tips=new ThemeToolTip()){
                var editor=BuildEncoderOptions(family,software,tips);int width=software?(family=="AV1"?520:560):740;
                dlg.Name="ENCODER_QUICK_DIALOG";dlg.Text=family+" · "+(software?(family=="AV1"?"SVT-AV1-Tritium":family=="HEVC"?"x265":"x264"):"NVENC")+UiText(" 高级设置"," advanced settings");
                dlg.Font=UiFont(9f,FontStyle.Regular);dlg.StartPosition=FormStartPosition.CenterParent;dlg.FormBorderStyle=FormBorderStyle.FixedDialog;dlg.MinimizeBox=dlg.MaximizeBox=false;dlg.ShowInTaskbar=false;
                tips.InitialDelay=400;tips.ReshowDelay=100;tips.AutoPopDelay=25000;tips.ShowAlways=true;
                int bodyHeight=editor.Surface.Height;
                if(software&&family=="AV1"){
                    bodyHeight=Math.Min(bodyHeight,Math.Max(320,Screen.FromControl(this).WorkingArea.Height-150));
                    var scroll=new Panel{Location=new Point(0,0),Size=new Size(width,bodyHeight),AutoScroll=true};
                    editor.Surface.Width=width-20;editor.Surface.Location=new Point(0,0);scroll.Controls.Add(editor.Surface);dlg.Controls.Add(scroll);
                }else{editor.Surface.Width=width;editor.Surface.Location=new Point(0,0);dlg.Controls.Add(editor.Surface);}
                dlg.ClientSize=new Size(width,bodyHeight+56);
                var ok=new ThemeButton{Name="ENCODER_QUICK_OK",Text=lang.T("advanced.ok"),Location=new Point(width-202,bodyHeight+10),Size=new Size(88,30)};
                var cancel=new ThemeButton{Name="ENCODER_QUICK_CANCEL",Text=lang.T("advanced.cancel"),Location=new Point(width-106,bodyHeight+10),Size=new Size(88,30),DialogResult=DialogResult.Cancel};
                var defaults=new ThemeButton{Name="ENCODER_QUICK_DEFAULTS",Text=lang.T("config.defaults"),Location=new Point(20,bodyHeight+10),Size=new Size(112,30)};
                defaults.Click+=delegate{editor.RestoreDefaults(config);};
                ok.Click+=delegate{try{config.Save(editor.ReadValues());dlg.DialogResult=DialogResult.OK;dlg.Close();}catch(Exception ex){FgsMessageBox.Show(dlg,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}};
                dlg.Controls.AddRange(new Control[]{ok,cancel,defaults});dlg.AcceptButton=ok;dlg.CancelButton=cancel;AttachThemeWindow(dlg);
                if(dlg.ShowDialog(this)==DialogResult.OK){UpdateSpeedChoices();LoadBitrateStateForCodec();UpdateBitrateDisplays();UpdateHdrRouteStatus(GetSelectedMediaInfo());}
            }
        }
    }
}

namespace FilmGrainStudioPreview
{
    internal sealed class AdvancedSettingsPage : TabPage
    {
        internal AdvancedSettingsPage(bool dark,string title) : base(title)
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);
            UseVisualStyleBackColor=false;
            UiTheme.SeedDialogColors(this,dark);
        }
    }
}

namespace FilmGrainStudioPreview
{
    internal static class ProcessingQuickSettingsPolicy
    {
        internal static string Scope(int interpolationMode)
        {
            switch(interpolationMode) {
                case 0:case 1:return "SVP";
                case 2:return "FRUC";
                case 3:return "NVENC_FRUC";
                case 4:return "NVENC_AI";
                case 5:return "ECHOFG";
                case 6:return "RIFE";
                case 7:return "OCCFGV3";
                case 8:return "MVU";
                default:throw new ArgumentOutOfRangeException("interpolationMode");
            }
        }
        internal static Dictionary<string,string> Select(string scope,IDictionary<string,string> values)
        {
            if(scope!="SVP"&&scope!="FRUC"&&scope!="NVENC_FRUC"&&scope!="NVENC_AI"&&scope!="ECHOFG"&&scope!="OCCFGV3"&&scope!="RIFE"&&scope!="HDR")throw new ArgumentOutOfRangeException("scope");
            var selected=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(var pair in values) {
                bool keep=scope=="SVP"?pair.Key.StartsWith("SVP_",StringComparison.OrdinalIgnoreCase):
                    scope=="FRUC"?(pair.Key=="FRUC_PERF"||pair.Key=="FRUC_GRID"):
                    scope=="NVENC_AI"?pair.Key=="NVENC_AI_MODE":
                    scope=="OCCFGV3"?(pair.Key=="ECHO_SCENE_THRESHOLD"||pair.Key=="ECHO_GRAIN_AWARE"||pair.Key=="ECHO_BIDIRECTIONAL"):
                    scope=="ECHOFG"?(pair.Key=="ECHO_SCENE_THRESHOLD"||pair.Key=="ECHO_SYNTH_SCALE"||pair.Key=="ECHO_GRAIN_AWARE"||pair.Key=="ECHO_BIDIRECTIONAL"):
                    scope=="RIFE"?pair.Key=="RIFE_MODEL":
                    scope=="HDR"?(pair.Key=="HDR_POLICY"||pair.Key=="TONE_MAP_ALGO"||HdrToneSettings.IsValid(pair.Key,pair.Value)):false;
                if(keep)selected.Add(pair.Key,pair.Value);
            }
            return selected;
        }
    }
}
