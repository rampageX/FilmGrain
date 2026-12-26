using System;
using System.Collections.Generic;
using System.IO;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Windows.Forms;

internal static class FilmStockUiAudit
{
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    private static object Get(object o,string name){return o.GetType().GetField(name,Flags).GetValue(o);}
    private static void Set(object o,string name,object value){o.GetType().GetField(name,Flags).SetValue(o,value);}
    private static object Call(object o,string name,params object[] values)
    {
        foreach(var method in o.GetType().GetMethods(Flags))
            if(method.Name==name&&method.GetParameters().Length==values.Length)return method.Invoke(o,values);
        throw new MissingMethodException(name);
    }
    private static void Check(bool success,string reason){if(!success)throw new Exception(reason);}

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam);

    // Exercise the actual ToolStripDropDown mouse-up/dismissal pipeline, not
    // just the application handler (which missed the disposed-menu regression).
    private static void ClickMenuItem(ContextMenuStrip menu,ToolStripItem item)
    {
        Check(menu.Visible&&item.Available&&item.Enabled,"Menu item not clickable");
        Rectangle bounds=item.Bounds;
        int x=bounds.Left+bounds.Width/2,y=bounds.Top+bounds.Height/2;
        IntPtr xy=new IntPtr((y<<16)|(x&0xffff));
        IntPtr hwnd=menu.Handle;
        Cursor.Position=menu.PointToScreen(new Point(x,y));
        SendMessage(hwnd,0x0200,IntPtr.Zero,xy);
        SendMessage(hwnd,0x0201,new IntPtr(1),xy);
        SendMessage(hwnd,0x0202,IntPtr.Zero,xy);
        Check(!menu.IsDisposed,"Menu disposed during click");
        Check(!menu.Visible,"Menu did not close after click");
    }

    [STAThread]
    public static int Main(string[] args)
    {
        string root=Path.Combine(Path.GetTempPath(),"FGS Stock & ( ) ^ % ! "+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Environment.SetEnvironmentVariable("FGS_AUTOMATION","1");
            var assembly=Assembly.LoadFrom(Path.GetFullPath(args[0]));
            // Existing MainForm setup-test entry uses an isolated configuration.
            using(var main=(Form)Activator.CreateInstance(assembly.GetType("FilmGrainStudioPreview.MainForm",true),Flags,null,new object[]{true},null))
            {
                object config=Get(main,"config");
                Set(config,"configPath",Path.Combine(root,"FilmGrain_Config.ini"));
                Call(config,"Load"); Call(config,"SaveValue","GRAIN_ROOT",root);
                var codec=(ComboBox)Get(main,"cmbCodec");
                codec.SelectedIndex=1;
                var lutCheck=(CheckBox)Get(main,"chkLut");
                var grainCheck=(CheckBox)Get(main,"chkGrainEnabled");
                grainCheck.Checked=false;
                string first=Path.Combine(root,"Kodak_Portra_400_1920x1080_24fps.mov");
                string second=Path.Combine(root,"Kodak_Portra_800_1920x1080_24fps.mov");
                string color=Path.Combine(root,"Kodak_Portra_400_U140_Sim_1920x1080_24fps_Color4444_Gain4.0x.mov");
                string trimmed=Path.Combine(root,"Kodak_Portra_400_U120_Sim_1920x1080_Gain4.0x.mov");
                File.WriteAllBytes(trimmed,new byte[0]);File.WriteAllBytes(first,new byte[0]);File.WriteAllBytes(second,new byte[0]);File.WriteAllBytes(color,new byte[0]);
                var files=new List<string>{first,second,color,trimmed};
                var catalog=Get(main,"plateCatalog");
                Set(catalog,"Key",root);Set(catalog,"Ready",true);Set(catalog,"Value",files);
                var list=(List<string>)Get(main,"grainPlateFiles");list.Clear();list.AddRange(files);

                string lut400=Path.Combine(root,"Kodak Portra 400.cube");
                string lut800=Path.Combine(root,"Kodak Portra 800.cube");
                File.WriteAllText(lut400,"LUT_3D_SIZE 2\n");
                File.WriteAllText(lut800,"LUT_3D_SIZE 2\n");
                Set(main,"selectedGrainPlatePath",second);
                Set(main,"selectedLutPath",lut400);Set(main,"selectedLutSource","Gallery");
                lutCheck.Checked=true;
                Call(main,"UpdateFilmStockRecommendation");
                var link=(LinkLabel)Get(main,"filmStockRecommendation");
                Check(link.Text.EndsWith("(3)"),"Expected gray and chromatic plates: "+link.Text);
                Check((string)Get(main,"selectedGrainPlatePath")==second,"Advisory lookup changed manual selection");
                Check(!grainCheck.Checked,"Advisory lookup enabled grain");

                // Show the real window while suppressing the unrelated startup wizard.
                Set(main,"startupIdleStarted",true);
                main.Show();
                int strength=(int)Get(main,"scannedGrainStrengthPercent");
                ContextMenuStrip menu=link.ContextMenuStrip;
                Check(menu!=null,"Recommendation must own a persistent themed menu");
                foreach(string theme in new[]{"LIGHT","DARK"})
                {
                    Set(main,"selectedThemeMode",theme);Call(main,"ApplySelectedTheme",true);
                    Call(main,"OpenFilmStockRecommendation");
                    Check(menu.Visible&&menu.Items.Count==5,"Real recommendation menu did not open");
                    var reference=lutCheck.ContextMenuStrip;
                    Check(reference!=null&&menu.Renderer.GetType()==reference.Renderer.GetType()&&menu.BackColor==reference.BackColor,"Menu theme differs from LUT menu: "+theme);
                    ToolStripItem target=null;
                    foreach(ToolStripItem item in menu.Items)
                        if(item.ToolTipText==color)target=item;
                    Check(target!=null,"Chromatic menu entry missing");
                    Check(target.ForeColor==reference.Items[0].ForeColor,"Dynamic item theme differs: "+theme);
                    if(theme=="LIGHT")target=menu.Items[0];
                    ClickMenuItem(menu,target);
                    Check((string)Get(main,"selectedGrainPlatePath")==target.ToolTipText,"Mouse click did not select "+theme+" plate");
                }
                Check(link.ContextMenuStrip==menu,"Menu instance was replaced");
                Check(grainCheck.Checked&&(bool)Call(main,"PlateGrainSelected"),"Explicit apply did not activate plate");
                Check((string)Get(main,"selectedGrainPlatePath")==color,"Explicit apply did not select chromatic plate");
                Check((int)Get(main,"scannedGrainStrengthPercent")==strength,"Explicit apply changed strength");
                Set(main,"selectedLutPath",lut800);
                Call(main,"UpdateFilmStockRecommendation");
                Check((string)Get(main,"selectedGrainPlatePath")==color,"LUT switch overwrote plate");
                Check(link.Text.EndsWith("(1)"),"Recommendation did not update on LUT switch");
                var help=(LinkLabel)Get(main,"filmStockHelp");
                Check(help.Visible&&help.Text=="[?]","Stock help missing");
                string unmatched=Path.Combine(root,"unmatched.cube");
                File.WriteAllText(unmatched,"LUT_3D_SIZE 2\n");
                Set(main,"selectedLutPath",unmatched);Call(main,"UpdateFilmStockRecommendation");
                Check(help.Visible&&!link.Visible,"Help must remain available with no recommendation");
                using(var dialog=(Form)Call(main,"BuildFilmStockCatalogHelp"))
                {
                    var stocks=(ListView)dialog.Controls.Find("FGG_STOCK_LIST",true)[0];
                    Check(stocks.Items.Count==57,"Missing FGG stocks");
                    int bw=0,neg=0,rev=0;
                    foreach(ListViewItem row in stocks.Items)
                    {
                        string type=row.SubItems[1].Text;
                        if(type=="BW / NEG")bw++;
                        if(type=="C / NEG")neg++;
                        if(type=="C / REV")rev++;
                    }
                    Check(bw==15&&neg==30&&rev==12,"FGG stock classification");
                    Check(stocks.BackColor.GetBrightness()<0.4f&&stocks.ForeColor.GetBrightness()>0.5f,"Help list not dark");
                    dialog.Show(main);
                    var legend=(Label)dialog.Controls.Find("FGG_STOCK_LEGEND",true)[0];
                    foreach(Size size in new[]{dialog.Size,dialog.MinimumSize})
                    {
                        dialog.Size=size;dialog.PerformLayout();Application.DoEvents();
                        Size preferred=legend.GetPreferredSize(Size.Empty);
                        Check(legend.Width>=preferred.Width&&legend.Height<=preferred.Height+2,"Stock legend wraps/clips at "+size);
                    }
                    dialog.Close();
                }
                lutCheck.Checked=false;
                Check(help.Visible,"Help missing with LUT disabled");
                Check(Get(main,"filmStockMatch")==null,"Disabled LUT retained stale recommendation");
                Console.WriteLine("PASS: real light/dark menu mouse clicks, persistent lifetime, advisory-only match, strength preserved, LUT switch/manual selection protected");
                main.Close();
            }
            return 0;
        }
        catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        finally{try{Directory.Delete(root,true);}catch{}}
    }
}
