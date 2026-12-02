import unittest
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch
import r21_pc_levels as r21


class R21PixelOracleTests(unittest.TestCase):
    def test_equivalent_pc_tv_signal_fixtures(self):
        self.assertEqual(r21.pq_codes("pc")[0], 0)
        self.assertEqual(r21.pq_codes("pc")[-1], 1023)
        self.assertEqual(r21.pq_codes("tv")[0], 64)
        self.assertEqual(r21.pq_codes("tv")[-1], 940)
        self.assertEqual(r21.sdr_codes("pc")[0], 0)
        self.assertEqual(r21.sdr_codes("pc")[-1], 255)
        self.assertEqual(r21.sdr_codes("tv")[0], 16)
        self.assertEqual(r21.sdr_codes("tv")[-1], 235)

    def test_expected_source_tags_respect_pc_and_tv_input_range(self):
        self.assertEqual(
            r21.expected_source_tags("hdr", "pc"),
            ("pc", "bt2020", "smpte2084", "bt2020nc"))
        self.assertEqual(
            r21.expected_source_tags("hdr", "tv"),
            ("tv", "bt2020", "smpte2084", "bt2020nc"))
        self.assertEqual(
            r21.expected_source_tags("ai", "pc"),
            ("pc", "bt709", "bt709", "bt709"))
        self.assertEqual(
            r21.expected_source_tags("ai", "tv"),
            ("tv", "bt709", "bt709", "bt709"))

    def test_source_tag_remux_uses_stream_copy_and_explicit_tags(self):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            source = root / "input.mkv"
            source.write_bytes(b"encoded")
            log = root / "run.log"
            tags = ["-color_range", "pc", "-color_primaries", "bt2020",
                    "-color_trc", "smpte2084", "-colorspace", "bt2020nc"]

            def fake_run(args, _log, cwd):
                self.assertEqual(Path(cwd), root)
                Path(args[-1]).write_bytes(b"tagged")

            with patch.object(r21, "run_checked", side_effect=fake_run) as mocked:
                r21.remux_source_tags("ffmpeg.exe", source, tags, log, root)

            args = mocked.call_args.args[0]
            self.assertIn("-c:v", args)
            self.assertEqual(args[args.index("-c:v") + 1], "copy")
            for tag in tags:
                self.assertIn(tag, args)
            self.assertEqual(source.read_bytes(), b"tagged")
            self.assertFalse((root / "input_tagged.mkv").exists())

    def test_pair_gates_reject_level_mismatch(self):
        hdr_pc = {"patch_medians": [64, 100, 180, 300, 500, 650, 800, 900],
                  "y_min": 64, "y_max": 920, "u_min": 64, "u_max": 960, "v_min": 64, "v_max": 960}
        hdr_tv = dict(hdr_pc, patch_medians=list(hdr_pc["patch_medians"]))
        self.assertEqual(r21.validate_hdr_pair(hdr_pc, hdr_tv)["gate"], "PASS")
        hdr_tv["patch_medians"][-1] += 20
        with self.assertRaises(ValueError):
            r21.validate_hdr_pair(hdr_pc, hdr_tv)

        ai_pc = {"patch_medians": [0, 30, 120, 250, 510, 760, 960, 1023],
                 "y_min": 0, "y_max": 1023, "u_min": 0, "u_max": 1023, "v_min": 0, "v_max": 1023}
        ai_tv = {"patch_medians": [64, 90, 167, 278, 501, 716, 887, 940],
                 "y_min": 64, "y_max": 940, "u_min": 64, "u_max": 960, "v_min": 64, "v_max": 960}
        self.assertEqual(r21.validate_ai_pair(ai_pc, ai_tv)["gate"], "PASS")
        ai_tv["patch_medians"][-1] = 880
        with self.assertRaises(ValueError):
            r21.validate_ai_pair(ai_pc, ai_tv)


if __name__ == "__main__":
    unittest.main()
