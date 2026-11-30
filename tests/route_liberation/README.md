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

## R01a first A/B smoke

Extract the Windows smoke ZIP into an isolated directory. Run Start_RL_R01a_K6T9.cmd, choose one existing <=12s 1080p SDR PC or untagged clip and matching 1080p Plate. The baseline must be the installed v5.1.11 EXE; candidate is bundled. Return the Results_RL_Batch ZIP, not the source video. The first baseline case must pass before the candidate dispatches. The candidate route is a new pure Plate transport only; compare the two local outputs visually. CI proves graph/contract only. No temperature telemetry or full matrix.

R01a F8P3 retry: use the new Start_RL_R01a_F8P3.cmd and select the previous Results_RL_Batch ZIP. No baseline encode is repeated. The retry verifies prior BASE evidence and the exact source, Plate and tool hashes, then runs only the candidate. Previous GPU/driver identity must still be compared with the new run. Original BASE output remains in its original directory. Do not treat this explicit retry as a general cache.

R01b H3M8: run Start_RL_R01b_H3M8.cmd. The launcher locates the established baseline, Stable FFmpeg and 1080p Kodak Plate, generates one isolated 6 s synthetic H.264 clip with SAR 4:3, untagged matrix/primaries/transfer and PCM audio, and runs BASE then CANDIDATE. Verify SAR, packet timestamps, audio payload, actual transport and visual geometry. CPU H.264 is only used to generate the synthetic input; FGS itself remains HEVC NVENC. No previously accepted PC sample is repeated.

## R03 combined A09f/A14b acceptance

One existing 1080p50 HLG TV clip, the established Agfa 1080p Plate and VEL Warm Film LUT are shared by two new representative production routes. The launcher locates the exact assets automatically, prompts only for a missing file, and stream-copies one isolated 8 s clip (no re-encode). The first case uses Hable + FRUC 2x + composed GPU Normalized LUT + Resize + Plate CUDA; the second uses Mobius CPU tone + composed GPU Normalized LUT + Resize + Plate CUDA without FRUC. No baseline or A09a-e repeats. Actual prepared production arguments are gated immediately before NVENC; the runner verifies real executed graph, output dimensions, frame count/cadence, HDR-to-SDR signaling, packet PTS and copied audio hashes. The first local result is opened for one visual gate before the second case runs. The second output stays local for any required visual review. Return one Results_RL_Batch ZIP; source and output media are not included. Existing manual evidence is not treated as a reusable cache. L2 proves binding and validation logic only, not GPU execution.
