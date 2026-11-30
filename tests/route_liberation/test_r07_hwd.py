import unittest
from runtime_smoke import r07_actual_hwd

class R07EvidenceTest(unittest.TestCase):
    def test_real_process_only(self):
        start="[RL R07] bound backend=cuda; PRODUCTION preparation\n[RL R07] actual source injection/remux isolation PASS\n"
        cmd="[Process] args=-loglevel debug -hwaccel cuda -i input.mkv -filter_complex custom_shader_path=__FGS_G05D_a -c:v av1_nvenc\n"
        probe="Format yuv420p chosen by get_format().\nAfter avformat_find_stream_info()\n"
        thread="[vist#0:0/h264 @ 1] [dec:h264 @ 2] Starting thread...\n"
        good="Format cuda chosen by get_format().\nFormat cuda requires hwaccel h264_nvdec initialisation.\n[graph 0 input from stream 0:0 @ 3] w:1920 h:1080 pixfmt:nv12\nInput stream #0:0 (video): 202 packets read (100 bytes); 202 frames decoded; 0 decode errors;\n"
        end="[Process] exit=0\n[Process] args=-i a.ivf -i input.mkv -c:v copy\n[Process] exit=0\n"
        self.assertEqual(r07_actual_hwd(start+cmd+probe+thread+good+end),"cuda")
        self.assertEqual(r07_actual_hwd(start+cmd.replace("av1_nvenc","hevc_nvenc")+probe+thread+good+end),"cuda")
        self.assertEqual(r07_actual_hwd(start+cmd.replace("av1_nvenc","h264_nvenc")+probe+thread+good+end),"cuda")
        d3d_start=start.replace("cuda","d3d11va").replace("PRODUCTION preparation","TEST ONLY; original G05d graph retained")
        d3d_cmd=cmd.replace("-hwaccel cuda","-hwaccel d3d11va")
        d3d_good=good.replace("Format cuda","Format d3d11").replace("h264_nvdec","h264_d3d11va2")
        self.assertEqual(r07_actual_hwd(d3d_start+d3d_cmd+probe+thread+d3d_good+end),"d3d11va")
        for bad in [d3d_start+d3d_cmd+probe+thread+d3d_good.replace("Format d3d11 requires hwaccel h264_d3d11va2 initialisation.\n","")+end,d3d_start+d3d_cmd+probe+thread+good+end,d3d_start+cmd+probe+thread+d3d_good+end,
                    start+good+cmd+end,start+cmd+probe+good+end,
                    start+cmd+thread+good+probe+end,
                    start+cmd+thread+good.replace("0 decode errors","1 decode errors")+end,
                    start+cmd+thread+good+end.replace("-i a.ivf","-hwaccel cuda -i a.ivf"),
                    start+cmd+thread+good+end.replace("[Process] exit=0","[Process] exit=1",1)]:
            with self.assertRaises(ValueError):
                r07_actual_hwd(bad)
