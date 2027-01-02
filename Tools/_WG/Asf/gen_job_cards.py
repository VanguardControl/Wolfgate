"""Draws the ASF role and job icons, the matching ID card symbols and the Concord PDA trim.

Run from the repository root with Pillow installed: python Tools/_WG/Asf/gen_job_cards.py
It only adds or redraws the states listed here; the four original icons are left alone.
"""
import json
from pathlib import Path

from PIL import Image

ROOT = Path("Resources/Textures/_WG/Asf")
ICONS = ROOT / "Interface/job_icons.rsi"
CARDS = ROOT / "Objects/Misc/id_cards.rsi"
PDAS = ROOT / "Objects/Devices/pda.rsi"

DARK = (0x4A, 0x2F, 0x73, 255)
PURPLE = (0x7B, 0x52, 0xB8, 255)
WHITE = (255, 255, 255, 255)
PAPER = (0xF2, 0xEE, 0xFB, 255)

# What the other letters in a glyph draw, on icon and card alike: Rescue's fire axe has a red head, a steel edge and a
# pale handle.
COLOURS = {
    "t": (0xBC, 0xC4, 0xD0, 255), "u": (0x93, 0x9D, 0xAF, 255),
    "r": (0xE0, 0x3A, 0x3A, 255), "s": (0xB0, 0x24, 0x3A, 255), "o": (0xC9, 0xBF, 0xE0, 255),
}

# State: (6x6 job icon, 5x6 ID card symbol). Roles have no card of their own.
GLYPHS = {
    # Roles
    "Concord": ("..##..|.#..#.|#....#|#....#|.#..#.|..##..", None),
    "Pathfinders": ("..##..|..##..|.####.|.####.|##..##|#....#", None),
    "Stewards": ("..##..|.####.|######|.#..#.|.#..#.|.####.", None),
    # Concord
    "WatchOfficer": (".####.|#....#|#.##.#|#.##.#|#....#|.####.", ".###.|#...#|#.#.#|#.#.#|#...#|.###."),
    "Medic": ("..##..|..##..|######|######|..##..|..##..", "..#..|..#..|#####|#####|..#..|..#.."),
    "Handler": ("#....#|#....#|######|######|#....#|#....#", "#...#|#...#|#####|#####|#...#|#...#"),
    # Pathfinders
    "Surveyor": ("..##..|.#..#.|#.##.#|#.##.#|.#..#.|..##..", "..#..|.#.#.|#.#.#|#.#.#|.#.#.|..#.."),
    "Pilot": ("#....#|##..##|######|######|.####.|..##..", "#...#|##.##|#####|#####|.###.|..#.."),
    # Stewards
    "Engineer": ("#..#..|#..#..|.###..|..###.|...###|....##", "#.#..|#.#..|.##..|..##.|...##|....#"),
    "Quartermaster": ("######|#.##.#|#.##.#|#....#|#....#|######", "#####|#.#.#|#.#.#|#...#|#...#|#####"),
    "Cook": (".####.|######|######|.####.|.#..#.|.####.", ".###.|#####|#####|.###.|.#.#.|.###."),
    # Wardens
    "Escort": ("..##..|.####.|##..##|..##..|.####.|##..##", "..#..|.###.|##.##|..#..|.###.|##.##"),
    "Rescue": ("...o..|trrorr|ursos.|...o..|...o..|...o..", "..o..|trorr|usos.|..o..|..o..|..o.."),
}


def icon(glyph):
    image = Image.new("RGBA", (8, 8), DARK)
    for corner in ((0, 0), (7, 0), (0, 7), (7, 7)):
        image.putpixel(corner, (0, 0, 0, 0))
    for y, row in enumerate(glyph.split("|")):
        for x, cell in enumerate(row):
            image.putpixel((x + 1, y + 1), COLOURS.get(cell, WHITE if cell == "#" else PURPLE))
    return image


def card(glyph):
    # The frame and signature bar are the Colonist card's; only the 5x6 window changes.
    image = Image.open(CARDS / "idasfcolonist.png").convert("RGBA")
    for y, row in enumerate(glyph.split("|")):
        for x, cell in enumerate(row):
            image.putpixel((x + 10, y + 11), COLOURS.get(cell, PAPER if cell == "#" else PURPLE))
    return image


def concord_pda():
    """The plain ASF PDA with a white band across its middle, on both edges."""
    image = Image.open(PDAS / "pda-colonist.png").convert("RGBA")
    band = {(0xB4, 0x9B, 0xE0): PAPER, (0x9A, 0x7D, 0xD0): PAPER, DARK[:3]: PURPLE}
    left, top, right, bottom = image.getbbox()
    middle = (top + bottom) // 2
    for y in range(middle - 3, middle + 3):
        for x in (*range(left, left + 5), *range(right - 5, right)):
            pixel = image.getpixel((x, y))
            if pixel[3] and pixel[:3] in band:
                image.putpixel((x, y), band[pixel[:3]])
    return image


def add_state(rsi, name, image):
    image.save(rsi / f"{name}.png")
    path = rsi / "meta.json"
    meta = json.loads(path.read_text(encoding="utf-8"))
    if all(state["name"] != name for state in meta["states"]):
        meta["states"].append({"name": name})
        path.write_text(json.dumps(meta, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")


def main():
    for name, (icon_glyph, card_glyph) in GLYPHS.items():
        add_state(ICONS, name, icon(icon_glyph))
        if card_glyph:
            add_state(CARDS, f"idasf{name.lower()}", card(card_glyph))
    add_state(PDAS, "pda-concord", concord_pda())


if __name__ == "__main__":
    main()
