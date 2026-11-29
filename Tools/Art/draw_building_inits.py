#!/usr/bin/env python3
"""Top-down starting shapes for colony building candidates (normal PixelLab needs one to stay top-down).

Writes Tools/Art/init/bld_<name>.png: plain roofs in each building's size and shape, with an outline, a lit top
edge, a shadow and a few roof details. Usage: python3 Tools/Art/draw_building_inits.py
"""
import pathlib
from PIL import Image, ImageDraw

OUT = pathlib.Path(__file__).resolve().parent / "init"
OUTLINE = (18, 20, 22, 255)
ROOF = (96, 100, 98, 255)
ROOF_L = (128, 132, 130, 255)
DETAIL = (66, 72, 76, 255)
SHADOW = (0, 0, 0, 90)


def box(d, x0, y0, x1, y1):
    d.rectangle([x0 + 2, y0 + 2, x1 + 2, y1 + 2], fill=SHADOW)
    d.rectangle([x0, y0, x1, y1], fill=OUTLINE)
    d.rectangle([x0 + 1, y0 + 1, x1 - 1, y1 - 1], fill=ROOF)
    d.rectangle([x0 + 1, y0 + 1, x1 - 1, y0 + 2], fill=ROOF_L)


def rect_building(name, w, h, details):
    im = Image.new("RGBA", (w, h)); d = ImageDraw.Draw(im)
    box(d, 0, 0, w - 3, h - 3)
    for kind, b in details:
        (d.ellipse if kind == "o" else d.rectangle)(b, fill=DETAIL, outline=OUTLINE)
    im.save(OUT / f"bld_{name}.png")


def main():
    OUT.mkdir(exist_ok=True)
    rect_building("barracks", 80, 48, [("r", [8, 8, 20, 14]), ("r", [30, 8, 42, 14]), ("r", [52, 8, 64, 14]), ("r", [8, 30, 70, 32])])
    rect_building("warehouse", 96, 64, [("r", [6, 6, 88, 10]), ("r", [6, 28, 88, 32]), ("o", [70, 40, 84, 54])])
    rect_building("workshop", 64, 48, [("r", [6, 6, 30, 38]), ("o", [42, 8, 54, 20])])
    rect_building("comms", 48, 48, [("o", [8, 8, 30, 30]), ("r", [34, 30, 42, 40])])
    rect_building("shed", 32, 32, [("r", [6, 6, 22, 10])])
    # L-shaped mess hall.
    im = Image.new("RGBA", (64, 64)); d = ImageDraw.Draw(im)
    # Shadows first, then both outlines, then both roofs, so the two wings join into one L.
    for x0, y0, x1, y1 in ((0, 0, 61, 28), (0, 0, 28, 61)):
        d.rectangle([x0 + 2, y0 + 2, x1 + 2, y1 + 2], fill=SHADOW)
    for x0, y0, x1, y1 in ((0, 0, 61, 28), (0, 0, 28, 61)):
        d.rectangle([x0, y0, x1, y1], fill=OUTLINE)
    for x0, y0, x1, y1 in ((0, 0, 61, 28), (0, 0, 28, 61)):
        d.rectangle([x0 + 1, y0 + 1, x1 - 1, y1 - 1], fill=ROOF)
    d.rectangle([1, 1, 60, 2], fill=ROOF_L)
    d.rectangle([36, 8, 52, 16], fill=DETAIL, outline=OUTLINE); d.ellipse([8, 38, 20, 50], fill=DETAIL, outline=OUTLINE)
    im.save(OUT / "bld_messhall.png")
    # Round tank seen from above.
    im = Image.new("RGBA", (32, 32)); d = ImageDraw.Draw(im)
    d.ellipse([3, 3, 31, 31], fill=SHADOW); d.ellipse([1, 1, 29, 29], fill=OUTLINE); d.ellipse([2, 2, 28, 28], fill=ROOF)
    d.ellipse([6, 6, 24, 24], outline=ROOF_L); d.ellipse([12, 12, 18, 18], fill=DETAIL, outline=OUTLINE)
    im.save(OUT / "bld_tank.png")
    print("ok")


if __name__ == "__main__":
    main()
