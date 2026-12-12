#pragma once
#include <algorithm>
#include <cstdint>
#include <stdexcept>

// Fixed-width versioned ABI, shared by the native DLL and managed worker.
// The FGS core resolves presets and options; this layer never chooses another codec or rate-control mode.
struct EncoderConfig {
    uint32_t version,preset,average,maxrate,buffer,cq256,bframes,bref,lookahead,aq,temporal,multipass,badapt,scenecut,split,codec;
    void validate() const {
        if(version!=2 || codec<1 || codec>3 || (codec==2 && split!=0 && split!=15) || (preset!=5 && preset!=7) || bframes>4 || lookahead>32 || aq>15 ||
           temporal>1 || multipass>2 || badapt>1 || scenecut>1 ||
           (bref!=0 && bref!=2) || (bref && bframes<2) ||
           (split!=0 && split!=2 && split!=3 && split!=15))
            throw std::invalid_argument("Invalid or unsupported NVENC production configuration");
        if(cq256) {
            if(cq256<256 || cq256>(codec==3?63u:51u)*256 || average || buffer)
                throw std::invalid_argument("CQ uses VBR target quality, zero average/VBV, optional maxrate");
        } else if(!average || maxrate<average || !buffer)
            throw std::invalid_argument("Invalid VBR bitrate / VBV configuration");
    }
    // SDK 12.2 NV_ENC_RC_PARAMS documents depth 0..31 minus B frames.
    // Preserve the requested value in the config; publish the effective depth separately.
    uint32_t effectiveLookahead() const { return std::min(lookahead,31u-bframes); }
    uint32_t poolSize() const {
        return std::max(8u,std::max(4u*(bframes+1u),effectiveLookahead()+bframes+6u));
    }
};
static_assert(sizeof(EncoderConfig)==16*sizeof(uint32_t),"Unexpected managed/native encoder ABI");
