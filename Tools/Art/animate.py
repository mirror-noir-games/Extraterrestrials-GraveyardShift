#!/usr/bin/env python3
"""PixelLab animations (v2/animate-with-text-v3) from a sprite we already use as the first frame.

Reads Tools/Art/animations.json and writes Art/PixelLab/anim/<id>/frame_<nn>.png plus <id>.gif (a preview).
Existing animations are skipped; delete the folder to redo one. A looping animation (a walk cycle) passes the
first frame as the last frame too, so the cycle closes cleanly; an entry with "last" ends on that image instead.

The API key is read from ~/.config/pixellab/api_key and never stored in the repo or the game.

Usage: python3 Tools/Art/animate.py [id ...]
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
MANIFEST = ROOT / "Tools" / "Art" / "animations.json"
OUT = ROOT / "Art" / "PixelLab" / "anim"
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


def encode(path):
    buffer = io.BytesIO()
    Image.open(ROOT / path).convert("RGBA").save(buffer, "PNG")
    return {"type": "base64", "base64": base64.b64encode(buffer.getvalue()).decode()}


def decode(entry):
    data = entry["base64"] if isinstance(entry, dict) else entry
    if data.startswith("data:"):
        data = data.split(",", 1)[1]
    return Image.open(io.BytesIO(base64.b64decode(data))).convert("RGBA")


def animate(anim):
    body = {"first_frame": encode(anim["sprite"]), "action": anim["action"], "frame_count": anim["frames"],
            "seed": anim.get("seed", 0), "no_background": True}
    if anim.get("loop"):
        body["last_frame"] = encode(anim["sprite"])
    elif anim.get("last"):
        # A fixed end pose (a fallen marine lying face down): the animation goes from the sprite to it.
        body["last_frame"] = encode(anim["last"])
    job = call("POST", "/animate-with-text-v3", body)
    job_id = job["background_job_id"]
    while True:
        time.sleep(4)
        status = call("GET", f"/background-jobs/{job_id}")
        if status["status"] == "completed":
            return [decode(i) for i in status["last_response"]["images"]], status.get("usage") or job.get("usage")
        if status["status"] == "failed":
            sys.exit(f"{anim['id']} failed: {status.get('last_response')}")


def main():
    wanted = set(sys.argv[1:])
    for anim in json.loads(MANIFEST.read_text())["animations"]:
        if wanted and anim["id"] not in wanted:
            continue
        folder = OUT / anim["id"]
        if folder.exists():
            continue
        frames, usage = animate(anim)
        folder.mkdir(parents=True)
        for i, frame in enumerate(frames, start=1):
            frame.save(folder / f"frame_{i:02d}.png")
        # Preview GIF at 4x on a dark background.
        size = (frames[0].width * 4, frames[0].height * 4)
        gif = []
        for frame in frames:
            bg = Image.new("RGBA", frames[0].size, (36, 40, 44, 255))
            bg.alpha_composite(frame)
            gif.append(bg.resize(size, Image.NEAREST).convert("P", palette=Image.ADAPTIVE))
        gif[0].save(OUT / f"{anim['id']}.gif", save_all=True, append_images=gif[1:], duration=int(1000 / anim.get("fps", 10)), loop=0, disposal=2)
        print(f"{anim['id']}: {len(frames)} frames, usage {usage}", flush=True)


if __name__ == "__main__":
    main()
