EGM02-A1 experimental source package (NOT executable runtime)
For research developer; no user GPU testing requested until native build passes.

1. Stage from a local checkout containing the pinned commit, using Python:
   python Stage_EGM02.py --repo "E:/EnCoder/FilmGrain_Studio" --out "E:/EGM02_stage_A1"
   The script reads pinned Git blob objects directly, not working-tree files or EOL-converted archives. It requires a new directory outside the repo. It verifies pinned Git blobs, keeps upstream snapshots identical and changes only the staging copies of the two preparation scripts.
2. Build separately using existing build_ucrt64.sh inside each staged variant (UCRT64 shell):
   bash /e/EGM02_stage_A1/Raw/build_ucrt64.sh /e/EGM02_runtime_A1/Raw
   bash /e/EGM02_stage_A1/Fixed5/build_ucrt64.sh /e/EGM02_runtime_A1/Fixed5
   bash /e/EGM02_stage_A1/Adaptive/build_ucrt64.sh /e/EGM02_runtime_A1/Adaptive
   Alternatively use each variant's existing Build_Runtime.ps1 on Windows MSVC runner, with an explicit new destination. Never replace production _EchoFG. Use fresh directories on failure/retry.
3. Once builds pass, install/use an existing Python with NumPy and SciPy. Run in a Windows environment:
   python Run_EGM02_AB.py --runtimes "E:/EGM02_runtime_A1" --out "E:/EGM02_AB_A1" --ffmpeg "E:/EnCoder/FFMpeg/x64/bin/ffmpeg.exe" --ffprobe "E:/EnCoder/FFMpeg/x64/bin/ffprobe.exe"
   The script uses argument arrays, no shell commands, unique output, hash checks, 1080p synthetic heavy-grain 30->60, 60 ticks, explicit SDR TV BT.709, scene guard disabled only for continuous synthetic fixture, CPU decode for fixture consistency. Retains lossless output, score, original-frame identity test, tags, logs and end-to-end timing. No GPU pass-only timing yet. Existing score checks quantized YUV original frames exactly. Results do not establish visual acceptance.
4. CPU research replay: python EGM02_CPU_Mirror.py (NumPy/SciPy). Writes JSON adjacent to script.
