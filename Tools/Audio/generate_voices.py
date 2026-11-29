#!/usr/bin/env python3
"""Generates the game's voice lines with the ElevenLabs text-to-speech API.

Reads Tools/Audio/voices.json (the approved lines, who says each one, and the ElevenLabs voice ids) and writes
Assets/Audio/Voice/<voice>/<line id>.mp3, one clip per line and speaker. Files that already exist are skipped, so
re-running only fills in what's missing; delete a file to regenerate it. Voices without an id yet are skipped.
A line with a "style" (from the manifest's "styles": urgent, panicked) is spoken with that style's eleven_v3 audio
tags in front and its stability (0 = most expressive), for the alarm calls.
The API key is read from ~/.config/elevenlabs/api_key and never stored in the repo or the game.

Usage: python3 Tools/Audio/generate_voices.py [voice ...]
"""
import json
import pathlib
import sys
import time
import urllib.error
import urllib.request

ROOT = pathlib.Path(__file__).resolve().parents[2]
MANIFEST = ROOT / "Tools" / "Audio" / "voices.json"
OUT = ROOT / "Assets" / "Audio" / "Voice"
KEY_FILE = pathlib.Path.home() / ".config" / "elevenlabs" / "api_key"
URL = "https://api.elevenlabs.io/v1/text-to-speech/{voice}?output_format=mp3_44100_128"


def speak(key, model, voice_id, text, name, stability=None):
    body = {"text": text, "model_id": model}
    if stability is not None:
        body["voice_settings"] = {"stability": stability}
    request = urllib.request.Request(URL.format(voice=voice_id), data=json.dumps(body).encode(), method="POST",
                                     headers={"xi-api-key": key, "Content-Type": "application/json"})
    for attempt in range(3):
        try:
            with urllib.request.urlopen(request, timeout=120) as response:
                return response.read()
        except urllib.error.HTTPError as error:
            message = error.read().decode(errors="replace")
            if error.code == 429 and attempt < 2:
                time.sleep(5 * (attempt + 1))
                continue
            sys.exit(f"{name}: HTTP {error.code}: {message}")
    sys.exit(f"{name}: gave up after retries")


def main():
    key = KEY_FILE.read_text().strip()
    manifest = json.loads(MANIFEST.read_text())
    wanted = set(sys.argv[1:])
    model = manifest.get("model", "eleven_multilingual_v2")
    done = 0
    for line in manifest["lines"]:
        for speaker in line["speakers"]:
            if wanted and speaker not in wanted:
                continue
            voice_id = manifest["voices"].get(speaker)
            if not voice_id:
                continue
            path = OUT / speaker / f"{line['id']}.mp3"
            if path.exists():
                continue
            path.parent.mkdir(parents=True, exist_ok=True)
            style = manifest.get("styles", {}).get(line.get("style"), {})
            text = f"{style['tags']} {line['text']}" if style.get("tags") else line["text"]
            path.write_bytes(speak(key, model, voice_id, text, f"{speaker}/{line['id']}", style.get("stability")))
            done += 1
            print(f"{speaker}/{line['id']}: {line['text']}", flush=True)
    print(f"generated {done} clips")


if __name__ == "__main__":
    main()
