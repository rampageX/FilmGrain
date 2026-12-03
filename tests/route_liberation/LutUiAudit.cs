using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

internal static class LutUiAudit {
    const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static void Require(bool ok,string reason){if(!ok)throw new InvalidOperationException(reason);}
    static object Field(object o,string name){return o.GetType().GetField(name,I).GetValue(o);}
    static void Set(object o,string name,object value){o.GetType().GetField(name,I).SetValue(o,value);}
    static object Call(object o,string name,params object[] args){
        foreach(var m in o.GetType().GetMethods(I))if(m.Name==name&&m.GetParameters().Length==args.Length)return m.Invoke(o,args);
        throw new MissingMethodException(name);
    }
    [STAThread] static int Main(string[] args){
        try {
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            var asm=Assembly.LoadFrom(Path.GetFullPath(args[0]));
            string root=Path.Combine(Path.GetTempPath(),"FGS LUT UI & ( ) ^ % ! "+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            Environment.SetEnvironmentVariable("FGS_AUTOMATION","1");
            using(var main=(Form)Activator.CreateInstance(asm.GetType("FilmGrainStudioPreview.MainForm",true),I,null,new object[]{true},null)){
                object config=Field(main,"config");
                Set(config,"configPath",Path.Combine(root,"FilmGrain_Config.ini"));
                Call(config,"Load");
                var check=(CheckBox)Field(main,"chkLut");var mode=(Label)Field(main,"lblLutMode");
                Require(check.Text=="LUT","LUT caption differs");
                Require(check.Parent==mode.Parent&&check.ContextMenuStrip==mode.ContextMenuStrip,"mode placement/menu differs");
                bool original=check.Checked;
                foreach(string theme in new[]{"LIGHT","DARK"}){
                    Set(main,"selectedThemeMode",theme);Call(main,"ApplySelectedTheme",true);
                    foreach(string name in new[]{"GPU","CPU"}){
                        var item=(ToolStripMenuItem)check.ContextMenuStrip.Items[name=="GPU"?0:1];
                        item.PerformClick();
                        Require(mode.Text=="("+name+")","mode label differs: "+name);
                        Require(check.Checked==original,"mode selection changed LUT enable");
                        Color expected=theme=="DARK"?(name=="GPU"?Color.FromArgb(109,219,154):Color.FromArgb(255,205,40)):
                            (name=="GPU"?Color.FromArgb(42,137,82):Color.FromArgb(150,112,0));
                        Require(mode.ForeColor.ToArgb()==expected.ToArgb(),"theme mode color differs");
                        check.Parent.PerformLayout();
                        Console.WriteLine("PASS "+theme+" "+mode.Text+" "+mode.ForeColor+" layout width="+mode.Width);
                    }
                }
            }
            var galleryType=asm.GetType("FilmGrainStudioPreview.NativeLutGalleryForm",true);
            var entryType=asm.GetType("FilmGrainStudioPreview.LutGalleryEntry",true);
            string lut=Path.Combine(root,"sample.cube");File.WriteAllText(lut,"LUT_3D_SIZE 2\n");
            object entry=Activator.CreateInstance(entryType,true);
            entryType.GetProperty("LutPath").SetValue(entry,lut,null);
            using(var gallery=(Form)Activator.CreateInstance(galleryType,I,null,new object[]{root,"",root,root},null)){
                Set(gallery,"selected",entry);
                var cmd=galleryType.GetMethod("ProcessCmdKey",I);
                Require(cmd.DeclaringType==galleryType,"gallery keyboard override missing");
                object[] key={new Message(),Keys.Enter};
                Require((bool)cmd.Invoke(gallery,key),"Enter not handled");
                Require(gallery.DialogResult==DialogResult.OK&&(string)galleryType.GetProperty("SelectedLut",I).GetValue(gallery,null)==lut,"Enter did not apply selected LUT");
                Require(File.Exists(Path.Combine(root,"_LUT_GALLERY_RECENT.json")),"recent record not saved");
            }
            Console.WriteLine("PASS real gallery Enter commit; external preview opening and visual layout require interactive acceptance");
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
