"""Draws the mote that shows where an Esper's thought has hold of something: one for floating items, one for each floating hand.

python Tools/_WG/Psionics/Afloat/draw_mote.py            write Resources/Textures/_WG/Psionics/Afloat/mote.rsi

`-c1` states are white and take the Esper's colour in the game; `-core` states stay white. The hands' motes are drawn over the
fists of a body in all four facings (S, N, E, W), and the game moves them by as much as it moves the item. Needs Pillow.
"""
import json
from pathlib import Path

from PIL import Image

OUT = Path(__file__).resolve().parents[4] / "Resources/Textures/_WG/Psionics/Afloat/mote.rsi"
ITEM = [".####.", "######", "##++##", "##++##", "######", ".####."]
HAND = [".##.", "#++#", "#++#", ".##."]
HAZE, CORE = 90, 170

# The top left pixel of each mote. The far fist from the side is behind the body, so its mote sits where the item's grip is.
RIGHT = [(7, 18), (20, 18), (12, 18), (9, 18)]
LEFT = [(21, 18), (8, 18), (19, 18), (16, 18)]


def mote(grid, places):
    """The tinted picture and the white one, a frame for each place, laid out as an RSI wants them."""
    columns = 2 if len(places) > 1 else 1
    size = (32 * columns, 32 * (len(places) // columns))
    tint, core = Image.new("RGBA", size), Image.new("RGBA", size)
    for i, (left, top) in enumerate(places):
        solid = {(left + x, top + y): mark for y, row in enumerate(grid) for x, mark in enumerate(row) if mark != "."}
        haze = {(x + a, y + b) for x, y in solid for a, b in ((1, 0), (-1, 0), (0, 1), (0, -1))} - set(solid)
        ox, oy = i % columns * 32, i // columns * 32
        for x, y in haze:
            tint.putpixel((ox + x, oy + y), (255, 255, 255, HAZE))
        for (x, y), mark in solid.items():
            tint.putpixel((ox + x, oy + y), (255, 255, 255, 255))
            if mark == "+":
                core.putpixel((ox + x, oy + y), (255, 255, 255, CORE))
    return tint, core


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    states = []
    for name, grid, places in (("mote", ITEM, [(13, 13)]), ("hand-right", HAND, RIGHT), ("hand-left", HAND, LEFT)):
        for part, image in zip(("c1", "core"), mote(grid, places)):
            image.save(OUT / f"{name}-{part}.png")
            states.append({"name": f"{name}-{part}"} | ({"directions": 4} if len(places) > 1 else {}))
    meta = {
        "version": 1,
        "license": "CC-BY-SA-3.0",
        "copyright": "Drawn for Wolfgate by Claude (Anthropic), 2026. No stock pixels.",
        "size": {"x": 32, "y": 32},
        "states": states,
    }
    (OUT / "meta.json").write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
