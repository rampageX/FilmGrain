// SPDX-License-Identifier: MIT
// The existing blocking GPU readback follows each generated picture. Query
// results are read after it, and never used to select a different engine.
struct GpuTiming {
 CComPtr<ID3D11Query> disjoint,first,middle,last;
 uint64_t valid=0,invalid=0;double motionMs=0,synthMs=0;
 explicit GpuTiming(ID3D11Device* d){
  D3D11_QUERY_DESC q{D3D11_QUERY_TIMESTAMP_DISJOINT,0};
  if(FAILED(d->CreateQuery(&q,&disjoint)))throw std::runtime_error("GPU timing disjoint query");
  q.Query=D3D11_QUERY_TIMESTAMP;
  if(FAILED(d->CreateQuery(&q,&first))||FAILED(d->CreateQuery(&q,&middle))||FAILED(d->CreateQuery(&q,&last)))throw std::runtime_error("GPU timestamp queries");
 }
 void begin(ID3D11DeviceContext* c){c->Begin(disjoint);c->End(first);}
 void motionEnd(ID3D11DeviceContext* c){c->End(middle);}
 void end(ID3D11DeviceContext* c){c->End(last);c->End(disjoint);}
 void collect(ID3D11DeviceContext* c){
  D3D11_QUERY_DATA_TIMESTAMP_DISJOINT freq{};UINT64 a=0,b=0,z=0;
  // Download has already waited on a later GPU operation. Do not fabricate timing
  // if a driver still has pending/disjoint results.
  if(c->GetData(disjoint,&freq,sizeof(freq),D3D11_ASYNC_GETDATA_DONOTFLUSH)!=S_OK||freq.Disjoint||!freq.Frequency||
     c->GetData(first,&a,sizeof(a),D3D11_ASYNC_GETDATA_DONOTFLUSH)!=S_OK||
     c->GetData(middle,&b,sizeof(b),D3D11_ASYNC_GETDATA_DONOTFLUSH)!=S_OK||
     c->GetData(last,&z,sizeof(z),D3D11_ASYNC_GETDATA_DONOTFLUSH)!=S_OK||a>b||b>z){++invalid;return;}
  ++valid;motionMs+=1000.0*double(b-a)/double(freq.Frequency);synthMs+=1000.0*double(z-b)/double(freq.Frequency);
 }
 void report(){std::cerr<<"ECHO_GPU_TIMING valid="<<valid<<" invalid="<<invalid<<" motion_ms_total="<<motionMs<<" synth_ms_total="<<synthMs<<"\\n";}
};
