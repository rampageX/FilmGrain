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
    {return Call(core,"Analyze",null,ff,tools,path,a,b,scene,true,token,log);}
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
                    Check(targetTime.Text=="1.25"&&modelTime.Text=="0","target/model clock independence");
                    Call(mainType,"AttachOwnedTheme",null,form,main,null);
                    form.Size=form.MinimumSize;
                    form.Show(main);form.Refresh();Application.DoEvents();
                    Check(form.Visible&&form.IsHandleCreated,"workshop show");
                    ((Button)Field(form,"clearTarget")).PerformClick();
                    Check(target.Text==""&&targetTime.Text=="0"&&source.Text==initialTarget,"ramp changed analysis source");
                    ((Button)Field(form,"currentTarget")).PerformClick();
                    Check(target.Text==initialTarget&&targetTime.Text=="1.25"&&modelTime.Text=="0","return to current target failed");
                    foreach(string name in new[]{"analyze","import","preview","save","cancel","close","coverage","tick","summary","currentTarget","chooseTarget","clearTarget","target","targetTime"})
                    {
                        var ctrl=(Control)Field(form,name);
                        Check(ctrl.Width>0&&ctrl.Height>0&&ctrl.Visible,"missing control "+name);
                        Check(ctrl.Left>=-2&&ctrl.Top>=-2&&ctrl.Right<=ctrl.Parent.ClientSize.Width+3&&ctrl.Bottom<=ctrl.Parent.ClientSize.Height+3,"clipped "+name+" "+ctrl.Bounds);
                    }
                    using(var bmp=new Bitmap(form.Width,form.Height))
                    {form.DrawToBitmap(bmp,new Rectangle(Point.Empty,bmp.Size));bmp.Save(Path.Combine(root,theme+".png"));}
                    form.Close();Application.DoEvents();
                    File.Delete(initialTarget);
                    Console.WriteLine("PASS actual workshop window "+theme+" at minimum size; default target, independent clock, ramp and return");
                }
            }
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
            if(args[0]=="core")Core(args);else if(args[0]=="clock")Clock(args);else UI(args);
            return 0;
        }
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
