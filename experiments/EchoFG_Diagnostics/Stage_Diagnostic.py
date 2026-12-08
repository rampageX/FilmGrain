#!/usr/bin/env python3
# SPDX-License-Identifier: MIT
import argparse, subprocess, sys
from pathlib import Path
HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(HERE.parent/'EchoFG_GA'))
from Stage_EGM02 import blob, apply, append_prepare
HASHES={'EchoDropIn.cpp':'ee0da9dc6ca861cc463f00802e37dedd44d5cba8','upstream/EchoFlow.h':'dd0f1ac2b68a1aceef730ed29d4885d0cbd0e66f','upstream/EchoSynth11.cpp':'0de667a60d7b180c84dcc5bbd5d602183fb908f0','upstream/cs_echo_synth.hlsl':'7ad1febc34060f04cfa8cf711457ac79a17d72cd'}
def patches(header):
    return [
      ('int wmain(int argc,wchar_t** argv){try{',header+'\nint wmain(int argc,wchar_t** argv){try{'),
      ('if(argc!=7&&argc!=8)', 'if(argc!=7&&argc!=8&&argc!=10)'),
      (' LoadShaders(dir);', ''' egm::Capture capture{};uint64_t diagIndex=0;bool diagDone=false;
 if(argc==10){
  if(std::wstring(argv[7])!=L"--diagnostic")throw std::runtime_error("Unknown diagnostic option");
  std::wstring index=argv[9];
  if(index.empty()||index.find_first_not_of(L"0123456789")!=std::wstring::npos)throw std::runtime_error("Invalid output frame index");
  diagIndex=std::stoull(index);capture.dir=std::filesystem::absolute(argv[8]);
  if(std::filesystem::exists(capture.dir))throw std::runtime_error("Diagnostic directory already exists");
 }
 LoadShaders(dir);'''),
      ('    if(!synth.Make(c,a.s,b.s,flow.MotionView()', '''    const bool snap=argc==10&&j==diagIndex;
    if(snap){
     if(!std::filesystem::create_directory(capture.dir))throw std::runtime_error("Diagnostic directory creation failed");
     egm::texture(c,flow.Estimate(),capture.dir/L"estimate.rg16f");
     egm::texture(c,flow.Motion(),capture.dir/L"motion.rg16f");
     egm::texture(c,flow.DiagnosticDistrust(),capture.dir/L"distrust.u8");
     egm::file(capture.dir/L"previous.yuv",prev.data(),prev.size());
     egm::file(capture.dir/L"current.yuv",next.data(),next.size());
     egm::active=&capture;CEchoSynth11::s_passHook=egm::hook;
    }
    if(!synth.Make(c,a.s,b.s,flow.MotionView()'''),
      ('    bridge.download(c,g,out);writeFrame(out);++generated;', '''    CEchoSynth11::s_passHook=nullptr;egm::active=nullptr;
    bridge.download(c,g,out);
    if(snap){
     egm::file(capture.dir/L"output.yuv",out.data(),out.size());
     std::ostringstream meta;
     meta<<"frame="<<j<<"\\npair="<<pair<<"\\nt_num="<<rem<<"\\nt_den="<<dst<<"\\nwidth="<<w<<"\\nheight="<<h
         <<"\\nflow_width="<<flow.AnalysisWidth()<<"\\nflow_height="<<flow.AnalysisHeight()<<"\\nflow_scale="<<flow.AnalysisScale()
         <<"\\nsynth_width="<<(w+scale-1)/scale<<"\\nsynth_height="<<(h+scale-1)/scale<<"\\nsynth_scale="<<scale
         <<"\\ndepth="<<depth<<"\\nout_depth="<<outDepth<<"\\nencoding="<<enc<<"\\nfull="<<full<<"\\n";
     auto data=meta.str();egm::file(capture.dir/L"metadata.txt",data.data(),data.size());diagDone=true;
    }
    writeFrame(out);++generated;'''),
      (' if(fflush(stdout)!=0)', ' if(argc==10&&!diagDone)throw std::runtime_error("Diagnostic index was not a synthesized frame");\n if(fflush(stdout)!=0)')]
def main():
    p=argparse.ArgumentParser();p.add_argument('--repo',type=Path,required=True);p.add_argument('--out',type=Path,required=True);a=p.parse_args()
    subprocess.run([sys.executable,str(HERE.parent/'EchoFG_GA'/'Stage_EGM02.py'),'--repo',str(a.repo),'--out',str(a.out)],check=True)
    for mode in ('Raw','Fixed5'):
        d=a.out/mode
        for path,h in HASHES.items():
            if blob((d/path).read_bytes())!=h:raise ValueError('Diagnostic baseline mismatch: '+path)
        target=d/'EchoDropIn.cpp'
        target.write_bytes(apply(target.read_text(encoding='utf-8'),patches((HERE/'Diagnostic.h').read_text(encoding='utf-8'))).encode('utf-8'))
        p=d/'prepare.py'
        p.write_bytes(append_prepare(p.read_bytes(),[('EchoFlow.h',[('ID3D11Texture2D* Estimate() const { return m_motion.pTex; }','ID3D11Texture2D* Estimate() const { return m_motion.pTex; }\n\tID3D11Texture2D* DiagnosticDistrust() const { return m_distrust.pTex; }')])]))
    print('Staged diagnostic overlays; upstream and shader files unchanged.')
if __name__=='__main__':main()
