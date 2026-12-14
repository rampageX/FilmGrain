// SPDX-License-Identifier: MIT
#include "stdafx.h"
#include "ShaderLoader.h"
#include "EchoFlow.h"
#include "EchoSynth11.h"
#include <dxgi.h>
#include <d3dcompiler.h>
#include <io.h>
#include <fcntl.h>
#include <cstdio>
#include <cmath>
#include <chrono>
#include <iostream>
#include <iomanip>
#include <filesystem>
#include <vector>
#include <string>
#include <algorithm>
#include <cstdint>
#include <sstream>
#include <numeric>
#include <limits>
#include "DropInContract.h"
using Clock=std::chrono::steady_clock;
using Bytes=std::vector<uint8_t>;
void ck(HRESULT hr,const char* msg){if(FAILED(hr))throw std::runtime_error(std::string(msg)+" HRESULT="+std::to_string(static_cast<unsigned>(hr)));}
struct Texture{
 CComPtr<ID3D11Texture2D> t;CComPtr<ID3D11ShaderResourceView> s;CComPtr<ID3D11UnorderedAccessView> u;
 void init(ID3D11Device* d,UINT w,UINT h){
  D3D11_TEXTURE2D_DESC a{};a.Width=w;a.Height=h;a.MipLevels=1;a.ArraySize=1;a.Format=DXGI_FORMAT_R16G16B16A16_UNORM;a.SampleDesc.Count=1;a.Usage=D3D11_USAGE_DEFAULT;a.BindFlags=D3D11_BIND_SHADER_RESOURCE|D3D11_BIND_UNORDERED_ACCESS;
  ck(d->CreateTexture2D(&a,nullptr,&t),"texture");ck(d->CreateShaderResourceView(t,nullptr,&s),"texture SRV");ck(d->CreateUnorderedAccessView(t,nullptr,&u),"texture UAV");
 }
};
struct Raw {
 CComPtr<ID3D11Buffer> b;CComPtr<ID3D11ShaderResourceView> s;CComPtr<ID3D11UnorderedAccessView> u;
 void init(ID3D11Device* d,UINT size,UINT flags,bool stage=false){
  D3D11_BUFFER_DESC a{};a.ByteWidth=size;a.Usage=stage?D3D11_USAGE_STAGING:D3D11_USAGE_DEFAULT;a.BindFlags=flags;a.CPUAccessFlags=stage?D3D11_CPU_ACCESS_READ:0;a.MiscFlags=stage?0:D3D11_RESOURCE_MISC_BUFFER_ALLOW_RAW_VIEWS;
  ck(d->CreateBuffer(&a,nullptr,&b),"raw buffer");
  if(flags&D3D11_BIND_SHADER_RESOURCE){D3D11_SHADER_RESOURCE_VIEW_DESC x{};x.Format=DXGI_FORMAT_R32_TYPELESS;x.ViewDimension=D3D11_SRV_DIMENSION_BUFFEREX;x.BufferEx.NumElements=size/4;x.BufferEx.Flags=D3D11_BUFFEREX_SRV_FLAG_RAW;ck(d->CreateShaderResourceView(b,&x,&s),"raw SRV");}
  if(flags&D3D11_BIND_UNORDERED_ACCESS){D3D11_UNORDERED_ACCESS_VIEW_DESC x{};x.Format=DXGI_FORMAT_R32_TYPELESS;x.ViewDimension=D3D11_UAV_DIMENSION_BUFFER;x.Buffer.NumElements=size/4;x.Buffer.Flags=D3D11_BUFFER_UAV_FLAG_RAW;ck(d->CreateUnorderedAccessView(b,&x,&u),"raw UAV");}
 }
};
void compileBridge(const std::filesystem::path& dir){
 for(const char* entry:{"ToRgb","ToYuv"}){
  CComPtr<ID3DBlob> b,e;auto hr=D3DCompileFromFile((dir/L"DropInBridge.hlsl").c_str(),nullptr,D3D_COMPILE_STANDARD_FILE_INCLUDE,entry,"cs_5_0",D3DCOMPILE_OPTIMIZATION_LEVEL3,0,&b,&e);
  if(e)std::cerr.write(static_cast<const char*>(e->GetBufferPointer()),e->GetBufferSize());
  ck(hr,"bridge compile");ck(D3DWriteBlobToFile(b,(dir/(std::string(entry)+".cso")).c_str(),TRUE),"bridge bytecode");
 }
}
struct Bridge {
 CComPtr<ID3D11ComputeShader> toRgb,toYuv;CComPtr<ID3D11Buffer> params;Raw in,out,stage;UINT w,h,size,inputSize;
 void init(ID3D11Device* d,const std::filesystem::path& dir,UINT width,UINT height,UINT depth,UINT encoding,UINT full,UINT outDepth,UINT centered){
  w=width;h=height;inputSize=w*h*3/2*(depth>8?2:1);size=w*h*3/2*(outDepth>8?2:1);
  auto load=[&](const char* name,CComPtr<ID3D11ComputeShader>& sh){CComPtr<ID3DBlob> blob;ck(D3DReadFileToBlob((dir/name).c_str(),&blob),"bridge blob");ck(d->CreateComputeShader(blob->GetBufferPointer(),blob->GetBufferSize(),nullptr,&sh),"bridge shader");};
  load("ToRgb.cso",toRgb);load("ToYuv.cso",toYuv);
  UINT v[]={w,h,depth,encoding,full,outDepth,centered,0};D3D11_BUFFER_DESC desc{};desc.ByteWidth=sizeof(v);desc.BindFlags=D3D11_BIND_CONSTANT_BUFFER;desc.Usage=D3D11_USAGE_IMMUTABLE;
  D3D11_SUBRESOURCE_DATA data{};data.pSysMem=v;ck(d->CreateBuffer(&desc,&data,&params),"bridge constants");
  in.init(d,inputSize,D3D11_BIND_SHADER_RESOURCE);out.init(d,size,D3D11_BIND_UNORDERED_ACCESS);stage.init(d,size,0,true);
 }
 void clear(ID3D11DeviceContext* c){
  ID3D11ShaderResourceView* s[2]={};ID3D11UnorderedAccessView* u[2]={};
  c->CSSetShaderResources(0,2,s);c->CSSetUnorderedAccessViews(0,2,u,nullptr);c->CSSetShader(nullptr,nullptr,0);
 }
 void upload(ID3D11DeviceContext* c,const Bytes& data,Texture& rgb){
  c->UpdateSubresource(in.b,0,nullptr,data.data(),0,0);
  ID3D11ShaderResourceView* s[2]={in.s,nullptr};ID3D11UnorderedAccessView* u[2]={rgb.u,nullptr};
  c->CSSetConstantBuffers(0,1,&params.p);c->CSSetShaderResources(0,2,s);c->CSSetUnorderedAccessViews(0,2,u,nullptr);c->CSSetShader(toRgb,nullptr,0);
  c->Dispatch((w+15)/16,(h+15)/16,1);clear(c);
 }
 void download(ID3D11DeviceContext* c,Texture& rgb,Bytes& data){
  ID3D11ShaderResourceView* s[2]={nullptr,rgb.s};ID3D11UnorderedAccessView* u[2]={nullptr,out.u};
  c->CSSetConstantBuffers(0,1,&params.p);c->CSSetShaderResources(0,2,s);c->CSSetUnorderedAccessViews(0,2,u,nullptr);c->CSSetShader(toYuv,nullptr,0);
  UINT groups=(size/4+255)/256;
  if(groups>65535)throw std::runtime_error("Bridge dispatch too large");
  c->Dispatch(groups,1,1);clear(c);c->CopyResource(stage.b,out.b);
  D3D11_MAPPED_SUBRESOURCE m{};ck(c->Map(stage.b,0,D3D11_MAP_READ,0,&m),"bridge readback");
  memcpy(data.data(),m.pData,size);c->Unmap(stage.b,0);
 }
};
double mafd(const Bytes& a,const Bytes& b,UINT w,UINT h,UINT depth){
 uint64_t sum=0,n=0;const UINT step=8,bytes=depth>8?2:1;
 for(UINT y=0;y<h;y+=step)for(UINT x=0;x<w;x+=step){
  size_t i=(size_t(y)*w+x)*bytes;
  int va=a[i],vb=b[i];if(bytes==2){va|=int(a[i+1])<<8;vb|=int(b[i+1])<<8;}
  sum+=std::abs(va-vb);++n;
 }
 return 100.0*double(sum)/(double(n)*(1u<<depth));
}
double score(double now,double prev){return std::min(now,std::abs(now-prev));}
bool readFrame(Bytes& b,bool timed,FrameTiming& time){
 std::string line;if(!ReadY4mLine(stdin,line,true))return false;
 if(timed)time=ParseTimedFrame(line);
 else if(line!="FRAME")throw std::runtime_error("Unsupported Y4M frame header (per-frame properties not accepted)");
 size_t n=fread(b.data(),1,b.size(),stdin);
 if(n!=b.size())throw std::runtime_error("Partial or failed input frame");return true;
}
void writeFrame(const Bytes& b){if(fwrite("FRAME\n",1,6,stdout)!=6||fwrite(b.data(),1,b.size(),stdout)!=b.size())throw std::runtime_error("Output pipe failed");}
void writeOriginal(const Bytes& b,Bytes& converted,UINT depth,bool full,UINT width,UINT height){
 if(depth!=12){writeFrame(b);return;}
 // Explicit P12->P10 policy: nearest code, same range; source retains P12 for GPU analysis/synthesis.
 const size_t luma=size_t(width)*height;
 for(size_t i=0;i<b.size()/2;i++){
  unsigned x=unsigned(b[i*2])|(unsigned(b[i*2+1])<<8);
  if(x>4095)throw std::runtime_error("Invalid P12 sample");
  unsigned v=QuantizeP12(x,full,i>=luma);
  converted[i*2]=uint8_t(v);converted[i*2+1]=uint8_t(v>>8);
 }
 writeFrame(converted);
}
int wmain(int argc,wchar_t** argv){try{
 const auto dir=std::filesystem::absolute(argv[0]).parent_path()/L"dropin";
 if(argc==2&&std::wstring(argv[1])==L"--compile-only"){compileBridge(dir);std::cerr<<"YUV bridge shaders compiled\n";return 0;}
 if(argc==2&&std::wstring(argv[1])==L"--self-test"){
  Bytes a(64*64*3/2,16),b(a.size(),235);
  if(std::abs(mafd(a,b,64,64,8)-100.*219/256)>1e-9||score(27.5,.333)<10||score(.333,.1)>=10)throw std::runtime_error("Scene score self-test");
  ContractSelfTest();EchoMotionSelfTest();std::cerr<<"Scene and Y4M contract PASS\n";return 0;
 }
 if(argc<7){std::cerr<<"EchoDropIn target_num target_den SDR|PQ|HLG TV|PC scene_threshold synth_scale [--grain-aware] [--bidirectional] [--contract-probe]\n";return 2;}
 const auto options=ParseEchoMotionOptions(argc,argv,7,7,true);
 std::wstring tn(argv[1]),td(argv[2]);
 const auto targetNum=ClockRate(std::string(tn.begin(),tn.end())),targetDen=ClockRate(std::string(td.begin(),td.end()));std::wstring sig=argv[3],range=argv[4];
 double threshold=std::stod(argv[5]);UINT scale=PositiveU32(argv[6]);
 if((sig!=L"SDR"&&sig!=L"PQ"&&sig!=L"HLG")||(range!=L"TV"&&range!=L"PC")||!std::isfinite(threshold)||threshold<0||threshold>100||(scale!=2&&scale!=4))throw std::runtime_error("Unsupported signal/options");
 const bool full=range==L"PC";const UINT enc=sig==L"PQ"?2:sig==L"HLG"?3:0;
 if(_setmode(_fileno(stdin),_O_BINARY)<0||_setmode(_fileno(stdout),_O_BINARY)<0)throw std::runtime_error("Binary pipe mode");
 setvbuf(stdin,nullptr,_IOFBF,1024*1024);setvbuf(stdout,nullptr,_IOFBF,1024*1024);
 std::string header;ReadY4mLine(stdin,header,false);
 auto input=ParseY4m(header,full);UINT w=input.w,h=input.h,depth=input.depth,outDepth=depth==12?10:depth;
 if(enc&&depth<10)throw std::runtime_error("HDR requires P10/P12");
 bool timed=input.tbNum!=0;
 if(!timed&&(targetNum>1000000||targetDen>1000000))throw std::runtime_error("Integer outside legacy CFR contract");
 if(uint64_t(targetNum)>240ull*targetDen)throw std::runtime_error("Target rate exceeds 240");
 auto steps=timed?std::pair<uint64_t,uint64_t>{1,1}:MakeSteps(input.fnum,input.fden,targetNum,targetDen);
 uint64_t src=steps.first,dst=steps.second;
 auto outputHeader=OutputHeader(input,targetNum,targetDen,full);
 std::cerr<<"ECHO_MOTION grain_aware="<<options.grainAware<<" bidirectional="<<options.bidirectional<<"\n";
 if(options.probe){std::cout<<outputHeader;return 0;}
 LoadShaders(dir);
 CComPtr<IDXGIFactory1> factory;ck(CreateDXGIFactory1(__uuidof(IDXGIFactory1),(void**)&factory.p),"factory");
 CComPtr<IDXGIAdapter1> adapter;DXGI_ADAPTER_DESC1 desc{};
 for(UINT i=0;;i++){CComPtr<IDXGIAdapter1> a;auto hr=factory->EnumAdapters1(i,&a);if(hr==DXGI_ERROR_NOT_FOUND)break;ck(hr,"adapter");ck(a->GetDesc1(&desc),"description");if(!(desc.Flags&DXGI_ADAPTER_FLAG_SOFTWARE)&&desc.VendorId==0x10de){adapter=a;break;}}
 if(!adapter)throw std::runtime_error("NVIDIA adapter not found");
 CComPtr<ID3D11Device> d;CComPtr<ID3D11DeviceContext> c;D3D_FEATURE_LEVEL wanted[]={D3D_FEATURE_LEVEL_11_1},level{};
 ck(D3D11CreateDevice(adapter,D3D_DRIVER_TYPE_UNKNOWN,nullptr,0,wanted,1,D3D11_SDK_VERSION,&d,&level,&c),"D3D11");
 std::wcerr<<L"Adapter: "<<desc.Description<<L"\n";
 CEchoFlow flow,reverse;CEchoSynth11 synth;synth.SetAnalysisScale(scale);
 flow.SetGrainAware(options.grainAware);reverse.SetGrainAware(options.grainAware);
 if(!flow.Init(d)||!flow.Ensure(d,w,h)){std::wcerr<<flow.Status()<<L"\n";throw std::runtime_error("Flow init");}
 if(options.bidirectional&&(!reverse.Init(d)||!reverse.Ensure(d,w,h)))throw std::runtime_error("Reverse flow init");
 if(!synth.Init(d)||!synth.Ensure(d,w,h)){std::wcerr<<synth.Status()<<L"\n";throw std::runtime_error("Synth init");}
 Texture a,b,g;a.init(d,w,h);b.init(d,w,h);g.init(d,w,h);Bridge bridge;bridge.init(d,dir,w,h,depth,enc,full?1:0,outDepth,input.centered?1:0);
 Bytes prev(bridge.inputSize),next(bridge.inputSize),out(bridge.size),originalOut(bridge.size);
 uint64_t pair=0,j=0,generated=0,guarded=0,original=0,cuts=0;double lastMafd=0;
 auto start=Clock::now();
 FrameTiming oldTime{},newTime{};uint64_t priorDelta=0,tail=0;
 if(!readFrame(prev,timed,oldTime))throw std::runtime_error("Empty stream");
 PresentationClock clock(oldTime.pts,timed?input.tbNum:1,timed?input.tbDen:1,targetNum,targetDen);
 if(timed)std::cerr<<"ECHO_CLOCK source_timebase="<<input.tbNum<<"/"<<input.tbDen<<" first_pts="<<oldTime.pts<<"\n";
 if(fwrite(outputHeader.data(),1,outputHeader.size(),stdout)!=outputHeader.size())throw std::runtime_error("Output Y4M header failed");
 bridge.upload(c,prev,a);flow.Prime(c,a.s,enc,203.f);
 while(readFrame(next,timed,newTime)){
  if(timed&&newTime.pts<=oldTime.pts)throw std::runtime_error("Non-increasing source display PTS");
  bridge.upload(c,next,b);double m=mafd(prev,next,w,h,depth),s=score(m,lastMafd);lastMafd=m;
  bool cut=threshold>0&&s>=threshold,motion=false;
  if(cut){++cuts;std::cerr<<"SCENE_CUT pair="<<pair<<" score="<<s<<"\n";}
  auto left=timed?clock.at(oldTime.pts):ClockWide(),right=timed?clock.at(newTime.pts):ClockWide();
  while(timed?clock.output(j)<right:j*src<(pair+1)*dst){
   uint64_t rem=timed?0:j*src-pair*dst;
   auto pos=timed?clock.output(j):ClockWide();
   bool endpoint=timed?pos==left:rem==0;
   double t=timed?PresentationClock::fraction(pos,left,right):double(rem)/double(dst);
   if(endpoint){writeOriginal(prev,originalOut,depth,full,w,h);++original;}
   else if(cut){writeOriginal((timed?t>=0.5:rem*2>=dst)?next:prev,originalOut,depth,full,w,h);++guarded;}
   else{
    if(!motion){flow.Measure(c,b.s,a.s,enc,203.f);if(options.bidirectional){reverse.Prime(c,b.s,enc,203.f);reverse.Measure(c,a.s,b.s,enc,203.f);}motion=true;}
    if(!synth.Make(c,a.s,b.s,flow.MotionView(),g.u,float(t),enc,203.f,0.f,0.f,options.bidirectional?reverse.MotionView():nullptr))throw std::runtime_error("Synthesis failed");
    bridge.download(c,g,out);writeFrame(out);++generated;
   }
   ++j;
  }
  if(!motion)flow.Prime(c,b.s,enc,203.f);
  std::swap(a,b);prev.swap(next);++pair;
  if(timed){priorDelta=Delta(newTime.pts,oldTime.pts);oldTime=newTime;}
 }
 if(timed){
  while(clock.beforeEnd(j,oldTime,priorDelta,input.fnum,input.fden)){
   writeOriginal(prev,originalOut,depth,full,w,h);
   if(clock.output(j)==clock.at(oldTime.pts))++original;else ++tail;
   ++j;
  }
  std::cerr<<"ECHO_CLOCK last_pts="<<oldTime.pts<<" last_duration="<<oldTime.duration<<" previous_delta="<<priorDelta<<" tail_frames="<<tail<<"\n";
  if(j!=generated+guarded+original+tail)throw std::runtime_error("Presentation counter mismatch");
 }else if(j*src==pair*dst){writeOriginal(prev,originalOut,depth,full,w,h);++j;++original;}
 if(fflush(stdout)!=0)throw std::runtime_error("Output flush");
 ck(d->GetDeviceRemovedReason(),"device removed");
 double elapsed=std::chrono::duration<double>(Clock::now()-start).count();
 std::cerr<<std::fixed<<std::setprecision(6)<<"ECHO_STATS={\"input_frames\":"<<pair+1<<",\"output_frames\":"<<j<<",\"generated_frames\":"<<generated<<",\"guarded_frames\":"<<guarded<<",\"original_frames\":"<<original<<",\"cuts\":"<<cuts<<",\"tail_frames\":"<<tail<<",\"wall_seconds\":"<<elapsed<<",\"output_fps\":"<<j/elapsed<<"}\n";return 0;
 }catch(const std::exception& e){std::cerr<<"ERROR: "<<e.what()<<"\n";return 1;}}
