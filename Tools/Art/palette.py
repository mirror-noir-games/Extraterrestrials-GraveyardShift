#!/usr/bin/env python3
"""The game's shared pixel-art palette (see docs/ART_STYLE.md).

  build                 Derives the palette from the art already in the game (PALands ground and props, our map
                        tiles and sprites) plus fixed accent ramps, and writes Tools/Art/palette.png
                        (one pixel per colour) and palette.hex.
  apply <in> <out>      Snaps every opaque pixel of a sprite to the nearest palette colour (alpha is kept, cut to
                        fully opaque or fully clear).
  audit                 Lists each game sprite with its size and how much of it is off the palette.

The palette is derived, not picked from Lospec, so new art sits with the paid PALands environment, which covers
most of the screen and can't be repainted.
"""
import collections
import glob
import pathlib
import sys

from PIL import Image

ROOT = pathlib.Path(__file__).resolve().parents[2]
PALETTE_PNG = ROOT / "Tools" / "Art" / "palette.png"
PALETTE_HEX = ROOT / "Tools" / "Art" / "palette.hex"
SOURCES = ["Assets/Art/ThirdParty/PALands_Set*/**/*.png", "Assets/Art/Map/**/*.png", "Assets/Art/Sprites/**/*.png"]
BASE_COLOURS = 36

# Accent ramps (dark to light) that the median cut would wash out: they carry the game's signals.
ACCENTS = {
    "outline": ["121416"],
    "fire": ["6e2727", "b33831", "ea4f36", "f79617", "f9c22b", "fbff86"],
    "acid": ["1f3d1c", "3e6b25", "6fa832", "a5d83a", "d5f07a"],
    "alien violet": ["2b2236", "45304f", "6b4a75", "9a74a8", "c3a2cf"],
    "marine olive": ["2d3320", "434a2c", "5f6a3a", "7e8a4c", "a3ab6a"],
    "steel and glass": ["1f2a36", "33475a", "557086", "8fb0c2"],
    "chitin and rust": ["3a1e1a", "5e2c22", "8a4430", "b0663f", "d08c5a"],
    "medic": ["1e5c3a", "2f8f55", "52b06d"],
    "light": ["e8e4d4", "ffffff"],
}


def opaque_pixels(paths):
    counts = collections.Counter()
    for path in paths:
        image = Image.open(path).convert("RGBA")
        for count, pixel in image.getcolors(1 << 24):
            if pixel[3] > 200:
                counts[pixel[:3]] += count
    return counts


def source_paths():
    paths = []
    for pattern in SOURCES:
        paths += glob.glob(str(ROOT / pattern), recursive=True)
    return [p for p in paths if "Anim" not in p]


def build():
    counts = opaque_pixels(source_paths())
    # One sample pixel per colour, repeated by the square root of its use, so big flat areas don't drown the rest.
    samples = []
    for colour, count in counts.items():
        samples += [colour] * max(1, int(count ** 0.5))
    strip = Image.new("RGB", (len(samples), 1))
    strip.putdata(samples)
    base = strip.quantize(colors=BASE_COLOURS, method=Image.Quantize.MEDIANCUT).getpalette()[:BASE_COLOURS * 3]
    colours = [tuple(base[i:i + 3]) for i in range(0, len(base), 3)]
    for ramp in ACCENTS.values():
        colours += [tuple(int(h[i:i + 2], 16) for i in (0, 2, 4)) for h in ramp]
    colours = sorted(set(colours), key=lambda c: (round(luma(c) / 32), hue(c)))
    image = Image.new("RGB", (len(colours), 1))
    image.putdata(colours)
    image.save(PALETTE_PNG)
    PALETTE_HEX.write_text("".join("%02x%02x%02x\n" % c for c in colours))
    print(f"{len(colours)} colours from {len(counts)} source colours -> {PALETTE_PNG.relative_to(ROOT)}")


def luma(c):
    return 0.299 * c[0] + 0.587 * c[1] + 0.114 * c[2]


def hue(c):
    import colorsys
    return colorsys.rgb_to_hsv(*(v / 255 for v in c))[0]


def palette():
    return [tuple(int(line[i:i + 2], 16) for i in (0, 2, 4)) for line in PALETTE_HEX.read_text().split()]


def lab(c):
    """sRGB to CIELAB (D65), where distance is close to how different two colours look."""
    def linear(v):
        v /= 255
        return v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4
    r, g, b = (linear(v) for v in c)
    x = (0.4124 * r + 0.3576 * g + 0.1805 * b) / 0.95047
    y = 0.2126 * r + 0.7152 * g + 0.0722 * b
    z = (0.0193 * r + 0.1192 * g + 0.9505 * b) / 1.08883
    f = [t ** (1 / 3) if t > 0.008856 else 7.787 * t + 16 / 116 for t in (x, y, z)]
    return 116 * f[1] - 16, 500 * (f[0] - f[1]), 200 * (f[1] - f[2])


def nearest(colour, colours, cache):
    if colour not in cache:
        if "lab" not in cache:
            cache["lab"] = [(lab(p), p) for p in colours]
        l, a, b = lab(colour)
        # Hue and saturation (a, b) count a bit more than lightness, so a green cross stays green, not grey.
        cache[colour] = min(cache["lab"], key=lambda e: (e[0][0] - l) ** 2 + 1.5 * ((e[0][1] - a) ** 2
                                                                                   + (e[0][2] - b) ** 2))[1]
    return cache[colour]


def apply(source, target):
    colours, cache = palette(), {}
    image = Image.open(source).convert("RGBA")
    pixels = image.load()
    for y in range(image.height):
        for x in range(image.width):
            r, g, b, a = pixels[x, y]
            pixels[x, y] = (*nearest((r, g, b), colours, cache), 255) if a >= 128 else (0, 0, 0, 0)
    image.save(target)


def audit():
    colours = set(palette())
    for path in sorted(glob.glob(str(ROOT / "Assets/Art/Sprites/**/*.png"), recursive=True)):
        image = Image.open(path).convert("RGBA")
        used = [(n, p[:3]) for n, p in image.getcolors(1 << 24) if p[3] > 200]
        total = sum(n for n, _ in used) or 1
        off = sum(n for n, c in used if c not in colours)
        print(f"{pathlib.Path(path).relative_to(ROOT)}\t{image.width}x{image.height}\t{len(used)} colours\t"
              f"{100 * off / total:.0f}% off palette")


if __name__ == "__main__":
    command = sys.argv[1] if len(sys.argv) > 1 else ""
    if command == "build":
        build()
    elif command == "apply" and len(sys.argv) == 4:
        apply(sys.argv[2], sys.argv[3])
    elif command == "audit":
        audit()
    else:
        sys.exit(__doc__)
