using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

// Reuse the R28 real UI audit protocol. No simulated device, probe, or renderer.
internal static class Av1PlatePreviewAudit {
    const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    const BindingFlags S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    static Type main; static Form form; static string report; static int naturalExpandFlag;
    static FieldInfo F(Type t,string n){var f=t.GetField(n,I);if(f==null)throw new MissingFieldException(t.FullName,n);return f;}
    static MethodInfo M(Type t,string n,int count,BindingFlags flags){foreach(var m in t.GetMethods(flags))if(m.Name==n&&m.GetParameters().Length==count)return m;throw new MissingMethodException(t.FullName,n);}
    static object Read(object o,string n){return F(o.GetType(),n).GetValue(o);}
    static object Call(string n,params object[] a){return M(main,n,a.Length,I).Invoke(form,a);}
    static void Require(bool ok,string why){if(!ok)throw new InvalidOperationException(why);}
    static void Note(string s){File.AppendAllText(report,s+Environment.NewLine,new UTF8Encoding(false));Console.WriteLine(s);}
    static string PlateHint(Control c){var label=c as Label;if(label!=null&&label.Visible&&label.Text.StartsWith("Plate "))return label.Text;foreach(Control child in c.Controls){string s=PlateHint(child);if(s.Length>0)return s;}return "";}
    static IDictionary<string,string> State(){object[] a={null};var state=(IDictionary<string,string>)M(main,"BuildBridgeEnvironment",1,I).Invoke(form,a);Require(state!=null,"GUI state: "+a[0]);return state;}
    static void Bind(Assembly asm){
        main=asm.GetType("FilmGrainStudioPreview.MainForm",true);
        foreach(string n in new[]{"startupInputs","hardwareCapsReady","hardwareCaps","gpuAdvancedPreviewBusy","gpuPreviewProcess","btnGpuAdvancedPreview","grpGrain","cmbGrainMode","cmbGrainPlate","grainPlateFiles","trackFilmGrainStrength","lblLutCompoundHint","fullLog"})F(main,n);
        foreach(string n in new[]{"GetSelectedMediaInfo","CaptureFileEditor","IsGrainEnabled","IsLutEffectEnabled","FilmBorderExpandPx","RequiredGrainCatalogReady","PlateGrainSelected","ParameterGrainSelected","CurrentGrainMode","UpdateLutUi","GetLutStrength"})M(main,n,0,I);
        M(main,"ApplyFileEditor",2,I);M(main,"TryExpandPreviewPlan",3,I);M(main,"BuildBridgeEnvironment",1,I);M(main,"EnsureCurrentGrainCatalog",1,I);
        Type ed=asm.GetType("FilmGrainStudioPreview.MainForm+FileEditorSettings",true);
        foreach(string n in new[]{"Config","Fields","Controls"})F(ed,n);
        Type expand=asm.GetType("FilmGrainStudioPreview.FilmBorderExpandCanvasCore",true);
        naturalExpandFlag=(int)expand.GetField("DefaultThickness",S).GetRawConstantValue();
        Require(naturalExpandFlag>0,"Natural expand flag");
        M(asm.GetType("FilmGrainStudioPreview.FgsConfig",true),"Save",1,I);
        M(asm.GetType("FilmGrainStudioPreview.NativeStartupCore",true),"Parse",2,S);
        M(asm.GetType("FilmGrainStudioPreview.NativeAv1Core",true),"PlateRejection",3,S);
        Type order=asm.GetType("FilmGrainStudioPreview.SvtGrainOrderCore",true);
        Require((int)M(order,"FromAv1",1,S).Invoke(null,new object[]{5})==1&&(int)M(order,"ToAv1",1,S).Invoke(null,new object[]{1})==5,"Plate cross-codec IDs");
        for(int i=0;i<5;i++)Require((int)M(order,"ToAv1",1,S).Invoke(null,new[]{M(order,"FromAv1",1,S).Invoke(null,new object[]{i})})==i,"Existing AV1 grain IDs");
    }
    [STAThread] static int Main(string[] args){
        if(args.Length==1&&(args[0]=="--hardware-gpu-identity"||args[0]=="--hardware-hevc-engines"||args[0]=="--hardware-nvenc-engines")){
            Assembly.LoadFrom(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"FilmGrain_Studio.exe")).EntryPoint.Invoke(null,new object[]{args});return Environment.ExitCode;
        }
        if(args.Length==2&&args[0]=="--check"){Bind(Assembly.LoadFrom(Path.GetFullPath(args[1])));Console.WriteLine("PASS AV1 Plate UI bindings (physical UI NOT_RUN)");return 0;}
        if(args.Length!=10)return 2;
        string route=args[7];
        bool expand=route=="hlg-sdr-expand", overlay=route=="pq-pc-overlay";
        bool crop=route=="sdr-crop-resize", still=route=="unknown-duration";
        if(!expand&&!overlay&&!crop&&!still)return 2;
        report=Path.GetFullPath(args[6]);int result=1;
        try{
            string root=AppDomain.CurrentDomain.BaseDirectory;
            var asm=Assembly.LoadFrom(Path.GetFullPath(args[0]));Bind(asm);
            Require(Path.GetFullPath(Path.GetDirectoryName(args[0])).TrimEnd('\\')==Path.GetFullPath(root).TrimEnd('\\'),"Candidate must be in isolated UI root");
            Require(File.Exists(Path.Combine(root,"FilmGrain_Config.default.ini"))&&Directory.Exists(Path.Combine(root,"Lang")),"Incomplete isolated UI root");
            Environment.SetEnvironmentVariable("FGS_GPU_PREVIEW_EXE",args[4]);
            Type ct=asm.GetType("FilmGrainStudioPreview.FgsConfig",true);
            object cfg=Activator.CreateInstance(ct,I,null,new object[]{root,null},null);
            M(ct,"Save",1,I).Invoke(cfg,new object[]{new Dictionary<string,string>{{"UI_THEME","DARK"},{"SETUP_VERSION","2"},{"FFMPEG_DIR",Path.GetDirectoryName(args[2])},{"GRAV1SYNTH",args[3]},{"GRAIN_ENABLED","true"},{"NVENC_DIR",Path.GetDirectoryName(args[8])},{"GRAIN_ROOT",Path.GetDirectoryName(args[9])},{"LUT_ROOT",Path.GetDirectoryName(args[5])}}});
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            form=(Form)Activator.CreateInstance(main,I,null,new object[]{false},null);
            object startup=M(asm.GetType("FilmGrainStudioPreview.NativeStartupCore",true),"Parse",2,S).Invoke(null,new object[]{new[]{args[1]},root});
            F(main,"startupInputs").SetValue(form,startup);
            var watch=Stopwatch.StartNew();int phase=0;bool childSeen=false,plateSelected=false;
            var timer=new Timer{Interval=200};
            timer.Tick+=delegate{
                try{
                    if(phase==0){
                        object media=Call("GetSelectedMediaInfo");if(media==null||!(bool)Read(form,"hardwareCapsReady")){Require(watch.Elapsed.TotalSeconds<180,"Real source probe/hardware initialization timed out");return;}
                        object caps=Read(form,"hardwareCaps");Require(caps!=null&&(bool)caps.GetType().GetProperty("Av1Available").GetValue(caps,null),"AV1 NVENC unavailable");
                        object editor=Call("CaptureFileEditor");
                        var config=(Dictionary<string,string>)Read(editor,"Config");var fields=(Dictionary<string,object>)Read(editor,"Fields");var controls=(Dictionary<string,string>)Read(editor,"Controls");
                        foreach(var kv in new Dictionary<string,string>{{"HDR_POLICY",expand?"SDR":"PRESERVE"},{"GPU_DECODE","false"},{"RESIZE_MODE",crop?"720":"OFF"},{"RESIZE_CROP_AFTER","false"},{"PRE_CROP_ENABLED",crop?"true":"false"},{"CINEMATIC_CROP_MARGINS","8,4,8,4"},{"PRE_BILATERAL_ENABLED","false"},{"FILM_BORDER_MODE",(expand||overlay)?"CLASSIC_WEAVE":"OFF"},{"FILM_BORDER_EXPAND_PX",expand?naturalExpandFlag.ToString(System.Globalization.CultureInfo.InvariantCulture):"0"},{"FILM_BORDER_AMP","1"},{"FILM_BORDER_SPEED","1"},{"FILM_BORDER_FREQUENCY","1"},{"LUT_PROCESSING_MODE",crop?"CPU":"GPU"},{"COLOR_GRADE",expand?"4,0,0,0,0,0,0,0,0,0,0,0":"0,0,0,0,0,0,0,0,0,0,0,0"},{"COLOR_CORRECTION_ENABLED","false"},{"GRAIN_ENABLED","true"}})config[kv.Key]=kv.Value;
                        fields["ordinaryGrainEnabled"]=true;fields["av1GrainModeIndex"]=5;fields["selectedGrainPlatePath"]=args[9];fields["scannedGrainStrengthPercent"]=80;fields["selectedLutPath"]=args[5];fields["selectedLutSource"]="Gallery";fields["colorCorrectionEnabled"]=false;
                        foreach(var kv in new Dictionary<string,string>{{"cmbCodec","0"},{"cmbFps","1"},{"chkInterpolation","0"},{"chkCinematic","0"},{"cmbFrameMode","1"},{"chkGrainEnabled","1"},{"chkLut","1"},{"trackLutStrength","75"}})controls[kv.Key]=kv.Value;
                        Call("ApplyFileEditor",editor,true);Call("EnsureCurrentGrainCatalog",false);
                        phase=1;watch.Restart();return;
                    }
                    if(phase==1){
                        Require(watch.Elapsed.TotalSeconds<90,"Plate catalog or GPU route hint did not become ready");
                        if(!(bool)Call("RequiredGrainCatalogReady"))return;
                        if(!plateSelected){
                            var list=(List<string>)Read(form,"grainPlateFiles");int idx=list.FindIndex(p=>String.Equals(p,args[9],StringComparison.OrdinalIgnoreCase));
                            Require(idx>=0,"Real selected Plate missing from catalog");
                            ((ComboBox)Read(form,"cmbGrainPlate")).SelectedIndex=idx;plateSelected=true;
                        }
                        string hint=PlateHint((Control)Read(form,"grpGrain"));

                        timer.Stop();
                        Require(((ComboBox)Read(form,"cmbGrainMode")).Items.Count==6&&(int)Call("CurrentGrainMode")==5&&(bool)Call("PlateGrainSelected")&&!(bool)Call("ParameterGrainSelected"),"Actual AV1 Plate mode classification");
                        var slider=(TrackBar)Read(form,"trackFilmGrainStrength");
                        Require(slider.Minimum==1&&slider.Maximum==100&&slider.Value==80,"Actual Plate strength slider");
                        Note("Plate hint="+hint);Note("Grain group="+((Control)Read(form,"grpGrain")).Text);
                        var state=State();
                        Require(state["FG_MODE"]=="AV1"&&state["FG_GRAIN_ENGINE"]=="PLATE"&&state["FG_GRAIN_PLATE_STRENGTH"]=="80"&&String.Equals(state["FG_HEVC_GRAIN_PATH"],args[9],StringComparison.OrdinalIgnoreCase)&&state["FG_LUT_STRENGTH"]=="75"&&state["FG_LUT_PROCESSING_MODE"]==(crop?"CPU":"GPU")&&state["FG_FILM_BORDER_MODE"]==((expand||overlay)?"CLASSIC_WEAVE":"OFF"),"Actual GUI state differs");
                        object media=Call("GetSelectedMediaInfo");object caps=Read(form,"hardwareCaps");
                        string rejected=(string)M(asm.GetType("FilmGrainStudioPreview.NativeAv1Core",true),"PlateRejection",3,S).Invoke(null,new[]{media,caps,state});
                        Require(still?rejected.Contains("finite source duration"):rejected.Length==0,"Production admission: "+rejected);
                        Call("UpdateLutUi");var lutHint=(Label)Read(form,"lblLutCompoundHint");
                        Note("LUT hint="+lutHint.Text+"; visible="+lutHint.Visible);
                        if(expand){object[] p={media,null,false};Require((bool)M(main,"TryExpandPreviewPlan",3,I).Invoke(form,p),"Real HDR Expand preview plan refused");Note("Picture="+Read(p[1],"Width")+"x"+Read(p[1],"Height"));}
                        Note("Source="+args[1]+"; signal="+Read(media,"ColorTransfer")+"/"+Read(media,"ColorRange"));
                        MessageBox.Show(form,route+": check first frame, color and any selected crop, grade or border. "+
                            (still?"The first frame has no timeline. Change grain, then close the window without applying.":
                             expand?"Seek to another frame, change the grain strength and click Apply.":
                             "Seek to another frame, change both grain and LUT strength and click Apply."),
                            "FGS AV1 Plate",MessageBoxButtons.OK,MessageBoxIcon.Information);
                        phase=2;watch.Restart();((Button)Read(form,"btnGpuAdvancedPreview")).PerformClick();timer.Start();return;
                    }
                    if(phase!=2)return;
                    Process child=(Process)Read(form,"gpuPreviewProcess");
                    if(child!=null&&!childSeen){
                        string a=child.StartInfo.Arguments;Note("Actual renderer command: "+child.StartInfo.FileName+" "+a);
                        Require(a.Contains("\"--plate\"")&&a.Contains("\"--grain-on\" \"1\"")&&
                            a.Contains("--film-expand-px")==expand&&a.Contains("--film-border-mode")== (expand||overlay)&&
                            a.Contains("\"--video\"")==!still&&a.Contains("--combined-grade")==expand&&
                            (!crop||a.Contains("crop="))&&(!overlay||a.Contains("\"--source-color\" \"pq-full\""))&&
                            (!expand||(a.Contains("--picture-filter")&&!a.Contains("--source-color"))),"Actual Plate renderer arguments");
                        childSeen=true;
                    }
                    if((bool)Read(form,"gpuAdvancedPreviewBusy")){Require(watch.Elapsed.TotalSeconds<600,"Preview UI timeout");return;}
                    timer.Stop();phase=3;
                    object full=Read(form,"fullLog");
                    string log;
                    using(var stream=new FileStream((string)full.GetType().GetProperty("FilePath",I).GetValue(full,null),FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                    using(var reader=new StreamReader(stream)) log=reader.ReadToEnd();
                    Note("Actual FGS log:\n"+log);
                    int seeks=0;foreach(string line in log.Split('\n'))if(line.Contains("[GPU Preview]")&&line.Contains("切换帧抽取"))seeks++;
                    var applied=State();int grain=int.Parse(applied["FG_GRAIN_PLATE_STRENGTH"]),lut=int.Parse(applied["FG_LUT_STRENGTH"]);
                    Note("SeekDecodeEvents="+seeks+"; AppliedGrain="+grain+"; AppliedLUT="+lut);
                    bool functional=childSeen&&applied["FG_GRAIN_ENGINE"]=="PLATE"&&applied["FG_GRAIN_ENABLED"]=="1"&&
                        (still?seeks==0&&grain==80&&lut==75&&!log.Contains("[GPU Preview] 已应用"):
                            seeks>=1&&grain!=80&&grain>0&&grain<=100&&
                            (expand?lut==75:lut!=75&&lut>0&&lut<=100)&&log.Contains("[GPU Preview] 已应用"));
                    bool okay=MessageBox.Show(form,"Did the preview first appear without white flash, and were color, Grain Plate, LUT, seeking and the selected border (if enabled) correct?","FGS AV1 Plate verification",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
                    Note("Visual="+(okay?"PASS":"FAIL"));Note("UI="+(okay&&functional?"PASS":"FAIL"));result=okay&&functional?0:1;form.Close();
                }catch(Exception ex){timer.Stop();Note("UI=FAIL\n"+ex);form.Close();}
            };
            form.Shown+=delegate{timer.Start();};Application.Run(form);timer.Dispose();
        }catch(Exception ex){Note("UI=FAIL\n"+ex);}
        return result;
    }
}
