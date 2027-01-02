#!/usr/bin/env python3
"""Draws the anomaly: a vast dark spindle with a faint rim of field blue and no detail at all.

    python Tools/_WG/Psionics/gen_anomaly.py            write Resources/Textures/_WG/Psionics/Anomaly/anomaly.rsi
    python Tools/_WG/Psionics/gen_anomaly.py --sheet p  also write every frame, enlarged, to the path p

The sprite faces south (its blunt end down) and is scaled up four times in the prototype. Needs Pillow.
"""
from __future__ import annotations

import argparse
import json
import math
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFilter

REPO = Path(__file__).resolve().parents[3]
OUT = REPO / "Resources/Textures/_WG/Psionics/Anomaly/anomaly.rsi"
WIDTH = 96
HEIGHT = 256
SCALE = 4

BLUE = (111, 182, 255)
BODY = (4, 6, 11)
FRAMES = 6
DELAY = 0.7


def outline(scale=1.0):
    """The spindle's edge: blunt and wide near the south end, tapering long to the north."""
    points = []
    steps = 160
    cx = WIDTH / 2
    top = 10
    bottom = HEIGHT - 12
    for side in (1, -1):
        rng = range(steps + 1) if side == 1 else range(steps, -1, -1)
        for i in rng:
            t = i / steps
            y = top + (bottom - top) * t
            # Widest about three quarters down, a long taper north and a rounded south end.
            width = math.sin(math.pi * t ** 1.6) ** 0.8
            x = cx + side * (WIDTH / 2 - 8) * width * scale
            points.append((x * SCALE, y * SCALE))
    return points


def frame(k):
    big = (WIDTH * SCALE, HEIGHT * SCALE)
    body = Image.new("L", big, 0)
    ImageDraw.Draw(body).polygon(outline(), fill=255)
    body = body.filter(ImageFilter.GaussianBlur(2 * SCALE))

    inner = Image.new("L", big, 0)
    ImageDraw.Draw(inner).polygon(outline(0.9), fill=255)
    inner = inner.filter(ImageFilter.GaussianBlur(5 * SCALE))

    # The rim: what the body covers and its blurred inside does not, breathing slowly.
    rim = ImageChops.subtract(body, inner)
    pulse = 0.55 + 0.25 * math.sin(2 * math.pi * k / FRAMES)
    rim = rim.point(lambda a: int(a * pulse))
    halo = body.filter(ImageFilter.GaussianBlur(6 * SCALE)).point(lambda a: int(a * 0.18 * pulse))

    image = Image.new("RGBA", big, BLUE + (0,))
    image.putalpha(halo)
    dark = Image.new("RGBA", big, BODY + (0,))
    dark.putalpha(body.point(lambda a: int(a * 0.92)))
    image = Image.alpha_composite(image, dark)
    edge = Image.new("RGBA", big, BLUE + (0,))
    edge.putalpha(rim)
    image = Image.alpha_composite(image, edge)
    return image.resize((WIDTH, HEIGHT), Image.LANCZOS)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--sheet", type=Path)
    args = parser.parse_args()

    frames = [frame(k) for k in range(FRAMES)]
    strip = Image.new("RGBA", (WIDTH * FRAMES, HEIGHT), (0, 0, 0, 0))
    for k, image in enumerate(frames):
        strip.alpha_composite(image, (k * WIDTH, 0))

    OUT.mkdir(parents=True, exist_ok=True)
    strip.save(OUT / "anomaly.png")
    meta = {
        "version": 1,
        "license": "CC-BY-SA-3.0",
        "copyright": "Made for Wolfgate by Tools/_WG/Psionics/gen_anomaly.py",
        "size": {"x": WIDTH, "y": HEIGHT},
        "states": [{"name": "anomaly", "delays": [[DELAY] * FRAMES]}],
    }
    (OUT / "meta.json").write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8", newline="\n")

    if args.sheet:
        sheet = Image.new("RGBA", strip.size, (24, 28, 36, 255))
        sheet.alpha_composite(strip)
        sheet.resize((strip.width * 2, strip.height * 2), Image.NEAREST).save(args.sheet)


if __name__ == "__main__":
    main()
