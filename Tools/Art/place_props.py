#!/usr/bin/env python3
"""Proposes where the colony props go (NightSceneBuilder.ColonyProps), from the built map.

Input: a dump of the map's blocked cells (one character per cell, top row first: '#' walls and buildings, 'F' fence,
'P' props, '.' open), made in the editor from the Dev_Sandbox scene before any props are placed. Output: C# table lines
to paste into NightSceneBuilder.ColonyProps (then tuned by hand if needed).

Rules: a solid prop stands against one building's wall, off the streets, clear of the keep-clear
spots (pads, vents, lamps, turret squares, gate posts, hideouts, the quest pieces), with a free cell all round it
apart from its wall and three straight out from it, so no walkway gets narrow. Each kind prefers the buildings it
belongs to and spreads out from its own kind. Overhead cables go across 2-4 cell alleys between buildings.

Usage: python3 Tools/Art/place_props.py <map.txt>
"""
import math
import pathlib
import random
import re
import sys

from PIL import Image

ROOT = pathlib.Path(__file__).resolve().parents[2]
BUILDER = ROOT / "Assets/Scripts/Editor/NightScene/NightSceneBuilder.cs"
PROPS = ROOT / "Assets/Art/Sprites/Props"
W, H = 124, 88

STREETS = [(9, 41, 106, 6), (26, 9, 6, 32), (53, 47, 6, 32), (9, 62, 44, 2), (59, 62, 56, 2), (9, 24, 17, 2), (32, 24, 83, 2),
           (84, 9, 2, 15), (84, 26, 2, 15), (84, 47, 2, 15), (84, 64, 2, 15), (55, 9, 2, 15), (55, 26, 2, 15), (30, 47, 2, 15), (30, 64, 2, 15)]
KEEP_RECTS = [(108, 27, 6, 6), (10, 33, 6, 6), (19, 64, 5, 5), (79, 10, 5, 5), (45, 48, 6, 6), (58, 35, 6, 4), (104, 10, 3, 3),
              (91, 14, 2, 2), (111, 55, 2, 2), (110, 69, 2, 2), (23, 38, 2, 2)]
KEEP_POINTS = [  # (x, y, radius in cells)
    *[(x, y, 2.0) for x, y in [(93, 52), (22, 30), (76, 68), (46, 14), (113, 17)]],                        # vents
    *[(x, y, 4.0) for x, y in [(109, 38), (62, 67), (21, 13), (36, 50), (66, 49)]],                       # turret squares
    *[(x, y, 3.0) for x, y in [(110.5, 44), (56, 74.5), (29, 13.5)]],                                     # gate posts
    *[(x, y, 2.0) for x, y in [(52.5, 76.6), (59.5, 76.6), (52.5, 48.6), (59.5, 48.6), (25.5, 10.6), (32.5, 10.6),
                               (25.5, 38.6), (32.5, 38.6), (113.6, 40.5), (113.6, 47.5), (10.6, 40.5), (10.6, 47.5),
                               (73.6, 40.5), (73.6, 47.5), (92.6, 40.5), (92.6, 47.5), (52.5, 64.6), (59.5, 60.6),
                               (52.6, 40.5), (59.4, 40.5), (24.6, 47.5), (33.4, 47.5), (25.5, 26.6), (32.5, 22.6)]],  # lamps
]
# Kind -> (building types it stands by, how many).
KINDS = {
    "prop_tank": (("messhall", "warehouse"), 4), "prop_scrubber": (("barracks",), 5), "prop_heatx": (("comms", "machine"), 4),
    "prop_gasrack": (("workshop",), 3), "prop_compactor": (("messhall",), 3), "prop_spool": (("workshop", "warehouse"), 3),
    "prop_charger": (("workshop",), 3), "prop_junction": (("comms", "barracks", "machine"), 4), "prop_weather": (("comms",), 2),
    "prop_hydro": (("messhall", "barracks"), 2), "prop_lockers": (("barracks",), 3), "prop_solar": (("comms",), 3),
    "prop_container": (("warehouse",), 3), "prop_hauler": (("warehouse",), 2), "prop_pallet": (("warehouse", "workshop"), 4),
    "prop_drone": (("warehouse", "comms"), 2),
}
DECALS = {}   # ground decals were all dropped (Colony Dressing review)
CABLES = 10   # overhead cables, each across a 2-4 cell alley between two buildings


def in_rect(x, y, r):
    return r[0] <= x < r[0] + r[2] and r[1] <= y < r[1] + r[3]


def main():
    rows = pathlib.Path(sys.argv[1]).read_text().split("\n")[:H]
    blocked = {(x, y) for y in range(H) for x in range(W) if rows[H - 1 - y][x] != "."}
    source = BUILDER.read_text()
    table = source[source.index("ColonyBuildings ="):source.index("};", source.index("ColonyBuildings ="))]
    buildings = []
    for name, x, y in re.findall(r'\("(bld_\w+)", new\((\d+), (\d+)\)\)', table):
        im = Image.open(ROOT / "Assets/Art/Sprites/Buildings" / f"{name}.png")
        kind = name.split("_")[1]
        buildings.append((kind, (int(x), int(y), im.width // 16, im.height // 16)))

    def street(x, y, verge=1):
        return any(in_rect(x, y, (r[0] - verge, r[1] - verge, r[2] + 2 * verge, r[3] + 2 * verge)) for r in STREETS)

    def keep(x, y):
        if any(in_rect(x, y, (r[0] - 1, r[1] - 1, r[2] + 2, r[3] + 2)) for r in KEEP_RECTS):
            return True
        return any(math.hypot(x + 0.5 - px, y + 0.5 - py) < rad for px, py, rad in KEEP_POINTS)

    def inside(x, y):
        return 10 <= x <= 113 and 10 <= y <= 77

    taken = set()   # cells of placed props plus their ring

    def fits(rect, bld):
        x0, y0, w, h = rect
        cells = [(x, y) for x in range(x0, x0 + w) for y in range(y0, y0 + h)]
        if any(c in blocked or c in taken or street(*c, verge=0) or keep(*c) or not inside(*c) for c in cells):
            return None
        # Which side touches the building, along its whole length.
        bx, by, bw, bh = bld
        def touch(edge):
            return sum(1 for c in edge if c in blocked and in_rect(*c, bld)) * 2 >= len(edge)
        sides = {
            "s": touch([(x, y0 - 1) for x in range(x0, x0 + w)]),
            "n": touch([(x, y0 + h) for x in range(x0, x0 + w)]),
            "w": touch([(x0 - 1, y) for y in range(y0, y0 + h)]),
            "e": touch([(x0 + w, y) for y in range(y0, y0 + h)]),
        }
        side = next((s for s, ok in sides.items() if ok), None)
        if side is None:
            return None
        # A free cell all round apart from the building, and three straight out.
        for x in range(x0 - 1, x0 + w + 1):
            for y in range(y0 - 1, y0 + h + 1):
                if (x, y) in cells or in_rect(x, y, bld):
                    continue
                if (x, y) in blocked or (x, y) in taken:
                    return None
        # No sealed pockets: every open cell next to the prop still has another open neighbour (a notch in a wall
        # beside it would otherwise be shut in).
        for x, y in cells:
            for c in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
                if c in cells or c in blocked:
                    continue
                exits = [n for n in ((c[0] + 1, c[1]), (c[0] - 1, c[1]), (c[0], c[1] + 1), (c[0], c[1] - 1))
                         if n not in cells and n not in blocked and n not in taken]
                if not exits:
                    return None
        out = {"s": (0, 1), "n": (0, -1), "w": (1, 0), "e": (-1, 0)}[side]
        for step in range(1, 4):
            for x in range(x0, x0 + w):
                for y in range(y0, y0 + h):
                    c = (x + out[0] * step, y + out[1] * step)
                    if c not in cells and (c in blocked or c in taken):
                        return None
        return cells

    rng = random.Random(1113)
    placed = []   # (kind, x, y, w, h)
    order = [k for k in KINDS for _ in range(KINDS[k][1])]
    rng.shuffle(order)
    for kind in order:
        im = Image.open(PROPS / f"{kind}_1.png")
        w, h = im.width // 16, im.height // 16
        best = None
        for btype, bld in buildings:
            if btype not in KINDS[kind][0]:
                continue
            bx, by, bw, bh = bld
            for x0 in range(bx - w, bx + bw + 1):
                for y0 in range(by - h, by + bh + 1):
                    for rw, rh in {(w, h), (h, w)} if kind in ("prop_scrubber", "prop_hauler") else {(w, h)}:
                        cells = fits((x0, y0, rw, rh), bld)
                        if cells is None:
                            continue
                        # Spread: far from props of the same kind, a bit from any prop.
                        same = min((math.hypot(x0 - p[1], y0 - p[2]) for p in placed if p[0] == kind), default=60)
                        anyp = min((math.hypot(x0 - p[1], y0 - p[2]) for p in placed), default=60)
                        score = min(same, 30) + 0.3 * min(anyp, 12) + rng.random()
                        if best is None or score > best[0]:
                            best = (score, x0, y0, rw, rh, cells)
        if best is None:
            print(f"// no spot for {kind}", file=sys.stderr)
            continue
        _, x0, y0, rw, rh, cells = best
        placed.append((kind, x0, y0, rw, rh))
        for x in range(x0 - 1, x0 + rw + 1):
            for y in range(y0 - 1, y0 + rh + 1):
                taken.add((x, y))

    # Decals: open floor (not street) within 3 cells of a building, not on props or each other.
    decal_taken = set(taken)
    decals = []
    for kind, count in DECALS.items():
        im = Image.open(PROPS / f"{kind}_1.png")
        w, h = im.width // 16, im.height // 16
        for _ in range(count):
            for _try in range(2000):
                x0, y0 = rng.randrange(10, 114 - w), rng.randrange(10, 78 - h)
                cells = [(x, y) for x in range(x0, x0 + w) for y in range(y0, y0 + h)]
                if any(c in blocked or c in decal_taken or street(*c, verge=0) or keep(*c) for c in cells):
                    continue
                near = any((x, y) in blocked for x in range(x0 - 3, x0 + w + 3) for y in range(y0 - 3, y0 + h + 3))
                if not near:
                    continue
                decals.append((kind, x0, y0, w, h))
                decal_taken.update((x, y) for x in range(x0 - 2, x0 + w + 2) for y in range(y0 - 2, y0 + h + 2))
                break

    # Overhead cables: a run of 2-4 open cells (not a street) with a building cell at each end, along a row (or a
    # column, turned); the cable (4 cells) rests its ends on the roofs. Spread out over the map.
    spans = []
    for y in range(10, 78):
        for x in range(10, 110):
            for length in (2, 3, 4):
                if (x, y) in blocked and (x + length + 1, y) in blocked and all((x + i, y) not in blocked and not street(x + i, y, verge=0) for i in range(1, length + 1)):
                    spans.append((x + 1 + (length - 4) / 2, y, False))
    for x in range(10, 114):
        for y in range(10, 74):
            for length in (2, 3, 4):
                if (x, y) in blocked and (x, y + length + 1) in blocked and all((x, y + i) not in blocked and not street(x, y + i, verge=0) for i in range(1, length + 1)):
                    spans.append((x, y + 1 + (length - 4) / 2, True))
    cables = []
    rng.shuffle(spans)
    for sx, sy, turned in spans:
        if len(cables) == CABLES:
            break
        if all(math.hypot(sx - cx, sy - cy) > 12 for cx, cy, _ in cables):
            cables.append((sx, sy, turned))

    for kind, x0, y0, w, h in placed + decals:
        turned = "true" if (w, h) != tuple(v // 16 for v in Image.open(PROPS / f"{kind}_1.png").size) else "false"
        print(f'("{kind}", new({x0}, {y0}), {turned}),')
    for sx, sy, turned in cables:
        print(f'("cable", new({sx:g}f, {sy:g}f), {"true" if turned else "false"}),')
    print(f"// {len(placed)} props, {len(decals)} decals, {len(cables)} cables", file=sys.stderr)


if __name__ == "__main__":
    main()
