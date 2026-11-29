#!/usr/bin/env python3
"""Generates character sprite candidates with the PixelLab API (v1 pixflux, synchronous).

Reads Tools/Art/sprites.json and writes Art/PixelLab/<id>_<n>.png (at most 2 versions per sprite, one fixed seed
each, so a version can be regenerated exactly). Files that already exist are skipped; delete one to regenerate
it. These are raw candidates, outside Assets/ so Unity doesn't import them; the picked ones are cleaned up into
the game separately.

The API key is read from ~/.config/pixellab/api_key and never stored in the repo or the game.

Usage: python3 Tools/Art/generate_sprites.py [id ...]
"""
import base64
import io
import json
import pathlib
import sys
import urllib.error
import urllib.request

from PIL import Image

ROOT = pathlib.Path(__file__).resolve().parents[2]
MANIFEST = ROOT / "Tools" / "Art" / "sprites.json"
OUT = ROOT / "Art" / "PixelLab"
KEY_FILE = pathlib.Path.home() / ".config" / "pixellab" / "api_key"
URL = "https://api.pixellab.ai/v1/generate-image-pixflux"
MAX_VERSIONS = 2


def init_image(sprite):
    """The sprite's top-down starting silhouette: cropped, recoloured, scaled up and centred on the canvas."""
    image = Image.open(ROOT / sprite["init"]).convert("RGBA")
    image = image.crop(image.getchannel("A").getbbox())
    for old, new in sprite.get("init_recolor", []):
        pixels = image.load()
        for y in range(image.height):
            for x in range(image.width):
                r, g, b, a = pixels[x, y]
                if a and max(abs(r - old[0]), abs(g - old[1]), abs(b - old[2])) < 60:
                    pixels[x, y] = (*new, a)
    scale = sprite.get("init_scale", 1.0)
    image = image.resize((round(image.width * scale), round(image.height * scale)), Image.NEAREST)
    width, height = sprite.get("w", sprite["size"]), sprite.get("h", sprite["size"])
    # Fit inside the canvas even after scaling.
    if image.width > width or image.height > height:
        image.thumbnail((width, height), Image.NEAREST)
    canvas = Image.new("RGBA", (width, height))
    canvas.alpha_composite(image, ((width - image.width) // 2, (height - image.height) // 2))
    buffer = io.BytesIO()
    canvas.save(buffer, "PNG")
    return base64.b64encode(buffer.getvalue()).decode()


def generate(key, sprite, defaults, seed, version):
    body = dict(defaults)
    body.update({
        "description": sprite["prompt"],
        "image_size": {"width": sprite.get("w", sprite.get("size")), "height": sprite.get("h", sprite.get("size"))},
        "seed": seed,
    })
    if "init" in sprite:
        body["init_image"] = {"type": "base64", "base64": init_image(sprite)}
        body["init_image_strength"] = sprite["init_strength"][version - 1]
    # A sprite can override a default, or remove it with null (UI art isn't seen from above).
    for field in ("view", "direction", "outline", "shading", "detail", "no_background"):
        if field in sprite:
            if sprite[field] is None:
                body.pop(field, None)
            else:
                body[field] = sprite[field]
    request = urllib.request.Request(URL, data=json.dumps(body).encode(), method="POST",
                                     headers={"Authorization": f"Bearer {key}", "Content-Type": "application/json"})
    try:
        with urllib.request.urlopen(request, timeout=180) as response:
            data = json.load(response)
    except urllib.error.HTTPError as error:
        sys.exit(f"{sprite['id']}: HTTP {error.code}: {error.read().decode(errors='replace')}")
    encoded = data["image"]["base64"]
    if encoded.startswith("data:"):
        encoded = encoded.split(",", 1)[1]
    return base64.b64decode(encoded), data.get("usage")


def main():
    key = KEY_FILE.read_text().strip()
    wanted = set(sys.argv[1:])
    manifest = json.loads(MANIFEST.read_text())
    OUT.mkdir(parents=True, exist_ok=True)
    for sprite in manifest["sprites"]:
        if wanted and sprite["id"] not in wanted:
            continue
        # 2 versions, unless the sprite asks for more variations (splats, by request).
        for n, seed in enumerate(sprite["seeds"][:sprite.get("max_versions", MAX_VERSIONS)], start=1):
            path = OUT / f"{sprite['id']}_{n}.png"
            if path.exists():
                continue
            png, usage = generate(key, sprite, manifest["defaults"], seed, n)
            path.write_bytes(png)
            print(f"generated {path.name} (seed {seed}, usage {usage})", flush=True)


if __name__ == "__main__":
    main()
