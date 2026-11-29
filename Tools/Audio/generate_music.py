#!/usr/bin/env python3
"""Generates the game's music with the ElevenLabs Music API.

Reads Tools/Audio/music.json and writes Assets/Audio/Music/<id>.mp3. Existing files are skipped; delete one
to regenerate it. The API key is read from ~/.config/elevenlabs/api_key and never stored in the repo.

Usage: python3 Tools/Audio/generate_music.py [id ...]
"""
import json
import pathlib
import sys
import urllib.error
import urllib.request

ROOT = pathlib.Path(__file__).resolve().parents[2]
MANIFEST = ROOT / "Tools" / "Audio" / "music.json"
OUT = ROOT / "Assets" / "Audio" / "Music"
KEY_FILE = pathlib.Path.home() / ".config" / "elevenlabs" / "api_key"
URL = "https://api.elevenlabs.io/v1/music?output_format=mp3_44100_128"


def generate(key, track):
    body = {"prompt": track["prompt"], "music_length_ms": track["length_ms"], "force_instrumental": True}
    request = urllib.request.Request(URL, data=json.dumps(body).encode(), method="POST",
                                     headers={"xi-api-key": key, "Content-Type": "application/json"})
    try:
        with urllib.request.urlopen(request, timeout=600) as response:
            return response.read()
    except urllib.error.HTTPError as error:
        sys.exit(f"{track['id']}: HTTP {error.code}: {error.read().decode(errors='replace')}")


def main():
    key = KEY_FILE.read_text().strip()
    wanted = set(sys.argv[1:])
    OUT.mkdir(parents=True, exist_ok=True)
    for track in json.loads(MANIFEST.read_text())["tracks"]:
        if wanted and track["id"] not in wanted:
            continue
        path = OUT / f"{track['id']}.mp3"
        if path.exists():
            continue
        print(f"generating {path.name}", flush=True)
        path.write_bytes(generate(key, track))


if __name__ == "__main__":
    main()
