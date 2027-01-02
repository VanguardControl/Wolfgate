"""Write the nine Manifest tools and the wheel as game-ready RSIs: python3 export.py OUT TEXTURES

TEXTURES is the game's Resources/Textures folder; the plain human body is read from it to know what the body hides.
"""
import json, os, sys
import numpy as np
from PIL import Image
import manifest as M

DELAY = .1
CREDIT = ("Redrawn as standing waves of light by Claude (Anthropic) for Aphelion Wolfgate, 2026. Brief by Kiki. "
          "After the original Esper Manifest set by OpenAI Codex, 2026.")
BLUE = (110, 178, 255)          # the wheel stays in the interface's blue


def silhouettes(tex):
    out = []
    for d in range(4):
        m = np.zeros((32, 32), bool)
        for p in ('torso_m', 'head_m', 'r_arm', 'l_arm', 'r_leg', 'l_leg', 'r_hand', 'l_hand', 'r_foot', 'l_foot'):
            a = np.asarray(Image.open(f'{tex}/Mobs/Species/Human/parts.rsi/{p}.png').convert('RGBA'))[..., 3]
            m |= a[(d // 2) * 32:(d // 2) * 32 + 32, (d % 2) * 32:(d % 2) * 32 + 32] > 0
        out.append(m)
    return out


def split(L):
    """One drawn frame as the game's layers: echo, light, core."""
    c, k = L.images(); echo, light = c.copy(), c.copy(); echo[~L.ec] = 0; light[L.ec] = 0
    return echo, light, k


def sheet(rows):
    return Image.fromarray(np.vstack([np.hstack(r) for r in rows]), 'RGBA')


def meta(path, states):
    json.dump({'version': 1, 'license': 'CC-BY-SA-3.0', 'copyright': CREDIT, 'size': {'x': 32, 'y': 32}, 'states': states},
              open(path + '/meta.json', 'w'), indent=2)
    open(path + '/meta.json', 'a').write('\n')


def main(out, tex):
    body = silhouettes(tex); times = [DELAY] * M.NF; clear = np.zeros((32, 32, 4), np.uint8)
    for n, icon in M.ICONS.items():
        p = f'{out}/{n}.rsi'; os.makedirs(p, exist_ok=True); st = []
        for pre, dirs in (('icon', 1), ('inhand-left', 4), ('inhand-right', 4)):
            grid = [[split(icon(f) if dirs == 1 else M.held(n, pre[7:], d, f, body)) for f in range(M.NF)] for d in range(dirs)]
            Image.fromarray(clear if dirs == 1 else np.zeros((64, 64, 4), np.uint8), 'RGBA').save(f'{p}/{pre}.png')
            st.append({'name': pre} | ({'directions': 4} if dirs == 4 else {}))
            for i, tail in enumerate(('-1-c1', '-2-c1', '-core')):
                sheet([[c[i] for c in r] for r in grid]).save(f'{p}/{pre}{tail}.png')
                st.append({'name': pre + tail} | ({'directions': 4} if dirs == 4 else {}) | {'delays': [times] * dirs})
        meta(p, st)
    p = f'{out}/wheel.rsi'; os.makedirs(p, exist_ok=True)
    for n, icon in M.ICONS.items(): M.colour(icon(1), BLUE).save(f'{p}/{n}.png')
    Image.open(f'{tex}/_WG/Psionics/Manifest/wheel.rsi/manifest.png').save(f'{p}/manifest.png')
    meta(p, [{'name': s} for s in ['manifest', *M.ICONS]])


if __name__ == '__main__': main(sys.argv[1], sys.argv[2])
