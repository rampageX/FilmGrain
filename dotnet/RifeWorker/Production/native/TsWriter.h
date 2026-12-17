#pragma once
// A deliberately small, video-only MPEG-TS bridge. NVENC supplies Annex-B HEVC access
// units in decoding order and the original presentation index, even with B frames.
// FFmpeg performs the final Matroska/audio mux. No raw pixels go through this writer.
#include <algorithm>
#include <array>
#include <cstdint>
#include <cstring>
#include <ostream>
#include <stdexcept>
#include <vector>

class TsWriter {
    static constexpr unsigned pmtPid=0x1000, videoPid=0x100;
    std::ostream& out;
    uint32_t num, den, reorder;
    uint8_t streamType;
    unsigned patCC=0,pmtCC=0,videoCC=0;
    uint64_t frames=0, bytes=0;
    static uint32_t crc(const std::vector<uint8_t>& v) {
        uint32_t c=0xffffffffu;
        for(uint8_t b:v) {
            c^=uint32_t(b)<<24;
            for(int i=0;i<8;i++) c=(c<<1)^((c&0x80000000u)?0x04c11db7u:0u);
        }
        return c;
    }
    void packet(const std::array<uint8_t,188>& p) {
        out.write(reinterpret_cast<const char*>(p.data()),p.size());
        if(!out) throw std::runtime_error("Writing MPEG-TS failed");
        bytes+=p.size();
    }
    void psi(unsigned pid,unsigned& cc,std::vector<uint8_t> section) {
        uint32_t c=crc(section);
        for(int i=24;i>=0;i-=8) section.push_back(uint8_t(c>>i));
        std::array<uint8_t,188> p; p.fill(0xff);
        p[0]=0x47;p[1]=uint8_t(0x40|(pid>>8));p[2]=uint8_t(pid);p[3]=uint8_t(0x10|(cc++&15));
        p[4]=0; // pointer_field
        std::copy(section.begin(),section.end(),p.begin()+5);packet(p);
    }
    void tables() {
        psi(0,patCC,{0x00,0xb0,0x0d,0x00,0x01,0xc1,0x00,0x00,0x00,0x01,0xf0,0x00});
        // HEVC stream type 0x24, program 1, PCR/video PID 0x100.
        psi(pmtPid,pmtCC,{0x02,0xb0,0x12,0x00,0x01,0xc1,0x00,0x00,0xe1,0x00,0xf0,0x00,streamType,0xe1,0x00,0xf0,0x00});
    }
    uint64_t clock(uint64_t frame) const {
        // GCC (including x64 UCRT64) provides a wide intermediate; no cumulative rounding.
        return static_cast<uint64_t>((static_cast<unsigned __int128>(frame)*90000u*den+num/2)/num);
    }
    static void timestamp(uint8_t* p,unsigned prefix,uint64_t t) {
        t&=0x1ffffffffull;
        p[0]=uint8_t((prefix<<4)|((t>>29)&0x0e)|1);
        p[1]=uint8_t(t>>22);
        p[2]=uint8_t(((t>>14)&0xfe)|1);
        p[3]=uint8_t(t>>7);
        p[4]=uint8_t(((t<<1)&0xfe)|1);
    }
    static void pcr(uint8_t* p,uint64_t t) {
        t&=0x1ffffffffull;
        p[0]=uint8_t(t>>25);p[1]=uint8_t(t>>17);p[2]=uint8_t(t>>9);p[3]=uint8_t(t>>1);
        p[4]=uint8_t(((t&1)<<7)|0x7e);p[5]=0;
    }
public:
    TsWriter(std::ostream& output,uint32_t n,uint32_t d,uint32_t reorderFrames=2,bool h264=false):out(output),num(n),den(d),reorder(reorderFrames),streamType(h264?0x1b:0x24) {
        if(!n||!d||n>100000000||d>100000000||reorder>4) throw std::invalid_argument("Invalid TS rate");
    }
    uint64_t count() const {return frames;}
    uint64_t size() const {return bytes;}
    void write(const uint8_t* data,size_t len,uint64_t ptsIndex,bool key) {
        if(!data||len<4) throw std::runtime_error("Empty encoded access unit");
        // Match the selected B-frame reorder allowance. PCR starts at one
        // second; the shared remux timeline removes the uniform offset.
        const uint64_t pts=90000+clock(ptsIndex+reorder),dts=90000+clock(frames);
        if(pts<dts) throw std::runtime_error("NVENC timestamp exceeded configured reorder allowance");
        if(frames%30==0||key) tables();
        uint8_t h[19]={0,0,1,0xe0,0,0,0x80,0xc0,10};
        timestamp(h+9,3,pts);timestamp(h+14,1,dts);
        size_t pos=0, total=len+sizeof(h);
        while(pos<total) {
            bool first=pos==0;
            size_t capacity=first?176:184; // PCR + flags in first TS packet
            size_t take=std::min(capacity,total-pos);
            std::array<uint8_t,188> p;p.fill(0xff);
            p[0]=0x47;p[1]=uint8_t((first?0x40:0)|(videoPid>>8));p[2]=uint8_t(videoPid);
            size_t off=4;
            if(take<184) {
                p[3]=uint8_t(0x30|(videoCC++&15));
                const size_t adapt=183-take;
                p[4]=uint8_t(adapt);
                if(adapt) {
                    p[5]=uint8_t(first?(0x10|(key?0x40:0)):0);
                    if(first) pcr(p.data()+6,dts);
                }
                off+=adapt+1;
            } else p[3]=uint8_t(0x10|(videoCC++&15));
            size_t remaining=take;
            if(pos<sizeof(h)) {
                const size_t k=std::min(remaining,sizeof(h)-pos);
                std::memcpy(p.data()+off,h+pos,k);pos+=k;off+=k;remaining-=k;
            }
            if(remaining) {
                std::memcpy(p.data()+off,data+pos-sizeof(h),remaining);pos+=remaining;
            }
            packet(p);
        }
        ++frames;
    }
};
