"""Independent complete AV1 grain syntax audit (SDR, 4:2:0, explicit updates).
This is a test oracle, not a production bitstream parser or admission decision.
Compare each coded header against its independently derived display timestamp;
the previously proved reference-slot plan accounts for show_existing_frame.
Only signalled syntax is compared: inactive-plane coefficients/multipliers are
not present in an AV1 header and must not be inferred from padding in a table.
"""
import argparse
import json
from bisect import bisect_right
from dataclasses import dataclass
from fractions import Fraction
from pathlib import Path
from gw04_reference_plan import FIELD, MAX, make_plan, read_trace, require, ticks

SCALARS = {
    "apply_grain", "grain_seed", "update_grain", "film_grain_params_ref_idx",
    "num_y_points", "num_cb_points", "num_cr_points", "chroma_scaling_from_luma",
    "grain_scaling_minus_8", "ar_coeff_lag", "ar_coeff_shift_minus_6",
    "grain_scale_shift", "cb_mult", "cb_luma_mult", "cb_offset",
    "cr_mult", "cr_luma_mult", "cr_offset", "overlap_flag", "clip_to_restricted_range",
}
PREFIXES = tuple(
    [f"point_{plane}_{kind}[" for plane in ("y", "cb", "cr") for kind in ("value", "scaling")]
    + [f"ar_coeffs_{plane}_plus_128[" for plane in ("y", "cb", "cr")]
)


@dataclass(frozen=True)
class Model:
    p: tuple
    curves: tuple
    coeffs: tuple

    def expected(self, seed, typ, limited):
        lag, shift, grain_shift, scaling, from_luma, overlap, *mult = self.p
        y, cb, cr = self.curves
        require(y, "oracle currently requires active luma points")
        require(not from_luma or not (cb or cr), "explicit chroma with from-luma")
        require(bool(cb) == bool(cr), "4:2:0 explicit chroma planes must agree")
        fields = {
            "apply_grain": 1, "grain_seed": (seed + 10956) & 65535,
            "num_y_points": len(y), "chroma_scaling_from_luma": from_luma,
            "grain_scaling_minus_8": scaling - 8, "ar_coeff_lag": lag,
            "ar_coeff_shift_minus_6": shift - 6, "grain_scale_shift": grain_shift,
            "overlap_flag": overlap, "clip_to_restricted_range": int(limited),
        }
        if typ == 1:
            fields["update_grain"] = 1
        if not from_luma:
            fields.update(num_cb_points=len(cb), num_cr_points=len(cr))
        n = 2 * lag * (lag + 1)
        for i, (plane, curve, coeffs) in enumerate(zip(("y", "cb", "cr"), self.curves, self.coeffs)):
            for j, (x, scale) in enumerate(curve):
                fields[f"point_{plane}_value[{j}]"] = x
                fields[f"point_{plane}_scaling[{j}]"] = scale
            if i == 0 or from_luma or curve:
                count = n + int(i != 0)
                require(len(coeffs) == count, f"active {plane} coefficient count")
                for j, value in enumerate(coeffs):
                    require(-128 <= value <= 127, "coefficient range")
                    fields[f"ar_coeffs_{plane}_plus_128[{j}]"] = value + 128
            if i and curve:
                for key, value in zip(("mult", "luma_mult", "offset"), mult[(i-1)*3:i*3]):
                    fields[f"{plane}_{key}"] = value
        return fields


def read_payloads(trace, limited):
    """Extract only actual frame-header grain fields; reject duplicate syntax."""
    headers = []
    frame = None
    sequence = False
    ranges = []
    for line in trace.splitlines():
        if "[trace_headers @" not in line:
            continue
        body = line.split("]", 1)[1].strip()
        if body == "Sequence Header":
            sequence, frame = True, None
        elif body == "Frame Header":
            sequence, frame = False, {}
            headers.append(frame)
        elif body.startswith(("Packet:", "Tile Group")) or body in ("OBU header", "Temporal Delimiter", "Metadata"):
            sequence, frame = False, None
        else:
            m = FIELD.match(body)
            if not m:
                continue
            name, value = m[1], int(m[2])
            if sequence and name == "color_range":
                ranges.append(value)
            if frame is not None and (name in SCALARS or name.startswith(PREFIXES)):
                require(name not in frame, f"duplicate film grain field: {name}")
                frame[name] = value
    require(ranges and all(v == (0 if limited else 1) for v in ranges), "sequence color range mismatch")
    return headers


def compare_payloads(rows, headers, active, limited):
    require(len(rows) == len(headers), "grain/header topology count mismatch")
    counts = {"active": 0, "disabled": 0, "reused": 0, "syntax_fields": 0}
    errors = []
    for index, (row, actual) in enumerate(zip(rows, headers)):
        if row[0] == "R":
            expected = {}
            counts["reused"] += 1
        else:
            tick = row[6]
            model_seed = active.get(tick) if tick != MAX else None
            if model_seed is None:
                # A permanently unshown, unshowable frame may omit apply_grain.
                # A visible or eventually displayed frame must signal disable.
                expected = {"apply_grain": 0}
                if tick == MAX and not actual:
                    expected = {}
                counts["disabled"] += 1
            else:
                model, seed = model_seed
                expected = model.expected(seed, row[3], limited)
                counts["active"] += 1
        counts["syntax_fields"] += len(expected)
        if expected != actual:
            missing = {k: v for k, v in expected.items() if k not in actual}
            extra = {k: v for k, v in actual.items() if k not in expected}
            wrong = {k: [v, actual[k]] for k, v in expected.items() if k in actual and actual[k] != v}
            errors.append({"header": index, "target": row[6] if row[0] == "N" else row[1],
                           "missing": missing, "extra": extra, "wrong": wrong})
    return counts, errors


def archived_case(root, mode):
    def read_json(name):
        return json.loads((root / name).read_text(encoding="utf-8"))
    frame_data = read_json(mode + "-base-frames.json")
    tb = Fraction(frame_data["streams"][0]["time_base"])
    pts = [int(f["pts"]) * tb for f in frame_data["frames"]]
    active = {}
    # Reconstruct EXACT fixture from the preceding committed experiment.
    for i, pt in enumerate(pts):
        if i % 3:
            model = Model((0, 6, 0, 8, 0, 1, 0, 0, 0, 0, 0, 0),
                          (((0, 10+i%30), (255, 50+i%40)), (), ()), ((), (), ()))
            active[ticks(pt)] = (model, 100 + i)
    report = {}
    for label in ("stock", "fixed"):
        trace = (root / (mode + "-" + label + ".trace.log")).read_text(encoding="utf-8")
        packets = read_trace(trace, read_json(mode + "-" + label + "-packets.json"))
        rows, topology = make_plan(packets, pts)
        fields = read_payloads(trace, True)
        counts, errors = compare_payloads(rows, fields, active, True)
        report[label] = dict(counts, mismatches=len(errors))
        require(bool(errors) == (label == "stock"), f"{mode} {label} unexpected audit result: {errors[:2]}")
        if label == "fixed":
            # Mutate a real active header; the oracle must identify the changed field.
            i = next(i for i, f in enumerate(fields) if f.get("apply_grain") == 1)
            tampered = [dict(f) for f in fields]
            tampered[i]["clip_to_restricted_range"] ^= 1
            _, wrong = compare_payloads(rows, tampered, active, True)
            require(len(wrong) == 1 and "clip_to_restricted_range" in wrong[0]["wrong"], "real header mutation was not detected")
    return report


def unit_cases():
    # Explicit chroma, lag 2, signed AR, all signalling branches, wrapped seed.
    p = (2, 8, 3, 10, 0, 1, 21, 32, 260, 42, 53, 380)
    coeff = tuple(range(-6, 6))
    model = Model(p, (((0, 7), (255, 22)), ((0, 12), (255, 34)), ((0, 15), (255, 45))),
                  (coeff, coeff + (7,), coeff + (-7,)))
    expected = model.expected(65535, 1, False)
    require(expected["grain_seed"] == 10955 and expected["clip_to_restricted_range"] == 0, "seed or full range")
    require(expected["ar_coeffs_y_plus_128[0]"] == 122 and expected["ar_coeffs_cb_plus_128[12]"] == 135 and
            expected["ar_coeffs_cr_plus_128[12]"] == 121 and expected["cb_offset"] == 260 and expected["cr_offset"] == 380,
            "signed coefficient or chroma offset encoding")
    rows = [["N", 0, 1, 1, 0, 0, 0]]
    active = {0: (model,65535)}
    require(not compare_payloads(rows,[expected],active,False)[1], "known good full syntax rejected")
    for field in expected:
        changed = dict(expected)
        changed[field] ^= 1
        _, errors = compare_payloads(rows,[changed],active,False)
        require(len(errors)==1 and field in errors[0]["wrong"], f"mutation missed: {field}")
        missing = dict(expected)
        del missing[field]
        _, errors = compare_payloads(rows,[missing],active,False)
        require(len(errors)==1 and field in errors[0]["missing"], f"missing field missed: {field}")
    inherited = Model(p[:4]+(1,)+p[5:], (model.curves[0],(),()), model.coeffs)
    f = inherited.expected(5,0,True)
    require(f["chroma_scaling_from_luma"] == 1 and f["clip_to_restricted_range"] == 1 and
            "update_grain" not in f and "cb_offset" not in f and "num_cb_points" not in f and
            f["ar_coeffs_cr_plus_128[12]"] == 121, "from-luma conditional syntax")
    return {"explicit_chroma_fields": len(expected), "mutation_checks": 2*len(expected),
            "chroma_from_luma_fields": len(f)}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("evidence", type=Path)
    parser.add_argument("report", type=Path)
    args = parser.parse_args()
    report = {"unit": unit_cases()}
    for mode in ("cfr","vfr"):
        report[mode] = archived_case(args.evidence,mode)
    args.report.write_text(json.dumps(report,indent=2)+"\n",encoding="utf-8")
    print(json.dumps(report,sort_keys=True))


if __name__ == "__main__":
    main()
