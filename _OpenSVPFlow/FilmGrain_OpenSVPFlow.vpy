import os
import sys
import math
from fractions import Fraction
from bisect import bisect_right
from dataclasses import dataclass
import vapoursynth as vs

core = vs.core


@dataclass(frozen=True)
class SourceClock:
    """Decoded presentation clock, independent of the container CFR/VFR label."""
    ticks: tuple
    timebase: Fraction
    order: tuple | None = None
    regular: bool = False
    inferred: int = 0

    @classmethod
    def from_pts(cls, pts, timebase, nominal):
        missing = -(1 << 63)
        if not pts or timebase <= 0 or nominal <= 0 or pts[0] == missing:
            raise ValueError("OpenSVPFlow: missing valid presentation timestamps")
        origin = pts[0]
        scale = timebase.numerator * nominal.numerator
        step = timebase.denominator * nominal.denominator
        inferred = pts.count(missing)
        if inferred:
            # A missing PTS is recoverable only when the other samples
            # establish the same CFR grid and order. Never guess a VFR clock.
            known = [(n, p) for n, p in enumerate(pts) if p != missing]
            if (len(known) < 2 or not all(abs((p-origin)*scale-n*step) <= scale for n,p in known)
                    or not all(a[1] < b[1] for a,b in zip(known,known[1:]))):
                raise ValueError("OpenSVPFlow: missing valid presentation timestamps on irregular clock")
            pts = [origin + (2*n*step+scale)//(2*scale) if p == missing else p for n,p in enumerate(pts)]
            if not all(a < b for a,b in zip(pts,pts[1:])):
                raise ValueError("OpenSVPFlow: missing PTS cannot be resolved on CFR grid")
            return cls(tuple(p-origin for p in pts), timebase, regular=True, inferred=inferred)
        if min(pts) != origin:
            # The consumer's audio shift uses the first displayed frame.
            raise ValueError("OpenSVPFlow: PTS precedes first displayed frame; cannot establish audio origin")
        regular = all(abs((p-origin)*scale-n*step) <= scale for n, p in enumerate(pts))
        if all(a < b for a, b in zip(pts, pts[1:])):
            return cls(tuple(p-origin for p in pts), timebase, regular=regular)
        # Unordered PTS and zero-duration duplicates can occur at a stream-copy
        # boundary. Use presentation order; last frame wins equal timestamps.
        by_pts = {p: n for n, p in enumerate(pts)}
        ordered = sorted(by_pts)
        return cls(tuple(p-origin for p in ordered), timebase,
                   tuple(by_pts[p] for p in ordered))

    def sample(self, n, target, interpolate):
        # Use exact integers until quantization to OpenSVPFlow' native 1/256 phase.
        units = self.timebase * target
        pos = n * units.denominator
        grid = units.numerator
        left = bisect_right(self.ticks, pos // grid) - 1
        if not interpolate or left == len(self.ticks)-1:
            return left, 0
        offset = pos - self.ticks[left]*grid
        interval = (self.ticks[left+1]-self.ticks[left])*grid
        phase = (offset*512 + interval) // (2*interval)
        return (left+1, 0) if phase == 256 else (left, phase)

    def fallback_count(self, nominal, target):
        # Only used if the decoder's original frame order cannot establish
        # its duration. Retain the last real timestamp plus one nominal frame.
        count = (self.ticks[-1]*self.timebase + 1/nominal)*target
        return max(1, (2*count.numerator + count.denominator)//(2*count.denominator))


def map_frames(clip, length, rate, select, sources):
    """Random-access selection; repeated one-frame nodes are lazy, not buffers."""
    core = vs.core
    template = core.std.BlankClip(clip, length=length, fpsnum=rate.numerator, fpsden=rate.denominator)
    def evaluate(n):
        node, index = select(n)
        return node[index].std.Loop(times=length)
    result = core.std.FrameEval(template, eval=evaluate, clip_src=sources)
    return core.std.AssumeFPS(result, fpsnum=rate.numerator, fpsden=rate.denominator)


def order_source(clip, clock, nominal):
    if clock.order is None:
        return clip
    return map_frames(clip, len(clock.ticks), nominal,
                      lambda n: (clip, clock.order[n]), [clip])


def select_svp_phase(dense, clock, count, target):
    # The native 256x relative-rate graph is lazy. It evaluates only indices
    # selected here, never 256 rendered frames per source frame.
    needed = (len(clock.ticks) - 1) * 256 + 1
    if dense.num_frames < needed:
        raise vs.Error("OpenSVPFlow native phase graph is shorter than the source clock")
    if count < 1 or count > 2147483647:
        raise vs.Error("OpenSVPFlow invalid timestamp-scheduled output length")
    def select(n):
        left, phase = clock.sample(n, target, True)
        return dense, left * 256 + phase
    return map_frames(dense, count, target, select, [dense])


class SdrY4mReader:
    """Sequential input with a bounded look-behind for SVP frame requests."""

    def __init__(self, stream, width, height, fps_num, fps_den, length):
        from collections import OrderedDict
        from threading import Lock

        self.stream = stream
        self.length = length
        self.next_frame = 0
        self.frames = OrderedDict()
        self.lock = Lock()
        self.sizes = [(width, height), (width // 2, height // 2), (width // 2, height // 2)]
        self.frame_bytes = sum(w * h * 2 for w, h in self.sizes)
        self.limit = max(4, min(24, (160 * 1024 * 1024) // self.frame_bytes))
        self.error = None
        header = stream.readline(4096).split()
        if not header or header[0] != b"YUV4MPEG2" or b"C420p10" not in header:
            raise ValueError("Expected 10-bit 4:2:0 Y4M from HDR conversion")
        fields = {tag[:1]: tag[1:] for tag in header[1:]}
        fps = fields.get(b"F", b"0:1").split(b":")
        if (int(fields.get(b"W", 0)), int(fields.get(b"H", 0))) != (width, height):
            raise ValueError("HDR conversion pipe dimensions differ from source")
        if len(fps) != 2 or min(map(int, fps)) <= 0:
            raise ValueError("Invalid HDR conversion pipe frame rate")
        self.fps_num, self.fps_den = map(int, fps)
        if self.fps_num * fps_den != fps_num * self.fps_den:
            print(f"[R08b] Y4M FPS {self.fps_num}/{self.fps_den}; BestSource FPS {fps_num}/{fps_den}",
                  file=sys.stderr, flush=True)

    def read_frame(self, n):
        with self.lock:
            if self.error is not None:
                raise ValueError(self.error)
            try:
                if n < 0 or n >= self.length:
                    raise ValueError("HDR conversion frame index outside source")
                if n < self.next_frame and n not in self.frames:
                    raise ValueError(f"SVP requests frame {n} outside HDR pipe cache")
                while self.next_frame <= n:
                    frame_tag = self.stream.readline(4096)
                    if not frame_tag or frame_tag.rstrip().split(b" ", 1)[0] != b"FRAME":
                        raise ValueError(f"HDR conversion ended before frame {self.next_frame}")
                    data = self.stream.read(self.frame_bytes)
                    if len(data) != self.frame_bytes:
                        raise ValueError(f"Truncated HDR conversion frame {self.next_frame}")
                    self.frames[self.next_frame] = data
                    self.next_frame += 1
                    if len(self.frames) > self.limit:
                        self.frames.popitem(last=False)
                if n == self.length - 1 and self.stream.read(1):
                    raise ValueError("HDR conversion output has more frames than the source")
                return self.frames[n]
            except (ValueError, OSError) as exc:
                self.error = str(exc)
                raise


def bind_sdr_pipe(clip):
    import ctypes
    if os.name == "nt":
        import msvcrt
        msvcrt.setmode(sys.stdin.fileno(), os.O_BINARY)
    if clip.width % 2 or clip.height % 2:
        raise vs.Error("HDR conversion pipe requires even dimensions")
    reader = SdrY4mReader(sys.stdin.buffer, clip.width, clip.height,
                         clip.fps_num, clip.fps_den, clip.num_frames)
    template = core.std.BlankClip(clip, format=vs.YUV420P10, keep=True,
                                  fpsnum=reader.fps_num, fpsden=reader.fps_den)

    def fill(n, f):
        data = reader.read_frame(n)
        out = f.copy()
        offset = 0
        for plane, (width, height) in enumerate(reader.sizes):
            row_bytes = width * 2
            destination = ctypes.cast(out.get_write_ptr(plane), ctypes.c_void_p).value
            stride = out.get_stride(plane)
            if row_bytes == stride:
                plane_bytes = row_bytes * height
                ctypes.memmove(destination, data[offset:offset + plane_bytes], plane_bytes)
                offset += plane_bytes
            else:
                for row in range(height):
                    ctypes.memmove(destination + row * stride, data[offset:offset + row_bytes], row_bytes)
                    offset += row_bytes
        out.props["_Matrix"] = 1
        out.props["_Primaries"] = 1
        out.props["_Transfer"] = 1
        out.props["_ColorRange"] = 1
        out.props["_FieldBased"] = 0
        return out

    print("[R08b] OpenSVPFlow reading HDR to SDR Y4M from stdin", file=sys.stderr, flush=True)
    return core.std.ModifyFrame(template, clips=template, selector=fill)



def build_svp_parameters(speed="FGS", tuning="FGS", block_size="auto",
                         analyse_profile="ENCODEGUI", algo=13, scene_mode=0,
                         mask_area=100, target_num=60, target_den=1,
                         dedup=0.0, still=False, still_limit=4.5, still_edge=5.0,
                         still_tolerance=30.0, peel=False, peel_limit=6.0,
                         exact=True, lean=False):
    # Speed/Tuning are front-end presets, not plugin API fields.
    # Mapping inspected from smoothie.z1x.us worker-oUtBbSR_.js on 2026-10-12.
    # Keep the existing FGS strings byte-for-byte at the default settings.
    if speed not in {"FGS", "medium", "fast", "faster", "fastest"}:
        raise ValueError(f"Invalid OpenSVPFlow Speed: {speed}")
    if tuning not in {"FGS", "weak", "film", "smooth", "animation"}:
        raise ValueError(f"Invalid OpenSVPFlow Tuning: {tuning}")
    if block_size not in {"auto", "8", "16", "32"}:
        raise ValueError(f"Invalid OpenSVPFlow Block Size: {block_size}")
    if analyse_profile not in {"ENCODEGUI", "BASE"}:
        raise ValueError(f"Unsupported Analyse profile: {analyse_profile}")
    if analyse_profile == "BASE" and (speed, tuning, block_size) != ("FGS", "FGS", "auto"):
        raise ValueError("BASE requires Speed=FGS, Tuning=FGS, Block Size=auto")
    if algo not in {1, 2, 11, 13, 21, 22, 23}:
        raise ValueError(f"Unsupported SmoothFps algo: {algo}")
    if scene_mode not in {0, 1, 2, 3} or not 0 <= mask_area <= 100:
        raise ValueError("Invalid scene mode or mask area")
    if target_num <= 0 or target_den <= 0:
        raise ValueError("Target frame rate must be positive")

    for name, value, maximum in [("dedup",dedup,10), ("still_limit",still_limit,100),
                                  ("still_edge",still_edge,100), ("still_tolerance",still_tolerance,100), ("peel_limit",peel_limit,100)]:
        if not math.isfinite(value) or value < 0 or value > maximum:
            raise ValueError(f"Invalid OpenSVPFlow {name}: expected finite 0..{maximum}")
    if not isinstance(still, bool) or not isinstance(peel, bool):
        raise ValueError("still and peel must be boolean")
    if not isinstance(exact, bool) or not isinstance(lean, bool):
        raise ValueError("exact and lean must be boolean")
    if lean and exact:
        raise ValueError("OpenSVPFlow lean=true requires exact=false")
    mask_extra = ""
    if still:
        mask_extra += f",still:{{limit:{still_limit:g},edge:{still_edge:g},tolerance:{still_tolerance:g}}}"
    if peel:
        mask_extra += f",peel:{{limit:{peel_limit:g}}}"
    dedup_extra = f"dedup:{dedup:g}," if dedup > 0 else ""

    # full:true is intentional: the bundled nightly has a known full:false crash.
    pel = 2 if speed == "medium" else 1
    super_params = f"{{pel:{pel},gpu:1,full:true}}"
    if analyse_profile == "BASE":
        analyse_params = "{}"
    elif speed == "FGS" and tuning == "FGS":
        w = 16 if block_size == "auto" else int(block_size)
        analyse_params = (
            f"{{gpu:1,vectors:3,block:{{w:{w},h:{w},overlap:2}},"
            "main:{search:{distance:0,coarse:{distance:-10,bad:{sad:2000}}}},"
            "refine:[{thsad:250}]}"
        )
    else:
        animation = tuning == "animation"
        weak = tuning == "weak"
        w = (32 if animation or speed == "fastest" else
             16 if speed in {"FGS", "fast", "faster"} else 8)
        if block_size != "auto":
            w = int(block_size)
        overlap = 0 if animation or speed == "fastest" else 1 if speed == "faster" else 2
        analyse_params = f"{{block:{{w:{w},overlap:{overlap}}},main:{{search:{{"
        if animation:
            analyse_params += "coarse:{type:2,distance:-6,satd:false},distance:0,"
        else:
            if speed != "faster":
                analyse_params += "distance:0,"
            analyse_params += "coarse:{"
            analyse_params += "distance:-1,trymany:true," if weak else "distance:-10,"
        if animation:
            analyse_params += "bad:{sad:2000}}}}"
        elif speed in {"faster", "fastest"}:
            analyse_params += "bad:{sad:2000}}}}}"
        elif weak:
            analyse_params += "bad:{sad:2000}}}},refine:[{thsad:250,search:{distance:-1,satd:true}}]}"
        else:
            analyse_params += "bad:{sad:2000}}}},refine:[{thsad:250}]}"

    # Never add new keys on the verified default path (including BASE).
    if not exact:
        prefix = "exact:false," if analyse_params.startswith("{gpu:1,") else "gpu:1,exact:false,"
        analyse_params = "{" + prefix + analyse_params[1:]
        analyse_params = analyse_params.replace(",}", "}")
    if lean:
        super_params = super_params[:-1] + ",lean:true}"

    smooth_params = (
        f"{{gpuid:0,rate:{{num:{target_num},den:{target_den},abs:true}},"
        f"algo:{algo},cubic:1,linear:true,{dedup_extra}"
        f"mask:{{cover:80,area:{mask_area},area_sharp:1.2{mask_extra}}},"
    )
    # Preserve FGS scene-mode selection, exact fractional FPS, cubic/linear and mask.
    # Weak only enables the upstream scene blend when scene mode is normal (0).
    if tuning == "weak" and scene_mode == 0:
        smooth_params += "scene:{blend:true,mode:0,limits:{blocks:50}}}"
    else:
        smooth_params += f"scene:{{blend:false,mode:{scene_mode}}}}}"
    return super_params, analyse_params, smooth_params


def arg(name: str, default=None):
    value = globals().get(name, default)
    if value is None:
        raise vs.Error(f"Missing vspipe argument: {name}")
    return value


input_path = os.path.abspath(arg("input"))
plugin_dir = os.path.abspath(arg("plugin_dir"))
target_num = int(arg("target_num", "60"))
target_den = int(arg("target_den", "1"))
algo_value = int(arg("algo", "13"))
analyse_profile = str(arg("analyse_profile", "ENCODEGUI")).upper()
scene_mode = int(arg("scene_mode", "0"))
mask_area = int(arg("mask_area", "100"))
speed = str(arg("speed", "FGS"))
tuning = str(arg("tuning", "FGS"))
block_size = str(arg("block_size", "auto"))
hdr10_option = str(arg("hdr10", "0"))
if hdr10_option not in {"0", "1"}:
    raise vs.Error("Invalid hdr10 option; expected 0 or 1")
hdr10 = hdr10_option == "1"
hdr_source_depth = str(arg("hdr_source_depth", "10"))
if hdr_source_depth not in {"10", "12"} or (hdr_source_depth == "12" and not hdr10):
    raise vs.Error("Invalid OpenSVPFlow HDR source depth")
hdr12 = hdr_source_depth == "12"
hdr_range = str(arg("hdr_source_range", "")) if hdr12 else ""
hdr_transfer = str(arg("hdr_source_transfer", "")) if hdr12 else ""
if hdr12 and (hdr_range not in {"pc", "tv"} or hdr_transfer not in {"smpte2084", "arib-std-b67"}):
    raise vs.Error("OpenSVPFlow P12 requires explicit PC/TV BT.2020 PQ/HLG signal")
hdr_backend = str(arg("hdr_backend", "GPU16"))
if hdr10 and hdr_backend not in {"GPU16", "CPU10"}:
    raise vs.Error("HDR10 renderer must be GPU16 or CPU10")
def option_bool(name, default="0"):
    value = str(arg(name, default)).lower()
    if value not in {"0", "1", "false", "true"}:
        raise vs.Error(f"Invalid {name}: expected true/false or 1/0")
    return value in {"1", "true"}
try:
    exact_value = option_bool("exact", "1")
    lean_value = option_bool("lean")
    dedup_value = float(arg("dedup", "0"))
    still_value = option_bool("still")
    peel_value = option_bool("peel")
    still_limit = float(arg("still_limit", "4.5"))
    still_edge = float(arg("still_edge", "5"))
    still_tolerance = float(arg("still_tolerance", "30"))
    peel_limit = float(arg("peel_limit", "6"))
except (ValueError, OverflowError) as exc:
    raise vs.Error(f"Invalid OpenSVPFlow extra option: {exc}")

try:
    super_params, analyse_params, smooth_params = build_svp_parameters(
        speed, tuning, block_size, analyse_profile, algo_value, scene_mode,
        mask_area, target_num, target_den, dedup_value, still_value, still_limit,
        still_edge, still_tolerance, peel_value, peel_limit, exact_value, lean_value)
except ValueError as exc:
    raise vs.Error(str(exc))
if hdr10 and hdr_backend == "CPU10":
    if not exact_value or lean_value:
        raise vs.Error("OpenSVPFlow CPU10 requires exact analysis and lean Super disabled")
    super_params = super_params.replace("gpu:1", "gpu:0")
    analyse_params = analyse_params.replace("gpu:1,", "")
    smooth_params = smooth_params.replace("gpuid:0,", "")
    # CPU vectors reject cubic; an explicit zero also prevents the plugin's
    # vector-metadata default from re-enabling it when the key is absent.
    smooth_params = smooth_params.replace("cubic:1", "cubic:0")
print(f"[OpenSVPFlow options] speed={speed} tuning={tuning} block_size={block_size} analyse={analyse_profile} exact={exact_value} lean={lean_value} dedup={dedup_value:g} still={still_value} peel={peel_value} effective={'HDR10/P8-analysis/P16-GPU/P10-output' if hdr10 and hdr_backend == 'GPU16' else 'HDR10/P8-analysis/CPU10-output' if hdr10 else 'YUV420P8/OpenCL'}", file=sys.stderr, flush=True)
print(f"[OpenSVPFlow params] Super={super_params} Analyse={analyse_params} SmoothFps={smooth_params}", file=sys.stderr, flush=True)

if algo_value not in {1, 2, 11, 13, 21, 22, 23}:
    raise vs.Error(f"Unsupported SmoothFps algo: {algo_value}")
if analyse_profile not in {"ENCODEGUI", "BASE"}:
    raise vs.Error(f"Unsupported Analyse profile: {analyse_profile}")
if scene_mode not in {0, 1, 2, 3}:
    raise vs.Error(f"Unsupported scene mode: {scene_mode}")
if mask_area < 0 or mask_area > 100:
    raise vs.Error(f"Artifact mask area must be 0..100: {mask_area}")

svp1_path = os.path.join(plugin_dir, "svpflow1_vs.dll")
svp2_path = os.path.join(plugin_dir, "svpflow2_vs.dll")

if not os.path.isfile(input_path):
    raise vs.Error(f"Input file not found: {input_path}")
if not os.path.isfile(svp1_path):
    raise vs.Error(f"Plugin not found: {svp1_path}")
if not os.path.isfile(svp2_path):
    raise vs.Error(f"Plugin not found: {svp2_path}")

core.std.LoadPlugin(svp1_path)
core.std.LoadPlugin(svp2_path)

if not exact_value:
    # Feature probe: older plugins silently ignore unknown option keys. Lean Super
    # marks byte 5 bit 7 of its packed metadata; require the experimental pair's
    # feature generation without pinning a nightly or parsing a version file.
    try:
        probe_source = core.std.BlankClip(width=64, height=64, length=2, format=vs.YUV420P8)
        probe_super = core.svp1.Super(probe_source, "{pel:1,gpu:1,full:true,lean:true}")
        if not (int(probe_super["data"]) & (1 << 47)):
            raise ValueError("lean metadata flag missing (option ignored)")
    except (vs.Error, ValueError, KeyError, TypeError) as exc:
        raise vs.Error("OpenSVPFlow 实验性高速分析不可用 / Experimental exact/lean unsupported. "
                       "请成对更新 svpflow1_vs.dll 与 svpflow2_vs.dll，或关闭高速分析 / "
                       f"Update both plugins or disable fast analysis. Details: {exc}")
    del probe_super, probe_source

hwdevice = str(arg("hwdevice", ""))
if hwdevice and hwdevice not in {"cuda", "d3d11va"}:
    raise vs.Error("Unsupported hardware decode backend")
probe = option_bool("hwd_probe")
source_args = dict(source=input_path, cachemode=0 if probe or option_bool("transient_source") else 1,
                   **({"hwdevice": hwdevice, "hwfallback": False} if hwdevice else {}))
decoded = core.bs.VideoSource(**source_args, exporttimestamps=not probe)
clip = decoded if probe else decoded["clip"]
if hwdevice:
    clip.get_frame(0)
    print(f"[HWD] effective=BestSource/{hwdevice}", file=sys.stderr, flush=True)
if probe:
    clip.set_output()
else:
    nominal = Fraction(clip.fps_num, clip.fps_den)
    target = Fraction(target_num, target_den)
    pts = decoded["timestamps"]
    if isinstance(pts, int):
        pts = [pts]
    tb = Fraction(decoded["timebasenum"], decoded["timebaseden"])
    if len(pts) != clip.num_frames:
        raise vs.Error("OpenSVPFlow: incomplete BestSource presentation clock")
    clock = SourceClock.from_pts(pts, tb, nominal)
    scheduled_count = None
    if not clock.regular:
        if option_bool("hdr_sdr_pipe"):
            # Sequential Y4M without a timestamp sideband cannot establish
            # frame identity for a nonregular source. Do not silently run CFR.
            raise vs.Error("OpenSVPFlow VFR HDR-to-SDR streaming not qualified; use a file source")
        if (len(clock.ticks)-1)*256+1 > 2147483647:
            raise vs.Error("OpenSVPFlow phase lattice exceeds VapourSynth frame limit")
        if clock.order is None:
            try:
                duration_probe = core.bs.VideoSource(**source_args, fpsnum=target.numerator,
                                                     fpsden=target.denominator)
                scheduled_count = duration_probe.num_frames
                del duration_probe
                if Fraction(scheduled_count, 1)/target < clock.ticks[-1]*tb - 1/target:
                    scheduled_count = None
            except vs.Error as ex:
                print(f"[OpenSVPFlow timeline] indexed duration unavailable: {ex}", file=sys.stderr, flush=True)
        policy = "BestSource-indexed-duration"
        if scheduled_count is None:
            scheduled_count = clock.fallback_count(nominal, target)
            policy = "nominal-last-frame-fallback"
        clip = order_source(clip, clock, nominal)
        old_rate = f"rate:{{num:{target_num},den:{target_den},abs:true}}"
        if smooth_params.count(old_rate) != 1:
            raise vs.Error("OpenSVPFlow phase graph rate option mismatch")
        smooth_params = smooth_params.replace(old_rate, "rate:{num:256,den:1,abs:false}")
        print(f"[OpenSVPFlow timeline] mode=PTS-scheduled unique={len(clock.ticks)} output_frames={scheduled_count} "
              f"target={target} end_policy={policy} phase=1/256", file=sys.stderr, flush=True)
    else:
        print(f"[OpenSVPFlow timeline] mode=CFR inferred={clock.inferred}", file=sys.stderr, flush=True)
    print(f"[OpenSVPFlow source clock] frames={len(pts)} first_pts={pts[0]} timebase={tb} nominal={nominal}", file=sys.stderr, flush=True)

    if option_bool("hdr_sdr_pipe"):
        if hdr10:
            raise vs.Error("The HDR conversion pipe supplies SDR frames")
        clip = bind_sdr_pipe(clip)
    if clip.format is None:
        raise vs.Error("Variable-format input is not supported by the current OpenSVPFlow integration.")

    if hdr10:
        if hdr12:
            if clip.format.id != vs.YUV420P12:
                raise vs.Error("OpenSVPFlow P12 requires actual planar YUV420P12 input; no silent fallback")
            # BestSource decoded the explicitly tagged source without changing its
            # integer samples. Bind the same signal before zimg depth conversion.
            levels = "full" if hdr_range == "pc" else "limited"
            # VapourSynth R82: _Range reverses the deprecated _ColorRange values.
            props = dict(_Range=1 if hdr_range == "pc" else 0, _Matrix=9,
                         _Primaries=9, _Transfer=16 if hdr_transfer == "smpte2084" else 18)
            clip = core.std.SetFrameProps(clip, **props)
            analysis = core.resize.Point(clip, format=vs.YUV420P8, dither_type="error_diffusion",
                                         range_in_s=levels, range_s=levels)
            # P12 -> P16 directly for the GPU; CPU10 explicitly quantizes to P10 first.
            render = core.resize.Point(clip, format=vs.YUV420P16 if hdr_backend == "GPU16" else vs.YUV420P10,
                                       dither_type="none", range_in_s=levels, range_s=levels)
            print(f"[RL-R02k] OpenSVPFlow P12 {hdr_range} {hdr_transfer}: P8 analysis; "
                  f"P{'16' if hdr_backend == 'GPU16' else '10'} render; P10 output", file=sys.stderr, flush=True)
        else:
            if clip.format.id != vs.YUV420P10:
                raise vs.Error("HDR10 SVP requires planar YUV420P10 input; no 8-bit fallback")
            # Preserve the verified P10 path byte-for-byte.
            analysis = core.resize.Point(clip, format=vs.YUV420P8, dither_type="error_diffusion")
            render = core.resize.Point(clip, format=vs.YUV420P16, dither_type="none") if hdr_backend == "GPU16" else clip
    else:
        # Preserve the verified SDR path and its existing conversion behavior.
        if clip.format.id != vs.YUV420P8:
            if clip.format.color_family == vs.RGB:
                clip = core.resize.Bicubic(clip, format=vs.YUV420P8, matrix_s="709")
            else:
                clip = core.resize.Bicubic(clip, format=vs.YUV420P8)
        analysis = render = clip

    super_clip = core.svp1.Super(analysis, super_params)
    vectors = core.svp1.Analyse(
        super_clip["clip"],
        super_clip["data"],
        analysis,
        analyse_params
    )

    if hdr10:
        smooth = core.svp2.SmoothFps(render, super_clip["clip"], super_clip["data"],
                                     vectors["clip"], vectors["data"], smooth_params, src=analysis)
        if hdr_backend == "GPU16":
            if hdr12:
                smooth = core.resize.Point(smooth, format=vs.YUV420P10, dither_type="none",
                                           range_in_s=levels, range_s=levels)
            else:
                smooth = core.resize.Point(smooth, format=vs.YUV420P10, dither_type="none")
        if hdr12:
            if smooth.format is None or smooth.format.id != vs.YUV420P10:
                raise vs.Error("OpenSVPFlow P12 did not produce Main10 planar output")
            smooth = core.std.SetFrameProps(smooth, **props)
    else:
        smooth = core.svp2.SmoothFps(render, super_clip["clip"], super_clip["data"],
                                     vectors["clip"], vectors["data"], smooth_params)

    if scheduled_count is not None:
        smooth = select_svp_phase(smooth, clock, scheduled_count, target)
    smooth = core.std.AssumeFPS(smooth, fpsnum=target_num, fpsden=target_den)
    smooth.set_output()
