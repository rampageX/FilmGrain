#include "EncoderConfig.h"
#include "TsWriter.h"
#include "IvfWriter.h"
#include <sstream>
#include <iostream>
int main() {
    EncoderConfig a{3,5,12000000,36000000,72000000,0,4,2,16,8,1,1,1,1,0,1,1};
    a.validate();auto ar=a.resolve(0,0,0);if(ar.slots!=26||ar.lookahead!=16)return 1;
    EncoderConfig b{3,7,0,30000000,0,5760,4,2,32,8,1,2,1,1,0,1,1};
    b.validate();auto br=b.resolve(0,0,0);if(br.lookahead!=27||br.slots!=37)return 2;
    b.bframes=0;b.bref=0;b.lookahead=0;b.validate();if(b.resolve(0,0,0).slots!=8)return 3;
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
    EncoderConfig u=b;u.tune=5;u.preset=4;u.bframes=u.bref=u.lookahead=u.temporal=EncoderConfig::Auto;u.validate();
    auto ur=u.resolve(4,2,31);if(ur.bframes!=4||ur.bref!=2||ur.lookahead!=27||ur.slots!=37)return 9;
    SignalConfig sig{9,9,16,1,1,1,8500,39850,6550,2300,35400,14600,15635,16450,10000000,50,1000,400};
    sig.validate(1);
    try{sig.validate(2);return 10;}catch(const std::invalid_argument&){}
    sig.mastering=sig.light=0;sig.validate(3);
    sig.matrix=10;try{sig.validate(3);return 11;}catch(const std::invalid_argument&){}
    std::cout<<"PASS production encoder configuration, surface budget and TS reorder contract\n";
}
