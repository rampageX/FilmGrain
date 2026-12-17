"""P03-B2 queue/timeline model, not a D3D11 or NVENC hardware test."""
from fractions import Fraction
from itertools import product
import random

LIMIT=3
INPUT_POOL=6
OUTPUT_POOL=8

def simulate(src, dst, frames, reorder_delay=2):
    assert dst>src and frames>=1
    k=fences=last_release_fence=shared_releases=0
    input_held=[]
    pending=[]
    native=[]
    submitted=[]
    max_pending=max_held=0
    def read(i):
        nonlocal max_held
        assert len(input_held)<2
        slot=i%INPUT_POOL
        assert slot not in input_held
        input_held.append(slot)
        max_held=max(max_held,len(input_held))
    def flush():
        nonlocal fences
        if not pending:return
        fences+=1
        for slot,pts in pending:
            assert pts==len(submitted)
            submitted.append(pts)
            native.append(slot)
            assert len(native)<=OUTPUT_POOL
        pending.clear()
    def emit():
        nonlocal k,max_pending
        # Worst-case encoder completion lag before next acquisition.
        if len(pending)+len(native)==OUTPUT_POOL:
            assert len(native)>reorder_delay, 'ring cannot progress'
            native.pop(0)
        used=set(native)|{slot for slot,_ in pending}
        slot=next(i for i in range(OUTPUT_POOL) if i not in used)
        pending.append((slot,k));k+=1
        max_pending=max(max_pending,len(pending))
        if len(pending)==LIMIT:flush()
    def finish_pair():
        nonlocal last_release_fence, shared_releases
        flush()
        if input_held:
            assert fences>last_release_fence
            shared_releases+=len(input_held)
            input_held.clear()
            last_release_fence=fences
    read(0)
    for i in range(1,frames):
        read(i)
        start_k=k
        while k*src<i*dst:emit()
        assert k>start_k
        finish_pair()
    while k*src<frames*dst:emit()
    finish_pair()
    assert not pending and not input_held
    assert shared_releases==frames
    assert submitted==list(range(k))
    assert k==(frames*dst/src).__ceil__()
    assert max_pending<=LIMIT and max_held<=2
    return k,fences,max_pending,max_held

def main():
    rates=[Fraction(1),Fraction(24000,1001),Fraction(24),Fraction(25),Fraction(30000,1001),Fraction(30),Fraction(50),Fraction(60000,1001),Fraction(60),Fraction(120),Fraction(240)]
    cases=0
    for a,b,n,delay in product(rates,rates,[1,2,3,11,37,480],range(5)):
        if b>a:
            simulate(a,b,n,delay);cases+=1
    rng=random.Random(832448)
    for _ in range(1000):
        a=Fraction(rng.randint(1,120000),1001)
        b=Fraction(rng.randint(1,240000),1001)
        if 1<=a<b<=240:
            simulate(a,b,rng.randint(1,100),rng.randint(0,4));cases+=1
    k,fences,peak_out,peak_in=simulate(Fraction(24000,1001),Fraction(60),480)
    assert (k,fences,peak_out,peak_in)==(1202,480,3,2)
    print(f'PASS: {cases} CFR/ring cases; exact output PTS order, all input leases released; queue caps 3/2.')
    print(f'4K user baseline model: {k} outputs, {480+k} -> {fences} explicit wrapper fences, {(1-fences/(480+k))*100:.2f}% fewer calls. GPU time savings NOT measured.')
    print('Model assumes ability to complete a submitted slot when encoder reorder lag is <=4; actual driver performance/runtime pending.')

if __name__=='__main__':main()
