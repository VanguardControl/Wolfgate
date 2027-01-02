#!/usr/bin/env python3
"""Draws the Angler, the thing Summon calls up out of the Undertow: a deep-sea fish in black hexagon plates, with one eye,
a mouthful of teeth and a lure on a stalk. Kiki chose it from three on 2026-12-24.

    python Tools/_WG/Psionics/gen_angler.py            write Resources/Textures/_WG/Psionics/Echo/angler.rsi
    python Tools/_WG/Psionics/gen_angler.py --sheet p  also write a contact sheet, tinted blue, to the path p

The fish is modelled as distance fields and rendered straight to pixels, so all four facings and every frame agree. "body"
is lit by the room. "glow" is white, for the client to tint in the Esper's colour. Needs Pillow and numpy.
"""
from __future__ import annotations

import argparse
import json
from math import cos, pi, radians, sin, sqrt
from pathlib import Path

import numpy as np
from PIL import Image

REPO = Path(__file__).resolve().parents[3]
OUT = REPO / "Resources/Textures/_WG/Psionics/Echo/angler.rsi"
SIZE = 48
FRAMES = 8
DELAY = 0.16

# The camera: pixels for one unit of the model, where its middle is, and how far it looks down.
SCALE = 13.5
CENTRE = (0.0, 0.24)
PITCH = radians(22)

# South, north, east and west, as an RSI orders them. Then the side fin each leaves out, as from the side the tip of the far one
# only showed as a stray light under the belly, and the pixels it moves over so the whole length of it is in the middle.
FACINGS = ((0.0, 0, 0), (pi, 0, 0), (pi / 2, 1, 2), (-pi / 2, -1, -2))

INK = (6, 7, 11)
SEAM = (8, 9, 14)
GULLET = (3, 3, 6)
LAMP = (26, 31, 44)
SCLERA = (9, 11, 17)
TOOTH = ((140, 152, 172), (206, 218, 232))
PLATES = np.array([(12, 14, 21), (18, 22, 32), (27, 33, 47), (39, 48, 67), (57, 70, 94), (92, 113, 144)])
LIGHT = np.array((-0.45, 0.78, 0.55)) / np.linalg.norm((-0.45, 0.78, 0.55))

EYE = np.array((0.0, 0.27, 0.70))
PLATE = 0.31  # a plate's radius
WRAP = 0.74  # how far the plates wrap round the body


# Distance fields -----------------------------------------------------------------------------------------------------

def length(v):
    return np.sqrt((v * v).sum(-1))


def turn(p, axis, angle):
    """Turns points about one axis: 0 is x, 1 is y, 2 is z."""
    c, s = cos(angle), sin(angle)
    a, b = ((1, 2), (2, 0), (0, 1))[axis]
    q = p.copy()
    q[..., a] = c * p[..., a] - s * p[..., b]
    q[..., b] = s * p[..., a] + c * p[..., b]
    return q


def ellipsoid(p, centre, radii):
    q = (p - np.array(centre)) / np.array(radii)
    k = length(q)
    return k * (k - 1) / np.maximum(length(q / np.array(radii)), 1e-6)


def sphere(p, centre, radius):
    return length(p - np.array(centre)) - radius


def rod(p, start, end, first, last):
    """A round rod that goes from one radius to another."""
    a, b = np.array(start, float), np.array(end, float)
    along = np.clip(((p - a) * (b - a)).sum(-1) / ((b - a) @ (b - a)), 0, 1)
    return length(p - a - along[..., None] * (b - a)) - (first + (last - first) * along)


def merge(a, b, k):
    """Joins two shapes with a soft crease."""
    h = np.clip(0.5 + 0.5 * (b - a) / k, 0, 1)
    return b + (a - b) * h - k * h * (1 - h)


def cut(a, b, k):
    """Takes the second shape out of the first."""
    return -merge(-a, b, k)


def hexes(u, v, radius):
    """Lays a plane with pointed hexagons. Gives each point its cell's middle and how far it is from the edge."""
    wide, high = sqrt(3) * radius, 1.5 * radius
    row = np.round(v / high)
    best = np.full_like(u, np.inf)
    cu, cv = np.zeros_like(u), np.zeros_like(v)
    for dr in (-1, 0, 1):
        shift = np.where(np.mod(row + dr, 2) == 1, wide / 2, 0)
        column = np.round((u - shift) / wide)
        for dc in (-1, 0, 1):
            x, y = (column + dc) * wide + shift, (row + dr) * high
            far = (u - x) ** 2 + (v - y) ** 2
            near = far < best
            best, cu, cv = np.where(near, far, best), np.where(near, x, cu), np.where(near, y, cv)
    du, dv = np.abs(u - cu), np.abs(v - cv)
    return cu, cv, wide / 2 - np.maximum(du, du * 0.5 + dv * sqrt(3) / 2)


# The fish ------------------------------------------------------------------------------------------------------------

def tail_edge(p, sway):
    """How brightly the rim of the tail and of the side fins shows, 0 to 1."""
    tail = np.clip((-swim(p, sway)[..., 2] - 1.55) / 0.18, 0, 1)
    fins = np.clip((np.abs(p[..., 0]) - 1.12) / 0.12, 0, 1)
    return np.maximum(tail, fins) * 0.9


def swim(p, sway):
    """Bends the back of the body from side to side."""
    q = p.copy()
    q[..., 0] -= 0.24 * sway * np.clip(-(p[..., 2] + 0.35), 0, 3) ** 1.3
    return q


def fish(at, without):
    """The fish at a moment of its loop, 0 to 1, as named parts, without one of its side fins. The nearest part owns the pixel."""
    sway, beat = sin(2 * pi * at), sin(2 * pi * at + 0.9)
    lure = (0.10 * sin(2 * pi * at + 0.6), 0.96 + 0.05 * cos(2 * pi * at), 1.22)
    root, crook, tip = (0, 0.55, 0.22), (0.02 * sway, 1.14, 0.36), (0.05 * sway, 1.34, 0.84)

    def hull(p):
        q = swim(p, sway)
        d = ellipsoid(q, (0, 0.05, 0.0), (0.78, 0.70, 0.84))
        d = merge(d, rod(q, (0, 0.02, -0.5), (0, 0.08, -1.30), 0.46, 0.10), 0.25)
        d = merge(d, ellipsoid(q, (0, 0.42, 0.30), (0.42, 0.30, 0.50)), 0.12)
        return cut(d, ellipsoid(q, (0, -0.24, 1.0), (0.80, 0.17, 0.86)), 0.02)

    def gullet(p):
        return ellipsoid(swim(p, sway), (0, -0.20, 0.10), (0.64, 0.40, 0.66))

    def jaw(p):
        q = swim(p, sway)
        return cut(ellipsoid(q, (0, -0.42, 0.26), (0.72, 0.34, 0.78)), -(q[..., 1] + 0.37), 0.03)

    def eye(p):
        return sphere(p, EYE, 0.32)

    def lid(p):
        return cut(sphere(p, (0, 0.30, 0.58), 0.395), sphere(p, (0, 0.22, 0.98), 0.46), 0.02)

    def teeth(p):
        rows = []
        for i in range(-3, 4):
            x, z = sin(i * 0.40) * 0.64, 0.27 + cos(i * 0.40) * 0.64
            rows.append(rod(p, (x, -0.42, z), (x * 0.97, -0.42 + (0.20 if i % 2 else 0.34), z * 0.98), 0.045, 0.012))
        for i in range(-3, 3):
            x, z = sin((i + 0.5) * 0.40) * 0.60, 0.24 + cos((i + 0.5) * 0.40) * 0.62
            rows.append(rod(p, (x, -0.05, z), (x, -0.20, z), 0.035, 0.012))
        return np.minimum.reduce(rows)

    def stalk(p):
        return np.minimum.reduce([rod(p, root, crook, 0.06, 0.05), rod(p, crook, tip, 0.05, 0.045), rod(p, tip, lure, 0.045, 0.04)])

    def lamp(p):
        return sphere(p, lure, 0.15)

    def fins(p):
        rows = []
        for side in {-1, 1} - {without}:
            q = p - np.array([side * 0.70, -0.10, -0.12])
            q = turn(turn(q, 2, side * (0.30 + 0.30 * beat)), 1, side * 0.6)
            rows.append(ellipsoid(q, (side * 0.34, 0, -0.05), (0.46, 0.05, 0.28)))
        q = swim(p, sway)
        rows.append(ellipsoid(q, (0, 0.34, -1.52), (0.05, 0.40, 0.24)))
        rows.append(ellipsoid(q, (0, -0.16, -1.50), (0.05, 0.34, 0.22)))
        rows.append(ellipsoid(q, (0, 0.66, -0.50), (0.045, 0.30, 0.40)))
        return np.minimum.reduce(rows)

    return {"hull": hull, "gullet": gullet, "jaw": jaw, "eye": eye, "lid": lid, "tooth": teeth, "stalk": stalk,
            "lamp": lamp, "fin": fins}, sway


# Drawing -------------------------------------------------------------------------------------------------------------

def march(parts, yaw, shift):
    """Which part each pixel sees, where on the fish that is, and which way its surface faces the camera."""
    shapes = list(parts.values())
    y, x = np.mgrid[0:SIZE, 0:SIZE] + 0.5
    start = np.stack([(x - shift - SIZE / 2) / SCALE + CENTRE[0], (SIZE / 2 - y) / SCALE + CENTRE[1], np.full_like(x, 3.0)], -1)
    far = np.zeros((SIZE, SIZE))
    seen = np.full((SIZE, SIZE), -1)
    going = np.ones((SIZE, SIZE), bool)

    def model(p):
        return turn(turn(p, 0, PITCH), 1, -yaw)

    def distance(p):
        each = np.stack([shape(p) for shape in shapes], 0)
        return each.min(0), each.argmin(0)

    def along(mask):
        p = start[mask].copy()
        p[..., 2] -= far[mask]
        return model(p)

    for _ in range(70):
        if not going.any():
            break
        d, which = distance(along(going))
        where = tuple(np.argwhere(going).T)
        there = d < 0.004
        seen[tuple(axis[there] for axis in where)] = which[there]
        far[where] += np.where(there, 0, np.maximum(d, 0.004) * 0.8)
        going[where] = ~there & (far[where] <= 6.0)

    place, facing = np.zeros((SIZE, SIZE, 3)), np.zeros((SIZE, SIZE, 3))
    hit = seen >= 0
    if hit.any():
        place[hit] = along(hit)
        step = np.eye(3) * 0.01
        slope = np.stack([distance(place[hit] + step[k])[0] - distance(place[hit] - step[k])[0] for k in range(3)], -1)
        slope /= np.maximum(length(slope), 1e-9)[..., None]
        facing[hit] = turn(turn(slope, 1, yaw), 0, -PITCH)
    return seen, place, facing


def paint(names, seen, place, facing, sway):
    """Colours one frame: the body as the room lights it, and what shines by itself."""
    body = np.zeros((SIZE, SIZE, 4), np.uint8)
    glow = np.zeros((SIZE, SIZE, 4), np.uint8)
    lit = np.clip((facing * LIGHT).sum(-1), -1, 1)

    def put(mask, colour):
        body[mask] = np.concatenate([np.broadcast_to(colour, (SIZE, SIZE, 3)), np.full((SIZE, SIZE, 1), 255)], -1)[mask]

    def shine(mask, value, alpha=255):
        value, alpha = np.broadcast_to(value, (SIZE, SIZE)), np.broadcast_to(alpha, (SIZE, SIZE))
        glow[mask] = np.stack([value, value, value, alpha], -1)[mask]

    def level(value, top):
        return np.clip(value.astype(int), 0, top)

    for index, name in enumerate(names):
        mask = seen == index
        if not mask.any():
            continue

        if name in ("hull", "jaw", "lid"):
            u, v = np.arctan2(place[..., 0], place[..., 1] + 0.05) * WRAP, place[..., 2]
            cu, cv, edge = hexes(u, v, PLATE)
            plate = level((lit * 0.74 + np.sin(cu * 37.1 + cv * 17.7) * 0.06 + (0.18 if name == "jaw" else 0.24)) * 5.2, 4)
            seam = edge < 0.040
            if name == "lid":
                put(mask, PLATES[np.maximum(plate + 1, 1)])
            else:
                put(mask, np.where(seam[..., None], np.array(SEAM), PLATES[plate]))
            # The light of the eye leaks along the seams nearest it.
            leak = (np.exp(-(length(place - EYE) / 0.75) ** 2) * 150).astype(int)
            shine(seam & mask & (lit > 0) & (leak > 26) & (name != "lid"), 255, leak)
        elif name == "fin":
            put(mask, PLATES[level((lit * 0.35 + 0.42) * 4.6, 3)])
            rim = tail_edge(place, sway)
            shine(mask & (rim > 0), 235, (rim * 190).astype(int))
        elif name == "stalk":
            put(mask, PLATES[np.clip(((lit * 0.5 + 0.5) * 5).astype(int), 1, 5)])
        elif name == "tooth":
            put(mask, np.where((lit > 0.1)[..., None], np.array(TOOTH[1]), np.array(TOOTH[0])))
        elif name == "gullet":
            put(mask, np.array(GULLET))
        elif name == "lamp":
            put(mask, np.array(LAMP))
            shine(mask, np.where(lit > 0.55, 255, 215))
        elif name == "eye":
            put(mask, np.array(SCLERA))
            way = place - EYE
            way = way / np.maximum(length(way), 1e-6)[..., None]
            ahead = way[..., 2]
            slit = (np.abs(way[..., 0]) < 0.18) & (np.abs(way[..., 1]) < 0.62) & (ahead > 0.3)
            shine(mask & ~slit & (ahead > 0.30), np.where(ahead > 0.80, 255, np.where(ahead > 0.55, 225, 170)))
            shine(mask & ~slit & (ahead <= 0.30) & (ahead > 0.05), 120, 130)
    return body, glow


def nudge(image, dy, dx):
    """The picture moved by a pixel, with nothing coming round the other side."""
    moved = np.zeros_like(image)
    moved[max(dy, 0):SIZE + min(dy, 0), max(dx, 0):SIZE + min(dx, 0)] = \
        image[max(-dy, 0):SIZE + min(-dy, 0), max(-dx, 0):SIZE + min(-dx, 0)]
    return moved


def finish(body, glow):
    """An ink outline round the body, and one soft ring round whatever shines brightest."""
    solid = body[..., 3] > 0
    ring = np.zeros((SIZE, SIZE))
    bright = glow[..., 3] * (glow[..., 3] > 200).astype(float)
    ink = np.zeros_like(solid)
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            straight = abs(dy) + abs(dx) == 1
            if straight:
                ink |= nudge(solid, dy, dx)
            if dy or dx:
                ring = np.maximum(ring, nudge(bright, dy, dx) * (1.0 if straight else 0.55))
    body[ink & ~solid] = INK + (255,)
    soft = (glow[..., 3] < 60) & (ring > 0)
    glow[soft] = np.stack([np.full_like(ring, 255)] * 3 + [ring * 0.42], -1)[soft].astype(np.uint8)
    return body, glow


def draw():
    """Every frame of both states, as an RSI wants them: one row for each facing."""
    sheets = {name: Image.new("RGBA", (SIZE * FRAMES, SIZE * len(FACINGS))) for name in ("body", "glow")}
    for frame in range(FRAMES):
        for row, (yaw, without, shift) in enumerate(FACINGS):
            parts, sway = fish(frame / FRAMES, without)
            for name, pixels in zip(sheets, finish(*paint(parts, *march(parts, yaw, shift), sway))):
                sheets[name].paste(Image.fromarray(pixels, "RGBA"), (frame * SIZE, row * SIZE))
    return sheets


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--sheet", type=Path)
    args = parser.parse_args()

    OUT.mkdir(parents=True, exist_ok=True)
    sheets = draw()
    for old in OUT.glob("*.png"):
        old.unlink()
    for name, image in sheets.items():
        image.save(OUT / f"{name}.png")

    meta = {
        "version": 1,
        "license": "CC-BY-SA-3.0",
        "copyright": "Made for Wolfgate by Tools/_WG/Psionics/gen_angler.py, to Kiki's choice of three",
        "size": {"x": SIZE, "y": SIZE},
        "states": [{"name": name, "directions": len(FACINGS), "delays": [[DELAY] * FRAMES] * len(FACINGS)} for name in sheets],
    }
    (OUT / "meta.json").write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8", newline="\n")

    if args.sheet:
        both = Image.new("RGBA", sheets["body"].size, (70, 74, 84, 255))
        both.alpha_composite(sheets["body"])
        tint = np.array(sheets["glow"], float)
        tint[..., :3] *= np.array((111, 182, 255)) / 255
        both.alpha_composite(Image.fromarray(tint.astype(np.uint8), "RGBA"))
        both.resize((both.width * 3, both.height * 3), Image.NEAREST).save(args.sheet)


if __name__ == "__main__":
    main()
