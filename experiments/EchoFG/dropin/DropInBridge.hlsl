// SPDX-License-Identifier: MIT
// Experimental planar 4:2:0 limited-range BT.709 / BT.2020 NCL.
// P10 is little-endian, low 10 bits, not P010. Chroma siting: left / vertical center.
cbuffer Params : register(b0) { uint W,H,Depth,Encoding; uint FullRange,OutDepth,Centered,Pad; };
ByteAddressBuffer rawIn : register(t0);
Texture2D<float4> rgbIn : register(t1);
RWTexture2D<float4> rgbOut : register(u0);
RWByteAddressBuffer rawOut : register(u1);
uint readCode(uint i) {
    uint b=i*(Depth>8?2:1);
    return (rawIn.Load(b&~3u) >> ((b&3u)*8)) & ((1u<<Depth)-1u);
}
float sampleC(uint plane, int x, int y) {
    x=clamp(x,0,int(W/2)-1); y=clamp(y,0,int(H/2)-1);
    return float(readCode(W*H+plane*(W*H/4)+y*(W/2)+x));
}
float chroma(uint plane,uint2 p) {
    float2 q=float2((float(p.x)-(Centered?0.5:0.0))*0.5,(float(p.y)-0.5)*0.5);
    int2 i=int2(floor(q)); float2 f=frac(q);
    return lerp(lerp(sampleC(plane,i.x,i.y),sampleC(plane,i.x+1,i.y),f.x),
                lerp(sampleC(plane,i.x,i.y+1),sampleC(plane,i.x+1,i.y+1),f.x),f.y);
}
float2 coeff(){ return Encoding>=2?float2(0.2627,0.0593):float2(0.2126,0.0722); }
[numthreads(16,16,1)]
void ToRgb(uint3 id:SV_DispatchThreadID) {
    if(id.x>=W||id.y>=H)return;
    float k=float(1u<<(Depth-8));float mx=float((1u<<Depth)-1u);
    float y=(float(readCode(id.y*W+id.x))-(FullRange?0:16*k))/(FullRange?mx:219*k);
    float cb=(chroma(0,id.xy)-128*k)/(FullRange?mx:224*k),cr=(chroma(1,id.xy)-128*k)/(FullRange?mx:224*k);
    float2 c=coeff(); float r=y+2*(1-c.x)*cr,b=y+2*(1-c.y)*cb;
    float g=(y-c.x*r-c.y*b)/(1-c.x-c.y);
    rgbOut[id.xy]=float4(saturate(float3(r,g,b)),1);
}
float3 yuvAt(int x,int y) {
    x=clamp(x,0,int(W)-1);y=clamp(y,0,int(H)-1);
    float3 c=rgbIn.Load(int3(x,y,0)).rgb;float2 k=coeff();
    float l=dot(c,float3(k.x,1-k.x-k.y,k.y));
    return float3(l,(c.b-l)/(2*(1-k.y)),(c.r-l)/(2*(1-k.x)));
}
uint encode(uint i){
    uint l=W*H, c=l/4;
    float k=float(1u<<(OutDepth-8)),mx=float((1u<<OutDepth)-1u);
    if(i<l) return uint(round(clamp((FullRange?0:16*k)+(FullRange?mx:219*k)*yuvAt(i%W,i/W).x,FullRange?0:16*k,FullRange?mx:235*k)));
    uint j=(i-l)%c, plane=(i-l)/c;
    int x=int((j%(W/2))*2),y=int((j/(W/2))*2);
    // Left-sited horizontal 1:2:1 low-pass, vertical center averaging.
    float3 a=(yuvAt(x-1,y)+2*yuvAt(x,y)+yuvAt(x+1,y)+
              yuvAt(x-1,y+1)+2*yuvAt(x,y+1)+yuvAt(x+1,y+1))/8;
    if(Centered) a=(yuvAt(x,y)+yuvAt(x+1,y)+yuvAt(x,y+1)+yuvAt(x+1,y+1))/4;
    return uint(round(clamp(128*k+(FullRange?mx:224*k)*(plane==0?a.y:a.z),FullRange?0:16*k,FullRange?mx:240*k)));
}
[numthreads(256,1,1)]
void ToYuv(uint3 id:SV_DispatchThreadID) {
    uint words=(W*H*3/2)*(OutDepth>8?2:1)/4;
    uint j=id.x+id.y*65536u*256u;
    if(j>=words)return;
    uint per=OutDepth>8?2:4,packed=0;
    [unroll] for(uint s=0;s<4;s++) if(s<per) packed|=encode(j*per+s)<<(s*(OutDepth>8?16:8));
    rawOut.Store(j*4,packed);
}
