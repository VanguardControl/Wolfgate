#!/usr/bin/env python3
"""Makes the note in an Esper's ears after a great power. Needs numpy and ffmpeg.

    python3 Tools/_WG/Psionics/gen_ringing.py
"""

import numpy as np

from gen_awakening_sounds import OUT, span, write

HIGH = 2900
SECONDS = 9


def ringing():
    """Two notes too close to tell apart, which beat slowly against each other and die away. Kept soft on purpose."""
    t = span(SECONDS)
    note = 0.6 * np.sin(2 * np.pi * HIGH * t) + 0.4 * np.sin(2 * np.pi * (HIGH + 0.6) * t)
    hum = 0.35 * np.sin(2 * np.pi * 92 * t) * np.exp(-t * 0.9)
    swell = np.minimum(t / 0.7, 1) * np.exp(-t * 0.42) * np.minimum((t[-1] - t) / 1.5, 1)
    return (note + hum) * swell * 0.2


if __name__ == "__main__":
    folder = OUT.parent / "Strain"
    folder.mkdir(parents=True, exist_ok=True)
    write(folder / "ringing.ogg", ringing())
