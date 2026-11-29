#!/usr/bin/env python3
"""Gives the night's voice lines their radio sound, baked into the files (WebGL has no audio filters).

For every night line (n_*.mp3, and the squad order lines o_*.mp3) of the marine voices and the story characters in Assets/Audio/Voice/<voice>/: the generated original is moved
to Art/ElevenLabs/Voice/<voice>/ (kept, outside the game) the first time, and the game's copy becomes the original
through a radio: band-limited to 300-3200 Hz, a little bit-crushed, compressed, with a short burst of static at the
start and the end. Lines whose original is already in Art/ are skipped; --force processes them all again from their
originals. Day lines stay clean. Needs ffmpeg.

Usage: python3 Tools/Audio/radio_filter.py [--force]
"""
import pathlib
import shutil
import subprocess
import sys

ROOT = pathlib.Path(__file__).resolve().parents[2]
GAME = ROOT / "Assets" / "Audio" / "Voice"
RAW = ROOT / "Art" / "ElevenLabs" / "Voice"
MARINES = ["okafor", "lindqvist", "moreno", "recruit_a", "recruit_b", "ilic", "shale"]

# Static in, voice through the radio, static out.
FILTER = (
    "anoisesrc=d=0.07:c=white:a=0.05,highpass=f=1200,lowpass=f=4000[in];"
    "anoisesrc=d=0.09:c=white:a=0.05,highpass=f=1200,lowpass=f=4000[out];"
    "[0:a]aresample=44100,aformat=channel_layouts=mono,highpass=f=300,highpass=f=300,lowpass=f=3200,lowpass=f=3200,"
    "acrusher=bits=11:mode=log:aa=1:mix=0.3,acompressor=threshold=0.125:ratio=4:attack=5:release=60,volume=2.8,alimiter=limit=0.9[voice];"
    "[in][voice][out]concat=n=3:v=0:a=1"
)


def main():
    force = "--force" in sys.argv
    done = 0
    for voice in MARINES:
        for clip in sorted(list((GAME / voice).glob("n_*.mp3")) + list((GAME / voice).glob("o_*.mp3"))):
            raw = RAW / voice / clip.name
            if raw.exists() and not force:
                continue
            raw.parent.mkdir(parents=True, exist_ok=True)
            if not raw.exists():
                shutil.copy2(clip, raw)
            tmp = clip.with_name(clip.stem + ".tmp.mp3")
            subprocess.run(["ffmpeg", "-loglevel", "error", "-y", "-i", str(raw), "-filter_complex", FILTER,
                            "-ac", "1", "-ar", "44100", "-b:a", "128k", str(tmp)], check=True)
            tmp.replace(clip)
            done += 1
    print(f"radio filter: {done} clips")


if __name__ == "__main__":
    main()
