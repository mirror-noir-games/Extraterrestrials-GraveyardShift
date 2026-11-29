#!/usr/bin/env python3
"""Gun overlays for the marines: each marine look without its rifle (PixelLab Pro inpainting) and one top-down gun
sprite per weapon (PixelLab pixflux from a drawn silhouette), drawn on top of the body in the game.

  bodies [look ...]   marine_<n> with the rifle painted out  -> Art/PixelLab/weapons/body_<n>_<v>.png
  guns [id ...]       one sprite per weapon, pointing right    -> Art/PixelLab/weapons/gun_<id>_<v>.png
                      (first try, not used: the guns in the game came from PixelLab Pro grids, Tools/Art/guns/*.json
                      run through pixellab_job.py generate-image-v2 --palette)

At most 2 versions each (one seed each). Files that already exist are skipped; delete one to regenerate it.
The API key is read from ~/.config/pixellab/api_key and never stored in the repo or the game.
"""
import base64
import io
import json
import pathlib
import sys
import time
import urllib.error
import urllib.request

from PIL import Image, ImageDraw, ImageFilter

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import clean_sprites  # noqa: E402

ROOT = pathlib.Path(__file__).resolve().parents[2]
OUT = ROOT / "Art" / "PixelLab" / "weapons"
KEY = (pathlib.Path.home() / ".config" / "pixellab" / "api_key").read_text().strip()
V1 = "https://api.pixellab.ai/v1"
V2 = "https://api.pixellab.ai/v2"

# The Pro variation each marine_<n> was made from (as in clean_sprites.py before the rifle was painted out).
SOURCES = [6, 8, 12, 13, 14, 22, 37, 40, 64]
BODY_SEEDS = [8101, 8102]
BODY_PROMPT = ("high top-down view of a space marine seen from directly above, facing right: both arms reach forward "
               "with gloved hands, the hands are empty, no gun, no weapon, nothing held")

# Each weapon's silhouette (x0, y0, x1, y1 boxes on a 32x32 canvas, pointing right, the grip near the middle) and prompt.
GUNS = {
    "rifle": {
        "prompt": "top-down view from directly above of a compact military assault rifle pointing right: dark gunmetal "
                  "body, short magazine, long barrel, small optic sight on top",
        "boxes": [(6, 14, 22, 17), (22, 15, 27, 16), (12, 17, 14, 19)],
    },
    "shotgun": {
        "prompt": "top-down view from directly above of a pump-action combat shotgun pointing right: short thick "
                  "double barrel, worn brown wooden pump grip and stock, dark steel",
        "boxes": [(6, 14, 20, 17), (13, 14, 17, 18), (20, 14, 23, 17)],
    },
    "mg": {
        "prompt": "top-down view from directly above of a heavy machine gun pointing right: bulky dark gunmetal receiver, "
                  "a round ammo drum on one side, thick barrel with a perforated cooling shroud",
        "boxes": [(4, 13, 20, 18), (20, 14, 28, 17), (10, 18, 16, 22)],
    },
    "flamer": {
        "prompt": "top-down view from directly above of a flamethrower pointing right: dark steel tube with a wide nozzle, "
                  "a small orange fuel canister under it, a tiny blue pilot light at the tip",
        "boxes": [(5, 14, 22, 17), (22, 13, 26, 18), (10, 17, 16, 21)],
    },
}
GUN_SEEDS = [8201, 8202]
GUN_STRENGTH = [140, 200]


def b64(image):
    buffer = io.BytesIO()
    image.save(buffer, "PNG")
    return base64.b64encode(buffer.getvalue()).decode()


def post(url, body):
    request = urllib.request.Request(url, data=json.dumps(body).encode(), method="POST",
                                     headers={"Authorization": f"Bearer {KEY}", "Content-Type": "application/json"})
    try:
        with urllib.request.urlopen(request, timeout=180) as response:
            return json.load(response)
    except urllib.error.HTTPError as error:
        sys.exit(f"{url}: HTTP {error.code}: {error.read().decode(errors='replace')[:800]}")


def get(url):
    request = urllib.request.Request(url, headers={"Authorization": f"Bearer {KEY}"})
    with urllib.request.urlopen(request, timeout=120) as response:
        return json.load(response)


def decode(value):
    """The first image in a response, wherever it sits."""
    if isinstance(value, dict):
        if isinstance(value.get("base64"), str):
            data = value["base64"]
            return base64.b64decode(data.split(",", 1)[1] if data.startswith("data:") else data)
        for item in value.values():
            found = decode(item)
            if found:
                return found
    elif isinstance(value, list):
        for item in value:
            found = decode(item)
            if found:
                return found
    return None


def rifle_mask(body):
    """White where the rifle is: everything right of and below the helmet's front edge, plus the stray butt pixels."""
    mask = Image.new("L", body.size, 0)
    alpha = body.getchannel("A")
    draw = ImageDraw.Draw(mask)
    draw.rectangle((14, 18, 31, 27), fill=255)     # the rifle, the hands on it and the barrel
    draw.rectangle((0, 17, 3, 23), fill=255)       # the butt sticking out behind
    # Only where there's something drawn, plus one pixel around it, so the inpainting has room for the hands.
    grown = alpha.point(lambda a: 255 if a else 0).filter(ImageFilter.MaxFilter(3))
    return Image.composite(mask, Image.new("L", body.size, 0), grown)


def body(look, version):
    path = OUT / f"body_{look}_{version}.png"
    if path.exists():
        return
    # The look as it was with the rifle (marine_<n> in the game no longer has it).
    image = clean_sprites.clean(Image.open(ROOT / "Art" / "PixelLab" / "pro" / f"marine_{SOURCES[look - 1]:02d}.png").convert("RGBA"))
    mask = rifle_mask(image)
    size = {"width": image.width, "height": image.height}
    job = post(f"{V2}/inpaint-v3", {
        "description": BODY_PROMPT,
        "inpainting_image": {"image": {"base64": b64(image)}, "size": size},
        "mask_image": {"image": {"base64": b64(mask.convert("RGB"))}, "size": size},
        "seed": BODY_SEEDS[version - 1],
        "no_background": True,
    })
    job_id = job["background_job_id"]
    while True:
        time.sleep(6)
        status = get(f"{V2}/background-jobs/{job_id}")
        if status["status"] == "completed":
            break
        if status["status"] == "failed":
            sys.exit(f"body {look}: job failed: {status.get('last_response')}")
    png = decode(status.get("last_response"))
    path.write_bytes(png)
    print(f"generated {path.name} (usage {status.get('usage') or job.get('usage')})", flush=True)


def gun(gun_id, version):
    path = OUT / f"gun_{gun_id}_{version}.png"
    if path.exists():
        return
    spec = GUNS[gun_id]
    init = Image.new("RGBA", (32, 32))
    draw = ImageDraw.Draw(init)
    for box in spec["boxes"]:
        draw.rectangle(box, fill=(52, 56, 60, 255), outline=(12, 12, 16, 255))
    data = post(f"{V1}/generate-image-pixflux", {
        "description": spec["prompt"],
        "image_size": {"width": 32, "height": 32},
        "view": "high top-down", "direction": "east", "outline": "single color black outline",
        "shading": "medium shading", "detail": "medium detail", "no_background": True,
        "seed": GUN_SEEDS[version - 1],
        "init_image": {"type": "base64", "base64": b64(init)},
        "init_image_strength": GUN_STRENGTH[version - 1],
    })
    path.write_bytes(decode(data["image"]))
    print(f"generated {path.name} (usage {data.get('usage')})", flush=True)


def main():
    kind, *ids = sys.argv[1:] or ["all"]
    OUT.mkdir(parents=True, exist_ok=True)
    if kind in ("bodies", "all"):
        for look in ([int(i) for i in ids] if ids and kind == "bodies" else range(1, 10)):
            for version in (1, 2):
                body(look, version)
    if kind in ("guns", "all"):
        for gun_id in (ids if ids and kind == "guns" else GUNS):
            for version in (1, 2):
                gun(gun_id, version)


if __name__ == "__main__":
    main()
