FGS media compatibility GPU evidence bundle
Frozen master and candidate production EXEs, same pinned FFmpeg 9.1 and synthetic inputs.
START.cmd runs both versions in separate processes, serially. No existing FGS settings or videos are used.
This is a diagnostic A/B, not a complete P01-P05 acceptance. GPU cover, PTS and NVDEC are unchanged; the existing NAL-warning candidate is exercised on actual hardware. NOT_RUN, defects and unsupported paths are explicitly recorded. No manual picture judgement is requested.
Report_MediaCompatibility_*.zip contains machine-selected hardware, real production commands, source hashes, media probes and comparisons. Outputs remain in the isolated Run directory.
The FFmpeg binaries are from https://github.com/rampageX/FFmpeg/releases/tag/nightly-20261216 (Stable Windows x64, archive SHA256 bf7e94143307ea910d20298d0ee8084df71f7058645be500b0c0012205953b8b). Matching source and upstream licensing information are available in that repository and release. FGS source commits are in manifest.json.

After verifying the bundle manifest, START removes the downloaded-file Zone.Identifier only from its two FGS test EXEs; file hashes are rechecked. It does not change .NET or Windows security settings. If a network share itself is blocked by CLR policy, use a local drive. Incomplete audits still write a report ZIP.
