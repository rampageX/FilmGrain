// SPDX-License-Identifier: MIT
#include "EchoComPtr.h"
#include <cassert>
#include <utility>
struct Mock {
    unsigned refs=1;
    unsigned AddRef(){return ++refs;}
    unsigned Release(){assert(refs);return --refs;}
};
static void create(Mock** out,Mock& m){assert(!*out);*out=&m;}
int main(){
    Mock a,b;
    {
        CComPtr<Mock> x,y;
        create(&x,a);create(&y,b);
        assert(x.p==&a&&y.p==&b&&a.refs==1&&b.refs==1);
        CComPtr<Mock> copy=x;assert(a.refs==2);
        copy=x;assert(a.refs==2);
        std::swap(x,y);assert(x.p==&b&&y.p==&a&&a.refs==2&&b.refs==1);
        copy=std::move(y);assert(!y&&copy.p==&a&&a.refs==1);
        copy.Release();assert(!copy&&a.refs==0);
    }
    assert(!a.refs&&!b.refs);
    return 0;
}
