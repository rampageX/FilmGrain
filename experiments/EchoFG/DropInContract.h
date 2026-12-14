// SPDX-License-Identifier: MIT
#pragma once
#include <cstdio>
#include <string>
#include <sstream>
#include <stdexcept>
#include <cstdint>
#include <numeric>
#include <utility>
#include <vector>
#include <algorithm>
#include <cwctype>
#include <limits>
#include "PresentationClock.h"
struct Y4m {unsigned w=0,h=0,fnum=0,fden=0,depth=0,tbNum=0,tbDen=0;std::string aspect="0:0",chroma;bool centered=false;};
inline unsigned PositiveU32(const std::wstring& s){
 if(s.empty()||!std::all_of(s.begin(),s.end(),[](wchar_t c){return c>=L'0'&&c<=L'9';}))throw std::runtime_error("Invalid integer");
 auto n=std::stoull(s);if(!n||n>1000000)throw std::runtime_error("Integer outside contract");return unsigned(n);
}
inline unsigned PositiveU32(const std::string& s){return PositiveU32(std::wstring(s.begin(),s.end()));}
inline std::pair<unsigned,unsigned> ParseRatio(const std::string& s){
 auto p=s.find(':');if(p==std::string::npos||s.find(':',p+1)!=std::string::npos)throw std::runtime_error("Invalid ratio");
 return {PositiveU32(s.substr(0,p)),PositiveU32(s.substr(p+1))};
}
inline bool ReadY4mLine(FILE* f,std::string& s,bool eofOk){
 s.clear();for(;;){int c=fgetc(f);if(c==EOF){if(eofOk&&s.empty()&&feof(f)&&!ferror(f))return false;throw std::runtime_error("Truncated Y4M header");}
 if(c=='\n')return true;if(c<32||c>126||s.size()>=4096)throw std::runtime_error("Invalid Y4M header");s.push_back(char(c));}
}
inline Y4m ParseY4m(const std::string& line,bool full){
 std::istringstream in(line);std::string t;in>>t;if(t!="YUV4MPEG2")throw std::runtime_error("Not Y4M");
 Y4m h;bool interlace=false,hasA=false,hasRange=false;
 while(in>>t){
  auto v=t.substr(1);
  switch(t[0]){
   case 'W':if(h.w)throw std::runtime_error("Duplicate W");h.w=PositiveU32(v);break;
   case 'H':if(h.h)throw std::runtime_error("Duplicate H");h.h=PositiveU32(v);break;
   case 'F':{if(h.fnum)throw std::runtime_error("Duplicate F");auto sep=v.find(':');if(sep==std::string::npos)throw std::runtime_error("Invalid Y4M rate");h.fnum=ClockRate(v.substr(0,sep));h.fden=ClockRate(v.substr(sep+1));break;}
   case 'I':if(interlace||v!="p")throw std::runtime_error("Progressive CFR Y4M required");interlace=true;break;
   case 'A':if(hasA)throw std::runtime_error("Duplicate A");hasA=true;if(v!="0:0")ParseRatio(v);h.aspect=v;break;
   case 'C':if(h.depth)throw std::runtime_error("Duplicate C");h.chroma=v;
    if(v=="420jpeg"){h.depth=8;h.centered=true;}else if(v=="420mpeg2"||v=="420"){h.depth=8;h.centered=false;}
    else if(v=="420p10"){h.depth=10;}else if(v=="420p12"){h.depth=12;}else throw std::runtime_error("Unsupported chroma/depth");break;
   case 'X':if(t.rfind("XCOLORRANGE=",0)==0){if(hasRange||t!=(full?"XCOLORRANGE=FULL":"XCOLORRANGE=LIMITED"))throw std::runtime_error("Range conflict");hasRange=true;}
    else if(t.rfind("XFGS_PTS=",0)==0){
     if(h.tbNum||t.rfind("XFGS_PTS=1:",0)!=0)throw std::runtime_error("Unsupported exact presentation protocol");
     auto sep=t.find(':',11);if(sep==std::string::npos)throw std::runtime_error("Missing source timebase");
     h.tbNum=ClockRate(t.substr(11,sep-11));h.tbDen=ClockRate(t.substr(sep+1));
    }break;
   default:throw std::runtime_error("Unknown Y4M token");
  }
 }
 if(!interlace||!h.depth||!h.fnum||h.w<64||h.h<32||h.w>3840||h.h>2160||h.w%4||h.h%2)throw std::runtime_error("Unsupported Y4M geometry/header");
 return h;
}
inline std::pair<uint64_t,uint64_t> MakeSteps(unsigned sn,unsigned sd,unsigned tn,unsigned td){
 uint64_t src=uint64_t(sn)*td,dst=uint64_t(tn)*sd,g=std::gcd(src,dst);src/=g;dst/=g;
 if(dst<=src||dst>5*src||uint64_t(tn)>240ull*td||src>1000000||dst>5000000)throw std::runtime_error("Unsupported target ratio (1x exclusive to 5x inclusive)");
 return {src,dst};
}
inline std::string OutputHeader(const Y4m& h,unsigned tn,unsigned td,bool full){
 auto gcd=std::gcd(tn,td);tn/=gcd;td/=gcd;
 return "YUV4MPEG2 W"+std::to_string(h.w)+" H"+std::to_string(h.h)+" F"+std::to_string(tn)+":"+std::to_string(td)+" Ip A"+h.aspect+" C"+(h.depth>8?"420p10":h.centered?"420jpeg":"420mpeg2")+" XCOLORRANGE="+(full?"FULL":"LIMITED")+"\n";
}
inline unsigned QuantizeP12(unsigned x,bool full,bool chroma){
 if(!full)return std::min(1023u,(x+2u)/4u);
 if(!chroma)return (x*1023u+2047u)/4095u;
 // Full-range chroma is centered at 2048 (P12) and 512 (P10).
 int d=int(x)-2048;int scaled=(d>=0?1:-1)*int((unsigned(d>=0?d:-d)*1023u+2047u)/4095u);
 return unsigned(std::clamp(512+scaled,0,1023));
}
inline void ContractSelfTest(){
 PresentationSelfTest();
 auto timed=ParseY4m("YUV4MPEG2 W64 H64 F60:1 Ip C420jpeg XFGS_PTS=1:1:15360",false);
 if(timed.tbNum!=1||timed.tbDen!=15360)throw std::runtime_error("VFR header contract");
 auto h=ParseY4m("YUV4MPEG2 W1920 H1080 F24000:1001 Ip A1:1 C420p12 XCOLORRANGE=FULL",true);
 auto s=MakeSteps(h.fnum,h.fden,60000,1001);
 if(s.first!=2||s.second!=5||OutputHeader(h,60000,1001,true)!="YUV4MPEG2 W1920 H1080 F60000:1001 Ip A1:1 C420p10 XCOLORRANGE=FULL\n")throw std::runtime_error("Y4M contract test");
 if((47*s.second)/s.first+1!=118||QuantizeP12(256,false,false)!=64||QuantizeP12(3760,false,false)!=940||QuantizeP12(4095,true,false)!=1023||QuantizeP12(2048,true,true)!=512)throw std::runtime_error("EOF / P12 contract test");
 bool rejected=false;try{ParseY4m("YUV4MPEG2 W1920 H1080 F24:1 Ip C420p10 XCOLORRANGE=LIMITED",true);}catch(const std::runtime_error&){rejected=true;}
 if(!rejected)throw std::runtime_error("Range conflict not rejected");
}

struct EchoMotionOptions { int positional=0; bool grainAware=false,bidirectional=false,probe=false; };
// The legacy positional contract is unchanged; explicit optional flags follow it.
inline EchoMotionOptions ParseEchoMotionOptions(int argc,const wchar_t* const* argv,int minimum,int maximum,bool allowProbe){
 if(argc<minimum)throw std::runtime_error("Missing EchoFG positional arguments");
 EchoMotionOptions o;int n=minimum;
 while(n<argc&&std::wstring(argv[n]).rfind(L"--",0)!=0)++n;
 if(n>maximum)throw std::runtime_error("Unexpected EchoFG positional argument");
 o.positional=n;
 for(;n<argc;++n){
  std::wstring flag=argv[n];
  if(flag==L"--grain-aware"&&!o.grainAware)o.grainAware=true;
  else if(flag==L"--bidirectional"&&!o.bidirectional)o.bidirectional=true;
  else if(flag==L"--contract-probe"&&allowProbe&&!o.probe)o.probe=true;
  else throw std::runtime_error("Unknown or duplicate EchoFG option");
 }
 return o;
}
inline void AppendEchoMotionFlags(std::vector<std::wstring>& args,const EchoMotionOptions& o){
 if(o.grainAware)args.push_back(L"--grain-aware");
 if(o.bidirectional)args.push_back(L"--bidirectional");
}
inline void EchoMotionSelfTest(){
 const wchar_t* base[]={L"Echo",L"fixed",L"--grain-aware",L"--bidirectional",L"--contract-probe"};
 auto off=ParseEchoMotionOptions(2,base,2,2,false),grain=ParseEchoMotionOptions(3,base,2,2,false),both=ParseEchoMotionOptions(5,base,2,2,true);
 const wchar_t* reverse[]={L"Echo",L"fixed",L"--bidirectional"};
 auto bi=ParseEchoMotionOptions(3,reverse,2,2,false);
 std::vector<std::wstring> args;AppendEchoMotionFlags(args,both);
 if(off.grainAware||off.bidirectional||off.probe||!grain.grainAware||grain.bidirectional||bi.grainAware||!bi.bidirectional||!both.grainAware||!both.bidirectional||!both.probe||both.positional!=2||args!=std::vector<std::wstring>{L"--grain-aware",L"--bidirectional"})throw std::runtime_error("EchoFG motion option test");
 const wchar_t* duplicate[]={L"Echo",L"fixed",L"--grain-aware",L"--grain-aware"};
 const wchar_t* unknown[]={L"Echo",L"fixed",L"--unknown"};
 const wchar_t* malformed[]={L"Echo",L"fixed",L"--bidirectional",L"cpu"};
 auto reject=[](int argc,const wchar_t* const* argv){try{ParseEchoMotionOptions(argc,argv,2,2,false);}catch(const std::runtime_error&){return;}throw std::runtime_error("EchoFG motion option accepted invalid input");};
 reject(4,duplicate);reject(3,unknown);reject(4,malformed);reject(5,base);
 const wchar_t* producer[]={L"Echo",L"fixed",L"cuda",L"p010le",L"--bidirectional"};
 auto prod=ParseEchoMotionOptions(5,producer,2,4,false);
 if(prod.positional!=4||!prod.bidirectional||prod.grainAware)throw std::runtime_error("EchoFG producer options test");
}
