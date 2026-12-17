"""Patch ONLY a disposable checkout of the pinned grav1synth source.
This is a test transport for a reference map, not a public CLI or production API.
No default path behavior changes. Never apply to the upstream main branch.
"""
import hashlib
import subprocess
import sys
from pathlib import Path

root = Path(sys.argv[1]).resolve()
commit = "95b1717d09181f456a0939f3f5a7b736d60d7634"
actual = subprocess.check_output(["git", "-C", str(root), "rev-parse", "HEAD"], text=True).strip()
if actual != commit:
    raise SystemExit("Pinned writer source mismatch: " + actual)


def read(path, expected):
    data = (root / path).read_bytes().replace(b"\r\n", b"\n")
    digest = hashlib.sha1(("blob %d\0" % len(data)).encode("ascii") + data).hexdigest()
    if digest != expected:
        raise ValueError("Git blob mismatch: " + path + " " + digest)
    return data.decode("utf-8")


def replace(s, old, new):
    if s.count(old) != 1:
        raise ValueError("Nonunique patch anchor: " + old)
    return s.replace(old, new, 1)


parser = read("src/parser.rs", "b6bb28512460bd7fe8ef0ca9cc08dcdcf62cdf87")
frame = read("src/parser/frame.rs", "06540d0576e4eba3ed62526d0ddd5479932a420a")
parser = replace(parser, "pub mod frame;\n", "pub mod frame;\nmod reference_plan;\n")
parser = replace(parser, """        let mut reader = self.reader.take().unwrap();
        let stream_idx = reader.get_video_stream()?.index();
        let ictx = reader.input();""", """        reference_plan::load()?;
        let mut reader = self.reader.take().unwrap();
        let stream_idx = reader.get_video_stream()?.index();
        let ictx = reader.input();""")
parser = replace(parser, "        self.writer.as_mut().unwrap().write_trailer().unwrap();",
                 "        reference_plan::finish()?;\n        self.writer.as_mut().unwrap().write_trailer().unwrap();")
frame = replace(frame, """                    let (input, _frame_to_show_map_idx) =
                        trace_take_u8(input, ctx, 3, "frame_to_show_map_idx")?;""",
"""                    let (input, _frame_to_show_map_idx) =
                        trace_take_u8(input, ctx, 3, "frame_to_show_map_idx")?;
                    if WRITE {
                        if let Err(err) = super::reference_plan::reuse(packet_ts, _frame_to_show_map_idx) {
                            log::error!("reference plan: {err}");
                            return Err(nom::Err::Failure(Error::new(input, nom::error::ErrorKind::Verify)));
                        }
                    }""")
frame = replace(frame, "            let film_grain_allowed = show_frame || showable_frame;",
"""            let packet_ts = if WRITE {
                match super::reference_plan::coded(packet_ts, show_frame, frame_type as u8, order_hint, refresh_frame_flags) {
                    Ok(ts) => ts,
                    Err(err) => {
                        log::error!("reference plan: {err}");
                        return Err(nom::Err::Failure(Error::new(input, nom::error::ErrorKind::Verify)));
                    }
                }
            } else {
                packet_ts
            };
            let film_grain_allowed = show_frame || showable_frame;""")
module = """//! GW04 experimental per-header display-clock plan.
use anyhow::{Context, Result, ensure};
use std::{cell::RefCell, collections::VecDeque};

thread_local! {
    static PLAN: RefCell<Option<VecDeque<String>>> = const { RefCell::new(None) };
}

pub(super) fn load() -> Result<()> {
    let plan = if let Some(path) = std::env::var_os("FGS_GW04_REFERENCE_PLAN") {
        let text = std::fs::read_to_string(path).context("read experimental reference plan")?;
        let mut lines = text.lines();
        ensure!(lines.next() == Some("FGS-REFPLAN-1"), "invalid reference plan header");
        let rows: VecDeque<String> = lines.map(str::to_owned).collect();
        ensure!(!rows.is_empty(), "empty reference plan");
        Some(rows)
    } else {
        None
    };
    PLAN.with(|p| *p.borrow_mut() = plan);
    Ok(())
}

pub(super) fn coded(ts: u64, show: bool, typ: u8, hint: u64, flags: u8) -> Result<u64> {
    PLAN.with(|p| {
        let mut p = p.borrow_mut();
        let Some(rows) = p.as_mut() else { return Ok(ts); };
        let row = rows.pop_front().context("reference plan ended before coded frame")?;
        let prefix = format!("N {ts} {} {typ} {hint} {flags} ", u8::from(show));
        let target = row.strip_prefix(&prefix).context("coded frame signature mismatch")?;
        Ok(target.parse::<u64>().context("invalid mapped display tick")?)
    })
}

pub(super) fn reuse(ts: u64, slot: u8) -> Result<()> {
    PLAN.with(|p| {
        let mut p = p.borrow_mut();
        if let Some(rows) = p.as_mut() {
            let row = rows.pop_front().context("reference plan ended before show-existing frame")?;
            ensure!(row == format!("R {ts} {slot}"), "show-existing signature mismatch");
        }
        Ok(())
    })
}

pub(super) fn finish() -> Result<()> {
    PLAN.with(|p| {
        if let Some(rows) = p.borrow_mut().take() {
            ensure!(rows.is_empty(), "unconsumed reference plan rows: {}", rows.len());
        }
        Ok(())
    })
}
"""
for path, data in [("src/parser.rs", parser), ("src/parser/frame.rs", frame),
                   ("src/parser/reference_plan.rs", module)]:
    p = root / path
    if path.endswith("reference_plan.rs") and p.exists():
        raise ValueError("Existing experimental module")
    p.write_bytes(data.encode("utf-8"))
    print(path, hashlib.sha256(p.read_bytes()).hexdigest())
