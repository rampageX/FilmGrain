// SPDX-License-Identifier: MIT
// GPU-resident timing only; does not modify the E1 interpolation implementation.
#include "stdafx.h"
#include "ShaderLoader.h"
#include "EchoFlow.h"
#include "EchoSynth11.h"
#include <dxgi.h>
#include <chrono>
#include <iostream>
#include <iomanip>
#include <vector>
#include <array>
#include <algorithm>
#include <filesystem>
#include <thread>
#include <cstdint>
#include <string>
using Clock=std::chrono::steady_clock;
void check(HRESULT hr,const char* msg){if(FAILED(hr))throw std::runtime_error(std::string(msg)+" HRESULT="+std::to_string(static_cast<unsigned>(hr)));}
struct Tex{
 CComPtr<ID3D11Texture2D> t; CComPtr<ID3D11ShaderResourceView> s; CComPtr<ID3D11UnorderedAccessView> u;
 void init(ID3D11Device* d,UINT w,UINT h,UINT flags, bool staging=false){
  D3D11_TEXTURE2D_DESC a{};a.Width=w;a.Height=h;a.MipLevels=1;a.ArraySize=1;a.Format=DXGI_FORMAT_R16G16B16A16_UNORM;a.SampleDesc.Count=1;
  a.Usage=staging?D3D11_USAGE_STAGING:D3D11_USAGE_DEFAULT;a.BindFlags=flags;a.CPUAccessFlags=staging?D3D11_CPU_ACCESS_READ:0;
  check(d->CreateTexture2D(&a,nullptr,&t),"texture");
  if(flags&D3D11_BIND_SHADER_RESOURCE)check(d->CreateShaderResourceView(t,nullptr,&s),"SRV");
  if(flags&D3D11_BIND_UNORDERED_ACCESS)check(d->CreateUnorderedAccessView(t,nullptr,&u),"UAV");
 }
};
struct QueryBatch{
 CComPtr<ID3D11Query> dis;std::vector<CComPtr<ID3D11Query>> stamps;unsigned used=0;
 QueryBatch(ID3D11Device* d,unsigned n):stamps(n){
  D3D11_QUERY_DESC q{D3D11_QUERY_TIMESTAMP_DISJOINT,0};check(d->CreateQuery(&q,&dis),"disjoint");
  q.Query=D3D11_QUERY_TIMESTAMP;
  for(auto& s:stamps)check(d->CreateQuery(&q,&s),"timestamp");
 }
 void begin(ID3D11DeviceContext* c){used=0;c->Begin(dis);}
 void stamp(ID3D11DeviceContext* c){if(used>=stamps.size())throw std::runtime_error("timestamp capacity");c->End(stamps[used++]);}
 std::vector<double> finish(ID3D11DeviceContext* c){
  c->End(dis);c->Flush();auto limit=Clock::now()+std::chrono::seconds(90);
  auto wait=[&](ID3D11Query* q,void* p,UINT n){for(;;){auto hr=c->GetData(q,p,n,0);if(hr==S_OK)return;check(hr,"GetData");if(Clock::now()>limit)throw std::runtime_error("GPU timing timeout");std::this_thread::yield();}};
  D3D11_QUERY_DATA_TIMESTAMP_DISJOINT f{};wait(dis,&f,sizeof(f));if(f.Disjoint||!f.Frequency)throw std::runtime_error("Disjoint GPU timer");
  std::vector<double> r;UINT64 start=0,previous=0;
  for(unsigned i=0;i<used;i++){UINT64 tick=0;wait(stamps[i],&tick,sizeof(tick));if(!i)start=tick;else if(tick<previous)throw std::runtime_error("Nonmonotonic GPU timer");previous=tick;r.push_back(1000.0*double(tick-start)/double(f.Frequency));}
  return r;
 }
};
struct PassMark{int pass;bool end;};
static QueryBatch* hookBatch=nullptr;
static std::vector<PassMark> marks;
static void Hook(ID3D11DeviceContext* c,int pass,bool end){hookBatch->stamp(c);marks.push_back({pass,end});}
static double median(std::vector<double> v){std::sort(v.begin(),v.end());return (v[(v.size()-1)/2]+v[v.size()/2])*0.5;}
static double quantile(std::vector<double> v,double q){std::sort(v.begin(),v.end());return v[static_cast<size_t>(q*(v.size()-1))];}
static void stats(const char* name,const std::vector<double>& v){std::cout<<'"'<<name<<"\":{\"median_ms\":"<<median(v)<<",\"p90_ms\":"<<quantile(v,.9)<<",\"min_ms\":"<<*std::min_element(v.begin(),v.end())<<",\"max_ms\":"<<*std::max_element(v.begin(),v.end())<<"}";}
int wmain(int argc,wchar_t** argv){try{
 if(argc!=6){std::cerr<<"EchoProfile width height flow_scale synth_scale SDR|PQ\n";return 2;}
 UINT w=std::stoul(argv[1]),h=std::stoul(argv[2]),fs=std::stoul(argv[3]),ss=std::stoul(argv[4]);
 std::wstring signal=argv[5];if((w!=1920||h!=1080)&&(w!=3840||h!=2160))throw std::runtime_error("Profile dimensions");
 if((fs!=1&&fs!=2&&fs!=4)||(ss!=2&&ss!=4)||(signal!=L"SDR"&&signal!=L"PQ"))throw std::runtime_error("Profile parameters");
 const UINT encoding=signal==L"PQ"?2:0;
 LoadShaders(std::filesystem::absolute(argv[0]).parent_path()/L"upstream");
 CComPtr<IDXGIFactory1> factory;check(CreateDXGIFactory1(__uuidof(IDXGIFactory1),(void**)&factory.p),"factory");
 CComPtr<IDXGIAdapter1> adapter;DXGI_ADAPTER_DESC1 desc{};
 for(UINT i=0;;i++){CComPtr<IDXGIAdapter1> candidate;auto hr=factory->EnumAdapters1(i,&candidate);if(hr==DXGI_ERROR_NOT_FOUND)break;check(hr,"adapter enumeration");check(candidate->GetDesc1(&desc),"adapter description");if(!(desc.Flags&DXGI_ADAPTER_FLAG_SOFTWARE)&&desc.VendorId==0x10de){adapter=candidate;break;}}
 if(!adapter)throw std::runtime_error("No NVIDIA hardware adapter");
 CComPtr<ID3D11Device> d;CComPtr<ID3D11DeviceContext> c;D3D_FEATURE_LEVEL wanted[]={D3D_FEATURE_LEVEL_11_1},level{};
 check(D3D11CreateDevice(adapter,D3D_DRIVER_TYPE_UNKNOWN,nullptr,0,wanted,1,D3D11_SDK_VERSION,&d,&level,&c),"D3D11");
 LARGE_INTEGER driver{};std::wcerr<<L"Adapter: "<<desc.Description<<L"; driver: ";
 if(SUCCEEDED(adapter->CheckInterfaceSupport(__uuidof(IDXGIDevice),&driver)))std::wcerr<<HIWORD(driver.HighPart)<<L"."<<LOWORD(driver.HighPart)<<L"."<<HIWORD(driver.LowPart)<<L"."<<LOWORD(driver.LowPart);
 else std::wcerr<<L"unavailable";std::wcerr<<L"\n";
 CEchoFlow flow;CEchoSynth11 synth;flow.SetAnalysisScale(fs);synth.SetAnalysisScale(ss);
 if(!flow.Init(d)||!flow.Ensure(d,w,h)){std::wcerr<<flow.Status()<<L"\n";throw std::runtime_error("Flow initialization");}
 if(!synth.Init(d)||!synth.Ensure(d,w,h)){std::wcerr<<synth.Status()<<L"\n";throw std::runtime_error("Synth initialization");}
 // Four GPU-resident translated textures. SDR and PQ code values, NOT HDR reference content.
 // No per-frame uploads, CPU readbacks or disk writes in the measured loop.
 std::array<Tex,4> input;Tex output,staging;
 std::vector<uint16_t> pixels(size_t(w)*h*4);
 for(UINT k=0;k<input.size();k++){
  input[k].init(d,w,h,D3D11_BIND_SHADER_RESOURCE);
  for(UINT y=0;y<h;y++)for(UINT x=0;x<w;x++){
   const UINT xx=(x+w-k*7)%w,yy=(y+h-k*3)%h;
   const UINT pattern=((xx/32)^(yy/24))&1;
   const UINT base=pattern?36000:10000;
   const bool box=xx>w/4&&xx<w/2&&yy>h/4&&yy<h/2;
   auto n=(size_t(y)*w+x)*4;
   pixels[n]=uint16_t(box?51000:base+(xx%256)*50);
   pixels[n+1]=uint16_t(box?8000:base+(yy%256)*40);
   pixels[n+2]=uint16_t(box?15000:base+((xx+yy)%256)*45);
   pixels[n+3]=65535;
  }
  c->UpdateSubresource(input[k].t,0,nullptr,pixels.data(),w*8,0);
 }
 pixels.clear();pixels.shrink_to_fit();
 output.init(d,w,h,D3D11_BIND_UNORDERED_ACCESS);staging.init(d,w,h,0,true);
 flow.Prime(c,input[0].s,encoding,203.0f);unsigned prev=0;
 // Ping-pong traversal keeps the motion nonzero without a wraparound scene cut.
 constexpr unsigned seq[]={1,2,3,2,1,0};
 unsigned cursor=0;
 auto pair=[&](QueryBatch* q){
  unsigned now=seq[cursor++%6];
  if(q)q->stamp(c);
  flow.Measure(c,input[now].s,input[prev].s,encoding,203.0f);
  if(q)q->stamp(c);
  if(!synth.Make(c,input[prev].s,input[now].s,flow.MotionView(),output.u,.5f,encoding,203.0f,0.f,0.f))throw std::runtime_error("Synthesis failed");
  if(q)q->stamp(c);
  prev=now;
 };
 constexpr unsigned warm=24,n=36,batches=3;
 QueryBatch warmQ(d,3*warm);warmQ.begin(c);for(unsigned i=0;i<warm;i++)pair(&warmQ);warmQ.finish(c);
 std::vector<double> fl,sy,total,wall;
 QueryBatch q(d,3*n);
 for(unsigned b=0;b<batches;b++){
  auto t=Clock::now();q.begin(c);for(unsigned i=0;i<n;i++)pair(&q);auto v=q.finish(c);
  wall.push_back(std::chrono::duration<double,std::milli>(Clock::now()-t).count()/n);
  for(unsigned i=0;i<n;i++){fl.push_back(v[i*3+1]-v[i*3]);sy.push_back(v[i*3+2]-v[i*3+1]);total.push_back(v[i*3+2]-v[i*3]);}
 }
 // Separate pass-level profiling (extra timestamp overhead excluded from the main timing).
 std::array<std::vector<double>,CEchoSynth11::EntryCount> passes;
 QueryBatch pq(d,128);
 for(unsigned i=0;i<6;i++){
  marks.clear();hookBatch=&pq;CEchoSynth11::s_passHook=Hook;pq.begin(c);pair(nullptr);auto v=pq.finish(c);
  CEchoSynth11::s_passHook=nullptr;hookBatch=nullptr;
  if(v.size()!=marks.size()||marks.size()%2)throw std::runtime_error("Pass timing markers");
  std::array<double,CEchoSynth11::EntryCount> sums{};
  for(size_t j=0;j<marks.size();j+=2){
   auto a=marks[j],b=marks[j+1];
   if(a.end||!b.end||a.pass!=b.pass||a.pass<0||a.pass>=CEchoSynth11::EntryCount)throw std::runtime_error("Pass timing mismatch");
   sums[a.pass]+=v[j+1]-v[j];
  }
  for(size_t j=0;j<sums.size();j++)passes[j].push_back(sums[j]);
 }
 // Read one completed frame only after timing. Check alpha and output variation.
 c->CopyResource(staging.t,output.t);D3D11_MAPPED_SUBRESOURCE m{};check(c->Map(staging.t,0,D3D11_MAP_READ,0,&m),"readback");
 uint16_t lo=65535,hi=0;uint64_t badAlpha=0;
 for(UINT y=0;y<h;y++){auto row=reinterpret_cast<const uint16_t*>(static_cast<const char*>(m.pData)+size_t(y)*m.RowPitch);
  for(UINT x=0;x<w;x++){lo=std::min(lo,row[4*x]);hi=std::max(hi,row[4*x]);if(row[4*x+3]!=65535)badAlpha++;}
 }
 c->Unmap(staging.t,0);check(d->GetDeviceRemovedReason(),"device removed");
 if(badAlpha||hi==lo)throw std::runtime_error("Invalid output sanity check");
 const char* passNames[]={"Clear","Err0","Box5","ErrA","Splat","Hyp1","Hyp2","Holes","Synth","MarkPrep","MarkLarge","MarkUpdate","GrainStat"};
 std::cout<<std::fixed<<std::setprecision(6)<<"{\"width\":"<<w<<",\"height\":"<<h<<",\"signal\":\""<<(encoding?"PQ":"SDR")<<"\",\"flow_scale\":"<<flow.AnalysisScale()<<",\"synth_scale\":"<<synth.AnalysisScale()<<",\"warmup_pairs\":"<<warm<<",\"measured_pairs\":"<<fl.size()<<",\"rgb_min\":"<<lo<<",\"rgb_max\":"<<hi<<",";
 stats("flow",fl);std::cout<<",";stats("synth",sy);std::cout<<",";stats("pair",total);std::cout<<",";stats("batch_wall_per_pair",wall);
 std::cout<<",\"gpu_resident_pair_equivalent_output_fps\":"<<2000.0/median(total)<<",\"synth_pass_median_ms\":{";
 for(unsigned i=0;i<passes.size();i++){if(i)std::cout<<",";std::cout<<'"'<<passNames[i]<<"\":"<<median(passes[i]);}
 std::cout<<"}}\n";return 0;
 }catch(const std::exception& e){std::cerr<<"ERROR: "<<e.what()<<"\n";return 1;}
}
