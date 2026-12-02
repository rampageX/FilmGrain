import unittest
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
