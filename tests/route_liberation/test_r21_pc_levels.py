import unittest
import json
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch
from types import SimpleNamespace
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

    def test_r22_hlg_signal_fixtures_and_gate(self):
        pc, tv = r21.hdr_codes("hlg", "pc"), r21.hdr_codes("hlg", "tv")
        self.assertEqual((pc[0], pc[-1], tv[0], tv[-1]), (0, 1023, 64, 940))
        self.assertLess(r21.max_diff(r21.normalize_patches(pc, "pc"), r21.normalize_patches(tv, "tv")), 0.001)
        self.assertEqual(r21.expected_source_tags("hlg", "pc"), ("pc", "bt2020", "arib-std-b67", "bt2020nc"))
        self.assertEqual(r21.expected_source_tags("hlg", "tv"), ("tv", "bt2020", "arib-std-b67", "bt2020nc"))
        metrics = {"patch_medians": [64, 100, 180, 300, 500, 650, 800, 900],
                   "patch_min": [64] * 8, "patch_max": [940] * 8,
                   "u_min": 64, "u_max": 960, "v_min": 64, "v_max": 960}
        self.assertEqual(r21.validate_hdr_pair(metrics, metrics, hlg=True)["gate"], "PASS")
        flat = dict(metrics, patch_medians=[64] * 8)
        with self.assertRaises(ValueError):
            r21.validate_hdr_pair(flat, flat, hlg=True)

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

    def test_raw_fixture_declares_range_and_encodes_all_cfr_frames_once(self):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            log = root / "run.log"
            calls = []
            raw_sizes = []

            def fake_run(args, _log, _cwd):
                args = list(args)
                calls.append(args)
                if "-i" in args and str(args[args.index("-i") + 1]).endswith(".yuv"):
                    raw_sizes.append(Path(args[args.index("-i") + 1]).stat().st_size)
                Path(args[-1]).write_bytes(b"encoded")

            with patch.object(r21, "run_checked", side_effect=fake_run):
                with patch.object(r21, "verify_source_timeline", return_value={"gate": "PASS"}):
                    r21.make_source("ffmpeg.exe", root, "hdr", "pc", log)

            self.assertEqual(len(calls), 2)  # one FFV1 encode, one lossless tag remux
            encode = calls[0]
            input_at = encode.index("-i")
            expected_input_tags = {
                "-color_range": "pc", "-color_primaries": "bt2020",
                "-color_trc": "smpte2084", "-colorspace": "bt2020nc",
            }
            for option, value in expected_input_tags.items():
                self.assertLess(encode.index(option), input_at)
                self.assertEqual(encode[encode.index(option) + 1], value)
            self.assertEqual(encode[encode.index("-frames:v") + 1],
                             str(r21.FPS * r21.DURATION))
            self.assertEqual(encode[encode.index("-c:v") + 1], "ffv1")
            self.assertNotIn("-stream_loop", encode)
            frame_bytes = r21.WIDTH * r21.HEIGHT * 3
            self.assertEqual(raw_sizes, [frame_bytes * r21.FPS * r21.DURATION])
            remux = calls[1]
            self.assertEqual(remux[remux.index("-c:v") + 1], "copy")

    def test_source_timeline_gate_accepts_real_cfr_and_rejects_stream_loop_pts(self):
        with TemporaryDirectory() as folder:
            log = Path(folder) / "timeline.log"
            valid = [f"{round(i * 1000 / r21.FPS) / 1000:.6f}"
                     for i in range(r21.FPS * r21.DURATION)]
            report = {"streams": [{"time_base": "1/1000"}],
                      "packets": [{"pts_time": value} for value in valid]}
            with patch.object(r21.subprocess, "run",
                              return_value=SimpleNamespace(returncode=0, stdout=json.dumps(report), stderr="")):
                result = r21.verify_source_timeline("ffprobe.exe", Path("input.mkv"), log)
            self.assertEqual(result["gate"], "PASS")
            self.assertEqual(result["frames"], r21.FPS * r21.DURATION)

            repeated_42ms = [f"{i * 0.042:.6f}" for i in range(r21.FPS * r21.DURATION)]
            bad_report = {"streams": [{"time_base": "1/1000"}],
                          "packets": [{"pts_time": value} for value in repeated_42ms]}
            with patch.object(r21.subprocess, "run",
                              return_value=SimpleNamespace(returncode=0, stdout=json.dumps(bad_report), stderr="")):
                with self.assertRaisesRegex(ValueError, "not 24 fps CFR"):
                    r21.verify_source_timeline("ffprobe.exe", Path("input.mkv"), log)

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
