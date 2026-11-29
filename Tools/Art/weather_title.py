#!/usr/bin/env python3
"""Adds rain and fog to the night title (640x180), drawn at the title's own pixel size. Reads the clear title
(Art/PixelLab/title_night_clear.png, the title used until 2026-11-10) and writes Assets/Art/UI/title.png (picked by
the user, 2026-11-10); afterwards run make_branding.py for the itch.io cover.

- Clouds: dithered bands across the sky that dim the stars and veil the moon.
- Fog: a thin haze behind the fence and thicker banks rolling along the ground, ordered-dithered in a few steps so it
  stays pixel art.
- Rain: 1-pixel slanted streaks, brighter where they cross a spotlight or flashlight beam, and small splashes on the
  ground.

Usage: python3 Tools/Art/weather_title.py [out.png] [source.png] [seed]
"""
import math
import random
import sys

from PIL import Image

BAYER = [[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]

FOG = (96, 112, 132)
CLOUD = (40, 48, 64)
RAIN = (143, 176, 194)
RAIN_LIT = (226, 232, 236)


def smooth_noise(width, seed, octaves=((48, 1.0), (19, 0.5), (7, 0.25))):
    """1-D value noise across the picture, 0..1."""
    rng = random.Random(seed)
    total = [0.0] * width
    weight = 0.0
    for period, amp in octaves:
        points = [rng.random() for _ in range(width // period + 3)]
        for x in range(width):
            i, t = divmod(x / period, 1)
            i = int(i)
            t = t * t * (3 - 2 * t)
            total[x] += amp * (points[i] * (1 - t) + points[i + 1] * t)
        weight += amp
    return [v / weight for v in total]


def blend(base, colour, alpha):
    return tuple(int(b + (c - b) * alpha) for b, c in zip(base, colour))


def dithered(alpha, x, y, steps=4):
    """Rounds alpha to one of a few levels with a 4x4 ordered dither between them."""
    scaled = alpha * steps
    low = math.floor(scaled)
    frac = scaled - low
    if frac > (BAYER[y % 4][x % 4] + 0.5) / 16:
        low += 1
    return min(steps, low) / steps


def luma(c):
    return 0.299 * c[0] + 0.587 * c[1] + 0.114 * c[2]


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else "Assets/Art/UI/title.png"
    source = sys.argv[2] if len(sys.argv) > 2 else "Art/PixelLab/title_night_clear.png"
    seed = int(sys.argv[3]) if len(sys.argv) > 3 else 7
    art = Image.open(source).convert("RGB")
    w, h = art.size
    base = art.load()
    original = art.copy().load()
    rng = random.Random(seed)

    # Clouds: two ragged bands over the sky (rows 0-55), thicker at the top, thin over the moon so it glows through.
    top = smooth_noise(w, seed + 1)
    mid = smooth_noise(w, seed + 2)
    for y in range(0, 60):
        for x in range(w):
            a = 0.0
            edge1 = 6 + top[x] * 22
            if y < edge1:
                a = max(a, 0.55 * min(1, (edge1 - y) / 8))
            centre = 30 + mid[x] * 14
            band = 1 - abs(y - centre) / (5 + mid[x] * 6)
            if band > 0:
                a = max(a, 0.45 * band)
            a *= 1 - max(0, (y - 46) / 14)  # fade out toward the horizon
            if a > 0:
                base[x, y] = blend(base[x, y], CLOUD, dithered(a, x, y))

    # Fog: a thin haze behind the fence (the buildings sink back), then banks along the ground.
    haze = smooth_noise(w, seed + 3)
    banks = smooth_noise(w, seed + 4, ((64, 1.0), (23, 0.6), (9, 0.3)))
    for y in range(h):
        for x in range(w):
            a = 0.0
            if 55 <= y < 135:
                a = 0.10 + 0.14 * haze[x] * (1 - abs(y - 100) / 45)
            surface = 136 + (1 - banks[x]) * 20  # top of the ground fog, rolling
            if y >= surface:
                a = max(a, min(0.42, 0.16 + (y - surface) / 60 + 0.12 * banks[x]))
            if a > 0:
                base[x, y] = blend(base[x, y], FOG, dithered(a, x, y))

    # The aliens' eyes glow through the fog.
    for y in range(h):
        for x in range(w):
            r, g, b = original[x, y]
            if r > 170 and g > 140 and b < 90:
                base[x, y] = original[x, y]

    # Rain: slanted streaks, 1 px across 3 px down, brighter inside the light beams (judged on the original picture).
    for _ in range(440):
        x0 = rng.randrange(-20, w)
        y0 = rng.randrange(-8, h)
        length = rng.choice((3, 4, 4, 5, 6))
        far = rng.random() < 0.45  # far drops are shorter and fainter
        if far:
            length -= 1
        for i in range(length):
            x = x0 + (i + y0 % 3) // 3
            y = y0 + i
            if 0 <= x < w and 0 <= y < h:
                lit = luma(original[x, y]) > 120
                colour = RAIN_LIT if lit else RAIN
                strength = (0.35 if far else 0.6) + (0.3 if lit else 0)
                base[x, y] = blend(base[x, y], colour, strength)

    # Splashes on the ground in front of the fence: a dot with a pixel to each side.
    for _ in range(70):
        x = rng.randrange(2, w - 2)
        y = rng.randrange(150, h - 1)
        base[x, y] = blend(base[x, y], RAIN_LIT, 0.55)
        for dx in (-1, 1):
            base[x + dx, y - 1] = blend(base[x + dx, y - 1], RAIN, 0.35)

    art.save(out)


if __name__ == "__main__":
    main()
