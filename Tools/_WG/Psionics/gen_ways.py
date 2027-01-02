#!/usr/bin/env python3
"""Draws the quiescent lobe: a small dark lobe with a faint blue hexagon, and the spent one without it.

    python Tools/_WG/Psionics/gen_ways.py    write Resources/Textures/_WG/Psionics/Ways/lobe.rsi

Everything is drawn large and scaled down, so the lines stay smooth. Needs Pillow.
"""
from __future__ import annotations

import json
import math
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter

REPO = Path(__file__).resolve().parents[3]
OUT = REPO / "Resources/Textures/_WG/Psionics/Ways/lobe.rsi"
SIZE = 32
SCALE = 8

BLUE = (111, 182, 255)
FLESH = (58, 46, 60)
FLESH_DARK = (31, 24, 34)
FLESH_LIGHT = (86, 70, 88)
SPENT = (52, 47, 50)
SPENT_DARK = (28, 25, 27)
SPENT_LIGHT = (70, 64, 66)

CENTRE = (16, 17)


def canvas():
    return Image.new("RGBA", (SIZE * SCALE, SIZE * SCALE), (0, 0, 0, 0))


def big(x, y):
    return x * SCALE, y * SCALE


def lobe(base, dark, light):
    """Two soft lobes side by side, with a fold between them and a sheen on top."""
    image = canvas()
    draw = ImageDraw.Draw(image)
    for cx, rx in ((12.5, 6.2), (19.5, 6.2)):
        box = [big(cx - rx, CENTRE[1] - 5.6), big(cx + rx, CENTRE[1] + 6.0)]
        draw.ellipse(box, fill=dark + (255,))
        inner = [big(cx - rx + 0.8, CENTRE[1] - 5.0), big(cx + rx - 0.8, CENTRE[1] + 5.0)]
        draw.ellipse(inner, fill=base + (255,))
        sheen = [big(cx - rx + 2.2, CENTRE[1] - 4.2), big(cx + 0.5, CENTRE[1] - 1.6)]
        draw.ellipse(sheen, fill=light + (200,))

    draw.line([big(16, CENTRE[1] - 4.5), big(15.6, CENTRE[1]), big(16.2, CENTRE[1] + 4.8)], fill=dark + (255,), width=SCALE)
    for x0, y0, x1, y1 in ((9, 15, 12, 17), (11, 20, 14, 19), (19, 14, 22, 16), (18, 20, 21, 21)):
        draw.line([big(x0, y0), big(x1, y1)], fill=dark + (180,), width=SCALE // 2)

    return image


def hexagon(radius):
    return [big(CENTRE[0] + radius * math.cos(math.radians(60 * k + 30)), CENTRE[1] + radius * math.sin(math.radians(60 * k + 30)))
            for k in range(6)]


def glow_hex(image):
    """A faint blue hexagon laid over the lobe, with a soft halo."""
    layer = canvas()
    draw = ImageDraw.Draw(layer)
    corners = hexagon(3.6)
    draw.line(corners + [corners[0]], fill=BLUE + (170,), width=SCALE)
    halo = layer.filter(ImageFilter.GaussianBlur(1.6 * SCALE))
    halo.putalpha(halo.getchannel("A").point(lambda a: int(a * 0.8)))
    return Image.alpha_composite(Image.alpha_composite(image, halo), layer)


def finish(image):
    return image.resize((SIZE, SIZE), Image.LANCZOS)


def main():
    states = [
        ("lobe", glow_hex(lobe(FLESH, FLESH_DARK, FLESH_LIGHT))),
        ("lobe_spent", lobe(SPENT, SPENT_DARK, SPENT_LIGHT)),
    ]

    OUT.mkdir(parents=True, exist_ok=True)
    for name, image in states:
        finish(image).save(OUT / f"{name}.png")

    meta = {
        "version": 1,
        "license": "CC-BY-SA-3.0",
        "copyright": "Made for Wolfgate by Tools/_WG/Psionics/gen_ways.py",
        "size": {"x": SIZE, "y": SIZE},
        "states": [{"name": name} for name, _ in states],
    }
    (OUT / "meta.json").write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
