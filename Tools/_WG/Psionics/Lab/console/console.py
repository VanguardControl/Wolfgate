"""Esper Lab control console: bodies, joystick, keys and screen, four facings on a 64x96 canvas.

The canvas centre is the middle of the two-tile footprint, so every facing turns about the same point.
"""
import math, os, sys
import numpy as np
from PIL import Image
import quantum as Q

W, H = 64, 96
def h(s): return tuple(int(s[i:i + 2], 16) for i in (0, 2, 4))
K, D, d, m = h('202238'), h('333651'), h('515978'), h('747fa0')
n, o, p, w = h('99a6c1'), h('bccade'), h('dce7f0'), h('f3f7fb')
G4, G3, G2, G1 = h('fff1b7'), h('f5c579'), h('c48a4c'), h('885339')
V1, V2, V3, V4 = h('3b2b61'), h('684798'), h('a279cd'), h('d9b2ff')
C1, C2, C3, C4, C5 = h('426789'), h('6ca2c6'), h('8ce6fd'), h('c8faff'), h('f8ffff')
R1, R2 = h('8f3a4a'), h('ff7a86')
NIGHT = Q.NIGHT
STICK_PAL = {'K': K, 'p': p, 'w': w, 'o': o, 'n': n, 'm': m, 'd': d, 'D': D, 'V': V2, 'L': V3, 'S': V4, 'G': G4, 'g': G3, 'q': G2}


class Pic:
    def __init__(self):
        self.a = np.zeros((H, W, 4), np.uint8)

    def set(self, x, y, c):
        if 0 <= x < W and 0 <= y < H:
            self.a[y, x, :3] = c
            self.a[y, x, 3] = 255

    def on(self, x, y):
        return 0 <= x < W and 0 <= y < H and self.a[y, x, 3] > 0

    def rows(self, spans, c):
        """spans: {y: (x0, x1)} inclusive."""
        for y, (x0, x1) in spans.items():
            for x in range(x0, x1 + 1):
                self.set(x, y, c(x, y) if callable(c) else c)

    def rect(self, x0, y0, x1, y1, c):
        self.rows({y: (x0, x1) for y in range(y0, y1 + 1)}, c)

    def poly(self, pts, c):
        k = len(pts)
        for y in range(H):
            for x in range(W):
                X, Y, ins = x + 0.5, y + 0.5, False
                for i in range(k):
                    (x1, y1), (x2, y2) = pts[i], pts[(i + 1) % k]
                    if (y1 > Y) != (y2 > Y) and X < (x2 - x1) * (Y - y1) / (y2 - y1) + x1:
                        ins = not ins
                if ins:
                    self.set(x, y, c(x, y) if callable(c) else c)

    def line(self, x0, y0, x1, y1, c):
        k = max(abs(x1 - x0), abs(y1 - y0), 1)
        for i in range(k + 1):
            self.set(round(x0 + (x1 - x0) * i / k), round(y0 + (y1 - y0) * i / k), c)

    def outline(self, c=K):
        s = self.a[:, :, 3] > 0
        g = np.zeros_like(s)
        g[1:] |= s[:-1]; g[:-1] |= s[1:]; g[:, 1:] |= s[:, :-1]; g[:, :-1] |= s[:, 1:]
        g &= ~s
        self.a[g] = (*c, 255)

    def over(self, other):
        k = other.a[:, :, 3] > 0
        self.a[k] = other.a[k]
        return self

    def mirror(self):
        q = Pic(); q.a = self.a[:, ::-1].copy(); return q

    def copy(self):
        q = Pic(); q.a = self.a.copy(); return q

    def image(self):
        return Image.fromarray(self.a, 'RGBA')


# ------------------------------------------------------------------ south and north
GX, GY = 13, 10          # top left of the glass, south facing
AX, AY, AR = 32.0, 32.0, 31.2      # the circle both arms follow


def arm_u(x, y):
    """Where a pixel sits in the left arm: (share of the way to the tip, share across it from the outer edge)."""
    X, Y = AX - (x + 0.5), AY - (y + 0.5)
    if Y < 0:                                  # the root, going down into the desk
        u = (AR - X) / 8.8
        return (0.0, u) if 0 <= u <= 1 and Y > -10 else None
    ang, r = math.degrees(math.atan2(Y, X)), math.hypot(X, Y)
    t = ang / 66
    if t > 1: return None
    thick = 8.4 * (1 - t) ** 0.62 + 0.4
    u = (AR - r) / thick
    return (t, u) if 0 <= u <= 1 else None


def arm():
    """The left arm: a ceramic tusk like the Lantern Anchor's, violet inside, gold at the tip."""
    a = Pic()
    for y in range(H):
        for x in range(W // 2):
            q = arm_u(x, y)
            if not q: continue
            t, u = q
            if t > 0.70: c = G4 if u < 0.3 else (G3 if u < 0.7 else G2)
            elif t > 0.665: c = G1
            elif u < 0.14: c = o
            elif u < 0.46: c = w if t > 0.12 else p
            elif u < 0.62: c = p if t > 0.12 else o
            elif u < 0.76: c = n
            elif u < 0.90: c = V3
            else: c = V2
            a.set(x, y, c)
    return a


def boss(pic, cx, cy):
    """The gold clamp that grips the glass, as on the anchor's arms."""
    pic.rows(cut(cx - 4, cy - 4, cx + 4, cy + 4, 2), K)
    pic.rows(cut(cx - 3, cy - 3, cx + 3, cy + 3, 1), G3)
    pic.rect(cx - 2, cy + 3, cx + 2, cy + 3, G2); pic.rect(cx + 3, cy - 1, cx + 3, cy + 2, G2)
    pic.rect(cx - 2, cy - 3, cx, cy - 3, G4); pic.rect(cx - 3, cy - 2, cx - 3, cy, G4)
    pic.rows(cut(cx - 2, cy - 2, cx + 2, cy + 2, 1), V1)
    pic.rect(cx - 1, cy - 1, cx + 1, cy + 1, V2)
    pic.set(cx, cy, V4); pic.set(cx - 1, cy, V3); pic.set(cx, cy - 1, V3)


def cut(x0, y0, x1, y1, k):
    """Row spans of a rectangle with its corners cut by k."""
    return {y: (x0 + max(0, k - min(y - y0, y1 - y)), x1 - max(0, k - min(y - y0, y1 - y))) for y in range(y0, y1 + 1)}


def frame(dy=0, back=False):
    f = Pic()
    x0, y0, x1, y1 = GX - 3, GY - 3 + dy, GX + Q.SW + 2, GY + Q.SH + 2 + dy
    f.rows(cut(x0, y0, x1, y1, 5), K)
    f.rows(cut(x0 + 1, y0 + 1, x1 - 1, y1 - 1, 5), lambda x, y: (o if y < y0 + 3 else (d if y > y1 - 3 else m)) if not back else (n if y < y0 + 3 else (d if y > y1 - 3 else m)))
    f.rows(cut(x0 + 2, y0 + 2, x1 - 2, y1 - 2, 5), K)
    f.rows(cut(x0 + 3, y0 + 3, x1 - 3, y1 - 3, 4), NIGHT)
    # a gold seam at the middle of the upper rim
    f.rect(29, y0 + 1, 34, y0 + 1, G3); f.set(29, y0 + 1, G4); f.set(34, y0 + 1, G2)
    return f


def glare(pic, dy=0):
    """Two short streaks on the dark glass."""
    for i in range(5):
        pic.set(GX + 31 - i, GY + 3 + i + dy, D)
        if i < 3:
            pic.set(GX + 34 - i, GY + 3 + i + dy, D)


DECK_TOP, DECK_LIP, FLOOR = 36, 48, 61


def finial(pic, cx=31.5, y0=0):
    """A small gold crystal in a ceramic cradle on the upper rim: the anchor's crown in miniature."""
    f = Pic()
    art = ["....Gg....",
           "...GGgq...",
           "o..Gggq..n",
           "wo.Gggq.on",
           ".pwogqnom.",
           "..ponnmd.."]
    pal = {'G': G4, 'g': G3, 'q': G2, 'o': o, 'n': n, 'w': w, 'p': p, 'm': m, 'd': d}
    for j, r in enumerate(art):
        for i, ch in enumerate(r):
            if ch != '.': f.set(int(cx - 4.5) + i, y0 + j, pal[ch])
    f.outline()
    pic.over(f)


def pedestal(b, dy=0, back=False):
    """Everything below the deck: apron, tapered column and foot."""
    Y = lambda v: v + dy
    # foot
    b.rows({Y(58): (13, 50), Y(59): (11, 52), Y(60): (11, 52), Y(61): (13, 50)}, lambda x, y: (o if x < 24 else n) if y == Y(58) else (m if y == Y(59) else (d if y == Y(60) else D)))
    # column
    b.rows({Y(y): (17 + (y - 50) // 4, 46 - (y - 50) // 4) for y in range(50, 58)}, lambda x, y: D if x < 21 or x > 42 else d)
    b.rect(24, Y(53), 39, Y(57), K)
    for k in range(5):
        b.rect(25 + 3 * k, Y(54), 26 + 3 * k, Y(56), D)
    b.rect(18, Y(53), 18, Y(56), m); b.rect(45, Y(53), 45, Y(56), D)
    # apron under the lip
    b.rows({Y(49): (1, 62), Y(50): (2, 61), Y(51): (4, 59), Y(52): (7, 56)}, lambda x, y: {Y(49): w, Y(50): n, Y(51): V2, Y(52): V1}[y])
    if not back:
        b.rect(28, Y(48), 35, Y(51), G3); b.rect(28, Y(51), 35, Y(51), G2); b.rect(29, Y(48), 34, Y(48), G4)
        b.rect(30, Y(49), 33, Y(50), V2); b.set(30, Y(49), V3)


def south_body():
    b = Pic()
    span = {}
    for y in range(DECK_TOP, DECK_LIP + 1):
        k = (DECK_LIP - y) * 4 / 12
        span[y] = (round(1 + k), round(62 - k))
    b.rows(span, lambda x, y: n if y < 37 else (p if y < 39 else (o if y < 47 else p)))
    pedestal(b)
    # control wells, left and right
    for x0, x1 in ((5, 21), (42, 58)):
        b.rows(cut(x0, 38, x1, 46, 2), lambda x, y: m if y < 42 else w)
        b.rows(cut(x0 + 1, 39, x1 - 1, 45, 2), K)
        b.rows(cut(x0 + 2, 40, x1 - 2, 45, 1), h('2a2d47'))
    # stick socket: ceramic collar, gold ring, dark boot
    for y in range(H):
        for x in range(W):
            X, Y = (x - 31.5) / 8.4, (y - 42.0) / 4.7
            r = X * X + Y * Y
            if r <= 1: b.set(x, y, m if y < 42 else n)
            if r <= 0.80: b.set(x, y, G3 if y < 43 else G2)
            if r <= 0.50: b.set(x, y, K)
    b.set(25, 41, G4); b.set(26, 40, G4); b.set(27, 39, G4)
    b.outline()
    out = Pic()
    neck = Pic()                           # the hinge the glass stands on
    neck.rect(20, 33, 43, 37, D); neck.rect(20, 35, 43, 35, V2)
    neck.outline()
    fr = frame(); glare(fr); finial(fr, y0=1)
    out.over(neck).over(fr)
    a = arm(); a.outline()
    out.over(a).over(a.mirror()).over(b)
    boss(out, 6, 27); boss(out, 57, 27)
    return out


STICK = ["..KKKKK..",
         ".KpwwwoK.",
         "KpwKKKonK",
         "KwKVLVKnK",
         "KwKLSLKnK",
         "KpwKKKnmK",
         "GgpwoonmK",
         "KgKonnmK.",
         ".KDdDDDK.",
         ".KDmDDDK.",
         ".KDdDDDK.",
         "..KGgqK..",
         "..KKKKK.."]


def joystick(tx=0.0, ty=0.0, base=(31.5, 42.0), lit=False):
    """A flight stick: rubber boot, steel shaft, dark grip, ceramic head with a violet hat and a gold trigger."""
    s = Pic()
    bx, by = base
    gx, gy = bx + 2.4 * tx, by - 9.0 + 1.3 * ty
    for y in range(H):          # boot
        for x in range(W):
            X, Y = (x - bx) / 4.4, (y - by) / 2.4
            if X * X + Y * Y <= 1: s.set(x, y, V2 if y < by else V1)
    for i in range(9):          # shaft
        t_ = i / 8
        x, y = bx + (gx - bx) * t_, by + (gy + 5 - by) * t_
        for k, c in ((-1, K), (0, o), (1, m), (2, K)):
            s.set(math.floor(x) + k, round(y), c)
    ox, oy = math.floor(gx) - 4, round(gy) - 6
    for j, r in enumerate(STICK):
        for i, ch in enumerate(r):
            if ch == '.': continue
            c = STICK_PAL[ch]
            if lit and ch in 'VLS': c = {'V': C2, 'L': C3, 'S': C5}[ch]
            s.set(ox + i, oy + j, c)
    return s


def keys(f=None, idle=False):
    """Lamps on the deck, drawn unshaded. f: frame of the selected loop; None: unpowered plastic."""
    k = Pic()
    live = f is not None
    q = 0 if f is None else f // 4
    for r in range(3):                      # left well: the key bank
        for i in range(5):
            x, y = 8 + i * 2 + (i + r) % 1, 40 + r * 2
            x = 8 + i * 2 + i // 5
            if r == 2 and i in (0, 4): continue
            c = m
            if idle: c = V2 if (i + r) % 2 else V1
            if live:
                on = (i * 3 + r * 5 + q) % 7
                c = C4 if on == 0 else (C2 if on in (2, 5) else (V3 if on in (1, 4) else V2))
            k.set(x, y, c)
            if i in (1, 3) or r == 2: k.set(x + 1, y, c) if False else None
    for i in range(5):                      # a readout beside the keys
        k.set(19, 40 + i, D)
    lv = 0 if not live else 2 + round(1.5 + 1.5 * math.sin(2 * math.pi * f / Q.N))
    for i in range(lv): k.set(19, 44 - i, C3 if i == lv - 1 else C1)
    if idle: k.set(19, 44, V2)
    for i in range(3):                      # right well: three field sliders
        x = 45 + i * 3
        for y in range(40, 45): k.set(x, y, K)
        pos = 42 if not live else 42 + round(1.6 * math.sin(2 * math.pi * f / Q.N + i * 2.1))
        k.set(x, pos, n if not (idle or live) else (G2 if idle else G4)); k.set(x + 1, pos, m if not (idle or live) else (G1 if idle else G3))
    k.rect(54, 41, 55, 43, R1)              # the guarded containment button
    if idle or live: k.rect(54, 41, 55, 42, R2 if live and q % 2 == 0 else R1)
    k.set(54, 40, G2); k.set(55, 40, G2)
    return k


# ------------------------------------------------------------------ north: seen from behind, through the glass
ND = 9


def down(pic, dy):
    q = Pic(); q.a[dy:] = pic.a[:H - dy]; return q


DIM = {}
for ramp in (Q.CYAN, Q.VIOLET):
    for i, c in enumerate(ramp): DIM[c] = ramp[max(0, i - 1)]
DIM[Q.GOLD[3]] = Q.GOLD[2]; DIM[Q.GOLD[2]] = Q.GOLD[1]


def north_body():
    b = Pic()
    b.rows({y: (3, 60) for y in range(40, 49)}, lambda x, y: o if y < 46 else p)
    pedestal(b, back=True)
    b.rect(20, 45, 43, 47, m); b.rect(21, 46, 42, 46, V2)
    b.rect(30, 45, 33, 47, G3); b.rect(30, 47, 33, 47, G2)
    b.outline()
    out = Pic().over(b)
    fr = frame(ND, back=True); finial(fr, y0=1 + ND)
    a = down(arm(), ND)
    a.a[52:] = 0
    a.outline()
    out.over(fr).over(a).over(a.mirror())
    out.over(Pic())
    boss(out, 6, 27 + ND); boss(out, 57, 27 + ND)
    # the lip in front of the arms' feet
    for y in range(49, 53):
        for x in range(W):
            if b.on(x, y): out.a[y, x] = b.a[y, x]
    return out


def north_glass(img, stick_pic):
    """The screen from behind: mirrored, one step dimmer, with the stick's shadow and the two rear ribs."""
    g = Pic()
    paint_glass(g, img, ND, flip=True)
    for y in range(H):
        for x in range(W):
            if g.on(x, y):
                c = DIM.get(tuple(int(v) for v in g.a[y, x, :3]))
                if c: g.a[y, x, :3] = c
                if stick_pic is not None and stick_pic.on(x, y):
                    c = tuple(int(v) for v in g.a[y, x, :3])
                    g.a[y, x, :3] = DIM.get(DIM.get(c, c), (13, 14, 29)) if c not in (NIGHT, Q.GRID, Q.GRID2) else (13, 14, 29)
                if x in (GX + 9, GX + 28): g.a[y, x, :3] = D
    return g


# ------------------------------------------------------------------ east (west is its mirror)
EX, EY = 27.0, 66.0                      # foot of the glass, near end
EA, EB, EC = 0.53, 0.645, 0.80           # lean, length and rise per south-facing pixel


def east_at(xs, hz):
    return EX - EA * hz, EY - EB * xs - EC * hz


def east_quad(x0, x1, z0, z1, k):
    pts = [(x0 + k, z0), (x1 - k, z0), (x1, z0 + k), (x1, z1 - k), (x1 - k, z1), (x0 + k, z1), (x0, z1 - k), (x0, z0 + k)]
    return [east_at(*q) for q in pts]


GZ = 4.6                                  # height of the glass's lower edge above the deck


def tusk(pts, w0):
    a = Pic()
    k = 160
    acc = {}
    for i in range(k + 1):
        t = i / k
        # quadratic-ish path through the points
        j = min(len(pts) - 2, int(t * (len(pts) - 1))); u = t * (len(pts) - 1) - j
        x = pts[j][0] + (pts[j + 1][0] - pts[j][0]) * u; y = pts[j][1] + (pts[j + 1][1] - pts[j][1]) * u
        acc.setdefault(round(y), []).append((x, t))
    for y, v in acc.items():
        x = sum(q[0] for q in v) / len(v); t = sum(q[1] for q in v) / len(v)
        wd = max(1.0, w0 * (1 - t) ** 0.6 + 0.6)
        x0 = round(x - wd / 2); n_ = max(1, round(wd))
        for i in range(n_):
            u = (i + 0.5) / n_
            if t > 0.70: c = G4 if u < 0.4 else (G3 if u < 0.8 else G2)
            elif t > 0.665: c = G1
            else: c = o if u < 0.16 else (w if u < 0.5 else (p if u < 0.66 else (n if u < 0.82 else V3)))
            a.set(x0 + i, y, c)
    return a


def east_body():
    out = Pic()
    # deck: a long ceramic top, seen end on
    b = Pic()
    b.rows({y: (24, 45) for y in range(26, 67)}, lambda x, y: w if x == 45 else (p if x > 42 else (o if x > 27 else n)))
    # wells: sliders far, keys near
    for y0, y1 in ((28, 38), (53, 63)):
        b.rows(cut(30, y0, 42, y1, 2), lambda x, y: m if x < 36 else w)
        b.rows(cut(31, y0 + 1, 41, y1 - 1, 2), K)
        b.rows(cut(32, y0 + 2, 40, y1 - 2, 1), h('2a2d47'))
    for y in range(H):
        for x in range(W):
            X, Y = (x - 36) / 6.4, (y - 46) / 5.6
            r = X * X + Y * Y
            if r <= 1: b.set(x, y, m if y < 46 else n)
            if r <= 0.80: b.set(x, y, G3 if y < 47 else G2)
            if r <= 0.48: b.set(x, y, K)
    b.set(32, 43, G4); b.set(33, 42, G4); b.set(31, 44, G4)
    # near end: lip, apron, column, foot
    b.rows({67: (24, 45), 68: (24, 45), 69: (25, 44), 70: (27, 42)}, lambda x, y: {67: w, 68: n, 69: V2, 70: V1}[y])
    b.rect(33, 66, 37, 69, G3); b.rect(33, 69, 37, 69, G2); b.rect(34, 67, 36, 68, V2); b.set(34, 67, V3); b.rect(33, 66, 37, 66, G4)
    b.rect(28, 71, 40, 74, D); b.rect(29, 71, 30, 74, d); b.rect(33, 72, 33, 74, K); b.rect(35, 72, 35, 74, K); b.rect(37, 72, 37, 74, K)
    b.rows({75: (25, 43), 76: (24, 44), 77: (24, 44), 78: (25, 43)}, lambda x, y: {75: o if x < 32 else n, 76: m, 77: d, 78: D}[y])
    b.outline()
    # far arm, then the glass, then the near arm
    far = tusk([east_at(60, 0), east_at(61, 10), east_at(59, 22), east_at(55, 31), east_at(51, 35.5)], 7.0); far.outline()
    near = tusk([east_at(1, -1), east_at(0, 10), east_at(3, 22), east_at(10, 32), east_at(17, 38)], 6.5); near.outline()
    out.over(far)
    fr = Pic()
    z0, z1 = GZ - 3.4, GZ + Q.SH + 5.0
    fr.poly(east_quad(8.5, 54.5, z0 - 1.6, z1 + 1.8, 5), K)
    fr.poly(east_quad(10.2, 52.8, z0 + 0.4, z1, 5), lambda x, y: o if x < 15 else K)
    fr.poly(east_quad(11.8, 51.2, z0 + 2.4, z1 - 2.2, 4.5), K)
    out.over(fr)
    out.over(b)
    g = east_glass(None)
    out.over(g).over(near)
    fx, fy = east_at(31.5, GZ + Q.SH + 6.5)
    c_ = Pic()
    for j, r in enumerate(['.G.', 'GGg', 'Ggq', 'pgn', 'wpn']):
        for i, ch in enumerate(r):
            if ch != '.': c_.set(round(fx) - 1 + i, round(fy) - 4 + j, STICK_PAL[ch])
    c_.outline(); out.over(c_)
    bx, by = east_at(3, 9)
    boss(out, round(bx) - 0, round(by))
    return out


def east_uv():
    for y in range(H):
        for x in range(W):
            hz = (EX - (x + 0.5)) / EA
            u, v = (EY - (y + 0.5) - EC * hz) / EB - 13, GZ + Q.SH - hz
            if 0 <= u < Q.SW and 0 <= v < Q.SH and min(u, Q.SW - u) + min(v, Q.SH - v) >= 3.4:
                yield x, y, u, v


def east_glass(img, mode=None, f=0):
    """The glass at a slant. The cloud is averaged over the patch each narrow pixel covers, then given its colours."""
    g = Pic()
    den = Q.density(mode, f) if mode else None
    for x, y, u, v in east_uv():
        c = NIGHT
        if mode:
            xx, yy = int(u), int(v)
            q = tuple(int(k) for k in img[yy, xx])
            if q in (Q.GRID, Q.GRID2, Q.GOLD[2]) and (xx < 8 or q == Q.GRID): c = q
            if den is not None:
                k = Q.SS
                a0, a1, b0, b1 = max(0, int((v - 0.95) * k)), int((v + 0.95) * k) + 1, max(0, int((u - 0.8) * k)), int((u + 0.8) * k) + 1
                I, S = den[0][a0:a1, b0:b1].mean(), den[1][a0:a1, b0:b1].mean()
                l = int(Q.level(I * (1.12 if mode == 'on' else 1)))
                if mode == 'idle': l = min(l, 3)
                if l: c = (Q.CYAN if S < 0 else Q.VIOLET)[l - 1]
                if mode == 'on' and abs(u - Q.CX) < 0.9 and abs(v - Q.CY + 0.5) < 1.0: c = Q.GOLD[2]
            elif f == 1:
                r = math.hypot((u - Q.CX), (v - Q.CY))
                if abs(u - Q.CX) < 0.9 or abs(v - Q.CY) < 1.0:
                    c = C5 if r < 2.5 else (C3 if r < 4.5 else (V3 if r < 6.5 else c))
            else:
                hit = 0
                for sx in (-3.5, 3.5):
                    d_ = math.hypot(u - Q.CX - sx, (v - Q.CY) * 1.15)
                    for w_ in range(2):
                        R = (f - 1) * 3.6 - w_ * 6.0
                        if R > 0 and abs(d_ - R) < 1.05: hit += 1
                if hit >= 2: c = C5
                elif hit: c = V3 if u < Q.CX else C2
        g.set(x, y, c)
    return g


STICK_E = ["..KKKKK..",
           ".KpwwwoK.",
           "KKpwwoonK",
           "KVKwwoonK",
           "KLVKwonnK",
           "KVKpoonmK",
           ".KGgonnmK",
           "KGKKDDDK.",
           "KgKDmDDK.",
           ".KKDdDDK.",
           "..KDdDDK.",
           "..KGggqK.",
           "...KKKK.."]


def joystick_e(tx=0.0, ty=0.0, lit=False):
    """From the operator's right: the hat faces the glass, the trigger hangs under it."""
    s = Pic()
    bx, by = 36.0, 46.0
    gx, gy = bx + 2.0 * ty, by - 9.0 - 1.4 * tx          # towards the operator is to the right
    for y in range(H):
        for x in range(W):
            X, Y = (x - bx) / 3.6, (y - by) / 2.9
            if X * X + Y * Y <= 1: s.set(x, y, V2 if y < by else V1)
    for i in range(9):
        t_ = i / 8
        x, y = bx + (gx - bx) * t_, by + (gy + 5 - by) * t_
        for k, c in ((-1, K), (0, o), (1, m), (2, K)): s.set(math.floor(x) + k, round(y), c)
    ox, oy = math.floor(gx) - 4, round(gy) - 6
    for j, r in enumerate(STICK_E):
        for i, ch in enumerate(r):
            if ch == '.': continue
            c = STICK_PAL[ch]
            if lit and ch in 'VLS': c = {'V': C2, 'L': C4, 'S': C5}[ch]
            s.set(ox + i, oy + j, c)
    return s


def keys_e(f=None, idle=False):
    k = Pic(); live = f is not None; q = 0 if f is None else f // 4
    for r in range(3):
        for i in range(4):
            c = m
            if idle: c = V2 if (i + r) % 2 else V1
            if live:
                on = (i * 3 + r * 5 + q) % 7
                c = C4 if on == 0 else (C2 if on in (2, 5) else (V3 if on in (1, 4) else V2))
            k.set(34 + r * 2, 61 - i * 2, c)
    lv = 0 if not live else 1 + round(1.5 + 1.5 * math.sin(2 * math.pi * f / Q.N))
    for i in range(lv): k.set(38 - i, 55 - 0, C3 if i == lv - 1 else C1) if False else None
    for i in range(3):
        y = 36 - i * 2
        for x in range(33, 39): k.set(x, y, K)
        pos = 36 if not live else 36 + round(1.6 * math.sin(2 * math.pi * f / Q.N + i * 2.1))
        k.set(pos, y, n if not (idle or live) else (G2 if idle else G4)); k.set(pos - 1, y, m if not (idle or live) else (G1 if idle else G3))
    k.rect(38, 30, 39, 31, R2 if live and q % 2 == 0 else R1)
    return k


def paint_glass(pic, img, dy=0, flip=False):
    mk = Q.glass_mask()
    a = img[:, ::-1] if flip else img
    for y in range(Q.SH):
        for x in range(Q.SW):
            if mk[y, x]: pic.set(GX + x, GY + y + dy, a[y, x])


def scene(face, mode, f=0):
    """One finished picture. mode: off, idle, wake, on."""
    img = {'off': None, 'idle': lambda: Q.idle(f), 'wake': lambda: Q.wake(f), 'on': lambda: Q.selected(f)}[mode]
    img = img() if img else None
    lit = mode in ('wake', 'on')
    tx, ty = Q.stick(f) if mode == 'on' else ((0.0, 0.0) if mode != 'wake' else (0.0, max(0, (f - 6) / 4)))
    kf = f if mode == 'on' else (0 if mode == 'wake' and f > 1 else None)
    if face == 'S':
        q = BODY['S'].copy()
        if img is not None: paint_glass(q, img)
        return q.over(keys(kf, mode == 'idle')).over(joystick(tx, ty, lit=lit))
    if face == 'N':
        q = BODY['N'].copy()
        st = joystick(-tx, -ty)
        if img is not None: q.over(north_glass(img, st))
        return q
    q = BODY['E'].copy()
    if img is not None: q.over(east_glass(img, mode, f))
    q.over(keys_e(kf, mode == 'idle')).over(joystick_e(tx, ty, lit))
    return q if face == 'E' else q.mirror()


BODY = {'S': south_body(), 'N': north_body(), 'E': east_body()}
BODY['N'].over(north_glass(np.full((Q.SH, Q.SW, 3), NIGHT, np.uint8), None))
