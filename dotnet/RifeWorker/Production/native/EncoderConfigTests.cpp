#include "EncoderConfig.h"
#include "TsWriter.h"
#include "IvfWriter.h"
#include <sstream>
#include <iostream>
int main() {
    EncoderConfig a{2,5,12000000,36000000,72000000,0,4,2,16,8,1,1,1,1,0,1};
    a.validate();if(a.poolSize()!=26||a.effectiveLookahead()!=16)return 1;
    EncoderConfig b{2,7,0,30000000,0,5760,4,2,32,8,1,2,1,1,0,1};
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
    a.codec=2;a.validate();
    std::ostringstream h;TsWriter hw(h,60,1,0,true);hw.write(nal,sizeof(nal),0,true);
    if(static_cast<unsigned char>(h.str().at(188+17))!=0x1b)return 7;
    b.buffer=0;b.codec=3;b.cq256=63*256;b.validate();
    std::ostringstream iv;IvfWriter iw(iv,1920,1080,60000,1001);
    iw.write(nal,sizeof(nal),2,false);iw.write(nal,sizeof(nal),0,false);iw.finish();
    auto data=iv.str();if(data.substr(0,4)!="DKIF"||data.substr(8,4)!="AV01"||data.size()!=68||data[24]!=2||data[36]!=2||data[54]!=0)return 8;
    std::cout<<"PASS production encoder configuration, surface budget and TS reorder contract\n";
}
