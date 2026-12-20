using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

internal static class LutGalleryCompatibilityAudit
{
    private const BindingFlags AllStatic = BindingFlags.Static | BindingFlags.NonPublic;
    private const BindingFlags AllInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string Header = "LUT_3D_SIZE 2\n";
    private const string Nodes = "0 0 0\n1 0 0\n0 1 0\n1 1 0\n0 0 1\n1 0 1\n0 1 1\n1 1 1\n";

    private static void Require(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
        Console.WriteLine("PASS " + message);
    }

    private static void WriteCube(string path, string text)
    {
        File.WriteAllText(path, text);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(-3));
    }

    private static void ImageFile(string path)
    {
        using (var image = new Bitmap(320, 180)) {
            using (var graphics = Graphics.FromImage(image)) graphics.Clear(Color.CornflowerBlue);
            image.Save(path, ImageFormat.Jpeg);
        }
    }

    private static int RenderFixture(string executable, IList<string> arguments, string cwd,
        CancellationToken token, Action<string> log)
    {
        ImageFile(arguments[arguments.Count - 1]);
        return 0;
    }

    private static HashSet<string> GalleryNames(Type library, string root, string previews)
    {
        var rows = (IEnumerable)library.GetMethod("GalleryEntries", AllStatic).Invoke(null, new object[]{root, previews});
        var names = new HashSet<string>();
        foreach (object row in rows)
            names.Add((string)row.GetType().GetProperty("Name").GetValue(row, null));
        return names;
    }

    [STAThread]
    private static int Main(string[] args)
    {
        bool interactive = args.Length > 1 && args[1] == "--interactive";
        string workspace = Path.Combine(Path.GetTempPath(), "FGS LUT & ( ) ^ % ! " + Guid.NewGuid().ToString("N"));
        try {
            var assembly = Assembly.LoadFrom(Path.GetFullPath(args[0]));
            Type library = assembly.GetType("FilmGrainStudioPreview.NativeLibraryTools", true);
            Type canonical = assembly.GetType("FilmGrainStudioPreview.G04cLutCore", true);
            MethodInfo parse = canonical.GetMethod("TryCanonicalCube", AllStatic);
            string root = Path.Combine(workspace, "LUT");
            string previews = Path.Combine(root, "_LUT_PREVIEWS");
            Directory.CreateDirectory(previews);

            var fixtures = new Dictionary<string,string> {
                {"Compatible", Header + Nodes},
                {"Negative", Header + Nodes.Replace("0 0 0", "-0.01 0 0")},
                {"Over one", Header + Nodes.Replace("1 0 0", "1.01 0 0")},
                {"Nonfinite", Header + Nodes.Replace("1 0 0", "NaN 0 0")},
                {"Domain", Header + "DOMAIN_MAX 2 1 1\n" + Nodes},
                {"Count", Header + Nodes.Substring(6)}
            };
            foreach (var fixture in fixtures) {
                string lut = Path.Combine(root, fixture.Key + ".cube");
                WriteCube(lut, fixture.Value);
                ImageFile(Path.Combine(previews, fixture.Key + "_preview.jpg"));
                var parameters = new object[]{lut, 100, null};
                Require((bool)parse.Invoke(null, parameters) == (fixture.Key == "Compatible"),
                    "production parser: " + fixture.Key);
            }
            string negative = Path.Combine(root, "Negative.cube");
            string legacy = Path.Combine(previews, "Legacy.jpg");
            ImageFile(legacy);
            File.Delete(Path.Combine(previews, "Negative_preview.jpg"));
            var writeJson = library.GetMethod("WriteJson", AllStatic);
            writeJson.Invoke(null, new object[]{Path.Combine(previews, "_LUT_GALLERY_INDEX.json"),
                new[]{new { Name = "Negative", LutPath = negative, Relative = "Negative.cube", PreviewPath = legacy }}});
            Require(GalleryNames(library, root, previews).SetEquals(new[]{"Compatible"}), "old index and existing JPEGs cannot admit incompatible LUTs");
            string cache = Path.Combine(previews, "_LUT_GPU_COMPATIBILITY_v1.json");
            Require(File.Exists(cache), "compatibility cached to disk");
            File.SetLastWriteTimeUtc(cache, DateTime.UtcNow.AddHours(-1));
            DateTime cachedAt = File.GetLastWriteTimeUtc(cache);
            Require(GalleryNames(library, root, previews).SetEquals(new[]{"Compatible"}) &&
                File.GetLastWriteTimeUtc(cache) == cachedAt, "warm scan reuses cache without rewriting it");
            WriteCube(negative, Header + Nodes);
            Require(GalleryNames(library, root, previews).SetEquals(new[]{"Compatible","Negative"}), "edited LUT can become compatible");
            WriteCube(negative, fixtures["Negative"]);
            Require(GalleryNames(library, root, previews).SetEquals(new[]{"Compatible"}), "edited LUT can become incompatible");

            string rebuilt = Path.Combine(root, "_Rebuilt");
            string reference = Path.Combine(workspace, "reference.jpg");
            ImageFile(reference);
            var logs = new List<string>();
            var renderer = Delegate.CreateDelegate(assembly.GetType("FilmGrainStudioPreview.LibraryToolRunner", true),
                typeof(LutGalleryCompatibilityAudit).GetMethod("RenderFixture", AllStatic));
            var result = library.GetMethod("BuildPreviews", AllStatic).Invoke(null,
                new object[]{root, rebuilt, reference, "", true, false, CancellationToken.None, (Action<string>)logs.Add, renderer});
            Require((int)result.GetType().GetField("Success").GetValue(result) == 1 &&
                (int)result.GetType().GetField("Unsupported").GetValue(result) == 5 &&
                Directory.GetFiles(rebuilt, "*.jpg", SearchOption.AllDirectories).Length == 1 &&
                logs.Exists(line => line.Contains("Negative.cube") && line.Contains("GPU Normalized")),
                "rebuild renders only compatible LUTs and reports exclusions");
            Require(File.ReadAllText(negative) == fixtures["Negative"], "source LUT preserved");

            // Incremental update must refresh a pre-existing preview after LUT or reference replacement.
            string rebuiltImage = Path.Combine(rebuilt,"Compatible_preview.jpg");
            string compatibleLut = Path.Combine(root,"Compatible.cube");
            DateTime baseline = DateTime.UtcNow.AddMinutes(-10);
            File.SetLastWriteTimeUtc(compatibleLut,baseline);
            File.SetLastWriteTimeUtc(reference,baseline);
            File.SetLastWriteTimeUtc(rebuiltImage,baseline.AddMinutes(1));
            Func<object> update = delegate {
                return library.GetMethod("BuildPreviews", AllStatic).Invoke(null,
                    new object[]{root, rebuilt, reference, "", false, false, CancellationToken.None, (Action<string>)logs.Add, renderer});
            };
            Func<object,string,int> count = (value,key) => (int)value.GetType().GetField(key).GetValue(value);
            var unchanged = update();
            Require(count(unchanged,"Skipped")==1 && count(unchanged,"Success")==0 &&
                File.GetLastWriteTimeUtc(rebuiltImage)==baseline.AddMinutes(1),"unchanged preview is reused");
            File.SetLastWriteTimeUtc(compatibleLut,baseline.AddMinutes(2));
            var lutChanged = update();
            Require(count(lutChanged,"Success")==1 && count(lutChanged,"Skipped")==0 &&
                File.GetLastWriteTimeUtc(rebuiltImage)>baseline.AddMinutes(2),"same-path updated LUT refreshes old preview");
            File.SetLastWriteTimeUtc(rebuiltImage,baseline.AddMinutes(3));
            File.SetLastWriteTimeUtc(reference,baseline.AddMinutes(4));
            var referenceChanged = update();
            Require(count(referenceChanged,"Success")==1 && count(referenceChanged,"Skipped")==0 &&
                File.GetLastWriteTimeUtc(rebuiltImage)>baseline.AddMinutes(4),"updated reference refreshes old preview");
            var warm = update();
            Require(count(warm,"Skipped")==1 && count(warm,"Success")==0,"incremental update skips refreshed preview");

            if (interactive) {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                var galleryType = assembly.GetType("FilmGrainStudioPreview.NativeLutGalleryForm", true);
                MessageBox.Show("Only the original reference and the Compatible card should appear. Double-click it to open the image, then press Enter in the gallery to apply it.", "FGS LUT Gallery");
                using (var gallery = (Form)Activator.CreateInstance(galleryType, AllInstance, null,
                    new object[]{workspace, "", root, previews}, null)) {
                    Require(gallery.ShowDialog() == DialogResult.OK &&
                        (string)galleryType.GetProperty("SelectedLut", AllInstance).GetValue(gallery, null) == Path.Combine(root,"Compatible.cube"),
                        "Enter applied the compatible LUT");
                }
                Require(MessageBox.Show("Did the gallery show the original reference and only Compatible, and open its image on double-click?",
                    "FGS LUT Gallery", MessageBoxButtons.YesNo) == DialogResult.Yes, "visual gallery confirmation");
            }
            return 0;
        } catch (Exception error) {
            Console.Error.WriteLine(error);
            return 1;
        } finally {
            if (Directory.Exists(workspace)) Directory.Delete(workspace, true);
        }
    }
}
