using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

// Test-only driver. No simulated capability, frame producer, or renderer.
internal static class R13cPreviewAudit {
    const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    const BindingFlags S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    static Type main; static Form form; static string report;
    static FieldInfo F(Type t,string n){var f=t.GetField(n,I);if(f==null)throw new MissingFieldException(t.FullName,n);return f;}
    static MethodInfo M(Type t,string n,int count,BindingFlags flags){foreach(var m in t.GetMethods(flags))if(m.Name==n&&m.GetParameters().Length==count)return m;throw new MissingMethodException(t.FullName,n);}
    static object Read(object o,string n){return F(o.GetType(),n).GetValue(o);}
    static object Call(string n,params object[] a){return M(main,n,a.Length,I).Invoke(form,a);}
    static void Require(bool ok,string why){if(!ok)throw new InvalidOperationException(why);}
    static void Note(string s){File.AppendAllText(report,s+Environment.NewLine,new UTF8Encoding(false));Console.WriteLine(s);}
    static bool WeaveArg(string a){return a.Contains("\"--film-weave\" \"1\"");}
    static void Bind(Assembly asm){
        main=asm.GetType("FilmGrainStudioPreview.MainForm",true);
        foreach(string n in new[]{"startupInputs","hardwareCapsReady","hardwareCaps","gpuAdvancedPreviewBusy","gpuPreviewProcess","log","btnGpuAdvancedPreview"})F(main,n);
        foreach(string n in new[]{"GetSelectedMediaInfo","CaptureFileEditor","IsGrainEnabled","IsLutEffectEnabled","FilmBorderExpandPx"})M(main,n,0,I);
        M(main,"ApplyFileEditor",2,I);M(main,"TryExpandPreviewPlan",3,I);
        Type ed=asm.GetType("FilmGrainStudioPreview.MainForm+FileEditorSettings",true);
        foreach(string n in new[]{"Config","Fields","Controls"})F(ed,n);
        Type config=asm.GetType("FilmGrainStudioPreview.FgsConfig",true);M(config,"Save",1,I);
        M(asm.GetType("FilmGrainStudioPreview.NativeStartupCore",true),"Parse",2,S);
        var join=M(asm.GetType("FilmGrainStudioPreview.SharedFrucCore",true),"JoinArguments",1,S);
        Require(WeaveArg((string)join.Invoke(null,new object[]{new[]{"--film-weave","1"}}))&&!WeaveArg((string)join.Invoke(null,new object[]{new[]{"--film-weave","0"}})),"Production command quoting contract");
    }
    [STAThread] static int Main(string[] args){
        if(args.Length==1&&(args[0]=="--hardware-gpu-identity"||args[0]=="--hardware-hevc-engines"||args[0]=="--hardware-nvenc-engines")){
            // Application.ExecutablePath is this test driver; delegate the real detector protocol to the matching production assembly.
            Assembly.LoadFrom(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"FilmGrain_Studio.exe")).EntryPoint.Invoke(null,new object[]{args});return Environment.ExitCode;
        }
        if(args.Length==2&&args[0]=="--check"){
            Bind(Assembly.LoadFrom(Path.GetFullPath(args[1])));Console.WriteLine("PASS R13c real UI bindings (GPU/UI NOT_RUN)");return 0;
        }
        if(args.Length!=7)return 2;
        report=Path.GetFullPath(args[6]);int result=1;
        try{
            string root=AppDomain.CurrentDomain.BaseDirectory;
            var asm=Assembly.LoadFrom(Path.GetFullPath(args[0]));Bind(asm);
            Require(Path.GetFullPath(Path.GetDirectoryName(args[0])).TrimEnd('\\')==Path.GetFullPath(root).TrimEnd('\\'),"Candidate must be inside isolated UI root");
            Require(File.Exists(Path.Combine(root,"FilmGrain_Config.default.ini"))&&Directory.Exists(Path.Combine(root,"Lang")),"Incomplete isolated UI root");
            Environment.SetEnvironmentVariable("FGS_GPU_PREVIEW_EXE",args[4]);
            Type ct=asm.GetType("FilmGrainStudioPreview.FgsConfig",true);
            object cfg=Activator.CreateInstance(ct,I,null,new object[]{root,null},null);
            M(ct,"Save",1,I).Invoke(cfg,new object[]{new Dictionary<string,string>{{"UI_THEME","DARK"},{"SETUP_VERSION","2"},{"FFMPEG_DIR",Path.GetDirectoryName(args[2])},{"GRAV1SYNTH",args[3]},{"GRAIN_ENABLED","false"}}});
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            form=(Form)Activator.CreateInstance(main,I,null,new object[]{false},null);
            object startup=M(asm.GetType("FilmGrainStudioPreview.NativeStartupCore",true),"Parse",2,S).Invoke(null,new object[]{new[]{args[1]},root});
            F(main,"startupInputs").SetValue(form,startup);
            var watch=Stopwatch.StartNew();int phase=0;bool childSeen=false;string expectedFilter="";
            var timer=new Timer{Interval=200};
            timer.Tick+=delegate{
                try{
                    if(phase==0){
                        object media=Call("GetSelectedMediaInfo");if(media==null||!(bool)Read(form,"hardwareCapsReady")){
                            Require(watch.Elapsed.TotalSeconds<180,"Real source probe/hardware initialization timed out");return;}
                        timer.Stop();
                        object caps=Read(form,"hardwareCaps");Require(caps!=null&&(bool)caps.GetType().GetProperty("HevcAvailable").GetValue(caps,null),"HEVC NVENC unavailable");
                        object editor=Call("CaptureFileEditor");
                        var config=(Dictionary<string,string>)Read(editor,"Config");var fields=(Dictionary<string,object>)Read(editor,"Fields");var controls=(Dictionary<string,string>)Read(editor,"Controls");
                        foreach(var kv in new Dictionary<string,string>{{"HDR_POLICY","SDR"},{"TONE_MAP_ALGO","hable"},{"RESIZE_MODE","720"},{"RESIZE_ALGORITHM","LANCZOS"},{"RESIZE_CROP_AFTER","true"},{"RESIZE_CROP_MARGINS","8,12,8,12"},{"PRE_CROP_ENABLED","true"},{"PRE_CROP_MODE","CROP"},{"FILM_BORDER_MODE","CLASSIC_WEAVE"},{"FILM_BORDER_EXPAND_PX","48"},{"FILM_BORDER_AMP","1"},{"FILM_BORDER_SPEED","1"},{"FILM_BORDER_FREQUENCY","1"},{"LUT_PROCESSING_MODE","CPU"},{"COLOR_GRADE","4,0,0,0,0,0,0,0,0,0,0,0"},{"COLOR_CORRECTION_ENABLED","true"},{"GRAIN_ENABLED","false"}})config[kv.Key]=kv.Value;
                        fields["ordinaryGrainEnabled"]=false;fields["selectedLutPath"]=args[5];fields["selectedLutSource"]="Gallery";fields["colorCorrectionEnabled"]=true;
                        foreach(var kv in new Dictionary<string,string>{{"cmbCodec","1"},{"chkInterpolation","0"},{"chkCinematic","0"},{"cmbFrameMode","1"},{"chkGrainEnabled","0"},{"chkLut","1"},{"trackLutStrength","75"}})controls[kv.Key]=kv.Value;
                        Call("ApplyFileEditor",editor,true);
                        Require(!(bool)Call("IsGrainEnabled")&&(bool)Call("IsLutEffectEnabled")&&(int)Call("FilmBorderExpandPx")>0,"Real editor setup differs");
                        object[] planArgs={media,null,false};Require((bool)M(main,"TryExpandPreviewPlan",3,I).Invoke(form,planArgs),"Real Expand preview plan refused");
                        object plan=planArgs[1];expectedFilter=(string)Read(plan,"Filter");
                        Require(expectedFilter.Contains("libplacebo=w=")&&expectedFilter.Contains("crop="),"Resize/Crop is missing in real preview plan");
                        Note("Picture="+Read(plan,"Width")+"x"+Read(plan,"Height")+"; filter="+expectedFilter);
                        Note("Source="+args[1]+"; signal="+Read(media,"ColorTransfer")+"/"+Read(media,"ColorRange"));
                        MessageBox.Show(form,"R13c UI only: watch the first appearance for white flash. Check initial picture, color, black/white levels and outer border. Seek to two different times, check the picture updates, then close the preview (Cancel). No encoding is needed.","FGS R13c",MessageBoxButtons.OK,MessageBoxIcon.Information);
                        phase=1;watch.Restart();((Button)Read(form,"btnGpuAdvancedPreview")).PerformClick();timer.Start();return;
                    }
                    if(phase!=1)return;
                    Process child=(Process)Read(form,"gpuPreviewProcess");
                    if(child!=null&&!childSeen){
                        string a=child.StartInfo.Arguments;Note("Actual native renderer command: "+child.StartInfo.FileName+" "+a);
                        Require(a.Contains("--film-expand-px")&&WeaveArg(a)&&a.Contains("--picture-filter")&&a.Contains(expectedFilter)&&a.Contains("setparams=range=tv:color_primaries=bt709:color_trc=bt709:colorspace=bt709"),"Real renderer argument contract differs");childSeen=true;
                    }
                    if((bool)Read(form,"gpuAdvancedPreviewBusy")){Require(watch.Elapsed.TotalSeconds<600,"Preview UI timeout");return;}
                    timer.Stop();phase=2;
                    string log=((TextBox)Read(form,"log")).Text;Note("Actual FGS log:\n"+log);
                    Require(childSeen,"Real native renderer was not observed");
                    int seeks=0;foreach(string line in log.Split('\n'))if(line.Contains("[GPU Preview]")&&line.Contains("切换帧抽取"))seeks++;
                    Note("SeekDecodeEvents="+seeks);Require(seeks>=2,"Two real seek decode events required");
                    bool okay=MessageBox.Show(form,"Did the first frame appear without white flash, and did BOTH seeks update correctly with normal color, black/white levels and correct expanded geometry?", "FGS R13c UI verification",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
                    Note("Visual="+(okay?"PASS":"FAIL"));Note("UI="+(okay?"PASS":"FAIL"));result=okay?0:1;form.Close();
                }catch(Exception ex){timer.Stop();Note("UI=FAIL\n"+ex);form.Close();}
            };
            form.Shown+=delegate{timer.Start();};Application.Run(form);timer.Dispose();
        }catch(Exception ex){Note("UI=FAIL\n"+ex);}
        return result;
    }
}
