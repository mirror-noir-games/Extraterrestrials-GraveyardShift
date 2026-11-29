#!/usr/bin/env python3
"""Sums up AudioProbe runs (Assets/Scripts/Dev/AudioProbe.cs): single player against local co-op.

    python3 Tools/Audio/analyze_probe.py out/before_solo,out/before_solo2 out/before_coop,out/before_coop2 [...]

Each argument is a probe's output prefix (<prefix>_sounds.csv, _meter.csv, _pan.csv), or several joined with commas to
pool repeated runs. For each it prints:
- the mix: how lopsided the finished mix is, left against right, second by second (from the meter);
- placement: every sound's volume and pan as played, and on the same night as it would be in single player and in co-op;
- speech over background: while a radio line plays, the line's level (a meter on the radio's own source) against
  everything else (the whole mix minus the line), and how loud the rest is while someone talks and while nobody does
  (the radio ducking);
- the cues: side-task and quest cues and radio lines, their level on the louder side against the mix in the second
  before they start (cue-to-mix, dB; around 0 dB or less is hard to pick out), and how many were skipped as too quiet.
"""
import csv
import glob
import math
import os
import statistics as st
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
_line_db = {}


def line_db(name):
    """A voice line's loudness (loudest 400 ms, RMS, dBFS), from its files under Assets/Audio/Voice (Unity can't read
    the samples of the streamed voice clips), averaged over the voices that say it."""
    if name not in _line_db:
        levels = []
        for path in glob.glob(os.path.join(ROOT, "Assets/Audio/Voice/*", name + ".mp3")):
            raw = subprocess.run(["ffmpeg", "-v", "error", "-i", path, "-f", "f32le", "-ac", "2", "-ar", "48000", "-"],
                                 capture_output=True, check=True).stdout
            import array
            data = array.array("f")
            data.frombytes(raw[: len(raw) // 4 * 4])
            window = int(48000 * 0.4) * 2
            total, best = 0.0, 0.0
            for i, v in enumerate(data):
                total += v * v
                if i >= window:
                    total -= data[i - window] ** 2
                best = max(best, total)
            levels.append(db(math.sqrt(best / min(window, len(data)))))
        _line_db[name] = st.mean(levels) if levels else math.nan
    return _line_db[name]


def rows(path):
    with open(path) as f:
        return list(csv.DictReader(line for line in f if not line.startswith("#")))


def header(path):
    with open(path) as f:
        return f.readline().strip("# \n")


def num(v):
    return float(v) if v not in ("", None) else math.nan


def db(v):
    return 20 * math.log10(v) if v > 1e-6 else -120.0


class Pan:
    """Unity's stereo pan as measured: each side's gain (dB) against centre, interpolated."""

    def __init__(self, path):
        r = rows(path)
        self.points = [(num(x["pan"]), num(x["left_db"]), num(x["right_db"])) for x in r]
        centre = min(self.points, key=lambda p: abs(p[0]))
        self.points = [(p, l - centre[1], rr - centre[2]) for p, l, rr in self.points]

    def gains(self, pan):
        pts = self.points
        for (p0, l0, r0), (p1, l1, r1) in zip(pts, pts[1:]):
            if p0 <= pan <= p1:
                t = 0 if p1 == p0 else (pan - p0) / (p1 - p0)
                return l0 + (l1 - l0) * t, r0 + (r1 - r0) * t
        return (pts[0][1], pts[0][2]) if pan < pts[0][0] else (pts[-1][1], pts[-1][2])

    def louder(self, pan):
        return max(self.gains(pan))


def pct(part, whole):
    return f"{100 * part / whole:.0f}%" if whole else "-"


def med(values):
    values = [v for v in values if not math.isnan(v)]
    return f"{st.median(values):6.1f}" if values else "     -"


def source_offset(path):
    """dB to add to a meter on a source's object to get the level at the listener (0 if it hears after the volume)."""
    with open(path) as f:
        for line in f:
            if line.startswith("# source meter"):
                parts = line.split()
                at_source, at_listener = float(parts[3]), float(parts[5])
                return at_listener - at_source
    return math.nan


def power(level_db):
    return 10 ** (level_db / 10)


def speech(meter, sounds, offset):
    """Speech over background (dB) in the seconds a line fills, and the background while talking and not."""
    snr, talking, quiet = [], [], []
    # The check noise played at volume 0.25: a meter that hears before the volume reads 12 dB over the listener, and
    # then the radio's own volume has to be added.
    if abs(offset) > 1.5:
        volumes = [num(s["vol"]) for s in sounds if s["kind"] == "radio"]
        offset = db(st.median(volumes)) if volumes else 0.0
    else:
        offset = 0.0
    for m in meter:
        total = (power(num(m["left_db"])) + power(num(m["right_db"]))) / 2
        radio_db = num(m.get("radio_db", ""))
        if m["radio"] == "1" and not math.isnan(radio_db) and radio_db > -45:
            line = power(radio_db + offset)
            rest = total - line
            if rest > 0:
                snr.append(10 * math.log10(line / rest))
                talking.append(10 * math.log10(rest))
        elif m["radio"] == "0" and (math.isnan(radio_db) or radio_db < -60):
            quiet.append(10 * math.log10(total))
    return snr, talking, quiet


def report(arg):
    prefixes = arg.split(",")
    sounds, meter = [], []
    for run, prefix in enumerate(prefixes):
        # Seconds are kept apart per run (t + run * 10000) so the cue-to-mix lookup stays within its own run.
        for r in rows(prefix + "_sounds.csv"):
            r["t"] = str(num(r["t"]) + run * 10000)
            sounds.append(r)
        for r in rows(prefix + "_meter.csv"):
            r["t"] = str(num(r["t"]) + run * 10000)
            meter.append(r)
    pan = Pan(prefixes[0] + "_pan.csv")
    print(f"\n=== {arg} ({len(prefixes)} run{'s' if len(prefixes) > 1 else ''}): {header(prefixes[0] + '_meter.csv')}")
    seps = [num(m["sep"]) for m in meter if m["sep"]]
    print(f"player 1 to player 2: median {st.median(seps):.0f} cells (range {min(seps):.0f}-{max(seps):.0f})")

    # The mix, left against right.
    diff = [num(m["left_db"]) - num(m["right_db"]) for m in meter if num(m["left_db"]) > -100]
    loud = [max(num(m["left_db"]), num(m["right_db"])) for m in meter]
    print(f"mix: median loudness {st.median(loud):.1f} dBFS; |left-right| median {st.median(map(abs, diff)):.1f} dB, "
          f"over 3 dB {pct(sum(abs(d) > 3 for d in diff), len(diff))}, over 6 dB {pct(sum(abs(d) > 6 for d in diff), len(diff))} of seconds")

    offset = source_offset(prefixes[0] + "_pan.csv")
    if not math.isnan(offset) and any(m.get("radio_db") for m in meter):
        snr, talking, quiet = speech(meter, sounds, offset)
        if snr:
            print(f"speech over background: median {st.median(snr):.1f} dB over {len(snr)} s of talk, under 3 dB in "
                  f"{pct(sum(v < 3 for v in snr), len(snr))}; the rest at {st.median(talking):.1f} dBFS while talking, "
                  f"{st.median(quiet):.1f} dBFS while not (source meter offset {offset:+.1f} dB)")

    # Placement of every effect, as played and paired (same events) solo vs co-op.
    sfx = [s for s in sounds if s["kind"] != "radio"]
    played = [s for s in sfx if s["played"] == "1"]
    print(f"effects: {len(sfx)} placed, {len(played)} played ({pct(len(sfx) - len(played), len(sfx))} skipped as under 1%)")
    print(f"  as played: median |pan| {st.median(abs(num(s['pan'])) for s in played):.2f}, "
          f"panned 0.6 or more {pct(sum(abs(num(s['pan'])) >= 0.6 for s in played), len(played))}")
    for mode in ("solo", "coop"):
        audible = [s for s in sfx if num(s[mode + "_vol"]) >= 0.01]
        print(f"  same events heard as {mode}: audible {pct(len(audible), len(sfx))}, median |pan| "
              f"{st.median(abs(num(s[mode + '_pan'])) for s in audible):.2f}, panned 0.6+ "
              f"{pct(sum(abs(num(s[mode + '_pan'])) >= 0.6 for s in audible), len(audible))}")

    everywhere = [s for s in sfx if s["everywhere"] == "1"]
    if everywhere:
        print("  'everywhere' sounds (siren, horn, nightfall): pan as played "
              + ", ".join(f"{s['name']} {num(s['pan']):+.2f}" for s in everywhere[:8]))

    # Cues: level on the louder side against the mix in the second before.
    by_second = {int(round(num(m["t"]))): max(num(m["left_db"]), num(m["right_db"])) for m in meter}
    print("cues (cue-to-mix dB on the louder side, median; volume dB as played / solo / co-op, paired; skipped):")
    groups = {}
    for s in sounds:
        if s["kind"] == "cue":
            key = f"cue @ {s['loc']}"
        elif s["kind"] == "radio":
            key = "radio line"
        else:
            continue
        groups.setdefault(key, []).append(s)
    for key in sorted(groups):
        g = groups[key]
        ratios, vols, solo, coop = [], [], [], []
        skipped = 0
        for s in g:
            v = num(s["vol"])
            vols.append(db(v))
            solo.append(db(num(s["solo_vol"])))
            coop.append(db(num(s["coop_vol"])))
            if s["played"] != "1" or v < 0.01:
                skipped += 1
                continue
            back = by_second.get(int(math.floor(num(s["t"]))))
            clip = num(s["clip_db"])
            if math.isnan(clip) and s["kind"] == "radio":
                clip = line_db(s["name"])
            if back is not None and not math.isnan(clip):
                ratios.append(clip + db(v) + pan.louder(num(s["pan"])) - back)
        print(f"  {key:22} n={len(g):3}  cue-to-mix {med(ratios)}  vol {med(vols)} / {med(solo)} / {med(coop)}  skipped {skipped}")


def main():
    if len(sys.argv) < 2:
        print(__doc__)
        sys.exit(1)
    for arg in sys.argv[1:]:
        report(arg)


if __name__ == "__main__":
    main()
