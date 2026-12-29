// SPDX-License-Identifier: GPL-3.0-or-later
// A bounded, byte-preserving relay for raw 4:2:0 NUT video. Only the video
// payload is replaced; stream/frame headers, PTS, checksums and all other
// packets stay byte-for-byte identical. No timestamp calculation or remux.
#pragma once
#include <array>
#include <cstdint>
#include <cstdio>
#include <vector>
#include <stdexcept>
#include <functional>
#include <algorithm>
#include <cstring>
namespace fgs {
using Bytes=std::vector<uint8_t>;
inline void require(bool ok,const char* message){if(!ok)throw std::runtime_error(message);}
inline void readExact(FILE* f,uint8_t* p,size_t n){require(fread(p,1,n,f)==n,"truncated NUT");}
inline void writeExact(FILE* f,const Bytes& b){require(fwrite(b.data(),1,b.size(),f)==b.size(),"NUT output pipe failed");}
inline uint32_t crc(const Bytes& b){uint32_t v=0;for(auto x:b){v^=uint32_t(x)<<24;for(int j=0;j<8;++j)v=(v<<1)^((v&0x80000000)?0x04C11DB7:0);}return v;}
// NUT unsigned varints use up to ten bytes for uint64_t, including FFmpeg's
// unsigned representation of the negative match-time sentinel in main headers.
template<class Next> uint64_t var(Next next){uint64_t v=0;for(int i=0;i<10;++i){unsigned c=next();require(v<=(UINT64_MAX>>7),"NUT integer overflow");v=(v<<7)|(c&127);if(c<128)return v;}throw std::runtime_error("NUT integer exceeds contract");}
struct Cursor {
 const Bytes &b;size_t i=0;
 unsigned next(){require(i<b.size()-4,"truncated NUT header");return b[i++];}
 uint64_t v(){return var([&]{return next();});}
 void skip(size_t n){require(i<=b.size()-4&&n<=b.size()-4-i,"NUT header field exceeds packet");i+=n;}
};
struct VideoFormat {unsigned w=0,h=0,depth=0; size_t bytes()const{return size_t(w)*h*3/2*(depth==10?2:1);}};
struct FrameCode {uint64_t flags=8192,stream=0,mul=0,lsb=0,res=0,header=0;};
struct NutRelay {
 std::array<FrameCode,256> codes{}; std::array<unsigned,128> elision{}; unsigned streams=0,headers=1;
 std::vector<bool> streamSeen; VideoFormat fmt; unsigned video=0; size_t frames=0;
 void mainHeader(const Bytes& b){
  Cursor c{b};auto version=c.v();require(version==3||version==4,"unsupported NUT version");if(version==4)c.v();
  auto ns=c.v();require(ns>0&&ns<=256,"unsupported NUT stream count");
  if(streams)require(streams==ns,"NUT stream count changed");else{streams=unsigned(ns);streamSeen.resize(streams);}
  c.v();auto tb=c.v();require(tb>0&&tb<=1024,"invalid NUT timebases");for(size_t i=0;i<tb*2;++i)c.v();
  uint64_t mul=1,stream=0,hi=0;
  for(unsigned i=0;i<256;){
   auto flags=c.v(), fields=c.v();require(fields<=32,"invalid NUT frame code fields");
   if(fields>0)c.v();if(fields>1)mul=c.v();if(fields>2)stream=c.v();
   auto size=fields>3?c.v():0;auto res=fields>4?c.v():0;
   require(fields>5||mul>=size,"invalid NUT frame code size");
   auto count=fields>5?c.v():mul-size;if(fields>6)c.v();if(fields>7)hi=c.v();
   for(unsigned j=8;j<fields;++j)c.v();
   require(count>0&&count<=256-i-(i<=78)&&stream<streams&&hi<128&&mul<=65535&&size<=65535&&res<=255&&flags<=65535,"invalid NUT frame code table");
   for(unsigned j=0;j<count;){if(i==78){codes[i++]=FrameCode{};continue;}codes[i++]={flags,stream,mul,size+j++,res,hi};}
  }
  headers=1;elision.fill(0);
  if(c.i<b.size()-4){auto n=c.v();require(n<128,"invalid NUT elision count");headers=unsigned(n)+1;for(unsigned i=1;i<headers;++i){auto s=c.v();require(s>0&&s<=255,"invalid NUT elision header size");elision[i]=unsigned(s);c.skip(size_t(s));}}
 }
 void streamHeader(const Bytes& b){
  require(streams!=0,"NUT stream header before main header");Cursor c{b};auto id=c.v(),kind=c.v(),len=c.v();
  require(id<streams&&kind<=3&&len<=4,"invalid NUT stream header");Bytes tag;for(unsigned i=0;i<len;++i)tag.push_back(uint8_t(c.next()));
  for(int i=0;i<5;++i)c.v();auto extra=c.v();require(extra<=b.size(),"invalid NUT extradata");c.skip(size_t(extra));
  if(kind==0){
   unsigned depth=tag==Bytes{'I','4','2','0'}||tag==Bytes{'I','Y','U','V'}?8:tag==Bytes{'Y','3',11,10}?10:0;
   auto w=c.v(),h=c.v();require(depth&&w>=2&&h>=2&&w<=16384&&h<=16384&&w%2==0&&h%2==0,"NUT requires planar 8/10-bit 4:2:0 video");
   require(extra==0,"unexpected rawvideo extradata");
   if(fmt.depth)require(video==id&&fmt.w==w&&fmt.h==h&&fmt.depth==depth,"NUT video format changed or multiple video streams");
   fmt={unsigned(w),unsigned(h),depth};video=unsigned(id);
  }else if(fmt.depth)require(video!=id,"NUT stream type changed");
  streamSeen[size_t(id)]=true;
 }
 size_t run(FILE* in,FILE* out,const std::function<void(const VideoFormat&,Bytes&)>& filter){
  constexpr char magic[]="nut/multimedia container";Bytes intro(sizeof(magic));readExact(in,intro.data(),intro.size());require(!memcmp(intro.data(),magic,sizeof(magic)),"not a NUT stream");writeExact(out,intro);
  for(;;){
   int first=fgetc(in);if(first==EOF){require(feof(in)&&!ferror(in),"NUT pipe read failed");break;}
   Bytes head{uint8_t(first)};auto next=[&](){int v=fgetc(in);require(v!=EOF,"truncated NUT packet header");head.push_back(uint8_t(v));return unsigned(v);};
   auto readVar=[&](){return var(next);};
   if(first==78){
    for(int i=0;i<7;++i)next();
    uint64_t key=0;for(auto x:head)key=(key<<8)|x;
    auto n=readVar();require(n>=4&&n<=16*1024*1024,"NUT header packet exceeds contract");
    if(n>4096){for(int i=0;i<4;++i)next();require(crc(head)==0,"NUT startcode checksum mismatch");}
    Bytes body(size_t(n),0);readExact(in,body.data(),body.size());require(crc(body)==0,"NUT header checksum mismatch");
    switch(key){
     case 0x4E4D7A561F5F04ADull:mainHeader(body);break;
     case 0x4E5311405BF2F9DBull:streamHeader(body);break;
     case 0x4E4BE4ADEECA4569ull:case 0x4E58DD672F23E64Eull:case 0x4E49AB68B596BA78ull:break;
     default:throw std::runtime_error("unknown NUT startcode");
    }
    writeExact(out,head);writeExact(out,body);continue;
   }
   require(streams&&fmt.depth&&std::all_of(streamSeen.begin(),streamSeen.end(),[](bool b){return b;}),"NUT frame before complete headers");
   auto code=codes[unsigned(first)];auto flags=code.flags,stream=code.stream,size=code.lsb,hi=code.header,res=code.res;
   require(!(flags&8192),"invalid NUT frame code");
   if(flags&4096)flags^=readVar();if(flags&16)stream=readVar();if(flags&8)readVar();
   if(flags&32){auto msb=readVar();require(msb<=512*1024*1024&&code.mul<=65535,"NUT payload too large");size+=code.mul*msb;}
   if(flags&2048)readVar();if(flags&1024)hi=readVar();if(flags&128)res=readVar();
   require(res<=256&&stream<streams&&hi<headers&&size<=512*1024*1024&&!(flags&8192),"invalid NUT packet fields");
   for(unsigned i=0;i<res;++i)readVar();if(size>4096)hi=0;require(size>=elision[size_t(hi)],"invalid NUT elision");size-=elision[size_t(hi)];
   if(flags&64){for(int i=0;i<4;++i)next();require(crc(head)==0,"NUT frame header checksum mismatch");}
   Bytes payload(size_t(size),0);readExact(in,payload.data(),payload.size());
   if(stream==video){require(!(flags&(256|2))&&hi==0&&size==fmt.bytes(),"unexpected rawvideo packet format or side data");filter(fmt,payload);require(payload.size()==size,"filter changed packet size");++frames;}
   writeExact(out,head);writeExact(out,payload);require(fflush(out)==0,"NUT output flush failed");
  }
  require(frames>0,"NUT stream contains no video frames");return frames;
 }
};
}
