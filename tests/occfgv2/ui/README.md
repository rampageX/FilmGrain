# OccFGv2 UI acceptance

Requires existing FGS v5.6.3 with working EchoFG; no changes to original EXEs or EchoFG runtime.
Close FGS, extract this package and run START.cmd. Choose Classic or Compact.
Candidate settings are shared with the existing installation. Do not use OccFGv2 presets with an older FGS EXE.
The candidate installs only _OccFGv2 and uniquely named test EXEs. If a different _OccFGv2 exists, rename it first.

1. Verify OccFGv2 immediately before EchoFG, and open OccFGv2 advanced settings.
2. Encode the previously tested Battle clip (same settings, source-relative 00:02–00:05 pan). Confirm the resulting filename contains _OccFGv2 and the log shows mode=OccFGv2 and OCCFGV2 upstream. Switch to EchoFG and confirm _EchoFG and normal EchoFG mode.
3. Check a saved OccFGv2 preset restores correctly; an existing EchoFG preset still selects EchoFG.
4. Optional T600 compatibility check: use HEVC, not AV1. Errors must stop rather than silently substitute another engine.

Both algorithms share scene threshold, grain-aware motion and bidirectional motion settings; the old EchoFG synthesis scale is not used by OccFGv2.
Use normal FGS task logs. No experimental report collector is required.
Corresponding source is in Tools/Source.zip; upstream notices and licenses are in _OccFGv2.
