"""CPU runtime test; verifies the exact isolated DLL without requiring OpenCL."""
from pathlib import Path
import sys
import vapoursynth as vs

plugin = Path(plugin_path).resolve()
sys.path.insert(0, str(plugin.parent.parent))
from FGS_MVUtensils import Options, build_graph

vs.core.std.LoadPlugin(str(plugin))
assert hasattr(vs.core.bs, "VideoSource")
clip = vs.core.std.BlankClip(width=128, height=96, length=8, format=vs.YUV420P10,
                            color=[64, 512, 512], fpsnum=24, fpsden=1)
out = build_graph(clip, Options(denoise_radius=1, stabilize="vectors", blur=30))
assert out.num_frames == 16 and out.format == clip.format
out.set_output()
