// SPDX-License-Identifier: MIT
// Experimental FGS-compatible file -> Y4M producer. No shell or disk intermediate.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <shellapi.h>
#include <string>
#include <vector>
#include <iostream>
#include <filesystem>
#include <stdexcept>
#include <algorithm>
#include "DropInContract.h"
#include "EchoTimedRelay.h"
struct Handle {
 HANDLE h=nullptr;
 Handle()=default; explicit Handle(HANDLE x):h(x){}
 ~Handle(){reset();}
 Handle(const Handle&)=delete;Handle& operator=(const Handle&)=delete;
 void reset(HANDLE x=nullptr){if(h&&h!=INVALID_HANDLE_VALUE)CloseHandle(h);h=x;}
};
void ok(BOOL r,const char* what){if(!r)throw std::runtime_error(std::string(what)+" Win32="+std::to_string(GetLastError()));}
std::wstring quote(const std::wstring& s){
 if(!s.empty()&&s.find_first_of(L" \t\n\v\"")==std::wstring::npos)return s;
 std::wstring out=L"\"";size_t bs=0;
 for(wchar_t c:s){if(c==L'\\'){++bs;continue;}if(c==L'"'){out.append(bs*2+1,L'\\');out+=c;bs=0;continue;}out.append(bs,L'\\');bs=0;out+=c;}
 out.append(bs*2,L'\\');out+=L'"';return out;
}
std::wstring command(const std::vector<std::wstring>& args){std::wstring s;for(auto& a:args){if(!s.empty())s+=L' ';s+=quote(a);}return s;}
void duplicate(Handle& dst,HANDLE src){
 if(!src||src==INVALID_HANDLE_VALUE)throw std::runtime_error("Missing standard handle");
 HANDLE d=nullptr;ok(DuplicateHandle(GetCurrentProcess(),src,GetCurrentProcess(),&d,0,TRUE,DUPLICATE_SAME_ACCESS),"DuplicateHandle");dst.reset(d);
}
struct Child{
 Handle process,thread;
 void start(const std::vector<std::wstring>& args,HANDLE in,HANDLE out,HANDLE err,HANDLE job){
  SIZE_T bytes=0;InitializeProcThreadAttributeList(nullptr,1,0,&bytes);
  if(!bytes)throw std::runtime_error("Attribute list size");
  std::vector<unsigned char> storage(bytes);
  auto list=reinterpret_cast<LPPROC_THREAD_ATTRIBUTE_LIST>(storage.data());
  ok(InitializeProcThreadAttributeList(list,1,0,&bytes),"Init attribute list");
  struct Guard{LPPROC_THREAD_ATTRIBUTE_LIST p;~Guard(){DeleteProcThreadAttributeList(p);}} guard{list};
  HANDLE inherited[]={in,out,err};
  ok(UpdateProcThreadAttribute(list,0,PROC_THREAD_ATTRIBUTE_HANDLE_LIST,inherited,sizeof(inherited),nullptr,nullptr),"Handle list");
  STARTUPINFOEXW si{};si.StartupInfo.cb=sizeof(si);si.StartupInfo.dwFlags=STARTF_USESTDHANDLES;
  si.StartupInfo.hStdInput=in;si.StartupInfo.hStdOutput=out;si.StartupInfo.hStdError=err;si.lpAttributeList=list;
  PROCESS_INFORMATION pi{};auto cmd=command(args);
  ok(CreateProcessW(args.front().c_str(),cmd.data(),nullptr,nullptr,TRUE,EXTENDED_STARTUPINFO_PRESENT|CREATE_SUSPENDED|CREATE_NO_WINDOW,nullptr,nullptr,&si.StartupInfo,&pi),"CreateProcess");
  process.reset(pi.hProcess);thread.reset(pi.hThread);
  if(!AssignProcessToJobObject(job,process.h)){DWORD e=GetLastError();TerminateProcess(process.h,1);throw std::runtime_error("AssignProcessToJobObject "+std::to_string(e));}
  if(ResumeThread(thread.h)==DWORD(-1))throw std::runtime_error("ResumeThread");
  thread.reset();
 }
 DWORD code(){DWORD c=0;ok(GetExitCodeProcess(process.h,&c),"GetExitCodeProcess");return c;}
};
// File producer hardware mode is explicit. Requiring a hardware surface and
// hwdownload makes a software decoder result a hard filter/decoder failure.
void bindDecode(std::vector<std::wstring>& decoder,const std::wstring& backend,const std::wstring& surface,const std::wstring& depth){
 if(backend==L"cpu"){
  if(!surface.empty())throw std::runtime_error("CPU decode does not accept a hardware surface");
  return;
 }
 if(backend!=L"cuda"&&backend!=L"d3d11va")throw std::runtime_error("Unsupported hardware decode backend");
 if(!((surface==L"nv12"&&depth==L"P8")||(surface==L"p010le"&&depth==L"P10")))
  throw std::runtime_error("Hardware surface/depth not qualified");
 const auto at=std::find(decoder.begin(),decoder.end(),L"-i");
 if(at==decoder.end())throw std::runtime_error("Decoder input missing");
 decoder.insert(at,{L"-hwaccel",backend,L"-hwaccel_output_format",backend==L"cuda"?L"cuda":L"d3d11"});
 const auto vf=std::find(decoder.begin(),decoder.end(),L"-vf");
 if(vf==decoder.end()||vf+1==decoder.end())throw std::runtime_error("Decoder filter missing");
 *(vf+1)=L"hwdownload,format="+surface+L","+*(vf+1);
 const auto v=std::find(decoder.begin(),decoder.end(),L"-v");
 if(v==decoder.end()||v+1==decoder.end())throw std::runtime_error("Decoder logging option missing");
 *(v+1)=L"debug";
}
void selftest(){
 std::vector<std::wstring> a={L"program.exe",L"",L"H:\\Tester & ( ) ^ % ! -=\\中文\\",L"q\"uote",L"space tail\\",L"plain&^%!"};
 auto cmd=command(a);int n=0;auto p=CommandLineToArgvW(cmd.c_str(),&n);if(!p)throw std::runtime_error("argv test");
 bool equal=n==int(a.size());for(int i=0;equal&&i<n;i++)equal=a[i]==p[i];LocalFree(p);
 if(!equal)throw std::runtime_error("quote roundtrip");
 const std::vector<std::wstring> cpu={L"ffmpeg.exe",L"-v",L"warning",L"-i",L"source.mkv",L"-vf",L"setpts=N"};
 for(const auto& backend:{std::wstring(L"cuda"),std::wstring(L"d3d11va")}){
  auto hw=cpu;bindDecode(hw,backend,L"p010le",L"P10");
  const std::vector<std::wstring> expected={L"ffmpeg.exe",L"-v",L"debug",L"-hwaccel",backend,L"-hwaccel_output_format",backend==L"cuda"?L"cuda":L"d3d11",L"-i",L"source.mkv",L"-vf",L"hwdownload,format=p010le,setpts=N"};
  if(hw!=expected)throw std::runtime_error("Hardware decode argument contract");
 }
 auto plain=cpu;bindDecode(plain,L"cpu",L"",L"P8");
 if(plain!=cpu)throw std::runtime_error("CPU decode changed");
 auto nv12=cpu;bindDecode(nv12,L"cuda",L"nv12",L"P8");
 if(nv12.back()!=L"hwdownload,format=nv12,setpts=N")throw std::runtime_error("NV12 decode contract");
 bool rejected=false;try{auto invalid=cpu;bindDecode(invalid,L"cuda",L"nv12",L"P10");}catch(const std::runtime_error&){rejected=true;}
 if(!rejected)throw std::runtime_error("Invalid surface accepted");
 ContractSelfTest();EchoTimingSelfTest();
}
int wmain(int argc,wchar_t** argv){try{
 if(argc==2&&std::wstring(argv[1])==L"--self-test"){selftest();EchoMotionSelfTest();std::cerr<<"Producer quote and timeline PASS\n";return 0;}
 if(argc<13){std::cerr<<"EchoProducer ffmpeg input src_num src_den target_num target_den SDR|PQ|HLG TV|PC P8|P10|P12 indexed|vfr scene_threshold synth_scale [cpu|cuda|d3d11va [nv12|p010le]] [--grain-aware] [--bidirectional]\n";return 2;}
 int decoderAt=argc;
 for(int j=13;j<argc;++j)if(std::wstring(argv[j])==L"--decoder-args"){decoderAt=j;break;}
 const auto options=ParseEchoMotionOptions(decoderAt,argv,13,15,false);
 const auto ff=std::filesystem::absolute(argv[1]),input=std::filesystem::absolute(argv[2]);
 const auto core=std::filesystem::absolute(argv[0]).parent_path()/L"EchoDropIn.exe";
 if(!std::filesystem::is_regular_file(ff)||!std::filesystem::is_regular_file(input)||!std::filesystem::is_regular_file(core))throw std::runtime_error("Missing producer dependency or input");
 std::wstring sig=argv[7],range=argv[8],depth=argv[9],cadence=argv[10];
 if((sig!=L"SDR"&&sig!=L"PQ"&&sig!=L"HLG")||(range!=L"TV"&&range!=L"PC")||(depth!=L"P8"&&depth!=L"P10"&&depth!=L"P12")||(sig!=L"SDR"&&depth==L"P8")||(cadence!=L"indexed"&&cadence!=L"vfr"))throw std::runtime_error("Invalid producer parameters");
 auto ratePart=[&](const wchar_t* arg){std::wstring w(arg);return cadence==L"indexed"?PositiveU32(w):ClockRate(std::string(w.begin(),w.end()));};
 unsigned sn=ratePart(argv[3]),sd=ratePart(argv[4]),tn=ratePart(argv[5]),td=ratePart(argv[6]);
 if(cadence==L"indexed")MakeSteps(sn,sd,tn,td);else if(uint64_t(tn)>240ull*td)throw std::runtime_error("Target rate exceeds 240");
 std::wstring rate=std::to_wstring(sn)+L"/"+std::to_wstring(sd),pix=depth==L"P8"?L"yuv420p":depth==L"P10"?L"yuv420p10le":L"yuv420p12le";
 // Indexed is the legacy CFR transport. VFR preserves each decoded PTS via a sideband; no fps filter.
 // Source signal/layout admission is the caller's responsibility; no implicit HDR->SDR or HW fallback.
 std::wstring vf=cadence==L"indexed"?L"settb=expr="+std::to_wstring(sd)+L"/"+std::to_wstring(sn)+L",setpts=N":L"showinfo=checksum=0";
 std::vector<std::wstring> decoder={ff.wstring(),L"-hide_banner",L"-nostdin",L"-v",L"warning",L"-xerror",L"-i",input.wstring(),L"-map",L"0:v:0",L"-an",L"-sn",L"-dn",L"-vf",vf,L"-r",rate,L"-fps_mode",L"cfr",L"-pix_fmt",pix,L"-color_range",range==L"PC"?L"pc":L"tv",L"-strict",L"-1",L"-f",L"yuv4mpegpipe",L"-"};
 if(cadence==L"vfr"){
  // Y4M serializes pixels in display order; do not let FFmpeg duplicate
  // or drop frames. The nominal Y4M rate is only transport metadata.
  auto at=std::find(decoder.begin(),decoder.end(),L"-r");decoder.erase(at,at+2);
  *std::find(decoder.begin(),decoder.end(),L"cfr")=L"passthrough";
  *std::find(decoder.begin(),decoder.end(),L"warning")=L"info";
  decoder.insert(std::find(decoder.begin(),decoder.end(),L"-i"),{L"-copyts",L"-nostats"});
 }
 const std::wstring backend=options.positional>=14?argv[13]:L"cpu",surface=options.positional==15?argv[14]:L"";
 bindDecode(decoder,backend,surface,depth);
 if(decoderAt<argc){
  if(cadence!=L"vfr"||sig!=L"SDR"||range!=L"TV"||depth!=L"P8"||backend!=L"cpu"||decoderAt+1>=argc)
   throw std::runtime_error("Prepared HDR-to-SDR decoder requires the timed SDR P8 contract");
  std::vector<std::wstring> selected={ff.wstring()};
  for(int j=decoderAt+1;j<argc;++j)selected.emplace_back(argv[j]);
  auto has=[&](const wchar_t* key){return std::find(selected.begin(),selected.end(),key)!=selected.end();};
  auto val=[&](const wchar_t* key)->std::wstring{
   auto it=std::find(selected.begin(),selected.end(),key);
   if(it==selected.end()||it+1==selected.end()||std::find(it+1,selected.end(),key)!=selected.end())
    throw std::runtime_error("Prepared decoder missing or ambiguous argument");
   return *(it+1);
  };
  auto graph=val(L"-vf");const std::wstring tail=L",format=yuv420p,setfield=prog,showinfo=checksum=0";
  if(!has(L"-copyts")||!has(L"-nostdin")||!has(L"-nostats")||!has(L"-xerror")||has(L"-start_at_zero")||has(L"-r")||has(L"-t")||has(L"-ss")||
     val(L"-v")!=L"info"||val(L"-fps_mode:v")!=L"passthrough"||val(L"-pix_fmt")!=L"yuv420p"||val(L"-f")!=L"yuv4mpegpipe"||
     std::filesystem::absolute(val(L"-i"))!=input||selected.back()!=L"pipe:1"||
     graph.size()<tail.size()||graph.compare(graph.size()-tail.size(),tail.size(),tail)!=0||
     graph.find(L"setpts=")!=std::wstring::npos||graph.find(L"settb=")!=std::wstring::npos||graph.find(L"fps=")!=std::wstring::npos)
   throw std::runtime_error("Prepared HDR-to-SDR decoder changes the source clock or Y4M boundary");
  decoder=std::move(selected);
  std::cerr<<"[EchoProducer] prepared HDR-to-SDR decoder; timed Y4M relay\n";
 }
 std::wcerr<<L"[EchoProducer] decode_requested="<<backend<<L" surface="<<(surface.empty()?L"none":surface)<<L" (hardware selection evidence in FFmpeg log)\n";
 std::vector<std::wstring> interp={core.wstring(),std::to_wstring(tn),std::to_wstring(td),sig,range,argv[11],argv[12]};
 AppendEchoMotionFlags(interp,options);
 Handle job(CreateJobObjectW(nullptr,nullptr));if(!job.h)throw std::runtime_error("CreateJobObject");
 JOBOBJECT_EXTENDED_LIMIT_INFORMATION limits{};limits.BasicLimitInformation.LimitFlags=JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;ok(SetInformationJobObject(job.h,JobObjectExtendedLimitInformation,&limits,sizeof(limits)),"Job limits");
 SECURITY_ATTRIBUTES sa{sizeof(sa),nullptr,TRUE};HANDLE r=nullptr,w=nullptr;
 ok(CreatePipe(&r,&w,&sa,1<<20),"CreatePipe");Handle read(r),write(w),err,out;
 duplicate(err,GetStdHandle(STD_ERROR_HANDLE));duplicate(out,GetStdHandle(STD_OUTPUT_HANDLE));
 Handle nul(CreateFileW(L"NUL",GENERIC_READ,FILE_SHARE_READ|FILE_SHARE_WRITE,&sa,OPEN_EXISTING,FILE_ATTRIBUTE_NORMAL,nullptr));
 if(nul.h==INVALID_HANDLE_VALUE)throw std::runtime_error("NUL");
 Child dec,gen;
 if(cadence==L"vfr"){
  HANDLE rawR=nullptr,rawW=nullptr,logR=nullptr,logW=nullptr;
  ok(CreatePipe(&rawR,&rawW,&sa,1<<20),"Exact video pipe");Handle rawRead(rawR),rawWrite(rawW);
  ok(CreatePipe(&logR,&logW,&sa,1<<16),"Exact metadata pipe");Handle logRead(logR),logWrite(logW);
  gen.start(interp,read.h,out.h,err.h,job.h);dec.start(decoder,nul.h,rawWrite.h,logWrite.h,job.h);
  read.reset();rawWrite.reset();logWrite.reset();out.reset();nul.reset();
  TimingSideband timing;
  std::thread logThread([&]{timing.drain(logRead.h,job.h);});
  try{
   auto frames=RelayTimedY4m(rawRead.h,write.h,timing,range==L"PC");
   rawRead.reset();write.reset();
   if(WaitForSingleObject(dec.process.h,INFINITE)!=WAIT_OBJECT_0||dec.code()!=0)
    throw std::runtime_error("Exact-clock FFmpeg decode failed");
   logThread.join();timing.finish(frames);
   if(WaitForSingleObject(gen.process.h,INFINITE)!=WAIT_OBJECT_0||gen.code()!=0)
    throw std::runtime_error("Exact-clock interpolation failed");
   std::cerr<<"[EchoProducer] decoder_exit=0 interpolation_exit=0 cadence=vfr frames="<<frames<<"\n";return 0;
  }catch(...){
   TerminateJobObject(job.h,1);write.reset();rawRead.reset();
   if(logThread.joinable())logThread.join();throw;
  }
 }
 gen.start(interp,read.h,out.h,err.h,job.h);dec.start(decoder,nul.h,write.h,err.h,job.h);
 read.reset();write.reset();out.reset();err.reset();nul.reset();
 HANDLE children[]={dec.process.h,gen.process.h};DWORD first=WaitForMultipleObjects(2,children,FALSE,INFINITE);
 if(first!=WAIT_OBJECT_0&&first!=WAIT_OBJECT_0+1)throw std::runtime_error("Producer wait failed");
 Child& done=first==WAIT_OBJECT_0?dec:gen;Child& other=first==WAIT_OBJECT_0?gen:dec;
 if(done.code()!=0){auto c=done.code();TerminateJobObject(job.h,1);std::cerr<<"[EchoProducer] child exit="<<c<<"\n";return 1;}
 // A successful child must allow the other to drain the pipe; no forced success on failure.
 if(WaitForSingleObject(other.process.h,INFINITE)!=WAIT_OBJECT_0)throw std::runtime_error("Producer drain wait failed");
 auto dc=dec.code(),gc=gen.code();std::cerr<<"[EchoProducer] decoder_exit="<<dc<<" interpolation_exit="<<gc<<" cadence="<<(cadence==L"indexed"?"indexed":"vfr")<<"\n";
 return dc||gc?1:0;
 }catch(const std::exception& e){std::cerr<<"[EchoProducer] "<<e.what()<<"\n";return 1;}}
