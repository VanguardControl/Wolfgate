"""Draws the lobby title's pixel wordmark: the splash logo's lettering on a 12 px grid, each letter in one colour of
the logo's six-bar spectrum, under Aphelion's near and far bloom.

Run from the repository root:  python Tools/_WG/TitleScreen/wordmark.py
Requires Pillow. Writes Resources/Textures/_WG/TitleScreen/wordmark.png. The lobby draws it at whole-pixel scales only.
"""
import os

from PIL import Image, ImageChops, ImageFilter

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
OUT = os.path.join(ROOT, "Resources", "Textures", "_WG", "TitleScreen", "wordmark.png")

# 12 px caps, 2 px strokes, clipped outer corners, after logo.png's letters. WGWordmarkLetters (client) holds where each
# one sits in the texture, so change both together.
GLYPHS = {
    "W": ["##...##...##"] * 10 + ["############", ".##########."],
    "O": [".########.", "##########"] + ["##......##"] * 8 + ["##########", ".########."],
    "L": ["##......."] * 10 + ["#########", ".########"],
    "F": [".########", "#########"] + ["##......."] * 3 + ["########."] * 2 + ["##......."] * 5,
    "G": [".#########", "##########"] + ["##........"] * 3 + ["##...#####"] * 2 + ["##......##"] * 3
         + ["##########", ".########."],
    "A": [".########.", "##########"] + ["##......##"] * 3 + ["##########"] * 2 + ["##......##"] * 5,
    "T": ["##########"] * 2 + ["....##...."] * 10,
    "E": [".#########", "##########"] + ["##........"] * 3 + ["########.."] * 2 + ["##........"] * 3
         + ["##########", ".#########"],
}
WORD = "WOLFGATE"
CAP = 12
GAP = 2
# Room for the far bloom on every side.
PAD = 4

# The logo's bars, left to right.
SPECTRUM = [(0x56, 0xD4, 0xDC), (0x7B, 0xC8, 0x6F), (0xE5, 0xC2, 0x5B), (0xE0, 0x86, 0x3F), (0xD9, 0x5F, 0x4C),
            (0xC0, 0x6B, 0xB4)]


def letter_colour(index):
    """The spectrum sampled at a letter's place in the word, so every letter is one flat colour."""
    t = index / (len(WORD) - 1) * (len(SPECTRUM) - 1)
    lo = min(int(t), len(SPECTRUM) - 2)
    f = t - lo
    a, b = SPECTRUM[lo], SPECTRUM[lo + 1]
    return tuple(round(a[k] + (b[k] - a[k]) * f) for k in range(3))


def lighten(colour, k):
    return tuple(min(255, int(c + (255 - c) * k)) for c in colour)


def glow(fill, radius, opacity):
    blurred = fill.filter(ImageFilter.GaussianBlur(radius))
    blurred.putalpha(blurred.getchannel("A").point(lambda v: int(v * opacity)))
    return blurred


def main():
    for letter in WORD:
        rows = GLYPHS[letter]
        assert len(rows) == CAP and len({len(r) for r in rows}) == 1, letter

    width = sum(len(GLYPHS[c][0]) for c in WORD) + GAP * (len(WORD) - 1)
    fill = Image.new("RGBA", (width + 2 * PAD, CAP + 2 * PAD), (0, 0, 0, 0))
    x = PAD
    for index, letter in enumerate(WORD):
        colour = letter_colour(index)
        rows = GLYPHS[letter]
        for y, row in enumerate(rows):
            for dx, ch in enumerate(row):
                if ch != "#":
                    continue
                # The top row of each stroke is the lit face of the tube.
                lit = y == 0 or rows[y - 1][dx] != "#"
                fill.putpixel((x + dx, PAD + y), (lighten(colour, 0.35) if lit else colour) + (255,))
        x += len(rows[0]) + GAP

    # Aphelion's title bloom: a wide one at half strength under a tight one, then the letters.
    out = glow(fill, 2.2, 0.5)
    out.alpha_composite(glow(fill, 0.8, 0.56))
    out.alpha_composite(fill)

    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    out.save(OUT)
    print(f"wrote {os.path.relpath(OUT, ROOT)} ({out.width}x{out.height})")


if __name__ == "__main__":
    main()
