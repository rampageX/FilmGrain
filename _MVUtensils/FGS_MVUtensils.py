"""Independent MVUtensils graph for the FGS interpolation module.

No SVP plugin or FGS encoder is imported here. The graph can be exercised
with synthetic clips before connecting it to the existing video pipe.
"""
from dataclasses import dataclass, fields
from fractions import Fraction
import math
import vapoursynth as vs


@dataclass(frozen=True)
class Options:
    interpolate: bool = True
    method: str = "flowfps"
    block: int = 8
    overlap: int = 4
    pel: int = 2
    search: int = 2
    searchparam: int = 2
    mvlambda: int = 1000
    chroma: bool = True
    satd: bool = False
    refine: bool = False
    refine_sad: int = 200
    analysis8: bool = False
    scene_sad: int = 400
    scene_percent: float = 51.0
    extra_mask: bool = True
    mask_scale: float = 100.0
    scene_blend: bool = False
    denoise_radius: int = 0
    denoise_luma: int = 400
    denoise_chroma: int = 400
    denoise_far_luma: int = 400
    denoise_far_chroma: int = 400
    # 0 means unlimited; positive values are 8-bit-equivalent sample units.
    denoise_limit: float = 0.0
    stabilize: str = "off"  # off, estimate, vectors
    stab_cutoff: float = 1.0
    stab_damping: float = 0.9
    stab_zoom: bool = True
    stab_zoommax: float = 1.05
    stab_rotation: float = 1.0
    stab_dx: float = 60.0
    stab_dy: float = 30.0
    blur: float = 0.0
    blur_precision: int = 1
    # Explicitly selected diagnostic output replaces normal video.
    diagnostic: str = "off"
    diagnostic_time: float = 100.0
    diagnostic_offset: float = 1.0

    @classmethod
    def from_args(cls, args):
        values = {}
        for field in fields(cls):
            key = "mvu_" + field.name
            if key not in args:
                continue
            raw = str(args[key]).strip()
            kind = type(field.default)
            if kind is bool:
                if raw.lower() not in ("true", "false", "0", "1"):
                    raise ValueError(f"{key}: expected true/false or 1/0")
                values[field.name] = raw.lower() in ("true", "1")
            else:
                values[field.name] = kind(raw)
        return cls(**values).validate()

    def validate(self):
        if self.block not in (4, 8, 16, 32, 64) or self.overlap < 0 or self.overlap > self.block // 2:
            raise ValueError("MVUtensils: invalid block or overlap")
        if self.pel not in (1, 2, 4):
            raise ValueError("MVUtensils: invalid pel")
        ranges = {
            "refine_sad": (0, 1000000), "search": (0, 5), "searchparam": (1, 64), "mvlambda": (0, 1000000),
            "scene_sad": (0, 1000000), "scene_percent": (0, 100),
            "mask_scale": (0.01, 1000000), "denoise_radius": (0, 25),
            "denoise_luma": (0, 1000000), "denoise_chroma": (0, 1000000),
            "denoise_far_luma": (0, 1000000), "denoise_far_chroma": (0, 1000000),
            "denoise_limit": (0, 255), "stab_cutoff": (0.01, 100),
            "stab_damping": (0.01, 10), "stab_zoommax": (1, 2),
            "stab_rotation": (0, 180), "stab_dx": (0, 10000), "stab_dy": (0, 10000),
            "blur": (0, 200), "blur_precision": (1, 64),
            "diagnostic_time": (0, 100), "diagnostic_offset": (-10, 10),
        }
        for key, (lo, hi) in ranges.items():
            value = getattr(self, key)
            if not math.isfinite(value) or not lo <= value <= hi:
                raise ValueError(f"MVUtensils: {key} outside {lo}..{hi}")
        if self.stabilize not in ("off", "estimate", "vectors"):
            raise ValueError("MVUtensils: invalid stabilization mode")
        if self.method not in ("flowfps", "flowinter"):
            raise ValueError("MVUtensils: invalid synthesis method")
        if self.diagnostic not in ("off", "motion", "sad", "occlusion", "compensate", "flow", "scene", "global"):
            raise ValueError("MVUtensils: invalid diagnostic")
        return self


def check_clip(clip, options):
    fmt = clip.format
    if fmt is None or fmt.color_family not in (vs.GRAY, vs.YUV) or clip.width <= 0 or clip.height <= 0:
        raise ValueError("MVUtensils requires constant-format GRAY/YUV input")
    if not ((fmt.sample_type == vs.INTEGER and 8 <= fmt.bits_per_sample <= 16)
            or (fmt.sample_type == vs.FLOAT and fmt.bits_per_sample == 32)):
        raise ValueError("MVUtensils requires 8-16-bit integer or 32-bit float")
    if clip.fps_num <= 0 or clip.fps_den <= 0:
        raise ValueError("MVUtensils requires a known source frame rate")
    for subsampling in (fmt.subsampling_w, fmt.subsampling_h):
        if options.overlap % (1 << subsampling) or options.block % (1 << subsampling):
            raise ValueError("MVUtensils: block and overlap must match chroma subsampling")


class MotionGraph:
    def __init__(self, clip, options):
        self.clip = clip
        self.options = options
        self.mvu = vs.core.mvu
        self.super_args = dict(blksize=options.block, overlap=options.overlap, pel=options.pel)
        self.analysis_clip = clip
        if options.analysis8 and clip.format.bits_per_sample != 8:
            fmt = vs.core.query_video_format(clip.format.color_family, vs.INTEGER, 8,
                                              clip.format.subsampling_w, clip.format.subsampling_h)
            self.analysis_clip = vs.core.resize.Point(clip, format=fmt.id, dither_type="none")
        self.analysis_super = self.mvu.Super(self.analysis_clip, **self.super_args)
        self._render_super = None

    @property
    def render_super(self):
        if self._render_super is None:
            self._render_super = (self.analysis_super if self.analysis_clip is self.clip else
                                  self.mvu.Super(self.clip, onelevel=True, **self.super_args))
        return self._render_super

    def vectors(self, radius=1):
        o = self.options
        vectors = self.mvu.AnalyseMany(self.analysis_super, radius=radius, search=o.search,
                                    searchparam=o.searchparam, mvlambda=o.mvlambda,
                                    chroma=o.chroma and self.clip.format.color_family == vs.YUV,
                                    satd=o.satd)
        if o.refine:
            vectors = self.mvu.Recalculate(self.analysis_super, vectors, thsad=o.refine_sad,
                                           search=o.search, searchparam=o.searchparam, mvlambda=o.mvlambda,
                                           chroma=o.chroma and self.clip.format.color_family == vs.YUV, satd=o.satd)
        return vectors


def build_graph(clip, options=Options(), target=None):
    """Build restoration then interpolation; rebuild motion after pixel transforms.

    The native plugin's CFR/format capability is tested here; host PTS and
    signaling qualification belong to the FGS producer/mux boundary.
    """
    o = options.validate()
    check_clip(clip, o)
    mvu = vs.core.mvu
    sc = dict(thscd1=o.scene_sad, thscd2=o.scene_percent)

    if o.denoise_radius:
        g = MotionGraph(clip, o)
        limit = float("inf")
        if o.denoise_limit:
            limit = o.denoise_limit / 255 if clip.format.sample_type == vs.FLOAT else (
                o.denoise_limit * (1 << (clip.format.bits_per_sample - 8)))
        clip = mvu.Degrain(clip, g.render_super, g.vectors(o.denoise_radius),
                           thsad=[o.denoise_luma, o.denoise_chroma],
                           thsad2=[o.denoise_far_luma, o.denoise_far_chroma],
                           limit=[limit, limit], **sc)

    if o.stabilize != "off":
        if o.stabilize == "estimate":
            data = mvu.DepanEstimate(clip)
        else:
            g = MotionGraph(clip, o)
            data = mvu.DepanAnalyse(clip, g.vectors()[0], **sc)
        # Estimate is pan-only; vector analysis also estimates zoom/rotation.
        clip = mvu.DepanStabilise(clip, data, cutoff=o.stab_cutoff, damping=o.stab_damping,
                                  addzoom=o.stab_zoom, zoommax=o.stab_zoommax,
                                  rotmax=o.stab_rotation, dxmax=o.stab_dx, dymax=o.stab_dy)

    if o.blur:
        g = MotionGraph(clip, o)
        clip = mvu.FlowBlur(clip, g.render_super, g.vectors(), blur=o.blur,
                            prec=o.blur_precision, **sc)

    if o.diagnostic != "off":
        if o.diagnostic == "global":
            data = mvu.DepanEstimate(clip)
            return mvu.DepanCompensate(clip, data, offset=o.diagnostic_offset)
        g = MotionGraph(clip, o)
        vectors = g.vectors()
        vector = vectors[0]
        if o.diagnostic == "motion":
            return mvu.VectorLengthMask(vector, ml=o.mask_scale, **sc)
        if o.diagnostic == "sad":
            return mvu.SADMask(vector, ml=o.mask_scale, time=o.diagnostic_time, **sc)
        if o.diagnostic == "occlusion":
            return mvu.OcclusionMask(vector, ml=o.mask_scale, time=o.diagnostic_time, **sc)
        if o.diagnostic == "compensate":
            return mvu.Compensate(clip, g.render_super, vector, time=o.diagnostic_time, **sc)
        if o.diagnostic == "flow":
            return mvu.Flow(clip, g.render_super, vector, time=o.diagnostic_time, **sc)
        return mvu.SCDetection(mvu.SCDetection(clip, vector, **sc), vectors[1], **sc)

    if o.interpolate:
        if target is None:
            target = Fraction(clip.fps_num * 2, clip.fps_den)
        target = Fraction(target)
        if target <= 0:
            raise ValueError("MVUtensils: target rate must be positive")
        if target != Fraction(clip.fps_num, clip.fps_den):
            g = MotionGraph(clip, o)
            vectors = g.vectors()
            if o.method == "flowinter":
                factor = target / Fraction(clip.fps_num, clip.fps_den)
                if factor.denominator != 1 or not 1 <= factor.numerator <= 8:
                    raise ValueError("MVUtensils FlowInter requires integer 1x-8x")
                phases = [clip] + [
                    mvu.FlowInter(clip, g.render_super, vectors, time=100.0*j/factor.numerator,
                                  ml=o.mask_scale, blend=o.scene_blend, **sc)
                    for j in range(1, factor.numerator)]
                clip = vs.core.std.Interleave(phases)
            else:
                clip = mvu.FlowFPS(clip, g.render_super, vectors, num=target.numerator,
                                   den=target.denominator, extramask=o.extra_mask,
                                   ml=o.mask_scale, blend=o.scene_blend, **sc)
    return clip
