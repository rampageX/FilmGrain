using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Fgs.GrainWorkshop
{
    // Metadata-only writer for the clean RIFE AV1 IVF workfile. FFmpeg CBS
    // supplies the uncompressed-header bit positions; each position is bound
    // to the *actual* sized OBU and its raw bytes before any edit is allowed.
    // No encoder, demux/mux rescale, prediction changes or tile-data rewrite.
    internal sealed class RifeIvfReferenceWriter : IDisposable
    {
        private static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
        private static readonly Regex Packet=new Regex(@"^Packet: (\d+) bytes,.*\bpts (-?\d+)(?:[,\.\s]|$)",RegexOptions.Compiled|RegexOptions.CultureInvariant);
        private static readonly Regex Field=new Regex(@"^(\d+)\s+(\w+(?:\[\d+\])?)\s+([01]+)\s+=\s+(-?\d+)\s*$",RegexOptions.Compiled|RegexOptions.CultureInvariant);
        private static readonly HashSet<string> Topology=new HashSet<string>(new[]{"show_existing_frame","frame_to_show_map_idx","frame_type","show_frame","showable_frame","refresh_frame_flags","order_hint"});
        private sealed class Edit
        {
            internal int Start,Payload,End,Bit,Tile,FrameType,Target=-1;
            internal bool Sequence,Limited,Showable;
        }
        private readonly BinaryReader reader;
        private readonly byte[] header;
        private readonly IList<long> order;
        private readonly GrainTable table;
        private readonly IList<ulong> ticks;
        private readonly CancellationToken token;
        private readonly List<List<Edit>> plan=new List<List<Edit>>();
        private readonly Edit[] slots=new Edit[8];
        private readonly Queue<string> diagnostic=new Queue<string>();
        private int packet=-1,offset,obuStart,payload,obuEnd,obuType,visible,lastBit,grainBit,seqBit;
        private bool inObu,frame,sequence,tiles,existingGrain,limited,sequenceKnown;
        private long tracedSize=-1;
        private int tracedType=-1;
        private byte[] data;
        private Dictionary<string,int> fields=new Dictionary<string,int>();
        private bool finished;
        internal int Hidden,Reused,Shown;
        internal RifeIvfReferenceWriter(string input,GrainFrameClock clock,IList<long> order,GrainTable table,CancellationToken token)
        {
            this.order=order;this.table=table;this.token=token;ticks=clock.Boundaries();
            reader=new BinaryReader(new FileStream(input,FileMode.Open,FileAccess.Read,FileShare.Read));
            try{
                header=reader.ReadBytes(32);
                Need(header.Length==32&&order.Count==clock.Pts.Count,"invalid IVF header/clock");
            }catch{reader.Dispose();throw;}
        }
        private void Need(bool condition,string why)
        {
            if(!condition)throw new InvalidDataException("RIFE Workshop IVF reference write: packet "+packet+", OBU "+obuType+": "+why+
                "\nBounded header evidence: "+string.Join(" | ",diagnostic.ToArray()));
        }
        private void Note(string s)
        {if(diagnostic.Count==32)diagnostic.Dequeue();diagnostic.Enqueue(s);}
        private int V(string key)
        {int n;Need(fields.TryGetValue(key,out n),"missing "+key);return n;}
        private static int Bit(byte[] b,int bit){return (b[bit/8]>>(7-bit%8))&1;}
        private void BindBits(int pos,string bits)
        {
            Need(pos>=0&&(long)pos+bits.Length<=(long)(obuEnd-obuStart)*8,"trace position outside OBU");
            for(int i=0;i<bits.Length;i++)
                Need(Bit(data,checked(obuStart*8+pos+i))==bits[i]-'0',"trace bits do not match raw IVF OBU");
        }
        private byte[] ReadPacket(int index)
        {
            token.ThrowIfCancellationRequested();
            Need(reader.BaseStream.Length-reader.BaseStream.Position>=12,"truncated packet header");
            uint n=reader.ReadUInt32();ulong pts=reader.ReadUInt64();
            Need(n>0&&n<=int.MaxValue&&n<=reader.BaseStream.Length-reader.BaseStream.Position&&pts==(ulong)order[index],"IVF packet size/clock mismatch");
            var b=reader.ReadBytes((int)n);Need(b.Length==n,"truncated packet");return b;
        }
        private void BeginObu()
        {
            EndObu();Need(offset<data.Length,"trace has extra OBU");
            obuStart=offset;int h=data[offset++];
            obuType=(h>>3)&15;
            Need((h&0x83)==2&&(obuType==1||obuType==2||obuType==3||obuType==4||obuType==5||obuType==6||obuType==15),"unsupported or unsized OBU");
            if((h&4)!=0){Need(offset<data.Length&&data[offset]==0,"layered OBU");offset++;}
            ulong size=0;bool stop=false;
            for(int i=0;i<8;i++){
                Need(offset<data.Length,"truncated OBU LEB128");byte x=data[offset++];
                size|=(ulong)(x&127)<<(7*i);if((x&128)==0){stop=true;break;}
            }
            Need(stop&&size<=(ulong)(data.Length-offset),"invalid OBU size");
            payload=offset;obuEnd=offset+(int)size;offset=obuEnd;
            inObu=true;frame=sequence=tiles=false;lastBit=grainBit=seqBit=-1;tracedSize=-1;tracedType=-1;fields.Clear();
        }
        private void EndPacket()
        {
            if(packet<0)return;
            EndObu();Need(offset==data.Length&&visible==1,"incomplete OBU trace or not exactly one presentation");
        }
        private void Present(Edit e)
        {
            Need(visible==0&&e!=null&&e.Target<0,"unknown or repeated presentation");
            e.Target=checked((int)order[packet]);visible++;Shown++;
        }
        private void EndObu()
        {
            if(!inObu)return;
            Need(tracedType==obuType&&tracedSize==obuEnd-payload,"trace/raw OBU identity mismatch");
            if(obuType==1){
                Need(sequence&&seqBit>=0&&sequenceKnown,"sequence grain flag not traced");
                plan[packet].Add(new Edit{Start=obuStart,Payload=payload,End=obuEnd,Bit=seqBit,Sequence=true});
            }else if(obuType==3||obuType==6){
                Need(frame&&sequenceKnown,"missing frame or sequence header");
                bool reuse=V("show_existing_frame")==1;
                if(reuse){
                    int i=V("frame_to_show_map_idx");
                    Need(obuType==3&&i>=0&&i<8&&slots[i]!=null&&slots[i].Showable,"unsupported show-existing reference");
                    Present(slots[i]);Reused++;
                }else{
                    int typ=V("frame_type");bool show=V("show_frame")==1;
                    Need(typ==1||(typ==0&&show),"unsupported frame type");
                    bool showable=show||V("showable_frame")==1;
                    int flags=typ==0?255:V("refresh_frame_flags");
                    Note("p="+packet+" type="+typ+" show="+show+" hint="+V("order_hint")+" flags="+flags);
                    Need(flags>=0&&flags<=255&&lastBit>=8*(payload-obuStart),"missing frame boundary");
                    int endBit=lastBit;
                    if(existingGrain&&showable)Need(grainBit>=0&&endBit==grainBit+1,"clean stream has unexpected existing grain");
                    else Need(grainBit<0,"unexpected grain syntax");
                    int bit=grainBit>=0?grainBit:endBit;
                    int tile=(endBit+7)/8+obuStart;
                    if(obuType==6){
                        Need(tiles&&tile<obuEnd,"missing OBU_FRAME tile payload");
                        for(int i=endBit;i<(tile-obuStart)*8;i++)Need(Bit(data,obuStart*8+i)==0,"invalid frame alignment");
                    }else{
                        Need(!tiles&&endBit<(obuEnd-obuStart)*8&&Bit(data,obuStart*8+endBit)==1,"missing standalone trailing bit");
                        for(int i=endBit+1;i<(obuEnd-obuStart)*8;i++)Need(Bit(data,obuStart*8+i)==0,"invalid standalone trailing bits");
                        tile=obuEnd;
                    }
                    var edit=new Edit{Start=obuStart,Payload=payload,End=obuEnd,Bit=bit,Tile=tile,FrameType=typ,Limited=limited,Showable=showable};
                    if(show)Present(edit);else Hidden++;
                    if(typ==0)Array.Clear(slots,0,slots.Length);
                    for(int i=0;i<8;i++)if((flags&(1<<i))!=0)slots[i]=edit;
                    if(showable)plan[packet].Add(edit);
                }
            }
            inObu=false;
        }
        internal void Feed(string line)
        {
            int tag=line.IndexOf("[trace_headers @",StringComparison.Ordinal);if(tag<0)return;
            int close=line.IndexOf(']',tag);Need(close>=0,"invalid trace tag");string body=line.Substring(close+1).Trim();
            if(body.StartsWith("Packet:",StringComparison.Ordinal)){
                EndPacket();packet++;Need(packet<order.Count,"extra trace packet");
                var m=Packet.Match(body);Need(m.Success,"missing trace packet clock/size");
                data=ReadPacket(packet);
                Need(long.Parse(m.Groups[1].Value,Inv)==data.Length&&long.Parse(m.Groups[2].Value,Inv)==order[packet],"trace packet size/PTS differs from raw IVF");
                plan.Add(new List<Edit>());offset=visible=0;Note("packet "+packet+" pts "+order[packet]);return;
            }
            // FFmpeg may trace demuxer extradata before the first packet. The
            // reference verifier examines it; only actual IVF packet OBUs are edited.
            if(packet<0)return;
            if(body=="OBU header"){BeginObu();return;}
            if(!inObu)return;
            if(body=="Sequence Header"){sequence=true;return;}
            if(body=="Frame Header"){Need(!frame,"duplicate frame header in one OBU");frame=true;return;}
            if(body.StartsWith("Tile Group",StringComparison.Ordinal)){tiles=true;return;}
            var f=Field.Match(body);if(!f.Success)return;
            string k=f.Groups[2].Value,bits=f.Groups[3].Value;int pos=int.Parse(f.Groups[1].Value,Inv);
            if(k=="obu_type"){BindBits(pos,bits);tracedType=int.Parse(f.Groups[4].Value,Inv);}
            if(k=="obu_size"){BindBits(pos,bits);tracedSize=long.Parse(f.Groups[4].Value,Inv);}
            if(sequence){
                if(k=="film_grain_params_present"){BindBits(pos,bits);seqBit=pos;existingGrain=bits=="1";sequenceKnown=true;}
                if(k=="color_range"){BindBits(pos,bits);limited=bits=="0";}
            }
            if(!frame||tiles)return;
            if(k=="zero_bit"||k=="trailing_one_bit"||k=="trailing_zero_bit"){BindBits(pos,bits);return;}
            // All actual frame syntax must end at the independently traced bit
            // boundary. Verify raw bits even for fields we don't interpret.
            BindBits(pos,bits);lastBit=Math.Max(lastBit,checked(pos+bits.Length));
            if(Topology.Contains(k)){Need(!fields.ContainsKey(k),"duplicate frame field "+k);fields.Add(k,int.Parse(f.Groups[4].Value,Inv));}
            if(k=="apply_grain"){Need(bits=="0","input must be a clean encode");grainBit=pos;}
        }
        internal void Complete()
        {
            EndPacket();
            Need(packet+1==order.Count&&Shown==order.Count&&reader.BaseStream.Position==reader.BaseStream.Length,"incomplete IVF presentation clock");
            finished=true;
        }

        private sealed class Bits
        {
            private readonly List<byte> bytes=new List<byte>();
            internal int Count;
            internal void Put(int value,int width)
            {
                if(value<0||value>=(1<<width))throw new InvalidDataException("Workshop grain syntax value out of range");
                for(int i=width-1;i>=0;i--){
                    if((Count&7)==0)bytes.Add(0);
                    if(((value>>i)&1)!=0)bytes[bytes.Count-1]|=(byte)(1<<(7-(Count&7)));
                    Count++;
                }
            }
            internal void Align(){while((Count&7)!=0)Put(0,1);}
            internal byte[] Bytes(){return bytes.ToArray();}
        }
        private static void ModelBits(Bits b,GrainEvent e,int typ,bool limited)
        {
            bool active=e!=null&&e.Enabled;
            b.Put(active?1:0,1);if(!active)return;
            GrainModel m=e.Model;int y=m.Field(1,0),cb=m.Field(2,0),cr=m.Field(3,0),fromY=m.Field(0,4);
            // Match the already-qualified GW04 full-model proof and v0.2.3
            // seed/range contract, but use one model per displayed frame.
            if(y<=0||(cb>0)!=(cr>0)||(fromY!=0&&(cb!=0||cr!=0)))throw new InvalidDataException("Workshop unsupported 4:2:0 model");
            b.Put((e.Seed+10956)&65535,16);if(typ==1)b.Put(1,1);
            Action<int> curve=row=>{
                int n=m.Field(row,0);b.Put(n,4);
                for(int j=0;j<n;j++){b.Put(m.Field(row,1+j*2),8);b.Put(m.Field(row,2+j*2),8);}
            };
            curve(1);b.Put(fromY,1);if(fromY==0){curve(2);curve(3);}
            b.Put(m.Field(0,3)-8,2);int lag=m.Field(0,0);b.Put(lag,2);
            int coeff=2*lag*(lag+1);
            for(int plane=0;plane<3;plane++)if(plane==0||fromY==1||m.Field(plane+1,0)>0)
                for(int j=0;j<coeff+(plane==0?0:1);j++)b.Put(m.Field(plane+4,j)+128,8);
            b.Put(m.Field(0,1)-6,2);b.Put(m.Field(0,2),2);
            for(int i=0;i<2;i++)if(m.Field(i+2,0)>0){b.Put(m.Field(0,6+3*i),8);b.Put(m.Field(0,7+3*i),8);b.Put(m.Field(0,8+3*i),9);}
            b.Put(m.Field(0,5),1);b.Put(limited?1:0,1);
        }
        private static void Leb(Stream s,int value)
        {uint n=(uint)value;do{uint next=n>>7;s.WriteByte((byte)((n&127)|(next!=0?128u:0u)));n=next;}while(n!=0);}
        private void Rewrite(Stream stream,byte[] src,List<Edit> edits)
        {
            int last=0;
            foreach(var e in edits){
                token.ThrowIfCancellationRequested();
                Need(e.Start>=last&&e.End<=src.Length,"overlapping planned edit");
                stream.Write(src,last,e.Start-last);
                if(e.Sequence){
                    int at=e.Start+e.Bit/8;byte old=src[at];src[at]=(byte)(old|(1<<(7-e.Bit%8)));
                    stream.Write(src,e.Start,e.End-e.Start);src[at]=old;
                }else{
                    var bits=new Bits();
                    for(int i=(e.Payload-e.Start)*8;i<e.Bit;i++)bits.Put(Bit(src,e.Start*8+i),1);
                    ModelBits(bits,e.Target<0?null:table.At(ticks[e.Target]),e.FrameType,e.Limited);
                    if(((src[e.Start]>>3)&15)==3)bits.Put(1,1);
                    bits.Align();byte[] h=bits.Bytes();
                    int obuHeader=(src[e.Start]&4)!=0?2:1;
                    stream.Write(src,e.Start,obuHeader);Leb(stream,checked(h.Length+e.End-e.Tile));
                    stream.Write(h,0,h.Length);stream.Write(src,e.Tile,e.End-e.Tile);
                }
                last=e.End;
            }
            stream.Write(src,last,src.Length-last);
        }
        internal void Write(string output)
        {
            Need(finished,"plan not proved");reader.BaseStream.Position=32;
            bool owned=false;
            try{
                using(var fs=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var writer=new BinaryWriter(fs)){
                    owned=true;writer.Write(header);
                    for(int i=0;i<plan.Count;i++){
                        packet=i;var src=ReadPacket(i);
                        using(var dst=new MemoryStream()){
                            Rewrite(dst,src,plan[i]);writer.Write(checked((uint)dst.Length));writer.Write((ulong)order[i]);
                            dst.WriteTo(fs);
                        }
                    }
                    Need(reader.BaseStream.Position==reader.BaseStream.Length,"source packet count changed");
                    token.ThrowIfCancellationRequested();
                }
            }catch{if(owned)File.Delete(output);throw;}
        }
        public void Dispose(){reader.Dispose();}
    }
}
