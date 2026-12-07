//! Experimental native reference-clock planner, installed only into the disposable v0.2.3 checkout.
//! One presentation per packet, one presentation per coded frame. The caller must independently
//! check decoded presentation timestamps and stage/validate the output before publication.
use anyhow::{Context, Result, ensure, anyhow};
use nom::Finish;
use std::{cell::{Cell, RefCell}, collections::VecDeque, path::Path};
use super::{BitstreamParser, obu::{Obu, ObuHeader, ObuType}, sequence::SequenceHeader};
use crate::{GrainTableSegment, reader::BitstreamReader};

const NEVER: u64 = u64::MAX;
const MAX_HEADERS: usize = 2_000_000;

#[derive(Debug, Clone, Copy)]
enum Row {
    Coded { ts: u64, show: bool, typ: u8, hint: u64, flags: u8, target: u64, showable: bool },
    Reuse { ts: u64, slot: u8 },
}

#[derive(Default)]
struct Discovery {
    rows: Vec<Row>,
    slots: [Option<usize>; 8],
    packet: Option<u64>,
    visible: usize,
    displayed: usize,
    sequence_pending: bool,
}

impl Discovery {
    fn begin(&mut self, ts: u64) -> Result<()> {
        ensure!(self.packet.map_or(ts == 0, |p| ts > p), "reference plan requires strictly increasing zero-origin packet PTS");
        self.packet = Some(ts);
        self.visible = 0;
        Ok(())
    }
    fn end(&self) -> Result<()> {
        ensure!(self.visible == 1 && !self.sequence_pending, "reference plan requires one presentation per complete packet");
        Ok(())
    }
    fn present(&mut self) -> Result<()> {
        ensure!(self.visible == 0, "reference plan multiple presentations in packet");
        self.visible += 1;
        self.displayed += 1;
        Ok(())
    }
    fn coded(&mut self, ts: u64, show: bool, typ: u8, hint: u64, flags: u8, showable: bool) -> Result<()> {
        ensure!(self.packet == Some(ts), "reference plan frame/packet clock mismatch");
        ensure!(self.rows.len() < MAX_HEADERS, "reference plan header limit");
        ensure!(typ <= 1 && (typ != 0 || show), "reference plan unsupported frame type");
        if self.rows.is_empty() || self.sequence_pending {
            ensure!(typ == 0 && show && flags == 255, "reference plan requires shown key frame after sequence header");
            self.sequence_pending = false;
        }
        if typ == 0 { self.slots = [None; 8]; }
        if show { self.present()?; }
        let idx = self.rows.len();
        self.rows.push(Row::Coded {ts, show, typ, hint, flags, target: if show {ts} else {NEVER}, showable});
        for i in 0..8 {
            if flags & (1 << i) != 0 { self.slots[i] = Some(idx); }
        }
        Ok(())
    }
    fn reuse(&mut self, ts: u64, slot: u8) -> Result<()> {
        ensure!(self.packet == Some(ts) && !self.sequence_pending, "reference plan invalid reuse clock/sequence");
        ensure!(self.rows.len() < MAX_HEADERS, "reference plan header limit");
        let idx = self.slots.get(slot as usize).copied().flatten().context("reference plan unknown slot")?;
        match &mut self.rows[idx] {
            Row::Coded {show:false, typ:1, target, showable:true, ..} if *target == NEVER => *target = ts,
            _ => anyhow::bail!("reference plan reused shown/key/unshowable frame or repeated presentation"),
        }
        self.present()?;
        self.rows.push(Row::Reuse {ts,slot});
        Ok(())
    }
}

thread_local! {
    static PLAN: RefCell<Option<VecDeque<Row>>> = const { RefCell::new(None) };
    static DISCOVERY: RefCell<Option<Discovery>> = const { RefCell::new(None) };
    static NATIVE: Cell<bool> = const { Cell::new(false) };
}

pub(super) fn native_active() -> bool { NATIVE.with(Cell::get) }
fn discovering() -> bool { DISCOVERY.with(|d| d.borrow().is_some()) }
pub(super) fn strict() -> bool { discovering() || native_active() }

pub(super) fn check_obu(header: ObuHeader) -> Result<()> {
    if strict() {
        ensure!(header.has_size_field &&
                header.extension.map_or(true, |e| e.spatial_id == 0 && e.temporal_id == 0) &&
                matches!(header.obu_type, ObuType::SequenceHeader | ObuType::TemporalDelimiter |
                    ObuType::FrameHeader | ObuType::Frame | ObuType::TileGroup |
                    ObuType::Metadata | ObuType::Padding), "reference plan unsupported OBU syntax");
    }
    Ok(())
}

fn check_sequence(sh: &SequenceHeader) -> Result<()> {
    ensure!(!sh.reduced_still_picture_header && !sh.frame_id_numbers_present &&
            sh.operating_points_cnt_minus_1 == 0 && sh.cur_operating_point_idc == 0 &&
            sh.enable_order_hint() && sh.decoder_model_info.is_none(),
            "reference plan unsupported sequence syntax");
    Ok(())
}

pub(super) fn record_coded(ts: u64, show: bool, typ: u8, hint: u64, flags: u8, showable: bool) -> Result<()> {
    DISCOVERY.with(|d| match d.borrow_mut().as_mut() {
        Some(d) => d.coded(ts,show,typ,hint,flags,showable),
        None => Ok(()),
    })
}
pub(super) fn record_reuse(ts: u64, slot: u8) -> Result<()> {
    DISCOVERY.with(|d| match d.borrow_mut().as_mut() {
        Some(d) => d.reuse(ts,slot),
        None => Ok(()),
    })
}
pub(super) fn packet_tick(pts: Option<i64>, tb: ffmpeg::Rational) -> Result<u64> {
    let pts = pts.context("reference plan missing packet PTS")?;
    ensure!(pts >= 0 && tb.0 > 0 && tb.1 > 0, "reference plan invalid PTS/time base");
    let tick = (pts as u128 * tb.0 as u128 * 10_000_000).div_ceil(tb.1 as u128);
    ensure!(tick < NEVER as u128, "reference plan timestamp overflow");
    Ok(tick as u64)
}

// Only native mode selects via binary search. The ordinary apply path keeps its original
// table lookup and seed semantics. Require at most one display frame per active table interval,
// as already produced by the FGS materialized-frame mapper; no coding-order seed accumulation.
pub(super) fn segment_index(segments: &[GrainTableSegment], ts: u64) -> Option<usize> {
    let i = segments.partition_point(|s| s.start_time <= ts).checked_sub(1)?;
    (ts < segments[i].end_time).then_some(i)
}

fn validate_table(rows: &[Row], segments: &[GrainTableSegment]) -> Result<()> {
    ensure!(!segments.is_empty(), "reference plan empty active model table");
    ensure!(segments.iter().all(|s| s.start_time < s.end_time) &&
            segments.windows(2).all(|w| w[0].end_time <= w[1].start_time),
            "reference plan requires ordered nonoverlapping active intervals");
    let mut used = vec![false; segments.len()];
    for row in rows {
        if let Row::Coded {target, ..} = *row {
            if let Some(i) = segment_index(segments,target) {
                ensure!(!used[i], "reference plan requires a materialized per-display-frame table");
                used[i] = true;
            }
        }
    }
    ensure!(used.iter().any(|x| *x), "reference plan no active displayed models");
    Ok(())
}

// A read-only pass over actual container packets. Do not retain full film grain models or
// compressed payloads. This proves the restricted packet/header topology, not decoder PTS
// independently; the real-media test and future FGS admission must check the latter.
pub(crate) fn prepare(input: &Path, segments: &[GrainTableSegment]) -> Result<()> {
    ensure!(std::env::var_os("FGS_GW04_REFERENCE_PLAN").is_none(), "reference plan external and native modes are mutually exclusive");
    let reader = BitstreamReader::open(input)?;
    let mut parser = BitstreamParser::<false>::new(reader);
    let mut reader = parser.reader.take().unwrap();
    let stream = reader.get_video_stream()?;
    let index = stream.index();
    let tb = stream.time_base();
    ensure!(reader.input().streams().filter(|s| s.parameters().medium() == ffmpeg::media::Type::Video).count() == 1,
            "reference plan requires exactly one video stream");
    DISCOVERY.with(|d| *d.borrow_mut() = Some(Discovery::default()));
    let result = (|| -> Result<()> {
        for item in reader.input().packets() {
            let (stream, packet) = item?;
            if stream.index() != index { continue; }
            let ts = packet_tick(packet.pts(),tb)?;
            DISCOVERY.with(|d| d.borrow_mut().as_mut().unwrap().begin(ts))?;
            let mut data = packet.data().context("reference plan empty video packet")?;
            ensure!(!data.is_empty(), "reference plan empty video packet");
            while !data.is_empty() {
                let before = data.len();
                let (remaining,obu) = parser.parse_obu(data,ts).finish().map_err(|e| anyhow!("reference plan OBU parse: {e:?}"))?;
                ensure!(remaining.len() < before, "reference plan OBU parser did not advance");
                data = remaining;
                match obu {
                    Some(Obu::SequenceHeader(sh)) => {
                        check_sequence(&sh)?;
                        DISCOVERY.with(|d| d.borrow_mut().as_mut().unwrap().sequence_pending=true);
                        parser.sequence_header=Some(sh);
                    }
                    Some(Obu::FrameHeader(h)) => parser.previous_frame_header=Some(h),
                    None => (),
                }
            }
            ensure!(!parser.seen_frame_header, "reference plan unfinished frame at packet boundary");
            DISCOVERY.with(|d| d.borrow().as_ref().unwrap().end())?;
        }
        Ok(())
    })();
    let d = DISCOVERY.with(|d| d.borrow_mut().take().unwrap());
    result?;
    ensure!(d.displayed > 0, "reference plan no displayed frames");
    validate_table(&d.rows,segments)?;
    let retimed=d.rows.iter().filter(|r| matches!(r,Row::Coded{ts,target,..} if *target!=NEVER && ts!=target)).count();
    log::info!("[ReferenceClock] {} display frames, {} retimed coded headers, {} total headers",d.displayed,retimed,d.rows.len());
    PLAN.with(|p| *p.borrow_mut()=Some(d.rows.into()));
    NATIVE.with(|p| p.set(true));
    Ok(())
}

fn parse_external(row: &str) -> Result<Row> {
    let fields: Vec<&str> = row.split_ascii_whitespace().collect();
    match fields.as_slice() {
        ["N",ts,show,typ,hint,flags,target] => {
            ensure!(*show=="0" || *show=="1","reference plan invalid show flag");
            Ok(Row::Coded {ts:ts.parse()?,show:*show=="1",typ:typ.parse()?,hint:hint.parse()?,flags:flags.parse()?,target:target.parse()?,showable:false})
        }
        ["R",ts,slot] => Ok(Row::Reuse {ts:ts.parse()?,slot:slot.parse()?}),
        _ => anyhow::bail!("reference plan invalid row"),
    }
}

pub(super) fn load() -> Result<()> {
    if native_active() { return Ok(()); }
    let plan=if let Some(path)=std::env::var_os("FGS_GW04_REFERENCE_PLAN") {
        let text=std::fs::read_to_string(path).context("read experimental reference plan")?;
        let mut lines=text.lines();
        ensure!(lines.next()==Some("FGS-REFPLAN-1"),"invalid reference plan header");
        let rows=lines.map(parse_external).collect::<Result<VecDeque<Row>>>()?;
        ensure!(!rows.is_empty(),"empty reference plan");
        Some(rows)
    } else {None};
    PLAN.with(|p| *p.borrow_mut()=plan);
    Ok(())
}

pub(super) fn coded(ts:u64,show:bool,typ:u8,hint:u64,flags:u8)->Result<u64>{
    PLAN.with(|p|{
        let mut p=p.borrow_mut();
        let Some(rows)=p.as_mut() else{return Ok(ts)};
        match rows.pop_front().context("reference plan ended before coded frame")? {
            Row::Coded{ts:t,show:s,typ:y,hint:h,flags:f,target,..} if (t,s,y,h,f)==(ts,show,typ,hint,flags)=>Ok(target),
            _=>anyhow::bail!("reference plan coded frame signature mismatch"),
        }
    })
}
pub(super) fn reuse(ts:u64,slot:u8)->Result<()>{
    PLAN.with(|p|{
        if let Some(rows)=p.borrow_mut().as_mut(){
            ensure!(matches!(rows.pop_front(),Some(Row::Reuse{ts:t,slot:s}) if (t,s)==(ts,slot)),
                    "reference plan show-existing signature mismatch");
        }
        Ok(())
    })
}
pub(super) fn finish()->Result<()>{
    NATIVE.with(|n| n.set(false));
    PLAN.with(|p|{
        if let Some(rows)=p.borrow_mut().take(){
            ensure!(rows.is_empty(),"unconsumed reference plan rows: {}",rows.len());
        }
        Ok(())
    })
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn hidden_frame_retimed_and_repeat_rejected() {
        let mut d=Discovery::default();
        d.begin(0).unwrap();d.coded(0,true,0,0,255,false).unwrap();d.end().unwrap();
        d.begin(10).unwrap();d.coded(10,false,1,2,1,true).unwrap();d.coded(10,true,1,1,0,true).unwrap();d.end().unwrap();
        d.begin(20).unwrap();d.reuse(20,0).unwrap();d.end().unwrap();
        assert!(matches!(d.rows[1],Row::Coded{target:20,..}));
        d.begin(30).unwrap();assert!(d.reuse(30,0).is_err());
    }
    #[test]
    fn unknown_slot_and_multiple_presentations_rejected() {
        let mut d=Discovery::default();
        d.begin(0).unwrap();assert!(d.reuse(0,0).is_err());
        d.coded(0,true,0,0,255,false).unwrap();
        assert!(d.coded(0,true,1,1,0,true).is_err());
    }
}
