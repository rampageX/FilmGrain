#pragma once
#include <algorithm>
#include <cstdint>
#include <stdexcept>

// V3: explicit HQ settings and driver-resolved AV1 UHQ preset defaults.
// The historical 12.2 header in Source is never changed.
struct ResolvedEncoderConfig {
    uint32_t slots,bframes,bref,lookahead;
};
static_assert(sizeof(ResolvedEncoderConfig)==4*sizeof(uint32_t),"Unexpected resolved encoder ABI");
struct EncoderConfig {
    static constexpr uint32_t Auto=0xffffffffu;
    uint32_t version,preset,average,maxrate,buffer,cq256,bframes,bref,lookahead,aq,temporal,multipass,badapt,scenecut,split,codec,tune;
    bool uhq() const {return codec==3&&tune==5&&preset==4;}
    void validate() const {
        if(version!=3 || codec<1 || codec>3 ||
           (!uhq()&&(tune!=1||(preset!=5&&preset!=7))) ||
           (codec==2&&split!=0&&split!=15) ||
           (bframes>4&&!(uhq()&&bframes==Auto)) ||
           (lookahead>32&&!(uhq()&&lookahead==Auto)) ||
           aq>15 || (temporal>1&&!(uhq()&&temporal==Auto)) ||
           multipass>2 || badapt>1 || scenecut>1 ||
           (bref!=0&&bref!=2&&!(uhq()&&bref==Auto)) ||
           (bref!=0&&bref!=Auto&&bframes<2) ||
           (split!=0&&split!=2&&split!=3&&split!=4&&split!=15))
            throw std::invalid_argument("Invalid NVENC production configuration");
        if(cq256) {
            if(cq256<256 || cq256>(codec==3?63u:51u)*256 || average || buffer)
                throw std::invalid_argument("CQ uses VBR target quality, zero average/VBV, optional maxrate");
        } else if(!average || maxrate<average || !buffer)
            throw std::invalid_argument("Invalid VBR bitrate / VBV configuration");
    }
    // NV_ENC_RC_PARAMS documents depth 0..31 minus B frames.
    // The driver preset is authoritative when an AV1 UHQ option is omitted.
    ResolvedEncoderConfig resolve(uint32_t presetB,uint32_t presetRef,uint32_t presetLookahead) const {
        const uint32_t b=bframes==Auto?presetB:bframes;
        const uint32_t ref=bref==Auto?presetRef:bref;
        const uint32_t requested=lookahead==Auto?presetLookahead:lookahead;
        if(b>31||ref>2||(ref&&b<2))throw std::runtime_error("Unsupported NVENC preset reorder or B-reference structure");
        const uint32_t la=std::min(requested,31u-b);
        return {std::max(8u,std::max(4u*(b+1u),la+b+6u)),b,ref,la};
    }
};
static_assert(sizeof(EncoderConfig)==17*sizeof(uint32_t),"Unexpected managed/native encoder ABI");
