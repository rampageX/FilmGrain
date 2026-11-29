import json
from pathlib import Path
import subprocess
import sys
import tempfile
import threading
import time
import unittest
import zipfile

import route_benchmark as rb


class RunnerTests(unittest.TestCase):
    def test_manifest_and_selection(self):
        data = rb.load_manifest()
        self.assertEqual(len(data["cases"]), 4)
        self.assertEqual(rb.select_cases(data, ["G05d"], None, None)[0]["case_id"], "G05d")
        with self.assertRaises(ValueError):
            rb.select_cases(data, ["invalid"], None, None)
        with tempfile.TemporaryDirectory() as root:
            p = Path(root) / "cases.json"
            data["cases"][0]["script"] = "../escape.ps1"
            p.write_text(json.dumps(data), encoding="utf-8")
            with self.assertRaises(ValueError):
                rb.load_manifest(p)

    def test_plan_only_no_exe(self):
        p = subprocess.run([sys.executable, str(rb.HERE / "route_benchmark.py"),
                            "--plan-only", "--exe", "nonexistent.exe"],
                           capture_output=True, text=True, check=True)
        report = json.loads(p.stdout)
        self.assertEqual(report["gpu"], "NOT_RUN")
        self.assertTrue(all(c["status"] == "NOT_RUN" for c in report["cases"]))

    def test_thermal(self):
        g = rb.ThermalGate()
        self.assertEqual(g.sample(79, 0), "RUN")
        self.assertEqual(g.sample(80, 1), "WAIT")
        self.assertEqual(g.sample(71, 3), "WAIT")
        self.assertEqual(g.sample(70, 5), "RUN")
        self.assertEqual(g.sample(85, 6, True), "CONTINUE")
        self.assertEqual(g.sample(85, 8, True), "CONTINUE")
        self.assertEqual(g.sample(85, 10, True), "CANCEL")
        self.assertEqual(g.sample(None, 12), "BLOCKED")
        self.assertEqual(g.sample(80, 15), "WAIT")
        self.assertEqual(g.sample(75, 315), "BLOCKED")
        h = rb.ThermalGate()
        self.assertEqual(h.sample(None, 0, True), "CONTINUE")
        self.assertEqual(h.sample(None, 2, True), "CONTINUE")
        self.assertEqual(h.sample(None, 4, True), "CANCEL")
        with self.assertRaises(ValueError):
            rb.ThermalGate(pause=60, resume=70)

    def test_process_and_zip(self):
        with tempfile.TemporaryDirectory(prefix="FGS & ( ) ^ % ! 中文 ") as tmp:
            root = Path(tmp)
            folder = root / "results"
            folder.mkdir()
            f = folder / "child.log"
            c = threading.Event()
            args = [sys.executable, "-c", "import sys; sys.stdout.buffer.write(sys.argv[1].encode('utf-8'))", str(root)]
            self.assertEqual(rb.run_process(args, root, f, 10, c)["status"], "PASS")
            self.assertIn(b"FGS & ( ) ^ % !", f.read_bytes())
            previous = rb.sha256(f)
            fail = rb.run_process([sys.executable, "-c", "raise SystemExit(7)"], root, f, 10, c)
            self.assertEqual(fail["exit_code"], 7)
            self.assertNotEqual(previous, rb.sha256(f))
            slow = [sys.executable, "-c", "import time; time.sleep(30)"]
            self.assertEqual(rb.run_process(slow, root, f, 0.3, c)["reason"], "timeout")
            timer = threading.Timer(0.3, c.set)
            timer.start()
            try:
                self.assertEqual(rb.run_process(slow, root, f, 10, c)["reason"], "cancelled")
            finally:
                timer.cancel()
                timer.join()
            self.assertEqual(rb.run_process(slow, root, f, 10, c)["status"], "NOT_RUN")
            archive = rb.package(folder, {"results": [{"case_id": "G05d", "status": "FAIL"}]})
            with zipfile.ZipFile(archive) as z:
                self.assertEqual(set(z.namelist()), {"summary.json", "child.log"})
                self.assertEqual(json.loads(z.read("summary.json"))["results"][0]["status"], "FAIL")
            self.assertEqual(rb.select_cases(rb.load_manifest(), None, None, folder / "summary.json")[0]["case_id"], "G05d")


if __name__ == "__main__":
    unittest.main()
