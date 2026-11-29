#!/usr/bin/env python3
"""Runs one PixelLab v2 background job (tiles, UI, images) from a JSON request and saves every image it returns.

Usage: python3 Tools/Art/pixellab_job.py <endpoint> <request.json> <out name> [--palette]
       python3 Tools/Art/pixellab_job.py tiles-pro|tilesets <id> <out name>   (download a finished job again)

  endpoint     e.g. create-tiles-pro, generate-ui-v2, generate-image-v2
  request.json the request body (see https://api.pixellab.ai/v2/docs)
  out name     images are saved as Art/PixelLab/v2/<out name>_<nn>.png
  --palette    adds the game palette (Tools/Art/palette.hex) as target_palette, so every pixel is one of its colours;
               --palette=<file.hex> uses part of it instead (e.g. only the ground colours)

The API key is read from ~/.config/pixellab/api_key and never stored in the repo or the game.
"""
import base64
import json
import pathlib
import sys
import time
import urllib.error
import urllib.request

ROOT = pathlib.Path(__file__).resolve().parents[2]
OUT = ROOT / "Art" / "PixelLab" / "v2"
KEY = (pathlib.Path.home() / ".config" / "pixellab" / "api_key").read_text().strip()
API = "https://api.pixellab.ai/v2"


def call(method, path, body=None):
    request = urllib.request.Request(API + path, method=method, data=json.dumps(body).encode() if body else None,
                                     headers={"Authorization": f"Bearer {KEY}", "Content-Type": "application/json"})
    try:
        with urllib.request.urlopen(request, timeout=120) as response:
            return json.load(response)
    except urllib.error.HTTPError as error:
        sys.exit(f"{method} {path}: HTTP {error.code}: {error.read().decode(errors='replace')[:800]}")


def images_in(value):
    """Every image in a response, wherever it sits: base64 strings, {base64: ...} objects or download URLs."""
    if isinstance(value, dict):
        if isinstance(value.get("base64"), str):
            yield ("b64", value["base64"])
            return
        for item in value.values():
            yield from images_in(item)
    elif isinstance(value, list):
        for item in value:
            yield from images_in(item)
    elif isinstance(value, str):
        if value.startswith("data:image"):
            yield ("b64", value)
        elif value.startswith("http") and value.split("?")[0].endswith(".png"):
            yield ("url", value)


def strip_images(value):
    """The response without its image data, kept next to the images (tile corners, prompts, usage)."""
    if isinstance(value, dict):
        return {k: strip_images(v) for k, v in value.items() if k not in ("base64", "storage_urls")}
    if isinstance(value, list):
        return [strip_images(v) for v in value]
    return value


def fetch(kind, data):
    if kind == "url":
        # The file host refuses Python's default user agent.
        request = urllib.request.Request(data, headers={"User-Agent": "graveyard-shift-art-tools/1.0"})
        with urllib.request.urlopen(request, timeout=120) as response:
            return response.read()
    if data.startswith("data:"):
        data = data.split(",", 1)[1]
    return base64.b64decode(data)


def main():
    args = sys.argv[1:]
    palette_file = ROOT / "Tools" / "Art" / "palette.hex"
    use_palette = False
    for arg in list(args):
        if arg == "--palette" or arg.startswith("--palette="):
            use_palette = True
            if "=" in arg:
                palette_file = pathlib.Path(arg.split("=", 1)[1])
            args.remove(arg)
    if len(args) != 3:
        sys.exit(__doc__)
    endpoint, request_file, name = args
    if endpoint in ("tiles-pro", "tilesets"):
        save(name, call("GET", f"/{endpoint}/{request_file}"), None)
        return
    body = json.loads(pathlib.Path(request_file).read_text())
    if use_palette:
        colours = ["#" + line for line in palette_file.read_text().split()]
        body["target_palette"] = {"colors": colours, "name": "Graveyard Shift"}
    job = call("POST", "/" + endpoint, body)
    job_id = job.get("background_job_id")
    print(f"{name}: job {job_id} started", flush=True)
    result = job
    while job_id:
        time.sleep(8)
        status = call("GET", f"/background-jobs/{job_id}")
        if status["status"] == "completed":
            result = status.get("last_response") or status
            break
        if status["status"] == "failed":
            sys.exit(f"{name}: job failed: {json.dumps(status.get('last_response'))[:800]}")
    # Tiles report where to download them separately.
    if "tile_id" in job and not list(images_in(result)):
        result = call("GET", f"/tiles-pro/{job['tile_id']}")
    if "tileset_id" in job and not list(images_in(result)):
        result = call("GET", f"/tilesets/{job['tileset_id']}")
    save(name, result, job.get("usage"))


def save(name, result, usage):
    found = list(dict.fromkeys(images_in(result)))   # some responses list the same image twice
    OUT.mkdir(parents=True, exist_ok=True)
    for i, (kind, data) in enumerate(found, start=1):
        (OUT / f"{name}_{i:02d}.png").write_bytes(fetch(kind, data))
    (OUT / f"{name}.json").write_text(json.dumps(strip_images(result or {}), indent=1))
    print(f"{name}: saved {len(found)} images to {OUT.relative_to(ROOT)}; usage {usage or result.get('usage')}")


if __name__ == "__main__":
    main()
