// SPDX-License-Identifier: MIT
#pragma once
// Windows-only timestamp sideband relay. Existing Y4M payload is copied
// in bounded chunks (no extra full-frame buffering); the GPU engine and
// existing RGB/YUV bridge are unchanged.
#include "EchoTimingLog.h"
#include <windows.h>
#include <condition_variable>
#include <mutex>
#include <thread>
#include <deque>
#include <array>
#include <iostream>
#include <exception>

inline void WritePipe(HANDLE pipe,const char* data,size_t size){
 while(size){DWORD n=0,request=DWORD(std::min<size_t>(size,65536));
  if(!WriteFile(pipe,data,request,&n,nullptr)||!n)throw std::runtime_error("Exact Y4M pipe write failed");
  data+=n;size-=n;
 }
}
inline void WritePipe(HANDLE pipe,const std::string& s){WritePipe(pipe,s.data(),s.size());}
class TimedPipeReader {
 HANDLE pipe;std::array<char,65536> bytes{};size_t pos=0,end=0;
 bool fill(){
  if(pos<end)return true;
  DWORD n=0;if(!ReadFile(pipe,bytes.data(),DWORD(bytes.size()),&n,nullptr)){
   if(GetLastError()==ERROR_BROKEN_PIPE)return false;throw std::runtime_error("Exact Y4M pipe read failed");
  }
  pos=0;end=n;return n!=0;
 }
public:
 explicit TimedPipeReader(HANDLE p):pipe(p){}
 bool line(std::string& s,bool log=false){
  s.clear();
  while(fill()){
   char c=bytes[pos++];if(c=='\n'||(log&&c=='\r'))return true;
   if(s.size()>=(log?1048576u:4096u))throw std::runtime_error("Oversize exact-clock line");
   s+=c;
  }
  if(log&&!s.empty())return true;
  if(!s.empty())throw std::runtime_error("Truncated exact Y4M line");return false;
 }
 void relay(HANDLE out,uint64_t count){
  while(count){
   if(!fill())throw std::runtime_error("Truncated exact Y4M payload");
   auto n=size_t(std::min<uint64_t>(count,end-pos));WritePipe(out,bytes.data()+pos,n);pos+=n;count-=n;
  }
 }
};
class TimingSideband {
 std::mutex mutex;std::condition_variable changed;EchoTimingLog parser;
 std::deque<FrameTiming> times;bool done=false;std::exception_ptr error;
public:
 void drain(HANDLE pipe,HANDLE job)noexcept{
  try{
   TimedPipeReader reader(pipe);std::string line;
   while(reader.line(line,true)){
    FrameTiming t;int kind=0;
    {std::lock_guard<std::mutex> lock(mutex);kind=parser.parse(line,t);
     if(kind==2){if(times.size()>=8192)throw std::runtime_error("Unmatched decoded frame metadata");times.push_back(t);}}
    changed.notify_all();
    // Keep all diagnostics, including hardware decoder evidence.
    if(!line.empty()&&kind!=2)std::cerr<<line<<"\n";
   }
  }catch(...){
   {std::lock_guard<std::mutex> lock(mutex);error=std::current_exception();}
   TerminateJobObject(job,1);
  }
  {std::lock_guard<std::mutex> lock(mutex);done=true;}changed.notify_all();
 }
 std::pair<uint32_t,uint32_t> header(){
  std::unique_lock<std::mutex> lock(mutex);changed.wait(lock,[&]{return parser.num||done||error;});
  if(error)std::rethrow_exception(error);
  if(!parser.num)throw std::runtime_error("FFmpeg omitted the decoded timebase");
  return {parser.num,parser.den};
 }
 FrameTiming next(){
  std::unique_lock<std::mutex> lock(mutex);changed.wait(lock,[&]{return !times.empty()||done||error;});
  if(error)std::rethrow_exception(error);
  if(times.empty())throw std::runtime_error("Y4M frame missing decoded presentation metadata");
  auto t=times.front();times.pop_front();return t;
 }
 void finish(uint64_t frames){
  std::lock_guard<std::mutex> lock(mutex);if(error)std::rethrow_exception(error);
  if(!done||!times.empty()||frames!=parser.count||!frames)throw std::runtime_error("Y4M / presentation metadata count mismatch");
 }
};
inline uint64_t RelayTimedY4m(HANDLE input,HANDLE output,TimingSideband& timings,bool full){
 TimedPipeReader r(input);std::string line;
 if(!r.line(line))throw std::runtime_error("FFmpeg returned no exact Y4M header");
 auto h=ParseY4m(line,full);if(h.tbNum)throw std::runtime_error("Unexpected upstream timestamp extension");
 auto tb=timings.header();
 WritePipe(output,line+" XFGS_PTS=1:"+std::to_string(tb.first)+":"+std::to_string(tb.second)+"\n");
 uint64_t size=uint64_t(h.w)*h.h*3/2*(h.depth>8?2:1),count=0;
 while(r.line(line)){
  if(line!="FRAME")throw std::runtime_error("Unexpected FFmpeg Y4M frame header");
  WritePipe(output,TimedFrameHeader(timings.next()));r.relay(output,size);++count;
 }
 return count;
}
