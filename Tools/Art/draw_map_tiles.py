#!/usr/bin/env python3
"""Draws the top-down fence, gate and crate tiles (16x16) into Assets/Art/Map/.

The PALands packs only have fences and crates in 3/4 view, so these are drawn here, in colours picked to sit
with the packs. Run it again after changing anything; NightSceneBuilder picks the tiles up on the next rebuild.

  fence_<mask>.png   chain-link fence seen from above. mask = the sides it joins: N=1, E=2, S=4, W=8.
                     A cell joined on one side only is the end next to a gate and gets a heavier post.
  fence_broken_h_1/2.png, fence_broken_v_1/2.png   a smashed fence section (a breach), lying across the gap.
  gate_h.png, gate_v.png   hazard stripes and a sliding-gate rail painted across a gate opening.
  crate_wood.png, crate_military.png, barrel.png   obstacles, seen from the top.
  road_dash_h.png, road_dash_v.png   worn yellow centre-line dash for the main street, on the cell's bottom /
                     left edge (so it sits between two rows / columns of a 6-wide street).
  road_edge_b/t/l/r.png   worn pale edge line along one side of a cell, for the roads outside the fence.

Usage: python3 Tools/Art/draw_map_tiles.py
"""
import pathlib
import sys

from PIL import Image

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import palette  # noqa: E402  (the game's shared palette, Tools/Art/palette.py)

OUT = pathlib.Path(__file__).resolve().parents[2] / "Assets" / "Art" / "Map"
S = 16
CLEAR = (0, 0, 0, 0)

# Palette (picked to sit with PALands' greys, olives and rust).
OUTLINE = (18, 20, 22, 255)
POST = (52, 60, 66, 255)
POST_LIGHT = (150, 160, 164, 255)
RAIL = (128, 138, 142, 255)
RAIL_DARK = (78, 86, 92, 255)
MESH = (104, 114, 120, 200)
WIRE = (176, 182, 184, 255)
SHADOW = (0, 0, 0, 95)
HAZARD = (212, 168, 52, 255)
HAZARD_DARK = (30, 30, 28, 255)
TRACK = (96, 100, 104, 255)
WOOD = [(122, 86, 56, 255), (104, 72, 46, 255), (138, 100, 66, 255)]
WOOD_DARK = (66, 45, 30, 255)
METAL = (120, 126, 128, 255)
OLIVE = (86, 92, 66, 255)
OLIVE_DARK = (58, 64, 48, 255)
OLIVE_LIGHT = (116, 122, 90, 255)
STENCIL = (176, 168, 120, 255)

N, E, SOUTH, W = 1, 2, 4, 8


def new():
    return Image.new("RGBA", (S, S), CLEAR)


def put(img, x, y, colour):
    if 0 <= x < img.width and 0 <= y < img.height:
        img.putpixel((x, y), colour)


def with_shadow(img, dx=1, dy=1):
    """Composites a soft shadow of the drawing under it, offset down and to the right."""
    shadow = new()
    for y in range(S):
        for x in range(S):
            if img.getpixel((x, y))[3] > 0:
                put(shadow, x + dx, y + dy, SHADOW)
    shadow.alpha_composite(img)
    return shadow


# The fence rail picked on the Art Style Pass page (PixelLab Pro, 2026-11-07): its top segment, rows 6-12, is the
# rail band used for every straight run; posts are drawn here at the joins.
PRO_FENCE = pathlib.Path(__file__).resolve().parents[2] / "Art" / "PixelLab" / "pro" / "tile_fence_51.png"


def pro_band():
    """The Pro rail as a 16x7 east-west band, or None without the file."""
    if not PRO_FENCE.exists():
        return None
    return Image.open(PRO_FENCE).convert("RGBA").crop((8, 6, 24, 13))


def fence(mask):
    band = pro_band()
    if band is not None:
        return fence_pro(mask, band)
    return fence_drawn(mask)


def fence_pro(mask, band):
    """The Pro rail toward each joined side (rotated for north-south), with a post at the centre."""
    img = new()
    top = (S - band.height) // 2
    horizontal = Image.new("RGBA", (S, S), CLEAR)
    horizontal.alpha_composite(band, (0, top))
    vertical = horizontal.rotate(90)
    halves = {
        W: (horizontal, (0, 0, S // 2 + 1, S)),
        E: (horizontal, (S // 2 - 1, 0, S, S)),
        N: (vertical, (0, 0, S, S // 2 + 1)),
        SOUTH: (vertical, (0, S // 2 - 1, S, S)),
    }
    for side, (source, box) in halves.items():
        if mask & side:
            img.alpha_composite(source.crop(box), box[:2])
    end = bin(mask).count("1") == 1
    size = 6 if end else 4
    p0 = 8 - size // 2
    for y in range(p0, p0 + size):
        for x in range(p0, p0 + size):
            edge = x in (p0, p0 + size - 1) or y in (p0, p0 + size - 1)
            put(img, x, y, OUTLINE if edge else POST)
    put(img, p0 + 1, p0 + 1, POST_LIGHT)
    if end:
        for y in range(p0 + 2, p0 + 4):
            for x in range(p0 + 2, p0 + 4):
                put(img, x, y, HAZARD)
    return with_shadow(img, 1, 2)


def fence_drawn(mask):
    """A chain-link fence line through the middle of the cell toward each joined side, posts and barbed wire on
    top. Rows run east-west, columns north-south; image y runs down (north is up)."""
    img = new()
    c0, c1 = 6, 9  # the fence band, 4 px wide, centred
    reach = {
        N: [(x, y) for y in range(0, c1 + 1) for x in range(c0, c1 + 1)],
        SOUTH: [(x, y) for y in range(c0, S) for x in range(c0, c1 + 1)],
        W: [(x, y) for x in range(0, c1 + 1) for y in range(c0, c1 + 1)],
        E: [(x, y) for x in range(c0, S) for y in range(c0, c1 + 1)],
    }
    for side, cells in reach.items():
        if not mask & side:
            continue
        vertical = side in (N, SOUTH)
        for x, y in cells:
            along = y if vertical else x
            across = (x if vertical else y) - c0
            if across in (1, 2):
                # Top rail: light on the upper/left edge, dark below.
                put(img, x, y, RAIL if across == 1 else RAIL_DARK)
            elif (along + across) % 2 == 0:
                # Chain-link mesh, a thin diamond weave either side of the rail.
                put(img, x, y, MESH)
        # Barbed wire coiled along the top, every 4 px.
        for x, y in cells:
            along = y if vertical else x
            across = (x if vertical else y) - c0
            if along % 4 == 1 and across in (0, 3):
                put(img, x, y, WIRE)
    # A post at the centre; a heavier one where the fence ends at a gate.
    end = bin(mask).count("1") == 1
    size = 6 if end else 4
    p0 = 8 - size // 2
    for y in range(p0, p0 + size):
        for x in range(p0, p0 + size):
            edge = x in (p0, p0 + size - 1) or y in (p0, p0 + size - 1)
            put(img, x, y, OUTLINE if edge else POST)
    put(img, p0 + 1, p0 + 1, POST_LIGHT)
    if end:
        # A hazard-yellow cap on gate posts.
        for y in range(p0 + 2, p0 + 4):
            for x in range(p0 + 2, p0 + 4):
                put(img, x, y, HAZARD)
    return with_shadow(img, 1, 2)


def gate(vertical):
    """Hazard stripes painted across the opening, with the sliding gate's rail down the middle."""
    img = new()
    for y in range(S):
        for x in range(S):
            along, across = (y, x) if vertical else (x, y)
            if 4 <= across <= 11:
                if across in (7, 8):
                    put(img, x, y, TRACK if across == 7 else OUTLINE)
                else:
                    stripe = ((along + across) // 3) % 2 == 0
                    colour = HAZARD if stripe else HAZARD_DARK
                    put(img, x, y, colour[:3] + (170,))
    return img


def box(img, x0, y0, x1, y1, fill, outline):
    for y in range(y0, y1 + 1):
        for x in range(x0, x1 + 1):
            edge = x in (x0, x1) or y in (y0, y1)
            put(img, x, y, outline if edge else fill)


def crate_wood():
    img = new()
    box(img, 1, 1, 13, 13, WOOD[0], OUTLINE)
    for y in range(2, 13):
        plank = (y - 2) // 3
        for x in range(2, 13):
            colour = WOOD[plank % 3]
            if (y - 2) % 3 == 2:
                colour = WOOD_DARK  # the gap between planks
            put(img, x, y, colour)
    # Cross brace and metal corners.
    for i in range(2, 13):
        put(img, i, i, WOOD_DARK)
    for x, y in [(2, 2), (12, 2), (2, 12), (12, 12), (3, 2), (2, 3), (11, 2), (12, 3), (2, 11), (3, 12), (12, 11), (11, 12)]:
        put(img, x, y, METAL)
    for x in range(2, 13):
        put(img, x, 2, WOOD[2] if (x, 2) not in [(2, 2), (3, 2), (11, 2), (12, 2)] else METAL)
    return with_shadow(img, 2, 2)


def crate_military():
    img = new()
    box(img, 1, 2, 14, 13, OLIVE, OUTLINE)
    for x in range(2, 14):
        put(img, x, 3, OLIVE_LIGHT)
    for y in range(3, 13):
        put(img, 2, y, OLIVE_LIGHT)
    # Lid seam, handles and a stencilled mark.
    for x in range(2, 14):
        put(img, x, 7, OLIVE_DARK)
    for x in (4, 5, 10, 11):
        put(img, x, 12, OLIVE_DARK)
    for x, y in [(7, 9), (8, 9), (6, 10), (9, 10), (7, 11), (8, 11), (7, 10), (8, 10)]:
        put(img, x, y, STENCIL)
    for x, y in [(4, 5), (5, 5), (6, 5), (9, 5), (10, 5), (11, 5)]:
        put(img, x, y, STENCIL)
    return with_shadow(img, 2, 1)


def barrel():
    img = new()
    cx, cy, r = 7.5, 7.5, 6.6
    for y in range(S):
        for x in range(S):
            d = ((x - cx) ** 2 + (y - cy) ** 2) ** 0.5
            if d <= r:
                if d > r - 1.2:
                    colour = OUTLINE
                elif d > r - 2.4:
                    colour = OLIVE_LIGHT if x + y < 14 else OLIVE_DARK  # the rim, lit from the top-left
                elif d < 1.6:
                    colour = METAL  # the bung
                else:
                    colour = OLIVE
                put(img, x, y, colour)
    return with_shadow(img, 1, 2)


def road_dash(vertical):
    img = new()
    for i in range(4, 12):
        for j in (0, 1):
            x, y = (j, i) if vertical else (i, S - 1 - j)
            put(img, x, y, (*HAZARD[:3], 150 if (i + j) % 5 else 90))
    return img


def road_edge(side):
    """A worn pale line, 2 px wide, along one side of the cell (b, t, l or r)."""
    img = new()
    for i in range(S):
        for j in (1, 2):
            x, y = {"b": (i, S - 1 - j), "t": (i, j), "l": (j, i), "r": (S - 1 - j, i)}[side]
            worn = (i * 7 + j * 3) % 11 == 0
            put(img, x, y, (196, 200, 192, 60 if worn else 135))
    return img


def fence_broken(vertical, seed):
    """A smashed fence section (a breach): bent rail pieces and debris lying across the gap, no post."""
    import random
    r = random.Random(seed)
    img = new()
    band = pro_band()
    if band is not None:
        # Two broken rail stubs, pushed in from the edges and tilted.
        left = band.crop((0, 0, 6, band.height)).rotate(r.choice([18, 25, 32]), expand=True)
        right = band.crop((10, 0, 16, band.height)).rotate(-r.choice([15, 22, 30]), expand=True)
        img.alpha_composite(left, (0, 4))
        img.alpha_composite(right, (S - right.width, 6))
    # Debris and wire bits scattered across the gap.
    for _ in range(14):
        x, y = r.randrange(2, S - 2), r.randrange(3, S - 3)
        put(img, x, y, r.choice([RAIL_DARK, POST, WIRE, OUTLINE]))
    if vertical:
        img = img.rotate(90)
    return with_shadow(img, 1, 1)


def landing_pad():
    """The supply drop's landing pad (side task), 5x5 cells: a concrete slab with a hazard-striped rim, a painted ring
    and an H, and an amber light in each corner. Top-down, flat on the ground."""
    size = 5 * S
    img = Image.new("RGBA", (size, size), CLEAR)
    concrete = [(78, 82, 84, 255), (72, 76, 78, 255), (84, 88, 90, 255)]
    for y in range(size):
        for x in range(size):
            put(img, x, y, concrete[(x * 7 + y * 13 + (x // 9) * 5) % 3])
    # Hazard rim: diagonal stripes 4 px wide inside a dark outline.
    for y in range(size):
        for x in range(size):
            edge = min(x, y, size - 1 - x, size - 1 - y)
            if edge == 0:
                put(img, x, y, OUTLINE)
            elif edge <= 4:
                put(img, x, y, HAZARD if ((x + y) // 4) % 2 == 0 else HAZARD_DARK)
    # Painted ring and an H in the middle.
    c = (size - 1) / 2
    for y in range(size):
        for x in range(size):
            d = ((x - c) ** 2 + (y - c) ** 2) ** 0.5
            if 26 <= d <= 28.5:
                put(img, x, y, STENCIL)
    for y in range(26, 54):
        for x in list(range(28, 32)) + list(range(48, 52)):
            put(img, x, y, STENCIL)
    for y in range(38, 42):
        for x in range(28, 52):
            put(img, x, y, STENCIL)
    # Corner lights.
    for cx, cy in [(8, 8), (size - 10, 8), (8, size - 10), (size - 10, size - 10)]:
        box(img, cx - 1, cy - 1, cx + 2, cy + 2, (249, 194, 43, 255), OUTLINE)
    return img


def breaker_box():
    """A stand-in for the lights-out task's breaker box (2x2 cells), seen from above: a grey steel cabinet with a
    hazard stripe and a red lamp, until a PixelLab version is picked."""
    size = 2 * S
    img = Image.new("RGBA", (size, size), CLEAR)
    box(img, 3, 5, 28, 26, (96, 104, 110, 255), OUTLINE)
    for x in range(4, 28):
        for y in range(6, 9):
            put(img, x, y, HAZARD if ((x + y) // 2) % 2 == 0 else HAZARD_DARK)
    box(img, 6, 12, 25, 23, (70, 76, 82, 255), OUTLINE)
    for x in (9, 14, 19):
        box(img, x, 15, x + 2, 20, RAIL, OUTLINE)
    box(img, 23, 10, 25, 12, (179, 56, 49, 255), OUTLINE)
    return img


_PALETTE = palette.palette()
_NEAREST = {}


class _Snapped:
    """Wraps a tile so .save() snaps its colours to the game's palette first. Alpha is kept as drawn: the fence mesh
    and the soft shadows stay see-through."""

    def __init__(self, image):
        self.image = image

    def save(self, path):
        pixels = self.image.load()
        for y in range(self.image.height):
            for x in range(self.image.width):
                r, g, b, a = pixels[x, y]
                if a:
                    pixels[x, y] = (*palette.nearest((r, g, b), _PALETTE, _NEAREST), a)
        self.image.save(path)


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    for mask in range(1, 16):
        _Snapped(fence(mask)).save(OUT / f"fence_{mask}.png")
    _Snapped(gate(False)).save(OUT / "gate_h.png")
    _Snapped(gate(True)).save(OUT / "gate_v.png")
    _Snapped(crate_wood()).save(OUT / "crate_wood.png")
    _Snapped(crate_military()).save(OUT / "crate_military.png")
    _Snapped(barrel()).save(OUT / "barrel.png")
    _Snapped(landing_pad()).save(OUT / "landing_pad.png")
    _Snapped(breaker_box()).save(OUT / "breaker_box.png")
    _Snapped(road_dash(False)).save(OUT / "road_dash_h.png")
    _Snapped(road_dash(True)).save(OUT / "road_dash_v.png")
    for i in range(2):
        _Snapped(fence_broken(False, 7 + i)).save(OUT / f"fence_broken_h_{i + 1}.png")
        _Snapped(fence_broken(True, 17 + i)).save(OUT / f"fence_broken_v_{i + 1}.png")
    for side in "btlr":
        _Snapped(road_edge(side)).save(OUT / f"road_edge_{side}.png")
    print(f"wrote {len(list(OUT.glob('*.png')))} tiles to {OUT}")


if __name__ == "__main__":
    main()
