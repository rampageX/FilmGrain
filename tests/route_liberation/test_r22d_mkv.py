import copy
import unittest
from r22d_mkv_hdr import metadata


class TestMkvMetadata(unittest.TestCase):
    def sample(self):
        return {"streams": [{"index": 0, "codec_type": "video", "disposition": {}},
                            {"index": 1, "codec_type": "audio", "disposition": {"default": 1}, "tags": {"language": "eng"}},
                            {"index": 2, "codec_type": "attachment", "extradata_hash": "SHA256:fixture", "tags": {"filename": "a.bin", "mimetype": "application/octet-stream"}}],
                "chapters": [{"time_base": "1/1000", "start": 0, "end": 2000, "tags": {"title": "chapter"}}],
                "format": {"tags": {"title": "fixture", "COMMENT": "keep"}}}

    def test_preserved_and_rescaled(self):
        x = self.sample()
        y = copy.deepcopy(x)
        y["chapters"][0].update(time_base="1/1000000", end=2000000)
        self.assertEqual(metadata(x, y)["attachments"], 1)

    def test_changed_metadata_rejected(self):
        x = self.sample()
        for group, key, value in (("chapters", "end", 1999), ("attachment", "extradata_hash", "wrong"),
                                  ("attachment", "tags", {"filename": "wrong.bin"}),
                                  ("audio", "disposition", {"default": 0}), ("audio", "tags", {"language": "jpn"}),
                                  ("format", "tags", {"title": "fixture", "COMMENT": "lost"})):
            y = copy.deepcopy(x)
            target = {"chapters": y["chapters"][0], "attachment": y["streams"][2],
                      "audio": y["streams"][1], "format": y["format"]}[group]
            target[key] = value
            with self.subTest(group=group, key=key), self.assertRaises(ValueError):
                metadata(x, y)


if __name__ == "__main__":
    unittest.main()
