"""Draws the two Celestial Keystones, Tempest and King Tide, and their icons.

python3 draw_celestial.py OUT_DIR
Greyscale `-c1` layers are tinted in the Esper's colour by the client; `-core` layers stay white. One pixel is one
pixel, every tone comes from one short ramp, and the wave's shape is the one WGPsionicTideShape uses.
"""
import json, math, os, sys
import numpy as np
from PIL import Image, ImageDraw

RAMP = [(66, 66, 84), (112, 112, 134), (164, 164, 184), (214, 214, 228), (255, 255, 255)]
CREDIT = "Drawn for Wolfgate by Claude (Anthropic) for Kiki, 2026, after OpenAI Codex's (Astra's) brief. No stock pixels."


def sheet(frames):
    n = len(frames); h, w = frames[0].shape[:2]
    cols = min(n, max(1, 2016 // w)); rows = math.ceil(n / cols)
    out = np.zeros((rows * h, cols * w, 4), np.uint8)
    for i, f in enumerate(frames):
        r, c = divmod(i, cols); out[r * h:(r + 1) * h, c * w:(c + 1) * w] = f
    return Image.fromarray(out)


def rgba(tone, alpha):
    """tone: index into the ramp, -1 for nothing; alpha: per pixel."""
    out = np.zeros(tone.shape + (4,), np.uint8)
    for i, c in enumerate(RAMP):
        out[tone == i, :3] = c
    out[..., 3] = np.where(tone >= 0, alpha, 0)
    return out


# ---- King Tide -----------------------------------------------------------------------------------------------------
TW, TH, TN, ORIGIN = 192, 240, 30, 8
LENGTH, NEAR, FAR = 7.0, .5, 5.0


def front(p):
    """How far the wave has come, in tiles, at p of its life."""
    return LENGTH * (1 - (1 - p) ** 1.5)


def arc(u):
    """How far the edge at u (-1 to 1 across the wave) hangs behind its middle, 0 to 1."""
    return (1 - np.sqrt(1 - .9 * np.clip(np.abs(u), 0, 1) ** 2)) / .684


def half(d):
    return (NEAR + (FAR - NEAR) * np.clip(d, 0, LENGTH) / LENGTH) / 2


def star(mask, cx, cy, long, short):
    """A four-pointed star: one pixel wide at its points, a small lozenge in the middle."""
    h, w = mask.shape; cx, cy = int(round(cx)), int(round(cy))
    for dx, dy, n in ((1, 0, long), (-1, 0, long), (0, 1, short), (0, -1, short)):
        for i in range(n + 1):
            x, y = cx + dx * i, cy + dy * i
            if 0 <= x < w and 0 <= y < h: mask[y, x] = True
    r = max(1, min(long, short) // 4)
    yy, xx = np.mgrid[0:h, 0:w]; mask |= np.abs(xx - cx) + np.abs(yy - cy) <= r


def tide():
    yy, xx = np.mgrid[0:TH, 0:TW]
    a = (xx + .5 - TW / 2) / 32; y = (yy + .5 - ORIGIN) / 32
    rng = np.random.default_rng(7); grain = rng.random((TH, TW))
    streaks = [(rng.uniform(-.85, .85), rng.uniform(.5, 2.6), int(rng.integers(3, 9))) for _ in range(46)]
    body, core = [], []
    for f in range(TN):
        p = (f + 1) / TN; d = front(p); w = half(d)
        u = a / w; bow = min(1.25, d * .36)
        depth = d - bow * arc(u) - y                        # tiles behind the crest
        fade = max(0.0, (p - .74) / .26)
        inside = (np.abs(u) < 1) & (y > 0)
        tone = np.full((TH, TW), -1); alpha = np.zeros((TH, TW), int); white = np.zeros((TH, TW), bool)
        thick = .16 + .46 * (d / LENGTH)
        lip = thick * (1 - .80 * np.abs(u) ** 2.2)          # the crest thins to its two horns
        # what it has already passed: arcs of the same wave, each narrower, thinner and more broken than the last
        for k, (gap, wide, reach, t) in enumerate(((1.25, .055, .90, 3), (2.05, .036, .80, 2), (3.0, .034, .68, 1), (4.1, .03, .55, 0))):
            back = depth - lip - (.10 + .24 * d / LENGTH) * gap
            node = np.abs(np.sin(u * math.pi * (1.5 + k) + f * .22 * (1 if k % 2 else -1)))
            on = inside & (np.abs(back) < max(.018, wide)) & (np.abs(u) < reach) & (node > .05 + .13 * k)
            tone[on] = t; alpha[on] = 235 - 34 * k
        for su, back, n in streaks:                         # short lines still hurrying after it
            sy = d - bow * arc(su) - thick - back * (.3 + .7 * d / LENGTH) + .12 * math.sin(f * .9 + su * 9)
            if sy < .15 or (f + n) % 5 == 0: continue
            cx = int(TW / 2 + su * w * 32); cy = int(ORIGIN + sy * 32); m = max(2, int(n * d / LENGTH))
            sel = (slice(max(0, cy - m), cy), cx); keep = tone[sel] < 0
            tone[sel] = np.where(keep, 0 if back > 1.5 else 1, tone[sel]); alpha[sel] = np.where(keep, 190, alpha[sel])
        swell = inside & (depth >= 0) & (depth < lip)
        v = depth / np.maximum(lip, .01)
        tone[swell] = 0; alpha[swell] = 205
        tone[swell & (v < .74)] = 1; tone[swell & (v < .48)] = 2; tone[swell & (v < .30)] = 3
        alpha[swell & (v < .48)] = 235
        second = inside & (np.abs(depth - lip) < .03) & (np.abs(u) < .97)
        tone[second] = 3; alpha[second] = 240
        white |= inside & (depth >= 0) & (depth < .03 + .045 * (1 - np.abs(u))) & (np.abs(u) < .985)
        # each end of the crest curls back on itself
        r = 1.5 + 5.0 * d / LENGTH
        for side in (-1, 1):
            hx = TW / 2 + side * (w * 32 - 1); hy = ORIGIN + (d - bow * float(arc(np.array(.985)))) * 32
            for i in range(90):
                q = i / 89; ang = q * 5.2; rr = r * (1 - .72 * q)
                x = hx - side * (r - rr * math.cos(ang)); yq = hy - rr * math.sin(ang) * 1.1
                xi, yi = int(round(x)), int(round(yq))
                if 0 <= xi < TW and 0 <= yi < TH:
                    if q < .5: white[yi, xi] = True
                    else: tone[yi, xi] = 3; alpha[yi, xi] = 240
        ahead = inside & (depth < 0) & (depth > -.22) & (grain > .965 + .02 * np.abs(u)) & (np.abs(u) < .9)
        tone[ahead] = 3; alpha[ahead] = 235
        if d > 1:                                           # where the wave is strongest
            for su, big in ((0, 1), (-.52, .5), (.52, .5)):
                cy = ORIGIN + (d - bow * float(arc(np.array(su)))) * 32 - 1; pulse = 1 + .25 * math.sin(f * 1.3 + su * 5)
                star(white, TW / 2 + su * w * 32, cy, int((2 + 7 * d / LENGTH) * big * pulse), int((2 + 9 * d / LENGTH) * big * pulse))
        if fade > 0:                                        # it comes apart in whole pixels, never into a blur
            keep = grain > fade * 1.02
            tone[~keep] = -1; white &= keep
        body.append(rgba(tone, alpha))
        k = np.zeros((TH, TW, 4), np.uint8); k[white] = (255, 255, 255, 250); core.append(k)
    return body, core


# ---- Tempest -------------------------------------------------------------------------------------------------------
SW, SH, SN, SKY, HALO = 160, 224, 66, 64, 26      # the ground is the bottom 160 rows, five tiles square
STRIKES = (10, 20, 30, 40, 50, 60)  # 20 fps, with two spare frames to avoid looping on despawn


def bolt(draw, core, rng, a, b, wide, depth=0):
    """A jagged fork from a to b. Side branches are shorter, thinner and never cross back."""
    n = max(3, int(math.dist(a, b) / 9)); pts = [a]
    for i in range(1, n):
        t = i / n; j = 6.5 * (1 - abs(t - .5)) * (1 if depth == 0 else .7)
        pts.append((a[0] + (b[0] - a[0]) * t + rng.uniform(-j, j), a[1] + (b[1] - a[1]) * t + rng.uniform(-2, 2)))
    pts.append(b); pts = [(int(round(x)), int(round(y))) for x, y in pts]
    for t, w in ((1, wide + 4), (3, wide + 2)):
        draw.line(pts, fill=t + 1, width=w, joint=None)
    core.line(pts, fill=255, width=max(1, wide))
    if depth < 2:
        for i in range(1, len(pts) - 1):
            if rng.random() < (.42 if depth == 0 else .25):
                s = -1 if rng.random() < .5 else 1; L = rng.uniform(16, 40) * (.6 if depth else 1)
                end = (pts[i][0] + s * L, pts[i][1] + L * rng.uniform(.5, 1.1))
                bolt(draw, core, rng, pts[i], (min(SW - 4, max(4, end[0])), min(SH - 6, end[1])), max(1, wide - 1), depth + 1)


def ring(mask, cx, cy, rx, ry, w=1):
    yy, xx = np.mgrid[0:SH, 0:SW]
    r = np.hypot((xx + .5 - cx) / rx, (yy + .5 - cy) / ry); return np.abs(r - 1) < w / min(rx, ry)


def tempest():
    rng = np.random.default_rng(12)
    N = 92
    x0 = rng.integers(3, SW - 3, N); land = rng.integers(SKY + 6, SH - 5, N)
    phase = rng.random(N); kind = rng.random(N)            # some drops fall upwards: the rain has not decided
    hits = [[(52, SKY + 58)], [(112, SKY + 96)], [(40, SKY + 118)], [(120, SKY + 53)],
            [(78, SKY + 92)], [(80, SKY + 80), (30, SKY + 126), (132, SKY + 34)]]
    body, core = [], []
    for f in range(SN):
        tone = np.full((SH, SW), -1); alpha = np.zeros((SH, SW), int)
        ck = np.zeros((SH, SW), bool)
        rise = min(1, (f + 1) / 9); fall = min(1, (SN - f) / 7)
        level = min(rise, fall)
        # Continuous perimeter with tile marks. A second rail warns of the final hit.
        if f <= STRIKES[-1]:
            for layer in range(4):
                edge = np.rot90(tone[SKY:], layer)
                opacity = np.rot90(alpha[SKY:], layer)
                marks = np.rot90(ck[SKY:], layer)
                edge[1, 8:-8], opacity[1, 8:-8] = 0, 210
                edge[2, 8:-8], opacity[2, 8:-8] = 4, 240
                marks[2:7, 31:-8:32] = True
                marks[2:7, 32:-8:32] = True
                if f >= STRIKES[-2]:
                    marks[5, 8:-8] = np.arange(SW - 16) % 8 < 5
        # Four corners light up as a strike nears.
        nxt = min([s - f for s in STRIKES if s >= f] or [99]); ed = 2; arm = 26 if nxt < 5 else 20
        if fall > .4:
            for sx in (0, 1):
                for sy in (0, 1):
                    ex = ed if sx == 0 else SW - 1 - ed; ey = SKY + ed if sy == 0 else SH - 1 - ed
                    ix, iy = (1 if sx == 0 else -1), (1 if sy == 0 else -1)
                    for i in range(6, arm):
                        for o, t in ((0, 3 if nxt < 5 else 2), (1, 0)):
                            tone[ey + iy * o, ex + ix * i] = t; tone[ey + iy * i, ex + ix * o] = t
                            alpha[ey + iy * o, ex + ix * i] = alpha[ey + iy * i, ex + ix * o] = int(240 * min(1, (f + 2) / 4))
                    for i in range(7):                      # the cut corner
                        tone[ey + iy * i, ex + ix * (6 - i)] = 3 if nxt < 5 else 2; alpha[ey + iy * i, ex + ix * (6 - i)] = 240
        # what it falls from: a halo with a star in it, tilted, its broken rings turning against each other
        if level > .15:
            swing = 1 if nxt > 4 else 1.05
            for rx, ry, t, turn, gaps, cut in ((58, 13, 2, .10, 3, .30), (50, 10, 1, -.16, 5, .45), (34, 6, 2, .24, 2, .25)):
                rx, ry = rx * swing * (.6 + .4 * level), ry * swing
                m = ring(None, SW / 2, HALO, rx, ry, 1.0)
                ang = np.arctan2((np.mgrid[0:SH, 0:SW][0] + .5 - HALO) / ry, (np.mgrid[0:SH, 0:SW][1] + .5 - SW / 2) / rx)
                on = m & (np.sin(ang * gaps + f * turn * gaps) > -1 + cut * 2 * (1.4 - level))
                tone[on] = t + (1 if nxt < 5 else 0); alpha[on] = 235
            for i in range(6):                              # motes riding the outer ring
                g = i * math.tau / 6 + f * .10
                mx, my = int(SW / 2 + 58 * math.cos(g)), int(HALO + 13 * math.sin(g))
                star(ck, mx, my, 1 + (i + f // 3) % 3, 1 + (i + f // 3) % 3)
            hot = any(0 <= f - s < 3 for s in STRIKES)
            star(ck, SW // 2, HALO, int((16 if hot else 8 + 2 * (f % 4 > 1)) * level), int((14 if hot else 7 + 2 * (f % 4 > 1)) * level))
        for i in range(N):
            if phase[i] > level: continue
            t = (phase[i] * 13 + f * (1.0 + .25 * (i % 3))) % 11
            up = kind[i] < .16
            if t < 7:                                      # falling
                q = t / 7 if not up else 1 - t / 7
                y = int(land[i] - (1 - q) * (land[i] - 4 - (i % 5) * 6)); L = 9 if not up else 6
                ys = slice(max(0, y - L), max(0, y)); sel = tone[ys, x0[i]]
                tone[ys, x0[i]] = 2 if i % 4 else 3; alpha[ys, x0[i]] = 205
                if 0 <= y < SH: tone[y, x0[i]] = 4; alpha[y, x0[i]] = 240
            elif not up:                                   # a splash: two half rings, then its echo
                r = (t - 7) * 1.5 + 1.5
                m = ring(None, x0[i] + .5, land[i] + .5, r + .5, max(1.0, r * .5), .8)
                tone[m] = 2 if t < 9 else 1; alpha[m] = 215
        for s, at in zip(STRIKES, hits):
            k = f - s
            if -4 <= k < 0:                                # where it is about to come down
                for (cx, cy) in at:
                    m = ring(None, cx, cy, 4 + 4 * -k, 2 + 2 * -k, 1.1); tone[m] = 4; alpha[m] = 245
            if 0 <= k < 4:
                im = Image.new('L', (SW, SH), 0); dr = ImageDraw.Draw(im)
                ic = Image.new('L', (SW, SH), 0); dc = ImageDraw.Draw(ic)
                r2 = np.random.default_rng(100 + s + (0 if k < 2 else 1))
                big = s == STRIKES[-1]
                for j, (cx, cy) in enumerate(at):
                    bolt(dr, dc, r2, (SW // 2 + (cx - SW // 2) * .55, HALO + 9), (cx, cy), 2 if (big and j == 0) or not big else 1)
                bt = np.array(im).astype(int) - 1; bc = np.array(ic) > 0
                if k == 1: bt = np.where(bt == 1, -1, bt)
                if k == 2: bt = np.where(bt >= 0, 1, -1); bc &= (np.add.outer(np.arange(SH), np.arange(SW)) % 3 == 0)
                if k == 3: bt = np.where((bt >= 0) & (np.add.outer(np.arange(SH), np.arange(SW)) % 2 == 0), 0, -1); bc[:] = False
                on = bt >= 0; tone[on] = np.clip(bt, 0, 3)[on]; alpha[on] = 235 if k < 2 else 180
                ck |= bc
                for (cx, cy) in at:
                    r = 5 + 9 * k
                    m = ring(None, cx, cy, r, r * .5, 1.6 - .3 * k); tone[m] = 4 if k < 2 else 2; alpha[m] = 240
                    if k == 0:
                        yy, xx = np.mgrid[0:SH, 0:SW]
                        ck |= (np.abs(xx - cx) / 9 + np.abs(yy - cy) / 4.5) < 1
        body.append(rgba(tone, alpha))
        c = np.zeros((SH, SW, 4), np.uint8); c[ck] = (255, 255, 255, 250); core.append(c)
    return body, core


# ---- icons ---------------------------------------------------------------------------------------------------------
BLUE = [(27, 40, 78), (45, 78, 134), (86, 150, 210), (150, 214, 248), (236, 250, 255)]


def icon(kind, on=False):
    im = np.zeros((32, 32, 4), np.uint8); yy, xx = np.mgrid[0:32, 0:32]; X, Y = xx + .5 - 16, yy + .5 - 16

    def put(m, t): im[m] = (*BLUE[t], 255)
    if kind == 'tide':                                      # a wave standing up under a full moon
        m = np.hypot(xx + .5 - 9.5, yy + .5 - 9); put(m < 4.4, 3); put((m < 4.4) & (np.hypot(xx + .5 - 8.8, yy + .5 - 8.3) < 3), 4)
        pic = Image.new('L', (32, 32), 0); d = ImageDraw.Draw(pic)
        d.polygon([(1, 31), (1, 25), (5, 22), (9, 16), (13, 10), (19, 6), (25, 7), (29, 11), (30, 16), (27, 14), (23, 13), (20, 16), (20, 21), (24, 25), (31, 26), (31, 31)], fill=2)
        d.polygon([(4, 28), (9, 23), (12, 16), (16, 11), (21, 9), (26, 10), (22, 11), (17, 15), (16, 21), (20, 27), (12, 29)], fill=3)
        d.line([(3, 24), (6, 22), (9, 16), (13, 10), (19, 6), (25, 7), (29, 11), (30, 16)], fill=5, width=2)
        d.line([(9, 26), (13, 19), (17, 13), (22, 10)], fill=4, width=1); d.line([(14, 28), (15, 24)], fill=4, width=1)
        for x, y in ((28, 18), (24, 16), (26, 19), (30, 20), (22, 24), (26, 27), (29, 28)): pic.putpixel((x, y), 5)
        a = np.array(pic)
        for t in (2, 3, 4, 5): put(a == t, t - 1)
    else:
        for i, x in enumerate((4, 8, 12, 22, 26, 29)):
            y = (5, 14, 2, 4, 15, 8)[i]
            for k in range(6): im[(y + k) % 27, x] = (*BLUE[1 if k < 3 else 2], 255)
        for cx, cy, r in ((8, 26, 5), (24, 27, 4), (16, 25, 8)):
            m = np.abs(np.hypot((xx + .5 - cx) / r, (yy + .5 - cy) / (r * .42)) - 1) < 1.1 / (r * .8); put(m & (yy < 31), 2)
        pic = Image.new('L', (32, 32), 0); d = ImageDraw.Draw(pic)
        main = [(20, 0), (14, 8), (19, 11), (11, 19), (17, 20), (15, 26)]
        for w, t in ((5, 2), (3, 4)): d.line(main, fill=t, width=w); d.line([(19, 11), (26, 15), (25, 20)], fill=t, width=max(1, w - 2)); d.line([(14, 8), (7, 11), (6, 16)], fill=t, width=max(1, w - 2))
        d.line(main, fill=5, width=1)
        a = np.array(pic)
        for t in (2, 4, 5): put(a == t, t - 1)
    # cut to the wheel's cell, so both sit inside its rim like every other power
    im[~((np.abs(X) <= 12) & (np.abs(Y) + np.abs(X) / 1.732 <= 15))] = 0
    edge = im[..., 3] == 0
    near = np.zeros((32, 32), bool)
    solid = np.pad(im[..., 3] > 0, 1)
    for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)): near |= solid[1 + dy:33 + dy, 1 + dx:33 + dx]
    im[edge & near] = (*BLUE[0], 255)
    return Image.fromarray(im)


def save(out, name, size, states):
    path = os.path.join(out, name); os.makedirs(path, exist_ok=True); meta = []
    for state, im, delays in states:
        im.save(os.path.join(path, state + '.png'))
        entry = {"name": state}
        if delays: entry["delays"] = [delays]
        meta.append(entry)
    with open(os.path.join(path, 'meta.json'), 'w', newline='\n') as f:
        json.dump({"version": 1, "license": "CC-BY-SA-3.0", "copyright": CREDIT, "size": {"x": size[0], "y": size[1]}, "states": meta}, f, indent=2)
        f.write('\n')


if __name__ == '__main__':
    out = sys.argv[1]
    b, c = tide(); save(out, 'king_tide.rsi', (TW, TH), [('wave-c1', sheet(b), [.05] * TN), ('wave-core', sheet(c), [.05] * TN)])
    b, c = tempest(); save(out, 'tempest.rsi', (SW, SH), [('storm-c1', sheet(b), [.05] * SN), ('storm-core', sheet(c), [.05] * SN)])
    save(out, 'icons.rsi', (32, 32), [('tempest', icon('storm'), None), ('king_tide', icon('tide'), None)])
