import unittest
from runtime_smoke import short_sample, verify


def sample(codec="h264", pix="yuv420p"):
    return {"format":{"duration":"8"},"streams":[{"codec_type":"video","codec_name":codec,
      "pix_fmt":pix,"width":1920,"height":1080,"nb_read_frames":"192","color_range":"tv",
      "color_space":"bt709","color_primaries":"bt709","color_transfer":"bt709","field_order":"progressive"}]}


class RuntimeTests(unittest.TestCase):
    def test_sample_and_verify(self):
        a=sample()
        b=sample("hevc","yuv420p10le")
        self.assertTrue(short_sample(a))
        self.assertEqual(verify(a,b)["format_and_frame_count"],"PASS")
        self.assertEqual(verify(a,b)["packet_timeline"],"NOT_RUN")
        b["streams"][0]["color_range"]="pc"
        with self.assertRaises(ValueError):verify(a,b)
        a["format"]["duration"]="13"
        self.assertFalse(short_sample(a))
