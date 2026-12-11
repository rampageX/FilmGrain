#include "../native/TsWriter.h"
#include <fstream>
#include <iostream>
#include <string>
int main(int argc,char** argv) {
    if(argc!=5)return 2;
    try{
        std::ifstream input(argv[1],std::ios::binary);
        std::ofstream out(argv[2],std::ios::binary);
        TsWriter ts(out,std::stoul(argv[3]),std::stoul(argv[4]));
        uint64_t pts;uint32_t n,key;
        while(input.read(reinterpret_cast<char*>(&pts),8)){
            input.read(reinterpret_cast<char*>(&n),4);
            input.read(reinterpret_cast<char*>(&key),4);
            if(!input||n>100000000)throw std::runtime_error("Bad test record");
            std::vector<uint8_t> data(n);input.read(reinterpret_cast<char*>(data.data()),n);
            if(!input)throw std::runtime_error("Truncated test record");
            ts.write(data.data(),data.size(),pts,key!=0);
        }
        std::cout<<ts.count()<<" access units, "<<ts.size()<<" TS bytes\n";
    }catch(const std::exception& e){std::cerr<<e.what()<<"\n";return 1;}
}
