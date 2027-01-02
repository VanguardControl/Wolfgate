"""Manifest gear drawn as standing waves: no metal and no handles, only light in the Esper's colour.

Two layers a state. `-c1` holds greys the game multiplies by the Esper's colour; `-core` stays white.
"""
import math
import numpy as np
from PIL import Image

NF = 8                       # frames in every loop
TAU = 2 * math.pi


class Lay:
    """A colour layer (grey, alpha) and a white core layer, both w by h."""
    def __init__(self, w=32, h=32):
        self.w, self.h = w, h
        self.g = np.zeros((h, w), np.uint8); self.a = np.zeros((h, w), np.uint8); self.k = np.zeros((h, w), np.uint8)
        self.ec = np.zeros((h, w), bool)      # which pixels belong to the echo, which gets its own layer
        self.y, self.x = np.mgrid[0:h, 0:w]

    def put(self, m, grey, alpha=255, under=False):
        m = np.asarray(m, bool)
        if under: m = m & (self.a == 0) & (self.k == 0)
        self.g[m] = grey if np.isscalar(grey) else np.broadcast_to(grey, m.shape)[m]
        self.a[m] = alpha if np.isscalar(alpha) else np.broadcast_to(alpha, m.shape)[m]

    def core(self, m, alpha=255): self.k[np.asarray(m, bool)] = alpha

    def dot(self, x, y, grey=None, core=False, alpha=255):
        x, y = int(math.floor(x)), int(math.floor(y))
        if 0 <= x < self.w and 0 <= y < self.h:
            if core: self.k[y, x] = alpha
            elif self.k[y, x] == 0: self.g[y, x] = grey; self.a[y, x] = alpha; self.ec[y, x] = False

    def images(self):
        c = np.zeros((self.h, self.w, 4), np.uint8); c[..., :3] = self.g[..., None]; c[..., 3] = self.a
        c[self.k == 255] = 0
        w = np.zeros((self.h, self.w, 4), np.uint8); w[self.k > 0, :3] = (253, 253, 255); w[..., 3] = self.k
        return c, w


def grow(m):
    o = m.copy(); o[1:] |= m[:-1]; o[:-1] |= m[1:]; o[:, 1:] |= m[:, :-1]; o[:, :-1] |= m[:, 1:]; return o


def rim(m):
    q = np.pad(m, 1); return m & ~(q[:-2, 1:-1] & q[2:, 1:-1] & q[1:-1, :-2] & q[1:-1, 2:])


def poly(X, Y, pts):
    m = np.zeros(X.shape, bool)
    for i in range(len(pts)):
        (x1, y1), (x2, y2) = pts[i], pts[(i + 1) % len(pts)]
        if y1 != y2: m ^= ((y1 > Y) != (y2 > Y)) & (X < (x2 - x1) * (Y - y1) / (y2 - y1) + x1)
    return m


class Icon:
    """Tool space: u runs from the hand (lower left) to the tip (upper right), v across it, up and left positive."""
    def __init__(self, f, ox=4.0, oy=28.0, ang=45):
        self.f, self.t = f, TAU * f / NF
        self.L = Lay(); a = math.radians(ang)
        X, Y = self.L.x + .5 - ox, -(self.L.y + .5 - oy)
        self.u, self.v = X * math.cos(a) + Y * math.sin(a), -X * math.sin(a) + Y * math.cos(a)
        self.ox, self.oy, self.ang = ox, oy, a

    def at(self, u, v):
        c, s = math.cos(self.ang), math.sin(self.ang)
        return self.ox + u * c - v * s, self.oy - (u * s + v * c)

    def shape(self, pts): return poly(self.u, self.v, pts)

    def body(self, m, k=.62, flow=1):
        """The tool itself: a bright skin, and inside it bands of likelihood drifting toward the tip."""
        L = self.L; e = rim(m); inn = m & ~e
        wave = np.sin(self.u * k - flow * self.t)
        run = np.sin(self.u * k * .5 - flow * self.t)
        L.put(inn, np.where(wave > .2, 253, np.where(wave > -.6, 215, 170)))
        L.put(e, np.where(run > .1, 210, 158), np.where(run > .1, 255, 235))
        self.m = getattr(self, 'm', np.zeros_like(m)) | m

    def wave(self, u0, u1, amp, n, v0=lambda u: 0, step=.25):
        """The standing wave down the middle: fixed nodes, everything between them swinging."""
        for i in range(int((u1 - u0) / step) + 1):
            u = u0 + i * step; q = (u - u0) / (u1 - u0)
            y = amp * math.sin(math.pi * n * q) * math.cos(self.t)
            self.L.dot(*self.at(u, v0(u) + y), core=True)

    def braid(self, u0, u1, amp=1.9, turns=1.5, v0=lambda u: 0):
        """What the hand holds: two strands of light winding round each other."""
        for i in range(int((u1 - u0) * 5) + 1):
            u = u0 + i / 5; q = (u - u0) / (u1 - u0); th = TAU * turns * q - self.t
            fade = 253 if q > .3 or u0 > 9 else (200 if q > .12 else 150)
            for s in (0, math.pi):
                x, y = self.at(u, v0(u) + amp * math.sin(th + s))
                front = math.cos(th + s) > 0
                if front: self.L.dot(x, y, fade)
                elif self.L.a[min(31, max(0, int(y))), min(31, max(0, int(x)))] == 0: self.L.dot(x, y, 120)

    def cage(self, m, twist=.62):
        """A thick grip: ribs of light turning round a hollow, for tools you twist."""
        e = rim(m); rib = np.sin(self.u * twist * 1.6 + self.v * .55 - self.t)
        self.L.put(m & ~e, np.where(rib > .3, 235, 85), np.where(rib > .3, 255, 215)); self.L.put(e, np.where(rib > .3, 200, 135), 235)
        self.m = getattr(self, 'm', np.zeros_like(m)) | m

    def ghost(self, m=None):
        """The same tool in the other place it might be: one faint flat echo that changes sides twice a loop."""
        m = self.m if m is None else m
        by = (2, 2) if self.f < NF / 2 else (-2, -2)
        H, W = m.shape; ys, xs = np.nonzero(m); ys, xs = ys + by[1], xs + by[0]
        ok = (ys >= 0) & (ys < H) & (xs >= 0) & (xs < W); e = np.zeros_like(m); e[ys[ok], xs[ok]] = True
        self.echo = e

    def glow(self):
        L = self.L; s = (L.a > 150) | (L.k > 0)
        L.put(grow(s) & ~s, 150, 95, under=True)
        if hasattr(self, 'echo'):
            L.ec = self.echo & (L.a == 0) & (L.k == 0)
            L.put(rim(self.echo), 170, 105, under=True); L.put(self.echo, 120, 60, under=True)

    def motes(self, pts):
        """Sparks that leave along the axis and go out."""
        for i, (u, v, ph) in enumerate(pts):
            q = ((self.f / NF) + ph) % 1
            if q < .7: self.L.dot(*self.at(u + 5 * q, v * (1 + .5 * q)), core=q < .3, grey=230 if q < .5 else 150)


def knife(f):
    I = Icon(f); m = I.shape([(12.5, 2.4), (31, 2.4), (38.5, 2.0), (34.5, -1.4), (29, -3.9), (15, -4.3), (12.5, -3.2)])
    I.body(m); I.wave(13, 34, 1.3, 3, lambda u: -.4); I.braid(1, 12.5); I.ghost(); I.glow(); I.motes([(33, 5, 0), (22, 6, .45), (28, -6, .7)]); return I.L


def driver(f):
    I = Icon(f); m = I.shape([(13, 1.5), (30, 1.5), (32, 3.0), (37.5, 2.4), (37.5, -2.4), (32, -3.0), (30, -1.5), (13, -1.5)])
    I.body(m, .8, 2); I.wave(14, 31, .1, 1)
    for v in (-1.8, -.9, 0, .9, 1.8): I.L.dot(*I.at(36.6, v), core=True)          # the flat of the tip
    grip = I.shape([(0, 2.4), (1.5, 3.4), (12.5, 3.4), (14, 1.5), (14, -1.5), (12.5, -3.4), (1.5, -3.4), (0, -2.4)])
    I.cage(grip); I.ghost(); I.glow(); I.motes([(33, 6, .1), (33, -6, .6)]); return I.L


def spanner(f):
    I = Icon(f, 3.2, 28.8); r = np.hypot(I.u - 28, I.v)
    jaw = (r < 8) & ~((np.abs(I.v - (I.u - 28) * .18) < 2.9) & (I.u > 27.5))
    I.body(jaw | I.shape([(11, 2.3), (24, 2.3), (24, -2.3), (11, -2.3)])); I.wave(12, 26, 1.1, 2); I.braid(0, 11.5)
    I.ghost(); I.glow(); I.motes([(30, 9, .1), (27, -9, .6)]); return I.L


def cutters(f):
    I = Icon(f); g = .5 + .5 * math.cos(I.t); o = 2.6 + 1.9 * g             # the jaws breathe open and nearly shut
    for s in (1, -1):
        out = [(15.5, -.8), (18.5, 4.4), (24, 5.4 + o * .55), (30, 3.6 + o), (35.5, o * .85 - .6)]
        back = [(30.5, o * .85 - .4), (25.5, o * .75 + .4), (21, 1.6), (18, -1.0)]
        I.body(I.shape([(u, s * v) for u, v in out + back]))
        I.body(I.shape([(17, s * -1.0), (17, s * 1.6), (8, s * 5.6), (2.4, s * 7.0), (1.6, s * 4.8), (7, s * 2.6)]), .8)
        I.wave(3, 15, .4, 2, lambda u, s=s: s * (6.3 - u * .36))
    for d in ((0, 0), (1, 0), (-1, 0), (0, 1), (0, -1)): x, y = I.at(17.2, 0); I.L.dot(x + d[0], y + d[1], core=True)
    I.ghost(); I.glow(); I.motes([(33, 8, .3), (33, -8, .8)]); return I.L


def pry(f):
    I = Icon(f, 2.4, 29); cx, cy = 26.5, -4.6; r = np.hypot(I.u - cx, I.v - cy); a = np.degrees(np.arctan2(I.v - cy, I.u - cx))
    hook = (r > 2.6) & (r < 6.4) & (a > -58) & (a < 96)
    foot = I.shape([(27.5, -8.6), (32.0, -7.2), (29.4, -13.2), (26.8, -12.4)])
    I.body(hook | foot | I.shape([(10, 2.2), (26.6, 2.2), (26.6, -2.1), (10, -2.1)])); I.wave(11, 26, 1.0, 3); I.braid(0, 10.5)
    I.ghost(); I.glow(); I.motes([(31, 4, .1), (32, -12, .6)]); return I.L


def probe(f):
    I = Icon(f); r = np.hypot(I.u - 19, I.v)
    ring = (r < 7.4) & (r > 3.4); I.body(ring, .9)
    for s in (1, -1): I.body(I.shape([(24.2, s * 2.4), (24.2, s * 5.2), (34, s * 4.6), (34, s * 2.8)]), .9)
    x, y = I.at(19, 0); w = 1.3 + .7 * math.cos(I.t)
    I.L.core(np.abs(I.L.x + .5 - x) + np.abs(I.L.y + .5 - y) < w + .4)
    rng = np.random.default_rng(f + 3); v = 3.6                      # the arc that jumps between the prongs
    pu = 33 - 4.0 * ((f / NF) % 1)
    for k in range(29):
        q = k / 28; I.L.dot(*I.at(pu + 1.3 * math.sin(q * 9 + f * 2.4), v - 2 * v * q), core=True)
    I.braid(0, 12); I.ghost(ring); I.glow(); I.motes([(33, 6, .2), (33, -6, .7)]); return I.L


def sabre(f):
    I = Icon(f, 5.5, 29.0, 47)
    bend = lambda u: 3.4 - .0125 * (u - 21) ** 2
    wd = np.clip(2.9 - np.maximum(0, I.u - 25) * .20, .4, 2.9)
    c = 3.4 - .0125 * (I.u - 21) ** 2
    m = (I.u > 9.5) & (I.u < 38.5) & (np.abs(I.v - c) < wd); I.body(m, .55)
    I.wave(11, 36, 1.0, 5, bend); I.braid(0, 10, 1.7, 1.25, lambda u: bend(u) * (u / 10) ** 1.0)
    for i in range(40):                                               # the guard is a single loop of light
        q = i / 39; u, v = 10 - 9.5 * q, 1.6 - 6.4 * math.sin(math.pi * q) ** .8
        I.L.dot(*I.at(u, v), 253 if math.sin(q * 6 - I.t) > 0 else 200)
    I.ghost(m); I.glow(); I.motes([(32, 4, .0), (24, 8, .5), (28, -4, .75)]); return I.L


def twin(f):
    I = Icon(f, 1.5, 30.5, 45); mid = 20.5
    for s in (1, -1):
        U = (I.u - mid) * s; c = s * (2.2 * np.sin((U - 4) / 16 * math.pi)); wd = np.clip(3.1 - np.maximum(0, U - 10) * .31, .35, 3.1)
        I.body((U > 4) & (U < 19.8) & (np.abs(I.v - c) < wd), .6 * s)
        I.wave(mid + s * 6 if s > 0 else mid - 18, mid + 18 if s > 0 else mid - 6, .8, 3, lambda u, s=s: s * 2.2 * math.sin(((u - mid) * s - 4) / 16 * math.pi))
    I.braid(mid - 4.5, mid + 4.5, 2.2, 1.0); I.ghost(); I.glow(); I.motes([(mid + 14, 6, 0), (mid - 16, -6, .5)]); return I.L


def ward(f):
    """A hex, like the lab's seals: rings of light leaving the middle, and one panel that isn't always there."""
    L = Lay(); X, Y = L.x + .5 - 16, L.y + .5 - 16; t = TAU * f / NF
    d = np.maximum(np.abs(X) * .866 + np.abs(Y) * .5, np.abs(Y)); R = 13.6
    m = d < R; e = rim(m); a = np.degrees(np.arctan2(-Y, X)) % 360; sec = (a // 60).astype(int)
    seam = np.zeros_like(m)
    for k in range(3):
        th = math.radians(60 * k); seam |= np.abs(X * math.sin(th) + Y * math.cos(th)) < .55
    w = np.sin(d * .95 - 2 * t / 2 * 1)
    w = np.sin(d * TAU / 6.8 - t)
    L.put(m, np.where(w > .55, 165, np.where(w > -.35, 92, 56)), np.where(w > .55, 215, np.where(w > -.35, 170, 130)))
    gone = (sec == [1, 4][f >= NF / 2]) & m & ~e & (d > 3.4)
    L.put(gone & ((L.x + L.y) % 2 == 0), 90, 80); L.put(gone & ((L.x + L.y) % 2 == 1), 0, 0)
    L.put(seam & m, 205); L.put(e, np.where(np.sin(np.radians(a) * 2 - t) > -.2, 253, 200))
    for i in range(6):
        th = math.radians(60 * i); L.core((np.abs(X - 14.4 * math.cos(th)) < 1) & (np.abs(Y + 14.4 * math.sin(th)) < 1))
    s = 3.2 + .8 * math.cos(t); L.core((np.abs(X) + np.abs(Y) * 1.0 < 2.2) | ((np.abs(X) < .6) & (np.abs(Y) < s)) | ((np.abs(Y) < .6) & (np.abs(X) < s)))
    q = (L.a > 0) | (L.k > 0) | m; L.put(grow(q) & ~q, 150, 95, under=True); return L


ICONS = {'knife': knife, 'probe': probe, 'driver': driver, 'spanner': spanner, 'cutters': cutters, 'pry': pry, 'ward': ward, 'sabre': sabre, 'twin': twin}


# ---------------------------------------------------------------- in the hand
# Worn art always draws on top of the body, so whatever the body should hide is cut away here.
class Held(Icon):
    """The same light at hand size: the fist closes on a gap and the tool grows out of it both ways."""
    def __init__(self, f, x, y, ang):
        super().__init__(f, x, y, ang); self.m = np.zeros((32, 32), bool)

    def bar(self, u0, u1, w=1.5, v0=0): self.add(self.shape([(u0, v0 + w), (u1, v0 + w), (u1, v0 - w), (u0, v0 - w)]))

    def add(self, m):
        m = m & (np.hypot(self.u, self.v) > 1.7); self.m |= m
        self.L.put(m, np.where(np.sin(self.u * .8 - self.t) > -.3, 253, 195))

    def line(self, u0, u1, v0=lambda u: 0, amp=.55, n=2): self.wave(u0, u1, amp, n, v0)

    def tail(self, n=3.2):
        for i in range(int(n * 4)):
            u = -1.8 - i / 4; self.L.dot(*self.at(u, .7 * math.sin(u * 1.6 - self.t)), 220 if i < n * 2 else 140)

    def done(self, mote=None):
        self.glow()
        if mote: self.motes([mote])
        return self.L


def h_knife(f, x, y, a):
    I = Held(f, x, y, a); I.add(I.shape([(1.5, 1.5), (9.5, 1.5), (11.8, .8), (9.5, -1.6), (1.5, -1.6)])); I.line(2.5, 9.5); I.tail(); return I.done((9, 2.5, 0))


def h_driver(f, x, y, a):
    I = Held(f, x, y, a); I.bar(1.5, 5, 1.9); I.bar(5, 9, .8); I.bar(9, 12, 1.6); I.line(5, 9.4, amp=0); I.tail(2.4); return I.done((9, 2.5, .3))


def h_spanner(f, x, y, a):
    I = Held(f, x, y, a); r = np.hypot(I.u - 9.2, I.v); I.bar(1.5, 7, 1.2)
    I.add((r < 3.6) & ~((np.abs(I.v) < 1.25) & (I.u > 8.6))); I.line(2, 6.5); I.tail(); return I.done((9.5, 4.4, .5))


def h_cutters(f, x, y, a):
    I = Held(f, x, y, a); g = .5 + .5 * math.cos(I.t)
    for s in (1, -1):
        I.add(I.shape([(5, s * -.4), (6.5, s * 2.6), (9, s * (2.6 + g)), (12, s * (.6 + 1.6 * g)), (8, s * (.5 + .6 * g))]))
        for i in range(16): u = -3.5 + i / 2; I.L.dot(*I.at(u, s * (5 - u) * .3), 253 if u > 0 else 205) if abs(u) > 1.5 else None
    I.L.dot(*I.at(5, 0), core=True); I.L.dot(*I.at(6, 0), core=True); return I.done((10, 3.4, .2))


def h_pry(f, x, y, a):
    I = Held(f, x, y, a); r = np.hypot(I.u - 9.2, I.v + 2.4); t = np.degrees(np.arctan2(I.v + 2.4, I.u - 9.2))
    I.bar(1.5, 9.4, 1.3); I.add((r > 1.3) & (r < 3.7) & (t > -70) & (t < 95)); I.line(2, 9); I.tail(4); return I.done((11, 2, .1))


def h_probe(f, x, y, a):
    I = Held(f, x, y, a); r = np.hypot(I.u - 4.8, I.v); I.add((r < 3.6) & (r > 1.6))
    for s in (1, -1): I.add(I.shape([(6.5, s * 1.0), (6.5, s * 2.4), (11.2, s * 2.4), (11.2, s * 1.2)]))
    I.L.core(r < 1.0); pu = 10.8 - 2.6 * (f % 4) / 3
    for v in (-1.2, -.6, 0, .6, 1.2): I.L.dot(*I.at(pu + (.5 if int(v * 5) % 2 else 0), v), core=True)
    I.tail(2.4); return I.done((11, 2.6, .4))


def h_sabre(f, x, y, a, s=1):
    I = Held(f, x, y, a); c = lambda u: s * .028 * u * (15.5 - u) * .75
    m = (I.u > 1.5) & (I.u < 15.6) & (np.abs(I.v - s * .021 * I.u * (15.5 - I.u)) < np.clip(1.6 - np.maximum(0, I.u - 9) * .2, .45, 1.6)); I.add(m)
    I.line(2, 15, c, .5, 3)
    for i in range(14): q = i / 13; I.L.dot(*I.at(2.2 - 4.2 * q, -s * 2.3 * math.sin(math.pi * q)), 235)
    return I.done((12, 2.5 * s, .1))


def h_twin(f, x, y, a):
    I = Held(f, x, y, a)
    for s in (1, -1):
        U = I.u * s; I.add((U > 3) & (U < 12.8) & (np.abs(I.v - s * .9 * np.sin((U - 3) / 10 * math.pi)) < np.clip(1.5 - np.maximum(0, U - 8) * .24, .4, 1.5)))
        I.line(3.5 if s > 0 else -12, 12 if s > 0 else -3.5, lambda u, s=s: s * .9 * math.sin((abs(u) - 3) / 10 * math.pi), .4)
        for i in range(8): u = s * (1.4 + i / 4); I.L.dot(*I.at(u, .8 * math.sin(u * 2 - I.t)), 235)
    return I.done((11, 2.4, 0))


def h_ward(f, x, y, squash=1.0):
    """The hex turned to face the way the Esper faces: full in front, a blade of light from the side."""
    L = Lay(); t = TAU * f / NF; X, Y = (L.x + .5 - x) / squash, L.y + .5 - y
    d = np.maximum(np.abs(X) * .866 + np.abs(Y) * .5, np.abs(Y)); m = d < 6.7; e = rim(m); w = np.sin(d * TAU / 4.6 - t)
    L.put(m & ~e, np.where(w > .3, 170, np.where(w > -.4, 105, 65)), np.where(w > .3, 205, np.where(w > -.4, 165, 125)))
    if squash > .6:
        for k in range(3):
            th = math.radians(60 * k); L.put(m & ~e & (np.abs(X * math.sin(th) + Y * math.cos(th)) < .5), 200, 235)
    L.put(e, np.where(np.sin(np.arctan2(-Y, X) * 2 - t) > -.2, 253, 205))
    b = 1.6 if squash > .6 else 1.2; L.core((np.abs(L.x + .5 - x) + np.abs(Y) < b + .5) | ((np.abs(L.x + .5 - x) < .6) & (np.abs(Y) < 2.4 + math.cos(t))))
    q = m | (L.k > 0); L.put(grow(q) & ~q, 150, 95, under=True); return L


HELD = {'knife': (h_knife, 122, 42), 'driver': (h_driver, 135, 38), 'spanner': (h_spanner, 135, 38), 'cutters': (h_cutters, 135, 38),
        'pry': (h_pry, 122, 42), 'probe': (h_probe, 135, 38), 'sabre': (h_sabre, 214, -36), 'twin': (h_twin, 108, 28)}


def flip(L, about):
    """Mirror a layer so column x lands on about - x."""
    o = Lay()
    for k in ('g', 'a', 'k', 'ec'):
        A = getattr(L, k); B = np.zeros_like(A)
        for x in range(32):
            if 0 <= about - x < 32: B[:, about - x] = A[:, x]
        setattr(o, k, B)
    return o


def cut(L, mask):
    for k in ('g', 'a', 'k', 'ec'): getattr(L, k)[mask] = 0
    return L


def held(n, side, d, f, body):
    """side 'right' or 'left', d = 0 south, 1 north, 2 east, 3 west; body = four silhouettes to hide behind."""
    if side == 'left':                                     # the other hand is the mirror image
        return flip(held(n, 'right', (0, 1, 3, 2)[d], f, body), 30 if d < 2 else 31)
    if n == 'ward':
        if d == 0: return h_ward(f, 8.5, 18.5)
        if d == 1: return cut(flip(h_ward(f, 8.5, 18.5), 30), body[1])
        if d == 2: return h_ward(f, 16.5, 18.5, .36)
        return cut(h_ward(f, 9.5, 18.5, .36), body[3])
    fn, front, near = HELD[n]
    if d == 0: return fn(f, 9.0, 20.0, front)
    if d == 1: return cut(flip(fn(f, 9.0, 20.0, front), 30), body[1])
    if d == 2: return fn(f, 14.5, 20.0, near)
    a = 180 - near
    return cut(fn(f, 11.0, 20.0, a) if n != 'sabre' else fn(f, 11.0, 20.0, a, -1), body[3])


def colour(lay, c):
    a, w = lay.images(); a = a.copy(); a[..., :3] = (a[..., :3].astype(int) * np.array(c) // 255).astype(np.uint8)
    o = Image.fromarray(a, 'RGBA'); o.alpha_composite(Image.fromarray(w, 'RGBA')); return o
