#!/usr/bin/env python3
"""Draws the muzzle flash sprites into Assets/Art/Effects/: four looks per gun, each pointing right with the barrel
tip at the left edge's middle (the importer gives them a left-centre pivot, see NightSceneBuilder.ConfigureSprites).

  muzzle_rifle_1..4    15x9   a tight star: a long spike forward and two short side spikes
  muzzle_mg_1..4       13x11  smaller and ragged, with a muzzle brake's cross of side jets
  muzzle_shotgun_1..4  17x15  a wide fan of fire with loose sparks
  muzzle_turret_1..4   11x7   a short, flat burst from the sentry's barrel

Each look is drawn from a few rays and a hot core on a brightness grid, then cut into the flash colours, so the four
looks share a shape and differ in spike lengths and angles. They work either way the game shows them: one look
picked at random for each round, or played in a loop while the gun fires.

Usage: python3 Tools/Art/draw_muzzle_flashes.py
"""
import math
import pathlib
import random

from PIL import Image

OUT = pathlib.Path(__file__).resolve().parents[2] / "Assets" / "Art" / "Effects"

HOT = (255, 246, 214)
YELLOW = (255, 214, 96)
ORANGE = (240, 140, 40)
EMBER = (196, 84, 28)


class Flash:
    def __init__(self, w, h):
        self.w, self.h = w, h
        self.v = [[0.0] * w for _ in range(h)]
        self.oy = (h - 1) / 2.0

    def add(self, x, y, value):
        xi, yi = int(round(x)), int(round(y))
        if 0 <= xi < self.w and 0 <= yi < self.h:
            self.v[yi][xi] = max(self.v[yi][xi], value)

    def core(self, cx, r, value=1.0):
        for y in range(self.h):
            for x in range(self.w):
                d = math.hypot((x - cx) / 1.25, y - self.oy)
                if d <= r:
                    self.v[y][x] = max(self.v[y][x], value * (1.0 - 0.45 * d / max(r, 0.01)))

    def spike(self, angle_deg, length, width, start=0.5, value=1.0):
        """A ray from the barrel tip that thins and dims toward its end."""
        a = math.radians(angle_deg)
        dx, dy = math.cos(a), -math.sin(a)
        steps = int(length * 3)
        for i in range(steps + 1):
            t = i / max(steps, 1)
            dist = start + t * length
            cx, cy = dist * dx, self.oy + dist * dy
            half = width * (1.0 - t) * 0.5
            bright = value * (1.0 - 0.75 * t)
            for k in range(-3, 4):
                off = k * 0.5
                if abs(off) <= half + 0.01:
                    self.add(cx - off * dy, cy + off * dx, bright * (1.0 - 0.35 * abs(off) / max(half, 0.5)))

    def spark(self, x, y, value=0.45):
        self.add(x, y, value)

    def image(self):
        img = Image.new("RGBA", (self.w, self.h), (0, 0, 0, 0))
        for y in range(self.h):
            for x in range(self.w):
                v = self.v[y][x]
                if v >= 0.82:
                    c = (*HOT, 255)
                elif v >= 0.58:
                    c = (*YELLOW, 255)
                elif v >= 0.36:
                    c = (*ORANGE, 255)
                elif v >= 0.2:
                    c = (*EMBER, 170)
                else:
                    continue
                img.putpixel((x, y), c)
        return img


def rifle(seed):
    r = random.Random(seed)
    f = Flash(15, 9)
    f.core(1.5, 2.2)
    f.spike(r.uniform(-4, 4), r.uniform(10.5, 13.5), 3.2)
    side = r.uniform(32, 48)
    f.spike(side, r.uniform(3.0, 4.6), 1.8, value=0.85)
    f.spike(-side + r.uniform(-8, 8), r.uniform(3.0, 4.6), 1.8, value=0.85)
    if r.random() < 0.6:
        f.spike(r.choice((-1, 1)) * r.uniform(14, 22), r.uniform(6, 8.5), 1.4, value=0.7)
    return f.image()


def mg(seed):
    r = random.Random(seed)
    f = Flash(13, 11)
    f.core(1.5, 2.0)
    f.spike(r.uniform(-6, 6), r.uniform(7.5, 10.5), 2.6)
    # The muzzle brake vents sideways: two jets near straight up and down, a little forward.
    for sign in (1, -1):
        f.spike(sign * r.uniform(68, 84), r.uniform(3.0, 4.8), 1.8, start=1.0, value=0.9)
    for _ in range(r.randint(1, 3)):
        f.spark(r.uniform(5, 11), f.oy + r.uniform(-4, 4), r.uniform(0.3, 0.6))
    return f.image()


def shotgun(seed):
    r = random.Random(seed)
    f = Flash(17, 15)
    f.core(2.0, 3.0)
    for angle in (-24, -12, 0, 12, 24):
        f.spike(angle + r.uniform(-5, 5), r.uniform(8.5, 13.5), 3.0, value=r.uniform(0.85, 1.0))
    for sign in (1, -1):
        f.spike(sign * r.uniform(40, 55), r.uniform(3, 5), 1.8, value=0.7)
    for _ in range(r.randint(3, 6)):
        a = math.radians(r.uniform(-30, 30))
        d = r.uniform(9, 15.5)
        f.spark(d * math.cos(a), f.oy - d * math.sin(a), r.uniform(0.35, 0.65))
    return f.image()


def turret(seed):
    r = random.Random(seed)
    f = Flash(11, 7)
    f.core(1.0, 1.6)
    f.spike(r.uniform(-4, 4), r.uniform(7.5, 9.8), 2.6)
    side = r.uniform(30, 50)
    f.spike(side, r.uniform(2.2, 3.5), 1.4, value=0.8)
    f.spike(-side, r.uniform(2.2, 3.5), 1.4, value=0.8)
    return f.image()


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    kinds = {"rifle": rifle, "mg": mg, "shotgun": shotgun, "turret": turret}
    for name, draw in kinds.items():
        for i in range(4):
            path = OUT / f"muzzle_{name}_{i + 1}.png"
            draw(1000 * (list(kinds).index(name) + 1) + 17 * i + 3).save(path)
            print("wrote", path.relative_to(OUT.parents[2]))


if __name__ == "__main__":
    main()
