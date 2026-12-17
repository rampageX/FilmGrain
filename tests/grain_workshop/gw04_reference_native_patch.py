"""Second isolated GW04 patch. Verify the already-tested first patch and pinned upstream blobs."""
import hashlib
import sys
from pathlib import Path

root = Path(sys.argv[1]).resolve()

def read(path, digest, git=False):
    raw = (root / path).read_bytes().replace(b"\r\n", b"\n")
    actual = hashlib.sha1(("blob %d\0" % len(raw)).encode("ascii") + raw).hexdigest() if git else hashlib.sha256(raw).hexdigest()
    if actual != digest:
        raise ValueError("Native patch baseline mismatch: " + path + " " + actual)
    return raw.decode("utf-8")

def replace(s, old, new):
    if s.count(old) != 1:
        raise ValueError("Native patch anchor mismatch: " + old)
    return s.replace(old, new, 1)

p = read("src/parser.rs", "21019fbf03cfca9d96f991146ef24b71b523ab47de4b47762808554e7bded6f2")
f = read("src/parser/frame.rs", "9891e0dbbe5cfde72dc5ec105290f1ad7754f433579b05237dbdc496ddae5420")
read("src/parser/reference_plan.rs", "33a233de22102c03ce58baa62595d6613feada203cac46d7efbae04bbc70baf8")
m = read("src/main.rs", "5e2a2d6011acf830f0662778fecf67e7a392ae05", True)
o = read("src/parser/obu.rs", "aca8dc884492f7d8bec50574dacdb41e43d47ad2", True)

p = replace(p, "mod reference_plan;\n", "pub(crate) mod reference_plan;\n")
p = replace(p, """                let packet_ts = Self::ffmpeg_pts_to_av1_ts(
                    packet.pts().unwrap_or_default(),
                    video_stream_time_base,
                );""", """                let packet_ts = if reference_plan::native_active() {
                    reference_plan::packet_tick(packet.pts(), video_stream_time_base)?
                } else {
                    Self::ffmpeg_pts_to_av1_ts(packet.pts().unwrap_or_default(), video_stream_time_base)
                };""")
# Native mode must propagate packet demux errors; preserve the old skip behavior otherwise.
p = replace(p, """        for (stream, mut packet) in ictx.packets().filter_map(Result::ok) {
            if let Some(mut input) = packet.data() {""", """        for item in ictx.packets() {
            let (stream, mut packet) = match item {
                Ok(pair) => pair,
                Err(e) if reference_plan::native_active() => return Err(e.into()),
                Err(_) => continue,
            };
            if let Some(mut input) = packet.data() {""")
o = replace(o, """        let obu_header_size = if obu_header.extension.is_some() { 2 } else { 1 };""",
"""        if let Err(e) = super::reference_plan::check_obu(obu_header) {
            log::error!("{e}");
            return Err(nom::Err::Failure(Error::new(input,nom::error::ErrorKind::Verify)));
        }
        let obu_header_size = if obu_header.extension.is_some() { 2 } else { 1 };""")
f = replace(f, """                    if WRITE {
                        if let Err(err) = super::reference_plan::reuse(packet_ts, _frame_to_show_map_idx) {
                            log::error!("reference plan: {err}");
                            return Err(nom::Err::Failure(Error::new(input, nom::error::ErrorKind::Verify)));
                        }
                    }""", """                    let result = if WRITE {
                        super::reference_plan::reuse(packet_ts, _frame_to_show_map_idx)
                    } else {
                        super::reference_plan::record_reuse(packet_ts, _frame_to_show_map_idx)
                    };
                    if let Err(err) = result {
                        log::error!("reference plan: {err}");
                        return Err(nom::Err::Failure(Error::new(input, nom::error::ErrorKind::Verify)));
                    }""")
f = replace(f, """                for i in 0..NUM_REF_FRAMES {
                    let (inner_input, cur_ref_order_hint) = trace_take_u64(""",
"""                if super::reference_plan::strict() {
                    log::error!("reference plan unsupported reference invalidation syntax");
                    return Err(nom::Err::Failure(Error::new(input,nom::error::ErrorKind::Verify)));
                }
                for i in 0..NUM_REF_FRAMES {
                    let (inner_input, cur_ref_order_hint) = trace_take_u64(""")
f = replace(f, """            } else {
                packet_ts
            };
            let film_grain_allowed""", """            } else {
                if let Err(err) = super::reference_plan::record_coded(packet_ts,show_frame,frame_type as u8,order_hint,refresh_frame_flags,showable_frame) {
                    log::error!("reference plan: {err}");
                    return Err(nom::Err::Failure(Error::new(input,nom::error::ErrorKind::Verify)));
                }
                packet_ts
            };
            let film_grain_allowed""")
f = replace(f, """                            let mut segment = segments.iter_mut().find(|seg| {
                                seg.start_time <= packet_ts && packet_ts < seg.end_time
                            });""", """                            let mut segment = if super::reference_plan::native_active() {
                                super::reference_plan::segment_index(segments,packet_ts).map(|i| &mut segments[i])
                            } else {
                                segments.iter_mut().find(|seg| seg.start_time <= packet_ts && packet_ts < seg.end_time)
                            };""")
m = replace(m, """            chroma,
            replace,
        } => {""", """            chroma,
            replace,
            reference_clock,
        } => {""")
m = replace(m, """            // Build the grain segments from whichever source was provided.
            let reader = BitstreamReader::open(&input)?;
            let writer = format::output(&output)?;""", """            // The native experiment has an explicit, restricted entry point. It must
            // never overwrite an existing path or alter the ordinary writer path.
            if reference_clock && (output.exists() ||
                !input.extension().and_then(|s|s.to_str()).is_some_and(|s|s.eq_ignore_ascii_case("mkv")) ||
                !output.extension().and_then(|s|s.to_str()).is_some_and(|s|s.eq_ignore_ascii_case("mkv"))) {
                bail!("reference plan requires MKV input and a fresh staged MKV output");
            }
            let source_stamp = if reference_clock {
                let meta = std::fs::metadata(&input)?;
                Some((meta.len(),meta.modified()?))
            } else { None };
            let require_current = || -> Result<()> {
                if let Some((size,modified)) = source_stamp {
                    let meta=std::fs::metadata(&input)?;
                    if meta.len()!=size || meta.modified()?!=modified {
                        bail!("reference plan source changed during processing");
                    }
                }
                Ok(())
            };
            // Build the grain segments from whichever source was provided.
            let reader = BitstreamReader::open(&input)?;
            let writer = if reference_clock {None} else {Some(format::output(&output)?)};""")
m = replace(m, """            let mut parser: BitstreamParser<true> =
                BitstreamParser::with_writer(reader, writer, new_grain);

            parser.modify_grain_headers()?;""", """            if reference_clock {
                parser::reference_plan::prepare(&input,new_grain.as_deref().unwrap_or_default())?;
                require_current()?;
                // Reserve a new path before opening FFmpeg output. Never truncate a preexisting file.
                drop(File::options().write(true).create_new(true).open(&output)?);
            }
            let result=(|| -> Result<()> {
                let writer=match writer {Some(w)=>w,None=>format::output(&output)?};
                let mut parser: BitstreamParser<true> =
                    BitstreamParser::with_writer(reader, writer, new_grain);
                parser.modify_grain_headers()?;
                require_current()?;
                Ok(())
            })();
            if reference_clock && result.is_err() {
                if let Err(e)=std::fs::remove_file(&output) {
                    warn!("Failed to remove experimental output: {e}");
                }
            }
            result?;""")
m = replace(m, """        #[clap(long)]
        replace: bool,
    },""", """        #[clap(long)]
        replace: bool,
        /// Experimental two-pass reference-clock mapping. Requires a materialized per-frame
        /// grain table, a supported single-layer MKV and a fresh staged output.
        #[clap(long, requires_all = ["grain", "replace"])]
        reference_clock: bool,
    },""")
module = Path(__file__).with_name("gw04_reference_native.rs").read_text(encoding="utf-8")
for path, data in [("src/parser.rs",p),("src/parser/frame.rs",f),("src/parser/obu.rs",o),("src/main.rs",m),("src/parser/reference_plan.rs",module)]:
    dst=root/path
    dst.write_bytes(data.encode("utf-8"))
    print(path,hashlib.sha256(dst.read_bytes()).hexdigest())
