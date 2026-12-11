#include "EncoderConfig.h"
#include "TsWriter.h"
#include <sstream>
#include <iostream>
int main() {
    EncoderConfig a{1,5,12000000,36000000,72000000,0,4,2,16,8,1,1,1,1,0};
    a.validate();if(a.poolSize()!=26||a.effectiveLookahead()!=16)return 1;
    EncoderConfig b{1,7,0,30000000,0,5760,4,2,32,8,1,2,1,1,0};
    b.validate();if(b.effectiveLookahead()!=27||b.poolSize()!=37)return 2;
    b.bframes=0;b.bref=0;b.lookahead=0;b.validate();if(b.poolSize()!=8)return 3;
    b.buffer=1;try {b.validate();return 4;}catch(const std::invalid_argument&){}
    std::ostringstream stream;TsWriter w(stream,60000,1001,4);
    const uint8_t nal[]={0,0,1,0x26,1,0};
    for(uint64_t i: {0u,5u,2u,1u,3u,4u,6u})w.write(nal,sizeof(nal),i,i==0);
    if(w.count()!=7||w.size()%188)return 5;
    std::ostringstream bad;TsWriter x(bad,60,1,0);
    x.write(nal,sizeof(nal),1,false);
    try {x.write(nal,sizeof(nal),0,false);return 6;}catch(const std::runtime_error&){}
    std::cout<<"PASS production encoder configuration, surface budget and TS reorder contract\n";
}
