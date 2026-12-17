// SPDX-License-Identifier: MIT
#pragma once
#include "PresentationClock.h"
#include <string>
#include <utility>

// Parse only FFmpeg showinfo's machine-valued integer fields, not pts_time.
// A dedicated showinfo instance runs immediately after decode/hwdownload,
// before any output encoder timebase conversion. No checksum/pixel scan.
struct EchoTimingLog {
 uint32_t num=0,den=0;uint64_t count=0;
 static std::string value(const std::string& line,const std::string& key){
  auto at=line.find(key);if(at==std::string::npos)throw std::runtime_error("Missing showinfo field "+key);
  at=line.find_first_not_of(" \t",at+key.size());
  if(at==std::string::npos)throw std::runtime_error("Empty showinfo field");
  return line.substr(at,line.find_first_of(" \t,",at)-at);
 }
 // 0 = ordinary diagnostic, 1 = input clock, 2 = decoded frame.
 int parse(const std::string& line,FrameTiming& t){
  if(line.rfind("[Parsed_showinfo_",0)!=0)return 0;
  if(line.find(" config in time_base:")!=std::string::npos){
   if(num)throw std::runtime_error("Source filter timebase changed during decode");
   auto tb=value(line," config in time_base:");auto sep=tb.find('/');
   if(sep==std::string::npos)throw std::runtime_error("Invalid showinfo timebase");
   num=ClockRate(tb.substr(0,sep));den=ClockRate(tb.substr(sep+1));return 1;
  }
  if(line.find(" n:")==std::string::npos)return 0;
  if(!num)throw std::runtime_error("Missing showinfo input clock");
  auto n=ClockInteger(value(line," n:"));
  if(n<0||uint64_t(n)!=count)throw std::runtime_error("Decoded presentation sequence mismatch");
  t.pts=ClockInteger(value(line," pts:"));
  auto rawDuration=value(line," duration:");auto dur=rawDuration=="N/A"?0:ClockInteger(rawDuration);
  if(dur<0)throw std::runtime_error("Invalid decoded duration");
  t.duration=uint64_t(dur);++count;return 2;
 }
};
inline void EchoTimingSelfTest(){
 EchoTimingLog log;FrameTiming t;
 if(log.parse("[Parsed_showinfo_0 @ 0x1] config in time_base: 1/15360, frame_rate: 60/1",t)!=1||log.num!=1||log.den!=15360||
    log.parse("[Parsed_showinfo_0 @ 0x1] n: 0 pts: -256 pts_time:-0.0166667 duration: 256 duration_time:0.0166667",t)!=2||
    t.pts!=-256||t.duration!=256||log.count!=1)throw std::runtime_error("showinfo clock contract");
 if(log.parse("[Parsed_showinfo_0 @ 0x1] color_range:tv",t)!=0)throw std::runtime_error("showinfo auxiliary line");
 bool fail=false;try{log.parse("[Parsed_showinfo_0 @ 0x1] n: 2 pts: 20 duration: 9",t);}catch(const std::runtime_error&){fail=true;}
 if(!fail)throw std::runtime_error("showinfo missing frame accepted");
}
