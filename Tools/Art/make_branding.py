#!/usr/bin/env python3
"""Makes the game icon and the itch.io cover from art already in the game.

  Assets/Art/UI/icon.png      64x64 app icon: the two marines with flashlights behind the gate, cut 1:1 from the
                              night title (picked 2026-11-10, to match the cover).
                              Set as the Player settings' default icon by GameBuilds.
  Builds/itch/cover.png       630x500 itch.io cover: the middle of the wide night title with the logo in Press Start 2P.
  Builds/itch/banner.png      960x360 itch.io page banner (the page column's width): the title at 2x with the logo
                              on one line over the darkened sky.
  Builds/itch/background.png  1920x1080 itch.io page background: the title at 3x along the bottom under a night-sky
                              gradient, dimmed so the page stays readable. Set it to no repeat, bottom centre.

Usage: python3 Tools/Art/make_branding.py
"""
import pathlib

from PIL import Image, ImageDraw, ImageFont

ROOT = pathlib.Path(__file__).resolve().parents[2]
SPRITES = ROOT / "Assets" / "Art" / "Sprites"
UI = ROOT / "Assets" / "Art" / "UI"
FONT = ROOT / "Assets" / "Resources" / "Fonts" / "PressStart2P-Regular.ttf"
AMBER = (242, 163, 58)


def icon():
    """The two marines with flashlights behind the gate, cut 1:1 from the title picture (the same scene as the cover)."""
    size = 64
    art = Image.open(UI / "title.png").convert("RGBA")
    out = art.crop((316, 96, 316 + size, 96 + size))
    # A dark rim so it reads on light and dark launchers.
    ImageDraw.Draw(out).rectangle([0, 0, size - 1, size - 1], outline=(10, 12, 14, 255))
    out.save(UI / "icon.png")
    print("wrote", (UI / "icon.png").relative_to(ROOT))


def cover():
    w, h = 630, 500
    art = Image.open(UI / "title.png").convert("RGB")
    scale = 3  # whole pixels: the 640x180 title -> 1920x540
    art = art.resize((art.width * scale, art.height * scale), Image.NEAREST)
    left = (art.width - w) // 2  # the marines at the gate, in the middle of the wide title
    out = art.crop((left, art.height - h, left + w, art.height))
    shade = Image.new("RGBA", (w, h))
    d = ImageDraw.Draw(shade)
    for y in range(h):
        # Darker at the top, where the logo sits.
        a = int(190 * max(0.0, 1 - y / (h * 0.55)))
        d.line([(0, y), (w, y)], fill=(6, 9, 14, a))
    out = Image.alpha_composite(out.convert("RGBA"), shade)
    d = ImageDraw.Draw(out)
    small = ImageFont.truetype(str(FONT), 16)
    big = ImageFont.truetype(str(FONT), 40)

    def centred(text, font, y, fill):
        width = d.textlength(text, font=font)
        x = (w - width) / 2
        d.text((x + 3, y + 3), text, font=font, fill=(0, 0, 0, 200))
        d.text((x, y), text, font=font, fill=fill)

    centred("EXTRATERRESTRIALS", small, 46, AMBER)
    centred("GRAVEYARD", big, 82, (236, 238, 232))
    centred("SHIFT", big, 134, (236, 238, 232))
    path = ROOT / "Builds" / "itch" / "cover.png"
    path.parent.mkdir(parents=True, exist_ok=True)
    out.convert("RGB").save(path)
    print("wrote", path.relative_to(ROOT))


def logo(d, w, top, small_size, big_size, one_line):
    """EXTRATERRESTRIALS over GRAVEYARD SHIFT, centred, with a hard drop shadow."""
    small = ImageFont.truetype(str(FONT), small_size)
    big = ImageFont.truetype(str(FONT), big_size)

    def centred(text, font, y, fill, drop):
        width = d.textlength(text, font=font)
        x = (w - width) / 2
        d.text((x + drop, y + drop), text, font=font, fill=(0, 0, 0, 210))
        d.text((x, y), text, font=font, fill=fill)

    centred("EXTRATERRESTRIALS", small, top, AMBER, 3)
    if one_line:
        centred("GRAVEYARD SHIFT", big, top + small_size + 18, (236, 238, 232), 4)
    else:
        centred("GRAVEYARD", big, top + small_size + 20, (236, 238, 232), 3)
        centred("SHIFT", big, top + small_size + 20 + big_size + 12, (236, 238, 232), 3)


def banner():
    """The page banner: the title at 2x (1280x360), its middle 960 wide, logo on one line over the darkened sky."""
    w = 960
    art = Image.open(UI / "title.png").convert("RGB")
    art = art.resize((art.width * 2, art.height * 2), Image.NEAREST)
    h = art.height
    left = (art.width - w) // 2
    out = art.crop((left, 0, left + w, h)).convert("RGBA")
    shade = Image.new("RGBA", (w, h))
    d = ImageDraw.Draw(shade)
    for y in range(h):
        a = int(200 * max(0.0, 1 - y / (h * 0.5)))
        d.line([(0, y), (w, y)], fill=(6, 9, 14, a))
    out = Image.alpha_composite(out, shade)
    logo(ImageDraw.Draw(out), w, 36, 16, 40, True)
    path = ROOT / "Builds" / "itch" / "banner.png"
    out.convert("RGB").save(path)
    print("wrote", path.relative_to(ROOT))


def background():
    """The page background: the title at 3x (1920x540) along the bottom, a night sky above it, all dimmed."""
    w, h = 1920, 1080
    art = Image.open(UI / "title.png").convert("RGB")
    art = art.resize((art.width * 3, art.height * 3), Image.NEAREST)
    # The sky above continues the title's own top row colour and fades to near black at the top.
    top_row = [art.getpixel((x, 0)) for x in range(0, art.width, 8)]
    sky = tuple(sum(c[i] for c in top_row) // len(top_row) for i in range(3))
    out = Image.new("RGB", (w, h))
    d = ImageDraw.Draw(out)
    gap = h - art.height
    for y in range(gap):
        t = y / max(1, gap - 1)
        d.line([(0, y), (w, y)], fill=tuple(int(5 + (c - 5) * t) for c in sky))
    out.paste(art, ((w - art.width) // 2, gap))
    # The picture's top edge fades into the sky, so there's no seam.
    blend = 90
    edge = Image.new("RGBA", (w, blend))
    e = ImageDraw.Draw(edge)
    for y in range(blend):
        e.line([(0, y), (w, y)], fill=sky + (int(255 * (1 - y / blend)),))
    out = out.convert("RGBA")
    out.alpha_composite(edge, (0, gap))
    out = out.convert("RGB")
    # Dimmed so the page's own panels and text stay the thing to read.
    out = Image.blend(out, Image.new("RGB", (w, h), (4, 6, 10)), 0.45)
    path = ROOT / "Builds" / "itch" / "background.png"
    out.save(path)
    print("wrote", path.relative_to(ROOT))


if __name__ == "__main__":
    icon()
    cover()
    banner()
    background()
