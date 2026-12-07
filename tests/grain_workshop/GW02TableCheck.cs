using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;
using Fgs.GrainWorkshop;

internal static class GW02TableCheck
{
    private static readonly Encoding Utf8 = new UTF8Encoding(false,true);
    private static string Hash(string path)
    {
        using(var sha=SHA256.Create())
        using(var stream=File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    }
    private static GrainTable Read(string path)
    {
        using(var reader=new StreamReader(path,Utf8,true,65536))
            return GrainTable.Read(reader);
    }
    private static void Export(GrainTable table,string path)
    {
        using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(var writer=new StreamWriter(file,Utf8,65536))
            table.WriteForGrav1synth(writer);
    }
    private static void Check(bool ok,string message)
    { if(!ok) throw new InvalidDataException(message); }

    private static void Compare(GrainTable source,GrainTable actual)
    {
        var a=source.Events; var b=actual.Events;
        int index=0;
        foreach(GrainEvent e in a)
        {
            if(e.Start==e.End) continue;
            Check(index<b.Count,"Export lost an event at index "+index);
            GrainEvent d=b[index];
            Check(e.Start==d.Start && e.End==d.End && e.Enabled==d.Enabled && e.Seed==d.Seed,
                "Export interval/enable/seed mismatch at index "+index);
            if(e.Enabled) Check(d.Update && e.Model.SameParameters(d.Model),"Export model mismatch at index "+index);
            else Check(!d.Update,"Disabled interval carries unexpected model at index "+index);
            index++;
        }
        Check(index==b.Count,"Export contains unexpected events.");
    }

    [STAThread]
    public static int Main(string[] args)
    {
        bool interactive=args.Length==0;
        string input;
        if(interactive)
        {
            using(var dialog=new OpenFileDialog())
            {
                dialog.Title="GW02 - Select an existing grain table";
                dialog.Filter="Grain tables (*.tbl;*.txt)|*.tbl;*.txt|All files (*.*)|*.*";
                dialog.CheckFileExists=true;
                dialog.Multiselect=false;
                if(dialog.ShowDialog()!=DialogResult.OK) return 2;
                input=dialog.FileName;
            }
        }
        else input=args[0];
        string root=args.Length>1?Path.GetFullPath(args[1]):AppDomain.CurrentDomain.BaseDirectory;
        string suffix=Guid.NewGuid().ToString("N").Substring(0,10);
        string work=Path.Combine(root,".GW02_"+suffix);
        string evidence=Path.Combine(work,"evidence");
        string archive=Path.Combine(root,"Results_GW02_"+suffix+".zip");
        var report=new StringBuilder();
        Action<string> log=delegate(string line){Console.WriteLine(line);report.AppendLine(line);};
        int exit=1;
        try
        {
            Directory.CreateDirectory(evidence);
            input=Path.GetFullPath(input);
            log("GW02 authentic table contract");
            log("ToolSHA256="+Hash(System.Reflection.Assembly.GetExecutingAssembly().Location));
            log("InputName="+Path.GetFileName(input));
            log("InputBytes="+new FileInfo(input).Length.ToString(CultureInfo.InvariantCulture));
            string inputHash=Hash(input); log("InputSHA256="+inputHash);
            var clock=Stopwatch.StartNew();
            GrainTable source=Read(input);
            log("ParseMs="+clock.ElapsedMilliseconds);
            IList<GrainEvent> events=source.Events;
            int active=0,disabled=0,empty=0,gaps=0,inherited=0;
            GrainEvent sample=null;
            ulong previousEnd=0;
            foreach(GrainEvent e in events)
            {
                if(e.Start>previousEnd) gaps++;
                previousEnd=e.End;
                if(e.Start==e.End) {empty++;continue;}
                if(e.Enabled) {active++;if(!e.Update)inherited++;if(sample==null)sample=e;}
                else disabled++;
            }
            log("Events="+events.Count+" Active="+active+" Disabled="+disabled+" Empty="+empty+" Gaps="+gaps+" Inherited="+inherited);
            log("LastEnd100ns="+previousEnd);
            Check(active+disabled>0,"No nonempty interval.");
            var rng=new Random(371);
            clock.Restart();
            int probes=Math.Min(100000,Math.Max(1000,events.Count));
            int checkedProbes=0;
            for(int i=0;i<probes;i++)
            {
                GrainEvent e=events[rng.Next(events.Count)];
                if(e.Start==e.End) continue;
                ulong pos=e.Start+(e.End-e.Start)/2;
                GrainEvent found=source.At(pos);
                Check(object.ReferenceEquals(found,e),"Indexed lookup mismatch.");
                checkedProbes++;
            }
            log("SeekProbes="+checkedProbes+" SeekMs="+clock.ElapsedMilliseconds);
            string full=Path.Combine(work,"full-export.tbl");
            clock.Restart();
            Export(source,full);
            log("ExportMs="+clock.ElapsedMilliseconds+" ExportBytes="+new FileInfo(full).Length);
            log("ExportSHA256="+Hash(full));
            clock.Restart();
            GrainTable readback=Read(full);
            Compare(source,readback);
            log("ReparseAndCompareMs="+clock.ElapsedMilliseconds);
            log("PASS full export interval, enable, seed and model equivalence");
            if(sample!=null)
            {
                // A finite, short clip beginning at a known active event.
                // Do not generate another grain layer over a noisy original.
                ulong length=Math.Min(10*GrainTable.TicksPerSecond,previousEnd-sample.Start);
                ulong end=sample.Start+length;
                var crop=source.Crop(sample.Start,end);
                var scaled=crop.Scale(50);
                var loop=source.Repeat(sample.Start,end,checked(length*2),1000000);
                string a=Path.Combine(evidence,"Sample_100pct.tbl");
                string b=Path.Combine(evidence,"Sample_50pct.tbl");
                string c=Path.Combine(evidence,"Sample_Loop_100pct.tbl");
                Export(crop,a); Export(scaled,b); Export(loop,c);
                Compare(crop,Read(a)); Compare(scaled,Read(b)); Compare(loop,Read(c));
                log("SampleStart100ns="+sample.Start+" SampleLength100ns="+length);
                log("PASS sample crop, strength and loop exports");
            }
            else log("SKIP samples: table contains no active grain.");
            Check(Hash(input)==inputHash,"Input changed during the check.");
            log("PASS source unchanged");
            log("GATE=PASS");
            exit=0;
        }
        catch(Exception ex)
        {
            log("GATE=FAIL");
            log(ex.ToString());
        }
        try
        {
            Directory.CreateDirectory(evidence);
            File.WriteAllText(Path.Combine(evidence,"REPORT.txt"),report.ToString(),Utf8);
            ZipFile.CreateFromDirectory(evidence,archive,CompressionLevel.Optimal,false);
            Console.WriteLine("Results: "+archive);
        }
        catch(Exception ex)
        { Console.Error.WriteLine(ex); Console.Error.WriteLine("Evidence retained at "+evidence); exit=1; return Finish(interactive,exit); }
        try { Directory.Delete(work,true); }
        catch(Exception ex) { Console.Error.WriteLine("Temporary files retained: "+work+" : "+ex.Message); }
        return Finish(interactive,exit);
    }

    private static int Finish(bool interactive,int exit)
    {
        if(interactive) { Console.WriteLine("Press Enter to close."); Console.ReadLine(); }
        return exit;
    }
}
