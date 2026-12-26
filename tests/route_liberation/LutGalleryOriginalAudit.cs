using System;
using System.Collections;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

internal static class LutGalleryOriginalAudit
{
    const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    const BindingFlags S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    static void Require(bool condition,string message)
    {
        if(!condition)throw new InvalidOperationException(message);
        Console.WriteLine("PASS "+message);
    }
    static object Field(object o,string name){return o.GetType().GetField(name,I).GetValue(o);}
    static void Set(object o,string name,object value){o.GetType().GetField(name,I).SetValue(o,value);}
    static void Call(object o,string name,params object[] args){o.GetType().GetMethod(name,I).Invoke(o,args);}
    static void SaveImage(string path,Color color)
    {
        using(var bmp=new Bitmap(320,180)) {
            using(var g=Graphics.FromImage(bmp))g.Clear(color);
            bmp.Save(path,ImageFormat.Jpeg);
        }
    }
    static int CountBound(IList slots)
    {
        int count=0;foreach(object slot in slots)if(Field(slot,"Entry")!=null)count++;
        return count;
    }
    [STAThread] static int Main(string[] args)
    {
        string root=Path.Combine(Path.GetTempPath(),"FGS Original & ( ) ^ % ! "+Guid.NewGuid().ToString("N"));
        try {
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            Environment.SetEnvironmentVariable("FGS_AUTOMATION","1");
            var asm=Assembly.LoadFrom(Path.GetFullPath(args[0]));
            var type=asm.GetType("FilmGrainStudioPreview.NativeLutGalleryForm",true);
            var entryType=asm.GetType("FilmGrainStudioPreview.LutGalleryEntry",true);
            var records=asm.GetType("FilmGrainStudioPreview.NativeLutRecords",true);
            string previews=Path.Combine(root,"Previews"),tools=Path.Combine(root,"_LUT_Tools");
            Directory.CreateDirectory(previews);Directory.CreateDirectory(tools);
            string original=Path.Combine(tools,"LUT_Reference_Default.jpg"),current=Path.Combine(tools,"LUT_Reference_Current.jpg");
            string preview=Path.Combine(previews,"sample.jpg");
            SaveImage(original,Color.Blue);SaveImage(preview,Color.Red);
            using(var gallery=(Form)Activator.CreateInstance(type,I,null,new object[]{root,"",root,previews},null)) {
                var entries=(IList)Field(gallery,"all");
                for(int n=0;n<25;n++){
                    string name="Sample "+n,lut=Path.Combine(root,name+".cube");
                    File.WriteAllText(lut,"LUT_3D_SIZE 2\n");
                    object entry=Activator.CreateInstance(entryType,true);
                    foreach(var item in new[]{new[]{"Name",name},new[]{"Relative",name+".cube"},new[]{"LutPath",lut},new[]{"PreviewPath",preview}})
                        entryType.GetProperty(item[0]).SetValue(entry,item[1],null);
                    entries.Add(entry);
                    records.GetMethod("Recent",S).Invoke(null,new object[]{previews,lut});
                    records.GetMethod("ToggleFavorite",S).Invoke(null,new object[]{previews,lut});
                }
                var slots=(IList)Field(gallery,"cardSlots");
                var pages=(ComboBox)Field(gallery,"pages");
                foreach(string mode in new[]{"All","Recent","Favorites"}){
                    Set(gallery,"mode",mode);Call(gallery,"Filter");
                    object reference=slots[0];var pic=(PictureBox)Field(reference,"Picture");
                    Require(slots.Count==24&&CountBound(slots)==23&&pages.Items.Count==2,mode+" first page: 1+23");
                    Require(Field(reference,"Entry")==null&&Field(reference,"Favorite")==null&&
                        (string)Field(reference,"ImagePath")==original&&pic.Image!=null,mode+" original is independent");
                    var first=Field(slots[1],"Entry");var image=pic.Image;
                    Call(gallery,"TurnPage",1);
                    Require(pages.SelectedIndex==1&&CountBound(slots)==2&&ReferenceEquals(image,pic.Image),mode+" last page: 1+2, cached reference");
                    Call(gallery,"TurnPage",1);
                    Require(pages.SelectedIndex==0&&ReferenceEquals(first,Field(slots[1],"Entry")),mode+" cyclic return");
                    Set(gallery,"selected",first);
                    typeof(Control).GetMethod("OnClick",I).Invoke(pic,new object[]{EventArgs.Empty});
                    Require(ReferenceEquals(first,Field(gallery,"selected")),mode+" reference click does not change LUT");
                }
                SaveImage(current,Color.Green);Call(gallery,"RenderPage");
                Require((string)Field(slots[0],"ImagePath")==current,"current reference supersedes default");
                var currentPic=(PictureBox)Field(slots[0],"Picture");
                var oldImage=currentPic.Image;
                File.Delete(current);SaveImage(current,Color.Yellow);
                File.SetLastWriteTimeUtc(current,DateTime.UtcNow.AddSeconds(2));
                Call(gallery,"RenderPage");
                Require(currentPic.Image!=null&&!ReferenceEquals(oldImage,currentPic.Image),"modified reference refreshed");
                ((TextBox)Field(gallery,"search")).Text="no matching LUT";
                Require(CountBound(slots)==0&&pages.Items.Count==1&&currentPic.Image!=null,"empty filter retains original only");
                // Verify real search events in All, Recent and Favorites, without
                // changing the reference slot, ordering, or folder constraints.
                string[] names={"Kodak Vision3 250D","Kodak 250D 2383","Kodak Vision3 500T","Fujifilm Eterna 250D","Agfa 250D"};
                for(int i=0;i<names.Length;i++){
                    string folder=i==1?"BornGraded":"Classic";
                    string relative=Path.Combine(folder,names[i]+".cube");
                    string lut=Path.Combine(root,relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(lut));
                    File.WriteAllText(lut,"LUT_3D_SIZE 2\n");
                    object entry=Activator.CreateInstance(entryType,true);
                    foreach(var item in new[]{new[]{"Name",names[i]},new[]{"Relative",relative},new[]{"LutPath",lut},new[]{"PreviewPath",preview}})
                        entryType.GetProperty(item[0]).SetValue(entry,item[1],null);
                    entries.Add(entry);
                    records.GetMethod("Recent",S).Invoke(null,new object[]{previews,lut});
                    records.GetMethod("ToggleFavorite",S).Invoke(null,new object[]{previews,lut});
                }
                var search=(TextBox)Field(gallery,"search");
                var folders=(ComboBox)Field(gallery,"folders");
                folders.Items.AddRange(new object[]{"All","BornGraded","Classic"});folders.SelectedIndex=0;
                foreach(string mode in new[]{"All","Recent","Favorites"}){
                    Set(gallery,"mode",mode);Call(gallery,"Filter");
                    foreach(string q in new[]{"250 K","K 250","kOdAk 250d","250--Kodak","Kodak_250"}){
                        search.Text=q;
                        Require(CountBound(slots)==2&&Field(slots[0],"Entry")==null,mode+" unordered query: "+q);
                    }
                    search.Text="250 K 2383";Require(CountBound(slots)==1,mode+" all terms required");
                    search.Text="250 K";folders.SelectedIndex=1;Require(CountBound(slots)==1,mode+" folder intersects search");
                    folders.SelectedIndex=0;
                    search.Text="250 K 500";Require(CountBound(slots)==0,mode+" missing term excluded");
                    search.Text="250 K";Require(CountBound(slots)==2,mode+" repeat search");
                }
                search.Text="no matching LUT";
                File.Delete(current);File.Delete(original);Call(gallery,"RenderPage");
                Require(currentPic.Image==null&&Field(slots[0],"ImagePath")==null,"missing reference does not display stale cache");
            }
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
        finally{if(Directory.Exists(root))Directory.Delete(root,true);}
    }
}
