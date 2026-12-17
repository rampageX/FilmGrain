# P04-A acceptance

- Windows reproduction: f89909a4475410e9221b91906cd6ce5458b0242a, 2026-12-12.
- Report_P04A_20261212-000436.zip SHA256: 165d6614e03fad0fbf56cb2beb110267593aa2332fb51ef81e0c472c2e7ed654.
- Pinned V7H3, Core, model, .NET SDK, TensorRT SM89 files verified.
- Managed compilation, all three native output files, and supervised non-GPU startup passed. Apphost exit 0, private job confirmed, descendant cleanup recorded.
- Tested in a Windows path containing Chinese, spaces, ampersand, parentheses, caret, percent and exclamation.
- The report wrapper returned 1 after build/startup succeeded, because silent native compilation did not produce SupervisorCompile.log. That is a report-collection error, not a failed worker build. Native compiler stdout/stderr logs are absent; output hashes and supervisor logs exist. The log initialization fix has not been rerun.
- Recovery rechecks the exact frozen source, compiled binaries and supervisor markers without rebuilding; no additional GPU encode test.
- P03 300-second acceptance remains valid as separate evidence. Production integration begins at P04-B, not in this stage.
- No master changes, PR, release, B2 enablement, or change to model/shader/algorithm.
