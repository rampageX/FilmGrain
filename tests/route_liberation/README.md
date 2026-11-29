# RL-R00a Route Benchmark foundation

This is a developer/CI tool, not a production runtime change. It invokes the existing production-core reflection contracts; it does not encode video or start GPU processes.

From the repository root, with Python 3 and Windows PowerShell:

    python tests/route_liberation/route_benchmark.py --plan-only
    python tests/route_liberation/route_benchmark.py --exe FilmGrain_Studio.exe --jobs 2
    python tests/route_liberation/route_benchmark.py --case G05d --exe FilmGrain_Studio.exe
    python -m unittest discover -s tests/route_liberation -p test_runner.py -v

Use --label baseline/candidate to identify the two independent runs. Use --retry-results with the previous extracted summary.json to select failed, blocked and not-run cases. No cache reuse yet; recorded hashes are evidence, not an authorization to reuse a GPU result. --jobs is capped at four and available CPU count. On a failed batch, no later batch is dispatched. Ctrl+C cancels the active child tasks. Each run writes an isolated results directory and ZIP. No FGS settings or source videos are changed.

The current manifest registers exactly four already-existing, non-GPU contracts. The temperature scheduler is tested as a pure function only. Actual adapter discovery, media asset selection, runtime plan approval, production execution, GPU telemetry, visual acceptance, and output verification are pending R00b. Runtime/visual results remain NOT_RUN. The normal FGS entry point only exposes specialized CLI routes (TrueHDR and AV1 HDR IVF transport), not a general-purpose HEVC/AV1 CLI. R00b must call production preparation/execution through a minimal test-only adapter instead of reimplementing its graphs. Do not run GPU matrices until this is ready. No new runtime dependency.
