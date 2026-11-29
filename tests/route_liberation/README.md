# RL-R00a Route Benchmark foundation

This is a developer/CI tool, not a production runtime change. It invokes the existing production-core reflection contracts; it does not encode video or start GPU processes.

From the repository root, with Python 3 and Windows PowerShell:

    python tests/route_liberation/route_benchmark.py --plan-only
    python tests/route_liberation/route_benchmark.py --exe FilmGrain_Studio.exe --jobs 2
    python tests/route_liberation/route_benchmark.py --case G05d --exe FilmGrain_Studio.exe
    python -m unittest discover -s tests/route_liberation -p test_runner.py -v

Use --label baseline/candidate to identify the two independent runs. Use --retry-results with the previous extracted summary.json to select failed, blocked and not-run cases. No cache reuse yet; recorded hashes are evidence, not an authorization to reuse a GPU result. --jobs is capped at four and available CPU count. On a failed batch, no later batch is dispatched. Ctrl+C cancels the active child tasks. Each run writes an isolated results directory and ZIP. No FGS settings or source videos are changed.

The current manifest registers exactly four already-existing, non-GPU contracts. Temperature scheduling was removed at the user's request. The separate runtime smoke adapter below is a candidate for real-media HEVC validation; it has not received GPU acceptance. Runtime/visual results remain NOT_RUN. The normal FGS entry point only exposes specialized CLI routes (TrueHDR and AV1 HDR IVF transport), not a general-purpose HEVC/AV1 CLI. R00b must call production preparation/execution through a minimal test-only adapter instead of reimplementing its graphs. Do not run GPU matrices until this is ready. No new runtime dependency.

## R00b single-case runtime adapter

The test-only C# reflection adapter uses the installed production EXE's MediaProbeCore, HardwareCapabilityCore, BridgeEnvironmentCore, NativeExecutionPreparationCore.TryPrepare and BridgeExecutionCore. No filter graph duplication. It copies one explicitly selected short 1080p SDR sample into a unique isolated root and does not modify the live FGS config. Example (developer use only; actual GPU smoke deferred to R01):

    python tests/route_liberation/runtime_smoke.py --exe FilmGrain_Studio.exe --source short.mp4 --run

Optional --plate and --lut select explicit assets. Stable FFmpeg is auto-located (known path then installed config); --ffmpeg overrides. No temperature module. No auto-scan or full matrix, no result-cache reuse yet. The output probe checks dimensions, HEVC 10-bit, frame count, known color tags, audio codec/count and duration; packet timestamps and visual acceptance remain NOT_RUN. Windows CI checks adapter method binding and existing contracts, not actual NVIDIA execution. Runtime adapter failures remain diagnostic and do not change production code.

## R00c sequential acceptance runner

`runtime_batch.py` accepts an explicit JSON case list (schema 1, cases with id, label baseline/candidate, source, optional plate/lut, expect_route any/plate-direct/plate-existing). Default is plan-only. With --run it dispatches one case at a time and stops on the first non-PASS. The selected production graph is checked before encoding; actual HEVC process arguments are checked afterward. Independent FFprobe compares packet PTS on a common video origin, DTS monotonicity, audio payload hashes, and earlier format checks. The strict packet check can reject legitimate container/priming transformations; such a result is a diagnostic gate, not an instruction to change production timestamps. GPU evidence reuse remains disabled until a reliable runtime identity and prior outputs are proven. Existing short source and optional assets are still explicit; automatic asset selection and a release-ready double-click launcher are deferred to the first R01 test bundle, not claimed completed. No GPU run in CI.
