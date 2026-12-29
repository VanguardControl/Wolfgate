"""Makes the sound of Surge and of Ebb: a heavy rush of water with a floor under it, going out and coming home.

python Tools/_WG/Psionics/Waves/gen_sounds.py      write surge.ogg and ebb.ogg into Resources/Audio/_WG/Psionics/Kinesis

Made of filtered noise and sines, with no recordings. Needs numpy and ffmpeg.
"""
import subprocess
from pathlib import Path

import numpy as np

OUT = Path(__file__).resolve().parents[4] / "Resources/Audio/_WG/Psionics/Kinesis"
RATE = 44100
SECONDS = 1.7


def band(noise, low, high):
    """Noise between two pitches, with soft edges."""
    spectrum = np.fft.rfft(noise)
    pitch = np.fft.rfftfreq(len(noise), 1 / RATE)
    spectrum *= 1 / (1 + (low / np.maximum(pitch, 1)) ** 4) / (1 + (pitch / high) ** 4)
    out = np.fft.irfft(spectrum, len(noise))
    return out / np.abs(out).max()


def swell(t, start, rise, fall):
    """Up quickly, then away."""
    s = np.clip((t - start) / rise, 0, 1)
    return np.where(t < start + rise, s * s * (3 - 2 * s), np.exp(-np.maximum(t - start - rise, 0) / fall))


def wave():
    t = np.arange(int(RATE * SECONDS)) / RATE
    rng = np.random.default_rng(29)
    noise = [rng.standard_normal(len(t)) for _ in range(4)]
    # A thump where it leaves, the body of the water, its spray a little after, and what is left on the floor.
    pitch = 34 + 46 * np.exp(-t / 0.12)
    thump = np.sin(np.cumsum(pitch) / RATE * 2 * np.pi) * swell(t, 0, 0.012, 0.28)
    body = band(noise[0], 60, 420) * swell(t, 0.02, 0.16, 0.34)
    rush = band(noise[1], 350, 1900) * swell(t, 0.05, 0.22, 0.26) * (0.8 + 0.2 * np.sin(2 * np.pi * 9 * t + 1.5 * np.sin(2 * np.pi * 2.3 * t)))
    spray = band(noise[2], 2600, 7600) * swell(t, 0.16, 0.24, 0.3)
    hiss = band(noise[3], 900, 3200) * swell(t, 0.55, 0.3, 0.3)
    mix = 0.85 * thump + 0.8 * body + 0.55 * rush + 0.16 * spray + 0.07 * hiss
    return mix * np.clip((SECONDS - t) / 0.15, 0, 1)


def save(name, mix):
    mix = np.tanh(1.3 * mix / np.abs(mix).max()) * 0.5
    subprocess.run(
        ["ffmpeg", "-y", "-v", "error", "-f", "s16le", "-ar", str(RATE), "-ac", "1", "-i", "-", "-c:a", "libvorbis", "-q:a", "4",
         "-map_metadata", "-1", str(OUT / name)],
        input=(mix * 32767).astype("<i2").tobytes(), check=True)


if __name__ == "__main__":
    out = wave()
    save("surge.ogg", out)
    # Home again: the same water run backwards, so it gathers and lands, with a short tail so it doesn't end on a cut.
    home = out[: int(RATE * 1.05)][::-1].copy()
    tail = np.arange(int(RATE * 0.35)) / RATE
    save("ebb.ogg", np.concatenate([home, np.sin(2 * np.pi * 42 * tail) * 0.5 * np.exp(-tail / 0.09)]))
