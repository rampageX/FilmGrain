"""Experimental proof only: map coded AV1 headers to actual display PTS.
Reject unsupported syntax and repeated presentation; no media is modified.
"""
import argparse
import json
import re
from fractions import Fraction
from pathlib import Path

FIELDS = {"show_existing_frame", "frame_to_show_map_idx", "frame_type",
          "show_frame", "showable_frame", "order_hint", "refresh_frame_flags"}
GRAIN = {"apply_grain", "grain_seed", "update_grain", "num_y_points"}
SEQ = {"frame_id_numbers_present_flag": 0, "reduced_still_picture_header": 0,
       "operating_points_cnt_minus_1": 0, "enable_order_hint": 1}
FIELD = re.compile(r"^\d+\s+(\w+(?:\[\d+\])?)\s+[01]+\s+=\s+(-?\d+)\s*$")
PACKET = re.compile(r"^Packet:.*\bpts (-?\d+)(?:,|\.|\s|$)")
MAX = (1 << 64) - 1


def require(ok, message):
    if not ok:
        raise ValueError(message)


def ticks(pts):
    n = pts.numerator * 10_000_000
    result = -(-n // pts.denominator)
    require(0 <= result < MAX, "unrepresentable timestamp")
    return result


def read_trace(trace, packet_data):
    packets = []
    headers = None
    section = None
    sequences = []
    for line in trace.splitlines():
        if "[trace_headers @" not in line:
            continue
        body = line.split("]", 1)[1].strip()
        if body.startswith("Packet:"):
            m = PACKET.match(body)
            require(m, "missing trace packet PTS")
            headers = []
            packets.append((int(m[1]), headers))
            section = None
        elif body == "Sequence Header":
            section = {}
            sequences.append(section)
        elif body == "Frame Header":
            require(headers is not None, "frame before packet")
            section = {}
            headers.append(section)
        elif body.startswith("Tile Group") or body in ("OBU header", "Temporal Delimiter", "Metadata"):
            section = None
        elif section is not None:
            m = FIELD.match(body)
            if m:
                name, value = m[1], int(m[2])
                require(not name.startswith("ref_order_hint["), "reference invalidation syntax not admitted")
                if name in FIELDS or name in SEQ or name in GRAIN or name.startswith(("point_y_value[", "point_y_scaling[")):
                    require(name not in section, "duplicate header field: " + name)
                    section[name] = value
    require(sequences and all(all(s.get(k) == v for k, v in SEQ.items()) for s in sequences),
            "unsupported sequence syntax")
    streams = packet_data["streams"]
    require(len(streams) == 1, "expected one selected video stream")
    tb = Fraction(streams[0]["time_base"])
    pts = [int(p["pts"]) for p in packet_data["packets"]]
    require([p for p, _ in packets] == pts, "trace and demux PTS disagree")
    require(all(h for _, h in packets), "empty packet frame header list")
    return [(p * tb, h) for p, h in packets]


def make_plan(packets, displayed_pts):
    require(displayed_pts and displayed_pts[0] == 0 and
            all(a < b for a, b in zip(displayed_pts, displayed_pts[1:])),
            "decoded PTS not strictly increasing from zero")
    slots = [None] * 8
    rows, coded, displayed = [], [], {}
    hidden = reused = 0
    for pt, headers in packets:
        tick = ticks(pt)
        visible = 0
        for h in headers:
            existing = h["show_existing_frame"]
            require(existing in (0, 1), "invalid show_existing_frame")
            if existing:
                idx = h["frame_to_show_map_idx"]
                require(0 <= idx < 8 and slots[idx] is not None, "unknown reference slot")
                row = slots[idx]
                require(row[3] == 1 and row[2] == 0 and row[7] == 1,
                        "reused shown/key/unshowable reference not admitted")
                rows.append(["R", tick, idx])
                reused += 1
                show = 1
            else:
                typ, show, hint = h["frame_type"], h["show_frame"], h["order_hint"]
                require(typ in (0, 1) and show in (0, 1) and (typ != 0 or show == 1),
                        "unsupported frame type or hidden key frame")
                refresh = 255 if typ == 0 else h["refresh_frame_flags"]
                showable = int(typ != 0) if show else h["showable_frame"]
                require(0 <= refresh <= 255 and showable in (0, 1), "invalid reference flags")
                # N packet_tick show type order_hint refresh target_tick showable
                row = ["N", tick, show, typ, hint, refresh, MAX, showable]
                rows.append(row)
                coded.append(row)
                if not show:
                    hidden += 1
                if typ == 0:
                    slots = [None] * 8
                for i in range(8):
                    if refresh & (1 << i):
                        slots[i] = row
            if show:
                visible += 1
                require(row[6] == MAX, "coded frame shown more than once; independent models impossible")
                require(pt not in displayed, "duplicate presentation PTS")
                row[6] = tick
                displayed[pt] = row
        require(visible == 1, "expected exactly one presentation per packet")
    require(sorted(displayed) == displayed_pts, "reference map does not explain actual decoded PTS")
    require(len({r[6] for r in coded if r[6] != MAX}) == len(displayed), "target tick collision")
    report = {"coded_frames": len(coded), "hidden": hidden, "show_existing": reused,
              "displayed": len(displayed), "never_displayed": sum(r[6] == MAX for r in coded),
              "retimed_coded_frames": sum(r[6] != MAX and r[1] != r[6] for r in coded),
              "max_headers_per_packet": max(len(h) for _, h in packets)}
    return [r[:7] if r[0] == "N" else r for r in rows], report


def build(trace, packet_data, frame_data):
    require(len(frame_data["streams"]) == 1, "expected one decoded video stream")
    tb = Fraction(frame_data["streams"][0]["time_base"])
    pts = [int(f["pts"]) * tb for f in frame_data["frames"]]
    return make_plan(read_trace(trace, packet_data), pts)


def save_plan(path, rows):
    with path.open("x", encoding="ascii", newline="\n") as out:
        out.write("FGS-REFPLAN-1\n")
        for row in rows:
            out.write(" ".join(map(str, row)) + "\n")


def main():
    parser = argparse.ArgumentParser()
    for name in ("trace", "packets", "frames", "plan"):
        parser.add_argument(name, type=Path)
    a = parser.parse_args()
    rows, report = build(a.trace.read_text(encoding="utf-8"),
                         json.loads(a.packets.read_text(encoding="utf-8")),
                         json.loads(a.frames.read_text(encoding="utf-8")))
    save_plan(a.plan, rows)
    print(json.dumps(report, sort_keys=True))


if __name__ == "__main__":
    main()
