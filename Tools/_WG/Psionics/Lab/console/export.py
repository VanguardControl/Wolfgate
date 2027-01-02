"""Write the console as an RSI, then the preview pictures.

python3 export.py OUT_DIR
"""
import json, math, os, sys
from console import *

OUT = sys.argv[1]
RSI = os.path.join(OUT, 'lab_console.rsi')
FACES = 'SNEW'
COPY = ("Drawn for Wolfgate by Claude (Anthropic) for Kiki, 2026, in the palette of OpenAI Codex's (Astra's) Lantern Anchor. "
        "No stock pixels.")


def screen(face, mode, f):
    img = {'idle': Q.idle, 'wake': Q.wake, 'on': Q.selected}[mode](f)
    if face == 'S':
        g = Pic(); paint_glass(g, img); return g
    if face == 'N':
        tx, ty = lean(mode, f)
        return north_glass(img, joystick(-tx, -ty))
    g = east_glass(img, mode, f)
    return g if face == 'E' else g.mirror()


def lean(mode, f):
    return Q.stick(f) if mode == 'on' else ((0.0, max(0, (f - 6) / 4)) if mode == 'wake' else (0.0, 0.0))


def stick_pic(face, mode, f):
    if face == 'N': return Pic()
    tx, ty = lean(mode, f); lit = mode in ('wake', 'on')
    if face == 'S': return joystick(tx, ty, lit=lit)
    s = joystick_e(tx, ty, lit)
    return s if face == 'E' else s.mirror()


def key_pic(face, f, idle):
    if face == 'N': return Pic()
    if face == 'S': return keys(f, idle)
    k = keys_e(f, idle)
    return k if face == 'E' else k.mirror()


def body(face):
    return BODY[face] if face in BODY else BODY['E'].mirror()


IDLE, WAKE, ON = 0.18, 0.07, 0.10
STATES = [
    ('body', lambda a, f: body(a), 1, 0),
    ('keys-off', lambda a, f: key_pic(a, None, False), 1, 0),
    ('keys-idle', lambda a, f: key_pic(a, None, True), 1, 0),
    ('keys-on', lambda a, f: key_pic(a, f, False), Q.N, ON),
    ('stick', lambda a, f: stick_pic(a, 'idle', 0), 1, 0),
    ('stick-wake', lambda a, f: stick_pic(a, 'wake', f), Q.NW, WAKE),
    ('stick-on', lambda a, f: stick_pic(a, 'on', f), Q.N, ON),
    ('screen-idle', lambda a, f: screen(a, 'idle', f), Q.NI, IDLE),
    ('screen-wake', lambda a, f: screen(a, 'wake', f), Q.NW, WAKE),
    ('screen-on', lambda a, f: screen(a, 'on', f), Q.N, ON),
]


def main():
    os.makedirs(RSI, exist_ok=True)
    meta = {'version': 1, 'license': 'CC-BY-SA-3.0', 'copyright': COPY, 'size': {'x': W, 'y': H}, 'states': []}
    L = {}
    for name, fn, n_, delay in STATES:
        fr = [[fn(a, f).a for f in range(n_)] for a in FACES]
        L[name] = fr
        cols = math.ceil(math.sqrt(4 * n_)); rows = math.ceil(4 * n_ / cols)
        sheet = np.zeros((rows * H, cols * W, 4), np.uint8)
        for i, q in enumerate(q for d_ in fr for q in d_):
            y, x = divmod(i, cols); sheet[y * H:y * H + H, x * W:x * W + W] = q
        Image.fromarray(sheet, 'RGBA').save(os.path.join(RSI, name + '.png'))
        st = {'name': name, 'directions': 4}
        if n_ > 1: st['delays'] = [[delay] * n_ for _ in range(4)]
        meta['states'].append(st)
    with open(os.path.join(RSI, 'meta.json'), 'w', newline='\n') as f:
        json.dump(meta, f, indent=2); f.write('\n')

    def stack(i, *layers):
        q = Pic()
        for nm, f in layers: z = Pic(); z.a = L[nm][i][f]; q.over(z)
        return q.a
    seq = {}
    for i, a in enumerate(FACES):
        seq[a] = ([stack(i, ('body', 0), ('keys-off', 0), ('stick', 0))]
                  + [stack(i, ('body', 0), ('screen-idle', f), ('keys-idle', 0), ('stick', 0)) for f in range(Q.NI)]
                  + [stack(i, ('body', 0), ('screen-wake', f), ('keys-on' if f > 1 else 'keys-idle', 0), ('stick-wake', f)) for f in range(Q.NW)]
                  + [stack(i, ('body', 0), ('screen-on', f), ('keys-on', f), ('stick-on', f)) for f in range(Q.N)])
    n_ = len(seq['S']); C = 17; per = math.ceil(n_ / C)
    atlas = np.zeros((per * 4 * H, C * W, 4), np.uint8)
    for i, a in enumerate(FACES):
        for k, q in enumerate(seq[a]):
            r, c = divmod(k, C); atlas[(i * per + r) * H:(i * per + r + 1) * H, c * W:c * W + W] = q
    Image.fromarray(atlas, 'RGBA').save(os.path.join(OUT, 'atlas.png'))
    print('atlas', atlas.shape, 'frames per facing', n_, 'rows per facing', per)
    # every pixel is solid or clear, and no colour is off the palette
    al = set(np.unique(atlas[..., 3]).tolist()); px = atlas[atlas[..., 3] > 0][:, :3]
    print('alpha', al, 'colours', len(np.unique(px, axis=0)))


main()
