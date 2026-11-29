#!/usr/bin/env python3
"""Generates the game's sound effects with the ElevenLabs sound-generation API.

Reads Tools/Audio/sfx.json and writes Assets/Audio/SFX/<id>_<n>.mp3 (at most 2 versions per effect).
Files that already exist are skipped, so re-running only fills in what's missing; delete a file to
regenerate it. The API key is read from ~/.config/elevenlabs/api_key and never stored in the repo.

Usage: python3 Tools/Audio/generate_sfx.py [id ...]
"""
import json
import pathlib
import sys
import urllib.error
import urllib.request

ROOT = pathlib.Path(__file__).resolve().parents[2]
MANIFEST = ROOT / "Tools" / "Audio" / "sfx.json"
OUT = ROOT / "Assets" / "Audio" / "SFX"
KEY_FILE = pathlib.Path.home() / ".config" / "elevenlabs" / "api_key"
MAX_VERSIONS = 2
URL = "https://api.elevenlabs.io/v1/sound-generation?output_format=mp3_44100_128"


def generate(key, sound):
    body = {
        "text": sound["prompt"],
        "prompt_influence": sound.get("influence", 0.5),
    }
    if "duration" in sound:
        body["duration_seconds"] = sound["duration"]
    if sound.get("loop"):
        body["loop"] = True
    request = urllib.request.Request(URL, data=json.dumps(body).encode(), method="POST",
                                     headers={"xi-api-key": key, "Content-Type": "application/json"})
    try:
        with urllib.request.urlopen(request, timeout=120) as response:
            return response.read()
    except urllib.error.HTTPError as error:
        sys.exit(f"{sound['id']}: HTTP {error.code}: {error.read().decode(errors='replace')}")


def main():
    key = KEY_FILE.read_text().strip()
    wanted = set(sys.argv[1:])
    sounds = json.loads(MANIFEST.read_text())["sounds"]
    OUT.mkdir(parents=True, exist_ok=True)
    for sound in sounds:
        if wanted and sound["id"] not in wanted:
            continue
        versions = min(sound.get("versions", MAX_VERSIONS), MAX_VERSIONS)
        for n in range(1, versions + 1):
            path = OUT / f"{sound['id']}_{n}.mp3"
            if path.exists():
                continue
            print(f"generating {path.name}", flush=True)
            path.write_bytes(generate(key, sound))


if __name__ == "__main__":
    main()
