#!/usr/bin/env python3
"""Lit windows and indicator lights for the colony buildings and props (Props/Glow/), taken from each roof sprite's own pixels.

- Windows and skylights: groups of the glass blues that hold some light glass (#8fb0c2) and are window-sized, recoloured
  to warm palette tones, written as Assets/Art/Sprites/Buildings/Glow/<building>_windows.png.
- Light dots (Assets/Art/Sprites/Glow/): a beacon, chase and status lamps, a moth.
- Indicator lights: tiny groups (1-4 px) of the palette's signal colours (red, greens, pale yellow), split in two
  alternating sets: <building>_lights_a.png and _lights_b.png.

The game draws these over the building unlit, so they show in the dark, and switches them with the power
(World/Ambient/Glow). Each output is the building's size, so it sits exactly on it.

Usage: python3 Tools/Art/building_glow.py
"""
import pathlib

from PIL import Image

ROOT = pathlib.Path(__file__).resolve().parents[2]
BUILDINGS = ROOT / "Assets" / "Art" / "Sprites" / "Buildings"
OUT = BUILDINGS / "Glow"

LIGHT_GLASS = (0x8f, 0xb0, 0xc2)
GLASS = {LIGHT_GLASS, (0x55, 0x70, 0x86), (0x33, 0x47, 0x5a)}
# Glass recoloured to lamp-lit tones from the shared palette, light to dark.
WARM = {LIGHT_GLASS: (0xf9, 0xc2, 0x2b), (0x55, 0x70, 0x86): (0xd0, 0x8c, 0x5a), (0x33, 0x47, 0x5a): (0xb0, 0x66, 0x3f)}
SIGNAL = {(0xb3, 0x38, 0x31), (0x52, 0xb0, 0x6d), (0xfb, 0xff, 0x86), (0xa5, 0xd8, 0x3a), (0xd5, 0xf0, 0x7a), (0x6f, 0xa8, 0x32)}
WINDOW_MAX = 600    # pixels: bigger blue areas are painted metal, not glass
WINDOW_MIN = 12     # pixels: smaller bits are glints on metal
LIGHT_MAX = 4


def groups(image, colours):
    """Connected groups (4-neighbour) of pixels whose colour is in colours."""
    px = image.load()
    seen = set()
    for y in range(image.height):
        for x in range(image.width):
            if (x, y) in seen or px[x, y][3] < 200 or px[x, y][:3] not in colours:
                continue
            stack, group = [(x, y)], []
            seen.add((x, y))
            while stack:
                cx, cy = stack.pop()
                group.append((cx, cy))
                for nx, ny in ((cx + 1, cy), (cx - 1, cy), (cx, cy + 1), (cx, cy - 1)):
                    if 0 <= nx < image.width and 0 <= ny < image.height and (nx, ny) not in seen:
                        p = px[nx, ny]
                        if p[3] >= 200 and p[:3] in colours:
                            seen.add((nx, ny))
                            stack.append((nx, ny))
            yield group


PROPS = ROOT / "Assets" / "Art" / "Sprites" / "Props"
PROP_LIGHT_MAX = 40   # a prop's status lamp can be a bigger ring (the charger's)
LIT_PROPS = {"prop_charger", "prop_junction", "prop_hydro", "prop_drone"}   # the rest have no lamps (paint isn't a light)


def main():
    for folder in (OUT, PROPS / "Glow"):
        folder.mkdir(exist_ok=True)
        for old in folder.glob("*.png"):
            old.unlink()
            old.with_suffix(".png.meta").unlink(missing_ok=True)
    for path in sorted(BUILDINGS.glob("bld_*.png")) + sorted(p for p in PROPS.glob("prop_*.png") if p.stem.rsplit("_", 1)[0] in LIT_PROPS):
        prop = path.parent == PROPS
        out = PROPS / "Glow" if prop else OUT
        image = Image.open(path).convert("RGBA")
        px = image.load()
        windows = Image.new("RGBA", image.size, (0, 0, 0, 0))
        lights = [Image.new("RGBA", image.size, (0, 0, 0, 0)) for _ in range(2)]
        lit = 0
        for group in groups(image, GLASS):
            light = sum(1 for x, y in group if px[x, y][:3] == LIGHT_GLASS)
            xs, ys = [x for x, _ in group], [y for _, y in group]
            box = (max(xs) - min(xs) + 1) * (max(ys) - min(ys) + 1)
            # A pane is a solid block; thin rims (a fan's highlight ring, a frame's edge) and specks aren't glass.
            if light < 2 or len(group) < WINDOW_MIN or len(group) > WINDOW_MAX or len(group) < box * 0.5:
                continue
            for x, y in group:
                windows.putpixel((x, y), WARM[px[x, y][:3]] + (255,))
            lit += len(group)
        n = 0
        for group in groups(image, SIGNAL):
            if len(group) > (PROP_LIGHT_MAX if prop else LIGHT_MAX):
                continue
            for x, y in group:
                lights[n % 2].putpixel((x, y), px[x, y])
            n += 1
        if lit:
            windows.save(out / f"{path.stem}_windows.png")
        for i, layer in enumerate(lights):
            if layer.getbbox():
                layer.save(out / f"{path.stem}_lights_{'ab'[i]}.png")
        print(f"{path.stem}: {lit} window px, {n} lights")


# Small light shapes for beacons, chase lights, status lamps and moths, in palette colours: (name, colour, pattern)
# where the pattern rows are "#" for the colour and "o" for the pale core.
DOTS = [
    ("beacon_red", (0xb3, 0x38, 0x31), [".#.", "#o#", ".#."]),
    ("dot_amber", (0xf7, 0x96, 0x17), ["#o", "##"]),
    ("dot_green", (0x52, 0xb0, 0x6d), ["#o", "##"]),
    ("moth", (0xe8, 0xe4, 0xd4), ["o"]),
]
CORE = (0xfb, 0xff, 0x86)


def dots():
    folder = ROOT / "Assets" / "Art" / "Sprites" / "Glow"
    folder.mkdir(exist_ok=True)
    for name, colour, rows in DOTS:
        image = Image.new("RGBA", (len(rows[0]), len(rows)), (0, 0, 0, 0))
        for y, row in enumerate(rows):
            for x, c in enumerate(row):
                if c != ".":
                    image.putpixel((x, y), (CORE if c == "o" and name != "moth" else colour) + (255,))
        image.save(folder / f"{name}.png")


if __name__ == "__main__":
    main()
    dots()
