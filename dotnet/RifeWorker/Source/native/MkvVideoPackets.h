#pragma once
// Restricted reader for our own FFmpeg live Matroska video-only output.
// Not a general MKV demuxer: no lacing, encrypted/multiple tracks, unknown-size
// children or arbitrary source containers. FFmpeg performs source demuxing.
#include <algorithm>
#include <array>
#include <cstdint>
#include <cstring>
#include <functional>
#include <limits>
#include <stdexcept>
#include <string>
#include <vector>
namespace fgs {
enum class Codec:uint32_t{H264=4,HEVC=8,AV1=11};
using ReadFn=int(*)(void*,uint8_t*,uint32_t);
using PacketFn=std::function<void(const uint8_t*,uint32_t,int64_t)>;
class PacketReader {
    static constexpr uint64_t Unknown=std::numeric_limits<uint64_t>::max();
    static constexpr uint64_t MaxBlock=64ull*1024*1024;
    ReadFn readFn;void* context;
    std::array<uint8_t,65536> buf{};
    size_t bpos=0,bend=0;
    uint64_t pos=0;
    Codec codec;
    uint64_t scale=1000000,track=0;
    bool tracksSeen=false,started=false;
    int nalLen=0;
    std::vector<uint8_t> config;
    struct Element{uint32_t id;uint64_t size,end;};
    bool get(uint8_t& b){
        if(bpos==bend){
            int n=readFn(context,buf.data(),uint32_t(buf.size()));
            if(n<0||n>int(buf.size()))throw std::runtime_error("Compressed pipe read failed");
            if(!n)return false;
            bpos=0;bend=size_t(n);
        }
        b=buf[bpos++];++pos;return true;
    }
    uint8_t get(){uint8_t b;if(!get(b))throw std::runtime_error("Unexpected EOF in Matroska");return b;}
    void take(uint8_t* dst,uint64_t n){
        while(n){
            if(bpos==bend){uint8_t b=get();if(dst)*dst++=b;--n;continue;}
            size_t z=size_t(std::min<uint64_t>(n,bend-bpos));
            if(dst){std::memcpy(dst,buf.data()+bpos,z);dst+=z;}
            bpos+=z;pos+=z;n-=z;
        }
    }
    static unsigned vintLen(uint8_t b,unsigned max){
        unsigned n=1;uint8_t mask=0x80;while(n<=max&&!(b&mask)){mask>>=1;++n;}
        if(n>max)throw std::runtime_error("Invalid EBML VINT");
        return n;
    }
    uint64_t sizeVint(){
        uint8_t b=get();unsigned n=vintLen(b,8);
        uint64_t v=b&((1u<<(8-n))-1);
        for(unsigned i=1;i<n;i++)v=(v<<8)|get();
        if(v==((1ull<<(7*n))-1))return Unknown;
        return v;
    }
    bool element(Element& e,uint64_t parentEnd=Unknown){
        if(parentEnd!=Unknown){
            if(pos==parentEnd)return false;
            if(pos>parentEnd)throw std::runtime_error("EBML parent overrun");
        }
        uint8_t b;if(!get(b)){if(parentEnd!=Unknown)throw std::runtime_error("Truncated EBML parent");return false;}
        unsigned n=vintLen(b,4);uint32_t id=b;for(unsigned i=1;i<n;i++)id=(id<<8)|get();
        uint64_t size=sizeVint();
        if(size!=Unknown&&size>Unknown-pos)throw std::runtime_error("EBML size overflow");
        uint64_t end=size==Unknown?Unknown:pos+size;
        if(parentEnd!=Unknown&&(pos>parentEnd||end>parentEnd))throw std::runtime_error("EBML child outside parent");
        e={id,size,end};return true;
    }
    void skip(const Element& e){
        if(e.end==Unknown||pos>e.end)throw std::runtime_error("Unsupported EBML unknown-size child");
        take(nullptr,e.end-pos);
    }
    uint64_t integer(const Element& e){
        if(!e.size||e.size>8)throw std::runtime_error("Invalid EBML integer");
        uint64_t v=0;for(uint64_t i=0;i<e.size;i++)v=(v<<8)|get();return v;
    }
    std::vector<uint8_t> blob(const Element& e,uint64_t limit){
        if(e.size==Unknown||e.size>limit)throw std::runtime_error("Matroska data exceeds limit");
        std::vector<uint8_t> data(size_t(e.size));take(data.data(),e.size);return data;
    }
    static void annexNal(std::vector<uint8_t>& dst,const uint8_t* p,size_t n){
        if(!n||n>MaxBlock||dst.size()+n+4>MaxBlock)throw std::runtime_error("Invalid NAL size");
        dst.insert(dst.end(),{0,0,0,1});dst.insert(dst.end(),p,p+n);
    }
    static uint16_t read16(const std::vector<uint8_t>& p,size_t& off){
        if(off+2>p.size())throw std::runtime_error("Truncated codec config");
        uint16_t v=uint16_t((unsigned(p[off])<<8)|p[off+1]);off+=2;return v;
    }
    void configNal(const std::vector<uint8_t>& p,size_t& off){
        size_t n=read16(p,off);if(!n||n>p.size()-off)throw std::runtime_error("Invalid codec parameter set");
        annexNal(config,p.data()+off,n);off+=n;
    }
    void parseConfig(const std::vector<uint8_t>& p){
        if(codec==Codec::AV1){
            if(p.size()<4||p[0]!=0x81)throw std::runtime_error("Unsupported AV1CodecConfigurationRecord");
            config.assign(p.begin()+4,p.end());
            return;
        }
        if(codec==Codec::H264){
            if(p.size()<7||p[0]!=1)throw std::runtime_error("Invalid AVC configuration");
            nalLen=(p[4]&3)+1;size_t off=6;
            unsigned n=p[5]&31;for(unsigned i=0;i<n;i++)configNal(p,off);
            if(off>=p.size())throw std::runtime_error("Missing AVC PPS count");
            n=p[off++];for(unsigned i=0;i<n;i++)configNal(p,off);
        }else{
            if(p.size()<23||p[0]!=1)throw std::runtime_error("Invalid HEVC configuration");
            nalLen=(p[21]&3)+1;size_t off=23;
            for(unsigned i=0;i<p[22];i++){
                if(off>=p.size())throw std::runtime_error("Truncated HEVC array");
                ++off;unsigned n=read16(p,off);for(unsigned j=0;j<n;j++)configNal(p,off);
            }
        }
        if(config.empty()||nalLen<1||nalLen>4)throw std::runtime_error("Missing video decoder parameter sets");
    }
    void info(const Element& e){
        Element a;while(element(a,e.end)){
            if(a.id==0x2AD7B1){scale=integer(a);if(!scale||scale>1000000000ull)throw std::runtime_error("Invalid Matroska timestamp scale");}
            else skip(a);
        }
    }
    void trackEntry(const Element& e){
        uint64_t number=0,type=0;std::string id;std::vector<uint8_t> priv;
        Element a;while(element(a,e.end)){
            switch(a.id){
                case 0xD7:number=integer(a);break;
                case 0x83:type=integer(a);break;
                case 0x86:{auto v=blob(a,256);id.assign(v.begin(),v.end());break;}
                case 0x63A2:priv=blob(a,4*1024*1024);break;
                case 0x6D80:throw std::runtime_error("Content-encoded tracks not supported by packet bridge");
                default:skip(a);
            }
        }
        if(type!=1||!number||track)throw std::runtime_error("Packet bridge requires exactly one video track");
        const std::string expected=codec==Codec::AV1?"V_AV1":codec==Codec::H264?"V_MPEG4/ISO/AVC":"V_MPEGH/ISO/HEVC";
        if(id!=expected)throw std::runtime_error("Matroska video codec mismatch: "+id);
        parseConfig(priv);track=number;
    }
    void tracks(const Element& e){
        Element a;while(element(a,e.end)){if(a.id==0xAE)trackEntry(a);else skip(a);}
        if(!track)throw std::runtime_error("Missing Matroska video track");
        tracksSeen=true;
    }
    void block(const Element& e,uint64_t base,const PacketFn& emit){
        if(!tracksSeen||!track)throw std::runtime_error("Matroska block precedes track metadata");
        auto p=blob(e,MaxBlock);
        if(p.size()<5)throw std::runtime_error("Truncated Matroska block");
        unsigned n=vintLen(p[0],8);
        if(p.size()<=n+3)throw std::runtime_error("Truncated block header");
        uint64_t number=p[0]&((1u<<(8-n))-1);for(unsigned i=1;i<n;i++)number=(number<<8)|p[i];
        if(number!=track)throw std::runtime_error("Unexpected Matroska track number");
        int16_t relative=int16_t((unsigned(p[n])<<8)|p[n+1]);
        if(p[n+2]&6)throw std::runtime_error("Laced video blocks are unsupported");
        size_t off=n+3;
        // Use a wide intermediate; result is the parser's exact 10 MHz timestamp.
        __int128 ticks=(static_cast<__int128>(base)+relative)*scale/100;
        if(ticks>INT64_MAX||ticks<INT64_MIN)throw std::runtime_error("Matroska timestamp overflow");
        std::vector<uint8_t> data;
        data.reserve(p.size()+(!started?config.size():0)+32);
        if(codec==Codec::AV1){
            // Matroska may omit the temporal delimiter and store configuration OBUs
            // separately. Supply a low-overhead temporal unit delimiter per block.
            if(((p[off]>>3)&15)!=2)data.insert(data.end(),{0x12,0});
            if(!started&&!config.empty()){
                // If a temporal delimiter already exists, keep it first.
                if(data.empty()){
                    if(p[off]!=0x12||off+2>p.size()||p[off+1]!=0)throw std::runtime_error("Unsupported AV1 temporal delimiter");
                    data.insert(data.end(),{0x12,0});off+=2;
                }
                data.insert(data.end(),config.begin(),config.end());
            }
            data.insert(data.end(),p.begin()+off,p.end());
        }else{
            if(!started)data.insert(data.end(),config.begin(),config.end());
            while(off<p.size()){
                if(size_t(nalLen)>p.size()-off)throw std::runtime_error("Truncated length-prefixed NAL");
                uint32_t len=0;for(int i=0;i<nalLen;i++)len=(len<<8)|p[off++];
                if(!len||len>p.size()-off)throw std::runtime_error("Invalid length-prefixed NAL");
                annexNal(data,p.data()+off,len);off+=len;
            }
        }
        if(data.empty()||data.size()>MaxBlock)throw std::runtime_error("Compressed access unit exceeds limit");
        started=true;emit(data.data(),uint32_t(data.size()),int64_t(ticks));
    }
    void cluster(const Element& e,const PacketFn& emit){
        if(e.end==Unknown)throw std::runtime_error("Unknown-sized FFmpeg cluster not supported");
        uint64_t base=0;bool hasTime=false;Element a;
        while(element(a,e.end)){
            if(a.id==0xE7){base=integer(a);hasTime=true;}
            else if(a.id==0xA3){
                if(!hasTime)throw std::runtime_error("Cluster without timestamp");
                block(a,base,emit);
            }else if(a.id==0xA0){
                Element b;bool found=false;
                while(element(b,a.end)){
                    if(b.id==0xA1){
                        if(found||!hasTime)throw std::runtime_error("Invalid BlockGroup");
                        block(b,base,emit);found=true;
                    }else skip(b);
                }
            }else skip(a);
        }
    }
public:
    PacketReader(ReadFn fn,void* ctx,Codec c):readFn(fn),context(ctx),codec(c){if(!fn)throw std::invalid_argument("Missing packet reader");}
    void run(const PacketFn& emit){
        Element e;
        if(!element(e)||e.id!=0x1A45DFA3)throw std::runtime_error("Not an FFmpeg Matroska stream");
        skip(e);
        if(!element(e)||e.id!=0x18538067)throw std::runtime_error("Missing Matroska segment");
        uint64_t end=e.end;
        while(element(e,end)){
            if(e.id==0x1549A966)info(e);
            else if(e.id==0x1654AE6B){if(tracksSeen)throw std::runtime_error("Repeated tracks");tracks(e);}
            else if(e.id==0x1F43B675)cluster(e,emit);
            else skip(e);
        }
        if(!started)throw std::runtime_error("No compressed video packets");
    }
};
}
