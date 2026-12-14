// Probe the real frozen Matroska packet reader without a GPU or decoder.
#include "../../dotnet/RifeWorker/Source/native/MkvVideoPackets.h"
#include <cstdio>
#include <iostream>
static int readPacket(void* c,uint8_t* b,uint32_t n){
 auto f=static_cast<FILE*>(c);auto len=std::fread(b,1,n,f);return std::ferror(f)?-1:int(len);
}
int main(int argc,char** argv){
 try{
  if(argc!=3)throw std::runtime_error("NativePacketProbe input.mkv codec_id");
  FILE* f=std::fopen(argv[1],"rb");if(!f)throw std::runtime_error("Cannot open native packet fixture");
  struct Close{FILE* f;~Close(){std::fclose(f);}} close{f};
  fgs::PacketReader r(readPacket,f,static_cast<fgs::Codec>(std::stoi(argv[2])));
  r.run([](const uint8_t*,uint32_t n,int64_t pts){std::cout<<pts<<" "<<n<<"\n";});
  return 0;
 }catch(const std::exception& e){std::cerr<<e.what()<<"\n";return 1;}
}
