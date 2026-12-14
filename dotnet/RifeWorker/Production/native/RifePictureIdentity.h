// AVC/HEVC transport: one complete access unit per CUVID parse call.
// Bind the original packet identity to the decoded DPB picture index, not
// the parser's timestamp field (the latter can be synthesized by the driver).
#pragma once
#include <cstdint>
#include <map>
#include <stdexcept>
#include <string>

namespace fgs {
class RifePictureIdentity {
    int64_t active=0;
    bool decoded=false;
    std::map<int,int64_t> pending;
public:
    void begin(int64_t token){
        if(active||token<=0)throw std::runtime_error("NVDEC invalid exact access-unit identity");
        active=token;decoded=false;
    }
    void onDecode(int picture){
        if(!active||decoded||picture<0)
            throw std::runtime_error("NVDEC exact AVC/HEVC access unit does not have exactly one decode callback");
        if(pending.count(picture))
            throw std::runtime_error("NVDEC reused a picture index before exact display: "+std::to_string(picture));
        pending.emplace(picture,active);decoded=true;
    }
    void end(){
        if(!active||!decoded)throw std::runtime_error("NVDEC exact AVC/HEVC access unit had no decode callback");
        active=0;decoded=false;
    }
    int64_t onDisplay(int picture){
        const auto p=pending.find(picture);
        if(p==pending.end())throw std::runtime_error("NVDEC display picture has no exact access-unit identity: "+std::to_string(picture));
        const auto token=p->second;pending.erase(p);return token;
    }
};
}
