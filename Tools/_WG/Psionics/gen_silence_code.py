#!/usr/bin/env python3
"""Draws the silence code typeface: every symbol is a hexagon with some of its edges missing.

Writes Resources/Fonts/_WG/Psionics/silence_code.ttf. The symbols sit in the Private Use Area, twice over: a high
form and a low form, which the encoder alternates so a word reads as a strip of honeycomb. The table here must match
Content.Shared/_WG/Psionics/Response/WGSilenceCode.cs.

Needs fontTools (pip install fonttools). With --sheet PATH it also draws every symbol to a PNG, which needs Pillow.
"""
import argparse
import math
import os

from fontTools.fontBuilder import FontBuilder
from fontTools.pens.ttGlyphPen import TTGlyphPen

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
OUT = os.path.join(ROOT, "Resources", "Fonts", "_WG", "Psionics", "silence_code.ttf")

UPM = 1000
RADIUS = 290
STROKE = 62
ADVANCE = 520
SPACE = 430
HIGH_Y = 520
LOW_Y = HIGH_Y - round(RADIUS * math.sqrt(3) / 2)
HIGH_BASE = 0xE000
LOW_BASE = 0xE080

# The order the encoder counts in. One more symbol follows these: the mark for anything it has no shape for.
SYMBOLS = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.,?!-':"
ALL = (0, 1, 2, 3, 4, 5)


def without(*missing):
    return tuple(e for e in ALL if e not in missing)


# Edges are counted from the right-hand corner, anticlockwise: 1 is the top, 4 the bottom.
# Vowels miss one edge, the common consonants two, the rare ones three.
LETTERS = {
    "A": without(0), "E": without(1), "I": without(2), "O": without(3), "U": without(4), "Y": without(5),
    "T": without(0, 1), "N": without(0, 2), "S": without(0, 3), "H": without(0, 4), "R": without(0, 5),
    "D": without(1, 2), "L": without(1, 3), "C": without(1, 4), "M": without(1, 5), "W": without(2, 3),
    "F": without(2, 4), "G": without(2, 5), "P": without(3, 4), "B": without(3, 5), "V": without(4, 5),
    "K": (0, 2, 4), "J": (1, 3, 5), "X": (0, 1, 2), "Q": (2, 3, 4), "Z": (4, 5, 0),
}
# A number is a whole hexagon with spokes from its centre to its corners.
DIGITS = {
    "0": (), "1": (0,), "2": (1,), "3": (2,), "4": (3,), "5": (4,), "6": (5,),
    "7": (0, 3), "8": (1, 4), "9": (2, 5),
}
# A mark is a dot at the centre with a few edges round it.
MARKS = {
    ".": (), ",": (4,), "?": (5, 0, 1), "!": (2, 3, 4), "-": (1, 4), "'": (1,), ":": (0, 3),
}


def corner(cx, cy, radius, k):
    a = math.radians(60 * (k % 6))
    return (cx + radius * math.cos(a), cy + radius * math.sin(a))


def quad(pen, pts):
    """One closed contour, wound clockwise as TrueType fills."""
    area = sum(pts[i][0] * pts[(i + 1) % len(pts)][1] - pts[(i + 1) % len(pts)][0] * pts[i][1] for i in range(len(pts)))
    if area > 0:
        pts = pts[::-1]
    pen.moveTo((round(pts[0][0]), round(pts[0][1])))
    for p in pts[1:]:
        pen.lineTo((round(p[0]), round(p[1])))
    pen.closePath()


def edge(pen, cx, cy, k):
    outer, inner = RADIUS + STROKE / 2, RADIUS - STROKE / 2
    quad(pen, [corner(cx, cy, outer, k), corner(cx, cy, outer, k + 1), corner(cx, cy, inner, k + 1), corner(cx, cy, inner, k)])


def spoke(pen, cx, cy, k):
    a = math.radians(60 * k)
    nx, ny = -math.sin(a) * STROKE / 2, math.cos(a) * STROKE / 2
    x0, y0 = cx + 70 * math.cos(a), cy + 70 * math.sin(a)
    x1, y1 = corner(cx, cy, RADIUS - STROKE / 2 + 2, k)
    quad(pen, [(x0 + nx, y0 + ny), (x1 + nx, y1 + ny), (x1 - nx, y1 - ny), (x0 - nx, y0 - ny)])


def dot(pen, cx, cy, radius):
    quad(pen, [corner(cx, cy, radius, k) for k in range(6)])


def draw(pen, symbol, cy):
    cx = ADVANCE / 2
    if symbol in LETTERS:
        for k in LETTERS[symbol]:
            edge(pen, cx, cy, k)
    elif symbol in DIGITS:
        for k in ALL:
            edge(pen, cx, cy, k)
        for k in DIGITS[symbol]:
            spoke(pen, cx, cy, k)
    elif symbol in MARKS:
        dot(pen, cx, cy, 80)
        for k in MARKS[symbol]:
            edge(pen, cx, cy, k)
    else:
        dot(pen, cx, cy, 46)


def build():
    names = [".notdef", "space"]
    glyphs = {}
    cmap = {0x20: "space", 0xA0: "space"}
    advances = {".notdef": (ADVANCE, 0), "space": (SPACE, 0)}
    for name in names:
        glyphs[name] = TTGlyphPen(None).glyph()

    for i, symbol in enumerate(list(SYMBOLS) + [None]):
        for base, cy, form in ((HIGH_BASE, HIGH_Y, "high"), (LOW_BASE, LOW_Y, "low")):
            name = f"s{i:02d}.{form}"
            pen = TTGlyphPen(None)
            draw(pen, symbol, cy)
            glyphs[name] = pen.glyph()
            names.append(name)
            cmap[base + i] = name
            advances[name] = (ADVANCE, 0)

    fb = FontBuilder(UPM, isTTF=True)
    fb.setupGlyphOrder(names)
    fb.setupCharacterMap(cmap)
    fb.setupGlyf(glyphs)
    metrics = {}
    glyf = fb.font["glyf"]
    for name in names:
        glyph = glyf[name]
        metrics[name] = (advances[name][0], getattr(glyph, "xMin", 0) if glyph.numberOfContours else 0)
    fb.setupHorizontalMetrics(metrics)
    fb.setupHorizontalHeader(ascent=860, descent=-80)
    fb.setupNameTable({
        "familyName": "Wolfgate Silence Code",
        "styleName": "Regular",
        "copyright": "Made for Wolfgate by Tools/_WG/Psionics/gen_silence_code.py. CC-BY-SA-3.0.",
        "licenseDescription": "CC-BY-SA-3.0",
    })
    fb.setupOS2(sTypoAscender=860, sTypoDescender=-80, usWinAscent=860, usWinDescent=80)
    fb.setupPost()
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    fb.save(OUT)
    return len(names)


def sheet(path):
    from PIL import Image, ImageDraw, ImageFont

    font = ImageFont.truetype(OUT, 40)
    small = ImageFont.load_default()
    image = Image.new("RGB", (940, 330), (9, 13, 20))
    d = ImageDraw.Draw(image)
    for i, symbol in enumerate(list(SYMBOLS) + ["?"]):
        x, y = 16 + (i % 22) * 42, 14 + (i // 22) * 86
        d.text((x, y), chr((HIGH_BASE if i % 2 == 0 else LOW_BASE) + i), font=font, fill=(111, 182, 255))
        d.text((x + 6, y + 62), symbol if i < len(SYMBOLS) else "*", font=small, fill=(120, 140, 160))

    def encode(text):
        out, n = [], 0
        for ch in text.upper():
            if ch == " ":
                out.append(" ")
                n = 0
                continue
            i = SYMBOLS.find(ch)
            if i < 0:
                i = len(SYMBOLS)
            out.append(chr((HIGH_BASE if n % 2 == 0 else LOW_BASE) + i))
            n += 1
        return "".join(out)

    d.text((16, 200), encode("Too loud.. be silent."), font=font, fill=(207, 230, 255))
    d.text((16, 262), encode("The anchors are failing"), font=font, fill=(111, 182, 255))
    image.save(path)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--sheet", help="also draw every symbol to this PNG")
    args = parser.parse_args()
    count = build()
    print(f"wrote {os.path.relpath(OUT, ROOT)} with {count} glyphs")
    if args.sheet:
        sheet(args.sheet)
        print(f"wrote {args.sheet}")
