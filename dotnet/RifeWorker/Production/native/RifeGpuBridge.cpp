// Same-adapter CUDA <-> private D3D11 registration <-> shared D3D11 texture.
// A shared texture is never registered with CUDA. Keyed mutexes and explicit
// GPU completion protect both plane pairs. The worker is owned by the existing
// kill-on-close supervisor. No software pixel transfer is implemented.
#include "RifeGpuBridgeAbi.h"
#include "RifePeerIdentity.h"
#include "nvdec/dynlink_cuda.h"
#include <windows.h>
#include <d3d11_1.h>
#include <dxgi1_2.h>
#include <objbase.h>
#include <array>
#include <chrono>
#include <cstring>
#include <filesystem>
#include <map>
#include <memory>
#include <stdexcept>
#include <string>
#include <vector>
#include <utility>
#define EXPORT extern "C" __declspec(dllexport)
namespace {
constexpr DWORD waitMs=180000;
thread_local std::string error;
static_assert(sizeof(FgsRifeGpuConfig)==60 && sizeof(FgsRifeGpuMessage)==32,"RIFE wire ABI");
[[noreturn]] void fail(const char* s){throw std::runtime_error(s);}
[[noreturn]] void win(const char* s){throw std::runtime_error(std::string(s)+" Win32 "+std::to_string(GetLastError()));}
void hr(HRESULT r,const char* s){if(FAILED(r))throw std::runtime_error(std::string(s)+" HRESULT "+std::to_string(uint32_t(r)));}
struct Handle {
    HANDLE p=nullptr;
    Handle()=default; explicit Handle(HANDLE h):p(h==INVALID_HANDLE_VALUE?nullptr:h){}
    Handle(const Handle&)=delete;Handle& operator=(const Handle&)=delete;
    Handle(Handle&& h)noexcept:p(std::exchange(h.p,nullptr)){}
    Handle& operator=(Handle&& h)noexcept{if(this!=&h){reset();p=std::exchange(h.p,nullptr);}return *this;}
    ~Handle(){reset();}
    void reset(){if(p)CloseHandle(std::exchange(p,nullptr));}
    operator HANDLE()const{return p;}
};
template<class T> struct Com {
    T* p=nullptr;
    Com()=default;Com(const Com&)=delete;Com& operator=(const Com&)=delete;
    ~Com(){if(p)p->Release();}
    T* operator->()const{return p;}
    operator T*()const{return p;}
    T** put(){if(p)fail("COM pointer already assigned");return &p;}
    void** out(){return reinterpret_cast<void**>(put());}
};
template<class F>int guard(F&& f)noexcept{
    try{error.clear();f();return 0;}catch(const std::exception& e){error=e.what();return -1;}catch(...){error="Unknown RIFE GPU bridge failure";return -1;}
}
std::wstring env(const wchar_t* key){
    DWORD n=GetEnvironmentVariableW(key,nullptr,0);if(!n)fail("Missing RIFE GPU runtime/work environment");
    std::wstring s(n,L'\0');DWORD got=GetEnvironmentVariableW(key,s.data(),n);
    if(!got||got>=n)fail("RIFE environment changed");
    s.resize(got);return s;
}
std::wstring quote(const std::wstring& s){
    std::wstring r=L"\"";size_t slash=0;
    for(auto c:s){if(c==L'\\'){++slash;continue;}if(c==L'"')r.append(slash*2+1,L'\\');else r.append(slash,L'\\');slash=0;r+=c;}
    r.append(slash*2,L'\\');r+=L'"';return r;
}
std::wstring guid(){
    GUID g{};hr(CoCreateGuid(&g),"CoCreateGuid");wchar_t b[40]{};
    if(!StringFromGUID2(g,b,40))fail("GUID conversion");
    return b;
}
struct Less {bool operator()(const std::wstring& a,const std::wstring& b)const{return _wcsicmp(a.c_str(),b.c_str())<0;}};
std::vector<wchar_t> environment(const std::wstring& pipe,const std::wstring& work){
    LPWCH raw=GetEnvironmentStringsW();if(!raw)win("GetEnvironmentStrings");
    std::map<std::wstring,std::wstring,Less> pairs;
    try{
        for(auto p=raw;*p;p+=wcslen(p)+1){std::wstring s(p);auto i=s.find(L'=',s[0]==L'='?1:0);if(i!=s.npos)pairs[s.substr(0,i)]=s.substr(i+1);}
    }catch(...){FreeEnvironmentStringsW(raw);throw;}
    FreeEnvironmentStringsW(raw);
    pairs[L"AFG_GPU_IPC_PIPE"]=pipe;pairs[L"AFG_OUTPUT"]=work;pairs[L"AFG_STARTUP_PROBE"]=L"0";
    pairs[L"AFG_OUTPUT_MODE"]=L"GpuIpc";pairs[L"AFG_CACHE"]=work+L"\\cache";
    std::vector<wchar_t> v;for(const auto& it:pairs){auto s=it.first+L"="+it.second;v.insert(v.end(),s.begin(),s.end());v.push_back(0);}v.push_back(0);return v;
}
struct Cuda {
    HMODULE dll=nullptr; CUcontext ctx=nullptr;CUstream stream=nullptr;
    tcuCtxPushCurrent_v2* push=nullptr;tcuCtxPopCurrent_v2* pop=nullptr;tcuCtxGetDevice* getdev=nullptr;
    tcuDeviceGetLuid* getluid=nullptr;tcuD3D11GetDevices* d3ddev=nullptr;
    tcuGraphicsD3D11RegisterResource* reg=nullptr;tcuGraphicsUnregisterResource* unreg=nullptr;
    tcuGraphicsMapResources* map=nullptr;tcuGraphicsUnmapResources* unmap=nullptr;
    tcuGraphicsSubResourceGetMappedArray* array=nullptr;tcuMemcpy2DAsync_v2* copy=nullptr;tcuStreamSynchronize* sync=nullptr;
    tcuGetErrorName* name=nullptr;
    template<class T>T* load(const char* n){auto f=reinterpret_cast<T*>(GetProcAddress(dll,n));if(!f)throw std::runtime_error(std::string("CUDA export missing: ")+n);return f;}
    void check(CUresult r,const char* n){if(r==CUDA_SUCCESS)return;const char* s=nullptr;if(name)name(r,&s);throw std::runtime_error(std::string(n)+": "+(s?s:std::to_string(int(r))));}
    Cuda(CUcontext c,CUstream s):ctx(c),stream(s){
        dll=LoadLibraryExW(L"nvcuda.dll",nullptr,LOAD_LIBRARY_SEARCH_SYSTEM32);if(!dll)win("Load nvcuda");
        try{
#define LOAD(field,type,n) field=load<type>(n)
            LOAD(push,tcuCtxPushCurrent_v2,"cuCtxPushCurrent_v2");LOAD(pop,tcuCtxPopCurrent_v2,"cuCtxPopCurrent_v2");
            LOAD(getdev,tcuCtxGetDevice,"cuCtxGetDevice");LOAD(getluid,tcuDeviceGetLuid,"cuDeviceGetLuid");
            LOAD(d3ddev,tcuD3D11GetDevices,"cuD3D11GetDevices");LOAD(reg,tcuGraphicsD3D11RegisterResource,"cuGraphicsD3D11RegisterResource");
            LOAD(unreg,tcuGraphicsUnregisterResource,"cuGraphicsUnregisterResource");LOAD(map,tcuGraphicsMapResources,"cuGraphicsMapResources");
            LOAD(unmap,tcuGraphicsUnmapResources,"cuGraphicsUnmapResources");LOAD(array,tcuGraphicsSubResourceGetMappedArray,"cuGraphicsSubResourceGetMappedArray");
            LOAD(copy,tcuMemcpy2DAsync_v2,"cuMemcpy2DAsync_v2");LOAD(sync,tcuStreamSynchronize,"cuStreamSynchronize");LOAD(name,tcuGetErrorName,"cuGetErrorName");
#undef LOAD
        }catch(...){FreeLibrary(dll);dll=nullptr;throw;}
    }
    ~Cuda(){if(dll)FreeLibrary(dll);}
    struct Scope{Cuda& a;Scope(Cuda& c):a(c){a.check(a.push(a.ctx),"CUDA context push");}~Scope(){CUcontext old=nullptr;a.pop(&old);}};
};
struct Pair {
    Com<ID3D11Texture2D> texture[2];Com<IDXGIKeyedMutex> mutex[2];Handle shared[2];
    bool held=false;
    void acquire(uint64_t key){
        if(held)fail("GPU plane pair already leased");
        HRESULT a=mutex[0]->AcquireSync(key,waitMs);if(a!=S_OK)fail("D3D11 Y keyed mutex wait failed/timeout/abandoned");
        HRESULT b=mutex[1]->AcquireSync(key,waitMs);
        if(b!=S_OK){mutex[0]->ReleaseSync(key);fail("D3D11 UV keyed mutex wait failed/timeout/abandoned");}
        held=true;
    }
    void release(uint64_t key){
        if(!held)fail("GPU plane pair not leased");
        HRESULT b=mutex[1]->ReleaseSync(key),a=mutex[0]->ReleaseSync(key);held=false;
        hr(b,"Release UV mutex");hr(a,"Release Y mutex");
    }
};
struct Pipe {
    Handle h;HANDLE process=nullptr;
    void wait(OVERLAPPED& o){
        HANDLE waits[]={o.hEvent,process};
        DWORD w=WaitForMultipleObjects(process?2:1,waits,FALSE,waitMs);
        if(w!=WAIT_OBJECT_0){
            CancelIoEx(h,&o);WaitForSingleObject(o.hEvent,INFINITE);
            fail(w==WAIT_TIMEOUT?"RIFE GPU control pipe timeout":"RIFE GPU worker exited during pipe operation");
        }
    }
    void connect(){
        Handle e(CreateEventW(nullptr,TRUE,FALSE,nullptr));if(!e.p)win("Create pipe event");
        OVERLAPPED o{};o.hEvent=e;
        if(ConnectNamedPipe(h,&o))return;
        DWORD ec=GetLastError();if(ec==ERROR_PIPE_CONNECTED)return;
        if(ec!=ERROR_IO_PENDING)win("ConnectNamedPipe");
        wait(o);
        DWORD n=0;if(!GetOverlappedResult(h,&o,&n,FALSE))win("Connect result");
    }
    void bytes(void* buf,DWORD len,bool write){
        auto p=static_cast<uint8_t*>(buf);
        while(len){
            Handle e(CreateEventW(nullptr,TRUE,FALSE,nullptr));if(!e.p)win("Create pipe event");
            OVERLAPPED o{};o.hEvent=e;DWORD n=0;
            BOOL ok=write?WriteFile(h,p,len,&n,&o):ReadFile(h,p,len,&n,&o);
            if(!ok){if(GetLastError()!=ERROR_IO_PENDING)win("RIFE control pipe");wait(o);if(!GetOverlappedResult(h,&o,&n,FALSE))win("Control pipe result");}
            if(!n||n>len)fail("Truncated RIFE GPU control message");
            p+=n;len-=n;
        }
    }
    template<class T>void send(const T& t){auto v=t;bytes(&v,sizeof v,true);}
    template<class T>T recv(){T t{};bytes(&t,sizeof t,false);return t;}
};
class Server {
    FgsRifeGpuConfig cfg;
    Cuda cu;Com<ID3D11Device> dev;Com<ID3D11DeviceContext> dc;
    Pair input,output;Com<ID3D11Texture2D> local[2];CUgraphicsResource reg[2]{};
    Com<ID3D11Query> fence;
    Pipe pipe;Handle supervisor;
    uint64_t luid=0;
    int state=0;int64_t inputs=0,outputs=0;
    bool sentEof=false,done=false;
    void device(){
        Cuda::Scope scope(cu);CUdevice cdev;unsigned mask=0;
        cu.check(cu.getdev(&cdev),"CUDA device");cu.check(cu.getluid(reinterpret_cast<char*>(&luid),&mask,cdev),"CUDA LUID");
        Com<IDXGIFactory1> f;hr(CreateDXGIFactory1(__uuidof(IDXGIFactory1),f.out()),"DXGI factory");
        bool found=false;
        for(UINT i=0;;i++){
            Com<IDXGIAdapter1> adapter;HRESULT r=f->EnumAdapters1(i,adapter.put());if(r==DXGI_ERROR_NOT_FOUND)break;hr(r,"DXGI adapter");
            DXGI_ADAPTER_DESC1 desc{};hr(adapter->GetDesc1(&desc),"DXGI description");
            uint64_t al=0;std::memcpy(&al,&desc.AdapterLuid,sizeof al);if(al!=luid)continue;
            D3D_FEATURE_LEVEL fl[]={D3D_FEATURE_LEVEL_11_1,D3D_FEATURE_LEVEL_11_0};
            hr(D3D11CreateDevice(adapter,D3D_DRIVER_TYPE_UNKNOWN,nullptr,D3D11_CREATE_DEVICE_BGRA_SUPPORT,fl,2,D3D11_SDK_VERSION,dev.put(),nullptr,dc.put()),"D3D11 device");
            unsigned n=0;CUdevice matches[8]{};cu.check(cu.d3ddev(&n,matches,8,dev,CU_D3D11_DEVICE_LIST_ALL),"CUDA D3D11 adapter match");
            if(n!=1||matches[0]!=cdev)fail("CUDA/D3D11 adapter mismatch");
            found=true;break;
        }
        if(!found)fail("CUDA adapter LUID missing in DXGI");
        D3D11_QUERY_DESC q{D3D11_QUERY_EVENT,0};hr(dev->CreateQuery(&q,fence.put()),"D3D11 event query");
        for(int i=0;i<2;i++){
            D3D11_TEXTURE2D_DESC desc{};desc.Width=i?cfg.width/2:cfg.width;desc.Height=i?cfg.height/2:cfg.height;
            desc.Format=cfg.depth==10?(i?DXGI_FORMAT_R16G16_UNORM:DXGI_FORMAT_R16_UNORM):(i?DXGI_FORMAT_R8G8_UNORM:DXGI_FORMAT_R8_UNORM);
            desc.MipLevels=desc.ArraySize=desc.SampleDesc.Count=1;desc.Usage=D3D11_USAGE_DEFAULT;
            desc.BindFlags=D3D11_BIND_SHADER_RESOURCE|D3D11_BIND_RENDER_TARGET;
            hr(dev->CreateTexture2D(&desc,nullptr,local[i].put()),"Private CUDA plane texture");
            cu.check(cu.reg(&reg[i],local[i],0),"CUDA register private D3D11 plane");
            desc.MiscFlags=D3D11_RESOURCE_MISC_SHARED_NTHANDLE|D3D11_RESOURCE_MISC_SHARED_KEYEDMUTEX;
            for(Pair* p:{&input,&output}){
                hr(dev->CreateTexture2D(&desc,nullptr,p->texture[i].put()),"Shared D3D11 plane");
                hr(p->texture[i]->QueryInterface(__uuidof(IDXGIKeyedMutex),p->mutex[i].out()),"Shared keyed mutex");
                Com<IDXGIResource1> res;hr(p->texture[i]->QueryInterface(__uuidof(IDXGIResource1),res.out()),"DXGI Resource1");
                HANDLE h=nullptr;hr(res->CreateSharedHandle(nullptr,DXGI_SHARED_RESOURCE_READ|DXGI_SHARED_RESOURCE_WRITE,nullptr,&h),"CreateSharedHandle");p->shared[i]=Handle(h);
            }
        }
    }
    void gpuDone(){
        dc->End(fence);dc->Flush();
        auto end=std::chrono::steady_clock::now()+std::chrono::milliseconds(waitMs);
        for(;;){HRESULT r=dc->GetData(fence,nullptr,0,0);if(r==S_OK)return;hr(r,"D3D11 event query");
            if(std::chrono::steady_clock::now()>=end)fail("D3D11 fence timeout");
            Sleep(1);}
    }
    void cudaCopy(void* y,int yp,void* uv,int uvp,bool toD3d){
        size_t width=size_t(cfg.width)*(cfg.depth==10?2:1);
        if(!y||!uv||yp<0||uvp<0||size_t(yp)<width||size_t(uvp)<width)fail("CUDA input/output plane pitch invalid");
        Cuda::Scope scope(cu);
        cu.check(cu.sync(cu.stream),"CUDA producer/consumer stream sync");
        cu.check(cu.map(2,reg,cu.stream),"CUDA map private planes");
        bool mapped=true;
        try{
            void* ptr[]={y,uv};int pitch[]={yp,uvp};
            for(int i=0;i<2;i++){
                CUarray a=nullptr;cu.check(cu.array(&a,reg[i],0,0),"CUDA mapped plane");
                CUDA_MEMCPY2D c{};c.WidthInBytes=width;c.Height=i?cfg.height/2:cfg.height;
                if(toD3d){c.srcMemoryType=CU_MEMORYTYPE_DEVICE;c.srcDevice=reinterpret_cast<CUdeviceptr>(ptr[i]);c.srcPitch=pitch[i];c.dstMemoryType=CU_MEMORYTYPE_ARRAY;c.dstArray=a;}
                else{c.srcMemoryType=CU_MEMORYTYPE_ARRAY;c.srcArray=a;c.dstMemoryType=CU_MEMORYTYPE_DEVICE;c.dstDevice=reinterpret_cast<CUdeviceptr>(ptr[i]);c.dstPitch=pitch[i];}
                cu.check(cu.copy(&c,cu.stream),"CUDA device/array copy");
            }
            cu.check(cu.unmap(2,reg,cu.stream),"CUDA unmap private planes");mapped=false;
            cu.check(cu.sync(cu.stream),"CUDA copy completion");
        }catch(...){if(mapped)cu.unmap(2,reg,cu.stream);cu.sync(cu.stream);throw;}
    }
    void launch(){
        auto runtime=std::filesystem::path(env(L"AFG_GPU_IPC_RUNTIME")),root=std::filesystem::path(env(L"AFG_OUTPUT"));
        if(!runtime.is_absolute()||!root.is_absolute()||!std::filesystem::is_directory(root))fail("RIFE IPC runtime/work path invalid");
        std::wstring id=guid(),work=(root/(L"ipc-"+id)).wstring();
        if(!std::filesystem::create_directory(work)||!std::filesystem::create_directory(std::filesystem::path(work)/L"cache"))fail("RIFE IPC private directory collision");
        std::wstring name=L"\\\\.\\pipe\\FGS-RIFE-"+id;
        pipe.h=Handle(CreateNamedPipeW(name.c_str(),PIPE_ACCESS_DUPLEX|FILE_FLAG_OVERLAPPED|FILE_FLAG_FIRST_PIPE_INSTANCE,
            PIPE_TYPE_BYTE|PIPE_READMODE_BYTE|PIPE_WAIT|PIPE_REJECT_REMOTE_CLIENTS,1,4096,4096,0,nullptr));
        if(!pipe.h.p)win("CreateNamedPipe");
        auto exe=(runtime/L"FGS_RifeSupervisor.exe").wstring(),worker=(runtime/L"AIVideoFrameGeneration.Capture.exe").wstring();
        if(!std::filesystem::is_regular_file(exe)||!std::filesystem::is_regular_file(worker))fail("RIFE supervisor/worker missing");
        RifePeerFileIdentity expectedPeer(worker);
        std::wstring cmd=quote(exe)+L" "+quote(worker)+L" "+quote(runtime.wstring())+L" "+quote(work)+L" "+std::to_wstring(GetCurrentProcessId())+L" -";
        auto environmentBlock=environment(name,work);
        STARTUPINFOW si{};si.cb=sizeof si;PROCESS_INFORMATION pi{};
        if(!CreateProcessW(exe.c_str(),cmd.data(),nullptr,nullptr,FALSE,CREATE_UNICODE_ENVIRONMENT|CREATE_NO_WINDOW,environmentBlock.data(),runtime.c_str(),&si,&pi))win("Start RIFE supervisor");
        supervisor=Handle(pi.hProcess);Handle thread(pi.hThread);pipe.process=supervisor;
        pipe.connect();
        ULONG pid=0;if(!GetNamedPipeClientProcessId(pipe.h,&pid)||!pid)win("RIFE pipe client PID");
        Handle peer(OpenProcess(PROCESS_DUP_HANDLE|PROCESS_QUERY_LIMITED_INFORMATION,FALSE,pid));if(!peer.p)win("RIFE peer process");
        std::wstring image(32768,L'\0');DWORD size=DWORD(image.size());if(!QueryFullProcessImageNameW(peer,0,image.data(),&size))win("RIFE peer image");image.resize(size);
        if(!expectedPeer.same(RifePeerFileIdentity(image)))fail("Unexpected RIFE pipe peer executable (different file identity)");
        std::array<uint64_t,4> handles{};
        for(int i=0;i<4;i++){
            HANDLE target=nullptr;auto& p=i<2?input:output;
            if(!DuplicateHandle(GetCurrentProcess(),p.shared[i%2],peer,&target,0,FALSE,DUPLICATE_SAME_ACCESS))win("Duplicate D3D11 handle");
            handles[i]=reinterpret_cast<uint64_t>(target);
        }
        pipe.send(cfg);pipe.send(luid);pipe.send(handles);
    }
    void close()noexcept{
        pipe.h.reset();
        if(supervisor.p&&!done){if(WaitForSingleObject(supervisor,5000)!=WAIT_OBJECT_0)TerminateProcess(supervisor,1);WaitForSingleObject(supervisor,5000);}
        try{Cuda::Scope scope(cu);cu.sync(cu.stream);for(auto& r:reg)if(r){cu.unreg(r);r=nullptr;}}catch(...){}
    }
public:
    Server(CUcontext c,CUstream s,const FgsRifeGpuConfig& config):cfg(config),cu(c,s){
        if(!c||cfg.version!=FGS_RIFE_GPU_ABI||cfg.size!=sizeof cfg||cfg.width<2||cfg.height<2||cfg.width>16384||cfg.height>16384||
           (cfg.width&1)||(cfg.height&1)||(cfg.depth!=8&&cfg.depth!=10)||!cfg.tb_num||!cfg.tb_den||!cfg.dst_num||!cfg.dst_den)fail("Invalid RIFE GPU config");
        try{device();launch();}catch(...){close();throw;}
    }
    ~Server(){close();}
    FgsRifeGpuMessage next(){
        if(state||done)fail("RIFE GPU protocol next called in wrong state");
        auto m=pipe.recv<FgsRifeGpuMessage>();
        if(m.reserved)fail("Unknown RIFE GPU control flags");
        if(m.type==FGS_RIFE_NEED){if(sentEof||m.a!=inputs)fail("Invalid RIFE input request");state=1;}
        else if(m.type==FGS_RIFE_OUTPUT){if(m.a!=outputs||m.b<0||m.b>=inputs)fail("Invalid RIFE output/props index");state=2;}
        else if(m.type==FGS_RIFE_DONE){
            if(!sentEof||m.a!=outputs||m.b!=inputs||!outputs)fail("RIFE IPC EOS counters mismatch");
            if(WaitForSingleObject(supervisor,waitMs)!=WAIT_OBJECT_0)fail("RIFE supervisor EOS timeout");
            DWORD code=1;if(!GetExitCodeProcess(supervisor,&code)||code)fail("RIFE worker failed at EOS");done=true;
        }else fail("Unexpected RIFE GPU worker message");
        return m;
    }
    void push(const void* y,int yp,const void* uv,int uvp,int64_t pts,int64_t dur){
        if(state!=1||sentEof)fail("Unexpected RIFE GPU input");
        cudaCopy(const_cast<void*>(y),yp,const_cast<void*>(uv),uvp,true);
        input.acquire(0);for(int i=0;i<2;i++)dc->CopyResource(input.texture[i],local[i]);gpuDone();input.release(1);
        pipe.send(FgsRifeGpuMessage{FGS_RIFE_INPUT,0,inputs++,pts,dur});state=0;
    }
    void pull(void* y,int yp,void* uv,int uvp){
        if(state!=2)fail("Unexpected RIFE GPU output request");
        output.acquire(1);for(int i=0;i<2;i++)dc->CopyResource(local[i],output.texture[i]);gpuDone();output.release(0);
        cudaCopy(y,yp,uv,uvp,false);
        pipe.send(FgsRifeGpuMessage{FGS_RIFE_ACK,0,outputs++,0,0});state=0;
    }
    void eof(){if(state!=1||sentEof)fail("Unexpected RIFE GPU EOS");sentEof=true;pipe.send(FgsRifeGpuMessage{FGS_RIFE_EOF,0,inputs,0,0});state=0;}
};
class Client{
    Pair pairs[2];
public:
    Client(ID3D11Device* dev,const uint64_t* handles,void** textures){
        if(!dev||!handles||!textures)fail("Invalid RIFE client handles");
        Com<ID3D11Device1> d;hr(dev->QueryInterface(__uuidof(ID3D11Device1),d.out()),"D3D11 device1");
        // All four duplicated Win32 handles belong to this process. Close
        // even on partial failure; COM objects keep the resource reference.
        Handle ownership[4];for(int i=0;i<4;i++)ownership[i]=Handle(reinterpret_cast<HANDLE>(handles[i]));
        for(int i=0;i<4;i++){
            auto& p=pairs[i/2];auto n=i%2;
            hr(d->OpenSharedResource1(ownership[i],__uuidof(ID3D11Texture2D),p.texture[n].out()),"OpenSharedResource1");
            hr(p.texture[n]->QueryInterface(__uuidof(IDXGIKeyedMutex),p.mutex[n].out()),"Open keyed mutex");
        }
        for(int i=0;i<4;i++){auto t=pairs[i/2].texture[i%2].p;t->AddRef();textures[i]=t;}
    }
    void acquire(unsigned dir){if(dir>1)fail("Invalid RIFE client direction");pairs[dir].acquire(dir?0:1);}
    void release(unsigned dir){if(dir>1)fail("Invalid RIFE client direction");pairs[dir].release(dir?1:0);}
};
}
EXPORT const char* fgs_rife_ipc_error(){return error.c_str();}
EXPORT int fgs_rife_ipc_open(void* c,void* s,const FgsRifeGpuConfig* cfg,void** out){return guard([&]{if(!cfg||!out)fail("Invalid RIFE bridge arguments");*out=nullptr;auto p=std::make_unique<Server>(reinterpret_cast<CUcontext>(c),reinterpret_cast<CUstream>(s),*cfg);*out=p.release();});}
EXPORT int fgs_rife_ipc_next(void* p,FgsRifeGpuMessage* m){return guard([&]{*m=static_cast<Server*>(p)->next();});}
EXPORT int fgs_rife_ipc_push(void* p,const void* y,int yp,const void* uv,int uvp,int64_t pts,int64_t dur){return guard([&]{static_cast<Server*>(p)->push(y,yp,uv,uvp,pts,dur);});}
EXPORT int fgs_rife_ipc_pull(void* p,void* y,int yp,void* uv,int uvp){return guard([&]{static_cast<Server*>(p)->pull(y,yp,uv,uvp);});}
EXPORT int fgs_rife_ipc_eof(void* p){return guard([&]{static_cast<Server*>(p)->eof();});}
EXPORT void fgs_rife_ipc_close(void* p){delete static_cast<Server*>(p);}
EXPORT int fgs_rife_ipc_client_open(void* dev,const uint64_t* handles,void** textures,void** out){return guard([&]{if(!out)fail("Invalid RIFE client result");*out=nullptr;auto p=std::make_unique<Client>(static_cast<ID3D11Device*>(dev),handles,textures);*out=p.release();});}
EXPORT int fgs_rife_ipc_client_acquire(void* p,uint32_t dir){return guard([&]{static_cast<Client*>(p)->acquire(dir);});}
EXPORT int fgs_rife_ipc_client_release(void* p,uint32_t dir){return guard([&]{static_cast<Client*>(p)->release(dir);});}
EXPORT void fgs_rife_ipc_client_close(void* p){delete static_cast<Client*>(p);}
