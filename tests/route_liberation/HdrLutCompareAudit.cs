using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

// Test-only driver. No simulated capability, frame producer, or renderer.
internal static class HdrLutCompareAudit {
    const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    const BindingFlags S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    static Type main; static Form form; static string report; static int naturalExpandFlag;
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
        M(main,"BuildBridgeEnvironment",1,I);M(main,"UpdateLutUi",0,I);M(main,"OpenLutStrengthPreview",0,I);
        F(main,"trackLutStrength");
        Type preview=asm.GetType("FilmGrainStudioPreview.NativeLutStrengthPreviewForm",true);
        foreach(string name in new[]{"normalizedLut","preserveHdr","running","generation","rendered","original","status","time","apply","desiredPosition"})F(preview,name);
        M(preview,"RequestRender",0,I);
        var mediaType=asm.GetType("FilmGrainStudioPreview.MediaProbeInfo",true);
        foreach(string transfer in new[]{"smpte2084","arib-std-b67"})foreach(string range in new[]{"tv","pc"}){
            object media=Activator.CreateInstance(mediaType,true);
            F(mediaType,"ColorTransfer").SetValue(media,transfer);F(mediaType,"ColorRange").SetValue(media,range);
            F(mediaType,"ColorPrimaries").SetValue(media,"bt2020");F(mediaType,"ColorSpace").SetValue(media,"bt2020nc");
            var sample=(List<string>)M(preview,"NormalizedPreserveSampleArguments",4,S).Invoke(null,new object[]{"input.mkv",media,1d,"sample.mkv"});
            Require(sample[sample.IndexOf("-color_range")+1]==range&&sample[sample.IndexOf("-color_trc")+1]==transfer&&
                sample[sample.IndexOf("-vf")+1].Contains("format=yuv420p10le")&&!sample[sample.IndexOf("-vf")+1].Contains("scale="),"HDR sample signal contract");
            var effect=(List<string>)M(preview,"NormalizedPreserveFrameArguments",6,S).Invoke(null,new object[]{"sample.mkv","strength75.cube",media,"hable","","effect.png"});
            var original=(List<string>)M(preview,"NormalizedPreserveFrameArguments",6,S).Invoke(null,new object[]{"sample.mkv","",media,"hable","","original.png"});
            string g=effect[effect.IndexOf("-vf")+1],o=original[original.IndexOf("-vf")+1];
            string core=(string)M(asm.GetType("FilmGrainStudioPreview.G04cLutCore",true),"NormalizedHdrFilter",3,S).Invoke(null,new object[]{"strength75.cube",transfer,range});
            Require(g.StartsWith(core+",hwdownload,format=p010le,",StringComparison.Ordinal)&&g.IndexOf("lut_type=normalized")<g.IndexOf("tonemap=tonemap")&&
                g.EndsWith(o.Substring("format=p010le".Length),StringComparison.Ordinal)&&!o.Contains("lut_type=")&&
                effect[effect.IndexOf("-init_hw_device")+1].Contains("NVIDIA")&&!original.Contains("-init_hw_device"),"HDR LUT-before-display/shared display contract");
        }
        F(main,"lblLutCompoundHint");F(main,"fullLog");
        Type expand=asm.GetType("FilmGrainStudioPreview.FilmBorderExpandCanvasCore",true);
        naturalExpandFlag=(int)expand.GetField("DefaultThickness",S).GetRawConstantValue();
        object[] thicknessArgs={naturalExpandFlag.ToString(System.Globalization.CultureInfo.InvariantCulture),0};
        Require(naturalExpandFlag>0&&(bool)M(expand,"TryParseThickness",2,S).Invoke(null,thicknessArgs)&&(int)thicknessArgs[1]==naturalExpandFlag,"Production natural Expand enable flag contract");
        Type ed=asm.GetType("FilmGrainStudioPreview.MainForm+FileEditorSettings",true);
        foreach(string n in new[]{"Config","Fields","Controls"})F(ed,n);
        Type config=asm.GetType("FilmGrainStudioPreview.FgsConfig",true);M(config,"Save",1,I);
        M(asm.GetType("FilmGrainStudioPreview.NativeStartupCore",true),"Parse",2,S);
        var join=M(asm.GetType("FilmGrainStudioPreview.SharedFrucCore",true),"JoinArguments",1,S);
        Require(WeaveArg((string)join.Invoke(null,new object[]{new[]{"--film-weave","1"}}))&&!WeaveArg((string)join.Invoke(null,new object[]{new[]{"--film-weave","0"}})),"Production command quoting contract");
    }
    static bool Compare(Form owner,string route){
        bool accepted=false;Exception failure=null;int completed=0,lastGeneration=-1;
        var watch=Stopwatch.StartNew();var timer=new Timer{Interval=150};Form preview=null;
        timer.Tick+=delegate{
            try{
                if(watch.Elapsed.TotalSeconds>180)throw new InvalidOperationException("HDR comparison render timeout");
                foreach(Form f in Application.OpenForms)if(f.GetType().Name=="NativeLutStrengthPreviewForm"){preview=f;break;}
                if(preview==null)return;
                Require((bool)Read(preview,"normalizedLut")&&(bool)Read(preview,"preserveHdr"),"Actual HDR preview did not select Normalized");
                if((bool)Read(preview,"running"))return;
                int generation=(int)Read(preview,"generation");
                if(generation==lastGeneration)return;
                var images=(System.Collections.IList)Read(preview,"rendered");
                string status=((Label)Read(preview,"status")).Text;
                Require(images.Count==4&&Read(preview,"original")!=null&&status.Contains("HDR GPU Normalized"),"HDR comparison render failed: "+status);
                lastGeneration=generation;completed++;
                Note("Render "+completed+" generation="+generation+" time="+Read(preview,"desiredPosition")+" "+status);
                var digests=new HashSet<string>();
                for(int i=0;i<4;i++){
                    var image=(System.Drawing.Image)images[i];
                    string file=Path.Combine(Path.GetDirectoryName(report),"render"+completed+"_strength"+(25*(i+1))+".png");
                    image.Save(file,System.Drawing.Imaging.ImageFormat.Png);
                    using(var sha=System.Security.Cryptography.SHA256.Create())digests.Add(BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(file))));
                }
                Require(digests.Count==4,"Expected four distinct LUT strengths");
                ((System.Drawing.Image)Read(preview,"original")).Save(Path.Combine(Path.GetDirectoryName(report),"render"+completed+"_original.png"),System.Drawing.Imaging.ImageFormat.Png);
                timer.Stop();
                if(completed==1){
                    if(MessageBox.Show(preview,"First four pictures: normal color, four visibly distinct strengths, no white flash?","HDR LUT "+route,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes){preview.Close();return;}
                }
                if(completed<3){
                    ((TextBox)Read(preview,"time")).Text=completed==1?"00:00:00":"00:00:01";
                    M(preview.GetType(),"RequestRender",0,I).Invoke(preview,null);
                    timer.Start();return;
                }
                accepted=MessageBox.Show(preview,"Both frame seeks completed. Are the pictures and LUT differences normal?","HDR LUT "+route,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
                if(accepted)((Button[])Read(preview,"apply"))[2].PerformClick();else preview.Close();
            }catch(Exception ex){failure=ex;timer.Stop();if(preview!=null&&!preview.IsDisposed)preview.Close();}
        };
        timer.Start();
        try{Call("OpenLutStrengthPreview");}finally{timer.Stop();timer.Dispose();}
        if(failure!=null)throw failure;
        Require(accepted&&completed==3&&(int)((TrackBar)Read(owner,"trackLutStrength")).Value==75,"HDR comparison visual/seek/75% apply failed");
        return accepted;
    }
    [STAThread] static int Main(string[] args){
        if(args.Length==1&&(args[0]=="--hardware-gpu-identity"||args[0]=="--hardware-hevc-engines"||args[0]=="--hardware-nvenc-engines")){
            // Application.ExecutablePath is this test driver; delegate the real detector protocol to the matching production assembly.
            Assembly.LoadFrom(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"FilmGrain_Studio.exe")).EntryPoint.Invoke(null,new object[]{args});return Environment.ExitCode;
        }
        if(args.Length==2&&args[0]=="--check"){
            Bind(Assembly.LoadFrom(Path.GetFullPath(args[1])));Console.WriteLine("PASS R28 real UI bindings (GPU/UI NOT_RUN)");return 0;
        }
        if(args.Length!=9)return 2;
        string route=args[7];bool expand=false,ai=false,border=false,native=false;
        report=Path.GetFullPath(args[6]);int result=1;
        try{
            string root=AppDomain.CurrentDomain.BaseDirectory;
            var asm=Assembly.LoadFrom(Path.GetFullPath(args[0]));Bind(asm);
            Require(Path.GetFullPath(Path.GetDirectoryName(args[0])).TrimEnd('\\')==Path.GetFullPath(root).TrimEnd('\\'),"Candidate must be inside isolated UI root");
            Require(File.Exists(Path.Combine(root,"FilmGrain_Config.default.ini"))&&Directory.Exists(Path.Combine(root,"Lang")),"Incomplete isolated UI root");
            Environment.SetEnvironmentVariable("FGS_GPU_PREVIEW_EXE",args[4]);
            Type ct=asm.GetType("FilmGrainStudioPreview.FgsConfig",true);
            object cfg=Activator.CreateInstance(ct,I,null,new object[]{root,null},null);
            M(ct,"Save",1,I).Invoke(cfg,new object[]{new Dictionary<string,string>{{"UI_THEME","DARK"},{"SETUP_VERSION","2"},{"FFMPEG_DIR",Path.GetDirectoryName(args[2])},{"GRAV1SYNTH",args[3]},{"GRAIN_ENABLED","true"},{"NVENC_DIR",Path.GetDirectoryName(args[8])},{"LUT_ROOT",Path.GetDirectoryName(args[5])}}});
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            form=(Form)Activator.CreateInstance(main,I,null,new object[]{false},null);
            object startup=M(asm.GetType("FilmGrainStudioPreview.NativeStartupCore",true),"Parse",2,S).Invoke(null,new object[]{new[]{args[1]},root});
            F(main,"startupInputs").SetValue(form,startup);
            var watch=Stopwatch.StartNew();int phase=0;bool childSeen=false;
            var timer=new Timer{Interval=200};
            timer.Tick+=delegate{
                try{
                    if(phase==0){
                        object media=Call("GetSelectedMediaInfo");if(media==null||!(bool)Read(form,"hardwareCapsReady")){
                            Require(watch.Elapsed.TotalSeconds<180,"Real source probe/hardware initialization timed out");return;}
                        timer.Stop();
                        object caps=Read(form,"hardwareCaps");Require(caps!=null&&(bool)caps.GetType().GetProperty("Av1Available").GetValue(caps,null),"AV1 NVENC unavailable");
                        object editor=Call("CaptureFileEditor");
                        var config=(Dictionary<string,string>)Read(editor,"Config");var fields=(Dictionary<string,object>)Read(editor,"Fields");var controls=(Dictionary<string,string>)Read(editor,"Controls");
                        foreach(var kv in new Dictionary<string,string>{{"HDR_POLICY","PRESERVE"},{"TONE_MAP_ALGO","hable"},{"INTERPOLATION_TARGET_FPS","2x"},{"GPU_DECODE","false"},{"RESIZE_MODE","OFF"},{"RESIZE_CROP_AFTER","false"},{"PRE_CROP_ENABLED","false"},{"PRE_BILATERAL_ENABLED","false"},{"FILM_BORDER_MODE",border?"CLASSIC_WEAVE":"OFF"},{"FILM_BORDER_EXPAND_PX",expand?naturalExpandFlag.ToString(System.Globalization.CultureInfo.InvariantCulture):"0"},{"FILM_BORDER_AMP","1"},{"FILM_BORDER_SPEED","1"},{"FILM_BORDER_FREQUENCY","1"},{"LUT_PROCESSING_MODE","GPU"},{"COLOR_GRADE","0,0,0,0,0,0,0,0,0,0,0,0"},{"COLOR_CORRECTION_ENABLED","false"},{"GRAIN_ENABLED","true"}})config[kv.Key]=kv.Value;
                        fields["ordinaryGrainEnabled"]=native;fields["av1GrainModeIndex"]=0;fields["av1FormatIndex"]=0;fields["av1StockIndex"]=0;fields["selectedLutPath"]=args[5];fields["selectedLutSource"]="Gallery";fields["colorCorrectionEnabled"]=false;
                        foreach(var kv in new Dictionary<string,string>{{"cmbCodec","0"},{"cmbFps","1"},{"chkInterpolation",ai?"1":"0"},{"cmbInterpolationMode","4"},{"cmbInterpolationFps","2x"},{"chkCinematic","0"},{"cmbFrameMode","1"},{"chkGrainEnabled",native?"1":"0"},{"chkLut","1"},{"trackLutStrength","50"}})controls[kv.Key]=kv.Value;
                        Call("ApplyFileEditor",editor,true);
                        bool grainOn=(bool)Call("IsGrainEnabled"),lutOn=(bool)Call("IsLutEffectEnabled");
                        int expandPx=(int)Call("FilmBorderExpandPx");
                        Note("Editor: Grain="+grainOn+"; LUT="+lutOn+"; natural Expand="+expandPx+"; expected="+naturalExpandFlag);
                        Require(grainOn==native,"Real editor grain state differs");
                        Require(lutOn,"Real editor LUT is disabled");
                        Require(expandPx==(expand?naturalExpandFlag:0),"Real editor Expand flag differs: "+expandPx);
                        string target=((ComboBox)Read(form,"cmbInterpolationFps")).Text.Trim();
                        Note("AI target FPS="+target);
                        if(ai)Require(target=="2x","Real editor AI target differs: "+target);
                        object[] stateArgs={null};
                        var state=(IDictionary<string,string>)M(main,"BuildBridgeEnvironment",1,I).Invoke(form,stateArgs);
                        Require(state!=null,"Real GUI state failed: "+stateArgs[0]);
                        foreach(string key in new[]{"FG_MODE","FG_INTERPOLATION_ENGINE","FG_FPS_MODE","FG_HDR_POLICY","FG_LUT_PROCESSING_MODE","FG_LUT_STRENGTH","FG_GRAIN_ENGINE","FG_GRAIN_PLATE_STRENGTH","FG_FILM_BORDER_MODE","FG_FILM_BORDER_EXPAND_PX","FG_HEVC_GRAIN_PATH","FG_GPU_DECODE","FG_HWD_BACKEND","FG_SUBTITLE","FG_COLOR_ENABLED","FG_LUT_PATH"}){string value;Note(key+"="+(state.TryGetValue(key,out value)?value:"<absent>"));}
                        Require(state["FG_MODE"]=="AV1"&&(!ai||state["FG_INTERPOLATION_ENGINE"]=="NVENC_AI")&&state["FG_LUT_PROCESSING_MODE"]=="GPU"&&state["FG_LUT_STRENGTH"]=="50"&&state["FG_FILM_BORDER_MODE"]==(border?"CLASSIC_WEAVE":"OFF"),"R28 GUI state differs");
                        Require(state["FG_HDR_POLICY"]=="PRESERVE","Actual HDR policy differs");
                        Require((bool)M(asm.GetType("FilmGrainStudioPreview.NativeAv1Core",true),"NormalizedLutEncodePictureEligible",4,S).Invoke(null,new object[]{root,media,caps,state}),"Real HDR encode-picture admission refused");
                        Call("UpdateLutUi");
                        var hint=(Label)Read(form,"lblLutCompoundHint");Note("LUT hint="+hint.Text+"; visible="+hint.Visible);
                        Require(hint.Visible&&hint.Text.Contains("Vulkan")&&hint.Text.Contains("CUDA"),"GPU LUT direct hint missing");
                        if(expand){
                            object[] planArgs={media,null,false};Require((bool)M(main,"TryExpandPreviewPlan",3,I).Invoke(form,planArgs),"Real Expand preview plan refused");
                            Note("Picture="+Read(planArgs[1],"Width")+"x"+Read(planArgs[1],"Height"));
                        }
                        Note("Source="+args[1]+"; signal="+Read(media,"ColorTransfer")+"/"+Read(media,"ColorRange"));
                        phase=1;
                        bool okay=Compare(form,route);
                        Note("Visual="+(okay?"PASS":"FAIL"));Note("UI="+(okay?"PASS":"FAIL"));result=okay?0:1;form.Close();
                    }
                }catch(Exception ex){timer.Stop();Note("UI=FAIL\n"+ex);form.Close();}
            };
            form.Shown+=delegate{timer.Start();};Application.Run(form);timer.Dispose();
        }catch(Exception ex){Note("UI=FAIL\n"+ex);}
        return result;
    }
}
