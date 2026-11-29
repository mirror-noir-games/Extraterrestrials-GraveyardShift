#!/usr/bin/env python3
"""Draws the Level 2 building upgrades as overlays the size of their building's sprite, laid over it by the game
(`BuildingUpgrades`) once the upgrade is bought. Strictly top-down, snapped to the shared palette.

  shelter_lv2.png    96x96  Reinforced shelter: riveted steel bands along the roof's edges, plated corners
  generator_lv2.png  96x64  Shielded generator: a backup battery box left of the generator, cabled to it

Usage: python3 Tools/Art/draw_upgrades.py
"""
import pathlib
import sys

from PIL import Image

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import palette  # noqa: E402

OUT = pathlib.Path(__file__).resolve().parents[2] / "Assets" / "Art" / "Sprites"

OUTLINE = (18, 20, 22, 255)
STEEL_DARK = (51, 71, 90, 255)
STEEL = (85, 112, 134, 255)
STEEL_LIGHT = (143, 176, 194, 255)
RIVET = (232, 228, 212, 255)
HAZARD = (249, 194, 43, 255)
COPPER = (176, 102, 63, 255)
LED = (82, 176, 109, 255)


def rect(px, x0, y0, x1, y1, colour):
    for y in range(y0, y1 + 1):
        for x in range(x0, x1 + 1):
            px[x, y] = colour


def band(px, x0, y0, x1, y1, horizontal):
    """A steel strip with a dark outline, a lit edge and rivets every 6 pixels."""
    rect(px, x0, y0, x1, y1, OUTLINE)
    rect(px, x0 + 1, y0 + 1, x1 - 1, y1 - 1, STEEL)
    if horizontal:
        rect(px, x0 + 1, y0 + 1, x1 - 1, y0 + 1, STEEL_LIGHT)
        for x in range(x0 + 3, x1 - 1, 6):
            px[x, (y0 + y1) // 2 + 1] = RIVET
    else:
        rect(px, x0 + 1, y0 + 1, x0 + 1, y1 - 1, STEEL_LIGHT)
        for y in range(y0 + 3, y1 - 1, 6):
            px[(x0 + x1) // 2 + 1, y] = RIVET


def plate(px, x0, y0, size):
    """A square corner plate with four rivets."""
    rect(px, x0, y0, x0 + size - 1, y0 + size - 1, OUTLINE)
    rect(px, x0 + 1, y0 + 1, x0 + size - 2, y0 + size - 2, STEEL_DARK)
    rect(px, x0 + 1, y0 + 1, x0 + size - 2, y0 + 1, STEEL)
    for dx, dy in [(2, 2), (size - 3, 2), (2, size - 3), (size - 3, size - 3)]:
        px[x0 + dx, y0 + dy] = RIVET


def shelter():
    image = Image.new("RGBA", (96, 96), (0, 0, 0, 0))
    px = image.load()
    # The roof runs from x 4 to 93 and y 6 down to the sandbags (about y 52 on the left, 60 on the right).
    band(px, 4, 5, 93, 9, True)
    band(px, 4, 5, 8, 50, False)
    band(px, 89, 5, 93, 58, False)
    # A brace across the middle of the roof, between the cross and the dish.
    band(px, 9, 27, 18, 31, True)
    band(px, 76, 27, 88, 31, True)
    plate(px, 3, 4, 10)
    plate(px, 85, 4, 10)
    plate(px, 3, 42, 9)
    plate(px, 85, 50, 9)
    return image


def generator():
    image = Image.new("RGBA", (96, 64), (0, 0, 0, 0))
    px = image.load()
    # The battery box, left of the generator (whose sprite starts at x 13).
    x0, y0, x1, y1 = 1, 20, 12, 46
    rect(px, x0, y0, x1, y1, OUTLINE)
    rect(px, x0 + 1, y0 + 1, x1 - 1, y1 - 1, STEEL_DARK)
    rect(px, x0 + 1, y0 + 1, x1 - 1, y0 + 2, STEEL)
    # Hazard stripes at the foot, three charge lights and two terminals on top.
    for y in range(y1 - 5, y1):
        for x in range(x0 + 1, x1):
            px[x, y] = HAZARD if (x + y) % 4 < 2 else OUTLINE
    for i in range(3):
        rect(px, x0 + 3 + i * 3, y0 + 6, x0 + 4 + i * 3, y0 + 7, LED)
    rect(px, x0 + 2, y0 + 11, x1 - 2, y0 + 18, STEEL)
    rect(px, x0 + 3, y0 + 12, x1 - 3, y0 + 17, STEEL_DARK)
    rect(px, x0 + 2, y0 - 2, x0 + 4, y0, OUTLINE)
    rect(px, x0 + 3, y0 - 1, x0 + 3, y0 - 1, COPPER)
    rect(px, x1 - 4, y0 - 2, x1 - 2, y0, OUTLINE)
    rect(px, x1 - 3, y0 - 1, x1 - 3, y0 - 1, COPPER)
    # The cable to the generator's side.
    rect(px, x1 + 1, 31, 15, 33, OUTLINE)
    rect(px, x1 + 1, 32, 15, 32, COPPER)
    return image


def snap(image):
    colours, cache = palette.palette(), {}
    pixels = image.load()
    for y in range(image.height):
        for x in range(image.width):
            r, g, b, a = pixels[x, y]
            if a:
                pixels[x, y] = (*palette.nearest((r, g, b), colours, cache), 255)
    return image


def main():
    for name, image in [("shelter_lv2", shelter()), ("generator_lv2", generator())]:
        snap(image).save(OUT / f"{name}.png")
    print(f"wrote upgrade overlays to {OUT}")


if __name__ == "__main__":
    main()
