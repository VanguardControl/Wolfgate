"""The isolation chamber's bed parts, cut from Astra's own chamber: the shell round the occupant, the straps and the canopy.

The game draws `open` behind whoever is lying in it, then them, then `shell`, `strap` and `canopy` over them.

python3 Tools/_WG/Psionics/Lab/chamber_bed.py [--preview PNG]
"""
import json
import os
import sys

from PIL import Image

RSI = "Resources/Textures/_WG/Psionics/Equipment/isolation_chamber.rsi"
CREDIT = " Shell, strap and canopy states cut from the open and closed chamber by Claude (Anthropic), 2026."
FRAMES, DELAY = 6, 0.07

# The well the occupant lies in: first and last column of each row.
WELL = {5: (12, 19), 6: (11, 20), 7: (10, 21), 8: (9, 22), 9: (9, 22), 10: (9, 22), 11: (9, 22), 12: (8, 23), 13: (8, 23),
        14: (7, 24), 15: (6, 25), 25: (7, 24), 26: (7, 24), 27: (7, 24), 28: (7, 24), 29: (8, 23), 30: (9, 22),
        31: (10, 21), 32: (11, 20)}
WELL.update({y: (6, 25) for y in range(16, 25)})
STRAPS = (18, 26)


def well(x, y):
    return y in WELL and WELL[y][0] <= x <= WELL[y][1]


def shell(chamber):
    out = chamber.copy()
    for y in WELL:
        for x in range(32):
            if well(x, y):
                out.putpixel((x, y), (0, 0, 0, 0))
    return out


def strap():
    """Two webbing straps with a plain steel catch, sagging a pixel at the edges where they go round the body."""
    out = Image.new("RGBA", (32, 48))
    for top in STRAPS:
        left, right = WELL[top]
        for x in range(left, right + 1):
            drop = 1 if x <= left + 2 or x >= right - 2 else 0
            out.putpixel((x, top + drop), (84, 84, 84, 255))
            out.putpixel((x, top + drop + 1), (53, 53, 53, 255))
        for x, light, dark in ((14, 156, 97), (15, 211, 141), (16, 198, 126), (17, 141, 84)):
            out.putpixel((x, top), (light,) * 3 + (255,))
            out.putpixel((x, top + 1), (dark,) * 3 + (255,))
    return out


def glass(closed, edge):
    """The canopy down to one row: clear where Astra's glass is dark, solid where it catches the light."""
    out = Image.new("RGBA", (32, 48))
    for y in WELL:
        if y > edge:
            continue
        for x in range(WELL[y][0], WELL[y][1] + 1):
            grey = closed.getpixel((x, y))[0]
            lit = grey >= 0x54 or (y < 14 and grey > 0x48)
            tint = (int(grey * 0.9), grey, min(255, int(grey * 1.12)))
            out.putpixel((x, y), tint + ((205,) if lit else (105,)))
    if edge < max(WELL) and edge in WELL:
        for x in range(WELL[edge][0], WELL[edge][1] + 1):
            out.putpixel((x, edge), (198, 198, 198, 255))
            if edge - 1 in WELL and well(x, edge - 1):
                out.putpixel((x, edge - 1), (97, 97, 97, 255))
    return out


def sheet(frames):
    """Frames in the square grid the engine expects."""
    across = 1
    while across * across < len(frames):
        across += 1
    down = -(-len(frames) // across)
    out = Image.new("RGBA", (32 * across, 48 * down))
    for i, frame in enumerate(frames):
        out.paste(frame, (32 * (i % across), 48 * (i // across)))
    return out


def main():
    chamber = Image.open(f"{RSI}/open.png").convert("RGBA")
    closed = Image.open(f"{RSI}/closed.png").convert("RGBA")
    rows = [5 + round((max(WELL) - 5) * (i + 1) / (FRAMES + 1)) for i in range(FRAMES)]
    slide = [glass(closed, row) for row in rows]
    states = {
        "shell": [shell(chamber)],
        "strap": [strap()],
        "canopy": [glass(closed, max(WELL))],
        "canopy-closing": slide,
        "canopy-opening": slide[::-1],
    }

    with open(f"{RSI}/meta.json", encoding="utf-8") as file:
        meta = json.load(file)
    meta["states"] = [state for state in meta["states"] if state["name"] not in states]
    for name, frames in states.items():
        sheet(frames).save(f"{RSI}/{name}.png")
        entry = {"name": name}
        if len(frames) > 1:
            entry["delays"] = [[DELAY] * len(frames)]
        meta["states"].append(entry)
    if CREDIT.strip() not in meta["copyright"]:
        meta["copyright"] += CREDIT
    with open(f"{RSI}/meta.json", "w", encoding="utf-8", newline="\n") as file:
        json.dump(meta, file, indent=2)
        file.write("\n")

    if "--preview" in sys.argv:
        preview(chamber, states, sys.argv[sys.argv.index("--preview") + 1])


def preview(chamber, states, path):
    parts = "Resources/Textures/Mobs/Species/Human/parts.rsi"
    body = Image.new("RGBA", (32, 32))
    for part in ("torso_m", "head_m", "l_arm", "r_arm", "l_hand", "r_hand", "l_leg", "r_leg", "l_foot", "r_foot"):
        body.alpha_composite(Image.open(os.path.join(parts, part + ".png")).convert("RGBA").crop((0, 0, 32, 32)))
    skin = Image.new("RGBA", body.size)
    for y in range(32):
        for x in range(32):
            r, g, b, a = body.getpixel((x, y))
            skin.putpixel((x, y), (int(r * 0.88), int(g * 0.68), int(b * 0.55), a))

    looks = [(False, False, None), (True, False, None), (True, True, None)]
    looks += [(True, True, frame) for frame in states["canopy-closing"]] + [(False, True, "whole")]
    looks.append((True, True, "whole"))
    out = Image.new("RGBA", (40 * len(looks), 56), (58, 58, 68, 255))
    for i, (someone, straps, canopy) in enumerate(looks):
        tile = chamber.copy()
        if someone:
            tile.alpha_composite(skin, (0, 3))
            tile.alpha_composite(states["shell"][0])
        if straps and someone:
            tile.alpha_composite(states["strap"][0])
        if canopy is not None:
            tile.alpha_composite(states["canopy"][0] if canopy == "whole" else canopy)
        out.alpha_composite(tile, (40 * i + 4, 4))
    out.resize((out.width * 4, out.height * 4), 0).save(path)


if __name__ == "__main__":
    main()
