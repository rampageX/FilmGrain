// Windows 10/11 x64: supervise the actual prototype and all descendants.
// No PowerShell native pipeline or detached persistent sampler.
// A kill-on-close job is assigned at process creation, not after execution.
#ifdef _WIN32
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#include <cstdio>
#include <cstdint>
#include <cstdlib>
#include <cwchar>
#include <future>
#include <thread>
#include <mutex>
#include <string>
#include <vector>
#include <stdexcept>
#include <utility>
#include <chrono>
#include <algorithm>

#ifndef PROC_THREAD_ATTRIBUTE_JOB_LIST
#define PROC_THREAD_ATTRIBUTE_JOB_LIST ((DWORD_PTR)0x0002000d)
#endif

namespace {
using Clock=std::chrono::steady_clock;
constexpr auto EntryTimeout=std::chrono::seconds(45);
constexpr auto IdleTimeout=std::chrono::seconds(120);
constexpr DWORD StopExit=124;
volatile LONG cancelled=0;
BOOL WINAPI control(DWORD event){
    if(event==CTRL_C_EVENT||event==CTRL_BREAK_EVENT||event==CTRL_CLOSE_EVENT||event==CTRL_LOGOFF_EVENT||event==CTRL_SHUTDOWN_EVENT){
        InterlockedExchange(&cancelled,1);
        // If Windows forcibly terminates this supervisor, closing its only
        // job handle still requests termination of all associated processes.
        return TRUE;
    }
    return FALSE;
}
struct Handle {
    HANDLE h=nullptr;
    Handle()=default;
    explicit Handle(HANDLE x):h(x){}
    Handle(const Handle&)=delete;
    Handle& operator=(const Handle&)=delete;
    Handle(Handle&& x)noexcept:h(std::exchange(x.h,nullptr)){}
    Handle& operator=(Handle&& x)noexcept{if(this!=&x){reset();h=std::exchange(x.h,nullptr);}return *this;}
    ~Handle(){reset();}
    void reset(){if(h&&h!=INVALID_HANDLE_VALUE)CloseHandle(h);h=nullptr;}
    explicit operator bool()const{return h&&h!=INVALID_HANDLE_VALUE;}
    operator HANDLE()const{return h;}
};
[[noreturn]] void winerr(const char* label){DWORD e=GetLastError();throw std::runtime_error(std::string(label)+" Win32="+std::to_string(e));}
std::wstring path(const std::wstring& dir,const wchar_t* file){return dir+L"\\"+file;}
std::wstring quote(const std::wstring& s){
    // CommandLineToArgvW-compatible quoting (including trailing backslashes).
    std::wstring r=L"\"";size_t slashes=0;
    for(wchar_t c:s){
        if(c==L'\\'){++slashes;continue;}
        if(c==L'"'){r.append(slashes*2+1,L'\\');r.push_back(c);}
        else{r.append(slashes,L'\\');r.push_back(c);}
        slashes=0;
    }
    r.append(slashes*2,L'\\');r.push_back(L'"');return r;
}
Handle outputFile(const std::wstring& p,bool inherit){
    SECURITY_ATTRIBUTES sa{};sa.nLength=sizeof(sa);sa.bInheritHandle=inherit;
    Handle h(CreateFileW(p.c_str(),GENERIC_WRITE,FILE_SHARE_READ|FILE_SHARE_WRITE|FILE_SHARE_DELETE,
        &sa,CREATE_ALWAYS,FILE_ATTRIBUTE_NORMAL,nullptr));
    if(!h)winerr("CreateFileW log");
    return h;
}
void writeAll(HANDLE h,const char* data,size_t size){
    while(size){
        DWORD n=0;DWORD want=DWORD(std::min<size_t>(size,65536));
        if(!WriteFile(h,data,want,&n,nullptr)||!n)break;
        data+=n;size-=n;
    }
}
struct Logger{
    Handle file;std::mutex m;
    explicit Logger(const std::wstring& p):file(outputFile(p,false)){}
    void line(const std::string& msg){
        std::lock_guard<std::mutex> lock(m);
        SYSTEMTIME t{};GetLocalTime(&t);
        char stamp[64];std::snprintf(stamp,sizeof stamp,"%04u-%02u-%02u %02u:%02u:%02u.%03u ",
            unsigned(t.wYear),unsigned(t.wMonth),unsigned(t.wDay),unsigned(t.wHour),unsigned(t.wMinute),
            unsigned(t.wSecond),unsigned(t.wMilliseconds));
        std::string s=std::string(stamp)+msg+"\r\n";
        writeAll(file,s.data(),s.size());FlushFileBuffers(file);
        std::printf("%s",s.c_str());std::fflush(stdout);
    }
};
struct Attributes{
    std::vector<unsigned char> bytes;
    LPPROC_THREAD_ATTRIBUTE_LIST p=nullptr;
    Attributes(){
        SIZE_T n=0;InitializeProcThreadAttributeList(nullptr,2,0,&n);
        if(!n)winerr("InitializeProcThreadAttributeList size");
        bytes.resize(n);p=reinterpret_cast<LPPROC_THREAD_ATTRIBUTE_LIST>(bytes.data());
        if(!InitializeProcThreadAttributeList(p,2,0,&n)){p=nullptr;winerr("InitializeProcThreadAttributeList");}
    }
    ~Attributes(){if(p)DeleteProcThreadAttributeList(p);}
    void add(DWORD_PTR attr,void* data,SIZE_T size){
        if(!UpdateProcThreadAttribute(p,0,attr,data,size,nullptr,nullptr))winerr("UpdateProcThreadAttribute");
    }
};
struct Child {Handle process;DWORD pid=0;};
Child start(HANDLE job,const std::wstring& exe,const std::wstring& args,const std::wstring& cwd,
            const std::wstring& outPath,const std::wstring& errPath,Logger& log,const char* label){
    auto out=outputFile(outPath,true);
    Handle err;
    HANDLE errHandle=out.h;
    if(errPath!=outPath){err=outputFile(errPath,true);errHandle=err.h;}
    SECURITY_ATTRIBUTES sa{};sa.nLength=sizeof(sa);sa.bInheritHandle=TRUE;
    Handle in(CreateFileW(L"NUL",GENERIC_READ,FILE_SHARE_READ|FILE_SHARE_WRITE,&sa,OPEN_EXISTING,0,nullptr));
    if(!in)winerr("Open NUL");
    // Pass only actual stdio handles. In particular, child must NOT inherit
    // the job handle, which would defeat kill-on-last-handle-close.
    HANDLE jobs[]={job};
    // Maximum three handles; fixed array also avoids GCC 16.2's spurious
    // inlined vector-growth array-bounds diagnostic.
    HANDLE inherited[3]={in.h,out.h,errHandle};
    const SIZE_T inheritedCount=(errHandle==out.h)?2:3;
    Attributes attributes;
    attributes.add(PROC_THREAD_ATTRIBUTE_JOB_LIST,jobs,sizeof jobs);
    attributes.add(PROC_THREAD_ATTRIBUTE_HANDLE_LIST,inherited,inheritedCount*sizeof(HANDLE));
    STARTUPINFOEXW si{};si.StartupInfo.cb=sizeof(si);
    si.StartupInfo.dwFlags=STARTF_USESTDHANDLES;
    si.StartupInfo.hStdInput=in.h;si.StartupInfo.hStdOutput=out.h;si.StartupInfo.hStdError=errHandle;
    si.lpAttributeList=attributes.p;
    PROCESS_INFORMATION pi{};
    std::wstring cmd=quote(exe)+(args.empty()?L"":L" "+args);
    log.line(std::string(label)+": CreateProcessW begin (job attached at creation)");
    if(!CreateProcessW(exe.c_str(),cmd.data(),nullptr,nullptr,TRUE,
         EXTENDED_STARTUPINFO_PRESENT|CREATE_SUSPENDED|CREATE_NO_WINDOW,
         nullptr,cwd.c_str(),&si.StartupInfo,&pi))
        winerr("CreateProcessW");
    Child c; c.process=Handle(pi.hProcess);c.pid=pi.dwProcessId;
    Handle thread(pi.hThread);
    BOOL member=FALSE;
    if(!IsProcessInJob(c.process,job,&member)||!member){
        TerminateProcess(c.process,StopExit);throw std::runtime_error("Child not assigned to private job");
    }
    log.line(std::string(label)+": created PID="+std::to_string(c.pid)+", private job confirmed; resume");
    if(ResumeThread(thread)==DWORD(-1)){TerminateProcess(c.process,StopExit);winerr("ResumeThread");}
    return c;
}
uint64_t fileSize(const std::wstring& p){
    WIN32_FILE_ATTRIBUTE_DATA d{};
    if(!GetFileAttributesExW(p.c_str(),GetFileExInfoStandard,&d))return 0;
    return (uint64_t(d.nFileSizeHigh)<<32)|d.nFileSizeLow;
}
struct Tail{
    Handle f;uint64_t pos=0;
    explicit Tail(const std::wstring& p):f(CreateFileW(p.c_str(),GENERIC_READ,
          FILE_SHARE_READ|FILE_SHARE_WRITE|FILE_SHARE_DELETE,nullptr,OPEN_EXISTING,0,nullptr)){
        if(!f)winerr("Open GPU log reader");
    }
    bool pump(){
        LARGE_INTEGER end{};if(!GetFileSizeEx(f,&end))return false;
        bool changed=false;char b[8192];
        while(uint64_t(end.QuadPart)>pos){
            DWORD n=0;DWORD want=DWORD(std::min<uint64_t>(sizeof b,uint64_t(end.QuadPart)-pos));
            if(!ReadFile(f,b,want,&n,nullptr)||!n)break;
            pos+=n;changed=true;std::fwrite(b,1,n,stdout);std::fflush(stdout);
        }
        return changed;
    }
};
uint64_t ft(FILETIME v){return (uint64_t(v.dwHighDateTime)<<32)|v.dwLowDateTime;}
std::string procState(HANDLE p){
    FILETIME creation{},exit{},kernel{},user{};
    std::string s;
    if(GetProcessTimes(p,&creation,&exit,&kernel,&user))s=" cpu_ms="+std::to_string((ft(kernel)+ft(user))/10000);
    DWORD e=0;if(GetExitCodeProcess(p,&e))s+=" process_exit_code="+std::to_string(e);
    return s;
}
void stopJob(HANDLE job,Child& main,Child& sampler,Logger& log,const std::string& why){
    log.line("Stopping private job: "+why);
    if(!TerminateJobObject(job,StopExit))log.line("TerminateJobObject Win32="+std::to_string(GetLastError()));
    if(main.process&&WaitForSingleObject(main.process,5000)!=WAIT_OBJECT_0)
        log.line("Main process still not signaled after 5s. A kernel/driver termination wait may require reboot. No indefinite wait.");
    if(sampler.process&&WaitForSingleObject(sampler.process,2000)!=WAIT_OBJECT_0)
        log.line("Sampler termination still pending.");
    log.line("Private job handle closes on supervisor exit.");
}
}
int wmain(int argc,wchar_t** argv){
    if(argc!=6){std::fprintf(stderr,"Usage: supervisor.exe apphost.exe working_dir report_dir parent_pid nvidia-smi.exe-or-dash\n");return 2;}
    const std::wstring exe=argv[1],cwd=argv[2],report=argv[3],samplerExe=argv[5];
    try{
        Logger log(path(report,L"Launcher.log"));
        log.line("P03-B1 supervised launch started");
        wchar_t* end=nullptr;unsigned long parentId=std::wcstoul(argv[4],&end,10);
        if(!parentId||!end||*end)throw std::runtime_error("Invalid parent PID");
        Handle parent(OpenProcess(SYNCHRONIZE,FALSE,DWORD(parentId)));
        if(!parent)winerr("OpenProcess parent");
        Handle job(CreateJobObjectW(nullptr,nullptr));if(!job)winerr("CreateJobObjectW");
        JOBOBJECT_EXTENDED_LIMIT_INFORMATION limit{};
        limit.BasicLimitInformation.LimitFlags=JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
        if(!SetInformationJobObject(job,JobObjectExtendedLimitInformation,&limit,sizeof limit))winerr("SetInformationJobObject");
        SetConsoleCtrlHandler(control,TRUE);
        Child main,sampler;
        try{
            const auto gpuLog=path(report,L"GPU.log"),stageLog=path(report,L"Stage.log");
            // Time out even when CreateProcessW itself never returns (e.g. a
            // loader/security/driver wait). The job-list attribute associates
            // a newly created child before its suspended initial thread runs.
            std::packaged_task<Child()> launch([&]{return start(job,exe,L"",cwd,gpuLog,gpuLog,log,"Apphost");});
            auto result=launch.get_future();
            auto launchTime=Clock::now(),launchNotice=launchTime;
            std::thread launchThread(std::move(launch));
            while(result.wait_for(std::chrono::milliseconds(250))!=std::future_status::ready){
                auto now=Clock::now();
                if(InterlockedCompareExchange(&cancelled,0,0)||WaitForSingleObject(parent,0)==WAIT_OBJECT_0||now-launchTime>EntryTimeout){
                    log.line("Apphost creation did not return or launch cancelled. Closing private job; terminating supervisor without waiting on blocked launch thread.");
                    // Do not wait/join a potentially kernel-blocked launch thread.
                    // The OS closes all handles on process termination, including
                    // the non-inherited job handle. A kernel-stuck process may
                    // still need Windows restart.
                    TerminateProcess(GetCurrentProcess(),StopExit);
                    // If the above unexpectedly returns, exit without unwinding
                    // state still referenced by the launch thread.
                    ExitProcess(StopExit);
                }
                if(now-launchNotice>=std::chrono::seconds(10)){log.line("Watchdog: waiting for CreateProcessW");launchNotice=now;}
            }
            launchThread.join();main=result.get();
            Tail tail(gpuLog);
            auto startTime=launchTime,lastActivity=Clock::now(),lastMessage=lastActivity;
            uint64_t lastStage=0;bool entered=false,samplerAttempted=false;
            for(;;){
                bool newLog=tail.pump();
                uint64_t stage=fileSize(stageLog);
                auto now=Clock::now();
                if(newLog||stage!=lastStage)lastActivity=now;
                if(stage&&!entered){entered=true;lastActivity=now;log.line("Managed entry confirmed by Stage.log");}
                lastStage=stage;
                DWORD state=WaitForSingleObject(main.process,0);
                if(state==WAIT_OBJECT_0){
                    tail.pump();DWORD result=1;
                    if(!GetExitCodeProcess(main.process,&result))winerr("GetExitCodeProcess");
                    log.line("Apphost exited: "+std::to_string(result));
                    stopJob(job,main,sampler,log,"main completed; cleanup descendants/sampler");
                    return result==0?0:1;
                }
                if(state!=WAIT_TIMEOUT)winerr("WaitForSingleObject apphost");
                if(InterlockedCompareExchange(&cancelled,0,0)||WaitForSingleObject(parent,0)==WAIT_OBJECT_0){
                    stopJob(job,main,sampler,log,"cancelled or PowerShell parent exited");return StopExit;
                }
                if(!entered&&now-startTime>EntryTimeout){
                    stopJob(job,main,sampler,log,"45s without managed-entry marker"+procState(main.process));return StopExit;
                }
                if(entered&&now-lastActivity>IdleTimeout){
                    stopJob(job,main,sampler,log,"120s without GPU/stage log progress"+procState(main.process));return StopExit;
                }
                // Delay telemetry until managed code has started; it no longer
                // races startup, and is covered by the same private job.
                if(entered&&!samplerAttempted){
                    samplerAttempted=true;
                    if(samplerExe!=L"-"){
                        try{sampler=start(job,samplerExe,
                         L"--query-gpu=timestamp,index,name,memory.used,memory.total,utilization.gpu,utilization.encoder,utilization.decoder --format=csv -lms 500",
                         cwd,path(report,L"GPU_Memory.csv"),path(report,L"GPU_Memory_error.log"),log,"GPU sampler");}
                        catch(const std::exception& e){log.line(std::string("Optional sampler not started: ")+e.what());}
                    }
                }
                if(now-lastMessage>=std::chrono::seconds(10)){
                    log.line(std::string("Watchdog: ")+(entered?"managed active":"awaiting managed entry")+
                      " PID="+std::to_string(main.pid)+procState(main.process)+
                      " stage_bytes="+std::to_string(stage));
                    lastMessage=now;
                }
                Sleep(250);
            }
        }catch(const std::exception& e){log.line(std::string("Supervisor error: ")+e.what());stopJob(job,main,sampler,log,"error");return 1;}
    }catch(const std::exception& e){std::fprintf(stderr,"Supervisor setup error: %s\n",e.what());return 1;}
}
#else
#include <cstdio>
// Linux can compile the non-Windows guard only; real Win32 path is tested on
// the user's Windows/UCRT64 machine.
int main(){std::fputs("Windows supervisor required.\n",stderr);return 2;}
#endif
