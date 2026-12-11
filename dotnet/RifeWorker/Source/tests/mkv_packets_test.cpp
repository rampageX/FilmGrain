#include "../native/MkvVideoPackets.h"
#include <fstream>
#include <iostream>
static int read(void* p,uint8_t* buf,uint32_t n){
    auto& f=*static_cast<std::ifstream*>(p);
    f.read(reinterpret_cast<char*>(buf),n);
    if(f.bad())return -1;
    return int(f.gcount());
}
int main(int argc,char** argv){
    if(argc!=5)return 2;
    try{
        fgs::Codec c=static_cast<fgs::Codec>(std::stoi(argv[1]));
        std::ifstream i(argv[2],std::ios::binary);std::ofstream o(argv[3],std::ios::binary),p(argv[4]);
        fgs::PacketReader r(read,&i,c);
        r.run([&](const uint8_t* b,uint32_t n,int64_t pts){o.write(reinterpret_cast<const char*>(b),n);p<<pts<<" "<<n<<"\n";});
        if(!o||!p)return 3;
    }catch(const std::exception& e){std::cerr<<e.what()<<"\n";return 1;}
}
