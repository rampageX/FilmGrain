using System;
using System.Collections.Generic;
using System.IO;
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

    [STAThread]
    public static int Main(string[] args)
    {
        string root=Path.Combine(Path.GetTempPath(),"FGS Stock & ( ) ^ % ! "+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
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
                File.WriteAllBytes(first,new byte[0]);File.WriteAllBytes(second,new byte[0]);File.WriteAllBytes(color,new byte[0]);
                var files=new List<string>{first,second,color};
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
                Check(link.Text.EndsWith("(2)"),"Expected gray and chromatic plates: "+link.Text);
                Check((string)Get(main,"selectedGrainPlatePath")==second,"Advisory lookup changed manual selection");
                Check(!grainCheck.Checked,"Advisory lookup enabled grain");

                // Exercise the same handler invoked by the explicit recommendation menu action.
                int strength=(int)Get(main,"scannedGrainStrengthPercent");
                Call(main,"ApplyFilmStockPlate",color);
                Check(grainCheck.Checked&&(bool)Call(main,"PlateGrainSelected"),"Explicit apply did not activate plate");
                Check((string)Get(main,"selectedGrainPlatePath")==color,"Explicit apply did not select chromatic plate");
                Check((int)Get(main,"scannedGrainStrengthPercent")==strength,"Explicit apply changed strength");
                Set(main,"selectedLutPath",lut800);
                Call(main,"UpdateFilmStockRecommendation");
                Check((string)Get(main,"selectedGrainPlatePath")==color,"LUT switch overwrote plate");
                Check(link.Text.EndsWith("(1)"),"Recommendation did not update on LUT switch");
                lutCheck.Checked=false;
                Check(Get(main,"filmStockMatch")==null,"Disabled LUT retained stale recommendation");
                Console.WriteLine("PASS: advisory-only match, explicit application, strength preserved, LUT switch/manual selection protected");
            }
            return 0;
        }
        catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        finally{try{Directory.Delete(root,true);}catch{}}
    }
}
