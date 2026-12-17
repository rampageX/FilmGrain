import tempfile
import unittest
from pathlib import Path
from runtime_batch import gated, review_output, visual_status

class BatchVisualTests(unittest.TestCase):
    def test_every_output_opened_and_confirmed(self):
        with tempfile.TemporaryDirectory() as root:
            paths={name:Path(root)/(name+".mkv") for name in ("HEVC","AV1")}
            for path in paths.values():path.touch()
            opened=[]
            prompts=[]
            def confirm(prompt):
                prompts.append(prompt)
                return "y"
            def dispatch(row):
                v=review_output(row["id"],paths[row["id"]],opened.append,confirm)
                return {"status":v,"visual":v}
            results=gated([{"id":"HEVC"},{"id":"AV1"}],dispatch)
            self.assertEqual(opened,[str(paths["HEVC"]),str(paths["AV1"])])
            self.assertEqual(len(prompts),2)
            self.assertIn("HEVC",prompts[0])
            self.assertIn("AV1",prompts[1])
            self.assertEqual(visual_status(results),"ALL_CASES_PASS")
    def test_rejected_output_stops_batch(self):
        with tempfile.TemporaryDirectory() as root:
            path=Path(root)/"test.mkv"
            path.touch()
            opened=[]
            def dispatch(row):
                v=review_output(row["id"],path,opened.append,lambda _:"n")
                return {"status":v,"visual":v}
            results=gated([{"id":"one"},{"id":"two"}],dispatch)
            self.assertEqual(results[1]["status"],"NOT_RUN")
            self.assertEqual(len(opened),1)
            self.assertEqual(visual_status(results),"FAIL")
    def test_independent_groups(self):
        cases=[{"id":"grain1","group":"grain"},{"id":"grain2","group":"grain"},{"id":"plate1","group":"plate"},{"id":"plate2","group":"plate"}]
        called=[]
        def dispatch(row):
            called.append(row["id"])
            return {"status":"FAIL" if row["id"]=="grain1" else "PASS"}
        self.assertEqual([x["status"] for x in gated(cases,dispatch)],["FAIL","NOT_RUN","PASS","PASS"])
        self.assertEqual(called,["grain1","plate1","plate2"])
    def test_no_assumed_visual_pass(self):
        self.assertEqual(visual_status([{"visual":"PASS"},{"visual":"NOT_RUN"}]),"PARTIAL")
        self.assertEqual(visual_status([{"visual":"NOT_RUN"}]),"NOT_RUN")
        with tempfile.TemporaryDirectory() as root:
            self.assertEqual(review_output("missing",Path(root)/"missing.mkv",lambda _:self.fail("opened missing file"),lambda _:self.fail("confirmed missing file")),"FAIL")
