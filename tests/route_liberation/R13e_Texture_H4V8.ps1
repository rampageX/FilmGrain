param([Parameter(Mandatory=$true)][string]$Exe,[Parameter(Mandatory=$true)][string]$Output,[string]$Stock)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$src=@'
using System;
using System.IO;
using System.Reflection;
public static class R13eTextureH4V8
{
    public static void Generate(string exe, string output, string stock)
    {
        try
        {
            exe=Path.GetFullPath(exe);
            output=Path.GetFullPath(output);
            string dir=Path.GetDirectoryName(output);
            Directory.CreateDirectory(dir);
            if(File.Exists(output))throw new IOException("Output already exists: "+output);
            Assembly asm=Assembly.LoadFrom(exe);
            const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic;
            if(!File.Exists(stock))
            {
                Type catalog=asm.GetType("FilmGrainStudioPreview.FilmBorderCatalogCore",true);
                catalog.GetMethod("EnsureClassic",flags).Invoke(null,new object[]{dir});
                stock=Path.Combine(dir,@"Utils\_FilmBorders\fgs_classic_black_135.png");
            }
            if(!File.Exists(stock))throw new FileNotFoundException("Classic stock missing",stock);
            Type core=asm.GetType("FilmGrainStudioPreview.FilmBorderExpandCanvasCore",true);
            object geometry=core.GetMethod("NaturalGeometry",flags).Invoke(null,new object[]{1920,1080,1680,748});
            string generated=(string)core.GetMethod("WriteTexture",flags).Invoke(null,new object[]{stock,1680,748,geometry,dir});
            File.Move(generated,output);
        }
        catch(TargetInvocationException ex)
        {
            throw new InvalidOperationException("Production texture generation failed",ex.InnerException??ex);
        }
    }
}
'@
try{
    Add-Type -TypeDefinition $src
    [R13eTextureH4V8]::Generate($Exe,$Output,$Stock)
    $img=[System.Drawing.Image]::FromFile($Output)
    try{
        if($img.Width -ne 2196 -or $img.Height -ne 1460){throw 'Unexpected expanded texture geometry'}
    }finally{$img.Dispose()}
    Write-Host ('Texture: '+$Output)
}catch{
    [Console]::Error.WriteLine($_.Exception.ToString())
    exit 1
}
exit 0
