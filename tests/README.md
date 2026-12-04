# FGS developer tests

This directory contains reusable regression code, not runtime dependencies. Keep build-time regression helpers in their existing dotnet/BuildTools location. EchoFG regression remains available through its manual Windows workflow; TrueHDR and the master merge/release workflows retain their dependencies.

- route_liberation/: shared Route Benchmark, actual production-core adapters, media/packet verification and Python regression tests.
- echofg_e8/, echofg_e9/, echofg_e10/: current EchoFG contracts, parsers and latest targeted acceptance entry points.
- truehdr/, r05/, r08/, expand-canvas/, archive/: retained independent regression checks, including those referenced by current CI.

Use _Tests_Local/ (gitignored) for temporary test launchers, delivery archives and local Results directories. After acceptance, remove one-shot test assets and retired workflows from master; the historical sources remain available from the applicable release tags/commits. Never ignore the tracked reusable test suite or release build dependencies.
