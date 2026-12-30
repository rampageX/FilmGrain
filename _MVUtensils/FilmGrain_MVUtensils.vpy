"""MVUtensils random-access file producer for vspipe (research boundary)."""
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
if not flag("source_cfr") or not flag("source_progressive"):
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
probe = flag("hwd_probe")
clip = core.bs.VideoSource(source=str(source.resolve()), cachemode=0 if probe else 1,
                           **({"hwdevice": hw, "hwfallback": False} if hw else {}))
if hw:
    clip.get_frame(0)
    print(f"[HWD] effective=BestSource/{hw}", file=sys.stderr, flush=True)
if probe:
    clip.set_output()
else:
    opts = Options.from_args(globals())
    if opts.diagnostic != "off":
        raise vs.Error("MVUtensils: diagnostic graphs are not encoding outputs")
    expected = Fraction(int(arg("source_num")), int(arg("source_den")))
    if Fraction(clip.fps_num, clip.fps_den) != expected:
        raise vs.Error("MVUtensils: decoded rate differs from verified source rate")
    target = Fraction(int(arg("target_num")), int(arg("target_den"))) if opts.interpolate else expected
    fmt = clip.format
    if fmt is None or fmt.color_family != vs.YUV or fmt.sample_type != vs.INTEGER or (fmt.subsampling_w, fmt.subsampling_h) != (1, 1):
        raise vs.Error("MVUtensils: current Y4M research transport requires planar integer 4:2:0")
    out = build_graph(clip, opts, target)
    # No implicit conversion: transport and source signaling are qualified
    # separately for the FGS muxer, including full-range PQ/HLG and P12.
    print(f"[MVUtensils] {fmt.name} {expected} -> {target}; {clip.num_frames} -> {out.num_frames}; "
          f"degrain={opts.denoise_radius} stabilize={opts.stabilize} blur={opts.blur:g}",
          file=sys.stderr, flush=True)
    out.set_output()
