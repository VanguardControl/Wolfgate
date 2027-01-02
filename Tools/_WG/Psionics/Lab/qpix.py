"""Tiny pixel canvas for the Esper lab sprites: palette colours, shapes, auto-outline, RSI writer."""
import json, math, os, random
from PIL import Image

# ASF lab palette, taken from Astra's R6 instruments.
K = (32, 38, 48); D = (48, 54, 68); d = (66, 73, 86); m = (85, 94, 108); n = (100, 108, 122)
o = (121, 131, 145); p = (144, 154, 165); q = (169, 177, 187); r = (188, 196, 203); s = (205, 212, 215)
t = (219, 224, 225); u = (231, 235, 237)
P = (112, 82, 146); Q = (76, 62, 99); B = (225, 197, 143); b = (200, 163, 102); bb = (150, 116, 70)
GLASS = (26, 31, 40); GLASS2 = (38, 46, 60)
RAMP = [K, D, d, m, n, o, p, q, r, s, t, u]
# Greys for the colour channel (multiplied by the player's or device's colour in game).
C1, C2, C3, C4, C5 = (110,) * 3, (150,) * 3, (190,) * 3, (225,) * 3, (253,) * 3


class Px:
    def __init__(self, w=32, h=32):
        self.w, self.h = w, h
        self.a = [[None] * w for _ in range(h)]

    def copy(self):
        c = Px(self.w, self.h)
        c.a = [row[:] for row in self.a]
        return c

    def set(self, x, y, c):
        if 0 <= x < self.w and 0 <= y < self.h:
            self.a[y][x] = c

    def get(self, x, y):
        return self.a[y][x] if 0 <= x < self.w and 0 <= y < self.h else None

    def rect(self, x0, y0, x1, y1, c):
        for y in range(y0, y1 + 1):
            for x in range(x0, x1 + 1):
                self.set(x, y, c)

    def hline(self, x0, x1, y, c):
        self.rect(x0, y, x1, y, c)

    def vline(self, x, y0, y1, c):
        self.rect(x, y0, x, y1, c)

    def inside(self, x, y, cx, cy, rx, ry):
        return ((x + 0.5 - cx) / rx) ** 2 + ((y + 0.5 - cy) / ry) ** 2 <= 1.0

    def ellipse(self, cx, cy, rx, ry, c):
        for y in range(self.h):
            for x in range(self.w):
                if self.inside(x, y, cx, cy, rx, ry):
                    self.set(x, y, c(x, y) if callable(c) else c)

    def ring(self, cx, cy, rx, ry, c, inner=None):
        """Pixels inside the ellipse but outside an inner one (default one pixel thinner)."""
        irx, iry = inner if inner else (rx - 1, ry - 1)
        for y in range(self.h):
            for x in range(self.w):
                if self.inside(x, y, cx, cy, rx, ry) and not (irx > 0 and iry > 0 and self.inside(x, y, cx, cy, irx, iry)):
                    self.set(x, y, c(x, y) if callable(c) else c)

    def clear_ellipse(self, cx, cy, rx, ry):
        for y in range(self.h):
            for x in range(self.w):
                if self.inside(x, y, cx, cy, rx, ry):
                    self.a[y][x] = None

    def outline(self, c=K, only_below=None):
        """Darkest colour round the silhouette (four neighbours)."""
        add = []
        for y in range(self.h):
            for x in range(self.w):
                if self.a[y][x] is None and any(self.get(x + dx, y + dy) is not None for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))):
                    add.append((x, y))
        for x, y in add:
            self.a[y][x] = c

    def blit(self, other, dx=0, dy=0):
        for y in range(other.h):
            for x in range(other.w):
                if other.a[y][x] is not None:
                    self.set(x + dx, y + dy, other.a[y][x])

    def image(self):
        im = Image.new('RGBA', (self.w, self.h), (0, 0, 0, 0))
        px = im.load()
        for y in range(self.h):
            for x in range(self.w):
                if self.a[y][x] is not None:
                    px[x, y] = (*self.a[y][x], 255)
        return im

    def shift(self, dx, dy):
        c = Px(self.w, self.h)
        c.blit(self, dx, dy)
        return c

    def scaled_down(self, box, out_w, out_h):
        """Nearest-neighbour shrink of the box (x0, y0, x1, y1 exclusive) to out size."""
        x0, y0, x1, y1 = box
        c = Px(out_w, out_h)
        for y in range(out_h):
            for x in range(out_w):
                c.a[y][x] = self.get(x0 + int(x * (x1 - x0) / out_w), y0 + int(y * (y1 - y0) / out_h))
        return c


def cyl_shade(x, x0, x1, ramp, light=0.35):
    """Ramp colour for column x of a vertical cylinder spanning x0..x1, lit from the upper left."""
    t_ = (x + 0.5 - x0) / (x1 + 1 - x0)  # 0..1
    ang = (t_ - 0.5) * math.pi
    v = 0.5 + 0.5 * math.cos(ang + light)
    v = max(0.0, min(1.0, v))
    return ramp[min(len(ramp) - 1, int(v * len(ramp)))]


def write_rsi(folder, size, states, copyright_, license_='CC-BY-SA-3.0'):
    """states: list of (name, frames_by_direction[list[list[Px]]], delays or None)."""
    os.makedirs(folder, exist_ok=True)
    meta = {'version': 1, 'license': license_, 'copyright': copyright_, 'size': {'x': size[0], 'y': size[1]}, 'states': []}
    for name, dirs, delays in states:
        nd = len(dirs)
        nf = len(dirs[0])
        total = nd * nf
        cols = math.ceil(math.sqrt(total))
        rows = math.ceil(total / cols)
        sheet = Image.new('RGBA', (cols * size[0], rows * size[1]), (0, 0, 0, 0))
        i = 0
        for di in range(nd):
            for fi in range(nf):
                sheet.paste(dirs[di][fi].image(), ((i % cols) * size[0], (i // cols) * size[1]))
                i += 1
        sheet.save(os.path.join(folder, name + '.png'))
        st = {'name': name}
        if nd > 1:
            st['directions'] = nd
        if nf > 1:
            st['delays'] = [list(delays) for _ in range(nd)]
        meta['states'].append(st)
    with open(os.path.join(folder, 'meta.json'), 'w', newline='\n') as f:
        json.dump(meta, f, indent=2)
        f.write('\n')
