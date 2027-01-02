#!/usr/bin/env python3
"""Draws the Deep's floor: near-black, with the field's hex lattice faint in it.

    python Tools/_WG/Psionics/gen_deep.py    write Resources/Textures/_WG/Psionics/Undertow/deep_floor.png

One repeat of the lattice spans two tiles across and three up, so the strip holds six 32 px variants, variant
x + 2 * y for the tile at (x mod 2, y mod 3); WGPsionicDeepSystem.DeepTile lays them that way. Needs Pillow.
"""
from __future__ import annotations

import math
import random
from pathlib import Path

from PIL import Image

REPO = Path(__file__).resolve().parents[3]
OUT = REPO / "Resources/Textures/_WG/Psionics/Undertow"
TILE = 32
ACROSS = 2
UP = 3
SUPER = 4

# The floor is lit only by the Deep's own dim light, which takes most of this away again: the seams are drawn
# brighter than they are meant to look.
BASE = (9, 11, 16)
SEAM = (34, 56, 88)
CORE = (110, 170, 235)

# Lattice space: hexes of radius 1, pointy side up, squeezed so one repeat is ACROSS by UP tiles.
SQUEEZE = math.sqrt(3) / ACROSS
INRADIUS = math.sqrt(3) / 2
NORMALS = [(1.0, 0.0), (0.5, math.sqrt(3) / 2), (-0.5, math.sqrt(3) / 2)]


def edge_distance(x: float, y: float) -> float:
    """How far a point in tile units lies from the nearest seam, in lattice units."""
    lx = x * SQUEEZE
    ly = y
    best = 1e9
    width = math.sqrt(3)
    row0 = math.floor(ly / 1.5)
    for row in range(row0 - 1, row0 + 2):
        shift = width / 2 if row % 2 else 0.0
        col0 = math.floor((lx - shift) / width)
        for col in range(col0 - 1, col0 + 2):
            cx = col * width + shift
            cy = row * 1.5
            qx, qy = lx - cx, ly - cy
            reach = max(abs(qx * nx + qy * ny) for nx, ny in NORMALS)
            best = min(best, INRADIUS - reach if reach <= INRADIUS else 1e9)
    return best


def shade(x: float, y: float, grain: float) -> tuple[int, int, int]:
    d = edge_distance(x, y)
    seam = max(0.0, 1.0 - d / 0.09)
    core = max(0.0, 1.0 - d / 0.035)
    colour = [BASE[i] + grain for i in range(3)]
    colour = [colour[i] + (SEAM[i] - colour[i]) * seam * 0.6 for i in range(3)]
    colour = [colour[i] + (CORE[i] - colour[i]) * core * 0.75 for i in range(3)]
    return tuple(max(0, min(255, round(c))) for c in colour)


def main() -> None:
    rng = random.Random(7)
    strip = Image.new("RGBA", (TILE * ACROSS * UP, TILE))
    for ty in range(UP):
        for tx in range(ACROSS):
            variant = tx + ACROSS * ty
            for py in range(TILE):
                for px in range(TILE):
                    total = [0.0, 0.0, 0.0]
                    for sy in range(SUPER):
                        for sx in range(SUPER):
                            x = tx + (px + (sx + 0.5) / SUPER) / TILE
                            y = ty + 1 - (py + (sy + 0.5) / SUPER) / TILE
                            r, g, b = shade(x, y, 0.0)
                            total[0] += r
                            total[1] += g
                            total[2] += b
                    grain = rng.uniform(-1.5, 1.5)
                    n = SUPER * SUPER
                    pixel = tuple(max(0, min(255, round(c / n + grain))) for c in total)
                    strip.putpixel((variant * TILE + px, py), pixel + (255,))

    OUT.mkdir(parents=True, exist_ok=True)
    strip.save(OUT / "deep_floor.png")
    print(f"wrote {OUT / 'deep_floor.png'}")


if __name__ == "__main__":
    main()
