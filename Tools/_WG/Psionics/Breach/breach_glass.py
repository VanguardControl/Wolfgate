"""The overdraw flash: the glass between the Esper and something else, as layers the client lays over the live screen.

python3 breach_glass.py OUT_DIR
`cells.png` says how each piece of glass shifts what is behind it (red and green, 128 is nowhere). `glass-N.png` are
everything that isn't the live screen, one for each step of the break: the dark, the cut edges and the few pieces that
look somewhere else. The view is drawn at one pixel to one pixel, and is bigger than any player's, so it is only ever
cropped. Kiki agreed to this version on 2026-12-22; nothing here comes from a picture.
"""
import math, os, sys
import numpy as np
from PIL import Image

W, H = 480, 352                       # the view it was composed in
CW, CH = 800, 608                     # the canvas, with the same middle
OX, OY = (CW - W) // 2, (CH - H) // 2


def h(s): return tuple(int(s[i:i + 2], 16) for i in (0, 2, 4))
VOID = h('0b0b16'); VOID2 = h('121327'); VOID3 = h('1b1c38')
HAIR = [h('2a2747'), h('453f6e'), h('6f669c'), h('a59bcb'), h('dcd6ef')]
SKIN = [h('241c33'), h('3a2d4a'), h('54415f'), h('6e5674')]
LASH = h('e9e4f5')
IRIS = [h('3b1d57'), h('7a2f96'), h('c653cf'), h('f59bea'), h('fff0fb')]
# seven flat bands along the arc, each with a shade, a body and a light
ARC = [(h('8a3f5e'), h('d9738c'), h('ffc2b8')), (h('8f5a3c'), h('dda062'), h('ffe3a1')), (h('7d7a45'), h('c9c878'), h('f6f7bd')),
       (h('3d7f68'), h('6fc9a0'), h('c3f5cf')), (h('35708f'), h('66b7d6'), h('bff0fa')), (h('4a529a'), h('8089d8'), h('c9d0ff')),
       (h('6a478f'), h('a87cd0'), h('e6c8fb'))]
yy, xx = np.mgrid[0:CH, 0:CW]; xx = xx - OX; yy = yy - OY


def smooth(t): return t * t * (3 - 2 * t)


PEARL = [h('4a4570'), h('8f88bb'), h('cfc9e8'), h('f7f4ff')]


def arc_layer(im):
    """One enormous curve. A blade, a halo or a wing: its lower edge could be quills or something running off it."""
    cx, cy, r = 240, 292, 262
    X, Y = xx + .5 - cx, yy + .5 - cy
    ang = np.degrees(np.arctan2(-Y, X))                   # 0 right, 90 up, 180 left
    rad = np.hypot(X, Y)
    t = np.clip((ang - 6) / 178, 0, 1)
    dep = r - rad                                         # depth below the outer edge
    thick = 5 + 27 * np.sin(np.pi * t) ** 0.9
    # quills lie back along the curve instead of hanging straight down
    k = (ang - np.maximum(0, dep - thick * .5) * .30) / 3.6
    i = np.floor(k); f = k - i
    r1 = np.modf(np.abs(np.sin(i * 12.9898) * 43758.5453))[0]
    ln = (12 + 58 * r1 ** 1.6) * np.sin(np.pi * t) ** .8
    reach = thick + ln * (1 - np.abs(f - .5) * 2) ** .55
    on = (dep >= 0) & (dep <= reach) & (ang > 6) & (ang < 184)
    band = np.clip((t * 7 + 0.5 * np.sin(rad / 11.0)).astype(int), 0, 6)
    pal, pr = np.array(ARC, np.uint8), np.array(PEARL, np.uint8)
    blade = on & (dep <= thick)
    v = dep / np.maximum(1, thick)
    im[on] = pr[np.where(f[on] < .34, 2, np.where(f[on] < .72, 1, 0))]
    tip = on & (dep > thick + ln * .45)
    im[tip] = pal[band[tip], np.where(f[tip] < .5, 1, 0)]
    im[blade] = pr[2]
    im[blade & (v < .14)] = pr[3]
    im[blade & (v > .42) & (v < .62)] = pal[band[blade & (v > .42) & (v < .62)], 2]
    im[blade & (v > .62)] = pal[band[blade & (v > .62)], 1]
    im[blade & (v > .92)] = pr[0]


def strand(im, p0, p1, p2, p3, w, tone):
    n = 420
    for i in range(n):
        t = i / (n - 1); a = 1 - t
        x = a**3 * p0[0] + 3*a*a*t * p1[0] + 3*a*t*t * p2[0] + t**3 * p3[0]
        y = a**3 * p0[1] + 3*a*a*t * p1[1] + 3*a*t*t * p2[1] + t**3 * p3[1]
        ww = w * math.sin(math.pi * min(1, .12 + t * .86)) ** .7
        x0, x1 = int(round(x - ww / 2)), int(round(x + ww / 2))
        yi = int(round(y))
        if 0 <= yi + OY < CH:
            for X in range(max(-OX, x0), min(CW - OX, x1 + 1)):
                u = (X - x0 + .5) / (x1 - x0 + 1)
                im[yi + OY, X + OX] = HAIR[min(4, tone + 1)] if u < .28 and ww > 2 else (HAIR[max(0, tone - 1)] if u > .78 and ww > 2 else HAIR[tone])


def hair_layer(im):
    """Long ribbons drifting as they would under water."""
    rng = np.random.default_rng(5)
    for k in range(96):
        side = -1 if k % 2 else 1
        s = (k // 2) / 48
        x0, y0 = 262 + side * (4 + 70 * s), 70 + 40 * s
        reach = 40 + 215 * s + rng.integers(-14, 14)
        sway = 46 * math.sin(s * 9 + side)
        strand(im, (x0 - 22, y0), (x0 - 22 + side * (80 + 60 * s), y0 + 44), (240 + side * (reach * .35) + sway, 215 + 20 * s), (240 + side * reach + sway * 1.6, 372),
               3 + 8 * rng.random(), int(np.clip(rng.random() * 3.4, 0, 3)))


EYE = (352, 252)


def eye_layer(im, gaze=(0, 0), open_=1.0):
    """One eye, larger than the player. Pale lashes, dark skin, nothing else of a face."""
    cx, cy = EYE; w = 62
    X = (xx + .5 - cx) / w; Y = yy + .5 - cy
    tilt = -7 * X
    near = np.hypot(X * 1.0, (Y - 0) / 66)
    sk = near < 9
    d = Y + 34 - 8 * X * X                                # skin planes: brow shadow, lid, cheek
    im[sk] = SKIN[1]
    im[sk & (Y > 24 + 10 * X)] = SKIN[2]
    im[sk & (Y > 44 + 14 * X)] = SKIN[3]
    im[sk & (Y < -46 + 9 * X * X)] = SKIN[0]
    up = tilt - 25 * open_ * np.clip(1 - np.abs(X) ** 2.1, 0, 1) ** .9
    lo = tilt + 15 * np.clip(1 - np.abs(X) ** 2.4, 0, 1)
    crease = up - 11 - 3 * (1 - X * X)
    lid = (np.abs(X) < 1.0) & (Y >= crease) & (Y < up)
    im[lid] = SKIN[2]
    im[(np.abs(X) < 1.04) & (np.abs(Y - crease) < 1.0)] = SKIN[0]
    ball = (np.abs(X) < 1) & (Y >= up) & (Y <= lo)
    im[ball] = h('8f86b5')
    im[ball & (Y < up + 7)] = h('5a5284')
    gx, gy = cx + gaze[0], cy - 4 + gaze[1]
    rr = np.hypot(xx + .5 - gx, yy + .5 - gy)
    a = np.arctan2(yy + .5 - gy, xx + .5 - gx)
    for lim, c in ((21, IRIS[0]), (19, IRIS[1]), (15.5, IRIS[2]), (10.5, IRIS[3])):
        im[ball & (rr < lim)] = c
    spoke = (np.cos(a * 9) > .72) & (rr > 9) & (rr < 18)
    im[ball & spoke] = IRIS[1]
    im[ball & (rr < 7.5)] = VOID
    im[ball & (rr < 19) & (Y < up + 6)] = IRIS[0]
    # what it is looking at: a small upright figure, lit, in the pupil
    for dx, dy, ww, hh in ((-1, -4, 2, 2), (-2, -2, 4, 4), (-1, 2, 1, 3), (1, 2, 1, 3)):
        x0, y0 = int(gx) + dx, int(gy) + dy
        blk = np.zeros((CH, CW), bool); blk[OY + y0:OY + y0 + hh, OX + x0:OX + x0 + ww] = True
        im[blk & ball] = IRIS[4]
    # lashes: pale, long and flat, from both lids
    im[(np.abs(X) < 1.03) & (Y >= up - 2.4) & (Y < up + 1.2)] = LASH
    im[(np.abs(X) < .97) & (np.abs(Y - lo) < .8)] = HAIR[3]
    for k in range(17):
        u = -1.0 + 2.0 * k / 16
        y0 = -7 * u - 25 * open_ * max(0, 1 - abs(u) ** 2.1) ** .9
        L = 9 + 7 * (k % 3 == 0) + 7 * abs(u)
        for s in range(int(L)):
            q = s / L
            x = cx + u * w + u * 17 * q; y = cy + y0 - 1 - (9 * q - 4 * q * q) * (1 if open_ > .4 else -1)
            im[OY + int(y), OX + int(x)] = LASH
            if q < .5: im[OY + int(y), OX + int(x) + 1] = HAIR[3]


PALM = (106, 268)


def hand_layer(im):
    """A long hand resting on the other side of the glass, pale only where the fingertips press."""
    cx, cy = PALM
    fing = [((-20, 2), (-44, -22), (-58, -46), 7.4), ((-15, -24), (-25, -70), (-31, -112), 6.4), ((-3, -30), (-4, -82), (-3, -130), 6.6),
            ((9, -27), (17, -76), (25, -118), 6.2), ((19, -18), (35, -54), (49, -86), 5.4)]
    body = (((xx + .5 - cx) / 25) ** 2 + ((yy + .5 - cy) / 33) ** 2 <= 1) | ((np.abs(xx + .5 - cx - 1) < 14 + np.maximum(0, yy - cy - 40) * .06) & (yy > cy))
    light = np.zeros_like(body); mid = np.zeros_like(body); fold = np.zeros_like(body)

    def seg(p, q, r0, r1):
        px, py = xx + .5 - cx - p[0], yy + .5 - cy - p[1]; vx, vy = q[0] - p[0], q[1] - p[1]
        t = np.clip((px * vx + py * vy) / (vx * vx + vy * vy), 0, 1)
        return np.hypot(px - vx * t, py - vy * t) / (r0 + (r1 - r0) * t), t
    for p, q, e, r in fing:
        d0, t0 = seg(p, q, r, r * .86); d1, t1 = seg(q, e, r * .86, r * .74)
        body |= (d0 <= 1) | (d1 <= 1)
        mid |= ((d0 < .5) & (t0 > .3)) | (d1 < .5)
        fold |= ((d0 <= 1) & (t0 > .95) & (d1 > .2) & (t1 < .06))
        light |= ((xx + .5 - cx - e[0]) / (r * .66)) ** 2 + ((yy + .5 - cy - e[1]) / (r * .9)) ** 2 <= 1
    edge = body & ~(np.roll(body, 1, 0) & np.roll(body, -1, 0) & np.roll(body, 1, 1) & np.roll(body, -1, 1))
    im[body] = SKIN[0]; im[mid] = SKIN[1]; im[fold] = VOID
    im[edge] = HAIR[1]
    im[light] = h('9c84a0')
    ring = light & ~(np.roll(light, 1, 0) & np.roll(light, 1, 1)); im[ring] = LASH


def beyond():
    """Everything on the other side but the eye."""
    im = np.zeros((CH, CW, 3), np.uint8); im[:] = VOID
    hair_layer(im); arc_layer(im); hand_layer(im)
    return im


def eye(gaze=(0, 0), open_=1.0):
    im = np.zeros((CH, CW, 3), np.uint8); im[:] = SKIN[1]
    eye_layer(im, gaze, open_)
    return im




ME = (240, 176)                     # the Esper, and the point the glass breaks from
HELD = (106, 270)                   # where the lurch throws them: into the hand
EDGE = h('c8faff'); EDGE2 = h('426789'); GAP = h('05050b')
OWN = [(213, 160), (246, 143), (272, 177), (247, 206), (220, 198)]
SEES = [(258, 262), (300, 205), (430, 188), (444, 246), (350, 316)]
TOUCH = [(34, 262), (66, 122), (150, 112), (182, 220), (112, 316)]


def inside(poly):
    m = np.zeros((CH, CW), bool); X, Y = xx + .5, yy + .5
    for i in range(len(poly)):
        (x1, y1), (x2, y2) = poly[i], poly[(i + 1) % len(poly)]
        if y1 == y2: continue
        m ^= ((y1 > Y) != (y2 > Y)) & (X < (x2 - x1) * (Y - y1) / (y2 - y1) + x1)
    return m


def shards(seed):
    """Long cracks run out from the Esper and shorter ones join them, so the pieces are splinters, not cells."""
    rng = np.random.default_rng(seed)
    n = 13
    A = np.sort((np.arange(n) + rng.random(n) * .8) / n * 2 * math.pi)
    rings = np.array([34, 78, 138, 216, 330, 520])
    Rk = rings[None, :] * (1 + (rng.random((n, 6)) - .5) * .52)
    X, Y = xx + .5 - ME[0], yy + .5 - ME[1]
    a = np.arctan2(Y, X) % (2 * math.pi); r = np.hypot(X, Y)
    k = (np.searchsorted(A, a) - 1) % n
    lab = np.zeros((CH, CW), int)
    P = lambda i, j: (Rk[i, j] * math.cos(A[i]), Rk[i, j] * math.sin(A[i]))
    ring = np.zeros((CH, CW), int)
    for i in range(n):
        m = k == i; q = (i + 1) % n
        for j in range(6):
            (x1, y1), (x2, y2) = P(i, j), P(q, j)
            out = (x2 - x1) * (Y - y1) - (y2 - y1) * (X - x1) < 0
            ring[m & out] = j + 1
        for j in range(1, 6):                      # half the pieces split corner to corner
            if rng.random() < .55:
                (x1, y1), (x2, y2) = (P(i, j - 1), P(q, j)) if rng.random() < .5 else (P(q, j - 1), P(i, j))
                lab[m & (ring == j) & ((x2 - x1) * (Y - y1) - (y2 - y1) * (X - x1) < 0)] = 1000
    lab += k * 10 + ring + 10
    for i, poly in ((1, OWN), (2, SEES), (3, TOUCH)): lab[inside(poly)] = i
    lab[inside(OWN)] = 1
    ids, lab = np.unique(lab, return_inverse=True); lab = lab.reshape(CH, CW)
    # splinters too thin to read join the dark
    pts = [(xx[lab == i].mean(), yy[lab == i].mean(), int((lab == i).sum())) for i in range(len(ids))]
    return ids, lab, pts


def edges(lab):
    """The dark gap round every piece, and the cut faces that catch light from the upper left."""
    def sh(dx, dy):
        p = np.pad(lab, 6, mode='edge'); return p[6 + dy:6 + dy + CH, 6 + dx:6 + dx + CW]
    gap = np.zeros((CH, CW), bool)
    for dx, dy in ((1, 0), (0, 1), (1, 1), (-1, 0), (0, -1)): gap |= sh(dx, dy) != lab
    up = (sh(0, -2) != lab) | (sh(0, -3) != lab); left = (sh(-2, 0) != lab) | (sh(-3, 0) != lab)
    return gap, up & ~gap, left & ~up & ~gap



def kinds(cell, seed, b):
    """What each piece looks at: 1 the other side, 0 the room, 2 nothing."""
    ids, lab, pts = cell; rng = np.random.default_rng(seed + 50); out = {}
    for i, (x, y, area) in enumerate(pts):
        busy = (b[lab == i].max(1) > 60).mean(); q = rng.random()
        out[i] = 2 if area < 60 else (int(q < .60) if busy > .34 else (2 if q < .13 else 0))
    return out


def shifts(cell, seed):
    """How far each piece slides what is behind it at a spread of one, in pixels."""
    ids, lab, pts = cell; rng = np.random.default_rng(seed + 9); out = {}
    for i, (x, y, _) in enumerate(pts):
        q = 4 + 12 * rng.random(); dx, dy = x - ME[0], y - ME[1]; r = math.hypot(dx, dy) + 1
        out[i] = (int(round(dx / r * q)), int(round(dy / r * q)))
    return out


def glass(cell, ks, sh, other, look, spread, slide, own=0):
    """One step of the break. Clear where the live screen shows through."""
    ids, lab, pts = cell; out = np.zeros((CH, CW, 4), np.uint8); out[..., :3] = VOID; out[..., 3] = 255
    for i in range(len(pts)):
        m = lab == i
        if ids[i] == 1 and own == 0: out[m] = 0; continue
        if ids[i] == 2: out[m, :3] = look[m]; continue
        if ids[i] == 3 or ks[i] == 1: out[m, :3] = other[m]; continue
        if ks[i] == 2: continue
        # a piece that would still show the Esper in the middle looks at the other side instead
        dx, dy = sh[i][0] * spread + slide[0], sh[i][1] * spread + slide[1]
        ghost = m & (np.abs(xx + .5 - ME[0] - dx) < 15) & (np.abs(yy + .5 - ME[1] - dy) < 17)
        if (slide != (0, 0) or spread >= 1) and ghost.sum() > 24: out[m, :3] = other[m]; continue
        out[m] = 0
    gap, up, left = edges(lab)
    out[up] = (*EDGE, 255); out[left] = (*EDGE2, 255); out[gap] = (*GAP, 255)
    return out


def cracks(cell, reach):
    out = np.zeros((CH, CW, 4), np.uint8); r = np.hypot(xx - ME[0], yy - ME[1]); gap, up, _ = edges(cell[1])
    out[up & (r < reach * .8)] = (*h('2a2747'), 255); out[gap & (r < reach)] = (*EDGE, 255); return out


if __name__ == '__main__':
    out = sys.argv[1]; os.makedirs(out, exist_ok=True); seed = 3
    cell = shards(seed); b = beyond(); ks = kinds(cell, seed, b); sh = shifts(cell, seed); ids, lab, pts = cell
    sx, sy = HELD[0] - ME[0], HELD[1] - ME[1]
    steps = [cracks(cell, 120), glass(cell, ks, sh, b, eye((10, 3), .35), .4, (0, 0)), glass(cell, ks, sh, b, eye((10, 3)), 1, (0, 0)),
             glass(cell, ks, sh, b, eye((-4, 1), .8), 1.6, (sx // 4, sy // 4)), glass(cell, ks, sh, b, eye((-21, 2)), 2.2, (sx // 2, sy // 2)),
             cracks(cell, 80), cracks(cell, 50)]
    for i, im in enumerate(steps): Image.fromarray(im).save(os.path.join(out, f'glass-{i}.png'), optimize=True)
    c = np.full((CH, CW, 3), 128, np.uint8)
    for i in range(len(pts)):
        if ids[i] == 1: continue
        m = lab == i; c[m, 0] = 128 + sh[i][0]; c[m, 1] = 128 + sh[i][1]
    c[lab == list(ids).index(1), 2] = 255                 # the Esper's own piece
    Image.fromarray(c).save(os.path.join(out, 'cells.png'), optimize=True)
    with open(os.path.join(out, 'cells.png.yml'), 'w', newline='\n') as f: f.write('# Numbers, not colours: see Tools/_WG/Psionics/Breach.\nsrgb: false\n')
