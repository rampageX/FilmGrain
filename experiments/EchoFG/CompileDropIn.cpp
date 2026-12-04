// SPDX-License-Identifier: MIT
#include "stdafx.h"
#include "ShaderLoader.h"
#include <iostream>
#include <filesystem>
int wmain(int argc,wchar_t** argv){try{
 if(argc!=2)return 2;CompileShaders(std::filesystem::path(argv[1]));return 0;
 }catch(const std::exception& e){std::cerr<<e.what()<<"\n";return 1;}}
