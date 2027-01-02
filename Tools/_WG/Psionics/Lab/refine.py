"""Quantum pass on Astra's chamber pulse and scanner halo. Writes into the given Equipment folder.

python3 refine.py EQUIPMENT_DIR [--preview PNG]   chamber interference pulse
python3 refine.py EQUIPMENT_DIR --scanner          scanner motes; run once, on Astra's original halo
"""
import json, math, os, sys
from PIL import Image

EQ = sys.argv[1]
G = lambda v: (v, v, v, 255)


def chamber():
    closed = Image.open(os.path.join(EQ, 'isolation_chamber.rsi/closed.png')).convert('RGBA')
    cp = closed.load()
    cx, cy = 16.0, 20.0
    mask = set()
    for y in range(8, 34):
        for x in range(4, 28):
            r, g, b, a = cp[x, y]
            if a and r < 75 and ((x + 0.5 - cx) / 8.6) ** 2 + ((y + 0.5 - cy) / 9.6) ** 2 <= 1:
                mask.add((x, y))
    frames = []
    n = 8
    s1, s2 = (cx - 2.5, cy + 0.5), (cx + 2.5, cy + 0.5)
    k = 2 * math.pi / 5.6
    for f in range(n):
        im = Image.new('RGBA', (32, 48), (0, 0, 0, 0))
        px = im.load()
        wt = 2 * math.pi * f / n
        lam = 4.0
        for (x, y) in mask:
            px_, py_ = x + 0.5, y + 0.5
            hits = 0
            for sx, sy in (s1, s2):
                dist = math.hypot(px_ - sx, (py_ - sy) * 0.9)
                for m in range(4):
                    rr = (f / n) * lam + m * lam
                    if abs(dist - rr) < 0.5:
                        hits += 1
            edge = 1 - ((px_ - cx) / 8.6) ** 2 - ((py_ - cy) / 9.6) ** 2
            if hits >= 2:
                px[x, y] = G(253 if edge > 0.25 else 190)
            elif hits == 1:
                px[x, y] = G(150 if edge > 0.35 else 110)
        for (x, y), v in (((int(s1[0]), int(s1[1])), 253), ((int(s2[0]), int(s2[1])), 253)):
            px[x, y] = G(v)
        frames.append(im)
    sheet = Image.new('RGBA', (32 * 3, 48 * 3), (0, 0, 0, 0))
    for i, im in enumerate(frames):
        sheet.paste(im, ((i % 3) * 32, (i // 3) * 48))
    sheet.save(os.path.join(EQ, 'isolation_chamber.rsi/pulse-1-c1.png'))
    meta_path = os.path.join(EQ, 'isolation_chamber.rsi/meta.json')
    meta = json.load(open(meta_path))
    for st in meta['states']:
        if st['name'] == 'pulse-1-c1':
            st['delays'] = [[0.16] * n]
    meta['copyright'] += ' Pulse redrawn as a two-source interference pattern by Claude (Anthropic), 2026.'
    json.dump(meta, open(meta_path, 'w', newline='\n'), indent=2)
    return frames


def scanner():
    """Two bright motes ride the halo in opposite directions: an entangled pair, always mirror images."""
    path = os.path.join(EQ, 'mind_scanner.rsi/scan-1-c1.png')
    im = Image.open(path).convert('RGBA')
    cols = im.width // 32
    px = im.load()
    for d in range(4):
        for f in range(6):
            i = d * 6 + f
            ox, oy = (i % cols) * 32, (i // cols) * 32
            arc = [(x, y) for y in range(0, 14) for x in range(32) if px[ox + x, oy + y][3] and px[ox + x, oy + y][0] < 240]
            if len(arc) < 4:
                continue
            cx = sum(x for x, _ in arc) / len(arc)
            cy = max(y for _, y in arc) + 1
            arc.sort(key=lambda p: math.atan2(p[1] + 0.5 - cy, p[0] + 0.5 - cx))
            t = f / 5
            a = arc[round(t * (len(arc) - 1))]
            b = arc[round((1 - t) * (len(arc) - 1))]
            for x, y in (a, b):
                px[ox + x, oy + y] = G(253)
    im.save(path)
    meta_path = os.path.join(EQ, 'mind_scanner.rsi/meta.json')
    meta = json.load(open(meta_path))
    if 'Claude' not in meta['copyright']:
        meta['copyright'] += ' Entangled halo motes added by Claude (Anthropic), 2026.'
    json.dump(meta, open(meta_path, 'w', newline='\n'), indent=2)


if __name__ == '__main__':
    if len(sys.argv) > 2 and sys.argv[2] == '--scanner':
        scanner()
        sys.exit()
    frames = chamber()
    if '--preview' not in sys.argv:
        sys.exit()
    closed = Image.open(os.path.join(EQ, 'isolation_chamber.rsi/closed.png')).convert('RGBA')
    out = Image.new('RGBA', (8 * 100, 150), (70, 76, 86, 255))
    for i, f in enumerate(frames):
        t = f.copy(); px = t.load()
        for y in range(48):
            for x in range(32):
                r, g, b, a = px[x, y]
                px[x, y] = (r * 111 // 255, g * 182 // 255, b, a)
        cell = closed.copy(); cell.alpha_composite(t)
        out.paste(cell.resize((96, 144), Image.NEAREST), (i * 100, 0))
    out.save(sys.argv[sys.argv.index('--preview') + 1])
