#!/usr/bin/env python3
"""Lifts the sign out of every power's icon, without its frame, for the closed-eye view, which colours it itself.

    python Tools/_WG/Psionics/gen_mind_signs.py             write Resources/Textures/_WG/Psionics/Mind/signs.rsi
    python Tools/_WG/Psionics/gen_mind_signs.py --sheet p   also write a contact sheet to the path p

Run it again after a power's icon changes. Needs Pillow and PyYAML.
"""
from __future__ import annotations

import argparse
import json
import math
from pathlib import Path

import yaml
from PIL import Image

REPO = Path(__file__).resolve().parents[3]
PROTOTYPES = REPO / "Resources/Prototypes/_WG/Psionics"
TEXTURES = REPO / "Resources/Textures"
OUT = TEXTURES / "_WG/Psionics/Mind/signs.rsi"
SIZE = 32
MIDDLE = (SIZE - 1) / 2

# Inside this far from the middle is the sign, and past it the frame. Darker than this is the plate behind it.
FRAME = 12.2
PLATE = 260

# The brightest ink, which stays solid where the rest is a little thinner.
INK = (255, 248, 233)


class Loader(yaml.SafeLoader):
    """Reads prototypes without caring what their tags mean."""


def untagged(loader, _suffix, node):
    if isinstance(node, yaml.MappingNode):
        return loader.construct_mapping(node)
    if isinstance(node, yaml.SequenceNode):
        return loader.construct_sequence(node)
    return loader.construct_scalar(node)


Loader.add_multi_constructor("!", untagged)


def icons():
    """The icon of every power, by its state."""
    found = {}
    for path in sorted(PROTOTYPES.rglob("*.yml")):
        for proto in yaml.load(path.read_text(encoding="utf-8-sig"), Loader) or []:
            if proto.get("type") == "wgPsionicPower" and proto.get("icon"):
                found[proto["icon"]["state"]] = proto["icon"]["sprite"]
    return found


def framed(image):
    """Whether an icon stands on a dark plate with a ring round it, as all but the Keystones and Manifest do."""
    corners = [image.getpixel((4, 15)), image.getpixel((27, 15)), image.getpixel((15, 28))]
    return all(corner[3] > 0 for corner in corners)


def sign(image):
    image = image.convert("RGBA").crop((0, 0, SIZE, SIZE))
    plate = framed(image)
    out = Image.new("RGBA", (SIZE, SIZE), (255, 255, 255, 0))
    for y in range(SIZE):
        for x in range(SIZE):
            r, g, b, a = image.getpixel((x, y))
            if a == 0:
                continue
            if plate:
                if r + g + b < PLATE or math.hypot(x - MIDDLE, y - MIDDLE) >= FRAME:
                    continue
                alpha = 255 if abs(r - INK[0]) + abs(g - INK[1]) + abs(b - INK[2]) < 30 else 200
            else:
                light = (r + g + b) / 3
                alpha = 255 if light > 170 else 200 if light > 120 else 120 if light > 90 else 0
            out.putpixel((x, y), (255, 255, 255, alpha))
    return out


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--sheet")
    args = parser.parse_args()
    OUT.mkdir(parents=True, exist_ok=True)
    signs = {state: sign(Image.open(TEXTURES / sprite / f"{state}.png")) for state, sprite in sorted(icons().items())}
    for state, image in signs.items():
        image.save(OUT / f"{state}.png")
    meta = {
        "version": 1,
        "license": "CC-BY-SA-3.0",
        "copyright": "Taken from the psionic power icons for Wolfgate, directed by Oriana Faeryline and drawn with OpenAI "
                     "Codex and Claude (2026), by Tools/_WG/Psionics/gen_mind_signs.py.",
        "size": {"x": SIZE, "y": SIZE},
        "states": [{"name": state} for state in signs],
    }
    (OUT / "meta.json").write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8")
    if args.sheet:
        columns = 14
        rows = math.ceil(len(signs) / columns)
        sheet = Image.new("RGB", (columns * 36, rows * 36), (12, 14, 24))
        for i, image in enumerate(signs.values()):
            sheet.paste((199, 155, 255), (i % columns * 36 + 2, i // columns * 36 + 2), image)
        sheet.resize((sheet.width * 3, sheet.height * 3), Image.NEAREST).save(args.sheet)
    print(f"{len(signs)} signs")


if __name__ == "__main__":
    main()
