"""MVUtensils random-access file producer for vspipe."""
from fractions import Fraction
from pathlib import Path
import sys
import vapoursynth as vs

sys.path.insert(0, str(Path(__file__).resolve().parent))
from FGS_MVUtensils import Options, build_graph

core = vs.core


def arg(name, default=None):
    value = globals().get(name, default)
    if value is None:
        raise vs.Error(f"MVUtensils: missing argument {name}")
    return str(value)


def flag(name, default="0"):
    value = arg(name, default).lower()
    if value not in ("1", "0", "true", "false"):
        raise vs.Error(f"MVUtensils: invalid boolean {name}")
    return value in ("1", "true")


source = Path(arg("input"))
if not source.is_file():
    raise vs.Error(f"MVUtensils: input file not found: {source}")
# The host must positively establish CFR and progressive input; BestSource's
# nominal rate alone is not sufficient to prove source timestamp semantics.
probe = flag("hwd_probe")
verify = flag("verify_clock")
if not probe and (not (verify or flag("source_cfr")) or not flag("source_progressive")):
    raise vs.Error("MVUtensils: CFR progressive input must be verified by host")
if flag("hdr_sdr_pipe"):
    raise vs.Error("MVUtensils: use a random-access HDR-to-SDR intermediate")
if "plugin_path" in globals():
    plugin = Path(arg("plugin_path"))
    if not plugin.is_file():
        raise vs.Error(f"MVUtensils: plugin not found: {plugin}")
    core.std.LoadPlugin(str(plugin.resolve()))
if not hasattr(core, "mvu"):
    raise vs.Error("MVUtensils: native plugin unavailable")

hw = arg("hwdevice", "")
if hw not in ("", "cuda", "d3d11va"):
    raise vs.Error("MVUtensils: unsupported hardware decoder")
decoded = core.bs.VideoSource(source=str(source.resolve()), cachemode=0 if probe else 1,
                              exporttimestamps=verify and not probe,
                              **({"hwdevice": hw, "hwfallback": False} if hw else {}))
clip = decoded["clip"] if verify and not probe else decoded
if hw:
    clip.get_frame(0)
    print(f"[HWD] effective=BestSource/{hw}", file=sys.stderr, flush=True)
if probe:
    clip.set_output()
else:
    opts = Options.from_args(globals())
    expected = Fraction(int(arg("source_num")), int(arg("source_den")))
    if verify:
        pts = decoded["timestamps"]
        tb_num = decoded["timebasenum"]
        tb_den = decoded["timebaseden"]
        # VapourSynth returns a scalar for a one-element property.
        if isinstance(pts, int):
            pts = [pts]
        if len(pts) != clip.num_frames or not pts or tb_num <= 0 or tb_den <= 0:
            raise vs.Error("MVUtensils: missing exact BestSource source clock")
        scale = tb_num * expected.numerator
        step = tb_den * expected.denominator
        origin = pts[0]
        last = None
        for n, value in enumerate(pts):
            if value == -(1 << 63) or (last is not None and value <= last) or abs((value-origin)*scale-n*step) > scale:
                raise vs.Error(f"MVUtensils: VFR or invalid source PTS at frame {n}; no silent CFR conversion")
            last = value
        print(f"[MVUtensils source clock] frames={len(pts)} rate={expected} first_pts={origin} timebase={tb_num}/{tb_den}", file=sys.stderr, flush=True)
        if Fraction(clip.fps_num, clip.fps_den) != expected:
            clip = core.std.AssumeFPS(clip, fpsnum=expected.numerator, fpsden=expected.denominator)
    elif Fraction(clip.fps_num, clip.fps_den) != expected:
        raise vs.Error("MVUtensils: decoded rate differs from verified source rate")
    target = Fraction(int(arg("target_num")), int(arg("target_den"))) if opts.interpolate and opts.diagnostic == "off" else expected
    fmt = clip.format
    if fmt is None or fmt.color_family not in (vs.YUV, vs.GRAY) or fmt.sample_type != vs.INTEGER:
        raise vs.Error("MVUtensils: FGS file transport requires planar integer YUV or GRAY")
    def check_fields(n, f):
        if f.props.get("_FieldBased", 0) in (1, 2):
            raise vs.Error(f"MVUtensils: interlaced frame {n} cannot enter progressive motion analysis")
        return f
    clip = core.std.ModifyFrame(clip, clips=clip, selector=check_fields)
    if opts.diagnostic != "off" and clip.get_frame(0).props.get("_Transfer", 2) in (16, 18):
        raise vs.Error("MVUtensils: diagnostic video requires SDR source")
    out = build_graph(clip, opts, target)
    if opts.diagnostic == "scene":
        out = core.text.FrameProps(out, props=["_SceneChangePrev", "_SceneChangeNext"])
    # FGS encoders accept P8/P10 Y4M, never implicitly reinterpret higher-depth
    # samples. Preserve native depth unless the host requests the explicit transport.
    depth = arg("transport_depth", "")
    if depth:
        if depth not in ("8", "10"):
            raise vs.Error("MVUtensils: unsupported FGS transport depth")
        output_format = vs.YUV420P10 if depth == "10" else vs.YUV420P8
        if out.format.id != output_format:
            if out.format.color_family == vs.GRAY:
                if opts.diagnostic not in ("motion", "sad", "occlusion"):
                    raise vs.Error("MVUtensils: GRAY-to-YUV transport is not yet qualified")
                # Plugin masks are full-range grayscale. Explicit SDR limited
                # luma and neutral chroma, never reinterpret HDR source props.
                mask_fmt = vs.GRAY10 if depth == "10" else vs.GRAY8
                out = core.resize.Point(out, format=mask_fmt, range_in_s="full", range_s="limited")
                neutral = core.std.BlankClip(out, color=[128 << (int(depth)-8)])
                out = core.std.ShufflePlanes([out, neutral, neutral], [0, 0, 0], vs.YUV)
                out = core.std.SetFrameProps(out, _Matrix=1, _Transfer=1, _Primaries=1, _Range=1, _FieldBased=0)
            resize = core.resize.Point if (out.format.subsampling_w, out.format.subsampling_h) == (1, 1) else core.resize.Bicubic
            out = resize(out, format=output_format, dither_type="none")
    # No implicit conversion: transport and source signaling are qualified
    # separately for the FGS muxer, including full-range PQ/HLG and P12.
    print(f"[MVUtensils] {fmt.name} {expected} -> {target}; {clip.num_frames} -> {out.num_frames}; "
          f"method={opts.method} degrain={opts.denoise_radius} stabilize={opts.stabilize} blur={opts.blur:g} diagnostic={opts.diagnostic}",
          file=sys.stderr, flush=True)
    out.set_output()
