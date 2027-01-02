"""The screen animation: a real spinning superposition of electron orbitals, posterised to the lab palette.

field(...) integrates the wavefunction along each line of sight; shade(...) turns it into palette colours.
"""
import math
import numpy as np

SW, SH = 38, 22                 # glass size on the south facing
SS = 3                          # supersampling per pixel
CX, CY = 19.0, 10.6              # orbital centre, in screen pixels
RX, RY = 12.6, 10.4              # its reach across and down
N = 32                          # frames in the selected loop

NIGHT = (20, 22, 42); GRID = (31, 35, 66); GRID2 = (43, 48, 88)
CYAN = [(38, 56, 96), (66, 103, 137), (108, 162, 198), (140, 230, 253), (248, 255, 255)]
VIOLET = [(48, 36, 88), (104, 71, 152), (162, 121, 205), (217, 178, 255), (255, 243, 255)]
GOLD = [(136, 83, 57), (196, 138, 76), (245, 197, 121), (255, 241, 183)]


def stick(f, n=N):
    """Where the stick leans on frame f: a slow circle, which also tips the orbital."""
    a = 2 * math.pi * f / n
    return math.sin(a), math.cos(a)


def weights(f, n=N):
    """Share of the clover (four lobes) and the hexafoil (six lobes)."""
    a = 0.5 - 0.5 * math.cos(2 * math.pi * f / n)
    a = a * a * (3 - 2 * a)
    return 1 - a, a


def rays(tx, ty):
    """Sample points for every line of sight, turned into the orbital's own frame."""
    xs = (np.arange(SW * SS) + 0.5) / SS
    ys = (np.arange(SH * SS) + 0.5) / SS
    zs = np.linspace(-1.5, 1.5, 41)
    X, Y, Z = np.meshgrid((xs - CX) / RX, -(ys - CY) / RY, zs, indexing='xy')
    inc = math.radians(44) + 0.26 * ty          # how far the disc is tipped towards us
    roll = 0.34 * tx
    X, Y = X * math.cos(roll) - Y * math.sin(roll), X * math.sin(roll) + Y * math.cos(roll)
    y2 = Y * math.cos(inc) - Z * math.sin(inc)
    z2 = Y * math.sin(inc) + Z * math.cos(inc)
    return X, y2, z2, Z


def field(f, n=N, amp=1.0, ground=0.0, size=1.0):
    tx, ty = stick(f, n)
    x, y, z, depth = rays(tx, ty)
    x, y, z = x / size, y / size, z / size
    rho = np.sqrt(x * x + y * y) + 1e-6
    r2 = rho * rho + z * z
    phi = np.arctan2(y, x)
    om = 2 * math.pi * f / n
    wd, wf = weights(f, n)
    env = np.exp(-z * z / 0.10)
    d_ = rho ** 2 * np.exp(-rho ** 2 / 0.42) * env * np.cos(2 * phi - 2 * om) * 6.0
    f_ = rho ** 3 * np.exp(-rho ** 2 / 0.36) * env * np.cos(3 * phi - 3 * om) * 8.4
    poles = (np.exp(-((np.abs(z) - 0.62) ** 2) / 0.05 - rho ** 2 / 0.045)) * 1.0 * wd
    s_ = np.exp(-r2 / 0.10) * 1.3
    psi = amp * (wd * d_ + wf * f_ - poles) + ground * s_
    near = 1.0 + 0.55 * depth / 1.5
    dens = psi * psi * near
    return dens.sum(2) * (3.0 / 41), (dens * np.sign(psi)).sum(2) * (3.0 / 41)


def pool(a):
    return a.reshape(SH, SS, SW, SS).mean((1, 3))


LEVELS = (0.075, 0.20, 0.42, 0.70, 0.93)


def level(i):
    return np.digitize(i, LEVELS)      # 0 = none, 1..5


def glass_mask():
    """The glass has cut corners, like the lab's hexes."""
    m = np.ones((SH, SW), bool)
    for y in range(SH):
        for x in range(SW):
            cx, cy = min(x, SW - 1 - x), min(y, SH - 1 - y)
            if cx + cy < 4:
                m[y, x] = False
    return m


def background(img, dim=False):
    """Night glass with a faint polar grid: two rings and cross hairs."""
    img[:, :] = NIGHT
    g = GRID
    for y in range(SH):
        for x in range(SW):
            dx, dy = (x + 0.5 - CX), (y + 0.5 - CY) * 1.36
            rr = math.hypot(dx, dy)
            if abs(rr - 13.0) < 0.55:
                img[y, x] = g
    for x in range(SW):
        if abs(x + 0.5 - CX) > 13.6 and x % 2 == 0 and 7 <= x <= SW - 8:
            img[int(CY), x] = g


def widgets(img, f, n, prof, on=1.0):
    """Left: the energy ladder. Right: the cloud's own vertical profile."""
    wd, wf = weights(f, n)
    rungs = [16, 12, 9, 7]
    lit = 1 if wd > 0.5 else 2
    for i, y in enumerate(rungs):
        c = GRID2
        if on > 0 and i == lit:
            c = GOLD[2]
        img[y, 2:6] = c
    if on > 0:
        img[rungs[lit], 6] = GOLD[3]
    for y in range(5, 17):
        L = int(round(min(1.0, max(0.0, prof[y] - 0.25) / 0.75 * on) * 3)) if on else 0
        for k in range(3):
            x = SW - 3 - k
            if k < L:
                img[y, x] = CYAN[3] if k == L - 1 else CYAN[1]
            elif k == 0:
                img[y, x] = GRID2


def compose(I, S, f, n, sparks=0, seed=0, gain=1.0, on=1.0):
    img = np.zeros((SH, SW, 3), np.uint8)
    background(img)
    i, s = pool(I), pool(S)
    k = gain / max(i.max(), 1e-6)
    i, s = i * k, s * k
    prof = i.sum(1); prof = prof / max(prof.max(), 1e-6)
    widgets(img, f, n, prof, on)
    lv = level(i)
    for y in range(SH):
        for x in range(SW):
            if lv[y, x]:
                img[y, x] = (CYAN if s[y, x] < 0 else VIOLET)[lv[y, x] - 1]
    # the nucleus
    if on:
        cx, cy = int(CX), int(CY)
        for dx, dy in ((0, 0), (-1, 0), (0, -1), (-1, -1)):
            img[cy + dy, cx + dx] = GOLD[2]
        img[cy - 1, cx - 1] = GOLD[3]
    # single detections, drawn where the cloud is likely to be
    if sparks:
        rng = np.random.default_rng(seed)
        p = np.clip(i, 0, 0.7).ravel(); p = p / p.sum()
        for k in rng.choice(p.size, sparks, p=p, replace=False):
            img[k // SW, k % SW] = GOLD[3]
    return img


def selected(f):
    I, S = field(f)
    return compose(I, S, f, N, sparks=2, seed=100 + f)


NI = 8


def idle(f):
    """Nobody at the console: the ground state breathing, colours held low."""
    b = 0.5 - 0.5 * math.cos(2 * math.pi * f / NI)
    I, S = field(0, amp=0.0, ground=0.66 + 0.16 * b, size=1.12 + 0.2 * b)
    img = np.zeros((SH, SW, 3), np.uint8)
    background(img)
    lv = level(pool(I) * 1.2)
    widgets(img, 0, N, np.zeros(SH), 0)
    img[16, 2:6] = VIOLET[1]
    for y in range(SH):
        for x in range(SW):
            if lv[y, x]:
                img[y, x] = VIOLET[min(lv[y, x], 3) - 1]
    return img


NW = 10


def wake(f):
    """Selecting it: the cloud collapses to a point, rings out as two crossing waves, then settles into the loop."""
    img = np.zeros((SH, SW, 3), np.uint8)
    background(img)
    if f == 0:
        I, S = field(0, amp=0, ground=1.0, size=0.6)
        return compose(I, S, 0, N, on=0)
    if f == 1:
        cx, cy = int(CX), int(CY)
        for r, c in ((4, VIOLET[1]), (3, VIOLET[2]), (2, CYAN[3]), (1, CYAN[4])):
            for dx, dy in ((r, 0), (-r, 0), (0, r), (0, -r)):
                if 0 <= cy + dy < SH:
                    img[cy + dy, cx + dx] = c
        img[cy, cx] = CYAN[4]
        img[cy, cx - 6] = img[cy, cx + 6] = VIOLET[1]
        return img
    t_ = f - 1
    if f <= 6:
        for y in range(SH):
            for x in range(SW):
                hit = 0
                for sx in (-3.5, 3.5):
                    d = math.hypot(x + 0.5 - CX - sx, (y + 0.5 - CY) * 1.15)
                    for k in range(3):
                        R = t_ * 3.6 - k * 4.2
                        if R > 0 and abs(d - R) < 0.62:
                            hit += 1
                fade = math.hypot(x + 0.5 - CX, (y + 0.5 - CY) * 1.15) / 20
                if hit >= 2:
                    img[y, x] = CYAN[4] if fade < 0.7 else CYAN[3]
                elif hit == 1:
                    img[y, x] = (VIOLET[2] if fade < 0.45 else VIOLET[1]) if (x < CX) else (CYAN[2] if fade < 0.45 else CYAN[1])
        return img
    g = (f - 6) / 4
    fr = (f - NW) % N
    I, S = field(fr, size=0.7 + 0.3 * g)
    return compose(I, S, fr, N, sparks=6, seed=7 + f, gain=min(1, 0.25 + g), on=1)


def density(mode, f):
    """The raw cloud behind a frame, for facings that see the glass at a slant. None while the waves ring out."""
    if mode == 'on':
        I, S = field(f)
    elif mode == 'idle':
        b = 0.5 - 0.5 * math.cos(2 * math.pi * f / NI)
        I, S = field(0, amp=0.0, ground=0.66 + 0.16 * b, size=1.12 + 0.2 * b)
        return I * 1.2, np.abs(S) * 1.2
    elif mode == 'wake' and f > 6:
        g = (f - 6) / 4
        I, S = field((f - NW) % N, size=0.7 + 0.3 * g)
    else:
        return None
    k = 1 / pool(I).max()
    if mode == 'wake': k *= min(1, 0.25 + (f - 6) / 4)
    return I * k, S * k


if __name__ == '__main__':
    from PIL import Image
    m = glass_mask()
    fr = [idle(f) for f in range(NI)] + [wake(f) for f in range(NW)] + [selected(f) for f in range(N)]
    K = 5; C = 8
    R = math.ceil(len(fr) / C)
    o = Image.new('RGB', (C * (SW + 2) * K, R * (SH + 2) * K), (70, 74, 82))
    for i, a in enumerate(fr):
        a = a.copy(); a[~m] = (70, 74, 82)
        o.paste(Image.fromarray(a).resize((SW * K, SH * K), 0), ((i % C) * (SW + 2) * K, (i // C) * (SH + 2) * K))
    o.save('frames.png'); print(o.size)
