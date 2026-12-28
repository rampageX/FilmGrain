// FGS standalone resource adapter; not part of upstream.
#pragma once
#include <stdexcept>
#include <cstdio>
inline HRESULT GetDataFromResource(LPVOID& data,DWORD& size,UINT id){
 auto module=GetModuleHandleW(nullptr);
 auto r=FindResourceW(module,MAKEINTRESOURCEW(id),L"FILE");
 if(!r)return HRESULT_FROM_WIN32(GetLastError());
 size=SizeofResource(module,r);auto h=LoadResource(module,r);
 if(!h||!size)return E_FAIL;
 data=LockResource(h);return data?S_OK:E_FAIL;
}
#define DLog(...) do { std::fputs("Upstream D3D11 initialization failed\n",stderr); } while(0)
