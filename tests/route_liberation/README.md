# Route Benchmark and reusable production checks

Developer/CI tests, not FGS runtime. Retain the shared production reflection adapters, media and packet validators, fixtures, Python unit tests and reusable route scripts. Historical one-off acceptance launchers were removed after v5.2.02; retrieve their exact source from the corresponding release tag or commit if necessary.

Run from the repository root:

    python tests/route_liberation/route_benchmark.py --plan-only
    python -m unittest discover -s tests/route_liberation -p 'test_*.py'

On Windows, use a matching built FGS EXE for production-core checks:

    powershell -NoProfile -ExecutionPolicy Bypass -File tests/route_liberation/Run_RuntimeAdapter.ps1 -Exe FilmGrain_Studio.exe -SelfTest

Actual GPU tests must follow AGENTS.md; these contracts and Python checks do not establish GPU or visual acceptance. Keep temporary launchers and results in the ignored _Tests_Local/ workspace. Do not add test launchers to the repository root. The two remaining Start_RL_*.ps1 files are referenced by reusable media selectors.
