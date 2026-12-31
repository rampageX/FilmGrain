"""Real plugin smoke and frame contract; no mocked motion implementation."""
import hashlib
import sys
from dataclasses import replace
from fractions import Fraction
from pathlib import Path
import vapoursynth as vs

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "_MVUtensils"))
from FGS_MVUtensils import Options, MotionGraph, SourceClock, build_graph, order_source, scheduled_graph

core = vs.core
plugin = Path(__file__).resolve().parents[2] / "_MVUtensils" / "Plugins" / "mvutensils.dll"
if not hasattr(core, "mvu") and plugin.is_file():
    core.std.LoadPlugin(str(plugin))
core.num_threads = 2
core.max_cache_size = 256


def source(fmt, depth, length=12):
    clips = []
    # A moving textured patch with a separate hard cut and a non-black border.
    scale = 1 << (depth - 8)
    for i in range(length):
        c = 30 if i < 7 else 180
        patch = core.std.BlankClip(width=32, height=24, length=1, format=fmt,
                                   color=[c * scale, 128 * scale, 128 * scale],
                                   fpsnum=24000, fpsden=1001)
        stripe = core.std.BlankClip(patch, width=16, height=24,
                                    color=[(c + 18) * scale, 128 * scale, 128 * scale])
        patch = core.std.StackHorizontal([patch, stripe])
        x = 8 + 2 * i
        frame = core.std.AddBorders(patch, left=x, right=128 - 48 - x, top=20, bottom=52,
                                    color=[75 * scale, 128 * scale, 128 * scale])
        clips.append(frame)
    return core.std.SetFrameProps(core.std.Splice(clips), _Matrix=9 if depth > 8 else 1,
                                  _Primaries=9 if depth > 8 else 1,
                                  _Transfer=16 if depth > 8 else 1,
                                  _Range=0, _FieldBased=0)


def frames(clip, select=None):
    hashes = []
    for n in (range(clip.num_frames) if select is None else select):
        with clip.get_frame(n) as f:
            hashes.append(hashlib.sha256(bytes(f[0])).hexdigest())
            assert f.width == clip.width and f.height == clip.height
    return hashes


def contract(name, src, opts, target, expected_frames, expected_depth=None):
    out = build_graph(src, opts, target)
    assert (out.width, out.height) == (src.width, src.height), name
    assert out.num_frames == expected_frames, (name, out.num_frames, expected_frames)
    expected = target if opts.interpolate and opts.diagnostic == "off" else Fraction(src.fps_num, src.fps_den)
    assert Fraction(out.fps_num, out.fps_den) == expected, name
    if expected_depth is not None:
        assert out.format.bits_per_sample == expected_depth, name
    else:
        assert out.format == src.format, name
    hashes = frames(out)
    with out.get_frame(0) as f:
        if opts.diagnostic == "off":
            assert f.props["_Transfer"] == (16 if src.format.bits_per_sample > 8 else 1), name
    print("PASS", name, out.num_frames, str(out.format.name), hashes[0][:12])
    return out, hashes


def main():
    assert Options.from_args({"mvu_interpolate": "false", "mvu_denoise_radius": "2"}).denoise_radius == 2
    for invalid in ({"mvu_pel": "3"}, {"mvu_blur": "nan"}, {"mvu_stabilize": "bad"}):
        try:
            Options.from_args(invalid)
        except ValueError:
            pass
        else:
            raise AssertionError(invalid)
    assert core.mvu.Super
    rate = Fraction(48000, 1001)
    native = Options(interpolate=False)
    for fmt, depth in ((vs.YUV420P8, 8), (vs.YUV420P10, 10), (vs.YUV420P12, 12)):
        src = source(fmt, depth)
        original = frames(src)
        _, hashes = contract(f"P{depth} identity", src, native, None, 12)
        assert hashes == original
        out, hashes = contract(f"P{depth} interpolate", src, Options(analysis8=depth > 8), rate, 24)
        assert hashes[::2] == original
        flow, flow_hashes = contract(f"P{depth} FlowInter", src, Options(method="flowinter"), rate, 24)
        assert flow_hashes[::2] == original
        with flow.get_frame(1) as f:
            assert Fraction(f.props["_DurationNum"], f.props["_DurationDen"]) == 1 / rate
        with out.get_frame(1) as f:
            assert Fraction(f.props["_DurationNum"], f.props["_DurationDen"]) == 1 / rate
        contract(f"P{depth} denoise", src, replace(native, denoise_radius=1, analysis8=depth>8), None, 12)
        contract(f"P{depth} blur", src, replace(native, blur=50), None, 12)
        contract(f"P{depth} stabilization estimate", src, replace(native, stabilize="estimate"), None, 12)
        contract(f"P{depth} stabilization vectors", src, replace(native, stabilize="vectors"), None, 12)
        contract(f"P{depth} combined", src, Options(denoise_radius=1, stabilize="vectors", blur=30, refine=True), rate, 24)
    # A real variable clock with exact grid anchors and sub-frame phases.
    src = source(vs.YUV420P8, 8)
    nominal = Fraction(24000, 1001)
    target = Fraction(100)
    stamps = [0, 40, 100, 130, 170, 215, 260, 300, 350, 400, 435, 480]
    clock = SourceClock.from_pts(stamps, Fraction(1, 1000), nominal)
    assert not clock.regular and clock.order is None
    original = frames(src)
    motion = MotionGraph(src, Options())
    fixed = core.mvu.FlowInter(src, motion.render_super, motion.vectors(), time=100*43/256,
                               ml=100, blend=False, thscd1=400, thscd2=51)
    reference = frames(fixed, [1])[0]
    for method in ("flowfps", "flowinter"):
        graph = scheduled_graph(src, Options(method=method), target, clock, 52)
        assert graph.num_frames == 52 and Fraction(graph.fps_num, graph.fps_den) == target
        hashes = frames(graph)
        for i, t in enumerate(stamps):
            if t % 10 == 0:
                assert hashes[t//10] == original[i], (method, i)
        assert hashes[-1] == original[-1]
        with graph.get_frame(5) as f:
            assert Fraction(f.props["_DurationNum"], f.props["_DurationDen"]) == 1/target
        # 5th output lies 1/6 into source interval #1; compare the actual
        # native synthesis, not just frame count or an endpoint duplicate.
        assert clock.sample(5, target, True) == (1, 43)
        assert hashes[5] == reference, method
        print("PASS PTS-scheduled", method)
    held = scheduled_graph(src, native, target, clock, 52)
    assert frames(held) == [original[clock.sample(n, target, False)[0]] for n in range(52)]
    for opts in (replace(native, denoise_radius=1, stabilize="vectors", blur=30),
                 replace(native, diagnostic="occlusion")):
        graph = scheduled_graph(src, opts, nominal, clock, 13)
        assert graph.num_frames == 13 and len(frames(graph)) == 13
    disordered = SourceClock.from_pts([0, 40, 80, 120, 160, 200, 240, 280, 360, 320, 400, 400],
                                      Fraction(1,1000), Fraction(25))
    assert disordered.order == (0,1,2,3,4,5,6,7,9,8,11)
    assert frames(order_source(src, disordered, nominal)) == [original[i] for i in disordered.order]
    for mode in ("motion", "sad", "occlusion", "compensate", "flow", "scene", "global"):
        contract(mode, src, replace(native, diagnostic=mode), None, 12, 8 if mode in ("motion", "sad", "occlusion") else None)
    try:
        build_graph(src, Options(method="flowinter"), Fraction(60000,1001))
    except ValueError:
        pass
    else:
        raise AssertionError("fractional FlowInter must fail")
    print("PASS real MVUtensils graph audit")


if __name__ == "__main__":
    main()
