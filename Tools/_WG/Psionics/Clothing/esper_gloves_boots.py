"""Draws the Esper gloves and boots that go with the six wetsuits, one letter to a pixel.

Usage: python esper_gloves_boots.py Resources/Textures/_WG/Psionics/Clothing
"""

import json
import os
import sys

from PIL import Image

# The suits' own colours: graphite O to h, pearl s to P. C1 is the dyed layer, C2 the dyed layer that glows.
PALETTE = dict(O="1b1c2b", D="252538", M="2e2e47", H="41425c", h="535878", s="767e99", w="99a6c1", W="c3cfe4", P="e2eaf6")
C1 = dict(a="646464", b="969696", c="c6c6c6")
C2 = dict(e="e8e8e8", f="fdfdfd")
LAYERS = ((PALETTE, ""), (C1, "-1-c1"), (C2, "-2-c1"))

SUITS = dict(sounding="Sounding suit", current="Current suit", mantle="Esper Mantle", riptide="Riptide suit", nacre="Nacre suit",
             astral="Astral suit")
CREDIT = "Original ASF Esper {} for Aphelion Wolfgate, made to match the {}. Design brief by Kiki, pixels by Claude (Anthropic), 2026."

# In every table: R and L are the front view of the right and left one, E and WE the side views facing east and west,
# F and WF the far hand's edge in those views. Without an L, WE, WF or icon2 the other side is the same, mirrored.
# Gloves. Front: columns 7 to 10 from row 17. Side: the near hand, columns 12 to 15 from row 17.
GLOVES = {
    "sounding": {
        "R": ["WWw", "DMMO", "DeMO", "OMMO", ".OO"],
        "E": ["wWWw", "DMMO", "DMeO", "ODMO", ".OO"],
        "F": "MeO",
        "icon": [
            "...........",
            ".sWWWWs....",
            ".wPWWWw....",
            ".sWWWws....",
            "..HMMDO....",
            ".HHMMMDO...",
            ".HMMMMMDO..",
            "HHMcfcMDDO.",
            "HMHMMMDDMO.",
            "OMHHMMDOMO.",
            ".OMHMDMOO..",
            ".OHMDMDO...",
            ".OHODODO...",
            "..O.O.O....",
        ],
    },
    "current": {
        "R": ["bcb", "HMMO", "cfeb", "OMMO", ".OO"],
        "E": ["bccb", "HMMO", "bfeb", "ODMO", ".OO"],
        "F": "MeO",
        "icon": [
            "...........",
            ".OHHHHO....",
            ".bcffcb....",
            ".OHMMMO....",
            "..HMMDO....",
            ".HHMMMDO...",
            ".HMMMMMDO..",
            "bcffffcbDO.",
            "HMHMMMDDMO.",
            "OMcMcMcOMO.",
            ".OMHMDMOO..",
            ".OHMDMDO...",
            ".OcOcOcO...",
            "..O.O.O....",
        ],
    },
    "mantle": {
        "R": ["WPW", "sWWw", "wecw", "sWWs", ".ss"],
        "L": ["wWW", "DMMO", "DMMO", "OMMO", ".OO"],
        "E": ["wPPW", "sWWw", "wceW", "sWWs", ".ss"],
        "F": "MMO",
        "WE": ["wWWw", "DMMO", "DMMO", "ODMO", ".OO"],
        "WF": "WWs",
        "icon": [
            "...........",
            ".sWWWWs....",
            ".wPPWWw....",
            ".bcffcb....",
            "..WWWws....",
            ".PWWWWws...",
            ".PWWWWWws..",
            "WPWWWWwwws.",
            "WWPWWWwwWs.",
            "sWPPWWwsWs.",
            ".sWPWwWss..",
            ".sPWwWws...",
            ".sWswsws...",
            "..s.s.s....",
        ],
        "icon2": [
            "...........",
            ".sWWWWs....",
            ".wPWWWw....",
            ".OHMMMO....",
            "..HMMDO....",
            ".HHMMMDO...",
            ".HMMMMMDO..",
            "HHMMMMMDDO.",
            "HMHMMMDDMO.",
            "OMHHMMDOMO.",
            ".OMHMDMOO..",
            ".OHMDMDO...",
            ".OHODODO...",
            "..O.O.O....",
        ],
    },
    "riptide": {
        "R": ["bcb", "bebO", "ebeb", "ObcO", ".OO"],
        "E": ["bccb", "bebO", "ebeb", "ObcO", ".OO"],
        "F": "beO",
        "icon": [
            "...........",
            ".abccba....",
            ".bcffcb....",
            ".acbMba....",
            "..cMMbO....",
            ".cbMMMbO...",
            ".cMMbMMbO..",
            "bcMbcbMDbO.",
            "bMbcfcbDbO.",
            "ObHbcbDObO.",
            ".ObHbDMOO..",
            ".ObMbDbO...",
            ".OcObObO...",
            "..O.O.O....",
        ],
    },
    "nacre": {
        "R": ["sHs", "wWWs", "WeWs", "sWcs", ".ss"],
        "E": ["wHHs", "wWWs", "wWeW", "sWws", ".ss"],
        "F": "Wes",
        "icon": [
            "...........",
            ".sWWWWs....",
            ".HMMMMO....",
            ".sWWWws....",
            "..WWWws....",
            ".PWHHWws...",
            ".PWHHWWws..",
            "WPHefeHwws.",
            "WWPHHWwwWs.",
            "sWcPcWcsWs.",
            ".sWPWwWss..",
            ".sPWwWws...",
            ".sWswsws...",
            "..s.s.s....",
        ],
    },
    "astral": {
        "R": ["WPw", "DWwM", "DcwM", "OMeO", ".OO"],
        "E": ["wPWw", "DPwM", "DcwM", "ODeO", ".OO"],
        "F": "MwO",
        "icon": [
            "...........",
            ".sWWWWs....",
            ".wPPWWw....",
            ".bcWWcb....",
            "..HPWDO....",
            ".HHPWMDO...",
            ".HcPWcMDO..",
            "HHcPWcMDDO.",
            "HMHWwMDDMO.",
            "OMHcfMDOMO.",
            ".OMHMDMOO..",
            ".OHMDMDO...",
            ".OHODODO...",
            "..O.O.O....",
        ],
    },
}
# Boots. Front: columns 9 to 14 from row 26. Side: both feet, columns 13 to 19 from row 26.
BOOTS = {
    "sounding": {
        "R": ["..WWWw", "..HMMD", "..HeMD", ".OHMMD", "OwWWHD", "OOOOOO"],
        "E": ["..wWWw.", ".OHMMD.", ".OHeMD.", ".OHMMDO", ".OHHWWWs", ".OOOOOOO"],
        "icon": [
            ".sWWWWs.",
            ".wPWWWw.",
            ".sWWWws.",
            "..HMMDO.",
            "..HMMDO.",
            "..HcMDO.",
            "..HMMDO.",
            "..HMMMDO..",
            "..HHMMMMWs.",
            "..OMMMMWPWs",
            "..DDDDDDsss",
            "..OOOOOOOOO",
        ],
    },
    "current": {
        "R": ["..bcfb", "..HMMD", "..HMMD", ".OcMMD", "ObfccD", "OOOOOO"],
        "E": ["..bccb.", ".OHMMD.", ".OHMMD.", ".OcHMDO", ".ObcffcO", ".OOOOOOO"],
        "icon": [
            ".OHHHHO.",
            ".bcffcb.",
            ".OHMMMO.",
            "..HMMDO.",
            "..HMMDO.",
            "..HMMDO.",
            "..cMMDO.",
            "..HcMMDO..",
            "..HHcMMMMO.",
            "..OMMcffcMO",
            "..DDDDDDDDO",
            "..OOOOOOOOO",
        ],
    },
    "mantle": {
        "R": ["..wWWW", "..HMMD", "..HMMD", ".OHMMD", "OHMMMD", "OOOOOO"],
        "L": ["..bcfb", "..WPWw", "..WWWs", ".sWPWs", "sWPWWs", "OOOOOO"],
        "E": ["..wWWW.", ".OHMMD.", ".OHMMD.", ".OHMMDO", ".OHHMMDO", ".OOOOOOO"],
        "WE": ["..bcfb.", ".sPWWw.", ".sPWWw.", ".sPWWws", ".sPWWWws", ".OOOOOOO"],
        "icon": [
            ".sWWWWs.",
            ".wPPWWw.",
            ".bcffcb.",
            "..WWWws.",
            "..PWWws.",
            "..PWWws.",
            "..PWWws.",
            "..PWWWws..",
            "..PPWWWWws.",
            "..wWWWWPWws",
            "..DDDDDDDDO",
            "..OOOOOOOOO",
        ],
        "icon2": [
            ".sWWWWs.",
            ".wPWWWw.",
            ".OHMMMO.",
            "..HMMDO.",
            "..HMMDO.",
            "..HMMDO.",
            "..HMMDO.",
            "..HMMMDO..",
            "..HHMMMMDO.",
            "..OMMMMMMDO",
            "..DDDDDDDDO",
            "..OOOOOOOOO",
        ],
    },
    "riptide": {
        "R": ["..bccb", "..eMbD", "..beMb", ".OMbeD", "ObcMbD", "OOOOOO"],
        "E": ["..bccb.", ".ObMbD.", ".OebMb.", ".ObebDO", ".OMbeebO", ".OOOOOOO"],
        "icon": [
            ".abccba.",
            ".bcffcb.",
            ".acbMba.",
            "..cMMbO.",
            "..cMbbO.",
            "..bMcMO.",
            "..cbMbO.",
            "..bcMMbO..",
            "..HbcbMMbO.",
            "..OMbcffcbO",
            "..DDDDDDDDO",
            "..OOOOOOOOO",
        ],
    },
    "nacre": {
        "R": ["..HMMH", "..wWWs", "..WeWs", ".sWWws", "sWPWWs", "OOOOOO"],
        "E": ["..HMMH.", ".sWWWs.", ".sWeWs.", ".sWWWws", ".sPWWccs", ".OOOOOOO"],
        "icon": [
            ".sWWWWs.",
            ".HMMMMO.",
            ".sWWWws.",
            "..WWWws.",
            "..PHHws.",
            "..PefHs.",
            "..PHHws.",
            "..PWWWws..",
            "..PPWWWWws.",
            "..wWWWWcfcs",
            "..DDDDDDDDO",
            "..OOOOOOOOO",
        ],
    },
    "astral": {
        "R": ["..wWWs", "..HWwM", "..HPwM", ".MHWwM", "MHbWcM", "OOOOOO"],
        "E": ["..wWWs.", ".MHPwM.", ".MHPwM.", ".MHHWwM", ".MHHbWWf", ".OOOOOOO"],
        "icon": [
            ".sWWWWs.",
            ".wPPWWw.",
            ".bcWWcb.",
            "..HPWMD.",
            "..HPWMD.",
            "..HPWMD.",
            "..HPWMD.",
            "..HPWwMD..",
            "..HHWWwHMD.",
            "..HHbWWcffD",
            "..DDDDDDDDO",
            "..OOOOOOOOO",
        ],
    },
}
# Carried: the pair from the front, then from the side.
GLOVES_HELD = {
    "sounding": ["WW.WW", "HM.HM", "eM.eM", "OO.OO"],
    "current": ["bc.bc", "HM.HM", "cf.cf", "OO.OO"],
    "mantle": ["WW.WW", "PW.HM", "ec.HM", "ss.OO"],
    "riptide": ["bc.bc", "cM.cM", "bc.bc", "OO.OO"],
    "nacre": ["HM.HM", "PW.PW", "We.We", "ss.ss"],
    "astral": ["WW.WW", "HP.HP", "cw.cw", "Oe.Oe"],
}
GLOVES_HELD_SIDE = {
    "sounding": ["WW.", "HM.", "eMO", "OO."],
    "current": ["bc.", "HM.", "cfO", "OO."],
    "mantle": ["WW.", "PWs", "ecs", "ss."],
    "riptide": ["bc.", "cMO", "bcO", "OO."],
    "nacre": ["HM.", "PWs", "Wes", "ss."],
    "astral": ["WW.", "HP.", "cwO", "Oe."],
}
BOOTS_HELD = {
    "sounding": ["WW.WW", "HM.HM", "eM.eM", "HM.HM", "WW.WW", "OO.OO"],
    "current": ["bc.bc", "HM.HM", "HM.HM", "cM.cM", "cf.cf", "OO.OO"],
    "mantle": ["WW.bc", "HM.PW", "HM.PW", "HM.PW", "HM.WW", "OO.OO"],
    "riptide": ["bc.bc", "cM.cM", "bc.bc", "Mb.Mb", "cf.cf", "OO.OO"],
    "nacre": ["HM.HM", "PW.PW", "We.We", "PW.PW", "Wc.Wc", "OO.OO"],
    "astral": ["WW.WW", "HP.HP", "HW.HW", "Hw.Hw", "cf.cf", "OO.OO"],
}
BOOTS_HELD_SIDE = {
    "sounding": ["WW..", "HM..", "eM..", "HM..", "HMWW", "OOOO"],
    "current": ["bc..", "HM..", "HM..", "cM..", "Hcfc", "OOOO"],
    "mantle": ["WW..", "HM..", "HM..", "HM..", "HHMM", "OOOO"],
    "riptide": ["bc..", "cM..", "bc..", "Mb..", "bcfc", "OOOO"],
    "nacre": ["HM..", "PW..", "We..", "PW..", "PWWc", "OOOO"],
    "astral": ["WW..", "HP..", "HW..", "Hw..", "HcWf", "OOOO"],
}


def blank(width, height):
    return [Image.new("RGBA", (width, height)) for _ in LAYERS]


def draw(images, rows, left, top, mirror=None):
    """Puts letters on the layers they belong to. With a mirror, column x goes to mirror - x."""
    for y, row in enumerate(rows, top):
        for x, letter in enumerate(row, left):
            if letter == ".":
                continue
            image, colours = next((i, c) for i, (c, _) in zip(images, LAYERS) if letter in c)
            image.putpixel((x if mirror is None else mirror - x, y), tuple(bytes.fromhex(colours[letter])) + (255,))


def worn(piece, front, side, far=None):
    """The four worn facings in one 64 by 64 sheet: south, north, east, west."""
    sheet = blank(64, 64)
    right, left = piece["R"], piece.get("L", piece["R"])
    x, y = front
    draw(sheet, right, x, y)
    draw(sheet, left, x, y, mirror=30)
    draw(sheet, left, 32 + x, y)
    draw(sheet, right, 32 + x, y, mirror=94)
    x, y = side
    draw(sheet, piece["E"], x, y)
    draw(sheet, piece.get("WE", piece["E"]), 32 + x, y, mirror=95)
    if far:
        x, y = far
        draw(sheet, list(piece["F"]), x, y)
        draw(sheet, list(piece.get("WF", piece["F"])), 32 + x, y, mirror=95)
    return sheet


def icon(piece, first, second, mirror=None):
    sheet = blank(32, 32)
    draw(sheet, piece.get("icon2", piece["icon"]), *second, mirror=mirror)
    draw(sheet, piece["icon"], *first)
    return sheet


def held(front, side):
    """The pair in either hand. A hand's far side view stays empty, as the body hides it."""
    left, right = blank(64, 64), blank(64, 64)
    draw(left, front, 19, 19)
    draw(left, front, 39, 19)
    draw(left, side, 47, 51, mirror=97)
    draw(right, front, 7, 19)
    draw(right, front, 51, 19)
    draw(right, side, 14, 51)
    return {"inhand-left": left, "inhand-right": right}


def save(folder, credit, states):
    os.makedirs(folder, exist_ok=True)
    listed = []
    for name, images in states.items():
        for image, (_, suffix) in zip(images, LAYERS):
            image.save(f"{folder}/{name}{suffix}.png")
            listed.append({"name": name + suffix} | ({"directions": 4} if image.width == 64 else {}))
    meta = {"version": 1, "license": "CC-BY-SA-3.0", "copyright": credit, "size": {"x": 32, "y": 32}, "states": listed}
    with open(f"{folder}/meta.json", "w", newline="\n") as file:
        json.dump(meta, file, indent=2)
        file.write("\n")


def main(out):
    for name, suit in SUITS.items():
        gloves, boots = GLOVES[name], BOOTS[name]
        save(f"{out}/esper_{name}_gloves.rsi", CREDIT.format("gloves", suit), {
            "icon": icon(gloves, (4, 9), (4, 9), mirror=31),
            "equipped-HAND": worn(gloves, (7, 17), (12, 49), far=(20, 50)),
            **held(GLOVES_HELD[name], GLOVES_HELD_SIDE[name]),
        })
        save(f"{out}/esper_{name}_boots.rsi", CREDIT.format("boots", suit), {
            "icon": icon(boots, (5, 12), (11, 7)),
            "equipped-FEET": worn(boots, (9, 26), (12, 58)),
            **held(BOOTS_HELD[name], BOOTS_HELD_SIDE[name]),
        })


if __name__ == "__main__":
    main(sys.argv[1])
