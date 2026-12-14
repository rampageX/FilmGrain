// P03-B1: hardware decoding on the same D3D11 adapter as RIFE/NVENC.
// Driver libraries are loaded from Windows System32; only compressed bytes cross CPU.
// Official MIT nv-codec-headers ABI; no CUDA Toolkit or FFmpeg SDK required.
#include "nvdec/dynlink_cuda.h"
#include "nvdec/dynlink_cuviddec.h"
#include "nvdec/dynlink_nvcuvid.h"
#include "MkvVideoPackets.h"
#include "RifePictureIdentity.h"
#include <array>
#include <chrono>
#include <condition_variable>
#include <cstdint>
#include <cstring>
#include <deque>
#include <mutex>
#include <stdexcept>
#include <string>
#include <algorithm>
#include <cstdio>
#ifdef _WIN32
#include <windows.h>
#define FGS_EXPORT extern "C" __declspec(dllexport)
using Lib=HMODULE;
static Lib openLib(const wchar_t* path){return LoadLibraryExW(path,nullptr,LOAD_LIBRARY_SEARCH_SYSTEM32);}
static void closeLib(Lib l){if(l)FreeLibrary(l);}
static void* sym(Lib l,const char* n){return reinterpret_cast<void*>(GetProcAddress(l,n));}
#else
#define FGS_EXPORT extern "C"
using Lib=void*;
static Lib openLib(const wchar_t*){return nullptr;}
static void closeLib(Lib){}
static void* sym(Lib,const char*){return nullptr;}
#endif

namespace {
using ClockPacketFn=int(*)(void*,int64_t,int64_t*);
constexpr uint32_t MaxSlots=6;
constexpr auto Timeout=std::chrono::seconds(60);
using Clock=std::chrono::steady_clock;
double ms(Clock::duration d){return std::chrono::duration<double,std::milli>(d).count();}
thread_local std::string lastError;
struct DecodeStats {
    uint64_t packets,compressedBytes,decodedPictures,displayedFrames,planeCopyBytes,peakReady;
    double pushMs,mapMs,copyMs,producerWaitMs;
};
struct Slot {
    CUgraphicsResource planes[2]{};
    bool busy=false;
    int64_t pts=0;
};
template<class T> T* load(Lib l,const char* name) {
    auto f=reinterpret_cast<T*>(sym(l,name));
    if(!f)throw std::runtime_error(std::string("Driver export missing: ")+name);
    return f;
}
struct Api {
    tcuInit* init=nullptr;
    tcuD3D11GetDevices* d3dDevices=nullptr;
    tcuDevicePrimaryCtxRetain* retain=nullptr;
    tcuDevicePrimaryCtxRelease* release=nullptr;
    tcuCtxPushCurrent_v2* push=nullptr;
    tcuCtxPopCurrent_v2* pop=nullptr;
    tcuGetErrorName* errorName=nullptr;
    tcuGraphicsD3D11RegisterResource* reg=nullptr;
    tcuGraphicsUnregisterResource* unreg=nullptr;
    tcuGraphicsMapResources* map=nullptr;
    tcuGraphicsUnmapResources* unmap=nullptr;
    tcuGraphicsSubResourceGetMappedArray* array=nullptr;
    tcuMemcpy2D_v2* copy=nullptr;
    tcuvidCtxLockCreate* lockCreate=nullptr;
    tcuvidCtxLockDestroy* lockDestroy=nullptr;
    tcuvidGetDecoderCaps* caps=nullptr;
    tcuvidCreateDecoder* create=nullptr;
    tcuvidDestroyDecoder* destroy=nullptr;
    tcuvidDecodePicture* decode=nullptr;
    tcuvidGetDecodeStatus* status=nullptr;
    tcuvidMapVideoFrame64* mapFrame=nullptr;
    tcuvidUnmapVideoFrame64* unmapFrame=nullptr;
    tcuvidCreateVideoParser* createParser=nullptr;
    tcuvidDestroyVideoParser* destroyParser=nullptr;
    tcuvidParseVideoData* parse=nullptr;
    void bind(Lib cuda,Lib vid){
#define LOAD(field,type,lib,name) field=load<type>(lib,name)
        LOAD(init,tcuInit,cuda,"cuInit");
        LOAD(d3dDevices,tcuD3D11GetDevices,cuda,"cuD3D11GetDevices");
        LOAD(retain,tcuDevicePrimaryCtxRetain,cuda,"cuDevicePrimaryCtxRetain");
        // Current CUDA drivers export the v2 spelling. The ABI is unchanged.
        release=reinterpret_cast<tcuDevicePrimaryCtxRelease*>(sym(cuda,"cuDevicePrimaryCtxRelease_v2"));
        if(!release)release=load<tcuDevicePrimaryCtxRelease>(cuda,"cuDevicePrimaryCtxRelease");
        LOAD(push,tcuCtxPushCurrent_v2,cuda,"cuCtxPushCurrent_v2");
        LOAD(pop,tcuCtxPopCurrent_v2,cuda,"cuCtxPopCurrent_v2");
        LOAD(errorName,tcuGetErrorName,cuda,"cuGetErrorName");
        LOAD(reg,tcuGraphicsD3D11RegisterResource,cuda,"cuGraphicsD3D11RegisterResource");
        LOAD(unreg,tcuGraphicsUnregisterResource,cuda,"cuGraphicsUnregisterResource");
        LOAD(map,tcuGraphicsMapResources,cuda,"cuGraphicsMapResources");
        LOAD(unmap,tcuGraphicsUnmapResources,cuda,"cuGraphicsUnmapResources");
        LOAD(array,tcuGraphicsSubResourceGetMappedArray,cuda,"cuGraphicsSubResourceGetMappedArray");
        LOAD(copy,tcuMemcpy2D_v2,cuda,"cuMemcpy2D_v2");
        LOAD(lockCreate,tcuvidCtxLockCreate,vid,"cuvidCtxLockCreate");
        LOAD(lockDestroy,tcuvidCtxLockDestroy,vid,"cuvidCtxLockDestroy");
        LOAD(caps,tcuvidGetDecoderCaps,vid,"cuvidGetDecoderCaps");
        LOAD(create,tcuvidCreateDecoder,vid,"cuvidCreateDecoder");
        LOAD(destroy,tcuvidDestroyDecoder,vid,"cuvidDestroyDecoder");
        LOAD(decode,tcuvidDecodePicture,vid,"cuvidDecodePicture");
        LOAD(status,tcuvidGetDecodeStatus,vid,"cuvidGetDecodeStatus");
        LOAD(mapFrame,tcuvidMapVideoFrame64,vid,"cuvidMapVideoFrame64");
        LOAD(unmapFrame,tcuvidUnmapVideoFrame64,vid,"cuvidUnmapVideoFrame64");
        LOAD(createParser,tcuvidCreateVideoParser,vid,"cuvidCreateVideoParser");
        LOAD(destroyParser,tcuvidDestroyVideoParser,vid,"cuvidDestroyVideoParser");
        LOAD(parse,tcuvidParseVideoData,vid,"cuvidParseVideoData");
#undef LOAD
    }
    void check(CUresult r,const char* f){
        if(r==CUDA_SUCCESS)return;
        const char* name=nullptr;if(errorName)errorName(r,&name);
        throw std::runtime_error(std::string(f)+": "+(name?name:std::to_string(int(r))));
    }
};
struct ContextGuard {
    Api& a;bool current=false;
    ContextGuard(Api& api,CUcontext ctx):a(api){a.check(a.push(ctx),"cuCtxPushCurrent_v2");current=true;}
    ~ContextGuard(){if(current){CUcontext old=nullptr;a.pop(&old);}}
};

class Decoder {
    Lib cuda=nullptr,vid=nullptr;
    Api api;
    CUdevice device=0;
    CUcontext context=nullptr;
    CUvideoctxlock videoLock=nullptr;
    CUvideoparser parser=nullptr;
    CUvideodecoder decoder=nullptr;
    uint32_t w,h,depth;
    cudaVideoCodec codec;
    unsigned decodeSurfaces=0,codedW=0,codedH=0;
    std::array<Slot,MaxSlots> slots{};
    std::mutex m;
    std::condition_variable cv;
    std::deque<uint32_t> ready;
    bool cancelled=false,done=false;
    std::string failure,callbackError;
    DecodeStats stat{};
    bool exactPictureIdentity=false;
    fgs::RifePictureIdentity identities;
    static int CUDAAPI onSeq(void* p,CUVIDEOFORMAT* f) noexcept {return static_cast<Decoder*>(p)->callback([&]{return static_cast<Decoder*>(p)->sequence(*f);});}
    static int CUDAAPI onDecode(void* p,CUVIDPICPARAMS* f) noexcept {return static_cast<Decoder*>(p)->callback([&]{return static_cast<Decoder*>(p)->decode(*f);});}
    static int CUDAAPI onDisplay(void* p,CUVIDPARSERDISPINFO* f) noexcept {return static_cast<Decoder*>(p)->callback([&]{return f?static_cast<Decoder*>(p)->display(*f):1;});}
    template<class F>int callback(F&& f)noexcept {
        try{return f();}catch(const std::exception& e){callbackError=e.what();return 0;}catch(...){callbackError="Unknown NVDEC callback failure";return 0;}
    }
    void checkCancel(){
        std::lock_guard<std::mutex> lock(m);
        if(cancelled)throw std::runtime_error("GPU decoder stopped");
    }
    int sequence(const CUVIDEOFORMAT& f){
        checkCancel();
        if(f.codec!=codec||!f.progressive_sequence||f.chroma_format!=cudaVideoChromaFormat_420||
           f.bit_depth_luma_minus8!=depth-8||f.bit_depth_chroma_minus8!=depth-8||
           f.display_area.right-f.display_area.left!=int(w)||f.display_area.bottom-f.display_area.top!=int(h))
            throw std::runtime_error("NVDEC sequence differs from fixed progressive 4:2:0 input dimensions/bit depth");
        if(decoder){
            if(codedW!=f.coded_width||codedH!=f.coded_height||f.min_num_decode_surfaces>decodeSurfaces)
                throw std::runtime_error("Changing coded dimensions/DPB depth is unsupported");
            return int(decodeSurfaces);
        }
        CUVIDDECODECAPS caps{};
        caps.eCodecType=codec;caps.eChromaFormat=cudaVideoChromaFormat_420;caps.nBitDepthMinus8=depth-8;
        api.check(api.caps(&caps),"cuvidGetDecoderCaps");
        auto fmt=depth==8?cudaVideoSurfaceFormat_NV12:cudaVideoSurfaceFormat_P016;
        if(!caps.bIsSupported||!(caps.nOutputFormatMask&(1u<<fmt))||
           f.coded_width>caps.nMaxWidth||f.coded_height>caps.nMaxHeight)
            throw std::runtime_error("GPU does not support requested codec/bit depth/resolution (no fallback)");
        CUVIDDECODECREATEINFO c{};
        c.ulWidth=f.coded_width;c.ulHeight=f.coded_height;
        // Parser requires at least the reported minimum DPB. One extra surface
        // permits overlap without reserving an unbounded queue.
        decodeSurfaces=std::max(2u,unsigned(f.min_num_decode_surfaces))+1;
        c.ulNumDecodeSurfaces=decodeSurfaces;c.CodecType=codec;c.ChromaFormat=f.chroma_format;
        c.ulCreationFlags=cudaVideoCreate_PreferCUVID;c.bitDepthMinus8=depth-8;
        c.ulMaxWidth=f.coded_width;c.ulMaxHeight=f.coded_height;
        c.display_area.left=short(f.display_area.left);c.display_area.top=short(f.display_area.top);
        c.display_area.right=short(f.display_area.right);c.display_area.bottom=short(f.display_area.bottom);
        c.OutputFormat=fmt;c.DeinterlaceMode=cudaVideoDeinterlaceMode_Weave;
        c.ulTargetWidth=w;c.ulTargetHeight=h;c.ulNumOutputSurfaces=2;c.vidLock=videoLock;
        c.target_rect.right=short(w);c.target_rect.bottom=short(h);
        // Only the packet worker calls decode/map; CUDA context is current on that thread.
        api.check(api.create(&decoder,&c),"cuvidCreateDecoder");
        codedW=f.coded_width;codedH=f.coded_height;
        std::printf("NVDEC: codec=%d %ux%u coded=%ux%u depth=%u DPB=%u surface=%s range_flag=%u\n",
             int(codec),w,h,codedW,codedH,depth,decodeSurfaces,depth==8?"NV12":"P016",unsigned(f.video_signal_description.video_full_range_flag));std::fflush(stdout);
        return int(decodeSurfaces);
    }
    int decode(CUVIDPICPARAMS& f){
        checkCancel();
        if(!decoder)throw std::runtime_error("Decode before sequence");
        if(exactPictureIdentity)identities.onDecode(f.CurrPicIdx);
        api.check(api.decode(decoder,&f),"cuvidDecodePicture");++stat.decodedPictures;return 1;
    }
    uint32_t acquireFree(){
        auto a=Clock::now();std::unique_lock<std::mutex> lock(m);
        const auto until=a+Timeout;
        for(;;){
            if(cancelled)throw std::runtime_error("GPU decoder stopped");
            for(uint32_t i=0;i<MaxSlots;i++)if(slots[i].planes[0]&&!slots[i].busy){
                slots[i].busy=true;stat.producerWaitMs+=ms(Clock::now()-a);return i;
            }
            if(cv.wait_until(lock,until)==std::cv_status::timeout)throw std::runtime_error("NVDEC input texture pool timeout");
        }
    }
    void freeSlot(uint32_t i){
        {std::lock_guard<std::mutex> lock(m);slots[i].busy=false;}cv.notify_all();
    }
    int display(const CUVIDPARSERDISPINFO& f){
        checkCancel();
        if(!f.progressive_frame||f.repeat_first_field!=0)
            throw std::runtime_error("Interlaced/repeated field display not supported by CFR prototype");
        const int64_t identity=exactPictureIdentity?identities.onDisplay(f.picture_index):f.timestamp;
        if(exactPictureIdentity&&stat.displayedFrames<8){
            std::printf("NVDEC exact display: picture=%d token=%lld parser_timestamp=%lld\n",f.picture_index,(long long)identity,(long long)f.timestamp);std::fflush(stdout);
        }
        uint32_t i=acquireFree();auto& slot=slots[i];
        unsigned long long ptr=0;unsigned pitch=0;
        bool surfaceMapped=false,graphicsMapped=false;
        try{
            CUVIDPROCPARAMS p{};p.progressive_frame=1;p.top_field_first=f.top_field_first;
            auto t=Clock::now();
            api.check(api.mapFrame(decoder,f.picture_index,&ptr,&pitch,&p),"cuvidMapVideoFrame64");
            surfaceMapped=true;stat.mapMs+=ms(Clock::now()-t);
            CUVIDGETDECODESTATUS st{};
            if(api.status(decoder,f.picture_index,&st)==CUDA_SUCCESS&&
               (st.decodeStatus==cuvidDecodeStatus_Error||st.decodeStatus==cuvidDecodeStatus_Error_Concealed))
                throw std::runtime_error("NVDEC reports damaged decoded picture");
            const size_t widthBytes=size_t(w)*(depth>8?2:1);
            if(!ptr||pitch<widthBytes)throw std::runtime_error("Invalid NVDEC packed surface pitch");
            t=Clock::now();
            api.check(api.map(2,slot.planes,nullptr),"cuGraphicsMapResources");
            graphicsMapped=true;
            for(unsigned plane=0;plane<2;plane++){
                CUarray a=nullptr;api.check(api.array(&a,slot.planes[plane],0,0),"cuGraphicsSubResourceGetMappedArray");
                CUDA_MEMCPY2D c{};c.srcMemoryType=CU_MEMORYTYPE_DEVICE;
                c.srcDevice=ptr+(plane?uint64_t(pitch)*h:0);c.srcPitch=pitch;
                c.dstMemoryType=CU_MEMORYTYPE_ARRAY;c.dstArray=a;
                c.WidthInBytes=widthBytes;c.Height=plane?h/2:h;
                api.check(api.copy(&c),"cuMemcpy2D_v2 (GPU device to D3D11 CUDA array)");
            }
            api.check(api.unmap(2,slot.planes,nullptr),"cuGraphicsUnmapResources");graphicsMapped=false;
            api.check(api.unmapFrame(decoder,ptr),"cuvidUnmapVideoFrame64");surfaceMapped=false;
            stat.copyMs+=ms(Clock::now()-t);stat.planeCopyBytes+=widthBytes*h*3/2;
            {std::lock_guard<std::mutex> lock(m);
                if(cancelled)throw std::runtime_error("GPU decoder stopped");
                slot.pts=identity;ready.push_back(i);++stat.displayedFrames;
                stat.peakReady=std::max(stat.peakReady,uint64_t(ready.size()));
            }cv.notify_all();return 1;
        }catch(...){
            if(graphicsMapped)api.unmap(2,slot.planes,nullptr);
            if(surfaceMapped)api.unmapFrame(decoder,ptr);
            freeSlot(i);throw;
        }
    }
    void finishFailure(const std::string& reason){
        {std::lock_guard<std::mutex> lock(m);if(!cancelled&&failure.empty())failure=reason;done=true;}cv.notify_all();
    }
    void cleanup()noexcept{
        if(context){
            try{
                ContextGuard ctx(api,context);
                if(parser)api.destroyParser(parser);
                if(decoder)api.destroy(decoder);
                if(videoLock)api.lockDestroy(videoLock);
                for(auto& s:slots)for(auto r:s.planes)if(r)api.unreg(r);
            }catch(...){}
            api.release(device);context=nullptr;
        }
        closeLib(vid);closeLib(cuda);vid=cuda=nullptr;
    }
public:
    Decoder(void* d3d,uint32_t width,uint32_t height,uint32_t bitDepth,uint32_t c)
     :w(width),h(height),depth(bitDepth),codec(static_cast<cudaVideoCodec>(c)){
        try{
            if(!d3d||w<2||h<2||(w&1)||(h&1)||(depth!=8&&depth!=10)||
               (codec!=cudaVideoCodec_H264&&codec!=cudaVideoCodec_HEVC&&codec!=cudaVideoCodec_AV1))
                throw std::runtime_error("Invalid GPU input arguments");
            cuda=openLib(L"nvcuda.dll");vid=openLib(L"nvcuvid.dll");
            if(!cuda||!vid)throw std::runtime_error("NVIDIA CUDA/NVDEC driver libraries not found");
            api.bind(cuda,vid);api.check(api.init(0),"cuInit");
            unsigned n=0;CUdevice devices[8]{};
            api.check(api.d3dDevices(&n,devices,8,d3d,CU_D3D11_DEVICE_LIST_ALL),"cuD3D11GetDevices");
            if(n!=1)throw std::runtime_error("Expected exactly one CUDA device matching the D3D11 device");
            device=devices[0];
            api.check(api.retain(&context,device),"cuDevicePrimaryCtxRetain");
            ContextGuard ctx(api,context);
            // Preflight before starting packet processing.
            CUVIDDECODECAPS caps{};caps.eCodecType=codec;caps.eChromaFormat=cudaVideoChromaFormat_420;caps.nBitDepthMinus8=depth-8;
            api.check(api.caps(&caps),"cuvidGetDecoderCaps preflight");
            const unsigned fmt=depth==8?cudaVideoSurfaceFormat_NV12:cudaVideoSurfaceFormat_P016;
            if(!caps.bIsSupported||!(caps.nOutputFormatMask&(1u<<fmt))||w>caps.nMaxWidth||h>caps.nMaxHeight)
                throw std::runtime_error("Requested NVDEC codec/bit depth/resolution unsupported (no fallback)");
            api.check(api.lockCreate(&videoLock,context),"cuvidCtxLockCreate");
            CUVIDPARSERPARAMS p{};p.CodecType=codec;p.ulMaxNumDecodeSurfaces=1;
            p.ulClockRate=10000000;p.ulErrorThreshold=0;p.ulMaxDisplayDelay=2;
            p.pUserData=this;p.pfnSequenceCallback=onSeq;p.pfnDecodePicture=onDecode;p.pfnDisplayPicture=onDisplay;
            api.check(api.createParser(&parser,&p),"cuvidCreateVideoParser");
        }catch(...){cleanup();throw;}
    }
    ~Decoder(){cleanup();}
    void registerSlot(uint32_t i,void* y,void* uv){
        if(i>=MaxSlots||!y||!uv||slots[i].planes[0])throw std::runtime_error("Invalid NVDEC plane registration");
        ContextGuard ctx(api,context);
        api.check(api.reg(&slots[i].planes[0],y,0),"cuGraphicsD3D11RegisterResource Y");
        api.check(api.reg(&slots[i].planes[1],uv,0),"cuGraphicsD3D11RegisterResource UV");
    }
    void push(const uint8_t* data,uint32_t len,int64_t pts,bool eof,int64_t identity=0){
        try{
            checkCancel();ContextGuard ctx(api,context);
            callbackError.clear();CUVIDSOURCEDATAPACKET p{};
            if(eof)p.flags=CUVID_PKT_ENDOFSTREAM;
            else{
                if(!data||!len)throw std::runtime_error("Empty compressed packet");
                p.flags=CUVID_PKT_TIMESTAMP;
                // One AVC/HEVC Matroska video block is an access unit. AV1 may
                // contain invisible frames, so do not force END_OF_PICTURE there.
                if(codec!=cudaVideoCodec_AV1)p.flags|=CUVID_PKT_ENDOFPICTURE;
                p.payload_size=len;p.payload=data;p.timestamp=pts;
                ++stat.packets;stat.compressedBytes+=len;
            }
            if(exactPictureIdentity&&!eof)identities.begin(identity);
            auto t=Clock::now();CUresult r=api.parse(parser,&p);stat.pushMs+=ms(Clock::now()-t);
            if(!callbackError.empty())throw std::runtime_error(callbackError);
            api.check(r,"cuvidParseVideoData");
            if(exactPictureIdentity&&!eof)identities.end();
            if(eof){{std::lock_guard<std::mutex> lock(m);done=true;}cv.notify_all();}
        }catch(const std::exception& e){finishFailure(e.what());throw;}
    }
    // 0=picture, 1=EOF. Other errors are conveyed through the exported guard.
    bool pop(uint32_t& index,int64_t& pts){
        std::unique_lock<std::mutex> lock(m);
        if(!cv.wait_for(lock,Timeout,[&]{return cancelled||done||!ready.empty()||!failure.empty();}))
            throw std::runtime_error("NVDEC display queue timeout");
        if(!failure.empty())throw std::runtime_error(failure);
        if(cancelled)throw std::runtime_error("GPU decoder stopped");
        if(ready.empty())return false;
        index=ready.front();ready.pop_front();pts=slots[index].pts;return true;
    }
    void releaseSlot(uint32_t i){
        if(i>=MaxSlots)throw std::runtime_error("Invalid NVDEC slot");
        freeSlot(i);
    }
    void abort(){
        {std::lock_guard<std::mutex> lock(m);cancelled=true;done=true;}cv.notify_all();
    }
    void fail(const char* reason){finishFailure(reason?reason:"Packet reader failure");}
    void feed(fgs::ReadFn read,void* ctx,ClockPacketFn clock=nullptr){
        try{
            // AVC/HEVC blocks are complete access units. Associate the token
            // with CurrPicIdx at decode and picture_index at display, while
            // passing real transport PTS to the parser. Do not depend on
            // CUVID reproducing an opaque token in its timestamp field.
            // AV1 may contain invisible/multiple pictures; retain its existing
            // timestamp ABI pending a real AV1 qualification.
            exactPictureIdentity=clock&&(codec==cudaVideoCodec_H264||codec==cudaVideoCodec_HEVC);
            fgs::PacketReader reader(read,ctx,static_cast<fgs::Codec>(codec));
            reader.run([&](const uint8_t* p,uint32_t n,int64_t pts){
                int64_t token=0;
                if(clock&&(clock(ctx,pts,&token)!=0||token<=0))
                    throw std::runtime_error("Exact packet clock binding failed");
                push(p,n,clock&&!exactPictureIdentity?token:pts,false,token);
            });
            push(nullptr,0,0,true);
        }catch(const std::exception& e){finishFailure(e.what());throw;}
    }
    DecodeStats stats()const{return stat;} // read after joined worker only
};
template<class F>int guard(F&& f)noexcept{
    try{lastError.clear();f();return 0;}catch(const std::exception& e){lastError=e.what();return -1;}catch(...){lastError="Unknown native decoder failure";return -1;}
}
}
FGS_EXPORT const char* fgs_dec_error(){return lastError.c_str();}
FGS_EXPORT int fgs_dec_create(void* d3d,uint32_t w,uint32_t h,uint32_t depth,uint32_t codec,void** result){
    return guard([&]{*result=nullptr;*result=new Decoder(d3d,w,h,depth,codec);});
}
FGS_EXPORT int fgs_dec_register(void* p,uint32_t i,void* y,void* uv){
    return guard([&]{static_cast<Decoder*>(p)->registerSlot(i,y,uv);});
}
FGS_EXPORT int fgs_dec_push(void* p,const uint8_t* data,uint32_t len,int64_t pts,uint32_t eof){
    return guard([&]{static_cast<Decoder*>(p)->push(data,len,pts,eof!=0);});
}
FGS_EXPORT int fgs_dec_feed(void* p,fgs::ReadFn reader,void* ctx){
    return guard([&]{static_cast<Decoder*>(p)->feed(reader,ctx);});
}
FGS_EXPORT int fgs_dec_feed_clocked(void* p,fgs::ReadFn reader,void* ctx,ClockPacketFn clock){
    return guard([&]{if(!clock)throw std::runtime_error("Missing packet clock");static_cast<Decoder*>(p)->feed(reader,ctx,clock);});
}
FGS_EXPORT int fgs_dec_pop(void* p,uint32_t* i,int64_t* pts){
    bool result=false;int rc=guard([&]{result=static_cast<Decoder*>(p)->pop(*i,*pts);});return rc?rc:(result?0:1);
}
FGS_EXPORT int fgs_dec_release(void* p,uint32_t i){return guard([&]{static_cast<Decoder*>(p)->releaseSlot(i);});}
FGS_EXPORT void fgs_dec_abort(void* p){static_cast<Decoder*>(p)->abort();}
FGS_EXPORT void fgs_dec_fail(void* p,const char* reason){static_cast<Decoder*>(p)->fail(reason);}
FGS_EXPORT void fgs_dec_stats(void* p,DecodeStats* stats){*stats=static_cast<Decoder*>(p)->stats();}
FGS_EXPORT void fgs_dec_destroy(void* p){delete static_cast<Decoder*>(p);}
