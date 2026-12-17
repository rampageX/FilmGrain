using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

// Test-only driver. No simulated capability, frame producer, or renderer.
internal static class R16cLutUiAudit {
    const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    const BindingFlags S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    static Type main; static Form form; static string report;
    static FieldInfo F(Type t,string n){var f=t.GetField(n,I);if(f==null)throw new MissingFieldException(t.FullName,n);return f;}
    static MethodInfo M(Type t,string n,int count,BindingFlags flags){foreach(var m in t.GetMethods(flags))if(m.Name==n&&m.GetParameters().Length==count)return m;throw new MissingMethodException(t.FullName,n);}
    static object Read(object o,string n){return F(o.GetType(),n).GetValue(o);}
    static object Call(string n,params object[] a){return M(main,n,a.Length,I).Invoke(form,a);}
    static void Require(bool ok,string why){if(!ok)throw new InvalidOperationException(why);}
    static void Note(string s){File.AppendAllText(report,s+Environment.NewLine,new UTF8Encoding(false));Console.WriteLine(s);}
    static Type preview;
    static void Bind(Assembly asm){
        main=asm.GetType("FilmGrainStudioPreview.MainForm",true);
        preview=asm.GetType("FilmGrainStudioPreview.NativeLutStrengthPreviewForm",true);
        foreach(string n in new[]{"startupInputs","hardwareCapsReady","hardwareCaps","log"})F(main,n);
        foreach(string n in new[]{"GetSelectedMediaInfo","CaptureFileEditor","IsGrainEnabled","IsLutEffectEnabled","OpenLutStrengthPreview"})M(main,n,0,I);
        M(main,"ApplyFileEditor",2,I);
        foreach(string n in new[]{"normalizedLut","rendered","original","running","generation","desiredPosition","status","apply","time","render"})F(preview,n);
        Type ed=asm.GetType("FilmGrainStudioPreview.MainForm+FileEditorSettings",true);
        foreach(string n in new[]{"Config","Fields","Controls"})F(ed,n);
        M(asm.GetType("FilmGrainStudioPreview.FgsConfig",true),"Save",1,I);
        M(asm.GetType("FilmGrainStudioPreview.NativeStartupCore",true),"Parse",2,S);
    }
    [STAThread] static int Main(string[] args){
        if(args.Length==1&&(args[0]=="--hardware-gpu-identity"||args[0]=="--hardware-hevc-engines"||args[0]=="--hardware-nvenc-engines")){
            Assembly.LoadFrom(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"FilmGrain_Studio.exe")).EntryPoint.Invoke(null,new object[]{args});return Environment.ExitCode;
        }
        if(args.Length==2&&args[0]=="--check"){
            Bind(Assembly.LoadFrom(Path.GetFullPath(args[1])));Console.WriteLine("PASS R16c real UI bindings (GPU/UI NOT_RUN)");return 0;
        }
        if(args.Length!=6)return 2;
        report=Path.GetFullPath(args[5]);int result=1;
        try{
            string root=AppDomain.CurrentDomain.BaseDirectory;
            var asm=Assembly.LoadFrom(Path.GetFullPath(args[0]));Bind(asm);
            Require(Path.GetFullPath(Path.GetDirectoryName(args[0])).TrimEnd('\\')==Path.GetFullPath(root).TrimEnd('\\'),"Candidate must be inside isolated UI root");
            Require(File.Exists(Path.Combine(root,"FilmGrain_Config.default.ini"))&&Directory.Exists(Path.Combine(root,"Lang")),"Incomplete isolated UI root");
            Type ct=asm.GetType("FilmGrainStudioPreview.FgsConfig",true);
            object cfg=Activator.CreateInstance(ct,I,null,new object[]{root,null},null);
            M(ct,"Save",1,I).Invoke(cfg,new object[]{new Dictionary<string,string>{{"UI_THEME","DARK"},{"SETUP_VERSION","2"},{"FFMPEG_DIR",Path.GetDirectoryName(args[2])},{"GRAV1SYNTH",args[3]},{"GRAIN_ENABLED","false"}}});
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            form=(Form)Activator.CreateInstance(main,I,null,new object[]{false},null);
            object startup=M(asm.GetType("FilmGrainStudioPreview.NativeStartupCore",true),"Parse",2,S).Invoke(null,new object[]{new[]{args[1]},root});
            F(main,"startupInputs").SetValue(form,startup);
            var watch=Stopwatch.StartNew();int phase=0,last=-1;bool seen=false,visualAccepted=false,secondRequested=false;string failure="";
            var positions=new HashSet<double>();
            var timer=new Timer{Interval=200};
            timer.Tick+=delegate{
                try{
                    if(phase==0){
                        object media=Call("GetSelectedMediaInfo");
                        if(media==null||!(bool)Read(form,"hardwareCapsReady")){Require(watch.Elapsed.TotalSeconds<180,"Real source probe/hardware initialization timeout");return;}
                        timer.Stop();
                        object editor=Call("CaptureFileEditor");
                        var config=(Dictionary<string,string>)Read(editor,"Config");var fields=(Dictionary<string,object>)Read(editor,"Fields");var controls=(Dictionary<string,string>)Read(editor,"Controls");
                        foreach(var kv in new Dictionary<string,string>{{"HDR_POLICY","AUTO"},{"RESIZE_MODE","OFF"},{"PRE_CROP_ENABLED","false"},{"FILM_BORDER_MODE","OFF"},{"FILM_BORDER_EXPAND_PX","0"},{"LUT_PROCESSING_MODE","GPU"},{"COLOR_GRADE","0,0,0,0,0,0,0,0,0,0,0,0"},{"COLOR_CORRECTION_ENABLED","false"},{"GRAIN_ENABLED","false"}})config[kv.Key]=kv.Value;
                        fields["ordinaryGrainEnabled"]=false;fields["selectedLutPath"]=args[4];fields["selectedLutSource"]="Gallery";fields["colorCorrectionEnabled"]=false;
                        foreach(var kv in new Dictionary<string,string>{{"cmbCodec","1"},{"chkInterpolation","0"},{"chkCinematic","0"},{"chkGrainEnabled","0"},{"chkLut","1"},{"trackLutStrength","75"}})controls[kv.Key]=kv.Value;
                        Call("ApplyFileEditor",editor,true);
                        Require(!(bool)Call("IsGrainEnabled")&&(bool)Call("IsLutEffectEnabled"),"Real editor settings differ");
                        Note("Source="+args[1]+"; matrix="+Read(media,"ColorSpace")+"; range="+Read(media,"ColorRange"));
                        MessageBox.Show(form,"Two four-strength previews will be rendered automatically. Inspect colors and black/white levels. Confirm each completed preview with Yes or No; do not close the preview window or click Apply.","FGS R16c UI",MessageBoxButtons.OK,MessageBoxIcon.Information);
                        phase=1;watch.Restart();timer.Start();Call("OpenLutStrengthPreview");timer.Stop();phase=2;
                        Require(failure==""&&seen&&positions.Count>=2&&visualAccepted,"Actual four-strength GPU preview/seek or visual confirmation not observed: "+failure);
                        Note("PASS R16c actual GPU Normalized four-strength UI");result=0;
                        form.Close();return;
                    }
                    if(phase!=1)return;
                    Require(watch.Elapsed.TotalSeconds<420,"LUT preview timeout");
                    foreach(Form child in Application.OpenForms){
                        if(child.GetType()!=preview)continue;
                        seen=true;Require((bool)Read(child,"normalizedLut"),"Real MainForm selected non-GPU LUT preview");
                        var status=(Label)Read(child,"status");
                        if(!(bool)Read(child,"running")&&status.Text.Contains("GPU Normalized")&&((System.Collections.IList)Read(child,"rendered")).Count==4&&Read(child,"original")!=null){
                            int gen=(int)Read(child,"generation");
                            if(gen!=last){
                                last=gen;double pos=(double)Read(child,"desiredPosition");
                                Require(positions.Add(pos),"Distinct preview position required");
                                Note("RenderGeneration="+gen+"; position="+pos+"; "+status.Text);
                                timer.Stop();
                                bool accepted=MessageBox.Show(child,secondRequested?
                                    "Second four-strength preview: are all four images, colors and black/white levels correct?" :
                                    "First four-strength preview: are all four images, colors, black/white levels and first appearance correct?",
                                    "FGS R16c UI",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
                                Note("VisualGeneration="+gen+"; "+(accepted?"PASS":"FAIL"));
                                if(!accepted){failure="Visual rejected";child.Close();return;}
                                if(secondRequested){visualAccepted=true;child.Close();return;}
                                secondRequested=true;
                                // Real UI control: set a distinct time and click the actual Render button.
                                string target=pos>=1.0?"00:00:00":"00:00:02";
                                ((TextBox)Read(child,"time")).Text=target;
                                ((Button)Read(child,"render")).PerformClick();
                                Require((int)Read(child,"generation")>gen,"Real render button did not start another generation");
                                Note("RequestedSecondPosition="+target);timer.Start();
                                return;
                            }
                        }
                    }
                }catch(Exception ex){failure=ex.ToString();Note("UI=FAIL "+failure);timer.Stop();var children=new List<Form>();foreach(Form child in Application.OpenForms)if(child!=form)children.Add(child);foreach(Form child in children)child.Close();form.Close();}
            };
            form.Shown+=delegate{timer.Start();};Application.Run(form);timer.Dispose();
        }catch(Exception ex){Note("UI=FAIL "+ex);}
        return result;
    }
}
