#pragma once
#include <cstdint>
#include <ostream>
#include <stdexcept>
#include <limits>

// AV1 NVENC returns low-overhead OBU temporal units. Keep the driver's
// presentation index and original coded packet order, exactly as IVF muxing
// of compressed FFmpeg packets does. Header count is finalized at EOS.
class IvfWriter {
    std::ostream& out;
    uint64_t frames=0,bytes=0;
    void raw(const char* p,size_t n) {
        out.write(p,n);if(!out)throw std::runtime_error("Writing AV1 IVF failed");
    }
    void le(uint64_t value,unsigned n) {
        char p[8];for(unsigned i=0;i<n;++i)p[i]=char(value>>(8*i));
        raw(p,n);bytes+=n;
    }
public:
    IvfWriter(std::ostream& output,uint32_t w,uint32_t h,uint32_t n,uint32_t d):out(output) {
        if(!w||!h||w>65535||h>65535||!n||!d)throw std::invalid_argument("Invalid IVF geometry or rate");
        raw("DKIF",4);bytes+=4;le(0,2);le(32,2);raw("AV01",4);bytes+=4;
        le(w,2);le(h,2);le(n,4);le(d,4);le(0,4);le(0,4);
    }
    void write(const uint8_t* data,size_t len,uint64_t pts,bool) {
        if(!data||!len||len>std::numeric_limits<uint32_t>::max()||frames>=std::numeric_limits<uint32_t>::max())
            throw std::runtime_error("Invalid AV1 IVF temporal unit or count");
        le(len,4);le(pts,8);raw(reinterpret_cast<const char*>(data),len);bytes+=len;++frames;
    }
    void finish() {
        out.seekp(24);if(!out)throw std::runtime_error("IVF seek failed");
        uint64_t total=bytes;le(frames,4);bytes=total;
        out.seekp(0,std::ios::end);if(!out)throw std::runtime_error("IVF end seek failed");
    }
    uint64_t count() const {return frames;}
    uint64_t size() const {return bytes;}
};
