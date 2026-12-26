using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using FilmGrainStudioPreview;

internal static class FilmStockAudit
{
    private static void Require(bool result,string text) { if(!result)throw new Exception(text); }
    private static void Lut(FilmStockCatalog c,string value,string id,bool near=false)
    {
        var m=c.ResolveLut(value,null);
        Require(m!=null&&m.Stock.id==id&&m.Approximate==near,value);
    }
    private static void Plate(FilmStockCatalog c,string value,string id)
    {
        var stock=c.ResolvePlate(value);
        Require(stock!=null&&stock.id==id,value);
    }
    public static int Main(string[] args)
    {
        var c=FilmStockCatalog.Read(args[0]);
        var data=new JavaScriptSerializer().Deserialize<FilmStockCatalog.Data>(File.ReadAllText(args[0]));
        int classic=0,bw=0,neg=0,rev=0;
        foreach(var stock in data.stocks)
        {
            if(stock.classic)classic++;
            if(stock.film_type=="bw_neg")bw++;
            else if(stock.film_type=="color_neg")neg++;
            else if(stock.film_type=="color_rev")rev++;
            else throw new Exception("Unknown FGG film type: "+stock.name);
            Lut(c,stock.name+".cube",stock.id);
            string stem=stock.name.Replace(' ','_').Replace('-','_');
            Plate(c,stem+"_U140_Sim_4096x2160_24fps_422HQ_Gain4.0x.mov",stock.id);
            Plate(c,stem+"_U140_Overlay_1920x1080_30fps_4444_2.mov",stock.id);
            Plate(c,stem+"_U140_Sim_1920x1080_24fps_Color4444.mov",stock.id);
            Plate(c,stem+"_U140_Sim_4096x2160_60fps_Color4444_Gain3.5x_2.MOV",stock.id);
            Require(c.ResolvePlate(stem+"_U140_Overlay_1920x1080_24fps_Color4444.mov")==null,"Color4444 must be Simulation");
            Require(c.ResolvePlate(stem+"_1920x1080_24fps_Color4444.mov")==null,"Color4444 must include engine identity");
            Plate(c,stem+"_U120_Sim_1920x1080_Gain4.0x.mov",stock.id);
            Plate(c,stem+"_U120_Sim_Gain4.0x.mov",stock.id);
            Plate(c,stem+"_U140_Sim_1920x1080_Color4444.mov",stock.id);
            Plate(c,stem+"_U140_Overlay_1920x1080_422HQ.mov",stock.id);
            Require(c.ResolvePlate(stem+"_U140_Overlay_1920x1080.mov")==null,"Ambiguous overlay format");
            Require(c.ResolvePlate(stem+".mov")==null,"Bare stock name");
            if(stock.classic) {
                Plate(c,stem+"_3840x2160_24fps_2_Soft.mov",stock.id);
                Plate(c,stem+"_1920x1080.mov",stock.id);
                Plate(c,stem+"_24fps.mov",stock.id);
            }
            else Require(c.ResolvePlate(stem+"_3840x2160_24fps.mov")==null,"Classic stock not supported: "+stock.name);
        }
        Require(data.stocks.Length==57&&classic==37&&bw==15&&neg==30&&rev==12,"FGG stock coverage/types");
        Plate(c,"Kodak_T_Max_400_U120_Sim_1920x1080_Gain4.0x.mov","kodak_t_max_400");
        Lut(c,"Kodak Professional Portra 400.cube","kodak_portra_400");
        Lut(c,"Fuji 400H.cube","fuji_pro_400h");
        Lut(c,"Kodak Vision3 500T + 2393.cube","kodak_vision3_500t");
        Lut(c,"Kodak_Vision3_500T_2383_a1b2c3d4.cube","kodak_vision3_500t");
        Lut(c,"Fuji Neopan Acros II 100.cube","fuji_acros_100",true);
        Lut(c,"Ilford HP5 Plus 400.cube","ilford_hp5_plus");
        Lut(c,"Agfa Vista 200.cube","agfa_vista_200");
        Lut(c,"Agfacolor Vista 200.cube","agfacolor_vista_200");
        Require(c.ResolveLut("Kodak Portra 400VC.cube",null)==null,"No emulsion collapse");
        Require(c.ResolveLut("Fuji 160C.cube",null)==null,"No ISO-only match");
        Require(c.ResolveLut("Kodak Ektachrome 100.cube",null)==null,"No ambiguous E100");
        Require(c.ResolveLut("any.cube","Eterna500_3513DI")==null,"Unsupported explicit stock");
        Require(c.ResolveLut("any.cube","Vision3_500T_2393").Stock.id=="kodak_vision3_500t","Explicit profile");
        Require(c.ResolvePlate("Kodak_Portra_400_U140_Sim_1920x1080_24fps_Alpha.mov")==null,"Alpha excluded");
        Require(c.ResolvePlate("Kodak_Portra_400_3840x2160_24fps.partial.mov")==null,"Partial excluded");
        Require(c.ResolvePlate("Kodak_Portra_400VC_3840x2160_24fps.mov")==null,"Wrong stock excluded");

        var matches=c.Recommend(c.ResolveLut("Kodak Portra 400.cube",null),new[]{
            @"D:\Film Grain & (test)\Kodak_Portra_400_3840x2160_24fps.mov",
            @"D:\Film Grain\Kodak_Portra_400_U140_Sim_1920x1080_24fps_422HQ_Gain2.0x.mov",
            @"D:\Film Grain\Kodak_Portra_400_U140_Sim_1920x1080_24fps_Color4444_Gain4.0x.mov",
            @"D:\Film Grain\Kodak_Portra_800_3840x2160_24fps.mov"});
        Require(matches.Count==3,"Multiple engines, gray and chromatic files");
        Require(c.ResolvePlate("Kodak_Portra_400_U140_Sim_1920x1080_24fps_Color4444.partial.mov")==null,"Color partial excluded");

        string temp=Path.Combine(Path.GetTempPath(),"FGS_Stock_Audit_"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try {
            string lut=Path.Combine(temp,"lut_v032_portra400_endura.cube");
            string metadata=Path.Combine(temp,"bundle.json");
            File.WriteAllText(metadata,"{\"schema_version\":1,\"topology\":\"1lut\",\"stocks\":{\"film\":\"kodak_portra_400\"},\"luts\":[{\"role\":\"combined\",\"path\":\"lut_v032_portra400_endura.cube\",\"domain\":\"input_rgb\",\"range\":\"output_rgb\"}]}");
            Lut(c,lut,"kodak_portra_400");
            Require(c.ResolveLut(Path.Combine(temp,"other.cube"),null)==null,"Unrelated CUBE");
            File.WriteAllText(metadata,File.ReadAllText(metadata).Replace("1lut","2lut"));
            Require(c.ResolveLut(lut,null)==null,"No partial topology");
            File.WriteAllText(metadata,"not json");
            Require(c.ResolveLut(lut,null)==null,"Bad metadata");
        } finally {Directory.Delete(temp,true);}
        Console.WriteLine("PASS: 57 stock IDs / 37 Classic, exact/approximate, ambiguous variants, FGG names, multi-candidate and Spektrafilm metadata");
        return 0;
    }
}
