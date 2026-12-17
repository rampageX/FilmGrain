// P03 output bridge, no bundled NVIDIA binaries. Calls the installed driver, SDK 13.0 ABI.
#include "nvEncodeAPI.h"
#include "TsWriter.h"
#include "EncoderConfig.h"
#include "IvfWriter.h"
#include <vector>
#include <atomic>
#include <array>
#include <chrono>
#include <condition_variable>
#include <cmath>
#include <deque>
#include <filesystem>
#include <fstream>
#include <memory>
#include <mutex>
#include <set>
#include <string>
#include <thread>
#include <utility>

#ifdef _WIN32
#define FGS_EXPORT extern "C" __declspec(dllexport)
using Library=HMODULE;
using Event=HANDLE;
static Library openDriver() { return LoadLibraryExW(L"nvEncodeAPI64.dll",nullptr,LOAD_LIBRARY_SEARCH_SYSTEM32); }
static void closeDriver(Library l) { if(l) FreeLibrary(l); }
static void* symbol(Library l,const char* n) { return reinterpret_cast<void*>(GetProcAddress(l,n)); }
static Event createEvent() { return CreateEventW(nullptr,FALSE,FALSE,nullptr); }
static void closeEvent(Event e) { if(e) CloseHandle(e); }
static bool waitEvent(Event e,unsigned ms) {
    const auto r=WaitForSingleObject(e,ms);
    if(r==WAIT_OBJECT_0) return true;
    if(r!=WAIT_TIMEOUT) throw std::runtime_error("WaitForSingleObject failed");
    return false;
}
#else
// Build/type-check the same native core with the official SDK header on Linux.
// D3D11/NVENC driver entrypoints are deliberately unavailable here.
#define FGS_EXPORT extern "C"
using Library=void*;
using Event=void*;
static Library openDriver() { return nullptr; }
static void closeDriver(Library) {}
static void* symbol(Library,const char*) { return nullptr; }
static Event createEvent() { return nullptr; }
static void closeEvent(Event) {}
static bool waitEvent(Event,unsigned) { throw std::runtime_error("Windows D3D11 required"); }
#endif

namespace {
using Clock=std::chrono::steady_clock;
constexpr auto Timeout=std::chrono::seconds(60);
thread_local std::string lastError;
struct Slot {
    NV_ENC_REGISTERED_PTR reg=nullptr;
    NV_ENC_INPUT_PTR mapped=nullptr;
    NV_ENC_OUTPUT_PTR bits=nullptr;
    Event event=nullptr;
    bool eventRegistered=false,busy=false;
};
struct Stats {
    uint64_t frames,tsBytes,bitstreamBytes,maxPending;
    // Worker timing overlaps main-thread timings; do not add to wall time.
    double waitMs,writeMs;
};
static double ms(Clock::duration d) {return std::chrono::duration<double,std::milli>(d).count();}
class Encoder {
    Library library=nullptr;
    NV_ENCODE_API_FUNCTION_LIST api{};
    void* session=nullptr;
    bool initialized=false,eosSent=false,finished=false;
    Event eos=nullptr;
    bool eosRegistered=false;
    std::vector<Slot> slots;
    uint32_t reorderDepth=0;
    ResolvedEncoderConfig resolved{};
    uint32_t w,h;
    std::ofstream file;
    std::unique_ptr<TsWriter> ts;
    std::unique_ptr<IvfWriter> ivf;
    NV_ENC_BUFFER_FORMAT inputFormat;
    uint32_t codec;
    SignalConfig signal{};
    MASTERING_DISPLAY_INFO mastering{};
    CONTENT_LIGHT_LEVEL light{};
    std::mutex m;
    std::condition_variable cv;
    std::deque<uint32_t> queued;
    std::thread worker;
    bool stopping=false;
    std::string failure;
    uint64_t submitted=0,completed=0,maxPending=0,streamBytes=0,nextDisplay=0;
    std::set<uint64_t> reordered;
    double waitMs=0,writeMs=0;
    void check(NVENCSTATUS st,const char* operation) {
        // Avoid concurrent nvEncGetLastErrorString (driver-owned shared storage).
        if(st!=NV_ENC_SUCCESS) throw std::runtime_error(std::string(operation)+" NVENC status "+std::to_string(int(st)));
    }
    void checkFailureLocked() {if(!failure.empty()) throw std::runtime_error(failure);}
    void registerEvent(Event& e,bool& registered) {
        e=createEvent();
        if(!e) throw std::runtime_error("CreateEvent failed");
        NV_ENC_EVENT_PARAMS p{};p.version=NV_ENC_EVENT_PARAMS_VER;p.completionEvent=e;
        check(api.nvEncRegisterAsyncEvent(session,&p),"nvEncRegisterAsyncEvent");registered=true;
    }
    void unregisterEvent(Event e,bool registered) noexcept {
        if(registered) {NV_ENC_EVENT_PARAMS p{};p.version=NV_ENC_EVENT_PARAMS_VER;p.completionEvent=e;api.nvEncUnregisterAsyncEvent(session,&p);}
        closeEvent(e);
    }
    void waitCompletion(Event e) {
        auto from=Clock::now();
        while(!waitEvent(e,100)) {
            {std::lock_guard<std::mutex> lock(m);if(stopping)throw std::runtime_error("Encoder aborted");}
            if(Clock::now()-from>Timeout) throw std::runtime_error("NVENC output event timeout");
        }
    }
    void drain(uint32_t index) {
        Slot& s=slots[index];
        auto t=Clock::now();waitCompletion(s.event);waitMs+=ms(Clock::now()-t);
        NV_ENC_LOCK_BITSTREAM b{};b.version=NV_ENC_LOCK_BITSTREAM_VER;b.outputBitstream=s.bits;b.doNotWait=1;
        check(api.nvEncLockBitstream(session,&b),"nvEncLockBitstream");
        try {
            // PTS must be an actual submitted frame. A bounded reorder set
            // catches repeated or missing presentation indices without growing with duration.
            {
                std::lock_guard<std::mutex> lock(m);
                if(b.outputTimeStamp>=submitted||b.outputTimeStamp<nextDisplay||
                   !reordered.insert(b.outputTimeStamp).second||reordered.size()>slots.size()+reorderDepth+2)
                    throw std::runtime_error("Invalid/repeated NVENC presentation index");
                while(reordered.erase(nextDisplay))++nextDisplay;
            }
            t=Clock::now();
            const auto* data=static_cast<const uint8_t*>(b.bitstreamBufferPtr);
            bool key=b.pictureType==NV_ENC_PIC_TYPE_IDR||b.pictureType==NV_ENC_PIC_TYPE_I;
            if(ivf)ivf->write(data,b.bitstreamSizeInBytes,b.outputTimeStamp,key);
            else ts->write(data,b.bitstreamSizeInBytes,b.outputTimeStamp,key);
            streamBytes+=b.bitstreamSizeInBytes;writeMs+=ms(Clock::now()-t);
        } catch(...) {api.nvEncUnlockBitstream(session,s.bits);throw;}
        check(api.nvEncUnlockBitstream(session,s.bits),"nvEncUnlockBitstream");
        check(api.nvEncUnmapInputResource(session,s.mapped),"nvEncUnmapInputResource");
        s.mapped=nullptr;
        {std::lock_guard<std::mutex> lock(m);s.busy=false;++completed;}
        cv.notify_all();
    }
    void run() noexcept {
        try {
            for(;;) {
                uint32_t idx;
                {std::unique_lock<std::mutex> lock(m);
                    cv.wait(lock,[&]{return stopping||!queued.empty()||eosSent;});
                    if(stopping)break;
                    if(queued.empty()&&eosSent)break;
                    idx=queued.front();queued.pop_front();
                }
                drain(idx);
            }
        } catch(const std::exception& e) {
            std::lock_guard<std::mutex> lock(m);failure=e.what();
        }
        cv.notify_all();
    }
    void encode(NV_ENC_PIC_PARAMS& p,bool allowDelay) {
        auto from=Clock::now();
        for(;;) {
            NVENCSTATUS st=api.nvEncEncodePicture(session,&p);
            if(st==NV_ENC_SUCCESS||(allowDelay&&st==NV_ENC_ERR_NEED_MORE_INPUT))return;
            if(st!=NV_ENC_ERR_ENCODER_BUSY)check(st,"nvEncEncodePicture");
            {std::lock_guard<std::mutex> lock(m);checkFailureLocked();}
            if(Clock::now()-from>Timeout)throw std::runtime_error("NVENC encoder busy timeout");
            std::this_thread::sleep_for(std::chrono::milliseconds(1));
        }
    }
    void sendEos() {
        if(eosSent||!initialized)return;
        NV_ENC_PIC_PARAMS p{};p.version=NV_ENC_PIC_PARAMS_VER;p.encodePicFlags=NV_ENC_PIC_FLAG_EOS;p.completionEvent=eos;
        encode(p,false);
        {std::lock_guard<std::mutex> lock(m);eosSent=true;}cv.notify_all();
    }
    void clean() noexcept {
        // On an error, attempt EOS before releasing registered surfaces. Never allow
        // the worker to outlive the session, bitstream buffers or source textures.
        if(initialized&&!eosSent&&eosRegistered) {
            try {sendEos();} catch(...) {}
        }
        {std::lock_guard<std::mutex> lock(m);stopping=true;}cv.notify_all();
        if(worker.joinable())worker.join();
        if(initialized&&!finished&&eosSent) {try{waitEvent(eos,2000);}catch(...){}}
        if(session) {
            for(auto& s:slots) {
                if(s.mapped)api.nvEncUnmapInputResource(session,s.mapped);
                if(s.reg)api.nvEncUnregisterResource(session,s.reg);
                if(s.bits)api.nvEncDestroyBitstreamBuffer(session,s.bits);
                unregisterEvent(s.event,s.eventRegistered);
            }
            unregisterEvent(eos,eosRegistered);
            api.nvEncDestroyEncoder(session);session=nullptr;
        }
        closeDriver(library);library=nullptr;
    }
public:
    Encoder(void* device,uint32_t width,uint32_t height,uint32_t n,uint32_t d,const EncoderConfig& opt,const SignalConfig& sig,const wchar_t* path)
    :w(width),h(height),file(std::filesystem::path(path),std::ios::binary|std::ios::trunc),inputFormat(opt.codec==2?NV_ENC_BUFFER_FORMAT_NV12:NV_ENC_BUFFER_FORMAT_YUV420_10BIT),codec(opt.codec),signal(sig) {
        try {
            if(!device||!file||!w||!h)throw std::runtime_error("Invalid NVENC bridge arguments or output path");
            if(codec==3)ivf=std::make_unique<IvfWriter>(file,w,h,n,d);
            const GUID codecGuid=codec==1?NV_ENC_CODEC_HEVC_GUID:codec==2?NV_ENC_CODEC_H264_GUID:NV_ENC_CODEC_AV1_GUID;
            library=openDriver();if(!library)throw std::runtime_error("Cannot load system nvEncodeAPI64.dll");
            using MaxVersion=NVENCSTATUS(NVENCAPI*)(uint32_t*);
            using CreateInstance=NVENCSTATUS(NVENCAPI*)(NV_ENCODE_API_FUNCTION_LIST*);
            auto mv=reinterpret_cast<MaxVersion>(symbol(library,"NvEncodeAPIGetMaxSupportedVersion"));
            auto ci=reinterpret_cast<CreateInstance>(symbol(library,"NvEncodeAPICreateInstance"));
            if(!mv||!ci)throw std::runtime_error("NVENC API exports missing");
            uint32_t maxVersion=0;check(mv(&maxVersion),"NvEncodeAPIGetMaxSupportedVersion");
            if(maxVersion<((NVENCAPI_MAJOR_VERSION<<4)|NVENCAPI_MINOR_VERSION))throw std::runtime_error("Driver lacks NVENC SDK 13.0 ABI support");
            api.version=NV_ENCODE_API_FUNCTION_LIST_VER;check(ci(&api),"NvEncodeAPICreateInstance");
            NV_ENC_OPEN_ENCODE_SESSION_EX_PARAMS op{};op.version=NV_ENC_OPEN_ENCODE_SESSION_EX_PARAMS_VER;
            op.deviceType=NV_ENC_DEVICE_TYPE_DIRECTX;op.device=device;op.apiVersion=NVENCAPI_VERSION;
            check(api.nvEncOpenEncodeSessionEx(&op,&session),"nvEncOpenEncodeSessionEx (D3D11)");
            auto capability=[&](NV_ENC_CAPS which) {
                NV_ENC_CAPS_PARAM p{};p.version=NV_ENC_CAPS_PARAM_VER;p.capsToQuery=which;
                int value=0;check(api.nvEncGetEncodeCaps(session,codecGuid,&p,&value),"nvEncGetEncodeCaps");
                return value;
            };
            if(w>uint32_t(capability(NV_ENC_CAPS_WIDTH_MAX))||h>uint32_t(capability(NV_ENC_CAPS_HEIGHT_MAX))||
               w<uint32_t(capability(NV_ENC_CAPS_WIDTH_MIN))||h<uint32_t(capability(NV_ENC_CAPS_HEIGHT_MIN)))
                throw std::runtime_error("Requested NVENC resolution unsupported by selected GPU (no fallback)");
            if(codec!=2&&!capability(NV_ENC_CAPS_SUPPORT_10BIT_ENCODE))throw std::runtime_error("Requested 10-bit NVENC codec unsupported by selected GPU");
            if(opt.split>=2&&opt.split<=4&&capability(NV_ENC_CAPS_NUM_ENCODER_ENGINES)<int(opt.split))throw std::runtime_error("Requested split encoding engines unavailable");
            const GUID presetGuid=opt.preset==7?NV_ENC_PRESET_P7_GUID:opt.preset==4?NV_ENC_PRESET_P4_GUID:NV_ENC_PRESET_P5_GUID;
            const auto tune=static_cast<NV_ENC_TUNING_INFO>(opt.tune);
            NV_ENC_PRESET_CONFIG preset{};preset.version=NV_ENC_PRESET_CONFIG_VER;preset.presetCfg.version=NV_ENC_CONFIG_VER;
            check(api.nvEncGetEncodePresetConfigEx(session,codecGuid,presetGuid,tune,&preset),"nvEncGetEncodePresetConfigEx");
            auto& c=preset.presetCfg;
            c.profileGUID=codec==1?NV_ENC_HEVC_PROFILE_MAIN10_GUID:codec==2?NV_ENC_H264_PROFILE_HIGH_GUID:NV_ENC_AV1_PROFILE_MAIN_GUID;
            c.frameFieldMode=NV_ENC_PARAMS_FRAME_FIELD_MODE_FRAME;
            auto& rc=c.rcParams;
            const uint32_t presetB=c.frameIntervalP>0?uint32_t(c.frameIntervalP-1):0u;
            const uint32_t presetRef=codec==3?uint32_t(c.encodeCodecConfig.av1Config.useBFramesAsRef):0u;
            resolved=opt.resolve(presetB,presetRef,rc.enableLookahead?rc.lookaheadDepth:0u);
            if(resolved.bframes>0&&capability(NV_ENC_CAPS_NUM_MAX_BFRAMES)<int(resolved.bframes))throw std::runtime_error("Requested NVENC B-frame count unsupported");
            if(resolved.bref&&!(capability(NV_ENC_CAPS_SUPPORT_BFRAME_REF_MODE)&int(resolved.bref)))throw std::runtime_error("NVENC B-reference mode unsupported");
            if(resolved.lookahead&&!capability(NV_ENC_CAPS_SUPPORT_LOOKAHEAD))throw std::runtime_error("NVENC lookahead unsupported");
            if((opt.temporal==EncoderConfig::Auto?rc.enableTemporalAQ:opt.temporal)&&!capability(NV_ENC_CAPS_SUPPORT_TEMPORAL_AQ))throw std::runtime_error("NVENC temporal AQ unsupported");
            if(opt.bframes!=EncoderConfig::Auto)c.frameIntervalP=int(resolved.bframes+1);
            reorderDepth=resolved.bframes;
            slots.resize(resolved.slots);
            if(codec!=3)ts=std::make_unique<TsWriter>(file,n,d,reorderDepth,codec==2);
            rc.rateControlMode=NV_ENC_PARAMS_RC_VBR;
            rc.averageBitRate=opt.average;rc.maxBitRate=opt.maxrate;rc.vbvBufferSize=opt.buffer;
            rc.vbvInitialDelay=0;
            rc.targetQuality=uint8_t(opt.cq256>>8);rc.targetQualityLSB=uint8_t(opt.cq256&255);
            rc.enableInitialRCQP=1;rc.initialRCQP.qpInterP=26;
            rc.initialRCQP.qpIntra=21;rc.initialRCQP.qpInterB=34;
            rc.multiPass=static_cast<NV_ENC_MULTI_PASS>(opt.multipass);
            rc.enableLookahead=resolved.lookahead!=0;rc.lookaheadDepth=uint16_t(resolved.lookahead);
            rc.disableBadapt=!opt.badapt;rc.disableIadapt=!opt.scenecut;
            rc.enableAQ=opt.aq!=0;rc.aqStrength=opt.aq;if(opt.temporal!=EncoderConfig::Auto)rc.enableTemporalAQ=opt.temporal;
            mastering.g={uint16_t(signal.gx),uint16_t(signal.gy)};
            mastering.b={uint16_t(signal.bx),uint16_t(signal.by)};
            mastering.r={uint16_t(signal.rx),uint16_t(signal.ry)};
            mastering.whitePoint={uint16_t(signal.wx),uint16_t(signal.wy)};
            mastering.maxLuma=signal.maxLuma;mastering.minLuma=signal.minLuma;
            light={uint16_t(signal.maxCll),uint16_t(signal.maxFall)};
            auto setVui=[&](NV_ENC_CONFIG_H264_VUI_PARAMETERS& vui) {
                vui.videoSignalTypePresentFlag=1;vui.videoFullRangeFlag=signal.full;vui.colourDescriptionPresentFlag=1;
                vui.colourPrimaries=static_cast<NV_ENC_VUI_COLOR_PRIMARIES>(signal.primaries);
                vui.transferCharacteristics=static_cast<NV_ENC_VUI_TRANSFER_CHARACTERISTIC>(signal.transfer);
                vui.colourMatrix=static_cast<NV_ENC_VUI_MATRIX_COEFFS>(signal.matrix);
                vui.chromaSampleLocationFlag=1;vui.chromaSampleLocationTop=1;vui.chromaSampleLocationBot=1;
            };
            if(codec==1) {
                auto& hevc=c.encodeCodecConfig.hevcConfig;
                hevc.chromaFormatIDC=1;hevc.idrPeriod=c.gopLength;
                hevc.inputBitDepth=NV_ENC_BIT_DEPTH_10;hevc.outputBitDepth=NV_ENC_BIT_DEPTH_10;
                hevc.useBFramesAsRef=static_cast<NV_ENC_BFRAME_REF_MODE>(resolved.bref);
                hevc.disableSPSPPS=0;hevc.repeatSPSPPS=1;hevc.outputAUD=1;hevc.outputPictureTimingSEI=1;
                hevc.outputMasteringDisplay=signal.mastering;hevc.outputMaxCll=signal.light;
                setVui(hevc.hevcVUIParameters);
            } else if(codec==2) {
                auto& h264=c.encodeCodecConfig.h264Config;
                h264.chromaFormatIDC=1;h264.idrPeriod=c.gopLength;
                h264.inputBitDepth=NV_ENC_BIT_DEPTH_8;h264.outputBitDepth=NV_ENC_BIT_DEPTH_8;
                h264.useBFramesAsRef=static_cast<NV_ENC_BFRAME_REF_MODE>(resolved.bref);
                h264.disableSPSPPS=0;h264.repeatSPSPPS=1;h264.outputAUD=1;h264.outputPictureTimingSEI=1;
                h264.entropyCodingMode=NV_ENC_H264_ENTROPY_CODING_MODE_CABAC;
                setVui(h264.h264VUIParameters);
            } else {
                auto& av1=c.encodeCodecConfig.av1Config;
                av1.chromaFormatIDC=1;av1.idrPeriod=c.gopLength;
                av1.inputBitDepth=NV_ENC_BIT_DEPTH_10;av1.outputBitDepth=NV_ENC_BIT_DEPTH_10;
                av1.useBFramesAsRef=static_cast<NV_ENC_BFRAME_REF_MODE>(resolved.bref);
                av1.outputAnnexBFormat=0;av1.disableSeqHdr=0;av1.repeatSeqHdr=1;
                av1.enableFilmGrainParams=0;av1.filmGrainParams=nullptr;
                av1.outputMaxCll=0;av1.outputMasteringDisplay=0;
                av1.colorPrimaries=static_cast<NV_ENC_VUI_COLOR_PRIMARIES>(signal.primaries);
                av1.transferCharacteristics=static_cast<NV_ENC_VUI_TRANSFER_CHARACTERISTIC>(signal.transfer);
                av1.matrixCoefficients=static_cast<NV_ENC_VUI_MATRIX_COEFFS>(signal.matrix);
                av1.colorRange=signal.full;av1.chromaSamplePosition=0; // AV1 cannot signal centered chroma explicitly.
            }
            NV_ENC_INITIALIZE_PARAMS init{};init.version=NV_ENC_INITIALIZE_PARAMS_VER;
            init.encodeGUID=codecGuid;init.presetGUID=presetGuid;if(codec!=2)init.splitEncodeMode=opt.split;
            init.encodeWidth=init.darWidth=w;init.encodeHeight=init.darHeight=h;
            init.frameRateNum=n;init.frameRateDen=d;init.enableEncodeAsync=1;init.enablePTD=1;
            init.tuningInfo=tune;init.encodeConfig=&c;
            check(api.nvEncInitializeEncoder(session,&init),"nvEncInitializeEncoder (selected codec VBR/CQ)");
            initialized=true;
            registerEvent(eos,eosRegistered);
            worker=std::thread([this]{run();});
        } catch(...) {clean();throw;}
    }
    ~Encoder() {clean();}
    ResolvedEncoderConfig configuration() const {return resolved;}
    void registerTexture(uint32_t i,void* texture) {
        if(i>=slots.size()||!texture||slots[i].reg)throw std::runtime_error("Invalid NVENC slot registration");
        auto& s=slots[i];
        NV_ENC_REGISTER_RESOURCE r{};r.version=NV_ENC_REGISTER_RESOURCE_VER;
        r.resourceType=NV_ENC_INPUT_RESOURCE_TYPE_DIRECTX;r.width=w;r.height=h;
        r.resourceToRegister=texture;r.bufferFormat=inputFormat;r.bufferUsage=NV_ENC_INPUT_IMAGE;
        check(api.nvEncRegisterResource(session,&r),"nvEncRegisterResource (D3D11 NV12/P010)");s.reg=r.registeredResource;
        NV_ENC_CREATE_BITSTREAM_BUFFER b{};b.version=NV_ENC_CREATE_BITSTREAM_BUFFER_VER;
        check(api.nvEncCreateBitstreamBuffer(session,&b),"nvEncCreateBitstreamBuffer");s.bits=b.bitstreamBuffer;
        registerEvent(s.event,s.eventRegistered);
    }
    uint32_t acquire() {
        std::unique_lock<std::mutex> lock(m);
        const auto until=Clock::now()+Timeout;
        for(;;) {
            checkFailureLocked();
            if(eosSent)throw std::runtime_error("Acquire after EOS");
            for(uint32_t i=0;i<slots.size();i++)if(slots[i].reg&&!slots[i].busy) {slots[i].busy=true;return i;}
            if(cv.wait_until(lock,until)==std::cv_status::timeout)throw std::runtime_error("NVENC ring full timeout");
        }
    }
    void submit(uint32_t i,uint64_t pts) {
        {
            std::lock_guard<std::mutex> lock(m);checkFailureLocked();
            if(i>=slots.size()||!slots[i].busy||slots[i].mapped||pts!=submitted||eosSent)throw std::runtime_error("Invalid encode submission");
        }
        auto& s=slots[i];
        NV_ENC_MAP_INPUT_RESOURCE map{};map.version=NV_ENC_MAP_INPUT_RESOURCE_VER;map.registeredResource=s.reg;
        check(api.nvEncMapInputResource(session,&map),"nvEncMapInputResource");s.mapped=map.mappedResource;
        NV_ENC_PIC_PARAMS p{};p.version=NV_ENC_PIC_PARAMS_VER;p.inputWidth=w;p.inputHeight=h;p.inputPitch=codec==2?w:w*2;
        p.inputTimeStamp=pts;p.inputDuration=1;p.frameIdx=uint32_t(pts);p.inputBuffer=s.mapped;p.outputBitstream=s.bits;
        if(codec==1) {
            p.codecPicParams.hevcPicParams.pMasteringDisplay=signal.mastering?&mastering:nullptr;
            p.codecPicParams.hevcPicParams.pMaxCll=signal.light?&light:nullptr;
        }
        p.bufferFmt=map.mappedBufferFmt;p.pictureStruct=NV_ENC_PIC_STRUCT_FRAME;p.completionEvent=s.event;
        // A previous slot's output may carry this frame's PTS as soon as the
        // call enters the driver. Publish the timestamp range before submitting.
        {std::lock_guard<std::mutex> lock(m);++submitted;}
        encode(p,true);
        {
            std::lock_guard<std::mutex> lock(m);queued.push_back(i);
            maxPending=std::max(maxPending,submitted-completed);
        }
        cv.notify_all();
    }
    Stats finish() {
        sendEos();
        if(worker.joinable())worker.join();
        {std::lock_guard<std::mutex> lock(m);checkFailureLocked();}
        waitCompletion(eos);
        if(completed!=submitted||(ivf?ivf->count():ts->count())!=submitted||nextDisplay!=submitted||!reordered.empty())
            throw std::runtime_error("NVENC output frame/PTS count mismatch");
        if(ivf)ivf->finish();
        file.flush();if(!file)throw std::runtime_error("Final TS flush failed");
        file.close();if(!file)throw std::runtime_error("Final TS close failed");
        finished=true;
        return {completed,(ivf?ivf->size():ts->size()),streamBytes,maxPending,waitMs,writeMs};
    }
};
template<typename F> int guard(F&& f) noexcept {
    try{lastError.clear();f();return 0;}catch(const std::exception& e){lastError=e.what();return 1;}catch(...){lastError="Unknown native error";return 1;}
}
}
FGS_EXPORT const char* fgs_error() {return lastError.c_str();}
FGS_EXPORT int fgs_create_v4(void* device,uint32_t w,uint32_t h,uint32_t n,uint32_t d,const EncoderConfig* config,const SignalConfig* signal,const wchar_t* path,void** result,ResolvedEncoderConfig* effective) {
    return guard([&]{
        if(!result||!effective||!config||!signal)throw std::invalid_argument("Null NVENC production configuration");
        *result=nullptr;*effective={};config->validate();signal->validate(config->codec);
        auto instance=std::make_unique<Encoder>(device,w,h,n,d,*config,*signal,path);
        *effective=instance->configuration();*result=instance.release();
    });
}
FGS_EXPORT int fgs_register(void* p,uint32_t i,void* texture) {return guard([&]{static_cast<Encoder*>(p)->registerTexture(i,texture);});}
FGS_EXPORT int fgs_acquire(void* p,uint32_t* i) {return guard([&]{*i=static_cast<Encoder*>(p)->acquire();});}
FGS_EXPORT int fgs_submit(void* p,uint32_t i,uint64_t pts) {return guard([&]{static_cast<Encoder*>(p)->submit(i,pts);});}
FGS_EXPORT int fgs_finish(void* p,Stats* stats) {return guard([&]{*stats=static_cast<Encoder*>(p)->finish();});}
FGS_EXPORT void fgs_destroy(void* p) {delete static_cast<Encoder*>(p);}
