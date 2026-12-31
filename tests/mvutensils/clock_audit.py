"""Exact integer clock math only. Real native graph/host tests are separate."""
from fractions import Fraction
from pathlib import Path
import sys
import types

try:
    import vapoursynth
except ImportError:
    # SourceClock does not need a native runtime; do not mock any filters.
    sys.modules["vapoursynth"] = types.ModuleType("vapoursynth")
sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "_MVUtensils"))
from FGS_MVUtensils import SourceClock


def ticks(rate, timebase, count, origin=0):
    return [origin+round(Fraction(n,1)/rate/timebase) for n in range(count)]


def main():
    film = Fraction(24000,1001)
    ms = Fraction(1,1000)
    raw = ticks(film,ms,1453,167)
    assert SourceClock.from_pts(raw, ms, film).regular
    tail = raw[:1450]+[p+42 for p in raw[1450:]]
    assert not SourceClock.from_pts(tail, ms, film).regular
    assert SourceClock.from_pts(tail[:1443], ms, film).regular
    assert SourceClock.from_pts(ticks(Fraction(752,25),Fraction(1,90000),1504),Fraction(1,90000),Fraction(752,25)).regular
    tb=Fraction(1,12800)
    raw=ticks(Fraction(50),tb,1504)
    assert SourceClock.from_pts(raw,tb,Fraction(50)).regular
    tail=raw[:1501]+[p+3*256 for p in raw[1501:]]
    clock=SourceClock.from_pts(tail,tb,Fraction(50))
    assert not clock.regular
    assert clock.sample(3002,Fraction(100),True)==(1500,64)
    assert clock.fallback_count(Fraction(50),Fraction(100))==3014
    # Cause of former failure demonstrated with actual stream copy: a four-
    # frame interval between the final two presentation timestamps.
    assert clock.sample(3002,Fraction(100),False)==(1500,0)
    raw[1501]=-(1<<63)
    repaired=SourceClock.from_pts(raw,tb,Fraction(50))
    assert repaired.regular and repaired.inferred==1 and repaired.ticks[1501]==1501*256
    clock=SourceClock.from_pts([0,40,100,140,220],ms,Fraction(25))
    assert not clock.regular
    assert [clock.sample(n,Fraction(100),True) for n in (0,4,5,7,10,14,22,25)] == [(0,0),(1,0),(1,43),(1,128),(2,0),(3,0),(4,0),(4,0)]
    assert clock.fallback_count(Fraction(25),Fraction(100))==26
    ordered=SourceClock.from_pts([0,40,120,80,160,160],ms,Fraction(25))
    assert ordered.order==(0,1,3,2,5)
    assert ordered.ticks==(0,40,80,120,160)
    for bad in ([0,40,-(1<<63),150],[40,0,120],[-(1<<63),40]):
        try:
            SourceClock.from_pts(bad,ms,Fraction(25))
        except ValueError:
            pass
        else:
            raise AssertionError(bad)
    print("PASS exact CFR 23.976/50/30.080, CFR tail, VFR phases, missing/reordered/duplicate PTS")


if __name__=="__main__":
    main()
