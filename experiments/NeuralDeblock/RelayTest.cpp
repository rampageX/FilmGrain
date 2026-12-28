// SPDX-License-Identifier: GPL-3.0-or-later
#include "NutRelay.h"
#include <iostream>
int main(){try{fgs::NutRelay r;auto n=r.run(stdin,stdout,[](const fgs::VideoFormat&,fgs::Bytes&){});std::cerr<<"frames="<<n<<"\n";return 0;}catch(const std::exception& e){std::cerr<<e.what()<<"\n";return 1;}}
