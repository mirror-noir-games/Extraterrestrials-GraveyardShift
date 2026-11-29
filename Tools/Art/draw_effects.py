#!/usr/bin/env python3
"""Draws the small effect sprites into Assets/Art/Effects/: things too small for PixelLab (its smallest canvas is
32x32) or simple shapes that are cleaner drawn exactly.

  bullet.png      8x3   tracer: hot head, fading tail (points right)
  pellet.png      3x3   shotgun pellet, a glowing dot
  grenade.png     5x5   olive casing with a yellow band
  crosshair.png  11x11  four ticks around a centre dot, outlined so it reads on any floor
  hud_shelter.png 7x7   green cross, the shelter's mark on the night HUD's status panel
  hud_power.png   7x7   lightning bolt, the generator's mark on the status panel
  hud_ammo.png   10x10  an ammo box with three rounds on top: the squad's shared ammo on the weapon panel
  hud_talk.png    9x7   a little speaker with two sound waves: the marine talking on the radio (squad cards)
  burrow.png     24x20  a burrow Crawlers dug through the colony floor: a dark hole in a ring of thrown-up dirt
  acid_glob.png   7x7   a Spitter's glob: a bright green blob with a hot core
  acid_puddle.png 24x24 the puddle a glob leaves: uneven, sizzling green with bubbles
  blood_pool.png  32x32 a fallen marine's blood: a dark red pool with a few spatters, grown under the body
  wreck_fire_0..5.png 20x20  a fire on the destroyed generator seen from above: a flickering blob of flame, 6 frames
  scorch.png    120x88  the soot around the destroyed generator: an uneven black stain, darkest in the middle

Usage: python3 Tools/Art/draw_effects.py
"""
import pathlib
import sys

from PIL import Image

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import palette  # noqa: E402  (the game's shared palette, Tools/Art/palette.py)

OUT = pathlib.Path(__file__).resolve().parents[2] / "Assets" / "Art" / "Effects"

OUTLINE = (14, 15, 17, 255)
HOT = (255, 246, 214, 255)
YELLOW = (255, 214, 96, 255)
ORANGE = (240, 140, 40, 255)
OLIVE = (86, 92, 66, 255)
OLIVE_LIGHT = (128, 134, 98, 255)
WHITE = (236, 240, 238, 255)
MARKER = (242, 196, 64, 255)


def draw(size, pixels):
    image = Image.new("RGBA", size, (0, 0, 0, 0))
    for (x, y), colour in pixels.items():
        image.putpixel((x, y), colour)
    return image


def bullet():
    p = {}
    for x in range(8):
        # Tail fades out to the left, the head is white-hot on the right.
        alpha = int(40 + 215 * x / 7)
        p[(x, 1)] = (*(HOT if x >= 6 else YELLOW if x >= 3 else ORANGE)[:3], alpha)
    for x in (5, 6, 7):
        p[(x, 0)] = (*YELLOW[:3], 110)
        p[(x, 2)] = (*YELLOW[:3], 110)
    return draw((8, 3), p)


def pellet():
    p = {(1, 1): HOT}
    for xy in ((0, 1), (2, 1), (1, 0), (1, 2)):
        p[xy] = (*YELLOW[:3], 200)
    for xy in ((0, 0), (2, 0), (0, 2), (2, 2)):
        p[xy] = (*ORANGE[:3], 70)
    return draw((3, 3), p)


def grenade():
    p = {}
    for y in range(5):
        for x in range(5):
            corner = (x in (0, 4)) and (y in (0, 4))
            if corner:
                continue
            edge = x in (0, 4) or y in (0, 4)
            p[(x, y)] = OUTLINE if edge else OLIVE
    p[(1, 1)] = OLIVE_LIGHT
    for x in (1, 2, 3):
        p[(x, 2)] = YELLOW
    return draw((5, 5), p)


def crosshair():
    p = {}
    c = 5
    ticks = [(c, y) for y in (0, 1, 2)] + [(c, y) for y in (8, 9, 10)] + [(x, c) for x in (0, 1, 2)] + [(x, c) for x in (8, 9, 10)]
    for x, y in ticks:
        p[(x, y)] = WHITE
    p[(c, c)] = WHITE
    # Dark outline around every white pixel.
    for (x, y) in list(p):
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            nx, ny = x + dx, y + dy
            if 0 <= nx < 11 and 0 <= ny < 11 and (nx, ny) not in p:
                p[(nx, ny)] = (*OUTLINE[:3], 200)
    return draw((11, 11), p)


def shape(rows, colour):
    p = {}
    for y, row in enumerate(rows):
        for x, ch in enumerate(row):
            if ch == "#":
                p[(x, y)] = colour
    return draw((len(rows[0]), len(rows)), p)


def icon(rows, colours):
    """A small UI icon from text rows: each character picks a colour (space or '.' is clear)."""
    p = {}
    for y, row in enumerate(rows):
        for x, ch in enumerate(row):
            if ch in colours:
                p[(x, y)] = colours[ch]
    return draw((len(rows[0]), len(rows)), p)


# The HUD icons are drawn at the UI's pixel size (UiPixels.Size, 2 units), so they're about 1.5x the art pixels of
# the first 7 px versions and keep their size on screen. o = dark outline, # = colour, + = highlight.
OUTLINE = (18, 20, 22, 255)


def hud_shelter():
    # Green, never red on white: a red cross is a protected emblem.
    return icon(["...oooo...",
                 "...o++o...",
                 "...o+#o...",
                 "oooo+#oooo",
                 "o++++####o",
                 "o+#######o",
                 "oooo##oooo",
                 "...o##o...",
                 "...o##o...",
                 "...oooo..."], {"o": OUTLINE, "#": (47, 143, 85, 255), "+": (82, 176, 109, 255)})


def hud_power():
    return icon(["......ooo.",
                 ".....o++o.",
                 "....o+#o..",
                 "...o+#o...",
                 "..o+#oooo.",
                 ".o+#####o.",
                 ".oooo##o..",
                 "...o##o...",
                 "..o##o....",
                 "..ooo....."], {"o": OUTLINE, "#": (247, 150, 23, 255), "+": (249, 194, 43, 255)})


def hud_ammo():
    # An olive ammo box with a yellow stencil band and three brass rounds standing on its lid.
    return icon(["..o..o..o.",
                 ".obooboobo",
                 ".oBooBooBo",
                 "oooooooooo",
                 "o++++++++o",
                 "o#######+o",
                 "o##yyyy##o",
                 "o########o",
                 "o########o",
                 "oooooooooo"], {"o": OUTLINE, "#": OLIVE, "+": OLIVE_LIGHT, "y": YELLOW,
                                                    "b": (255, 214, 96, 255), "B": (196, 140, 52, 255)})


def hud_talk():
    # Speaker box and cone on the left, two arcs of sound on the right.
    return icon(["....oo.....+.",
                 "...o+o..+...+",
                 "oooo+o...+..+",
                 "o++++o.+.+..+",
                 "o+###o..+.+.+",
                 "o+###o..+.+.+",
                 "o+###o.+.+..+",
                 "oooo#o...+..+",
                 "...o#o..+...+",
                 "....oo.....+."], {"o": OUTLINE, "#": (247, 150, 23, 255), "+": (249, 194, 43, 255)})


def burrow():
    import math
    w, h = 24, 20
    p = {}
    cx, cy = (w - 1) / 2, (h - 1) / 2
    for y in range(h):
        for x in range(w):
            # An uneven oval: thrown-up dirt outside, the dark hole inside.
            dx, dy = (x - cx) / (w / 2), (y - cy) / (h / 2)
            wobble = 0.08 * math.sin(x * 1.7 + y * 0.9) + 0.06 * math.cos(y * 2.3)
            r = math.hypot(dx, dy) + wobble
            if r < 0.55:
                p[(x, y)] = (8, 6, 6, 255) if r < 0.42 else (24, 18, 14, 255)
            elif r < 0.78:
                light = (x + y) % 3 == 0
                p[(x, y)] = (92, 70, 48, 255) if light else (66, 50, 36, 255)
            elif r < 0.9 and (x * 7 + y * 3) % 4 == 0:
                p[(x, y)] = (78, 60, 42, 255)   # loose clods around the rim
    return draw((w, h), p)


def acid_glob():
    import math
    p = {}
    for y in range(7):
        for x in range(7):
            r = math.hypot(x - 3, y - 3)
            if r < 1.2:
                p[(x, y)] = (226, 255, 170, 255)
            elif r < 2.3:
                p[(x, y)] = (140, 236, 70, 255)
            elif r < 3.3 and (x + y) % 2 == 0 or r < 3.0:
                p[(x, y)] = (60, 150, 40, 255)
    return draw((7, 7), p)


def acid_puddle():
    import math
    n = 24
    p = {}
    c = (n - 1) / 2
    for y in range(n):
        for x in range(n):
            dx, dy = (x - c) / (n / 2), (y - c) / (n / 2)
            wobble = 0.1 * math.sin(x * 1.3 + y * 0.7) + 0.07 * math.cos(y * 1.9 - x * 0.4)
            r = math.hypot(dx, dy) + wobble
            if r < 0.85:
                if (x * 5 + y * 3) % 11 == 0 and r < 0.7:
                    p[(x, y)] = (200, 255, 150, 230)   # bubbles
                elif r < 0.55:
                    p[(x, y)] = (110, 210, 60, 200)
                else:
                    p[(x, y)] = (70, 160, 45, 170)
            elif r < 0.98 and (x + y) % 3 == 0:
                p[(x, y)] = (60, 130, 40, 120)   # drips round the edge
    return draw((n, n), p)


def blood_pool():
    import math
    n = 32
    p = {}
    c = (n - 1) / 2
    for y in range(n):
        for x in range(n):
            dx, dy = (x - c) / (n / 2), (y - c) / (n / 2)
            wobble = 0.12 * math.sin(x * 0.9 + y * 0.5) + 0.08 * math.cos(y * 1.3 - x * 0.7)
            r = math.hypot(dx * 1.1, dy) + wobble
            if r < 0.72:
                p[(x, y)] = (92, 14, 16, 235) if r < 0.5 else (120, 20, 22, 225)
                if (x * 7 + y * 5) % 23 == 0 and r < 0.6:
                    p[(x, y)] = (150, 34, 34, 235)   # wet highlights
            elif r < 0.95 and (x * 3 + y * 7) % 13 == 0:
                p[(x, y)] = (104, 18, 20, 210)   # spatters
    return draw((n, n), p)


def wreck_fire(frame, frames=6):
    """A fire seen from above: a ragged blob of flame, red at the edge, a yellow-white heart, with tongues that
    wander round as the frames go by, and a spark or two flying off."""
    import math
    n = 20
    c = (n - 1) / 2
    t = frame / frames * 2 * math.pi
    p = {}
    for y in range(n):
        for x in range(n):
            dx, dy = x - c, y - c
            r = math.hypot(dx, dy) / (n / 2)
            a = math.atan2(dy, dx)
            # The edge: a few tongues turning round, plus a wobble that changes every frame.
            edge = 0.66 + 0.07 * math.sin(3 * a + t) + 0.07 * math.sin(5 * a - 2 * t + 1.3) + 0.06 * math.sin(x * 1.7 + y * 0.9 + 3 * t)
            if r > edge:
                continue
            k = r / edge
            if k < 0.3:
                p[(x, y)] = HOT
            elif k < 0.55:
                p[(x, y)] = YELLOW
            elif k < 0.8:
                p[(x, y)] = ORANGE
            else:
                p[(x, y)] = (196, 60, 30, 255)
    # Sparks thrown off, a different place each frame.
    for i in range(2):
        a = t * 1.7 + i * 2.4
        rr = 0.75 + 0.2 * ((frame + i) % 3) / 2
        sx, sy = round(c + math.cos(a) * rr * n / 2), round(c + math.sin(a) * rr * n / 2)
        if 0 <= sx < n and 0 <= sy < n and (sx, sy) not in p:
            p[(sx, sy)] = YELLOW
    return draw((n, n), p)


def scorch():
    """Soot under the wreck, a little larger than the generator's 96x64, so a ragged edge shows round it."""
    import math
    w, h = 120, 88
    p = {}
    for y in range(h):
        for x in range(w):
            dx, dy = (x - (w - 1) / 2) / (w / 2), (y - (h - 1) / 2) / (h / 2)
            wobble = 0.07 * math.sin(x * 0.17 + y * 0.06) + 0.05 * math.cos(y * 0.23 - x * 0.1) + 0.03 * math.sin(x * 0.9) * math.cos(y * 0.8)
            r = max(abs(dx), abs(dy)) * 0.6 + math.hypot(dx, dy) * 0.4 + wobble
            if r < 0.78:
                p[(x, y)] = (18, 16, 16, 215)
            elif r < 0.9:
                p[(x, y)] = (30, 26, 24, 170)
            elif r < 1.0 and (x * 5 + y * 3) % 7 == 0:
                p[(x, y)] = (34, 30, 28, 140)   # flecks of soot thrown out
    return draw((w, h), p)


_PALETTE = palette.palette()
_NEAREST = {}


def _snap(image):
    """Every colour snapped to the game's palette; alpha kept as drawn (pools and glows stay soft)."""
    pixels = image.load()
    for y in range(image.height):
        for x in range(image.width):
            r, g, b, a = pixels[x, y]
            if a:
                pixels[x, y] = (*palette.nearest((r, g, b), _PALETTE, _NEAREST), a)
    return image


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    for name, image in ([("bullet", bullet()), ("pellet", pellet()), ("grenade", grenade()), ("crosshair", crosshair()), ("hud_shelter", hud_shelter()), ("hud_power", hud_power()),
                        ("hud_ammo", hud_ammo()),
                        ("burrow", burrow()), ("hud_talk", hud_talk()), ("acid_glob", acid_glob()), ("acid_puddle", acid_puddle()),
                        ("blood_pool", blood_pool()), ("scorch", scorch())]
                       + [(f"wreck_fire_{i}", wreck_fire(i)) for i in range(6)]):
        _snap(image).save(OUT / f"{name}.png")
    print(f"wrote effects to {OUT}")


if __name__ == "__main__":
    main()
