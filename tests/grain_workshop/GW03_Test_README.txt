FGS GW03 Grain Workshop experimental candidate
================================================

Use a COPY of the FGS v5.2.11 Stable directory.
Extract FGS_GW03_Test_*.zip into that copy, replacing both entry EXEs.
Keep all existing shared runtime files and configured FFmpeg/grav1synth.
The GrainWorkshop_TestTools directory contains the exact prior GW01
development binaries and collected licensing material. NOT a formal release.

1. Open either Classic or Compact, enable AV1 Grain Table mode.
2. Click Grain Workshop in the Grain Table section.
3. Import your existing .tbl first. Random points are active intervals only.
   Generate a neutral ramp preview or select a separate clean target.
4. Extract from one short 8/10-bit 4:2:0 source (first test: 0 to 10 s).
   Scene detection is optional; leave off for the first pass.
5. Check cancel during a later extraction. Save a NEW table to the library;
   existing files must never be overwritten. Try Restore and one Style mode.
6. Close and reopen the other UI and verify the same entry and table catalog.

Preview is explicitly CPU AV1 (one shared frame), not a production fallback.
HDR signal preservation, reordered AV1, actual NVENC and formal distribution
are not certified. The production encoding route is unchanged.
No automatic source denoising, HDR compensation or reseeding.
