using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace FilmGrainStudioPreview
{
    // Advisory stock identity only. No encoder settings, image math or implicit
    // substitutions belong here. The independent JSON catalog follows FGG names.
    internal sealed class FilmStockCatalog
    {
        public sealed class Stock
        {
            public string id { get; set; }
            public string name { get; set; }
            public bool classic { get; set; }
            public string film_type { get; set; }
            public string[] aliases { get; set; }
            public string[] approximate { get; set; }
            public string[] profiles { get; set; }
        }

        public sealed class Data
        {
            public int schema { get; set; }
            public string source { get; set; }
            public Stock[] stocks { get; set; }
        }

        // Minimal read-only subset of Spektrafilm's bundle contract. The sidecar
        // can identify a compressed LUT filename, but never enables a color route.
        public sealed class Bundle
        {
            public int schema_version { get; set; }
            public string topology { get; set; }
            public BundleStocks stocks { get; set; }
            public BundleLut[] luts { get; set; }
        }

        public sealed class BundleStocks { public string film { get; set; } }
        public sealed class BundleLut
        {
            public string role { get; set; }
            public string path { get; set; }
            public string domain { get; set; }
            public string range { get; set; }
        }

        internal sealed class Match
        {
            internal Stock Stock;
            internal bool Approximate;
        }

        internal string Source { get; private set; }
        internal IList<Stock> Stocks { get; private set; }
        private readonly Dictionary<string,Stock> exact = new Dictionary<string,Stock>(StringComparer.Ordinal);
        private readonly Dictionary<string,Stock> near = new Dictionary<string,Stock>(StringComparer.Ordinal);
        private readonly Dictionary<string,Stock> profiles = new Dictionary<string,Stock>(StringComparer.Ordinal);
        private readonly Dictionary<string,Stock> plateNames = new Dictionary<string,Stock>(StringComparer.Ordinal);
        private static readonly Regex Separation = new Regex(@"[^a-z0-9]+",RegexOptions.CultureInvariant);
        private static readonly Regex PrintSuffix = new Regex(@" (?:2383|2393|3513di)(?: [0-9a-f]{8})?$",RegexOptions.CultureInvariant);
        private static readonly Regex PlateSuffix = new Regex(@"(?: (?<engine>u[0-9]+) (?<kind>sim|overlay))?(?: (?<size>[0-9]+x[0-9]+))?(?: (?<fps>[0-9]+fps))?(?: (?<format>422hq|4444|color4444))?(?: gain[0-9]+(?: [0-9]+)?x)?(?: [0-9]+)?(?: soft)?$",RegexOptions.CultureInvariant);
        private static readonly Regex StandardSuffix = new Regex(@" (?:standard|neutral|rec ?709|bt ?709|33|65)(?: lut)?$",RegexOptions.CultureInvariant);

        internal static string Normalize(string value)
        {
            return Separation.Replace((value??"").ToLowerInvariant()," ").Trim();
        }

        private static void Add(Dictionary<string,Stock> target,string label,Stock stock)
        {
            string key=Normalize(label);
            Stock existing;
            if(key.Length==0)throw new InvalidDataException("Empty film stock label.");
            if(target.TryGetValue(key,out existing) && existing!=stock)
                throw new InvalidDataException("Ambiguous film stock label: "+label);
            target[key]=stock;
        }

        internal static FilmStockCatalog Read(string path)
        {
            var data=new JavaScriptSerializer().Deserialize<Data>(File.ReadAllText(path));
            if(data==null||data.schema!=1||data.stocks==null||data.stocks.Length==0)
                throw new InvalidDataException("Invalid film stock map.");
            var catalog=new FilmStockCatalog{Source=data.source,Stocks=Array.AsReadOnly(data.stocks)};
            var ids=new HashSet<string>(StringComparer.Ordinal);
            foreach(var stock in data.stocks)
            {
                if(stock==null||string.IsNullOrWhiteSpace(stock.id)||!ids.Add(stock.id)||string.IsNullOrWhiteSpace(stock.name))
                    throw new InvalidDataException("Invalid or duplicate film stock ID.");
                Add(catalog.exact,stock.name,stock);
                Add(catalog.plateNames,stock.name,stock);
                foreach(string alias in stock.aliases??new string[0]) Add(catalog.exact,alias,stock);
                foreach(string alias in stock.approximate??new string[0]) Add(catalog.near,alias,stock);
                foreach(string profile in stock.profiles??new string[0]) Add(catalog.profiles,profile,stock);
            }
            foreach(string label in catalog.near.Keys)
                if(catalog.exact.ContainsKey(label))throw new InvalidDataException("Conflicting exact/approximate label: "+label);
            return catalog;
        }

        internal Match ResolveLut(string lutPath,string profileId)
        {
            Stock stock;
            // Active, explicit profile identity has precedence over a temporary filename.
            if(!string.IsNullOrEmpty(profileId))
                return profiles.TryGetValue(Normalize(profileId),out stock)?new Match{Stock=stock}:null;
            if(string.IsNullOrEmpty(lutPath))return null;
            string name=Normalize(Path.GetFileNameWithoutExtension(lutPath));
            // A full stock name or explicit alias plus a known display/print suffix.
            // No fuzzy substring matching: e.g. Portra 400 is not Portra 400VC.
            name=StandardSuffix.Replace(name,"");
            name=PrintSuffix.Replace(name,"");
            if(exact.TryGetValue(name,out stock))return new Match{Stock=stock};
            if(near.TryGetValue(name,out stock))return new Match{Stock=stock,Approximate=true};
            return ResolveBundle(lutPath);
        }

        private Match ResolveBundle(string lutPath)
        {
            // Only an adjacent sidecar describing this exact combined CUBE.
            // Never interpret intermediate density/logE LUTs as display LUTs.
            try
            {
                string directory=Path.GetDirectoryName(lutPath);
                if(string.IsNullOrEmpty(directory))return null;
                var info=new FileInfo(Path.Combine(directory,"bundle.json"));
                if(!info.Exists||info.Length>2*1024*1024)return null;
                var bundle=new JavaScriptSerializer().Deserialize<Bundle>(File.ReadAllText(info.FullName));
                if(bundle==null||bundle.schema_version<1||bundle.topology!="1lut"||bundle.stocks==null||bundle.luts==null)return null;
                string file=Path.GetFileName(lutPath);
                foreach(var entry in bundle.luts)
                {
                    if(entry==null||entry.role!="combined"||entry.domain!="input_rgb"||entry.range!="output_rgb"||
                        !string.Equals(entry.path,file,StringComparison.OrdinalIgnoreCase))continue;
                    Stock stock;
                    string name=Normalize(bundle.stocks.film);
                    if(exact.TryGetValue(name,out stock))return new Match{Stock=stock};
                    if(near.TryGetValue(name,out stock))return new Match{Stock=stock,Approximate=true};
                }
            }
            catch(IOException) {}
            catch(UnauthorizedAccessException) {}
            catch(ArgumentException) {}
            catch(InvalidOperationException) {}
            return null;
        }

        internal Stock ResolvePlate(string path)
        {
            if(string.IsNullOrEmpty(path)||!string.Equals(Path.GetExtension(path),".mov",StringComparison.OrdinalIgnoreCase))return null;
            string name=Normalize(Path.GetFileNameWithoutExtension(path));
            System.Text.RegularExpressions.Match suffix=PlateSuffix.Match(name);
            if(!suffix.Success)return null; // partial, alpha, unknown formats and arbitrary names stay manual
            bool upstream=suffix.Groups["engine"].Success;
            string kind=suffix.Groups["kind"].Value,format=suffix.Groups["format"].Value;
            // Simulation never exports alpha; trimmed fps/size/format are safe
            // when its generator identity survives. Overlay still needs explicit
            // non-alpha format. Classic needs at least a size or fps marker.
            if(upstream&&kind=="overlay"&&(format!="422hq"&&format!="4444"))return null;
            if(!upstream&&(format.Length!=0||(!suffix.Groups["size"].Success&&!suffix.Groups["fps"].Success)))return null;
            if(format=="color4444"&&kind!="sim")return null;
            Stock stock;
            if(!plateNames.TryGetValue(name.Substring(0,suffix.Index),out stock))return null;
            return upstream||stock.classic?stock:null;
        }

        internal List<string> Recommend(Match match,IEnumerable<string> paths)
        {
            var found=new List<string>();
            if(match==null||paths==null)return found;
            foreach(string path in paths)
            {
                Stock stock=ResolvePlate(path);
                if(stock!=null&&stock.id==match.Stock.id)found.Add(path);
            }
            return found;
        }
    }
}
