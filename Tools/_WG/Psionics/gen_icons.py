#!/usr/bin/env python3
"""Draws the psionics interface art: the hex gauge of Holds, and an icon for every power and discipline.

    python Tools/_WG/Psionics/gen_icons.py            write the RSIs under Resources/Textures/_WG/Psionics
    python Tools/_WG/Psionics/gen_icons.py --sheet p  also write a contact sheet of everything to the path p

Everything is drawn large and scaled down, so the lines stay smooth at 32 pixels. Needs Pillow.
"""
from __future__ import annotations

import argparse
import json
import math
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFilter

REPO = Path(__file__).resolve().parents[3]
OUT = REPO / "Resources/Textures/_WG/Psionics/Interface"
SIZE = 32
SCALE = 8
BIG = SIZE * SCALE

BLUE = (111, 182, 255)
DIM = (29, 53, 80)
FAINT = (20, 30, 44)
RED = (255, 77, 94)
GREY = (86, 94, 106)
DARK = (8, 12, 18)
WHITE = (226, 240, 255)

CAPACITIES = (1, 2, 3, 4, 6)


def canvas():
    return Image.new("RGBA", (BIG, BIG), (0, 0, 0, 0))


def pt(x, y):
    """A point given in 32-pixel units, on the big canvas."""
    return (x * SCALE, y * SCALE)


def hex_points(cx, cy, r, flat=False):
    start = 0 if flat else -90
    return [(cx + r * math.cos(math.radians(start + 60 * i)), cy + r * math.sin(math.radians(start + 60 * i)))
            for i in range(6)]


def line(draw, a, b, colour, width, alpha=255):
    draw.line([pt(*a), pt(*b)], fill=(*colour, alpha), width=int(width * SCALE))
    radius = width * SCALE / 2
    for x, y in (pt(*a), pt(*b)):
        draw.ellipse([x - radius, y - radius, x + radius, y + radius], fill=(*colour, alpha))


def poly(draw, points, colour, width, alpha=255, closed=True):
    count = len(points)
    for i in range(count if closed else count - 1):
        line(draw, points[i], points[(i + 1) % count], colour, width, alpha)


def dot(draw, x, y, r, colour, alpha=255):
    cx, cy = pt(x, y)
    draw.ellipse([cx - r * SCALE, cy - r * SCALE, cx + r * SCALE, cy + r * SCALE], fill=(*colour, alpha))


def arc(draw, x, y, r, start, end, colour, width, alpha=255):
    steps = max(8, int(abs(end - start) / 6))
    points = [(x + r * math.cos(math.radians(start + (end - start) * i / steps)),
               y + r * math.sin(math.radians(start + (end - start) * i / steps))) for i in range(steps + 1)]
    poly(draw, points, colour, width, alpha, closed=False)


def glow(layer, radius=1.1, strength=0.7):
    """The layer over a blurred copy of itself."""
    blurred = layer.filter(ImageFilter.GaussianBlur(radius * SCALE))
    alpha = blurred.getchannel("A").point(lambda v: int(v * strength))
    blurred.putalpha(alpha)
    return Image.alpha_composite(blurred, layer)


def finish(image):
    return image.resize((SIZE, SIZE), Image.LANCZOS)


def plate(image, colour=DARK, alpha=215):
    """A dark hex behind an icon, so it reads on any hotbar."""
    back = canvas()
    draw = ImageDraw.Draw(back)
    draw.polygon([pt(*p) for p in hex_points(16, 16, 15.2)], fill=(*colour, alpha))
    poly(draw, hex_points(16, 16, 14.6), DIM, 0.9)
    return Image.alpha_composite(back, image)


# The gauge

def edge(points, index, gap=0.16):
    """One edge of the hex, pulled in from its corners so the six read apart."""
    a, b = points[index], points[(index + 1) % 6]
    return ((a[0] + (b[0] - a[0]) * gap, a[1] + (b[1] - a[1]) * gap),
            (b[0] + (a[0] - b[0]) * gap, b[1] + (a[1] - b[1]) * gap))


def gauge(capacity, holds=0, debt=0, shut=False):
    points = hex_points(16, 16, 12.2)
    base = canvas()
    draw = ImageDraw.Draw(base)
    draw.polygon([pt(*p) for p in hex_points(16, 16, 14.8)], fill=(*DARK, 200))
    lit = canvas()
    lit_draw = ImageDraw.Draw(lit)
    for i in range(6):
        a, b = edge(points, i)
        if shut:
            line(draw, a, b, GREY if i < capacity else FAINT, 2.2)
        elif i >= capacity:
            line(draw, a, b, FAINT, 1.4)
        elif i < debt:
            line(lit_draw, a, b, RED, 2.6)
        elif i < holds:
            line(lit_draw, a, b, BLUE, 2.6)
            line(lit_draw, a, b, WHITE, 0.9, 200)
        else:
            line(draw, a, b, DIM, 2.2)
    if shut:
        line(draw, (12.5, 16), (19.5, 16), GREY, 1.6)
    elif debt:
        dot(lit_draw, 16, 16, 1.7, RED)
    elif holds >= capacity:
        dot(lit_draw, 16, 16, 1.7, BLUE)
        dot(lit_draw, 16, 16, 0.7, WHITE)
    return finish(Image.alpha_composite(base, glow(lit, 1.3, 0.85)))


def gauge_states():
    states = {}
    for capacity in CAPACITIES:
        for holds in range(capacity + 1):
            states[f"c{capacity}h{holds}"] = gauge(capacity, holds)
        states[f"c{capacity}d1"] = gauge(capacity, debt=1)
        states[f"c{capacity}d2"] = gauge(capacity, debt=min(2, capacity) if capacity > 1 else 1)
        states[f"c{capacity}x"] = gauge(capacity, shut=True)
    return states


# Glyphs. Each draws on a lit layer in 32-pixel units; the plate and glow are added after.

def g_be_still(d):
    poly(d, hex_points(16, 16, 9.5), BLUE, 1.6)
    dot(d, 16, 16, 2.4, WHITE)


def g_overdraw(d):
    points = hex_points(16, 15, 9)
    for i in range(6):
        a, b = edge(points, i, 0.12)
        line(d, a, b, RED if i in (2, 3) else BLUE, 1.7)
    d.polygon([pt(16, 17.5), pt(13.6, 22.6), pt(18.4, 22.6)], fill=(*RED, 255))
    dot(d, 16, 23.2, 2.5, RED)


def g_look(d):
    arc(d, 16, 23.5, 12, 232, 308, BLUE, 1.6)
    arc(d, 16, 8.5, 12, 52, 128, BLUE, 1.6)
    poly(d, hex_points(16, 16, 3.6), WHITE, 1.4)
    dot(d, 16, 16, 1.2, WHITE)


def g_sink(d):
    for x in range(5, 27, 1):
        a = (x, 11 + 1.2 * math.sin(x * 0.9))
        b = (x + 1, 11 + 1.2 * math.sin((x + 1) * 0.9))
        line(d, a, b, BLUE, 1.5)
    line(d, (16, 14.5), (16, 24.5), WHITE, 1.6)
    line(d, (16, 24.5), (12.4, 20.6), WHITE, 1.6)
    line(d, (16, 24.5), (19.6, 20.6), WHITE, 1.6)


def arrow(d, a, b, colour, width=1.6, head=3.2):
    """A line from a to b with a head at b."""
    line(d, a, b, colour, width)
    angle = math.atan2(b[1] - a[1], b[0] - a[0])
    for side in (2.5, -2.5):
        tip = (b[0] - head * math.cos(angle + side * 0.22), b[1] - head * math.sin(angle + side * 0.22))
        line(d, b, tip, colour, width)


def dashed(d, a, b, colour, width=1.3, dashes=4):
    for i in range(dashes):
        t0 = i / dashes
        t1 = t0 + 0.55 / dashes
        line(d, (a[0] + (b[0] - a[0]) * t0, a[1] + (b[1] - a[1]) * t0),
             (a[0] + (b[0] - a[0]) * t1, a[1] + (b[1] - a[1]) * t1), colour, width)


def lens(d, x, y, half_height, bulge, colour, width=1.5):
    """A thin vertical slit: two shallow arcs meeting at the top and bottom."""
    steps = 10
    for sign in (-1, 1):
        points = [(x + sign * bulge * math.sin(math.pi * i / steps), y - half_height + 2 * half_height * i / steps)
                  for i in range(steps + 1)]
        poly(d, points, colour, width, closed=False)


def eye(d, y=16, colour=BLUE):
    arc(d, 16, y + 7.5, 12, 232, 308, colour, 1.6)
    arc(d, 16, y - 7.5, 12, 52, 128, colour, 1.6)


# Hush

def g_hush(d):
    arc(d, 16, 9.5, 9, 40, 140, BLUE, 1.6)
    arc(d, 16, 22.5, 9, 220, 320, BLUE, 1.6)
    line(d, (16, 7), (16, 25), WHITE, 1.8)


def g_stillwater(d):
    arc(d, 16, 16, 9.5, 0, 359, BLUE, 1.6)
    line(d, (10.5, 17), (21.5, 17), WHITE, 1.6)
    dot(d, 16, 12.5, 1.2, WHITE)


def g_severance(d):
    line(d, (5.5, 16), (12, 16), BLUE, 1.7)
    line(d, (20, 16), (26.5, 16), BLUE, 1.7)
    line(d, (13, 22.5), (19, 9.5), WHITE, 1.8)
    arc(d, 26, 16, 5, 130, 230, DIM, 1.3)
    arc(d, 6, 16, 5, -50, 50, DIM, 1.3)


def g_dead_air(d):
    poly(d, hex_points(16, 16, 10.5), BLUE, 1.6)
    poly(d, hex_points(16, 16, 6.2), DIM, 1.3)
    line(d, (7.5, 16), (24.5, 16), WHITE, 1.7)


# The Null discipline: machines

def g_snuff(d):
    arc(d, 16, 13.5, 5, 0, 359, BLUE, 1.6)
    line(d, (13.5, 21), (18.5, 21), BLUE, 1.5)
    line(d, (14.5, 23.8), (17.5, 23.8), BLUE, 1.5)
    line(d, (9, 23.5), (23, 6.5), WHITE, 1.6)


def g_jam(d):
    line(d, (6, 12.5), (26, 12.5), BLUE, 1.6)
    line(d, (6, 19.5), (26, 19.5), BLUE, 1.6)
    line(d, (12.8, 12.8), (19.2, 19.2), WHITE, 1.8)
    line(d, (12.8, 19.2), (19.2, 12.8), WHITE, 1.8)


def g_bolt(d, colour=WHITE):
    poly(d, [(18.5, 6.5), (12, 16.5), (16.6, 16.5), (13.5, 25.5)], colour, 1.7, closed=False)


def g_blackout(d):
    arc(d, 16, 16, 10.5, 0, 359, BLUE, 1.5)
    g_bolt(d)


def g_dead_ship(d):
    poly(d, [(16, 4.5), (23.5, 24), (16, 19.5), (8.5, 24)], BLUE, 1.6)
    line(d, (8, 9), (24, 27), WHITE, 1.7)


def g_dead_calm(d):
    arc(d, 16, 16, 10.5, 0, 359, DIM, 1.4)
    line(d, (10, 11.5), (22, 11.5), BLUE, 1.5)
    line(d, (8, 16), (24, 16), WHITE, 1.6)
    line(d, (10, 20.5), (22, 20.5), BLUE, 1.5)


# Stasis

def g_catch(d):
    poly(d, hex_points(22, 16, 4.6), BLUE, 1.5)
    line(d, (5.5, 16), (13, 16), WHITE, 1.8)
    dot(d, 14.6, 16, 1.5, WHITE)


def g_barrier(d):
    poly(d, hex_points(16, 16, 10.5), BLUE, 1.9)
    points = hex_points(16, 16, 10.5)
    for i in (0, 2, 4):
        line(d, (16, 16), ((16 + points[i][0]) / 2, (16 + points[i][1]) / 2), WHITE, 1.3)


def g_hold(d):
    poly(d, [(11, 7), (7.5, 7), (7.5, 25), (11, 25)], BLUE, 1.7, closed=False)
    poly(d, [(21, 7), (24.5, 7), (24.5, 25), (21, 25)], BLUE, 1.7, closed=False)
    dot(d, 16, 16, 2.7, WHITE)


def g_stop(d):
    arc(d, 16, 22, 10.5, 180, 360, BLUE, 1.7)
    line(d, (5.5, 22), (26.5, 22), BLUE, 1.5)
    for x, y in ((12, 17), (17, 14), (20.5, 19)):
        dot(d, x, y, 1.3, WHITE)


def g_return(d):
    arc(d, 16, 22, 10.5, 180, 360, BLUE, 1.7)
    arrow(d, (16, 20), (16, 5), WHITE, 1.6)
    arrow(d, (12, 20), (6.5, 9), WHITE, 1.4, 2.6)
    arrow(d, (20, 20), (25.5, 9), WHITE, 1.4, 2.6)


# Kinesis

def g_grip(d):
    poly(d, [(13, 13), (19, 13), (19, 19), (13, 19)], WHITE, 1.5)
    for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
        line(d, (16 + sx * 9.5, 16 + sy * 9.5), (16 + sx * 6, 16 + sy * 6), BLUE, 1.7)


def g_pull(d):
    arrow(d, (25, 7), (12.5, 19.5), WHITE, 1.7)
    poly(d, hex_points(8.5, 23.5, 3.4), BLUE, 1.5)


def g_wrest(d):
    line(d, (7, 17), (20, 17), WHITE, 1.9)
    line(d, (9.5, 17), (9.5, 24), WHITE, 1.9)
    arc(d, 16, 17, 9.5, 270, 345, BLUE, 1.5)
    arrow(d, (22.7, 10.3), (25.2, 14.5), BLUE, 1.5, 2.6)


def g_lift(d):
    line(d, (8, 25), (24, 25), DIM, 1.5)
    dot(d, 16, 11.5, 2.7, WHITE)
    arrow(d, (9.5, 21), (9.5, 13), BLUE, 1.5, 2.8)
    arrow(d, (22.5, 21), (22.5, 13), BLUE, 1.5, 2.8)


def g_slam(d):
    dot(d, 16, 8, 2.5, WHITE)
    arrow(d, (16, 12), (16, 21.5), BLUE, 1.7)
    line(d, (7, 25), (25, 25), WHITE, 1.7)
    line(d, (9, 21.5), (11, 23), DIM, 1.3)
    line(d, (23, 21.5), (21, 23), DIM, 1.3)


def g_throw(d):
    dot(d, 8.5, 16, 2.5, WHITE)
    arrow(d, (13, 16), (26, 16), BLUE, 1.7)
    line(d, (14, 11), (20, 11), DIM, 1.3)
    line(d, (14, 21), (20, 21), DIM, 1.3)


def g_crush(d):
    arrow(d, (16, 4.5), (16, 12), BLUE, 1.7)
    arrow(d, (16, 27.5), (16, 20), BLUE, 1.7)
    line(d, (10.5, 16), (21.5, 16), WHITE, 2.4)


# Fold

def g_blink(d):
    arc(d, 9, 22.5, 3, 0, 359, BLUE, 1.5)
    dashed(d, (12, 19.5), (20.5, 11.5), DIM, 1.4, 3)
    dot(d, 23, 9.5, 2.7, WHITE)


def g_entangle(d):
    arc(d, 12.3, 16, 5.6, 0, 359, BLUE, 1.6)
    arc(d, 19.7, 16, 5.6, 0, 359, WHITE, 1.6)


def g_swap(d):
    arrow(d, (7, 12), (25, 12), BLUE, 1.7)
    arrow(d, (25, 20), (7, 20), WHITE, 1.7)


def g_exile(d):
    steps = 24
    points = [(16 + 9.5 * math.cos(2 * math.pi * i / steps), 22 + 3.6 * math.sin(2 * math.pi * i / steps))
              for i in range(steps)]
    poly(d, points, BLUE, 1.5)
    dot(d, 16, 8.5, 2.4, WHITE)
    arrow(d, (16, 12.5), (16, 20), WHITE, 1.4, 2.6)


def g_seam(d):
    lens(d, 16, 16, 10, 3.2, BLUE)
    line(d, (16, 9), (16, 23), WHITE, 1.3)


def g_gate(d):
    lens(d, 9.5, 16, 9.5, 2.8, BLUE)
    lens(d, 22.5, 16, 9.5, 2.8, BLUE)
    dashed(d, (12.5, 16), (20.5, 16), WHITE, 1.4, 3)


def g_recall(d):
    lens(d, 22, 16, 9.5, 2.8, BLUE)
    arrow(d, (6, 16), (18.5, 16), WHITE, 1.6)


# Echo

def g_read(d):
    dot(d, 16, 16, 2.3, WHITE)
    arc(d, 16, 16, 5.4, 0, 359, BLUE, 1.3)
    dot(d, 8.5, 10, 1.5, BLUE)
    dot(d, 24, 21.5, 1.5, BLUE)
    dot(d, 23.5, 9, 1.1, DIM)


def g_unobserved(d):
    arc(d, 16, 9, 10.5, 35, 145, BLUE, 1.7)
    for x0, y0, x1, y1 in ((10, 18.6, 8.5, 22), (16, 19.6, 16, 23.5), (22, 18.6, 23.5, 22)):
        line(d, (x0, y0), (x1, y1), WHITE, 1.4)


def g_dread(d):
    eye(d)
    line(d, (16, 11.5), (16, 20.5), WHITE, 2.0)
    for x0, y0, x1, y1 in ((6, 8, 8.5, 10), (26, 8, 23.5, 10), (6, 24, 8.5, 22), (26, 24, 23.5, 22)):
        line(d, (x0, y0), (x1, y1), DIM, 1.2)


def g_summon(d):
    arc(d, 12, 24, 14, 270, 335, BLUE, 1.6)
    dot(d, 25, 17.5, 2.2, WHITE)
    poly(d, hex_points(11, 20, 3.6), BLUE, 1.4)
    dot(d, 11, 20, 1.1, WHITE)


# Keystones

def g_lance(d):
    poly(d, hex_points(9, 22.5, 3.4), BLUE, 1.5)
    line(d, (7.4, 19.6), (5.4, 15), BLUE, 1.3)
    line(d, (10.6, 19.4), (12.2, 14.6), BLUE, 1.3)
    line(d, (12.5, 19.5), (27, 6), WHITE, 2.4)


# The Undercurrent

def g_reach(d):
    dot(d, 8, 22.5, 2.3, BLUE)
    arc(d, 23, 9.5, 3, 0, 359, WHITE, 1.4)
    arc(d, 23.5, 23.5, 15.5, 181, 266, DIM, 1.4)


def g_tint(d):
    poly(d, [(6.5, 9), (25.5, 9), (25.5, 23), (6.5, 23)], BLUE, 2.4)
    poly(d, [(11.5, 13), (20.5, 13), (20.5, 19), (11.5, 19)], DIM, 1.2)


def g_thought(d):
    arc(d, 17.5, 12.5, 6.5, 0, 359, BLUE, 1.6)
    dot(d, 10.5, 21.2, 1.7, WHITE)
    dot(d, 7.5, 24.8, 1.1, WHITE)


def g_urge(d):
    poly(d, [(9, 9.5), (15.5, 16), (9, 22.5)], BLUE, 1.8, closed=False)
    poly(d, [(16.5, 9.5), (23, 16), (16.5, 22.5)], WHITE, 1.8, closed=False)


def g_feeling(d):
    arc(d, 12.3, 12.5, 3.9, 180, 360, BLUE, 1.7)
    arc(d, 19.7, 12.5, 3.9, 180, 360, BLUE, 1.7)
    line(d, (8.4, 12.5), (16, 24), BLUE, 1.7)
    line(d, (23.6, 12.5), (16, 24), BLUE, 1.7)


def g_touch(d):
    dot(d, 16, 11.5, 2.3, WHITE)
    arc(d, 16, 11.5, 6.2, 35, 145, BLUE, 1.5)
    arc(d, 16, 11.5, 10.6, 40, 140, DIM, 1.4)


def g_thread(d):
    points = [(7 + i * 0.75, 18 - i * 0.25 + 3.2 * math.sin(i * 0.52)) for i in range(25)]
    poly(d, points, BLUE, 1.5, closed=False)
    dot(d, 7, 18, 1.9, WHITE)
    dot(d, 25, 12, 1.9, WHITE)


def g_shake(d):
    poly(d, [(6.5, 16), (11, 10), (16, 22), (21, 10), (25.5, 16)], WHITE, 1.8, closed=False)


# Disciplines

def g_d_hush(d):
    arc(d, 12, 16, 3, 60, 300, BLUE, 1.6)
    arc(d, 12, 16, 7, -40, 40, DIM, 1.6)
    arc(d, 12, 16, 10.5, -40, 40, DIM, 1.6)
    line(d, (8, 24), (25, 8), WHITE, 1.7)


def g_d_null(d):
    arc(d, 16, 17, 8, -60, 240, BLUE, 1.7)
    line(d, (16, 6.5), (16, 15), BLUE, 1.7)
    line(d, (8.5, 25), (23.5, 9.5), WHITE, 1.5)


def g_d_stasis(d):
    line(d, (21, 7), (21, 25), BLUE, 1.7)
    for y in (11, 16, 21):
        line(d, (8, y), (15.5, y), WHITE, 1.7)
        dot(d, 16.6, y, 1.3, WHITE)


def g_d_kinesis(d):
    line(d, (16, 25), (16, 9), BLUE, 1.7)
    line(d, (16, 9), (11.5, 13.5), BLUE, 1.7)
    line(d, (16, 9), (20.5, 13.5), BLUE, 1.7)
    arc(d, 16, 25, 8, 200, 340, WHITE, 1.5)


def g_d_fold(d):
    poly(d, [(8, 9), (17, 9), (17, 18), (8, 18)], BLUE, 1.6)
    poly(d, [(15, 14), (24, 14), (24, 23), (15, 23)], WHITE, 1.6)


def g_d_echo(d):
    dot(d, 16, 16, 2, WHITE)
    arc(d, 16, 16, 5.5, 0, 359, BLUE, 1.4)
    arc(d, 16, 16, 9.5, 200, 340, BLUE, 1.3, 190)
    arc(d, 16, 16, 9.5, 20, 160, BLUE, 1.3, 190)


# Bench and panel

def g_resonance(d):
    line(d, (7, 9), (7, 23), WHITE, 1.6)
    line(d, (25, 9), (25, 23), WHITE, 1.6)
    for sign, colour in ((1, BLUE), (-1, DIM)):
        points = [(7 + i * 0.5, 16 + sign * 5 * math.sin(math.pi * 2 * i * 0.5 / 18)) for i in range(37)]
        poly(d, points, colour, 1.4, closed=False)
    dot(d, 16, 16, 1.5, WHITE)


def g_exchange(d):
    dot(d, 8.5, 16, 3.2, WHITE)
    arc(d, 23.5, 16, 3.4, 0, 359, BLUE, 1.5)
    arrow(d, (12.6, 12.2), (19.6, 12.2), WHITE, 1.4, 2.4)
    arrow(d, (19.6, 19.8), (12.6, 19.8), DIM, 1.4, 2.4)


def g_pair(d):
    dashed(d, (11.5, 16), (20.5, 16), BLUE, 1.2, 3)
    arrow(d, (8, 23), (8, 9), WHITE, 1.6, 3)
    arrow(d, (24, 9), (24, 23), BLUE, 1.6, 3)


def g_esper(d):
    for cx, cy in ((16, 16), (16, 9.2), (16, 22.8), (10.1, 12.6), (21.9, 12.6), (10.1, 19.4), (21.9, 19.4)):
        poly(d, hex_points(cx, cy, 3.6, flat=True), BLUE if (cx, cy) != (16, 16) else WHITE, 1.1)
    dot(d, 16, 16, 1.3, WHITE)


# Every power's icon, by state name. A power's state is its name in snake case.
POWERS = {
    "be_still": g_be_still, "overdraw": g_overdraw, "look": g_look, "sink": g_sink,
    "hush": g_hush, "stillwater": g_stillwater, "severance": g_severance, "dead_air": g_dead_air,
    "snuff": g_snuff, "jam": g_jam, "blackout": g_blackout, "dead_ship": g_dead_ship, "dead_calm": g_dead_calm,
    "catch": g_catch, "barrier": g_barrier, "hold": g_hold, "stop": g_stop, "return": g_return,
    "grip": g_grip, "pull": g_pull, "wrest": g_wrest, "lift": g_lift, "slam": g_slam, "throw": g_throw,
    "crush": g_crush,
    "blink": g_blink, "entangle": g_entangle, "swap": g_swap, "exile": g_exile, "seam": g_seam, "gate": g_gate,
    "recall": g_recall,
    "read": g_read, "unobserved": g_unobserved, "dread": g_dread, "summon": g_summon,
    "lance": g_lance,
    "resonance": g_resonance, "exchange": g_exchange, "pair": g_pair, "esper": g_esper,
}

# Powers that stay on: these also get a lit "_on" state.
TOGGLES = ("be_still", "overdraw", "look", "sink", "barrier", "grip", "read", "entangle", "lance")

UNDERCURRENT = {
    "reach": g_reach, "tint": g_tint, "thought": g_thought, "urge": g_urge, "feeling": g_feeling,
    "touch": g_touch, "thread": g_thread, "shake": g_shake,
}

DISCIPLINES = {
    "hush": g_d_hush,
    "null": g_d_null,
    "stasis": g_d_stasis,
    "kinesis": g_d_kinesis,
    "fold": g_d_fold,
    "echo": g_d_echo,
}


def icon(glyph, on=False):
    lit = canvas()
    glyph(ImageDraw.Draw(lit))
    image = plate(glow(lit, 1.0, 0.6))
    if on:
        ring = canvas()
        poly(ImageDraw.Draw(ring), hex_points(16, 16, 14.6), BLUE, 1.5)
        image = Image.alpha_composite(image, glow(ring, 1.0, 0.8))
    return finish(image)


def write_rsi(name, states):
    folder = OUT / f"{name}.rsi"
    folder.mkdir(parents=True, exist_ok=True)
    for stale in folder.glob("*.png"):
        if stale.stem not in states:
            stale.unlink()
    for state, image in states.items():
        image.save(folder / f"{state}.png")
    meta = {
        "version": 1,
        "license": "CC-BY-SA-3.0",
        "copyright": "Made for Wolfgate by Tools/_WG/Psionics/gen_icons.py",
        "size": {"x": SIZE, "y": SIZE},
        "states": [{"name": state} for state in states],
    }
    (folder / "meta.json").write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8", newline="\n")


def sheet(groups, path):
    cell = SIZE * 3 + 8
    width = max(len(states) for states in groups.values())
    image = Image.new("RGBA", (width * cell + 8, len(groups) * cell + 8), (40, 44, 52, 255))
    for row, states in enumerate(groups.values()):
        for column, state in enumerate(states.values()):
            big = state.resize((SIZE * 3, SIZE * 3), Image.NEAREST)
            image.alpha_composite(big, (8 + column * cell, 8 + row * cell))
    image.save(path)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--sheet", help="also write a contact sheet here")
    args = parser.parse_args()

    holds = gauge_states()
    powers = {}
    for name, glyph in POWERS.items():
        powers[name] = icon(glyph)
        if name in TOGGLES:
            powers[f"{name}_on"] = icon(glyph, on=True)
    undercurrent = {name: icon(glyph) for name, glyph in UNDERCURRENT.items()}
    disciplines = {name: icon(glyph) for name, glyph in DISCIPLINES.items()}

    write_rsi("holds", holds)
    write_rsi("powers", powers)
    write_rsi("undercurrent", undercurrent)
    write_rsi("disciplines", disciplines)
    if args.sheet:
        rows = {}
        names = [name for name in powers if not name.endswith("_on")]
        for start in range(0, len(names), 10):
            rows[f"powers{start}"] = {name: powers[name] for name in names[start:start + 10]}
        rows["on"] = {name: image for name, image in powers.items() if name.endswith("_on")}
        rows["undercurrent"] = undercurrent
        rows["disciplines"] = disciplines
        rows["gauge"] = {k: v for k, v in holds.items() if k.startswith("c6")}
        sheet(rows, args.sheet)


if __name__ == "__main__":
    main()
