#!/usr/bin/env python3
"""Draws the shrine that floats on the Undertow, and the lanterns on the water round it.

    python Tools/_WG/Psionics/gen_shrine_afloat.py            write shrine_afloat.rsi and shrine_mirror.png
    python Tools/_WG/Psionics/gen_shrine_afloat.py --sheet p  also write a contact sheet, enlarged, to the path p

The shrine is a small model, so that it can rock and ride the water and still be pixel art. One frame is drawn for every
tilt and height it can have, and WGPsionicShrineViewSystem picks between them. Needs Pillow and numpy.
"""
from __future__ import annotations

import argparse
import json
import math
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

REPO = Path(__file__).resolve().parents[3]
FOLDER = REPO / "Resources/Textures/_WG/Psionics/Structures"
WIDTH, HEIGHT = 64, 88
SAMPLES = 4

# The tilts in degrees and the heights in pixels there is a frame for: the columns and rows of each sheet.
ROLLS = (-4.5, -3.0, -1.5, 0.0, 1.5, 3.0, 4.5)
RISES = (-2, -1, 0, 1, 2)

# How much of depth and of height the view shows, and where the water's surface crosses the middle of the shrine.
DEPTH, UP = 0.56, 0.86
MIDDLE, WATER = 32.0, 68.0
MIRROR_HEIGHT, MIRROR_WATER = 72, 16.0

BLUE = (111, 182, 255)
WHITE = (226, 240, 255)
VOID = (3, 5, 9)
GLOW = np.array((95.0, 176.0, 255.0))


def shades(*colours):
    return np.array([[int(c[i:i + 2], 16) for i in (0, 2, 4)] for c in colours], float)


RAMPS = {
    "stone": shades("05080e", "0c1420", "162434", "263a4e", "3f5b72", "7596aa"),
    "wood": shades("070a10", "111a26", "1f2c3b", "334556", "536b7d", "8fa9b8"),
    "roof": shades("050a10", "0a151f", "112530", "1b3b46", "2c5860", "5a8f8d"),
    "gold": shades("3a2410", "6b4418", "a56f22", "d79c38", "f3c662", "ffeeb0"),
    "rope": shades("2a2620", "4d4536", "776a50", "a4936c", "cdbd90", "f1e6c0"),
    "white": shades("39434f", "5f6e7d", "8a9baa", "b5c5d1", "dbe7ee", "ffffff"),
    "inner": shades("010208", "03060e", "060c17", "0a1524", "112136", "1d3a55"),
}
SUN = np.array((-0.45, 0.35, 0.82)) / math.sqrt(0.45 ** 2 + 0.35 ** 2 + 0.82 ** 2)

ROOF, EAVE, PEAK = 25.0, 36.0, 53.0
POST = 16.6
# Where the roof was mended: the side of it, how far down and how far along.
PLATES = ((0, 0.56, 0.42), (0, 0.78, 0.29), (0, 0.80, 0.56))


def grain(*values):
    n = math.sin(sum(a * b for a, b in zip(values, (12.9898, 78.233, 37.719)))) * 43758.5453
    return n - math.floor(n)


def hexagon(radius, z):
    return [(radius * math.cos(math.radians(60 * k)), radius * math.sin(math.radians(60 * k)), z) for k in range(6)]


class Model:
    """Faces, each with what it is made of and a note on how it is lit. X runs right, y towards the viewer and z up."""

    def __init__(self):
        self.faces = []

    def triangle(self, a, b, c, made, note=None, nearer=0.0):
        self.faces.append((np.array(a, float), np.array(b, float), np.array(c, float), made, note, nearer))

    def quad(self, a, b, c, d, made, note=None, nearer=0.0):
        self.triangle(a, b, c, made, note, nearer)
        self.triangle(a, c, d, made, note, nearer)

    def slab(self, low, high, z0, z1, made, top=None):
        a, b = hexagon(low, z0), hexagon(high, z1)
        for k in range(6):
            n = (k + 1) % 6
            self.quad(a[k], a[n], b[n], b[k], made)
            self.triangle((0, 0, z1), b[k], b[n], top or made)

    def box(self, x, y, z0, z1, half, made):
        corners = [(x - half, y - half), (x + half, y - half), (x + half, y + half), (x - half, y + half)]
        for i in range(4):
            a, b = corners[i], corners[(i + 1) % 4]
            self.quad((*a, z0), (*b, z0), (*b, z1), (*a, z1), made)
        self.quad(*[(*c, z1) for c in corners], made)

    def strand(self, points, half, nearer):
        for i in range(len(points) - 1):
            a, b, up = points[i], points[i + 1], np.array((0, 0, half))
            self.quad(a - up, b - up, b + up, a + up, "rope", ("twist", i % 3), nearer)


def roof_point(down, along):
    """A point of the roof: down it from 0 at the peak to 1 at the eaves, and along it in sixths of a turn."""
    k = math.floor(along)
    part = along - k
    unit = hexagon(1, 0)
    a, b = unit[k % 6], unit[(k + 1) % 6]
    corner = abs(part - 0.5) * 2
    # The eaves draw in a little between the corners, and the corners lift.
    radius = ROOF * down * (1 - 0.05 * (1 - corner) * down)
    z = EAVE + (PEAK - EAVE) * (1 - down) ** 1.75 + 3.6 * down ** 5 * corner ** 3
    return (a[0] + (b[0] - a[0]) * part) * radius, (a[1] + (b[1] - a[1]) * part) * radius, z


def add_base(model):
    model.slab(21.5, 23.0, -6.0, 1.6, "stone")
    model.slab(23.0, 22.2, 1.6, 2.6, "wood")
    model.slab(19.2, 18.8, 2.6, 5.0, "wood", "inner")
    # The line it rides on goes down on the left.
    a, b = np.array((-20.5, 8.0, 3.4)), np.array((-27.5, 13.0, -3.0))
    model.strand([a + (b - a) * i / 10 - np.array((0, 0, 1.2 * math.sin(math.pi * i / 10))) for i in range(11)], 0.8, 1.0)


def add_posts(model, front):
    for k, (x, y, _) in enumerate(hexagon(POST, 0)):
        if (y > 1) != front:
            continue

        model.box(x, y, 5.0, 37.0, 1.35, "wood")
        model.box(x, y, 5.0, 6.6, 2.1, "stone")
        if k == 1:
            model.box(x, y, 10.2, 11.1, 1.7, "gold")


def add_roof(model):
    down, along = 9, 8
    for k in range(6):
        for j in range(along):
            a, b = k + j / along, k + (j + 1) / along
            for i in range(down):
                corners = roof_point(i / down, a), roof_point((i + 1) / down, a), roof_point((i + 1) / down, b), roof_point(i / down, b)
                model.quad(*corners, "roof", ("slate", k, i, j, down))

            # The eaves have a thickness, and an underside.
            p, q = roof_point(1, a), roof_point(1, b)
            under = [(c[0] * 0.985, c[1] * 0.985, c[2] - 2.0) for c in (p, q)]
            model.quad(p, q, under[1], under[0], "wood", ("lift", 0.05))
            model.triangle(under[0], under[1], (0, 0, EAVE + 2), "inner")

        side = np.array((-math.sin(math.radians(60 * k)), math.cos(math.radians(60 * k)), 0)) * 0.95
        ridge = [np.array(roof_point(0.06 + 0.94 * i / 18, k)) + np.array((0, 0, 1.1)) for i in range(19)]
        for p, q in zip(ridge, ridge[1:]):
            model.quad(p - side, q - side, q + side, p + side, "wood", ("lift", 0.12), 0.4)

    for z0, z1, low, high, made in ((-1.5, 1, 3.4, 2.6, "wood"), (1, 2, 1.4, 1.4, "gold"), (2, 3.8, 1.6, 2.7, "gold"),
                                    (3.8, 6.2, 2.7, 1.2, "gold"), (6.2, 8.4, 1.0, 0.3, "gold")):
        model.slab(low, high, PEAK + z0, PEAK + z1, made)


def add_rope(model):
    """An old cable hung under the eaves like a rope, with a tag for everybody who came before."""
    corners = [np.array(c) for c in hexagon(POST + 2.4, 32.6)]
    for a, b, sag, tags in ((corners[0], corners[1], 2.4, (0.26, 0.5, 0.74)), (corners[1], corners[2], 2.0, (0.17, 0.83)),
                            (corners[2], corners[3], 2.4, (0.26, 0.5, 0.74))):
        def at(f):
            return a + (b - a) * f - np.array((0, 0, sag * 4 * f * (1 - f)))

        model.strand([at(i / 26) for i in range(27)], 1.3, 1.2)
        for f in tags:
            top, half = at(f) - np.array((0, 0, 1.0)), (b - a) / np.linalg.norm(b - a)
            drop = np.array((0, 0, 4.6 if f == 0.5 else 3.6))
            model.quad(top - half, top + half, top + half - drop, top - half - drop, "white", ("flat", 0.92), 1.6)


def plates(points):
    """How near points of the roof are to a plate: under 1 is plate, a little over it the gold it was set in."""
    best = np.full(points.shape[:-1], 9.0)
    second = best.copy()
    for k, down, along in PLATES:
        centre = np.array(roof_point(down, k + along))
        u = np.array(roof_point(down, k + along + 0.02)) - centre
        v = np.array(roof_point(down + 0.02, k + along)) - centre
        away = points - centre
        x, y = np.abs(away @ (u / np.linalg.norm(u))), np.abs(away @ (v / np.linalg.norm(v)))
        distance = np.maximum(x * 0.866 + y * 0.5, y) / 2.75
        second = np.minimum(second, np.maximum(best, distance))
        best = np.minimum(best, distance)

    return np.where(second - best < 0.42, np.maximum(best, 1.1), best)


def shade(made, note, normal, middle, rise):
    """The flat colour of a face, lit from above and to the left and by what stands inside."""
    lit = 0.30 + 0.62 * max(0.0, normal @ SUN)
    kind = note[0] if note else None
    if kind == "slate":
        _, k, i, j, down = note
        lit += 0.12 * (1 - (i + 0.5) / down) - (0.20 if i % 3 == 2 else 0) + 0.16 * (grain(k, i // 3, j // 2) - 0.5)
    elif kind == "lift":
        lit += note[1]
    elif kind == "twist":
        lit = (0.80, 0.58, 0.36)[note[1]]
    elif kind == "flat":
        lit = note[1]

    ramp = RAMPS[made]
    level = min(max(lit, 0.0), 1.0) * (len(ramp) - 1)
    step = min(int(level), len(ramp) - 2)
    towards = np.array((0, 4, 14.0 + rise)) - middle
    away = np.linalg.norm(towards)
    inside = max(0.0, normal @ (towards / max(away, 0.1))) * min(1.0, 170.0 / (away * away + 40))
    return ramp[step] + (ramp[step + 1] - ramp[step]) * (level - step) + GLOW * inside * 0.30


def draw(model, roll=0.0, rise=0.0, mirror=False):
    """One frame. What is under the water is cut away; mirrored, it is what the water shows of all that stands above it."""
    tall, water = (MIRROR_HEIGHT, MIRROR_WATER) if mirror else (HEIGHT, WATER)
    w, h = WIDTH * SAMPLES, tall * SAMPLES
    nearest = np.full((h, w), -1e9)
    colours = np.zeros((h, w, 3))
    hit = np.zeros((h, w), bool)
    c, s = math.cos(math.radians(roll)), math.sin(math.radians(roll))
    facing = np.array((0, UP, -DEPTH if mirror else DEPTH))
    flip = -1 if mirror else 1
    for a, b, d, made, note, nearer in model.faces:
        corners = [np.array((p[0] * c + p[2] * s, p[1], p[2] * c - p[0] * s + rise)) for p in (a, b, d)]
        normal = np.cross(corners[1] - corners[0], corners[2] - corners[0])
        size = np.linalg.norm(normal)
        if size < 1e-9:
            continue

        normal = normal / size
        # A face is lit on the side it is seen from.
        if normal @ facing < 0:
            normal = -normal

        (x0, y0, d0), (x1, y1, d1), (x2, y2, d2) = [
            ((MIDDLE + p[0]) * SAMPLES, (water + p[1] * DEPTH - flip * p[2] * UP) * SAMPLES, p[1] * UP + flip * p[2] * DEPTH) for p in corners]
        area = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0)
        left, right = max(0, int(min(x0, x1, x2))), min(w - 1, int(max(x0, x1, x2)) + 1)
        top, bottom = max(0, int(min(y0, y1, y2))), min(h - 1, int(max(y0, y1, y2)) + 1)
        if abs(area) < 1e-6 or left > right or top > bottom:
            continue

        x, y = np.meshgrid(np.arange(left, right + 1) + 0.5, np.arange(top, bottom + 1) + 0.5)
        w0 = ((x1 - x) * (y2 - y) - (x2 - x) * (y1 - y)) / area
        w1 = ((x2 - x) * (y0 - y) - (x0 - x) * (y2 - y)) / area
        w2 = 1 - w0 - w1
        depth = w0 * d0 + w1 * d1 + w2 * d2 + nearer
        height = w0 * corners[0][2] + w1 * corners[1][2] + w2 * corners[2][2]
        area = np.s_[top:bottom + 1, left:right + 1]
        seen = (w0 >= -1e-6) & (w1 >= -1e-6) & (w2 >= -1e-6) & (depth > nearest[area]) & (height > 0)
        if not seen.any():
            continue

        colour = np.broadcast_to(shade(made, note, normal, sum(corners) / 3, rise), w0.shape + (3,)).copy()
        if note and note[0] == "slate" and note[1] == PLATES[0][0]:
            near = plates(w0[..., None] * a + w1[..., None] * b + w2[..., None] * d)
            light = 0.55 + 0.45 * max(0.0, normal @ SUN)
            colour[near < 1.36] = RAMPS["gold"][3] * light
            colour[near < 1.0] = RAMPS["white"][4] * light

        nearest[area][seen] = depth[seen]
        colours[area][seen] = np.clip(colour[seen], 0, 255)
        hit[area][seen] = True

    count = hit.reshape(tall, SAMPLES, WIDTH, SAMPLES).sum((1, 3))
    mean = (colours * hit[..., None]).reshape(tall, SAMPLES, WIDTH, SAMPLES, 3).sum((1, 3)) / np.maximum(count, 1)[..., None]
    out = np.zeros((tall, WIDTH, 4), np.uint8)
    solid = count >= 0.45 * SAMPLES * SAMPLES
    out[solid, :3] = mean[solid]
    out[solid, 3] = 255
    return Image.fromarray(out)


def halo(image, radius=7, strength=0.55):
    """A picture over the light it throws."""
    light = Image.new("RGBA", image.size, tuple(int(c) for c in GLOW) + (0,))
    light.putalpha(image.getchannel("A").filter(ImageFilter.GaussianBlur(radius)).point(lambda a: int(a * strength)))
    return Image.alpha_composite(light, image)


INSIDE_FRAMES = 12


def relic(frame):
    """A ring of six edges with one of them lit, which goes round."""
    scale, side, radius = 8, 20, 7.2
    image = Image.new("RGBA", (side * scale, side * scale))
    pen = ImageDraw.Draw(image)
    corners = [(side / 2 + radius * math.cos(math.radians(60 * k - 90)), side / 2 + radius * math.sin(math.radians(60 * k - 90))) for k in range(6)]
    pen.polygon([(x * scale, y * scale) for x, y in corners], fill=VOID + (200,))
    head = frame / INSIDE_FRAMES * 6
    for k in range(6):
        (ax, ay), (bx, by) = corners[k], corners[(k + 1) % 6]
        behind = (head - k) % 6
        bright = max(0.0, 1 - behind)
        alpha = max(120, int(255 * (1 - behind / 2.4)))
        colour = tuple(int(w * bright + b * (1 - bright)) for w, b in zip(WHITE, BLUE))
        line = [(ax + (bx - ax) * 0.15) * scale, (ay + (by - ay) * 0.15) * scale, (bx + (ax - bx) * 0.15) * scale, (by + (ay - by) * 0.15) * scale]
        pen.line(line, fill=colour + (alpha,), width=12)

    pen.ellipse([(side / 2 - 1.4) * scale] * 2 + [(side / 2 + 1.4) * scale] * 2, fill=BLUE + (235,))
    small = image.resize((side, side), Image.LANCZOS)
    layer = Image.new("RGBA", (WIDTH, HEIGHT))
    layer.alpha_composite(small, (int(MIDDLE - side / 2), int(WATER - 18)))
    return halo(layer)


WATCHER = (
    "......aa......",
    "....aabbaa....",
    "...abbccbba...",
    "..abccddccba..",
    "..abcddddcba..",
    ".abbcd##dcbba.",
    ".abcd####dcba.",
    ".abcde##edcba.",
    ".abcd####dcba.",
    ".abbcd##dcbba.",
    "..abccddccba..",
    ".abbbccccbbba.",
    ".abccccccccba.",
    "abbccddddccbba",
    "abccddddddccba",
    "abccddddddccba",
    "abbccddddccbba",
    "abbbccccccbbba",
    ".aabbbbbbbbaa.",
)
PALE = {"a": (58, 92, 128, 150), "b": (104, 150, 190, 205), "c": (158, 198, 226, 235), "d": (210, 232, 246, 250), "#": (2, 4, 10, 235),
        "e": (120, 200, 255, 255)}


def watcher(frame):
    """Somebody sitting in the doorway, thinner towards the floor. They blink."""
    layer = Image.new("RGBA", (WIDTH, HEIGHT))
    for y, row in enumerate(WATCHER):
        fade = 1.0 if y < 13 else max(0.25, 1 - (y - 13) / 8)
        for x, mark in enumerate(row):
            if mark == ".":
                continue

            colour = PALE["#" if mark == "e" and frame == 9 else mark]
            layer.putpixel((int(MIDDLE) - 7 + x, int(WATER) - 17 + y), colour[:3] + (int(colour[3] * fade),))

    return halo(layer)


LANTERN = (
    "....aa....",
    "..aabbaa..",
    ".abbbbbba.",
    ".aPPPPPPa.",
    ".aPQQQQPa.",
    ".aPQRRQPa.",
    ".aPQRRQPa.",
    ".aPQQQQPa.",
    ".aPPPPPPa.",
    "..aaaaaa..",
    "cwwwwwwwwc",
    ".cccccccc.",
)
DARK = {"a": (24, 34, 46), "b": (44, 60, 76), "P": (26, 38, 52), "Q": (22, 32, 46), "R": (18, 27, 40), "w": (74, 94, 110), "c": (30, 42, 56)}
# How much of an Esper's own colour each part of a lit lantern shows, and how much white over that.
LIT = {"a": (0.40, 0), "b": (0.62, 0), "P": (0.95, 0), "Q": (1.0, 0.45), "R": (1.0, 0.9), "w": (0.55, 0), "c": (0.25, 0)}


def lantern(part):
    """A paper lantern on a raft of its own: dark, the light of it to be given a colour, and the white in the middle of that."""
    image = Image.new("RGBA", (len(LANTERN[0]), len(LANTERN)))
    for y, row in enumerate(LANTERN):
        for x, mark in enumerate(row):
            if mark == ".":
                continue

            tint, white = LIT[mark]
            grey = int(255 * tint)
            image.putpixel((x, y), {"dark": DARK[mark] + (255,), "light": (grey, grey, grey, 255), "core": (255, 255, 255, int(255 * white))}[part])

    return image


def grid(frames, columns):
    w, h = frames[0].size
    image = Image.new("RGBA", (w * columns, h * math.ceil(len(frames) / columns)))
    for i, frame in enumerate(frames):
        image.paste(frame, (i % columns * w, i // columns * h))

    return image


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--sheet", type=Path)
    args = parser.parse_args()

    back, front, whole = Model(), Model(), Model()
    add_base(back)
    add_posts(back, False)
    add_posts(front, True)
    add_roof(front)
    add_rope(front)
    whole.faces = back.faces + front.faces

    poses = [(roll, rise) for rise in RISES for roll in ROLLS]
    states = {
        "back": [draw(back, roll, rise) for roll, rise in poses],
        "front": [draw(front, roll, rise) for roll, rise in poses],
        "relic": [relic(i) for i in range(INSIDE_FRAMES)],
        "watcher": [watcher(i) for i in range(INSIDE_FRAMES)],
    }
    folder = FOLDER / "shrine_afloat.rsi"
    folder.mkdir(parents=True, exist_ok=True)
    entries = []
    for name, frames in states.items():
        grid(frames, len(ROLLS)).save(folder / f"{name}.png")
        entries.append({"name": name, "delays": [[1.0 if len(frames) == len(poses) else 0.25] * len(frames)]})

    copyright = "Made for Wolfgate by Tools/_WG/Psionics/gen_shrine_afloat.py"
    meta = {"version": 1, "license": "CC-BY-SA-3.0", "copyright": copyright, "size": {"x": WIDTH, "y": HEIGHT}, "states": entries}
    (folder / "meta.json").write_text(json.dumps(meta, indent=2) + "\n", newline="\n")

    lanterns = FOLDER / "shrine_lantern.rsi"
    lanterns.mkdir(parents=True, exist_ok=True)
    for part in ("dark", "light", "core"):
        lantern(part).save(lanterns / f"{part}.png")

    meta = {"version": 1, "license": "CC-BY-SA-3.0", "copyright": copyright, "size": {"x": len(LANTERN[0]), "y": len(LANTERN)},
            "states": [{"name": part} for part in ("dark", "light", "core")]}
    (lanterns / "meta.json").write_text(json.dumps(meta, indent=2) + "\n", newline="\n")
    grid([draw(whole, -roll, 0, True) for roll in ROLLS], len(ROLLS)).save(FOLDER / "shrine_mirror.png")

    if args.sheet:
        shown = [Image.alpha_composite(Image.alpha_composite(states["back"][i], states[inside][n]), states["front"][i])
                 for i, inside, n in ((17, "relic", 0), (0, "relic", 5), (34, "watcher", 0), (17, "watcher", 9))]
        sheet = Image.new("RGBA", (WIDTH * 6 * len(shown), HEIGHT * 6), (9, 14, 24, 255))
        for i, image in enumerate(shown):
            sheet.alpha_composite(image.resize((WIDTH * 6, HEIGHT * 6), Image.NEAREST), (i * WIDTH * 6, 0))

        sheet.convert("RGB").save(args.sheet)


if __name__ == "__main__":
    main()
