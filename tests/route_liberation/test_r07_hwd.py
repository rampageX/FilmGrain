import unittest
from runtime_smoke import r07_actual_hwd

class R07EvidenceTest(unittest.TestCase):
    def test_real_process_only(self):
        start="[RL R07] bound backend=cuda; TEST ONLY\n[RL R07] actual source injection/remux isolation PASS\n"
        cmd="[Process] args=-loglevel debug -hwaccel cuda -i input.mkv -filter_complex custom_shader_path=__FGS_G05D_a -c:v av1_nvenc\n"
        good="Format cuda chosen by get_format().\n"
        end="[Process] exit=0\n[Process] args=-i a.ivf -i input.mkv -c:v copy\n[Process] exit=0\n"
        self.assertEqual(r07_actual_hwd(start+cmd+good+end),"cuda")
        for bad in [start+good+cmd+end, start+cmd+good+"Format yuv420p chosen by get_format().\n"+end,
                    start+cmd+good+end.replace("-i a.ivf","-hwaccel cuda -i a.ivf"),
                    start+cmd+good+end.replace("[Process] exit=0","[Process] exit=1",1)]:
            with self.assertRaises(ValueError):
                r07_actual_hwd(bad)
