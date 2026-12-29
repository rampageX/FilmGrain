// SPDX-License-Identifier: GPL-3.0-or-later
#include "NutRelay.h"
#include <iostream>
#include <fstream>
#include <iterator>
#ifdef _WIN32
#include <fcntl.h>
#include <io.h>
#endif
int main(int argc,char** argv){
 try{
  auto noop=[](const fgs::VideoFormat&,fgs::Bytes&){};
  if(argc==3){
   // Full-width values must decode without losing the top bit; malformed
   // 65-bit encodings and unterminated varints must still be rejected.
   auto decode=[](fgs::Bytes b){size_t i=0;return fgs::var([&](){return unsigned(b.at(i++));});};
   fgs::require(decode({0x81,0xff,0xff,0xff,0xff,0xff,0xff,0xff,0xff,0x7f})==UINT64_MAX,"uint64 varint");
   for(auto b:{fgs::Bytes{0x82,0x80,0x80,0x80,0x80,0x80,0x80,0x80,0x80,0},fgs::Bytes(10,0x80)}){
    bool rejected=false;try{decode(b);}catch(const std::runtime_error&){rejected=true;}
    fgs::require(rejected,"malformed NUT varint accepted");
   }
   FILE* in=fopen(argv[1],"rb");FILE* out=fopen(argv[2],"wb");
   fgs::require(in&&out,"fixture open failed");
   fgs::NutRelay r;auto n=r.run(in,out,noop);
   fclose(in);fgs::require(fclose(out)==0,"fixture close failed");
   std::ifstream a(argv[1],std::ios::binary),b(argv[2],std::ios::binary);
   fgs::Bytes src((std::istreambuf_iterator<char>(a)),{}),dst((std::istreambuf_iterator<char>(b)),{});
   fgs::require(n==3&&src==dst,"MP2/raw420 relay mismatch");
   std::cerr<<"MP2/raw420 fixture: 3 frames, byte-identical; uint64 bounds PASS\n";
   return 0;
  }
  fgs::require(argc==1,"RelayTest [input.nut output.nut]");
#ifdef _WIN32
  _setmode(_fileno(stdin),_O_BINARY);_setmode(_fileno(stdout),_O_BINARY);
#endif
  fgs::NutRelay r;auto n=r.run(stdin,stdout,noop);std::cerr<<"frames="<<n<<"\n";return 0;
 }catch(const std::exception& e){std::cerr<<e.what()<<"\n";return 1;}
}
