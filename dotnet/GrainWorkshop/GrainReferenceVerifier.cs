using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Fgs.GrainWorkshop
{
    // Isolated GW04 verifier, not yet wired to a production route.
    // Stream trace_headers; retain only live reference slots. The caller
    // independently proves the actual decoded and demuxed presentation clock.
    internal sealed class GrainReferenceVerifier : IDisposable
    {
        private static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
        private static readonly Regex Field=new Regex(@"^\d+\s+(\w+(?:\[\d+\])?)\s+[01]+\s+=\s+(-?\d+)\s*$",RegexOptions.Compiled|RegexOptions.CultureInvariant);
        private static readonly Regex Packet=new Regex(@"^Packet:.*\bpts (-?\d+)(?:,|\.|\s|$)",RegexOptions.Compiled|RegexOptions.CultureInvariant);
        private static readonly HashSet<string> Header=new HashSet<string>(new[]{
            "show_existing_frame","frame_to_show_map_idx","frame_type","show_frame","showable_frame","order_hint","refresh_frame_flags"});
        private static readonly HashSet<string> Grain=new HashSet<string>(new[]{
            "apply_grain","grain_seed","update_grain","film_grain_params_ref_idx","num_y_points","num_cb_points","num_cr_points",
            "chroma_scaling_from_luma","grain_scaling_minus_8","ar_coeff_lag","ar_coeff_shift_minus_6","grain_scale_shift",
            "cb_mult","cb_luma_mult","cb_offset","cr_mult","cr_luma_mult","cr_offset","overlap_flag","clip_to_restricted_range"});
        private static readonly HashSet<string> Sequence=new HashSet<string>(new[]{
            "seq_profile","reduced_still_picture_header","frame_id_numbers_present_flag","operating_points_cnt_minus_1",
            "operating_point_idc[0]","enable_order_hint","timing_info_present_flag","mono_chrome","color_range","high_bitdepth"});
        private sealed class Coded
        {
            internal int Type,Range;
            internal bool Show,Showable,Presented;
            internal Dictionary<string,int> Fields;
        }
        private readonly GrainFrameClock clock;
        private readonly IList<ulong> ticks;
        private readonly GrainTable table;
        private readonly Coded[] slots=new Coded[8];
        private readonly SHA256 digest=SHA256.Create();
        private Dictionary<string,int> section;
        private string kind="";
        private int packet=-1,visible,range=-1,depth=-1,headers;
        private bool sequencePending,finished;
        internal int Shown,Hidden,Reused;
        internal long SyntaxFields;

        internal GrainReferenceVerifier(GrainFrameClock clock,GrainTable expected)
        {
            if(clock==null)throw new ArgumentNullException("clock");
            this.clock=clock;table=expected;ticks=clock.Boundaries();
        }
        private static void Need(bool ok,string message)
        {if(!ok)throw new InvalidDataException("Workshop reference proof: "+message);}
        private static int V(Dictionary<string,int> d,string key)
        {int v;Need(d.TryGetValue(key,out v),"missing "+key);return v;}
        private static bool Flag(Dictionary<string,int> d,string key)
        {int v=V(d,key);Need(v==0||v==1,"invalid "+key);return v==1;}
        private static bool IsGrain(string key)
        {
            return Grain.Contains(key)||key.StartsWith("point_y_value[",StringComparison.Ordinal)||
                key.StartsWith("point_y_scaling[",StringComparison.Ordinal)||key.StartsWith("point_cb_value[",StringComparison.Ordinal)||
                key.StartsWith("point_cb_scaling[",StringComparison.Ordinal)||key.StartsWith("point_cr_value[",StringComparison.Ordinal)||
                key.StartsWith("point_cr_scaling[",StringComparison.Ordinal)||key.StartsWith("ar_coeffs_y_plus_128[",StringComparison.Ordinal)||
                key.StartsWith("ar_coeffs_cb_plus_128[",StringComparison.Ordinal)||key.StartsWith("ar_coeffs_cr_plus_128[",StringComparison.Ordinal);
        }
        private void Hash(string row)
        {byte[] b=Encoding.ASCII.GetBytes(row+"\n");digest.TransformBlock(b,0,b.Length,b,0);}
        private void EndPacket()
        {if(packet>=0)Need(visible==1&&!sequencePending,"one presentation per packet required at "+packet);}
        private void EndSection()
        {
            var d=section;string k=kind;section=null;kind="";
            if(d==null)return;
            if(k=="S"){
                Need(V(d,"seq_profile")==0&&V(d,"reduced_still_picture_header")==0&&
                    V(d,"frame_id_numbers_present_flag")==0&&V(d,"operating_points_cnt_minus_1")==0&&
                    V(d,"operating_point_idc[0]")==0&&V(d,"enable_order_hint")==1&&
                    V(d,"timing_info_present_flag")==0&&V(d,"mono_chrome")==0,"unsupported sequence syntax");
                int r=V(d,"color_range"),b=V(d,"high_bitdepth");
                Need((r==0||r==1)&&(b==0||b==1)&&(range<0||r==range)&&(depth<0||b==depth),"range/depth changed");
                range=r;depth=b;sequencePending=true;Hash("S "+range+" "+depth);
            }else if(k=="O"){
                int t=V(d,"obu_type");
                Need(t==1||t==2||t==3||t==4||t==5||t==6||t==15,"unsupported OBU");
                Need(Flag(d,"obu_has_size_field"),"unsized OBU");
                if(Flag(d,"obu_extension_flag"))Need(V(d,"temporal_id")==0&&V(d,"spatial_id")==0,"layered OBU");
            }else if(k=="F")EndHeader(d);
        }
        private void Start(string k){EndSection();kind=k;section=new Dictionary<string,int>(StringComparer.Ordinal);}
        internal void Feed(string line)
        {
            Need(!finished,"feed after finish");
            if(line==null)return;
            int tag=line.IndexOf("[trace_headers @",StringComparison.Ordinal);if(tag<0)return;
            int close=line.IndexOf(']',tag);Need(close>=0,"invalid trace tag");
            string body=line.Substring(close+1).Trim();
            if(body.StartsWith("Packet:",StringComparison.Ordinal)){
                EndSection();EndPacket();packet++;visible=0;
                var m=Packet.Match(body);Need(m.Success,"missing packet PTS");
                long pts=long.Parse(m.Groups[1].Value,Inv);
                Need(packet<clock.Pts.Count&&pts==clock.Pts[packet],"trace/decoded PTS mismatch at "+packet);
                Hash("P "+pts.ToString(Inv));return;
            }
            if(body=="Sequence Header"){Start("S");return;}
            if(body=="Frame Header"){Need(packet>=0,"frame before packet");Start("F");return;}
            if(body=="OBU header"){Start("O");return;}
            if(body.StartsWith("Tile Group",StringComparison.Ordinal)||body=="Temporal Delimiter"||body=="Metadata")
            {EndSection();return;}
            if(section==null)return;
            var f=Field.Match(body);if(!f.Success)return;
            string key=f.Groups[1].Value;
            Need(!(kind=="F"&&key.StartsWith("ref_order_hint[",StringComparison.Ordinal)),"reference invalidation syntax");
            bool keep=kind=="F"?(Header.Contains(key)||IsGrain(key)):kind=="S"?Sequence.Contains(key):
                key=="obu_type"||key=="obu_has_size_field"||key=="obu_extension_flag"||key=="temporal_id"||key=="spatial_id";
            if(!keep)return;
            Need(!section.ContainsKey(key),"duplicate "+key);
            section.Add(key,int.Parse(f.Groups[2].Value,Inv));
        }
        private void EndHeader(Dictionary<string,int> d)
        {
            Need(range>=0,"missing sequence");Need(++headers<=2000000,"header limit");
            var fields=new Dictionary<string,int>(StringComparer.Ordinal);
            foreach(var kv in d)if(IsGrain(kv.Key))fields.Add(kv.Key,kv.Value);
            if(Flag(d,"show_existing_frame")){
                int i=V(d,"frame_to_show_map_idx");
                Need(!sequencePending&&i>=0&&i<8,"invalid reuse slot");
                var f=slots[i];
                Need(f!=null&&f.Type==1&&!f.Show&&f.Showable&&!f.Presented,"unknown or repeated presentation");
                Need(fields.Count==0,"grain on reuse header");Hash("R "+i);Reused++;Present(f);return;
            }
            int typ=V(d,"frame_type"),hint=V(d,"order_hint");bool show=Flag(d,"show_frame");
            Need((typ==0&&show)||typ==1,"unsupported frame type");
            bool showable=show?typ!=0:Flag(d,"showable_frame");
            int flags=typ==0?255:V(d,"refresh_frame_flags");
            Need(flags>=0&&flags<=255,"invalid refresh flags");
            if(headers==1||sequencePending){
                Need(typ==0&&show&&flags==255,"sequence requires shown key frame");sequencePending=false;
            }
            Hash("N "+typ+" "+(show?1:0)+" "+hint+" "+flags+" "+(showable?1:0));
            var node=new Coded{Type=typ,Range=range,Show=show,Showable=showable,Fields=fields};
            if(show)Present(node);else Hidden++;
            var gone=new HashSet<Coded>();foreach(var old in slots)if(old!=null)gone.Add(old);
            for(int i=0;i<8;i++)if((flags&(1<<i))!=0)slots[i]=node;
            foreach(var live in slots)if(live!=null)gone.Remove(live);
            foreach(var old in gone)NeverShown(old);
            if(flags==0)NeverShown(node);
        }
        private void NeverShown(Coded f)
        {
            if(!f.Presented&&table!=null)
                Need(f.Fields.Count==0||(f.Fields.Count==1&&V(f.Fields,"apply_grain")==0),"never-presented reference has active grain");
        }
        private void Present(Coded f)
        {
            Need(visible==0&&!f.Presented&&packet>=0&&packet<clock.Pts.Count,"invalid presentation");
            visible++;Shown++;f.Presented=true;
            if(table==null)return;
            var expected=Expected(table.At(ticks[packet]),f.Type,f.Range==0);
            SyntaxFields+=expected.Count;
            foreach(var kv in expected){
                int actual;bool found=f.Fields.TryGetValue(kv.Key,out actual);
                Need(found&&actual==kv.Value,"frame "+packet+" "+kv.Key+" expected "+kv.Value+" got "+(found?actual.ToString(Inv):"missing"));
            }
            Need(f.Fields.Count==expected.Count,"extra grain syntax at "+packet);
        }
        private static int[][] ModelRows(GrainModel model)
        {
            // Use actual immutable FGS model serialization in this isolated proof.
            string raw;using(var w=new StringWriter(Inv)){model.Write(w);raw=w.ToString();}
            var lines=raw.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries);
            Need(lines.Length==7,"invalid model rows");var rows=new int[7][];
            for(int i=0;i<7;i++){
                var values=lines[i].Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
                rows[i]=new int[values.Length-1];
                for(int j=1;j<values.Length;j++)rows[i][j-1]=int.Parse(values[j],Inv);
            }
            return rows;
        }
        private static Dictionary<string,int> Expected(GrainEvent e,int typ,bool limited)
        {
            var d=new Dictionary<string,int>(StringComparer.Ordinal);
            if(e==null||!e.Enabled){d.Add("apply_grain",0);return d;}
            int[][] f=ModelRows(e.Model);int[] p=f[0];int y=f[1][0],cb=f[2][0],cr=f[3][0];
            Need(y>0&&((cb>0)==(cr>0))&&(p[4]==0||(cb==0&&cr==0)),"unsupported 4:2:0 model");
            d.Add("apply_grain",1);d.Add("grain_seed",(e.Seed+10956)&65535);
            if(typ==1)d.Add("update_grain",1);
            d.Add("num_y_points",y);d.Add("chroma_scaling_from_luma",p[4]);
            if(p[4]==0){d.Add("num_cb_points",cb);d.Add("num_cr_points",cr);}
            d.Add("grain_scaling_minus_8",p[3]-8);d.Add("ar_coeff_lag",p[0]);
            d.Add("ar_coeff_shift_minus_6",p[1]-6);d.Add("grain_scale_shift",p[2]);
            d.Add("overlap_flag",p[5]);d.Add("clip_to_restricted_range",limited?1:0);
            string[] planes={"y","cb","cr"};int n=2*p[0]*(p[0]+1);
            for(int i=0;i<3;i++){
                int[] curve=f[i+1],coeff=f[i+4];string plane=planes[i];
                for(int j=0;j<curve[0];j++){
                    d.Add("point_"+plane+"_value["+j+"]",curve[1+2*j]);
                    d.Add("point_"+plane+"_scaling["+j+"]",curve[2+2*j]);
                }
                if(i==0||p[4]==1||curve[0]>0)
                    for(int j=0;j<n+(i==0?0:1);j++)d.Add("ar_coeffs_"+plane+"_plus_128["+j+"]",coeff[j]+128);
                if(i>0&&curve[0]>0){
                    int b=6+3*(i-1);d.Add(plane+"_mult",p[b]);d.Add(plane+"_luma_mult",p[b+1]);d.Add(plane+"_offset",p[b+2]);
                }
            }
            return d;
        }
        internal string Finish()
        {
            Need(!finished,"already finished");EndSection();EndPacket();
            Need(packet+1==clock.Pts.Count&&Shown==clock.Pts.Count,"final frame count mismatch");
            var live=new HashSet<Coded>();foreach(var f in slots)if(f!=null)live.Add(f);
            foreach(var f in live)NeverShown(f);
            finished=true;digest.TransformFinalBlock(new byte[0],0,0);
            return BitConverter.ToString(digest.Hash).Replace("-","").ToLowerInvariant();
        }
        public void Dispose(){digest.Dispose();}
    }
}
