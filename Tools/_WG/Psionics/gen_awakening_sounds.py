#!/usr/bin/env python3
"""Makes the two sounds of the awakening: a heartbeat and a star. Needs numpy and ffmpeg.

    python3 Tools/_WG/Psionics/gen_awakening_sounds.py
"""

import subprocess
from pathlib import Path

import numpy as np

RATE = 44100
OUT = Path(__file__).resolve().parents[3] / "Resources/Audio/_WG/Psionics/Awakening"


def span(seconds):
    return np.arange(int(RATE * seconds)) / RATE


def thump(strength):
    """One half of a heartbeat: a low tone that falls as it dies away."""
    t = span(0.34)
    pitch = 36 + 38 * np.exp(-t * 17)
    swell = np.minimum(t / 0.012, 1) * np.exp(-t * 15)
    return np.sin(2 * np.pi * np.cumsum(pitch) / RATE) * swell * strength


def heart():
    beat = np.zeros(int(RATE * 0.75))
    for at, strength in ((0, 0.9), (0.17, 0.55)):
        half = thump(strength)
        start = int(at * RATE)
        beat[start:start + len(half)] += half
    return beat


def star():
    """A struck glass: a tone and one overtone that isn't quite in tune with it."""
    t = span(1.8)
    ring = np.sin(2 * np.pi * 392 * t) * np.exp(-t * 3.2) + 0.28 * np.sin(2 * np.pi * 392 * 2.76 * t) * np.exp(-t * 5.5)
    return ring * np.minimum(t / 0.02, 1) * np.minimum((t[-1] - t) / 0.1, 1) * 0.6


def write(name, wave):
    pcm = (np.clip(wave, -1, 1) * 32767).astype("<i2").tobytes()
    subprocess.run(
        ["ffmpeg", "-v", "error", "-y", "-f", "s16le", "-ar", str(RATE), "-ac", "1", "-i", "-", "-map_metadata", "-1",
         "-c:a", "libvorbis", "-q:a", "4", str(OUT / name)], input=pcm, check=True)


if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True)
    write("heart.ogg", heart())
    write("star.ogg", star())
