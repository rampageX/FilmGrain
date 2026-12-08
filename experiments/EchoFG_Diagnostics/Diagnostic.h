// SPDX-License-Identifier: MIT
// EGM04-A4 read-only GPU snapshots. Included in the isolated DropIn source only.
#include <fstream>
namespace egm {
struct Capture { std::filesystem::path dir; };
static Capture* active=nullptr;
static void file(const std::filesystem::path& p,const void* bytes,size_t count){
 std::ofstream f(p,std::ios::binary);
 if(!f||!f.write(static_cast<const char*>(bytes),static_cast<std::streamsize>(count)))throw std::runtime_error("Diagnostic write failed");
}
static void texture(ID3D11DeviceContext* c,ID3D11Texture2D* src,const std::filesystem::path& p){
 D3D11_TEXTURE2D_DESC x{};src->GetDesc(&x);
 UINT bpp=x.Format==DXGI_FORMAT_R16G16_FLOAT?4u:x.Format==DXGI_FORMAT_R8_UNORM?1u:0u;
 if(!bpp||x.ArraySize!=1||x.MipLevels!=1||x.SampleDesc.Count!=1)throw std::runtime_error("Diagnostic texture format");
 CComPtr<ID3D11Device> d;c->GetDevice(&d);
 x.Usage=D3D11_USAGE_STAGING;x.BindFlags=0;x.CPUAccessFlags=D3D11_CPU_ACCESS_READ;x.MiscFlags=0;
 CComPtr<ID3D11Texture2D> dst;ck(d->CreateTexture2D(&x,nullptr,&dst),"Diagnostic texture staging");
 const size_t row=size_t(x.Width)*bpp;Bytes data(row*x.Height);
 c->CopyResource(dst,src);
 D3D11_MAPPED_SUBRESOURCE m{};ck(c->Map(dst,0,D3D11_MAP_READ,0,&m),"Diagnostic texture map");
 if(m.RowPitch<row){c->Unmap(dst,0);throw std::runtime_error("Diagnostic row pitch");}
 for(UINT y=0;y<x.Height;++y)memcpy(data.data()+y*row,static_cast<const uint8_t*>(m.pData)+size_t(y)*m.RowPitch,row);
 c->Unmap(dst,0);file(p,data.data(),data.size());
}
static void buffer(ID3D11DeviceContext* c,UINT slot,const wchar_t* name){
 CComPtr<ID3D11UnorderedAccessView> view;c->CSGetUnorderedAccessViews(slot,1,&view);
 if(!view.p)throw std::runtime_error("Diagnostic UAV missing");
 CComPtr<ID3D11Resource> res;view->GetResource(&res);D3D11_RESOURCE_DIMENSION kind{};res->GetType(&kind);
 if(kind!=D3D11_RESOURCE_DIMENSION_BUFFER)throw std::runtime_error("Diagnostic UAV type");
 auto* src=static_cast<ID3D11Buffer*>(res.p);
 D3D11_BUFFER_DESC x{};src->GetDesc(&x);
 if(x.StructureByteStride!=4||x.ByteWidth%4)throw std::runtime_error("Diagnostic buffer layout");
 CComPtr<ID3D11Device> d;c->GetDevice(&d);
 x.Usage=D3D11_USAGE_STAGING;x.BindFlags=0;x.CPUAccessFlags=D3D11_CPU_ACCESS_READ;x.MiscFlags=0;x.StructureByteStride=0;
 CComPtr<ID3D11Buffer> dst;ck(d->CreateBuffer(&x,nullptr,&dst),"Diagnostic buffer staging");
 Bytes data(x.ByteWidth);
 ID3D11UnorderedAccessView* v=nullptr;c->CSSetUnorderedAccessViews(slot,1,&v,nullptr);
 c->CopyResource(dst,src);
 v=view.p;c->CSSetUnorderedAccessViews(slot,1,&v,nullptr);
 D3D11_MAPPED_SUBRESOURCE m{};ck(c->Map(dst,0,D3D11_MAP_READ,0,&m),"Diagnostic buffer map");
 memcpy(data.data(),m.pData,data.size());c->Unmap(dst,0);
 file(active->dir/name,data.data(),data.size());
}
static void hook(ID3D11DeviceContext* c,int e,bool end){
 if(!active||!end)return;
 if(e==CEchoSynth11::Hyp1){
  buffer(c,2,L"cover_current.u32");buffer(c,4,L"cover_reversed.u32");
  buffer(c,0,L"error_current.f32");buffer(c,1,L"error_reversed.f32");
 }else if(e==CEchoSynth11::Hyp2){
  buffer(c,10,L"choice_before.u32");
 }else if(e==CEchoSynth11::Holes){
  buffer(c,10,L"choice_after.u32");buffer(c,5,L"cell_vector.rg16f");buffer(c,2,L"cell_doubt.f32");
 }
}
}
