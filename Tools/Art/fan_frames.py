#!/usr/bin/env python3
"""Spinning roof fans: each fan already drawn on a building's roof or a colony prop (and the weather mast's anemometer) (Tools/Art/building_fixtures.json) is cut out and
turned in steps, so the game can lay the loop over the roof and the fan spins in its own pixels.

The measured centre is nudged (within 2 px) to where the fan looks most alike turned a quarter, so it spins without
wobbling. Only the disc inside the radius turns; the frame around a fan stays on the roof. Frames are written to
Assets/Art/Sprites/Anim/fans/<building>_<n>/frame_<nn>.png (the centre pixel is the sprite's middle) and the refined
centres back into the fixtures file.

Usage: python3 Tools/Art/fan_frames.py [--frames 12]
"""
import json
import math
import pathlib
import sys

from PIL import Image

ROOT = pathlib.Path(__file__).resolve().parents[2]
FIXTURES = ROOT / "Tools" / "Art" / "building_fixtures.json"
SPRITES = ROOT / "Assets" / "Art" / "Sprites"
OUT = SPRITES / "Anim" / "fans"


def sprite_path(name):
    for folder in ("Buildings", "Props"):
        path = SPRITES / folder / f"{name}.png"
        if path.exists():
            return path
    return SPRITES / f"{name}.png"


SUB = 4   # samples per pixel side: each turned pixel takes the colour most of its samples land on (no blending)


def disc(image, cx, cy, r, angle):
    """The disc of radius r around (cx, cy) (image pixels, y down) turned by angle. Every output pixel looks at a
    grid of points inside it and keeps the most common source colour, so blades stay solid and no new colours appear."""
    size = 2 * r + 1
    out = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    src = image.load()
    dst = out.load()
    c, s = math.cos(angle), math.sin(angle)
    for oy in range(size):
        for ox in range(size):
            dx, dy = ox - r, oy - r
            if dx * dx + dy * dy > r * r + r:
                continue
            votes = {}
            for j in range(SUB):
                for i in range(SUB):
                    fx, fy = dx + (i + 0.5) / SUB - 0.5, dy + (j + 0.5) / SUB - 0.5
                    px, py = int(round(cx + c * fx + s * fy)), int(round(cy - s * fx + c * fy))
                    if 0 <= px < image.width and 0 <= py < image.height:
                        colour = src[px, py]
                        votes[colour] = votes.get(colour, 0) + 1
            if votes:
                dst[ox, oy] = max(votes.items(), key=lambda kv: kv[1])[0]
    return out


def mismatch(a, b):
    pa, pb = a.load(), b.load()
    total = 0
    for y in range(a.height):
        for x in range(a.width):
            ca, cb = pa[x, y], pb[x, y]
            if ca[3] and cb[3]:
                total += abs(ca[0] - cb[0]) + abs(ca[1] - cb[1]) + abs(ca[2] - cb[2])
    return total


def refine(image, cx, cy, r):
    """The centre near (cx, cy) where the fan matches itself turned a quarter best."""
    best = None
    for dy in range(-2, 3):
        for dx in range(-2, 3):
            a = disc(image, cx + dx, cy + dy, r, 0.0)
            b = disc(image, cx + dx, cy + dy, r, math.pi / 2)
            score = mismatch(a, b)
            if best is None or score < best[0]:
                best = (score, cx + dx, cy + dy)
    return best[1], best[2]


def main():
    frames = 12
    if "--frames" in sys.argv:
        frames = int(sys.argv[sys.argv.index("--frames") + 1])
    data = json.loads(FIXTURES.read_text())
    wanted = {f"{name}_{i + 1}" for name, fixture in data["buildings"].items() for i in range(len(fixture["fans"]))}
    for folder in OUT.glob("*"):
        if folder.is_dir() and folder.name not in wanted:
            for old in folder.glob("*"):
                old.unlink()
            folder.rmdir()
            pathlib.Path(str(folder) + ".meta").unlink(missing_ok=True)
    count = 0
    for name, fixture in data["buildings"].items():
        if not fixture["fans"]:
            continue
        image = Image.open(sprite_path(name)).convert("RGBA")
        for i, (x, y, r) in enumerate(fixture["fans"]):
            # Fixture y counts from the bottom; image rows from the top.
            cx, cy = refine(image, x, image.height - 1 - y, r)
            fixture["fans"][i] = [cx, image.height - 1 - cy, r]
            folder = OUT / f"{name}_{i + 1}"
            folder.mkdir(parents=True, exist_ok=True)
            for old in folder.glob("frame_*.png"):
                old.unlink()
            for f in range(frames):
                disc(image, cx, cy, r, -2 * math.pi * f / frames).save(folder / f"frame_{f + 1:02d}.png")
            count += 1
    FIXTURES.write_text(json.dumps(data, indent=1) + "\n")
    print(f"{count} fans, {frames} frames each, in {OUT.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
