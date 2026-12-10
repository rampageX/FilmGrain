using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace FilmGrainStudioPreview
{
    internal static class SetupPhase1
    {
        internal const string Version = "2";
        private static bool Exists(string path) { try { return File.Exists(path); } catch { return false; } }
        private static bool Ffmpeg(FgsConfig c) { return Exists(Path.Combine(c.Get("FFMPEG_DIR"), "ffmpeg.exe")) && Exists(Path.Combine(c.Get("FFMPEG_DIR"), "ffprobe.exe")); }
        private static bool Grav(FgsConfig c) { return Exists(c.Get("GRAV1SYNTH")); }
        private static string FfmpegOnPath()
        {
            string path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string item in path.Split(';'))
            {
                string dir = Environment.ExpandEnvironmentVariables(item.Trim().Trim('"'));
                try { if (Exists(Path.Combine(dir, "ffmpeg.exe")) && Exists(Path.Combine(dir, "ffprobe.exe"))) return dir; }
                catch { }
            }
            return "";
        }
        public static void ShowIfNeeded(Form owner, string root, FgsConfig c, bool test)
        {
            Show(owner, root, c, test, false);
        }
        // Caller has checked a captured configuration in the background and validated it on the UI thread.
        internal static void ShowAfterStartupCheck(Form owner, string root, FgsConfig c, bool test)
        {
            Show(owner, root, c, test, true);
        }
        public static void ShowForInterpolation(Form owner, string root, FgsConfig c, bool test)
        {
            Show(owner, root, c, test, true);
        }
        private static void Show(Form owner, string root, FgsConfig c, bool test, bool forced)
        {
            if (!forced && !test && c.Get("SETUP_VERSION") == Version && Ffmpeg(c) && Grav(c)) return;
            bool simulatedFf = test, simulatedGrav = test, simulatedSvp = test;
            using (Form form = new SettingsDialogForm(false))
            {
                form.Text = test ? "设置测试模式 - 首次运行设置" : "Film Grain Studio - 首次运行设置";
                form.Width = 1020; form.Height = 495; form.StartPosition = FormStartPosition.CenterParent;
                form.FormBorderStyle = FormBorderStyle.FixedDialog; form.MaximizeBox = false;
                Label header = new ThemeLabel { Left = 20, Top = 15, Width = 975, Height = 52, Text = test ? "测试模式：初次扫描模拟缺失。指定路径或刷新后进行真实验证。\r\n测试模式禁止安装；配置只保存在本次运行的临时 INI。" : "优先复用现有工具；下载的新工具放在 FGS\\_Dependencies。OpenSVPFlow 插帧可选。\r\n便携运行环境随完整发行包提供，无需安装 Python 或联网初始化。" };
                form.Controls.Add(header);
                Label ff = new ThemeLabel { Left = 20, Top = 78, Width = 460, Height = 44 };
                Label grav = new ThemeLabel { Left = 20, Top = 140, Width = 460, Height = 44 };
                Label svp = new ThemeLabel { Left = 20, Top = 203, Width = 460, Height = 55 };
                form.Controls.Add(ff); form.Controls.Add(grav); form.Controls.Add(svp);
                string ffLocal = Path.Combine(root, "_Dependencies", "FFmpeg");
                string gravLocal = Path.Combine(root, "_Dependencies", "Grav1synth", "grav1synth.exe");
                string svpRoot=Path.Combine(root,"_OpenSVPFlow");
                bool legacySvp=OpenSvpRuntimeCore.UsesLegacyMaintenance(svpRoot);
                Action refresh = delegate {
                    string pipe = OpenSvpRuntimeCore.Pipe(svpRoot);
                    if (!test && Exists(Path.Combine(ffLocal, "ffmpeg.exe")) && Exists(Path.Combine(ffLocal, "ffprobe.exe")) && (!Ffmpeg(c) || simulatedFf)) { c.SaveValue("FFMPEG_DIR", ffLocal); simulatedFf = false; }
                    if (!test && Exists(gravLocal) && (!Grav(c) || simulatedGrav)) { c.SaveValue("GRAV1SYNTH", gravLocal); simulatedGrav = false; }
                    bool svpReady=Exists(pipe) && Exists(Path.Combine(svpRoot,"Check_OpenSVPFlow.vpy")) && Exists(Path.Combine(svpRoot,"FilmGrain_OpenSVPFlow.vpy")) && Exists(Path.Combine(svpRoot,"Plugins","svpflow1_vs.dll")) && Exists(Path.Combine(svpRoot,"Plugins","svpflow2_vs.dll")) && (legacySvp || Exists(Path.Combine(svpRoot,"Runtime","runtime.json")));
                    if (svpReady) simulatedSvp = false;
                    ff.Text = "FFmpeg + ffprobe（必需）：" + (simulatedFf ? "模拟缺失" : Ffmpeg(c) ? "可用" : "缺失") + "\r\n" + c.Get("FFMPEG_DIR");
                    grav.Text = "grav1synth（AV1 颗粒）：" + (simulatedGrav ? "模拟缺失" : Grav(c) ? "可用" : "缺失") + "\r\n" + c.Get("GRAV1SYNTH");
                    svp.Text = "OpenSVPFlow（可选）：" + (simulatedSvp ? "模拟缺失" : svpReady ? "运行文件齐全；实际能力由硬件检测确认" : "运行文件缺失") + "\r\n" + (legacySvp ? "旧版虚拟环境；可选系统 Python。" : "便携 Runtime 随完整发行包分发；缺失请重新解压。");
                };
                string ffPath = FfmpegOnPath();
                string configuredProxy = c.Get("NETWORK_PROXY_MODE").Equals("CUSTOM", StringComparison.OrdinalIgnoreCase) ? c.Get("NETWORK_PROXY_URL") : "";
                if (configuredProxy.Length == 0) configuredProxy = Environment.GetEnvironmentVariable("FGS_SETUP_PROXY") ?? Environment.GetEnvironmentVariable("HTTPS_PROXY") ?? Environment.GetEnvironmentVariable("https_proxy") ?? "";
                Label proxyLabel = new ThemeLabel { Left = 20, Top = 312, Width = 470, Height = 22, Text = "FGS 网络代理（可选；留空使用系统设置）：" };
                TextBox proxyInput = new ThemeTextBox { Left = 500, Top = 308, Width = 470, Text = configuredProxy };
                CheckBox useSystemPython = new ThemeCheckBox { Left = 500, Top = 268, Width = 470, Height = 29, Text = "旧版：使用系统 Python（需 3.12+、能创建 venv）", Checked = false, Visible = legacySvp };
                form.Controls.Add(proxyLabel); form.Controls.Add(proxyInput); form.Controls.Add(useSystemPython);
                bool installing = false;
                Action<string> saveProxy = delegate(string value) {
                    string trimmed = (value ?? "").Trim();
                    string mode = String.IsNullOrWhiteSpace(trimmed) ? NetworkProxyCore.SystemMode : NetworkProxyCore.CustomMode;
                    string normalized = "", error = "";
                    if (mode == NetworkProxyCore.CustomMode && !NetworkProxyCore.TryValidateProxy(trimmed, out normalized, out error)) throw new InvalidDataException(error);
                    c.Save(new System.Collections.Generic.Dictionary<string, string> { { "NETWORK_PROXY_MODE", mode }, { "NETWORK_PROXY_URL", normalized } });
                    NetworkProxyCore.Apply(mode, normalized);
                };
                form.FormClosing += delegate(object sender, FormClosingEventArgs e) { if (installing) { e.Cancel = true; FgsMessageBox.Show(form, "请在工具窗口取消任务或等待安装结束。", "安装进行中"); } };
                Action<string> install = delegate(string tool) {
                    if (test) { FgsMessageBox.Show(form, "测试模式只验证界面和路径。真实安装请复制 FGS 目录后普通启动。", "设置测试模式"); return; }
                    if (installing) { FgsMessageBox.Show(form, "当前安装尚未结束。"); return; }
                    bool verifySvp = tool=="OpenSVPFlow" && !legacySvp;
                    if (!verifySvp && FgsMessageBox.Show(form, "将在当前 FGS 目录安装 " + tool + "。确认当前目录是测试副本？\r\n不会修改系统 PATH 或已有 Python。", "真实安装", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    string proxy = proxyInput.Text.Trim();
                    if(!verifySvp)try { saveProxy(proxy); } catch (Exception ex) { FgsMessageBox.Show(form, ex.Message); return; }
                    try {
                        installing=true;
                        header.Text=verifySvp?"正在离线校验 OpenSVPFlow 便携运行环境。":"正在使用原生 .NET 安装 "+tool+"，请查看工具窗口。取消后可保留已有安装与完整下载缓存。";
                        bool includeSystem=useSystemPython.Checked;
                        LibraryToolResult result=NativeLibraryToolDialog.Show(form,(verifySvp?"离线校验 · ":"依赖安装 · ")+tool,delegate(CancellationToken token,Action<string> log){
                            var core=new NativeSetupCore(root,includeSystem,token,log,
                                delegate(string url,string path,long limit,CancellationToken ct,Action<string> write){NativeSetupCore.Download(url,path,limit,proxy.Length>0?"CUSTOM":"SYSTEM",proxy,ct,write);},
                                delegate(string exe,System.Collections.Generic.IList<string> args,string cwd,System.Collections.Generic.IDictionary<string,string> env,CancellationToken ct,Action<string> write){
                                    var childEnv=env==null?new System.Collections.Generic.Dictionary<string,string>():new System.Collections.Generic.Dictionary<string,string>(env);
                                    childEnv["PYTHONUTF8"]="1";childEnv["PYTHONIOENCODING"]="utf-8";
                                    return NativeLibraryTools.RunProcessEnvironment(exe,args,cwd,childEnv,1200000,ct,write);
                                });
                            return core.Install(tool);
                        });
                        if(result.Success==1&&!result.Cancelled&&result.Failed==0) {
                            if(tool=="FFmpeg") {c.SaveValue("FFMPEG_DIR",ffLocal);simulatedFf=false;}
                            if(tool=="Grav1synth") {c.SaveValue("GRAV1SYNTH",gravLocal);simulatedGrav=false;}
                            if(tool=="OpenSVPFlow")simulatedSvp=false;
                            refresh();FgsMessageBox.Show(form,verifySvp?"OpenSVPFlow 便携环境离线校验通过。":tool+" 安装成功，路径已更新。请重新检测硬件能力。",verifySvp?"校验完成":"安装完成");
                        }else FgsMessageBox.Show(form,verifySvp?(result.Cancelled?"校验已取消，运行文件保持不变。":"校验未通过，请查看工具窗口错误。"):(result.Cancelled?"安装已取消；既有目录与完整缓存保留。":"安装未完成，请复制工具窗口中的错误；原配置路径保持。"),verifySvp?"校验结果":"安装结果");
                    }catch(Exception ex){FgsMessageBox.Show(form,ex.Message,verifySvp?"校验失败":"安装失败");}
                    finally{installing=false;header.Text="优先复用已有依赖；下载的新工具位于 _Dependencies。安装过程使用 .NET，不启动 PowerShell。";}

                };
                Button ffChoose = new ThemeButton { Left = 500, Top = 86, Width = 150, Text = "指定 FFmpeg 目录" };
                ffChoose.Click += delegate { using (FolderBrowserDialog dlg = new FolderBrowserDialog()) { if (dlg.ShowDialog(form) == DialogResult.OK) { simulatedFf = false; if (Exists(Path.Combine(dlg.SelectedPath, "ffmpeg.exe")) && Exists(Path.Combine(dlg.SelectedPath, "ffprobe.exe"))) c.SaveValue("FFMPEG_DIR", dlg.SelectedPath); else FgsMessageBox.Show(form, "须同时包含 ffmpeg.exe 和 ffprobe.exe。"); refresh(); } } };
                Button ffPathChoice = new ThemeButton { Left = 660, Top = 86, Width = 150, Text = ffPath.Length > 0 ? "使用 PATH 中的" : "PATH 未发现", Enabled = ffPath.Length > 0 };
                ffPathChoice.Click += delegate { if (ffPath.Length > 0) { c.SaveValue("FFMPEG_DIR", ffPath); simulatedFf = false; refresh(); } };
                Button ffInstall = new ThemeButton { Left = 820, Top = 86, Width = 150, Text = "下载并安装 Full" };
                ffInstall.Click += delegate { install("FFmpeg"); };
                Button gravChoose = new ThemeButton { Left = 500, Top = 148, Width = 150, Text = "指定 grav1synth" };
                gravChoose.Click += delegate { using (OpenFileDialog dlg = new OpenFileDialog { Filter = "grav1synth.exe|grav1synth.exe", CheckFileExists = true }) { if (dlg.ShowDialog(form) == DialogResult.OK) { simulatedGrav = false; if (string.Equals(Path.GetFileName(dlg.FileName), "grav1synth.exe", StringComparison.OrdinalIgnoreCase)) c.SaveValue("GRAV1SYNTH", dlg.FileName); refresh(); } } };
                Button gravInstall = new ThemeButton { Left = 820, Top = 148, Width = 150, Text = "下载并安装" };
                gravInstall.Click += delegate { install("Grav1synth"); };
                Button svpInstall = new ThemeButton { Left = 820, Top = 209, Width = 150, Text = legacySvp?"维护旧版插帧":"校验插帧环境" };
                svpInstall.Click += delegate { install("OpenSVPFlow"); };
                Button refreshButton = new ThemeButton { Left = 660, Top = 209, Width = 150, Text = "刷新检测" };
                refreshButton.Click += delegate { simulatedFf = false; simulatedGrav = false; simulatedSvp = false; refresh(); };
                Button done = new ThemeButton { Left = 675, Top = 382, Width = 145, Text = "保存并继续" };
                done.Click += delegate { if (installing) { FgsMessageBox.Show(form, "请等待安装结束。"); return; } try { saveProxy(proxyInput.Text); } catch (Exception ex) { FgsMessageBox.Show(form, ex.Message); return; } if (!Ffmpeg(c)) FgsMessageBox.Show(form, "FFmpeg / ffprobe 尚未就绪，编码功能暂不可用。"); else if (!test) c.SaveValue("SETUP_VERSION", Version); form.Close(); };
                Button later = new ThemeButton { Left = 830, Top = 382, Width = 140, Text = "稍后设置" };
                later.Click += delegate { form.Close(); };
                form.Controls.Add(ffChoose); form.Controls.Add(ffPathChoice); form.Controls.Add(ffInstall); form.Controls.Add(gravChoose); form.Controls.Add(gravInstall);
                form.Controls.Add(svpInstall); form.Controls.Add(refreshButton); form.Controls.Add(done); form.Controls.Add(later);
                refresh(); MainForm.AttachOwnedTheme(form, owner); ModalWindowGroup.Show(form,owner);
            }
        }
    }
}
