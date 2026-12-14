// SPDX-License-Identifier: MIT
#pragma once
#include <array>
#include <cstdint>
#include <charconv>
#include <stdexcept>
#include <string>
#include <limits>

// Portable unsigned 128-bit integer (MSVC and UCRT64). Products of a
// 64-bit timestamp difference and two 32-bit rational factors fit exactly.
struct ClockWide {
 std::array<uint32_t,4> v{};
 explicit ClockWide(uint64_t n=0):v{uint32_t(n),uint32_t(n>>32),0,0}{}
 ClockWide mul(uint32_t n)const{
  ClockWide r;uint64_t carry=0;
  for(size_t i=0;i<4;++i){uint64_t p=uint64_t(v[i])*n+carry;r.v[i]=uint32_t(p);carry=p>>32;}
  if(carry)throw std::runtime_error("Presentation clock overflow");return r;
 }
 friend bool operator==(const ClockWide& a,const ClockWide& b){return a.v==b.v;}
 friend bool operator<(const ClockWide& a,const ClockWide& b){
  for(int i=3;i>=0;--i)if(a.v[i]!=b.v[i])return a.v[i]<b.v[i];return false;
 }
 friend ClockWide operator-(const ClockWide& a,const ClockWide& b){
  if(a<b)throw std::runtime_error("Negative presentation interval");
  ClockWide r;uint64_t borrow=0;
  for(size_t i=0;i<4;++i){uint64_t sub=uint64_t(b.v[i])+borrow;borrow=uint64_t(a.v[i])<sub;r.v[i]=uint32_t(uint64_t(a.v[i])-sub);}
  return r;
 }
 friend ClockWide operator+(const ClockWide& a,const ClockWide& b){
  ClockWide r;uint64_t carry=0;
  for(size_t i=0;i<4;++i){uint64_t n=uint64_t(a.v[i])+b.v[i]+carry;r.v[i]=uint32_t(n);carry=n>>32;}
  if(carry)throw std::runtime_error("Presentation clock overflow");return r;
 }
 double real()const{double r=0;for(int i=3;i>=0;--i)r=r*4294967296.0+v[i];return r;}
};
struct FrameTiming{int64_t pts=0;uint64_t duration=0;};
inline int64_t ClockInteger(const std::string& s){
 int64_t n=0;auto r=std::from_chars(s.data(),s.data()+s.size(),n);
 if(r.ec!=std::errc{}||r.ptr!=s.data()+s.size()||n==INT64_MIN)throw std::runtime_error("Invalid presentation timestamp");
 return n;
}
inline uint32_t ClockRate(const std::string& s){
 auto n=ClockInteger(s);if(n<=0||n>INT32_MAX)throw std::runtime_error("Invalid timebase");return uint32_t(n);
}
inline uint64_t Delta(int64_t a,int64_t b){
 if(a<b)throw std::runtime_error("Non-increasing source timestamp");return uint64_t(a)-uint64_t(b);
}
struct PresentationClock {
 int64_t origin;uint32_t tn,td,dn,dd;
 PresentationClock(int64_t o,uint32_t n,uint32_t d,uint32_t dstN,uint32_t dstD):origin(o),tn(n),td(d),dn(dstN),dd(dstD){
  if(!tn||!td||!dn||!dd)throw std::runtime_error("Invalid presentation clock");
 }
 ClockWide at(int64_t p)const{return ClockWide(Delta(p,origin)).mul(tn).mul(dn);}
 ClockWide output(uint64_t k)const{return ClockWide(k).mul(dd).mul(td);}
 static double fraction(ClockWide pos,ClockWide left,ClockWide right){
  if(!(left<right)||pos<left||!(pos<right))throw std::runtime_error("Invalid presentation interval");
  return (pos-left).real()/(right-left).real();
 }
 bool beforeEnd(uint64_t k,FrameTiming last,uint64_t prior,uint32_t sn,uint32_t sd)const{
  uint64_t duration=last.duration?last.duration:prior;
  if(duration)return output(k)<at(last.pts)+ClockWide(duration).mul(tn).mul(dn);
  if(!sn||!sd)throw std::runtime_error("Final source duration unavailable");
  // Nominal single-frame fallback only; at(last) is zero for one frame.
  return output(k).mul(sn)<at(last.pts).mul(sn)+ClockWide(sd).mul(dn).mul(td);
 }
};
inline FrameTiming ParseTimedFrame(const std::string& line){
 constexpr const char* prefix="FRAME XPTS=";
 if(line.rfind(prefix,0)!=0)throw std::runtime_error("Missing exact presentation frame header");
 auto at=line.find(" XDURATION=",11);if(at==std::string::npos)throw std::runtime_error("Missing presentation duration");
 auto pts=ClockInteger(line.substr(11,at-11)),dur=ClockInteger(line.substr(at+11));
 if(dur<0)throw std::runtime_error("Negative presentation duration");return {pts,uint64_t(dur)};
}
inline std::string TimedFrameHeader(FrameTiming t){return "FRAME XPTS="+std::to_string(t.pts)+" XDURATION="+std::to_string(t.duration)+"\n";}
inline void PresentationSelfTest(){
 PresentationClock clock(-20,1,1000,60,1);
 if(!(clock.at(21)==ClockWide(2460))||!(clock.output(2)==ClockWide(2000))||
    !clock.beforeEnd(9,{80,0},59,0,0)||clock.beforeEnd(10,{80,0},59,0,0))
  throw std::runtime_error("VFR clock contract");
 if(PresentationClock::fraction(clock.output(2),clock.at(-20),clock.at(21))!=2000.0/2460)
  throw std::runtime_error("VFR interval position");
 auto t=ParseTimedFrame("FRAME XPTS=-120 XDURATION=59");
 if(t.pts!=-120||t.duration!=59||TimedFrameHeader(t)!="FRAME XPTS=-120 XDURATION=59\n")throw std::runtime_error("VFR frame protocol");
 PresentationClock sample(0,1,1000000,60,1);
 if(!sample.beforeEnd(4160,{69340364,1},0,30,1)||sample.beforeEnd(4161,{69340364,1},0,30,1))
  throw std::runtime_error("Fractal-duration clock");
 PresentationClock wide(INT64_MIN,1,1000000000,239999999,1000000);
 if(!(wide.at(0)<wide.at(INT64_MAX)))throw std::runtime_error("Wide clock");
 bool rejected=false;try{ParseTimedFrame("FRAME XPTS=1 XDURATION=-2");}catch(const std::runtime_error&){rejected=true;}
 if(!rejected)throw std::runtime_error("Invalid duration accepted");
}
