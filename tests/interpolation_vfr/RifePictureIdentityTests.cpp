#include "../../dotnet/RifeWorker/Production/native/RifePictureIdentity.h"
#include <iostream>
#include <stdexcept>
static void need(bool pass){if(!pass)throw std::runtime_error("identity test failed");}
template<class F>void rejects(F f){bool rejected=false;try{f();}catch(const std::runtime_error&){rejected=true;}need(rejected);}
int main(){
    fgs::RifePictureIdentity p;
    p.begin(1);p.onDecode(0);p.end();
    p.begin(2);p.onDecode(1);need(p.onDisplay(0)==1);p.end();
    p.begin(3);p.onDecode(2);p.end();need(p.onDisplay(2)==3);need(p.onDisplay(1)==2);
    p.begin(4);p.onDecode(0);p.end();need(p.onDisplay(0)==4);
    rejects([&]{p.onDisplay(0);});
    fgs::RifePictureIdentity q;q.begin(1);q.onDecode(0);rejects([&]{q.onDecode(1);});
    fgs::RifePictureIdentity r;r.begin(1);rejects([&]{r.end();});
    fgs::RifePictureIdentity s;s.begin(1);s.onDecode(0);s.end();s.begin(2);rejects([&]{s.onDecode(0);});
    std::cout<<"PASS AVC/HEVC access-unit identity, display reordering and fail-closed DPB reuse (GPU NOT_RUN)\n";
}
