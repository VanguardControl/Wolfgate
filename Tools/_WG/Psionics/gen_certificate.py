#!/usr/bin/env python3
"""Draws Academy Arxum's certificate of practice: the open book, its seals and the item.

    python Tools/_WG/Psionics/gen_certificate.py            write the pictures and certificate.rsi
    python Tools/_WG/Psionics/gen_certificate.py --sheet p  also write a contact sheet to the path p

The book is laid out in units, 760 across and 486 down, and WGEsperCertificatePage prints the words on it in the same
units. The leather and paper follow the ASF Watch's logbook. Needs Pillow and numpy.
"""
from __future__ import annotations

import argparse
import json
import math
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

REPO = Path(__file__).resolve().parents[3]
FOLDER = REPO / "Resources/Textures/_WG/Psionics/Academy"
ZOOM = 1.25  # pixels to a unit, as in WGEsperCertificatePage.Zoom
SMOOTH = 4  # how many times larger everything is drawn before it is shrunk

BOOK = (760, 486)
SEAL = (152, 160)  # a seal's picture, with the middle of the seal at SEAL_MIDDLE
SEAL_MIDDLE = (76, 72)
GOLD, SEA, SEA_DEEP = "#e9cf96", "#22355f", "#16264a"
FILES = ["book.png", "seal_spark.png", "seal_luminary.png", "seal_radiant.png", "seal_astral.png", "seal_cut.png",
         "star.png", "star_ahead.png", "stamp.png"]
COPYRIGHT = "Drawn for Wolfgate by Claude with art direction by Oriana Faeryline, after the ASF Watch logbook."


def rgba(colour: str, alpha: float = 1.0) -> tuple[int, int, int, int]:
    return tuple(int(colour[i:i + 2], 16) for i in (1, 3, 5)) + (round(255 * alpha),)


class Sheet:
    """A picture drawn in units, larger than it will be."""

    def __init__(self, size):
        self.scale = ZOOM * SMOOTH
        self.pixels = tuple(round(v * ZOOM) for v in size)
        self.image = Image.new("RGBA", tuple(v * SMOOTH for v in self.pixels))

    def layer(self):
        layer = Image.new("RGBA", self.image.size)
        return layer, ImageDraw.Draw(layer)

    def put(self, layer):
        self.image.alpha_composite(layer)

    def at(self, *points):
        return [(x * self.scale, y * self.scale) for x, y in points]

    def shape(self, points, colour, alpha=1.0):
        layer, draw = self.layer()
        draw.polygon(self.at(*points), fill=rgba(colour, alpha))
        self.put(layer)

    def line(self, points, width, colour, alpha=1.0, round_ends=True):
        layer, draw = self.layer()
        ink, pixels = rgba(colour, alpha), max(1, round(width * self.scale))
        points = self.at(*points)
        draw.line(points, fill=ink, width=pixels, joint="curve")
        if round_ends:
            for x, y in (points[0], points[-1]):
                draw.ellipse((x - pixels / 2, y - pixels / 2, x + pixels / 2, y + pixels / 2), fill=ink)
        self.put(layer)

    def disc(self, middle, radius, colour, alpha=1.0):
        layer, draw = self.layer()
        (x, y), r = self.at(middle)[0], radius * self.scale
        draw.ellipse((x - r, y - r, x + r, y + r), fill=rgba(colour, alpha))
        self.put(layer)

    def ring(self, middle, radius, width, colour, alpha=1.0):
        layer, draw = self.layer()
        (x, y), r = self.at(middle)[0], (radius + width / 2) * self.scale
        draw.ellipse((x - r, y - r, x + r, y + r), outline=rgba(colour, alpha), width=round(width * self.scale))
        self.put(layer)

    def bar(self, x, y, width, height, colour, alpha=1.0):
        self.shape(((x, y), (x + width, y), (x + width, y + height), (x, y + height)), colour, alpha)

    def finish(self):
        return self.image.resize(self.pixels, Image.Resampling.LANCZOS)


def ramp(position, stops):
    """Colours for an array of positions along a gradient."""
    at = [s[0] for s in stops]
    colours = np.array([rgba(s[1])[:3] for s in stops], float)
    return np.stack([np.interp(position, at, colours[:, k]) for k in range(3)], -1)


def book() -> Image.Image:
    """The leather, both pages and every rule that is on all of them. Drawn at its own size, so the rules stay sharp."""
    width, height = (round(v * ZOOM) for v in BOOK)
    y, x = np.mgrid[0:height, 0:width] / ZOOM
    angle = math.radians(160)
    along = ((x - 380) * math.sin(angle) - (y - 243) * math.cos(angle))
    reach = 380 * abs(math.sin(angle)) + 243 * abs(math.cos(angle))
    picture = ramp(along / reach / 2 + 0.5, ((0, "#4d3363"), (0.45, "#3a264d"), (1, "#44305a")))
    grain = np.random.default_rng(137)
    picture += grain.normal(0, 2.2, (height, width, 1))
    leather = Image.fromarray(np.clip(picture, 0, 255).astype(np.uint8)).convert("RGBA")
    leather.putalpha(outline(BOOK, (0, 0, 760, 486), 13))
    edge(leather, (0, 0, 760, 486), 13, "#6b4d86", 1.0)
    stitches(leather)

    # Paper: warm in the middle, darker to the edges, with a little tooth.
    tooth = grain.normal(0, 1, (height, width))
    soft = Image.fromarray(np.clip(tooth * 40 + 128, 0, 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(1.1))
    tooth = tooth + 1.4 * (np.asarray(soft, float) - 128) / 40
    for left, corners in ((12, (True, False, False, True)), (380, (False, True, True, False))):
        across, down = (x - left - 184) / 184, (y - 12 - 0.38 * 462) / (0.62 * 462)
        far = np.sqrt(across ** 2 + down ** 2) / math.sqrt(2)
        paper = ramp(np.clip(far, 0, 1), ((0, "#fdf9ec"), (0.6, "#f6efdc"), (1, "#ece1c8")))
        paper += tooth[..., None] * np.array((2.0, 2.2, 2.8))
        sheet = Image.fromarray(np.clip(paper, 0, 255).astype(np.uint8)).convert("RGBA")
        for k, colour in ((3, "#c6b794"), (2, "#f4ecd8"), (1, "#cdbf9f")):
            under = Image.new("RGBA", leather.size, rgba(colour))
            under.putalpha(outline(BOOK, (left, 12 + k, left + 368, 474 + k), 6, corners))
            leather.alpha_composite(under)
        sheet.putalpha(outline(BOOK, (left, 12, left + 368, 474), 6, corners))
        leather.alpha_composite(sheet)

    # The fold, darkest in the middle.
    shade = np.zeros((height, width, 4))
    across = (x - 350) / 60
    inside = (across >= 0) & (across <= 1) & (y >= 12) & (y <= 474)
    shade[..., :3] = ramp(across, ((0, "#5a4330"), (0.4, "#5a4330"), (0.5, "#3a281d"), (0.6, "#5a4330"), (1, "#5a4330")))
    shade[..., 3] = np.where(inside, 255 * np.interp(across, (0, 0.4, 0.5, 0.6, 1), (0, 0.11, 0.37, 0.11, 0)), 0)
    leather.alpha_composite(Image.fromarray(shade.astype(np.uint8)))

    draw = Draft(leather)
    for left in (38, 406):
        draw.rule(left, 36, 316, "#8c7050")
        for y_ in (104, 437):
            draw.rule(left, y_, 316, "#4b3a5b", weight=2)
            draw.rule(left, y_ + 3, 316, "#4b3a5b", 0.53)
    for y_ in (188, 240):
        draw.rule(38, y_, 316, "#d6c6a5")
    for y_ in (154, 198, 242):
        draw.rule(532, y_, 190, "#dccdae")
    draw.rule(406, 415, 316, "#c3ae91")

    # The place for the photograph.
    draw.box(401, 119, 114, 126, "#cbb994")
    draw.box(402, 120, 112, 124, "#fffdf4")
    draw.box(406, 124, 104, 116, "#6d5b7d")
    left, top, right, bottom = (round(v * ZOOM) + inset for v, inset in ((406, 1), (124, 1), (510, -1), (240, -1)))
    fade = ramp(np.linspace(0, 1, bottom - top), ((0, "#b9c4d6"), (1, "#8f9db6")))
    back = np.repeat(fade[:, None, :], right - left, 1).astype(np.uint8)
    leather.paste(Image.fromarray(back), (left, top))
    return leather


class Draft:
    """Straight lines on the finished book, on whole pixels."""

    def __init__(self, image):
        self.image = image

    def box(self, x, y, width, height, colour, alpha=1.0):
        left, top, right, bottom = (round(v * ZOOM) for v in (x, y, x + width, y + height))
        self.image.alpha_composite(Image.new("RGBA", (right - left, bottom - top), rgba(colour, alpha)), (left, top))

    def rule(self, x, y, width, colour, alpha=1.0, weight=1):
        left, right, top = round(x * ZOOM), round((x + width) * ZOOM), round(y * ZOOM)
        self.image.alpha_composite(Image.new("RGBA", (right - left, weight), rgba(colour, alpha)), (left, top))


def outline(size, box, radius, corners=(True, True, True, True)) -> Image.Image:
    """A smooth mask of a box with round corners."""
    scale = ZOOM * SMOOTH
    pixels = tuple(round(v * ZOOM) for v in size)
    mask = Image.new("L", tuple(v * SMOOTH for v in pixels))
    ImageDraw.Draw(mask).rounded_rectangle([v * scale for v in box], radius * scale, 255, corners=corners)
    return mask.resize(pixels, Image.Resampling.LANCZOS)


def edge(image, box, radius, colour, width):
    inner = outline(BOOK, (box[0] + width, box[1] + width, box[2] - width, box[3] - width), radius - width)
    outer = outline(BOOK, box, radius)
    ring = np.clip(np.asarray(outer, int) - np.asarray(inner, int), 0, 255).astype(np.uint8)
    layer = Image.new("RGBA", image.size, rgba(colour))
    layer.putalpha(Image.fromarray(ring))
    image.alpha_composite(layer)


def stitches(image):
    """A row of thread round the leather, five units in."""
    sheet = Sheet(BOOK)
    left, top, right, bottom, radius = 5.7, 5.7, 754.3, 480.3, 9.3
    path = []
    for cx, cy, start in ((right - radius, top + radius, -90), (right - radius, bottom - radius, 0),
                          (left + radius, bottom - radius, 90), (left + radius, top + radius, 180)):
        path += [(cx + radius * math.cos(math.radians(start + a)), cy + radius * math.sin(math.radians(start + a)))
                 for a in range(0, 91, 6)]
    path.append(path[0])
    layer, draw = sheet.layer()
    ink, width, travelled = rgba("#a78bc2", 0.42), round(1.4 * sheet.scale), 0.0
    for (ax, ay), (bx, by) in zip(path, path[1:]):
        length = math.hypot(bx - ax, by - ay)
        at = 0.0
        while at < length:
            phase = (travelled + at) % 6.4
            step = min(length - at, (3.8 if phase < 3.8 else 6.4) - phase + 1e-6)
            if phase < 3.8:
                a, b = at / length, (at + step) / length
                draw.line(sheet.at((ax + (bx - ax) * a, ay + (by - ay) * a), (ax + (bx - ax) * b, ay + (by - ay) * b)), fill=ink, width=width)
            at += step
        travelled += length
    sheet.put(layer)
    image.alpha_composite(sheet.finish())


def star(x, y, radius, inner=0.3, turn=0.0, points=4):
    return [(x + r * math.cos(a), y + r * math.sin(a)) for i in range(points * 2)
            for a, r in ((math.radians(turn) + i * math.pi / points - math.pi / 2, radius if i % 2 == 0 else radius * inner),)]


def bezier(p, count=24):
    return [tuple(sum(w * c[k] for w, c in zip(((1 - t) ** 3, 3 * (1 - t) ** 2 * t, 3 * (1 - t) * t ** 2, t ** 3), p)) for k in (0, 1))
            for t in (i / count for i in range(count + 1))]


def curve(a, b, c, count=16):
    return [tuple((1 - t) ** 2 * a[k] + 2 * (1 - t) * t * b[k] + t * t * c[k] for k in (0, 1)) for t in (i / count for i in range(count + 1))]


def seal(level: int) -> Image.Image:
    """Arxum's mark: a closed eye, two rhinophores listening and a light between them. Each certificate lights more of the ring."""
    sheet = Sheet(SEAL)
    grow = 128 / 120

    def on(*points):
        return [(SEAL_MIDDLE[0] + x * grow, SEAL_MIDDLE[1] + y * grow) for x, y in points]

    def stroke(points, width, alpha=1.0):
        sheet.line(on(*points), width * grow, GOLD, alpha)

    for side in (-1, 1):
        sheet.shape(on(*((side * x, y + 2) for x, y in ((37, 22), (53, 50), (41, 48), (33, 59), (17, 34)))), SEA_DEEP)
        stroke(((side * 35.5, 25), (side * 50, 50.5)), 1.1, 0.8)
    middle = SEAL_MIDDLE
    sheet.disc(middle, 49.5 * grow, SEA_DEEP)
    sheet.disc(middle, 47.5 * grow, SEA)
    sheet.ring(middle, 46 * grow, 1.3 * grow, GOLD)
    for i in range(72):
        angle = math.tau * i / 72 - math.pi / 2
        sheet.line(on(*((r * math.cos(angle), r * math.sin(angle)) for r in (39.6, 43.6))), 1.15 * grow, GOLD,
                   0.95 if i < 18 * level else 0.3, round_ends=False)
    sheet.ring(middle, 37 * grow, 1.2 * grow, GOLD)

    halves = (((1.5, 30), (15, 28.5), (26.5, 16), (25.6, -1)), ((25.6, -1), (25, -12), (20, -20.5), (13.2, -25)))
    rings = ((0, .34, 2.4), (0, .5, 3.1), (0, .65, 3.7), (0, .8, 4.1), (0, .94, 4.3), (1, .14, 4.1), (1, .38, 3.7), (1, .62, 3.0), (1, .85, 2.2))
    for side in (-1, 1):
        stroke([(side * x, y) for half in halves for x, y in bezier(half)], 1.9)
        for half, t, wide in rings:
            p = halves[half]
            (x, y), u = bezier(p, 100)[round(t * 100)], 1 - t
            dx, dy = (sum(w * c[k] for w, c in zip((-3 * u * u, 3 * u * u - 6 * u * t, 6 * u * t - 3 * t * t, 3 * t * t), p)) for k in (0, 1))
            length = math.hypot(dx, dy)
            tx, ty = dx / length, dy / length
            stroke([(side * px, py) for px, py in curve((x + ty * wide + tx * 1.6, y - tx * wide + ty * 1.6), (x, y),
                                                       (x - ty * wide + tx * 1.6, y + tx * wide + ty * 1.6))], 1.25)

    stroke(curve((-14.5, 1), (0, 12.6), (14.5, 1)), 2.3)
    stroke(curve((-11.5, -2.6), (0, -9), (11.5, -2.6)), 1, 0.75)
    for x, lean, length in ((-10.2, -2.4, 4.4), (-5.2, -1.1, 5), (0, 0, 5.2), (5.2, 1.1, 5), (10.2, 2.4, 4.4)):
        y = 1 + (1 - (x / 14.5) ** 2) * 5.8
        stroke(((x, y + 1), (x + lean, y + length)), 1.35)

    size = (4.6, 7, 8.6, 10)[level - 1]
    sheet.shape(on(*star(0, -19.5, size, 0.24)), GOLD)
    if level >= 3:
        sheet.shape(on(*star(0, -19.5, size * 0.58, 0.3, 45)), GOLD)
    if level == 4:
        sheet.disc(on((0, -19.5))[0], 1.5 * grow, SEA)
    return settle(sheet, True)


def cut_seal() -> Image.Image:
    """Where a seal was: pale paper, the edge of the cut and a few torn fibres."""
    sheet = Sheet(SEAL)
    grow = 128 / 120
    sheet.disc(SEAL_MIDDLE, 47 * grow, "#fffdf3", 0.75)
    layer, draw = sheet.layer()
    (x, y), r = sheet.at(SEAL_MIDDLE)[0], 47.5 * grow * sheet.scale
    at, marks = 0.0, (7, 3, 2, 4)
    turn = 0
    while at < 360:
        step = math.degrees(marks[turn % 4] / 47.5)
        if turn % 2 == 0:
            draw.arc((x - r, y - r, x + r, y + r), at, min(360, at + step), fill=rgba("#cdbd9a"), width=round(grow * sheet.scale))
        at += step
        turn += 1
    sheet.put(layer)
    tear = curve((-31, 30), (-25, 35), (-22, 32)) + curve((-22, 32), (-23, 41), (-16, 39)) + curve((-16, 39), (-14, 46), (-7, 42))
    sheet.line([(SEAL_MIDDLE[0] + px * grow, SEAL_MIDDLE[1] + py * grow) for px, py in tear], grow, "#cdbd9a")
    return settle(sheet, False)


def settle(sheet: Sheet, shadow: bool) -> Image.Image:
    """Leans a seal a little, as if somebody pressed it by hand."""
    middle = tuple(v * sheet.scale for v in SEAL_MIDDLE)
    sheet.image = sheet.image.rotate(4, Image.Resampling.BICUBIC, center=middle)
    picture = sheet.finish()
    if not shadow:
        return picture
    under = Image.new("RGBA", picture.size)
    drop = Image.new("RGBA", picture.size, (0, 0, 0, 255))
    drop.putalpha(picture.getchannel("A").point(lambda a: a * 85 // 255))
    under.alpha_composite(drop.filter(ImageFilter.GaussianBlur(1.7)), (0, 2))
    under.alpha_composite(picture)
    return under


def small_star(reached: bool) -> Image.Image:
    sheet = Sheet((18, 18))
    if reached:
        sheet.shape(star(9, 9, 8), "#8a682f")
    else:
        points = star(9, 9, 7.6)
        sheet.line(points + [points[0], points[1]], 0.9, "#b9a789", round_ends=False)
    return sheet.finish()


def stamp() -> Image.Image:
    """The frame of a rubber stamp in white, for the page to colour: worn, and heavier to one side."""
    sheet = Sheet((276, 84))
    layer, draw = sheet.layer()
    for inset, radius, width in ((2.5, 8.5, 1), (6.5, 5, 3)):
        draw.rounded_rectangle([v * sheet.scale for v in (inset, inset, 276 - inset, 84 - inset)], radius * sheet.scale,
                               outline=(255, 255, 255, 255), width=round(width * sheet.scale))
    sheet.put(layer)
    picture = sheet.finish()
    width, height = picture.size
    patches = np.random.default_rng(41).random((height // 5 + 2, width // 5 + 2))
    worn = Image.fromarray((patches * 255).astype(np.uint8)).resize(picture.size, Image.Resampling.BICUBIC)
    keep = np.interp(np.asarray(worn, float) / 255 + np.linspace(-0.06, 0.1, width)[None, :], (0.08, 0.3), (0.35, 1.0))
    picture.putalpha(Image.fromarray((np.asarray(picture.getchannel("A"), float) * keep).astype(np.uint8)))
    return picture


# The item. Same purple leather, brass corners and paper as the logbook, small enough for a pocket.
O, D, M, H, B1, B2, W, C, S = (rgba(c) for c in ("#48325c", "#5c3b86", "#74479a", "#a66be0", "#ce8e40", "#ffd77a", "#f4eee0", "#dcd6c8", "#b0b3b1"))
BLUE, NAVY, LINE, TYPE, FACE, LIGHT = (rgba(c) for c in ("#22355f", "#16264a", "#3c5796", "#8a8f96", "#8fa4e6", "#9ff2ff"))
NOTHING = (0, 0, 0, 0)


def fresh():
    image = Image.new("RGBA", (32, 32))
    draw = ImageDraw.Draw(image)

    def rect(x, y, width, height, colour):
        draw.rectangle((x, y, x + width - 1, y + height - 1), fill=colour)

    return image, rect, draw.point


def closed(cut=False) -> Image.Image:
    image, rect, dot = fresh()
    x, y = 9, 8
    rect(x, y, 14, 17, O)
    rect(x + 1, y + 1, 12, 13, M)
    rect(x + 1, y + 1, 12, 1, H)
    rect(x + 1, y + 1, 1, 13, H)
    rect(x + 12, y + 2, 1, 12, D)
    rect(x + 2, y + 13, 11, 1, D)
    rect(x + 1, y + 14, 12, 1, D)
    rect(x + 1, y + 15, 12, 1, W)
    for k in (3, 6, 9, 12):
        dot((x + k, y + 15), S)

    sx, sy = x + 3, y + 3
    if cut:
        rect(sx + 1, sy, 5, 7, D)
        rect(sx, sy + 1, 7, 5, D)
        for px, py in ((2, 0), (4, 0), (0, 2), (0, 4), (6, 3), (6, 5), (3, 6), (5, 6)):
            dot((sx + px, sy + py), O)
        for px, py in ((2, 2), (4, 4), (3, 3)):
            dot((sx + px, sy + py), M)
    else:
        rect(sx + 1, sy, 5, 7, BLUE)
        rect(sx, sy + 1, 7, 5, BLUE)
        for px, py in ((1, 0), (5, 0), (0, 1), (6, 1), (0, 5), (6, 5), (1, 6), (5, 6), (1, 7), (2, 7), (4, 7), (5, 7), (1, 8), (5, 8)):
            dot((sx + px, sy + py), NAVY)
        for px, py in ((3, 1), (3, 2), (1, 3), (2, 3), (3, 3), (4, 3), (5, 3), (3, 4), (3, 5)):
            dot((sx + px, sy + py), B2)
        for px, py in ((2, 2), (4, 2), (2, 4), (4, 4)):
            dot((sx + px, sy + py), B1)
    for (px, py), colour in (((11, 1), B1), ((12, 1), B2), ((12, 2), B1), ((12, 13), B1), ((12, 12), B2), ((11, 13), B1)):
        dot((x + px, y + py), colour)
    for px, py in ((0, 0), (13, 0), (0, 16), (13, 16)):
        dot((x + px, y + py), NOTHING)
    return image


def opened(cut=False) -> Image.Image:
    image, rect, dot = fresh()
    x, y = 3, 9
    rect(x, y, 26, 15, O)
    rect(x + 1, y + 1, 24, 12, W)
    rect(x + 1, y + 1, 1, 12, H)
    rect(x + 24, y + 1, 1, 12, H)
    rect(x + 1, y + 13, 24, 1, M)
    rect(x + 11, y + 1, 1, 12, C)
    rect(x + 12, y + 1, 2, 12, S)
    rect(x + 14, y + 1, 1, 12, C)
    rect(x + 2, y + 12, 10, 1, C)
    rect(x + 14, y + 12, 10, 1, C)
    rect(x + 12, y, 2, 1, NOTHING)
    rect(x + 3, y + 2, 5, 1, D)
    rect(x + 3, y + 4, 7, 1, TYPE)
    for k, colour in ((6, B1), (8, B1), (10, C)):
        dot((x + 3, y + k), colour)
    if cut:
        for px, py in ((7, 5), (9, 5), (5, 7), (10, 8), (5, 9), (6, 10), (8, 10)):
            dot((x + px, y + py), C)
        rect(x + 3, y + 4, 8, 3, rgba("#a8322f"))
        rect(x + 4, y + 5, 6, 1, W)
    else:
        rect(x + 5, y + 5, 6, 6, BLUE)
        for px, py in ((5, 5), (10, 5), (5, 10), (10, 10)):
            dot((x + px, y + py), W)
        for px, py in ((7, 6), (8, 6), (6, 7), (9, 7), (6, 8), (9, 8), (7, 9), (8, 9)):
            dot((x + px, y + py), B2)
        for px, py in ((7, 7), (8, 7), (7, 8), (8, 8)):
            dot((x + px, y + py), B1)
        for px in (6, 9):
            dot((x + px, y + 11), NAVY)
    rect(x + 16, y + 2, 4, 4, FACE)
    rect(x + 16, y + 5, 4, 1, D)
    for px in (16, 19):
        dot((x + px, y + 2), LIGHT)
    rect(x + 21, y + 2, 2, 1, TYPE)
    rect(x + 21, y + 4, 3, 1, TYPE)
    rect(x + 16, y + 7, 7, 1, TYPE)
    rect(x + 16, y + 9, 5, 1, TYPE)
    rect(x + 18, y + 11, 5, 1, LINE)
    for px, py in ((0, 0), (25, 0), (0, 14), (25, 14)):
        dot((x + px, y + py), NOTHING)
    return image


def held(left: bool) -> Image.Image:
    """In a hand, in the order the game wants: south, north, east, west."""
    sheet = Image.new("RGBA", (64, 64))

    def cover(x, y, width):
        view = Image.new("RGBA", (32, 32))
        draw = ImageDraw.Draw(view)
        draw.rectangle((x, y, x + width - 1, y + 6), fill=O)
        draw.rectangle((x + 1, y + 1, x + width - 2, y + 4), fill=M)
        draw.rectangle((x + 1, y + 1, x + width - 2, y + 1), fill=H)
        draw.rectangle((x + 1, y + 5, x + width - 2, y + 5), fill=W)
        if width >= 6:
            draw.rectangle((x + 2, y + 2, x + 3, y + 3), fill=BLUE)
            draw.point((x + 2, y + 2), fill=B2)
            draw.point((x + width - 2, y + 1), fill=B2)
        return view

    mirror = left
    south, north = cover(5, 16, 6), cover(5, 16, 6)
    side = cover(14, 17, 4)
    views = [south, north, side, side]
    if mirror:
        views[0], views[1] = (v.transpose(Image.Transpose.FLIP_LEFT_RIGHT) for v in views[:2])
    # Facing away, a hand is on the other side of the body.
    views[1] = views[1].transpose(Image.Transpose.FLIP_LEFT_RIGHT)
    for i, view in enumerate(views):
        sheet.paste(view, (i % 2 * 32, i // 2 * 32))
    return sheet


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--sheet", type=Path)
    options = parser.parse_args()
    item = FOLDER / "certificate.rsi"
    item.mkdir(parents=True, exist_ok=True)

    pictures = [book(), *(seal(level) for level in range(1, 5)), cut_seal(), small_star(True), small_star(False), stamp()]
    for name, picture in zip(FILES, pictures):
        picture.save(FOLDER / name, optimize=True)
        (FOLDER / f"{name}.yml").write_text("sample:\n  filter: true\n", encoding="utf-8", newline="\n")
    listed = ", ".join(f'"{name}"' for name in FILES)
    (FOLDER / "attributions.yml").write_text(
        f'- files: [{listed}]\n  license: "CC-BY-SA-3.0"\n  copyright: "{COPYRIGHT}"\n'
        '  source: "https://github.com/VanguardControl/Wolfgate"\n', encoding="utf-8", newline="\n")

    states = {"closed": closed(), "open": opened(), "closed-cut": closed(True), "open-cut": opened(True),
              "inhand-left": held(True), "inhand-right": held(False)}
    for name, picture in states.items():
        picture.save(item / f"{name}.png", optimize=True)
    meta = {"version": 1, "license": "CC-BY-SA-3.0", "copyright": COPYRIGHT, "size": {"x": 32, "y": 32},
            "states": [{"name": n, "directions": 4} if n.startswith("inhand") else {"name": n} for n in states]}
    (item / "meta.json").write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8", newline="\n")

    if options.sheet:
        sheet = Image.new("RGBA", (1000, 1130), (58, 58, 68, 255))
        sheet.alpha_composite(pictures[0], (25, 20))
        for i, picture in enumerate(pictures[1:6]):
            sheet.paste((243, 235, 214, 255), (10 + i * 196, 640, 200 + i * 196, 845))
            sheet.alpha_composite(picture, (10 + i * 196, 642))
        for i, picture in enumerate(pictures[6:]):
            sheet.alpha_composite(picture, (40 + i * 40, 850))
        for i, picture in enumerate(states.values()):
            sheet.alpha_composite(picture.resize((160, 160), Image.Resampling.NEAREST), (5 + i * 165, 950))
        sheet.save(options.sheet)


if __name__ == "__main__":
    main()
