"""Draws the tidy magnet sprites: the wall unit and the hull unit, each with off, on, idle, working and full states.

    python Tools/_WG/TidyMagnet/tidy_magnet_sprites.py

Needs Pillow. Old era machines (ivory and olive housings, a recessed screen, copper coils) in the ore magnet's shapes.
The screen shows a dot when idle, chevrons when working and a crossed box when full, so colour is never the only sign.
"""
import json
from pathlib import Path

from PIL import Image

OUT = Path(__file__).resolve().parents[3] / "Resources/Textures/_WG/TidyMagnet"

LINE = "#1d1524"
IVORY = ("#e2d7ba", "#c4b796", "#978a6c")
OLIVE = ("#8b8a5c", "#6c6b46", "#4d4c33")
STEEL = ("#c3c9d1", "#8d95a3", "#5b6273")
COPPER = ("#b8622f", "#8a4524", "#5f2f1b")
HOT = ("#f79a55", "#d97637", "#a8522a")
SCREEN = "#17211c"
DARK = "#35313a"
GREEN = "#5fe07a"
CYAN = "#8fdcff"
RED = "#ff6a4d"
AMBER = "#e8a33a"


def blank():
    return Image.new("RGBA", (32, 32))


def rect(img, x0, y0, x1, y1, color):
    """Fills a rectangle, both corners included."""
    img.paste(Image.new("RGBA", (x1 - x0 + 1, y1 - y0 + 1), color), (x0, y0))


def box(img, x0, y0, x1, y1, shades):
    """An outlined housing, lit from the top left."""
    rect(img, x0 + 1, y0, x1 - 1, y1, LINE)
    rect(img, x0, y0 + 1, x1, y1 - 1, LINE)
    rect(img, x0 + 1, y0 + 1, x1 - 1, y1 - 1, shades[1])
    rect(img, x0 + 1, y0 + 1, x1 - 1, y0 + 1, shades[0])
    rect(img, x0 + 1, y0 + 1, x0 + 1, y1 - 2, shades[0])
    rect(img, x0 + 1, y1 - 1, x1 - 1, y1 - 1, shades[2])


def coil(img, x0, y0, x1, y1, shades):
    """A wound copper coil: rows of light and dark wire."""
    for y in range(y0, y1 + 1):
        rect(img, x0, y, x1, y, shades[(y - y0) % 2])
        rect(img, x1, y, x1, y, shades[2])


def screen(img, x, y):
    rect(img, x, y, x + 8, y + 6, LINE)
    rect(img, x + 1, y + 1, x + 7, y + 5, SCREEN)


def wall(on):
    """A box on the wall with a horseshoe magnet hanging under it, poles down to the floor."""
    img = blank()
    # Conduit bracket the newer unit was bolted to.
    rect(img, 14, 5, 17, 8, LINE)
    rect(img, 15, 5, 16, 8, STEEL[2])
    box(img, 5, 8, 26, 20, IVORY)
    screen(img, 7, 10)
    # Label strip and two switches beside the screen.
    rect(img, 18, 11, 24, 12, OLIVE[1])
    rect(img, 18, 11, 24, 11, OLIVE[0])
    rect(img, 18, 15, 19, 17, DARK)
    rect(img, 18, 15, 19, 15, STEEL[0])
    rect(img, 22, 15, 23, 17, DARK)
    rect(img, 22, 17, 23, 17, STEEL[0])
    # A patch where the paint was made good.
    rect(img, 7, 18, 10, 18, IVORY[2])
    for x in (8, 19):
        rect(img, x - 1, 20, x + 5, 27, LINE)
        coil(img, x, 21, x + 4, 23, HOT if on else COPPER)
        rect(img, x, 24, x + 4, 26, STEEL[1])
        rect(img, x, 24, x + 4, 24, STEEL[0])
        rect(img, x + 4, 25, x + 4, 26, STEEL[2])
    return img


def hull(on):
    """A squat floor machine with two tall poles, its base striped for the deck."""
    img = blank()
    for x in (6, 20):
        rect(img, x - 1, 2, x + 6, 15, LINE)
        rect(img, x, 3, x + 5, 5, STEEL[1])
        rect(img, x, 3, x + 5, 3, STEEL[0])
        rect(img, x + 5, 4, x + 5, 5, STEEL[2])
        coil(img, x, 6, x + 5, 13, HOT if on else COPPER)
    box(img, 2, 13, 29, 27, OLIVE)
    # Ivory front panel, newer than the body and slightly proud of it.
    box(img, 4, 15, 27, 25, IVORY)
    screen(img, 6, 17)
    for y in (18, 20, 22):
        rect(img, 18, y, 24, y, DARK)
    rect(img, 25, 17, 25, 17, STEEL[2])
    rect(img, 25, 23, 25, 23, STEEL[2])
    rect(img, 2, 27, 29, 30, LINE)
    for x in range(3, 29):
        for y in (28, 29):
            rect(img, x, y, x, y, AMBER if (x + y) % 6 < 3 else DARK)
    return img


def idle(x, y):
    img = blank()
    rect(img, x + 3, y + 2, x + 5, y + 4, GREEN)
    return [img]


def working(x, y, poles):
    """Chevrons running up the screen and a field flickering at the poles."""
    frames = []
    for step in range(4):
        img = blank()
        for row in range(5):
            if (row + step) % 4 == 0:
                rect(img, x + 4, y + 1 + row, x + 4, y + 1 + row, CYAN)
            elif (row + step) % 4 == 1:
                rect(img, x + 3, y + 1 + row, x + 3, y + 1 + row, CYAN)
                rect(img, x + 5, y + 1 + row, x + 5, y + 1 + row, CYAN)
        for index, (px, py) in enumerate(poles):
            shift = (step + index) % 4
            rect(img, px + shift, py, px + shift + 1, py, CYAN)
            rect(img, px + 3 - shift, py + (1 if py > 16 else -1), px + 3 - shift, py + (1 if py > 16 else -1), "#ffffff")
        frames.append(img)
    return frames


def full(x, y):
    """A crossed box that blinks."""
    img = blank()
    for i in range(5):
        rect(img, x + 2 + i, y + 1 + i, x + 2 + i, y + 1 + i, RED)
        rect(img, x + 6 - i, y + 1 + i, x + 6 - i, y + 1 + i, RED)
    return [img, blank()]


def write(name, states):
    folder = OUT / f"{name}.rsi"
    folder.mkdir(parents=True, exist_ok=True)
    meta = []
    for state, frames, delay in states:
        columns = 1 if len(frames) == 1 else 2
        rows = (len(frames) + columns - 1) // columns
        sheet = Image.new("RGBA", (32 * columns, 32 * rows))
        for index, frame in enumerate(frames):
            sheet.paste(frame, (32 * (index % columns), 32 * (index // columns)))
        sheet.save(folder / f"{state}.png")
        entry = {"name": state}
        if len(frames) > 1:
            entry["delays"] = [[delay] * len(frames)]
        meta.append(entry)

    (folder / "meta.json").write_text(json.dumps({
        "version": 1,
        "license": "CC-BY-SA-3.0",
        "copyright": "Drawn for Wolfgate (TidyMagnet) by Tools/_WG/TidyMagnet/tidy_magnet_sprites.py",
        "size": {"x": 32, "y": 32},
        "states": meta,
    }, indent=2) + "\n", encoding="utf-8", newline="\n")


def main():
    write("wall", [
        ("off", [wall(False)], 0),
        ("on", [wall(True)], 0),
        ("idle", idle(7, 10), 0),
        ("working", working(7, 10, [(8, 28), (19, 28)]), 0.12),
        ("full", full(7, 10), 0.5),
    ])
    write("hull", [
        ("off", [hull(False)], 0),
        ("on", [hull(True)], 0),
        ("idle", idle(6, 17), 0),
        ("working", working(6, 17, [(7, 1), (21, 1)]), 0.12),
        ("full", full(6, 17), 0.5),
    ])


if __name__ == "__main__":
    main()
