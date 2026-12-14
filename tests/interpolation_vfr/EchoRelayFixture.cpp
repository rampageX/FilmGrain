// Test-only decoder/sink executables. Exercise the production Windows relay
// with real Win32 pipes without D3D11 or pixel synthesis.
#include "../../experiments/EchoFG/DropInContract.h"
#include <array>
#include <iostream>
#include <cstring>
#include <io.h>
#include <fcntl.h>

int wmain(int argc,wchar_t** argv){
 try{
  _setmode(_fileno(stdin),_O_BINARY);_setmode(_fileno(stdout),_O_BINARY);
  constexpr int bytes=64*64*3/2;std::array<char,bytes> frame{};
#ifdef VFR_FAKE_DECODER
  bool passthrough=false,showinfo=false;
  for(int i=1;i<argc;i++){
   std::wstring a=argv[i];if((a==L"-fps_mode"||a==L"-fps_mode:v")&&i+1<argc&&std::wstring(argv[i+1])==L"passthrough")passthrough=true;
   if(a.find(L"showinfo=checksum=0")!=std::wstring::npos)showinfo=true;
   if(a.find(L"fps=fps=")!=std::wstring::npos)throw std::runtime_error("Forced CFR filter");
  }
  if(!passthrough||!showinfo)throw std::runtime_error("Wrong VFR decoder arguments");
  std::cerr<<"[Parsed_showinfo_0 @ 0x1] config in time_base: 1/1000, frame_rate: 60/1\n";
  std::cout<<"YUV4MPEG2 W64 H64 F14987520:266267 Ip C420jpeg XCOLORRANGE=LIMITED\n";
  const int64_t pts[]={-20,0,21,80};const int dur[]={20,21,59,12};
  for(int i=0;i<4;i++){
   std::cerr<<"[Parsed_showinfo_0 @ 0x1] n: "<<i<<" pts: "<<pts[i]<<" duration: "<<dur[i]<<"\n";
   std::cout<<"FRAME\n";frame.fill(char(i+1));std::cout.write(frame.data(),frame.size());std::cout.flush();
  }
#else
  std::string line;if(!ReadY4mLine(stdin,line,false))throw std::runtime_error("Missing relay header");
  auto h=ParseY4m(line,false);if(h.tbNum!=1||h.tbDen!=1000)throw std::runtime_error("Lost clock");
  const int64_t expected[]={-20,0,21,80};const int dur[]={20,21,59,12};int n=0;FrameTiming last{};uint64_t prior=0,j=0;
  PresentationClock c(-20,1,1000,60,1);
  while(ReadY4mLine(stdin,line,true)){
   auto t=ParseTimedFrame(line);
   if(n>=4||t.pts!=expected[n]||t.duration!=uint64_t(dur[n]))throw std::runtime_error("Relay timing mismatch");
   if(fread(frame.data(),1,frame.size(),stdin)!=frame.size()||!std::all_of(frame.begin(),frame.end(),[&](char b){return b==n+1;}))throw std::runtime_error("Relay payload mismatch");
   if(n){prior=Delta(t.pts,last.pts);while(c.output(j)<c.at(t.pts)){PresentationClock::fraction(c.output(j),c.at(last.pts),c.at(t.pts));++j;}}
   last=t;++n;
  }
  while(c.beforeEnd(j,last,prior,60,1))++j;
  if(n!=4||j!=7)throw std::runtime_error("Relay source/output count mismatch");
  std::cerr<<"VFR_RELAY_CONTRACT_PASS input=4 output=7\n";
#endif
  return 0;
 }catch(const std::exception& e){std::cerr<<e.what()<<"\n";return 1;}
}
