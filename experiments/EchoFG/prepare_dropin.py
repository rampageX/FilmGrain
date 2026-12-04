# Preserve E3 upstream and shader bytecode untouched.
from pathlib import Path
import shutil
root=Path(__file__).resolve().parent
for name in ("cs_echo_flow.hlsl","cs_echo_flowfix.hlsl","cs_echo_synth.hlsl"):
    shutil.copyfile(root/"upstream"/name,root/"dropin"/name)
