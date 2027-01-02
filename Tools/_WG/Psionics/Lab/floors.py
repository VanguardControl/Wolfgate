"""Draws the Esper lab's floors, the marks people left on them and the sensor cells that burn out and get mended.

Astra's R6 tiles, relit: light falls from above, so nothing is lit from one side. A plate has one bright pixel along its
near edge, and a groove is dark with its near lip catching the light. The sensor floor's grooves lie exactly under the
masks in Floor/response.rsi, so the light sits in them. The tiles and marks are part of the ASF's room kit; the cells and
the gold are the living floor's. Run from the repository root.
"""

import json
import math
import random
from pathlib import Path

from PIL import Image

LAB = Path("Resources/Textures/_WG/Psionics/Lab")
KIT = Path("Resources/Textures/_WG/Asf/Lab")
CREDIT = "Original Esper lab art for Kiki and Wolfgate, made with Claude (2026)."

# Ceramic
SEAM, SIDE, CLAY, LIP = "646c7a", "909aa5", "a9b1bb", "cdd4d7"
NICK = "9aa3ae"
# Sensor glass and grate
GROOVE, DEEP, GLASS, BASE, SHEEN = "272d39", "303644", "38414d", "3f4855", "535d69"
# Field trim
PLUM_DARK, PLUM, PLUM_LIGHT, GOLD, GOLD_LIGHT = "4c3e63", "705292", "9466b6", "c8a366", "e1c58f"


def rgba(code, alpha=255):
    return (int(code[0:2], 16), int(code[2:4], 16), int(code[4:6], 16), alpha)


def blank():
    return Image.new("RGBA", (32, 32), (0, 0, 0, 0))


def box(im, x0, y0, x1, y1, code):
    for y in range(y0, y1 + 1):
        for x in range(x0, x1 + 1):
            im.putpixel((x, y), rgba(code))


def hexagon():
    """The groove of one cell, as the light masks have it: the outline and the four conduits to the tile's edges."""
    left = [8, 8, 7, 7, 6, 6, 5, 5, 4, 4]
    line = {(x, y) for y in (5, 26) for x in range(9, 23)}
    for i, x in enumerate(left):
        for y in (6 + i, 25 - i):
            line |= {(x, y), (31 - x, y)}
    conduits = {(x, y) for x in (15, 16) for y in [*range(0, 5), *range(27, 32)]}
    conduits |= {(x, y) for y in (15, 16) for x in [*range(0, 5), *range(27, 32)]}
    inside = set()
    for y in range(6, 26):
        x = left[y - 6] if y < 16 else left[25 - y]
        inside |= {(i, y) for i in range(x + 1, 31 - x)}
    return line, conduits, inside


LINE, CONDUITS, INSIDE = hexagon()


# Tiles

def ceramic(variant):
    im = blank()
    box(im, 0, 0, 31, 31, CLAY)
    box(im, 0, 0, 31, 0, SEAM)
    box(im, 0, 0, 0, 31, SEAM)
    # The near edge is the only one that catches the light. Corners are rounded the same on both sides.
    box(im, 2, 31, 30, 31, LIP)
    for x, y in ((1, 1), (31, 1), (1, 31), (31, 31)):
        im.putpixel((x, y), rgba(SIDE))
    if variant == 1:
        for x, y in ((8, 20), (9, 20), (22, 9)):
            im.putpixel((x, y), rgba(NICK))
    elif variant == 2:
        for x, y in ((19, 24), (20, 24), (21, 23), (22, 23), (23, 22)):
            im.putpixel((x, y), rgba(NICK))
    elif variant == 3:
        for x in (4, 28):
            for y in (4, 27):
                im.putpixel((x, y), rgba(SIDE))
                im.putpixel((x, y + 1), rgba(LIP))
    return im


def service(variant):
    im = blank()
    box(im, 0, 0, 31, 31, "363e4a")
    box(im, 0, 0, 31, 0, DEEP)
    box(im, 0, 0, 0, 31, DEEP)
    box(im, 1, 31, 31, 31, "46505c")
    # A grate let into the plate: its far edge is in shade and its near lip is lit.
    box(im, 4, 4, 28, 26, GROOVE)
    box(im, 4, 27, 28, 27, SHEEN)
    for y in range(6, 26, 4):
        box(im, 5, y, 27, y + 1, BASE)
        box(im, 5, y + 1, 27, y + 1, "46505c")
    box(im, 15, 5, 17, 26, BASE)
    box(im, 15, 26, 17, 26, "46505c")
    if variant == 1:
        box(im, 6, 29, 8, 29, "46505c")
    elif variant == 2:
        box(im, 24, 29, 26, 29, "46505c")
    elif variant == 3:
        for x in (2, 30):
            im.putpixel((x, 2), rgba(DEEP))
            im.putpixel((x, 29), rgba(DEEP))
    return im


def sensor(variant):
    im = blank()
    box(im, 0, 0, 31, 31, BASE)
    box(im, 0, 0, 31, 0, DEEP)
    box(im, 0, 0, 0, 31, DEEP)
    for at in INSIDE:
        im.putpixel(at, rgba(GLASS))
    grooves = LINE | CONDUITS
    for x, y in grooves:
        im.putpixel((x, y), rgba(GROOVE))
    # Every groove's near lip catches the light.
    for x, y in grooves:
        if (x, y + 1) not in grooves and y < 31:
            im.putpixel((x, y + 1), rgba(SHEEN))
    # The far wall of the well throws a line of shade over the glass.
    for x in range(10, 22):
        im.putpixel((x, 6), rgba(DEEP))
    # The pickup in the middle, a dark ring round a plum lens.
    for x, y in ((15, 13), (16, 13), (14, 14), (17, 14), (13, 15), (18, 15), (13, 16), (18, 16), (14, 17), (17, 17), (15, 18), (16, 18)):
        im.putpixel((x, y), rgba(GROOVE))
    box(im, 15, 15, 16, 16, PLUM_DARK)
    box(im, 15, 19, 16, 19, SHEEN)
    marks = {
        1: ((3, 4), (4, 4), (5, 4)),
        2: ((26, 28), (27, 28), (28, 28)),
        3: ((11, 22), (12, 21), (13, 21), (20, 10)),
    }
    for at in marks.get(variant, ()):
        im.putpixel(at, rgba(SHEEN if variant < 3 else BASE))
    return im


def threshold(variant):
    im = ceramic(variant)
    # Astra's band, edge to edge, with the ceramic's near lip above it.
    box(im, 1, 11, 31, 11, LIP)
    rows = [
        "99999999999999000099999999999999",
        "33893333333392022029333333339833",
        "33893333333342099024333333339833",
        "33893333333320999902333333339833",
        "99999999999909933990999999999999",
        "99999999999999366399999999999999",
    ]
    key = {"9": PLUM_DARK, "3": PLUM, "8": GOLD, "0": CLAY, "2": "bcc4cb", "4": LIP, "6": PLUM_LIGHT}
    box(im, 0, 12, 31, 12, PLUM_DARK)
    for i, row in enumerate(rows):
        for x, k in enumerate(row):
            im.putpixel((x, 13 + i), rgba(key[k]))
    box(im, 0, 19, 31, 19, SEAM)
    return im


def strip(draw):
    out = Image.new("RGBA", (128, 32))
    for i in range(4):
        out.paste(draw(i), (i * 32, 0))
    return out


# What happens to a cell

def cracks():
    """One break, from the lens out to the hexagon, shared by the burnt cell and the mended one."""
    paths = [
        [(16, 15), (18, 12), (18, 9), (20, 6)],
        [(16, 15), (21, 14), (24, 12)],
        [(16, 16), (20, 18), (22, 22), (21, 25)],
        [(15, 16), (14, 20), (11, 22), (10, 25)],
        [(15, 16), (10, 16), (8, 18), (5, 17)],
        [(15, 15), (12, 12), (11, 8), (9, 6)],
        [(21, 14), (22, 17), (20, 18)],
        [(12, 12), (9, 13), (10, 16)],
    ]
    line = []
    for path in paths:
        for (x0, y0), (x1, y1) in zip(path, path[1:]):
            n = max(abs(x1 - x0), abs(y1 - y0))
            for i in range(n + 1):
                at = (round(x0 + (x1 - x0) * i / n), round(y0 + (y1 - y0) * i / n))
                if at not in line:
                    line.append(at)
    return line


def burnt():
    im = blank()
    rng = random.Random(7)
    for x, y in INSIDE:
        im.putpixel((x, y), rgba("22262f"))
    for x, y in LINE:
        im.putpixel((x, y), rgba("1c2029"))
    # The conduits are scorched a little way out, unevenly.
    for x, y in CONDUITS:
        if math.hypot(x - 15.5, y - 15.5) < 13:
            im.putpixel((x, y), rgba("1c2029"))
    for y in range(32):
        for x in range(32):
            far = math.hypot(x - 15.5, y - 15.5)
            if (x, y) not in INSIDE and (x, y) not in LINE and (x, y) not in CONDUITS and far < 13.5 + rng.random() * 2.5:
                im.putpixel((x, y), rgba("303644"))
    crack = set(cracks())
    # Some of the pieces came loose and lie like bits of mirror.
    for piece, code in (([(19, 10), (20, 10), (20, 11), (19, 11), (19, 9), (20, 9), (21, 10)], "8896a0"),
                        ([(12, 18), (12, 19), (13, 18), (13, 19), (11, 19), (12, 20)], "646c7a"),
                        ([(7, 15), (8, 15), (8, 14), (9, 15)], "798391"),
                        ([(18, 20), (19, 20), (19, 21), (20, 21)], "535d69")):
        for at in piece:
            im.putpixel(at, rgba(code))
    for at in crack:
        im.putpixel(at, rgba("12151c"))
    for at in ((21, 9), (13, 17), (19, 19), (9, 14)):
        im.putpixel(at, rgba("cdd4d7"))
    # Ash, blown to the edge of the well.
    for x, y in ((14, 24), (17, 23), (23, 18), (7, 19), (12, 9), (24, 15)):
        im.putpixel((x, y), rgba("46505c"))
    return im


def mended(light):
    """Only the seam, so the floor's own light still shows through the cell. The light is the same seam for the unlit layer."""
    im = blank()
    line = cracks()
    ends = {(16, 15), (15, 16), (16, 16), (15, 15), (21, 14), (12, 12), (20, 18), (10, 16)}
    for x, y in line:
        im.putpixel((x, y), rgba(GOLD_LIGHT if light or (x, y) in ends else GOLD))
    if not light:
        for x, y in line:
            if (x, y + 1) not in line and (x, y + 1) in INSIDE:
                im.putpixel((x, y + 1), rgba(GROOVE))
    return im


# Marks people left

def tape_cross():
    im = blank()
    for i in range(9, 23):
        for x in (i, 31 - i):
            box(im, x - 1, i, x + 1, i, "c8a366")
    for i in range(9, 23):
        for x in (i, 31 - i):
            if i in (12, 17, 21):
                im.putpixel((x, i), rgba("b08d56"))
    box(im, 21, 9, 23, 9, "e1c58f")
    box(im, 8, 22, 10, 22, "e1c58f")
    return im


def scuffs():
    im = blank()
    for x0, y0, n in ((6, 9, 11), (8, 12, 14), (13, 20, 12), (12, 23, 8)):
        for i in range(n):
            if (i * 7 + y0) % 5:
                im.putpixel((x0 + i, y0 + (i * i) // 60), rgba("646c7a", 120))
    return im


def paws():
    im = blank()
    for x, y in ((9, 27), (14, 21), (18, 13), (23, 7)):
        for dx, dy in ((0, 0), (1, 0), (0, 1), (1, 1), (-1, -1), (0, -2), (1, -2), (2, -1)):
            im.putpixel((x + dx, y + dy), rgba("4c5664", 170))
    return im


def tally():
    """Days, scratched into the ceramic in fives. The last bundle isn't finished."""
    im = blank()
    x = 5
    for bundle in (5, 5, 5, 3):
        for i in range(min(bundle, 4)):
            for y in range(12, 19):
                im.putpixel((x + i, y), rgba("798391" if i % 2 == 0 else "909aa5"))
        if bundle == 5:
            for i in range(6):
                im.putpixel((x - 1 + i, 17 - i), rgba("646c7a"))
        x += 6
    return im


def mug_ring():
    im = blank()
    for i in range(64):
        a = i / 64 * math.tau
        if 0.6 < a < 1.3:
            continue
        im.putpixel((round(15.5 + 4.4 * math.cos(a)), round(16 + 4.4 * math.sin(a))), rgba("6b5344", 150))
    im.putpixel((23, 20), rgba("6b5344", 150))
    im.putpixel((24, 21), rgba("6b5344", 110))
    return im


def goldline():
    """A crack in the ceramic, filled with gold."""
    im = blank()
    path = [(1, 9), (6, 11), (9, 10), (14, 14), (15, 18), (20, 20), (24, 26), (25, 30)]
    branch = [(14, 14), (19, 12), (22, 8)]
    for line in (path, branch):
        for (x0, y0), (x1, y1) in zip(line, line[1:]):
            n = max(abs(x1 - x0), abs(y1 - y0))
            for i in range(n + 1):
                x, y = round(x0 + (x1 - x0) * i / n), round(y0 + (y1 - y0) * i / n)
                im.putpixel((x, y), rgba(GOLD_LIGHT if i == 0 else GOLD))
                if im.getpixel((x, y + 1 if y < 31 else y))[3] == 0:
                    im.putpixel((x, y + 1), rgba(SIDE))
    return im


def cut(sides):
    """Where the new ceramic was cut to fit over the old deck: a ragged edge on one side, or on two that meet in a corner.

    What is left is a piece of the plain ceramic tile, so its seams and lit edge carry on from the tiles around it.
    """
    im, plate = blank(), ceramic(0)
    depth = [5, 5, 6, 6, 6, 5, 5, 4, 4, 5, 6, 7, 7, 6, 6, 5, 5, 5, 6, 6, 5, 4, 4, 5, 5, 6, 7, 6, 6, 5, 5, 5]
    left = {(x, y) for x in range(32) for y in range(32)
            if "n" in sides and y <= depth[x] or "s" in sides and 31 - y <= depth[x]
            or "w" in sides and x <= depth[y] or "e" in sides and 31 - x <= depth[y]}
    for x, y in left:
        colour = plate.getpixel((x, y))
        if colour != rgba(SEAM):
            if y < 31 and (x, y + 1) not in left:
                colour = rgba(LIP)
            elif y > 0 and (x, y - 1) not in left:
                colour = rgba(SEAM)
            elif 0 < x and (x - 1, y) not in left or x < 31 and (x + 1, y) not in left:
                colour = rgba(SIDE)
        im.putpixel((x, y), colour)
        if y < 31 and (x, y + 1) not in left:
            # The plate stands above the old deck, so its near face shows.
            im.putpixel((x, y + 1), rgba(SEAM))
    # One bracket to a plate, in the middle, where it hides no seam and two of them never cross.
    for side in sides:
        for i in (15, 16, 17):
            for j in range(1, 10):
                im.putpixel({"n": (i, j), "s": (i, 31 - j), "w": (j, i), "e": (31 - j, i)}[side], rgba("798391"))
        for at in {"n": ((16, 3), (16, 8)), "s": ((16, 28), (16, 23)), "w": ((3, 16), (8, 16)), "e": ((28, 16), (23, 16))}[side]:
            im.putpixel(at, rgba(DEEP))
        x0, x1, y = {"n": (15, 17, 10), "s": (15, 17, 31), "w": (1, 9, 18), "e": (22, 30, 18)}[side]
        if y < 31:
            box(im, x0, y, x1, y, DEEP)
    return im


def old_deck():
    """The stock dirty steel, moved one pixel so its seams lie under the lab's: far and left instead of near and right."""
    stock = Image.open("Resources/Textures/Tiles/steel_dirty.png").convert("RGBA")
    im = blank()
    for x in range(32):
        for y in range(32):
            im.putpixel(((x + 1) % 32, (y + 1) % 32), stock.getpixel((x, y)))
    return im


def rsi(folder, states):
    folder.mkdir(parents=True, exist_ok=True)
    for state, im in states.items():
        im.save(folder / f"{state}.png")
    meta = {"version": 1, "license": "CC-BY-SA-3.0", "copyright": CREDIT, "size": {"x": 32, "y": 32},
            "states": [{"name": s} for s in states]}
    (folder / "meta.json").write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8", newline="\n")


def main():
    tiles = KIT / "Tiles"
    for name, draw in (("ceramic", ceramic), ("service", service), ("sensitive", sensor), ("threshold", threshold)):
        strip(draw).save(tiles / f"{name}.png")
    old_deck().save(tiles / "old_deck.png")
    rsi(LAB / "Floor/cell.rsi", {"burnt": burnt(), "mended": mended(False), "mended-light": mended(True)})
    rsi(LAB / "Floor/marks.rsi", {"gold": goldline()})
    rsi(KIT / "Floor/marks.rsi", {
        "tape": tape_cross(), "scuffs": scuffs(), "paws": paws(), "tally": tally(), "mug": mug_ring(),
        **{f"cut_{sides}": cut(sides) for sides in ("n", "s", "e", "w", "ne", "nw", "se", "sw")},
    })


if __name__ == "__main__":
    main()
