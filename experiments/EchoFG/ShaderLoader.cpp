#include "stdafx.h"
#include "ShaderLoader.h"
#include <d3dcompiler.h>
#include <iostream>
#include <array>
static std::array<CComPtr<ID3DBlob>,ShaderTotal> blobs;
void CompileShaders(const std::filesystem::path& dir){
 const char* entries[]={"Luma","TileMode","Decide","Apply","Clear","Err0","Box5","ErrA","Splat","Hyp1","Hyp2","Holes","Synth","MarkPrep","MarkLarge","MarkUpdate","GrainStat"};
 for(UINT i=0;i<ShaderTotal;++i){
  auto file=dir/(i<6?L"cs_echo_flow.hlsl":i<10?L"cs_echo_flowfix.hlsl":L"cs_echo_synth.hlsl");
  char digit[]={char('0'+i),0};D3D_SHADER_MACRO macros[]={{"PASS",digit},{nullptr,nullptr}};
  CComPtr<ID3DBlob> errors;
  auto hr=D3DCompileFromFile(file.c_str(),i<6?macros:nullptr,D3D_COMPILE_STANDARD_FILE_INCLUDE,i<6?"main":entries[i-6],"cs_5_0",D3DCOMPILE_OPTIMIZATION_LEVEL3,0,&blobs[i],&errors);
  if(errors)std::cerr.write(static_cast<const char*>(errors->GetBufferPointer()),errors->GetBufferSize());
  if(FAILED(hr))throw std::runtime_error("Shader compile failed: "+std::to_string(i));
  hr=D3DWriteBlobToFile(blobs[i],(dir/(std::to_wstring(i)+L".cso")).c_str(),TRUE);
  if(FAILED(hr))throw std::runtime_error("Shader bytecode write failed: "+std::to_string(i));
 }
}
void LoadShaders(const std::filesystem::path& dir){
 for(UINT i=0;i<ShaderTotal;++i){
  auto hr=D3DReadFileToBlob((dir/(std::to_wstring(i)+L".cso")).c_str(),&blobs[i]);
  if(FAILED(hr))throw std::runtime_error("Shader bytecode unavailable: "+std::to_string(i));
 }
}
HRESULT GetDataFromResource(LPVOID& data,DWORD& size,UINT id){
 if(id>=ShaderTotal||!blobs[id])return E_FAIL;
 data=blobs[id]->GetBufferPointer();size=static_cast<DWORD>(blobs[id]->GetBufferSize());return S_OK;
}
