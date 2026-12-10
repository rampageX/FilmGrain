OpenSVPFlow portable runtime for Film Grain Studio

A complete portable Stable package contains Runtime (private CPython,
VapourSynth R82, BestSource 21.0 and native VSPipe), both .vpy scripts,
and the matching SVP DLL pair under Plugins. No initialization, pip,
system Python or VapourSynth installation is required. Runtime is built
on Windows before packaging, not downloaded when FGS starts.

Advanced > Interpolation > Verify runtime checks the manifest and runs
offline CPU/GPU and HDR probes. Check for updates updates only the
paired SVP plugins with verification and rollback. Runtime remains fixed.
FGS refreshes SVP capability automatically after a successful update.
Existing legacy .venv installations retain their old maintenance path.

SDR renders YUV420P8. Progressive BT.2020 PQ/HLG supports GPU16 and CPU10
with 10-bit output; existing processing constraints remain unchanged.

See UPGRADE_GUIDE.md for recovery and maintenance.
