"""Draws the lab control pieces that aren't the console: the detector plate, the interference generator and its aura,
and Perhaps the cat.

python3 control_sprites.py REPO_ROOT
The plate follows OpenAI Codex's (Astra's) roll-out mat and lab palette. Perhaps is the stock cat recoloured: dark on
one side, pale on the other, split down the middle from the front.
"""
import json, math, os, sys
import numpy as np
from PIL import Image


def h(s): return tuple(int(s[i:i + 2], 16) for i in (0, 2, 4))


LINE, DEEP, WELL, RIM, MID, HI, PALE = map(h, ('151428', '202238', '3a3650', '515978', '747fa0', 'bccade', 'dce7f0'))
CLAUDE = "Drawn for Wolfgate by Claude (Anthropic) for Kiki, 2026, in the palette of OpenAI Codex's (Astra's) Esper lab. No stock pixels."


def save(path, size, copyright, states):
    os.makedirs(path, exist_ok=True); meta = []
    for name, frames, dirs, delay in states:
        n = len(frames); cols = min(n, 8) if dirs == 1 else 2
        rows = math.ceil(n / cols); im = Image.new('RGBA', (cols * size[0], rows * size[1]))
        for i, f in enumerate(frames): im.paste(f, ((i % cols) * size[0], i // cols * size[1]))
        im.save(os.path.join(path, name + '.png'))
        e = {"name": name}
        if dirs > 1: e["directions"] = dirs
        if delay: e["delays"] = [[delay] * (n // dirs) for _ in range(dirs)]
        meta.append(e)
    with open(os.path.join(path, 'meta.json'), 'w', newline='\n') as f:
        json.dump({"version": 1, "license": "CC-BY-SA-3.0", "copyright": copyright, "size": {"x": size[0], "y": size[1]}, "states": meta}, f, indent=2); f.write('\n')


yy, xx = np.mgrid[0:32, 0:32]; X, Y = xx + .5 - 16, yy + .5 - 16


def put(a, m, c): a[m] = (*c, 255)


def hexr(x, y):
    """Distance to a flat-topped hexagon's edge, so 1.0 is on a unit hexagon."""
    return np.maximum(np.abs(y) / .866, np.abs(x) + np.abs(y) / 1.732)


def plate():
    a = np.zeros((32, 32, 4), np.uint8)
    put(a, np.ones((32, 32), bool), LINE)
    put(a, (xx > 0) & (xx < 31) & (yy > 0) & (yy < 31), RIM)
    put(a, (xx > 1) & (xx < 31) & (yy > 1) & (yy < 31), h('333651'))
    put(a, (xx > 1) & (xx < 30) & (yy > 1) & (yy < 30), DEEP)
    put(a, (xx % 4 == 1) & (yy % 4 == 1) & (xx > 2) & (xx < 29) & (yy > 2) & (yy < 29), h('2b2b45'))
    r = np.hypot(X, Y)
    put(a, r < 11.6, LINE); put(a, r < 10.6, WELL); put(a, np.abs(r - 11.1) < .55, MID)
    put(a, (np.abs(r - 11.1) < .55) & ((np.degrees(np.arctan2(Y, X)) % 30) < 9), LINE)
    q = hexr(X, Y); put(a, q < 8.2, DEEP); put(a, np.abs(q - 7.9) < .55, RIM)
    for cx, cy in ((3, 3), (28, 3), (3, 28), (28, 28)):
        put(a, (np.abs(xx - cx) <= 1) & (np.abs(yy - cy) <= 1), RIM); put(a, (xx == cx) & (yy == cy), HI)
    return Image.fromarray(a)


def lights(kind, f=0):
    a = np.zeros((32, 32, 4), np.uint8); q = hexr(X, Y); r = np.hypot(X, Y); ang = np.degrees(np.arctan2(Y, X)) % 360
    dim, body, hot = {'idle': (h('515978'), h('747fa0'), h('bccade')), 'armed': (h('885339'), h('c48a4c'), h('fff1b7')),
                      'recording': (h('24707a'), h('35b8b0'), h('c8fff0')), 'interrupted': (h('6a2a45'), h('c84a6a'), h('ffc2b8'))}[kind]
    bars = ((np.abs(xx - 15.5) < 3.2) & ((yy == 4) | (yy == 27))) | ((np.abs(yy - 15.5) < 3.2) & ((xx == 4) | (xx == 27)))
    put(a, bars, body if kind == 'idle' else hot)
    if kind == 'idle': put(a, (np.abs(xx - 15.5) < 1) & (np.abs(yy - 15.5) < 1), body); return Image.fromarray(a)
    put(a, np.abs(q - 7.9) < .55, body)
    if kind == 'armed':
        put(a, (np.abs(q - (3.2 + f % 4 * 1.2)) < .5), dim if f % 4 > 1 else body)
        put(a, (np.abs(xx - 15.5) < 1) & (np.abs(yy - 15.5) < 1), hot)
    elif kind == 'recording':                              # a standing wave between two sides of the hexagon
        for x in range(10, 22):
            y0, y1 = (3.4 * math.sin((k - 9.5) * math.pi / 6) * math.cos(f * math.pi / 4) for k in (x, x + .8))
            lo, up = sorted((round(15.5 + y0), round(15.5 + y1))); put(a, (xx == x) & (yy >= lo) & (yy <= up), hot)
            if x % 2: put(a, (xx == x) & (yy == round(15.5 - y0)) & (a[..., 3] == 0), body)
        put(a, (np.abs(r - 11.1) < .55) & (((ang - f * 45) % 360) < 60), hot)
    else:
        put(a, (np.abs(np.abs(X) - np.abs(Y)) < .8) & (np.abs(X) < 4), hot if f % 2 == 0 else body)
    return Image.fromarray(a)


def generator():
    """A blank service panel. Nothing on it moves or lights for anyone."""
    a = np.zeros((32, 32, 4), np.uint8)
    box = lambda x0, y0, x1, y1: (xx >= x0) & (xx <= x1) & (yy >= y0) & (yy <= y1)
    put(a, box(8, 7, 23, 25), LINE); put(a, box(9, 8, 22, 24), h('99a6c1')); put(a, box(9, 8, 22, 8), PALE); put(a, box(9, 8, 9, 23), HI)
    put(a, box(10, 9, 21, 23), HI); put(a, box(9, 24, 22, 24), RIM); put(a, box(22, 9, 22, 24), MID)
    q = hexr(X, Y); put(a, q < 5.4, MID); put(a, q < 4.6, LINE); put(a, (q < 4.6) & (yy % 2 == 0), RIM)
    put(a, box(11, 22, 14, 22), h('684798')); put(a, box(19, 22, 20, 22), RIM)
    for x, y in ((11, 10), (20, 10)): put(a, box(x, y, x, y), RIM)
    return Image.fromarray(a)


def aura():
    """Broken hexagons walking outwards. The client only draws it for Espers, tinted by the setting."""
    out = []; g = np.mgrid[0:96, 0:96]; x, y = g[1] + .5 - 48, g[0] + .5 - 48; q = hexr(x, y); ang = np.degrees(np.arctan2(y, x)) % 360
    for f in range(12):
        a = np.zeros((96, 96, 4), np.uint8)
        for k in range(3):
            t = (f / 12 + k) / 3; r = 7 + 38 * t
            on = (np.abs(q - r) < (1.1 if t < .5 else .6)) & (((ang + k * 20) % 60) > 8 + 26 * t)
            tone = 255 if t < .35 else 200 if t < .7 else 140
            a[on] = (tone, tone, tone, int(235 * (1 - t) ** .7))
        out.append(Image.fromarray(a))
    return out


# ---- Perhaps -------------------------------------------------------------------------------------------------------
NIGHT = [h('151428'), h('202238'), h('2d2f4c'), h('414567'), h('6d749a')]
SNOW = [h('5d668a'), h('99a6c1'), h('bccade'), h('dce7f0'), h('f7f9fd')]


def coat(cell, side):
    """side: 'night', 'snow' or 'split' down the middle of the cat."""
    p = np.array(cell.convert('RGBA')); on = p[..., 3] > 0; xs = np.where(on.any(0))[0]
    if not len(xs): return cell
    mid = (xs[0] + xs[-1] + 1) / 2; lum = p[..., :3].astype(int).sum(-1) / 3
    pink = on & (p[..., 0].astype(int) > p[..., 1] + 40); eye = on & (p[..., 1].astype(int) > p[..., 0] + 25)
    rank = np.digitize(lum, (30, 45, 80, 140)); out = np.zeros_like(p)
    for ramp, m in ((NIGHT, side == 'night'), (SNOW, side == 'snow')):
        half = on & (m if side != 'split' else ((xx + .5 < mid) == (ramp is NIGHT)))
        for i in range(5): out[half & (rank == i)] = (*ramp[i], 255)
        out[half & eye] = (*(h('8ce6fd') if ramp is NIGHT else h('f5c579')), 255)
        out[half & pink] = (*(h('a279cd') if ramp is NIGHT else h('e8a0b4')), 255)
    return Image.fromarray(out)


def perhaps(root):
    src = os.path.join(root, 'Resources/Textures/Mobs/Pets/cat.rsi')
    def cells(name, n):
        im = Image.open(os.path.join(src, name + '.png')).convert('RGBA'); c = im.width // 32
        return [im.crop((i % c * 32, i // c * 32, i % c * 32 + 32, i // c * 32 + 32)) for i in range(n)]
    walk = [coat(c, s) for c, s in zip(cells('cat', 4), ('split', 'split', 'night', 'snow'))]
    rest = [coat(c, s) for c, s in zip(cells('cat_rest', 4), ('night',) * 4)]
    return [('perhaps', walk, 4, None), ('perhaps_rest', rest, 1, .15), ('perhaps_sit', [coat(cells('cat_sit', 1)[0], 'night')], 1, None),
            ('perhaps_dead', [coat(cells('cat_dead', 1)[0], 'night')], 1, None)]


if __name__ == '__main__':
    root = sys.argv[1]; lab = os.path.join(root, 'Resources/Textures/_WG/Psionics/Lab')
    save(os.path.join(lab, 'test_plate.rsi'), (32, 32), CLAUDE, [('base', [plate()], 1, None), ('idle-c1', [lights('idle')], 1, None),
         ('armed-c1', [lights('armed', f) for f in range(4)], 1, .22), ('recording-c1', [lights('recording', f) for f in range(8)], 1, .1),
         ('interrupted-c1', [lights('interrupted', f) for f in range(2)], 1, .25)])
    save(os.path.join(lab, 'interference.rsi'), (32, 32), CLAUDE, [('panel', [generator()], 1, None)])
    save(os.path.join(lab, 'interference_aura.rsi'), (96, 96), CLAUDE, [('aura-c1', aura(), 1, .12)])
    with open(os.path.join(root, 'Resources/Textures/Mobs/Pets/cat.rsi/meta.json')) as f: stock = json.load(f)['copyright']
    save(os.path.join(lab, 'perhaps.rsi'), (32, 32), stock + ". cat recoloured for Wolfgate by Claude (Anthropic) for Kiki, 2026.", perhaps(root))
