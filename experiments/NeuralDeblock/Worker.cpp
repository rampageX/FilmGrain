// SPDX-License-Identifier: GPL-3.0-or-later
#include "upstream/stdafx.h"
#include "upstream/Deblock.h"
#include "upstream/CleanParams.h"
#include "upstream/Helper.h"
#include "upstream/resource.h"
#include "NutRelay.h"
#include <dxgi.h>
#include <io.h>
#include <fcntl.h>
#include <chrono>
#include <cmath>
#include <iostream>
#include <memory>
#include <sstream>
#include <string>
using Clock=std::chrono::steady_clock;
using fgs::require;
using fgs::Bytes;
void check(HRESULT hr,const char* msg){if(FAILED(hr))throw std::runtime_error(std::string(msg)+" HRESULT="+std::to_string(unsigned(hr)));}
struct Plane {
 CComPtr<ID3D11Texture2D> input,mid,output,staging;
 CComPtr<ID3D11ShaderResourceView> inSrv,midSrv;
 CComPtr<ID3D11UnorderedAccessView> midUav,outUav;
 unsigned w=0,h=0;
 std::vector<uint16_t> words;
 void init(ID3D11Device* d,unsigned width,unsigned height,bool neural){
  w=width;h=height;words.resize(size_t(w)*h);
  D3D11_TEXTURE2D_DESC desc{};desc.Width=w;desc.Height=h;desc.MipLevels=1;desc.ArraySize=1;desc.Format=DXGI_FORMAT_R16_UNORM;desc.SampleDesc.Count=1;desc.Usage=D3D11_USAGE_DEFAULT;desc.BindFlags=D3D11_BIND_SHADER_RESOURCE;
  check(d->CreateTexture2D(&desc,nullptr,&input),"input texture");
  check(d->CreateShaderResourceView(input,nullptr,&inSrv),"input SRV");
  desc.BindFlags|=D3D11_BIND_UNORDERED_ACCESS;
  if(neural){check(d->CreateTexture2D(&desc,nullptr,&mid),"intermediate texture");check(d->CreateShaderResourceView(mid,nullptr,&midSrv),"intermediate SRV");check(d->CreateUnorderedAccessView(mid,nullptr,&midUav),"intermediate UAV");}
  check(d->CreateTexture2D(&desc,nullptr,&output),"output texture");check(d->CreateUnorderedAccessView(output,nullptr,&outUav),"output UAV");
  desc.BindFlags=0;desc.Usage=D3D11_USAGE_STAGING;desc.CPUAccessFlags=D3D11_CPU_ACCESS_READ;
  check(d->CreateTexture2D(&desc,nullptr,&staging),"readback texture");
 }
 void upload(ID3D11DeviceContext* c,const uint8_t* p,unsigned depth){
  for(size_t i=0;i<words.size();++i){unsigned code=depth==8?p[i]:unsigned(p[2*i])|(unsigned(p[2*i+1])<<8);require(depth==8||code<=1023,"invalid 10-bit input code");words[i]=uint16_t(depth==8?code*257:code*64);}
  c->UpdateSubresource(input,0,nullptr,words.data(),w*2,0);
 }
 void read(ID3D11DeviceContext* c,uint8_t* p,unsigned depth){
  D3D11_MAPPED_SUBRESOURCE map{};check(c->Map(staging,0,D3D11_MAP_READ,0,&map),"GPU readback");
  for(unsigned y=0;y<h;++y){auto row=reinterpret_cast<const uint16_t*>(static_cast<const uint8_t*>(map.pData)+size_t(y)*map.RowPitch);for(unsigned x=0;x<w;++x){auto at=size_t(y)*w+x;unsigned code=depth==8?(unsigned(row[x])+128)/257:std::min(1023u,(unsigned(row[x])+32)/64);if(depth==8)p[at]=uint8_t(code);else{p[at*2]=uint8_t(code);p[at*2+1]=uint8_t(code>>8);}}}
  c->Unmap(staging,0);
 }
};
struct Engine {
 CComPtr<ID3D11Device> device; CComPtr<ID3D11DeviceContext> ctx;
 CGridDeblock grid; CNetDeblock net; Plane planes[3]; fgs::VideoFormat format;
 CComPtr<ID3D11Query> qStart,qEnd,qDisjoint;
 bool neural;int level;size_t count=0;double gpuMs=0,wallMs=0;
 Engine(fgs::VideoFormat fmt,bool useNet,int strength,bool warp=false,bool reference=false):format(fmt),neural(useNet),level(strength){
  require(level>=1&&level<=5,"strength must be 1..5");
  D3D_FEATURE_LEVEL requested=D3D_FEATURE_LEVEL_11_0,actual{};
  if(warp){check(D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_WARP,nullptr,0,&requested,1,D3D11_SDK_VERSION,&device,&actual,&ctx),"explicit WARP self-test device");}
  else{
   CComPtr<IDXGIFactory1> factory;check(CreateDXGIFactory1(__uuidof(IDXGIFactory1),reinterpret_cast<void**>(&factory)),"DXGI factory");
   CComPtr<IDXGIAdapter1> best;SIZE_T memory=0;
   for(UINT i=0;;++i){CComPtr<IDXGIAdapter1> a;auto hr=factory->EnumAdapters1(i,&a);if(hr==DXGI_ERROR_NOT_FOUND)break;check(hr,"enumerate adapter");DXGI_ADAPTER_DESC1 desc{};check(a->GetDesc1(&desc),"adapter description");if(!(desc.Flags&DXGI_ADAPTER_FLAG_SOFTWARE)&&desc.VendorId==0x10de&&(!best||desc.DedicatedVideoMemory>memory)){best=a;memory=desc.DedicatedVideoMemory;}}
   require(best!=nullptr,"No NVIDIA D3D11 hardware device; no software fallback");
   DXGI_ADAPTER_DESC1 desc{};check(best->GetDesc1(&desc),"adapter description");std::wcerr<<L"[Deblock] adapter="<<desc.Description<<L"\n";
   check(D3D11CreateDevice(best,D3D_DRIVER_TYPE_UNKNOWN,nullptr,0,&requested,1,D3D11_SDK_VERSION,&device,&actual,&ctx),"NVIDIA D3D11 device");
  }
  check(grid.Create(device),"Grid shader initialization");
  if(neural){if(reference){LPVOID p=nullptr;DWORD n=0;check(GetDataFromResource(p,n,IDR_DEBLOCK_NET),"reference weights");check(net.Create(device,p,n),"reference net initialization");}else check(net.Create(device),"embedded-weight neural initialization");}
  for(unsigned i=0;i<3;++i)planes[i].init(device,fmt.w/(i?2:1),fmt.h/(i?2:1),neural);
  D3D11_QUERY_DESC q{D3D11_QUERY_TIMESTAMP,0};check(device->CreateQuery(&q,&qStart),"timestamp query");check(device->CreateQuery(&q,&qEnd),"timestamp query");q.Query=D3D11_QUERY_TIMESTAMP_DISJOINT;check(device->CreateQuery(&q,&qDisjoint),"timestamp disjoint query");
 }
 template<class T> void query(ID3D11Query* q,T& value){auto until=Clock::now()+std::chrono::seconds(60);for(;;){auto hr=ctx->GetData(q,&value,sizeof(value),0);if(hr==S_OK)return;check(hr,"D3D11 timing query");require(Clock::now()<until,"D3D11 timing query timeout");Sleep(1);}}
 void process(Bytes& data){
  require(data.size()==format.bytes(),"frame size mismatch");auto start=Clock::now();size_t offset=0;
  Clean::PlaneViews views[3],between[3];
  for(int i=0;i<3;++i){auto& p=planes[i];p.upload(ctx,data.data()+offset,format.depth);offset+=p.words.size()*(format.depth==8?1:2);views[i]={p.inSrv,p.outUav,p.w,p.h,1};between[i]={p.midSrv,p.midUav,p.w,p.h,1};}
  const float step=format.depth==8?1.0f/255.0f:64.0f/65535.0f;
  ctx->Begin(qDisjoint);ctx->End(qStart);
  grid.Measure(ctx,views,3,Clean::kDeblockGrid[level-1],true,false);
  if(neural)require(DeblockByNet(ctx,grid,net,views,between,3,Clean::kDeblockNet[level-1],step),"Neural dispatch failed; no Grid fallback");else grid.Filter(ctx,views,3,step);
  ctx->End(qEnd);ctx->End(qDisjoint);
  for(auto& p:planes)ctx->CopyResource(p.staging,p.output);
  offset=0;for(auto& p:planes){p.read(ctx,data.data()+offset,format.depth);offset+=p.words.size()*(format.depth==8?1:2);}
  check(device->GetDeviceRemovedReason(),"D3D11 device lost");D3D11_QUERY_DATA_TIMESTAMP_DISJOINT freq{};uint64_t a=0,b=0;query(qDisjoint,freq);query(qStart,a);query(qEnd,b);
  if(!freq.Disjoint&&freq.Frequency&&b>=a)gpuMs+=double(b-a)*1000/freq.Frequency;
  wallMs+=std::chrono::duration<double,std::milli>(Clock::now()-start).count();++count;
 }
 void log(){std::cerr<<"[Deblock] frames="<<count<<" algorithm="<<(neural?"Neural":"Grid")<<" strength="<<level<<" shader_gpu_ms_avg="<<gpuMs/std::max(size_t(1),count)<<" upload_dispatch_readback_ms_avg="<<wallMs/std::max(size_t(1),count)<<"\n";}
};
void test(){
 for(unsigned depth:{8u,10u}){
  fgs::VideoFormat f{128,96,depth};Bytes flat(f.bytes()),block(f.bytes());
  auto fill=[&](Bytes& data,bool damaged){size_t samples=size_t(f.w)*f.h*3/2;for(size_t i=0;i<samples;++i){unsigned x=unsigned(i%f.w),y=unsigned(i/f.w);unsigned value=i<size_t(f.w)*f.h?(damaged?80+((x/8+y/8)&1)*6:80):128;if(depth==8)data[i]=uint8_t(value);else{value*=4;data[i*2]=uint8_t(value);data[i*2+1]=uint8_t(value>>8);}}};
  fill(flat,false);fill(block,true);
  for(int s=1;s<=5;++s){
   Engine grid(f,false,s,true);Bytes a=flat;grid.process(a);require(a==flat,"flat picture Grid identity failed");a=block;grid.process(a);require(a!=block,"Grid did not modify artificial blocks");
   Engine opt(f,true,s,true),ref(f,true,s,true,true);a=block;Bytes b=block;opt.process(a);ref.process(b);
   unsigned maxDiff=0;for(size_t i=0;i<a.size();i+=(depth==8?1:2)){int x=a[i],y=b[i];if(depth==10){x|=a[i+1]<<8;y|=b[i+1]<<8;}maxDiff=std::max(maxDiff,unsigned(std::abs(x-y)));}
   std::cerr<<"[self-test] depth="<<depth<<" level="<<s<<" optimized_reference_max_code_delta="<<maxDiff<<"\n";require(maxDiff<=1,"optimized/reference quantized outputs differ by more than one code");
  }
 }
}
// The same engine is used for single-frame previews. The header and marker
// are passed through exactly (including color range and chroma siting).
std::string line(FILE* f){std::string s;for(;;){int c=fgetc(f);require(c!=EOF&&c>=32&&c<=126||c=='\n',"invalid Y4M line");if(c=='\n')return s;require(s.size()<4096,"Y4M line too long");s.push_back(char(c));}}
void y4m(const wchar_t* inPath,const wchar_t* outPath,bool neural,int level){
 FILE* rawIn=nullptr;FILE* rawOut=nullptr;
 require(_wfopen_s(&rawIn,inPath,L"rb")==0&&rawIn,"cannot open preview input");
 std::unique_ptr<FILE,decltype(&fclose)> in(rawIn,fclose);
 auto header=line(in.get());std::istringstream fields(header);std::string word;fields>>word;require(word=="YUV4MPEG2","not Y4M");
 fgs::VideoFormat f;bool progressive=false;
 while(fields>>word){if(word.size()<2)continue;auto v=word.substr(1);if(word[0]=='W')f.w=unsigned(std::stoul(v));else if(word[0]=='H')f.h=unsigned(std::stoul(v));else if(word[0]=='I')progressive=v=="p";else if(word[0]=='C')f.depth=v=="420"||v=="420jpeg"||v=="420mpeg2"?8:v=="420p10"||v=="420p10le"?10:0;}
 require(progressive&&f.depth&&f.w>=2&&f.h>=2&&f.w%2==0&&f.h%2==0&&f.w<=16384&&f.h<=16384,"preview requires progressive 8/10-bit 4:2:0");
 auto marker=line(in.get());require(marker=="FRAME"||marker.rfind("FRAME ",0)==0,"invalid Y4M frame marker");
 Bytes frame(f.bytes());fgs::readExact(in.get(),frame.data(),frame.size());
 Engine e(f,neural,level);e.process(frame);
 require(_wfopen_s(&rawOut,outPath,L"wb")==0&&rawOut,"cannot open preview output");
 std::unique_ptr<FILE,decltype(&fclose)> out(rawOut,fclose);
 auto prefix=header+"\n"+marker+"\n";fgs::writeExact(out.get(),Bytes(prefix.begin(),prefix.end()));fgs::writeExact(out.get(),frame);require(fflush(out.get())==0,"preview output flush failed");e.log();
}
int wmain(int argc,wchar_t** argv){
 try{
  _setmode(_fileno(stdin),_O_BINARY);_setmode(_fileno(stdout),_O_BINARY);
  if(argc==2&&std::wstring(argv[1])==L"--self-test"){test();return 0;}
  require(argc==3||argc==6,"Usage: FgsDeblock.exe grid|neural 1..5 [--y4m input output]");
  std::wstring alg=argv[1],s=argv[2];require((alg==L"grid"||alg==L"neural")&&s.size()==1&&s[0]>=L'1'&&s[0]<=L'5',"invalid deblock options");
  bool neural=alg==L"neural";int strength=s[0]-L'0';
  if(argc==6){require(std::wstring(argv[3])==L"--y4m","unknown preview option");y4m(argv[4],argv[5],neural,strength);return 0;}
  std::unique_ptr<Engine> e;fgs::NutRelay relay;
  relay.run(stdin,stdout,[&](const fgs::VideoFormat& f,Bytes& b){if(!e)e=std::make_unique<Engine>(f,neural,strength);e->process(b);});e->log();return 0;
 }catch(const std::exception& e){std::cerr<<"[Deblock ERROR] "<<e.what()<<"\n";return 1;}
}
