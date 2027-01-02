"""Claude's Esper lab pieces: reservoir bench, heat cell, relay pad, calibration coil, superposition cradle.

python3 lab_sprites.py OUT_RESOURCES [--preview PNG]
"""
import math, os, random, sys
sys.path.insert(0, os.path.dirname(__file__))
from qpix import *

COPY = "Drawn for Wolfgate by Claude (Anthropic) for Kiki, in the palette of OpenAI Codex's (Astra's) R6 Esper lab"
BODY = [D, d, m, n, o, p, q, r, s]
CERAMIC = [n, o, p, q, r, s, t, u, u]


# ---------- reservoir bench (calorimeter drum) ----------

def bench_base():
    c = Px()
    # plinth: top face, front face, purple trim, foot
    c.rect(5, 24, 26, 25, r)
    c.hline(5, 26, 24, s)
    c.rect(5, 26, 26, 28, m)
    c.hline(5, 26, 26, o)
    c.hline(5, 26, 27, P)
    c.hline(5, 26, 28, Q)
    c.set(6, 26, B); c.set(25, 26, B)
    # drum body 8..23, 9..25 with quilted jacket
    for x in range(8, 24):
        base = cyl_shade(x, 8, 23, [D, d, m, n, o, p, q, r])
        for y in range(10, 25):
            c.set(x, y, base)
        if (x - 8) % 3 == 2:
            for y in range(11, 24):
                c.set(x, y, RAMP[max(0, RAMP.index(base) - 1)])
    for y in (14, 19):
        for x in range(8, 24):
            c.set(x, y, RAMP[max(0, RAMP.index(c.get(x, y)) - 1)])
    # lower rim band
    for x in range(8, 24):
        c.set(x, 24, cyl_shade(x, 8, 23, [Q, P, P, P, Q]))
    # top: ceramic cap ellipse + rim
    c.ellipse(15.5 + 0.5, 10, 8, 3.2, lambda x, y: cyl_shade(x, 8, 23, CERAMIC))
    c.ring(16, 10, 8, 3.2, lambda x, y: r if y < 10 else q, inner=(7, 2.4))
    c.ellipse(16, 10, 3.6, 1.5, GLASS)  # lens well
    c.set(14, 9, GLASS2); c.set(15, 9, GLASS2)
    # brass catches on the rim
    for x in (9, 22):
        c.set(x, 12, B); c.set(x, 13, bb)
    # thermometer slot on the front
    c.rect(14, 14, 17, 23, K)
    c.rect(15, 15, 16, 22, GLASS)
    c.vline(13, 14, 23, q); c.vline(18, 14, 23, d)
    c.outline()
    return c


def bench_level(level):
    c = Px()
    top = 22 - int(round(level * 7 / 4))
    for y in range(top, 23):
        for x in (15, 16):
            c.set(x, y, C4 if y == top else C2)
    if level > 0:
        c.ellipse(16, 10, 3.6, 1.5, C1 if level < 3 else C2)
        c.ellipse(16, 10, 1.8, 0.9, C3 if level < 3 else C5)
    else:
        c.set(15, 22, C1); c.set(16, 22, C1)
    return c


# ---------- heat cell (portable flask) ----------

def cell_body():
    c = Px()
    for x in range(13, 19):
        for y in range(12, 22):
            c.set(x, y, cyl_shade(x, 13, 18, CERAMIC))
    for x in range(13, 19):
        c.set(x, 11, cyl_shade(x, 13, 18, [Q, P, P, Q]))
        c.set(x, 22, cyl_shade(x, 13, 18, [Q, P, P, Q]))
        for y in (9, 10):
            c.set(x, y, cyl_shade(x, 13, 18, BODY))
        c.set(x, 23, cyl_shade(x, 13, 18, BODY))
    c.hline(14, 17, 8, m)
    c.hline(15, 16, 7, B)
    c.rect(15, 13, 16, 20, K)
    c.outline()
    return c


def cell_level(level):
    c = Px()
    top = 20 - int(round(level * 7 / 4))
    for y in range(top, 21):
        for x in (15, 16):
            c.set(x, y, C4 if y == top else C2)
    return c


# ---------- relay pad (a Bell pair half) ----------

def hexagon(c, cx, cy, rx, ry, col):
    for y in range(c.h):
        for x in range(c.w):
            px, py = (x + 0.5 - cx) / rx, (y + 0.5 - cy) / ry
            if abs(py) <= 1 and abs(px) <= 1 - 0.5 * max(0, abs(py)) * 0 and abs(px) + 0.5 * abs(py) <= 1:
                c.set(x, y, col(x, y) if callable(col) else col)


def pad_base():
    c = Px()
    # side wall
    hexagon(c, 16, 18.5, 9, 4.6, lambda x, y: cyl_shade(x, 7, 24, BODY))
    for x in range(7, 25):
        for y in range(19, 23):
            if c.get(x, y - 2) is not None or c.get(x, y) is not None:
                pass
    side = Px()
    hexagon(side, 16, 18.5, 9, 4.6, m)
    c = Px()
    c.blit(side.shift(0, 2))
    for x in range(c.w):
        for y in range(c.h):
            if c.get(x, y) is not None:
                c.set(x, y, cyl_shade(x, 7, 24, [D, d, m, n, m, d]))
    # purple ring along the side
    for x in range(c.w):
        ys = [y for y in range(c.h) if c.get(x, y) is not None]
        if ys:
            c.set(x, max(ys) - 1, P if 9 < x < 23 else Q)
    hexagon(c, 16, 18.5, 9, 4.6, lambda x, y: t if y < 18 else s)
    hexagon(c, 16, 18.5, 6, 3, r)
    hexagon(c, 16, 18.5, 4, 2, GLASS)
    c.set(8, 20, B); c.set(23, 20, B)
    c.outline()
    return c


def pad_glyph(kind, frame=0):
    c = Px()
    if kind == 'idle':
        c.set(15, 18, C1); c.set(16, 18, C1)
        return c
    up = kind == 'up'
    # spin arrow on the lens
    shaft = range(17, 20)
    for y in shaft:
        c.set(15, y, C4); c.set(16, y, C4)
    if up:
        c.hline(14, 17, 17, C5); c.hline(15, 16, 16, C5)
    else:
        c.hline(14, 17, 20, C5); c.hline(15, 16, 21, C5)
    # pulse: a ring that travels out across the top face
    rx = [0, 5, 7, 9][frame % 4]
    if rx:
        ring = Px()
        hexagon(ring, 16, 18.5, rx, rx * 0.51, C2)
        inner = Px()
        hexagon(inner, 16, 18.5, rx - 1.2, (rx - 1.2) * 0.51, C2)
        for y in range(32):
            for x in range(32):
                if ring.get(x, y) and not inner.get(x, y) and c.get(x, y) is None:
                    c.set(x, y, C1 if frame == 3 else C2)
    return c


# ---------- calibration coil (an upright Helmholtz-style ring on a post) ----------

COIL_C = (16, 12.5)


def coil_base():
    c = Px()
    cx, cy = COIL_C
    # foot and post
    c.ellipse(16, 27.5, 7, 2, lambda x, y: cyl_shade(x, 9, 22, BODY))
    c.hline(10, 21, 28, P)
    c.hline(11, 20, 29, Q)
    for x in range(14, 18):
        for y in range(20, 27):
            c.set(x, y, cyl_shade(x, 14, 17, BODY))
    c.hline(13, 18, 20, q)
    # the ring: brass windings in bands, a ceramic clamp at each side
    for y in range(c.h):
        for x in range(c.w):
            if c.inside(x, y, cx, cy, 9, 9.5) and not c.inside(x, y, cx, cy, 5.2, 5.7):
                ang = math.atan2(y + 0.5 - cy, x + 0.5 - cx)
                band = int((ang + math.pi) / (2 * math.pi) * 28) % 2
                light = -math.cos(ang + 0.9)  # upper left lit
                if light > 0.45:
                    col = [B, B][band] if band else b
                elif light > -0.3:
                    col = b if band else bb
                else:
                    col = bb if band else (110, 84, 52)
                c.set(x, y, col)
    for y in range(9, 17):
        for x in (7, 8, 24, 25):
            if c.get(x, y) is not None:
                c.set(x, y, s if x in (7, 24) else q)
    c.hline(7, 8, 9, t); c.hline(24, 25, 9, t)
    c.hline(7, 8, 16, o); c.hline(24, 25, 16, o)
    # the dark bore
    c.ellipse(cx, cy, 5.2, 5.7, GLASS)
    c.ring(cx, cy, 5.2, 5.7, K, inner=(4.3, 4.8))
    c.outline()
    return c


def coil_field(frame):
    """Field lines welling out of the bore toward the viewer: rings that grow and fade."""
    c = Px()
    cx, cy = COIL_C
    for k, rad in enumerate((1.4, 2.6, 3.8)):
        rr = rad + frame * 0.4
        col = (C5, C3, C1)[k] if frame < 2 else (C4, C2, C1)[k]
        if rr < 4.6:
            c.ring(cx, cy, rr + 0.5, rr + 0.5, col, inner=(rr - 0.5, rr - 0.5))
    c.set(15, 12, C5); c.set(16, 12, C5); c.set(15, 13, C5); c.set(16, 13, C5)
    return c


# ---------- superposition cradle ----------

def cradle_plinth():
    c = Px()
    side = Px()
    hexagon(side, 16, 24, 10, 4.2, m)
    c.blit(side.shift(0, 3))
    for y in range(32):
        for x in range(32):
            if c.get(x, y) is not None:
                c.set(x, y, cyl_shade(x, 6, 25, [D, d, m, n, m, d]))
    for x in range(32):
        ys = [y for y in range(32) if c.get(x, y) is not None]
        if ys:
            c.set(x, max(ys) - 1, P if 8 < x < 24 else Q)
            c.set(x, max(ys) - 2, P if 8 < x < 24 else Q)
    hexagon(c, 16, 24, 10, 4.2, lambda x, y: t if y < 23 else s)
    c.set(7, 27, B); c.set(24, 27, B)
    return c


def dome(c):
    """Smoked glass bell standing on the plinth's centre."""
    for y in range(9, 23):
        for x in range(32):
            if c.inside(x, y, 16, 16.5, 7.2, 7.6) or (y >= 16 and abs(x + 0.5 - 16) <= 7.2):
                c.set(x, y, GLASS if (x < 12 or x > 19) else GLASS2)
    for x in range(9, 23):
        c.set(x, 21, B if 10 < x < 21 else b)
        c.set(x, 22, bb)
    # highlights: a long streak at the upper left, a glint opposite
    for y in range(11, 18):
        c.set(11 if y > 12 else 12, y, o if y < 14 else d)
    c.set(13, 10, p); c.set(14, 10, q)
    c.set(20, 13, d); c.set(20, 14, m)
    return c


def cradle(state):
    c = cradle_plinth()
    if state == 'open':
        c.ellipse(16, 22.4, 6.6, 2.2, B)
        c.ellipse(16, 22.4, 5.6, 1.5, bb)
        c.ellipse(16, 22.2, 4.4, 1.1, K)
        c.ellipse(16, 22.0, 3.2, 0.7, d)
    else:
        dome(c)
    c.outline()
    return c


def cradle_cloud(frame, seed=7):
    """Probability cloud: dots inside the bell that never settle, densest at the middle."""
    rnd = random.Random(seed * 100 + frame)
    c = Px()
    for y in range(11, 21):
        for x in range(10, 22):
            if not c.inside(x, y, 16, 16.5, 6.2, 6.6) and not (y >= 16 and abs(x + 0.5 - 16) <= 6.2):
                continue
            dist = math.hypot((x + 0.5 - 16) / 4.2, (y + 0.5 - 16) / 3.8)
            prob = max(0.0, 1.0 - dist * 0.75)
            if rnd.random() < prob * 0.75:
                c.set(x, y, C5 if dist < 0.35 else C3 if dist < 0.8 else C1)
    return c


def cradle_here():
    c = Px()
    c.ellipse(16, 16, 2.2, 2.2, C4)
    c.ellipse(16, 16, 1.1, 1.1, C5)
    c.ring(16, 16, 4.4, 4.2, C1, inner=(3.4, 3.2))
    return c


def cradle_void():
    c = Px()
    c.ring(16, 16, 3.4, 3.2, C1, inner=(2.4, 2.2))
    return c


# ---------- neural baseline record (a data cartridge) ----------

def record_body():
    c = Px()
    c.rect(10, 11, 21, 22, n)
    for x in range(10, 22):
        for y in range(11, 23):
            c.set(x, y, cyl_shade(x, 10, 21, [d, m, n, o, p, o, n]))
    c.hline(10, 21, 11, q)
    c.vline(10, 11, 22, p)
    # shutter
    c.rect(12, 11, 17, 15, r)
    c.hline(12, 17, 11, t)
    c.rect(15, 12, 16, 14, d)
    # label well and purple foot
    c.rect(12, 17, 19, 21, K)
    c.hline(10, 21, 22, P)
    c.set(21, 12, B)
    c.outline()
    return c


def record_label():
    c = Px()
    for (x, y) in ((14, 18), (15, 18), (16, 18), (17, 18), (13, 19), (18, 19), (14, 20), (15, 20), (16, 20), (17, 20)):
        c.set(x, y, C2)
    c.set(15, 19, C5); c.set(16, 19, C5)
    return c


# ---------- in-hand helper ----------

HANDS = {  # hand centres per facing (south, north, east, west), measured on Astra's survey fork
    'left': [(23, 17), (9, 17), (22, 17), (18, 17)],
    'right': [(9, 17), (23, 17), (14, 17), (10, 17)],
}


def inhand(sprite, box, size):
    """Shrink the item's box to size and place it in each facing's hand."""
    small = sprite.scaled_down(box, *size)
    out = {}
    for side in ('left', 'right'):
        frames = []
        for cx, cy in HANDS[side]:
            f = Px()
            f.blit(small, cx - size[0] // 2, cy - size[1] // 2)
            frames.append([f])
        out[side] = frames
    return out


def tint(px, colour):
    c = px.copy()
    for y in range(c.h):
        for x in range(c.w):
            v = c.a[y][x]
            if v is not None:
                c.a[y][x] = tuple(v[i] * colour[i] // 255 for i in range(3))
    return c


def build(out):
    base = os.path.join(out, 'Textures/_WG/Psionics/Lab')
    # bench
    write_rsi(os.path.join(base, 'reservoir.rsi'), (32, 32),
              [('base', [[bench_base()]], None)] + [(f'level-{i}-c1', [[bench_level(i)]], None) for i in range(5)], COPY)
    # cell
    body = cell_body()
    hands = inhand(body, (12, 6, 20, 25), (5, 10))
    lvl = cell_level(4)
    hands_c1 = inhand(lvl, (12, 6, 20, 25), (5, 10))
    write_rsi(os.path.join(base, 'heat_cell.rsi'), (32, 32),
              [('icon', [[body]], None)] + [(f'level-{i}-c1', [[cell_level(i)]], None) for i in range(5)]
              + [('inhand-left', hands['left'], None), ('inhand-right', hands['right'], None),
                 ('inhand-left-1-c1', hands_c1['left'], None), ('inhand-right-1-c1', hands_c1['right'], None)], COPY)
    # pad
    pb = pad_base()
    ph = inhand(pb, (6, 12, 26, 26), (8, 6))
    write_rsi(os.path.join(base, 'relay_pad.rsi'), (32, 32),
              [('icon', [[pb]], None), ('idle-c1', [[pad_glyph('idle')]], None),
               ('up-c1', [[pad_glyph('up', f) for f in range(4)]], [0.6, 0.12, 0.12, 0.16]),
               ('down-c1', [[pad_glyph('down', f) for f in range(4)]], [0.6, 0.12, 0.12, 0.16]),
               ('inhand-left', ph['left'], None), ('inhand-right', ph['right'], None)], COPY)
    # coil
    write_rsi(os.path.join(base, 'calibration_coil.rsi'), (32, 32),
              [('base', [[coil_base()]], None),
               ('field-c1', [[coil_field(f) for f in range(3)]], [0.18, 0.18, 0.18])], COPY)
    # record
    write_rsi(os.path.join(base, 'scan_record.rsi'), (32, 32),
              [('icon', [[record_body()]], None), ('icon-1-c1', [[record_label()]], None)], COPY)
    # cradle
    write_rsi(os.path.join(base, 'cradle.rsi'), (32, 32),
              [('closed', [[cradle('closed')]], None), ('open', [[cradle('open')]], None),
               ('cloud-c1', [[cradle_cloud(f) for f in range(6)]], [0.12] * 6),
               ('here-c1', [[cradle_here()]], None), ('void-c1', [[cradle_void()]], None)], COPY)


def preview(path, colour=(111, 182, 255)):
    from PIL import Image
    S = 5
    items = [
        ('bench 0', [bench_base(), bench_level(0)]), ('bench 2', [bench_base(), bench_level(2)]), ('bench 4', [bench_base(), bench_level(4)]),
        ('cell', [cell_body(), cell_level(3)]), ('pad idle', [pad_base(), pad_glyph('idle')]), ('pad up', [pad_base(), pad_glyph('up', 1)]),
        ('pad down', [pad_base(), pad_glyph('down', 2)]), ('coil', [coil_base(), coil_field(0)]), ('coil f1', [coil_base(), coil_field(1)]),
        ('cradle', [cradle('closed')]), ('cloud', [cradle('closed'), cradle_cloud(0)]), ('cloud2', [cradle('closed'), cradle_cloud(3)]),
        ('here', [cradle('closed'), cradle_here()]), ('void', [cradle('closed'), cradle_void()]), ('open', [cradle('open')]), ('record', [record_body(), record_label()]),
    ]
    cols = 5
    im = Image.new('RGBA', (cols * (32 * S + 6), ((len(items) + cols - 1) // cols) * (32 * S + 6)), (58, 64, 74, 255))
    for i, (name, layers) in enumerate(items):
        cell = Image.new('RGBA', (32, 32), (120, 128, 140, 255) if i % 2 else (70, 76, 86, 255))
        for li, layer in enumerate(layers):
            cell.alpha_composite((tint(layer, colour) if li > 0 or name.startswith('zz') else layer).image())
        im.paste(cell.resize((32 * S, 32 * S), Image.NEAREST), ((i % cols) * (32 * S + 6), (i // cols) * (32 * S + 6)))
    im.save(path)


if __name__ == '__main__':
    if len(sys.argv) > 2 and sys.argv[2] == '--preview':
        preview(sys.argv[3])
    if sys.argv[1] != '-':
        build(sys.argv[1])
