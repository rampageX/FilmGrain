#include "../../experiments/EchoFG/DropInContract.h"
#include "../../experiments/EchoFG/EchoTimingLog.h"
#include <fstream>
#include <iostream>
#ifdef _WIN32
#include <io.h>
#include <fcntl.h>
#endif
int main(int argc,char** argv){
 try{
  ContractSelfTest();EchoMotionSelfTest();EchoTimingSelfTest();
  if(argc==2){
   std::ifstream f(argv[1]);if(!f)throw std::runtime_error("Cannot open showinfo log");
   EchoTimingLog log;FrameTiming t;std::string line;std::vector<FrameTiming> pts;
   while(std::getline(f,line))if(log.parse(line,t)==2)pts.push_back(t);
   if(pts.empty())throw std::runtime_error("Empty presentation log");
   PresentationClock c(pts.front().pts,log.num,log.den,60,1);uint64_t k=0,prior=0;
   for(size_t i=1;i<pts.size();++i){
    if(pts[i].pts<=pts[i-1].pts)throw std::runtime_error("Non-increasing sample");
    prior=Delta(pts[i].pts,pts[i-1].pts);
    while(c.output(k)<c.at(pts[i].pts)){PresentationClock::fraction(c.output(k),c.at(pts[i-1].pts),c.at(pts[i].pts));++k;}
   }
   while(c.beforeEnd(k,pts.back(),prior,60,1))++k;
   std::cout<<"frames="<<pts.size()<<" output_frames="<<k<<" time_base="<<log.num<<"/"<<log.den<<"\n";
  }
  std::cout<<"EchoFG clock and frame protocol PASS\n";return 0;
 }catch(const std::exception& e){std::cerr<<e.what()<<"\n";return 1;}
}
