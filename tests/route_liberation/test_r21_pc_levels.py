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

    def test_raw_fixture_declares_range_before_input(self):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            log = root / "run.log"
            calls = []

            def fake_run(args, _log, _cwd):
                calls.append(list(args))
                Path(args[-1]).write_bytes(b"encoded")

            with patch.object(r21, "run_checked", side_effect=fake_run):
                r21.make_source("ffmpeg.exe", root, "hdr", "pc", log)

            raw_command = calls[0]
            input_at = raw_command.index("-i")
            expected_input_tags = {
                "-color_range": "pc", "-color_primaries": "bt2020",
                "-color_trc": "smpte2084", "-colorspace": "bt2020nc",
            }
            for option, value in expected_input_tags.items():
                self.assertLess(raw_command.index(option), input_at)
                self.assertEqual(raw_command[raw_command.index(option) + 1], value)
            loop_command = calls[1]
            self.assertEqual(loop_command[loop_command.index("-c:v") + 1], "copy")
            self.assertEqual(loop_command[loop_command.index("-frames:v") + 1],
                             str(r21.FPS * r21.DURATION))
            self.assertNotIn("-r", loop_command)
            self.assertNotIn("-fps_mode", loop_command)

    def test_source_pixel_oracle_checks_pc_and_tv_code_values(self):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            for kind, input_range, bit_depth, pix_fmt in (
                ("hdr", "pc", 10, "yuv420p10le"),
                ("hdr", "tv", 10, "yuv420p10le"),
                ("ai", "pc", 8, "yuv420p"),
                ("ai", "tv", 8, "yuv420p"),
            ):
                raw = root / (kind + "_" + input_range + ".yuv")
                codes = r21.pq_codes(input_range) if kind == "hdr" else r21.sdr_codes(input_range)
                background = r21.pq_codes(input_range)[5] if kind == "hdr" else (128 if input_range == "pc" else 126)
                r21.make_frame(raw, bit_depth, codes, background, 512 if kind == "hdr" else 128)
                self.assertEqual(r21.source_patch_medians(raw, pix_fmt), codes)

    def test_output_patch_rects_follow_1680x990_overlay_aperture(self):
        rects = r21.output_patch_rects()
        self.assertEqual(rects[0], (255, 382, 192, 888))
        self.assertEqual(rects[-1], (1538, 1665, 192, 888))
        self.assertEqual(len(rects), 8)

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
                  "patch_min": [64] * 8, "patch_max": [920] * 8,
                  "y_min": 23, "y_max": 988, "u_min": 64, "u_max": 960, "v_min": 64, "v_max": 960}
        hdr_tv = dict(hdr_pc, patch_medians=list(hdr_pc["patch_medians"]))
        self.assertEqual(r21.validate_hdr_pair(hdr_pc, hdr_tv)["gate"], "PASS")
        hdr_tv["patch_medians"][-1] += 20
        with self.assertRaises(ValueError):
            r21.validate_hdr_pair(hdr_pc, hdr_tv)

        ai_pc = {"patch_medians": [0, 30, 120, 250, 510, 760, 960, 1023],
                 "y_min": 0, "y_max": 1023, "u_min": 0, "u_max": 1023, "v_min": 0, "v_max": 1023}
        ai_tv = {"patch_medians": [64, 90, 167, 278, 501, 716, 887, 940],
                 "patch_min": [64] * 8, "patch_max": [940] * 8,
                 "y_min": 23, "y_max": 988, "u_min": 64, "u_max": 960, "v_min": 64, "v_max": 960}
        self.assertEqual(r21.validate_ai_pair(ai_pc, ai_tv)["gate"], "PASS")
        ai_tv["patch_medians"][-1] = 880
        with self.assertRaises(ValueError):
            r21.validate_ai_pair(ai_pc, ai_tv)
        ai_tv["patch_medians"][-1] = 940
        ai_tv["patch_min"][0] = 40
        with self.assertRaises(ValueError):
            r21.validate_ai_pair(ai_pc, ai_tv)


if __name__ == "__main__":
    unittest.main()
