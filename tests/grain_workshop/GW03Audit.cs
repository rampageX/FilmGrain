using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

internal static class WorkshopAudit
{
    private const BindingFlags Instance=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    private const BindingFlags Static=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    private static Assembly app;
    private static Type core,formType,mainType;
    private static object Call(Type t,string name,object owner,params object[] args)
    {
        try{return t.GetMethod(name,owner==null?Static:Instance).Invoke(owner,args);}
        catch(TargetInvocationException e){throw e.InnerException;}
    }
    private static object Field(object owner,string name){return owner.GetType().GetField(name,Instance).GetValue(owner);}
    private static void Check(bool ok,string reason){if(!ok)throw new Exception(reason);}
    private static Action<string> Log=delegate(string s){Console.WriteLine(s);};
    private static string[] WorkDirs(){return Directory.GetDirectories(Path.GetTempPath(),"FGS_GW_*").OrderBy(x=>x).ToArray();}
    private static object Analyze(string ff,string tools,string path,ulong a,ulong? b,bool scene,CancellationToken token,Action<string> log)
    {return Call(core,"Analyze",null,ff,tools,false,path,a,b,scene,true,token,log);}
    private static void ProgressContract(string root)
    {
        string source=Path.Combine(root,"source & ( ) ^ % ! \u4e2d\u6587","film.mkv");
        string custom=Path.Combine(root,"custom & ( ) ^ % ! \u4e2d\u6587");
        Check((string)Call(core,"AnalysisWorkRoot",null,source,"VIDEO","")==Path.GetDirectoryName(source),"VIDEO analysis root");
        Check((string)Call(core,"AnalysisWorkRoot",null,source,"SYSTEM","")==Path.Combine(Path.GetTempPath(),"FilmGrain_Studio"),"SYSTEM analysis root");
        Check((string)Call(core,"AnalysisWorkRoot",null,source,"CUSTOM",custom)==Path.Combine(custom,"FilmGrain_Studio"),"CUSTOM analysis root");
        bool refused=false;try{Call(core,"AnalysisWorkRoot",null,source,"CUSTOM","");}catch(ArgumentException){refused=true;}
        Check(refused,"Empty custom directory silently fell back");
        var type=app.GetType("FilmGrainStudioPreview.WorkshopAnalysisRate",true);
        object rate=Activator.CreateInstance(type,Instance,null,new object[]{10.0,110.0},null);
        var early=Call(type,"Sample",rate,2,24,20.0,1.0);
        Check(double.IsNaN((double)Field(early,"Remaining")),"ETA before warmup");
        var steady=Call(type,"Sample",rate,2,72,40.0,3.0);
        Check(Math.Abs((double)Field(steady,"Fraction")-0.3)<1e-9&&Math.Abs((double)Field(steady,"Remaining")-7)<1e-9&&Math.Abs((double)Field(steady,"Fps")-24)<1e-9,"Timestamp-based progress or ETA");
        var over=Call(type,"Sample",rate,2,264,120.0,11.0);
        Check(double.IsNaN((double)Field(over,"Remaining"))&&double.IsNaN((double)Field(over,"Fraction")),"False completion on metadata overrun");
        var unknown=Activator.CreateInstance(type,Instance,null,new object[]{0.0,double.NaN},null);
        var u=Call(type,"Sample",unknown,1,48,2.0,4.0);
        Check(double.IsNaN((double)Field(u,"Remaining"))&&(double)Field(u,"Fps")>0,"Unknown duration ETA");
        Console.WriteLine("PASS Workshop analysis workspace and timestamp progress contract");
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hwnd);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsWindowEnabled(IntPtr hwnd);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd,int command);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr wParam,IntPtr lParam);
    private static DialogResult ShowGrouped(Form child,Form owner)
    {return (DialogResult)Call(app.GetType("FilmGrainStudioPreview.ModalWindowGroup",true),"Show",null,child,owner);}
    private static void ModalCycle(Form root,Form owner,Form child,bool closeMinimized)
    {
        var rootState=root.WindowState;var ownerState=owner.WindowState;
        int step=0;Exception failure=null;
        using(var timer=new System.Windows.Forms.Timer{Interval=180})
        {
            child.Shown+=delegate{timer.Start();};
            timer.Tick+=delegate{
                try{
                    Console.WriteLine("modal step="+step+" root="+root.WindowState+" owner="+owner.WindowState+" child="+child.WindowState+" visible="+child.Visible+" result="+child.DialogResult);
                    switch(step++)
                    {
                        case 0:
                            Check(child.Modal&&!IsWindowEnabled(owner.Handle)&&!IsWindowEnabled(root.Handle),"Modal owners must remain disabled");
                            SendMessage(child.Handle,0x112,new IntPtr(0xF020),IntPtr.Zero);
                            break;
                        case 1:
                            Check(IsIconic(root.Handle)&&IsIconic(owner.Handle)&&child.WindowState==FormWindowState.Minimized,"Minimize must include entire owner chain");
                            ShowWindow(root.Handle,9); // native restore, as from taskbar
                            break;
                        case 2:
                            Check(root.WindowState==rootState&&owner.WindowState==ownerState&&child.WindowState==FormWindowState.Normal&&child.Visible,"Root restore must recover top modal and prior owner states");
                            Check(!IsWindowEnabled(root.Handle)&&!IsWindowEnabled(owner.Handle),"Restore must preserve modal block");
                            SendMessage(child.Handle,0x112,new IntPtr(0xF020),IntPtr.Zero);
                            break;
                        case 3:
                            Check(IsIconic(root.Handle)&&IsIconic(owner.Handle),"Repeated minimize must not strand owner");
                            if(closeMinimized){timer.Stop();child.DialogResult=DialogResult.OK;child.Close();}
                            else ShowWindow(child.Handle,9);
                            break;
                        case 4:
                            Check(root.WindowState==rootState&&owner.WindowState==ownerState&&child.WindowState==FormWindowState.Normal&&child.Visible,"Child restore must recover owner chain");
                            timer.Stop();child.DialogResult=DialogResult.OK;child.Close();break;
                        default:throw new Exception("Unexpected modal audit step");
                    }
                }catch(Exception ex){failure=ex;timer.Stop();child.DialogResult=DialogResult.Cancel;child.Close();}
            };
            var result=ShowGrouped(child,owner);
            timer.Stop();
            if(failure!=null)throw failure;
            Check(result==DialogResult.OK&&step==(closeMinimized?4:5),"Modal loop returned early: step="+step+" result="+result+" child="+child.WindowState+" root="+root.WindowState);
        }
        Check(root.WindowState==rootState&&owner.WindowState==ownerState,"Owner state not restored after close");
        Check(IsWindowEnabled(owner.Handle),"Direct owner not re-enabled by modal close");
        Console.WriteLine("PASS modal minimize/restore: "+child.GetType().Name+(closeMinimized?" / close minimized":" / repeated restore"));
    }
    private static void ModalContract(string rootPath)
    {
        Directory.CreateDirectory(rootPath);
        using(var root=new Form{Text="FGS modal owner audit",Size=new Size(900,650)})
        {
            root.Show();root.WindowState=FormWindowState.Maximized;Application.DoEvents();
            using(var workshop=(Form)Activator.CreateInstance(formType,Instance,null,new object[]{rootPath,"","","","en-US"},null))
                ModalCycle(root,root,workshop,false);
            root.WindowState=FormWindowState.Normal;Application.DoEvents();
            using(var outer=new Form{Text="Outer modal audit",Size=new Size(700,450),ShowInTaskbar=false})
            {
                Exception failure=null;
                outer.Shown+=delegate{outer.BeginInvoke((MethodInvoker)delegate{
                    try{
                        using(var inner=new Form{Text="Nested modal audit",Size=new Size(500,350),ShowInTaskbar=false})
                            ModalCycle(root,outer,inner,true);
                        Check(!IsWindowEnabled(root.Handle),"Nested close prematurely enabled main window");
                        outer.DialogResult=DialogResult.OK;
                    }catch(Exception ex){failure=ex;outer.DialogResult=DialogResult.Cancel;}
                    outer.Close();
                });};
                var result=ShowGrouped(outer,root);if(failure!=null)throw failure;
                Check(result==DialogResult.OK&&IsWindowEnabled(root.Handle)&&root.WindowState==FormWindowState.Normal,"Final modal close failed");
            }
            root.Close();
        }
    }
    private static bool NeedsSave(Form form){return (bool)Prop(form,"NeedsSave");}
    private static Form UnsavedPrompt()
    {
        return Application.OpenForms.Cast<Form>().FirstOrDefault(f=>f.Text=="Unsaved grain table"&&f.Visible);
    }
    private static void AnswerUnsaved(Form prompt,DialogResult answer)
    {
        Check(((Button)prompt.AcceptButton).DialogResult==DialogResult.Cancel,"Unsafe default for unsaved prompt");
        prompt.Controls.OfType<Button>().Single(b=>b.DialogResult==answer).PerformClick();
    }
    private static void WaitWorkshop(Form form)
    {
        var timeout=System.Diagnostics.Stopwatch.StartNew();
        while((bool)Field(form,"busy")&&timeout.Elapsed.TotalSeconds<10){Application.DoEvents();Thread.Sleep(10);}
        Check(!(bool)Field(form,"busy"),"Workshop save timed out");
    }
    private static void UnsavedContract(string path)
    {
        Directory.CreateDirectory(path);
        string src=Path.Combine(path,"source.tbl");
        File.WriteAllText(src,"filmgrn1\nE 0 40000000 1 100 1\np 0 6 0 8 0 1 0 0 0 0 0 0\nsY 2 0 12 255 24\nsCb 0\nsCr 0\ncY\ncCb 0\ncCr 0\n");
        var model=Call(core,"Read",null,src);
        using(var owner=new Form{Text="Unsaved owner audit"})
        using(var form=(Form)Activator.CreateInstance(formType,Instance,null,new object[]{path,"","","","en-US"},null))
        using(var timer=new System.Windows.Forms.Timer{Interval=100})
        {
            owner.Show();Application.DoEvents();
            Call(formType,"SetModel",form,model,null,src);
            Check(!NeedsSave(form),"Imported table must not be marked unsaved");
            SetField(form,"unsavedExtraction",true);
            int step=0;Exception failure=null;
            var timeout=System.Diagnostics.Stopwatch.StartNew();
            form.Shown+=delegate{timer.Start();};
            timer.Tick+=delegate{
                try{
                    Check(timeout.Elapsed.TotalSeconds<15,"Unsaved close prompt timed out, step="+step);
                    switch(step){
                        case 0:step=1;form.Close();break;
                        case 1:
                            var cancelPrompt=UnsavedPrompt();
                            if(cancelPrompt!=null){step=2;AnswerUnsaved(cancelPrompt,DialogResult.Cancel);}break;
                        case 2:
                            Check(form.Visible&&form.Modal&&NeedsSave(form)&&object.ReferenceEquals(Field(form,"table"),model),"Cancel lost unsaved extraction");
                            step=3;form.Close();break;
                        case 3:
                            var discardPrompt=UnsavedPrompt();
                            if(discardPrompt!=null){step=4;timer.Stop();AnswerUnsaved(discardPrompt,DialogResult.No);}break;
                    }
                }catch(Exception ex){
                    failure=ex;timer.Stop();var prompt=UnsavedPrompt();if(prompt!=null)prompt.DialogResult=DialogResult.Cancel;
                    SetField(form,"unsavedExtraction",false);form.BeginInvoke((MethodInvoker)delegate{form.Close();});
                }
            };
            ShowGrouped(form,owner);timer.Stop();if(failure!=null)throw failure;
            Check(step==4&&IsWindowEnabled(owner.Handle),"Close did not honor discard or modal ownership");
            owner.Close();
        }
        using(var form=(Form)Activator.CreateInstance(formType,Instance,null,new object[]{path,"","","","en-US"},null))
        {
            Call(formType,"SetModel",form,model,null,src);SetField(form,"unsavedExtraction",true);
            form.Show();Application.DoEvents();
            bool continued=false;Action continuation=delegate{continued=true;};
            // Use the same production save worker as the picker and close confirmation.
            string derived=Path.Combine(path,"derived.tbl"),full=Path.Combine(path,"full.tbl");
            Call(formType,"SaveTo",form,model,derived,false,2,0UL,0UL,10000000UL,0UL,50,(Action)null);
            WaitWorkshop(form);Check(File.Exists(derived)&&NeedsSave(form),"Derived export must not clear unsaved original");
            Call(formType,"SaveTo",form,model,src,false,0,0UL,0UL,0UL,0UL,100,continuation);
            WaitWorkshop(form);Check(!continued&&NeedsSave(form),"Failed save discarded original or ran continuation");
            Call(formType,"SaveTo",form,model,full,false,0,0UL,0UL,0UL,0UL,100,continuation);
            WaitWorkshop(form);Check(continued&&!NeedsSave(form)&&File.Exists(full),"Full original save must clear guard and continue only after write");
            Check((string)Call(core,"Hash",null,src)==(string)Call(core,"Hash",null,full),"Full saved table differs from source fixture");
            form.Close();
        }
        Console.WriteLine("PASS unsaved extraction: cancel, discard, derived export, failed and successful original save");
    }
    private static void Core(string[] args)
    {
        string ff=args[2],grav=args[3],tools=args[4],root=args[5];
        string[] before=WorkDirs();
        string cfr=Path.Combine(root,"cfr.mkv"),vfr=Path.Combine(root,"vfr.mkv");
        string clean=Path.Combine(root,"clean.mkv");
        object c=Analyze(ff,tools,cfr,0,null,false,CancellationToken.None,Log);
        object v=Analyze(ff,tools,vfr,10500000UL,45500000UL,true,CancellationToken.None,Log);
        foreach(var item in new[]{new object[]{c,"cfr.tbl"},new object[]{v,"vfr.tbl"}})
        {
            object table=Field(item[0],"Table");
            string dest=Path.Combine(root,(string)item[1]);
            Call(core,"SaveNew",null,table,dest,CancellationToken.None);
            string hash=(string)Call(core,"Hash",null,dest);
            bool rejected=false;
            try{Call(core,"SaveNew",null,table,dest,CancellationToken.None);}catch(IOException){rejected=true;}
            Check(rejected&&hash==(string)Call(core,"Hash",null,dest),"overwrite protection");
            ulong end=(ulong)Field(item[0],"End");
            for(int i=0;i<100;i++)
            {
                ulong tick=(ulong)Call(table.GetType(),"PickActiveTick",table,end,(i+0.5)/100);
                object ev=Call(table.GetType(),"At",table,tick);
                Check(ev!=null&&(bool)Field(ev,"Enabled"),"random coverage failed");
            }
            Console.WriteLine("PASS analyzed "+item[1]+" "+Field(item[0],"Start")+" "+end);
        }
        object model=Field(c,"Table"),media=Field(c,"Media");
        foreach(string order in new[]{"tff","bff"}){
            string target=Path.Combine(root,order+".mkv");
            object result=Analyze(ff,tools,target,4000000UL,16000000UL,false,CancellationToken.None,Log);
            object analyzed=Field(result,"Media");
            Check((bool)Prop(analyzed,"IsInterlaced"),"fixture is not interlaced "+order);
            Call(core,"SaveNew",null,Field(result,"Table"),Path.Combine(root,order+".tbl"),CancellationToken.None);
            var cacheType=core.GetNestedType("GpuFrameCache",BindingFlags.NonPublic);
            using(var cache=(IDisposable)Activator.CreateInstance(cacheType,true)){
                Call(core,"PrepareGpuFrame",null,ff,cache,null,target,8000000UL,CancellationToken.None,Log);
                File.Copy((string)Field(cache,"Raw"),Path.Combine(root,order+".raw"),true);
                Check((int)Field(cache,"Depth")==8&&(string)Field(cache,"Signal")=="sdr","interlaced preview signal");
            }
            Console.WriteLine("PASS actual Workshop extraction and GPU input frame "+order);
        }
        ulong selected=(ulong)Call(model.GetType(),"PickActiveTick",model,(ulong)Field(c,"End"),0.7);
        foreach(string target in new[]{"",clean,cfr})
        {
            string work=Path.Combine(root,target.Length==0?"ramp-preview":target==cfr?"noisy-target-preview":"target-preview");Directory.CreateDirectory(work);
            ulong targetTick=target==cfr?30000000UL:0UL;
            Call(core,"Preview",null,ff,grav,model,selected,100,media,target,targetTick,work,CancellationToken.None,Log);
            using(var a=new Bitmap(Path.Combine(work,"clean.png")))
            using(var b=new Bitmap(Path.Combine(work,"grain.png")))
            {
                Check(a.Width==320&&a.Height==240&&a.Size==b.Size,"preview dimensions");
                int changes=0;
                for(int y=0;y<a.Height;y+=3)for(int x=0;x<a.Width;x+=3)if(a.GetPixel(x,y)!=b.GetPixel(x,y))changes++;
                Check(changes>100,"no actual AV1 grain effect");
                Console.WriteLine("PASS actual preview "+(target.Length==0?"ramp":"target")+" changed sampled pixels="+changes);
            }
        }
        using(var cancel=new CancellationTokenSource())
        {
            bool rejected=false,armed=false;
            try
            {
                Analyze(ff,tools,Path.Combine(root,"long.mkv"),0,null,false,cancel.Token,delegate(string line){
                    Console.WriteLine(line);
                    if(!armed&&line.StartsWith("[GW] Automatic analysis",StringComparison.Ordinal))
                    {armed=true;cancel.CancelAfter(180);}
                });
            }
            catch(OperationCanceledException){rejected=true;}
            Check(armed&&rejected,"active streaming cancellation");
        }
        Check(before.SequenceEqual(WorkDirs()),"temporary analysis directories leaked");
        Console.WriteLine("PASS cancel and temporary cleanup");
    }
    private static void Clock(string[] args)
    {
        // Source index is supplied by the fixture, not inferred from a nominal fps.
        string ff=args[2],source=args[3],output=args[4],tablePath=args[5],dest=args[6];
        int first=int.Parse(args[7],System.Globalization.CultureInfo.InvariantCulture);
        string cwd=Path.GetDirectoryName(output);
        var s=Call(core,"ProbeFrameClock",null,ff,source,false,cwd,CancellationToken.None);
        var o=Call(core,"ProbeFrameClock",null,ff,output,true,cwd,CancellationToken.None);
        var table=Call(core,"Read",null,tablePath);
        object mapped=Call(table.GetType(),"MapVerifiedSourceSlice",table,s,o,first);
        Call(core,"SaveNew",null,mapped,dest,CancellationToken.None);
        Console.WriteLine("PASS actual verified source slice "+first+" -> "+output);
    }
    private static object Prop(object o,string n){return o.GetType().GetProperty(n,Instance).GetValue(o,null);}
    private static void CopyRoute(string[] args)
    {
        string ff=args[2],grav=args[3],source=args[4],table=args[5],root=args[6],mode=args[7],other=args[8];
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root,"FilmGrain_Config.ini"),"FFMPEG_DIR="+Path.GetDirectoryName(ff)+"\nGRAV1SYNTH="+grav+"\n");
        var bound=app.GetType("FilmGrainStudioPreview.WorkshopTaskTable",true);
        var info=Call(core,"Probe",null,ff,source,root,CancellationToken.None);
        var identity=Field(info,"Identity");
        var otherInfo=Call(core,"Probe",null,ff,other,root,CancellationToken.None);
        var model=Call(core,"Read",null,table);
        string resource=Path.Combine(root,"workshop & ( ) ^ % ! 中文.fgsw.tbl");
        bool rejected=false;
        try{Call(bound,"Create",null,resource,"restore",model,identity,Field(otherInfo,"Identity"),CancellationToken.None);}catch(InvalidDataException){rejected=true;}
        Check(rejected&&!File.Exists(resource),"restoration accepted unrelated source");
        // Restore fixture is synthetic source-clock provenance, not a visual restoration claim.
        Call(bound,"Create",null,resource,mode,model,identity,mode=="restore"?identity:null,CancellationToken.None);
        string originalHash=(string)Call(core,"Hash",null,resource);
        rejected=false;try{Call(bound,"Load",null,resource,Field(otherInfo,"Identity"));}catch(InvalidDataException){rejected=true;}
        Check(rejected,"cross-target task resource accepted");
        string meta=resource+".meta",hold=meta+".hold";
        File.Move(meta,hold);
        rejected=false;try{Call(bound,"Load",null,resource,identity);}catch(InvalidDataException){rejected=true;}
        File.Move(hold,meta);Check(rejected,"missing metadata fell through");
        File.AppendAllText(resource,"\n");
        rejected=false;try{Call(bound,"Load",null,resource,identity);}catch(InvalidDataException){rejected=true;}
        Check(rejected,"modified resource accepted");
        File.Delete(resource);File.Delete(meta);
        Call(bound,"Create",null,resource,mode,model,identity,mode=="restore"?identity:null,CancellationToken.None);
        Check(originalHash==(string)Call(core,"Hash",null,resource),"resource not stable");
        var s=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
            {"FG_MODE","AV1"},{"FG_GRAIN_ENABLED","1"},{"FG_AV1_GRAIN_MODE","TABLE"},{"FG_AV1_GRAIN_TABLE",resource},
            {"FG_AV1_SOURCE_GRAIN_ACTION","ADDED"},{"FG_AV1_GRAIN_STRENGTH","50"},{"FG_CONTAINER","MKV"},
            {"FG_OUTPUT_MODE","CUSTOM"},{"FG_OUTPUT_CUSTOM_DIR",root},{"FG_TEMP_MODE","CUSTOM"},{"FG_TEMP_CUSTOM_DIR",root},
            {"FG_AV1_COPY_FAST","true"},{"FG_AV1_COPY_FULL_VERIFY","false"},{"FG_AUDIO_MODE","COPY"}};
        var prep=app.GetType("FilmGrainStudioPreview.NativeAv1GrainReplaceCore",true);
        var parameters=new object[]{root,source,info,s,null,null};
        s["FG_AV1_COPY_FAST"]="false";
        Check(!(bool)Call(prep,"TryPrepare",null,parameters),"Workshop fell back to IVF");
        s["FG_AV1_COPY_FAST"]="true";
        Check((bool)Call(prep,"TryPrepare",null,parameters),"actual copy plan rejected: "+parameters[5]);
        var request=Prop(parameters[4],"ExecutionRequest");
        var stages=(IEnumerable)Prop(request,"DirectStages");
        int count=0;foreach(object stage in stages){count++;string cmd=(string)Prop(stage,"DirectArguments");Check(!cmd.Contains(".ivf"),"workshop direct plan contains IVF");}
        Check(count==3,"expected apply, mux and verification stages");
        string output=((IList<string>)Prop(request,"OutputFiles"))[0];
        Check(!File.Exists(output),"unexpected preexisting output");
        var executor=app.GetType("FilmGrainStudioPreview.BridgeExecutionCore",true);
        using(var owner=(IDisposable)Activator.CreateInstance(executor,true)){
            Call(executor,"Start",owner,request);
            var watch=System.Diagnostics.Stopwatch.StartNew();
            while((bool)Prop(owner,"IsRunning")||Field(request,"PreviewResult")==null){
                if(watch.Elapsed.TotalSeconds>240)throw new TimeoutException("actual Bridge execution timeout");
                Thread.Sleep(100);
            }
            object result=Field(request,"PreviewResult");
            Check((int)Prop(result,"ExitCode")==0&&!(bool)Prop(result,"Cancelled")&&Prop(result,"Exception")==null,
                "actual copy execution failed: "+Prop(result,"Exception"));
        }
        Check(File.Exists(output)&&originalHash==(string)Call(core,"Hash",null,resource),"copy output or resource integrity");
        File.WriteAllText(Path.Combine(root,"output-path.txt"),output,new System.Text.UTF8Encoding(false));
        Console.WriteLine("PASS actual Native AV1 direct replacement, staged final verification, target/hash isolation, 50% strength");
    }
    private static void ConfigureResize(Dictionary<string,string> s,string spatial)
    {
        s["FG_RESIZE_MODE"]=spatial=="resize-ewa"?"2x":"1/2";
        s["FG_RESIZE_KEEP_ASPECT"]="true";
        s["FG_RESIZE_ALGORITHM"]=spatial=="resize-lanczos"?"LANCZOS":spatial=="resize-ewa"?"EWA_SHARP":"EWA_SHARP_HQ";
        s["FG_RESIZE_CROP_AFTER"]="false";
    }
    private static bool IsResizeFixture(string spatial)
    {return spatial=="resize-lanczos"||spatial=="resize-ewa"||spatial=="resize-ewahq";}
    private static void ResizePlanAudit(object info,Dictionary<string,string> s,Type bound,object model,object identity,string root)
    {
        var gw=app.GetType("FilmGrainStudioPreview.WorkshopSvtCore",true);
        var resize=app.GetType("FilmGrainStudioPreview.ResizeCore",true);
        var framing=app.GetType("FilmGrainStudioPreview.CinematicFrameCore",true);
        var native=app.GetType("FilmGrainStudioPreview.NativeX264DigitalGrainCore",true);
        foreach(string test in new[]{"resize-lanczos","resize-ewa","resize-ewahq"}){
            var state=new Dictionary<string,string>(s);ConfigureResize(state,test);
            Call(gw,"RequireAdmission",null,info,state);
            var frame=Call(gw,"ProveFraming",null,info,state,"style-loop");
            int w=test=="resize-ewa"?1280:320,h=test=="resize-ewa"?960:240;
            Check((int)Field(frame,"ActiveWidth")==w&&(int)Field(frame,"ActiveHeight")==h,"Workshop resize final geometry "+test);
            var fp=new object[]{info,state,null,null};
            Check((bool)Call(framing,"TryBuild",null,fp),"shared frame plan");
            var rp=new object[]{info,state,fp[2],null,null,false};
            Check((bool)Call(resize,"TryBuild",null,rp),"shared Resize plan");
            string prefix=(string)Call(native,"WorkshopSdrResizePrefix",null,Field(rp[3],"Prefix"),info);
            Check(prefix.StartsWith("setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709,",StringComparison.Ordinal)&&
                prefix.Contains("libplacebo=colorspace=bt709:range=tv:color_primaries=bt709:color_trc=bt709:w="+w+":h="+h)&&
                prefix.EndsWith(",setsar=1,",StringComparison.Ordinal),"Workshop resize SDR graph "+test);
        }
        string restore=Path.Combine(root,"restore.fgsw.tbl");
        Call(bound,"Create",null,restore,"restore",model,identity,identity,CancellationToken.None);
        foreach(string test in new[]{"restore","source-crop","output-crop","bars","bad-algorithm"}){
            var state=new Dictionary<string,string>(s);ConfigureResize(state,"resize-lanczos");
            if(test=="restore")state["FG_AV1_GRAIN_TABLE"]=restore;
            else if(test=="source-crop"){state["FG_CINEMATIC_FRAME"]="1";state["FG_FRAME_MODE"]="CROP";state["FG_CROP_MARGINS"]="16,24,32,40";}
            else if(test=="output-crop"){state["FG_CINEMATIC_FRAME"]="1";state["FG_RESIZE_CROP_AFTER"]="true";}
            else if(test=="bars"){state["FG_CINEMATIC_FRAME"]="1";state["FG_CINEMATIC_BARS"]="1";}
            else state["FG_RESIZE_ALGORITHM"]="INVALID";
            bool rejected=false;
            try{Call(gw,"RequireAdmission",null,info,state);}catch(InvalidDataException){rejected=true;}
            Check(rejected,"unproved Workshop resize admitted: "+test);
        }
        Console.WriteLine("PASS standalone Resize geometry/SDR graph for three algorithms, restore/combined/invalid rejection (no GPU execution)");
    }
    private static void SvtRoute(string[] args)
    {
        string ff=args[2],grav=args[3],source=args[4],table=args[5],root=args[6],mode=args[7];
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root,"FilmGrain_Config.ini"),"FFMPEG_DIR="+Path.GetDirectoryName(ff)+"\nGRAV1SYNTH="+grav+"\n");
        var bound=app.GetType("FilmGrainStudioPreview.WorkshopTaskTable",true);
        var info=Call(core,"Probe",null,ff,source,root,CancellationToken.None);
        var identity=Field(info,"Identity");
        var model=Call(core,"Read",null,table);
        bool creative=mode=="creative";
        string resource=Path.Combine(root,creative?"Creative & ( ) ^ % ! 中文.tbl":"SVT & ( ) ^ % ! 中文.fgsw.tbl");
        if(creative)Call(core,"SaveCreative",null,model,resource,1,0UL,10000000UL,40000000UL,0UL,80,CancellationToken.None);
        else Call(bound,"Create",null,resource,mode,model,identity,mode=="restore"?identity:null,CancellationToken.None);
        string originalHash=(string)Call(core,"Hash",null,resource);
        var s=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
            {"FG_MODE","SVT"},{"FG_GRAIN_ENABLED","1"},{"FG_GRAIN_ENGINE","AV1_METADATA"},{"FG_AV1_GRAIN_MODE","TABLE"},{"FG_AV1_GRAIN_TABLE",resource},
            {"FG_AV1_GRAIN_STRENGTH","50"},{"FG_CONTAINER","MKV"},{"FG_GPU_DECODE","0"},{"FG_FPS_MODE","SOURCE"},
            {"FG_OUTPUT_MODE","CUSTOM"},{"FG_OUTPUT_CUSTOM_DIR",root},{"FG_TEMP_MODE","CUSTOM"},{"FG_TEMP_CUSTOM_DIR",root},
            {"FG_NVENC_RATE_CONTROL","CQ"},{"FG_NVENC_CQ","40"},{"FG_BITRATE_MODE","MANUAL"},{"FG_BITRATE","1000"},
            {"FG_CPU_SVT_PRESET","6"},{"FG_CPU_SVT_TUNING","FGS"},{"FG_CPU_SVT_GRAIN_TUNE","OFF"},
            {"FG_AUDIO_MODE","COPY"},{"FG_AUDIO_BITRATE","256"},{"FG_SVP_INTERPOLATE","0"},{"FG_DEINTERLACE","OFF"},
            {"FG_FILM_BORDER_MODE","OFF"},{"FG_NO_CROP","1"},{"FG_CINEMATIC_FRAME","0"},{"FG_RESIZE_MODE","OFF"},
            {"FG_HDR_POLICY","KEEP"},{"FG_FRUC_USE_MAIN_FFMPEG","1"},{"FG_SUBTITLE","0"},{"FG_COLOR_ENABLED","0"}};
        string spatial=args.Length>8?args[8]:"";
        if(spatial=="crop"||spatial=="restore-crop"){
            s["FG_CINEMATIC_FRAME"]="1";s["FG_FRAME_MODE"]="CROP";s["FG_CROP_MARGINS"]="16,24,32,40";
            s["FG_NO_CROP"]="0";
        }else if(IsResizeFixture(spatial))ConfigureResize(s,spatial);
        else if(spatial=="resize-plan"){ResizePlanAudit(info,s,bound,model,identity,root);return;}
        else if(spatial!="")throw new ArgumentException("unknown spatial fixture");
        var prep=app.GetType("FilmGrainStudioPreview.NativeExecutionPreparationCore",true);
        Func<Dictionary<string,string>,object[]> parameters=state=>new object[]{root,source,info,state,null,false,null,null};
        if(creative){
            s["FG_AV1_GRAIN_STRENGTH"]="100";
            var normal=parameters(s);
            Check((bool)Call(prep,"TryPrepare",null,normal),"ordinary creative SVT prepare failed: "+normal[7]);
            var req=Prop(normal[6],"ExecutionRequest");
            bool ordinary=false;
            foreach(object stage in (IEnumerable)Prop(req,"DirectStages")){
                var argv=(IList<string>)Prop(stage,"OriginalArguments");
                Check(!argv.Contains("--reference-clock"),"creative route invoked research writer");
                int index=argv.IndexOf("--grain");
                if(index>=0&&index+1<argv.Count&&argv[index+1]==resource)ordinary=true;
            }
            Check(ordinary,"ordinary TBL not passed to stock writer");
            string dest=((IList<string>)Prop(req,"OutputFiles"))[0];
            var bridge=app.GetType("FilmGrainStudioPreview.BridgeExecutionCore",true);
            using(var owner=(IDisposable)Activator.CreateInstance(bridge,true)){
                Call(bridge,"Start",owner,req);
                var watch=System.Diagnostics.Stopwatch.StartNew();
                while((bool)Prop(owner,"IsRunning")||Field(req,"PreviewResult")==null){
                    if(watch.Elapsed.TotalSeconds>240)throw new TimeoutException("ordinary SVT timeout");
                    Thread.Sleep(100);
                }
                object result=Field(req,"PreviewResult");
                Check((int)Prop(result,"ExitCode")==0&&!(bool)Prop(result,"Cancelled")&&Prop(result,"Exception")==null,
                    "ordinary SVT execution failed: "+Prop(result,"Exception"));
            }
            Check(File.Exists(dest)&&originalHash==(string)Call(core,"Hash",null,resource),"creative output or table integrity");
            File.WriteAllText(Path.Combine(root,"output-path.txt"),dest,new System.Text.UTF8Encoding(false));
            Console.WriteLine("PASS ordinary SVT creative loop via existing stock writer");
            return;
        }
        if(spatial=="restore-crop"){
            Check(mode=="restore","incorrect rejection fixture");
            var blocked=parameters(s);
            Check(!(bool)Call(prep,"TryPrepare",null,blocked)&&Convert.ToString(blocked[7]).Contains("restore and bars remain closed"),"restore with crop not specifically rejected: "+blocked[7]);
            Console.WriteLine("PASS restore crop rejected");return;
        }
        foreach(var pair in new[]{new[]{"FG_CONTAINER","MP4"},new[]{"FG_SVP_INTERPOLATE","1"},new[]{"FG_FPS_MODE","AUTO"},
            new[]{"FG_MODE","AV1"},new[]{"FG_ENCODE_PREVIEW","1"}}){
            var wrong=new Dictionary<string,string>(s);wrong[pair[0]]=pair[1];
            var p=parameters(wrong);Check(!(bool)Call(prep,"TryPrepare",null,p),"unsupported SVT route admitted "+pair[0]);
        }
        var good=parameters(s);
        Check((bool)Call(prep,"TryPrepare",null,good),"actual shared SVT prepare failed: "+good[7]);
        var request=Prop(good[6],"ExecutionRequest");
        var stages=(IEnumerable)Prop(request,"DirectStages");object apply=null;int encodes=0;
        foreach(object stage in stages){
            var list=(IList<string>)Prop(stage,"OriginalArguments");
            if(list.Contains("libsvtav1")){
                encodes++;
                Console.WriteLine("Actual SVT encode: "+Prop(stage,"DirectArguments"));
                Check(list.Contains("demux")&&list.Contains("passthrough"),"clean encoder lacks exact source clock");
                Check(!list.Any(x=>x.Contains("pred-struct=1"))&&!list.Contains("-g"),"GOP changed");
                if(spatial=="crop")Check(list.Any(x=>x.Contains("crop=w=592:h=416:x=16:y=24:exact=1")),"requested crop absent from actual encode graph");
                if(IsResizeFixture(spatial)){
                    int w=spatial=="resize-ewa"?1280:320,h=spatial=="resize-ewa"?960:240;
                    Check(list.Contains("-init_hw_device")&&list.Any(x=>x.Contains("libplacebo=colorspace=")&&x.Contains(":w="+w+":h="+h)&&x.Contains("setsar=1")),
                        "requested GPU Resize absent from actual encode graph");
                }
            }
            if(list.Contains("--reference-clock"))apply=stage;
        }
        Check(encodes==1&&apply!=null,"expected one SVT encode and one reference apply");
        string output=((IList<string>)Prop(request,"OutputFiles"))[0];
        Check(!File.Exists(output),"unexpected output");
        var commit=request.GetType().GetProperty("PostRunCommit",Instance);
        var original=(Action)commit.GetValue(request,null);
        Check(original!=null,"missing staged publication");
        var prepare=apply.GetType().GetProperty("PrepareWithCancellation",Instance);
        var before=(Func<Func<bool>,string>)prepare.GetValue(apply,null);
        prepare.SetValue(apply,new Func<Func<bool>,string>(cancelled=>{
            var list=(IList<string>)Prop(apply,"OriginalArguments");
            File.Copy(list[1],Path.Combine(root,"CI_clean.mkv"));
            return before(cancelled);
        }),null);
        // Retain real production clean/mapped artifacts only for CI's independent oracle.
        commit.SetValue(request,new Action(delegate{
            var list=(IList<string>)Prop(apply,"OriginalArguments");
            File.Copy(list[list.IndexOf("--grain")+1],Path.Combine(root,"CI_mapped.tbl"));
            original();
        }),null);
        var executor=app.GetType("FilmGrainStudioPreview.BridgeExecutionCore",true);
        using(var owner=(IDisposable)Activator.CreateInstance(executor,true)){
            Call(executor,"Start",owner,request);
            var watch=System.Diagnostics.Stopwatch.StartNew();
            while((bool)Prop(owner,"IsRunning")||Field(request,"PreviewResult")==null){
                if(watch.Elapsed.TotalSeconds>240)throw new TimeoutException("actual SVT execution timeout");
                Thread.Sleep(100);
            }
            object result=Field(request,"PreviewResult");
            Check((int)Prop(result,"ExitCode")==0&&!(bool)Prop(result,"Cancelled")&&Prop(result,"Exception")==null,
                "actual SVT execution failed: "+Prop(result,"Exception"));
        }
        Check(File.Exists(output)&&originalHash==(string)Call(core,"Hash",null,resource),"SVT publication/resource integrity");
        string outputHash=(string)Call(core,"Hash",null,output);
        var duplicate=parameters(s);
        Check(!(bool)Call(prep,"TryPrepare",null,duplicate)&&outputHash==(string)Call(core,"Hash",null,output),"existing SVT output not protected");
        File.WriteAllText(Path.Combine(root,"output-path.txt"),output,new System.Text.UTF8Encoding(false));
        Console.WriteLine("PASS actual shared SVT metadata execution, native reference-clock, staged proof and no-overwrite");
    }
    // Obtain the unmodified production encoder arguments; the discovery
    // fixture must not force all-intra or silently change the user's GOP.
    private static void SvtArgs(string[] args)
    {
        var state=new Dictionary<string,string>{{"FG_MODE","SVT"},{"FG_NVENC_RATE_CONTROL","CQ"},
            {"FG_NVENC_CQ","40"},{"FG_CPU_SVT_PRESET",args[3]},{"FG_CPU_SVT_TUNING","FGS"}};
        var encoder=app.GetType("FilmGrainStudioPreview.CpuEncoderCore",true);
        var list=new List<string>();
        Call(encoder,"AddEncoderArgs",null,list,state,false,1L,0L,0L,true,"24/1");
        File.WriteAllLines(args[2],list,new System.Text.UTF8Encoding(false));
    }
    private static void Visible(string[] args)
    {
        string ff=args[2],source=args[3],cwd=Path.GetDirectoryName(source);
        object clock=Call(core,"ProbeFrameClock",null,ff,source,true,cwd,CancellationToken.None);
        var bound=app.GetType("FilmGrainStudioPreview.WorkshopTaskTable",true);
        Call(bound,"TraceVisible",null,ff,source,clock,null,cwd,CancellationToken.None);
        Console.WriteLine("PASS actual packet clock and visible-header gate");
    }
    private static void SetField(object owner,string name,object value){owner.GetType().GetField(name,Instance).SetValue(owner,value);}
    private static void UiApply(Form main,string root,object config)
    {
        // UI-only identity fixtures: actual media/bitstream gates run separately.
        string probe=Path.Combine(root,"ffprobe.exe");File.WriteAllText(probe,"UI fixture only");
        Call(config.GetType(),"SaveValue",config,"FFMPEG_DIR",root);
        Call(config.GetType(),"SaveValue",config,"AV1_GRAIN_STRENGTH","87");
        Call(config.GetType(),"SaveValue",config,"AV1_COPY_FAST","true");
        string first=Path.Combine(root,"target & ( ) ^ % ! 中文.mkv"),second=Path.Combine(root,"other.mkv");
        File.WriteAllText(first,"first");File.WriteAllText(second,"second");
        var mediaType=app.GetType("FilmGrainStudioPreview.MediaProbeInfo",true);
        var identityType=app.GetType("FilmGrainStudioPreview.MediaProbeIdentity",true);
        object cache=Field(main,"mediaProbeCache");object info=null,other=null;
        foreach(string path in new[]{first,second}){
            object item=Activator.CreateInstance(mediaType,true);
            SetField(item,"Identity",Call(identityType,"Capture",null,path,probe));
            SetField(item,"PathValue",path);SetField(item,"HasVideo",true);SetField(item,"VideoCodec","av1");
            SetField(item,"FormatName","matroska,webm");SetField(item,"VideoStartTime","0");
            SetField(item,"FieldOrder","progressive");SetField(item,"VideoStreamCount",1);
            SetField(item,"PixelFormat","yuv420p10le");SetField(item,"Width",320);SetField(item,"Height",240);
            SetField(item,"Duration","4");SetField(item,"AvgFrameRate","24/1");
            cache.GetType().GetProperty("Item",Instance).SetValue(cache,item,new object[]{path});
            if(path==first)info=item;else other=item;
        }
        Call(mainType,"AddFiles",main,(object)new string[]{first});Application.DoEvents();
        var list=(ListView)Field(main,"listFiles");list.Items[0].Selected=true;Application.DoEvents();
        Call(mainType,"UpdateNoReencodeAvailability",main);
        var codec=(ComboBox)Field(main,"cmbCodec");Check(codec.Items.Count>=5,"AV1 copy not available for UI fixture");
        codec.SelectedIndex=4;((ComboBox)Field(main,"cmbContainer")).SelectedIndex=1;Application.DoEvents();
        string table=Path.Combine(root,"ui-table.tbl");
        File.WriteAllText(table,"filmgrn1\nE 0 40000000 1 100 1\np 0 6 0 8 0 1 0 0 0 0 0 0\nsY 2 0 12 255 24\nsCb 0\nsCr 0\ncY\ncCb 0\ncCr 0\n");
        object model=Call(core,"Read",null,table);
        string inputHash=(string)Call(core,"Hash",null,table);
        string resource=null;
        using(var form=(Form)Activator.CreateInstance(formType,Instance,null,new object[]{root,"","",first,"zh-CN"},null)){
            Call(formType,"ConfigureApply",form,info,"");
            Call(formType,"SetModel",form,model,null,table);
            var tip=(ToolTip)Field(form,"detailTip");
            foreach(string name in new[]{"summaryName","summary","source","target"})
                Check(string.IsNullOrEmpty(tip.GetToolTip((Control)Field(form,name))),"redundant Workshop file tooltip "+name);
            Check(tip.OwnerDraw&&tip.GetType().Name=="ThemeToolTip","Workshop status tooltip must follow theme");
            var nameLabel=(Label)Field(form,"summaryName");var infoLabel=(Label)Field(form,"summary");
            Check(nameLabel.Text==Path.GetFileName(table)&&!infoLabel.Text.Contains(nameLabel.Text),"filename not separated from details");
            Check(nameLabel.ForeColor!=infoLabel.ForeColor&&infoLabel.Padding.Top>=infoLabel.Font.Height,"filename and details lack visual separation");
            Check(((ComboBox)Field(form,"mode")).SelectedIndex==1,"default is not creative loop");
            Check(((TextBox)Field(form,"length")).Text=="00:00:04","target duration not populated");
            ((TextBox)Field(form,"loopStart")).Text="00:00:01";
            ((TextBox)Field(form,"loopEnd")).Text="00:00:02.5";
            ((TrackBar)Field(form,"strength")).Value=50;
            Check(((Button)Field(form,"apply")).Enabled,"style apply unavailable");
            form.Shown+=delegate{
                var apply=(Button)Field(form,"apply");
                var a=(TextBox)Field(form,"loopStart");var b=(TextBox)Field(form,"loopEnd");var duration=(TextBox)Field(form,"length");
                var status=(Label)Field(form,"status");
                a.Text="00:11:00";b.Text="00:00:02.5";apply.PerformClick();
                Check(status.Text.Contains("终点必须大于起点")&&!(bool)Field(form,"busy"),"reversed interval must be rejected before export");
                a.Text="00:00:01";b.Text="00:00:05";apply.PerformClick();
                Check(status.Text.Contains("超出颗粒表覆盖范围")&&!(bool)Field(form,"busy"),"out of range must be rejected before export");
                b.Text="bad";apply.PerformClick();
                Check(status.Text.Contains("选段终点")&&!(bool)Field(form,"busy"),"invalid time must identify the field");
                b.Text="00:00:02.5";duration.Text="0";apply.PerformClick();
                Check(status.Text.Contains("目标时长必须大于零")&&!(bool)Field(form,"busy"),"zero duration must be rejected before export");
                duration.Text="00:00:04";apply.PerformClick();
            };
            Check(form.ShowDialog(main)==DialogResult.OK,"actual workshop apply did not return OK");
            resource=(string)Prop(form,"AppliedTable");
            Check(File.Exists(resource)&&!File.Exists(resource+".meta")&&!(bool)Call(app.GetType("FilmGrainStudioPreview.WorkshopTaskTable",true),"IsBound",null,resource)&&(int)Prop(form,"AppliedStrength")==100,"ordinary table missing");
            var result=Call(core,"Read",null,resource);
            var evs=((IEnumerable)Prop(result,"Events")).Cast<object>().ToArray();
            Check(evs.Length==3&&(ulong)Field(evs[0],"Start")==0UL&&(ulong)Field(evs[2],"End")==40000000UL,"loop or final truncation wrong");
            var scaled=Field(evs[0],"Model");
            Check((int)Call(scaled.GetType(),"Field",scaled,1,2)==6,"strength not baked exactly once");
        }
        Call(mainType,"ApplyWorkshopResource",main,first,resource,100);
        Check((bool)Field(main,"independentFiles")&&(string)Field(main,"selectedAv1GrainTable")==resource,"applied editor not isolated");
        var picker=(Control)Field(main,"cmbGrainTable");
        typeof(Control).GetMethod("OnMouseEnter",Instance).Invoke(picker,new object[]{EventArgs.Empty});
        var mainTip=(ToolTip)Field(main,"lutToolTip");
        Check(mainTip.GetToolTip(picker)==resource,"main table path tooltip missing");
        var popupHint=(ToolTip)Field(picker,"popupHint");
        var popupText=(Func<int,string>)Field(picker,"popupItemHint");
        var combo=(ComboBox)picker;
        Check(popupHint.OwnerDraw&&popupText(combo.SelectedIndex)==resource,"expanded table hint not registered");
        var displayed=(IEnumerable)Field(main,"displayedAv1GrainTableFiles");
        int itemIndex=0;
        foreach(string itemPath in displayed)Check(popupText(itemIndex++)==itemPath,"expanded table hint mapped to selected instead of hovered item");
        // The native dropdown owns its own HWND; exercise hit testing on the
        // live list when shown, without changing the selected item.
        if(combo.Visible&&combo.Enabled){
            int selected=combo.SelectedIndex;
            combo.DroppedDown=true;Application.DoEvents();
            if(combo.DroppedDown){
                Point origin=combo.PointToScreen(Point.Empty);
                int found=-1;
                for(int dy=combo.Height;dy<combo.Height+combo.ItemHeight*2+8&&found<0;dy++)
                    found=(int)Call(combo.GetType(),"PopupItemAt",combo,new Point(origin.X+12,origin.Y+dy));
                if(found<0)for(int dy=-1;dy>-combo.ItemHeight*2-8&&found<0;dy--)
                    found=(int)Call(combo.GetType(),"PopupItemAt",combo,new Point(origin.X+12,origin.Y+dy));
                combo.DroppedDown=false;Application.DoEvents();
                Check(found>=0&&selected==combo.SelectedIndex,"native dropdown hover hit test failed or changed selection");
            }
        }
        Check(mainTip.OwnerDraw&&mainTip.GetType().Name=="ThemeToolTip"&&(bool)Call(mainTip.GetType(),"UsesDark",null,picker),"main table path tooltip does not use the dark theme");
        Check((string)Call(config.GetType(),"Get",config,"AV1_GRAIN_STRENGTH")=="100","baked strength must not be applied twice");
        using(var reopened=(Form)Activator.CreateInstance(formType,Instance,null,new object[]{root,"","",first,"zh-CN"},null)){
            Call(formType,"ConfigureApply",reopened,info,"");
            Call(mainType,"ConfigureWorkshopInitialTable",main,reopened);
            Check((string)Field(reopened,"initialTable")==resource,"current editor table not transferred");
            reopened.Show(main);
            var watch=System.Diagnostics.Stopwatch.StartNew();
            while((bool)Field(reopened,"busy")||Field(reopened,"table")==null){
                Application.DoEvents();Thread.Sleep(10);
                if(watch.Elapsed.TotalSeconds>10)throw new Exception("automatic current TBL import timed out");
            }
            Check((string)Field(reopened,"provenance")==resource&&((TrackBar)Field(reopened,"strength")).Value==100,"current table/strength not restored");
            reopened.Close();
        }
        var fresh=Activator.CreateInstance(config.GetType(),Instance,null,new object[]{root,Path.Combine(root,"FilmGrain_Config.ini")},null);
        Call(config.GetType(),"Load",fresh);
        Check((string)Call(config.GetType(),"Get",fresh,"AV1_GRAIN_STRENGTH")=="87","global strength changed");
        var catalog=app.GetType("FilmGrainStudioPreview.GrainFileCatalogCore",true);
        var scan=(IEnumerable)catalog.GetMethod("ScanAv1Tables",Static,null,new[]{typeof(string),typeof(bool)},null).Invoke(null,new object[]{Path.Combine(root,"_AV1_Grain_Tables"),true});
        var temporary=app.GetType("FilmGrainStudioPreview.WorkshopTemporaryTables",true);
        Check((bool)Call(temporary,"IsTemporary",null,resource)&&!scan.Cast<string>().Contains(resource),"Apply leaked a temporary table to the gallery");
        Call(mainType,"AddFiles",main,(object)new string[]{second});
        list.Items[0].Selected=false;list.Items[1].Selected=true;Application.DoEvents();Call(mainType,"SelectFileEditor",main);
        Check((string)Field(main,"selectedAv1GrainTable")!=resource,"new queue item inherited a temporary table");
        list.Items[1].Selected=false;list.Items[0].Selected=true;Application.DoEvents();Call(mainType,"SelectFileEditor",main);
        Check((string)Field(main,"selectedAv1GrainTable")==resource&&(string)Call(config.GetType(),"Get",config,"AV1_GRAIN_STRENGTH")=="100","per-file resource not restored");
        var requestType=app.GetType("FilmGrainStudioPreview.BridgeExecutionRequest",true);
        var taskType=app.GetType("FilmGrainStudioPreview.BridgeTaskRequest",true);
        var resultType=app.GetType("FilmGrainStudioPreview.BridgeExecutionResult",true);
        var eventType=app.GetType("FilmGrainStudioPreview.BridgeTaskItemCompletedEventArgs",true);
        object request=Activator.CreateInstance(requestType,true),task=Activator.CreateInstance(taskType,true);
        requestType.GetProperty("InputFiles",Instance).SetValue(request,new List<string>{first},null);
        var state=new Dictionary<string,string>{{"FG_MODE","AV1"},{"FG_GRAIN_ENABLED","1"},{"FG_GRAIN_ENGINE","NATIVE"},{"FG_AV1_GRAIN_MODE","TABLE"},{"FG_AV1_GRAIN_TABLE",resource}};
        requestType.GetProperty("Environment",Instance).SetValue(request,state,null);
        taskType.GetProperty("ExecutionRequest",Instance).SetValue(task,request,null);
        // An unrelated shortcut succeeds without consuming the task table.
        requestType.GetProperty("Environment",Instance).SetValue(request,new Dictionary<string,string>{{"FG_MODE","HDR-to-SDR HEVC"},{"FG_HDR_TO_SDR","1"},{"FG_GRAIN_ENABLED","0"}},null);
        object shortcutResult=Activator.CreateInstance(resultType,Instance,null,new object[]{0,false,null},null);
        Call(mainType,"OnQueueItemCompleted",main,null,Activator.CreateInstance(eventType,Instance,null,new object[]{task,shortcutResult},null));
        Application.DoEvents();Call(mainType,"PruneWorkshopTables",main);
        Check(File.Exists(resource),"HDR-to-SDR shortcut must retain unused ordinary table");
        requestType.GetProperty("Environment",Instance).SetValue(request,state,null);
        foreach(int exit in new[]{1,0})
        {
            object result=Activator.CreateInstance(resultType,Instance,null,new object[]{exit,false,null},null);
            object completed=Activator.CreateInstance(eventType,Instance,null,new object[]{task,result},null);
            Call(mainType,"OnQueueItemCompleted",main,null,completed);
            Application.DoEvents();
            Call(mainType,"PruneWorkshopTables",main);
            Check(File.Exists(resource)==(exit!=0),"failed task must retain TBL for retry and success must release it");
        }
        Check((string)Call(core,"Hash",null,table)==inputHash,"imported table changed");
        ((CheckBox)Field(main,"fileSettingsMode")).Checked=false;Application.DoEvents();
        Check((string)Call(config.GetType(),"Get",config,"AV1_GRAIN_STRENGTH")=="87","shared strength polluted");
        Console.WriteLine("PASS actual Apply, task-only TBL, timecode loop/truncated tail, baked strength, queue isolation, retry retention, success cleanup and unchanged import");
    }
    // Representative 100 MiB table, using valid full models and densely spaced
    // intervals. No GPU or long movie needed; measure only the creative editor.
    private static void CreativeLarge(string[] args)
    {
        string root=args[2];Directory.CreateDirectory(root);
        string src=Path.Combine(root,"large & ( ) ^ % ! 中文.tbl"),dst=Path.Combine(root,"edited.tbl");
        var inv=System.Globalization.CultureInfo.InvariantCulture;
        const ulong step=400000UL;
        int count=0;
        string body="p 3 7 1 9 0 1 31 73 260 41 83 380\n"+
            "sY 14 "+string.Join(" ",Enumerable.Range(0,14).Select(i=>(i*19)+" "+(12+i)).ToArray())+"\n"+
            "sCb 10 "+string.Join(" ",Enumerable.Range(0,10).Select(i=>(i*28)+" "+(18+i)).ToArray())+"\n"+
            "sCr 10 "+string.Join(" ",Enumerable.Range(0,10).Select(i=>(i*28)+" "+(20+i)).ToArray())+"\n"+
            "cY "+string.Join(" ",Enumerable.Repeat("-12",24).ToArray())+"\n"+
            "cCb "+string.Join(" ",Enumerable.Repeat("11",25).ToArray())+"\n"+
            "cCr "+string.Join(" ",Enumerable.Repeat("-9",25).ToArray())+"\n";
        try{
            using(var fs=File.Create(src))
            using(var w=new StreamWriter(fs,new System.Text.UTF8Encoding(false),65536)){
                w.Write("filmgrn1\n");
                do{
                    for(int j=0;j<1024;j++,count++){
                        ulong t=(ulong)count*step;
                        w.Write(string.Format(inv,"E {0} {1} 1 {2} 1\n",t,t+step-1,count&65535));
                        w.Write(body);
                    }
                    w.Flush();
                }while(fs.Length<100L*1024*1024);
            }
            var timer=System.Diagnostics.Stopwatch.StartNew();
            var model=Call(core,"ReadCancellable",null,src,CancellationToken.None);
            double parse=timer.Elapsed.TotalSeconds;
            Check((int)Prop(Prop(model,"Events"),"Count")==count,"large import event count");
            using(var form=(Form)Activator.CreateInstance(formType,Instance,null,new object[]{root,"","","","zh-CN"},null)){
                timer.Restart();
                Call(formType,"SetModel",form,model,null,src);
                form.Show();Application.DoEvents();
                var coverage=(Control)Field(form,"coverage");
                using(var bmp=new Bitmap(coverage.Width,coverage.Height)){
                    coverage.DrawToBitmap(bmp,new Rectangle(Point.Empty,bmp.Size));
                    double initial=timer.Elapsed.TotalSeconds;
                    timer.Restart();
                    for(int i=0;i<40;i++){
                        Call(coverage.GetType(),"Mark",coverage,(ulong)i*10000000UL);
                        coverage.DrawToBitmap(bmp,new Rectangle(Point.Empty,bmp.Size));
                    }
                    Console.WriteLine("METRIC editor initial="+initial.ToString("F3",inv)+"s; 40 cursor paints="+timer.Elapsed.TotalSeconds.ToString("F3",inv)+"s");
                }
                form.Close();
            }
            timer.Restart();
            ulong start=300UL*10000000UL,end=360UL*10000000UL,duration=125UL*10000000UL;
            Call(core,"SaveCreative",null,model,dst,1,start,end,duration,0UL,80,CancellationToken.None);
            var result=Call(core,"Read",null,dst);
            var last=Call(result.GetType(),"At",result,duration-2);
            Check(last!=null&&(ulong)Field(last,"End")<=duration,"loop tail");
            var first=Call(result.GetType(),"At",result,0UL);
            var next=Call(result.GetType(),"At",result,600000000UL);
            Check(first!=null&&next!=null&&(ushort)Field(first,"Seed")== (ushort)Field(next,"Seed"),"loop phase");
            Console.WriteLine("PASS 100 MiB standard TBL import/edit/export; bytes="+new FileInfo(src).Length+" events="+count+
                " parse="+parse.ToString("F3",inv)+"s export/reload="+timer.Elapsed.TotalSeconds.ToString("F3",inv)+
                "s peak="+System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64);
        }finally{if(File.Exists(src))File.Delete(src);if(File.Exists(dst))File.Delete(dst);}
    }
    private static void UI(string[] args)
    {
        string root=args[2];Directory.CreateDirectory(root);
        using(var main=(Form)Activator.CreateInstance(mainType,Instance,null,new object[]{true},null))
        {
            object config=Field(main,"config");
            config.GetType().GetField("configPath",Instance).SetValue(config,Path.Combine(root,"FilmGrain_Config.ini"));
            Call(config.GetType(),"Load",config);
            mainType.GetField("startupIdleStarted",Instance).SetValue(main,true);
            main.Show();main.Refresh();Application.DoEvents();
            var codec=(ComboBox)Field(main,"cmbCodec");codec.SelectedIndex=0;
            var mode=(ComboBox)Field(main,"cmbGrainMode");mode.SelectedIndex=2;
            main.Refresh();Application.DoEvents();
            Check(main.Controls.Find("GRAIN_WORKSHOP_OPEN",true).Length==1,"actual workshop entry missing");
            var workshop=(Button)main.Controls.Find("GRAIN_WORKSHOP_OPEN",true)[0];
            var preview=(Button)main.Controls.Find("GRAIN_PREVIEW_OPEN",true)[0];
            var fast=(ToolStripMenuItem)preview.ContextMenuStrip.Items[0];
            var full=(ToolStripMenuItem)preview.ContextMenuStrip.Items[1];
            bool originalFast=fast.Checked,originalFull=full.Checked;
            mainType.GetField("restoringFileEditor",Instance).SetValue(main,true);
            try
            {
                foreach(bool f in new[]{false,true})foreach(bool v in new[]{false,true})
                {
                    fast.Checked=f;full.Checked=v;main.PerformLayout();Application.DoEvents();
                    string caption=preview.Text;
                    Check(f&&!v ? caption=="预览(快速)"||caption=="Preview (Fast)" : caption=="预览(完整)"||caption=="Preview (Full)","preview menu caption mismatch");
                    Check(workshop.Parent==preview.Parent&&workshop.Size==preview.Size&&workshop.Top==preview.Top&&workshop.Right<=preview.Left,"grain header buttons not equal and aligned");
                }
                Console.WriteLine("PASS grain header equal size/alignment and all four menu states, including config restoration");
            }
            finally{fast.Checked=originalFast;full.Checked=originalFull;mainType.GetField("restoringFileEditor",Instance).SetValue(main,false);}
            foreach(string theme in new[]{"LIGHT","DARK"})
            {
                mainType.GetField("selectedThemeMode",Instance).SetValue(main,theme);
                mainType.GetMethod("ApplySelectedTheme",Instance,null,Type.EmptyTypes,null).Invoke(main,null);
                main.PerformLayout();main.Refresh();Application.DoEvents();
                Check(workshop.Size==preview.Size&&workshop.Top==preview.Top&&workshop.Right<=preview.Left,"themed grain header alignment");
                using(var header=new Bitmap(workshop.Parent.Width,workshop.Parent.Height))
                {workshop.Parent.DrawToBitmap(header,new Rectangle(Point.Empty,header.Size));header.Save(Path.Combine(root,theme+"_GrainHeader.png"));}
                string initialTarget=Path.Combine(root,"current & ( ) ^ % ! 中文.mkv");
                File.WriteAllText(initialTarget,"UI-only fixture");
                using(var form=(Form)Activator.CreateInstance(formType,Instance,null,new object[]{root,"","",initialTarget,"zh-CN"},null))
                {
                    var source=(TextBox)Field(form,"source");var target=(TextBox)Field(form,"target");var targetTime=(TextBox)Field(form,"targetTime");var modelTime=(TextBox)Field(form,"tick");
                    Check(source.Text==initialTarget&&target.Text==initialTarget,"current input not default target");
                    Call(formType,"SetCurrentTargetStart",form,12500000UL);
                    Check(targetTime.Text=="00:00:01.25"&&modelTime.Text=="0","target/model clock independence");
                    Call(mainType,"AttachOwnedTheme",null,form,main,null);
                    form.Size=form.MinimumSize;
                    bool firstLoad=false;
                    form.Load+=delegate{
                        Check(((Button)Field(form,"slideView")).AccessibleDescription=="已选择","default preview mode must be prepared before Shown");
                        Check((form.BackColor.GetBrightness()<0.35f)==(theme=="DARK"),"initial background must match owner theme");
                        Check(form.Opacity==0,"Workshop must remain hidden through initial layout");
                        firstLoad=true;
                    };
                    form.Show(main);form.Refresh();Application.DoEvents();
                    Check(firstLoad,"initial Workshop load did not execute");
                    Check(form.Opacity==1,"Workshop did not reveal after first paint");
                    Check(form.Visible&&form.IsHandleCreated,"workshop show");
                    ((Button)Field(form,"clearTarget")).PerformClick();
                    Check(target.Text==""&&targetTime.Text=="00:00:00"&&source.Text==initialTarget,"ramp changed analysis source");
                    ((Button)Field(form,"currentTarget")).PerformClick();
                    Check(target.Text==initialTarget&&targetTime.Text=="00:00:01.25"&&modelTime.Text=="0","return to current target failed");
                    foreach(string name in new[]{"analyze","import","start","end","loopStart","loopEnd","length","save","apply","cancel","close","coverage","tick","summary","currentTarget","chooseTarget","clearTarget","target","targetTime","targetTimeline","compareView","grainView","originalView","slideView","actualSize","targetRandom","positionInfo"})
                    {
                        var ctrl=(Control)Field(form,name);
                        Check(ctrl.Width>0&&ctrl.Height>0&&ctrl.Visible,"missing control "+name);
                        Check(ctrl.Left>=-2&&ctrl.Top>=-2&&ctrl.Right<=ctrl.Parent.ClientSize.Width+3&&ctrl.Bottom<=ctrl.Parent.ClientSize.Height+3,"clipped "+name+" "+ctrl.Bounds);
                    }
                    var analysisPanel=(Control)Field(form,"analysisPanel");
                    var analysisStatus=(Label)Field(form,"analysisStatus");
                    var analysisBar=(ProgressBar)Field(form,"analysisBar");
                    var analysisSummary=(Control)Field(form,"summary");
                    Check(!analysisPanel.Visible,"Analysis panel visible while idle");
                    formType.GetField("analysisWatch",Instance).SetValue(form,System.Diagnostics.Stopwatch.StartNew());
                    var progressType=app.GetType("FilmGrainStudioPreview.WorkshopAnalysisProgress",true);
                    var snapshot=Activator.CreateInstance(progressType,Instance,null,new object[]{2,240,false,0.42,80.0,120.0},null);
                    Call(formType,"PublishAnalysisProgress",form,snapshot);
                    analysisPanel.Visible=true;Call(formType,"RefreshAnalysisProgress",form);form.PerformLayout();Application.DoEvents();
                    Check(analysisPanel.Visible&&analysisPanel.Parent==analysisSummary.Parent&&analysisPanel.Top>=analysisSummary.Bottom,"Progress must follow right information");
                    Check(analysisPanel.Bottom<=analysisPanel.Parent.ClientSize.Height+2&&analysisStatus.Visible&&analysisBar.Visible,"Progress panel clipped");
                    Check(analysisBar.Value==420&&analysisStatus.Text.Contains("42.0%")&&analysisStatus.Text.Contains("80.0 fps"),"Progress presentation");
                    analysisPanel.Visible=false;formType.GetField("analysisWatch",Instance).SetValue(form,null);
                    var compare=(Button)Field(form,"compareView");var onlyGrain=(Button)Field(form,"grainView");var onlyOriginal=(Button)Field(form,"originalView");var slide=(Button)Field(form,"slideView");
                    var clean=(PictureBox)Field(form,"clean");var grain=(PictureBox)Field(form,"grain");
                    var host=(Control)Field(form,"pictureHost");
                    Control settings=(Control)Field(form,"source");
                    Check(host.RectangleToScreen(host.ClientRectangle).Right<settings.RectangleToScreen(settings.ClientRectangle).Left,"preview not left of settings");
                    Check(form.GetType().GetField("preview",Instance)==null,"obsolete refresh button remains");
                    Check(slide.Text=="滑动对比","slide translation");
                    Check(slide.AccessibleDescription=="已选择"&&(int)Field(form,"viewMode")==3&&!clean.Visible&&grain.Visible,"Workshop must open in slide mode");
                    var tick=(Control)Field(form,"tick");var position=(Control)Field(form,"positionInfo");
                    var coverage=(Control)Field(form,"coverage");var targetStrip=(Control)Field(form,"targetTimeline");
                    Check(tick.Parent==position.Parent&&tick.Parent==coverage.Parent&&coverage.Right<=tick.Left,"grain timeline and time/status not on same row");
                    Check(targetStrip.Parent==targetTime.Parent&&targetStrip.Right<=targetTime.Left,"frame timeline and time not on same row");
                    foreach(string name in new[]{"start","loopStart"}){
                        var range=(Control)Field(form,name);
                        Check(range.Parent.Controls.OfType<Label>().Any(l=>l.Text=="—"),"range separator must be em dash");
                    }
                    var targetButtons=new[]{(Control)Field(form,"currentTarget"),(Control)Field(form,"chooseTarget"),(Control)Field(form,"clearTarget")};
                    Action checkTargetRow=delegate{
                        Check(targetButtons.All(x=>x.Size==targetButtons[0].Size&&x.Top==targetButtons[0].Top),"target buttons differ in size or alignment");
                        Check(target.Height==targetButtons[0].Height&&target.Bottom==targetButtons[0].Bottom,"target path box not aligned with buttons: "+target.Bounds+" vs "+targetButtons[0].Bounds);
                        var randomFrame=(Control)Field(form,"targetRandom");
                        Check(randomFrame.Size==targetButtons[2].Size&&randomFrame.Left==targetButtons[2].Left,"random frame must match ramp");
                        Check(targetTime.Size==targetButtons[1].Size&&targetTime.Left==targetButtons[1].Left&&targetTime.Bottom==randomFrame.Bottom,"frame time must match other video and align with random");
                        var footer=new[]{"logs","save","apply","cancel","close"}.Select(n=>(Control)Field(form,n)).ToArray();
                        string[] labels={"任务日志","保存颗粒...","应用","取消","关闭"};
                        for(int i=0;i<footer.Length;i++){
                            Check(footer[i].Text==labels[i]&&footer[i].Parent==footer[0].Parent&&footer[i].Top==footer[0].Top&&footer[i].Size==footer[0].Size,"footer button mismatch "+labels[i]);
                            if(i>0)Check(footer[i-1].Right<=footer[i].Left,"footer buttons overlap");
                        }
                    };
                    checkTargetRow();
                    Size previousSize=form.Size;
                    form.Size=new Size(1600,900);form.PerformLayout();form.Refresh();Application.DoEvents();
                    position.Text="有效颗粒 · 01:08:24.6666666 – 01:08:24.7083333";
                    int requiredWidth=TextRenderer.MeasureText(position.Text,position.Font).Width;
                    // The CI desktop can cap top-level window size. Check real
                    // bounds at its actual width and separately exercise a
                    // normal 1100-pixel preview row with the same controls.
                    Control seekRow=position.Parent;
                    Check(seekRow.ClientRectangle.Contains(tick.Bounds)&&seekRow.ClientRectangle.Contains(position.Bounds)&&coverage.Width>0,"grain time row overflows actual client area");
                    var seekContainer=seekRow.Parent;Size seekSize=seekRow.Size;DockStyle seekDock=seekRow.Dock;
                    seekContainer.SuspendLayout();
                    try {
                        seekRow.Dock=DockStyle.None;seekRow.Size=new Size(1100,36);
                        Check(position.Width>=requiredWidth,"grain interval does not fit at normal preview width: "+position.Width);
                        Check(seekRow.ClientRectangle.Contains(position.Bounds)&&coverage.Right<=tick.Left&&tick.Right<=position.Left,"grain time row overlaps");
                        Check(position.Height<position.Font.Height*2,"grain interval has room for a second line");
                    }finally{seekRow.Size=seekSize;seekRow.Dock=seekDock;seekContainer.ResumeLayout(true);}
                    checkTargetRow();
                    form.Size=previousSize;form.PerformLayout();Application.DoEvents();
                    foreach(var pair in new[]{new object[]{coverage.Parent,"颗粒时间"},new object[]{targetStrip.Parent,"画面时间"},new object[]{((Control)Field(form,"strength")).Parent,"颗粒强度"}}){
                        Control row=(Control)pair[0];
                        Check(row.Controls.OfType<Label>().Any(l=>l.Text==(string)pair[1]),"missing slider caption");
                    }
                    Check(compare.Parent==onlyGrain.Parent&&compare.Parent==onlyOriginal.Parent&&compare.Parent==slide.Parent,"view buttons not grouped");
                    Check(Math.Abs(compare.Left+slide.Right-compare.Parent.ClientSize.Width)<=4,"view buttons not centered");
                    using(var a=new Bitmap(1920,1080))using(var b=new Bitmap(1920,1080)){
                        using(var ga=Graphics.FromImage(a))ga.Clear(Color.Red);
                        using(var gb=Graphics.FromImage(b))gb.Clear(Color.Blue);
                        clean.Image=new Bitmap(a);grain.Image=new Bitmap(b);
                        foreach(var size in new[]{form.MinimumSize,new Size(1280,840),new Size(1120,760),form.MinimumSize}){
                            form.Size=size;
                            foreach(var button in new[]{onlyGrain,onlyOriginal,slide,compare}){
                                button.PerformClick();form.PerformLayout();form.Refresh();Application.DoEvents();
                                Check(clean.Visible==(button==compare||button==onlyOriginal)&&grain.Visible==(button!=onlyOriginal),"incorrect exclusive preview mode");
                                Check(new[]{compare,onlyGrain,onlyOriginal,slide}.Count(x=>x.AccessibleDescription=="已选择")==1,"preview selection not exclusive");
                                if(button==compare)
                                    Check(Math.Abs(clean.Width-grain.Width)<=1&&clean.Parent.Right<=grain.Parent.Left,"side-by-side view");
                                else Check((button==onlyOriginal?clean.Parent:grain.Parent).Width==host.ClientSize.Width,"single view does not fill host");
                                foreach(string name in new[]{"save","apply","cancel","logs","close"}){
                                    Control ctrl=(Control)Field(form,name);
                                    Rectangle r=form.RectangleToClient(ctrl.RectangleToScreen(ctrl.ClientRectangle));
                                    Check(ctrl.Visible&&r.Width>0&&r.Height>0&&form.ClientRectangle.Contains(r),"footer disappeared "+name+" "+r);
                                }
                            }
                        }
                    }
                    slide.PerformClick();form.PerformLayout();Application.DoEvents();
                    // Drag the divider and inspect both sides of the actual drawn image.
                    Rectangle visible=(Rectangle)Call(grain.GetType(),"VisibleImage",grain);
                    int y=visible.Top+visible.Height/2, splitX=visible.Left+visible.Width/2, dest=visible.Left+visible.Width/4;
                    var flags=BindingFlags.Instance|BindingFlags.NonPublic;
                    Action<Control,string,MouseButtons,int,int> mouse=(c,n,mb,mx,my)=>typeof(Control).GetMethod(n,flags).Invoke(c,new object[]{new MouseEventArgs(mb,1,mx,my,0)});
                    mouse(grain,"OnMouseDown",MouseButtons.Left,splitX,y);
                    mouse(grain,"OnMouseMove",MouseButtons.Left,dest,y);
                    mouse(grain,"OnMouseUp",MouseButtons.Left,dest,y);
                    Check(Math.Abs((double)Field(form,"wipe")-0.25)<0.02,"wipe drag did not move");
                    using(var bmp=new Bitmap(grain.Width,grain.Height)){
                        grain.DrawToBitmap(bmp,new Rectangle(Point.Empty,bmp.Size));
                        Check(bmp.GetPixel(visible.Left+visible.Width/8,y).R>220&&bmp.GetPixel(visible.Left+visible.Width*3/4,y).B>220,"wipe pixel sides incorrect");
                    }
                    compare.PerformClick();
                    ((CheckBox)Field(form,"actualSize")).Checked=true;
                    int cx=clean.Width/2,cy=clean.Height/2;
                    mouse(clean,"OnMouseDown",MouseButtons.Left,cx,cy);
                    mouse(clean,"OnMouseMove",MouseButtons.Left,cx+120,cy+70);
                    mouse(clean,"OnMouseUp",MouseButtons.Left,cx+120,cy+70);
                    Check((Point)Field(clean,"Pan")==new Point(120,70)&&(Point)Field(grain,"Pan")==new Point(120,70),"native panning not synchronized");
                    mouse(clean,"OnMouseDown",MouseButtons.Left,cx,cy);
                    mouse(clean,"OnMouseMove",MouseButtons.Left,cx+10000,cy+10000);
                    mouse(clean,"OnMouseUp",MouseButtons.Left,cx+10000,cy+10000);
                    Point pan=(Point)Field(clean,"Pan");
                    Check(pan.X<1920/2&&pan.Y<1080/2&&pan==(Point)Field(grain,"Pan"),"native pan not bounded");
                    Check(clean.SizeMode==PictureBoxSizeMode.CenterImage&&grain.SizeMode==PictureBoxSizeMode.CenterImage,"native pixel view");
                    ((CheckBox)Field(form,"actualSize")).Checked=false;
                    typeof(Control).GetMethod("OnDoubleClick",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(grain,new object[]{EventArgs.Empty});
                    Check(((CheckBox)Field(form,"actualSize")).Checked,"double-click did not toggle native pixels");
                    typeof(Control).GetMethod("OnDoubleClick",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(grain,new object[]{EventArgs.Empty});
                    Check(!((CheckBox)Field(form,"actualSize")).Checked,"double-click did not return to fit");
                    Check((Point)Field(clean,"Pan")==Point.Empty&&(Point)Field(grain,"Pan")==Point.Empty,"fit should reset pan");
                    using(var bmp=new Bitmap(form.Width,form.Height))
                    {form.DrawToBitmap(bmp,new Rectangle(Point.Empty,bmp.Size));bmp.Save(Path.Combine(root,theme+".png"));}
                    Rectangle area=Screen.FromControl(form).WorkingArea;
                    int ww=Math.Max(form.MinimumSize.Width,Math.Min(1280,area.Width-24)),hh=Math.Max(form.MinimumSize.Height,Math.Min(760,area.Height-24));
                    form.Bounds=new Rectangle(area.Left+Math.Max(0,Math.Min(37,area.Width-ww)),area.Top+Math.Max(0,Math.Min(23,area.Height-hh)),ww,hh);
                    Rectangle remembered=form.Bounds;
                    form.Close();Application.DoEvents();
                    using(var reopened=(Form)Activator.CreateInstance(formType,Instance,null,new object[]{root,"","",initialTarget,"zh-CN"},null)){
                        Check(reopened.StartPosition==FormStartPosition.Manual&&reopened.Bounds==remembered,"Workshop geometry not restored: "+reopened.Bounds+" expected "+remembered);
                    }
                    File.Delete(initialTarget);
                    Console.WriteLine("PASS actual workshop window "+theme+" at minimum size; default target, independent clock, ramp and return");
                }
            }
            UiApply(main,root,config);
            main.Close();
        }
    }
    [STAThread] public static int Main(string[] args)
    {
        try
        {
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            app=Assembly.LoadFrom(Path.GetFullPath(args[1]));
            core=app.GetType("FilmGrainStudioPreview.WorkshopCore",true);
            formType=app.GetType("FilmGrainStudioPreview.NativeGrainWorkshopForm",true);
            mainType=app.GetType("FilmGrainStudioPreview.MainForm",true);
            if(args[0]=="unsaved")UnsavedContract(args[2]);else if(args[0]=="modal")ModalContract(args[2]);else if(args[0]=="progress")ProgressContract(args[2]);else if(args[0]=="core")Core(args);else if(args[0]=="clock")Clock(args);else if(args[0]=="copy")CopyRoute(args);else if(args[0]=="svtargs")SvtArgs(args);else if(args[0]=="svtroute")SvtRoute(args);else if(args[0]=="visible")Visible(args);else if(args[0]=="creative-large")CreativeLarge(args);else UI(args);
            return 0;
        }
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
