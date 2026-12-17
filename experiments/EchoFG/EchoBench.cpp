// SPDX-License-Identifier: MIT
#include "stdafx.h"
#include "ShaderLoader.h"
#include "EchoFlow.h"
#include "EchoSynth11.h"
#include <dxgi.h>
#include <chrono>
#include <iostream>
#include <fstream>
#include <vector>
#include <thread>
#include <filesystem>
#include <algorithm>
#include <cstdint>
#include <string>
#include <iomanip>
using Clock=std::chrono::steady_clock;
using Pix=uint16_t;
void check(HRESULT hr,const char* msg){if(FAILED(hr))throw std::runtime_error(std::string(msg)+" HRESULT="+std::to_string(static_cast<unsigned>(hr)));}
struct Texture{
 CComPtr<ID3D11Texture2D> tex;CComPtr<ID3D11ShaderResourceView> srv;CComPtr<ID3D11UnorderedAccessView> uav;
 void init(ID3D11Device* d,UINT w,UINT h,UINT flags,bool staging=false){
  D3D11_TEXTURE2D_DESC t={};t.Width=w;t.Height=h;t.MipLevels=1;t.ArraySize=1;t.Format=DXGI_FORMAT_R16G16B16A16_UNORM;t.SampleDesc.Count=1;t.Usage=staging?D3D11_USAGE_STAGING:D3D11_USAGE_DEFAULT;t.BindFlags=flags;t.CPUAccessFlags=staging?D3D11_CPU_ACCESS_READ:0;
  check(d->CreateTexture2D(&t,nullptr,&tex),"texture");
  if(flags&D3D11_BIND_SHADER_RESOURCE)check(d->CreateShaderResourceView(tex,nullptr,&srv),"SRV");
  if(flags&D3D11_BIND_UNORDERED_ACCESS)check(d->CreateUnorderedAccessView(tex,nullptr,&uav),"UAV");
 }
};
struct Timer{
 CComPtr<ID3D11Query> dis,a,b;
 Timer(ID3D11Device* d){D3D11_QUERY_DESC q={D3D11_QUERY_TIMESTAMP_DISJOINT,0};check(d->CreateQuery(&q,&dis),"disjoint");q.Query=D3D11_QUERY_TIMESTAMP;check(d->CreateQuery(&q,&a),"timestamp");check(d->CreateQuery(&q,&b),"timestamp");}
 void begin(ID3D11DeviceContext* c){c->Begin(dis);c->End(a);}
 void finish(ID3D11DeviceContext* c){c->End(b);c->End(dis);}
 double result(ID3D11DeviceContext* c){D3D11_QUERY_DATA_TIMESTAMP_DISJOINT f{};UINT64 x=0,y=0;auto limit=Clock::now()+std::chrono::seconds(30);
 auto wait=[&](ID3D11Query* q,void* p,UINT n){while(true){auto hr=c->GetData(q,p,n,0);if(hr==S_OK)break;check(hr,"GPU query");if(Clock::now()>limit)throw std::runtime_error("GPU timeout");std::this_thread::yield();}};
 wait(dis,&f,sizeof(f));wait(a,&x,sizeof(x));wait(b,&y,sizeof(y));if(f.Disjoint||!f.Frequency||y<x)throw std::runtime_error("Invalid GPU timing");return 1000.0*double(y-x)/double(f.Frequency);}
};
int wmain(int argc,wchar_t** argv){try{
 auto shaders=std::filesystem::absolute(argv[0]).parent_path()/L"upstream";
 if(argc==2&&std::wstring(argv[1])==L"--compile-only"){CompileShaders(shaders);std::cout<<"23 shaders compiled\n";return 0;}
 if(argc!=9){std::cerr<<"EchoBench input.rgba output.rgba width height source_fps target_fps SDR|PQ flow_scale(0|1|2|4)\n";return 2;}
 UINT w=std::stoul(argv[3]),h=std::stoul(argv[4]),src=std::stoul(argv[5]),dst=std::stoul(argv[6]),scale=std::stoul(argv[8]);
 std::wstring sig=argv[7];if(w<64||h<32||w>4096||h>2160||!src||dst<src||dst>240||(sig!=L"SDR"&&sig!=L"PQ")||(scale!=0&&scale!=1&&scale!=2&&scale!=4))throw std::runtime_error("Unsupported PoC parameters");
 UINT encoding=sig==L"PQ"?2:0;
 auto inPath=std::filesystem::path(argv[1]),outPath=std::filesystem::path(argv[2]);
 if(std::filesystem::exists(outPath))throw std::runtime_error("Output already exists");
 const size_t count=size_t(w)*h*4,bytes=count*sizeof(Pix);
 const auto nbytes=std::filesystem::file_size(inPath);if(nbytes%bytes||nbytes/bytes<2)throw std::runtime_error("Invalid raw input");
 const uint64_t frames=nbytes/bytes,outputFrames=(frames*dst+src-1)/src;
 std::ifstream in(inPath,std::ios::binary);std::ofstream out(outPath,std::ios::binary);if(!in||!out)throw std::runtime_error("File open failed");
 LoadShaders(shaders);
 CComPtr<IDXGIFactory1> factory;check(CreateDXGIFactory1(__uuidof(IDXGIFactory1),(void**)&factory.p),"DXGI factory");
 CComPtr<IDXGIAdapter1> adapter;DXGI_ADAPTER_DESC1 desc{};
 for(UINT i=0;;++i){CComPtr<IDXGIAdapter1> a;auto hr=factory->EnumAdapters1(i,&a);if(hr==DXGI_ERROR_NOT_FOUND)break;check(hr,"adapter enumeration");check(a->GetDesc1(&desc),"adapter description");if(!(desc.Flags&DXGI_ADAPTER_FLAG_SOFTWARE)&&desc.VendorId==0x10de){adapter=a;break;}}
 if(!adapter)throw std::runtime_error("No NVIDIA hardware adapter");
 LARGE_INTEGER driver{};const bool driverKnown=SUCCEEDED(adapter->CheckInterfaceSupport(__uuidof(IDXGIDevice),&driver));
 CComPtr<ID3D11Device> dev;CComPtr<ID3D11DeviceContext> ctx;D3D_FEATURE_LEVEL level;D3D_FEATURE_LEVEL wanted[]={D3D_FEATURE_LEVEL_11_1};
 check(D3D11CreateDevice(adapter,D3D_DRIVER_TYPE_UNKNOWN,nullptr,0,wanted,1,D3D11_SDK_VERSION,&dev,&level,&ctx),"D3D11 device");
 std::wcerr<<L"Adapter: "<<desc.Description<<L"; driver: ";
 if(driverKnown)std::wcerr<<HIWORD(driver.HighPart)<<L"."<<LOWORD(driver.HighPart)<<L"."<<HIWORD(driver.LowPart)<<L"."<<LOWORD(driver.LowPart);else std::wcerr<<L"unavailable";
 std::wcerr<<L"\n";
 CEchoFlow flow;CEchoSynth11 synth;flow.SetAnalysisScale(scale);
 if(!flow.Init(dev)||!flow.Ensure(dev,w,h)){std::wcerr<<flow.Status()<<L"\n";throw std::runtime_error("Flow init");}
 if(!synth.Init(dev)||!synth.Ensure(dev,w,h)){std::wcerr<<synth.Status()<<L"\n";throw std::runtime_error("Synth init");}
 Texture a,b,g,r;a.init(dev,w,h,D3D11_BIND_SHADER_RESOURCE);b.init(dev,w,h,D3D11_BIND_SHADER_RESOURCE);g.init(dev,w,h,D3D11_BIND_UNORDERED_ACCESS);r.init(dev,w,h,0,true);
 std::vector<Pix> prev(count),next(count),result(count);
 auto read=[&](std::vector<Pix>& p){if(!in.read(reinterpret_cast<char*>(p.data()),bytes))throw std::runtime_error("Truncated frame");};
 auto write=[&](const std::vector<Pix>& p){if(!out.write(reinterpret_cast<const char*>(p.data()),bytes))throw std::runtime_error("Output write failed");};
 auto upload=[&](Texture& t,const std::vector<Pix>& p){ctx->UpdateSubresource(t.tex,0,nullptr,p.data(),w*8,0);};
 Timer flowTimer(dev),synthTimer(dev);double flowMs=0,synthMs=0;uint64_t measured=0,inserted=0,j=0;auto start=Clock::now();
 read(prev);upload(a,prev);flow.Prime(ctx,a.srv,encoding,203.0f);
 for(uint64_t pair=0;pair+1<frames;++pair){
  read(next);upload(b,next);bool motion=false;
  while(j<outputFrames&&j*src<(pair+1)*dst){
   auto rem=j*src-pair*dst;
   if(!rem)write(prev);
   else{
    const bool newMotion=!motion;
    if(newMotion){flowTimer.begin(ctx);flow.Measure(ctx,b.srv,a.srv,encoding,203.0f);flowTimer.finish(ctx);++measured;motion=true;}
    synthTimer.begin(ctx);if(!synth.Make(ctx,a.srv,b.srv,flow.MotionView(),g.uav,float(rem)/dst,encoding,203.0f,0.0f,0.0f))throw std::runtime_error("Synthesis failed");synthTimer.finish(ctx);
    ctx->CopyResource(r.tex,g.tex);D3D11_MAPPED_SUBRESOURCE m{};check(ctx->Map(r.tex,0,D3D11_MAP_READ,0,&m),"Readback");
    for(UINT y=0;y<h;++y)memcpy(result.data()+size_t(y)*w*4,static_cast<char*>(m.pData)+size_t(y)*m.RowPitch,w*8);ctx->Unmap(r.tex,0);if(newMotion)flowMs+=flowTimer.result(ctx);synthMs+=synthTimer.result(ctx);write(result);++inserted;
   }
   ++j;
  }
  if(!motion)flow.Prime(ctx,b.srv,encoding,203.0f);
  std::swap(a,b);prev.swap(next);
 }
 while(j<outputFrames){write(prev);++j;}
 out.flush();if(!out)throw std::runtime_error("Output flush failed");check(dev->GetDeviceRemovedReason(),"Device removed");
 double secs=std::chrono::duration<double>(Clock::now()-start).count();
 std::cout<<std::fixed<<std::setprecision(6)<<"{\"input_frames\":"<<frames<<",\"output_frames\":"<<outputFrames<<",\"generated_frames\":"<<inserted<<",\"flow_scale\":"<<flow.AnalysisScale()<<",\"flow_ms_per_pair\":"<<(measured?flowMs/measured:0)<<",\"synth_ms_per_frame\":"<<(inserted?synthMs/inserted:0)<<",\"wall_seconds\":"<<secs<<",\"output_fps\":"<<outputFrames/secs<<"}\n";return 0;
 }catch(const std::exception& e){std::cerr<<"ERROR: "<<e.what()<<"\n";return 1;}}
