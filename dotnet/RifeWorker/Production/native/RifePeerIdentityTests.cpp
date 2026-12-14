#include "RifePeerIdentity.h"
#include <iostream>
int wmain(int argc,wchar_t** argv) {
    try {
        if(argc!=3)throw std::runtime_error("Need existing distinct files");
        const std::wstring first=argv[1], second=argv[2];
        RifePeerFileIdentity expected(first);
        if(!expected.same(RifePeerFileIdentity(L"\\\\?\\"+first)))throw std::runtime_error("Extended path alias rejected");
        if(expected.same(RifePeerFileIdentity(second)))throw std::runtime_error("Different file accepted");
        bool rejected=false;try{RifePeerFileIdentity missing(first+L".does-not-exist");}catch(const std::runtime_error&){rejected=true;}
        if(!rejected)throw std::runtime_error("Missing file accepted");
        std::cout<<"PASS executable file identity (alias, distinct, missing)\n";return 0;
    }catch(const std::exception& e){std::cerr<<e.what()<<"\n";return 1;}
}
