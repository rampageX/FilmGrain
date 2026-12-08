// SPDX-License-Identifier: MIT
// EGM02-A1 independent experiment, inserted into the existing Down pass.
// Only analysis luma is filtered; the original RGB inputs never enter this UAV.
groupshared float gaTile[144];
float GAAt(int2 p) { return gaTile[p.y * 12 + p.x]; }
float GA3(int2 p) {
    return (GAAt(p+int2(-1,-1))+2*GAAt(p+int2(0,-1))+GAAt(p+int2(1,-1))
        +2*GAAt(p+int2(-1,0))+4*GAAt(p)+2*GAAt(p+int2(1,0))
        +GAAt(p+int2(-1,1))+2*GAAt(p+int2(0,1))+GAAt(p+int2(1,1))) / 16.0;
}
float GAWeight(int i) { return i == 0 ? 6.0 : abs(i) == 1 ? 4.0 : 1.0; }
void GAFilter(uint3 id, uint3 group, uint lane) {
    // All lanes (including outside the output bounds) must reach the barrier.
    int2 origin = int2(group.xy)*8-2;
    for (uint i=lane; i<144; i+=64) {
        int2 p=clamp(origin+int2(i%12,i/12),int2(0,0),int2(grid)-1);
        gaTile[i]=tSrc.Load(int3(p,0));
    }
    GroupMemoryBarrierWithGroupSync();
    if (any(id.xy>=size)) return;
    int2 p=int2(id.xy%8)+2;
    float raw=GAAt(p);
    float smooth=0;
    [unroll] for (int y=-2;y<=2;++y) {
        [unroll] for (int x=-2;x<=2;++x) smooth+=GAWeight(x)*GAWeight(y)*GAAt(p+int2(x,y));
    }
    smooth/=256.0;
    if (flags==1u) { uDst[id.xy]=smooth; return; }
    float s[9]; float residual=0;
    [unroll] for (int j=0;j<3;++j) {
        [unroll] for (int i=0;i<3;++i) {
            int2 q=p+int2(i-1,j-1); int k=j*3+i;
            s[k]=GA3(q); residual+=abs(GAAt(q)-s[k]);
        }
    }
    float noise=residual*(1.253314137/9.0);
    float grad=0;
    [unroll] for (int r=0;r<3;++r) {
        [unroll] for (int c=0;c<2;++c) {
            grad=max(grad,abs(s[r*3+c+1]-s[r*3+c]));
            grad=max(grad,abs(s[(c+1)*3+r]-s[c*3+r]));
        }
    }
    float keep=noise<0.004 ? 1.0 : saturate((grad-1.5*noise)/max(2.0*noise,1e-6));
    uDst[id.xy]=lerp(smooth,raw,keep);
}
