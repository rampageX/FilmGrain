#!/usr/bin/env python3
"""Regenerate/verify stock facts from a pinned FGG Fork Git commit.

Curated FGS aliases, approximation rules, stable IDs and profiles are retained.
New FGG stocks get a stable normalized ID and empty aliases; removals/renames
require review so an existing association cannot silently change.
"""
import argparse
import json
import re
import subprocess
from pathlib import Path

MAP = Path(__file__).resolve().parents[2] / "_LUT_Tools/FilmLut/film_stock_map.json"
REPO = "rampageX/FilmGrain-Generator"


def git(root, *args):
    return subprocess.check_output(["git", "-C", str(root), *args])


def read(root, ref, path):
    return json.loads(git(root, "show", f"{ref}:film-grain-generator/{path}"))


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--fgg-root", type=Path, required=True)
    p.add_argument("--ref", help="FGG commit to sync; defaults to current map's pinned commit")
    p.add_argument("--check", action="store_true")
    args = p.parse_args()
    current = json.loads(MAP.read_text(encoding="utf-8"))
    ref = git(args.fgg_root, "rev-parse", args.ref or current["source"].split("@", 1)[1]).decode().strip()
    fixed = read(args.fgg_root, ref, "upstream-120/fixed.json")
    models = read(args.fgg_root, ref, "upstream-120/grain_model.json")["films"]
    classic = read(args.fgg_root, ref, "fixed.json")
    if set(fixed) != set(models) or not set(classic) <= set(fixed):
        raise SystemExit("FGG catalogs disagree; review source before updating")
    existing = {s["name"]: s for s in current["stocks"]}
    if len(existing) != len(current["stocks"]) or set(existing) - set(fixed):
        raise SystemExit("Existing FGS stock was removed/renamed; review stable IDs explicitly")
    stocks = []
    for name in sorted(fixed, key=str.casefold):
        old = existing.get(name, {})
        film_type = models[name].get("type")
        if film_type not in {"bw_neg", "color_neg", "color_rev"}:
            raise SystemExit(f"Unknown FGG film type for {name}: {film_type!r}")
        stocks.append({
            "id": old.get("id", re.sub(r"[^a-z0-9]+", "_", name.lower()).strip("_")),
            "name": name,
            "classic": name in classic,
            "film_type": film_type,
            "aliases": old.get("aliases", []),
            "approximate": old.get("approximate", []),
            "profiles": old.get("profiles", []),
        })
    if len({s["id"] for s in stocks}) != len(stocks):
        raise SystemExit("Generated stock ID collision; review before updating")
    result = {"schema": 1, "source": f"{REPO}@{ref}", "stocks": stocks}
    if args.check:
        if result != current:
            raise SystemExit("FGS film catalog does not match pinned FGG source; run sync without --check")
    else:
        MAP.write_text(json.dumps(result, indent=2, ensure_ascii=False) + "\n", encoding="utf-8", newline="\n")
    print(f"PASS: {len(stocks)} FGG stocks, {sum(s['classic'] for s in stocks)} Classic, "
          f"{sum(s['film_type'] == 'bw_neg' for s in stocks)} BW, source {ref}")


if __name__ == "__main__":
    main()
