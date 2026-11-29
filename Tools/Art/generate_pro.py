#!/usr/bin/env python3
"""One PixelLab Pro image job (v2/generate-image-v2): many variations of one subject in a single job.

At 32x32 a job returns a grid of 64 images (fewer at larger sizes). Reference images guide the subject, which is
how a true top-down view is kept. Images are saved to Art/PixelLab/pro/<name>_<nn>.png.

The API key is read from ~/.config/pixellab/api_key and never stored in the repo or the game.

Usage: python3 Tools/Art/generate_pro.py <name> <size or WxH> "<description>" <reference.png> [...]
       [--usage "<how the references should be used>"] [--background]

--background keeps a painted background (scenes such as the ending illustrations); without it the subject is cut out.
"""
import base64
import io
import json
import pathlib
import sys
import time
import urllib.error
import urllib.request

from PIL import Image

ROOT = pathlib.Path(__file__).resolve().parents[2]
OUT = ROOT / "Art" / "PixelLab" / "pro"
KEY = (pathlib.Path.home() / ".config" / "pixellab" / "api_key").read_text().strip()
API = "https://api.pixellab.ai/v2"


def call(method, path, body=None):
    request = urllib.request.Request(API + path, method=method, data=json.dumps(body).encode() if body else None,
                                     headers={"Authorization": f"Bearer {KEY}", "Content-Type": "application/json"})
    try:
        with urllib.request.urlopen(request, timeout=120) as response:
            return json.load(response)
    except urllib.error.HTTPError as error:
        sys.exit(f"{method} {path}: HTTP {error.code}: {error.read().decode(errors='replace')[:500]}")


USAGE = "the subject, seen from directly above (true top-down), facing right"


def encode(path):
    image = Image.open(path).convert("RGBA")
    buffer = io.BytesIO()
    image.save(buffer, "PNG")
    return {"image": {"type": "base64", "base64": base64.b64encode(buffer.getvalue()).decode()},
            "size": {"width": image.width, "height": image.height},
            "usage_description": USAGE}


def decode(entry):
    data = entry["base64"] if isinstance(entry, dict) else entry
    if data.startswith("data:"):
        data = data.split(",", 1)[1]
    return base64.b64decode(data)


def main():
    global USAGE
    args = sys.argv[1:]
    if "--usage" in args:
        i = args.index("--usage"); USAGE = args[i + 1]; del args[i:i + 2]
    background = "--background" in args
    if background:
        args.remove("--background")
    name, size, description, *references = args
    width, height = (int(v) for v in size.split("x")) if "x" in size else (int(size), int(size))
    body = {"description": description, "image_size": {"width": width, "height": height}, "no_background": not background,
            "reference_images": [encode(ROOT / r) for r in references]}
    job = call("POST", "/generate-image-v2", body)
    job_id = job["background_job_id"]
    print(f"job {job_id} started", flush=True)
    while True:
        time.sleep(8)
        status = call("GET", f"/background-jobs/{job_id}")
        if status["status"] == "completed":
            break
        if status["status"] == "failed":
            sys.exit(f"job failed: {status.get('last_response')}")
    result = status.get("last_response") or {}
    images = result.get("images") or ([result["image"]] if "image" in result else [])
    OUT.mkdir(parents=True, exist_ok=True)
    for i, entry in enumerate(images, start=1):
        (OUT / f"{name}_{i:02d}.png").write_bytes(decode(entry))
    print(f"saved {len(images)} images to {OUT.relative_to(ROOT)}; usage {status.get('usage') or job.get('usage')}")


if __name__ == "__main__":
    main()
