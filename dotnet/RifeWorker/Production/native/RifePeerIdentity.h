// Match Windows executable identity, not textual aliases (drive, casing,
// extended path or 8.3 spelling). Failure to resolve either file fails closed.
#pragma once
#include <windows.h>
#include <cstring>
#include <stdexcept>
#include <string>
struct RifePeerFileIdentity {
    FILE_ID_INFO id{};
    explicit RifePeerFileIdentity(const std::wstring& path) {
        HANDLE h=CreateFileW(path.c_str(),FILE_READ_ATTRIBUTES,FILE_SHARE_READ|FILE_SHARE_WRITE|FILE_SHARE_DELETE,
            nullptr,OPEN_EXISTING,FILE_ATTRIBUTE_NORMAL,nullptr);
        if(h==INVALID_HANDLE_VALUE)throw std::runtime_error("RIFE peer file open Win32 "+std::to_string(GetLastError()));
        BOOL ok=GetFileInformationByHandleEx(h,FileIdInfo,&id,sizeof id);
        DWORD err=ok?ERROR_SUCCESS:GetLastError();CloseHandle(h);
        if(!ok)throw std::runtime_error("RIFE peer file identity Win32 "+std::to_string(err));
    }
    bool same(const RifePeerFileIdentity& other)const noexcept {
        return id.VolumeSerialNumber==other.id.VolumeSerialNumber&&
            std::memcmp(id.FileId.Identifier,other.id.FileId.Identifier,sizeof id.FileId.Identifier)==0;
    }
};
