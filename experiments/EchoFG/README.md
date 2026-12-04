# EchoFG E0/E1 isolated PoC
FGS v5.2.01. No production or GUI changes. See UPSTREAM.txt and upstream/EchoStorm-LICENSE.txt.
EchoBench uses NVIDIA hardware D3D11 FL11_1, packed rgba64le SDR or PQ RGB code values. No HLG, scene-cut guard, NVIDIA OF or production integration yet. No silent fallback. Original frames copied byte-for-byte; final frame held to CFR length. Raw files have no signal metadata; caller owns color transforms. GPU timestamp queries measure flow and synth separately; wall time includes raw I/O and deliberate per-stage synchronization. This is not a production speed result.
Windows CI compiles C++ and all 23 shaders. GPU real-device verification is required.
