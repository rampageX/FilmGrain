using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Web.Script.Serialization;

namespace FilmGrainStudioPreview
{
    internal sealed partial class MainForm
    {
        private void ShowHdrSourceShortcut()
        {
            MediaProbeInfo source = GetSelectedMediaInfo();
            if (source == null || !source.HasVideo) return;
            if (source.IsHdr)
            {
                if (!TrueHdrCore.HdrDeblockEligible(source)) { ShowTrueHdrDialog(source, true); return; }
                ShowHdrSourceShortcutMenu(source);
            }
            else if (TrueHdrCore.Eligible(source) && File.Exists(NvencInterpolationCore.Exe(config.Get("NVENC_DIR"))) &&
                bridgeTaskCoordinator != null && !bridgeTaskCoordinator.IsActive)
                ShowTrueHdrDialog(source);
        }

        private ContextMenuStrip hdrSourceShortcutMenu;

        private void ShowHdrSourceShortcutMenu(MediaProbeInfo source)
        {
            if (hdrSourceShortcutMenu == null)
            {
                // Keep the menu alive through the WinForms modal menu filter's
                // mouse/keyboard dismissal. Register once with the shared theme.
                var popup = new ContextMenuStrip();
                popup.Items.Add("HDR → SDR", null, delegate { QueueHdrShortcutDialog(popup, true); });
                popup.Items.Add(UiText("视频增强 · 保留 HDR", "Video enhancement · Keep HDR"), null,
                    delegate { QueueHdrShortcutDialog(popup, false); });
                uiTheme.Apply(popup, selectedDarkTheme);
                hdrSourceShortcutMenu = popup;
                Disposed += delegate { popup.Dispose(); };
            }
            hdrSourceShortcutMenu.Tag = source;
            hdrSourceShortcutMenu.Show(btnHdrShortcut, new Point(0, btnHdrShortcut.Height));
        }

        private void QueueHdrShortcutDialog(ContextMenuStrip popup, bool toSdr)
        {
            var source = popup.Tag as MediaProbeInfo;
            if (source == null) return;
            BeginInvoke(new Action(delegate {
                if (!IsDisposed && !Disposing) ShowTrueHdrDialog(source, toSdr);
            }));
        }

        private void ShowTrueHdrDialog(MediaProbeInfo source, bool toSdr = false)
        {
            string settingsPath = Path.Combine(appRoot, "Utils", toSdr ? "HdrToSdr.settings.json" : source.IsHdr ? "HdrDeblock.settings.json" : "VideoEnhancement.settings.json");
            var serializer = new JavaScriptSerializer();
            var options = new TrueHdrOptions();
            if (!toSdr) { options.ConvertHdr = false; options.EnhanceMode = "Auto"; }
            try
            {
                if (File.Exists(settingsPath))
                    options = serializer.Deserialize<TrueHdrOptions>(File.ReadAllText(settingsPath)) ?? options;
                else if (!toSdr)
                {
                    string legacy = Path.Combine(appRoot, "Utils", "TrueHDR.settings.json");
                    if (File.Exists(legacy))
                        options = serializer.Deserialize<TrueHdrOptions>(File.ReadAllText(legacy)) ?? options;
                    options.ConvertHdr=false; options.EnhanceMode="Auto"; options.AiInterpolation=false;
                }
            }
            catch (IOException) { }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            if (options.Picture == null || options.Picture.Length != TrueHdrOptions.Names.Length)
                options.Picture = (int[])TrueHdrOptions.Defaults.Clone();
            if (options.Advanced == null) options.Advanced = new Dictionary<string, string>();
            bool keepHdr = source.IsHdr && !toSdr;
            if (keepHdr)
            {
                options.ConvertHdr = false;
                options.AiInterpolation = false;
                options.EnhanceMode = "Off";
                if (!TrueHdrCore.NativeDeblock(options)) options.DeblockMode = "Grid";
            }

            if (toSdr) config.Load();

            using (var dlg = new SettingsDialogForm())
            using (var tips = new ThemeToolTip())
            using (var refresh = new System.Windows.Forms.Timer { Interval = 250 })
            {
                dlg.Text = toSdr ? "HDR → SDR" : UiText("视频增强 · TrueHDR", "Video enhancement · TrueHDR");
                UiTheme.SeedDialogColors(dlg,selectedDarkTheme);
                dlg.Font = UiFont(9f, FontStyle.Regular);
                dlg.AutoScaleMode = AutoScaleMode.Font;
                dlg.ClientSize = new Size(1328, 614);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = dlg.MinimizeBox = dlg.ShowInTaskbar = false;
                dlg.Opacity = 0;
                dlg.SuspendLayout();

                var settings = new Panel { Location = new Point(830, 0), Size = new Size(498, 614) };
                dlg.Controls.Add(settings);
                settings.Controls.Add(new ThemeLabel { Text = Path.GetFileName(source.PathValue), AutoEllipsis = true,
                    Location = new Point(16, 14), Size = new Size(465, 24) });
                var codec = new ThemeComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(16, 44), Size = new Size(238, 26) };
                codec.Items.AddRange(toSdr ? new object[] { "HEVC NVENC · SDR Main10", "AV1 NVENC · SDR 10-bit" } :
                    new object[] { "HEVC NVENC · Main10", "AV1 NVENC · 10-bit" });
                codec.SelectedIndex = options.Codec == "AV1" ? 1 : 0;
                var preset = new ThemeComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(266, 44), Size = new Size(95, 26) };
                preset.Items.AddRange(new object[] { "p1", "p2", "p3", "p4", "p5", "p6", "p7" });
                int presetIndex = preset.Items.IndexOf(options.Preset);
                preset.SelectedIndex = presetIndex < 0 ? 5 : presetIndex;
                var container = new ThemeComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(373, 44), Size = new Size(96, 26) };
                container.Items.AddRange(new object[] { "MKV", "MP4" });
                container.SelectedIndex = options.Mp4 ? 1 : 0;
                var rate = new ThemeComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(16, 80), Size = new Size(148, 26) };
                rate.Items.AddRange(new object[] { "VBR (kbps)", "CQ" });
                rate.SelectedIndex = options.Cq ? 1 : 0;
                var target = new ThemeTextBox { Text = options.Target, Location = new Point(176, 80), Size = new Size(94, 26), AutoSize = false };
                var auto = new ThemeCheckBox { Text = lang.T("encode.auto"), Checked = options.Auto, Location = new Point(281, 80), Size = new Size(78, 26) };
                var motion = new ThemeCheckBox { Text = UiText("高动态", "High motion"), Checked = options.HighMotion, Location = new Point(373, 80), Size = new Size(78, 26) };
                var pending = PendingQueueInputs(toSdr);
                bool hasQueue = listFiles.Items.Count > 1;
                var ai = new ThemeCheckBox { Name = "TRUEHDR_AI", Text = UiText("AI 插帧 2×", "AI interpolation 2×"),
                    Location = new Point(125, 581), Size = new Size(140, 28), Enabled = !toSdr && (hasQueue || TrueHdrCore.CanInterpolate(source)) };
                ai.Checked = ai.Enabled && options.AiInterpolation;
                string aiTip = UiText("AI 插帧可与画面增强、缩放及 HDR 独立组合。先插帧，再增强；10-bit 插帧前转为 8-bit。静帧预览不展示插出的帧，请用试压 10 秒验证运动效果。",
                    "AI interpolation can be combined independently with enhancement, resize and HDR. Interpolate before enhancement; 10-bit converts to 8-bit before interpolation. Use the 10-second trial to inspect motion.");
                tips.SetToolTip(ai, aiTip);
                var route = new ThemeLabel { Name = "TRUEHDR_ROUTE", Location = new Point(269, 581), Size = new Size(216, 28), TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
                settings.Controls.AddRange(new Control[] { ai, route });
                var picturePanel = new Panel { Location = new Point(16, 153), Size = new Size(470, 337), Visible = !toSdr };
                var advancedPanel = new Panel { Name = "ENHANCE_ADVANCED_PANEL", Location = new Point(16, 153), Size = new Size(470, 333), Visible = false, AutoScroll = false };
                var pictureTab = new ThemeButton { Text = UiText("画面增强", "Picture"), Location = new Point(16, 116), Size = new Size(130, 29), Visible = !toSdr };
                var advancedTab = new ThemeButton { Name = "ENHANCE_ADVANCED_TAB", Text = UiText("高级编码", "Advanced encoder"), Location = new Point(154, 116), Size = new Size(150, 29), Visible = !toSdr };
                pictureTab.Click += delegate { picturePanel.Visible = true; advancedPanel.Visible = false; };
                advancedTab.Click += delegate { picturePanel.Visible = false; advancedPanel.Visible = true; };
                var sizeChoice = new ThemeComboBox { Name = "ENHANCE_SIZE", DropDownStyle = ComboBoxStyle.DropDownList,
                    Location = new Point(140, 2), Size = new Size(325, 26) };
                var heights = new List<int> { 0 };
                sizeChoice.Items.Add(UiText("原分辨率", "Original") + " · " + source.Width + "×" + source.Height);
                foreach (int height in new[] { 720, 1080, 1440, 2160 })
                {
                    if (height <= source.Height || (double)source.Width * height / source.Height > 8192) continue;
                    heights.Add(height);
                    sizeChoice.Items.Add(height + "p");
                }
                sizeChoice.SelectedIndex = Math.Max(0, heights.IndexOf(options.TargetHeight));
                var modeChoice = new ThemeComboBox { Name = "ENHANCE_MODE", DropDownStyle = ComboBoxStyle.DropDownList,
                    Location = new Point(140, 37), Size = new Size(325, 26) };
                var modes = new List<string>();
                Action<string> populateModes = delegate(string current) {
                    modeChoice.Items.Clear(); modes.Clear();
                    var native = sizeChoice.SelectedIndex <= 0;
                    modes.AddRange(native ? new[] { "Auto", "Off", "Q4", "Q23", "Denoise", "Deblur" } :
                        new[] { "Auto", "Off", "Q4", "Q23", "Q21", "Q19" });
                    foreach (string mode in modes)
                    {
                        switch (mode)
                        {
                            case "Auto": modeChoice.Items.Add(native ? UiText("推荐 · 原分辨率增强 (23)", "Recommended · Native (23)") :
                                UiText("推荐 · AI 超分 (4)", "Recommended · Upscale (4)")); break;
                            case "Off": modeChoice.Items.Add(native ? UiText("关闭", "Off") : UiText("普通 Lanczos3 缩放", "Lanczos3")); break;
                            case "Denoise": modeChoice.Items.Add(UiText("AI 降噪 (8)", "AI denoise (8)")); break;
                            case "Deblur": modeChoice.Items.Add(UiText("AI 去模糊 (12)", "AI deblur (12)")); break;
                            case "Q19": modeChoice.Items.Add(UiText("细节修复 (19)", "Detail restoration (19)")); break;
                            case "Q21": modeChoice.Items.Add("Streaming Medium (21)"); break;
                            case "Q23": modeChoice.Items.Add("Streaming Ultra (23)"); break;
                            default: modeChoice.Items.Add("RTX VSR (4)"); break;
                        }
                    }
                    modeChoice.SelectedIndex = Math.Max(0, modes.IndexOf(current));
                };
                populateModes(options.EnhanceMode ?? "Auto");
                var strength = new ThemeTrackBar { Name = "ENHANCE_STRENGTH", AutoSize = false, TickStyle = TickStyle.None,
                    Minimum = 1, Maximum = 100, Value = Math.Max(1, Math.Min(100, options.VsrStrength)),
                    Location = new Point(140, 70), Size = new Size(265, 28) };
                var strengthValue = new ThemeLabel { Location = new Point(410, 75), Size = new Size(55, 24), Text = strength.Value + "%" };
                var deband = new ThemeCheckBox { Name = "ENHANCE_DEBAND", Text = UiText("去色带", "Deband"), Location = new Point(0, 132), Size = new Size(120, 28), Checked = options.Deband };
                var cas = new ThemeCheckBox { Name = "ENHANCE_CAS", Text = UiText("CAS 锐化", "CAS sharpen"), Location = new Point(140, 132), Size = new Size(135, 28), Checked = options.Cas };
                var deblock = new ThemeComboBox { Name = "ENHANCE_DEBLOCK", DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(140, 103), Size = new Size(240, 26) };
                string[] deblockModes = { "Off", "Standard", "Grid", "Neural" };
                deblock.Items.AddRange(new object[] { UiText("关闭", "Off"), UiText("标准 (NVEncC)", "Standard (NVEncC)"), "Grid Deblock", "Neural Deblock" });
                deblock.SelectedIndex = Math.Max(0, Array.IndexOf(deblockModes, options.DeblockMode ?? (options.Deblock ? "Standard" : "Off")));
                var deblockStrength = new ThemeComboBox { Name = "ENHANCE_DEBLOCK_STRENGTH", DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(389, 103), Size = new Size(76, 26) };
                deblockStrength.Items.AddRange(new object[] { "1", "2", "3", "4", "5" });
                deblockStrength.SelectedIndex = Math.Max(0, Math.Min(4, options.DeblockStrength - 1));
                deblockStrength.Enabled = deblock.SelectedIndex >= 2;
                var hdr = new ThemeCheckBox { Name = "ENHANCE_HDR", Text = UiText("转换 HDR (TrueHDR)", "Convert to HDR (TrueHDR)"), Location = new Point(0, 189), Size = new Size(250, 26), Checked = options.ConvertHdr };
                if (!toSdr && (keepHdr || TrueHdrUnavailableReason().Length != 0))
                {
                    hdr.Checked = false;
                    hdr.Enabled = false;
                    tips.SetToolTip(hdr, keepHdr ? UiText("保留 HDR 信号", "Keep original HDR signal") : TrueHdrUnavailableReason());
                }
                if (keepHdr) { modeChoice.Enabled = false; strength.Enabled = false; }
                var casStrength = new ThemeTrackBar { AutoSize = false, TickStyle = TickStyle.None, Minimum = 1, Maximum = 100,
                    Value = Math.Max(1, Math.Min(100, options.CasStrength)), Location = new Point(140, 160), Size = new Size(265, 28), Enabled = options.Cas };
                var casValue = new ThemeLabel { Location = new Point(410, 165), Size = new Size(55, 24), Text = casStrength.Value + "%" };
                picturePanel.Controls.AddRange(new Control[] {
                    new ThemeLabel { Text = UiText("输出分辨率", "Output size"), Location = new Point(0, 6), Size = new Size(135, 24) }, sizeChoice,
                    new ThemeLabel { Text = UiText("AI 增强", "AI enhancement"), Location = new Point(0, 41), Size = new Size(135, 24) }, modeChoice,
                    new ThemeLabel { Text = UiText("增强强度", "Strength"), Location = new Point(0, 75), Size = new Size(135, 24) }, strength, strengthValue,
                    new ThemeLabel { Text = UiText("去块效应", "Deblock"), Location = new Point(0, 107), Size = new Size(135, 24) }, deblock, deblockStrength, deband, cas, new ThemeLabel { Text = UiText("CAS 强度", "CAS strength"), Location = new Point(0, 165), Size = new Size(135, 24) },
                    casStrength, casValue, hdr });
                settings.Controls.AddRange(new Control[] { picturePanel, advancedPanel, pictureTab, advancedTab });
                tips.SetToolTip(deband, UiText("仅用于明显色带；不额外添加颗粒。", "Use for visible banding; no added grain."));
                tips.SetToolTip(deblock, UiText("标准：原 NVEncC 去块；Grid：检测压缩网格；Neural：多尺度神经网络及线条恢复。在缩放前处理。", "Standard: original NVEncC deblock. Grid: detect codec grid. Neural: multiscale network and line restoration, before resizing."));
                tips.SetToolTip(deblockStrength, UiText("强度 1–5，默认 3", "Strength 1–5, default 3"));
                Func<TrueHdrOptions> readEnhancement = delegate {
                    var value = new TrueHdrOptions {
                        ConvertHdr = hdr.Checked, EnhanceMode = modeChoice.SelectedIndex < 0 ? "Off" : modes[modeChoice.SelectedIndex],
                        TargetHeight = heights[Math.Max(0, sizeChoice.SelectedIndex)], VsrStrength = strength.Value,
                        Deband = deband.Checked, Deblock = deblock.SelectedIndex == 1, DeblockMode = deblockModes[Math.Max(0, deblock.SelectedIndex)], DeblockStrength = deblockStrength.SelectedIndex + 1, Cas = cas.Checked, CasStrength = casStrength.Value
                    };
                    return value;
                };
                Action updateRate = delegate {
                    var enhancement = readEnhancement();
                    if (!toSdr)
                    {
                        bool allowAi = !keepHdr && (hasQueue || TrueHdrCore.CanInterpolate(source));
                        ai.Enabled = allowAi;
                        if (!allowAi) ai.Checked = false;
                    }
                    bool useAi = !toSdr && ai.Checked && TrueHdrCore.CanInterpolate(source);
                    string processing = source.IsInterlaced ? UiText("反交错 · CUDA Bob 2×", "Deinterlace · CUDA Bob 2×") :
                        useAi ? UiText("插帧 · NVEncC AI 2×", "NVEncC AI 2×") : UiText("直接转换", "Direct conversion");
                    if (!toSdr && TrueHdrCore.HasEnhancement(enhancement))
                    {
                        int quality=TrueHdrCore.VsrQuality(enhancement,source);
                        processing = (source.IsInterlaced ? "Bob 2× · " : useAi ? "AI 2× · " : "") + (quality < 0 ? UiText("增强", "Enhance") : "VSR " + quality);
                    }
                    route.Text = processing + (keepHdr || enhancement.ConvertHdr && !toSdr ? " → HDR" : " → SDR");
                    string unavailable = source.IsInterlaced ? UiText("隔行素材自动使用 CUDA Bob 2×。", "Interlaced source uses CUDA Bob 2×.") :
                        UiText("AI 插帧要求逐行 8/10-bit 4:2:0 SDR，至少 640×360。", "AI interpolation requires progressive 8/10-bit 4:2:0 SDR, at least 640×360.");
                    tips.SetToolTip(route, !toSdr ? route.Text + Environment.NewLine + (ai.Enabled ? aiTip : unavailable) : route.Text);
                    tips.SetToolTip(ai, ai.Enabled ? aiTip : unavailable);
                    target.Enabled = !auto.Checked;
                    if (!auto.Checked) return;
                    string family = codec.SelectedIndex == 1 ? "AV1" : "HEVC";
                    var dimensions = toSdr ? new Size(source.Width,source.Height) : TrueHdrCore.OutputSize(enhancement, source);
                    target.Text = rate.SelectedIndex == 1 ? NvencRateControlCore.Recommend(family, motion.Checked, false) :
                        TrueHdrCore.Number(BitrateRecommendationCore.GetRecommendedBitrate(codec.SelectedIndex == 1 ? 0 : 1,
                            dimensions.Width, dimensions.Height, TrueHdrCore.OutputFps(source, useAi), motion.Checked));
                };
                rate.SelectedIndexChanged += delegate { if (!auto.Checked) target.Text = rate.SelectedIndex == 1 ?
                    NvencRateControlCore.Recommend(codec.SelectedIndex == 1 ? "AV1" : "HEVC", motion.Checked, false) : "12000"; updateRate(); };
                ai.CheckedChanged += delegate { updateRate(); };
                auto.CheckedChanged += delegate { updateRate(); };
                motion.CheckedChanged += delegate { updateRate(); };
                codec.SelectedIndexChanged += delegate { updateRate(); };
                updateRate();
                strength.Enabled = modeChoice.SelectedIndex >= 0 && modes[modeChoice.SelectedIndex] != "Off";
                sizeChoice.SelectedIndexChanged += delegate {
                    string current = modeChoice.SelectedIndex < 0 ? "Auto" : modes[modeChoice.SelectedIndex];
                    populateModes(current); updateRate();
                };
                modeChoice.SelectedIndexChanged += delegate { strength.Enabled = modeChoice.SelectedIndex >= 0 && modes[modeChoice.SelectedIndex] != "Off"; updateRate(); };
                strength.ValueChanged += delegate { strengthValue.Text = strength.Value + "%"; };
                casStrength.ValueChanged += delegate { casValue.Text = casStrength.Value + "%"; };
                cas.CheckedChanged += delegate { casStrength.Enabled = cas.Checked; updateRate(); };
                deband.CheckedChanged += delegate { updateRate(); };
                deblock.SelectedIndexChanged += delegate { deblockStrength.Enabled = deblock.SelectedIndex >= 2; updateRate(); };
                hdr.CheckedChanged += delegate { updateRate(); };

                ComboBox hdrPolicy = null;
                if (toSdr)
                {
                    hdrPolicy = CreateHdrPolicyCombo();
                    hdrPolicy.Location = new Point(139, 117);
                    hdrPolicy.Size = new Size(330, 26);
                    hdrPolicy.DropDownWidth = Math.Max(330, TextRenderer.MeasureText(hdrPolicy.Items[0].ToString(), hdrPolicy.Font).Width + 36);
                    var policyLabel = new ThemeLabel { Text = lang.T("advanced.hdr_policy"),
                        Location = new Point(16, 121), Size = new Size(121, 24) };
                    Action policyTip = delegate {
                        string text = hdrPolicy.SelectedItem.ToString() + "\n" +
                            UiText("确定：同步主编码流程的 HDR 输入处理。独立开始编码仍执行 HDR 转 SDR。",
                                "OK: apply HDR input handling to the main encoding workflow. Standalone Start encoding still converts HDR to SDR.");
                        tips.SetToolTip(hdrPolicy, text);
                        tips.SetToolTip(policyLabel, text);
                    };
                    hdrPolicy.SelectedIndexChanged += delegate { policyTip(); };
                    policyTip();
                    settings.Controls.AddRange(new Control[] { policyLabel, hdrPolicy });
                }
                var tone = new ThemeComboBox { Name = "TONE_MAP_ALGO", DropDownStyle = ComboBoxStyle.DropDownList,
                    Location = new Point(198, toSdr ? 155 : 125), Size = new Size(271, 26) };
                var toneValues = HdrToneSettings.Algorithms;
                var toneSliders = new TrackBar[toneValues.Length][];
                var tonePanels = new Panel[toneValues.Length];
                var sliders = new TrackBar[TrueHdrOptions.Names.Length];
                Func<string> algorithm = () => toneValues[tone.SelectedIndex];
                Func<string> toneOptions = () => HdrToneSettings.Serialize(algorithm(),
                    Array.ConvertAll(toneSliders[tone.SelectedIndex], slider => slider.Value));
                ThemeCheckBox cpuReference = null, nvencReference = null;
                string nvenc = NvencInterpolationCore.Exe(config.Get("NVENC_DIR"));
                if (toSdr)
                {
                    TrackBar splineSlope = null;
                    ThemeLabel splineSlopeLabel = null;
                    string slopeUnavailable = UiText("当前 FFmpeg 不支持斜率调节", "Spline slope unavailable in this FFmpeg");
                    cpuReference = new ThemeCheckBox { Name = "HDR_TO_SDR_CPU_REFERENCE",
                        Text = UiText("CPU Hable 参照", "CPU Hable reference"),
                        Location = new Point(16, 382), Size = new Size(196, 28) };
                    settings.Controls.Add(cpuReference);
                    tips.SetToolTip(cpuReference, UiText("左图使用 CPU Hable 默认参数，右图仍显示当前处理方式和参数。",
                        "Use default CPU Hable for the left image. The right image shows the current processing and settings."));
                    bool hasNvenc = File.Exists(nvenc);
                    nvencReference = new ThemeCheckBox { Name = "HDR_TO_SDR_NVENC_REFERENCE",
                        Text = UiText("NVEncC Hable 参照", "NVEncC Hable reference"),
                        Location = new Point(220, 382), Size = new Size(252, 28), Enabled = hasNvenc };
                    tips.SetToolTip(nvencReference, hasNvenc ?
                        UiText("左图使用 NVEncC vpp-colorspace 的默认 Hable。", "Use NVEncC vpp-colorspace with default Hable for the left image.") :
                        UiText("在 FGS 设置中指定 NVEncC64.exe 所在目录。", "Set the NVEncC64.exe directory in FGS settings."));
                    settings.Controls.Add(nvencReference);
                    settings.Controls.Add(new ThemeLabel { Location = new Point(16, 414), Size = new Size(455, 70),
                        Text = UiText(
                            "Hable：尽量保留亮部和暗部的细节，整体可能偏暗。NVEncC 的 Hable 曲线可指定 A–F 六个系数，此处参照使用默认值。\nMobius：尽量保留画面的亮度和对比度，可能损失部分高光细节。",
                            "Hable preserves highlight and shadow detail but can look darker. NVEncC supports coefficients A–F. This reference uses defaults.\nMobius preserves brightness and contrast but may lose some highlight detail.") });
                    ai.Visible = false;
                    route.Left = 128;
                    settings.Controls.Add(new ThemeLabel { Text = UiText("色调映射", "Tone mapping"),
                        Location = new Point(16, 159), Size = new Size(175, 24) });
                    tone.Items.AddRange(new object[] { lang.T("advanced.hable"), "Mobius", "Reinhard", "Gamma", "Linear", "Clip", "Vulkan Spline", "Vulkan BT.2390" });
                    settings.Controls.Add(tone);
                    for (int i = 0; i < toneValues.Length; i++)
                    {
                        var panel = new Panel { Location = new Point(16, 194), Size = new Size(470, 185), Visible = false };
                        tonePanels[i] = panel;
                        var fields = HdrToneSettings.For(toneValues[i]);
                        var initial = HdrToneSettings.Read(toneValues[i], config.Get(HdrToneSettings.Key(toneValues[i])));
                        toneSliders[i] = new TrackBar[fields.Length];
                        for (int row = 0; row < fields.Length; row++)
                        {
                            var field = fields[row];
                            int y = row * 34;
                            string caption = UiText(field.Chinese, field.English);
                            var slider = new ThemeTrackBar { AccessibleName = caption, AutoSize = false, TickStyle = TickStyle.None,
                                Minimum = field.Minimum, Maximum = field.Maximum, Value = initial[row],
                                Location = new Point(182, y), Size = new Size(192, 28) };
                            var value = new ThemeLabel { Text = field.Format(slider.Value), Location = new Point(380, y + 4), Size = new Size(53, 24) };
                            var resetField = new ThemeButton { Text = "↺", Location = new Point(439, y), Size = new Size(26, 26),
                                AccessibleName = UiText("重置 ", "Reset ") + caption };
                            tips.SetToolTip(resetField, resetField.AccessibleName + " (" + field.Format(field.Default) + ")");
                            resetField.Click += delegate { slider.Value = field.Default; };
                            slider.ValueChanged += delegate { value.Text = field.Format(slider.Value); };
                            toneSliders[i][row] = slider;
                            var fieldLabel = new ThemeLabel { Text = caption,
                                Location = new Point(0, y + 4), Size = new Size(180, 24) };
                            if (field.Option == SharedHdrPreprocessCore.SplineSlopeOption)
                            {
                                splineSlope = slider;
                                splineSlopeLabel = fieldLabel;
                            }
                            panel.Controls.AddRange(new Control[] { fieldLabel, slider, value, resetField });
                        }
                        settings.Controls.Add(panel);
                    }
                    tone.SelectedIndexChanged += delegate {
                        for (int i = 0; i < tonePanels.Length; i++) tonePanels[i].Visible = i == tone.SelectedIndex;
                        if (algorithm() == "spline" && splineSlope != null)
                        {
                            splineSlope.Enabled = SharedHdrPreprocessCore.SupportsSplineSlope(Path.Combine(config.Get("FFMPEG_DIR"), "ffmpeg.exe"));
                            splineSlopeLabel.Text = splineSlope.Enabled ? UiText("曲线斜率", "Spline slope tuning") : slopeUnavailable;
                            tips.SetToolTip(splineSlopeLabel, splineSlope.Enabled ? "" : slopeUnavailable);
                        }
                        cpuReference.Visible = nvencReference.Visible = algorithm() == "hable" || HdrToneSettings.RequiresVulkan(algorithm());
                    };
                    tone.SelectedIndex = Math.Max(0, Array.IndexOf(toneValues, config.Get("TONE_MAP_ALGO").ToLowerInvariant()));
                }
                string[] names = { UiText("对比度", "Contrast"), UiText("饱和度", "Saturation"),
                    UiText("中间调亮度", "Middle gray"), UiText("峰值亮度 (nit)", "Peak luminance (nit)") };
                for (int i = 0; !toSdr && i < sliders.Length; i++)
                {
                    int y = 216 + i * 28;
                    var label = new ThemeLabel { Text = names[i], Location = new Point(0, y + 4), Size = new Size(140, 25) };
                    var slider = new ThemeTrackBar { AccessibleName = names[i], Name = "TRUEHDR_" + TrueHdrOptions.Names[i],
                        AutoSize = false, TickStyle = TickStyle.None, Location = new Point(140, y), Size = new Size(265, 28),
                        Minimum = TrueHdrOptions.Minimums[i], Maximum = TrueHdrOptions.Maximums[i] };
                    slider.Value = Math.Max(slider.Minimum, Math.Min(slider.Maximum, options.Picture[i]));
                    var value = new ThemeLabel { Text = TrueHdrCore.Number(slider.Value), Location = new Point(410, y + 4), Size = new Size(55, 25) };
                    slider.ValueChanged += delegate { value.Text = TrueHdrCore.Number(slider.Value); };
                    sliders[i] = slider;
                    slider.Enabled = hdr.Checked;
                    hdr.CheckedChanged += delegate { slider.Enabled = hdr.Checked; };
                    picturePanel.Controls.AddRange(new Control[] { label, slider, value });
                }
                var preview = new ThemeCheckBox { Text = UiText("预览编码", "Preview encode"),
                    Name = "TRUEHDR_PREVIEW", Checked = chkEncodePreview.Checked,
                    Location = new Point(16, 493), Size = new Size(135, 26) };
                var start = new MaskedTextBox("00:00:00") { Text = txtPreviewStart.Text, TextMaskFormat = MaskFormat.IncludeLiterals,
                    Location = new Point(210, 493), Size = new Size(90, 26) };
                var seconds = new ThemeIntegerCombo(1, 86400, (int)numPreviewDuration.Value, new[] { 10, 30, 60, 120 }, false) {
                    Location = new Point(394, 493), Size = new Size(75, 26) };
                Action updatePreview = delegate { start.Enabled = seconds.Enabled = preview.Checked; };
                preview.CheckedChanged += delegate { updatePreview(); };
                updatePreview();
                if (toSdr) tips.SetToolTip(preview, UiText("短于截取时长的素材处理整段。起点越界时，该素材从片头截取。",
                    "Encode shorter sources in full. If the start is outside a source, clip from its beginning."));
                else tips.SetToolTip(preview, UiText("按关键帧定位后使用当前 TrueHDR 参数编码，实际起点和时长可能略有偏差。",
                    "Seek near a keyframe and encode using current TrueHDR settings. Start and duration may vary."));
                settings.Controls.AddRange(new Control[] { preview, start, seconds,
                    new ThemeLabel { Text = UiText("起始", "Start"), Location = new Point(154, 496), Size = new Size(53, 24) },
                    new ThemeLabel { Text = UiText("持续", "Length"), Location = new Point(327, 496), Size = new Size(65, 24) },
                    new ThemeLabel { Text = UiText("秒", "s"), Location = new Point(473, 496), Size = new Size(28, 24) } });
                var reset = new ThemeButton { Text = UiText("恢复画面默认值", "Reset picture"), Location = new Point(16, 533), Size = new Size(150, 31) };
                reset.Click += delegate {
                    if (toSdr)
                    {
                        var fields = HdrToneSettings.For(algorithm());
                        for (int i = 0; i < fields.Length; i++) toneSliders[tone.SelectedIndex][i].Value = fields[i].Default;
                    }
                    else
                    {
                        sizeChoice.SelectedIndex = 0; modeChoice.SelectedIndex = keepHdr ? Math.Max(0, modes.IndexOf("Off")) : 0; strength.Value = 100;
                        deband.Checked = cas.Checked = hdr.Checked = false; deblock.SelectedIndex = keepHdr ? 2 : 0; deblockStrength.SelectedIndex = 2; casStrength.Value = 25;
                        for (int i = 0; i < sliders.Length; i++) sliders[i].Value = TrueHdrOptions.Defaults[i];
                    }
                };
                var begin = new ThemeButton { Text = UiText("开始编码", "Start encoding"), Name = "TRUEHDR_START",
                    Location = new Point(244, 533), Size = new Size(114, 31) };
                var cancel = new ThemeButton { Text = lang.T("config.cancel"), Location = new Point(369, 533), Size = new Size(104, 31), DialogResult = DialogResult.Cancel };

                var editors = toSdr ? new EncoderOptionsEditor[0] : new[] { BuildEncoderOptions("HEVC", false, tips), BuildEncoderOptions("AV1", false, tips) };
                foreach (var editor in editors)
                {
                    editor.Surface.Location = new Point(0, 0);
                    editor.ValidateHardware = null; // NVEncC validates its own capabilities on initialization.
                    foreach (string key in editor.Fields.Keys)
                    {
                        string stored;
                        editor.SetValue(key, options.Advanced.TryGetValue(key, out stored) ? stored : config.GetDefault(key));
                        if (key.EndsWith("_SPATIAL_AQ", StringComparison.Ordinal) || key.EndsWith("_TEMPORAL_AQ", StringComparison.Ordinal))
                            editor.Fields[key].Enabled = true;
                    }
                    // This embedded editor is a fixed two-column layout, not the wider standalone editor.
                    // Remove right anchoring before resizing the reused surface, otherwise its controls
                    // can extend beyond the panel and trigger a horizontal scrollbar.
                    editor.Surface.SuspendLayout();
                    foreach (Control field in editor.Surface.Controls)
                        field.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                    editor.Surface.Width = 460;
                    foreach (Control field in editor.Surface.Controls)
                    {
                        if (field.Left == 190) { field.Left = 120; field.Width = 188; }
                        else if (field.Left == 470) { field.Left = 318; field.Width = field is CheckBox ? 140 : 65; }
                        else if (field.Left == 590) { field.Left = 390; field.Width = 60; }
                        else if (field.Left == 28) { field.Left = 12; field.Width = field.Top == 8 ? 290 : 104; }
                        var combo = field as ComboBox;
                        if (combo != null)
                        {
                            combo.DropDownWidth = combo.Width + 18;
                            combo.DropDown += delegate { combo.DropDownWidth = combo.Width + 18; };
                        }
                    }
                    editor.Surface.ResumeLayout(false);
                    advancedPanel.Controls.Add(editor.Surface);
                }
                Action showEditor = delegate { if (toSdr) return; editors[0].Surface.Visible = codec.SelectedIndex == 0; editors[1].Surface.Visible = codec.SelectedIndex == 1; };
                codec.SelectedIndexChanged += delegate { showEditor(); };
                showEditor();

                var live = new ThemeCheckBox { Name = "TRUEHDR_LIVE", Checked = true, Text = UiText("实时画面", "Live preview"),
                    Location = new Point(16, 581), Size = new Size(108, 28) };
                var screen = new OutputComparisonCanvas(toSdr ? UiText("源片 · 默认 Hable", "Source · default Hable") : UiText("原片", "Original"), toSdr ? "HDR → SDR" : UiText("增强", "Enhanced")) { Name = "TRUEHDR_LIVE_FRAME",
                    SampleAspect = CinematicCropGeometry.SampleAspect(source), LinkedZoom = !toSdr,
                    Location = new Point(12, 12), Size = new Size(800, 500) };
                double mediaLength;
                double.TryParse(source.Duration, NumberStyles.Float, CultureInfo.InvariantCulture, out mediaLength);
                var seek = new NativeSeekStrip { Location = new Point(12, 522), Width = 493,
                    Duration = Math.Max(0, mediaLength - 1), FrameStep=NativeSeekStrip.FrameInterval(source.AvgFrameRate), Enabled = mediaLength > 1 };
                var displayStatus = new ThemeLabel { Location = new Point(12, 557), Size = new Size(800, 36), AutoEllipsis = true };
                string[] previewInfo = null;
                string sourceDepth = TrueHdrCore.DownconvertsForAi(source) ? "10-bit" : MediaSummaryCore.FormatVideoBitDepth(source);
                displayStatus.Paint += delegate(object sender, PaintEventArgs e) {
                    if (previewInfo == null) return;
                    bool highlight = sourceDepth == "10-bit" && previewInfo[3] == "8-bit";
                    Color accent = selectedDarkTheme ? Color.Orange : Color.FromArgb(168, 79, 0);
                    const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
                    int x = 0;
                    int y = Math.Max(0, (displayStatus.Height - 2 * displayStatus.Font.Height) / 2);
                    Action<string, bool> draw = delegate(string value, bool depth) {
                        TextRenderer.DrawText(e.Graphics, value, displayStatus.Font, new Point(x, y),
                            highlight && depth ? accent : displayStatus.ForeColor, flags);
                        x += TextRenderer.MeasureText(e.Graphics, value, displayStatus.Font, Size.Empty, flags).Width;
                    };
                    draw(previewInfo[0], false);
                    if (sourceDepth != "8-bit" || previewInfo[3] != "8-bit")
                    {
                        draw(" · ", false);
                        draw(sourceDepth, true);
                    }
                    draw(previewInfo[1], false);
                    x = 0;
                    y += displayStatus.Font.Height;
                    draw("BT.2020 NCL · " + previewInfo[2], false);
                    draw(previewInfo[3], true);
                    draw(" · PQ → SDR · 203 nit", false);
                };
                var view = new ThemeComboBox { Location = new Point(513, 521), Size = new Size(150, 26),
                    DropDownStyle = ComboBoxStyle.DropDownList };
                view.Items.AddRange(new object[] { UiText("单张", "Single"), UiText("并排", "Side by side"), UiText("滑动比较", "Split") });
                view.SelectedIndex = toSdr ? 2 : 1;
                var zoom = new ThemeButton { Location = new Point(669, 521), Size = new Size(85, 26),
                    Text = UiText("适应窗口", "Fit") };
                var scale = new ThemeLabel { Location = new Point(758, 525), Size = new Size(54, 23) };
                Action scaleText = delegate {
                    scale.Text = screen.HasPair ? screen.DisplayPercent + "%" : "";
                    if (!toSdr) zoom.Text = screen.LinkedZoomed ? UiText("适应窗口", "Fit") : "1:1";
                };
                screen.ZoomChanged += delegate { scaleText(); };
                view.SelectedIndexChanged += delegate {
                    screen.ResetPan();
                    screen.SingleOutput = view.SelectedIndex == 0;
                    screen.SideBySide = view.SelectedIndex == 1;
                    screen.Invalidate();
                    scaleText();
                };
                Action toggleZoom = delegate {
                    if (!toSdr) { screen.ToggleLinkedZoom(); return; }
                    screen.ResetPan();
                    screen.ActualSize = !screen.ActualSize;
                    zoom.Text = screen.ActualSize ? "1:1" : UiText("适应窗口", "Fit");
                    screen.Invalidate();
                    scaleText();
                };
                zoom.Click += delegate { toggleZoom(); };
                screen.DoubleClick += delegate { toggleZoom(); };
                settings.Controls.Add(live);
                dlg.Controls.AddRange(new Control[] { screen, seek, displayStatus, view, zoom, scale });
                CancellationTokenSource render = null;
                var originalCache = new EnhancementOriginalCache();
                bool startAfterRender = false;
                bool trialOnly = false;
                int revision = 0;
                Action schedule = delegate {
                    revision++;
                    if (render != null) render.Cancel();
                    refresh.Stop();
                    if (live.Checked) refresh.Start();
                };
                refresh.Tick += async delegate {
                    refresh.Stop();
                    refresh.Interval = 250;
                    if (render != null) { refresh.Start(); return; }
                    int requested = revision;
                    var job = new CancellationTokenSource();
                    render = job;
                    var values = new int[sliders.Length];
                    if (!toSdr) for (int i = 0; i < values.Length; i++) values[i] = sliders[i].Value;
                    var enhancement = readEnhancement();
                    if (!toSdr) enhancement.Picture = values;
                    string selectedAlgorithm = toSdr ? algorithm() : null;
                    string tuning = toSdr ? toneOptions() : null;
                    bool usesHableReference = selectedAlgorithm == "hable" || HdrToneSettings.RequiresVulkan(selectedAlgorithm);
                    bool useCpuReference = usesHableReference && cpuReference.Checked;
                    string ffmpeg = Path.Combine(config.Get("FFMPEG_DIR"), "ffmpeg.exe");
                    string nvencForReference = usesHableReference && nvencReference.Checked ? nvenc : null;
                    double position = seek.Position;
                    previewInfo = null;
                    displayStatus.Text = UiText("正在刷新画面…", "Refreshing preview…");
                    var previewLog = new System.Text.StringBuilder();
                    Action<string> previewDiagnostic = line => previewLog.AppendLine(line);
                    try {
                        var image = await Task.Run(() => toSdr
                            ? HdrToSdrCore.RenderLiveFrame(ffmpeg, source, position, selectedAlgorithm, tuning, useCpuReference, nvencForReference, job.Token)
                            : enhancement.ConvertHdr && !TrueHdrCore.HasEnhancement(enhancement)
                                ? TrueHdrCore.RenderLiveFrame(nvenc, source, position, values, job.Token, previewDiagnostic)
                                : TrueHdrCore.RenderEnhancementFrame(nvenc, ffmpeg, source, position, enhancement, originalCache, job.Token, previewDiagnostic));
                        if (dlg.IsDisposed || requested != revision) { image.Item1.Dispose(); image.Item2.Dispose(); return; }
                        if (toSdr) screen.OriginalCaption = image.Item1.Tag + UiText(" · 默认", " · default");
                        screen.SetFrames(image.Item1, image.Item2);
                        scaleText();
                        if (toSdr)
                        {
                            displayStatus.Text = NativeSeekStrip.FormatPreciseTime(position) + " · " + image.Item2.Width + "×" +
                                image.Item2.Height + " · BT.709 SDR · " + image.Item2.Tag;
                            return;
                        }
                        if (!enhancement.ConvertHdr)
                        {
                            displayStatus.Text = NativeSeekStrip.FormatPreciseTime(position) + " · " + image.Item2.Width + "×" +
                                image.Item2.Height + " · SDR · " + image.Item2.Tag;
                            return;
                        }
                        string fps = TrueHdrCore.OutputFps(source).ToString("0.###", CultureInfo.InvariantCulture);
                        string output = (string)image.Item2.Tag;
                        int depthStart = output.LastIndexOf(' ') + 1;
                        previewInfo = new[] {
                            NativeSeekStrip.FormatPreciseTime(position) + " · " + image.Item2.Width + "×" + image.Item2.Height,
                            " · " + fps + " fps · SAR " + source.SampleAspectRatio,
                            output.Substring(0, depthStart), output.Substring(depthStart)
                        };
                        displayStatus.Text = "";
                        displayStatus.Invalidate();
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception error) {
                        if (!dlg.IsDisposed && requested == revision)
                        {
                            displayStatus.Text = UiText("实时预览失败", "Live preview failed") + ": " + error.Message.Split('\n')[0];
                            tips.SetToolTip(displayStatus, error.Message);
                            if (!toSdr) previewLog.AppendLine("[VideoEnhancement preview failed] " + error);
                        }
                    }
                    finally
                    {
                        if (!toSdr && !job.IsCancellationRequested && previewLog.Length > 0)
                            AppendDiagnosticLog(previewLog.ToString());
                        render = null;
                        job.Dispose();
                        if (startAfterRender && !dlg.IsDisposed && dlg.Visible)
                        {
                            startAfterRender = false;
                            settings.Enabled = true;
                            begin.PerformClick();
                        }
                    }
                };
                live.CheckedChanged += delegate {
                    view.Enabled = zoom.Enabled = live.Checked;
                    seek.Enabled = live.Checked && mediaLength > 1;
                    if (!live.Checked) { screen.SetFrames(null, null); previewInfo = null; displayStatus.Invalidate(); displayStatus.Text = ""; scaleText(); }
                    schedule();
                };
                seek.PositionChanged += delegate { schedule(); };
                if (toSdr)
                {
                    tone.SelectedIndexChanged += delegate { schedule(); };
                    cpuReference.CheckedChanged += delegate {
                        if (cpuReference.Checked) nvencReference.Checked = false;
                        schedule();
                    };
                    nvencReference.CheckedChanged += delegate {
                        if (nvencReference.Checked) cpuReference.Checked = false;
                        schedule();
                    };
                    foreach (var row in toneSliders)
                        foreach (var slider in row) slider.ValueChanged += delegate { schedule(); };
                }
                else
                {
                    foreach (TrackBar slider in sliders) slider.ValueChanged += delegate { schedule(); };
                    sizeChoice.SelectedIndexChanged += delegate { schedule(); };
                    modeChoice.SelectedIndexChanged += delegate { schedule(); };
                    strength.ValueChanged += delegate { schedule(); };
                    casStrength.ValueChanged += delegate { schedule(); };
                    cas.CheckedChanged += delegate { schedule(); };
                    deband.CheckedChanged += delegate { schedule(); };
                    deblock.SelectedIndexChanged += delegate { schedule(); };
                    deblockStrength.SelectedIndexChanged += delegate { schedule(); };
                    hdr.CheckedChanged += delegate { schedule(); };
                    var quick = new ThemeButton { Name="ENHANCE_TRIAL",Text=UiText("试压 10 秒","Trial 10 s"), Location = new Point(16, 533), Size = new Size(106, 31) };
                    reset.Left=128; reset.Width=110; reset.Text=UiText("重置画面","Reset");
                    settings.Controls.Add(quick);
                    quick.Click += delegate {
                        preview.Checked=true;
                        trialOnly=true;
                        var position=TimeSpan.FromSeconds(Math.Floor(seek.Position));
                        start.Text=string.Format(CultureInfo.InvariantCulture,"{0:00}:{1:00}:{2:00}",(int)position.TotalHours,position.Minutes,position.Seconds);
                        seconds.Value=10;
                        begin.PerformClick();
                    };
                }
                dlg.FormClosed += delegate {
                    startAfterRender = false;
                    revision++;
                    refresh.Stop();
                    if (render != null) render.Cancel();
                    screen.SetFrames(null, null);
                };

                Action updateStartLabel = delegate {
                    begin.Text = hasQueue ? (preview.Checked ? UiText("预览编码队列", "Preview queue") : UiText("开始队列", "Start queue")) :
                        UiText("开始编码", "Start encoding");
                };
                preview.CheckedChanged += delegate { updateStartLabel(); };
                updateStartLabel();
                if (toSdr && hasQueue) tips.SetToolTip(begin, UiText("队列中的 HDR 素材使用当前统一参数，跳过 SDR。",
                    "Apply these settings to pending HDR sources and skip SDR."));
                if (!toSdr && hasQueue) tips.SetToolTip(begin, UiText("队列使用当前增强配置；跳过不符合条件的 HDR，隔行素材使用 Bob。试压对每个待处理素材使用同一截取范围。",
                    "Queue uses these shared enhancement settings. Unsupported HDR inputs are skipped; interlaced sources are Bob-deinterlaced. The trial range applies to all pending sources."));

                begin.Click += delegate {
                    bool tracking = false;
                    try
                    {
                        if (preview.Checked && !seconds.ValidateInput()) return;
                        if (render != null) {
                            live.Checked = false;
                            startAfterRender = true;
                            settings.Enabled = false;
                            return;
                        }
                        options.PreviewStart = preview.Checked ? start.Text : null;
                        options.PreviewSeconds = preview.Checked ? (int)seconds.Value : 0;
                        options.Codec = codec.SelectedIndex == 1 ? "AV1" : "HEVC";
                        options.Preset = (string)preset.SelectedItem;
                        options.Cq = rate.SelectedIndex == 1;
                        options.Auto = auto.Checked;
                        options.HighMotion = motion.Checked;
                        options.AiInterpolation = !toSdr && ai.Checked;
                        options.Target = target.Text.Trim();
                        options.Mp4 = container.SelectedIndex == 1;
                        if (!toSdr)
                        {
                            var enhancement=readEnhancement();
                            options.ConvertHdr=enhancement.ConvertHdr; options.EnhanceMode=enhancement.EnhanceMode;
                            options.TargetHeight=enhancement.TargetHeight; options.VsrStrength=enhancement.VsrStrength;
                            options.Cas=enhancement.Cas; options.CasStrength=enhancement.CasStrength;
                            options.Deband=enhancement.Deband; options.Deblock=enhancement.Deblock; options.DeblockMode=enhancement.DeblockMode; options.DeblockStrength=enhancement.DeblockStrength;
                            for (int i = 0; i < sliders.Length; i++) options.Picture[i] = sliders[i].Value;
                            foreach (var setting in editors[codec.SelectedIndex].ReadValues()) options.Advanced[setting.Key] = setting.Value;
                        }
                        string selectedAlgorithm = toSdr ? algorithm() : null;
                        string tuning = toSdr ? toneOptions() : null;
                        config.Load();
                        bool batch = hasQueue && !trialOnly;
                        trialOnly=false;
                        var inputs = batch ? pending : new List<string> { source.PathValue };
                        var tasks = new List<BridgeTaskRequest>();
                        var skipped = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        var finalOutputs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (string input in inputs)
                        {
                            MediaProbeInfo media = source;
                            if (batch && !mediaProbeCache.TryGetValue(input, out media))
                                throw new InvalidOperationException(UiText("队列媒体信息未就绪：", "Queue media info is unavailable: ") + input);
                            var itemOptions = toSdr ? (HdrToSdrCore.Eligible(media) ? options : null) :
                                batch ? (media.IsHdr == keepHdr ? options.ForQueueItem(media) : null) : options;
                            if (itemOptions == null)
                            {
                                skipped[input] = toSdr && !media.IsHdr ? UiText("跳过 SDR", "Skipped SDR") : !toSdr && media.IsHdr ? UiText("跳过不符合条件的 HDR", "Skipped unsupported HDR") : UiText("跳过 · 素材不符合条件", "Skipped · unsupported source");
                                continue;
                            }
                            string output;
                            var request = toSdr
                                ? HdrToSdrCore.Prepare(config, input, media, itemOptions, selectedAlgorithm, tuning, out output)
                                : TrueHdrCore.Prepare(config, input, media, itemOptions, out output);
                            if (!finalOutputs.Add(Path.GetFullPath(output)))
                                throw new InvalidOperationException(UiText("队列输出路径重复：", "Duplicate queue output: ") + output);
                            tasks.Add(new BridgeTaskRequest { ExecutionRequest = request,
                                RecommendedOutputFps = TrueHdrCore.OutputFps(media, itemOptions.AiInterpolation) });
                        }
                        if (tasks.Count == 0)
                            throw new InvalidOperationException(toSdr
                                ? UiText("队列里没有符合条件的 HDR 素材。", "No eligible HDR sources in the queue.")
                                : UiText("队列里没有符合条件的 SDR 素材。", "No eligible SDR sources in the queue."));
                        Directory.CreateDirectory(Path.GetDirectoryName(settingsPath));
                        string temporary = settingsPath + "." + Guid.NewGuid().ToString("N");
                        try {
                            var persisted = serializer.Deserialize<TrueHdrOptions>(serializer.Serialize(options));
                            persisted.PreviewStart = null;
                            persisted.PreviewSeconds = 0;
                            File.WriteAllText(temporary, serializer.Serialize(persisted));
                            if (File.Exists(settingsPath)) File.Replace(temporary, settingsPath, null);
                            else File.Move(temporary, settingsPath);
                        }
                        finally { File.Delete(temporary); }

                        if (taskLog != null) taskLog.Dispose();
                        taskLog = new FullLogFileCore(appRoot, "Task", GetLogEntryLimit());
                        fullLogErrorReported = false;
                        BeginTimelinePreparation(tasks.Count);
                        AppendTaskLog("[Task log] " + taskLog.FilePath + Environment.NewLine);
                        string logLabel = toSdr ? "HDR-to-SDR" : "VideoEnhancement";
                        foreach (var skip in skipped) AppendTaskLog("[" + logLabel + " queue] " + skip.Value + " " + skip.Key + Environment.NewLine);
                        foreach (ListViewItem item in listFiles.Items)
                        {
                            string reason;
                            if (item.Tag is string && skipped.TryGetValue((string)item.Tag, out reason)) item.SubItems[2].Text = reason;
                        }
                        queueHistory = batch ? new QueueCompletionHistory(chkQueueHistory != null && chkQueueHistory.Checked) : null;
                        submittedQueueFiles.Clear();
                        foreach (var task in tasks)
                        {
                            string input = task.ExecutionRequest.InputFiles[0];
                            submittedQueueFiles.Add(input);
                            AppendTaskLog("[" + logLabel + " input] " + input + Environment.NewLine);
                        }
                        lock (queueClockSync) { queueClock.Restart(); queueClockStatus = ""; }
                        tracking = true;
                        if (batch)
                        {
                            bridgeTaskCoordinator.SkipFailedFiles = config.GetBool("QUEUE_SKIP_FAILED");
                            RegisterQueueHistory(tasks);
                            bridgeTaskCoordinator.StartQueue(tasks);
                        }
                        else bridgeTaskCoordinator.Start(tasks[0]);
                        dlg.DialogResult = DialogResult.OK;
                    }
                    catch (Exception error)
                    {
                        trialOnly=false;
                        if (!toSdr) AppendDiagnosticLog("[VideoEnhancement start failed] " + error + Environment.NewLine);
                        if (tracking && !bridgeTaskCoordinator.IsActive)
                            lock (queueClockSync) { queueClock.Stop(); }
                        FgsMessageBox.Show(dlg, error.Message, dlg.Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                };
                settings.Controls.AddRange(new Control[] { codec, preset, container, rate, target, auto, motion, reset, begin, cancel });
                if (toSdr)
                {
                    var confirm = new ThemeButton { Name = "HDR_TO_SDR_OK", Text = lang.T("advanced.ok"),
                        Location = new Point(174, 533), Size = new Size(78, 31) };
                    begin.Left = 258;
                    begin.Width = 111;
                    cancel.Left = 375;
                    cancel.Width = 98;
                    begin.Enabled = bridgeTaskCoordinator != null && !bridgeTaskCoordinator.IsActive;
                    confirm.Click += delegate {
                        try
                        {
                            var updates = new Dictionary<string, string> { { "HDR_POLICY", HdrPolicyValue(hdrPolicy) }, { "TONE_MAP_ALGO", algorithm() } };
                            for (int i = 0; i < toneValues.Length; i++)
                                updates[HdrToneSettings.Key(toneValues[i])] = HdrToneSettings.Serialize(toneValues[i],
                                    Array.ConvertAll(toneSliders[i], slider => slider.Value));
                            config.Save(updates);
                            UpdateHdrRouteStatus(GetSelectedMediaInfo());
                            dlg.DialogResult = DialogResult.OK;
                        }
                        catch (Exception error)
                        {
                            FgsMessageBox.Show(dlg, error.Message, dlg.Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                    };
                    settings.Controls.Add(confirm);
                }
                dlg.CancelButton = cancel;
                AttachThemeWindow(dlg);
                dlg.ResumeLayout(true);
                dlg.Shown += delegate { dlg.Refresh(); dlg.Opacity = 1; if (!toSdr) refresh.Interval = 1; schedule(); };
                dlg.ShowDialog(this);
            }
        }
    }
}
