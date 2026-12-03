import unittest
from runtime_smoke import short_sample, verify, verify_packets, verify_r03_packets, actual_route, sdr_grade_defaults, validate_av1_grade_name, cleanup_failed_root
from runtime_batch import gated, validate_plan


def sample(codec="h264", pix="yuv420p"):
    return {"format":{"duration":"8"},"streams":[{"codec_type":"video","codec_name":codec,
      "pix_fmt":pix,"width":1920,"height":1080,"nb_read_frames":"192","color_range":"tv",
      "color_space":"bt709","color_primaries":"bt709","color_transfer":"bt709","field_order":"progressive"}]}


class RuntimeTests(unittest.TestCase):
    def test_powershell_expect_route_whitelist(self):
        from pathlib import Path
        import re
        from runtime_smoke import R03_GRADE, R04_DIGITAL, R09_HDR, R10_PLATE, R21_HDR_OVERLAY, R21_AI_OVERLAY
        text=(Path(__file__).resolve().parent/"Run_RuntimeAdapter.ps1").read_text(encoding="utf-8-sig")
        match=re.search(r"\[ValidateSet\(([^)]*)\)\]\[string\]\$ExpectRoute",text)
        self.assertIsNotNone(match)
        actual=set(re.findall(r"'([^']+)'",match.group(1)))
        expected={"any","plate-direct","plate-existing","lut-cpu","lut-gpu","lut-plate-cpu","lut-plate-gpu","hdr-existing","hdr-direct"} | R21_HDR_OVERLAY | R21_AI_OVERLAY | R03_GRADE | R04_DIGITAL | R09_HDR | R10_PLATE
        self.assertEqual(actual,expected)
        for route in sorted(expected):
            grade=route in {"r04-hevc-grade","r04-hdr-grade-fruc","r04-av1-grade-cpu","r04-av1-grade-gpu-fruc","r04-av1-hdr-grade-cpu","r04-av1-hdr-grade-gpu-fruc","r04-av1-hdr-resize-grade-cpu","r04-av1-hdr-resize-grade-gpu-fruc","r04-av1-hdr-resize-grade-crop-gpu-fruc","r04-av1-hdr-grade-standalone-crop-gpu-fruc","r04-av1-hdr-grade-bars-sub-gpu-fruc"}
            row={"id":"route","source":"x.mkv","label":"candidate","expect_route":route}
            if route.startswith("plate-") or route.startswith("lut-plate-") or route.startswith("r03-") or route.startswith("r09-hevc-hdr-plate") or route.startswith("r10-"):
                row["plate"]="p.mov"
            if route.startswith(("lut-","r03-")) or grade or route=="r09-hevc-hdr-plate-resize-lut" or route=="r10-hevc-plate-lut":
                row["lut"]="x.cube"
            self.assertEqual(validate_plan({"schema":1,"cases":[row]})[0]["expect_route"],route)

    def test_r21_actual_route_signatures(self):
        hdr = "[Process] args=hevc_nvenc libplacebo=tonemapping=spline:range=tv overlay=x=1 -color_range tv -color_trc bt709 -colorspace bt709"
        ai_pc = "[Process] args=hevc_nvenc libplacebo=inputs=2:w=1920:h=1080:format=p010le:range=full hwupload=derive_device=cuda setparams=range=full -color_range pc -color_trc bt709 -colorspace bt709"
        ai_tv = "[Process] args=hevc_nvenc libplacebo=inputs=2:w=1920:h=1080:format=p010le:range=limited hwupload=derive_device=cuda setparams=range=limited -color_range tv -color_trc bt709 -colorspace bt709"
        self.assertEqual(actual_route(hdr, "hdr-pc-overlay"), "R21_HDR_PQ_TO_SDR_OVERLAY")
        self.assertEqual(actual_route(hdr, "hdr-tv-overlay"), "R21_HDR_PQ_TO_SDR_OVERLAY")
        self.assertEqual(actual_route(ai_pc, "r21-ai-pc-overlay"), "R21_NVENC_AI_S4_OVERLAY_PC")
        self.assertEqual(actual_route(ai_tv, "r21-ai-tv-overlay"), "R21_NVENC_AI_S4_OVERLAY_TV")
        # Production logs serialize every argument in quotes, including option/value pairs.
        quoted_hdr = '[Process] args="-c:v" "hevc_nvenc" "-filter_complex" "[0:v]libplacebo=tonemapping=spline:format=p010le,overlay=x=1[v]" "-color_range" "tv" "-color_trc" "bt709" "-colorspace" "bt709"'
        quoted_ai_pc = '[Process] args="-c:v" "hevc_nvenc" "-filter_complex" "[0:v]libplacebo=inputs=2:w=1920:h=1080:format=p010le:range=full,hwupload=derive_device=cuda,setparams=range=full[v]" "-color_range" "pc" "-color_trc" "bt709" "-colorspace" "bt709"'
        quoted_ai_tv = quoted_ai_pc.replace("range=full", "range=limited").replace('"pc"', '"tv"')
        self.assertEqual(actual_route(quoted_hdr, "hdr-pc-overlay"), "R21_HDR_PQ_TO_SDR_OVERLAY")
        self.assertEqual(actual_route(quoted_ai_pc, "r21-ai-pc-overlay"), "R21_NVENC_AI_S4_OVERLAY_PC")
        self.assertEqual(actual_route(quoted_ai_tv, "r21-ai-tv-overlay"), "R21_NVENC_AI_S4_OVERLAY_TV")
        for bad, route in ((hdr.replace("overlay=x=1", ""), "hdr-pc-overlay"),
                           (ai_pc.replace("libplacebo=inputs=2:", "overlay_vulkan="), "r21-ai-pc-overlay"),
                           (ai_pc.replace("libplacebo=inputs=2:", ""), "r21-ai-pc-overlay"),
                           (ai_tv.replace("-color_range tv", "-color_range pc"), "r21-ai-tv-overlay"),
                           (quoted_hdr.replace('"tv"', '"pc"'), "hdr-pc-overlay"),
                           (quoted_ai_tv.replace("libplacebo=inputs=2:", "overlay_vulkan="), "r21-ai-tv-overlay"),
                           (quoted_ai_tv.replace('"tv"', '"pc"'), "r21-ai-tv-overlay")):
            with self.assertRaises(ValueError):
                actual_route(bad, route)

    def test_r22_hlg_overlay_signal(self):
        for signal in ("pc", "tv"):
            route = "hdr-hlg-" + signal + "-overlay"
            src = sample("hevc", "yuv420p10le")
            src["streams"][0].update(color_transfer="arib-std-b67", color_range=signal)
            tag = "setparams=range=" + signal + ":color_primaries=bt2020:color_trc=arib-std-b67:colorspace=bt2020nc"
            log = '[Process] args="-c:v" "hevc_nvenc" "' + tag + ',libplacebo=tonemapping=spline:format=p010le,overlay=x=1" "-color_range" "tv" "-color_trc" "bt709" "-colorspace" "bt709"'
            self.assertEqual(actual_route(log, route, src), "R22_HDR_HLG_TO_SDR_OVERLAY")
            for bad in (log.replace("arib-std-b67", "smpte2084"), log.replace("overlay=x=1", "null")):
                with self.assertRaises(ValueError):
                    actual_route(bad, route, src)
            src["streams"][0]["color_range"] = "tv" if signal == "pc" else "pc"
            with self.assertRaises(ValueError):
                actual_route(log, route, src)

    def test_r22_piped_encoder_observer(self):
        # The two record prefixes are emitted by BridgeExecutionCore.RunPipe.
        from runtime_smoke import actual_encoder_commands
        cwd = r"H:\Tester & ( ) ^ % ! -=\中文 args=目录"
        producer = '[Process] producer_cwd=' + cwd + ' args="-c:v" "hevc_nvenc"'
        prefix = '[Process] encoder_cwd=' + cwd + ' args='
        for signal, wanted_range in (("pc", "full"), ("tv", "limited")):
            route = "r21-ai-" + signal + "-overlay"
            args = ('"-c:v" "hevc_nvenc" "-filter_complex" '
                    '"[0:v]libplacebo=inputs=2:w=1920:h=1080:format=p010le:range=' + wanted_range +
                    ',hwupload=derive_device=cuda,setparams=range=' + wanted_range + '[v]" '
                    '"-color_range" "' + signal + '" "-color_trc" "bt709" "-colorspace" "bt709"')
            encoder = prefix + args
            log = producer + "\r\n" + encoder + "\r\n[Process] encoder_exit=0 producer_exit=0"
            self.assertEqual(actual_encoder_commands(log, "hevc_nvenc"), [args])
            unquoted = args.replace('"', '')
            self.assertEqual(actual_encoder_commands(prefix + unquoted, "hevc_nvenc"), [unquoted])
            self.assertEqual(actual_route(log, route), "R21_NVENC_AI_S4_OVERLAY_" + signal.upper())
            for bad in (producer, producer + "\n" + encoder.replace('"hevc_nvenc"', '"copy"'),
                        log + "\n" + encoder, log + "\n[Process] args=" + args,
                        "plan: " + encoder, "[pipe producer] " + encoder,
                        log.replace("libplacebo=inputs=2:", "overlay_vulkan=")):
                with self.assertRaises(ValueError):
                    actual_route(bad, route)
        # A codec name or filter in the cwd/filename is not a codec option.
        for args in ('"-i" "hevc_nvenc.mkv" "-c:v" "copy"', '"-c:v" "hevc_nvenc_other"'):
            self.assertEqual(actual_encoder_commands(prefix + args, "hevc_nvenc"), [])
        # The shared R10 observer accepts pipe encoders without changing its graph gate.
        route = "r10-h264-plate"
        args = '"-c:v" "h264_nvenc" "[basevk][grainvk]blend_vulkan=all_mode=overlay:all_opacity=0.8,select=\'isnan(prev_selected_pts)+gt(pts,prev_selected_pts)\',hwdownload,format=p010le"'
        log = "[RL R10] pre-encode actual prepared graph PASS: " + route + "\n" + prefix + args
        self.assertEqual(actual_route(log, route), "R10_H264_PLATE")
        with self.assertRaises(ValueError):
            actual_route(log.replace("hwdownload,format=p010le", "hwupload=derive_device=cuda"), route)

    def test_r21_ai_pair_based_double_cadence(self):
        src = sample("hevc", "yuv420p")
        dst = sample("hevc", "yuv420p10le")
        src["streams"][0].update(avg_frame_rate="24/1", nb_read_frames="48")
        dst["streams"][0].update(avg_frame_rate="48/1", nb_read_frames="95")
        self.assertEqual(verify(src, dst, False, "r21-ai-pc-overlay")["format_and_frame_count"], "PASS")
        for count in ("96", "94"):
            dst["streams"][0]["nb_read_frames"] = count
            with self.assertRaisesRegex(ValueError, "frame count/scan mismatch"):
                verify(src, dst, False, "r21-ai-pc-overlay")
        dst["streams"][0].update(nb_read_frames="95", field_order="tb")
        with self.assertRaisesRegex(ValueError, "frame count/scan mismatch"):
            verify(src, dst, False, "r21-ai-pc-overlay")

    def test_r10_actual_plate_routes(self):
        route="r10-h264-plate"
        g="[basevk][grainvk]blend_vulkan=all_mode=overlay:all_opacity=0.8,select='isnan(prev_selected_pts)+gt(pts,prev_selected_pts)',hwdownload,format=p010le"
        log="[RL R10] pre-encode actual prepared graph PASS: "+route+"\n[Process] args=h264_nvenc "+g
        self.assertEqual(actual_route(log,route),"R10_H264_PLATE")
        for bad in (log.replace(",select='isnan(prev_selected_pts)+gt(pts,prev_selected_pts)'",""),log+"\ndrop_frames=1",log.replace("hwdownload,format=p010le","hwupload=derive_device=cuda")):
            with self.assertRaises(ValueError):actual_route(bad,route)
        validate_av1_grade_name("source_HEVC_FAST_FG_Kodak_STR80_G.mkv","r10-hevc-plate-lut")
        with self.assertRaises(ValueError):validate_av1_grade_name("source_HEVC_FAST_FG_Kodak_STR80_C.mkv","r10-hevc-plate-lut")

    def test_r10_strict_field_cadence(self):
        src=sample()
        dst=sample("hevc","yuv420p10le")
        src["streams"][0].update(field_order="tb",avg_frame_rate="25/1")
        dst["streams"][0].update(avg_frame_rate="50/1",nb_read_frames="384",time_base="1/1000")
        self.assertEqual(verify(src,dst,False,"r10-hevc-plate-field")["format_and_frame_count"],"PASS")
        dst["streams"][0]["nb_read_frames"]="383"
        with self.assertRaises(ValueError):verify(src,dst,False,"r10-hevc-plate-field")
        dst["streams"][0].update(nb_read_frames="384",field_order="tb")
        with self.assertRaises(ValueError):verify(src,dst,False,"r10-hevc-plate-field")

    def test_r09_actual_hdr_routes(self):
        hdr=sample("hevc","yuv420p10le")
        hdr["streams"][0].update(color_space="bt2020nc",color_primaries="bt2020",color_transfer="arib-std-b67")
        for codec in ("hevc","av1"):
            route="r09-"+codec+"-hdr-grain"
            log="[RL R09] pre-encode actual prepared graph PASS: "+route+"\n[Process] args="+codec+"_nvenc -pix_fmt p010le [seedsrc]scale=2560:1440:flags=neighbor,format=yuv420p,lutyuv=y=128:u=128:v=128,noise=x;[yout][ub][vb]mergeplanes=x"
            self.assertEqual(actual_route(log,route,hdr),"R09_HDR_FUSED_"+codec.upper())
            with self.assertRaises(ValueError):actual_route(log.replace("flags=neighbor","flags=bilinear"),route,hdr)
            with self.assertRaises(ValueError):actual_route(log.splitlines()[1],route,hdr)
        route="r09-hevc-hdr-plate"
        log="[RL R09] pre-encode actual prepared graph PASS: "+route+"\n[Process] args=hevc_nvenc disable_multiplane=1,disable_host_image_copy=1 blend_vulkan=all_mode=overlay,select='isnan(prev_selected_pts)+gt(pts,prev_selected_pts)',setparams=range=tv:color_primaries=bt2020:color_trc=arib-std-b67:colorspace=bt2020nc,hwupload=derive_device=cuda"
        self.assertEqual(actual_route(log,route,hdr),"R09_HDR_PLATE_DIRECT")
        with self.assertRaises(ValueError):actual_route(log.replace(",select='isnan(prev_selected_pts)+gt(pts,prev_selected_pts)'",""),route,hdr)
        with self.assertRaises(ValueError):actual_route(log.replace("range=tv","range=pc"),route,hdr)
        with self.assertRaises(ValueError):actual_route(log+" -pix_fmt p010le",route,hdr)

    def test_grade_output_names_match_adapter(self):
        from pathlib import Path
        adapter=(Path(__file__).resolve().parent/"RouteRuntimeAdapter.cs").read_text(encoding="utf-8-sig")
        for route in ("r04-av1-hdr-grade-bars-sub-gpu-fruc","r04-av1-hdr-grade-gpu-fruc","r04-av1-hdr-grade-cpu","r04-av1-grade-gpu-fruc","r04-av1-grade-cpu","r04-av1-hdr-resize-grade-cpu","r04-av1-hdr-resize-grade-gpu-fruc","r04-av1-hdr-resize-grade-crop-gpu-fruc","r04-av1-hdr-grade-standalone-crop-gpu-fruc"):
            suffix=("_C_SDR_Mobius" if route.endswith("-cpu") else "_G_SDR_Hable") if "-hdr-" in route else ("_C" if route.endswith("-cpu") else "_G")
            if "-bars-sub-" in route:suffix+="_SUB"
            self.assertIn('"'+suffix+'.mkv"',adapter)
            validate_av1_grade_name("sample_CC_abcdef"+suffix+".mkv",route)
            for bad in ("sample"+suffix+".mkv","sample_CC_abcdef"+(suffix.replace("_SUB","") if "-bars-sub-" in route else suffix+"_SUB")+".mkv"):
                with self.assertRaises(ValueError):validate_av1_grade_name(bad,route)

    def test_preserve_successful_encode_on_validation_failure(self):
        from pathlib import Path
        import tempfile
        with tempfile.TemporaryDirectory() as tmp:
            root=Path(tmp)/"isolated & ( ) ^ % !"
            root.mkdir()
            output=root/"output.mkv";output.write_bytes(b"completed")
            cleanup_failed_root(root,{"process":{"status":"PASS"},"error":"naming failure"})
            self.assertEqual(output.read_bytes(),b"completed")
            cleanup_failed_root(root,{"process":{"status":"FAIL"}})
            self.assertFalse(root.exists())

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

    def test_hdr_smoke(self):
        a,b=sample("ffv1","yuv420p"),sample("hevc","yuv420p10le")
        a["streams"][0].update(color_range="pc",color_space="bt2020nc",color_primaries="bt2020",color_transfer="smpte2084",sample_aspect_ratio="4:3")
        b["streams"][0]["sample_aspect_ratio"]="4:3"
        self.assertFalse(short_sample(a))
        self.assertTrue(short_sample(a,True))
        self.assertEqual(verify(a,b,True)["sar"],"PASS")
        with self.assertRaises(ValueError):verify(a,b)
        b["streams"][0]["color_range"]="pc"
        with self.assertRaises(ValueError):verify(a,b,True)
        base="[Process] args=hevc_nvenc libplacebo=tonemapping=spline:color_trc=bt709:range=tv:format=p010le: "
        self.assertEqual(actual_route(base+"hwdownload","hdr-existing"),"HDR_VULKAN_DOWNLOAD_EXISTING")
        self.assertEqual(actual_route(base+"hwupload=derive_device=cuda disable_multiplane=1,disable_host_image_copy=1","hdr-direct"),"HDR_VULKAN_CUDA_DIRECT")
        with self.assertRaises(ValueError):actual_route(base+"hwdownload","hdr-direct")

    def test_r03_grade(self):
        a,b=sample(),sample("hevc","yuv420p10le")
        a["streams"][0].update(color_transfer="arib-std-b67",color_primaries="bt2020",color_space="bt2020nc",avg_frame_rate="50/1",nb_read_frames="400")
        b["streams"][0].update(width=1280,height=720,avg_frame_rate="100/1",nb_read_frames="800")
        self.assertEqual(verify(a,b,True,"r03-fruc-grade")["format_and_frame_count"],"PASS")
        with self.assertRaises(ValueError):verify(a,b,True,"r03-cpu-tone-grade")
        log="[RL R03] pre-encode actual prepared graph PASS: r03-fruc-grade\n[Color grade] 33³ composed LUT\n[Process] args=hevc_nvenc fruc_vulkan= libplacebo=w=1280:h=720 lut_type=normalized blend_vulkan hwupload=derive_device=cuda output_CC_.mkv"
        self.assertEqual(actual_route(log,"r03-fruc-grade"),"R03_FRUC_GRADE_DIRECT")
        with self.assertRaises(ValueError):actual_route(log.replace("hwupload=derive_device=cuda","hwdownload"),"r03-fruc-grade")
        row={"id":"x","label":"candidate","source":"x","plate":"p","lut":"l","expect_route":"r03-fruc-grade"}
        self.assertEqual(validate_plan({"schema":1,"cases":[row]}),[row])
        del row["plate"]
        with self.assertRaises(ValueError):validate_plan({"schema":1,"cases":[row]})
        a["streams"][0].update(index=0,time_base="1/1000")
        b["streams"][0].update(index=0,time_base="1/1000")
        ap=[{"stream_index":0,"pts":20*i,"dts":20*i} for i in range(4)]
        bp=[{"stream_index":0,"pts":10*i,"dts":10*i} for i in range(8)]
        self.assertEqual(verify_r03_packets(a,b,ap,bp,"r03-fruc-grade")["packet_timeline"],"PASS")
        bp[4]["pts"]=35
        with self.assertRaises(ValueError):verify_r03_packets(a,b,ap,bp,"r03-fruc-grade")

    def test_r04_digital(self):
        a,b=sample(),sample("h264","yuv420p")
        a["streams"][0].update(avg_frame_rate="24/1",color_space="unknown")
        b["streams"][0].update(avg_frame_rate="48/1",nb_read_frames="384")
        self.assertEqual(verify(a,b,False,"r04-h264-fruc")["format_and_frame_count"],"PASS")
        b["streams"][0]["color_space"]="smpte170m"
        with self.assertRaises(ValueError):verify(a,b,False,"r04-h264-fruc")
        log="[RL R04] pre-encode actual prepared graph PASS: r04-h264-fruc\n[Process] args=h264_nvenc disable_multiplane=1,disable_host_image_copy=1 fruc_vulkan= hwdownload,format=nv12, custom_shader_path=__FGS_G05D_x.hook hwupload=derive_device=cuda,scale_cuda=format=nv12"
        self.assertEqual(actual_route(log,"r04-h264-fruc"),"R04_DIGITAL_H264_FRUC_DIRECT")
        with self.assertRaises(ValueError):actual_route(log.replace("scale_cuda=format=nv12","hwdownload"),"r04-h264-fruc")
        row={"id":"digital","label":"candidate","source":"x","expect_route":"r04-h264-fruc"}
        self.assertEqual(validate_plan({"schema":1,"cases":[row]}),[row])
        row["plate"]="p"
        with self.assertRaises(ValueError):validate_plan({"schema":1,"cases":[row]})
    def test_r04_mkv_fraction_regression(self):
        a,b=sample("av1","yuv420p10le"),sample("h264","yuv420p")
        a["streams"][0].update(index=0,avg_frame_rate="30000/1001",nb_read_frames="240",time_base="1/1000")
        b["streams"][0].update(index=0,avg_frame_rate="19001/317",nb_read_frames="480",time_base="1/1000")
        self.assertEqual(verify(a,b,False,"r04-h264-fruc")["format_and_frame_count"],"PASS")
        ap=[{"stream_index":0,"pts":round(i*1001/30)} for i in range(240)]
        bp=[{"stream_index":0,"pts":round(i*1001/60)} for i in range(480)]
        self.assertEqual(verify_r03_packets(a,b,ap,bp,"r04-h264-fruc")["packet_timeline"],"PASS")
        bp[200]["pts"]+=5
        with self.assertRaises(ValueError):verify_r03_packets(a,b,ap,bp,"r04-h264-fruc")
        b["streams"][0]["avg_frame_rate"]="60/1"
        with self.assertRaises(ValueError):verify(a,b,False,"r04-h264-fruc")
        b["streams"][0].update(avg_frame_rate="19001/317",nb_read_frames="470")
        with self.assertRaises(ValueError):verify(a,b,False,"r04-h264-fruc")
    def test_r04_grade(self):
        row={"id":"grade","label":"candidate","source":"x","lut":"l","expect_route":"r04-hevc-grade"}
        self.assertEqual(validate_plan({"schema":1,"cases":[row]}),[row])
        log="[RL R04] pre-encode actual prepared graph PASS: r04-hevc-grade\n[Color grade] 33³ composed LUT\n[Process] args=hevc_nvenc disable_multiplane=1,disable_host_image_copy=1 lut3d=file=l:interp=tetrahedral custom_shader_path=__FGS_G05D_x.hook hwupload=derive_device=cuda output_CC_.mkv"
        self.assertEqual(actual_route(log,"r04-hevc-grade"),"R04_DIGITAL_HEVC_GRADE_DIRECT")
        with self.assertRaises(ValueError):actual_route(log.replace("lut3d=","lut_type=normalized"),"r04-hevc-grade")
        del row["lut"]
        with self.assertRaises(ValueError):validate_plan({"schema":1,"cases":[row]})
    def test_r04_hdr_av1(self):
        a,b=sample(),sample("hevc","yuv420p10le")
        a["streams"][0].update(color_transfer="arib-std-b67",color_space="bt2020nc",color_primaries="bt2020",avg_frame_rate="50/1")
        b["streams"][0].update(avg_frame_rate="100/1",nb_read_frames="384")
        self.assertEqual(verify(a,b,True,"r04-hdr-grade-fruc")["format_and_frame_count"],"PASS")
        hlog="[RL R04] pre-encode actual prepared graph PASS: r04-hdr-grade-fruc\n[Color grade] 33³ composed LUT\n[Process] args=hevc_nvenc disable_multiplane=1,disable_host_image_copy=1 libplacebo=tonemapping=hable: sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL fruc_vulkan= lut_type=normalized hwdownload,format=p010le,format=yuv420p,hwupload,libplacebo=format=p010le:custom_shader_path=__FGS_G05D_x.hook hwupload=derive_device=cuda \"C:\\R04 & ( ) ^ % !\\hlg_HEVC_FAST_CQ21_FRUC100_FG_DG55_LUT_VEL_Warm_Film_75_CC_87ab19ae5aba_G_SDR_Hable.mkv\""
        self.assertEqual(actual_route(hlog,"r04-hdr-grade-fruc"),"R04_DIGITAL_HEVC_FRUC_HDR_GPU_GRADE_DIRECT")
        with self.assertRaises(ValueError):actual_route(hlog.replace("format=yuv420p","format=p010le"),"r04-hdr-grade-fruc")
        for bad in ("_G.mkv","_C_SDR_Hable.mkv"):
            with self.assertRaises(ValueError):actual_route(hlog.replace("_G_SDR_Hable.mkv",bad),"r04-hdr-grade-fruc")
        avlog="[RL R04] pre-encode actual prepared graph PASS: r04-av1\n[Process] args=av1_nvenc disable_multiplane=1,disable_host_image_copy=1 custom_shader_path=__FGS_G05D_x.hook hwupload=derive_device=cuda,setpts=PTS-STARTPTS[vout] -highbitdepth 1 -f ivf out.ivf"
        self.assertEqual(actual_route(avlog,"r04-av1"),"R04_DIGITAL_AV1_DIRECT")
        with self.assertRaises(ValueError):actual_route(avlog.replace("-f ivf","-f matroska"),"r04-av1")
        self.assertEqual(verify(sample(),sample("av1","yuv420p10le"),False,"r04-av1")["format_and_frame_count"],"PASS")
    def test_r05_av1_fruc(self):
        a,b=sample("av1","yuv420p10le"),sample("av1","yuv420p10le")
        a["streams"][0].update(index=0,avg_frame_rate="30000/1001",nb_read_frames="240",time_base="1/1000")
        b["streams"][0].update(index=0,avg_frame_rate="19001/317",nb_read_frames="480",time_base="1/1000")
        self.assertEqual(verify(a,b,False,"r04-av1-fruc")["format_and_frame_count"],"PASS")
        ap=[{"stream_index":0,"pts":round(i*1001/30)} for i in range(240)]
        bp=[{"stream_index":0,"pts":round(i*1001/60)} for i in range(480)]
        self.assertEqual(verify_r03_packets(a,b,ap,bp,"r04-av1-fruc")["packet_timeline"],"PASS")
        log='[RL R04] pre-encode actual prepared graph PASS: r04-av1-fruc\n[Process] args="-c:v" "av1_nvenc" disable_multiplane=1,disable_host_image_copy=1 fruc_vulkan= hwdownload,format=nv12,format=yuv420p,settb=expr=1/1000,format=yuv420p,hwupload,libplacebo=format=p010le:custom_shader_path=__FGS_G05D_x.hook,hwupload=derive_device=cuda[vout] "-highbitdepth" "1" "-enc_time_base:v" "1001/60000" "-fps_mode:v" "passthrough" "-f" "ivf" "out.ivf"'
        self.assertEqual(actual_route(log,"r04-av1-fruc"),"R04_DIGITAL_AV1_FRUC_DIRECT")
        for bad in ("settb=expr=1/1000","-enc_time_base:v","hwupload=derive_device=cuda"):
            with self.assertRaises(ValueError):actual_route(log.replace(bad,"invalid"),"r04-av1-fruc")
        row={"id":"av1fruc","label":"candidate","source":"x","expect_route":"r04-av1-fruc"}
        self.assertEqual(validate_plan({"schema":1,"cases":[row]}),[row])
    def test_r05_hdr_av1(self):
        a,b=sample("hevc","yuv420p10le"),sample("av1","yuv420p10le")
        a["streams"][0].update(color_transfer="arib-std-b67",color_primaries="bt2020",color_space="bt2020nc",avg_frame_rate="50/1",nb_read_frames="403",time_base="1/1000")
        b["streams"][0].update(avg_frame_rate="100/1",nb_read_frames="806",time_base="1/1000")
        self.assertEqual(verify(a,b,True,"r04-av1-hdr-fruc")["format_and_frame_count"],"PASS")
        for route,pre in [("r04-av1-hdr-fruc","libplacebo=tonemapping=hable:color_trc=bt709,sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL,fruc_vulkan=,hwdownload,format=nv12,format=yuv420p,settb=expr=1/1000,"),("r04-av1-hdr","tonemap=tonemap=mobius,sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL,")]:
            log="[RL R04] pre-encode actual prepared graph PASS: "+route+"\n[Process] args=av1_nvenc disable_multiplane=1,disable_host_image_copy=1 "+pre+"format=yuv420p,hwupload,libplacebo=format=p010le:custom_shader_path=__FGS_G05D_x.hook,hwupload=derive_device=cuda,setpts=PTS-STARTPTS"+("" if route.endswith("-fruc") else ",setpts=PTS-STARTPTS")+"[vout] -highbitdepth 1 -enc_time_base:v 1/100 -fps_mode:v passthrough -f ivf out.ivf"
            self.assertEqual(actual_route(log,route),"R04_DIGITAL_AV1"+("_FRUC" if route.endswith("-fruc") else "")+"_HDR_SDR_DIRECT")
            with self.assertRaises(ValueError):actual_route(log.replace("sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL","null"),route)
    def test_r05_av1_grade(self):
        head="[Color grade] 33³ composed LUT\n[RL R04] pre-encode actual prepared graph PASS: "
        tail="format=yuv420p,hwupload,libplacebo=format=p010le:custom_shader_path=__FGS_G05D_x.hook,hwupload=derive_device=cuda"
        for route,pre,clock,suffix in [
            ("r04-av1-grade-cpu","format=gbrp16le,lut3d=file=test.cube:interp=tetrahedral,",",setpts=PTS-STARTPTS[vout]","_GRADE"),
            ("r04-av1-grade-gpu-fruc","fruc_vulkan=,hwdownload,format=nv12,format=yuv420p,settb=expr=1/1000,format=p010le,setparams=range=limited,hwupload,libplacebo=lut=test.cube:lut_type=normalized,hwdownload,format=p010le,","[vout]","_FRUC_GPU_GRADE")]:
            log=head+route+"\n[Process] args=av1_nvenc disable_multiplane=1,disable_host_image_copy=1 "+pre+tail+clock+" -highbitdepth 1 -enc_time_base:v 1001/60000 -fps_mode:v passthrough -f ivf out.ivf"
            self.assertEqual(actual_route(log,route),"R04_DIGITAL_AV1"+suffix+"_DIRECT")
            self.assertEqual(validate_plan({"schema":1,"cases":[{"id":"grade","label":"candidate","source":"s.mkv","lut":"x.cube","expect_route":route}]})[0]["expect_route"],route)
            with self.assertRaises(ValueError):actual_route(log.replace("hwupload=derive_device=cuda","hwdownload"),route)
            with self.assertRaises(ValueError):actual_route(log.replace("interp=tetrahedral","interp=invalid").replace("lut_type=normalized","lut_type=invalid"),route)
    def test_r05_av1_hdr_grade(self):
        head="[Color grade] 33³ composed LUT\n[RL R04] pre-encode actual prepared graph PASS: "
        tail="format=yuv420p,hwupload,libplacebo=format=p010le:custom_shader_path=__FGS_G05D_x.hook,hwupload=derive_device=cuda"
        for route,pre,clock,suffix in [
            ("r04-av1-hdr-grade-cpu","tonemap=tonemap=mobius,sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL,format=gbrp16le,lut3d=file=test.cube:interp=tetrahedral,",",setpts=PTS-STARTPTS,setpts=PTS-STARTPTS[vout]","_GRADE"),
            ("r04-av1-hdr-grade-gpu-fruc","libplacebo=tonemapping=hable:color_trc=bt709,sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL,fruc_vulkan=,hwdownload,format=nv12,format=yuv420p,settb=expr=1/1000,format=p010le,setparams=range=limited,hwupload,libplacebo=lut=test.cube:lut_type=normalized,hwdownload,format=p010le,",",setpts=PTS-STARTPTS[vout]","_FRUC_GPU_GRADE")]:
            log=head+route+"\n[Process] args=av1_nvenc disable_multiplane=1,disable_host_image_copy=1 "+pre+tail+clock+" -highbitdepth 1 -enc_time_base:v 1/100 -fps_mode:v passthrough -f ivf out.ivf"
            self.assertEqual(actual_route(log,route),"R04_DIGITAL_AV1"+suffix+"_HDR_SDR_DIRECT")
            self.assertEqual(validate_plan({"schema":1,"cases":[{"id":"grade","label":"candidate","source":"h.mkv","lut":"x.cube","expect_route":route}]})[0]["expect_route"],route)
            for bad in [log.replace("sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL","null"),log.replace("interp=tetrahedral","interp=invalid").replace("lut_type=normalized","lut_type=invalid"),log.replace("hwupload=derive_device=cuda","hwdownload")]:
                with self.assertRaises(ValueError):actual_route(bad,route)
    def test_r06_av1_hdr_resize(self):
        source=sample("hevc","yuv420p10le")
        source["streams"][0].update(color_transfer="arib-std-b67",color_primaries="bt2020",color_space="bt2020nc",avg_frame_rate="50/1",nb_read_frames="400",sample_aspect_ratio="1:1")
        output=sample("av1","yuv420p10le")
        v=output["streams"][0]
        v.update(width=1280,height=720,avg_frame_rate="100/1",nb_read_frames="800",time_base="1/1000",sample_aspect_ratio="1:1")
        self.assertEqual(verify(source,output,True,"r04-av1-hdr-resize-grade-gpu-fruc")["format_and_frame_count"],"PASS")
        v.update(avg_frame_rate="50/1",nb_read_frames="400")
        self.assertEqual(verify(source,output,True,"r04-av1-hdr-resize-grade-cpu")["format_and_frame_count"],"PASS")
        v["width"]=1920
        with self.assertRaises(ValueError):verify(source,output,True,"r04-av1-hdr-resize-grade-cpu")
        v.update(width=1280,sample_aspect_ratio="4:3")
        with self.assertRaises(ValueError):verify(source,output,True,"r04-av1-hdr-resize-grade-cpu")
        scale="format=yuv420p10le,hwupload,libplacebo=w=1280:h=720,hwdownload,format=yuv420p10le,setsar=1,"
        tail="format=yuv420p,hwupload,libplacebo=format=p010le:custom_shader_path=__FGS_G05D_x.hook,hwupload=derive_device=cuda"
        head="[Color grade] 33³ composed LUT\n[RL R04] pre-encode actual prepared graph PASS: "
        for route,pre,clock,suffix in [
            ("r04-av1-hdr-resize-grade-cpu","tonemap=tonemap=mobius,sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL,"+scale+"format=gbrp16le,lut3d=file=test.cube:interp=tetrahedral,",",setpts=PTS-STARTPTS,setpts=PTS-STARTPTS[vout]","_GRADE"),
            ("r04-av1-hdr-resize-grade-gpu-fruc","libplacebo=tonemapping=hable:color_trc=bt709,sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL,fruc_vulkan=,hwdownload,format=nv12,format=yuv420p,settb=expr=1/1000,"+scale+"format=p010le,setparams=range=limited,hwupload,libplacebo=lut=test.cube:lut_type=normalized,hwdownload,format=p010le,",",setpts=PTS-STARTPTS[vout]","_FRUC_GPU_GRADE")]:
            log=head+route+"\n[Process] args=av1_nvenc disable_multiplane=1,disable_host_image_copy=1 "+pre+tail+clock+" -highbitdepth 1 -enc_time_base:v 1/100 -fps_mode:v passthrough -f ivf out.ivf"
            self.assertEqual(actual_route(log,route),"R04_DIGITAL_AV1"+suffix+"_HDR_SDR_RESIZE_DIRECT")
            for bad in [log.replace("w=1280:h=720","w=1920:h=1080"),log.replace("setsar=1,","")]:
                with self.assertRaises(ValueError):actual_route(bad,route)

    def test_r06_av1_hdr_resize_crop(self):
        route="r04-av1-hdr-resize-grade-crop-gpu-fruc"
        source=sample("hevc","yuv420p10le")
        source["streams"][0].update(color_transfer="arib-std-b67",color_primaries="bt2020",color_space="bt2020nc",avg_frame_rate="50/1",nb_read_frames="400",sample_aspect_ratio="1:1")
        output=sample("av1","yuv420p10le")
        output["streams"][0].update(width=1264,height=696,avg_frame_rate="100/1",nb_read_frames="800",time_base="1/1000",sample_aspect_ratio="1:1")
        self.assertEqual(verify(source,output,True,route)["format_and_frame_count"],"PASS")
        output["streams"][0]["height"]=720
        with self.assertRaises(ValueError):verify(source,output,True,route)
        scale="format=yuv420p10le,hwupload,libplacebo=w=1280:h=720,hwdownload,format=yuv420p10le,"
        exact="format=yuv444p10le,crop=w=1264:h=696:x=7:y=11:exact=1,format=yuv420p10le,"
        graph="libplacebo=tonemapping=hable:color_trc=bt709,sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL,fruc_vulkan=,hwdownload,format=nv12,format=yuv420p,settb=expr=1/1000,"+scale+exact+"setsar=1,format=p010le,setparams=range=limited,hwupload,libplacebo=lut=test.cube:lut_type=normalized,hwdownload,format=p010le,format=yuv420p,hwupload,libplacebo=format=p010le:custom_shader_path=__FGS_G05D_x.hook,hwupload=derive_device=cuda,setpts=PTS-STARTPTS[vout]"
        log="[Color grade] 33³ composed LUT\n[RL R04] pre-encode actual prepared graph PASS: "+route+"\n[Process] args=av1_nvenc disable_multiplane=1,disable_host_image_copy=1 "+graph+" -highbitdepth 1 -enc_time_base:v 1/100 -fps_mode:v passthrough -f ivf out.ivf"
        self.assertEqual(actual_route(log,route),"R04_DIGITAL_AV1_FRUC_GPU_GRADE_HDR_SDR_RESIZE_CROP_DIRECT")
        for bad in [log.replace(exact,""),log.replace("format=yuv444p10le,crop=","crop="),log.replace("x=7:y=11","x=8:y=12")]:
            with self.assertRaises(ValueError):actual_route(bad,route)

    def test_r06_av1_standalone_crop(self):
        route="r04-av1-hdr-grade-standalone-crop-gpu-fruc"
        source=sample("hevc","yuv420p10le")
        source["streams"][0].update(color_transfer="arib-std-b67",color_primaries="bt2020",color_space="bt2020nc",avg_frame_rate="50/1",nb_read_frames="400",sample_aspect_ratio="1:1")
        output=sample("av1","yuv420p10le")
        output["streams"][0].update(width=1904,height=1056,avg_frame_rate="100/1",nb_read_frames="800",time_base="1/1000",sample_aspect_ratio="1:1")
        self.assertEqual(verify(source,output,True,route)["format_and_frame_count"],"PASS")
        output["streams"][0]["width"]=1920
        with self.assertRaises(ValueError):verify(source,output,True,route)
        crop=",crop=w=1904:h=1056:x=8:y=12:exact=1"
        graph="libplacebo=tonemapping=hable:color_trc=bt709,sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL,fruc_vulkan=,hwdownload,format=nv12,format=yuv420p,settb=expr=1/1000,format=p010le,setparams=range=limited,hwupload,libplacebo=lut=test.cube:lut_type=normalized,hwdownload,format=p010le,format=yuv420p"+crop+",hwupload,libplacebo=format=p010le:custom_shader_path=__FGS_G05D_x.hook,hwupload=derive_device=cuda,setpts=PTS-STARTPTS[vout]"
        log="[Color grade] 33³ composed LUT\n[RL R04] pre-encode actual prepared graph PASS: "+route+"\n[Process] args=av1_nvenc disable_multiplane=1,disable_host_image_copy=1 "+graph+" -highbitdepth 1 -enc_time_base:v 1/100 -fps_mode:v passthrough -f ivf out.ivf"
        self.assertEqual(actual_route(log,route),"R04_DIGITAL_AV1_FRUC_GPU_GRADE_HDR_SDR_CROP_DIRECT")
        for bad in [log.replace(crop,""),log.replace("x=8:y=12","x=9:y=12"),log.replace("format=yuv420p"+crop,crop[1:]+",format=yuv420p")]:
            with self.assertRaises(ValueError):actual_route(bad,route)

    def test_sdr_grade_defaults(self):
        a,b=sample("av1","yuv420p10le"),sample("av1","yuv420p10le")
        a["streams"][0].update(color_primaries="unknown",color_space="",color_transfer="unspecified")
        defaults="setparams=color_primaries=bt709:color_trc=bt709:colorspace=bt709,"
        self.assertEqual(sdr_grade_defaults(a["streams"][0]),defaults)
        self.assertEqual(verify(a,b,False,"r04-av1-grade-cpu")["known_color_tags"],"PASS")
        graph="[0:v:0]"+defaults+"format=gbrp16le,lut3d=file=test.cube:interp=tetrahedral,format=yuv420p,hwupload,libplacebo=format=p010le:custom_shader_path=__FGS_G05D_fixture.hook,hwupload=derive_device=cuda,setpts=PTS-STARTPTS[vout]"
        log="[SDR defaults] missing/unknown: test\n[Color grade] 33³ composed LUT\n[RL R04] pre-encode actual prepared graph PASS: r04-av1-grade-cpu\n[Process] args=av1_nvenc disable_multiplane=1,disable_host_image_copy=1 "+graph+" -highbitdepth 1 -f ivf out.ivf"
        self.assertEqual(actual_route(log,"r04-av1-grade-cpu",a),"R04_DIGITAL_AV1_GRADE_DIRECT")
        with self.assertRaises(ValueError):actual_route(log.replace(defaults,""),"r04-av1-grade-cpu",a)
        with self.assertRaises(ValueError):actual_route(log.replace("[SDR defaults]","[no defaults]"),"r04-av1-grade-cpu",a)
        a["streams"][0]["color_space"]="smpte170m"
        with self.assertRaises(ValueError):sdr_grade_defaults(a["streams"][0])
        a["streams"][0].update(color_space="",color_range="pc")
        with self.assertRaises(ValueError):sdr_grade_defaults(a["streams"][0])
        self.assertIn("colorspace=bt709",sdr_grade_defaults(a["streams"][0],allow_pc=True))
        a["streams"][0].update(color_range="tv",pix_fmt="yuvj420p")
        with self.assertRaises(ValueError):sdr_grade_defaults(a["streams"][0],allow_pc=True)
        a["streams"][0].update(color_range="",pix_fmt="yuvj420p")
        self.assertTrue(sdr_grade_defaults(a["streams"][0],allow_pc=True).startswith("setparams=range=full:"))

    def test_pc_grade_evidence(self):
        a,b=sample("av1","yuv420p10le"),sample("av1","yuv420p10le")
        a["streams"][0]["color_range"]=b["streams"][0]["color_range"]="pc"
        self.assertEqual(verify(a,b,False,"r04-av1-grade-cpu")["known_color_tags"],"PASS")
        graph="[0:v:0]format=gbrp16le,lut3d=file=test.cube:interp=tetrahedral,format=yuv420p,hwupload,libplacebo=format=p010le:custom_shader_path=__FGS_G05D_fixture.hook,hwupload=derive_device=cuda,setpts=PTS-STARTPTS[vout]"
        log="[RL R06e] PC actual frame signal PASS: 2 boundaries, >=4 frames each\n[Color grade] 33³ composed LUT\n[RL R04] pre-encode actual prepared graph PASS: r04-av1-grade-cpu\n[Process] args=av1_nvenc disable_multiplane=1,disable_host_image_copy=1 "+graph+" -color_range pc -highbitdepth 1 -f ivf out.ivf"
        self.assertEqual(actual_route(log,"r04-av1-grade-cpu",a),"R04_DIGITAL_AV1_GRADE_DIRECT")
        for bad in [log.replace("PC actual frame signal PASS:","PC sample missing:"),log.replace("-color_range pc","-color_range tv")]:
            with self.assertRaises(ValueError):actual_route(bad,"r04-av1-grade-cpu",a)

    def test_r06_av1_bars_sub(self):
        route="r04-av1-hdr-grade-bars-sub-gpu-fruc"
        bars="format=yuv420p,drawbox=x=0:y=0:w=iw:h=80:color=black:t=fill,drawbox=x=0:y=1000:w=iw:h=80:color=black:t=fill"
        sub=",format=yuv420p10le,subtitles=filename='__FGS_SUB_0123456789abcdef0123456789abcdef.ass',format=p010le,format=yuv420p,"
        graph="libplacebo=tonemapping=hable:color_trc=bt709,sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL,fruc_vulkan=,hwdownload,format=nv12,format=yuv420p,settb=expr=1/1000,format=p010le,setparams=range=limited,hwupload,libplacebo=lut=test.cube:lut_type=normalized,hwdownload,format=p010le,"+bars+sub+"hwupload,libplacebo=format=p010le:custom_shader_path=__FGS_G05D_x.hook,hwupload=derive_device=cuda,setpts=PTS-STARTPTS[vout]"
        log="[Color grade] 33³ composed LUT\n[RL R04] pre-encode actual prepared graph PASS: "+route+"\n[Process] args=av1_nvenc disable_multiplane=1,disable_host_image_copy=1 "+graph+" -highbitdepth 1 -enc_time_base:v 1/100 -fps_mode:v passthrough -f ivf out.ivf"
        self.assertEqual(actual_route(log,route),"R04_DIGITAL_AV1_FRUC_GPU_GRADE_HDR_SDR_BARS_SUB_DIRECT")
        for bad in [log.replace(bars,"format=yuv420p"),log.replace(sub,","),log.replace("h=80","h=40")]:
            with self.assertRaises(ValueError):actual_route(bad,route)

    def test_sar(self):
        a,b=sample(),sample("hevc","yuv420p10le")
        a["streams"][0]["sample_aspect_ratio"]="4:3"
        b["streams"][0]["sample_aspect_ratio"]="8:6"
        self.assertEqual(verify(a,b)["sar"],"PASS")
        b["streams"][0]["sample_aspect_ratio"]="1:1"
        with self.assertRaises(ValueError):verify(a,b)
        del a["streams"][0]["sample_aspect_ratio"]
        self.assertEqual(verify(a,b)["sar"],"NOT_APPLICABLE")

    def test_packet_timeline_and_audio_payload(self):
        a={"streams":[{"index":0,"codec_type":"video","time_base":"1/90000"},
                      {"index":1,"codec_type":"audio","time_base":"1/48000"}]}
        b={"streams":[{"index":2,"codec_type":"video","time_base":"1/1000"},
                      {"index":3,"codec_type":"audio","time_base":"1/1000"}]}
        ap=[{"stream_index":0,"pts":9000,"dts":5400},{"stream_index":0,"pts":12600,"dts":9000},
            {"stream_index":1,"pts":4800,"dts":4800,"data_hash":"a"},{"stream_index":1,"pts":5760,"dts":5760,"data_hash":"b"}]
        bp=[{"stream_index":2,"pts":0,"dts":-40},{"stream_index":2,"pts":40,"dts":0},
            {"stream_index":3,"pts":0,"dts":0,"data_hash":"a"},{"stream_index":3,"pts":20,"dts":20,"data_hash":"b"}]
        self.assertEqual(verify_packets(a,b,ap,bp)["packet_timeline"],"PASS")
        bp[-1]["pts"]=40
        with self.assertRaises(ValueError):verify_packets(a,b,ap,bp)
        bp[-1]["pts"]=20
        bp[-1]["data_hash"]="changed"
        with self.assertRaises(ValueError):verify_packets(a,b,ap,bp)

    def test_actual_route_and_batch_stop(self):
        plan="STAGE=hevc_nvenc blend_vulkan hwupload=derive_device=cuda"
        with self.assertRaises(ValueError):actual_route(plan,"plate-direct")
        log=plan+"\n[Process] args=hevc_nvenc blend_vulkan hwupload=derive_device=cuda"
        self.assertEqual(actual_route(log,"plate-direct"),"VULKAN_CUDA_DIRECT")
        with self.assertRaises(ValueError):actual_route(log,"plate-existing")
        self.assertEqual(actual_route("[Process] args=hevc_nvenc lut3d=file=test.cube","lut-cpu"),"CPU_TETRAHEDRAL")
        self.assertEqual(actual_route("[Process] args=hevc_nvenc disable_multiplane=1,disable_host_image_copy=1 libplacebo=lut=test.cube:lut_type=normalized hwupload=derive_device=cuda","lut-gpu"),"GPU_NORMALIZED_DIRECT")
        with self.assertRaises(ValueError):actual_route("[Process] args=hevc_nvenc libplacebo=lut=test.cube:lut_type=normalized hwdownload","lut-gpu")
        with self.assertRaises(ValueError):actual_route("[Process] args=hevc_nvenc lut_type=normalized hwupload=derive_device=cuda","lut-gpu")
        with self.assertRaises(ValueError):actual_route("[Process] args=hevc_nvenc lut3d=file=test.cube","lut-gpu")
        self.assertEqual(actual_route("[Process] args=hevc_nvenc lut3d=file=test.cube blend_vulkan hwdownload","lut-plate-cpu"),"CPU_TETRAHEDRAL_PLATE_EXISTING")
        self.assertEqual(actual_route("[Process] args=hevc_nvenc lut_type=normalized blend_vulkan hwupload=derive_device=cuda","lut-plate-gpu"),"GPU_NORMALIZED_PLATE_DIRECT")
        with self.assertRaises(ValueError):actual_route("[Process] args=hevc_nvenc lut_type=normalized blend_vulkan hwdownload","lut-plate-gpu")
        with self.assertRaises(ValueError):validate_plan({"schema":1,"cases":[{"id":"x","label":"candidate","source":"x","lut":"x.cube","expect_route":"lut-plate-gpu"}]})
        with self.assertRaises(ValueError):validate_plan({"schema":1,"cases":[{"id":"x","label":"candidate","source":"x","expect_route":"lut-gpu"}]})
        calls=[]
        cases=[{"id":str(i),"label":"candidate","source":"short.mp4"} for i in range(3)]
        validate_plan({"schema":1,"cases":cases})
        def dispatch(r):
            calls.append(r["id"])
            return {"status":"FAIL"}
        self.assertEqual([r["status"] for r in gated(cases,dispatch)],["FAIL","NOT_RUN","NOT_RUN"])
        self.assertEqual(calls,["0"])
        with self.assertRaises(ValueError):validate_plan({"schema":1,"cases":cases+[cases[0]]})
