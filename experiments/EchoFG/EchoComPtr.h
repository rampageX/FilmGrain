// SPDX-License-Identifier: MIT
#pragma once
// The formal MSVC build retains ATL.  MinGW requires only this small, owning
// COM pointer subset; the upstream snapshots and shader code remain unchanged.
#ifdef _MSC_VER
#include <atlbase.h>
#else
#include <cassert>
#include <memory>
#include <utility>
template<class T> class CComPtr {
public:
    T* p = nullptr;
    CComPtr() noexcept = default;
    CComPtr(T* value) noexcept : p(value) { if (p) p->AddRef(); }
    CComPtr(const CComPtr& other) noexcept : CComPtr(other.p) {}
    CComPtr(CComPtr&& other) noexcept : p(std::exchange(other.p, nullptr)) {}
    ~CComPtr() { Release(); }
    CComPtr& operator=(T* value) noexcept {
        if (value) value->AddRef();
        Release(); p = value; return *this;
    }
    CComPtr& operator=(const CComPtr& other) noexcept { return operator=(other.p); }
    CComPtr& operator=(CComPtr&& other) noexcept {
        if (this != std::addressof(other)) { Release(); p = std::exchange(other.p, nullptr); }
        return *this;
    }
    void Release() noexcept { T* old = std::exchange(p, nullptr); if (old) old->Release(); }
    operator T*() const noexcept { return p; }
    T* operator->() const noexcept { assert(p); return p; }
    // All existing D3D creation calls supply empty pointers, just as ATL requires.
    T** operator&() noexcept { assert(!p); return &p; }
};
#endif
